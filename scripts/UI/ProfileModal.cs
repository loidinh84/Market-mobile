using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Popup Hồ sơ người chơi sử dụng modal_bamboo_ultraslim.png (khung tre ngọc-vàng) và profile_banner_clean.png (cờ đỏ).
/// Hiển thị thanh EXP, mức Rank mùa hiện tại và Rank cao nhất từng đạt (7 bậc rank),
/// kèm đổi tên, sao chép ID và thành tích chiến đấu.
/// </summary>
public partial class ProfileModal : Control
{
	[Signal]
	public delegate void ClosedEventHandler();

	public readonly struct RankTierInfo
	{
		public readonly string Name;
		public readonly string TexturePath;
		public readonly Color AccentColor;

		public RankTierInfo(string name, string texturePath, Color accentColor)
		{
			Name = name;
			TexturePath = texturePath;
			AccentColor = accentColor;
		}
	}

	public static readonly RankTierInfo[] RankTiers =
	{
		new("Đồng",         "res://assets/sprites/ui/ranks_128x128/rank_01_dong.png",         new Color(0.90f, 0.64f, 0.44f, 1f)),
		new("Bạc",          "res://assets/sprites/ui/ranks_128x128/rank_02_bac.png",          new Color(0.86f, 0.92f, 0.98f, 1f)),
		new("Vàng",         "res://assets/sprites/ui/ranks_128x128/rank_03_vang.png",         new Color(1.00f, 0.85f, 0.36f, 1f)),
		new("Ngọc Bích",    "res://assets/sprites/ui/ranks_128x128/rank_04_ngoc_bich.png",    new Color(0.45f, 0.96f, 0.72f, 1f)),
		new("Kim Cương",    "res://assets/sprites/ui/ranks_128x128/rank_05_kim_cuong.png",    new Color(0.50f, 0.91f, 1.00f, 1f)),
		new("Đại Cao Thủ",  "res://assets/sprites/ui/ranks_128x128/rank_06_dai_cao_thu.png",  new Color(0.84f, 0.62f, 1.00f, 1f)),
		new("Thách Đấu",    "res://assets/sprites/ui/ranks_128x128/rank_07_thach_dau.png",    new Color(1.00f, 0.64f, 0.32f, 1f))
	};

	/// <summary>
	/// Mặc định tắt (false) để người chơi không thể tự bấm đổi bậc Rank hiển thị.
	/// </summary>
	[Export] public bool AllowClickToPreviewRanks { get; set; } = false;

	private Control _backdrop;
	private Control _dialogFrame;
	private Button _closeBtn;

	// Left Scroll Column (Avatar + Name + EXP + Season Rank + Highest Rank)
	private TextureRect _avatarTexture;
	private Button _scrollEditBtn;
	private Label _scrollNameLabel;
	private Label _levelLabel;
	private Label _expValueLabel;
	private ProgressBar _expBar;
	private Button _currentRankBtn;
	private TextureRect _currentRankIcon;
	private Label _currentRankNameLabel;
	private Label _currentRankSubLabel;
	private Button _highestRankBtn;
	private TextureRect _highestRankIcon;
	private Label _highestRankNameLabel;

	// Right Info Column
	private LineEdit _nameInput;
	private Button _saveNameBtn;
	private Label _renameCardCountLabel;
	private Label _nameStatusLabel;
	private Label _accountIdLabel;
	private Button _copyIdBtn;
	private Label _statMatchesValue;
	private Label _statWinRateValue;
	private Label _statHeroesValue;
	private Label _statSkinsValue;

	// Avatar Picker Modal
	private Control _avatarPickerModal;
	private Control _avatarPickerBackdrop;
	private Control _avatarPickerFrame;
	private Button _avatarPickerCloseBtn;
	private Button _avatarPickerCancelBtn;
	private Button _avatarPickerConfirmBtn;
	private TextureRect _avatarPreviewTex;
	private Label _avatarPreviewPillLabel;
	private Label _avatarPreviewNameLabel;
	private ScrollContainer _avatarScroll;
	private GridContainer _avatarGrid;
	private readonly Control[] _avatarSelectedBorders = new Control[PlayerAvatarCatalog.Count];
	private readonly Control[] _avatarCheckBadges = new Control[PlayerAvatarCatalog.Count];
	private int _draftAvatarIndex = 0;
	private Tween _avatarPickerTween;

	private readonly Texture2D[] _rankTextures = new Texture2D[7];
	private int _previewCurrentRank = 3;
	private int _previewHighestRank = 6;

	// Match History Modal
	private static Font ProfileOrcishFont => MobileUiHelper.DisplayFont;
	private static Font ProfileBodyFont => MobileUiHelper.BodyFont;
	private static readonly Texture2D TexHistModalFrame = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/panel_modal_avatar_frame.png");
	private static readonly Texture2D TexHistTitleBanner = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/banner_modal_title.png");
	private static readonly Texture2D TexHistCloseX = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_normal.png");
	private static readonly Texture2D TexHistCloseXPressed = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_pressed.png");
	private static readonly Texture2D TexHistGridTray = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/panel_grid_tray.png");
	private static readonly Texture2D TexHistBtnGreen = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
	private static readonly Texture2D TexHistBtnRed = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png");
	private static readonly Texture2D TexHistPillAmber = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_amber.png");
	private static readonly Texture2D TexHistRowWin = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/summary/panels/row_player_normal.png");
	private static readonly Texture2D TexHistRowLose = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/summary/panels/row_player_defeat_normal.png");
	private static readonly Texture2D TexHistIconWin = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/summary/icons/icon_trophy_gold.png");
	private static readonly Texture2D TexHistIconLose = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/summary/icons/icon_defeat_shield.png");
	private static readonly Texture2D TexHistIconDraw = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/summary/icons/icon_rank_diamond.png");
	private static readonly Texture2D TexHistAvatarGold = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/summary/controls/frame_avatar_gold.png");
	private static readonly Texture2D TexHistAvatarSlate = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/summary/controls/frame_avatar_slate.png");
	private static readonly PackedScene MatchSummaryPageScene = GD.Load<PackedScene>("res://scenes/ui/match_summary_screen.tscn");
	private Button _matchHistoryBtn;
	private Control _historyModal;
	private Control _historyDim;
	private Control _historyFrame;
	private VBoxContainer _historyListVBox;
	private Label _historyStatusLabel;
	private Tween _historyTween;
	private bool _isLoadingHistory = false;
	private MatchSummaryScreen _detailPage;
	private Tween _detailTween;

	private PlayerDataManager _data;
	private Tween _modalTween;
	private SceneTreeTimer _feedbackTimer;

