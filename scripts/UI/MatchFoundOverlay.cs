using System.Collections.Generic;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Popup Xác nhận Trận đấu (Phần 2):
/// - Chạy hiệu ứng mở 2 cánh cửa từ giữa màn hình sang 2 bên bằng Tween.
/// - Hiển thị trạng thái sẵn sàng của người chơi, thanh đếm ngược 10s, nút Sẵn sàng / Từ chối.
/// - Phát signal AllPlayersReady để Phần 3 (chọn nhân vật & vật phẩm) tiếp nhận.
/// </summary>
public partial class MatchFoundOverlay : Control
{
	[Signal]
	public delegate void AllPlayersReadyEventHandler(int playType, int teamMode, string mapId);

	[Signal]
	public delegate void MatchDeclinedEventHandler(bool selfTimedOut);

	private sealed class PlayerSlotWidget
	{
		public PanelContainer Card;
		public Label StatusLabel;
		public bool IsReady;
		public float AutoReadyAt;
	}

	private const float AcceptDurationSeconds = 10f;
	private const float BambooAnimFps = 16.0f;
	private const int BambooFrameCount = 32;
	private const int BambooCols = 4;
	private const int BambooFrameW = 640;
	private const int BambooFrameH = 360;

	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/FZ-Orcish.ttf");
	private static readonly Texture2D TexAvatar = GD.Load<Texture2D>("res://assets/sprites/icons/avatar_character.png");

	private ColorRect _dimBackdrop;
	private Control _rankedFlameLayer;
	private ColorRect _windRaysRect;
	private ShaderMaterial _windRaysMat;
	private TextureRect _bambooWindRect;
	private AtlasTexture _bambooAtlas;
	private CpuParticles2D _emberSoftParticles;
	private CpuParticles2D _emberSparkParticles;
	private PanelContainer _centerCard;
	private PanelContainer _headerPanel;
	private Label _titleLabel;
	private Label _subLabel;
	private HBoxContainer _playersHBox;
	private ProgressBar _timerProgress;
	private Label _timerLabel;
	private Button _readyBtn;
	private Control _doorLayer;
	private Panel _leftDoor;
	private Panel _rightDoor;
	private StyleBoxFlat _cardStyleNormal;
	private StyleBoxFlat _cardStyleRanked;
	private StyleBoxFlat _headerStyleNormal;
	private StyleBoxFlat _headerStyleRanked;
	private StyleBoxFlat _progressBgNormal;
	private StyleBoxFlat _progressBgRanked;
	private StyleBoxFlat _progressFillNormal;
	private StyleBoxFlat _progressFillRanked;

	private readonly List<PlayerSlotWidget> _slots = new();
	private PlayMatchType _playType;
	private TeamMode _teamMode;
	private string _mapId;
	private bool _isActive = false;
	private bool _isOnlineMode = false;
	private string _onlinePendingId = string.Empty;
	private List<RealtimePlayerDto> _onlinePlayers = new();
	private bool _selfReady = false;
	private float _remainingSeconds = AcceptDurationSeconds;
	private float _elapsed = 0f;
	private float _bambooAnimElapsed = 0f;
	private int _lastBambooFrame = -1;
	private Tween _doorTween;

