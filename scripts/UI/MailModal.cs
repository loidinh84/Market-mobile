using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Modal Hộp Thư (Mail / Notification Inbox) chuẩn game di động:
/// - Bộ lọc 4 tab: Tất cả, Chưa đọc, Hệ thống, Quà tặng.
/// - Chia 2 cột: Danh sách thư bên trái (cuộn mượt) + Chi tiết nội dung & quà đính kèm bên phải.
/// - Hỗ trợ Nhận từng thư, Nhận tất cả, Xóa thư đã đọc (tự bảo vệ thư còn quà chưa nhận).
/// </summary>
public partial class MailModal : Control
{
	[Signal]
	public delegate void RewardClaimedEventHandler(string rewardSummary);

	[Signal]
	public delegate void InboxUpdatedEventHandler();

	private enum MailFilterTab
	{
		All = 0,
		Unread = 1,
		System = 2,
		Reward = 3,
		Friend = 4
	}

	private static Font DisplayFont => MobileUiHelper.DisplayFont;
	private static Font BodyFont => MobileUiHelper.BodyFont;

	private static readonly Texture2D TexModalFrame = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/panel_modal_avatar_frame.png");
	private static readonly Texture2D TexTitleBanner = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/banner_modal_title.png");
	private static readonly Texture2D TexCloseNormal = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_normal.png");
	private static readonly Texture2D TexClosePressed = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_pressed.png");
	private static readonly Texture2D TexTabActive = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_modal_tab_active.png");
	private static readonly Texture2D TexTabInactive = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_modal_tab_inactive.png");
	private static readonly Texture2D TexBtnGreen = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
	private static readonly Texture2D TexBtnRed = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png");
	private static readonly Texture2D TexBtnTeal = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_teal.png");
	private static readonly Texture2D TexMailIcon = GD.Load<Texture2D>("res://assets/sprites/icons/icon_mail.png");
	private static readonly Texture2D TexCheckOwned = GD.Load<Texture2D>("res://assets/sprites/ui/shop_ui/icons/icon_check_owned.png");

	private PlayerDataManager _data;
	private Control _dialogFrame;
	private Tween _modalTween;

	private readonly Button[] _filterTabBtns = new Button[5];
	private MailFilterTab _activeTab = MailFilterTab.All;
	private string _selectedMailId = string.Empty;

	private ScrollContainer _listScroll;
	private VBoxContainer _listVBox;
	private Label _emptyListLabel;

	private Control _readerContentWrap;
	private Label _readerEmptyLabel;
	private Label _readerTitleLabel;
	private Label _readerMetaLabel;
	private Label _readerExpiryLabel;
	private ScrollContainer _readerBodyScroll;
	private Label _readerBodyLabel;
	private Control _rewardsSection;
	private HFlowContainer _rewardsFlow;
	private Button _claimSingleBtn;
	private Button _deleteSingleBtn;
	private Button _acceptFriendBtn;
	private Button _declineFriendBtn;
	private bool _friendReqBusy = false;

	private Label _footerCountLabel;
	private Button _markAllReadBtn;
	private Button _deleteReadBtn;
	private Button _claimAllBtn;

	private StyleBoxTexture _tabActiveStyle;
	private StyleBoxTexture _tabInactiveStyle;
	private StyleBoxTexture _btnGreenStyle;
	private StyleBoxTexture _btnGreenDisabledStyle;
	private StyleBoxTexture _btnRedStyle;
	private StyleBoxTexture _btnRedDisabledStyle;
	private StyleBoxTexture _btnTealStyle;
	private StyleBoxTexture _btnTealDisabledStyle;
	private StyleBoxFlat _rowSelectedStyle;
	private StyleBoxFlat _rowUnreadStyle;
	private StyleBoxFlat _rowReadStyle;

	public override void _Ready()
	{
		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		GrowHorizontal = GrowDirection.Both;
		GrowVertical = GrowDirection.Both;
		MouseFilter = MouseFilterEnum.Stop;
		Visible = false;

		BuildStyles();
		BuildLayout();
	}

