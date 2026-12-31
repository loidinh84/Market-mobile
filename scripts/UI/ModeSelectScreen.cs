using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Màn hình Chọn Loại Đấu / Chế Độ (1v1, 2v2) / Bản Đồ và Tùy chỉnh Đấu Máy / Custom.
/// </summary>
public partial class ModeSelectScreen : Control
{
	[Signal]
	public delegate void SelectionConfirmedEventHandler();

	[Signal]
	public delegate void ClosedEventHandler();

	[Signal]
	public delegate void JoinRoomRequestedEventHandler();

	[Signal]
	public delegate void EnterRoomRequestedEventHandler();

	[Signal]
	public delegate void JoinRoomByCodeRequestedEventHandler(string roomCode);

	private const float ActiveTabWidth = 358f;
	private const float InactiveTabWidth = 345f;
	private const double InviteCooldownSeconds = 5.0;

	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/Nunito-ExtraBold.ttf");
	private static readonly Texture2D TexTabNormal = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/tab_normal.png");
	private static readonly Texture2D TexTabRank = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/tab_ranked.png");
	private static readonly Texture2D TexTabBot = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/tab_ai.png");
	private static readonly Texture2D TexTabCustom = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/tab_custom.png");
	private static readonly Texture2D TexTabLocked = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/tab_locked.png");
	private static readonly Texture2D TexMode1v1Active = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_1v1.png");
	private static readonly Texture2D TexMode2v2Active = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_2v2.png");
	private static readonly Texture2D TexModeInactive = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_inactive.png");
	private static readonly Texture2D TexLockedIcon = GD.Load<Texture2D>("res://assets/sprites/icons/locked.png");
	private static readonly Texture2D TexMapLockIcon = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/icons/icon_slot_lock.png");
	private static readonly Texture2D TexFriendAvatar = GD.Load<Texture2D>("res://assets/sprites/icons/avatar_character.png");
	private static readonly Texture2D TexModalTabActive = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_modal_tab_active.png");
	private static readonly Texture2D TexModalTabInactive = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_modal_tab_inactive.png");
	private static readonly Texture2D TexMapFrameNormal = GD.Load<Texture2D>("res://assets/sprites/ui/frames/frame_map_normal_9patch.png");
	private static readonly Texture2D TexMapFrameSelected = GD.Load<Texture2D>("res://assets/sprites/ui/frames/frame_map_selected_9patch.png");
	private static readonly Texture2D TexIconCoin = GD.Load<Texture2D>("res://assets/sprites/icons/coin.png");
	private static readonly Texture2D TexIconRau = GD.Load<Texture2D>("res://assets/sprites/icons/rau.png");
	private static readonly Texture2D TexIconTicket = GD.Load<Texture2D>("res://assets/sprites/icons/ticket.png");
	private static readonly Texture2D TexBtnSeasonMedal = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_season_rewards.png");
	private static readonly Shader ShaderShineSweep = GD.Load<Shader>("res://assets/shaders/ui_shine_sweep.gdshader");
	private static ShaderMaterial _lockedMapGrayMat;

	private static ShaderMaterial GetLockedMapGrayMaterial()
	{
		if (_lockedMapGrayMat != null) return _lockedMapGrayMat;
		var shader = new Shader
		{
			Code = """
shader_type canvas_item;
void fragment() {
	vec4 tex = texture(TEXTURE, UV);
	float lum = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
	float muted = mix(0.42, lum, 0.52) * 0.94;
	float bottomMask = smoothstep(0.68, 0.78, UV.y);
	muted = mix(muted, lum * 0.88, bottomMask);
	vec3 gray = vec3(muted * 1.01, muted, muted * 0.98);
	COLOR = vec4(gray, COLOR.a);
}
"""
		};
		_lockedMapGrayMat = new ShaderMaterial { Shader = shader };
		return _lockedMapGrayMat;
	}

	private PlayerDataManager _data;

	private ColorRect _bgBaseColorRect;
	private ShaderMaterial _bgWallpaperMat;
	private ShaderMaterial _tabRankedShineMat;
	private ShaderMaterial _rankCardShineMat;
	private ShaderMaterial _rewardBtnShineMat;
	private BaseButton _backBtn;
	private Button _rulesBtn;

	// Left PlayType ribbon tabs
	private TextureButton _tabNormal;
	private TextureButton _tabRanked;
	private TextureRect _rankLockIcon;
	private Label _rankReqLabel;
	private TextureButton _tabBot;
	private TextureButton _tabCustom;

	// Right Section: Team size & Rank Info Card
	private Control _teamSection;
	private TextureButton _btn1vs1;
	private TextureButton _btn2vs2;
	private Control _team2v2LockBadge;
	private Control _rankInfoCard;
	private NinePatchRect _rankCardFrameBg;
	private Control _rankEmblemWrap;
	private TextureRect _rankHalo;
	private TextureRect _rankEmblemIcon;
	private Control _rankTopLine;
	private Label _rankNameLabel;
	private Label _rankSeasonLabel;
	private Control _rankRpBlock;
	private Label _rankRpValueLabel;
	private Label _rankRpNextLabel;
	private ProgressBar _rankRpBar;
	private Control _rankStatsLine;
	private TextureRect _rankHighestIcon;
	private Label _rankHighestLabel;
	private Label _rankWinRateLabel;
	private Control _rankRewardCol;
	private TextureButton _seasonRewardBtn;
	private Control _seasonRewardBadge;
	private Label _seasonRewardBadgeLabel;

	// Right Section: Maps
	private Control _mapSection;
	private ScrollContainer _mapsScroll;
	private GridContainer _mapsGrid;

	// Dynamic context options
	private Control _botOptionsRow;
	private TextureButton[] _botDiffBtns;
	private Control _customOptionsPanel;

	// Custom Row 1: Ghế người xem (tối đa 4) + Mời bạn + Toggles
	private Button[] _specBtns;
	private Button _inviteFriendsBtn;
	private Button _consumableToggleBtn;
	private Button _privacyToggleBtn;

	// Custom Row 2: Thời gian
	private Button[] _timeBtns;
	private LineEdit _timeInput;

	// Custom Row 3: Củ cải Đỏ
	private Button[] _redRadishBtns;
	private LineEdit _redInput;

	// Custom Row 4: Củ cải Trắng
	private Button[] _whiteRadishBtns;
	private LineEdit _whiteInput;

	// Footer
	private Button _confirmBtn;
	private PanelContainer _roomCodeBar;
	private LineEdit _roomCodeInput;

	// Rules Modal (góc trên phải, có 4 tab bên trong)
	private Control _rulesModal;
	private Control _rulesBackdrop;
	private Control _rulesDialogBox;
	private Button _rulesCloseBtn;
	private Button _rulesOkBtn;
	private Button[] _rulesTabBtns;
	private Label _rulesBodyTitle;
	private Label _rulesBodyLabel;

	// Invite Friends Modal (trong Custom)
	private Control _inviteModal;
	private Control _inviteBackdrop;
	private Control _inviteDialogBox;
	private Button _inviteCloseBtn;
	private Button _inviteDoneBtn;
	private Label _inviteRoomSummaryLabel;
	private ScrollContainer _inviteScroll;
	private VBoxContainer _inviteListVBox;

	// Season Rewards Modal (trong Xếp hạng)
	private Control _seasonRewardModal;
	private Control _seasonRewardBackdrop;
	private Control _seasonRewardDialogBox;
	private Button _seasonRewardCloseBtn;
	private TextureRect _seasonRewardSummaryIcon;
	private Label _seasonRewardSummaryLabel;
	private Label _seasonRewardCountdownLabel;
	private ScrollContainer _seasonRewardScroll;
	private VBoxContainer _seasonRewardListVBox;
	private Button _seasonRewardClaimAllBtn;
	private Button _seasonRewardOkBtn;

	// Right-edge Toast Notification
	private PanelContainer _toastBanner;
	private Label _toastLabel;

	private PlayMatchType _draftPlayType = PlayMatchType.Normal;
	private TeamMode _draftTeamMode = TeamMode.Solo1v1;
	private string _draftMapId = GameCatalog.Default1v1MapId;
	private TeamMode? _lastMapsGridTeamMode;
	private BotDifficulty _draftBotDiff = BotDifficulty.Easy;
	private int _draftSpectators = 2;
	private int _draftMinutes = 5;
	private int _draftRedRadish = 0;   // -1 = Không giới hạn
	private int _draftWhiteRadish = 0; // -1 = Không giới hạn
	private bool _draftAllowConsumables = true;
	private bool _draftIsPrivate = false;

	private bool _editingTimeCustom = false;
	private bool _editingRedCustom = false;
	private bool _editingWhiteCustom = false;
	private bool _suppressInputSignal = false;

	private sealed class InviteRowUi
	{
		public FriendMeta Friend { get; init; }
		public Button ActionBtn { get; init; }
		public Label SubLbl { get; init; }
		public int LastSecShown { get; set; } = -1;
	}

	private readonly Dictionary<string, Texture2D> _mapTexCache = new();
	private readonly Dictionary<string, Texture2D> _rankTexCache = new();
	private readonly HashSet<string> _invitedFriendIds = new();
	private readonly Dictionary<string, double> _inviteCooldownEndSec = new();
	private readonly Dictionary<string, InviteRowUi> _inviteRowMap = new();
	private List<FriendMeta> _onlineInviteFriends = new();
	private string _pendingOnlineInviteFriendId = string.Empty;
	private string _pendingOnlineInviteFriendName = string.Empty;
	private Tween _rankCardTween;
	private Tween _bgTransitionTween;
	private Tween _rewardBadgePulseTween;
	private Tween _modalTween;
	private Tween _rulesTween;
	private Tween _inviteTween;
	private Tween _seasonRewardTween;
	private Tween _toastTween;
	private bool _isOverlayMode = false;
	private PlayMatchType _lastBgPlayType = PlayMatchType.Normal;
	private Vector2 _bgManualOffset = Vector2.Zero;
	private double _haloAnimTime = 0.0;
	private Color _currentRankAccent = new(0.45f, 0.96f, 0.72f, 1f);

	private StyleBoxFlat _rewardRowNormalStyle;
	private StyleBoxFlat _rewardRowCurrentStyle;
	private StyleBoxFlat _rewardRowClaimedStyle;
	private StyleBoxFlat _rewardRowLockedStyle;
	private StyleBoxFlat _rewardChipStyle;
	private StyleBoxFlat _rewardBtnClaimStyle;
	private StyleBoxFlat _rewardBtnDoneStyle;
	private StyleBoxFlat _rewardBtnLockedStyle;
	private StyleBoxFlat _rpBarFillStyle;

	private StyleBoxFlat _pillActive;
	private StyleBoxFlat _pillInactive;
	private StyleBoxFlat _pillToggleOn;
	private StyleBoxFlat _pillToggleOff;
	private StyleBoxFlat _inviteBtnStyle;
	private StyleBoxFlat _inviteWaitingStyle;
	private StyleBoxFlat _inviteResendStyle;
	private StyleBoxFlat _avatarFrameStyle;
	private StyleBoxFlat _friendCardStyle;
	private StyleBox _rulesTabActive;
	private StyleBox _rulesTabInactive;
	private StyleBoxFlat _inputActiveStyle;
	private StyleBoxFlat _inputInactiveStyle;

