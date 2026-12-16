package com.clashofturf.notifications;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

/**
 * Khôi phục các lịch thông báo cục bộ sau khi điện thoại khởi động lại hoặc cập nhật phiên bản game.
 */
public final class MarketBootReceiver extends BroadcastReceiver {
    @Override
    public void onReceive(Context context, Intent intent) {
        if (context == null || intent == null) return;
        String action = intent.getAction();
        if (Intent.ACTION_BOOT_COMPLETED.equals(action)
                || Intent.ACTION_MY_PACKAGE_REPLACED.equals(action)) {
            NotificationChannelHelper.ensureChannels(context);
            ScheduledNotificationStore.rescheduleAllAfterBoot(context);
        }
    }
}
