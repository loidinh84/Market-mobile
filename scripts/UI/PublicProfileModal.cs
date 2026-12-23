using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Modal xem hồ sơ công khai của người chơi khác (mở từ Chat Thế Giới, Bạn bè, Tìm kiếm, BXH, Tổng kết trận).
/// Tuân thủ đầy đủ cài đặt quyền riêng tư của đối phương với thông điệp ngắn gọn:
/// "Hồ sơ đang ẩn", "Đã ẩn xếp hạng", "Đã ẩn nhân vật", "Đã ẩn lịch sử đấu", "Đã tắt kết bạn".
/// </summary>
public partial class PublicProfileModal : Control
{
	private const string HostLayerName = "PublicProfileModalHostLayer";

	private static Font DisplayFont => MobileUiHelper.DisplayFont;
	private static Font BodyFont => MobileUiHelper.BodyFont;

	private static readonly Texture2D TexModalFrame = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/panel_modal_avatar_frame.png");
	private static readonly Texture2D TexTitleBanner = GD.Load<Texture2D>("res://assets/sprites/ui/avarta_modal_profile/modal_ui/banner_modal_title.png");
	private static readonly Texture2D TexCloseNormal = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_normal.png");
	private static readonly Texture2D TexClosePressed = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_close_pressed.png");
	private static readonly Texture2D TexTabActive = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_modal_tab_active.png");
	private static readonly Texture2D TexTabInactive = GD.Load<Texture2D>("res://assets/sprites/ui/buttons/btn_modal_tab_inactive.png");
	private static readonly Texture2D TexBtnGreen = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_open_gift.png");
	private static readonly Texture2D TexBtnTeal = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_teal.png");
	private static readonly Texture2D TexBtnRed = GD.Load<Texture2D>("res://assets/sprites/ui/inventory_ui/tabs_buttons/btn_badge_red.png");
	private static readonly Texture2D TexAvatarGoldFrame = GD.Load<Texture2D>("res://assets/sprites/ui/victory_lose/summary/controls/frame_avatar_gold.png");
	private static readonly Texture2D TexLockIcon = GD.Load<Texture2D>("res://assets/sprites/ui/character_ui/icons/icon_slot_lock.png");

	private Control _dialogFrame;
	private Tween _modalTween;

	// Header widgets
	private TextureRect _avatarImg;
	private TextureRect _avatarFrameOverlay;
	private Panel _onlineDot;
	private Label _nameLabel;
	private Control _statusPillWrap;
	private Label _statusPillLabel;
	private Label _idAndLevelLabel;
	private Button _copyIdBtn;
	private HBoxContainer _headerActionRow;

	// Body state containers
	private Control _loadingWrap;
	private Label _loadingLabel;
	private Control _hiddenProfileWrap;
	private TextureRect _hiddenLockIcon;
	private Label _hiddenProfileLabel;
	private Label _hiddenSubLabel;
	private Button _retryBtn;
	private Control _publicContentWrap;
	private readonly Button[] _bodyTabBtns = new Button[2];
	private Control _overviewTabWrap;
	private Control _historyTabWrap;
	private VBoxContainer _rankSectionBody;
	private Control _charactersSectionBody;
	private Label _charactersCountLabel;
	private VBoxContainer _historyListVBox;

	private StyleBoxTexture _tabActiveStyle;
	private StyleBoxTexture _tabInactiveStyle;
	private StyleBoxTexture _btnGreenStyle;
	private StyleBoxTexture _btnTealStyle;
	private StyleBoxTexture _btnRedStyle;

	private PublicProfileDataDto _currentDto;
	private string _currentPlayerCode = string.Empty;
	private string _lastTargetIdOrCode = string.Empty;
	private string _lastFallbackName = string.Empty;
	private int _lastFallbackAvatar = 0;
	private Action<string> _onChatWithFriend;
	private int _activeTab = 0;
	private bool _isFriendActionBusy = false;

	/// <summary>
	/// Mở popup hồ sơ công khai cho người chơi theo UUID hoặc mã 6 số.
	/// </summary>
	public static PublicProfileModal ShowForPlayer(
		Node contextNode,
		string targetIdOrCode,
		string fallbackName = null,
		int fallbackAvatarStyleIndex = 0,
		Action<string> onChatWithFriend = null)
	{
		if (contextNode == null || !IsInstanceValid(contextNode)) return null;
		string cleanTarget = (targetIdOrCode ?? string.Empty).Trim();
		if (string.IsNullOrWhiteSpace(cleanTarget)) return null;

		var root = contextNode.GetTree()?.Root;
		if (root == null) return null;

		var hostLayer = root.GetNodeOrNull<CanvasLayer>(HostLayerName);
		if (hostLayer == null || !IsInstanceValid(hostLayer))
		{
			hostLayer = new CanvasLayer
			{
				Name = HostLayerName,
				Layer = 122
			};
			root.AddChild(hostLayer);
		}

		var modal = hostLayer.GetNodeOrNull<PublicProfileModal>("PublicProfileModal");
		if (modal == null || !IsInstanceValid(modal))
		{
			modal = new PublicProfileModal { Name = "PublicProfileModal" };
			hostLayer.AddChild(modal);
		}

		modal.OpenForTarget(cleanTarget, fallbackName, fallbackAvatarStyleIndex, onChatWithFriend);
		return modal;
	}

	public override void _Ready()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		GrowHorizontal = GrowDirection.Both;
		GrowVertical = GrowDirection.Both;
		MouseFilter = MouseFilterEnum.Stop;
		Visible = false;

