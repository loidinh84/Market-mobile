using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

public partial class CharacterScreen : Control
{
    private enum StatType
    {
        Damage,
        Health,
        Defense
    }

    // Upgrade buttons for stats (using upgrade.png)
    [Export] private BaseButton _btnUpgradeDamage;
    [Export] private BaseButton _btnUpgradeHealth;
    [Export] private BaseButton _btnUpgradeDefense;

    // Bottom Action Area
    [Export] private Button _upgradeBtn;
    [Export] private Control _upgradeDetailsPanel;

    // Per-stat detail rows
    [Export] private Control _rowDetailDamage;
    [Export] private Label _labelBonusDamage;
    [Export] private Label _labelCostDamage;

    [Export] private Control _rowDetailHealth;
    [Export] private Label _labelBonusHealth;
    [Export] private Label _labelCostHealth;

    [Export] private Control _rowDetailDefense;
    [Export] private Label _labelBonusDefense;
    [Export] private Label _labelCostDefense;

    [Export] private Label _totalCostLabel;
    [Export] private Button _resetUpgradeBtn;

    // Stat Rows UI
    [Export] private ProgressBar _progressDamage;
    [Export] private Label _labelDamage;
    [Export] private ProgressBar _progressHealth;
    [Export] private Label _labelHealth;
    [Export] private ProgressBar _progressDefense;
    [Export] private Label _labelDefense;

    private bool _isUpgradeMode = false;

    // Base stat values
    private int _currentDamage = 15;
    private int _currentHealth = 250;
    private int _currentDefense = 20;

    // Sub-Tabs ("Thông số" & "Trang phục")
    [Export] private Button _tabStats;
    [Export] private Button _tabSkins;
    [Export] private Control _statsBody;
    [Export] private Control _skinsBody;

    private StyleBox _styleTabStatsActive;
    private StyleBox _styleTabStatsInactive;
    private int _currentSubTabIndex = 0;
    private static int _rememberedSubTabIndex = 0;

    // Swipe carousel trên sân khấu nhân vật
    private bool _stageSwipeTracking = false;
    private bool _stageSwipeTouch = false;
    private int _stageSwipeTouchIndex = -1;
    private Vector2 _stageSwipeStartPos;
    private Tween _stageSlideTween;
    private Tween _selectHeroAnimTween;
    private Control _selectHeroFxLayer;
    private Vector2 _selectHeroOrigPos;
    private Vector2 _selectHeroOrigScale;
    private bool _hasSelectHeroOrigTransform = false;

    // Responsive layout nodes
    private Node2D _characterDisplay;
    private Vector2 _characterDisplayBaseScale = new(0.56f, 0.56f);
    private Control _pedestal;
    private TextureRect _pedestalAura;
    private Control _pedestalVfxLayer;
    private TextureRect _pedestalBeam;
    private TextureRect _pedestalPulseRing;
    private readonly List<TextureRect> _pedestalMotes = new();
    private readonly List<Tween> _pedestalParticleTweens = new();
    private Tween _pedestalGlowTween;
    private Tween _pedestalRingTween;
    private Control _avatarDock;
    private Control _avatarList;
    private Control _infoPanel;

    // Cumulative bonus values (multi upgrade in 1 batch)
    private int _bonusDamage = 0;
    private int _bonusHealth = 0;
    private int _bonusDefense = 0;

    // History stack for step-by-step undo
    private readonly Stack<StatType> _upgradeHistory = new();

    // Costs per unit increment
    private const int CostPerDamage = 500;   // +5 Damage
    private const int CostPerHealth = 300;   // +10 Health
    private const int CostPerDefense = 800;  // +5% Defense

    // Styles for UpgradeBtn
    private StyleBox _defaultBtnStyle;
    private StyleBox _confirmBtnStyle;
    private StyleBox _cancelModeBtnStyle;
    private Button _selectCharBtn;
    private StyleBox _selectBtnStyle;
    private StyleBox _selectedBtnStyle;

    private CharacterProfile[] _characters;
    private PlayerDataManager _data;
    private int _selectedCharIndex = 0;
    private bool _isApiBusy = false;

    // Character UI nodes
    private Label _nameValueLabel;
    private Label _levelBadgeLabel;
    private Label _roleValueLabel;
    private Label _roleBadgeLabel;
    private Control _levelUpgradeSummaryRow;
    private Label _levelUpgradeSummaryLabel;
    private TextureRect _levelUpgradeCoinIcon;
    private Label _levelUpgradeCostLabel;
    private Label _dmgValOutLabel;
    private Label _dmgDeltaOutLabel;
    private Label _hpValOutLabel;
    private Label _hpDeltaOutLabel;
    private Label _defValOutLabel;
    private Label _defDeltaOutLabel;
    private const int MaxHealthLevelCap = 50;

    // Avatar list nodes (tự mở rộng theo đúng số nhân vật trong PlayerDataManager, hiện tại 5 nhân vật)
    private readonly List<PanelContainer> _avatarCards = new();
    private readonly List<TextureRect> _avatarIcons = new();
    private readonly List<Control> _avatarLocks = new();
    private readonly List<TextureRect> _avatarSelectedChecks = new();
    private readonly List<Button> _avatarButtons = new();
    private StyleBox _styleAvatarActive;
    private StyleBox _styleAvatarNormal;

    // Character Locked Overlay
    private Control _charLockedOverlay;
    private Control _skinsLockedOverlay;
    private TextureRect _charBigLockIcon;
    private TextureRect _charLockedCurrencyIcon;
    private Label _charLockedPriceLabel;
    private Button _charBuyBtn;

    // Skins & Quick Buy
    [ExportGroup("Kinh Tế")]
    [Export] public bool OverrideSharedBalances { get; set; } = false;
    [Export] public int PlayerCoins { get; set; } = 123456;
    [Export] public int PlayerRau { get; set; } = 123456;

    private sealed class SkinCardWidget
    {
        public SkinItemMeta Meta { get; init; }
        public PanelContainer Card { get; init; }
        public TextureRect Icon { get; init; }
        public Control LockIcon { get; init; }
    }

    private PanelContainer _cardOutfit;
    private PanelContainer _cardHat;
    private Button _btnOutfit;
    private Button _btnHat;
    private TextureRect _hatTexture;
    private TextureRect _lockIcon;
    private StyleBox _styleSkinCardNormal;
    private StyleBox _styleSkinCardActive;
    private readonly List<SkinCardWidget> _skinCards = new();
    private string _equippedSkinId = "outfit_default";
    private SkinItemMeta _pendingQuickBuySkin;
    private bool _isHatUnlocked = false;
    private int _equippedSkinIndex = 0; // 0 = Áo dài đỏ, 1 = Nón hồng
    private int _playerCoins = 123456;
    private int _playerRau = 123456;
    private const int HatUnlockPrice = 1500;
    private Texture2D _goldIconTexture;
    private Texture2D _rauIconTexture;
    private Font _orcishFont;

    // Quick Buy Modal nodes
    private Control _quickBuyModal;
    private Control _modalDialogBox;
    private Control _modalBackdrop;
    private Button _modalCloseBtn;
    private Button _modalCancelBtn;
    private Button _modalBuyBtn;
    private TextureRect _modalItemTexture;
    private Label _modalItemNameLabel;
    private Label _modalItemDescLabel;
    private TextureRect _modalPriceIcon;
    private Label _modalPriceLabel;
    private Label _modalBalanceLabel;
    private Tween _quickBuyTween;

    // Insufficient Funds Modal nodes
    private Control _failModal;
    private Control _failDialogBox;
    private Control _failBackdrop;
    private Button _failCloseBtn;
    private Button _failCloseModalBtn;
    private Label _failTitleLabel;
    private Label _failMessageLabel;
    private Label _failCostLabel;
    private Label _failCostValue;
    private Label _failCurrentValue;
    private Label _failMissingValue;
    private Tween _failModalTween;
    private readonly Dictionary<Control, Vector2> _modalBaseScales = new();
    private CoinBar _coinBar;
    private CoinBar _rauBar;
    private Control _shellModalHost;
    private float _shellSafeLeftInset = 0f;
    private float _shellSafeRightInset = 0f;

    /// <summary>
    /// Áp dụng lề vùng an toàn (camera đục lỗ / tai thỏ) riêng cho cụm UI tương tác,
    /// giữ nguyên CharacterScreen phủ FullRect sát mép màn hình.
    /// </summary>
    public void ApplyShellSafeArea(float leftInset, float rightInset)
    {
        _shellSafeLeftInset = Mathf.Max(0f, leftInset);
        _shellSafeRightInset = Mathf.Max(0f, rightInset);

        var infoPanel = GetNodeOrNull<Control>("InfoPanel");
        if (infoPanel != null)
        {
            infoPanel.OffsetLeft = -748f - _shellSafeRightInset;
            infoPanel.OffsetRight = -72f - _shellSafeRightInset;
        }
        var currencies = GetNodeOrNull<Control>("CurrenciesHBox");
        if (currencies != null)
        {
            currencies.OffsetLeft = -846f - _shellSafeRightInset;
            currencies.OffsetRight = -44f - _shellSafeRightInset;
        }
        UpdateResponsiveLayout();
    }

    /// <summary>
    /// Cấu hình CharacterScreen khi được nhúng trong Persistent Shell (lobby_screen):
    /// ẩn sidebar cục bộ và đưa modal lên overlay host dùng chung để che phủ cả sidebar.
    /// </summary>
    public void ConfigureEmbeddedInShell(LeftSidebar shellSidebar, Control modalHost)
    {
        _ = shellSidebar;
        MouseFilter = MouseFilterEnum.Ignore;

        var embeddedSidebar = GetNodeOrNull<LeftSidebar>("LeftSidebar");
        embeddedSidebar?.DisableAsEmbedded();

        var dupBg = GetNodeOrNull<Control>("Background");
        if (dupBg != null) dupBg.Visible = false;

        if (modalHost != null)
        {
            _shellModalHost = modalHost;
            if (_quickBuyModal != null && _quickBuyModal.GetParent() != modalHost)
                _quickBuyModal.Reparent(modalHost, keepGlobalTransform: false);

            if (_failModal != null && _failModal.GetParent() != modalHost)
                _failModal.Reparent(modalHost, keepGlobalTransform: false);
        }
    }

    /// <summary>
    /// Xử lý nút Back trên Android khi đang ở tab Nhân vật (đóng modal con hoặc thoát chế độ nâng cấp).
    /// </summary>
    public bool HandleBackRequest()
    {
        if (!Visible) return false;
        if (_failModal != null && _failModal.Visible)
        {
            CloseFailModal();
            return true;
        }
        if (_quickBuyModal != null && _quickBuyModal.Visible)
        {
            CloseQuickBuyModal();
            return true;
        }
        if (_isUpgradeMode)
        {
            _isUpgradeMode = false;
            SetUpgradeButtonsState(enabled: false);
            ResetAllCumulativeBonuses();
            return true;
        }
        return false;
    }

    /// <summary>
    /// Đồng bộ lại dữ liệu nhân vật, trang phục và số dư mới nhất mỗi khi chuyển sang tab Nhân vật.
    /// </summary>
    public void OnActivatedInShell()
    {
        if (_data != null)
        {
            _characters = _data.Characters;
            _playerCoins = _data.Coins;
            _playerRau = _data.Rau;
            _isHatUnlocked = _data.IsHatUnlocked;
            _equippedSkinIndex = _data.EquippedSkinIndex;
            _equippedSkinId = string.IsNullOrWhiteSpace(_data.EquippedShopSkinId)
                ? (_equippedSkinIndex == 1 ? "hat_pink" : "outfit_default")
                : _data.EquippedShopSkinId;
        }

        _coinBar?.SetCoins(_playerCoins, animate: false);
        _rauBar?.SetCoins(_playerRau, animate: false);

        RefreshAllSkinCardsState();

        int fallbackIndex = _data?.SelectedCharacterIndex ?? _selectedCharIndex;
        int targetIndex = _data != null ? _data.ConsumePendingPreviewCharacterIndex(fallbackIndex) : fallbackIndex;
        SelectCharacter(targetIndex, animate: false);
        UpdateResponsiveLayout();
    }

    /// <summary>
    /// Ẩn nhanh các popup nếu rời tab Nhân vật.
    /// </summary>
    public void OnDeactivatedInShell()
    {
        _quickBuyTween?.Kill();
        _failModalTween?.Kill();
        if (_quickBuyModal != null) _quickBuyModal.Visible = false;
        if (_failModal != null) _failModal.Visible = false;
    }

    public override void _Ready()
    {
        _data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
        if (_data != null)
        {
            if (OverrideSharedBalances)
            {
                _data.SetBalances(PlayerCoins, PlayerRau);
            }

            _characters = _data.Characters;
            _playerCoins = _data.Coins;
            _playerRau = _data.Rau;
            _isHatUnlocked = _data.IsHatUnlocked;
            _equippedSkinIndex = _data.EquippedSkinIndex;
            _equippedSkinId = string.IsNullOrWhiteSpace(_data.EquippedShopSkinId)
                ? (_equippedSkinIndex == 1 ? "hat_pink" : "outfit_default")
                : _data.EquippedShopSkinId;
            _data.CurrenciesChanged += OnSharedCurrenciesChanged;
            _data.InventoryChanged += OnSharedInventoryChanged;
            _data.SelectedCharacterChanged += OnSharedSelectedCharacterChanged;
            _data.RedDotSettingChanged += OnRedDotSettingChanged;
        }
        else
        {
            _characters = PlayerDataManager.CreateDefaultCharacters();
            _playerCoins = PlayerCoins;
            _playerRau = PlayerRau;
            _equippedSkinId = "outfit_default";
        }

        _goldIconTexture = GD.Load<Texture2D>("res://assets/sprites/icons/coin.png");
        _rauIconTexture = GD.Load<Texture2D>("res://assets/sprites/icons/rau.png");
        _orcishFont = MobileUiHelper.DisplayFont;

        _btnUpgradeDamage ??= GetNodeOrNull<BaseButton>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/StatsRowsVBox/StatDamageRow/BtnUpgradeDamage");
        _btnUpgradeHealth ??= GetNodeOrNull<BaseButton>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/StatsRowsVBox/StatHealthRow/BtnUpgradeHealth");
        _btnUpgradeDefense ??= GetNodeOrNull<BaseButton>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/StatsRowsVBox/StatDefenseRow/BtnUpgradeDefense");

        _upgradeBtn ??= GetNodeOrNull<Button>("InfoPanel/StatsFrame/BodyVBox/UpgradeBtn");
        _upgradeDetailsPanel ??= GetNodeOrNull<Control>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel");

        _rowDetailDamage ??= GetNodeOrNull<Control>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel/DetailsVBox/RowDamage");
        _labelBonusDamage ??= GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel/DetailsVBox/RowDamage/BonusLabel");
        _labelCostDamage ??= GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel/DetailsVBox/RowDamage/CostHBox/CostLabel");

        _rowDetailHealth ??= GetNodeOrNull<Control>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel/DetailsVBox/RowHealth");
        _labelBonusHealth ??= GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel/DetailsVBox/RowHealth/BonusLabel");
        _labelCostHealth ??= GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel/DetailsVBox/RowHealth/CostHBox/CostLabel");

        _rowDetailDefense ??= GetNodeOrNull<Control>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel/DetailsVBox/RowDefense");
        _labelBonusDefense ??= GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel/DetailsVBox/RowDefense/BonusLabel");
        _labelCostDefense ??= GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel/DetailsVBox/RowDefense/CostHBox/CostLabel");

        _totalCostLabel ??= GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel/DetailsVBox/SummaryRow/TotalCostHBox/TotalCostLabel");
        _resetUpgradeBtn ??= GetNodeOrNull<Button>("InfoPanel/StatsFrame/BodyVBox/UpgradeDetailsPanel/DetailsVBox/SummaryRow/ResetUpgradeBtn");

        _progressDamage ??= GetNodeOrNull<ProgressBar>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/StatsRowsVBox/StatDamageRow/BarFrame/ProgressBar");
        _labelDamage ??= GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/StatsRowsVBox/StatDamageRow/BarFrame/ProgressBar/ValueLabel");
        _progressHealth ??= GetNodeOrNull<ProgressBar>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/StatsRowsVBox/StatHealthRow/BarFrame/ProgressBar");
        _labelHealth ??= GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/StatsRowsVBox/StatHealthRow/BarFrame/ProgressBar/ValueLabel");
        _progressDefense ??= GetNodeOrNull<ProgressBar>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/StatsRowsVBox/StatDefenseRow/BarFrame/ProgressBar");
        _labelDefense ??= GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/StatsRowsVBox/StatDefenseRow/BarFrame/ProgressBar/ValueLabel");

        if (_upgradeBtn != null)
        {
            _defaultBtnStyle = _upgradeBtn.GetThemeStylebox("normal");
        }

        var confirmTex = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
        if (confirmTex != null)
        {
            _confirmBtnStyle = new StyleBoxTexture
            {
                Texture = confirmTex,
                TextureMarginLeft = 38,
                TextureMarginTop = 0,
                TextureMarginRight = 38,
                TextureMarginBottom = 0,
                ContentMarginLeft = 34,
                ContentMarginRight = 34,
                ContentMarginTop = 12,
                ContentMarginBottom = 11
            };
        }
        else
        {
            _confirmBtnStyle = new StyleBoxFlat
            {
                BgColor = new Color(0.15f, 0.68f, 0.35f, 1f),
                BorderWidthLeft = 2,
                BorderWidthTop = 2,
                BorderWidthRight = 2,
                BorderWidthBottom = 2,
                BorderColor = new Color(1f, 0.92f, 0.62f, 1f),
                CornerRadiusTopLeft = 16,
                CornerRadiusTopRight = 16,
                CornerRadiusBottomRight = 16,
                CornerRadiusBottomLeft = 16,
                ContentMarginLeft = 32,
                ContentMarginRight = 32,
                ContentMarginTop = 12,
                ContentMarginBottom = 11
            };
        }

        var cancelTex = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png");
        if (cancelTex != null)
        {
            _cancelModeBtnStyle = new StyleBoxTexture
            {
                Texture = cancelTex,
                TextureMarginLeft = 38,
                TextureMarginTop = 0,
                TextureMarginRight = 38,
                TextureMarginBottom = 0,
                ContentMarginLeft = 34,
                ContentMarginRight = 34,
                ContentMarginTop = 12,
                ContentMarginBottom = 11
            };
        }
        else
        {
            _cancelModeBtnStyle = _defaultBtnStyle;
        }

        // Wire up signals
        if (_upgradeBtn != null) _upgradeBtn.Pressed += OnUpgradeBtnPressed;
        if (_resetUpgradeBtn != null) _resetUpgradeBtn.Pressed += UndoLastUpgrade;
        SetupSelectCharacterActionRow();

        // Gắn tính năng nhấp nhả hoặc đè nút 3 giây để tăng liên tục với tần suất kiểm soát được
        if (_btnUpgradeDamage != null)
            UIButtonHelper.AttachHoldRepeat(_btnUpgradeDamage, AddDamageBonus, 3.0f, 0.25f, () => _isUpgradeMode);

        if (_btnUpgradeHealth != null)
            UIButtonHelper.AttachHoldRepeat(_btnUpgradeHealth, AddHealthBonus, 3.0f, 0.25f, () => _isUpgradeMode);

        if (_btnUpgradeDefense != null)
            UIButtonHelper.AttachHoldRepeat(_btnUpgradeDefense, AddDefenseBonus, 3.0f, 0.25f, () => _isUpgradeMode);

        // Initial state
        SetUpgradeButtonsState(enabled: false);
        if (_upgradeDetailsPanel != null) _upgradeDetailsPanel.Visible = false;
        RefreshLabels();

        // Responsive layout setup
        _characterDisplay = GetNodeOrNull<Node2D>("CharacterDisplay");
        if (_characterDisplay != null) _characterDisplayBaseScale = _characterDisplay.Scale;
        _pedestal = GetNodeOrNull<Control>("Pedestal");
        SetupPedestalAmbientAnimation();
        _avatarDock = GetNodeOrNull<Control>("AvatarDock");
        _avatarList = GetNodeOrNull<Control>("AvatarDock/AvatarList") ?? GetNodeOrNull<Control>("AvatarList");
        _infoPanel = GetNodeOrNull<Control>("InfoPanel");

        GetViewport().SizeChanged += UpdateResponsiveLayout;
        Resized += UpdateResponsiveLayout;
        UpdateResponsiveLayout();

        // Setup Sub-Tabs ("Thông số" & "Trang phục")
        _tabStats ??= GetNodeOrNull<Button>("InfoPanel/TabsHeader/SubTabsHBox/TabStats");
        _tabSkins ??= GetNodeOrNull<Button>("InfoPanel/TabsHeader/SubTabsHBox/TabSkins");
        _statsBody ??= GetNodeOrNull<Control>("InfoPanel/StatsFrame/BodyVBox");
        _skinsBody ??= GetNodeOrNull<Control>("InfoPanel/StatsFrame/SkinsBody");

        if (_tabStats != null) _styleTabStatsActive = _tabStats.GetThemeStylebox("normal");
        if (_tabSkins != null) _styleTabStatsInactive = _tabSkins.GetThemeStylebox("normal");

        if (_tabStats != null) _tabStats.Pressed += () => SwitchSubTab(0);
        if (_tabSkins != null)
        {
            _tabSkins.Pressed += () => SwitchSubTab(1);
            if (GameCatalog.IsSkinsFeatureLocked)
            {
                _tabSkins.Icon = null;
                MobileUiHelper.AttachFloatingLockBadge(
                    _tabSkins,
                    new Vector2(38f, 48f),
                    new Vector2(10f, -12f),
                    rotation: -0.15f,
                    zIndex: 0);
            }
        }

        _nameValueLabel = GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/HeaderRow/NameBanner/NameValue");
        _roleValueLabel = GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/RoleSection/RoleRow/RoleValueHBox/RoleValue");
        _roleBadgeLabel = GetNodeOrNull<Label>("InfoPanel/StatsFrame/BodyVBox/HeaderRow/RoleBadge/RoleBadgeHBox/RoleBadgeValue");
        SetupUnifiedLevelUi();

        // Khởi tạo hệ thống Nhân vật & Avatar List
        SetupAvatarsAndLockedOverlay();

        // Khởi tạo hệ thống Trang phục & Popup Mua Nhanh
        SetupSkinsAndModal();

        // Khởi tạo thanh hiển thị Vàng & Rau dùng chung
        _coinBar = GetNodeOrNull<CoinBar>("CurrenciesHBox/CoinBar") ?? GetNodeOrNull<CoinBar>("CoinBar");
        if (_coinBar != null)
        {
            _coinBar.SetCoins(_playerCoins, animate: false);
        }

        _rauBar = GetNodeOrNull<CoinBar>("CurrenciesHBox/RauBar") ?? GetNodeOrNull<CoinBar>("RauBar");
        if (_rauBar != null)
        {
            _rauBar.SetCoins(_playerRau, animate: false);
        }

        // Gắn hiệu ứng nhún (bounce) và tắt hover cho toàn bộ các nút bấm
        UIButtonHelper.AttachToAllButtons(this);

        if (_rememberedSubTabIndex != _currentSubTabIndex)
        {
            SwitchSubTab(_rememberedSubTabIndex);
        }
    }

