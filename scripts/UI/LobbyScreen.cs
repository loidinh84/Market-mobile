using System.Collections.Generic;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

public partial class LobbyScreen : Control
{
	[Export] private SidebarTab[] _sidebarTabs;
	[Export] private Control _nameBanner;

	private SettingsPanel _settingsPanel;
	private SettingsModal _settingsModal;
	private MailModal _mailModal;
	private ModeSelectScreen _modeSelectScreen;
	private LobbySocialDrawer _socialDrawer;
	private ProfileModal _profileModal;
	private DailyLoginModal _dailyLoginModal;
	private FirstTimeNameModal _firstTimeNameModal;
	private MatchFoundOverlay _matchFoundOverlay;
	private Button _profileBtn;
	private TextureRect _nameBannerAvatar;
	private TextureButton _lobbyMailBtn;
	private TextureButton _lobbySettingBtn;
	private Control _dailyChestBox;
	private TextureRect _dailyChestIcon;
	private Control _dailyChestRedDot;
	private Button _dailyChestBtn;
	private Tween _dailyChestWiggleTween;
	private Control _heroStageAnchor;
	private Label _heroNameLabel;
	private LeftSidebar _leftSidebar;
	private Node2D _characterDisplay;
	private Vector2 _characterDisplayBaseScale = new(0.62f, 0.62f);
	private Control _topBar;
	private Control _rightColumn;
	private Control _chatBox;
	private Label _previewLine1;
	private Label _previewLine2;
	private Control _previewUnreadBadge;
	private Label _previewUnreadLabel;
	private CoinBar _coinBar;
	private CoinBar _rauBar;
	private TextureRect _modeMapTexture;
	private TextureButton _modeTeamBtn;
	private TextureButton _modeStyleBtn;
	private Label _modeTeamLabel;
	private Label _modeStyleLabel;
	private TextureButton _startBtn;
	private Label _startBtnLabel;
	private Label _startSubLabel;
	private LobbyMatchmakingController _matchmaking;
	private PlayerDataManager _data;
	private RealtimeMatchClient _realtime;

	private PanelContainer _lobbyToastPanel;
	private Label _lobbyToastLabel;
	private Tween _lobbyToastTween;

	private Control _customRoomModal;
	private Label _customRoomTitleLabel;
	private Label _customRoomCodeLabel;
	private Control _customJoinBox;
	private LineEdit _customJoinCodeInput;
	private Control _customRoomLobbyBox;
	private VBoxContainer _customTeam1VBox;
	private VBoxContainer _customTeam2VBox;
	private Button _customStartBtn;
	private Label _customRoomHintLabel;

	private PanelContainer _customInviteBanner;
	private Label _customInviteLabel;
	private string _pendingInviteCode = string.Empty;

	private static Font LobbyOrcishFont => MobileUiHelper.DisplayFont;

	private static readonly Texture2D TexLobbyTeamSlot = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/mode_1vs1.png");
	private static readonly Texture2D TexLobbyStyleNormal = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/mode_style_play.png");

	// Persistent Shell: giữ cố định Background & LeftSidebar, cache sẵn Nhân vật, Sự kiện & Cửa hàng
	private const string CharacterScenePath = "res://scenes/ui/character_screen.tscn";
	private const string EventsScenePath = "res://scenes/ui/events_screen.tscn";
	private const string ShopScenePath = "res://scenes/ui/shop_screen.tscn";
	private const string SettingsModalScenePath = "res://prefabs/ui/settings_modal.tscn";
	private const string ModeSelectScenePath = "res://scenes/ui/mode_select_screen.tscn";
	private const string SocialDrawerScenePath = "res://prefabs/ui/lobby_social_drawer.tscn";
	private const string ProfileModalScenePath = "res://prefabs/ui/profile_modal.tscn";
	private const string DailyLoginModalScenePath = "res://prefabs/ui/daily_login_modal.tscn";
	private const string FirstTimeNameModalScenePath = "res://prefabs/ui/first_time_name_modal.tscn";
	private const string MatchFoundOverlayScenePath = "res://prefabs/ui/match_found_overlay.tscn";
	private const string PreMatchPrepScenePath = "res://scenes/ui/pre_match_prep_screen.tscn";
	private Control _embeddedHost;
	private Control _modalOverlayHost;
	private PackedScene _characterScene;
	private PackedScene _eventsScene;
	private PackedScene _shopScene;
	private CharacterScreen _characterScreen;
	private EventsScreen _eventsScreen;
	private ShopScreen _shopScreen;
	private Tween _tabContentTween;

	private int _currentTabIndex = 0;
	private ulong _lastBackPressMs = 0;

	public override void _Ready()
	{
		MobileUiHelper.ConfigureMobileBackNavigation(this);
		MobileUiHelper.SetKeepScreenOn(false);
		AudioManager.Instance?.PlayBgm("lobby");
		// Setup Left Sidebar Tabs (để LeftSidebar quản lý animation tab, LobbyScreen lắng nghe sự kiện chuyển tab)
		_leftSidebar = GetNodeOrNull<LeftSidebar>("LeftSidebar");
		_sidebarTabs = new SidebarTab[]
		{
			GetNodeOrNull<SidebarTab>("LeftSidebar/TabsVBox/Tab0_Sanh"),
			GetNodeOrNull<SidebarTab>("LeftSidebar/TabsVBox/Tab1_NhanVat"),
			GetNodeOrNull<SidebarTab>("LeftSidebar/TabsVBox/Tab2_SuKien"),
			GetNodeOrNull<SidebarTab>("LeftSidebar/TabsVBox/Tab3_CuaHang"),
			GetNodeOrNull<SidebarTab>("LeftSidebar/TabsVBox/Tab4_TuiDo")
		};

		if (_leftSidebar != null)
		{
			_leftSidebar.IsShellHost = true;
			_leftSidebar.TabSelected += OnTabSelected;
			_leftSidebar.TabReselected += OnTabReselected;
			_leftSidebar.SettingsRequested += OnSettingsRequested;
			_leftSidebar.SetSettingButtonVisible(false);
		}
		else
		{
			for (int i = 0; i < _sidebarTabs.Length; i++)
			{
				if (_sidebarTabs[i] != null)
				{
					_sidebarTabs[i].TabIndex = i;
					_sidebarTabs[i].TabSelected += OnTabSelected;
					_sidebarTabs[i].SetActive(i == _currentTabIndex, false);
				}
			}
		}

		// Tạo host cho màn hình con (nằm dưới LeftSidebar) và modal overlay (nằm trên LeftSidebar)
		SetupShellHosts();

		// Setup Name Banner
		_nameBanner ??= GetNodeOrNull<Control>("NameBanner");
		_nameBannerAvatar = GetNodeOrNull<TextureRect>("NameBanner/HeaderContent/AvatarFrame/AvatarTexture");
		_profileBtn = GetNodeOrNull<Button>("NameBanner/ProfileBtn");
		if (_profileBtn != null)
		{
			_profileBtn.Pressed += OpenProfileModal;
		}

		// Setup Right Column Buttons
		var mapBtn = GetNodeOrNull<BaseButton>("RightColumn/ModeCard/MapBtn");
		_modeTeamBtn = GetNodeOrNull<TextureButton>("RightColumn/ModeCard/ButtonsRow/Btn1vs1");
		_modeStyleBtn = GetNodeOrNull<TextureButton>("RightColumn/ModeCard/ButtonsRow/BtnStyle");
		_startBtn = GetNodeOrNull<TextureButton>("RightColumn/StartBtn");
		_startBtnLabel = GetNodeOrNull<Label>("RightColumn/StartBtn/Label");
		_modeMapTexture = GetNodeOrNull<TextureRect>("RightColumn/ModeCard/MapTexture");
		_modeTeamLabel = GetNodeOrNull<Label>("RightColumn/ModeCard/ButtonsRow/Btn1vs1/Label");
		_modeStyleLabel = GetNodeOrNull<Label>("RightColumn/ModeCard/ButtonsRow/BtnStyle/Label");

		if (mapBtn != null) mapBtn.Pressed += OnMapCardPressed;
		if (_modeTeamBtn != null) _modeTeamBtn.Pressed += OnMode1vs1Pressed;
		if (_modeStyleBtn != null) _modeStyleBtn.Pressed += OnModeStylePressed;
		if (_startBtn != null) _startBtn.Pressed += OnStartPressed;

		SetupMatchmaking();

		// Setup Lobby content refs, compact ChatPreviewBar & SettingsPanel
		_characterDisplay = GetNodeOrNull<Node2D>("CharacterDisplay");
		if (_characterDisplay != null) _characterDisplayBaseScale = _characterDisplay.Scale;
		_heroStageAnchor = GetNodeOrNull<Control>("HeroStageAnchor");
		_heroNameLabel = GetNodeOrNull<Label>("HeroStageAnchor/HeroNameTag/NameLabel");
		_topBar = GetNodeOrNull<Control>("TopBar");
		_lobbyMailBtn = GetNodeOrNull<TextureButton>("TopBar/TopHBox/LobbyMailBtn");
		if (_lobbyMailBtn != null)
		{
			_lobbyMailBtn.Pressed += OnLobbyMailBtnPressed;
		}
		_lobbySettingBtn = GetNodeOrNull<TextureButton>("TopBar/TopHBox/LobbySettingBtn");
		if (_lobbySettingBtn != null)
		{
			_lobbySettingBtn.Pressed += OnLobbySettingBtnPressed;
		}
		_dailyChestBox = GetNodeOrNull<Control>("DailyChestBox");
		_dailyChestIcon = GetNodeOrNull<TextureRect>("DailyChestBox/Wrap/VBox/ChestIcon");
		_dailyChestRedDot = GetNodeOrNull<Control>("DailyChestBox/Wrap/RedDot");
		_dailyChestBtn = GetNodeOrNull<Button>("DailyChestBox/Wrap/HitBtn");
		if (_dailyChestBtn != null)
		{
			_dailyChestBtn.Pressed += OpenDailyLoginModal;
		}
		_rightColumn = GetNodeOrNull<Control>("RightColumn");
		_chatBox = GetNodeOrNull<Control>("ChatPreviewBar");
		_previewLine1 = GetNodeOrNull<Label>("ChatPreviewBar/HBox/LinesVBox/Line1");
		_previewLine2 = GetNodeOrNull<Label>("ChatPreviewBar/HBox/LinesVBox/Line2");
		_previewUnreadBadge = GetNodeOrNull<Control>("ChatPreviewBar/HBox/IconWrap/UnreadBadge");
		_previewUnreadLabel = GetNodeOrNull<Label>("ChatPreviewBar/HBox/IconWrap/UnreadBadge/CountLabel");
		var openSocialBtn = GetNodeOrNull<Button>("ChatPreviewBar/ClickBtn");
		if (openSocialBtn != null)
		{
			openSocialBtn.Pressed += OnChatPreviewPressed;
		}

		_settingsPanel = GetNodeOrNull<SettingsPanel>("SettingsPanel");
		if (_settingsPanel != null)
		{
			_settingsPanel.Visible = false;
			_settingsPanel.ConfigureModalHost(_modalOverlayHost);
			_settingsPanel.GoToShopRequested += OnInventoryGoToShop;
			_settingsPanel.GoToEventsRequested += OnInventoryGoToEvents;
		}

		// Responsive character layout + DisplaySafeArea (né camera đục lỗ / tai thỏ cả 2 hướng xoay ngang)
		GetViewport().SizeChanged += UpdateLobbyLayout;
		Resized += UpdateLobbyLayout;
		UpdateLobbyLayout();
		MarketMobile.Utils.MobileUiHelper.WatchSafeArea(this, UpdateLobbyLayout);

		// Đồng bộ kinh tế & nhân vật dùng chung qua Autoload PlayerDataManager
		_coinBar = GetNodeOrNull<CoinBar>("TopBar/TopHBox/CurrenciesHBox/CoinBar");
		_rauBar = GetNodeOrNull<CoinBar>("TopBar/TopHBox/CurrenciesHBox/GemBar");
		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		if (_data != null)
		{
			_coinBar?.SetCoins(_data.Coins, animate: false);
			_rauBar?.SetCoins(_data.Rau, animate: false);
			_data.CurrenciesChanged += OnSharedCurrenciesChanged;
			_data.MatchConfigChanged += SyncModeCardVisual;
			_data.ProfileChanged += OnProfileChanged;
			_data.DailyLoginChanged += OnDailyLoginChanged;
			_data.RedDotSettingChanged += OnRedDotSettingChanged;
			SyncModeCardVisual();
			SyncProfileAvatarVisual(_data.AvatarStyleIndex);
			SyncDailyChestBadge();
			SyncMailBadge();

			var activeCharacter = _data.ActiveCharacter;
			if (_characterDisplay != null && activeCharacter != null)
			{
				if (_characterDisplay is AnimatedSprite2D stageAnim)
				{
					CharacterVisualCatalog.ApplyToStageSprite(stageAnim, activeCharacter.Id, _characterDisplayBaseScale);
				}
				_characterDisplay.Modulate = CharacterVisualCatalog.GetEffectiveTintWithSkin(activeCharacter, _data.EquippedShopSkinId);
			}
			if (_heroNameLabel != null && activeCharacter != null)
			{
				_heroNameLabel.Text = $"{activeCharacter.Name} · {activeCharacter.Role}";
			}
		}

		// Gắn hiệu ứng nhún (bounce) và tắt hover cho toàn bộ các nút bấm
		UIButtonHelper.AttachToAllButtons(this);
		if (openSocialBtn != null && _chatBox != null)
		{
			UIButtonHelper.AttachBounceEffect(openSocialBtn, 0.97f, ButtonPivotMode.Center, _chatBox);
		}
		if (_dailyChestBtn != null && _dailyChestBox != null)
		{
			UIButtonHelper.AttachBounceEffect(_dailyChestBtn, 0.94f, ButtonPivotMode.Center, _dailyChestBox);
		}

		// Nếu chuyển từ màn hình khác sang với cờ mở Túi đồ hoặc popup Cài đặt
		if (_data != null && _data.PendingOpenInventory)
		{
			_data.PendingOpenInventory = false;
			_currentTabIndex = 4;

			if (_leftSidebar != null) _leftSidebar.SetActiveTabVisual(4);

			if (_characterDisplay != null) _characterDisplay.Visible = false;
			if (_heroStageAnchor != null) _heroStageAnchor.Visible = false;
			if (_topBar != null) _topBar.Visible = false;
			if (_dailyChestBox != null) _dailyChestBox.Visible = false;
			if (_nameBanner != null) _nameBanner.Visible = false;
			if (_rightColumn != null) _rightColumn.Visible = false;
			if (_chatBox != null) _chatBox.Visible = false;
			_leftSidebar?.SetSettingButtonVisible(true);
			if (_settingsPanel != null)
			{
				_settingsPanel.RefreshInventory();
				_settingsPanel.Visible = true;
			}
		}

		if (_data != null && _data.PendingOpenSettings)
		{
			_data.PendingOpenSettings = false;
			OpenSettingsModal();
		}

		// Nếu là tài khoản vừa đăng ký lần đầu -> mở modal đặt tên trong game
		if (_data != null && (_data.NeedsInitialNameSetup || _data.PendingInitialNameSetup))
		{
			OpenFirstTimeNameModalDeferred();
		}

		// Khởi tạo ngầm màn hình Nhân vật & Cửa hàng ở các frame kế tiếp để chuyển tab tức thì
		PrewarmEmbeddedScreensAsync();

		// Đồng bộ thông báo Android (FCM token + lịch nhắc + xin quyền POST_NOTIFICATIONS đúng 1 lần khi vào Sảnh)
		InitLobbyNotificationsDeferred();

		// Kết nối WebSocket Realtime PvP khi đang ở phiên đăng nhập online
		_realtime = RealtimeMatchClient.Instance ?? GetNodeOrNull<RealtimeMatchClient>("/root/RealtimeMatchClient");
		if (_realtime != null && _data != null && _data.IsOnlineSession)
		{
			BindRealtimeEvents();
			_realtime.ConnectIfLoggedIn();
			if (_realtime.PendingRejoin != null && _realtime.PendingRejoin.InBattle)
			{
				OnRealtimeBattleRejoinReceived(_realtime.ConsumePendingRejoin());
			}
			else if (_realtime.PendingCustomInvite != null)
			{
				OnRealtimeCustomInviteReceived(_realtime.PendingCustomInvite);
			}
			else if (_realtime.ActiveCustomRoom != null)
			{
				OnRealtimeCustomRoomUpdated(_realtime.ActiveCustomRoom);
			}
		}
	}

