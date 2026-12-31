using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Ngăn kéo Chat & Bạn bè theo bố cục sáng ấm (Warm Cream & Slate-Blue, không shadow, không viền vàng):
/// - Cột trái biến đổi mượt giữa Thu gọn (114px) và Mở rộng (396px) khi vuốt ngang hoặc bấm close_message.png.
/// - Thanh scroll ẩn hoàn toàn, hỗ trợ kéo chuột trực tiếp + quán tính ở mọi danh sách (cả chuột & cảm ứng).
/// - Icon góc phải (icon_social_group.png) mở dropdown 3 mục (Bạn bè, Thêm bạn, Lời mời).
/// </summary>
public partial class LobbySocialDrawer : Control
{
	[Signal]
	public delegate void PreviewUpdatedEventHandler();

	[Signal]
	public delegate void JoinRoomCodeRequestedEventHandler(string roomCode);

	private static readonly Regex RxBracketRoomInvite = new(@"\[Phòng\s*#?([A-Za-z0-9]{6})\]\s*(.*)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
	private static readonly Regex RxKeywordRoomInvite = new(@"(?:phòng|phong|mã\s*phòng|ma\s*phong|mã|ma|room)\s*[:#-]?\s*([A-Za-z0-9]{6})\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
	private static readonly Regex RxBareSixDigits = new(@"^\s*(\d{6})\s*$", RegexOptions.Compiled);
	private Button _shareRoomBtn;

	private enum SocialModalMode
	{
		FriendsHub,
		FriendsList,
		RequestsList,
		AddFriend,
		BlockedList
	}

	private enum GestureAxis
	{
		None,
		VerticalScroll,
		HorizontalSwipe,
		RowSwipe
	}

	private enum ThreadKind
	{
		FriendsFeed,
		World,
		Party,
		DirectMessage
	}

	private sealed class ChatEntry
	{
		public string MessageId { get; init; }
		public string SenderId { get; init; }
		public string Sender { get; init; }
		public int SenderAvatarStyleIndex { get; init; } = 0;
		public string Text { get; init; }
		public string StickerId { get; init; }
		public bool IsSelf { get; init; }
		public bool IsSystemNotice { get; init; }
		public bool IsErrorNotice { get; init; }
		public string TimeLabel { get; init; }
	}

	private sealed class ChatThread
	{
		public string Id { get; init; }
		public string ConversationId { get; set; }
		public string Title { get; set; }
		public string Subtitle { get; set; }
		public ThreadKind Kind { get; init; }
		public bool IsFriend => Kind == ThreadKind.DirectMessage;
		public bool CanPin => true;
		public bool CanDelete => Kind == ThreadKind.DirectMessage;
		public bool IsPinned { get; set; }
		public long PinnedOrder { get; set; }
		public bool IsHiddenInInbox { get; set; }
		public bool HistoryLoaded { get; set; }
		public bool IsLoadingHistory { get; set; }
		public string LastPreviewSender { get; set; } = string.Empty;
		public string LastPreviewText { get; set; } = string.Empty;
		public string LastPreviewTime { get; set; } = string.Empty;
		public int UnreadCount { get; set; }
		public string DraftText { get; set; } = string.Empty;
		public List<ChatEntry> Messages { get; } = new();
	}

	private const float StripWidth = 130f;
	private const float ExpandedColWidth = 416f;
	private const float DrawerCollapsedWidth = 992f;
	private const float DrawerExpandedWidth = 1280f;

	private const string FriendsChannelId = "friends_chan";
	private const string WorldThreadId = "world";
	private const string TeamThreadId = "team";

	private static Font OrcishFont => MobileUiHelper.DisplayFont;
	private static Font BodyFont => MobileUiHelper.BodyFont;
	private static readonly Texture2D TexAvatar = GD.Load<Texture2D>("res://assets/sprites/icons/avatar_character.png");
	private static readonly Texture2D TexSocialGroup = GD.Load<Texture2D>("res://assets/sprites/icons/social/icon_social_group.png");
	private static readonly Texture2D TexSocialAdd = GD.Load<Texture2D>("res://assets/sprites/icons/social/icon_social_add.png");
	private static readonly Texture2D TexSocialRequest = GD.Load<Texture2D>("res://assets/sprites/icons/social/icon_social_request.png");
	private static readonly Texture2D TexWorldIcon = GD.Load<Texture2D>("res://assets/sprites/icons/social/chat.png");
	private static readonly Texture2D TexTeamIcon = GD.Load<Texture2D>("res://assets/sprites/icons/role.png");
	private static readonly Texture2D TexChevronLeft = GD.Load<Texture2D>("res://assets/sprites/icons/chevron_left.svg");

	private ColorRect _backdrop;
	private Panel _drawerShell;
	private Button _collapseBtn;

	// Cột trái duy nhất (126px <-> 416px, tự cộng thêm đệm SafeArea bên trong khi có camera đục lỗ)
	private PanelContainer _leftThreadsCol;
	private PanelContainer _inputPanel;
	private StyleBoxFlat _leftColStyle;
	private StyleBoxFlat _inputPanelStyle;
	private float _safeLeftInset = 0f;
	private float _safeBottomInset = 0f;
	private Control _expandedHeader;
	private ScrollContainer _threadsScroll;
	private VBoxContainer _threadsVBox;

	// Khung chat chính
	private Button _toggleStripBtn;
	private TextureRect _toggleStripIcon;
	private Control _totalBadge;
	private Label _totalBadgeLabel;
	private Control _headerAvatarHost;
	private Label _chatHeaderTitle;
	private Button _menuIconBtn;
	private Control _reqBadge;
	private Label _reqBadgeLabel;
	private ScrollContainer _messagesScroll;
	private VBoxContainer _messagesVBox;
	private Control _stickerTrayPanel;
	private HBoxContainer _packTabsHBox;
	private Button _closeStickerTrayBtn;
	private ScrollContainer _stickerScroll;
	private GridContainer _stickerGrid;
	private LineEdit _chatInput;
	private TextureButton _emojiBtn;
	private Button _sendBtn;

	// Dropdown 3 mục góc phải
	private Control _dropdownBackdrop;
	private Control _menuDropdown;
	private Button _btnMenuFriends;
	private Button _btnMenuAddFriend;
	private Button _btnMenuRequests;

	// Popup Bạn Bè / Thêm Bạn / Lời Mời
	private Control _socialModal;
	private Control _socialModalBackdrop;
	private Control _socialDialogBox;
	private Button _backModalBtn;
	private Label _modalTitleLabel;
	private Button _closeModalBtn;
	private Control _searchRow;
	private LineEdit _searchInput;
	private Button _searchBtn;
	private ScrollContainer _modalContentScroll;
	private VBoxContainer _modalContentVBox;

	// Confirm xóa bạn
	private Control _confirmDeleteOverlay;
	private Label _confirmDeleteLabel;
	private Button _cancelDeleteBtn;
	private Button _confirmDeleteBtn;

	// Popup Báo cáo vi phạm chat (UGC Safety / Google Play)
	private Control _reportOverlay;
	private Label _reportTargetLabel;
	private Label _reportExcerptLabel;
	private Label _reportStatusLabel;
	private Button _reportSubmitBtn;
	private Button _reportBlockBtn;
	private Button _reportCancelBtn;
	private readonly Dictionary<string, Button> _reportReasonBtns = new();
	private string _selectedReportReason = "profanity";
	private string _pendingReportTargetId;
	private string _pendingReportTargetName;
	private string _pendingReportMessageId;
	private string _pendingReportChannel = "world";
	private bool _isSubmittingReport = false;

	private readonly List<FriendMeta> _friends = new();
	private readonly List<FriendMeta> _requests = new();
	private readonly List<FriendMeta> _blockedPlayers = new();
	private readonly List<FriendMeta> _serverSearchResults = new();
	private readonly HashSet<string> _outgoingRequestIds = new();
	private bool _isFriendsApiBusy = false;
	private bool _isSendingChatMessage = false;
	private bool _isSearchingOnline = false;
	private string _activeTeamRoomCode = string.Empty;
	private string _onlineSearchStatus = string.Empty;
	private readonly Dictionary<string, ChatThread> _threads = new();
	private readonly List<string> _threadOrder = new();
	private readonly List<(string ChannelTag, string Sender, string Text)> _recentFeed = new();
	private readonly Dictionary<string, Texture2D> _stickerTextures = new();
	private readonly Dictionary<string, (Control Holder, Control Card, float RevealWidth)> _rowWidgets = new();
	private Texture2D _texThreadPin;
	private Texture2D _texThreadDelete;

	private bool _isListExpanded = false;
	private bool _isInParty = true;
	private string _activeThreadId = FriendsChannelId;
	private SocialModalMode _modalMode = SocialModalMode.FriendsHub;
	private string _pendingDeleteTargetId;
	private bool _pendingDeleteIsConversation = false;
	private bool _isStickerTrayOpen = false;
	private bool _stickerTrayBuilt = false;
	private int _activeStickerTabIndex = 0;
	private string _swipedThreadId;
	private string _dragRowThreadId;
	private float _dragRowStartOffset = 0f;
	private float _dragRowCurrentOffset = 0f;
	private long _pinCounter = 0;

	// Drag-to-scroll & swipe state
	private bool _pointerDown = false;
	private Vector2 _dragStartPos;
	private Vector2 _lastDragPos;
	private GestureAxis _gestureAxis = GestureAxis.None;
	private ScrollContainer _dragScrollTarget;
	private float _dragAccumDy = 0f;
	private float _scrollVelocity = 0f;
	private ScrollContainer _inertiaScroll;
	private ScrollContainer _overscrollTarget;
	private float _rawOverscrollPull = 0f;
	private float _overscrollOffsetY = 0f;
	private float _overscrollSpringVelY = 0f;
	private bool _isOverscrollSpringing = false;
	private bool _hasAppliedOverscrollPos = false;
	private bool _suppressClickAfterDrag = false;
	private bool _stickerTrayTapOutsideCandidate = false;
	private int _pendingScrollBottomFrames = 0;

	private Tween _slideTween;
	private Tween _expandTween;
	private Tween _modalTween;
	private Tween _rowSwipeTween;

	private StyleBoxFlat _tileActiveCream;
	private StyleBoxFlat _tileInactivePlum;
	private StyleBoxFlat _bubbleOtherLight;
	private StyleBoxFlat _bubbleSelfTeal;
	private StyleBoxFlat _modalRowCardCream;
	private StyleBoxFlat _stickerTabActiveStyle;
	private StyleBoxFlat _stickerTabIdleStyle;
	private StyleBoxFlat _stickerTileStyle;
	private StyleBoxFlat _quickChatBtnStyle;
	private StyleBoxFlat _btnBlue;
	private StyleBoxFlat _btnGreen;
	private StyleBoxFlat _btnRed;
	private StyleBoxFlat _btnMuted;
	private StyleBoxFlat _avatarFrame;
	private StyleBoxFlat _badgeStyle;

	public override void _Ready()
	{
		_backdrop = GetNodeOrNull<ColorRect>("Backdrop");
		_drawerShell = GetNodeOrNull<Panel>("DrawerShell");
		_collapseBtn = GetNodeOrNull<Button>("DrawerShell/CollapseBtn");

		_leftThreadsCol = GetNodeOrNull<PanelContainer>("DrawerShell/BodyHBox/LeftThreadsCol");
		_inputPanel = GetNodeOrNull<PanelContainer>("DrawerShell/BodyHBox/ChatPanel/InputPanel");
		if (_leftThreadsCol?.GetThemeStylebox("panel") is StyleBoxFlat origLeftStyle)
		{
			_leftColStyle = (StyleBoxFlat)origLeftStyle.Duplicate();
			_leftThreadsCol.AddThemeStyleboxOverride("panel", _leftColStyle);
		}
		if (_inputPanel?.GetThemeStylebox("panel") is StyleBoxFlat origInputStyle)
		{
			_inputPanelStyle = (StyleBoxFlat)origInputStyle.Duplicate();
			_inputPanel.AddThemeStyleboxOverride("panel", _inputPanelStyle);
		}
		_expandedHeader = GetNodeOrNull<Control>("DrawerShell/BodyHBox/LeftThreadsCol/VBox/ExpandedHeader");
		_threadsScroll = GetNodeOrNull<ScrollContainer>("DrawerShell/BodyHBox/LeftThreadsCol/VBox/ThreadsScroll");
		_threadsVBox = GetNodeOrNull<VBoxContainer>("DrawerShell/BodyHBox/LeftThreadsCol/VBox/ThreadsScroll/ThreadsVBox");

		_toggleStripBtn = GetNodeOrNull<Button>("DrawerShell/BodyHBox/ChatPanel/HeaderPanel/HBox/ToggleStripWrap/ToggleStripBtn");
		_toggleStripIcon = GetNodeOrNull<TextureRect>("DrawerShell/BodyHBox/ChatPanel/HeaderPanel/HBox/ToggleStripWrap/ToggleStripBtn/Icon");
		_totalBadge = GetNodeOrNull<Control>("DrawerShell/BodyHBox/ChatPanel/HeaderPanel/HBox/ToggleStripWrap/TotalBadge");
		_totalBadgeLabel = GetNodeOrNull<Label>("DrawerShell/BodyHBox/ChatPanel/HeaderPanel/HBox/ToggleStripWrap/TotalBadge/CountLabel");
		_headerAvatarHost = GetNodeOrNull<Control>("DrawerShell/BodyHBox/ChatPanel/HeaderPanel/HBox/HeaderAvatarHost");
		_chatHeaderTitle = GetNodeOrNull<Label>("DrawerShell/BodyHBox/ChatPanel/HeaderPanel/HBox/HeaderTitle");
		_menuIconBtn = GetNodeOrNull<Button>("DrawerShell/BodyHBox/ChatPanel/HeaderPanel/HBox/MenuBtnWrap/MenuIconBtn");
		_reqBadge = GetNodeOrNull<Control>("DrawerShell/BodyHBox/ChatPanel/HeaderPanel/HBox/MenuBtnWrap/ReqBadge");
		_reqBadgeLabel = GetNodeOrNull<Label>("DrawerShell/BodyHBox/ChatPanel/HeaderPanel/HBox/MenuBtnWrap/ReqBadge/CountLabel");

		_messagesScroll = GetNodeOrNull<ScrollContainer>("DrawerShell/BodyHBox/ChatPanel/MessagesArea/MessagesScroll");
		_messagesVBox = GetNodeOrNull<VBoxContainer>("DrawerShell/BodyHBox/ChatPanel/MessagesArea/MessagesScroll/MessagesVBox");
		_stickerTrayPanel = GetNodeOrNull<Control>("DrawerShell/BodyHBox/ChatPanel/StickerTrayPanel");
		_packTabsHBox = GetNodeOrNull<HBoxContainer>("DrawerShell/BodyHBox/ChatPanel/StickerTrayPanel/Margin/VBox/HeaderRow/PackTabsHBox");
		_closeStickerTrayBtn = GetNodeOrNull<Button>("DrawerShell/BodyHBox/ChatPanel/StickerTrayPanel/Margin/VBox/HeaderRow/CloseTrayBtn");
		_stickerScroll = GetNodeOrNull<ScrollContainer>("DrawerShell/BodyHBox/ChatPanel/StickerTrayPanel/Margin/VBox/StickerScroll");
		_stickerGrid = GetNodeOrNull<GridContainer>("DrawerShell/BodyHBox/ChatPanel/StickerTrayPanel/Margin/VBox/StickerScroll/StickerGrid");
		_chatInput = GetNodeOrNull<LineEdit>("DrawerShell/BodyHBox/ChatPanel/InputPanel/HBox/ChatInput");
		_emojiBtn = GetNodeOrNull<TextureButton>("DrawerShell/BodyHBox/ChatPanel/InputPanel/HBox/EmojiBtn");
		_sendBtn = GetNodeOrNull<Button>("DrawerShell/BodyHBox/ChatPanel/InputPanel/HBox/SendBtn");
		BuildShareRoomQuickButton();

		_dropdownBackdrop = GetNodeOrNull<Control>("DrawerShell/MenuDropdownBackdrop");
		_menuDropdown = GetNodeOrNull<Control>("DrawerShell/MenuDropdown");
		_btnMenuFriends = GetNodeOrNull<Button>("DrawerShell/MenuDropdown/VBox/BtnMenuFriends");
		_btnMenuAddFriend = GetNodeOrNull<Button>("DrawerShell/MenuDropdown/VBox/BtnMenuAddFriend");
		_btnMenuRequests = GetNodeOrNull<Button>("DrawerShell/MenuDropdown/VBox/BtnMenuRequests");

		_socialModal = GetNodeOrNull<Control>("SocialModal");
		_socialModalBackdrop = GetNodeOrNull<Control>("SocialModal/Backdrop");
		_socialDialogBox = GetNodeOrNull<Control>("SocialModal/Center/DialogBox");
		_backModalBtn = GetNodeOrNull<Button>("SocialModal/Center/DialogBox/VBox/HeaderPanel/HBox/BackModalBtn");
		_modalTitleLabel = GetNodeOrNull<Label>("SocialModal/Center/DialogBox/VBox/HeaderPanel/HBox/TitleLabel");
		_closeModalBtn = GetNodeOrNull<Button>("SocialModal/Center/DialogBox/VBox/HeaderPanel/HBox/CloseModalBtn");
		_searchRow = GetNodeOrNull<Control>("SocialModal/Center/DialogBox/VBox/BodyMargin/BodyVBox/SearchRow");
		_searchInput = GetNodeOrNull<LineEdit>("SocialModal/Center/DialogBox/VBox/BodyMargin/BodyVBox/SearchRow/SearchInput");
		_searchBtn = GetNodeOrNull<Button>("SocialModal/Center/DialogBox/VBox/BodyMargin/BodyVBox/SearchRow/SearchBtn");
		_modalContentScroll = GetNodeOrNull<ScrollContainer>("SocialModal/Center/DialogBox/VBox/BodyMargin/BodyVBox/ContentScroll");
		_modalContentVBox = GetNodeOrNull<VBoxContainer>("SocialModal/Center/DialogBox/VBox/BodyMargin/BodyVBox/ContentScroll/ContentVBox");

		_confirmDeleteOverlay = GetNodeOrNull<Control>("ConfirmDeleteOverlay");
		_confirmDeleteLabel = GetNodeOrNull<Label>("ConfirmDeleteOverlay/Center/ConfirmBox/Margin/VBox/MsgLabel");
		_cancelDeleteBtn = GetNodeOrNull<Button>("ConfirmDeleteOverlay/Center/ConfirmBox/Margin/VBox/BtnsHBox/CancelBtn");
		_confirmDeleteBtn = GetNodeOrNull<Button>("ConfirmDeleteOverlay/Center/ConfirmBox/Margin/VBox/BtnsHBox/ConfirmBtn");

		InitStyles();
		InitSampleData();

		HideScrollbar(_threadsScroll);
		HideScrollbar(_messagesScroll);
		HideScrollbar(_stickerScroll);
		HideScrollbar(_modalContentScroll);

		var msgVBar = _messagesScroll?.GetVScrollBar();
		if (msgVBar != null) msgVBar.Changed += OnMessagesScrollBarChanged;

		WireSignals();
		BuildReportAbuseOverlay();

		if (_dropdownBackdrop != null) _dropdownBackdrop.Visible = false;
		if (_menuDropdown != null) _menuDropdown.Visible = false;
		if (_stickerTrayPanel != null) _stickerTrayPanel.Visible = false;
		if (_socialModal != null) _socialModal.Visible = false;
		if (_confirmDeleteOverlay != null) _confirmDeleteOverlay.Visible = false;
		Visible = false;

		UIButtonHelper.AttachToAllButtons(this);
		MobileUiHelper.AttachKeyboardAvoidance(_drawerShell, _chatInput);
		MobileUiHelper.AttachKeyboardAvoidance(_socialDialogBox, _searchInput);
		MobileUiHelper.WatchSafeArea(this, ApplyDrawerSafeMargins);
		ApplyDrawerSafeMargins();
		RefreshAllDrawerUI();

		if (IsOnlineFriendsMode())
		{
			if (RealtimeMatchClient.Instance != null)
			{
				RealtimeMatchClient.Instance.ChatMessageReceived += OnRealtimeChatMessageReceived;
				RealtimeMatchClient.Instance.WorldChatMessageReceived += OnRealtimeWorldChatMessageReceived;
				RealtimeMatchClient.Instance.TeamChatMessageReceived += OnRealtimeTeamChatMessageReceived;
				RealtimeMatchClient.Instance.CustomRoomUpdated += OnRealtimeCustomRoomUpdated;
				RealtimeMatchClient.Instance.CustomRoomLeft += OnRealtimeCustomRoomLeft;

				if (RealtimeMatchClient.Instance.ActiveCustomRoom != null)
				{
					OnRealtimeCustomRoomUpdated(RealtimeMatchClient.Instance.ActiveCustomRoom);
				}
			}
			_ = RefreshServerFriendsAndChatsAsync();
		}
	}

	private static bool IsOnlineFriendsMode()
	{
		return (PlayerDataManager.Instance?.IsOnlineSession ?? false) && ApiClient.Instance != null;
	}

	public override void _ExitTree()
	{
		if (RealtimeMatchClient.Instance != null)
		{
			RealtimeMatchClient.Instance.ChatMessageReceived -= OnRealtimeChatMessageReceived;
			RealtimeMatchClient.Instance.WorldChatMessageReceived -= OnRealtimeWorldChatMessageReceived;
			RealtimeMatchClient.Instance.TeamChatMessageReceived -= OnRealtimeTeamChatMessageReceived;
			RealtimeMatchClient.Instance.CustomRoomUpdated -= OnRealtimeCustomRoomUpdated;
			RealtimeMatchClient.Instance.CustomRoomLeft -= OnRealtimeCustomRoomLeft;
		}
		_slideTween?.Kill();
		_expandTween?.Kill();
		_modalTween?.Kill();
		_rowSwipeTween?.Kill();
	}

	public override void _Process(double delta)
	{
		if (_pendingScrollBottomFrames > 0)
		{
			ScrollMessagesToBottom();
			_pendingScrollBottomFrames--;
		}

		float dt = Mathf.Min(0.05f, (float)delta);

		if (!_pointerDown && !_isOverscrollSpringing && _inertiaScroll != null && Mathf.Abs(_scrollVelocity) > 12f)
		{
			var inertiaContent = GetScrollContent(_inertiaScroll);
			float maxScroll = inertiaContent != null ? Mathf.Max(0f, inertiaContent.Size.Y - _inertiaScroll.Size.Y) : 0f;
			if (maxScroll <= 1f)
			{
				_scrollVelocity = 0f;
				_inertiaScroll = null;
			}
			else
			{
				float nextScroll = _inertiaScroll.ScrollVertical + _scrollVelocity * dt;
				if (nextScroll < 0f)
				{
					_inertiaScroll.ScrollVertical = 0;
					TriggerEdgeBounce(_inertiaScroll, Mathf.Clamp(Mathf.Abs(_scrollVelocity) * 0.022f, 10f, 40f));
					_scrollVelocity = 0f;
					_inertiaScroll = null;
				}
				else if (nextScroll > maxScroll)
				{
					_inertiaScroll.ScrollVertical = Mathf.RoundToInt(maxScroll);
					TriggerEdgeBounce(_inertiaScroll, -Mathf.Clamp(Mathf.Abs(_scrollVelocity) * 0.022f, 10f, 40f));
					_scrollVelocity = 0f;
					_inertiaScroll = null;
				}
				else
				{
					int step = Mathf.RoundToInt(_scrollVelocity * dt);
					if (step != 0)
					{
						_inertiaScroll.ScrollVertical += step;
					}
					_scrollVelocity = Mathf.Lerp(_scrollVelocity, 0f, Mathf.Min(1f, dt * 8.5f));
					if (Mathf.Abs(_scrollVelocity) <= 12f)
					{
						_scrollVelocity = 0f;
						_inertiaScroll = null;
					}
				}
			}
		}

		UpdateChatOverscroll(dt);
	}

	public override void _Input(InputEvent @event)
	{
		if (!Visible || (_confirmDeleteOverlay != null && _confirmDeleteOverlay.Visible))
		{
			if (_pointerDown || _gestureAxis != GestureAxis.None) ResetDragGesture();
			return;
		}

		if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
		{
			if (_isStickerTrayOpen && (_socialModal == null || !_socialModal.Visible))
			{
				SetStickerTrayOpen(false);
				GetViewport()?.SetInputAsHandled();
				return;
			}
		}

		if (@event is InputEventMouseButton wheel && wheel.Pressed && wheel.ButtonIndex == MouseButton.WheelUp)
		{
			_pendingScrollBottomFrames = 0;
		}

		// Dùng sự kiện chuột trái làm nguồn thống nhất cho kéo cuộn & vuốt ngang (tránh đụng với emulate_touch_from_mouse)
		if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
		{
			if (mb.Pressed)
			{
				_scrollVelocity = 0f;
				_inertiaScroll = null;
				_dragStartPos = mb.Position;
				_lastDragPos = mb.Position;
				_gestureAxis = GestureAxis.None;
				_dragAccumDy = 0f;
				_dragScrollTarget = FindScrollAtPosition(mb.Position);

				if (HandleExpandedRowPointerDown(mb.Position))
				{
					ResetDragGesture();
					return;
				}
				bool insideTray = _isStickerTrayOpen && _stickerTrayPanel != null && _stickerTrayPanel.GetGlobalRect().HasPoint(mb.Position);
				bool onEmojiBtn = _emojiBtn != null && _emojiBtn.GetGlobalRect().HasPoint(mb.Position);
				bool modalClosed = _socialModal == null || !_socialModal.Visible;
				bool menuClosed = _menuDropdown == null || !_menuDropdown.Visible;
				_stickerTrayTapOutsideCandidate = _isStickerTrayOpen && modalClosed && menuClosed && !insideTray && !onEmojiBtn
					&& _drawerShell != null && _drawerShell.GetGlobalRect().HasPoint(mb.Position);

				_pointerDown = _dragScrollTarget != null || !string.IsNullOrEmpty(_dragRowThreadId) || CanStartHorizontalSwipe(mb.Position) || insideTray;
			}
			else if (_pointerDown || _stickerTrayTapOutsideCandidate)
			{
				if (_gestureAxis == GestureAxis.RowSwipe)
				{
					FinishRowSwipe();
					_suppressClickAfterDrag = true;
					CallDeferred(MethodName.ResetDragClickSuppression);
				}
				else if (_gestureAxis == GestureAxis.VerticalScroll || _gestureAxis == GestureAxis.HorizontalSwipe)
				{
					ReleaseOverscrollSpring();
					_suppressClickAfterDrag = true;
					CallDeferred(MethodName.ResetDragClickSuppression);
				}
				else if (_stickerTrayTapOutsideCandidate && _isStickerTrayOpen && _dragStartPos.DistanceTo(mb.Position) <= 12f)
				{
					SetStickerTrayOpen(false);
				}
				else
				{
					ReleaseOverscrollSpring();
				}
				ResetDragGesture();
			}
		}
		else if (_pointerDown && @event is InputEventMouseMotion mm)
		{
			// Nếu chuột trái thực tế đã nhả (ví dụ nhả ngoài cửa sổ hoặc sau khi đóng popup/backdrop), hủy ngay trạng thái kéo để hover không tự cuộn
			if ((mm.ButtonMask & MouseButtonMask.Left) == 0)
			{
				if (_gestureAxis == GestureAxis.RowSwipe) FinishRowSwipe();
				ReleaseOverscrollSpring();
				ResetDragGesture();
				return;
			}

			Vector2 totalDelta = mm.Position - _dragStartPos;
			float stepDy = mm.Position.Y - _lastDragPos.Y;
			_lastDragPos = mm.Position;

			if (_gestureAxis == GestureAxis.None)
			{
				if (!string.IsNullOrEmpty(_dragRowThreadId) && _rowWidgets.TryGetValue(_dragRowThreadId, out var dr) &&
					Mathf.Abs(totalDelta.X) > 12f && Mathf.Abs(totalDelta.X) > Mathf.Abs(totalDelta.Y) * 1.25f)
				{
					bool canDragRight = totalDelta.X > 0f && _dragRowStartOffset < dr.RevealWidth - 1f;
					bool canDragLeft = totalDelta.X < 0f && _dragRowStartOffset > 1f;
					if (canDragRight || canDragLeft)
					{
						_gestureAxis = GestureAxis.RowSwipe;
						_rowSwipeTween?.Kill();
					}
				}

				if (_gestureAxis == GestureAxis.None && CanStartHorizontalSwipe(_dragStartPos) && Mathf.Abs(totalDelta.X) > 48f && Mathf.Abs(totalDelta.X) > Mathf.Abs(totalDelta.Y) * 1.5f)
				{
					_gestureAxis = GestureAxis.HorizontalSwipe;
					_pointerDown = false;
					if (totalDelta.X > 0 && !_isListExpanded) SetListExpanded(true);
					else if (totalDelta.X < 0 && _isListExpanded) SetListExpanded(false);
					GetViewport()?.SetInputAsHandled();
					return;
				}
				if (_gestureAxis == GestureAxis.None && _dragScrollTarget == null && _isStickerTrayOpen && _stickerTrayPanel != null
					&& _stickerTrayPanel.GetGlobalRect().HasPoint(_dragStartPos) && totalDelta.Y > 36f && Mathf.Abs(totalDelta.Y) > Mathf.Abs(totalDelta.X) * 1.25f)
				{
					SetStickerTrayOpen(false);
					ResetDragGesture();
					GetViewport()?.SetInputAsHandled();
					return;
				}
				if (_gestureAxis == GestureAxis.None && _dragScrollTarget != null && Mathf.Abs(totalDelta.Y) > 10f && Mathf.Abs(totalDelta.Y) >= Mathf.Abs(totalDelta.X))
				{
					if (_dragScrollTarget == _threadsScroll && !string.IsNullOrEmpty(_swipedThreadId))
					{
						SnapRowSwipe(_swipedThreadId, 0f, clearSwiped: true);
					}
					_gestureAxis = GestureAxis.VerticalScroll;
					_inertiaScroll = _dragScrollTarget;
					if (_dragScrollTarget == _messagesScroll) _pendingScrollBottomFrames = 0;
				}
			}

			if (_gestureAxis == GestureAxis.RowSwipe && !string.IsNullOrEmpty(_dragRowThreadId) && _rowWidgets.TryGetValue(_dragRowThreadId, out var activeRow))
			{
				float next = Mathf.Clamp(_dragRowStartOffset + totalDelta.X, 0f, activeRow.RevealWidth);
				ApplyRowCardOffset(_dragRowThreadId, next);
				GetViewport()?.SetInputAsHandled();
			}
			else if (_gestureAxis == GestureAxis.VerticalScroll && _dragScrollTarget != null)
			{
				MobileUiHelper.MarkScrollDraggedNow();
				var content = GetScrollContent(_dragScrollTarget);
				float maxScroll = content != null ? Mathf.Max(0f, content.Size.Y - _dragScrollTarget.Size.Y) : 0f;
				bool atTop = _dragScrollTarget.ScrollVertical <= 0;
				bool atBottom = _dragScrollTarget.ScrollVertical >= Mathf.FloorToInt(maxScroll);
				bool alreadyOver = _overscrollTarget == _dragScrollTarget && Mathf.Abs(_rawOverscrollPull) > 0.5f;

				if (content != null && (alreadyOver || (atTop && stepDy > 0f) || (atBottom && stepDy < 0f)))
				{
					if (_overscrollTarget != _dragScrollTarget)
					{
						ResetOverscrollImmediate();
						_overscrollTarget = _dragScrollTarget;
					}
					_isOverscrollSpringing = false;
					_overscrollSpringVelY = 0f;

					float prevRaw = _rawOverscrollPull;
					_rawOverscrollPull += stepDy;

					if (maxScroll > 1f && ((prevRaw > 0f && _rawOverscrollPull < 0f) || (prevRaw < 0f && _rawOverscrollPull > 0f)))
					{
						float leftover = _rawOverscrollPull;
						_rawOverscrollPull = 0f;
						_overscrollOffsetY = 0f;
						_dragScrollTarget.ScrollVertical = Mathf.Clamp(_dragScrollTarget.ScrollVertical - Mathf.RoundToInt(leftover), 0, Mathf.RoundToInt(maxScroll));
					}
					else
					{
						const float maxPull = 86f;
						const float resistance = 190f;
						float absPull = Mathf.Abs(_rawOverscrollPull);
						_overscrollOffsetY = Mathf.Sign(_rawOverscrollPull) * maxPull * (1f - 1f / (1f + absPull / resistance));
					}
					_scrollVelocity = 0f;
				}
				else
				{
					_dragAccumDy -= stepDy;
					int pixels = Mathf.RoundToInt(_dragAccumDy);
					if (pixels != 0)
					{
						_dragScrollTarget.ScrollVertical += pixels;
						_dragAccumDy -= pixels;
					}
					_scrollVelocity = -stepDy * 52f;
				}
				GetViewport()?.SetInputAsHandled();
			}
		}
		else if (@event is InputEventScreenDrag sd)
		{
			// Trên PC (emulate_touch_from_mouse=true), chuột kéo đồng thời phát ScreenDrag; chặn để ScrollContainer không cuộn đè lên
			if (_gestureAxis != GestureAxis.None)
			{
				GetViewport()?.SetInputAsHandled();
			}
		}
	}

	private bool HandleExpandedRowPointerDown(Vector2 globalPos)
	{
		_dragRowThreadId = null;
		_dragRowStartOffset = 0f;
		_dragRowCurrentOffset = 0f;

		if (!_isListExpanded || (_socialModal != null && _socialModal.Visible) || _threadsScroll == null || !_threadsScroll.IsVisibleInTree() || !_threadsScroll.GetGlobalRect().HasPoint(globalPos))
		{
			if (!string.IsNullOrEmpty(_swipedThreadId))
			{
				SnapRowSwipe(_swipedThreadId, 0f, clearSwiped: true);
			}
			return false;
		}

		foreach (var kv in _rowWidgets)
		{
			var rw = kv.Value;
			if (!IsInstanceValid(rw.Holder) || !rw.Holder.IsVisibleInTree()) continue;
			if (!rw.Holder.GetGlobalRect().HasPoint(globalPos)) continue;

			// Nếu bấm trúng vùng khay Ghim/Xóa đang lộ ra bên trái card thì nhường cho Button xử lý
			if (_swipedThreadId == kv.Key && IsInstanceValid(rw.Card) && globalPos.X < rw.Card.GetGlobalRect().Position.X)
			{
				return true;
			}

			if (!string.IsNullOrEmpty(_swipedThreadId) && _swipedThreadId != kv.Key)
			{
				SnapRowSwipe(_swipedThreadId, 0f, clearSwiped: true);
			}

			if (rw.RevealWidth > 0f && IsInstanceValid(rw.Card))
			{
				_dragRowThreadId = kv.Key;
				_dragRowStartOffset = rw.Card.OffsetLeft;
				_dragRowCurrentOffset = _dragRowStartOffset;
			}
			return false;
		}

		if (!string.IsNullOrEmpty(_swipedThreadId))
		{
			SnapRowSwipe(_swipedThreadId, 0f, clearSwiped: true);
		}
		return false;
	}

	private void FinishRowSwipe()
	{
		if (string.IsNullOrEmpty(_dragRowThreadId) || !_rowWidgets.TryGetValue(_dragRowThreadId, out var rw)) return;
		bool shouldOpen = _dragRowCurrentOffset >= rw.RevealWidth * 0.42f;
		SnapRowSwipe(_dragRowThreadId, shouldOpen ? rw.RevealWidth : 0f, clearSwiped: !shouldOpen);
	}

	private void SnapRowSwipe(string threadId, float targetOffset, bool clearSwiped)
	{
		_swipedThreadId = clearSwiped ? null : threadId;
		if (string.IsNullOrEmpty(threadId) || !_rowWidgets.TryGetValue(threadId, out var rw) || !IsInstanceValid(rw.Card)) return;

		_rowSwipeTween?.Kill();
		_rowSwipeTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		_rowSwipeTween.TweenProperty(rw.Card, "offset_left", targetOffset, 0.16f);
		_rowSwipeTween.TweenProperty(rw.Card, "offset_right", targetOffset, 0.16f);
	}

	private void ApplyRowCardOffset(string threadId, float offset)
	{
		if (string.IsNullOrEmpty(threadId) || !_rowWidgets.TryGetValue(threadId, out var rw) || !IsInstanceValid(rw.Card)) return;
		_dragRowCurrentOffset = offset;
		rw.Card.OffsetLeft = offset;
		rw.Card.OffsetRight = offset;
	}

	private bool CanStartHorizontalSwipe(Vector2 globalPos)
	{
		if (_socialModal != null && _socialModal.Visible) return false;
		if (_drawerShell == null || !_drawerShell.GetGlobalRect().HasPoint(globalPos)) return false;
		if (_isListExpanded && _threadsScroll != null && _threadsScroll.IsVisibleInTree() && _threadsScroll.GetGlobalRect().HasPoint(globalPos)) return false;
		bool insideTray = _isStickerTrayOpen && _stickerTrayPanel != null && _stickerTrayPanel.GetGlobalRect().HasPoint(globalPos);
		return !insideTray;
	}

	private void ResetDragGesture()
	{
		_pointerDown = false;
		_stickerTrayTapOutsideCandidate = false;
		_gestureAxis = GestureAxis.None;
		_dragScrollTarget = null;
		_dragAccumDy = 0f;
		_dragRowThreadId = null;
		_dragRowStartOffset = 0f;
		_dragRowCurrentOffset = 0f;
	}

	private void ResetDragClickSuppression()
	{
		_suppressClickAfterDrag = false;
	}

	private static Control GetScrollContent(ScrollContainer scroll)
	{
		if (scroll == null || !IsInstanceValid(scroll)) return null;
		foreach (Node child in scroll.GetChildren())
		{
			if (child is Control ctrl && ctrl is not ScrollBar)
			{
				return ctrl;
			}
		}
		return null;
	}

	private void TriggerEdgeBounce(ScrollContainer scroll, float initialOffsetY)
	{
		if (_overscrollTarget != scroll)
		{
			ResetOverscrollImmediate();
			_overscrollTarget = scroll;
		}
		_rawOverscrollPull = 0f;
		_overscrollOffsetY = initialOffsetY;
		_overscrollSpringVelY = 0f;
		_isOverscrollSpringing = true;
	}

	private void ReleaseOverscrollSpring()
	{
		if (_overscrollTarget == null) return;
		if (Mathf.Abs(_overscrollOffsetY) > 0.5f)
		{
			if (Mathf.Abs(_overscrollOffsetY) > 54f)
			{
				MobileUiHelper.HapticLight();
			}
			_isOverscrollSpringing = true;
			_overscrollSpringVelY = 0f;
			_rawOverscrollPull = 0f;
			_scrollVelocity = 0f;
			_inertiaScroll = null;
		}
		else
		{
			ResetOverscrollImmediate();
		}
	}

	private void ResetOverscrollImmediate()
	{
		if (_hasAppliedOverscrollPos && IsInstanceValid(_overscrollTarget))
		{
			var content = GetScrollContent(_overscrollTarget);
			if (content != null && IsInstanceValid(content))
			{
				content.Position = new Vector2(content.Position.X, -_overscrollTarget.ScrollVertical);
			}
		}
		_overscrollTarget = null;
		_rawOverscrollPull = 0f;
		_overscrollOffsetY = 0f;
		_overscrollSpringVelY = 0f;
		_isOverscrollSpringing = false;
		_hasAppliedOverscrollPos = false;
	}

	private void UpdateChatOverscroll(float dt)
	{
		if (_overscrollTarget == null) return;
		if (!IsInstanceValid(_overscrollTarget) || !_overscrollTarget.IsVisibleInTree())
		{
			ResetOverscrollImmediate();
			return;
		}

		var content = GetScrollContent(_overscrollTarget);
		if (content == null || !IsInstanceValid(content))
		{
			ResetOverscrollImmediate();
			return;
		}

		if (_isOverscrollSpringing)
		{
			const float stiffness = 210f;
			const float damping = 26f;
			float accel = -stiffness * _overscrollOffsetY - damping * _overscrollSpringVelY;
			_overscrollSpringVelY += accel * dt;
			_overscrollOffsetY += _overscrollSpringVelY * dt;

			if (Mathf.Abs(_overscrollOffsetY) < 0.35f && Mathf.Abs(_overscrollSpringVelY) < 2.5f)
			{
				content.Position = new Vector2(content.Position.X, -_overscrollTarget.ScrollVertical);
				ResetOverscrollImmediate();
				return;
			}
		}

		if (Mathf.Abs(_overscrollOffsetY) > 0.05f)
		{
			content.Position = new Vector2(content.Position.X, -_overscrollTarget.ScrollVertical + _overscrollOffsetY);
			_hasAppliedOverscrollPos = true;
		}
		else if (_hasAppliedOverscrollPos)
		{
			content.Position = new Vector2(content.Position.X, -_overscrollTarget.ScrollVertical);
			_hasAppliedOverscrollPos = false;
		}
	}

	private ScrollContainer FindScrollAtPosition(Vector2 globalPos)
	{
		if (_socialModal != null && _socialModal.Visible)
		{
			if (_modalContentScroll != null && _modalContentScroll.IsVisibleInTree() && _modalContentScroll.GetGlobalRect().HasPoint(globalPos))
				return _modalContentScroll;
			return null;
		}

		if (_threadsScroll != null && _threadsScroll.IsVisibleInTree() && _threadsScroll.GetGlobalRect().HasPoint(globalPos))
			return _threadsScroll;
		if (_stickerScroll != null && _stickerScroll.IsVisibleInTree() && _stickerScroll.GetGlobalRect().HasPoint(globalPos))
			return _stickerScroll;
		if (_messagesScroll != null && _messagesScroll.IsVisibleInTree() && _messagesScroll.GetGlobalRect().HasPoint(globalPos))
			return _messagesScroll;
		return null;
	}

	private void InitStyles()
	{
		_tileActiveCream = MakeBox(new Color(0.96f, 0.93f, 0.84f, 1f), Colors.Transparent, 0, 10, 10, 10, 10);
		_tileInactivePlum = MakeBox(new Color(0.08f, 0.32f, 0.32f, 0.94f), Colors.Transparent, 0, 10, 10, 10, 10);

		_bubbleOtherLight = MakeBox(new Color(1f, 0.992f, 0.976f, 1f), new Color(0.84f, 0.78f, 0.68f, 0.65f), 1, 12, 16, 11, 9);
		_bubbleSelfTeal = MakeBox(new Color(0.11f, 0.52f, 0.47f, 1f), new Color(0.08f, 0.40f, 0.36f, 0.7f), 1, 12, 16, 11, 9);

		_modalRowCardCream = MakeBox(new Color(0.937f, 0.894f, 0.816f, 1f), new Color(0.83f, 0.76f, 0.65f, 0.75f), 1, 12, 18, 14, 14);
		_stickerTabActiveStyle = MakeBox(new Color(0.07f, 0.40f, 0.38f, 1f), new Color(0.04f, 0.26f, 0.25f, 0.9f), 1, 10, 14, 6, 6);
		_stickerTabIdleStyle = MakeBox(new Color(0.980f, 0.960f, 0.918f, 1f), new Color(0.80f, 0.74f, 0.63f, 0.8f), 1, 10, 14, 6, 6);
		_stickerTileStyle = MakeBox(new Color(0.988f, 0.972f, 0.941f, 1f), new Color(0.85f, 0.79f, 0.69f, 0.65f), 1, 14, 10, 10, 10);
		_quickChatBtnStyle = MakeBox(new Color(0.984f, 0.968f, 0.933f, 1f), new Color(0.76f, 0.69f, 0.57f, 0.8f), 1, 12, 20, 12, 8);

		_btnBlue = MakeBox(new Color(0.24f, 0.48f, 0.84f, 1f), new Color(0.16f, 0.34f, 0.65f, 1f), 2, 10, 18, 12, 8);
		_btnGreen = MakeBox(new Color(0.18f, 0.64f, 0.36f, 1f), new Color(0.12f, 0.46f, 0.25f, 1f), 2, 10, 18, 12, 8);
		_btnRed = MakeBox(new Color(0.82f, 0.24f, 0.24f, 1f), new Color(0.58f, 0.14f, 0.14f, 1f), 2, 10, 18, 12, 8);
		_btnMuted = MakeBox(new Color(0.62f, 0.58f, 0.54f, 1f), new Color(0.48f, 0.44f, 0.40f, 1f), 1, 10, 18, 12, 8);

		_avatarFrame = MakeBox(new Color(0.86f, 0.88f, 0.90f, 1f), new Color(0.64f, 0.58f, 0.50f, 0.65f), 2, 12, 5, 5, 5);
		_badgeStyle = MakeBox(new Color(0.88f, 0.20f, 0.18f, 1f), Colors.Transparent, 0, 14, 7, 4, 1);
	}

	private static StyleBoxFlat MakeBox(Color bg, Color border, int bw, int radius, int padX, int padTop, int padBottom) => new()
	{
		BgColor = bg,
		BorderWidthLeft = bw,
		BorderWidthTop = bw,
		BorderWidthRight = bw,
		BorderWidthBottom = bw,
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

	private static void HideScrollbar(ScrollContainer scroll)
	{
		var vScroll = scroll?.GetVScrollBar();
		if (vScroll == null) return;

		var empty = new StyleBoxEmpty();
		vScroll.CustomMinimumSize = Vector2.Zero;
		vScroll.Modulate = new Color(1, 1, 1, 0);
		vScroll.MouseFilter = MouseFilterEnum.Ignore;
		vScroll.AddThemeStyleboxOverride("scroll", empty);
		vScroll.AddThemeStyleboxOverride("grabber", empty);
		vScroll.AddThemeStyleboxOverride("grabber_highlight", empty);
		vScroll.AddThemeStyleboxOverride("grabber_pressed", empty);
	}

	private void InitSampleData()
	{
		_friends.Clear();
		_requests.Clear();
		_blockedPlayers.Clear();

		_threads.Clear();
		_threadOrder.Clear();
		_recentFeed.Clear();

		if (IsOnlineFriendsMode())
		{
			_isInParty = false;
			var friendsGuide = new ChatThread
			{
				Id = FriendsChannelId,
				Title = "Bạn Bè",
				Subtitle = "Chọn bạn bè để nhắn tin riêng",
				Kind = ThreadKind.FriendsFeed,
				UnreadCount = 0
			};
			AddThread(friendsGuide);

			var worldOnline = new ChatThread
			{
				Id = WorldThreadId,
				Title = "Thế Giới",
				Subtitle = "Kênh chung",
				Kind = ThreadKind.World,
				UnreadCount = 0
			};
			AddThread(worldOnline);

			_activeThreadId = WorldThreadId;
			return;
		}

		_friends.AddRange(GameCatalog.SampleFriends);
		_requests.AddRange(GameCatalog.SampleFriendRequests);

		var friendsChan = new ChatThread
		{
			Id = FriendsChannelId,
			Title = "Bạn Bè",
			Subtitle = "Trò chuyện bạn bè",
			Kind = ThreadKind.FriendsFeed,
			UnreadCount = 2
		};
		friendsChan.Messages.Add(new ChatEntry { Sender = "Nguyễn Trọng Nhân", Text = "Nay làm vài ván Custom thử map mới nhé!", TimeLabel = "21:20" });
		friendsChan.Messages.Add(new ChatEntry { Sender = "Nguyễn Trọng Nhân", StickerId = "vit_non_la_01", TimeLabel = "21:21" });
		friendsChan.Messages.Add(new ChatEntry { Sender = "Trần Minh Khoa", Text = "Mình đang đợi bạn ở sảnh nè!", TimeLabel = "21:22" });
		AddThread(friendsChan);

		var world = new ChatThread
		{
			Id = WorldThreadId,
			Title = "Thế Giới",
			Subtitle = "Kênh chung",
			Kind = ThreadKind.World,
			UnreadCount = 3
		};
		world.Messages.Add(new ChatEntry { Sender = "Anh Tèo", Text = "Có ai set kèo Chợ Đầu Mối đánh không?", TimeLabel = "21:14" });
		world.Messages.Add(new ChatEntry { Sender = "Chị Hằng", Text = "Mọi người kết bạn với mình lập team 2v2 nha!", TimeLabel = "21:16" });
		world.Messages.Add(new ChatEntry { Sender = "Hai Lúa Miền Tây", Text = "Hello mọi người, tối nay làm vài ván chợ đêm!", TimeLabel = "21:21" });
		AddThread(world);

		var team = new ChatThread
		{
			Id = TeamThreadId,
			Title = "Tổ Đội",
			Subtitle = "Kênh tổ đội hiện tại",
			Kind = ThreadKind.Party,
			UnreadCount = 1
		};
		team.Messages.Add(new ChatEntry { Sender = "Lê Hoàng Nam", Text = "Sẵn sàng bấm bắt đầu chưa bạn ơi?", TimeLabel = "21:18" });
		AddThread(team);

		for (int i = 0; i < _friends.Count; i++)
		{
			var f = _friends[i];
			var dm = new ChatThread
			{
				Id = f.Id,
				Title = f.Name,
				Subtitle = f.IsOnline ? (f.IsInMatch ? "Đang trong trận" : "Trực tuyến") : "Ngoại tuyến",
				Kind = ThreadKind.DirectMessage,
				UnreadCount = i == 0 ? 1 : 0
			};
			if (i == 0)
				dm.Messages.Add(new ChatEntry { Sender = f.Name, Text = "Lập phòng 2v2 Chợ Bến Thành không?", TimeLabel = "21:23" });
			else if (i == 1)
				dm.Messages.Add(new ChatEntry { Sender = f.Name, Text = "Nhớ chọn 2v2 để mình kéo phụ cho.", TimeLabel = "20:55" });
			AddThread(dm);
		}

		_recentFeed.Add(("[Bạn bè]", "Trần Minh Khoa", "Mình đang đợi bạn ở sảnh nè!"));
		_recentFeed.Add(("[Thế giới]", "Hai Lúa Miền Tây", "Hello mọi người, tối nay làm vài ván chợ đêm!"));
	}

	private void AddThread(ChatThread thread)
	{
		_threads[thread.Id] = thread;
		_threadOrder.Add(thread.Id);
	}

	private void WireSignals()
	{
		if (_backdrop != null)
		{
			_backdrop.GuiInput += (@event) =>
			{
				if (IsPointerPress(@event))
				{
					_backdrop.AcceptEvent();
					if (MobileUiHelper.WasKeyboardDismissedThisFrame) return;
					CloseDrawer();
				}
			};
		}

		if (_collapseBtn != null) _collapseBtn.Pressed += CloseDrawer;
		if (_toggleStripBtn != null) _toggleStripBtn.Pressed += () => SetListExpanded(!_isListExpanded);

		if (_menuIconBtn != null) _menuIconBtn.Pressed += ToggleMenuDropdown;
		if (_dropdownBackdrop != null)
		{
			_dropdownBackdrop.GuiInput += (@event) =>
			{
				if (IsPointerPress(@event))
				{
					_dropdownBackdrop.AcceptEvent();
					CloseMenuDropdown();
				}
			};
		}

		if (_btnMenuFriends != null) _btnMenuFriends.Pressed += () => { CloseMenuDropdown(); OpenSocialModal(SocialModalMode.FriendsHub); };
		if (_btnMenuAddFriend != null) _btnMenuAddFriend.Pressed += () => { CloseMenuDropdown(); OpenSocialModal(SocialModalMode.AddFriend); };
		if (_btnMenuRequests != null) _btnMenuRequests.Pressed += () => { CloseMenuDropdown(); OpenSocialModal(SocialModalMode.RequestsList); };

		if (_socialModalBackdrop != null)
		{
			_socialModalBackdrop.GuiInput += (@event) =>
			{
				if (IsPointerPress(@event))
				{
					_socialModalBackdrop.AcceptEvent();
					if (MobileUiHelper.WasKeyboardDismissedThisFrame) return;
					CloseSocialModal();
				}
			};
		}
		if (_closeModalBtn != null) _closeModalBtn.Pressed += CloseSocialModal;
		if (_backModalBtn != null) _backModalBtn.Pressed += () => SwitchSocialModalMode(SocialModalMode.FriendsHub);

		if (_searchBtn != null) _searchBtn.Pressed += OnSearchFriendsTriggered;
		if (_searchInput != null)
		{
			_searchInput.TextChanged += (_) =>
			{
				if (!IsOnlineFriendsMode()) RebuildSocialModalBody();
			};
			_searchInput.TextSubmitted += (_) => OnSearchFriendsTriggered();
		}

		if (_sendBtn != null) _sendBtn.Pressed += OnSendPressed;
		if (_chatInput != null)
		{
			_chatInput.TextChanged += (newText) =>
			{
				if (_threads.TryGetValue(_activeThreadId, out var cur))
				{
					cur.DraftText = newText ?? string.Empty;
				}
			};
			_chatInput.TextSubmitted += (_) => OnSendPressed();
			_chatInput.FocusEntered += () => SetStickerTrayOpen(false);
		}
		if (_emojiBtn != null) _emojiBtn.Pressed += OnEmojiPressed;
		if (_closeStickerTrayBtn != null) _closeStickerTrayBtn.Pressed += () => SetStickerTrayOpen(false);

		if (_cancelDeleteBtn != null) _cancelDeleteBtn.Pressed += CloseDeleteConfirm;
		if (_confirmDeleteBtn != null) _confirmDeleteBtn.Pressed += ConfirmPendingDelete;
		var confirmDim = _confirmDeleteOverlay?.GetNodeOrNull<Control>("Dim");
		if (confirmDim != null)
		{
			confirmDim.GuiInput += (@event) =>
			{
				if (IsPointerPress(@event))
				{
					confirmDim.AcceptEvent();
					CloseDeleteConfirm();
				}
			};
		}
	}

	private static bool IsPointerPress(InputEvent @event)
	{
		bool isClick = @event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left;
		bool isTouch = @event is InputEventScreenTouch st && st.Pressed;
		return isClick || isTouch;
	}

	public (string Line1, string Line2, int TotalUnread) GetPreviewSnapshot()
	{
		string l1 = _recentFeed.Count >= 2
			? $"{_recentFeed[^2].ChannelTag} {_recentFeed[^2].Sender}: {_recentFeed[^2].Text}"
			: (_recentFeed.Count == 1 ? $"{_recentFeed[0].ChannelTag} {_recentFeed[0].Sender}: {_recentFeed[0].Text}" : "");
		string l2 = _recentFeed.Count >= 1
			? $"{_recentFeed[^1].ChannelTag} {_recentFeed[^1].Sender}: {_recentFeed[^1].Text}"
			: "";

		return (l1, l2, GetTotalUnreadAndRequests());
	}

	/// <summary>
	/// Bản xem trước Chat dùng trong trang Phòng Chờ: ưu tiên hiển thị 2 tin nhắn mới nhất của kênh Tổ đội;
	/// nếu tổ đội chưa nhắn gì sẽ hiển thị lời nhắc gọn + tin nhắn mới nhất gần đây.
	/// </summary>
	public (string Line1, string Line2, int TotalUnread) GetRoomPreviewSnapshot()
	{
		if (_threads.TryGetValue(TeamThreadId, out var teamThread) && teamThread.Messages.Count > 0)
		{
			var msgs = teamThread.Messages;
			string FormatTeam(ChatEntry m) => $"[Tổ đội] {(m.IsSelf ? "Bạn" : m.Sender)}: {(string.IsNullOrWhiteSpace(m.Text) && !string.IsNullOrWhiteSpace(m.StickerId) ? "[Nhãn dán]" : m.Text)}";
			if (msgs.Count >= 2)
			{
				return (FormatTeam(msgs[^2]), FormatTeam(msgs[^1]), teamThread.UnreadCount > 0 ? teamThread.UnreadCount : GetTotalUnreadAndRequests());
			}
			string latestOther = _recentFeed.Count >= 1
				? $"{_recentFeed[^1].ChannelTag} {_recentFeed[^1].Sender}: {_recentFeed[^1].Text}"
				: "";
			string teamLine = FormatTeam(msgs[^1]);
			return (string.IsNullOrEmpty(latestOther) ? "Nhấn để trò chuyện cùng tổ đội..." : latestOther, teamLine, teamThread.UnreadCount > 0 ? teamThread.UnreadCount : GetTotalUnreadAndRequests());
		}

		var baseSnap = GetPreviewSnapshot();
		if (string.IsNullOrEmpty(baseSnap.Line1) && string.IsNullOrEmpty(baseSnap.Line2))
		{
			return ("[Tổ đội] Chưa có tin nhắn nào", "Nhấn để mở Chat tổ đội...", baseSnap.TotalUnread);
		}
		return (baseSnap.Line1, baseSnap.Line2, baseSnap.TotalUnread);
	}

	private int GetTotalUnreadAndRequests()
	{
		int count = _requests.Count;
		foreach (var t in _threads.Values) count += t.UnreadCount;
		return count;
	}

	private (float SafeLeft, float SafeBottom, float MaxWidth) ComputeDrawerBounds()
	{
		Vector4 safe = MobileUiHelper.GetSafeAreaMargins(this);
		// Khung chat luôn bám sát 3 cạnh trái / trên / dưới màn hình;
		// chỉ đệm nội dung bên trong (cột cuộc trò chuyện bên trái + thanh nhập phía dưới) để né camera đục lỗ / thanh cử chỉ.
		float safeLeft = MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 14f, extraGap: 10f, maxExtra: 96f);
		float safeBottom = MobileUiHelper.ComputeExtraInset(safe.W, builtInMargin: 10f, extraGap: 6f, maxExtra: 32f);
		float rightSafe = MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 16f, extraGap: 6f, maxExtra: 72f);
		Vector2 vp = GetViewportRect().Size;
		float vpW = vp.X > 100f ? vp.X : 1920f;
		// Chừa đủ chỗ cho tay cầm thu gọn thanh mảnh bên phải (38px + khoảng thoáng)
		float maxW = Mathf.Max(700f, vpW - rightSafe - 48f);
		return (safeLeft, safeBottom, maxW);
	}

	private float GetTargetLeftColWidth(bool expanded)
	{
		return (expanded ? ExpandedColWidth : StripWidth) + _safeLeftInset;
	}

	private float GetTargetDrawerWidth(bool expanded, float maxW)
	{
		return Mathf.Min((expanded ? DrawerExpandedWidth : DrawerCollapsedWidth) + _safeLeftInset, maxW);
	}

	private void ApplyDrawerSafeMargins()
	{
		if (_drawerShell == null || !IsInsideTree()) return;
		var (safeLeft, safeBottom, maxW) = ComputeDrawerBounds();
		_safeLeftInset = safeLeft;
		_safeBottomInset = safeBottom;

		_drawerShell.OffsetTop = 0f;
		_drawerShell.OffsetBottom = 0f;

		if (_leftColStyle != null)
		{
			_leftColStyle.ContentMarginLeft = 16f + safeLeft;
			_leftColStyle.ContentMarginBottom = 16f + safeBottom;
		}
		if (_inputPanelStyle != null)
		{
			_inputPanelStyle.ContentMarginBottom = 14f + safeBottom;
		}
		if (_leftThreadsCol != null && (_expandTween == null || !_expandTween.IsRunning()))
		{
			_leftThreadsCol.CustomMinimumSize = new Vector2(GetTargetLeftColWidth(_isListExpanded), _leftThreadsCol.CustomMinimumSize.Y);
		}

		if (Visible && (_slideTween == null || !_slideTween.IsRunning()))
		{
			float targetW = GetTargetDrawerWidth(_isListExpanded, maxW);
			_drawerShell.OffsetLeft = 0f;
			_drawerShell.OffsetRight = targetW;
		}
	}

	public void OpenDrawer(string initialThreadId = null)
	{
		if (!string.IsNullOrEmpty(initialThreadId) && _threads.TryGetValue(initialThreadId, out var initThread))
		{
			if (initialThreadId != _activeThreadId) SaveCurrentDraft();
			_activeThreadId = initialThreadId;
			initThread.UnreadCount = 0;
			initThread.IsHiddenInInbox = false;
		}
		else if (_threads.TryGetValue(_activeThreadId, out var cur))
		{
			cur.UnreadCount = 0;
		}

		_swipedThreadId = null;
		ResetOverscrollImmediate();
		ResetDragGesture();
		_scrollVelocity = 0f;
		_inertiaScroll = null;
		CloseMenuDropdown();
		SetStickerTrayOpen(false);
		RefreshAllDrawerUI();
		Visible = true;
		CallDeferred(CanvasItem.MethodName.MoveToFront);
		EmitSignal(SignalName.PreviewUpdated);

		if (IsOnlineFriendsMode())
		{
			_ = RefreshServerFriendsAndChatsAsync();
			if (_threads.TryGetValue(_activeThreadId, out var activeThread))
			{
				if (activeThread.Kind == ThreadKind.DirectMessage)
				{
					_ = EnsureDirectThreadLoadedAndReadAsync(activeThread);
				}
				else if (activeThread.Kind == ThreadKind.World)
				{
					_ = LoadWorldHistoryOnlineAsync();
				}
				else if (activeThread.Kind == ThreadKind.Party)
				{
					_ = LoadTeamHistoryOnlineAsync();
				}
			}
		}

		var (safeLeft, safeBottom, maxW) = ComputeDrawerBounds();
		_safeLeftInset = safeLeft;
		_safeBottomInset = safeBottom;
		if (_leftColStyle != null)
		{
			_leftColStyle.ContentMarginLeft = 16f + safeLeft;
			_leftColStyle.ContentMarginBottom = 16f + safeBottom;
		}
		if (_inputPanelStyle != null)
		{
			_inputPanelStyle.ContentMarginBottom = 14f + safeBottom;
		}
		if (_leftThreadsCol != null)
		{
			_leftThreadsCol.CustomMinimumSize = new Vector2(GetTargetLeftColWidth(_isListExpanded), _leftThreadsCol.CustomMinimumSize.Y);
		}

		float targetW = GetTargetDrawerWidth(_isListExpanded, maxW);
		if (_drawerShell != null)
		{
			_drawerShell.OffsetTop = 0f;
			_drawerShell.OffsetBottom = 0f;
			_drawerShell.OffsetLeft = -(targetW + 44f);
			_drawerShell.OffsetRight = -44f;
		}
		if (_backdrop != null) _backdrop.Modulate = new Color(1, 1, 1, 0);

		_slideTween?.Kill();
		_slideTween = CreateTween().SetParallel(true);
		if (_backdrop != null) _slideTween.TweenProperty(_backdrop, "modulate:a", 1f, 0.20f);
		if (_drawerShell != null)
		{
			_slideTween.TweenProperty(_drawerShell, "offset_left", 0f, 0.26f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			_slideTween.TweenProperty(_drawerShell, "offset_right", targetW, 0.26f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		}
	}

	public bool HandleBackRequest()
	{
		if (!Visible) return false;
		if (_reportOverlay != null && _reportOverlay.Visible)
		{
			CloseReportModal();
			return true;
		}
		if (_confirmDeleteOverlay != null && _confirmDeleteOverlay.Visible)
		{
			CloseDeleteConfirm();
			return true;
		}
		if (_socialModal != null && _socialModal.Visible)
		{
			CloseSocialModal();
			return true;
		}
		if (_menuDropdown != null && _menuDropdown.Visible)
		{
			CloseMenuDropdown();
			return true;
		}
		if (_stickerTrayPanel != null && _stickerTrayPanel.Visible)
		{
			SetStickerTrayOpen(false);
			return true;
		}
		CloseDrawer();
		return true;
	}

	public void CloseDrawer()
	{
		_swipedThreadId = null;
		ResetOverscrollImmediate();
		ResetDragGesture();
		_scrollVelocity = 0f;
		_inertiaScroll = null;
		SaveCurrentDraft();
		CloseDeleteConfirm();
		CloseReportModal();
		CloseMenuDropdown();
		SetStickerTrayOpen(false);
		if (!Visible || _drawerShell == null) return;
		var (_, _, maxW) = ComputeDrawerBounds();
		float targetW = GetTargetDrawerWidth(_isListExpanded, maxW);

		_slideTween?.Kill();
		_slideTween = CreateTween().SetParallel(true);
		if (_backdrop != null) _slideTween.TweenProperty(_backdrop, "modulate:a", 0f, 0.18f);
		_slideTween.TweenProperty(_drawerShell, "offset_left", -(targetW + 44f), 0.22f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
		_slideTween.TweenProperty(_drawerShell, "offset_right", -44f, 0.22f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
		_slideTween.Chain().TweenCallback(Callable.From(() => Visible = false));
	}

	public void SetPartyActive(bool isInParty)
	{
		if (_isInParty == isInParty && (!isInParty || _threads.ContainsKey(TeamThreadId))) return;
		_isInParty = isInParty;
		if (!isInParty)
		{
			DisbandPartyConversation();
			return;
		}

		if (!_threads.ContainsKey(TeamThreadId))
		{
			var team = new ChatThread
			{
				Id = TeamThreadId,
				Title = "Tổ Đội",
				Subtitle = "Kênh tổ đội hiện tại",
				Kind = ThreadKind.Party,
				UnreadCount = 0
			};
			_threads[TeamThreadId] = team;
			int worldIdx = _threadOrder.IndexOf(WorldThreadId);
			if (worldIdx >= 0) _threadOrder.Insert(worldIdx + 1, TeamThreadId);
			else _threadOrder.Insert(0, TeamThreadId);
		}
		RefreshAllDrawerUI();
		EmitSignal(SignalName.PreviewUpdated);
	}

	public void DisbandPartyConversation()
	{
		_isInParty = false;
		if (_swipedThreadId == TeamThreadId) _swipedThreadId = null;
		_threads.Remove(TeamThreadId);
		_threadOrder.Remove(TeamThreadId);
		_recentFeed.RemoveAll(item => item.ChannelTag == "[Tổ đội]");

		if (_activeThreadId == TeamThreadId)
		{
			_activeThreadId = FriendsChannelId;
		}
		RefreshAllDrawerUI();
		EmitSignal(SignalName.PreviewUpdated);
	}

	private void SetListExpanded(bool expanded)
	{
		_isListExpanded = expanded;
		_swipedThreadId = null;
		CloseMenuDropdown();

		var (safeLeft, safeBottom, maxW) = ComputeDrawerBounds();
		_safeLeftInset = safeLeft;
		_safeBottomInset = safeBottom;
		float colTargetW = GetTargetLeftColWidth(expanded);
		float drawerTargetW = GetTargetDrawerWidth(expanded, maxW);

		if (_expandedHeader != null) _expandedHeader.Visible = expanded;
		if (_toggleStripIcon != null) _toggleStripIcon.FlipH = expanded;
		RebuildLeftThreadsColumn();

		_expandTween?.Kill();
		_expandTween = CreateTween().SetParallel(true)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		if (_leftThreadsCol != null)
		{
			_expandTween.TweenProperty(_leftThreadsCol, "custom_minimum_size:x", colTargetW, 0.22f);
		}
		if (_drawerShell != null)
		{
			_expandTween.TweenProperty(_drawerShell, "offset_left", 0f, 0.22f);
			_expandTween.TweenProperty(_drawerShell, "offset_right", drawerTargetW, 0.22f);
		}
	}

	private void SelectThread(string threadId)
	{
		if (_suppressClickAfterDrag) return;
		if (!_threads.TryGetValue(threadId, out var thread)) return;

		bool hadSwipe = !string.IsNullOrEmpty(_swipedThreadId);
		_swipedThreadId = null;
		thread.IsHiddenInInbox = false;

		if (threadId == _activeThreadId)
		{
			if (thread.UnreadCount > 0 || hadSwipe)
			{
				thread.UnreadCount = 0;
				UpdateBadges();
				RebuildLeftThreadsColumn();
				EmitSignal(SignalName.PreviewUpdated);
			}
			return;
		}

		SaveCurrentDraft();
		ResetOverscrollImmediate();
		_activeThreadId = threadId;
		bool hadUnread = thread.UnreadCount > 0;
		thread.UnreadCount = 0;

		RefreshAllDrawerUI();
		EmitSignal(SignalName.PreviewUpdated);

		if (IsOnlineFriendsMode())
		{
			if (thread.Kind == ThreadKind.DirectMessage)
			{
				_ = EnsureDirectThreadLoadedAndReadAsync(thread, forceMarkRead: hadUnread);
			}
			else if (thread.Kind == ThreadKind.World && !thread.HistoryLoaded)
			{
				_ = LoadWorldHistoryOnlineAsync();
			}
			else if (thread.Kind == ThreadKind.Party && !thread.HistoryLoaded)
			{
				_ = LoadTeamHistoryOnlineAsync();
			}
		}
	}

	private void TogglePinThread(string threadId)
	{
		if (!_threads.TryGetValue(threadId, out var thread) || !thread.CanPin) return;
		thread.IsPinned = !thread.IsPinned;
		thread.PinnedOrder = thread.IsPinned ? ++_pinCounter : 0;
		_swipedThreadId = null;
		RebuildLeftThreadsColumn();

		if (IsOnlineFriendsMode() && thread.Kind == ThreadKind.DirectMessage && !string.IsNullOrEmpty(thread.ConversationId))
		{
			_ = PersistConversationPreferencesAsync(thread.ConversationId, isPinned: thread.IsPinned);
		}
	}

	private void DeleteConversation(string threadId)
	{
		if (!_threads.TryGetValue(threadId, out var thread) || !thread.CanDelete) return;
		string convId = thread.ConversationId;
		thread.Messages.Clear();
		thread.HistoryLoaded = false;
		thread.LastPreviewSender = string.Empty;
		thread.LastPreviewText = string.Empty;
		thread.LastPreviewTime = string.Empty;
		thread.DraftText = string.Empty;
		thread.UnreadCount = 0;
		thread.IsPinned = false;
		thread.PinnedOrder = 0;
		thread.IsHiddenInInbox = true;
		if (_swipedThreadId == threadId) _swipedThreadId = null;

		if (_activeThreadId == threadId)
		{
			_activeThreadId = FriendsChannelId;
		}

		RefreshAllDrawerUI();
		EmitSignal(SignalName.PreviewUpdated);

		if (IsOnlineFriendsMode() && !string.IsNullOrEmpty(convId))
		{
			_ = PersistConversationPreferencesAsync(convId, isHidden: true);
		}
	}

	private void SaveCurrentDraft()
	{
		if (_chatInput != null && _threads.TryGetValue(_activeThreadId, out var curThread))
		{
			curThread.DraftText = _chatInput.Text ?? string.Empty;
		}
	}

	private void RestoreActiveDraft()
	{
		if (_chatInput == null) return;
		string draft = _threads.TryGetValue(_activeThreadId, out var curThread)
			? (curThread.DraftText ?? string.Empty)
			: string.Empty;
		if (_chatInput.Text != draft)
		{
			_chatInput.Text = draft;
		}
		_chatInput.CaretColumn = _chatInput.Text.Length;
	}

	private void RefreshAllDrawerUI()
	{
		if (_expandedHeader != null) _expandedHeader.Visible = _isListExpanded;
		if (_toggleStripIcon != null) _toggleStripIcon.FlipH = _isListExpanded;

		UpdateBadges();
		RebuildLeftThreadsColumn();
		RefreshActiveChatConversation();
		UpdateShareRoomButtonVisibility();
	}

	private void UpdateBadges()
	{
		int totalUnread = 0;
		foreach (var t in _threads.Values) totalUnread += t.UnreadCount;

		if (_totalBadge != null) _totalBadge.Visible = totalUnread > 0;
		if (_totalBadgeLabel != null) _totalBadgeLabel.Text = totalUnread > 99 ? "99+" : totalUnread.ToString();

		if (_reqBadge != null) _reqBadge.Visible = _requests.Count > 0;
		if (_reqBadgeLabel != null) _reqBadgeLabel.Text = _requests.Count.ToString();

		if (_btnMenuRequests != null)
		{
			_btnMenuRequests.Text = _requests.Count > 0 ? $"Lời mời ({_requests.Count})" : "Lời mời";
		}
	}

	private List<string> GetOrderedVisibleThreadIds()
	{
		var visible = new List<ChatThread>();
		foreach (string id in _threadOrder)
		{
			if (!_threads.TryGetValue(id, out var t)) continue;
			if (t.IsHiddenInInbox) continue;
			if (t.Kind == ThreadKind.Party && !_isInParty) continue;
			visible.Add(t);
		}

		var result = new List<string>(visible.Count);

		// Mọi cuộc trò chuyện được ghim (kể cả Thế Giới, Tổ Đội, Bạn bè...) luôn lên top đầu theo thứ tự ghim mới nhất
		var pinnedAll = visible.Where(t => t.IsPinned)
			.OrderByDescending(t => t.PinnedOrder);
		foreach (var t in pinnedAll) result.Add(t.Id);

		foreach (var t in visible)
		{
			if (!t.IsPinned && t.Kind == ThreadKind.FriendsFeed) result.Add(t.Id);
		}
		foreach (var t in visible)
		{
			if (!t.IsPinned && (t.Kind == ThreadKind.World || t.Kind == ThreadKind.Party)) result.Add(t.Id);
		}
		foreach (var t in visible)
		{
			if (!t.IsPinned && t.Kind == ThreadKind.DirectMessage) result.Add(t.Id);
		}
		return result;
	}

	private void RebuildLeftThreadsColumn()
	{
		if (_threadsVBox == null) return;
		_rowWidgets.Clear();
		ClearChildren(_threadsVBox);

		foreach (string id in GetOrderedVisibleThreadIds())
		{
			if (!_threads.TryGetValue(id, out var thread)) continue;
			bool active = _activeThreadId == id;

			if (_isListExpanded)
				_threadsVBox.AddChild(BuildExpandedThreadRow(thread, active));
			else
				_threadsVBox.AddChild(BuildCollapsedAvatarTile(thread, active));
		}
	}

	private Control BuildCollapsedAvatarTile(ChatThread thread, bool active)
	{
		var holder = new Control { CustomMinimumSize = new Vector2(0, 96), MouseFilter = MouseFilterEnum.Pass };
		var card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
		card.SetAnchorsPreset(LayoutPreset.FullRect);
		card.AddThemeStyleboxOverride("panel", active ? _tileActiveCream : _tileInactivePlum);
		holder.AddChild(card);

		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		card.AddChild(center);
		var avatarNode = BuildThreadAvatarNode(thread, 74, active);
		center.AddChild(avatarNode);
		AttachBadgeToAvatarCorner(avatarNode, thread.UnreadCount);

		WrapTileWithClick(holder, card, thread);
		return holder;
	}

	private Control BuildExpandedThreadRow(ChatThread thread, bool active)
	{
		var holder = new Control
		{
			CustomMinimumSize = new Vector2(0, 106),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			ClipContents = true,
			MouseFilter = MouseFilterEnum.Pass
		};

		bool canSwipe = thread.CanPin || thread.CanDelete;
		float revealWidth = (thread.CanPin && thread.CanDelete) ? 148f : (canSwipe ? 78f : 0f);

		if (canSwipe)
		{
			var tray = new HBoxContainer
			{
				AnchorLeft = 0f,
				AnchorTop = 0f,
				AnchorRight = 0f,
				AnchorBottom = 1f,
				OffsetLeft = 6f,
				OffsetRight = revealWidth - 6f,
				Alignment = BoxContainer.AlignmentMode.Center,
				MouseFilter = MouseFilterEnum.Pass
			};
			tray.AddThemeConstantOverride("separation", 8);
			holder.AddChild(tray);

			if (thread.CanPin)
			{
				tray.AddChild(BuildRowActionIconButton(
					GetThreadActionIcon(isPin: true),
					thread.IsPinned ? "Bỏ ghim" : "Ghim lên trên",
					thread.IsPinned ? new Color(1.0f, 0.86f, 0.42f, 1f) : Colors.White,
					() => TogglePinThread(thread.Id)));
			}
			if (thread.CanDelete)
			{
				tray.AddChild(BuildRowActionIconButton(
					GetThreadActionIcon(isPin: false),
					"Xóa cuộc trò chuyện",
					Colors.White,
					() => RequestDeleteConversation(thread.Id)));
			}
		}

		float initialOffset = (_swipedThreadId == thread.Id && canSwipe) ? revealWidth : 0f;
		var card = new PanelContainer
		{
			MouseFilter = MouseFilterEnum.Ignore
		};
		card.SetAnchorsPreset(LayoutPreset.FullRect);
		card.OffsetLeft = initialOffset;
		card.OffsetRight = initialOffset;
		card.AddThemeStyleboxOverride("panel", active ? _tileActiveCream : _tileInactivePlum);
		holder.AddChild(card);

		var hbox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		hbox.AddThemeConstantOverride("separation", 14);
		card.AddChild(hbox);

		var avatarNode = BuildThreadAvatarNode(thread, 76, active);
		hbox.AddChild(avatarNode);
		AttachBadgeToAvatarCorner(avatarNode, thread.UnreadCount);

		var info = new VBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		info.AddThemeConstantOverride("separation", 3);
		hbox.AddChild(info);

		var topRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		topRow.AddThemeConstantOverride("separation", 6);
		info.AddChild(topRow);

		Color titleColor = active ? new Color(0.18f, 0.12f, 0.09f, 1f) : new Color(0.98f, 0.96f, 0.92f, 1f);
		Color subColor = active ? new Color(0.42f, 0.32f, 0.24f, 0.95f) : new Color(0.84f, 0.92f, 0.91f, 0.86f);

		var titleLbl = new Label
		{
			Text = thread.Title,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			ClipText = true,
			MouseFilter = MouseFilterEnum.Ignore
		};
		titleLbl.AddThemeFontOverride("font", OrcishFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 28);
		titleLbl.AddThemeColorOverride("font_color", titleColor);
		topRow.AddChild(titleLbl);

		if (thread.IsPinned)
		{
			var pinBadge = GetThreadActionIcon(isPin: true);
			if (pinBadge != null)
			{
				topRow.AddChild(new TextureRect
				{
					Texture = pinBadge,
					CustomMinimumSize = new Vector2(26, 26),
					SizeFlagsVertical = SizeFlags.ShrinkCenter,
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
					MouseFilter = MouseFilterEnum.Ignore
				});
			}
		}

		string lastTime = thread.Messages.Count > 0 ? thread.Messages[^1].TimeLabel : thread.LastPreviewTime;
		if (!string.IsNullOrEmpty(lastTime))
		{
			var timeLbl = new Label { Text = lastTime, MouseFilter = MouseFilterEnum.Ignore };
			timeLbl.AddThemeFontOverride("font", BodyFont);
			timeLbl.AddThemeFontSizeOverride("font_size", 22);
			timeLbl.AddThemeColorOverride("font_color", subColor);
			topRow.AddChild(timeLbl);
		}

		bool hasDraft = !active && !string.IsNullOrWhiteSpace(thread.DraftText);
		string lastMsg = hasDraft
			? $"[Nháp] {thread.DraftText.Trim()}"
			: (thread.Messages.Count > 0
				? $"{thread.Messages[^1].Sender}: {FormatEntryPreviewText(thread.Messages[^1])}"
				: (!string.IsNullOrEmpty(thread.LastPreviewText)
					? (!string.IsNullOrEmpty(thread.LastPreviewSender) ? $"{thread.LastPreviewSender}: {thread.LastPreviewText}" : thread.LastPreviewText)
					: thread.Subtitle));
		Color draftColor = active ? new Color(0.76f, 0.22f, 0.18f, 1f) : new Color(1.0f, 0.62f, 0.45f, 1f);
		var subLbl = new Label { Text = lastMsg, ClipText = true, MouseFilter = MouseFilterEnum.Ignore };
		subLbl.AddThemeFontOverride("font", BodyFont);
		subLbl.AddThemeFontSizeOverride("font_size", 24);
		subLbl.AddThemeColorOverride("font_color", hasDraft ? draftColor : subColor);
		info.AddChild(subLbl);

		WrapTileWithClick(card, card, thread);
		_rowWidgets[thread.Id] = (holder, card, revealWidth);
		return holder;
	}

	private Button BuildRowActionIconButton(Texture2D iconTex, string tooltip, Color tint, Action onPressed)
	{
		var btn = new Button
		{
			Flat = true,
			CustomMinimumSize = new Vector2(64, 64),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None,
			MouseFilter = MouseFilterEnum.Pass,
			MouseDefaultCursorShape = CursorShape.PointingHand,
			TooltipText = tooltip
		};
		var empty = new StyleBoxEmpty();
		btn.AddThemeStyleboxOverride("normal", empty);
		btn.AddThemeStyleboxOverride("hover", empty);
		btn.AddThemeStyleboxOverride("pressed", empty);
		if (iconTex != null)
		{
			var texRect = new TextureRect
			{
				Texture = iconTex,
				Modulate = tint,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			texRect.SetAnchorsPreset(LayoutPreset.FullRect);
			btn.AddChild(texRect);
		}
		btn.Pressed += onPressed;
		UIButtonHelper.AttachBounceEffect(btn);
		return btn;
	}

	private Control BuildThreadAvatarNode(ChatThread thread, int sizePx, bool onLightBg = false)
	{
		if (thread.IsFriend)
		{
			var f = _friends.FirstOrDefault(x => x.Id == thread.Id) ?? new FriendMeta { Id = thread.Id, Name = thread.Title, IsOnline = true };
			return BuildAvatarWithDot(f, sizePx);
		}

		(Texture2D tex, Color bg, Color tint) = thread.Id switch
		{
			FriendsChannelId => (TexSocialGroup, new Color(0.20f, 0.62f, 0.44f, 1f), Colors.White),
			WorldThreadId => (TexWorldIcon, new Color(0.20f, 0.50f, 0.86f, 1f), Colors.White),
			_ => (TexTeamIcon, new Color(0.80f, 0.44f, 0.18f, 1f), Colors.White)
		};

		var box = new PanelContainer
		{
			CustomMinimumSize = new Vector2(sizePx, sizePx),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		Color borderCol = onLightBg ? new Color(0.70f, 0.62f, 0.50f, 0.7f) : new Color(1, 1, 1, 0.32f);
		int iconPad = Mathf.Max(6, sizePx / 9);
		box.AddThemeStyleboxOverride("panel", MakeBox(bg, borderCol, 2, 14, iconPad, iconPad, iconPad));

		if (tex != null)
		{
			box.AddChild(new TextureRect
			{
				Texture = tex,
				Modulate = tint,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			});
		}

		var wrapper = new Control
		{
			CustomMinimumSize = new Vector2(sizePx, sizePx),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		box.SetAnchorsPreset(LayoutPreset.FullRect);
		wrapper.AddChild(box);
		return wrapper;
	}

	private void AttachBadgeToAvatarCorner(Control avatarHolder, int count)
	{
		if (avatarHolder == null || count <= 0) return;
		var badge = CreateUnreadBadge(count);
		badge.SetAnchorsPreset(LayoutPreset.TopRight);
		badge.GrowHorizontal = GrowDirection.Begin;
		badge.OffsetLeft = -22;
		badge.OffsetTop = -6;
		badge.OffsetRight = 6;
		badge.OffsetBottom = 20;
		avatarHolder.AddChild(badge);
	}

	private void WrapTileWithClick(Control host, Control bounceTarget, ChatThread thread)
	{
		string id = thread.Id;
		var btn = new Button
		{
			Flat = true,
			FocusMode = FocusModeEnum.None,
			MouseFilter = MouseFilterEnum.Pass,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		btn.SetAnchorsPreset(LayoutPreset.FullRect);
		var empty = new StyleBoxEmpty();
		btn.AddThemeStyleboxOverride("normal", empty);
		btn.AddThemeStyleboxOverride("hover", empty);
		btn.AddThemeStyleboxOverride("pressed", empty);
		btn.Pressed += () => SelectThread(id);
		host.AddChild(btn);
		UIButtonHelper.AttachBounceEffect(btn, targetControl: bounceTarget);
	}

	private void RefreshActiveChatConversation()
	{
		if (!_threads.TryGetValue(_activeThreadId, out var thread)) return;

		if (_headerAvatarHost != null)
		{
			ClearChildren(_headerAvatarHost);
			var headerAv = BuildThreadAvatarNode(thread, 64);
			if (thread.IsFriend && !string.IsNullOrWhiteSpace(thread.Id))
			{
				var friendMeta = _friends.FirstOrDefault(f => f.Id == thread.Id);
				string targetId = thread.Id;
				string targetName = thread.Title;
				int targetAvIdx = friendMeta?.AvatarStyleIndex ?? 0;
				AttachProfileTapOverlay(headerAv, targetId, targetName, targetAvIdx);
			}
			_headerAvatarHost.AddChild(headerAv);
		}

		if (_chatHeaderTitle != null)
		{
			bool showSub = (thread.IsFriend || thread.Kind == ThreadKind.World || thread.Kind == ThreadKind.Party)
				&& !string.IsNullOrWhiteSpace(thread.Subtitle);
			_chatHeaderTitle.Text = showSub ? $"{thread.Title} · {thread.Subtitle}" : thread.Title;
		}

		RestoreActiveDraft();

		if (_messagesVBox == null) return;
		ClearChildren(_messagesVBox);

		if (thread.Messages.Count == 0)
		{
			string emptyText = thread.IsLoadingHistory
				? "Đang tải lịch sử trò chuyện..."
				: (IsOnlineFriendsMode() && thread.Kind == ThreadKind.FriendsFeed
					? (_friends.Count > 0
						? "Chọn Kênh Thế Giới hoặc một người bạn ở cột bên trái để trò chuyện!\nHệ thống tự động kiểm soát ngôn ngữ văn minh."
						: "Chưa có bạn bè nào. Hãy bấm biểu tượng góc phải để Tìm & Kết bạn, hoặc qua kênh Thế Giới!")
					: (IsOnlineFriendsMode() && thread.Kind == ThreadKind.World
						? "Kênh Thế Giới chưa có tin nhắn nào. Hãy gửi lời chào đầu tiên!\n(Tự động kiểm soát ngôn ngữ — không gửi link/cá cược)"
						: (IsOnlineFriendsMode() && thread.Kind == ThreadKind.Party
							? "Kênh Tổ Đội đã sẵn sàng! Trao đổi chiến thuật cùng thành viên trong phòng tại đây."
							: "Chưa có tin nhắn nào. Hãy gửi lời chào!")));
			var emptyLbl = new Label
			{
				Text = emptyText,
				HorizontalAlignment = HorizontalAlignment.Center,
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				MouseFilter = MouseFilterEnum.Ignore
			};
			emptyLbl.AddThemeFontOverride("font", BodyFont);
			emptyLbl.AddThemeFontSizeOverride("font_size", 26);
			emptyLbl.AddThemeColorOverride("font_color", new Color(0.46f, 0.39f, 0.33f, 0.85f));
			_messagesVBox.AddChild(emptyLbl);
			return;
		}

		foreach (var msg in thread.Messages)
		{
			_messagesVBox.AddChild(BuildChatBubbleRow(msg));
		}

		RequestScrollMessagesToBottom();
	}

	private static string FormatEntryPreviewText(ChatEntry entry)
	{
		if (entry == null) return string.Empty;
		return !string.IsNullOrEmpty(entry.StickerId) ? "[Nhãn dán]" : entry.Text;
	}

	private Control BuildChatBubbleRow(ChatEntry msg)
	{
		if (msg.IsSystemNotice)
		{
			var noticeCenter = new CenterContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
			var noticePanel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
			Color bg = msg.IsErrorNotice
				? new Color(0.96f, 0.86f, 0.85f, 0.96f)
				: new Color(0.98f, 0.93f, 0.78f, 0.96f);
			Color bd = msg.IsErrorNotice
				? new Color(0.78f, 0.24f, 0.22f, 0.85f)
				: new Color(0.78f, 0.56f, 0.14f, 0.85f);
			Color txtCol = msg.IsErrorNotice
				? new Color(0.60f, 0.12f, 0.12f, 1f)
				: new Color(0.46f, 0.30f, 0.05f, 1f);
			noticePanel.AddThemeStyleboxOverride("panel", MakeBox(bg, bd, 1, 10, 16, 8, 8));
			var noticeLbl = new Label
			{
				Text = msg.Text ?? string.Empty,
				HorizontalAlignment = HorizontalAlignment.Center,
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				CustomMinimumSize = new Vector2(560, 0),
				MouseFilter = MouseFilterEnum.Ignore
			};
			noticeLbl.AddThemeFontOverride("font", BodyFont);
			noticeLbl.AddThemeFontSizeOverride("font_size", 24);
			noticeLbl.AddThemeColorOverride("font_color", txtCol);
			noticePanel.AddChild(noticeLbl);
			noticeCenter.AddChild(noticePanel);
			return noticeCenter;
		}

		var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
		row.AddThemeConstantOverride("separation", 14);

		if (msg.IsSelf)
		{
			row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });

			var col = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = MouseFilterEnum.Pass };
			col.AddThemeConstantOverride("separation", 4);

			var metaLbl = new Label
			{
				Text = $"{msg.Sender} · {msg.TimeLabel}",
				HorizontalAlignment = HorizontalAlignment.Right,
				MouseFilter = MouseFilterEnum.Ignore
			};
			metaLbl.AddThemeFontOverride("font", BodyFont);
			metaLbl.AddThemeFontSizeOverride("font_size", 27);
			metaLbl.AddThemeColorOverride("font_color", new Color(0.14f, 0.48f, 0.43f, 1f));
			col.AddChild(metaLbl);
			col.AddChild(BuildChatMessageBody(msg));

			row.AddChild(col);
			return row;
		}

		var avatarFrame = new PanelContainer { CustomMinimumSize = new Vector2(76, 76), SizeFlagsVertical = SizeFlags.ShrinkBegin, MouseFilter = MouseFilterEnum.Pass };
		avatarFrame.AddThemeStyleboxOverride("panel", _avatarFrame);
		avatarFrame.AddChild(new TextureRect { Texture = PlayerAvatarCatalog.GetTexture(msg.SenderAvatarStyleIndex) ?? TexAvatar, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore });
		if (!string.IsNullOrWhiteSpace(msg.SenderId))
		{
			AttachProfileTapOverlay(avatarFrame, msg.SenderId, msg.Sender, msg.SenderAvatarStyleIndex);
		}
		row.AddChild(avatarFrame);

		var otherCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
		otherCol.AddThemeConstantOverride("separation", 5);

		var otherMetaRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
		otherMetaRow.AddThemeConstantOverride("separation", 10);

		var otherMetaLbl = new Label { Text = $"{msg.Sender} · {msg.TimeLabel}", MouseFilter = MouseFilterEnum.Ignore };
		otherMetaLbl.AddThemeFontOverride("font", BodyFont);
		otherMetaLbl.AddThemeFontSizeOverride("font_size", 27);
		otherMetaLbl.AddThemeColorOverride("font_color", new Color(0.45f, 0.32f, 0.22f, 1f));
		otherMetaRow.AddChild(otherMetaLbl);

		if (IsOnlineFriendsMode() && !string.IsNullOrWhiteSpace(msg.SenderId))
		{
			var capturedMsg = msg;
			var reportBtn = new Button
			{
				Text = "Báo cáo",
				FocusMode = FocusModeEnum.None,
				MouseFilter = MouseFilterEnum.Pass,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			reportBtn.AddThemeFontOverride("font", BodyFont);
			reportBtn.AddThemeFontSizeOverride("font_size", 23);
			var reportStyle = MakeBox(new Color(0.95f, 0.86f, 0.84f, 0.92f), new Color(0.76f, 0.28f, 0.24f, 0.72f), 1, 8, 8, 2, 2);
			ApplyButtonStyle(reportBtn, reportStyle, new Color(0.62f, 0.14f, 0.14f, 1f));
			reportBtn.Pressed += () =>
			{
				if (_suppressClickAfterDrag) return;
				OpenReportModal(capturedMsg);
			};
			otherMetaRow.AddChild(reportBtn);
		}

		otherCol.AddChild(otherMetaRow);
		otherCol.AddChild(BuildChatMessageBody(msg));

		row.AddChild(otherCol);
		row.AddChild(new Control { CustomMinimumSize = new Vector2(40, 0), MouseFilter = MouseFilterEnum.Ignore });
		return row;
	}

	private Control BuildChatMessageBody(ChatEntry msg)
	{
		Texture2D stickerTex = GetStickerTexture(msg.StickerId);
		if (stickerTex != null)
		{
			var wrap = new MarginContainer
			{
				SizeFlagsHorizontal = msg.IsSelf ? SizeFlags.ShrinkEnd : SizeFlags.ShrinkBegin,
				MouseFilter = MouseFilterEnum.Ignore
			};
			wrap.AddThemeConstantOverride("margin_top", 2);
			wrap.AddThemeConstantOverride("margin_bottom", 2);
			wrap.AddChild(new TextureRect
			{
				Texture = stickerTex,
				CustomMinimumSize = new Vector2(144, 144),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			});
			return wrap;
		}

		var bubble = new PanelContainer
		{
			SizeFlagsHorizontal = msg.IsSelf ? SizeFlags.ShrinkEnd : SizeFlags.ShrinkBegin,
			MouseFilter = MouseFilterEnum.Ignore
		};
		bubble.AddThemeStyleboxOverride("panel", msg.IsSelf ? _bubbleSelfTeal : _bubbleOtherLight);
		string safeText = msg.Text ?? string.Empty;
		if (string.IsNullOrWhiteSpace(safeText) && !string.IsNullOrEmpty(msg.StickerId))
		{
			safeText = "[Nhãn dán cũ]";
		}

		if (TryExtractRoomInvite(safeText, out string roomCode, out string detailLine, out string plainNote))
		{
			bubble.MouseFilter = MouseFilterEnum.Pass;
			var cardVBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			cardVBox.AddThemeConstantOverride("separation", 10);
			bubble.AddChild(cardVBox);

			if (!string.IsNullOrWhiteSpace(plainNote))
			{
				var noteLbl = new Label
				{
					Text = plainNote,
					AutowrapMode = TextServer.AutowrapMode.WordSmart,
					CustomMinimumSize = new Vector2(Mathf.Min(500, plainNote.Length * 17 + 40), 0),
					MouseFilter = MouseFilterEnum.Ignore
				};
				noteLbl.AddThemeFontOverride("font", BodyFont);
				noteLbl.AddThemeFontSizeOverride("font_size", 30);
				noteLbl.AddThemeColorOverride("font_color", msg.IsSelf ? Colors.White : new Color(0.18f, 0.13f, 0.11f, 1f));
				cardVBox.AddChild(noteLbl);
			}

			var inviteCard = new PanelContainer
			{
				CustomMinimumSize = new Vector2(468f, 0f),
				MouseFilter = MouseFilterEnum.Stop,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			inviteCard.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.03f, 0.14f, 0.19f, 0.96f),
				BorderColor = new Color(0.96f, 0.80f, 0.36f, 0.88f),
				BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
				CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomRight = 14, CornerRadiusBottomLeft = 14,
				ContentMarginLeft = 16f, ContentMarginRight = 14f, ContentMarginTop = 12f, ContentMarginBottom = 12f
			});

			string capturedCode = roomCode;
			void JoinThisRoom()
			{
				MobileUiHelper.HapticMedium();
				CloseDrawer();
				EmitSignal(SignalName.JoinRoomCodeRequested, capturedCode);
			}

			inviteCard.GuiInput += @event =>
			{
				if (IsPointerPress(@event))
				{
					inviteCard.AcceptEvent();
					JoinThisRoom();
				}
			};

			var cardRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			cardRow.AddThemeConstantOverride("separation", 14);
			inviteCard.AddChild(cardRow);

			var infoCol = new VBoxContainer
			{
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				MouseFilter = MouseFilterEnum.Ignore
			};
			infoCol.AddThemeConstantOverride("separation", 4);
			cardRow.AddChild(infoCol);

			var codeLbl = new Label
			{
				Text = $"Phòng #{roomCode}",
				MouseFilter = MouseFilterEnum.Ignore
			};
			if (MobileUiHelper.DisplayFont != null) codeLbl.AddThemeFontOverride("font", MobileUiHelper.DisplayFont);
			codeLbl.AddThemeFontSizeOverride("font_size", 27);
			codeLbl.AddThemeColorOverride("font_color", new Color(0.48f, 0.98f, 0.78f, 1f));
			infoCol.AddChild(codeLbl);

			var subLbl = new Label
			{
				Text = string.IsNullOrWhiteSpace(detailLine) ? "Bấm để tham gia phòng đấu" : detailLine,
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				MouseFilter = MouseFilterEnum.Ignore
			};
			subLbl.AddThemeFontOverride("font", BodyFont);
			subLbl.AddThemeFontSizeOverride("font_size", 22);
			subLbl.AddThemeColorOverride("font_color", new Color(0.95f, 0.92f, 0.78f, 0.94f));
			infoCol.AddChild(subLbl);

			var joinBtn = new Button
			{
				Text = "Vào ngay",
				CustomMinimumSize = new Vector2(152f, 52f),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			if (MobileUiHelper.DisplayFont != null) joinBtn.AddThemeFontOverride("font", MobileUiHelper.DisplayFont);
			joinBtn.AddThemeFontSizeOverride("font_size", 23);
			joinBtn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.94f, 1f));
			joinBtn.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.24f, 0.08f, 0.95f));
			joinBtn.AddThemeConstantOverride("outline_size", 3);
			var greenTex = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
			StyleBox joinStyle = greenTex != null
				? new StyleBoxTexture
				{
					Texture = greenTex,
					TextureMarginLeft = 28f, TextureMarginRight = 28f, TextureMarginTop = 12f, TextureMarginBottom = 12f,
					ContentMarginLeft = 14f, ContentMarginRight = 14f, ContentMarginTop = 6f, ContentMarginBottom = 6f
				}
				: MobileUiHelper.CreateSoftFrostedStyle(new Color(0.16f, 0.64f, 0.36f, 0.96f), padH: 14f, padV: 6f, radius: 12);
			joinBtn.AddThemeStyleboxOverride("normal", joinStyle);
			joinBtn.AddThemeStyleboxOverride("hover", joinStyle);
			joinBtn.AddThemeStyleboxOverride("pressed", joinStyle);
			joinBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
			joinBtn.Pressed += JoinThisRoom;
			UIButtonHelper.AttachBounceEffect(joinBtn, pressedScale: 0.94f);
			cardRow.AddChild(joinBtn);

			cardVBox.AddChild(inviteCard);
			return bubble;
		}

		var textLbl = new Label
		{
			Text = safeText,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			CustomMinimumSize = new Vector2(Mathf.Min(msg.IsSelf ? 540 : 560, safeText.Length * 17 + 48), 0),
			MouseFilter = MouseFilterEnum.Ignore
		};
		textLbl.AddThemeFontOverride("font", BodyFont);
		textLbl.AddThemeFontSizeOverride("font_size", 32);
		textLbl.AddThemeColorOverride("font_color", msg.IsSelf ? Colors.White : new Color(0.18f, 0.13f, 0.11f, 1f));
		bubble.AddChild(textLbl);
		return bubble;
	}

	private static bool TryExtractRoomInvite(string rawText, out string roomCode, out string detailLine, out string plainNote)
	{
		roomCode = string.Empty;
		detailLine = string.Empty;
		plainNote = string.Empty;
		if (string.IsNullOrWhiteSpace(rawText)) return false;

		var mBracket = RxBracketRoomInvite.Match(rawText);
		if (mBracket.Success)
		{
			roomCode = mBracket.Groups[1].Value.ToUpperInvariant();
			detailLine = mBracket.Groups[2].Value.Trim();
			return true;
		}

		var mBare = RxBareSixDigits.Match(rawText);
		if (mBare.Success)
		{
			roomCode = mBare.Groups[1].Value;
			detailLine = "Chạm để tham gia phòng ngay!";
			return true;
		}

		var mKey = RxKeywordRoomInvite.Match(rawText);
		if (mKey.Success)
		{
			roomCode = mKey.Groups[1].Value.ToUpperInvariant();
			plainNote = rawText.Trim();
			detailLine = "Chạm để tham gia phòng ngay!";
			return true;
		}

		return false;
	}

	private void BuildShareRoomQuickButton()
	{
		if (_chatInput == null || _shareRoomBtn != null) return;
		var hbox = _chatInput.GetParent();
		if (hbox == null) return;

		_shareRoomBtn = new Button
		{
			Name = "ShareRoomQuickBtn",
			Text = "Gửi phòng",
			Visible = false,
			CustomMinimumSize = new Vector2(142f, 56f),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (MobileUiHelper.DisplayFont != null) _shareRoomBtn.AddThemeFontOverride("font", MobileUiHelper.DisplayFont);
		_shareRoomBtn.AddThemeFontSizeOverride("font_size", 22);
		_shareRoomBtn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.92f, 1f));
		_shareRoomBtn.AddThemeColorOverride("font_outline_color", new Color(0.32f, 0.14f, 0.02f, 0.94f));
		_shareRoomBtn.AddThemeConstantOverride("outline_size", 3);
		var amberTex = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_amber.png");
		StyleBox st = amberTex != null
			? new StyleBoxTexture
			{
				Texture = amberTex,
				TextureMarginLeft = 26f, TextureMarginRight = 26f, TextureMarginTop = 12f, TextureMarginBottom = 12f,
				ContentMarginLeft = 14f, ContentMarginRight = 14f, ContentMarginTop = 6f, ContentMarginBottom = 6f
			}
			: MobileUiHelper.CreateSoftFrostedStyle(new Color(0.76f, 0.48f, 0.12f, 0.96f), padH: 14f, padV: 6f, radius: 12);
		_shareRoomBtn.AddThemeStyleboxOverride("normal", st);
		_shareRoomBtn.AddThemeStyleboxOverride("hover", st);
		_shareRoomBtn.AddThemeStyleboxOverride("pressed", st);
		_shareRoomBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		_shareRoomBtn.Pressed += OnShareActiveRoomToCurrentThread;
		UIButtonHelper.AttachBounceEffect(_shareRoomBtn, pressedScale: 0.94f);
		hbox.AddChild(_shareRoomBtn);
		if (_emojiBtn != null)
		{
			hbox.MoveChild(_shareRoomBtn, _emojiBtn.GetIndex());
		}
		UpdateShareRoomButtonVisibility();
	}

	private void UpdateShareRoomButtonVisibility()
	{
		if (_shareRoomBtn == null) return;
		var activeRoom = RealtimeMatchClient.Instance?.ActiveCustomRoom;
		bool hasRoom = activeRoom != null && !string.IsNullOrWhiteSpace(activeRoom.RoomCode);
		bool canShareHere = hasRoom && _activeThreadId != TeamThreadId && _activeThreadId != FriendsChannelId;
		_shareRoomBtn.Visible = canShareHere;
	}

	private void OnShareActiveRoomToCurrentThread()
	{
		var room = RealtimeMatchClient.Instance?.ActiveCustomRoom;
		if (room == null || string.IsNullOrWhiteSpace(room.RoomCode)) return;
		if (room.IsSearching)
		{
			MobileUiHelper.ShowCenterToast(this, "Đang tìm trận — hãy hủy tìm trước!");
			return;
		}
		MobileUiHelper.HapticMedium();

		var map = GameCatalog.FindMap(room.MapId);
		string modeTxt = string.Equals(room.TeamMode, "2v2", StringComparison.OrdinalIgnoreCase) ? "2 VS 2" : "1 VS 1";
		string inviteMsg = $"[Phòng #{room.RoomCode}] Mời đấu {modeTxt} · {map?.Name ?? "Chợ Đầu Mối"}!";

		if (IsOnlineFriendsMode())
		{
			_ = SendMessageOnlineAsync(_activeThreadId, text: inviteMsg);
			return;
		}
		AppendChatMessage(_activeThreadId, "Bạn", inviteMsg, isSelf: true);
	}

	private Texture2D GetThreadActionIcon(bool isPin)
	{
		if (isPin)
		{
			_texThreadPin ??= LoadTextureWithFallback("res://assets/sprites/icons/social/icon_thread_pin.png");
			return _texThreadPin;
		}
		_texThreadDelete ??= LoadTextureWithFallback("res://assets/sprites/icons/social/icon_thread_delete.png");
		return _texThreadDelete;
	}

	private static Texture2D LoadTextureWithFallback(string resPath)
	{
		if (string.IsNullOrEmpty(resPath)) return null;
		Texture2D tex = ResourceLoader.Exists(resPath) ? GD.Load<Texture2D>(resPath) : null;
		if (tex != null) return tex;

		string absPath = ProjectSettings.GlobalizePath(resPath);
		if (System.IO.File.Exists(absPath))
		{
			var img = Image.LoadFromFile(absPath);
			if (img != null) return ImageTexture.CreateFromImage(img);
		}
		return null;
	}

	private Texture2D GetStickerTexture(string stickerId)
	{
		if (string.IsNullOrEmpty(stickerId)) return null;
		if (_stickerTextures.TryGetValue(stickerId, out var cached)) return cached;

		var meta = GameCatalog.FindSticker(stickerId);
		if (meta == null) return null;

		Texture2D tex = LoadTextureWithFallback(meta.TexturePath);
		if (tex != null) _stickerTextures[stickerId] = tex;
		return tex;
	}

	private void OnEmojiPressed()
	{
		SetStickerTrayOpen(!_isStickerTrayOpen);
	}

	private void SetStickerTrayOpen(bool open)
	{
		_isStickerTrayOpen = open;
		if (_stickerTrayPanel == null) return;

		if (open)
		{
			CloseMenuDropdown();
			if (!_stickerTrayBuilt)
			{
				RebuildStickerTabs();
				RebuildStickerGrid();
				_stickerTrayBuilt = true;
			}
			_stickerTrayPanel.Visible = true;
			RequestScrollMessagesToBottom();
		}
		else
		{
			_stickerTrayPanel.Visible = false;
		}
	}

	private void RebuildStickerTabs()
	{
		if (_packTabsHBox == null) return;
		ClearChildren(_packTabsHBox);

		int quickChatIdx = GameCatalog.StickerPacks.Length;
		for (int i = 0; i <= quickChatIdx; i++)
		{
			int tabIdx = i;
			bool active = _activeStickerTabIndex == tabIdx;
			bool isQuickChat = tabIdx == quickChatIdx;

			string title = isQuickChat ? "Chat nhanh" : GameCatalog.StickerPacks[tabIdx].Name;
			Texture2D iconTex = isQuickChat
				? TexWorldIcon
				: GetStickerTexture(GameCatalog.StickerPacks[tabIdx].Items[0].Id);
			Color iconTint = (isQuickChat && !active) ? new Color(0.28f, 0.35f, 0.56f, 1f) : Colors.White;

			var tabBtn = new Button
			{
				CustomMinimumSize = new Vector2(0, 58),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			Color textCol = active ? new Color(1f, 0.98f, 0.92f, 1f) : new Color(0.24f, 0.18f, 0.14f, 1f);
			ApplyButtonStyle(tabBtn, active ? _stickerTabActiveStyle : _stickerTabIdleStyle, textCol);

			var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
			center.SetAnchorsPreset(LayoutPreset.FullRect);
			tabBtn.AddChild(center);

			var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			row.AddThemeConstantOverride("separation", 8);
			center.AddChild(row);

			if (iconTex != null)
			{
				row.AddChild(new TextureRect
				{
					Texture = iconTex,
					Modulate = iconTint,
					CustomMinimumSize = new Vector2(isQuickChat ? 36 : 38, isQuickChat ? 36 : 38),
					SizeFlagsVertical = SizeFlags.ShrinkCenter,
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
					MouseFilter = MouseFilterEnum.Ignore
				});
			}

			var lbl = new Label
			{
				Text = title,
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				MouseFilter = MouseFilterEnum.Ignore
			};
			lbl.AddThemeFontOverride("font", OrcishFont);
			lbl.AddThemeFontSizeOverride("font_size", 28);
			lbl.AddThemeColorOverride("font_color", textCol);
			row.AddChild(lbl);

			tabBtn.Pressed += () =>
			{
				_activeStickerTabIndex = tabIdx;
				RebuildStickerTabs();
				RebuildStickerGrid();
			};
			_packTabsHBox.AddChild(tabBtn);
			UIButtonHelper.AttachBounceEffect(tabBtn);
		}
	}

	private void RebuildStickerGrid()
	{
		if (_stickerGrid == null) return;
		ClearChildren(_stickerGrid);
		if (_stickerScroll != null) _stickerScroll.ScrollVertical = 0;

		if (_activeStickerTabIndex >= GameCatalog.StickerPacks.Length)
		{
			_stickerGrid.Columns = 2;
			foreach (string phrase in GameCatalog.QuickChatPhrases)
			{
				string chosen = phrase;
				var qBtn = new Button
				{
					CustomMinimumSize = new Vector2(0, 72),
					SizeFlagsHorizontal = SizeFlags.ExpandFill,
					FocusMode = FocusModeEnum.None,
					MouseFilter = MouseFilterEnum.Pass,
					MouseDefaultCursorShape = CursorShape.PointingHand,
					ClipText = true,
					Text = chosen
				};
				qBtn.AddThemeFontOverride("font", OrcishFont);
				qBtn.AddThemeFontSizeOverride("font_size", 31);
				ApplyButtonStyle(qBtn, _quickChatBtnStyle, new Color(0.20f, 0.14f, 0.11f, 1f));
				qBtn.Pressed += () =>
				{
					if (_suppressClickAfterDrag) return;
					if (IsOnlineFriendsMode())
					{
						_ = SendMessageOnlineAsync(_activeThreadId, text: chosen);
						return;
					}
					AppendChatMessage(_activeThreadId, "Bạn", chosen, isSelf: true);
				};
				_stickerGrid.AddChild(qBtn);
				UIButtonHelper.AttachBounceEffect(qBtn);
			}
			return;
		}

		_stickerGrid.Columns = 4;
		var pack = GameCatalog.StickerPacks[_activeStickerTabIndex];
		foreach (var st in pack.Items)
		{
			string stickerId = st.Id;
			var tileBtn = new Button
			{
				CustomMinimumSize = new Vector2(0, 124),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				FocusMode = FocusModeEnum.None,
				MouseFilter = MouseFilterEnum.Pass,
				MouseDefaultCursorShape = CursorShape.PointingHand,
				TooltipText = st.Label
			};
			ApplyButtonStyle(tileBtn, _stickerTileStyle, Colors.White);

			var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
			margin.SetAnchorsPreset(LayoutPreset.FullRect);
			margin.AddThemeConstantOverride("margin_left", 8);
			margin.AddThemeConstantOverride("margin_top", 8);
			margin.AddThemeConstantOverride("margin_right", 8);
			margin.AddThemeConstantOverride("margin_bottom", 8);
			tileBtn.AddChild(margin);

			margin.AddChild(new TextureRect
			{
				Texture = GetStickerTexture(stickerId),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			});

			tileBtn.Pressed += () =>
			{
				if (_suppressClickAfterDrag) return;
				if (IsOnlineFriendsMode())
				{
					SetStickerTrayOpen(false);
					_ = SendMessageOnlineAsync(_activeThreadId, text: null, stickerId: stickerId);
					return;
				}
				AppendChatMessage(_activeThreadId, "Bạn", "", isSelf: true, stickerId: stickerId);
			};

			_stickerGrid.AddChild(tileBtn);
			UIButtonHelper.AttachBounceEffect(tileBtn);
		}
	}

	private void OnSendPressed()
	{
		if (_chatInput == null || string.IsNullOrWhiteSpace(_chatInput.Text)) return;
		string txt = _chatInput.Text.Trim();
		_chatInput.Text = string.Empty;
		if (_threads.TryGetValue(_activeThreadId, out var curThread))
		{
			curThread.DraftText = string.Empty;
		}
		if (IsOnlineFriendsMode())
		{
			_ = SendMessageOnlineAsync(_activeThreadId, text: txt);
			return;
		}
		AppendChatMessage(_activeThreadId, "Bạn", txt, isSelf: true);
	}

	private void AppendChatMessage(string threadId, string sender, string text, bool isSelf, string stickerId = null, string messageId = null, string timeLabel = null, bool isSystemNotice = false, bool isErrorNotice = false, string senderId = null, int senderAvatarStyleIndex = 0)
	{
		if (!_threads.TryGetValue(threadId, out var thread)) return;

		if (!string.IsNullOrEmpty(messageId) && thread.Messages.Any(m => m.MessageId == messageId))
		{
			return;
		}

		bool wasHidden = thread.IsHiddenInInbox;
		thread.IsHiddenInInbox = false;
		string nowStr = string.IsNullOrWhiteSpace(timeLabel) ? DateTime.Now.ToString("HH:mm") : timeLabel;
		var entry = new ChatEntry
		{
			MessageId = messageId,
			SenderId = senderId,
			Sender = sender,
			SenderAvatarStyleIndex = senderAvatarStyleIndex,
			Text = text,
			StickerId = stickerId,
			IsSelf = isSelf,
			IsSystemNotice = isSystemNotice,
			IsErrorNotice = isErrorNotice,
			TimeLabel = nowStr
		};
		thread.Messages.Add(entry);

		if (!isSystemNotice)
		{
			thread.LastPreviewSender = sender;
			thread.LastPreviewText = FormatEntryPreviewText(entry);
			thread.LastPreviewTime = nowStr;

			string tag = threadId switch
			{
				FriendsChannelId => "[Bạn bè]",
				WorldThreadId => "[Thế giới]",
				TeamThreadId => "[Tổ đội]",
				_ => $"[{thread.Title}]"
			};
			_recentFeed.Add((tag, sender, FormatEntryPreviewText(entry)));
			if (_recentFeed.Count > 20) _recentFeed.RemoveAt(0);
		}

		if (threadId == _activeThreadId)
		{
			if (_messagesVBox != null && thread.Messages.Count > 1)
			{
				_messagesVBox.AddChild(BuildChatBubbleRow(entry));
				RequestScrollMessagesToBottom();
			}
			else
			{
				RefreshActiveChatConversation();
			}
		}
		if (_isListExpanded || wasHidden) RebuildLeftThreadsColumn();
		EmitSignal(SignalName.PreviewUpdated);
	}

	private static string FormatServerTime(string isoString)
	{
		if (!string.IsNullOrWhiteSpace(isoString) && DateTimeOffset.TryParse(isoString, out var dto))
		{
			return dto.ToLocalTime().ToString("HH:mm");
		}
		return DateTime.Now.ToString("HH:mm");
	}

	private static string FormatFriendStatusSubtitle(FriendMeta friend)
	{
		if (friend == null) return "Ngoại tuyến";
		if (!friend.IsOnline) return "Ngoại tuyến";
		return friend.IsInMatch ? "Đang trong trận" : "Trực tuyến";
	}

	public void NotifyOnlineSocialChanged()
	{
		if (!IsInstanceValid(this) || !IsInsideTree() || !IsOnlineFriendsMode()) return;
		_ = RefreshServerFriendsAndChatsAsync();
	}

	private async Task RefreshServerFriendsAndChatsAsync()
	{
		await RefreshServerFriendsOverviewAsync();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		await RefreshServerChatConversationsAsync();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		if (_threads.TryGetValue(WorldThreadId, out var worldThread) && !worldThread.HistoryLoaded)
		{
			await LoadWorldHistoryOnlineAsync();
		}
		if (IsInstanceValid(this) && IsInsideTree() && _isInParty && _threads.TryGetValue(TeamThreadId, out var teamThread) && !teamThread.HistoryLoaded)
		{
			await LoadTeamHistoryOnlineAsync();
		}
	}

	private async Task LoadWorldHistoryOnlineAsync()
	{
		var api = ApiClient.Instance;
		if (api == null || !IsOnlineFriendsMode()) return;
		if (!_threads.TryGetValue(WorldThreadId, out var worldThread) || worldThread.IsLoadingHistory) return;

		worldThread.IsLoadingHistory = true;
		if (_activeThreadId == WorldThreadId) RefreshActiveChatConversation();

		try
		{
			var res = await api.GetWorldMessagesAsync(limit: 40);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (!res.Success || res.Data == null) return;

			worldThread.ConversationId = res.Data.ConversationId;
			worldThread.Subtitle = "Kênh chung";

			worldThread.Messages.Clear();
			if (res.Data.Messages != null)
			{
				foreach (var m in res.Data.Messages)
				{
					string sender = m.IsSelf ? "Bạn" : (m.SenderName ?? "Người chơi");
					worldThread.Messages.Add(new ChatEntry
					{
						MessageId = m.Id,
						SenderId = m.SenderId,
						Sender = sender,
						SenderAvatarStyleIndex = m.SenderAvatarStyleIndex,
						Text = m.Text ?? string.Empty,
						StickerId = m.StickerId,
						IsSelf = m.IsSelf,
						TimeLabel = FormatServerTime(m.CreatedAt)
					});
				}
			}

			worldThread.HistoryLoaded = true;
			if (worldThread.Messages.Count > 0)
			{
				var last = worldThread.Messages[^1];
				worldThread.LastPreviewSender = last.Sender;
				worldThread.LastPreviewText = FormatEntryPreviewText(last);
				worldThread.LastPreviewTime = last.TimeLabel;

				if (_recentFeed.Count == 0)
				{
					foreach (var recent in worldThread.Messages.TakeLast(2))
					{
						_recentFeed.Add(("[Thế giới]", recent.Sender, FormatEntryPreviewText(recent)));
					}
				}
			}
		}
		finally
		{
			worldThread.IsLoadingHistory = false;
			if (IsInstanceValid(this) && IsInsideTree())
			{
				RefreshAllDrawerUI();
				EmitSignal(SignalName.PreviewUpdated);
			}
		}
	}

	private async Task LoadTeamHistoryOnlineAsync()
	{
		var api = ApiClient.Instance;
		if (api == null || !IsOnlineFriendsMode()) return;
		if (!_threads.TryGetValue(TeamThreadId, out var teamThread) || teamThread.IsLoadingHistory) return;

		teamThread.IsLoadingHistory = true;
		if (_activeThreadId == TeamThreadId) RefreshActiveChatConversation();

		try
		{
			var res = await api.GetTeamMessagesAsync(limit: 40);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (!res.Success || res.Data == null) return;

			if (!res.Data.Active)
			{
				DisbandPartyConversation();
				return;
			}

			teamThread.ConversationId = res.Data.ConversationId;
			if (!string.IsNullOrWhiteSpace(res.Data.RoomCode))
			{
				string modeTxt = !string.IsNullOrWhiteSpace(res.Data.TeamMode) ? $" · {res.Data.TeamMode}" : string.Empty;
				teamThread.Subtitle = $"Phòng {res.Data.RoomCode}{modeTxt}";
			}

			teamThread.Messages.Clear();
			if (res.Data.Messages != null)
			{
				foreach (var m in res.Data.Messages)
				{
					string sender = m.IsSelf ? "Bạn" : (m.SenderName ?? "Đồng đội");
					teamThread.Messages.Add(new ChatEntry
					{
						MessageId = m.Id,
						SenderId = m.SenderId,
						Sender = sender,
						SenderAvatarStyleIndex = m.SenderAvatarStyleIndex,
						Text = m.Text ?? string.Empty,
						StickerId = m.StickerId,
						IsSelf = m.IsSelf,
						TimeLabel = FormatServerTime(m.CreatedAt)
					});
				}
			}

			teamThread.HistoryLoaded = true;
			if (teamThread.Messages.Count > 0)
			{
				var last = teamThread.Messages[^1];
				teamThread.LastPreviewSender = last.Sender;
				teamThread.LastPreviewText = FormatEntryPreviewText(last);
				teamThread.LastPreviewTime = last.TimeLabel;
			}
		}
		finally
		{
			teamThread.IsLoadingHistory = false;
			if (IsInstanceValid(this) && IsInsideTree())
			{
				RefreshAllDrawerUI();
				EmitSignal(SignalName.PreviewUpdated);
			}
		}
	}

	private void OnRealtimeCustomRoomUpdated(RealtimeCustomRoomDto room)
	{
		if (!IsInstanceValid(this) || !IsInsideTree() || !IsOnlineFriendsMode()) return;
		if (room == null || string.IsNullOrWhiteSpace(room.RoomCode)) return;

		bool roomChanged = !string.Equals(_activeTeamRoomCode, room.RoomCode, StringComparison.OrdinalIgnoreCase);
		_activeTeamRoomCode = room.RoomCode;

		SetPartyActive(true);
		if (_threads.TryGetValue(TeamThreadId, out var teamThread))
		{
			teamThread.Subtitle = $"Phòng {room.RoomCode} · {room.TeamMode}";
			if (roomChanged)
			{
				teamThread.ConversationId = null;
				teamThread.Messages.Clear();
				teamThread.HistoryLoaded = false;
				teamThread.LastPreviewSender = string.Empty;
				teamThread.LastPreviewText = string.Empty;
				teamThread.LastPreviewTime = string.Empty;
			}
			_ = LoadTeamHistoryOnlineAsync();
		}
		RefreshAllDrawerUI();
	}

	private void OnRealtimeCustomRoomLeft()
	{
		if (!IsInstanceValid(this) || !IsInsideTree() || !IsOnlineFriendsMode()) return;
		_activeTeamRoomCode = string.Empty;
		DisbandPartyConversation();
		UpdateShareRoomButtonVisibility();
	}

	private void OnRealtimeWorldChatMessageReceived(RealtimeChannelChatEventDto evt)
	{
		if (!IsInstanceValid(this) || !IsInsideTree() || evt?.Message == null) return;
		if (!string.IsNullOrEmpty(evt.Message.SenderId) && _blockedPlayers.Any(b => b.Id == evt.Message.SenderId))
		{
			return;
		}
		if (!_threads.TryGetValue(WorldThreadId, out var worldThread)) return;

		if (!string.IsNullOrWhiteSpace(evt.ConversationId))
		{
			worldThread.ConversationId = evt.ConversationId;
		}

		string senderName = evt.Message.IsSelf ? "Bạn" : (evt.Message.SenderName ?? "Người chơi");
		AppendChatMessage(
			WorldThreadId,
			senderName,
			evt.Message.Text ?? string.Empty,
			isSelf: evt.Message.IsSelf,
			stickerId: evt.Message.StickerId,
			messageId: evt.Message.Id,
			timeLabel: FormatServerTime(evt.Message.CreatedAt),
			senderId: evt.Message.SenderId,
			senderAvatarStyleIndex: evt.Message.SenderAvatarStyleIndex);

		bool viewingNow = Visible && _activeThreadId == WorldThreadId;
		if (!evt.Message.IsSelf && !viewingNow)
		{
			worldThread.UnreadCount += 1;
		}

		UpdateBadges();
		RebuildLeftThreadsColumn();
		EmitSignal(SignalName.PreviewUpdated);
	}

	private void OnRealtimeTeamChatMessageReceived(RealtimeChannelChatEventDto evt)
	{
		if (!IsInstanceValid(this) || !IsInsideTree() || evt?.Message == null) return;
		if (!string.IsNullOrEmpty(evt.Message.SenderId) && _blockedPlayers.Any(b => b.Id == evt.Message.SenderId))
		{
			return;
		}

		if (!_threads.ContainsKey(TeamThreadId))
		{
			SetPartyActive(true);
		}
		if (!_threads.TryGetValue(TeamThreadId, out var teamThread)) return;

		if (!string.IsNullOrWhiteSpace(evt.ConversationId))
		{
			teamThread.ConversationId = evt.ConversationId;
		}
		if (!string.IsNullOrWhiteSpace(evt.RoomCode))
		{
			teamThread.Subtitle = $"Phòng {evt.RoomCode}";
		}

		string senderName = evt.Message.IsSelf ? "Bạn" : (evt.Message.SenderName ?? "Đồng đội");
		AppendChatMessage(
			TeamThreadId,
			senderName,
			evt.Message.Text ?? string.Empty,
			isSelf: evt.Message.IsSelf,
			stickerId: evt.Message.StickerId,
			messageId: evt.Message.Id,
			timeLabel: FormatServerTime(evt.Message.CreatedAt),
			senderId: evt.Message.SenderId,
			senderAvatarStyleIndex: evt.Message.SenderAvatarStyleIndex);

		bool viewingNow = Visible && _activeThreadId == TeamThreadId;
		if (!evt.Message.IsSelf && !viewingNow)
		{
			teamThread.UnreadCount += 1;
		}

		UpdateBadges();
		RebuildLeftThreadsColumn();
		EmitSignal(SignalName.PreviewUpdated);
	}

	private async Task RefreshServerChatConversationsAsync()
	{
		var api = ApiClient.Instance;
		if (api == null || !IsOnlineFriendsMode()) return;

		var res = await api.GetDirectConversationsAsync();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		if (!res.Success || res.Data == null) return;

		var serverFriendIds = new HashSet<string>();
		var feedCandidates = new List<(DateTimeOffset At, string Tag, string Sender, string Text)>();

		foreach (var conv in res.Data)
		{
			if (conv?.Friend == null || string.IsNullOrWhiteSpace(conv.Friend.PlayerId)) continue;
			string friendId = conv.Friend.PlayerId;
			serverFriendIds.Add(friendId);

			var mappedFriend = PlayerDataManager.MapServerFriendPeer(conv.Friend);
			if (!_threads.TryGetValue(friendId, out var thread))
			{
				thread = new ChatThread
				{
					Id = friendId,
					Kind = ThreadKind.DirectMessage
				};
				AddThread(thread);
			}

			thread.ConversationId = conv.ConversationId;
			thread.Title = mappedFriend.Name;
			thread.Subtitle = FormatFriendStatusSubtitle(mappedFriend);
			thread.IsPinned = conv.IsPinned;
			thread.PinnedOrder = conv.PinnedOrder;
			thread.IsHiddenInInbox = conv.IsHidden;
			if (conv.PinnedOrder > _pinCounter) _pinCounter = conv.PinnedOrder;

			// Nếu đang mở sẵn hộp thoại này thì giữ unread = 0
			bool viewingThisNow = Visible && _activeThreadId == friendId;
			thread.UnreadCount = viewingThisNow ? 0 : Math.Max(0, conv.UnreadCount);

			if (conv.LastMessage != null)
			{
				string senderLabel = conv.LastMessage.IsSelf ? "Bạn" : conv.LastMessage.SenderName;
				string previewTxt = !string.IsNullOrEmpty(conv.LastMessage.StickerId)
					? "[Nhãn dán]"
					: (conv.LastMessage.Text ?? string.Empty);
				thread.LastPreviewSender = senderLabel;
				thread.LastPreviewText = previewTxt;
				thread.LastPreviewTime = FormatServerTime(conv.LastMessage.CreatedAt);

				DateTimeOffset.TryParse(conv.LastMessage.CreatedAt, out var ts);
				feedCandidates.Add((ts, $"[{thread.Title}]", senderLabel, previewTxt));
			}
		}

		// Xóa các DM thread của người không còn là bạn bè (đã xóa hoặc chặn)
		var staleIds = _threads.Values
			.Where(t => t.Kind == ThreadKind.DirectMessage && !serverFriendIds.Contains(t.Id))
			.Select(t => t.Id)
			.ToList();
		foreach (string staleId in staleIds)
		{
			_threads.Remove(staleId);
			_threadOrder.Remove(staleId);
			if (_activeThreadId == staleId) _activeThreadId = FriendsChannelId;
		}

		if (feedCandidates.Count > 0)
		{
			_recentFeed.Clear();
			foreach (var item in feedCandidates.OrderBy(x => x.At).TakeLast(10))
			{
				_recentFeed.Add((item.Tag, item.Sender, item.Text));
			}
		}

		// Nếu đang ở tab hướng dẫn mặc định mà đã có bạn bè -> tự chọn người bạn đầu tiên để chat luôn
		if (_activeThreadId == FriendsChannelId)
		{
			string firstDm = GetOrderedVisibleThreadIds()
				.FirstOrDefault(id => _threads.TryGetValue(id, out var t) && t.Kind == ThreadKind.DirectMessage);
			if (!string.IsNullOrEmpty(firstDm))
			{
				_activeThreadId = firstDm;
				if (Visible && _threads.TryGetValue(firstDm, out var dmThread))
				{
					_ = EnsureDirectThreadLoadedAndReadAsync(dmThread);
				}
			}
		}

		RefreshAllDrawerUI();
		EmitSignal(SignalName.PreviewUpdated);
	}

	private async Task EnsureDirectThreadLoadedAndReadAsync(ChatThread thread, bool forceMarkRead = false)
	{
		if (thread == null || thread.Kind != ThreadKind.DirectMessage || !IsOnlineFriendsMode()) return;
		var api = ApiClient.Instance;
		if (api == null) return;

		if (!thread.HistoryLoaded)
		{
			if (thread.IsLoadingHistory) return;
			thread.IsLoadingHistory = true;
			if (_activeThreadId == thread.Id) RefreshActiveChatConversation();

			try
			{
				var res = await api.OpenDirectConversationAsync(thread.Id, limit: 40);
				if (!IsInstanceValid(this) || !IsInsideTree()) return;

				if (res.Success && res.Data != null)
				{
					thread.ConversationId = res.Data.ConversationId;
					if (res.Data.Friend != null)
					{
						var peer = PlayerDataManager.MapServerFriendPeer(res.Data.Friend);
						thread.Title = peer.Name;
						thread.Subtitle = FormatFriendStatusSubtitle(peer);
					}

					// Giữ lại thông báo hệ thống cục bộ nếu có, nạp lại tin nhắn thật từ server
					thread.Messages.Clear();
					if (res.Data.Messages != null)
					{
						foreach (var m in res.Data.Messages)
						{
							thread.Messages.Add(new ChatEntry
							{
								MessageId = m.Id,
								SenderId = m.SenderId,
								Sender = m.IsSelf ? "Bạn" : (m.SenderName ?? thread.Title),
								SenderAvatarStyleIndex = m.SenderAvatarStyleIndex,
								Text = m.Text ?? string.Empty,
								StickerId = m.StickerId,
								IsSelf = m.IsSelf,
								TimeLabel = FormatServerTime(m.CreatedAt)
							});
						}
					}
					thread.HistoryLoaded = true;
					thread.UnreadCount = 0;

					if (thread.Messages.Count > 0)
					{
						var last = thread.Messages[^1];
						thread.LastPreviewSender = last.Sender;
						thread.LastPreviewText = FormatEntryPreviewText(last);
						thread.LastPreviewTime = last.TimeLabel;
					}
				}
			}
			finally
			{
				thread.IsLoadingHistory = false;
				if (IsInstanceValid(this) && IsInsideTree())
				{
					RefreshAllDrawerUI();
					EmitSignal(SignalName.PreviewUpdated);
				}
			}
			return;
		}

		if (forceMarkRead && !string.IsNullOrEmpty(thread.ConversationId))
		{
			string latestMsgId = thread.Messages.LastOrDefault(m => !string.IsNullOrEmpty(m.MessageId))?.MessageId;
			_ = api.MarkConversationReadAsync(thread.ConversationId, latestMsgId);
		}
	}

	private async Task SendMessageOnlineAsync(string threadId, string text = null, string stickerId = null)
	{
		if (!_threads.TryGetValue(threadId, out var thread)) return;

		if (thread.Kind == ThreadKind.FriendsFeed)
		{
			AppendChatMessage(
				threadId,
				"Hệ thống",
				"Vui lòng chọn Kênh Thế Giới, Tổ Đội hoặc một người bạn ở cột bên trái để gửi tin nhắn!",
				isSelf: false,
				isSystemNotice: true,
				isErrorNotice: false);
			return;
		}

		var api = ApiClient.Instance;
		if (api == null || _isSendingChatMessage) return;

		_isSendingChatMessage = true;
		if (_sendBtn != null) _sendBtn.Disabled = true;
		try
		{
			ApiResult<SendChatMessageResultDto> res = thread.Kind switch
			{
				ThreadKind.World => await api.SendWorldMessageAsync(text, stickerId),
				ThreadKind.Party => await api.SendTeamMessageAsync(text, stickerId),
				_ => await api.SendDirectMessageAsync(thread.Id, text, stickerId)
			};
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (!res.Success || res.Data?.Message == null)
			{
				string errMsg = !string.IsNullOrWhiteSpace(res.Message)
					? res.Message
					: "Không thể gửi tin nhắn. Vui lòng thử lại!";
				AppendChatMessage(
					threadId,
					"Kiểm duyệt",
					errMsg,
					isSelf: false,
					isSystemNotice: true,
					isErrorNotice: true);
				return;
			}

			thread.ConversationId = res.Data.ConversationId;
			var msg = res.Data.Message;
			AppendChatMessage(
				threadId,
				"Bạn",
				msg.Text ?? string.Empty,
				isSelf: true,
				stickerId: msg.StickerId,
				messageId: msg.Id,
				timeLabel: FormatServerTime(msg.CreatedAt));

			if (res.Data.Moderated)
			{
				string notice = !string.IsNullOrWhiteSpace(res.Data.ModerationNotice)
					? res.Data.ModerationNotice
					: "Một số từ ngữ không phù hợp đã được hệ thống tự động ẩn đi.";
				AppendChatMessage(
					threadId,
					"Kiểm duyệt",
					notice,
					isSelf: false,
					isSystemNotice: true,
					isErrorNotice: false);
			}
		}
		finally
		{
			_isSendingChatMessage = false;
			if (IsInstanceValid(this) && _sendBtn != null) _sendBtn.Disabled = false;
		}
	}

	private async Task PersistConversationPreferencesAsync(string conversationId, bool? isPinned = null, bool? isHidden = null)
	{
		var api = ApiClient.Instance;
		if (api == null || string.IsNullOrEmpty(conversationId)) return;
		try
		{
			await api.UpdateConversationPreferencesAsync(conversationId, isPinned, isHidden);
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[LobbySocialDrawer] Không lưu được tùy chọn hội thoại: {ex.Message}");
		}
	}

	private void OnRealtimeChatMessageReceived(RealtimeChatMessageEventDto evt)
	{
		if (!IsInstanceValid(this) || !IsInsideTree() || evt?.Message == null) return;
		string friendId = !string.IsNullOrWhiteSpace(evt.FriendId) ? evt.FriendId : evt.Message.SenderId;
		if (string.IsNullOrWhiteSpace(friendId)) return;

		if (!_threads.TryGetValue(friendId, out var thread))
		{
			var knownFriend = _friends.FirstOrDefault(f => f.Id == friendId);
			thread = new ChatThread
			{
				Id = friendId,
				ConversationId = evt.ConversationId,
				Title = knownFriend?.Name ?? evt.Message.SenderName ?? "Bạn bè",
				Subtitle = "Trực tuyến",
				Kind = ThreadKind.DirectMessage
			};
			AddThread(thread);
		}
		else
		{
			if (!string.IsNullOrWhiteSpace(evt.ConversationId)) thread.ConversationId = evt.ConversationId;
			thread.Subtitle = "Trực tuyến";
		}

		string senderName = evt.Message.IsSelf ? "Bạn" : (evt.Message.SenderName ?? thread.Title);
		AppendChatMessage(
			friendId,
			senderName,
			evt.Message.Text ?? string.Empty,
			isSelf: evt.Message.IsSelf,
			stickerId: evt.Message.StickerId,
			messageId: evt.Message.Id,
			timeLabel: FormatServerTime(evt.Message.CreatedAt),
			senderId: evt.Message.SenderId,
			senderAvatarStyleIndex: evt.Message.SenderAvatarStyleIndex);

		if (!evt.Message.IsSelf) AudioManager.Instance?.PlaySfx("message", -14f, 0f);
		bool viewingNow = Visible && _activeThreadId == friendId;
		if (!evt.Message.IsSelf)
		{
			if (viewingNow)
			{
				thread.UnreadCount = 0;
				if (!string.IsNullOrEmpty(thread.ConversationId))
				{
					_ = ApiClient.Instance?.MarkConversationReadAsync(thread.ConversationId, evt.Message.Id);
				}
			}
			else
			{
				thread.UnreadCount += 1;
			}
		}

		UpdateBadges();
		RebuildLeftThreadsColumn();
		EmitSignal(SignalName.PreviewUpdated);
	}

	private void RequestScrollMessagesToBottom()
	{
		_pendingScrollBottomFrames = 3;
		CallDeferred(MethodName.ScrollMessagesToBottom);
	}

	private void OnMessagesScrollBarChanged()
	{
		if (_pendingScrollBottomFrames > 0)
		{
			ScrollMessagesToBottom();
		}
	}

	private void ScrollMessagesToBottom()
	{
		var vBar = _messagesScroll?.GetVScrollBar();
		if (vBar != null) _messagesScroll.ScrollVertical = (int)vBar.MaxValue;
	}

	// ============================================================
	// Dropdown 3 mục góc phải (Bạn bè, Thêm bạn, Lời mời)
	// ============================================================

	private void ToggleMenuDropdown()
	{
		if (_menuDropdown == null) return;
		if (_menuDropdown.Visible)
			CloseMenuDropdown();
		else
		{
			UpdateBadges();
			if (_dropdownBackdrop != null) _dropdownBackdrop.Visible = true;
			_menuDropdown.Visible = true;
			_menuDropdown.MoveToFront();
		}
	}

	private void CloseMenuDropdown()
	{
		if (_dropdownBackdrop != null) _dropdownBackdrop.Visible = false;
		if (_menuDropdown != null) _menuDropdown.Visible = false;
	}

	// ============================================================
	// Popup Bạn Bè / Thêm Bạn / Lời Mời (Không shadow, sạch sẽ)
	// ============================================================

	private void OpenSocialModal(SocialModalMode mode)
	{
		SwitchSocialModalMode(mode);
		if (_socialModal == null) return;

		if (IsOnlineFriendsMode())
		{
			_ = RefreshServerFriendsOverviewAsync();
		}

		_socialModal.Visible = true;
		_socialModal.MoveToFront();
		if (_socialModalBackdrop != null) _socialModalBackdrop.Modulate = new Color(1, 1, 1, 0);
		if (_socialDialogBox != null)
		{
			_socialDialogBox.PivotOffset = _socialDialogBox.Size / 2f;
			_socialDialogBox.Scale = new Vector2(0.88f, 0.88f);
			_socialDialogBox.Modulate = new Color(1, 1, 1, 0);
		}

		_modalTween?.Kill();
		_modalTween = CreateTween().SetParallel(true);
		if (_socialModalBackdrop != null) _modalTween.TweenProperty(_socialModalBackdrop, "modulate:a", 1f, 0.16f);
		if (_socialDialogBox != null)
		{
			_modalTween.TweenProperty(_socialDialogBox, "scale", Vector2.One, 0.20f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			_modalTween.TweenProperty(_socialDialogBox, "modulate:a", 1f, 0.16f);
		}
	}

	private void CloseSocialModal()
	{
		CloseDeleteConfirm();
		if (_socialModal == null || !_socialModal.Visible) return;

		_modalTween?.Kill();
		_modalTween = CreateTween().SetParallel(true);
		if (_socialModalBackdrop != null) _modalTween.TweenProperty(_socialModalBackdrop, "modulate:a", 0f, 0.14f);
		if (_socialDialogBox != null)
		{
			_socialDialogBox.PivotOffset = _socialDialogBox.Size / 2f;
			_modalTween.TweenProperty(_socialDialogBox, "scale", new Vector2(0.90f, 0.90f), 0.14f);
			_modalTween.TweenProperty(_socialDialogBox, "modulate:a", 0f, 0.14f);
		}
		_modalTween.Chain().TweenCallback(Callable.From(() => _socialModal.Visible = false));
	}

	private void SwitchSocialModalMode(SocialModalMode mode)
	{
		_modalMode = mode;

		if (_modalTitleLabel != null)
		{
			_modalTitleLabel.Text = mode switch
			{
				SocialModalMode.FriendsHub => "Bạn Bè",
				SocialModalMode.FriendsList => "Danh Sách Bạn Bè",
				SocialModalMode.RequestsList => "Yêu Cầu Kết Bạn",
				SocialModalMode.AddFriend => "Tìm Bạn Bè",
				SocialModalMode.BlockedList => "Danh Sách Đã Chặn",
				_ => "Bạn Bè"
			};
		}

		if (_backModalBtn != null)
		{
			_backModalBtn.Visible = mode == SocialModalMode.FriendsList
				|| mode == SocialModalMode.RequestsList
				|| mode == SocialModalMode.BlockedList;
		}
		if (_searchRow != null)
		{
			_searchRow.Visible = mode == SocialModalMode.AddFriend;
		}

		RebuildSocialModalBody();
	}

	private void RebuildSocialModalBody()
	{
		if (_modalContentVBox == null) return;
		ClearChildren(_modalContentVBox);

		switch (_modalMode)
		{
			case SocialModalMode.FriendsHub:
				AddHubMenuRow("Yêu Cầu Kết Bạn", TexSocialRequest, _requests.Count, () => SwitchSocialModalMode(SocialModalMode.RequestsList));
				AddHubMenuRow("Danh Sách Bạn Bè", TexSocialGroup, 0, () => SwitchSocialModalMode(SocialModalMode.FriendsList), $"({_friends.Count})");
				if (IsOnlineFriendsMode())
				{
					AddHubMenuRow("Người Đã Chặn", TexSocialGroup, 0, () => SwitchSocialModalMode(SocialModalMode.BlockedList), $"({_blockedPlayers.Count})");
				}
				break;

			case SocialModalMode.FriendsList:
				if (_friends.Count == 0)
				{
					AddModalEmptyHint("Chưa có bạn bè nào — hãy vào mục Tìm Bạn Bè để kết bạn!");
				}
				else
				{
					foreach (var friend in _friends)
					{
						AddFriendManageCard(friend);
					}
				}
				break;

			case SocialModalMode.BlockedList:
				if (_blockedPlayers.Count == 0)
				{
					AddModalEmptyHint("Bạn chưa chặn người chơi nào.");
				}
				else
				{
					foreach (var blocked in _blockedPlayers.ToArray())
					{
						AddBlockedPlayerCard(blocked);
					}
				}
				break;

			case SocialModalMode.RequestsList:
				if (_requests.Count == 0)
				{
					AddModalEmptyHint("Không có lời mời kết bạn nào.");
				}
				else
				{
					foreach (var req in _requests.ToArray())
					{
						AddFriendRequestCard(req);
					}
				}
				break;

			case SocialModalMode.AddFriend:
				if (IsOnlineFriendsMode())
				{
					if (_isSearchingOnline)
					{
						AddModalEmptyHint("Đang tìm người chơi...");
					}
					else if (_serverSearchResults.Count == 0)
					{
						string hint = !string.IsNullOrWhiteSpace(_onlineSearchStatus)
							? _onlineSearchStatus
							: "Nhập tên hoặc mã 6 số rồi bấm Tìm để tìm người chơi!";
						AddModalEmptyHint(hint);
					}
					else
					{
						foreach (var player in _serverSearchResults)
						{
							AddFindPlayerCard(player);
						}
					}
					break;
				}

				string q = (_searchInput?.Text ?? string.Empty).Trim();
				var matches = GameCatalog.SearchablePlayers
					.Where(p => string.IsNullOrEmpty(q) || p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Id.Contains(q, StringComparison.OrdinalIgnoreCase))
					.ToList();

				if (matches.Count == 0)
				{
					AddModalEmptyHint("Không tìm thấy người chơi phù hợp.");
				}
				else
				{
					foreach (var player in matches)
					{
						AddFindPlayerCard(player);
					}
				}
				break;
		}
	}

	private void AddHubMenuRow(string title, Texture2D iconTex, int badgeCount, Action onPressed, string suffix = "")
	{
		var holder = new Control { CustomMinimumSize = new Vector2(0, 108), SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
		var card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
		card.SetAnchorsPreset(LayoutPreset.FullRect);
		card.AddThemeStyleboxOverride("panel", _modalRowCardCream);
		holder.AddChild(card);

		var hbox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		hbox.AddThemeConstantOverride("separation", 22);
		card.AddChild(hbox);

		if (iconTex != null)
		{
			var icon = new TextureRect
			{
				Texture = iconTex,
				CustomMinimumSize = new Vector2(56, 56),
				Modulate = new Color(0.28f, 0.35f, 0.56f, 1f),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				MouseFilter = MouseFilterEnum.Ignore
			};
			hbox.AddChild(icon);
		}

		string display = string.IsNullOrEmpty(suffix) ? title : $"{title} {suffix}";
		var lbl = new Label { Text = display, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
		lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", 38);
		lbl.AddThemeColorOverride("font_color", new Color(0.22f, 0.16f, 0.12f, 1f));
		hbox.AddChild(lbl);

		if (badgeCount > 0)
		{
			var badge = CreateUnreadBadge(badgeCount);
			badge.SizeFlagsVertical = SizeFlags.ShrinkCenter;
			hbox.AddChild(badge);
		}

		if (TexChevronLeft != null)
		{
			var arrow = new TextureRect
			{
				Texture = TexChevronLeft,
				FlipH = true,
				CustomMinimumSize = new Vector2(30, 30),
				Modulate = new Color(0.45f, 0.36f, 0.28f, 0.85f),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				MouseFilter = MouseFilterEnum.Ignore
			};
			hbox.AddChild(arrow);
		}

		var btn = new Button { Flat = true, FocusMode = FocusModeEnum.None, MouseFilter = MouseFilterEnum.Pass, MouseDefaultCursorShape = CursorShape.PointingHand };
		btn.SetAnchorsPreset(LayoutPreset.FullRect);
		var empty = new StyleBoxEmpty();
		btn.AddThemeStyleboxOverride("normal", empty);
		btn.AddThemeStyleboxOverride("hover", empty);
		btn.AddThemeStyleboxOverride("pressed", empty);
		btn.Pressed += () =>
		{
			if (_suppressClickAfterDrag) return;
			onPressed();
		};
		holder.AddChild(btn);
		UIButtonHelper.AttachBounceEffect(btn, targetControl: holder);

		_modalContentVBox.AddChild(holder);
	}

	private void AddModalEmptyHint(string message)
	{
		var emptyLbl = new Label
		{
			Text = message,
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		emptyLbl.AddThemeFontOverride("font", OrcishFont);
		emptyLbl.AddThemeFontSizeOverride("font_size", 34);
		emptyLbl.AddThemeColorOverride("font_color", new Color(0.42f, 0.34f, 0.28f, 0.9f));
		_modalContentVBox.AddChild(emptyLbl);
	}

	private void AddFriendManageCard(FriendMeta friend)
	{
		var (card, row) = CreateFriendCardScaffold(friend);

		var chatBtn = CreatePillButton("Nhắn tin", _btnBlue, Colors.White, 152);
		chatBtn.Pressed += () =>
		{
			if (_suppressClickAfterDrag) return;
			EnsureDirectThreadForFriend(friend);
			CloseSocialModal();
			SelectThread(friend.Id);
		};
		row.AddChild(chatBtn);

		if (IsOnlineFriendsMode())
		{
			var blockBtn = CreatePillButton("Chặn", _btnMuted, Colors.White, 102);
			blockBtn.Pressed += () =>
			{
				if (_suppressClickAfterDrag || _isFriendsApiBusy) return;
				_ = BlockPlayerOnlineAsync(friend.Id);
			};
			row.AddChild(blockBtn);
		}

		var delBtn = CreatePillButton("Xóa", _btnRed, Colors.White, 102);
		delBtn.Pressed += () =>
		{
			if (_suppressClickAfterDrag) return;
			RequestDeleteFriend(friend);
		};
		row.AddChild(delBtn);

		_modalContentVBox.AddChild(card);
	}

	private void EnsureDirectThreadForFriend(FriendMeta friend)
	{
		if (friend == null || string.IsNullOrWhiteSpace(friend.Id)) return;
		if (!_threads.TryGetValue(friend.Id, out var thread))
		{
			AddThread(new ChatThread
			{
				Id = friend.Id,
				Title = friend.Name,
				Subtitle = FormatFriendStatusSubtitle(friend),
				Kind = ThreadKind.DirectMessage
			});
		}
		else
		{
			thread.Title = friend.Name;
			thread.Subtitle = FormatFriendStatusSubtitle(friend);
			thread.IsHiddenInInbox = false;
		}
	}

	private void AttachProfileTapOverlay(Control host, string playerId, string displayName, int avatarStyleIndex)
	{
		if (host == null || string.IsNullOrWhiteSpace(playerId)) return;
		host.MouseFilter = MouseFilterEnum.Pass;
		var tapBtn = new Button
		{
			Flat = true,
			FocusMode = FocusModeEnum.None,
			MouseFilter = MouseFilterEnum.Pass,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		var empty = new StyleBoxEmpty();
		tapBtn.AddThemeStyleboxOverride("normal", empty);
		tapBtn.AddThemeStyleboxOverride("hover", empty);
		tapBtn.AddThemeStyleboxOverride("pressed", empty);
		tapBtn.AddThemeStyleboxOverride("focus", empty);
		host.AddChild(tapBtn);
		tapBtn.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		tapBtn.Pressed += () =>
		{
			if (_suppressClickAfterDrag || MobileUiHelper.WasScrollDraggedRecently) return;
			PublicProfileModal.ShowForPlayer(
				this,
				playerId,
				displayName,
				avatarStyleIndex,
				onChatWithFriend: OpenFriendChatFromProfile);
		};
		UIButtonHelper.AttachBounceEffect(tapBtn, targetControl: host);
	}

	private void OpenFriendChatFromProfile(string friendId)
	{
		if (string.IsNullOrWhiteSpace(friendId)) return;
		var friend = _friends.FirstOrDefault(f => f.Id == friendId);
		if (friend != null)
		{
			EnsureDirectThreadForFriend(friend);
		}
		CloseSocialModal();
		if (_threads.ContainsKey(friendId))
		{
			SelectThread(friendId);
		}
	}

	private void AddBlockedPlayerCard(FriendMeta blocked)
	{
		var (card, row) = CreateFriendCardScaffold(blocked);
		var unblockBtn = CreatePillButton("Bỏ chặn", _btnBlue, Colors.White, 168);
		unblockBtn.Pressed += () =>
		{
			if (_suppressClickAfterDrag || _isFriendsApiBusy) return;
			_ = RemoveFriendOnlineAsync(blocked.Id);
		};
		row.AddChild(unblockBtn);
		_modalContentVBox.AddChild(card);
	}

	private void AddFindPlayerCard(FriendMeta player)
	{
		var (card, row) = CreateFriendCardScaffold(player);
		bool alreadyFriend = player.RelationshipStatus == "accepted" || _friends.Any(f => f.Id == player.Id);
		bool alreadySent = player.RelationshipStatus == "pending_sent" || _outgoingRequestIds.Contains(player.Id);
		bool disabled = alreadyFriend || alreadySent;
		string btnLabel = alreadyFriend ? "Đã kết bạn" : (alreadySent ? "Đã gửi" : "Kết bạn");

		var addBtn = CreatePillButton(btnLabel, disabled ? _btnMuted : _btnGreen, Colors.White, 194);
		addBtn.Disabled = disabled;
		addBtn.Pressed += () =>
		{
			if (_suppressClickAfterDrag) return;
			if (IsOnlineFriendsMode())
			{
				if (!_isFriendsApiBusy) _ = SendFriendRequestOnlineAsync(player.Id);
				return;
			}
			if (!_friends.Any(f => f.Id == player.Id))
			{
				_friends.Insert(0, player);
				AddThread(new ChatThread { Id = player.Id, Title = player.Name, Subtitle = player.IsOnline ? "Trực tuyến" : "Ngoại tuyến", Kind = ThreadKind.DirectMessage });
			}
			RefreshAllDrawerUI();
			RebuildSocialModalBody();
		};
		row.AddChild(addBtn);

		_modalContentVBox.AddChild(card);
	}

	private void AddFriendRequestCard(FriendMeta req)
	{
		var (card, row) = CreateFriendCardScaffold(req);

		var acceptBtn = CreatePillButton("Đồng ý", _btnGreen, Colors.White, 156);
		acceptBtn.Pressed += () =>
		{
			if (_suppressClickAfterDrag) return;
			if (IsOnlineFriendsMode())
			{
				if (!_isFriendsApiBusy) _ = RespondRequestOnlineAsync(req.Id, accept: true);
				return;
			}
			_requests.RemoveAll(r => r.Id == req.Id);
			if (!_friends.Any(f => f.Id == req.Id))
			{
				_friends.Insert(0, req);
				AddThread(new ChatThread { Id = req.Id, Title = req.Name, Subtitle = req.IsOnline ? "Trực tuyến" : "Ngoại tuyến", Kind = ThreadKind.DirectMessage });
			}
			RefreshAllDrawerUI();
			RebuildSocialModalBody();
			EmitSignal(SignalName.PreviewUpdated);
		};
		row.AddChild(acceptBtn);

		var declineBtn = CreatePillButton("Từ chối", _btnRed, Colors.White, 156);
		declineBtn.Pressed += () =>
		{
			if (_suppressClickAfterDrag) return;
			if (IsOnlineFriendsMode())
			{
				if (!_isFriendsApiBusy) _ = RespondRequestOnlineAsync(req.Id, accept: false);
				return;
			}
			_requests.RemoveAll(r => r.Id == req.Id);
			RefreshAllDrawerUI();
			RebuildSocialModalBody();
			EmitSignal(SignalName.PreviewUpdated);
		};
		row.AddChild(declineBtn);

		_modalContentVBox.AddChild(card);
	}

	private (PanelContainer Card, HBoxContainer Row) CreateFriendCardScaffold(FriendMeta friend)
	{
		var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
		card.AddThemeStyleboxOverride("panel", _modalRowCardCream);

		var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
		row.AddThemeConstantOverride("separation", 20);
		card.AddChild(row);

		var avatarNode = BuildAvatarWithDot(friend, 84);
		if (!string.IsNullOrWhiteSpace(friend?.Id))
		{
			AttachProfileTapOverlay(avatarNode, friend.Id, friend.Name, friend.AvatarStyleIndex);
		}
		row.AddChild(avatarNode);

		var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
		info.AddThemeConstantOverride("separation", 4);
		row.AddChild(info);

		var nameLbl = new Label { Text = friend.Name, MouseFilter = MouseFilterEnum.Ignore };
		nameLbl.AddThemeFontOverride("font", OrcishFont);
		nameLbl.AddThemeFontSizeOverride("font_size", 36);
		nameLbl.AddThemeColorOverride("font_color", new Color(0.18f, 0.13f, 0.11f, 1f));
		info.AddChild(nameLbl);

		Color stColor = !friend.IsOnline ? new Color(0.45f, 0.42f, 0.40f, 1f) : friend.IsInMatch ? new Color(0.76f, 0.46f, 0.06f, 1f) : new Color(0.12f, 0.54f, 0.28f, 1f);
		string affinityTxt = friend.AffinityLevel >= 2
			? $"Tâm Giao ({friend.AffinityPoints})"
			: friend.AffinityLevel >= 1
				? $"Song Hành ({friend.AffinityPoints})"
				: $"Bạn Mới ({friend.AffinityPoints})";
		string stTxt = IsOnlineFriendsMode()
			? $"Cấp {friend.Level} · {GameCatalog.GetRankTier(friend.RankTier).Name}"
			: (!friend.IsOnline ? "Ngoại tuyến" : friend.IsInMatch ? "Đang trong trận" : "Trực tuyến");
		var subLbl = new Label { Text = $"ID: {friend.DisplayCode} · {stTxt}", MouseFilter = MouseFilterEnum.Ignore };
		subLbl.AddThemeFontOverride("font", BodyFont);
		subLbl.AddThemeFontSizeOverride("font_size", 26);
		subLbl.AddThemeColorOverride("font_color", stColor);
		info.AddChild(subLbl);

		if (IsOnlineFriendsMode())
		{
			var affLbl = new Label
			{
				Text = $"Thân thiết: {affinityTxt}",
				MouseFilter = MouseFilterEnum.Ignore
			};
			affLbl.AddThemeFontOverride("font", BodyFont);
			affLbl.AddThemeFontSizeOverride("font_size", 22);
			affLbl.AddThemeColorOverride("font_color",
				friend.AffinityLevel >= 2 ? new Color(0.95f, 0.45f, 0.52f, 1f)
				: friend.AffinityLevel >= 1 ? new Color(0.92f, 0.62f, 0.20f, 1f)
				: new Color(0.56f, 0.48f, 0.38f, 0.92f));
			info.AddChild(affLbl);
		}

		return (card, row);
	}

	private void OnSearchFriendsTriggered()
	{
		if (!IsOnlineFriendsMode())
		{
			RebuildSocialModalBody();
			return;
		}
		string q = (_searchInput?.Text ?? string.Empty).Trim();
		if (string.IsNullOrEmpty(q))
		{
			_serverSearchResults.Clear();
			_onlineSearchStatus = "Nhập tên hoặc mã 6 số rồi bấm Tìm để tìm người chơi!";
			RebuildSocialModalBody();
			return;
		}
		_ = SearchPlayersOnlineAsync(q);
	}

	private async Task RefreshServerFriendsOverviewAsync()
	{
		var api = ApiClient.Instance;
		if (api == null) return;

		var res = await api.GetFriendsOverviewAsync();
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		if (!res.Success || res.Data == null) return;

		_friends.Clear();
		_requests.Clear();
		_blockedPlayers.Clear();
		_outgoingRequestIds.Clear();

		if (res.Data.Friends != null)
		{
			foreach (var f in res.Data.Friends)
			{
				var mapped = PlayerDataManager.MapServerFriendPeer(f);
				if (mapped != null)
				{
					_friends.Add(mapped);
					if (_threads.TryGetValue(mapped.Id, out var existingThread))
					{
						existingThread.Title = mapped.Name;
						existingThread.Subtitle = FormatFriendStatusSubtitle(mapped);
					}
				}
			}
		}
		if (res.Data.IncomingRequests != null)
		{
			foreach (var r in res.Data.IncomingRequests)
			{
				var mapped = PlayerDataManager.MapServerFriendPeer(r);
				if (mapped != null) _requests.Add(mapped);
			}
		}
		if (res.Data.OutgoingRequests != null)
		{
			foreach (var o in res.Data.OutgoingRequests)
			{
				if (!string.IsNullOrWhiteSpace(o?.PlayerId)) _outgoingRequestIds.Add(o.PlayerId);
			}
		}
		if (res.Data.Blocked != null)
		{
			foreach (var b in res.Data.Blocked)
			{
				var mapped = PlayerDataManager.MapServerFriendPeer(b);
				if (mapped != null) _blockedPlayers.Add(mapped);
			}
		}

		RefreshAllDrawerUI();
		if (_socialModal != null && _socialModal.Visible)
		{
			RebuildSocialModalBody();
		}
		EmitSignal(SignalName.PreviewUpdated);
	}

	private async Task SearchPlayersOnlineAsync(string query)
	{
		var api = ApiClient.Instance;
		if (api == null) return;

		_isSearchingOnline = true;
		_onlineSearchStatus = string.Empty;
		RebuildSocialModalBody();

		try
		{
			var res = await api.SearchPlayersAsync(query);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			_serverSearchResults.Clear();
			if (res.Success && res.Data != null)
			{
				foreach (var dto in res.Data)
				{
					var mapped = PlayerDataManager.MapServerFriendPeer(dto);
					if (mapped != null) _serverSearchResults.Add(mapped);
				}
				if (_serverSearchResults.Count == 0)
				{
					_onlineSearchStatus = "Không tìm thấy người chơi phù hợp.";
				}
			}
			else
			{
				_onlineSearchStatus = string.IsNullOrWhiteSpace(res.Message) ? "Lỗi tìm kiếm người chơi." : res.Message;
			}
		}
		finally
		{
			_isSearchingOnline = false;
			if (IsInstanceValid(this) && IsInsideTree())
			{
				RebuildSocialModalBody();
			}
		}
	}

	private async Task SendFriendRequestOnlineAsync(string targetPlayerId)
	{
		var api = ApiClient.Instance;
		if (api == null) return;
		_isFriendsApiBusy = true;
		try
		{
			var res = await api.SendFriendRequestAsync(targetPlayerId);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (res.Success)
			{
				_outgoingRequestIds.Add(targetPlayerId);
				await RefreshServerFriendsOverviewAsync();
			}
		}
		finally
		{
			_isFriendsApiBusy = false;
		}
	}

	private async Task RespondRequestOnlineAsync(string targetPlayerId, bool accept)
	{
		var api = ApiClient.Instance;
		if (api == null) return;
		_isFriendsApiBusy = true;
		try
		{
			var res = await api.RespondFriendRequestAsync(targetPlayerId, accept);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (res.Success)
			{
				await RefreshServerFriendsAndChatsAsync();
			}
		}
		finally
		{
			_isFriendsApiBusy = false;
		}
	}

	private async Task BlockPlayerOnlineAsync(string targetPlayerId)
	{
		var api = ApiClient.Instance;
		if (api == null) return;
		_isFriendsApiBusy = true;
		try
		{
			var res = await api.BlockPlayerAsync(targetPlayerId);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (res.Success)
			{
				await RefreshServerFriendsAndChatsAsync();
			}
		}
		finally
		{
			_isFriendsApiBusy = false;
		}
	}

	private async Task RemoveFriendOnlineAsync(string targetPlayerId)
	{
		var api = ApiClient.Instance;
		if (api == null) return;
		_isFriendsApiBusy = true;
		try
		{
			var res = await api.RemoveFriendshipAsync(targetPlayerId);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (res.Success)
			{
				await RefreshServerFriendsAndChatsAsync();
			}
		}
		finally
		{
			_isFriendsApiBusy = false;
		}
	}

	private Control BuildAvatarWithDot(FriendMeta friend, int sizePx)
	{
		var holder = new Control { CustomMinimumSize = new Vector2(sizePx, sizePx), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
		var frame = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
		frame.SetAnchorsPreset(LayoutPreset.FullRect);
		frame.AddThemeStyleboxOverride("panel", _avatarFrame);
		holder.AddChild(frame);

		var tex = new TextureRect
		{
			Texture = PlayerAvatarCatalog.GetTexture(friend?.AvatarStyleIndex ?? 0) ?? TexAvatar,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
			Modulate = friend.IsOnline ? Colors.White : new Color(0.62f, 0.62f, 0.70f, 0.85f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		frame.AddChild(tex);

		Color dotCol = !friend.IsOnline ? new Color(0.54f, 0.56f, 0.64f, 1f) : friend.IsInMatch ? new Color(0.98f, 0.72f, 0.22f, 1f) : new Color(0.24f, 0.88f, 0.48f, 1f);
		int dotSize = Mathf.Max(18, sizePx / 4);
		var dot = new Panel
		{
			Position = new Vector2(sizePx - dotSize + 2, sizePx - dotSize + 2),
			Size = new Vector2(dotSize, dotSize),
			MouseFilter = MouseFilterEnum.Ignore
		};
		dot.AddThemeStyleboxOverride("panel", MakeBox(dotCol, Colors.White, 2, dotSize / 2, 0, 0, 0));
		holder.AddChild(dot);

		return holder;
	}

	private Button CreatePillButton(string text, StyleBoxFlat style, Color fontColor, int minWidth)
	{
		var btn = new Button
		{
			CustomMinimumSize = new Vector2(minWidth, 62),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None,
			MouseFilter = MouseFilterEnum.Pass,
			MouseDefaultCursorShape = CursorShape.PointingHand,
			Text = text
		};
		btn.AddThemeFontOverride("font", OrcishFont);
		btn.AddThemeFontSizeOverride("font_size", 31);
		ApplyButtonStyle(btn, style, fontColor);
		UIButtonHelper.AttachBounceEffect(btn);
		return btn;
	}

	private PanelContainer CreateUnreadBadge(int count)
	{
		var badge = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
		badge.AddThemeStyleboxOverride("panel", _badgeStyle);
		var lbl = new Label
		{
			Text = count > 99 ? "99+" : count.ToString(),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", 28);
		lbl.AddThemeColorOverride("font_color", Colors.White);
		badge.AddChild(lbl);
		return badge;
	}

	private void RequestDeleteFriend(FriendMeta friend)
	{
		if (friend == null) return;
		ShowDeleteConfirm(friend.Id, $"Xóa {friend.Name} khỏi danh sách bạn bè?", isConversation: false);
	}

	private void RequestDeleteConversation(string threadId)
	{
		if (!_threads.TryGetValue(threadId, out var thread) || !thread.CanDelete) return;
		ShowDeleteConfirm(thread.Id, $"Xóa cuộc trò chuyện với {thread.Title}?", isConversation: true);
	}

	private void ShowDeleteConfirm(string targetId, string message, bool isConversation)
	{
		_pendingDeleteTargetId = targetId;
		_pendingDeleteIsConversation = isConversation;
		if (_confirmDeleteLabel != null)
			_confirmDeleteLabel.Text = message;
		if (_confirmDeleteOverlay != null)
		{
			_confirmDeleteOverlay.Visible = true;
			_confirmDeleteOverlay.MoveToFront();
		}
	}

	private void ConfirmPendingDelete()
	{
		string targetId = _pendingDeleteTargetId;
		bool isConversation = _pendingDeleteIsConversation;
		CloseDeleteConfirm();
		if (string.IsNullOrEmpty(targetId)) return;

		if (isConversation)
		{
			DeleteConversation(targetId);
			return;
		}

		if (IsOnlineFriendsMode())
		{
			if (!_isFriendsApiBusy) _ = RemoveFriendOnlineAsync(targetId);
			return;
		}

		_friends.RemoveAll(f => f.Id == targetId);
		_threads.Remove(targetId);
		_threadOrder.Remove(targetId);
		if (_activeThreadId == targetId) _activeThreadId = FriendsChannelId;
		RefreshAllDrawerUI();
		RebuildSocialModalBody();
		EmitSignal(SignalName.PreviewUpdated);
	}

	private void CloseDeleteConfirm()
	{
		_pendingDeleteTargetId = null;
		_pendingDeleteIsConversation = false;
		if (_confirmDeleteOverlay != null) _confirmDeleteOverlay.Visible = false;
	}

	// ============================================================
	// Popup Báo cáo vi phạm chat (Report / Block UGC)
	// ============================================================

	private void BuildReportAbuseOverlay()
	{
		_reportOverlay = new Control
		{
			Name = "ReportAbuseOverlay",
			Visible = false
		};
		_reportOverlay.SetAnchorsPreset(LayoutPreset.FullRect);

		var dim = new ColorRect
		{
			Color = new Color(0f, 0f, 0f, 0.65f),
			MouseFilter = MouseFilterEnum.Stop
		};
		dim.SetAnchorsPreset(LayoutPreset.FullRect);
		dim.GuiInput += (@event) =>
		{
			if (IsPointerPress(@event) && !_isSubmittingReport)
			{
				dim.AcceptEvent();
				CloseReportModal();
			}
		};
		_reportOverlay.AddChild(dim);

		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(LayoutPreset.FullRect);
		_reportOverlay.AddChild(center);

		var card = new PanelContainer
		{
			CustomMinimumSize = new Vector2(680, 0),
			MouseFilter = MouseFilterEnum.Stop
		};
		card.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.99f, 0.96f, 0.90f, 0.99f), new Color(0.76f, 0.36f, 0.28f, 0.90f), 3, 20, 28, 22, 22));
		center.AddChild(card);

		var vbox = new VBoxContainer();
		vbox.AddThemeConstantOverride("separation", 14);
		card.AddChild(vbox);

		var titleLbl = new Label
		{
			Text = "BÁO CÁO VI PHẠM NGÔN TỪ",
			HorizontalAlignment = HorizontalAlignment.Center
		};
		titleLbl.AddThemeFontOverride("font", OrcishFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 34);
		titleLbl.AddThemeColorOverride("font_color", new Color(0.68f, 0.14f, 0.14f, 1f));
		vbox.AddChild(titleLbl);

		_reportTargetLabel = new Label
		{
			Text = string.Empty,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		_reportTargetLabel.AddThemeFontOverride("font", BodyFont);
		_reportTargetLabel.AddThemeFontSizeOverride("font_size", 26);
		_reportTargetLabel.AddThemeColorOverride("font_color", new Color(0.22f, 0.15f, 0.11f, 1f));
		vbox.AddChild(_reportTargetLabel);

		var excerptPanel = new PanelContainer();
		excerptPanel.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.94f, 0.90f, 0.83f, 0.95f), new Color(0.76f, 0.68f, 0.56f, 0.8f), 1, 12, 14, 10, 10));
		_reportExcerptLabel = new Label
		{
			Text = string.Empty,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			CustomMinimumSize = new Vector2(580, 0)
		};
		_reportExcerptLabel.AddThemeFontOverride("font", BodyFont);
		_reportExcerptLabel.AddThemeFontSizeOverride("font_size", 25);
		_reportExcerptLabel.AddThemeColorOverride("font_color", new Color(0.30f, 0.22f, 0.16f, 1f));
		excerptPanel.AddChild(_reportExcerptLabel);
		vbox.AddChild(excerptPanel);

		var reasonsGrid = new GridContainer { Columns = 2 };
		reasonsGrid.AddThemeConstantOverride("h_separation", 12);
		reasonsGrid.AddThemeConstantOverride("v_separation", 10);
		(string Code, string Label)[] reasons =
		{
			("profanity", "Ngôn từ thô tục"),
			("spam", "Spam / Quấy rối"),
			("scam_gambling", "Cá cược / Lừa đảo"),
			("harassment", "Xúc phạm / Đe dọa")
		};
		foreach (var r in reasons)
		{
			string code = r.Code;
			var btn = new Button
			{
				Text = r.Label,
				CustomMinimumSize = new Vector2(0, 56),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			btn.AddThemeFontOverride("font", OrcishFont);
			btn.AddThemeFontSizeOverride("font_size", 26);
			btn.Pressed += () =>
			{
				_selectedReportReason = code;
				RefreshReportReasonButtons();
			};
			_reportReasonBtns[code] = btn;
			reasonsGrid.AddChild(btn);
		}
		vbox.AddChild(reasonsGrid);

		_reportStatusLabel = new Label
		{
			Text = string.Empty,
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			CustomMinimumSize = new Vector2(580, 28)
		};
		_reportStatusLabel.AddThemeFontOverride("font", BodyFont);
		_reportStatusLabel.AddThemeFontSizeOverride("font_size", 24);
		_reportStatusLabel.AddThemeColorOverride("font_color", new Color(0.68f, 0.16f, 0.16f, 1f));
		vbox.AddChild(_reportStatusLabel);

		var actionsRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		actionsRow.AddThemeConstantOverride("separation", 12);

		_reportCancelBtn = CreatePillButton("Hủy", _btnMuted, Colors.White, 136);
		_reportCancelBtn.Pressed += CloseReportModal;
		actionsRow.AddChild(_reportCancelBtn);

		_reportSubmitBtn = CreatePillButton("Gửi báo cáo", _btnBlue, Colors.White, 200);
		_reportSubmitBtn.Pressed += () => _ = SubmitReportAbuseAsync(alsoBlock: false);
		actionsRow.AddChild(_reportSubmitBtn);

		_reportBlockBtn = CreatePillButton("Báo cáo & Chặn", _btnRed, Colors.White, 232);
		_reportBlockBtn.Pressed += () => _ = SubmitReportAbuseAsync(alsoBlock: true);
		actionsRow.AddChild(_reportBlockBtn);

		vbox.AddChild(actionsRow);
		AddChild(_reportOverlay);
		RefreshReportReasonButtons();
	}

	private void RefreshReportReasonButtons()
	{
		var activeStyle = MakeBox(new Color(0.76f, 0.22f, 0.20f, 1f), new Color(0.46f, 0.08f, 0.08f, 1f), 2, 12, 12, 8, 8);
		var idleStyle = MakeBox(new Color(0.92f, 0.87f, 0.79f, 1f), new Color(0.72f, 0.64f, 0.54f, 0.9f), 2, 12, 12, 8, 8);
		foreach (var kv in _reportReasonBtns)
		{
			bool sel = kv.Key == _selectedReportReason;
			ApplyButtonStyle(kv.Value, sel ? activeStyle : idleStyle, sel ? Colors.White : new Color(0.24f, 0.17f, 0.13f, 1f));
		}
	}

	private void OpenReportModal(ChatEntry entry)
	{
		if (entry == null || string.IsNullOrWhiteSpace(entry.SenderId) || _reportOverlay == null) return;

		_pendingReportTargetId = entry.SenderId;
		_pendingReportTargetName = string.IsNullOrWhiteSpace(entry.Sender) ? "Người chơi" : entry.Sender;
		_pendingReportMessageId = entry.MessageId;
		_pendingReportChannel = _activeThreadId switch
		{
			WorldThreadId => "world",
			TeamThreadId => "team",
			_ => "direct"
		};
		_selectedReportReason = "profanity";
		RefreshReportReasonButtons();

		if (_reportTargetLabel != null)
		{
			_reportTargetLabel.Text = $"Người chơi: {_pendingReportTargetName}";
		}
		if (_reportExcerptLabel != null)
		{
			string preview = !string.IsNullOrEmpty(entry.StickerId) ? "[Nhãn dán]" : (entry.Text ?? string.Empty);
			if (preview.Length > 140) preview = preview.Substring(0, 140) + "...";
			_reportExcerptLabel.Text = $"Nội dung: \"{preview}\"";
		}
		if (_reportStatusLabel != null)
		{
			_reportStatusLabel.Text = string.Empty;
		}
		_reportOverlay.Visible = true;
		_reportOverlay.MoveToFront();
	}

	private void CloseReportModal()
	{
		if (_isSubmittingReport) return;
		_pendingReportTargetId = null;
		_pendingReportTargetName = null;
		_pendingReportMessageId = null;
		if (_reportOverlay != null) _reportOverlay.Visible = false;
	}

	private async Task SubmitReportAbuseAsync(bool alsoBlock)
	{
		if (_isSubmittingReport || string.IsNullOrWhiteSpace(_pendingReportTargetId)) return;
		var api = ApiClient.Instance;
		if (api == null) return;

		string targetId = _pendingReportTargetId;
		string targetName = _pendingReportTargetName ?? "Người chơi";
		string messageId = _pendingReportMessageId;
		string channel = _pendingReportChannel;
		string reason = _selectedReportReason;
		string activeThreadSnapshot = _activeThreadId;

		_isSubmittingReport = true;
		if (_reportSubmitBtn != null) _reportSubmitBtn.Disabled = true;
		if (_reportBlockBtn != null) _reportBlockBtn.Disabled = true;
		if (_reportCancelBtn != null) _reportCancelBtn.Disabled = true;
		if (_reportStatusLabel != null)
		{
			_reportStatusLabel.Text = "Đang gửi báo cáo...";
			_reportStatusLabel.AddThemeColorOverride("font_color", new Color(0.45f, 0.30f, 0.10f, 1f));
		}

		try
		{
			var res = await api.ReportChatAbuseAsync(
				targetPlayerId: targetId,
				messageId: messageId,
				channel: channel,
				reason: reason,
				alsoBlock: alsoBlock);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;

			if (!res.Success)
			{
				if (_reportStatusLabel != null)
				{
					_reportStatusLabel.Text = string.IsNullOrWhiteSpace(res.Message)
						? "Không thể gửi báo cáo lúc này!"
						: res.Message;
					_reportStatusLabel.AddThemeColorOverride("font_color", new Color(0.72f, 0.14f, 0.14f, 1f));
				}
				return;
			}

			string notice = res.Data?.Message
				?? (alsoBlock
					? $"Đã báo cáo và chặn {targetName}!"
					: $"Đã gửi báo cáo vi phạm về {targetName}. Cảm ơn bạn!");

			if (alsoBlock)
			{
				if (_threads.TryGetValue(WorldThreadId, out var wThread))
					wThread.Messages.RemoveAll(m => m.SenderId == targetId);
				if (_threads.TryGetValue(TeamThreadId, out var tThread))
					tThread.Messages.RemoveAll(m => m.SenderId == targetId);
				_threads.Remove(targetId);
				_threadOrder.Remove(targetId);
				if (_activeThreadId == targetId) _activeThreadId = WorldThreadId;
				_ = RefreshServerFriendsOverviewAsync();
			}

			if (_threads.ContainsKey(activeThreadSnapshot))
			{
				AppendChatMessage(
					activeThreadSnapshot,
					"Hệ thống",
					notice,
					isSelf: false,
					isSystemNotice: true,
					isErrorNotice: false);
			}

			_isSubmittingReport = false;
			CloseReportModal();
			RefreshAllDrawerUI();
		}
		finally
		{
			_isSubmittingReport = false;
			if (IsInstanceValid(_reportSubmitBtn)) _reportSubmitBtn.Disabled = false;
			if (IsInstanceValid(_reportBlockBtn)) _reportBlockBtn.Disabled = false;
			if (IsInstanceValid(_reportCancelBtn)) _reportCancelBtn.Disabled = false;
		}
	}

	private static void ApplyButtonStyle(Button btn, StyleBoxFlat style, Color fontColor)
	{
		if (btn == null || style == null) return;
		btn.AddThemeStyleboxOverride("normal", style);
		btn.AddThemeStyleboxOverride("hover", style);
		btn.AddThemeStyleboxOverride("pressed", style);
		btn.AddThemeStyleboxOverride("disabled", style);
		btn.AddThemeColorOverride("font_color", fontColor);
		btn.AddThemeColorOverride("font_hover_color", fontColor);
		btn.AddThemeColorOverride("font_pressed_color", fontColor);
		btn.AddThemeColorOverride("font_disabled_color", fontColor);
	}

	private static void ClearChildren(Node parent)
	{
		if (parent == null) return;
		foreach (Node child in parent.GetChildren())
		{
			parent.RemoveChild(child);
			child.QueueFree();
		}
	}
}