	public override void _Ready()
	{
		Visible = false;

		for (int i = 0; i < RankTiers.Length; i++)
		{
			_rankTextures[i] = GD.Load<Texture2D>(RankTiers[i].TexturePath);
		}

		_backdrop = GetNodeOrNull<Control>("Backdrop");
		_dialogFrame = GetNodeOrNull<Control>("Center/DialogFrame");
		_closeBtn = GetNodeOrNull<Button>("Center/DialogFrame/CloseBtn");

		// Left Scroll
		_avatarTexture = GetNodeOrNull<TextureRect>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/AvatarCenter/AvatarFrame/AvatarTexture");
		_scrollEditBtn = GetNodeOrNull<Button>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/AvatarCenter/AvatarFrame/EditPenBtn");
		_scrollNameLabel = GetNodeOrNull<Label>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/NameLabel");
		_levelLabel = GetNodeOrNull<Label>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/ExpSection/ExpHeader/LevelLabel");
		_expValueLabel = GetNodeOrNull<Label>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/ExpSection/ExpHeader/ExpValueLabel");
		_expBar = GetNodeOrNull<ProgressBar>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/ExpSection/ExpBar");

		_currentRankBtn = GetNodeOrNull<Button>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/RanksRow/CurrentRankBtn");
		_currentRankIcon = GetNodeOrNull<TextureRect>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/RanksRow/CurrentRankBtn/Card/VBox/BadgeIcon");
		_currentRankNameLabel = GetNodeOrNull<Label>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/RanksRow/CurrentRankBtn/Card/VBox/RankName");
		_currentRankSubLabel = GetNodeOrNull<Label>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/RanksRow/CurrentRankBtn/Card/VBox/RankSub");

		_highestRankBtn = GetNodeOrNull<Button>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/RanksRow/HighestRankBtn");
		_highestRankIcon = GetNodeOrNull<TextureRect>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/RanksRow/HighestRankBtn/Card/VBox/BadgeIcon");
		_highestRankNameLabel = GetNodeOrNull<Label>("Center/DialogFrame/Body/ScrollColumn/ScrollContent/RanksRow/HighestRankBtn/Card/VBox/RankName");

		// Right Info Column
		_nameInput = GetNodeOrNull<LineEdit>("Center/DialogFrame/Body/InfoColumn/RenameCard/RenameVBox/InputRow/NameInput");
		_saveNameBtn = GetNodeOrNull<Button>("Center/DialogFrame/Body/InfoColumn/RenameCard/RenameVBox/InputRow/SaveNameBtn");
		_renameCardCountLabel = GetNodeOrNull<Label>("Center/DialogFrame/Body/InfoColumn/RenameCard/RenameVBox/HeaderRow/RenameCostBadge/HBox/CountLabel");
		_nameStatusLabel = GetNodeOrNull<Label>("Center/DialogFrame/Body/InfoColumn/RenameCard/RenameVBox/IdRow/StatusLabel");
		_accountIdLabel = GetNodeOrNull<Label>("Center/DialogFrame/Body/InfoColumn/RenameCard/RenameVBox/IdRow/IdValueLabel");
		_copyIdBtn = GetNodeOrNull<Button>("Center/DialogFrame/Body/InfoColumn/RenameCard/RenameVBox/IdRow/CopyIdBtn");

		_statMatchesValue = GetNodeOrNull<Label>("Center/DialogFrame/Body/InfoColumn/StatsCard/StatsVBox/StatsGrid/MatchesStat/HBox/VBox/Value");
		_statWinRateValue = GetNodeOrNull<Label>("Center/DialogFrame/Body/InfoColumn/StatsCard/StatsVBox/StatsGrid/WinRateStat/HBox/VBox/Value");
		_statHeroesValue = GetNodeOrNull<Label>("Center/DialogFrame/Body/InfoColumn/StatsCard/StatsVBox/StatsGrid/HeroesStat/HBox/VBox/Value");
		_statSkinsValue = GetNodeOrNull<Label>("Center/DialogFrame/Body/InfoColumn/StatsCard/StatsVBox/StatsGrid/SkinsStat/HBox/VBox/Value");

		// Avatar Picker Modal
		_avatarPickerModal = GetNodeOrNull<Control>("AvatarPickerModal");
		_avatarPickerBackdrop = GetNodeOrNull<Control>("AvatarPickerModal/Backdrop");
		_avatarPickerFrame = GetNodeOrNull<Control>("AvatarPickerModal/Center/PickerFrame");
		_avatarPickerCloseBtn = GetNodeOrNull<Button>("AvatarPickerModal/Center/PickerFrame/CloseBtn");
		_avatarPickerCancelBtn = GetNodeOrNull<Button>("AvatarPickerModal/Center/PickerFrame/FooterButtons/CancelBtn");
		_avatarPickerConfirmBtn = GetNodeOrNull<Button>("AvatarPickerModal/Center/PickerFrame/FooterButtons/ConfirmBtn");
		_avatarPreviewTex = GetNodeOrNull<TextureRect>("AvatarPickerModal/Center/PickerFrame/ContentRow/PreviewCard/PreviewVBox/PreviewFrameWrap/PreviewAvatarTex");
		_avatarPreviewPillLabel = GetNodeOrNull<Label>("AvatarPickerModal/Center/PickerFrame/ContentRow/PreviewCard/PreviewVBox/SelectedPill/SelectedPillLabel");
		_avatarPreviewNameLabel = GetNodeOrNull<Label>("AvatarPickerModal/Center/PickerFrame/ContentRow/PreviewCard/PreviewVBox/PreviewNameLabel");
		_avatarScroll = GetNodeOrNull<ScrollContainer>("AvatarPickerModal/Center/PickerFrame/ContentRow/GridTray/AvatarScroll");
		_avatarGrid = GetNodeOrNull<GridContainer>("AvatarPickerModal/Center/PickerFrame/ContentRow/GridTray/AvatarScroll/GridMargin/AvatarGrid");

		if (_dialogFrame != null)
		{
			_dialogFrame.MouseFilter = MouseFilterEnum.Stop;
			_dialogFrame.PivotOffset = _dialogFrame.CustomMinimumSize / 2f;
		}
		if (_avatarPickerFrame != null)
		{
			_avatarPickerFrame.MouseFilter = MouseFilterEnum.Stop;
			_avatarPickerFrame.PivotOffset = _avatarPickerFrame.CustomMinimumSize / 2f;
		}
		if (_avatarPickerModal != null)
		{
			_avatarPickerModal.Visible = false;
		}

		if (_backdrop != null) _backdrop.GuiInput += OnBackdropInput;
		if (_closeBtn != null) _closeBtn.Pressed += CloseModal;
		if (_copyIdBtn != null) _copyIdBtn.Pressed += OnCopyIdPressed;
		if (_saveNameBtn != null) _saveNameBtn.Pressed += OnSaveNamePressed;
		if (_nameInput != null) _nameInput.TextSubmitted += (_) => OnSaveNamePressed();
		if (_scrollEditBtn != null) _scrollEditBtn.Pressed += OpenAvatarPickerModal;
		if (_currentRankBtn != null) _currentRankBtn.Pressed += OnCycleCurrentRankPreview;
		if (_highestRankBtn != null) _highestRankBtn.Pressed += OnCycleHighestRankPreview;

		if (_avatarPickerBackdrop != null) _avatarPickerBackdrop.GuiInput += OnAvatarPickerBackdropInput;
		if (_avatarPickerCloseBtn != null) _avatarPickerCloseBtn.Pressed += CloseAvatarPickerModal;
		if (_avatarPickerCancelBtn != null) _avatarPickerCancelBtn.Pressed += CloseAvatarPickerModal;
		if (_avatarPickerConfirmBtn != null) _avatarPickerConfirmBtn.Pressed += OnConfirmAvatarSelection;

		ConfigureAvatarScrollBar();
		BuildAvatarGrid();
		BuildMatchHistoryUi();

		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		if (_data != null)
		{
			_data.ProfileChanged += OnProfileDataChanged;
			_data.InventoryChanged += OnInventoryChanged;
		}

		UIButtonHelper.AttachToAllButtons(this);
		MobileUiHelper.AttachKeyboardAvoidance(_dialogFrame, _nameInput);
		MobileUiHelper.AttachElasticOverscroll(_avatarScroll);
		RefreshView();
	}

	public override void _ExitTree()
	{
		_modalTween?.Kill();
		_avatarPickerTween?.Kill();
		_historyTween?.Kill();
		_detailTween?.Kill();
		if (_data != null)
		{
			_data.ProfileChanged -= OnProfileDataChanged;
			_data.InventoryChanged -= OnInventoryChanged;
		}
	}

