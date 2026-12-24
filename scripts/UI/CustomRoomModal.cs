using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Quản lý toàn bộ luồng Phòng Chơi & Tổ Đội:
/// 1) Modal gọn giữa màn hình "Vào & Tạo Phòng" (nhập mã số 6 chữ số hoặc tạo nhanh).
/// 2) Trang toàn màn hình riêng biệt cho:
///    - Phòng Tùy Chỉnh (Custom 1v1 / 2v2): 2 bên Đội Xanh - VS - Đội Đỏ, Đổi đội, Cài đặt phòng trực tiếp trong phòng, Bắt đầu / Sẵn sàng.
///    - Trang Tổ Đội / Tìm Trận (Đấu Thường / Xếp Hạng / Đấu Máy): KHÔNG hiện đối thủ, chỉ hiển thị đội hình của bạn trên bệ lớn, Mời bạn, Sẵn sàng & Tìm trận!
/// 3) Hỗ trợ thu gọn ra Sảnh mà vẫn giữ tổ đội/phòng để người chơi thao tác bên ngoài rồi quay lại 1 chạm.
/// </summary>
public partial class CustomRoomModal : Control
{
	private static Font DisplayFont => MobileUiHelper.DisplayFont;
	private static Font BodyFont => MobileUiHelper.BodyFont;

	private static readonly PackedScene GameBgScene = GD.Load<PackedScene>("res://prefabs/ui/game_background.tscn");
	private static readonly Texture2D TexModalFrame = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/panel_modal_avatar_frame.png");
	private static readonly Texture2D TexTitleBanner = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/banner_modal_title.png");
	private static readonly Texture2D TexCloseNormal = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_normal.png");
	private static readonly Texture2D TexClosePressed = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_pressed.png");
	private static readonly Texture2D TexPedestal = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/panels/pedestal_trong_dong.png");
	private static readonly Texture2D TexBtnRoomStart = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/buttons_slots/btn_upgrade_main.png");
	private static readonly Texture2D TexFriendDockFrame = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/panels/panel_stats_frame.png");
	private static readonly Texture2D TexChatPreviewFrame = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/panels/panel_detail_frame.png");
	private static readonly Texture2D TexChatIcon = GD.Load<Texture2D>("res://assets/sprites/icons/social/chat.png");
	private static readonly Shader ShaderShineSweep = GD.Load<Shader>("res://assets/shaders/ui_shine_sweep.gdshader");
	private static readonly Texture2D TexIconCopy = GD.Load<Texture2D>("res://assets/sprites/icons/icon_copy.png");
	private static readonly Texture2D TexIconAddPlayer = GD.Load<Texture2D>("res://assets/sprites/icons/icon_add_player.png");
	private static readonly Texture2D TexIconSetting = GD.Load<Texture2D>("res://assets/sprites/icons/icon_setting.png");
	private static readonly Texture2D TexBtnGreen = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
	private static readonly Texture2D TexBtnAmber = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_amber.png");
	private static readonly Texture2D TexBtnTeal = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_teal.png");
	private static readonly Texture2D TexBtnRed = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png");
	private static readonly Texture2D TexLockIcon = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/icons/icon_slot_lock.png");

	// Mode A: Compact centered Join/Create popup
	private Control _joinPopupLayer;
	private ColorRect _joinBackdrop;
	private Control _joinShell;
	private LineEdit _codeInput;
	private Button _createMode1v1Btn;
	private Button _createMode2v2Btn;
	private Control _createMode2v2LockBadge;
	private TeamMode _draftCreateMode = TeamMode.Solo1v1;

	// Mode B: Dedicated Full-Screen Room / Squad Page
	private Control _roomPageLayer;
	private MarginContainer _roomPageSafeMargin;
	private Button _leaveRoomBtn;
	private Label _roomModeTagLabel;
	private Control _roomCodeBarWrap;
	private Label _roomCodeValueLabel;
	private Button _copyCodeBtn;
	private Button _shareWorldBtn;
	private Button _roomSettingsBtn;

	// Arena columns (Custom: Team1 + VS + Team2; Squad/Solo Matchmaking: SquadCenter only)
	private Control _customArenaRow;
	private Label _team1HeaderLabel;
	private Label _team2HeaderLabel;
	private HBoxContainer _team1StageRow;
	private HBoxContainer _team2StageRow;
	private Control _squadArenaWrap;
	private HBoxContainer _squadStageRow;

	// Bottom bar (Đổi đội + thanh xem trước Chat đồng bộ Lobby ưu tiên Chat tổ đội)
	private Button _switchTeamBtn;
	private PanelContainer _roomChatPreviewBar;
	private Label _roomChatLine1;
	private Label _roomChatLine2;
	private Control _roomChatUnreadBadge;
	private Label _roomChatUnreadLabel;
	private Button _primaryBigBtn;
	private ShaderMaterial _primaryBtnShineMat;
	private StyleBox _primaryStartNormalStyle;
	private StyleBox _primaryStartPressedStyle;
	private StyleBox _primaryCancelNormalStyle;
	private StyleBox _primaryCancelPressedStyle;
	private Button _guestReadyBtn;

	// Theo dõi thành viên đã có trong phòng để phát hiệu ứng xuất hiện khi bạn bè mới vào
	private string _trackedRoomCode = string.Empty;
	private readonly HashSet<string> _knownMemberIds = new(StringComparer.OrdinalIgnoreCase);

	// Dải Bạn bè neo sát cạnh phải (thay cho nút Mời bạn + popup mời)
	private const double FriendInviteCooldownSeconds = 10.0;
	private const string SearchBlockMessage = "Đang tìm trận — hãy hủy tìm trước!";
	private MarginContainer _friendDockMargin;
	private PanelContainer _friendDock;
	private StyleBox _friendDockStyle;
	private StyleBox _friendDockEmptyStyle;
	private Control _friendSection;
	private Control _friendDockSpacer;
	private Label _friendHeaderLabel;
	private ScrollContainer _friendScroll;
	private VBoxContainer _friendListVBox;
	private List<FriendMeta> _cachedFriends = new();
	private ulong _lastFriendLoadMs = 0;
	private bool _friendLoadInFlight = false;
	private int _lastCooldownTickSec = -1;
	private readonly Dictionary<string, double> _inviteCooldownEnd = new(StringComparer.OrdinalIgnoreCase);
	private readonly List<(FriendMeta friend, Button btn, Label status)> _friendRowUis = new();

	// In-room Custom Settings modal
	private Control _settingsOverlay;
	private Button _set1v1Btn;
	private Button _set2v2Btn;
	private Control _set2v2LockBadge;
	private OptionButton _setMapDropdown;
	private readonly List<string> _setMapIds = new();
	private readonly List<(int val, Button btn)> _setTimeBtns = new();
	private readonly List<(int val, Button btn)> _setRedBtns = new();
	private readonly List<(int val, Button btn)> _setWhiteBtns = new();
	private Button _setConsumablesBtn;
	private Button _setPrivacyBtn;
	private Button _setSaveBtn;
	private Label _setReadOnlyLabel;
	private TeamMode _editTeamMode = TeamMode.Solo1v1;
	private string _editMapId = "map_cho_dau_moi";
	private int _editMinutes = 5;
	private int _editRed = 0;
	private int _editWhite = 0;
	private bool _editConsumables = true;
	private bool _editPrivate = false;

	// Reusable Confirm Modal (Rời phòng / Mời ra / Chuyển chế độ)
	private Control _confirmOverlay;
	private Label _confirmTitleLabel;
	private Label _confirmMessageLabel;
	private Button _confirmOkBtn;
	private Button _confirmCancelBtn;
	private Action _pendingConfirmAction;

	private readonly List<Tween> _slotTweens = new();
	private Tween _modalTween;
	private RealtimeCustomRoomDto _currentRoom;
	private bool _isLocalSessionActive = false;
	private PlayMatchType _localPlayType = PlayMatchType.Normal;
	private TeamMode _localTeamMode = TeamMode.Solo1v1;
	private string _localMapId = "map_cho_dau_moi";
	private bool _externalSearching = false;
	private int _externalSearchSeconds = 0;
	private double _partySearchElapsed = 0.0;
	private int _lastPartySearchSec = -1;
	private ulong _lastWorldShareMs = 0;

	public bool HasActiveSession =>
		(_currentRoom != null && !string.IsNullOrEmpty(_currentRoom.RoomCode)) || _isLocalSessionActive;

	public bool IsRoomPageOpen => Visible && _roomPageLayer != null && _roomPageLayer.Visible;

	public Action OnOpenTeamChatRequested { get; set; }
	public Action OnOpenWorldChatRequested { get; set; }
	public Action OnMinimizedToLobby { get; set; }
	public Action OnSessionLeft { get; set; }
	public Action<PlayMatchType, TeamMode, string> OnLocalStartSearchRequested { get; set; }
	public Action OnLocalCancelSearchRequested { get; set; }
	/// <summary>Chuyển yêu cầu vào phòng bằng mã về Sảnh để áp dụng chung các ràng buộc (đang tìm trận, đang ở phòng khác...).</summary>
	public Action<string> OnJoinCodeRequested { get; set; }

	public bool IsSearchingAny => (_currentRoom?.IsSearching ?? false) || _externalSearching;
	public bool HasOnlineRoom => _currentRoom != null && !string.IsNullOrEmpty(_currentRoom.RoomCode);

	public override void _Ready()
	{
		Visible = false;
		MouseFilter = MouseFilterEnum.Stop;
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		GrowHorizontal = GrowDirection.Both;
		GrowVertical = GrowDirection.Both;
		BuildUi();
		GetViewport().SizeChanged += UpdateRoomPageSafeArea;
	}

	public override void _ExitTree()
	{
		if (GetViewport() != null)
		{
			GetViewport().SizeChanged -= UpdateRoomPageSafeArea;
		}
		_modalTween?.Kill();
		ClearSlotTweens();
	}

	public override void _Process(double delta)
	{
		TickFriendInviteCooldowns();
		if (_currentRoom != null && _currentRoom.IsSearching)
		{
			_partySearchElapsed += delta;
			int sec = (int)_partySearchElapsed;
			if (sec != _lastPartySearchSec)
			{
				_lastPartySearchSec = sec;
				UpdatePrimaryBigButtonText();
			}
		}
		else
		{
			_partySearchElapsed = 0.0;
			_lastPartySearchSec = -1;
		}
	}

	public string GetFloatingSummaryTitle()
	{
		if (_currentRoom != null && !string.IsNullOrEmpty(_currentRoom.RoomCode))
		{
			bool isCustom = IsRoomCustom(_currentRoom);
			int count = _currentRoom.Members?.Count ?? 1;
			int max = Math.Max(count, _currentRoom.MaxPlayers);
			if (_currentRoom.IsSearching)
			{
				int sec = Math.Max(0, (int)_partySearchElapsed);
				return $"Đang tìm trận  {sec / 60:00}:{sec % 60:00}";
			}
			string modeName = isCustom ? "Phòng tùy chỉnh" : GetPlayTypeLabel(ParsePlayType(_currentRoom.PlayType));
			return $"{modeName}  {count}/{max}";
		}
		if (_isLocalSessionActive)
		{
			if (_externalSearching)
			{
				return $"Đang tìm trận  {_externalSearchSeconds / 60:00}:{_externalSearchSeconds % 60:00}";
			}
			string teamTxt = _localTeamMode == TeamMode.Duo2v2 ? "2 VS 2" : "1 VS 1";
			return $"{GetPlayTypeLabel(_localPlayType)}  {teamTxt}";
		}
		return string.Empty;
	}

	public void OpenJoinOrCreate()
	{
		var rt = RealtimeMatchClient.Instance;
		if (rt?.ActiveCustomRoom != null && !string.IsNullOrEmpty(rt.ActiveCustomRoom.RoomCode))
		{
			OpenWithRoom(rt.ActiveCustomRoom);
			return;
		}

		_currentRoom = null;
		_draftCreateMode = GameCatalog.NormalizeAvailableTeamMode(PlayerDataManager.Instance?.SelectedTeamMode ?? TeamMode.Solo1v1);
		ShowJoinPopupMode();
		UpdateCreateModeToggleVisuals();
		if (_codeInput != null) _codeInput.Text = string.Empty;
	}

	public void OpenWithRoom(RealtimeCustomRoomDto room)
	{
		if (room == null || string.IsNullOrEmpty(room.RoomCode))
		{
			if (_isLocalSessionActive)
			{
				OpenLocalMatchmakingRoom(_localPlayType, _localTeamMode, _localMapId);
				return;
			}
			OpenJoinOrCreate();
			return;
		}

		_isLocalSessionActive = false;
		_currentRoom = room;
		ShowRoomPageMode();
		RefreshRoomStage();
	}

	public void OpenLocalMatchmakingRoom(PlayMatchType playType, TeamMode teamMode, string mapId)
	{
		_currentRoom = null;
		_isLocalSessionActive = true;
		_localPlayType = playType;
		_localTeamMode = GameCatalog.NormalizeAvailableTeamMode(teamMode);
		_localMapId = GameCatalog.ResolveMapForMode(mapId, _localTeamMode, playType).Id;
		ShowRoomPageMode();
		RefreshRoomStage();
	}

	public void ReopenActiveSession()
	{
		if (_currentRoom != null && !string.IsNullOrEmpty(_currentRoom.RoomCode))
		{
			OpenWithRoom(_currentRoom);
		}
		else if (_isLocalSessionActive)
		{
			OpenLocalMatchmakingRoom(_localPlayType, _localTeamMode, _localMapId);
		}
		else
		{
			OpenJoinOrCreate();
		}
	}

	public void RequestLeaveWithConfirm()
	{
		if (!HasActiveSession) return;
		bool isCustom = _currentRoom != null && IsRoomCustom(_currentRoom);
		bool isSearching = (_currentRoom?.IsSearching ?? false) || _externalSearching;
		string title = isCustom ? "Rời khỏi phòng?" : "Rời khỏi tổ đội?";
		string msg = isSearching
			? "Bạn đang trong hàng đợi tìm trận. Rời đi sẽ tự động hủy tìm trận hiện tại."
			: (isCustom
				? "Bạn có chắc muốn rời khỏi phòng đấu hiện tại không?"
				: "Bạn có chắc muốn rời khỏi tổ đội hiện tại không?");
		ShowConfirmDialog(title, msg, isCustom ? "Rời phòng" : "Rời tổ đội", "Ở lại", LeaveActiveSession);
	}

	public void ShowExternalConfirmDialog(string title, string message, string confirmText, string cancelText, Action onConfirm)
	{
		ShowConfirmDialog(title, message, confirmText, cancelText, onConfirm);
	}

	public void LeaveActiveSession()
	{
		if (_currentRoom != null && !string.IsNullOrEmpty(_currentRoom.RoomCode))
		{
			RealtimeMatchClient.Instance?.SendCustomLeave();
		}
		if (_externalSearching)
		{
			OnLocalCancelSearchRequested?.Invoke();
		}
		_currentRoom = null;
		_isLocalSessionActive = false;
		_trackedRoomCode = string.Empty;
		_knownMemberIds.Clear();
		CloseModal(notifyMinimize: false);
		OnSessionLeft?.Invoke();
	}

	public void SyncRoomState(RealtimeCustomRoomDto room, bool autoOpenWhenActive = true)
	{
		bool wasSearching = _currentRoom?.IsSearching ?? false;
		_currentRoom = room;
		bool inRoom = room != null && !string.IsNullOrEmpty(room.RoomCode);
		if (inRoom)
		{
			_isLocalSessionActive = false;
			if (!wasSearching && room.IsSearching)
			{
				double initialElapsed = 0.0;
				if (room.SearchStartedAt.HasValue && room.SearchStartedAt.Value > 0)
				{
					long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
					initialElapsed = Math.Max(0.0, (nowMs - room.SearchStartedAt.Value) / 1000.0);
				}
				_partySearchElapsed = initialElapsed;
				_lastPartySearchSec = (int)initialElapsed - 1;
			}
			if (autoOpenWhenActive || Visible)
			{
				ShowRoomPageMode();
				RefreshRoomStage();
			}
		}
		else
		{
			if (Visible && !_isLocalSessionActive)
			{
				HideSettingsOverlay();
				CloseModal(notifyMinimize: false);
			}
			OnSessionLeft?.Invoke();
		}
	}

	public void SetExternalSearchState(bool isSearching, int elapsedSeconds)
	{
		_externalSearching = isSearching;
		_externalSearchSeconds = Mathf.Max(0, elapsedSeconds);
		if (IsRoomPageOpen)
		{
			UpdatePrimaryBigButtonText();
		}
	}

	public void RefreshSelfVisualIfActive()
	{
		if (HasActiveSession && IsRoomPageOpen)
		{
			RefreshRoomStage();
		}
	}

	public bool HandleBackRequest()
	{
		if (!Visible) return false;
		if (_confirmOverlay != null && _confirmOverlay.Visible)
		{
			HideConfirmDialog();
			return true;
		}
		if (_settingsOverlay != null && _settingsOverlay.Visible)
		{
			HideSettingsOverlay();
			return true;
		}
		CloseModal(notifyMinimize: HasActiveSession);
		return true;
	}

	public void CloseModal(bool notifyMinimize = true)
	{
		if (!Visible) return;
		AudioManager.Instance?.PlayModalCloseSfx();
		HideConfirmDialog(playSfx: false);
		HideSettingsOverlay(playSfx: false);
		_modalTween?.Kill();

		bool isJoinPopup = _joinPopupLayer != null && _joinPopupLayer.Visible;
		_modalTween = CreateTween().SetParallel(true);
		if (isJoinPopup)
		{
			if (_joinBackdrop != null) _modalTween.TweenProperty(_joinBackdrop, "modulate:a", 0f, 0.14f);
			if (_joinShell != null)
			{
				_joinShell.PivotOffset = _joinShell.Size / 2f;
				_modalTween.TweenProperty(_joinShell, "scale", new Vector2(0.92f, 0.92f), 0.14f)
					.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
				_modalTween.TweenProperty(_joinShell, "modulate:a", 0f, 0.14f);
			}
		}
		else if (_roomPageLayer != null)
		{
			_modalTween.TweenProperty(_roomPageLayer, "modulate:a", 0f, 0.15f);
		}

		_modalTween.Chain().TweenCallback(Callable.From(() =>
		{
			Visible = false;
			ClearSlotTweens();
			if (notifyMinimize && HasActiveSession)
			{
				OnMinimizedToLobby?.Invoke();
			}
		}));
	}

