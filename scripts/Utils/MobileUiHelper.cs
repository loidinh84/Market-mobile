using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;

namespace MarketMobile.Utils;

/// <summary>
/// Tiện ích hỗ trợ hiển thị chuẩn Android:
/// 1. Tính lề vùng an toàn (DisplaySafeArea) để HUD không bị tai thỏ / camera đục lỗ che khuất.
/// 2. Tự động trượt container lên khi bàn phím ảo bật để không che ô LineEdit đang nhập.
/// </summary>
public static partial class MobileUiHelper
{
	public static bool IsMobilePlatform =>
		OS.HasFeature("android") || OS.HasFeature("ios") || OS.HasFeature("mobile");

	/// <summary>
	/// Tải Texture2D luôn mới nhất khi chạy bản Debug/Editor trên máy (tránh trường hợp Godot chưa kịp
	/// re-import file ảnh vừa chỉnh sửa trong .godot/imported/), còn khi xuất APK vẫn dùng GD.Load chuẩn.
	/// </summary>
	public static Texture2D LoadTextureFresh(string resPath)
	{
		if (string.IsNullOrWhiteSpace(resPath)) return null;
		if (!IsMobilePlatform && (OS.HasFeature("editor") || OS.IsDebugBuild()))
		{
			string absPath = ProjectSettings.GlobalizePath(resPath);
			if (System.IO.File.Exists(absPath))
			{
				var img = Image.LoadFromFile(absPath);
				if (img != null && !img.IsEmpty())
				{
					img.GenerateMipmaps();
					return ImageTexture.CreateFromImage(img);
				}
			}
		}
		return GD.Load<Texture2D>(resPath);
	}

	private static ulong _lastHapticMs = 0;
	private static ulong _lastBackConsumedFrame = ulong.MaxValue;
	private static ulong _lastKeyboardDismissFrame = ulong.MaxValue;
	private static ulong _lastScrollDragMs = 0;

	/// <summary>
	/// Cho biết trong đúng frame hiện tại có vừa ẩn bàn phím / bỏ focus ô nhập do chạm vùng trống hay không,
	/// giúp backdrop của modal không đóng nhầm hộp thoại ngay lần chạm đầu tiên dùng để tắt bàn phím.
	/// </summary>
	public static bool WasKeyboardDismissedThisFrame => _lastKeyboardDismissFrame == Engine.GetProcessFrames();

	/// <summary>
	/// Cho biết người chơi vừa thực hiện thao tác kéo/lướt danh sách (kể cả kéo đàn hồi khi chỉ có 1 vật phẩm)
	/// trong vòng 120ms gần nhất, giúp các nút con bên trong ScrollContainer không bị nhận nhầm thành click.
	/// </summary>
	public static bool WasScrollDraggedRecently
	{
		get
		{
			ulong now = Time.GetTicksMsec();
			return _lastScrollDragMs > 0 && now >= _lastScrollDragMs && (now - _lastScrollDragMs) <= 120;
		}
	}

	internal static void MarkScrollDraggedNow()
	{
		_lastScrollDragMs = Time.GetTicksMsec();
	}

	internal static void MarkKeyboardDismissedThisFrame()
	{
		_lastKeyboardDismissFrame = Engine.GetProcessFrames();
	}

	/// <summary>
	/// Tắt hành vi tự thoát app khi bấm nút Back trên Android để từng màn hình tự xử lý điều hướng mượt mà.
	/// </summary>
	public static void ConfigureMobileBackNavigation(Node owner)
	{
		var tree = owner?.GetTree();
		if (tree != null)
		{
			tree.QuitOnGoBack = false;
		}
	}

	/// <summary>
	/// Đảm bảo mỗi lần bấm nút Back trên Android chỉ được xử lý đúng 1 lần trong cùng 1 frame
	/// (tránh trường hợp cả modal con lẫn màn hình cha cùng phản hồi NotificationWMGoBackRequest).
	/// </summary>
	public static bool TryConsumeBackRequest()
	{
		ulong frame = Engine.GetProcessFrames();
		if (_lastBackConsumedFrame == frame) return false;
		_lastBackConsumedFrame = frame;
		return true;
	}

	/// <summary>
	/// Phản hồi rung nhẹ khi chạm nút trên thiết bị di động (có debounce 35ms để tránh rung dồn).
	/// </summary>
	public static void HapticLight() => TriggerHaptic(14);

	/// <summary>
	/// Phản hồi rung vừa cho các hành động quan trọng (nhận quà, xác nhận, nâng cấp).
	/// </summary>
	public static void HapticMedium() => TriggerHaptic(28);

	/// <summary>
	/// Phản hồi rung mạnh cho sự kiện đặc biệt (tìm thấy trận, thắng/thua, cảnh báo).
	/// </summary>
	public static void HapticHeavy() => TriggerHaptic(45);

	private const string UiPrefsPath = "user://ui_prefs.cfg";
	private static bool? _hapticsEnabled;

	/// <summary>
	/// Bật/tắt rung phản hồi toàn game (lưu cục bộ trong user://ui_prefs.cfg).
	/// </summary>
	public static bool HapticsEnabled
	{
		get
		{
			if (_hapticsEnabled == null)
			{
				var cfg = new ConfigFile();
				_hapticsEnabled = cfg.Load(UiPrefsPath) != Error.Ok || cfg.GetValue("feedback", "haptics", true).AsBool();
			}
			return _hapticsEnabled.Value;
		}
		set
		{
			_hapticsEnabled = value;
			var cfg = new ConfigFile();
			cfg.Load(UiPrefsPath);
			cfg.SetValue("feedback", "haptics", value);
			cfg.Save(UiPrefsPath);
		}
	}

	private static void TriggerHaptic(int durationMs)
	{
		if (!IsMobilePlatform || !HapticsEnabled) return;
		ulong now = Time.GetTicksMsec();
		if (now >= _lastHapticMs && now - _lastHapticMs < 35) return;
		_lastHapticMs = now;
		try
		{
			Input.VibrateHandheld(durationMs);
		}
		catch
		{
			// Bỏ qua nếu thiết bị không có motor rung hoặc thiếu quyền
		}
	}

	/// <summary>
	/// Giữ màn hình luôn sáng trong trận đấu để điện thoại không tự tắt giữa trận.
	/// </summary>
	public static void SetKeepScreenOn(bool keepOn)
	{
		if (!IsMobilePlatform) return;
		try
		{
			DisplayServer.ScreenSetKeepOn(keepOn);
		}
		catch
		{
			// An toàn trên mọi nền tảng
		}
	}

	/// <summary>
	/// Trả về lề vùng an toàn theo tọa độ Viewport: X = Left, Y = Top, Z = Right, W = Bottom.
	/// Trên Desktop luôn trả về Vector4.Zero.
	/// </summary>
	public static Vector4 GetSafeAreaMargins(Node host)
	{
		if (!IsMobilePlatform || host == null) return Vector4.Zero;

		var viewport = host.GetViewport();
		if (viewport == null) return Vector4.Zero;

		Vector2 vpSize = viewport.GetVisibleRect().Size;
		Vector2I winSize = DisplayServer.WindowGetSize();
		if (vpSize.X <= 0f || vpSize.Y <= 0f || winSize.X <= 0 || winSize.Y <= 0)
		{
			return Vector4.Zero;
		}

		Rect2I safe = DisplayServer.GetDisplaySafeArea();
		if (safe.Size.X <= 0 || safe.Size.Y <= 0)
		{
			return Vector4.Zero;
		}

		float scaleX = vpSize.X / winSize.X;
		float scaleY = vpSize.Y / winSize.Y;

		float left = Mathf.Clamp(safe.Position.X * scaleX, 0f, 120f);
		float top = Mathf.Clamp(safe.Position.Y * scaleY, 0f, 48f);
		float right = Mathf.Clamp((winSize.X - safe.End.X) * scaleX, 0f, 120f);
		float bottom = Mathf.Clamp((winSize.Y - safe.End.Y) * scaleY, 0f, 48f);

		return new Vector4(left, top, right, bottom);
	}

	/// <summary>
	/// Tính phần bù thêm thực sự cần thiết sau khi đã trừ lề trống sẵn có của UI
	/// để không bị cộng dồn khoảng trống quá rộng / thô.
	/// </summary>
	public static float ComputeExtraInset(float safeMargin, float builtInMargin, float extraGap = 6f, float maxExtra = 80f)
	{
		if (safeMargin <= 0.5f) return 0f;
		return Mathf.Clamp(safeMargin + extraGap - builtInMargin, 0f, maxExtra);
	}

	/// <summary>
	/// Gắn bộ trượt né bàn phím ảo cho 1 Control chứa các ô LineEdit hoặc TextEdit.
	/// Tự động nhận diện nếu targetContainer nằm trực tiếp trong CenterContainer để đẩy chính CenterContainer
	/// (tránh bị CenterContainer kéo giật về giữa mỗi khi gõ chữ), đồng thời giữ độ trễ hạ nhẹ khi nhả focus
	/// để nút Gửi/Đăng nhập/Xác nhận không tụt khỏi ngón tay người chơi.
	/// </summary>
	public static void AttachKeyboardAvoidance(
		Control targetContainer,
		params Control[] trackedInputs)
	{
		if (targetContainer == null || trackedInputs == null || trackedInputs.Length == 0) return;

		var list = new List<Control>(trackedInputs.Length);
		for (int i = 0; i < trackedInputs.Length; i++)
		{
			if (trackedInputs[i] != null) list.Add(trackedInputs[i]);
		}
		if (list.Count == 0) return;

		Control effectiveTarget = targetContainer.GetParent() is CenterContainer parentCenter
			? parentCenter
			: targetContainer;

		var controller = new KeyboardAvoidanceController();
		controller.Name = "KeyboardAvoidanceController";
		controller.Configure(effectiveTarget, list);
		effectiveTarget.AddChild(controller);
	}

	/// <summary>
	/// Đóng lớp overlay nổi toàn cục (gắn trực tiếp ở Root) cao nhất khi người chơi bấm nút Back trên Android.
	/// Trả về true nếu đã xử lý đóng 1 lớp overlay để màn hình bên dưới không bị thoát nhầm.
	/// </summary>
	public static bool TryDismissTopGlobalOverlay(Node host)
	{
		var root = host?.GetTree()?.Root;
		if (root == null) return false;

		string[] layerNames =
		{
			"GlobalConfirmDialogLayer",
			"CharacterUnlockShowcaseLayer",
			"PublicProfileModalLayer"
		};

		foreach (string name in layerNames)
		{
			var layer = root.GetNodeOrNull(name);
			if (layer == null || !GodotObject.IsInstanceValid(layer)) continue;
			if (layer is CanvasLayer cl && !cl.Visible) continue;
			if (layer is Control ctrl && !ctrl.Visible) continue;

			layer.QueueFree();
			HapticLight();
			return true;
		}

		return false;
	}

	/// <summary>
	/// Dọn sạch mọi popup toàn cục (gắn ở Root) trước khi chuyển cảnh để tránh kẹt modal đè lên màn tải trận hoặc trận đấu.
	/// </summary>
	public static void DismissAllGlobalOverlays(Node host)
	{
		var root = host?.GetTree()?.Root;
		if (root == null) return;

		string[] layerNames =
		{
			"GlobalConfirmDialogLayer",
			"CharacterUnlockShowcaseLayer",
			"PublicProfileModalLayer"
		};

		foreach (string name in layerNames)
		{
			var layer = root.GetNodeOrNull(name);
			if (layer != null && GodotObject.IsInstanceValid(layer))
			{
				layer.QueueFree();
			}
		}
	}