	public override void _Ready()
	{
		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");

		_bgBaseColorRect = GetNodeOrNull<ColorRect>("Background");
		var bgWallpaper = GetNodeOrNull<TextureRect>("Background/Wallpaper");
		if (bgWallpaper?.Material is ShaderMaterial origBgMat)
		{
			_bgWallpaperMat = (ShaderMaterial)origBgMat.Duplicate();
			bgWallpaper.Material = _bgWallpaperMat;
		}

		_backBtn = GetNodeOrNull<BaseButton>("SafeMargin/RootVBox/HeaderRow/BackBtn");
		_rulesBtn = GetNodeOrNull<Button>("SafeMargin/RootVBox/HeaderRow/RulesBtn");

		// Nút BXH Mùa trên thanh tiêu đề đồng bộ hoàn toàn phong cách phẳng gọn gàng với nút ? Thể lệ kế bên,
		// dùng đúng huy hiệu cúp vàng btn_season_rewards.png (không kéo méo hình chữ nhật)
		var headerRow = GetNodeOrNull<HBoxContainer>("SafeMargin/RootVBox/HeaderRow");
		if (headerRow != null && _rulesBtn != null)
		{
			var lbBtn = new Button
			{
				Name = "HeaderLeaderboardBtn",
				Flat = true,
				CustomMinimumSize = new Vector2(174, 58),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			var empty = new StyleBoxEmpty();
			lbBtn.AddThemeStyleboxOverride("normal", empty);
			lbBtn.AddThemeStyleboxOverride("hover", empty);
			lbBtn.AddThemeStyleboxOverride("pressed", empty);
			lbBtn.AddThemeStyleboxOverride("focus", empty);

			var content = new HBoxContainer
			{
				Alignment = BoxContainer.AlignmentMode.Center,
				MouseFilter = MouseFilterEnum.Ignore
			};
			content.SetAnchorsPreset(LayoutPreset.FullRect);
			content.AddThemeConstantOverride("separation", 9);
			lbBtn.AddChild(content);

			if (TexBtnSeasonMedal != null)
			{
				content.AddChild(new TextureRect
				{
					Texture = TexBtnSeasonMedal,
					CustomMinimumSize = new Vector2(40, 40),
					SizeFlagsVertical = SizeFlags.ShrinkCenter,
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
					MouseFilter = MouseFilterEnum.Ignore
				});
			}

			var lbl = new Label
			{
				Text = "BXH Mùa",
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = MouseFilterEnum.Ignore
			};
			if (OrcishFont != null) lbl.AddThemeFontOverride("font", OrcishFont);
			lbl.AddThemeFontSizeOverride("font_size", 28);
			lbl.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.82f, 0.96f));
			lbl.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.03f, 0.16f, 0.92f));
			lbl.AddThemeConstantOverride("outline_size", 4);
			content.AddChild(lbl);

			lbBtn.Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				OpenSeasonRewardModal();
			};
			headerRow.AddChild(lbBtn);
			headerRow.MoveChild(lbBtn, _rulesBtn.GetIndex());
		}

		_tabNormal = GetNodeOrNull<TextureButton>("SafeMargin/RootVBox/MainSplit/LeftCol/TabNormal");
		_tabRanked = GetNodeOrNull<TextureButton>("SafeMargin/RootVBox/MainSplit/LeftCol/RankGroup/TabRanked");
		_rankLockIcon = GetNodeOrNull<TextureRect>("SafeMargin/RootVBox/MainSplit/LeftCol/RankGroup/TabRanked/LockIcon");
		_rankReqLabel = GetNodeOrNull<Label>("SafeMargin/RootVBox/MainSplit/LeftCol/RankGroup/RankReqLabel");
		_tabBot = GetNodeOrNull<TextureButton>("SafeMargin/RootVBox/MainSplit/LeftCol/TabBot");
		_tabCustom = GetNodeOrNull<TextureButton>("SafeMargin/RootVBox/MainSplit/LeftCol/TabCustom");

		_teamSection = GetNodeOrNull<Control>("SafeMargin/RootVBox/MainSplit/RightCol/TeamSection");
		_btn1vs1 = GetNodeOrNull<TextureButton>("SafeMargin/RootVBox/MainSplit/RightCol/TeamSection/LeftModeBox/TeamRow/Btn1vs1");
		_btn2vs2 = GetNodeOrNull<TextureButton>("SafeMargin/RootVBox/MainSplit/RightCol/TeamSection/LeftModeBox/TeamRow/Btn2vs2");
		EnsureTeam2v2LockBadge();

		const string rankCardRoot = "SafeMargin/RootVBox/MainSplit/RightCol/TeamSection/RankInfoCard";
		_rankInfoCard = GetNodeOrNull<Control>(rankCardRoot);
		_rankCardFrameBg = GetNodeOrNull<NinePatchRect>($"{rankCardRoot}/FrameBg");
		_rankEmblemWrap = GetNodeOrNull<Control>($"{rankCardRoot}/ContentMargin/Row/EmblemWrap");
		_rankHalo = GetNodeOrNull<TextureRect>($"{rankCardRoot}/ContentMargin/Row/EmblemWrap/RankHalo");
		_rankEmblemIcon = GetNodeOrNull<TextureRect>($"{rankCardRoot}/ContentMargin/Row/EmblemWrap/RankIcon");
		_rankTopLine = GetNodeOrNull<Control>($"{rankCardRoot}/ContentMargin/Row/InfoVBox/TopLine");
		_rankNameLabel = GetNodeOrNull<Label>($"{rankCardRoot}/ContentMargin/Row/InfoVBox/TopLine/RankNameLabel");
		_rankSeasonLabel = GetNodeOrNull<Label>($"{rankCardRoot}/ContentMargin/Row/InfoVBox/TopLine/SeasonLabel");
		_rankRpBlock = GetNodeOrNull<Control>($"{rankCardRoot}/ContentMargin/Row/InfoVBox/RpBlock");
		_rankRpValueLabel = GetNodeOrNull<Label>($"{rankCardRoot}/ContentMargin/Row/InfoVBox/RpBlock/RpTextRow/RpValueLabel");
		_rankRpNextLabel = GetNodeOrNull<Label>($"{rankCardRoot}/ContentMargin/Row/InfoVBox/RpBlock/RpTextRow/RpNextLabel");
		_rankRpBar = GetNodeOrNull<ProgressBar>($"{rankCardRoot}/ContentMargin/Row/InfoVBox/RpBlock/RpBar");
		_rankStatsLine = GetNodeOrNull<Control>($"{rankCardRoot}/ContentMargin/Row/InfoVBox/StatsLine");
		_rankHighestIcon = GetNodeOrNull<TextureRect>($"{rankCardRoot}/ContentMargin/Row/InfoVBox/StatsLine/HighestWrap/HighestIcon");
		_rankHighestLabel = GetNodeOrNull<Label>($"{rankCardRoot}/ContentMargin/Row/InfoVBox/StatsLine/HighestWrap/HighestLabel");
		_rankWinRateLabel = GetNodeOrNull<Label>($"{rankCardRoot}/ContentMargin/Row/InfoVBox/StatsLine/WinRateWrap/WinRateLabel");
		_rankRewardCol = GetNodeOrNull<Control>($"{rankCardRoot}/ContentMargin/Row/RewardCol");
		_seasonRewardBtn = GetNodeOrNull<TextureButton>($"{rankCardRoot}/ContentMargin/Row/RewardCol/SeasonRewardBtn");
		_seasonRewardBadge = GetNodeOrNull<Control>($"{rankCardRoot}/ContentMargin/Row/RewardCol/SeasonRewardBtn/NotifBadge");
		_seasonRewardBadgeLabel = GetNodeOrNull<Label>($"{rankCardRoot}/ContentMargin/Row/RewardCol/SeasonRewardBtn/NotifBadge/CountLabel");

		_mapSection = GetNodeOrNull<Control>("SafeMargin/RootVBox/MainSplit/RightCol/MapSection");
		_mapsScroll = GetNodeOrNull<ScrollContainer>("SafeMargin/RootVBox/MainSplit/RightCol/MapSection/MapsPanel/Margin/MapsScroll");
		_mapsGrid = GetNodeOrNull<GridContainer>("SafeMargin/RootVBox/MainSplit/RightCol/MapSection/MapsPanel/Margin/MapsScroll/ContentMargin/MapsGrid");

		_botOptionsRow = GetNodeOrNull<Control>("SafeMargin/RootVBox/MainSplit/RightCol/DynamicArea/BotOptionsRow");
		_botDiffBtns = new[]
		{
			GetNodeOrNull<TextureButton>("SafeMargin/RootVBox/MainSplit/RightCol/DynamicArea/BotOptionsRow/BtnBotEasy"),
			GetNodeOrNull<TextureButton>("SafeMargin/RootVBox/MainSplit/RightCol/DynamicArea/BotOptionsRow/BtnBotMedium"),
			GetNodeOrNull<TextureButton>("SafeMargin/RootVBox/MainSplit/RightCol/DynamicArea/BotOptionsRow/BtnBotHard")
		};

		const string customRoot = "SafeMargin/RootVBox/MainSplit/RightCol/DynamicArea/CustomOptionsPanel/Margin/VBox";
		_customOptionsPanel = GetNodeOrNull<Control>("SafeMargin/RootVBox/MainSplit/RightCol/DynamicArea/CustomOptionsPanel");

		_specBtns = new[]
		{
			GetNodeOrNull<Button>($"{customRoot}/Row1/SpecGroup/BtnSpec0"),
			GetNodeOrNull<Button>($"{customRoot}/Row1/SpecGroup/BtnSpec2"),
			GetNodeOrNull<Button>($"{customRoot}/Row1/SpecGroup/BtnSpec4")
		};
		_inviteFriendsBtn = GetNodeOrNull<Button>($"{customRoot}/Row1/BtnInviteFriends");
		_consumableToggleBtn = GetNodeOrNull<Button>($"{customRoot}/Row1/BtnConsumableToggle");
		_privacyToggleBtn = GetNodeOrNull<Button>($"{customRoot}/Row1/BtnPrivacyToggle");

		_timeBtns = new[]
		{
			GetNodeOrNull<Button>($"{customRoot}/Row2/TimeGroup/BtnTime3"),
			GetNodeOrNull<Button>($"{customRoot}/Row2/TimeGroup/BtnTime5"),
			GetNodeOrNull<Button>($"{customRoot}/Row2/TimeGroup/BtnTime7"),
			GetNodeOrNull<Button>($"{customRoot}/Row2/TimeGroup/BtnTimeUnlimited")
		};
		_timeInput = GetNodeOrNull<LineEdit>($"{customRoot}/Row2/TimeGroup/TimeInput");

		_redRadishBtns = new[]
		{
			GetNodeOrNull<Button>($"{customRoot}/Row3/RedGroup/BtnRed0"),
			GetNodeOrNull<Button>($"{customRoot}/Row3/RedGroup/BtnRed3"),
			GetNodeOrNull<Button>($"{customRoot}/Row3/RedGroup/BtnRed6"),
			GetNodeOrNull<Button>($"{customRoot}/Row3/RedGroup/BtnRedUnlimited")
		};
		_redInput = GetNodeOrNull<LineEdit>($"{customRoot}/Row3/RedGroup/RedInput");

		_whiteRadishBtns = new[]
		{
			GetNodeOrNull<Button>($"{customRoot}/Row4/WhiteGroup/BtnWhite0"),
			GetNodeOrNull<Button>($"{customRoot}/Row4/WhiteGroup/BtnWhite2"),
			GetNodeOrNull<Button>($"{customRoot}/Row4/WhiteGroup/BtnWhite4"),
			GetNodeOrNull<Button>($"{customRoot}/Row4/WhiteGroup/BtnWhiteUnlimited")
		};
		_whiteInput = GetNodeOrNull<LineEdit>($"{customRoot}/Row4/WhiteGroup/WhiteInput");

		_confirmBtn = GetNodeOrNull<Button>("SafeMargin/RootVBox/FooterRow/ConfirmBtn");
		BuildFooterRoomCodeBar();

		var safeMargin = GetNodeOrNull<MarginContainer>("SafeMargin");
		MarketMobile.Utils.MobileUiHelper.AttachKeyboardAvoidance(safeMargin, _timeInput, _redInput, _whiteInput, _roomCodeInput);
		if (safeMargin != null)
		{
			void ApplyModeSafeArea()
			{
				if (!IsInstanceValid(safeMargin) || !IsInsideTree()) return;
				Vector4 safe = MarketMobile.Utils.MobileUiHelper.GetSafeAreaMargins(this);
				int extraLeft = Mathf.RoundToInt(MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 44f, extraGap: 6f, maxExtra: 80f));
				int extraRight = Mathf.RoundToInt(MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 44f, extraGap: 6f, maxExtra: 80f));
				int extraTop = Mathf.RoundToInt(MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.Y, builtInMargin: 24f, extraGap: 4f, maxExtra: 24f));
				int extraBottom = Mathf.RoundToInt(MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.W, builtInMargin: 26f, extraGap: 6f, maxExtra: 32f));
				safeMargin.AddThemeConstantOverride("margin_left", 44 + extraLeft);
				safeMargin.AddThemeConstantOverride("margin_right", 44 + extraRight);
				safeMargin.AddThemeConstantOverride("margin_top", 24 + extraTop);
				safeMargin.AddThemeConstantOverride("margin_bottom", 26 + extraBottom);
			}
			ApplyModeSafeArea();
			MarketMobile.Utils.MobileUiHelper.WatchSafeArea(this, ApplyModeSafeArea);
		}

		// _confirmBtn đã được khởi tạo ở trên cùng thanh nhập Mã phòng FooterRow

		_rulesModal = GetNodeOrNull<Control>("RulesModal");
		_rulesBackdrop = GetNodeOrNull<Control>("RulesModal/Backdrop");
		_rulesDialogBox = GetNodeOrNull<Control>("RulesModal/Center/DialogBox");
		_rulesCloseBtn = GetNodeOrNull<Button>("RulesModal/Center/DialogBox/CloseBtn");
		_rulesOkBtn = GetNodeOrNull<Button>("RulesModal/Center/DialogBox/Margin/VBox/Footer/OkBtn");
		_rulesTabBtns = new[]
		{
			GetNodeOrNull<Button>("RulesModal/Center/DialogBox/Margin/VBox/TabsRow/TabRuleNormal"),
			GetNodeOrNull<Button>("RulesModal/Center/DialogBox/Margin/VBox/TabsRow/TabRuleRank"),
			GetNodeOrNull<Button>("RulesModal/Center/DialogBox/Margin/VBox/TabsRow/TabRuleBot"),
			GetNodeOrNull<Button>("RulesModal/Center/DialogBox/Margin/VBox/TabsRow/TabRuleCustom")
		};
		_rulesBodyTitle = GetNodeOrNull<Label>("RulesModal/Center/DialogBox/Margin/VBox/BodyPanel/Margin/VBox/BodyTitle");
		_rulesBodyLabel = GetNodeOrNull<Label>("RulesModal/Center/DialogBox/Margin/VBox/BodyPanel/Margin/VBox/BodyLabel");

		_inviteModal = GetNodeOrNull<Control>("InviteModal");
		_inviteBackdrop = GetNodeOrNull<Control>("InviteModal/Backdrop");
		_inviteDialogBox = GetNodeOrNull<Control>("InviteModal/Center/DialogBox");
		_inviteCloseBtn = GetNodeOrNull<Button>("InviteModal/Center/DialogBox/Margin/VBox/Header/CloseBtn");
		_inviteDoneBtn = GetNodeOrNull<Button>("InviteModal/Center/DialogBox/Margin/VBox/Footer/DoneBtn");
		_inviteRoomSummaryLabel = GetNodeOrNull<Label>("InviteModal/Center/DialogBox/Margin/VBox/RoomSummaryLabel");
		_inviteScroll = GetNodeOrNull<ScrollContainer>("InviteModal/Center/DialogBox/Margin/VBox/FriendsPanel/Margin/FriendsScroll");
		_inviteListVBox = GetNodeOrNull<VBoxContainer>("InviteModal/Center/DialogBox/Margin/VBox/FriendsPanel/Margin/FriendsScroll/ContentMargin/FriendsListVBox");

		_seasonRewardModal = GetNodeOrNull<Control>("SeasonRewardModal");
		_seasonRewardBackdrop = GetNodeOrNull<Control>("SeasonRewardModal/Backdrop");
		_seasonRewardDialogBox = GetNodeOrNull<Control>("SeasonRewardModal/Center/DialogBox");
		_seasonRewardCloseBtn = GetNodeOrNull<Button>("SeasonRewardModal/Center/DialogBox/CloseBtn");
		_seasonRewardSummaryIcon = GetNodeOrNull<TextureRect>("SeasonRewardModal/Center/DialogBox/Margin/VBox/SummaryRow/SummaryIcon");
		_seasonRewardSummaryLabel = GetNodeOrNull<Label>("SeasonRewardModal/Center/DialogBox/Margin/VBox/SummaryRow/SummaryRankLabel");
		_seasonRewardCountdownLabel = GetNodeOrNull<Label>("SeasonRewardModal/Center/DialogBox/Margin/VBox/SummaryRow/CountdownPill/CountdownLabel");
		_seasonRewardScroll = GetNodeOrNull<ScrollContainer>("SeasonRewardModal/Center/DialogBox/Margin/VBox/RewardsPanel/Margin/RewardsScroll");
		_seasonRewardListVBox = GetNodeOrNull<VBoxContainer>("SeasonRewardModal/Center/DialogBox/Margin/VBox/RewardsPanel/Margin/RewardsScroll/ContentMargin/RewardsListVBox");
		_seasonRewardClaimAllBtn = GetNodeOrNull<Button>("SeasonRewardModal/Center/DialogBox/Margin/VBox/Footer/ClaimAllBtn");
		_seasonRewardOkBtn = GetNodeOrNull<Button>("SeasonRewardModal/Center/DialogBox/Margin/VBox/Footer/CloseOkBtn");

		_toastBanner = GetNodeOrNull<PanelContainer>("ToastBanner");
		_toastLabel = GetNodeOrNull<Label>("ToastBanner/ToastLabel");

		InitStyles();
		InitShineMaterials();
		StyleScrollbar(_mapsScroll);
		StyleScrollbar(_inviteScroll);
		StyleScrollbar(_seasonRewardScroll);
		MobileUiHelper.AttachElasticOverscroll(_mapsScroll);
		MobileUiHelper.AttachElasticOverscroll(_inviteScroll);
		MobileUiHelper.AttachElasticOverscroll(_seasonRewardScroll, onPullRefresh: () => LoadSeasonLeaderboardAsync());
		WireSignals();

		if (_toastBanner != null) _toastBanner.Visible = false;
		if (_rulesModal != null) _rulesModal.Visible = false;
		if (_inviteModal != null) _inviteModal.Visible = false;
		if (_seasonRewardModal != null) _seasonRewardModal.Visible = false;
		if (_rankInfoCard != null) _rankInfoCard.Visible = false;

		MobileUiHelper.ConfigureMobileBackNavigation(this);
		UIButtonHelper.AttachToAllButtons(this, pressedScale: 0.968f);

		if (GetTree().CurrentScene == this)
		{
			_isOverlayMode = false;
			OpenWithFocus("type", animate: false);
		}
		else
		{
			_isOverlayMode = true;
			Visible = false;
		}
	}

	public override void _ExitTree()
	{
		if (RealtimeMatchClient.Instance != null)
		{
			RealtimeMatchClient.Instance.CustomRoomUpdated -= OnRealtimeCustomRoomUpdatedForInvite;
		}
		if (_data != null)
		{
			_data.SeasonRewardsChanged -= OnSeasonRewardsChanged;
			_data.RedDotSettingChanged -= OnRedDotSettingChanged;
		}
		_rankCardTween?.Kill();
		_bgTransitionTween?.Kill();
		_rewardBadgePulseTween?.Kill();
		_modalTween?.Kill();
		_rulesTween?.Kill();
		_inviteTween?.Kill();
		_seasonRewardTween?.Kill();
		_toastTween?.Kill();
	}

	public override void _Process(double delta)
	{
		if (_rankHalo != null && _rankInfoCard != null && _rankInfoCard.Visible)
		{
			float dt = (float)delta;
			_haloAnimTime += delta;
			_rankHalo.PivotOffset = _rankHalo.Size * 0.5f;
			_rankHalo.Rotation += dt * 0.28f;
			float glowAlpha = 0.36f + 0.10f * Mathf.Sin((float)_haloAnimTime * 1.8f);
			_rankHalo.Modulate = new Color(_currentRankAccent.R, _currentRankAccent.G, _currentRankAccent.B, glowAlpha);
		}

		if (_inviteModal == null || !_inviteModal.Visible || _inviteCooldownEndSec.Count == 0)
			return;

		double now = Time.GetTicksMsec() / 1000.0;
		List<string> finishedIds = null;

		foreach (var kv in _inviteCooldownEndSec)
		{
			double rem = kv.Value - now;
			int ceilSec = rem > 0.0 ? Mathf.Clamp((int)Math.Ceiling(rem), 1, (int)InviteCooldownSeconds) : 0;

			if (_inviteRowMap.TryGetValue(kv.Key, out var row) && row.LastSecShown != ceilSec)
			{
				ApplyFriendRowState(row, now);
			}

			if (rem <= 0.0)
			{
				finishedIds ??= new List<string>();
				finishedIds.Add(kv.Key);
			}
		}

		if (finishedIds != null)
		{
			foreach (string id in finishedIds)
			{
				_inviteCooldownEndSec.Remove(id);
			}
		}
	}

	private void InitStyles()
	{
		_pillActive = MakeSharpStyle(new Color(0.95f, 0.72f, 0.16f, 1f), new Color(1.0f, 0.90f, 0.45f, 1f), 2, 6, 14, 11, 5);
		_pillInactive = MakeSharpStyle(new Color(0.24f, 0.16f, 0.42f, 0.96f), new Color(0.52f, 0.42f, 0.76f, 0.65f), 2, 6, 14, 11, 5);
		_pillToggleOn = MakeSharpStyle(new Color(0.16f, 0.68f, 0.36f, 1f), new Color(0.45f, 0.96f, 0.64f, 0.9f), 2, 6, 16, 11, 5);
		_pillToggleOff = MakeSharpStyle(new Color(0.32f, 0.24f, 0.44f, 0.95f), new Color(0.62f, 0.52f, 0.75f, 0.7f), 2, 6, 16, 11, 5);
		_inviteBtnStyle = MakeSharpStyle(new Color(0.14f, 0.45f, 0.86f, 1f), new Color(0.54f, 0.84f, 1.0f, 0.95f), 2, 6, 16, 11, 5);
		_inviteWaitingStyle = MakeSharpStyle(new Color(0.25f, 0.19f, 0.38f, 0.95f), new Color(0.86f, 0.68f, 0.28f, 0.75f), 2, 6, 14, 11, 5);
		_inviteResendStyle = MakeSharpStyle(new Color(0.95f, 0.72f, 0.16f, 1f), new Color(1.0f, 0.90f, 0.45f, 1f), 2, 6, 16, 11, 5);
		_avatarFrameStyle = MakeSharpStyle(new Color(0.84f, 0.87f, 0.90f, 1f), new Color(1.0f, 0.88f, 0.45f, 0.85f), 2, 6, 4, 4, 4);
		_friendCardStyle = MakeSharpStyle(new Color(0.20f, 0.12f, 0.36f, 0.96f), new Color(0.46f, 0.36f, 0.68f, 0.60f), 2, 6, 14, 10, 10);

		_rulesTabActive = MakeModalTabStyle(TexModalTabActive);
		_rulesTabInactive = MakeModalTabStyle(TexModalTabInactive);

		_inputActiveStyle = MakeSharpStyle(new Color(0.10f, 0.05f, 0.22f, 0.98f), new Color(1.0f, 0.86f, 0.28f, 1f), 2, 6, 10, 10, 5);
		_inputInactiveStyle = MakeSharpStyle(new Color(0.18f, 0.11f, 0.34f, 0.96f), new Color(0.52f, 0.42f, 0.76f, 0.65f), 2, 6, 10, 10, 5);

		_rewardRowNormalStyle = MakeSharpStyle(new Color(0.99f, 0.95f, 0.86f, 0.96f), new Color(0.76f, 0.56f, 0.30f, 0.72f), 2, 10, 16, 10, 10);
		_rewardRowCurrentStyle = MakeSharpStyle(new Color(1.00f, 0.94f, 0.78f, 1.00f), new Color(0.84f, 0.24f, 0.16f, 0.95f), 3, 10, 16, 10, 10);
		_rewardRowClaimedStyle = MakeSharpStyle(new Color(0.92f, 0.87f, 0.77f, 0.88f), new Color(0.64f, 0.52f, 0.36f, 0.55f), 2, 10, 16, 10, 10);
		_rewardRowLockedStyle = MakeSharpStyle(new Color(0.88f, 0.83f, 0.74f, 0.74f), new Color(0.60f, 0.50f, 0.38f, 0.48f), 2, 10, 16, 10, 10);
		_rewardChipStyle = MakeSharpStyle(new Color(0.24f, 0.12f, 0.08f, 0.86f), new Color(0.85f, 0.66f, 0.32f, 0.72f), 1, 8, 10, 5, 4);
		_rewardBtnClaimStyle = MakeSharpStyle(new Color(0.13f, 0.62f, 0.31f, 1.0f), new Color(0.54f, 0.95f, 0.64f, 0.95f), 2, 8, 14, 8, 6);
		_rewardBtnDoneStyle = MakeSharpStyle(new Color(0.78f, 0.73f, 0.62f, 0.90f), new Color(0.56f, 0.48f, 0.36f, 0.65f), 2, 8, 12, 8, 6);
		_rewardBtnLockedStyle = MakeSharpStyle(new Color(0.64f, 0.58f, 0.50f, 0.85f), new Color(0.48f, 0.42f, 0.35f, 0.65f), 2, 8, 12, 8, 6);
		_rpBarFillStyle = MakeSharpStyle(new Color(0.45f, 0.96f, 0.72f, 1f), new Color(1f, 1f, 1f, 0.25f), 1, 7, 0, 0, 0);
	}

	private void InitShineMaterials()
	{
		if (ShaderShineSweep == null) return;

		if (_tabRanked != null)
		{
			_tabRankedShineMat = new ShaderMaterial { Shader = ShaderShineSweep };
			_tabRankedShineMat.SetShaderParameter("shine_strength", 0.0f);
			_tabRankedShineMat.SetShaderParameter("cycle_seconds", 3.2f);
			_tabRankedShineMat.SetShaderParameter("sweep_seconds", 0.60f);
			_tabRanked.Material = _tabRankedShineMat;
		}

		if (_rankCardFrameBg != null)
		{
			_rankCardShineMat = new ShaderMaterial { Shader = ShaderShineSweep };
			_rankCardShineMat.SetShaderParameter("shine_strength", 0.0f);
			_rankCardShineMat.SetShaderParameter("cycle_seconds", 4.4f);
			_rankCardShineMat.SetShaderParameter("sweep_seconds", 0.70f);
			_rankCardFrameBg.Material = _rankCardShineMat;
		}

		if (_seasonRewardBtn != null)
		{
			_rewardBtnShineMat = new ShaderMaterial { Shader = ShaderShineSweep };
			_rewardBtnShineMat.SetShaderParameter("shine_strength", 0.0f);
			_rewardBtnShineMat.SetShaderParameter("cycle_seconds", 2.8f);
			_rewardBtnShineMat.SetShaderParameter("sweep_seconds", 0.55f);
			_seasonRewardBtn.Material = _rewardBtnShineMat;
		}
	}

	private static StyleBoxTexture MakeModalTabStyle(Texture2D tex) => new()
	{
		Texture = tex,
		TextureMarginLeft = 30f,
		TextureMarginTop = 14f,
		TextureMarginRight = 30f,
		TextureMarginBottom = 14f,
		ContentMarginLeft = 14f,
		ContentMarginTop = 12f,
		ContentMarginRight = 14f,
		ContentMarginBottom = 8f
	};

	private static StyleBoxFlat MakeSharpStyle(Color bg, Color border, int borderWidth, int radius, int padX, int padTop, int padBottom) => new()
	{
		BgColor = bg,
		BorderWidthLeft = borderWidth,
		BorderWidthTop = borderWidth,
		BorderWidthRight = borderWidth,
		BorderWidthBottom = borderWidth,
		BorderColor = border,
		CornerRadiusTopLeft = radius,
		CornerRadiusTopRight = radius,
		CornerRadiusBottomRight = radius,
		CornerRadiusBottomLeft = radius,
		ContentMarginLeft = padX,
		ContentMarginTop = padTop,
		ContentMarginRight = padX,
		ContentMarginBottom = padBottom
	};

	private static void StyleScrollbar(ScrollContainer scroll)
	{
		MobileUiHelper.AttachAutoHideSmoothScrollbar(scroll);
	}

	private void WireSignals()
	{
		if (_backBtn != null) _backBtn.Pressed += OnBackPressed;
		if (_rulesBtn != null) _rulesBtn.Pressed += OpenRulesModal;
		if (_confirmBtn != null) _confirmBtn.Pressed += OnConfirmPressed;

		if (_tabNormal != null)
		{
			AudioManager.SuppressAutoClick(_tabNormal);
			_tabNormal.Pressed += () => SelectPlayType(PlayMatchType.Normal);
		}
		if (_tabRanked != null)
		{
			AudioManager.SuppressAutoClick(_tabRanked);
			_tabRanked.Pressed += () => SelectPlayType(PlayMatchType.Ranked);
		}
		if (_tabBot != null)
		{
			AudioManager.SuppressAutoClick(_tabBot);
			_tabBot.Pressed += () => SelectPlayType(PlayMatchType.Bot);
		}
		if (_tabCustom != null)
		{
			AudioManager.SuppressAutoClick(_tabCustom);
			_tabCustom.Pressed += () => SelectPlayType(PlayMatchType.Custom);
		}

		if (_btn1vs1 != null)
		{
			AudioManager.SuppressAutoClick(_btn1vs1);
			_btn1vs1.Pressed += () => SelectTeamMode(TeamMode.Solo1v1);
		}
		if (_btn2vs2 != null)
		{
			AudioManager.SuppressAutoClick(_btn2vs2);
			_btn2vs2.Pressed += () => SelectTeamMode(TeamMode.Duo2v2);
		}

		for (int i = 0; i < _botDiffBtns.Length; i++)
		{
			int diffIdx = i;
			if (_botDiffBtns[i] != null)
			{
				AudioManager.SuppressAutoClick(_botDiffBtns[i]);
				_botDiffBtns[i].Pressed += () => SelectBotDifficulty((BotDifficulty)diffIdx);
			}
		}

		// Ghế người xem (giới hạn tối đa 4 ghế để tránh nghẽn phòng)
		for (int i = 0; i < _specBtns.Length && i < GameCatalog.AllowedSpectatorPresets.Length; i++)
		{
			int val = GameCatalog.AllowedSpectatorPresets[i];
			if (_specBtns[i] != null) _specBtns[i].Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				_draftSpectators = val;
				RefreshAllUI(animateTabs: false);
			};
		}
		if (_inviteFriendsBtn != null) _inviteFriendsBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			OpenInviteModal();
		};

		// Thời gian (3p, 5p, 7p, Không giới hạn=0, Input 1..99)
		int[] timeValues = { 3, 5, 7, 0 };
		for (int i = 0; i < _timeBtns.Length; i++)
		{
			int val = timeValues[i];
			if (_timeBtns[i] != null) _timeBtns[i].Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				_editingTimeCustom = false;
				_draftMinutes = val;
				ClearInput(_timeInput);
				RefreshAllUI(animateTabs: false);
			};
		}
		WireNumericInput(_timeInput, 1, 99, val => _draftMinutes = val, active => { _editingTimeCustom = active; UpdateCustomOptionVisuals(); });

		// Củ cải Đỏ (0, 3, 6, Không giới hạn=-1, Input 0..999)
		int[] redValues = { 0, 3, 6, -1 };
		for (int i = 0; i < _redRadishBtns.Length; i++)
		{
			int val = redValues[i];
			if (_redRadishBtns[i] != null) _redRadishBtns[i].Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				_editingRedCustom = false;
				_draftRedRadish = val;
				ClearInput(_redInput);
				RefreshAllUI(animateTabs: false);
			};
		}
		WireNumericInput(_redInput, 0, 999, val => _draftRedRadish = val, active => { _editingRedCustom = active; UpdateCustomOptionVisuals(); });

		// Củ cải Trắng (0, 2, 4, Không giới hạn=-1, Input 0..999)
		int[] whiteValues = { 0, 2, 4, -1 };
		for (int i = 0; i < _whiteRadishBtns.Length; i++)
		{
			int val = whiteValues[i];
			if (_whiteRadishBtns[i] != null) _whiteRadishBtns[i].Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				_editingWhiteCustom = false;
				_draftWhiteRadish = val;
				ClearInput(_whiteInput);
				RefreshAllUI(animateTabs: false);
			};
		}
		WireNumericInput(_whiteInput, 0, 999, val => _draftWhiteRadish = val, active => { _editingWhiteCustom = active; UpdateCustomOptionVisuals(); });

		if (_consumableToggleBtn != null)
		{
			_consumableToggleBtn.Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				_draftAllowConsumables = !_draftAllowConsumables;
				RefreshAllUI(animateTabs: false);
			};
		}
		if (_privacyToggleBtn != null)
		{
			_privacyToggleBtn.Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				_draftIsPrivate = !_draftIsPrivate;
				RefreshAllUI(animateTabs: false);
			};
		}

		if (_rulesCloseBtn != null)
		{
			AudioManager.SuppressAutoClick(_rulesCloseBtn);
			_rulesCloseBtn.Pressed += CloseRulesModal;
		}
		if (_rulesOkBtn != null)
		{
			AudioManager.SuppressAutoClick(_rulesOkBtn);
			_rulesOkBtn.Pressed += CloseRulesModal;
		}
		WireBackdropClick(_rulesBackdrop, CloseRulesModal);
		for (int i = 0; i < _rulesTabBtns.Length; i++)
		{
			int idx = i;
			if (_rulesTabBtns[i] != null)
			{
				AudioManager.SuppressAutoClick(_rulesTabBtns[i]);
				_rulesTabBtns[i].Pressed += () =>
				{
					MobileUiHelper.HapticLight();
					AudioManager.Instance?.PlayTabSwitchSfx();
					SwitchRulesTab((PlayMatchType)idx);
				};
			}
		}

		if (_inviteCloseBtn != null)
		{
			AudioManager.SuppressAutoClick(_inviteCloseBtn);
			_inviteCloseBtn.Pressed += CloseInviteModal;
		}
		if (_inviteDoneBtn != null)
		{
			AudioManager.SuppressAutoClick(_inviteDoneBtn);
			_inviteDoneBtn.Pressed += CloseInviteModal;
		}
		WireBackdropClick(_inviteBackdrop, CloseInviteModal);

		if (_seasonRewardBtn != null) _seasonRewardBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			OpenSeasonRewardModal();
		};
		if (_seasonRewardCloseBtn != null)
		{
			AudioManager.SuppressAutoClick(_seasonRewardCloseBtn);
			_seasonRewardCloseBtn.Pressed += CloseSeasonRewardModal;
		}
		if (_seasonRewardOkBtn != null)
		{
			AudioManager.SuppressAutoClick(_seasonRewardOkBtn);
			_seasonRewardOkBtn.Pressed += CloseSeasonRewardModal;
		}
		if (_seasonRewardClaimAllBtn != null) _seasonRewardClaimAllBtn.Pressed += OnClaimAllSeasonRewards;
		WireBackdropClick(_seasonRewardBackdrop, CloseSeasonRewardModal);

		if (_data != null)
		{
			_data.SeasonRewardsChanged += OnSeasonRewardsChanged;
			_data.RedDotSettingChanged += OnRedDotSettingChanged;
		}
	}

	private void WireNumericInput(LineEdit input, int minVal, int maxVal, Action<int> applyValue, Action<bool> setCustomActive)
	{
		if (input == null) return;

		input.FocusEntered += () =>
		{
			setCustomActive(true);
		};

		input.FocusExited += () =>
		{
			if (string.IsNullOrWhiteSpace(input.Text))
			{
				setCustomActive(false);
			}
		};

		input.TextChanged += (raw) =>
		{
			if (_suppressInputSignal) return;
			string digits = "";
			foreach (char ch in raw)
			{
				if (char.IsDigit(ch)) digits += ch;
			}
			if (digits != raw)
			{
				_suppressInputSignal = true;
				input.Text = digits;
				input.CaretColumn = digits.Length;
				_suppressInputSignal = false;
			}
			if (int.TryParse(digits, out int parsed))
			{
				int clamped = Mathf.Clamp(parsed, minVal, maxVal);
				if (clamped != parsed)
				{
					_suppressInputSignal = true;
					input.Text = clamped.ToString();
					input.CaretColumn = input.Text.Length;
					_suppressInputSignal = false;
				}
				applyValue(clamped);
				setCustomActive(true);
			}
		};
		input.TextSubmitted += (_) => input.ReleaseFocus();
	}

	private void ClearInput(LineEdit input)
	{
		if (input == null) return;
		_suppressInputSignal = true;
		input.Text = string.Empty;
		_suppressInputSignal = false;
		if (input.HasFocus()) input.ReleaseFocus();
	}

	public void OpenWithFocus(string focusSection = "type", bool animate = true)
	{
		LoadDraftFromData();
		if (_roomCodeInput != null)
		{
			_roomCodeInput.Text = string.Empty;
			if (_roomCodeInput.HasFocus()) _roomCodeInput.ReleaseFocus();
		}
		Visible = true;
		if (_isOverlayMode)
		{
			CallDeferred(CanvasItem.MethodName.MoveToFront);
		}
		RefreshAllUI(animateTabs: false);

		if (animate)
		{
			Modulate = new Color(1, 1, 1, 0);
			_modalTween?.Kill();
			_modalTween = CreateTween();
			_modalTween.TweenProperty(this, "modulate:a", 1f, 0.16f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
		else
		{
			Modulate = Colors.White;
		}

		Control highlightTarget = focusSection switch
		{
			"team" => _teamSection,
			"map" => _mapSection,
			_ => null
		};
		if (highlightTarget != null)
		{
			highlightTarget.PivotOffset = highlightTarget.Size / 2f;
			var pulse = CreateTween();
			pulse.TweenProperty(highlightTarget, "scale", new Vector2(1.02f, 1.02f), 0.14f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			pulse.TweenProperty(highlightTarget, "scale", Vector2.One, 0.18f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		}
	}

	private void LoadDraftFromData()
	{
		if (_data == null) return;
		_draftPlayType = _data.SelectedPlayType;
		_draftTeamMode = GameCatalog.NormalizeAvailableTeamMode(_data.SelectedTeamMode);
		_draftMapId = GameCatalog.ResolveMapForMode(_data.SelectedMapId, _draftTeamMode, _draftPlayType).Id;
		_draftBotDiff = _data.SelectedBotDifficulty;
		_draftSpectators = GameCatalog.NormalizeSpectatorCount(_data.CustomSpectatorCount);
		_draftMinutes = _data.CustomMatchMinutes;
		_draftRedRadish = _data.CustomStartingRedRadish;
		_draftWhiteRadish = _data.CustomStartingWhiteRadish;
		_draftAllowConsumables = _data.CustomAllowConsumables;
		_draftIsPrivate = _data.CustomIsPrivate;

		_editingTimeCustom = Array.IndexOf(new[] { 3, 5, 7, 0 }, _draftMinutes) < 0;
		_editingRedCustom = Array.IndexOf(new[] { 0, 3, 6, -1 }, _draftRedRadish) < 0;
		_editingWhiteCustom = Array.IndexOf(new[] { 0, 2, 4, -1 }, _draftWhiteRadish) < 0;
	}

	private void SelectPlayType(PlayMatchType playType)
	{
		if (playType == PlayMatchType.Ranked && (_data == null || !_data.IsRankedUnlocked))
		{
			MobileUiHelper.HapticHeavy();
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			ShakeControl(_tabRanked);
			RattleLockIcon(_rankLockIcon);
			int reqLv = _data?.EffectiveRankRequiredLevel ?? PlayerDataManager.RankRequiredLevel;
			ShowToast($"Chỉ mở khi bạn đạt Cấp {reqLv}!");
			return;
		}

		MobileUiHelper.HapticLight();
		if (playType != _draftPlayType) AudioManager.Instance?.PlayTabSwitchSfx();
		_draftPlayType = playType;
		_draftMapId = GameCatalog.ResolveMapForMode(_draftMapId, _draftTeamMode, _draftPlayType).Id;

		RefreshAllUI(animateTabs: true);
	}

	private void SelectTeamMode(TeamMode mode)
	{
		if (mode == TeamMode.Duo2v2 && GameCatalog.Is2v2Locked)
		{
			MobileUiHelper.HapticHeavy();
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			ShakeControl(_btn2vs2);
			RattleLockIcon(_team2v2LockBadge, baseRot: 0.14f);
			ShowToast("Chế độ 2 VS 2 đang được hoàn thiện, sắp ra mắt!");
			return;
		}

		MobileUiHelper.HapticLight();
		if (mode != _draftTeamMode) AudioManager.Instance?.PlayTabSwitchSfx();
		_draftTeamMode = mode;
		_draftMapId = GameCatalog.ResolveMapForMode(_draftMapId, _draftTeamMode, _draftPlayType).Id;
		RefreshAllUI(animateTabs: false);
	}

	private void SelectBotDifficulty(BotDifficulty diff)
	{
		MobileUiHelper.HapticLight();
		if (diff != _draftBotDiff) AudioManager.Instance?.PlayTabSwitchSfx();
		_draftBotDiff = diff;
		RefreshAllUI(animateTabs: false);
	}

	private void RefreshAllUI(bool animateTabs)
	{
		bool rankUnlocked = _data != null && _data.IsRankedUnlocked;

		UpdatePlayTabVisual(_tabNormal, TexTabNormal, _draftPlayType == PlayMatchType.Normal, animateTabs);
		UpdatePlayTabVisual(_tabRanked, rankUnlocked ? TexTabRank : TexTabLocked, _draftPlayType == PlayMatchType.Ranked, animateTabs);
		UpdatePlayTabVisual(_tabBot, TexTabBot, _draftPlayType == PlayMatchType.Bot, animateTabs);
		UpdatePlayTabVisual(_tabCustom, TexTabCustom, _draftPlayType == PlayMatchType.Custom, animateTabs);

		if (_rankLockIcon != null) _rankLockIcon.Visible = !rankUnlocked;
		if (_rankReqLabel != null) _rankReqLabel.Visible = !rankUnlocked;

		bool isRanked = _draftPlayType == PlayMatchType.Ranked;
		UpdateRankAtmosphere(isRanked, animateTabs);
		UpdateRankInfoCardVisuals(isRanked, animateTabs);

		UpdateTeamBtnVisual(_btn1vs1, TexMode1v1Active, _draftTeamMode == TeamMode.Solo1v1);
		UpdateTeamBtnVisual(_btn2vs2, TexMode2v2Active, _draftTeamMode == TeamMode.Duo2v2 && !GameCatalog.Is2v2Locked, locked: GameCatalog.Is2v2Locked);
		if (_team2v2LockBadge != null) _team2v2LockBadge.Visible = GameCatalog.Is2v2Locked;

		RebuildMapsGrid();

		if (_botOptionsRow != null) _botOptionsRow.Visible = _draftPlayType == PlayMatchType.Bot;
		// Cài đặt chi tiết phòng Tùy chỉnh đã được chuyển trực tiếp vào nút Cài đặt bên trong trang Phòng Chờ
		if (_customOptionsPanel != null) _customOptionsPanel.Visible = false;

		if (_draftPlayType == PlayMatchType.Bot)
		{
			UpdateBotDiffVisuals();
		}

		if (_confirmBtn != null)
		{
			bool canConfirm = !(_draftPlayType == PlayMatchType.Ranked && !rankUnlocked);
			_confirmBtn.Disabled = !canConfirm;
		}
	}

	private static void UpdatePlayTabVisual(TextureButton btn, Texture2D tex, bool active, bool animate)
	{
		if (btn == null) return;
		if (tex != null) btn.TextureNormal = tex;

		float targetW = active ? ActiveTabWidth : InactiveTabWidth;
		if (animate)
		{
			var tw = btn.CreateTween().SetParallel(true);
			tw.TweenProperty(btn, "custom_minimum_size:x", targetW, 0.18f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			tw.TweenProperty(btn, "size:x", targetW, 0.18f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		}
		else
		{
			btn.CustomMinimumSize = new Vector2(targetW, btn.CustomMinimumSize.Y);
			btn.Size = new Vector2(targetW, btn.Size.Y);
		}

		btn.Modulate = active ? Colors.White : new Color(0.84f, 0.84f, 0.90f, 0.94f);
	}

	private void EnsureTeam2v2LockBadge()
	{
		if (_btn2vs2 == null || _team2v2LockBadge != null) return;
		var lockTex = TexMapLockIcon ?? TexLockedIcon;
		if (lockTex == null) return;

		if (GameCatalog.Is2v2Locked)
		{
			AudioManager.SuppressAutoClick(_btn2vs2);
		}

		_team2v2LockBadge = new Control
		{
			Name = "LockBadge2v2",
			AnchorLeft = 1f,
			AnchorRight = 1f,
			AnchorTop = 0f,
			AnchorBottom = 0f,
			OffsetLeft = -44f,
			OffsetTop = -12f,
			OffsetRight = 6f,
			OffsetBottom = 52f,
			Size = new Vector2(50f, 64f),
			PivotOffset = new Vector2(25f, 32f),
			Rotation = 0.14f,
			ZIndex = 3,
			Visible = GameCatalog.Is2v2Locked,
			MouseFilter = MouseFilterEnum.Ignore
		};

		var lockShadow = new TextureRect
		{
			Texture = lockTex,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Position = new Vector2(4f, 6f),
			Size = new Vector2(50f, 64f),
			Modulate = new Color(0.02f, 0.01f, 0.05f, 0.56f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		_team2v2LockBadge.AddChild(lockShadow);

		var lockFace = new TextureRect
		{
			Texture = lockTex,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Position = Vector2.Zero,
			Size = new Vector2(50f, 64f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		_team2v2LockBadge.AddChild(lockFace);
		_btn2vs2.AddChild(_team2v2LockBadge);
	}

	private static void UpdateTeamBtnVisual(TextureButton btn, Texture2D activeTex, bool active, bool locked = false)
	{
		if (btn == null) return;
		var targetTex = active && !locked ? activeTex : TexModeInactive;
		if (targetTex != null) btn.TextureNormal = targetTex;
		btn.SelfModulate = locked ? new Color(0.74f, 0.76f, 0.82f, 0.92f) : Colors.White;

		var lbl = btn.GetNodeOrNull<Label>("Label");
		if (lbl != null)
		{
			lbl.AddThemeColorOverride("font_color",
				locked
					? new Color(0.84f, 0.86f, 0.92f, 0.82f)
					: (active ? Colors.White : new Color(0.88f, 0.90f, 0.94f, 0.90f)));
		}
	}

	private void UpdateRankAtmosphere(bool isRanked, bool animate)
	{
		_tabRankedShineMat?.SetShaderParameter("shine_strength", isRanked ? 0.20f : 0.0f);
		_rankCardShineMat?.SetShaderParameter("shine_strength", isRanked ? 0.10f : 0.0f);
		UpdateModeBackgroundTransition(_draftPlayType, animate);
	}

	private void UpdateModeBackgroundTransition(PlayMatchType targetType, bool animate)
	{
		bool tabChanged = targetType != _lastBgPlayType;
		int prevIdx = (int)_lastBgPlayType;
		int nextIdx = (int)targetType;
		_lastBgPlayType = targetType;

		// Giữ nguyên tone màu nền xanh biển gốc (#255E7A -> #153D54), chỉ chuyển sắc nhẹ cùng họ màu theo từng tab
		Color targetBgColor = targetType switch
		{
			PlayMatchType.Ranked => new Color(0.118f, 0.318f, 0.424f, 1f), // Cùng tone đậm sâu nhẹ hơn
			PlayMatchType.Bot => new Color(0.133f, 0.361f, 0.451f, 1f),    // Cùng tone ngả xanh ngọc dịu nhẹ
			PlayMatchType.Custom => new Color(0.165f, 0.404f, 0.514f, 1f), // Cùng tone sáng thoáng nhẹ hơn
			_ => new Color(0.145098f, 0.368627f, 0.478431f, 1f)            // Tone gốc chuẩn game_background (#255E7A)
		};

		Color targetPatternTint = targetType switch
		{
			PlayMatchType.Ranked => new Color(0.710f, 0.886f, 0.961f, 1f),
			PlayMatchType.Bot => new Color(0.686f, 0.898f, 0.945f, 1f),
			PlayMatchType.Custom => new Color(0.745f, 0.910f, 0.976f, 1f),
			_ => new Color(0.709804f, 0.886275f, 0.960784f, 1f)            // #B5E2F5
		};

		if (!animate)
		{
			_bgTransitionTween?.Kill();
			if (_bgBaseColorRect != null) _bgBaseColorRect.Color = targetBgColor;
			if (_bgWallpaperMat != null)
			{
				_bgWallpaperMat.SetShaderParameter("tint_color", targetPatternTint);
				_bgWallpaperMat.SetShaderParameter("manual_offset", _bgManualOffset);
			}
			return;
		}

		if (!tabChanged) return;

		// Đổi xuống tab dưới: họa tiết trượt lướt ngược êm (góc trên-phải -> dưới-trái);
		// Đổi lên tab trên: họa tiết trượt lướt thuận đà (dưới-trái -> trên-phải).
		float dir = nextIdx > prevIdx ? -1f : 1f;
		Vector2 startOffset = _bgManualOffset;
		Vector2 targetOffset = startOffset + new Vector2(0.30f * dir, -0.30f * dir);

		_bgTransitionTween?.Kill();
		_bgTransitionTween = CreateTween().SetParallel(true);

		if (_bgBaseColorRect != null)
		{
			_bgTransitionTween.TweenProperty(_bgBaseColorRect, "color", targetBgColor, 0.42f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		}
		if (_bgWallpaperMat != null)
		{
			_bgTransitionTween.TweenProperty(_bgWallpaperMat, "shader_parameter/tint_color", targetPatternTint, 0.42f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			_bgTransitionTween.TweenMethod(
					Callable.From<Vector2>(SetBackgroundManualOffset),
					startOffset,
					targetOffset,
					0.56f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		}
	}

	private void SetBackgroundManualOffset(Vector2 offset)
	{
		_bgManualOffset = offset;
		_bgWallpaperMat?.SetShaderParameter("manual_offset", offset);
	}

	private void UpdateRankInfoCardVisuals(bool isRanked, bool animate)
	{
		if (_rankInfoCard == null) return;

		if (isRanked)
		{
			int curRankIdx = _data != null ? _data.CurrentSeasonRankIndex : 3;
			int rp = _data != null ? _data.CurrentRankPoints : 1850;
			int highestIdx = _data != null ? _data.HighestRankIndex : curRankIdx;
			int matches = _data != null ? _data.TotalMatches : 0;
			int winRate = _data != null ? Mathf.RoundToInt(_data.WinRatePercent) : 0;
			int daysLeft = GameCatalog.GetSeasonDaysRemaining();

			var tier = GameCatalog.GetRankTier(curRankIdx);
			var nextTier = GameCatalog.GetNextRankTier(curRankIdx);
			var highestTier = GameCatalog.GetRankTier(highestIdx);
			_currentRankAccent = tier.AccentColor;

			if (_rankEmblemIcon != null) _rankEmblemIcon.Texture = LoadRankTexture(tier.IconPath);
			if (_rankHalo != null)
			{
				_rankHalo.Modulate = new Color(tier.AccentColor.R, tier.AccentColor.G, tier.AccentColor.B, 0.36f);
			}
			if (_rankNameLabel != null)
			{
				_rankNameLabel.Text = tier.Name;
				_rankNameLabel.AddThemeColorOverride("font_color", tier.AccentColor);
			}
			if (_rankSeasonLabel != null)
			{
				_rankSeasonLabel.Text = $"{GameCatalog.CurrentSeasonName} · Còn {daysLeft} ngày";
			}

			float targetRpPercent;
			if (nextTier != null)
			{
				int span = Mathf.Max(1, nextTier.MinRp - tier.MinRp);
				int gained = Mathf.Clamp(rp - tier.MinRp, 0, span);
				int remain = Mathf.Max(0, nextTier.MinRp - rp);
				targetRpPercent = (gained * 100f) / span;

				if (_rankRpValueLabel != null) _rankRpValueLabel.Text = $"{rp:N0} / {nextTier.MinRp:N0} RP";
				if (_rankRpNextLabel != null)
				{
					_rankRpNextLabel.Text = remain > 0
						? $"Còn {remain:N0} RP lên {nextTier.Name}"
						: $"Đủ điểm lên {nextTier.Name}!";
				}
			}
			else
			{
				targetRpPercent = 100f;
				if (_rankRpValueLabel != null) _rankRpValueLabel.Text = $"{rp:N0} RP";
				if (_rankRpNextLabel != null) _rankRpNextLabel.Text = "Đã đạt bậc cao nhất mùa!";
			}

			if (_rankRpBar != null && _rpBarFillStyle != null)
			{
				_rpBarFillStyle.BgColor = tier.AccentColor;
				_rankRpBar.AddThemeStyleboxOverride("fill", _rpBarFillStyle);
			}

			if (_rankHighestIcon != null) _rankHighestIcon.Texture = LoadRankTexture(highestTier.IconPath);
			if (_rankHighestLabel != null) _rankHighestLabel.Text = $"Cao nhất: {highestTier.Name}";
			if (_rankWinRateLabel != null) _rankWinRateLabel.Text = $"Thắng: {winRate}% ({matches} trận)";

			UpdateSeasonRewardBadge(delayPulse: animate && !_rankInfoCard.Visible);

			bool wasVisible = _rankInfoCard.Visible;
			_rankInfoCard.Visible = true;
			_rankCardTween?.Kill();

			if (animate && !wasVisible)
			{
				PlayRankCardStaggeredEntrance(targetRpPercent);
			}
			else
			{
				ResetRankCardPartsVisible(targetRpPercent);
			}
		}
		else
		{
			_rewardBadgePulseTween?.Kill();
			_rewardBtnShineMat?.SetShaderParameter("shine_strength", 0.0f);
			if (!_rankInfoCard.Visible) return;

			_rankCardTween?.Kill();
			if (animate)
			{
				_rankCardTween = CreateTween();
				_rankCardTween.TweenProperty(_rankInfoCard, "modulate:a", 0f, 0.14f)
					.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
				_rankCardTween.TweenCallback(Callable.From(() => _rankInfoCard.Visible = false));
			}
			else
			{
				_rankInfoCard.Modulate = new Color(1f, 1f, 1f, 0f);
				_rankInfoCard.Visible = false;
			}
		}
	}

	private void ResetRankCardPartsVisible(float targetRpPercent)
	{
		if (_rankInfoCard != null)
		{
			_rankInfoCard.Scale = Vector2.One;
			_rankInfoCard.Modulate = Colors.White;
		}
		if (_rankCardFrameBg != null) _rankCardFrameBg.Modulate = Colors.White;
		ResetPartState(_rankEmblemWrap);
		ResetPartState(_rankTopLine);
		ResetPartState(_rankRpBlock);
		ResetPartState(_rankStatsLine);
		ResetPartState(_rankRewardCol);
		if (_rankRpBar != null) _rankRpBar.Value = targetRpPercent;
	}

	private static void ResetPartState(Control ctrl)
	{
		if (ctrl == null) return;
		ctrl.Scale = Vector2.One;
		ctrl.Modulate = Colors.White;
	}

	private void PlayRankCardStaggeredEntrance(float targetRpPercent)
	{
		_rankInfoCard.PivotOffset = _rankInfoCard.CustomMinimumSize * 0.5f;
		_rankInfoCard.Scale = new Vector2(0.95f, 0.95f);
		_rankInfoCard.Modulate = Colors.White;

		if (_rankCardFrameBg != null) _rankCardFrameBg.Modulate = new Color(1f, 1f, 1f, 0f);
		PreparePartForEntrance(_rankEmblemWrap, 0.68f, centerPivot: true);
		PreparePartForEntrance(_rankTopLine, 0.94f, centerPivot: false);
		PreparePartForEntrance(_rankRpBlock, 0.94f, centerPivot: false);
		PreparePartForEntrance(_rankStatsLine, 0.95f, centerPivot: false);
		PreparePartForEntrance(_rankRewardCol, 0.72f, centerPivot: true);
		if (_rankRpBar != null) _rankRpBar.Value = 0.0;

		bool hasBadge = _seasonRewardBadge != null && _seasonRewardBadge.Visible;
		if (hasBadge)
		{
			_seasonRewardBadge.PivotOffset = _seasonRewardBadge.CustomMinimumSize * 0.5f;
			_seasonRewardBadge.Scale = Vector2.Zero;
		}

		_rankCardTween = CreateTween().SetParallel(true);

		// 1. Khung thẻ trượt mượt vào vị trí
		_rankCardTween.TweenProperty(_rankInfoCard, "scale", Vector2.One, 0.24f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		if (_rankCardFrameBg != null)
		{
			_rankCardTween.TweenProperty(_rankCardFrameBg, "modulate:a", 1f, 0.22f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}

		// 2. Huy hiệu Rank + hào quang bật pop (delay 0.06s)
		TweenPartEntrance(_rankCardTween, _rankEmblemWrap, 0.06f, 0.28f, Tween.TransitionType.Back);

		// 3. Tên bậc Rank + Mùa giải (delay 0.12s)
		TweenPartEntrance(_rankCardTween, _rankTopLine, 0.12f, 0.22f, Tween.TransitionType.Cubic);

		// 4. Thanh tiến độ RP xuất hiện + chạy mượt từ 0 -> giá trị thực (delay 0.17s)
		TweenPartEntrance(_rankCardTween, _rankRpBlock, 0.17f, 0.22f, Tween.TransitionType.Cubic);
		if (_rankRpBar != null)
		{
			_rankCardTween.TweenProperty(_rankRpBar, "value", (double)targetRpPercent, 0.46f)
				.SetDelay(0.20f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		}

		// 5. Dòng thông số Cao nhất & Tỷ lệ thắng (delay 0.24s)
		TweenPartEntrance(_rankCardTween, _rankStatsLine, 0.24f, 0.22f, Tween.TransitionType.Cubic);

		// 6. Nút Cúp vàng Thưởng mùa bật pop (delay 0.29s)
		TweenPartEntrance(_rankCardTween, _rankRewardCol, 0.29f, 0.28f, Tween.TransitionType.Back);

		// 7. Chấm đỏ số mốc thưởng nảy nhẹ sau cùng rồi vào nhịp thở (delay 0.42s)
		if (hasBadge)
		{
			_rankCardTween.TweenProperty(_seasonRewardBadge, "scale", Vector2.One, 0.24f)
				.SetDelay(0.42f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			_rankCardTween.Chain().TweenCallback(Callable.From(StartRewardBadgePulseLoop));
		}
	}

	private static void PreparePartForEntrance(Control ctrl, float startScale, bool centerPivot)
	{
		if (ctrl == null) return;
		Vector2 sz = ctrl.Size.LengthSquared() > 1f ? ctrl.Size : ctrl.CustomMinimumSize;
		ctrl.PivotOffset = centerPivot ? sz * 0.5f : new Vector2(0f, sz.Y * 0.5f);
		ctrl.Scale = new Vector2(startScale, startScale);
		ctrl.Modulate = new Color(1f, 1f, 1f, 0f);
	}

	private static void TweenPartEntrance(Tween tw, Control ctrl, float delay, float duration, Tween.TransitionType scaleTrans)
	{
		if (tw == null || ctrl == null) return;
		tw.TweenProperty(ctrl, "modulate:a", 1f, duration * 0.85f)
			.SetDelay(delay)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(ctrl, "scale", Vector2.One, duration)
			.SetDelay(delay)
			.SetTrans(scaleTrans).SetEase(Tween.EaseType.Out);
	}

	private void UpdateSeasonRewardBadge(bool delayPulse = false)
	{
		int claimable = _data != null ? _data.GetClaimableSeasonRewardCount() : 0;
		bool allowRedDot = _data == null || _data.ShowRedDotReminders;
		bool hasClaimable = claimable > 0;
		bool showBadge = hasClaimable && allowRedDot;

		_rewardBtnShineMat?.SetShaderParameter("shine_strength", hasClaimable ? 0.18f : 0.0f);

		if (_seasonRewardBadge == null) return;
		_seasonRewardBadge.Visible = showBadge;
		if (_seasonRewardBadgeLabel != null)
		{
			_seasonRewardBadgeLabel.Text = claimable.ToString();
		}

		_rewardBadgePulseTween?.Kill();
		if (showBadge && !delayPulse)
		{
			StartRewardBadgePulseLoop();
		}
	}

	private void OnRedDotSettingChanged(bool _)
	{
		if (_draftPlayType == PlayMatchType.Ranked)
		{
			UpdateSeasonRewardBadge();
		}
	}

	private void StartRewardBadgePulseLoop()
	{
		if (_seasonRewardBadge == null || !_seasonRewardBadge.Visible) return;
		_rewardBadgePulseTween?.Kill();
		_seasonRewardBadge.PivotOffset = _seasonRewardBadge.CustomMinimumSize * 0.5f;
		_seasonRewardBadge.Scale = Vector2.One;
		_rewardBadgePulseTween = CreateTween().SetLoops();
		_rewardBadgePulseTween.TweenProperty(_seasonRewardBadge, "scale", new Vector2(1.13f, 1.13f), 0.55f)
			.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		_rewardBadgePulseTween.TweenProperty(_seasonRewardBadge, "scale", Vector2.One, 0.55f)
			.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
	}

	private void OpenSeasonRewardModal()
	{
		RebuildSeasonRewardRows();
		OpenModalAnimated(_seasonRewardModal, _seasonRewardBackdrop, _seasonRewardDialogBox, ref _seasonRewardTween);
		if (_data != null && _data.IsOnlineSession && ApiClient.Instance != null)
		{
			_ = LoadSeasonLeaderboardAsync();
		}
	}

	private LeaderboardPageDto _serverLeaderboard;
	private bool _isLoadingLeaderboard = false;
	private bool _isClaimingSeasonReward = false;

	private async Task LoadSeasonLeaderboardAsync()
	{
		var api = ApiClient.Instance;
		if (api == null || _isLoadingLeaderboard) return;

		_isLoadingLeaderboard = true;
		try
		{
			var res = await api.GetSeasonLeaderboardAsync(page: 1, limit: 50);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (res.Success && res.Data != null)
			{
				_serverLeaderboard = res.Data;
				if (_seasonRewardModal != null && _seasonRewardModal.Visible)
				{
					RebuildSeasonRewardRows();
				}
			}
		}
		finally
		{
			_isLoadingLeaderboard = false;
		}
	}

	private void CloseSeasonRewardModal()
	{
		CloseModalAnimated(_seasonRewardModal, _seasonRewardBackdrop, _seasonRewardDialogBox, ref _seasonRewardTween);
	}

	private void OnSeasonRewardsChanged()
	{
		if (_draftPlayType == PlayMatchType.Ranked)
		{
			UpdateSeasonRewardBadge();
		}
		if (_seasonRewardModal != null && _seasonRewardModal.Visible)
		{
			RebuildSeasonRewardRows();
		}
	}

	private void RebuildSeasonRewardRows()
	{
		int curRankIdx = _data != null ? _data.CurrentSeasonRankIndex : 3;
		int rp = _data != null ? _data.CurrentRankPoints : 1850;
		int daysLeft = GameCatalog.GetSeasonDaysRemaining();
		var curTier = GameCatalog.GetRankTier(curRankIdx);

		if (_seasonRewardSummaryIcon != null) _seasonRewardSummaryIcon.Texture = LoadRankTexture(curTier.IconPath);
		if (_seasonRewardSummaryLabel != null)
		{
			int? myRank = _serverLeaderboard?.MyStanding?.Rank;
			string rankSuffix = myRank.HasValue ? $" · Hạng #{myRank.Value:N0}" : string.Empty;
			_seasonRewardSummaryLabel.Text = $"Bậc hiện tại: {curTier.Name} · {rp:N0} RP{rankSuffix}";
		}
		if (_seasonRewardCountdownLabel != null)
		{
			_seasonRewardCountdownLabel.Text = $"Còn {daysLeft} ngày kết thúc mùa";
		}

		int claimableCount = _data != null ? _data.GetClaimableSeasonRewardCount() : 0;
		if (_seasonRewardClaimAllBtn != null)
		{
			_seasonRewardClaimAllBtn.Disabled = claimableCount == 0;
			_seasonRewardClaimAllBtn.Text = claimableCount > 0 ? $"Nhận tất cả ({claimableCount})" : "Đã nhận hết";
		}

		if (_seasonRewardListVBox == null) return;
		int savedScroll = _seasonRewardScroll?.ScrollVertical ?? 0;

		foreach (Node child in _seasonRewardListVBox.GetChildren())
		{
			child.QueueFree();
		}

		int reachedRankIdx = _data != null ? Mathf.Max(_data.CurrentSeasonRankIndex, _data.HighestRankIndex) : curRankIdx;
		foreach (var tier in GameCatalog.RankTiers)
		{
			bool isCurrent = tier.Index == curRankIdx;
			bool isReached = tier.Index <= reachedRankIdx;
			bool isClaimed = _data != null && _data.IsSeasonRewardClaimed(tier.Index);
			bool canClaim = _data != null && _data.CanClaimSeasonReward(tier.Index);

			var card = new PanelContainer
			{
				SizeFlagsHorizontal = SizeFlags.ExpandFill
			};
			StyleBoxFlat rowStyle = isCurrent
				? _rewardRowCurrentStyle
				: isClaimed
					? _rewardRowClaimedStyle
					: isReached
						? _rewardRowNormalStyle
						: _rewardRowLockedStyle;
			card.AddThemeStyleboxOverride("panel", rowStyle);

			var row = new HBoxContainer();
			row.AddThemeConstantOverride("separation", 14);
			card.AddChild(row);

			var iconRect = new TextureRect
			{
				Texture = LoadRankTexture(tier.IconPath),
				CustomMinimumSize = new Vector2(58, 58),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				Modulate = isReached ? Colors.White : new Color(0.62f, 0.60f, 0.58f, 0.85f),
				MouseFilter = MouseFilterEnum.Ignore
			};
			row.AddChild(iconRect);

			var titleCol = new VBoxContainer
			{
				CustomMinimumSize = new Vector2(188, 0),
				SizeFlagsVertical = SizeFlags.ShrinkCenter
			};
			titleCol.AddThemeConstantOverride("separation", 2);
			row.AddChild(titleCol);

			var nameRow = new HBoxContainer();
			nameRow.AddThemeConstantOverride("separation", 8);
			titleCol.AddChild(nameRow);

			var nameLbl = new Label
			{
				Text = tier.Name,
				MouseFilter = MouseFilterEnum.Ignore
			};
			nameLbl.AddThemeFontOverride("font", OrcishFont);
			nameLbl.AddThemeFontSizeOverride("font_size", 26);
			nameLbl.AddThemeColorOverride("font_color", isReached ? new Color(0.32f, 0.13f, 0.04f, 1f) : new Color(0.42f, 0.34f, 0.28f, 0.9f));
			nameRow.AddChild(nameLbl);

			if (isCurrent)
			{
				var curTag = new Label
				{
					Text = "Đang giữ",
					SizeFlagsVertical = SizeFlags.ShrinkCenter,
					MouseFilter = MouseFilterEnum.Ignore
				};
				curTag.AddThemeFontOverride("font", OrcishFont);
				curTag.AddThemeFontSizeOverride("font_size", 18);
				curTag.AddThemeColorOverride("font_color", new Color(0.76f, 0.14f, 0.08f, 1f));
				nameRow.AddChild(curTag);
			}

			var rpReqLbl = new Label
			{
				Text = tier.MinRp == 0 ? "Mốc khởi đầu · 0 RP" : $"Yêu cầu: {tier.MinRp:N0} RP",
				MouseFilter = MouseFilterEnum.Ignore
			};
			rpReqLbl.AddThemeFontOverride("font", OrcishFont);
			rpReqLbl.AddThemeFontSizeOverride("font_size", 21);
			rpReqLbl.AddThemeColorOverride("font_color", new Color(0.46f, 0.28f, 0.14f, 0.92f));
			titleCol.AddChild(rpReqLbl);

			var rewardsRow = new HBoxContainer
			{
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				SizeFlagsVertical = SizeFlags.ShrinkCenter
			};
			rewardsRow.AddThemeConstantOverride("separation", 10);
			row.AddChild(rewardsRow);

			if (tier.RewardGold > 0)
			{
				var chip = BuildRewardChip(TexIconCoin, $"+{tier.RewardGold:N0}", new Color(1.0f, 0.88f, 0.38f, 1f));
				MobileUiHelper.AttachHoldTooltip(chip, $"Vàng Chợ (+{tier.RewardGold:N0})", "Dùng nâng cấp chỉ số và mua sắm tại Cửa hàng.");
				rewardsRow.AddChild(chip);
			}
			if (tier.RewardRau > 0)
			{
				var chip = BuildRewardChip(TexIconRau, $"+{tier.RewardRau:N0}", new Color(0.56f, 0.96f, 0.66f, 1f));
				MobileUiHelper.AttachHoldTooltip(chip, $"Rau Sạch (+{tier.RewardRau:N0})", "Tài nguyên quý mua nhân vật hiếm & vé rương.");
				rewardsRow.AddChild(chip);
			}
			if (tier.RewardTickets > 0)
			{
				var chip = BuildRewardChip(TexIconTicket, $"x{tier.RewardTickets}", new Color(1.0f, 0.80f, 0.95f, 1f));
				MobileUiHelper.AttachHoldTooltip(chip, $"Vé Rương May Mắn (x{tier.RewardTickets})", "Dùng mở Rương May Mắn tại mục Sự kiện.");
				rewardsRow.AddChild(chip);
			}

			var actionBtn = new Button
			{
				CustomMinimumSize = new Vector2(160, 54),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				FocusMode = FocusModeEnum.None
			};
			actionBtn.AddThemeFontOverride("font", OrcishFont);
			actionBtn.AddThemeFontSizeOverride("font_size", 24);

			if (canClaim)
			{
				actionBtn.Text = "Nhận";
				actionBtn.Disabled = false;
				actionBtn.MouseDefaultCursorShape = CursorShape.PointingHand;
				ApplyButtonStyle(actionBtn, _rewardBtnClaimStyle, Colors.White);
				actionBtn.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.22f, 0.08f, 0.85f));
				actionBtn.AddThemeConstantOverride("outline_size", 3);
				int capturedIndex = tier.Index;
				actionBtn.Pressed += () => OnClaimSingleSeasonReward(capturedIndex);
				UIButtonHelper.AttachBounceEffect(actionBtn, pressedScale: 0.96f);
			}
			else if (isClaimed)
			{
				actionBtn.Text = "Đã nhận";
				actionBtn.Disabled = true;
				actionBtn.MouseDefaultCursorShape = CursorShape.Arrow;
				ApplyButtonStyle(actionBtn, _rewardBtnDoneStyle, new Color(0.32f, 0.26f, 0.18f, 0.95f));
			}
			else
			{
				actionBtn.Text = "Chưa đạt";
				actionBtn.Disabled = true;
				actionBtn.MouseDefaultCursorShape = CursorShape.Arrow;
				ApplyButtonStyle(actionBtn, _rewardBtnLockedStyle, new Color(0.92f, 0.88f, 0.82f, 0.88f));
			}

			row.AddChild(actionBtn);
			_seasonRewardListVBox.AddChild(card);
		}

		if (_serverLeaderboard?.Items != null && _serverLeaderboard.Items.Count > 0)
		{
			var lbTitle = new Label
			{
				Text = $"Bảng Xếp Hạng {GameCatalog.CurrentSeasonName} (Top {_serverLeaderboard.Items.Count})",
				HorizontalAlignment = HorizontalAlignment.Left
			};
			lbTitle.AddThemeFontOverride("font", OrcishFont);
			lbTitle.AddThemeFontSizeOverride("font_size", 26);
			lbTitle.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.42f, 1f));
			_seasonRewardListVBox.AddChild(lbTitle);

			foreach (var entry in _serverLeaderboard.Items)
			{
				var lbCard = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
				lbCard.AddThemeStyleboxOverride("panel", entry.IsMe ? _rewardRowCurrentStyle : _rewardRowNormalStyle);

				var lbRow = new HBoxContainer();
				lbRow.AddThemeConstantOverride("separation", 12);
				lbCard.AddChild(lbRow);

				var rankLbl = new Label
				{
					Text = $"#{entry.Rank}",
					CustomMinimumSize = new Vector2(56, 0),
					HorizontalAlignment = HorizontalAlignment.Center
				};
				rankLbl.AddThemeFontOverride("font", OrcishFont);
				rankLbl.AddThemeFontSizeOverride("font_size", 24);
				rankLbl.AddThemeColorOverride("font_color", entry.Rank <= 3 ? new Color(1.0f, 0.84f, 0.25f, 1f) : new Color(0.32f, 0.24f, 0.16f, 1f));
				lbRow.AddChild(rankLbl);

				var nameLbl = new Label
				{
					Text = entry.IsMe ? $"{entry.DisplayName} (Bạn)" : entry.DisplayName,
					SizeFlagsHorizontal = SizeFlags.ExpandFill,
					ClipText = true
				};
				nameLbl.AddThemeFontOverride("font", OrcishFont);
				nameLbl.AddThemeFontSizeOverride("font_size", 25);
				nameLbl.AddThemeColorOverride("font_color", new Color(0.20f, 0.14f, 0.10f, 1f));
				lbRow.AddChild(nameLbl);

				var tierMeta = GameCatalog.GetRankTier(entry.RankTier);
				var rpLbl = new Label
				{
					Text = $"{tierMeta.Name} · {entry.RankPoints:N0} RP",
					HorizontalAlignment = HorizontalAlignment.Right
				};
				rpLbl.AddThemeFontOverride("font", OrcishFont);
				rpLbl.AddThemeFontSizeOverride("font_size", 23);
				rpLbl.AddThemeColorOverride("font_color", new Color(0.28f, 0.22f, 0.16f, 0.92f));
				lbRow.AddChild(rpLbl);

				if (!string.IsNullOrWhiteSpace(entry.PlayerId))
				{
					var capturedEntry = entry;
					lbCard.MouseFilter = MouseFilterEnum.Pass;
					lbCard.MouseDefaultCursorShape = CursorShape.PointingHand;
					lbCard.GuiInput += @event =>
					{
						bool isRelease = (@event is InputEventMouseButton mb && !mb.Pressed && mb.ButtonIndex == MouseButton.Left)
							|| (@event is InputEventScreenTouch st && !st.Pressed);
						if (!isRelease || MobileUiHelper.WasScrollDraggedRecently) return;
						PublicProfileModal.ShowForPlayer(this, capturedEntry.PlayerId, capturedEntry.DisplayName, capturedEntry.AvatarStyleIndex);
					};
				}

				_seasonRewardListVBox.AddChild(lbCard);
			}
		}

		if (_seasonRewardScroll != null && savedScroll > 0)
		{
			_seasonRewardScroll.CallDeferred(Control.MethodName.Set, ScrollContainer.PropertyName.ScrollVertical, savedScroll);
		}
	}

	private PanelContainer BuildRewardChip(Texture2D icon, string amountText, Color textColor)
	{
		var chip = new PanelContainer
		{
			MouseFilter = MouseFilterEnum.Ignore
		};
		chip.AddThemeStyleboxOverride("panel", _rewardChipStyle);

		var hbox = new HBoxContainer
		{
			MouseFilter = MouseFilterEnum.Ignore
		};
		hbox.AddThemeConstantOverride("separation", 6);
		chip.AddChild(hbox);

		if (icon != null)
		{
			var iconRect = new TextureRect
			{
				Texture = icon,
				CustomMinimumSize = new Vector2(24, 24),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			hbox.AddChild(iconRect);
		}

		var lbl = new Label
		{
			Text = amountText,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", 21);
		lbl.AddThemeColorOverride("font_color", textColor);
		hbox.AddChild(lbl);

		return chip;
	}

	private void OnClaimSingleSeasonReward(int rankIndex)
	{
		if (MobileUiHelper.WasScrollDraggedRecently) return;
		if (_data == null || _isClaimingSeasonReward) return;
		MobileUiHelper.HapticMedium();

		if (_data.IsOnlineSession && ApiClient.Instance != null)
		{
			_ = ClaimSingleSeasonRewardOnlineAsync(rankIndex);
			return;
		}

		if (_data.TryClaimSeasonReward(rankIndex, out string summary))
		{
			var tier = GameCatalog.GetRankTier(rankIndex);
			ShowToast($"Đã nhận thưởng bậc {tier.Name}: {summary}!");
		}
	}

	private void OnClaimAllSeasonRewards()
	{
		if (_data == null || _isClaimingSeasonReward) return;
		MobileUiHelper.HapticMedium();

		if (_data.IsOnlineSession && ApiClient.Instance != null)
		{
			_ = ClaimAllSeasonRewardsOnlineAsync();
			return;
		}

		int count = _data.ClaimAllAvailableSeasonRewards(out string summary);
		if (count > 0)
		{
			ShowToast($"Đã nhận {count} mốc thưởng mùa: {summary}!");
		}
	}

	private async Task ClaimSingleSeasonRewardOnlineAsync(int rankIndex)
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		_isClaimingSeasonReward = true;
		try
		{
			var res = await api.ClaimSeasonRewardAsync(rankIndex);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success && res.Data != null)
			{
				_data.ApplyServerClaimSeasonReward(res.Data, out string summary);
				var tier = GameCatalog.GetRankTier(rankIndex);
				ShowToast($"Đã nhận thưởng bậc {tier.Name}: {summary}!");
			}
			else
			{
				ShowToast(string.IsNullOrWhiteSpace(res.Message) ? "Không thể nhận thưởng bậc Xếp hạng này!" : res.Message);
			}
		}
		finally
		{
			_isClaimingSeasonReward = false;
		}
	}

	private async Task ClaimAllSeasonRewardsOnlineAsync()
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		var eligible = new List<int>();
		for (int i = 0; i < GameCatalog.RankTiers.Length; i++)
		{
			if (_data.CanClaimSeasonReward(i)) eligible.Add(i);
		}
		if (eligible.Count == 0) return;

		_isClaimingSeasonReward = true;
		if (_seasonRewardClaimAllBtn != null)
		{
			_seasonRewardClaimAllBtn.Disabled = true;
			_seasonRewardClaimAllBtn.Text = "Đang nhận...";
		}

		int claimedCount = 0;
		int totalGold = 0;
		int totalRau = 0;
		int totalTickets = 0;
		string lastError = string.Empty;

		try
		{
			foreach (int tierIndex in eligible)
			{
				var res = await api.ClaimSeasonRewardAsync(tierIndex);
				if (!IsInstanceValid(this) || !IsInsideTree()) return;

				if (res.Success && res.Data != null)
				{
					_data.ApplyServerClaimSeasonReward(res.Data, out _);
					claimedCount++;
					if (res.Data.Reward != null)
					{
						totalGold += res.Data.Reward.Coins;
						totalRau += res.Data.Reward.Rau;
						totalTickets += res.Data.Reward.GachaTickets;
					}
				}
				else
				{
					lastError = res.Message;
				}
			}

			if (claimedCount > 0)
			{
				var parts = new List<string>(3);
				if (totalGold > 0) parts.Add($"+{totalGold:N0} Vàng");
				if (totalRau > 0) parts.Add($"+{totalRau:N0} Rau");
				if (totalTickets > 0) parts.Add($"+{totalTickets} Vé");
				ShowToast($"Đã nhận {claimedCount} mốc thưởng mùa: {string.Join(" · ", parts)}!");
			}
			else if (!string.IsNullOrWhiteSpace(lastError))
			{
				ShowToast(lastError);
			}
		}
		finally
		{
			_isClaimingSeasonReward = false;
			if (IsInstanceValid(this) && IsInsideTree())
			{
				RebuildSeasonRewardRows();
			}
		}
	}

	private Texture2D LoadRankTexture(string path)
	{
		if (string.IsNullOrEmpty(path)) return null;
		if (_rankTexCache.TryGetValue(path, out var tex)) return tex;
		var loaded = ResourceLoader.Load<Texture2D>(path);
		if (loaded != null) _rankTexCache[path] = loaded;
		return loaded;
	}

	private void RebuildMapsGrid()
	{
		if (_mapsGrid == null) return;

		bool modeChanged = !_lastMapsGridTeamMode.HasValue || _lastMapsGridTeamMode.Value != _draftTeamMode;
		_lastMapsGridTeamMode = _draftTeamMode;
		int savedScroll = modeChanged ? 0 : (_mapsScroll?.ScrollVertical ?? 0);

		foreach (Node child in _mapsGrid.GetChildren())
		{
			child.QueueFree();
		}

		bool rankOnly = _draftPlayType == PlayMatchType.Ranked;
		_draftMapId = GameCatalog.ResolveMapForMode(_draftMapId, _draftTeamMode, _draftPlayType).Id;

		foreach (var map in GameCatalog.GetMapsForMode(_draftTeamMode, rankOnly))
		{
			bool isSelected = map.Id == _draftMapId && !map.IsComingSoon;
			_mapsGrid.AddChild(BuildMapCard(map, isSelected));
		}

		if (_mapsScroll != null)
		{
			_mapsScroll.CallDeferred(Control.MethodName.Set, ScrollContainer.PropertyName.ScrollVertical, savedScroll);
		}
	}

	private Control BuildMapCard(MapMeta map, bool isSelected)
	{
		var wrapper = new Control
		{
			CustomMinimumSize = new Vector2(0, 196),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Pass
		};

		// Layer 1: Ảnh bản đồ cắt bo góc nằm gọn bên trong lòng khung 9-slice
		var cardBody = new Panel
		{
			ClipChildren = ClipChildrenMode.AndDraw,
			MouseFilter = MouseFilterEnum.Ignore
		};
		cardBody.SetAnchorsPreset(LayoutPreset.FullRect);
		cardBody.OffsetLeft = 5f;
		cardBody.OffsetTop = 5f;
		cardBody.OffsetRight = -5f;
		cardBody.OffsetBottom = -5f;
		cardBody.AddThemeStyleboxOverride("panel", MakeSharpStyle(
			new Color(0.14f, 0.10f, 0.24f, 1f),
			Colors.Transparent,
			0, 10, 0, 0, 0));
		wrapper.AddChild(cardBody);

		var art = new TextureRect
		{
			Texture = LoadMapTexture(map.TexturePath),
			Modulate = map.BannerTint,
			Material = map.IsComingSoon && !string.Equals(map.Id, "map_sap_ra_mat", StringComparison.Ordinal)
				? GetLockedMapGrayMaterial()
				: null,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		art.SetAnchorsPreset(LayoutPreset.FullRect);
		cardBody.AddChild(art);

		// Layer 2: Khung viền 9-slice (gỗ mỏng khi thường, vàng sáng khi đang chọn)
		var frameTex = isSelected ? TexMapFrameSelected : TexMapFrameNormal;
		if (frameTex != null)
		{
			var frameOverlay = new NinePatchRect
			{
				Texture = frameTex,
				PatchMarginLeft = 22,
				PatchMarginTop = 22,
				PatchMarginRight = 22,
				PatchMarginBottom = 22,
				DrawCenter = false,
				MouseFilter = MouseFilterEnum.Ignore
			};
			frameOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
			wrapper.AddChild(frameOverlay);
		}

		// Layer 3: Tên bản đồ & nhãn "Đang chọn" đặt gọn vào dải tối dưới đáy thẻ
		var bottomBar = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		bottomBar.AddThemeConstantOverride("separation", 12);
		bottomBar.AnchorLeft = 0f;
		bottomBar.AnchorRight = 1f;
		bottomBar.AnchorTop = 0.70f;
		bottomBar.AnchorBottom = 1f;
		bottomBar.OffsetLeft = 24f;
		bottomBar.OffsetRight = -24f;
		bottomBar.OffsetBottom = -6f;
		wrapper.AddChild(bottomBar);

		var nameLabel = new Label
		{
			Text = map.IsComingSoon ? "Sắp ra mắt" : map.Name,
			SizeFlagsHorizontal = isSelected ? SizeFlags.ExpandFill : SizeFlags.ShrinkCenter,
			HorizontalAlignment = isSelected ? HorizontalAlignment.Left : HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		nameLabel.AddThemeFontOverride("font", OrcishFont);
		nameLabel.AddThemeFontSizeOverride("font_size", 34);
		nameLabel.AddThemeColorOverride("font_color", map.IsComingSoon ? new Color(0.94f, 0.95f, 0.98f, 0.96f) : map.TitleColor);
		nameLabel.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.92f));
		nameLabel.AddThemeConstantOverride("outline_size", 5);
		bottomBar.AddChild(nameLabel);

		if (isSelected)
		{
			var selectedLabel = new Label
			{
				Text = "Đang chọn",
				HorizontalAlignment = HorizontalAlignment.Right,
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = MouseFilterEnum.Ignore
			};
			selectedLabel.AddThemeFontOverride("font", OrcishFont);
			selectedLabel.AddThemeFontSizeOverride("font_size", 24);
			selectedLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.92f, 0.36f, 1f));
			selectedLabel.AddThemeColorOverride("font_outline_color", new Color(0.12f, 0.06f, 0f, 0.95f));
			selectedLabel.AddThemeConstantOverride("outline_size", 4);
			bottomBar.AddChild(selectedLabel);
		}

		// Ổ khóa 3D nổi hẳn ra ngoài góc trên-trái khung bản đồ (kèm bóng đổ tạo chiều sâu)
		Control lockBadge = null;
		var mapLockTex = TexMapLockIcon ?? TexLockedIcon;
		if (map.IsComingSoon && mapLockTex != null)
		{
			lockBadge = new Control
			{
				Position = new Vector2(-13f, -12f),
				Size = new Vector2(52f, 68f),
				PivotOffset = new Vector2(26f, 34f),
				Rotation = -0.15f,
				ZIndex = 2,
				MouseFilter = MouseFilterEnum.Ignore
			};

			var lockShadow = new TextureRect
			{
				Texture = mapLockTex,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				Position = new Vector2(4f, 6f),
				Size = new Vector2(52f, 68f),
				Modulate = new Color(0.02f, 0.01f, 0.05f, 0.56f),
				MouseFilter = MouseFilterEnum.Ignore
			};
			lockBadge.AddChild(lockShadow);

			var lockFace = new TextureRect
			{
				Texture = mapLockTex,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				Position = Vector2.Zero,
				Size = new Vector2(52f, 68f),
				MouseFilter = MouseFilterEnum.Ignore
			};
			lockBadge.AddChild(lockFace);
			wrapper.AddChild(lockBadge);
		}

		var clickBtn = new Button
		{
			Flat = true,
			FocusMode = FocusModeEnum.None,
			MouseFilter = MouseFilterEnum.Pass,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		clickBtn.SetAnchorsPreset(LayoutPreset.FullRect);
		var empty = new StyleBoxEmpty();
		clickBtn.AddThemeStyleboxOverride("normal", empty);
		clickBtn.AddThemeStyleboxOverride("hover", empty);
		clickBtn.AddThemeStyleboxOverride("pressed", empty);
		clickBtn.AddThemeStyleboxOverride("focus", empty);
		AudioManager.SuppressAutoClick(clickBtn);
		clickBtn.Pressed += () => OnMapClicked(map, wrapper, lockBadge);
		wrapper.AddChild(clickBtn);

		UIButtonHelper.AttachBounceEffect(clickBtn, pressedScale: 0.978f, targetControl: wrapper);
		return wrapper;
	}

	private void OnMapClicked(MapMeta map, Control cardPanel, Control lockBadge = null)
	{
		if (MobileUiHelper.WasScrollDraggedRecently) return;
		if (map.IsComingSoon)
		{
			MobileUiHelper.HapticHeavy();
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			ShakeControl(cardPanel);
			RattleLockIcon(lockBadge, baseRot: -0.15f);
			ShowToast("Bản đồ này sắp ra mắt ở bản cập nhật tới!");
			return;
		}
		if (!GameCatalog.IsMapAllowedForMode(map, _draftTeamMode))
		{
			MobileUiHelper.HapticHeavy();
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			ShakeControl(cardPanel);
			ShowToast(_draftTeamMode == TeamMode.Duo2v2
				? "Bản đồ này chỉ dành cho chế độ 1 VS 1!"
				: "Bản đồ này chỉ dành cho chế độ 2 VS 2!");
			return;
		}
		MobileUiHelper.HapticLight();
		if (_draftMapId != map.Id) AudioManager.Instance?.PlayTabSwitchSfx();
		_draftMapId = map.Id;
		RefreshAllUI(animateTabs: false);
	}

	private void UpdateBotDiffVisuals()
	{
		Color[] activeTints =
		{
			new Color(0.24f, 0.80f, 0.38f, 1f), // Dễ - Xanh lá
			new Color(0.98f, 0.76f, 0.16f, 1f), // Vừa - Vàng
			new Color(0.65f, 0.34f, 0.95f, 1f)  // Khó - Tím
		};

		for (int i = 0; i < _botDiffBtns.Length; i++)
		{
			var btn = _botDiffBtns[i];
			if (btn == null) continue;

			bool active = i == (int)_draftBotDiff;
			btn.Modulate = active ? activeTints[i] : new Color(0.84f, 0.86f, 0.90f, 1f);

			var lbl = btn.GetNodeOrNull<Label>("Label");
			if (lbl != null)
			{
				lbl.AddThemeColorOverride("font_color", active ? Colors.White : new Color(0.15f, 0.15f, 0.22f, 1f));
				lbl.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.90f));
				lbl.AddThemeConstantOverride("outline_size", active ? 4 : 0);
			}
		}
	}

	private void UpdateCustomOptionVisuals()
	{
		for (int i = 0; i < _specBtns.Length && i < GameCatalog.AllowedSpectatorPresets.Length; i++)
		{
			StylePill(_specBtns[i], _draftSpectators == GameCatalog.AllowedSpectatorPresets[i]);
		}
		UpdateInviteFriendsButton();

		UpdateRowWithCustomInput(_timeBtns, new[] { 3, 5, 7, 0 }, _draftMinutes, _editingTimeCustom, _timeInput);
		UpdateRowWithCustomInput(_redRadishBtns, new[] { 0, 3, 6, -1 }, _draftRedRadish, _editingRedCustom, _redInput);
		UpdateRowWithCustomInput(_whiteRadishBtns, new[] { 0, 2, 4, -1 }, _draftWhiteRadish, _editingWhiteCustom, _whiteInput);

		if (_consumableToggleBtn != null)
		{
			_consumableToggleBtn.Text = _draftAllowConsumables ? "Vật phẩm: Bật" : "Vật phẩm: Tắt";
			ApplyToggleStyle(_consumableToggleBtn, _draftAllowConsumables);
		}
		if (_privacyToggleBtn != null)
		{
			_privacyToggleBtn.Text = _draftIsPrivate ? "Phòng: Chỉ bạn bè" : "Phòng: Công khai";
			ApplyToggleStyle(_privacyToggleBtn, !_draftIsPrivate);
		}
	}

	private void UpdateInviteFriendsButton()
	{
		if (_inviteFriendsBtn == null) return;
		_inviteFriendsBtn.Text = "Mời bạn";
		ApplyButtonStyle(_inviteFriendsBtn, _inviteBtnStyle, Colors.White);
	}

	private void BuildFooterRoomCodeBar()
	{
		var footerRow = GetNodeOrNull<HBoxContainer>("SafeMargin/RootVBox/FooterRow");
		if (footerRow == null || _roomCodeBar != null) return;

		footerRow.Alignment = BoxContainer.AlignmentMode.Begin;
		footerRow.AddThemeConstantOverride("separation", 18);

		_roomCodeBar = new PanelContainer
		{
			Name = "RoomCodeJoinBar",
			CustomMinimumSize = new Vector2(0f, 80f),
			SizeFlagsVertical = SizeFlags.ShrinkCenter
		};
		_roomCodeBar.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.12f, 0.18f, 0.88f),
			BorderColor = new Color(0.95f, 0.82f, 0.42f, 0.56f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 18, CornerRadiusTopRight = 18, CornerRadiusBottomRight = 18, CornerRadiusBottomLeft = 18,
			ContentMarginLeft = 20f, ContentMarginRight = 14f, ContentMarginTop = 10f, ContentMarginBottom = 10f
		});

		var barRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		barRow.AddThemeConstantOverride("separation", 12);
		_roomCodeBar.AddChild(barRow);

		var lbl = new Label
		{
			Text = "ID Phòng",
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (OrcishFont != null) lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", 26);
		lbl.AddThemeColorOverride("font_color", new Color(1f, 0.93f, 0.64f, 1f));
		lbl.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.10f, 0.16f, 0.92f));
		lbl.AddThemeConstantOverride("outline_size", 4);
		barRow.AddChild(lbl);

		_roomCodeInput = new LineEdit
		{
			Name = "RoomCodeInput",
			PlaceholderText = "VD: 482915",
			CustomMinimumSize = new Vector2(226f, 58f),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MaxLength = 6,
			VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Number,
			ClearButtonEnabled = true
		};
		if (OrcishFont != null) _roomCodeInput.AddThemeFontOverride("font", OrcishFont);
		_roomCodeInput.AddThemeFontSizeOverride("font_size", 26);
		_roomCodeInput.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
		_roomCodeInput.AddThemeColorOverride("font_placeholder_color", new Color(0.66f, 0.80f, 0.82f, 0.66f));
		var inputNorm = new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.09f, 0.14f, 0.94f),
			BorderColor = new Color(0.54f, 0.82f, 0.78f, 0.56f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomRight = 12, CornerRadiusBottomLeft = 12,
			ContentMarginLeft = 16f, ContentMarginRight = 12f, ContentMarginTop = 8f, ContentMarginBottom = 8f
		};
		var inputFocus = (StyleBoxFlat)inputNorm.Duplicate();
		inputFocus.BorderColor = new Color(1f, 0.86f, 0.36f, 0.96f);
		_roomCodeInput.AddThemeStyleboxOverride("normal", inputNorm);
		_roomCodeInput.AddThemeStyleboxOverride("focus", inputFocus);
		_roomCodeInput.TextChanged += raw =>
		{
			string digits = ExtractRoomDigits(raw, 6);
			if (digits != raw)
			{
				int caret = _roomCodeInput.CaretColumn;
				_roomCodeInput.Text = digits;
				_roomCodeInput.CaretColumn = Mathf.Min(caret, digits.Length);
			}
		};
		_roomCodeInput.TextSubmitted += _ => OnJoinByRoomCodePressed();
		barRow.AddChild(_roomCodeInput);

		Button MakeFooterRoomBtn(string text, string texPath, Vector2 size, Color outline)
		{
			var btn = new Button
			{
				Text = text,
				CustomMinimumSize = size,
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			if (OrcishFont != null) btn.AddThemeFontOverride("font", OrcishFont);
			btn.AddThemeFontSizeOverride("font_size", 24);
			btn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.94f, 1f));
			btn.AddThemeColorOverride("font_outline_color", outline);
			btn.AddThemeConstantOverride("outline_size", 4);
			var tex = GD.Load<Texture2D>(texPath);
			StyleBox st = tex != null
				? new StyleBoxTexture
				{
					Texture = tex,
					TextureMarginLeft = 34f, TextureMarginTop = 12f, TextureMarginRight = 34f, TextureMarginBottom = 12f,
					ContentMarginLeft = 26f, ContentMarginRight = 26f, ContentMarginTop = 8f, ContentMarginBottom = 8f
				}
				: MobileUiHelper.CreateSoftFrostedStyle(new Color(0.10f, 0.42f, 0.48f, 0.96f), padH: 20f, padV: 8f, radius: 12);
			btn.AddThemeStyleboxOverride("normal", st);
			btn.AddThemeStyleboxOverride("hover", st);
			btn.AddThemeStyleboxOverride("pressed", st);
			btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
			return btn;
		}

		var pasteBtn = MakeFooterRoomBtn(
			"Dán",
			"res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_teal.png",
			new Vector2(124f, 58f),
			new Color(0.04f, 0.16f, 0.22f, 0.94f));
		pasteBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			string clip = ExtractRoomDigits(DisplayServer.ClipboardGet(), 6);
			if (string.IsNullOrEmpty(clip))
			{
				ShowToast("Bộ nhớ tạm chưa có mã số phòng nào!");
				return;
			}
			_roomCodeInput.Text = clip;
			ShowToast($"Đã dán mã phòng: {clip}");
		};
		barRow.AddChild(pasteBtn);

		var joinBtn = MakeFooterRoomBtn(
			"Vào phòng",
			"res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_amber.png",
			new Vector2(204f, 58f),
			new Color(0.32f, 0.14f, 0.02f, 0.95f));
		joinBtn.Pressed += OnJoinByRoomCodePressed;
		barRow.AddChild(joinBtn);

		var spacer = new Control
		{
			Name = "FooterSpacer",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore
		};

		footerRow.AddChild(_roomCodeBar);
		footerRow.AddChild(spacer);
		footerRow.MoveChild(_roomCodeBar, 0);
		footerRow.MoveChild(spacer, 1);
	}

	private void OnJoinByRoomCodePressed()
	{
		if (_roomCodeInput != null && _roomCodeInput.HasFocus()) _roomCodeInput.ReleaseFocus();
		string code = ExtractRoomDigits(_roomCodeInput?.Text, 6);
		if (string.IsNullOrEmpty(code))
		{
			MobileUiHelper.HapticHeavy();
			ShakeControl(_roomCodeBar);
			ShowToast("Hãy nhập mã phòng 6 số trước!");
			return;
		}

		MobileUiHelper.HapticMedium();
		if (_isOverlayMode)
		{
			CloseScreen();
			EmitSignal(SignalName.JoinRoomByCodeRequested, code);
		}
		else
		{
			RealtimeMatchClient.Instance?.SendCustomJoin(code);
		}
	}

	private static string ExtractRoomDigits(string raw, int maxLen = 6)
	{
		if (string.IsNullOrEmpty(raw)) return string.Empty;
		var buf = new char[Mathf.Min(raw.Length, maxLen)];
		int n = 0;
		for (int i = 0; i < raw.Length && n < maxLen; i++)
		{
			if (char.IsDigit(raw[i])) buf[n++] = raw[i];
		}
		return new string(buf, 0, n);
	}

	private void UpdateRowWithCustomInput(Button[] presetBtns, int[] presetValues, int currentValue, bool isCustomActive, LineEdit input)
	{
		for (int i = 0; i < presetBtns.Length; i++)
		{
			StylePill(presetBtns[i], !isCustomActive && currentValue == presetValues[i]);
		}

		if (input != null)
		{
			input.Visible = true;
			var style = isCustomActive ? _inputActiveStyle : _inputInactiveStyle;
			input.AddThemeStyleboxOverride("normal", style);
			input.AddThemeStyleboxOverride("focus", _inputActiveStyle);
			input.AddThemeColorOverride("font_color", isCustomActive ? new Color(1.0f, 0.90f, 0.35f, 1f) : new Color(0.95f, 0.94f, 1f, 1f));

			if (!input.HasFocus())
			{
				_suppressInputSignal = true;
				input.Text = (isCustomActive && currentValue >= 0) ? currentValue.ToString() : string.Empty;
				_suppressInputSignal = false;
			}
		}
	}

	private void StylePill(Button btn, bool active)
	{
		Color c = active ? new Color(0.20f, 0.10f, 0.04f, 1f) : new Color(0.92f, 0.90f, 0.98f, 1f);
		ApplyButtonStyle(btn, active ? _pillActive : _pillInactive, c);
	}

	private void ApplyToggleStyle(Button btn, bool isOn)
	{
		ApplyButtonStyle(btn, isOn ? _pillToggleOn : _pillToggleOff, Colors.White);
	}

	private static void ApplyButtonStyle(Button btn, StyleBox style, Color fontColor)
	{
		if (btn == null || style == null) return;
		btn.AddThemeStyleboxOverride("normal", style);
		btn.AddThemeStyleboxOverride("hover", style);
		btn.AddThemeStyleboxOverride("pressed", style);
		btn.AddThemeStyleboxOverride("disabled", style);
		btn.AddThemeStyleboxOverride("focus", style);
		btn.AddThemeColorOverride("font_color", fontColor);
		btn.AddThemeColorOverride("font_hover_color", fontColor);
		btn.AddThemeColorOverride("font_pressed_color", fontColor);
		btn.AddThemeColorOverride("font_disabled_color", fontColor);
	}

	private void OpenRulesModal()
	{
		SwitchRulesTab(_draftPlayType);
		OpenModalAnimated(_rulesModal, _rulesBackdrop, _rulesDialogBox, ref _rulesTween);
	}

	private void CloseRulesModal()
	{
		CloseModalAnimated(_rulesModal, _rulesBackdrop, _rulesDialogBox, ref _rulesTween);
	}

	private void OpenInviteModal()
	{
		if (_data != null && _data.IsOnlineSession && ApiClient.Instance != null)
		{
			if (RealtimeMatchClient.Instance != null)
			{
				RealtimeMatchClient.Instance.CustomRoomUpdated -= OnRealtimeCustomRoomUpdatedForInvite;
				RealtimeMatchClient.Instance.CustomRoomUpdated += OnRealtimeCustomRoomUpdatedForInvite;
			}
			_ = LoadOnlineInviteFriendsAsync();
		}
		RebuildInviteFriendsList();
		OpenModalAnimated(_inviteModal, _inviteBackdrop, _inviteDialogBox, ref _inviteTween);
	}

	private async Task LoadOnlineInviteFriendsAsync()
	{
		var api = ApiClient.Instance;
		if (api == null) return;

		var res = await api.GetFriendsOverviewAsync();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;

		if (res.Success && res.Data != null)
		{
			var list = new List<FriendMeta>();
			if (res.Data.Friends != null)
			{
				foreach (var dto in res.Data.Friends)
				{
					var mapped = PlayerDataManager.MapServerFriendPeer(dto);
					if (mapped != null) list.Add(mapped);
				}
			}
			_onlineInviteFriends = list;
			if (_inviteModal != null && _inviteModal.Visible)
			{
				RebuildInviteFriendsList();
			}
		}
	}

	private void OnRealtimeCustomRoomUpdatedForInvite(RealtimeCustomRoomDto room)
	{
		if (!IsInstanceValid(this) || !IsInsideTree() || room == null) return;
		if (!string.IsNullOrEmpty(_pendingOnlineInviteFriendId))
		{
			string targetId = _pendingOnlineInviteFriendId;
			string targetName = _pendingOnlineInviteFriendName;
			_pendingOnlineInviteFriendId = string.Empty;
			_pendingOnlineInviteFriendName = string.Empty;
			RealtimeMatchClient.Instance?.SendCustomInvite(targetId);
			ShowToast($"Đã tạo phòng {room.RoomCode} & mời {targetName}!");
		}
		if (_inviteRoomSummaryLabel != null)
		{
			string teamTxt = GameCatalog.GetTeamModeLabel(_draftTeamMode);
			_inviteRoomSummaryLabel.Text = $"Mã phòng: {room.RoomCode} · {teamTxt} · Thành viên: {room.Members?.Count ?? 1}/{room.MaxPlayers}";
		}
	}

	private void CloseInviteModal()
	{
		CloseModalAnimated(_inviteModal, _inviteBackdrop, _inviteDialogBox, ref _inviteTween);
	}

	private void OpenModalAnimated(Control modal, Control backdrop, Control dialogBox, ref Tween tween)
	{
		if (modal == null) return;
		modal.Visible = true;
		modal.MoveToFront();
		if (backdrop != null) backdrop.Modulate = new Color(1, 1, 1, 0);
		if (dialogBox != null)
		{
			dialogBox.PivotOffset = dialogBox.Size / 2f;
			dialogBox.Scale = new Vector2(0.88f, 0.88f);
			dialogBox.Modulate = new Color(1, 1, 1, 0);
		}

		tween?.Kill();
		tween = CreateTween().SetParallel(true);
		if (backdrop != null) tween.TweenProperty(backdrop, "modulate:a", 1f, 0.16f);
		if (dialogBox != null)
		{
			tween.TweenProperty(dialogBox, "scale", Vector2.One, 0.20f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			tween.TweenProperty(dialogBox, "modulate:a", 1f, 0.16f);
		}
	}

	private void CloseModalAnimated(Control modal, Control backdrop, Control dialogBox, ref Tween tween)
	{
		if (modal == null || !modal.Visible) return;
		AudioManager.Instance?.PlayModalCloseSfx();

		tween?.Kill();
		tween = CreateTween().SetParallel(true);
		if (backdrop != null) tween.TweenProperty(backdrop, "modulate:a", 0f, 0.14f);
		if (dialogBox != null)
		{
			dialogBox.PivotOffset = dialogBox.Size / 2f;
			tween.TweenProperty(dialogBox, "scale", new Vector2(0.90f, 0.90f), 0.14f);
			tween.TweenProperty(dialogBox, "modulate:a", 0f, 0.14f);
		}
		tween.Chain().TweenCallback(Callable.From(() => modal.Visible = false));
	}

	private static void WireBackdropClick(Control backdrop, Action onClose)
	{
		if (backdrop == null || onClose == null) return;
		backdrop.GuiInput += (@event) =>
		{
			if (MobileUiHelper.WasKeyboardDismissedThisFrame) return;
			bool isClick = @event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left;
			bool isTouch = @event is InputEventScreenTouch st && st.Pressed;
			if (isClick || isTouch)
			{
				backdrop.AcceptEvent();
				onClose();
			}
		};
	}

	private void RebuildInviteFriendsList()
	{
		if (_inviteRoomSummaryLabel != null)
		{
			string teamTxt = GameCatalog.GetTeamModeLabel(_draftTeamMode);
			string specTxt = _draftSpectators == 0 ? "Không" : $"{_draftSpectators} ghế";
			var activeCustom = RealtimeMatchClient.Instance?.ActiveCustomRoom;
			_inviteRoomSummaryLabel.Text = activeCustom != null
				? $"Mã phòng: {activeCustom.RoomCode} · {teamTxt} · Thành viên: {activeCustom.Members?.Count ?? 1}/{activeCustom.MaxPlayers}"
				: $"Chế độ: {teamTxt} · Ghế người xem: {specTxt}";
		}

		_inviteRowMap.Clear();
		if (_inviteListVBox == null) return;
		foreach (Node child in _inviteListVBox.GetChildren())
		{
			child.QueueFree();
		}

		double now = Time.GetTicksMsec() / 1000.0;
		IEnumerable<FriendMeta> sourceFriends = (_data != null && _data.IsOnlineSession)
			? _onlineInviteFriends
			: GameCatalog.SampleFriends;

		foreach (var friend in sourceFriends)
		{
			var card = new PanelContainer
			{
				SizeFlagsHorizontal = SizeFlags.ExpandFill
			};
			card.AddThemeStyleboxOverride("panel", _friendCardStyle);

			var row = new HBoxContainer();
			row.AddThemeConstantOverride("separation", 14);
			card.AddChild(row);

			Color statusColor = !friend.IsOnline
				? new Color(0.54f, 0.56f, 0.64f, 1f)
				: friend.IsInMatch
					? new Color(0.98f, 0.72f, 0.22f, 1f)
					: new Color(0.24f, 0.88f, 0.48f, 1f);

			// Avatar nhân vật (58x58) + chấm trạng thái online ở góc dưới phải
			var avatarHolder = new Control
			{
				CustomMinimumSize = new Vector2(58, 58),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				MouseFilter = MouseFilterEnum.Ignore
			};
			row.AddChild(avatarHolder);

			var avatarFrame = new PanelContainer
			{
				MouseFilter = MouseFilterEnum.Ignore
			};
			avatarFrame.SetAnchorsPreset(LayoutPreset.FullRect);
			avatarFrame.AddThemeStyleboxOverride("panel", _avatarFrameStyle);
			avatarHolder.AddChild(avatarFrame);

			var avatarTex = new TextureRect
			{
				Texture = TexFriendAvatar,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				Modulate = friend.IsOnline ? Colors.White : new Color(0.62f, 0.62f, 0.70f, 0.85f),
				MouseFilter = MouseFilterEnum.Ignore
			};
			avatarFrame.AddChild(avatarTex);

			var statusDot = new Panel
			{
				Position = new Vector2(44, 44),
				Size = new Vector2(16, 16),
				MouseFilter = MouseFilterEnum.Ignore
			};
			statusDot.AddThemeStyleboxOverride("panel", MakeSharpStyle(statusColor, new Color(0.14f, 0.08f, 0.28f, 1f), 2, 8, 0, 0, 0));
			avatarHolder.AddChild(statusDot);

			var infoVBox = new VBoxContainer
			{
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				SizeFlagsVertical = SizeFlags.ShrinkCenter
			};
			infoVBox.AddThemeConstantOverride("separation", 2);
			row.AddChild(infoVBox);

			var nameLbl = new Label
			{
				Text = friend.Name,
				MouseFilter = MouseFilterEnum.Ignore
			};
			nameLbl.AddThemeFontOverride("font", OrcishFont);
			nameLbl.AddThemeFontSizeOverride("font_size", 26);
			nameLbl.AddThemeColorOverride("font_color", friend.IsOnline ? Colors.White : new Color(0.72f, 0.70f, 0.80f, 0.9f));
			infoVBox.AddChild(nameLbl);

			var subLbl = new Label
			{
				MouseFilter = MouseFilterEnum.Ignore
			};
			subLbl.AddThemeFontOverride("font", OrcishFont);
			subLbl.AddThemeFontSizeOverride("font_size", 22);
			infoVBox.AddChild(subLbl);

			var actionBtn = new Button
			{
				CustomMinimumSize = new Vector2(164, 52),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				FocusMode = FocusModeEnum.None
			};
			actionBtn.AddThemeFontOverride("font", OrcishFont);
			actionBtn.AddThemeFontSizeOverride("font_size", 24);

			var rowUi = new InviteRowUi
			{
				Friend = friend,
				ActionBtn = actionBtn,
				SubLbl = subLbl
			};
			_inviteRowMap[friend.Id] = rowUi;
			ApplyFriendRowState(rowUi, now);

			var captured = friend;
			actionBtn.Pressed += () => OnFriendInviteClicked(captured);
			UIButtonHelper.AttachBounceEffect(actionBtn);

			row.AddChild(actionBtn);
			_inviteListVBox.AddChild(card);
		}
	}

	private void ApplyFriendRowState(InviteRowUi row, double now)
	{
		if (row?.Friend == null || row.ActionBtn == null || row.SubLbl == null) return;
		var friend = row.Friend;

		if (!friend.IsOnline || friend.IsInMatch)
		{
			Color c = friend.IsInMatch ? new Color(0.98f, 0.72f, 0.22f, 1f) : new Color(0.54f, 0.56f, 0.64f, 1f);
			string st = friend.IsInMatch ? "Đang trong trận" : "Ngoại tuyến";
			row.SubLbl.Text = $"ID: {friend.Id} · {st}";
			row.SubLbl.AddThemeColorOverride("font_color", c);

			row.ActionBtn.Disabled = false;
			row.ActionBtn.MouseDefaultCursorShape = CursorShape.PointingHand;
			row.ActionBtn.Text = friend.IsInMatch ? "Đang đấu" : "Ngoại tuyến";
			ApplyButtonStyle(row.ActionBtn, _pillInactive, new Color(0.74f, 0.72f, 0.84f, 0.9f));
			row.LastSecShown = -1;
			return;
		}

		bool wasInvited = _invitedFriendIds.Contains(friend.Id);
		double rem = _inviteCooldownEndSec.TryGetValue(friend.Id, out double endSec) ? endSec - now : 0.0;

		if (rem > 0.0)
		{
			int secLeft = Mathf.Clamp((int)Math.Ceiling(rem), 1, (int)InviteCooldownSeconds);
			row.LastSecShown = secLeft;
			row.SubLbl.Text = $"ID: {friend.Id} · Đã mời";
			row.SubLbl.AddThemeColorOverride("font_color", new Color(1.0f, 0.84f, 0.36f, 1f));

			row.ActionBtn.Disabled = true;
			row.ActionBtn.MouseDefaultCursorShape = CursorShape.Arrow;
			row.ActionBtn.Text = $"Đã mời ({secLeft}s)";
			ApplyButtonStyle(row.ActionBtn, _inviteWaitingStyle, new Color(1.0f, 0.88f, 0.45f, 0.95f));
		}
		else if (wasInvited)
		{
			row.LastSecShown = 0;
			row.SubLbl.Text = $"ID: {friend.Id} · Đã mời";
			row.SubLbl.AddThemeColorOverride("font_color", new Color(1.0f, 0.84f, 0.36f, 1f));

			row.ActionBtn.Disabled = false;
			row.ActionBtn.MouseDefaultCursorShape = CursorShape.PointingHand;
			row.ActionBtn.Text = "Mời lại";
			ApplyButtonStyle(row.ActionBtn, _inviteResendStyle, new Color(0.18f, 0.10f, 0.02f, 1f));
		}
		else
		{
			row.LastSecShown = -1;
			row.SubLbl.Text = $"ID: {friend.Id} · Trực tuyến";
			row.SubLbl.AddThemeColorOverride("font_color", new Color(0.24f, 0.88f, 0.48f, 1f));

			row.ActionBtn.Disabled = false;
			row.ActionBtn.MouseDefaultCursorShape = CursorShape.PointingHand;
			row.ActionBtn.Text = "Mời";
			ApplyButtonStyle(row.ActionBtn, _inviteBtnStyle, Colors.White);
		}
	}

	private void OnFriendInviteClicked(FriendMeta friend)
	{
		if (MobileUiHelper.WasScrollDraggedRecently) return;
		if (!friend.IsOnline)
		{
			MobileUiHelper.HapticLight();
			ShowToast($"{friend.Name} đang ngoại tuyến.");
			return;
		}
		if (friend.IsInMatch)
		{
			MobileUiHelper.HapticLight();
			ShowToast($"{friend.Name} đang trong trận.");
			return;
		}

		double now = Time.GetTicksMsec() / 1000.0;
		if (_inviteCooldownEndSec.TryGetValue(friend.Id, out double endSec) && endSec > now)
		{
			return;
		}

		MobileUiHelper.HapticMedium();

		bool firstInvite = _invitedFriendIds.Add(friend.Id);
		_inviteCooldownEndSec[friend.Id] = now + InviteCooldownSeconds;

		var rt = RealtimeMatchClient.Instance;
		if (_data != null && _data.IsOnlineSession && rt != null)
		{
			if (rt.ActiveCustomRoom == null)
			{
				_pendingOnlineInviteFriendId = friend.Id;
				_pendingOnlineInviteFriendName = friend.Name;
				var customCfg = new Dictionary<string, object>
				{
					["spectatorCount"] = _draftSpectators,
					["matchMinutes"] = _draftMinutes,
					["startingRedRadish"] = _draftRedRadish,
					["startingWhiteRadish"] = _draftWhiteRadish,
					["allowConsumables"] = _draftAllowConsumables,
					["isPrivate"] = _draftIsPrivate
				};
				rt.SendCustomCreate(_draftTeamMode, _draftMapId, customCfg);
				ShowToast($"Đang tạo phòng Custom & mời {friend.Name}...");
			}
			else
			{
				rt.SendCustomInvite(friend.Id);
				ShowToast(firstInvite
					? $"Đã gửi lời mời vào phòng {rt.ActiveCustomRoom.RoomCode} tới {friend.Name}!"
					: $"Đã gửi lại lời mời tới {friend.Name}!");
			}
		}
		else
		{
			ShowToast(firstInvite
				? $"Đã gửi lời mời tới {friend.Name}!"
				: $"Đã gửi lại lời mời tới {friend.Name}!");
		}

		if (_inviteRowMap.TryGetValue(friend.Id, out var row))
		{
			ApplyFriendRowState(row, now);
		}
	}

	private void SwitchRulesTab(PlayMatchType tab)
	{
		for (int i = 0; i < _rulesTabBtns.Length; i++)
		{
			var btn = _rulesTabBtns[i];
			if (btn == null) continue;
			bool active = i == (int)tab;
			Color c = active ? Colors.White : new Color(0.96f, 0.91f, 0.82f, 0.94f);
			ApplyButtonStyle(btn, active ? _rulesTabActive : _rulesTabInactive, c);
			btn.AddThemeColorOverride("font_outline_color", active ? new Color(0.28f, 0.10f, 0.02f, 0.88f) : new Color(0.22f, 0.12f, 0.05f, 0.78f));
		}

		if (_rulesBodyTitle == null || _rulesBodyLabel == null) return;
		switch (tab)
		{
			case PlayMatchType.Ranked:
				_rulesBodyTitle.Text = $"Thể lệ Đấu Xếp hạng · {GameCatalog.CurrentSeasonName}";
				int reqLvRule = _data?.EffectiveRankRequiredLevel ?? PlayerDataManager.RankRequiredLevel;
				_rulesBodyLabel.Text =
					$"• Mở khóa khi tài khoản đạt từ Cấp {reqLvRule} trở lên.\n" +
					"• Tính điểm RP sau mỗi trận qua 7 bậc (Đồng → Thách Đấu) và nhận thưởng từng mốc trong Mùa 1.\n" +
					"• Chỉ áp dụng bản đồ chuẩn thi đấu · Củ cải Đỏ (3s) & Trắng (5s) hồi theo chuẩn.";
				break;
			case PlayMatchType.Bot:
				_rulesBodyTitle.Text = "Thể lệ Đấu với máy";
				_rulesBodyLabel.Text =
					"• Chọn thoải mái mọi chế độ (1 VS 1, 2 VS 2) và toàn bộ bản đồ đã mở.\n" +
					"• Điều chỉnh độ khó máy: Dễ (Xanh lá), Vừa (Vàng) hoặc Khó (Tím).\n" +
					"• Ra quân bằng Củ cải Đỏ & Trắng, hạ địch nhận Tiền lẻ trong trận.";
				break;
			case PlayMatchType.Custom:
				_rulesBodyTitle.Text = "Thể lệ Phòng Tùy Chỉnh (Custom)";
				_rulesBodyLabel.Text =
					$"• Ghế người xem giới hạn tối đa {GameCatalog.MaxCustomSpectators} ghế để tránh nghẽn phòng; hỗ trợ nút Mời bạn trực tiếp.\n" +
					"• Tự do chỉnh hoặc tự nhập thời gian trận, Củ cải Đỏ và Củ cải Trắng đầu trận (kể cả Không giới hạn).\n" +
					"• Bật/tắt vật phẩm và chọn phòng Công khai hoặc Chỉ bạn bè.";
				break;
			default:
				_rulesBodyTitle.Text = "Thể lệ Đấu Thường";
				_rulesBodyLabel.Text =
					"• Không tính hoặc trừ điểm Xếp hạng.\n" +
					"• Trong trận tích lũy Củ cải Đỏ (3s/1) & Trắng (5s/1) để gọi nhân vật ra trận, hạ địch nhận Vàng.\n" +
					"• Mở toàn bộ bản đồ đấu thường.";
				break;
		}
	}

	private void OnConfirmPressed()
	{
		if (_draftPlayType == PlayMatchType.Ranked && (_data == null || !_data.IsRankedUnlocked))
		{
			MobileUiHelper.HapticHeavy();
			ShakeControl(_confirmBtn);
			int reqLvConfirm = _data?.EffectiveRankRequiredLevel ?? PlayerDataManager.RankRequiredLevel;
			ShowToast($"Chỉ mở khi bạn đạt Cấp {reqLvConfirm}!");
			return;
		}

		MobileUiHelper.HapticMedium();

		_draftMapId = GameCatalog.ResolveMapForMode(_draftMapId, _draftTeamMode, _draftPlayType).Id;

		_data?.SetMatchConfiguration(
			_draftPlayType,
			_draftTeamMode,
			_draftMapId,
			_draftBotDiff,
			_draftSpectators,
			_draftMinutes,
			_draftRedRadish,
			_draftWhiteRadish,
			_draftAllowConsumables,
			_draftIsPrivate);

		EmitSignal(SignalName.SelectionConfirmed);
		CloseScreen();
		EmitSignal(SignalName.EnterRoomRequested);
	}

	public bool HandleBackRequest()
	{
		if (!Visible) return false;
		if (_seasonRewardModal != null && _seasonRewardModal.Visible)
		{
			CloseSeasonRewardModal();
			return true;
		}
		if (_inviteModal != null && _inviteModal.Visible)
		{
			CloseInviteModal();
			return true;
		}
		if (_rulesModal != null && _rulesModal.Visible)
		{
			CloseRulesModal();
			return true;
		}
		OnBackPressed();
		return true;
	}

	public override void _Notification(int what)
	{
		if (what == (int)NotificationWMGoBackRequest && Visible && MobileUiHelper.TryConsumeBackRequest())
		{
			HandleBackRequest();
		}
	}

	private void OnBackPressed()
	{
		CloseScreen();
	}

	private void CloseScreen()
	{
		if (!_isOverlayMode)
		{
			GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
			return;
		}

		_modalTween?.Kill();
		_modalTween = CreateTween();
		_modalTween.TweenProperty(this, "modulate:a", 0f, 0.14f);
		_modalTween.TweenCallback(Callable.From(() =>
		{
			Visible = false;
			EmitSignal(SignalName.Closed);
		}));
	}

	private void ShowToast(string message)
	{
		if (_toastBanner != null) _toastBanner.Visible = false;
		MobileUiHelper.ShowCenterToast(this, message);
	}

	private void ShakeControl(Control target)
	{
		if (target == null) return;
		float startX = target.Position.X;
		var tw = CreateTween();
		tw.TweenProperty(target, "position:x", startX - 8f, 0.04f);
		tw.TweenProperty(target, "position:x", startX + 8f, 0.04f);
		tw.TweenProperty(target, "position:x", startX - 5f, 0.04f);
		tw.TweenProperty(target, "position:x", startX, 0.04f);
	}

	private void RattleLockIcon(Control lockIcon, float baseRot = -0.45f)
	{
		if (lockIcon == null || !lockIcon.Visible) return;
		lockIcon.PivotOffset = lockIcon.Size * 0.5f;
		var tw = CreateTween();
		tw.TweenProperty(lockIcon, "rotation", baseRot - 0.18f, 0.045f);
		tw.TweenProperty(lockIcon, "rotation", baseRot + 0.20f, 0.055f);
		tw.TweenProperty(lockIcon, "rotation", baseRot - 0.10f, 0.045f);
		tw.TweenProperty(lockIcon, "rotation", baseRot, 0.05f);
	}

	private Texture2D LoadMapTexture(string path)
	{
		if (string.IsNullOrEmpty(path)) return null;
		if (_mapTexCache.TryGetValue(path, out var tex)) return tex;
		var loaded = ResourceLoader.Load<Texture2D>(path);
		if (loaded != null) _mapTexCache[path] = loaded;
		return loaded;
	}
}
