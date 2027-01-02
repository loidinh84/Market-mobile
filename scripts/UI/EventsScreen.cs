using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

public partial class EventsScreen : Control
{
	public event Action GachaRollStarted;
	public event Action GachaRewardFlowClosed;

	public bool IsGachaDetailOpen => _gachaDetailView != null && _gachaDetailView.Visible;
	public bool IsBuyTicketModalOpen => _buyTicketModal != null && _buyTicketModal.Visible;
	public bool IsRollingOrViewingRewards => _isRolling
		|| _isInHallRewardMode
		|| _isClosingHallReward
		|| (_rewardModal != null && _rewardModal.Visible)
		|| (_hallRewardLayer != null && _hallRewardLayer.Visible);

	public Button GetTutorialPosterJoinButton() => _posterJoinBtn ?? _posterHitBtn;
	public Button GetTutorialRoll1Button() => _roll1Btn;
	public Button GetTutorialBuyGoldButton() => _buyWithGoldBtn;
	public Button GetTutorialBuyRauButton() => _buyWithRauBtn;

	private bool _hasRolledInCurrentView = false;
	private bool _isClosingHallReward = false;

	[Export] private PackedScene _posterCardScene;
	[Export] private PackedScene _rewardItemScene;

	private PlayerDataManager _data;
	private LeftSidebar _shellSidebar;

	private Control _currenciesHBox;
	private CoinBar _ticketBar;
	private CoinBar _coinBar;
	private CoinBar _rauBar;

	private Control _posterListView;
	private Control _gachaDetailView;
	private Button _posterHitBtn;
	private Button _posterJoinBtn;
	private LineEdit _giftcodeInput;
	private Button _giftcodePasteBtn;
	private Button _giftcodeRedeemBtn;
	private readonly HashSet<string> _redeemedGiftcodes = new(StringComparer.OrdinalIgnoreCase);
	private bool _isRedeemingGiftcode = false;
	private BaseButton _backBtn;
	private Button _ratesBtn;
	private Button _rulesBtn;

	private const float StageIdleShiftX = 168f;
	private const float ChestRigIdleOffsetY = 198f;
	private const float ChestRigPullbackEndOffsetY = 54f;
	private const float ChestRigPullbackEndScale = 0.31f;
	private const float CameraFocusZoom = 1.26f;
	private const int ChestFrameCount = 16;
	private const int ChestCols = 4;
	private const int ChestCellSize = 320;
	private const int BgTransFrameCount = 24;
	private const int BgTransCols = 4;
	private const int BgTransCellW = 640;
	private const int BgTransCellH = 360;
	private const int BeamFrameCount = 8;
	private const int BeamCols = 4;
	private const int BeamCellW = 256;
	private const int BeamCellH = 512;

	private Control _courtyardStage;
	private Control _stageCamera;
	private TextureRect _courtyardBg;
	private Control _chestRig;
	private Control _glowRing;
	private TextureRect _chestImage;
	private TextureRect _beamWhiteRect;
	private TextureRect _beamRarityRect;
	private Control _topScrim;
	private Control _bottomScrim;
	private ColorRect _screenFlash;

	private Texture2D _bgCourtyard01;
	private Texture2D _bgCourtyard02;
	private Texture2D _beamWhiteSheet;
	private readonly Dictionary<GachaRarity, Texture2D> _rarityBeamSheets = new();
	private AtlasTexture _chestAtlas;
	private AtlasTexture _bgTransitionAtlas;
	private AtlasTexture _beamWhiteAtlas;
	private AtlasTexture _beamRarityAtlas;

	// Hall Reward Overlay (bày trực tiếp thẻ quà trên nền sảnh thưởng bg_vn_02)
	private Control _hallRewardLayer;
	private Control _hallVignette;
	private Button _skipBtn;
	private Control _hallContentVBox;
	private Label _hallTitleLabel;
	private Label _hallHintLabel;
	private GridContainer _hallRewardsGrid;
	private Button _hallOkBtn;
	private Button _hallRoll1Btn;
	private Button _hallRoll10Btn;

	private Texture2D _greenCardTex;
	private Texture2D _blueCardTex;
	private readonly Texture2D[] _purpleCardFrames = new Texture2D[12];
	private readonly Texture2D[] _goldCardFrames = new Texture2D[12];
	private readonly Texture2D[] _redCardFrames = new Texture2D[12];
	private StyleBoxEmpty _emptyCardStyle;
	private Label _milestoneLabel;
	private ProgressBar _milestoneBar;
	private Button _resetMilestonesBtn;
	private readonly Dictionary<int, Button> _milestoneButtons = new();
	private StyleBoxFlat _milestoneLockedStyle;
	private StyleBoxFlat _milestoneReadyStyle;
	private StyleBoxFlat _milestoneClaimedStyle;
	private Button _roll1Btn;
	private Button _roll10Btn;

	// Drop Rate Modal
	private Control _dropRateModal;
	private Control _dropRateBackdrop;
	private Control _dropRateDialog;
	private Button _dropRateCloseBtn;
	private Button _dropRateOkBtn;
	private Tween _dropRateTween;

	private Control _toastBanner;
	private Label _toastLabel;
	private Tween _toastTween;

	// Buy Ticket Modal
	private Control _buyTicketModal;
	private Control _buyTicketBackdrop;
	private Control _buyTicketDialog;
	private Button _buyTicketCloseBtn;
	private Button _buyTicketMinusBtn;
	private Button _buyTicketPlusBtn;
	private Button _buyTicketPreset10Btn;
	private Button _buyTicketPreset50Btn;
	private Button _maxByGoldBtn;
	private Button _maxByRauBtn;
	private LineEdit _buyTicketQtyInput;
	private Label _buyTicketBalanceLabel;
	private Button _buyWithGoldBtn;
	private Button _buyWithRauBtn;
	private Tween _buyTicketTween;
	private LeftSidebar _localSidebar;
	private int _buyTicketQty = 1;

	// Rules Modal
	private Control _rulesModal;
	private Control _rulesBackdrop;
	private Control _rulesDialog;
	private Button _rulesCloseBtn;
	private Button _rulesOkBtn;
	private Tween _rulesTween;

	// Reward Result Modal
	private Control _rewardModal;
	private Control _rewardBackdrop;
	private Control _rewardDialog;
	private Button _rewardCloseBtn;
	private Button _rewardOkBtn;
	private Button _modalRoll1Btn;
	private Button _modalRoll10Btn;
	private GridContainer _rewardsGrid;
	private Label _rewardTitleLabel;
	private Tween _rewardTween;
	private readonly List<Action> _pendingRevealActions = new();
	private readonly List<GachaRewardResult> _queuedMilestoneRewards = new();

	private Tween _viewSwitchTween;
	private Tween _chestIdleTween;
	private Tween _chestRollTween;
	private Tween _beamWhiteTween;
	private Tween _beamRarityTween;
	private Tween _hallFadeTween;
	private Tween _openChestLingerTween;
	private bool _isRolling = false;
	private bool _isGachaApiBusy = false;
	private bool _isInHallRewardMode = false;
	private bool _cutsceneFinalized = true;
	private bool _gachaAssetsLoaded = false;
	private int _lastTransitionFrame = -1;
	private int _lastChestFrame = -1;
	private int _lastBeamWhiteFrame = -1;
	private int _lastBeamRarityFrame = -1;
	private float _pullbackStartCamScale = CameraFocusZoom;
	private float _pullbackRigCenterX = 960f;
	private float _pullbackRigCenterY = 540f;
	private bool _beamWhiteTriggered = false;
	private bool _beamRarityTriggered = false;
	private List<GachaRewardResult> _activeCutsceneRewards;
	private GachaRarity _activeCutsceneHighestRarity = GachaRarity.Common;
	private readonly Dictionary<string, Texture2D> _iconCache = new();
	private readonly Dictionary<Control, Vector2> _modalBaseScales = new();

	public override void _Ready()
	{
		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		_posterCardScene ??= GD.Load<PackedScene>("res://prefabs/ui/event_poster_card.tscn");
		_rewardItemScene ??= GD.Load<PackedScene>("res://prefabs/ui/gacha_reward_item.tscn");

		InitializeMilestoneStyles();
		BindNodes();
		BindSignals();
		MobileUiHelper.AttachKeyboardAvoidance(_posterListView, _giftcodeInput);
		MobileUiHelper.AttachKeyboardAvoidance(_buyTicketDialog, _buyTicketQtyInput);

		if (_data != null)
		{
			_data.CurrenciesChanged += OnSharedCurrenciesChanged;
			_data.GachaStateChanged += OnGachaStateChanged;
			_data.RedDotSettingChanged += OnRedDotSettingChanged;
			SyncAllBalancesAndPity(animate: false);

			if (_data.IsOnlineSession)
			{
				if (_resetMilestonesBtn != null) _resetMilestonesBtn.Visible = false;
				_ = SyncGachaStatusFromServerAsync();
			}
		}

		_localSidebar = GetNodeOrNull<LeftSidebar>("LeftSidebar");
		if (_localSidebar != null)
		{
			_localSidebar.TabReselected += OnLocalSidebarTabReselected;
		}

		UIButtonHelper.AttachToAllButtons(this);
		ShowPosterList(animate: false);
	}

	public override void _ExitTree()
	{
		KillAllCutsceneTweens();
		_chestIdleTween?.Kill();
		_viewSwitchTween?.Kill();
		_toastTween?.Kill();
		RestoreActiveSidebarImmediate();

		if (_localSidebar != null)
		{
			_localSidebar.TabReselected -= OnLocalSidebarTabReselected;
		}

		if (_data != null)
		{
			_data.CurrenciesChanged -= OnSharedCurrenciesChanged;
			_data.GachaStateChanged -= OnGachaStateChanged;
			_data.RedDotSettingChanged -= OnRedDotSettingChanged;
		}
	}

	/// <summary>
	/// Cấu hình EventsScreen khi được nhúng trong Persistent Shell (lobby_screen):
	/// ẩn sidebar cục bộ, ẩn background trùng và đưa modal lên overlay host dùng chung.
	/// </summary>
	public void ConfigureEmbeddedInShell(LeftSidebar shellSidebar, Control modalHost)
	{
		_shellSidebar = shellSidebar;
		MouseFilter = MouseFilterEnum.Ignore;

		var embeddedSidebar = GetNodeOrNull<LeftSidebar>("LeftSidebar");
		embeddedSidebar?.DisableAsEmbedded();

		var dupBg = GetNodeOrNull<Control>("Background");
		if (dupBg != null) dupBg.Visible = false;

		if (modalHost != null)
		{
			ReparentOverlay(_hallRewardLayer, modalHost);
			ReparentOverlay(_toastBanner, modalHost);
			ReparentOverlay(_buyTicketModal, modalHost);
			ReparentOverlay(_dropRateModal, modalHost);
			ReparentOverlay(_rulesModal, modalHost);
			ReparentOverlay(_rewardModal, modalHost);
		}
		if (_courtyardStage != null)
		{
			_courtyardStage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		}
		if (_courtyardBg != null)
		{
			// Mở rộng ảnh nền sân khấu vượt quá biên khi _stageCamera dịch sang phải (+168px) để tuyệt đối không hở nền chạy phía sau
			_courtyardBg.StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
			_courtyardBg.OffsetLeft = -260f;
			_courtyardBg.OffsetRight = 260f;
			_courtyardBg.OffsetTop = -40f;
			_courtyardBg.OffsetBottom = 40f;
		}
	}

	/// <summary>
	/// Áp dụng lề vùng an toàn (camera đục lỗ / tai thỏ) riêng cho khối nội dung tương tác
	/// mà KHÔNG thu hẹp gốc EventsScreen, tránh lòi nền cuộn của Lobby phía sau sân khấu Gacha.
	/// </summary>
	public void ApplyShellSafeArea(float leftInset, float rightInset)
	{
		var contentArea = GetNodeOrNull<Control>("ContentArea");
		if (contentArea != null)
		{
			contentArea.OffsetLeft = 376f + leftInset;
			contentArea.OffsetRight = -40f - rightInset;
		}
		if (_currenciesHBox != null)
		{
			_currenciesHBox.OffsetLeft = -1240f - rightInset;
			_currenciesHBox.OffsetRight = -44f - rightInset;
		}
		if (_toastBanner != null)
		{
			_toastBanner.OffsetLeft = -760f - rightInset;
			_toastBanner.OffsetRight = -44f - rightInset;
		}
	}

	private static void ReparentOverlay(Control node, Control modalHost)
	{
		if (node != null && node.GetParent() != modalHost)
		{
			node.Reparent(modalHost, keepGlobalTransform: false);
		}
	}

	/// <summary>
	/// Xử lý nút Back trên Android khi đang ở tab Sự kiện (đóng modal con hoặc quay lại danh sách poster).
	/// </summary>
	public bool HandleBackRequest()
	{
		if (!Visible) return false;
		if (_rulesModal != null && _rulesModal.Visible)
		{
			CloseRulesModal();
			return true;
		}
		if (_dropRateModal != null && _dropRateModal.Visible)
		{
			CloseDropRateModal();
			return true;
		}
		if (_buyTicketModal != null && _buyTicketModal.Visible)
		{
			CloseBuyTicketModal();
			return true;
		}
		if (_rewardModal != null && _rewardModal.Visible)
		{
			CloseRewardModal();
			return true;
		}
		if (_isRolling) return true;
		if (_isInHallRewardMode)
		{
			CloseHallRewardView();
			return true;
		}
		if (_gachaDetailView != null && _gachaDetailView.Visible)
		{
			ShowPosterList(animate: true);
			return true;
		}
		return false;
	}

	/// <summary>
	/// Quay về danh sách poster sự kiện khi đang ở chi tiết Rương May Mắn.
	/// </summary>
	public void ReturnToPosterList(bool animate = true)
	{
		if (_isRolling || _isInHallRewardMode) return;
		if (_gachaDetailView != null && _gachaDetailView.Visible)
		{
			ShowPosterList(animate);
		}
	}

	private void OnLocalSidebarTabReselected(int tabIndex)
	{
		if (tabIndex == 2)
		{
			ReturnToPosterList(animate: true);
		}
	}

	/// <summary>
	/// Đồng bộ dữ liệu mới nhất mỗi khi chuyển sang tab Sự kiện và luôn bắt đầu ở màn hình poster.
	/// </summary>
	public void OnActivatedInShell()
	{
		_cutsceneFinalized = true;
		_isRolling = false;
		_isInHallRewardMode = false;
		KillAllCutsceneTweens();
		RestoreActiveSidebarImmediate();
		SetRollButtonsDisabled(false);
		ShowPosterList(animate: false);
		SyncAllBalancesAndPity(animate: false);
	}

	/// <summary>
	/// Nhảy thẳng vào màn chi tiết sự kiện Chợ Xuân 2026 (Rương May Mắn) khi người chơi bấm trực tiếp từ ảnh sự kiện ngoài Sảnh.
	/// </summary>
	public void OpenSpringGachaEventDirect()
	{
		ShowGachaDetail(animate: true);
	}

	/// <summary>
	/// Tạm dừng animation rương, ẩn các modal đang mở và đặt lại về danh sách poster khi rời tab Sự kiện.
	/// </summary>
	public void OnDeactivatedInShell()
	{
		_cutsceneFinalized = true;
		_isRolling = false;
		_isInHallRewardMode = false;
		SetRollButtonsDisabled(false);
		KillAllCutsceneTweens();
		StopChestIdleAnimation();
		ResetChestToClosed();
		RestoreActiveSidebarImmediate();
		_toastTween?.Kill();
		_buyTicketTween?.Kill();
		_dropRateTween?.Kill();
		_rulesTween?.Kill();
		_rewardTween?.Kill();

		if (_courtyardStage != null) _courtyardStage.Visible = false;
		if (_hallRewardLayer != null) _hallRewardLayer.Visible = false;
		if (_toastBanner != null) _toastBanner.Visible = false;
		if (_buyTicketModal != null) _buyTicketModal.Visible = false;
		if (_dropRateModal != null) _dropRateModal.Visible = false;
		if (_rulesModal != null) _rulesModal.Visible = false;
		if (_rewardModal != null) _rewardModal.Visible = false;
		_pendingRevealActions.Clear();
		_queuedMilestoneRewards.Clear();
		_activeCutsceneRewards = null;
		ShowPosterList(animate: false);
	}

