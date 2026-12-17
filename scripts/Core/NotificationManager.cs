using System;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

namespace MarketMobile.Core;

/// <summary>
/// Autoload quản lý hệ thống Thông báo thanh trạng thái Android (Local Notifications + Firebase FCM):
/// - Nhóm 1 (Local): Nhắc điểm danh 14 ngày lúc 08:30 sáng (nhấn mạnh mốc Ngày 7 & Ngày 14),
///   và nhắc mở Túi Quà / dùng Vé Rương May Mắn (>= 5 vé) sau 18 giờ rời game.
/// - Nhóm 2 (FCM từ Backend): Sạp Chợ phiên bán được hàng & Lời mời kết bạn mới (chỉ gửi khi offline).
/// - Nhóm 3 (FCM Topic all_players): Sự kiện mới, Giftcode mới, Mùa giải mới & Bảo trì.
/// - Nhóm 4 (Local): Nhắc quay lại sau 3 ngày và 7 ngày không vào game (tự hủy khi mở game).
/// Trên Desktop/Editor không có Android plugin: tự động no-op an toàn, không lỗi.
/// </summary>
public partial class NotificationManager : Node
{
	public static NotificationManager Instance { get; private set; }

	public const string ChannelDailyRewards = "daily_rewards";
	public const string ChannelMarketSocial = "market_social";
	public const string ChannelEventsSystem = "events_system";

	private const string AndroidPluginName = "MarketNotifications";
	private const string BroadcastTopic = "all_players";

	private const int NotifIdDailyLogin = 1001;
	private const int NotifIdBagsAndTickets = 1002;
	private const int NotifIdComeback3Days = 1003;
	private const int NotifIdComeback7Days = 1004;

	private const int ReminderBagsTicketsDelaySeconds = 18 * 3600;     // 18 giờ sau khi rời game
	private const int Comeback3DaysDelaySeconds = 3 * 24 * 3600;       // 3 ngày
	private const int Comeback7DaysDelaySeconds = 7 * 24 * 3600;       // 7 ngày
	private const int MinLocalDelaySeconds = 300;                      // Tối thiểu 5 phút

	private GodotObject _androidPlugin;
	private string _cachedFcmToken = string.Empty;
	private string _lastSyncedToken = string.Empty;
	private string _lastSyncedUserId = string.Empty;
	private bool _hasConnectedDataSignals = false;
	private bool _permissionPromptInFlight = false;

	public bool IsAndroidNativeAvailable => _androidPlugin != null;
	public string CachedFcmToken => _cachedFcmToken;

	public override void _EnterTree()
	{
		Instance = this;
	}

	public override void _Ready()
	{
		TryBindAndroidPlugin();
		ConnectPlayerDataSignals();
		SyncInitialPluginState();
	}

	public override void _ExitTree()
	{
		DisconnectPlayerDataSignals();
		if (Instance == this)
		{
			Instance = null;
		}
	}

	public override void _Notification(int what)
	{
		if (what == (int)NotificationApplicationPaused
			|| what == (int)NotificationApplicationFocusOut
			|| what == (int)NotificationWMCloseRequest)
		{
			RescheduleLocalReminders();
		}
		else if (what == (int)NotificationApplicationResumed
			|| what == (int)NotificationApplicationFocusIn)
		{
			CancelComebackReminders();
			if (IsPushEnabled())
			{
				_ = SyncFcmTokenToServerIfReadyAsync();
			}
		}
	}

	private void TryBindAndroidPlugin()
	{
		if (!OS.HasFeature("android")) return;
		if (!Engine.HasSingleton(AndroidPluginName))
		{
			GD.Print("[NotificationManager] Chưa nạp Android plugin MarketNotifications (hãy bật Use Gradle Build + plugin Market Notifications khi export APK/AAB).");
			return;
		}

		_androidPlugin = Engine.GetSingleton(AndroidPluginName);
		if (_androidPlugin == null) return;

		if (_androidPlugin.HasSignal("fcm_token_received"))
		{
			_androidPlugin.Connect("fcm_token_received", Callable.From<string>(OnAndroidFcmTokenReceived));
		}
		if (_androidPlugin.HasSignal("permission_result"))
		{
			_androidPlugin.Connect("permission_result", Callable.From<bool>(OnAndroidPermissionResult));
		}
		if (_androidPlugin.HasSignal("notification_opened"))
		{
			_androidPlugin.Connect("notification_opened", Callable.From<string>(OnAndroidNotificationOpened));
		}

		TryInitFirebaseFallbackFromJson();
		GD.Print("[NotificationManager] Đã kết nối Android plugin MarketNotifications.");
	}

