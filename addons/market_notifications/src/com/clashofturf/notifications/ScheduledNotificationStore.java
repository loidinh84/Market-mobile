package com.clashofturf.notifications;

import android.app.AlarmManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.os.Build;
import android.util.Log;

import org.json.JSONObject;

import java.util.ArrayList;
import java.util.Iterator;
import java.util.List;

/**
 * Lưu trữ và lập lịch thông báo cục bộ bằng AlarmManager (inexact — tuân thủ chính sách Google Play,
 * không yêu cầu quyền nhạy cảm SCHEDULE_EXACT_ALARM) và tự khôi phục sau khi máy khởi động lại.
 */
public final class ScheduledNotificationStore {
    private static final String TAG = "MarketNotifications";
    private static final String PREFS_NAME = "market_notifications_store";
    private static final String KEY_ITEMS_JSON = "scheduled_items_json";
    private static final String KEY_PUSH_ENABLED = "push_enabled";

    private ScheduledNotificationStore() {}

    public static boolean isPushEnabled(Context context) {
        if (context == null) return true;
        SharedPreferences prefs = context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
        return prefs.getBoolean(KEY_PUSH_ENABLED, true);
    }

    public static void setPushEnabled(Context context, boolean enabled) {
        if (context == null) return;
        SharedPreferences prefs = context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
        prefs.edit().putBoolean(KEY_PUSH_ENABLED, enabled).apply();
        if (!enabled) {
            cancelAll(context);
            NotificationChannelHelper.cancelAllDisplayed(context);
        }
    }

    public static void schedule(
            Context context,
            int id,
            String title,
            String body,
            String channelId,
            long delaySeconds,
            String route
    ) {
        if (context == null) return;
        if (!isPushEnabled(context)) {
            Log.d(TAG, "Push đang tắt — bỏ qua lập lịch thông báo #" + id);
            return;
        }

        long safeDelayMs = Math.max(5L, delaySeconds) * 1000L;
        long triggerAtMs = System.currentTimeMillis() + safeDelayMs;
        String safeChannel = NotificationChannelHelper.normalizeChannelId(channelId);
        String safeTitle = title != null ? title : "Clash Of Turf";
        String safeBody = body != null ? body : "";
        String safeRoute = route != null ? route : "";

        saveItem(context, id, safeTitle, safeBody, safeChannel, safeRoute, triggerAtMs);
        scheduleAlarmOnly(context, id, safeTitle, safeBody, safeChannel, safeRoute, triggerAtMs);
    }

    public static void cancel(Context context, int id) {
        if (context == null) return;
        cancelAlarmOnly(context, id);
        removeItem(context, id);
    }

    public static void cancelAll(Context context) {
        if (context == null) return;
        JSONObject root = readRoot(context);
        Iterator<String> keys = root.keys();
        List<Integer> ids = new ArrayList<>();
        while (keys.hasNext()) {
            try {
                ids.add(Integer.parseInt(keys.next()));
            } catch (NumberFormatException ignored) {}
        }
        for (int id : ids) {
            cancelAlarmOnly(context, id);
        }
        writeRoot(context, new JSONObject());
    }

    public static void removeEntry(Context context, int id) {
        removeItem(context, id);
    }

    public static void rescheduleAllAfterBoot(Context context) {
        if (context == null || !isPushEnabled(context)) return;

        JSONObject root = readRoot(context);
        JSONObject next = new JSONObject();
        long now = System.currentTimeMillis();
        Iterator<String> keys = root.keys();

        while (keys.hasNext()) {
            String key = keys.next();
            try {
                int id = Integer.parseInt(key);
                JSONObject item = root.optJSONObject(key);
                if (item == null) continue;

                long triggerAtMs = item.optLong("triggerAtMs", 0L);
                if (triggerAtMs <= now + 5000L) {
                    continue;
                }

                String title = item.optString("title", "Clash Of Turf");
                String body = item.optString("body", "");
                String channelId = item.optString("channelId", NotificationChannelHelper.CHANNEL_DAILY_REWARDS);
                String route = item.optString("route", "");

                scheduleAlarmOnly(context, id, title, body, channelId, route, triggerAtMs);
                next.put(key, item);
            } catch (Exception ex) {
                Log.w(TAG, "Không thể khôi phục lịch thông báo " + key + ": " + ex.getMessage());
            }
        }

        writeRoot(context, next);
    }

