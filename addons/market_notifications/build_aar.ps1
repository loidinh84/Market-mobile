param(
    [string]$AndroidJar = "",
    [string]$GodotAndroidSourceZip = ""
)

$ErrorActionPreference = "Stop"

$addonRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectRoot = Split-Path -Parent (Split-Path -Parent $addonRoot)
$srcDir = Join-Path $addonRoot "src"
$binDir = Join-Path $addonRoot "bin"
$outAar = Join-Path $binDir "market-notifications.aar"

# 1. Tìm android.jar từ Android SDK
if ([string]::IsNullOrWhiteSpace($AndroidJar)) {
    $sdkRoot = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } elseif ($env:ANDROID_SDK_ROOT) { $env:ANDROID_SDK_ROOT } else { Join-Path $env:LOCALAPPDATA "Android\Sdk" }
    $platformsDir = Join-Path $sdkRoot "platforms"
    if (-not (Test-Path $platformsDir)) {
        throw "Không tìm thấy thư mục Android SDK platforms tại: $platformsDir"
    }
    $latestPlatform = Get-ChildItem $platformsDir -Directory | Sort-Object Name -Descending | Select-Object -First 1
    if (-not $latestPlatform) {
        throw "Không có platform nào trong $platformsDir"
    }
    $AndroidJar = Join-Path $latestPlatform.FullName "android.jar"
}
if (-not (Test-Path $AndroidJar)) {
    throw "Không tìm thấy android.jar tại: $AndroidJar"
}

# 2. Tìm android_source.zip từ Godot export templates
if ([string]::IsNullOrWhiteSpace($GodotAndroidSourceZip)) {
    $templatesRoot = Join-Path $env:APPDATA "Godot\export_templates"
    $found = Get-ChildItem $templatesRoot -Recurse -Filter "android_source.zip" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $found) {
        throw "Không tìm thấy android_source.zip trong $templatesRoot"
    }
    $GodotAndroidSourceZip = $found.FullName
}

Write-Host "[BuildAAR] Using android.jar: $AndroidJar"
Write-Host "[BuildAAR] Using Godot template: $GodotAndroidSourceZip"

$workDir = Join-Path $env:TEMP ("market_notifications_aar_" + [Guid]::NewGuid().ToString("N"))
$classesDir = Join-Path $workDir "classes"
$aarStageDir = Join-Path $workDir "aar"
New-Item -ItemType Directory -Force -Path $classesDir, $aarStageDir | Out-Null

try {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    Add-Type -AssemblyName System.Drawing

    # Trích classes.jar từ godot-lib.template_release.aar
    $godotAarPath = Join-Path $workDir "godot-lib.aar"
    $godotClassesJar = Join-Path $workDir "godot-classes.jar"
    $srcZip = [System.IO.Compression.ZipFile]::OpenRead($GodotAndroidSourceZip)
    try {
        $entry = $srcZip.GetEntry("libs/release/godot-lib.template_release.aar")
        if (-not $entry) { throw "Không tìm thấy libs/release/godot-lib.template_release.aar trong $GodotAndroidSourceZip" }
        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $godotAarPath, $true)
    } finally {
        $srcZip.Dispose()
    }

    $gAarZip = [System.IO.Compression.ZipFile]::OpenRead($godotAarPath)
    try {
        $jarEntry = $gAarZip.GetEntry("classes.jar")
        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($jarEntry, $godotClassesJar, $true)
    } finally {
        $gAarZip.Dispose()
    }

    # 3. Biên dịch toàn bộ mã nguồn Java (target bytecode Java 17 chuẩn Godot 4.7.2)
    $javaFiles = Get-ChildItem $srcDir -Recurse -Filter "*.java" | Select-Object -ExpandProperty FullName
    if (-not $javaFiles) { throw "Không tìm thấy file .java nào trong $srcDir" }

    $classpath = "$AndroidJar;$godotClassesJar"
    & javac --release 17 -encoding UTF-8 -cp $classpath -d $classesDir $javaFiles
    if ($LASTEXITCODE -ne 0) {
        throw "javac biên dịch thất bại với mã lỗi $LASTEXITCODE"
    }

    # Đóng gói classes.jar
    $outClassesJar = Join-Path $aarStageDir "classes.jar"
    & jar cf $outClassesJar -C $classesDir .
    if ($LASTEXITCODE -ne 0) {
        throw "jar đóng gói classes.jar thất bại với mã lỗi $LASTEXITCODE"
    }

    # 4. Tạo AndroidManifest.xml của thư viện AAR
    $manifestXml = @'
