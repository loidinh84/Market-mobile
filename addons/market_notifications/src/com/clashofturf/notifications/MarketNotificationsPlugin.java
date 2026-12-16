package com.clashofturf.notifications;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.os.Build;
import android.util.Log;
import android.view.View;

import org.godotengine.godot.Godot;
import org.godotengine.godot.plugin.GodotPlugin;
import org.godotengine.godot.plugin.SignalInfo;
import org.godotengine.godot.plugin.UsedByGodot;

import java.lang.reflect.InvocationHandler;
import java.lang.reflect.Method;
import java.lang.reflect.Proxy;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

/**
 * Godot 4 Android Plugin v2 cho hệ thống thông báo Clash Of Turf:
 * - Quản lý 3 Notification Channel chuẩn Android 8+
 * - Xin quyền POST_NOTIFICATIONS trên Android 13+ (API 33+)
 * - Lập lịch & hủy Local Notifications (AlarmManager + tự khôi phục sau khởi động lại)
 * - Kết nối Firebase Cloud Messaging (lấy token, đăng ký/hủy topic all_players) an toàn qua reflection
 */
public class MarketNotificationsPlugin extends GodotPlugin {
    private static final String TAG = "MarketNotifications";
    private static final String PLUGIN_NAME = "MarketNotifications";
    private static final int REQ_CODE_POST_NOTIFICATIONS = 42071;

    private volatile String pendingLaunchRoute = "";

    public MarketNotificationsPlugin(Godot godot) {
        super(godot);
    }

    @Override
    public String getPluginName() {
        return PLUGIN_NAME;
    }

    @Override
    public Set<SignalInfo> getPluginSignals() {
        Set<SignalInfo> signals = new HashSet<>();
        signals.add(new SignalInfo("fcm_token_received", String.class));
        signals.add(new SignalInfo("permission_result", Boolean.class));
        signals.add(new SignalInfo("notification_opened", String.class));
        return signals;
    }

    @Override
    public View onMainCreate(Activity activity) {
        Context ctx = activity != null ? activity.getApplicationContext() : getContext();
        NotificationChannelHelper.ensureChannels(ctx);
        captureLaunchRoute(activity != null ? activity.getIntent() : null);
        return null;
    }

    @Override
    public void onMainResume() {
        Activity activity = getActivity();
        if (activity != null) {
            captureLaunchRoute(activity.getIntent());
        }
    }

    @Override
    public void onMainRequestPermissionsResult(int requestCode, String[] permissions, int[] grantResults) {
        if (requestCode != REQ_CODE_POST_NOTIFICATIONS) {
            return;
        }
        boolean granted = grantResults != null
                && grantResults.length > 0
                && grantResults[0] == PackageManager.PERMISSION_GRANTED;
        emitSignal("permission_result", granted);
    }

    private void captureLaunchRoute(Intent intent) {
        if (intent == null) return;
        String route = intent.getStringExtra(NotificationChannelHelper.EXTRA_ROUTE);
        if (route == null || route.isEmpty()) {
            route = intent.getStringExtra("route");
        }
        if (route != null && !route.isEmpty()) {
            pendingLaunchRoute = route;
            intent.removeExtra(NotificationChannelHelper.EXTRA_ROUTE);
            intent.removeExtra("route");
            emitSignal("notification_opened", route);
        }
    }

    @UsedByGodot
    public boolean hasNotificationPermission() {
        Context ctx = getContext();
        return NotificationChannelHelper.hasPostNotificationPermission(ctx);
    }

    @UsedByGodot
    public void requestNotificationPermission() {
        final Activity activity = getActivity();
        if (activity == null) {
            emitSignal("permission_result", false);
            return;
        }
        if (Build.VERSION.SDK_INT < 33) {
            emitSignal("permission_result", NotificationChannelHelper.hasPostNotificationPermission(activity));
            return;
        }
        if (activity.checkSelfPermission("android.permission.POST_NOTIFICATIONS") == PackageManager.PERMISSION_GRANTED) {
            emitSignal("permission_result", true);
            return;
        }
        runOnUiThread(new Runnable() {
            @Override
            public void run() {
                try {
                    activity.requestPermissions(
                            new String[]{"android.permission.POST_NOTIFICATIONS"},
                            REQ_CODE_POST_NOTIFICATIONS
                    );
                } catch (Throwable t) {
                    Log.w(TAG, "Không gọi được requestPermissions: " + t.getMessage());
                    emitSignal("permission_result", false);
                }
            }
        });
    }

    @UsedByGodot
    public void setPushEnabled(boolean enabled) {
        Context ctx = getContext();
        ScheduledNotificationStore.setPushEnabled(ctx, enabled);
    }

    @UsedByGodot
    public void scheduleLocalNotification(
            int id,
            String title,
            String body,
            String channelId,
            int delaySeconds,
            String route
    ) {
        Context ctx = getContext();
        NotificationChannelHelper.ensureChannels(ctx);
        ScheduledNotificationStore.schedule(ctx, id, title, body, channelId, (long) delaySeconds, route);
    }

    @UsedByGodot
    public void cancelLocalNotification(int id) {
        ScheduledNotificationStore.cancel(getContext(), id);
    }

    @UsedByGodot
    public void cancelAllLocalNotifications() {
        ScheduledNotificationStore.cancelAll(getContext());
    }

    @UsedByGodot
    public void showTestNotification(String title, String body, String channelId) {
        Context ctx = getContext();
        NotificationChannelHelper.showNotification(
                ctx,
                9901,
                title,
                body,
                channelId,
                "lobby"
        );
    }

    @UsedByGodot
    public String consumeLaunchRoute() {
        String route = pendingLaunchRoute;
        pendingLaunchRoute = "";
        return route != null ? route : "";
    }