	/// <summary>
	/// Kiểm tra xem có lớp overlay toàn cục nào đang hiển thị ở Root không.
	/// </summary>
	public static bool HasActiveGlobalOverlay(Node host)
	{
		var root = host?.GetTree()?.Root;
		if (root == null) return false;

		string[] layerNames =
		{
			"GlobalConfirmDialogLayer",
			"CharacterUnlockShowcaseLayer",
			"PublicProfileModalLayer"
		};

		foreach (string name in layerNames)
		{
			var layer = root.GetNodeOrNull(name);
			if (layer != null && GodotObject.IsInstanceValid(layer))
			{
				if (layer is CanvasLayer cl && cl.Visible) return true;
				if (layer is Control ctrl && ctrl.Visible) return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Theo dõi thay đổi vùng an toàn (DisplaySafeArea) trên mobile:
	/// xử lý cả trường hợp Android trả về SafeArea trễ sau frame đầu tiên lẫn khi xoay ngang 180° (Size không đổi nhưng camera đổi bên).
	/// </summary>
	public static void WatchSafeArea(Node owner, Action onSafeAreaChanged)
	{
		if (!IsMobilePlatform || owner == null || onSafeAreaChanged == null) return;

		var watcher = new SafeAreaWatcher();
		watcher.Name = "SafeAreaWatcher";
		watcher.Configure(onSafeAreaChanged);
		owner.AddChild(watcher);
	}

	/// <summary>
	/// Cài đặt bộ điều khiển UX di động toàn cục (gắn vào Autoload):
	/// - Chạm vào bất kỳ vùng trống nào ngoài ô LineEdit/TextEdit đang nhập sẽ lập tức bỏ focus và ẩn bàn phím ảo (không gây nháy khi chuyển giữa 2 ô nhập).
	/// - Nhấn phím Esc khi đang nhập cũng bỏ focus gọn gàng.
	/// </summary>
	public static void InstallGlobalMobileUx(Node host)
	{
		if (host == null) return;
		if (host.GetNodeOrNull("GlobalMobileUxController") != null) return;

		var controller = new GlobalMobileUxController
		{
			Name = "GlobalMobileUxController",
			ProcessMode = Node.ProcessModeEnum.Always
		};
		host.AddChild(controller);
	}

	public const string DisplayFontPath = "res://assets/fonts/Nunito-ExtraBold.ttf";
	public const string BoldFontPath = "res://assets/fonts/Nunito-Bold.ttf";
	public const string BodyFontPath = "res://assets/fonts/Nunito-SemiBold.ttf";

	private static Font _displayFont;
	private static Font _boldFont;
	private static Font _bodyFont;

	/// <summary>Font tiêu đề, nút bấm, tab, HUD số (Nunito ExtraBold).</summary>
	public static Font DisplayFont => _displayFont ??= GD.Load<Font>(DisplayFontPath);

	/// <summary>Font mặc định độ đậm vừa (Nunito Bold).</summary>
	public static Font BoldFont => _boldFont ??= GD.Load<Font>(BoldFontPath);

	/// <summary>Font nội dung mô tả, chat, phụ đề, ô nhập liệu (Nunito SemiBold).</summary>
	public static Font BodyFont => _bodyFont ??= GD.Load<Font>(BodyFontPath);

	private static Font SharedOrcishFont => DisplayFont;
	private static readonly Texture2D TexConfirmFrame = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/panel_modal_avatar_frame.png");
	private static readonly Texture2D TexConfirmBanner = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/banner_modal_title.png");
	private static readonly Texture2D TexConfirmGreenBtn = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
	private static readonly Texture2D TexCancelRedBtn = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png");
	private static readonly Texture2D TexAmberWoodBtn = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_amber.png");

	public static readonly string[] GameplayTips =
	{
		"Mẹo: Nâng cấp Vườn Củ Cải sớm giúp bạn gọi tiểu thương liên tục áp đảo giữa trận!",
		"Mẹo: Chú Tư Bán Cá chịu đòn rất trâu — hãy gọi đi đầu chắn sát thương cho Bé Ba Bán Hoa!",
		"Mẹo: Tý Chuột có thể ẩn nấp vào bụi cỏ để lén qua Quân Thủ Chợ và móc Tiền Lẻ!",
		"Mẹo: Mang theo Bình Trà Thảo Mộc hoặc Ớt Hiểm Cay Nồng trong Túi đồ để lật kèo giao tranh!",
		"Mẹo: Kích hoạt Lộc Vàng Thần Tài trong trận để nhận ngay Tiền lẻ và nhân đôi doanh thu trong 20 giây!",
		"Mẹo: Chiếm giữ Cờ Sạp Trung Tâm giúp tăng +20% tốc độ hồi Củ Cải cho toàn đội!",
		"Mẹo: Ở mục Nhân vật, bạn có thể vuốt ngang trực tiếp trên sân khấu để đổi tiểu thương nhanh!",
		"Mẹo: Nâng cấp Sát thương & Máu cho nhân vật chủ lực trước khi vào đấu Xếp hạng!",
		"Mẹo: Điểm danh đủ 14 ngày liên tiếp ngoài Sảnh để nhận rương quà mốc Ngày 7 và Ngày 14!",
		"Mẹo: Rút Rương May Mắn tích điểm bảo hiểm — mở càng nhiều càng nhanh chạm mốc thưởng lớn!"
	};

	/// <summary>
	/// Tạo dải nền mờ tan hai đầu (không khung viền cứng) chuyên dùng cho dòng Mẹo / Gợi ý nổi nhẹ,
	/// chừa khoảng thở rộng cả 4 phía quanh chữ để không bao giờ bị sát cạnh trên/dưới.
	/// </summary>
	public static Control CreateSoftScrimBanner(string name, out Label label, int fontSize = 24, float padX = 78f, float padY = 18f)
	{
		var host = new Control
		{
			Name = name,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};

		var grad = new Gradient
		{
			Offsets = new[] { 0.0f, 0.14f, 0.86f, 1.0f },
			Colors = new[]
			{
				new Color(0.02f, 0.09f, 0.13f, 0.0f),
				new Color(0.02f, 0.09f, 0.13f, 0.62f),
				new Color(0.02f, 0.09f, 0.13f, 0.62f),
				new Color(0.02f, 0.09f, 0.13f, 0.0f)
			}
		};
		var gradTex = new GradientTexture2D
		{
			Gradient = grad,
			FillFrom = new Vector2(0f, 0.5f),
			FillTo = new Vector2(1f, 0.5f),
			Width = 256,
			Height = 8
		};

		var scrim = new TextureRect
		{
			Texture = gradTex,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		scrim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		host.AddChild(scrim);

		label = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		label.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		label.OffsetLeft = padX;
		label.OffsetRight = -padX;
		label.OffsetTop = padY;
		label.OffsetBottom = -padY;
		if (BodyFont != null) label.AddThemeFontOverride("font", BodyFont);
		label.AddThemeFontSizeOverride("font_size", fontSize);
		label.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.86f, 0.96f));
		label.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.06f, 0.09f, 0.90f));
		label.AddThemeConstantOverride("outline_size", 4);
		host.AddChild(label);

		return host;
	}

	/// <summary>
	/// Làm mịn thanh cuộn (bo tròn mảnh, có khoảng cách thoáng với viền) và tự động ẩn khi không lướt,
	/// chỉ hiện mượt lúc người chơi đang cuộn/kéo rồi tan dần sau ~0.85 giây.
	/// </summary>
	public static void AttachAutoHideSmoothScrollbar(ScrollContainer scroll)
	{
		if (scroll == null || !GodotObject.IsInstanceValid(scroll)) return;

		StyleSmoothScrollBar(scroll.GetVScrollBar(), isVertical: true);
		StyleSmoothScrollBar(scroll.GetHScrollBar(), isVertical: false);

		if (scroll.GetNodeOrNull("AutoHideScrollbarController") != null) return;
		var ctrl = new AutoHideScrollbarController { Name = "AutoHideScrollbarController" };
		ctrl.Configure(scroll);
		scroll.AddChild(ctrl);
	}

	private static void StyleSmoothScrollBar(ScrollBar bar, bool isVertical)
	{
		if (bar == null || !GodotObject.IsInstanceValid(bar)) return;
		bar.CustomMinimumSize = isVertical ? new Vector2(16f, 0f) : new Vector2(0f, 14f);

		var emptyTrack = new StyleBoxEmpty
		{
			ContentMarginLeft = isVertical ? 8f : 0f,
			ContentMarginRight = isVertical ? 2f : 0f,
			ContentMarginTop = isVertical ? 4f : 6f,
			ContentMarginBottom = isVertical ? 4f : 2f
		};

		StyleBoxFlat MakeGrabber(Color col) => new()
		{
			BgColor = col,
			CornerRadiusTopLeft = 4,
			CornerRadiusTopRight = 4,
			CornerRadiusBottomRight = 4,
			CornerRadiusBottomLeft = 4,
			BorderWidthLeft = isVertical ? 5 : 0,
			BorderWidthRight = isVertical ? 2 : 0,
			BorderWidthTop = isVertical ? 0 : 3,
			BorderWidthBottom = isVertical ? 0 : 3,
			BorderColor = Colors.Transparent
		};

		var normal = MakeGrabber(new Color(0.95f, 0.84f, 0.46f, 0.68f));
		var active = MakeGrabber(new Color(1.00f, 0.90f, 0.56f, 0.92f));
		bar.AddThemeStyleboxOverride("scroll", emptyTrack);
		bar.AddThemeStyleboxOverride("scroll_focus", emptyTrack);
		bar.AddThemeStyleboxOverride("grabber", normal);
		bar.AddThemeStyleboxOverride("grabber_highlight", active);
		bar.AddThemeStyleboxOverride("grabber_pressed", active);
	}

	/// <summary>
	/// Tạo nền kính mờ bo tròn mềm (không viền vàng cứng mặc định) kèm padding thoáng cho toast/thông báo nổi.
	/// </summary>
	public static StyleBoxFlat CreateSoftFrostedStyle(Color? bgTint = null, float padH = 34f, float padV = 14f, int radius = 24) => new()
	{
		BgColor = bgTint ?? new Color(0.03f, 0.12f, 0.16f, 0.82f),
		BorderWidthLeft = 0,
		BorderWidthTop = 0,
		BorderWidthRight = 0,
		BorderWidthBottom = 0,
		CornerRadiusTopLeft = radius,
		CornerRadiusTopRight = radius,
		CornerRadiusBottomRight = radius,
		CornerRadiusBottomLeft = radius,
		ContentMarginLeft = padH,
		ContentMarginTop = padV,
		ContentMarginRight = padH,
		ContentMarginBottom = padV,
		ShadowColor = new Color(0f, 0f, 0f, 0.28f),
		ShadowSize = 10,
		ShadowOffset = new Vector2(0f, 4f)
	};

	private static readonly Dictionary<ulong, Tween> CenterToastTweens = new();
	private static readonly Dictionary<ulong, Tween> RightSlideTweens = new();
	private static GradientTexture2D _cachedToastScrimTex;

	private static GradientTexture2D GetToastScrimTexture()
	{
		if (_cachedToastScrimTex != null) return _cachedToastScrimTex;
		var grad = new Gradient
		{
			Offsets = new[] { 0.0f, 0.14f, 0.86f, 1.0f },
			Colors = new[]
			{
				new Color(0.02f, 0.08f, 0.12f, 0.0f),
				new Color(0.02f, 0.08f, 0.12f, 0.78f),
				new Color(0.02f, 0.08f, 0.12f, 0.78f),
				new Color(0.02f, 0.08f, 0.12f, 0.0f)
			}
		};
		_cachedToastScrimTex = new GradientTexture2D
		{
			Gradient = grad,
			FillFrom = new Vector2(0f, 0.5f),
			FillTo = new Vector2(1f, 0.5f),
			Width = 256,
			Height = 8
		};
		return _cachedToastScrimTex;
	}