	public override void _Ready()
	{
		_dimBackdrop = GetNodeOrNull<ColorRect>("DimBackdrop");
		_rankedFlameLayer = GetNodeOrNull<Control>("RankedFlameLayer");
		_windRaysRect = GetNodeOrNull<ColorRect>("RankedFlameLayer/WindRaysRect");
		if (_windRaysRect?.Material is ShaderMaterial origRaysMat)
		{
			_windRaysMat = (ShaderMaterial)origRaysMat.Duplicate();
			_windRaysRect.Material = _windRaysMat;
		}
		_bambooWindRect = GetNodeOrNull<TextureRect>("RankedFlameLayer/BambooWindRect");
		if (_bambooWindRect?.Texture is AtlasTexture origAtlas)
		{
			_bambooAtlas = (AtlasTexture)origAtlas.Duplicate();
			_bambooWindRect.Texture = _bambooAtlas;
		}
		_emberSoftParticles = GetNodeOrNull<CpuParticles2D>("RankedFlameLayer/EmberAnchor/EmberSoftParticles");
		_emberSparkParticles = GetNodeOrNull<CpuParticles2D>("RankedFlameLayer/EmberAnchor/EmberSparkParticles");
		_centerCard = GetNodeOrNull<PanelContainer>("Center/CenterCard");
		_headerPanel = GetNodeOrNull<PanelContainer>("Center/CenterCard/VBox/HeaderPanel");
		_titleLabel = GetNodeOrNull<Label>("Center/CenterCard/VBox/HeaderPanel/VBox/TitleLabel");
		_subLabel = GetNodeOrNull<Label>("Center/CenterCard/VBox/HeaderPanel/VBox/SubLabel");
		_playersHBox = GetNodeOrNull<HBoxContainer>("Center/CenterCard/VBox/BodyMargin/BodyVBox/PlayersHBox");
		_timerProgress = GetNodeOrNull<ProgressBar>("Center/CenterCard/VBox/BodyMargin/BodyVBox/TimerRow/TimerProgress");
		_timerLabel = GetNodeOrNull<Label>("Center/CenterCard/VBox/BodyMargin/BodyVBox/TimerRow/TimerLabel");
		_readyBtn = GetNodeOrNull<Button>("Center/CenterCard/VBox/BodyMargin/BodyVBox/ButtonsRow/ReadyBtn");
		_doorLayer = GetNodeOrNull<Control>("DoorLayer");
		_leftDoor = GetNodeOrNull<Panel>("DoorLayer/LeftDoor");
		_rightDoor = GetNodeOrNull<Panel>("DoorLayer/RightDoor");

		InitThemeStyles();
		if (_readyBtn != null) _readyBtn.Pressed += OnReadyPressed;

		UIButtonHelper.AttachToAllButtons(this);
		Visible = false;
	}

	private void InitThemeStyles()
	{
		_cardStyleNormal = (_centerCard?.GetThemeStylebox("panel") as StyleBoxFlat)?.Duplicate() as StyleBoxFlat;
		_headerStyleNormal = (_headerPanel?.GetThemeStylebox("panel") as StyleBoxFlat)?.Duplicate() as StyleBoxFlat;
		_progressBgNormal = (_timerProgress?.GetThemeStylebox("background") as StyleBoxFlat)?.Duplicate() as StyleBoxFlat;
		_progressFillNormal = (_timerProgress?.GetThemeStylebox("fill") as StyleBoxFlat)?.Duplicate() as StyleBoxFlat;

		if (_cardStyleNormal != null)
		{
			_cardStyleRanked = (StyleBoxFlat)_cardStyleNormal.Duplicate();
			// Tông gỗ mun - đỏ son - vàng kim hòa nhập tự nhiên với bầu không khí rừng tre ánh nắng
			_cardStyleRanked.BgColor = new Color(0.20f, 0.11f, 0.10f, 0.96f);
			_cardStyleRanked.BorderColor = new Color(0.95f, 0.74f, 0.28f, 1f);
		}
		if (_headerStyleNormal != null)
		{
			_headerStyleRanked = (StyleBoxFlat)_headerStyleNormal.Duplicate();
			_headerStyleRanked.BgColor = new Color(0.66f, 0.16f, 0.12f, 1f);
		}
		if (_progressBgNormal != null)
		{
			_progressBgRanked = (StyleBoxFlat)_progressBgNormal.Duplicate();
			_progressBgRanked.BgColor = new Color(0.10f, 0.04f, 0.12f, 0.92f);
		}
		if (_progressFillNormal != null)
		{
			_progressFillRanked = (StyleBoxFlat)_progressFillNormal.Duplicate();
			_progressFillRanked.BgColor = new Color(0.98f, 0.56f, 0.14f, 1f);
		}
	}

	public override void _ExitTree()
	{
		UnsubscribeRealtime();
		_doorTween?.Kill();
	}

	private void SubscribeRealtime()
	{
		UnsubscribeRealtime();
		var rt = RealtimeMatchClient.Instance;
		if (rt == null) return;
		rt.MatchAcceptProgress += OnRealtimeAcceptProgress;
		rt.MatchCancelled += OnRealtimeMatchCancelled;
	}