	private void SyncInitialPluginState()
	{
		bool enabled = IsPushEnabled();
		if (_androidPlugin != null)
		{
			_androidPlugin.Call("setPushEnabled", enabled);
			// Khi vừa mở game, hủy ngay lời nhắc quay lại 3 ngày / 7 ngày để không báo lúc đang chơi
			CancelComebackReminders();
			_androidPlugin.Call("setTopicSubscription", BroadcastTopic, enabled);
			if (enabled)
			{
				_androidPlugin.Call("fetchFcmToken");
			}
		}
	}

	private void ConnectPlayerDataSignals()
	{
		if (_hasConnectedDataSignals) return;
		var data = GetPlayerData();
		if (data == null) return;

		data.DailyLoginChanged += OnPlayerStateChangedForReminders;
		data.InventoryChanged += OnInventoryChangedForReminders;
		data.GachaStateChanged += OnGachaChangedForReminders;
		_hasConnectedDataSignals = true;
	}

	private void DisconnectPlayerDataSignals()
	{
		if (!_hasConnectedDataSignals) return;
		var data = GetPlayerData();
		if (data != null)
		{
			data.DailyLoginChanged -= OnPlayerStateChangedForReminders;
			data.InventoryChanged -= OnInventoryChangedForReminders;
			data.GachaStateChanged -= OnGachaChangedForReminders;
		}
		_hasConnectedDataSignals = false;
	}

	private void OnPlayerStateChangedForReminders(int _claimedDays, bool _canClaimToday)
	{
		ScheduleDailyLoginReminderOnly();
	}

	private void OnInventoryChangedForReminders()
	{
		ScheduleBagsAndTicketsReminderOnly();
	}

	private void OnGachaChangedForReminders(int _tickets, int _pity)
	{
		ScheduleBagsAndTicketsReminderOnly();
	}

	private static PlayerDataManager GetPlayerData()
	{
		return PlayerDataManager.Instance;
	}

	private static ApiClient GetApiClient()
	{
		return ApiClient.Instance;
	}

	public bool IsPushEnabled()
	{
		return GetPlayerData()?.PushNotificationsEnabled ?? true;
	}

	public bool HasSystemNotificationPermission()
	{
		if (_androidPlugin == null) return true;
		try
		{
			return _androidPlugin.Call("hasNotificationPermission").AsBool();
		}
		catch
		{
			return false;
		}
	}

	/// <summary>
	/// Gọi sau khi người chơi vào Sảnh ổn định (~1.2s): đồng bộ FCM token với server,
	/// lên lịch nhắc việc local và xin quyền POST_NOTIFICATIONS đúng 1 lần trên Android 13+.
	/// </summary>
	public async Task OnLobbyEnteredAsync(bool allowPermissionPrompt = true)
	{
		ConnectPlayerDataSignals();
		CancelComebackReminders();

		bool enabled = IsPushEnabled();
		if (_androidPlugin != null)
		{
			_androidPlugin.Call("setPushEnabled", enabled);
			_androidPlugin.Call("setTopicSubscription", BroadcastTopic, enabled);
		}

		if (enabled)
		{
			if (allowPermissionPrompt)
			{
				PromptPermissionOnceInLobby();
			}

			if (_androidPlugin != null && string.IsNullOrWhiteSpace(_cachedFcmToken))
			{
				_androidPlugin.Call("fetchFcmToken");
			}
			else
			{
				await SyncFcmTokenToServerIfReadyAsync();
			}

			ScheduleDailyLoginReminderOnly();
			ScheduleBagsAndTicketsReminderOnly();
		}
	}

	/// <summary>
	/// Xin quyền POST_NOTIFICATIONS (Android 13+) đúng 1 lần duy nhất sau khi vào Sảnh,
	/// không làm phiền ở màn hình Đăng nhập.
	/// </summary>
	public void PromptPermissionOnceInLobby()
	{
		if (_androidPlugin == null || _permissionPromptInFlight) return;
		var data = GetPlayerData();
		if (data == null || !data.PushNotificationsEnabled) return;
		if (data.HasPromptedNotificationPermission) return;

		if (HasSystemNotificationPermission())
		{
			data.MarkNotificationPermissionPrompted();
			return;
		}

		_permissionPromptInFlight = true;
		data.MarkNotificationPermissionPrompted();
		_androidPlugin.Call("requestNotificationPermission");
	}