	/// <summary>
	/// Hiển thị thông báo ngắn thống nhất toàn game: đặt ở giữa màn hình với dải nền mờ tan hai đầu đơn giản,
	/// không khung viền cứng, tự co giãn theo 1-2 dòng chữ và mờ dần êm ái, không chặn thao tác chạm.
	/// </summary>
	public static void ShowCenterToast(Node host, string message, float holdSeconds = 2.15f)
	{
		if (host == null || !GodotObject.IsInstanceValid(host) || string.IsNullOrWhiteSpace(message)) return;

		var layer = host.GetNodeOrNull<CanvasLayer>("UnifiedCenterToastLayer");
		PanelContainer toastPanel;
		Label toastLabel;

		if (layer == null)
		{
			layer = new CanvasLayer
			{
				Name = "UnifiedCenterToastLayer",
				Layer = 140
			};
			host.AddChild(layer);

			var root = new Control
			{
				Name = "ToastRoot",
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
			layer.AddChild(root);

			toastPanel = new PanelContainer
			{
				Name = "ToastPanel",
				MouseFilter = Control.MouseFilterEnum.Ignore,
				Visible = false
			};
			toastPanel.AnchorLeft = 0.5f;
			toastPanel.AnchorRight = 0.5f;
			toastPanel.AnchorTop = 0.43f;
			toastPanel.AnchorBottom = 0.43f;
			toastPanel.GrowHorizontal = Control.GrowDirection.Both;
			toastPanel.GrowVertical = Control.GrowDirection.Both;
			toastPanel.CustomMinimumSize = new Vector2(760f, 0f);
			toastPanel.AddThemeStyleboxOverride("panel", new StyleBoxTexture
			{
				Texture = GetToastScrimTexture(),
				ContentMarginLeft = 86f,
				ContentMarginRight = 86f,
				ContentMarginTop = 18f,
				ContentMarginBottom = 18f
			});

			toastLabel = new Label
			{
				Name = "ToastLabel",
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				CustomMinimumSize = new Vector2(580f, 0f),
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			if (BodyFont != null) toastLabel.AddThemeFontOverride("font", BodyFont);
			toastLabel.AddThemeFontSizeOverride("font_size", 27);
			toastLabel.AddThemeColorOverride("font_color", new Color(1f, 0.97f, 0.88f, 0.98f));
			toastLabel.AddThemeColorOverride("font_outline_color", new Color(0.01f, 0.06f, 0.09f, 0.92f));
			toastLabel.AddThemeConstantOverride("outline_size", 4);
			toastPanel.AddChild(toastLabel);
			root.AddChild(toastPanel);
		}
		else
		{
			toastPanel = layer.GetNodeOrNull<PanelContainer>("ToastRoot/ToastPanel");
			toastLabel = layer.GetNodeOrNull<Label>("ToastRoot/ToastPanel/ToastLabel");
			if (toastPanel == null || toastLabel == null) return;
		}

		toastLabel.Text = message.Trim();
		toastPanel.Visible = true;
		toastPanel.Modulate = new Color(1f, 1f, 1f, 0f);
		toastPanel.OffsetLeft = -440f;
		toastPanel.OffsetRight = 440f;
		toastPanel.OffsetTop = -28f;
		toastPanel.OffsetBottom = 46f;

		ulong key = toastPanel.GetInstanceId();
		if (CenterToastTweens.TryGetValue(key, out var existing) && existing != null && existing.IsValid())
		{
			existing.Kill();
		}

		var tw = toastPanel.CreateTween();
		tw.TweenProperty(toastPanel, "modulate:a", 1f, 0.16f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tw.Parallel().TweenProperty(toastPanel, "offset_top", -40f, 0.18f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tw.Parallel().TweenProperty(toastPanel, "offset_bottom", 34f, 0.18f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tw.TweenInterval(Mathf.Max(0.8f, holdSeconds));
		tw.TweenProperty(toastPanel, "modulate:a", 0f, 0.30f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.Parallel().TweenProperty(toastPanel, "offset_top", -52f, 0.30f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.Parallel().TweenProperty(toastPanel, "offset_bottom", 22f, 0.30f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.TweenCallback(Callable.From(() =>
		{
			if (GodotObject.IsInstanceValid(toastPanel))
			{
				toastPanel.Visible = false;
			}
			CenterToastTweens.Remove(key);
		}));
		CenterToastTweens[key] = tw;
	}

	/// <summary>
	/// Hiển thị thông báo tương tác trượt từ cạnh PHẢI sang (chuyên dùng cho Lời mời vào phòng / Lời mời kết bạn),
	/// kèm thanh đếm ngược tự động thu gọn về cạnh phải sau khi hết thời gian hoặc khi người chơi bấm nút.
	/// </summary>
	public static void ShowRightSlideActionBanner(
		Node host,
		string title,
		string body,
		string primaryText,
		Action onPrimary,
		string secondaryText = "Bỏ qua",
		Action onSecondary = null,
		float topOffset = 256f,
		float autoDismissSeconds = 14f)
	{
		if (host == null || !GodotObject.IsInstanceValid(host)) return;

		var layer = host.GetNodeOrNull<CanvasLayer>("RightSlideNotificationLayer");
		if (layer != null)
		{
			layer.QueueFree();
		}

		layer = new CanvasLayer
		{
			Name = "RightSlideNotificationLayer",
			Layer = 135
		};
		host.AddChild(layer);

		var root = new Control
		{
			Name = "SlideRoot",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		layer.AddChild(root);

		const float cardWidth = 612f;
		float safeRight = GetSafeAreaMargins(host).Z;
		float targetRight = -(24f + safeRight);
		float targetLeft = targetRight - cardWidth;
		float offscreenLeft = 36f;
		float offscreenRight = offscreenLeft + cardWidth;

		var card = new PanelContainer
		{
			Name = "InviteSlideCard",
			CustomMinimumSize = new Vector2(cardWidth, 0f),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		card.AnchorLeft = 1f;
		card.AnchorRight = 1f;
		card.AnchorTop = 0f;
		card.AnchorBottom = 0f;
		card.GrowHorizontal = Control.GrowDirection.Begin;
		card.GrowVertical = Control.GrowDirection.End;
		card.OffsetLeft = offscreenLeft;
		card.OffsetRight = offscreenRight;
		card.OffsetTop = topOffset;
		card.OffsetBottom = topOffset + 188f;
		card.Modulate = new Color(1f, 1f, 1f, 0f);
		card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.14f, 0.19f, 0.94f),
			BorderColor = new Color(0.96f, 0.80f, 0.40f, 0.82f),
			BorderWidthLeft = 4,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 18,
			CornerRadiusTopRight = 18,
			CornerRadiusBottomRight = 18,
			CornerRadiusBottomLeft = 18,
			ContentMarginLeft = 24f,
			ContentMarginRight = 22f,
			ContentMarginTop = 18f,
			ContentMarginBottom = 16f,
			ShadowColor = new Color(0f, 0f, 0f, 0.42f),
			ShadowSize = 14,
			ShadowOffset = new Vector2(-2f, 5f)
		});
		root.AddChild(card);

		var vbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		vbox.AddThemeConstantOverride("separation", 12);
		card.AddChild(vbox);

		var titleLbl = new Label
		{
			Text = title ?? "Lời mời",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (DisplayFont != null) titleLbl.AddThemeFontOverride("font", DisplayFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 28);
		titleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.88f, 0.44f, 1f));
		titleLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.08f, 0.11f, 0.90f));
		titleLbl.AddThemeConstantOverride("outline_size", 3);
		vbox.AddChild(titleLbl);

		var bodyLbl = new Label
		{
			Text = body ?? string.Empty,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (BodyFont != null) bodyLbl.AddThemeFontOverride("font", BodyFont);
		bodyLbl.AddThemeFontSizeOverride("font_size", 24);
		bodyLbl.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 0.96f, 0.96f));
		vbox.AddChild(bodyLbl);

		var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
		btnRow.AddThemeConstantOverride("separation", 16);
		vbox.AddChild(btnRow);

		void DismissAnimated(Action afterAction = null)
		{
			if (!GodotObject.IsInstanceValid(card)) return;
			ulong k = card.GetInstanceId();
			if (RightSlideTweens.TryGetValue(k, out var oldTw) && oldTw != null && oldTw.IsValid())
			{
				oldTw.Kill();
			}
			var outTw = card.CreateTween();
			outTw.SetParallel(true);
			outTw.TweenProperty(card, "offset_left", offscreenLeft, 0.22f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
			outTw.TweenProperty(card, "offset_right", offscreenRight, 0.22f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
			outTw.TweenProperty(card, "modulate:a", 0f, 0.20f);
			outTw.Chain().TweenCallback(Callable.From(() =>
			{
				RightSlideTweens.Remove(k);
				if (GodotObject.IsInstanceValid(layer)) layer.QueueFree();
				afterAction?.Invoke();
			}));
			RightSlideTweens[k] = outTw;
		}

		StyleBox MakeActionBtnStyle(string texPath, Color fallbackBg)
		{
			var tex = GD.Load<Texture2D>(texPath);
			if (tex != null)
			{
				return new StyleBoxTexture
				{
					Texture = tex,
					TextureMarginLeft = 38,
					TextureMarginRight = 38,
					TextureMarginTop = 0,
					TextureMarginBottom = 0,
					ContentMarginLeft = 22,
					ContentMarginRight = 22,
					ContentMarginTop = 10,
					ContentMarginBottom = 10
				};
			}
			return CreateSoftFrostedStyle(fallbackBg, padH: 22f, padV: 10f, radius: 14);
		}

		if (!string.IsNullOrEmpty(secondaryText))
		{
			var secBtn = new Button
			{
				Text = secondaryText,
				CustomMinimumSize = new Vector2(182f, 66f),
				FocusMode = Control.FocusModeEnum.None,
				MouseDefaultCursorShape = Control.CursorShape.PointingHand
			};
			if (DisplayFont != null) secBtn.AddThemeFontOverride("font", DisplayFont);
			secBtn.AddThemeFontSizeOverride("font_size", 27);
			secBtn.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.92f, 1f));
			secBtn.AddThemeColorOverride("font_outline_color", new Color(0.24f, 0.04f, 0.04f, 0.92f));
			secBtn.AddThemeConstantOverride("outline_size", 3);
			var secStyle = MakeActionBtnStyle("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png", new Color(0.62f, 0.20f, 0.22f, 0.96f));
			secBtn.AddThemeStyleboxOverride("normal", secStyle);
			secBtn.AddThemeStyleboxOverride("hover", secStyle);
			secBtn.AddThemeStyleboxOverride("pressed", secStyle);
			secBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
			secBtn.Pressed += () =>
			{
				HapticLight();
				DismissAnimated(onSecondary);
			};
			UIButtonHelper.AttachBounceEffect(secBtn, pressedScale: 0.95f);
			btnRow.AddChild(secBtn);
		}

		if (!string.IsNullOrEmpty(primaryText))
		{
			var priBtn = new Button
			{
				Text = primaryText,
				CustomMinimumSize = new Vector2(218f, 66f),
				FocusMode = Control.FocusModeEnum.None,
				MouseDefaultCursorShape = Control.CursorShape.PointingHand
			};
			if (DisplayFont != null) priBtn.AddThemeFontOverride("font", DisplayFont);
			priBtn.AddThemeFontSizeOverride("font_size", 28);
			priBtn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.94f, 1f));
			priBtn.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.22f, 0.08f, 0.94f));
			priBtn.AddThemeConstantOverride("outline_size", 3);
			var priStyle = MakeActionBtnStyle("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png", new Color(0.16f, 0.64f, 0.36f, 0.96f));
			priBtn.AddThemeStyleboxOverride("normal", priStyle);
			priBtn.AddThemeStyleboxOverride("hover", priStyle);
			priBtn.AddThemeStyleboxOverride("pressed", priStyle);
			priBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
			priBtn.Pressed += () =>
			{
				HapticMedium();
				DismissAnimated(onPrimary);
			};
			UIButtonHelper.AttachBounceEffect(priBtn, pressedScale: 0.95f);
			btnRow.AddChild(priBtn);
		}