    @UsedByGodot
    public boolean isFirebaseReady() {
        return ensureDefaultFirebaseApp(getContext());
    }

    @UsedByGodot
    public boolean initFirebase(String appId, String apiKey, String projectId, String gcmSenderId) {
        Context ctx = getContext();
        if (ctx == null) return false;
        if (ensureDefaultFirebaseApp(ctx)) return true;

        if (isEmpty(appId) || isEmpty(apiKey) || isEmpty(projectId) || isEmpty(gcmSenderId)) {
            return false;
        }

        try {
            Class<?> builderClass = Class.forName("com.google.firebase.FirebaseOptions$Builder");
            Object builder = builderClass.getConstructor().newInstance();
            builderClass.getMethod("setApplicationId", String.class).invoke(builder, appId);
            builderClass.getMethod("setApiKey", String.class).invoke(builder, apiKey);
            builderClass.getMethod("setProjectId", String.class).invoke(builder, projectId);
            builderClass.getMethod("setGcmSenderId", String.class).invoke(builder, gcmSenderId);
            Object options = builderClass.getMethod("build").invoke(builder);

            Class<?> firebaseAppClass = Class.forName("com.google.firebase.FirebaseApp");
            Class<?> optionsClass = Class.forName("com.google.firebase.FirebaseOptions");
            firebaseAppClass.getMethod("initializeApp", Context.class, optionsClass)
                    .invoke(null, ctx.getApplicationContext(), options);
            Log.i(TAG, "Đã khởi tạo FirebaseApp thành công từ cấu hình động.");
            return true;
        } catch (Throwable t) {
            Log.w(TAG, "Không thể khởi tạo FirebaseApp: " + t.getMessage());
            return false;
        }
    }

    @UsedByGodot
    public void fetchFcmToken() {
        Context ctx = getContext();
        if (!ensureDefaultFirebaseApp(ctx)) {
            Log.d(TAG, "Firebase chưa được cấu hình (chưa có google-services.json) — bỏ qua fetchFcmToken.");
            return;
        }

        try {
            Class<?> fmClass = Class.forName("com.google.firebase.messaging.FirebaseMessaging");
            Object fm = fmClass.getMethod("getInstance").invoke(null);
            Object tokenTask = fmClass.getMethod("getToken").invoke(fm);
            if (tokenTask == null) return;

            final Class<?> listenerClass = Class.forName("com.google.android.gms.tasks.OnCompleteListener");
            Object proxy = Proxy.newProxyInstance(
                    listenerClass.getClassLoader(),
                    new Class<?>[]{listenerClass},
                    new InvocationHandler() {
                        @Override
                        public Object invoke(Object proxyObj, Method method, Object[] args) {
                            if ("onComplete".equals(method.getName())
                                    && args != null
                                    && args.length == 1
                                    && args[0] != null) {
                                try {
                                    Object task = args[0];
                                    Object okObj = task.getClass().getMethod("isSuccessful").invoke(task);
                                    if (Boolean.TRUE.equals(okObj)) {
                                        Object result = task.getClass().getMethod("getResult").invoke(task);
                                        if (result instanceof String && !((String) result).isEmpty()) {
                                            emitSignal("fcm_token_received", (String) result);
                                        }
                                    } else {
                                        Object ex = task.getClass().getMethod("getException").invoke(task);
                                        Log.w(TAG, "Lấy FCM token thất bại: " + ex);
                                    }
                                } catch (Throwable inner) {
                                    Log.w(TAG, "Lỗi đọc kết quả FCM token: " + inner.getMessage());
                                }
                            }
                            return null;
                        }
                    }
            );

            tokenTask.getClass()
                    .getMethod("addOnCompleteListener", listenerClass)
                    .invoke(tokenTask, proxy);
        } catch (Throwable t) {
            Log.w(TAG, "Không thể lấy FCM token (thiếu firebase-messaging hoặc google-services.json): " + t.getMessage());
        }
    }

    @UsedByGodot
    public void setTopicSubscription(String topic, boolean subscribed) {
        if (isEmpty(topic)) return;
        Context ctx = getContext();
        if (!ensureDefaultFirebaseApp(ctx)) {
            return;
        }
        try {
            Class<?> fmClass = Class.forName("com.google.firebase.messaging.FirebaseMessaging");
            Object fm = fmClass.getMethod("getInstance").invoke(null);
            String methodName = subscribed ? "subscribeToTopic" : "unsubscribeFromTopic";
            fmClass.getMethod(methodName, String.class).invoke(fm, topic);
            Log.d(TAG, (subscribed ? "Đã đăng ký" : "Đã hủy đăng ký") + " FCM topic: " + topic);
        } catch (Throwable t) {
            Log.w(TAG, "Không thể cập nhật FCM topic " + topic + ": " + t.getMessage());
        }
    }

    private static boolean ensureDefaultFirebaseApp(Context context) {
        if (context == null) return false;
        try {
            Class<?> firebaseAppClass = Class.forName("com.google.firebase.FirebaseApp");
            Object appsObj = firebaseAppClass.getMethod("getApps", Context.class)
                    .invoke(null, context.getApplicationContext());
            if (appsObj instanceof List && !((List<?>) appsObj).isEmpty()) {
                return true;
            }
            // Thử khởi tạo mặc định từ res/values/firebase_google_services.xml nếu có
            Object initialized = firebaseAppClass.getMethod("initializeApp", Context.class)
                    .invoke(null, context.getApplicationContext());
            return initialized != null;
        } catch (Throwable ignored) {
            return false;
        }
    }

    private static boolean isEmpty(String s) {
        return s == null || s.trim().isEmpty();
    }
}
