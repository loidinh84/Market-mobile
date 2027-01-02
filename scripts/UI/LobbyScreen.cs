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
	private TutorialSpotlightOverlay _onboardingOverlay;
	private string _activeOnboardingStepKey = string.Empty;
	private double _onboardingPollAccum = 0.0;
	private bool _showingDailyRewardBridgeCard = false;
	private bool _showingOnboardingCompleteCard = false;
	private bool _onboardingReadyToRun = false;
	private Button _profileBtn;
	private Panel _nameBannerAvatarFrame;
	private TextureRect _nameBannerAvatar;
	private Control _nameBannerPenIcon;
	private TextureButton _lobbyMailBtn;
	private TextureButton _lobbySettingBtn;
	private Control _dailyChestBox;
	private TextureRect _dailyChestIcon;
	private Control _dailyChestRedDot;
	private Button _dailyChestBtn;
	private Tween _dailyChestWiggleTween;
	private Control _heroStageAnchor;
	private Control _heroNameTag;
	private Label _heroNameLabel;
	private PanelContainer _heroQuickPicker;
	private HBoxContainer _heroQuickPickerRow;
	private Tween _heroSwitchTween;
	private Tween _heroPickerTween;
	private bool _lobbyHeroSwipeTracking;
	private bool _lobbyHeroSwipeTouch;
	private int _lobbyHeroSwipeTouchIndex = -1;
	private Vector2 _lobbyHeroSwipeStart;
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
	private Control _lobbySplashLayer;
	private Control _diagonalPlayWrap;
	private TextureButton _diagonalPlayBtn;
	private Label _playModeSubLabel;
	private Control _eventSpotlightBox;
	private TextureRect _eventSpotlightImg;
	private Label _eventSpotlightTitleLbl;
	private readonly List<Panel> _eventSpotlightDots = new();
	private readonly List<(Texture2D Banner, string Title, System.Action OnOpen)> _eventSpotlightSlides = new();
	private int _eventSpotlightIndex = 0;
	private double _eventSpotlightTimer = 0.0;
	private readonly List<Tween> _lobbyPlayFxTweens = new();
	private LobbyMatchmakingController _matchmaking;
	private PlayerDataManager _data;
	private RealtimeMatchClient _realtime;

	private CustomRoomModal _customRoomModal;
	private Control _partyPopupCard;
	private Label _partyPopupLabel;
	private int _lastPartyBannerSec = -1;
	private string _pendingInviteCode = string.Empty;

	private static Font LobbyOrcishFont => MobileUiHelper.DisplayFont;

	private static readonly Texture2D TexPartyDockBanner = MobileUiHelper.LoadTextureFresh("res://assets/sprites/ui/frames/banner_party_dock.png");
	private static readonly Texture2D TexLobbyPlayAngled = MobileUiHelper.LoadTextureFresh("res://assets/sprites/ui/buttons/btn_lobby_play_angled.png");
	private static readonly Texture2D TexEventBannerSpring = GD.Load<Texture2D>("res://assets/sprites/ui/event/banners/banner_event_spring_2026.png");
	private static readonly Texture2D TexLobbyHeroSplash = MobileUiHelper.LoadTextureFresh("res://assets/sprites/ui/backgrounds/bg_lobby_hero_co_ut.jpg");
	private static readonly Texture2D TexLobbyClouds = MobileUiHelper.LoadTextureFresh("res://assets/sprites/ui/backgrounds/lobby_clouds_vn.png");
	private static readonly Texture2D TexLobbyHeroBlink = MobileUiHelper.LoadTextureFresh("res://assets/sprites/ui/backgrounds/co_ut_eyes_closed.png");
	private static readonly Shader ShaderShineSweep = GD.Load<Shader>("res://assets/shaders/ui_shine_sweep.gdshader");
	private static readonly Shader ShaderLobbySplashAlive = GD.Load<Shader>("res://assets/shaders/lobby_splash_alive.gdshader");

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
	private float _lastSafeLeftInset = 0f;
	private float _lastSafeRightInset = 0f;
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
		_nameBannerAvatarFrame = GetNodeOrNull<Panel>("NameBanner/HeaderContent/AvatarFrame");
		_nameBannerAvatar = GetNodeOrNull<TextureRect>("NameBanner/HeaderContent/AvatarFrame/AvatarTexture");
		_nameBannerPenIcon = GetNodeOrNull<Control>("NameBanner/HeaderContent/AvatarFrame/PenIcon");
		_profileBtn = GetNodeOrNull<Button>("NameBanner/ProfileBtn");
		if (_profileBtn != null)
		{
			_profileBtn.Pressed += OpenProfileModal;
		}

		SetupMatchmaking();

		// Setup Lobby content refs, compact ChatPreviewBar & SettingsPanel
		BuildLobbyHeroSplashLayer();
		_characterDisplay = GetNodeOrNull<Node2D>("CharacterDisplay");
		if (_characterDisplay != null)
		{
			_characterDisplayBaseScale = _characterDisplay.Scale;
			_characterDisplay.Visible = false;
		}
		_heroStageAnchor = GetNodeOrNull<Control>("HeroStageAnchor");
		if (_heroStageAnchor != null) _heroStageAnchor.Visible = false;
		_heroNameTag = GetNodeOrNull<Control>("HeroStageAnchor/HeroNameTag");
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
		BuildEventSpotlightWidget();
		BuildDiagonalPlayModeButton();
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
			_data.SelectedCharacterChanged += OnSharedSelectedCharacterChanged;
			_data.InventoryChanged += OnSharedInventoryChanged;
			_data.RedDotSettingChanged += OnRedDotSettingChanged;
			SyncModeCardVisual();
			SyncProfileAvatarVisual(_data.AvatarStyleIndex);
			SyncDailyChestBadge();
			SyncMailBadge();
			RefreshLobbyHeroControls();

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

			if (_lobbySplashLayer != null) _lobbySplashLayer.Visible = false;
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
		else
		{
			StartLobbyOnboardingDeferred();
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

		if (_data != null && _data.TryConsumeDuoRematch(out var mateId, out var mateName, out var mapId, out var playType))
		{
			string resolvedMapId = GameCatalog.ResolveMapForMode(
				string.IsNullOrWhiteSpace(mapId) ? _data.SelectedMapId : mapId,
				TeamMode.Duo2v2,
				playType).Id;

			if (!string.IsNullOrWhiteSpace(mateId) && _data.IsOnlineSession && _realtime != null)
			{
				_ = CoordinateDuoRematchAsync(mateId, mateName, resolvedMapId, playType);
			}
			else
			{
				// Đấu máy 2v2 hoặc chưa có đồng đội online -> mở thẳng Phòng Chờ 2v2
				Callable.From(() =>
				{
					if (IsInstanceValid(this) && IsInsideTree())
					{
						EnterSelectedModePage(playType, TeamMode.Duo2v2, resolvedMapId);
					}
				}).CallDeferred();
			}
		}
	}

	private async System.Threading.Tasks.Task CoordinateDuoRematchAsync(string mateId, string mateName, string mapId, PlayMatchType playType)
	{
		if (_realtime == null || !IsInstanceValid(this)) return;

		// Chờ ngắn tối đa 1.6s nếu WebSocket đang nối lại ngay sau khi rời trận
		if (!_realtime.IsSocketConnected)
		{
			_realtime.ConnectIfLoggedIn();
			for (int attempt = 0; attempt < 8 && !_realtime.IsSocketConnected; attempt++)
			{
				await ToSignal(GetTree().CreateTimer(0.20), SceneTreeTimer.SignalName.Timeout);
				if (!IsInstanceValid(this) || !IsInsideTree() || _realtime == null) return;
			}
		}

		if (!_realtime.IsSocketConnected)
		{
			EnterSelectedModePage(playType, TeamMode.Duo2v2, mapId);
			ShowLobbyToast("Đang mở phòng chờ — máy chủ kết nối chậm, bạn có thể mời lại đồng đội!");
			return;
		}

		static bool MatchesTeammate2v2Invite(RealtimeCustomInviteDto inv, string expectedHostName) =>
			inv != null
			&& !string.IsNullOrWhiteSpace(inv.RoomCode)
			&& string.Equals(inv.TeamMode, "2v2", System.StringComparison.OrdinalIgnoreCase)
			&& (string.IsNullOrWhiteSpace(expectedHostName)
				|| string.Equals(inv.HostName?.Trim(), expectedHostName.Trim(), System.StringComparison.OrdinalIgnoreCase));

		// Nếu đã có sẵn lời mời 2v2 từ chính đồng đội vừa đấu chung -> tự động vào chung phòng, tránh tạo 2 phòng song song
		var existingInvite = _realtime.PendingCustomInvite;
		if (MatchesTeammate2v2Invite(existingInvite, mateName))
		{
			string code = existingInvite.RoomCode;
			_realtime.DismissPendingCustomInvite();
			_realtime.SendCustomJoin(code);
			ShowLobbyToast($"Đang vào tổ đội 2v2 của {mateName}...");
			return;
		}

		// Nếu cả 2 cùng bấm "Chơi tiếp tổ đội" gần như đồng thời, người có ID lớn hơn chờ 0.65s xem lời mời của đồng đội có đến không
		bool shouldDeferCreate = !string.IsNullOrWhiteSpace(_realtime.SelfPlayerId)
			&& string.Compare(_realtime.SelfPlayerId, mateId, System.StringComparison.OrdinalIgnoreCase) > 0;
		if (shouldDeferCreate)
		{
			ShowLobbyToast($"Đang kết nối tổ đội 2v2 với {mateName}...");
			await ToSignal(GetTree().CreateTimer(0.65), SceneTreeTimer.SignalName.Timeout);
			if (!IsInstanceValid(this) || !IsInsideTree() || _realtime == null) return;
			if (_realtime.ActiveCustomRoom != null) return;

			var arrivedInvite = _realtime.PendingCustomInvite;
			if (MatchesTeammate2v2Invite(arrivedInvite, mateName))
			{
				string code = arrivedInvite.RoomCode;
				_realtime.DismissPendingCustomInvite();
				_realtime.SendCustomJoin(code);
				ShowLobbyToast($"Đang vào tổ đội 2v2 của {mateName}...");
				return;
			}
		}

		_realtime.QueueAutoInviteOnNextRoom(mateId);
		_realtime.SendCustomCreate(
			TeamMode.Duo2v2,
			GameCatalog.ResolveMapForMode(string.IsNullOrWhiteSpace(mapId) ? _data.SelectedMapId : mapId, TeamMode.Duo2v2, playType).Id,
			null,
			playType);
		ShowLobbyToast($"Đang tạo tổ đội 2v2 & mời {mateName}...");
	}

	public override void _Notification(int what)
	{
		if (what != (int)NotificationWMGoBackRequest || !IsInsideTree()) return;
		if (!MobileUiHelper.TryConsumeBackRequest()) return;

		if (MobileUiHelper.TryDismissTopGlobalOverlay(this))
		{
			return;
		}

		if (IsInstanceValid(_firstTimeNameModal) && _firstTimeNameModal.Visible)
		{
			return;
		}
		if (IsInstanceValid(_onboardingOverlay) && _onboardingOverlay.IsShowing)
		{
			return;
		}
		if (IsInstanceValid(_matchFoundOverlay) && _matchFoundOverlay.Visible)
		{
			return;
		}
		if (IsInstanceValid(_customRoomModal) && _customRoomModal.Visible)
		{
			_customRoomModal.HandleBackRequest();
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
		if (IsInstanceValid(_heroQuickPicker) && _heroQuickPicker.Visible)
		{
			HideLobbyHeroQuickPicker();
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
		_searchTipTween?.Kill();
		_tabContentTween?.Kill();
		_dailyChestWiggleTween?.Kill();
		_heroSwitchTween?.Kill();
		_heroPickerTween?.Kill();
		foreach (var tw in _lobbyPlayFxTweens)
		{
			if (tw != null && tw.IsValid()) tw.Kill();
		}
		_lobbyPlayFxTweens.Clear();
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
			_data.SelectedCharacterChanged -= OnSharedSelectedCharacterChanged;
			_data.InventoryChanged -= OnSharedInventoryChanged;
			_data.RedDotSettingChanged -= OnRedDotSettingChanged;
		}
		if (GetViewport() != null)
		{
			GetViewport().SizeChanged -= UpdateLobbyLayout;
		}
		Resized -= UpdateLobbyLayout;
	}

	public override void _Process(double delta)
	{
		if (_currentTabIndex == 0 && IsInstanceValid(_eventSpotlightBox) && _eventSpotlightBox.Visible && _eventSpotlightSlides.Count > 1)
		{
			_eventSpotlightTimer += delta;
			if (_eventSpotlightTimer >= 4.5)
			{
				_eventSpotlightTimer = 0.0;
				ShowEventSpotlightSlide((_eventSpotlightIndex + 1) % _eventSpotlightSlides.Count, animate: true);
			}
		}

		if (IsInstanceValid(_partyPopupCard) && _partyPopupCard.Visible && IsInstanceValid(_customRoomModal))
		{
			if (_realtime?.ActiveCustomRoom?.IsSearching == true)
			{
				int sec = (int)(Time.GetTicksMsec() / 1000);
				if (sec != _lastPartyBannerSec)
				{
					_lastPartyBannerSec = sec;
					if (IsInstanceValid(_partyPopupLabel))
					{
						_partyPopupLabel.Text = _customRoomModal.GetFloatingSummaryTitle();
					}
				}
			}
			else
			{
				_lastPartyBannerSec = -1;
			}
		}

		if (_onboardingReadyToRun && _data != null && (_data.NeedsAnyOnboarding || _showingDailyRewardBridgeCard || _showingOnboardingCompleteCard))
		{
			_onboardingPollAccum += delta;
			if (_onboardingPollAccum >= 0.12)
			{
				_onboardingPollAccum = 0.0;
				SyncLobbyOnboardingUi();
			}
		}
	}

	public bool IsAnySearchActive()
	{
		return (_matchmaking != null && _matchmaking.IsSearching)
			|| (_realtime?.ActiveCustomRoom?.IsSearching ?? false);
	}

	public bool IsInActivePartyOrRoom()
	{
		bool hasOnlineRoom = _realtime?.ActiveCustomRoom != null && !string.IsNullOrEmpty(_realtime.ActiveCustomRoom.RoomCode);
		bool hasLocalRoom = IsInstanceValid(_customRoomModal) && _customRoomModal.HasActiveSession;
		return hasOnlineRoom || hasLocalRoom;
	}

	private void PulsePartyPopupCard()
	{
		if (!IsInstanceValid(_partyPopupCard) || !_partyPopupCard.Visible) return;
		_partyPopupCard.PivotOffset = _partyPopupCard.Size * 0.5f;
		var tw = _partyPopupCard.CreateTween();
		tw.TweenProperty(_partyPopupCard, "scale", new Vector2(1.06f, 1.06f), 0.11f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(_partyPopupCard, "scale", Vector2.One, 0.16f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
	}

	private void BuildLobbyHeroSplashLayer()
	{
		if (_lobbySplashLayer != null || TexLobbyHeroSplash == null) return;

		// Nền full-screen nhân vật sắp ra mắt kiểu Liên Quân với chuyển động nhẹ lặp lại (chỉ hiển thị ở tab Sảnh; Phòng Chờ & các tab khác giữ nền cũ)
		_lobbySplashLayer = new Control
		{
			Name = "LobbyHeroSplashLayer",
			ClipContents = true,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_lobbySplashLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(_lobbySplashLayer);
		// Nằm ngay trên Background (trước EmbeddedHost & toàn bộ UI Sảnh)
		var gameBg = GetNodeOrNull<Node>("Background") ?? GetNodeOrNull<Node>("GameBackground");
		MoveChild(_lobbySplashLayer, gameBg != null ? gameBg.GetIndex() + 1 : 1);

		var splashTexRect = new TextureRect
		{
			Name = "SplashArt",
			Texture = TexLobbyHeroSplash,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		splashTexRect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		if (ShaderLobbySplashAlive != null)
		{
			var aliveMat = new ShaderMaterial { Shader = ShaderLobbySplashAlive };
			if (TexLobbyClouds != null) aliveMat.SetShaderParameter("cloud_tex", TexLobbyClouds);
			if (TexLobbyHeroBlink != null) aliveMat.SetShaderParameter("blink_tex", TexLobbyHeroBlink);
			aliveMat.SetShaderParameter("cloud_speed", 0.010f);
			aliveMat.SetShaderParameter("cloud_band_height", 256f / 1080f);
			aliveMat.SetShaderParameter("eye_uv_rect", new Vector4(920f / 1920f, 304f / 1080f, 128f / 1920f, 48f / 1080f));
			aliveMat.SetShaderParameter("glow_strength", 0.11f);
			aliveMat.SetShaderParameter("water_shimmer", 0.045f);
			splashTexRect.Material = aliveMat;
		}
		_lobbySplashLayer.AddChild(splashTexRect);

		// Viền tối rất nhẹ mép dưới để thanh Chat luôn rõ nét mà giữ nền sáng thoáng
		var bottomScrim = new TextureRect
		{
			Texture = new GradientTexture2D
			{
				Gradient = new Gradient
				{
					Offsets = new[] { 0.0f, 1.0f },
					Colors = new[] { new Color(0.01f, 0.06f, 0.09f, 0.0f), new Color(0.01f, 0.06f, 0.09f, 0.24f) }
				},
				Fill = GradientTexture2D.FillEnum.Linear,
				FillFrom = new Vector2(0.5f, 0.0f),
				FillTo = new Vector2(0.5f, 1.0f),
				Width = 32,
				Height = 64
			},
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Ignore
		};
		bottomScrim.SetAnchorsPreset(LayoutPreset.BottomWide);
		bottomScrim.OffsetTop = -170f;
		bottomScrim.OffsetBottom = 0f;
		_lobbySplashLayer.AddChild(bottomScrim);

		// Hiệu ứng CỤC BỘ nhẹ nhàng (chỉ phần chi tiết nhỏ động, 100% ảnh nền giữ tĩnh để không chóng mặt):
		// 1. 3 làn hơi trà sen bốc nhẹ ngay trên miệng ấm trà (0.602, 0.352)
		var steamTex = new GradientTexture2D
		{
			Gradient = new Gradient
			{
				Offsets = new[] { 0.0f, 0.55f, 1.0f },
				Colors = new[] { new Color(1.0f, 0.98f, 0.90f, 0.42f), new Color(0.96f, 0.95f, 0.86f, 0.16f), new Color(1f, 1f, 1f, 0f) }
			},
			Fill = GradientTexture2D.FillEnum.Radial,
			FillFrom = new Vector2(0.5f, 0.5f),
			FillTo = new Vector2(0.98f, 0.5f),
			Width = 40,
			Height = 40
		};
		for (int i = 0; i < 3; i++)
		{
			float sz = 24f + i * 6f;
			var puff = new TextureRect
			{
				Texture = steamTex,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.Scale,
				MouseFilter = MouseFilterEnum.Ignore
			};
			puff.AnchorLeft = 0.602f;
			puff.AnchorRight = 0.602f;
			puff.AnchorTop = 0.348f;
			puff.AnchorBottom = 0.348f;
			puff.OffsetLeft = -sz * 0.5f;
			puff.OffsetRight = sz * 0.5f;
			puff.OffsetTop = -sz * 0.5f;
			puff.OffsetBottom = sz * 0.5f;
			puff.Modulate = new Color(1f, 1f, 1f, 0f);
			_lobbySplashLayer.AddChild(puff);

			float dur = 3.8f + i * 0.55f;
			float delay = i * 1.25f;
			float driftX = (i % 2 == 0) ? 10f : -8f;
			var stw = puff.CreateTween().SetLoops();
			stw.TweenInterval(delay);
			stw.TweenCallback(Callable.From(() =>
			{
				if (!IsInstanceValid(puff)) return;
				puff.OffsetLeft = -sz * 0.5f;
				puff.OffsetRight = sz * 0.5f;
				puff.OffsetTop = -sz * 0.5f;
				puff.OffsetBottom = sz * 0.5f;
				puff.Modulate = new Color(1f, 1f, 1f, 0f);
			}));
			stw.TweenProperty(puff, "offset_top", -sz * 0.5f - 54f, dur).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
			stw.Parallel().TweenProperty(puff, "offset_bottom", sz * 0.5f - 54f, dur).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
			stw.Parallel().TweenProperty(puff, "offset_left", -sz * 0.5f + driftX, dur).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			stw.Parallel().TweenProperty(puff, "offset_right", sz * 0.5f + driftX, dur).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			stw.Parallel().TweenProperty(puff, "modulate:a", 0.72f, dur * 0.34f);
			stw.Chain().TweenProperty(puff, "modulate:a", 0f, dur * 0.44f);
			_lobbyPlayFxTweens.Add(stw);
		}

		// 2. 3 đốm đom đóm nhỏ bay chậm quanh lồng đèn & mặt sông hai bên (tránh vùng nhân vật)
		float[] rx = { 0.25f, 0.34f, 0.71f };
		float[] ry = { 0.62f, 0.68f, 0.60f };
		float[] durs = { 5.8f, 6.6f, 6.2f };
		for (int i = 0; i < rx.Length; i++)
		{
			float sz = (i % 2 == 0) ? 6f : 5f;
			var mote = new Panel { MouseFilter = MouseFilterEnum.Ignore };
			mote.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(1.0f, 0.93f, 0.56f, 0.76f),
				CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomRight = 4, CornerRadiusBottomLeft = 4
			});
			mote.AnchorLeft = rx[i];
			mote.AnchorRight = rx[i];
			mote.AnchorTop = ry[i];
			mote.AnchorBottom = ry[i];
			mote.OffsetLeft = -sz * 0.5f;
			mote.OffsetRight = sz * 0.5f;
			mote.OffsetTop = -sz * 0.5f;
			mote.OffsetBottom = sz * 0.5f;
			mote.Modulate = new Color(1f, 1f, 1f, 0f);
			_lobbySplashLayer.AddChild(mote);

			float dur = durs[i];
			float delay = i * 1.6f;
			float dx = (i % 2 == 0 ? 16f : -14f);
			float dy = -42f;
			var tw = mote.CreateTween().SetLoops();
			tw.TweenInterval(delay);
			tw.TweenCallback(Callable.From(() =>
			{
				if (!IsInstanceValid(mote)) return;
				mote.OffsetLeft = -sz * 0.5f;
				mote.OffsetRight = sz * 0.5f;
				mote.OffsetTop = -sz * 0.5f;
				mote.OffsetBottom = sz * 0.5f;
				mote.Modulate = new Color(1f, 1f, 1f, 0f);
			}));
			tw.TweenProperty(mote, "offset_left", -sz * 0.5f + dx, dur).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			tw.Parallel().TweenProperty(mote, "offset_right", sz * 0.5f + dx, dur).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			tw.Parallel().TweenProperty(mote, "offset_top", -sz * 0.5f + dy, dur).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
			tw.Parallel().TweenProperty(mote, "offset_bottom", sz * 0.5f + dy, dur).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
			tw.Parallel().TweenProperty(mote, "modulate:a", 0.68f, dur * 0.40f);
			tw.Chain().TweenProperty(mote, "modulate:a", 0f, dur * 0.38f);
			_lobbyPlayFxTweens.Add(tw);
		}
	}

	private void BuildEventSpotlightWidget()
	{
		if (_rightColumn == null || _eventSpotlightBox != null) return;

		// Danh sách sự kiện thực tế đang hoạt động: bấm ảnh nào mở thẳng vào đúng sự kiện đó
		_eventSpotlightSlides.Clear();
		_eventSpotlightSlides.Add((
			TexEventBannerSpring,
			"Chợ Xuân 2026",
			() =>
			{
				if (_leftSidebar != null) _leftSidebar.SelectTab(2);
				else OnTabSelected(2);
				_eventsScreen?.OpenSpringGachaEventDirect();
			}
		));

		var frame = new Control
		{
			Name = "EventSpotlightBox",
			MouseFilter = MouseFilterEnum.Stop
		};
		frame.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight);
		frame.OffsetLeft = -364f;
		frame.OffsetTop = -792f;
		frame.OffsetRight = -26f;
		frame.OffsetBottom = -596f;
		_rightColumn.AddChild(frame);
		_eventSpotlightBox = frame;

		var clipMask = new Panel
		{
			ClipChildren = ClipChildrenMode.AndDraw,
			MouseFilter = MouseFilterEnum.Ignore
		};
		clipMask.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		clipMask.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.04f, 0.15f, 0.20f, 1f),
			CornerRadiusTopLeft = 16, CornerRadiusTopRight = 16, CornerRadiusBottomRight = 16, CornerRadiusBottomLeft = 16
		});
		frame.AddChild(clipMask);

		// Cắt nhẹ viền vàng có sẵn trong ảnh banner sự kiện để chỉ còn DUY NHẤT 1 đường viền sắc nét bên ngoài
		_eventSpotlightImg = new TextureRect
		{
			Texture = TexEventBannerSpring,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_eventSpotlightImg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_eventSpotlightImg.OffsetLeft = -8f;
		_eventSpotlightImg.OffsetTop = -12f;
		_eventSpotlightImg.OffsetRight = 8f;
		_eventSpotlightImg.OffsetBottom = 12f;
		clipMask.AddChild(_eventSpotlightImg);

		// Dải mờ tối gọn phía dưới để tên sự kiện dễ đọc, không có shadow hay nhãn "Nổi bật"
		var scrimGrad = new Gradient
		{
			Offsets = new[] { 0.0f, 0.55f, 1.0f },
			Colors = new[]
			{
				new Color(0.02f, 0.08f, 0.12f, 0.0f),
				new Color(0.02f, 0.08f, 0.12f, 0.44f),
				new Color(0.01f, 0.06f, 0.10f, 0.84f)
			}
		};
		var scrimRect = new TextureRect
		{
			Texture = new GradientTexture2D
			{
				Gradient = scrimGrad,
				Fill = GradientTexture2D.FillEnum.Linear,
				FillFrom = new Vector2(0.5f, 0.0f),
				FillTo = new Vector2(0.5f, 1.0f),
				Width = 32,
				Height = 64
			},
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Ignore
		};
		scrimRect.SetAnchorsPreset(LayoutPreset.BottomWide);
		scrimRect.OffsetTop = -74f;
		scrimRect.OffsetBottom = 0f;
		clipMask.AddChild(scrimRect);

		var bottomRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		bottomRow.SetAnchorsPreset(LayoutPreset.BottomWide);
		bottomRow.OffsetLeft = 12f;
		bottomRow.OffsetRight = -12f;
		bottomRow.OffsetTop = -44f;
		bottomRow.OffsetBottom = -8f;
		bottomRow.AddThemeConstantOverride("separation", 8);
		clipMask.AddChild(bottomRow);

		_eventSpotlightTitleLbl = new Label
		{
			Text = "Chợ Xuân 2026",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = true,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (LobbyOrcishFont != null) _eventSpotlightTitleLbl.AddThemeFontOverride("font", LobbyOrcishFont);
		_eventSpotlightTitleLbl.AddThemeFontSizeOverride("font_size", 22);
		_eventSpotlightTitleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
		_eventSpotlightTitleLbl.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.08f, 0.12f, 0.95f));
		_eventSpotlightTitleLbl.AddThemeConstantOverride("outline_size", 3);
		bottomRow.AddChild(_eventSpotlightTitleLbl);

		_eventSpotlightDots.Clear();
		if (_eventSpotlightSlides.Count > 1)
		{
			var dotsRow = new HBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
			dotsRow.AddThemeConstantOverride("separation", 6);
			bottomRow.AddChild(dotsRow);
			for (int i = 0; i < _eventSpotlightSlides.Count; i++)
			{
				var dot = new Panel { CustomMinimumSize = new Vector2(10f, 10f), MouseFilter = MouseFilterEnum.Ignore };
				dotsRow.AddChild(dot);
				_eventSpotlightDots.Add(dot);
			}
		}

		var singleBorder = new Panel { MouseFilter = MouseFilterEnum.Ignore };
		singleBorder.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		singleBorder.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			DrawCenter = false,
			BorderColor = new Color(0.95f, 0.78f, 0.32f, 1f),
			BorderWidthLeft = 3, BorderWidthTop = 3, BorderWidthRight = 3, BorderWidthBottom = 3,
			CornerRadiusTopLeft = 16, CornerRadiusTopRight = 16, CornerRadiusBottomRight = 16, CornerRadiusBottomLeft = 16
		});
		frame.AddChild(singleBorder);

		var hitBtn = new Button
		{
			Flat = true,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		hitBtn.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		hitBtn.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
		hitBtn.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
		hitBtn.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
		hitBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		hitBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			if (_eventSpotlightIndex >= 0 && _eventSpotlightIndex < _eventSpotlightSlides.Count)
			{
				_eventSpotlightSlides[_eventSpotlightIndex].OnOpen?.Invoke();
			}
		};
		frame.AddChild(hitBtn);
		UIButtonHelper.AttachBounceEffect(hitBtn, 0.95f, ButtonPivotMode.Center, frame);

		ShowEventSpotlightSlide(0, animate: false);
	}

	private void ShowEventSpotlightSlide(int idx, bool animate)
	{
		if (_eventSpotlightSlides.Count == 0) return;
		_eventSpotlightIndex = idx % _eventSpotlightSlides.Count;
		var slide = _eventSpotlightSlides[_eventSpotlightIndex];
		Texture2D tex = slide.Banner;

		if (_eventSpotlightTitleLbl != null) _eventSpotlightTitleLbl.Text = slide.Title;

		for (int i = 0; i < _eventSpotlightDots.Count; i++)
		{
			bool active = i == _eventSpotlightIndex;
			_eventSpotlightDots[i].CustomMinimumSize = new Vector2(active ? 20f : 9f, 9f);
			_eventSpotlightDots[i].AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = active ? new Color(1f, 0.88f, 0.36f, 1f) : new Color(0.88f, 0.94f, 0.94f, 0.45f),
				CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomRight = 5, CornerRadiusBottomLeft = 5
			});
		}

		if (_eventSpotlightImg == null) return;
		if (!animate)
		{
			_eventSpotlightImg.Texture = tex;
			_eventSpotlightImg.Modulate = Colors.White;
			return;
		}
		var tw = _eventSpotlightImg.CreateTween();
		tw.TweenProperty(_eventSpotlightImg, "modulate:a", 0.25f, 0.18f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(_eventSpotlightImg)) _eventSpotlightImg.Texture = tex;
		}));
		tw.TweenProperty(_eventSpotlightImg, "modulate:a", 1f, 0.26f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
	}

	private void BuildDiagonalPlayModeButton()
	{
		if (_rightColumn == null || _diagonalPlayWrap != null) return;

		// Nút Chọn Chế Độ xéo từ dưới lên phong cách 2D hoạt hình tre vàng - mật ong (đồng bộ 100% với LeftSidebar & asset game)
		_diagonalPlayWrap = new Control
		{
			Name = "DiagonalPlayWrap",
			MouseFilter = MouseFilterEnum.Ignore
		};
		_diagonalPlayWrap.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight);
		_diagonalPlayWrap.OffsetLeft = -492f;
		_diagonalPlayWrap.OffsetTop = -246f;
		_diagonalPlayWrap.OffsetRight = -20f;
		_diagonalPlayWrap.OffsetBottom = -18f;
		_rightColumn.AddChild(_diagonalPlayWrap);

		// 1. Ánh vàng dịu phía sau nút (nhẹ nhàng, không chói gắt)
		var auraGrad = new Gradient
		{
			Offsets = new[] { 0.0f, 0.55f, 1.0f },
			Colors = new[]
			{
				new Color(1.0f, 0.84f, 0.32f, 0.22f),
				new Color(0.96f, 0.68f, 0.18f, 0.10f),
				new Color(0.96f, 0.68f, 0.18f, 0.0f)
			}
		};
		var auraRect = new TextureRect
		{
			Texture = new GradientTexture2D
			{
				Gradient = auraGrad,
				Fill = GradientTexture2D.FillEnum.Radial,
				FillFrom = new Vector2(0.5f, 0.5f),
				FillTo = new Vector2(0.98f, 0.5f),
				Width = 160,
				Height = 96
			},
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Ignore
		};
		auraRect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		auraRect.OffsetLeft = -18f;
		auraRect.OffsetTop = -12f;
		auraRect.OffsetRight = 14f;
		auraRect.OffsetBottom = 10f;
		_diagonalPlayWrap.AddChild(auraRect);

		var auraTw = auraRect.CreateTween().SetLoops();
		auraTw.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		auraTw.TweenProperty(auraRect, "modulate:a", 0.78f, 1.85f);
		auraTw.TweenProperty(auraRect, "modulate:a", 0.42f, 1.85f);
		_lobbyPlayFxTweens.Add(auraTw);

		// 2. Nút xéo 2D tre vàng đồng bộ LeftSidebar + shader vệt sáng lướt nhẹ
		_diagonalPlayBtn = new TextureButton
		{
			Name = "DiagonalPlayModeBtn",
			TextureNormal = TexLobbyPlayAngled,
			IgnoreTextureSize = true,
			StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		_diagonalPlayBtn.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		if (ShaderShineSweep != null)
		{
			var shineMat = new ShaderMaterial { Shader = ShaderShineSweep };
			shineMat.SetShaderParameter("shine_strength", 0.14f);
			shineMat.SetShaderParameter("cycle_seconds", 4.2f);
			shineMat.SetShaderParameter("sweep_seconds", 0.70f);
			_diagonalPlayBtn.Material = shineMat;
		}
		_diagonalPlayBtn.Pressed += () =>
		{
			MobileUiHelper.HapticMedium();
			OpenModeSelect("type");
		};
		_diagonalPlayWrap.AddChild(_diagonalPlayBtn);
		UIButtonHelper.AttachBounceEffect(_diagonalPlayBtn, 0.95f, ButtonPivotMode.Center, _diagonalPlayWrap);

		// 3. Chữ "Chọn Chế Độ" + nhãn phụ nghiêng nhẹ hài hòa trên nền vàng mật ong
		var labelBox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		labelBox.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		labelBox.OffsetLeft = 64f;
		labelBox.OffsetTop = 52f;
		labelBox.OffsetRight = -52f;
		labelBox.OffsetBottom = -28f;
		labelBox.PivotOffset = new Vector2(178f, 74f);
		labelBox.Rotation = Mathf.DegToRad(-3.6f);
		labelBox.AddThemeConstantOverride("separation", 3);
		_diagonalPlayBtn.AddChild(labelBox);

		var mainLbl = new Label
		{
			Text = "Chọn Chế Độ",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (LobbyOrcishFont != null) mainLbl.AddThemeFontOverride("font", LobbyOrcishFont);
		mainLbl.AddThemeFontSizeOverride("font_size", 42);
		mainLbl.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.95f, 1f));
		mainLbl.AddThemeColorOverride("font_outline_color", new Color(0.32f, 0.14f, 0.03f, 0.96f));
		mainLbl.AddThemeConstantOverride("outline_size", 6);
		mainLbl.AddThemeColorOverride("font_shadow_color", new Color(0.24f, 0.10f, 0.01f, 0.45f));
		mainLbl.AddThemeConstantOverride("shadow_offset_y", 2);
		labelBox.AddChild(mainLbl);

		_playModeSubLabel = new Label
		{
			Text = "1 VS 1  ·  Đấu thường",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (LobbyOrcishFont != null) _playModeSubLabel.AddThemeFontOverride("font", LobbyOrcishFont);
		_playModeSubLabel.AddThemeFontSizeOverride("font_size", 21);
		_playModeSubLabel.AddThemeColorOverride("font_color", new Color(1f, 0.97f, 0.84f, 0.98f));
		_playModeSubLabel.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.12f, 0.02f, 0.94f));
		_playModeSubLabel.AddThemeConstantOverride("outline_size", 4);
		labelBox.AddChild(_playModeSubLabel);

		// 4. 3 đốm sáng vàng ấm bay nhẹ phía trên viền tre xéo
		float[] sx = { 130f, 248f, 368f };
		float[] sy = { 62f, 44f, 26f };
		float[] sDur = { 2.8f, 3.2f, 2.9f };
		for (int i = 0; i < sx.Length; i++)
		{
			float sz = (i % 2 == 0) ? 6f : 4.5f;
			var star = new Panel { MouseFilter = MouseFilterEnum.Ignore };
			star.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(1f, 0.95f, 0.66f, 0.80f),
				CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomRight = 4, CornerRadiusBottomLeft = 4
			});
			float px = sx[i], py = sy[i], dur = sDur[i], delay = i * 0.65f;
			star.Position = new Vector2(px, py);
			star.Size = new Vector2(sz, sz);
			star.Modulate = new Color(1f, 1f, 1f, 0f);
			_diagonalPlayWrap.AddChild(star);

			var stw = star.CreateTween().SetLoops();
			stw.TweenInterval(delay);
			stw.TweenCallback(Callable.From(() =>
			{
				if (!IsInstanceValid(star)) return;
				star.Position = new Vector2(px, py);
				star.Modulate = new Color(1f, 1f, 1f, 0f);
			}));
			stw.TweenProperty(star, "position:y", py - 30f, dur).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
			stw.Parallel().TweenProperty(star, "modulate:a", 0.62f, dur * 0.35f);
			stw.Chain().TweenProperty(star, "modulate:a", 0f, dur * 0.36f);
			_lobbyPlayFxTweens.Add(stw);
		}
	}

	private void OnSharedCurrenciesChanged(int coins, int rau)
	{
		_coinBar?.SetCoins(coins, animate: true);
		_rauBar?.SetCoins(rau, animate: true);
	}

	private void OnProfileChanged(string playerName, int avatarStyleIndex)
	{
		SyncProfileAvatarVisual(avatarStyleIndex);
		if (_data != null)
		{
			_realtime?.SendCustomSyncProfile(_data.ActiveCharacter?.Id ?? 0, _data.AvatarFrameIndex, _data.AvatarStyleIndex);
		}
		_customRoomModal?.RefreshSelfVisualIfActive();
	}

	private void SyncProfileAvatarVisual(int avatarStyleIndex)
	{
		if (_nameBannerAvatar == null) return;
		var tex = PlayerAvatarCatalog.GetTexture(avatarStyleIndex);
		if (tex != null) _nameBannerAvatar.Texture = tex;

		int frameIdx = PlayerAvatarFrameCatalog.ClampIndex(_data?.AvatarFrameIndex ?? 0);
		if (_nameBannerAvatarFrame != null)
		{
			_nameBannerAvatarFrame.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
			float inset = Mathf.Round(128f * PlayerAvatarFrameCatalog.GetInfo(frameIdx).InsetRatio);
			_nameBannerAvatar.OffsetLeft = inset;
			_nameBannerAvatar.OffsetTop = inset;
			_nameBannerAvatar.OffsetRight = -inset;
			_nameBannerAvatar.OffsetBottom = -inset;
			PlayerAvatarFrameCatalog.EnsureFrameOverlay(_nameBannerAvatarFrame, frameIdx, insertBefore: _nameBannerPenIcon);
		}
	}

	private void UpdateLobbyLayout()
	{
		if (!IsInsideTree()) return;
		Vector4 safe = MarketMobile.Utils.MobileUiHelper.GetSafeAreaMargins(this);
		// Khớp đúng phần bù thực tế (đã trừ lề sẵn có của LeftSidebar & cụm nút mép phải) để không bị giãn cách thô
		float leftInset = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 36f, extraGap: 6f, maxExtra: 64f);
		float rightInset = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 24f, extraGap: 6f, maxExtra: 64f);
		_lastSafeLeftInset = leftInset;
		_lastSafeRightInset = rightInset;

		// Giữ _embeddedHost và _settingsPanel phủ kín FullRect sát mép màn hình (không hở nền chạy ở vùng camera đục lỗ),
		// chỉ dịch riêng phần nội dung tương tác bên trong từng màn hình con
		if (_embeddedHost != null)
		{
			_embeddedHost.OffsetLeft = 0f;
			_embeddedHost.OffsetRight = 0f;
		}
		if (_settingsPanel != null)
		{
			_settingsPanel.OffsetLeft = 0f;
			_settingsPanel.OffsetRight = 0f;
			_settingsPanel.ApplyShellSafeArea(leftInset, rightInset);
		}
		_characterScreen?.ApplyShellSafeArea(leftInset, rightInset);
		_shopScreen?.ApplyShellSafeArea(leftInset, rightInset);
		_eventsScreen?.ApplyShellSafeArea(leftInset, rightInset);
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
			_rightColumn.OffsetLeft = -540f - rightInset;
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
		float opticalCenterY = hostSize.Y * 0.435f;

		if (_characterDisplay != null)
		{
			_characterDisplay.Position = new Vector2(opticalCenterX, opticalCenterY);
		}
		if (_heroStageAnchor != null)
		{
			_heroStageAnchor.Position = new Vector2(opticalCenterX, opticalCenterY + 266f);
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
			_socialDrawer.JoinRoomCodeRequested += code => RequestJoinRoomCode(code);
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

		if (IsInstanceValid(_customRoomModal))
		{
			var roomSnap = _socialDrawer.GetRoomPreviewSnapshot();
			_customRoomModal.UpdateChatPreview(roomSnap.Line1, roomSnap.Line2, roomSnap.TotalUnread);
		}
	}

	private void OpenModeSelect(string focusSection)
	{
		if (IsAnySearchActive())
		{
			MobileUiHelper.HapticHeavy();
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			ShowLobbyToast("Đang tìm trận — hãy hủy tìm trước khi đổi chế độ!");
			PulsePartyPopupCard();
			return;
		}
		if (IsInActivePartyOrRoom())
		{
			MobileUiHelper.HapticHeavy();
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			ShowLobbyToast("Bạn đang trong tổ đội, không thể thực hiện thao tác này!");
			PulsePartyPopupCard();
			return;
		}
		if (!IsInstanceValid(_modeSelectScreen))
		{
			var host = _modalOverlayHost ?? (Control)this;
			var packed = GD.Load<PackedScene>(ModeSelectScenePath);
			_modeSelectScreen = packed?.Instantiate<ModeSelectScreen>();
			if (_modeSelectScreen != null)
			{
				_modeSelectScreen.SelectionConfirmed += SyncModeCardVisual;
				_modeSelectScreen.JoinRoomRequested += OpenCustomRoomModal;
				_modeSelectScreen.JoinRoomByCodeRequested += code => RequestJoinRoomCode(code);
				_modeSelectScreen.EnterRoomRequested += OnModeSelectEnterRoomRequested;
				host.AddChild(_modeSelectScreen);
			}
		}

		_modeSelectScreen?.OpenWithFocus(focusSection, animate: true);
	}

	private void SyncModeCardVisual()
	{
		if (_data == null || _playModeSubLabel == null) return;
		string teamTxt = GameCatalog.GetTeamModeLabel(_data.SelectedTeamMode);
		string playTxt = GameCatalog.GetPlayTypeShortLabel(_data.SelectedPlayType);
		_playModeSubLabel.Text = $"{teamTxt}  ·  {playTxt}";
	}

	private void SetupMatchmaking()
	{
		_matchmaking = new LobbyMatchmakingController { Name = "MatchmakingController" };
		_matchmaking.MatchmakingStateChanged += OnMatchmakingStateChanged;
		_matchmaking.MatchmakingTick += OnMatchmakingTick;
		_matchmaking.MatchFound += OnMatchFound;
		_matchmaking.PenaltyTick += OnMatchmakingPenaltyTick;
		_matchmaking.PenaltyEnded += OnMatchmakingPenaltyEnded;
		AddChild(_matchmaking);
	}

	private Control _searchTipBanner;
	private Label _searchTipLabel;
	private Tween _searchTipTween;
	private int _searchTipStartIdx = 0;
	private int _lastShownTipIdx = -1;

	private void OnMatchmakingStateChanged(bool isSearching)
	{
		int elapsed = _matchmaking != null ? _matchmaking.ElapsedSeconds : 0;
		_customRoomModal?.SetExternalSearchState(isSearching, elapsed);
		UpdateFloatingPartyPopup();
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
			_customRoomModal?.SetExternalSearchState(true, elapsedSeconds);
			UpdateFloatingPartyPopup();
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
			float pen = (_realtime != null && _realtime.LastMatchCancelPenaltySeconds > 0)
				? _realtime.LastMatchCancelPenaltySeconds
				: 30f;
			_matchmaking?.ApplyDeclinePenalty(pen);
			GD.Print($"[LobbyScreen] Hết giờ/từ chối xác nhận trận — áp dụng phạt chờ {pen:0}s.");
		}
		else
		{
			GD.Print("[LobbyScreen] Trận đấu đã bị hủy do người chơi khác không xác nhận.");
		}
	}

	private void OnMatchmakingPenaltyTick(int remainingSeconds)
	{
		// Thời gian chờ phạt sẽ được báo khi người chơi bấm Tìm trận trong trang Phòng Chờ
	}

	private void OnMatchmakingPenaltyEnded()
	{
		ShowLobbyToast("Đã hết thời gian chờ — bạn có thể tìm trận trở lại!");
	}

	private void OnAllPlayersReady(int playTypeInt, int teamModeInt, string mapId)
	{
		GetTree().ChangeSceneToFile(PreMatchPrepScenePath);
	}

	private void OnTabReselected(int tabIndex)
	{
		if (tabIndex == 2 && _currentTabIndex == 2 && _eventsScreen != null)
		{
			AudioManager.Instance?.PlayTabSwitchSfx();
			_eventsScreen.ReturnToPosterList(animate: true);
		}
	}

	private void OnTabSelected(int tabIndex)
	{
		if (tabIndex == _currentTabIndex || _sidebarTabs == null || tabIndex < 0 || tabIndex >= _sidebarTabs.Length)
			return;

		AudioManager.Instance?.PlayTabSwitchSfx();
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

		if (_lobbySplashLayer != null) _lobbySplashLayer.Visible = isLobby;
		if (_characterDisplay != null) _characterDisplay.Visible = false;
		if (_heroStageAnchor != null) _heroStageAnchor.Visible = false;
		if (!isLobby) HideLobbyHeroQuickPicker(immediate: true);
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
		instance.ApplyShellSafeArea(_lastSafeLeftInset, _lastSafeRightInset);
		instance.GachaRollStarted += OnOnboardingGachaRollStarted;
		instance.GachaRewardFlowClosed += OnOnboardingGachaRewardClosed;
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
		instance.ApplyShellSafeArea(_lastSafeLeftInset, _lastSafeRightInset);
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
		instance.ApplyShellSafeArea(_lastSafeLeftInset, _lastSafeRightInset);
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
		RefreshLobbyHeroControls();
	}

	private void SetupLobbyHeroQuickSwitch()
	{
		if (_heroStageAnchor == null) return;

		// Cho phép chạm trực tiếp vào khung tên dưới chân nhân vật để mở/đóng khay chọn nhanh
		if (_heroNameTag != null)
		{
			_heroNameTag.MouseFilter = MouseFilterEnum.Stop;
			var hitBtn = new Button
			{
				Name = "NameTagQuickPickBtn",
				Flat = true,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			var empty = new StyleBoxEmpty();
			hitBtn.AddThemeStyleboxOverride("normal", empty);
			hitBtn.AddThemeStyleboxOverride("hover", empty);
			hitBtn.AddThemeStyleboxOverride("pressed", empty);
			hitBtn.AddThemeStyleboxOverride("focus", empty);
			hitBtn.Pressed += ToggleLobbyHeroQuickPicker;
			_heroNameTag.AddChild(hitBtn);
		}

		// Khay chọn nhanh các nhân vật đã sở hữu (hiện gọn ngay phía trên khung tên khi chạm vào)
		_heroQuickPicker = new PanelContainer
		{
			Name = "HeroQuickPicker",
			Visible = false,
			MouseFilter = MouseFilterEnum.Stop
		};
		_heroQuickPicker.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.14f, 0.19f, 0.94f),
			BorderColor = new Color(0.95f, 0.78f, 0.36f, 0.86f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 18,
			CornerRadiusTopRight = 18,
			CornerRadiusBottomRight = 18,
			CornerRadiusBottomLeft = 18,
			ContentMarginLeft = 14,
			ContentMarginRight = 14,
			ContentMarginTop = 12,
			ContentMarginBottom = 12,
			ShadowColor = new Color(0f, 0f, 0f, 0.42f),
			ShadowSize = 10,
			ShadowOffset = new Vector2(0, 4)
		});
		_heroStageAnchor.AddChild(_heroQuickPicker);

		_heroQuickPickerRow = new HBoxContainer
		{
			Name = "QuickPickerRow",
			Alignment = BoxContainer.AlignmentMode.Center
		};
		_heroQuickPickerRow.AddThemeConstantOverride("separation", 12);
		_heroQuickPicker.AddChild(_heroQuickPickerRow);
	}

	private System.Collections.Generic.List<int> GetOwnedLobbyCharacterIndices()
	{
		var owned = new System.Collections.Generic.List<int>();
		var chars = _data?.Characters;
		if (chars == null) return owned;
		for (int i = 0; i < chars.Length; i++)
		{
			if (chars[i] != null && chars[i].IsUnlocked) owned.Add(i);
		}
		return owned;
	}

	private void RefreshLobbyHeroControls()
	{
		var owned = GetOwnedLobbyCharacterIndices();
		bool canSwitch = owned.Count >= 2;

		if (_heroNameTag != null)
		{
			var hitBtn = _heroNameTag.GetNodeOrNull<Button>("NameTagQuickPickBtn");
			if (hitBtn != null)
			{
				hitBtn.Disabled = !canSwitch;
				hitBtn.MouseDefaultCursorShape = canSwitch ? CursorShape.PointingHand : CursorShape.Arrow;
			}
		}

		if (!canSwitch)
		{
			HideLobbyHeroQuickPicker(immediate: true);
		}
		else if (_heroQuickPicker != null && _heroQuickPicker.Visible)
		{
			RebuildLobbyHeroQuickPicker();
		}
	}

	private void ToggleLobbyHeroQuickPicker()
	{
		var owned = GetOwnedLobbyCharacterIndices();
		if (owned.Count < 2 || _heroQuickPicker == null) return;

		MobileUiHelper.HapticLight();
		if (_heroQuickPicker.Visible)
		{
			HideLobbyHeroQuickPicker();
		}
		else
		{
			ShowLobbyHeroQuickPicker();
		}
	}

	private void ShowLobbyHeroQuickPicker()
	{
		if (_heroQuickPicker == null) return;
		RebuildLobbyHeroQuickPicker();

		var ownedCount = Mathf.Max(2, _heroQuickPickerRow?.GetChildCount() ?? 2);
		float width = ownedCount * 82f + Mathf.Max(0, ownedCount - 1) * 12f + 28f;
		float height = 106f;
		_heroQuickPicker.OffsetLeft = -width * 0.5f;
		_heroQuickPicker.OffsetRight = width * 0.5f;
		_heroQuickPicker.OffsetTop = -height + 12f;
		_heroQuickPicker.OffsetBottom = 12f;
		_heroQuickPicker.PivotOffset = new Vector2(width * 0.5f, height);

		_heroQuickPicker.Visible = true;
		_heroQuickPicker.Scale = new Vector2(0.88f, 0.88f);
		_heroQuickPicker.Modulate = new Color(1f, 1f, 1f, 0f);
		_heroPickerTween?.Kill();
		_heroPickerTween = CreateTween().SetParallel(true);
		_heroPickerTween.TweenProperty(_heroQuickPicker, "scale", Vector2.One, 0.18f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		_heroPickerTween.TweenProperty(_heroQuickPicker, "modulate:a", 1f, 0.14f);
	}

	private void HideLobbyHeroQuickPicker(bool immediate = false)
	{
		if (_heroQuickPicker == null || !_heroQuickPicker.Visible) return;
		_heroPickerTween?.Kill();
		if (immediate)
		{
			_heroQuickPicker.Visible = false;
			return;
		}
		_heroPickerTween = CreateTween().SetParallel(true);
		_heroPickerTween.TweenProperty(_heroQuickPicker, "scale", new Vector2(0.92f, 0.92f), 0.12f);
		_heroPickerTween.TweenProperty(_heroQuickPicker, "modulate:a", 0f, 0.12f);
		_heroPickerTween.Chain().TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(_heroQuickPicker)) _heroQuickPicker.Visible = false;
		}));
	}

	private void RebuildLobbyHeroQuickPicker()
	{
		if (_heroQuickPickerRow == null || _data?.Characters == null) return;
		foreach (Node child in _heroQuickPickerRow.GetChildren())
		{
			_heroQuickPickerRow.RemoveChild(child);
			child.QueueFree();
		}

		var owned = GetOwnedLobbyCharacterIndices();
		int activeIdx = _data.SelectedCharacterIndex;
		var checkTex = GD.Load<Texture2D>("res://assets/sprites/ui/shop_ui/icons/icon_check_owned.png");

		foreach (int charIdx in owned)
		{
			int captured = charIdx;
			var ch = _data.Characters[charIdx];
			bool isSelected = charIdx == activeIdx;

			var slot = new PanelContainer
			{
				CustomMinimumSize = new Vector2(82f, 82f),
				MouseFilter = MouseFilterEnum.Stop
			};
			slot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = isSelected ? new Color(0.11f, 0.34f, 0.36f, 0.98f) : new Color(0.05f, 0.21f, 0.26f, 0.92f),
				BorderColor = isSelected ? new Color(1f, 0.86f, 0.34f, 1f) : new Color(0.66f, 0.80f, 0.80f, 0.42f),
				BorderWidthLeft = isSelected ? 3 : 2,
				BorderWidthTop = isSelected ? 3 : 2,
				BorderWidthRight = isSelected ? 3 : 2,
				BorderWidthBottom = isSelected ? 3 : 2,
				CornerRadiusTopLeft = 14,
				CornerRadiusTopRight = 14,
				CornerRadiusBottomRight = 14,
				CornerRadiusBottomLeft = 14,
				ContentMarginLeft = 4,
				ContentMarginRight = 4,
				ContentMarginTop = 4,
				ContentMarginBottom = 4
			});

			var holder = new Control { MouseFilter = MouseFilterEnum.Ignore };
			slot.AddChild(holder);

			var portrait = new TextureRect
			{
				Texture = CharacterVisualCatalog.GetPortraitTexture(ch.Id),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			holder.AddChild(portrait);
			portrait.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

			if (isSelected && checkTex != null)
			{
				var ck = new TextureRect
				{
					Texture = checkTex,
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
					MouseFilter = MouseFilterEnum.Ignore
				};
				holder.AddChild(ck);
				ck.SetAnchorsPreset(LayoutPreset.BottomRight);
				ck.OffsetLeft = -22f;
				ck.OffsetTop = -22f;
				ck.OffsetRight = 2f;
				ck.OffsetBottom = 2f;
			}

			var pickBtn = new Button
			{
				Flat = true,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			var empty = new StyleBoxEmpty();
			pickBtn.AddThemeStyleboxOverride("normal", empty);
			pickBtn.AddThemeStyleboxOverride("hover", empty);
			pickBtn.AddThemeStyleboxOverride("pressed", empty);
			pickBtn.AddThemeStyleboxOverride("focus", empty);
			AudioManager.SuppressAutoClick(pickBtn);
			pickBtn.Pressed += () =>
			{
				int dir = captured > activeIdx ? 1 : (captured < activeIdx ? -1 : 0);
				SelectLobbyHeroWithAnim(captured, dir);
			};
			slot.AddChild(pickBtn);
			UIButtonHelper.AttachBounceEffect(pickBtn, 0.94f, ButtonPivotMode.Center, slot);

			_heroQuickPickerRow.AddChild(slot);
		}
	}

	private void CycleLobbyOwnedHero(int delta)
	{
		var owned = GetOwnedLobbyCharacterIndices();
		if (owned.Count < 2 || _data == null) return;

		int pos = owned.IndexOf(_data.SelectedCharacterIndex);
		if (pos < 0) pos = 0;
		int nextPos = (pos + delta + owned.Count) % owned.Count;
		SelectLobbyHeroWithAnim(owned[nextPos], delta);
	}

	private void SelectLobbyHeroWithAnim(int charIdx, int slideDir = 0)
	{
		if (_data == null) return;
		HideLobbyHeroQuickPicker();

		if (_data.SelectedCharacterIndex == charIdx) return;
		if (IsAnySearchActive())
		{
			MobileUiHelper.HapticHeavy();
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			ShowLobbyToast("Đang tìm trận — không thể đổi nhân vật lúc này!");
			return;
		}
		MobileUiHelper.HapticLight();
		AudioManager.Instance?.PlayTabSwitchSfx();
		_data.SetSelectedCharacter(charIdx);

		if (_characterDisplay != null && IsInstanceValid(_characterDisplay))
		{
			float baseX = _heroStageAnchor != null ? _heroStageAnchor.Position.X : _characterDisplay.Position.X;
			var activeColor = CharacterVisualCatalog.GetEffectiveTintWithSkin(_data.ActiveCharacter, _data.EquippedShopSkinId);
			_heroSwitchTween?.Kill();
			if (slideDir != 0)
			{
				_characterDisplay.Position = new Vector2(baseX + slideDir * 68f, _characterDisplay.Position.Y);
			}
			_characterDisplay.Modulate = new Color(activeColor.R, activeColor.G, activeColor.B, 0.15f);
			_heroSwitchTween = CreateTween().SetParallel(true);
			_heroSwitchTween.TweenProperty(_characterDisplay, "position:x", baseX, 0.22f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			_heroSwitchTween.TweenProperty(_characterDisplay, "modulate:a", activeColor.A, 0.18f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
	}

	private void OnSharedSelectedCharacterChanged(int index)
	{
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		SyncLobbyCharacterAndCurrencies();
		if (_data != null)
		{
			_realtime?.SendCustomSyncProfile(_data.ActiveCharacter?.Id ?? 0, _data.AvatarFrameIndex, _data.AvatarStyleIndex);
		}
		_customRoomModal?.RefreshSelfVisualIfActive();
	}

	private void OnSharedInventoryChanged()
	{
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		RefreshLobbyHeroControls();
	}

	private bool IsAnyLobbyOverlayBlockingStage()
	{
		return (IsInstanceValid(_firstTimeNameModal) && _firstTimeNameModal.Visible)
			|| (IsInstanceValid(_matchFoundOverlay) && _matchFoundOverlay.Visible)
			|| (IsInstanceValid(_customRoomModal) && _customRoomModal.Visible)
			|| (IsInstanceValid(_mailModal) && _mailModal.Visible)
			|| (IsInstanceValid(_settingsModal) && _settingsModal.Visible)
			|| (IsInstanceValid(_profileModal) && _profileModal.Visible)
			|| (IsInstanceValid(_dailyLoginModal) && _dailyLoginModal.Visible)
			|| (IsInstanceValid(_socialDrawer) && _socialDrawer.Visible);
	}

	private bool IsPointInLobbyHeroStage(Vector2 vpPos)
	{
		Vector2 local = GetGlobalTransformWithCanvas().AffineInverse() * vpPos;
		var hostSize = (Size.X > 10f && Size.Y > 10f) ? Size : GetViewportRect().Size;
		float leftBound = SidebarTab.ActiveWidth + 24f;
		float rightBound = hostSize.X - 496f;
		return local.X >= leftBound && local.X <= rightBound && local.Y >= 130f && local.Y <= 770f;
	}

	public override void _Input(InputEvent @event)
	{
		if (_lobbySplashLayer != null) return;
		if (_currentTabIndex != 0 || !IsVisibleInTree())
		{
			_lobbyHeroSwipeTracking = false;
			return;
		}
		if (IsAnyLobbyOverlayBlockingStage())
		{
			_lobbyHeroSwipeTracking = false;
			return;
		}

		// Đóng khay chọn nhanh khi chạm ra ngoài vùng khay & khung tên
		if (_heroQuickPicker != null && _heroQuickPicker.Visible)
		{
			bool isPress = (@event is InputEventMouseButton mbp && mbp.Pressed && mbp.ButtonIndex == MouseButton.Left)
				|| (@event is InputEventScreenTouch stp && stp.Pressed);
			if (isPress)
			{
				Vector2 vpPos = @event is InputEventMouseButton m ? m.Position : ((InputEventScreenTouch)@event).Position;
				Vector2 canvasPos = GetGlobalTransformWithCanvas().AffineInverse() * vpPos;
				bool inPicker = _heroQuickPicker.GetGlobalRect().HasPoint(canvasPos);
				bool inTag = _heroNameTag != null && _heroNameTag.GetGlobalRect().HasPoint(canvasPos);
				if (!inPicker && !inTag)
				{
					HideLobbyHeroQuickPicker();
				}
			}
			return;
		}

		if (GetOwnedLobbyCharacterIndices().Count < 2) return;

		if (@event is InputEventScreenTouch st)
		{
			if (st.Pressed)
			{
				if (!_lobbyHeroSwipeTracking && IsPointInLobbyHeroStage(st.Position))
				{
					_lobbyHeroSwipeTracking = true;
					_lobbyHeroSwipeTouch = true;
					_lobbyHeroSwipeTouchIndex = st.Index;
					_lobbyHeroSwipeStart = st.Position;
				}
			}
			else if (_lobbyHeroSwipeTracking && _lobbyHeroSwipeTouch && st.Index == _lobbyHeroSwipeTouchIndex)
			{
				FinishLobbyHeroSwipe(st.Position);
			}
			return;
		}

		if (_lobbyHeroSwipeTracking && _lobbyHeroSwipeTouch) return;

		if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
		{
			if (mb.Pressed)
			{
				if (!_lobbyHeroSwipeTracking && IsPointInLobbyHeroStage(mb.Position))
				{
					_lobbyHeroSwipeTracking = true;
					_lobbyHeroSwipeTouch = false;
					_lobbyHeroSwipeStart = mb.Position;
				}
			}
			else if (_lobbyHeroSwipeTracking && !_lobbyHeroSwipeTouch)
			{
				FinishLobbyHeroSwipe(mb.Position);
			}
		}
	}

	private void FinishLobbyHeroSwipe(Vector2 endPos)
	{
		Vector2 delta = endPos - _lobbyHeroSwipeStart;
		_lobbyHeroSwipeTracking = false;
		_lobbyHeroSwipeTouch = false;
		_lobbyHeroSwipeTouchIndex = -1;

		if (Mathf.Abs(delta.X) < 72f || Mathf.Abs(delta.X) < Mathf.Abs(delta.Y) * 1.35f) return;
		CycleLobbyOwnedHero(delta.X < 0f ? 1 : -1);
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
		Control[] controls = { _lobbySplashLayer, _topBar, _dailyChestBox, _nameBanner, _rightColumn, _chatBox };

		_tabContentTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		foreach (var ctrl in controls)
		{
			if (ctrl == null) continue;
			ctrl.Modulate = new Color(1f, 1f, 1f, 0f);
			_tabContentTween.TweenProperty(ctrl, "modulate:a", 1f, 0.14f);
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
				_settingsModal.ReplayOnboardingRequested += OnReplayOnboardingRequested;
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

		if (_data != null && _data.CurrentOnboardingStage == OnboardingStage.BattleDoneNeedDailyLogin)
		{
			_data.SetOnboardingStage(OnboardingStage.DailyLoginDoneNeedGacha);
			_showingDailyRewardBridgeCard = true;
			_activeOnboardingStepKey = string.Empty;
			ShowOnboardingDailyRewardBridgeCard(day, rewardSummary);
		}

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
		ShowLobbyToast($"Chào mừng {displayName} gia nhập Clash of Turf!");
		// Chỉ xin quyền thông báo ngay nếu người chơi không cần chạy hướng dẫn tân thủ (tránh hộp thoại Android đè lên Chặng 1)
		if (_data == null || !_data.NeedsAnyOnboarding)
		{
			var notifier = NotificationManager.Instance ?? GetNodeOrNull<NotificationManager>("/root/NotificationManager");
			notifier?.PromptPermissionOnceInLobby();
		}
		StartLobbyOnboardingDeferred();
	}

	private async void StartLobbyOnboardingDeferred()
	{
		var tree = GetTree();
		if (tree == null) return;
		await ToSignal(tree.CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		_onboardingReadyToRun = true;
		_activeOnboardingStepKey = string.Empty;
		SyncLobbyOnboardingUi();
	}

	private TutorialSpotlightOverlay EnsureOnboardingOverlay()
	{
		if (IsInstanceValid(_onboardingOverlay)) return _onboardingOverlay;
		_onboardingOverlay = new TutorialSpotlightOverlay { Name = "LobbyOnboardingOverlay" };
		AddChild(_onboardingOverlay);
		return _onboardingOverlay;
	}

	private void OnReplayOnboardingRequested()
	{
		if (_data == null) return;
		_showingDailyRewardBridgeCard = false;
		_showingOnboardingCompleteCard = false;
		_activeOnboardingStepKey = string.Empty;
		_onboardingReadyToRun = true;
		if (_currentTabIndex != 0)
		{
			if (_leftSidebar != null) _leftSidebar.SelectTab(0);
			else OnTabSelected(0);
		}
		_data.RestartOnboardingFromStart();
		SyncLobbyOnboardingUi();
	}

	private void SkipAllOnboarding()
	{
		_showingDailyRewardBridgeCard = false;
		_showingOnboardingCompleteCard = false;
		_activeOnboardingStepKey = string.Empty;
		_onboardingOverlay?.HideOverlay();
		_data?.SkipOnboarding();
		var notifier = NotificationManager.Instance ?? GetNodeOrNull<NotificationManager>("/root/NotificationManager");
		notifier?.PromptPermissionOnceInLobby();
		ShowLobbyToast("Đã bỏ qua hướng dẫn — bạn có thể xem lại trong Cài đặt > Cách chơi!");
	}

	private bool HasBlockingOverlayForOnboarding()
	{
		return (IsInstanceValid(_firstTimeNameModal) && _firstTimeNameModal.Visible)
			|| (IsInstanceValid(_matchFoundOverlay) && _matchFoundOverlay.Visible)
			|| (IsInstanceValid(_customRoomModal) && _customRoomModal.Visible)
			|| (IsInstanceValid(_settingsModal) && _settingsModal.Visible)
			|| (IsInstanceValid(_modeSelectScreen) && _modeSelectScreen.Visible)
			|| (IsInstanceValid(_profileModal) && _profileModal.Visible)
			|| (IsInstanceValid(_mailModal) && _mailModal.Visible)
			|| (IsInstanceValid(_socialDrawer) && _socialDrawer.Visible)
			|| IsAnySearchActive();
	}

	private void LaunchTutorialBattleMatch()
	{
		if (_data == null) return;
		_onboardingOverlay?.HideOverlay();
		_activeOnboardingStepKey = string.Empty;
		_data.PrepareTutorialBattleMatch();
		AudioManager.Instance?.PlayCountdownGoSfx();
		GetTree().ChangeSceneToFile("res://scenes/ui/match_loading_screen.tscn");
	}

	private void ShowOnboardingDailyRewardBridgeCard(int day, string rewardSummary)
	{
		var overlay = EnsureOnboardingOverlay();
		string rewardNote = string.IsNullOrWhiteSpace(rewardSummary) ? "quà điểm danh hôm nay" : rewardSummary;
		bool hasTickets = (_data?.GachaTickets ?? 0) >= 1;
		string nextStepHint = hasTickets
			? $"Bạn vừa nhận {rewardNote}! Tiếp theo hãy sang mục Sự kiện để dùng Vé Rương May Mắn mở thưởng lần đầu tiên nhé!"
			: $"Bạn vừa nhận {rewardNote}! Tiếp theo hãy sang mục Sự kiện để mở Rương Quà May Mắn lần đầu tiên nhé!";
		overlay.ShowStep(
			badge: "CHẶNG 2/3 · ĐÃ NHẬN QUÀ!",
			title: $"Tuyệt vời! Đã nhận quà Ngày {day}",
			body: nextStepHint,
			mode: TutorialSpotlightOverlay.DisplayMode.CardOnly,
			primaryText: "Đi quay Rương ngay!",
			onPrimary: () =>
			{
				_showingDailyRewardBridgeCard = false;
				_activeOnboardingStepKey = string.Empty;
				if (IsInstanceValid(_dailyLoginModal) && _dailyLoginModal.Visible)
				{
					_dailyLoginModal.CloseModal();
				}
				SyncLobbyOnboardingUi();
			},
			onSkip: SkipAllOnboarding);
	}

	private void OnOnboardingGachaRollStarted()
	{
		if (_data == null || _data.CurrentOnboardingStage != OnboardingStage.DailyLoginDoneNeedGacha) return;
		_activeOnboardingStepKey = "gacha_rolling";
		_onboardingOverlay?.HideOverlay();
	}

	private void OnOnboardingGachaRewardClosed()
	{
		if (_data == null || _data.CurrentOnboardingStage != OnboardingStage.DailyLoginDoneNeedGacha) return;
		_data.SetOnboardingStage(OnboardingStage.Completed);
		_showingOnboardingCompleteCard = true;
		_activeOnboardingStepKey = "onboarding_done";
		var overlay = EnsureOnboardingOverlay();
		overlay.ShowStep(
			badge: "HOÀN TẤT TÂN THỦ",
			title: "Chúc mừng thủ lĩnh mới!",
			body: "Bạn đã nắm vững toàn bộ bí kíp: chiến đấu 1v1, nhận Quà 14 ngày và quay Rương May Mắn! Giờ bạn có thể ghé mục Nhân vật nâng cấp đội hình hoặc bấm Chơi ngay để chinh phục Clash of Turf!",
			mode: TutorialSpotlightOverlay.DisplayMode.CardOnly,
			primaryText: "Bắt đầu chinh phục!",
			onPrimary: () =>
			{
				_showingOnboardingCompleteCard = false;
				_activeOnboardingStepKey = string.Empty;
				_onboardingOverlay?.HideOverlay();
				var notifier = NotificationManager.Instance ?? GetNodeOrNull<NotificationManager>("/root/NotificationManager");
				notifier?.PromptPermissionOnceInLobby();
			},
			showSkipButton: false);
	}

	private void SyncLobbyOnboardingUi()
	{
		if (_data == null || !_onboardingReadyToRun) return;
		if (_showingDailyRewardBridgeCard || _showingOnboardingCompleteCard) return;

		if (!_data.NeedsAnyOnboarding)
		{
			if (IsInstanceValid(_onboardingOverlay) && _onboardingOverlay.IsShowing)
			{
				_onboardingOverlay.HideOverlay();
			}
			_activeOnboardingStepKey = string.Empty;
			return;
		}

		if (HasBlockingOverlayForOnboarding())
		{
			if (IsInstanceValid(_onboardingOverlay) && _onboardingOverlay.IsShowing)
			{
				_onboardingOverlay.HideOverlay();
			}
			_activeOnboardingStepKey = string.Empty;
			return;
		}

		OnboardingStage stage = _data.CurrentOnboardingStage;

		// CHẶNG 1: Mời vào trận tập thực chiến 1v1
		if (stage == OnboardingStage.NotStarted)
		{
			if (_currentTabIndex != 0)
			{
				if (_leftSidebar != null) _leftSidebar.SelectTab(0);
				else OnTabSelected(0);
			}
			if (_activeOnboardingStepKey == "stage1_welcome") return;
			_activeOnboardingStepKey = "stage1_welcome";
			EnsureOnboardingOverlay().ShowStep(
				badge: "CHẶNG 1/3 · LÀM QUEN CHIẾN ĐẤU",
				title: "Chào mừng thủ lĩnh mới!",
				body: "Cùng Bà Bảy vào nhanh 1 trận tập 1v1 để nắm cách gọi quân, chiếm Cờ Giữa và phá Chợ Địch. Thắng trận đầu sẽ mở khóa MIỄN PHÍ Chú Tư Bán Cá + Vé Rương May Mắn, cùng Quà 14 ngày đang chờ bạn!",
				mode: TutorialSpotlightOverlay.DisplayMode.CardOnly,
				primaryText: "Vào trận hướng dẫn",
				onPrimary: LaunchTutorialBattleMatch,
				secondaryText: "Bỏ qua",
				onSecondary: SkipAllOnboarding,
				onSkip: SkipAllOnboarding);
			return;
		}

		// CHẶNG 2: Đấu xong trận đầu -> Nhận Quà 14 Ngày
		if (stage == OnboardingStage.BattleDoneNeedDailyLogin)
		{
			if (!_data.CanClaimDailyLoginToday)
			{
				// Hôm nay đã điểm danh trước đó -> tự nối mượt sang Chặng 3 (Quay Rương)
				_data.SetOnboardingStage(OnboardingStage.DailyLoginDoneNeedGacha);
				_activeOnboardingStepKey = string.Empty;
				SyncLobbyOnboardingUi();
				return;
			}

			int nextDay = Mathf.Clamp(_data.DailyLoginClaimedDays + 1, 1, DailyLoginCatalog.TotalDays);
			var dayMeta = DailyLoginCatalog.GetDay(nextDay);
			string dayRewardLabel = !string.IsNullOrWhiteSpace(dayMeta?.BuildSummaryText()) ? dayMeta.BuildSummaryText() : "quà khởi nghiệp";

			if (IsInstanceValid(_dailyLoginModal) && _dailyLoginModal.Visible)
			{
				if (_activeOnboardingStepKey == "stage2_claim_btn") return;
				_activeOnboardingStepKey = "stage2_claim_btn";
				EnsureOnboardingOverlay().ShowStep(
					badge: "CHẶNG 2/3 · QUÀ 14 NGÀY",
					title: $"Nhận Quà Ngày {nextDay}",
					body: $"Chạm nút Nhận Quà bên dưới để điểm danh Ngày {nextDay} và nhận ngay {dayRewardLabel}!",
					mode: TutorialSpotlightOverlay.DisplayMode.HoleAction,
					targetControl: _dailyLoginModal.GetTutorialClaimButton(),
					holePadding: 10f,
					onSkip: SkipAllOnboarding);
				return;
			}

			if (_currentTabIndex != 0)
			{
				if (_leftSidebar != null) _leftSidebar.SelectTab(0);
				else OnTabSelected(0);
			}
			if (_activeOnboardingStepKey == "stage2_open_chest") return;
			_activeOnboardingStepKey = "stage2_open_chest";
			bool wonLastMatch = _data.LastMatchSummary == null || _data.LastMatchSummary.Victory;
			string openingLine = wonLastMatch
				? "Trận mở màn quá đỉnh!"
				: "Bạn vừa làm quen trận đầu tiên!";
			EnsureOnboardingOverlay().ShowStep(
				badge: "CHẶNG 2/3 · QUÀ 14 NGÀY",
				title: "Nhận quà Điểm Danh 14 Ngày!",
				body: $"{openingLine} Hãy chạm vào Rương Quà 14 Ngày ở Sảnh để nhận thưởng Ngày {nextDay} ({dayRewardLabel}).",
				mode: TutorialSpotlightOverlay.DisplayMode.HoleAction,
				targetControl: _dailyChestBox,
				holePadding: 12f,
				onSkip: SkipAllOnboarding);
			return;
		}

		// CHẶNG 3: Vào Sự kiện -> Đổi vé (nếu cần) & Quay Rương May Mắn 1 lần
		if (stage == OnboardingStage.DailyLoginDoneNeedGacha)
		{
			if (_currentTabIndex != 2)
			{
				if (_activeOnboardingStepKey == "stage3_tab_events") return;
				_activeOnboardingStepKey = "stage3_tab_events";
				Control eventsTab = (_sidebarTabs != null && _sidebarTabs.Length > 2) ? _sidebarTabs[2] : null;
				EnsureOnboardingOverlay().ShowStep(
					badge: "CHẶNG 3/3 · QUAY RƯƠNG MAY MẮN",
					title: "Mở mục Sự kiện",
					body: "Chạm vào tab Sự kiện ở thanh menu bên trái để tới sân Rương Quà May Mắn!",
					mode: TutorialSpotlightOverlay.DisplayMode.HoleAction,
					targetControl: eventsTab,
					holePadding: 8f,
					onSkip: SkipAllOnboarding);
				return;
			}

			var ev = EnsureEventsScreen();
			if (ev == null) return;

			if (ev.IsRollingOrViewingRewards)
			{
				if (IsInstanceValid(_onboardingOverlay) && _onboardingOverlay.IsShowing)
				{
					_onboardingOverlay.HideOverlay();
				}
				_activeOnboardingStepKey = "stage3_rolling";
				return;
			}

			if (!ev.IsGachaDetailOpen)
			{
				if (_activeOnboardingStepKey == "stage3_poster_join") return;
				_activeOnboardingStepKey = "stage3_poster_join";
				EnsureOnboardingOverlay().ShowStep(
					badge: "CHẶNG 3/3 · QUAY RƯƠNG MAY MẮN",
					title: "Vào sân Rương Quà",
					body: "Chạm nút Tham gia để bước vào sân quay Rương Quà May Mắn!",
					mode: TutorialSpotlightOverlay.DisplayMode.HoleAction,
					targetControl: ev.GetTutorialPosterJoinButton(),
					holePadding: 10f,
					onSkip: SkipAllOnboarding);
				return;
			}

			int goldPrice = Mathf.Max(1, _data.EffectiveTicketPriceGold);
			int rauPrice = Mathf.Max(1, _data.EffectiveTicketPriceRau);

			if (ev.IsBuyTicketModalOpen)
			{
				bool canBuyGold = _data.Coins >= goldPrice;
				bool canBuyRau = _data.Rau >= rauPrice;
				if (!canBuyGold && !canBuyRau)
				{
					if (_activeOnboardingStepKey == "stage3_insufficient") return;
					_activeOnboardingStepKey = "stage3_insufficient";
					EnsureOnboardingOverlay().ShowStep(
						badge: "CHẶNG 3/3 · QUAY RƯƠNG MAY MẮN",
						title: "Sân Rương Quà May Mắn",
						body: $"Bạn cần {goldPrice:N0} Vàng hoặc {rauPrice:N0} Rau để đổi 1 Vé quay. Hãy đấu thêm trận để tích Vàng rồi quay lại mở rương nhé!",
						mode: TutorialSpotlightOverlay.DisplayMode.CardOnly,
						primaryText: "Hoàn tất hướng dẫn",
						onPrimary: () =>
						{
							_data.SetOnboardingStage(OnboardingStage.Completed);
							_onboardingOverlay?.HideOverlay();
						},
						showSkipButton: false);
					return;
				}

				string buyKey = canBuyGold ? "stage3_buy_gold" : "stage3_buy_rau";
				if (_activeOnboardingStepKey == buyKey) return;
				_activeOnboardingStepKey = buyKey;
				EnsureOnboardingOverlay().ShowStep(
					badge: "CHẶNG 3/3 · ĐỔI VÉ QUAY",
					title: "Đổi 1 Vé Rương May Mắn",
					body: canBuyGold
						? $"Chạm nút {goldPrice:N0} Vàng để đổi 1 Vé quay Rương May Mắn đầu tiên của bạn!"
						: $"Chạm nút {rauPrice:N0} Rau để đổi 1 Vé quay Rương May Mắn đầu tiên của bạn!",
					mode: TutorialSpotlightOverlay.DisplayMode.HoleAction,
					targetControl: canBuyGold ? ev.GetTutorialBuyGoldButton() : ev.GetTutorialBuyRauButton(),
					holePadding: 10f,
					onSkip: SkipAllOnboarding);
				return;
			}

			if (_data.GachaTickets >= 1)
			{
				if (_activeOnboardingStepKey == "stage3_roll1_has_ticket") return;
				_activeOnboardingStepKey = "stage3_roll1_has_ticket";
				EnsureOnboardingOverlay().ShowStep(
					badge: "CHẶNG 3/3 · QUAY RƯƠNG x1",
					title: "Mở Rương lần đầu tiên!",
					body: "Bạn đã có Vé quay! Chạm ngay nút Quay x1 để mở Rương May Mắn nhận phần thưởng đầu tiên!",
					mode: TutorialSpotlightOverlay.DisplayMode.HoleAction,
					targetControl: ev.GetTutorialRoll1Button(),
					holePadding: 10f,
					onSkip: SkipAllOnboarding);
				return;
			}

			if (_data.Coins >= goldPrice || _data.Rau >= rauPrice)
			{
				if (_activeOnboardingStepKey == "stage3_roll1_need_buy") return;
				_activeOnboardingStepKey = "stage3_roll1_need_buy";
				EnsureOnboardingOverlay().ShowStep(
					badge: "CHẶNG 3/3 · QUAY RƯƠNG x1",
					title: "Đổi Vé & Quay thử 1 lần",
					body: $"Chạm nút Quay x1 — dùng {goldPrice:N0} Vàng vừa nhận để đổi 1 Vé quay Rương May Mắn nhé!",
					mode: TutorialSpotlightOverlay.DisplayMode.HoleAction,
					targetControl: ev.GetTutorialRoll1Button(),
					holePadding: 10f,
					onSkip: SkipAllOnboarding);
				return;
			}

			if (_activeOnboardingStepKey == "stage3_no_currency") return;
			_activeOnboardingStepKey = "stage3_no_currency";
			EnsureOnboardingOverlay().ShowStep(
				badge: "CHẶNG 3/3 · QUAY RƯƠNG MAY MẮN",
				title: "Sân Rương Quà May Mắn",
				body: $"Tại đây bạn có thể đổi {goldPrice:N0} Vàng lấy 1 Vé mở Rương nhận tiểu thương & vật phẩm hiếm. Đấu thêm trận để tích Vàng rồi thử vận may nhé!",
				mode: TutorialSpotlightOverlay.DisplayMode.CardOnly,
				primaryText: "Hoàn tất hướng dẫn",
				onPrimary: () =>
				{
					_data.SetOnboardingStage(OnboardingStage.Completed);
					_onboardingOverlay?.HideOverlay();
				},
				showSkipButton: false);
		}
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
		_realtime.AdminNoticeReceived += OnRealtimeAdminNotice;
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
		_realtime.AdminNoticeReceived -= OnRealtimeAdminNotice;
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
		if (_customRoomModal != null) _customRoomModal.Visible = false;
		if (IsInstanceValid(_partyPopupCard)) _partyPopupCard.Visible = false;
		_matchFoundOverlay?.OpenForOnlineMatch(pendingId, playType, teamMode, mapId, timeoutSeconds, players);
	}

	private void OnRealtimeMatchCancelled(string pendingId, string reason, bool declinedByMe)
	{
		if (_realtime != null && _realtime.LastMatchCancelRequeued)
		{
			if (_realtime.ActiveCustomRoom == null && _data != null)
			{
				_matchmaking?.ResumeOnlineSearchFromRequeue(
					_data.SelectedPlayType,
					_data.SelectedTeamMode,
					_data.SelectedMapId);
			}
			else if (_realtime.ActiveCustomRoom != null)
			{
				_customRoomModal?.SyncRoomState(_realtime.ActiveCustomRoom, autoOpenWhenActive: true);
				UpdateFloatingPartyPopup();
			}
		}
		else if (declinedByMe && _realtime != null && _realtime.LastMatchCancelPenaltySeconds > 0)
		{
			_matchmaking?.ApplyDeclinePenalty(_realtime.LastMatchCancelPenaltySeconds);
		}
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
		if (IsInstanceValid(_partyPopupCard)) _partyPopupCard.Visible = false;
		MobileUiHelper.HideRightSlideActionBanner(this);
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
		if (IsInstanceValid(_partyPopupCard)) _partyPopupCard.Visible = false;
		MobileUiHelper.HideRightSlideActionBanner(this);

		ShowLobbyToast("Đang quay lại trận đấu đang diễn ra...");

		if (string.Equals(rejoin.Phase, "prep", System.StringComparison.OrdinalIgnoreCase))
		{
			GetTree().ChangeSceneToFile(PreMatchPrepScenePath);
			return;
		}

		var rejoinTeamMode = _realtime != null
			? _realtime.ActiveTeamMode
			: (_data?.SelectedTeamMode ?? TeamMode.Solo1v1);
		string scenePath = GameCatalog.GetScenePathForMode(rejoin.MapId, rejoinTeamMode);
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
		bool wasHiddenInLobby = IsInstanceValid(_partyPopupCard) && _partyPopupCard.Visible && !_customRoomModal.IsRoomPageOpen;
		_customRoomModal?.SyncRoomState(room, autoOpenWhenActive: !wasHiddenInLobby);
		UpdateFloatingPartyPopup();
	}

	private void OnRealtimeCustomRoomLeft()
	{
		_customRoomModal?.SyncRoomState(null, autoOpenWhenActive: false);
		UpdateFloatingPartyPopup();
	}

	private void OnRealtimeCustomKicked(string roomCode, string reason)
	{
		if (_customRoomModal != null)
		{
			_customRoomModal.CloseModal(notifyMinimize: false);
		}
		UpdateFloatingPartyPopup();
		ShowLobbyToast(string.IsNullOrWhiteSpace(reason) ? "Bạn đã bị mời ra khỏi phòng!" : reason);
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
		AudioManager.Instance?.PlaySfx("message", -10f, 0f);
		MobileUiHelper.ShowRightSlideActionBanner(
			this,
			title: "Lời mời kết bạn",
			body: $"{fromName} vừa gửi lời mời kết bạn tới bạn!",
			primaryText: "Xem ngay",
			onPrimary: () =>
			{
				EnsureSocialDrawer();
				_socialDrawer?.OpenDrawer("friends");
			},
			secondaryText: "Để sau",
			topOffset: 254f,
			autoDismissSeconds: 10f);
		if (IsInstanceValid(_socialDrawer))
		{
			_socialDrawer.NotifyOnlineSocialChanged();
		}
	}

	private void OnRealtimeFriendRequestAccepted(string byPlayerId, string byName, string byCode)
	{
		AudioManager.Instance?.PlaySfx("message", -10f, 0f);
		ShowLobbyToast($"{byName} đã đồng ý lời mời kết bạn!");
		if (IsInstanceValid(_socialDrawer))
		{
			_socialDrawer.NotifyOnlineSocialChanged();
		}
	}

	private void OnRealtimeMarketListingSold(System.Text.Json.JsonElement payload)
	{
		string buyerName = "Tiểu thương";
		string soldListingId = string.Empty;
		bool receivedItem = false;
		if (payload.ValueKind == System.Text.Json.JsonValueKind.Object)
		{
			if (payload.TryGetProperty("buyerName", out var bEl) && bEl.ValueKind == System.Text.Json.JsonValueKind.String)
			{
				buyerName = bEl.GetString() ?? buyerName;
			}
			if (payload.TryGetProperty("listingId", out var idEl))
			{
				soldListingId = idEl.ValueKind == System.Text.Json.JsonValueKind.String
					? (idEl.GetString() ?? string.Empty)
					: idEl.ToString();
			}
			if (payload.TryGetProperty("sellerBalance", out var balEl) && balEl.ValueKind == System.Text.Json.JsonValueKind.Object && _data != null)
			{
				int nextCoins = balEl.TryGetProperty("coins", out var cEl) && cEl.TryGetInt32(out int cv) ? cv : _data.Coins;
				int nextRau = balEl.TryGetProperty("rau", out var rEl) && rEl.TryGetInt32(out int rv) ? rv : _data.Rau;
				_data.SetBalances(nextCoins, nextRau, save: true);
			}
			if ((payload.TryGetProperty("earnedAsset", out var recEl) || payload.TryGetProperty("received", out recEl))
				&& recEl.ValueKind == System.Text.Json.JsonValueKind.Object
				&& recEl.TryGetProperty("type", out var tEl) && tEl.ValueKind == System.Text.Json.JsonValueKind.String
				&& string.Equals(tEl.GetString(), "Item", System.StringComparison.OrdinalIgnoreCase))
			{
				receivedItem = true;
			}
		}
		_shopScreen?.NotifyRealtimeMarketListingSold(soldListingId, refreshProfile: receivedItem);
		AudioManager.Instance?.PlaySfx("cash", -11f, 0.04f);
		ShowLobbyToast($"{buyerName} vừa mua hàng trên sạp Chợ phiên của bạn!");
	}

	private void OnRealtimeAdminNotice(System.Text.Json.JsonElement payload)
	{
		string title = "Thông báo từ Ban Quản Trị";
		string body = "Tài khoản của bạn vừa có thay đổi từ hệ thống.";
		if (payload.ValueKind == System.Text.Json.JsonValueKind.Object)
		{
			if (payload.TryGetProperty("title", out var tEl) && tEl.ValueKind == System.Text.Json.JsonValueKind.String)
				title = tEl.GetString() ?? title;
			if (payload.TryGetProperty("body", out var bEl) && bEl.ValueKind == System.Text.Json.JsonValueKind.String)
				body = bEl.GetString() ?? body;

			if (payload.TryGetProperty("balance", out var balEl) && balEl.ValueKind == System.Text.Json.JsonValueKind.Object && _data != null)
			{
				int nextCoins = _data.Coins;
				int nextRau = _data.Rau;
				if (balEl.TryGetProperty("coins", out var cEl))
				{
					if (cEl.ValueKind == System.Text.Json.JsonValueKind.Number && cEl.TryGetInt32(out int cv)) nextCoins = cv;
					else if (cEl.ValueKind == System.Text.Json.JsonValueKind.String && int.TryParse(cEl.GetString(), out int cvs)) nextCoins = cvs;
				}
				if (balEl.TryGetProperty("rau", out var rEl))
				{
					if (rEl.ValueKind == System.Text.Json.JsonValueKind.Number && rEl.TryGetInt32(out int rv)) nextRau = rv;
					else if (rEl.ValueKind == System.Text.Json.JsonValueKind.String && int.TryParse(rEl.GetString(), out int rvs)) nextRau = rvs;
				}
				_data.SetBalances(nextCoins, nextRau, save: true);

				if (balEl.TryGetProperty("gacha_tickets", out var gEl))
				{
					int nextTickets = _data.GachaTickets;
					if (gEl.ValueKind == System.Text.Json.JsonValueKind.Number && gEl.TryGetInt32(out int tv)) nextTickets = tv;
					else if (gEl.ValueKind == System.Text.Json.JsonValueKind.String && int.TryParse(gEl.GetString(), out int tvs)) nextTickets = tvs;
					_data.SetGachaTickets(nextTickets, save: true);
				}
			}
		}

		if (_data != null)
		{
			MailInboxService.AddAdminNoticeMail(_data, title, body);
		}

		MobileUiHelper.ShowRightSlideActionBanner(
			this,
			title: title,
			body: body,
			primaryText: "Đã hiểu",
			onPrimary: null,
			secondaryText: null,
			topOffset: 254f,
			autoDismissSeconds: 12f);
	}

	private void OnRealtimeCustomInviteReceived(RealtimeCustomInviteDto invite)
	{
		if (invite == null) return;
		AudioManager.Instance?.PlaySfx("message", -10f, 0f);
		_pendingInviteCode = invite.RoomCode ?? string.Empty;
		var map = GameCatalog.FindMap(invite.MapId);
		string modeText = string.Equals(invite.TeamMode, "2v2", System.StringComparison.OrdinalIgnoreCase) ? "2 VS 2" : "1 VS 1";
		string inviteTitle = string.Equals(invite.PlayType, "Ranked", System.StringComparison.OrdinalIgnoreCase)
			? "Lời mời tổ đội Xếp hạng"
			: string.Equals(invite.PlayType, "Normal", System.StringComparison.OrdinalIgnoreCase)
				? "Lời mời tổ đội Đấu thường"
				: "Lời mời vào phòng";
		string capturedCode = _pendingInviteCode;
		string capturedPlayType = invite.PlayType;

		MobileUiHelper.ShowRightSlideActionBanner(
			this,
			title: inviteTitle,
			body: $"{invite.HostName} mời vào {modeText} - {map?.Name ?? invite.MapId}\nMã phòng: {capturedCode}",
			primaryText: "Tham gia",
			onPrimary: () =>
			{
				if (!string.IsNullOrWhiteSpace(capturedCode))
				{
					RequestJoinRoomCode(capturedCode, capturedPlayType);
				}
			},
			secondaryText: "Bỏ qua",
			onSecondary: () => _realtime?.DismissPendingCustomInvite(),
			topOffset: 254f,
			autoDismissSeconds: 15f);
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
		MobileUiHelper.ShowCenterToast(this, message);
	}

	private void OnModeSelectEnterRoomRequested()
	{
		if (_data == null) return;
		if (IsAnySearchActive())
		{
			MobileUiHelper.HapticHeavy();
			ShowLobbyToast("Đang tìm trận — hãy hủy tìm trước khi đổi chế độ!");
			return;
		}
		var playType = _data.SelectedPlayType;
		var teamMode = _data.SelectedTeamMode;
		string mapId = GameCatalog.ResolveMapForMode(_data.SelectedMapId, teamMode, playType).Id;

		EnsureCustomRoomModal();

		var activeRoom = _realtime?.ActiveCustomRoom;
		if (activeRoom != null && !string.IsNullOrEmpty(activeRoom.RoomCode))
		{
			bool activeIsCustom = string.IsNullOrWhiteSpace(activeRoom.PlayType)
				|| string.Equals(activeRoom.PlayType, "Custom", System.StringComparison.OrdinalIgnoreCase);
			bool wantSamePlayType = (activeIsCustom && playType == PlayMatchType.Custom)
				|| (!activeIsCustom && string.Equals(activeRoom.PlayType, playType.ToString(), System.StringComparison.OrdinalIgnoreCase));
			bool activeIs2v2 = string.Equals(activeRoom.TeamMode, "2v2", System.StringComparison.OrdinalIgnoreCase);
			bool wantSameTeam = activeIs2v2 == (teamMode == TeamMode.Duo2v2);

			if (wantSamePlayType && wantSameTeam)
			{
				_customRoomModal?.OpenWithRoom(activeRoom);
				UpdateFloatingPartyPopup();
				return;
			}

			_customRoomModal?.ShowExternalConfirmDialog(
				"Chuyển chế độ đấu?",
				$"Bạn đang ở trong phòng #{activeRoom.RoomCode}. Chuyển chế độ sẽ rời khỏi phòng hiện tại.",
				"Chuyển chế độ",
				"Ở lại",
				() => _ = LeaveOldRoomAndEnterModeAsync(playType, teamMode, mapId));
			return;
		}

		EnterSelectedModePage(playType, teamMode, mapId);
	}

	private async System.Threading.Tasks.Task LeaveOldRoomAndEnterModeAsync(PlayMatchType playType, TeamMode teamMode, string mapId)
	{
		_realtime?.SendCustomLeave();
		if (_matchmaking != null && _matchmaking.IsSearching)
		{
			_matchmaking.CancelSearch();
		}
		await ToSignal(GetTree().CreateTimer(0.10), SceneTreeTimer.SignalName.Timeout);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		EnterSelectedModePage(playType, teamMode, mapId);
	}

	private void EnterSelectedModePage(PlayMatchType playType, TeamMode teamMode, string mapId)
	{
		if (_data == null) return;
		EnsureCustomRoomModal();
		bool isOnline = _data.IsOnlineSession && _realtime != null;

		if (playType == PlayMatchType.Custom)
		{
			if (isOnline)
			{
				_data.BuildServerMatchStartPayload(out _, out _, out var customCfg);
				_realtime.SendCustomCreate(teamMode, mapId, customCfg, PlayMatchType.Custom);
			}
			else
			{
				_customRoomModal?.OpenJoinOrCreate();
			}
			return;
		}

		if (isOnline && teamMode == TeamMode.Duo2v2 && (playType == PlayMatchType.Normal || playType == PlayMatchType.Ranked))
		{
			if (playType == PlayMatchType.Ranked && !_data.IsRankedUnlocked)
			{
				ShowLobbyToast($"Chế độ Xếp hạng yêu cầu đạt cấp {PlayerDataManager.RankRequiredLevel}!");
				return;
			}
			_realtime.SendCustomCreate(TeamMode.Duo2v2, mapId, null, playType);
			return;
		}

		_customRoomModal?.OpenLocalMatchmakingRoom(playType, teamMode, mapId);
		UpdateFloatingPartyPopup();
	}

	private void OpenCustomRoomModal()
	{
		EnsureCustomRoomModal();
		if (_customRoomModal != null && _customRoomModal.HasActiveSession)
		{
			_customRoomModal.ReopenActiveSession();
		}
		else
		{
			_customRoomModal?.OpenJoinOrCreate();
		}
		UpdateFloatingPartyPopup();
	}

	private void EnsureCustomRoomModal()
	{
		if (IsInstanceValid(_customRoomModal)) return;
		var host = _modalOverlayHost ?? (Control)this;
		_customRoomModal = new CustomRoomModal
		{
			Name = "CustomRoomModal",
			OnOpenTeamChatRequested = () =>
			{
				EnsureSocialDrawer();
				_socialDrawer?.OpenDrawer("team");
			},
			OnOpenWorldChatRequested = () =>
			{
				EnsureSocialDrawer();
				_socialDrawer?.OpenDrawer("world");
			},
			OnMinimizedToLobby = () =>
			{
				UpdateFloatingPartyPopup();
			},
			OnSessionLeft = () =>
			{
				UpdateFloatingPartyPopup();
			},
			OnJoinCodeRequested = code => RequestJoinRoomCode(code),
			OnLocalStartSearchRequested = (playType, teamMode, mapId) =>
			{
				if (_matchmaking == null) return;
				if (_matchmaking.IsInPenalty)
				{
					MobileUiHelper.HapticHeavy();
					ShowLobbyToast($"Bạn đang trong thời gian chờ ({LobbyMatchmakingController.FormatElapsed(_matchmaking.PenaltySecondsRemaining)}), vui lòng đợi!");
					return;
				}
				bool useOnline = _data != null && _data.IsOnlineSession && _realtime != null && playType != PlayMatchType.Bot;
				if (useOnline)
				{
					_matchmaking.StartOnlineSearch(playType, teamMode, mapId);
				}
				else
				{
					_matchmaking.StartSearch(playType, teamMode, mapId);
				}
			},
			OnLocalCancelSearchRequested = () =>
			{
				if (_matchmaking != null && _matchmaking.IsSearching)
				{
					_matchmaking.CancelSearch();
				}
			}
		};
		host.AddChild(_customRoomModal);
		if (IsInstanceValid(_socialDrawer))
		{
			var roomSnap = _socialDrawer.GetRoomPreviewSnapshot();
			_customRoomModal.UpdateChatPreview(roomSnap.Line1, roomSnap.Line2, roomSnap.TotalUnread);
		}
	}

	private void EnsureFloatingPartyPopup()
	{
		if (IsInstanceValid(_partyPopupCard)) return;

		// Gắn trực tiếp vào LobbyScreen sát cạnh trên cùng bằng khung treo hình thang 2D tre vàng - xanh ngọc biển đồng bộ asset
		_partyPopupCard = new Control
		{
			Name = "PartyReturnPopup",
			Visible = false,
			CustomMinimumSize = new Vector2(780f, 144f),
			MouseFilter = MouseFilterEnum.Stop
		};
		_partyPopupCard.AnchorLeft = 0.5f;
		_partyPopupCard.AnchorRight = 0.5f;
		_partyPopupCard.AnchorTop = 0f;
		_partyPopupCard.AnchorBottom = 0f;
		_partyPopupCard.OffsetLeft = -390f;
		_partyPopupCard.OffsetRight = 390f;
		_partyPopupCard.OffsetTop = -6f;
		_partyPopupCard.OffsetBottom = 138f;

		if (TexPartyDockBanner != null)
		{
			var bgTex = new TextureRect
			{
				Name = "BambooBannerBg",
				Texture = TexPartyDockBanner,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.Scale,
				MouseFilter = MouseFilterEnum.Ignore
			};
			bgTex.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			if (ShaderShineSweep != null)
			{
				var bannerShine = new ShaderMaterial { Shader = ShaderShineSweep };
				bannerShine.SetShaderParameter("shine_strength", 0.11f);
				bannerShine.SetShaderParameter("cycle_seconds", 5.0f);
				bannerShine.SetShaderParameter("sweep_seconds", 0.72f);
				bgTex.Material = bannerShine;
			}
			_partyPopupCard.AddChild(bgTex);
		}
		else
		{
			var fallbackPanel = new Panel { MouseFilter = MouseFilterEnum.Ignore };
			fallbackPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			fallbackPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.05f, 0.28f, 0.34f, 0.96f),
				BorderColor = new Color(0.96f, 0.80f, 0.34f, 0.96f),
				BorderWidthLeft = 3, BorderWidthTop = 0, BorderWidthRight = 3, BorderWidthBottom = 3,
				CornerRadiusBottomRight = 22, CornerRadiusBottomLeft = 22
			});
			_partyPopupCard.AddChild(fallbackPanel);
		}

		AddChild(_partyPopupCard);
		if (IsInstanceValid(_modalOverlayHost) && _modalOverlayHost.GetParent() == this)
		{
			MoveChild(_partyPopupCard, _modalOverlayHost.GetIndex());
		}

		var contentMargin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
		contentMargin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		contentMargin.AddThemeConstantOverride("margin_left", 108);
		contentMargin.AddThemeConstantOverride("margin_right", 108);
		contentMargin.AddThemeConstantOverride("margin_top", 24);
		contentMargin.AddThemeConstantOverride("margin_bottom", 28);
		_partyPopupCard.AddChild(contentMargin);

		var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		row.AddThemeConstantOverride("separation", 16);
		contentMargin.AddChild(row);

		_partyPopupLabel = new Label
		{
			Text = "Đang trong tổ đội",
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (LobbyOrcishFont != null) _partyPopupLabel.AddThemeFontOverride("font", LobbyOrcishFont);
		_partyPopupLabel.AddThemeFontSizeOverride("font_size", 25);
		_partyPopupLabel.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.80f, 1f));
		_partyPopupLabel.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.14f, 0.19f, 0.95f));
		_partyPopupLabel.AddThemeConstantOverride("outline_size", 4);
		row.AddChild(_partyPopupLabel);

		StyleBox MakePopupBtnStyle(string path, Color fallback)
		{
			var tex = GD.Load<Texture2D>(path);
			return tex != null
				? new StyleBoxTexture
				{
					Texture = tex,
					TextureMarginLeft = 34f, TextureMarginRight = 34f, TextureMarginTop = 12f, TextureMarginBottom = 12f,
					ContentMarginLeft = 24f, ContentMarginRight = 24f, ContentMarginTop = 6f, ContentMarginBottom = 6f
				}
				: MobileUiHelper.CreateSoftFrostedStyle(fallback, padH: 20f, padV: 6f, radius: 14);
		}

		var returnBtn = new Button
		{
			Text = "Về phòng",
			CustomMinimumSize = new Vector2(168f, 52f),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (LobbyOrcishFont != null) returnBtn.AddThemeFontOverride("font", LobbyOrcishFont);
		returnBtn.AddThemeFontSizeOverride("font_size", 23);
		returnBtn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.94f, 1f));
		returnBtn.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.24f, 0.08f, 0.95f));
		returnBtn.AddThemeConstantOverride("outline_size", 4);
		var greenStyle = MakePopupBtnStyle("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png", new Color(0.16f, 0.64f, 0.36f, 0.96f));
		returnBtn.AddThemeStyleboxOverride("normal", greenStyle);
		returnBtn.AddThemeStyleboxOverride("hover", greenStyle);
		returnBtn.AddThemeStyleboxOverride("pressed", greenStyle);
		returnBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		returnBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			_customRoomModal?.ReopenActiveSession();
			UpdateFloatingPartyPopup();
		};
		UIButtonHelper.AttachBounceEffect(returnBtn, pressedScale: 0.94f);
		row.AddChild(returnBtn);

		var leaveMiniBtn = new Button
		{
			Text = "Rời",
			CustomMinimumSize = new Vector2(106f, 52f),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (LobbyOrcishFont != null) leaveMiniBtn.AddThemeFontOverride("font", LobbyOrcishFont);
		leaveMiniBtn.AddThemeFontSizeOverride("font_size", 23);
		leaveMiniBtn.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.92f, 1f));
		leaveMiniBtn.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.04f, 0.04f, 0.95f));
		leaveMiniBtn.AddThemeConstantOverride("outline_size", 4);
		var redStyle = MakePopupBtnStyle("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png", new Color(0.64f, 0.20f, 0.22f, 0.96f));
		leaveMiniBtn.AddThemeStyleboxOverride("normal", redStyle);
		leaveMiniBtn.AddThemeStyleboxOverride("hover", redStyle);
		leaveMiniBtn.AddThemeStyleboxOverride("pressed", redStyle);
		leaveMiniBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		leaveMiniBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			_customRoomModal?.RequestLeaveWithConfirm();
		};
		UIButtonHelper.AttachBounceEffect(leaveMiniBtn, pressedScale: 0.94f);
		row.AddChild(leaveMiniBtn);
	}

	private void UpdateFloatingPartyPopup()
	{
		bool show = IsInstanceValid(_customRoomModal)
			&& _customRoomModal.HasActiveSession
			&& !_customRoomModal.IsRoomPageOpen;

		if (!show)
		{
			if (IsInstanceValid(_partyPopupCard)) _partyPopupCard.Visible = false;
			return;
		}

		EnsureFloatingPartyPopup();
		if (IsInstanceValid(_partyPopupLabel))
		{
			_partyPopupLabel.Text = _customRoomModal.GetFloatingSummaryTitle();
		}
		if (IsInstanceValid(_partyPopupCard))
		{
			_partyPopupCard.Visible = true;
		}
	}

	private void RequestJoinRoomCode(string roomCode, string invitePlayType = null)
	{
		if (string.IsNullOrWhiteSpace(roomCode)) return;
		string trimmed = roomCode.Trim().ToUpperInvariant();

		if (IsAnySearchActive())
		{
			MobileUiHelper.HapticHeavy();
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			ShowLobbyToast("Đang tìm trận — hãy hủy tìm trước khi vào phòng khác!");
			return;
		}
		if (string.Equals(invitePlayType, "Ranked", System.StringComparison.OrdinalIgnoreCase) && (_data == null || !_data.IsRankedUnlocked))
		{
			MobileUiHelper.HapticHeavy();
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			ShowLobbyToast($"Chế độ Xếp hạng yêu cầu đạt Cấp {PlayerDataManager.RankRequiredLevel}!");
			return;
		}
		if (_realtime == null || _data == null || !_data.IsOnlineSession)
		{
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			ShowLobbyToast("Cần kết nối trực tuyến để vào phòng chơi cùng bạn!");
			return;
		}

		var activeRoom = _realtime.ActiveCustomRoom;
		if (activeRoom != null && !string.IsNullOrEmpty(activeRoom.RoomCode))
		{
			if (string.Equals(activeRoom.RoomCode, trimmed, System.StringComparison.OrdinalIgnoreCase))
			{
				OpenCustomRoomModal();
				ShowLobbyToast("Bạn đang ở trong phòng này rồi!");
				return;
			}

			EnsureCustomRoomModal();
			_customRoomModal?.ShowExternalConfirmDialog(
				"Chuyển sang phòng mới?",
				$"Bạn đang ở trong phòng #{activeRoom.RoomCode}. Tham gia phòng #{trimmed} sẽ rời khỏi phòng hiện tại.",
				"Chuyển phòng",
				"Ở lại",
				() => _ = LeaveOldRoomAndJoinCodeAsync(trimmed));
			return;
		}

		if (IsInstanceValid(_customRoomModal) && _customRoomModal.HasActiveSession && !_customRoomModal.HasOnlineRoom)
		{
			_customRoomModal.LeaveActiveSession();
		}

		_realtime.SendCustomJoin(trimmed);
	}

	private async System.Threading.Tasks.Task LeaveOldRoomAndJoinCodeAsync(string targetRoomCode)
	{
		_realtime?.SendCustomLeave();
		if (_matchmaking != null && _matchmaking.IsSearching)
		{
			_matchmaking.CancelSearch();
		}
		await ToSignal(GetTree().CreateTimer(0.12), SceneTreeTimer.SignalName.Timeout);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		_realtime?.SendCustomJoin(targetRoomCode);
	}
}