		// Thanh đếm ngược mỏng phía đáy thẻ
		var timerTrack = new ColorRect
		{
			CustomMinimumSize = new Vector2(0f, 4f),
			Color = new Color(1f, 1f, 1f, 0.14f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		vbox.AddChild(timerTrack);

		var timerFill = new ColorRect
		{
			Color = new Color(1f, 0.84f, 0.38f, 0.90f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		timerFill.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		timerTrack.AddChild(timerFill);

		ulong cardKey = card.GetInstanceId();
		var tw = card.CreateTween();
		tw.TweenProperty(card, "offset_left", targetLeft, 0.28f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		tw.Parallel().TweenProperty(card, "offset_right", targetRight, 0.28f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		tw.Parallel().TweenProperty(card, "modulate:a", 1f, 0.20f);
		if (autoDismissSeconds > 0f)
		{
			tw.TweenProperty(timerFill, "anchor_right", 0f, autoDismissSeconds)
				.SetTrans(Tween.TransitionType.Linear);
			tw.TweenCallback(Callable.From(() => DismissAnimated(onSecondary)));
		}
		RightSlideTweens[cardKey] = tw;
	}

	public static void HideRightSlideActionBanner(Node host)
	{
		if (host == null || !GodotObject.IsInstanceValid(host)) return;
		var layer = host.GetNodeOrNull<CanvasLayer>("RightSlideNotificationLayer");
		if (layer != null)
		{
			layer.QueueFree();
		}
	}

	public static string GetGameplayTip(int index)
	{
		if (GameplayTips.Length == 0) return string.Empty;
		int safeIdx = ((index % GameplayTips.Length) + GameplayTips.Length) % GameplayTips.Length;
		return GameplayTips[safeIdx];
	}

	/// <summary>
	/// Gắn hiệu ứng lướt đàn hồi kiểu di động (Elastic Rubber-Band Overscroll + quán tính mượt) cho ScrollContainer:
	/// ngay cả khi danh sách chỉ còn 1 vật phẩm (hoặc đã chạm mép trên/dưới), người chơi vẫn kéo lên/xuống có lực đàn hồi
	/// và thả tay sẽ tự nảy êm về đúng vị trí ban đầu. Hỗ trợ tùy chọn kéo xuống để làm mới (Pull-to-Refresh).
	/// </summary>
	public static void AttachElasticOverscroll(ScrollContainer scroll, float maxPull = 104f, Func<Task> onPullRefresh = null)
	{
		if (scroll == null) return;
		AttachAutoHideSmoothScrollbar(scroll);
		if (scroll.GetNodeOrNull<ElasticOverscrollController>("ElasticOverscrollController") is ElasticOverscrollController existing)
		{
			if (onPullRefresh != null) existing.SetPullRefreshCallback(onPullRefresh);
			return;
		}

		var controller = new ElasticOverscrollController
		{
			Name = "ElasticOverscrollController"
		};
		controller.Configure(scroll, maxPull, onPullRefresh);
		scroll.AddChild(controller);
	}

	/// <summary>
	/// Gắn hoặc ẩn chấm đỏ chỉ dẫn chuẩn (chấm tròn đều 18x18 hoặc viên nang chữ gọn) lên góc trên phải của nút / tab mục tiêu
	/// để người chơi nhìn thấy ngay đúng hành động mà badge ngoài menu đang báo.
	/// </summary>
	public static void SetControlRedDot(Control host, bool show, int count = 0, string textOverride = null, Vector2? offsetFromTopRight = null)
	{
		if (host == null || !GodotObject.IsInstanceValid(host)) return;
		if (show && PlayerDataManager.Instance != null && !PlayerDataManager.Instance.ShowRedDotReminders)
		{
			show = false;
		}
		var existing = host.GetNodeOrNull<PanelContainer>("SmartBreadcrumbDot");
		if (!show)
		{
			if (existing != null) existing.Visible = false;
			return;
		}

		bool hasText = !string.IsNullOrWhiteSpace(textOverride) || count > 0;
		string displayText = !string.IsNullOrWhiteSpace(textOverride)
			? textOverride
			: (count > 99 ? "99+" : (count > 0 ? count.ToString() : string.Empty));

		if (existing == null)
		{
			existing = new PanelContainer
			{
				Name = "SmartBreadcrumbDot",
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			existing.SetAnchorsPreset(Control.LayoutPreset.TopRight);

			var lbl = new Label
			{
				Name = "DotLabel",
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			if (SharedOrcishFont != null) lbl.AddThemeFontOverride("font", SharedOrcishFont);
			lbl.AddThemeFontSizeOverride("font_size", 18);
			lbl.AddThemeColorOverride("font_color", Colors.White);
			lbl.AddThemeColorOverride("font_outline_color", new Color(0.32f, 0.03f, 0.03f, 0.96f));
			lbl.AddThemeConstantOverride("outline_size", 3);
			existing.AddChild(lbl);
			host.AddChild(existing);
		}

		var dotLabel = existing.GetNodeOrNull<Label>("DotLabel");
		if (dotLabel != null)
		{
			dotLabel.Visible = hasText;
			dotLabel.Text = displayText;
		}

		var style = new StyleBoxFlat
		{
			BgColor = new Color(0.91f, 0.17f, 0.19f, 1f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			BorderColor = new Color(1f, 0.95f, 0.74f, 0.98f),
			ShadowColor = new Color(0f, 0f, 0f, 0.42f),
			ShadowSize = 4
		};

		if (hasText)
		{
			style.CornerRadiusTopLeft = 14;
			style.CornerRadiusTopRight = 14;
			style.CornerRadiusBottomRight = 14;
			style.CornerRadiusBottomLeft = 14;
			style.ContentMarginLeft = 9;
			style.ContentMarginTop = 2;
			style.ContentMarginRight = 9;
			style.ContentMarginBottom = 3;
			existing.CustomMinimumSize = new Vector2(28, 28);
		}
		else
		{
			style.CornerRadiusTopLeft = 11;
			style.CornerRadiusTopRight = 11;
			style.CornerRadiusBottomRight = 11;
			style.CornerRadiusBottomLeft = 11;
			style.ContentMarginLeft = 0;
			style.ContentMarginTop = 0;
			style.ContentMarginRight = 0;
			style.ContentMarginBottom = 0;
			existing.CustomMinimumSize = new Vector2(20, 20);
		}
		existing.AddThemeStyleboxOverride("panel", style);
		existing.ResetSize();

		Vector2 size = existing.GetCombinedMinimumSize();
		Vector2 extra = offsetFromTopRight ?? new Vector2(6f, -6f);
		existing.OffsetRight = extra.X;
		existing.OffsetLeft = extra.X - size.X;
		existing.OffsetTop = extra.Y;
		existing.OffsetBottom = extra.Y + size.Y;
		existing.Visible = true;
	}

	/// <summary>
	/// Gắn cơ chế nhấn giữ tăng tốc dần cho nút tăng/giảm số lượng (+/-):
	/// chạm 1 cái sẽ gọi ngay onStep, giữ tay quá 0.34s sẽ tự động lặp tăng tốc dần đến 22 bước/giây.
	/// </summary>
	public static void AttachHoldRepeat(Button button, Action onStep)
	{
		if (button == null || onStep == null) return;
		var old = button.GetNodeOrNull("HoldRepeatController");
		old?.QueueFree();

		var controller = new HoldRepeatController { Name = "HoldRepeatController" };
		controller.Configure(button, onStep);
		button.AddChild(controller);
	}

	private static Texture2D _floatingLockTex;

	/// <summary>
	/// Gắn ổ khóa 3D nổi (kèm bóng đổ, xoay nhẹ -0.15 rad) đè lên góc trên-trái của tab hoặc thẻ
	/// đồng bộ phong cách với thẻ nhân vật trong Cửa hàng và thẻ bản đồ.
	/// </summary>
	public static Control AttachFloatingLockBadge(
		Control host,
		Vector2 size,
		Vector2 offset,
		float rotation = -0.15f,
		int zIndex = 0,
		string badgeName = "FloatingLockBadge")
	{
		if (host == null) return null;
		_floatingLockTex ??= GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/icons/icon_slot_lock.png");
		if (_floatingLockTex == null) return null;

		host.ClipContents = false;

		// Nếu host là Container (vd PanelContainer), bọc thêm 1 Control rỗng full-rect để không bị Container ép kích thước badge
		Control mountTarget = host;
		if (host is Container)
		{
			var layer = host.GetNodeOrNull<Control>("FloatingLockLayer");
			if (layer == null)
			{
				layer = new Control
				{
					Name = "FloatingLockLayer",
					ClipContents = false,
					MouseFilter = Control.MouseFilterEnum.Ignore
				};
				host.AddChild(layer);
			}
			mountTarget = layer;
		}

		var existing = mountTarget.GetNodeOrNull<Control>(badgeName);
		if (existing != null)
		{
			mountTarget.RemoveChild(existing);
			existing.QueueFree();
		}

		var badge = new Control
		{
			Name = badgeName,
			Position = offset,
			Size = size,
			PivotOffset = size * 0.5f,
			Rotation = rotation,
			ZIndex = zIndex,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};

		var shadow = new TextureRect
		{
			Name = "Shadow",
			Texture = _floatingLockTex,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Position = new Vector2(3.5f, 5f),
			Size = size,
			Modulate = new Color(0.02f, 0.01f, 0.05f, 0.54f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		badge.AddChild(shadow);

		var face = new TextureRect
		{
			Name = "Face",
			Texture = _floatingLockTex,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Position = Vector2.Zero,
			Size = size,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		badge.AddChild(face);

		mountTarget.AddChild(badge);
		return badge;
	}

	/// <summary>
	/// Hiệu ứng bay icon Vàng / Rau theo đường cong Bezier từ vị trí nhận quà lên thẳng thanh CoinBar / RauBar.
	/// </summary>
	public static void PlayCurrencyFlyEffect(
		Node contextNode,
		string iconPath,
		Vector2 startGlobalPos,
		Vector2 targetGlobalPos,
		int count = 6,
		Action onFirstArrive = null)
	{
		if (contextNode == null || !contextNode.IsInsideTree()) return;
		var root = contextNode.GetTree()?.Root;
		if (root == null) return;

		var tex = ResourceLoader.Load<Texture2D>(iconPath);
		if (tex == null) return;

		int clampedCount = Mathf.Clamp(count, 3, 12);
		var layer = new CanvasLayer
		{
			Name = "CurrencyFlyLayer",
			Layer = 122
		};
		root.AddChild(layer);

		var holder = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		holder.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		layer.AddChild(holder);

		bool firstArrived = false;
		var rng = new RandomNumberGenerator();
		rng.Randomize();

		float maxDuration = 0f;
		const float iconDim = 30f;
		const float halfIcon = iconDim * 0.5f;
		for (int i = 0; i < clampedCount; i++)
		{
			var icon = new TextureRect
			{
				Texture = tex,
				CustomMinimumSize = new Vector2(iconDim, iconDim),
				Size = new Vector2(iconDim, iconDim),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore,
				PivotOffset = new Vector2(halfIcon, halfIcon),
				Scale = new Vector2(0.38f, 0.38f),
				Modulate = new Color(1, 1, 1, 0)
			};
			Vector2 spawnCenter = startGlobalPos - new Vector2(halfIcon, halfIcon);
			icon.Position = spawnCenter;
			holder.AddChild(icon);

			float angle = rng.RandfRange(0f, Mathf.Tau);
			float spread = rng.RandfRange(24f, 58f);
			Vector2 burstPos = spawnCenter + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * spread;
			Vector2 endPos = targetGlobalPos - new Vector2(halfIcon, halfIcon);
			Vector2 midControl = (burstPos + endPos) * 0.5f + new Vector2(rng.RandfRange(-68f, 68f), rng.RandfRange(-96f, -32f));

			float delay = i * 0.045f;
			float burstDur = 0.15f;
			float flyDur = rng.RandfRange(0.42f, 0.54f);
			maxDuration = Mathf.Max(maxDuration, delay + burstDur + flyDur + 0.12f);

			var tw = icon.CreateTween();
			tw.TweenInterval(delay);
			tw.TweenProperty(icon, "modulate:a", 1f, 0.08f);
			tw.Parallel().TweenProperty(icon, "scale", new Vector2(0.96f, 0.96f), burstDur)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			tw.Parallel().TweenProperty(icon, "position", burstPos, burstDur)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

			tw.TweenMethod(Callable.From<float>(t =>
			{
				if (!GodotObject.IsInstanceValid(icon)) return;
				float u = 1f - t;
				Vector2 p = (u * u * burstPos) + (2f * u * t * midControl) + (t * t * endPos);
				icon.Position = p;
				float s = Mathf.Lerp(0.96f, 0.48f, t * t);
				icon.Scale = new Vector2(s, s);
			}), 0f, 1f, flyDur).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);

			tw.TweenCallback(Callable.From(() =>
			{
				if (!firstArrived)
				{
					firstArrived = true;
					HapticLight();
					onFirstArrive?.Invoke();
				}
				if (GodotObject.IsInstanceValid(icon))
				{
					icon.QueueFree();
				}
			}));
		}

		var cleanup = layer.CreateTween();
		cleanup.TweenInterval(maxDuration + 0.15f);
		cleanup.TweenCallback(Callable.From(() =>
		{
			if (GodotObject.IsInstanceValid(layer)) layer.QueueFree();
		}));
	}

	/// <summary>
	/// Tạo nhóm khung giả lập nhấp nháy (Shimmer Skeleton) khi chờ API tải dữ liệu (Chợ phiên, Lịch sử đấu, Bạn bè).
	/// </summary>
	public static Control CreateShimmerSkeletonList(int count, Vector2 cardSize, int columns = 1, int separation = 16)
	{
		Container container;
		if (columns > 1)
		{
			var grid = new GridContainer
			{
				Name = "ShimmerSkeletonGrid",
				Columns = columns,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			grid.AddThemeConstantOverride("h_separation", separation);
			grid.AddThemeConstantOverride("v_separation", separation);
			container = grid;
		}
		else
		{
			var vbox = new VBoxContainer
			{
				Name = "ShimmerSkeletonVBox",
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			vbox.AddThemeConstantOverride("separation", separation);
			container = vbox;
		}

		var cardStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.05f, 0.21f, 0.26f, 0.86f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			BorderColor = new Color(0.84f, 0.72f, 0.36f, 0.42f),
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomRight = 14,
			CornerRadiusBottomLeft = 14,
			ContentMarginLeft = 18,
			ContentMarginTop = 14,
			ContentMarginRight = 18,
			ContentMarginBottom = 14
		};
		var barStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.24f, 0.50f, 0.54f, 0.42f),
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomRight = 8,
			CornerRadiusBottomLeft = 8
		};

		for (int i = 0; i < count; i++)
		{
			var card = new PanelContainer
			{
				CustomMinimumSize = cardSize,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			card.AddThemeStyleboxOverride("panel", cardStyle);

			if (columns > 1)
			{
				var v = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
				v.AddThemeConstantOverride("separation", 12);
				card.AddChild(v);

				var topBar = new Panel { CustomMinimumSize = new Vector2(0, 26), MouseFilter = Control.MouseFilterEnum.Ignore };
				topBar.AddThemeStyleboxOverride("panel", barStyle);
				v.AddChild(topBar);

				var imgBox = new Panel
				{
					CustomMinimumSize = new Vector2(0, Mathf.Max(70f, cardSize.Y * 0.40f)),
					SizeFlagsVertical = Control.SizeFlags.ExpandFill,
					MouseFilter = Control.MouseFilterEnum.Ignore
				};
				imgBox.AddThemeStyleboxOverride("panel", barStyle);
				v.AddChild(imgBox);

				var btnBar = new Panel { CustomMinimumSize = new Vector2(0, 44), MouseFilter = Control.MouseFilterEnum.Ignore };
				btnBar.AddThemeStyleboxOverride("panel", barStyle);
				v.AddChild(btnBar);
			}
			else
			{
				var h = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
				h.AddThemeConstantOverride("separation", 16);
				card.AddChild(h);

				float avatarSize = Mathf.Clamp(cardSize.Y - 28f, 48f, 76f);
				var avatar = new Panel
				{
					CustomMinimumSize = new Vector2(avatarSize, avatarSize),
					SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
					MouseFilter = Control.MouseFilterEnum.Ignore
				};
				avatar.AddThemeStyleboxOverride("panel", barStyle);
				h.AddChild(avatar);

				var col = new VBoxContainer
				{
					SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
					SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
					MouseFilter = Control.MouseFilterEnum.Ignore
				};
				col.AddThemeConstantOverride("separation", 10);
				h.AddChild(col);

				var line1 = new Panel { CustomMinimumSize = new Vector2(0, 24), MouseFilter = Control.MouseFilterEnum.Ignore };
				line1.AddThemeStyleboxOverride("panel", barStyle);
				col.AddChild(line1);

				var line2 = new Panel { CustomMinimumSize = new Vector2(0, 18), MouseFilter = Control.MouseFilterEnum.Ignore };
				line2.AddThemeStyleboxOverride("panel", barStyle);
				col.AddChild(line2);
			}

			container.AddChild(card);

			var tw = card.CreateTween().SetLoops();
			tw.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			tw.TweenInterval(i * 0.08f);
			tw.TweenProperty(card, "modulate:a", 0.46f, 0.55f);
			tw.TweenProperty(card, "modulate:a", 0.96f, 0.55f);
		}

		return container;
	}

	private static Texture2D _volumeSliderKnobNormal;
	private static Texture2D _volumeSliderKnobHighlight;

	/// <summary>
	/// Tạo kiểu thanh trượt âm lượng đồng bộ giao diện tre-vàng:
	/// rãnh bo tròn dày dễ chạm, thanh màu vàng ánh kim và núm tròn viền vàng nhân ngà có bóng đổ nổi khối.
	/// </summary>
	public static void StyleVolumeSlider(HSlider slider)
	{
		if (slider == null) return;

		var track = new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.11f, 0.15f, 0.94f),
			BorderColor = new Color(0.86f, 0.72f, 0.36f, 0.45f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 9,
			CornerRadiusTopRight = 9,
			CornerRadiusBottomRight = 9,
			CornerRadiusBottomLeft = 9,
			ContentMarginTop = 8f,
			ContentMarginBottom = 8f
		};

		var fill = new StyleBoxFlat
		{
			BgColor = new Color(0.96f, 0.74f, 0.20f, 1f),
			BorderColor = new Color(1f, 0.92f, 0.56f, 0.90f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 9,
			CornerRadiusTopRight = 9,
			CornerRadiusBottomRight = 9,
			CornerRadiusBottomLeft = 9,
			ContentMarginTop = 8f,
			ContentMarginBottom = 8f
		};

		var fillHighlight = new StyleBoxFlat
		{
			BgColor = new Color(1f, 0.80f, 0.26f, 1f),
			BorderColor = new Color(1f, 0.96f, 0.68f, 0.96f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 9,
			CornerRadiusTopRight = 9,
			CornerRadiusBottomRight = 9,
			CornerRadiusBottomLeft = 9,
			ContentMarginTop = 8f,
			ContentMarginBottom = 8f
		};

		slider.CustomMinimumSize = new Vector2(slider.CustomMinimumSize.X, Mathf.Max(slider.CustomMinimumSize.Y, 44f));
		slider.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
		slider.AddThemeStyleboxOverride("slider", track);
		slider.AddThemeStyleboxOverride("grabber_area", fill);
		slider.AddThemeStyleboxOverride("grabber_area_highlight", fillHighlight);
		slider.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

		_volumeSliderKnobNormal ??= BuildVolumeKnobTexture(40, highlighted: false);
		_volumeSliderKnobHighlight ??= BuildVolumeKnobTexture(44, highlighted: true);

		slider.AddThemeIconOverride("grabber", _volumeSliderKnobNormal);
		slider.AddThemeIconOverride("grabber_highlight", _volumeSliderKnobHighlight);
		slider.AddThemeIconOverride("grabber_disabled", _volumeSliderKnobNormal);
	}

	private static Texture2D BuildVolumeKnobTexture(int size, bool highlighted)
	{
		var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
		float cx = size * 0.5f;
		float cy = size * 0.5f - 1f;
		float outerR = size * 0.5f - 3f;
		float rimWidth = 4.2f;
		float innerR = outerR - rimWidth;
		float dotR = highlighted ? 5.2f : 4.4f;

		var goldTop = highlighted ? new Color(1f, 0.94f, 0.58f, 1f) : new Color(1f, 0.88f, 0.44f, 1f);
		var goldBot = new Color(0.68f, 0.44f, 0.10f, 1f);
		var ivoryTop = new Color(1f, 0.99f, 0.94f, 1f);
		var ivoryBot = new Color(0.92f, 0.87f, 0.74f, 1f);
		var centerDot = highlighted ? new Color(0.96f, 0.68f, 0.14f, 1f) : new Color(0.88f, 0.62f, 0.16f, 1f);

		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				float px = x + 0.5f;
				float py = y + 0.5f;

				// Soft drop shadow offset +2px Y
				float sd = new Vector2(px - cx, py - (cy + 2.2f)).Length();
				float shadowAlpha = Mathf.Clamp((outerR + 1.8f - sd) / 3.2f, 0f, 1f) * 0.42f;
				Color outCol = new Color(0.02f, 0.06f, 0.08f, shadowAlpha);

				float d = new Vector2(px - cx, py - cy).Length();
				float circleCov = Mathf.Clamp(outerR + 0.5f - d, 0f, 1f);
				if (circleCov > 0f)
				{
					float tVert = Mathf.Clamp((py - (cy - outerR)) / (outerR * 2f), 0f, 1f);
					Color rimCol = goldTop.Lerp(goldBot, tVert);
					Color faceCol = ivoryTop.Lerp(ivoryBot, tVert);

					// Chấm tâm vàng ánh kim tạo điểm nhấn cơ học tinh tế
					float dotCov = Mathf.Clamp(dotR + 0.5f - d, 0f, 1f);
					if (dotCov > 0f)
					{
						faceCol = faceCol.Lerp(centerDot, dotCov);
					}

					float innerCov = Mathf.Clamp(innerR + 0.5f - d, 0f, 1f);
					Color knobCol = rimCol.Lerp(faceCol, innerCov);
					knobCol.A = circleCov;

					// Alpha-composite knob over soft shadow
					float invA = 1f - knobCol.A;
					float finalA = knobCol.A + outCol.A * invA;
					if (finalA > 0.001f)
					{
						outCol = new Color(
							(knobCol.R * knobCol.A + outCol.R * outCol.A * invA) / finalA,
							(knobCol.G * knobCol.A + outCol.G * outCol.A * invA) / finalA,
							(knobCol.B * knobCol.A + outCol.B * outCol.A * invA) / finalA,
							finalA);
					}
				}

				img.SetPixel(x, y, outCol);
			}
		}

		return ImageTexture.CreateFromImage(img);
	}

	/// <summary>
	/// Hiện hộp thoại xác nhận phong cách tre vàng cho các giao dịch giá trị cao (tiêu Rau, mua tướng/trang phục, đăng sạp).
	/// </summary>
	public static void ShowConfirmDialog(
		Node contextNode,
		string title,
		string message,
		string confirmText,
		Action onConfirm,
		string cancelText = "Hủy",
		Texture2D icon = null)
	{
		if (contextNode == null || !contextNode.IsInsideTree()) return;
		var root = contextNode.GetTree()?.Root;
		if (root == null) return;

		var existing = root.GetNodeOrNull("GlobalConfirmDialogLayer");
		existing?.QueueFree();

		var layer = new CanvasLayer
		{
			Name = "GlobalConfirmDialogLayer",
			Layer = 124
		};
		root.AddChild(layer);

		var overlay = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
		overlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		layer.AddChild(overlay);

		var dim = new ColorRect
		{
			Color = new Color(0.01f, 0.04f, 0.06f, 0f),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		overlay.AddChild(dim);

		var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		overlay.AddChild(center);

		var dialog = new Control
		{
			CustomMinimumSize = new Vector2(780, 468),
			MouseFilter = Control.MouseFilterEnum.Stop,
			PivotOffset = new Vector2(390, 234),
			Scale = new Vector2(0.88f, 0.88f),
			Modulate = new Color(1, 1, 1, 0)
		};
		center.AddChild(dialog);

		var frameBg = new Panel { MouseFilter = Control.MouseFilterEnum.Stop };
		frameBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		frameBg.OffsetTop = 36f;
		if (TexConfirmFrame != null)
		{
			frameBg.AddThemeStyleboxOverride("panel", new StyleBoxTexture
			{
				Texture = TexConfirmFrame,
				TextureMarginLeft = 68,
				TextureMarginTop = 68,
				TextureMarginRight = 68,
				TextureMarginBottom = 68
			});
		}
		else
		{
			frameBg.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.06f, 0.24f, 0.29f, 0.98f),
				BorderWidthLeft = 3,
				BorderWidthTop = 3,
				BorderWidthRight = 3,
				BorderWidthBottom = 3,
				BorderColor = new Color(0.96f, 0.78f, 0.34f, 1f),
				CornerRadiusTopLeft = 18,
				CornerRadiusTopRight = 18,
				CornerRadiusBottomRight = 18,
				CornerRadiusBottomLeft = 18
			});
		}
		dialog.AddChild(frameBg);

		var banner = new PanelContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			ZIndex = 2
		};
		banner.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		banner.OffsetLeft = -270f;
		banner.OffsetTop = -4f;
		banner.OffsetRight = 270f;
		banner.OffsetBottom = 86f;
		if (TexConfirmBanner != null)
		{
			banner.AddThemeStyleboxOverride("panel", new StyleBoxTexture
			{
				Texture = TexConfirmBanner,
				TextureMarginLeft = 64,
				TextureMarginTop = 18,
				TextureMarginRight = 64,
				TextureMarginBottom = 18,
				ContentMarginLeft = 44,
				ContentMarginRight = 44,
				ContentMarginTop = 10,
				ContentMarginBottom = 14
			});
		}
		else
		{
			banner.AddThemeStyleboxOverride("panel", CreateSoftFrostedStyle(new Color(0.76f, 0.44f, 0.12f, 0.98f), padH: 24f, padV: 10f, radius: 18));
		}
		dialog.AddChild(banner);

		var titleLbl = new Label
		{
			Text = string.IsNullOrWhiteSpace(title) ? "Xác nhận giao dịch" : title,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (SharedOrcishFont != null) titleLbl.AddThemeFontOverride("font", SharedOrcishFont);
		titleLbl.AddThemeFontSizeOverride("font_size", title != null && title.Length >= 22 ? 26 : 30);
		titleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.92f, 1f));
		titleLbl.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.11f, 0.01f, 0.98f));
		titleLbl.AddThemeConstantOverride("outline_size", 5);
		banner.AddChild(titleLbl);

		var bodyVBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		bodyVBox.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		bodyVBox.OffsetLeft = 72f;
		bodyVBox.OffsetTop = 106f;
		bodyVBox.OffsetRight = -72f;
		bodyVBox.OffsetBottom = -66f;
		bodyVBox.AddThemeConstantOverride("separation", 22);
		dialog.AddChild(bodyVBox);

		var msgRow = new HBoxContainer
		{
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		msgRow.AddThemeConstantOverride("separation", 18);
		bodyVBox.AddChild(msgRow);

		if (icon != null)
		{
			var iconBadge = new PanelContainer
			{
				CustomMinimumSize = new Vector2(88, 88),
				SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			iconBadge.AddThemeStyleboxOverride("panel", CreateSoftFrostedStyle(new Color(0.02f, 0.12f, 0.16f, 0.72f), padH: 10f, padV: 10f, radius: 18));
			var iconTex = new TextureRect
			{
				Texture = icon,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			iconBadge.AddChild(iconTex);
			msgRow.AddChild(iconBadge);
		}

		var msgLbl = new Label
		{
			Text = message,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			HorizontalAlignment = icon != null ? HorizontalAlignment.Left : HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		if (BodyFont != null) msgLbl.AddThemeFontOverride("font", BodyFont);
		msgLbl.AddThemeFontSizeOverride("font_size", 27);
		msgLbl.AddThemeColorOverride("font_color", new Color(0.95f, 0.99f, 0.97f, 0.98f));
		msgLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.11f, 0.14f, 0.92f));
		msgLbl.AddThemeConstantOverride("outline_size", 3);
		msgRow.AddChild(msgLbl);

		var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		btnRow.AddThemeConstantOverride("separation", 24);
		bodyVBox.AddChild(btnRow);

		bool closed = false;
		void Dismiss()
		{
			if (closed) return;
			closed = true;
			var outTw = layer.CreateTween().SetParallel(true);
			outTw.TweenProperty(dim, "color:a", 0f, 0.13f);
			outTw.TweenProperty(dialog, "scale", new Vector2(0.90f, 0.90f), 0.13f);
			outTw.TweenProperty(dialog, "modulate:a", 0f, 0.13f);
			outTw.Chain().TweenCallback(Callable.From(() =>
			{
				if (GodotObject.IsInstanceValid(layer)) layer.QueueFree();
			}));
		}

		bool showCancel = !string.IsNullOrWhiteSpace(cancelText);
		if (showCancel)
		{
			var cancelBtn = new Button
			{
				Text = cancelText,
				CustomMinimumSize = new Vector2(210, 66),
				FocusMode = Control.FocusModeEnum.None,
				MouseDefaultCursorShape = Control.CursorShape.PointingHand
			};
			if (SharedOrcishFont != null) cancelBtn.AddThemeFontOverride("font", SharedOrcishFont);
			cancelBtn.AddThemeFontSizeOverride("font_size", 28);
			cancelBtn.AddThemeColorOverride("font_color", new Color(1f, 0.97f, 0.94f, 1f));
			cancelBtn.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.04f, 0.04f, 0.98f));
			cancelBtn.AddThemeConstantOverride("outline_size", 4);
			StyleBox cancelStyle = TexCancelRedBtn != null
				? new StyleBoxTexture
				{
					Texture = TexCancelRedBtn,
					TextureMarginLeft = 38,
					TextureMarginTop = 0,
					TextureMarginRight = 38,
					TextureMarginBottom = 0,
					ContentMarginLeft = 24,
					ContentMarginRight = 24,
					ContentMarginTop = 12,
					ContentMarginBottom = 11
				}
				: CreateSoftFrostedStyle(new Color(0.58f, 0.15f, 0.17f, 0.94f), padH: 20f, padV: 10f, radius: 18);
			cancelBtn.AddThemeStyleboxOverride("normal", cancelStyle);
			cancelBtn.AddThemeStyleboxOverride("hover", cancelStyle);
			cancelBtn.AddThemeStyleboxOverride("pressed", cancelStyle);
			cancelBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
			cancelBtn.Pressed += Dismiss;
			UIButtonHelper.AttachBounceEffect(cancelBtn);
			btnRow.AddChild(cancelBtn);
		}

		var confirmBtn = new Button
		{
			Text = string.IsNullOrWhiteSpace(confirmText) ? "Xác nhận" : confirmText,
			CustomMinimumSize = new Vector2(showCancel ? 236 : 264, 66),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		if (SharedOrcishFont != null) confirmBtn.AddThemeFontOverride("font", SharedOrcishFont);
		confirmBtn.AddThemeFontSizeOverride("font_size", 28);
		confirmBtn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.95f, 1f));
		confirmBtn.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.22f, 0.06f, 0.98f));
		confirmBtn.AddThemeConstantOverride("outline_size", 5);
		if (TexConfirmGreenBtn != null)
		{
			var okStyle = new StyleBoxTexture
			{
				Texture = TexConfirmGreenBtn,
				TextureMarginLeft = 38,
				TextureMarginTop = 0,
				TextureMarginRight = 38,
				TextureMarginBottom = 0,
				ContentMarginLeft = 24,
				ContentMarginRight = 24,
				ContentMarginTop = 12,
				ContentMarginBottom = 11
			};
			confirmBtn.AddThemeStyleboxOverride("normal", okStyle);
			confirmBtn.AddThemeStyleboxOverride("hover", okStyle);
			confirmBtn.AddThemeStyleboxOverride("pressed", okStyle);
		}
		confirmBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		confirmBtn.Pressed += () =>
		{
			HapticMedium();
			Dismiss();
			onConfirm?.Invoke();
		};
		UIButtonHelper.AttachBounceEffect(confirmBtn);
		btnRow.AddChild(confirmBtn);

		dim.GuiInput += ev =>
		{
			bool tap = (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (ev is InputEventScreenTouch st && st.Pressed);
			if (tap)
			{
				dim.AcceptEvent();
				Dismiss();
			}
		};

		var inTw = layer.CreateTween().SetParallel(true);
		inTw.TweenProperty(dim, "color:a", 0.72f, 0.16f);
		inTw.TweenProperty(dialog, "scale", Vector2.One, 0.22f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		inTw.TweenProperty(dialog, "modulate:a", 1f, 0.16f);
	}
}

internal sealed partial class HoldRepeatController : Node
{
	private Button _btn;
	private Action _onStep;
	private bool _isSubscribed = false;
	private bool _holding = false;
	private float _heldSec = 0f;
	private float _repeatCooldown = 0f;

	public void Configure(Button btn, Action onStep)
	{
		Unsubscribe();
		_btn = btn;
		_onStep = onStep;
		if (IsInsideTree())
		{
			Subscribe();
		}
	}

	public override void _EnterTree()
	{
		Subscribe();
	}

	public override void _Ready()
	{
		Subscribe();
	}

	public override void _ExitTree()
	{
		_holding = false;
		Unsubscribe();
	}

	private void Subscribe()
	{
		if (_isSubscribed || _btn == null || !IsInstanceValid(_btn)) return;
		_btn.ButtonDown += OnDown;
		_btn.ButtonUp += OnUp;
		_btn.MouseExited += OnUp;
		_isSubscribed = true;
	}

	private void Unsubscribe()
	{
		if (!_isSubscribed) return;
		if (_btn != null && IsInstanceValid(_btn))
		{
			_btn.ButtonDown -= OnDown;
			_btn.ButtonUp -= OnUp;
			_btn.MouseExited -= OnUp;
		}
		_isSubscribed = false;
	}

	private void OnDown()
	{
		if (_btn == null || _btn.Disabled) return;
		_holding = true;
		_heldSec = 0f;
		_repeatCooldown = 0.34f;
		MobileUiHelper.HapticLight();
		_onStep?.Invoke();
	}

	private void OnUp()
	{
		_holding = false;
	}

	public override void _Process(double delta)
	{
		if (!_holding || !IsInstanceValid(_btn) || _btn.Disabled || !_btn.IsVisibleInTree())
		{
			_holding = false;
			return;
		}

		float dt = (float)delta;
		_heldSec += dt;
		_repeatCooldown -= dt;
		if (_repeatCooldown <= 0f)
		{
			MobileUiHelper.HapticLight();
			_onStep?.Invoke();
			// Tăng tốc dần theo thời gian nhấn giữ (0.13s -> 0.045s)
			float accel = Mathf.Clamp((_heldSec - 0.34f) / 1.8f, 0f, 1f);
			_repeatCooldown = Mathf.Lerp(0.13f, 0.045f, accel);
		}
	}
}

internal sealed partial class ElasticOverscrollController : Node
{
	private ScrollContainer _scroll;
	private Control _content;
	private float _maxPull = 104f;
	private Func<Task> _onPullRefresh;
	private bool _isRefreshing = false;
	private bool _crossedRefreshThreshold = false;

	private const float Resistance = 170f;
	private const float DragDeadzonePx = 9f;
	private const float RefreshTriggerPullPx = 66f;

	private bool _pointerActive = false;
	private bool _usingTouch = false;
	private int _activeTouchIndex = -1;
	private bool _dragEngaged = false;
	private Vector2 _pressPos;
	private Vector2 _lastPos;
	private float _rawPullY = 0f;
	private float _overscrollY = 0f;
	private float _springVelY = 0f;
	private float _inertiaVelY = 0f;
	private float _scrollExactY = 0f;
	private bool _isSpringingBack = false;
	private bool _appliedNonZeroOffset = false;

	public void Configure(ScrollContainer scroll, float maxPull, Func<Task> onPullRefresh = null)
	{
		_scroll = scroll;
		_maxPull = Mathf.Clamp(maxPull, 48f, 180f);
		_onPullRefresh = onPullRefresh;
	}

	public void SetPullRefreshCallback(Func<Task> onPullRefresh)
	{
		_onPullRefresh = onPullRefresh;
	}

	private void TrackSilentPullRefreshThreshold()
	{
		if (_onPullRefresh == null || _isRefreshing) return;
		if (_overscrollY >= RefreshTriggerPullPx && _pointerActive)
		{
			if (!_crossedRefreshThreshold)
			{
				_crossedRefreshThreshold = true;
				MobileUiHelper.HapticLight();
			}
		}
		else if (_overscrollY < RefreshTriggerPullPx * 0.8f)
		{
			_crossedRefreshThreshold = false;
		}
	}

	private async Task TriggerPullRefreshAsync()
	{
		if (_isRefreshing || _onPullRefresh == null) return;
		_isRefreshing = true;
		MobileUiHelper.HapticMedium();
		try
		{
			var task = _onPullRefresh();
			if (task != null) await task;
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[PullToRefresh] Lỗi làm mới: {ex.Message}");
		}
		finally
		{
			_isRefreshing = false;
			_crossedRefreshThreshold = false;
		}
	}

	private Control ResolveContent()
	{
		if (IsInstanceValid(_content) && _content.GetParent() == _scroll) return _content;
		_content = null;
		if (!IsInstanceValid(_scroll)) return null;

		int count = _scroll.GetChildCount();
		for (int i = 0; i < count; i++)
		{
			if (_scroll.GetChild(i) is Control c && c is not ScrollBar)
			{
				_content = c;
				break;
			}
		}
		return _content;
	}

	private bool IsPointInsideScrollAndUnblocked(Vector2 vpPos)
	{
		if (!IsInstanceValid(_scroll) || !_scroll.IsVisibleInTree()) return false;
		Vector2 localPos = _scroll.GetGlobalTransformWithCanvas().AffineInverse() * vpPos;
		if (!new Rect2(Vector2.Zero, _scroll.Size).HasPoint(localPos)) return false;

		var hovered = _scroll.GetViewport()?.GuiGetHoveredControl();
		if (hovered != null && hovered != _scroll && !_scroll.IsAncestorOf(hovered))
		{
			return false;
		}
		return true;
	}

	public override void _Input(InputEvent @event)
	{
		if (!IsInstanceValid(_scroll) || !_scroll.IsVisibleInTree())
		{
			ResetGesture();
			return;
		}

		var content = ResolveContent();
		if (content == null) return;

		if (@event is InputEventScreenTouch st)
		{
			if (st.Pressed)
			{
				if (!_pointerActive && IsPointInsideScrollAndUnblocked(st.Position))
				{
					BeginPointer(st.Position, isTouch: true, touchIndex: st.Index);
				}
			}
			else if (_pointerActive && _usingTouch && st.Index == _activeTouchIndex)
			{
				EndPointer();
			}
			return;
		}

		if (@event is InputEventScreenDrag sd)
		{
			if (_pointerActive && _usingTouch && sd.Index == _activeTouchIndex)
			{
				HandleDrag(sd.Position, isTouch: true);
			}
			return;
		}

		// Tránh xử lý trùng sự kiện chuột giả lập khi đang kéo bằng cảm ứng trên thiết bị di động
		if (_pointerActive && _usingTouch) return;

		if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
		{
			if (mb.Pressed)
			{
				if (!_pointerActive && IsPointInsideScrollAndUnblocked(mb.Position))
				{
					BeginPointer(mb.Position, isTouch: false, touchIndex: -1);
				}
			}
			else if (_pointerActive && !_usingTouch)
			{
				EndPointer();
			}
			return;
		}

		if (@event is InputEventMouseMotion mm && _pointerActive && !_usingTouch)
		{
			if ((mm.ButtonMask & MouseButtonMask.Left) == 0)
			{
				EndPointer();
				return;
			}
			HandleDrag(mm.Position, isTouch: false);
		}
	}

	private void BeginPointer(Vector2 pos, bool isTouch, int touchIndex)
	{
		_pointerActive = true;
		_usingTouch = isTouch;
		_activeTouchIndex = touchIndex;
		_dragEngaged = false;
		_pressPos = pos;
		_lastPos = pos;
		_isSpringingBack = false;
		_springVelY = 0f;
		_inertiaVelY = 0f;
		_scrollExactY = _scroll.ScrollVertical;

		// Nếu người chơi chạm lại ngay lúc đang đàn hồi về, giữ tiếp độ kéo hiện tại cho mượt
		if (Mathf.Abs(_overscrollY) > 0.5f)
		{
			float ratio = Mathf.Clamp(Mathf.Abs(_overscrollY) / _maxPull, 0f, 0.94f);
			_rawPullY = Mathf.Sign(_overscrollY) * Resistance * (ratio / (1f - ratio));
		}
		else
		{
			_rawPullY = 0f;
		}
	}

	private void HandleDrag(Vector2 pos, bool isTouch)
	{
		var content = ResolveContent();
		if (content == null) return;

		float dy = pos.Y - _lastPos.Y;
		_lastPos = pos;
		if (Mathf.Abs(dy) < 0.01f) return;

		if (!_dragEngaged)
		{
			Vector2 total = pos - _pressPos;
			if (Mathf.Abs(total.Y) < DragDeadzonePx) return;
			if (Mathf.Abs(total.X) > Mathf.Abs(total.Y) * 1.15f)
			{
				// Vuốt ngang -> không chặn cử chỉ ngang
				ResetGesture();
				return;
			}
			_dragEngaged = true;
			dy = total.Y;
		}

		MobileUiHelper.MarkScrollDraggedNow();

		float dt = Mathf.Max(0.008f, (float)GetProcessDeltaTime());
		_inertiaVelY = Mathf.Lerp(_inertiaVelY, dy / dt, 0.45f);

		float maxScroll = Mathf.Max(0f, content.Size.Y - _scroll.Size.Y);
		bool atTop = _scroll.ScrollVertical <= 0;
		bool atBottom = _scroll.ScrollVertical >= Mathf.FloorToInt(maxScroll);
		bool alreadyOver = Mathf.Abs(_rawPullY) > 0.5f;

		if (alreadyOver || (atTop && dy > 0f) || (atBottom && dy < 0f))
		{
			float prevRaw = _rawPullY;
			_rawPullY += dy;

			// Nếu kéo ngược lại qua mốc 0 vào vùng cuộn bình thường khi nội dung dài hơn khung
			if (maxScroll > 1f && ((prevRaw > 0f && _rawPullY < 0f) || (prevRaw < 0f && _rawPullY > 0f)))
			{
				float leftover = _rawPullY;
				_rawPullY = 0f;
				_overscrollY = 0f;
				if (!isTouch)
				{
					_scrollExactY = Mathf.Clamp(_scroll.ScrollVertical - leftover, 0f, maxScroll);
					_scroll.ScrollVertical = Mathf.RoundToInt(_scrollExactY);
				}
			}
			else
			{
				float absPull = Mathf.Abs(_rawPullY);
				_overscrollY = Mathf.Sign(_rawPullY) * _maxPull * (1f - 1f / (1f + absPull / Resistance));
			}
		}
		else if (!isTouch && maxScroll > 1f)
		{
			// Trên desktop, cho phép kéo chuột cuộn mượt như màn hình cảm ứng
			_scrollExactY = Mathf.Clamp(_scrollExactY - dy, 0f, maxScroll);
			_scroll.ScrollVertical = Mathf.RoundToInt(_scrollExactY);
		}
	}

	private void EndPointer()
	{
		bool wasEngaged = _dragEngaged;
		bool wasTouch = _usingTouch;
		_pointerActive = false;
		_usingTouch = false;
		_activeTouchIndex = -1;
		_dragEngaged = false;

		if (!wasEngaged) return;

		if (Mathf.Abs(_overscrollY) > 0.5f)
		{
			if (_onPullRefresh != null && _overscrollY >= RefreshTriggerPullPx && !_isRefreshing)
			{
				_ = TriggerPullRefreshAsync();
			}
			else if (Mathf.Abs(_overscrollY) > 54f)
			{
				MobileUiHelper.HapticLight();
			}
			_isSpringingBack = true;
			_springVelY = 0f;
			_inertiaVelY = 0f;
			_rawPullY = 0f;
		}
		else if (wasTouch)
		{
			// Trên mobile, ScrollContainer tự xử lý quán tính khi ở giữa danh sách
			_inertiaVelY = 0f;
		}
	}

	private void ResetGesture()
	{
		_pointerActive = false;
		_usingTouch = false;
		_activeTouchIndex = -1;
		_dragEngaged = false;
	}

	public override void _Process(double delta)
	{
		if (!IsInstanceValid(_scroll) || !_scroll.IsVisibleInTree())
		{
			if (_appliedNonZeroOffset)
			{
				_overscrollY = 0f;
				_rawPullY = 0f;
				_isSpringingBack = false;
				_inertiaVelY = 0f;
				_appliedNonZeroOffset = false;
			}
			return;
		}

		var content = ResolveContent();
		if (content == null) return;

		float dt = Mathf.Min(0.05f, (float)delta);

		// 1. Quán tính cuộn (desktop mouse fling) + tự bật nhẹ khi chạm biên
		if (!_pointerActive && !_isSpringingBack && Mathf.Abs(_inertiaVelY) > 25f)
		{
			float maxScroll = Mathf.Max(0f, content.Size.Y - _scroll.Size.Y);
			if (maxScroll <= 1f)
			{
				_inertiaVelY = 0f;
			}
			else
			{
				float nextY = _scrollExactY - _inertiaVelY * dt;
				if (nextY < 0f)
				{
					_scrollExactY = 0f;
					_scroll.ScrollVertical = 0;
					_overscrollY = Mathf.Clamp(-nextY * 0.45f, 0f, _maxPull * 0.45f);
					_isSpringingBack = true;
					_springVelY = 0f;
					_inertiaVelY = 0f;
				}
				else if (nextY > maxScroll)
				{
					_scrollExactY = maxScroll;
					_scroll.ScrollVertical = Mathf.RoundToInt(maxScroll);
					_overscrollY = -Mathf.Clamp((nextY - maxScroll) * 0.45f, 0f, _maxPull * 0.45f);
					_isSpringingBack = true;
					_springVelY = 0f;
					_inertiaVelY = 0f;
				}
				else
				{
					_scrollExactY = nextY;
					_scroll.ScrollVertical = Mathf.RoundToInt(_scrollExactY);
					_inertiaVelY *= Mathf.Exp(-6.8f * dt);
				}
			}
		}

		// 2. Đàn hồi lò xo (damped spring) trả về vị trí 0 êm ái khi thả tay
		if (_isSpringingBack)
		{
			const float stiffness = 210f;
			const float damping = 26f;
			float accel = -stiffness * _overscrollY - damping * _springVelY;
			_springVelY += accel * dt;
			_overscrollY += _springVelY * dt;

			if (Mathf.Abs(_overscrollY) < 0.35f && Mathf.Abs(_springVelY) < 2.5f)
			{
				_overscrollY = 0f;
				_springVelY = 0f;
				_isSpringingBack = false;
			}
		}

		// 3. Áp dụng độ dịch thị giác lên nội dung bên trong ScrollContainer
		if (Mathf.Abs(_overscrollY) > 0.05f)
		{
			content.Position = new Vector2(content.Position.X, -_scroll.ScrollVertical + _overscrollY);
			_appliedNonZeroOffset = true;
		}
		else if (_appliedNonZeroOffset)
		{
			content.Position = new Vector2(content.Position.X, -_scroll.ScrollVertical);
			_appliedNonZeroOffset = false;
		}

		TrackSilentPullRefreshThreshold();
	}
}

internal sealed partial class GlobalMobileUxController : Node
{
	private static Font BannerFont => MobileUiHelper.BoldFont;
	private CanvasLayer _netLayer;
	private PanelContainer _netBanner;
	private Label _netLabel;
	private Button _netRetryBtn;
	private StyleBoxFlat _netOfflineStyle;
	private StyleBoxFlat _netOnlineStyle;
	private Tween _netTween;
	private bool _isRetrying = false;

	public override void _Ready()
	{
		ApiClient.NetworkErrorOccurred += OnNetworkOffline;
		ApiClient.NetworkRecovered += OnNetworkRecovered;
	}

	public override void _ExitTree()
	{
		ApiClient.NetworkErrorOccurred -= OnNetworkOffline;
		ApiClient.NetworkRecovered -= OnNetworkRecovered;
		if (IsInstanceValid(_netLayer)) _netLayer.QueueFree();
	}

	private void EnsureNetworkBanner()
	{
		if (IsInstanceValid(_netBanner)) return;
		var root = GetTree()?.Root;
		if (root == null) return;

		_netLayer = new CanvasLayer { Name = "GlobalNetworkStatusLayer", Layer = 130 };
		root.AddChild(_netLayer);

		_netOfflineStyle = MobileUiHelper.CreateSoftFrostedStyle(new Color(0.42f, 0.10f, 0.12f, 0.88f), padH: 28f, padV: 12f, radius: 24);
		_netOnlineStyle = MobileUiHelper.CreateSoftFrostedStyle(new Color(0.08f, 0.34f, 0.20f, 0.88f), padH: 28f, padV: 12f, radius: 24);

		_netBanner = new PanelContainer
		{
			Name = "NetworkStatusBanner",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_netBanner.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
		_netBanner.OffsetLeft = -440f;
		_netBanner.OffsetRight = 440f;
		_netBanner.OffsetTop = 18f;
		_netBanner.OffsetBottom = 84f;
		_netBanner.AddThemeStyleboxOverride("panel", _netOfflineStyle);
		_netLayer.AddChild(_netBanner);

		var hbox = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		hbox.AddThemeConstantOverride("separation", 16);
		_netBanner.AddChild(hbox);

		_netLabel = new Label
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center,
			Text = "Mất kết nối máy chủ — kiểm tra mạng rồi thử lại"
		};
		if (BannerFont != null) _netLabel.AddThemeFontOverride("font", BannerFont);
		_netLabel.AddThemeFontSizeOverride("font_size", 24);
		_netLabel.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.94f, 1f));
		_netLabel.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.02f, 0.02f, 0.86f));
		_netLabel.AddThemeConstantOverride("outline_size", 3);
		hbox.AddChild(_netLabel);

		_netRetryBtn = new Button
		{
			Text = "Thử lại",
			CustomMinimumSize = new Vector2(132, 46),
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		if (BannerFont != null) _netRetryBtn.AddThemeFontOverride("font", BannerFont);
		_netRetryBtn.AddThemeFontSizeOverride("font_size", 23);
		_netRetryBtn.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
		_netRetryBtn.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.12f, 0.02f, 0.95f));
		_netRetryBtn.AddThemeConstantOverride("outline_size", 4);
		var retryTex = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_modal_tab_active.png");
		StyleBox retryStyle = retryTex != null
			? new StyleBoxTexture
			{
				Texture = retryTex,
				TextureMarginLeft = 28,
				TextureMarginTop = 14,
				TextureMarginRight = 28,
				TextureMarginBottom = 14,
				ContentMarginLeft = 14,
				ContentMarginRight = 14
			}
			: MobileUiHelper.CreateSoftFrostedStyle(new Color(0.84f, 0.56f, 0.14f, 0.95f), padH: 14f, padV: 6f, radius: 14);
		_netRetryBtn.AddThemeStyleboxOverride("normal", retryStyle);
		_netRetryBtn.AddThemeStyleboxOverride("hover", retryStyle);
		_netRetryBtn.AddThemeStyleboxOverride("pressed", retryStyle);
		_netRetryBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		_netRetryBtn.Pressed += OnRetryPressed;
		hbox.AddChild(_netRetryBtn);
	}

	private void OnNetworkOffline(string message)
	{
		if (!IsInsideTree()) return;
		EnsureNetworkBanner();
		if (!IsInstanceValid(_netBanner)) return;

		_netTween?.Kill();
		_netBanner.AddThemeStyleboxOverride("panel", _netOfflineStyle);
		if (_netLabel != null)
		{
			_netLabel.HorizontalAlignment = HorizontalAlignment.Left;
			_netLabel.Text = "Mất kết nối máy chủ — kiểm tra mạng rồi thử lại";
		}
		if (_netRetryBtn != null)
		{
			_netRetryBtn.Visible = true;
			_netRetryBtn.Disabled = false;
			_netRetryBtn.Text = "Thử lại";
		}
		_netBanner.Visible = true;
		_netBanner.Modulate = new Color(1, 1, 1, 0);
		_netBanner.OffsetTop = -40f;
		_netBanner.OffsetBottom = 22f;

		_netTween = CreateTween().SetParallel(true);
		_netTween.TweenProperty(_netBanner, "modulate:a", 1f, 0.22f);
		_netTween.TweenProperty(_netBanner, "offset_top", 16f, 0.24f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		_netTween.TweenProperty(_netBanner, "offset_bottom", 78f, 0.24f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	private void OnNetworkRecovered()
	{
		if (!IsInsideTree() || !IsInstanceValid(_netBanner) || !_netBanner.Visible) return;
		_netTween?.Kill();
		_netBanner.AddThemeStyleboxOverride("panel", _netOnlineStyle);
		if (_netLabel != null)
		{
			_netLabel.HorizontalAlignment = HorizontalAlignment.Center;
			_netLabel.Text = "✓ Đã khôi phục kết nối máy chủ!";
		}
		if (_netRetryBtn != null) _netRetryBtn.Visible = false;

		_netTween = CreateTween();
		_netTween.TweenInterval(2.0f);
		_netTween.TweenProperty(_netBanner, "modulate:a", 0f, 0.28f);
		_netTween.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(_netBanner)) _netBanner.Visible = false;
		}));
	}

	private async void OnRetryPressed()
	{
		if (_isRetrying) return;
		var api = ApiClient.Instance;
		if (api == null) return;
		_isRetrying = true;
		MobileUiHelper.HapticLight();
		if (IsInstanceValid(_netRetryBtn))
		{
			_netRetryBtn.Disabled = true;
			_netRetryBtn.Text = "Đang thử...";
		}
		bool ok = await api.CheckConnectivityAsync();
		_isRetrying = false;
		if (!ok && IsInstanceValid(_netRetryBtn))
		{
			_netRetryBtn.Disabled = false;
			_netRetryBtn.Text = "Thử lại";
		}
	}
	public override void _Input(InputEvent @event)
	{
		var vp = GetViewport();
		if (vp == null) return;

		Control focusOwner = vp.GuiGetFocusOwner();
		if (focusOwner == null || !IsInstanceValid(focusOwner)) return;
		if (focusOwner is not LineEdit && focusOwner is not TextEdit) return;

		if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
		{
			focusOwner.ReleaseFocus();
			DisplayServer.VirtualKeyboardHide();
			vp.SetInputAsHandled();
			return;
		}

		Vector2 tapPos;
		if (@event is InputEventScreenTouch st && st.Pressed)
		{
			tapPos = st.Position;
		}
		else if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
		{
			tapPos = mb.Position;
		}
		else
		{
			return;
		}

		Vector2 localPos = focusOwner.GetGlobalTransformWithCanvas().AffineInverse() * tapPos;
		bool insideFocusedInput = new Rect2(Vector2.Zero, focusOwner.Size).HasPoint(localPos);
		if (!insideFocusedInput)
		{
			// Nếu ngón tay chạm vào 1 nút bấm (Gửi, Đăng nhập, Xác nhận...), KHÔNG giật focus ngay lúc Press
			// để khung né bàn phím không tụt xuống làm hụt sự kiện Pressed lúc nhấc ngón tay.
			Control hovered = vp.GuiGetHoveredControl();
			bool hittingButton = hovered is BaseButton || HasVisibleButtonAtPoint(GetTree()?.Root, tapPos);
			if (hittingButton)
			{
				CallDeferred(MethodName.ReleaseFocusAfterButtonTap, focusOwner);
				return;
			}

			MobileUiHelper.MarkKeyboardDismissedThisFrame();
			focusOwner.ReleaseFocus();
			CallDeferred(MethodName.HideKeyboardIfNoTextInputFocused);
		}
	}

	private static bool HasVisibleButtonAtPoint(Node node, Vector2 vpPos)
	{
		if (node == null || !IsInstanceValid(node)) return false;
		if (node is CanvasItem ci && !ci.Visible) return false;

		if (node is BaseButton btn && !btn.Disabled && btn.MouseFilter != Control.MouseFilterEnum.Ignore && btn.IsVisibleInTree())
		{
			if (btn.GetGlobalRect().HasPoint(vpPos)) return true;
		}

		int count = node.GetChildCount();
		for (int i = count - 1; i >= 0; i--)
		{
			if (HasVisibleButtonAtPoint(node.GetChild(i), vpPos)) return true;
		}
		return false;
	}

	private void ReleaseFocusAfterButtonTap(Control previousFocus)
	{
		// Giữ nguyên focus thêm 1 frame ngắn để sự kiện nút bấm hoàn tất trọn vẹn trước khi hạ bàn phím
		var tree = GetTree();
		if (tree == null) return;
		var timer = tree.CreateTimer(0.16);
		timer.Timeout += () =>
		{
			var vp = GetViewport();
			if (vp == null) return;
			var current = vp.GuiGetFocusOwner();
			if (current == previousFocus && IsInstanceValid(current))
			{
				current.ReleaseFocus();
				DisplayServer.VirtualKeyboardHide();
			}
		};
	}

	private void HideKeyboardIfNoTextInputFocused()
	{
		var vp = GetViewport();
		var currentFocus = vp?.GuiGetFocusOwner();
		if (currentFocus is LineEdit || currentFocus is TextEdit) return;
		DisplayServer.VirtualKeyboardHide();
	}
}