<?xml version="1.0" encoding="utf-8"?>
<manifest xmlns:android="http://schemas.android.com/apk/res/android"
    package="com.clashofturf.notifications">

    <uses-permission android:name="android.permission.POST_NOTIFICATIONS" />
    <uses-permission android:name="android.permission.RECEIVE_BOOT_COMPLETED" />

    <application>
        <meta-data
            android:name="org.godotengine.plugin.v2.MarketNotifications"
            android:value="com.clashofturf.notifications.MarketNotificationsPlugin" />

        <meta-data
            android:name="com.google.firebase.messaging.default_notification_icon"
            android:resource="@drawable/ic_stat_market_notify" />

        <meta-data
            android:name="com.google.firebase.messaging.default_notification_color"
            android:resource="@color/market_notify_accent" />

        <meta-data
            android:name="com.google.firebase.messaging.default_notification_channel_id"
            android:value="events_system" />

        <receiver
            android:name="com.clashofturf.notifications.MarketNotificationReceiver"
            android:exported="false" />

        <receiver
            android:name="com.clashofturf.notifications.MarketBootReceiver"
            android:exported="false">
            <intent-filter>
                <action android:name="android.intent.action.BOOT_COMPLETED" />
                <action android:name="android.intent.action.MY_PACKAGE_REPLACED" />
            </intent-filter>
        </receiver>
    </application>
</manifest>
'@
    [System.IO.File]::WriteAllText((Join-Path $aarStageDir "AndroidManifest.xml"), $manifestXml, [System.Text.UTF8Encoding]::new($false))

    # 5. Tạo res/values/market_notifications_colors.xml
    $valuesDir = Join-Path $aarStageDir "res\values"
    New-Item -ItemType Directory -Force -Path $valuesDir | Out-Null
    $colorsXml = @'
<?xml version="1.0" encoding="utf-8"?>
<resources>
    <color name="market_notify_accent">#D49B2A</color>