	private void UnsubscribeRealtime()
	{
		var rt = RealtimeMatchClient.Instance;
		if (rt == null) return;
		rt.MatchAcceptProgress -= OnRealtimeAcceptProgress;
		rt.MatchCancelled -= OnRealtimeMatchCancelled;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;

		if (Visible && _rankedFlameLayer != null && _rankedFlameLayer.Visible && _bambooAtlas != null)
		{
			_bambooAnimElapsed += dt;
			int frame = Mathf.FloorToInt(_bambooAnimElapsed * BambooAnimFps) % BambooFrameCount;
			if (frame != _lastBambooFrame)
			{
				_lastBambooFrame = frame;
				SetBambooFrame(frame);
			}
		}

		if (!_isActive) return;

		_elapsed += dt;
		_remainingSeconds = Mathf.Max(0f, _remainingSeconds - dt);

		if (_timerProgress != null) _timerProgress.Value = _remainingSeconds;
		if (_timerLabel != null) _timerLabel.Text = $"{Mathf.CeilToInt(_remainingSeconds)}s";

		if (_isOnlineMode)
		{
			return;
		}

		bool allReady = true;
		for (int i = 0; i < _slots.Count; i++)
		{
			var slot = _slots[i];
			if (i > 0 && !slot.IsReady && _elapsed >= slot.AutoReadyAt)
			{
				SetSlotReady(slot, true);
			}
			if (!slot.IsReady) allReady = false;
		}

		if (allReady)
		{
			FinishAllReady();
			return;
		}

		if (_remainingSeconds <= 0f)
		{
			HandleTimeoutDecline();
		}
	}

	public void OpenForMatch(PlayMatchType playType, TeamMode teamMode, string mapId)
	{
		_isOnlineMode = false;
		_onlinePendingId = string.Empty;
		_onlinePlayers = new List<RealtimePlayerDto>();
		UnsubscribeRealtime();

		_playType = playType;
		_teamMode = teamMode;
		_mapId = string.IsNullOrEmpty(mapId) ? "map_cho_dau_moi" : mapId;
		_remainingSeconds = AcceptDurationSeconds;
		_elapsed = 0f;
		_selfReady = false;
		_isActive = true;

		var map = GameCatalog.FindMap(_mapId);
		bool isRanked = _playType == PlayMatchType.Ranked;
		ApplyModeVisuals(isRanked);

		if (_subLabel != null)
		{
			_subLabel.Text = $"{GameCatalog.GetPlayTypeShortLabel(_playType)} · {GameCatalog.GetTeamModeLabel(_teamMode)} · {map?.Name}";
		}

		if (_timerProgress != null)
		{
			_timerProgress.MaxValue = AcceptDurationSeconds;
			_timerProgress.Value = AcceptDurationSeconds;
		}
		if (_timerLabel != null) _timerLabel.Text = $"{Mathf.CeilToInt(AcceptDurationSeconds)}s";

		if (_readyBtn != null)
		{
			_readyBtn.Disabled = false;
			_readyBtn.Text = "Sẵn sàng";
			_readyBtn.Modulate = Colors.White;
		}

		BuildPlayerSlots();

		Visible = true;
		CallDeferred(CanvasItem.MethodName.MoveToFront);
		PlayDoorOpenAnimation();
	}

	public void OpenForOnlineMatch(
		string pendingId,
		PlayMatchType playType,
		TeamMode teamMode,
		string mapId,
		int timeoutSeconds,
		List<RealtimePlayerDto> players)
	{
		_isOnlineMode = true;
		_onlinePendingId = pendingId ?? string.Empty;
		_onlinePlayers = players ?? new List<RealtimePlayerDto>();
		SubscribeRealtime();

		_playType = playType;
		_teamMode = teamMode;
		_mapId = string.IsNullOrEmpty(mapId) ? "map_cho_dau_moi" : mapId;
		float duration = Mathf.Max(5f, timeoutSeconds);
		_remainingSeconds = duration;
		_elapsed = 0f;
		_selfReady = false;
		_isActive = true;

		var map = GameCatalog.FindMap(_mapId);
		bool isRanked = _playType == PlayMatchType.Ranked;
		ApplyModeVisuals(isRanked);

		if (_subLabel != null)
		{
			_subLabel.Text = $"{GameCatalog.GetPlayTypeShortLabel(_playType)} · {GameCatalog.GetTeamModeLabel(_teamMode)} · {map?.Name}";
		}

		if (_timerProgress != null)
		{
			_timerProgress.MaxValue = duration;
			_timerProgress.Value = duration;
		}
		if (_timerLabel != null) _timerLabel.Text = $"{Mathf.CeilToInt(duration)}s";

		if (_readyBtn != null)
		{
			_readyBtn.Disabled = false;
			_readyBtn.Text = "Sẵn sàng";
			_readyBtn.Modulate = Colors.White;
		}

		BuildPlayerSlots();

		Visible = true;
		CallDeferred(CanvasItem.MethodName.MoveToFront);
		PlayDoorOpenAnimation();
	}