internal sealed partial class SafeAreaWatcher : Node
{
	private Action _onChanged;
	private Rect2I _lastSafeArea = new(-1, -1, -1, -1);
	private Vector2I _lastWindowSize = new(-1, -1);
	private double _accum = 0.0;

	public void Configure(Action onChanged)
	{
		_onChanged = onChanged;
	}

	public override void _Ready()
	{
		CheckAndNotify();
	}

	public override void _Process(double delta)
	{
		_accum += delta;
		if (_accum < 0.30) return;
		_accum = 0.0;
		CheckAndNotify();
	}

	private void CheckAndNotify()
	{
		Rect2I currentSafe = DisplayServer.GetDisplaySafeArea();
		Vector2I currentWin = DisplayServer.WindowGetSize();
		if (currentSafe != _lastSafeArea || currentWin != _lastWindowSize)
		{
			_lastSafeArea = currentSafe;
			_lastWindowSize = currentWin;
			_onChanged?.Invoke();
		}
	}
}

internal sealed partial class KeyboardAvoidanceController : Node
{
	private Control _target;
	private List<Control> _inputs;
	private bool _hasObservedNativeKbHeight = false;
	private float _currentShift = 0f;
	private float _unfocusHoldTimer = 0f;
	private bool _hasCapturedBase = false;
	private float _baseOffsetTop = 0f;
	private float _baseOffsetBottom = 0f;