</resources>
'@
    [System.IO.File]::WriteAllText((Join-Path $valuesDir "market_notifications_colors.xml"), $colorsXml, [System.Text.UTF8Encoding]::new($false))

    # 6. Tạo icon monochrome trắng tinh (alpha chuẩn Android status bar) từ adaptive_monochrome_432x432.png
    $monoSource = Join-Path $projectRoot "assets\icons\launcher\adaptive_monochrome_432x432.png"
    if (-not (Test-Path $monoSource)) {
        throw "Không tìm thấy icon monochrome tại: $monoSource"
    }

    $srcBmp = [System.Drawing.Bitmap]::FromFile($monoSource)
    try {
        # Cắt vùng bounding box phần có alpha > 16 để icon trên thanh trạng thái sắc nét & đầy đặn
        $minX = $srcBmp.Width; $minY = $srcBmp.Height; $maxX = 0; $maxY = 0
        for ($y = 0; $y -lt $srcBmp.Height; $y++) {
            for ($x = 0; $x -lt $srcBmp.Width; $x++) {
                $px = $srcBmp.GetPixel($x, $y)
                if ($px.A -gt 16) {
                    if ($x -lt $minX) { $minX = $x }
                    if ($y -lt $minY) { $minY = $y }
                    if ($x -gt $maxX) { $maxX = $x }
                    if ($y -gt $maxY) { $maxY = $y }
                }
            }
        }
        if ($maxX -le $minX -or $maxY -le $minY) {
            $minX = 0; $minY = 0; $maxX = $srcBmp.Width - 1; $maxY = $srcBmp.Height - 1
        }
        $cropW = $maxX - $minX + 1
        $cropH = $maxY - $minY + 1
        $cropSide = [Math]::Max($cropW, $cropH)
        $pad = [int]([Math]::Round($cropSide * 0.10))
        $canvasSide = $cropSide + ($pad * 2)

        # Chuyển toàn bộ pixel có alpha > 0 sang màu trắng tinh (#FFFFFF) giữ nguyên alpha mượt
        $whiteSquare = New-Object System.Drawing.Bitmap($canvasSide, $canvasSide, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $offsetX = $pad + [int](($cropSide - $cropW) / 2)
        $offsetY = $pad + [int](($cropSide - $cropH) / 2)
        for ($y = $minY; $y -le $maxY; $y++) {
            for ($x = $minX; $x -le $maxX; $x++) {
                $px = $srcBmp.GetPixel($x, $y)
                if ($px.A -gt 0) {
                    $whiteSquare.SetPixel($offsetX + ($x - $minX), $offsetY + ($y - $minY), [System.Drawing.Color]::FromArgb($px.A, 255, 255, 255))
                }
            }
        }

        $densities = @{
            "drawable-mdpi"    = 24
            "drawable-hdpi"    = 36
            "drawable-xhdpi"   = 48
            "drawable-xxhdpi"  = 72
            "drawable-xxxhdpi" = 96
        }

        try {
            foreach ($entry in $densities.GetEnumerator()) {
                $dir = Join-Path $aarStageDir ("res\" + $entry.Key)
                New-Item -ItemType Directory -Force -Path $dir | Out-Null
                $sz = [int]$entry.Value
                $outBmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
                $g = [System.Drawing.Graphics]::FromImage($outBmp)
                try {
                    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
                    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
                    $g.Clear([System.Drawing.Color]::Transparent)
                    $g.DrawImage($whiteSquare, 0, 0, $sz, $sz)
                } finally {
                    $g.Dispose()
                }
                $outBmp.Save((Join-Path $dir "ic_stat_market_notify.png"), [System.Drawing.Imaging.ImageFormat]::Png)
                $outBmp.Dispose()
            }
        } finally {
            $whiteSquare.Dispose()
        }
    } finally {
        $srcBmp.Dispose()
    }

    # 7. Tạo R.txt và consumer-rules.pro (bảo vệ reflection khi bật R8/ProGuard)
    $rTxt = "int color market_notify_accent 0x0`nint drawable ic_stat_market_notify 0x0`n"
    [System.IO.File]::WriteAllText((Join-Path $aarStageDir "R.txt"), $rTxt, [System.Text.UTF8Encoding]::new($false))

    $proguard = @'
-keep class com.clashofturf.notifications.** { *; }
-keep class com.google.firebase.FirebaseApp { *; }
-keep class com.google.firebase.FirebaseOptions { *; }
-keep class com.google.firebase.FirebaseOptions$Builder { *; }
-keep class com.google.firebase.messaging.FirebaseMessaging { *; }
-keep interface com.google.android.gms.tasks.OnCompleteListener { *; }
-keep class com.google.android.gms.tasks.Task { *; }
'@
    [System.IO.File]::WriteAllText((Join-Path $aarStageDir "consumer-rules.pro"), $proguard, [System.Text.UTF8Encoding]::new($false))

    # 8. Đóng gói file .aar chuẩn ZIP với dấu gạch chéo '/'
    New-Item -ItemType Directory -Force -Path $binDir | Out-Null
    if (Test-Path $outAar) { Remove-Item -Force $outAar }

    $zip = [System.IO.Compression.ZipFile]::Open($outAar, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        $allFiles = Get-ChildItem $aarStageDir -Recurse -File
        foreach ($f in $allFiles) {
            $relPath = $f.FullName.Substring($aarStageDir.Length + 1).Replace('\', '/')
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.FullName, $relPath, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    } finally {
        $zip.Dispose()
    }

    Write-Host "[BuildAAR] SUCCESS: $outAar ($((Get-Item $outAar).Length) bytes)"
} finally {
    if (Test-Path $workDir) {
        Remove-Item -Recurse -Force $workDir -ErrorAction SilentlyContinue
    }
}