	public void CloseFromServerBattleCreated()
	{
		UnsubscribeRealtime();
		_isActive = false;
		_isOnlineMode = false;
		_doorTween?.Kill();
		Visible = false;
	}

	private void OnRealtimeAcceptProgress(string pendingId, int acceptedCount, int totalCount)
	{
		if (!_isActive || !_isOnlineMode) return;
		if (!string.IsNullOrEmpty(_onlinePendingId) && pendingId != _onlinePendingId) return;

		int marked = 0;
		for (int i = 0; i < _slots.Count; i++)
		{
			if (_slots[i].IsReady) marked++;
		}
		for (int i = 0; i < _slots.Count && marked < acceptedCount; i++)
		{
			if (!_slots[i].IsReady)
			{
				SetSlotReady(_slots[i], true);
				marked++;
			}
		}

		if (_subLabel != null)
		{
			_subLabel.Text = $"Đã xác nhận {acceptedCount}/{totalCount} người chơi...";
		}
	}

	private void OnRealtimeMatchCancelled(string pendingId, string reason, bool declinedByMe)
	{
		if (!_isActive || !_isOnlineMode) return;
		UnsubscribeRealtime();
		_isActive = false;
		_isOnlineMode = false;
		CloseAnimated(() => EmitSignal(SignalName.MatchDeclined, declinedByMe));
	}

	private void ApplyModeVisuals(bool isRanked)
	{
		if (_titleLabel != null)
		{
			_titleLabel.Text = isRanked ? "Đã tìm thấy trận Xếp Hạng!" : "Đã tìm thấy trận!";
		}
		if (_centerCard != null && _cardStyleNormal != null && _cardStyleRanked != null)
		{
			_centerCard.AddThemeStyleboxOverride("panel", isRanked ? _cardStyleRanked : _cardStyleNormal);
		}
		if (_headerPanel != null && _headerStyleNormal != null && _headerStyleRanked != null)
		{
			_headerPanel.AddThemeStyleboxOverride("panel", isRanked ? _headerStyleRanked : _headerStyleNormal);
		}
		if (_timerProgress != null)
		{
			if (_progressBgNormal != null && _progressBgRanked != null)
			{
				_timerProgress.AddThemeStyleboxOverride("background", isRanked ? _progressBgRanked : _progressBgNormal);
			}
			if (_progressFillNormal != null && _progressFillRanked != null)
			{
				_timerProgress.AddThemeStyleboxOverride("fill", isRanked ? _progressFillRanked : _progressFillNormal);
			}
		}
		if (_timerLabel != null)
		{
			_timerLabel.AddThemeColorOverride("font_color", isRanked
				? new Color(1.0f, 0.88f, 0.44f, 1f)
				: new Color(0.24f, 0.18f, 0.14f, 1f));
		}

		if (_dimBackdrop != null)
		{
			// Chế độ Xếp Hạng phủ lớp xanh rêu rừng tre trầm (đúng tông ảnh mẫu) để tre xanh & nắng vàng hòa quyện
			_dimBackdrop.Color = isRanked
				? new Color(0.05f, 0.14f, 0.09f, 0.72f)
				: new Color(0.06f, 0.03f, 0.12f, 0.48f);
		}

		if (_windRaysMat != null)
		{
			Vector2 vpSize = GetViewportRect().Size;
			if (vpSize.Y > 1f)
			{
				_windRaysMat.SetShaderParameter("aspect_ratio", vpSize.X / vpSize.Y);
			}
		}

		if (_bambooAtlas != null)
		{
			_bambooAnimElapsed = 0f;
			_lastBambooFrame = 0;
			SetBambooFrame(0);
		}

		if (_rankedFlameLayer != null)
		{
			_rankedFlameLayer.Visible = isRanked;
			_rankedFlameLayer.Modulate = new Color(1f, 1f, 1f, 0f);
		}
		if (_emberSoftParticles != null) _emberSoftParticles.Emitting = isRanked;
		if (_emberSparkParticles != null) _emberSparkParticles.Emitting = isRanked;
	}