	public void Configure(Control target, List<Control> inputs)
	{
		_target = target;
		_inputs = inputs;
	}

	public override void _Process(double delta)
	{
		if (!IsInstanceValid(_target) || _inputs == null || _inputs.Count == 0) return;
		if (!_target.IsVisibleInTree())
		{
			ResetShiftImmediate();
			return;
		}

		var vp = _target.GetViewport();
		if (vp == null) return;

		Control focused = vp.GuiGetFocusOwner();
		bool isTextInput = focused is LineEdit || focused is TextEdit;
		bool isTrackedFocused = false;
		if (isTextInput && IsInstanceValid(focused) && focused.IsVisibleInTree())
		{
			for (int i = 0; i < _inputs.Count; i++)
			{
				if (_inputs[i] == focused)
				{
					isTrackedFocused = true;
					break;
				}
			}
		}

		int kbHeightPx = DisplayServer.VirtualKeyboardGetHeight();
		if (kbHeightPx > 0)
		{
			_hasObservedNativeKbHeight = true;
		}

		Vector2 vpSize = vp.GetVisibleRect().Size;
		Vector2I winSize = DisplayServer.WindowGetSize();

		float kbHeightVp = 0f;
		if (kbHeightPx > 0 && winSize.Y > 0)
		{
			kbHeightVp = kbHeightPx * (vpSize.Y / winSize.Y);
		}
		else if (MobileUiHelper.IsMobilePlatform && isTrackedFocused && !_hasObservedNativeKbHeight)
		{
			// Fallback an toàn cho máy Android (MIUI/HyperOS) chế độ immersive trả về 0 dù bàn phím đang mở
			kbHeightVp = vpSize.Y * 0.50f;
		}

		float desiredShift = 0f;
		if (isTrackedFocused && kbHeightVp > 0f)
		{
			_unfocusHoldTimer = 0.24f;
			Rect2 rect = focused.GetGlobalRect();
			float unshiftedTop = rect.Position.Y + _currentShift;
			float unshiftedBottom = rect.End.Y + _currentShift;

			float safeBottomY = Mathf.Max(120f, vpSize.Y - kbHeightVp - 40f);
			if (unshiftedBottom > safeBottomY)
			{
				desiredShift = unshiftedBottom - safeBottomY;
			}

			// Không đẩy ô nhập vượt quá mép trên màn hình
			float maxShift = Mathf.Max(0f, unshiftedTop - 36f);
			desiredShift = Mathf.Min(desiredShift, maxShift);
		}
		else if (_currentShift > 0.5f && _unfocusHoldTimer > 0f)
		{
			// Giữ khung đứng yên ~0.24s sau khi nhả focus để người chơi bấm nút Gửi/Xác nhận 1 chạm ăn ngay
			_unfocusHoldTimer = Mathf.Max(0f, _unfocusHoldTimer - (float)delta);
			desiredShift = _currentShift;
		}

		if (desiredShift <= 0.5f && _currentShift <= 0.5f)
		{
			ResetShiftImmediate();
			return;
		}

		if (!_hasCapturedBase)
		{
			_baseOffsetTop = _target.OffsetTop;
			_baseOffsetBottom = _target.OffsetBottom;
			_hasCapturedBase = true;
		}

		float lerpFactor = Mathf.Min(1f, (float)delta * 15f);
		float nextShift = Mathf.Abs(desiredShift - _currentShift) < 0.5f
			? desiredShift
			: Mathf.Lerp(_currentShift, desiredShift, lerpFactor);

		if (!Mathf.IsEqualApprox(nextShift, _currentShift))
		{
			_currentShift = nextShift;
			_target.OffsetTop = _baseOffsetTop - _currentShift;
			_target.OffsetBottom = _baseOffsetBottom - _currentShift;
		}

		if (_currentShift <= 0.01f && desiredShift <= 0.01f)
		{
			ResetShiftImmediate();
		}
	}

