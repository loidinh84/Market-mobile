using System.Collections.Generic;
using Godot;
using MarketMobile.Core;
using MarketMobile.Gameplay;
using MarketMobile.Utils;

namespace MarketMobile.UI;

public partial class PreMatchPrepScreen : Control
{
	private const float PrepDurationSeconds = 60f;
	private const int TotalCharSlots = 5;
	private const int TotalItemSlots = 4;

	private bool IsCharSlotUnlocked(int slotIndex0Based) =>
		_data != null ? _data.IsPrepCharSlotUnlocked(slotIndex0Based) : slotIndex0Based < 3;

	private bool IsItemSlotUnlocked(int slotIndex0Based) =>
		_data != null ? _data.IsPrepItemSlotUnlocked(slotIndex0Based) : slotIndex0Based < 3;

	private int GetUnlockedCharSlotCount()
	{
		int c = 0;
		for (int i = 0; i < TotalCharSlots; i++) if (IsCharSlotUnlocked(i)) c++;
		return c;
	}

	private int GetUnlockedItemSlotCount()
	{
		int c = 0;
		for (int i = 0; i < TotalItemSlots; i++) if (IsItemSlotUnlocked(i)) c++;
		return c;
	}
	private const int MinWarehouseCharCells = 8;
	private const float WarehouseHeroCardHeight = 230f;
	private const float WarehouseItemCardHeight = 186f;
	private const int SquadSlotSize = 128;

	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/Nunito-ExtraBold.ttf");
	private static readonly Texture2D TexAvatar = GD.Load<Texture2D>("res://assets/sprites/icons/avatar_character.png");
	private static readonly Texture2D TexCheck = GD.Load<Texture2D>("res://assets/sprites/icons/check.svg");

	// Prep-screen UI textures
	private static readonly Texture2D TexHeroCardUnlocked = GD.Load<Texture2D>("res://assets/sprites/ui/prep-screen/04_CardsAndSlots/card_hero_unlocked_gold.png");
	private static readonly Texture2D TexHeroCardLocked = GD.Load<Texture2D>("res://assets/sprites/ui/prep-screen/04_CardsAndSlots/card_hero_locked_gray.png");
	private static readonly Texture2D TexHeroCardEmpty = GD.Load<Texture2D>("res://assets/sprites/ui/prep-screen/04_CardsAndSlots/card_hero_empty_cream.png");
	private static readonly Texture2D TexItemCardCream = GD.Load<Texture2D>("res://assets/sprites/ui/prep-screen/04_CardsAndSlots/card_item_cream.png");
	private static readonly Texture2D TexSlotUnlocked = GD.Load<Texture2D>("res://assets/sprites/ui/prep-screen/04_CardsAndSlots/slot_square_unlocked.png");
	private static readonly Texture2D TexSlotLocked = GD.Load<Texture2D>("res://assets/sprites/ui/prep-screen/04_CardsAndSlots/slot_square_locked.png");
	private static readonly Texture2D TexBadgePlusGold = GD.Load<Texture2D>("res://assets/sprites/ui/prep-screen/04_CardsAndSlots/badge_plus_gold.png");
	private static readonly Texture2D TexLockSilver = GD.Load<Texture2D>("res://assets/sprites/ui/prep-screen/04_CardsAndSlots/icon_lock_silver.png");
	private static readonly Texture2D TexLockGold = GD.Load<Texture2D>("res://assets/sprites/ui/prep-screen/04_CardsAndSlots/icon_lock_gold.png");
	private static readonly Texture2D TexCheckGreen = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/icon_check_green.png");
	// Bộ khung ô đồng bộ với Túi đồ (teal thường / vàng đang chọn)
	private static readonly Texture2D TexInvSlotNormal = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/slots/slot_inv_normal.png");
	private static readonly Texture2D TexInvSlotSelected = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/slots/slot_inv_selected.png");
	private static readonly Texture2D TexTabActive = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/tab_inv_active.png");
	private static readonly Texture2D TexTabInactive = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/tab_inv_inactive.png");

	private TextureRect _mapBgFallback;
	private SubViewportContainer _mapBgViewportContainer;
	private SubViewport _mapBgViewport;

	// Top HUD
	private Label _modeHeaderLabel;
	private Label _timerLabel;
	private Label _opponentStatusLabel;

	// Left Drawer
	private Button _tabCharsBtn;
	private Button _tabItemsBtn;
	private PanelContainer _leftDrawerPanel;
	private ScrollContainer _drawerScroll;
	private VBoxContainer _drawerVBox;
	private VBoxContainer _charsSection;
	private GridContainer _charsGrid;
	private VBoxContainer _itemsSection;
	private GridContainer _itemsGrid;
	private Panel _statusDot;
	private Label _teamStatusLabel;

	// Right Squad Panel
	private HBoxContainer _charSlotsHBox;
	private HBoxContainer _itemSlotsHBox;
	private PanelContainer _teammateBadgePill;
	private Label _teammateBadgeLabel;
	private PanelContainer _teammateDuoPanel;
	private HBoxContainer _teammatesHBox;
	private Button _lockInBtn;
	private Label _lockBtnLabel;

	// Cached styles from scene / textures
	private StyleBox _styleTabActive;
	private StyleBox _styleTabInactive;
	private StyleBoxEmpty _styleFocusEmpty;
	private StyleBoxTexture _styleHeroUnlocked;
	private StyleBoxTexture _styleHeroEquipped;
	private StyleBoxTexture _styleHeroLocked;
	private StyleBoxTexture _styleHeroEmpty;
	private StyleBoxTexture _styleItemNormal;
	private StyleBoxTexture _styleItemEquipped;
	private StyleBoxTexture _styleSlotUnlockedNormal;
	private StyleBoxTexture _styleSlotUnlockedHighlight;
	private StyleBoxTexture _styleSlotUnlockedHovered;
	private StyleBoxTexture _styleSlotLocked;
	private StyleBoxTexture _styleSlotFilled;

	private PlayerDataManager _data;
	private RealtimeMatchClient _realtime;
	private bool _isOnlinePvp = false;
	private int _onlineReadyCount = 0;
	private int _onlineTotalCount = 2;
	private string _lastSentPrepSignature = string.Empty;
	private PlayMatchType _playType = PlayMatchType.Normal;
	private TeamMode _teamMode = TeamMode.Solo1v1;
	private string _mapId = "map_cho_dau_moi";
	private int _activeLeftTab = 0; // 0: Nhân vật, 1: Vật phẩm

	private readonly int[] _charSlots = new int[TotalCharSlots];
	private readonly string[] _itemSlots = new string[TotalItemSlots];
	private readonly List<Button> _charSlotButtons = new();
	private readonly List<Button> _itemSlotButtons = new();

	// Trạng thái hiệu ứng kéo thả & nảy
	private string _activeDragKind;
	private Control _activeDragSource;
	private string _hoveredSlotKind;
	private int _hoveredSlotIndex = -1;
	private string _justPlacedSlotKind;
	private int _justPlacedSlotIndex = -1;

	private bool _isActive = false;
	private bool _selfLocked = false;
	private bool _othersLocked = false;
	private int _teammateStage = 0; // 0: đang chuẩn bị, 1: 1 tướng, 2: 2 tướng + 1 vật phẩm, 3: đủ & đã khóa
	private float _remainingSeconds = PrepDurationSeconds;
	private float _elapsed = 0f;
	private float _othersLockAt = 4.2f;
	private int _lastUrgentPrepSec = -1;