    private bool HasBlockingOverlayActive()
    {
        if ((_quickBuyModal != null && _quickBuyModal.Visible) || (_failModal != null && _failModal.Visible))
        {
            return true;
        }
        if (MobileUiHelper.HasActiveGlobalOverlay(this)) return true;
        if (_shellModalHost != null && IsInstanceValid(_shellModalHost))
        {
            for (int i = 0; i < _shellModalHost.GetChildCount(); i++)
            {
                if (_shellModalHost.GetChild(i) is Control c && c.Visible && c.Name != "ToastBanner")
                {
                    return true;
                }
            }
        }
        return false;
    }

    public override void _Input(InputEvent @event)
    {
        if (!IsVisibleInTree() || _characters == null || _characters.Length <= 1) return;
        if (HasBlockingOverlayActive())
        {
            _stageSwipeTracking = false;
            return;
        }

        if (@event is InputEventScreenTouch st)
        {
            if (st.Pressed)
            {
                if (!_stageSwipeTracking && IsPointInCharacterStageZone(st.Position))
                {
                    _stageSwipeTracking = true;
                    _stageSwipeTouch = true;
                    _stageSwipeTouchIndex = st.Index;
                    _stageSwipeStartPos = st.Position;
                }
            }
            else if (_stageSwipeTracking && _stageSwipeTouch && st.Index == _stageSwipeTouchIndex)
            {
                FinishStageSwipe(st.Position);
            }
            return;
        }

        if (_stageSwipeTracking && _stageSwipeTouch) return;

        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed)
            {
                if (!_stageSwipeTracking && IsPointInCharacterStageZone(mb.Position))
                {
                    _stageSwipeTracking = true;
                    _stageSwipeTouch = false;
                    _stageSwipeStartPos = mb.Position;
                }
            }
            else if (_stageSwipeTracking && !_stageSwipeTouch)
            {
                FinishStageSwipe(mb.Position);
            }
        }
    }

    private bool IsPointInCharacterStageZone(Vector2 vpPos)
    {
        Vector2 local = GetGlobalTransformWithCanvas().AffineInverse() * vpPos;
        float leftBound = 330f;
        float rightBound = _infoPanel != null ? _infoPanel.Position.X - 16f : Size.X * 0.56f;
        float topBound = 110f;
        float bottomBound = _avatarDock != null ? _avatarDock.Position.Y - 12f : Size.Y - 180f;
        return local.X >= leftBound && local.X <= rightBound && local.Y >= topBound && local.Y <= bottomBound;
    }

    private void FinishStageSwipe(Vector2 endPos)
    {
        Vector2 delta = endPos - _stageSwipeStartPos;
        _stageSwipeTracking = false;
        _stageSwipeTouch = false;
        _stageSwipeTouchIndex = -1;

        if (Mathf.Abs(delta.X) < 68f || Mathf.Abs(delta.X) < Mathf.Abs(delta.Y) * 1.3f) return;

        int dir = delta.X < 0f ? 1 : -1;
        int nextIdx = (_selectedCharIndex + dir + _characters.Length) % _characters.Length;
        MobileUiHelper.HapticLight();
        SelectCharacter(nextIdx, animate: true);

        if (_characterDisplay != null)
        {
            float targetX = _characterDisplay.Position.X;
            _characterDisplay.Position = new Vector2(targetX + dir * 72f, _characterDisplay.Position.Y);
            _stageSlideTween?.Kill();
            _stageSlideTween = CreateTween();
            _stageSlideTween.TweenProperty(_characterDisplay, "position:x", targetX, 0.22f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        }
    }

    private void SwitchSubTab(int index)
    {
        if (_currentSubTabIndex == index) return;
        _currentSubTabIndex = index;
        _rememberedSubTabIndex = index;

        var colorActive = new Color(1f, 0.98f, 0.92f, 1f);
        var colorInactive = new Color(0.92f, 0.97f, 0.96f, 0.95f);
        var outlineActive = new Color(0.32f, 0.15f, 0.02f, 0.92f);
        var outlineInactive = new Color(0.03f, 0.14f, 0.18f, 0.90f);

        if (index == 0) // Chuyển sang Tab Thông số
        {
            ApplySubTabVisual(_tabStats, _styleTabStatsActive, colorActive, outlineActive, 34);
            ApplySubTabVisual(_tabSkins, _styleTabStatsInactive, colorInactive, outlineInactive, 32);

            AnimateTabContent(_skinsBody, _statsBody);
        }
        else // Chuyển sang Tab Trang phục
        {
            ApplySubTabVisual(_tabStats, _styleTabStatsInactive, colorInactive, outlineInactive, 32);
            ApplySubTabVisual(_tabSkins, _styleTabStatsActive, colorActive, outlineActive, 34);

            AnimateTabContent(_statsBody, _skinsBody);
        }
    }

    private void ApplySubTabVisual(Button tab, StyleBox style, Color fontColor, Color outlineColor, int fontSize)
    {
        if (tab == null) return;
        if (style != null)
        {
            tab.AddThemeStyleboxOverride("normal", style);
            tab.AddThemeStyleboxOverride("pressed", style);
            tab.AddThemeStyleboxOverride("hover", style);
            tab.AddThemeStyleboxOverride("hover_pressed", style);
        }
        tab.AddThemeColorOverride("font_color", fontColor);
        tab.AddThemeColorOverride("font_hover_color", Colors.White);
        tab.AddThemeColorOverride("font_focus_color", fontColor);
        tab.AddThemeColorOverride("font_pressed_color", fontColor);
        tab.AddThemeColorOverride("font_outline_color", outlineColor);
        tab.AddThemeFontSizeOverride("font_size", fontSize);
    }

    private void AnimateTabContent(Control hideContent, Control showContent)
    {
        if (hideContent != null)
        {
            hideContent.Visible = false;
        }

        if (showContent != null)
        {
            showContent.Visible = true;
            showContent.Modulate = new Color(1, 1, 1, 0);

            var tween = CreateTween();
            tween.TweenProperty(showContent, "modulate:a", 1.0f, 0.18f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }
    }

    private void SetupSkinsAndModal()
    {
        _skinsLockedOverlay = GetNodeOrNull<Control>("InfoPanel/StatsFrame/SkinsBody/SkinsLockedOverlay");
        if (_skinsLockedOverlay != null)
        {
            _skinsLockedOverlay.Visible = GameCatalog.IsSkinsFeatureLocked;
            _skinsLockedOverlay.MouseFilter = GameCatalog.IsSkinsFeatureLocked
                ? MouseFilterEnum.Stop
                : MouseFilterEnum.Ignore;
        }

        var skinsScroll = GetNodeOrNull<ScrollContainer>("InfoPanel/StatsFrame/SkinsBody/ScrollContainer");
        MobileUiHelper.AttachElasticOverscroll(skinsScroll);
        var cardsFlow = GetNodeOrNull<HFlowContainer>("InfoPanel/StatsFrame/SkinsBody/ScrollContainer/CardsMargin/CardsFlow");
        _cardOutfit = GetNodeOrNull<PanelContainer>("InfoPanel/StatsFrame/SkinsBody/ScrollContainer/CardsMargin/CardsFlow/CardOutfit");
        _cardHat = GetNodeOrNull<PanelContainer>("InfoPanel/StatsFrame/SkinsBody/ScrollContainer/CardsMargin/CardsFlow/CardHat");
        _btnOutfit = GetNodeOrNull<Button>("InfoPanel/StatsFrame/SkinsBody/ScrollContainer/CardsMargin/CardsFlow/CardOutfit/OutfitBtn");
        _btnHat = GetNodeOrNull<Button>("InfoPanel/StatsFrame/SkinsBody/ScrollContainer/CardsMargin/CardsFlow/CardHat/HatBtn");
        _hatTexture = GetNodeOrNull<TextureRect>("InfoPanel/StatsFrame/SkinsBody/ScrollContainer/CardsMargin/CardsFlow/CardHat/HatContent/HatTexture");
        _lockIcon = GetNodeOrNull<TextureRect>("InfoPanel/StatsFrame/SkinsBody/ScrollContainer/CardsMargin/CardsFlow/CardHat/LockLayer/LockIcon");

        if (_cardHat != null) _styleSkinCardNormal = _cardHat.GetThemeStylebox("panel");
        if (_cardOutfit != null) _styleSkinCardActive = _cardOutfit.GetThemeStylebox("panel");

        _skinCards.Clear();
        SkinItemMeta outfitMeta = FindSkinMeta("outfit_default");
        SkinItemMeta hatMeta = FindSkinMeta("hat_pink");

        if (_cardOutfit != null && outfitMeta != null)
        {
            var outfitTex = _cardOutfit.GetNodeOrNull<TextureRect>("OutfitContent/OutfitTexture");
            _cardOutfit.TooltipText = $"{outfitMeta.Name} — {outfitMeta.Summary}";
            AddSkinCardNameOverlay(_cardOutfit, outfitMeta.Name);
            _skinCards.Add(new SkinCardWidget { Meta = outfitMeta, Card = _cardOutfit, Icon = outfitTex, LockIcon = null });
            if (_btnOutfit != null) _btnOutfit.Pressed += () => OnSkinCardClicked(outfitMeta);
        }

        if (_cardHat != null && hatMeta != null)
        {
            _cardHat.TooltipText = $"{hatMeta.Name} — {hatMeta.Summary}";
            AddSkinCardNameOverlay(_cardHat, hatMeta.Name);
            if (_lockIcon != null) _lockIcon.Visible = false;
            var hatLockLayer = _cardHat.GetNodeOrNull<Control>("LockLayer");
            Control hatFloatingLock = hatLockLayer != null
                ? MobileUiHelper.AttachFloatingLockBadge(hatLockLayer, new Vector2(42f, 54f), new Vector2(-12f, -12f))
                : MobileUiHelper.AttachFloatingLockBadge(_cardHat, new Vector2(42f, 54f), new Vector2(-12f, -12f));
            _skinCards.Add(new SkinCardWidget { Meta = hatMeta, Card = _cardHat, Icon = _hatTexture, LockIcon = hatFloatingLock });
            if (_btnHat != null) _btnHat.Pressed += () => OnSkinCardClicked(hatMeta);
        }

        // Bổ sung các trang phục còn lại từ GameCatalog.Skins (Áo Dài Hoàng Kim, Nón Ngọc Bích, Áo Dài Chợ Đêm...)
        if (cardsFlow != null && _cardHat != null)
        {
            foreach (var skinMeta in GameCatalog.Skins)
            {
                if (skinMeta == null || skinMeta.Id == "outfit_default" || skinMeta.Id == "hat_pink") continue;
                var extraCard = _cardHat.Duplicate() as PanelContainer;
                if (extraCard == null) continue;

                extraCard.Name = $"CardSkin_{skinMeta.Id}";
                extraCard.TooltipText = $"{skinMeta.Name} — {skinMeta.Summary}";

                var iconRect = extraCard.GetNodeOrNull<TextureRect>("HatContent/HatTexture");
                var legacyLockRect = extraCard.GetNodeOrNull<TextureRect>("LockLayer/LockIcon");
                if (legacyLockRect != null) legacyLockRect.Visible = false;
                var extraLockLayer = extraCard.GetNodeOrNull<Control>("LockLayer");
                Control extraFloatingLock = extraLockLayer?.GetNodeOrNull<Control>("FloatingLockBadge")
                    ?? (extraLockLayer != null
                        ? MobileUiHelper.AttachFloatingLockBadge(extraLockLayer, new Vector2(42f, 54f), new Vector2(-12f, -12f))
                        : MobileUiHelper.AttachFloatingLockBadge(extraCard, new Vector2(42f, 54f), new Vector2(-12f, -12f)));
                var btn = extraCard.GetNodeOrNull<Button>("HatBtn");

                if (iconRect != null && !string.IsNullOrEmpty(skinMeta.IconPath))
                {
                    var tex = GD.Load<Texture2D>(skinMeta.IconPath);
                    if (tex != null) iconRect.Texture = tex;
                }

                // Cập nhật nhãn tên rõ nét trên dải mờ đáy (tránh đè vào viền dưới thẻ)
                AddSkinCardNameOverlay(extraCard, skinMeta.Name);

                var capturedSkin = skinMeta;
                if (btn != null)
                {
                    btn.Pressed += () => OnSkinCardClicked(capturedSkin);
                }

                cardsFlow.AddChild(extraCard);
                _skinCards.Add(new SkinCardWidget
                {
                    Meta = skinMeta,
                    Card = extraCard,
                    Icon = iconRect,
                    LockIcon = extraFloatingLock
                });
            }
        }

        // Khôi phục trạng thái trang phục đã mua/trang bị từ PlayerDataManager
        RefreshAllSkinCardsState();

        // Modal nodes
        _quickBuyModal = GetNodeOrNull<Control>("QuickBuyModal");
        _modalDialogBox = GetNodeOrNull<Control>("QuickBuyModal/Center/DialogBox");
        _modalBackdrop = GetNodeOrNull<Control>("QuickBuyModal/Backdrop");
        _modalCloseBtn = GetNodeOrNull<Button>("QuickBuyModal/Center/DialogBox/DialogVBox/HeaderHBox/CloseBtn");
        _modalCancelBtn = GetNodeOrNull<Button>("QuickBuyModal/Center/DialogBox/DialogVBox/ActionsHBox/CancelBtn");
        _modalBuyBtn = GetNodeOrNull<Button>("QuickBuyModal/Center/DialogBox/DialogVBox/ActionsHBox/BuyBtn");
        _modalItemTexture = GetNodeOrNull<TextureRect>("QuickBuyModal/Center/DialogBox/DialogVBox/PreviewHBox/PreviewBox/ItemTexture");
        _modalItemNameLabel = GetNodeOrNull<Label>("QuickBuyModal/Center/DialogBox/DialogVBox/PreviewHBox/InfoVBox/ItemName");
        _modalItemDescLabel = GetNodeOrNull<Label>("QuickBuyModal/Center/DialogBox/DialogVBox/PreviewHBox/InfoVBox/ItemDesc");
        _modalPriceIcon = GetNodeOrNull<TextureRect>("QuickBuyModal/Center/DialogBox/DialogVBox/PriceHBox/CoinIcon");
        _modalPriceLabel = GetNodeOrNull<Label>("QuickBuyModal/Center/DialogBox/DialogVBox/PriceHBox/PriceLabel");
        _modalBalanceLabel = GetNodeOrNull<Label>("QuickBuyModal/Center/DialogBox/DialogVBox/BalanceLabel");

        if (_modalCloseBtn != null) _modalCloseBtn.Pressed += CloseQuickBuyModal;
        if (_modalCancelBtn != null) _modalCancelBtn.Pressed += CloseQuickBuyModal;
        if (_modalBuyBtn != null) _modalBuyBtn.Pressed += ConfirmQuickBuy;

        ConfigureModalOutsideClick(_quickBuyModal, _modalBackdrop, _modalDialogBox, CloseQuickBuyModal);

        if (_quickBuyModal != null) _quickBuyModal.Visible = false;

        // Insufficient Funds Modal nodes
        _failModal = GetNodeOrNull<Control>("InsufficientFundsModal");
        _failDialogBox = GetNodeOrNull<Control>("InsufficientFundsModal/Center/DialogBox");
        _failBackdrop = GetNodeOrNull<Control>("InsufficientFundsModal/Backdrop");
        _failCloseBtn = GetNodeOrNull<Button>("InsufficientFundsModal/Center/DialogBox/DialogVBox/HeaderHBox/CloseBtn");
        _failCloseModalBtn = GetNodeOrNull<Button>("InsufficientFundsModal/Center/DialogBox/DialogVBox/ActionsHBox/CloseModalBtn");
        _failTitleLabel = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/HeaderHBox/TitleLabel");
        _failMessageLabel = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/MessageLabel");
        _failCostLabel = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/DetailBox/DetailVBox/CostRow/Label");
        _failCostValue = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/DetailBox/DetailVBox/CostRow/Value");
        _failCurrentValue = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/DetailBox/DetailVBox/CurrentRow/Value");
        _failMissingValue = GetNodeOrNull<Label>("InsufficientFundsModal/Center/DialogBox/DialogVBox/DetailBox/DetailVBox/MissingRow/Value");

        if (_failCloseBtn != null) _failCloseBtn.Pressed += CloseFailModal;
        if (_failCloseModalBtn != null) _failCloseModalBtn.Pressed += CloseFailModal;

        ConfigureModalOutsideClick(_failModal, _failBackdrop, _failDialogBox, CloseFailModal);

        if (_failModal != null) _failModal.Visible = false;
    }

    /// <summary>
    /// Đảm bảo vùng bên ngoài DialogBox truyền sự kiện bấm/chạm xuống Backdrop để đóng modal,
    /// đồng thời chặn click xuyên vào nội dung màn hình phía sau hoặc vào vùng bên trong hộp thoại.
    /// </summary>
    private static void ConfigureModalOutsideClick(Control modalRoot, Control backdrop, Control dialogBox, Action onDismiss)
    {
        if (modalRoot == null) return;

        var center = modalRoot.GetNodeOrNull<Control>("Center");
        if (center != null) center.MouseFilter = MouseFilterEnum.Ignore;
        if (dialogBox != null) dialogBox.MouseFilter = MouseFilterEnum.Stop;

        if (backdrop != null)
        {
            backdrop.MouseFilter = MouseFilterEnum.Stop;
            backdrop.GuiInput += (InputEvent @event) =>
            {
                bool isLeftClick = @event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left;
                bool isTouch = @event is InputEventScreenTouch st && st.Pressed;
                if (isLeftClick || isTouch)
                {
                    backdrop.AcceptEvent();
                    onDismiss?.Invoke();
                }
            };
        }
    }

    private void SetupSelectCharacterActionRow()
    {
        if (_upgradeBtn == null) return;
        var bodyVBox = _upgradeBtn.GetParent() as VBoxContainer;
        if (bodyVBox == null) return;

        var selectTex = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
        if (selectTex != null)
        {
            _selectBtnStyle = new StyleBoxTexture
            {
                Texture = selectTex,
                TextureMarginLeft = 38,
                TextureMarginTop = 0,
                TextureMarginRight = 38,
                TextureMarginBottom = 0,
                ContentMarginLeft = 24,
                ContentMarginRight = 24,
                ContentMarginTop = 12,
                ContentMarginBottom = 11
            };
        }

        var selectedTex = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_teal.png");
        if (selectedTex != null)
        {
            _selectedBtnStyle = new StyleBoxTexture
            {
                Texture = selectedTex,
                TextureMarginLeft = 38,
                TextureMarginTop = 0,
                TextureMarginRight = 38,
                TextureMarginBottom = 0,
                ContentMarginLeft = 24,
                ContentMarginRight = 24,
                ContentMarginTop = 12,
                ContentMarginBottom = 11,
                ModulateColor = new Color(0.84f, 0.92f, 0.92f, 0.92f)
            };
        }

        int btnIdx = _upgradeBtn.GetIndex();
        var actionRow = new HBoxContainer
        {
            Name = "ActionButtonsRow",
            Alignment = BoxContainer.AlignmentMode.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        actionRow.AddThemeConstantOverride("separation", 18);

        bodyVBox.RemoveChild(_upgradeBtn);
        bodyVBox.AddChild(actionRow);
        bodyVBox.MoveChild(actionRow, btnIdx);

        _selectCharBtn = new Button
        {
            Name = "SelectCharBtn",
            Text = "Chọn",
            CustomMinimumSize = new Vector2(236, 86),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        if (_orcishFont != null) _selectCharBtn.AddThemeFontOverride("font", _orcishFont);
        _selectCharBtn.AddThemeFontSizeOverride("font_size", 34);
        _selectCharBtn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.94f, 1f));
        _selectCharBtn.AddThemeColorOverride("font_hover_color", Colors.White);
        _selectCharBtn.AddThemeColorOverride("font_pressed_color", new Color(0.95f, 0.98f, 0.95f, 1f));
        _selectCharBtn.AddThemeColorOverride("font_disabled_color", new Color(0.86f, 0.96f, 0.94f, 0.90f));
        _selectCharBtn.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.24f, 0.12f, 0.95f));
        _selectCharBtn.AddThemeConstantOverride("outline_size", 4);
        _selectCharBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        _selectCharBtn.Pressed += OnSelectCharacterBtnPressed;

        _upgradeBtn.CustomMinimumSize = new Vector2(286, 86);
        _upgradeBtn.AddThemeFontSizeOverride("font_size", 36);

        actionRow.AddChild(_selectCharBtn);
        actionRow.AddChild(_upgradeBtn);
    }

    private void OnSelectCharacterBtnPressed()
    {
        if (_characters == null || _selectedCharIndex < 0 || _selectedCharIndex >= _characters.Length) return;
        var ch = _characters[_selectedCharIndex];
        if (ch == null || !ch.IsUnlocked) return;

        bool isSearching = (RealtimeMatchClient.Instance?.ActiveCustomRoom?.IsSearching ?? false)
            || (GetTree()?.CurrentScene is LobbyScreen lobby && lobby.IsAnySearchActive());
        if (isSearching)
        {
            MobileUiHelper.HapticHeavy();
            MobileUiHelper.ShowCenterToast(this, "Đang tìm trận — không thể đổi nhân vật lúc này!");
            return;
        }

        if (_data != null)
        {
            if (_data.SelectedCharacterIndex == _selectedCharIndex) return;
            _data.SetSelectedCharacter(_selectedCharIndex);
        }

        MobileUiHelper.HapticMedium();
        PlayHeroSignatureSelectAnimation(ch.Id);

        ApplyAvatarVisuals();
        UpdateSelectCharacterButtonState();
    }

    private void StopHeroSignatureSelectAnimation(bool restoreTransform = true)
    {
        if (_selectHeroAnimTween != null && _selectHeroAnimTween.IsValid())
        {
            _selectHeroAnimTween.Kill();
        }
        _selectHeroAnimTween = null;

        if (restoreTransform && _hasSelectHeroOrigTransform && _characterDisplay != null && IsInstanceValid(_characterDisplay))
        {
            _characterDisplay.Position = _selectHeroOrigPos;
            _characterDisplay.Rotation = 0f;
            _characterDisplay.Scale = _selectHeroOrigScale;
        }
        _hasSelectHeroOrigTransform = false;

        if (_selectHeroFxLayer != null && IsInstanceValid(_selectHeroFxLayer))
        {
            foreach (Node child in _selectHeroFxLayer.GetChildren())
            {
                child.QueueFree();
            }
        }
    }

    /// <summary>
    /// Mỗi nhân vật có hoạt ảnh đặc trưng riêng khi bấm nút "Chọn" (kèm hiệu ứng ánh sáng/hạt quanh bệ),
    /// thay vì chỉ phóng to thu nhỏ đơn điệu.
    /// </summary>
    private void PlayHeroSignatureSelectAnimation(int characterId)
    {
        if (_characterDisplay == null || !IsInstanceValid(_characterDisplay)) return;
        StopHeroSignatureSelectAnimation(restoreTransform: true);

        _selectHeroOrigPos = _characterDisplay.Position;
        _selectHeroOrigScale = _characterDisplay.Scale;
        _hasSelectHeroOrigTransform = true;

        var pos0 = _selectHeroOrigPos;
        var scl0 = _selectHeroOrigScale;
        var baseMod = _characterDisplay.Modulate;

        if (_selectHeroFxLayer == null || !IsInstanceValid(_selectHeroFxLayer))
        {
            _selectHeroFxLayer = new Control
            {
                Name = "SelectHeroFxLayer",
                MouseFilter = MouseFilterEnum.Ignore
            };
            AddChild(_selectHeroFxLayer);
            _selectHeroFxLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }

        // Tâm chân nhân vật trên bệ để phát sóng/hạt VFX
        Vector2 pedestalCenter = _pedestal != null
            ? _pedestal.Position + new Vector2(_pedestal.Size.X * 0.5f, _pedestal.Size.Y * 0.44f)
            : pos0 + new Vector2(0f, 160f);

        var tw = CreateTween();
        _selectHeroAnimTween = tw;

        switch (characterId)
        {
            case 0: // Bà Bảy: Lấy đà ngả nhẹ rồi vung nồi đập chấn động sóng vàng-ngọc + bùng tia sáng
            {
                tw.TweenProperty(_characterDisplay, "rotation", Mathf.DegToRad(-7f), 0.11f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "scale", new Vector2(scl0.X * 1.04f, scl0.Y * 0.94f), 0.11f);
                tw.Parallel().TweenProperty(_characterDisplay, "position:y", pos0.Y + 12f, 0.11f);

                tw.TweenProperty(_characterDisplay, "rotation", Mathf.DegToRad(6f), 0.10f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "scale", new Vector2(scl0.X * 0.96f, scl0.Y * 1.07f), 0.10f);
                tw.Parallel().TweenProperty(_characterDisplay, "position:y", pos0.Y - 26f, 0.10f);
                tw.TweenCallback(Callable.From(() =>
                {
                    SpawnSelectShockwaveRing(pedestalCenter, new Color(1.0f, 0.86f, 0.36f, 0.92f), 260f, 0.44f);
                    SpawnSelectBurstParticles(pedestalCenter - new Vector2(0, 60f), new Color(1f, 0.92f, 0.52f, 1f), new Color(0.55f, 0.98f, 0.72f, 1f), 14, riseSpeed: 120f);
                }));

                tw.TweenProperty(_characterDisplay, "rotation", 0f, 0.22f).SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "scale", scl0, 0.22f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "position", pos0, 0.20f).SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
                break;
            }
            case 1: // Chú Tư Bán Cá (Đỡ đòn): Dậm chân khóa khiên vững bàn thạch + vòng chắn xanh thép
            {
                tw.TweenProperty(_characterDisplay, "position:y", pos0.Y - 28f, 0.12f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "scale", new Vector2(scl0.X * 0.95f, scl0.Y * 1.05f), 0.12f);

                tw.TweenProperty(_characterDisplay, "position:y", pos0.Y + 14f, 0.09f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
                tw.Parallel().TweenProperty(_characterDisplay, "scale", new Vector2(scl0.X * 1.09f, scl0.Y * 0.91f), 0.09f);
                tw.TweenCallback(Callable.From(() =>
                {
                    SpawnSelectShockwaveRing(pedestalCenter, new Color(0.42f, 0.84f, 1.0f, 0.96f), 300f, 0.48f);
                    SpawnSelectShockwaveRing(pedestalCenter, new Color(0.84f, 0.95f, 1.0f, 0.85f), 210f, 0.34f);
                    SpawnSelectBurstParticles(pedestalCenter - new Vector2(0, 40f), new Color(0.46f, 0.88f, 1f, 1f), new Color(0.92f, 0.98f, 1f, 1f), 12, riseSpeed: 90f);
                }));

                tw.TweenProperty(_characterDisplay, "position", pos0, 0.24f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "scale", scl0, 0.24f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                break;
            }
            case 2: // Bé Ba Bán Hoa (Xạ thủ): Nhún nhảy uyển chuyển nghiêng mình tung mưa cánh hoa đào
            {
                tw.TweenProperty(_characterDisplay, "position:y", pos0.Y - 34f, 0.14f).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "rotation", Mathf.DegToRad(-9f), 0.14f);
                tw.TweenCallback(Callable.From(() =>
                {
                    SpawnSelectShockwaveRing(pedestalCenter, new Color(1.0f, 0.60f, 0.78f, 0.88f), 250f, 0.46f);
                    SpawnSelectBurstParticles(pos0 - new Vector2(0, 20f), new Color(1.0f, 0.56f, 0.76f, 1f), new Color(1.0f, 0.86f, 0.62f, 1f), 18, riseSpeed: 150f);
                }));

                tw.TweenProperty(_characterDisplay, "position:y", pos0.Y - 12f, 0.14f).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                tw.Parallel().TweenProperty(_characterDisplay, "rotation", Mathf.DegToRad(8f), 0.14f);

                tw.TweenProperty(_characterDisplay, "position", pos0, 0.20f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "rotation", 0f, 0.20f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                break;
            }
            case 3: // Cậu Năm Shipper (Sát thủ - Vào số 3!): Lướt tia chớp ngang hỏa tốc kèm dư ảnh cam-vàng
            {
                tw.TweenProperty(_characterDisplay, "position:x", pos0.X - 44f, 0.08f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
                tw.Parallel().TweenProperty(_characterDisplay, "rotation", Mathf.DegToRad(-10f), 0.08f);
                tw.Parallel().TweenProperty(_characterDisplay, "modulate", new Color(1.22f, 0.94f, 0.72f, 0.82f), 0.08f);
                tw.TweenCallback(Callable.From(() =>
                {
                    SpawnSelectSpeedStreaks(pos0, new Color(1.0f, 0.56f, 0.16f, 0.92f), new Color(1.0f, 0.90f, 0.42f, 0.95f));
                }));

                tw.TweenProperty(_characterDisplay, "position:x", pos0.X + 38f, 0.09f).SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "rotation", Mathf.DegToRad(11f), 0.09f);
                tw.Parallel().TweenProperty(_characterDisplay, "scale", new Vector2(scl0.X * 1.07f, scl0.Y * 0.95f), 0.09f);
                tw.TweenCallback(Callable.From(() =>
                {
                    SpawnSelectShockwaveRing(pedestalCenter, new Color(1.0f, 0.62f, 0.20f, 0.94f), 280f, 0.36f);
                    SpawnSelectBurstParticles(pos0, new Color(1.0f, 0.64f, 0.18f, 1f), new Color(1.0f, 0.94f, 0.48f, 1f), 14, riseSpeed: 80f);
                }));

                tw.TweenProperty(_characterDisplay, "position", pos0, 0.18f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "rotation", 0f, 0.18f);
                tw.Parallel().TweenProperty(_characterDisplay, "scale", scl0, 0.18f);
                tw.Parallel().TweenProperty(_characterDisplay, "modulate", baseMod, 0.18f);
                break;
            }
            case 4: // Tý Chuột (Cướp bóc): Nhảy kép lanh lẹ né trái-phải + tung tia vàng lá lấp lánh
            {
                tw.TweenProperty(_characterDisplay, "position", pos0 + new Vector2(-24f, -38f), 0.10f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "rotation", Mathf.DegToRad(-12f), 0.10f);

                tw.TweenProperty(_characterDisplay, "position", pos0 + new Vector2(22f, -26f), 0.11f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.InOut);
                tw.Parallel().TweenProperty(_characterDisplay, "rotation", Mathf.DegToRad(11f), 0.11f);
                tw.TweenCallback(Callable.From(() =>
                {
                    SpawnSelectShockwaveRing(pedestalCenter, new Color(0.45f, 0.98f, 0.64f, 0.90f), 240f, 0.38f);
                    SpawnSelectBurstParticles(pos0 - new Vector2(0, 10f), new Color(1.0f, 0.88f, 0.28f, 1f), new Color(0.46f, 0.98f, 0.66f, 1f), 16, riseSpeed: 135f);
                }));

                tw.TweenProperty(_characterDisplay, "position", pos0 + new Vector2(0f, 8f), 0.08f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
                tw.Parallel().TweenProperty(_characterDisplay, "scale", new Vector2(scl0.X * 1.07f, scl0.Y * 0.92f), 0.08f);
                tw.Parallel().TweenProperty(_characterDisplay, "rotation", 0f, 0.08f);

                tw.TweenProperty(_characterDisplay, "position", pos0, 0.16f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "scale", scl0, 0.16f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                break;
            }
            default: // Ông Chín Bán Kem (Khống chế - Băng giá): Nhấc nhẹ thanh thoát + lóe sáng băng lam & bão bông tuyết
            {
                tw.TweenProperty(_characterDisplay, "position:y", pos0.Y - 24f, 0.16f).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(_characterDisplay, "rotation", Mathf.DegToRad(-5f), 0.16f);
                tw.Parallel().TweenProperty(_characterDisplay, "modulate", new Color(0.84f, 1.12f, 1.24f, 1f), 0.16f);
                tw.TweenCallback(Callable.From(() =>
                {
                    SpawnSelectShockwaveRing(pedestalCenter, new Color(0.54f, 0.92f, 1.0f, 0.95f), 290f, 0.48f);
                    SpawnSelectShockwaveRing(pedestalCenter, new Color(0.88f, 0.98f, 1.0f, 0.85f), 190f, 0.34f);
                    SpawnSelectBurstParticles(pos0 - new Vector2(0, 30f), new Color(0.58f, 0.94f, 1.0f, 1f), new Color(0.95f, 0.99f, 1.0f, 1f), 18, riseSpeed: 110f);
                }));

                tw.TweenProperty(_characterDisplay, "position", pos0, 0.24f).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                tw.Parallel().TweenProperty(_characterDisplay, "rotation", 0f, 0.24f);
                tw.Parallel().TweenProperty(_characterDisplay, "modulate", baseMod, 0.26f);
                break;
            }
        }

        tw.TweenCallback(Callable.From(() =>
        {
            _hasSelectHeroOrigTransform = false;
            _selectHeroAnimTween = null;
        }));
    }

    private void SpawnSelectShockwaveRing(Vector2 center, Color ringColor, float endWidth, float duration)
    {
        if (_selectHeroFxLayer == null || !IsInstanceValid(_selectHeroFxLayer)) return;
        float startW = 64f;
        float startH = 22f;
        float endH = endWidth * 0.32f;

        var ring = new Panel
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Size = new Vector2(startW, startH),
            Position = center - new Vector2(startW * 0.5f, startH * 0.5f),
            Modulate = new Color(1f, 1f, 1f, 0.95f)
        };
        ring.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(ringColor.R, ringColor.G, ringColor.B, 0.16f),
            BorderColor = ringColor,
            BorderWidthLeft = 4,
            BorderWidthTop = 3,
            BorderWidthRight = 4,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 180,
            CornerRadiusTopRight = 180,
            CornerRadiusBottomRight = 180,
            CornerRadiusBottomLeft = 180
        });
        _selectHeroFxLayer.AddChild(ring);

        var tw = ring.CreateTween().SetParallel(true);
        tw.TweenProperty(ring, "size", new Vector2(endWidth, endH), duration).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(ring, "position", center - new Vector2(endWidth * 0.5f, endH * 0.5f), duration).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(ring, "modulate:a", 0f, duration).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tw.Chain().TweenCallback(Callable.From(() => { if (IsInstanceValid(ring)) ring.QueueFree(); }));
    }

    private void SpawnSelectBurstParticles(Vector2 origin, Color colA, Color colB, int count, float riseSpeed)
    {
        if (_selectHeroFxLayer == null || !IsInstanceValid(_selectHeroFxLayer)) return;
        var rng = new RandomNumberGenerator();
        rng.Randomize();

        for (int i = 0; i < count; i++)
        {
            float sz = rng.RandfRange(10f, 18f);
            Color c = (i % 2 == 0) ? colA : colB;
            var dot = new Panel
            {
                MouseFilter = MouseFilterEnum.Ignore,
                Size = new Vector2(sz, sz),
                PivotOffset = new Vector2(sz * 0.5f, sz * 0.5f),
                Position = origin + new Vector2(rng.RandfRange(-36f, 36f), rng.RandfRange(-28f, 28f)),
                Rotation = rng.RandfRange(0f, Mathf.Tau)
            };
            dot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = c,
                CornerRadiusTopLeft = (i % 3 == 0) ? 2 : 12,
                CornerRadiusTopRight = (i % 3 == 0) ? 2 : 12,
                CornerRadiusBottomRight = (i % 3 == 0) ? 2 : 12,
                CornerRadiusBottomLeft = (i % 3 == 0) ? 2 : 12
            });
            _selectHeroFxLayer.AddChild(dot);

            float angle = rng.RandfRange(0f, Mathf.Tau);
            float dist = rng.RandfRange(70f, 165f);
            Vector2 targetPos = dot.Position + new Vector2(Mathf.Cos(angle) * dist, Mathf.Sin(angle) * dist * 0.65f - riseSpeed);
            float dur = rng.RandfRange(0.36f, 0.58f);

            var tw = dot.CreateTween().SetParallel(true);
            tw.TweenProperty(dot, "position", targetPos, dur).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tw.TweenProperty(dot, "rotation", dot.Rotation + rng.RandfRange(-3f, 3f), dur);
            tw.TweenProperty(dot, "scale", new Vector2(0.25f, 0.25f), dur).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            tw.TweenProperty(dot, "modulate:a", 0f, dur).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            tw.Chain().TweenCallback(Callable.From(() => { if (IsInstanceValid(dot)) dot.QueueFree(); }));
        }
    }

    private void SpawnSelectSpeedStreaks(Vector2 center, Color colA, Color colB)
    {
        if (_selectHeroFxLayer == null || !IsInstanceValid(_selectHeroFxLayer)) return;
        float[] yOffsets = { -110f, -45f, 20f, 85f };
        for (int i = 0; i < yOffsets.Length; i++)
        {
            var streak = new ColorRect
            {
                MouseFilter = MouseFilterEnum.Ignore,
                Color = (i % 2 == 0) ? colA : colB,
                Size = new Vector2(150f + i * 24f, 6f),
                Position = new Vector2(center.X - 180f, center.Y + yOffsets[i])
            };
            _selectHeroFxLayer.AddChild(streak);
            var tw = streak.CreateTween().SetParallel(true);
            tw.TweenProperty(streak, "position:x", center.X + 160f, 0.24f).SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
            tw.TweenProperty(streak, "modulate:a", 0f, 0.26f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            tw.Chain().TweenCallback(Callable.From(() => { if (IsInstanceValid(streak)) streak.QueueFree(); }));
        }
    }

    private void OnSharedSelectedCharacterChanged(int index)
    {
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        ApplyAvatarVisuals();
        UpdateSelectCharacterButtonState();
    }

    private void UpdateSelectCharacterButtonState()
    {
        if (_selectCharBtn == null) return;

        bool hasChar = _characters != null && _selectedCharIndex >= 0 && _selectedCharIndex < _characters.Length;
        var ch = hasChar ? _characters[_selectedCharIndex] : null;
        bool showSelect = !_isUpgradeMode && ch != null && ch.IsUnlocked;

        _selectCharBtn.Visible = showSelect;
        if (_upgradeBtn != null)
        {
            _upgradeBtn.CustomMinimumSize = showSelect ? new Vector2(286, 86) : new Vector2(356, 90);
        }
        if (!showSelect) return;

        int equippedIdx = _data?.SelectedCharacterIndex ?? 0;
        bool isAlreadySelected = equippedIdx == _selectedCharIndex;

        _selectCharBtn.Text = isAlreadySelected ? "Đã chọn" : "Chọn";
        _selectCharBtn.Disabled = isAlreadySelected;
        _selectCharBtn.MouseDefaultCursorShape = isAlreadySelected ? CursorShape.Arrow : CursorShape.PointingHand;

        StyleBox st = isAlreadySelected ? (_selectedBtnStyle ?? _defaultBtnStyle) : (_selectBtnStyle ?? _defaultBtnStyle);
        if (st != null)
        {
            _selectCharBtn.AddThemeStyleboxOverride("normal", st);
            _selectCharBtn.AddThemeStyleboxOverride("hover", st);
            _selectCharBtn.AddThemeStyleboxOverride("pressed", st);
            _selectCharBtn.AddThemeStyleboxOverride("disabled", st);
        }
        _selectCharBtn.AddThemeColorOverride("font_outline_color", isAlreadySelected
            ? new Color(0.03f, 0.16f, 0.20f, 0.92f)
            : new Color(0.06f, 0.24f, 0.12f, 0.95f));
    }

    private void SetupAvatarsAndLockedOverlay()
    {
        _avatarCards.Clear();
        _avatarIcons.Clear();
        _avatarLocks.Clear();
        _avatarSelectedChecks.Clear();
        _avatarButtons.Clear();

        var checkIconTex = GD.Load<Texture2D>("res://assets/sprites/ui/shop_ui/icons/icon_check_owned.png");

        int totalChars = _characters?.Length ?? 0;
        var templateCard = _avatarList?.GetNodeOrNull<PanelContainer>("Avatar4")
            ?? _avatarList?.GetNodeOrNull<PanelContainer>("Avatar1");

        for (int i = 0; i < totalChars; i++)
        {
            int index = i;
            var card = _avatarList?.GetNodeOrNull<PanelContainer>($"Avatar{i}");
            if (card == null && templateCard != null && _avatarList != null)
            {
                card = templateCard.Duplicate() as PanelContainer;
                if (card != null)
                {
                    card.Name = $"Avatar{i}";
                    _avatarList.AddChild(card);
                }
            }

            _avatarCards.Add(card);
            if (card != null)
            {
                card.ClipContents = false;
                var icon = card.GetNodeOrNull<TextureRect>("AvatarIcon");
                var legacyLockCenter = card.GetNodeOrNull<Control>("LockCenter");
                if (legacyLockCenter != null) legacyLockCenter.Visible = false;
                var btn = card.GetNodeOrNull<Button>("AvatarBtn");
                if (icon != null)
                {
                    icon.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
                    icon.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
                }
                var floatingLock = MobileUiHelper.AttachFloatingLockBadge(
                    card,
                    new Vector2(32f, 42f),
                    new Vector2(-9f, -11f),
                    rotation: -0.15f,
                    zIndex: 0);
                _avatarIcons.Add(icon);
                _avatarLocks.Add(floatingLock);
                _avatarButtons.Add(btn);

                TextureRect checkBadge = null;
                if (checkIconTex != null)
                {
                    var badgeLayer = card.GetNodeOrNull<Control>("FloatingLockLayer");
                    if (badgeLayer == null)
                    {
                        badgeLayer = new Control
                        {
                            Name = "FloatingLockLayer",
                            ClipContents = false,
                            MouseFilter = MouseFilterEnum.Ignore
                        };
                        card.AddChild(badgeLayer);
                    }
                    var existingCheck = badgeLayer.GetNodeOrNull<TextureRect>("SelectedCheckBadge");
                    if (existingCheck != null)
                    {
                        badgeLayer.RemoveChild(existingCheck);
                        existingCheck.QueueFree();
                    }
                    checkBadge = new TextureRect
                    {
                        Name = "SelectedCheckBadge",
                        Texture = checkIconTex,
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                        Visible = false,
                        MouseFilter = MouseFilterEnum.Ignore
                    };
                    badgeLayer.AddChild(checkBadge);
                    checkBadge.SetAnchorsPreset(LayoutPreset.BottomRight);
                    checkBadge.OffsetLeft = -24f;
                    checkBadge.OffsetTop = -24f;
                    checkBadge.OffsetRight = 6f;
                    checkBadge.OffsetBottom = 6f;
                }
                _avatarSelectedChecks.Add(checkBadge);

                if (i == 0) _styleAvatarActive = card.GetThemeStylebox("panel");
                if (i == 1) _styleAvatarNormal = card.GetThemeStylebox("panel");

                if (btn != null)
                {
                    btn.Pressed += () => SelectCharacter(index);
                }
            }
            else
            {
                _avatarIcons.Add(null);
                _avatarLocks.Add(null);
                _avatarSelectedChecks.Add(null);
                _avatarButtons.Add(null);
            }
        }
        UpdateResponsiveLayout();

        _charLockedOverlay = GetNodeOrNull<Control>("InfoPanel/StatsFrame/CharacterLockedOverlay")
            ?? GetNodeOrNull<Control>("InfoPanel/CharacterLockedOverlay");
        _charBigLockIcon = _charLockedOverlay?.FindChild("BigLockIcon", true, false) as TextureRect;
        _charLockedCurrencyIcon = _charLockedOverlay?.FindChild("CoinIcon", true, false) as TextureRect;
        _charLockedPriceLabel = _charLockedOverlay?.FindChild("PriceLabel", true, false) as Label;
        _charBuyBtn = _charLockedOverlay?.FindChild("BuyCharBtn", true, false) as Button;

        if (_charBuyBtn != null)
        {
            _charBuyBtn.Pressed += OnBuyCurrentCharacterClicked;
        }

        // Khởi tạo trạng thái nhân vật ban đầu theo dữ liệu dùng chung (ưu tiên nhân vật đang xem trước từ Cửa hàng nếu có)
        int fallbackIndex = _data?.SelectedCharacterIndex ?? 0;
        int initialIndex = _data != null ? _data.ConsumePendingPreviewCharacterIndex(fallbackIndex) : fallbackIndex;
        SelectCharacter(initialIndex, animate: false);
    }

    private void SelectCharacter(int index, bool animate = true)
    {
        if (index < 0 || index >= _characters.Length) return;
        StopHeroSignatureSelectAnimation(restoreTransform: true);

        // Reset các điểm nâng cấp chưa xác nhận của nhân vật trước
        if (_isUpgradeMode)
        {
            _isUpgradeMode = false;
            SetUpgradeButtonsState(enabled: false);
        }
        ResetAllCumulativeBonuses();

        _selectedCharIndex = index;
        var character = _characters[index];

        // Cập nhật tên, cấp độ và vai trò
        if (_nameValueLabel != null) _nameValueLabel.Text = character.Name;
        if (_levelBadgeLabel != null) _levelBadgeLabel.Text = $"Lv.{character.UpgradeLevel}";
        if (_roleValueLabel != null) _roleValueLabel.Text = character.Role;
        if (_roleBadgeLabel != null) _roleBadgeLabel.Text = character.Role;
        RefreshUnifiedLevelRow(character);

        // Cập nhật chỉ số
        _currentDamage = character.Damage;
        _currentHealth = character.Health;
        _currentDefense = character.Defense;

        if (_progressDamage != null) _progressDamage.Value = _currentDamage;
        if (_progressHealth != null) _progressHealth.Value = Mathf.Clamp((float)_currentHealth / 400f * 100f, 0, 100);
        if (_progressDefense != null) _progressDefense.Value = _currentDefense;
        RefreshLabels();

        // Cập nhật ngoại hình & màu hiển thị nhân vật ở giữa sân khấu
        if (_characterDisplay != null)
        {
            if (_characterDisplay is AnimatedSprite2D stageAnim)
            {
                CharacterVisualCatalog.ApplyToStageSprite(stageAnim, character.Id, _characterDisplayBaseScale);
            }
            ApplyCharacterStageTint(animate);
        }

        // Cập nhật giao diện Lock Overlay trên InfoPanel
        if (_charLockedOverlay != null)
        {
            if (character.IsUnlocked)
            {
                if (animate && _charLockedOverlay.Visible)
                {
                    var tween = _charLockedOverlay.CreateTween();
                    tween.TweenProperty(_charLockedOverlay, "modulate:a", 0.0f, 0.15f)
                        .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
                    tween.Chain().TweenCallback(Callable.From(() =>
                    {
                        _charLockedOverlay.Visible = false;
                    }));
                }
                else
                {
                    _charLockedOverlay.Visible = false;
                }

                RefreshUnifiedLevelRow(character);
            }
            else
            {
                _charLockedOverlay.Visible = true;
                _charLockedOverlay.Modulate = new Color(1, 1, 1, 1);
                if (_charBigLockIcon != null)
                {
                    _charBigLockIcon.Scale = Vector2.One;
                    _charBigLockIcon.Modulate = new Color(1, 1, 1, 1f);
                }
                if (_charLockedPriceLabel != null)
                {
                    _charLockedPriceLabel.Text = $"{character.Price:N0} {GetCurrencyName(character.Currency)}";
                }
                if (_charLockedCurrencyIcon != null)
                {
                    var currencyIcon = GetCurrencyIcon(character.Currency);
                    if (currencyIcon != null) _charLockedCurrencyIcon.Texture = currencyIcon;
                }
                if (_upgradeBtn != null) _upgradeBtn.Disabled = true;
            }
        }

        // Ẩn lớp thông báo "Trang phục đang khóa" nếu chính nhân vật này đang bị khóa để tránh 2 lớp chữ đè lên nhau
        if (_skinsLockedOverlay != null)
        {
            _skinsLockedOverlay.Visible = GameCatalog.IsSkinsFeatureLocked && character.IsUnlocked;
        }

        // Cập nhật hiệu ứng bệ theo đúng bản sắc nhân vật (hoặc trạng thái khóa trầm)
        ApplyPedestalTheme(character.Id, character.IsUnlocked);

        // Cập nhật viền cho hàng Avatar
        ApplyAvatarVisuals();
    }

    private void ApplyAvatarVisuals()
    {
        int count = Mathf.Min(_avatarCards.Count, _characters?.Length ?? 0);
        int equippedIdx = _data?.SelectedCharacterIndex ?? 0;
        for (int i = 0; i < count; i++)
        {
            var card = _avatarCards[i];
            if (card != null && _styleAvatarActive != null && _styleAvatarNormal != null)
            {
                card.AddThemeStyleboxOverride("panel", i == _selectedCharIndex ? _styleAvatarActive : _styleAvatarNormal);
            }

            var lockIcon = _avatarLocks[i];
            if (lockIcon != null)
            {
                lockIcon.Visible = !_characters[i].IsUnlocked;
            }

            if (i < _avatarSelectedChecks.Count && _avatarSelectedChecks[i] != null)
            {
                _avatarSelectedChecks[i].Visible = _characters[i].IsUnlocked && i == equippedIdx;
            }

            var avatarIcon = _avatarIcons[i];
            if (avatarIcon != null)
            {
                var portraitTex = CharacterVisualCatalog.GetPortraitTexture(_characters[i].Id);
                if (portraitTex != null) avatarIcon.Texture = portraitTex;
                avatarIcon.Modulate = _characters[i].IsUnlocked
                    ? new Color(1, 1, 1, 1)
                    : new Color(0.45f, 0.45f, 0.55f, 0.8f);
            }
        }

        UpdateSelectCharacterButtonState();
    }

    private void OnBuyCurrentCharacterClicked()
    {
        if (_isApiBusy) return;
        var character = _characters[_selectedCharIndex];
        if (character.IsUnlocked) return;

        string unit = GetCurrencyName(character.Currency);
        var portraitTex = CharacterVisualCatalog.GetPortraitTexture(character.Id);
        int capturedIdx = _selectedCharIndex;
        MobileUiHelper.ShowConfirmDialog(
            this,
            "Mở khóa nhân vật",
            $"Dùng {character.Price:N0} {unit} để mở khóa tiểu thương {character.Name} ({character.Role})?",
            "Mở khóa",
            () => ExecuteBuyCurrentCharacter(capturedIdx),
            cancelText: "Hủy",
            icon: portraitTex);
    }

    private void ExecuteBuyCurrentCharacter(int charIndex)
    {
        if (_isApiBusy || _characters == null || charIndex < 0 || charIndex >= _characters.Length) return;
        var character = _characters[charIndex];
        if (character.IsUnlocked) return;

        if (_data != null && _data.IsOnlineSession && ApiClient.Instance != null)
        {
            _ = BuyCurrentCharacterOnlineAsync(charIndex, character);
            return;
        }

        bool unlocked = _data != null
            ? _data.TryUnlockCharacter(charIndex, autoSelect: false)
            : TrySpendCurrencyLocal(character.Currency, character.Price);

        if (unlocked)
        {
            character.IsUnlocked = true;
            PlayCharacterUnlockedEffects(charIndex, character);
        }
        else
        {
            // Không đủ tiền -> Mở modal cảnh báo đúng loại tiền tệ & nhân vật
            string unit = GetCurrencyName(character.Currency);
            OpenFailModal(
                character.Price,
                $"Bạn không có đủ {unit} để mở khóa nhân vật {character.Name}!",
                character.Currency,
                "Giá mở khóa:"
            );
        }
    }

    private async Task BuyCurrentCharacterOnlineAsync(int charIndex, CharacterProfile character)
    {
        var api = ApiClient.Instance;
        if (api == null || _data == null) return;

        _isApiBusy = true;
        string originalBtnText = _charBuyBtn?.Text ?? "Mở khóa";
        if (_charBuyBtn != null)
        {
            _charBuyBtn.Disabled = true;
            _charBuyBtn.Text = "Đang xử lý...";
        }

        try
        {
            var res = await api.BuyCharacterAsync(character.Id, character.Currency);
            if (!IsInstanceValid(this) || !IsInsideTree()) return;

            if (res.Success && res.Data != null)
            {
                _data.ApplyServerCharacterUnlock(res.Data, character.Currency, autoSelect: false);
                PlayCharacterUnlockedEffects(charIndex, _characters[charIndex]);
            }
            else
            {
                if (res.StatusCode == 400)
                {
                    await RefreshProfileFromServerAsync();
                    if (!IsInstanceValid(this) || !IsInsideTree()) return;
                }
                OpenFailModal(
                    character.Price,
                    string.IsNullOrWhiteSpace(res.Message)
                        ? $"Không thể mở khóa nhân vật {character.Name}!"
                        : res.Message,
                    character.Currency,
                    "Giá mở khóa:",
                    titleOverride: res.StatusCode == 400 ? null : "Không thể mở khóa"
                );
            }
        }
        finally
        {
            _isApiBusy = false;
            if (IsInstanceValid(_charBuyBtn))
            {
                _charBuyBtn.Disabled = false;
                _charBuyBtn.Text = originalBtnText;
            }
        }
    }

    private void PlayCharacterUnlockedEffects(int charIndex, CharacterProfile character)
    {
        MobileUiHelper.HapticMedium();
        // Hiệu ứng mở khóa hoành tráng:
        // 1. Ổ khóa lớn bung to và mờ dần
        if (_charBigLockIcon != null)
        {
            _charBigLockIcon.PivotOffset = _charBigLockIcon.Size / 2f;
            var lockTween = _charBigLockIcon.CreateTween().SetParallel(true);
            lockTween.TweenProperty(_charBigLockIcon, "scale", new Vector2(1.4f, 1.4f), 0.22f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            lockTween.TweenProperty(_charBigLockIcon, "modulate:a", 0.0f, 0.22f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        }

        // 2. Overlay mờ biến mất
        if (_charLockedOverlay != null)
        {
            var overlayTween = _charLockedOverlay.CreateTween();
            overlayTween.TweenProperty(_charLockedOverlay, "modulate:a", 0.0f, 0.25f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            overlayTween.Chain().TweenCallback(Callable.From(() =>
            {
                _charLockedOverlay.Visible = false;
                _charLockedOverlay.Modulate = new Color(1, 1, 1, 1);
                if (_charBigLockIcon != null)
                {
                    _charBigLockIcon.Scale = Vector2.One;
                    _charBigLockIcon.Modulate = new Color(1, 1, 1, 1f);
                }
            }));
        }

        // 3. Ổ khóa trên avatar biến mất & avatar sáng 100%
        if (charIndex >= 0 && charIndex < _avatarLocks.Count)
        {
            var avatarLock = _avatarLocks[charIndex];
            if (avatarLock != null)
            {
                avatarLock.PivotOffset = avatarLock.Size / 2f;
                var avTween = avatarLock.CreateTween().SetParallel(true);
                avTween.TweenProperty(avatarLock, "scale", new Vector2(1.5f, 1.5f), 0.2f);
                avTween.TweenProperty(avatarLock, "modulate:a", 0.0f, 0.2f);
                avTween.Chain().TweenCallback(Callable.From(() =>
                {
                    avatarLock.Visible = false;
                    avatarLock.Scale = Vector2.One;
                    avatarLock.Modulate = new Color(1, 1, 1, 1);
                }));
            }
        }

        if (charIndex >= 0 && charIndex < _avatarIcons.Count)
        {
            var avatarIcon = _avatarIcons[charIndex];
            if (avatarIcon != null)
            {
                var iconTween = avatarIcon.CreateTween();
                iconTween.TweenProperty(avatarIcon, "modulate", new Color(1, 1, 1, 1), 0.25f);
            }
        }

        // Bật hào quang đặc trưng của nhân vật + màn xuất hiện vinh danh 3 pha
        ApplyPedestalTheme(character.Id, isUnlocked: true);
        ApplyCharacterStageTint(animate: true);
        CharacterUnlockShowcase.Show(this, character, () =>
        {
            _data?.SetSelectedCharacter(charIndex);
            SelectCharacter(charIndex, animate: false);
        });

        // 4. Nhân vật trên sân khấu sáng rực rỡ
        if (_characterDisplay != null && charIndex == _selectedCharIndex)
        {
            var displayTween = _characterDisplay.CreateTween();
            displayTween.TweenProperty(
                _characterDisplay,
                "modulate",
                CharacterVisualCatalog.GetEffectiveTintWithSkin(character, _equippedSkinId),
                0.25f);
        }

        // 5. Cập nhật trạng thái nút nâng cấp & nút chọn nhân vật (không tự ý trang bị nếu người chơi bấm Đóng)
        if (charIndex == _selectedCharIndex)
        {
            RefreshUnifiedLevelRow(character);
            ApplyAvatarVisuals();
        }
    }

    private static SkinItemMeta FindSkinMeta(string skinId)
    {
        foreach (var s in GameCatalog.Skins)
        {
            if (s != null && string.Equals(s.Id, skinId, StringComparison.OrdinalIgnoreCase))
            {
                return s;
            }
        }
        return null;
    }

    private bool IsSkinUnlockedLocal(string skinId)
    {
        if (string.Equals(skinId, "outfit_default", StringComparison.OrdinalIgnoreCase)) return true;
        if (_data != null) return _data.IsSkinUnlocked(skinId);
        return string.Equals(skinId, "hat_pink", StringComparison.OrdinalIgnoreCase) && _isHatUnlocked;
    }

    private void ApplyCharacterStageTint(bool animate = false)
    {
        if (_characterDisplay == null || _characters == null || _selectedCharIndex < 0 || _selectedCharIndex >= _characters.Length)
            return;

        var character = _characters[_selectedCharIndex];
        Color effectiveTint = CharacterVisualCatalog.GetEffectiveTintWithSkin(character, _equippedSkinId);
        Color targetColor = character.IsUnlocked
            ? effectiveTint
            : effectiveTint * new Color(0.56f, 0.60f, 0.72f, 0.92f);

        if (animate)
        {
            var tween = _characterDisplay.CreateTween();
            tween.TweenProperty(_characterDisplay, "modulate", targetColor, 0.2f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }
        else
        {
            _characterDisplay.Modulate = targetColor;
        }
    }

    private void OnSkinCardClicked(SkinItemMeta skin)
    {
        if (GameCatalog.IsSkinsFeatureLocked) return;
        if (skin == null || MobileUiHelper.WasScrollDraggedRecently) return;
        if (!IsSkinUnlockedLocal(skin.Id))
        {
            OpenQuickBuyModal(skin);
            return;
        }

        _equippedSkinId = skin.Id;
        if (skin.Id == "outfit_default") _equippedSkinIndex = 0;
        else if (skin.Id == "hat_pink") _equippedSkinIndex = 1;

        _data?.TryEquipShopSkin(skin.Id);
        ApplySkinCardSelection();
        ApplyCharacterStageTint(animate: true);
    }

    private void RefreshAllSkinCardsState()
    {
        if (_data != null)
        {
            _isHatUnlocked = _data.IsHatUnlocked;
            _equippedSkinIndex = _data.EquippedSkinIndex;
            if (!string.IsNullOrWhiteSpace(_data.EquippedShopSkinId))
            {
                _equippedSkinId = _data.EquippedShopSkinId;
            }
        }

        if (_skinsLockedOverlay != null)
        {
            bool curUnlocked = _characters != null && _selectedCharIndex >= 0 && _selectedCharIndex < _characters.Length
                ? _characters[_selectedCharIndex].IsUnlocked
                : true;
            _skinsLockedOverlay.Visible = GameCatalog.IsSkinsFeatureLocked && curUnlocked;
        }

        foreach (var w in _skinCards)
        {
            bool unlocked = !GameCatalog.IsSkinsFeatureLocked && IsSkinUnlockedLocal(w.Meta.Id);
            if (w.LockIcon != null) w.LockIcon.Visible = !unlocked;
            if (w.Icon != null)
            {
                Color baseTint = w.Meta.IconTint;
                w.Icon.Modulate = unlocked
                    ? baseTint
                    : new Color(baseTint.R * 0.55f, baseTint.G * 0.55f, baseTint.B * 0.65f, 0.72f);
            }
        }

        ApplySkinCardSelection();
    }

    private void ApplySkinCardSelection()
    {
        if (_styleSkinCardActive == null || _styleSkinCardNormal == null) return;

        foreach (var w in _skinCards)
        {
            if (w.Card == null) continue;
            bool isSelected = string.Equals(w.Meta.Id, _equippedSkinId, StringComparison.OrdinalIgnoreCase);
            w.Card.AddThemeStyleboxOverride("panel", isSelected ? _styleSkinCardActive : _styleSkinCardNormal);
        }
    }

    private void OpenQuickBuyModal(SkinItemMeta skin)
    {
        if (_quickBuyModal == null || skin == null) return;
        _pendingQuickBuySkin = skin;

        if (_modalItemTexture != null && !string.IsNullOrEmpty(skin.IconPath))
        {
            var tex = GD.Load<Texture2D>(skin.IconPath);
            if (tex != null) _modalItemTexture.Texture = tex;
            _modalItemTexture.Modulate = skin.IconTint;
        }
        if (_modalItemNameLabel != null) _modalItemNameLabel.Text = skin.Name;
        if (_modalItemDescLabel != null)
        {
            _modalItemDescLabel.Text = !string.IsNullOrWhiteSpace(skin.Summary)
                ? $"{skin.Summary}\n{skin.Description}"
                : skin.Description;
        }

        string unit = GetCurrencyName(skin.Currency);
        int balance = GetBalance(skin.Currency);
        bool hasEnough = balance >= skin.Price;

        if (_modalPriceIcon != null)
        {
            var curIcon = GetCurrencyIcon(skin.Currency);
            if (curIcon != null) _modalPriceIcon.Texture = curIcon;
        }
        if (_modalPriceLabel != null)
        {
            _modalPriceLabel.Text = $"{skin.Price:N0} {unit}";
        }
        if (_modalBalanceLabel != null)
        {
            if (hasEnough)
            {
                _modalBalanceLabel.Text = $"Số dư hiện tại: {balance:N0} {unit}";
                _modalBalanceLabel.AddThemeColorOverride("font_color", new Color(0.65f, 0.6f, 0.8f, 1f));
            }
            else
            {
                _modalBalanceLabel.Text = $"Số dư hiện tại: {balance:N0} {unit} (Không đủ)";
                _modalBalanceLabel.AddThemeColorOverride("font_color", new Color(1f, 0.42f, 0.42f, 1f));
            }
        }

        AnimateModalOpen(_quickBuyModal, _modalDialogBox, ref _quickBuyTween);
    }

    private void CloseQuickBuyModal()
    {
        AnimateModalClose(_quickBuyModal, _modalDialogBox, ref _quickBuyTween);
    }

    private void ConfirmQuickBuy()
    {
        if (GameCatalog.IsSkinsFeatureLocked || _isApiBusy) return;
        var skin = _pendingQuickBuySkin ?? FindSkinMeta("hat_pink");
        if (skin == null) return;

        if (_data != null && _data.IsOnlineSession && ApiClient.Instance != null)
        {
            _ = BuySkinOnlineAsync(skin);
            return;
        }

        bool unlocked = _data != null
            ? _data.TryBuyShopSkin(skin.Id, skin.Currency, skin.Price)
            : TrySpendCurrencyLocal(skin.Currency, skin.Price);

        if (unlocked)
        {
            if (skin.Id == "hat_pink") _isHatUnlocked = true;
            PlaySkinUnlockedEffects(skin.Id);
        }
        else
        {
            CloseQuickBuyModal();
            string unit = GetCurrencyName(skin.Currency);
            OpenFailModal(
                skin.Price,
                $"Bạn không có đủ {unit} để mở khóa trang phục {skin.Name}!",
                skin.Currency,
                "Giá mở khóa:"
            );
        }
    }

    private async Task BuySkinOnlineAsync(SkinItemMeta skin)
    {
        var api = ApiClient.Instance;
        if (api == null || _data == null || skin == null) return;

        _isApiBusy = true;
        string originalBtnText = _modalBuyBtn?.Text ?? "Mua Ngay";
        if (_modalBuyBtn != null)
        {
            _modalBuyBtn.Disabled = true;
            _modalBuyBtn.Text = "Đang xử lý...";
        }

        try
        {
            var res = await api.BuySkinAsync(skin.Id, skin.Currency);
            if (!IsInstanceValid(this) || !IsInsideTree()) return;

            if (res.Success && res.Data != null)
            {
                _data.ApplyServerSkinUnlock(res.Data, skin.Currency, autoEquip: true);
                PlaySkinUnlockedEffects(skin.Id);
            }
            else
            {
                CloseQuickBuyModal();
                if (res.StatusCode == 400)
                {
                    await RefreshProfileFromServerAsync();
                    if (!IsInstanceValid(this) || !IsInsideTree()) return;
                }
                OpenFailModal(
                    skin.Price,
                    string.IsNullOrWhiteSpace(res.Message)
                        ? $"Không thể mở khóa trang phục {skin.Name}!"
                        : res.Message,
                    skin.Currency,
                    "Giá mở khóa:"
                );
            }
        }
        finally
        {
            _isApiBusy = false;
            if (IsInstanceValid(_modalBuyBtn))
            {
                _modalBuyBtn.Disabled = false;
                _modalBuyBtn.Text = originalBtnText;
            }
        }
    }

    private void PlaySkinUnlockedEffects(string skinId)
    {
        AudioManager.Instance?.PlaySfx("unlock", -10f, 0f);
        MobileUiHelper.HapticMedium();
        if (skinId == "hat_pink")
        {
            _isHatUnlocked = true;
            _equippedSkinIndex = 1;
        }
        _equippedSkinId = skinId;

        CloseQuickBuyModal();

        SkinCardWidget target = null;
        foreach (var w in _skinCards)
        {
            if (string.Equals(w.Meta.Id, skinId, StringComparison.OrdinalIgnoreCase))
            {
                target = w;
                break;
            }
        }

        if (target?.LockIcon != null)
        {
            var lockIcon = target.LockIcon;
            lockIcon.PivotOffset = lockIcon.Size / 2f;
            var lockTween = lockIcon.CreateTween().SetParallel(true);
            lockTween.TweenProperty(lockIcon, "scale", new Vector2(1.5f, 1.5f), 0.22f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            lockTween.TweenProperty(lockIcon, "modulate:a", 0.0f, 0.22f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            lockTween.Chain().TweenCallback(Callable.From(() =>
            {
                lockIcon.Visible = false;
                lockIcon.Scale = Vector2.One;
                lockIcon.Modulate = Colors.White;
            }));
        }

        if (target?.Icon != null)
        {
            var iconTween = target.Icon.CreateTween();
            iconTween.TweenProperty(target.Icon, "modulate", target.Meta.IconTint, 0.25f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        }

        ApplySkinCardSelection();
        ApplyCharacterStageTint(animate: true);
    }

    private void OpenFailModal(int price, string message, CurrencyType currency = CurrencyType.Gold, string costTitle = "Giá mở khóa:", string titleOverride = null)
    {
        AudioManager.Instance?.PlaySfx("error", -10f, 0f);
        if (_failModal == null) return;

        int balance = GetBalance(currency);
        int missing = Mathf.Max(0, price - balance);
        string unit = GetCurrencyName(currency);

        if (_failTitleLabel != null)
        {
            _failTitleLabel.Text = !string.IsNullOrWhiteSpace(titleOverride)
                ? titleOverride
                : (currency == CurrencyType.Rau ? "Không đủ Rau" : "Không đủ Vàng");
        }
        if (_failMessageLabel != null) _failMessageLabel.Text = message;
        if (_failCostLabel != null) _failCostLabel.Text = costTitle;
        if (_failCostValue != null) _failCostValue.Text = $"{price:N0} {unit}";
        if (_failCurrentValue != null) _failCurrentValue.Text = $"{balance:N0} {unit}";
        if (_failMissingValue != null) _failMissingValue.Text = $"{missing:N0} {unit}";

        AnimateModalOpen(_failModal, _failDialogBox, ref _failModalTween);
    }

    private void CloseFailModal()
    {
        AnimateModalClose(_failModal, _failDialogBox, ref _failModalTween);
    }

    private void AnimateModalOpen(Control modalRoot, Control dialogBox, ref Tween activeTween)
    {
        if (modalRoot == null) return;

        activeTween?.Kill();
        modalRoot.Visible = true;
        modalRoot.Modulate = new Color(1, 1, 1, 0);

        if (dialogBox != null)
        {
            if (!_modalBaseScales.TryGetValue(dialogBox, out var baseScale))
            {
                baseScale = dialogBox.Scale;
                _modalBaseScales[dialogBox] = baseScale;
            }

            dialogBox.PivotOffset = dialogBox.Size / 2f;
            dialogBox.Scale = baseScale * 0.85f;
        }

        var tween = CreateTween().SetParallel(true);
        tween.TweenProperty(modalRoot, "modulate:a", 1.0f, 0.18f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

        if (dialogBox != null)
        {
            Vector2 targetScale = _modalBaseScales[dialogBox];
            tween.TweenProperty(dialogBox, "scale", targetScale, 0.22f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }

        activeTween = tween;
    }

    private void AnimateModalClose(Control modalRoot, Control dialogBox, ref Tween activeTween)
    {
        if (modalRoot == null || !modalRoot.Visible) return;

        activeTween?.Kill();
        var tween = CreateTween().SetParallel(true);
        tween.TweenProperty(modalRoot, "modulate:a", 0.0f, 0.15f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);

        if (dialogBox != null)
        {
            Vector2 baseScale = _modalBaseScales.TryGetValue(dialogBox, out var saved) ? saved : dialogBox.Scale;
            tween.TweenProperty(dialogBox, "scale", baseScale * 0.85f, 0.15f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        }

        tween.Chain().TweenCallback(Callable.From(() =>
        {
            modalRoot.Visible = false;
        }));

        activeTween = tween;
    }

    private static string GetCurrencyName(CurrencyType currency) =>
        currency == CurrencyType.Rau ? "Rau" : "Vàng";

    private int GetBalance(CurrencyType currency) =>
        currency == CurrencyType.Rau ? _playerRau : _playerCoins;

    private Texture2D GetCurrencyIcon(CurrencyType currency) =>
        currency == CurrencyType.Rau ? _rauIconTexture : _goldIconTexture;

    private void OnSharedCurrenciesChanged(int coins, int rau)
    {
        _playerCoins = coins;
        _playerRau = rau;
        _coinBar?.SetCoins(_playerCoins, animate: true);
        _rauBar?.SetCoins(_playerRau, animate: true);
    }

    private void OnSharedInventoryChanged()
    {
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        RefreshAllSkinCardsState();
        ApplyCharacterStageTint(animate: false);
    }

    private bool TrySpendCoinsLocal(int amount) => TrySpendCurrencyLocal(CurrencyType.Gold, amount);

    private bool TrySpendCurrencyLocal(CurrencyType currency, int amount)
    {
        if (GetBalance(currency) < amount) return false;

        if (currency == CurrencyType.Rau)
        {
            _playerRau -= amount;
            _rauBar?.SetCoins(_playerRau, animate: true);
        }
        else
        {
            _playerCoins -= amount;
            _coinBar?.SetCoins(_playerCoins, animate: true);
        }

        return true;
    }

    public override void _ExitTree()
    {
        _pedestalGlowTween?.Kill();
        _pedestalRingTween?.Kill();
        foreach (var pt in _pedestalParticleTweens) pt?.Kill();
        _pedestalParticleTweens.Clear();
        _stageSlideTween?.Kill();
        StopHeroSignatureSelectAnimation(restoreTransform: false);
        _quickBuyTween?.Kill();
        _failModalTween?.Kill();
        if (_data != null)
        {
            _data.CurrenciesChanged -= OnSharedCurrenciesChanged;
            _data.InventoryChanged -= OnSharedInventoryChanged;
            _data.SelectedCharacterChanged -= OnSharedSelectedCharacterChanged;
            _data.RedDotSettingChanged -= OnRedDotSettingChanged;
        }
        if (GetViewport() != null)
        {
            GetViewport().SizeChanged -= UpdateResponsiveLayout;
        }
        Resized -= UpdateResponsiveLayout;
    }

    private void UpdateResponsiveLayout()
    {
        // Dùng chính kích thước local của CharacterScreen (tránh lệch khi _embeddedHost bị thu hẹp bởi SafeArea tai thỏ / đục lỗ trên điện thoại)
        Vector2 hostSize = (Size.X > 10f && Size.Y > 10f) ? Size : GetViewportRect().Size;

        // Trục sân khấu căn giữa khoảng trống giữa LeftSidebar (~316px + lề camera trái) và InfoPanel bên phải (~828px + lề phải)
        float sidebarW = 316f + _shellSafeLeftInset;
        float infoRightMargin = 48f + _shellSafeRightInset;
        const float infoPanelW = 780f;
        float rightEdgeOfStage = Mathf.Max(sidebarW + 440f, hostSize.X - infoRightMargin - infoPanelW);
        float stageCenterX = (sidebarW + rightEdgeOfStage) * 0.5f;

        // 1. Căn bục Trống Đồng to rõ, cân đối kèm ánh sáng hào quang nhẹ
        if (_pedestal != null)
        {
            const float pedestalW = 408f;
            const float pedestalH = 140f;
            _pedestal.AnchorLeft = 0.0f;
            _pedestal.AnchorRight = 0.0f;
            _pedestal.AnchorTop = 1.0f;
            _pedestal.AnchorBottom = 1.0f;
            _pedestal.OffsetLeft = stageCenterX - pedestalW * 0.5f;
            _pedestal.OffsetRight = stageCenterX + pedestalW * 0.5f;
            _pedestal.OffsetBottom = -216f;
            _pedestal.OffsetTop = -216f - pedestalH;
            _pedestal.PivotOffset = new Vector2(pedestalW * 0.5f, pedestalH * 0.5f);
        }

        if (_pedestalAura != null && IsInstanceValid(_pedestalAura))
        {
            const float auraW = 484f;
            const float auraH = 176f;
            _pedestalAura.AnchorLeft = 0.0f;
            _pedestalAura.AnchorRight = 0.0f;
            _pedestalAura.AnchorTop = 1.0f;
            _pedestalAura.AnchorBottom = 1.0f;
            _pedestalAura.OffsetLeft = stageCenterX - auraW * 0.5f;
            _pedestalAura.OffsetRight = stageCenterX + auraW * 0.5f;
            _pedestalAura.OffsetBottom = -196f;
            _pedestalAura.OffsetTop = -196f - auraH;
            _pedestalAura.PivotOffset = new Vector2(auraW * 0.5f, auraH * 0.5f);
        }

        if (_pedestalVfxLayer != null && IsInstanceValid(_pedestalVfxLayer))
        {
            const float vfxW = 500f;
            const float vfxH = 620f;
            _pedestalVfxLayer.AnchorLeft = 0.0f;
            _pedestalVfxLayer.AnchorRight = 0.0f;
            _pedestalVfxLayer.AnchorTop = 1.0f;
            _pedestalVfxLayer.AnchorBottom = 1.0f;
            _pedestalVfxLayer.OffsetLeft = stageCenterX - vfxW * 0.5f;
            _pedestalVfxLayer.OffsetRight = stageCenterX + vfxW * 0.5f;
            _pedestalVfxLayer.OffsetBottom = -216f;
            _pedestalVfxLayer.OffsetTop = -216f - vfxH;
        }

        // 2. Căn nhân vật đứng đúng tâm mặt trên bục Trống Đồng (bàn chân Mrs.7 cách tâm +299px ở scale 0.62 -> đáp đúng Y = -301px)
        if (_characterDisplay != null)
        {
            _characterDisplay.Position = new Vector2(stageCenterX, hostSize.Y - 600f);
        }

        // 3. Căn thanh dock ô nhân vật thẳng trục dưới bục Trống Đồng (avatar nền trong suốt ôm kín trọn khung)
        if (_avatarDock != null)
        {
            float dockW = Mathf.Min(756f, Mathf.Max(540f, rightEdgeOfStage - sidebarW - 16f));
            const float dockH = 156f;
            _avatarDock.AnchorLeft = 0.0f;
            _avatarDock.AnchorRight = 0.0f;
            _avatarDock.AnchorTop = 1.0f;
            _avatarDock.AnchorBottom = 1.0f;
            _avatarDock.OffsetLeft = stageCenterX - dockW * 0.5f;
            _avatarDock.OffsetRight = stageCenterX + dockW * 0.5f;
            _avatarDock.OffsetBottom = -24f;
            _avatarDock.OffsetTop = -24f - dockH;

            int avatarCount = _avatarCards.Count;
            if (avatarCount > 0 && _avatarList is HBoxContainer avatarBox)
            {
                float innerDockW = dockW - 56f;
                int sep = avatarCount <= 6 ? 10 : 6;
                float cardSize = Mathf.Clamp(Mathf.Floor((innerDockW - sep * (avatarCount - 1)) / avatarCount), 76f, 108f);
                avatarBox.AddThemeConstantOverride("separation", sep);
                for (int i = 0; i < avatarCount; i++)
                {
                    if (_avatarCards[i] != null)
                    {
                        _avatarCards[i].CustomMinimumSize = new Vector2(cardSize, cardSize);
                    }
                }
            }
        }

        // 4. Căn bảng thông số (InfoPanel) bám mép phải với khoảng đệm an toàn
        if (_infoPanel != null)
        {
            _infoPanel.AnchorLeft = 1.0f;
            _infoPanel.AnchorRight = 1.0f;
            _infoPanel.AnchorTop = 0.0f;
            _infoPanel.AnchorBottom = 0.0f;

            _infoPanel.OffsetRight = -infoRightMargin;
            _infoPanel.OffsetLeft = -(infoRightMargin + infoPanelW);
            _infoPanel.OffsetTop = 126f;
            _infoPanel.OffsetBottom = Mathf.Min(hostSize.Y - 56f, 962f);
        }
    }

    private void SetupUnifiedLevelUi()
    {
        if (_btnUpgradeDamage != null) _btnUpgradeDamage.Visible = false;
        if (_btnUpgradeHealth != null) _btnUpgradeHealth.Visible = false;
        if (_btnUpgradeDefense != null) _btnUpgradeDefense.Visible = false;
        if (_upgradeDetailsPanel != null) _upgradeDetailsPanel.Visible = false;

        var headerRow = GetNodeOrNull<HBoxContainer>("InfoPanel/StatsFrame/BodyVBox/HeaderRow");
        var nameBanner = GetNodeOrNull<Control>("InfoPanel/StatsFrame/BodyVBox/HeaderRow/NameBanner");
        var roleBadge = GetNodeOrNull<Control>("InfoPanel/StatsFrame/BodyVBox/HeaderRow/RoleBadge");
        if (nameBanner != null) nameBanner.CustomMinimumSize = new Vector2(456, 72);
        if (roleBadge != null) roleBadge.Visible = false;
        if (headerRow != null)
        {
            headerRow.AddThemeConstantOverride("separation", 14);
            if (headerRow.GetNodeOrNull("LevelBadgePill") == null)
            {
                var lvPill = new PanelContainer
                {
                    Name = "LevelBadgePill",
                    CustomMinimumSize = new Vector2(104, 58),
                    SizeFlagsVertical = SizeFlags.ShrinkCenter,
                    MouseFilter = MouseFilterEnum.Ignore
                };
                lvPill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = new Color(0.11f, 0.30f, 0.30f, 0.96f),
                    BorderColor = new Color(0.96f, 0.80f, 0.34f, 0.95f),
                    BorderWidthLeft = 2,
                    BorderWidthTop = 2,
                    BorderWidthRight = 2,
                    BorderWidthBottom = 2,
                    CornerRadiusTopLeft = 14,
                    CornerRadiusTopRight = 14,
                    CornerRadiusBottomRight = 14,
                    CornerRadiusBottomLeft = 14,
                    ContentMarginLeft = 12,
                    ContentMarginRight = 12,
                    ContentMarginTop = 6,
                    ContentMarginBottom = 5
                });
                _levelBadgeLabel = new Label
                {
                    Text = "Lv.1",
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    MouseFilter = MouseFilterEnum.Ignore
                };
                if (_orcishFont != null) _levelBadgeLabel.AddThemeFontOverride("font", _orcishFont);
                _levelBadgeLabel.AddThemeFontSizeOverride("font_size", 28);
                _levelBadgeLabel.AddThemeColorOverride("font_color", new Color(1f, 0.91f, 0.56f, 1f));
                _levelBadgeLabel.AddThemeColorOverride("font_outline_color", new Color(0.18f, 0.08f, 0.01f, 0.95f));
                _levelBadgeLabel.AddThemeConstantOverride("outline_size", 4);
                lvPill.AddChild(_levelBadgeLabel);
                headerRow.AddChild(lvPill);
                if (nameBanner != null) headerRow.MoveChild(lvPill, nameBanner.GetIndex() + 1);
            }
        }

        // Thêm cột thông số gọn, thẳng hàng bên phải mỗi thanh (không nhồi chữ đè lên thanh ngắn)
        (_dmgValOutLabel, _dmgDeltaOutLabel) = AttachStatReadoutColumn("StatDamageRow");
        (_hpValOutLabel, _hpDeltaOutLabel) = AttachStatReadoutColumn("StatHealthRow");
        (_defValOutLabel, _defDeltaOutLabel) = AttachStatReadoutColumn("StatDefenseRow");

        // Chèn dải họa tiết vàng filigree tách riêng chính giữa khối chỉ số và khối Vai trò / Lên cấp
        var innerVBox = GetNodeOrNull<VBoxContainer>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox");
        var roleSection = GetNodeOrNull<CenterContainer>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/RoleSection");
        if (innerVBox != null && roleSection != null && innerVBox.GetNodeOrNull("StatsFiligreeDivider") == null)
        {
            var filigreeTex = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/panels/filigree_stats_divider.png");
            if (filigreeTex != null)
            {
                var filigreeWrap = new MarginContainer
                {
                    Name = "StatsFiligreeDivider",
                    MouseFilter = MouseFilterEnum.Ignore
                };
                filigreeWrap.AddThemeConstantOverride("margin_top", 6);
                filigreeWrap.AddThemeConstantOverride("margin_bottom", 6);
                filigreeWrap.AddChild(new TextureRect
                {
                    Texture = filigreeTex,
                    CustomMinimumSize = new Vector2(0, 28),
                    SizeFlagsHorizontal = SizeFlags.ExpandFill,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    MouseFilter = MouseFilterEnum.Ignore
                });
                innerVBox.AddChild(filigreeWrap);
                innerVBox.MoveChild(filigreeWrap, roleSection.GetIndex());
            }
        }

        var roleRow = GetNodeOrNull<HBoxContainer>("InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/RoleSection/RoleRow");
        if (roleSection != null && roleRow != null && roleSection.GetNodeOrNull("InnerMetaVBox") == null)
        {
            var metaVBox = new VBoxContainer
            {
                Name = "InnerMetaVBox",
                Alignment = BoxContainer.AlignmentMode.Center,
                MouseFilter = MouseFilterEnum.Ignore
            };
            metaVBox.AddThemeConstantOverride("separation", 12);
            roleSection.RemoveChild(roleRow);
            metaVBox.AddChild(roleRow);
            roleRow.CustomMinimumSize = new Vector2(540, 0);

            _levelUpgradeSummaryRow = new HBoxContainer
            {
                Name = "LevelUpgradeSummaryRow",
                CustomMinimumSize = new Vector2(540, 42),
                Alignment = BoxContainer.AlignmentMode.Begin,
                MouseFilter = MouseFilterEnum.Ignore
            };
            _levelUpgradeSummaryRow.AddThemeConstantOverride("separation", 14);

            _levelUpgradeSummaryLabel = new Label
            {
                Text = "Cấp kế: Lv.2",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore
            };
            if (_orcishFont != null) _levelUpgradeSummaryLabel.AddThemeFontOverride("font", _orcishFont);
            _levelUpgradeSummaryLabel.AddThemeFontSizeOverride("font_size", 26);
            _levelUpgradeSummaryLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.96f, 0.80f, 1f));
            _levelUpgradeSummaryLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.10f, 0.13f, 0.86f));
            _levelUpgradeSummaryLabel.AddThemeConstantOverride("outline_size", 2);
            _levelUpgradeSummaryRow.AddChild(_levelUpgradeSummaryLabel);

            _levelUpgradeCoinIcon = new TextureRect
            {
                Texture = _goldIconTexture,
                CustomMinimumSize = new Vector2(30, 30),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore
            };
            _levelUpgradeSummaryRow.AddChild(_levelUpgradeCoinIcon);

            _levelUpgradeCostLabel = new Label
            {
                Text = "1,600",
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore
            };
            if (_orcishFont != null) _levelUpgradeCostLabel.AddThemeFontOverride("font", _orcishFont);
            _levelUpgradeCostLabel.AddThemeFontSizeOverride("font_size", 28);
            _levelUpgradeCostLabel.AddThemeColorOverride("font_color", new Color(1f, 0.88f, 0.34f, 1f));
            _levelUpgradeCostLabel.AddThemeColorOverride("font_outline_color", new Color(0.18f, 0.08f, 0.01f, 0.92f));
            _levelUpgradeCostLabel.AddThemeConstantOverride("outline_size", 3);
            _levelUpgradeSummaryRow.AddChild(_levelUpgradeCostLabel);

            metaVBox.AddChild(_levelUpgradeSummaryRow);
            roleSection.AddChild(metaVBox);
        }
    }

    private (Label ValueLabel, Label DeltaLabel) AttachStatReadoutColumn(string rowName)
    {
        var row = GetNodeOrNull<HBoxContainer>($"InfoPanel/StatsFrame/BodyVBox/StatsInnerBox/InnerVBox/StatsRowsVBox/{rowName}");
        if (row == null) return (null, null);

        var lbl = row.GetNodeOrNull<Label>("Label");
        if (lbl != null)
        {
            lbl.CustomMinimumSize = new Vector2(158, 0);
            lbl.AddThemeFontSizeOverride("font_size", 28);
        }
        var oldReadout = row.GetNodeOrNull<Control>("StatReadoutBox");
        if (oldReadout != null) oldReadout.QueueFree();

        var box = new HBoxContainer
        {
            Name = "StatReadoutBox",
            CustomMinimumSize = new Vector2(142, 0),
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            Alignment = BoxContainer.AlignmentMode.End,
            MouseFilter = MouseFilterEnum.Ignore
        };
        box.AddThemeConstantOverride("separation", 6);

        var valLbl = new Label
        {
            CustomMinimumSize = new Vector2(62, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        if (_orcishFont != null) valLbl.AddThemeFontOverride("font", _orcishFont);
        valLbl.AddThemeFontSizeOverride("font_size", 26);
        valLbl.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.94f, 1f));
        valLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.10f, 0.13f, 0.92f));
        valLbl.AddThemeConstantOverride("outline_size", 3);
        box.AddChild(valLbl);

        var deltaLbl = new Label
        {
            CustomMinimumSize = new Vector2(74, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        if (_orcishFont != null) deltaLbl.AddThemeFontOverride("font", _orcishFont);
        deltaLbl.AddThemeFontSizeOverride("font_size", 23);
        deltaLbl.AddThemeColorOverride("font_color", new Color(0.46f, 0.98f, 0.60f, 1f));
        deltaLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.10f, 0.13f, 0.88f));
        deltaLbl.AddThemeConstantOverride("outline_size", 2);
        box.AddChild(deltaLbl);

        row.AddChild(box);
        return (valLbl, deltaLbl);
    }

    private void ComputeNextLevelStep(CharacterProfile ch, out int addDmgLv, out int addHpLv, out int addDefLv, out int totalCost)
    {
        addDmgLv = 0;
        addHpLv = 0;
        addDefLv = 0;
        totalCost = 0;
        if (ch == null) return;

        if (ch.Damage + PlayerDataManager.DamagePerUpgradeLevel <= PlayerDataManager.MaxCombatStatValue)
            addDmgLv = 1;
        if (ch.HealthLevel + 1 <= MaxHealthLevelCap)
            addHpLv = 1;
        if (ch.Defense + PlayerDataManager.DefensePerUpgradeLevel <= PlayerDataManager.MaxCombatStatValue)
            addDefLv = 1;

        totalCost = addDmgLv * CostPerDamage + addHpLv * CostPerHealth + addDefLv * CostPerDefense;
    }

    private void RefreshUnifiedLevelRow(CharacterProfile ch)
    {
        if (ch == null) return;
        ComputeNextLevelStep(ch, out int addDmgLv, out int addHpLv, out int addDefLv, out int totalCost);
        bool isMax = addDmgLv + addHpLv + addDefLv == 0;
        int curLv = ch.UpgradeLevel;

        if (_levelBadgeLabel != null)
        {
            _levelBadgeLabel.Text = $"Lv.{curLv}";
        }
        if (_levelUpgradeSummaryLabel != null)
        {
            _levelUpgradeSummaryLabel.Text = isMax
                ? "Đã đạt cấp tối đa"
                : $"Lv.{curLv} → Lv.{curLv + 1}";
            _levelUpgradeSummaryLabel.AddThemeColorOverride("font_color",
                isMax ? new Color(1f, 0.88f, 0.45f, 1f) : new Color(0.62f, 0.96f, 0.72f, 1f));
        }
        if (_levelUpgradeCoinIcon != null) _levelUpgradeCoinIcon.Visible = !isMax;
        if (_levelUpgradeCostLabel != null)
        {
            _levelUpgradeCostLabel.Visible = !isMax;
            _levelUpgradeCostLabel.Text = totalCost.ToString("N0");
            _levelUpgradeCostLabel.AddThemeColorOverride("font_color",
                _playerCoins >= totalCost ? new Color(1f, 0.88f, 0.34f, 1f) : new Color(1f, 0.48f, 0.42f, 1f));
        }
        if (_upgradeBtn != null && !_isApiBusy)
        {
            _upgradeBtn.Disabled = !ch.IsUnlocked || isMax;
            _upgradeBtn.Text = isMax ? "Tối đa" : $"Lên Lv.{curLv + 1}";
            ApplyBtnStyle(_defaultBtnStyle);
        }
        UpdateUpgradeBreadcrumbDot();
    }

    private void OnUpgradeBtnPressed()
    {
        if (_isApiBusy || _characters == null || _selectedCharIndex < 0 || _selectedCharIndex >= _characters.Length) return;
        var character = _characters[_selectedCharIndex];
        if (!character.IsUnlocked) return;

        ComputeNextLevelStep(character, out int addDmgLv, out int addHpLv, out int addDefLv, out int totalCost);
        if (addDmgLv + addHpLv + addDefLv == 0) return;

        _bonusDamage = addDmgLv * PlayerDataManager.DamagePerUpgradeLevel;
        _bonusHealth = addHpLv * PlayerDataManager.HealthPerUpgradeLevel;
        _bonusDefense = addDefLv * PlayerDataManager.DefensePerUpgradeLevel;

        if (_playerCoins < totalCost)
        {
            _bonusDamage = 0;
            _bonusHealth = 0;
            _bonusDefense = 0;
            OpenFailModal(
                totalCost,
                $"Bạn không có đủ Vàng để nâng cấp {character.Name} lên Lv.{character.UpgradeLevel + 1}!",
                CurrencyType.Gold,
                "Chi phí nâng cấp:"
            );
            return;
        }

        var parts = new List<string>();
        if (_bonusDamage > 0) parts.Add($"Sát thương +{_bonusDamage}");
        if (_bonusHealth > 0) parts.Add($"Máu +{_bonusHealth}");
        if (_bonusDefense > 0) parts.Add($"Chống chịu +{_bonusDefense}%");

        MobileUiHelper.ShowConfirmDialog(
            this,
            $"Nâng lên Lv.{character.UpgradeLevel + 1}",
            $"Nâng cấp {character.Name} ({string.Join(", ", parts)}) với chi phí {totalCost:N0} Vàng?",
            "Nâng cấp",
            ExecuteConfirmUpgradeCommitted,
            cancelText: "Hủy",
            icon: _goldIconTexture);
    }

    private void SetUpgradeButtonsState(bool enabled)
    {
        var color = enabled ? new Color(1f, 1f, 1f, 1f) : new Color(1f, 1f, 1f, 0.82f);

        SetButtonState(_btnUpgradeDamage, enabled, color);
        SetButtonState(_btnUpgradeHealth, enabled, color);
        SetButtonState(_btnUpgradeDefense, enabled, color);
    }

    private void SetButtonState(BaseButton btn, bool enabled, Color color)
    {
        if (btn == null) return;
        btn.Modulate = color;
        if (btn is TextureButton tb) tb.Disabled = !enabled;
        else if (btn is Button b) b.Disabled = !enabled;
    }

    private void AddDamageBonus()
    {
        if (!_isUpgradeMode) return;
        if (_currentDamage + _bonusDamage + 5 <= 100)
        {
            _bonusDamage += 5;
            _upgradeHistory.Push(StatType.Damage);
            UpdateCumulativeUI();
        }
    }

    private void AddHealthBonus()
    {
        if (!_isUpgradeMode) return;
        _bonusHealth += 10;
        _upgradeHistory.Push(StatType.Health);
        UpdateCumulativeUI();
    }

    private void AddDefenseBonus()
    {
        if (!_isUpgradeMode) return;
        if (_currentDefense + _bonusDefense + 5 <= 100)
        {
            _bonusDefense += 5;
            _upgradeHistory.Push(StatType.Defense);
            UpdateCumulativeUI();
        }
    }

    /// <summary>
    /// Undoes only the most recently added stat increment (step-by-step undo)
    /// </summary>
    private void UndoLastUpgrade()
    {
        if (_upgradeHistory.Count == 0) return;

        var lastStat = _upgradeHistory.Pop();
        switch (lastStat)
        {
            case StatType.Damage:
                _bonusDamage = Mathf.Max(0, _bonusDamage - 5);
                break;
            case StatType.Health:
                _bonusHealth = Mathf.Max(0, _bonusHealth - 10);
                break;
            case StatType.Defense:
                _bonusDefense = Mathf.Max(0, _bonusDefense - 5);
                break;
        }

        UpdateCumulativeUI();
    }

    private bool HasAnyBonus() => _bonusDamage > 0 || _bonusHealth > 0 || _bonusDefense > 0;

    private int CalculateTotalCost()
    {
        int cost = 0;
        if (_bonusDamage > 0) cost += (_bonusDamage / 5) * CostPerDamage;
        if (_bonusHealth > 0) cost += (_bonusHealth / 10) * CostPerHealth;
        if (_bonusDefense > 0) cost += (_bonusDefense / 5) * CostPerDefense;
        return cost;
    }

    private void UpdateCumulativeUI()
    {
        RefreshLabels();

        // Highlight icons that have active bonuses
        if (_btnUpgradeDamage != null)
            _btnUpgradeDamage.Modulate = _bonusDamage > 0 ? new Color(1f, 0.9f, 0.2f, 1f) : new Color(1f, 1f, 1f, 1f);
        if (_btnUpgradeHealth != null)
            _btnUpgradeHealth.Modulate = _bonusHealth > 0 ? new Color(1f, 0.9f, 0.2f, 1f) : new Color(1f, 1f, 1f, 1f);
        if (_btnUpgradeDefense != null)
            _btnUpgradeDefense.Modulate = _bonusDefense > 0 ? new Color(1f, 0.9f, 0.2f, 1f) : new Color(1f, 1f, 1f, 1f);

        if (HasAnyBonus())
        {
            if (_upgradeDetailsPanel != null) _upgradeDetailsPanel.Visible = false;

            // Damage line
            if (_rowDetailDamage != null)
            {
                _rowDetailDamage.Visible = _bonusDamage > 0;
                if (_bonusDamage > 0)
                {
                    if (_labelBonusDamage != null) _labelBonusDamage.Text = $"+{_bonusDamage}";
                    if (_labelCostDamage != null) _labelCostDamage.Text = ((_bonusDamage / 5) * CostPerDamage).ToString("N0");
                }
            }

            // Health line
            if (_rowDetailHealth != null)
            {
                _rowDetailHealth.Visible = _bonusHealth > 0;
                if (_bonusHealth > 0)
                {
                    if (_labelBonusHealth != null) _labelBonusHealth.Text = $"+{_bonusHealth}";
                    if (_labelCostHealth != null) _labelCostHealth.Text = ((_bonusHealth / 10) * CostPerHealth).ToString("N0");
                }
            }

            // Defense line
            if (_rowDetailDefense != null)
            {
                _rowDetailDefense.Visible = _bonusDefense > 0;
                if (_bonusDefense > 0)
                {
                    if (_labelBonusDefense != null) _labelBonusDefense.Text = $"+{_bonusDefense}%";
                    if (_labelCostDefense != null) _labelCostDefense.Text = ((_bonusDefense / 5) * CostPerDefense).ToString("N0");
                }
            }

            // Total cost in summary row
            if (_totalCostLabel != null)
            {
                _totalCostLabel.Text = CalculateTotalCost().ToString("N0");
            }

            // Big button becomes "Xác nhận"
            if (_upgradeBtn != null && _characters != null && _selectedCharIndex >= 0 && _selectedCharIndex < _characters.Length)
            {
                RefreshUnifiedLevelRow(_characters[_selectedCharIndex]);
            }
        }
        else
        {
            if (_upgradeDetailsPanel != null) _upgradeDetailsPanel.Visible = false;
            if (_characters != null && _selectedCharIndex >= 0 && _selectedCharIndex < _characters.Length)
            {
                RefreshUnifiedLevelRow(_characters[_selectedCharIndex]);
            }
        }

        UpdateUpgradeBreadcrumbDot();
        UpdateSelectCharacterButtonState();
    }

    private void OnRedDotSettingChanged(bool enabled)
    {
        UpdateUpgradeBreadcrumbDot();
        UpdateSelectCharacterButtonState();
    }

    private void UpdateUpgradeBreadcrumbDot()
    {
        if (_upgradeBtn == null) return;
        bool showDot = false;
        if (_characters != null && _selectedCharIndex >= 0 && _selectedCharIndex < _characters.Length)
        {
            var ch = _characters[_selectedCharIndex];
            if (ch != null && ch.IsUnlocked)
            {
                ComputeNextLevelStep(ch, out int addDmgLv, out int addHpLv, out int addDefLv, out int totalCost);
                showDot = (addDmgLv + addHpLv + addDefLv > 0) && _playerCoins >= totalCost;
            }
        }
        MobileUiHelper.SetControlRedDot(_upgradeBtn, showDot, 0, null, new Vector2(6f, -6f));
    }

    private void RefreshLabels()
    {
        var ch = (_characters != null && _selectedCharIndex >= 0 && _selectedCharIndex < _characters.Length)
            ? _characters[_selectedCharIndex]
            : null;
        ComputeNextLevelStep(ch, out int addDmgLv, out int addHpLv, out int addDefLv, out _);
        int nextDmg = addDmgLv * PlayerDataManager.DamagePerUpgradeLevel;
        int nextHp = addHpLv * PlayerDataManager.HealthPerUpgradeLevel;
        int nextDef = addDefLv * PlayerDataManager.DefensePerUpgradeLevel;

        if (_dmgValOutLabel != null) _dmgValOutLabel.Text = $"{_currentDamage}";
        if (_dmgDeltaOutLabel != null)
        {
            _dmgDeltaOutLabel.Text = nextDmg > 0 ? $"+{nextDmg}" : "MAX";
            _dmgDeltaOutLabel.AddThemeColorOverride("font_color", nextDmg > 0 ? new Color(0.46f, 0.98f, 0.60f, 1f) : new Color(1f, 0.86f, 0.36f, 1f));
        }

        if (_hpValOutLabel != null) _hpValOutLabel.Text = $"{_currentHealth}";
        if (_hpDeltaOutLabel != null)
        {
            _hpDeltaOutLabel.Text = nextHp > 0 ? $"+{nextHp}" : "MAX";
            _hpDeltaOutLabel.AddThemeColorOverride("font_color", nextHp > 0 ? new Color(0.46f, 0.98f, 0.60f, 1f) : new Color(1f, 0.86f, 0.36f, 1f));
        }

        if (_defValOutLabel != null) _defValOutLabel.Text = $"{_currentDefense}%";
        if (_defDeltaOutLabel != null)
        {
            _defDeltaOutLabel.Text = nextDef > 0 ? $"+{nextDef}%" : "MAX";
            _defDeltaOutLabel.AddThemeColorOverride("font_color", nextDef > 0 ? new Color(0.46f, 0.98f, 0.60f, 1f) : new Color(1f, 0.86f, 0.36f, 1f));
        }

        if (_labelDamage != null) _labelDamage.Visible = false;
        if (_labelHealth != null) _labelHealth.Visible = false;
        if (_labelDefense != null) _labelDefense.Visible = false;
    }

    private void ResetAllCumulativeBonuses()
    {
        _upgradeHistory.Clear();
        _bonusDamage = 0;
        _bonusHealth = 0;
        _bonusDefense = 0;

        UpdateCumulativeUI();
    }

    private void ExecuteConfirmUpgrade()
    {
        if (_isApiBusy) return;
        int totalCost = CalculateTotalCost();
        if (totalCost <= 0) return;

        if (totalCost >= 1500 && _playerCoins >= totalCost)
        {
            var character = _characters[_selectedCharIndex];
            var parts = new List<string>();
            if (_bonusDamage > 0) parts.Add($"Sát thương +{_bonusDamage}");
            if (_bonusHealth > 0) parts.Add($"Máu +{_bonusHealth}");
            if (_bonusDefense > 0) parts.Add($"Chống chịu +{_bonusDefense}%");
            MobileUiHelper.ShowConfirmDialog(
                this,
                "Xác nhận nâng cấp",
                $"Nâng cấp {character.Name} ({string.Join(", ", parts)}) với tổng chi phí {totalCost:N0} Vàng?",
                "Nâng cấp",
                ExecuteConfirmUpgradeCommitted,
                cancelText: "Hủy",
                icon: _goldIconTexture);
            return;
        }

        ExecuteConfirmUpgradeCommitted();
    }

    private void ExecuteConfirmUpgradeCommitted()
    {
        if (_isApiBusy) return;
        int totalCost = CalculateTotalCost();

        if (_data != null && _data.IsOnlineSession && ApiClient.Instance != null)
        {
            var character = _characters[_selectedCharIndex];
            int addDmgLevels = _bonusDamage / PlayerDataManager.DamagePerUpgradeLevel;
            int addHpLevels = _bonusHealth / PlayerDataManager.HealthPerUpgradeLevel;
            int addDefLevels = _bonusDefense / PlayerDataManager.DefensePerUpgradeLevel;
            if (addDmgLevels + addHpLevels + addDefLevels <= 0) return;

            _ = ConfirmUpgradeOnlineAsync(_selectedCharIndex, character.Id, addDmgLevels, addHpLevels, addDefLevels, totalCost);
            return;
        }

        bool upgraded = _data != null
            ? _data.TryUpgradeStats(_selectedCharIndex, _bonusDamage, _bonusHealth, _bonusDefense, totalCost)
            : TrySpendCoinsLocal(totalCost);

        if (!upgraded)
        {
            OpenFailModal(
                totalCost,
                "Bạn không có đủ Vàng để thực hiện nâng cấp chỉ số!",
                CurrencyType.Gold,
                "Chi phí nâng cấp:"
            );
            return;
        }

        FinishUpgradeUiAfterSuccess();
    }

    private async Task ConfirmUpgradeOnlineAsync(
        int charIndex,
        int characterId,
        int addDamageLevels,
        int addHealthLevels,
        int addDefenseLevels,
        int totalCost)
    {
        var api = ApiClient.Instance;
        if (api == null || _data == null) return;

        _isApiBusy = true;
        if (_upgradeBtn != null)
        {
            _upgradeBtn.Disabled = true;
            _upgradeBtn.Text = "Đang nâng cấp...";
        }

        try
        {
            var res = await api.UpgradeCharacterStatsAsync(
                characterId,
                addDamageLevels,
                addHealthLevels,
                addDefenseLevels);
            if (!IsInstanceValid(this) || !IsInsideTree()) return;

            if (res.Success && res.Data != null)
            {
                _data.ApplyServerCharacterUpgrade(res.Data);
                _isApiBusy = false;
                if (charIndex == _selectedCharIndex)
                {
                    FinishUpgradeUiAfterSuccess();
                }
            }
            else
            {
                _isApiBusy = false;
                if (_upgradeBtn != null && _characters != null && _selectedCharIndex >= 0 && _selectedCharIndex < _characters.Length)
                {
                    RefreshUnifiedLevelRow(_characters[_selectedCharIndex]);
                }
                if (res.StatusCode == 400)
                {
                    await RefreshProfileFromServerAsync();
                    if (!IsInstanceValid(this) || !IsInsideTree()) return;
                }
                OpenFailModal(
                    totalCost,
                    string.IsNullOrWhiteSpace(res.Message)
                        ? "Không thể nâng cấp chỉ số lúc này!"
                        : res.Message,
                    CurrencyType.Gold,
                    "Chi phí nâng cấp:"
                );
            }
        }
        finally
        {
            _isApiBusy = false;
            if (IsInstanceValid(_upgradeBtn) && _characters != null && _selectedCharIndex >= 0 && _selectedCharIndex < _characters.Length)
            {
                RefreshUnifiedLevelRow(_characters[_selectedCharIndex]);
            }
        }
    }

    private async Task RefreshProfileFromServerAsync()
    {
        var api = ApiClient.Instance;
        if (api == null || _data == null) return;
        var profileRes = await api.GetFullProfileAsync();
        if (!IsInstanceValid(this) || !IsInsideTree()) return;
        if (profileRes.Success && profileRes.Data?.Profile != null)
        {
            _data.ApplyServerProfile(profileRes.Data);
            _playerCoins = _data.Coins;
            _playerRau = _data.Rau;
        }
    }

    private void FinishUpgradeUiAfterSuccess()
    {
        AudioManager.Instance?.PlaySfx("upgrade", -10f, 0f);
        MobileUiHelper.HapticMedium();
        if (_data != null)
        {
            _currentDamage = _characters[_selectedCharIndex].Damage;
            _currentHealth = _characters[_selectedCharIndex].Health;
            _currentDefense = _characters[_selectedCharIndex].Defense;
        }
        else
        {
            _currentDamage = Mathf.Min(100, _currentDamage + _bonusDamage);
            _currentHealth += _bonusHealth;
            _currentDefense = Mathf.Min(100, _currentDefense + _bonusDefense);
        }

        // Update progress bars to new base values
        if (_progressDamage != null) _progressDamage.Value = _currentDamage;
        if (_progressHealth != null) _progressHealth.Value = Mathf.Clamp((float)_currentHealth / 400f * 100f, 0, 100);
        if (_progressDefense != null) _progressDefense.Value = _currentDefense;

        // Reset bonuses and history
        _upgradeHistory.Clear();
        _bonusDamage = 0;
        _bonusHealth = 0;
        _bonusDefense = 0;

        RefreshLabels();

        if (_upgradeDetailsPanel != null) _upgradeDetailsPanel.Visible = false;

        // Finish upgrade mode
        _isUpgradeMode = false;
        SetUpgradeButtonsState(enabled: false);

        if (_upgradeBtn != null)
        {
            ApplyBtnStyle(_defaultBtnStyle);
        }
        if (_characters != null && _selectedCharIndex >= 0 && _selectedCharIndex < _characters.Length)
        {
            RefreshUnifiedLevelRow(_characters[_selectedCharIndex]);
        }
        MobileUiHelper.ShowCenterToast(this, $"Đã nâng {_characters[_selectedCharIndex].Name} lên Lv.{_characters[_selectedCharIndex].UpgradeLevel}!", 2.2f);
    }

    private void ApplyBtnStyle(StyleBox style)
    {
        if (_upgradeBtn == null || style == null) return;
        _upgradeBtn.AddThemeStyleboxOverride("normal", style);
        _upgradeBtn.AddThemeStyleboxOverride("hover", style);
        _upgradeBtn.AddThemeStyleboxOverride("pressed", style);
    }

    /// <summary>
    /// Tạo bộ hiệu ứng sân khấu sống động cho bục Trống Đồng:
    /// vầng sáng nền thở nhẹ + luồng hào quang vàng chiếu lên từ mặt trống + vòng năng lượng lan tỏa + hạt ánh sáng bay lên.
    /// </summary>
    private void SetupPedestalAmbientAnimation()
    {
        if (_pedestal == null || !IsInstanceValid(_pedestal)) return;
        var addMat = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };

        // 1. Vầng hào quang ấm lan dưới bục Trống Đồng
        var grad = new Gradient();
        grad.Offsets = new[] { 0.0f, 0.52f, 1.0f };
        grad.Colors = new[]
        {
            new Color(1.0f, 0.88f, 0.44f, 0.52f),
            new Color(0.28f, 0.92f, 0.78f, 0.24f),
            new Color(0.10f, 0.50f, 0.50f, 0.0f)
        };
        var radial = new GradientTexture2D
        {
            Gradient = grad,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0.0f),
            Width = 128,
            Height = 64
        };
        _pedestalAura = new TextureRect
        {
            Name = "PedestalAura",
            Texture = radial,
            Material = addMat,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_pedestalAura);
        MoveChild(_pedestalAura, _pedestal.GetIndex());

        // 2. Lớp hiệu ứng sân khấu đặt ngay trên mặt bục Trống Đồng, phía sau nhân vật
        _pedestalVfxLayer = new Control
        {
            Name = "PedestalVfxLayer",
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_pedestalVfxLayer);
        if (_characterDisplay != null && _characterDisplay.GetParent() == this)
        {
            MoveChild(_pedestalVfxLayer, _characterDisplay.GetIndex());
        }
        else
        {
            MoveChild(_pedestalVfxLayer, _pedestal.GetIndex() + 1);
        }

        // 2a. Luồng hào quang tròn mềm đồng tâm ngay chính giữa mặt Trống Đồng (bán kính 0.50 -> Alpha = 0 ở cả 4 cạnh, không bao giờ lộ viền hộp)
        var beamGrad = new Gradient();
        beamGrad.Offsets = new[] { 0.0f, 0.34f, 0.72f, 1.0f };
        beamGrad.Colors = new[]
        {
            new Color(1.0f, 0.94f, 0.68f, 0.42f),
            new Color(0.54f, 0.96f, 0.86f, 0.20f),
            new Color(0.32f, 0.86f, 0.78f, 0.05f),
            new Color(0.20f, 0.72f, 0.66f, 0.0f)
        };
        var beamTex = new GradientTexture2D
        {
            Gradient = beamGrad,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0.0f),
            Width = 256,
            Height = 256
        };
        _pedestalBeam = new TextureRect
        {
            Name = "PedestalLightBeam",
            Texture = beamTex,
            Material = addMat,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Position = new Vector2(20f, 92f),
            Size = new Vector2(460f, 460f),
            PivotOffset = new Vector2(230f, 230f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _pedestalVfxLayer.AddChild(_pedestalBeam);

        // 2b. Vòng ánh sáng năng lượng lan tỏa theo mặt tròn bục Trống Đồng (căn giữa tuyệt đối X = 250)
        var ringGrad = new Gradient();
        ringGrad.Offsets = new[] { 0.0f, 0.64f, 0.82f, 0.93f, 1.0f };
        ringGrad.Colors = new[]
        {
            new Color(1.0f, 0.96f, 0.84f, 0.0f),
            new Color(1.0f, 0.96f, 0.84f, 0.0f),
            new Color(1.0f, 0.98f, 0.92f, 0.72f),
            new Color(0.86f, 0.96f, 1.0f, 0.36f),
            new Color(0.80f, 0.95f, 1.0f, 0.0f)
        };
        var ringTex = new GradientTexture2D
        {
            Gradient = ringGrad,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0.0f),
            Width = 128,
            Height = 64
        };
        _pedestalPulseRing = new TextureRect
        {
            Name = "PedestalPulseRing",
            Texture = ringTex,
            Material = addMat,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Position = new Vector2(62f, 488f),
            Size = new Vector2(376f, 92f),
            PivotOffset = new Vector2(188f, 46f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        _pedestalVfxLayer.AddChild(_pedestalPulseRing);

        // 2c. 10 hạt ánh sáng/cánh hoa/tia tốc độ bay lơ lửng (tự đổi hình dáng & màu theo từng nhân vật)
        var moteGrad = new Gradient();
        moteGrad.Offsets = new[] { 0.0f, 0.45f, 1.0f };
        moteGrad.Colors = new[]
        {
            new Color(1.0f, 1.0f, 1.0f, 1.0f),
            new Color(1.0f, 0.98f, 0.94f, 0.72f),
            new Color(1.0f, 0.98f, 0.94f, 0.0f)
        };
        var moteTex = new GradientTexture2D
        {
            Gradient = moteGrad,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(0.5f, 0.0f),
            Width = 24,
            Height = 24
        };

        float[] moteXOffsets = { -152f, -114f, -72f, -34f, 6f, 42f, 80f, 118f, 152f, -12f };
        float[] moteSizes = { 12f, 16f, 11f, 14f, 15f, 12f, 16f, 11f, 13f, 10f };
        float[] moteHeights = { 290f, 360f, 250f, 410f, 330f, 270f, 380f, 240f, 320f, 350f };
        float[] moteDurs = { 2.8f, 3.4f, 2.5f, 3.8f, 3.1f, 2.7f, 3.6f, 2.4f, 3.0f, 3.2f };

        foreach (var pt in _pedestalParticleTweens) pt?.Kill();
        _pedestalParticleTweens.Clear();
        _pedestalMotes.Clear();

        for (int i = 0; i < moteXOffsets.Length; i++)
        {
            float sz = moteSizes[i];
            float startX = 250f + moteXOffsets[i] - sz * 0.5f;
            float startY = 534f + (i % 3) * 14f;
            float endY = startY - moteHeights[i];
            float sway = (i % 2 == 0 ? 22f : -22f);
            float dur = moteDurs[i];
            float delay = i * 0.34f;

            var mote = new TextureRect
            {
                Texture = moteTex,
                Material = addMat,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = MouseFilterEnum.Ignore,
                Position = new Vector2(startX, startY),
                Size = new Vector2(sz, sz),
                PivotOffset = new Vector2(sz * 0.5f, sz * 0.5f),
                Modulate = new Color(1f, 1f, 1f, 0f)
            };
            _pedestalVfxLayer.AddChild(mote);
            _pedestalMotes.Add(mote);

            var mtw = CreateTween().SetLoops();
            mtw.TweenInterval(delay);
            mtw.TweenCallback(Callable.From(() =>
            {
                if (!IsInstanceValid(mote)) return;
                mote.Position = new Vector2(startX, startY);
                mote.Modulate = new Color(1f, 1f, 1f, 0f);
            }));
            mtw.TweenProperty(mote, "position:y", endY, dur)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
            mtw.Parallel().TweenProperty(mote, "position:x", startX + sway, dur * 0.5f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            mtw.Parallel().TweenProperty(mote, "modulate:a", 0.85f, dur * 0.28f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            mtw.TweenProperty(mote, "modulate:a", 0.0f, dur * 0.35f)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            _pedestalParticleTweens.Add(mtw);
        }

        // Nhịp thở ánh sáng hào quang bệ & luồng chiếu
        _pedestalGlowTween?.Kill();
        _pedestalGlowTween = CreateTween().SetLoops();
        _pedestalGlowTween.TweenProperty(_pedestalAura, "modulate:a", 0.56f, 1.8f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _pedestalGlowTween.Parallel().TweenProperty(_pedestalAura, "scale", new Vector2(1.07f, 1.06f), 1.8f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _pedestalGlowTween.Parallel().TweenProperty(_pedestalBeam, "modulate:a", 0.62f, 1.8f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _pedestalGlowTween.Parallel().TweenProperty(_pedestal, "modulate", new Color(1.06f, 1.05f, 0.99f, 1f), 1.8f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _pedestalGlowTween.TweenProperty(_pedestalAura, "modulate:a", 1.0f, 1.8f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _pedestalGlowTween.Parallel().TweenProperty(_pedestalAura, "scale", Vector2.One, 1.8f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _pedestalGlowTween.Parallel().TweenProperty(_pedestalBeam, "modulate:a", 1.0f, 1.8f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _pedestalGlowTween.Parallel().TweenProperty(_pedestal, "modulate", Colors.White, 1.8f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);

        // Nhịp lan tỏa vòng sáng mặt trống
        _pedestalRingTween?.Kill();
        _pedestalRingTween = CreateTween().SetLoops();
        _pedestalRingTween.TweenCallback(Callable.From(() =>
        {
            if (!IsInstanceValid(_pedestalPulseRing)) return;
            _pedestalPulseRing.Scale = new Vector2(0.72f, 0.72f);
            _pedestalPulseRing.Modulate = new Color(1f, 1f, 1f, 0.85f);
        }));
        _pedestalRingTween.TweenProperty(_pedestalPulseRing, "scale", new Vector2(1.24f, 1.24f), 2.2f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _pedestalRingTween.Parallel().TweenProperty(_pedestalPulseRing, "modulate:a", 0.0f, 2.2f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        _pedestalRingTween.TweenInterval(0.35f);

        int initCharId = _characters != null && _selectedCharIndex >= 0 && _selectedCharIndex < _characters.Length
            ? _characters[_selectedCharIndex].Id
            : 0;
        bool initUnlocked = _characters != null && _selectedCharIndex >= 0 && _selectedCharIndex < _characters.Length
            ? _characters[_selectedCharIndex].IsUnlocked
            : true;
        ApplyPedestalTheme(initCharId, initUnlocked);
    }

    /// <summary>
    /// Đổi phong cách hiệu ứng bệ theo bản sắc riêng của từng nhân vật (6 chủ đề) hoặc tông trầm lạnh khi chưa mở khóa.
    /// </summary>
    private void ApplyPedestalTheme(int charId, bool isUnlocked)
    {
        if (!isUnlocked)
        {
            if (IsInstanceValid(_pedestal)) _pedestal.SelfModulate = new Color(0.62f, 0.68f, 0.78f, 1f);
            if (IsInstanceValid(_pedestalAura))
            {
                _pedestalAura.Visible = true;
                _pedestalAura.SelfModulate = new Color(0.36f, 0.52f, 0.70f, 0.42f);
            }
            if (IsInstanceValid(_pedestalBeam))
            {
                _pedestalBeam.Visible = true;
                _pedestalBeam.SelfModulate = new Color(0.40f, 0.56f, 0.74f, 0.24f);
            }
            if (IsInstanceValid(_pedestalPulseRing)) _pedestalPulseRing.Visible = false;
            foreach (var mote in _pedestalMotes)
            {
                if (IsInstanceValid(mote)) mote.Visible = false;
            }
            return;
        }

        var (coreCol, outerCol, particleCol) = CharacterUnlockShowcase.GetThemePalette(charId);

        if (IsInstanceValid(_pedestal)) _pedestal.SelfModulate = Colors.White;
        if (IsInstanceValid(_pedestalAura))
        {
            _pedestalAura.Visible = true;
            _pedestalAura.SelfModulate = coreCol;
        }
        if (IsInstanceValid(_pedestalBeam))
        {
            _pedestalBeam.Visible = true;
            _pedestalBeam.SelfModulate = outerCol;
        }
        if (IsInstanceValid(_pedestalPulseRing))
        {
            _pedestalPulseRing.Visible = true;
            _pedestalPulseRing.SelfModulate = coreCol;
        }

        // Hình dáng hạt đặc trưng từng nhân vật:
        // Bé Ba (2): cánh hoa xoay nhẹ; Cậu Năm (3): tia chớp dọc; Ông Chín (5): tinh thể băng xoay 45°; còn lại: hạt tròn sáng
        for (int i = 0; i < _pedestalMotes.Count; i++)
        {
            var mote = _pedestalMotes[i];
            if (!IsInstanceValid(mote)) continue;
            mote.Visible = true;
            mote.SelfModulate = (i % 2 == 0) ? particleCol : coreCol;
            if (charId == 2)
            {
                mote.Scale = new Vector2(1.45f, 0.78f);
                mote.Rotation = (i % 2 == 0) ? 0.45f : -0.45f;
            }
            else if (charId == 3)
            {
                mote.Scale = new Vector2(0.55f, 2.2f);
                mote.Rotation = 0f;
            }
            else if (charId == 5)
            {
                mote.Scale = new Vector2(1.1f, 1.1f);
                mote.Rotation = Mathf.Pi * 0.25f;
            }
            else
            {
                mote.Scale = Vector2.One;
                mote.Rotation = 0f;
            }
        }
    }

    /// <summary>
    /// Thêm dải nền mờ + tên trang phục rõ nét nằm gọn bên trong khung (không bị đè lên cạnh đáy khung vàng).
    /// </summary>
    private void AddSkinCardNameOverlay(PanelContainer card, string skinName)
    {
        if (card == null) return;
        var existing = card.GetNodeOrNull<Control>("SkinNameOverlay");
        if (existing != null) existing.QueueFree();

        var host = new Control
        {
            Name = "SkinNameOverlay",
            MouseFilter = MouseFilterEnum.Ignore
        };
        card.AddChild(host);

        var scrim = new Panel
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        scrim.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.02f, 0.08f, 0.11f, 0.80f),
            CornerRadiusBottomLeft = 9,
            CornerRadiusBottomRight = 9,
            CornerRadiusTopLeft = 7,
            CornerRadiusTopRight = 7
        });
        scrim.SetAnchorsPreset(LayoutPreset.BottomWide);
        scrim.OffsetLeft = 8f;
        scrim.OffsetRight = -8f;
        scrim.OffsetTop = -44f;
        scrim.OffsetBottom = -8f;
        host.AddChild(scrim);

        var lbl = new Label
        {
            Text = skinName,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            MouseFilter = MouseFilterEnum.Ignore
        };
        lbl.SetAnchorsPreset(LayoutPreset.FullRect);
        lbl.OffsetLeft = 8f;
        lbl.OffsetRight = -8f;
        lbl.OffsetTop = 2f;
        if (_orcishFont != null) lbl.AddThemeFontOverride("font", _orcishFont);
        lbl.AddThemeFontSizeOverride("font_size", skinName.Length >= 16 ? 18 : 21);
        lbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
        lbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.06f, 0.08f, 0.96f));
        lbl.AddThemeConstantOverride("outline_size", 3);
        scrim.AddChild(lbl);

        // Đảm bảo nút bấm phủ trên cùng vẫn nhận click toàn thẻ
        var btn = card.GetNodeOrNull<Button>("HatBtn") ?? card.GetNodeOrNull<Button>("OutfitBtn");
        if (btn != null) btn.MoveToFront();
    }
}