	private void ResetShiftImmediate()
	{
		if (_hasCapturedBase && IsInstanceValid(_target))
		{
			_target.OffsetTop = _baseOffsetTop;
			_target.OffsetBottom = _baseOffsetBottom;
		}
		_currentShift = 0f;
		_unfocusHoldTimer = 0f;
		_hasCapturedBase = false;
	}
}

internal sealed partial class AutoHideScrollbarController : Node
{
	private ScrollContainer _scroll;
	private ScrollBar _vBar;
	private ScrollBar _hBar;
	private int _lastScrollV = int.MinValue;
	private int _lastScrollH = int.MinValue;
	private float _hideCountdown = 0f;
	private float _currentAlpha = 0f;

	public void Configure(ScrollContainer scroll)
	{
		_scroll = scroll;
	}

	public override void _Ready()
	{
		if (!IsInstanceValid(_scroll)) return;
		_vBar = _scroll.GetVScrollBar();
		_hBar = _scroll.GetHScrollBar();
		_lastScrollV = _scroll.ScrollVertical;
		_lastScrollH = _scroll.ScrollHorizontal;
		ApplyAlpha(0f);
	}

	public override void _Input(InputEvent @event)
	{
		if (!IsInstanceValid(_scroll) || !_scroll.IsVisibleInTree()) return;
		bool isScrollGesture = @event is InputEventScreenDrag
			|| (@event is InputEventMouseButton mb && (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown))
			|| (@event is InputEventMouseMotion mm && (mm.ButtonMask & MouseButtonMask.Left) != 0);
		if (!isScrollGesture) return;

		Vector2 vpPos = @event switch
		{
			InputEventScreenDrag sd => sd.Position,
			InputEventMouseButton m => m.Position,
			InputEventMouseMotion mo => mo.Position,
			_ => Vector2.Zero
		};
		Vector2 localPos = _scroll.GetGlobalTransformWithCanvas().AffineInverse() * vpPos;
		if (new Rect2(Vector2.Zero, _scroll.Size).HasPoint(localPos))
		{
			RevealTemporarily();
		}
	}

