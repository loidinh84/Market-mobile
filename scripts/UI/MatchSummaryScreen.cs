using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Màn hình Tổng kết trận đấu (Chiến thắng / Thất bại) hiển thị bảng chỉ số MVP/SVP,
/// tiến độ Xếp hạng + EXP, Phần thưởng nhận được và nút Về sảnh / Chơi tiếp (Thử lại).
/// </summary>
public partial class MatchSummaryScreen : Control
{
	private const string SummaryBase = "res://assets/sprites/ui/victory_lose/summary/";
	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/Nunito-ExtraBold.ttf");

	private static readonly Color ColorWinTitle = new(1f, 0.94f, 0.72f, 1f);
	private static readonly Color ColorWinOutline = new(0.28f, 0.08f, 0.02f, 0.96f);
	private static readonly Color ColorWinSubtitle = new(0.98f, 0.91f, 0.78f, 0.94f);
	private static readonly Color ColorLoseTitle = new(0.95f, 0.98f, 1f, 1f);
	private static readonly Color ColorLoseOutline = new(0.08f, 0.14f, 0.22f, 0.96f);
	private static readonly Color ColorLoseSubtitle = new(0.88f, 0.78f, 0.78f, 0.94f);
	private static readonly Color ColorPositive = new(0.55f, 0.96f, 0.44f, 1f);
	private static readonly Color ColorNegative = new(1.0f, 0.44f, 0.40f, 1f);

	private PlayerDataManager _data;

	private TextureRect _bannerBg;
	private TextureRect _headerIcon;
	private Label _titleLabel;
	private Label _subtitleLabel;

	private ScrollContainer _mainContentScroll;
	private VBoxContainer _mainContent;
	private Control _tableHeaderBar;
	private VBoxContainer _rowsVBox;
	private Control _bottomCardsRow;
	private PanelContainer _rankCard;
	private PanelContainer _rewardsCard;
	private VBoxContainer _rankVBox;
	private Control _rankInfoRow;
	private Label _rankSectionTitle;
	private Control _slotsRow;
	private StyleBox _styleBottomCardNormal;
	private StyleBox _styleBottomCardCompact;
	private StyleBox _styleRewardSlotNormal;
	private StyleBox _styleRewardSlotCompact;
	private Action _applySafeAreaAction;
	private bool _isCompactSummaryLayout = false;

	private TextureRect _rankBadgeIcon;
	private Label _rankNameLabel;
	private Label _rankPointsLabel;
	private Label _rankDeltaLabel;
	private Label _expProgressText;
	private Label _expGainLabel;
	private TextureProgressBar _expBar;

	private VBoxContainer _rewardsVBox;
	private Label _rewardsSectionTitle;
	private PanelContainer _partyBonusBanner;
	private Label _partyBonusLabel;
	private PanelContainer _milestoneBonusBanner;
	private Label _milestoneBonusLabel;
	private Control _colUnitsHeader;
	private Control _colKillsHeader;
	private Control _colDamageHeader;
	private Control _colMarketHeader;
	private Control _colRankHeader;
	private Control _colLikeHeaderSpacer;
	private Control _coinsSlot;
	private Control _rauSlot;
	private Control _rankSlot;
	private PanelContainer _ticketSlot;
	private Label _ticketAmountLabel;
	private PanelContainer _bonusItemSlot;
	private TextureRect _bonusItemIcon;
	private Label _bonusItemAmountLabel;
	private PanelContainer _heroUnlockSlot;
	private TextureRect _heroUnlockIcon;
	private Label _heroUnlockAmountLabel;
	private Label _coinsAmountLabel;
	private Label _rauAmountLabel;
	private TextureRect _rankRewardIcon;
	private Label _rankRewardAmountLabel;
	private string _shownUnlockShowcaseMatchKey = string.Empty;

	private Button _homeBtn;
	private Button _rematchDuoBtn;
	private PanelContainer _matchStatusStrip;
	private Label _allyBaseHpValLabel;
	private Label _enemyBaseHpValLabel;
	private Label _totalUnitsValLabel;

	private bool _isHistoryMode = false;
	private MatchSummaryData _currentSummary;
	private MatchSummaryData _historySummaryOverride;
	private Action _onHistoryBackCallback;
	private readonly HashSet<string> _likedPlayerKeys = new(StringComparer.OrdinalIgnoreCase);
	private readonly HashSet<string> _friendRequestedPlayerKeys = new(StringComparer.OrdinalIgnoreCase);
	private readonly HashSet<string> _reportedPlayerKeys = new(StringComparer.OrdinalIgnoreCase);
	private string _likedMatchId = string.Empty;
	private Control _activeReportBackdrop;

	/// <summary>
	/// Cấu hình MatchSummaryScreen ở chế độ trang Chi tiết lịch sử trận đấu (toàn màn hình, bấm Quay lại trả về danh sách lịch sử).
	/// </summary>
	public void ConfigureForHistory(MatchSummaryData historySummary, Action onBack)
	{
		_isHistoryMode = true;
		_historySummaryOverride = historySummary;
		_onHistoryBackCallback = onBack;
		if (IsInsideTree() && _rowsVBox != null)
		{
			if (_homeBtn != null) _homeBtn.Text = "Quay lại";
			if (_rematchDuoBtn != null) _rematchDuoBtn.Visible = false;
			RenderSummary(_historySummaryOverride, animateEntry: true);
		}
	}

	private Texture2D _texBannerWin;
	private Texture2D _texBannerLose;
	private Texture2D _texIconTrophy;
	private Texture2D _texIconDefeatShield;
	private Texture2D _texBadgeMvp;
	private Texture2D _texBadgeSvp;
	private Texture2D _texBadgeStarGreen;
	private Texture2D _texArrowUpGreen;
	private Texture2D _texArrowDownRed;
	private Texture2D _texFrameAvatarGold;
	private Texture2D _texFrameAvatarSlate;

	private StyleBoxTexture _styleRowMvp;
	private StyleBoxTexture _styleRowNormal;
	private StyleBoxTexture _styleRowDefeatNormal;
	private StyleBoxTexture _styleRowDefeatSelf;
	private StyleBoxTexture _styleRowMvpCompact;
	private StyleBoxTexture _styleRowNormalCompact;
	private StyleBoxTexture _styleRowDefeatNormalCompact;
	private StyleBoxTexture _styleRowDefeatSelfCompact;

