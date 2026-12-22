using System;
using System.Collections.Generic;
using Godot;
using MarketMobile.Core;
using MarketMobile.Gameplay;
using MarketMobile.Utils;

namespace MarketMobile.UI;

public sealed class BattleUpgradeView
{
	public string Id { get; init; }
	public int TabGroup { get; init; } = 0; // 0 = Nhà Chợ, 1 = Quân & Vườn
	public string Title { get; init; }
	public string EffectText { get; init; }
	public string IconPath { get; init; }
	public int Level { get; init; }
	public int MaxLevel { get; init; }
	public int GoldCost { get; init; }
	public bool IsActiveSkill { get; init; }
	public float CooldownRemaining { get; init; }
	public bool CanAfford { get; init; }
	public bool IsMaxed => !IsActiveSkill && Level >= MaxLevel;
}

public sealed class BattleItemView
{
	public int SlotIndex { get; init; }
	public string ItemId { get; init; }
	public string ShortName { get; init; }
	public string IconPath { get; init; }
	public Color IconTint { get; init; } = Colors.White;
	public int InventoryQty { get; init; }
	public int UsesLeft { get; init; }
	public int MaxUses { get; init; }
	public float ActiveRemaining { get; init; }
	public float CooldownRemaining { get; init; }
	public bool Enabled { get; init; }
}

public sealed class BattleBuffView
{
	public string Label { get; init; }
	public float RemainingSeconds { get; init; }
	public Color Accent { get; init; } = new(1f, 0.86f, 0.36f, 1f);
}

/// <summary>
/// Toàn bộ giao diện trong trận đấu (HUD mobile — không dùng hiệu ứng hover):
/// - Góc trên trái: Thanh Tiền Lẻ trong trận (hud_counter_bar + icon_cash_tien_le) đón tờ tiền bay về.
/// - Cạnh trên giữa: Thanh HP Chợ Ta (khung tre) | Bảng đồng hồ gỗ bát giác & Cờ Giữa | Thanh HP Chợ Địch.
/// - Góc trên phải: Nút Cài đặt thuần icon + Minimap tương tác lồng khung tre xanh.
/// - Góc dưới trái: 2 ô Củ cải Đỏ & Trắng (khung tre kem) kèm thanh tiến độ + đếm ngược.
/// - Cạnh dưới giữa: 5 ô triển khai Nhân vật bằng khung tre vàng / đá khóa (tích hợp dải cuộn giá sẵn).
/// - Góc dưới phải: Nút Nâng cấp riêng biệt (không gộp tiền) + 3 huy chương Vật phẩm thoáng nhẹ.
/// </summary>
public partial class BattleHud : CanvasLayer
{
	public event Action<int> LaneSwitchRequested;
	public event Action<string> QuickPingRequested;
	public event Action<string> QuickStickerRequested;
	public event Action<int> CharacterSlotPressed;
	public event Action<int> ItemSlotPressed;
	public event Action<string> UpgradePressed;
	public event Action<MarketDefenseBranchId> DefenseBranchSelected;
	public event Action DefenseBranchModalClosed;
	public event Action<Vector2> MinimapWorldRequested;
	public event Action<Vector2> EdgeAlertFocusRequested;
	public event Action SurrenderRequested;
	public event Action ExitToLobbyRequested;
	public event Action MatchResultContinueRequested;

	private static Font OrcishFont => MobileUiHelper.DisplayFont;
	private static Font BodyFont => MobileUiHelper.BodyFont;
	private static readonly Shader BillFlutterShader = GD.Load<Shader>("res://assets/shaders/bill_flutter.gdshader");
	private static readonly Texture2D TexRadishRed = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_radish_red.png");
	private static readonly Texture2D TexRadishWhite = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_radish_white.png");
	private static readonly Texture2D TexCashTienLe = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_cash_tien_le.png");
	private static readonly Texture2D TexBillSingle = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_bill_single.png");
	private static readonly Texture2D TexArrowUpBoost = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_arrow_up_boost.png");
	private static readonly Texture2D TexArrowAlertLeft = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_arrow_alert_left.png");
	private static readonly Texture2D TexArrowAlertRight = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_arrow_alert_right.png");
	private static readonly Texture2D TexSetting = GD.Load<Texture2D>("res://assets/sprites/icons/icon_setting.png");
	private static readonly Texture2D TexAvatar = GD.Load<Texture2D>("res://assets/sprites/icons/avatar_character.png");

	private static readonly Texture2D TexHudCounterBar = GD.Load<Texture2D>("res://assets/sprites/ui/battle/hud_counter_bar.png");
	private static readonly Texture2D TexBtnUpgradeNormal = GD.Load<Texture2D>("res://assets/sprites/ui/battle/btn_upgrade_normal.png");
	private static readonly Texture2D TexBtnUpgradePressed = GD.Load<Texture2D>("res://assets/sprites/ui/battle/btn_upgrade_pressed.png");
	private static readonly Texture2D TexFrameDeployReady = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_deploy_card_ready.png");
	private static readonly Texture2D TexFrameDeployLocked = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_deploy_card_locked.png");
	private static readonly Texture2D TexFrameRadishSlot = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_radish_slot.png");
	private static readonly Texture2D TexFrameMatchClock = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_match_clock.png");
	private static readonly Texture2D TexFrameHpBar = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_hp_bar.png");
	private static readonly Texture2D TexFrameMinimapBamboo = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_minimap_bamboo.png");

	// Bộ 9 khung & nút vẽ tay riêng đồng bộ 100% phong cách tre gỗ hoa sen của màn trận đấu
	private static readonly Texture2D TexUpgradeDrawerFrame = GD.Load<Texture2D>("res://assets/sprites/ui/battle/panel_bamboo_wide.png");
	private static readonly Texture2D TexUpgradeCardFrame = GD.Load<Texture2D>("res://assets/sprites/ui/battle/frame_upgrade_card.png");
	private static readonly Texture2D TexBtnClose = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_normal.png");
	private static readonly Texture2D TexBtnClosePressed = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_pressed.png");
	// Bộ nút lục giác viền vàng đồng bộ toàn game (xanh / đỏ / hổ phách)
	private static readonly Texture2D TexHexGreen = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
	private static readonly Texture2D TexHexRed = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png");
	private static readonly Texture2D TexHexAmber = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_amber.png");
	private static readonly Texture2D TexEventBannerPlaque = GD.Load<Texture2D>("res://assets/sprites/ui/battle/banner_announcement_plaque.png");
	private static readonly Texture2D TexPopupModalFrame = GD.Load<Texture2D>("res://assets/sprites/ui/battle/popup_modal_frame.png");
	private static readonly Texture2D TexBannerVictory = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/banner_victory.png");
	private static readonly Texture2D TexBannerLose = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/banner_lose.png");

	private static readonly StyleBoxEmpty EmptyStyle = new();

	private sealed class CharSlotWidgets
	{
		public Button RootBtn;
		public TextureRect Portrait;
		public Label NameLabel;
		public Label HotkeyLabel;
		public HBoxContainer CostRow;
		public ColorRect DimOverlay;
		public ColorRect CooldownFill;
		public Label CooldownLabel;
		public CharacterProfile Profile;
		public bool IsLocked;
		public bool IsOnCooldown;
		public bool IsActiveOnFieldCap;
		public int LastVisualState = -1; // -1=init, 0=not ready, 1=ready
	}

	private sealed class ItemSlotWidgets
	{
		public Button RootBtn;
		public TextureRect IconRect;
		public Label QtyLabel;
		public Label UsesLabel;
		public Label NameLabel;
		public Panel CooldownOverlay;
		public Label CooldownLabel;
		public Panel ActiveGlowBorder;
		public int LastOverlayMode = -1; // -1=none, 0=disabled, 1=cd, 2=active
	}

	private sealed class UpgradeCardWidgets
	{
		public string Id;
		public Button RootBtn;
		public TextureRect IconRect;
		public Label TitleLabel;
		public Label LevelLabel;
		public Label EffectLabel;
		public Label PriceLabel;
		public TextureRect PriceIcon;
		public ColorRect CooldownMask;
		public int LastStyleKey = -1;
	}

	private string _lastBuffSignature = string.Empty;
	private static readonly StyleBoxFlat ItemOverlayActiveStyle = MakeFlatBox(new Color(1.0f, 0.86f, 0.24f, 0.22f), Colors.Transparent, 0, 52, 0, 0);
	private static readonly StyleBoxFlat ItemOverlayCdStyle = MakeFlatBox(new Color(0.06f, 0.04f, 0.03f, 0.64f), Colors.Transparent, 0, 52, 0, 0);
	private static readonly StyleBoxFlat ItemOverlayDisabledStyle = MakeFlatBox(new Color(0.06f, 0.04f, 0.03f, 0.48f), Colors.Transparent, 0, 52, 0, 0);
	private static readonly StyleBox CharSlotReadyStyle = TexFrameDeployReady != null
		? MakeTexBox(TexFrameDeployReady, modulate: Colors.White)
		: MakeFlatBox(new Color(0.24f, 0.20f, 0.34f, 0.88f), new Color(0.84f, 0.72f, 0.36f, 1f), 2, 12, 0, 0);
	private static readonly StyleBox CharSlotNotReadyStyle = TexFrameDeployReady != null
		? MakeTexBox(TexFrameDeployReady, modulate: new Color(0.84f, 0.82f, 0.86f, 0.96f))
		: MakeFlatBox(new Color(0.24f, 0.20f, 0.34f, 0.88f), new Color(0.84f, 0.72f, 0.36f, 1f), 2, 12, 0, 0);
	private static readonly StyleBox CharSlotLockedStyle = TexFrameDeployLocked != null
		? MakeTexBox(TexFrameDeployLocked, modulate: Colors.White)
		: MakeFlatBox(new Color(0.24f, 0.20f, 0.34f, 0.88f), new Color(0.84f, 0.72f, 0.36f, 1f), 2, 12, 0, 0);
	private static readonly Dictionary<int, (StyleBox Norm, StyleBox Pressed)> UpgradeCardStyleCache = new();

	private Control _root;
	private Control _fxLayer;

	// Top-left Tiền Lẻ counter
	private Control _cashCounterBox;
	private TextureRect _cashIconRect;
	private Label _cashCountLabel;

	// Top-center match status bar
	private Label _allyBaseTitleLabel;
	private Control _allyHpBarWrap;
	private ProgressBar _allyHpBar;
	private Label _allyHpText;
	private float _allyHpDamageFlash = 0f;
	private bool _allyHpLow = false;
	private float _allyHpLowPulseTime = 0f;
	private Label _enemyBaseTitleLabel;
	private ProgressBar _enemyHpBar;
	private Label _enemyHpText;
	private Label _timerLabel;
	private Label _phaseTagLabel;
	private Label _midControlLabel;

	// Top-right minimap & settings
	private TextureButton _settingsBtn;
	private BattleMinimap _minimap;

	// Banner & active buffs
	private Control _eventBanner;
	private Label _eventBannerLabel;
	private Tween _bannerTween;
	private HBoxContainer _activeBuffsRow;

	// Bottom-left radish producers
	private Control _redCardRoot;
	private ColorRect _redProgressFill;
	private Label _redCountLabel;
	private Label _redTimerLabel;
	private Control _whiteCardRoot;
	private ColorRect _whiteProgressFill;
	private Label _whiteCountLabel;
	private Label _whiteTimerLabel;
	private int _prevRedCount = -1;
	private int _prevWhiteCount = -1;

	// Bottom-center 5 character slots
	private readonly CharSlotWidgets[] _charSlots = new CharSlotWidgets[5];

	// Bottom-right upgrade button + drawer + 3 item slots
	private Button _upgradeToggleBtn;
	private bool _hasAffordableUpgrade = false;
	private float _upgradePulseTime = 0f;
	private float _tabPulseTime = 0f;
	private Control _upgradeDismissBackdrop;
	private Control _upgradeDrawer;
	private readonly Button[] _upgradeTabBtns = new Button[2];
	private int _activeUpgradeTab = 0;
	private readonly bool[] _tabHasAffordable = new bool[2];
	private readonly List<BattleUpgradeView> _cachedUpgradeViews = new();
	private readonly List<UpgradeCardWidgets> _upgradeCards = new();
	private bool _upgradeDrawerOpen = false;
	private Tween _upgradeDrawerTween;
	private readonly ItemSlotWidgets[] _itemSlots = new ItemSlotWidgets[3];

	// Off-screen edge threat alerts (cảnh báo rìa màn hình khi đang kéo camera xa Chợ Ta / Cờ Giữa)
	private Button _leftEdgeAlertBtn;
	private Label _leftEdgeAlertLabel;
	private bool _leftEdgeAlertUrgent = true;
	private Vector2 _leftEdgeAlertTarget;
	private Button _rightEdgeAlertBtn;
	private Label _rightEdgeAlertLabel;
	private Vector2 _rightEdgeAlertTarget;
	private float _edgeAlertPulseTime = 0f;

	// Modals
	private Control _defenseBranchModal;
	private HBoxContainer _defenseBranchCardsRow;
	private Tween _defenseBranchTween;
	private Control _pauseModal;
	private HSlider _pauseBgmSlider;
	private Label _pauseBgmValueLabel;
	private Button _pauseBgmSwitch;
	private HSlider _pauseSfxSlider;
	private Label _pauseSfxValueLabel;
	private Button _pauseSfxSwitch;
	private Button _pauseHapticSwitch;
	private bool _syncingPauseControls = false;
	private Button _surrenderBtn;
	private bool _surrenderArmed = false;
	private float _surrenderArmTimer = 0f;
	private int _surrenderArmSecShown = -1;
	private ulong _lastBaseDamageHapticMs = 0;
	private Control _resultModal;
	private TextureRect _resultBannerRect;
	private Label _resultTapHintLabel;
	private Tween _resultTween;
	private Tween _resultHintPulseTween;
	private bool _resultCanTapToExit = false;

	private readonly Dictionary<string, Texture2D> _texCache = new();
	private int _cachedRed = 0;
	private int _cachedWhite = 0;
	private bool _cachedUnlimitedRed = false;
	private bool _cachedUnlimitedWhite = false;

	// Bộ nhớ đệm tránh cấp phát chuỗi & ghi lại ThemeColorOverride lặp mỗi khung hình
	private int _lastAllyHp = int.MinValue;
	private int _lastAllyMaxHp = int.MinValue;
	private int _lastAllyLv = int.MinValue;
	private int _lastEnemyHp = int.MinValue;
	private int _lastEnemyMaxHp = int.MinValue;
	private int _lastEnemyLv = int.MinValue;
	private int _lastTimerSec = int.MinValue;
	private bool _lastTimerUnlimited = false;
	private bool _lastSuddenDeath = false;
	private int _lastMidFlagOwner = int.MinValue;
	private int _lastMatchCash = int.MinValue;
	private int _lastRedCount = int.MinValue;
	private int _lastMaxRed = int.MinValue;
	private int _lastRedTenths = int.MinValue;
	private bool _lastRedBoosted = false;
	private bool _lastUnlimitedRed = false;
	private int _lastWhiteCount = int.MinValue;
	private int _lastMaxWhite = int.MinValue;
	private int _lastWhiteTenths = int.MinValue;
	private bool _lastWhiteBoosted = false;
	private bool _lastUnlimitedWhite = false;

	public BattleMinimap Minimap => _minimap;

	public override void _Ready()
	{
		Layer = 10;
		ProcessMode = ProcessModeEnum.Always;
		MobileUiHelper.ConfigureMobileBackNavigation(this);
		MobileUiHelper.SetKeepScreenOn(true);
		BuildHudTree();
		ApplyDisplaySafeArea();
		MobileUiHelper.WatchSafeArea(this, ApplyDisplaySafeArea);
		if (GetViewport() != null)
		{
			GetViewport().SizeChanged += ApplyDisplaySafeArea;
		}
		AudioManager.Instance?.PlayBgm("battle");
	}

	public override void _ExitTree()
	{
		MobileUiHelper.SetKeepScreenOn(false);
		if (GetViewport() != null)
		{
			GetViewport().SizeChanged -= ApplyDisplaySafeArea;
		}
	}

	public override void _Notification(int what)
	{
		if (what != (int)NotificationWMGoBackRequest || !Visible || !IsInsideTree()) return;
		if (!MobileUiHelper.TryConsumeBackRequest()) return;

		if (_resultModal != null && _resultModal.Visible)
		{
			if (_resultCanTapToExit)
			{
				OnResultOverlayTapped();
			}
			return;
		}
		if (_defenseBranchModal != null && _defenseBranchModal.Visible)
		{
			HideDefenseBranchPicker();
			DefenseBranchModalClosed?.Invoke();
			return;
		}
		if (_upgradeDrawerOpen)
		{
			ToggleUpgradeDrawer(false);
			return;
		}
		TogglePauseModal(!(_pauseModal != null && _pauseModal.Visible));
	}