	public override void _Process(double delta)
	{
		if (!IsInstanceValid(_scroll) || !_scroll.IsVisibleInTree())
		{
			if (_currentAlpha > 0.001f) ApplyAlpha(0f);
			return;
		}

		if (_scroll.ScrollVertical != _lastScrollV || _scroll.ScrollHorizontal != _lastScrollH)
		{
			_lastScrollV = _scroll.ScrollVertical;
			_lastScrollH = _scroll.ScrollHorizontal;
			RevealTemporarily();
		}

		float dt = (float)delta;
		if (_hideCountdown > 0f)
		{
			_hideCountdown = Mathf.Max(0f, _hideCountdown - dt);
			float nextA = Mathf.MoveToward(_currentAlpha, 1f, dt * 8.0f);
			if (!Mathf.IsEqualApprox(nextA, _currentAlpha)) ApplyAlpha(nextA);
		}
		else if (_currentAlpha > 0.001f)
		{
			float nextA = Mathf.MoveToward(_currentAlpha, 0f, dt * 2.4f);
			ApplyAlpha(nextA);
		}
	}

	private void RevealTemporarily()
	{
		_hideCountdown = 0.85f;
	}

	private void ApplyAlpha(float alpha)
	{
		_currentAlpha = alpha;
		if (IsInstanceValid(_vBar)) _vBar.Modulate = new Color(1f, 1f, 1f, alpha);
		if (IsInstanceValid(_hBar)) _hBar.Modulate = new Color(1f, 1f, 1f, alpha);
	}
}

public static partial class MobileUiHelper
{
	private static CanvasLayer _holdTooltipLayer;
	private static PanelContainer _holdTooltipBox;
	private static Label _holdTooltipTitle;
	private static Label _holdTooltipDesc;
	private static ulong _lastHoldTooltipHiddenMs = 0;

	/// <summary>
	/// Trả về true nếu người chơi vừa xem tooltip bằng thao tác nhấn giữ (hoặc tooltip đang mở),
	/// giúp chặn click mua/chọn nhầm khi nhấc ngón tay khỏi thẻ.
	/// </summary>
	public static bool WasHoldTooltipTriggeredRecently(ulong windowMs = 380)
	{
		if (GodotObject.IsInstanceValid(_holdTooltipBox) && _holdTooltipBox.Visible) return true;
		ulong now = Time.GetTicksMsec();
		return _lastHoldTooltipHiddenMs > 0 && now >= _lastHoldTooltipHiddenMs && (now - _lastHoldTooltipHiddenMs) <= windowMs;
	}

	/// <summary>
	/// Gắn popover xem chi tiết khi nhấn giữ (đè tay >= 0.24s) cho mọi thẻ phần thưởng / vật phẩm trên toàn game.
	/// Không chặn cử chỉ cuộn danh sách (hủy ngay nếu ngón tay kéo > 16px).
	/// </summary>
	public static void AttachHoldTooltip(Control target, string title, string description = null)
	{
		if (target == null || string.IsNullOrWhiteSpace(title)) return;
		if (target.MouseFilter == Control.MouseFilterEnum.Ignore)
		{
			target.MouseFilter = Control.MouseFilterEnum.Pass;
		}
		target.TooltipText = string.IsNullOrWhiteSpace(description) ? title : $"{title} — {description}";

		var existing = target.GetNodeOrNull<HoldTooltipTrigger>("_HoldTooltipTrigger");
		if (existing != null)
		{
			existing.UpdateText(title, description);
			return;
		}

		var trigger = new HoldTooltipTrigger
		{
			Name = "_HoldTooltipTrigger"
		};
		trigger.Configure(target, title, description);
		target.AddChild(trigger);
	}

	internal static void ShowHoldTooltipFor(Control anchor, string title, string description)
	{
		if (!GodotObject.IsInstanceValid(anchor) || !anchor.IsInsideTree()) return;
		var root = anchor.GetTree()?.Root;
		if (root == null) return;

		if (!GodotObject.IsInstanceValid(_holdTooltipLayer))
		{
			_holdTooltipLayer = new CanvasLayer
			{
				Name = "GlobalHoldTooltipLayer",
				Layer = 126
			};
			root.AddChild(_holdTooltipLayer);

			_holdTooltipBox = new PanelContainer
			{
				MouseFilter = Control.MouseFilterEnum.Ignore,
				Visible = false
			};
			_holdTooltipBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.03f, 0.14f, 0.17f, 0.96f),
				BorderColor = new Color(0.95f, 0.78f, 0.36f, 0.95f),
				BorderWidthLeft = 2,
				BorderWidthTop = 2,
				BorderWidthRight = 2,
				BorderWidthBottom = 2,
				CornerRadiusTopLeft = 14,
				CornerRadiusTopRight = 14,
				CornerRadiusBottomRight = 14,
				CornerRadiusBottomLeft = 14,
				ContentMarginLeft = 18,
				ContentMarginTop = 10,
				ContentMarginRight = 18,
				ContentMarginBottom = 10,
				ShadowColor = new Color(0, 0, 0, 0.42f),
				ShadowSize = 10,
				ShadowOffset = new Vector2(0, 4)
			});
			_holdTooltipLayer.AddChild(_holdTooltipBox);

			var vbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			vbox.AddThemeConstantOverride("separation", 4);
			_holdTooltipBox.AddChild(vbox);

			_holdTooltipTitle = new Label
			{
				HorizontalAlignment = HorizontalAlignment.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			_holdTooltipTitle.AddThemeFontOverride("font", DisplayFont);
			_holdTooltipTitle.AddThemeFontSizeOverride("font_size", 24);
			_holdTooltipTitle.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.62f, 1f));
			vbox.AddChild(_holdTooltipTitle);

			_holdTooltipDesc = new Label
			{
				HorizontalAlignment = HorizontalAlignment.Center,
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				CustomMinimumSize = new Vector2(240f, 0f),
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			_holdTooltipDesc.AddThemeFontOverride("font", BodyFont);
			_holdTooltipDesc.AddThemeFontSizeOverride("font_size", 20);
			_holdTooltipDesc.AddThemeColorOverride("font_color", new Color(0.92f, 0.96f, 0.95f, 0.94f));
			vbox.AddChild(_holdTooltipDesc);
		}

		_holdTooltipTitle.Text = title;
		bool hasDesc = !string.IsNullOrWhiteSpace(description);
		_holdTooltipDesc.Visible = hasDesc;
		_holdTooltipDesc.Text = description ?? string.Empty;
		_holdTooltipBox.Visible = true;
		_holdTooltipBox.ResetSize();

		Transform2D canvasXform = anchor.GetGlobalTransformWithCanvas();
		Vector2 aPos = canvasXform * Vector2.Zero;
		Vector2 aEnd = canvasXform * anchor.Size;
		Rect2 rect = new Rect2(
			Mathf.Min(aPos.X, aEnd.X),
			Mathf.Min(aPos.Y, aEnd.Y),
			Mathf.Abs(aEnd.X - aPos.X),
			Mathf.Abs(aEnd.Y - aPos.Y));
		Vector2 boxSize = _holdTooltipBox.GetCombinedMinimumSize();
		Vector2 vpSize = anchor.GetViewportRect().Size;

		float x = Mathf.Clamp(rect.Position.X + (rect.Size.X - boxSize.X) * 0.5f, 16f, Mathf.Max(16f, vpSize.X - boxSize.X - 16f));
		float y = rect.Position.Y - boxSize.Y - 12f;
		if (y < 16f) y = rect.Position.Y + rect.Size.Y + 12f;
		y = Mathf.Clamp(y, 16f, Mathf.Max(16f, vpSize.Y - boxSize.Y - 16f));

		_holdTooltipBox.Position = new Vector2(x, y);
		_holdTooltipBox.Modulate = new Color(1f, 1f, 1f, 0f);
		var tw = _holdTooltipBox.CreateTween();
		tw.TweenProperty(_holdTooltipBox, "modulate:a", 1f, 0.10f);
	}

	internal static void HideHoldTooltip()
	{
		if (GodotObject.IsInstanceValid(_holdTooltipBox) && _holdTooltipBox.Visible)
		{
			_holdTooltipBox.Visible = false;
			_lastHoldTooltipHiddenMs = Time.GetTicksMsec();
		}
	}
}

internal partial class HoldTooltipTrigger : Node
{
	private const float HoldSeconds = 0.24f;
	private Control _target;
	private string _title;
	private string _desc;
	private bool _isSubscribed;
	private bool _pressing;
	private bool _shown;
	private float _elapsed;
	private Vector2 _startPos;

	public void Configure(Control target, string title, string desc)
	{
		Unsubscribe();
		_target = target;
		_title = title;
		_desc = desc;
		if (IsInsideTree())
		{
			Subscribe();
		}
	}

	public void UpdateText(string title, string desc)
	{
		_title = title;
		_desc = desc;
	}

	public override void _EnterTree()
	{
		Subscribe();
	}

	public override void _Ready()
	{
		Subscribe();
	}

	public override void _ExitTree()
	{
		_pressing = false;
		if (_shown)
		{
			_shown = false;
			MobileUiHelper.HideHoldTooltip();
		}
		Unsubscribe();
	}

	private void Subscribe()
	{
		if (_isSubscribed || _target == null || !IsInstanceValid(_target)) return;
		_target.GuiInput += OnTargetGuiInput;
		_isSubscribed = true;
	}

	private void Unsubscribe()
	{
		if (!_isSubscribed) return;
		if (_target != null && IsInstanceValid(_target))
		{
			_target.GuiInput -= OnTargetGuiInput;
		}
		_isSubscribed = false;
	}

	private void OnTargetGuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
		{
			if (mb.Pressed) StartPress(mb.GlobalPosition);
			else EndPress();
		}
		else if (@event is InputEventScreenTouch st)
		{
			if (st.Pressed) StartPress(st.Position);
			else EndPress();
		}
	}

	public override void _Input(InputEvent @event)
	{
		if (!_pressing) return;
		if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && !mb.Pressed)
		{
			EndPress();
		}
		else if (@event is InputEventScreenTouch st && !st.Pressed)
		{
			EndPress();
		}
		else if (@event is InputEventMouseMotion mm && _startPos.DistanceTo(mm.Position) > 16f && !_shown)
		{
			EndPress();
		}
		else if (@event is InputEventScreenDrag sd && _startPos.DistanceTo(sd.Position) > 16f && !_shown)
		{
			EndPress();
		}
	}

	public override void _Process(double delta)
	{
		if (!_pressing || _shown) return;
		if (!IsInstanceValid(_target) || !_target.IsVisibleInTree())
		{
			EndPress();
			return;
		}
		_elapsed += (float)delta;
		if (_elapsed >= HoldSeconds)
		{
			_shown = true;
			MobileUiHelper.HapticLight();
			MobileUiHelper.ShowHoldTooltipFor(_target, _title, _desc);
		}
	}

	private void StartPress(Vector2 pos)
	{
		_pressing = true;
		_shown = false;
		_elapsed = 0f;
		_startPos = pos;
	}

	private void EndPress()
	{
		_pressing = false;
		if (_shown)
		{
			_shown = false;
			MobileUiHelper.HideHoldTooltip();
		}
	}
}
