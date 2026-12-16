package com.clashofturf.notifications;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.os.Build;
import android.util.Log;

/**
 * Tạo 3 kênh thông báo Android 8+ chuẩn game thương mại và hiển thị thông báo lên thanh trạng thái.
 */
public final class NotificationChannelHelper {
    private static final String TAG = "MarketNotifications";

    public static final String CHANNEL_DAILY_REWARDS = "daily_rewards";
    public static final String CHANNEL_MARKET_SOCIAL = "market_social";
    public static final String CHANNEL_EVENTS_SYSTEM = "events_system";

    public static final String EXTRA_ROUTE = "market_notification_route";
    private static final int ACCENT_COLOR_GOLD = 0xFFD49B2A;

    private NotificationChannelHelper() {}

    public static void ensureChannels(Context context) {
        if (context == null || Build.VERSION.SDK_INT < Build.VERSION_CODES.O) {
            return;
        }
        NotificationManager nm = (NotificationManager) context.getSystemService(Context.NOTIFICATION_SERVICE);
        if (nm == null) {
            return;
        }

        NotificationChannel daily = new NotificationChannel(
                CHANNEL_DAILY_REWARDS,
                "Quà tặng & Điểm danh",
                NotificationManager.IMPORTANCE_DEFAULT
        );
        daily.setDescription("Nhắc điểm danh 14 ngày, Túi Quà chưa mở và Vé Rương May Mắn");
        daily.enableVibration(true);

        NotificationChannel marketSocial = new NotificationChannel(
                CHANNEL_MARKET_SOCIAL,
                "Chợ phiên & Kết bạn",
                NotificationManager.IMPORTANCE_HIGH
        );
        marketSocial.setDescription("Thông báo sạp Chợ phiên bán được hàng và lời mời kết bạn mới");
        marketSocial.enableVibration(true);

        NotificationChannel eventsSystem = new NotificationChannel(
                CHANNEL_EVENTS_SYSTEM,
                "Sự kiện & Hệ thống",
                NotificationManager.IMPORTANCE_DEFAULT
        );
        eventsSystem.setDescription("Sự kiện mới, Giftcode, mùa giải mới và thông báo bảo trì");
        eventsSystem.enableVibration(true);

        nm.createNotificationChannel(daily);
        nm.createNotificationChannel(marketSocial);
        nm.createNotificationChannel(eventsSystem);
    }

    public static String normalizeChannelId(String channelId) {
        if (CHANNEL_DAILY_REWARDS.equals(channelId)) return CHANNEL_DAILY_REWARDS;
        if (CHANNEL_MARKET_SOCIAL.equals(channelId)) return CHANNEL_MARKET_SOCIAL;
        return CHANNEL_EVENTS_SYSTEM;
    }

    public static boolean hasPostNotificationPermission(Context context) {
        if (context == null) return false;
        if (Build.VERSION.SDK_INT >= 33) {
            int status = context.checkSelfPermission("android.permission.POST_NOTIFICATIONS");
            if (status != PackageManager.PERMISSION_GRANTED) {
                return false;
            }
        }
        NotificationManager nm = (NotificationManager) context.getSystemService(Context.NOTIFICATION_SERVICE);
        return nm == null || nm.areNotificationsEnabled();
    }

    public static void showNotification(
            Context context,
            int notificationId,
            String title,
            String body,
            String channelId,
            String route
    ) {
        if (context == null) return;
        if (!hasPostNotificationPermission(context)) {
            Log.d(TAG, "Bỏ qua thông báo #" + notificationId + " vì chưa được cấp quyền POST_NOTIFICATIONS.");
            return;
        }

        ensureChannels(context);
        String resolvedChannel = normalizeChannelId(channelId);

        NotificationManager nm = (NotificationManager) context.getSystemService(Context.NOTIFICATION_SERVICE);
        if (nm == null) return;

        Intent launchIntent = context.getPackageManager().getLaunchIntentForPackage(context.getPackageName());
        if (launchIntent == null) {
            launchIntent = new Intent(Intent.ACTION_MAIN);
            launchIntent.addCategory(Intent.CATEGORY_LAUNCHER);
            launchIntent.setPackage(context.getPackageName());
        }
        launchIntent.addFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP | Intent.FLAG_ACTIVITY_SINGLE_TOP | Intent.FLAG_ACTIVITY_NEW_TASK);
        if (route != null && !route.isEmpty()) {
            launchIntent.putExtra(EXTRA_ROUTE, route);
        }

        int piFlags = PendingIntent.FLAG_UPDATE_CURRENT;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
            piFlags |= PendingIntent.FLAG_IMMUTABLE;
        }
        PendingIntent contentIntent = PendingIntent.getActivity(
                context,
                notificationId,
                launchIntent,
                piFlags
        );

        int smallIconRes = resolveSmallIconRes(context);

        Notification.Builder builder;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            builder = new Notification.Builder(context, resolvedChannel);
        } else {
            builder = new Notification.Builder(context);
            builder.setPriority(
                    CHANNEL_MARKET_SOCIAL.equals(resolvedChannel)
                            ? Notification.PRIORITY_HIGH
                            : Notification.PRIORITY_DEFAULT
            );
            builder.setDefaults(Notification.DEFAULT_ALL);
        }

        builder.setSmallIcon(smallIconRes)
                .setColor(ACCENT_COLOR_GOLD)
                .setContentTitle(title != null && !title.isEmpty() ? title : "Clash Of Turf")
                .setContentText(body != null ? body : "")
                .setStyle(new Notification.BigTextStyle().bigText(body != null ? body : ""))
                .setAutoCancel(true)
                .setWhen(System.currentTimeMillis())
                .setShowWhen(true)
                .setContentIntent(contentIntent);

        try {
            nm.notify(notificationId, builder.build());
        } catch (SecurityException se) {
            Log.w(TAG, "Không đủ quyền đăng thông báo: " + se.getMessage());
        } catch (Throwable t) {
            Log.e(TAG, "Lỗi khi hiển thị thông báo: " + t.getMessage());
        }
    }

    public static void cancelAllDisplayed(Context context) {
        if (context == null) return;
        NotificationManager nm = (NotificationManager) context.getSystemService(Context.NOTIFICATION_SERVICE);
        if (nm != null) {
            nm.cancelAll();
        }
    }

    private static int resolveSmallIconRes(Context context) {
        int resId = context.getResources().getIdentifier(
                "ic_stat_market_notify",
                "drawable",
                context.getPackageName()
        );
        if (resId != 0) {
            return resId;
        }
        int appIcon = context.getApplicationInfo().icon;
        return appIcon != 0 ? appIcon : android.R.drawable.ic_dialog_info;
    }
}