	/// <summary>
	/// Bật/tắt toàn bộ thông báo điện thoại từ popup Cài đặt.
	/// </summary>
	public void SetPushNotificationsEnabled(bool enabled)
	{
		var data = GetPlayerData();
		data?.SetPushNotificationsEnabled(enabled);

		if (_androidPlugin != null)
		{
			_androidPlugin.Call("setPushEnabled", enabled);
			_androidPlugin.Call("setTopicSubscription", BroadcastTopic, enabled);

			if (enabled)
			{
				if (!HasSystemNotificationPermission() && !_permissionPromptInFlight)
				{
					_permissionPromptInFlight = true;
					data?.MarkNotificationPermissionPrompted();
					_androidPlugin.Call("requestNotificationPermission");
				}
				_androidPlugin.Call("fetchFcmToken");
				ScheduleDailyLoginReminderOnly();
				ScheduleBagsAndTicketsReminderOnly();
			}
			else
			{
				CancelAllLocalReminders();
			}
		}

		_ = SyncPushSettingToServerAsync(enabled);
	}

	/// <summary>
	/// Hủy liên kết FCM token khỏi tài khoản hiện tại trước khi đăng xuất để tránh nhận nhầm thông báo của tài khoản cũ.
	/// </summary>
	public async Task OnPlayerLoggingOutAsync()
	{
		CancelAllLocalReminders();

		if (_androidPlugin != null)
		{
			_androidPlugin.Call("setTopicSubscription", BroadcastTopic, false);
		}

		var api = GetApiClient();
		string tokenToRemove = _cachedFcmToken;
		_lastSyncedToken = string.Empty;
		_lastSyncedUserId = string.Empty;

		if (api != null && api.HasSavedSession && !string.IsNullOrWhiteSpace(tokenToRemove))
		{
			try
			{
				await api.UnregisterDeviceTokenAsync(tokenToRemove);
			}
			catch (Exception ex)
			{
				GD.PushWarning($"[NotificationManager] Không hủy được device token khi đăng xuất: {ex.Message}");
			}
		}
	}

	/// <summary>
	/// Lên lịch lại toàn bộ thông báo cục bộ khi người chơi thoát ra nền (home/tắt màn hình).
	/// </summary>
	public void RescheduleLocalReminders()
	{
		if (_androidPlugin == null) return;
		if (!IsPushEnabled())
		{
			CancelAllLocalReminders();
			return;
		}

		ScheduleDailyLoginReminderOnly();
		ScheduleBagsAndTicketsReminderOnly();
		ScheduleComebackReminders();
	}

	public void CancelAllLocalReminders()
	{
		if (_androidPlugin == null) return;
		_androidPlugin.Call("cancelAllLocalNotifications");
	}

	public void CancelComebackReminders()
	{
		if (_androidPlugin == null) return;
		_androidPlugin.Call("cancelLocalNotification", NotifIdComeback3Days);
		_androidPlugin.Call("cancelLocalNotification", NotifIdComeback7Days);
	}

	/// <summary>
	/// Cho phép gửi 1 thông báo thử nghiệm lên thanh trạng thái Android (dùng khi kiểm thử trên máy thật).
	/// </summary>
	public void SendTestNotification()
	{
		if (_androidPlugin == null)
		{
			GD.Print("[NotificationManager] Test notification chỉ hiển thị trên thiết bị Android.");
			return;
		}
		_androidPlugin.Call(
			"showTestNotification",
			"Clash Of Turf — Thông báo sẵn sàng!",
			"Bạn sẽ nhận nhắc quà điểm danh 14 ngày, sạp Chợ phiên và Giftcode mới tại đây.",
			ChannelDailyRewards);
	}

	private void ScheduleDailyLoginReminderOnly()
	{
		if (_androidPlugin == null) return;
		if (!IsPushEnabled())
		{
			_androidPlugin.Call("cancelLocalNotification", NotifIdDailyLogin);
			return;
		}

		var data = GetPlayerData();
		if (data == null || data.DailyLoginClaimedDays >= DailyLoginCatalog.TotalDays)
		{
			_androidPlugin.Call("cancelLocalNotification", NotifIdDailyLogin);
			return;
		}

		int delaySeconds = ComputeSecondsUntilNextDailyReminder(data.CanClaimDailyLoginToday);
		int targetDay = data.CanClaimDailyLoginToday && IsBeforeTodayReminderWindow()
			? data.NextDailyLoginDay
			: Mathf.Min(DailyLoginCatalog.TotalDays, data.CanClaimDailyLoginToday ? data.NextDailyLoginDay : data.DailyLoginClaimedDays + 1);

		string title;
		string body;
		if (targetDay == 7)
		{
			title = "Quà mốc Ngày 7 đang chờ bạn!";
			body = "Điểm danh hôm nay để mở khóa phần thưởng đặc biệt mốc 7 ngày tại Sảnh Chợ!";
		}
		else if (targetDay == 14)
		{
			title = "Mốc vàng Ngày 14 đã sẵn sàng!";
			body = "Đừng bỏ lỡ phần thưởng siêu giá trị Ngày 14 — vào điểm danh nhận ngay!";
		}
		else
		{
			title = "Quà điểm danh Chợ Phiên đã mở!";
			body = $"Vào nhận quà Ngày {targetDay} để giữ chuỗi điểm danh 14 ngày của bạn nhé!";
		}

		_androidPlugin.Call(
			"scheduleLocalNotification",
			NotifIdDailyLogin,
			title,
			body,
			ChannelDailyRewards,
			delaySeconds,
			"daily_login");
	}

