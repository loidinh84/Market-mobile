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

	private VBoxContainer _mainContent;
	private Control _tableHeaderBar;
	private VBoxContainer _rowsVBox;
	private Control _bottomCardsRow;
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
	private Control _colUnitsHeader;
	private Control _colKillsHeader;
	private Control _colDamageHeader;
	private Control _colMarketHeader;
	private Control _colRankHeader;
	private Control _colLikeHeaderSpacer;
	private Control _coinsSlot;
	private Control _rauSlot;
	private Control _rankSlot;
	private Label _coinsAmountLabel;
	private Label _rauAmountLabel;
	private TextureRect _rankRewardIcon;
	private Label _rankRewardAmountLabel;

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
	private string _likedMatchId = string.Empty;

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
		var mainContent = GetNodeOrNull<Control>("MainContent");
		var actionsRow = GetNodeOrNull<Control>("ActionsRow");
		float baseHeaderLeft = headerBanner?.OffsetLeft ?? 0f;
		float baseHeaderRight = headerBanner?.OffsetRight ?? 776f;
		float baseHeaderTop = headerBanner?.OffsetTop ?? 26f;
		float baseHeaderBottom = headerBanner?.OffsetBottom ?? 204f;
		float baseMainLeft = mainContent?.OffsetLeft ?? 224f;
		float baseMainRight = mainContent?.OffsetRight ?? -224f;
		float baseMainTop = mainContent?.OffsetTop ?? 242f;
		float baseMainBottom = mainContent?.OffsetBottom ?? -132f;
		float baseActionsLeft = actionsRow?.OffsetLeft ?? -824f;
		float baseActionsRight = actionsRow?.OffsetRight ?? -224f;
		float baseActionsTop = actionsRow?.OffsetTop ?? -120f;
		float baseActionsBottom = actionsRow?.OffsetBottom ?? -26f;

		void ApplySummarySafeArea()
		{
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			Vector4 safe = MarketMobile.Utils.MobileUiHelper.GetSafeAreaMargins(this);
			float headerLeftExtra = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 28f, extraGap: 8f, maxExtra: 90f);
			float topExtra = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.Y, builtInMargin: 26f, extraGap: 4f, maxExtra: 20f);
			float bottomExtra = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.W, builtInMargin: 26f, extraGap: 6f, maxExtra: 32f);
			float sideLeftExtra = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 180f, extraGap: 6f, maxExtra: 54f);
			float sideRightExtra = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 180f, extraGap: 6f, maxExtra: 54f);

			float compactHeaderShift = _isCompactSummaryLayout ? -14f : 0f;
			float effectiveMainTop = (_isCompactSummaryLayout ? 190f : baseMainTop) + topExtra;
			float effectiveMainBottom = (_isCompactSummaryLayout ? -114f : baseMainBottom) - bottomExtra;

			if (headerBanner != null && IsInstanceValid(headerBanner))
			{
				headerBanner.OffsetLeft = baseHeaderLeft + headerLeftExtra;
				headerBanner.OffsetRight = baseHeaderRight + headerLeftExtra;
				headerBanner.OffsetTop = baseHeaderTop + topExtra + compactHeaderShift;
				headerBanner.OffsetBottom = baseHeaderBottom + topExtra + compactHeaderShift;
			}
			if (mainContent != null && IsInstanceValid(mainContent))
			{
				mainContent.OffsetLeft = baseMainLeft + sideLeftExtra;
				mainContent.OffsetRight = baseMainRight - sideRightExtra;
				mainContent.OffsetTop = effectiveMainTop;
				mainContent.OffsetBottom = effectiveMainBottom;
			}
			if (actionsRow != null && IsInstanceValid(actionsRow))
			{
				actionsRow.OffsetLeft = baseActionsLeft - sideRightExtra;
				actionsRow.OffsetRight = baseActionsRight - sideRightExtra;
				actionsRow.OffsetTop = (_isCompactSummaryLayout ? -104f : baseActionsTop) - bottomExtra;
				actionsRow.OffsetBottom = (_isCompactSummaryLayout ? -16f : baseActionsBottom) - bottomExtra;
			}
			if (_matchStatusStrip != null && IsInstanceValid(_matchStatusStrip))
			{
				_matchStatusStrip.OffsetLeft = -(740f + sideRightExtra);
				_matchStatusStrip.OffsetRight = -(184f + sideRightExtra);
				_matchStatusStrip.OffsetTop = (_isCompactSummaryLayout ? 54f : 70f) + topExtra;
				_matchStatusStrip.OffsetBottom = (_isCompactSummaryLayout ? 148f : 166f) + topExtra;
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

		_styleRowMvpCompact = CreateRowStyle(SummaryBase + "panels/row_player_mvp.png", padV: 6f);
		_styleRowNormalCompact = CreateRowStyle(SummaryBase + "panels/row_player_normal.png", padV: 6f);
		_styleRowDefeatNormalCompact = CreateRowStyle(SummaryBase + "panels/row_player_defeat_normal.png", padV: 6f);
		_styleRowDefeatSelfCompact = CreateRowStyle(SummaryBase + "panels/row_player_defeat_self.png", padV: 6f);
	}

	private static StyleBoxTexture CreateRowStyle(string path, float padV = 14f) => new()
	{
		Texture = GD.Load<Texture2D>(path),
		TextureMarginLeft = 26,
		TextureMarginTop = 22,
		TextureMarginRight = 26,
		TextureMarginBottom = 22,
		ContentMarginLeft = 18,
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
				CustomMinimumSize = new Vector2(106, 0),
				Visible = false,
				MouseFilter = MouseFilterEnum.Ignore
			};
			headerCols.AddChild(_colLikeHeaderSpacer);
		}

		_rankBadgeIcon = GetNodeOrNull<TextureRect>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankBadgeIcon");
		_rankNameLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankTextVBox/RankNameLabel");
		_rankPointsLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankTextVBox/RankPointsRow/RankPointsLabel");
		_rankDeltaLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankTextVBox/RankPointsRow/RankDeltaLabel");
		_expProgressText = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/ExpVBox/ExpHeaderRow/ExpProgressText");
		_expGainLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/ExpVBox/ExpHeaderRow/ExpGainLabel");
		_expBar = GetNodeOrNull<TextureProgressBar>("MainContent/BottomCardsRow/RankCard/RankVBox/ExpVBox/ExpBar");

		_rewardsVBox = GetNodeOrNull<VBoxContainer>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox");
		_rewardsSectionTitle = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SectionTitle");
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

		_homeBtn = GetNodeOrNull<Button>("ActionsRow/HomeBtn");
		BuildRematchDuoButton();
	}

	private void BuildRematchDuoButton()
	{
		if (GetNodeOrNull<HBoxContainer>("ActionsRow") is not HBoxContainer actionsRow) return;

		static StyleBoxFlat MakeRematchStyle(Color bg, Color border, int borderBottom = 4) => new()
		{
			BgColor = bg,
			BorderColor = border,
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = borderBottom,
			CornerRadiusTopLeft = 20,
			CornerRadiusTopRight = 20,
			CornerRadiusBottomRight = 20,
			CornerRadiusBottomLeft = 20,
			ContentMarginLeft = 32,
			ContentMarginRight = 32,
			ContentMarginTop = 12,
			ContentMarginBottom = 12,
			ShadowColor = new Color(0.05f, 0.04f, 0.02f, 0.42f),
			ShadowSize = 6,
			ShadowOffset = new Vector2(0, 3)
		};

		_rematchDuoBtn = new Button
		{
			Name = "RematchDuoBtn",
			Text = "Chơi tiếp tổ đội",
			CustomMinimumSize = new Vector2(332, 92),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand,
			Visible = false
		};
		if (OrcishFont != null) _rematchDuoBtn.AddThemeFontOverride("font", OrcishFont);
		_rematchDuoBtn.AddThemeFontSizeOverride("font_size", 31);
		_rematchDuoBtn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.94f, 1f));
		_rematchDuoBtn.AddThemeColorOverride("font_hover_color", Colors.White);
		_rematchDuoBtn.AddThemeColorOverride("font_pressed_color", new Color(1f, 0.95f, 0.82f, 1f));
		_rematchDuoBtn.AddThemeColorOverride("font_outline_color", new Color(0.32f, 0.14f, 0.02f, 0.95f));
		_rematchDuoBtn.AddThemeConstantOverride("outline_size", 5);
		_rematchDuoBtn.AddThemeStyleboxOverride("normal", MakeRematchStyle(new Color(0.86f, 0.54f, 0.10f, 0.98f), new Color(1.0f, 0.86f, 0.42f, 0.96f)));
		_rematchDuoBtn.AddThemeStyleboxOverride("hover", MakeRematchStyle(new Color(0.94f, 0.62f, 0.14f, 1f), new Color(1.0f, 0.92f, 0.56f, 1f)));
		_rematchDuoBtn.AddThemeStyleboxOverride("pressed", MakeRematchStyle(new Color(0.72f, 0.42f, 0.06f, 0.98f), new Color(1.0f, 0.82f, 0.36f, 0.96f), borderBottom: 2));
		_rematchDuoBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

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
			ApplyCompactLayoutMode(isCompact);
			_rowsVBox.AddThemeConstantOverride("separation", isCompact ? 5 : 16);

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
				if (isCompact) _rowsVBox.AddChild(BuildTeamDivider("ĐỘI ĐỊCH · THẤT BẠI", new Color(1.0f, 0.56f, 0.52f, 0.95f)));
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
				if (isCompact) _rowsVBox.AddChild(BuildTeamDivider("ĐỘI TA · THẤT BẠI", new Color(0.48f, 0.92f, 0.90f, 1f)));
				foreach (var row in allyRows)
				{
					// Ở 2v2, Đội Ta luôn dùng sắc xanh ngọc để phân tách rõ 2 phe thay vì trùng màu đỏ của Đội Địch
					var rowStyle = isCompact ? allyStyle : (row.IsSelf ? defeatSelfStyle : enemyStyle);
					_rowsVBox.AddChild(BuildPlayerRow(row, rowStyle, isGoldHighlight: false, showSelfStar: row.IsSelf, isCompact: isCompact, showDetailStats: hasDetailStats, showRankCol: showRankCol, showLikeAction: is2v2));
				}
			}
		}

		// 3. Rank & EXP card
		int rankIdx = Mathf.Clamp(summary.RankTierAfter, 0, ProfileModal.RankTiers.Length - 1);
		var rankInfo = ProfileModal.RankTiers[rankIdx];
		var rankTex = GD.Load<Texture2D>(rankInfo.TexturePath);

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
			_partyBonusLabel.Text = $"🤝 Thưởng Tổ Đội Bạn Bè: +20% Vàng (+{Mathf.Max(0, summary.PartyBonusCoins)}) · +15% EXP (+{Mathf.Max(0, summary.PartyBonusExp)})";
		}
		if (_coinsSlot != null) _coinsSlot.Visible = summary.CoinsDelta != 0 || (summary.RauDelta == 0 && !showRankCol);
		if (_rauSlot != null) _rauSlot.Visible = summary.RauDelta != 0;
		if (_rankSlot != null) _rankSlot.Visible = showRankCol;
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
			PlayEntryFade();
		}
		else
		{
			if (_coinsAmountLabel != null) _coinsAmountLabel.Text = FormatSigned(summary.CoinsDelta);
			if (_rauAmountLabel != null) _rauAmountLabel.Text = FormatSigned(summary.RauDelta);
			if (_rankRewardAmountLabel != null) _rankRewardAmountLabel.Text = FormatSigned(summary.RpDelta);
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

	private void ApplyCompactLayoutMode(bool isCompact)
	{
		_isCompactSummaryLayout = isCompact;
		_mainContent?.AddThemeConstantOverride("separation", isCompact ? 10 : 16);
		_rewardsVBox?.AddThemeConstantOverride("separation", isCompact ? 8 : 14);
		if (_tableHeaderBar != null)
		{
			_tableHeaderBar.CustomMinimumSize = new Vector2(0, isCompact ? 50 : 62);
		}
		if (_rankBadgeIcon != null)
		{
			_rankBadgeIcon.CustomMinimumSize = isCompact ? new Vector2(78, 78) : new Vector2(104, 104);
		}
		Vector2 rewardSlotSize = isCompact ? new Vector2(154, 126) : new Vector2(184, 182);
		Vector2 rewardIconSize = isCompact ? new Vector2(52, 48) : new Vector2(62, 58);
		foreach (var slot in new[] { _coinsSlot, _rauSlot, _rankSlot })
		{
			if (slot == null) continue;
			slot.CustomMinimumSize = rewardSlotSize;
			if (slot.GetNodeOrNull<TextureRect>("VBox/Icon") is TextureRect iconRect)
			{
				iconRect.CustomMinimumSize = rewardIconSize;
			}
			if (slot.GetNodeOrNull<Label>("VBox/AmountLabel") is Label amtLbl)
			{
				amtLbl.AddThemeFontSizeOverride("font_size", isCompact ? 26 : 30);
			}
		}
		if (_homeBtn != null)
		{
			_homeBtn.CustomMinimumSize = isCompact ? new Vector2(300, 82) : new Vector2(316, 92);
		}
		if (_rematchDuoBtn != null)
		{
			_rematchDuoBtn.CustomMinimumSize = isCompact ? new Vector2(316, 82) : new Vector2(332, 92);
		}
		_applySafeAreaAction?.Invoke();
	}

	private static Control BuildTeamDivider(string text, Color accentColor)
	{
		var row = new HBoxContainer
		{
			CustomMinimumSize = new Vector2(0, 22),
			MouseFilter = MouseFilterEnum.Ignore
		};
		row.AddThemeConstantOverride("separation", 10);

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
		lbl.AddThemeFontSizeOverride("font_size", 18);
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

		return row;
	}

	private Control BuildPlayerRow(MatchSummaryPlayerRow row, StyleBoxTexture rowStyle, bool isGoldHighlight, bool showSelfStar, bool isCompact = false, bool showDetailStats = true, bool showRankCol = true, bool showLikeAction = false)
	{
		var panel = new PanelContainer
		{
			CustomMinimumSize = new Vector2(0, isCompact ? 72 : 142),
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
		playerGroup.AddThemeConstantOverride("separation", isCompact ? 10 : 16);
		hbox.AddChild(playerGroup);

		// Huy hiệu MVP / SVP
		var badgeWrap = new Control
		{
			CustomMinimumSize = isCompact ? new Vector2(46, 52) : new Vector2(82, 96),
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
		int avatarSz = isCompact ? 56 : 106;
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
			int starSz = isCompact ? 24 : 30;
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
		nameCol.AddThemeConstantOverride("separation", isCompact ? 3 : 6);
		playerGroup.AddChild(nameCol);

		string displayName = isCompact && row.IsSelf ? $"{row.DisplayName} (Bạn)" : row.DisplayName;
		var nameLabel = new Label
		{
			Text = displayName,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
		};
		nameLabel.AddThemeFontOverride("font", OrcishFont);
		nameLabel.AddThemeFontSizeOverride("font_size", isCompact ? 24 : 34);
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
			padH: isCompact ? 10f : 16f,
			padV: isCompact ? 1f : 4f,
			radius: 12));
		nameCol.AddChild(levelPill);

		var levelLabel = new Label
		{
			Text = $"Cấp {Mathf.Max(1, row.Level)}"
		};
		levelLabel.AddThemeFontOverride("font", OrcishFont);
		levelLabel.AddThemeFontSizeOverride("font_size", isCompact ? 16 : 22);
		levelLabel.AddThemeColorOverride("font_color", isGoldHighlight ? new Color(1f, 0.94f, 0.72f, 1f) : new Color(0.88f, 0.96f, 0.97f, 0.96f));
		levelPill.AddChild(levelLabel);

		if (showDetailStats)
		{
			// Cột 2: Quân đã gọi
			hbox.AddChild(CreateStatCell($"{Mathf.Max(0, row.UnitsDeployed)}", 132, isCompact ? 29 : 36, isGoldHighlight));
			// Cột 3: Hạ gục
			hbox.AddChild(CreateStatCell($"{Mathf.Max(0, row.Kills)}", 126, isCompact ? 29 : 36, isGoldHighlight));
			// Cột 4: Sát thương
			hbox.AddChild(CreateStatCell($"{Mathf.Max(0, row.Damage):N0}", 184, isCompact ? 29 : 36, isGoldHighlight));
			// Cột 5: Cấp chợ
			hbox.AddChild(CreateStatCell($"Cấp {Mathf.Clamp(row.MarketLevel, 1, 3)}", 152, isCompact ? 27 : 33, isGoldHighlight));
		}

		// Cột 6: Điểm hạng (+/- kèm mũi tên) — chỉ hiện ở chế độ Xếp hạng / có cộng trừ điểm hạng
		if (showRankCol)
		{
			var rpCol = new HBoxContainer
			{
				CustomMinimumSize = new Vector2(174, 0),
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
					CustomMinimumSize = new Vector2(106, 0),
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
	}

	private Control BuildLikeActionCell(MatchSummaryPlayerRow row)
	{
		var wrap = new HBoxContainer
		{
			CustomMinimumSize = new Vector2(106, 0),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			Alignment = BoxContainer.AlignmentMode.Center
		};
		wrap.AddThemeConstantOverride("separation", 6);

		string likeKey = !string.IsNullOrWhiteSpace(row.PlayerId)
			? row.PlayerId
			: $"{row.Team}:{row.DisplayName}";
		string targetName = string.IsNullOrWhiteSpace(row.DisplayName) ? "người chơi" : row.DisplayName;
		bool alreadyLiked = _likedPlayerKeys.Contains(likeKey);

		var likeBtn = new Button
		{
			Text = "👍",
			CustomMinimumSize = new Vector2(46, 42),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (OrcishFont != null) likeBtn.AddThemeFontOverride("font", OrcishFont);
		likeBtn.AddThemeFontSizeOverride("font_size", 20);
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
			ContentMarginLeft = 4,
			ContentMarginRight = 4,
			ContentMarginTop = 2,
			ContentMarginBottom = 2
		};

		likeBtn.AddThemeStyleboxOverride("normal", MakeActionStyle(new Color(0.06f, 0.18f, 0.24f, 0.72f), new Color(0.74f, 0.88f, 0.92f, 0.42f)));
		likeBtn.AddThemeStyleboxOverride("hover", MakeActionStyle(new Color(0.12f, 0.28f, 0.34f, 0.86f), new Color(1.0f, 0.86f, 0.42f, 0.78f)));
		likeBtn.AddThemeStyleboxOverride("pressed", MakeActionStyle(new Color(0.42f, 0.28f, 0.06f, 0.90f), new Color(1.0f, 0.90f, 0.52f, 0.95f), 2));

		static void ApplyLikedVisual(Button btn)
		{
			var likedStyle = MakeActionStyle(new Color(0.84f, 0.58f, 0.12f, 0.95f), new Color(1.0f, 0.92f, 0.58f, 1f), 2);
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
					MobileUiHelper.ShowCenterToast(this, $"👍 Đã gửi lượt thích tới {targetName}!", 1.8f);
				}
			};
			UIButtonHelper.AttachBounceEffect(likeBtn);
		}

		wrap.AddChild(likeBtn);

		// Nút Kết bạn nhanh ('➕') chỉ hiện cho người chơi thật online (không phải bản thân, không phải lịch sử)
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
				Text = "➕",
				CustomMinimumSize = new Vector2(46, 42),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			if (OrcishFont != null) addFriendBtn.AddThemeFontOverride("font", OrcishFont);
			addFriendBtn.AddThemeFontSizeOverride("font_size", 20);
			addFriendBtn.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 0.99f, 0.96f));
			addFriendBtn.AddThemeColorOverride("font_hover_color", new Color(0.68f, 1.0f, 0.78f, 1f));
			addFriendBtn.AddThemeColorOverride("font_pressed_color", new Color(0.55f, 0.96f, 0.64f, 1f));
			addFriendBtn.AddThemeStyleboxOverride("normal", MakeActionStyle(new Color(0.06f, 0.18f, 0.24f, 0.72f), new Color(0.74f, 0.88f, 0.92f, 0.42f)));
			addFriendBtn.AddThemeStyleboxOverride("hover", MakeActionStyle(new Color(0.10f, 0.30f, 0.24f, 0.88f), new Color(0.55f, 0.96f, 0.64f, 0.84f)));
			addFriendBtn.AddThemeStyleboxOverride("pressed", MakeActionStyle(new Color(0.12f, 0.42f, 0.24f, 0.92f), new Color(0.64f, 0.98f, 0.72f, 0.96f), 2));

			static void ApplyFriendRequestedVisual(Button btn)
			{
				var doneStyle = MakeActionStyle(new Color(0.16f, 0.56f, 0.28f, 0.95f), new Color(0.58f, 0.98f, 0.66f, 1f), 2);
				btn.Text = "✓";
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

		return wrap;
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
						$"🎉 Mở khóa Khung Avatar Cặp Đôi mới! (+{data.AffinityDelta} Điểm Thân Thiết · Tổng {data.AffinityPoints})",
						2.8f);
				}
				else if (data.AlreadyLiked)
				{
					MobileUiHelper.ShowCenterToast(
						this,
						$"👍 Bạn đã thích {targetName} trong trận này (Tổng {data.AffinityPoints} Điểm Thân Thiết)",
						2.0f);
				}
				else if (data.AffinityDelta > 0)
				{
					MobileUiHelper.ShowCenterToast(
						this,
						$"👍 Đã thích {targetName}! +{data.AffinityDelta} Điểm Thân Thiết (Tổng {data.AffinityPoints})",
						2.2f);
				}
				else
				{
					MobileUiHelper.ShowCenterToast(this, $"👍 Đã gửi lượt thích tới {targetName}!", 1.8f);
				}
			}
			else
			{
				string msg = !string.IsNullOrWhiteSpace(res?.Message)
					? res.Message
					: $"👍 Đã gửi lượt thích tới {targetName}!";
				MobileUiHelper.ShowCenterToast(this, msg, 2.0f);
			}
		}
		catch (Exception ex)
		{
			GD.PrintErr($"[MatchSummaryScreen] LikeMatchPlayerAsync error: {ex.Message}");
			if (IsInstanceValid(this) && IsInsideTree())
			{
				MobileUiHelper.ShowCenterToast(this, $"👍 Đã gửi lượt thích tới {targetName}!", 1.8f);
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
					? $"🤝 Bạn và {targetName} đã trở thành bạn bè!"
					: $"✓ Đã gửi lời mời kết bạn tới {targetName}!";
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

		var mainContent = GetNodeOrNull<Control>("MainContent");
		if (mainContent != null)
		{
			mainContent.Modulate = new Color(1, 1, 1, 0);
			var tween = CreateTween();
			tween.TweenProperty(mainContent, "modulate:a", 1f, 0.26f)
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

		var slotsRow = GetNodeOrNull<Control>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow");
		if (slotsRow != null)
		{
			for (int i = 0; i < slotsRow.GetChildCount(); i++)
			{
				if (slotsRow.GetChild(i) is not Control slotCtrl) continue;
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

		if (summary is { IsOnlinePvp: true } && teammate != null)
		{
			_data?.QueueDuoRematch(
				teammate.PlayerId,
				string.IsNullOrWhiteSpace(teammate.DisplayName) ? "Đồng đội" : teammate.DisplayName,
				_data.SelectedMapId,
				_data.SelectedPlayType);
			GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
			return;
		}

		// Trận offline 2v2 với Bot -> vào nhanh màn chuẩn bị trận 2v2 mới
		GetTree().ChangeSceneToFile("res://scenes/ui/pre_match_prep_screen.tscn");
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