	public void OpenModal()
	{
		_data ??= PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		MailInboxService.EnsureLoaded(_data);

		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		OffsetLeft = 0f;
		OffsetTop = 0f;
		OffsetRight = 0f;
		OffsetBottom = 0f;

		Visible = true;
		MoveToFront();
		RefreshAll();
		_ = RefreshFriendMailsFromServerAsync();

		if (_dialogFrame != null)
		{
			_modalTween?.Kill();
			Vector2 pivotSize = _dialogFrame.Size.X > 100f ? _dialogFrame.Size : _dialogFrame.CustomMinimumSize;
			_dialogFrame.PivotOffset = pivotSize * 0.5f;
			_dialogFrame.Scale = new Vector2(0.92f, 0.92f);
			Modulate = new Color(1f, 1f, 1f, 0f);
			_modalTween = CreateTween().SetParallel(true);
			_modalTween.TweenProperty(this, "modulate:a", 1f, 0.18f);
			_modalTween.TweenProperty(_dialogFrame, "scale", Vector2.One, 0.22f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		}
	}

	public void CloseModal()
	{
		if (!Visible) return;
		AudioManager.Instance?.PlayModalCloseSfx();
		_modalTween?.Kill();
		_modalTween = CreateTween().SetParallel(true);
		_modalTween.TweenProperty(this, "modulate:a", 0f, 0.14f);
		if (_dialogFrame != null)
		{
			_modalTween.TweenProperty(_dialogFrame, "scale", new Vector2(0.94f, 0.94f), 0.14f);
		}
		_modalTween.Chain().TweenCallback(Callable.From(() => Visible = false));
	}

	public bool HandleBackRequest()
	{
		if (!Visible) return false;
		CloseModal();
		return true;
	}

	private void BuildStyles()
	{
		_tabActiveStyle = MakeTexStyle(TexTabActive, 30, 14, 30, 14, 18, 10, 18, 10);
		_tabInactiveStyle = MakeTexStyle(TexTabInactive, 30, 14, 30, 14, 18, 10, 18, 10);
		_btnGreenStyle = MakeTexStyle(TexBtnGreen, 36, 18, 36, 18, 22, 11, 22, 11);
		_btnGreenDisabledStyle = MakeTexStyle(TexBtnGreen, 36, 18, 36, 18, 22, 11, 22, 11, new Color(0.58f, 0.62f, 0.62f, 0.72f));
		_btnRedStyle = MakeTexStyle(TexBtnRed, 36, 18, 36, 18, 20, 11, 20, 11);
		_btnRedDisabledStyle = MakeTexStyle(TexBtnRed, 36, 18, 36, 18, 20, 11, 20, 11, new Color(0.55f, 0.55f, 0.58f, 0.65f));
		_btnTealStyle = MakeTexStyle(TexBtnTeal, 36, 18, 36, 18, 22, 11, 22, 11);
		_btnTealDisabledStyle = MakeTexStyle(TexBtnTeal, 36, 18, 36, 18, 22, 11, 22, 11, new Color(0.55f, 0.58f, 0.60f, 0.65f));

		_rowSelectedStyle = MakeFlatStyle(
			new Color(0.11f, 0.42f, 0.40f, 0.96f),
			new Color(0.96f, 0.80f, 0.36f, 0.95f),
			2, 14, 14, 12, 14, 12);
		_rowUnreadStyle = MakeFlatStyle(
			new Color(0.06f, 0.27f, 0.29f, 0.92f),
			new Color(0.54f, 0.82f, 0.72f, 0.55f),
			2, 14, 14, 12, 14, 12);
		_rowReadStyle = MakeFlatStyle(
			new Color(0.04f, 0.18f, 0.21f, 0.82f),
			new Color(0.28f, 0.46f, 0.48f, 0.38f),
			1, 14, 14, 12, 14, 12);
	}

	private void BuildLayout()
	{
		var backdrop = new ColorRect
		{
			Color = new Color(0.02f, 0.05f, 0.09f, 0.74f),
			MouseFilter = MouseFilterEnum.Stop
		};
		AddChild(backdrop);
		backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		backdrop.GuiInput += ev =>
		{
			bool click = (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (ev is InputEventScreenTouch st && st.Pressed);
			if (click)
			{
				backdrop.AcceptEvent();
				CloseModal();
			}
		};

		var center = new CenterContainer
		{
			MouseFilter = MouseFilterEnum.Ignore,
			GrowHorizontal = GrowDirection.Both,
			GrowVertical = GrowDirection.Both
		};
		AddChild(center);
		center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

		_dialogFrame = new Control
		{
			CustomMinimumSize = new Vector2(1460f, 900f),
			MouseFilter = MouseFilterEnum.Stop
		};
		center.AddChild(_dialogFrame);

		// Khung nền chính đồng bộ SettingsModal / ProfileModal
		var frameBg = new Panel { MouseFilter = MouseFilterEnum.Ignore };
		_dialogFrame.AddChild(frameBg);
		frameBg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		frameBg.OffsetTop = 26f;
		frameBg.AddThemeStyleboxOverride("panel", MakeTexStyle(TexModalFrame, 68, 68, 68, 68, 0, 0, 0, 0));

		// Dải tiêu đề cam trên đỉnh modal
		var titleBanner = new TextureRect
		{
			Texture = TexTitleBanner,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_dialogFrame.AddChild(titleBanner);
		titleBanner.SetAnchorsPreset(LayoutPreset.CenterTop);
		titleBanner.OffsetLeft = -290f;
		titleBanner.OffsetTop = -12f;
		titleBanner.OffsetRight = 290f;
		titleBanner.OffsetBottom = 96f;

		var titleLbl = new Label
		{
			Text = "Hộp Thư",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		titleBanner.AddChild(titleLbl);
		titleLbl.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		titleLbl.AddThemeFontOverride("font", DisplayFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 48);
		titleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.9f, 1f));
		titleLbl.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.13f, 0.03f, 0.96f));
		titleLbl.AddThemeConstantOverride("outline_size", 6);

		// Nút đóng X đặt gọn đúng góc trên-phải của khung modal
		var closeBtn = new Button
		{
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		_dialogFrame.AddChild(closeBtn);
		closeBtn.SetAnchorsPreset(LayoutPreset.TopRight);
		closeBtn.OffsetLeft = -84f;
		closeBtn.OffsetTop = 24f;
		closeBtn.OffsetRight = -6f;
		closeBtn.OffsetBottom = 102f;
		var closeNormal = new StyleBoxTexture { Texture = TexCloseNormal };
		var closePressed = new StyleBoxTexture { Texture = TexClosePressed };
		closeBtn.AddThemeStyleboxOverride("normal", closeNormal);
		closeBtn.AddThemeStyleboxOverride("hover", closeNormal);
		closeBtn.AddThemeStyleboxOverride("pressed", closePressed);
		closeBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		AudioManager.SuppressAutoClick(closeBtn);
		closeBtn.Pressed += CloseModal;

		// Nội dung bên trong modal
		var bodyMargin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
		_dialogFrame.AddChild(bodyMargin);
		bodyMargin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		bodyMargin.OffsetLeft = 58f;
		bodyMargin.OffsetTop = 108f;
		bodyMargin.OffsetRight = -58f;
		bodyMargin.OffsetBottom = -46f;

		var mainVBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		mainVBox.AddThemeConstantOverride("separation", 18);
		bodyMargin.AddChild(mainVBox);

		// Hàng 5 tab lọc kích thước cân đối
		var tabsRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		tabsRow.AddThemeConstantOverride("separation", 12);
		mainVBox.AddChild(tabsRow);

		string[] tabTitles = { "Tất cả", "Chưa đọc", "Hệ thống", "Quà tặng", "Bạn bè" };
		for (int i = 0; i < 5; i++)
		{
			int captured = i;
			var tb = new Button
			{
				Text = tabTitles[i],
				CustomMinimumSize = new Vector2(198f, 66f),
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			tb.AddThemeFontOverride("font", DisplayFont);
			tb.AddThemeFontSizeOverride("font_size", 26);
			tb.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.14f, 0.16f, 0.9f));
			tb.AddThemeConstantOverride("outline_size", 3);
			AudioManager.SuppressAutoClick(tb);
			tb.Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				var nextTab = (MailFilterTab)captured;
				if (nextTab != _activeTab) AudioManager.Instance?.PlayTabSwitchSfx();
				_activeTab = nextTab;
				_selectedMailId = string.Empty;
				RefreshAll();
			};
			_filterTabBtns[i] = tb;
			tabsRow.AddChild(tb);
		}