	private void ScheduleBagsAndTicketsReminderOnly()
	{
		if (_androidPlugin == null) return;
		if (!IsPushEnabled())
		{
			_androidPlugin.Call("cancelLocalNotification", NotifIdBagsAndTickets);
			return;
		}

		var data = GetPlayerData();
		if (data == null)
		{
			_androidPlugin.Call("cancelLocalNotification", NotifIdBagsAndTickets);
			return;
		}

		int unopenedBags = data.GetUnopenedGiftBagCount();
		int tickets = data.GachaTickets;

		if (unopenedBags > 0)
		{
			_androidPlugin.Call(
				"scheduleLocalNotification",
				NotifIdBagsAndTickets,
				"Túi quà trong kho chưa mở!",
				$"Bạn đang có {unopenedBags} Túi Quà trong Túi đồ — vào mở nhận Vàng, Rau & vật phẩm hiếm ngay!",
				ChannelDailyRewards,
				ReminderBagsTicketsDelaySeconds,
				"inventory");
		}
		else if (tickets >= 5)
		{
			_androidPlugin.Call(
				"scheduleLocalNotification",
				NotifIdBagsAndTickets,
				"Vé Rương May Mắn đã đầy tay!",
				$"Bạn đang giữ {tickets} Vé Rương May Mắn — vào mục Sự kiện rút thưởng ngay hôm nay!",
				ChannelDailyRewards,
				ReminderBagsTicketsDelaySeconds,
				"events");
		}
		else
		{
			_androidPlugin.Call("cancelLocalNotification", NotifIdBagsAndTickets);
		}
	}

	private void ScheduleComebackReminders()
	{
		if (_androidPlugin == null || !IsPushEnabled()) return;

		_androidPlugin.Call(
			"scheduleLocalNotification",
			NotifIdComeback3Days,
			"Bà Bảy đang chờ bạn quay lại!",
			"Khu chợ đang sôi động lắm rồi — vào làm vài ván tranh tài cùng bạn bè nào!",
			ChannelDailyRewards,
			Comeback3DaysDelaySeconds,
			"lobby");

		_androidPlugin.Call(
			"scheduleLocalNotification",
			NotifIdComeback7Days,
			"Quay lại Chợ Phiên nhận quà nào!",
			"Lâu rồi chưa gặp! Vào nhận quà điểm danh 14 ngày và mở Rương May Mắn ngay nhé!",
			ChannelDailyRewards,
			Comeback7DaysDelaySeconds,
			"daily_login");
	}

	private static bool IsBeforeTodayReminderWindow()
	{
		DateTime now = DateTime.Now;
		DateTime today0830 = new(now.Year, now.Month, now.Day, 8, 30, 0);
		return (today0830 - now).TotalSeconds >= MinLocalDelaySeconds;
	}

	private static int ComputeSecondsUntilNextDailyReminder(bool canClaimToday)
	{
		DateTime now = DateTime.Now;
		DateTime target = new(now.Year, now.Month, now.Day, 8, 30, 0);
		if (!canClaimToday || (target - now).TotalSeconds < MinLocalDelaySeconds)
		{
			target = target.AddDays(1);
		}
		double seconds = Math.Max(MinLocalDelaySeconds, (target - now).TotalSeconds);
		return (int)Math.Min(int.MaxValue, Math.Round(seconds));
	}

	private void OnAndroidFcmTokenReceived(string token)
	{
		if (string.IsNullOrWhiteSpace(token)) return;
		_cachedFcmToken = token.Trim();
		GD.Print("[NotificationManager] Đã nhận FCM device token từ Android.");

		if (_androidPlugin != null)
		{
			_androidPlugin.Call("setTopicSubscription", BroadcastTopic, IsPushEnabled());
		}

		_ = SyncFcmTokenToServerIfReadyAsync();
	}