	private void ApplyDisplaySafeArea()
	{
		if (_root == null || !IsInstanceValid(_root)) return;
		Vector4 safe = MobileUiHelper.GetSafeAreaMargins(this);
		float leftExtra = MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 18f, extraGap: 6f, maxExtra: 72f);
		float rightExtra = MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 16f, extraGap: 6f, maxExtra: 72f);
		if (MobileUiHelper.IsMobilePlatform)
		{
			// Android thường báo safe.Z = 0 ở cạnh không có camera nhưng góc bo màn hình vẫn che minimap → ép lề tối thiểu 2 bên
			leftExtra = Mathf.Max(leftExtra, 30f);
			rightExtra = Mathf.Max(rightExtra, 34f);
		}
		float topExtra = safe.Y > 14f ? MobileUiHelper.ComputeExtraInset(safe.Y, builtInMargin: 10f, extraGap: 4f, maxExtra: 28f) : 0f;
		float bottomExtra = MobileUiHelper.ComputeExtraInset(safe.W, builtInMargin: 12f, extraGap: 4f, maxExtra: 28f);
		_root.OffsetLeft = leftExtra;
		_root.OffsetTop = topExtra;
		_root.OffsetRight = -rightExtra;
		_root.OffsetBottom = -bottomExtra;
	}

	public override void _Process(double delta)
	{
		if (_surrenderArmed)
		{
			_surrenderArmTimer -= (float)delta;
			if (_surrenderArmTimer <= 0f || _pauseModal == null || !_pauseModal.Visible)
			{
				ResetSurrenderConfirmation();
			}
			else if (_surrenderBtn != null && IsInstanceValid(_surrenderBtn))
			{
				int secLeft = Mathf.Clamp(Mathf.CeilToInt(_surrenderArmTimer), 1, 3);
				if (secLeft != _surrenderArmSecShown)
				{
					_surrenderArmSecShown = secLeft;
					_surrenderBtn.Text = $"Xác nhận ({secLeft}s)";
				}
			}
		}

		if (_upgradeToggleBtn == null || !IsInstanceValid(_upgradeToggleBtn)) return;

		// Hiệu ứng nhấp nháy phát sáng nhịp tim trên nút Nâng cấp khi đủ Tiền lẻ (thay thế chấm xanh lá cũ)
		bool shouldPulse = _hasAffordableUpgrade && !_upgradeDrawerOpen && Visible
			&& (_defenseBranchModal == null || !_defenseBranchModal.Visible)
			&& (_pauseModal == null || !_pauseModal.Visible)
			&& (_resultModal == null || !_resultModal.Visible);

		if (shouldPulse && !_upgradeToggleBtn.IsPressed())
		{
			_upgradePulseTime += (float)delta * 4.4f;
			float wave = 0.5f + 0.5f * Mathf.Sin(_upgradePulseTime);
			_upgradeToggleBtn.SelfModulate = new Color(1f + 0.26f * wave, 1f + 0.22f * wave, 1f + 0.04f * wave, 1f);
			_upgradeToggleBtn.PivotOffset = _upgradeToggleBtn.Size * 0.5f;
			float sc = 1f + 0.032f * wave;
			_upgradeToggleBtn.Scale = new Vector2(sc, sc);
		}
		else
		{
			if (!_upgradeDrawerOpen) _upgradePulseTime = 0f;
			if (_upgradeToggleBtn.SelfModulate != Colors.White)
			{
				_upgradeToggleBtn.SelfModulate = Colors.White;
			}
			if (!_upgradeToggleBtn.IsPressed() && _upgradeToggleBtn.Scale != Vector2.One)
			{
				_upgradeToggleBtn.Scale = Vector2.One;
			}
		}
		// Nếu khay nâng cấp đang mở và tab kia có mục đủ tiền mua -> nhấp nháy dịu trên nút tab kia để người chơi để ý
		if (_upgradeDrawerOpen && Visible)
		{
			_tabPulseTime += (float)delta * 4.2f;
			float tabWave = 0.5f + 0.5f * Mathf.Sin(_tabPulseTime);
			for (int t = 0; t < _upgradeTabBtns.Length; t++)
			{
				var tb = _upgradeTabBtns[t];
				if (tb == null || !IsInstanceValid(tb)) continue;
				if (t != _activeUpgradeTab && _tabHasAffordable[t])
				{
					tb.SelfModulate = new Color(1f + 0.24f * tabWave, 1f + 0.20f * tabWave, 1f + 0.04f * tabWave, 1f);
				}
				else if (tb.SelfModulate != Colors.White)
				{
					tb.SelfModulate = Colors.White;
				}
			}
		}
		else
		{
			_tabPulseTime = 0f;
		}

		// Nhấp nháy cảnh báo rìa màn hình (khi Chợ Ta bị đánh hoặc Cờ Giữa bị chiếm ngoài khung nhìn)
		bool anyEdgeAlert = Visible
			&& ((_leftEdgeAlertBtn != null && _leftEdgeAlertBtn.Visible) || (_rightEdgeAlertBtn != null && _rightEdgeAlertBtn.Visible));
		if (anyEdgeAlert)
		{
			_edgeAlertPulseTime += (float)delta * 5.6f;
			float ew = 0.5f + 0.5f * Mathf.Sin(_edgeAlertPulseTime);
			float esc = 1f + 0.045f * ew;
			if (_leftEdgeAlertBtn != null && _leftEdgeAlertBtn.Visible && !_leftEdgeAlertBtn.IsPressed())
			{
				_leftEdgeAlertBtn.PivotOffset = _leftEdgeAlertBtn.Size * 0.5f;
				_leftEdgeAlertBtn.Scale = new Vector2(esc, esc);
				_leftEdgeAlertBtn.SelfModulate = new Color(1f + 0.22f * ew, 1f + 0.14f * ew, 1f + 0.08f * ew, 1f);
			}
			if (_rightEdgeAlertBtn != null && _rightEdgeAlertBtn.Visible && !_rightEdgeAlertBtn.IsPressed())
			{
				_rightEdgeAlertBtn.PivotOffset = _rightEdgeAlertBtn.Size * 0.5f;
				_rightEdgeAlertBtn.Scale = new Vector2(esc, esc);
				_rightEdgeAlertBtn.SelfModulate = new Color(1f + 0.22f * ew, 1f + 0.16f * ew, 1f + 0.06f * ew, 1f);
			}
		}
		else
		{
			_edgeAlertPulseTime = 0f;
		}

		// Chớp đỏ nhẹ trên thanh HP Chợ Ta khi vừa bị đánh hoặc nhấp nháy cảnh báo khi máu dưới 30%
		if (_allyHpBarWrap != null && IsInstanceValid(_allyHpBarWrap))
		{
			if (_allyHpDamageFlash > 0f)
			{
				_allyHpDamageFlash = Mathf.Max(0f, _allyHpDamageFlash - (float)delta * 2.8f);
				float f = _allyHpDamageFlash;
				_allyHpBarWrap.Modulate = new Color(1f + 0.48f * f, 1f - 0.42f * f, 1f - 0.42f * f, 1f);
				_allyHpBarWrap.PivotOffset = _allyHpBarWrap.Size * 0.5f;
				float jolt = 1f + 0.032f * f;
				_allyHpBarWrap.Scale = new Vector2(jolt, jolt);
			}
			else if (_allyHpLow && Visible)
			{
				_allyHpLowPulseTime += (float)delta * 5.2f;
				float lw = 0.5f + 0.5f * Mathf.Sin(_allyHpLowPulseTime);
				_allyHpBarWrap.Modulate = new Color(1f + 0.34f * lw, 1f - 0.30f * lw, 1f - 0.30f * lw, 1f);
				_allyHpBarWrap.Scale = Vector2.One;
			}
			else
			{
				_allyHpLowPulseTime = 0f;
				if (_allyHpBarWrap.Modulate != Colors.White) _allyHpBarWrap.Modulate = Colors.White;
				if (_allyHpBarWrap.Scale != Vector2.One) _allyHpBarWrap.Scale = Vector2.One;
			}
		}
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (!Visible || @event is not InputEventKey key || !key.Pressed || key.Echo) return;

		if (_resultModal != null && _resultModal.Visible)
		{
			if (_resultCanTapToExit && (key.Keycode == Key.Escape || key.Keycode == Key.Enter || key.Keycode == Key.KpEnter || key.Keycode == Key.Space))
			{
				OnResultOverlayTapped();
				GetViewport().SetInputAsHandled();
			}
			return;
		}

		if (key.Keycode == Key.Escape)
		{
			if (_defenseBranchModal != null && _defenseBranchModal.Visible)
			{
				HideDefenseBranchPicker();
				DefenseBranchModalClosed?.Invoke();
				GetViewport().SetInputAsHandled();
				return;
			}
			if (_upgradeDrawerOpen)
			{
				ToggleUpgradeDrawer(false);
			}
			else
			{
				TogglePauseModal(!(_pauseModal != null && _pauseModal.Visible));
			}
			GetViewport().SetInputAsHandled();
			return;
		}

		if (_defenseBranchModal != null && _defenseBranchModal.Visible) return;
		if (_pauseModal != null && _pauseModal.Visible) return;
		if (_resultModal != null && _resultModal.Visible) return;

		int charSlot = key.Keycode switch
		{
			Key.Key1 => 0,
			Key.Key2 => 1,
			Key.Key3 => 2,
			Key.Key4 => 3,
			Key.Key5 => 4,
			_ => -1
		};
		if (charSlot >= 0)
		{
			CharacterSlotPressed?.Invoke(charSlot);
			GetViewport().SetInputAsHandled();
			return;
		}

		int itemSlot = key.Keycode switch
		{
			Key.Q => 0,
			Key.W => 1,
			Key.E => 2,
			_ => -1
		};
		if (itemSlot >= 0)
		{
			ItemSlotPressed?.Invoke(itemSlot);
			GetViewport().SetInputAsHandled();
			return;
		}

		if (key.Keycode == Key.U)
		{
			ToggleUpgradeDrawer(!_upgradeDrawerOpen);
			GetViewport().SetInputAsHandled();
		}
	}

	public Vector2 GetCashIconScreenCenter()
	{
		if (_cashIconRect != null && IsInstanceValid(_cashIconRect))
		{
			Rect2 rect = _cashIconRect.GetGlobalRect();
			if (rect.Size.X > 1f && rect.Size.Y > 1f)
			{
				return rect.GetCenter();
			}
		}
		return new Vector2(60f, 50f);
	}

	public void PulseCashCounter()
	{
		PulseControl(_cashCounterBox, 1.10f);
		if (_cashCountLabel != null && IsInstanceValid(_cashCountLabel))
		{
			var tw = _cashCountLabel.CreateTween();
			_cashCountLabel.AddThemeColorOverride("font_color", new Color(0.68f, 1f, 0.56f, 1f));
			tw.TweenInterval(0.14f);
			tw.TweenCallback(Callable.From(() =>
			{
				if (IsInstanceValid(_cashCountLabel))
				{
					_cashCountLabel.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.78f, 1f));
				}
			}));
		}
	}

	/// <summary>
	/// Hiệu ứng tờ Tiền Lẻ rơi từ vị trí địch bị hạ trên map, chạm nảy xuống đất rồi bay cong lượn thẳng vào ví Tiền Lẻ góc trên trái.
	/// </summary>
	public void SpawnFlyingBillFromWorld(Vector2 worldPos, int rewardAmount, bool showRewardPopup = true)
	{
		if (_fxLayer == null || !IsInstanceValid(_fxLayer) || !Visible) return;

		Viewport vp = GetViewport();
		if (vp == null) return;

		Vector2 viewSize = vp.GetVisibleRect().Size;
		Vector2 screenPos = vp.GetCanvasTransform() * worldPos;
		screenPos = new Vector2(
			Mathf.Clamp(screenPos.X, 72f, Mathf.Max(140f, viewSize.X - 72f)),
			Mathf.Clamp(screenPos.Y, 120f, Mathf.Max(220f, viewSize.Y - 190f))
		);

		int billCount = rewardAmount >= 22 ? 2 : 1;
		for (int i = 0; i < billCount; i++)
		{
			float delay = i * 0.16f;
			bool popupThisBill = showRewardPopup && i == 0;
			SpawnSingleBillVisual(screenPos, rewardAmount, delay, popupThisBill);
		}
	}

	private void SpawnSingleBillVisual(Vector2 originScreen, int rewardAmount, float startDelay, bool showPopup)
	{
		const float billSize = 66f;
		var bill = new TextureRect
		{
			Texture = TexBillSingle ?? TexCashTienLe,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Size = new Vector2(billSize, billSize),
			PivotOffset = new Vector2(billSize * 0.5f, billSize * 0.5f),
			Scale = new Vector2(0.28f, 0.28f),
			Modulate = new Color(1f, 1f, 1f, 0f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};

		ShaderMaterial flutterMat = null;
		if (BillFlutterShader != null)
		{
			flutterMat = new ShaderMaterial { Shader = BillFlutterShader };
			flutterMat.SetShaderParameter("phase_offset", (float)GD.RandRange(0.0, 6.283));
			flutterMat.SetShaderParameter("wave_amp", 0.044f);
			flutterMat.SetShaderParameter("wave_speed", 6.8f);
			flutterMat.SetShaderParameter("twist_amount", 0.085f);
			flutterMat.SetShaderParameter("glint_strength", 0.24f);
			bill.Material = flutterMat;
		}
		_fxLayer.AddChild(bill);

		float swayDir = GD.Randf() >= 0.5f ? 1f : -1f;
		float spreadX = (float)GD.RandRange(-28.0, 28.0);
		float spreadY = (float)GD.RandRange(-8.0, 16.0);
		Vector2 startCenter = originScreen + new Vector2(spreadX * 0.25f, -24f);
		Vector2 apexCenter = originScreen + new Vector2(spreadX * 0.55f + swayDir * 16f, -92f);
		Vector2 landCenter = originScreen + new Vector2(spreadX + swayDir * 20f, 28f + spreadY);
		Vector2 half = new Vector2(billSize * 0.5f, billSize * 0.5f);

		bill.Position = startCenter - half;
		bill.Rotation = -0.35f * swayDir;

		// Tạo điểm uốn cong chữ S tự nhiên cho pha bay về ví
		float lateralArcSign = GD.Randf() >= 0.5f ? 1f : -1f;
		int nextSparkleIdx = 0;

		var tw = bill.CreateTween();
		if (startDelay > 0.001f)
		{
			tw.TweenInterval(startDelay);
		}

		// Pha 1 (0.92s): Tờ tiền bật bung lên khỏi địch rồi rơi lả tả chao đảo chậm rãi như tờ giấy thật trong gió
		tw.TweenMethod(Callable.From<float>(t =>
		{
			if (!IsInstanceValid(bill)) return;

			bill.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(t * 5.0f, 0f, 1f));

			if (t < 0.28f)
			{
				// Bật vồng lên đỉnh
				float u = t / 0.28f;
				float easeOut = 1f - (1f - u) * (1f - u);
				Vector2 pos = startCenter.Lerp(apexCenter, easeOut);
				float sc = Mathf.Lerp(0.28f, 1.08f, easeOut);
				bill.Position = pos - half;
				bill.Scale = new Vector2(sc, sc * (0.90f + 0.12f * Mathf.Sin(u * Mathf.Pi)));
				bill.Rotation = Mathf.Lerp(-0.38f * swayDir, 0.28f * swayDir, easeOut);
			}
			else
			{
				// Rơi chao đảo êm kiểu lá rơi xuống mặt đường
				float u = (t - 0.28f) / 0.72f;
				float fallEase = u * u * (2.15f - 1.15f * u);
				float swayWave = Mathf.Sin(u * Mathf.Pi * 2.1f) * 34f * (1f - u * 0.45f) * swayDir;
				Vector2 basePos = apexCenter.Lerp(landCenter, fallEase);
				Vector2 pos = new Vector2(basePos.X + swayWave, basePos.Y - Mathf.Sin(u * Mathf.Pi * 2.1f) * 5f);

				bill.Position = pos - half;
				bill.Rotation = Mathf.Cos(u * Mathf.Pi * 2.1f) * 0.44f * swayDir * (1f - u * 0.42f);
				float flipSquash = 0.84f + 0.18f * Mathf.Abs(Mathf.Cos(u * Mathf.Pi * 2.1f));
				float baseSc = Mathf.Lerp(1.06f, 0.98f, u);
				bill.Scale = new Vector2(baseSc, baseSc * flipSquash);

				if (flutterMat != null)
				{
					flutterMat.SetShaderParameter("wave_amp", Mathf.Lerp(0.044f, 0.014f, u));
				}
			}
		}), 0f, 1f, 0.92f);

		// Pha 2 (0.22s): Đáp êm trên mặt đường + lóe ánh sáng vàng nhẹ cho người chơi nhìn rõ
		tw.TweenCallback(Callable.From(() =>
		{
			if (flutterMat != null)
			{
				flutterMat.SetShaderParameter("wave_amp", 0.012f);
				flutterMat.SetShaderParameter("glint_strength", 0.58f);
			}
		}));
		tw.TweenInterval(0.22f);

		// Pha 3 (1.15s): Bay uốn lượn hình chữ S khoan thai thẳng vào ví Tiền Lẻ góc trên trái
		tw.TweenCallback(Callable.From(() =>
		{
			if (flutterMat != null)
			{
				flutterMat.SetShaderParameter("wave_amp", 0.050f);
				flutterMat.SetShaderParameter("wave_speed", 9.2f);
				flutterMat.SetShaderParameter("twist_amount", 0.105f);
				flutterMat.SetShaderParameter("glint_strength", 0.42f);
			}
		}));
		tw.TweenMethod(Callable.From<float>(t =>
		{
			if (!IsInstanceValid(bill)) return;

			Vector2 p0 = landCenter;
			Vector2 p3 = GetCashIconScreenCenter();
			Vector2 dir = p3 - p0;
			float dist = Mathf.Max(80f, dir.Length());
			Vector2 fwd = dir / dist;
			Vector2 perp = new Vector2(-fwd.Y, fwd.X);

			// Hai điểm điều khiển tạo đường cong chữ S uốn mềm thay vì đường thẳng cứng
			Vector2 p1 = p0 + fwd * (dist * 0.28f) + new Vector2(0f, -Mathf.Clamp(dist * 0.22f, 70f, 165f)) + perp * (54f * lateralArcSign);
			Vector2 p2 = p0 + fwd * (dist * 0.72f) + new Vector2(0f, -Mathf.Clamp(dist * 0.15f, 40f, 118f)) - perp * (46f * lateralArcSign);
			p1.Y = Mathf.Max(34f, p1.Y);
			p2.Y = Mathf.Max(30f, p2.Y);

			// Gia tốc mượt: khởi bay thong thả rồi uốn hút gọn vào ví
			float e = t * t * (2.6f - 1.6f * t);
			float inv = 1f - e;
			Vector2 cubicPos = (inv * inv * inv * p0)
				+ (3f * inv * inv * e * p1)
				+ (3f * inv * e * e * p2)
				+ (e * e * e * p3);

			float ribbonWave = Mathf.Sin(t * Mathf.Pi * 2.5f) * 24f * (1f - e) * swayDir;
			Vector2 finalPos = cubicPos + perp * ribbonWave;

			Vector2 tangent = (3f * inv * inv * (p1 - p0)) + (6f * inv * e * (p2 - p1)) + (3f * e * e * (p3 - p2));
			float bankAngle = Mathf.Clamp(tangent.Y / Mathf.Max(140f, Mathf.Abs(tangent.X) + 140f), -0.55f, 0.55f);
			float flutterRot = Mathf.Sin(t * Mathf.Pi * 3.4f) * 0.34f * (1f - e * 0.4f);

			bill.Position = finalPos - half;
			bill.Rotation = bankAngle + flutterRot;

			float baseSc = Mathf.Lerp(1.02f, 0.44f, e);
			float wingRoll = 0.78f + 0.22f * Mathf.Abs(Mathf.Cos(t * Mathf.Pi * 3.0f));
			bill.Scale = new Vector2(baseSc, baseSc * wingRoll);

			// Thả 6 hạt lấp lánh vàng-xanh nhỏ dọc đường bay
			if (nextSparkleIdx < 6 && t >= 0.12f + nextSparkleIdx * 0.14f)
			{
				nextSparkleIdx++;
				SpawnBillSparkle(finalPos);
			}
		}), 0f, 1f, 1.15f);

		tw.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(bill)) bill.QueueFree();
			if (!IsInstanceValid(this)) return;
			PulseCashCounter();
			if (showPopup && rewardAmount > 0)
			{
				SpawnCashArrivalPopup(rewardAmount);
			}
		}));
	}

	private void SpawnBillSparkle(Vector2 screenCenter)
	{
		if (_fxLayer == null || !IsInstanceValid(_fxLayer)) return;
		const float sz = 9f;
		var dot = new ColorRect
		{
			Color = GD.Randf() > 0.45f ? new Color(1f, 0.94f, 0.46f, 0.92f) : new Color(0.68f, 1f, 0.56f, 0.90f),
			Size = new Vector2(sz, sz),
			PivotOffset = new Vector2(sz * 0.5f, sz * 0.5f),
			Position = screenCenter - new Vector2(sz * 0.5f, sz * 0.5f) + new Vector2((float)GD.RandRange(-8, 8), (float)GD.RandRange(-8, 8)),
			Rotation = Mathf.Pi * 0.25f,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_fxLayer.AddChild(dot);

		var tw = dot.CreateTween().SetParallel(true);
		tw.TweenProperty(dot, "position:y", dot.Position.Y + 14f, 0.34f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(dot, "scale", Vector2.Zero, 0.34f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.TweenProperty(dot, "modulate:a", 0f, 0.34f);
		tw.Chain().TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(dot)) dot.QueueFree();
		}));
	}

	private void SpawnCashArrivalPopup(int amount)
	{
		if (_fxLayer == null || !IsInstanceValid(_fxLayer)) return;
		Vector2 anchor = GetCashIconScreenCenter() + new Vector2(158f, -8f);
		var lbl = MakeLabel($"+{amount}", new Color(0.64f, 1f, 0.52f, 1f), 26, outline: 5);
		lbl.Position = anchor;
		_fxLayer.AddChild(lbl);

		var tw = lbl.CreateTween().SetParallel(true);
		tw.TweenProperty(lbl, "position:y", anchor.Y - 34f, 0.52f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(lbl, "modulate:a", 0f, 0.30f).SetDelay(0.24f);
		tw.Chain().TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(lbl)) lbl.QueueFree();
		}));
	}

	public void BindCharacterLineup(IReadOnlyList<CharacterProfile> lineup)
	{
		for (int i = 0; i < _charSlots.Length; i++)
		{
			var slot = _charSlots[i];
			if (slot == null) continue;

			CharacterProfile profile = lineup != null && i < lineup.Count ? lineup[i] : null;
			slot.Profile = profile;
			slot.IsLocked = profile == null;

			foreach (Node c in slot.CostRow.GetChildren()) c.QueueFree();

			if (profile == null)
			{
				slot.Portrait.Visible = false;
				slot.CostRow.Visible = false;
				slot.NameLabel.Visible = false;
				slot.HotkeyLabel.Visible = false;
				slot.DimOverlay.Visible = false;
				slot.CooldownFill.Visible = false;
				slot.CooldownLabel.Visible = false;
				slot.IsOnCooldown = false;
				slot.IsActiveOnFieldCap = false;
				slot.RootBtn.Disabled = true;
				ApplyCharSlotStyle(slot.RootBtn, ready: false, locked: true);
				continue;
			}

			slot.Portrait.Visible = true;
			slot.Portrait.Texture = CharacterVisualCatalog.GetPortraitTexture(profile.Id) ?? TexAvatar;
			slot.Portrait.Modulate = CharacterVisualCatalog.GetEffectiveTint(profile);
			slot.CostRow.Visible = true;
			slot.NameLabel.Visible = true;
			slot.HotkeyLabel.Visible = !MobileUiHelper.IsMobilePlatform;
			slot.NameLabel.Text = ShortenCharacterName(profile.Name);
			slot.NameLabel.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
			slot.IsOnCooldown = false;
			slot.IsActiveOnFieldCap = false;
			slot.CooldownFill.Visible = false;
			slot.CooldownLabel.Visible = false;
			slot.RootBtn.Disabled = false;

			// Chi phí Củ cải Đỏ / Trắng nằm trực tiếp trong dải cuộn giấy có sẵn dưới chân khung tre
			if (profile.RedRadishCost > 0)
			{
				AddCostPillItem(slot.CostRow, profile.RedRadishCost, TexRadishRed, new Color(0.76f, 0.12f, 0.14f, 1f));
			}
			if (profile.RedRadishCost > 0 && profile.WhiteRadishCost > 0)
			{
				slot.CostRow.AddChild(MakeLabel("/", new Color(0.32f, 0.18f, 0.10f, 0.92f), 20, outline: 0));
			}
			if (profile.WhiteRadishCost > 0)
			{
				AddCostPillItem(slot.CostRow, profile.WhiteRadishCost, TexRadishWhite, new Color(0.14f, 0.34f, 0.56f, 1f));
			}
		}

		RefreshCharacterAffordability();
	}

	public void UpdateRadishState(
		int redCount, int maxRed, float redProgress, float redRemainingSec, bool unlimitedRed, bool redBoosted,
		int whiteCount, int maxWhite, float whiteProgress, float whiteRemainingSec, bool unlimitedWhite, bool whiteBoosted)
	{
		_cachedRed = redCount;
		_cachedWhite = whiteCount;
		_cachedUnlimitedRed = unlimitedRed;
		_cachedUnlimitedWhite = unlimitedWhite;

		if (_redCountLabel != null && (redCount != _lastRedCount || maxRed != _lastMaxRed || unlimitedRed != _lastUnlimitedRed))
		{
			_redCountLabel.Text = unlimitedRed ? "∞" : $"{redCount}/{maxRed}";
		}
		int redTenths = unlimitedRed ? -2 : (redCount >= maxRed ? -1 : Mathf.Max(0, Mathf.RoundToInt(redRemainingSec * 10f)));
		if (_redTimerLabel != null && (redTenths != _lastRedTenths || redBoosted != _lastRedBoosted || unlimitedRed != _lastUnlimitedRed))
		{
			_redTimerLabel.Text = unlimitedRed ? "Tối đa" : (redCount >= maxRed ? "Đầy" : $"{redRemainingSec:0.0}s");
			if (redBoosted != _lastRedBoosted || _lastRedTenths == int.MinValue)
			{
				_redTimerLabel.AddThemeColorOverride("font_color", redBoosted ? new Color(1f, 0.92f, 0.32f, 1f) : new Color(1f, 0.98f, 0.92f, 1f));
			}
		}
		UpdateVerticalFill(_redProgressFill, redProgress, new Color(0.92f, 0.28f, 0.24f, redBoosted ? 0.38f : 0.24f));

		if (_whiteCountLabel != null && (whiteCount != _lastWhiteCount || maxWhite != _lastMaxWhite || unlimitedWhite != _lastUnlimitedWhite))
		{
			_whiteCountLabel.Text = unlimitedWhite ? "∞" : $"{whiteCount}/{maxWhite}";
		}
		int whiteTenths = unlimitedWhite ? -2 : (whiteCount >= maxWhite ? -1 : Mathf.Max(0, Mathf.RoundToInt(whiteRemainingSec * 10f)));
		if (_whiteTimerLabel != null && (whiteTenths != _lastWhiteTenths || whiteBoosted != _lastWhiteBoosted || unlimitedWhite != _lastUnlimitedWhite))
		{
			_whiteTimerLabel.Text = unlimitedWhite ? "Tối đa" : (whiteCount >= maxWhite ? "Đầy" : $"{whiteRemainingSec:0.0}s");
			if (whiteBoosted != _lastWhiteBoosted || _lastWhiteTenths == int.MinValue)
			{
				_whiteTimerLabel.AddThemeColorOverride("font_color", whiteBoosted ? new Color(0.62f, 0.96f, 1f, 1f) : new Color(0.96f, 0.98f, 1f, 1f));
			}
		}
		UpdateVerticalFill(_whiteProgressFill, whiteProgress, new Color(0.46f, 0.84f, 0.98f, whiteBoosted ? 0.38f : 0.22f));

		bool affordabilityDirty = redCount != _lastRedCount || whiteCount != _lastWhiteCount
			|| unlimitedRed != _lastUnlimitedRed || unlimitedWhite != _lastUnlimitedWhite;

		_lastRedCount = redCount;
		_lastMaxRed = maxRed;
		_lastRedTenths = redTenths;
		_lastRedBoosted = redBoosted;
		_lastUnlimitedRed = unlimitedRed;
		_lastWhiteCount = whiteCount;
		_lastMaxWhite = maxWhite;
		_lastWhiteTenths = whiteTenths;
		_lastWhiteBoosted = whiteBoosted;
		_lastUnlimitedWhite = unlimitedWhite;

		if (_prevRedCount >= 0 && redCount > _prevRedCount) PulseControl(_redCardRoot);
		if (_prevWhiteCount >= 0 && whiteCount > _prevWhiteCount) PulseControl(_whiteCardRoot);
		_prevRedCount = redCount;
		_prevWhiteCount = whiteCount;

		if (affordabilityDirty)
		{
			RefreshCharacterAffordability();
		}
	}

	public void UpdateCharacterCooldown(int charId, float remaining, float total)
	{
		for (int i = 0; i < _charSlots.Length; i++)
		{
			var slot = _charSlots[i];
			if (slot?.Profile == null || slot.Profile.Id != charId) continue;

			bool onCd = remaining > 0.02f && total > 0.01f;
			slot.IsOnCooldown = onCd;
			if (onCd)
			{
				float ratio = Mathf.Clamp(remaining / total, 0f, 1f);
				slot.CooldownFill.Color = new Color(0.04f, 0.03f, 0.08f, 0.66f);
				slot.CooldownFill.SetAnchorAndOffset(Side.Top, 1f - ratio, 0f);
				slot.CooldownFill.SetAnchorAndOffset(Side.Bottom, 1f, 0f);
				slot.CooldownFill.Visible = true;

				slot.CooldownLabel.AddThemeFontSizeOverride("font_size", 40);
				slot.CooldownLabel.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.48f, 1f));
				slot.CooldownLabel.Text = remaining >= 1f ? $"{Mathf.CeilToInt(remaining)}s" : $"{remaining:0.0}s";
				slot.CooldownLabel.Visible = true;
			}
			else
			{
				ApplyCharacterActiveCapOverlay(slot);
			}
			RefreshSingleCharacterStyle(slot);
		}
	}

	/// <summary>
	/// Cập nhật trạng thái giới hạn đơn vị duy nhất trên sân (ví dụ: Tý Chuột chỉ tối đa 1 con hoạt động cùng lúc).
	/// Hồi chiêu 7.5s vẫn đếm ngược ưu tiên trước; khi hết hồi chiêu mà Tý Chuột cũ chưa xong chuyến sẽ hiện "Đang trên sân".
	/// </summary>
	public void UpdateCharacterActiveCap(int charId, bool isActiveOnField)
	{
		for (int i = 0; i < _charSlots.Length; i++)
		{
			var slot = _charSlots[i];
			if (slot?.Profile == null || slot.Profile.Id != charId) continue;
			if (slot.IsActiveOnFieldCap == isActiveOnField) continue;

			slot.IsActiveOnFieldCap = isActiveOnField;
			if (!slot.IsOnCooldown)
			{
				ApplyCharacterActiveCapOverlay(slot);
			}
			RefreshSingleCharacterStyle(slot);
		}
	}

	private static void ApplyCharacterActiveCapOverlay(CharSlotWidgets slot)
	{
		if (slot.IsActiveOnFieldCap)
		{
			slot.CooldownFill.Color = new Color(0.05f, 0.14f, 0.10f, 0.58f);
			slot.CooldownFill.SetAnchorAndOffset(Side.Top, 0f, 0f);
			slot.CooldownFill.SetAnchorAndOffset(Side.Bottom, 1f, 0f);
			slot.CooldownFill.Visible = true;

			slot.CooldownLabel.AddThemeFontSizeOverride("font_size", 24);
			slot.CooldownLabel.AddThemeColorOverride("font_color", new Color(0.72f, 1f, 0.76f, 1f));
			slot.CooldownLabel.Text = "Đang\ntrên sân";
			slot.CooldownLabel.Visible = true;
		}
		else
		{
			slot.CooldownFill.Visible = false;
			slot.CooldownLabel.Visible = false;
		}
	}

	public void UpdateMatchHeader(
		int allyHp, int allyMaxHp, int allyMarketLv,
		int enemyHp, int enemyMaxHp, int enemyMarketLv,
		float remainingSeconds, bool isSuddenDeath, int midFlagOwner)
	{
		if (_allyBaseTitleLabel != null && allyMarketLv != _lastAllyLv)
		{
			_lastAllyLv = allyMarketLv;
			_allyBaseTitleLabel.Text = $"Chợ Ta · Lv{allyMarketLv}";
		}
		if (allyHp != _lastAllyHp || allyMaxHp != _lastAllyMaxHp)
		{
			_lastAllyHp = allyHp;
			_lastAllyMaxHp = allyMaxHp;
			if (_allyHpBar != null)
			{
				_allyHpBar.MaxValue = Mathf.Max(1, allyMaxHp);
				_allyHpBar.Value = Mathf.Clamp(allyHp, 0, allyMaxHp);
			}
			_allyHpLow = allyMaxHp > 0 && allyHp > 0 && ((float)allyHp / allyMaxHp) <= 0.30f;
			if (_allyHpText != null) _allyHpText.Text = $"{Mathf.Max(0, allyHp)}/{allyMaxHp}";
		}

		if (_enemyBaseTitleLabel != null && enemyMarketLv != _lastEnemyLv)
		{
			_lastEnemyLv = enemyMarketLv;
			_enemyBaseTitleLabel.Text = $"Chợ Địch · Lv{enemyMarketLv}";
		}
		if (enemyHp != _lastEnemyHp || enemyMaxHp != _lastEnemyMaxHp)
		{
			_lastEnemyHp = enemyHp;
			_lastEnemyMaxHp = enemyMaxHp;
			if (_enemyHpBar != null)
			{
				_enemyHpBar.MaxValue = Mathf.Max(1, enemyMaxHp);
				_enemyHpBar.Value = Mathf.Clamp(enemyHp, 0, enemyMaxHp);
			}
			if (_enemyHpText != null) _enemyHpText.Text = $"{Mathf.Max(0, enemyHp)}/{enemyMaxHp}";
		}

		bool isUnlimitedTime = remainingSeconds < 0f;
		int totalSec = isUnlimitedTime ? -1 : Mathf.Max(0, Mathf.CeilToInt(remainingSeconds));
		if (_timerLabel != null && (totalSec != _lastTimerSec || isUnlimitedTime != _lastTimerUnlimited || isSuddenDeath != _lastSuddenDeath))
		{
			bool colorDirty = isSuddenDeath != _lastSuddenDeath || isUnlimitedTime != _lastTimerUnlimited || _lastTimerSec == int.MinValue;
			_lastTimerSec = totalSec;
			_lastTimerUnlimited = isUnlimitedTime;
			_lastSuddenDeath = isSuddenDeath;

			if (isUnlimitedTime)
			{
				_timerLabel.Text = "∞";
				if (colorDirty) _timerLabel.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.92f, 1f));
			}
			else
			{
				int mins = totalSec / 60;
				int secs = totalSec % 60;
				_timerLabel.Text = $"{mins:00}:{secs:00}";
				if (colorDirty)
				{
					_timerLabel.AddThemeColorOverride("font_color", isSuddenDeath
						? new Color(1f, 0.88f, 0.24f, 1f)
						: new Color(1f, 0.98f, 0.92f, 1f));
				}
			}
		}

		if (_phaseTagLabel != null)
		{
			bool showTag = !isUnlimitedTime && isSuddenDeath;
			if (_phaseTagLabel.Visible != showTag) _phaseTagLabel.Visible = showTag;
		}

		if (_midControlLabel != null && midFlagOwner != _lastMidFlagOwner)
		{
			_lastMidFlagOwner = midFlagOwner;
			(_midControlLabel.Text, Color col) = midFlagOwner switch
			{
				> 0 => ("Cờ: Chợ Ta +20%", new Color(0.45f, 0.90f, 1f, 1f)),
				< 0 => ("Cờ: Chợ Địch", new Color(1f, 0.50f, 0.46f, 1f)),
				_ => ("Cờ Giữa", new Color(1f, 0.92f, 0.56f, 0.98f))
			};
			_midControlLabel.AddThemeColorOverride("font_color", col);
		}
	}

	public void UpdateMatchGoldAndUpgrades(int matchCash, IReadOnlyList<BattleUpgradeView> upgrades)
	{
		if (_cashCountLabel != null && matchCash != _lastMatchCash)
		{
			_lastMatchCash = matchCash;
			_cashCountLabel.Text = matchCash.ToString("N0");
		}

		_cachedUpgradeViews.Clear();
		_tabHasAffordable[0] = false;
		_tabHasAffordable[1] = false;
		bool anyAffordable = false;

		if (upgrades != null)
		{
			for (int i = 0; i < upgrades.Count; i++)
			{
				var u = upgrades[i];
				_cachedUpgradeViews.Add(u);
				bool ready = u.IsActiveSkill
					? (u.CooldownRemaining <= 0.05f && u.CanAfford)
					: (!u.IsMaxed && u.CanAfford);
				if (ready)
				{
					anyAffordable = true;
					int tg = Mathf.Clamp(u.TabGroup, 0, 1);
					_tabHasAffordable[tg] = true;
				}
			}
		}

		_hasAffordableUpgrade = anyAffordable;
		if (_upgradeDrawerOpen)
		{
			RefreshUpgradeCardsForActiveTab();
		}
	}

	private void SetActiveUpgradeTab(int tabIdx)
	{
		int next = Mathf.Clamp(tabIdx, 0, 1);
		if (next != _activeUpgradeTab)
		{
			AudioManager.Instance?.PlayTabSwitchSfx();
		}
		_activeUpgradeTab = next;
		RefreshUpgradeTabStyles();
		RefreshUpgradeCardsForActiveTab();
	}

	private void RefreshUpgradeTabStyles()
	{
		for (int t = 0; t < _upgradeTabBtns.Length; t++)
		{
			var btn = _upgradeTabBtns[t];
			if (btn == null || !IsInstanceValid(btn)) continue;
			bool active = t == _activeUpgradeTab;
			// Tab cùng họ nút lục giác viền vàng với nút Nâng cấp & nút đóng (không còn viên thuốc nhựa bóng)
			Color tint = active ? Colors.White : new Color(0.56f, 0.50f, 0.44f, 0.96f);
			ApplyNoHoverStyles(btn, MakeHexBox(TexHexAmber, tint), MakeHexBox(TexHexAmber, tint.Darkened(0.10f)));
			Color fontCol = active ? new Color(1f, 0.98f, 0.90f, 1f) : new Color(0.88f, 0.82f, 0.74f, 0.92f);
			btn.AddThemeColorOverride("font_color", fontCol);
			btn.AddThemeColorOverride("font_hover_color", fontCol);
			btn.AddThemeColorOverride("font_hover_pressed_color", fontCol);
			btn.AddThemeColorOverride("font_pressed_color", fontCol);
			btn.AddThemeColorOverride("font_focus_color", fontCol);
			if (active) btn.SelfModulate = Colors.White;
		}
	}

	private void RefreshUpgradeCardsForActiveTab()
	{
		int slot = 0;
		for (int i = 0; i < _cachedUpgradeViews.Count && slot < _upgradeCards.Count; i++)
		{
			var data = _cachedUpgradeViews[i];
			if (data.TabGroup != _activeUpgradeTab) continue;

			var card = _upgradeCards[slot++];
			card.RootBtn.Visible = true;
			card.Id = data.Id;
			card.IconRect.Texture = LoadCachedTex(data.IconPath);
			card.TitleLabel.Text = data.Title;
			card.EffectLabel.Text = data.EffectText;

			if (data.IsActiveSkill)
			{
				bool onCd = data.CooldownRemaining > 0.05f;
				card.LevelLabel.Text = onCd ? $"Hồi {Mathf.CeilToInt(data.CooldownRemaining)}s" : "Chủ động";
				card.LevelLabel.AddThemeColorOverride("font_color", new Color(0.70f, 0.16f, 0.14f, 1f));
				card.PriceLabel.Text = onCd ? "Đang hồi" : data.GoldCost.ToString("N0");
				if (card.PriceIcon != null) card.PriceIcon.Visible = !onCd;
				card.CooldownMask.Visible = onCd;
				card.RootBtn.Disabled = onCd || !data.CanAfford;
				int styleKey = (!onCd && data.CanAfford) ? 3 : 4;
				if (card.LastStyleKey != styleKey)
				{
					card.LastStyleKey = styleKey;
					ApplyUpgradeCardStyle(card.RootBtn, affordable: !onCd && data.CanAfford, maxed: false, isSkill: true);
				}
			}
			else
			{
				card.CooldownMask.Visible = false;
				card.LevelLabel.Text = data.IsMaxed ? "Tối đa" : $"Lv {data.Level}/{data.MaxLevel}";
				card.LevelLabel.AddThemeColorOverride("font_color", new Color(0.14f, 0.50f, 0.24f, 1f));
				card.PriceLabel.Text = data.IsMaxed ? "Tối đa" : data.GoldCost.ToString("N0");
				if (card.PriceIcon != null) card.PriceIcon.Visible = !data.IsMaxed;
				card.RootBtn.Disabled = data.IsMaxed || !data.CanAfford;
				int styleKey = data.IsMaxed ? 0 : (data.CanAfford ? 1 : 2);
				if (card.LastStyleKey != styleKey)
				{
					card.LastStyleKey = styleKey;
					ApplyUpgradeCardStyle(card.RootBtn, affordable: !data.IsMaxed && data.CanAfford, maxed: data.IsMaxed, isSkill: false);
				}
			}
		}

		for (int k = slot; k < _upgradeCards.Count; k++)
		{
			_upgradeCards[k].RootBtn.Visible = false;
		}
	}

	public void UpdateItemSlots(IReadOnlyList<BattleItemView> items)
	{
		for (int i = 0; i < _itemSlots.Length; i++)
		{
			var slot = _itemSlots[i];
			if (slot == null) continue;

			BattleItemView data = items != null && i < items.Count ? items[i] : null;
			if (data == null || string.IsNullOrEmpty(data.ItemId))
			{
				slot.IconRect.Visible = false;
				slot.QtyLabel.Text = "";
				slot.UsesLabel.Text = "";
				slot.NameLabel.Text = "Trống";
				slot.CooldownOverlay.Visible = false;
				slot.CooldownLabel.Visible = false;
				slot.ActiveGlowBorder.Visible = false;
				slot.RootBtn.Disabled = true;
				slot.LastOverlayMode = -1;
				continue;
			}

			slot.IconRect.Visible = true;
			slot.IconRect.Texture = LoadCachedTex(data.IconPath);
			slot.IconRect.Modulate = data.IconTint;
			slot.QtyLabel.Text = $"x{data.InventoryQty}";
			slot.UsesLabel.Text = $"{data.UsesLeft}/{data.MaxUses}";
			slot.NameLabel.Text = data.ShortName;

			bool active = data.ActiveRemaining > 0.05f;
			bool onCd = !active && data.CooldownRemaining > 0.05f;
			bool usable = data.Enabled && !active && !onCd && data.InventoryQty > 0 && data.UsesLeft > 0;

			slot.ActiveGlowBorder.Visible = active;
			slot.CooldownOverlay.Visible = onCd || active || !usable;
			if (slot.CooldownOverlay.Visible)
			{
				int mode = active ? 2 : (onCd ? 1 : 0);
				if (slot.LastOverlayMode != mode)
				{
					slot.LastOverlayMode = mode;
					slot.CooldownOverlay.AddThemeStyleboxOverride("panel",
						mode == 2 ? ItemOverlayActiveStyle : (mode == 1 ? ItemOverlayCdStyle : ItemOverlayDisabledStyle));
				}
			}
			else
			{
				slot.LastOverlayMode = -1;
			}

			slot.CooldownLabel.Visible = active || onCd || data.UsesLeft <= 0 || data.InventoryQty <= 0;
			if (active)
			{
				slot.CooldownLabel.Text = $"{Mathf.CeilToInt(data.ActiveRemaining)}s";
				slot.CooldownLabel.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.36f, 1f));
			}
			else if (onCd)
			{
				slot.CooldownLabel.Text = $"{Mathf.CeilToInt(data.CooldownRemaining)}s";
				slot.CooldownLabel.AddThemeColorOverride("font_color", Colors.White);
			}
			else if (data.UsesLeft <= 0)
			{
				slot.CooldownLabel.Text = "Hết lượt";
				slot.CooldownLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.68f, 0.62f, 0.95f));
			}
			else if (data.InventoryQty <= 0)
			{
				slot.CooldownLabel.Text = "Hết kho";
				slot.CooldownLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.68f, 0.62f, 0.95f));
			}

			slot.RootBtn.Disabled = !usable;
		}
	}

	public void FlashAllyBaseDamage()
	{
		AudioManager.Instance?.PlaySfx("alarm", -11f, 0f);
		_allyHpDamageFlash = 1.0f;
		ulong nowMs = Time.GetTicksMsec();
		if (nowMs >= _lastBaseDamageHapticMs + 2200)
		{
			_lastBaseDamageHapticMs = nowMs;
			if (_allyHpLow) MobileUiHelper.HapticMedium();
			else MobileUiHelper.HapticLight();
		}
	}

	public void UpdateActiveBuffs(IReadOnlyList<BattleBuffView> buffs)
	{
		if (_activeBuffsRow == null) return;

		string sig = string.Empty;
		if (buffs != null && buffs.Count > 0)
		{
			var sb = new System.Text.StringBuilder(64);
			for (int i = 0; i < buffs.Count; i++)
			{
				sb.Append(buffs[i].Label).Append(':').Append(Mathf.CeilToInt(buffs[i].RemainingSeconds)).Append('|');
			}
			sig = sb.ToString();
		}

		if (sig == _lastBuffSignature) return;
		_lastBuffSignature = sig;

		foreach (Node c in _activeBuffsRow.GetChildren()) c.QueueFree();
		if (buffs == null || buffs.Count == 0) return;

		// Hiệu ứng tăng dùng ICON mũi tên PNG vẽ bóng đẹp (icon_arrow_up_boost.png) + chữ viền đậm trực tiếp, KHÔNG nền tối phía sau
		for (int i = 0; i < buffs.Count; i++)
		{
			var b = buffs[i];
			var itemRow = new HBoxContainer
			{
				Alignment = BoxContainer.AlignmentMode.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			itemRow.AddThemeConstantOverride("separation", 6);
			itemRow.AddChild(new TextureRect
			{
				Texture = TexArrowUpBoost,
				CustomMinimumSize = new Vector2(28, 28),
				SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore
			});
			itemRow.AddChild(MakeLabel($"{b.Label} · {Mathf.CeilToInt(b.RemainingSeconds)}s", b.Accent, 21, outline: 5));
			_activeBuffsRow.AddChild(itemRow);
		}
	}

	public void UpdateOffscreenAlerts(
		bool showLeft, string leftText, bool leftUrgent, Vector2 leftTarget,
		bool showRight, string rightText, Vector2 rightTarget)
	{
		if (_leftEdgeAlertBtn != null)
		{
			_leftEdgeAlertBtn.Visible = showLeft;
			if (showLeft)
			{
				_leftEdgeAlertTarget = leftTarget;
				if (_leftEdgeAlertLabel != null) _leftEdgeAlertLabel.Text = leftText;
				if (_leftEdgeAlertUrgent != leftUrgent)
				{
					_leftEdgeAlertUrgent = leftUrgent;
					ApplyEdgeAlertStyle(_leftEdgeAlertBtn, leftUrgent);
				}
			}
		}

		if (_rightEdgeAlertBtn != null)
		{
			_rightEdgeAlertBtn.Visible = showRight;
			if (showRight)
			{
				_rightEdgeAlertTarget = rightTarget;
				if (_rightEdgeAlertLabel != null) _rightEdgeAlertLabel.Text = rightText;
			}
		}
	}

	public void ShowEventBanner(string message, Color? accentColor = null, float duration = 2.4f)
	{
		if (_eventBanner == null || _eventBannerLabel == null) return;
		_bannerTween?.Kill();

		string safeMsg = message ?? string.Empty;
		Color col = accentColor ?? new Color(1f, 0.90f, 0.42f, 1f);

		// Tự động co giãn chiều rộng & cỡ chữ bảng thông báo theo độ dài câu để không bao giờ bị cắt mất chữ
		int fontSize = safeMsg.Length > 62 ? 21 : (safeMsg.Length > 44 ? 23 : 26);
		_eventBannerLabel.AddThemeFontSizeOverride("font_size", fontSize);
		_eventBannerLabel.Text = safeMsg;
		_eventBannerLabel.AddThemeColorOverride("font_color", col);

		float measuredW = OrcishFont != null
			? OrcishFont.GetStringSize(safeMsg, HorizontalAlignment.Center, -1, fontSize).X
			: safeMsg.Length * (fontSize * 0.56f);
		float bannerW = Mathf.Clamp(measuredW / 0.74f + 72f, 680f, 1280f);
		float innerW = bannerW * 0.74f;
		bool likelyTwoLines = measuredW > innerW - 12f;
		float bannerH = likelyTwoLines ? 128f : 108f;

		_eventBanner.OffsetLeft = -bannerW * 0.5f;
		_eventBanner.OffsetRight = bannerW * 0.5f;
		_eventBanner.OffsetTop = 144f;
		_eventBanner.OffsetBottom = 144f + bannerH;

		_eventBanner.Visible = true;
		_eventBanner.Modulate = new Color(1f, 1f, 1f, 0f);

		_bannerTween = CreateTween();
		_bannerTween.TweenProperty(_eventBanner, "modulate:a", 1f, 0.18f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		_bannerTween.TweenInterval(duration);
		_bannerTween.TweenProperty(_eventBanner, "modulate:a", 0f, 0.30f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		_bannerTween.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(_eventBanner)) _eventBanner.Visible = false;
		}));
	}

	public void ShowDefenseBranchPicker(IReadOnlyList<MarketDefenseBranchChoiceView> choices, int unlockCost)
	{
		if (_defenseBranchModal == null || _defenseBranchCardsRow == null || choices == null) return;

		_defenseBranchTween?.Kill();

		foreach (Node child in _defenseBranchCardsRow.GetChildren())
		{
			child.QueueFree();
		}

		var createdCards = new List<Button>(choices.Count);
		for (int i = 0; i < choices.Count; i++)
		{
			var choice = choices[i];
			var card = CreateDefenseBranchChoiceCard(choice, unlockCost);
			card.Modulate = new Color(1f, 1f, 1f, 0f);
			card.Scale = new Vector2(0.84f, 0.84f);
			card.PivotOffset = card.CustomMinimumSize * 0.5f;
			_defenseBranchCardsRow.AddChild(card);
			createdCards.Add(card);
		}

		_defenseBranchModal.Visible = true;
		_defenseBranchModal.Modulate = new Color(1f, 1f, 1f, 0f);
		_defenseBranchTween = CreateTween();
		_defenseBranchTween.SetParallel(true);
		_defenseBranchTween.TweenProperty(_defenseBranchModal, "modulate:a", 1f, 0.20f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

		// Hiệu ứng 3 thẻ lõi nổi lần lượt từ trái sang phải giống chọn lõi TFT
		for (int i = 0; i < createdCards.Count; i++)
		{
			var card = createdCards[i];
			float delay = 0.05f + i * 0.08f;
			_defenseBranchTween.TweenProperty(card, "modulate:a", 1f, 0.22f)
				.SetDelay(delay).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			_defenseBranchTween.TweenProperty(card, "scale", Vector2.One, 0.30f)
				.SetDelay(delay).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		}
	}

	public void HideDefenseBranchPicker()
	{
		_defenseBranchTween?.Kill();
		if (_defenseBranchModal != null)
		{
			_defenseBranchModal.Visible = false;
		}
	}

	public void ShowMatchResult(bool victory, bool isDraw)
	{
		if (_resultModal == null) return;
		ToggleUpgradeDrawer(false);
		if (_pauseModal != null) _pauseModal.Visible = false;
		ResetSurrenderConfirmation();
		MobileUiHelper.HapticHeavy();
		if (!_resultModal.Visible)
		{
			AudioManager.Instance?.StopBgm();
			if (isDraw) AudioManager.Instance?.PlaySfx("draw", -6f, 0f);
			else if (victory) AudioManager.Instance?.PlayVictorySfx();
			else AudioManager.Instance?.PlayDefeatSfx();
		}

		_resultTween?.Kill();
		_resultHintPulseTween?.Kill();
		_resultCanTapToExit = false;

		if (_resultBannerRect != null)
		{
			_resultBannerRect.Texture = victory ? TexBannerVictory : TexBannerLose;
			_resultBannerRect.PivotOffset = _resultBannerRect.CustomMinimumSize * 0.5f;
			_resultBannerRect.Scale = new Vector2(0.64f, 0.64f);
			_resultBannerRect.Modulate = new Color(1f, 1f, 1f, 0f);
		}
		if (_resultTapHintLabel != null)
		{
			_resultTapHintLabel.Modulate = new Color(1f, 1f, 1f, 0f);
		}

		_resultModal.Visible = true;
		_resultModal.Modulate = new Color(1f, 1f, 1f, 0f);

		_resultTween = CreateTween().SetParallel(true);
		_resultTween.TweenProperty(_resultModal, "modulate:a", 1f, 0.28f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		if (_resultBannerRect != null)
		{
			_resultTween.TweenProperty(_resultBannerRect, "modulate:a", 1f, 0.26f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			_resultTween.TweenProperty(_resultBannerRect, "scale", Vector2.One, 0.42f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		}
		if (_resultTapHintLabel != null)
		{
			_resultTween.TweenProperty(_resultTapHintLabel, "modulate:a", 1f, 0.30f)
				.SetDelay(0.28f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
		_resultTween.Chain().TweenCallback(Callable.From(() =>
		{
			_resultCanTapToExit = true;
			StartResultHintPulse();
		}));
	}

	private void StartResultHintPulse()
	{
		if (_resultTapHintLabel == null || !IsInstanceValid(_resultTapHintLabel)) return;
		_resultHintPulseTween?.Kill();
		_resultHintPulseTween = CreateTween().SetLoops();
		_resultHintPulseTween.TweenProperty(_resultTapHintLabel, "modulate:a", 0.52f, 0.85f)
			.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		_resultHintPulseTween.TweenProperty(_resultTapHintLabel, "modulate:a", 1.0f, 0.85f)
			.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
	}

	private void OnResultOverlayTapped()
	{
		if (!_resultCanTapToExit || _resultModal == null || !_resultModal.Visible) return;
		MobileUiHelper.HapticLight();
		_resultCanTapToExit = false;
		_resultTween?.Kill();
		_resultHintPulseTween?.Kill();
		_resultModal.Visible = false;
		if (MatchResultContinueRequested != null)
		{
			MatchResultContinueRequested.Invoke();
		}
		else
		{
			ExitToLobbyRequested?.Invoke();
		}
	}

	public void ToggleUpgradeDrawer(bool open)
	{
		if (_upgradeDrawer == null) return;
		if (open && !_upgradeDrawerOpen) AudioManager.Instance?.PlaySfx("drawer", -10f, 0f);
		else if (!open && _upgradeDrawerOpen) AudioManager.Instance?.PlayModalCloseSfx();
		_upgradeDrawerOpen = open;
		if (_upgradeDismissBackdrop != null && IsInstanceValid(_upgradeDismissBackdrop))
		{
			_upgradeDismissBackdrop.Visible = open;
		}
		_upgradeDrawerTween?.Kill();

		if (open)
		{
			RefreshUpgradeCardsForActiveTab();
			_upgradeDrawer.Visible = true;
			_upgradeDrawer.Modulate = new Color(1f, 1f, 1f, 0f);
			_upgradeDrawer.Scale = new Vector2(0.95f, 0.95f);
			_upgradeDrawer.PivotOffset = new Vector2(_upgradeDrawer.Size.X * 0.5f, _upgradeDrawer.Size.Y);
			_upgradeDrawerTween = CreateTween().SetParallel(true);
			_upgradeDrawerTween.TweenProperty(_upgradeDrawer, "modulate:a", 1f, 0.16f);
			_upgradeDrawerTween.TweenProperty(_upgradeDrawer, "scale", Vector2.One, 0.18f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		}
		else
		{
			_upgradeDrawerTween = CreateTween().SetParallel(true);
			_upgradeDrawerTween.TweenProperty(_upgradeDrawer, "modulate:a", 0f, 0.12f);
			_upgradeDrawerTween.TweenProperty(_upgradeDrawer, "scale", new Vector2(0.96f, 0.96f), 0.12f);
			_upgradeDrawerTween.Chain().TweenCallback(Callable.From(() =>
			{
				if (IsInstanceValid(_upgradeDrawer)) _upgradeDrawer.Visible = false;
			}));
		}
	}

	private void ResetSurrenderConfirmation()
	{
		_surrenderArmed = false;
		_surrenderArmTimer = 0f;
		_surrenderArmSecShown = -1;
		if (_surrenderBtn != null && IsInstanceValid(_surrenderBtn))
		{
			_surrenderBtn.Text = "Đầu hàng";
		}
	}

	private void TogglePauseModal(bool show)
	{
		if (_pauseModal == null) return;
		ResetSurrenderConfirmation();
		if (show && !_pauseModal.Visible) AudioManager.Instance?.PlaySfx("pause", -10f, 0f);
		else if (!show && _pauseModal.Visible) AudioManager.Instance?.PlayModalCloseSfx();
		if (show) SyncPauseSettingsControls();
		_pauseModal.Visible = show;
	}

	private void RefreshCharacterAffordability()
	{
		for (int i = 0; i < _charSlots.Length; i++)
		{
			if (_charSlots[i] != null) RefreshSingleCharacterStyle(_charSlots[i]);
		}
	}

	private void RefreshSingleCharacterStyle(CharSlotWidgets slot)
	{
		if (slot.IsLocked || slot.Profile == null) return;
		bool hasRed = _cachedUnlimitedRed || _cachedRed >= slot.Profile.RedRadishCost;
		bool hasWhite = _cachedUnlimitedWhite || _cachedWhite >= slot.Profile.WhiteRadishCost;
		bool blockedByOverlay = slot.IsOnCooldown || slot.IsActiveOnFieldCap;
		bool ready = hasRed && hasWhite && !blockedByOverlay;

		slot.DimOverlay.Visible = !ready && !blockedByOverlay;
		int visualState = ready ? 1 : 0;
		if (slot.LastVisualState != visualState)
		{
			slot.LastVisualState = visualState;
			ApplyCharSlotStyle(slot.RootBtn, ready: ready, locked: false);
		}
	}

	private static readonly Color TeamInk = new("3a1d10");
	private static readonly Color TeamCream = new("fff0c2");
	private static readonly Dictionary<string, string> PingLabels = new()
	{
		["push_top"] = "Đẩy Làn Trên!",
		["push_bottom"] = "Đẩy Làn Dưới!",
		["defend_base"] = "Cứu Chợ!",
		["all_out"] = "Xả Hàng!"
	};

	private Control _teamHud, _laneBar;
	private Button _topButton, _bottomButton;
	private Label _mateName, _mateCount, _pingSender, _pingMessage;
	private TextureRect _mateAvatar;
	private string _mateAvatarPath;
	private Panel _aiBadge, _pingMenu, _stickerMenu, _pingToast;
	private Tween _toastTween;
	private readonly Panel[] _bubbles = new Panel[2];
	private readonly TextureRect[] _bubbleIcons = new TextureRect[2];
	private readonly Label[] _bubbleNames = new Label[2];
	private readonly Tween[] _bubbleTweens = new Tween[2];

	private static T PlaceTeamControl<T>(Control parent, T node, Rect2 rect, float anchor = 0f) where T : Control
	{
		parent.AddChild(node);
		node.AnchorLeft = node.AnchorRight = anchor;
		node.OffsetLeft = rect.Position.X;
		node.OffsetRight = rect.End.X;
		node.OffsetTop = rect.Position.Y;
		node.OffsetBottom = rect.End.Y;
		return node;
	}

	private static Panel TeamPanel(Control parent, Rect2 rect, float anchor = 0f, string fill = "754122")
	{
		var panel = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
		panel.AddThemeStyleboxOverride("panel", MakeFlatBox(new Color(fill), TeamInk, 4, 20, 0, 0));
		return PlaceTeamControl(parent, panel, rect, anchor);
	}

	private static Label TeamLabel(Control parent, string text, Rect2 rect, int size)
	{
		var label = MakeLabel(text, TeamCream, size, 3, useBodyFont: true);
		label.HorizontalAlignment = HorizontalAlignment.Center;
		label.VerticalAlignment = VerticalAlignment.Center;
		label.ClipText = true;
		label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		label.MaxLinesVisible = 1;
		return PlaceTeamControl(parent, label, rect);
	}

	private static TextureRect TeamIcon(Control parent, Rect2 rect) => PlaceTeamControl(parent, new TextureRect
	{
		ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
		StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
		MouseFilter = Control.MouseFilterEnum.Ignore
	}, rect);

	private static Button TeamButton(Control parent, string text, Rect2 rect, Action action, float anchor = 0f)
	{
		var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
		if (BodyFont != null) button.AddThemeFontOverride("font", BodyFont);
		button.AddThemeFontSizeOverride("font_size", 22);
		var normal = MakeFlatBox(TeamCream, TeamInk, 4, 24, 4, 0);
		var pressed = MakeFlatBox(new Color("ffbd37"), TeamInk, 5, 24, 4, 0);
		foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed" })
		{
			button.AddThemeStyleboxOverride(state, state.Contains("pressed") ? pressed : normal);
			button.AddThemeColorOverride(state == "normal" ? "font_color" : $"font_{state}_color", TeamInk);
		}
		button.Pressed += action;
		return PlaceTeamControl(parent, button, rect, anchor);
	}

	private void BuildTeamHud()
	{
		var mate = TeamPanel(_teamHud, new Rect2(20, 114, 352, 88));
		_mateAvatar = TeamIcon(mate, new Rect2(10, 10, 68, 68));
		_mateAvatar.Texture = TexAvatar;
		_mateName = TeamLabel(mate, "Đồng đội", new Rect2(82, 5, 258, 37), 24);
		_mateCount = TeamLabel(mate, "Quân: –", new Rect2(78, 42, 130, 36), 20);
		_aiBadge = TeamPanel(mate, new Rect2(208, 42, 136, 38), fill: "ef8024");
		TeamLabel(_aiBadge, "AI Tiếp Quản", new Rect2(4, 0, 128, 38), 17);
		_aiBadge.Hide();

		_laneBar = PlaceTeamControl(_teamHud, new Control { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore }, new Rect2(20, 212, 352, 64));
		_topButton = TeamButton(_laneBar, "▲ Làn Trên", new Rect2(0, 0, 172, 64), () => LaneSwitchRequested?.Invoke(0));
		_bottomButton = TeamButton(_laneBar, "▼ Làn Dưới", new Rect2(180, 0, 172, 64), () => LaneSwitchRequested?.Invoke(1));
		_topButton.ToggleMode = _bottomButton.ToggleMode = true;
		_topButton.ButtonGroup = _bottomButton.ButtonGroup = new ButtonGroup();

		TeamButton(_teamHud, "Ping nhanh", new Rect2(-368, 224, 172, 64), () => ToggleTeamMenu(_pingMenu), 1f);
		TeamButton(_teamHud, "Sticker", new Rect2(-188, 224, 172, 64), () => ToggleTeamMenu(_stickerMenu), 1f);
		_pingMenu = TeamPanel(_teamHud, new Rect2(-368, 298, 352, 158), 1f);
		_pingMenu.Hide();
		int index = 0;
		foreach (var ping in PingLabels)
		{
			TeamButton(_pingMenu, ping.Value, new Rect2(10 + index % 2 * 170, 10 + index / 2 * 73, 162, 65), () =>
			{
				_pingMenu.Hide();
				QuickPingRequested?.Invoke(ping.Key);
			});
			index++;
		}
		_stickerMenu = TeamPanel(_teamHud, new Rect2(-416, 298, 400, 272), 1f);
		_stickerMenu.Hide();

		_pingToast = TeamPanel(_teamHud, new Rect2(-255, 256, 510, 58), 0.5f, "502b1a");
		_pingSender = TeamLabel(_pingToast, "", new Rect2(12, 0, 230, 58), 23);
		_pingMessage = TeamLabel(_pingToast, "", new Rect2(242, 0, 256, 58), 27);
		_pingToast.Hide();
		for (int i = 0; i < 2; i++)
		{
			var bubble = TeamPanel(_teamHud, new Rect2(i == 0 ? 386 : -608, 150, 180, 156), i, i == 0 ? "366772" : "9e4029");
			bubble.PivotOffset = bubble.Size * 0.5f;
			bubble.Hide();
			_bubbles[i] = bubble;
			_bubbleIcons[i] = TeamIcon(bubble, new Rect2(32, 4, 116, 116));
			_bubbleNames[i] = TeamLabel(bubble, "", new Rect2(8, 114, 164, 38), 21);
		}
	}

	private void ToggleTeamMenu(Panel menu)
	{
		bool open = !menu.Visible;
		_pingMenu.Hide();
		_stickerMenu.Hide();
		if (!open) return;
		if (menu == _stickerMenu && menu.GetChildCount() == 0) BuildStickerTray();
		menu.Show();
	}

	private void BuildStickerTray()
	{
		var tabs = new ButtonGroup();
		var pages = new List<Control>();
		int tabWidth = 384 / Math.Max(1, GameCatalog.StickerPacks.Length);
		foreach (var pack in GameCatalog.StickerPacks)
		{
			var page = PlaceTeamControl(_stickerMenu, new Control { Visible = pages.Count == 0 }, new Rect2(12, 74, 376, 186));
			var tab = TeamButton(_stickerMenu, pack.Name, new Rect2(12 + pages.Count * tabWidth, 10, tabWidth - 8, 54), () =>
			{
				foreach (var other in pages) other.Visible = other == page;
			});
			tab.AddThemeFontSizeOverride("font_size", 18);
			tab.ToggleMode = true;
			tab.ButtonGroup = tabs;
			tab.ButtonPressed = page.Visible;
			pages.Add(page);
			int i = 0;
			foreach (var sticker in pack.Items)
			{
				var button = TeamButton(page, "", new Rect2(i % 4 * 96, i / 4 * 96, 88, 88), () =>
				{
					_stickerMenu.Hide();
					QuickStickerRequested?.Invoke(sticker.Id);
				});
				button.TooltipText = sticker.Label;
				TeamIcon(button, new Rect2(5, 5, 78, 78)).Texture = GD.Load<Texture2D>(sticker.TexturePath);
				i++;
			}
		}
	}

	public void Configure2v2Mode(bool is2v2, bool hasDualLanes, int initialLane = 0)
	{
		if (_teamHud == null) return;
		if (!is2v2 || !hasDualLanes) _minimap?.ResetTeamOverlay();
		if (is2v2 && _mateName == null) BuildTeamHud();
		_teamHud.Visible = is2v2;
		if (_mateName == null) return;
		_laneBar.Visible = is2v2 && hasDualLanes;
		UpdateSelectedLane(initialLane);
		_pingMenu.Hide();
		_stickerMenu.Hide();
		_pingToast.Hide();
		_toastTween?.Kill();
		for (int i = 0; i < _bubbles.Length; i++)
		{
			_bubbleTweens[i]?.Kill();
			_bubbles[i].Hide();
		}
	}

	public void UpdateSelectedLane(int laneIndex)
	{
		if (_topButton == null) return;
		_topButton.ButtonPressed = laneIndex != 1;
		_bottomButton.ButtonPressed = laneIndex == 1;
	}

	public void UpdateTeammateStatus(string displayName, int activeUnits, int maxUnits, bool isAiTakeover, string avatarInfo)
	{
		if (_teamHud?.Visible != true) return;
		_mateName.Text = string.IsNullOrWhiteSpace(displayName) ? "Đồng đội" : displayName;
		_mateCount.Text = $"Quân: {activeUnits}/{maxUnits}";
		_aiBadge.Visible = isAiTakeover;
		if (_mateAvatarPath == avatarInfo) return;
		_mateAvatarPath = avatarInfo;
		_mateAvatar.Texture = TexAvatar;
		foreach (var avatar in PlayerAvatarCatalog.Avatars)
		{
			if (avatar.TexturePath != avatarInfo) continue;
			_mateAvatar.Texture = PlayerAvatarCatalog.GetTexture(avatar.Index) ?? TexAvatar;
			break;
		}
	}

	public void ShowTacticalPing(string pingType, string senderName, Vector2 worldPos, int senderSlot)
	{
		if (_teamHud?.Visible != true || pingType == null || !PingLabels.TryGetValue(pingType, out var message)) return;
		_minimap?.ShowTacticalPing(pingType, worldPos);
		AudioManager.Instance?.PlaySliderPing();
		_pingSender.Text = string.IsNullOrWhiteSpace(senderName) ? $"Người chơi {senderSlot + 1}" : senderName;
		_pingMessage.Text = message;
		_pingMessage.AddThemeColorOverride("font_color", BattleMinimap.PingColor(pingType));
		_toastTween?.Kill();
		_pingToast.Show();
		_toastTween = CreateTween();
		_toastTween.TweenInterval(3.0);
		_toastTween.TweenCallback(Callable.From(_pingToast.Hide));
	}

	public void ShowStickerBubble(string stickerId, string senderName, int senderSlot, int senderTeam)
	{
		if (_teamHud?.Visible != true) return;
		var sticker = GameCatalog.FindSticker(stickerId);
		if (sticker == null) return;
		int localTeam = GetParent() is BattleMatchController match ? match.LocalSlotIndex / 2 + 1 : 1;
		int side = senderTeam == localTeam ? 0 : 1;
		var bubble = _bubbles[side];
		_bubbleIcons[side].Texture = GD.Load<Texture2D>(sticker.TexturePath);
		_bubbleNames[side].Text = string.IsNullOrWhiteSpace(senderName) ? $"Người chơi {senderSlot + 1}" : senderName;
		_bubbleTweens[side]?.Kill();
		bubble.Scale = Vector2.One * 0.72f;
		bubble.Show();
		var tween = _bubbleTweens[side] = CreateTween();
		tween.TweenProperty(bubble, "scale", Vector2.One, 0.2).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		tween.TweenInterval(2.6);
		tween.TweenCallback(Callable.From(bubble.Hide));
	}

	private void BuildHudTree()
	{
		_root = new Control
		{
			Name = "HudRoot",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_root);

		BuildTopLeftCashCounter();
		BuildTopMatchHeader();
		BuildTopRightMinimapAndSettings();
		BuildEventBannerAndBuffs();
		BuildOffscreenEdgeAlerts();
		BuildBottomLeftRadishTray();
		BuildBottomCenterCharacterDock();
		_teamHud = new Control { Name = "TeamHud", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
		_root.AddChild(_teamHud);
		_teamHud.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		BuildBottomRightUpgradeAndItems();

		// Lớp hiệu ứng nổi (tờ Tiền Lẻ rơi và bay vào ví góc trên trái)
		_fxLayer = new Control
		{
			Name = "HudFxLayer",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_fxLayer.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_root.AddChild(_fxLayer);

		BuildDefenseBranchModal();
		BuildPauseModal();
		BuildResultModal();
	}

	private void BuildTopLeftCashCounter()
	{
		// Ô Tiền Lẻ lớn rõ ở góc trên trái (334x92)
		_cashCounterBox = new Control
		{
			Name = "TopLeftCashBar",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_cashCounterBox.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
		_cashCounterBox.OffsetLeft = 18f;
		_cashCounterBox.OffsetTop = 12f;
		_cashCounterBox.OffsetRight = 352f;
		_cashCounterBox.OffsetBottom = 104f;
		_root.AddChild(_cashCounterBox);

		var barBg = new TextureRect
		{
			Texture = TexHudCounterBar,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		barBg.Position = new Vector2(26f, 10f);
		barBg.Size = new Vector2(306f, 72f);
		_cashCounterBox.AddChild(barBg);

		_cashIconRect = new TextureRect
		{
			Texture = TexCashTienLe,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_cashIconRect.Position = new Vector2(0f, 0f);
		_cashIconRect.Size = new Vector2(98f, 90f);
		_cashCounterBox.AddChild(_cashIconRect);

		_cashCountLabel = MakeLabel("0", new Color(1f, 0.96f, 0.78f, 1f), 40, outline: 5);
		_cashCountLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_cashCountLabel.VerticalAlignment = VerticalAlignment.Center;
		_cashCountLabel.Position = new Vector2(94f, 16f);
		_cashCountLabel.Size = new Vector2(204f, 60f);
		_cashCounterBox.AddChild(_cashCountLabel);
	}

	private void BuildTopMatchHeader()
	{
		var hbox = new HBoxContainer
		{
			Name = "TopMatchBar",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		hbox.SetAnchorsPreset(Control.LayoutPreset.TopWide);
		hbox.AnchorLeft = 0.5f;
		hbox.AnchorRight = 0.5f;
		hbox.OffsetLeft = -496f;
		hbox.OffsetRight = 472f;
		hbox.OffsetTop = 8f;
		hbox.OffsetBottom = 148f;
		hbox.AddThemeConstantOverride("separation", 16);
		_root.AddChild(hbox);

		// Cánh trái: Chợ Ta (Xanh) lớn rõ trong khung tre rỗng
		var allyCol = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		allyCol.AddThemeConstantOverride("separation", 4);
		hbox.AddChild(allyCol);

		var allyTop = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		allyCol.AddChild(allyTop);
		_allyBaseTitleLabel = MakeLabel("Chợ Ta · Lv1", new Color(0.54f, 0.90f, 1f, 1f), 29, outline: 4);
		_allyBaseTitleLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		allyTop.AddChild(_allyBaseTitleLabel);
		_allyHpText = MakeLabel("1500/1500", Colors.White, 27, outline: 4);
		allyTop.AddChild(_allyHpText);

		(Control allyBarWrap, ProgressBar allyBar) = MakeFramedHpBar(new Color(0.16f, 0.68f, 0.98f, 1f), fillEndToBegin: false);
		_allyHpBarWrap = allyBarWrap;
		_allyHpBar = allyBar;
		AttachBaseSnapTap(allyBarWrap, isAlly: true);
		allyCol.AddChild(allyBarWrap);

		// Trung tâm: Bảng gỗ đồng hồ lớn (204x104) + dòng trạng thái Cờ Giữa tách thoáng bên dưới
		var centerCol = new VBoxContainer
		{
			CustomMinimumSize = new Vector2(210, 0),
			Alignment = BoxContainer.AlignmentMode.Begin,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		centerCol.AddThemeConstantOverride("separation", 4);
		hbox.AddChild(centerCol);

		var clockPlaque = new Control
		{
			CustomMinimumSize = new Vector2(204, 104),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		centerCol.AddChild(clockPlaque);

		var clockBg = new TextureRect
		{
			Texture = TexFrameMatchClock,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		clockBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		clockPlaque.AddChild(clockBg);

		var clockRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		clockRow.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		clockRow.OffsetLeft = 14f;
		clockRow.OffsetRight = -14f;
		clockRow.OffsetTop = 14f;
		clockRow.OffsetBottom = -10f;
		clockRow.AddThemeConstantOverride("separation", 6);
		clockPlaque.AddChild(clockRow);

		_timerLabel = MakeLabel("05:00", new Color(1f, 0.98f, 0.92f, 1f), 42, outline: 5);
		clockRow.AddChild(_timerLabel);

		_phaseTagLabel = MakeLabel("x2!", new Color(1f, 0.88f, 0.24f, 1f), 26, outline: 4);
		_phaseTagLabel.Visible = false;
		clockRow.AddChild(_phaseTagLabel);

		_midControlLabel = MakeLabel("Cờ Giữa", new Color(1f, 0.92f, 0.56f, 1f), 25, outline: 4);
		_midControlLabel.HorizontalAlignment = HorizontalAlignment.Center;
		centerCol.AddChild(_midControlLabel);

		// Cánh phải: Chợ Địch (Đỏ) lớn rõ trong khung tre rỗng
		var enemyCol = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		enemyCol.AddThemeConstantOverride("separation", 4);
		hbox.AddChild(enemyCol);

		var enemyTop = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		enemyCol.AddChild(enemyTop);
		_enemyHpText = MakeLabel("1500/1500", Colors.White, 27, outline: 4);
		enemyTop.AddChild(_enemyHpText);
		_enemyBaseTitleLabel = MakeLabel("Chợ Địch · Lv1", new Color(1f, 0.48f, 0.44f, 1f), 29, outline: 4);
		_enemyBaseTitleLabel.HorizontalAlignment = HorizontalAlignment.Right;
		_enemyBaseTitleLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		enemyTop.AddChild(_enemyBaseTitleLabel);

		(Control enemyBarWrap, ProgressBar enemyBar) = MakeFramedHpBar(new Color(0.96f, 0.26f, 0.28f, 1f), fillEndToBegin: true);
		_enemyHpBar = enemyBar;
		AttachBaseSnapTap(enemyBarWrap, isAlly: false);
		enemyCol.AddChild(enemyBarWrap);
	}

	private void AttachBaseSnapTap(Control barWrap, bool isAlly)
	{
		if (barWrap == null) return;
		barWrap.MouseFilter = Control.MouseFilterEnum.Stop;
		barWrap.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
		barWrap.TooltipText = isAlly ? "Chạm để lướt nhanh về Chợ Ta" : "Chạm để xem Chợ Địch";
		barWrap.GuiInput += (InputEvent ev) =>
		{
			bool pressed = (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (ev is InputEventScreenTouch st && st.Pressed);
			if (!pressed || _minimap == null) return;
			barWrap.AcceptEvent();
			MobileUiHelper.HapticLight();
			if (_upgradeDrawerOpen) ToggleUpgradeDrawer(false);
			EdgeAlertFocusRequested?.Invoke(isAlly ? _minimap.AllyBasePos : _minimap.EnemyBasePos);
		};
	}

	private void BuildTopRightMinimapAndSettings()
	{
		var cluster = new HBoxContainer
		{
			Name = "TopRightCluster",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		cluster.SetAnchorsPreset(Control.LayoutPreset.TopRight);
		cluster.OffsetLeft = -460f;
		cluster.OffsetRight = -16f;
		cluster.OffsetTop = 12f;
		cluster.OffsetBottom = 212f;
		cluster.AddThemeConstantOverride("separation", 12);
		_root.AddChild(cluster);

		// Nút bánh răng Cài đặt lớn dễ chạm cho mobile (80x80), thuần icon không nền & không hover
		_settingsBtn = new TextureButton
		{
			Name = "SettingsBtn",
			TextureNormal = TexSetting,
			TextureHover = null,
			TexturePressed = null,
			TextureFocused = null,
			IgnoreTextureSize = true,
			StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
			CustomMinimumSize = new Vector2(80, 80),
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
			FocusMode = Control.FocusModeEnum.None,
			TooltipText = "Cài đặt / Tạm dừng (Esc)"
		};
		_settingsBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			TogglePauseModal(true);
		};
		AudioManager.SuppressAutoClick(_settingsBtn);
		UIButtonHelper.AttachBounceEffect(_settingsBtn, 0.90f);
		cluster.AddChild(_settingsBtn);

		// Minimap lớn dễ chạm tay lồng khung tre xanh (tỉ lệ 16:9 chuẩn 352x198)
		var mapWrapper = new Control
		{
			Name = "MinimapBambooWrap",
			CustomMinimumSize = new Vector2(352, 198),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		cluster.AddChild(mapWrapper);

		_minimap = new BattleMinimap
		{
			Name = "BattleMinimap"
		};
		_minimap.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_minimap.OffsetLeft = 11f;
		_minimap.OffsetRight = -11f;
		_minimap.OffsetTop = 11f;
		_minimap.OffsetBottom = -11f;
		_minimap.WorldPositionRequested += pos => MinimapWorldRequested?.Invoke(pos);
		mapWrapper.AddChild(_minimap);

		var mapBambooFrame = new TextureRect
		{
			Texture = TexFrameMinimapBamboo,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		mapBambooFrame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		mapWrapper.AddChild(mapBambooFrame);
	}

	private void BuildEventBannerAndBuffs()
	{
		// Bảng gỗ thông báo giữa trận dùng banner_announcement_plaque.png (tỉ lệ 620x104 chuẩn mượt)
		_eventBanner = new Control
		{
			Name = "EventBanner",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_eventBanner.SetAnchorsPreset(Control.LayoutPreset.TopWide);
		_eventBanner.AnchorLeft = 0.5f;
		_eventBanner.AnchorRight = 0.5f;
		_eventBanner.OffsetLeft = -330f;
		_eventBanner.OffsetRight = 330f;
		_eventBanner.OffsetTop = 144f;
		_eventBanner.OffsetBottom = 248f;
		_root.AddChild(_eventBanner);

		var bannerBg = new TextureRect
		{
			Texture = TexEventBannerPlaque,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		bannerBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_eventBanner.AddChild(bannerBg);

		_eventBannerLabel = MakeLabel("", new Color(1f, 0.96f, 0.72f, 1f), 26, outline: 4);
		_eventBannerLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_eventBannerLabel.VerticalAlignment = VerticalAlignment.Center;
		_eventBannerLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_eventBannerLabel.ClipText = false;
		_eventBannerLabel.AnchorLeft = 0.13f;
		_eventBannerLabel.AnchorRight = 0.87f;
		_eventBannerLabel.AnchorTop = 0.18f;
		_eventBannerLabel.AnchorBottom = 0.82f;
		_eventBannerLabel.OffsetLeft = 0f;
		_eventBannerLabel.OffsetRight = 0f;
		_eventBannerLabel.OffsetTop = 0f;
		_eventBannerLabel.OffsetBottom = 0f;
		_eventBanner.AddChild(_eventBannerLabel);

		_activeBuffsRow = new HBoxContainer
		{
			Name = "ActiveBuffsRow",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_activeBuffsRow.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
		_activeBuffsRow.OffsetLeft = 20f;
		_activeBuffsRow.OffsetRight = 720f;
		_activeBuffsRow.OffsetTop = -224f;
		_activeBuffsRow.OffsetBottom = -182f;
		_activeBuffsRow.AddThemeConstantOverride("separation", 8);
		_root.AddChild(_activeBuffsRow);
	}

	private void BuildBottomLeftRadishTray()
	{
		// 2 ô Củ cải phóng lớn 168x168 thẳng hàng đáy với cụm tướng & vật phẩm
		var hbox = new HBoxContainer
		{
			Name = "RadishTray",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		hbox.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
		hbox.OffsetLeft = 16f;
		hbox.OffsetRight = 364f;
		hbox.OffsetTop = -182f;
		hbox.OffsetBottom = -14f;
		hbox.AddThemeConstantOverride("separation", 12);
		_root.AddChild(hbox);

		(_redCardRoot, _redProgressFill, _redCountLabel, _redTimerLabel) = CreateRadishProducerCard(TexRadishRed);
		hbox.AddChild(_redCardRoot);

		(_whiteCardRoot, _whiteProgressFill, _whiteCountLabel, _whiteTimerLabel) = CreateRadishProducerCard(TexRadishWhite);
		hbox.AddChild(_whiteCardRoot);
	}

	private (Control card, ColorRect fill, Label countLbl, Label timerLbl) CreateRadishProducerCard(Texture2D icon)
	{
		var card = new Control
		{
			CustomMinimumSize = new Vector2(168, 168),
			MouseFilter = Control.MouseFilterEnum.Stop
		};

		var bgTex = new TextureRect
		{
			Texture = TexFrameRadishSlot,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		bgTex.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		card.AddChild(bgTex);

		var innerClip = new Control
		{
			ClipContents = true,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		innerClip.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		innerClip.OffsetLeft = 12f;
		innerClip.OffsetRight = -12f;
		innerClip.OffsetTop = 12f;
		innerClip.OffsetBottom = -12f;
		card.AddChild(innerClip);

		var fill = new ColorRect
		{
			Color = new Color(1f, 1f, 1f, 0.24f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		fill.AnchorLeft = 0f;
		fill.AnchorRight = 1f;
		fill.AnchorTop = 1f;
		fill.AnchorBottom = 1f;
		innerClip.AddChild(fill);

		var iconRect = new TextureRect
		{
			Texture = icon,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		iconRect.SetAnchorsPreset(Control.LayoutPreset.Center);
		iconRect.OffsetLeft = -48f;
		iconRect.OffsetTop = -50f;
		iconRect.OffsetRight = 48f;
		iconRect.OffsetBottom = 46f;
		card.AddChild(iconRect);

		var countLbl = MakeLabel("0/15", Colors.White, 29, outline: 5);
		countLbl.HorizontalAlignment = HorizontalAlignment.Right;
		countLbl.SetAnchorsPreset(Control.LayoutPreset.TopRight);
		countLbl.OffsetLeft = -112f;
		countLbl.OffsetRight = -13f;
		countLbl.OffsetTop = 10f;
		card.AddChild(countLbl);

		var timerLbl = MakeLabel("3.0s", Colors.White, 32, outline: 5);
		timerLbl.HorizontalAlignment = HorizontalAlignment.Center;
		timerLbl.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
		timerLbl.OffsetTop = -48f;
		timerLbl.OffsetBottom = -8f;
		card.AddChild(timerLbl);

		return (card, fill, countLbl, timerLbl);
	}

	private void BuildBottomCenterCharacterDock()
	{
		// 5 ô thẻ nhân vật phóng lớn 176x176, căn cân đối tuyệt đối giữa Củ cải (trái) và 3 Vật phẩm (phải)
		var row = new HBoxContainer
		{
			Name = "CharacterDock",
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		row.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
		row.AnchorLeft = 0.5f;
		row.AnchorRight = 0.5f;
		row.OffsetLeft = -510f;
		row.OffsetRight = 410f;
		row.OffsetTop = -190f;
		row.OffsetBottom = -14f;
		row.AddThemeConstantOverride("separation", 10);
		_root.AddChild(row);

		for (int i = 0; i < _charSlots.Length; i++)
		{
			int slotIndex = i;
			var btn = new Button
			{
				Name = $"CharSlot{i}",
				CustomMinimumSize = new Vector2(176, 176),
				ClipContents = true,
				FocusMode = Control.FocusModeEnum.None
			};

			var body = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
			body.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			btn.AddChild(body);

			var portrait = new TextureRect
			{
				Texture = TexAvatar,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			portrait.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			portrait.OffsetLeft = 14f;
			portrait.OffsetRight = -14f;
			portrait.OffsetTop = 34f;
			portrait.OffsetBottom = -40f;
			body.AddChild(portrait);

			bool isMobile = MobileUiHelper.IsMobilePlatform;
			var hotkey = MakeLabel((i + 1).ToString(), new Color(1f, 0.94f, 0.58f, 0.92f), 16, outline: 4);
			hotkey.Visible = !isMobile;
			hotkey.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
			hotkey.OffsetLeft = 15f;
			hotkey.OffsetTop = 17f;
			body.AddChild(hotkey);

			var nameLbl = MakeLabel("", Colors.White, 23, outline: 4);
			nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
			nameLbl.ClipText = true;
			nameLbl.SetAnchorsPreset(Control.LayoutPreset.TopWide);
			nameLbl.OffsetLeft = isMobile ? 12f : 28f;
			nameLbl.OffsetRight = -12f;
			nameLbl.OffsetTop = 15f;
			nameLbl.OffsetBottom = 46f;
			body.AddChild(nameLbl);

			var innerShade = new Control
			{
				ClipContents = true,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			innerShade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			innerShade.OffsetLeft = 11f;
			innerShade.OffsetRight = -11f;
			innerShade.OffsetTop = 11f;
			innerShade.OffsetBottom = -11f;
			body.AddChild(innerShade);

			var dimOverlay = new ColorRect
			{
				Visible = false,
				Color = new Color(0.06f, 0.04f, 0.08f, 0.44f),
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			dimOverlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			innerShade.AddChild(dimOverlay);

			var cdFill = new ColorRect
			{
				Visible = false,
				Color = new Color(0.04f, 0.03f, 0.08f, 0.66f),
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			cdFill.AnchorLeft = 0f;
			cdFill.AnchorRight = 1f;
			cdFill.AnchorTop = 0f;
			cdFill.AnchorBottom = 1f;
			innerShade.AddChild(cdFill);

			// Giá Củ cải nằm gọn giữa dải cuộn giấy vẽ sẵn dưới đáy khung tre
			var costRow = new HBoxContainer
			{
				Alignment = BoxContainer.AlignmentMode.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			costRow.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
			costRow.OffsetLeft = 34f;
			costRow.OffsetRight = -34f;
			costRow.OffsetTop = -35f;
			costRow.OffsetBottom = -5f;
			costRow.AddThemeConstantOverride("separation", 4);
			body.AddChild(costRow);

			var cdLabel = MakeLabel("3s", new Color(1f, 0.94f, 0.48f, 1f), 40, outline: 5);
			cdLabel.Visible = false;
			cdLabel.HorizontalAlignment = HorizontalAlignment.Center;
			cdLabel.VerticalAlignment = VerticalAlignment.Center;
			cdLabel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			body.AddChild(cdLabel);

			btn.Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				CharacterSlotPressed?.Invoke(slotIndex);
			};
			UIButtonHelper.AttachBounceEffect(btn, 0.94f);
			row.AddChild(btn);

			_charSlots[i] = new CharSlotWidgets
			{
				RootBtn = btn,
				Portrait = portrait,
				NameLabel = nameLbl,
				HotkeyLabel = hotkey,
				CostRow = costRow,
				DimOverlay = dimOverlay,
				CooldownFill = cdFill,
				CooldownLabel = cdLabel
			};
		}
	}

	private void BuildBottomRightUpgradeAndItems()
	{
		// Lớp chạm ngoài khay Nâng cấp giúp đóng nhanh khay chỉ bằng 1 chạm ra khoảng trống
		_upgradeDismissBackdrop = new Control
		{
			Name = "UpgradeDismissBackdrop",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_upgradeDismissBackdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_upgradeDismissBackdrop.GuiInput += (InputEvent ev) =>
		{
			bool pressed = (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (ev is InputEventScreenTouch st && st.Pressed);
			if (!pressed) return;
			_upgradeDismissBackdrop.AcceptEvent();
			MobileUiHelper.HapticLight();
			ToggleUpgradeDrawer(false);
		};
		_root.AddChild(_upgradeDismissBackdrop);

		// Khay Nâng cấp 4 nhánh phóng LỚN (1580x616) giúp người chơi trên điện thoại đọc lướt và chọn ngay giữa trận
		_upgradeDrawer = new Control
		{
			Name = "UpgradeDrawer",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_upgradeDrawer.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
		_upgradeDrawer.AnchorLeft = 0.5f;
		_upgradeDrawer.AnchorRight = 0.5f;
		_upgradeDrawer.OffsetLeft = -790f;
		_upgradeDrawer.OffsetRight = 790f;
		_upgradeDrawer.OffsetTop = -894f;
		_upgradeDrawer.OffsetBottom = -278f;
		_root.AddChild(_upgradeDrawer);

		var drawerBg = new TextureRect
		{
			Texture = TexUpgradeDrawerFrame,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		drawerBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_upgradeDrawer.AddChild(drawerBg);

		// 2 Tab nâng cấp căn thoáng phía dưới thanh tre trên (margin_top rộng rõ ràng)
		var tabsRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		tabsRow.SetAnchorsPreset(Control.LayoutPreset.TopWide);
		tabsRow.OffsetLeft = 280f;
		tabsRow.OffsetRight = -280f;
		tabsRow.OffsetTop = 80f;
		tabsRow.OffsetBottom = 146f;
		tabsRow.AddThemeConstantOverride("separation", 28);
		_upgradeDrawer.AddChild(tabsRow);

		string[] tabNames = { "Nhà Chợ", "Quân & Vườn" };
		for (int t = 0; t < tabNames.Length; t++)
		{
			int tabIdx = t;
			var tabBtn = new Button
			{
				Text = tabNames[t],
				CustomMinimumSize = new Vector2(320, 66),
				FocusMode = Control.FocusModeEnum.None
			};
			if (OrcishFont != null) tabBtn.AddThemeFontOverride("font", OrcishFont);
			tabBtn.AddThemeFontSizeOverride("font_size", 30);
			tabBtn.AddThemeColorOverride("font_outline_color", new Color(0.12f, 0.05f, 0.02f, 0.92f));
			tabBtn.AddThemeConstantOverride("outline_size", 5);
			tabBtn.Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				SetActiveUpgradeTab(tabIdx);
			};
			AudioManager.SuppressAutoClick(tabBtn);
			UIButtonHelper.AttachBounceEffect(tabBtn, 0.95f);
			tabsRow.AddChild(tabBtn);
			_upgradeTabBtns[t] = tabBtn;
		}
		RefreshUpgradeTabStyles();

		// Nút đóng X đỏ viền đồng đồng bộ phóng lớn (84x84) cho ngón tay mobile
		var closeDrawerBtn = new TextureButton
		{
			Name = "CloseUpgradeDrawerBtn",
			TextureNormal = TexBtnClose,
			TextureHover = null,
			TexturePressed = TexBtnClosePressed,
			TextureFocused = null,
			IgnoreTextureSize = true,
			StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
			FocusMode = Control.FocusModeEnum.None
		};
		closeDrawerBtn.SetAnchorsPreset(Control.LayoutPreset.TopRight);
		closeDrawerBtn.OffsetLeft = -62f;
		closeDrawerBtn.OffsetRight = 22f;
		closeDrawerBtn.OffsetTop = -14f;
		closeDrawerBtn.OffsetBottom = 70f;
		closeDrawerBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			ToggleUpgradeDrawer(false);
		};
		AudioManager.SuppressAutoClick(closeDrawerBtn);
		UIButtonHelper.AttachBounceEffect(closeDrawerBtn, 0.90f);
		_upgradeDrawer.AddChild(closeDrawerBtn);

		// 4 thẻ nâng cấp lớn thoáng dễ đọc lướt và chạm nhanh
		var cardsRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		cardsRow.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		cardsRow.OffsetLeft = 78f;
		cardsRow.OffsetRight = -78f;
		cardsRow.OffsetTop = 162f;
		cardsRow.OffsetBottom = -70f;
		cardsRow.AddThemeConstantOverride("separation", 20);
		_upgradeDrawer.AddChild(cardsRow);

		string[] defaultIds = { "garden", "market", "craft", "sale" };
		for (int i = 0; i < 4; i++)
		{
			var cardWidget = CreateUpgradeCard(defaultIds[i]);
			_upgradeCards.Add(cardWidget);
			cardsRow.AddChild(cardWidget.RootBtn);
		}

		// Cột góc dưới phải: Nút Nâng cấp lớn (392x98) + 3 huy chương Vật phẩm lớn (148x148) thẳng hàng đáy
		var rightCol = new VBoxContainer
		{
			Name = "RightActionColumn",
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		rightCol.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
		rightCol.OffsetLeft = -480f;
		rightCol.OffsetRight = -16f;
		rightCol.OffsetTop = -278f;
		rightCol.OffsetBottom = -14f;
		rightCol.AddThemeConstantOverride("separation", 10);
		_root.AddChild(rightCol);

		// Nút Nâng cấp cùng họ nút lục giác viền vàng với 2 tab trong khay (đồng bộ hình ảnh)
		_upgradeToggleBtn = new Button
		{
			Name = "UpgradeBtn",
			CustomMinimumSize = new Vector2(392, 98),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
			FocusMode = Control.FocusModeEnum.None,
			TooltipText = "Mở bảng Nâng cấp (phím U)"
		};
		StyleBox upNormal = MakeHexBox(TexHexAmber, Colors.White);
		StyleBox upPressed = MakeHexBox(TexHexAmber, new Color(0.86f, 0.84f, 0.80f, 1f));
		UIButtonHelper.AttachBounceEffect(_upgradeToggleBtn, 0.95f);
		ApplyNoHoverStyles(_upgradeToggleBtn, upNormal, upPressed);

		var upRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		upRow.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		upRow.OffsetLeft = 36f;
		upRow.OffsetRight = -36f;
		upRow.OffsetTop = 4f;
		upRow.OffsetBottom = -2f;
		upRow.AddThemeConstantOverride("separation", 12);
		_upgradeToggleBtn.AddChild(upRow);
		upRow.AddChild(new TextureRect
		{
			Texture = TexArrowUpBoost,
			CustomMinimumSize = new Vector2(44, 44),
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		});
		var upTitle = MakeLabel("Nâng cấp", new Color(1f, 0.98f, 0.90f, 1f), 38, outline: 5);
		upTitle.AddThemeColorOverride("font_outline_color", new Color(0.34f, 0.14f, 0.02f, 0.95f));
		upTitle.VerticalAlignment = VerticalAlignment.Center;
		upRow.AddChild(upTitle);

		_upgradeToggleBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			ToggleUpgradeDrawer(!_upgradeDrawerOpen);
		};
		AudioManager.SuppressAutoClick(_upgradeToggleBtn);
		rightCol.AddChild(_upgradeToggleBtn);

		// 3 huy chương Vật phẩm phóng lớn (148x148) đứng thoáng trực tiếp
		var itemRow = new HBoxContainer
		{
			Name = "ItemRow",
			Alignment = BoxContainer.AlignmentMode.End,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		itemRow.AddThemeConstantOverride("separation", 10);
		rightCol.AddChild(itemRow);

		string[] hotkeys = { "Q", "W", "E" };
		for (int i = 0; i < _itemSlots.Length; i++)
		{
			int idx = i;
			var btn = new Button
			{
				Name = $"ItemSlot{i}",
				CustomMinimumSize = new Vector2(148, 148),
				FocusMode = Control.FocusModeEnum.None,
				TooltipText = $"Dùng vật phẩm ô {i + 1} (phím {hotkeys[i]})"
			};

			var body = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
			body.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			btn.AddChild(body);

			var iconRect = new TextureRect
			{
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			iconRect.SetAnchorsPreset(Control.LayoutPreset.Center);
			iconRect.OffsetLeft = -52f;
			iconRect.OffsetTop = -60f;
			iconRect.OffsetRight = 52f;
			iconRect.OffsetBottom = 44f;
			body.AddChild(iconRect);

			var activeGlow = new Panel
			{
				Visible = false,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			activeGlow.SetAnchorsPreset(Control.LayoutPreset.Center);
			activeGlow.OffsetLeft = -53f;
			activeGlow.OffsetTop = -61f;
			activeGlow.OffsetRight = 53f;
			activeGlow.OffsetBottom = 45f;
			activeGlow.AddThemeStyleboxOverride("panel", MakeFlatBox(Colors.Transparent, new Color(1f, 0.90f, 0.28f, 1f), 4, 54, 0, 0));
			body.AddChild(activeGlow);

			var cdOverlay = new Panel
			{
				Visible = false,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			cdOverlay.SetAnchorsPreset(Control.LayoutPreset.Center);
			cdOverlay.OffsetLeft = -51f;
			cdOverlay.OffsetTop = -59f;
			cdOverlay.OffsetRight = 51f;
			cdOverlay.OffsetBottom = 43f;
			body.AddChild(cdOverlay);

			var usesLbl = MakeLabel("2/2", new Color(0.76f, 0.98f, 0.80f, 0.98f), 20, outline: 4);
			usesLbl.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
			usesLbl.OffsetLeft = 4f;
			usesLbl.OffsetTop = 0f;
			body.AddChild(usesLbl);

			var qtyLbl = MakeLabel("x3", Colors.White, 25, outline: 5);
			qtyLbl.HorizontalAlignment = HorizontalAlignment.Right;
			qtyLbl.SetAnchorsPreset(Control.LayoutPreset.TopRight);
			qtyLbl.OffsetLeft = -66f;
			qtyLbl.OffsetRight = -4f;
			qtyLbl.OffsetTop = -2f;
			body.AddChild(qtyLbl);

			var nameLbl = MakeLabel("Trống", Colors.White, 20, outline: 4);
			nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
			nameLbl.ClipText = true;
			nameLbl.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
			nameLbl.OffsetLeft = 2f;
			nameLbl.OffsetRight = -2f;
			nameLbl.OffsetTop = -28f;
			nameLbl.OffsetBottom = 0f;
			body.AddChild(nameLbl);

			var cdLbl = MakeLabel("", Colors.White, 32, outline: 5);
			cdLbl.Visible = false;
			cdLbl.HorizontalAlignment = HorizontalAlignment.Center;
			cdLbl.VerticalAlignment = VerticalAlignment.Center;
			cdLbl.SetAnchorsPreset(Control.LayoutPreset.Center);
			cdLbl.OffsetLeft = -52f;
			cdLbl.OffsetTop = -60f;
			cdLbl.OffsetRight = 52f;
			cdLbl.OffsetBottom = 44f;
			body.AddChild(cdLbl);

			btn.Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				ItemSlotPressed?.Invoke(idx);
			};
			UIButtonHelper.AttachBounceEffect(btn, 0.94f);
			ApplyItemSlotStyle(btn);
			itemRow.AddChild(btn);

			_itemSlots[i] = new ItemSlotWidgets
			{
				RootBtn = btn,
				IconRect = iconRect,
				QtyLabel = qtyLbl,
				UsesLabel = usesLbl,
				NameLabel = nameLbl,
				CooldownOverlay = cdOverlay,
				CooldownLabel = cdLbl,
				ActiveGlowBorder = activeGlow
			};
		}
	}

	private void BuildOffscreenEdgeAlerts()
	{
		// Cảnh báo rìa TRÁI (đỏ son khẩn cấp): hiện % máu & số địch đang áp sát Chợ Ta, dùng ICON mũi tên PNG (icon_arrow_alert_left.png)
		// Bấm vào sẽ tự đóng khay Nâng cấp (nếu đang mở) và lướt camera mượt về ngay Chợ Ta!
		_leftEdgeAlertBtn = new Button
		{
			Name = "LeftEdgeAlertBtn",
			Visible = false,
			CustomMinimumSize = new Vector2(324, 66),
			FocusMode = Control.FocusModeEnum.None
		};
		_leftEdgeAlertBtn.SetAnchorsPreset(Control.LayoutPreset.CenterLeft);
		_leftEdgeAlertBtn.OffsetLeft = 18f;
		_leftEdgeAlertBtn.OffsetRight = 342f;
		_leftEdgeAlertBtn.OffsetTop = -48f;
		_leftEdgeAlertBtn.OffsetBottom = 18f;
		ApplyEdgeAlertStyle(_leftEdgeAlertBtn, urgent: true);
		_leftEdgeAlertBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			if (_upgradeDrawerOpen) ToggleUpgradeDrawer(false);
			EdgeAlertFocusRequested?.Invoke(_leftEdgeAlertTarget);
		};
		UIButtonHelper.AttachBounceEffect(_leftEdgeAlertBtn, 0.94f);
		_root.AddChild(_leftEdgeAlertBtn);

		var leftRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		leftRow.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		leftRow.OffsetLeft = 16f;
		leftRow.OffsetRight = -16f;
		leftRow.AddThemeConstantOverride("separation", 8);
		_leftEdgeAlertBtn.AddChild(leftRow);

		leftRow.AddChild(new TextureRect
		{
			Texture = TexArrowAlertLeft,
			CustomMinimumSize = new Vector2(30, 30),
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		});
		_leftEdgeAlertLabel = MakeLabel("Chợ Ta bị đánh!", Colors.White, 22, outline: 4);
		leftRow.AddChild(_leftEdgeAlertLabel);

		// Cảnh báo rìa PHẢI (vàng cam): dùng ICON mũi tên PNG (icon_arrow_alert_right.png), bấm vào tự đóng khay & lướt ra Cờ Giữa
		_rightEdgeAlertBtn = new Button
		{
			Name = "RightEdgeAlertBtn",
			Visible = false,
			CustomMinimumSize = new Vector2(288, 66),
			FocusMode = Control.FocusModeEnum.None
		};
		_rightEdgeAlertBtn.SetAnchorsPreset(Control.LayoutPreset.CenterRight);
		_rightEdgeAlertBtn.OffsetLeft = -306f;
		_rightEdgeAlertBtn.OffsetRight = -18f;
		_rightEdgeAlertBtn.OffsetTop = -48f;
		_rightEdgeAlertBtn.OffsetBottom = 18f;
		ApplyEdgeAlertStyle(_rightEdgeAlertBtn, urgent: false);
		_rightEdgeAlertBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			if (_upgradeDrawerOpen) ToggleUpgradeDrawer(false);
			EdgeAlertFocusRequested?.Invoke(_rightEdgeAlertTarget);
		};
		UIButtonHelper.AttachBounceEffect(_rightEdgeAlertBtn, 0.94f);
		_root.AddChild(_rightEdgeAlertBtn);

		var rightRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		rightRow.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		rightRow.OffsetLeft = 16f;
		rightRow.OffsetRight = -16f;
		rightRow.AddThemeConstantOverride("separation", 8);
		_rightEdgeAlertBtn.AddChild(rightRow);

		_rightEdgeAlertLabel = MakeLabel("Cờ Giữa bị chiếm!", Colors.White, 22, outline: 4);
		rightRow.AddChild(_rightEdgeAlertLabel);
		rightRow.AddChild(new TextureRect
		{
			Texture = TexArrowAlertRight,
			CustomMinimumSize = new Vector2(30, 30),
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		});
	}

	private UpgradeCardWidgets CreateUpgradeCard(string id)
	{
		// Thẻ nâng cấp lớn rõ khớp frame_upgrade_card.png — người chơi đọc lướt & bấm cực dễ trên điện thoại
		var btn = new Button
		{
			CustomMinimumSize = new Vector2(320, 360),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			ClipContents = true,
			FocusMode = Control.FocusModeEnum.None
		};

		var vbox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		vbox.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		vbox.OffsetLeft = 36f;
		vbox.OffsetRight = -36f;
		vbox.OffsetTop = 26f;
		vbox.OffsetBottom = -84f;
		vbox.AddThemeConstantOverride("separation", 5);
		btn.AddChild(vbox);

		var iconRect = new TextureRect
		{
			CustomMinimumSize = new Vector2(92, 92),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		vbox.AddChild(iconRect);

		var titleLbl = MakeLabel("Nâng cấp", new Color(0.24f, 0.10f, 0.02f, 1f), 30, outline: 0);
		titleLbl.HorizontalAlignment = HorizontalAlignment.Center;
		vbox.AddChild(titleLbl);

		var levelLbl = MakeLabel("Lv 0/4", new Color(0.12f, 0.48f, 0.22f, 1f), 25, outline: 0, useBodyFont: true);
		levelLbl.HorizontalAlignment = HorizontalAlignment.Center;
		vbox.AddChild(levelLbl);

		var effectLbl = MakeLabel("+16% tốc sinh", new Color(0.32f, 0.18f, 0.08f, 0.98f), 23, outline: 0, useBodyFont: true);
		effectLbl.HorizontalAlignment = HorizontalAlignment.Center;
		effectLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		vbox.AddChild(effectLbl);

		// Hàng giá tiền neo theo đúng tỉ lệ khe gỗ tối đáy thẻ (0.806..0.900) để chữ & icon luôn nằm chính giữa tuyệt đối
		var priceRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		priceRow.AnchorLeft = 0.16f;
		priceRow.AnchorRight = 0.84f;
		priceRow.AnchorTop = 0.806f;
		priceRow.AnchorBottom = 0.900f;
		priceRow.OffsetLeft = 0f;
		priceRow.OffsetRight = 0f;
		priceRow.OffsetTop = 0f;
		priceRow.OffsetBottom = 0f;
		priceRow.AddThemeConstantOverride("separation", 10);
		btn.AddChild(priceRow);

		var priceLbl = MakeLabel("50", new Color(1f, 0.95f, 0.66f, 1f), 30, outline: 4);
		priceLbl.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
		priceLbl.VerticalAlignment = VerticalAlignment.Center;
		priceRow.AddChild(priceLbl);

		var priceIcon = new TextureRect
		{
			Texture = TexCashTienLe,
			CustomMinimumSize = new Vector2(36, 36),
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		priceRow.AddChild(priceIcon);

		var cdMask = new ColorRect
		{
			Visible = false,
			Color = new Color(0.10f, 0.06f, 0.04f, 0.45f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		cdMask.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		cdMask.OffsetLeft = 20f;
		cdMask.OffsetRight = -20f;
		cdMask.OffsetTop = 22f;
		cdMask.OffsetBottom = -22f;
		btn.AddChild(cdMask);

		var widget = new UpgradeCardWidgets
		{
			Id = id,
			RootBtn = btn,
			IconRect = iconRect,
			TitleLabel = titleLbl,
			LevelLabel = levelLbl,
			EffectLabel = effectLbl,
			PriceLabel = priceLbl,
			PriceIcon = priceIcon,
			CooldownMask = cdMask
		};

		btn.Pressed += () =>
		{
			MobileUiHelper.HapticMedium();
			UpgradePressed?.Invoke(widget.Id);
		};
		UIButtonHelper.AttachBounceEffect(btn, 0.95f);
		return widget;
	}

	private void BuildDefenseBranchModal()
	{
		// Chọn nhánh phòng thủ kiểu 3 thẻ lõi TFT nổi trực tiếp giữa màn hình — KHÔNG đặt hộp modal nặng nề phía dưới
		_defenseBranchModal = new Control
		{
			Name = "DefenseBranchModal",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_defenseBranchModal.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_defenseBranchModal);

		var backdrop = new ColorRect
		{
			Color = new Color(0.03f, 0.02f, 0.01f, 0.68f),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_defenseBranchModal.AddChild(backdrop);

		var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_defenseBranchModal.AddChild(center);

		var stage = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		stage.AddThemeConstantOverride("separation", 20);
		center.AddChild(stage);

		// Tấm bảng tiêu đề nổi gọn gàng phía trên (banner_announcement_plaque.png)
		var titleWrap = new Control
		{
			CustomMinimumSize = new Vector2(680, 94),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		stage.AddChild(titleWrap);

		var titlePlaque = new TextureRect
		{
			Texture = TexEventBannerPlaque,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		titlePlaque.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		titleWrap.AddChild(titlePlaque);

		var title = MakeLabel("Chọn nhánh phòng thủ Chợ", new Color(1f, 0.95f, 0.76f, 1f), 32, outline: 4);
		title.HorizontalAlignment = HorizontalAlignment.Center;
		title.VerticalAlignment = VerticalAlignment.Center;
		title.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		title.OffsetLeft = 48f;
		title.OffsetRight = -48f;
		titleWrap.AddChild(title);

		var subtitle = MakeLabel("Chọn 1 thực phẩm chuyên hóa · Mở 2 Thủ Chợ dạt 2 bên cổng & +600 Máu Chợ", new Color(1f, 0.96f, 0.86f, 0.96f), 23, outline: 4);
		subtitle.HorizontalAlignment = HorizontalAlignment.Center;
		stage.AddChild(subtitle);

		// 3 thẻ lõi lớn nổi trực tiếp giữa màn hình (tỉ lệ gần vuông khớp frame_upgrade_card.png)
		_defenseBranchCardsRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_defenseBranchCardsRow.AddThemeConstantOverride("separation", 38);
		stage.AddChild(_defenseBranchCardsRow);

		// Nút "Để sau" dạng viên thuốc đỏ gọn phía dưới 3 thẻ
		var cancelBtn = MakeModalActionBtn("Để sau", TexHexRed, () =>
		{
			MobileUiHelper.HapticLight();
			HideDefenseBranchPicker();
			DefenseBranchModalClosed?.Invoke();
		});
		cancelBtn.CustomMinimumSize = new Vector2(260, 68);
		cancelBtn.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
		stage.AddChild(cancelBtn);
	}

	private Button CreateDefenseBranchChoiceCard(MarketDefenseBranchChoiceView choice, int unlockCost)
	{
		// Giữ đúng tỉ lệ của frame_upgrade_card.png (~0.93:1) để viền tre vàng và khe giá gỗ nâu sắc nét hoàn hảo
		var btn = new Button
		{
			CustomMinimumSize = new Vector2(386, 416),
			ClipContents = true,
			FocusMode = Control.FocusModeEnum.None
		};
		StyleBox norm = MakeTexBox(TexUpgradeCardFrame);
		StyleBox pressed = MakeTexBox(TexUpgradeCardFrame, modulate: new Color(0.90f, 0.88f, 0.84f, 1f));
		ApplyNoHoverStyles(btn, norm, pressed);

		// Vùng giấy kem bên trong thẻ (Y = 10.2%..78.1% của 416px -> 42..325)
		var vbox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		vbox.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		vbox.OffsetLeft = 36f;
		vbox.OffsetRight = -36f;
		vbox.OffsetTop = 42f;
		vbox.OffsetBottom = -91f;
		vbox.Alignment = BoxContainer.AlignmentMode.Center;
		vbox.AddThemeConstantOverride("separation", 6);
		btn.AddChild(vbox);

		var icon = new TextureRect
		{
			Texture = LoadCachedTex(choice.IconPath),
			CustomMinimumSize = new Vector2(104, 104),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		vbox.AddChild(icon);

		var nameLbl = MakeLabel(choice.Title, new Color(0.24f, 0.10f, 0.02f, 1f), 28, outline: 0);
		nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
		vbox.AddChild(nameLbl);

		// Hàng nhãn vai trò + số bậc nâng cấp không đối xứng (3 bậc / 4 bậc / 5 bậc)
		var badgeRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		badgeRow.AddThemeConstantOverride("separation", 8);
		vbox.AddChild(badgeRow);

		var roleLbl = MakeLabel(choice.RoleBadge, choice.AccentColor.Darkened(0.20f), 19, outline: 0);
		roleLbl.VerticalAlignment = VerticalAlignment.Center;
		badgeRow.AddChild(roleLbl);

		if (!string.IsNullOrEmpty(choice.TierDepthBadge))
		{
			var tierPill = new PanelContainer
			{
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			tierPill.AddThemeStyleboxOverride("panel", MakeFlatBox(
				choice.AccentColor.Darkened(0.28f),
				new Color(1f, 0.90f, 0.56f, 0.85f),
				border: 1,
				radius: 10,
				padH: 10,
				padV: 2));
			var tierLbl = MakeLabel(choice.TierDepthBadge, new Color(1f, 0.97f, 0.88f, 1f), 17, outline: 2);
			tierPill.AddChild(tierLbl);
			badgeRow.AddChild(tierPill);
		}

		var tier1Lbl = MakeLabel(choice.Tier1Summary, new Color(0.30f, 0.16f, 0.07f, 0.96f), 18, outline: 0);
		tier1Lbl.HorizontalAlignment = HorizontalAlignment.Center;
		tier1Lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		vbox.AddChild(tier1Lbl);

		var maxLbl = MakeLabel(choice.MaxTierSummary, choice.AccentColor.Darkened(0.24f), 18, outline: 0);
		maxLbl.HorizontalAlignment = HorizontalAlignment.Center;
		maxLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		vbox.AddChild(maxLbl);

		// Giá 80 + icon Tiền Lẻ nằm khít trong khe gỗ nâu tối vẽ sẵn dưới đáy frame_upgrade_card.png (Y = 79.2%..91.3%)
		var priceRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		priceRow.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
		priceRow.OffsetLeft = 56f;
		priceRow.OffsetRight = -56f;
		priceRow.OffsetTop = -86f;
		priceRow.OffsetBottom = -36f;
		priceRow.AddThemeConstantOverride("separation", 8);
		btn.AddChild(priceRow);

		priceRow.AddChild(MakeLabel(unlockCost.ToString("N0"), new Color(1f, 0.94f, 0.64f, 1f), 29, outline: 3));
		priceRow.AddChild(new TextureRect
		{
			Texture = TexCashTienLe,
			CustomMinimumSize = new Vector2(34, 34),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = Control.MouseFilterEnum.Ignore
		});

		btn.Pressed += () =>
		{
			MobileUiHelper.HapticMedium();
			HideDefenseBranchPicker();
			DefenseBranchSelected?.Invoke(choice.BranchId);
		};
		UIButtonHelper.AttachBounceEffect(btn, 0.95f);
		return btn;
	}

	private void BuildPauseModal()
	{
		_pauseModal = new Control
		{
			Name = "PauseModal",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_pauseModal.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_pauseModal);

		var backdrop = new ColorRect
		{
			Color = new Color(0.05f, 0.03f, 0.02f, 0.52f),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		backdrop.GuiInput += (InputEvent ev) =>
		{
			if ((ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (ev is InputEventScreenTouch st && st.Pressed))
			{
				TogglePauseModal(false);
			}
		};
		_pauseModal.AddChild(backdrop);

		var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_pauseModal.AddChild(center);

		// Khung Cài đặt trong trận rộng thoáng giữ tỉ lệ chuẩn popup_modal_frame.png (976x668)
		var modalWrap = new Control
		{
			CustomMinimumSize = new Vector2(940, 646),
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		center.AddChild(modalWrap);

		var modalBg = new TextureRect
		{
			Texture = TexPopupModalFrame,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		modalBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		modalWrap.AddChild(modalBg);

		// Đẩy chữ "Cài đặt trận đấu" vào đúng tâm quang học bảng gỗ (tránh sát cạnh trên)
		var title = MakeLabel("Cài đặt trận đấu", new Color(1f, 0.95f, 0.76f, 1f), 38, outline: 4);
		title.HorizontalAlignment = HorizontalAlignment.Center;
		title.VerticalAlignment = VerticalAlignment.Center;
		title.SetAnchorsPreset(Control.LayoutPreset.TopWide);
		title.OffsetLeft = 220f;
		title.OffsetRight = -220f;
		title.OffsetTop = 32f;
		title.OffsetBottom = 88f;
		modalWrap.AddChild(title);

		// Nút đóng X đỏ viền đồng thống nhất mọi modal trong game
		var closeBtn = new TextureButton
		{
			TextureNormal = TexBtnClose,
			TexturePressed = TexBtnClosePressed,
			IgnoreTextureSize = true,
			StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
			FocusMode = Control.FocusModeEnum.None
		};
		closeBtn.SetAnchorsPreset(Control.LayoutPreset.TopRight);
		closeBtn.OffsetLeft = -82f;
		closeBtn.OffsetRight = 2f;
		closeBtn.OffsetTop = 2f;
		closeBtn.OffsetBottom = 86f;
		closeBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			TogglePauseModal(false);
		};
		AudioManager.SuppressAutoClick(closeBtn);
		UIButtonHelper.AttachBounceEffect(closeBtn, 0.90f);
		modalWrap.AddChild(closeBtn);

		var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		col.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		col.OffsetLeft = 104f;
		col.OffsetRight = -104f;
		col.OffsetTop = 136f;
		col.OffsetBottom = -74f;
		col.AddThemeConstantOverride("separation", 22);
		modalWrap.AddChild(col);

		// 1) Nhạc nền (slider + % + công tắc tắt/bật)
		var bgmRow = MakePauseSettingRow("Nhạc nền", col, labelWidth: 168f, separation: 16);
		_pauseBgmSlider = new HSlider
		{
			MinValue = 0,
			MaxValue = 100,
			Step = 1,
			CustomMinimumSize = new Vector2(200, 44),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			FocusMode = Control.FocusModeEnum.None
		};
		StylePauseSlider(_pauseBgmSlider);
		bgmRow.AddChild(_pauseBgmSlider);
		_pauseBgmValueLabel = MakeLabel("80%", new Color(0.36f, 0.18f, 0.04f, 1f), 29, outline: 0);
		_pauseBgmValueLabel.CustomMinimumSize = new Vector2(78, 0);
		_pauseBgmValueLabel.HorizontalAlignment = HorizontalAlignment.Right;
		bgmRow.AddChild(_pauseBgmValueLabel);
		_pauseBgmSwitch = MakePauseSwitch(bgmRow, () =>
		{
			var am = AudioManager.Instance;
			bool nextMuted = am != null ? !am.IsBgmMuted : !AudioServer.IsBusMute(0);
			if (am != null) am.SetBgmMuted(nextMuted, save: true);
			else AudioServer.SetBusMute(0, nextMuted);
			SyncPauseSettingsControls();
		}, addSpacer: false);
		_pauseBgmSlider.ValueChanged += (double v) =>
		{
			if (_syncingPauseControls) return;
			int pct = Mathf.RoundToInt((float)v);
			_pauseBgmValueLabel.Text = $"{pct}%";
			AudioManager.Instance?.SetBgmVolumePercent(pct, save: false);
			SetPauseSwitchVisual(_pauseBgmSwitch, AudioManager.Instance == null ? pct > 0 : !AudioManager.Instance.IsBgmMuted, animate: true);
		};
		_pauseBgmSlider.DragEnded += (bool _) =>
		{
			AudioManager.Instance?.SaveCurrentSettings();
		};

		// 2) Hiệu ứng (slider + % + công tắc tắt/bật)
		var sfxRow = MakePauseSettingRow("Hiệu ứng", col, labelWidth: 168f, separation: 16);
		_pauseSfxSlider = new HSlider
		{
			MinValue = 0,
			MaxValue = 100,
			Step = 1,
			CustomMinimumSize = new Vector2(200, 44),
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			FocusMode = Control.FocusModeEnum.None
		};
		StylePauseSlider(_pauseSfxSlider);
		sfxRow.AddChild(_pauseSfxSlider);
		_pauseSfxValueLabel = MakeLabel("80%", new Color(0.36f, 0.18f, 0.04f, 1f), 29, outline: 0);
		_pauseSfxValueLabel.CustomMinimumSize = new Vector2(78, 0);
		_pauseSfxValueLabel.HorizontalAlignment = HorizontalAlignment.Right;
		sfxRow.AddChild(_pauseSfxValueLabel);
		_pauseSfxSwitch = MakePauseSwitch(sfxRow, () =>
		{
			var am = AudioManager.Instance;
			bool nextMuted = am != null ? !am.IsSfxMuted : !AudioServer.IsBusMute(0);
			if (am != null)
			{
				am.SetSfxMuted(nextMuted, save: true);
				if (!am.IsSfxMuted) am.PlaySliderPing();
			}
			else
			{
				AudioServer.SetBusMute(0, nextMuted);
			}
			SyncPauseSettingsControls();
		}, addSpacer: false);
		AudioManager.SuppressAutoClick(_pauseSfxSwitch);
		_pauseSfxSlider.ValueChanged += (double v) =>
		{
			if (_syncingPauseControls) return;
			int pct = Mathf.RoundToInt((float)v);
			_pauseSfxValueLabel.Text = $"{pct}%";
			AudioManager.Instance?.SetSfxVolumePercent(pct, save: false);
			SetPauseSwitchVisual(_pauseSfxSwitch, AudioManager.Instance == null ? pct > 0 : !AudioManager.Instance.IsSfxMuted, animate: true);
		};
		_pauseSfxSlider.DragEnded += (bool _) =>
		{
			var am = AudioManager.Instance;
			if (am == null) return;
			am.SaveCurrentSettings();
			if (!am.IsSfxMuted && am.SfxVolumePercent > 0)
			{
				am.PlaySliderPing();
			}
		};

		// 3) Rung phản hồi
		var hapticRow = MakePauseSettingRow("Rung phản hồi", col);
		_pauseHapticSwitch = MakePauseSwitch(hapticRow, () =>
		{
			MobileUiHelper.HapticsEnabled = !MobileUiHelper.HapticsEnabled;
			MobileUiHelper.HapticLight();
			SetPauseSwitchVisual(_pauseHapticSwitch, MobileUiHelper.HapticsEnabled, animate: true);
		});

		col.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });

		// Hàng nút: Tiếp tục (xanh) · Đầu hàng (đỏ, xác nhận 2 chạm)
		var btnRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		btnRow.AddThemeConstantOverride("separation", 28);
		col.AddChild(btnRow);

		var resumeBtn = MakeModalActionBtn("Tiếp tục", TexHexGreen, () =>
		{
			MobileUiHelper.HapticLight();
			TogglePauseModal(false);
		});
		AudioManager.SuppressAutoClick(resumeBtn);
		resumeBtn.CustomMinimumSize = new Vector2(304, 84);
		btnRow.AddChild(resumeBtn);

		_surrenderBtn = MakeModalActionBtn("Đầu hàng", TexHexRed, () =>
		{
			if (!_surrenderArmed)
			{
				_surrenderArmed = true;
				_surrenderArmTimer = 3.0f;
				_surrenderArmSecShown = 3;
				_surrenderBtn.Text = "Xác nhận (3s)";
				MobileUiHelper.HapticMedium();
				PulseControl(_surrenderBtn, 1.05f);
				return;
			}
			MobileUiHelper.HapticHeavy();
			TogglePauseModal(false);
			SurrenderRequested?.Invoke();
		});
		_surrenderBtn.CustomMinimumSize = new Vector2(304, 84);
		btnRow.AddChild(_surrenderBtn);

		SyncPauseSettingsControls();
	}

	private static HBoxContainer MakePauseSettingRow(string labelText, VBoxContainer parent, float labelWidth = 240f, int separation = 22)
	{
		var rowPanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		rowPanel.AddThemeStyleboxOverride("panel", MakeFlatBox(new Color(0.52f, 0.34f, 0.16f, 0.12f), Colors.Transparent, 0, 18, 28, 14));
		parent.AddChild(rowPanel);

		var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, 62) };
		row.AddThemeConstantOverride("separation", separation);
		rowPanel.AddChild(row);

		var lbl = MakeLabel(labelText, new Color(0.30f, 0.15f, 0.05f, 1f), labelWidth < 200f ? 30 : 32, outline: 0);
		lbl.VerticalAlignment = VerticalAlignment.Center;
		lbl.CustomMinimumSize = new Vector2(labelWidth, 0);
		row.AddChild(lbl);
		return row;
	}

	private Button MakePauseSwitch(HBoxContainer row, Action onToggle, bool addSpacer = true)
	{
		if (addSpacer)
		{
			row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
		}
		var sw = new Button
		{
			CustomMinimumSize = new Vector2(112, 50),
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			FocusMode = Control.FocusModeEnum.None
		};
		var knob = new Panel
		{
			Name = "Knob",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Size = new Vector2(40, 40),
			Position = new Vector2(66, 5)
		};
		knob.AddThemeStyleboxOverride("panel", MakeFlatBox(new Color(1f, 0.97f, 0.90f, 1f), Colors.Transparent, 0, 20, 0, 0));
		sw.AddChild(knob);
		sw.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			onToggle?.Invoke();
		};
		row.AddChild(sw);
		return sw;
	}

	private static void SetPauseSwitchVisual(Button sw, bool on, bool animate)
	{
		if (sw == null || !IsInstanceValid(sw)) return;
		var style = MakeFlatBox(on ? new Color(0.20f, 0.62f, 0.32f, 1f) : new Color(0.46f, 0.40f, 0.36f, 0.85f), Colors.Transparent, 0, 25, 0, 0);
		ApplyNoHoverStyles(sw, style);
		var knob = sw.GetNodeOrNull<Panel>("Knob");
		if (knob == null) return;
		var target = new Vector2(on ? 66f : 6f, 5f);
		if (animate && sw.IsInsideTree())
		{
			var tw = knob.CreateTween();
			tw.TweenProperty(knob, "position", target, 0.14f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
		else
		{
			knob.Position = target;
		}
	}

	private static void StylePauseSlider(HSlider slider)
	{
		MobileUiHelper.StyleVolumeSlider(slider);
	}

	private void SyncPauseSettingsControls()
	{
		_syncingPauseControls = true;
		var am = AudioManager.Instance;
		int bgmVol = am?.BgmVolumePercent ?? 80;
		bool bgmOn = am != null ? !am.IsBgmMuted : !AudioServer.IsBusMute(0);
		int sfxVol = am?.SfxVolumePercent ?? 80;
		bool sfxOn = am != null ? !am.IsSfxMuted : !AudioServer.IsBusMute(0);
		bool animate = _pauseModal != null && _pauseModal.Visible;

		if (_pauseBgmSlider != null) _pauseBgmSlider.SetValueNoSignal(bgmVol);
		if (_pauseBgmValueLabel != null) _pauseBgmValueLabel.Text = $"{bgmVol}%";
		SetPauseSwitchVisual(_pauseBgmSwitch, bgmOn, animate: animate);

		if (_pauseSfxSlider != null) _pauseSfxSlider.SetValueNoSignal(sfxVol);
		if (_pauseSfxValueLabel != null) _pauseSfxValueLabel.Text = $"{sfxVol}%";
		SetPauseSwitchVisual(_pauseSfxSwitch, sfxOn, animate: animate);

		SetPauseSwitchVisual(_pauseHapticSwitch, MobileUiHelper.HapticsEnabled, animate: false);
		_syncingPauseControls = false;
	}

	private void BuildResultModal()
	{
		_resultModal = new Control
		{
			Name = "ResultModal",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Stop
		};
		_resultModal.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(_resultModal);

		var backdrop = new ColorRect
		{
			Color = new Color(0.03f, 0.04f, 0.03f, 0.62f),
			MouseFilter = Control.MouseFilterEnum.Stop,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		backdrop.GuiInput += (InputEvent ev) =>
		{
			if ((ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (ev is InputEventScreenTouch st && st.Pressed))
			{
				OnResultOverlayTapped();
			}
		};
		_resultModal.AddChild(backdrop);

		var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_resultModal.AddChild(center);

		var vbox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		vbox.AddThemeConstantOverride("separation", 34);
		center.AddChild(vbox);

		_resultBannerRect = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			CustomMinimumSize = new Vector2(880, 462),
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Texture = TexBannerVictory
		};
		vbox.AddChild(_resultBannerRect);

		_resultTapHintLabel = MakeLabel("Chạm vào màn hình để xem tổng kết", new Color(1f, 0.96f, 0.80f, 1f), 34, outline: 5);
		_resultTapHintLabel.HorizontalAlignment = HorizontalAlignment.Center;
		vbox.AddChild(_resultTapHintLabel);
	}

	private Button MakeModalActionBtn(string text, Texture2D bgTex, Action onClick)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = new Vector2(404, 74),
			FocusMode = Control.FocusModeEnum.None
		};
		if (OrcishFont != null) btn.AddThemeFontOverride("font", OrcishFont);
		btn.AddThemeFontSizeOverride("font_size", 32);
		btn.AddThemeColorOverride("font_color", Colors.White);
		btn.AddThemeColorOverride("font_hover_color", Colors.White);
		btn.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
		btn.AddThemeColorOverride("font_pressed_color", Colors.White);
		btn.AddThemeColorOverride("font_focus_color", Colors.White);
		btn.AddThemeColorOverride("font_outline_color", new Color(0.14f, 0.06f, 0.02f, 0.92f));
		btn.AddThemeConstantOverride("outline_size", 4);

		StyleBox norm = MakeHexBox(bgTex, Colors.White);
		StyleBox pressed = MakeHexBox(bgTex, new Color(0.86f, 0.86f, 0.86f, 1f));
		UIButtonHelper.AttachBounceEffect(btn, 0.95f);
		ApplyNoHoverStyles(btn, norm, pressed);

		btn.Pressed += onClick;
		return btn;
	}

	private void AddCostPillItem(HBoxContainer row, int amount, Texture2D icon, Color textCol)
	{
		row.AddChild(MakeLabel(amount.ToString(), textCol, 24, outline: 0));
		if (icon != null)
		{
			row.AddChild(new TextureRect
			{
				Texture = icon,
				CustomMinimumSize = new Vector2(26, 26),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = Control.MouseFilterEnum.Ignore
			});
		}
	}

	private static (Control wrapper, ProgressBar bar) MakeFramedHpBar(Color fillColor, bool fillEndToBegin)
	{
		var wrap = new Control
		{
			CustomMinimumSize = new Vector2(0, 42),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};

		var bar = new ProgressBar
		{
			ShowPercentage = false,
			MinValue = 0,
			MaxValue = 1500,
			Value = 1500,
			FillMode = fillEndToBegin ? (int)ProgressBar.FillModeEnum.EndToBegin : (int)ProgressBar.FillModeEnum.BeginToEnd,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		bar.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		bar.OffsetLeft = 6f;
		bar.OffsetRight = -6f;
		bar.OffsetTop = 4f;
		bar.OffsetBottom = -4f;
		bar.AddThemeStyleboxOverride("background", MakeFlatBox(new Color(0.10f, 0.06f, 0.04f, 0.92f), Colors.Transparent, 0, 3, 0, 0));
		bar.AddThemeStyleboxOverride("fill", MakeFlatBox(fillColor, fillColor.Lightened(0.24f), 1, 3, 0, 0));
		wrap.AddChild(bar);

		// Khung tre rỗng ruột phủ lên trên thanh máu
		var frameTex = new TextureRect
		{
			Texture = TexFrameHpBar,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		frameTex.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		wrap.AddChild(frameTex);

		return (wrap, bar);
	}

	private static void UpdateVerticalFill(ColorRect fill, float progress, Color tint)
	{
		if (fill == null) return;
		fill.SetAnchorAndOffset(Side.Top, 1f - Mathf.Clamp(progress, 0f, 1f), 0f);
		fill.SetAnchorAndOffset(Side.Bottom, 1f, 0f);
		fill.Color = tint;
	}

	private void PulseControl(Control ctrl, float scaleAmount = 1.08f)
	{
		if (ctrl == null || !IsInstanceValid(ctrl)) return;
		ctrl.PivotOffset = ctrl.Size * 0.5f;
		var tw = ctrl.CreateTween();
		tw.TweenProperty(ctrl, "scale", new Vector2(scaleAmount, scaleAmount), 0.08f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(ctrl, "scale", Vector2.One, 0.14f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
	}

	private Texture2D LoadCachedTex(string path)
	{
		if (string.IsNullOrEmpty(path)) return null;
		if (path.StartsWith(RemoteAssetCache.RemotePrefix, StringComparison.Ordinal))
			return RemoteAssetCache.LoadTexture(path);
		if (_texCache.TryGetValue(path, out var cached)) return cached;
		var loaded = RemoteAssetCache.LoadTexture(path);
		_texCache[path] = loaded;
		return loaded;
	}

	private static string ShortenCharacterName(string fullName)
	{
		if (string.IsNullOrEmpty(fullName)) return "";
		return fullName.Length <= 12 ? fullName : fullName[..11] + "…";
	}

	private static void ApplyNoHoverStyles(Button btn, StyleBox normal, StyleBox pressed = null, StyleBox disabled = null)
	{
		StyleBox pr = pressed ?? normal;
		StyleBox dis = disabled ?? normal;
		btn.AddThemeStyleboxOverride("normal", normal);
		btn.AddThemeStyleboxOverride("hover", normal);
		btn.AddThemeStyleboxOverride("pressed", pr);
		btn.AddThemeStyleboxOverride("hover_pressed", pr);
		btn.AddThemeStyleboxOverride("disabled", dis);
		btn.AddThemeStyleboxOverride("focus", EmptyStyle);
	}

	private static void ApplyCharSlotStyle(Button btn, bool ready, bool locked)
	{
		StyleBox style = locked
			? CharSlotLockedStyle
			: (ready ? CharSlotReadyStyle : CharSlotNotReadyStyle);
		ApplyNoHoverStyles(btn, style);
	}

	private static void ApplyItemSlotStyle(Button btn)
	{
		// Thuần huy chương tròn, KHÔNG nền vuông, KHÔNG hiệu ứng hover trên mobile
		ApplyNoHoverStyles(btn, EmptyStyle);
	}

	private static void ApplyUpgradeCardStyle(Button btn, bool affordable, bool maxed, bool isSkill)
	{
		int cacheKey = (maxed ? 4 : 0) | (isSkill ? 2 : 0) | (affordable ? 1 : 0);
		if (!UpgradeCardStyleCache.TryGetValue(cacheKey, out var pair))
		{
			Color tint = maxed
				? new Color(0.88f, 0.98f, 0.88f, 1f)
				: (isSkill
					? (affordable ? new Color(1.0f, 0.95f, 0.86f, 1f) : new Color(0.78f, 0.74f, 0.72f, 0.94f))
					: (affordable ? Colors.White : new Color(0.80f, 0.78f, 0.76f, 0.94f)));

			pair = (MakeTexBox(TexUpgradeCardFrame, modulate: tint), MakeTexBox(TexUpgradeCardFrame, modulate: tint.Darkened(0.08f)));
			UpgradeCardStyleCache[cacheKey] = pair;
		}
		ApplyNoHoverStyles(btn, pair.Norm, pair.Pressed);
	}

	private static StyleBox MakeNinePatchBox(Texture2D tex, float marginH, float marginV, float padH, float padV, Color? modulate = null)
	{
		if (tex == null) return EmptyStyle;
		return new StyleBoxTexture
		{
			Texture = tex,
			TextureMarginLeft = marginH,
			TextureMarginRight = marginH,
			TextureMarginTop = marginV,
			TextureMarginBottom = marginV,
			ContentMarginLeft = padH,
			ContentMarginRight = padH,
			ContentMarginTop = padV,
			ContentMarginBottom = padV,
			ModulateColor = modulate ?? Colors.White
		};
	}

	private static StyleBox MakeHexBox(Texture2D tex, Color modulate, float padH = 40f, float padV = 12f)
	{
		// 9-slice khớp kích thước gốc 217x77 + căn giữa đều trục dọc cho font Nunito
		if (tex == null) return EmptyStyle;
		return new StyleBoxTexture
		{
			Texture = tex,
			TextureMarginLeft = 42f,
			TextureMarginRight = 42f,
			TextureMarginTop = 16f,
			TextureMarginBottom = 16f,
			ContentMarginLeft = padH,
			ContentMarginRight = padH,
			ContentMarginTop = padV + 1f,
			ContentMarginBottom = Mathf.Max(6f, padV - 1f),
			ModulateColor = modulate
		};
	}

	private static void ApplyEdgeAlertStyle(Button btn, bool urgent)
	{
		if (btn == null) return;
		Color tint = urgent ? new Color(0.48f, 0.06f, 0.05f, 0.80f) : new Color(0.46f, 0.26f, 0.03f, 0.80f);
		// Bỏ hiệu ứng shadow trên nút cảnh báo rìa để không bị quầng bóng nặng
		var norm = MobileUiHelper.CreateSoftFrostedStyle(tint, padH: 24f, padV: 10f, radius: 30);
		norm.ShadowSize = 0;
		var pressed = MobileUiHelper.CreateSoftFrostedStyle(tint.Darkened(0.18f), padH: 24f, padV: 10f, radius: 30);
		pressed.ShadowSize = 0;
		ApplyNoHoverStyles(btn, norm, pressed);
	}

	private static StyleBox MakeTexBox(Texture2D tex, Color? modulate = null)
	{
		if (tex == null) return EmptyStyle;
		return new StyleBoxTexture
		{
			Texture = tex,
			ModulateColor = modulate ?? Colors.White
		};
	}

	private static Label MakeLabel(string text, Color color, int fontSize, int outline, bool useBodyFont = false)
	{
		var lbl = new Label
		{
			Text = text,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		Font targetFont = useBodyFont ? BodyFont : OrcishFont;
		if (targetFont != null) lbl.AddThemeFontOverride("font", targetFont);
		lbl.AddThemeFontSizeOverride("font_size", fontSize);
		lbl.AddThemeColorOverride("font_color", color);
		if (outline > 0)
		{
			lbl.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.02f, 0.90f));
			lbl.AddThemeConstantOverride("outline_size", outline);
		}
		return lbl;
	}

	private static StyleBoxFlat MakeFlatBox(Color bg, Color borderColor, int border, int radius, float padH, float padV) => new()
	{
		BgColor = bg,
		BorderWidthLeft = border,
		BorderWidthTop = border,
		BorderWidthRight = border,
		BorderWidthBottom = border,
		BorderColor = borderColor,
		CornerRadiusTopLeft = radius,
		CornerRadiusTopRight = radius,
		CornerRadiusBottomRight = radius,
		CornerRadiusBottomLeft = radius,
		ContentMarginLeft = padH,
		ContentMarginRight = padH,
		ContentMarginTop = padV,
		ContentMarginBottom = padV
	};
}