	private void InitializeMilestoneStyles()
	{
		_emptyCardStyle = new StyleBoxEmpty();
		_milestoneLockedStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.24f, 0.16f, 0.44f, 1f),
			BorderColor = new Color(0.62f, 0.52f, 0.86f, 0.85f),
			BorderWidthLeft = 3, BorderWidthTop = 3, BorderWidthRight = 3, BorderWidthBottom = 3,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomRight = 10, CornerRadiusBottomLeft = 10
		};
		_milestoneReadyStyle = new StyleBoxFlat
		{
			BgColor = new Color(1f, 0.86f, 0.25f, 1f),
			BorderColor = new Color(1f, 0.98f, 0.75f, 1f),
			BorderWidthLeft = 3, BorderWidthTop = 3, BorderWidthRight = 3, BorderWidthBottom = 3,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomRight = 10, CornerRadiusBottomLeft = 10
		};
		_milestoneClaimedStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.22f, 0.82f, 0.46f, 1f),
			BorderColor = new Color(0.78f, 1f, 0.86f, 1f),
			BorderWidthLeft = 3, BorderWidthTop = 3, BorderWidthRight = 3, BorderWidthBottom = 3,
			CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomRight = 10, CornerRadiusBottomLeft = 10
		};
	}

	private void BindNodes()
	{
		_currenciesHBox = GetNodeOrNull<Control>("CurrenciesHBox");
		_ticketBar = GetNodeOrNull<CoinBar>("CurrenciesHBox/TicketBar");
		_coinBar = GetNodeOrNull<CoinBar>("CurrenciesHBox/CoinBar");
		_rauBar = GetNodeOrNull<CoinBar>("CurrenciesHBox/RauBar");

		_posterListView = GetNodeOrNull<Control>("ContentArea/PosterListView");
		var postersScroll = GetNodeOrNull<ScrollContainer>("ContentArea/PosterListView/PostersScroll");
		MobileUiHelper.AttachElasticOverscroll(postersScroll);
		_gachaDetailView = GetNodeOrNull<Control>("ContentArea/GachaDetailView");
		_posterHitBtn = GetNodeOrNull<Button>("ContentArea/PosterListView/PostersScroll/PostersMargin/PostersVBox/DefaultPosterCard/Body/HitBtn")
			?? GetNodeOrNull<Button>("ContentArea/PosterListView/PostersScroll/PostersVBox/DefaultPosterCard/HitBtn");
		_posterJoinBtn = GetNodeOrNull<Button>("ContentArea/PosterListView/PostersScroll/PostersMargin/PostersVBox/DefaultPosterCard/Body/RightContent/ContentVBox/JoinBtn");
		_giftcodeInput = GetNodeOrNull<LineEdit>("ContentArea/PosterListView/PostersScroll/PostersMargin/PostersVBox/GiftcodeBar/RightTealZone/GiftcodeInput");
		_giftcodeRedeemBtn = GetNodeOrNull<Button>("ContentArea/PosterListView/PostersScroll/PostersMargin/PostersVBox/GiftcodeBar/RightTealZone/RedeemBtn");
		SetupSmartGiftcodeBar();

		_backBtn = GetNodeOrNull<BaseButton>("ContentArea/GachaDetailView/TopBar/BackBtn");
		_ratesBtn = GetNodeOrNull<Button>("ContentArea/GachaDetailView/TopBar/TitleBlock/TitleHBox/RatesBtn");
		_rulesBtn = GetNodeOrNull<Button>("ContentArea/GachaDetailView/TopBar/TitleBlock/TitleHBox/RulesBtn");

		_courtyardStage = GetNodeOrNull<Control>("GachaCourtyardStage");
		_stageCamera = GetNodeOrNull<Control>("GachaCourtyardStage/StageCamera");
		_courtyardBg = GetNodeOrNull<TextureRect>("GachaCourtyardStage/StageCamera/CourtyardBg");
		_chestRig = GetNodeOrNull<Control>("GachaCourtyardStage/StageCamera/ChestRig");
		_glowRing = GetNodeOrNull<Control>("GachaCourtyardStage/StageCamera/ChestRig/GlowRing");
		_chestImage = GetNodeOrNull<TextureRect>("GachaCourtyardStage/StageCamera/ChestRig/ChestRect");
		_beamWhiteRect = GetNodeOrNull<TextureRect>("GachaCourtyardStage/StageCamera/ChestRig/BeamWhiteRect");
		_beamRarityRect = GetNodeOrNull<TextureRect>("GachaCourtyardStage/StageCamera/ChestRig/BeamRarityRect");
		_topScrim = GetNodeOrNull<Control>("GachaCourtyardStage/TopScrim");
		_bottomScrim = GetNodeOrNull<Control>("GachaCourtyardStage/BottomScrim");
		_screenFlash = GetNodeOrNull<ColorRect>("GachaCourtyardStage/ScreenFlash");

		if (_chestImage?.Texture is AtlasTexture origChestAtlas)
		{
			_chestAtlas = (AtlasTexture)origChestAtlas.Duplicate();
			_chestImage.Texture = _chestAtlas;
		}
		if (_beamWhiteRect?.Texture is AtlasTexture origWhiteAtlas)
		{
			_beamWhiteAtlas = (AtlasTexture)origWhiteAtlas.Duplicate();
			_beamWhiteRect.Texture = _beamWhiteAtlas;
		}
		if (_beamRarityRect?.Texture is AtlasTexture origRarityAtlas)
		{
			_beamRarityAtlas = (AtlasTexture)origRarityAtlas.Duplicate();
			_beamRarityRect.Texture = _beamRarityAtlas;
		}

		_hallRewardLayer = GetNodeOrNull<Control>("GachaHallRewardLayer");
		_hallVignette = GetNodeOrNull<Control>("GachaHallRewardLayer/HallVignette");
		_skipBtn = GetNodeOrNull<Button>("GachaHallRewardLayer/SkipBtn");
		_hallContentVBox = GetNodeOrNull<Control>("GachaHallRewardLayer/HallContentVBox");
		_hallTitleLabel = GetNodeOrNull<Label>("GachaHallRewardLayer/HallContentVBox/HallHeader/HallTitleLabel");
		_hallHintLabel = GetNodeOrNull<Label>("GachaHallRewardLayer/HallContentVBox/HallHeader/HallHintLabel");
		_hallRewardsGrid = GetNodeOrNull<GridContainer>("GachaHallRewardLayer/HallContentVBox/CardsCenter/HallRewardsGrid");
		_hallOkBtn = GetNodeOrNull<Button>("GachaHallRewardLayer/HallContentVBox/HallActionsRow/HallOkBtn");
		_hallRoll1Btn = GetNodeOrNull<Button>("GachaHallRewardLayer/HallContentVBox/HallActionsRow/HallRoll1Btn");
		_hallRoll10Btn = GetNodeOrNull<Button>("GachaHallRewardLayer/HallContentVBox/HallActionsRow/HallRoll10Btn");
		if (_hallRewardLayer != null) _hallRewardLayer.Visible = false;

		_milestoneLabel = GetNodeOrNull<Label>("ContentArea/GachaDetailView/BodySplit/StageCol/MilestoneArea/MilestoneHeaderHBox/MilestoneLabel");
		_milestoneBar = GetNodeOrNull<ProgressBar>("ContentArea/GachaDetailView/BodySplit/StageCol/MilestoneArea/MilestoneTrack/MilestoneBar");
		_resetMilestonesBtn = GetNodeOrNull<Button>("ContentArea/GachaDetailView/BodySplit/StageCol/MilestoneArea/MilestoneHeaderHBox/ResetMilestonesBtn");
		_milestoneButtons.Clear();
		foreach (int m in PlayerDataManager.GachaMilestoneTargets)
		{
			var btn = GetNodeOrNull<Button>($"ContentArea/GachaDetailView/BodySplit/StageCol/MilestoneArea/MilestoneTrack/MilestonesHBox/Milestone{m}Btn");
			if (btn != null)
			{
				_milestoneButtons[m] = btn;
				if (btn.FindChild("StepLabel", true, false) is Label stepLbl)
				{
					stepLbl.AddThemeColorOverride("font_outline_color", new Color(0.14f, 0.05f, 0.02f, 0.94f));
					stepLbl.AddThemeConstantOverride("outline_size", 4);
				}
			}
		}

		_roll1Btn = GetNodeOrNull<Button>("ContentArea/GachaDetailView/BodySplit/StageCol/RollButtonsRow/Roll1Btn");
		_roll10Btn = GetNodeOrNull<Button>("ContentArea/GachaDetailView/BodySplit/StageCol/RollButtonsRow/Roll10Btn");

		_dropRateModal = GetNodeOrNull<Control>("DropRateModal");
		_dropRateBackdrop = GetNodeOrNull<Control>("DropRateModal/Backdrop");
		_dropRateDialog = GetNodeOrNull<Control>("DropRateModal/Center/DialogBox");
		_dropRateCloseBtn = GetNodeOrNull<Button>("DropRateModal/Center/DialogBox/DialogVBox/HeaderHBox/CloseBtn");
		_dropRateOkBtn = GetNodeOrNull<Button>("DropRateModal/Center/DialogBox/DialogVBox/OkBtn");
		if (_dropRateModal != null) _dropRateModal.Visible = false;

		_toastBanner = GetNodeOrNull<Control>("ToastBanner");
		_toastLabel = GetNodeOrNull<Label>("ToastBanner/ToastLabel");
		if (_toastBanner != null) _toastBanner.Visible = false;

		_buyTicketModal = GetNodeOrNull<Control>("BuyTicketModal");
		_buyTicketBackdrop = GetNodeOrNull<Control>("BuyTicketModal/Backdrop");
		_buyTicketDialog = GetNodeOrNull<Control>("BuyTicketModal/Center/DialogBox");
		_buyTicketCloseBtn = GetNodeOrNull<Button>("BuyTicketModal/Center/DialogBox/DialogVBox/HeaderHBox/CloseBtn");
		_buyTicketMinusBtn = GetNodeOrNull<Button>("BuyTicketModal/Center/DialogBox/DialogVBox/QtyRow/MinusBtn");
		_buyTicketPlusBtn = GetNodeOrNull<Button>("BuyTicketModal/Center/DialogBox/DialogVBox/QtyRow/PlusBtn");
		_buyTicketPreset10Btn = GetNodeOrNull<Button>("BuyTicketModal/Center/DialogBox/DialogVBox/QtyRow/Preset10Btn");
		_buyTicketPreset50Btn = GetNodeOrNull<Button>("BuyTicketModal/Center/DialogBox/DialogVBox/QtyRow/Preset50Btn");
		_maxByGoldBtn = GetNodeOrNull<Button>("BuyTicketModal/Center/DialogBox/DialogVBox/MaxByCurrencyRow/MaxByGoldBtn");
		_maxByRauBtn = GetNodeOrNull<Button>("BuyTicketModal/Center/DialogBox/DialogVBox/MaxByCurrencyRow/MaxByRauBtn");
		_buyTicketQtyInput = GetNodeOrNull<LineEdit>("BuyTicketModal/Center/DialogBox/DialogVBox/QtyRow/QtyLineEdit");
		_buyTicketBalanceLabel = GetNodeOrNull<Label>("BuyTicketModal/Center/DialogBox/DialogVBox/BalanceHintLabel");
		_buyWithGoldBtn = GetNodeOrNull<Button>("BuyTicketModal/Center/DialogBox/DialogVBox/ActionsHBox/BuyWithGoldBtn");
		_buyWithRauBtn = GetNodeOrNull<Button>("BuyTicketModal/Center/DialogBox/DialogVBox/ActionsHBox/BuyWithRauBtn");
		if (_buyTicketModal != null) _buyTicketModal.Visible = false;

		_rulesModal = GetNodeOrNull<Control>("RulesModal");
		_rulesBackdrop = GetNodeOrNull<Control>("RulesModal/Backdrop");
		_rulesDialog = GetNodeOrNull<Control>("RulesModal/Center/DialogBox");
		_rulesCloseBtn = GetNodeOrNull<Button>("RulesModal/Center/DialogBox/DialogVBox/HeaderHBox/CloseBtn");
		_rulesOkBtn = GetNodeOrNull<Button>("RulesModal/Center/DialogBox/DialogVBox/OkBtn");
		if (_rulesModal != null) _rulesModal.Visible = false;

		_rewardModal = GetNodeOrNull<Control>("RewardResultModal");
		_rewardBackdrop = GetNodeOrNull<Control>("RewardResultModal/Backdrop");
		_rewardDialog = GetNodeOrNull<Control>("RewardResultModal/Center/DialogBox");
		_rewardTitleLabel = GetNodeOrNull<Label>("RewardResultModal/Center/DialogBox/DialogVBox/HeaderHBox/TitleLabel");
		_rewardCloseBtn = GetNodeOrNull<Button>("RewardResultModal/Center/DialogBox/DialogVBox/HeaderHBox/CloseBtn");
		_rewardOkBtn = GetNodeOrNull<Button>("RewardResultModal/Center/DialogBox/DialogVBox/ActionsHBox/OkBtn");
		_modalRoll1Btn = GetNodeOrNull<Button>("RewardResultModal/Center/DialogBox/DialogVBox/ActionsHBox/Roll1Btn");
		_modalRoll10Btn = GetNodeOrNull<Button>("RewardResultModal/Center/DialogBox/DialogVBox/ActionsHBox/Roll10Btn");
		_rewardsGrid = GetNodeOrNull<GridContainer>("RewardResultModal/Center/DialogBox/DialogVBox/RewardsGrid");
		if (_rewardModal != null) _rewardModal.Visible = false;
	}

	private void BindSignals()
	{
		if (_posterHitBtn != null) _posterHitBtn.Pressed += () => ShowGachaDetail(animate: true);
		if (_posterJoinBtn != null) _posterJoinBtn.Pressed += () => ShowGachaDetail(animate: true);
		if (_giftcodeRedeemBtn != null) _giftcodeRedeemBtn.Pressed += OnRedeemGiftcodePressed;
		if (_giftcodeInput != null) _giftcodeInput.TextSubmitted += (_) => OnRedeemGiftcodePressed();
		if (_backBtn != null) _backBtn.Pressed += () => ShowPosterList(animate: true);
		if (_ratesBtn != null) _ratesBtn.Pressed += OpenDropRateModal;
		if (_rulesBtn != null) _rulesBtn.Pressed += OpenRulesModal;
		if (_resetMilestonesBtn != null) _resetMilestonesBtn.Pressed += OnResetMilestonesPressed;

		foreach (var kv in _milestoneButtons)
		{
			int milestoneTurns = kv.Key;
			kv.Value.Pressed += () => OnMilestoneClicked(milestoneTurns);
		}

		if (_dropRateCloseBtn != null) _dropRateCloseBtn.Pressed += CloseDropRateModal;
		if (_dropRateOkBtn != null) _dropRateOkBtn.Pressed += CloseDropRateModal;
		ConfigureModalOutsideClick(_dropRateModal, _dropRateBackdrop, _dropRateDialog, CloseDropRateModal);

		if (_ticketBar != null)
		{
			_ticketBar.SetShowAddButton(true);
			_ticketBar.AddCoinPressed += () => OpenBuyTicketModal(1);
		}

		if (_roll1Btn != null) _roll1Btn.Pressed += () => OnRollPressed(1, fromHallReward: false);
		if (_roll10Btn != null) _roll10Btn.Pressed += () => OnRollPressed(10, fromHallReward: false);
		if (_skipBtn != null) _skipBtn.Pressed += OnSkipCutscenePressed;
		if (_hallOkBtn != null) _hallOkBtn.Pressed += OnHallOkPressed;
		if (_hallRoll1Btn != null) _hallRoll1Btn.Pressed += () => OnHallRollAgainPressed(1);
		if (_hallRoll10Btn != null) _hallRoll10Btn.Pressed += () => OnHallRollAgainPressed(10);

		if (_buyTicketCloseBtn != null) _buyTicketCloseBtn.Pressed += CloseBuyTicketModal;
		MobileUiHelper.AttachHoldRepeat(_buyTicketMinusBtn, () => ChangeTicketQty(-1));
		MobileUiHelper.AttachHoldRepeat(_buyTicketPlusBtn, () => ChangeTicketQty(1));
		if (_buyTicketPreset10Btn != null) _buyTicketPreset10Btn.Pressed += () => ChangeTicketQty(10);
		if (_buyTicketPreset50Btn != null) _buyTicketPreset50Btn.Pressed += () => ChangeTicketQty(50);
		if (_maxByGoldBtn != null) _maxByGoldBtn.Pressed += () => SetMaxTicketQtyByCurrency(CurrencyType.Gold);
		if (_maxByRauBtn != null) _maxByRauBtn.Pressed += () => SetMaxTicketQtyByCurrency(CurrencyType.Rau);
		if (_buyTicketQtyInput != null)
		{
			_buyTicketQtyInput.TextChanged += OnBuyTicketQtyTextChanged;
			_buyTicketQtyInput.TextSubmitted += (_) => CommitTicketQtyInput();
			_buyTicketQtyInput.FocusExited += CommitTicketQtyInput;
		}
		if (_buyWithGoldBtn != null) _buyWithGoldBtn.Pressed += () => ConfirmBuyTickets(CurrencyType.Gold);
		if (_buyWithRauBtn != null) _buyWithRauBtn.Pressed += () => ConfirmBuyTickets(CurrencyType.Rau);
		ConfigureModalOutsideClick(_buyTicketModal, _buyTicketBackdrop, _buyTicketDialog, CloseBuyTicketModal);

		if (_rulesCloseBtn != null) _rulesCloseBtn.Pressed += CloseRulesModal;
		if (_rulesOkBtn != null) _rulesOkBtn.Pressed += CloseRulesModal;
		ConfigureModalOutsideClick(_rulesModal, _rulesBackdrop, _rulesDialog, CloseRulesModal);

		if (_rewardCloseBtn != null) _rewardCloseBtn.Pressed += CloseRewardModal;
		if (_rewardOkBtn != null) _rewardOkBtn.Pressed += OnRewardOkPressed;
		if (_modalRoll1Btn != null) _modalRoll1Btn.Pressed += () => OnModalRollAgainPressed(1);
		if (_modalRoll10Btn != null) _modalRoll10Btn.Pressed += () => OnModalRollAgainPressed(10);
		ConfigureModalOutsideClick(_rewardModal, _rewardBackdrop, _rewardDialog, CloseRewardModal);
	}

	private void OnSharedCurrenciesChanged(int coins, int rau)
	{
		_coinBar?.SetCoins(coins, animate: true);
		_rauBar?.SetCoins(rau, animate: true);
		RefreshBuyTicketUI();
	}

	private void OnRedDotSettingChanged(bool enabled)
	{
		UpdateEventBreadcrumbBadges();
	}

	private void OnGachaStateChanged(int tickets, int pityCount)
	{
		_ticketBar?.SetCoins(tickets, animate: true);
		UpdateMilestonesUI();
		UpdateEventBreadcrumbBadges();
	}

	private void SyncAllBalancesAndPity(bool animate)
	{
		if (_data == null) return;
		_ticketBar?.SetCoins(_data.GachaTickets, animate);
		_coinBar?.SetCoins(_data.Coins, animate);
		_rauBar?.SetCoins(_data.Rau, animate);
		UpdateMilestonesUI();
		RefreshBuyTicketUI();
		UpdateEventBreadcrumbBadges();
	}

	private void UpdateEventBreadcrumbBadges()
	{
		if (_data == null) return;
		int claimableMilestones = 0;
		foreach (int target in PlayerDataManager.GachaMilestoneTargets)
		{
			if (_data.GachaMilestoneProgress >= target && !_data.IsGachaMilestoneClaimed(target))
			{
				claimableMilestones++;
			}
		}

		// Chỉ dẫn trực tiếp ngay nút "Tham gia ngay" của sự kiện Hội chợ xuân 2026
		if (_posterJoinBtn != null)
		{
			if (claimableMilestones > 0)
			{
				MobileUiHelper.SetControlRedDot(_posterJoinBtn, true, 0, $"Nhận {claimableMilestones} mốc!", new Vector2(12f, -10f));
			}
			else if (_data.GachaTickets > 0)
			{
				string ticketLabel = _data.GachaTickets > 999 ? "999+ vé" : $"{_data.GachaTickets} vé";
				MobileUiHelper.SetControlRedDot(_posterJoinBtn, true, 0, ticketLabel, new Vector2(12f, -10f));
			}
			else
			{
				MobileUiHelper.SetControlRedDot(_posterJoinBtn, false);
			}
		}

		// Chỉ dẫn trong màn Rương May Mắn
		if (_roll1Btn != null)
		{
			MobileUiHelper.SetControlRedDot(_roll1Btn, _data.GachaTickets >= 1 && _data.GachaTickets < 10, 0, null, new Vector2(6f, -6f));
		}
		if (_roll10Btn != null)
		{
			MobileUiHelper.SetControlRedDot(_roll10Btn, _data.GachaTickets >= 10, 0, null, new Vector2(6f, -6f));
		}
	}

	private void UpdateMilestonesUI()
	{
		if (_data == null) return;
		int progress = _data.GachaMilestoneProgress;

		if (_milestoneLabel != null)
		{
			_milestoneLabel.Text = BuildMilestoneHintText(progress);
		}
		if (_milestoneBar != null)
		{
			_milestoneBar.MaxValue = 100.0;
			_milestoneBar.Value = ComputeMilestoneBarPercent(progress);
		}

		foreach (var kv in _milestoneButtons)
		{
			int target = kv.Key;
			var btn = kv.Value;
			bool claimed = _data.IsGachaMilestoneClaimed(target);
			bool reached = progress >= target;

			if (btn.FindChild("Dot", true, false) is Panel dotPanel)
			{
				StyleBoxFlat dotStyle = claimed ? _milestoneClaimedStyle : (reached ? _milestoneReadyStyle : _milestoneLockedStyle);
				if (dotStyle != null)
				{
					dotPanel.AddThemeStyleboxOverride("panel", dotStyle);
				}
			}

			if (btn.FindChild("CheckBadge", true, false) is Control checkBadge)
			{
				checkBadge.Visible = claimed;
			}

			if (btn.FindChild("ItemSlot", true, false) is Control itemSlot)
			{
				itemSlot.Modulate = claimed
					? new Color(0.72f, 0.78f, 0.74f, 0.85f)
					: (reached ? new Color(1.12f, 1.08f, 0.96f, 1f) : new Color(0.86f, 0.84f, 0.94f, 0.9f));
			}

			if (btn.FindChild("StepLabel", true, false) is Label stepLabel)
			{
				Color stepColor = claimed
					? new Color(0.58f, 0.98f, 0.72f, 1f)
					: (reached ? new Color(1f, 0.92f, 0.36f, 1f) : new Color(0.95f, 0.92f, 1f, 1f));
				stepLabel.AddThemeColorOverride("font_color", stepColor);
			}
		}
	}

	private static string GetMilestoneRewardName(int target) => target switch
	{
		1 => "150 Vàng",
		5 => "Bình Trà Thảo Mộc",
		10 => "50 Rau",
		15 => "2 Vé Rương",
		30 => "Lộc 1.2K",
		_ => "Phần thưởng"
	};

	private string BuildMilestoneHintText(int progress)
	{
		foreach (int target in PlayerDataManager.GachaMilestoneTargets)
		{
			if (progress < target)
			{
				int need = target - progress;
				return $"Còn {need} vé nữa sẽ nhận {GetMilestoneRewardName(target)}";
			}
		}

		bool anyUnclaimed = false;
		foreach (int target in PlayerDataManager.GachaMilestoneTargets)
		{
			if (!_data.IsGachaMilestoneClaimed(target))
			{
				anyUnclaimed = true;
				break;
			}
		}

		return anyUnclaimed
			? "Đã đạt hết mốc! Bấm vào vật phẩm để nhận quà"
			: "Đã nhận hết tất cả mốc phần thưởng!";
	}

	private static double ComputeMilestoneBarPercent(int progress)
	{
		if (progress <= 0) return 0.0;
		if (progress >= 30) return 100.0;

		return progress switch
		{
			<= 1 => progress * 10.0,
			<= 5 => 10.0 + ((progress - 1) / 4.0) * 20.0,
			<= 10 => 30.0 + ((progress - 5) / 5.0) * 20.0,
			<= 15 => 50.0 + ((progress - 10) / 5.0) * 20.0,
			_ => 70.0 + ((progress - 15) / 15.0) * 30.0
		};
	}

	private void OnMilestoneClicked(int milestoneTurns)
	{
		if (_data == null || _isRolling || _isGachaApiBusy) return;

		if (_data.IsGachaMilestoneClaimed(milestoneTurns))
		{
			ShowToast($"Bạn đã nhận quà mốc {milestoneTurns} lượt rồi!");
			return;
		}

		if (_data.GachaMilestoneProgress < milestoneTurns)
		{
			int need = milestoneTurns - _data.GachaMilestoneProgress;
			ShowToast($"Cần quay thêm {need} lượt để mở khóa mốc {milestoneTurns}!");
			return;
		}

		if (_data.IsOnlineSession && ApiClient.Instance != null)
		{
			_ = ClaimGachaMilestoneOnlineAsync(milestoneTurns);
			return;
		}

		var reward = _data.TryClaimGachaMilestone(milestoneTurns);
		if (reward != null)
		{
			bool didCycleReset = _data.GachaMilestoneProgress == 0;
			UpdateMilestonesUI();
			if (didCycleReset)
			{
				ShowToast("Đã nhận đủ mốc thưởng — tự động bắt đầu vòng mới!");
			}
			OpenRewardModal(new List<GachaRewardResult> { reward }, allowMysteryFlip: false, title: $"Quà Mốc {milestoneTurns} Lượt");
		}
	}

	private async Task SyncGachaStatusFromServerAsync()
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		var res = await api.GetGachaStatusAsync();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		if (res.Success && res.Data != null)
		{
			_data.ApplyServerGachaStatus(res.Data);
			SyncAllBalancesAndPity(animate: false);
		}
	}

	private async Task ClaimGachaMilestoneOnlineAsync(int milestoneTurns)
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		_isGachaApiBusy = true;
		try
		{
			var res = await api.ClaimGachaMilestoneAsync(milestoneTurns);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success && res.Data != null)
			{
				var reward = _data.ApplyServerClaimGachaMilestone(res.Data);
				UpdateMilestonesUI();
				if (reward != null)
				{
					OpenRewardModal(new List<GachaRewardResult> { reward }, allowMysteryFlip: false, title: $"Quà Mốc {milestoneTurns} Lượt");
				}
			}
			else
			{
				ShowToast(string.IsNullOrWhiteSpace(res.Message) ? "Không thể nhận quà mốc lúc này!" : res.Message);
				if (res.StatusCode == 409)
				{
					_ = SyncGachaStatusFromServerAsync();
				}
			}
		}
		finally
		{
			_isGachaApiBusy = false;
		}
	}

	private void OnResetMilestonesPressed()
	{
		if (_data == null || _isRolling) return;
		_data.ResetGachaMilestones();
		UpdateMilestonesUI();
		ShowToast("Đã đặt lại mốc phần thưởng về ban đầu!");
	}

	private Control GetActiveSidebar() => _shellSidebar ?? _localSidebar;

	private void KillAllCutsceneTweens()
	{
		_chestRollTween?.Kill();
		_beamWhiteTween?.Kill();
		_beamRarityTween?.Kill();
		_hallFadeTween?.Kill();
		_openChestLingerTween?.Kill();
	}

	private void RestoreActiveSidebarImmediate()
	{
		var sidebar = GetActiveSidebar();
		if (sidebar == null) return;
		sidebar.Visible = true;
		sidebar.Position = Vector2.Zero;
		sidebar.Modulate = Colors.White;
	}

	private void ResetCourtyardToIdleImmediate()
	{
		if (_courtyardBg != null && _bgCourtyard01 != null)
		{
			_courtyardBg.Texture = _bgCourtyard01;
		}
		if (_stageCamera != null)
		{
			_stageCamera.Scale = Vector2.One;
			_stageCamera.OffsetLeft = StageIdleShiftX;
			_stageCamera.OffsetRight = StageIdleShiftX;
			_stageCamera.OffsetTop = 0f;
			_stageCamera.OffsetBottom = 0f;
		}
		if (_chestRig != null)
		{
			_chestRig.Visible = true;
			_chestRig.OffsetTop = ChestRigIdleOffsetY;
			_chestRig.OffsetBottom = ChestRigIdleOffsetY;
			_chestRig.Scale = Vector2.One;
			_chestRig.Modulate = Colors.White;
		}
		if (_beamWhiteRect != null) _beamWhiteRect.Visible = false;
		if (_beamRarityRect != null) _beamRarityRect.Visible = false;
		if (_screenFlash != null) _screenFlash.Color = new Color(1f, 0.96f, 0.85f, 0f);
		if (_topScrim != null) { _topScrim.Visible = true; _topScrim.Modulate = Colors.White; }
		if (_bottomScrim != null) { _bottomScrim.Visible = true; _bottomScrim.Modulate = Colors.White; }
		if (_hallRewardLayer != null) _hallRewardLayer.Visible = false;
		ResetChestToClosed();
	}

	private void ShowPosterList(bool animate)
	{
		if (_isRolling || _isInHallRewardMode) return;
		StopChestIdleAnimation();
		RestoreActiveSidebarImmediate();

		if (_courtyardStage != null) _courtyardStage.Visible = false;
		if (_hallRewardLayer != null) _hallRewardLayer.Visible = false;
		if (_currenciesHBox != null)
		{
			_currenciesHBox.Visible = true;
			_currenciesHBox.Modulate = Colors.White;
		}
		if (_ticketBar != null) _ticketBar.Visible = false;
		if (_gachaDetailView != null) _gachaDetailView.Visible = false;
		if (_posterListView == null) return;

		_posterListView.Visible = true;
		FadeInView(_posterListView, animate);
	}

	private void SetupSmartGiftcodeBar()
	{
		if (_giftcodeInput == null) return;

		_giftcodeInput.MaxLength = 48;
		_giftcodeInput.VirtualKeyboardEnabled = true;
		_giftcodeInput.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Default;
		_giftcodeInput.PlaceholderText = "Nhập hoặc dán mã (hoa/thường)...";

		var zone = _giftcodeInput.GetParent() as HBoxContainer;
		if (zone == null) return;
		zone.AddThemeConstantOverride("separation", 14);

		if (_giftcodeRedeemBtn != null)
		{
			_giftcodeRedeemBtn.CustomMinimumSize = new Vector2(216f, 92f);
		}

		if (zone.GetNodeOrNull<Button>("PasteGiftcodeBtn") == null)
		{
			var btnTeal = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_teal.png");
			_giftcodePasteBtn = new Button
			{
				Name = "PasteGiftcodeBtn",
				Text = "Dán",
				TooltipText = "Dán nhanh mã Giftcode từ bộ nhớ tạm",
				CustomMinimumSize = new Vector2(114f, 88f),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			if (MobileUiHelper.DisplayFont != null)
			{
				_giftcodePasteBtn.AddThemeFontOverride("font", MobileUiHelper.DisplayFont);
			}
			_giftcodePasteBtn.AddThemeFontSizeOverride("font_size", 28);
			_giftcodePasteBtn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.92f, 1f));
			_giftcodePasteBtn.AddThemeColorOverride("font_hover_color", Colors.White);
			_giftcodePasteBtn.AddThemeColorOverride("font_pressed_color", new Color(0.92f, 0.96f, 0.94f, 1f));
			_giftcodePasteBtn.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.16f, 0.18f, 0.95f));
			_giftcodePasteBtn.AddThemeConstantOverride("outline_size", 4);
			if (btnTeal != null)
			{
				var st = new StyleBoxTexture
				{
					Texture = btnTeal,
					TextureMarginLeft = 24,
					TextureMarginTop = 14,
					TextureMarginRight = 24,
					TextureMarginBottom = 14,
					ContentMarginLeft = 14,
					ContentMarginTop = 8,
					ContentMarginRight = 14,
					ContentMarginBottom = 8
				};
				_giftcodePasteBtn.AddThemeStyleboxOverride("normal", st);
				_giftcodePasteBtn.AddThemeStyleboxOverride("hover", st);
				_giftcodePasteBtn.AddThemeStyleboxOverride("pressed", st);
				_giftcodePasteBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
			}
			_giftcodePasteBtn.Pressed += OnPasteGiftcodePressed;
			zone.AddChild(_giftcodePasteBtn);
			int insertIdx = _giftcodeInput.GetIndex() + 1;
			zone.MoveChild(_giftcodePasteBtn, insertIdx);
		}
	}

	private void OnPasteGiftcodePressed()
	{
		if (_giftcodeInput == null) return;
		string rawClip = DisplayServer.ClipboardGet();
		string cleaned = NormalizeSmartGiftcode(rawClip);
		if (string.IsNullOrEmpty(cleaned))
		{
			ShowToast("Bộ nhớ tạm chưa có mã Giftcode hợp lệ!");
			return;
		}
		_giftcodeInput.Text = cleaned;
		_giftcodeInput.CaretColumn = cleaned.Length;
		MobileUiHelper.HapticLight();
		ShowToast($"Đã dán mã {cleaned}. Bấm Nhận quà để đổi!");
	}

	private static string NormalizeSmartGiftcode(string raw)
	{
		if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
		string s = raw.Trim();
		// Xóa ký tự ẩn / xuống dòng khi copy từ mạng xã hội
		s = s.Replace("\u200B", "").Replace("\u200C", "").Replace("\u200D", "").Replace("\uFEFF", "");
		int newlineIdx = s.IndexOfAny(new[] { '\r', '\n' });
		if (newlineIdx >= 0) s = s.Substring(0, newlineIdx).Trim();

		// Bóc phần mã nếu người dùng copy cả cụm kiểu "Mã quà: tanthu2026" hoặc "Giftcode: choxuan2026"
		int colonIdx = s.LastIndexOf(':');
		if (colonIdx >= 0 && colonIdx + 1 < s.Length)
		{
			string afterColon = s.Substring(colonIdx + 1).Trim();
			if (afterColon.Length >= 3) s = afterColon;
		}

		// Lọc giữ chữ cái ASCII, số, gạch dưới, gạch ngang (chấp nhận cả chữ thường -> chuẩn hóa in hoa)
		var sb = new System.Text.StringBuilder(s.Length);
		foreach (char ch in s)
		{
			if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '_' || ch == '-')
			{
				sb.Append(char.ToUpperInvariant(ch));
			}
		}
		string result = sb.ToString().Trim('-', '_');
		if (result.Length > 32) result = result.Substring(0, 32);
		return result;
	}

	private void OnRedeemGiftcodePressed()
	{
		if (_isRedeemingGiftcode) return;
		string code = NormalizeSmartGiftcode(_giftcodeInput?.Text);
		if (string.IsNullOrEmpty(code))
		{
			ShowToast("Vui lòng nhập mã Giftcode!");
			return;
		}
		if (code.Length < 3)
		{
			ShowToast("Mã Giftcode cần tối thiểu 3 ký tự!");
			return;
		}
		if (_giftcodeInput != null)
		{
			_giftcodeInput.Text = code;
			if (_giftcodeInput.HasFocus()) _giftcodeInput.ReleaseFocus();
		}

		if (_data != null && _data.IsOnlineSession && ApiClient.Instance != null)
		{
			if (_data.HasClaimedGiftcode(code))
			{
				ShowToast($"Mã {code} đã được sử dụng trước đó!");
				return;
			}
			_ = RedeemGiftcodeOnlineAsync(code);
			return;
		}

		string compactCode = code.Replace("-", "").Replace("_", "");
		if (_redeemedGiftcodes.Contains(compactCode))
		{
			ShowToast($"Mã {code} đã được sử dụng trước đó!");
			return;
		}

		switch (compactCode)
		{
			case "CHOXUAN2026":
				_redeemedGiftcodes.Add(compactCode);
				_data?.AddCurrency(CurrencyType.Gold, 2000);
				if (_giftcodeInput != null) _giftcodeInput.Text = string.Empty;
				MobileUiHelper.HapticMedium();
				ShowToast("Nhận quà thành công: +2,000 Vàng!");
				break;
			case "TANTHU2026":
				_redeemedGiftcodes.Add(compactCode);
				if (_data != null)
				{
					_data.AddCurrency(CurrencyType.Gold, 1000);
					_data.AddCurrency(CurrencyType.Rau, 50);
					_data.AddGachaTickets(1);
				}
				if (_giftcodeInput != null) _giftcodeInput.Text = string.Empty;
				MobileUiHelper.HapticMedium();
				ShowToast("Nhận quà thành công: +1,000 Vàng, +50 Rau & +1 Vé quay!");
				break;
			case "CHOMOI2026":
				_redeemedGiftcodes.Add(compactCode);
				if (_data != null)
				{
					_data.AddCurrency(CurrencyType.Gold, 1500);
					_data.AddCurrency(CurrencyType.Rau, 30);
					_data.AddGachaTickets(1);
				}
				if (_giftcodeInput != null) _giftcodeInput.Text = string.Empty;
				MobileUiHelper.HapticMedium();
				ShowToast("Nhận quà thành công: +1,500 Vàng, +30 Rau & +1 Vé quay!");
				break;
			default:
				ShowToast("Mã Giftcode không hợp lệ hoặc đã hết hạn!");
				break;
		}
	}

	private async Task RedeemGiftcodeOnlineAsync(string code)
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		_isRedeemingGiftcode = true;
		if (_giftcodeRedeemBtn != null) _giftcodeRedeemBtn.Disabled = true;
		try
		{
			var res = await api.RedeemGiftcodeAsync(code);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success && res.Data != null)
			{
				_redeemedGiftcodes.Add(code);
				_data.ApplyServerGiftcodeRedeemed(res.Data);
				if (_giftcodeInput != null) _giftcodeInput.Text = string.Empty;
				MobileUiHelper.HapticMedium();
				ShowToast(string.IsNullOrWhiteSpace(res.Data.Message)
					? "Nhận quà Giftcode thành công!"
					: res.Data.Message);
			}
			else
			{
				ShowToast(string.IsNullOrWhiteSpace(res.Message)
					? "Mã Giftcode không hợp lệ hoặc đã hết hạn!"
					: res.Message);
			}
		}
		finally
		{
			_isRedeemingGiftcode = false;
			if (IsInstanceValid(_giftcodeRedeemBtn)) _giftcodeRedeemBtn.Disabled = false;
		}
	}

	private void EnsureGachaAssetsLoaded()
	{
		if (_gachaAssetsLoaded) return;
		_gachaAssetsLoaded = true;

		LoadChestAnimationFrames();
		var transSheet = GD.Load<Texture2D>("res://assets/sprites/icons/animation_chest/bg_transition_sheet_4x6.jpg");
		if (transSheet != null)
		{
			_bgTransitionAtlas = new AtlasTexture
			{
				Atlas = transSheet,
				Region = new Rect2(0, 0, BgTransCellW, BgTransCellH)
			};
		}
		PrewarmCourtyardTexturesInVram(transSheet);
	}

	private void ShowGachaDetail(bool animate)
	{
		EnsureGachaAssetsLoaded();
		_isInHallRewardMode = false;
		RestoreActiveSidebarImmediate();
		ResetCourtyardToIdleImmediate();

		if (_posterListView != null) _posterListView.Visible = false;
		if (_courtyardStage != null)
		{
			_courtyardStage.Visible = true;
			_courtyardStage.Modulate = animate ? new Color(1f, 1f, 1f, 0f) : Colors.White;
		}
		if (_currenciesHBox != null)
		{
			_currenciesHBox.Visible = true;
			_currenciesHBox.Modulate = animate ? new Color(1f, 1f, 1f, 0f) : Colors.White;
		}
		if (_ticketBar != null) _ticketBar.Visible = true;
		if (_gachaDetailView == null) return;

		_gachaDetailView.Visible = true;
		FadeInView(_gachaDetailView, animate);
		if (animate)
		{
			if (_courtyardStage != null)
			{
				_viewSwitchTween?.Parallel().TweenProperty(_courtyardStage, "modulate:a", 1f, 0.22f);
			}
			if (_currenciesHBox != null)
			{
				_viewSwitchTween?.Parallel().TweenProperty(_currenciesHBox, "modulate:a", 1f, 0.16f);
			}
		}
		CallDeferred(MethodName.StartChestIdleAnimation);
	}

	private void FadeInView(Control view, bool animate)
	{
		_viewSwitchTween?.Kill();
		if (!animate)
		{
			view.Modulate = Colors.White;
			return;
		}

		view.Modulate = new Color(1f, 1f, 1f, 0f);
		_viewSwitchTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		_viewSwitchTween.TweenProperty(view, "modulate:a", 1f, 0.16f);
	}

	private void StartChestIdleAnimation()
	{
		if (_chestImage == null || !IsInsideTree() || _isRolling || _isInHallRewardMode || (_gachaDetailView != null && !_gachaDetailView.Visible))
			return;

		_chestIdleTween?.Kill();
		// Giữ rương đứng yên tuyệt đối trên bệ khi chưa mở (chỉ quầng sáng phía sau thở nhẹ)
		_chestImage.PivotOffset = new Vector2(_chestImage.Size.X * 0.5f, _chestImage.Size.Y * 0.753f);
		_chestImage.Rotation = 0f;
		_chestImage.Scale = Vector2.One;

		if (_glowRing != null)
		{
			_glowRing.PivotOffset = _glowRing.Size * 0.5f;
			_glowRing.Modulate = new Color(1f, 0.88f, 0.52f, 0.62f);
			_chestIdleTween = CreateTween().SetLoops();
			_chestIdleTween.TweenProperty(_glowRing, "scale", new Vector2(1.10f, 1.10f), 1.45f)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			_chestIdleTween.Parallel().TweenProperty(_glowRing, "modulate:a", 0.88f, 1.45f)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);

			_chestIdleTween.TweenProperty(_glowRing, "scale", Vector2.One, 1.45f)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			_chestIdleTween.Parallel().TweenProperty(_glowRing, "modulate:a", 0.56f, 1.45f)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		}
	}

	private void StopChestIdleAnimation()
	{
		_chestIdleTween?.Kill();
		if (_chestImage != null)
		{
			_chestImage.Rotation = 0f;
			_chestImage.Scale = Vector2.One;
		}
		if (_glowRing != null)
		{
			_glowRing.Scale = Vector2.One;
			_glowRing.Modulate = new Color(1f, 0.88f, 0.52f, 0.72f);
		}
	}

	private void LoadChestAnimationFrames()
	{
		_bgCourtyard01 = GD.Load<Texture2D>("res://assets/sprites/icons/animation_chest/bg_vn_01_chon_ruong_1280x720.png");
		_bgCourtyard02 = GD.Load<Texture2D>("res://assets/sprites/icons/animation_chest/bg_vn_02_lui_vua_sanh_thuong_1280x720.png");
		_beamWhiteSheet = GD.Load<Texture2D>("res://assets/sprites/icons/animation_chest/spritesheets/beam_01_trang_thuong_8frames.png");

		_rarityBeamSheets[GachaRarity.Common] = GD.Load<Texture2D>("res://assets/sprites/icons/animation_chest/spritesheets/beam_02_xanh_la_cui_8frames.png");
		_rarityBeamSheets[GachaRarity.Uncommon] = GD.Load<Texture2D>("res://assets/sprites/icons/animation_chest/spritesheets/beam_03_xanh_duong_so_cap_8frames.png");
		_rarityBeamSheets[GachaRarity.Rare] = GD.Load<Texture2D>("res://assets/sprites/icons/animation_chest/spritesheets/beam_04_tim_trung_cap_8frames.png");
		_rarityBeamSheets[GachaRarity.Epic] = GD.Load<Texture2D>("res://assets/sprites/icons/animation_chest/spritesheets/beam_05_vang_cao_cap_8frames.png");
		_rarityBeamSheets[GachaRarity.Legendary] = GD.Load<Texture2D>("res://assets/sprites/icons/animation_chest/spritesheets/beam_06_do_sieu_cao_cap_8frames.png");

		_greenCardTex = GD.Load<Texture2D>("res://assets/sprites/icons/cards/static/card_01_cui_green.png");
		_blueCardTex = GD.Load<Texture2D>("res://assets/sprites/icons/cards/static/card_02_so_cap_blue.png");

		for (int i = 0; i < 12; i++)
		{
			_purpleCardFrames[i] = GD.Load<Texture2D>($"res://assets/sprites/icons/cards/animated/card_03_trung_cap_purple/card_03_trung_cap_purple_frame_{i:D2}.png");
			_goldCardFrames[i] = GD.Load<Texture2D>($"res://assets/sprites/icons/cards/animated/card_04_cao_cap_gold/card_04_cao_cap_gold_frame_{i:D2}.png");
			_redCardFrames[i] = GD.Load<Texture2D>($"res://assets/sprites/icons/cards/animated/card_05_sieu_cao_cap_red/card_05_sieu_cao_cap_red_frame_{i:D2}.png");
		}
	}

	private void SetChestFrame(int frameIndex)
	{
		if (_chestAtlas == null) return;
		int idx = Mathf.Clamp(frameIndex, 0, ChestFrameCount - 1);
		int col = idx % ChestCols;
		int row = idx / ChestCols;
		_chestAtlas.Region = new Rect2(col * ChestCellSize, row * ChestCellSize, ChestCellSize, ChestCellSize);
	}

	private void SetTransitionFrame(int frameIndex)
	{
		if (_bgTransitionAtlas == null) return;
		int idx = Mathf.Clamp(frameIndex, 0, BgTransFrameCount - 1);
		int col = idx % BgTransCols;
		int row = idx / BgTransCols;
		_bgTransitionAtlas.Region = new Rect2(col * BgTransCellW, row * BgTransCellH, BgTransCellW, BgTransCellH);
	}

	private static void SetBeamAtlasFrame(AtlasTexture atlas, int frameIndex)
	{
		if (atlas == null) return;
		int idx = Mathf.Clamp(frameIndex, 0, BeamFrameCount - 1);
		int col = idx % BeamCols;
		int row = idx / BeamCols;
		atlas.Region = new Rect2(col * BeamCellW, row * BeamCellH, BeamCellW, BeamCellH);
	}

	private void ResetChestToClosed()
	{
		SetChestFrame(0);
		if (_chestImage != null)
		{
			_chestImage.Rotation = 0f;
			_chestImage.Scale = Vector2.One;
		}
	}

	private static Color GetRarityGlowColor(GachaRarity rarity) => rarity switch
	{
		GachaRarity.Legendary => new Color(1.55f, 0.38f, 0.28f, 1f),
		GachaRarity.Epic => new Color(1.48f, 1.16f, 0.34f, 1f),
		GachaRarity.Rare => new Color(1.22f, 0.56f, 1.48f, 1f),
		GachaRarity.Uncommon => new Color(0.46f, 1.05f, 1.48f, 1f),
		_ => new Color(0.56f, 1.32f, 0.72f, 1f)
	};

	private void UpdateWhiteBeamProgress(float progress)
	{
		if (!IsInstanceValid(_beamWhiteRect) || _beamWhiteAtlas == null) return;
		int frame = Mathf.Clamp(Mathf.FloorToInt(progress * BeamFrameCount), 0, BeamFrameCount - 1);
		if (frame != _lastBeamWhiteFrame)
		{
			_lastBeamWhiteFrame = frame;
			SetBeamAtlasFrame(_beamWhiteAtlas, frame);
		}
	}

	private void UpdateRarityBeamProgress(float progress)
	{
		if (!IsInstanceValid(_beamRarityRect) || _beamRarityAtlas == null) return;
		int frame = Mathf.Clamp(Mathf.FloorToInt(progress * (BeamFrameCount - 1)), 0, BeamFrameCount - 2);
		if (frame != _lastBeamRarityFrame)
		{
			_lastBeamRarityFrame = frame;
			SetBeamAtlasFrame(_beamRarityAtlas, frame);
		}
	}

	private void LaunchWhiteCrackBeam()
	{
		if (_beamWhiteRect == null || _beamWhiteAtlas == null || _beamWhiteSheet == null) return;
		_beamWhiteTween?.Kill();
		_beamWhiteAtlas.Atlas = _beamWhiteSheet;
		_lastBeamWhiteFrame = 0;
		SetBeamAtlasFrame(_beamWhiteAtlas, 0);
		_beamWhiteRect.Visible = true;
		_beamWhiteRect.Scale = new Vector2(0.86f, 0.88f);
		_beamWhiteRect.Modulate = new Color(1f, 1f, 1f, 0.54f);

		// 8 frame / 0.267s = chuẩn 30 FPS (đúng 2 nhịp 60Hz mỗi frame, không giật cadence)
		_beamWhiteTween = CreateTween();
		_beamWhiteTween.TweenMethod(Callable.From<float>(UpdateWhiteBeamProgress), 0f, 1f, 0.267f);
		_beamWhiteTween.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(_beamWhiteRect)) _beamWhiteRect.Visible = false;
		}));
	}

	private void LaunchRaritySkyBeam(GachaRarity rarity)
	{
		if (_beamRarityRect == null || _beamRarityAtlas == null) return;
		if (!_rarityBeamSheets.TryGetValue(rarity, out var sheet) || sheet == null) return;

		_beamRarityTween?.Kill();
		_beamRarityAtlas.Atlas = sheet;
		_lastBeamRarityFrame = 0;
		SetBeamAtlasFrame(_beamRarityAtlas, 0);

		float beamScale = rarity switch
		{
			GachaRarity.Legendary => 1.18f,
			GachaRarity.Epic => 1.12f,
			GachaRarity.Rare => 1.06f,
			GachaRarity.Uncommon => 1.00f,
			_ => 0.94f
		};

		_beamRarityRect.Visible = true;
		_beamRarityRect.Scale = new Vector2(beamScale, beamScale);
		_beamRarityRect.Modulate = new Color(1f, 1f, 1f, 0.88f);

		// 7 frame (0 -> 6) / 0.467s = chuẩn 15 FPS (đúng 4 nhịp 60Hz mỗi frame), giữ sáng dịu tại frame 6
		_beamRarityTween = CreateTween();
		_beamRarityTween.TweenMethod(Callable.From<float>(UpdateRarityBeamProgress), 0f, 1f, 0.467f);
		_beamRarityTween.TweenProperty(_beamRarityRect, "modulate:a", 0.42f, 0.28f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
	}

	private void StartOpenChestLingeringEffect(GachaRarity rarity)
	{
		_openChestLingerTween?.Kill();
		SetChestFrame(15);

		if (_chestImage != null)
		{
			_chestImage.Rotation = 0f;
			_chestImage.Scale = Vector2.One;
		}

		if (_beamRarityRect != null && _beamRarityAtlas != null &&
			_rarityBeamSheets.TryGetValue(rarity, out var sheet) && sheet != null)
		{
			_beamRarityAtlas.Atlas = sheet;
			SetBeamAtlasFrame(_beamRarityAtlas, 6);
			float beamScale = rarity switch
			{
				GachaRarity.Legendary => 1.18f,
				GachaRarity.Epic => 1.12f,
				GachaRarity.Rare => 1.06f,
				GachaRarity.Uncommon => 1.00f,
				_ => 0.94f
			};
			_beamRarityRect.Scale = new Vector2(beamScale, beamScale);
			_beamRarityRect.Modulate = new Color(1f, 1f, 1f, 0.42f);
			_beamRarityRect.Visible = true;
		}

		Color glowCol = GetRarityGlowColor(rarity);
		if (_glowRing != null)
		{
			_glowRing.PivotOffset = _glowRing.Size * 0.5f;
			_glowRing.Scale = new Vector2(1.32f, 1.32f);
			_glowRing.Modulate = new Color(glowCol.R, glowCol.G, glowCol.B, 0.78f);
		}

		// Giữ nguyên trạng thái rương đã mở hoàn toàn (frame 15 đứng yên, không nhún), chỉ duy trì ánh hào quang dịu
		_openChestLingerTween = CreateTween().SetLoops();
		if (_beamRarityRect != null)
		{
			_openChestLingerTween.TweenProperty(_beamRarityRect, "modulate:a", 0.46f, 0.85f)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		}
		if (_glowRing != null)
		{
			_openChestLingerTween.Parallel().TweenProperty(_glowRing, "scale", new Vector2(1.38f, 1.38f), 0.85f)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		}
		if (_beamRarityRect != null)
		{
			_openChestLingerTween.TweenProperty(_beamRarityRect, "modulate:a", 0.30f, 0.85f)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		}
		if (_glowRing != null)
		{
			_openChestLingerTween.Parallel().TweenProperty(_glowRing, "scale", new Vector2(1.24f, 1.24f), 0.85f)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		}
	}

	private void PrewarmCourtyardTexturesInVram(Texture2D transSheet)
	{
		if (_courtyardStage == null) return;
		// Giữ 1px nằm sau StageCamera để OpenGL upload sẵn mọi texture (sảnh thưởng, 24-frame transition & 6 tia sáng) lên VRAM trước khi bấm mở
		var toWarm = new List<Texture2D> { _bgCourtyard02, transSheet, _beamWhiteSheet };
		foreach (var beamTex in _rarityBeamSheets.Values)
		{
			toWarm.Add(beamTex);
		}
		foreach (var tex in toWarm)
		{
			if (tex == null) continue;
			var warmRect = new TextureRect
			{
				Texture = tex,
				CustomMinimumSize = new Vector2(1, 1),
				Size = new Vector2(1, 1),
				Modulate = new Color(1f, 1f, 1f, 0.004f),
				MouseFilter = MouseFilterEnum.Ignore,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize
			};
			_courtyardStage.AddChild(warmRect);
			_courtyardStage.MoveChild(warmRect, 0);
		}
	}

	private void SyncStageCameraZoomPivot()
	{
		if (_stageCamera == null) return;
		Vector2 camSize = _stageCamera.Size;
		if (camSize.X <= 1f || camSize.Y <= 1f) camSize = GetViewportRect().Size;
		// Neo tâm zoom chính xác tuyệt đối vào tâm thân rương & ổ khóa theo tọa độ ChestRig ở mọi tỉ lệ màn hình
		float chestCenterX = camSize.X * 0.5f;
		float chestCenterY = camSize.Y * 0.5f + ChestRigIdleOffsetY - 135f;
		_stageCamera.PivotOffset = new Vector2(chestCenterX, chestCenterY);
	}

	private void TriggerOpeningImpactFX(GachaRarity rarity)
	{
		Color flashCol = rarity switch
		{
			GachaRarity.Legendary => new Color(1.0f, 0.72f, 0.56f, 0.34f),
			GachaRarity.Epic => new Color(1.0f, 0.93f, 0.62f, 0.28f),
			GachaRarity.Rare => new Color(0.92f, 0.78f, 1.0f, 0.24f),
			_ => new Color(1.0f, 0.98f, 0.88f, 0.20f)
		};

		if (_screenFlash != null)
		{
			_screenFlash.Color = flashCol;
			var ft = CreateTween();
			ft.TweenProperty(_screenFlash, "color:a", 0f, 0.28f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		}

		if (_glowRing != null)
		{
			Color glowCol = GetRarityGlowColor(rarity);
			glowCol.A = 0.84f;
			var gt = CreateTween().SetParallel(true);
			_glowRing.PivotOffset = _glowRing.Size * 0.5f;
			gt.TweenProperty(_glowRing, "scale", new Vector2(1.42f, 1.42f), 0.30f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			gt.TweenProperty(_glowRing, "modulate", glowCol, 0.24f);
		}
	}

	private void UpdateChestChargeProgress(float progress)
	{
		if (_cutsceneFinalized || !IsInstanceValid(this)) return;
		// Frames 1 -> 4 (4 frame khóa rương tụ sáng) chạy đều 20 FPS đúng nhịp V-Sync
		int frame = Mathf.Clamp(1 + Mathf.FloorToInt(progress * 4f), 1, 4);
		if (frame != _lastChestFrame)
		{
			_lastChestFrame = frame;
			SetChestFrame(frame);
		}
	}

	private void UpdateChestOpenProgress(float progress)
	{
		if (_cutsceneFinalized || !IsInstanceValid(this)) return;
		// Frames 5 -> 15 (11 frame mở nắp 100°) chạy đều 20 FPS đúng nhịp V-Sync
		int frame = Mathf.Clamp(5 + Mathf.FloorToInt(progress * 11f), 5, ChestFrameCount - 1);
		if (frame != _lastChestFrame)
		{
			_lastChestFrame = frame;
			SetChestFrame(frame);
		}
		if (!_beamWhiteTriggered && frame >= 5)
		{
			_beamWhiteTriggered = true;
			LaunchWhiteCrackBeam();
			TriggerOpeningImpactFX(_activeCutsceneHighestRarity);
		}
		if (!_beamRarityTriggered && frame >= 7)
		{
			_beamRarityTriggered = true;
			LaunchRaritySkyBeam(_activeCutsceneHighestRarity);
		}
	}

	private void UpdatePullbackProgress(float progress)
	{
		if (_cutsceneFinalized || !IsInstanceValid(this)) return;
		float p = Mathf.Clamp(progress, 0f, 1f);

		// 1. Frame chuyển cảnh nền 0 -> 23 chạy nhanh chuẩn 60 FPS (24 frame / 0.40s = đúng 1 nhịp 60Hz mỗi frame, không bị khựng khi thu nhỏ)
		int bgFrame = Mathf.Clamp(Mathf.FloorToInt(p * BgTransFrameCount), 0, BgTransFrameCount - 1);
		if (bgFrame != _lastTransitionFrame)
		{
			_lastTransitionFrame = bgFrame;
			SetTransitionFrame(bgFrame);
		}

		// 2. Camera zoom out mượt (CameraFocusZoom -> 1.00x) bằng SmoothStep liền mạch
		float smooth = p * p * (3f - 2f * p);
		if (_stageCamera != null)
		{
			float camScale = Mathf.Lerp(_pullbackStartCamScale, 1.0f, smooth);
			_stageCamera.Scale = new Vector2(camScale, camScale);
		}

		// 3. Quy luật phối cảnh 3D chuẩn s(p) = 1 / lerp(1, 1/sEnd, p), cập nhật Position nguyên khối tránh kích layout resize mỗi frame
		if (_chestRig != null)
		{
			float invScale = Mathf.Lerp(1.0f, 1.0f / ChestRigPullbackEndScale, p);
			float rigScale = 1.0f / invScale;
			float depthT = (1.0f - rigScale) / (1.0f - ChestRigPullbackEndScale);
			float rigY = Mathf.Lerp(ChestRigIdleOffsetY, ChestRigPullbackEndOffsetY, depthT);
			_chestRig.Scale = new Vector2(rigScale, rigScale);
			_chestRig.Position = new Vector2(_pullbackRigCenterX, _pullbackRigCenterY + rigY);
		}
	}

	private void OnRollPressed(int count, bool fromHallReward = false)
	{
		if (_isRolling || _isGachaApiBusy || _data == null) return;

		if (_data.GachaTickets < count)
		{
			int missing = count - _data.GachaTickets;
			ShowToast($"Cần thêm {missing} Vé để Quay {count} — hãy đổi Vé tại đây!");
			OpenBuyTicketModal(missing);
			return;
		}

		if (_data.IsOnlineSession && ApiClient.Instance != null)
		{
			_ = ExecuteServerGachaPullAsync(count, fromHallReward);
			return;
		}

		var rewards = _data.TryExecuteGachaRoll(count);
		if (rewards == null || rewards.Count == 0) return;

		StartGachaCutsceneWithRewards(rewards, fromHallReward);
	}

	private async Task ExecuteServerGachaPullAsync(int count, bool fromHallReward)
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		_isGachaApiBusy = true;
		_isRolling = true;
		SetRollButtonsDisabled(true);

		try
		{
			var res = await api.PullGachaAsync(count);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (!res.Success || res.Data == null)
			{
				_isRolling = false;
				SetRollButtonsDisabled(false);
				ShowToast(string.IsNullOrWhiteSpace(res.Message) ? "Không thể mở rương lúc này!" : res.Message);
				if (res.StatusCode == 400)
				{
					_ = SyncGachaStatusFromServerAsync();
				}
				return;
			}

			var rewards = _data.ApplyServerGachaPull(res.Data);
			if (rewards == null || rewards.Count == 0)
			{
				_isRolling = false;
				SetRollButtonsDisabled(false);
				return;
			}

			StartGachaCutsceneWithRewards(rewards, fromHallReward);
		}
		finally
		{
			_isGachaApiBusy = false;
		}
	}

	private void StartGachaCutsceneWithRewards(List<GachaRewardResult> rewards, bool fromHallReward)
	{
		_hasRolledInCurrentView = true;
		GachaRollStarted?.Invoke();
		AudioManager.Instance?.PlaySfx("chest", -10f, 0f);
		GachaRarity highestRarity = GachaRarity.Common;
		foreach (var r in rewards)
		{
			if (r.Rarity > highestRarity) highestRarity = r.Rarity;
		}

		_queuedMilestoneRewards.Clear();
		if (_data != null && _data.LastAutoClaimedMilestones.Count > 0)
		{
			_queuedMilestoneRewards.AddRange(_data.LastAutoClaimedMilestones);
		}

		// Khóa nút ngay và bắt đầu tween ở nhịp khung hình kế tiếp để tách hẳn khung ghi file SaveToDisk(), giúp zoom mượt ngay từ frame đầu
		_isRolling = true;
		SetRollButtonsDisabled(true);
		var tree = GetTree();
		if (tree != null)
		{
			tree.Connect(
				SceneTree.SignalName.ProcessFrame,
				Callable.From(() =>
				{
					if (!IsInstanceValid(this) || !IsInsideTree() || !_isRolling) return;
					PlayCourtyardCutscene(rewards, highestRarity, fromHallReward);
				}),
				(uint)ConnectFlags.OneShot);
		}
		else
		{
			PlayCourtyardCutscene(rewards, highestRarity, fromHallReward);
		}
	}

	private void PlayCourtyardCutscene(List<GachaRewardResult> rewards, GachaRarity highestRarity, bool fromHallReward)
	{
		KillAllCutsceneTweens();
		StopChestIdleAnimation();

		_isRolling = true;
		_isInHallRewardMode = true;
		_cutsceneFinalized = false;
		_lastTransitionFrame = -1;
		_lastChestFrame = -1;
		_lastBeamWhiteFrame = -1;
		_lastBeamRarityFrame = -1;
		_beamWhiteTriggered = false;
		_beamRarityTriggered = false;
		_activeCutsceneRewards = rewards;
		_activeCutsceneHighestRarity = highestRarity;
		_pendingRevealActions.Clear();
		SetRollButtonsDisabled(true);

		if (_courtyardStage != null)
		{
			_courtyardStage.Visible = true;
			_courtyardStage.Modulate = Colors.White;
		}
		if (_hallRewardLayer != null)
		{
			_hallRewardLayer.Visible = true;
			_hallRewardLayer.Modulate = Colors.White;
		}
		if (_skipBtn != null)
		{
			_skipBtn.Visible = true;
			_skipBtn.Modulate = new Color(1f, 1f, 1f, 0f);
		}
		if (_beamWhiteRect != null) _beamWhiteRect.Visible = false;
		if (_beamRarityRect != null) _beamRarityRect.Visible = false;
		if (_screenFlash != null) _screenFlash.Color = new Color(1f, 0.96f, 0.85f, 0f);

		_chestRollTween = CreateTween();

		// === GIAI ĐOẠN 1: Ẩn HUD/Sidebar & camera lướt đồng bộ 1 nhịp duy nhất zoom thẳng tập trung vào tâm rương ===
		SyncStageCameraZoomPivot();
		Color chargeGlow = GetRarityGlowColor(highestRarity);
		if (!fromHallReward)
		{
			if (_hallContentVBox != null) _hallContentVBox.Visible = false;
			if (_hallVignette != null)
			{
				_hallVignette.Visible = true;
				_hallVignette.Modulate = new Color(1f, 1f, 1f, 0f);
			}

			var sidebar = GetActiveSidebar();
			_chestRollTween.SetParallel(true);
			if (_gachaDetailView != null)
			{
				_chestRollTween.TweenProperty(_gachaDetailView, "modulate:a", 0f, 0.22f)
					.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			}
			if (_currenciesHBox != null)
			{
				_chestRollTween.TweenProperty(_currenciesHBox, "modulate:a", 0f, 0.20f)
					.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			}
			if (_topScrim != null) _chestRollTween.TweenProperty(_topScrim, "modulate:a", 0f, 0.22f);
			if (_bottomScrim != null) _chestRollTween.TweenProperty(_bottomScrim, "modulate:a", 0f, 0.22f);
			if (sidebar != null)
			{
				_chestRollTween.TweenProperty(sidebar, "position:x", -360f, 0.30f)
					.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
				_chestRollTween.TweenProperty(sidebar, "modulate:a", 0f, 0.22f);
			}
			if (_stageCamera != null)
			{
				// Cả position:x lẫn scale cùng chung thời lượng & đường cong Cubic.Out để quỹ đạo zoom vào rương hoàn toàn liền mạch
				_chestRollTween.TweenProperty(_stageCamera, "position:x", 0f, 0.52f)
					.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
				_chestRollTween.TweenProperty(_stageCamera, "scale", new Vector2(CameraFocusZoom, CameraFocusZoom), 0.52f)
					.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			}
			if (_hallVignette != null)
			{
				// Tối dịu 4 góc để gom điểm nhìn tập trung vào rương
				_chestRollTween.TweenProperty(_hallVignette, "modulate:a", 0.52f, 0.50f)
					.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			}
			if (_chestRig != null)
			{
				_chestRig.Visible = true;
				_chestRig.Modulate = Colors.White;
				_chestRig.OffsetTop = ChestRigIdleOffsetY;
				_chestRig.OffsetBottom = ChestRigIdleOffsetY;
				_chestRig.Scale = Vector2.One;
			}
			if (_glowRing != null)
			{
				_chestRollTween.TweenProperty(_glowRing, "modulate", new Color(chargeGlow.R, chargeGlow.G, chargeGlow.B, 0.90f), 0.50f);
				_chestRollTween.TweenProperty(_glowRing, "scale", new Vector2(1.24f, 1.24f), 0.50f);
			}
			if (_skipBtn != null)
			{
				_chestRollTween.TweenProperty(_skipBtn, "modulate:a", 1f, 0.20f).SetDelay(0.12f);
			}

			_chestRollTween.Chain().SetParallel(false);
			_chestRollTween.TweenCallback(Callable.From(() =>
			{
				if (_gachaDetailView != null) _gachaDetailView.Visible = false;
				if (_currenciesHBox != null) _currenciesHBox.Visible = false;
				if (_topScrim != null) _topScrim.Visible = false;
				if (_bottomScrim != null) _bottomScrim.Visible = false;
				if (sidebar != null) sidebar.Visible = false;
			}));
		}
		else
		{
			// Mở tiếp trực tiếp từ sảnh thưởng: camera zoom mượt thẳng vào rương trên nền bg_vn_01
			_chestRollTween.SetParallel(true);
			if (_hallContentVBox != null) _chestRollTween.TweenProperty(_hallContentVBox, "modulate:a", 0f, 0.16f);
			if (_hallVignette != null) _chestRollTween.TweenProperty(_hallVignette, "modulate:a", 0.52f, 0.20f);

			_chestRollTween.Chain().SetParallel(false);
			_chestRollTween.TweenCallback(Callable.From(() =>
			{
				if (_hallContentVBox != null) _hallContentVBox.Visible = false;
				if (_courtyardBg != null && _bgCourtyard01 != null) _courtyardBg.Texture = _bgCourtyard01;
				if (_stageCamera != null)
				{
					_stageCamera.OffsetLeft = 0f;
					_stageCamera.OffsetTop = 0f;
					_stageCamera.OffsetRight = 0f;
					_stageCamera.OffsetBottom = 0f;
					SyncStageCameraZoomPivot();
					_stageCamera.Scale = Vector2.One;
				}
				if (_chestRig != null)
				{
					_chestRig.Visible = true;
					_chestRig.OffsetTop = ChestRigIdleOffsetY;
					_chestRig.OffsetBottom = ChestRigIdleOffsetY;
					_chestRig.Scale = Vector2.One;
					_chestRig.Modulate = new Color(1f, 1f, 1f, 0f);
				}
				ResetChestToClosed();
			}));

			_chestRollTween.Chain().SetParallel(true);
			if (_stageCamera != null)
			{
				_chestRollTween.TweenProperty(_stageCamera, "scale", new Vector2(CameraFocusZoom, CameraFocusZoom), 0.42f)
					.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			}
			if (_chestRig != null)
			{
				_chestRollTween.TweenProperty(_chestRig, "modulate:a", 1f, 0.20f);
			}
			if (_glowRing != null)
			{
				_chestRollTween.TweenProperty(_glowRing, "modulate", new Color(chargeGlow.R, chargeGlow.G, chargeGlow.B, 0.90f), 0.38f);
				_chestRollTween.TweenProperty(_glowRing, "scale", new Vector2(1.24f, 1.24f), 0.38f);
			}
			if (_skipBtn != null)
			{
				_chestRollTween.TweenProperty(_skipBtn, "modulate:a", 1f, 0.18f);
			}
			_chestRollTween.Chain().SetParallel(false);
		}

		// === GIAI ĐOẠN 2: Khóa rương tụ sáng êm (frames 1 -> 4, chuẩn 20 FPS, camera giữ khóa ổn định vào tâm rương) ===
		_chestRollTween.TweenMethod(Callable.From<float>(UpdateChestChargeProgress), 0f, 1f, 0.20f);

		// === GIAI ĐOẠN 3: Bật nắp 100° (frames 5 -> 15, chuẩn 20 FPS) + Tia lóe trắng (01) + Cột sáng bậc quà (02 -> 06) ===
		_chestRollTween.TweenMethod(Callable.From<float>(UpdateChestOpenProgress), 0f, 1f, 0.55f);

		// Giữ nhịp ngắn để người chơi cảm nhận trọn cột sáng rực trên miệng rương đang đứng yên trong khung hình
		_chestRollTween.TweenInterval(0.16f);

		// === GIAI ĐOẠN 4: Camera lùi nhanh dứt khoát & thu phối cảnh rương/bệ về sảnh thưởng (24 frame / 0.40s = chuẩn 60.0 FPS) ===
		_chestRollTween.TweenCallback(Callable.From(() =>
		{
			_pullbackStartCamScale = _stageCamera != null ? _stageCamera.Scale.X : CameraFocusZoom;
			Vector2 camSize = _stageCamera != null ? _stageCamera.Size : GetViewportRect().Size;
			if (camSize.X <= 1f || camSize.Y <= 1f) camSize = GetViewportRect().Size;
			_pullbackRigCenterX = camSize.X * 0.5f;
			_pullbackRigCenterY = camSize.Y * 0.5f;
			if (_courtyardBg != null && _bgTransitionAtlas != null)
			{
				_lastTransitionFrame = 0;
				SetTransitionFrame(0);
				_courtyardBg.Texture = _bgTransitionAtlas;
			}
		}));

		_chestRollTween.TweenMethod(Callable.From<float>(UpdatePullbackProgress), 0f, 1f, 0.40f);

		// === GIAI ĐOẠN 5: Đáp sảnh thưởng nét cao bg_vn_02 & bày trực tiếp thẻ quà ===
		_chestRollTween.TweenCallback(Callable.From(FinishCutsceneAndShowHallRewards));
	}

	private void OnSkipCutscenePressed()
	{
		if (!_isRolling || _cutsceneFinalized) return;
		KillAllCutsceneTweens();
		FinishCutsceneAndShowHallRewards();
	}

	private void FinishCutsceneAndShowHallRewards()
	{
		if (_cutsceneFinalized || !IsInstanceValid(this) || !IsInsideTree()) return;
		_cutsceneFinalized = true;
		_isRolling = false;
		SetRollButtonsDisabled(false);

		// Đảm bảo nền dừng chuẩn nét ở sảnh thưởng bg_vn_02 và giữ rương mở + hào quang sáng đứng phía xa trong cổng vòm
		var sidebar = GetActiveSidebar();
		if (sidebar != null) sidebar.Visible = false;
		if (_gachaDetailView != null) _gachaDetailView.Visible = false;
		if (_currenciesHBox != null) _currenciesHBox.Visible = false;
		if (_topScrim != null) _topScrim.Visible = false;
		if (_bottomScrim != null) _bottomScrim.Visible = false;

		if (_stageCamera != null)
		{
			_stageCamera.Scale = Vector2.One;
			_stageCamera.OffsetLeft = 0f;
			_stageCamera.OffsetTop = 0f;
			_stageCamera.OffsetRight = 0f;
			_stageCamera.OffsetBottom = 0f;
		}
		if (_courtyardBg != null && _bgCourtyard02 != null)
		{
			_courtyardBg.Texture = _bgCourtyard02;
		}
		if (_chestRig != null)
		{
			_chestRig.Visible = true;
			_chestRig.Modulate = Colors.White;
			_chestRig.Scale = new Vector2(ChestRigPullbackEndScale, ChestRigPullbackEndScale);
			_chestRig.OffsetTop = ChestRigPullbackEndOffsetY;
			_chestRig.OffsetBottom = ChestRigPullbackEndOffsetY;
		}
		if (_beamWhiteRect != null) _beamWhiteRect.Visible = false;
		if (_screenFlash != null) _screenFlash.Color = new Color(1f, 0.96f, 0.85f, 0f);
		if (_skipBtn != null) _skipBtn.Visible = false;

		var rewards = _activeCutsceneRewards;
		if (rewards == null || rewards.Count == 0)
		{
			CloseHallRewardView();
			return;
		}

		StartOpenChestLingeringEffect(_activeCutsceneHighestRarity);
		ShowRewardsInCourtyardHall(rewards, _activeCutsceneHighestRarity);
	}

	private void ShowRewardsInCourtyardHall(List<GachaRewardResult> rewards, GachaRarity highestRarity)
	{
		if (_hallRewardLayer == null || _hallRewardsGrid == null || _rewardItemScene == null)
		{
			OpenRewardModal(rewards, allowMysteryFlip: true, title: "Phần Quà Mở Rương");
			return;
		}

		AudioManager.Instance?.PlaySfx("reward", -10f, 0f);
		if (_hallTitleLabel != null)
		{
			_hallTitleLabel.Text = highestRarity >= GachaRarity.Epic
				? "Nổ Hũ Rương May Mắn!"
				: "Phần Quà Mở Rương";
			_hallTitleLabel.AddThemeColorOverride("font_color", highestRarity == GachaRarity.Legendary
				? new Color(1.0f, 0.56f, 0.44f, 1f)
				: new Color(1.0f, 0.90f, 0.40f, 1f));
		}

		PopulateRewardCardsIntoGrid(_hallRewardsGrid, rewards, allowMysteryFlip: true, isHallLayout: true);
		UpdateRewardOkButtonText();

		_hallRewardLayer.Visible = true;
		if (_hallVignette != null && !_hallVignette.Visible)
		{
			_hallVignette.Visible = true;
			_hallVignette.Modulate = new Color(1f, 1f, 1f, 0f);
		}
		if (_hallContentVBox != null)
		{
			_hallContentVBox.Visible = true;
			_hallContentVBox.Modulate = new Color(1f, 1f, 1f, 0f);
		}

		_hallFadeTween?.Kill();
		_hallFadeTween = CreateTween().SetParallel(true);
		if (_hallVignette != null)
		{
			_hallFadeTween.TweenProperty(_hallVignette, "modulate:a", 1f, 0.24f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
		if (_hallContentVBox != null)
		{
			_hallFadeTween.TweenProperty(_hallContentVBox, "modulate:a", 1f, 0.28f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
	}

	private void CloseHallRewardView()
	{
		if (_isRolling) return;
		_pendingRevealActions.Clear();
		_isInHallRewardMode = false;
		_isClosingHallReward = true;
		_activeCutsceneRewards = null;
		_hallFadeTween?.Kill();
		_openChestLingerTween?.Kill();
		if (_beamWhiteRect != null) _beamWhiteRect.Visible = false;
		if (_beamRarityRect != null) _beamRarityRect.Visible = false;

		var sidebar = GetActiveSidebar();

		// Trở về sảnh chọn rương bg_vn_01 + hiện lại HUD & sidebar mượt mà
		if (_hallRewardLayer != null) _hallRewardLayer.Visible = false;
		if (_hallVignette != null) _hallVignette.Visible = false;
		if (_hallContentVBox != null) _hallContentVBox.Visible = false;
		if (_skipBtn != null) _skipBtn.Visible = false;

		if (_courtyardBg != null && _bgCourtyard01 != null) _courtyardBg.Texture = _bgCourtyard01;
		if (_chestRig != null)
		{
			_chestRig.Visible = true;
			_chestRig.Scale = new Vector2(0.92f, 0.92f);
			_chestRig.OffsetTop = ChestRigIdleOffsetY;
			_chestRig.OffsetBottom = ChestRigIdleOffsetY;
			_chestRig.Modulate = new Color(1f, 1f, 1f, 0f);
		}
		ResetChestToClosed();

		if (_gachaDetailView != null) { _gachaDetailView.Visible = true; _gachaDetailView.Modulate = new Color(1f, 1f, 1f, 0f); }
		if (_currenciesHBox != null) { _currenciesHBox.Visible = true; _currenciesHBox.Modulate = new Color(1f, 1f, 1f, 0f); }
		if (_topScrim != null) { _topScrim.Visible = true; _topScrim.Modulate = new Color(1f, 1f, 1f, 0f); }
		if (_bottomScrim != null) { _bottomScrim.Visible = true; _bottomScrim.Modulate = new Color(1f, 1f, 1f, 0f); }
		if (sidebar != null)
		{
			sidebar.Visible = true;
			sidebar.Position = new Vector2(-360f, 0f);
			sidebar.Modulate = new Color(1f, 1f, 1f, 0f);
		}

		var backTween = CreateTween().SetParallel(true);
		if (_stageCamera != null)
		{
			_stageCamera.Scale = Vector2.One;
			backTween.TweenProperty(_stageCamera, "position:x", StageIdleShiftX, 0.28f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		}
		if (_chestRig != null)
		{
			backTween.TweenProperty(_chestRig, "scale", Vector2.One, 0.28f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			backTween.TweenProperty(_chestRig, "modulate:a", 1f, 0.22f);
		}
		if (_gachaDetailView != null) backTween.TweenProperty(_gachaDetailView, "modulate:a", 1f, 0.24f);
		if (_currenciesHBox != null) backTween.TweenProperty(_currenciesHBox, "modulate:a", 1f, 0.24f);
		if (_topScrim != null) backTween.TweenProperty(_topScrim, "modulate:a", 1f, 0.24f);
		if (_bottomScrim != null) backTween.TweenProperty(_bottomScrim, "modulate:a", 1f, 0.24f);
		if (sidebar != null)
		{
			backTween.TweenProperty(sidebar, "position:x", 0f, 0.28f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			backTween.TweenProperty(sidebar, "modulate:a", 1f, 0.22f);
		}

		backTween.Chain().TweenCallback(Callable.From(() =>
		{
			_isClosingHallReward = false;
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			StartChestIdleAnimation();
			if (_queuedMilestoneRewards.Count > 0)
			{
				var queued = new List<GachaRewardResult>(_queuedMilestoneRewards);
				_queuedMilestoneRewards.Clear();
				ShowToast("Đã đạt đầy mốc 30 lượt — tự nhận quà & bắt đầu vòng mới!");
				OpenRewardModal(queued, allowMysteryFlip: false, title: "Quà Hoàn Tất Mốc Thưởng");
			}
			else if (_hasRolledInCurrentView)
			{
				_hasRolledInCurrentView = false;
				GachaRewardFlowClosed?.Invoke();
			}
		}));
	}

	private void SetRollButtonsDisabled(bool disabled)
	{
		if (_roll1Btn != null) _roll1Btn.Disabled = disabled;
		if (_roll10Btn != null) _roll10Btn.Disabled = disabled;
		if (_hallRoll1Btn != null) _hallRoll1Btn.Disabled = disabled;
		if (_hallRoll10Btn != null) _hallRoll10Btn.Disabled = disabled;
		if (_modalRoll1Btn != null) _modalRoll1Btn.Disabled = disabled;
		if (_modalRoll10Btn != null) _modalRoll10Btn.Disabled = disabled;
	}

	private void OpenBuyTicketModal(int initialQty)
	{
		if (_buyTicketModal == null) return;
		_buyTicketQty = Mathf.Max(1, initialQty);
		RefreshBuyTicketUI(syncInputText: true);
		AnimateModalOpen(_buyTicketModal, _buyTicketDialog, ref _buyTicketTween);
	}

	private void CloseBuyTicketModal()
	{
		AnimateModalClose(_buyTicketModal, _buyTicketDialog, ref _buyTicketTween);
	}

	private void ChangeTicketQty(int delta)
	{
		long next = (long)_buyTicketQty + delta;
		if (next < 1) next = 1;
		if (next > int.MaxValue) next = int.MaxValue;
		SetTicketQty((int)next);
	}

	private void SetTicketQty(int qty)
	{
		_buyTicketQty = Mathf.Max(1, qty);
		RefreshBuyTicketUI(syncInputText: true);
	}

	private int GetTicketPriceGold() => _data?.EffectiveTicketPriceGold ?? PlayerDataManager.TicketPriceGold;
	private int GetTicketPriceRau() => _data?.EffectiveTicketPriceRau ?? PlayerDataManager.TicketPriceRau;
	private int GetMaxTicketBuyPerRequest() => (_data?.IsOnlineSession ?? false) ? 100 : int.MaxValue;

	private void SetMaxTicketQtyByCurrency(CurrencyType currency)
	{
		if (_data == null)
		{
			SetTicketQty(1);
			return;
		}

		int unitPrice = currency == CurrencyType.Rau ? GetTicketPriceRau() : GetTicketPriceGold();
		int maxAffordable = currency == CurrencyType.Rau
			? _data.Rau / System.Math.Max(1, unitPrice)
			: _data.Coins / System.Math.Max(1, unitPrice);
		int capped = System.Math.Min(maxAffordable, GetMaxTicketBuyPerRequest());

		if (capped <= 0)
		{
			string unit = currency == CurrencyType.Rau ? "Rau" : "Vàng";
			ShowToast($"Chưa đủ {unit} để đổi thêm 1 Vé!");
			return;
		}

		SetTicketQty(capped);
	}

	private void OnBuyTicketQtyTextChanged(string newText)
	{
		if (_buyTicketQtyInput == null) return;

		string digits = "";
		foreach (char c in newText)
		{
			if (char.IsDigit(c)) digits += c;
		}

		if (digits != newText)
		{
			_buyTicketQtyInput.Text = digits;
			_buyTicketQtyInput.CaretColumn = digits.Length;
		}

		if (string.IsNullOrEmpty(digits)) return;

		long maxAllowed = GetMaxTicketBuyPerRequest();
		if (long.TryParse(digits, out long parsed))
		{
			long clampedLong = System.Math.Clamp(parsed, 1L, maxAllowed);
			_buyTicketQty = (int)clampedLong;
			if (clampedLong != parsed)
			{
				_buyTicketQtyInput.Text = _buyTicketQty.ToString();
				_buyTicketQtyInput.CaretColumn = _buyTicketQtyInput.Text.Length;
			}
			RefreshBuyTicketUI(syncInputText: false);
		}
		else
		{
			_buyTicketQty = (int)maxAllowed;
			_buyTicketQtyInput.Text = _buyTicketQty.ToString();
			_buyTicketQtyInput.CaretColumn = _buyTicketQtyInput.Text.Length;
			RefreshBuyTicketUI(syncInputText: false);
		}
	}

	private void CommitTicketQtyInput()
	{
		if (_buyTicketQtyInput == null) return;
		if (!long.TryParse(_buyTicketQtyInput.Text, out long parsed) || parsed < 1)
		{
			SetTicketQty(_buyTicketQty);
			return;
		}
		SetTicketQty((int)System.Math.Min(parsed, GetMaxTicketBuyPerRequest()));
	}

	private void RefreshBuyTicketUI(bool syncInputText = true)
	{
		int goldUnit = GetTicketPriceGold();
		int rauUnit = GetTicketPriceRau();
		int maxPerReq = GetMaxTicketBuyPerRequest();
		if (_buyTicketQty > maxPerReq) _buyTicketQty = maxPerReq;

		long goldCostLong = (long)_buyTicketQty * goldUnit;
		long rauCostLong = (long)_buyTicketQty * rauUnit;
		int maxByGold = _data != null ? System.Math.Min(_data.Coins / System.Math.Max(1, goldUnit), maxPerReq) : 0;
		int maxByRau = _data != null ? System.Math.Min(_data.Rau / System.Math.Max(1, rauUnit), maxPerReq) : 0;

		if (syncInputText && _buyTicketQtyInput != null)
		{
			_buyTicketQtyInput.Text = _buyTicketQty.ToString();
		}
		if (_buyTicketMinusBtn != null) _buyTicketMinusBtn.Disabled = _buyTicketQty <= 1;
		if (_buyTicketPlusBtn != null) _buyTicketPlusBtn.Disabled = _buyTicketQty >= maxPerReq;

		if (_maxByGoldBtn != null)
		{
			_maxByGoldBtn.Text = $"Tối đa Vàng ({maxByGold:N0})";
			_maxByGoldBtn.Disabled = maxByGold <= 0;
		}
		if (_maxByRauBtn != null)
		{
			_maxByRauBtn.Text = $"Tối đa Rau ({maxByRau:N0})";
			_maxByRauBtn.Disabled = maxByRau <= 0;
		}

		if (_buyWithGoldBtn != null)
		{
			_buyWithGoldBtn.Text = $"{goldCostLong:N0} Vàng";
			_buyWithGoldBtn.Disabled = _isGachaApiBusy || _data == null || goldCostLong > _data.Coins;
		}
		if (_buyWithRauBtn != null)
		{
			_buyWithRauBtn.Text = $"{rauCostLong:N0} Rau";
			_buyWithRauBtn.Disabled = _isGachaApiBusy || _data == null || rauCostLong > _data.Rau;
		}
		if (_buyTicketBalanceLabel != null && _data != null)
		{
			_buyTicketBalanceLabel.Text = $"Hiện có: {_data.Coins:N0} Vàng · {_data.Rau:N0} Rau · {_data.GachaTickets:N0} Vé";
		}
	}

	private void ConfirmBuyTickets(CurrencyType currency)
	{
		if (_data == null || _isGachaApiBusy) return;

		int qty = System.Math.Clamp(_buyTicketQty, 1, 100);
		if (currency == CurrencyType.Rau)
		{
			int rauCost = qty * _data.EffectiveTicketPriceRau;
			if (_data.Rau >= rauCost)
			{
				var rauTex = GD.Load<Texture2D>("res://assets/sprites/icons/rau.png");
				MobileUiHelper.ShowConfirmDialog(
					this,
					"Xác nhận đổi Vé",
					$"Dùng {rauCost:N0} Rau Sạch để đổi lấy {qty} Vé Rương May Mắn?",
					"Đổi ngay",
					() => ExecuteBuyTicketsConfirmed(currency, qty),
					cancelText: "Hủy",
					icon: rauTex);
				return;
			}
		}

		ExecuteBuyTicketsConfirmed(currency, qty);
	}

	private void ExecuteBuyTicketsConfirmed(CurrencyType currency, int qty)
	{
		if (_data == null || _isGachaApiBusy) return;

		if (_data.IsOnlineSession && ApiClient.Instance != null)
		{
			_ = BuyGachaTicketsOnlineAsync(currency, qty);
			return;
		}

		if (_data.TryBuyGachaTickets(qty, currency))
		{
			MobileUiHelper.HapticMedium();
			AudioManager.Instance?.PlaySfx("shop", -10f, 0f);
			CloseBuyTicketModal();
			ShowToast($"Đã đổi thành công +{qty} Vé Rương May Mắn!");
		}
		else
		{
			string unit = currency == CurrencyType.Rau ? "Rau" : "Vàng";
			ShowToast($"Không đủ {unit} để đổi {qty} Vé!");
		}
	}

	private async Task BuyGachaTicketsOnlineAsync(CurrencyType currency, int quantity)
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		_isGachaApiBusy = true;
		RefreshBuyTicketUI(syncInputText: false);
		try
		{
			var res = await api.BuyGachaTicketsAsync(currency, quantity);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success && res.Data != null)
			{
				MobileUiHelper.HapticMedium();
				AudioManager.Instance?.PlaySfx("shop", -10f, 0f);
				_data.ApplyServerBuyGachaTickets(res.Data, currency);
				CloseBuyTicketModal();
				ShowToast($"Đã đổi thành công +{quantity} Vé Rương May Mắn!");
			}
			else
			{
				ShowToast(string.IsNullOrWhiteSpace(res.Message) ? "Không thể đổi vé lúc này!" : res.Message);
			}
		}
		finally
		{
			_isGachaApiBusy = false;
			if (IsInstanceValid(this) && IsInsideTree())
			{
				RefreshBuyTicketUI(syncInputText: false);
			}
		}
	}

	private void OpenDropRateModal()
	{
		if (_dropRateModal == null) return;
		AnimateModalOpen(_dropRateModal, _dropRateDialog, ref _dropRateTween);
	}

	private void CloseDropRateModal()
	{
		AnimateModalClose(_dropRateModal, _dropRateDialog, ref _dropRateTween);
	}

	private void OpenRulesModal()
	{
		if (_rulesModal == null) return;
		AnimateModalOpen(_rulesModal, _rulesDialog, ref _rulesTween);
	}

	private void CloseRulesModal()
	{
		AnimateModalClose(_rulesModal, _rulesDialog, ref _rulesTween);
	}

	private void OpenRewardModal(List<GachaRewardResult> rewards, bool allowMysteryFlip = true, string title = "Phần Quà Mở Rương")
	{
		AudioManager.Instance?.PlaySfx("reward", -10f, 0f);
		if (_rewardModal == null || _rewardsGrid == null || _rewardItemScene == null) return;

		if (_rewardTitleLabel != null)
		{
			_rewardTitleLabel.Text = title;
		}

		if (_modalRoll1Btn != null) _modalRoll1Btn.Visible = allowMysteryFlip;
		if (_modalRoll10Btn != null) _modalRoll10Btn.Visible = allowMysteryFlip;

		if (_rewardDialog != null)
		{
			float singleWidth = allowMysteryFlip ? 700f : 480f;
			_rewardDialog.CustomMinimumSize = rewards.Count == 1 ? new Vector2(singleWidth, 450) : new Vector2(980, 660);
		}

		PopulateRewardCardsIntoGrid(_rewardsGrid, rewards, allowMysteryFlip, isHallLayout: false);
		UpdateRewardOkButtonText();
		AnimateModalOpen(_rewardModal, _rewardDialog, ref _rewardTween);
		TriggerCurrencyFlyForGachaRewards(rewards);
	}

	private void TriggerCurrencyFlyForGachaRewards(List<GachaRewardResult> rewards)
	{
		if (rewards == null || !IsInsideTree()) return;
		Vector2 origin = GetViewportRect().Size * 0.5f;
		bool flewGold = false;
		bool flewRau = false;
		foreach (var r in rewards)
		{
			if (r == null) continue;
			if (!flewGold && _coinBar != null && _coinBar.IsVisibleInTree()
				&& ((r.IconPath?.Contains("coin") ?? false) || (r.Name?.Contains("Vàng") ?? false)))
			{
				flewGold = true;
				MobileUiHelper.PlayCurrencyFlyEffect(this, "res://assets/sprites/icons/coin.png", origin, _coinBar.GetIconGlobalCenter(), 7, () => _coinBar?.PlayReceivePulse());
			}
			if (!flewRau && _rauBar != null && _rauBar.IsVisibleInTree()
				&& ((r.IconPath?.Contains("rau") ?? false) || (r.Name?.Contains("Rau") ?? false)))
			{
				flewRau = true;
				MobileUiHelper.PlayCurrencyFlyEffect(this, "res://assets/sprites/icons/rau.png", origin, _rauBar.GetIconGlobalCenter(), 6, () => _rauBar?.PlayReceivePulse());
			}
		}
	}

	private void PopulateRewardCardsIntoGrid(GridContainer targetGrid, List<GachaRewardResult> rewards, bool allowMysteryFlip, bool isHallLayout)
	{
		_pendingRevealActions.Clear();
		foreach (Node child in targetGrid.GetChildren())
		{
			child.QueueFree();
		}

		targetGrid.Columns = rewards.Count == 1 ? 1 : (rewards.Count <= 5 ? rewards.Count : 5);

		Vector2 itemMinSize = isHallLayout
			? (rewards.Count == 1 ? new Vector2(226f, 308f) : new Vector2(182f, 246f))
			: new Vector2(174f, 236f);
		Vector2 frontMinSize = isHallLayout
			? (rewards.Count == 1 ? new Vector2(194f, 264f) : new Vector2(158f, 214f))
			: new Vector2(152f, 206f);

		for (int i = 0; i < rewards.Count; i++)
		{
			var reward = rewards[i];
			var item = _rewardItemScene.Instantiate<PanelContainer>();
			item.CustomMinimumSize = itemMinSize;
			bool isHighTier = reward.Rarity >= GachaRarity.Rare;

			var frontWrap = item.FindChild("FrontWrap", true, false) as Control;
			var frontCard = item.FindChild("FrontCard", true, false) as PanelContainer;
			var cardBack = item.FindChild("CardBack", true, false) as Control;
			var cardArtRect = item.FindChild("CardArtRect", true, false) as TextureRect;
			var flipHitBtn = item.FindChild("FlipHitBtn", true, false) as Button;

			if (frontCard != null)
			{
				frontCard.CustomMinimumSize = frontMinSize;
				ApplyRarityStyle(frontCard, reward.Rarity, isFaceDown: false);
			}

			if (item.FindChild("IconRect", true, false) is TextureRect iconRect)
			{
				iconRect.Texture = LoadIcon(reward.IconPath);
				iconRect.Modulate = reward.IconTint;
				iconRect.CustomMinimumSize = isHallLayout
					? (rewards.Count == 1 ? new Vector2(74f, 74f) : new Vector2(62f, 62f))
					: new Vector2(60f, 60f);
			}
			if (item.FindChild("AmountLabel", true, false) is Label amountLabel)
			{
				amountLabel.Text = reward.AmountText;
				amountLabel.AddThemeFontSizeOverride("font_size", 24);
				amountLabel.AddThemeColorOverride("font_color", GetRarityAccentColor(reward.Rarity));
			}
			// Chỉ hiển thị hình ảnh + số lượng gọn trong thẻ quà; đè tay lên thẻ để xem tên & chi tiết
			if (item.FindChild("NameLabel", true, false) is Label nameLabel)
			{
				nameLabel.Text = reward.Name;
				nameLabel.Visible = false;
			}
			if (item.FindChild("NoteLabel", true, false) is Label noteLabel)
			{
				noteLabel.Text = reward.Note;
				noteLabel.Visible = false;
			}
			if (frontCard != null)
			{
				MobileUiHelper.AttachHoldTooltip(frontCard, $"{reward.Name} ({reward.AmountText})", reward.Note);
			}

			if (allowMysteryFlip)
			{
				if (frontWrap != null) frontWrap.Visible = false;
				if (cardBack != null) cardBack.Visible = true;
				if (cardArtRect != null)
				{
					cardArtRect.Texture = GetStaticCardBackTexture(reward.Rarity);
				}
			}
			else
			{
				if (frontWrap != null) frontWrap.Visible = true;
				if (cardBack != null) cardBack.Visible = false;
			}

			targetGrid.AddChild(item);

			// Hiệu ứng thẻ quà bay mở lần lượt trên nền sảnh thưởng
			item.Modulate = new Color(1f, 1f, 1f, 0f);
			item.Scale = new Vector2(0.72f, 0.72f);
			item.PivotOffset = itemMinSize * 0.5f;
			var pop = item.CreateTween().SetParallel(true);
			float delay = isHallLayout ? (0.08f + i * 0.11f) : (0.18f + i * 0.20f);
			pop.TweenProperty(item, "modulate:a", 1f, 0.28f).SetDelay(delay);
			pop.TweenProperty(item, "scale", Vector2.One, 0.38f).SetDelay(delay)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

			if (allowMysteryFlip)
			{
				Texture2D[] animFrames = GetAnimatedCardBackFrames(reward.Rarity);
				Tween cardAnimTween = null;
				if (isHighTier && animFrames != null && cardArtRect != null)
				{
					int frameIdx = 0;
					cardAnimTween = item.CreateTween().SetLoops();
					cardAnimTween.TweenCallback(Callable.From(() =>
					{
						if (!IsInstanceValid(cardArtRect) || cardBack == null || !cardBack.Visible) return;
						frameIdx = (frameIdx + 1) % animFrames.Length;
						if (animFrames[frameIdx] != null) cardArtRect.Texture = animFrames[frameIdx];
					}));
					cardAnimTween.TweenInterval(0.135f);
				}

				bool flipped = false;
				Action flipAction = null;
				flipAction = () =>
				{
					if (flipped || !IsInstanceValid(item)) return;
					flipped = true;
					if (isHighTier)
					{
						_pendingRevealActions.Remove(flipAction);
						UpdateRewardOkButtonText();
					}
					cardAnimTween?.Kill();
					FlipMysteryRewardCard(item, frontWrap, cardBack, slowDramatic: isHighTier);
				};

				if (isHighTier)
				{
					_pendingRevealActions.Add(flipAction);
				}
				else
				{
					pop.Chain().TweenInterval(0.32f);
					pop.Chain().TweenCallback(Callable.From(flipAction));
				}

				if (flipHitBtn != null)
				{
					flipHitBtn.Pressed += flipAction;
				}
			}
		}
	}

	private void FlipMysteryRewardCard(PanelContainer card, Control frontWrap, Control cardBack, bool slowDramatic = true)
	{
		AudioManager.Instance?.PlaySfx("flip", -10f, 0f);
		card.PivotOffset = card.Size / 2f;
		float baseY = card.Position.Y;
		float outDur = slowDramatic ? 0.36f : 0.24f;
		float inDur = slowDramatic ? 0.44f : 0.28f;
		float liftOffset = slowDramatic ? 24f : 12f;

		var flipOut = card.CreateTween().SetParallel(true);
		flipOut.TweenProperty(card, "scale", new Vector2(0f, 1f), outDur)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		flipOut.TweenProperty(card, "position:y", baseY - liftOffset, outDur)
			.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);

		flipOut.Chain().TweenCallback(Callable.From(() =>
		{
			if (!IsInstanceValid(card)) return;
			if (cardBack != null) cardBack.Visible = false;
			if (frontWrap != null) frontWrap.Visible = true;
			card.Modulate = slowDramatic ? new Color(1.40f, 1.34f, 1.12f, 1f) : new Color(1.16f, 1.16f, 1.12f, 1f);

			var flipIn = card.CreateTween().SetParallel(true);
			flipIn.TweenProperty(card, "scale", Vector2.One, inDur)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			flipIn.TweenProperty(card, "position:y", baseY, inDur)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.InOut);
			flipIn.TweenProperty(card, "modulate", Colors.White, slowDramatic ? 0.55f : 0.32f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}));
	}

	private async void RevealAllPendingCards()
	{
		var snapshot = new List<Action>(_pendingRevealActions);
		for (int i = 0; i < snapshot.Count; i++)
		{
			snapshot[i]?.Invoke();
			if (i < snapshot.Count - 1 && IsInsideTree())
			{
				await ToSignal(GetTree().CreateTimer(0.22f), SceneTreeTimer.SignalName.Timeout);
				if (!IsInstanceValid(this) || !IsInsideTree()) return;
			}
		}
	}

	private void OnHallOkPressed()
	{
		if (_isRolling) return;
		if (_pendingRevealActions.Count > 0)
		{
			RevealAllPendingCards();
			return;
		}
		CloseHallRewardView();
	}

	private void OnHallRollAgainPressed(int count)
	{
		if (_isRolling || _data == null) return;

		if (_data.GachaTickets < count)
		{
			int missing = count - _data.GachaTickets;
			ShowToast($"Cần thêm {missing} Vé để Quay {count} — hãy đổi Vé tại đây!");
			OpenBuyTicketModal(missing);
			return;
		}

		_pendingRevealActions.Clear();
		if (_queuedMilestoneRewards.Count > 0)
		{
			_queuedMilestoneRewards.Clear();
			ShowToast("Đã tự động cộng quà mốc 30 lượt vào túi đồ!");
		}

		OnRollPressed(count, fromHallReward: true);
	}

	private void OnRewardOkPressed()
	{
		if (_pendingRevealActions.Count > 0)
		{
			RevealAllPendingCards();
			return;
		}

		CloseRewardModal();
	}

	private void OnModalRollAgainPressed(int count)
	{
		if (_isRolling || _data == null) return;

		_pendingRevealActions.Clear();
		if (_queuedMilestoneRewards.Count > 0)
		{
			_queuedMilestoneRewards.Clear();
			ShowToast("Đã tự động cộng quà mốc 30 lượt vào túi đồ!");
		}

		_rewardTween?.Kill();
		if (_rewardModal != null) _rewardModal.Visible = false;

		if (_data.GachaTickets < count)
		{
			ResetChestToClosed();
			StartChestIdleAnimation();
			int missing = count - _data.GachaTickets;
			ShowToast($"Cần thêm {missing} Vé để Quay {count} — hãy đổi Vé tại đây!");
			OpenBuyTicketModal(missing);
			return;
		}

		OnRollPressed(count, fromHallReward: false);
	}

	private void UpdateRewardOkButtonText()
	{
		bool hasPending = _pendingRevealActions.Count > 0;
		string label = hasPending ? "Lật tất cả" : "Nhận Quà";
		if (_rewardOkBtn != null) _rewardOkBtn.Text = label;
		if (_hallOkBtn != null) _hallOkBtn.Text = label;
		if (_hallHintLabel != null)
		{
			_hallHintLabel.Text = hasPending
				? "Bấm vào thẻ phát sáng để lật mở quà hiếm!"
				: "Nhận quà hoặc mở thêm rương tiếp!";
		}
	}

	private void CloseRewardModal()
	{
		_pendingRevealActions.Clear();
		if (_queuedMilestoneRewards.Count > 0)
		{
			var queued = new List<GachaRewardResult>(_queuedMilestoneRewards);
			_queuedMilestoneRewards.Clear();
			ShowToast("Đã đạt đầy mốc 30 lượt — tự nhận quà & bắt đầu vòng mới!");
			OpenRewardModal(queued, allowMysteryFlip: false, title: "Quà Hoàn Tất Mốc Thưởng");
			return;
		}

		AnimateModalClose(_rewardModal, _rewardDialog, ref _rewardTween);
		ResetChestToClosed();
		StartChestIdleAnimation();
		if (_hasRolledInCurrentView)
		{
			_hasRolledInCurrentView = false;
			GachaRewardFlowClosed?.Invoke();
		}
	}

	private Texture2D GetStaticCardBackTexture(GachaRarity rarity) => rarity switch
	{
		GachaRarity.Legendary => _redCardFrames[0],
		GachaRarity.Epic => _goldCardFrames[0],
		GachaRarity.Rare => _purpleCardFrames[0],
		GachaRarity.Uncommon => _blueCardTex,
		_ => _greenCardTex
	};

	private Texture2D[] GetAnimatedCardBackFrames(GachaRarity rarity) => rarity switch
	{
		GachaRarity.Legendary => _redCardFrames,
		GachaRarity.Epic => _goldCardFrames,
		GachaRarity.Rare => _purpleCardFrames,
		_ => null
	};

	private void ApplyRarityStyle(PanelContainer card, GachaRarity rarity, bool isFaceDown = false)
	{
		if (isFaceDown)
		{
			card.AddThemeStyleboxOverride("panel", _emptyCardStyle);
			return;
		}

		card.RemoveThemeStyleboxOverride("panel");
		if (card.GetThemeStylebox("panel") is not StyleBoxFlat baseStyle) return;
		var copy = (StyleBoxFlat)baseStyle.Duplicate();
		copy.BorderColor = GetRarityAccentColor(rarity);
		int width = rarity >= GachaRarity.Epic ? 3 : 2;
		copy.BorderWidthLeft = width;
		copy.BorderWidthTop = width;
		copy.BorderWidthRight = width;
		copy.BorderWidthBottom = width;
		card.AddThemeStyleboxOverride("panel", copy);
	}

	private static Color GetRarityAccentColor(GachaRarity rarity) => rarity switch
	{
		GachaRarity.Legendary => new Color(1f, 0.34f, 0.28f, 1f),  // Đỏ siêu cao cấp
		GachaRarity.Epic => new Color(1f, 0.84f, 0.22f, 1f),       // Vàng cao cấp
		GachaRarity.Rare => new Color(0.82f, 0.46f, 1f, 1f),       // Tím trung cấp
		GachaRarity.Uncommon => new Color(0.32f, 0.72f, 1f, 1f),   // Xanh dương sơ cấp
		_ => new Color(0.38f, 0.88f, 0.48f, 1f)                    // Xanh lá thường
	};

	private Texture2D LoadIcon(string path)
	{
		if (string.IsNullOrEmpty(path)) return null;
		if (path.StartsWith(RemoteAssetCache.RemotePrefix, StringComparison.Ordinal))
			return RemoteAssetCache.LoadTexture(path);
		if (_iconCache.TryGetValue(path, out var cached)) return cached;
		var loaded = RemoteAssetCache.LoadTexture(path);
		if (loaded != null) _iconCache[path] = loaded;
		return loaded;
	}

	private static void ConfigureModalOutsideClick(Control modalRoot, Control backdrop, Control dialogBox, Action onDismiss)
	{
		if (modalRoot == null) return;
		var center = modalRoot.GetNodeOrNull<Control>("Center");
		if (center != null) center.MouseFilter = MouseFilterEnum.Ignore;
		if (dialogBox != null) dialogBox.MouseFilter = MouseFilterEnum.Stop;

		if (backdrop == null) return;
		backdrop.MouseFilter = MouseFilterEnum.Stop;
		backdrop.GuiInput += (InputEvent @event) =>
		{
			bool isLeftClick = @event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left;
			bool isTouch = @event is InputEventScreenTouch st && st.Pressed;
			if (isLeftClick || isTouch)
			{
				backdrop.AcceptEvent();
				if (MobileUiHelper.WasKeyboardDismissedThisFrame) return;
				onDismiss?.Invoke();
			}
		};
	}

	private void AnimateModalOpen(Control modalRoot, Control dialogBox, ref Tween activeTween)
	{
		if (modalRoot == null) return;
		activeTween?.Kill();
		modalRoot.Visible = true;
		modalRoot.Modulate = new Color(1f, 1f, 1f, 0f);

		var tween = modalRoot.CreateTween().SetParallel(true);
		tween.TweenProperty(modalRoot, "modulate:a", 1f, 0.16f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

		if (dialogBox != null)
		{
			if (!_modalBaseScales.TryGetValue(dialogBox, out var baseScale))
			{
				baseScale = dialogBox.Scale == Vector2.Zero ? Vector2.One : dialogBox.Scale;
				_modalBaseScales[dialogBox] = baseScale;
			}
			dialogBox.PivotOffset = dialogBox.Size / 2f;
			dialogBox.Scale = baseScale * 0.88f;
			tween.TweenProperty(dialogBox, "scale", baseScale, 0.22f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		}
		activeTween = tween;
	}

	private void AnimateModalClose(Control modalRoot, Control dialogBox, ref Tween activeTween)
	{
		if (modalRoot == null || !modalRoot.Visible) return;
		activeTween?.Kill();

		var tween = modalRoot.CreateTween().SetParallel(true);
		tween.TweenProperty(modalRoot, "modulate:a", 0f, 0.14f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);

		if (dialogBox != null)
		{
			if (!_modalBaseScales.TryGetValue(dialogBox, out var baseScale))
			{
				baseScale = Vector2.One;
				_modalBaseScales[dialogBox] = baseScale;
			}
			dialogBox.PivotOffset = dialogBox.Size / 2f;
			tween.TweenProperty(dialogBox, "scale", baseScale * 0.90f, 0.14f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		}

		tween.Chain().TweenCallback(Callable.From(() => modalRoot.Visible = false));
		activeTween = tween;
	}

	private void ShowToast(string message)
	{
		if (_toastBanner != null) _toastBanner.Visible = false;
		MobileUiHelper.ShowCenterToast(this, message);
	}
}