	private void OnAndroidPermissionResult(bool granted)
	{
		_permissionPromptInFlight = false;
		GD.Print($"[NotificationManager] Kết quả cấp quyền POST_NOTIFICATIONS: {granted}");

		if (granted && IsPushEnabled())
		{
			ScheduleDailyLoginReminderOnly();
			ScheduleBagsAndTicketsReminderOnly();
			_androidPlugin?.Call("fetchFcmToken");
		}
	}

	private void OnAndroidNotificationOpened(string route)
	{
		if (string.IsNullOrWhiteSpace(route)) return;
		GD.Print($"[NotificationManager] Người chơi mở game từ thông báo route='{route}'.");
	}

	private async Task SyncFcmTokenToServerIfReadyAsync()
	{
		if (string.IsNullOrWhiteSpace(_cachedFcmToken)) return;

		var api = GetApiClient();
		var data = GetPlayerData();
		if (api == null || !api.HasSavedSession || data == null || !data.IsOnlineSession) return;

		string userId = api.CurrentUserId ?? string.Empty;
		if (string.Equals(_lastSyncedToken, _cachedFcmToken, StringComparison.Ordinal)
			&& string.Equals(_lastSyncedUserId, userId, StringComparison.Ordinal))
		{
			return;
		}

		try
		{
			var res = await api.RegisterDeviceTokenAsync(_cachedFcmToken, data.PushNotificationsEnabled, "android");
			if (res != null && res.Success)
			{
				_lastSyncedToken = _cachedFcmToken;
				_lastSyncedUserId = userId;
				GD.Print("[NotificationManager] Đã đồng bộ FCM device token lên máy chủ.");
			}
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[NotificationManager] Lỗi đồng bộ FCM token: {ex.Message}");
		}
	}

	private async Task SyncPushSettingToServerAsync(bool enabled)
	{
		var api = GetApiClient();
		var data = GetPlayerData();
		if (api == null || !api.HasSavedSession || data == null || !data.IsOnlineSession) return;

		try
		{
			await api.UpdateNotificationSettingsAsync(
				enabled,
				string.IsNullOrWhiteSpace(_cachedFcmToken) ? null : _cachedFcmToken,
				"android");
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[NotificationManager] Không đồng bộ được cài đặt thông báo lên server: {ex.Message}");
		}
	}

	private void TryInitFirebaseFallbackFromJson()
	{
		if (_androidPlugin == null) return;
		try
		{
			if (_androidPlugin.Call("isFirebaseReady").AsBool()) return;
		}
		catch
		{
			return;
		}

		string[] candidates =
		{
			"res://google-services.json",
			"res://addons/market_notifications/google-services.json"
		};

		foreach (string path in candidates)
		{
			if (!FileAccess.FileExists(path)) continue;
			try
			{
				using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
				string json = file?.GetAsText();
				if (string.IsNullOrWhiteSpace(json)) continue;

				using var doc = JsonDocument.Parse(json);
				var root = doc.RootElement;
				string projectId = root.GetProperty("project_info").GetProperty("project_id").GetString();
				string projectNumber = root.GetProperty("project_info").GetProperty("project_number").GetString();

				if (!root.TryGetProperty("client", out var clients) || clients.GetArrayLength() == 0) continue;
				JsonElement selected = clients[0];
				foreach (var c in clients.EnumerateArray())
				{
					if (c.TryGetProperty("client_info", out var ci)
						&& ci.TryGetProperty("android_client_info", out var aci)
						&& aci.TryGetProperty("package_name", out var pn)
						&& string.Equals(pn.GetString(), "com.clashofturf.app", StringComparison.Ordinal))
					{
						selected = c;
						break;
					}
				}

				string appId = selected.GetProperty("client_info").GetProperty("mobilesdk_app_id").GetString();
				string apiKey = selected.GetProperty("api_key")[0].GetProperty("current_key").GetString();

				if (!string.IsNullOrWhiteSpace(appId)
					&& !string.IsNullOrWhiteSpace(apiKey)
					&& !string.IsNullOrWhiteSpace(projectId)
					&& !string.IsNullOrWhiteSpace(projectNumber))
				{
					_androidPlugin.Call("initFirebase", appId, apiKey, projectId, projectNumber);
					break;
				}
			}
			catch (Exception ex)
			{
				GD.PushWarning($"[NotificationManager] Không đọc được cấu hình Firebase dự phòng từ {path}: {ex.Message}");
			}
		}
	}
}