	public void OpenModal()
	{
		_data ??= PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		RefreshView();

		if (_nameStatusLabel != null)
		{
			_nameStatusLabel.Text = string.Empty;
		}

		Visible = true;
		MoveToFront();

		if (_dialogFrame != null)
		{
			_dialogFrame.PivotOffset = _dialogFrame.Size / 2f;
			_dialogFrame.Scale = new Vector2(0.88f, 0.88f);
			_dialogFrame.Modulate = new Color(1, 1, 1, 0);
		}
		if (_backdrop != null)
		{
			_backdrop.Modulate = new Color(1, 1, 1, 0);
		}

		_modalTween?.Kill();
		_modalTween = CreateTween().SetParallel(true);
		if (_backdrop != null)
		{
			_modalTween.TweenProperty(_backdrop, "modulate:a", 1f, 0.18f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
		if (_dialogFrame != null)
		{
			_modalTween.TweenProperty(_dialogFrame, "scale", Vector2.One, 0.24f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			_modalTween.TweenProperty(_dialogFrame, "modulate:a", 1f, 0.18f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
	}

	public bool HandleBackRequest()
	{
		if (!Visible) return false;
		if (_detailPage != null && IsInstanceValid(_detailPage) && _detailPage.Visible)
		{
			CloseMatchDetailModal();
			return true;
		}
		if (_historyModal != null && _historyModal.Visible)
		{
			CloseMatchHistoryModal();
			return true;
		}
		if (_avatarPickerModal != null && _avatarPickerModal.Visible)
		{
			_avatarPickerTween?.Kill();
			_avatarPickerModal.Visible = false;
			return true;
		}
		CloseModal();
		return true;
	}

	public void CloseModal()
	{
		if (!Visible) return;

		_avatarPickerTween?.Kill();
		_historyTween?.Kill();
		if (_avatarPickerModal != null) _avatarPickerModal.Visible = false;
		if (_historyModal != null) _historyModal.Visible = false;

		_modalTween?.Kill();
		_modalTween = CreateTween().SetParallel(true);
		if (_backdrop != null)
		{
			_modalTween.TweenProperty(_backdrop, "modulate:a", 0f, 0.15f);
		}
		if (_dialogFrame != null)
		{
			_modalTween.TweenProperty(_dialogFrame, "scale", new Vector2(0.92f, 0.92f), 0.15f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
			_modalTween.TweenProperty(_dialogFrame, "modulate:a", 0f, 0.15f);
		}
		_modalTween.Chain().TweenCallback(Callable.From(() =>
		{
			Visible = false;
			EmitSignal(SignalName.Closed);
		}));
	}

	private void RefreshView()
	{
		string playerName = _data?.PlayerName ?? "Nguyễn Văn A";
		string playerId = _data?.PlayerId ?? "123467";
		int avatarIdx = PlayerAvatarCatalog.ClampIndex(_data?.AvatarStyleIndex ?? 0);

		if (_avatarTexture != null)
		{
			var avTex = PlayerAvatarCatalog.GetTexture(avatarIdx);
			if (avTex != null) _avatarTexture.Texture = avTex;
		}
		if (_scrollNameLabel != null) _scrollNameLabel.Text = playerName;
		if (_accountIdLabel != null) _accountIdLabel.Text = $"ID tài khoản: {playerId}";
		if (_nameInput != null) _nameInput.Text = playerName;

		int renameCards = _data?.RenameCardCount ?? 1;
		if (_renameCardCountLabel != null)
		{
			_renameCardCountLabel.Text = $"Thẻ Đổi Tên: x{renameCards}";
			_renameCardCountLabel.AddThemeColorOverride(
				"font_color",
				renameCards > 0
					? new Color(1.0f, 0.90f, 0.50f, 1f)
					: new Color(1.0f, 0.52f, 0.48f, 1f)
			);
		}
		if (_saveNameBtn != null)
		{
			_saveNameBtn.Modulate = renameCards > 0
				? Colors.White
				: new Color(0.70f, 0.72f, 0.74f, 0.85f);
		}

		// EXP & Level
		int level = _data?.PlayerLevel ?? 12;
		int exp = _data?.PlayerExp ?? 1450;
		int expMax = _data?.PlayerExpToNextLevel ?? 2000;

		if (_levelLabel != null) _levelLabel.Text = $"Cấp {level}";
		if (_expValueLabel != null) _expValueLabel.Text = $"{exp:N0} / {expMax:N0}";
		if (_expBar != null)
		{
			_expBar.MaxValue = Mathf.Max(1, expMax);
			_expBar.Value = Mathf.Clamp(exp, 0, expMax);
		}

		// Season Rank & All-Time Highest Rank
		_previewCurrentRank = Mathf.Clamp(_data?.CurrentSeasonRankIndex ?? _previewCurrentRank, 0, RankTiers.Length - 1);
		_previewHighestRank = Mathf.Clamp(_data?.HighestRankIndex ?? _previewHighestRank, 0, RankTiers.Length - 1);
		int rankPoints = _data?.CurrentRankPoints ?? 1850;
		ApplyRankVisuals(_previewCurrentRank, rankPoints, _previewHighestRank);

		// Battle & Collection Stats
		int totalMatches = _data?.TotalMatches ?? 48;
		float winRate = _data?.WinRatePercent ?? 68.8f;

		int unlockedHeroes = 0;
		int totalHeroes = 0;
		if (_data?.Characters != null)
		{
			totalHeroes = _data.Characters.Length;
			foreach (var ch in _data.Characters)
			{
				if (ch != null && ch.IsUnlocked) unlockedHeroes++;
			}
		}

		int totalSkins = GameCatalog.Skins.Length;
		int unlockedSkins = 0;
		if (_data != null)
		{
			foreach (var skin in GameCatalog.Skins)
			{
				if (_data.IsSkinUnlocked(skin.Id)) unlockedSkins++;
			}
		}
		else
		{
			unlockedSkins = 1;
		}

		if (_statMatchesValue != null) _statMatchesValue.Text = $"{totalMatches:N0} trận";
		if (_statWinRateValue != null) _statWinRateValue.Text = $"{winRate:0.#}%";
		if (_statHeroesValue != null) _statHeroesValue.Text = totalHeroes > 0 ? $"{unlockedHeroes}/{totalHeroes}" : "1/1";
		if (_statSkinsValue != null) _statSkinsValue.Text = $"{unlockedSkins}/{totalSkins}";
	}

	private void ApplyRankVisuals(int currentRankIndex, int points, int highestRankIndex)
	{
		int curIdx = Mathf.Clamp(currentRankIndex, 0, RankTiers.Length - 1);
		int maxIdx = Mathf.Clamp(highestRankIndex, 0, RankTiers.Length - 1);

		var curTier = RankTiers[curIdx];
		if (_currentRankIcon != null) _currentRankIcon.Texture = _rankTextures[curIdx];
		if (_currentRankNameLabel != null)
		{
			_currentRankNameLabel.Text = curTier.Name;
			_currentRankNameLabel.AddThemeColorOverride("font_color", curTier.AccentColor);
		}
		if (_currentRankSubLabel != null) _currentRankSubLabel.Text = $"{points:N0} điểm";

		var maxTier = RankTiers[maxIdx];
		if (_highestRankIcon != null) _highestRankIcon.Texture = _rankTextures[maxIdx];
		if (_highestRankNameLabel != null)
		{
			_highestRankNameLabel.Text = maxTier.Name;
			_highestRankNameLabel.AddThemeColorOverride("font_color", maxTier.AccentColor);
		}
	}

	private void OnCycleCurrentRankPreview()
	{
		if (!AllowClickToPreviewRanks) return;
		_previewCurrentRank = (_previewCurrentRank + 1) % RankTiers.Length;
		int samplePoints = 500 + _previewCurrentRank * 450;
		if (_data != null)
		{
			_data.SetSeasonRank(_previewCurrentRank, samplePoints);
		}
		else
		{
			ApplyRankVisuals(_previewCurrentRank, samplePoints, _previewHighestRank);
		}
	}

	private void OnCycleHighestRankPreview()
	{
		if (!AllowClickToPreviewRanks) return;
		_previewHighestRank = (_previewHighestRank + 1) % RankTiers.Length;
		if (_data != null)
		{
			_data.SetHighestRankForPreview(_previewHighestRank);
		}
		else
		{
			ApplyRankVisuals(_previewCurrentRank, _data?.CurrentRankPoints ?? 1850, _previewHighestRank);
		}
	}

	private void ConfigureAvatarScrollBar()
	{
		MobileUiHelper.AttachAutoHideSmoothScrollbar(_avatarScroll);
	}

	private void BuildAvatarGrid()
	{
		if (_avatarGrid == null) return;

		for (int i = _avatarGrid.GetChildCount() - 1; i >= 0; i--)
		{
			var child = _avatarGrid.GetChild(i);
			_avatarGrid.RemoveChild(child);
			child.QueueFree();
		}

		var selectedFrameTex = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/frame_avatar_selected.png");
		var checkIconTex = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/icon_check_green.png");
		var emptyStyle = new StyleBoxEmpty();

		for (int i = 0; i < PlayerAvatarCatalog.Count; i++)
		{
			int avatarIndex = i;
			var tileBtn = new Button
			{
				CustomMinimumSize = new Vector2(128, 128),
				FocusMode = FocusModeEnum.None,
				Flat = true,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			tileBtn.AddThemeStyleboxOverride("normal", emptyStyle);
			tileBtn.AddThemeStyleboxOverride("hover", emptyStyle);
			tileBtn.AddThemeStyleboxOverride("pressed", emptyStyle);
			tileBtn.AddThemeStyleboxOverride("focus", emptyStyle);
			tileBtn.Pressed += () => SelectDraftAvatar(avatarIndex);

			var avatarImg = new TextureRect
			{
				Texture = PlayerAvatarCatalog.GetTexture(avatarIndex),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			avatarImg.SetAnchorsPreset(LayoutPreset.FullRect);
			avatarImg.OffsetLeft = 4;
			avatarImg.OffsetTop = 4;
			avatarImg.OffsetRight = -4;
			avatarImg.OffsetBottom = -4;
			tileBtn.AddChild(avatarImg);

			var selectedBorder = new TextureRect
			{
				Texture = selectedFrameTex,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.Scale,
				Visible = false,
				MouseFilter = MouseFilterEnum.Ignore
			};
			selectedBorder.SetAnchorsPreset(LayoutPreset.FullRect);
			tileBtn.AddChild(selectedBorder);
			_avatarSelectedBorders[avatarIndex] = selectedBorder;

			var checkBadge = new TextureRect
			{
				Texture = checkIconTex,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				Visible = false,
				MouseFilter = MouseFilterEnum.Ignore
			};
			checkBadge.SetAnchorsPreset(LayoutPreset.BottomRight);
			checkBadge.OffsetLeft = -38;
			checkBadge.OffsetTop = -38;
			checkBadge.OffsetRight = 6;
			checkBadge.OffsetBottom = 6;
			tileBtn.AddChild(checkBadge);
			_avatarCheckBadges[avatarIndex] = checkBadge;

			_avatarGrid.AddChild(tileBtn);
		}
	}

	private void OpenAvatarPickerModal()
	{
		if (_avatarPickerModal == null) return;

		_draftAvatarIndex = PlayerAvatarCatalog.ClampIndex(_data?.AvatarStyleIndex ?? _draftAvatarIndex);
		UpdateAvatarPickerSelectionVisuals();

		if (_avatarScroll != null) _avatarScroll.ScrollVertical = 0;

		_avatarPickerModal.Visible = true;
		_avatarPickerModal.MoveToFront();

		if (_avatarPickerFrame != null)
		{
			_avatarPickerFrame.PivotOffset = _avatarPickerFrame.Size / 2f;
			_avatarPickerFrame.Scale = new Vector2(0.88f, 0.88f);
			_avatarPickerFrame.Modulate = new Color(1, 1, 1, 0);
		}
		if (_avatarPickerBackdrop != null)
		{
			_avatarPickerBackdrop.Modulate = new Color(1, 1, 1, 0);
		}

		_avatarPickerTween?.Kill();
		_avatarPickerTween = CreateTween().SetParallel(true);
		if (_avatarPickerBackdrop != null)
		{
			_avatarPickerTween.TweenProperty(_avatarPickerBackdrop, "modulate:a", 1f, 0.16f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
		if (_avatarPickerFrame != null)
		{
			_avatarPickerTween.TweenProperty(_avatarPickerFrame, "scale", Vector2.One, 0.22f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			_avatarPickerTween.TweenProperty(_avatarPickerFrame, "modulate:a", 1f, 0.16f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
	}

	private void CloseAvatarPickerModal()
	{
		if (_avatarPickerModal == null || !_avatarPickerModal.Visible) return;

		_avatarPickerTween?.Kill();
		_avatarPickerTween = CreateTween().SetParallel(true);
		if (_avatarPickerBackdrop != null)
		{
			_avatarPickerTween.TweenProperty(_avatarPickerBackdrop, "modulate:a", 0f, 0.14f);
		}
		if (_avatarPickerFrame != null)
		{
			_avatarPickerTween.TweenProperty(_avatarPickerFrame, "scale", new Vector2(0.92f, 0.92f), 0.14f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
			_avatarPickerTween.TweenProperty(_avatarPickerFrame, "modulate:a", 0f, 0.14f);
		}
		_avatarPickerTween.Chain().TweenCallback(Callable.From(() => _avatarPickerModal.Visible = false));
	}

	private void SelectDraftAvatar(int index)
	{
		_draftAvatarIndex = PlayerAvatarCatalog.ClampIndex(index);
		UpdateAvatarPickerSelectionVisuals();
	}

	private void UpdateAvatarPickerSelectionVisuals()
	{
		int equippedIndex = PlayerAvatarCatalog.ClampIndex(_data?.AvatarStyleIndex ?? 0);
		var info = PlayerAvatarCatalog.GetInfo(_draftAvatarIndex);

		if (_avatarPreviewTex != null)
		{
			_avatarPreviewTex.Texture = PlayerAvatarCatalog.GetTexture(_draftAvatarIndex);
		}
		if (_avatarPreviewNameLabel != null)
		{
			_avatarPreviewNameLabel.Text = info.Name;
		}
		if (_avatarPreviewPillLabel != null)
		{
			_avatarPreviewPillLabel.Text = _draftAvatarIndex == equippedIndex ? "Đang chọn" : "Đang xem";
		}

		for (int i = 0; i < PlayerAvatarCatalog.Count; i++)
		{
			bool selected = i == _draftAvatarIndex;
			if (_avatarSelectedBorders[i] != null) _avatarSelectedBorders[i].Visible = selected;
			if (_avatarCheckBadges[i] != null) _avatarCheckBadges[i].Visible = selected;
		}
	}

	private void OnConfirmAvatarSelection()
	{
		if (_data != null)
		{
			_data.SetAvatarStyle(_draftAvatarIndex);
		}
		else if (_avatarTexture != null)
		{
			_avatarTexture.Texture = PlayerAvatarCatalog.GetTexture(_draftAvatarIndex);
		}

		RefreshView();
		CloseAvatarPickerModal();
	}

	private void OnAvatarPickerBackdropInput(InputEvent @event)
	{
		bool isLeftClick = @event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left;
		bool isTouch = @event is InputEventScreenTouch st && st.Pressed;
		if (isLeftClick || isTouch)
		{
			_avatarPickerBackdrop?.AcceptEvent();
			CloseAvatarPickerModal();
		}
	}

	private async void OnSaveNamePressed()
	{
		if (_nameInput == null) return;
		string candidate = _nameInput.Text.Trim();

		if (_data != null && _data.IsOnlineSession && ApiClient.Instance != null)
		{
			if (candidate.Length < 2 || candidate.Length > 24)
			{
				ShowNameStatus("Tên cần từ 2 đến 24 ký tự!", new Color(1f, 0.56f, 0.52f, 1f));
				return;
			}

			if (_saveNameBtn != null) _saveNameBtn.Disabled = true;
			ShowNameStatus("Đang đổi tên trên máy chủ...", new Color(1f, 0.88f, 0.42f, 1f));

			var res = await ApiClient.Instance.RenamePlayerAsync(candidate);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (_saveNameBtn != null) _saveNameBtn.Disabled = false;

			if (!res.Success || res.Data == null)
			{
				ShowNameStatus(res.Message, new Color(1f, 0.56f, 0.52f, 1f));
				return;
			}

			_data.ApplyServerRename(res.Data.DisplayName, res.Data.RemainingRenameCards);
			ShowNameStatus("✓ Đã đổi tên thành công!", new Color(0.54f, 0.96f, 0.72f, 1f));
			return;
		}

		if (_data != null)
		{
			if (!_data.TryRenamePlayer(candidate, out string errorMessage))
			{
				ShowNameStatus(errorMessage, new Color(1f, 0.56f, 0.52f, 1f));
				return;
			}
		}
		else
		{
			if (candidate.Length < 2)
			{
				ShowNameStatus("Tên cần từ 2 đến 18 ký tự!", new Color(1f, 0.56f, 0.52f, 1f));
				return;
			}
			if (_scrollNameLabel != null) _scrollNameLabel.Text = candidate;
		}

		ShowNameStatus("✓ Đã đổi tên thành công!", new Color(0.54f, 0.96f, 0.72f, 1f));
	}

	private void ShowNameStatus(string message, Color color)
	{
		if (_nameStatusLabel == null) return;
		_nameStatusLabel.Text = message;
		_nameStatusLabel.AddThemeColorOverride("font_color", color);
	}

	private async void OnCopyIdPressed()
	{
		string id = _data?.PlayerId ?? "123467";
		DisplayServer.ClipboardSet(id);
		MobileUiHelper.HapticMedium();

		if (_copyIdBtn == null) return;
		_copyIdBtn.Text = "Đã chép!";
		_feedbackTimer = GetTree().CreateTimer(1.3);
		await ToSignal(_feedbackTimer, SceneTreeTimer.SignalName.Timeout);

		if (IsInstanceValid(this) && IsInstanceValid(_copyIdBtn))
		{
			_copyIdBtn.Text = "Sao chép ID";
		}
	}

	private void OnProfileDataChanged(string playerName, int avatarStyleIndex)
	{
		RefreshView();
	}

	private void OnInventoryChanged()
	{
		RefreshView();
	}

	private void OnBackdropInput(InputEvent @event)
	{
		bool isTap = (@event is InputEventMouseButton mouseBtn && mouseBtn.Pressed && mouseBtn.ButtonIndex == MouseButton.Left)
			|| (@event is InputEventScreenTouch touch && touch.Pressed);
		if (isTap)
		{
			if (MobileUiHelper.WasKeyboardDismissedThisFrame) return;
			CloseModal();
		}
	}

	private static StyleBox MakeTextureBox(Texture2D tex, float texMarginX, float texMarginY, float padLeft, float padTop, float padRight, float padBottom, Color? modulate = null)
	{
		if (tex == null)
		{
			return new StyleBoxFlat
			{
				BgColor = new Color(0.06f, 0.22f, 0.27f, 0.96f),
				BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
				BorderColor = new Color(0.95f, 0.80f, 0.45f, 0.90f),
				CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomRight = 14, CornerRadiusBottomLeft = 14,
				ContentMarginLeft = padLeft, ContentMarginTop = padTop, ContentMarginRight = padRight, ContentMarginBottom = padBottom
			};
		}

		var style = new StyleBoxTexture
		{
			Texture = tex,
			TextureMarginLeft = texMarginX,
			TextureMarginRight = texMarginX,
			TextureMarginTop = texMarginY,
			TextureMarginBottom = texMarginY,
			ContentMarginLeft = padLeft,
			ContentMarginTop = padTop,
			ContentMarginRight = padRight,
			ContentMarginBottom = padBottom
		};
		if (modulate.HasValue)
		{
			style.ModulateColor = modulate.Value;
		}
		return style;
	}

	private void BuildMatchHistoryUi()
	{
		var statsVBox = GetNodeOrNull<VBoxContainer>("Center/DialogFrame/Body/InfoColumn/StatsCard/StatsVBox");
		if (statsVBox != null)
		{
			var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
			_matchHistoryBtn = new Button
			{
				Name = "MatchHistoryBtn",
				Text = "Xem lịch sử đấu",
				CustomMinimumSize = new Vector2(348, 76),
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			if (ProfileOrcishFont != null) _matchHistoryBtn.AddThemeFontOverride("font", ProfileOrcishFont);
			_matchHistoryBtn.AddThemeFontSizeOverride("font_size", 32);
			_matchHistoryBtn.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
			_matchHistoryBtn.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.22f, 0.10f, 0.96f));
			_matchHistoryBtn.AddThemeConstantOverride("outline_size", 4);
			var btnNormal = MakeTextureBox(TexHistBtnGreen, 42, 16, 26, 12, 26, 11);
			var btnPressed = MakeTextureBox(TexHistBtnGreen, 42, 16, 26, 13, 26, 10, new Color(0.90f, 0.90f, 0.90f, 1f));
			_matchHistoryBtn.AddThemeStyleboxOverride("normal", btnNormal);
			_matchHistoryBtn.AddThemeStyleboxOverride("hover", btnNormal);
			_matchHistoryBtn.AddThemeStyleboxOverride("pressed", btnPressed);
			_matchHistoryBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
			_matchHistoryBtn.Pressed += OpenMatchHistoryModal;
			UIButtonHelper.AttachBounceEffect(_matchHistoryBtn);
			btnRow.AddChild(_matchHistoryBtn);
			statsVBox.AddChild(btnRow);
		}

		_historyModal = new Control
		{
			Name = "MatchHistoryModal",
			Visible = false
		};
		_historyModal.SetAnchorsPreset(LayoutPreset.FullRect);

		var dim = new ColorRect
		{
			Color = new Color(0f, 0f, 0f, 0.72f),
			MouseFilter = MouseFilterEnum.Stop
		};
		dim.SetAnchorsPreset(LayoutPreset.FullRect);
		dim.GuiInput += @event =>
		{
			bool tap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (@event is InputEventScreenTouch st && st.Pressed);
			if (tap)
			{
				dim.AcceptEvent();
				CloseMatchHistoryModal();
			}
		};
		_historyDim = dim;
		_historyModal.AddChild(dim);

		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(LayoutPreset.FullRect);
		_historyModal.AddChild(center);

		var frame = new Control
		{
			Name = "HistoryFrame",
			CustomMinimumSize = new Vector2(1620, 956),
			MouseFilter = MouseFilterEnum.Stop
		};
		_historyFrame = frame;
		center.AddChild(frame);

		var modalBg = new Panel
		{
			Name = "ModalBg",
			MouseFilter = MouseFilterEnum.Stop
		};
		modalBg.SetAnchorsPreset(LayoutPreset.FullRect);
		modalBg.OffsetTop = 28f;
		modalBg.AddThemeStyleboxOverride("panel", MakeTextureBox(TexHistModalFrame, 68, 68, 0, 0, 0, 0));
		frame.AddChild(modalBg);

		var titleBanner = new TextureRect
		{
			Name = "TitleBanner",
			Texture = TexHistTitleBanner,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		titleBanner.SetAnchorsPreset(LayoutPreset.CenterTop);
		titleBanner.OffsetLeft = -340f;
		titleBanner.OffsetTop = -16f;
		titleBanner.OffsetRight = 340f;
		titleBanner.OffsetBottom = 108f;
		frame.AddChild(titleBanner);

		var titleLbl = new Label
		{
			Text = "Lịch sử trận đấu",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		titleLbl.SetAnchorsPreset(LayoutPreset.FullRect);
		titleLbl.OffsetTop = 2f;
		titleLbl.OffsetBottom = 0f;
		if (ProfileOrcishFont != null) titleLbl.AddThemeFontOverride("font", ProfileOrcishFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 48);
		titleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.84f, 1f));
		titleLbl.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.14f, 0.04f, 0.96f));
		titleLbl.AddThemeConstantOverride("outline_size", 6);
		titleBanner.AddChild(titleLbl);

		var closeHistBtn = new Button
		{
			Name = "CloseHistBtn",
			CustomMinimumSize = new Vector2(88, 88),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		closeHistBtn.SetAnchorsPreset(LayoutPreset.TopRight);
		closeHistBtn.OffsetLeft = -86f;
		closeHistBtn.OffsetTop = 0f;
		closeHistBtn.OffsetRight = 2f;
		closeHistBtn.OffsetBottom = 88f;
		var closeNormal = MakeTextureBox(TexHistCloseX, 0, 0, 0, 0, 0, 0);
		var closePressed = MakeTextureBox(TexHistCloseXPressed ?? TexHistCloseX, 0, 0, 0, 0, 0, 0);
		closeHistBtn.AddThemeStyleboxOverride("normal", closeNormal);
		closeHistBtn.AddThemeStyleboxOverride("hover", closeNormal);
		closeHistBtn.AddThemeStyleboxOverride("pressed", closePressed);
		closeHistBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		closeHistBtn.Pressed += CloseMatchHistoryModal;
		UIButtonHelper.AttachBounceEffect(closeHistBtn);
		frame.AddChild(closeHistBtn);

		var bodyVBox = new VBoxContainer();
		bodyVBox.SetAnchorsPreset(LayoutPreset.FullRect);
		bodyVBox.OffsetLeft = 58f;
		bodyVBox.OffsetTop = 122f;
		bodyVBox.OffsetRight = -58f;
		bodyVBox.OffsetBottom = -52f;
		bodyVBox.AddThemeConstantOverride("separation", 14);
		frame.AddChild(bodyVBox);

		var trayPanel = new PanelContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		trayPanel.AddThemeStyleboxOverride("panel", MakeTextureBox(TexHistGridTray, 28, 28, 24, 20, 24, 20));
		bodyVBox.AddChild(trayPanel);

		var trayVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
		trayVBox.AddThemeConstantOverride("separation", 12);
		trayPanel.AddChild(trayVBox);

		_historyStatusLabel = new Label
		{
			Text = string.Empty,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		if (ProfileBodyFont != null) _historyStatusLabel.AddThemeFontOverride("font", ProfileBodyFont);
		_historyStatusLabel.AddThemeFontSizeOverride("font_size", 34);
		_historyStatusLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.96f, 0.94f, 0.94f));
		_historyStatusLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.10f, 0.14f, 0.92f));
		_historyStatusLabel.AddThemeConstantOverride("outline_size", 3);
		trayVBox.AddChild(_historyStatusLabel);

		var scroll = new ScrollContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
		};
		trayVBox.AddChild(scroll);

		var historyMargin = new MarginContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		historyMargin.AddThemeConstantOverride("margin_left", 4);
		historyMargin.AddThemeConstantOverride("margin_top", 4);
		historyMargin.AddThemeConstantOverride("margin_right", 24);
		historyMargin.AddThemeConstantOverride("margin_bottom", 8);
		scroll.AddChild(historyMargin);

		_historyListVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_historyListVBox.AddThemeConstantOverride("separation", 16);
		historyMargin.AddChild(_historyListVBox);
		MobileUiHelper.AttachElasticOverscroll(scroll, 104f, LoadMatchHistoryAsync);

		AddChild(_historyModal);
	}

	private void OpenMatchHistoryModal()
	{
		if (_historyModal == null) return;
		_historyModal.Visible = true;
		_historyModal.MoveToFront();

		if (_historyFrame != null)
		{
			_historyFrame.PivotOffset = _historyFrame.Size / 2f;
			_historyFrame.Scale = new Vector2(0.90f, 0.90f);
			_historyFrame.Modulate = new Color(1, 1, 1, 0);
		}
		if (_historyDim != null)
		{
			_historyDim.Modulate = new Color(1, 1, 1, 0);
		}

		_historyTween?.Kill();
		_historyTween = CreateTween().SetParallel(true);
		if (_historyDim != null)
		{
			_historyTween.TweenProperty(_historyDim, "modulate:a", 1f, 0.16f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
		if (_historyFrame != null)
		{
			_historyTween.TweenProperty(_historyFrame, "scale", Vector2.One, 0.22f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			_historyTween.TweenProperty(_historyFrame, "modulate:a", 1f, 0.16f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}

		_ = LoadMatchHistoryAsync();
	}

	private void CloseMatchHistoryModal()
	{
		if (_historyModal == null || !_historyModal.Visible) return;

		_historyTween?.Kill();
		_historyTween = CreateTween().SetParallel(true);
		if (_historyDim != null)
		{
			_historyTween.TweenProperty(_historyDim, "modulate:a", 0f, 0.14f);
		}
		if (_historyFrame != null)
		{
			_historyTween.TweenProperty(_historyFrame, "scale", new Vector2(0.92f, 0.92f), 0.14f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
			_historyTween.TweenProperty(_historyFrame, "modulate:a", 0f, 0.14f);
		}
		_historyTween.Chain().TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(_historyModal)) _historyModal.Visible = false;
		}));
	}

	private async Task LoadMatchHistoryAsync()
	{
		if (_isLoadingHistory || _historyListVBox == null) return;
		foreach (Node child in _historyListVBox.GetChildren()) child.QueueFree();

		if (_data == null || !_data.IsOnlineSession || ApiClient.Instance == null)
		{
			if (_historyStatusLabel != null)
			{
				_historyStatusLabel.Visible = true;
				_historyStatusLabel.Text = "Cần đăng nhập trực tuyến để xem lịch sử đấu.";
			}
			return;
		}

		_isLoadingHistory = true;
		if (_historyStatusLabel != null)
		{
			_historyStatusLabel.Text = string.Empty;
			_historyStatusLabel.Visible = false;
		}
		var shimmer = MobileUiHelper.CreateShimmerSkeletonList(4, new Vector2(0, 144), columns: 1, separation: 16);
		_historyListVBox.AddChild(shimmer);
		try
		{
			var res = await ApiClient.Instance.GetMatchHistoryAsync(page: 1, limit: 20);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			foreach (Node child in _historyListVBox.GetChildren()) child.QueueFree();

			if (!res.Success || res.Data?.Items == null)
			{
				if (_historyStatusLabel != null)
				{
					_historyStatusLabel.Visible = true;
					_historyStatusLabel.Text = string.IsNullOrWhiteSpace(res.Message) ? "Không tải được lịch sử trận đấu." : res.Message;
				}
				return;
			}

			if (res.Data.Items.Count == 0)
			{
				if (_historyStatusLabel != null)
				{
					_historyStatusLabel.Visible = true;
					_historyStatusLabel.Text = "Bạn chưa có trận đấu nào được ghi nhận.";
				}
				return;
			}

			if (_historyStatusLabel != null)
			{
				_historyStatusLabel.Text = string.Empty;
				_historyStatusLabel.Visible = false;
			}
			int renderedCount = 0;
			foreach (var item in res.Data.Items)
			{
				string rKey = (item?.Result ?? string.Empty).Trim().ToLowerInvariant();
				// Chỉ hiển thị các trận đã hoàn tất (bỏ qua bản ghi đang đấu / chưa kết thúc)
				if (string.IsNullOrEmpty(rKey) || rKey == "in_progress") continue;
				_historyListVBox.AddChild(BuildHistoryRow(item));
				renderedCount++;
			}
			if (renderedCount == 0 && _historyStatusLabel != null)
			{
				_historyStatusLabel.Visible = true;
				_historyStatusLabel.Text = "Bạn chưa có trận đấu nào hoàn tất.";
			}
		}
		finally
		{
			_isLoadingHistory = false;
		}
	}

	private Control BuildHistoryRow(MatchHistoryItemDto item)
	{
		string resKey = (item.Result ?? "lose").ToLowerInvariant();
		bool isWin = resKey == "win";
		bool isLose = resKey == "lose" || resKey == "left";

		string badgeText = resKey switch
		{
			"win" => "THẮNG",
			"lose" => "THUA",
			"draw" => "HÒA",
			"left" => "RỜI TRẬN",
			_ => "KẾT THÚC"
		};

		Texture2D rowTex = isLose ? TexHistRowLose : TexHistRowWin;
		Color? rowTint = isWin ? new Color(0.95f, 1.06f, 0.98f, 1f) : (Color?)null;
		Color pressedTint = rowTint.HasValue ? rowTint.Value.Darkened(0.10f) : new Color(0.90f, 0.90f, 0.90f, 1f);

		var rowBtn = new Button
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0, 144),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		var normStyle = MakeTextureBox(rowTex, 24, 18, 24, 16, 26, 16, rowTint);
		var pressStyle = MakeTextureBox(rowTex, 24, 18, 24, 16, 26, 16, pressedTint);
		rowBtn.AddThemeStyleboxOverride("normal", normStyle);
		rowBtn.AddThemeStyleboxOverride("hover", normStyle);
		rowBtn.AddThemeStyleboxOverride("pressed", pressStyle);
		rowBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		rowBtn.Pressed += () =>
		{
			if (MobileUiHelper.WasScrollDraggedRecently) return;
			MobileUiHelper.HapticLight();
			OpenMatchDetailModal(item);
		};

		var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		row.SetAnchorsPreset(LayoutPreset.FullRect);
		row.OffsetLeft = 26f;
		row.OffsetTop = 14f;
		row.OffsetRight = -28f;
		row.OffsetBottom = -14f;
		row.AddThemeConstantOverride("separation", 20);
		rowBtn.AddChild(row);

		var resultIcon = new TextureRect
		{
			Texture = isWin ? TexHistIconWin : (isLose ? TexHistIconLose : TexHistIconDraw),
			CustomMinimumSize = new Vector2(60, 60),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		row.AddChild(resultIcon);

		// Đồng bộ 100% cùng 1 kiểu khung lục giác viền vàng cho THẮNG (xanh) / THUA (đỏ) / HÒA (hổ phách)
		var resultPill = new PanelContainer
		{
			CustomMinimumSize = new Vector2(186, 66),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		Texture2D pillTex = isWin ? TexHistBtnGreen : (isLose ? TexHistBtnRed : TexHistPillAmber);
		resultPill.AddThemeStyleboxOverride("panel", MakeTextureBox(pillTex, 42, 16, 18, 10, 18, 9));

		var badgeLbl = new Label
		{
			Text = badgeText,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (ProfileOrcishFont != null) badgeLbl.AddThemeFontOverride("font", ProfileOrcishFont);
		badgeLbl.AddThemeFontSizeOverride("font_size", 30);
		badgeLbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.92f, 1f));
		badgeLbl.AddThemeColorOverride("font_outline_color", new Color(0.14f, 0.05f, 0.02f, 0.94f));
		badgeLbl.AddThemeConstantOverride("outline_size", 3);
		resultPill.AddChild(badgeLbl);
		row.AddChild(resultPill);

		var opp = item.Opponents != null && item.Opponents.Count > 0 ? item.Opponents[0] : null;
		if (opp != null)
		{
			var avWrap = new Control
			{
				CustomMinimumSize = new Vector2(94, 94),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				MouseFilter = MouseFilterEnum.Ignore
			};
			var avTex = new TextureRect
			{
				Texture = PlayerAvatarCatalog.GetTexture(opp.AvatarStyleIndex),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			avTex.SetAnchorsPreset(LayoutPreset.FullRect);
			avTex.OffsetLeft = 8f;
			avTex.OffsetTop = 8f;
			avTex.OffsetRight = -8f;
			avTex.OffsetBottom = -8f;
			avWrap.AddChild(avTex);

			var avFrame = new TextureRect
			{
				Texture = isWin ? TexHistAvatarGold : TexHistAvatarSlate,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			avFrame.SetAnchorsPreset(LayoutPreset.FullRect);
			avWrap.AddChild(avFrame);
			row.AddChild(avWrap);
		}

		var infoVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
		infoVBox.AddThemeConstantOverride("separation", 6);
		row.AddChild(infoVBox);

		string modeLabel = FormatHistoryModeLabel(item);
		string oppText = opp != null
			? (item.Opponents.Count > 1 ? $"vs {opp.DisplayName} +{item.Opponents.Count - 1}" : $"vs {opp.DisplayName}")
			: (item.PlayType == "Bot" ? "vs Máy (AI)" : "Trận đấu");

		var topLbl = new Label
		{
			Text = $"{modeLabel} · {item.TeamMode} · {item.MapName}  ({oppText})",
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (ProfileOrcishFont != null) topLbl.AddThemeFontOverride("font", ProfileOrcishFont);
		topLbl.AddThemeFontSizeOverride("font_size", 33);
		topLbl.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.95f, 1f));
		topLbl.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.08f, 0.10f, 0.92f));
		topLbl.AddThemeConstantOverride("outline_size", 4);
		infoVBox.AddChild(topLbl);

		string timeText = DateTimeOffset.TryParse(item.StartedAt, out var dt)
			? dt.ToLocalTime().ToString("dd/MM HH:mm")
			: string.Empty;
		string durText = item.DurationSeconds.HasValue
			? $"{item.DurationSeconds.Value / 60:00}:{item.DurationSeconds.Value % 60:00}"
			: string.Empty;
		var subLbl = new Label
		{
			Text = string.IsNullOrEmpty(durText) ? timeText : $"{timeText} · Thời lượng {durText}",
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (ProfileBodyFont != null) subLbl.AddThemeFontOverride("font", ProfileBodyFont);
		subLbl.AddThemeFontSizeOverride("font_size", 27);
		subLbl.AddThemeColorOverride("font_color", new Color(0.84f, 0.94f, 0.94f, 0.92f));
		subLbl.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.08f, 0.10f, 0.85f));
		subLbl.AddThemeConstantOverride("outline_size", 3);
		infoVBox.AddChild(subLbl);

		var rewardParts = new List<string>(3);
		if (item.CoinsDelta != 0) rewardParts.Add($"+{item.CoinsDelta:N0}V");
		if (item.ExpDelta != 0) rewardParts.Add($"+{item.ExpDelta:N0} EXP");
		if (item.RpDelta != 0) rewardParts.Add(item.RpDelta > 0 ? $"+{item.RpDelta} RP" : $"{item.RpDelta} RP");

		var rightCol = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter, Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
		rightCol.AddThemeConstantOverride("separation", 6);
		row.AddChild(rightCol);

		var rewardLbl = new Label
		{
			Text = rewardParts.Count > 0 ? string.Join(" · ", rewardParts) : "Không thưởng",
			HorizontalAlignment = HorizontalAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (ProfileOrcishFont != null) rewardLbl.AddThemeFontOverride("font", ProfileOrcishFont);
		rewardLbl.AddThemeFontSizeOverride("font_size", 31);
		rewardLbl.AddThemeColorOverride("font_color", new Color(1f, 0.90f, 0.48f, 1f));
		rewardLbl.AddThemeColorOverride("font_outline_color", new Color(0.16f, 0.07f, 0.02f, 0.94f));
		rewardLbl.AddThemeConstantOverride("outline_size", 4);
		rightCol.AddChild(rewardLbl);

		var hintLbl = new Label
		{
			Text = "Xem chi tiết ›",
			HorizontalAlignment = HorizontalAlignment.Right,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (ProfileBodyFont != null) hintLbl.AddThemeFontOverride("font", ProfileBodyFont);
		hintLbl.AddThemeFontSizeOverride("font_size", 24);
		hintLbl.AddThemeColorOverride("font_color", new Color(0.84f, 0.96f, 0.98f, 0.88f));
		rightCol.AddChild(hintLbl);

		return rowBtn;
	}

	private static string FormatHistoryModeLabel(MatchHistoryItemDto item) => item.PlayType switch
	{
		"Ranked" => "Xếp hạng",
		"Bot" => string.IsNullOrWhiteSpace(item.BotDifficulty) ? "Đấu Máy" : $"Đấu Máy ({item.BotDifficulty})",
		"Custom" => "Phòng Custom",
		_ => "Đấu Thường"
	};

	/// <summary>
	/// Mở trang Chi tiết trận đấu TOÀN MÀN HÌNH (tái sử dụng 100% MatchSummaryScreen + nền game) thay cho modal chồng modal.
	/// </summary>
	private void OpenMatchDetailModal(MatchHistoryItemDto item)
	{
		if (item == null || MatchSummaryPageScene == null) return;
		if (_detailPage != null && IsInstanceValid(_detailPage))
		{
			_detailPage.QueueFree();
			_detailPage = null;
		}

		var page = MatchSummaryPageScene.Instantiate<MatchSummaryScreen>();
		if (page == null) return;
		page.Name = "MatchHistorySummaryPage";
		page.SetAnchorsPreset(LayoutPreset.FullRect);
		page.ZIndex = 40;
		page.ConfigureForHistory(BuildSummaryFromHistoryItem(item), CloseMatchDetailModal);

		_detailPage = page;
		AddChild(page);
		page.MoveToFront();
		page.Modulate = new Color(1, 1, 1, 0);
		_detailTween?.Kill();
		_detailTween = CreateTween();
		_detailTween.TweenProperty(page, "modulate:a", 1f, 0.16f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
	}

	private MatchSummaryData BuildSummaryFromHistoryItem(MatchHistoryItemDto item)
	{
		string resKey = (item.Result ?? "lose").ToLowerInvariant();
		bool isWin = resKey == "win";
		bool isDraw = resKey == "draw";
		bool isRanked = string.Equals(item.PlayType, "Ranked", StringComparison.OrdinalIgnoreCase);
		int selfTeam = item.Team == 2 ? 2 : 1;
		string selfId = item.Participants?.Find(p => p.IsSelf)?.PlayerId
			?? RealtimeMatchClient.Instance?.SelfPlayerId
			?? _data?.PlayerId
			?? string.Empty;
		string timeStr = DateTimeOffset.TryParse(item.StartedAt, out var dt)
			? dt.ToLocalTime().ToString("dd/MM HH:mm")
			: string.Empty;

		var allyRows = new List<MatchSummaryPlayerRow>();
		var enemyRows = new List<MatchSummaryPlayerRow>();
		bool hasDetailStats = false;
		int allyHp = isWin ? 100 : 0;
		int enemyHp = isWin ? 0 : 100;

		if (item.Summary?.Rows is { Count: > 0 })
		{
			hasDetailStats = true;
			allyHp = selfTeam == 1 ? item.Summary.Team1BaseHpPercent : item.Summary.Team2BaseHpPercent;
			enemyHp = selfTeam == 1 ? item.Summary.Team2BaseHpPercent : item.Summary.Team1BaseHpPercent;
			foreach (var sr in item.Summary.Rows)
			{
				bool isSelfRow = (!string.IsNullOrEmpty(selfId) && sr.PlayerId == selfId)
					|| (string.IsNullOrEmpty(sr.PlayerId) && sr.Team == selfTeam && allyRows.Count == 0 && string.Equals(sr.DisplayName, _data?.PlayerName, StringComparison.OrdinalIgnoreCase));
				bool isAlly = sr.Team == selfTeam;
				var mapped = new MatchSummaryPlayerRow
				{
					PlayerId = sr.PlayerId ?? string.Empty,
					DisplayName = string.IsNullOrWhiteSpace(sr.DisplayName) ? "Thương lái" : sr.DisplayName,
					Level = Mathf.Max(1, sr.Level),
					AvatarStyleIndex = PlayerAvatarCatalog.ClampIndex(sr.AvatarStyleIndex),
					Team = sr.Team == 2 ? 2 : 1,
					UnitsDeployed = Mathf.Max(0, sr.UnitsDeployed),
					Kills = Mathf.Max(0, sr.Kills),
					Damage = Mathf.Max(0, sr.Damage),
					MarketLevel = Mathf.Clamp(sr.MarketLevel, 1, 3),
					RankPointsDelta = isSelfRow ? item.RpDelta : sr.RankPointsDelta,
					IsSelf = isSelfRow,
					IsAllyTeam = isAlly,
					IsMvp = sr.IsMvp,
					IsSvp = sr.IsSvp
				};
				if (isAlly) allyRows.Add(mapped);
				else enemyRows.Add(mapped);
			}
		}

		if (allyRows.Count == 0 && enemyRows.Count == 0)
		{
			if (item.Participants != null)
			{
				foreach (var p in item.Participants)
				{
					bool isAlly = p.Team == selfTeam;
					var mapped = new MatchSummaryPlayerRow
					{
						PlayerId = p.PlayerId ?? string.Empty,
						DisplayName = string.IsNullOrWhiteSpace(p.DisplayName) ? "Thương lái" : p.DisplayName,
						Level = Mathf.Max(1, p.Level),
						AvatarStyleIndex = PlayerAvatarCatalog.ClampIndex(p.AvatarStyleIndex),
						Team = p.Team == 2 ? 2 : 1,
						RankPointsDelta = p.IsSelf ? item.RpDelta : 0,
						IsSelf = p.IsSelf,
						IsAllyTeam = isAlly,
						IsMvp = string.Equals(p.Result, "win", StringComparison.OrdinalIgnoreCase),
						IsSvp = string.Equals(p.Result, "lose", StringComparison.OrdinalIgnoreCase) && p.IsSelf
					};
					if (isAlly) allyRows.Add(mapped);
					else enemyRows.Add(mapped);
				}
			}
		}

		if (allyRows.Count == 0)
		{
			allyRows.Add(new MatchSummaryPlayerRow
			{
				DisplayName = _data?.PlayerName ?? "Bạn",
				Level = _data?.PlayerLevel ?? 1,
				AvatarStyleIndex = _data?.AvatarStyleIndex ?? 0,
				Team = selfTeam,
				RankPointsDelta = item.RpDelta,
				IsSelf = true,
				IsAllyTeam = true,
				IsMvp = isWin,
				IsSvp = !isWin && !isDraw
			});
		}

		if (enemyRows.Count == 0)
		{
			string oppFallback = string.Equals(item.PlayType, "Bot", StringComparison.OrdinalIgnoreCase)
				? GameCatalog.GetActiveBotEnemyName(0)
				: "Đối thủ";
			enemyRows.Add(new MatchSummaryPlayerRow
			{
				DisplayName = oppFallback,
				Level = Mathf.Max(1, _data?.PlayerLevel ?? 1),
				AvatarStyleIndex = 1,
				Team = selfTeam == 1 ? 2 : 1,
				IsSelf = false,
				IsAllyTeam = false,
				IsMvp = !isWin && !isDraw,
				IsSvp = isWin
			});
		}

		return new MatchSummaryData
		{
			MatchId = item.MatchId ?? string.Empty,
			Victory = isWin,
			IsDraw = isDraw,
			IsRanked = isRanked,
			IsOnlinePvp = !string.Equals(item.PlayType, "Bot", StringComparison.OrdinalIgnoreCase),
			HasDetailedStats = hasDetailStats,
			TeamModeLabel = string.IsNullOrWhiteSpace(item.TeamMode) ? "1v1" : item.TeamMode,
			MapName = string.IsNullOrWhiteSpace(item.MapName) ? "Chợ đầu mối" : item.MapName,
			PlayTypeLabel = FormatHistoryModeLabel(item),
			StartedAtText = timeStr,
			AllyBaseHpPercent = allyHp,
			EnemyBaseHpPercent = enemyHp,
			DurationSeconds = item.DurationSeconds ?? item.Summary?.DurationSeconds ?? 0,
			SelfRow = allyRows[0],
			OpponentRow = enemyRows[0],
			AllyRows = allyRows,
			EnemyRows = enemyRows,
			CoinsDelta = item.CoinsDelta,
			RauDelta = item.RauDelta,
			ExpDelta = item.ExpDelta,
			RpDelta = item.RpDelta,
			RankTierAfter = _data?.CurrentSeasonRankIndex ?? 0,
			RankPointsAfter = _data?.CurrentRankPoints ?? 0,
			LevelAfter = _data?.PlayerLevel ?? 1,
			ExpAfter = _data?.PlayerExp ?? 0,
			ExpToNextLevel = _data?.PlayerExpToNextLevel ?? 2000
		};
	}

	private void CloseMatchDetailModal()
	{
		if (_detailPage == null || !IsInstanceValid(_detailPage)) return;
		var target = _detailPage;
		_detailPage = null;
		_detailTween?.Kill();
		_detailTween = CreateTween();
		_detailTween.TweenProperty(target, "modulate:a", 0f, 0.14f);
		_detailTween.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(target)) target.QueueFree();
		}));
	}
}