	private void SetBambooFrame(int frameIndex)
	{
		if (_bambooAtlas == null) return;
		int idx = Mathf.Clamp(frameIndex, 0, BambooFrameCount - 1);
		int col = idx % BambooCols;
		int row = idx / BambooCols;
		_bambooAtlas.Region = new Rect2(col * BambooFrameW, row * BambooFrameH, BambooFrameW, BambooFrameH);
	}

	private void PlayDoorOpenAnimation()
	{
		_doorTween?.Kill();

		if (_dimBackdrop != null) _dimBackdrop.Modulate = new Color(1, 1, 1, 0);
		if (_rankedFlameLayer != null && _rankedFlameLayer.Visible)
		{
			_rankedFlameLayer.Modulate = new Color(1, 1, 1, 0);
			if (_bambooWindRect != null)
			{
				_bambooWindRect.PivotOffset = GetViewportRect().Size * 0.5f;
				_bambooWindRect.Scale = new Vector2(1.05f, 1.05f);
			}
		}
		if (_centerCard != null)
		{
			_centerCard.PivotOffset = _centerCard.CustomMinimumSize * 0.5f;
			_centerCard.Scale = new Vector2(0.86f, 0.86f);
			_centerCard.Modulate = new Color(1, 1, 1, 0);
		}
		if (_doorLayer != null) _doorLayer.Visible = true;
		if (_leftDoor != null)
		{
			_leftDoor.AnchorLeft = 0f;
			_leftDoor.AnchorRight = 0.5f;
		}
		if (_rightDoor != null)
		{
			_rightDoor.AnchorLeft = 0.5f;
			_rightDoor.AnchorRight = 1.0f;
		}

		_doorTween = CreateTween().SetParallel(true);
		if (_dimBackdrop != null)
		{
			_doorTween.TweenProperty(_dimBackdrop, "modulate:a", 1f, 0.36f);
		}
		if (_rankedFlameLayer != null && _rankedFlameLayer.Visible)
		{
			_doorTween.TweenProperty(_rankedFlameLayer, "modulate:a", 1f, 0.48f)
				.SetDelay(0.16f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
			if (_bambooWindRect != null)
			{
				_doorTween.TweenProperty(_bambooWindRect, "scale", Vector2.One, 0.62f)
					.SetDelay(0.16f)
					.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			}
		}
		if (_leftDoor != null)
		{
			_doorTween.TweenProperty(_leftDoor, "anchor_left", -0.55f, 0.85f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			_doorTween.TweenProperty(_leftDoor, "anchor_right", -0.05f, 0.85f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		}
		if (_rightDoor != null)
		{
			_doorTween.TweenProperty(_rightDoor, "anchor_left", 1.05f, 0.85f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
			_doorTween.TweenProperty(_rightDoor, "anchor_right", 1.55f, 0.85f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		}
		if (_centerCard != null)
		{
			_doorTween.TweenProperty(_centerCard, "modulate:a", 1f, 0.38f).SetDelay(0.24f);
			_doorTween.TweenProperty(_centerCard, "scale", Vector2.One, 0.52f).SetDelay(0.24f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		}
	}

	private void BuildPlayerSlots()
	{
		_slots.Clear();
		if (_playersHBox == null) return;
		foreach (Node child in _playersHBox.GetChildren())
		{
			child.QueueFree();
		}

		int totalPlayers = _isOnlineMode && _onlinePlayers.Count > 0
			? _onlinePlayers.Count
			: (_teamMode == TeamMode.Duo2v2 ? 4 : 2);
		bool isRanked = _playType == PlayMatchType.Ranked;
		string[] demoNames = _playType == PlayMatchType.Bot
			? new[] { "Bạn", "Bot #1", "Bot #2", "Bot #3" }
			: new[] { "Bạn", "Đối thủ 1", "Đồng đội", "Đối thủ 2" };
		string selfId = RealtimeMatchClient.Instance?.SelfPlayerId ?? string.Empty;

		for (int i = 0; i < totalPlayers; i++)
		{
			string displayName;
			if (_isOnlineMode && i < _onlinePlayers.Count)
			{
				var p = _onlinePlayers[i];
				bool isMe = !string.IsNullOrEmpty(selfId) && p.Id == selfId;
				displayName = isMe ? $"{p.DisplayName} (Bạn)" : p.DisplayName;
			}
			else
			{
				displayName = i < demoNames.Length ? demoNames[i] : $"Người chơi {i + 1}";
			}
			var card = new PanelContainer
			{
				CustomMinimumSize = new Vector2(totalPlayers == 4 ? 168 : 230, 175),
				SizeFlagsVertical = SizeFlags.ShrinkCenter
			};
			card.AddThemeStyleboxOverride("panel", MakeSlotStyle(false, isRanked));

			var margin = new MarginContainer();
			margin.AddThemeConstantOverride("margin_left", 12);
			margin.AddThemeConstantOverride("margin_top", 14);
			margin.AddThemeConstantOverride("margin_right", 12);
			margin.AddThemeConstantOverride("margin_bottom", 12);
			card.AddChild(margin);

			var vbox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			vbox.AddThemeConstantOverride("separation", 8);
			margin.AddChild(vbox);

			if (TexAvatar != null)
			{
				vbox.AddChild(new TextureRect
				{
					Texture = TexAvatar,
					CustomMinimumSize = new Vector2(68, 68),
					SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
					ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
					StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
					MouseFilter = MouseFilterEnum.Ignore
				});
			}

			var nameLbl = new Label
			{
				Text = displayName,
				HorizontalAlignment = HorizontalAlignment.Center,
				ClipText = true
			};
			if (OrcishFont != null) nameLbl.AddThemeFontOverride("font", OrcishFont);
			nameLbl.AddThemeFontSizeOverride("font_size", 24);
			nameLbl.AddThemeColorOverride("font_color", isRanked
				? new Color(1.0f, 0.96f, 0.88f, 1f)
				: new Color(0.22f, 0.16f, 0.12f, 1f));
			vbox.AddChild(nameLbl);

			var statusLbl = new Label
			{
				Text = "Đang chờ...",
				HorizontalAlignment = HorizontalAlignment.Center
			};
			if (OrcishFont != null) statusLbl.AddThemeFontOverride("font", OrcishFont);
			statusLbl.AddThemeFontSizeOverride("font_size", 22);
			statusLbl.AddThemeColorOverride("font_color", isRanked
				? new Color(0.95f, 0.80f, 0.56f, 0.92f)
				: new Color(0.56f, 0.48f, 0.40f, 1f));
			vbox.AddChild(statusLbl);

			_playersHBox.AddChild(card);

			_slots.Add(new PlayerSlotWidget
			{
				Card = card,
				StatusLabel = statusLbl,
				IsReady = false,
				AutoReadyAt = _playType == PlayMatchType.Bot ? 0.35f + i * 0.25f : 0.7f + i * 0.55f
			});
		}
	}

	private void OnReadyPressed()
	{
		if (!_isActive || _selfReady) return;
		_selfReady = true;

		if (_isOnlineMode)
		{
			string selfId = RealtimeMatchClient.Instance?.SelfPlayerId ?? string.Empty;
			int selfIdx = _onlinePlayers.FindIndex(p => !string.IsNullOrEmpty(selfId) && p.Id == selfId);
			if (selfIdx >= 0 && selfIdx < _slots.Count) SetSlotReady(_slots[selfIdx], true);
			else if (_slots.Count > 0) SetSlotReady(_slots[0], true);

			RealtimeMatchClient.Instance?.SendMatchAccept(_onlinePendingId);
		}
		else if (_slots.Count > 0)
		{
			SetSlotReady(_slots[0], true);
		}

		if (_readyBtn != null)
		{
			_readyBtn.Disabled = true;
			_readyBtn.Text = "Đã sẵn sàng";
			_readyBtn.Modulate = new Color(0.86f, 0.96f, 0.90f, 0.9f);
		}
	}

	private void HandleTimeoutDecline()
	{
		if (!_isActive) return;
		_isActive = false;
		bool selfTimedOut = !_selfReady;
		CloseAnimated(() => EmitSignal(SignalName.MatchDeclined, selfTimedOut));
	}

	private void FinishAllReady()
	{
		if (!_isActive) return;
		_isActive = false;
		CloseAnimated(() => EmitSignal(SignalName.AllPlayersReady, (int)_playType, (int)_teamMode, _mapId));
	}

	private void CloseAnimated(System.Action onClosed)
	{
		if (_emberSoftParticles != null) _emberSoftParticles.Emitting = false;
		if (_emberSparkParticles != null) _emberSparkParticles.Emitting = false;

		_doorTween?.Kill();
		_doorTween = CreateTween().SetParallel(true);
		if (_dimBackdrop != null) _doorTween.TweenProperty(_dimBackdrop, "modulate:a", 0f, 0.18f);
		if (_rankedFlameLayer != null && _rankedFlameLayer.Visible)
		{
			_doorTween.TweenProperty(_rankedFlameLayer, "modulate:a", 0f, 0.18f);
		}
		if (_centerCard != null)
		{
			_doorTween.TweenProperty(_centerCard, "modulate:a", 0f, 0.16f);
			_doorTween.TweenProperty(_centerCard, "scale", new Vector2(0.92f, 0.92f), 0.18f);
		}
		_doorTween.Chain().TweenCallback(Callable.From(() =>
		{
			if (_rankedFlameLayer != null) _rankedFlameLayer.Visible = false;
			Visible = false;
			onClosed?.Invoke();
		}));
	}

	private void SetSlotReady(PlayerSlotWidget slot, bool ready)
	{
		bool isRanked = _playType == PlayMatchType.Ranked;
		slot.IsReady = ready;
		if (slot.Card != null) slot.Card.AddThemeStyleboxOverride("panel", MakeSlotStyle(ready, isRanked));
		if (slot.StatusLabel != null)
		{
			slot.StatusLabel.Text = ready ? "Sẵn sàng!" : "Đang chờ...";
			Color col = isRanked
				? (ready ? new Color(0.42f, 0.96f, 0.64f, 1f) : new Color(0.95f, 0.80f, 0.56f, 0.92f))
				: (ready ? new Color(0.12f, 0.56f, 0.34f, 1f) : new Color(0.56f, 0.48f, 0.40f, 1f));
			slot.StatusLabel.AddThemeColorOverride("font_color", col);
		}
	}

	private static StyleBoxFlat MakeSlotStyle(bool ready, bool isRanked)
	{
		if (isRanked)
		{
			return new StyleBoxFlat
			{
				BgColor = ready ? new Color(0.12f, 0.34f, 0.24f, 0.96f) : new Color(0.28f, 0.11f, 0.24f, 0.95f),
				BorderWidthLeft = 3,
				BorderWidthTop = 3,
				BorderWidthRight = 3,
				BorderWidthBottom = 3,
				BorderColor = ready ? new Color(0.42f, 0.96f, 0.64f, 1f) : new Color(0.86f, 0.58f, 0.28f, 0.82f),
				CornerRadiusTopLeft = 14,
				CornerRadiusTopRight = 14,
				CornerRadiusBottomRight = 14,
				CornerRadiusBottomLeft = 14
			};
		}

		return new StyleBoxFlat
		{
			BgColor = ready ? new Color(0.89f, 0.98f, 0.92f, 1f) : new Color(0.99f, 0.97f, 0.93f, 1f),
			BorderWidthLeft = 3,
			BorderWidthTop = 3,
			BorderWidthRight = 3,
			BorderWidthBottom = 3,
			BorderColor = ready ? new Color(0.16f, 0.65f, 0.42f, 1f) : new Color(0.76f, 0.70f, 0.60f, 0.85f),
			CornerRadiusTopLeft = 14,
			CornerRadiusTopRight = 14,
			CornerRadiusBottomRight = 14,
			CornerRadiusBottomLeft = 14
		};
	}
}