		// Khu vực chia 2 cột (Danh sách thư bên trái | Nội dung chi tiết bên phải)
		var split = new HBoxContainer
		{
			SizeFlagsVertical = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore
		};
		split.AddThemeConstantOverride("separation", 18);
		mainVBox.AddChild(split);

		// Cột trái: Danh sách thư
		var leftBox = new PanelContainer
		{
			CustomMinimumSize = new Vector2(496f, 0f),
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		leftBox.AddThemeStyleboxOverride("panel", MakeFlatStyle(
			new Color(0.02f, 0.13f, 0.16f, 0.84f),
			new Color(0.84f, 0.70f, 0.36f, 0.48f),
			2, 16, 12, 12, 10, 12));
		split.AddChild(leftBox);

		_listScroll = new ScrollContainer
		{
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		leftBox.AddChild(_listScroll);
		MobileUiHelper.AttachElasticOverscroll(_listScroll);

		var listPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		listPad.AddThemeConstantOverride("margin_left", 4);
		listPad.AddThemeConstantOverride("margin_top", 4);
		listPad.AddThemeConstantOverride("margin_right", 20);
		listPad.AddThemeConstantOverride("margin_bottom", 8);
		_listScroll.AddChild(listPad);

		_listVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_listVBox.AddThemeConstantOverride("separation", 12);
		listPad.AddChild(_listVBox);

		_emptyListLabel = new Label
		{
			Text = "Không có thư nào trong mục này.",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			Visible = false,
			CustomMinimumSize = new Vector2(0f, 240f)
		};
		_emptyListLabel.AddThemeFontOverride("font", BodyFont);
		_emptyListLabel.AddThemeFontSizeOverride("font_size", 26);
		_emptyListLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.85f, 0.84f, 0.72f));
		_listVBox.AddChild(_emptyListLabel);

		// Cột phải: Khung đọc thư + phần quà đính kèm
		var rightBox = new PanelContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		rightBox.AddThemeStyleboxOverride("panel", MakeFlatStyle(
			new Color(0.03f, 0.15f, 0.19f, 0.88f),
			new Color(0.84f, 0.70f, 0.36f, 0.55f),
			2, 16, 26, 20, 24, 20));
		split.AddChild(rightBox);

