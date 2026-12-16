using System.Collections.Generic;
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
	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/FZ-Orcish.ttf");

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

	private VBoxContainer _rowsVBox;

	private TextureRect _rankBadgeIcon;
	private Label _rankNameLabel;
	private Label _rankPointsLabel;
	private Label _rankDeltaLabel;
	private Label _expProgressText;
	private Label _expGainLabel;
	private TextureProgressBar _expBar;

	private Label _rewardsSectionTitle;
	private Label _coinsAmountLabel;
	private Label _rauAmountLabel;
	private TextureRect _rankRewardIcon;
	private Label _rankRewardAmountLabel;

	private Button _homeBtn;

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

	public override void _Ready()
	{
		MobileUiHelper.ConfigureMobileBackNavigation(this);
		MobileUiHelper.SetKeepScreenOn(false);
		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");

		LoadAssets();
		BindNodes();
		BindSignals();

		if (_data != null)
		{
			_data.MatchSummaryUpdated += OnMatchSummaryUpdated;
		}

		UIButtonHelper.AttachToAllButtons(this);

		var actionsRow = GetNodeOrNull<Control>("ActionsRow");
		if (actionsRow != null)
		{
			float baseLeft = actionsRow.OffsetLeft;
			float baseRight = actionsRow.OffsetRight;
			void ApplySummarySafeArea()
			{
				if (!IsInstanceValid(actionsRow) || !IsInsideTree()) return;
				Vector4 safe = MarketMobile.Utils.MobileUiHelper.GetSafeAreaMargins(this);
				float rightExtra = MarketMobile.Utils.MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 24f, extraGap: 6f, maxExtra: 72f);
				actionsRow.OffsetLeft = baseLeft - rightExtra;
				actionsRow.OffsetRight = baseRight - rightExtra;
			}
			ApplySummarySafeArea();
			MarketMobile.Utils.MobileUiHelper.WatchSafeArea(this, ApplySummarySafeArea);
		}

		var summary = _data?.LastMatchSummary ?? BuildFallbackSummary();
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
	}

	private static StyleBoxTexture CreateRowStyle(string path) => new()
	{
		Texture = GD.Load<Texture2D>(path),
		TextureMarginLeft = 26,
		TextureMarginTop = 22,
		TextureMarginRight = 26,
		TextureMarginBottom = 22,
		ContentMarginLeft = 18,
		ContentMarginTop = 14,
		ContentMarginRight = 24,
		ContentMarginBottom = 14
	};

	private void BindNodes()
	{
		_bannerBg = GetNodeOrNull<TextureRect>("HeaderBanner/BannerBg");
		_headerIcon = GetNodeOrNull<TextureRect>("HeaderBanner/HeaderHBox/HeaderIcon");
		_titleLabel = GetNodeOrNull<Label>("HeaderBanner/HeaderHBox/TextVBox/TitleLabel");
		_subtitleLabel = GetNodeOrNull<Label>("HeaderBanner/HeaderHBox/TextVBox/SubtitleLabel");

		_rowsVBox = GetNodeOrNull<VBoxContainer>("MainContent/RowsVBox");

		_rankBadgeIcon = GetNodeOrNull<TextureRect>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankBadgeIcon");
		_rankNameLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankTextVBox/RankNameLabel");
		_rankPointsLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankTextVBox/RankPointsRow/RankPointsLabel");
		_rankDeltaLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/RankInfoRow/RankTextVBox/RankPointsRow/RankDeltaLabel");
		_expProgressText = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/ExpVBox/ExpHeaderRow/ExpProgressText");
		_expGainLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RankCard/RankVBox/ExpVBox/ExpHeaderRow/ExpGainLabel");
		_expBar = GetNodeOrNull<TextureProgressBar>("MainContent/BottomCardsRow/RankCard/RankVBox/ExpVBox/ExpBar");

		_rewardsSectionTitle = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SectionTitle");
		_coinsAmountLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow/CoinsSlot/VBox/AmountLabel");
		_rauAmountLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow/RauSlot/VBox/AmountLabel");
		_rankRewardIcon = GetNodeOrNull<TextureRect>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow/RankSlot/VBox/Icon");
		_rankRewardAmountLabel = GetNodeOrNull<Label>("MainContent/BottomCardsRow/RewardsCard/RewardsVBox/SlotsRow/RankSlot/VBox/AmountLabel");

		_homeBtn = GetNodeOrNull<Button>("ActionsRow/HomeBtn");
	}

	private void BindSignals()
	{
		if (_homeBtn != null) _homeBtn.Pressed += OnHomePressed;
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
		bool win = summary.Victory;

		// 1. Header banner
		if (_bannerBg != null) _bannerBg.Texture = win ? _texBannerWin : _texBannerLose;
		if (_headerIcon != null) _headerIcon.Texture = win ? _texIconTrophy : _texIconDefeatShield;
		if (_titleLabel != null)
		{
			_titleLabel.Text = win ? "CHIẾN THẮNG!" : "THẤT BẠI!";
			_titleLabel.AddThemeColorOverride("font_color", win ? ColorWinTitle : ColorLoseTitle);
			_titleLabel.AddThemeColorOverride("font_outline_color", win ? ColorWinOutline : ColorLoseOutline);
		}
		if (_subtitleLabel != null)
		{
			int mins = Mathf.Max(0, summary.DurationSeconds) / 60;
			int secs = Mathf.Max(0, summary.DurationSeconds) % 60;
			string modeText = string.IsNullOrWhiteSpace(summary.TeamModeLabel) ? "1v1" : summary.TeamModeLabel;
			_subtitleLabel.Text = $"Tổng kết trận đấu • {modeText} • {mins:00}:{secs:00}";
			_subtitleLabel.AddThemeColorOverride("font_color", win ? ColorWinSubtitle : ColorLoseSubtitle);
		}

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
			_rowsVBox.AddThemeConstantOverride("separation", isCompact ? 8 : 16);

			if (win)
			{
				foreach (var row in allyRows)
				{
					bool gold = row.IsMvp || (!isCompact && row.IsSelf);
					_rowsVBox.AddChild(BuildPlayerRow(row, gold ? _styleRowMvp : _styleRowNormal, isGoldHighlight: gold, showSelfStar: row.IsSelf, isCompact: isCompact));
				}
				foreach (var row in enemyRows)
				{
					_rowsVBox.AddChild(BuildPlayerRow(row, _styleRowNormal, isGoldHighlight: false, showSelfStar: false, isCompact: isCompact));
				}
			}
			else
			{
				foreach (var row in enemyRows)
				{
					bool gold = row.IsMvp && isCompact;
					_rowsVBox.AddChild(BuildPlayerRow(row, gold ? _styleRowMvp : _styleRowDefeatNormal, isGoldHighlight: gold, showSelfStar: false, isCompact: isCompact));
				}
				foreach (var row in allyRows)
				{
					_rowsVBox.AddChild(BuildPlayerRow(row, row.IsSelf ? _styleRowDefeatSelf : _styleRowDefeatNormal, isGoldHighlight: false, showSelfStar: row.IsSelf, isCompact: isCompact));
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
			_rankDeltaLabel.Text = FormatSigned(summary.RpDelta);
			_rankDeltaLabel.AddThemeColorOverride("font_color", summary.RpDelta >= 0 ? ColorPositive : ColorNegative);
		}

		int expMax = Mathf.Max(1, summary.ExpToNextLevel);
		int expVal = Mathf.Clamp(summary.ExpAfter, 0, expMax);
		if (_expProgressText != null) _expProgressText.Text = $"Cấp {summary.LevelAfter} • {expVal:N0} / {expMax:N0}";
		if (_expGainLabel != null) _expGainLabel.Text = $"+{Mathf.Max(0, summary.ExpDelta):N0} EXP";
		if (_expBar != null)
		{
			_expBar.MaxValue = expMax;
			if (animateEntry)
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

		// 4. Rewards card
		if (_rewardsSectionTitle != null)
		{
			_rewardsSectionTitle.Text = win ? "Phần thưởng chiến thắng" : "Phần thưởng an ủi";
		}
		if (_coinsAmountLabel != null)
		{
			_coinsAmountLabel.Text = FormatSigned(summary.CoinsDelta);
		}
		if (_rauAmountLabel != null)
		{
			_rauAmountLabel.Text = FormatSigned(summary.RauDelta);
		}
		if (_rankRewardIcon != null && rankTex != null)
		{
			_rankRewardIcon.Texture = rankTex;
		}
		if (_rankRewardAmountLabel != null)
		{
			_rankRewardAmountLabel.Text = FormatSigned(summary.RpDelta);
			_rankRewardAmountLabel.AddThemeColorOverride("font_color", summary.RpDelta >= 0 ? ColorPositive : ColorNegative);
		}

		if (animateEntry)
		{
			PlayEntryFade();
		}
	}

	private Control BuildPlayerRow(MatchSummaryPlayerRow row, StyleBoxTexture rowStyle, bool isGoldHighlight, bool showSelfStar, bool isCompact = false)
	{
		var panel = new PanelContainer
		{
			CustomMinimumSize = new Vector2(0, isCompact ? 94 : 142),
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
			CustomMinimumSize = isCompact ? new Vector2(56, 66) : new Vector2(82, 96),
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
		int avatarSz = isCompact ? 72 : 106;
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
		nameLabel.AddThemeFontSizeOverride("font_size", isCompact ? 24 : 32);
		nameLabel.AddThemeColorOverride("font_color", Colors.White);
		nameLabel.AddThemeColorOverride("font_outline_color", isGoldHighlight ? new Color(0.28f, 0.14f, 0.02f, 0.92f) : new Color(0.04f, 0.12f, 0.18f, 0.92f));
		nameLabel.AddThemeConstantOverride("outline_size", isCompact ? 3 : 4);
		nameCol.AddChild(nameLabel);

		var levelPill = new PanelContainer
		{
			SizeFlagsHorizontal = SizeFlags.ShrinkBegin
		};
		levelPill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = isGoldHighlight ? new Color(0.95f, 0.85f, 0.56f, 0.92f) : new Color(0.62f, 0.72f, 0.78f, 0.88f),
			CornerRadiusTopLeft = 8,
			CornerRadiusTopRight = 8,
			CornerRadiusBottomRight = 8,
			CornerRadiusBottomLeft = 8,
			ContentMarginLeft = isCompact ? 9 : 12,
			ContentMarginTop = isCompact ? 1 : 3,
			ContentMarginRight = isCompact ? 9 : 12,
			ContentMarginBottom = isCompact ? 1 : 3
		});
		nameCol.AddChild(levelPill);

		var levelLabel = new Label
		{
			Text = $"Cấp {Mathf.Max(1, row.Level)}"
		};
		levelLabel.AddThemeFontOverride("font", OrcishFont);
		levelLabel.AddThemeFontSizeOverride("font_size", isCompact ? 16 : 19);
		levelLabel.AddThemeColorOverride("font_color", isGoldHighlight ? new Color(0.24f, 0.12f, 0.02f, 1f) : new Color(0.08f, 0.16f, 0.22f, 1f));
		levelPill.AddChild(levelLabel);

		// Cột 2: Hạ gục
		hbox.AddChild(CreateStatCell($"{Mathf.Max(0, row.Kills)}", 160, isCompact ? 28 : 36, isGoldHighlight));
		// Cột 3: Sát thương
		hbox.AddChild(CreateStatCell($"{Mathf.Max(0, row.Damage):N0}", 220, isCompact ? 28 : 36, isGoldHighlight));
		// Cột 4: Cấp chợ
		hbox.AddChild(CreateStatCell($"Cấp {Mathf.Clamp(row.MarketLevel, 1, 3)}", 200, isCompact ? 26 : 34, isGoldHighlight));

		// Cột 5: Điểm hạng (+/- kèm mũi tên)
		var rpCol = new HBoxContainer
		{
			CustomMinimumSize = new Vector2(200, 0),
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
		rpLabel.AddThemeFontSizeOverride("font_size", isCompact ? 28 : 34);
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

		return panel;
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
		var mainContent = GetNodeOrNull<Control>("MainContent");
		if (mainContent != null)
		{
			mainContent.Modulate = new Color(1, 1, 1, 0);
			var tween = CreateTween();
			tween.TweenProperty(mainContent, "modulate:a", 1f, 0.28f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
	}

	private void OnHomePressed()
	{
		var rt = RealtimeMatchClient.Instance;
		if (rt != null && string.Equals(rt.ActiveBattlePhase, "ended", System.StringComparison.OrdinalIgnoreCase))
		{
			rt.ClearBattleState();
		}
		GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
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
			DurationSeconds = 222,
			SelfRow = new MatchSummaryPlayerRow
			{
				DisplayName = name,
				Level = level,
				AvatarStyleIndex = avatar,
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