	public override void _Ready()
	{
		if (!_isHistoryMode) AudioManager.Instance?.PlayBgm("summary");
		MobileUiHelper.ConfigureMobileBackNavigation(this);
		MobileUiHelper.SetKeepScreenOn(false);
		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");

		LoadAssets();
		BindNodes();
		BuildMatchStatusStrip();
		BindSignals();

		if (!_isHistoryMode && _data != null)
		{
			_data.MatchSummaryUpdated += OnMatchSummaryUpdated;
		}
		if (_isHistoryMode && _homeBtn != null)
		{
			_homeBtn.Text = "Quay lại";
		}

		UIButtonHelper.AttachToAllButtons(this);

		var headerBanner = GetNodeOrNull<Control>("HeaderBanner");
		var actionsRow = GetNodeOrNull<Control>("ActionsRow");
		WrapMainContentInScroll();

		float baseHeaderLeft = headerBanner?.OffsetLeft ?? 0f;
		float baseHeaderRight = headerBanner?.OffsetRight ?? 1020f;
		float baseHeaderTop = headerBanner?.OffsetTop ?? 24f;
		float baseHeaderBottom = headerBanner?.OffsetBottom ?? 198f;
		const float baseMainLeft = 84f;
		const float baseMainRight = -84f;
		const float baseMainTop = 216f;
		const float baseMainBottom = -114f;
		float baseActionsLeft = actionsRow?.OffsetLeft ?? -840f;
		const float baseActionsRight = -84f;
		float baseActionsTop = actionsRow?.OffsetTop ?? -104f;
		float baseActionsBottom = actionsRow?.OffsetBottom ?? -16f;

		void ApplySummarySafeArea()
		{
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			Vector4 safe = MarketMobile.Utils.MobileUiHelper.GetSafeAreaMargins(this);
			float headerLeftExtra = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 28f, extraGap: 8f, maxExtra: 90f);
			float topExtra = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.Y, builtInMargin: 20f, extraGap: 4f, maxExtra: 20f);
			float bottomExtra = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.W, builtInMargin: 18f, extraGap: 6f, maxExtra: 32f);
			float sideLeftExtra = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 84f, extraGap: 6f, maxExtra: 64f);
			float sideRightExtra = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 84f, extraGap: 6f, maxExtra: 64f);

			float effectiveHeaderTop = (_isCompactSummaryLayout ? 12f : baseHeaderTop) + topExtra;
			float effectiveHeaderBottom = (_isCompactSummaryLayout ? 142f : baseHeaderBottom) + topExtra;
			float effectiveMainTop = (_isCompactSummaryLayout ? 154f : baseMainTop) + topExtra;
			float effectiveMainBottom = (_isCompactSummaryLayout ? -108f : baseMainBottom) - bottomExtra;

			if (headerBanner != null && IsInstanceValid(headerBanner))
			{
				// Giữ dải banner áp sát mép trái màn hình (x=0), chỉ dịch nội dung bên trong né camera đục lỗ
				headerBanner.OffsetLeft = baseHeaderLeft;
				headerBanner.OffsetRight = (_isCompactSummaryLayout ? 860f : baseHeaderRight) + headerLeftExtra;
				headerBanner.OffsetTop = effectiveHeaderTop;
				headerBanner.OffsetBottom = effectiveHeaderBottom;
				var headerHBox = headerBanner.GetNodeOrNull<Control>("HeaderHBox");
				if (headerHBox != null)
				{
					headerHBox.OffsetLeft = 42f + headerLeftExtra;
				}
			}
			Control contentContainer = (Control)_mainContentScroll ?? _mainContent;
			if (contentContainer != null && IsInstanceValid(contentContainer))
			{
				contentContainer.OffsetLeft = baseMainLeft + sideLeftExtra;
				contentContainer.OffsetRight = baseMainRight - sideRightExtra;
				contentContainer.OffsetTop = effectiveMainTop;
				contentContainer.OffsetBottom = effectiveMainBottom;
			}
			if (actionsRow != null && IsInstanceValid(actionsRow))
			{
				actionsRow.OffsetLeft = baseActionsLeft - sideRightExtra;
				actionsRow.OffsetRight = baseActionsRight - sideRightExtra;
				actionsRow.OffsetTop = (_isCompactSummaryLayout ? -94f : baseActionsTop) - bottomExtra;
				actionsRow.OffsetBottom = (_isCompactSummaryLayout ? -12f : baseActionsBottom) - bottomExtra;
			}
			if (_matchStatusStrip != null && IsInstanceValid(_matchStatusStrip))
			{
				_matchStatusStrip.OffsetLeft = -(680f + sideRightExtra);
				_matchStatusStrip.OffsetRight = -(84f + sideRightExtra);
				_matchStatusStrip.OffsetTop = (_isCompactSummaryLayout ? 28f : 62f) + topExtra;
				_matchStatusStrip.OffsetBottom = (_isCompactSummaryLayout ? 128f : 162f) + topExtra;
			}
		}
		_applySafeAreaAction = ApplySummarySafeArea;
		ApplySummarySafeArea();
		MarketMobile.Utils.MobileUiHelper.WatchSafeArea(this, ApplySummarySafeArea);

		var summary = _isHistoryMode && _historySummaryOverride != null
			? _historySummaryOverride
			: (_data?.LastMatchSummary ?? BuildFallbackSummary());
		RenderSummary(summary, animateEntry: true);
	}

	public override void _Notification(int what)
	{
		if (what == (int)NotificationWMGoBackRequest && IsInsideTree() && MobileUiHelper.TryConsumeBackRequest())
		{
			if (MobileUiHelper.TryDismissTopGlobalOverlay(this)) return;
			if (_activeReportBackdrop != null && IsInstanceValid(_activeReportBackdrop))
			{
				_activeReportBackdrop.QueueFree();
				_activeReportBackdrop = null;
				MobileUiHelper.HapticLight();
				return;
			}
			OnHomePressed();
		}
	}

	public override void _ExitTree()
	{
		if (_data != null)
		{
			_data.MatchSummaryUpdated -= OnMatchSummaryUpdated;
		}
	}

	private void LoadAssets()
	{
		_texBannerWin = GD.Load<Texture2D>(SummaryBase + "panels/banner_victory_header.png");
		_texBannerLose = GD.Load<Texture2D>(SummaryBase + "panels/banner_defeat_header.png");
		_texIconTrophy = GD.Load<Texture2D>(SummaryBase + "icons/icon_trophy_gold.png");
		_texIconDefeatShield = GD.Load<Texture2D>(SummaryBase + "icons/icon_defeat_shield.png");
		_texBadgeMvp = GD.Load<Texture2D>(SummaryBase + "icons/badge_mvp_ribbon.png");
		_texBadgeSvp = GD.Load<Texture2D>(SummaryBase + "icons/badge_svp_ribbon.png");
		_texBadgeStarGreen = GD.Load<Texture2D>(SummaryBase + "icons/badge_star_green.png");
		_texArrowUpGreen = GD.Load<Texture2D>(SummaryBase + "icons/icon_arrow_up_green.png");
		_texArrowDownRed = GD.Load<Texture2D>(SummaryBase + "icons/icon_arrow_down_red.png");
		_texFrameAvatarGold = GD.Load<Texture2D>(SummaryBase + "controls/frame_avatar_gold.png");
		_texFrameAvatarSlate = GD.Load<Texture2D>(SummaryBase + "controls/frame_avatar_slate.png");

		_styleRowMvp = CreateRowStyle(SummaryBase + "panels/row_player_mvp.png");
		_styleRowNormal = CreateRowStyle(SummaryBase + "panels/row_player_normal.png");
		_styleRowDefeatNormal = CreateRowStyle(SummaryBase + "panels/row_player_defeat_normal.png");
		_styleRowDefeatSelf = CreateRowStyle(SummaryBase + "panels/row_player_defeat_self.png");

		_styleRowMvpCompact = CreateRowStyle(SummaryBase + "panels/row_player_mvp.png", padV: 9f);
		_styleRowNormalCompact = CreateRowStyle(SummaryBase + "panels/row_player_normal.png", padV: 9f);
		_styleRowDefeatNormalCompact = CreateRowStyle(SummaryBase + "panels/row_player_defeat_normal.png", padV: 9f);
		_styleRowDefeatSelfCompact = CreateRowStyle(SummaryBase + "panels/row_player_defeat_self.png", padV: 9f);

		// Dùng StyleBoxFlat sắc nét (viền mỏng đồng tone với HeaderBar) thay cho 9-slice viền dày bị mờ mipmap & nén méo
		static StyleBoxFlat MakeBottomCardStyle(float padH, float padV) => new()
		{
			BgColor = new Color(0.05f, 0.21f, 0.26f, 0.94f),
			BorderColor = new Color(0.32f, 0.66f, 0.68f, 0.72f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 3,
			CornerRadiusTopLeft = 16,
			CornerRadiusTopRight = 16,
			CornerRadiusBottomRight = 16,
			CornerRadiusBottomLeft = 16,
			ContentMarginLeft = padH,
			ContentMarginTop = padV,
			ContentMarginRight = padH,
			ContentMarginBottom = padV
		};
		static StyleBoxFlat MakeRewardSlotStyle(float padH, float padV) => new()
		{
			BgColor = new Color(0.04f, 0.16f, 0.21f, 0.95f),
			BorderColor = new Color(0.95f, 0.77f, 0.34f, 0.94f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 3,
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomRight = 14,
			CornerRadiusBottomLeft = 14,
			ContentMarginLeft = padH,
			ContentMarginTop = padV,
			ContentMarginRight = padH,
			ContentMarginBottom = padV
		};
		_styleBottomCardNormal = MakeBottomCardStyle(26f, 18f);
		_styleBottomCardCompact = MakeBottomCardStyle(24f, 16f);
		_styleRewardSlotNormal = MakeRewardSlotStyle(14f, 12f);
		_styleRewardSlotCompact = MakeRewardSlotStyle(12f, 10f);
	}

	private void WrapMainContentInScroll()
	{
		if (_mainContent == null || _mainContentScroll != null) return;

		int childIndex = _mainContent.GetIndex();
		_mainContentScroll = new ScrollContainer
		{
			Name = "MainContentScroll",
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
			ClipContents = true,
			FollowFocus = false
		};
		_mainContentScroll.SetAnchorsPreset(LayoutPreset.FullRect);
		AddChild(_mainContentScroll);
		MoveChild(_mainContentScroll, childIndex);

		RemoveChild(_mainContent);
		_mainContent.SetAnchorsPreset(LayoutPreset.TopWide);
		_mainContent.OffsetLeft = 0f;
		_mainContent.OffsetTop = 0f;
		_mainContent.OffsetRight = 0f;
		_mainContent.OffsetBottom = 0f;
		_mainContent.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_mainContent.SizeFlagsVertical = SizeFlags.ShrinkBegin;
		_mainContentScroll.AddChild(_mainContent);
		_mainContent.AddChild(new Control
		{
			Name = "BottomScrollPad",
			CustomMinimumSize = new Vector2(0, 10),
			MouseFilter = MouseFilterEnum.Ignore
		});

		MobileUiHelper.AttachAutoHideSmoothScrollbar(_mainContentScroll);
		MobileUiHelper.AttachElasticOverscroll(_mainContentScroll);
	}

	private static StyleBoxTexture CreateRowStyle(string path, float padV = 14f) => new()
	{
		Texture = GD.Load<Texture2D>(path),
		TextureMarginLeft = 26,
		TextureMarginTop = 22,
		TextureMarginRight = 26,
		TextureMarginBottom = 22,
		ContentMarginLeft = 28,
		ContentMarginTop = padV,
		ContentMarginRight = 24,
		ContentMarginBottom = padV
	};

	private void BindNodes()
	{
		_bannerBg = GetNodeOrNull<TextureRect>("HeaderBanner/BannerBg");
		_headerIcon = GetNodeOrNull<TextureRect>("HeaderBanner/HeaderHBox/HeaderIcon");
		_titleLabel = GetNodeOrNull<Label>("HeaderBanner/HeaderHBox/TextVBox/TitleLabel");
		_subtitleLabel = GetNodeOrNull<Label>("HeaderBanner/HeaderHBox/TextVBox/SubtitleLabel");

		_mainContent = GetNodeOrNull<VBoxContainer>("MainContent");
		_tableHeaderBar = GetNodeOrNull<Control>("MainContent/TableHeaderBar");
		_rowsVBox = GetNodeOrNull<VBoxContainer>("MainContent/RowsVBox");
		_bottomCardsRow = GetNodeOrNull<Control>("MainContent/BottomCardsRow");
		_colUnitsHeader = GetNodeOrNull<Control>("MainContent/TableHeaderBar/HeaderCols/ColUnits");
		_colKillsHeader = GetNodeOrNull<Control>("MainContent/TableHeaderBar/HeaderCols/ColKills");
		_colDamageHeader = GetNodeOrNull<Control>("MainContent/TableHeaderBar/HeaderCols/ColDamage");
		_colMarketHeader = GetNodeOrNull<Control>("MainContent/TableHeaderBar/HeaderCols/ColMarket");
		_colRankHeader = GetNodeOrNull<Control>("MainContent/TableHeaderBar/HeaderCols/ColRank");
		if (GetNodeOrNull<HBoxContainer>("MainContent/TableHeaderBar/HeaderCols") is HBoxContainer headerCols)
		{
			_colLikeHeaderSpacer = new Control
			{
				Name = "ColLikeSpacer",
				CustomMinimumSize = new Vector2(226, 0),
				Visible = false,
				MouseFilter = MouseFilterEnum.Ignore
			};
			headerCols.AddChild(_colLikeHeaderSpacer);
		}

		_rankCard = GetNodeOrNull<PanelContainer>("MainContent/BottomCardsRow/RankCard");
		_rewardsCard = GetNodeOrNull<PanelContainer>("MainContent/BottomCardsRow/RewardsCard");
		_rankVBox = GetNodeOrNull<VBoxContainer>("MainContent/BottomCardsRow/RankCard/RankVBox");
		_rankInfoRow = GetNodeOrNull<Control>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow");
		_rankSectionTitle = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/SectionTitle");
		if (_bottomCardsRow != null) _bottomCardsRow.SizeFlagsVertical = SizeFlags.ShrinkBegin;
		if (_rankInfoRow != null) _rankInfoRow.SizeFlagsVertical = SizeFlags.ShrinkCenter;
		_rankBadgeIcon = GetNodeOrNull<TextureRect>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankBadgeIcon");
		_rankNameLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankTextVBox/RankNameLabel");
		_rankPointsLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankTextVBox/RankPointsRow/RankPointsLabel");
		_rankDeltaLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankTextVBox/RankPointsRow/RankDeltaLabel");
		_expProgressText = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/ExpVBox/ExpHeaderRow/ExpProgressText");
		_expGainLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/ExpVBox/ExpHeaderRow/ExpGainLabel");
		_expBar = GetNodeOrNull<TextureProgressBar>("MainContent/BottomCardsRow/RankCard/RankVBox/ExpVBox/ExpBar");

		_rewardsVBox = GetNodeOrNull<VBoxContainer>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox");
		_rewardsSectionTitle = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SectionTitle");
		_slotsRow = GetNodeOrNull<Control>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow");
		BuildPartyBonusBanner();
		_coinsSlot = GetNodeOrNull<Control>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow/CoinsSlot");
		_rauSlot = GetNodeOrNull<Control>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow/RauSlot");
		_rankSlot = GetNodeOrNull<Control>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow/RankSlot");
		_coinsAmountLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow/CoinsSlot/VBox/AmountLabel");
		_rauAmountLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow/RauSlot/VBox/AmountLabel");
		_rankRewardIcon = GetNodeOrNull<TextureRect>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow/RankSlot/VBox/Icon");
		_rankRewardAmountLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow/RankSlot/VBox/AmountLabel");

		// Chỉ giữ Hình ảnh + Số lượng gọn gàng trong thẻ quà; đè giữ để xem tên & chi tiết
		ConfigureCompactRewardSlot(_coinsSlot, "Vàng Chợ", "Tiền tệ chính dùng mua nhân vật, vật phẩm & nâng cấp chỉ số.");
		ConfigureCompactRewardSlot(_rauSlot, "Rau Sạch", "Tài nguyên quý dùng đổi nhân vật hiếm, vé rương & Chợ Phiên.");
		ConfigureCompactRewardSlot(_rankSlot, "Điểm Hạng (RP)", "Điểm tích lũy thăng bậc Xếp Hạng trong Mùa giải hiện tại.");
		BuildExtraRewardSlots();

		_homeBtn = GetNodeOrNull<Button>("ActionsRow/HomeBtn");
		BuildRematchDuoButton();
	}

	private void BuildRematchDuoButton()
	{
		if (GetNodeOrNull<HBoxContainer>("ActionsRow") is not HBoxContainer actionsRow) return;

		var amberTex = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_amber.png");
		StyleBox MakeRematchStyle(Color modulate)
		{
			if (amberTex != null)
			{
				return new StyleBoxTexture
				{
					Texture = amberTex,
					TextureMarginLeft = 36f,
					TextureMarginRight = 36f,
					TextureMarginTop = 18f,
					TextureMarginBottom = 18f,
					ContentMarginLeft = 36f,
					ContentMarginRight = 36f,
					ContentMarginTop = 14f,
					ContentMarginBottom = 13f,
					ModulateColor = modulate
				};
			}
			return new StyleBoxFlat
			{
				BgColor = new Color(0.86f, 0.54f, 0.10f, 0.98f) * modulate,
				BorderColor = new Color(1.0f, 0.86f, 0.42f, 0.96f),
				BorderWidthLeft = 2,
				BorderWidthTop = 2,
				BorderWidthRight = 2,
				BorderWidthBottom = 3,
				CornerRadiusTopLeft = 18,
				CornerRadiusTopRight = 18,
				CornerRadiusBottomRight = 18,
				CornerRadiusBottomLeft = 18,
				ContentMarginLeft = 32,
				ContentMarginRight = 32,
				ContentMarginTop = 12,
				ContentMarginBottom = 12
			};
		}

		_rematchDuoBtn = new Button
		{
			Name = "RematchDuoBtn",
			Text = "Chơi tiếp tổ đội",
			CustomMinimumSize = new Vector2(348, 92),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand,
			Visible = false
		};
		if (OrcishFont != null) _rematchDuoBtn.AddThemeFontOverride("font", OrcishFont);
		_rematchDuoBtn.AddThemeFontSizeOverride("font_size", 32);
		_rematchDuoBtn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.94f, 1f));
		_rematchDuoBtn.AddThemeColorOverride("font_hover_color", Colors.White);
		_rematchDuoBtn.AddThemeColorOverride("font_pressed_color", new Color(1f, 0.95f, 0.82f, 1f));
		_rematchDuoBtn.AddThemeColorOverride("font_outline_color", new Color(0.32f, 0.14f, 0.02f, 0.95f));
		_rematchDuoBtn.AddThemeConstantOverride("outline_size", 5);
		_rematchDuoBtn.AddThemeStyleboxOverride("normal", MakeRematchStyle(Colors.White));
		_rematchDuoBtn.AddThemeStyleboxOverride("hover", MakeRematchStyle(new Color(1.08f, 1.08f, 1.08f, 1f)));
		_rematchDuoBtn.AddThemeStyleboxOverride("pressed", MakeRematchStyle(new Color(0.86f, 0.86f, 0.86f, 1f)));
		_rematchDuoBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		UIButtonHelper.AttachBounceEffect(_rematchDuoBtn, 0.95f);

		actionsRow.AddChild(_rematchDuoBtn);
	}

	private void BindSignals()
	{
		if (_homeBtn != null) _homeBtn.Pressed += OnHomePressed;
		if (_rematchDuoBtn != null) _rematchDuoBtn.Pressed += OnRematchDuoPressed;
	}

	private static void ConfigureCompactRewardSlot(Control slot, string title, string description)
	{
		if (slot == null) return;
		if (slot.GetNodeOrNull<Label>("VBox/NameLabel") is Label nameLbl)
		{
			nameLbl.Visible = false;
		}
		if (slot.GetNodeOrNull<TextureRect>("VBox/Icon") is TextureRect iconRect)
		{
			iconRect.CustomMinimumSize = new Vector2(62f, 58f);
		}
		if (slot.GetNodeOrNull<Label>("VBox/AmountLabel") is Label amtLbl)
		{
			amtLbl.AddThemeFontSizeOverride("font_size", 30);
		}
		MobileUiHelper.AttachHoldTooltip(slot, title, description);
	}

	private void OnMatchSummaryUpdated(MatchSummaryData updated)
	{
		if (updated != null && IsInsideTree())
		{
			RenderSummary(updated, animateEntry: false);
		}
	}

	private void RenderSummary(MatchSummaryData summary, bool animateEntry)
	{
		if (summary == null) return;
		_currentSummary = summary;
		string currentMatchId = summary.MatchId ?? string.Empty;
		if (!string.Equals(_likedMatchId, currentMatchId, StringComparison.OrdinalIgnoreCase))
		{
			_likedMatchId = currentMatchId;
			_likedPlayerKeys.Clear();
			_friendRequestedPlayerKeys.Clear();
		}
		bool win = summary.Victory;

		// 1. Header banner
		if (_bannerBg != null) _bannerBg.Texture = win ? _texBannerWin : _texBannerLose;
		if (_headerIcon != null) _headerIcon.Texture = win ? _texIconTrophy : _texIconDefeatShield;
		if (_titleLabel != null)
		{
			_titleLabel.Text = summary.IsDraw ? "HÒA TRẬN!" : (win ? "CHIẾN THẮNG!" : "THẤT BẠI!");
			_titleLabel.AddThemeColorOverride("font_color", win ? ColorWinTitle : ColorLoseTitle);
			_titleLabel.AddThemeColorOverride("font_outline_color", win ? ColorWinOutline : ColorLoseOutline);
		}
		if (_subtitleLabel != null)
		{
			int mins = Mathf.Max(0, summary.DurationSeconds) / 60;
			int secs = Mathf.Max(0, summary.DurationSeconds) % 60;
			string modeText = string.IsNullOrWhiteSpace(summary.TeamModeLabel) ? "1v1" : summary.TeamModeLabel;
			var parts = new List<string>();
			if (!string.IsNullOrWhiteSpace(summary.PlayTypeLabel)) parts.Add(summary.PlayTypeLabel);
			parts.Add(modeText);
			if (!string.IsNullOrWhiteSpace(summary.MapName)) parts.Add(summary.MapName);
			parts.Add($"{mins:00}:{secs:00}");
			if (!string.IsNullOrWhiteSpace(summary.StartedAtText)) parts.Add(summary.StartedAtText);
			_subtitleLabel.Text = string.Join(" • ", parts);
			_subtitleLabel.AddThemeColorOverride("font_color", win ? ColorWinSubtitle : ColorLoseSubtitle);
		}
		UpdateMatchStatusStrip(summary);

		// Ẩn cột Điểm hạng ở các chế độ không cộng/trừ điểm hạng (Đấu Thường, Đấu Máy, Custom) cho bảng gọn gàng
		bool showRankCol = summary.IsRanked || summary.RpDelta != 0;
		bool hasDetailStats = summary.HasDetailedStats;
		if (_colUnitsHeader != null) _colUnitsHeader.Visible = hasDetailStats;
		if (_colKillsHeader != null) _colKillsHeader.Visible = hasDetailStats;
		if (_colDamageHeader != null) _colDamageHeader.Visible = hasDetailStats;
		if (_colMarketHeader != null) _colMarketHeader.Visible = hasDetailStats;
		if (_colRankHeader != null) _colRankHeader.Visible = showRankCol;

		// 2. Player rows (Đội thắng ở trên, đội thua ở dưới; hỗ trợ cả 1v1 2 dòng & 2v2 4 dòng)
		if (_rowsVBox != null)
		{
			for (int i = _rowsVBox.GetChildCount() - 1; i >= 0; i--)
			{
				var child = _rowsVBox.GetChild(i);
				_rowsVBox.RemoveChild(child);
				child.QueueFree();
			}

			var allyRows = summary.AllyRows is { Count: > 0 }
				? summary.AllyRows
				: new List<MatchSummaryPlayerRow> { summary.SelfRow };
			var enemyRows = summary.EnemyRows is { Count: > 0 }
				? summary.EnemyRows
				: new List<MatchSummaryPlayerRow> { summary.OpponentRow };

			bool isCompact = (allyRows.Count + enemyRows.Count) > 2;
			bool is2v2 = isCompact
				|| string.Equals(summary.TeamModeLabel, "2v2", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(summary.TeamModeLabel, "Duo2v2", StringComparison.OrdinalIgnoreCase);
			if (_colLikeHeaderSpacer != null) _colLikeHeaderSpacer.Visible = is2v2;
			ApplyCompactLayoutMode(isCompact, showRankCol);
			_rowsVBox.AddThemeConstantOverride("separation", isCompact ? 8 : 16);

			var mvpStyle = isCompact ? _styleRowMvpCompact : _styleRowMvp;
			var allyStyle = isCompact ? _styleRowNormalCompact : _styleRowNormal;
			var enemyStyle = isCompact ? _styleRowDefeatNormalCompact : _styleRowDefeatNormal;
			var defeatSelfStyle = isCompact ? _styleRowNormalCompact : _styleRowDefeatSelf;

			if (win)
			{
				if (isCompact) _rowsVBox.AddChild(BuildTeamDivider("ĐỘI TA · CHIẾN THẮNG", new Color(0.46f, 0.96f, 0.78f, 1f)));
				foreach (var row in allyRows)
				{
					bool gold = row.IsMvp || (!isCompact && row.IsSelf);
					_rowsVBox.AddChild(BuildPlayerRow(row, gold ? mvpStyle : allyStyle, isGoldHighlight: gold, showSelfStar: row.IsSelf, isCompact: isCompact, showDetailStats: hasDetailStats, showRankCol: showRankCol, showLikeAction: is2v2));
				}
				if (isCompact) _rowsVBox.AddChild(BuildTeamDivider("ĐỘI ĐỊCH · THẤT BẠI", new Color(1.0f, 0.56f, 0.52f, 0.95f), topGap: 6));
				foreach (var row in enemyRows)
				{
					_rowsVBox.AddChild(BuildPlayerRow(row, isCompact ? enemyStyle : _styleRowNormal, isGoldHighlight: false, showSelfStar: false, isCompact: isCompact, showDetailStats: hasDetailStats, showRankCol: showRankCol, showLikeAction: is2v2));
				}
			}
			else
			{
				if (isCompact) _rowsVBox.AddChild(BuildTeamDivider("ĐỘI ĐỊCH · CHIẾN THẮNG", new Color(1.0f, 0.62f, 0.46f, 1f)));
				foreach (var row in enemyRows)
				{
					bool gold = row.IsMvp && isCompact;
					_rowsVBox.AddChild(BuildPlayerRow(row, gold ? mvpStyle : enemyStyle, isGoldHighlight: gold, showSelfStar: false, isCompact: isCompact, showDetailStats: hasDetailStats, showRankCol: showRankCol, showLikeAction: is2v2));
				}
				if (isCompact) _rowsVBox.AddChild(BuildTeamDivider("ĐỘI TA · THẤT BẠI", new Color(0.48f, 0.92f, 0.90f, 1f), topGap: 6));
				foreach (var row in allyRows)
				{
					// Ở 2v2, Đội Ta luôn dùng sắc xanh ngọc để phân tách rõ 2 phe thay vì trùng màu đỏ của Đội Địch
					var rowStyle = isCompact ? allyStyle : (row.IsSelf ? defeatSelfStyle : enemyStyle);
					_rowsVBox.AddChild(BuildPlayerRow(row, rowStyle, isGoldHighlight: false, showSelfStar: row.IsSelf, isCompact: isCompact, showDetailStats: hasDetailStats, showRankCol: showRankCol, showLikeAction: is2v2));
				}
			}
		}

		// 3. Rank & EXP card — ở chế độ không cộng điểm hạng (Đấu máy / Đấu thường / Custom), ẩn phần Xếp hạng trống để thẻ gọn đẹp
		int rankIdx = Mathf.Clamp(summary.RankTierAfter, 0, ProfileModal.RankTiers.Length - 1);
		var rankInfo = ProfileModal.RankTiers[rankIdx];
		var rankTex = GD.Load<Texture2D>(rankInfo.TexturePath);

		if (_rankInfoRow != null) _rankInfoRow.Visible = showRankCol;
		if (_rankSectionTitle != null) _rankSectionTitle.Text = showRankCol ? "Xếp hạng" : "Kinh nghiệm";
		if (_rankVBox != null)
		{
			_rankVBox.Alignment = showRankCol ? BoxContainer.AlignmentMode.Begin : BoxContainer.AlignmentMode.Center;
		}
		if (_rankBadgeIcon != null && rankTex != null) _rankBadgeIcon.Texture = rankTex;
		if (_rankNameLabel != null) _rankNameLabel.Text = rankInfo.Name;
		if (_rankPointsLabel != null) _rankPointsLabel.Text = $"{summary.RankPointsAfter:N0} điểm";
		if (_rankDeltaLabel != null)
		{
			_rankDeltaLabel.Visible = showRankCol;
			_rankDeltaLabel.Text = FormatSigned(summary.RpDelta);
			_rankDeltaLabel.AddThemeColorOverride("font_color", summary.RpDelta >= 0 ? ColorPositive : ColorNegative);
		}

		int expMax = Mathf.Max(1, summary.ExpToNextLevel);
		int expVal = Mathf.Clamp(summary.ExpAfter, 0, expMax);
		if (_expProgressText != null) _expProgressText.Text = $"Cấp {summary.LevelAfter} • {expVal:N0} / {expMax:N0}";
		if (_expGainLabel != null)
		{
			_expGainLabel.Visible = summary.ExpDelta > 0;
			_expGainLabel.Text = $"+{Mathf.Max(0, summary.ExpDelta):N0} EXP";
		}
		if (_expBar != null)
		{
			_expBar.MaxValue = expMax;
			if (animateEntry && !_isHistoryMode)
			{
				int startVal = Mathf.Clamp(expVal - Mathf.Max(0, summary.ExpDelta), 0, expMax);
				_expBar.Value = startVal;
				var expTween = CreateTween();
				expTween.TweenProperty(_expBar, "value", (double)expVal, 0.65f)
					.SetDelay(0.20f)
					.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			}
			else
			{
				_expBar.Value = expVal;
			}
		}

		// 4. Rewards card — ẩn các ô thưởng = 0 (Rau sạch / Điểm hạng không cộng) cho gọn sạch
		if (_rewardsSectionTitle != null)
		{
			_rewardsSectionTitle.Text = win ? "Phần thưởng chiến thắng" : "Phần thưởng an ủi";
		}
		bool is2v2Rewards = _isCompactSummaryLayout
			|| string.Equals(summary.TeamModeLabel, "2v2", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(summary.TeamModeLabel, "Duo2v2", StringComparison.OrdinalIgnoreCase);
		if (_rematchDuoBtn != null)
		{
			_rematchDuoBtn.Visible = is2v2Rewards && !_isHistoryMode;
		}
		bool showPartyBonus = summary.PartyBonusApplied && is2v2Rewards;
		if (_partyBonusBanner != null)
		{
			_partyBonusBanner.Visible = showPartyBonus;
		}
		if (showPartyBonus && _partyBonusLabel != null)
		{
			_partyBonusLabel.Text = $"Thưởng Tổ Đội Bạn Bè: +20% Vàng (+{Mathf.Max(0, summary.PartyBonusCoins)}) · +15% EXP (+{Mathf.Max(0, summary.PartyBonusExp)})";
		}

		bool showMilestoneBonus = !string.IsNullOrWhiteSpace(summary.BonusReasonLabel)
			|| summary.FirstWinHeroApplied
			|| summary.FirstWinOfDayApplied
			|| summary.MilestoneTicketApplied;
		if (_milestoneBonusBanner != null)
		{
			_milestoneBonusBanner.Visible = showMilestoneBonus;
		}
		if (showMilestoneBonus && _milestoneBonusLabel != null)
		{
			_milestoneBonusLabel.Text = !string.IsNullOrWhiteSpace(summary.BonusReasonLabel)
				? summary.BonusReasonLabel
				: (summary.FirstWinHeroApplied
					? "Thưởng Thắng Trận Đầu: Mở khóa tiểu thương mới & +1 Vé rương!"
					: "Thưởng Trận Thắng Đặc Biệt!");
		}

		bool showTickets = summary.GachaTicketsDelta > 0;
		var bonusItemMeta = !string.IsNullOrWhiteSpace(summary.BonusItemId) && summary.BonusItemAmount > 0
			? GameCatalog.FindConsumable(summary.BonusItemId)
			: null;
		bool showBonusItem = bonusItemMeta != null;
		CharacterProfile unlockedHeroProfile = null;
		int unlockedHeroIndex = -1;
		if (summary.UnlockedCharacterId >= 0 && _data?.Characters != null)
		{
			for (int i = 0; i < _data.Characters.Length; i++)
			{
				if (_data.Characters[i].Id == summary.UnlockedCharacterId)
				{
					unlockedHeroProfile = _data.Characters[i];
					unlockedHeroIndex = i;
					break;
				}
			}
		}
		bool showHeroSlot = unlockedHeroProfile != null;

		if (_coinsSlot != null) _coinsSlot.Visible = summary.CoinsDelta != 0 || (summary.RauDelta == 0 && !showRankCol && !showTickets && !showBonusItem && !showHeroSlot);
		if (_rauSlot != null) _rauSlot.Visible = summary.RauDelta != 0;
		if (_rankSlot != null) _rankSlot.Visible = showRankCol;
		if (_ticketSlot != null) _ticketSlot.Visible = showTickets;
		if (_bonusItemSlot != null)
		{
			_bonusItemSlot.Visible = showBonusItem;
			if (showBonusItem)
			{
				if (_bonusItemIcon != null && !string.IsNullOrWhiteSpace(bonusItemMeta.IconPath))
				{
					_bonusItemIcon.Texture = GD.Load<Texture2D>(bonusItemMeta.IconPath);
				}
				MobileUiHelper.AttachHoldTooltip(_bonusItemSlot, bonusItemMeta.Name, bonusItemMeta.Summary ?? bonusItemMeta.Description ?? "Vật phẩm bổ trợ dùng trong trận đấu.");
			}
		}
		if (_heroUnlockSlot != null)
		{
			_heroUnlockSlot.Visible = showHeroSlot;
			if (showHeroSlot)
			{
				if (_heroUnlockIcon != null)
				{
					_heroUnlockIcon.Texture = CharacterVisualCatalog.GetPortraitTexture(unlockedHeroProfile.Id);
				}
				if (_heroUnlockAmountLabel != null) _heroUnlockAmountLabel.Text = "Mới!";
				MobileUiHelper.AttachHoldTooltip(_heroUnlockSlot, $"Nhân vật mới: {unlockedHeroProfile.Name}", $"Vai trò: {unlockedHeroProfile.Role}. Đã mở khóa miễn phí từ thưởng Thắng Trận Đầu!");
			}
		}

		// Cân lại độ rộng ô thưởng khi có 4-5 phần quà đa dạng để không bị tràn ngang
		FitVisibleRewardSlotsLayout();

		if (_rankRewardIcon != null && rankTex != null)
		{
			_rankRewardIcon.Texture = rankTex;
		}
		if (_rankRewardAmountLabel != null)
		{
			_rankRewardAmountLabel.AddThemeColorOverride("font_color", summary.RpDelta >= 0 ? ColorPositive : ColorNegative);
		}

		if (animateEntry)
		{
			if (win) MobileUiHelper.HapticHeavy();
			else MobileUiHelper.HapticMedium();

			AnimateSignedCount(_coinsAmountLabel, summary.CoinsDelta, delay: 0.24f, duration: 0.58f);
			AnimateSignedCount(_rauAmountLabel, summary.RauDelta, delay: 0.34f, duration: 0.58f);
			AnimateSignedCount(_rankRewardAmountLabel, summary.RpDelta, delay: 0.44f, duration: 0.52f);
			if (showTickets) AnimateSignedCount(_ticketAmountLabel, summary.GachaTicketsDelta, delay: 0.48f, duration: 0.48f);
			if (showBonusItem) AnimateSignedCount(_bonusItemAmountLabel, summary.BonusItemAmount, delay: 0.52f, duration: 0.44f);
			PlayEntryFade();
		}
		else
		{
			if (_coinsAmountLabel != null) _coinsAmountLabel.Text = FormatSigned(summary.CoinsDelta);
			if (_rauAmountLabel != null) _rauAmountLabel.Text = FormatSigned(summary.RauDelta);
			if (_rankRewardAmountLabel != null) _rankRewardAmountLabel.Text = FormatSigned(summary.RpDelta);
			if (showTickets && _ticketAmountLabel != null) _ticketAmountLabel.Text = FormatSigned(summary.GachaTicketsDelta);
			if (showBonusItem && _bonusItemAmountLabel != null) _bonusItemAmountLabel.Text = FormatSigned(summary.BonusItemAmount);
		}

		// Hiển thị màn vinh danh mở khóa nhân vật đầu tiên 1 lần duy nhất cho trận vừa thắng
		if (!_isHistoryMode && showHeroSlot && unlockedHeroProfile != null)
		{
			string showcaseKey = !string.IsNullOrWhiteSpace(summary.MatchId)
				? summary.MatchId
				: $"local:{summary.DurationSeconds}:{summary.CoinsDelta}:{unlockedHeroProfile.Id}";
			if (!string.Equals(_shownUnlockShowcaseMatchKey, showcaseKey, StringComparison.Ordinal))
			{
				_shownUnlockShowcaseMatchKey = showcaseKey;
				var capturedHero = unlockedHeroProfile;
				int capturedIdx = unlockedHeroIndex;
				var delayTw = CreateTween();
				delayTw.TweenInterval(animateEntry ? 0.90f : 0.25f);
				delayTw.TweenCallback(Callable.From(() =>
				{
					if (!IsInstanceValid(this) || !IsInsideTree()) return;
					CharacterUnlockShowcase.Show(this, capturedHero, () =>
					{
						if (capturedIdx >= 0 && _data != null && _data.SetSelectedCharacter(capturedIdx))
						{
							MobileUiHelper.ShowCenterToast(this, $"Đã trang bị {capturedHero.Name}!", 2.2f);
						}
					});
				}));
			}
		}
	}

	private void AnimateSignedCount(Label target, int finalValue, float delay, float duration)
	{
		if (target == null || !IsInstanceValid(target)) return;
		if (finalValue == 0)
		{
			target.Text = FormatSigned(0);
			return;
		}
		target.Text = FormatSigned(0);
		var tw = target.CreateTween();
		tw.TweenInterval(delay);
		tw.TweenMethod(
			Callable.From<float>(v =>
			{
				if (IsInstanceValid(target)) target.Text = FormatSigned(Mathf.RoundToInt(v));
			}),
			0f,
			(float)finalValue,
			duration)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
	}

	private void ApplyCompactLayoutMode(bool isCompact, bool showRankCol)
	{
		_isCompactSummaryLayout = isCompact;
		_mainContent?.AddThemeConstantOverride("separation", isCompact ? 12 : 16);
		_rankVBox?.AddThemeConstantOverride("separation", isCompact ? 8 : 12);
		_rewardsVBox?.AddThemeConstantOverride("separation", isCompact ? 8 : 12);
		if (_headerIcon != null)
		{
			_headerIcon.CustomMinimumSize = isCompact ? new Vector2(86, 86) : new Vector2(114, 114);
		}
		if (_titleLabel != null)
		{
			_titleLabel.AddThemeFontSizeOverride("font_size", isCompact ? 46 : 56);
		}
		if (_subtitleLabel != null)
		{
			_subtitleLabel.AddThemeFontSizeOverride("font_size", isCompact ? 21 : 24);
		}
		if (_tableHeaderBar != null)
		{
			_tableHeaderBar.CustomMinimumSize = new Vector2(0, isCompact ? 50 : 62);
		}
		var cardStyle = isCompact ? _styleBottomCardCompact : _styleBottomCardNormal;
		if (cardStyle != null)
		{
			_rankCard?.AddThemeStyleboxOverride("panel", cardStyle);
			_rewardsCard?.AddThemeStyleboxOverride("panel", cardStyle);
		}
		// Khóa chiều cao cân đối cho dải thẻ đáy để 2 thẻ thoáng, căn giữa đẹp và 4 dòng người chơi không bị chật
		float bottomCardHeight = isCompact
			? (showRankCol ? 226f : 198f)
			: (showRankCol ? 240f : 206f);
		if (_rankCard != null) _rankCard.CustomMinimumSize = new Vector2(0, bottomCardHeight);
		if (_rewardsCard != null) _rewardsCard.CustomMinimumSize = new Vector2(0, bottomCardHeight);
		if (_slotsRow != null) _slotsRow.SizeFlagsVertical = SizeFlags.ExpandFill;

		if (_rankSectionTitle != null) _rankSectionTitle.AddThemeFontSizeOverride("font_size", isCompact ? 25 : 30);
		if (_rewardsSectionTitle != null) _rewardsSectionTitle.AddThemeFontSizeOverride("font_size", isCompact ? 25 : 30);
		if (_rankBadgeIcon != null)
		{
			_rankBadgeIcon.CustomMinimumSize = isCompact ? new Vector2(64, 64) : new Vector2(92, 92);
		}
		if (_rankNameLabel != null) _rankNameLabel.AddThemeFontSizeOverride("font_size", isCompact ? 28 : 34);
		if (_rankPointsLabel != null) _rankPointsLabel.AddThemeFontSizeOverride("font_size", isCompact ? 22 : 26);
		if (_rankDeltaLabel != null) _rankDeltaLabel.AddThemeFontSizeOverride("font_size", isCompact ? 22 : 26);
		if (_expProgressText != null) _expProgressText.AddThemeFontSizeOverride("font_size", isCompact ? 23 : 26);
		if (_expGainLabel != null) _expGainLabel.AddThemeFontSizeOverride("font_size", isCompact ? 23 : 26);
		if (_expBar != null) _expBar.CustomMinimumSize = new Vector2(0, isCompact ? 26 : 28);

		Vector2 rewardSlotSize = isCompact ? new Vector2(148, 114) : new Vector2(172, 138);
		Vector2 rewardIconSize = isCompact ? new Vector2(54, 48) : new Vector2(62, 56);
		var slotStyle = isCompact ? _styleRewardSlotCompact : _styleRewardSlotNormal;
		foreach (var slot in new Control[] { _coinsSlot, _rauSlot, _rankSlot, _ticketSlot, _bonusItemSlot, _heroUnlockSlot })
		{
			if (slot == null) continue;
			slot.CustomMinimumSize = rewardSlotSize;
			if (slotStyle != null) slot.AddThemeStyleboxOverride("panel", slotStyle);
			if (slot.GetNodeOrNull<TextureRect>("VBox/Icon") is TextureRect iconRect)
			{
				iconRect.CustomMinimumSize = rewardIconSize;
			}
			if (slot.GetNodeOrNull<Label>("VBox/AmountLabel") is Label amtLbl)
			{
				amtLbl.AddThemeFontSizeOverride("font_size", isCompact ? 26 : 30);
			}
		}
		FitVisibleRewardSlotsLayout();
		if (_homeBtn != null)
		{
			_homeBtn.CustomMinimumSize = isCompact ? new Vector2(290, 78) : new Vector2(316, 88);
			_homeBtn.AddThemeFontSizeOverride("font_size", isCompact ? 30 : 34);
		}
		if (_rematchDuoBtn != null)
		{
			_rematchDuoBtn.CustomMinimumSize = isCompact ? new Vector2(326, 78) : new Vector2(348, 88);
			_rematchDuoBtn.AddThemeFontSizeOverride("font_size", isCompact ? 29 : 32);
		}
		_applySafeAreaAction?.Invoke();
	}

	private static Control BuildTeamDivider(string text, Color accentColor, int topGap = 0)
	{
		var margin = new MarginContainer
		{
			MouseFilter = MouseFilterEnum.Ignore
		};
		margin.AddThemeConstantOverride("margin_top", topGap);
		margin.AddThemeConstantOverride("margin_bottom", 2);

		var row = new HBoxContainer
		{
			CustomMinimumSize = new Vector2(0, 24),
			MouseFilter = MouseFilterEnum.Ignore
		};
		row.AddThemeConstantOverride("separation", 10);
		margin.AddChild(row);

		var dot = new Panel
		{
			CustomMinimumSize = new Vector2(8, 16),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		dot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = accentColor,
			CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomRight = 4, CornerRadiusBottomLeft = 4
		});
		row.AddChild(dot);

		var lbl = new Label
		{
			Text = text,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (OrcishFont != null) lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", 19);
		lbl.AddThemeColorOverride("font_color", accentColor);
		row.AddChild(lbl);

		var line = new ColorRect
		{
			Color = new Color(accentColor.R, accentColor.G, accentColor.B, 0.28f),
			CustomMinimumSize = new Vector2(0, 2),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		row.AddChild(line);

		return margin;
	}

	private Control BuildPlayerRow(MatchSummaryPlayerRow row, StyleBoxTexture rowStyle, bool isGoldHighlight, bool showSelfStar, bool isCompact = false, bool showDetailStats = true, bool showRankCol = true, bool showLikeAction = false)
	{
		var panel = new PanelContainer
		{
			CustomMinimumSize = new Vector2(0, isCompact ? 92 : 136),
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		if (rowStyle != null) panel.AddThemeStyleboxOverride("panel", rowStyle);

		var hbox = new HBoxContainer();
		hbox.AddThemeConstantOverride("separation", 12);
		panel.AddChild(hbox);

		// Cột 1: Người chơi (Huy hiệu MVP/SVP + Avatar + Tên/Cấp)
		var playerGroup = new HBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		playerGroup.AddThemeConstantOverride("separation", isCompact ? 12 : 16);
		hbox.AddChild(playerGroup);

		// Huy hiệu MVP / SVP
		var badgeWrap = new Control
		{
			CustomMinimumSize = isCompact ? new Vector2(56, 62) : new Vector2(82, 96),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		playerGroup.AddChild(badgeWrap);

		Texture2D badgeTex = row.IsMvp ? _texBadgeMvp : (row.IsSvp ? _texBadgeSvp : null);
		if (badgeTex != null)
		{
			var badgeRect = new TextureRect
			{
				Texture = badgeTex,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			badgeRect.SetAnchorsPreset(LayoutPreset.FullRect);
			badgeWrap.AddChild(badgeRect);
		}

		// Avatar frame + ảnh đại diện
		int avatarSz = isCompact ? 68 : 106;
		var avatarWrap = new Control
		{
			CustomMinimumSize = new Vector2(avatarSz, avatarSz),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		playerGroup.AddChild(avatarWrap);

		int avPad = isCompact ? 5 : 8;
		var avatarImg = new TextureRect
		{
			Texture = PlayerAvatarCatalog.GetTexture(row.AvatarStyleIndex),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		avatarImg.SetAnchorsPreset(LayoutPreset.FullRect);
		avatarImg.OffsetLeft = avPad;
		avatarImg.OffsetTop = avPad;
		avatarImg.OffsetRight = -avPad;
		avatarImg.OffsetBottom = -avPad;
		avatarWrap.AddChild(avatarImg);

		var frameTex = isGoldHighlight ? _texFrameAvatarGold : _texFrameAvatarSlate;
		if (frameTex != null)
		{
			var frameOverlay = new TextureRect
			{
				Texture = frameTex,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.Scale,
				MouseFilter = MouseFilterEnum.Ignore
			};
			frameOverlay.SetAnchorsPreset(LayoutPreset.FullRect);
			avatarWrap.AddChild(frameOverlay);
		}

		if (showSelfStar && _texBadgeStarGreen != null)
		{
			int starSz = isCompact ? 26 : 30;
			var starIcon = new TextureRect
			{
				Texture = _texBadgeStarGreen,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			starIcon.SetAnchorsPreset(LayoutPreset.BottomRight);
			starIcon.OffsetLeft = -starSz;
			starIcon.OffsetTop = -starSz;
			starIcon.OffsetRight = 4;
			starIcon.OffsetBottom = 4;
			avatarWrap.AddChild(starIcon);
		}

		// Cho phép chạm vào avatar người chơi thật (không phải bot) để xem hồ sơ công khai
		bool isInspectablePlayer = !string.IsNullOrWhiteSpace(row.PlayerId)
			&& !row.PlayerId.StartsWith("bot", StringComparison.OrdinalIgnoreCase);
		if (isInspectablePlayer)
		{
			avatarWrap.MouseFilter = MouseFilterEnum.Pass;
			var capturedRow = row;
			var avTapBtn = new Button
			{
				Flat = true,
				FocusMode = FocusModeEnum.None,
				MouseFilter = MouseFilterEnum.Pass,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			var empty = new StyleBoxEmpty();
			avTapBtn.AddThemeStyleboxOverride("normal", empty);
			avTapBtn.AddThemeStyleboxOverride("hover", empty);
			avTapBtn.AddThemeStyleboxOverride("pressed", empty);
			avTapBtn.AddThemeStyleboxOverride("focus", empty);
			avatarWrap.AddChild(avTapBtn);
			avTapBtn.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			avTapBtn.Pressed += () =>
			{
				if (MobileUiHelper.WasScrollDraggedRecently) return;
				PublicProfileModal.ShowForPlayer(this, capturedRow.PlayerId, capturedRow.DisplayName, capturedRow.AvatarStyleIndex);
			};
			UIButtonHelper.AttachBounceEffect(avTapBtn, targetControl: avatarWrap);
		}

		// Tên + Cấp
		var nameCol = new VBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			Alignment = BoxContainer.AlignmentMode.Center
		};
		nameCol.AddThemeConstantOverride("separation", isCompact ? 5 : 6);
		playerGroup.AddChild(nameCol);

		string displayName = isCompact && row.IsSelf ? $"{row.DisplayName} (Bạn)" : row.DisplayName;
		var nameLabel = new Label
		{
			Text = displayName,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
		};
		nameLabel.AddThemeFontOverride("font", OrcishFont);
		nameLabel.AddThemeFontSizeOverride("font_size", isCompact ? 26 : 34);
		nameLabel.AddThemeColorOverride("font_color", Colors.White);
		nameLabel.AddThemeColorOverride("font_outline_color", isGoldHighlight ? new Color(0.28f, 0.14f, 0.02f, 0.92f) : new Color(0.04f, 0.12f, 0.18f, 0.92f));
		nameLabel.AddThemeConstantOverride("outline_size", isCompact ? 3 : 4);
		nameCol.AddChild(nameLabel);

		var levelPill = new PanelContainer
		{
			SizeFlagsHorizontal = SizeFlags.ShrinkBegin
		};
		levelPill.AddThemeStyleboxOverride("panel", MobileUiHelper.CreateSoftFrostedStyle(
			isGoldHighlight ? new Color(0.24f, 0.14f, 0.03f, 0.56f) : new Color(0.03f, 0.12f, 0.17f, 0.62f),
			padH: isCompact ? 12f : 16f,
			padV: isCompact ? 2f : 4f,
			radius: 12));
		nameCol.AddChild(levelPill);

		var levelLabel = new Label
		{
			Text = $"Cấp {Mathf.Max(1, row.Level)}"
		};
		levelLabel.AddThemeFontOverride("font", OrcishFont);
		levelLabel.AddThemeFontSizeOverride("font_size", isCompact ? 18 : 22);
		levelLabel.AddThemeColorOverride("font_color", isGoldHighlight ? new Color(1f, 0.94f, 0.72f, 1f) : new Color(0.88f, 0.96f, 0.97f, 0.96f));
		levelPill.AddChild(levelLabel);

		if (showDetailStats)
		{
			// Khớp chính xác độ rộng từng cột với TableHeaderBar (142 / 136 / 196 / 162) để số thẳng hàng tuyệt đối
			hbox.AddChild(CreateStatCell($"{Mathf.Max(0, row.UnitsDeployed)}", 142, isCompact ? 30 : 36, isGoldHighlight));
			hbox.AddChild(CreateStatCell($"{Mathf.Max(0, row.Kills)}", 136, isCompact ? 30 : 36, isGoldHighlight));
			hbox.AddChild(CreateStatCell($"{Mathf.Max(0, row.Damage):N0}", 196, isCompact ? 30 : 36, isGoldHighlight));
			hbox.AddChild(CreateStatCell($"Cấp {Mathf.Clamp(row.MarketLevel, 1, 3)}", 162, isCompact ? 28 : 33, isGoldHighlight));
		}

		// Cột 6: Điểm hạng (+/- kèm mũi tên) — chỉ hiện ở chế độ Xếp hạng / có cộng trừ điểm hạng
		if (showRankCol)
		{
			var rpCol = new HBoxContainer
			{
				CustomMinimumSize = new Vector2(186, 0),
				Alignment = BoxContainer.AlignmentMode.Center
			};
			rpCol.AddThemeConstantOverride("separation", 8);
			hbox.AddChild(rpCol);

			bool positiveRp = row.RankPointsDelta >= 0;
			var rpLabel = new Label
			{
				Text = FormatSigned(row.RankPointsDelta),
				VerticalAlignment = VerticalAlignment.Center
			};
			rpLabel.AddThemeFontOverride("font", OrcishFont);
			rpLabel.AddThemeFontSizeOverride("font_size", isCompact ? 30 : 36);
			rpLabel.AddThemeColorOverride("font_color", positiveRp ? ColorPositive : ColorNegative);
			rpLabel.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.10f, 0.14f, 0.94f));
			rpLabel.AddThemeConstantOverride("outline_size", 4);
			rpCol.AddChild(rpLabel);

			var arrowTex = positiveRp ? _texArrowUpGreen : _texArrowDownRed;
			if (arrowTex != null)
			{
				var arrowRect = new TextureRect
				{
					Texture = arrowTex,
					CustomMinimumSize = isCompact ? new Vector2(22, 26) : new Vector2(26, 32),
					SizeFlagsVertical = SizeFlags.ShrinkCenter,
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
					MouseFilter = MouseFilterEnum.Ignore
				};
				rpCol.AddChild(arrowRect);
			}
		}

		if (showLikeAction)
		{
			if (row.IsSelf)
			{
				hbox.AddChild(new Control
				{
					CustomMinimumSize = new Vector2(148, 0),
					MouseFilter = MouseFilterEnum.Ignore
				});
			}
			else
			{
				hbox.AddChild(BuildLikeActionCell(row));
			}
		}

		return panel;
	}

	private void BuildPartyBonusBanner()
	{
		if (_rewardsVBox == null) return;
		_partyBonusBanner = new PanelContainer
		{
			Name = "PartyBonusBanner",
			Visible = false,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_partyBonusBanner.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.32f, 0.21f, 0.04f, 0.88f),
			BorderColor = new Color(1.0f, 0.84f, 0.34f, 0.88f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomRight = 10,
			CornerRadiusBottomLeft = 10,
			ContentMarginLeft = 12,
			ContentMarginRight = 12,
			ContentMarginTop = 4,
			ContentMarginBottom = 4
		});

		_partyBonusLabel = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (OrcishFont != null) _partyBonusLabel.AddThemeFontOverride("font", OrcishFont);
		_partyBonusLabel.AddThemeFontSizeOverride("font_size", 18);
		_partyBonusLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.90f, 0.52f, 1f));
		_partyBonusLabel.AddThemeColorOverride("font_outline_color", new Color(0.24f, 0.12f, 0.01f, 0.92f));
		_partyBonusLabel.AddThemeConstantOverride("outline_size", 3);
		_partyBonusBanner.AddChild(_partyBonusLabel);
		_rewardsVBox.AddChild(_partyBonusBanner);

		_milestoneBonusBanner = new PanelContainer
		{
			Name = "MilestoneBonusBanner",
			Visible = false,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_milestoneBonusBanner.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.06f, 0.28f, 0.30f, 0.90f),
			BorderColor = new Color(0.42f, 0.92f, 0.78f, 0.88f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomRight = 10,
			CornerRadiusBottomLeft = 10,
			ContentMarginLeft = 12,
			ContentMarginRight = 12,
			ContentMarginTop = 4,
			ContentMarginBottom = 4
		});
		_milestoneBonusLabel = new Label
		{
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (OrcishFont != null) _milestoneBonusLabel.AddThemeFontOverride("font", OrcishFont);
		_milestoneBonusLabel.AddThemeFontSizeOverride("font_size", 18);
		_milestoneBonusLabel.AddThemeColorOverride("font_color", new Color(0.94f, 1.0f, 0.84f, 1f));
		_milestoneBonusLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.12f, 0.14f, 0.92f));
		_milestoneBonusLabel.AddThemeConstantOverride("outline_size", 3);
		_milestoneBonusBanner.AddChild(_milestoneBonusLabel);
		_rewardsVBox.AddChild(_milestoneBonusBanner);
	}

	private void BuildExtraRewardSlots()
	{
		if (_slotsRow == null) return;

		_ticketSlot = CreateDynamicRewardSlot(
			"TicketSlot",
			GD.Load<Texture2D>("res://assets/sprites/icons/ticket.png"),
			new Color(1f, 0.90f, 0.42f, 1f),
			out _,
			out _ticketAmountLabel);
		ConfigureCompactRewardSlot(_ticketSlot, "Vé Rương May Mắn", "Dùng để quay Rương May Mắn trong tab Sự kiện nhận quà hiếm & tiểu thương.");
		_slotsRow.AddChild(_ticketSlot);

		_bonusItemSlot = CreateDynamicRewardSlot(
			"BonusItemSlot",
			GD.Load<Texture2D>("res://assets/sprites/icons/tra_thao_moc.png"),
			new Color(0.68f, 0.98f, 0.80f, 1f),
			out _bonusItemIcon,
			out _bonusItemAmountLabel);
		ConfigureCompactRewardSlot(_bonusItemSlot, "Vật Phẩm Bổ Trợ", "Vật phẩm chiến đấu tặng thêm vào Túi đồ khi đạt mốc chiến thắng.");
		_slotsRow.AddChild(_bonusItemSlot);

		_heroUnlockSlot = CreateDynamicRewardSlot(
			"HeroUnlockSlot",
			null,
			new Color(1f, 0.94f, 0.56f, 1f),
			out _heroUnlockIcon,
			out _heroUnlockAmountLabel);
		ConfigureCompactRewardSlot(_heroUnlockSlot, "Tiểu Thương Mới", "Nhân vật đồng hành tặng miễn phí khi giành chiến thắng trận đầu tiên!");
		_slotsRow.AddChild(_heroUnlockSlot);
	}

	private PanelContainer CreateDynamicRewardSlot(
		string name,
		Texture2D iconTex,
		Color amountColor,
		out TextureRect iconRect,
		out Label amountLbl)
	{
		var slot = new PanelContainer
		{
			Name = name,
			Visible = false,
			CustomMinimumSize = new Vector2(172f, 138f),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Stop
		};
		if (_styleRewardSlotNormal != null) slot.AddThemeStyleboxOverride("panel", _styleRewardSlotNormal);

		var vbox = new VBoxContainer
		{
			Name = "VBox",
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		vbox.AddThemeConstantOverride("separation", 6);
		slot.AddChild(vbox);

		iconRect = new TextureRect
		{
			Name = "Icon",
			Texture = iconTex,
			CustomMinimumSize = new Vector2(62f, 56f),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		vbox.AddChild(iconRect);

		amountLbl = new Label
		{
			Name = "AmountLabel",
			Text = "+1",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (OrcishFont != null) amountLbl.AddThemeFontOverride("font", OrcishFont);
		amountLbl.AddThemeFontSizeOverride("font_size", 30);
		amountLbl.AddThemeColorOverride("font_color", amountColor);
		amountLbl.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.05f, 0.02f, 0.94f));
		amountLbl.AddThemeConstantOverride("outline_size", 4);
		vbox.AddChild(amountLbl);

		return slot;
	}

	private void FitVisibleRewardSlotsLayout()
	{
		var allSlots = new Control[] { _coinsSlot, _rauSlot, _rankSlot, _ticketSlot, _bonusItemSlot, _heroUnlockSlot };
		int visibleCount = 0;
		foreach (var s in allSlots)
		{
			if (s != null && s.Visible) visibleCount++;
		}
		bool tight = visibleCount >= 4;
		Vector2 slotSize = tight
			? (_isCompactSummaryLayout ? new Vector2(118f, 108f) : new Vector2(128f, 122f))
			: (_isCompactSummaryLayout ? new Vector2(148f, 114f) : new Vector2(172f, 138f));
		Vector2 iconSize = tight
			? new Vector2(46f, 44f)
			: (_isCompactSummaryLayout ? new Vector2(54f, 48f) : new Vector2(62f, 56f));
		int fontSize = tight ? 22 : (_isCompactSummaryLayout ? 26 : 30);

		if (_slotsRow is HBoxContainer hbox)
		{
			hbox.AddThemeConstantOverride("separation", tight ? 10 : 18);
		}
		foreach (var s in allSlots)
		{
			if (s == null) continue;
			s.CustomMinimumSize = slotSize;
			if (s.GetNodeOrNull<TextureRect>("VBox/Icon") is TextureRect ir) ir.CustomMinimumSize = iconSize;
			if (s.GetNodeOrNull<Label>("VBox/AmountLabel") is Label al) al.AddThemeFontSizeOverride("font_size", fontSize);
		}
	}

	private Control BuildLikeActionCell(MatchSummaryPlayerRow row)
	{
		var wrap = new HBoxContainer
		{
			CustomMinimumSize = new Vector2(244, 0),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			Alignment = BoxContainer.AlignmentMode.Center
		};
		wrap.AddThemeConstantOverride("separation", 8);

		string likeKey = !string.IsNullOrWhiteSpace(row.PlayerId)
			? row.PlayerId
			: $"{row.Team}:{row.DisplayName}";
		string targetName = string.IsNullOrWhiteSpace(row.DisplayName) ? "người chơi" : row.DisplayName;
		bool alreadyLiked = _likedPlayerKeys.Contains(likeKey);

		var likeBtn = new Button
		{
			Text = "Thích",
			CustomMinimumSize = new Vector2(74, 48),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (OrcishFont != null) likeBtn.AddThemeFontOverride("font", OrcishFont);
		likeBtn.AddThemeFontSizeOverride("font_size", 17);
		likeBtn.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 0.99f, 0.96f));
		likeBtn.AddThemeColorOverride("font_hover_color", new Color(1.0f, 0.94f, 0.72f, 1f));
		likeBtn.AddThemeColorOverride("font_pressed_color", new Color(1.0f, 0.92f, 0.62f, 1f));

		static StyleBoxFlat MakeActionStyle(Color bg, Color border, int borderWidth = 1) => new()
		{
			BgColor = bg,
			BorderColor = border,
			BorderWidthLeft = borderWidth,
			BorderWidthTop = borderWidth,
			BorderWidthRight = borderWidth,
			BorderWidthBottom = borderWidth,
			CornerRadiusTopLeft = 10,
			CornerRadiusTopRight = 10,
			CornerRadiusBottomRight = 10,
			CornerRadiusBottomLeft = 10,
			ContentMarginLeft = 6,
			ContentMarginRight = 6,
			ContentMarginTop = 3,
			ContentMarginBottom = 3
		};

		likeBtn.AddThemeStyleboxOverride("normal", MakeActionStyle(new Color(0.06f, 0.18f, 0.24f, 0.78f), new Color(0.74f, 0.88f, 0.92f, 0.48f)));
		likeBtn.AddThemeStyleboxOverride("hover", MakeActionStyle(new Color(0.12f, 0.28f, 0.34f, 0.88f), new Color(1.0f, 0.86f, 0.42f, 0.80f)));
		likeBtn.AddThemeStyleboxOverride("pressed", MakeActionStyle(new Color(0.42f, 0.28f, 0.06f, 0.92f), new Color(1.0f, 0.90f, 0.52f, 0.95f), 2));

		static void ApplyLikedVisual(Button btn)
		{
			var likedStyle = MakeActionStyle(new Color(0.84f, 0.58f, 0.12f, 0.95f), new Color(1.0f, 0.92f, 0.58f, 1f), 2);
			btn.Text = "Đã thích";
			btn.AddThemeFontSizeOverride("font_size", 14);
			btn.AddThemeStyleboxOverride("normal", likedStyle);
			btn.AddThemeStyleboxOverride("hover", likedStyle);
			btn.AddThemeStyleboxOverride("pressed", likedStyle);
			btn.AddThemeStyleboxOverride("disabled", likedStyle);
			btn.AddThemeColorOverride("font_color", new Color(1.0f, 0.97f, 0.84f, 1f));
			btn.AddThemeColorOverride("font_disabled_color", new Color(1.0f, 0.97f, 0.84f, 1f));
			btn.Disabled = true;
			btn.MouseDefaultCursorShape = CursorShape.Arrow;
		}

		if (alreadyLiked)
		{
			ApplyLikedVisual(likeBtn);
		}
		else
		{
			likeBtn.Pressed += () =>
			{
				if (!_likedPlayerKeys.Add(likeKey)) return;
				MobileUiHelper.HapticLight();
				ApplyLikedVisual(likeBtn);

				var api = ApiClient.Instance;
				string matchId = _currentSummary?.MatchId;
				if (!_isHistoryMode
					&& api != null
					&& api.HasSavedSession
					&& Guid.TryParse(matchId, out _)
					&& Guid.TryParse(row.PlayerId, out _))
				{
					_ = SendLikePlayerAsync(api, matchId, row.PlayerId, targetName);
				}
				else
				{
					MobileUiHelper.ShowCenterToast(this, $"Đã gửi lượt thích tới {targetName}!", 1.8f);
				}
			};
			UIButtonHelper.AttachBounceEffect(likeBtn);
		}

		wrap.AddChild(likeBtn);

		// Nút Kết bạn nhanh chỉ hiện cho người chơi thật online (không phải bản thân, không phải lịch sử)
		bool canQuickAddFriend = !_isHistoryMode
			&& !row.IsSelf
			&& Guid.TryParse(row.PlayerId, out _)
			&& ApiClient.Instance != null
			&& ApiClient.Instance.HasSavedSession;
		if (canQuickAddFriend)
		{
			string friendKey = row.PlayerId;
			bool alreadyRequested = _friendRequestedPlayerKeys.Contains(friendKey);

			var addFriendBtn = new Button
			{
				Text = "+ Bạn",
				CustomMinimumSize = new Vector2(76, 48),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			if (OrcishFont != null) addFriendBtn.AddThemeFontOverride("font", OrcishFont);
			addFriendBtn.AddThemeFontSizeOverride("font_size", 17);
			addFriendBtn.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 0.99f, 0.96f));
			addFriendBtn.AddThemeColorOverride("font_hover_color", new Color(0.68f, 1.0f, 0.78f, 1f));
			addFriendBtn.AddThemeColorOverride("font_pressed_color", new Color(0.55f, 0.96f, 0.64f, 1f));
			addFriendBtn.AddThemeStyleboxOverride("normal", MakeActionStyle(new Color(0.06f, 0.18f, 0.24f, 0.78f), new Color(0.74f, 0.88f, 0.92f, 0.48f)));
			addFriendBtn.AddThemeStyleboxOverride("hover", MakeActionStyle(new Color(0.10f, 0.30f, 0.24f, 0.88f), new Color(0.55f, 0.96f, 0.64f, 0.84f)));
			addFriendBtn.AddThemeStyleboxOverride("pressed", MakeActionStyle(new Color(0.12f, 0.42f, 0.24f, 0.92f), new Color(0.64f, 0.98f, 0.72f, 0.96f), 2));

			static void ApplyFriendRequestedVisual(Button btn)
			{
				var doneStyle = MakeActionStyle(new Color(0.16f, 0.56f, 0.28f, 0.95f), new Color(0.58f, 0.98f, 0.66f, 1f), 2);
				btn.Text = "Đã gửi";
				btn.AddThemeFontSizeOverride("font_size", 15);
				btn.AddThemeStyleboxOverride("normal", doneStyle);
				btn.AddThemeStyleboxOverride("hover", doneStyle);
				btn.AddThemeStyleboxOverride("pressed", doneStyle);
				btn.AddThemeStyleboxOverride("disabled", doneStyle);
				btn.AddThemeColorOverride("font_color", new Color(0.94f, 1.0f, 0.95f, 1f));
				btn.AddThemeColorOverride("font_disabled_color", new Color(0.94f, 1.0f, 0.95f, 1f));
				btn.Disabled = true;
				btn.MouseDefaultCursorShape = CursorShape.Arrow;
			}

			if (alreadyRequested)
			{
				ApplyFriendRequestedVisual(addFriendBtn);
			}
			else
			{
				addFriendBtn.Pressed += () =>
				{
					if (!_friendRequestedPlayerKeys.Add(friendKey)) return;
					MobileUiHelper.HapticLight();
					addFriendBtn.Disabled = true;
					_ = SendQuickFriendRequestAsync(friendKey, targetName, addFriendBtn, ApplyFriendRequestedVisual);
				};
				UIButtonHelper.AttachBounceEffect(addFriendBtn);
			}

			wrap.AddChild(addFriendBtn);
		}

		// Nút Tố cáo chỉ hiện cho người chơi thật online (ẩn với Bot AI)
		bool isRealOnlinePlayer = !row.IsSelf && Guid.TryParse(row.PlayerId, out _);
		if (isRealOnlinePlayer)
		{
			string reportKey = likeKey;
			bool alreadyReported = _reportedPlayerKeys.Contains(reportKey);
			var reportBtn = new Button
			{
				Text = alreadyReported ? "Đã báo" : "Tố cáo",
				CustomMinimumSize = new Vector2(78, 48),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = alreadyReported ? CursorShape.Arrow : CursorShape.PointingHand
			};
			if (OrcishFont != null) reportBtn.AddThemeFontOverride("font", OrcishFont);
			reportBtn.AddThemeFontSizeOverride("font_size", 15);
			reportBtn.AddThemeColorOverride("font_color", new Color(1f, 0.78f, 0.74f, 0.96f));
			reportBtn.AddThemeColorOverride("font_hover_color", new Color(1f, 0.92f, 0.88f, 1f));
			reportBtn.AddThemeStyleboxOverride("normal", MakeActionStyle(new Color(0.28f, 0.08f, 0.08f, 0.78f), new Color(0.92f, 0.44f, 0.40f, 0.56f)));
			reportBtn.AddThemeStyleboxOverride("hover", MakeActionStyle(new Color(0.42f, 0.12f, 0.12f, 0.90f), new Color(1f, 0.56f, 0.50f, 0.88f)));
			reportBtn.AddThemeStyleboxOverride("pressed", MakeActionStyle(new Color(0.54f, 0.14f, 0.14f, 0.95f), new Color(1f, 0.66f, 0.58f, 0.95f), 2));

			static void ApplyReportedVisual(Button btn)
			{
				var doneStyle = MakeActionStyle(new Color(0.26f, 0.16f, 0.16f, 0.82f), new Color(0.76f, 0.52f, 0.48f, 0.62f));
				btn.Text = "Đã báo";
				btn.AddThemeStyleboxOverride("normal", doneStyle);
				btn.AddThemeStyleboxOverride("hover", doneStyle);
				btn.AddThemeStyleboxOverride("pressed", doneStyle);
				btn.AddThemeStyleboxOverride("disabled", doneStyle);
				btn.AddThemeColorOverride("font_disabled_color", new Color(0.92f, 0.78f, 0.76f, 0.86f));
				btn.Disabled = true;
				btn.MouseDefaultCursorShape = CursorShape.Arrow;
			}

			if (alreadyReported)
			{
				ApplyReportedVisual(reportBtn);
			}
			else
			{
				reportBtn.Pressed += () => OpenReportPlayerDialog(row, reportKey, targetName, () => ApplyReportedVisual(reportBtn));
				UIButtonHelper.AttachBounceEffect(reportBtn);
			}
			wrap.AddChild(reportBtn);
		}

		return wrap;
	}

	private void OpenReportPlayerDialog(MatchSummaryPlayerRow row, string reportKey, string targetName, Action markReported)
	{
		var texFrame = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/panel_modal_avatar_frame.png");
		var texBanner = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/banner_modal_title.png");
		var texCloseNorm = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_normal.png");
		var texClosePress = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_pressed.png");
		var texBtnRed = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png");
		var texBtnTeal = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_teal.png");

		var backdrop = new ColorRect
		{
			Color = new Color(0.01f, 0.04f, 0.07f, 0f),
			MouseFilter = MouseFilterEnum.Stop
		};
		AddChild(backdrop);
		backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_activeReportBackdrop = backdrop;

		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		backdrop.AddChild(center);
		center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

		var dialog = new Control
		{
			CustomMinimumSize = new Vector2(820f, 646f),
			PivotOffset = new Vector2(410f, 323f),
			Scale = new Vector2(0.90f, 0.90f),
			Modulate = new Color(1f, 1f, 1f, 0f),
			MouseFilter = MouseFilterEnum.Stop
		};
		center.AddChild(dialog);

		void Dismiss()
		{
			if (!IsInstanceValid(backdrop)) return;
			if (_activeReportBackdrop == backdrop) _activeReportBackdrop = null;
			var outTw = CreateTween().SetParallel(true);
			outTw.TweenProperty(backdrop, "color:a", 0f, 0.13f);
			outTw.TweenProperty(dialog, "scale", new Vector2(0.92f, 0.92f), 0.13f);
			outTw.TweenProperty(dialog, "modulate:a", 0f, 0.13f);
			outTw.Chain().TweenCallback(Callable.From(() => { if (IsInstanceValid(backdrop)) backdrop.QueueFree(); }));
		}

		backdrop.GuiInput += ev =>
		{
			bool tap = (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (ev is InputEventScreenTouch st && st.Pressed);
			if (tap)
			{
				backdrop.AcceptEvent();
				if (MobileUiHelper.WasKeyboardDismissedThisFrame) return;
				Dismiss();
			}
		};

		var frameBg = new Panel { MouseFilter = MouseFilterEnum.Stop };
		frameBg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		frameBg.OffsetTop = 34f;
		frameBg.AddThemeStyleboxOverride("panel", texFrame != null
			? new StyleBoxTexture { Texture = texFrame, TextureMarginLeft = 68, TextureMarginTop = 68, TextureMarginRight = 68, TextureMarginBottom = 68 }
			: new StyleBoxFlat { BgColor = new Color(0.04f, 0.18f, 0.22f, 0.98f), BorderColor = new Color(0.96f, 0.78f, 0.34f, 0.95f), BorderWidthLeft = 3, BorderWidthTop = 3, BorderWidthRight = 3, BorderWidthBottom = 3, CornerRadiusTopLeft = 20, CornerRadiusTopRight = 20, CornerRadiusBottomLeft = 20, CornerRadiusBottomRight = 20 });
		dialog.AddChild(frameBg);

		// Banner tiêu đề cam đồng bộ toàn game
		var titleBanner = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, ZIndex = 2 };
		titleBanner.SetAnchorsPreset(LayoutPreset.CenterTop);
		titleBanner.OffsetLeft = -230f;
		titleBanner.OffsetTop = -4f;
		titleBanner.OffsetRight = 230f;
		titleBanner.OffsetBottom = 82f;
		if (texBanner != null)
		{
			titleBanner.AddThemeStyleboxOverride("panel", new StyleBoxTexture
			{
				Texture = texBanner,
				TextureMarginLeft = 64, TextureMarginTop = 18, TextureMarginRight = 64, TextureMarginBottom = 18,
				ContentMarginLeft = 40, ContentMarginRight = 40, ContentMarginTop = 10, ContentMarginBottom = 14
			});
		}
		dialog.AddChild(titleBanner);

		var titleLbl = new Label
		{
			Text = "Tố Cáo Người Chơi",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (OrcishFont != null) titleLbl.AddThemeFontOverride("font", OrcishFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 32);
		titleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
		titleLbl.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.12f, 0.02f, 0.96f));
		titleLbl.AddThemeConstantOverride("outline_size", 5);
		titleBanner.AddChild(titleLbl);

		// Nút X đóng tròn đồng bộ góc trên-phải
		var closeBtn = new Button { FocusMode = FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand, ZIndex = 3 };
		closeBtn.SetAnchorsPreset(LayoutPreset.TopRight);
		closeBtn.OffsetLeft = -74f; closeBtn.OffsetTop = 26f; closeBtn.OffsetRight = -6f; closeBtn.OffsetBottom = 94f;
		if (texCloseNorm != null)
		{
			var csN = new StyleBoxTexture { Texture = texCloseNorm };
			var csP = new StyleBoxTexture { Texture = texClosePress ?? texCloseNorm };
			closeBtn.AddThemeStyleboxOverride("normal", csN);
			closeBtn.AddThemeStyleboxOverride("hover", csN);
			closeBtn.AddThemeStyleboxOverride("pressed", csP);
			closeBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		}
		AudioManager.SuppressAutoClick(closeBtn);
		closeBtn.Pressed += Dismiss;
		UIButtonHelper.AttachBounceEffect(closeBtn);
		dialog.AddChild(closeBtn);

		var vb = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		vb.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		vb.OffsetLeft = 64f; vb.OffsetTop = 102f; vb.OffsetRight = -64f; vb.OffsetBottom = -52f;
		vb.AddThemeConstantOverride("separation", 16);
		dialog.AddChild(vb);

		// Thẻ thông tin đối tượng bị tố cáo
		var targetCard = new PanelContainer();
		targetCard.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.025f, 0.13f, 0.17f, 0.88f),
			BorderColor = new Color(0.86f, 0.68f, 0.34f, 0.58f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomLeft = 14, CornerRadiusBottomRight = 14,
			ContentMarginLeft = 18, ContentMarginRight = 18, ContentMarginTop = 12, ContentMarginBottom = 12
		});
		vb.AddChild(targetCard);

		var targetRow = new HBoxContainer();
		targetRow.AddThemeConstantOverride("separation", 16);
		targetCard.AddChild(targetRow);

		targetRow.AddChild(new TextureRect
		{
			Texture = PlayerAvatarCatalog.GetTexture(row.AvatarStyleIndex),
			CustomMinimumSize = new Vector2(58f, 58f),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			SizeFlagsVertical = SizeFlags.ShrinkCenter
		});

		var targetInfo = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
		var tName = new Label { Text = targetName };
		if (OrcishFont != null) tName.AddThemeFontOverride("font", OrcishFont);
		tName.AddThemeFontSizeOverride("font_size", 26);
		tName.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.84f, 1f));
		targetInfo.AddChild(tName);

		bool isAllyRow = _currentSummary != null && row.Team == 1;
		var tSub = new Label { Text = $"{(isAllyRow ? "Đồng đội" : "Đối thủ")}  ·  Cấp {Math.Max(1, row.Level)}  ·  Chọn lý do phù hợp bên dưới" };
		tSub.AddThemeFontSizeOverride("font_size", 18);
		tSub.AddThemeColorOverride("font_color", new Color(0.76f, 0.88f, 0.86f, 0.88f));
		targetInfo.AddChild(tSub);
		targetRow.AddChild(targetInfo);

		string selectedReason = "afk";
		var reasonWidgets = new List<(string Code, Button Btn, Panel Dot)>();
		(string Code, string Title, string Hint)[] reasons =
		{
			("afk", "Phá trận / AFK", "Đứng yên, thoát sớm hoặc cố tình thua"),
			("toxic", "Ngôn từ xúc phạm", "Lời lẽ công kích, thiếu văn hóa"),
			("cheat", "Gian lận / Lỗi game", "Dùng phần mềm lạ hoặc lợi dụng lỗi"),
			("other", "Lý do khác", "Ghi rõ chi tiết tại ô mô tả bên dưới")
		};

		StyleBoxFlat ReasonCardStyle(bool active) => new()
		{
			BgColor = active ? new Color(0.46f, 0.14f, 0.12f, 0.96f) : new Color(0.03f, 0.16f, 0.21f, 0.90f),
			BorderColor = active ? new Color(1f, 0.82f, 0.36f, 0.98f) : new Color(0.32f, 0.56f, 0.58f, 0.52f),
			BorderWidthLeft = active ? 3 : 2, BorderWidthTop = active ? 3 : 2, BorderWidthRight = active ? 3 : 2, BorderWidthBottom = active ? 3 : 2,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomRight = 14, CornerRadiusBottomLeft = 14,
			ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12
		};

		void RefreshReasons()
		{
			foreach (var (code, b, dot) in reasonWidgets)
			{
				bool act = code == selectedReason;
				var st = ReasonCardStyle(act);
				b.AddThemeStyleboxOverride("normal", st);
				b.AddThemeStyleboxOverride("hover", st);
				b.AddThemeStyleboxOverride("pressed", st);
				dot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
				{
					BgColor = act ? new Color(1f, 0.84f, 0.28f, 1f) : new Color(0.08f, 0.22f, 0.26f, 0.90f),
					BorderColor = act ? new Color(1f, 0.97f, 0.78f, 1f) : new Color(0.56f, 0.74f, 0.76f, 0.65f),
					BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
					CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10
				});
			}
		}

		var grid = new GridContainer { Columns = 2 };
		grid.AddThemeConstantOverride("h_separation", 14);
		grid.AddThemeConstantOverride("v_separation", 12);
		foreach (var (code, titleText, hintText) in reasons)
		{
			string capturedCode = code;
			var rb = new Button
			{
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				CustomMinimumSize = new Vector2(0f, 92f),
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			var inner = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			inner.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			inner.OffsetLeft = 16f; inner.OffsetRight = -14f; inner.OffsetTop = 10f; inner.OffsetBottom = -10f;
			inner.AddThemeConstantOverride("separation", 12);
			rb.AddChild(inner);

			var dot = new Panel
			{
				CustomMinimumSize = new Vector2(20f, 20f),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				MouseFilter = MouseFilterEnum.Ignore
			};
			inner.AddChild(dot);

			var textCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
			textCol.AddThemeConstantOverride("separation", 3);
			var rt = new Label { Text = titleText, MouseFilter = MouseFilterEnum.Ignore };
			if (OrcishFont != null) rt.AddThemeFontOverride("font", OrcishFont);
			rt.AddThemeFontSizeOverride("font_size", 22);
			rt.AddThemeColorOverride("font_color", Colors.White);
			textCol.AddChild(rt);

			var rh = new Label { Text = hintText, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore };
			rh.AddThemeFontSizeOverride("font_size", 15);
			rh.AddThemeColorOverride("font_color", new Color(0.84f, 0.90f, 0.88f, 0.82f));
			textCol.AddChild(rh);
			inner.AddChild(textCol);

			rb.Pressed += () => { MobileUiHelper.HapticLight(); selectedReason = capturedCode; RefreshReasons(); };
			UIButtonHelper.AttachBounceEffect(rb);
			reasonWidgets.Add((code, rb, dot));
			grid.AddChild(rb);
		}
		RefreshReasons();
		vb.AddChild(grid);

		// Ô ghi chú chi tiết kèm bộ đếm ký tự
		var noteBox = new PanelContainer();
		noteBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.11f, 0.14f, 0.92f),
			BorderColor = new Color(0.46f, 0.68f, 0.68f, 0.56f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
			ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 8, ContentMarginBottom = 8
		});
		vb.AddChild(noteBox);

		var noteVBox = new VBoxContainer();
		noteVBox.AddThemeConstantOverride("separation", 4);
		noteBox.AddChild(noteVBox);

		var noteEdit = new TextEdit
		{
			PlaceholderText = "Mô tả thêm tình huống vi phạm (không bắt buộc)...",
			CustomMinimumSize = new Vector2(0f, 84f),
			WrapMode = TextEdit.LineWrappingMode.Boundary
		};
		noteEdit.AddThemeFontSizeOverride("font_size", 19);
		noteEdit.AddThemeColorOverride("font_color", Colors.White);
		noteEdit.AddThemeColorOverride("font_placeholder_color", new Color(0.68f, 0.78f, 0.78f, 0.68f));
		noteEdit.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
		noteEdit.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		noteVBox.AddChild(noteEdit);
		MobileUiHelper.AttachKeyboardAvoidance(dialog, noteEdit);

		var counterLbl = new Label { Text = "0/200", HorizontalAlignment = HorizontalAlignment.Right };
		counterLbl.AddThemeFontSizeOverride("font_size", 15);
		counterLbl.AddThemeColorOverride("font_color", new Color(0.76f, 0.86f, 0.84f, 0.72f));
		noteEdit.TextChanged += () =>
		{
			if (noteEdit.Text.Length > 200)
			{
				noteEdit.Text = noteEdit.Text.Substring(0, 200);
				noteEdit.SetCaretColumn(200);
			}
			counterLbl.Text = $"{noteEdit.Text.Length}/200";
		};
		noteVBox.AddChild(counterLbl);

		var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		btnRow.AddThemeConstantOverride("separation", 24);
		vb.AddChild(btnRow);

		StyleBox MakeAssetBtn(Texture2D tex, Color fallbackBg) => tex != null
			? new StyleBoxTexture
			{
				Texture = tex,
				TextureMarginLeft = 36, TextureMarginTop = 0, TextureMarginRight = 36, TextureMarginBottom = 0,
				ContentMarginLeft = 28, ContentMarginRight = 28, ContentMarginTop = 12, ContentMarginBottom = 11
			}
			: new StyleBoxFlat { BgColor = fallbackBg, CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomLeft = 14, CornerRadiusBottomRight = 14 };

		var cancelBtn = new Button
		{
			Text = "Hủy",
			CustomMinimumSize = new Vector2(196f, 64f),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (OrcishFont != null) cancelBtn.AddThemeFontOverride("font", OrcishFont);
		cancelBtn.AddThemeFontSizeOverride("font_size", 25);
		cancelBtn.AddThemeColorOverride("font_color", Colors.White);
		cancelBtn.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.14f, 0.18f, 0.96f));
		cancelBtn.AddThemeConstantOverride("outline_size", 4);
		var tealSt = MakeAssetBtn(texBtnTeal, new Color(0.10f, 0.34f, 0.38f, 0.95f));
		cancelBtn.AddThemeStyleboxOverride("normal", tealSt);
		cancelBtn.AddThemeStyleboxOverride("hover", tealSt);
		cancelBtn.AddThemeStyleboxOverride("pressed", tealSt);
		cancelBtn.Pressed += Dismiss;
		UIButtonHelper.AttachBounceEffect(cancelBtn);
		btnRow.AddChild(cancelBtn);

		var sendBtn = new Button
		{
			Text = "Gửi tố cáo",
			CustomMinimumSize = new Vector2(236f, 64f),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (OrcishFont != null) sendBtn.AddThemeFontOverride("font", OrcishFont);
		sendBtn.AddThemeFontSizeOverride("font_size", 25);
		sendBtn.AddThemeColorOverride("font_color", Colors.White);
		sendBtn.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.04f, 0.04f, 0.96f));
		sendBtn.AddThemeConstantOverride("outline_size", 4);
		var redSt = MakeAssetBtn(texBtnRed, new Color(0.68f, 0.18f, 0.16f, 0.95f));
		sendBtn.AddThemeStyleboxOverride("normal", redSt);
		sendBtn.AddThemeStyleboxOverride("hover", redSt);
		sendBtn.AddThemeStyleboxOverride("pressed", redSt);
		sendBtn.Pressed += () =>
		{
			if (!_reportedPlayerKeys.Add(reportKey)) return;
			MobileUiHelper.HapticMedium();
			string chosenReason = selectedReason;
			string noteText = noteEdit.Text ?? string.Empty;
			markReported?.Invoke();
			Dismiss();

			var api = ApiClient.Instance;
			string matchId = _currentSummary?.MatchId;
			if (api != null && api.HasSavedSession && Guid.TryParse(matchId, out _) && Guid.TryParse(row.PlayerId, out _))
			{
				_ = SendReportPlayerAsync(api, matchId, row.PlayerId, targetName, chosenReason, noteText);
			}
			else
			{
				MobileUiHelper.ShowCenterToast(this, $"Đã ghi nhận tố cáo {targetName}. Cảm ơn bạn!", 2.2f);
			}
		};
		UIButtonHelper.AttachBounceEffect(sendBtn);
		btnRow.AddChild(sendBtn);

		var inTw = CreateTween().SetParallel(true);
		inTw.TweenProperty(backdrop, "color:a", 0.72f, 0.16f);
		inTw.TweenProperty(dialog, "scale", Vector2.One, 0.22f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		inTw.TweenProperty(dialog, "modulate:a", 1f, 0.16f);
	}

	private async Task SendReportPlayerAsync(ApiClient api, string matchId, string targetPlayerId, string targetName, string reason, string note)
	{
		try
		{
			var res = await api.ReportMatchPlayerAsync(matchId, targetPlayerId, reason, note);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			string msg = !string.IsNullOrWhiteSpace(res.Data?.Message)
				? res.Data.Message
				: res.Success
					? $"Đã gửi tố cáo {targetName}. Ban Quản Trị sẽ xem xét!"
					: $"Đã ghi nhận tố cáo {targetName}.";
			MobileUiHelper.ShowCenterToast(this, msg, 2.3f);
		}
		catch
		{
			if (IsInstanceValid(this) && IsInsideTree())
			{
				MobileUiHelper.ShowCenterToast(this, $"Đã ghi nhận tố cáo {targetName}.", 2.0f);
			}
		}
	}

	private async Task SendLikePlayerAsync(ApiClient api, string matchId, string targetPlayerId, string targetName)
	{
		try
		{
			var res = await api.LikeMatchPlayerAsync(matchId, targetPlayerId);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res is { Success: true, Data: { } data })
			{
				if (data.NewlyUnlockedFrameIndices != null && data.NewlyUnlockedFrameIndices.Any())
				{
					_data?.UnlockAvatarFramesFromServer(data.NewlyUnlockedFrameIndices);
					MobileUiHelper.ShowCenterToast(
						this,
						$"Mở khóa Khung Avatar Cặp Đôi mới! (+{data.AffinityDelta} Điểm Thân Thiết · Tổng {data.AffinityPoints})",
						2.8f);
				}
				else if (data.AlreadyLiked)
				{
					MobileUiHelper.ShowCenterToast(
						this,
						$"Bạn đã thích {targetName} trong trận này (Tổng {data.AffinityPoints} Điểm Thân Thiết)",
						2.0f);
				}
				else if (data.AffinityDelta > 0)
				{
					MobileUiHelper.ShowCenterToast(
						this,
						$"Đã thích {targetName}! +{data.AffinityDelta} Điểm Thân Thiết (Tổng {data.AffinityPoints})",
						2.2f);
				}
				else
				{
					MobileUiHelper.ShowCenterToast(this, $"Đã gửi lượt thích tới {targetName}!", 1.8f);
				}
			}
			else
			{
				string msg = !string.IsNullOrWhiteSpace(res?.Message)
					? res.Message
					: $"Đã gửi lượt thích tới {targetName}!";
				MobileUiHelper.ShowCenterToast(this, msg, 2.0f);
			}
		}
		catch (Exception ex)
		{
			GD.PrintErr($"[MatchSummaryScreen] LikeMatchPlayerAsync error: {ex.Message}");
			if (IsInstanceValid(this) && IsInsideTree())
			{
				MobileUiHelper.ShowCenterToast(this, $"Đã gửi lượt thích tới {targetName}!", 1.8f);
			}
		}
	}

	private async Task SendQuickFriendRequestAsync(string targetPlayerId, string targetName, Button addFriendBtn, Action<Button> applyDoneVisual)
	{
		var api = ApiClient.Instance;
		if (api == null)
		{
			_friendRequestedPlayerKeys.Remove(targetPlayerId);
			if (IsInstanceValid(addFriendBtn)) addFriendBtn.Disabled = false;
			return;
		}

		try
		{
			var res = await api.SendFriendRequestAsync(targetPlayerId);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (res.Success)
			{
				if (IsInstanceValid(addFriendBtn)) applyDoneVisual(addFriendBtn);
				string toast = res.Data?.AutoAccepted == true
					? $"Bạn và {targetName} đã trở thành bạn bè!"
					: $"Đã gửi lời mời kết bạn tới {targetName}!";
				MobileUiHelper.ShowCenterToast(this, toast, 2.2f);
			}
			else
			{
				if (res.StatusCode == 409)
				{
					if (IsInstanceValid(addFriendBtn)) applyDoneVisual(addFriendBtn);
				}
				else if (res.StatusCode != 403)
				{
					_friendRequestedPlayerKeys.Remove(targetPlayerId);
					if (IsInstanceValid(addFriendBtn)) addFriendBtn.Disabled = false;
				}
				string msg = !string.IsNullOrWhiteSpace(res.Message)
					? res.Message
					: "Không thể gửi lời mời kết bạn!";
				MobileUiHelper.ShowCenterToast(this, msg, 2.2f);
			}
		}
		catch (Exception ex)
		{
			GD.PrintErr($"[MatchSummaryScreen] SendFriendRequestAsync error: {ex.Message}");
			_friendRequestedPlayerKeys.Remove(targetPlayerId);
			if (IsInstanceValid(addFriendBtn)) addFriendBtn.Disabled = false;
			if (IsInstanceValid(this) && IsInsideTree())
			{
				MobileUiHelper.ShowCenterToast(this, "Không thể kết nối máy chủ để gửi lời mời kết bạn!", 2.0f);
			}
		}
	}

	private static Label CreateStatCell(string text, float width, int fontSize, bool isGoldHighlight)
	{
		var label = new Label
		{
			Text = text,
			CustomMinimumSize = new Vector2(width, 0),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		label.AddThemeFontOverride("font", OrcishFont);
		label.AddThemeFontSizeOverride("font_size", fontSize);
		label.AddThemeColorOverride("font_color", Colors.White);
		label.AddThemeColorOverride("font_outline_color", isGoldHighlight ? new Color(0.28f, 0.14f, 0.02f, 0.90f) : new Color(0.04f, 0.12f, 0.18f, 0.90f));
		label.AddThemeConstantOverride("outline_size", 4);
		return label;
	}

	private void PlayEntryFade()
	{
		var headerBanner = GetNodeOrNull<Control>("HeaderBanner");
		if (headerBanner != null)
		{
			headerBanner.PivotOffset = headerBanner.Size * 0.5f;
			headerBanner.Scale = new Vector2(0.92f, 0.92f);
			headerBanner.Modulate = new Color(1, 1, 1, 0);
			var htw = headerBanner.CreateTween().SetParallel(true);
			htw.TweenProperty(headerBanner, "scale", Vector2.One, 0.28f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			htw.TweenProperty(headerBanner, "modulate:a", 1f, 0.22f);
		}

		if (_mainContent != null)
		{
			_mainContent.Modulate = new Color(1, 1, 1, 0);
			var tween = CreateTween();
			tween.TweenProperty(_mainContent, "modulate:a", 1f, 0.26f)
				.SetDelay(0.06f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}

		if (_rowsVBox != null)
		{
			for (int i = 0; i < _rowsVBox.GetChildCount(); i++)
			{
				if (_rowsVBox.GetChild(i) is not Control rowCtrl) continue;
				rowCtrl.Modulate = new Color(1, 1, 1, 0);
				var rtw = rowCtrl.CreateTween();
				rtw.TweenProperty(rowCtrl, "modulate:a", 1f, 0.24f)
					.SetDelay(0.10f + 0.07f * i)
					.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			}
		}

		if (_slotsRow != null)
		{
			for (int i = 0; i < _slotsRow.GetChildCount(); i++)
			{
				if (_slotsRow.GetChild(i) is not Control slotCtrl) continue;
				slotCtrl.PivotOffset = slotCtrl.CustomMinimumSize * 0.5f;
				slotCtrl.Scale = new Vector2(0.84f, 0.84f);
				slotCtrl.Modulate = new Color(1, 1, 1, 0);
				var stw = slotCtrl.CreateTween().SetParallel(true);
				stw.TweenProperty(slotCtrl, "scale", Vector2.One, 0.28f)
					.SetDelay(0.20f + 0.09f * i)
					.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
				stw.TweenProperty(slotCtrl, "modulate:a", 1f, 0.20f)
					.SetDelay(0.20f + 0.09f * i);
			}
		}
	}

	private void OnHomePressed()
	{
		MobileUiHelper.HapticLight();
		if (_isHistoryMode)
		{
			_onHistoryBackCallback?.Invoke();
			return;
		}
		var rt = RealtimeMatchClient.Instance;
		if (rt != null && string.Equals(rt.ActiveBattlePhase, "ended", System.StringComparison.OrdinalIgnoreCase))
		{
			rt.ClearBattleState();
		}
		GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
	}

	private void OnRematchDuoPressed()
	{
		MobileUiHelper.HapticLight();
		if (_isHistoryMode) return;

		var summary = _currentSummary;
		MatchSummaryPlayerRow teammate = null;
		if (summary?.AllyRows != null)
		{
			foreach (var r in summary.AllyRows)
			{
				if (r != null && !r.IsSelf && Guid.TryParse(r.PlayerId, out _))
				{
					teammate = r;
					break;
				}
			}
		}

		var rt = RealtimeMatchClient.Instance;
		if (rt != null && string.Equals(rt.ActiveBattlePhase, "ended", StringComparison.OrdinalIgnoreCase))
		{
			rt.ClearBattleState();
		}

		var targetPlayType = _data?.SelectedPlayType ?? PlayMatchType.Bot;
		string targetMapId = GameCatalog.ResolveMapForMode(_data?.SelectedMapId, TeamMode.Duo2v2, targetPlayType).Id;

		// Luôn quay về Sảnh và tự mở Phòng Chờ 2v2 (nếu đấu online có đồng đội thật sẽ tự tạo/ghép phòng & mời đồng đội)
		bool hasRealTeammate = summary is { IsOnlinePvp: true } && teammate != null;
		_data?.QueueDuoRematch(
			hasRealTeammate ? teammate.PlayerId : string.Empty,
			hasRealTeammate
				? (string.IsNullOrWhiteSpace(teammate.DisplayName) ? "Đồng đội" : teammate.DisplayName)
				: string.Empty,
			targetMapId,
			targetPlayType);
		GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
	}

	private void BuildMatchStatusStrip()
	{
		// Thanh tóm tắt trận đấu dạng nền mờ không viền ở góc trên phải (cân bằng bố cục với HeaderBanner)
		_matchStatusStrip = new PanelContainer
		{
			Name = "MatchStatusStrip",
			MouseFilter = MouseFilterEnum.Ignore
		};
		_matchStatusStrip.AddThemeStyleboxOverride("panel", MobileUiHelper.CreateSoftFrostedStyle(
			new Color(0.02f, 0.10f, 0.14f, 0.62f), padH: 26f, padV: 12f, radius: 22));
		_matchStatusStrip.SetAnchorsPreset(LayoutPreset.TopRight);
		_matchStatusStrip.OffsetLeft = -820f;
		_matchStatusStrip.OffsetRight = -184f;
		_matchStatusStrip.OffsetTop = 70f;
		_matchStatusStrip.OffsetBottom = 166f;
		AddChild(_matchStatusStrip);

		var row = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		row.AddThemeConstantOverride("separation", 28);
		_matchStatusStrip.AddChild(row);

		_allyBaseHpValLabel = AddStatusMetric(row, "Chợ Ta", "100%", new Color(0.55f, 0.96f, 0.62f, 1f));
		row.AddChild(MakeVerticalDivider());
		_enemyBaseHpValLabel = AddStatusMetric(row, "Chợ Địch", "0%", new Color(1f, 0.56f, 0.52f, 1f));
		row.AddChild(MakeVerticalDivider());
		_totalUnitsValLabel = AddStatusMetric(row, "Quân đã gọi", "0", new Color(1f, 0.90f, 0.52f, 1f));
	}

	private static Label AddStatusMetric(HBoxContainer parent, string caption, string initialValue, Color valueColor)
	{
		var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
		box.AddThemeConstantOverride("separation", 2);
		parent.AddChild(box);

		var capLbl = new Label { Text = caption, HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
		capLbl.AddThemeFontOverride("font", OrcishFont);
		capLbl.AddThemeFontSizeOverride("font_size", 21);
		capLbl.AddThemeColorOverride("font_color", new Color(0.84f, 0.93f, 0.94f, 0.88f));
		box.AddChild(capLbl);

		var valLbl = new Label { Text = initialValue, HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
		valLbl.AddThemeFontOverride("font", OrcishFont);
		valLbl.AddThemeFontSizeOverride("font_size", 30);
		valLbl.AddThemeColorOverride("font_color", valueColor);
		valLbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.08f, 0.10f, 0.90f));
		valLbl.AddThemeConstantOverride("outline_size", 3);
		box.AddChild(valLbl);
		return valLbl;
	}

	private static Control MakeVerticalDivider()
	{
		var line = new ColorRect
		{
			CustomMinimumSize = new Vector2(2, 46),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			Color = new Color(1f, 1f, 1f, 0.16f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		return line;
	}

	private void UpdateMatchStatusStrip(MatchSummaryData summary)
	{
		if (summary == null || _matchStatusStrip == null) return;
		_matchStatusStrip.Visible = summary.HasDetailedStats;
		if (!summary.HasDetailedStats) return;
		if (_allyBaseHpValLabel != null)
		{
			_allyBaseHpValLabel.Text = $"{Mathf.Clamp(summary.AllyBaseHpPercent, 0, 100)}%";
		}
		if (_enemyBaseHpValLabel != null)
		{
			_enemyBaseHpValLabel.Text = $"{Mathf.Clamp(summary.EnemyBaseHpPercent, 0, 100)}%";
		}
		if (_totalUnitsValLabel != null)
		{
			int selfUnits = summary.SelfRow?.UnitsDeployed ?? 0;
			int oppUnits = summary.OpponentRow?.UnitsDeployed ?? 0;
			if (summary.AllyRows is { Count: > 0 })
			{
				selfUnits = 0;
				foreach (var r in summary.AllyRows) selfUnits += Mathf.Max(0, r.UnitsDeployed);
			}
			if (summary.EnemyRows is { Count: > 0 })
			{
				oppUnits = 0;
				foreach (var r in summary.EnemyRows) oppUnits += Mathf.Max(0, r.UnitsDeployed);
			}
			_totalUnitsValLabel.Text = $"{selfUnits} vs {oppUnits}";
		}
	}

	private static string FormatSigned(int value) => value >= 0 ? $"+{value:N0}" : $"{value:N0}";

	private MatchSummaryData BuildFallbackSummary()
	{
		string name = _data?.PlayerName ?? "Nguyễn Văn A";
		int level = _data?.PlayerLevel ?? 12;
		int avatar = _data?.AvatarStyleIndex ?? 0;
		int rankTier = _data?.CurrentSeasonRankIndex ?? 4;
		int rankPts = _data?.CurrentRankPoints ?? 2325;
		int exp = _data?.PlayerExp ?? 1650;
		int expMax = _data?.PlayerExpToNextLevel ?? 2000;

		return new MatchSummaryData
		{
			Victory = true,
			TeamModeLabel = "1v1",
			MapName = "Chợ đầu mối",
			PlayTypeLabel = "Đấu Thường",
			AllyBaseHpPercent = 76,
			EnemyBaseHpPercent = 0,
			DurationSeconds = 222,
			SelfRow = new MatchSummaryPlayerRow
			{
				DisplayName = name,
				Level = level,
				AvatarStyleIndex = avatar,
				UnitsDeployed = 14,
				Kills = 7,
				Damage = 18450,
				MarketLevel = 3,
				RankPointsDelta = 25,
				IsSelf = true,
				IsMvp = true
			},
			OpponentRow = new MatchSummaryPlayerRow
			{
				DisplayName = "Ba Tèo",
				Level = Mathf.Max(1, level - 1),
				AvatarStyleIndex = 1,
				UnitsDeployed = 11,
				Kills = 3,
				Damage = 11200,
				MarketLevel = 2,
				RankPointsDelta = -18,
				IsSelf = false
			},
			CoinsDelta = 250,
			RauDelta = 45,
			ExpDelta = 200,
			RpDelta = 25,
			RankTierAfter = rankTier,
			RankPointsAfter = rankPts,
			LevelAfter = level,
			ExpAfter = exp,
			ExpToNextLevel = expMax
		};
	}
}
