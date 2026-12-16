package com.clashofturf.notifications;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

/**
 * Nhận sự kiện hẹn giờ từ AlarmManager và hiển thị thông báo cục bộ lên thanh trạng thái Android.
 */
public final class MarketNotificationReceiver extends BroadcastReceiver {
    public static final String EXTRA_ID = "notif_id";
    public static final String EXTRA_TITLE = "notif_title";
    public static final String EXTRA_BODY = "notif_body";
    public static final String EXTRA_CHANNEL_ID = "notif_channel_id";
    public static final String EXTRA_ROUTE = "notif_route";

    @Override
    public void onReceive(Context context, Intent intent) {
        if (context == null || intent == null) return;

        int id = intent.getIntExtra(EXTRA_ID, 1001);
        ScheduledNotificationStore.removeEntry(context, id);

        if (!ScheduledNotificationStore.isPushEnabled(context)) {
            return;
        }

        String title = intent.getStringExtra(EXTRA_TITLE);
        String body = intent.getStringExtra(EXTRA_BODY);
        String channelId = intent.getStringExtra(EXTRA_CHANNEL_ID);
        String route = intent.getStringExtra(EXTRA_ROUTE);

        NotificationChannelHelper.showNotification(context, id, title, body, channelId, route);
    }
}