	public override void _Notification(int what)
	{
		if (what != (int)NotificationWMGoBackRequest || !IsInsideTree()) return;
		if (!MobileUiHelper.TryConsumeBackRequest()) return;

		if (IsInstanceValid(_firstTimeNameModal) && _firstTimeNameModal.Visible)
		{
			return;
		}
		if (IsInstanceValid(_matchFoundOverlay) && _matchFoundOverlay.Visible)
		{
			return;
		}
		if (IsInstanceValid(_customRoomModal) && _customRoomModal.Visible)
		{
			_customRoomModal.Visible = false;
			return;
		}
		if (IsInstanceValid(_mailModal) && _mailModal.Visible)
		{
			_mailModal.HandleBackRequest();
			return;
		}
		if (IsInstanceValid(_settingsModal) && _settingsModal.Visible)
		{
			_settingsModal.HandleBackRequest();
			return;
		}
		if (IsInstanceValid(_profileModal) && _profileModal.Visible)
		{
			_profileModal.HandleBackRequest();
			return;
		}
		if (IsInstanceValid(_dailyLoginModal) && _dailyLoginModal.Visible)
		{
			_dailyLoginModal.CloseModal();
			return;
		}
		if (IsInstanceValid(_socialDrawer) && _socialDrawer.Visible)
		{
			_socialDrawer.HandleBackRequest();
			return;
		}
		if (IsInstanceValid(_modeSelectScreen) && _modeSelectScreen.Visible)
		{
			_modeSelectScreen.HandleBackRequest();
			return;
		}

		if (_currentTabIndex != 0)
		{
			bool subHandled = _currentTabIndex switch
			{
				1 => IsInstanceValid(_characterScreen) && _characterScreen.HandleBackRequest(),
				2 => IsInstanceValid(_eventsScreen) && _eventsScreen.HandleBackRequest(),
				3 => IsInstanceValid(_shopScreen) && _shopScreen.HandleBackRequest(),
				4 => IsInstanceValid(_settingsPanel) && _settingsPanel.HandleBackRequest(),
				_ => false
			};
			if (subHandled)
			{
				MobileUiHelper.HapticLight();
				return;
			}

			_leftSidebar?.SetActiveTabVisual(0);
			OnTabSelected(0);
			MobileUiHelper.HapticLight();
			return;
		}

		ulong now = Time.GetTicksMsec();
		if (_lastBackPressMs > 0 && now >= _lastBackPressMs && now - _lastBackPressMs <= 2200)
		{
			GetTree().Quit();
		}
		else
		{
			_lastBackPressMs = now;
			MobileUiHelper.HapticLight();
			ShowLobbyToast("Bấm Quay lại lần nữa để thoát game");
		}
	}

	public override void _ExitTree()
	{
		UnbindRealtimeEvents();
		_lobbyToastTween?.Kill();
		_searchTipTween?.Kill();
		_tabContentTween?.Kill();
		_dailyChestWiggleTween?.Kill();
		if (_leftSidebar != null)
		{
			_leftSidebar.TabSelected -= OnTabSelected;
			_leftSidebar.TabReselected -= OnTabReselected;
			_leftSidebar.SettingsRequested -= OnSettingsRequested;
		}
		if (_lobbySettingBtn != null)
		{
			_lobbySettingBtn.Pressed -= OnLobbySettingBtnPressed;
		}
		if (_settingsPanel != null)
		{
			_settingsPanel.GoToShopRequested -= OnInventoryGoToShop;
			_settingsPanel.GoToEventsRequested -= OnInventoryGoToEvents;
		}
		if (_data != null)
		{
			_data.CurrenciesChanged -= OnSharedCurrenciesChanged;
			_data.MatchConfigChanged -= SyncModeCardVisual;
			_data.ProfileChanged -= OnProfileChanged;
			_data.DailyLoginChanged -= OnDailyLoginChanged;
			_data.RedDotSettingChanged -= OnRedDotSettingChanged;
		}
		if (GetViewport() != null)
		{
			GetViewport().SizeChanged -= UpdateLobbyLayout;
		}
		Resized -= UpdateLobbyLayout;
	}

	private void OnSharedCurrenciesChanged(int coins, int rau)
	{
		_coinBar?.SetCoins(coins, animate: true);
		_rauBar?.SetCoins(rau, animate: true);
	}

	private void OnProfileChanged(string playerName, int avatarStyleIndex)
	{
		SyncProfileAvatarVisual(avatarStyleIndex);
	}

	private void SyncProfileAvatarVisual(int avatarStyleIndex)
	{
		if (_nameBannerAvatar == null) return;
		var tex = PlayerAvatarCatalog.GetTexture(avatarStyleIndex);
		if (tex != null) _nameBannerAvatar.Texture = tex;
	}