		_readerEmptyLabel = new Label
		{
			Text = "Chọn một thư bên trái để đọc nội dung và nhận quà.",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			Visible = false
		};
		_readerEmptyLabel.AddThemeFontOverride("font", BodyFont);
		_readerEmptyLabel.AddThemeFontSizeOverride("font_size", 28);
		_readerEmptyLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.85f, 0.84f, 0.72f));
		rightBox.AddChild(_readerEmptyLabel);

		var readerVBox = new VBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		readerVBox.AddThemeConstantOverride("separation", 12);
		_readerContentWrap = readerVBox;
		rightBox.AddChild(readerVBox);

		_readerTitleLabel = new Label
		{
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		_readerTitleLabel.AddThemeFontOverride("font", DisplayFont);
		_readerTitleLabel.AddThemeFontSizeOverride("font_size", 36);
		_readerTitleLabel.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.76f, 1f));
		readerVBox.AddChild(_readerTitleLabel);

		var metaRow = new HBoxContainer();
		metaRow.AddThemeConstantOverride("separation", 12);
		readerVBox.AddChild(metaRow);

		_readerMetaLabel = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_readerMetaLabel.AddThemeFontOverride("font", BodyFont);
		_readerMetaLabel.AddThemeFontSizeOverride("font_size", 24);
		_readerMetaLabel.AddThemeColorOverride("font_color", new Color(0.72f, 0.88f, 0.85f, 0.9f));
		metaRow.AddChild(_readerMetaLabel);

		_readerExpiryLabel = new Label { HorizontalAlignment = HorizontalAlignment.Right };
		_readerExpiryLabel.AddThemeFontOverride("font", BodyFont);
		_readerExpiryLabel.AddThemeFontSizeOverride("font_size", 24);
		_readerExpiryLabel.AddThemeColorOverride("font_color", new Color(1f, 0.84f, 0.46f, 0.92f));
		metaRow.AddChild(_readerExpiryLabel);

		var divider = new ColorRect
		{
			CustomMinimumSize = new Vector2(0f, 2f),
			Color = new Color(0.88f, 0.74f, 0.40f, 0.34f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		readerVBox.AddChild(divider);

		_readerBodyScroll = new ScrollContainer
		{
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		readerVBox.AddChild(_readerBodyScroll);
		MobileUiHelper.AttachElasticOverscroll(_readerBodyScroll);

		var bodyPad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		bodyPad.AddThemeConstantOverride("margin_right", 18);
		bodyPad.AddThemeConstantOverride("margin_top", 4);
		bodyPad.AddThemeConstantOverride("margin_bottom", 8);
		_readerBodyScroll.AddChild(bodyPad);

		_readerBodyLabel = new Label
		{
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		_readerBodyLabel.AddThemeFontOverride("font", BodyFont);
		_readerBodyLabel.AddThemeFontSizeOverride("font_size", 29);
		_readerBodyLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.96f, 0.92f, 0.96f));
		_readerBodyLabel.AddThemeConstantOverride("line_spacing", 7);
		bodyPad.AddChild(_readerBodyLabel);

		// Khay quà đính kèm
		var rewardsWrap = new PanelContainer();
		rewardsWrap.AddThemeStyleboxOverride("panel", MakeFlatStyle(
			new Color(0.02f, 0.11f, 0.14f, 0.82f),
			new Color(0.88f, 0.72f, 0.36f, 0.42f),
			1, 14, 16, 12, 16, 12));
		_rewardsSection = rewardsWrap;
		readerVBox.AddChild(rewardsWrap);

		var rewardsInner = new VBoxContainer();
		rewardsInner.AddThemeConstantOverride("separation", 10);
		rewardsWrap.AddChild(rewardsInner);

		var rewardsTitle = new Label { Text = "Phần thưởng đính kèm" };
		rewardsTitle.AddThemeFontOverride("font", DisplayFont);
		rewardsTitle.AddThemeFontSizeOverride("font_size", 24);
		rewardsTitle.AddThemeColorOverride("font_color", new Color(1f, 0.90f, 0.56f, 1f));
		rewardsInner.AddChild(rewardsTitle);

		_rewardsFlow = new HFlowContainer();
		_rewardsFlow.AddThemeConstantOverride("h_separation", 14);
		_rewardsFlow.AddThemeConstantOverride("v_separation", 10);
		rewardsInner.AddChild(_rewardsFlow);

		// Hàng nút thao tác thư đang chọn
		var singleActions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
		singleActions.AddThemeConstantOverride("separation", 16);
		readerVBox.AddChild(singleActions);

		_deleteSingleBtn = CreateStyledButton("Xóa thư", _btnRedStyle, _btnRedDisabledStyle, 186f, 66f, 27);
		_deleteSingleBtn.Pressed += OnDeleteSelectedPressed;
		singleActions.AddChild(_deleteSingleBtn);

		_claimSingleBtn = CreateStyledButton("Nhận Quà", _btnGreenStyle, _btnGreenDisabledStyle, 232f, 66f, 29);
		_claimSingleBtn.Pressed += OnClaimSelectedPressed;
		singleActions.AddChild(_claimSingleBtn);

		_declineFriendBtn = CreateStyledButton("Từ chối", _btnRedStyle, _btnRedDisabledStyle, 188f, 66f, 27);
		_declineFriendBtn.Visible = false;
		_declineFriendBtn.Pressed += () => _ = RespondSelectedFriendRequestAsync(false);
		singleActions.AddChild(_declineFriendBtn);

		_acceptFriendBtn = CreateStyledButton("Đồng ý", _btnGreenStyle, _btnGreenDisabledStyle, 212f, 66f, 28);
		_acceptFriendBtn.Visible = false;
		_acceptFriendBtn.Pressed += () => _ = RespondSelectedFriendRequestAsync(true);
		singleActions.AddChild(_acceptFriendBtn);

		// Thanh đáy: Thống kê + Đọc tất cả + Xóa đã đọc + Nhận tất cả
		var footerRow = new HBoxContainer();
		footerRow.AddThemeConstantOverride("separation", 14);
		mainVBox.AddChild(footerRow);

		_footerCountLabel = new Label
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			VerticalAlignment = VerticalAlignment.Center
		};
		_footerCountLabel.AddThemeFontOverride("font", BodyFont);
		_footerCountLabel.AddThemeFontSizeOverride("font_size", 25);
		_footerCountLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.92f, 0.90f, 0.92f));
		footerRow.AddChild(_footerCountLabel);

		_markAllReadBtn = CreateStyledButton("Đọc tất cả", _btnTealStyle, _btnTealDisabledStyle, 206f, 68f, 26);
		_markAllReadBtn.Pressed += OnMarkAllReadPressed;
		footerRow.AddChild(_markAllReadBtn);

		_deleteReadBtn = CreateStyledButton("Xóa tất cả", _btnRedStyle, _btnRedDisabledStyle, 206f, 68f, 26);
		_deleteReadBtn.Pressed += OnDeleteAllReadPressed;
		footerRow.AddChild(_deleteReadBtn);

		_claimAllBtn = CreateStyledButton("Nhận tất cả", _btnGreenStyle, _btnGreenDisabledStyle, 240f, 68f, 28);
		_claimAllBtn.Pressed += OnClaimAllPressed;
		footerRow.AddChild(_claimAllBtn);

		UIButtonHelper.AttachToAllButtons(this);
	}

	private void RefreshAll()
	{
		var allMails = MailInboxService.GetVisibleMails(_data);

		// Lọc danh sách theo tab đang chọn (Tab Chưa đọc lọc đúng thư chưa xem !IsRead)
		var filtered = _activeTab switch
		{
			MailFilterTab.Unread => allMails.Where(m => !m.IsRead).ToList(),
			MailFilterTab.System => allMails.Where(m => m.Category == MailCategory.System || m.Category == MailCategory.Event).ToList(),
			MailFilterTab.Reward => allMails.Where(m => m.HasRewards).ToList(),
			MailFilterTab.Friend => allMails.Where(m => m.Category == MailCategory.Friend).ToList(),
			_ => allMails
		};

		// Chọn tự động thư đầu tiên nếu chưa chọn hoặc thư đang chọn đã bị xóa
		if (filtered.Count == 0)
		{
			if (allMails.All(m => m.Id != _selectedMailId))
			{
				_selectedMailId = string.Empty;
			}
		}
		else if (filtered.All(m => m.Id != _selectedMailId)
			&& (_activeTab != MailFilterTab.Unread || allMails.All(m => m.Id != _selectedMailId)))
		{
			_selectedMailId = filtered[0].Id;
			MailInboxService.MarkRead(_data, _selectedMailId);
			EmitSignal(SignalName.InboxUpdated);
		}

		// Đếm lại số thư chưa đọc (!IsRead) và quà chưa nhận sau khi tự động mở thư đầu
		int unreadCount = allMails.Count(m => !m.IsRead);
		int unclaimedGiftCount = allMails.Count(m => m.HasUnclaimedRewards);
		int friendCount = allMails.Count(m => m.Category == MailCategory.Friend);

		// Cập nhật nhãn & style 5 tab lọc
		string[] labels =
		{
			$"Tất cả ({allMails.Count})",
			unreadCount > 0 ? $"Chưa đọc ({unreadCount})" : "Chưa đọc",
			"Hệ thống",
			unclaimedGiftCount > 0 ? $"Quà tặng ({unclaimedGiftCount})" : "Quà tặng",
			friendCount > 0 ? $"Bạn bè ({friendCount})" : "Bạn bè"
		};
		for (int i = 0; i < _filterTabBtns.Length; i++)
		{
			var tb = _filterTabBtns[i];
			if (tb == null) continue;
			bool active = i == (int)_activeTab;
			tb.Text = labels[i];
			var style = active ? _tabActiveStyle : _tabInactiveStyle;
			tb.AddThemeStyleboxOverride("normal", style);
			tb.AddThemeStyleboxOverride("hover", style);
			tb.AddThemeStyleboxOverride("pressed", style);
			tb.AddThemeStyleboxOverride("focus", style);
			tb.AddThemeColorOverride("font_color", active ? new Color(1f, 0.99f, 0.92f, 1f) : new Color(0.84f, 0.92f, 0.90f, 0.92f));
		}

		// Dựng lại danh sách bên trái
		foreach (Node child in _listVBox.GetChildren())
		{
			if (child == _emptyListLabel) continue;
			child.QueueFree();
		}
		_emptyListLabel.Visible = filtered.Count == 0;

		foreach (var mail in filtered)
		{
			_listVBox.AddChild(BuildMailRow(mail, mail.Id == _selectedMailId));
		}

		// Cập nhật khung đọc thư bên phải (vẫn giữ nội dung thư vừa bấm đọc ở tab Chưa đọc để người chơi xem xong)
		var selectedMail = filtered.FirstOrDefault(m => m.Id == _selectedMailId)
			?? allMails.FirstOrDefault(m => m.Id == _selectedMailId);
		RefreshReader(selectedMail);

		// Cập nhật thanh footer — chỉ hiện những nút thực sự còn hành động để tránh dãy nút dài sọc
		_footerCountLabel.Text = $"Hộp thư: {allMails.Count}/50  ·  Quà chưa nhận: {unclaimedGiftCount}";
		if (_markAllReadBtn != null)
		{
			_markAllReadBtn.Visible = unreadCount > 0;
			_markAllReadBtn.Disabled = unreadCount <= 0;
		}
		bool canDeleteRead = allMails.Any(m => m.IsRead && !m.HasUnclaimedRewards);
		_deleteReadBtn.Visible = canDeleteRead;
		_deleteReadBtn.Disabled = !canDeleteRead;
		_claimAllBtn.Visible = unclaimedGiftCount > 0;
		_claimAllBtn.Disabled = unclaimedGiftCount <= 0;
	}

	private Control BuildMailRow(MailEntry mail, bool isSelected)
	{
		bool isUnread = !mail.IsRead;
		var card = new PanelContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Pass,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		card.AddThemeStyleboxOverride("panel", isSelected
			? _rowSelectedStyle
			: (isUnread ? _rowUnreadStyle : _rowReadStyle));

		var hbox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		hbox.AddThemeConstantOverride("separation", 12);
		card.AddChild(hbox);

		// Icon phong bì + chấm đỏ nhỏ nếu chưa đọc
		var iconWrap = new Control
		{
			CustomMinimumSize = new Vector2(54f, 54f),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		hbox.AddChild(iconWrap);

		var iconTex = new TextureRect
		{
			Texture = TexMailIcon,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Modulate = (isUnread || mail.HasUnclaimedRewards) ? Colors.White : new Color(0.70f, 0.78f, 0.78f, 0.72f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		iconTex.SetAnchorsPreset(LayoutPreset.FullRect);
		iconWrap.AddChild(iconTex);

		if (isUnread)
		{
			var dot = new Panel { MouseFilter = MouseFilterEnum.Ignore };
			dot.SetAnchorsPreset(LayoutPreset.TopRight);
			dot.OffsetLeft = -14f;
			dot.OffsetTop = -2f;
			dot.OffsetRight = 2f;
			dot.OffsetBottom = 14f;
			dot.AddThemeStyleboxOverride("panel", MakeFlatStyle(
				new Color(0.92f, 0.20f, 0.18f, 1f),
				new Color(1f, 0.94f, 0.66f, 1f),
				2, 8, 0, 0, 0, 0));
			iconWrap.AddChild(dot);
		}

		// Cột thông tin tiêu đề + người gửi + trạng thái quà
		var info = new VBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		info.AddThemeConstantOverride("separation", 4);
		hbox.AddChild(info);

		var title = new Label
		{
			Text = mail.Title,
			ClipText = true,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
			MouseFilter = MouseFilterEnum.Ignore
		};
		title.AddThemeFontOverride("font", isUnread ? DisplayFont : BodyFont);
		title.AddThemeFontSizeOverride("font_size", 26);
		title.AddThemeColorOverride("font_color", isUnread
			? new Color(1f, 0.98f, 0.90f, 1f)
			: new Color(0.84f, 0.91f, 0.90f, 0.88f));
		info.AddChild(title);

		var subRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		subRow.AddThemeConstantOverride("separation", 8);
		info.AddChild(subRow);

		var senderLbl = new Label
		{
			Text = $"{mail.Sender} · {mail.DateText}",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			ClipText = true,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
			MouseFilter = MouseFilterEnum.Ignore
		};
		senderLbl.AddThemeFontOverride("font", BodyFont);
		senderLbl.AddThemeFontSizeOverride("font_size", 21);
		senderLbl.AddThemeColorOverride("font_color", new Color(0.72f, 0.84f, 0.83f, 0.85f));
		subRow.AddChild(senderLbl);

		if (mail.HasUnclaimedRewards)
		{
			var giftTag = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
			giftTag.AddThemeStyleboxOverride("panel", MakeFlatStyle(
				new Color(0.82f, 0.48f, 0.08f, 0.95f),
				new Color(1f, 0.88f, 0.46f, 0.9f),
				1, 8, 8, 2, 8, 2));
			var tagLbl = new Label { Text = "Có quà", MouseFilter = MouseFilterEnum.Ignore };
			tagLbl.AddThemeFontOverride("font", DisplayFont);
			tagLbl.AddThemeFontSizeOverride("font_size", 17);
			tagLbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.88f, 1f));
			giftTag.AddChild(tagLbl);
			subRow.AddChild(giftTag);
		}
		else if (mail.HasRewards && mail.IsClaimed)
		{
			var doneLbl = new Label { Text = "Đã nhận", MouseFilter = MouseFilterEnum.Ignore };
			doneLbl.AddThemeFontOverride("font", BodyFont);
			doneLbl.AddThemeFontSizeOverride("font_size", 18);
			doneLbl.AddThemeColorOverride("font_color", new Color(0.54f, 0.90f, 0.68f, 0.88f));
			subRow.AddChild(doneLbl);
		}

		// Lớp nút bấm trong suốt phủ toàn bộ thẻ thư
		var clickOverlay = new Button
		{
			Flat = true,
			FocusMode = FocusModeEnum.None,
			MouseFilter = MouseFilterEnum.Pass,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		var empty = new StyleBoxEmpty();
		clickOverlay.AddThemeStyleboxOverride("normal", empty);
		clickOverlay.AddThemeStyleboxOverride("hover", empty);
		clickOverlay.AddThemeStyleboxOverride("pressed", empty);
		clickOverlay.AddThemeStyleboxOverride("focus", empty);
		string capturedId = mail.Id;
		clickOverlay.Pressed += () =>
		{
			if (MobileUiHelper.WasScrollDraggedRecently) return;
			MobileUiHelper.HapticLight();
			_selectedMailId = capturedId;
			MailInboxService.MarkRead(_data, capturedId);
			EmitSignal(SignalName.InboxUpdated);
			RefreshAll();
		};

		var wrapper = new Control
		{
			CustomMinimumSize = new Vector2(0f, 108f),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Pass
		};
		wrapper.AddChild(card);
		wrapper.AddChild(clickOverlay);
		card.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		clickOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		return wrapper;
	}

	private void RefreshReader(MailEntry mail)
	{
		bool hasMail = mail != null;
		_readerContentWrap.Visible = hasMail;
		_readerEmptyLabel.Visible = !hasMail;
		if (!hasMail) return;

		_readerTitleLabel.Text = mail.Title;
		_readerMetaLabel.Text = $"Người gửi: {mail.Sender}  ·  {mail.DateText}";
		_readerExpiryLabel.Text = $"Còn {mail.ExpiresInDays} ngày";
		_readerBodyLabel.Text = mail.Body;
		if (_readerBodyScroll != null) _readerBodyScroll.ScrollVertical = 0;

		foreach (Node child in _rewardsFlow.GetChildren()) child.QueueFree();
		_rewardsSection.Visible = mail.HasRewards;

		if (mail.HasRewards)
		{
			foreach (var r in mail.Rewards)
			{
				_rewardsFlow.AddChild(BuildRewardTile(r, mail.IsClaimed));
			}
		}

		bool isFriendReq = mail.IsFriendRequest;
		_claimSingleBtn.Visible = !isFriendReq && mail.HasUnclaimedRewards;
		_claimSingleBtn.Disabled = !mail.HasUnclaimedRewards;
		_claimSingleBtn.Text = "Nhận Quà";
		_deleteSingleBtn.Visible = !isFriendReq && !mail.HasUnclaimedRewards;
		_deleteSingleBtn.Disabled = mail.HasUnclaimedRewards;
		if (_acceptFriendBtn != null)
		{
			_acceptFriendBtn.Visible = isFriendReq;
			_acceptFriendBtn.Disabled = _friendReqBusy;
		}
		if (_declineFriendBtn != null)
		{
			_declineFriendBtn.Visible = isFriendReq;
			_declineFriendBtn.Disabled = _friendReqBusy;
		}
	}

	private async Task RefreshFriendMailsFromServerAsync()
	{
		var api = ApiClient.Instance;
		if (api == null || !api.HasSavedSession) return;
		try
		{
			var res = await api.GetFriendsOverviewAsync();
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (!res.Success || res.Data == null) return;
			MailInboxService.SyncPendingFriendRequests(_data, res.Data.IncomingRequests);
			EmitSignal(SignalName.InboxUpdated);
			if (Visible) RefreshAll();
		}
		catch
		{
			// Giữ danh sách thư hiện tại khi mạng gián đoạn
		}
	}

	private async Task RespondSelectedFriendRequestAsync(bool accept)
	{
		if (_friendReqBusy || string.IsNullOrEmpty(_selectedMailId)) return;
		var target = MailInboxService.GetVisibleMails(_data).FirstOrDefault(m => m.Id == _selectedMailId);
		if (target == null || !target.IsFriendRequest) return;

		var api = ApiClient.Instance;
		if (api == null || !api.HasSavedSession) return;

		_friendReqBusy = true;
		if (_acceptFriendBtn != null) _acceptFriendBtn.Disabled = true;
		if (_declineFriendBtn != null) _declineFriendBtn.Disabled = true;

		try
		{
			var res = await api.RespondFriendRequestAsync(target.ActionPlayerId, accept);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (res.Success)
			{
				MailInboxService.RemoveLiveFriendRequest(target.ActionPlayerId);
				_selectedMailId = string.Empty;
				MobileUiHelper.ShowCenterToast(
					this,
					accept ? $"Đã trở thành bạn bè với {target.Sender}!" : $"Đã từ chối lời mời từ {target.Sender}.",
					2.0f);
				EmitSignal(SignalName.InboxUpdated);
				RefreshAll();
			}
			else
			{
				MobileUiHelper.ShowCenterToast(this, string.IsNullOrWhiteSpace(res.Message) ? "Không thể xử lý lúc này!" : res.Message, 2.0f);
			}
		}
		finally
		{
			_friendReqBusy = false;
			if (IsInstanceValid(_acceptFriendBtn)) _acceptFriendBtn.Disabled = false;
			if (IsInstanceValid(_declineFriendBtn)) _declineFriendBtn.Disabled = false;
		}
	}

	private Control BuildRewardTile(MailRewardEntry reward, bool isClaimed)
	{
		var box = new PanelContainer
		{
			CustomMinimumSize = new Vector2(100f, 104f),
			MouseFilter = MouseFilterEnum.Pass
		};
		box.AddThemeStyleboxOverride("panel", MakeFlatStyle(
			isClaimed ? new Color(0.03f, 0.14f, 0.18f, 0.82f) : new Color(0.04f, 0.19f, 0.25f, 0.94f),
			isClaimed ? new Color(0.70f, 0.62f, 0.38f, 0.48f) : new Color(0.92f, 0.76f, 0.36f, 0.86f),
			2, 13, 10, 10, 10, 8));

		var vbox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		vbox.AddThemeConstantOverride("separation", 4);
		box.AddChild(vbox);

		var iconTex = GD.Load<Texture2D>(MailInboxService.GetRewardIconPath(reward.Type));
		vbox.AddChild(new TextureRect
		{
			Texture = iconTex,
			CustomMinimumSize = new Vector2(44f, 44f),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Modulate = isClaimed ? new Color(0.75f, 0.75f, 0.78f, 0.72f) : Colors.White,
			MouseFilter = MouseFilterEnum.Ignore
		});

		var amtLbl = new Label
		{
			Text = reward.Type == "ticket" ? $"x{reward.Amount:N0}" : $"+{reward.Amount:N0}",
			HorizontalAlignment = HorizontalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		amtLbl.AddThemeFontOverride("font", DisplayFont);
		amtLbl.AddThemeFontSizeOverride("font_size", 21);
		amtLbl.AddThemeColorOverride("font_color", isClaimed
			? new Color(0.76f, 0.84f, 0.82f, 0.76f)
			: new Color(1f, 0.94f, 0.56f, 1f));
		amtLbl.AddThemeColorOverride("font_outline_color", new Color(0.14f, 0.08f, 0.02f, 0.9f));
		amtLbl.AddThemeConstantOverride("outline_size", 3);
		vbox.AddChild(amtLbl);

		string itemName = MailInboxService.GetRewardDisplayName(reward.Type);
		string itemDesc = reward.Type switch
		{
			"gold" => "Dùng nâng cấp chỉ số & mua nhân vật, vật phẩm trong Cửa hàng.",
			"rau" => "Tài nguyên quý dùng mua tướng hiếm, vé rương & trao đổi Chợ Phiên.",
			"ticket" => "Dùng mở Rương May Mắn tại mục Sự kiện để rút phần thưởng giá trị.",
			_ => "Phần thưởng sự kiện Clash of Turf."
		};

		Control resultNode = box;
		if (isClaimed && TexCheckOwned != null)
		{
			var holder = new Control
			{
				CustomMinimumSize = new Vector2(100f, 104f),
				MouseFilter = MouseFilterEnum.Pass
			};
			holder.AddChild(box);
			box.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

			var stamp = new TextureRect
			{
				Texture = TexCheckOwned,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			holder.AddChild(stamp);
			stamp.SetAnchorsPreset(LayoutPreset.TopRight);
			stamp.OffsetLeft = -34f;
			stamp.OffsetTop = 6f;
			stamp.OffsetRight = -6f;
			stamp.OffsetBottom = 34f;
			resultNode = holder;
		}

		MobileUiHelper.AttachHoldTooltip(resultNode, $"{itemName} ({amtLbl.Text})", itemDesc);
		return resultNode;
	}

	private void OnClaimSelectedPressed()
	{
		if (string.IsNullOrEmpty(_selectedMailId)) return;
		if (MailInboxService.TryClaimMail(_data, _selectedMailId, out string summary))
		{
			MobileUiHelper.HapticMedium();
			RefreshAll();
			EmitSignal(SignalName.InboxUpdated);
			AudioManager.Instance?.PlaySfx("reward", -10f, 0f);
			EmitSignal(SignalName.RewardClaimed, summary);
		}
	}

	private void OnClaimAllPressed()
	{
		int count = MailInboxService.ClaimAllMails(_data, out string summary);
		if (count > 0)
		{
			MobileUiHelper.HapticMedium();
			RefreshAll();
			EmitSignal(SignalName.InboxUpdated);
			AudioManager.Instance?.PlaySfx("reward", -10f, 0f);
			EmitSignal(SignalName.RewardClaimed, summary);
		}
	}

	private void OnDeleteSelectedPressed()
	{
		if (string.IsNullOrEmpty(_selectedMailId)) return;
		var target = MailInboxService.GetVisibleMails(_data).FirstOrDefault(m => m.Id == _selectedMailId);
		if (target == null || target.HasUnclaimedRewards) return;

		string capturedId = target.Id;
		string titlePreview = string.IsNullOrWhiteSpace(target.Title) ? "thư này" : $"\"{target.Title}\"";
		MobileUiHelper.ShowConfirmDialog(
			this,
			"Xác nhận xóa thư",
			$"Bạn có chắc muốn xóa {titlePreview} không?\nThư đã xóa sẽ không thể khôi phục.",
			"Xóa thư",
			() =>
			{
				if (!IsInstanceValid(this)) return;
				if (MailInboxService.TryDeleteMail(_data, capturedId))
				{
					MobileUiHelper.HapticLight();
					if (_selectedMailId == capturedId) _selectedMailId = string.Empty;
					RefreshAll();
					EmitSignal(SignalName.InboxUpdated);
				}
			},
			"Hủy");
	}

	private void OnMarkAllReadPressed()
	{
		int marked = MailInboxService.MarkAllRead(_data);
		if (marked > 0)
		{
			MobileUiHelper.HapticLight();
			RefreshAll();
			EmitSignal(SignalName.InboxUpdated);
		}
	}

	private void OnDeleteAllReadPressed()
	{
		var allMails = MailInboxService.GetVisibleMails(_data);
		int deletableCount = allMails.Count(m => m.IsRead && !m.HasUnclaimedRewards);
		if (deletableCount <= 0) return;

		int protectedGiftCount = allMails.Count(m => m.HasUnclaimedRewards);
		string confirmMsg = protectedGiftCount > 0
			? $"Bạn có chắc muốn xóa tất cả {deletableCount} thư đã đọc?\n({protectedGiftCount} thư còn quà chưa nhận sẽ được giữ lại.)"
			: $"Bạn có chắc muốn xóa tất cả {deletableCount} thư đã đọc không?\nThư đã xóa sẽ không thể khôi phục.";

		MobileUiHelper.ShowConfirmDialog(
			this,
			"Xác nhận xóa tất cả",
			confirmMsg,
			"Xóa tất cả",
			() =>
			{
				if (!IsInstanceValid(this)) return;
				int removed = MailInboxService.DeleteAllReadMails(_data);
				if (removed > 0)
				{
					MobileUiHelper.HapticLight();
					_selectedMailId = string.Empty;
					RefreshAll();
					EmitSignal(SignalName.InboxUpdated);
				}
			},
			"Hủy");
	}

	private static Button CreateStyledButton(string text, StyleBox normal, StyleBox disabled, float minW, float minH, int fontSize)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = new Vector2(minW, minH),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		btn.AddThemeFontOverride("font", DisplayFont);
		btn.AddThemeFontSizeOverride("font_size", fontSize);
		btn.AddThemeColorOverride("font_color", Colors.White);
		btn.AddThemeColorOverride("font_disabled_color", new Color(0.84f, 0.88f, 0.88f, 0.78f));
		btn.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.14f, 0.10f, 0.92f));
		btn.AddThemeConstantOverride("outline_size", 4);
		btn.AddThemeStyleboxOverride("normal", normal);
		btn.AddThemeStyleboxOverride("hover", normal);
		btn.AddThemeStyleboxOverride("pressed", normal);
		btn.AddThemeStyleboxOverride("disabled", disabled);
		btn.AddThemeStyleboxOverride("focus", normal);
		return btn;
	}

	private static StyleBoxTexture MakeTexStyle(
		Texture2D tex, float tL, float tT, float tR, float tB,
		float cL, float cT, float cR, float cB, Color? mod = null) => new()
	{
		Texture = tex,
		TextureMarginLeft = tL,
		TextureMarginTop = tT,
		TextureMarginRight = tR,
		TextureMarginBottom = tB,
		ContentMarginLeft = cL,
		ContentMarginTop = cT,
		ContentMarginRight = cR,
		ContentMarginBottom = cB,
		ModulateColor = mod ?? Colors.White
	};

	private static StyleBoxFlat MakeFlatStyle(
		Color bg, Color border, int bw, int radius,
		float cL, float cT, float cR, float cB) => new()
	{
		BgColor = bg,
		BorderColor = border,
		BorderWidthLeft = bw,
		BorderWidthTop = bw,
		BorderWidthRight = bw,
		BorderWidthBottom = bw,
		CornerRadiusTopLeft = radius,
		CornerRadiusTopRight = radius,
		CornerRadiusBottomRight = radius,
		CornerRadiusBottomLeft = radius,
		ContentMarginLeft = cL,
		ContentMarginTop = cT,
		ContentMarginRight = cR,
		ContentMarginBottom = cB
	};
}