		BuildStyles();
		BuildLayout();
	}

	public override void _ExitTree()
	{
		_modalTween?.Kill();
	}

	public override void _Notification(int what)
	{
		if (what == (int)NotificationWMGoBackRequest && Visible && MobileUiHelper.TryConsumeBackRequest())
		{
			CloseModal();
		}
	}

	private void OpenForTarget(string targetIdOrCode, string fallbackName, int fallbackAvatarStyleIndex, Action<string> onChatWithFriend)
	{
		_onChatWithFriend = onChatWithFriend;
		_lastTargetIdOrCode = targetIdOrCode;
		_lastFallbackName = fallbackName;
		_lastFallbackAvatar = fallbackAvatarStyleIndex;
		_currentDto = null;
		_currentPlayerCode = string.Empty;
		_isFriendActionBusy = false;
		_activeTab = 0;

		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		OffsetLeft = 0f;
		OffsetTop = 0f;
		OffsetRight = 0f;
		OffsetBottom = 0f;

		// Hiển thị skeleton header trước khi tải xong
		if (_avatarImg != null)
		{
			_avatarImg.Texture = PlayerAvatarCatalog.GetTexture(PlayerAvatarCatalog.ClampIndex(fallbackAvatarStyleIndex));
		}
		ApplyHeaderAvatarFrame(0);
		if (_onlineDot != null) _onlineDot.Visible = false;
		if (_nameLabel != null)
		{
			_nameLabel.Text = string.IsNullOrWhiteSpace(fallbackName) ? "Tiểu Thương" : fallbackName.Trim();
		}
		if (_statusPillWrap != null) _statusPillWrap.Visible = false;
		if (_idAndLevelLabel != null)
		{
			_idAndLevelLabel.Text = "Đang tải...";
			_idAndLevelLabel.Visible = true;
		}
		if (_copyIdBtn != null) _copyIdBtn.Visible = false;
		ClearChildren(_headerActionRow);

		ShowLoadingState("Đang tải hồ sơ người chơi...");

		Visible = true;
		MoveToFront();
		PlayOpenAnimation();

		_ = LoadProfileAsync(targetIdOrCode, fallbackName, fallbackAvatarStyleIndex);
	}

	private void PlayOpenAnimation()
	{
		if (_dialogFrame == null) return;
		_modalTween?.Kill();
		Vector2 pivot = _dialogFrame.Size.X > 100f ? _dialogFrame.Size : _dialogFrame.CustomMinimumSize;
		_dialogFrame.PivotOffset = pivot * 0.5f;
		_dialogFrame.Scale = new Vector2(0.92f, 0.92f);
		Modulate = new Color(1f, 1f, 1f, 0f);
		_modalTween = CreateTween().SetParallel(true);
		_modalTween.TweenProperty(this, "modulate:a", 1f, 0.16f);
		_modalTween.TweenProperty(_dialogFrame, "scale", Vector2.One, 0.22f)
			.SetTrans(Tween.TransitionType.Back)
			.SetEase(Tween.EaseType.Out);
	}

	public void CloseModal()
	{
		if (!Visible) return;
		_modalTween?.Kill();
		_modalTween = CreateTween().SetParallel(true);
		_modalTween.TweenProperty(this, "modulate:a", 0f, 0.14f);
		if (_dialogFrame != null)
		{
			_modalTween.TweenProperty(_dialogFrame, "scale", new Vector2(0.94f, 0.94f), 0.14f);
		}
		_modalTween.Chain().TweenCallback(Callable.From(() => Visible = false));
	}

	private async Task LoadProfileAsync(string targetIdOrCode, string fallbackName, int fallbackAvatarStyleIndex)
	{
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		bool isOnline = (data?.IsOnlineSession ?? false) && api != null;

		if (!isOnline)
		{
			// Chế độ offline: dựng bản xem trước cục bộ cho bạn bè mẫu hoặc chính mình
			var offlineDto = BuildOfflineFallbackDto(data, targetIdOrCode, fallbackName, fallbackAvatarStyleIndex);
			if (offlineDto != null)
			{
				ApplyProfileDto(offlineDto);
			}
			else
			{
				if (_statusPillWrap != null) _statusPillWrap.Visible = false;
				if (_idAndLevelLabel != null) _idAndLevelLabel.Visible = false;
				ShowStateCard(
					title: "Cần kết nối trực tuyến",
					subtitle: null,
					showLockIcon: true,
					showRetry: false);
			}
			return;
		}

		var res = await api.GetPublicProfileAsync(targetIdOrCode);
		if (!IsInstanceValid(this) || !IsInsideTree() || !Visible) return;

		if (!res.Success || res.Data == null)
		{
			if (_statusPillWrap != null) _statusPillWrap.Visible = false;
			if (_onlineDot != null) _onlineDot.Visible = false;
			if (_idAndLevelLabel != null) _idAndLevelLabel.Visible = false;
			if (_copyIdBtn != null) _copyIdBtn.Visible = false;
			ClearChildren(_headerActionRow);

			string rawMsg = res.Message ?? string.Empty;
			bool isRouteMissing = res.StatusCode == 404
				&& (rawMsg.Contains("đường dẫn", StringComparison.OrdinalIgnoreCase)
					|| rawMsg.Contains("chưa khả dụng", StringComparison.OrdinalIgnoreCase));
			if (isRouteMissing)
			{
				ShowStateCard(
					title: "Chưa thể tải hồ sơ",
					subtitle: null,
					showLockIcon: false,
					showRetry: true);
			}
			else if (res.IsNetworkError || res.StatusCode == 0 || res.StatusCode >= 500)
			{
				ShowStateCard(
					title: "Mất kết nối máy chủ",
					subtitle: null,
					showLockIcon: false,
					showRetry: true);
			}
			else
			{
				ShowStateCard(
					title: "Không tìm thấy hồ sơ",
					subtitle: null,
					showLockIcon: true,
					showRetry: false);
			}
			return;
		}

		ApplyProfileDto(res.Data);
	}

	private static PublicProfileDataDto BuildOfflineFallbackDto(PlayerDataManager data, string targetIdOrCode, string fallbackName, int fallbackAvatar)
	{
		var sample = GameCatalog.SampleFriends
			.Concat(GameCatalog.SampleFriendRequests)
			.Concat(GameCatalog.SearchablePlayers)
			.FirstOrDefault(f =>
				string.Equals(f.Id, targetIdOrCode, StringComparison.OrdinalIgnoreCase) ||
				string.Equals(f.PlayerCode, targetIdOrCode, StringComparison.OrdinalIgnoreCase));

		if (sample != null)
		{
			return new PublicProfileDataDto
			{
				Id = sample.Id,
				PlayerCode = sample.DisplayCode,
				DisplayName = sample.Name,
				AvatarStyleIndex = sample.AvatarStyleIndex,
				AvatarFrameIndex = sample.AvatarStyleIndex % PlayerAvatarFrameCatalog.UnlockedCount,
				Level = Math.Max(1, sample.Level),
				IsOnline = sample.IsOnline,
				IsInMatch = sample.IsInMatch,
				IsSelf = false,
				Relationship = GameCatalog.SampleFriends.Any(f => f.Id == sample.Id) ? "friend" : "none",
				Privacy = new PublicProfilePrivacyStateDto
				{
					IsProfileHidden = false,
					IsRankHidden = false,
					IsCharactersHidden = false,
					IsHistoryHidden = true,
					AllowFriendRequests = true
				},
				Rank = new PublicProfileRankDto
				{
					RankTier = Mathf.Clamp(sample.RankTier, 0, 6),
					RankPoints = 800 + sample.RankTier * 350,
					HighestRankTier = Mathf.Clamp(sample.RankTier, 0, 6),
					TotalMatches = 24,
					TotalWins = 15,
					WinRate = 63
				},
				SelectedCharacterId = 0,
				Characters = new List<PublicProfileCharacterDto>
				{
					new() { CharacterId = 0 },
					new() { CharacterId = 1 }
				},
				RecentMatches = new List<PublicProfileRecentMatchDto>()
			};
		}

		if (data != null && (string.Equals(targetIdOrCode, data.PlayerId, StringComparison.OrdinalIgnoreCase) || string.Equals(targetIdOrCode, data.ServerUserId, StringComparison.OrdinalIgnoreCase)))
		{
			var ownedChars = (data.Characters ?? Array.Empty<CharacterProfile>())
				.Where(c => c.IsUnlocked)
				.Select(c => new PublicProfileCharacterDto
				{
					CharacterId = c.Id,
					DamageLevel = c.DamageLevel,
					HealthLevel = c.HealthLevel,
					DefenseLevel = c.DefenseLevel
				})
				.ToList();

			return new PublicProfileDataDto
			{
				Id = data.PlayerId,
				PlayerCode = data.PlayerId,
				DisplayName = data.PlayerName,
				AvatarStyleIndex = data.AvatarStyleIndex,
				AvatarFrameIndex = data.AvatarFrameIndex,
				Level = data.PlayerLevel,
				IsOnline = true,
				IsSelf = true,
				Relationship = "self",
				Privacy = new PublicProfilePrivacyStateDto
				{
					IsProfileHidden = false,
					IsRankHidden = false,
					IsCharactersHidden = false,
					IsHistoryHidden = false,
					AllowFriendRequests = data.PrivacyAllowFriendRequests
				},
				Rank = new PublicProfileRankDto
				{
					RankTier = data.CurrentSeasonRankIndex,
					RankPoints = data.CurrentRankPoints,
					HighestRankTier = data.HighestRankIndex,
					TotalMatches = data.TotalMatches,
					TotalWins = data.TotalWins,
					WinRate = Mathf.RoundToInt(data.WinRatePercent)
				},
				SelectedCharacterId = data.ActiveCharacter?.Id ?? 0,
				Characters = ownedChars,
				RecentMatches = new List<PublicProfileRecentMatchDto>()
			};
		}

		if (!string.IsNullOrWhiteSpace(fallbackName))
		{
			return new PublicProfileDataDto
			{
				Id = targetIdOrCode,
				PlayerCode = targetIdOrCode.Length <= 8 ? targetIdOrCode : "OFFLINE",
				DisplayName = fallbackName,
				AvatarStyleIndex = fallbackAvatar,
				Level = 1,
				IsOnline = false,
				IsSelf = false,
				Relationship = "none",
				Privacy = new PublicProfilePrivacyStateDto { IsProfileHidden = true }
			};
		}

		return null;
	}

	private void ApplyProfileDto(PublicProfileDataDto dto)
	{
		_currentDto = dto;
		_currentPlayerCode = !string.IsNullOrWhiteSpace(dto.PlayerCode) ? dto.PlayerCode.Trim() : dto.Id;

		if (_avatarImg != null)
		{
			_avatarImg.Texture = PlayerAvatarCatalog.GetTexture(PlayerAvatarCatalog.ClampIndex(dto.AvatarStyleIndex));
		}
		ApplyHeaderAvatarFrame(dto.AvatarFrameIndex);
		if (_onlineDot != null)
		{
			_onlineDot.Visible = true;
			Color dotCol = !dto.IsOnline
				? new Color(0.56f, 0.60f, 0.64f, 1f)
				: (dto.IsInMatch ? new Color(1f, 0.72f, 0.18f, 1f) : new Color(0.24f, 0.90f, 0.44f, 1f));
			_onlineDot.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = dotCol,
				BorderColor = new Color(0.05f, 0.14f, 0.18f, 1f),
				BorderWidthLeft = 3,
				BorderWidthTop = 3,
				BorderWidthRight = 3,
				BorderWidthBottom = 3,
				CornerRadiusTopLeft = 11,
				CornerRadiusTopRight = 11,
				CornerRadiusBottomRight = 11,
				CornerRadiusBottomLeft = 11
			});
		}
		if (_nameLabel != null)
		{
			_nameLabel.Text = string.IsNullOrWhiteSpace(dto.DisplayName) ? "Tiểu Thương" : dto.DisplayName.Trim();
		}
		if (_statusPillWrap != null) _statusPillWrap.Visible = true;
		if (_statusPillLabel != null)
		{
			if (dto.IsSelf)
			{
				_statusPillLabel.Text = "Bạn";
				_statusPillLabel.AddThemeColorOverride("font_color", new Color(1f, 0.90f, 0.48f, 1f));
			}
			else if (!dto.IsOnline)
			{
				_statusPillLabel.Text = "Ngoại tuyến";
				_statusPillLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.82f, 0.84f, 0.86f));
			}
			else if (dto.IsInMatch)
			{
				_statusPillLabel.Text = "Đang đấu";
				_statusPillLabel.AddThemeColorOverride("font_color", new Color(1f, 0.82f, 0.36f, 1f));
			}
			else
			{
				_statusPillLabel.Text = "Trực tuyến";
				_statusPillLabel.AddThemeColorOverride("font_color", new Color(0.50f, 0.98f, 0.72f, 1f));
			}
		}
		if (_idAndLevelLabel != null)
		{
			_idAndLevelLabel.Visible = true;
			_idAndLevelLabel.Text = $"ID: #{_currentPlayerCode}  ·  Cấp {Mathf.Max(1, dto.Level)}";
		}
		if (_copyIdBtn != null)
		{
			_copyIdBtn.Visible = !string.IsNullOrWhiteSpace(_currentPlayerCode);
			_copyIdBtn.Text = "Sao chép";
		}

		RebuildHeaderActions(dto);

		bool isHidden = dto.Privacy?.IsProfileHidden ?? false;
		if (isHidden)
		{
			ShowStateCard(
				title: "Hồ sơ đang ẩn",
				subtitle: null,
				showLockIcon: true,
				showRetry: false);
			return;
		}

		if (_loadingWrap != null) _loadingWrap.Visible = false;
		if (_hiddenProfileWrap != null) _hiddenProfileWrap.Visible = false;
		if (_publicContentWrap != null) _publicContentWrap.Visible = true;

		RebuildRankSection(dto);
		RebuildCharactersSection(dto);
		RebuildHistorySection(dto);
		SelectBodyTab(0);
	}

	private void RebuildHeaderActions(PublicProfileDataDto dto)
	{
		if (_headerActionRow == null) return;
		ClearChildren(_headerActionRow);
		if (dto == null || dto.IsSelf) return;

		string rel = (dto.Relationship ?? "none").Trim().ToLowerInvariant();
		if (rel == "blocked")
		{
			_headerActionRow.AddChild(CreateMutedStatusChip("Đã chặn"));
			return;
		}

		if (rel == "friend" || rel == "accepted")
		{
			string affTitle = dto.AffinityLevel >= 2 ? "Tâm Giao" : dto.AffinityLevel >= 1 ? "Song Hành" : "Bạn Mới";
			var affChip = CreateMutedStatusChip($"Thân thiết: {affTitle} ({dto.AffinityPoints})");
			_headerActionRow.AddChild(affChip);

			if (_onChatWithFriend != null)
			{
				var chatBtn = CreateActionButton("Nhắn tin", _btnGreenStyle, 186f);
				chatBtn.Pressed += () =>
				{
					string targetId = dto.Id;
					CloseModal();
					_onChatWithFriend?.Invoke(targetId);
				};
				_headerActionRow.AddChild(chatBtn);
			}
			return;
		}

		if (rel == "pending_sent")
		{
			var sentBtn = CreateActionButton("Đã gửi lời mời", _btnTealStyle, 224f);
			sentBtn.Disabled = true;
			sentBtn.Modulate = new Color(0.84f, 0.88f, 0.90f, 0.80f);
			_headerActionRow.AddChild(sentBtn);
			return;
		}

		if (rel == "pending_received")
		{
			var acceptBtn = CreateActionButton("Đồng ý kết bạn", _btnGreenStyle, 232f);
			acceptBtn.Pressed += () => _ = RespondIncomingFriendRequestAsync(dto);
			_headerActionRow.AddChild(acceptBtn);
			return;
		}

		bool canAdd = dto.Privacy?.AllowFriendRequests ?? true;
		if (!canAdd)
		{
			_headerActionRow.AddChild(CreateMutedStatusChip("Đã tắt kết bạn"));
			return;
		}

		var addBtn = CreateActionButton("Kết bạn", _btnGreenStyle, 186f);
		addBtn.Pressed += () => _ = SendFriendRequestFromProfileAsync(dto, addBtn);
		_headerActionRow.AddChild(addBtn);
	}

	private async Task SendFriendRequestFromProfileAsync(PublicProfileDataDto dto, Button btn)
	{
		if (_isFriendActionBusy || dto == null) return;
		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		if (api == null || !(PlayerDataManager.Instance?.IsOnlineSession ?? false))
		{
			return;
		}

		_isFriendActionBusy = true;
		if (IsInstanceValid(btn))
		{
			btn.Disabled = true;
			btn.Text = "Đang gửi...";
		}

		try
		{
			var res = await api.SendFriendRequestAsync(dto.Id);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (res.Success)
			{
				dto.Relationship = res.Data?.AutoAccepted == true ? "friend" : "pending_sent";
				RebuildHeaderActions(dto);
			}
			else
			{
				if (IsInstanceValid(btn))
				{
					btn.Disabled = false;
					btn.Text = res.StatusCode == 403 ? "Đã tắt kết bạn" : "Kết bạn";
					if (res.StatusCode == 403) btn.Disabled = true;
				}
			}
		}
		finally
		{
			_isFriendActionBusy = false;
		}
	}

	private async Task RespondIncomingFriendRequestAsync(PublicProfileDataDto dto)
	{
		if (_isFriendActionBusy || dto == null) return;
		var api = ApiClient.Instance ?? GetNodeOrNull<ApiClient>("/root/ApiClient");
		if (api == null) return;

		_isFriendActionBusy = true;
		try
		{
			var res = await api.RespondFriendRequestAsync(dto.Id, accept: true);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			if (res.Success)
			{
				dto.Relationship = "friend";
				RebuildHeaderActions(dto);
			}
		}
		finally
		{
			_isFriendActionBusy = false;
		}
	}

	private void RebuildRankSection(PublicProfileDataDto dto)
	{
		if (_rankSectionBody == null) return;
		ClearChildren(_rankSectionBody);

		bool hidden = (dto.Privacy?.IsRankHidden ?? false) || dto.Rank == null;
		if (hidden)
		{
			_rankSectionBody.AddChild(BuildInlineLockedNotice("Đã ẩn xếp hạng"));
			return;
		}

		var rank = dto.Rank;
		int tierIdx = Mathf.Clamp(rank.RankTier, 0, ProfileModal.RankTiers.Length - 1);
		int bestIdx = Mathf.Clamp(rank.HighestRankTier, 0, ProfileModal.RankTiers.Length - 1);
		var tierInfo = ProfileModal.RankTiers[tierIdx];
		var bestInfo = ProfileModal.RankTiers[bestIdx];

		var row = new HBoxContainer();
		row.AddThemeConstantOverride("separation", 24);
		_rankSectionBody.AddChild(row);

		// Rank icon + tên hạng
		var rankLeft = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		rankLeft.AddThemeConstantOverride("separation", 16);
		row.AddChild(rankLeft);

		var rankTex = GD.Load<Texture2D>(tierInfo.TexturePath);
		if (rankTex != null)
		{
			rankLeft.AddChild(new TextureRect
			{
				Texture = rankTex,
				CustomMinimumSize = new Vector2(88, 88),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				SizeFlagsVertical = SizeFlags.ShrinkCenter,
				MouseFilter = MouseFilterEnum.Ignore
			});
		}

		var rankCol = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		rankCol.AddThemeConstantOverride("separation", 4);
		rankLeft.AddChild(rankCol);

		var tierLbl = new Label { Text = tierInfo.Name };
		if (DisplayFont != null) tierLbl.AddThemeFontOverride("font", DisplayFont);
		tierLbl.AddThemeFontSizeOverride("font_size", 34);
		tierLbl.AddThemeColorOverride("font_color", tierInfo.AccentColor);
		tierLbl.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.12f, 0.16f, 0.92f));
		tierLbl.AddThemeConstantOverride("outline_size", 4);
		rankCol.AddChild(tierLbl);

		var ptsLbl = new Label { Text = $"{rank.RankPoints:N0} điểm  ·  Cao nhất: {bestInfo.Name}" };
		if (BodyFont != null) ptsLbl.AddThemeFontOverride("font", BodyFont);
		ptsLbl.AddThemeFontSizeOverride("font_size", 24);
		ptsLbl.AddThemeColorOverride("font_color", new Color(0.84f, 0.92f, 0.92f, 0.92f));
		rankCol.AddChild(ptsLbl);

		// 3 ô chỉ số gọn gàng: Trận / Thắng / Tỉ lệ
		row.AddChild(BuildMiniStatTile("Tổng trận", rank.TotalMatches.ToString("N0"), new Color(0.95f, 0.96f, 0.92f, 1f)));
		row.AddChild(BuildMiniStatTile("Thắng", rank.TotalWins.ToString("N0"), new Color(0.52f, 0.96f, 0.68f, 1f)));
		row.AddChild(BuildMiniStatTile("Tỉ lệ thắng", $"{rank.WinRate}%", new Color(1f, 0.88f, 0.42f, 1f)));
	}

	private Control BuildMiniStatTile(string caption, string value, Color valueColor)
	{
		var box = new PanelContainer
		{
			CustomMinimumSize = new Vector2(154, 88),
			SizeFlagsVertical = SizeFlags.ShrinkCenter
		};
		box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.15f, 0.20f, 0.88f),
			BorderColor = new Color(0.84f, 0.72f, 0.38f, 0.36f),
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
			ContentMarginTop = 8,
			ContentMarginBottom = 8
		});
		var vb = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		vb.AddThemeConstantOverride("separation", 2);
		box.AddChild(vb);

		var valLbl = new Label { Text = value, HorizontalAlignment = HorizontalAlignment.Center };
		if (DisplayFont != null) valLbl.AddThemeFontOverride("font", DisplayFont);
		valLbl.AddThemeFontSizeOverride("font_size", 32);
		valLbl.AddThemeColorOverride("font_color", valueColor);
		vb.AddChild(valLbl);

		var capLbl = new Label { Text = caption, HorizontalAlignment = HorizontalAlignment.Center };
		if (BodyFont != null) capLbl.AddThemeFontOverride("font", BodyFont);
		capLbl.AddThemeFontSizeOverride("font_size", 21);
		capLbl.AddThemeColorOverride("font_color", new Color(0.74f, 0.86f, 0.88f, 0.88f));
		vb.AddChild(capLbl);

		return box;
	}

	private void ApplyHeaderAvatarFrame(int frameIndex)
	{
		int clamped = PlayerAvatarFrameCatalog.ClampIndex(frameIndex);
		if (_avatarImg != null)
		{
			float inset = Mathf.Round(104f * PlayerAvatarFrameCatalog.GetInfo(clamped).InsetRatio);
			_avatarImg.OffsetLeft = inset;
			_avatarImg.OffsetTop = inset;
			_avatarImg.OffsetRight = -inset;
			_avatarImg.OffsetBottom = -inset;
		}
		if (_avatarFrameOverlay != null)
		{
			PlayerAvatarFrameCatalog.ApplyFrame(_avatarFrameOverlay, clamped);
		}
	}

	private void RebuildCharactersSection(PublicProfileDataDto dto)
	{
		if (_charactersSectionBody == null) return;
		ClearChildren(_charactersSectionBody);

		bool hidden = dto.Privacy?.IsCharactersHidden ?? false;
		if (hidden)
		{
			if (_charactersCountLabel != null) _charactersCountLabel.Text = "";
			_charactersSectionBody.AddChild(BuildInlineLockedNotice("Đã ẩn nhân vật"));
			return;
		}

		var ownedMap = new Dictionary<int, PublicProfileCharacterDto>();
		if (dto.Characters != null)
		{
			foreach (var c in dto.Characters)
			{
				ownedMap[c.CharacterId] = c;
			}
		}

		var allDefaults = PlayerDataManager.CreateDefaultCharacters();
		var ownedList = new List<(CharacterProfile Profile, PublicProfileCharacterDto Owned)>();
		foreach (var ch in allDefaults)
		{
			if (ownedMap.TryGetValue(ch.Id, out var ownedInfo))
			{
				ownedList.Add((ch, ownedInfo));
			}
		}

		if (_charactersCountLabel != null)
		{
			_charactersCountLabel.Text = $"Sở hữu: {ownedList.Count}";
		}

		if (ownedList.Count == 0)
		{
			var emptyLbl = new Label
			{
				Text = "Chưa sở hữu nhân vật nào.",
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				CustomMinimumSize = new Vector2(0, 120),
				SizeFlagsHorizontal = SizeFlags.ExpandFill
			};
			if (BodyFont != null) emptyLbl.AddThemeFontOverride("font", BodyFont);
			emptyLbl.AddThemeFontSizeOverride("font_size", 24);
			emptyLbl.AddThemeColorOverride("font_color", new Color(0.76f, 0.86f, 0.88f, 0.82f));
			_charactersSectionBody.AddChild(emptyLbl);
			return;
		}

		var charScroll = new ScrollContainer
		{
			CustomMinimumSize = new Vector2(0, 184),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Auto
		};
		_charactersSectionBody.AddChild(charScroll);
		MobileUiHelper.AttachAutoHideSmoothScrollbar(charScroll);

		var row = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Begin,
			SizeFlagsVertical = SizeFlags.ShrinkCenter
		};
		row.AddThemeConstantOverride("separation", 18);
		charScroll.AddChild(row);

		foreach (var item in ownedList)
		{
			var ch = item.Profile;
			var ownedInfo = item.Owned;

			var card = new PanelContainer
			{
				CustomMinimumSize = new Vector2(158, 178),
				MouseFilter = MouseFilterEnum.Stop
			};
			card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.05f, 0.20f, 0.26f, 0.92f),
				BorderColor = new Color(0.84f, 0.72f, 0.42f, 0.68f),
				BorderWidthLeft = 2,
				BorderWidthTop = 2,
				BorderWidthRight = 2,
				BorderWidthBottom = 2,
				CornerRadiusTopLeft = 14,
				CornerRadiusTopRight = 14,
				CornerRadiusBottomRight = 14,
				CornerRadiusBottomLeft = 14,
				ContentMarginLeft = 10,
				ContentMarginRight = 10,
				ContentMarginTop = 10,
				ContentMarginBottom = 8
			});

			var vb = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
			vb.AddThemeConstantOverride("separation", 6);
			card.AddChild(vb);

			var avatarTex = GD.Load<Texture2D>(CharacterVisualCatalog.GetSpec(ch.Id).PortraitPath);
			var img = new TextureRect
			{
				Texture = avatarTex,
				CustomMinimumSize = new Vector2(104, 104),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
				MouseFilter = MouseFilterEnum.Ignore
			};
			vb.AddChild(img);

			var nameLbl = new Label
			{
				Text = ch.Name,
				HorizontalAlignment = HorizontalAlignment.Center,
				TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
				CustomMinimumSize = new Vector2(134, 0),
				MouseFilter = MouseFilterEnum.Ignore
			};
			if (BodyFont != null) nameLbl.AddThemeFontOverride("font", BodyFont);
			nameLbl.AddThemeFontSizeOverride("font_size", 21);
			nameLbl.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.84f, 1f));
			vb.AddChild(nameLbl);

			var tagLbl = new Label
			{
				Text = ch.Role,
				HorizontalAlignment = HorizontalAlignment.Center,
				MouseFilter = MouseFilterEnum.Ignore
			};
			if (BodyFont != null) tagLbl.AddThemeFontOverride("font", BodyFont);
			tagLbl.AddThemeFontSizeOverride("font_size", 18);
			tagLbl.AddThemeColorOverride("font_color", new Color(0.56f, 0.92f, 0.82f, 0.92f));
			vb.AddChild(tagLbl);

			string tipDesc = ownedInfo != null
				? $"Vai trò: {ch.Role} · Nâng cấp: +{ownedInfo.DamageLevel} Sát thương · +{ownedInfo.HealthLevel} Máu · +{ownedInfo.DefenseLevel} Giáp"
				: $"Vai trò: {ch.Role}";
			MobileUiHelper.AttachHoldTooltip(card, ch.Name, tipDesc);
			row.AddChild(card);
		}
	}

	private void RebuildHistorySection(PublicProfileDataDto dto)
	{
		if (_historyListVBox == null) return;
		ClearChildren(_historyListVBox);

		bool hidden = dto.Privacy?.IsHistoryHidden ?? false;
		if (hidden)
		{
			_historyListVBox.AddChild(BuildInlineLockedNotice("Đã ẩn lịch sử đấu", tall: true));
			return;
		}

		if (dto.RecentMatches == null || dto.RecentMatches.Count == 0)
		{
			var empty = new Label
			{
				Text = "Chưa có lịch sử trận đấu nào.",
				HorizontalAlignment = HorizontalAlignment.Center,
				CustomMinimumSize = new Vector2(0, 120),
				VerticalAlignment = VerticalAlignment.Center
			};
			if (BodyFont != null) empty.AddThemeFontOverride("font", BodyFont);
			empty.AddThemeFontSizeOverride("font_size", 28);
			empty.AddThemeColorOverride("font_color", new Color(0.74f, 0.84f, 0.86f, 0.80f));
			_historyListVBox.AddChild(empty);
			return;
		}

		foreach (var m in dto.RecentMatches)
		{
			_historyListVBox.AddChild(BuildHistoryRow(m));
		}
	}

	private Control BuildHistoryRow(PublicProfileRecentMatchDto m)
	{
		string resKey = (m.Result ?? "lose").Trim().ToLowerInvariant();
		bool isWin = resKey == "win";
		bool isDraw = resKey == "draw";

		Color accent = isWin
			? new Color(0.32f, 0.90f, 0.52f, 1f)
			: (isDraw ? new Color(0.96f, 0.82f, 0.36f, 1f) : new Color(0.96f, 0.44f, 0.42f, 1f));
		string resText = isWin ? "THẮNG" : (isDraw ? "HÒA" : "THUA");

		var card = new PanelContainer
		{
			CustomMinimumSize = new Vector2(0, 92),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			MouseFilter = MouseFilterEnum.Pass
		};
		card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = isWin
				? new Color(0.05f, 0.22f, 0.22f, 0.90f)
				: new Color(0.14f, 0.12f, 0.18f, 0.88f),
			BorderColor = new Color(accent.R, accent.G, accent.B, 0.48f),
			BorderWidthLeft = 5,
			BorderWidthTop = 1,
			BorderWidthRight = 1,
			BorderWidthBottom = 1,
			CornerRadiusTopLeft = 12,
			CornerRadiusTopRight = 12,
			CornerRadiusBottomRight = 12,
			CornerRadiusBottomLeft = 12,
			ContentMarginLeft = 20,
			ContentMarginRight = 20,
			ContentMarginTop = 12,
			ContentMarginBottom = 12
		});

		var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		row.AddThemeConstantOverride("separation", 18);
		card.AddChild(row);

		var badgeLbl = new Label
		{
			Text = resText,
			CustomMinimumSize = new Vector2(118, 0),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (DisplayFont != null) badgeLbl.AddThemeFontOverride("font", DisplayFont);
		badgeLbl.AddThemeFontSizeOverride("font_size", 28);
		badgeLbl.AddThemeColorOverride("font_color", accent);
		row.AddChild(badgeLbl);

		var midCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
		midCol.AddThemeConstantOverride("separation", 3);
		row.AddChild(midCol);

		string modeLabel = m.PlayType switch
		{
			"Ranked" => "Xếp hạng",
			"Normal" => "Đấu thường",
			"Bot" => "Đấu máy",
			"Custom" => "Tùy chỉnh",
			_ => m.PlayType ?? "Trận đấu"
		};
		string titleStr = $"{modeLabel} {m.TeamMode}  ·  {m.MapName}";
		var titleLbl = new Label { Text = titleStr, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
		if (DisplayFont != null) titleLbl.AddThemeFontOverride("font", DisplayFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 25);
		titleLbl.AddThemeColorOverride("font_color", new Color(0.98f, 0.96f, 0.88f, 1f));
		midCol.AddChild(titleLbl);

		string subStr = $"Đối thủ: {m.OpponentName}";
		if (m.DurationSeconds.HasValue && m.DurationSeconds.Value > 0)
		{
			int sec = m.DurationSeconds.Value;
			subStr += $"  ·  {sec / 60:D2}:{sec % 60:D2}";
		}
		var subLbl = new Label { Text = subStr, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
		if (BodyFont != null) subLbl.AddThemeFontOverride("font", BodyFont);
		subLbl.AddThemeFontSizeOverride("font_size", 21);
		subLbl.AddThemeColorOverride("font_color", new Color(0.76f, 0.86f, 0.88f, 0.86f));
		midCol.AddChild(subLbl);

		if (string.Equals(m.PlayType, "Ranked", StringComparison.OrdinalIgnoreCase) && m.RpDelta != 0)
		{
			var rpLbl = new Label
			{
				Text = m.RpDelta > 0 ? $"+{m.RpDelta} RP" : $"{m.RpDelta} RP",
				VerticalAlignment = VerticalAlignment.Center
			};
			if (DisplayFont != null) rpLbl.AddThemeFontOverride("font", DisplayFont);
			rpLbl.AddThemeFontSizeOverride("font_size", 26);
			rpLbl.AddThemeColorOverride("font_color", m.RpDelta > 0 ? new Color(0.46f, 0.96f, 0.64f, 1f) : new Color(1f, 0.50f, 0.46f, 1f));
			row.AddChild(rpLbl);
		}

		return card;
	}

	private Control BuildInlineLockedNotice(string message, bool tall = false)
	{
		var box = new PanelContainer
		{
			CustomMinimumSize = new Vector2(0, tall ? 220 : 88),
			SizeFlagsHorizontal = SizeFlags.ExpandFill
		};
		box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.11f, 0.15f, 0.72f),
			BorderColor = new Color(0.72f, 0.66f, 0.46f, 0.30f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomRight = 14,
			CornerRadiusBottomLeft = 14,
			ContentMarginLeft = 20,
			ContentMarginRight = 20,
			ContentMarginTop = 14,
			ContentMarginBottom = 14
		});

		var center = new CenterContainer();
		box.AddChild(center);

		var hb = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		hb.AddThemeConstantOverride("separation", 14);
		center.AddChild(hb);

		if (TexLockIcon != null)
		{
			hb.AddChild(new TextureRect
			{
				Texture = TexLockIcon,
				CustomMinimumSize = new Vector2(40, 40),
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				Modulate = new Color(1f, 0.88f, 0.52f, 0.90f),
				MouseFilter = MouseFilterEnum.Ignore
			});
		}

		var lbl = new Label { Text = message };
		if (BodyFont != null) lbl.AddThemeFontOverride("font", BodyFont);
		lbl.AddThemeFontSizeOverride("font_size", 28);
		lbl.AddThemeColorOverride("font_color", new Color(0.84f, 0.88f, 0.88f, 0.86f));
		hb.AddChild(lbl);

		return box;
	}

	private void ShowLoadingState(string text)
	{
		if (_loadingLabel != null) _loadingLabel.Text = text;
		if (_loadingWrap != null) _loadingWrap.Visible = true;
		if (_hiddenProfileWrap != null) _hiddenProfileWrap.Visible = false;
		if (_publicContentWrap != null) _publicContentWrap.Visible = false;
	}

	private void ShowStateCard(string title, string subtitle, bool showLockIcon, bool showRetry)
	{
		if (_hiddenLockIcon != null) _hiddenLockIcon.Visible = showLockIcon && TexLockIcon != null;
		if (_hiddenProfileLabel != null) _hiddenProfileLabel.Text = title;
		if (_hiddenSubLabel != null)
		{
			_hiddenSubLabel.Text = subtitle ?? string.Empty;
			_hiddenSubLabel.Visible = !string.IsNullOrWhiteSpace(subtitle);
		}
		if (_retryBtn != null) _retryBtn.Visible = showRetry;
		if (_loadingWrap != null) _loadingWrap.Visible = false;
		if (_hiddenProfileWrap != null) _hiddenProfileWrap.Visible = true;
		if (_publicContentWrap != null) _publicContentWrap.Visible = false;
	}

	private void SelectBodyTab(int index)
	{
		_activeTab = Mathf.Clamp(index, 0, 1);
		if (_overviewTabWrap != null) _overviewTabWrap.Visible = _activeTab == 0;
		if (_historyTabWrap != null) _historyTabWrap.Visible = _activeTab == 1;

		for (int i = 0; i < 2; i++)
		{
			var btn = _bodyTabBtns[i];
			if (btn == null) continue;
			bool active = i == _activeTab;
			StyleBox st = active ? (_tabActiveStyle as StyleBox) : (_tabInactiveStyle as StyleBox);
			if (st != null)
			{
				btn.AddThemeStyleboxOverride("normal", st);
				btn.AddThemeStyleboxOverride("hover", st);
				btn.AddThemeStyleboxOverride("pressed", st);
			}
			btn.AddThemeColorOverride("font_color", active ? new Color(1f, 0.98f, 0.90f, 1f) : new Color(0.82f, 0.90f, 0.88f, 0.85f));
		}
	}

	private void BuildStyles()
	{
		_tabActiveStyle = TexTabActive != null
			? new StyleBoxTexture
			{
				Texture = TexTabActive,
				TextureMarginLeft = 22,
				TextureMarginTop = 12,
				TextureMarginRight = 22,
				TextureMarginBottom = 12,
				ContentMarginLeft = 22,
				ContentMarginRight = 22,
				ContentMarginTop = 8,
				ContentMarginBottom = 8
			}
			: null;
		_tabInactiveStyle = TexTabInactive != null
			? new StyleBoxTexture
			{
				Texture = TexTabInactive,
				TextureMarginLeft = 22,
				TextureMarginTop = 12,
				TextureMarginRight = 22,
				TextureMarginBottom = 12,
				ContentMarginLeft = 22,
				ContentMarginRight = 22,
				ContentMarginTop = 8,
				ContentMarginBottom = 8
			}
			: null;
		_btnGreenStyle = MakeFacetedStyle(TexBtnGreen);
		_btnTealStyle = MakeFacetedStyle(TexBtnTeal);
		_btnRedStyle = MakeFacetedStyle(TexBtnRed);
	}

	private static StyleBoxTexture MakeFacetedStyle(Texture2D tex) => tex != null
		? new StyleBoxTexture
		{
			Texture = tex,
			TextureMarginLeft = 36,
			TextureMarginTop = 16,
			TextureMarginRight = 36,
			TextureMarginBottom = 16,
			ContentMarginLeft = 22,
			ContentMarginRight = 22,
			ContentMarginTop = 10,
			ContentMarginBottom = 10
		}
		: null;

	private Button CreateActionButton(string text, StyleBoxTexture style, float width)
	{
		var btn = new Button
		{
			Text = text,
			CustomMinimumSize = new Vector2(width, 66),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (DisplayFont != null) btn.AddThemeFontOverride("font", DisplayFont);
		btn.AddThemeFontSizeOverride("font_size", 26);
		btn.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.92f, 1f));
		btn.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.16f, 0.10f, 0.94f));
		btn.AddThemeConstantOverride("outline_size", 4);
		if (style != null)
		{
			btn.AddThemeStyleboxOverride("normal", style);
			btn.AddThemeStyleboxOverride("hover", style);
			btn.AddThemeStyleboxOverride("pressed", style);
			btn.AddThemeStyleboxOverride("disabled", style);
		}
		btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		UIButtonHelper.AttachBounceEffect(btn);
		return btn;
	}

	private Control CreateMutedStatusChip(string text)
	{
		var box = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
		box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.08f, 0.18f, 0.22f, 0.85f),
			BorderColor = new Color(0.56f, 0.68f, 0.72f, 0.45f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomRight = 14,
			CornerRadiusBottomLeft = 14,
			ContentMarginLeft = 18,
			ContentMarginRight = 18,
			ContentMarginTop = 10,
			ContentMarginBottom = 10
		});
		var lbl = new Label { Text = text };
		if (BodyFont != null) lbl.AddThemeFontOverride("font", BodyFont);
		lbl.AddThemeFontSizeOverride("font_size", 24);
		lbl.AddThemeColorOverride("font_color", new Color(0.80f, 0.88f, 0.90f, 0.88f));
		box.AddChild(lbl);
		return box;
	}

	private void BuildLayout()
	{
		// Backdrop
		var backdrop = new ColorRect
		{
			Name = "Backdrop",
			Color = new Color(0.01f, 0.04f, 0.08f, 0.74f),
			MouseFilter = MouseFilterEnum.Stop
		};
		AddChild(backdrop);
		backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		backdrop.GuiInput += @event =>
		{
			bool tap = (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
				|| (@event is InputEventScreenTouch st && st.Pressed);
			if (tap)
			{
				backdrop.AcceptEvent();
				CloseModal();
			}
		};

		var center = new CenterContainer
		{
			Name = "CenterWrap",
			MouseFilter = MouseFilterEnum.Ignore
		};
		AddChild(center);
		center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

		_dialogFrame = new Control
		{
			Name = "DialogFrame",
			CustomMinimumSize = new Vector2(1340, 880),
			MouseFilter = MouseFilterEnum.Stop
		};
		center.AddChild(_dialogFrame);

		// Khung ngoài
		var frameBg = new Panel { Name = "FrameBg", MouseFilter = MouseFilterEnum.Ignore };
		_dialogFrame.AddChild(frameBg);
		frameBg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		frameBg.OffsetTop = 26f;
		if (TexModalFrame != null)
		{
			frameBg.AddThemeStyleboxOverride("panel", new StyleBoxTexture
			{
				Texture = TexModalFrame,
				TextureMarginLeft = 68,
				TextureMarginTop = 68,
				TextureMarginRight = 68,
				TextureMarginBottom = 68
			});
		}

		// Banner tiêu đề
		var titleBanner = new TextureRect
		{
			Texture = TexTitleBanner,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		_dialogFrame.AddChild(titleBanner);
		titleBanner.SetAnchorsPreset(LayoutPreset.TopWide);
		titleBanner.AnchorLeft = 0.5f;
		titleBanner.AnchorRight = 0.5f;
		titleBanner.OffsetLeft = -310f;
		titleBanner.OffsetRight = 310f;
		titleBanner.OffsetTop = -12f;
		titleBanner.OffsetBottom = 94f;

		var titleLbl = new Label
		{
			Text = "Hồ Sơ Người Chơi",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		titleBanner.AddChild(titleLbl);
		titleLbl.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		if (DisplayFont != null) titleLbl.AddThemeFontOverride("font", DisplayFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 42);
		titleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.90f, 1f));
		titleLbl.AddThemeColorOverride("font_outline_color", new Color(0.28f, 0.13f, 0.03f, 0.96f));
		titleLbl.AddThemeConstantOverride("outline_size", 6);

		// Nút đóng nằm gọn góc trên phải bên trong khung
		var closeBtn = new Button
		{
			Name = "CloseBtn",
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		_dialogFrame.AddChild(closeBtn);
		closeBtn.AnchorLeft = 1f;
		closeBtn.AnchorRight = 1f;
		closeBtn.AnchorTop = 0f;
		closeBtn.AnchorBottom = 0f;
		closeBtn.OffsetLeft = -86f;
		closeBtn.OffsetTop = 22f;
		closeBtn.OffsetRight = -8f;
		closeBtn.OffsetBottom = 100f;
		if (TexCloseNormal != null)
		{
			closeBtn.AddThemeStyleboxOverride("normal", new StyleBoxTexture { Texture = TexCloseNormal });
			closeBtn.AddThemeStyleboxOverride("hover", new StyleBoxTexture { Texture = TexCloseNormal, ModulateColor = new Color(1.08f, 1.08f, 1.08f, 1f) });
			closeBtn.AddThemeStyleboxOverride("pressed", new StyleBoxTexture { Texture = TexClosePressed ?? TexCloseNormal });
		}
		closeBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		closeBtn.Pressed += CloseModal;
		UIButtonHelper.AttachBounceEffect(closeBtn);

		// Nội dung bên trong
		var bodyMargin = new MarginContainer { Name = "BodyMargin" };
		_dialogFrame.AddChild(bodyMargin);
		bodyMargin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		bodyMargin.OffsetLeft = 64f;
		bodyMargin.OffsetTop = 106f;
		bodyMargin.OffsetRight = -64f;
		bodyMargin.OffsetBottom = -52f;

		var rootVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
		rootVBox.AddThemeConstantOverride("separation", 18);
		bodyMargin.AddChild(rootVBox);

		// 1. Header Card (Avatar + Tên + ID + Hành động)
		var headerCard = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		headerCard.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.16f, 0.21f, 0.90f),
			BorderColor = new Color(0.88f, 0.74f, 0.38f, 0.56f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 18,
			CornerRadiusTopRight = 18,
			CornerRadiusBottomRight = 18,
			CornerRadiusBottomLeft = 18,
			ContentMarginLeft = 24,
			ContentMarginRight = 24,
			ContentMarginTop = 16,
			ContentMarginBottom = 16
		});
		rootVBox.AddChild(headerCard);

		var headerRow = new HBoxContainer();
		headerRow.AddThemeConstantOverride("separation", 20);
		headerCard.AddChild(headerRow);

		// Avatar + chấm trạng thái
		var avWrap = new Control
		{
			CustomMinimumSize = new Vector2(104, 104),
			SizeFlagsVertical = SizeFlags.ShrinkCenter
		};
		headerRow.AddChild(avWrap);

		_avatarImg = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
			MouseFilter = MouseFilterEnum.Ignore
		};
		avWrap.AddChild(_avatarImg);
		_avatarImg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_avatarImg.OffsetLeft = 8f;
		_avatarImg.OffsetTop = 8f;
		_avatarImg.OffsetRight = -8f;
		_avatarImg.OffsetBottom = -8f;

		_avatarFrameOverlay = new TextureRect
		{
			Texture = TexAvatarGoldFrame,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Ignore
		};
		avWrap.AddChild(_avatarFrameOverlay);
		_avatarFrameOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		PlayerAvatarFrameCatalog.ApplyFrame(_avatarFrameOverlay, 0);

		_onlineDot = new Panel
		{
			CustomMinimumSize = new Vector2(22, 22),
			MouseFilter = MouseFilterEnum.Ignore
		};
		avWrap.AddChild(_onlineDot);
		_onlineDot.AnchorLeft = 1f;
		_onlineDot.AnchorRight = 1f;
		_onlineDot.AnchorTop = 1f;
		_onlineDot.AnchorBottom = 1f;
		_onlineDot.OffsetLeft = -24f;
		_onlineDot.OffsetTop = -24f;
		_onlineDot.OffsetRight = -2f;
		_onlineDot.OffsetBottom = -2f;

		// Tên + Trạng thái + ID
		var infoCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
		infoCol.AddThemeConstantOverride("separation", 6);
		headerRow.AddChild(infoCol);

		var nameRow = new HBoxContainer();
		nameRow.AddThemeConstantOverride("separation", 14);
		infoCol.AddChild(nameRow);

		_nameLabel = new Label { Text = "Tiểu Thương" };
		if (DisplayFont != null) _nameLabel.AddThemeFontOverride("font", DisplayFont);
		_nameLabel.AddThemeFontSizeOverride("font_size", 36);
		_nameLabel.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.82f, 1f));
		_nameLabel.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.14f, 0.18f, 0.94f));
		_nameLabel.AddThemeConstantOverride("outline_size", 4);
		nameRow.AddChild(_nameLabel);

		var statusWrap = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter, Visible = false };
		statusWrap.AddThemeStyleboxOverride("panel", MobileUiHelper.CreateSoftFrostedStyle(new Color(0.03f, 0.12f, 0.16f, 0.72f), padH: 14f, padV: 4f, radius: 14));
		_statusPillWrap = statusWrap;
		_statusPillLabel = new Label { Text = "Trực tuyến" };
		if (BodyFont != null) _statusPillLabel.AddThemeFontOverride("font", BodyFont);
		_statusPillLabel.AddThemeFontSizeOverride("font_size", 22);
		statusWrap.AddChild(_statusPillLabel);
		nameRow.AddChild(statusWrap);

		var idRow = new HBoxContainer();
		idRow.AddThemeConstantOverride("separation", 12);
		infoCol.AddChild(idRow);

		_idAndLevelLabel = new Label { Text = "ID: #000000  ·  Cấp 1", VerticalAlignment = VerticalAlignment.Center };
		if (BodyFont != null) _idAndLevelLabel.AddThemeFontOverride("font", BodyFont);
		_idAndLevelLabel.AddThemeFontSizeOverride("font_size", 25);
		_idAndLevelLabel.AddThemeColorOverride("font_color", new Color(0.78f, 0.90f, 0.92f, 0.92f));
		idRow.AddChild(_idAndLevelLabel);

		_copyIdBtn = new Button
		{
			Text = "Sao chép",
			CustomMinimumSize = new Vector2(118, 38),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		if (BodyFont != null) _copyIdBtn.AddThemeFontOverride("font", BodyFont);
		_copyIdBtn.AddThemeFontSizeOverride("font_size", 20);
		_copyIdBtn.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.72f, 1f));
		var copyStyle = MobileUiHelper.CreateSoftFrostedStyle(new Color(0.08f, 0.28f, 0.34f, 0.90f), padH: 14f, padV: 4f, radius: 12);
		_copyIdBtn.AddThemeStyleboxOverride("normal", copyStyle);
		_copyIdBtn.AddThemeStyleboxOverride("hover", copyStyle);
		_copyIdBtn.AddThemeStyleboxOverride("pressed", copyStyle);
		_copyIdBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
		_copyIdBtn.Pressed += () =>
		{
			if (string.IsNullOrWhiteSpace(_currentPlayerCode)) return;
			DisplayServer.ClipboardSet(_currentPlayerCode);
			_copyIdBtn.Text = "Đã chép!";
		};
		idRow.AddChild(_copyIdBtn);

		_headerActionRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.End,
			SizeFlagsVertical = SizeFlags.ShrinkCenter
		};
		_headerActionRow.AddThemeConstantOverride("separation", 12);
		headerRow.AddChild(_headerActionRow);

		// 2. Body Stack: Loading / Hidden / Public
		var bodyStack = new Control
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		rootVBox.AddChild(bodyStack);

		// 2a. Loading state
		_loadingWrap = new CenterContainer();
		bodyStack.AddChild(_loadingWrap);
		_loadingWrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_loadingLabel = new Label { Text = "Đang tải hồ sơ..." };
		if (BodyFont != null) _loadingLabel.AddThemeFontOverride("font", BodyFont);
		_loadingLabel.AddThemeFontSizeOverride("font_size", 32);
		_loadingLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.94f, 0.86f, 0.90f));
		_loadingWrap.AddChild(_loadingLabel);

		// 2b. Hidden Profile / Error state card
		_hiddenProfileWrap = new CenterContainer { Visible = false };
		bodyStack.AddChild(_hiddenProfileWrap);
		_hiddenProfileWrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		var hiddenCard = new PanelContainer { CustomMinimumSize = new Vector2(680, 300) };
		hiddenCard.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.03f, 0.13f, 0.18f, 0.88f),
			BorderColor = new Color(0.86f, 0.72f, 0.36f, 0.45f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 20,
			CornerRadiusTopRight = 20,
			CornerRadiusBottomRight = 20,
			CornerRadiusBottomLeft = 20,
			ContentMarginLeft = 40,
			ContentMarginRight = 40,
			ContentMarginTop = 32,
			ContentMarginBottom = 32
		});
		_hiddenProfileWrap.AddChild(hiddenCard);

		var hiddenVb = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		hiddenVb.AddThemeConstantOverride("separation", 14);
		hiddenCard.AddChild(hiddenVb);

		_hiddenLockIcon = new TextureRect
		{
			Texture = TexLockIcon,
			CustomMinimumSize = new Vector2(82, 82),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			Modulate = new Color(1f, 0.88f, 0.48f, 0.96f),
			Visible = TexLockIcon != null
		};
		hiddenVb.AddChild(_hiddenLockIcon);

		_hiddenProfileLabel = new Label
		{
			Text = "Hồ sơ đang ẩn",
			HorizontalAlignment = HorizontalAlignment.Center
		};
		if (DisplayFont != null) _hiddenProfileLabel.AddThemeFontOverride("font", DisplayFont);
		_hiddenProfileLabel.AddThemeFontSizeOverride("font_size", 35);
		_hiddenProfileLabel.AddThemeColorOverride("font_color", new Color(1f, 0.94f, 0.76f, 1f));
		hiddenVb.AddChild(_hiddenProfileLabel);

		_hiddenSubLabel = new Label
		{
			Text = "Người chơi đã bật chế độ bảo vệ quyền riêng tư.",
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			CustomMinimumSize = new Vector2(560, 0)
		};
		if (BodyFont != null) _hiddenSubLabel.AddThemeFontOverride("font", BodyFont);
		_hiddenSubLabel.AddThemeFontSizeOverride("font_size", 24);
		_hiddenSubLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.88f, 0.90f, 0.90f));
		hiddenVb.AddChild(_hiddenSubLabel);

		var retryWrap = new CenterContainer();
		_retryBtn = CreateActionButton("Thử lại", _btnTealStyle, 210f);
		_retryBtn.Visible = false;
		_retryBtn.Pressed += () =>
		{
			if (string.IsNullOrWhiteSpace(_lastTargetIdOrCode)) return;
			if (_idAndLevelLabel != null)
			{
				_idAndLevelLabel.Text = "Đang tải...";
				_idAndLevelLabel.Visible = true;
			}
			ShowLoadingState("Đang tải hồ sơ người chơi...");
			_ = LoadProfileAsync(_lastTargetIdOrCode, _lastFallbackName, _lastFallbackAvatar);
		};
		retryWrap.AddChild(_retryBtn);
		hiddenVb.AddChild(retryWrap);

		// 2c. Public Content (2 Tabs: Tổng quan | Lịch sử đấu)
		_publicContentWrap = new VBoxContainer { Visible = false };
		(_publicContentWrap as VBoxContainer)?.AddThemeConstantOverride("separation", 14);
		bodyStack.AddChild(_publicContentWrap);
		_publicContentWrap.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

		var tabBar = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Begin };
		tabBar.AddThemeConstantOverride("separation", 14);
		_publicContentWrap.AddChild(tabBar);

		string[] tabNames = { "Tổng quan", "Lịch sử đấu" };
		for (int i = 0; i < 2; i++)
		{
			int idx = i;
			var tb = new Button
			{
				Text = tabNames[i],
				CustomMinimumSize = new Vector2(240, 58),
				FocusMode = FocusModeEnum.None,
				MouseDefaultCursorShape = CursorShape.PointingHand
			};
			if (DisplayFont != null) tb.AddThemeFontOverride("font", DisplayFont);
			tb.AddThemeFontSizeOverride("font_size", 28);
			tb.AddThemeColorOverride("font_outline_color", new Color(0.14f, 0.08f, 0.03f, 0.92f));
			tb.AddThemeConstantOverride("outline_size", 3);
			tb.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
			tb.Pressed += () => SelectBodyTab(idx);
			tabBar.AddChild(tb);
			_bodyTabBtns[i] = tb;
		}

		var contentStack = new Control
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		_publicContentWrap.AddChild(contentStack);

		// Tab 0: Tổng quan (Xếp hạng + Nhân vật sở hữu)
		var overviewVb = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
		overviewVb.AddThemeConstantOverride("separation", 16);
		contentStack.AddChild(overviewVb);
		overviewVb.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_overviewTabWrap = overviewVb;

		var rankBox = BuildSectionContainer("Xếp hạng & Thành tích", out _);
		_rankSectionBody = new VBoxContainer();
		rankBox.GetNode<VBoxContainer>("SectionVBox").AddChild(_rankSectionBody);
		overviewVb.AddChild(rankBox);

		var charBox = BuildSectionContainer("Nhân vật sở hữu", out _charactersCountLabel);
		_charactersSectionBody = new VBoxContainer();
		charBox.GetNode<VBoxContainer>("SectionVBox").AddChild(_charactersSectionBody);
		overviewVb.AddChild(charBox);

		// Tab 1: Lịch sử đấu (ScrollContainer mượt)
		var historyPanel = new PanelContainer
		{
			Visible = false,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill
		};
		historyPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.12f, 0.16f, 0.78f),
			BorderColor = new Color(0.82f, 0.70f, 0.36f, 0.34f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 16,
			CornerRadiusTopRight = 16,
			CornerRadiusBottomRight = 16,
			CornerRadiusBottomLeft = 16,
			ContentMarginLeft = 16,
			ContentMarginRight = 16,
			ContentMarginTop = 14,
			ContentMarginBottom = 14
		});
		contentStack.AddChild(historyPanel);
		historyPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		_historyTabWrap = historyPanel;

		var historyScroll = new ScrollContainer
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
		};
		historyPanel.AddChild(historyScroll);

		var historyMargin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		historyMargin.AddThemeConstantOverride("margin_right", 14);
		historyScroll.AddChild(historyMargin);

		_historyListVBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		_historyListVBox.AddThemeConstantOverride("separation", 12);
		historyMargin.AddChild(_historyListVBox);

		MobileUiHelper.AttachElasticOverscroll(historyScroll);
	}

	private PanelContainer BuildSectionContainer(string title, out Label rightBadgeLabel)
	{
		var box = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		box.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.02f, 0.12f, 0.17f, 0.80f),
			BorderColor = new Color(0.84f, 0.72f, 0.38f, 0.36f),
			BorderWidthLeft = 2,
			BorderWidthTop = 2,
			BorderWidthRight = 2,
			BorderWidthBottom = 2,
			CornerRadiusTopLeft = 16,
			CornerRadiusTopRight = 16,
			CornerRadiusBottomRight = 16,
			CornerRadiusBottomLeft = 16,
			ContentMarginLeft = 22,
			ContentMarginRight = 22,
			ContentMarginTop = 14,
			ContentMarginBottom = 16
		});

		var vb = new VBoxContainer { Name = "SectionVBox" };
		vb.AddThemeConstantOverride("separation", 12);
		box.AddChild(vb);

		var header = new HBoxContainer();
		vb.AddChild(header);

		var titleLbl = new Label { Text = title, SizeFlagsHorizontal = SizeFlags.ExpandFill };
		if (DisplayFont != null) titleLbl.AddThemeFontOverride("font", DisplayFont);
		titleLbl.AddThemeFontSizeOverride("font_size", 26);
		titleLbl.AddThemeColorOverride("font_color", new Color(1f, 0.88f, 0.48f, 1f));
		header.AddChild(titleLbl);

		rightBadgeLabel = new Label { Text = "" };
		if (BodyFont != null) rightBadgeLabel.AddThemeFontOverride("font", BodyFont);
		rightBadgeLabel.AddThemeFontSizeOverride("font_size", 22);
		rightBadgeLabel.AddThemeColorOverride("font_color", new Color(0.74f, 0.90f, 0.90f, 0.90f));
		header.AddChild(rightBadgeLabel);

		return box;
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