	private void UpdateLobbyLayout()
	{
		if (!IsInsideTree()) return;
		Vector4 safe = MarketMobile.Utils.MobileUiHelper.GetSafeAreaMargins(this);
		// Khớp đúng phần bù thực tế (đã trừ lề sẵn có của LeftSidebar & cụm nút mép phải) để không bị giãn cách thô
		float leftInset = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 36f, extraGap: 6f, maxExtra: 64f);
		float rightInset = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 24f, extraGap: 6f, maxExtra: 64f);

		if (_embeddedHost != null)
		{
			_embeddedHost.OffsetLeft = leftInset;
			_embeddedHost.OffsetRight = -rightInset;
		}
		if (_settingsPanel != null)
		{
			_settingsPanel.OffsetLeft = leftInset;
			_settingsPanel.OffsetRight = -rightInset;
		}
		if (_topBar is MarginContainer topMargin)
		{
			topMargin.AddThemeConstantOverride("margin_left", 382 + Mathf.RoundToInt(leftInset));
			topMargin.AddThemeConstantOverride("margin_right", 286 + Mathf.RoundToInt(rightInset));
		}
		if (_nameBanner != null)
		{
			_nameBanner.OffsetLeft = -270f - rightInset;
			_nameBanner.OffsetRight = -16f - rightInset;
		}
		if (_dailyChestBox != null)
		{
			_dailyChestBox.OffsetLeft = -224f - rightInset;
			_dailyChestBox.OffsetRight = -26f - rightInset;
		}
		if (_rightColumn != null)
		{
			_rightColumn.OffsetLeft = -486f - rightInset;
			_rightColumn.OffsetRight = -rightInset;
		}
		if (_chatBox != null)
		{
			_chatBox.OffsetLeft = 392f + leftInset;
			_chatBox.OffsetRight = 1128f + leftInset;
		}

		var hostSize = (Size.X > 10f && Size.Y > 10f) ? Size : GetViewportRect().Size;
		float stageLeft = SidebarTab.ActiveWidth + leftInset;
		float stageRight = Mathf.Max(stageLeft + 240f, hostSize.X - 486f - rightInset);
		float opticalCenterX = (stageLeft + stageRight) * 0.5f;
		float opticalCenterY = hostSize.Y * 0.395f;

		if (_characterDisplay != null)
		{
			_characterDisplay.Position = new Vector2(opticalCenterX, opticalCenterY);
		}
		if (_heroStageAnchor != null)
		{
			_heroStageAnchor.Position = new Vector2(opticalCenterX, opticalCenterY + 324f);
		}
	}

	private void OnLobbyMailBtnPressed()
	{
		if (_lobbyMailBtn != null)
		{
			_lobbyMailBtn.PivotOffset = _lobbyMailBtn.Size / 2f;
			var wiggle = CreateTween();
			wiggle.TweenProperty(_lobbyMailBtn, "rotation", Mathf.DegToRad(-12f), 0.10f)
				.SetTrans(Tween.TransitionType.Quad)
				.SetEase(Tween.EaseType.Out);
			wiggle.TweenProperty(_lobbyMailBtn, "rotation", 0f, 0.18f)
				.SetTrans(Tween.TransitionType.Back)
				.SetEase(Tween.EaseType.Out);
		}

		OpenMailModal();
	}

	private void OpenMailModal()
	{
		if (!IsInstanceValid(_mailModal))
		{
			var host = _modalOverlayHost ?? (Control)this;
			_mailModal = new MailModal();
			_mailModal.InboxUpdated += SyncMailBadge;
			_mailModal.RewardClaimed += OnMailRewardClaimed;
			host.AddChild(_mailModal);
		}

		_mailModal.OpenModal();
	}

	private void SyncMailBadge()
	{
		if (_lobbyMailBtn == null) return;
		int unread = MailInboxService.GetUnreadOrUnclaimedCount(_data);
		bool showBadge = unread > 0 && (_data?.ShowRedDotReminders ?? true);
		MobileUiHelper.SetControlRedDot(_lobbyMailBtn, showBadge, unread, null, new Vector2(4f, -4f));
	}

	private void OnMailRewardClaimed(string rewardSummary)
	{
		SyncMailBadge();
		if (string.IsNullOrEmpty(rewardSummary)) return;
		ShowLobbyToast($"Đã nhận quà thư: {rewardSummary}!");

		Vector2 origin = GetViewportRect().Size * 0.5f;
		if (_coinBar != null && rewardSummary.Contains("Vàng"))
		{
			MobileUiHelper.PlayCurrencyFlyEffect(this, "res://assets/sprites/icons/coin.png", origin, _coinBar.GetIconGlobalCenter(), 8, () => _coinBar?.PlayReceivePulse());
		}
		if (_rauBar != null && rewardSummary.Contains("Rau"))
		{
			MobileUiHelper.PlayCurrencyFlyEffect(this, "res://assets/sprites/icons/rau.png", origin, _rauBar.GetIconGlobalCenter(), 6, () => _rauBar?.PlayReceivePulse());
		}
	}

	private void OnLobbySettingBtnPressed()
	{
		if (_lobbySettingBtn != null)
		{
			_lobbySettingBtn.PivotOffset = _lobbySettingBtn.Size / 2f;
			var spinTween = CreateTween();
			spinTween.TweenProperty(_lobbySettingBtn, "rotation", Mathf.DegToRad(35f), 0.14f)
				.SetTrans(Tween.TransitionType.Quad)
				.SetEase(Tween.EaseType.Out);
			spinTween.TweenProperty(_lobbySettingBtn, "rotation", 0f, 0.18f)
				.SetTrans(Tween.TransitionType.Back)
				.SetEase(Tween.EaseType.Out);
		}

		OpenSettingsModal();
	}

	private void OnChatPreviewPressed()
	{
		EnsureSocialDrawer();
		_socialDrawer?.OpenDrawer();
	}

	private void EnsureSocialDrawer()
	{
		if (IsInstanceValid(_socialDrawer)) return;
		var host = _modalOverlayHost ?? (Control)this;
		var packed = GD.Load<PackedScene>(SocialDrawerScenePath);
		_socialDrawer = packed?.Instantiate<LobbySocialDrawer>();
		if (_socialDrawer != null)
		{
			_socialDrawer.PreviewUpdated += SyncChatPreviewBar;
			host.AddChild(_socialDrawer);
			SyncChatPreviewBar();
		}
	}

	private void SyncChatPreviewBar()
	{
		if (_socialDrawer == null) return;
		var (line1, line2, totalUnread) = _socialDrawer.GetPreviewSnapshot();
		if (_previewLine1 != null) _previewLine1.Text = line1;
		if (_previewLine2 != null) _previewLine2.Text = line2;
		if (_previewUnreadBadge != null) _previewUnreadBadge.Visible = totalUnread > 0;
		if (_previewUnreadLabel != null) _previewUnreadLabel.Text = totalUnread > 99 ? "99+" : totalUnread.ToString();
	}

	private void OnMapCardPressed()
	{
		OpenModeSelect("map");
	}

	private void OnMode1vs1Pressed()
	{
		OpenModeSelect("team");
	}

	private void OnModeStylePressed()
	{
		OpenModeSelect("type");
	}

	private void OpenModeSelect(string focusSection)
	{
		if (_matchmaking != null && _matchmaking.IsSearching) return;
		if (!IsInstanceValid(_modeSelectScreen))
		{
			var host = _modalOverlayHost ?? (Control)this;
			var packed = GD.Load<PackedScene>(ModeSelectScenePath);
			_modeSelectScreen = packed?.Instantiate<ModeSelectScreen>();
			if (_modeSelectScreen != null)
			{
				_modeSelectScreen.SelectionConfirmed += SyncModeCardVisual;
				host.AddChild(_modeSelectScreen);
			}
		}

		_modeSelectScreen?.OpenWithFocus(focusSection, animate: true);
	}

	private void SyncModeCardVisual()
	{
		if (_data == null) return;

		if (_modeTeamLabel != null)
		{
			_modeTeamLabel.Text = GameCatalog.GetTeamModeLabel(_data.SelectedTeamMode);
		}
		if (_modeTeamBtn != null)
		{
			if (TexLobbyTeamSlot != null) _modeTeamBtn.TextureNormal = TexLobbyTeamSlot;
			// Đồng bộ màu: 1 VS 1 giữ màu xám chuẩn, 2 VS 2 đổi màu hồng khớp nút 2vs2
			_modeTeamBtn.SelfModulate = _data.SelectedTeamMode == TeamMode.Duo2v2
				? new Color(1.0f, 0.44f, 0.64f, 1f)
				: Colors.White;
		}

		if (_modeStyleLabel != null)
		{
			_modeStyleLabel.Text = GameCatalog.GetPlayTypeShortLabel(_data.SelectedPlayType);
		}
		if (_modeStyleBtn != null)
		{
			if (_data.SelectedPlayType == PlayMatchType.Normal)
			{
				if (TexLobbyStyleNormal != null) _modeStyleBtn.TextureNormal = TexLobbyStyleNormal;
				_modeStyleBtn.SelfModulate = Colors.White;
			}
			else
			{
				if (TexLobbyTeamSlot != null) _modeStyleBtn.TextureNormal = TexLobbyTeamSlot;
				_modeStyleBtn.SelfModulate = _data.SelectedPlayType switch
				{
					PlayMatchType.Ranked => new Color(0.95f, 0.25f, 0.45f, 1f),
					PlayMatchType.Bot => new Color(0.28f, 0.68f, 1.0f, 1f),
					PlayMatchType.Custom => new Color(0.55f, 0.55f, 0.64f, 1f),
					_ => Colors.White
				};
			}
		}

		var map = GameCatalog.FindMap(_data.SelectedMapId);
		if (_modeMapTexture != null && map != null && !string.IsNullOrEmpty(map.TexturePath))
		{
			var tex = ResourceLoader.Load<Texture2D>(map.TexturePath);
			if (tex != null)
			{
				// Chỉ lấy phần tranh sạch 68% phía trên, cắt bỏ dải xanh mờ dưới đáy (chỉ dùng cho chữ ở màn Chọn Bản Đồ)
				var cleanAtlas = new AtlasTexture
				{
					Atlas = tex,
					Region = new Rect2(0, 0, tex.GetWidth(), Mathf.Floor(tex.GetHeight() * 0.68f))
				};
				_modeMapTexture.Texture = cleanAtlas;
			}
			_modeMapTexture.Modulate = map.BannerTint;
		}
	}

	private void SetupMatchmaking()
	{
		if (_startBtn != null && _startBtnLabel != null)
		{
			_startSubLabel = new Label
			{
				Name = "SearchInfoLabel",
				Visible = false,
				MouseFilter = MouseFilterEnum.Ignore,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				ClipText = true
			};
			_startSubLabel.SetAnchorsPreset(LayoutPreset.BottomWide);
			_startSubLabel.OffsetLeft = 60f;
			_startSubLabel.OffsetRight = -20f;
			_startSubLabel.OffsetTop = -64f;
			_startSubLabel.OffsetBottom = -22f;

			var font = _startBtnLabel.GetThemeFont("font");
			if (font != null) _startSubLabel.AddThemeFontOverride("font", font);
			_startSubLabel.AddThemeFontSizeOverride("font_size", 25);
			_startSubLabel.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.84f, 0.98f));
			_startSubLabel.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.6f));
			_startSubLabel.AddThemeConstantOverride("outline_size", 4);
			_startBtn.AddChild(_startSubLabel);
		}

		_matchmaking = new LobbyMatchmakingController { Name = "MatchmakingController" };
		_matchmaking.MatchmakingStateChanged += OnMatchmakingStateChanged;
		_matchmaking.MatchmakingTick += OnMatchmakingTick;
		_matchmaking.MatchFound += OnMatchFound;
		_matchmaking.PenaltyTick += OnMatchmakingPenaltyTick;
		_matchmaking.PenaltyEnded += OnMatchmakingPenaltyEnded;
		AddChild(_matchmaking);
	}

	private void OnStartPressed()
	{
		if (_matchmaking == null) return;
		if (_matchmaking.IsInPenalty) return;

		if (_matchmaking.IsSearching)
		{
			_matchmaking.CancelSearch();
			GD.Print("[LobbyScreen] Đã hủy tìm trận.");
			return;
		}

		var playType = _data != null ? _data.SelectedPlayType : PlayMatchType.Normal;
		var teamMode = _data != null ? _data.SelectedTeamMode : TeamMode.Solo1v1;
		string mapId = _data != null ? _data.SelectedMapId : "map_cho_dau_moi";

		bool useOnlinePvp = _data != null && _data.IsOnlineSession && _realtime != null && playType != PlayMatchType.Bot;
		if (useOnlinePvp)
		{
			if (playType == PlayMatchType.Ranked && !_data.IsRankedUnlocked)
			{
				ShowLobbyToast($"Chế độ Xếp hạng yêu cầu đạt cấp {PlayerDataManager.RankRequiredLevel}!");
				return;
			}
			if (playType == PlayMatchType.Custom)
			{
				OpenCustomRoomModal();
				return;
			}
			_matchmaking.StartOnlineSearch(playType, teamMode, mapId);
			return;
		}

		_matchmaking.StartSearch(playType, teamMode, mapId);
	}

	private Control _searchTipBanner;
	private Label _searchTipLabel;
	private Tween _searchTipTween;
	private int _searchTipStartIdx = 0;
	private int _lastShownTipIdx = -1;

	private void OnMatchmakingStateChanged(bool isSearching)
	{
		UpdateStartButtonVisual(isSearching, _matchmaking != null ? _matchmaking.ElapsedSeconds : 0);
		if (isSearching)
		{
			_searchTipStartIdx = (int)(Time.GetTicksMsec() % (ulong)MobileUiHelper.GameplayTips.Length);
			_lastShownTipIdx = -1;
			UpdateSearchTipBanner(true, 0);
		}
		else
		{
			UpdateSearchTipBanner(false, 0);
		}
	}

	private void OnMatchmakingTick(int elapsedSeconds)
	{
		if (_matchmaking != null && _matchmaking.IsSearching)
		{
			UpdateStartButtonVisual(true, elapsedSeconds);
			UpdateSearchTipBanner(true, elapsedSeconds);
		}
	}

	private const int SearchTipDelaySeconds = 5;

	private void UpdateSearchTipBanner(bool show, int elapsedSeconds)
	{
		// Chỉ hiện mẹo tìm trận sau khi đã chờ tối thiểu 5 giây (không hiện tức thì ngay khi bấm Bắt đầu)
		if (!show || _currentTabIndex != 0 || elapsedSeconds < SearchTipDelaySeconds)
		{
			if (IsInstanceValid(_searchTipBanner)) _searchTipBanner.Visible = false;
			return;
		}

		if (!IsInstanceValid(_searchTipBanner))
		{
			var host = _modalOverlayHost ?? (Control)this;
			_searchTipBanner = MobileUiHelper.CreateSoftScrimBanner(
				"SearchGameplayTipBanner",
				out _searchTipLabel,
				fontSize: 24,
				padX: 84f,
				padY: 18f);
			_searchTipBanner.Visible = false;
			// Dải mờ cao thoáng (84px) ở khoảng trống phía trên nhân vật, chữ rộng rãi không sát mép trên/dưới và không che khung chat
			_searchTipBanner.SetAnchorsPreset(LayoutPreset.CenterTop);
			_searchTipBanner.OffsetLeft = -560f;
			_searchTipBanner.OffsetRight = 560f;
			_searchTipBanner.OffsetTop = 104f;
			_searchTipBanner.OffsetBottom = 188f;
			host.AddChild(_searchTipBanner);
		}

		int tipStep = (elapsedSeconds - SearchTipDelaySeconds) / 5;
		int nextIdx = (_searchTipStartIdx + tipStep) % MobileUiHelper.GameplayTips.Length;
		bool justAppeared = !_searchTipBanner.Visible;
		_searchTipBanner.Visible = true;
		if (justAppeared || (nextIdx != _lastShownTipIdx && IsInstanceValid(_searchTipLabel)))
		{
			_lastShownTipIdx = nextIdx;
			_searchTipLabel.Text = MobileUiHelper.GetGameplayTip(nextIdx);
			_searchTipTween?.Kill();
			_searchTipBanner.Modulate = new Color(1, 1, 1, 0f);
			_searchTipTween = CreateTween();
			_searchTipTween.TweenProperty(_searchTipBanner, "modulate:a", 1f, 0.30f);
		}
	}

	private void OnMatchFound(int playTypeInt, int teamModeInt, string mapId)
	{
		MobileUiHelper.HapticHeavy();
		var playType = (PlayMatchType)playTypeInt;
		var teamMode = (TeamMode)teamModeInt;
		var map = GameCatalog.FindMap(mapId);
		GD.Print($"[LobbyScreen] Đã tìm thấy trận: {GameCatalog.GetPlayTypeShortLabel(playType)} · {GameCatalog.GetTeamModeLabel(teamMode)} · {map?.Name}");
		OpenMatchFoundOverlay(playType, teamMode, mapId);
	}

	private void OpenMatchFoundOverlay(PlayMatchType playType, TeamMode teamMode, string mapId)
	{
		if (!IsInstanceValid(_matchFoundOverlay))
		{
			var host = _modalOverlayHost ?? (Control)this;
			var packed = GD.Load<PackedScene>(MatchFoundOverlayScenePath);
			_matchFoundOverlay = packed?.Instantiate<MatchFoundOverlay>();
			if (_matchFoundOverlay != null)
			{
				_matchFoundOverlay.AllPlayersReady += OnAllPlayersReady;
				_matchFoundOverlay.MatchDeclined += OnMatchDeclined;
				host.AddChild(_matchFoundOverlay);
			}
		}

		_matchFoundOverlay?.OpenForMatch(playType, teamMode, mapId);
	}

	private void OnMatchDeclined(bool selfTimedOut)
	{
		if (selfTimedOut)
		{
			_matchmaking?.ApplyDeclinePenalty(30f);
			GD.Print("[LobbyScreen] Hết giờ không xác nhận trận — áp dụng phạt chờ 30s.");
		}
		else
		{
			GD.Print("[LobbyScreen] Trận đấu đã bị hủy do người chơi khác không xác nhận.");
		}
	}

	private void OnMatchmakingPenaltyTick(int remainingSeconds)
	{
		UpdateStartButtonVisual(false, 0);
	}

	private void OnMatchmakingPenaltyEnded()
	{
		UpdateStartButtonVisual(false, 0);
	}

	private void OnAllPlayersReady(int playTypeInt, int teamModeInt, string mapId)
	{
		GetTree().ChangeSceneToFile(PreMatchPrepScenePath);
	}

	private void UpdateStartButtonVisual(bool isSearching, int elapsedSeconds)
	{
		if (_startBtn == null || _startBtnLabel == null) return;

		if (_matchmaking != null && _matchmaking.IsInPenalty)
		{
			_startBtn.Disabled = true;
			_startBtn.SelfModulate = new Color(0.68f, 0.56f, 0.56f, 0.92f);
			_startBtnLabel.OffsetTop = -22f;
			_startBtnLabel.AddThemeFontSizeOverride("font_size", 42);
			_startBtnLabel.Text = $"Chờ  {LobbyMatchmakingController.FormatElapsed(_matchmaking.PenaltySecondsRemaining)}";

			if (_startSubLabel != null)
			{
				_startSubLabel.Text = "Tự hủy trận · Chờ hết giờ để tìm lại";
				_startSubLabel.Visible = true;
			}
			return;
		}

		_startBtn.Disabled = false;
		if (isSearching)
		{
			_startBtn.SelfModulate = new Color(0.95f, 0.56f, 0.56f, 1f);
			_startBtnLabel.OffsetTop = -22f;
			_startBtnLabel.AddThemeFontSizeOverride("font_size", 44);
			_startBtnLabel.Text = $"Hủy  {LobbyMatchmakingController.FormatElapsed(elapsedSeconds)}";

			if (_startSubLabel != null && _matchmaking != null)
			{
				var map = GameCatalog.FindMap(_matchmaking.ActiveMapId);
				_startSubLabel.Text = $"{GameCatalog.GetPlayTypeShortLabel(_matchmaking.ActivePlayType)} · {GameCatalog.GetTeamModeLabel(_matchmaking.ActiveTeamMode)} · {map?.Name}";
				_startSubLabel.Visible = true;
			}
		}
		else
		{
			_startBtn.SelfModulate = Colors.White;
			_startBtnLabel.OffsetTop = 0f;
			_startBtnLabel.AddThemeFontSizeOverride("font_size", 62);
			_startBtnLabel.Text = "Bắt đầu!";
			if (_startSubLabel != null) _startSubLabel.Visible = false;
		}
	}

	private void OnTabReselected(int tabIndex)
	{
		if (tabIndex == 2 && _currentTabIndex == 2 && _eventsScreen != null)
		{
			_eventsScreen.ReturnToPosterList(animate: true);
		}
	}

	private void OnTabSelected(int tabIndex)
	{
		if (tabIndex == _currentTabIndex || _sidebarTabs == null || tabIndex < 0 || tabIndex >= _sidebarTabs.Length)
			return;

		GD.Print($"Switching from tab {_currentTabIndex} to {tabIndex}");

		if (_leftSidebar == null)
		{
			if (_sidebarTabs[_currentTabIndex] != null)
			{
				_sidebarTabs[_currentTabIndex].SetActive(false, true);
			}

			if (_sidebarTabs[tabIndex] != null)
			{
				_sidebarTabs[tabIndex].SetActive(true, true);
			}
		}

		_currentTabIndex = tabIndex;

		// Xác định màn hình đích trong Persistent Shell
		bool isChars = tabIndex == 1;
		bool isEvents = tabIndex == 2;
		bool isShop = tabIndex == 3;
		bool isInventory = tabIndex == 4;
		bool isLobby = !isChars && !isEvents && !isShop && !isInventory;

		if (!isChars && _characterScreen != null)
		{
			_characterScreen.OnDeactivatedInShell();
			_characterScreen.Visible = false;
		}
		if (!isEvents && _eventsScreen != null)
		{
			_eventsScreen.OnDeactivatedInShell();
			_eventsScreen.Visible = false;
		}
		if (!isShop && _shopScreen != null)
		{
			_shopScreen.OnDeactivatedInShell();
			_shopScreen.Visible = false;
		}

		if (_characterDisplay != null) _characterDisplay.Visible = isLobby;
		if (_heroStageAnchor != null) _heroStageAnchor.Visible = isLobby;
		if (_topBar != null) _topBar.Visible = isLobby;
		if (_dailyChestBox != null) _dailyChestBox.Visible = isLobby;
		if (_nameBanner != null) _nameBanner.Visible = isLobby;
		if (_rightColumn != null) _rightColumn.Visible = isLobby;
		if (_chatBox != null) _chatBox.Visible = isLobby;
		if (IsInstanceValid(_searchTipBanner))
		{
			_searchTipBanner.Visible = isLobby && _matchmaking != null && _matchmaking.IsSearching && _matchmaking.ElapsedSeconds >= SearchTipDelaySeconds;
		}
		if (_settingsPanel != null) _settingsPanel.Visible = isInventory;
		_leftSidebar?.SetSettingButtonVisible(!isLobby);

		_tabContentTween?.Kill();

		if (isChars)
		{
			var chars = EnsureCharacterScreen();
			if (chars != null)
			{
				chars.OnActivatedInShell();
				FadeInControl(chars);
			}
		}
		else if (isEvents)
		{
			var eventsScreen = EnsureEventsScreen();
			if (eventsScreen != null)
			{
				eventsScreen.OnActivatedInShell();
				FadeInControl(eventsScreen);
			}
		}
		else if (isShop)
		{
			var shop = EnsureShopScreen();
			if (shop != null)
			{
				shop.OnActivatedInShell();
				FadeInControl(shop);
			}
		}
		else if (isInventory)
		{
			if (_settingsPanel != null)
			{
				_settingsPanel.RefreshInventory();
				FadeInControl(_settingsPanel);
			}
		}
		else
		{
			SyncLobbyCharacterAndCurrencies();
			FadeInLobbyNodes();
		}
	}

	private void SetupShellHosts()
	{
		_embeddedHost = new Control
		{
			Name = "EmbeddedHost",
			MouseFilter = MouseFilterEnum.Ignore
		};
		_embeddedHost.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(_embeddedHost);

		if (_leftSidebar != null)
		{
			MoveChild(_embeddedHost, _leftSidebar.GetIndex());
		}

		_modalOverlayHost = new Control
		{
			Name = "ModalOverlayHost",
			MouseFilter = MouseFilterEnum.Ignore
		};
		_modalOverlayHost.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(_modalOverlayHost);
	}

	private async void PrewarmEmbeddedScreensAsync()
	{
		var tree = GetTree();
		if (tree == null) return;

		// Chờ qua 1 frame để LobbyScreen hiển thị ngay lập tức rồi mới cache sẵn các tab còn lại
		await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		EnsureCharacterScreen();

		await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		EnsureShopScreen();

		await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		EnsureEventsScreen();

		await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		EnsureSocialDrawer();
	}

	private EventsScreen EnsureEventsScreen()
	{
		if (_eventsScreen != null) return _eventsScreen;
		if (_embeddedHost == null) return null;

		_eventsScene ??= GD.Load<PackedScene>(EventsScenePath);
		if (_eventsScene == null) return null;

		var instance = _eventsScene.Instantiate<EventsScreen>();
		instance.Visible = false;
		_embeddedHost.AddChild(instance);
		instance.ConfigureEmbeddedInShell(_leftSidebar, _modalOverlayHost);
		_eventsScreen = instance;
		return _eventsScreen;
	}

	private CharacterScreen EnsureCharacterScreen()
	{
		if (_characterScreen != null) return _characterScreen;
		if (_embeddedHost == null) return null;

		_characterScene ??= GD.Load<PackedScene>(CharacterScenePath);
		if (_characterScene == null) return null;

		var instance = _characterScene.Instantiate<CharacterScreen>();
		instance.Visible = false;
		_embeddedHost.AddChild(instance);
		instance.ConfigureEmbeddedInShell(_leftSidebar, _modalOverlayHost);
		_characterScreen = instance;
		return _characterScreen;
	}

	private ShopScreen EnsureShopScreen()
	{
		if (_shopScreen != null) return _shopScreen;
		if (_embeddedHost == null) return null;

		_shopScene ??= GD.Load<PackedScene>(ShopScenePath);
		if (_shopScene == null) return null;

		var instance = _shopScene.Instantiate<ShopScreen>();
		instance.Visible = false;
		_embeddedHost.AddChild(instance);
		instance.ConfigureEmbeddedInShell(_leftSidebar, _modalOverlayHost);
		_shopScreen = instance;
		return _shopScreen;
	}

	private void SyncLobbyCharacterAndCurrencies()
	{
		if (_data == null) return;

		_coinBar?.SetCoins(_data.Coins, animate: false);
		_rauBar?.SetCoins(_data.Rau, animate: false);

		var activeCharacter = _data.ActiveCharacter;
		if (_characterDisplay != null && activeCharacter != null)
		{
			if (_characterDisplay is AnimatedSprite2D stageAnim)
			{
				CharacterVisualCatalog.ApplyToStageSprite(stageAnim, activeCharacter.Id, _characterDisplayBaseScale);
			}
			_characterDisplay.Modulate = CharacterVisualCatalog.GetEffectiveTintWithSkin(activeCharacter, _data.EquippedShopSkinId);
		}
		if (_heroNameLabel != null && activeCharacter != null)
		{
			_heroNameLabel.Text = $"{activeCharacter.Name} · {activeCharacter.Role}";
		}
	}

	private void FadeInControl(Control target)
	{
		if (target == null) return;
		target.Visible = true;
		target.Modulate = new Color(1f, 1f, 1f, 0f);

		_tabContentTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		_tabContentTween.TweenProperty(target, "modulate:a", 1f, 0.14f);
	}

	private void FadeInLobbyNodes()
	{
		var activeColor = CharacterVisualCatalog.GetEffectiveTintWithSkin(_data?.ActiveCharacter, _data?.EquippedShopSkinId);
		Control[] controls = { _topBar, _dailyChestBox, _nameBanner, _rightColumn, _chatBox, _heroStageAnchor };

		_tabContentTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		foreach (var ctrl in controls)
		{
			if (ctrl == null) continue;
			ctrl.Modulate = new Color(1f, 1f, 1f, 0f);
			_tabContentTween.TweenProperty(ctrl, "modulate:a", 1f, 0.14f);
		}

		if (_characterDisplay != null)
		{
			_characterDisplay.Modulate = new Color(activeColor.R, activeColor.G, activeColor.B, 0f);
			_tabContentTween.TweenProperty(_characterDisplay, "modulate:a", activeColor.A, 0.14f);
		}
	}

	private void OnSettingsRequested()
	{
		OpenSettingsModal();
	}

	private void OpenSettingsModal()
	{
		if (!IsInstanceValid(_settingsModal))
		{
			var host = _modalOverlayHost ?? (Control)this;
			var packed = GD.Load<PackedScene>(SettingsModalScenePath);
			_settingsModal = packed?.Instantiate<SettingsModal>();
			if (_settingsModal != null)
			{
				_settingsModal.LogoutRequested += OnLogoutPressed;
				host.AddChild(_settingsModal);
			}
		}

		_settingsModal?.OpenModal();
	}

	private void OpenProfileModal()
	{
		if (!IsInstanceValid(_profileModal))
		{
			var host = _modalOverlayHost ?? (Control)this;
			var packed = GD.Load<PackedScene>(ProfileModalScenePath);
			_profileModal = packed?.Instantiate<ProfileModal>();
			if (_profileModal != null)
			{
				host.AddChild(_profileModal);
			}
		}

		_profileModal?.OpenModal();
	}

	private void OnDailyLoginChanged(int claimedDays, bool canClaimToday)
	{
		SyncDailyChestBadge();
	}

	private void OnRedDotSettingChanged(bool enabled)
	{
		SyncDailyChestBadge();
		SyncMailBadge();
	}

	private void SyncDailyChestBadge()
	{
		bool canClaim = _data != null && _data.CanClaimDailyLoginToday;
		bool showRedDot = canClaim && (_data?.ShowRedDotReminders ?? true);
		if (_dailyChestRedDot != null)
		{
			_dailyChestRedDot.Visible = showRedDot;
		}

		_dailyChestWiggleTween?.Kill();
		if (_dailyChestIcon != null)
		{
			_dailyChestIcon.Rotation = 0f;
			if (canClaim)
			{
				_dailyChestIcon.PivotOffset = _dailyChestIcon.CustomMinimumSize * 0.5f;
				_dailyChestWiggleTween = CreateTween().SetLoops();
				_dailyChestWiggleTween.TweenInterval(1.8f);
				_dailyChestWiggleTween.TweenProperty(_dailyChestIcon, "rotation", Mathf.DegToRad(-8f), 0.08f);
				_dailyChestWiggleTween.TweenProperty(_dailyChestIcon, "rotation", Mathf.DegToRad(8f), 0.12f);
				_dailyChestWiggleTween.TweenProperty(_dailyChestIcon, "rotation", Mathf.DegToRad(-5f), 0.10f);
				_dailyChestWiggleTween.TweenProperty(_dailyChestIcon, "rotation", 0f, 0.08f);
			}
		}
	}

	private void OpenDailyLoginModal()
	{
		if (!IsInstanceValid(_dailyLoginModal))
		{
			var host = _modalOverlayHost ?? (Control)this;
			var packed = GD.Load<PackedScene>(DailyLoginModalScenePath);
			_dailyLoginModal = packed?.Instantiate<DailyLoginModal>();
			if (_dailyLoginModal != null)
			{
				_dailyLoginModal.RewardClaimed += OnDailyLoginRewardClaimed;
				host.AddChild(_dailyLoginModal);
			}
		}

		_dailyLoginModal?.OpenModal();
	}

	private void OnDailyLoginRewardClaimed(int day, string rewardSummary)
	{
		SyncDailyChestBadge();
		ShowLobbyToast($"Đã nhận quà Ngày {day}: {rewardSummary}!");

		Vector2 origin = GetViewportRect().Size * 0.5f;
		if (_coinBar != null && !string.IsNullOrEmpty(rewardSummary) && rewardSummary.Contains("Vàng"))
		{
			MobileUiHelper.PlayCurrencyFlyEffect(this, "res://assets/sprites/icons/coin.png", origin, _coinBar.GetIconGlobalCenter(), 8, () => _coinBar?.PlayReceivePulse());
		}
		if (_rauBar != null && !string.IsNullOrEmpty(rewardSummary) && rewardSummary.Contains("Rau"))
		{
			MobileUiHelper.PlayCurrencyFlyEffect(this, "res://assets/sprites/icons/rau.png", origin, _rauBar.GetIconGlobalCenter(), 6, () => _rauBar?.PlayReceivePulse());
		}
	}

	private async void OpenFirstTimeNameModalDeferred()
	{
		var tree = GetTree();
		if (tree == null) return;
		await ToSignal(tree.CreateTimer(0.18), SceneTreeTimer.SignalName.Timeout);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		if (_data == null || (!_data.NeedsInitialNameSetup && !_data.PendingInitialNameSetup)) return;

		if (!IsInstanceValid(_firstTimeNameModal))
		{
			var host = _modalOverlayHost ?? (Control)this;
			var packed = GD.Load<PackedScene>(FirstTimeNameModalScenePath);
			_firstTimeNameModal = packed?.Instantiate<FirstTimeNameModal>();
			if (_firstTimeNameModal != null)
			{
				_firstTimeNameModal.NameCompleted += OnFirstTimeNameCompleted;
				host.AddChild(_firstTimeNameModal);
			}
		}

		_firstTimeNameModal?.OpenModal();
	}

	private void OnFirstTimeNameCompleted(string displayName)
	{
		ShowLobbyToast($"Chào mừng {displayName} gia nhập Chợ Phiên!");
		var notifier = NotificationManager.Instance ?? GetNodeOrNull<NotificationManager>("/root/NotificationManager");
		notifier?.PromptPermissionOnceInLobby();
	}

	private async void InitLobbyNotificationsDeferred()
	{
		var tree = GetTree();
		if (tree == null) return;
		await ToSignal(tree.CreateTimer(1.2), SceneTreeTimer.SignalName.Timeout);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;

		var notifier = NotificationManager.Instance ?? GetNodeOrNull<NotificationManager>("/root/NotificationManager");
		if (notifier == null) return;

		bool waitForFirstTimeName = (_data != null && (_data.NeedsInitialNameSetup || _data.PendingInitialNameSetup))
			|| (IsInstanceValid(_firstTimeNameModal) && _firstTimeNameModal.Visible);
		await notifier.OnLobbyEnteredAsync(allowPermissionPrompt: !waitForFirstTimeName);
	}

	private void OnInventoryGoToShop(int shopTabIndex)
	{
		if (_data != null && shopTabIndex >= 0)
		{
			_data.PendingShopTabIndex = shopTabIndex;
		}
		if (_leftSidebar != null)
		{
			_leftSidebar.SelectTab(3);
		}
	}

	private void OnInventoryGoToEvents()
	{
		if (_leftSidebar != null)
		{
			_leftSidebar.SelectTab(2);
		}
	}

	private async void OnLogoutPressed()
	{
		_realtime?.Disconnect();
		var notifier = NotificationManager.Instance ?? GetNodeOrNull<NotificationManager>("/root/NotificationManager");
		if (notifier != null)
		{
			await notifier.OnPlayerLoggingOutAsync();
		}
		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		if (api != null)
		{
			await api.LogoutAsync();
		}
		_data?.ClearOnlineSession();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		GetTree().ChangeSceneToFile("res://scenes/ui/login_screen.tscn");
	}

	private void BindRealtimeEvents()
	{
		if (_realtime == null) return;
		UnbindRealtimeEvents();
		_realtime.MatchFoundReceived += OnRealtimeMatchFound;
		_realtime.MatchCancelled += OnRealtimeMatchCancelled;
		_realtime.BattleCreated += OnRealtimeBattleCreated;
		_realtime.BattleRejoinReceived += OnRealtimeBattleRejoinReceived;
		_realtime.CustomRoomUpdated += OnRealtimeCustomRoomUpdated;
		_realtime.CustomRoomLeft += OnRealtimeCustomRoomLeft;
		_realtime.CustomKicked += OnRealtimeCustomKicked;
		_realtime.CustomInviteReceived += OnRealtimeCustomInviteReceived;
		_realtime.ServerErrorReceived += OnRealtimeServerError;
		_realtime.KickedReceived += OnRealtimeKicked;
		_realtime.FriendRequestReceived += OnRealtimeFriendRequestReceived;
		_realtime.FriendRequestAccepted += OnRealtimeFriendRequestAccepted;
		_realtime.MarketListingSold += OnRealtimeMarketListingSold;
	}

	private void UnbindRealtimeEvents()
	{
		if (_realtime == null) return;
		_realtime.MatchFoundReceived -= OnRealtimeMatchFound;
		_realtime.MatchCancelled -= OnRealtimeMatchCancelled;
		_realtime.BattleCreated -= OnRealtimeBattleCreated;
		_realtime.BattleRejoinReceived -= OnRealtimeBattleRejoinReceived;
		_realtime.CustomRoomUpdated -= OnRealtimeCustomRoomUpdated;
		_realtime.CustomRoomLeft -= OnRealtimeCustomRoomLeft;
		_realtime.CustomKicked -= OnRealtimeCustomKicked;
		_realtime.CustomInviteReceived -= OnRealtimeCustomInviteReceived;
		_realtime.ServerErrorReceived -= OnRealtimeServerError;
		_realtime.KickedReceived -= OnRealtimeKicked;
		_realtime.FriendRequestReceived -= OnRealtimeFriendRequestReceived;
		_realtime.FriendRequestAccepted -= OnRealtimeFriendRequestAccepted;
		_realtime.MarketListingSold -= OnRealtimeMarketListingSold;
	}

	private void OnRealtimeMatchFound(
		string pendingId,
		PlayMatchType playType,
		TeamMode teamMode,
		string mapId,
		int yourTeam,
		int timeoutSeconds,
		List<RealtimePlayerDto> players)
	{
		_matchmaking?.StopSearchFromServer();
		if (!IsInstanceValid(_matchFoundOverlay))
		{
			var host = _modalOverlayHost ?? (Control)this;
			var packed = GD.Load<PackedScene>(MatchFoundOverlayScenePath);
			_matchFoundOverlay = packed?.Instantiate<MatchFoundOverlay>();
			if (_matchFoundOverlay != null)
			{
				_matchFoundOverlay.AllPlayersReady += OnAllPlayersReady;
				_matchFoundOverlay.MatchDeclined += OnMatchDeclined;
				host.AddChild(_matchFoundOverlay);
			}
		}
		_matchFoundOverlay?.OpenForOnlineMatch(pendingId, playType, teamMode, mapId, timeoutSeconds, players);
	}

	private void OnRealtimeMatchCancelled(string pendingId, string reason, bool declinedByMe)
	{
		if (!string.IsNullOrWhiteSpace(reason))
		{
			ShowLobbyToast(reason);
		}
	}

	private void OnRealtimeBattleCreated(
		string roomId,
		string matchId,
		PlayMatchType playType,
		TeamMode teamMode,
		string mapId,
		int yourTeam,
		int prepTimeoutSeconds,
		List<RealtimePlayerDto> players)
	{
		_matchmaking?.StopSearchFromServer();
		_matchFoundOverlay?.CloseFromServerBattleCreated();
		if (_customRoomModal != null) _customRoomModal.Visible = false;
		if (_customInviteBanner != null) _customInviteBanner.Visible = false;
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		GetTree().ChangeSceneToFile(PreMatchPrepScenePath);
	}

	private void OnRealtimeBattleRejoinReceived(RealtimeBattleRejoinDto rejoin)
	{
		if (rejoin == null || !rejoin.InBattle) return;
		if (!IsInstanceValid(this) || !IsInsideTree()) return;

		_realtime?.ConsumePendingRejoin();
		_matchmaking?.StopSearchFromServer();
		_matchFoundOverlay?.CloseFromServerBattleCreated();
		if (_customRoomModal != null) _customRoomModal.Visible = false;
		if (_customInviteBanner != null) _customInviteBanner.Visible = false;

		ShowLobbyToast("Đang quay lại trận đấu đang diễn ra...");

		if (string.Equals(rejoin.Phase, "prep", System.StringComparison.OrdinalIgnoreCase))
		{
			GetTree().ChangeSceneToFile(PreMatchPrepScenePath);
			return;
		}

		var map = GameCatalog.FindMap(rejoin.MapId);
		string scenePath = !string.IsNullOrEmpty(map?.ScenePath)
			? map.ScenePath
			: "res://scenes/gameplay/map_01_market_village.tscn";
		if (_data != null)
		{
			_data.ActiveMatchScenePath = scenePath;
		}

		if (rejoin.GoSent)
		{
			GetTree().ChangeSceneToFile(scenePath);
		}
		else
		{
			GetTree().ChangeSceneToFile("res://scenes/ui/match_loading_screen.tscn");
		}
	}

	private void OnRealtimeCustomRoomUpdated(RealtimeCustomRoomDto room)
	{
		EnsureCustomRoomModal();
		if (_customRoomModal != null)
		{
			_customRoomModal.Visible = true;
			_customRoomModal.MoveToFront();
		}
		RefreshCustomRoomModal(room);
	}

	private void OnRealtimeCustomRoomLeft()
	{
		if (_customRoomModal != null && _customRoomModal.Visible)
		{
			RefreshCustomRoomModal(null);
		}
	}

	private void OnRealtimeCustomKicked(string roomCode, string reason)
	{
		if (_customRoomModal != null)
		{
			_customRoomModal.Visible = false;
		}
		ShowLobbyToast(string.IsNullOrWhiteSpace(reason) ? "Bạn đã bị mời ra khỏi phòng Custom!" : reason);
	}

	private async void OnRealtimeKicked(string reason)
	{
		string msg = string.IsNullOrWhiteSpace(reason)
			? "Phiên đăng nhập đã kết thúc. Vui lòng đăng nhập lại!"
			: reason;
		ShowLobbyToast(msg);

		_matchmaking?.StopSearchFromServer();
		_realtime?.Disconnect();
		ApiClient.Instance?.ClearSession();
		_data?.ClearOnlineSession();

		await ToSignal(GetTree().CreateTimer(1.2), SceneTreeTimer.SignalName.Timeout);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		GetTree().ChangeSceneToFile("res://scenes/ui/login_screen.tscn");
	}

	private void OnRealtimeFriendRequestReceived(string fromPlayerId, string fromName, string fromCode)
	{
		ShowLobbyToast($"{fromName} vừa gửi lời mời kết bạn!");
		if (IsInstanceValid(_socialDrawer))
		{
			_socialDrawer.NotifyOnlineSocialChanged();
		}
	}

	private void OnRealtimeFriendRequestAccepted(string byPlayerId, string byName, string byCode)
	{
		ShowLobbyToast($"{byName} đã đồng ý lời mời kết bạn!");
		if (IsInstanceValid(_socialDrawer))
		{
			_socialDrawer.NotifyOnlineSocialChanged();
		}
	}

	private void OnRealtimeMarketListingSold(System.Text.Json.JsonElement payload)
	{
		string buyerName = "Tiểu thương";
		if (payload.ValueKind == System.Text.Json.JsonValueKind.Object)
		{
			if (payload.TryGetProperty("buyerName", out var bEl) && bEl.ValueKind == System.Text.Json.JsonValueKind.String)
			{
				buyerName = bEl.GetString() ?? buyerName;
			}
			if (payload.TryGetProperty("sellerBalance", out var balEl) && balEl.ValueKind == System.Text.Json.JsonValueKind.Object && _data != null)
			{
				int nextCoins = balEl.TryGetProperty("coins", out var cEl) && cEl.TryGetInt32(out int cv) ? cv : _data.Coins;
				int nextRau = balEl.TryGetProperty("rau", out var rEl) && rEl.TryGetInt32(out int rv) ? rv : _data.Rau;
				_data.SetBalances(nextCoins, nextRau, save: true);
			}
		}
		ShowLobbyToast($"{buyerName} vừa mua hàng trên sạp Chợ phiên của bạn!");
	}

	private void OnRealtimeCustomInviteReceived(RealtimeCustomInviteDto invite)
	{
		if (invite == null) return;
		_pendingInviteCode = invite.RoomCode ?? string.Empty;
		EnsureCustomInviteBanner();
		if (_customInviteLabel != null)
		{
			var map = GameCatalog.FindMap(invite.MapId);
			_customInviteLabel.Text = $"{invite.HostName} mời vào Phòng Custom ({invite.RoomCode}) · {invite.TeamMode} · {map?.Name ?? invite.MapId}";
		}
		if (_customInviteBanner != null)
		{
			_customInviteBanner.Visible = true;
			_customInviteBanner.MoveToFront();
		}
	}

	private void OnRealtimeServerError(string message)
	{
		if (_matchmaking != null && _matchmaking.IsSearching && _matchmaking.IsOnlineMode)
		{
			_matchmaking.StopSearchFromServer();
		}
		if (!string.IsNullOrWhiteSpace(message))
		{
			ShowLobbyToast(message);
		}
	}

	private void ShowLobbyToast(string message)
	{
		if (string.IsNullOrWhiteSpace(message)) return;
		if (_lobbyToastPanel == null)
		{
			var host = _modalOverlayHost ?? (Control)this;
			_lobbyToastPanel = new PanelContainer
			{
				Name = "RealtimeToastPanel",
				MouseFilter = MouseFilterEnum.Ignore,
				Visible = false
			};
			_lobbyToastPanel.SetAnchorsPreset(LayoutPreset.CenterTop);
			_lobbyToastPanel.OffsetLeft = -420f;
			_lobbyToastPanel.OffsetRight = 420f;
			_lobbyToastPanel.OffsetTop = 24f;
			_lobbyToastPanel.OffsetBottom = 96f;
			_lobbyToastPanel.AddThemeStyleboxOverride("panel", MobileUiHelper.CreateSoftFrostedStyle(new Color(0.03f, 0.12f, 0.16f, 0.84f), padH: 36f, padV: 14f, radius: 26));

			_lobbyToastLabel = new Label
			{
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				MouseFilter = MouseFilterEnum.Ignore
			};
			if (LobbyOrcishFont != null) _lobbyToastLabel.AddThemeFontOverride("font", LobbyOrcishFont);
			_lobbyToastLabel.AddThemeFontSizeOverride("font_size", 27);
			_lobbyToastLabel.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.86f, 1f));
			_lobbyToastLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.08f, 0.10f, 0.88f));
			_lobbyToastLabel.AddThemeConstantOverride("outline_size", 3);
			_lobbyToastPanel.AddChild(_lobbyToastLabel);
			host.AddChild(_lobbyToastPanel);
		}

		_lobbyToastLabel.Text = message;
		_lobbyToastPanel.Visible = true;
		_lobbyToastPanel.Modulate = Colors.White;
		_lobbyToastPanel.MoveToFront();

		_lobbyToastTween?.Kill();
		_lobbyToastTween = CreateTween();
		_lobbyToastTween.TweenInterval(2.6f);
		_lobbyToastTween.TweenProperty(_lobbyToastPanel, "modulate:a", 0f, 0.32f);
		_lobbyToastTween.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(_lobbyToastPanel)) _lobbyToastPanel.Visible = false;
		}));
	}

	private void EnsureCustomInviteBanner()
	{
		if (_customInviteBanner != null) return;
		var host = _modalOverlayHost ?? (Control)this;

		_customInviteBanner = new PanelContainer
		{
			Name = "CustomInviteBanner",
			Visible = false
		};
		_customInviteBanner.SetAnchorsPreset(LayoutPreset.CenterTop);
		_customInviteBanner.OffsetLeft = -460f;
		_customInviteBanner.OffsetRight = 460f;
		_customInviteBanner.OffsetTop = 98f;
		_customInviteBanner.OffsetBottom = 180f;
		_customInviteBanner.AddThemeStyleboxOverride("panel", MobileUiHelper.CreateSoftFrostedStyle(new Color(0.03f, 0.16f, 0.20f, 0.88f), padH: 26f, padV: 14f, radius: 24));

		var hbox = new HBoxContainer();
		hbox.AddThemeConstantOverride("separation", 12);
		_customInviteBanner.AddChild(hbox);

		_customInviteLabel = new Label
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			VerticalAlignment = VerticalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		if (LobbyOrcishFont != null) _customInviteLabel.AddThemeFontOverride("font", LobbyOrcishFont);
		_customInviteLabel.AddThemeFontSizeOverride("font_size", 22);
		_customInviteLabel.AddThemeColorOverride("font_color", Colors.White);
		hbox.AddChild(_customInviteLabel);

		var joinBtn = MakeRealtimeButton("Tham gia", new Color(0.16f, 0.66f, 0.40f, 1f), new Vector2(140, 48));
		joinBtn.Pressed += () =>
		{
			_customInviteBanner.Visible = false;
			if (!string.IsNullOrWhiteSpace(_pendingInviteCode))
			{
				_realtime?.SendCustomJoin(_pendingInviteCode);
			}
		};
		hbox.AddChild(joinBtn);

		var dismissBtn = MakeRealtimeButton("Bỏ qua", new Color(0.56f, 0.22f, 0.24f, 1f), new Vector2(120, 48));
		dismissBtn.Pressed += () =>
		{
			_customInviteBanner.Visible = false;
			_realtime?.DismissPendingCustomInvite();
		};
		hbox.AddChild(dismissBtn);

		host.AddChild(_customInviteBanner);
	}

	private void OpenCustomRoomModal()
	{
		EnsureCustomRoomModal();
		RefreshCustomRoomModal(_realtime?.ActiveCustomRoom);
		if (_customRoomModal != null)
		{
			_customRoomModal.Visible = true;
			_customRoomModal.MoveToFront();
		}
	}

	private void EnsureCustomRoomModal()
	{
		if (_customRoomModal != null) return;
		var host = _modalOverlayHost ?? (Control)this;

		_customRoomModal = new Control
		{
			Name = "CustomRoomModal",
			Visible = false
		};
		_customRoomModal.SetAnchorsPreset(LayoutPreset.FullRect);

		var backdrop = new ColorRect { Color = new Color(0.03f, 0.04f, 0.09f, 0.72f), MouseFilter = MouseFilterEnum.Stop };
		backdrop.SetAnchorsPreset(LayoutPreset.FullRect);
		backdrop.GuiInput += @event =>
		{
			bool tap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (@event is InputEventScreenTouch st && st.Pressed);
			if (tap)
			{
				backdrop.AcceptEvent();
				if (MobileUiHelper.WasKeyboardDismissedThisFrame) return;
				_customRoomModal.Visible = false;
			}
		};
		_customRoomModal.AddChild(backdrop);

		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(LayoutPreset.FullRect);
		_customRoomModal.AddChild(center);

		var card = new PanelContainer { CustomMinimumSize = new Vector2(880, 560), MouseFilter = MouseFilterEnum.Stop };
		var modalFrameTex = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/panel_modal_avatar_frame.png");
		StyleBox cardStyle = modalFrameTex != null
			? new StyleBoxTexture
			{
				Texture = modalFrameTex,
				TextureMarginLeft = 64,
				TextureMarginTop = 64,
				TextureMarginRight = 64,
				TextureMarginBottom = 64,
				ContentMarginLeft = 42,
				ContentMarginRight = 42,
				ContentMarginTop = 34,
				ContentMarginBottom = 34
			}
			: MobileUiHelper.CreateSoftFrostedStyle(new Color(0.06f, 0.20f, 0.24f, 0.94f), padH: 34f, padV: 28f, radius: 24);
		card.AddThemeStyleboxOverride("panel", cardStyle);
		center.AddChild(card);

		var rootVBox = new VBoxContainer();
		rootVBox.AddThemeConstantOverride("separation", 16);
		card.AddChild(rootVBox);

		var headerRow = new HBoxContainer();
		rootVBox.AddChild(headerRow);

		_customRoomTitleLabel = new Label
		{
			Text = "Phòng Tùy Chỉnh (Custom)",
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		if (LobbyOrcishFont != null) _customRoomTitleLabel.AddThemeFontOverride("font", LobbyOrcishFont);
		_customRoomTitleLabel.AddThemeFontSizeOverride("font_size", 34);
		_customRoomTitleLabel.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.54f, 1f));
		headerRow.AddChild(_customRoomTitleLabel);

		var closeBtn = MakeRealtimeButton("Đóng", new Color(0.56f, 0.22f, 0.24f, 1f), new Vector2(110, 46));
		closeBtn.Pressed += () => _customRoomModal.Visible = false;
		headerRow.AddChild(closeBtn);

		// Khung Tạo phòng / Nhập mã phòng (khi chưa ở trong phòng)
		var joinVBox = new VBoxContainer();
		joinVBox.AddThemeConstantOverride("separation", 18);
		_customJoinBox = joinVBox;
		rootVBox.AddChild(joinVBox);

		var createBtn = MakeRealtimeButton("Tạo Phòng Custom Mới", new Color(0.16f, 0.62f, 0.40f, 1f), new Vector2(0, 62));
		createBtn.Pressed += () =>
		{
			var teamMode = _data != null ? _data.SelectedTeamMode : TeamMode.Solo1v1;
			string mapId = _data != null ? _data.SelectedMapId : "map_cho_dau_moi";
			Dictionary<string, object> customCfg = null;
			_data?.BuildServerMatchStartPayload(out _, out _, out customCfg);
			_realtime?.SendCustomCreate(teamMode, mapId, customCfg);
		};
		joinVBox.AddChild(createBtn);

		var joinRow = new HBoxContainer();
		joinRow.AddThemeConstantOverride("separation", 12);
		joinVBox.AddChild(joinRow);

		_customJoinCodeInput = new LineEdit
		{
			PlaceholderText = "Nhập mã phòng 6 ký tự (VD: A7K9P2)",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, 62),
			MaxLength = 8,
			ClearButtonEnabled = true
		};
		if (LobbyOrcishFont != null) _customJoinCodeInput.AddThemeFontOverride("font", LobbyOrcishFont);
		_customJoinCodeInput.AddThemeFontSizeOverride("font_size", 28);
		joinRow.AddChild(_customJoinCodeInput);
		MarketMobile.Utils.MobileUiHelper.AttachKeyboardAvoidance(card, _customJoinCodeInput);

		var joinByCodeBtn = MakeRealtimeButton("Vào Phòng", new Color(0.22f, 0.50f, 0.84f, 1f), new Vector2(188, 62));
		joinByCodeBtn.Pressed += () =>
		{
			string code = _customJoinCodeInput?.Text?.Trim();
			if (string.IsNullOrEmpty(code))
			{
				ShowLobbyToast("Hãy nhập mã phòng trước!");
				return;
			}
			_realtime?.SendCustomJoin(code);
		};
		joinRow.AddChild(joinByCodeBtn);

		// Khung Phòng chờ trực tiếp (khi đã vào phòng)
		var lobbyVBox = new VBoxContainer { Visible = false, SizeFlagsVertical = SizeFlags.ExpandFill };
		lobbyVBox.AddThemeConstantOverride("separation", 14);
		_customRoomLobbyBox = lobbyVBox;
		rootVBox.AddChild(lobbyVBox);

		var roomCodeRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		roomCodeRow.AddThemeConstantOverride("separation", 14);
		lobbyVBox.AddChild(roomCodeRow);

		_customRoomCodeLabel = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (LobbyOrcishFont != null) _customRoomCodeLabel.AddThemeFontOverride("font", LobbyOrcishFont);
		_customRoomCodeLabel.AddThemeFontSizeOverride("font_size", 30);
		_customRoomCodeLabel.AddThemeColorOverride("font_color", new Color(0.48f, 0.98f, 0.76f, 1f));
		roomCodeRow.AddChild(_customRoomCodeLabel);

		var copyRoomCodeBtn = MakeRealtimeButton("Sao chép mã", new Color(0.18f, 0.54f, 0.62f, 1f), new Vector2(178, 50));
		copyRoomCodeBtn.Pressed += () =>
		{
			string code = _realtime?.ActiveCustomRoom?.RoomCode;
			if (!string.IsNullOrWhiteSpace(code))
			{
				DisplayServer.ClipboardSet(code);
				MobileUiHelper.HapticMedium();
				ShowLobbyToast($"Đã sao chép mã phòng: {code}");
			}
		};
		roomCodeRow.AddChild(copyRoomCodeBtn);

		var teamsRow = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
		teamsRow.AddThemeConstantOverride("separation", 18);
		lobbyVBox.AddChild(teamsRow);

		_customTeam1VBox = CreateTeamColumn(teamsRow, "Đội Xanh (Team 1)", new Color(0.26f, 0.62f, 0.98f, 0.9f));
		_customTeam2VBox = CreateTeamColumn(teamsRow, "Đội Đỏ (Team 2)", new Color(0.94f, 0.36f, 0.36f, 0.9f));

		_customRoomHintLabel = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center
		};
		if (LobbyOrcishFont != null) _customRoomHintLabel.AddThemeFontOverride("font", LobbyOrcishFont);
		_customRoomHintLabel.AddThemeFontSizeOverride("font_size", 22);
		_customRoomHintLabel.AddThemeColorOverride("font_color", new Color(0.88f, 0.86f, 0.96f, 0.9f));
		lobbyVBox.AddChild(_customRoomHintLabel);

		var actionsRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		actionsRow.AddThemeConstantOverride("separation", 16);
		lobbyVBox.AddChild(actionsRow);

		var switchBtn = MakeRealtimeButton("Đổi đội", new Color(0.26f, 0.50f, 0.84f, 1f), new Vector2(165, 56));
		switchBtn.Pressed += () => _realtime?.SendCustomSwitchTeam();
		actionsRow.AddChild(switchBtn);

		var teamChatBtn = MakeRealtimeButton("Chat phòng", new Color(0.14f, 0.54f, 0.48f, 1f), new Vector2(175, 56));
		teamChatBtn.Pressed += () =>
		{
			EnsureSocialDrawer();
			_socialDrawer?.OpenDrawer("team");
		};
		actionsRow.AddChild(teamChatBtn);

		var leaveBtn = MakeRealtimeButton("Rời phòng", new Color(0.68f, 0.22f, 0.24f, 1f), new Vector2(165, 56));
		leaveBtn.Pressed += () => _realtime?.SendCustomLeave();
		actionsRow.AddChild(leaveBtn);

		_customStartBtn = MakeRealtimeButton("Bắt đầu trận", new Color(0.16f, 0.68f, 0.38f, 1f), new Vector2(205, 56));
		_customStartBtn.Pressed += () => _realtime?.SendCustomStart();
		actionsRow.AddChild(_customStartBtn);

		host.AddChild(_customRoomModal);
	}

	private void RefreshCustomRoomModal(RealtimeCustomRoomDto room)
	{
		if (_customJoinBox == null || _customRoomLobbyBox == null) return;

		bool inRoom = room != null && !string.IsNullOrEmpty(room.RoomCode);
		_customJoinBox.Visible = !inRoom;
		_customRoomLobbyBox.Visible = inRoom;
		if (!inRoom) return;

		var map = GameCatalog.FindMap(room.MapId);
		if (_customRoomCodeLabel != null)
		{
			_customRoomCodeLabel.Text = $"Mã phòng: {room.RoomCode}  ·  {room.TeamMode}  ·  {map?.Name ?? room.MapId}";
		}

		ClearContainer(_customTeam1VBox);
		ClearContainer(_customTeam2VBox);

		int team1Count = 0;
		int team2Count = 0;
		string selfId = _realtime?.SelfPlayerId ?? string.Empty;
		bool isHost = !string.IsNullOrEmpty(selfId) && room.HostId == selfId;

		if (room.Members != null)
		{
			foreach (var m in room.Members)
			{
				bool isTeam1 = m.Team == 1;
				if (isTeam1) team1Count++;
				else team2Count++;

				var targetBox = isTeam1 ? _customTeam1VBox : _customTeam2VBox;
				string hostTag = m.IsHost ? " [Chủ phòng]" : "";
				string meTag = !string.IsNullOrEmpty(selfId) && m.Id == selfId ? " (Bạn)" : "";

				var memberRow = new HBoxContainer();
				memberRow.AddThemeConstantOverride("separation", 10);

				var avRect = new TextureRect
				{
					Texture = PlayerAvatarCatalog.GetTexture(m.AvatarStyleIndex),
					CustomMinimumSize = new Vector2(36, 36),
					SizeFlagsVertical = SizeFlags.ShrinkCenter,
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered
				};
				memberRow.AddChild(avRect);

				var rowLbl = new Label
				{
					Text = $"{m.DisplayName}{meTag}{hostTag} (Lv.{m.Level})",
					SizeFlagsHorizontal = SizeFlags.ExpandFill,
					VerticalAlignment = VerticalAlignment.Center,
					ClipText = true
				};
				if (LobbyOrcishFont != null) rowLbl.AddThemeFontOverride("font", LobbyOrcishFont);
				rowLbl.AddThemeFontSizeOverride("font_size", 26);
				rowLbl.AddThemeColorOverride("font_color", Colors.White);
				memberRow.AddChild(rowLbl);

				if (isHost && !m.IsHost && !string.IsNullOrEmpty(m.Id) && m.Id != selfId)
				{
					string targetId = m.Id;
					var kickBtn = MakeRealtimeButton("Mời ra", new Color(0.66f, 0.20f, 0.22f, 1f), new Vector2(108, 44));
					kickBtn.AddThemeFontSizeOverride("font_size", 22);
					kickBtn.Pressed += () => _realtime?.SendCustomKick(targetId);
					memberRow.AddChild(kickBtn);
				}

				targetBox?.AddChild(memberRow);
			}
		}

		bool canStart = isHost && team1Count >= 1 && team2Count >= 1;
		if (_customStartBtn != null)
		{
			_customStartBtn.Visible = isHost;
			_customStartBtn.Disabled = !canStart;
		}
		if (_customRoomHintLabel != null)
		{
			_customRoomHintLabel.Text = canStart
				? "Đã đủ 2 đội — Chủ phòng có thể bấm Bắt đầu trận!"
				: (isHost
					? "Gửi mã phòng cho bạn bè hoặc bấm Đổi đội để mỗi bên có ít nhất 1 người."
					: "Đang chờ Chủ phòng bắt đầu trận...");
		}
	}

	private static VBoxContainer CreateTeamColumn(HBoxContainer parent, string title, Color borderColor)
	{
		var panel = new PanelContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.08f, 0.09f, 0.16f, 0.85f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			BorderColor = borderColor,
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomRight = 14,
			CornerRadiusBottomLeft = 14,
			ContentMarginLeft = 16,
			ContentMarginRight = 16,
			ContentMarginTop = 12,
			ContentMarginBottom = 12
		});

		var outer = new VBoxContainer();
		outer.AddThemeConstantOverride("separation", 10);
		panel.AddChild(outer);

		var header = new Label { Text = title };
		if (LobbyOrcishFont != null) header.AddThemeFontOverride("font", LobbyOrcishFont);
		header.AddThemeFontSizeOverride("font_size", 26);
		header.AddThemeColorOverride("font_color", borderColor);
		outer.AddChild(header);

		var membersVBox = new VBoxContainer();
		membersVBox.AddThemeConstantOverride("separation", 8);
		outer.AddChild(membersVBox);

		parent.AddChild(panel);
		return membersVBox;
	}

	private static Button MakeRealtimeButton(string text, Color bgColor, Vector2 minSize)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = minSize,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (LobbyOrcishFont != null) btn.AddThemeFontOverride("font", LobbyOrcishFont);
		btn.AddThemeFontSizeOverride("font_size", 30);
		btn.AddThemeColorOverride("font_color", Colors.White);
		btn.AddThemeColorOverride("font_outline_color", new Color(0.12f, 0.06f, 0.02f, 0.90f));
		btn.AddThemeConstantOverride("outline_size", 4);

		// Dùng bộ asset nút đồng bộ (btn_open_gift / btn_badge_red / btn_badge_amber) cân trục dọc chuẩn cho Nunito
		bool isGreen = bgColor.G > bgColor.R + 0.15f && bgColor.G >= bgColor.B;
		bool isRed = bgColor.R > bgColor.G + 0.15f && bgColor.R > bgColor.B + 0.15f;
		string assetPath = isGreen
			? "res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png"
			: isRed
				? "res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png"
				: "res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_amber.png";
		var tex = GD.Load<Texture2D>(assetPath);
		StyleBox style = tex != null
			? new StyleBoxTexture
			{
				Texture = tex,
				TextureMarginLeft = 42f,
				TextureMarginTop = 16f,
				TextureMarginRight = 42f,
				TextureMarginBottom = 16f,
				ContentMarginLeft = 22,
				ContentMarginRight = 22,
				ContentMarginTop = 12,
				ContentMarginBottom = 11
			}
			: MobileUiHelper.CreateSoftFrostedStyle(bgColor, padH: 18f, padV: 8f, radius: 18);
		btn.AddThemeStyleboxOverride("normal", style);
		btn.AddThemeStyleboxOverride("hover", style);
		btn.AddThemeStyleboxOverride("pressed", style);
		btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		return btn;
	}

	private static void ClearContainer(Node container)
	{
		if (container == null) return;
		foreach (Node child in container.GetChildren())
		{
			child.QueueFree();
		}
	}
}