	public override void _Ready()
	{
		AudioManager.Instance?.PlayBgm("prep");
		_mapBgFallback = GetNodeOrNull<TextureRect>("MapBgFallback");
		_mapBgViewportContainer = GetNodeOrNull<SubViewportContainer>("MapBgViewportContainer");
		_mapBgViewport = GetNodeOrNull<SubViewport>("MapBgViewportContainer/MapBgViewport");

		// Top HUD
		_modeHeaderLabel = GetNodeOrNull<Label>("TopHud/ModeHeaderRibbon/ModeHeaderLabel");
		_timerLabel = GetNodeOrNull<Label>("TopHud/TimerBadge/HBox/TimerLabel");
		_opponentStatusLabel = GetNodeOrNull<Label>("TopHud/OpponentStatusPill/OpponentStatusLabel");

		// Left Drawer
		_tabCharsBtn = GetNodeOrNull<Button>("ContentRoot/LeftColumn/TabsMargin/LeftTabsRow/TabCharsBtn");
		_tabItemsBtn = GetNodeOrNull<Button>("ContentRoot/LeftColumn/TabsMargin/LeftTabsRow/TabItemsBtn");
		_leftDrawerPanel = GetNodeOrNull<PanelContainer>("ContentRoot/LeftColumn/LeftDrawerPanel");
		_drawerScroll = GetNodeOrNull<ScrollContainer>("ContentRoot/LeftColumn/LeftDrawerPanel/DrawerScroll");
		_drawerVBox = GetNodeOrNull<VBoxContainer>("ContentRoot/LeftColumn/LeftDrawerPanel/DrawerScroll/DrawerMargin/DrawerVBox")
			?? GetNodeOrNull<VBoxContainer>("ContentRoot/LeftColumn/LeftDrawerPanel/DrawerScroll/DrawerVBox");
		_charsSection = _drawerVBox?.GetNodeOrNull<VBoxContainer>("CharsSection");
		_charsGrid = _charsSection?.GetNodeOrNull<GridContainer>("CharsGrid");
		_itemsSection = _drawerVBox?.GetNodeOrNull<VBoxContainer>("ItemsSection");
		_itemsGrid = _itemsSection?.GetNodeOrNull<GridContainer>("ItemsGrid");
		_statusDot = GetNodeOrNull<Panel>("ContentRoot/LeftColumn/StatusMargin/StatusRow/StatusPill/HBox/StatusDot");
		_teamStatusLabel = GetNodeOrNull<Label>("ContentRoot/LeftColumn/StatusMargin/StatusRow/StatusPill/HBox/TeamStatusLabel");

		// Right Squad Panel
		_charSlotsHBox = GetNodeOrNull<HBoxContainer>("ContentRoot/RightSquadPanel/SquadVBox/SquadBodyMargin/SquadBodyVBox/CharsTrayPanel/VBox/CharSlotsHBox");
		_itemSlotsHBox = GetNodeOrNull<HBoxContainer>("ContentRoot/RightSquadPanel/SquadVBox/SquadBodyMargin/SquadBodyVBox/ItemsTrayPanel/VBox/ItemSlotsHBox");
		_teammateBadgePill = GetNodeOrNull<PanelContainer>("ContentRoot/RightSquadPanel/SquadVBox/SquadBodyMargin/SquadBodyVBox/TeammateHost/TeammateBadgePill");
		_teammateBadgeLabel = GetNodeOrNull<Label>("ContentRoot/RightSquadPanel/SquadVBox/SquadBodyMargin/SquadBodyVBox/TeammateHost/TeammateBadgePill/TeammateBadgeLabel");
		_teammateDuoPanel = GetNodeOrNull<PanelContainer>("ContentRoot/RightSquadPanel/SquadVBox/SquadBodyMargin/SquadBodyVBox/TeammateHost/TeammateDuoPanel");
		_teammatesHBox = GetNodeOrNull<HBoxContainer>("ContentRoot/RightSquadPanel/SquadVBox/SquadBodyMargin/SquadBodyVBox/TeammateHost/TeammateDuoPanel/TeammatesHBox");
		_lockInBtn = GetNodeOrNull<Button>("ContentRoot/RightSquadPanel/SquadVBox/SquadBodyMargin/SquadBodyVBox/LockBtnCenter/LockInBtn");
		_lockBtnLabel = GetNodeOrNull<Label>("ContentRoot/RightSquadPanel/SquadVBox/SquadBodyMargin/SquadBodyVBox/LockBtnCenter/LockInBtn/BtnHBox/LockBtnLabel");

		InitStyles();

		if (_tabCharsBtn != null)
		{
			AudioManager.SuppressAutoClick(_tabCharsBtn);
			_tabCharsBtn.Pressed += () => SwitchLeftTab(0);
		}
		if (_tabItemsBtn != null)
		{
			AudioManager.SuppressAutoClick(_tabItemsBtn);
			_tabItemsBtn.Pressed += () => SwitchLeftTab(1);
		}
		if (_lockInBtn != null)
		{
			AudioManager.SuppressAutoClick(_lockInBtn);
			_lockInBtn.Pressed += OnLockInPressed;
		}

		// Cho phép kéo thẻ từ ô đội hình bên phải trả lại kho bên trái để gỡ ra
		AttachWarehouseDropTarget(_leftDrawerPanel);
		AttachWarehouseDropTarget(_drawerScroll);
		AttachWarehouseDropTarget(_drawerVBox);
		AttachWarehouseDropTarget(_charsSection);
		AttachWarehouseDropTarget(_itemsSection);

		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		_realtime = RealtimeMatchClient.Instance ?? GetNodeOrNull<RealtimeMatchClient>("/root/RealtimeMatchClient");
		_isOnlinePvp = _realtime != null && _realtime.IsInOnlinePvpMatch;

		if (_isOnlinePvp)
		{
			_playType = _realtime.ActivePlayType;
			_teamMode = _realtime.ActiveTeamMode;
			_mapId = GameCatalog.ResolveMapForMode(_realtime.ActiveMapId, _teamMode, _playType).Id;
			_realtime.BattlePrepSelectionReceived += OnRealtimePrepSelectionReceived;
			_realtime.BattleLoadoutProgress += OnRealtimeLoadoutProgress;
			_realtime.BattleStarted += OnRealtimeBattleStarted;
			_realtime.BattleRejoinReceived += OnRealtimeBattleRejoinDuringPrep;
			_realtime.BattleEnded += OnRealtimeBattleEndedDuringPrep;
		}
		else if (_data != null)
		{
			_playType = _data.SelectedPlayType;
			_teamMode = _data.SelectedTeamMode;
			_mapId = GameCatalog.ResolveMapForMode(_data.SelectedMapId, _teamMode, _playType).Id;
		}

		SetupMapBackground();
		InitializePrep();
		SwitchLeftTab(0);
		MobileUiHelper.ConfigureMobileBackNavigation(this);
		MobileUiHelper.AttachElasticOverscroll(_drawerScroll);
		UIButtonHelper.AttachBounceEffect(_lockInBtn, 0.96f);

		var topHud = GetNodeOrNull<Control>("TopHud");
		var modeHeaderRibbon = GetNodeOrNull<PanelContainer>("TopHud/ModeHeaderRibbon");
		var opponentStatusPill = GetNodeOrNull<Control>("TopHud/OpponentStatusPill");
		var contentRoot = GetNodeOrNull<Control>("ContentRoot");
		StyleBoxTexture modeRibbonStyleClone = null;
		float baseRibbonMarginLeft = 40f;
		if (modeHeaderRibbon != null && modeHeaderRibbon.GetThemeStylebox("panel") is StyleBoxTexture rawRibbonStyle)
		{
			modeRibbonStyleClone = (StyleBoxTexture)rawRibbonStyle.Duplicate();
			baseRibbonMarginLeft = modeRibbonStyleClone.ContentMarginLeft;
			modeHeaderRibbon.AddThemeStyleboxOverride("panel", modeRibbonStyleClone);
		}
		void ApplyPrepSafeArea()
		{
			if (!IsInsideTree()) return;
			Vector4 safe = MarketMobile.Utils.MobileUiHelper.GetSafeAreaMargins(this);
			float hudLeft = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 18f, extraGap: 6f, maxExtra: 76f);
			float hudRight = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 18f, extraGap: 6f, maxExtra: 76f);
			if (IsInstanceValid(topHud))
			{
				// Giữ TopHud phủ FullWidth để dải ModeHeaderRibbon áp sát mép màn hình (không hở nền chạy dưới camera)
				topHud.OffsetLeft = 0f;
				topHud.OffsetRight = 0f;
			}
			if (IsInstanceValid(modeHeaderRibbon))
			{
				modeHeaderRibbon.OffsetLeft = -8f;
				modeHeaderRibbon.OffsetRight = 678f + hudLeft;
				if (modeRibbonStyleClone != null)
				{
					modeRibbonStyleClone.ContentMarginLeft = baseRibbonMarginLeft + hudLeft;
				}
			}
			if (IsInstanceValid(opponentStatusPill))
			{
				opponentStatusPill.OffsetLeft = -456f - hudRight;
				opponentStatusPill.OffsetRight = -36f - hudRight;
			}
			float contentLeft = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 36f, extraGap: 6f, maxExtra: 76f);
			float contentRight = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 36f, extraGap: 6f, maxExtra: 76f);
			float contentBottom = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.W, builtInMargin: 16f, extraGap: 4f, maxExtra: 28f);
			if (IsInstanceValid(contentRoot))
			{
				contentRoot.OffsetLeft = 36f + contentLeft;
				contentRoot.OffsetRight = -(36f + contentRight);
				contentRoot.OffsetBottom = -(20f + contentBottom);
			}
		}
		ApplyPrepSafeArea();
		MarketMobile.Utils.MobileUiHelper.WatchSafeArea(this, ApplyPrepSafeArea);
	}

	private void InitStyles()
	{
		// Tab dạng thẻ hồ sơ vát cạnh (đồng bộ Túi đồ) thay cho hình chữ nhật đơn giản
		_styleTabActive = MakeTabStyle(TexTabActive, contentTop: 15f, expandTop: 0f);
		_styleTabInactive = MakeTabStyle(TexTabInactive, contentTop: 16f, expandTop: -6f);
		_styleFocusEmpty = new StyleBoxEmpty();

		// Thẻ nhân vật / vật phẩm dùng chung 1 hệ khung ô với Túi đồ để đồng bộ hình ảnh
		_styleHeroUnlocked = MakeNineSlice(TexInvSlotNormal, 20, 20, 20, 20, Colors.White);
		_styleHeroEquipped = MakeNineSlice(TexInvSlotSelected, 20, 20, 20, 20, Colors.White);
		_styleHeroLocked = MakeNineSlice(TexInvSlotNormal, 20, 20, 20, 20, new Color(0.62f, 0.66f, 0.66f, 1f));
		_styleHeroEmpty = MakeNineSlice(TexInvSlotNormal, 20, 20, 20, 20, new Color(1f, 1f, 1f, 0.38f));

		_styleItemNormal = MakeNineSlice(TexInvSlotNormal, 20, 20, 20, 20, Colors.White);
		_styleItemEquipped = MakeNineSlice(TexInvSlotSelected, 20, 20, 20, 20, Colors.White);

		_styleSlotUnlockedNormal = MakeNineSlice(TexInvSlotNormal, 20, 20, 20, 20, Colors.White);
		_styleSlotUnlockedHighlight = MakeNineSlice(TexInvSlotNormal, 20, 20, 20, 20, new Color(1.10f, 1.18f, 1.10f, 1f));
		_styleSlotUnlockedHovered = MakeNineSlice(TexInvSlotSelected, 20, 20, 20, 20, new Color(1.08f, 1.04f, 0.94f, 1f));
		_styleSlotLocked = MakeNineSlice(TexInvSlotNormal, 20, 20, 20, 20, new Color(0.50f, 0.55f, 0.56f, 0.86f));
		_styleSlotFilled = MakeNineSlice(TexInvSlotSelected, 20, 20, 20, 20, Colors.White);
	}

	private static StyleBoxTexture MakeTabStyle(Texture2D tex, float contentTop, float expandTop) => new()
	{
		Texture = tex,
		TextureMarginLeft = 26,
		TextureMarginTop = 14,
		TextureMarginRight = 26,
		TextureMarginBottom = 8,
		ContentMarginLeft = 36,
		ContentMarginRight = 36,
		ContentMarginTop = contentTop,
		ContentMarginBottom = 6,
		ExpandMarginTop = expandTop,
		ExpandMarginBottom = 6
	};

	private static StyleBoxTexture MakeNineSlice(Texture2D tex, float left, float top, float right, float bottom, Color modulate) => new()
	{
		Texture = tex,
		TextureMarginLeft = left,
		TextureMarginTop = top,
		TextureMarginRight = right,
		TextureMarginBottom = bottom,
		ModulateColor = modulate
	};

	private void SwitchLeftTab(int tabIndex)
	{
		if (_activeLeftTab != tabIndex && IsInsideTree())
		{
			MobileUiHelper.HapticLight();
			AudioManager.Instance?.PlayTabSwitchSfx();
		}
		_activeLeftTab = tabIndex;
		ApplyLeftTabVisual(_tabCharsBtn, tabIndex == 0);
		ApplyLeftTabVisual(_tabItemsBtn, tabIndex == 1);

		if (_charsSection != null) _charsSection.Visible = tabIndex == 0;
		if (_itemsSection != null) _itemsSection.Visible = tabIndex == 1;

		if (_drawerScroll != null)
		{
			_drawerScroll.ScrollVertical = 0;
		}
	}

	private void ApplyLeftTabVisual(Button btn, bool active)
	{
		if (btn == null) return;
		var style = active ? _styleTabActive : _styleTabInactive;
		if (style != null)
		{
			btn.AddThemeStyleboxOverride("normal", style);
			btn.AddThemeStyleboxOverride("hover", style);
			btn.AddThemeStyleboxOverride("pressed", _styleTabActive ?? style);
			btn.AddThemeStyleboxOverride("focus", _styleFocusEmpty);
		}
		btn.AddThemeColorOverride("font_color", active ? Colors.White : new Color(0.92f, 0.96f, 0.96f, 0.96f));
		btn.AddThemeColorOverride("font_hover_color", Colors.White);
		btn.AddThemeColorOverride("font_outline_color", active
			? new Color(0.32f, 0.15f, 0.02f, 0.92f)
			: new Color(0.04f, 0.16f, 0.18f, 0.90f));
	}

	public override void _ExitTree()
	{
		if (_realtime != null)
		{
			_realtime.BattlePrepSelectionReceived -= OnRealtimePrepSelectionReceived;
			_realtime.BattleLoadoutProgress -= OnRealtimeLoadoutProgress;
			_realtime.BattleStarted -= OnRealtimeBattleStarted;
			_realtime.BattleRejoinReceived -= OnRealtimeBattleRejoinDuringPrep;
			_realtime.BattleEnded -= OnRealtimeBattleEndedDuringPrep;
		}
	}
	public override void _Notification(int what)
	{
		if (what == NotificationDragEnd)
		{
			EndActiveDragVisuals();
		}
		else if (what == (int)NotificationWMGoBackRequest && IsInsideTree() && MobileUiHelper.TryConsumeBackRequest())
		{
			if (MobileUiHelper.TryDismissTopGlobalOverlay(this)) return;
			MobileUiHelper.HapticLight();
			ShowPrepToast("Đang chuẩn bị vào trận — chọn đội hình rồi bấm Khóa chọn!");
		}
	}

	private void ShowPrepToast(string message)
	{
		MobileUiHelper.ShowCenterToast(this, message, 1.95f);
	}

	public override void _Process(double delta)
	{
		if (!_isActive) return;

		float dt = (float)delta;
		_elapsed += dt;
		_remainingSeconds = Mathf.Max(0f, _remainingSeconds - dt);

		if (_timerLabel != null)
		{
			int sec = Mathf.CeilToInt(_remainingSeconds);
			_timerLabel.Text = $"{sec}s";
			_timerLabel.AddThemeColorOverride("font_color", sec <= 10
				? new Color(1f, 0.38f, 0.34f, 1f)
				: new Color(1f, 0.84f, 0.28f, 1f));
			if (sec <= 5 && sec > 0 && sec != _lastUrgentPrepSec && !_selfLocked)
			{
				AudioManager.Instance?.PlaySfx("tick", -10f, 0f);
				_lastUrgentPrepSec = sec;
				MobileUiHelper.HapticLight();
				_timerLabel.PivotOffset = _timerLabel.Size * 0.5f;
				_timerLabel.Scale = new Vector2(1.18f, 1.18f);
				var tw = _timerLabel.CreateTween();
				tw.TweenProperty(_timerLabel, "scale", Vector2.One, 0.22f)
					.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			}
		}

		if (_isOnlinePvp)
		{
			if (_remainingSeconds <= 0f && !_selfLocked)
			{
				OnLockInPressed();
			}
			return;
		}

		int nextStage = _elapsed >= _othersLockAt ? 3 : (_elapsed >= 2.4f ? 2 : (_elapsed >= 1.1f ? 1 : 0));
		if (nextStage != _teammateStage)
		{
			_teammateStage = nextStage;
			if (_teammateStage >= 3) _othersLocked = true;
			RebuildTeammatesPanel();
			UpdateTeamStatusLabel();
		}

		if (_selfLocked && _othersLocked)
		{
			LaunchMatch();
			return;
		}

		if (_remainingSeconds <= 0f)
		{
			// Hết 60s chưa chọn nhân vật nào -> tự động chọn tướng gần nhất của tài khoản
			if (!HasAnySelectedCharacter())
			{
				_charSlots[0] = GetFallbackAccountCharacterIndex();
			}
			_selfLocked = true;
			LaunchMatch();
		}
	}

	private void SetupMapBackground()
	{
		var map = GameCatalog.FindMap(_mapId);
		if (_mapBgFallback != null && map != null && !string.IsNullOrEmpty(map.TexturePath))
		{
			var fallbackTex = GD.Load<Texture2D>(map.TexturePath);
			if (fallbackTex != null) _mapBgFallback.Texture = fallbackTex;
			_mapBgFallback.Modulate = map.BannerTint;
		}

		// Trên Android/mobile bỏ qua SubViewport map thật để tránh giật khung hình & tốn RAM; dùng ảnh nền banner nhẹ
		string previewScenePath = GameCatalog.GetScenePathForMode(_mapId, _teamMode);
		if (MarketMobile.Utils.MobileUiHelper.IsMobilePlatform
			|| _mapBgViewport == null
			|| map == null
			|| string.IsNullOrEmpty(previewScenePath))
		{
			if (_mapBgViewportContainer != null) _mapBgViewportContainer.Visible = false;
			if (_mapBgFallback != null) _mapBgFallback.Visible = true;
			return;
		}

		var packedMap = GD.Load<PackedScene>(previewScenePath);
		if (packedMap == null)
		{
			if (_mapBgViewportContainer != null) _mapBgViewportContainer.Visible = false;
			return;
		}

		var mapInstance = packedMap.Instantiate();
		if (mapInstance == null)
		{
			if (_mapBgViewportContainer != null) _mapBgViewportContainer.Visible = false;
			return;
		}

		// Cấu hình camera bản đồ nền căn giữa map và tắt input kéo camera
		ConfigureBackgroundPreviewCamera(mapInstance);
		_mapBgViewport.AddChild(mapInstance);
		if (_mapBgViewportContainer != null)
		{
			_mapBgViewportContainer.Modulate = map.BannerTint;
			_mapBgViewportContainer.Visible = true;
		}
		if (_mapBgFallback != null) _mapBgFallback.Visible = false;
	}

	private static void ConfigureBackgroundPreviewCamera(Node root)
	{
		if (root is BattleCamera cam)
		{
			cam.StartFocus = BattleCamera.InitialFocusMode.MapCenter;
			cam.Ready += () =>
			{
				cam.SetProcessUnhandledInput(false);
				cam.SetProcess(false);
			};
		}

		foreach (Node child in root.GetChildren())
		{
			ConfigureBackgroundPreviewCamera(child);
		}
	}

	private void InitializePrep()
	{
		for (int i = 0; i < _charSlots.Length; i++) _charSlots[i] = -1;
		for (int i = 0; i < _itemSlots.Length; i++) _itemSlots[i] = null;

		float initialPrepSec = _isOnlinePvp && _realtime != null
			? Mathf.Max(10f, _realtime.ActivePrepTimeoutSeconds)
			: PrepDurationSeconds;
		_remainingSeconds = initialPrepSec;
		_elapsed = 0f;
		_selfLocked = _isOnlinePvp && _realtime != null && !string.IsNullOrEmpty(_realtime.SelfPlayerId) && _realtime.ActiveReadyPlayerIds.Contains(_realtime.SelfPlayerId);
		_othersLocked = false;
		_teammateStage = 0;
		_lastSentPrepSignature = string.Empty;
		_onlineReadyCount = _isOnlinePvp && _realtime != null ? _realtime.ActiveReadyPlayerIds.Count : 0;
		_onlineTotalCount = _isOnlinePvp && _realtime != null && _realtime.ActivePlayers.Count > 0
			? _realtime.ActivePlayers.Count
			: (_teamMode == TeamMode.Duo2v2 ? 4 : 2);
		_othersLockAt = _playType == PlayMatchType.Bot ? 2.6f : 4.2f;
		_isActive = true;
		if (_selfLocked)
		{
			if (_lockInBtn != null) _lockInBtn.Disabled = true;
			if (_lockBtnLabel != null) _lockBtnLabel.Text = "ĐÃ KHÓA";
		}

		var map = GameCatalog.FindMap(_mapId);
		if (_modeHeaderLabel != null)
		{
			_modeHeaderLabel.Text = $"Chuẩn bị · {GameCatalog.GetPlayTypeShortLabel(_playType)} · {GameCatalog.GetTeamModeLabel(_teamMode)} · {map?.Name}";
		}
		if (_timerLabel != null)
		{
			_timerLabel.Text = $"{Mathf.CeilToInt(initialPrepSec)}s";
			_timerLabel.AddThemeColorOverride("font_color", new Color(1f, 0.84f, 0.28f, 1f));
		}

		RefreshAllPrepVisuals();
		RebuildTeammatesPanel();
		UpdateTeamStatusLabel();
	}

	private int GetFallbackAccountCharacterIndex()
	{
		if (_data == null || _data.Characters == null || _data.Characters.Length == 0) return 0;
		int idx = _data.SelectedCharacterIndex;
		if (idx >= 0 && idx < _data.Characters.Length && _data.Characters[idx].IsUnlocked) return idx;
		return 0;
	}

	private bool HasAnySelectedCharacter()
	{
		for (int i = 0; i < _charSlots.Length; i++)
		{
			if (_charSlots[i] >= 0) return true;
		}
		return false;
	}

	private bool IsCharacterInAnySlot(int charIndex)
	{
		for (int i = 0; i < _charSlots.Length; i++)
		{
			if (_charSlots[i] == charIndex) return true;
		}
		return false;
	}

	private bool IsItemInAnySlot(string itemId)
	{
		for (int i = 0; i < _itemSlots.Length; i++)
		{
			if (_itemSlots[i] == itemId) return true;
		}
		return false;
	}

	private void RebuildCharSlots()
	{
		_charSlotButtons.Clear();
		if (_charSlotsHBox == null) return;
		foreach (Node child in _charSlotsHBox.GetChildren()) child.QueueFree();

		var chars = _data?.Characters ?? PlayerDataManager.CreateDefaultCharacters();
		for (int i = 0; i < TotalCharSlots; i++)
		{
			int slotIdx = i;
			bool isLockedSlot = !IsCharSlotUnlocked(i);
			int assignedChar = !isLockedSlot ? _charSlots[slotIdx] : -1;

			var slotBtn = new Button
			{
				CustomMinimumSize = new Vector2(SquadSlotSize, SquadSlotSize),
				SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				FocusMode = FocusModeEnum.None,
				Disabled = !isLockedSlot && _selfLocked,
				MouseDefaultCursorShape = (isLockedSlot || assignedChar >= 0) ? CursorShape.PointingHand : CursorShape.Arrow
			};
			ApplySlotStyle(slotBtn, assignedChar >= 0, isLockedSlot, highlighted: false, hovered: false);

			if (!isLockedSlot && !_selfLocked)
			{
				slotBtn.SetDragForwarding(
					Callable.From<Vector2, Variant>(_ => StartSlotCharDrag(slotBtn, slotIdx)),
					Callable.From<Vector2, Variant, bool>((_, data) => CheckCanDropOnSlot("char", slotIdx, data)),
					Callable.From<Vector2, Variant>((_, data) => OnCharDroppedToSlot(slotIdx, data))
				);
				slotBtn.MouseExited += () => ClearHoveredSlot("char", slotIdx);
			}

			if (isLockedSlot)
			{
				AddCenteredLockIcon(slotBtn, 38, 44);
				int reqSlotNo = slotIdx + 1;
				AttachLockedSlotQuestHandlers(slotBtn, isCharSlot: true, slotNumber: reqSlotNo);
			}
			else if (assignedChar >= 0 && assignedChar < chars.Length)
			{
				var ch = chars[assignedChar];
				var portraitTex = CharacterVisualCatalog.GetPortraitTexture(ch.Id) ?? TexAvatar;
				BuildSquadSlotContent(slotBtn, portraitTex, CharacterVisualCatalog.GetEffectiveTint(ch));
				MobileUiHelper.AttachHoldTooltip(
					slotBtn,
					$"{ch.Name} (Lv.{Mathf.Max(1, ch.UpgradeLevel)})",
					$"Vai trò: {ch.Role}\nCông: {ch.Damage} · Máu: {ch.Health} · Giáp: {ch.Defense}%\nChi phí: {ch.RedRadishCost} CCĐ{(ch.WhiteRadishCost > 0 ? $" + {ch.WhiteRadishCost} CCT" : "")} · Hồi: {ch.DeployCooldownSeconds:0.#}s");

				slotBtn.Pressed += () =>
				{
					if (_selfLocked || MobileUiHelper.WasHoldTooltipTriggeredRecently()) return;
					MobileUiHelper.HapticLight();
					_charSlots[slotIdx] = -1;
					RefreshAllPrepVisuals();
				};
			}
			else
			{
				AddEmptySlotPlusBadge(slotBtn);
			}

			_charSlotsHBox.AddChild(slotBtn);
			_charSlotButtons.Add(slotBtn);

			if (_justPlacedSlotKind == "char" && _justPlacedSlotIndex == slotIdx)
			{
				PlaySlotSnapBounce(slotBtn);
			}
		}
	}

	private void RebuildItemSlots()
	{
		_itemSlotButtons.Clear();
		if (_itemSlotsHBox == null) return;
		foreach (Node child in _itemSlotsHBox.GetChildren()) child.QueueFree();

		for (int i = 0; i < TotalItemSlots; i++)
		{
			int slotIdx = i;
			bool isLockedSlot = !IsItemSlotUnlocked(i);
			string assignedItemId = !isLockedSlot ? _itemSlots[slotIdx] : null;
			var meta = !string.IsNullOrEmpty(assignedItemId) ? GameCatalog.FindConsumable(assignedItemId) : null;

			var slotBtn = new Button
			{
				CustomMinimumSize = new Vector2(SquadSlotSize, SquadSlotSize),
				SizeFlagsHorizontal = SizeFlags.ShrinkBegin,
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				FocusMode = FocusModeEnum.None,
				Disabled = !isLockedSlot && _selfLocked,
				MouseDefaultCursorShape = (isLockedSlot || meta != null) ? CursorShape.PointingHand : CursorShape.Arrow
			};
			ApplySlotStyle(slotBtn, meta != null, isLockedSlot, highlighted: false, hovered: false);

			if (!isLockedSlot && !_selfLocked)
			{
				slotBtn.SetDragForwarding(
					Callable.From<Vector2, Variant>(_ => StartSlotItemDrag(slotBtn, slotIdx)),
					Callable.From<Vector2, Variant, bool>((_, data) => CheckCanDropOnSlot("item", slotIdx, data)),
					Callable.From<Vector2, Variant>((_, data) => OnItemDroppedToSlot(slotIdx, data))
				);
				slotBtn.MouseExited += () => ClearHoveredSlot("item", slotIdx);
			}

			if (isLockedSlot)
			{
				AddCenteredLockIcon(slotBtn, 38, 44);
				int reqSlotNo = slotIdx + 1;
				AttachLockedSlotQuestHandlers(slotBtn, isCharSlot: false, slotNumber: reqSlotNo);
			}
			else if (meta != null)
			{
				Texture2D tex = !string.IsNullOrEmpty(meta.IconPath) ? RemoteAssetCache.LoadTexture(meta.IconPath) : null;
				BuildSquadSlotContent(slotBtn, tex, meta.IconTint, isCharacter: false);
				int qtyOwned = _data != null ? _data.GetItemQuantity(meta.Id) : 0;
				MobileUiHelper.AttachHoldTooltip(
					slotBtn,
					$"{meta.Name} ({meta.Tag})",
					$"{meta.Summary}\n{meta.Description}\nTrong túi: x{qtyOwned}");

				slotBtn.Pressed += () =>
				{
					if (_selfLocked || MobileUiHelper.WasHoldTooltipTriggeredRecently()) return;
					MobileUiHelper.HapticLight();
					_itemSlots[slotIdx] = null;
					RefreshAllPrepVisuals();
				};
			}
			else
			{
				AddEmptySlotPlusBadge(slotBtn);
			}

			_itemSlotsHBox.AddChild(slotBtn);
			_itemSlotButtons.Add(slotBtn);

			if (_justPlacedSlotKind == "item" && _justPlacedSlotIndex == slotIdx)
			{
				PlaySlotSnapBounce(slotBtn);
			}
		}
	}

	private void BuildSquadSlotContent(Button slotBtn, Texture2D iconTex, Color tint, bool isCharacter = true)
	{
		if (iconTex == null) return;
		if (isCharacter)
		{
			// Chân dung tràn viền, bo góc khớp khung vàng — không còn viền trống 2 bên
			AddClippedPortrait(slotBtn, iconTex, tint, inset: 11f, radius: 10, covered: true);
		}
		else
		{
			var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
			margin.SetAnchorsPreset(LayoutPreset.FullRect);
			margin.AddThemeConstantOverride("margin_left", 18);
			margin.AddThemeConstantOverride("margin_top", 18);
			margin.AddThemeConstantOverride("margin_right", 18);
			margin.AddThemeConstantOverride("margin_bottom", 18);
			slotBtn.AddChild(margin);
			margin.AddChild(new TextureRect
			{
				Texture = iconTex,
				Modulate = tint,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			});
		}
	}

	/// <summary>
	/// Ảnh chân dung được cắt theo khung bo góc (clip_children) để lấp kín ô, không hở mép.
	/// </summary>
	private static Panel AddClippedPortrait(Control host, Texture2D tex, Color tint, float inset, int radius, bool covered)
	{
		var mask = new Panel
		{
			MouseFilter = MouseFilterEnum.Ignore,
			ClipChildren = ClipChildrenMode.Only
		};
		mask.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = Colors.White,
			CornerRadiusTopLeft = radius,
			CornerRadiusTopRight = radius,
			CornerRadiusBottomLeft = radius,
			CornerRadiusBottomRight = radius,
			AntiAliasing = true
		});
		mask.SetAnchorsPreset(LayoutPreset.FullRect);
		mask.OffsetLeft = inset;
		mask.OffsetTop = inset;
		mask.OffsetRight = -inset;
		mask.OffsetBottom = -inset;
		host.AddChild(mask);

		var img = new TextureRect
		{
			Texture = tex,
			Modulate = tint,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = covered ? TextureRect.StretchModeEnum.KeepAspectCovered : TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		img.SetAnchorsPreset(LayoutPreset.FullRect);
		mask.AddChild(img);
		return mask;
	}

	/// <summary>Dải tên mờ dần từ dưới lên, đặt chữ trực tiếp lên ảnh thay cho khung viền cứng.</summary>
	private static void AddBottomNameScrim(Control mask, string title, bool dim, int fontSize = 22)
	{
		var grad = new Gradient();
		grad.SetColor(0, new Color(0.02f, 0.06f, 0.07f, 0f));
		grad.SetColor(1, new Color(0.02f, 0.06f, 0.07f, 0.86f));
		var gradTex = new GradientTexture2D
		{
			Gradient = grad,
			FillFrom = new Vector2(0.5f, 0f),
			FillTo = new Vector2(0.5f, 1f),
			Width = 8,
			Height = 64
		};
		var scrim = new TextureRect
		{
			Texture = gradTex,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Ignore
		};
		scrim.SetAnchorsPreset(LayoutPreset.BottomWide);
		scrim.OffsetTop = -66f;
		mask.AddChild(scrim);

		int fitSize = title != null && title.Length >= 16
			? Mathf.Min(fontSize, 16)
			: (title != null && title.Length >= 14 ? Mathf.Min(fontSize, 18) : Mathf.Min(fontSize, 20));
		var nameLbl = MakeOutlinedLabel(
			title,
			dim ? new Color(0.86f, 0.88f, 0.88f, 0.92f) : new Color(1f, 0.97f, 0.88f, 1f),
			fitSize,
			expandFill: false,
			clip: true);
		nameLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
		nameLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.06f, 0.07f, 0.92f));
		nameLbl.SetAnchorsPreset(LayoutPreset.BottomWide);
		nameLbl.OffsetLeft = 8f;
		nameLbl.OffsetRight = -8f;
		nameLbl.OffsetTop = -38f;
		nameLbl.OffsetBottom = -8f;
		mask.AddChild(nameLbl);
	}

	private static void AddCornerIcon(Control host, Texture2D tex, float size, float inset)
	{
		if (tex == null) return;
		var icon = new TextureRect
		{
			Texture = tex,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		icon.SetAnchorsPreset(LayoutPreset.TopRight);
		icon.OffsetLeft = -inset - size;
		icon.OffsetTop = inset;
		icon.OffsetRight = -inset;
		icon.OffsetBottom = inset + size;
		host.AddChild(icon);
	}

	private static void AddEmptySlotPlusBadge(Control host)
	{
		if (TexBadgePlusGold == null) return;
		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(LayoutPreset.FullRect);
		host.AddChild(center);

		center.AddChild(new TextureRect
		{
			Texture = TexBadgePlusGold,
			Modulate = new Color(1f, 1f, 1f, 0.70f),
			CustomMinimumSize = new Vector2(40, 40),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		});
	}

	private static void AddCenteredLockIcon(Control host, float width, float height, Color? tint = null)
	{
		if (TexLockSilver == null) return;
		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(LayoutPreset.FullRect);
		host.AddChild(center);

		center.AddChild(new TextureRect
		{
			Texture = TexLockSilver,
			Modulate = tint ?? new Color(0.92f, 0.96f, 0.98f, 0.88f),
			CustomMinimumSize = new Vector2(width, height),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		});
	}

	private void RebuildWarehouseCharacters()
	{
		if (_charsGrid == null) return;
		foreach (Node child in _charsGrid.GetChildren()) child.QueueFree();

		var chars = _data?.Characters ?? PlayerDataManager.CreateDefaultCharacters();
		for (int i = 0; i < chars.Length; i++)
		{
			int idx = i;
			var ch = chars[i];
			bool equipped = IsCharacterInAnySlot(idx);
			bool usable = ch.IsUnlocked && !equipped && !_selfLocked;

			var card = new Button
			{
				CustomMinimumSize = new Vector2(0, WarehouseHeroCardHeight),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				FocusMode = FocusModeEnum.None,
				Disabled = !ch.IsUnlocked || _selfLocked,
				MouseDefaultCursorShape = usable ? CursorShape.PointingHand : CursorShape.Arrow
			};
			ApplyHeroCardStyle(card, equipped, !ch.IsUnlocked);

			var cardPortrait = CharacterVisualCatalog.GetPortraitTexture(ch.Id) ?? TexAvatar;
			var cardTint = CharacterVisualCatalog.GetEffectiveTint(ch);
			card.SetDragForwarding(
				usable
					? Callable.From<Vector2, Variant>(_ => BeginCardDrag(
						card, "char", idx, string.Empty, -1,
						cardPortrait, cardTint, ch.Name, isCharacter: true))
					: Callable.From<Vector2, Variant>(_ => default),
				Callable.From<Vector2, Variant, bool>((_, data) => CanDropBackToWarehouse(data)),
				Callable.From<Vector2, Variant>((_, data) => OnDropBackToWarehouse(data))
			);

			BuildHeroCardContent(card, cardPortrait, cardTint, ch.Name, equipped, !ch.IsUnlocked);
			MobileUiHelper.AttachHoldTooltip(
				card,
				$"{ch.Name} (Lv.{Mathf.Max(1, ch.UpgradeLevel)})",
				$"Vai trò: {ch.Role}\nCông: {ch.Damage} · Máu: {ch.Health} · Giáp: {ch.Defense}%\nChi phí: {ch.RedRadishCost} CCĐ{(ch.WhiteRadishCost > 0 ? $" + {ch.WhiteRadishCost} CCT" : "")} · Hồi: {ch.DeployCooldownSeconds:0.#}s" + (ch.IsUnlocked ? "" : "\n(Chưa sở hữu — mua tại Cửa hàng)"));

			card.Pressed += () =>
			{
				if (_selfLocked || !ch.IsUnlocked || MobileUiHelper.WasScrollDraggedRecently || MobileUiHelper.WasHoldTooltipTriggeredRecently()) return;
				MobileUiHelper.HapticLight();
				if (IsCharacterInAnySlot(idx))
				{
					RemoveCharFromSlots(idx);
				}
				else
				{
					int placed = PlaceCharInFirstEmptySlot(idx);
					if (placed >= 0) MarkJustPlaced("char", placed);
					else ShowPrepToast($"Đã đầy {GetUnlockedCharSlotCount()} ô nhân vật — chạm vào ô bên phải để đổi!");
				}
				RefreshAllPrepVisuals();
			};

			_charsGrid.AddChild(card);
		}

		// Không hiển thị 2 ô trống khóa thừa bên trái lưới nhân vật để gọn gàng, chỉ hiện đúng số nhân vật hiện có.
	}

	private void AttachLockedSlotQuestHandlers(Button slotBtn, bool isCharSlot, int slotNumber)
	{
		if (slotBtn == null) return;
		string title;
		string desc;
		if (isCharSlot && slotNumber == 4)
		{
			int curLv = _data?.PlayerLevel ?? 1;
			int curWins = _data?.TotalWins ?? 0;
			title = "Mở khóa Ô Nhân Vật 4";
			desc = $"Đạt Cấp tài khoản 15 hoặc thắng 10 trận để mở ô ra trận thứ 4.\n\nTiến độ hiện tại:\n- Cấp tài khoản: {curLv}/15\n- Trận thắng: {curWins}/10";
		}
		else if (isCharSlot)
		{
			int curWins = _data?.TotalWins ?? 0;
			int rankIdx = _data?.CurrentSeasonRankIndex ?? 0;
			string rankName = GameCatalog.GetRankTier(rankIdx).Name;
			title = $"Mở khóa Ô Nhân Vật {slotNumber}";
			desc = $"Đạt hạng Ngọc Bích hoặc thắng 25 trận để mở ô ra trận thứ {slotNumber}.\n\nTiến độ hiện tại:\n- Hạng hiện tại: {rankName} / Ngọc Bích\n- Trận thắng: {curWins}/25";
		}
		else
		{
			int curLv = _data?.PlayerLevel ?? 1;
			int ownedChars = 0;
			if (_data?.Characters != null)
			{
				for (int cIdx = 0; cIdx < _data.Characters.Length; cIdx++)
				{
					if (_data.Characters[cIdx] != null && _data.Characters[cIdx].IsUnlocked) ownedChars++;
				}
			}
			title = $"Mở khóa Ô Vật Phẩm {slotNumber}";
			desc = $"Đạt Cấp tài khoản 12 hoặc sở hữu 4 nhân vật để mở ô vật phẩm thứ {slotNumber}.\n\nTiến độ hiện tại:\n- Cấp tài khoản: {curLv}/12\n- Nhân vật sở hữu: {ownedChars}/4";
		}

		slotBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			ShowLockedSlotQuestModal(title, desc);
		};
		MobileUiHelper.AttachHoldTooltip(slotBtn, title, desc);
	}

	private void ShowLockedSlotQuestModal(string title, string description)
	{
		MobileUiHelper.ShowConfirmDialog(
			this,
			title,
			description,
			"Đã hiểu",
			() => { },
			cancelText: string.Empty,
			icon: TexLockGold);
	}

	private void RebuildWarehouseItems()
	{
		if (_itemsGrid == null) return;
		foreach (Node child in _itemsGrid.GetChildren()) child.QueueFree();

		int visibleItems = 0;
		foreach (var item in GameCatalog.Consumables)
		{
			if (item.Id == PlayerDataManager.RenameCardItemId) continue;

			string itemId = item.Id;
			int owned = _data != null ? _data.GetItemQuantity(itemId) : 0;
			bool equipped = IsItemInAnySlot(itemId);
			// Chỉ hiển thị các vật phẩm người chơi thực sự sở hữu trong túi đồ (hoặc đang gắn sẵn trong đội hình)
			if (owned <= 0 && !equipped) continue;
			visibleItems++;

			bool usable = !equipped && !_selfLocked;
			Texture2D tex = !string.IsNullOrEmpty(item.IconPath) ? RemoteAssetCache.LoadTexture(item.IconPath) : null;

			var card = new Button
			{
				CustomMinimumSize = new Vector2(0, WarehouseItemCardHeight),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				FocusMode = FocusModeEnum.None,
				Disabled = _selfLocked,
				MouseDefaultCursorShape = usable ? CursorShape.PointingHand : CursorShape.Arrow
			};
			ApplyItemCardStyle(card, equipped);

			card.SetDragForwarding(
				usable
					? Callable.From<Vector2, Variant>(_ => BeginCardDrag(
						card, "item", -1, itemId, -1,
						tex, item.IconTint, item.Name, isCharacter: false))
					: Callable.From<Vector2, Variant>(_ => default),
				Callable.From<Vector2, Variant, bool>((_, data) => CanDropBackToWarehouse(data)),
				Callable.From<Vector2, Variant>((_, data) => OnDropBackToWarehouse(data))
			);

			string qtyBadge = owned > 0 ? $"x{owned}" : null;
			BuildItemCardContent(card, tex, item.IconTint, item.Name, qtyBadge, equipped);
			MobileUiHelper.AttachHoldTooltip(
				card,
				$"{item.Name} ({item.Tag})",
				$"{item.Summary}\n{item.Description}\nHiện có trong túi: x{owned}");

			card.Pressed += () =>
			{
				if (_selfLocked || MobileUiHelper.WasScrollDraggedRecently || MobileUiHelper.WasHoldTooltipTriggeredRecently()) return;
				MobileUiHelper.HapticLight();
				if (IsItemInAnySlot(itemId))
				{
					RemoveItemFromSlots(itemId);
				}
				else
				{
					int placed = PlaceItemInFirstEmptySlot(itemId);
					if (placed >= 0) MarkJustPlaced("item", placed);
					else ShowPrepToast($"Đã đầy {GetUnlockedItemSlotCount()} ô vật phẩm — chạm vào ô bên phải để đổi!");
				}
				RefreshAllPrepVisuals();
			};

			_itemsGrid.AddChild(card);
		}

		if (visibleItems == 0)
		{
			// Dùng 1 cột toàn chiều rộng để thông báo trống dễ đọc, không bị bóp còn 1/4 Grid
			_itemsGrid.Columns = 1;
			var emptyBox = new Control
			{
				CustomMinimumSize = new Vector2(0, 220f),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				MouseFilter = MouseFilterEnum.Ignore
			};
			var emptyLbl = new Label
			{
				Text = "Bạn chưa có vật phẩm chiến đấu nào trong túi đồ.\nHãy ghé Cửa hàng để mua thêm trước khi ra trận!",
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				MouseFilter = MouseFilterEnum.Ignore
			};
			if (MobileUiHelper.BodyFont != null) emptyLbl.AddThemeFontOverride("font", MobileUiHelper.BodyFont);
			emptyLbl.AddThemeFontSizeOverride("font_size", 24);
			emptyLbl.AddThemeColorOverride("font_color", new Color(0.24f, 0.34f, 0.34f, 0.90f));
			emptyLbl.SetAnchorsPreset(LayoutPreset.FullRect);
			emptyBox.AddChild(emptyLbl);
			_itemsGrid.AddChild(emptyBox);
			return;
		}

		_itemsGrid.Columns = 4;
		// Bù ô trống trong suốt đủ 4 cột để thẻ vật phẩm không bao giờ bị giãn rộng to hơn thẻ nhân vật
		int itemCount = _itemsGrid.GetChildCount();
		int padNeeded = (4 - (itemCount % 4)) % 4;
		for (int p = 0; p < padNeeded; p++)
		{
			_itemsGrid.AddChild(new Control
			{
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				MouseFilter = MouseFilterEnum.Ignore
			});
		}
	}

	private static void BuildHeroCardContent(
		Control host,
		Texture2D portraitTex,
		Color portraitTint,
		string title,
		bool equipped,
		bool locked)
	{
		// Chân dung lấp kín ô (bo góc theo khung), tên đặt trên dải mờ ở đáy — không còn khung tên cứng
		var mask = AddClippedPortrait(
			host,
			portraitTex ?? TexAvatar,
			locked ? new Color(0.46f, 0.48f, 0.50f, 1f) : portraitTint,
			inset: 12f,
			radius: 12,
			covered: true);
		AddBottomNameScrim(mask, title, dim: locked, fontSize: 22);

		if (locked)
		{
			// Lớp phủ khóa phủ toàn bộ ảnh + ổ khóa vàng ở giữa
			var veil = new ColorRect
			{
				Color = new Color(0.02f, 0.05f, 0.06f, 0.42f),
				MouseFilter = MouseFilterEnum.Ignore
			};
			veil.SetAnchorsPreset(LayoutPreset.FullRect);
			mask.AddChild(veil);
			veil.MoveToFront();
			var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
			center.SetAnchorsPreset(LayoutPreset.FullRect);
			center.OffsetBottom = -28f;
			mask.AddChild(center);
			center.AddChild(new TextureRect
			{
				Texture = TexLockGold ?? TexLockSilver,
				CustomMinimumSize = new Vector2(44, 52),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			});
		}
		else if (equipped)
		{
			AddCornerIcon(host, TexCheckGreen ?? TexCheck, 34f, 8f);
		}
	}

	private static void BuildItemCardContent(
		Control host,
		Texture2D iconTex,
		Color iconTint,
		string title,
		string qtyBadge,
		bool equipped)
	{
		var mask = new Panel { MouseFilter = MouseFilterEnum.Ignore, ClipChildren = ClipChildrenMode.Only };
		mask.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = Colors.White,
			CornerRadiusTopLeft = 12,
			CornerRadiusTopRight = 12,
			CornerRadiusBottomLeft = 12,
			CornerRadiusBottomRight = 12,
			AntiAliasing = true
		});
		mask.SetAnchorsPreset(LayoutPreset.FullRect);
		mask.OffsetLeft = 12f;
		mask.OffsetTop = 12f;
		mask.OffsetRight = -12f;
		mask.OffsetBottom = -12f;
		host.AddChild(mask);

		if (iconTex != null)
		{
			var icon = new TextureRect
			{
				Texture = iconTex,
				Modulate = iconTint,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			icon.SetAnchorsPreset(LayoutPreset.FullRect);
			icon.OffsetLeft = 36f;
			icon.OffsetTop = 18f;
			icon.OffsetRight = -36f;
			icon.OffsetBottom = -46f;
			mask.AddChild(icon);
		}

		AddBottomNameScrim(mask, title, dim: false, fontSize: 21);

		if (!string.IsNullOrEmpty(qtyBadge))
		{
			// Số lượng: viên thuốc mờ nhỏ ở góc trên-trái, không đè lên viền khung
			var pill = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
			pill.AddThemeStyleboxOverride("panel", MobileUiHelper.CreateSoftFrostedStyle(new Color(0.02f, 0.06f, 0.07f, 0.70f), padH: 12f, padV: 3f, radius: 14));
			pill.SetAnchorsPreset(LayoutPreset.TopLeft);
			pill.OffsetLeft = 18f;
			pill.OffsetTop = 18f;
			var qtyLbl = MakeOutlinedLabel(qtyBadge, new Color(1f, 0.92f, 0.62f, 1f), 20, expandFill: false, clip: false);
			qtyLbl.HorizontalAlignment = HorizontalAlignment.Center;
			pill.AddChild(qtyLbl);
			host.AddChild(pill);
		}

		if (equipped)
		{
			AddCornerIcon(host, TexCheckGreen ?? TexCheck, 34f, 8f);
		}
	}

	private void RebuildTeammatesPanel()
	{
		if (_opponentStatusLabel != null)
		{
			bool enemiesReady = _othersLocked;
			string oppText;
			if (_isOnlinePvp && _realtime?.ActivePlayers != null)
			{
				int myTeam = _realtime.ActiveYourTeam;
				int enemyTotal = 0;
				int enemyReady = 0;
				foreach (var p in _realtime.ActivePlayers)
				{
					if (p == null || p.Team == myTeam) continue;
					enemyTotal++;
					if (!string.IsNullOrEmpty(p.Id) && _realtime.ActiveReadyPlayerIds.Contains(p.Id))
					{
						enemyReady++;
					}
				}
				enemiesReady = enemyTotal > 0 && enemyReady >= enemyTotal;
				oppText = enemiesReady
					? "Đối thủ đã khóa chọn"
					: (enemyReady > 0 ? $"Đối thủ đã khóa ({enemyReady}/{enemyTotal})..." : "Đối thủ đang chọn đội hình...");
			}
			else
			{
				oppText = _othersLocked ? "Đối thủ đã khóa chọn" : "Đối thủ đang chọn đội hình...";
			}
			_opponentStatusLabel.Text = oppText;
			_opponentStatusLabel.AddThemeColorOverride("font_color", enemiesReady
				? new Color(0.45f, 0.96f, 0.66f, 1f)
				: new Color(0.95f, 0.97f, 0.96f, 0.96f));
		}

		bool isDuo = _teamMode == TeamMode.Duo2v2;
		// 1v1: ẩn hẳn pill "Đồng đội · Đấu đơn" (thông tin thừa vì header đã ghi chế độ)
		if (_teammateBadgePill != null) _teammateBadgePill.Visible = false;
		if (_teammateDuoPanel != null) _teammateDuoPanel.Visible = isDuo;

		if (!isDuo)
		{
			return;
		}

		if (_teammatesHBox == null) return;
		foreach (Node child in _teammatesHBox.GetChildren()) child.QueueFree();

		RealtimePlayerDto realMate = null;
		if (_isOnlinePvp && _realtime?.ActivePlayers != null)
		{
			int myTeam = _realtime.ActiveYourTeam;
			string selfId = _realtime.SelfPlayerId ?? string.Empty;
			foreach (var p in _realtime.ActivePlayers)
			{
				if (p != null && p.Team == myTeam && (string.IsNullOrEmpty(selfId) || p.Id != selfId))
				{
					realMate = p;
					break;
				}
			}
		}

		var mateCard = new HBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter
		};
		mateCard.AddThemeConstantOverride("separation", 14);
		_teammatesHBox.AddChild(mateCard);

		Texture2D mateAvatarTex = realMate != null
			? (PlayerAvatarCatalog.GetTexture(realMate.AvatarStyleIndex) ?? TexAvatar)
			: (_playType == PlayMatchType.Bot
				? (PlayerAvatarCatalog.GetTexture(GameCatalog.GetActiveBotAllyAvatar()) ?? TexAvatar)
				: TexAvatar);
		if (mateAvatarTex != null)
		{
			var avatarFrame = new PanelContainer
			{
				CustomMinimumSize = new Vector2(64, 64),
				SizeFlagsVertical = SizeFlags.ShrinkCenter
			};
			avatarFrame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.06f, 0.22f, 0.26f, 0.96f),
				BorderColor = new Color(0.92f, 0.78f, 0.42f, 0.88f),
				BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
				CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomRight = 12, CornerRadiusBottomLeft = 12,
				ContentMarginLeft = 4, ContentMarginTop = 4, ContentMarginRight = 4, ContentMarginBottom = 4
			});
			var avClip = new Panel
			{
				ClipChildren = ClipChildrenMode.Only,
				MouseFilter = MouseFilterEnum.Ignore
			};
			avClip.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.10f, 0.24f, 0.28f, 1f),
				CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomRight = 8, CornerRadiusBottomLeft = 8
			});
			avClip.AddChild(new TextureRect
			{
				Texture = mateAvatarTex,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
				AnchorRight = 1f,
				AnchorBottom = 1f
			});
			avatarFrame.AddChild(avClip);
			mateCard.AddChild(avatarFrame);
		}

		var infoVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		infoVBox.AddThemeConstantOverride("separation", 6);
		mateCard.AddChild(infoVBox);

		var headerRow = new HBoxContainer();
		headerRow.AddThemeConstantOverride("separation", 10);
		infoVBox.AddChild(headerRow);

		var mateTag = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
		mateTag.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.10f, 0.40f, 0.38f, 0.92f),
			BorderColor = new Color(0.54f, 0.90f, 0.78f, 0.72f),
			BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
			CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomRight = 8, CornerRadiusBottomLeft = 8,
			ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 2, ContentMarginBottom = 2
		});
		mateTag.AddChild(MakeTextLabel("ĐỒNG ĐỘI", new Color(0.84f, 1f, 0.94f, 1f), 16, expandFill: false, clip: false));
		headerRow.AddChild(mateTag);

		string mateName = realMate != null && !string.IsNullOrWhiteSpace(realMate.DisplayName)
			? $"{realMate.DisplayName} (Lv.{Mathf.Max(1, realMate.Level)})"
			: (_playType == PlayMatchType.Bot ? GameCatalog.GetActiveBotAllyName() : "Đang chờ đồng đội...");
		headerRow.AddChild(MakeOutlinedLabel(mateName, new Color(1f, 0.96f, 0.84f, 1f), 22, expandFill: false, clip: false));

		var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		headerRow.AddChild(spacer);

		bool mateLocked = realMate != null
			? _realtime.ActiveReadyPlayerIds.Contains(realMate.Id)
			: _teammateStage >= 3;
		Color statusCol = mateLocked ? new Color(0.42f, 0.96f, 0.66f, 1f) : new Color(1f, 0.84f, 0.36f, 1f);
		headerRow.AddChild(MakeOutlinedLabel(mateLocked ? "Đã khóa" : "Đang chọn...", statusCol, 20, expandFill: false, clip: false));

		var previewRow = new HBoxContainer();
		previewRow.AddThemeConstantOverride("separation", 6);
		infoVBox.AddChild(previewRow);

		var chars = _data?.Characters ?? PlayerDataManager.CreateDefaultCharacters();
		var mateCharIds = new List<int>();
		var mateItemIds = new List<string>();
		if (realMate != null)
		{
			if (!string.IsNullOrEmpty(realMate.Id) && _realtime.ActivePrepPreviews.TryGetValue(realMate.Id, out var preview) && preview != null)
			{
				if (preview.CharacterIds != null) mateCharIds.AddRange(preview.CharacterIds);
				if (preview.ItemIds != null) mateItemIds.AddRange(preview.ItemIds);
			}
			else if (realMate.Loadout != null)
			{
				if (realMate.Loadout.CharacterIds != null) mateCharIds.AddRange(realMate.Loadout.CharacterIds);
				if (realMate.Loadout.ItemIds != null) mateItemIds.AddRange(realMate.Loadout.ItemIds);
			}
		}
		else if (!_isOnlinePvp)
		{
			int[] fallbackChars = { 0, Mathf.Min(1, chars.Length - 1), Mathf.Min(2, chars.Length - 1) };
			int revealedChars = _teammateStage switch { 1 => 1, 2 => 2, >= 3 => 3, _ => 0 };
			for (int i = 0; i < revealedChars; i++) mateCharIds.Add(chars[fallbackChars[i]].Id);

			string[] fallbackItems = { "item_boost_ccd", "item_tra_da", "item_boost_spawn" };
			int revealedItems = _teammateStage switch { 2 => 1, >= 3 => 3, _ => 0 };
			for (int i = 0; i < revealedItems; i++) mateItemIds.Add(fallbackItems[i]);
		}

		// Dùng khung bo tròn phẳng sắc nét (không dùng 9-slice margin 20px gây méo vỡ trên ô nhỏ 44px)
		StyleBoxFlat MakeMiniSlotStyle(bool isFilled) => new()
		{
			BgColor = isFilled ? new Color(0.11f, 0.28f, 0.34f, 0.96f) : new Color(0.03f, 0.13f, 0.17f, 0.78f),
			BorderColor = isFilled ? new Color(0.94f, 0.78f, 0.38f, 0.92f) : new Color(0.46f, 0.68f, 0.68f, 0.40f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9, CornerRadiusBottomRight = 9, CornerRadiusBottomLeft = 9,
			ContentMarginLeft = 3, ContentMarginTop = 3, ContentMarginRight = 3, ContentMarginBottom = 3
		};

		int showCharSlots = Mathf.Clamp(Mathf.Max(3, mateCharIds.Count), 3, TotalCharSlots);
		int showItemSlots = Mathf.Clamp(Mathf.Max(3, mateItemIds.Count), 3, TotalItemSlots);
		int miniDim = (showCharSlots + showItemSlots) > 6 ? 38 : 46;

		var charsCap = MakeTextLabel("Tướng:", new Color(0.76f, 0.90f, 0.88f, 0.88f), 17, expandFill: false, clip: false);
		charsCap.SizeFlagsVertical = SizeFlags.ShrinkCenter;
		previewRow.AddChild(charsCap);

		for (int i = 0; i < showCharSlots; i++)
		{
			bool filled = i < mateCharIds.Count;
			var mini = new PanelContainer { CustomMinimumSize = new Vector2(miniDim, miniDim) };
			mini.AddThemeStyleboxOverride("panel", MakeMiniSlotStyle(filled));
			if (filled)
			{
				CharacterProfile ch = null;
				int cid = mateCharIds[i];
				foreach (var candidate in chars)
				{
					if (candidate.Id == cid) { ch = candidate; break; }
				}
				ch ??= chars[0];
				var tex = CharacterVisualCatalog.GetPortraitTexture(ch.Id) ?? TexAvatar;
				mini.MouseFilter = MouseFilterEnum.Stop;
				mini.AddChild(new TextureRect
				{
					Texture = tex,
					Modulate = CharacterVisualCatalog.GetEffectiveTint(ch),
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
					MouseFilter = MouseFilterEnum.Ignore
				});
				MobileUiHelper.AttachHoldTooltip(mini, ch.Name, $"Vai trò: {ch.Role}\nCông: {ch.Damage} · Máu: {ch.Health} · Giáp: {ch.Defense}%");
			}
			else
			{
				var emptyDot = MakeTextLabel("·", new Color(0.56f, 0.74f, 0.74f, 0.55f), 22, expandFill: false, clip: false);
				emptyDot.HorizontalAlignment = HorizontalAlignment.Center;
				emptyDot.SizeFlagsHorizontal = SizeFlags.ExpandFill;
				mini.AddChild(emptyDot);
			}
			previewRow.AddChild(mini);
		}

		previewRow.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0) });
		var itemsCap = MakeTextLabel("Đồ:", new Color(0.76f, 0.90f, 0.88f, 0.88f), 17, expandFill: false, clip: false);
		itemsCap.SizeFlagsVertical = SizeFlags.ShrinkCenter;
		previewRow.AddChild(itemsCap);

		for (int i = 0; i < showItemSlots; i++)
		{
			bool filled = i < mateItemIds.Count;
			var mini = new PanelContainer { CustomMinimumSize = new Vector2(miniDim, miniDim) };
			mini.AddThemeStyleboxOverride("panel", MakeMiniSlotStyle(filled));
			if (filled)
			{
				var meta = GameCatalog.FindConsumable(mateItemIds[i]);
				var tex = meta != null && !string.IsNullOrEmpty(meta.IconPath) ? RemoteAssetCache.LoadTexture(meta.IconPath) : null;
				if (tex != null)
				{
					mini.MouseFilter = MouseFilterEnum.Stop;
					mini.AddChild(new TextureRect
					{
						Texture = tex,
						Modulate = meta.IconTint,
						ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
						StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
						MouseFilter = MouseFilterEnum.Ignore
					});
					MobileUiHelper.AttachHoldTooltip(mini, $"{meta.Name} ({meta.Tag})", $"{meta.Summary}\n{meta.Description}");
				}
			}
			else
			{
				var emptyDot = MakeTextLabel("·", new Color(0.56f, 0.74f, 0.74f, 0.55f), 22, expandFill: false, clip: false);
				emptyDot.HorizontalAlignment = HorizontalAlignment.Center;
				emptyDot.SizeFlagsHorizontal = SizeFlags.ExpandFill;
				mini.AddChild(emptyDot);
			}
			previewRow.AddChild(mini);
		}
	}

	private Variant StartSlotCharDrag(Control source, int slotIndex)
	{
		if (_selfLocked || slotIndex < 0 || slotIndex >= _charSlots.Length || _charSlots[slotIndex] < 0)
			return default;

		int charIdx = _charSlots[slotIndex];
		var chars = _data?.Characters ?? PlayerDataManager.CreateDefaultCharacters();
		if (charIdx < 0 || charIdx >= chars.Length) return default;
		var ch = chars[charIdx];
		var dragPortrait = CharacterVisualCatalog.GetPortraitTexture(ch.Id) ?? TexAvatar;
		return BeginCardDrag(source, "char", charIdx, string.Empty, slotIndex, dragPortrait, CharacterVisualCatalog.GetEffectiveTint(ch), ch.Name, isCharacter: true);
	}

	private Variant StartSlotItemDrag(Control source, int slotIndex)
	{
		if (_selfLocked || slotIndex < 0 || slotIndex >= _itemSlots.Length || string.IsNullOrEmpty(_itemSlots[slotIndex]))
			return default;

		string itemId = _itemSlots[slotIndex];
		var meta = GameCatalog.FindConsumable(itemId);
		if (meta == null) return default;
		Texture2D tex = !string.IsNullOrEmpty(meta.IconPath) ? RemoteAssetCache.LoadTexture(meta.IconPath) : null;
		return BeginCardDrag(source, "item", -1, itemId, slotIndex, tex, meta.IconTint, meta.Name, isCharacter: false);
	}

	private Variant BeginCardDrag(
		Control source,
		string kind,
		int charIndex,
		string itemId,
		int fromSlot,
		Texture2D previewTex,
		Color tint,
		string title,
		bool isCharacter)
	{
		_activeDragKind = kind;
		_activeDragSource = source;
		_hoveredSlotKind = null;
		_hoveredSlotIndex = -1;

		if (IsInstanceValid(source))
		{
			source.Modulate = new Color(1f, 1f, 1f, 0.36f);
		}

		var preview = BuildFloatingCardPreview(previewTex, tint, title, isCharacter);
		source.SetDragPreview(preview);
		UpdateDropTargetHighlights();

		return new Godot.Collections.Dictionary
		{
			{ "kind", kind },
			{ "char_index", charIndex },
			{ "item_id", itemId ?? string.Empty },
			{ "from_slot", fromSlot }
		};
	}

	private static Control BuildFloatingCardPreview(Texture2D iconTex, Color iconTint, string title, bool isCharacter)
	{
		var anchor = new Control { MouseFilter = MouseFilterEnum.Ignore };

		const float cardW = 148f;
		const float cardH = 128f;

		var card = new PanelContainer
		{
			CustomMinimumSize = new Vector2(cardW, cardH),
			Size = new Vector2(cardW, cardH),
			Position = new Vector2(-cardW * 0.5f, -cardH * 0.74f),
			PivotOffset = new Vector2(cardW * 0.5f, cardH * 0.5f),
			RotationDegrees = -3.5f,
			Scale = new Vector2(0.84f, 0.84f),
			MouseFilter = MouseFilterEnum.Ignore
		};

		card.AddThemeStyleboxOverride("panel", MakeNineSlice(TexInvSlotSelected, 20, 20, 20, 20, Colors.White));

		var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
		margin.AddThemeConstantOverride("margin_left", 14);
		margin.AddThemeConstantOverride("margin_top", 12);
		margin.AddThemeConstantOverride("margin_right", 14);
		margin.AddThemeConstantOverride("margin_bottom", 12);
		card.AddChild(margin);

		var vbox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		vbox.AddThemeConstantOverride("separation", 4);
		margin.AddChild(vbox);

		if (iconTex != null)
		{
			vbox.AddChild(new TextureRect
			{
				Texture = iconTex,
				Modulate = iconTint,
				CustomMinimumSize = new Vector2(68, 68),
				SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			});
		}

		var nameLbl = MakeOutlinedLabel(title, Colors.White, 18, expandFill: true, clip: true);
		nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
		vbox.AddChild(nameLbl);

		anchor.AddChild(card);

		card.Ready += () =>
		{
			var tw = card.CreateTween();
			tw.TweenProperty(card, "scale", new Vector2(1.06f, 1.06f), 0.14f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		};

		return anchor;
	}

	private bool CheckCanDropOnSlot(string expectedKind, int slotIdx, Variant data)
	{
		bool canDrop = CanDropKind(expectedKind, data);
		if (canDrop && (_hoveredSlotKind != expectedKind || _hoveredSlotIndex != slotIdx))
		{
			_hoveredSlotKind = expectedKind;
			_hoveredSlotIndex = slotIdx;
			UpdateDropTargetHighlights();
		}
		return canDrop;
	}

	private void ClearHoveredSlot(string kind, int slotIdx)
	{
		if (_hoveredSlotKind == kind && _hoveredSlotIndex == slotIdx)
		{
			_hoveredSlotKind = null;
			_hoveredSlotIndex = -1;
			UpdateDropTargetHighlights();
		}
	}

	private void EndActiveDragVisuals()
	{
		if (IsInstanceValid(_activeDragSource))
		{
			_activeDragSource.Modulate = Colors.White;
		}
		_activeDragKind = null;
		_activeDragSource = null;
		_hoveredSlotKind = null;
		_hoveredSlotIndex = -1;
		UpdateDropTargetHighlights();
	}

	private void UpdateDropTargetHighlights()
	{
		bool draggingChar = _activeDragKind == "char";
		bool draggingItem = _activeDragKind == "item";

		for (int i = 0; i < _charSlotButtons.Count; i++)
		{
			var btn = _charSlotButtons[i];
			if (!IsInstanceValid(btn)) continue;
			bool locked = !IsCharSlotUnlocked(i);
			bool occupied = !locked && _charSlots[i] >= 0;
			bool highlight = draggingChar && !locked;
			bool hovered = highlight && _hoveredSlotKind == "char" && _hoveredSlotIndex == i;
			ApplySlotStyle(btn, occupied, locked, highlight, hovered);
			AnimateSlotHoverScale(btn, hovered ? 1.06f : 1.0f);
		}

		for (int i = 0; i < _itemSlotButtons.Count; i++)
		{
			var btn = _itemSlotButtons[i];
			if (!IsInstanceValid(btn)) continue;
			bool locked = !IsItemSlotUnlocked(i);
			bool occupied = !locked && !string.IsNullOrEmpty(_itemSlots[i]);
			bool highlight = draggingItem && !locked;
			bool hovered = highlight && _hoveredSlotKind == "item" && _hoveredSlotIndex == i;
			ApplySlotStyle(btn, occupied, locked, highlight, hovered);
			AnimateSlotHoverScale(btn, hovered ? 1.06f : 1.0f);
		}
	}

	private static void AnimateSlotHoverScale(Control slotBtn, float targetScale)
	{
		slotBtn.PivotOffset = slotBtn.Size * 0.5f;
		var tw = slotBtn.CreateTween();
		tw.TweenProperty(slotBtn, "scale", new Vector2(targetScale, targetScale), 0.10f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
	}

	private void AttachWarehouseDropTarget(Control target)
	{
		if (target == null) return;
		target.SetDragForwarding(
			Callable.From<Vector2, Variant>(_ => default),
			Callable.From<Vector2, Variant, bool>((_, data) => CanDropBackToWarehouse(data)),
			Callable.From<Vector2, Variant>((_, data) => OnDropBackToWarehouse(data))
		);
	}

	private static void PlaySlotSnapBounce(Control slotBtn)
	{
		Callable.From(() =>
		{
			if (!IsInstanceValid(slotBtn)) return;
			slotBtn.PivotOffset = slotBtn.Size * 0.5f;
			slotBtn.Scale = new Vector2(0.86f, 0.86f);
			var tw = slotBtn.CreateTween();
			tw.TweenProperty(slotBtn, "scale", Vector2.One, 0.22f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		}).CallDeferred();
	}

	private void MarkJustPlaced(string kind, int slotIdx)
	{
		_justPlacedSlotKind = kind;
		_justPlacedSlotIndex = slotIdx;
	}

	private bool CanDropKind(string expectedKind, Variant data)
	{
		if (_selfLocked || data.VariantType != Variant.Type.Dictionary) return false;
		var dict = data.AsGodotDictionary();
		return dict.ContainsKey("kind") && dict["kind"].AsString() == expectedKind;
	}

	private bool CanDropBackToWarehouse(Variant data)
	{
		if (_selfLocked || data.VariantType != Variant.Type.Dictionary) return false;
		var dict = data.AsGodotDictionary();
		return dict.ContainsKey("from_slot") && dict["from_slot"].AsInt32() >= 0;
	}

	private void OnDropBackToWarehouse(Variant data)
	{
		if (!CanDropBackToWarehouse(data)) return;
		var dict = data.AsGodotDictionary();
		string kind = dict["kind"].AsString();
		int fromSlot = dict["from_slot"].AsInt32();

		if (kind == "char" && fromSlot >= 0 && fromSlot < _charSlots.Length)
		{
			_charSlots[fromSlot] = -1;
		}
		else if (kind == "item" && fromSlot >= 0 && fromSlot < _itemSlots.Length)
		{
			_itemSlots[fromSlot] = null;
		}
		EndActiveDragVisuals();
		RefreshAllPrepVisuals();
	}

	private void OnCharDroppedToSlot(int targetSlot, Variant data)
	{
		if (!CanDropKind("char", data) || targetSlot < 0 || targetSlot >= _charSlots.Length) return;
		var payload = data.AsGodotDictionary();
		int charIdx = payload["char_index"].AsInt32();
		int fromSlot = payload["from_slot"].AsInt32();
		if (charIdx < 0) return;

		if (fromSlot >= 0 && fromSlot < _charSlots.Length && fromSlot != targetSlot)
		{
			int displaced = _charSlots[targetSlot];
			_charSlots[targetSlot] = charIdx;
			_charSlots[fromSlot] = displaced;
		}
		else
		{
			RemoveCharFromSlots(charIdx);
			_charSlots[targetSlot] = charIdx;
		}
		MarkJustPlaced("char", targetSlot);
		EndActiveDragVisuals();
		RefreshAllPrepVisuals();
	}

	private void OnItemDroppedToSlot(int targetSlot, Variant data)
	{
		if (!CanDropKind("item", data) || targetSlot < 0 || targetSlot >= _itemSlots.Length) return;
		var payload = data.AsGodotDictionary();
		string itemId = payload["item_id"].AsString();
		int fromSlot = payload["from_slot"].AsInt32();
		if (string.IsNullOrEmpty(itemId)) return;

		if (fromSlot >= 0 && fromSlot < _itemSlots.Length && fromSlot != targetSlot)
		{
			string displaced = _itemSlots[targetSlot];
			_itemSlots[targetSlot] = itemId;
			_itemSlots[fromSlot] = displaced;
		}
		else
		{
			RemoveItemFromSlots(itemId);
			_itemSlots[targetSlot] = itemId;
		}
		MarkJustPlaced("item", targetSlot);
		EndActiveDragVisuals();
		RefreshAllPrepVisuals();
	}

	private int PlaceCharInFirstEmptySlot(int charIndex)
	{
		for (int i = 0; i < _charSlots.Length; i++)
		{
			if (!IsCharSlotUnlocked(i)) continue;
			if (_charSlots[i] < 0)
			{
				_charSlots[i] = charIndex;
				return i;
			}
		}
		return -1;
	}

	private void RemoveCharFromSlots(int charIndex)
	{
		for (int i = 0; i < _charSlots.Length; i++)
		{
			if (_charSlots[i] == charIndex) _charSlots[i] = -1;
		}
	}

	private int PlaceItemInFirstEmptySlot(string itemId)
	{
		for (int i = 0; i < _itemSlots.Length; i++)
		{
			if (!IsItemSlotUnlocked(i)) continue;
			if (string.IsNullOrEmpty(_itemSlots[i]))
			{
				_itemSlots[i] = itemId;
				return i;
			}
		}
		return -1;
	}

	private void RemoveItemFromSlots(string itemId)
	{
		for (int i = 0; i < _itemSlots.Length; i++)
		{
			if (_itemSlots[i] == itemId) _itemSlots[i] = null;
		}
	}

	private void RefreshAllPrepVisuals()
	{
		RebuildCharSlots();
		RebuildItemSlots();
		RebuildWarehouseCharacters();
		RebuildWarehouseItems();
		_justPlacedSlotKind = null;
		_justPlacedSlotIndex = -1;
		NotifyOnlinePrepSelection();
	}

	private void NotifyOnlinePrepSelection()
	{
		if (!_isOnlinePvp || !_isActive || _selfLocked || _teamMode != TeamMode.Duo2v2 || _realtime == null) return;
		var chars = _data?.Characters ?? PlayerDataManager.CreateDefaultCharacters();
		var charIds = new List<int>();
		for (int i = 0; i < _charSlots.Length; i++)
		{
			int idx = _charSlots[i];
			if (idx >= 0 && idx < chars.Length) charIds.Add(chars[idx].Id);
		}
		var itemIds = new List<string>();
		for (int i = 0; i < _itemSlots.Length; i++)
		{
			if (!string.IsNullOrEmpty(_itemSlots[i])) itemIds.Add(_itemSlots[i]);
		}
		string sig = $"{string.Join(",", charIds)}|{string.Join(",", itemIds)}";
		if (sig == _lastSentPrepSignature) return;
		_lastSentPrepSignature = sig;
		_realtime.SendBattlePrepSelection(charIds.ToArray(), itemIds.ToArray());
	}

	private void OnRealtimePrepSelectionReceived(string roomId, string playerId, List<int> charIds, List<string> itemIds)
	{
		if (!_isActive || !_isOnlinePvp) return;
		RebuildTeammatesPanel();
	}

	private void OnRealtimeBattleRejoinDuringPrep(RealtimeBattleRejoinDto rejoin)
	{
		if (!_isActive || !_isOnlinePvp) return;
		if (rejoin == null || !rejoin.InBattle)
		{
			_isActive = false;
			GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
			return;
		}
		if (string.Equals(rejoin.Phase, "prep", System.StringComparison.OrdinalIgnoreCase))
		{
			if (rejoin.PrepRemainingSeconds > 0) _remainingSeconds = rejoin.PrepRemainingSeconds;
			_onlineReadyCount = _realtime.ActiveReadyPlayerIds.Count;
			RebuildTeammatesPanel();
			UpdateTeamStatusLabel();
			return;
		}
		// Trận đã chuyển sang pha playing trong lúc người chơi mất mạng -> vào thẳng màn tải hoặc bản đồ trận
		_realtime.ConsumePendingRejoin();
		if (rejoin.GoSent)
		{
			_isActive = false;
			string scenePath = GameCatalog.GetScenePathForMode(_mapId, _teamMode);
			if (string.IsNullOrEmpty(scenePath))
			{
				scenePath = "res://scenes/gameplay/map_01_market_village.tscn";
			}
			if (_data != null) _data.ActiveMatchScenePath = scenePath;
			GetTree().ChangeSceneToFile(scenePath);
		}
		else
		{
			LaunchMatch();
		}
	}

	private void OnLockInPressed()
	{
		if (!_isActive || _selfLocked) return;
		MobileUiHelper.HapticMedium();
		if (!HasAnySelectedCharacter())
		{
			_charSlots[0] = GetFallbackAccountCharacterIndex();
		}

		AudioManager.Instance?.PlaySfx("ready", -10f, 0f);
		_selfLocked = true;

		if (_lockInBtn != null)
		{
			_lockInBtn.Disabled = true;
			_lockInBtn.Modulate = new Color(0.88f, 0.96f, 0.90f, 0.92f);
		}
		if (_lockBtnLabel != null)
		{
			_lockBtnLabel.Text = "ĐÃ KHÓA";
		}

		RefreshAllPrepVisuals();
		UpdateTeamStatusLabel();

		if (_isOnlinePvp && _realtime != null)
		{
			CollectChosenLoadout(out var chosenChars, out var chosenItems);
			_realtime.SendBattleLoadoutReady(chosenChars.ToArray(), chosenItems.ToArray());
		}
	}

	private void OnRealtimeLoadoutProgress(string roomId, string playerId, int readyCount, int totalCount)
	{
		if (!_isActive || !_isOnlinePvp) return;
		_onlineReadyCount = readyCount;
		_onlineTotalCount = Mathf.Max(2, totalCount);
		_othersLocked = readyCount >= _onlineTotalCount;
		RebuildTeammatesPanel();
		UpdateTeamStatusLabel();
	}

	private void OnRealtimeBattleStarted(string roomId, string matchId, List<RealtimePlayerDto> players)
	{
		if (!_isActive || !_isOnlinePvp) return;
		if (!HasAnySelectedCharacter())
		{
			_charSlots[0] = GetFallbackAccountCharacterIndex();
		}
		_selfLocked = true;
		_othersLocked = true;
		LaunchMatch();
	}

	private void OnRealtimeBattleEndedDuringPrep(RealtimeBattleEndedDto ended)
	{
		if (!_isActive || !_isOnlinePvp) return;
		if (ended != null
			&& !string.IsNullOrEmpty(_realtime?.ActiveRoomId)
			&& !string.IsNullOrEmpty(ended.RoomId)
			&& !string.Equals(ended.RoomId, _realtime.ActiveRoomId, System.StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		_isActive = false;
		if (ended != null)
		{
			_data?.ApplyServerMatchFinished(ended.ToFinishMatchResultDto());
		}
		_realtime?.ClearBattleState();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
	}

	private void CollectChosenLoadout(out List<int> chosenChars, out List<string> chosenItems)
	{
		chosenChars = new List<int>();
		for (int i = 0; i < _charSlots.Length; i++)
		{
			if (_charSlots[i] >= 0) chosenChars.Add(_charSlots[i]);
		}
		if (chosenChars.Count == 0) chosenChars.Add(GetFallbackAccountCharacterIndex());

		chosenItems = new List<string>();
		for (int i = 0; i < _itemSlots.Length; i++)
		{
			if (!string.IsNullOrEmpty(_itemSlots[i])) chosenItems.Add(_itemSlots[i]);
		}
	}

	private void UpdateTeamStatusLabel()
	{
		if (_teamStatusLabel == null) return;
		Color dotColor;
		if (_isOnlinePvp)
		{
			if (_selfLocked && _othersLocked)
			{
				_teamStatusLabel.Text = "Tất cả đã khóa · Đang vào trận...";
				dotColor = new Color(0.42f, 0.96f, 0.62f, 1f);
			}
			else if (_selfLocked)
			{
				_teamStatusLabel.Text = $"Đã khóa ({_onlineReadyCount}/{_onlineTotalCount}) · Chờ người chơi khác...";
				dotColor = new Color(0.42f, 0.96f, 0.62f, 1f);
			}
			else
			{
				_teamStatusLabel.Text = $"Đã sẵn sàng: {_onlineReadyCount}/{_onlineTotalCount} · Hãy chọn đội hình";
				dotColor = new Color(0.98f, 0.80f, 0.30f, 1f);
			}
			if (_statusDot != null) _statusDot.Modulate = dotColor;
			return;
		}
		if (_selfLocked && _othersLocked)
		{
			_teamStatusLabel.Text = "Đang vào trận...";
			dotColor = new Color(0.42f, 0.96f, 0.62f, 1f);
		}
		else if (_selfLocked)
		{
			_teamStatusLabel.Text = "Đã khóa · Chờ người chơi khác";
			dotColor = new Color(0.42f, 0.96f, 0.62f, 1f);
		}
		else if (_othersLocked)
		{
			_teamStatusLabel.Text = "Người chơi khác đã khóa";
			dotColor = new Color(1f, 0.84f, 0.36f, 1f);
		}
		else
		{
			_teamStatusLabel.Text = "Chờ khóa chọn";
			dotColor = new Color(0.96f, 0.80f, 0.36f, 1f);
		}

		if (_statusDot != null)
		{
			_statusDot.Modulate = dotColor;
		}
	}

	private void LaunchMatch()
	{
		if (!_isActive) return;
		_isActive = false;

		int primaryChar = GetFallbackAccountCharacterIndex();
		var chosenChars = new List<int>();
		for (int i = 0; i < _charSlots.Length; i++)
		{
			if (_charSlots[i] >= 0) chosenChars.Add(_charSlots[i]);
		}
		if (chosenChars.Count == 0) chosenChars.Add(primaryChar);
		else primaryChar = chosenChars[0];
		_data?.SetSelectedCharacter(primaryChar);

		var chosenItems = new List<string>();
		for (int i = 0; i < _itemSlots.Length; i++)
		{
			if (!string.IsNullOrEmpty(_itemSlots[i])) chosenItems.Add(_itemSlots[i]);
		}

		string scenePath = GameCatalog.GetScenePathForMode(_mapId, _teamMode);

		if (_data != null)
		{
			_data.ActiveMatchCharacterIndices = chosenChars.ToArray();
			_data.ActiveMatchItemIds = chosenItems.ToArray();
			_data.ActiveMatchScenePath = scenePath;
		}

		GD.Print($"[PreMatchPrepScreen] Chuyển sang màn hình tải trận: {scenePath} | Chars=[{string.Join(",", chosenChars)}] | Items=[{string.Join(",", chosenItems)}]");
		MobileUiHelper.DismissAllGlobalOverlays(this);
		AudioManager.Instance?.PlayCountdownGoSfx();
		GetTree().ChangeSceneToFile("res://scenes/ui/match_loading_screen.tscn");
	}

	private static Label MakeOutlinedLabel(string text, Color color, int fontSize, bool expandFill, bool clip)
	{
		var lbl = MakeTextLabel(text, color, fontSize, expandFill, clip);
		lbl.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.78f));
		lbl.AddThemeConstantOverride("outline_size", 4);
		return lbl;
	}

	private static Label MakeTextLabel(string text, Color color, int fontSize, bool expandFill, bool clip)
	{
		var lbl = new Label
		{
			Text = text,
			SizeFlagsHorizontal = expandFill ? SizeFlags.ExpandFill : SizeFlags.ShrinkBegin,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = clip,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (OrcishFont != null) lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", fontSize);
		lbl.AddThemeColorOverride("font_color", color);
		return lbl;
	}

	private void ApplySlotStyle(Button btn, bool occupied, bool isLockedSlot, bool highlighted, bool hovered)
	{
		StyleBox style;
		if (isLockedSlot)
		{
			style = _styleSlotLocked;
		}
		else if (hovered)
		{
			style = _styleSlotUnlockedHovered;
		}
		else if (highlighted)
		{
			style = _styleSlotUnlockedHighlight;
		}
		else if (occupied)
		{
			style = _styleSlotFilled;
		}
		else
		{
			style = _styleSlotUnlockedNormal;
		}

		if (style == null) return;
		btn.AddThemeStyleboxOverride("normal", style);
		btn.AddThemeStyleboxOverride("hover", style);
		btn.AddThemeStyleboxOverride("pressed", style);
		btn.AddThemeStyleboxOverride("disabled", style);
		btn.AddThemeStyleboxOverride("focus", _styleFocusEmpty);
	}

	private void ApplyHeroCardStyle(Button btn, bool equipped, bool locked)
	{
		var style = locked ? _styleHeroLocked : (equipped ? _styleHeroEquipped : _styleHeroUnlocked);
		if (style == null) return;
		btn.AddThemeStyleboxOverride("normal", style);
		btn.AddThemeStyleboxOverride("hover", style);
		btn.AddThemeStyleboxOverride("pressed", style);
		btn.AddThemeStyleboxOverride("disabled", style);
		btn.AddThemeStyleboxOverride("focus", _styleFocusEmpty);
	}

	private void ApplyItemCardStyle(Button btn, bool equipped)
	{
		var style = equipped ? _styleItemEquipped : _styleItemNormal;
		if (style == null) return;
		btn.AddThemeStyleboxOverride("normal", style);
		btn.AddThemeStyleboxOverride("hover", style);
		btn.AddThemeStyleboxOverride("pressed", style);
		btn.AddThemeStyleboxOverride("disabled", style);
		btn.AddThemeStyleboxOverride("focus", _styleFocusEmpty);
	}
}