	private void EnsureFullRect()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		OffsetLeft = 0f;
		OffsetTop = 0f;
		OffsetRight = 0f;
		OffsetBottom = 0f;
	}

	private void ShowJoinPopupMode()
	{
		EnsureFullRect();
		Visible = true;
		MoveToFront();
		if (_roomPageLayer != null) _roomPageLayer.Visible = false;
		if (_joinPopupLayer != null) _joinPopupLayer.Visible = true;

		if (_joinBackdrop != null) _joinBackdrop.Modulate = new Color(1f, 1f, 1f, 0f);
		if (_joinShell != null)
		{
			_joinShell.PivotOffset = _joinShell.CustomMinimumSize / 2f;
			_joinShell.Scale = new Vector2(0.90f, 0.90f);
			_joinShell.Modulate = new Color(1f, 1f, 1f, 0f);
		}
		_modalTween?.Kill();
		_modalTween = CreateTween().SetParallel(true);
		if (_joinBackdrop != null)
		{
			_modalTween.TweenProperty(_joinBackdrop, "modulate:a", 1f, 0.16f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
		if (_joinShell != null)
		{
			_modalTween.TweenProperty(_joinShell, "scale", Vector2.One, 0.22f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			_modalTween.TweenProperty(_joinShell, "modulate:a", 1f, 0.16f);
		}
	}

	private void ShowRoomPageMode()
	{
		bool wasRoomVisible = Visible && _roomPageLayer != null && _roomPageLayer.Visible;
		EnsureFullRect();
		UpdateRoomPageSafeArea();
		Visible = true;
		MoveToFront();

		if (_joinPopupLayer != null) _joinPopupLayer.Visible = false;
		if (_roomPageLayer != null)
		{
			_roomPageLayer.Visible = true;
			if (!wasRoomVisible)
			{
				_roomPageLayer.Modulate = new Color(1f, 1f, 1f, 0f);
				_modalTween?.Kill();
				_modalTween = CreateTween();
				_modalTween.TweenProperty(_roomPageLayer, "modulate:a", 1f, 0.18f)
					.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			}
			else
			{
				_roomPageLayer.Modulate = Colors.White;
			}
		}
	}

	private void UpdateRoomPageSafeArea()
	{
		if (_roomPageSafeMargin == null || !IsInsideTree()) return;
		Vector4 safe = MobileUiHelper.GetSafeAreaMargins(this);
		_roomPageSafeMargin.AddThemeConstantOverride("margin_left", (int)Mathf.Round(44f + safe.X));
		_roomPageSafeMargin.AddThemeConstantOverride("margin_top", (int)Mathf.Round(34f + safe.Y));
		_roomPageSafeMargin.AddThemeConstantOverride("margin_right", 28);
		_roomPageSafeMargin.AddThemeConstantOverride("margin_bottom", (int)Mathf.Round(34f + safe.W));

		// Khung Bạn bè bên phải: cách lề đều gọn gàng để 4 góc vàng hiển thị sắc nét và né tai thỏ điện thoại
		if (_friendDockMargin != null)
		{
			_friendDockMargin.AddThemeConstantOverride("margin_top", (int)Mathf.Round(18f + safe.Y));
			_friendDockMargin.AddThemeConstantOverride("margin_bottom", (int)Mathf.Round(18f + safe.W));
			_friendDockMargin.AddThemeConstantOverride("margin_right", (int)Mathf.Round(18f + safe.Z));
		}
		if (_friendDock != null)
		{
			_friendDock.CustomMinimumSize = new Vector2(420f, 0f);
		}
	}

	private void BuildUi()
	{
		BuildJoinPopupLayer();
		BuildRoomPageLayer();
		BuildSettingsOverlay();
		BuildConfirmOverlay();
	}

	private void BuildJoinPopupLayer()
	{
		_joinPopupLayer = new Control
		{
			Name = "JoinPopupLayer",
			Visible = false,
			MouseFilter = MouseFilterEnum.Stop
		};
		_joinPopupLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(_joinPopupLayer);

		_joinBackdrop = new ColorRect
		{
			Name = "Backdrop",
			Color = new Color(0.01f, 0.05f, 0.08f, 0.74f),
			MouseFilter = MouseFilterEnum.Stop
		};
		_joinBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_joinBackdrop.GuiInput += @event =>
		{
			bool tap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (@event is InputEventScreenTouch st && st.Pressed);
			if (!tap) return;
			_joinBackdrop.AcceptEvent();
			if (MobileUiHelper.WasKeyboardDismissedThisFrame) return;
			CloseModal(notifyMinimize: false);
		};
		_joinPopupLayer.AddChild(_joinBackdrop);

		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_joinPopupLayer.AddChild(center);

		_joinShell = new Control
		{
			Name = "JoinShell",
			CustomMinimumSize = new Vector2(940f, 556f),
			MouseFilter = MouseFilterEnum.Stop
		};
		center.AddChild(_joinShell);

		var frameBg = new Panel { Name = "FrameBg", MouseFilter = MouseFilterEnum.Stop };
		frameBg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		frameBg.OffsetTop = 26f;
		frameBg.AddThemeStyleboxOverride("panel", MakeTextureBox(TexModalFrame, 68, 68, 0, 0, 0, 0));
		_joinShell.AddChild(frameBg);

		var titleBanner = new TextureRect
		{
			Name = "TitleBanner",
			Texture = TexTitleBanner,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		titleBanner.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
		titleBanner.OffsetLeft = -320f;
		titleBanner.OffsetRight = 320f;
		titleBanner.OffsetTop = -14f;
		titleBanner.OffsetBottom = 104f;
		_joinShell.AddChild(titleBanner);

		var titleLbl = MakeLabel("Vào & Tạo Phòng", 36, new Color(1f, 0.99f, 0.94f, 1f), useDisplayFont: true);
		titleLbl.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		titleLbl.OffsetTop = 10f;
		titleLbl.OffsetBottom = -16f;
		titleLbl.HorizontalAlignment = HorizontalAlignment.Center;
		titleLbl.VerticalAlignment = VerticalAlignment.Center;
		titleLbl.AddThemeColorOverride("font_outline_color", new Color(0.30f, 0.12f, 0.02f, 0.95f));
		titleLbl.AddThemeConstantOverride("outline_size", 5);
		titleBanner.AddChild(titleLbl);

		var closeBtn = MakeCloseButton();
		AudioManager.SuppressAutoClick(closeBtn);
		closeBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			CloseModal(notifyMinimize: false);
		};
		_joinShell.AddChild(closeBtn);

		var bodyPad = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
		bodyPad.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		bodyPad.OffsetTop = 128f;
		bodyPad.OffsetLeft = 56f;
		bodyPad.OffsetRight = -56f;
		bodyPad.OffsetBottom = -46f;
		_joinShell.AddChild(bodyPad);

		var vbox = new VBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			Alignment = BoxContainer.AlignmentMode.Center
		};
		vbox.AddThemeConstantOverride("separation", 26);
		bodyPad.AddChild(vbox);

		var inputGroup = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		inputGroup.AddThemeConstantOverride("separation", 12);
		vbox.AddChild(inputGroup);

		var joinSectionLbl = MakeLabel("Nhập mã phòng", 26, new Color(1f, 0.92f, 0.62f, 1f), useDisplayFont: true);
		joinSectionLbl.HorizontalAlignment = HorizontalAlignment.Left;
		inputGroup.AddChild(joinSectionLbl);

		var inputRow = new HBoxContainer();
		inputRow.AddThemeConstantOverride("separation", 14);
		inputGroup.AddChild(inputRow);

		_codeInput = new LineEdit
		{
			PlaceholderText = "VD: 482915",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(0f, 68f),
			MaxLength = 6,
			VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Number,
			ClearButtonEnabled = true
		};
		if (DisplayFont != null) _codeInput.AddThemeFontOverride("font", DisplayFont);
		_codeInput.AddThemeFontSizeOverride("font_size", 30);
		_codeInput.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
		_codeInput.AddThemeColorOverride("font_placeholder_color", new Color(0.66f, 0.80f, 0.80f, 0.64f));
		var inputStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.11f, 0.15f, 0.94f),
			BorderColor = new Color(0.56f, 0.82f, 0.78f, 0.56f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomRight = 14, CornerRadiusBottomLeft = 14,
			ContentMarginLeft = 20f, ContentMarginRight = 16f, ContentMarginTop = 10f, ContentMarginBottom = 10f
		};
		var inputFocusStyle = (StyleBoxFlat)inputStyle.Duplicate();
		inputFocusStyle.BorderColor = new Color(1f, 0.84f, 0.36f, 0.96f);
		_codeInput.AddThemeStyleboxOverride("normal", inputStyle);
		_codeInput.AddThemeStyleboxOverride("focus", inputFocusStyle);
		_codeInput.TextChanged += text =>
		{
			string digitsOnly = ExtractDigits(text, maxLen: 6);
			if (digitsOnly != text)
			{
				int caret = _codeInput.CaretColumn;
				_codeInput.Text = digitsOnly;
				_codeInput.CaretColumn = Mathf.Min(caret, digitsOnly.Length);
			}
		};
		_codeInput.TextSubmitted += _ => OnJoinByCodePressed();
		inputRow.AddChild(_codeInput);
		MobileUiHelper.AttachKeyboardAvoidance(_joinShell, _codeInput);

		var pasteBtn = MakeGameButton("Dán", TexBtnTeal, new Vector2(124f, 68f), 26, new Color(0.04f, 0.18f, 0.24f, 0.94f));
		pasteBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			string clip = ExtractDigits(DisplayServer.ClipboardGet(), maxLen: 6);
			if (string.IsNullOrEmpty(clip))
			{
				MobileUiHelper.ShowCenterToast(this, "Bộ nhớ tạm chưa có mã số phòng nào!");
				return;
			}
			_codeInput.Text = clip;
			MobileUiHelper.ShowCenterToast(this, $"Đã dán mã: {clip}", 1.5f);
		};
		inputRow.AddChild(pasteBtn);

		var joinBtn = MakeGameButton("Vào ngay", TexBtnGreen, new Vector2(210f, 68f), 27, new Color(0.05f, 0.24f, 0.08f, 0.95f));
		joinBtn.Pressed += OnJoinByCodePressed;
		inputRow.AddChild(joinBtn);

		var divRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		divRow.AddThemeConstantOverride("separation", 18);
		vbox.AddChild(divRow);

		var lineL = new ColorRect { CustomMinimumSize = new Vector2(216f, 2f), SizeFlagsVertical = SizeFlags.ShrinkCenter, Color = new Color(0.95f, 0.84f, 0.48f, 0.30f) };
		var divLbl = MakeLabel("hoặc tạo phòng tùy chỉnh", 22, new Color(0.78f, 0.88f, 0.88f, 0.84f), useDisplayFont: false);
		var lineR = new ColorRect { CustomMinimumSize = new Vector2(216f, 2f), SizeFlagsVertical = SizeFlags.ShrinkCenter, Color = new Color(0.95f, 0.84f, 0.48f, 0.30f) };
		divRow.AddChild(lineL);
		divRow.AddChild(divLbl);
		divRow.AddChild(lineR);

		var createRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		createRow.AddThemeConstantOverride("separation", 16);
		vbox.AddChild(createRow);

		_createMode1v1Btn = MakeGameButton("1 VS 1", TexBtnTeal, new Vector2(166f, 66f), 26, new Color(0.04f, 0.16f, 0.22f, 0.94f));
		_createMode1v1Btn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			_draftCreateMode = TeamMode.Solo1v1;
			UpdateCreateModeToggleVisuals();
		};
		createRow.AddChild(_createMode1v1Btn);

		_createMode2v2Btn = MakeGameButton("2 VS 2", TexBtnTeal, new Vector2(166f, 66f), 26, new Color(0.04f, 0.16f, 0.22f, 0.94f));
		if (GameCatalog.Is2v2Locked)
		{
			AudioManager.SuppressAutoClick(_createMode2v2Btn);
			_createMode2v2LockBadge = AttachLockBadge(_createMode2v2Btn);
		}
		_createMode2v2Btn.Pressed += () =>
		{
			if (GameCatalog.Is2v2Locked)
			{
				MobileUiHelper.HapticHeavy();
				AudioManager.Instance?.PlaySfx("error", -10f, 0f);
				RattleLockBadge(_createMode2v2LockBadge);
				MobileUiHelper.ShowCenterToast(this, "Chế độ 2 VS 2 đang được hoàn thiện, sắp ra mắt!");
				return;
			}
			MobileUiHelper.HapticLight();
			_draftCreateMode = TeamMode.Duo2v2;
			UpdateCreateModeToggleVisuals();
		};
		createRow.AddChild(_createMode2v2Btn);

		var createBtn = MakeGameButton("Tạo phòng mới", TexBtnAmber, new Vector2(304f, 66f), 27, new Color(0.32f, 0.14f, 0.02f, 0.95f));
		createBtn.Pressed += OnCreateCustomRoomPressed;
		createRow.AddChild(createBtn);
	}

	private void BuildRoomPageLayer()
	{
		_roomPageLayer = new Control
		{
			Name = "RoomPageLayer",
			Visible = false,
			MouseFilter = MouseFilterEnum.Stop
		};
		_roomPageLayer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(_roomPageLayer);

		if (GameBgScene != null)
		{
			var bgInst = GameBgScene.Instantiate<Control>();
			if (bgInst != null)
			{
				bgInst.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
				bgInst.MouseFilter = MouseFilterEnum.Ignore;
				_roomPageLayer.AddChild(bgInst);
			}
		}
		else
		{
			var fallbackBg = new ColorRect { Color = new Color(0.06f, 0.25f, 0.34f, 1f), MouseFilter = MouseFilterEnum.Ignore };
			fallbackBg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			_roomPageLayer.AddChild(fallbackBg);
		}

		var vignette = new ColorRect { Color = new Color(0.01f, 0.06f, 0.09f, 0.24f), MouseFilter = MouseFilterEnum.Ignore };
		vignette.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_roomPageLayer.AddChild(vignette);

		// Bố cục: [Khu sân khấu bên trái (co giãn)] + [Dải Bạn bè neo sát mép phải chứa nút Tìm trận / Bắt đầu]
		var rootRow = new HBoxContainer { Name = "RoomRootRow", MouseFilter = MouseFilterEnum.Ignore };
		rootRow.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		rootRow.AddThemeConstantOverride("separation", 0);
		_roomPageLayer.AddChild(rootRow);

		_roomPageSafeMargin = new MarginContainer
		{
			Name = "RoomPageSafeMargin",
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_roomPageSafeMargin.AddThemeConstantOverride("margin_left", 44);
		_roomPageSafeMargin.AddThemeConstantOverride("margin_top", 34);
		_roomPageSafeMargin.AddThemeConstantOverride("margin_right", 28);
		_roomPageSafeMargin.AddThemeConstantOverride("margin_bottom", 34);
		rootRow.AddChild(_roomPageSafeMargin);

		var pageVBox = new VBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		pageVBox.AddThemeConstantOverride("separation", 14);
		_roomPageSafeMargin.AddChild(pageVBox);

		// 1A. HÀNG ĐẦU: Sảnh · Rời phòng  |  Tiêu đề Chế độ & Bản đồ  |  Cài đặt · Mời bạn (tổng bề rộng gọn < 1450px, KHÔNG BAO GIỜ tràn mép phải)
		var topBar = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		topBar.AddThemeConstantOverride("separation", 14);
		pageVBox.AddChild(topBar);

		var backBtn = MakeGameButton("Sảnh", TexBtnTeal, new Vector2(162f, 68f), 26, new Color(0.04f, 0.16f, 0.22f, 0.94f));
		backBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			CloseModal(notifyMinimize: true);
		};
		topBar.AddChild(backBtn);

		_leaveRoomBtn = MakeGameButton("Rời phòng", TexBtnRed, new Vector2(204f, 68f), 26, new Color(0.28f, 0.04f, 0.04f, 0.95f));
		_leaveRoomBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			RequestLeaveWithConfirm();
		};
		topBar.AddChild(_leaveRoomBtn);

		var titleCenter = new CenterContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore
		};
		topBar.AddChild(titleCenter);

		var titleStrip = new PanelContainer();
		titleStrip.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.12f, 0.17f, 0.90f),
			BorderColor = new Color(0.95f, 0.82f, 0.42f, 0.56f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 18, CornerRadiusTopRight = 18, CornerRadiusBottomRight = 18, CornerRadiusBottomLeft = 18,
			ContentMarginLeft = 28f, ContentMarginRight = 28f, ContentMarginTop = 12f, ContentMarginBottom = 12f
		});
		titleCenter.AddChild(titleStrip);

		_roomModeTagLabel = MakeLabel("Tùy chỉnh  |  2 VS 2  |  Chợ Đầu Mối", 26, new Color(1f, 0.93f, 0.62f, 0.98f), useDisplayFont: true);
		_roomModeTagLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_roomModeTagLabel.VerticalAlignment = VerticalAlignment.Center;
		titleStrip.AddChild(_roomModeTagLabel);

		_roomSettingsBtn = MakeIconGameButton("Cài đặt", TexIconSetting, TexBtnTeal, new Vector2(196f, 68f), 26, new Color(0.04f, 0.16f, 0.22f, 0.94f));
		_roomSettingsBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			if (IsSearchingAny)
			{
				MobileUiHelper.ShowCenterToast(this, SearchBlockMessage);
				return;
			}
			OpenSettingsOverlay();
		};
		topBar.AddChild(_roomSettingsBtn);

		// 1B. HÀNG MÃ PHÒNG RIÊNG BIỆT Ở GIỮA (Sao chép có icon & Gửi Thế giới to rõ, không chèn ép thanh trên)
		var codeCenter = new CenterContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_roomCodeBarWrap = codeCenter;
		pageVBox.AddChild(codeCenter);

		var codeStrip = new PanelContainer();
		codeStrip.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.11f, 0.16f, 0.88f),
			BorderColor = new Color(0.54f, 0.86f, 0.80f, 0.44f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 18, CornerRadiusTopRight = 18, CornerRadiusBottomRight = 18, CornerRadiusBottomLeft = 18,
			ContentMarginLeft = 26f, ContentMarginRight = 20f, ContentMarginTop = 9f, ContentMarginBottom = 9f
		});
		codeCenter.AddChild(codeStrip);

		var codeRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		codeRow.AddThemeConstantOverride("separation", 18);
		codeStrip.AddChild(codeRow);

		var codeCaption = MakeLabel("MÃ PHÒNG", 22, new Color(0.84f, 0.92f, 0.90f, 0.88f), useDisplayFont: false);
		codeCaption.VerticalAlignment = VerticalAlignment.Center;
		codeRow.AddChild(codeCaption);

		_roomCodeValueLabel = MakeLabel("------", 35, new Color(0.48f, 0.98f, 0.78f, 1f), useDisplayFont: true);
		_roomCodeValueLabel.VerticalAlignment = VerticalAlignment.Center;
		codeRow.AddChild(_roomCodeValueLabel);

		_copyCodeBtn = MakeIconGameButton("Sao chép", TexIconCopy, TexBtnTeal, new Vector2(214f, 60f), 25, new Color(0.04f, 0.16f, 0.22f, 0.94f));
		AudioManager.SuppressAutoClick(_copyCodeBtn);
		_copyCodeBtn.Pressed += OnCopyRoomCodePressed;
		codeRow.AddChild(_copyCodeBtn);

		_shareWorldBtn = MakeGameButton("Gửi Thế giới", TexBtnAmber, new Vector2(238f, 60f), 25, new Color(0.32f, 0.14f, 0.02f, 0.95f));
		_shareWorldBtn.Pressed += OnShareRoomToWorldPressed;
		codeRow.AddChild(_shareWorldBtn);

		// 2. CENTER ARENA (Chuyển linh hoạt giữa Custom 2 phe có VS và Tổ đội ghép trận KHÔNG hiện đối thủ)
		var stageHost = new Control
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore
		};
		pageVBox.AddChild(stageHost);

		// 2A. Custom Arena (Đội Xanh — VS — Đội Đỏ)
		var customHBox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		customHBox.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		customHBox.AddThemeConstantOverride("separation", 12);
		_customArenaRow = customHBox;
		stageHost.AddChild(customHBox);

		var team1Col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
		team1Col.AddThemeConstantOverride("separation", 18);
		customHBox.AddChild(team1Col);

		_team1HeaderLabel = CreateTeamHeaderBadge(team1Col, "Đội Xanh", new Color(0.36f, 0.80f, 1.0f, 1f), new Color(0.05f, 0.22f, 0.34f, 0.90f));
		_team1StageRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
		_team1StageRow.AddThemeConstantOverride("separation", 18);
		team1Col.AddChild(_team1StageRow);

		var vsCol = new VBoxContainer { CustomMinimumSize = new Vector2(108f, 0f), SizeFlagsVertical = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
		vsCol.AddThemeConstantOverride("separation", 16);
		customHBox.AddChild(vsCol);

		vsCol.AddChild(new ColorRect { CustomMinimumSize = new Vector2(2f, 156f), SizeFlagsHorizontal = SizeFlags.ShrinkCenter, Color = new Color(1f, 0.86f, 0.42f, 0.34f), MouseFilter = MouseFilterEnum.Ignore });
		var vsBadge = new PanelContainer { CustomMinimumSize = new Vector2(112f, 112f), SizeFlagsHorizontal = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
		vsBadge.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.14f, 0.08f, 0.03f, 0.94f),
			BorderColor = new Color(1f, 0.82f, 0.34f, 0.94f),
			BorderWidthLeft = 3, BorderWidthTop = 3, BorderWidthRight = 3, BorderWidthBottom = 3,
			CornerRadiusTopLeft = 56, CornerRadiusTopRight = 56, CornerRadiusBottomRight = 56, CornerRadiusBottomLeft = 56,
			ShadowColor = new Color(1f, 0.72f, 0.20f, 0.28f),
			ShadowSize = 14
		});
		var vsLbl = MakeLabel("VS", 46, new Color(1f, 0.88f, 0.36f, 1f), useDisplayFont: true);
		vsLbl.HorizontalAlignment = HorizontalAlignment.Center;
		vsLbl.VerticalAlignment = VerticalAlignment.Center;
		vsBadge.AddChild(vsLbl);
		vsCol.AddChild(vsBadge);
		vsCol.AddChild(new ColorRect { CustomMinimumSize = new Vector2(2f, 156f), SizeFlagsHorizontal = SizeFlags.ShrinkCenter, Color = new Color(1f, 0.86f, 0.42f, 0.34f), MouseFilter = MouseFilterEnum.Ignore });

		var team2Col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
		team2Col.AddThemeConstantOverride("separation", 18);
		customHBox.AddChild(team2Col);

		_team2HeaderLabel = CreateTeamHeaderBadge(team2Col, "Đội Đỏ", new Color(1.0f, 0.48f, 0.46f, 1f), new Color(0.32f, 0.09f, 0.12f, 0.90f));
		_team2StageRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
		_team2StageRow.AddThemeConstantOverride("separation", 18);
		team2Col.AddChild(_team2StageRow);

		// 2B. Squad / Matchmaking Arena (Thường / Xếp hạng / Đấu máy — KHÔNG hiện đối thủ, KHÔNG hiện chữ "Tổ đội của bạn" thừa)
		var squadVBox = new VBoxContainer { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
		squadVBox.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		squadVBox.AddThemeConstantOverride("separation", 12);
		_squadArenaWrap = squadVBox;
		stageHost.AddChild(squadVBox);

		_squadStageRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
		_squadStageRow.AddThemeConstantOverride("separation", 56);
		squadVBox.AddChild(_squadStageRow);

		// 3. BOTTOM BAR: Đổi đội (nếu Custom) + Khung xem trước Chat giống hệt ngoài Sảnh (chạm vào ưu tiên mở Chat tổ đội)
		var bottomBar = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		bottomBar.AddThemeConstantOverride("separation", 16);
		pageVBox.AddChild(bottomBar);

		_switchTeamBtn = MakeGameButton("Đổi đội", TexBtnTeal, new Vector2(188f, 76f), 26, new Color(0.04f, 0.16f, 0.22f, 0.94f));
		_switchTeamBtn.SizeFlagsVertical = SizeFlags.ShrinkCenter;
		AudioManager.SuppressAutoClick(_switchTeamBtn);
		_switchTeamBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			if (IsSearchingAny)
			{
				AudioManager.Instance?.PlaySfx("error", -10f, 0f);
				MobileUiHelper.ShowCenterToast(this, SearchBlockMessage);
				return;
			}
			AudioManager.Instance?.PlayTabSwitchSfx();
			RealtimeMatchClient.Instance?.SendCustomSwitchTeam();
		};
		bottomBar.AddChild(_switchTeamBtn);

		BuildRoomChatPreviewBar(bottomBar);
		bottomBar.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });

		BuildFriendDock(rootRow);
	}

	private void BuildRoomChatPreviewBar(HBoxContainer parent)
	{
		_roomChatPreviewBar = new PanelContainer
		{
			Name = "RoomChatPreviewBar",
			TextureFilter = TextureFilterEnum.Linear,
			CustomMinimumSize = new Vector2(690f, 108f),
			SizeFlagsVertical = SizeFlags.ShrinkEnd,
			MouseFilter = MouseFilterEnum.Stop
		};
		_roomChatPreviewBar.AddThemeStyleboxOverride(
			"panel",
			MakeTextureBox(TexChatPreviewFrame, 44, 44, 22, 12, 22, 12));
		parent.AddChild(_roomChatPreviewBar);

		var hbox = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		hbox.AddThemeConstantOverride("separation", 16);
		_roomChatPreviewBar.AddChild(hbox);

		var iconWrap = new Control
		{
			CustomMinimumSize = new Vector2(56f, 56f),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		hbox.AddChild(iconWrap);

		var chatIcon = new TextureRect
		{
			Texture = TexChatIcon,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		chatIcon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		iconWrap.AddChild(chatIcon);

		var badge = new PanelContainer
		{
			Visible = false,
			MouseFilter = MouseFilterEnum.Ignore
		};
		badge.SetAnchorsPreset(LayoutPreset.TopRight);
		badge.OffsetLeft = -18f; badge.OffsetTop = -6f; badge.OffsetRight = 10f; badge.OffsetBottom = 22f;
		badge.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.92f, 0.20f, 0.22f, 1f),
			BorderColor = new Color(1f, 0.94f, 0.80f, 0.95f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomRight = 14, CornerRadiusBottomLeft = 14,
			ContentMarginLeft = 6f, ContentMarginRight = 6f, ContentMarginTop = 1f, ContentMarginBottom = 1f
		});
		_roomChatUnreadLabel = MakeLabel("0", 20, Colors.White, useDisplayFont: true);
		_roomChatUnreadLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_roomChatUnreadLabel.VerticalAlignment = VerticalAlignment.Center;
		badge.AddChild(_roomChatUnreadLabel);
		_roomChatUnreadBadge = badge;
		iconWrap.AddChild(badge);

		var linesVBox = new VBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		linesVBox.AddThemeConstantOverride("separation", 4);
		hbox.AddChild(linesVBox);

		_roomChatLine1 = MakeLabel("[Tổ đội] Chưa có tin nhắn nào", 24, new Color(0.92f, 0.96f, 0.95f, 0.94f), useDisplayFont: true);
		_roomChatLine1.ClipText = true;
		_roomChatLine1.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		linesVBox.AddChild(_roomChatLine1);

		_roomChatLine2 = MakeLabel("Nhấn để mở Chat tổ đội...", 24, new Color(1f, 0.90f, 0.56f, 0.98f), useDisplayFont: true);
		_roomChatLine2.ClipText = true;
		_roomChatLine2.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		linesVBox.AddChild(_roomChatLine2);

		var hitBtn = new Button
		{
			Flat = true,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		hitBtn.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
		hitBtn.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
		hitBtn.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
		hitBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		hitBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			if (HasOnlineRoom)
			{
				OnOpenTeamChatRequested?.Invoke();
			}
			else
			{
				OnOpenWorldChatRequested?.Invoke();
			}
		};
		_roomChatPreviewBar.AddChild(hitBtn);
		UIButtonHelper.AttachBounceEffect(hitBtn, 0.97f, ButtonPivotMode.Center, _roomChatPreviewBar);
	}

	public void UpdateChatPreview(string line1, string line2, int totalUnread)
	{
		if (_roomChatLine1 != null)
		{
			_roomChatLine1.Text = string.IsNullOrWhiteSpace(line1) ? "[Tổ đội] Chưa có tin nhắn nào" : line1;
		}
		if (_roomChatLine2 != null)
		{
			_roomChatLine2.Text = string.IsNullOrWhiteSpace(line2) ? "Nhấn để mở Chat tổ đội..." : line2;
		}
		if (_roomChatUnreadBadge != null) _roomChatUnreadBadge.Visible = totalUnread > 0;
		if (_roomChatUnreadLabel != null) _roomChatUnreadLabel.Text = totalUnread > 99 ? "99+" : totalUnread.ToString();
	}

	private void BuildFriendDock(HBoxContainer parent)
	{
		_friendDockMargin = new MarginContainer
		{
			Name = "FriendDockMargin",
			SizeFlagsVertical = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_friendDockMargin.AddThemeConstantOverride("margin_left", 0);
		_friendDockMargin.AddThemeConstantOverride("margin_top", 18);
		_friendDockMargin.AddThemeConstantOverride("margin_right", 18);
		_friendDockMargin.AddThemeConstantOverride("margin_bottom", 18);
		parent.AddChild(_friendDockMargin);

		_friendDock = new PanelContainer
		{
			Name = "FriendDock",
			CustomMinimumSize = new Vector2(420f, 0f),
			SizeFlagsVertical = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Stop
		};
		// Dùng khung gốc panel_stats_frame.png của game (533x394): viền vàng gọn, góc hoa văn mây chìm đồng bộ 100% asset
		_friendDockStyle = TexFriendDockFrame != null
			? new StyleBoxTexture
			{
				Texture = TexFriendDockFrame,
				TextureMarginLeft = 88f,
				TextureMarginRight = 88f,
				TextureMarginTop = 88f,
				TextureMarginBottom = 88f,
				ContentMarginLeft = 24f,
				ContentMarginRight = 24f,
				ContentMarginTop = 24f,
				ContentMarginBottom = 24f
			}
			: new StyleBoxFlat
			{
				BgColor = new Color(0.02f, 0.10f, 0.14f, 0.86f),
				BorderColor = new Color(0.95f, 0.82f, 0.42f, 0.62f),
				BorderWidthLeft = 2,
				CornerRadiusTopLeft = 24,
				CornerRadiusBottomLeft = 24,
				ContentMarginLeft = 24f,
				ContentMarginRight = 24f,
				ContentMarginTop = 24f,
				ContentMarginBottom = 24f
			};
		_friendDockEmptyStyle = new StyleBoxEmpty
		{
			ContentMarginLeft = 24f,
			ContentMarginRight = 24f,
			ContentMarginTop = 24f,
			ContentMarginBottom = 24f
		};
		_friendDock.AddThemeStyleboxOverride("panel", _friendDockStyle);
		_friendDockMargin.AddChild(_friendDock);

		var dockCol = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
		dockCol.AddThemeConstantOverride("separation", 14);
		_friendDock.AddChild(dockCol);

		var section = new VBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
		section.AddThemeConstantOverride("separation", 12);
		_friendSection = section;
		dockCol.AddChild(section);

		var headerMargin = new MarginContainer();
		headerMargin.AddThemeConstantOverride("margin_left", 4);
		headerMargin.AddThemeConstantOverride("margin_right", 4);
		headerMargin.AddThemeConstantOverride("margin_top", 2);
		section.AddChild(headerMargin);

		var headerRow = new HBoxContainer();
		headerRow.AddThemeConstantOverride("separation", 10);
		headerMargin.AddChild(headerRow);

		_friendHeaderLabel = MakeLabel("Bạn bè", 26, new Color(1f, 0.94f, 0.68f, 1f), useDisplayFont: true);
		_friendHeaderLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		_friendHeaderLabel.VerticalAlignment = VerticalAlignment.Center;
		_friendHeaderLabel.ClipText = true;
		_friendHeaderLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		headerRow.AddChild(_friendHeaderLabel);

		var refreshBtn = MakeGameButton("Làm mới", TexBtnTeal, new Vector2(154f, 52f), 22, new Color(0.04f, 0.16f, 0.22f, 0.94f));
		refreshBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			_ = LoadFriendDockAsync(force: true);
		};
		headerRow.AddChild(refreshBtn);

		var divMargin = new MarginContainer();
		divMargin.AddThemeConstantOverride("margin_left", 4);
		divMargin.AddThemeConstantOverride("margin_right", 4);
		section.AddChild(divMargin);
		divMargin.AddChild(new ColorRect
		{
			CustomMinimumSize = new Vector2(0f, 2f),
			Color = new Color(0.95f, 0.84f, 0.48f, 0.34f),
			MouseFilter = MouseFilterEnum.Ignore
		});

		_friendScroll = new ScrollContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
		};
		section.AddChild(_friendScroll);

		var listMargin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		listMargin.AddThemeConstantOverride("margin_left", 4);
		listMargin.AddThemeConstantOverride("margin_right", 6);
		listMargin.AddThemeConstantOverride("margin_top", 2);
		listMargin.AddThemeConstantOverride("margin_bottom", 6);
		_friendScroll.AddChild(listMargin);

		_friendListVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_friendListVBox.AddThemeConstantOverride("separation", 10);
		listMargin.AddChild(_friendListVBox);
		MobileUiHelper.AttachElasticOverscroll(_friendScroll, onPullRefresh: () => _ = LoadFriendDockAsync(force: true));
		MobileUiHelper.AttachAutoHideSmoothScrollbar(_friendScroll);

		_friendDockSpacer = new Control { Visible = false, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
		dockCol.AddChild(_friendDockSpacer);

		// Nút Bắt đầu! / Tìm trận! dùng chính asset 2D gốc btn_upgrade_main.png của game (đồng bộ 100% cùng bộ nút)
		_primaryStartNormalStyle = MakeTextureBox(TexBtnRoomStart, 56, 18, 28, 10, 28, 10);
		_primaryStartPressedStyle = MakeTextureBox(TexBtnRoomStart, 56, 18, 28, 12, 28, 8, new Color(0.90f, 0.90f, 0.90f, 1f));
		_primaryCancelNormalStyle = MakeTextureBox(TexBtnRed, 36, 16, 26, 10, 26, 10);
		_primaryCancelPressedStyle = MakeTextureBox(TexBtnRed, 36, 16, 26, 12, 26, 8, new Color(0.88f, 0.88f, 0.88f, 1f));

		_primaryBigBtn = new Button
		{
			Name = "BigPrimaryBtn",
			Text = "Bắt đầu!",
			CustomMinimumSize = new Vector2(336f, 98f),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			SizeFlagsVertical = SizeFlags.ShrinkEnd,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (DisplayFont != null) _primaryBigBtn.AddThemeFontOverride("font", DisplayFont);
		_primaryBigBtn.AddThemeFontSizeOverride("font_size", 38);
		_primaryBigBtn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.95f, 1f));
		_primaryBigBtn.AddThemeColorOverride("font_outline_color", new Color(0.32f, 0.14f, 0.03f, 0.96f));
		_primaryBigBtn.AddThemeConstantOverride("outline_size", 5);
		_primaryBigBtn.AddThemeStyleboxOverride("normal", _primaryStartNormalStyle);
		_primaryBigBtn.AddThemeStyleboxOverride("hover", _primaryStartNormalStyle);
		_primaryBigBtn.AddThemeStyleboxOverride("pressed", _primaryStartPressedStyle);
		_primaryBigBtn.AddThemeStyleboxOverride("disabled", _primaryStartNormalStyle);
		_primaryBigBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		if (ShaderShineSweep != null)
		{
			_primaryBtnShineMat = new ShaderMaterial { Shader = ShaderShineSweep };
			_primaryBtnShineMat.SetShaderParameter("shine_strength", 0.12f);
			_primaryBtnShineMat.SetShaderParameter("cycle_seconds", 4.2f);
			_primaryBtnShineMat.SetShaderParameter("sweep_seconds", 0.65f);
			_primaryBigBtn.Material = _primaryBtnShineMat;
		}
		_primaryBigBtn.Pressed += OnPrimaryBigButtonPressed;
		UIButtonHelper.AttachBounceEffect(_primaryBigBtn, pressedScale: 0.95f);
		dockCol.AddChild(_primaryBigBtn);

		// Nút Sẵn sàng / Hủy sẵn sàng cân đối khớp chiều rộng nút Chủ phòng
		_guestReadyBtn = MakeGameButton("Sẵn sàng", TexBtnGreen, new Vector2(336f, 88f), 32, new Color(0.05f, 0.22f, 0.12f, 0.95f));
		_guestReadyBtn.Visible = false;
		_guestReadyBtn.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
		_guestReadyBtn.SizeFlagsVertical = SizeFlags.ShrinkEnd;
		AudioManager.SuppressAutoClick(_guestReadyBtn);
		_guestReadyBtn.Pressed += () =>
		{
			MobileUiHelper.HapticMedium();
			bool wasReady = _guestReadyBtn.Text == "Hủy sẵn sàng";
			if (wasReady) AudioManager.Instance?.PlayModalCloseSfx();
			else AudioManager.Instance?.PlaySfx("ready", -10f, 0f);
			RealtimeMatchClient.Instance?.SendCustomToggleReady();
		};
		dockCol.AddChild(_guestReadyBtn);
	}

	private void BuildSettingsOverlay()
	{
		_settingsOverlay = new Control
		{
			Name = "RoomSettingsOverlay",
			Visible = false,
			MouseFilter = MouseFilterEnum.Stop
		};
		_settingsOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(_settingsOverlay);

		var dim = new ColorRect { Color = new Color(0f, 0f, 0f, 0.68f), MouseFilter = MouseFilterEnum.Stop };
		dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		dim.GuiInput += @event =>
		{
			bool tap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (@event is InputEventScreenTouch st && st.Pressed);
			if (tap)
			{
				dim.AcceptEvent();
				HideSettingsOverlay();
			}
		};
		_settingsOverlay.AddChild(dim);

		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_settingsOverlay.AddChild(center);

		var shell = new Control { CustomMinimumSize = new Vector2(1180f, 770f), MouseFilter = MouseFilterEnum.Stop };
		center.AddChild(shell);

		var bg = new Panel { MouseFilter = MouseFilterEnum.Stop };
		bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		bg.OffsetTop = 22f;
		bg.AddThemeStyleboxOverride("panel", MakeTextureBox(TexModalFrame, 68, 68, 0, 0, 0, 0));
		shell.AddChild(bg);

		var banner = new TextureRect
		{
			Texture = TexTitleBanner,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		banner.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
		banner.OffsetLeft = -290f;
		banner.OffsetRight = 290f;
		banner.OffsetTop = -14f;
		banner.OffsetBottom = 98f;
		shell.AddChild(banner);

		var titleLbl = MakeLabel("Cài Đặt Phòng", 34, new Color(1f, 0.99f, 0.94f, 1f), useDisplayFont: true);
		titleLbl.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		titleLbl.OffsetTop = 8f;
		titleLbl.OffsetBottom = -16f;
		titleLbl.HorizontalAlignment = HorizontalAlignment.Center;
		titleLbl.VerticalAlignment = VerticalAlignment.Center;
		banner.AddChild(titleLbl);

		var closeBtn = MakeCloseButton();
		AudioManager.SuppressAutoClick(closeBtn);
		closeBtn.Pressed += () => HideSettingsOverlay();
		shell.AddChild(closeBtn);

		var content = new VBoxContainer();
		content.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		content.OffsetLeft = 56f;
		content.OffsetRight = -56f;
		content.OffsetTop = 126f;
		content.OffsetBottom = -52f;
		content.AddThemeConstantOverride("separation", 20);
		shell.AddChild(content);

		var scroll = new ScrollContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
		};
		content.AddChild(scroll);

		var rowsVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		rowsVBox.AddThemeConstantOverride("separation", 18);
		scroll.AddChild(rowsVBox);

		// Row 1: Chế độ đội
		var modeRow = CreateSettingRow(rowsVBox, "Chế độ đội");
		_set1v1Btn = MakeOptionBtn("1 VS 1", 174f, () =>
		{
			_editTeamMode = TeamMode.Solo1v1;
			_editMapId = GameCatalog.ResolveMapForMode(_editMapId, _editTeamMode, PlayMatchType.Custom).Id;
			RefreshSettingsVisuals();
		});
		_set2v2Btn = MakeOptionBtn("2 VS 2", 174f, () =>
		{
			if (GameCatalog.Is2v2Locked)
			{
				MobileUiHelper.HapticHeavy();
				AudioManager.Instance?.PlaySfx("error", -10f, 0f);
				RattleLockBadge(_set2v2LockBadge);
				MobileUiHelper.ShowCenterToast(this, "Chế độ 2 VS 2 đang được hoàn thiện, sắp ra mắt!");
				return;
			}
			_editTeamMode = TeamMode.Duo2v2;
			_editMapId = GameCatalog.ResolveMapForMode(_editMapId, _editTeamMode, PlayMatchType.Custom).Id;
			RefreshSettingsVisuals();
		});
		if (GameCatalog.Is2v2Locked)
		{
			AudioManager.SuppressAutoClick(_set2v2Btn);
			_set2v2LockBadge = AttachLockBadge(_set2v2Btn);
		}
		modeRow.AddChild(_set1v1Btn);
		modeRow.AddChild(_set2v2Btn);

		// Row 2: Bản đồ dạng Dropdown gọn gàng
		var mapRow = CreateSettingRow(rowsVBox, "Bản đồ");
		_setMapDropdown = new OptionButton
		{
			CustomMinimumSize = new Vector2(468f, 60f),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (DisplayFont != null) _setMapDropdown.AddThemeFontOverride("font", DisplayFont);
		_setMapDropdown.AddThemeFontSizeOverride("font_size", 24);
		_setMapDropdown.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
		_setMapDropdown.AddThemeColorOverride("font_hover_color", new Color(1f, 0.94f, 0.62f, 1f));
		_setMapDropdown.AddThemeColorOverride("font_pressed_color", new Color(1f, 0.92f, 0.54f, 1f));
		_setMapDropdown.AddThemeColorOverride("font_disabled_color", new Color(0.84f, 0.90f, 0.88f, 0.82f));
		var ddNormal = new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.14f, 0.20f, 0.96f),
			BorderColor = new Color(0.95f, 0.82f, 0.42f, 0.78f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomRight = 14, CornerRadiusBottomLeft = 14,
			ContentMarginLeft = 22f, ContentMarginRight = 20f, ContentMarginTop = 10f, ContentMarginBottom = 10f
		};
		var ddHover = (StyleBoxFlat)ddNormal.Duplicate();
		ddHover.BgColor = new Color(0.05f, 0.20f, 0.27f, 0.98f);
		ddHover.BorderColor = new Color(1f, 0.88f, 0.48f, 0.96f);
		_setMapDropdown.AddThemeStyleboxOverride("normal", ddNormal);
		_setMapDropdown.AddThemeStyleboxOverride("hover", ddHover);
		_setMapDropdown.AddThemeStyleboxOverride("pressed", ddHover);
		_setMapDropdown.AddThemeStyleboxOverride("disabled", ddNormal);
		_setMapDropdown.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

		var popup = _setMapDropdown.GetPopup();
		if (popup != null)
		{
			if (BodyFont != null) popup.AddThemeFontOverride("font", BodyFont);
			popup.AddThemeFontSizeOverride("font_size", 24);
			popup.AddThemeColorOverride("font_color", new Color(0.96f, 0.98f, 0.94f, 1f));
			popup.AddThemeColorOverride("font_hover_color", new Color(1f, 0.92f, 0.48f, 1f));
			popup.AddThemeConstantOverride("v_separation", 12);
			popup.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.03f, 0.14f, 0.20f, 0.98f),
				BorderColor = new Color(0.95f, 0.82f, 0.42f, 0.86f),
				BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
				CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomRight = 12, CornerRadiusBottomLeft = 12,
				ContentMarginLeft = 10f, ContentMarginRight = 10f, ContentMarginTop = 10f, ContentMarginBottom = 10f
			});
			popup.AddThemeStyleboxOverride("hover", new StyleBoxFlat
			{
				BgColor = new Color(0.08f, 0.28f, 0.34f, 0.96f),
				CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomRight = 8, CornerRadiusBottomLeft = 8
			});
		}

		RebuildSettingsMapDropdown();
		_setMapDropdown.ItemSelected += idx =>
		{
			int i = (int)idx;
			if (i >= 0 && i < _setMapIds.Count)
			{
				MobileUiHelper.HapticLight();
				AudioManager.Instance?.PlayTabSwitchSfx();
				_editMapId = _setMapIds[i];
			}
		};
		mapRow.AddChild(_setMapDropdown);

		// Row 3: Thời gian trận (rộng rãi, không dính mép nút)
		var timeRow = CreateSettingRow(rowsVBox, "Thời gian trận");
		foreach (var (val, label) in new[] { (3, "3 phút"), (5, "5 phút"), (7, "7 phút"), (0, "Không giới hạn") })
		{
			int v = val;
			var btn = MakeOptionBtn(label, val == 0 ? 270f : 162f, () => { _editMinutes = v; RefreshSettingsVisuals(); });
			_setTimeBtns.Add((v, btn));
			timeRow.AddChild(btn);
		}

		// Row 4: Củ cải Đỏ khởi đầu
		var redRow = CreateSettingRow(rowsVBox, "Củ cải Đỏ đầu trận");
		foreach (var (val, label) in new[] { (0, "0"), (3, "3"), (6, "6"), (-1, "Không giới hạn") })
		{
			int v = val;
			var btn = MakeOptionBtn(label, val < 0 ? 270f : 122f, () => { _editRed = v; RefreshSettingsVisuals(); });
			_setRedBtns.Add((v, btn));
			redRow.AddChild(btn);
		}

		// Row 5: Củ cải Trắng khởi đầu
		var whiteRow = CreateSettingRow(rowsVBox, "Củ cải Trắng đầu trận");
		foreach (var (val, label) in new[] { (0, "0"), (2, "2"), (4, "4"), (-1, "Không giới hạn") })
		{
			int v = val;
			var btn = MakeOptionBtn(label, val < 0 ? 270f : 122f, () => { _editWhite = v; RefreshSettingsVisuals(); });
			_setWhiteBtns.Add((v, btn));
			whiteRow.AddChild(btn);
		}

		// Row 6: Quy định phòng (dài thoáng không chạm đầu nhọn nút)
		var miscRow = CreateSettingRow(rowsVBox, "Quy định phòng");
		_setConsumablesBtn = MakeOptionBtn("Vật phẩm: Bật", 282f, () => { _editConsumables = !_editConsumables; RefreshSettingsVisuals(); });
		_setPrivacyBtn = MakeOptionBtn("Phòng: Công khai", 322f, () => { _editPrivate = !_editPrivate; RefreshSettingsVisuals(); });
		miscRow.AddChild(_setConsumablesBtn);
		miscRow.AddChild(_setPrivacyBtn);

		MobileUiHelper.AttachElasticOverscroll(scroll);

		var footerRow = new HBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			Alignment = BoxContainer.AlignmentMode.Center
		};
		footerRow.AddThemeConstantOverride("separation", 18);
		content.AddChild(footerRow);

		_setReadOnlyLabel = MakeLabel("Chỉ Chủ phòng có thể thay đổi cài đặt phòng.", 23, new Color(1f, 0.88f, 0.56f, 0.92f), useDisplayFont: false);
		_setReadOnlyLabel.Visible = false;
		footerRow.AddChild(_setReadOnlyLabel);

		_setSaveBtn = MakeGameButton("Lưu cài đặt", TexBtnGreen, new Vector2(316f, 68f), 28, new Color(0.05f, 0.24f, 0.08f, 0.95f));
		AudioManager.SuppressAutoClick(_setSaveBtn);
		_setSaveBtn.Pressed += OnSaveSettingsPressed;
		footerRow.AddChild(_setSaveBtn);
	}

	private void BuildConfirmOverlay()
	{
		_confirmOverlay = new Control
		{
			Name = "RoomConfirmOverlay",
			Visible = false,
			MouseFilter = MouseFilterEnum.Stop
		};
		_confirmOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		AddChild(_confirmOverlay);

		var dim = new ColorRect { Color = new Color(0f, 0f, 0f, 0.72f), MouseFilter = MouseFilterEnum.Stop };
		dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		dim.GuiInput += @event =>
		{
			bool tap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (@event is InputEventScreenTouch st && st.Pressed);
			if (tap)
			{
				dim.AcceptEvent();
				HideConfirmDialog();
			}
		};
		_confirmOverlay.AddChild(dim);

		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_confirmOverlay.AddChild(center);

		var shell = new Control { CustomMinimumSize = new Vector2(760f, 400f), MouseFilter = MouseFilterEnum.Stop };
		center.AddChild(shell);

		var bg = new Panel { MouseFilter = MouseFilterEnum.Stop };
		bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		bg.OffsetTop = 20f;
		bg.AddThemeStyleboxOverride("panel", MakeTextureBox(TexModalFrame, 64, 64, 0, 0, 0, 0));
		shell.AddChild(bg);

		var banner = new TextureRect
		{
			Texture = TexTitleBanner,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		banner.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
		banner.OffsetLeft = -250f;
		banner.OffsetRight = 250f;
		banner.OffsetTop = -14f;
		banner.OffsetBottom = 90f;
		shell.AddChild(banner);

		_confirmTitleLabel = MakeLabel("Xác nhận", 30, new Color(1f, 0.99f, 0.94f, 1f), useDisplayFont: true);
		_confirmTitleLabel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_confirmTitleLabel.OffsetTop = 8f;
		_confirmTitleLabel.OffsetBottom = -14f;
		_confirmTitleLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_confirmTitleLabel.VerticalAlignment = VerticalAlignment.Center;
		banner.AddChild(_confirmTitleLabel);

		var body = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		body.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		body.OffsetLeft = 52f;
		body.OffsetRight = -52f;
		body.OffsetTop = 112f;
		body.OffsetBottom = -40f;
		body.AddThemeConstantOverride("separation", 30);
		shell.AddChild(body);

		_confirmMessageLabel = MakeLabel("", 25, new Color(0.95f, 0.97f, 0.94f, 0.96f), useDisplayFont: false);
		_confirmMessageLabel.HorizontalAlignment = HorizontalAlignment.Center;
		_confirmMessageLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		body.AddChild(_confirmMessageLabel);

		var btns = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		btns.AddThemeConstantOverride("separation", 24);
		body.AddChild(btns);

		_confirmCancelBtn = MakeGameButton("Ở lại", TexBtnTeal, new Vector2(210f, 64f), 26, new Color(0.04f, 0.16f, 0.22f, 0.94f));
		AudioManager.SuppressAutoClick(_confirmCancelBtn);
		_confirmCancelBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			HideConfirmDialog();
		};
		btns.AddChild(_confirmCancelBtn);

		_confirmOkBtn = MakeGameButton("Xác nhận", TexBtnRed, new Vector2(236f, 64f), 26, new Color(0.28f, 0.04f, 0.04f, 0.95f));
		_confirmOkBtn.Pressed += () =>
		{
			MobileUiHelper.HapticMedium();
			var act = _pendingConfirmAction;
			HideConfirmDialog(playSfx: false);
			act?.Invoke();
		};
		btns.AddChild(_confirmOkBtn);
	}

	private void ShowConfirmDialog(string title, string message, string confirmText, string cancelText, Action onConfirm)
	{
		if (_confirmOverlay == null) return;
		EnsureFullRect();
		if (!Visible)
		{
			Visible = true;
			if (_joinPopupLayer != null) _joinPopupLayer.Visible = false;
			if (_roomPageLayer != null) _roomPageLayer.Visible = false;
		}
		MoveToFront();
		_pendingConfirmAction = onConfirm;
		if (_confirmTitleLabel != null) _confirmTitleLabel.Text = title ?? "Xác nhận";
		if (_confirmMessageLabel != null) _confirmMessageLabel.Text = message ?? string.Empty;
		if (_confirmOkBtn != null) _confirmOkBtn.Text = confirmText ?? "Xác nhận";
		if (_confirmCancelBtn != null) _confirmCancelBtn.Text = cancelText ?? "Hủy";
		_confirmOverlay.Visible = true;
		_confirmOverlay.MoveToFront();
	}

	private void HideConfirmDialog(bool playSfx = true)
	{
		bool wasVisible = _confirmOverlay != null && _confirmOverlay.Visible;
		_pendingConfirmAction = null;
		if (_confirmOverlay != null) _confirmOverlay.Visible = false;
		if (wasVisible && playSfx) AudioManager.Instance?.PlayModalCloseSfx();
		bool anyPrimaryVisible = (_joinPopupLayer != null && _joinPopupLayer.Visible)
			|| (_roomPageLayer != null && _roomPageLayer.Visible);
		if (!anyPrimaryVisible)
		{
			Visible = false;
		}
	}

	private void OpenSettingsOverlay()
	{
		if (_settingsOverlay == null || _currentRoom == null) return;
		var data = PlayerDataManager.Instance;

		_editTeamMode = string.Equals(_currentRoom.TeamMode, "2v2", StringComparison.OrdinalIgnoreCase)
			? TeamMode.Duo2v2
			: TeamMode.Solo1v1;
		_editMapId = GameCatalog.ResolveMapForMode(
			string.IsNullOrWhiteSpace(_currentRoom.MapId) ? data?.SelectedMapId : _currentRoom.MapId,
			_editTeamMode,
			PlayMatchType.Custom).Id;
		_editMinutes = ReadConfigInt(_currentRoom.CustomConfig, "matchMinutes", data?.CustomMatchMinutes ?? 5);
		_editRed = ReadConfigInt(_currentRoom.CustomConfig, "startingRedRadish", data?.CustomStartingRedRadish ?? 0);
		_editWhite = ReadConfigInt(_currentRoom.CustomConfig, "startingWhiteRadish", data?.CustomStartingWhiteRadish ?? 0);
		_editConsumables = ReadConfigBool(_currentRoom.CustomConfig, "allowConsumables", data?.CustomAllowConsumables ?? true);
		_editPrivate = ReadConfigBool(_currentRoom.CustomConfig, "isPrivate", data?.CustomIsPrivate ?? false);

		string selfId = RealtimeMatchClient.Instance?.SelfPlayerId ?? string.Empty;
		bool isHost = !string.IsNullOrEmpty(selfId) && _currentRoom.HostId == selfId;

		SetSettingsEditable(isHost);
		RefreshSettingsVisuals();

		_settingsOverlay.Visible = true;
		_settingsOverlay.MoveToFront();
	}

	private void HideSettingsOverlay(bool playSfx = true)
	{
		if (_settingsOverlay != null && _settingsOverlay.Visible)
		{
			_settingsOverlay.Visible = false;
			if (playSfx) AudioManager.Instance?.PlayModalCloseSfx();
		}
	}

	private void SetSettingsEditable(bool isHost)
	{
		if (_set1v1Btn != null) _set1v1Btn.Disabled = !isHost;
		if (_set2v2Btn != null) _set2v2Btn.Disabled = !isHost;
		if (_setMapDropdown != null) _setMapDropdown.Disabled = !isHost;
		foreach (var (_, b) in _setTimeBtns) b.Disabled = !isHost;
		foreach (var (_, b) in _setRedBtns) b.Disabled = !isHost;
		foreach (var (_, b) in _setWhiteBtns) b.Disabled = !isHost;
		if (_setConsumablesBtn != null) _setConsumablesBtn.Disabled = !isHost;
		if (_setPrivacyBtn != null) _setPrivacyBtn.Disabled = !isHost;
		if (_setSaveBtn != null) _setSaveBtn.Visible = isHost;
		if (_setReadOnlyLabel != null) _setReadOnlyLabel.Visible = !isHost;
	}

	private void RebuildSettingsMapDropdown()
	{
		if (_setMapDropdown == null) return;
		_setMapDropdown.Clear();
		_setMapIds.Clear();
		foreach (var m in GameCatalog.GetMapsForMode(_editTeamMode))
		{
			if (m.IsComingSoon) continue;
			_setMapIds.Add(m.Id);
			_setMapDropdown.AddItem(m.Name);
		}
		_editMapId = GameCatalog.ResolveMapForMode(_editMapId, _editTeamMode, PlayMatchType.Custom).Id;
		if (_setMapIds.Count > 0)
		{
			int selIdx = _setMapIds.IndexOf(_editMapId);
			_setMapDropdown.Selected = selIdx >= 0 ? selIdx : 0;
			_editMapId = _setMapIds[_setMapDropdown.Selected];
		}
	}

	private void RefreshSettingsVisuals()
	{
		ApplyToggleStyle(_set1v1Btn, _editTeamMode == TeamMode.Solo1v1);
		ApplyToggleStyle(_set2v2Btn, _editTeamMode == TeamMode.Duo2v2 && !GameCatalog.Is2v2Locked, locked: GameCatalog.Is2v2Locked);
		if (_set2v2LockBadge != null) _set2v2LockBadge.Visible = GameCatalog.Is2v2Locked;
		RebuildSettingsMapDropdown();
		foreach (var (val, b) in _setTimeBtns) ApplyToggleStyle(b, val == _editMinutes);
		foreach (var (val, b) in _setRedBtns) ApplyToggleStyle(b, val == _editRed);
		foreach (var (val, b) in _setWhiteBtns) ApplyToggleStyle(b, val == _editWhite);
		if (_setConsumablesBtn != null)
		{
			_setConsumablesBtn.Text = _editConsumables ? "Vật phẩm: Bật" : "Vật phẩm: Tắt";
			ApplyToggleStyle(_setConsumablesBtn, _editConsumables);
		}
		if (_setPrivacyBtn != null)
		{
			_setPrivacyBtn.Text = _editPrivate ? "Phòng: Chỉ bạn bè" : "Phòng: Công khai";
			ApplyToggleStyle(_setPrivacyBtn, !_editPrivate);
		}
	}

	private void OnSaveSettingsPressed()
	{
		if (IsSearchingAny)
		{
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			MobileUiHelper.ShowCenterToast(this, SearchBlockMessage);
			return;
		}
		MobileUiHelper.HapticMedium();
		AudioManager.Instance?.PlayCopyOkSfx();
		_editMapId = GameCatalog.ResolveMapForMode(_editMapId, _editTeamMode, PlayMatchType.Custom).Id;
		var data = PlayerDataManager.Instance;
		data?.SetMatchConfiguration(
			PlayMatchType.Custom,
			_editTeamMode,
			_editMapId,
			data.SelectedBotDifficulty,
			data.CustomSpectatorCount,
			_editMinutes,
			_editRed,
			_editWhite,
			_editConsumables,
			_editPrivate);

		var cfg = new Dictionary<string, object>
		{
			["spectatorCount"] = data?.CustomSpectatorCount ?? 2,
			["matchMinutes"] = _editMinutes,
			["startingRedRadish"] = _editRed,
			["startingWhiteRadish"] = _editWhite,
			["allowConsumables"] = _editConsumables,
			["isPrivate"] = _editPrivate
		};
		RealtimeMatchClient.Instance?.SendCustomUpdateSettings(_editTeamMode, _editMapId, cfg);
		HideSettingsOverlay(playSfx: false);
		MobileUiHelper.ShowCenterToast(this, "Đã lưu cài đặt phòng!");
	}

	private void OnPrimaryBigButtonPressed()
	{
		MobileUiHelper.HapticMedium();
		var rt = RealtimeMatchClient.Instance;

		if (_currentRoom != null && !string.IsNullOrEmpty(_currentRoom.RoomCode))
		{
			if (_currentRoom.IsSearching)
			{
				rt?.SendCustomCancelSearch();
				return;
			}
			string blockReason = GetStartBlockReason(_currentRoom);
			if (!string.IsNullOrEmpty(blockReason))
			{
				MobileUiHelper.HapticHeavy();
				MobileUiHelper.ShowCenterToast(this, blockReason);
				ShakePrimaryButton();
				return;
			}
			rt?.SendCustomStart();
			return;
		}

		if (_isLocalSessionActive)
		{
			if (_externalSearching)
			{
				OnLocalCancelSearchRequested?.Invoke();
			}
			else
			{
				OnLocalStartSearchRequested?.Invoke(_localPlayType, _localTeamMode, _localMapId);
			}
		}
	}

	private void OnCopyRoomCodePressed()
	{
		string code = _currentRoom?.RoomCode;
		if (string.IsNullOrWhiteSpace(code)) return;
		DisplayServer.ClipboardSet(code);
		MobileUiHelper.HapticMedium();
		AudioManager.Instance?.PlayCopyOkSfx();
		MobileUiHelper.ShowCenterToast(this, $"Đã sao chép mã phòng {code}!");
	}

	private async void OnShareRoomToWorldPressed()
	{
		if (_currentRoom == null || string.IsNullOrWhiteSpace(_currentRoom.RoomCode)) return;
		if (IsSearchingAny)
		{
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			MobileUiHelper.ShowCenterToast(this, SearchBlockMessage);
			return;
		}
		ulong now = Time.GetTicksMsec();
		if (now - _lastWorldShareMs < 8000)
		{
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			MobileUiHelper.ShowCenterToast(this, "Vừa gửi lời mời lên Kênh Thế giới, đợi vài giây nhé!");
			return;
		}

		var api = ApiClient.Instance;
		var data = PlayerDataManager.Instance;
		if (api == null || data == null || !data.IsOnlineSession)
		{
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			MobileUiHelper.ShowCenterToast(this, "Cần kết nối trực tuyến để gửi thẻ phòng!");
			return;
		}

		_lastWorldShareMs = now;
		MobileUiHelper.HapticMedium();
		var map = GameCatalog.FindMap(_currentRoom.MapId);
		string modeTxt = string.Equals(_currentRoom.TeamMode, "2v2", StringComparison.OrdinalIgnoreCase) ? "2 VS 2" : "1 VS 1";
		string playLabel = GetPlayTypeLabel(ParsePlayType(_currentRoom.PlayType));
		string inviteText = $"[Phòng #{_currentRoom.RoomCode}] Mời {playLabel} {modeTxt} - {map?.Name ?? "Chợ Đầu Mối"}!";

		var res = await api.SendWorldMessageAsync(inviteText, null);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		if (res.Success)
		{
			AudioManager.Instance?.PlaySfx("message", -10f, 0f);
			MobileUiHelper.ShowCenterToast(this, "Đã gửi thẻ mời phòng lên Kênh Thế giới!");
		}
		else
		{
			_lastWorldShareMs = 0;
			AudioManager.Instance?.PlaySfx("error", -10f, 0f);
			MobileUiHelper.ShowCenterToast(this, string.IsNullOrWhiteSpace(res.Message) ? "Không thể gửi lời mời lúc này!" : res.Message);
		}
	}

	private void UpdateCreateModeToggleVisuals()
	{
		bool is1v1 = _draftCreateMode == TeamMode.Solo1v1 || GameCatalog.Is2v2Locked;
		ApplyToggleStyle(_createMode1v1Btn, is1v1);
		ApplyToggleStyle(_createMode2v2Btn, !is1v1 && !GameCatalog.Is2v2Locked, locked: GameCatalog.Is2v2Locked);
		if (_createMode2v2LockBadge != null) _createMode2v2LockBadge.Visible = GameCatalog.Is2v2Locked;
	}

	private static Control AttachLockBadge(Button btn)
	{
		if (btn == null || TexLockIcon == null) return null;
		var badge = new Control
		{
			Name = "LockBadge2v2",
			AnchorLeft = 1f,
			AnchorRight = 1f,
			AnchorTop = 0f,
			AnchorBottom = 0f,
			OffsetLeft = -28f,
			OffsetTop = -12f,
			OffsetRight = 8f,
			OffsetBottom = 34f,
			Size = new Vector2(36f, 46f),
			PivotOffset = new Vector2(18f, 23f),
			Rotation = 0.14f,
			ZIndex = 3,
			MouseFilter = MouseFilterEnum.Ignore
		};

		badge.AddChild(new TextureRect
		{
			Texture = TexLockIcon,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Position = new Vector2(3f, 4f),
			Size = new Vector2(36f, 46f),
			Modulate = new Color(0.02f, 0.01f, 0.05f, 0.56f),
			MouseFilter = MouseFilterEnum.Ignore
		});
		badge.AddChild(new TextureRect
		{
			Texture = TexLockIcon,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Position = Vector2.Zero,
			Size = new Vector2(36f, 46f),
			MouseFilter = MouseFilterEnum.Ignore
		});
		btn.AddChild(badge);
		return badge;
	}

	private void RattleLockBadge(Control badge, float baseRot = 0.14f)
	{
		if (badge == null || !badge.Visible) return;
		badge.PivotOffset = badge.Size * 0.5f;
		var tw = CreateTween();
		tw.TweenProperty(badge, "rotation", baseRot - 0.18f, 0.045f);
		tw.TweenProperty(badge, "rotation", baseRot + 0.20f, 0.055f);
		tw.TweenProperty(badge, "rotation", baseRot - 0.10f, 0.045f);
		tw.TweenProperty(badge, "rotation", baseRot, 0.05f);
	}

	private static void ApplyToggleStyle(Button btn, bool active, bool locked = false)
	{
		if (btn == null) return;
		var tex = active && !locked ? TexBtnAmber : TexBtnTeal;
		Color tint = locked
			? new Color(0.68f, 0.72f, 0.78f, 0.80f)
			: (active ? Colors.White : new Color(0.84f, 0.90f, 0.92f, 0.84f));
		var st = MakeTextureBox(tex, 36, 14, 30, 8, 30, 8, tint);
		btn.AddThemeStyleboxOverride("normal", st);
		btn.AddThemeStyleboxOverride("hover", st);
		btn.AddThemeStyleboxOverride("pressed", st);
		btn.AddThemeStyleboxOverride("disabled", st);
		btn.Modulate = locked ? new Color(0.76f, 0.80f, 0.86f, 0.88f) : (active ? Colors.White : new Color(0.84f, 0.90f, 0.92f, 0.86f));
	}

	private void OnJoinByCodePressed()
	{
		MobileUiHelper.HapticMedium();
		string code = ExtractDigits(_codeInput?.Text, maxLen: 6);
		if (string.IsNullOrEmpty(code))
		{
			MobileUiHelper.ShowCenterToast(this, "Hãy nhập mã phòng trước!");
			return;
		}
		var data = PlayerDataManager.Instance;
		var rt = RealtimeMatchClient.Instance;
		if (OnJoinCodeRequested != null)
		{
			CloseModal(notifyMinimize: false);
			OnJoinCodeRequested.Invoke(code);
			return;
		}
		if (data == null || !data.IsOnlineSession || rt == null)
		{
			MobileUiHelper.ShowCenterToast(this, "Cần kết nối trực tuyến để tham gia phòng!");
			return;
		}
		rt.SendCustomJoin(code);
	}

	private void OnCreateCustomRoomPressed()
	{
		MobileUiHelper.HapticMedium();
		var data = PlayerDataManager.Instance;
		var rt = RealtimeMatchClient.Instance;
		if (data == null || !data.IsOnlineSession || rt == null)
		{
			MobileUiHelper.ShowCenterToast(this, "Cần kết nối trực tuyến để tạo phòng!");
			return;
		}
		string mapId = GameCatalog.ResolveMapForMode(data.SelectedMapId, _draftCreateMode, PlayMatchType.Custom).Id;
		data.BuildServerMatchStartPayload(out _, out _, out var customCfg);
		rt.SendCustomCreate(_draftCreateMode, mapId, customCfg, PlayMatchType.Custom);
	}

	private void RefreshRoomStage()
	{
		ClearSlotTweens();

		if (_currentRoom != null && !string.IsNullOrEmpty(_currentRoom.RoomCode))
		{
			RefreshOnlineRoomStage(_currentRoom);
			return;
		}

		if (_isLocalSessionActive)
		{
			RefreshLocalMatchmakingStage();
		}
	}

	private void RefreshOnlineRoomStage(RealtimeCustomRoomDto room)
	{
		bool isCustom = IsRoomCustom(room);
		bool is2v2 = string.Equals(room.TeamMode, "2v2", StringComparison.OrdinalIgnoreCase);
		var playType = ParsePlayType(room.PlayType);
		var map = GameCatalog.FindMap(room.MapId);

		if (_roomModeTagLabel != null)
		{
			_roomModeTagLabel.Text = $"{GetPlayTypeLabel(playType)}   |   {(is2v2 ? "2 VS 2" : "1 VS 1")}   |   {map?.Name ?? room.MapId}";
		}
		if (_roomCodeBarWrap != null) _roomCodeBarWrap.Visible = true;
		if (_roomCodeValueLabel != null) _roomCodeValueLabel.Text = room.RoomCode ?? "------";
		if (_roomSettingsBtn != null) _roomSettingsBtn.Visible = isCustom;
		SetFriendDockVisible(true);
		_ = LoadFriendDockAsync(force: false);
		if (_switchTeamBtn != null) _switchTeamBtn.Visible = isCustom;
		if (_leaveRoomBtn != null) _leaveRoomBtn.Text = isCustom ? "Rời phòng" : "Rời tổ đội";

		string selfId = RealtimeMatchClient.Instance?.SelfPlayerId ?? string.Empty;

		// Xác định các thành viên mới vừa vào phòng để phát hiệu ứng xuất hiện lung linh
		var newlyJoinedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string joinedToastName = null;
		bool sameRoom = !string.IsNullOrEmpty(_trackedRoomCode)
			&& string.Equals(_trackedRoomCode, room.RoomCode, StringComparison.OrdinalIgnoreCase);
		if (!sameRoom)
		{
			_trackedRoomCode = room.RoomCode ?? string.Empty;
			_knownMemberIds.Clear();
			if (room.Members != null)
			{
				foreach (var m in room.Members)
				{
					if (!string.IsNullOrEmpty(m.Id)) _knownMemberIds.Add(m.Id);
				}
			}
		}
		else if (room.Members != null)
		{
			var currentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var m in room.Members)
			{
				if (string.IsNullOrEmpty(m.Id)) continue;
				currentIds.Add(m.Id);
				if (!_knownMemberIds.Contains(m.Id))
				{
					newlyJoinedIds.Add(m.Id);
					if (m.Id != selfId && string.IsNullOrEmpty(joinedToastName))
					{
						joinedToastName = m.DisplayName;
					}
				}
			}
			_knownMemberIds.Clear();
			foreach (var id in currentIds) _knownMemberIds.Add(id);
		}
		if (!string.IsNullOrWhiteSpace(joinedToastName) && IsRoomPageOpen)
		{
			MobileUiHelper.HapticMedium();
			MobileUiHelper.ShowCenterToast(this, $"{joinedToastName} đã vào phòng!", 2.0f);
		}

		bool isSelfHost = !string.IsNullOrEmpty(selfId) && room.HostId == selfId;
		var selfMember = room.Members?.Find(m => !string.IsNullOrEmpty(selfId) && m.Id == selfId);
		bool isSelfReady = selfMember?.IsReady ?? false;

		if (isCustom)
		{
			if (_customArenaRow != null) _customArenaRow.Visible = true;
			if (_squadArenaWrap != null) _squadArenaWrap.Visible = false;

			int maxPerTeam = is2v2 ? 2 : 1;
			var team1Members = new List<RealtimePlayerDto>();
			var team2Members = new List<RealtimePlayerDto>();
			if (room.Members != null)
			{
				foreach (var m in room.Members)
				{
					if (m.Team == 1) team1Members.Add(m);
					else team2Members.Add(m);
				}
			}

			if (_team1HeaderLabel != null) _team1HeaderLabel.Text = $"Đội Xanh ({team1Members.Count}/{maxPerTeam})";
			if (_team2HeaderLabel != null) _team2HeaderLabel.Text = $"Đội Đỏ ({team2Members.Count}/{maxPerTeam})";

			RebuildTeamStage(_team1StageRow, team1Members, maxPerTeam, teamNumber: 1, selfId, isSelfHost, is2v2, isSquadSoloView: false, newlyJoinedIds);
			RebuildTeamStage(_team2StageRow, team2Members, maxPerTeam, teamNumber: 2, selfId, isSelfHost, is2v2, isSquadSoloView: false, newlyJoinedIds);
		}
		else
		{
			// 2v2 / 1v1 Đấu Thường hoặc Xếp Hạng: KHÔNG hiển thị đối thủ, bỏ chữ tiêu đề thừa
			if (_customArenaRow != null) _customArenaRow.Visible = false;
			if (_squadArenaWrap != null) _squadArenaWrap.Visible = true;

			int maxSquad = is2v2 ? 2 : 1;
			var squadMembers = room.Members ?? new List<RealtimePlayerDto>();
			RebuildTeamStage(_squadStageRow, squadMembers, maxSquad, teamNumber: 1, selfId, isSelfHost, is2v2, isSquadSoloView: true, newlyJoinedIds);
		}

		// Cân chỉnh nút Bắt đầu! / Tìm trận! (Chủ phòng) hoặc Sẵn sàng / Hủy sẵn sàng (Thành viên)
		if (_primaryBigBtn != null) _primaryBigBtn.Visible = isSelfHost;
		if (_guestReadyBtn != null)
		{
			_guestReadyBtn.Visible = !isSelfHost;
			if (!isSelfHost)
			{
				_guestReadyBtn.Disabled = room.IsSearching;
				_guestReadyBtn.Text = isSelfReady ? "Hủy sẵn sàng" : "Sẵn sàng";
				var tex = isSelfReady ? TexBtnRed : TexBtnGreen;
				Color outCol = isSelfReady ? new Color(0.28f, 0.04f, 0.04f, 0.96f) : new Color(0.05f, 0.24f, 0.08f, 0.96f);
				var norm = MakeTextureBox(tex, 36, 16, 22, 10, 22, 10);
				var press = MakeTextureBox(tex, 36, 16, 22, 11, 22, 9, new Color(0.88f, 0.88f, 0.88f, 1f));
				_guestReadyBtn.AddThemeStyleboxOverride("normal", norm);
				_guestReadyBtn.AddThemeStyleboxOverride("hover", norm);
				_guestReadyBtn.AddThemeStyleboxOverride("pressed", press);
				_guestReadyBtn.AddThemeStyleboxOverride("disabled", norm);
				_guestReadyBtn.AddThemeColorOverride("font_outline_color", outCol);
				_guestReadyBtn.Modulate = room.IsSearching ? new Color(0.72f, 0.76f, 0.78f, 0.78f) : Colors.White;
			}
		}

		UpdatePrimaryBigButtonText();
	}

	private void RefreshLocalMatchmakingStage()
	{
		bool is2v2 = _localTeamMode == TeamMode.Duo2v2;
		var map = GameCatalog.FindMap(_localMapId);
		var data = PlayerDataManager.Instance;

		if (_roomModeTagLabel != null)
		{
			_roomModeTagLabel.Text = $"{GetPlayTypeLabel(_localPlayType)}   |   {(is2v2 ? "2 VS 2" : "1 VS 1")}   |   {map?.Name ?? _localMapId}";
		}
		if (_roomCodeBarWrap != null) _roomCodeBarWrap.Visible = false;
		if (_roomSettingsBtn != null) _roomSettingsBtn.Visible = false;
		SetFriendDockVisible(false);
		if (_switchTeamBtn != null) _switchTeamBtn.Visible = false;
		if (_leaveRoomBtn != null) _leaveRoomBtn.Text = "Thoát";

		if (_customArenaRow != null) _customArenaRow.Visible = false;
		if (_squadArenaWrap != null) _squadArenaWrap.Visible = true;

		var selfDto = new RealtimePlayerDto
		{
			Id = "local_self",
			DisplayName = data?.PlayerName ?? "Tiểu thương",
			AvatarStyleIndex = data?.AvatarStyleIndex ?? 0,
			AvatarFrameIndex = data?.AvatarFrameIndex ?? 0,
			SelectedCharacterId = data?.ActiveCharacter?.Id ?? 0,
			Level = data?.PlayerLevel ?? 1,
			Team = 1,
			IsHost = true,
			IsReady = true
		};

		RebuildTeamStage(
			_squadStageRow,
			new List<RealtimePlayerDto> { selfDto },
			maxSlots: 1,
			teamNumber: 1,
			selfId: "local_self",
			isSelfHost: true,
			is2v2: false,
			isSquadSoloView: true);

		if (_primaryBigBtn != null) _primaryBigBtn.Visible = true;
		if (_guestReadyBtn != null) _guestReadyBtn.Visible = false;
		UpdatePrimaryBigButtonText();
	}

	private void ApplyPrimaryButtonTheme(bool isCancelState)
	{
		if (_primaryBigBtn == null) return;
		var norm = isCancelState ? _primaryCancelNormalStyle : _primaryStartNormalStyle;
		var press = isCancelState ? _primaryCancelPressedStyle : _primaryStartPressedStyle;
		if (norm != null)
		{
			_primaryBigBtn.AddThemeStyleboxOverride("normal", norm);
			_primaryBigBtn.AddThemeStyleboxOverride("hover", norm);
			_primaryBigBtn.AddThemeStyleboxOverride("disabled", norm);
		}
		if (press != null)
		{
			_primaryBigBtn.AddThemeStyleboxOverride("pressed", press);
		}
		_primaryBigBtn.AddThemeColorOverride(
			"font_outline_color",
			isCancelState ? new Color(0.28f, 0.04f, 0.04f, 0.96f) : new Color(0.32f, 0.14f, 0.03f, 0.96f));
	}

	private void UpdatePrimaryBigButtonText()
	{
		if (_primaryBigBtn == null) return;

		if (_currentRoom != null && !string.IsNullOrEmpty(_currentRoom.RoomCode))
		{
			bool isCustom = IsRoomCustom(_currentRoom);
			if (_currentRoom.IsSearching)
			{
				int sec = Math.Max(0, (int)_partySearchElapsed);
				_primaryBigBtn.Disabled = false;
				_primaryBigBtn.Modulate = Colors.White;
				ApplyPrimaryButtonTheme(isCancelState: true);
				_primaryBtnShineMat?.SetShaderParameter("shine_strength", 0.0f);
				_primaryBigBtn.AddThemeFontSizeOverride("font_size", 34);
				_primaryBigBtn.Text = $"Hủy  {sec / 60:00}:{sec % 60:00}";
				return;
			}

			bool canGo = string.IsNullOrEmpty(GetStartBlockReason(_currentRoom));
			// Không khóa cứng nút: chỉ làm mờ nhẹ, bấm vào sẽ báo rõ lý do (ai chưa Sẵn sàng / đội còn trống)
			_primaryBigBtn.Disabled = false;
			_primaryBigBtn.Modulate = canGo ? Colors.White : new Color(0.76f, 0.80f, 0.82f, 0.84f);
			ApplyPrimaryButtonTheme(isCancelState: false);
			_primaryBtnShineMat?.SetShaderParameter("shine_strength", canGo ? 0.12f : 0.0f);
			_primaryBigBtn.AddThemeFontSizeOverride("font_size", 38);
			_primaryBigBtn.Text = isCustom ? "Bắt đầu!" : "Tìm trận!";
			return;
		}

		if (_isLocalSessionActive)
		{
			_primaryBigBtn.Disabled = false;
			if (_externalSearching)
			{
				_primaryBigBtn.Modulate = Colors.White;
				ApplyPrimaryButtonTheme(isCancelState: true);
				_primaryBtnShineMat?.SetShaderParameter("shine_strength", 0.0f);
				_primaryBigBtn.AddThemeFontSizeOverride("font_size", 34);
				_primaryBigBtn.Text = $"Hủy  {_externalSearchSeconds / 60:00}:{_externalSearchSeconds % 60:00}";
			}
			else
			{
				_primaryBigBtn.Modulate = Colors.White;
				ApplyPrimaryButtonTheme(isCancelState: false);
				_primaryBtnShineMat?.SetShaderParameter("shine_strength", 0.12f);
				_primaryBigBtn.AddThemeFontSizeOverride("font_size", 38);
				_primaryBigBtn.Text = _localPlayType == PlayMatchType.Bot ? "Bắt đầu!" : "Tìm trận!";
			}
		}
	}

	private void RebuildTeamStage(
		HBoxContainer container,
		List<RealtimePlayerDto> members,
		int maxSlots,
		int teamNumber,
		string selfId,
		bool isSelfHost,
		bool is2v2,
		bool isSquadSoloView,
		HashSet<string> newlyJoinedIds = null)
	{
		if (container == null) return;
		for (int i = container.GetChildCount() - 1; i >= 0; i--)
		{
			var ch = container.GetChild(i);
			container.RemoveChild(ch);
			ch.QueueFree();
		}

		Color auraColor = isSquadSoloView
			? new Color(0.32f, 0.88f, 0.76f, 0.46f)
			: (teamNumber == 1
				? new Color(0.28f, 0.78f, 1.0f, 0.44f)
				: new Color(1.0f, 0.36f, 0.36f, 0.44f));
		Color borderAccent = isSquadSoloView
			? new Color(0.46f, 0.92f, 0.80f, 0.86f)
			: (teamNumber == 1
				? new Color(0.36f, 0.80f, 1.0f, 0.84f)
				: new Color(1.0f, 0.48f, 0.44f, 0.84f));

		for (int slotIdx = 0; slotIdx < maxSlots; slotIdx++)
		{
			var member = slotIdx < members.Count ? members[slotIdx] : null;
			bool isBackStagger = !isSquadSoloView && is2v2 && ((teamNumber == 1 && slotIdx == 0) || (teamNumber == 2 && slotIdx == 1));
			bool isNewlyJoined = member != null && newlyJoinedIds != null && !string.IsNullOrEmpty(member.Id) && newlyJoinedIds.Contains(member.Id);
			var slotNode = member != null
				? BuildOccupiedPedestalSlot(member, selfId, isSelfHost, auraColor, borderAccent, is2v2, isBackStagger, isSquadSoloView, isNewlyJoined)
				: BuildEmptyPedestalSlot(borderAccent, is2v2, isBackStagger, isSquadSoloView);
			container.AddChild(slotNode);
		}
	}

	private Control BuildOccupiedPedestalSlot(
		RealtimePlayerDto member,
		string selfId,
		bool isSelfHost,
		Color auraColor,
		Color borderAccent,
		bool is2v2,
		bool isBackStagger,
		bool isSquadSoloView,
		bool isNewlyJoined = false)
	{
		bool isSelf = !string.IsNullOrEmpty(selfId) && member.Id == selfId;
		int charId = isSelf
			? (PlayerDataManager.Instance?.ActiveCharacter?.Id ?? member.SelectedCharacterId)
			: member.SelectedCharacterId;
		int frameIdx = isSelf
			? (PlayerDataManager.Instance?.AvatarFrameIndex ?? member.AvatarFrameIndex)
			: member.AvatarFrameIndex;
		int avatarIdx = isSelf
			? (PlayerDataManager.Instance?.AvatarStyleIndex ?? member.AvatarStyleIndex)
			: member.AvatarStyleIndex;

		float slotWidth = isSquadSoloView ? (is2v2 ? 500f : 560f) : (is2v2 ? 300f : 500f);
		float stageHeight = isSquadSoloView ? (is2v2 ? 454f : 476f) : (is2v2 ? 410f : 460f);
		float heroSize = isSquadSoloView ? (is2v2 ? 364f : 396f) : (is2v2 ? 276f : 368f);
		float pedestalW = isSquadSoloView ? (is2v2 ? 344f : 374f) : (is2v2 ? 256f : 340f);
		float pedestalH = isSquadSoloView ? (is2v2 ? 114f : 124f) : (is2v2 ? 88f : 114f);

		var root = new VBoxContainer
		{
			CustomMinimumSize = new Vector2(slotWidth, 0f),
			SizeFlagsVertical = SizeFlags.ExpandFill,
			Alignment = BoxContainer.AlignmentMode.End
		};
		root.AddThemeConstantOverride("separation", 14);

		var stageBox = new Control
		{
			CustomMinimumSize = new Vector2(slotWidth, stageHeight),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		root.AddChild(stageBox);

		var auraGrad = new Gradient
		{
			Offsets = new[] { 0.0f, 0.58f, 1.0f },
			Colors = new[] { auraColor, new Color(auraColor.R, auraColor.G, auraColor.B, auraColor.A * 0.35f), new Color(auraColor.R, auraColor.G, auraColor.B, 0f) }
		};
		var auraTex = new GradientTexture2D
		{
			Gradient = auraGrad,
			Fill = GradientTexture2D.FillEnum.Radial,
			FillFrom = new Vector2(0.5f, 0.5f),
			FillTo = new Vector2(0.98f, 0.5f),
			Width = 128,
			Height = 64
		};
		var auraRect = new TextureRect
		{
			Texture = auraTex,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Ignore
		};
		auraRect.SetAnchorsPreset(LayoutPreset.CenterBottom);
		auraRect.OffsetLeft = -pedestalW * 0.62f;
		auraRect.OffsetRight = pedestalW * 0.62f;
		auraRect.OffsetTop = -pedestalH * 1.15f;
		auraRect.OffsetBottom = 10f;
		stageBox.AddChild(auraRect);
		AddStageAtmosphere(stageBox, auraColor, slotWidth, stageHeight, pedestalW, pedestalH);

		var pedestalRect = new TextureRect
		{
			Texture = TexPedestal,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		pedestalRect.SetAnchorsPreset(LayoutPreset.CenterBottom);
		pedestalRect.OffsetLeft = -pedestalW * 0.5f;
		pedestalRect.OffsetRight = pedestalW * 0.5f;
		pedestalRect.OffsetTop = -pedestalH;
		pedestalRect.OffsetBottom = 0f;
		stageBox.AddChild(pedestalRect);

		var charProfile = FindCharacterProfileById(charId);
		var heroTex = CharacterVisualCatalog.GetStageIdleTexture(charId);
		var heroRect = new TextureRect
		{
			Texture = heroTex,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Modulate = CharacterVisualCatalog.GetEffectiveTint(charProfile),
			MouseFilter = MouseFilterEnum.Ignore
		};
		heroRect.SetAnchorsPreset(LayoutPreset.CenterBottom);
		heroRect.OffsetLeft = -heroSize * 0.5f;
		heroRect.OffsetRight = heroSize * 0.5f;
		heroRect.OffsetBottom = -pedestalH * 0.38f;
		heroRect.OffsetTop = heroRect.OffsetBottom - heroSize;
		heroRect.PivotOffset = new Vector2(heroSize * 0.5f, heroSize);
		stageBox.AddChild(heroRect);

		var breathTw = heroRect.CreateTween().SetLoops();
		breathTw.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
		breathTw.TweenProperty(heroRect, "scale", new Vector2(0.992f, 1.022f), 1.45f);
		breathTw.TweenProperty(heroRect, "scale", Vector2.One, 1.45f);
		_slotTweens.Add(breathTw);

		if (isSelfHost && !member.IsHost && !isSelf && !string.IsNullOrEmpty(member.Id))
		{
			string targetId = member.Id;
			string targetName = member.DisplayName ?? "thành viên này";
			var kickBtn = MakeGameButton("Mời ra", TexBtnRed, new Vector2(154f, 50f), 22, new Color(0.28f, 0.04f, 0.04f, 0.95f));
			kickBtn.SetAnchorsPreset(LayoutPreset.TopRight);
			kickBtn.OffsetLeft = -158f;
			kickBtn.OffsetRight = -4f;
			kickBtn.OffsetTop = 4f;
			kickBtn.OffsetBottom = 54f;
			kickBtn.Pressed += () =>
			{
				MobileUiHelper.HapticLight();
				if (IsSearchingAny)
				{
					MobileUiHelper.ShowCenterToast(this, SearchBlockMessage);
					return;
				}
				ShowConfirmDialog(
					"Mời ra khỏi phòng?",
					$"Bạn có chắc muốn mời {targetName} ra khỏi phòng hiện tại không?",
					"Mời ra",
					"Hủy",
					() => RealtimeMatchClient.Instance?.SendCustomKick(targetId));
			};
			stageBox.AddChild(kickBtn);
		}

		// Nhãn vai trò / trạng thái trên đầu nhân vật (không dùng ký tự icon text)
		if (member.IsHost && _currentRoom != null)
		{
			var hostPill = CreateRoleStatusPill("Chủ phòng", new Color(1f, 0.90f, 0.42f, 1f), new Color(0.24f, 0.14f, 0.03f, 0.92f), new Color(1f, 0.84f, 0.34f, 0.94f));
			stageBox.AddChild(hostPill);
			hostPill.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
			hostPill.GrowHorizontal = GrowDirection.Both;
			hostPill.OffsetTop = 4f;
		}
		else if (!member.IsHost && _currentRoom != null)
		{
			bool ready = member.IsReady;
			var statusPill = ready
				? CreateRoleStatusPill("Sẵn sàng", new Color(0.54f, 0.98f, 0.72f, 1f), new Color(0.04f, 0.22f, 0.14f, 0.92f), new Color(0.40f, 0.94f, 0.62f, 0.92f))
				: CreateRoleStatusPill("Chưa sẵn sàng", new Color(0.92f, 0.92f, 0.88f, 0.88f), new Color(0.08f, 0.14f, 0.18f, 0.86f), new Color(0.62f, 0.74f, 0.76f, 0.56f));
			stageBox.AddChild(statusPill);
			statusPill.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
			statusPill.GrowHorizontal = GrowDirection.Both;
			statusPill.OffsetTop = 4f;
		}

		var platePanel = new PanelContainer
		{
			CustomMinimumSize = new Vector2(slotWidth - 8f, 92f),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			MouseFilter = isSelf ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop,
			MouseDefaultCursorShape = isSelf ? CursorShape.Arrow : CursorShape.PointingHand
		};
		platePanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = isSelf ? new Color(0.08f, 0.25f, 0.29f, 0.95f) : new Color(0.03f, 0.14f, 0.19f, 0.92f),
			BorderColor = isSelf ? new Color(1f, 0.86f, 0.36f, 0.96f) : borderAccent,
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 16, CornerRadiusTopRight = 16, CornerRadiusBottomRight = 16, CornerRadiusBottomLeft = 16,
			ContentMarginLeft = 16f, ContentMarginRight = 16f, ContentMarginTop = 10f, ContentMarginBottom = 10f
		});
		if (!isSelf && !string.IsNullOrEmpty(member.Id))
		{
			var captured = member;
			platePanel.GuiInput += @event =>
			{
				bool tap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
					|| (@event is InputEventScreenTouch st && st.Pressed);
				if (!tap) return;
				platePanel.AcceptEvent();
				PublicProfileModal.ShowForPlayer(this, captured.Id, captured.DisplayName, captured.AvatarStyleIndex);
			};
		}
		root.AddChild(platePanel);

		var plateRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		plateRow.AddThemeConstantOverride("separation", 14);
		platePanel.AddChild(plateRow);

		var avWrap = new Control
		{
			CustomMinimumSize = new Vector2(68f, 68f),
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		plateRow.AddChild(avWrap);

		float inset = Mathf.Round(68f * PlayerAvatarFrameCatalog.GetInfo(frameIdx).InsetRatio);
		var avImg = new TextureRect
		{
			Texture = PlayerAvatarCatalog.GetTexture(avatarIdx),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		avWrap.AddChild(avImg);
		avImg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		avImg.OffsetLeft = inset;
		avImg.OffsetTop = inset;
		avImg.OffsetRight = -inset;
		avImg.OffsetBottom = -inset;
		PlayerAvatarFrameCatalog.EnsureFrameOverlay(avWrap, frameIdx);

		var infoVBox = new VBoxContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		infoVBox.AddThemeConstantOverride("separation", 3);
		plateRow.AddChild(infoVBox);

		string displayName = isSelf ? $"{member.DisplayName} (Bạn)" : (member.DisplayName ?? "Tiểu thương");
		var nameLbl = MakeLabel(displayName, is2v2 && !isSquadSoloView ? 24 : 27, isSelf ? new Color(1f, 0.94f, 0.56f, 1f) : Colors.White, useDisplayFont: true);
		nameLbl.ClipText = true;
		nameLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		infoVBox.AddChild(nameLbl);

		string heroName = charProfile?.Name ?? "Tiểu thương";
		var subLbl = MakeLabel($"Cấp {Math.Max(1, member.Level)}  |  {heroName}", is2v2 && !isSquadSoloView ? 20 : 22, new Color(0.82f, 0.94f, 0.92f, 0.90f), useDisplayFont: false);
		subLbl.ClipText = true;
		subLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		infoVBox.AddChild(subLbl);

		if (isBackStagger)
		{
			root.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 24f), MouseFilter = MouseFilterEnum.Ignore });
		}

		if (isNewlyJoined)
		{
			PlayMemberJoinEntrance(stageBox, heroRect, platePanel, auraColor, slotWidth, stageHeight, pedestalW, pedestalH, CharacterVisualCatalog.GetEffectiveTint(charProfile));
		}

		return root;
	}

	private void PlayMemberJoinEntrance(
		Control stageBox,
		TextureRect heroRect,
		PanelContainer platePanel,
		Color auraColor,
		float slotWidth,
		float stageHeight,
		float pedestalW,
		float pedestalH,
		Color finalHeroTint)
	{
		if (stageBox == null || heroRect == null) return;
		AudioManager.Instance?.PlayRoomJoinSfx();

		// 1. Vòng hào quang lan tỏa trên bệ trống đồng khi bạn bè đáp xuống
		var ring = new Panel { MouseFilter = MouseFilterEnum.Ignore };
		float ringW = pedestalW * 0.96f;
		float ringH = pedestalH * 0.92f;
		ring.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(1f, 0.94f, 0.62f, 0.24f),
			BorderColor = new Color(1f, 0.90f, 0.44f, 0.96f),
			BorderWidthLeft = 4, BorderWidthTop = 4, BorderWidthRight = 4, BorderWidthBottom = 4,
			CornerRadiusTopLeft = 60, CornerRadiusTopRight = 60, CornerRadiusBottomRight = 60, CornerRadiusBottomLeft = 60
		});
		ring.Position = new Vector2((slotWidth - ringW) * 0.5f, stageHeight - ringH * 0.92f);
		ring.Size = new Vector2(ringW, ringH);
		ring.PivotOffset = new Vector2(ringW * 0.5f, ringH * 0.5f);
		ring.Scale = new Vector2(0.32f, 0.32f);
		stageBox.AddChild(ring);
		var ringTw = ring.CreateTween().SetParallel(true);
		ringTw.TweenProperty(ring, "scale", new Vector2(1.48f, 1.48f), 0.56f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		ringTw.TweenProperty(ring, "modulate:a", 0f, 0.56f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		ringTw.Chain().TweenCallback(Callable.From(() => { if (IsInstanceValid(ring)) ring.QueueFree(); }));

		// 2. 10 tia sáng vàng-ngọc bùng lên quanh nhân vật vừa vào phòng
		float centerX = slotWidth * 0.5f;
		float baseY = stageHeight - pedestalH * 0.52f;
		for (int i = 0; i < 10; i++)
		{
			float angle = (i / 10f) * Mathf.Tau;
			float spreadX = Mathf.Cos(angle) * pedestalW * (0.34f + (i % 3) * 0.08f);
			float riseY = stageHeight * (0.34f + (i % 4) * 0.11f);
			float sz = (i % 2 == 0) ? 10f : 7f;
			var spark = new Panel { MouseFilter = MouseFilterEnum.Ignore };
			spark.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = i % 2 == 0
					? new Color(1f, 0.94f, 0.52f, 0.96f)
					: new Color(Mathf.Min(1f, auraColor.R + 0.3f), Mathf.Min(1f, auraColor.G + 0.2f), Mathf.Min(1f, auraColor.B + 0.2f), 0.94f),
				CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomRight = 6, CornerRadiusBottomLeft = 6
			});
			spark.Position = new Vector2(centerX - sz * 0.5f, baseY);
			spark.Size = new Vector2(sz, sz);
			stageBox.AddChild(spark);

			float dur = 0.52f + (i % 3) * 0.12f;
			var spTw = spark.CreateTween().SetParallel(true);
			spTw.TweenProperty(spark, "position", new Vector2(centerX + spreadX, baseY - riseY), dur)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			spTw.TweenProperty(spark, "modulate:a", 0f, dur).SetDelay(dur * 0.32f);
			spTw.Chain().TweenCallback(Callable.From(() => { if (IsInstanceValid(spark)) spark.QueueFree(); }));
		}

		// 3. Nhân vật đáp xuống bệ nảy nhẹ kèm ánh chớp vàng rực rồi lắng về màu chuẩn
		float origTop = heroRect.OffsetTop;
		float origBottom = heroRect.OffsetBottom;
		heroRect.OffsetTop = origTop - 48f;
		heroRect.OffsetBottom = origBottom - 48f;
		heroRect.Scale = new Vector2(0.76f, 1.16f);
		heroRect.Modulate = new Color(1.65f, 1.52f, 1.12f, 0f);
		var heroTw = heroRect.CreateTween().SetParallel(true);
		heroTw.TweenProperty(heroRect, "offset_top", origTop, 0.36f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		heroTw.TweenProperty(heroRect, "offset_bottom", origBottom, 0.36f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		heroTw.TweenProperty(heroRect, "scale", Vector2.One, 0.42f).SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
		heroTw.TweenProperty(heroRect, "modulate", finalHeroTint, 0.42f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

		// 4. Bảng tên dưới chân trượt mượt lên
		if (platePanel != null)
		{
			platePanel.Modulate = new Color(1f, 1f, 1f, 0f);
			var pTw = platePanel.CreateTween();
			pTw.TweenProperty(platePanel, "modulate:a", 1f, 0.28f).SetDelay(0.10f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		}
	}

	private Control BuildEmptyPedestalSlot(Color borderAccent, bool is2v2, bool isBackStagger, bool isSquadSoloView)
	{
		float slotWidth = isSquadSoloView ? 500f : (is2v2 ? 300f : 500f);
		float stageHeight = isSquadSoloView ? 454f : (is2v2 ? 410f : 460f);
		float pedestalW = isSquadSoloView ? 336f : (is2v2 ? 248f : 330f);
		float pedestalH = isSquadSoloView ? 110f : (is2v2 ? 84f : 110f);

		var root = new VBoxContainer
		{
			CustomMinimumSize = new Vector2(slotWidth, 0f),
			SizeFlagsVertical = SizeFlags.ExpandFill,
			Alignment = BoxContainer.AlignmentMode.End
		};
		root.AddThemeConstantOverride("separation", 14);

		var stageBox = new Control
		{
			CustomMinimumSize = new Vector2(slotWidth, stageHeight),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter
		};
		root.AddChild(stageBox);

		var pedestalRect = new TextureRect
		{
			Texture = TexPedestal,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Modulate = new Color(0.76f, 0.84f, 0.88f, 0.60f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		pedestalRect.SetAnchorsPreset(LayoutPreset.CenterBottom);
		pedestalRect.OffsetLeft = -pedestalW * 0.5f;
		pedestalRect.OffsetRight = pedestalW * 0.5f;
		pedestalRect.OffsetTop = -pedestalH;
		pedestalRect.OffsetBottom = 0f;
		stageBox.AddChild(pedestalRect);

		// Nút tròn chứa ảnh icon_add_player.png sắc nét (KHÔNG dùng chữ '+' làm icon)
		var inviteCircleBtn = new Button
		{
			CustomMinimumSize = new Vector2(114f, 114f),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		inviteCircleBtn.SetAnchorsPreset(LayoutPreset.Center);
		inviteCircleBtn.OffsetLeft = -57f;
		inviteCircleBtn.OffsetRight = 57f;
		inviteCircleBtn.OffsetTop = -66f;
		inviteCircleBtn.OffsetBottom = 48f;
		var circleStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.04f, 0.18f, 0.24f, 0.76f),
			BorderColor = new Color(borderAccent.R, borderAccent.G, borderAccent.B, 0.74f),
			BorderWidthLeft = 3, BorderWidthTop = 3, BorderWidthRight = 3, BorderWidthBottom = 3,
			CornerRadiusTopLeft = 57, CornerRadiusTopRight = 57, CornerRadiusBottomRight = 57, CornerRadiusBottomLeft = 57
		};
		var circleHover = (StyleBoxFlat)circleStyle.Duplicate();
		circleHover.BgColor = new Color(0.08f, 0.28f, 0.34f, 0.90f);
		circleHover.BorderColor = new Color(1f, 0.86f, 0.36f, 0.96f);
		inviteCircleBtn.AddThemeStyleboxOverride("normal", circleStyle);
		inviteCircleBtn.AddThemeStyleboxOverride("hover", circleHover);
		inviteCircleBtn.AddThemeStyleboxOverride("pressed", circleHover);
		inviteCircleBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

		var addIcon = new TextureRect
		{
			Texture = TexIconAddPlayer,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		addIcon.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		addIcon.OffsetLeft = 24f;
		addIcon.OffsetTop = 24f;
		addIcon.OffsetRight = -24f;
		addIcon.OffsetBottom = -24f;
		inviteCircleBtn.AddChild(addIcon);
		inviteCircleBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			FocusFriendDock();
		};
		UIButtonHelper.AttachBounceEffect(inviteCircleBtn, pressedScale: 0.92f);
		stageBox.AddChild(inviteCircleBtn);

		var plateBtn = new Button
		{
			Text = (isSquadSoloView && is2v2) ? "Mời bạn (hoặc ghép ngẫu nhiên)" : "Mời bạn",
			CustomMinimumSize = new Vector2(slotWidth - 8f, 92f),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (DisplayFont != null) plateBtn.AddThemeFontOverride("font", DisplayFont);
		plateBtn.AddThemeFontSizeOverride("font_size", (isSquadSoloView && is2v2) ? 22 : 26);
		plateBtn.AddThemeColorOverride("font_color", new Color(0.90f, 0.96f, 0.94f, 0.92f));
		var emptyPlate = new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.11f, 0.15f, 0.68f),
			BorderColor = new Color(borderAccent.R, borderAccent.G, borderAccent.B, 0.40f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 16, CornerRadiusTopRight = 16, CornerRadiusBottomRight = 16, CornerRadiusBottomLeft = 16
		};
		var emptyPlateHover = (StyleBoxFlat)emptyPlate.Duplicate();
		emptyPlateHover.BgColor = new Color(0.05f, 0.19f, 0.25f, 0.84f);
		emptyPlateHover.BorderColor = new Color(1f, 0.86f, 0.36f, 0.78f);
		plateBtn.AddThemeStyleboxOverride("normal", emptyPlate);
		plateBtn.AddThemeStyleboxOverride("hover", emptyPlateHover);
		plateBtn.AddThemeStyleboxOverride("pressed", emptyPlateHover);
		plateBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		plateBtn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			FocusFriendDock();
		};
		root.AddChild(plateBtn);

		if (isBackStagger)
		{
			root.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 24f), MouseFilter = MouseFilterEnum.Ignore });
		}

		return root;
	}

	private void SetFriendDockVisible(bool showFriends)
	{
		if (_friendSection != null) _friendSection.Visible = showFriends;
		if (_friendDockSpacer != null) _friendDockSpacer.Visible = !showFriends;
		if (_friendDock != null)
		{
			_friendDock.AddThemeStyleboxOverride("panel", showFriends ? _friendDockStyle : _friendDockEmptyStyle);
		}
	}

	private void FocusFriendDock()
	{
		if (IsSearchingAny)
		{
			MobileUiHelper.ShowCenterToast(this, SearchBlockMessage);
			return;
		}
		if (_friendScroll != null) _friendScroll.ScrollVertical = 0;
		_ = LoadFriendDockAsync(force: true);
		if (_friendDock != null)
		{
			var tw = _friendDock.CreateTween();
			tw.TweenProperty(_friendDock, "modulate", new Color(1.14f, 1.10f, 0.96f, 1f), 0.14f);
			tw.TweenProperty(_friendDock, "modulate", Colors.White, 0.24f);
		}
		MobileUiHelper.ShowCenterToast(this, "Chọn bạn ở danh sách bên phải để mời!", 1.8f);
	}

	private async Task LoadFriendDockAsync(bool force)
	{
		RebuildFriendDockRows();

		var api = ApiClient.Instance;
		var data = PlayerDataManager.Instance;
		if (api == null || data == null || !data.IsOnlineSession)
		{
			if (_friendHeaderLabel != null) _friendHeaderLabel.Text = "Bạn bè";
			return;
		}

		ulong nowMs = Time.GetTicksMsec();
		if (!force && _cachedFriends.Count > 0 && nowMs - _lastFriendLoadMs < 12000) return;
		if (_friendLoadInFlight) return;

		_friendLoadInFlight = true;
		try
		{
			var res = await api.GetFriendsOverviewAsync();
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			_lastFriendLoadMs = Time.GetTicksMsec();
			if (res.Success && res.Data?.Friends != null)
			{
				var list = new List<FriendMeta>();
				foreach (var dto in res.Data.Friends)
				{
					var mapped = PlayerDataManager.MapServerFriendPeer(dto);
					if (mapped != null) list.Add(mapped);
				}
				_cachedFriends = list;
			}
			RebuildFriendDockRows();
		}
		finally
		{
			_friendLoadInFlight = false;
		}
	}

	private void RebuildFriendDockRows()
	{
		if (_friendListVBox == null) return;
		ClearContainer(_friendListVBox);
		_friendRowUis.Clear();

		var data = PlayerDataManager.Instance;
		if (data == null || !data.IsOnlineSession)
		{
			if (_friendHeaderLabel != null) _friendHeaderLabel.Text = "Bạn bè";
			AddFriendDockEmptyMessage("Cần kết nối trực tuyến để xem và mời bạn bè.");
			return;
		}

		var inRoomIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (_currentRoom?.Members != null)
		{
			foreach (var m in _currentRoom.Members)
			{
				if (!string.IsNullOrEmpty(m.Id)) inRoomIds.Add(m.Id);
			}
		}

		if (_cachedFriends.Count == 0)
		{
			if (_friendHeaderLabel != null) _friendHeaderLabel.Text = "Bạn bè (0)";
			AddFriendDockEmptyMessage(_friendLoadInFlight
				? "Đang tải danh sách bạn bè..."
				: "Chưa có bạn bè.\nKết bạn ở mục Chat để mời đấu nhanh!");
			return;
		}

		var sorted = new List<FriendMeta>(_cachedFriends);
		int Priority(FriendMeta f)
		{
			if (inRoomIds.Contains(f.Id)) return 1;
			if (f.IsOnline && !f.IsInMatch) return 0;
			if (f.IsOnline && f.IsInMatch) return 2;
			return 3;
		}
		sorted.Sort((a, b) =>
		{
			int cmp = Priority(a).CompareTo(Priority(b));
			return cmp != 0 ? cmp : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
		});

		int onlineCount = 0;
		double nowSec = Time.GetTicksMsec() / 1000.0;
		foreach (var f in sorted)
		{
			if (f.IsOnline) onlineCount++;
			bool alreadyInRoom = inRoomIds.Contains(f.Id);

			var rowPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
			rowPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = alreadyInRoom
					? new Color(0.06f, 0.22f, 0.24f, 0.90f)
					: (f.IsOnline ? new Color(0.03f, 0.15f, 0.21f, 0.90f) : new Color(0.02f, 0.10f, 0.14f, 0.68f)),
				BorderColor = alreadyInRoom
					? new Color(1f, 0.86f, 0.36f, 0.56f)
					: (f.IsOnline && !f.IsInMatch ? new Color(0.36f, 0.88f, 0.66f, 0.42f) : new Color(0.50f, 0.64f, 0.68f, 0.22f)),
				BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
				CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomRight = 14, CornerRadiusBottomLeft = 14,
				ContentMarginLeft = 12f, ContentMarginRight = 10f, ContentMarginTop = 9f, ContentMarginBottom = 9f
			});

			var row = new HBoxContainer();
			row.AddThemeConstantOverride("separation", 10);
			rowPanel.AddChild(row);

			// Mini avatar + chấm trạng thái online
			var avWrap = new Control
			{
				CustomMinimumSize = new Vector2(46f, 46f),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				MouseFilter = MouseFilterEnum.Stop,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			var avImg = new TextureRect
			{
				Texture = PlayerAvatarCatalog.GetTexture(f.AvatarStyleIndex),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
				Modulate = f.IsOnline ? Colors.White : new Color(0.70f, 0.74f, 0.78f, 0.78f),
				MouseFilter = MouseFilterEnum.Ignore
			};
			avImg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			avWrap.AddChild(avImg);

			Color dotColor = alreadyInRoom
				? new Color(1f, 0.86f, 0.36f, 1f)
				: (f.IsOnline
					? (f.IsInMatch ? new Color(1f, 0.70f, 0.28f, 1f) : new Color(0.34f, 0.96f, 0.60f, 1f))
					: new Color(0.54f, 0.62f, 0.66f, 0.92f));
			var dot = new Panel { MouseFilter = MouseFilterEnum.Ignore };
			dot.SetAnchorsPreset(LayoutPreset.BottomRight);
			dot.OffsetLeft = -14f; dot.OffsetTop = -14f; dot.OffsetRight = 2f; dot.OffsetBottom = 2f;
			dot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = dotColor,
				BorderColor = new Color(0.02f, 0.10f, 0.14f, 1f),
				BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
				CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomRight = 8, CornerRadiusBottomLeft = 8
			});
			avWrap.AddChild(dot);

			var capturedFriend = f;
			avWrap.GuiInput += @event =>
			{
				bool tap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
					|| (@event is InputEventScreenTouch st && st.Pressed);
				if (!tap) return;
				avWrap.AcceptEvent();
				PublicProfileModal.ShowForPlayer(this, capturedFriend.Id, capturedFriend.Name, capturedFriend.AvatarStyleIndex);
			};
			row.AddChild(avWrap);

			var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
			info.AddThemeConstantOverride("separation", 2);
			var nameLbl = MakeLabel(f.Name, 20, f.IsOnline ? Colors.White : new Color(0.76f, 0.82f, 0.84f, 0.82f), useDisplayFont: true);
			nameLbl.ClipText = true;
			nameLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
			info.AddChild(nameLbl);

			var statusLbl = MakeLabel("", 16, dotColor, useDisplayFont: false);
			statusLbl.ClipText = true;
			statusLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
			info.AddChild(statusLbl);

			string affTitle = f.AffinityLevel >= 2 ? "Tâm Giao" : f.AffinityLevel >= 1 ? "Song Hành" : "Bạn Mới";
			Color affColor = f.AffinityLevel >= 2
				? new Color(1f, 0.62f, 0.72f, 0.96f)
				: f.AffinityLevel >= 1
					? new Color(1f, 0.86f, 0.44f, 0.96f)
					: new Color(0.76f, 0.90f, 0.88f, 0.80f);
			var affLbl = MakeLabel($"Thân thiết: {affTitle} ({f.AffinityPoints})", 13, affColor, useDisplayFont: false);
			affLbl.ClipText = true;
			affLbl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
			info.AddChild(affLbl);
			row.AddChild(info);

			var invBtn = MakeGameButton("Mời", TexBtnGreen, new Vector2(114f, 46f), 20, new Color(0.05f, 0.22f, 0.08f, 0.94f));
			var norm = invBtn.GetThemeStylebox("normal");
			if (norm != null) invBtn.AddThemeStyleboxOverride("disabled", norm);
			invBtn.SizeFlagsVertical = SizeFlags.ShrinkCenter;
			invBtn.Pressed += () => OnFriendDockInvitePressed(capturedFriend, invBtn, statusLbl);
			row.AddChild(invBtn);

			_friendRowUis.Add((f, invBtn, statusLbl));
			ApplyFriendDockRowVisual(f, invBtn, statusLbl, alreadyInRoom, nowSec);
			_friendListVBox.AddChild(rowPanel);
		}

		if (_friendHeaderLabel != null)
		{
			_friendHeaderLabel.Text = $"Bạn bè ({onlineCount})";
		}
	}

	private void AddFriendDockEmptyMessage(string text)
	{
		if (_friendListVBox == null) return;
		var spacer = new Control { CustomMinimumSize = new Vector2(0f, 36f), MouseFilter = MouseFilterEnum.Ignore };
		_friendListVBox.AddChild(spacer);
		var lbl = MakeLabel(text, 20, new Color(0.76f, 0.88f, 0.88f, 0.82f), useDisplayFont: false);
		lbl.HorizontalAlignment = HorizontalAlignment.Center;
		lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_friendListVBox.AddChild(lbl);
	}

	private void ApplyFriendDockRowVisual(FriendMeta f, Button btn, Label statusLbl, bool alreadyInRoom, double nowSec)
	{
		if (f == null || btn == null || statusLbl == null) return;

		double rem = _inviteCooldownEnd.TryGetValue(f.Id, out double endSec) ? endSec - nowSec : 0.0;
		bool onCooldown = rem > 0.0;
		bool roomFull = _currentRoom != null && (_currentRoom.Members?.Count ?? 0) >= Math.Max(2, _currentRoom.MaxPlayers);

		if (alreadyInRoom)
		{
			statusLbl.Text = "Trong phòng";
			statusLbl.AddThemeColorOverride("font_color", new Color(1f, 0.88f, 0.44f, 0.96f));
			btn.Text = "Đã vào";
			btn.Disabled = true;
			btn.Modulate = new Color(0.76f, 0.84f, 0.80f, 0.72f);
			ApplyMiniDockButtonTex(btn, TexBtnTeal);
			return;
		}

		if (!f.IsOnline)
		{
			statusLbl.Text = "Ngoại tuyến";
			statusLbl.AddThemeColorOverride("font_color", new Color(0.60f, 0.70f, 0.74f, 0.78f));
			btn.Text = "Tắt";
			btn.Disabled = true;
			btn.Modulate = new Color(0.62f, 0.68f, 0.72f, 0.60f);
			ApplyMiniDockButtonTex(btn, TexBtnTeal);
			return;
		}

		if (f.IsInMatch)
		{
			statusLbl.Text = "Đang trong trận";
			statusLbl.AddThemeColorOverride("font_color", new Color(1f, 0.74f, 0.36f, 0.94f));
			btn.Text = "Bận";
			btn.Disabled = true;
			btn.Modulate = new Color(0.72f, 0.74f, 0.76f, 0.70f);
			ApplyMiniDockButtonTex(btn, TexBtnTeal);
			return;
		}

		if (onCooldown)
		{
			int sec = Mathf.Clamp((int)Math.Ceiling(rem), 1, (int)FriendInviteCooldownSeconds);
			statusLbl.Text = "Đã gửi lời mời";
			statusLbl.AddThemeColorOverride("font_color", new Color(1f, 0.88f, 0.44f, 0.94f));
			btn.Text = $"{sec}s";
			btn.Disabled = true;
			btn.Modulate = new Color(0.84f, 0.88f, 0.84f, 0.78f);
			ApplyMiniDockButtonTex(btn, TexBtnAmber);
			return;
		}

		statusLbl.Text = "Trực tuyến";
		statusLbl.AddThemeColorOverride("font_color", new Color(0.42f, 0.96f, 0.66f, 0.96f));
		btn.Text = "Mời";
		btn.Disabled = roomFull || IsSearchingAny;
		btn.Modulate = btn.Disabled ? new Color(0.70f, 0.76f, 0.78f, 0.70f) : Colors.White;
		ApplyMiniDockButtonTex(btn, TexBtnGreen);
	}

	private static void ApplyMiniDockButtonTex(Button btn, Texture2D tex)
	{
		if (btn == null || tex == null) return;
		var norm = MakeTextureBox(tex, 32, 14, 18, 6, 18, 6);
		var press = MakeTextureBox(tex, 32, 14, 18, 7, 18, 5, new Color(0.88f, 0.88f, 0.88f, 1f));
		btn.AddThemeStyleboxOverride("normal", norm);
		btn.AddThemeStyleboxOverride("hover", norm);
		btn.AddThemeStyleboxOverride("pressed", press);
		btn.AddThemeStyleboxOverride("disabled", norm);
	}

	private void OnFriendDockInvitePressed(FriendMeta friend, Button btn, Label statusLbl)
	{
		if (friend == null || MobileUiHelper.WasScrollDraggedRecently) return;
		if (IsSearchingAny)
		{
			MobileUiHelper.ShowCenterToast(this, SearchBlockMessage);
			return;
		}
		if (_currentRoom != null && (_currentRoom.Members?.Count ?? 0) >= Math.Max(2, _currentRoom.MaxPlayers))
		{
			MobileUiHelper.ShowCenterToast(this, "Phòng đã đủ người rồi!");
			return;
		}

		double nowSec = Time.GetTicksMsec() / 1000.0;
		if (_inviteCooldownEnd.TryGetValue(friend.Id, out double endSec) && endSec > nowSec) return;

		MobileUiHelper.HapticMedium();
		RealtimeMatchClient.Instance?.SendCustomInvite(friend.Id);
		_inviteCooldownEnd[friend.Id] = nowSec + FriendInviteCooldownSeconds;
		ApplyFriendDockRowVisual(friend, btn, statusLbl, alreadyInRoom: false, nowSec);
		MobileUiHelper.ShowCenterToast(this, $"Đã gửi lời mời tới {friend.Name}!");
	}

	private void TickFriendInviteCooldowns()
	{
		if (!IsRoomPageOpen || _inviteCooldownEnd.Count == 0) return;
		double nowSec = Time.GetTicksMsec() / 1000.0;
		int curSec = (int)nowSec;
		if (curSec == _lastCooldownTickSec) return;
		_lastCooldownTickSec = curSec;

		List<string> expired = null;
		foreach (var kv in _inviteCooldownEnd)
		{
			if (kv.Value <= nowSec)
			{
				expired ??= new List<string>();
				expired.Add(kv.Key);
			}
		}
		if (expired != null)
		{
			foreach (string id in expired) _inviteCooldownEnd.Remove(id);
		}

		var inRoomIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (_currentRoom?.Members != null)
		{
			foreach (var m in _currentRoom.Members)
			{
				if (!string.IsNullOrEmpty(m.Id)) inRoomIds.Add(m.Id);
			}
		}

		foreach (var (friend, btn, statusLbl) in _friendRowUis)
		{
			if (!IsInstanceValid(btn) || !IsInstanceValid(statusLbl)) continue;
			ApplyFriendDockRowVisual(friend, btn, statusLbl, inRoomIds.Contains(friend.Id), nowSec);
		}
	}

	private static string GetStartBlockReason(RealtimeCustomRoomDto room)
	{
		if (room == null) return "Không có phòng đang hoạt động!";
		bool isCustom = IsRoomCustom(room);
		int t1 = 0, t2 = 0;
		if (room.Members != null)
		{
			foreach (var m in room.Members)
			{
				if (m.Team == 1) t1++; else t2++;
				if (!m.IsHost && !m.IsReady)
				{
					string name = string.IsNullOrWhiteSpace(m.DisplayName) ? "Thành viên" : m.DisplayName;
					return $"{name} chưa bấm Sẵn sàng!";
				}
			}
		}
		if (isCustom && (t1 < 1 || t2 < 1))
		{
			return "Cần ít nhất 1 người ở mỗi đội để bắt đầu!";
		}
		return null;
	}

	private void ShakePrimaryButton()
	{
		AudioManager.Instance?.PlaySfx("error", -10f, 0f);
		if (_primaryBigBtn == null) return;
		float baseX = _primaryBigBtn.Position.X;
		var tw = _primaryBigBtn.CreateTween();
		tw.TweenProperty(_primaryBigBtn, "position:x", baseX - 9f, 0.04f);
		tw.TweenProperty(_primaryBigBtn, "position:x", baseX + 9f, 0.04f);
		tw.TweenProperty(_primaryBigBtn, "position:x", baseX - 5f, 0.04f);
		tw.TweenProperty(_primaryBigBtn, "position:x", baseX, 0.04f);
	}

	private void AddStageAtmosphere(Control stageBox, Color auraColor, float slotWidth, float stageHeight, float pedestalW, float pedestalH)
	{
		// Luồng sáng đứng mềm mại phía sau nhân vật giúp sân khấu có chiều sâu, không bị trống
		var beamGrad = new Gradient
		{
			Offsets = new[] { 0.0f, 0.55f, 1.0f },
			Colors = new[]
			{
				new Color(auraColor.R, auraColor.G, auraColor.B, 0.22f),
				new Color(auraColor.R, auraColor.G, auraColor.B, 0.08f),
				new Color(auraColor.R, auraColor.G, auraColor.B, 0.0f)
			}
		};
		var beamTex = new GradientTexture2D
		{
			Gradient = beamGrad,
			Fill = GradientTexture2D.FillEnum.Linear,
			FillFrom = new Vector2(0.5f, 1.0f),
			FillTo = new Vector2(0.5f, 0.0f),
			Width = 64,
			Height = 128
		};
		var beamRect = new TextureRect
		{
			Texture = beamTex,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Ignore
		};
		float beamHalfW = pedestalW * 0.40f;
		beamRect.SetAnchorsPreset(LayoutPreset.CenterBottom);
		beamRect.OffsetLeft = -beamHalfW;
		beamRect.OffsetRight = beamHalfW;
		beamRect.OffsetTop = -stageHeight * 0.88f;
		beamRect.OffsetBottom = -pedestalH * 0.36f;
		stageBox.AddChild(beamRect);

		// 4 đốm sáng nhỏ bay chậm quanh bệ trống đồng
		float[] xRatios = { -0.32f, -0.11f, 0.16f, 0.34f };
		float[] sizes = { 6f, 8f, 5f, 7f };
		float[] durations = { 2.6f, 3.1f, 2.3f, 2.9f };
		float[] delays = { 0.0f, 0.8f, 1.5f, 0.4f };

		for (int i = 0; i < xRatios.Length; i++)
		{
			float sz = sizes[i];
			var mote = new Panel { MouseFilter = MouseFilterEnum.Ignore };
			mote.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = i % 2 == 0
					? new Color(1.0f, 0.92f, 0.56f, 0.78f)
					: new Color(auraColor.R, auraColor.G, auraColor.B, 0.78f),
				CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomRight = 6, CornerRadiusBottomLeft = 6
			});
			float startX = slotWidth * 0.5f + pedestalW * xRatios[i] - sz * 0.5f;
			float startY = stageHeight - pedestalH * 0.65f;
			float endY = stageHeight - pedestalH * 0.65f - stageHeight * (0.42f + (i % 2) * 0.14f);
			mote.Position = new Vector2(startX, startY);
			mote.Size = new Vector2(sz, sz);
			mote.Modulate = new Color(1f, 1f, 1f, 0f);
			stageBox.AddChild(mote);

			float dur = durations[i];
			float delay = delays[i];
			var tw = mote.CreateTween().SetLoops();
			tw.TweenInterval(delay);
			tw.TweenCallback(Callable.From(() =>
			{
				if (!IsInstanceValid(mote)) return;
				mote.Position = new Vector2(startX, startY);
				mote.Modulate = new Color(1f, 1f, 1f, 0f);
			}));
			tw.TweenProperty(mote, "position:y", endY, dur).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
			tw.Parallel().TweenProperty(mote, "modulate:a", 0.85f, dur * 0.35f);
			tw.Chain().TweenProperty(mote, "modulate:a", 0f, dur * 0.30f);
			_slotTweens.Add(tw);
		}
	}

	private static bool IsRoomCustom(RealtimeCustomRoomDto room) =>
		room == null || string.IsNullOrWhiteSpace(room.PlayType) ||
		string.Equals(room.PlayType, "Custom", StringComparison.OrdinalIgnoreCase);

	private static PlayMatchType ParsePlayType(string raw)
	{
		if (string.Equals(raw, "Ranked", StringComparison.OrdinalIgnoreCase)) return PlayMatchType.Ranked;
		if (string.Equals(raw, "Normal", StringComparison.OrdinalIgnoreCase)) return PlayMatchType.Normal;
		if (string.Equals(raw, "Bot", StringComparison.OrdinalIgnoreCase)) return PlayMatchType.Bot;
		return PlayMatchType.Custom;
	}

	private static string GetPlayTypeLabel(PlayMatchType type) => type switch
	{
		PlayMatchType.Ranked => "Xếp hạng",
		PlayMatchType.Normal => "Đấu thường",
		PlayMatchType.Bot => "Đấu máy",
		_ => "Tùy chỉnh"
	};

	private static int ReadConfigInt(Dictionary<string, JsonElement> map, string key, int fallback)
	{
		if (map == null || !map.TryGetValue(key, out var el)) return fallback;
		if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v)) return v;
		return fallback;
	}

	private static bool ReadConfigBool(Dictionary<string, JsonElement> map, string key, bool fallback)
	{
		if (map == null || !map.TryGetValue(key, out var el)) return fallback;
		if (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False) return el.GetBoolean();
		return fallback;
	}

	private static HBoxContainer CreateSettingRow(VBoxContainer parent, string labelText)
	{
		var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		row.AddThemeConstantOverride("separation", 14);
		parent.AddChild(row);

		var lbl = MakeLabel(labelText, 24, new Color(1f, 0.94f, 0.72f, 1f), useDisplayFont: true);
		lbl.CustomMinimumSize = new Vector2(268f, 0f);
		lbl.VerticalAlignment = VerticalAlignment.Center;
		row.AddChild(lbl);

		var optionsRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		optionsRow.AddThemeConstantOverride("separation", 12);
		row.AddChild(optionsRow);
		return optionsRow;
	}

	private static Button MakeOptionBtn(string text, float minWidth, Action onPressed)
	{
		var btn = MakeGameButton(text, TexBtnTeal, new Vector2(minWidth, 60f), 23, new Color(0.04f, 0.16f, 0.22f, 0.94f));
		btn.Pressed += () =>
		{
			MobileUiHelper.HapticLight();
			onPressed?.Invoke();
		};
		return btn;
	}

	private static PanelContainer CreateRoleStatusPill(string text, Color textColor, Color bgColor, Color borderColor)
	{
		var pill = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
		pill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = bgColor,
			BorderColor = borderColor,
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14, CornerRadiusTopRight = 14, CornerRadiusBottomRight = 14, CornerRadiusBottomLeft = 14,
			ContentMarginLeft = 18f, ContentMarginRight = 18f, ContentMarginTop = 5f, ContentMarginBottom = 5f
		});
		pill.AddChild(MakeLabel(text, 21, textColor, useDisplayFont: true));
		return pill;
	}

	private static Button MakeCloseButton()
	{
		var closeBtn = new Button
		{
			Name = "CloseBtn",
			CustomMinimumSize = new Vector2(72f, 72f),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		closeBtn.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
		closeBtn.OffsetLeft = -82f;
		closeBtn.OffsetTop = 26f;
		closeBtn.OffsetRight = -10f;
		closeBtn.OffsetBottom = 98f;
		var closeNorm = MakeTextureBox(TexCloseNormal, 0, 0, 0, 0, 0, 0);
		var closePress = MakeTextureBox(TexClosePressed ?? TexCloseNormal, 0, 0, 0, 0, 0, 0);
		closeBtn.AddThemeStyleboxOverride("normal", closeNorm);
		closeBtn.AddThemeStyleboxOverride("hover", closeNorm);
		closeBtn.AddThemeStyleboxOverride("pressed", closePress);
		closeBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		UIButtonHelper.AttachBounceEffect(closeBtn, pressedScale: 0.92f);
		return closeBtn;
	}

	private Label CreateTeamHeaderBadge(VBoxContainer parent, string text, Color textColor, Color bgColor)
	{
		var pill = new PanelContainer
		{
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		pill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = bgColor,
			BorderColor = new Color(textColor.R, textColor.G, textColor.B, 0.78f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 16, CornerRadiusTopRight = 16, CornerRadiusBottomRight = 16, CornerRadiusBottomLeft = 16,
			ContentMarginLeft = 34f, ContentMarginRight = 34f, ContentMarginTop = 8f, ContentMarginBottom = 8f
		});
		var lbl = MakeLabel(text, 29, textColor, useDisplayFont: true);
		lbl.HorizontalAlignment = HorizontalAlignment.Center;
		pill.AddChild(lbl);
		parent.AddChild(pill);
		return lbl;
	}

	private static string ExtractDigits(string raw, int maxLen = 6)
	{
		if (string.IsNullOrEmpty(raw)) return string.Empty;
		var chars = new char[Mathf.Min(raw.Length, maxLen)];
		int len = 0;
		for (int i = 0; i < raw.Length && len < maxLen; i++)
		{
			if (char.IsDigit(raw[i]))
			{
				chars[len++] = raw[i];
			}
		}
		return new string(chars, 0, len);
	}

	private static CharacterProfile FindCharacterProfileById(int charId)
	{
		var data = PlayerDataManager.Instance;
		if (data?.Characters == null) return null;
		foreach (var c in data.Characters)
		{
			if (c != null && c.Id == charId) return c;
		}
		return data.GetCharacter(charId);
	}

	private void ClearSlotTweens()
	{
		foreach (var tw in _slotTweens)
		{
			if (tw != null && tw.IsValid()) tw.Kill();
		}
		_slotTweens.Clear();
	}

	private static void ClearContainer(Node container)
	{
		if (container == null) return;
		for (int i = container.GetChildCount() - 1; i >= 0; i--)
		{
			var ch = container.GetChild(i);
			container.RemoveChild(ch);
			ch.QueueFree();
		}
	}

	private static Label MakeLabel(string text, int fontSize, Color color, bool useDisplayFont)
	{
		var lbl = new Label
		{
			Text = text,
			MouseFilter = MouseFilterEnum.Ignore
		};
		var font = useDisplayFont ? DisplayFont : BodyFont;
		if (font != null) lbl.AddThemeFontOverride("font", font);
		lbl.AddThemeFontSizeOverride("font_size", fontSize);
		lbl.AddThemeColorOverride("font_color", color);
		lbl.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.08f, 0.11f, 0.88f));
		lbl.AddThemeConstantOverride("outline_size", 3);
		return lbl;
	}

	private static Button MakeGameButton(string text, Texture2D tex, Vector2 minSize, int fontSize, Color outlineColor)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = minSize,
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (DisplayFont != null) btn.AddThemeFontOverride("font", DisplayFont);
		btn.AddThemeFontSizeOverride("font_size", fontSize);
		btn.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.94f, 1f));
		btn.AddThemeColorOverride("font_outline_color", outlineColor);
		btn.AddThemeConstantOverride("outline_size", 4);
		var normal = MakeTextureBox(tex, 36, 14, 30, 8, 30, 8);
		var pressed = MakeTextureBox(tex, 36, 14, 30, 9, 30, 7, new Color(0.88f, 0.88f, 0.88f, 1f));
		btn.AddThemeStyleboxOverride("normal", normal);
		btn.AddThemeStyleboxOverride("hover", normal);
		btn.AddThemeStyleboxOverride("pressed", pressed);
		btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		UIButtonHelper.AttachBounceEffect(btn, pressedScale: 0.95f);
		return btn;
	}

	private static Button MakeIconGameButton(string text, Texture2D iconTex, Texture2D bgTex, Vector2 minSize, int fontSize, Color outlineColor)
	{
		var btn = MakeGameButton(string.Empty, bgTex, minSize, fontSize, outlineColor);
		var row = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		row.AddThemeConstantOverride("separation", 8);
		btn.AddChild(row);

		if (iconTex != null)
		{
			var iconRect = new TextureRect
			{
				Texture = iconTex,
				CustomMinimumSize = new Vector2(26f, 26f),
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore
			};
			row.AddChild(iconRect);
		}

		var lbl = MakeLabel(text, fontSize, new Color(1f, 0.99f, 0.94f, 1f), useDisplayFont: true);
		lbl.VerticalAlignment = VerticalAlignment.Center;
		lbl.AddThemeColorOverride("font_outline_color", outlineColor);
		lbl.AddThemeConstantOverride("outline_size", 4);
		row.AddChild(lbl);
		return btn;
	}

	private static StyleBox MakeTextureBox(Texture2D tex, float texMarginX, float texMarginY, float padLeft, float padTop, float padRight, float padBottom, Color? modulate = null)
	{
		if (tex == null)
		{
			return MobileUiHelper.CreateSoftFrostedStyle(new Color(0.06f, 0.22f, 0.27f, 0.96f), padH: padLeft, padV: padTop, radius: 14);
		}
		var st = new StyleBoxTexture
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
		if (modulate.HasValue) st.ModulateColor = modulate.Value;
		return st;
	}
}