    private static void scheduleAlarmOnly(
            Context context,
            int id,
            String title,
            String body,
            String channelId,
            String route,
            long triggerAtMs
    ) {
        AlarmManager am = (AlarmManager) context.getSystemService(Context.ALARM_SERVICE);
        if (am == null) return;

        PendingIntent pi = buildBroadcastPendingIntent(context, id, title, body, channelId, route);
        try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
                am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, triggerAtMs, pi);
            } else {
                am.set(AlarmManager.RTC_WAKEUP, triggerAtMs, pi);
            }
        } catch (Throwable t) {
            Log.w(TAG, "Không thể đặt AlarmManager cho thông báo #" + id + ": " + t.getMessage());
        }
    }

    private static void cancelAlarmOnly(Context context, int id) {
        AlarmManager am = (AlarmManager) context.getSystemService(Context.ALARM_SERVICE);
        if (am == null) return;

        PendingIntent pi = buildBroadcastPendingIntent(context, id, "", "", "", "");
        try {
            am.cancel(pi);
            pi.cancel();
        } catch (Throwable ignored) {}
    }

    private static PendingIntent buildBroadcastPendingIntent(
            Context context,
            int id,
            String title,
            String body,
            String channelId,
            String route
    ) {
        Intent intent = new Intent(context, MarketNotificationReceiver.class);
        intent.setAction("com.clashofturf.notifications.LOCAL_ALARM_" + id);
        intent.putExtra(MarketNotificationReceiver.EXTRA_ID, id);
        intent.putExtra(MarketNotificationReceiver.EXTRA_TITLE, title);
        intent.putExtra(MarketNotificationReceiver.EXTRA_BODY, body);
        intent.putExtra(MarketNotificationReceiver.EXTRA_CHANNEL_ID, channelId);
        intent.putExtra(MarketNotificationReceiver.EXTRA_ROUTE, route);

        int flags = PendingIntent.FLAG_UPDATE_CURRENT;
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
            flags |= PendingIntent.FLAG_IMMUTABLE;
        }
        return PendingIntent.getBroadcast(context, id, intent, flags);
    }

    private static synchronized void saveItem(
            Context context,
            int id,
            String title,
            String body,
            String channelId,
            String route,
            long triggerAtMs
    ) {
        try {
            JSONObject root = readRoot(context);
            JSONObject item = new JSONObject();
            item.put("title", title);
            item.put("body", body);
            item.put("channelId", channelId);
            item.put("route", route);
            item.put("triggerAtMs", triggerAtMs);
            root.put(String.valueOf(id), item);
            writeRoot(context, root);
        } catch (Exception ex) {
            Log.w(TAG, "Lỗi lưu lịch thông báo #" + id + ": " + ex.getMessage());
        }
    }

    private static synchronized void removeItem(Context context, int id) {
        JSONObject root = readRoot(context);
        if (root.has(String.valueOf(id))) {
            root.remove(String.valueOf(id));
            writeRoot(context, root);
        }
    }

    private static JSONObject readRoot(Context context) {
        SharedPreferences prefs = context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
        String raw = prefs.getString(KEY_ITEMS_JSON, "{}");
        try {
            return new JSONObject(raw != null ? raw : "{}");
        } catch (Exception ex) {
            return new JSONObject();
        }
    }

    private static void writeRoot(Context context, JSONObject root) {
        SharedPreferences prefs = context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE);
        prefs.edit().putString(KEY_ITEMS_JSON, root.toString()).apply();
    }
}
