using System.Collections.Generic;
using Godot;
using MarketMobile.Core;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Popup Xác nhận Trận đấu (Phần 2):
/// - Chạy hiệu ứng mở 2 cánh cửa từ giữa màn hình sang 2 bên bằng Tween.
/// - Hiển thị thanh người chơi 2 bên (trái: Bạn/Đồng đội, phải: Đối thủ) với avatar tròn, huy hiệu rank, trạng thái chờ/sẵn sàng.
/// - Đồng hồ tròn đếm ngược 10s với vòng tiến độ vàng phát sáng + huy hiệu VS ở giữa, nút Sẵn sàng bên dưới.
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
		public string PlayerId;
		public Control Root;
		public TextureRect BarBg;
		public TextureRect AvatarFrame;
		public TextureRect ReadyCheckBadge;
		public Label StatusLabel;
		public bool IsLeftSide;
		public bool IsReady;
		public float AutoReadyAt;
	}

	private const float AcceptDurationSeconds = 10f;
	private const float BambooAnimFps = 16.0f;
	private const int BambooFrameCount = 32;
	private const int BambooCols = 4;
	private const int BambooFrameW = 640;
	private const int BambooFrameH = 360;

	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/Nunito-ExtraBold.ttf");
	private static readonly Texture2D TexAvatar = GD.Load<Texture2D>("res://assets/sprites/icons/avatar_character.png");
	private static readonly Texture2D TexBarWaiting = GD.Load<Texture2D>("res://assets/sprites/ui/match_found/02_PlayerBars/bar_player_waiting.png");
	private static readonly Texture2D TexBarReady = GD.Load<Texture2D>("res://assets/sprites/ui/match_found/02_PlayerBars/bar_player_ready.png");
	private static readonly Texture2D TexAvatarFrameWaiting = GD.Load<Texture2D>("res://assets/sprites/ui/match_found/02_PlayerBars/avatar_frame_waiting.png");
	private static readonly Texture2D TexAvatarFrameReady = GD.Load<Texture2D>("res://assets/sprites/ui/match_found/02_PlayerBars/avatar_frame_ready.png");
	private static readonly Texture2D TexBadgeReadyCheck = GD.Load<Texture2D>("res://assets/sprites/ui/match_found/02_PlayerBars/badge_ready_check.png");

	private ColorRect _dimBackdrop;
	private Control _rankedFlameLayer;
	private ColorRect _windRaysRect;
	private ShaderMaterial _windRaysMat;
	private TextureRect _bambooWindRect;
	private AtlasTexture _bambooAtlas;
	private CpuParticles2D _emberSoftParticles;
	private CpuParticles2D _emberSparkParticles;

	private Control _centerCard;
	private Label _titleLabel;
	private Label _subLabel;
	private VBoxContainer _leftTeamVBox;
	private VBoxContainer _rightTeamVBox;
	private TextureRect _timerGlowAura;
	private TextureProgressBar _timerProgress;
	private Label _timerLabel;
	private Button _readyBtn;
	private Control _doorLayer;
	private Panel _leftDoor;
	private Panel _rightDoor;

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
	private int _lastUrgentCountdownSec = -1;
	private float _readyBtnPulseTime = 0f;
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

		_centerCard = GetNodeOrNull<Control>("Center/CenterCard");
		_titleLabel = GetNodeOrNull<Label>("Center/CenterCard/TitlePlaque/TitleLabel");
		_subLabel = GetNodeOrNull<Label>("Center/CenterCard/SubPillCenter/SubPill/SubLabel");
		_leftTeamVBox = GetNodeOrNull<VBoxContainer>("Center/CenterCard/LeftTeamVBox");
		_rightTeamVBox = GetNodeOrNull<VBoxContainer>("Center/CenterCard/RightTeamVBox");
		_timerGlowAura = GetNodeOrNull<TextureRect>("Center/CenterCard/CenterTimerCluster/TimerGlowAura");
		_timerProgress = GetNodeOrNull<TextureProgressBar>("Center/CenterCard/CenterTimerCluster/TimerProgressRadial");
		_timerLabel = GetNodeOrNull<Label>("Center/CenterCard/CenterTimerCluster/TimerLabel");
		_readyBtn = GetNodeOrNull<Button>("Center/CenterCard/ReadyBtn");
		_doorLayer = GetNodeOrNull<Control>("DoorLayer");
		_leftDoor = GetNodeOrNull<Panel>("DoorLayer/LeftDoor");
		_rightDoor = GetNodeOrNull<Panel>("DoorLayer/RightDoor");

		if (_readyBtn != null) _readyBtn.Pressed += OnReadyPressed;

		UIButtonHelper.AttachToAllButtons(this);
		Visible = false;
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

		if (Visible && _timerGlowAura != null)
		{
			_timerGlowAura.RotationDegrees = (_timerGlowAura.RotationDegrees + dt * 18f) % 360f;
		}

		if (!_isActive) return;

		_elapsed += dt;
		_remainingSeconds = Mathf.Max(0f, _remainingSeconds - dt);

		if (_timerProgress != null) _timerProgress.Value = _remainingSeconds;
		if (_timerLabel != null)
		{
			int sec = Mathf.CeilToInt(_remainingSeconds);
			_timerLabel.Text = $"{sec}s";
			_timerLabel.AddThemeColorOverride("font_color", sec <= 3
				? new Color(1f, 0.45f, 0.36f, 1f)
				: new Color(1f, 0.98f, 0.92f, 1f));

			if (sec <= 3 && sec > 0 && sec != _lastUrgentCountdownSec && !_selfReady)
			{
				AudioManager.Instance?.PlaySfx("tick", -10f, 0f);
				_lastUrgentCountdownSec = sec;
				MobileUiHelper.HapticLight();
				_timerLabel.PivotOffset = _timerLabel.Size * 0.5f;
				_timerLabel.Scale = new Vector2(1.24f, 1.24f);
				var pulse = _timerLabel.CreateTween();
				pulse.TweenProperty(_timerLabel, "scale", Vector2.One, 0.24f)
					.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			}
		}

		if (_readyBtn != null && !_selfReady && !_readyBtn.Disabled && !_readyBtn.IsPressed())
		{
			_readyBtnPulseTime += dt * 4.2f;
			float wave = 0.5f + 0.5f * Mathf.Sin(_readyBtnPulseTime);
			_readyBtn.PivotOffset = _readyBtn.Size * 0.5f;
			float sc = 1.0f + 0.032f * wave;
			_readyBtn.Scale = new Vector2(sc, sc);
		}
		else if (_readyBtn != null && (_selfReady || _readyBtn.Disabled) && _readyBtn.Scale != Vector2.One)
		{
			_readyBtn.Scale = Vector2.One;
		}

		if (_isOnlineMode)
		{
			// Watchdog an toàn: nếu mất mạng giữa lúc đếm ngược và không nhận được match_cancelled từ server, tự đóng tránh kẹt 0s vĩnh viễn
			if (_remainingSeconds <= -4.0f)
			{
				UnsubscribeRealtime();
				_isActive = false;
				_isOnlineMode = false;
				CloseAnimated(() => EmitSignal(SignalName.MatchDeclined, !_selfReady));
			}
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
		_mapId = GameCatalog.ResolveMapForMode(mapId, teamMode, playType).Id;
		_remainingSeconds = AcceptDurationSeconds;
		_elapsed = 0f;
		_selfReady = false;
		_isActive = true;
		_lastUrgentCountdownSec = -1;
		_readyBtnPulseTime = 0f;
		MobileUiHelper.HapticHeavy();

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
		if (_timerLabel != null)
		{
			_timerLabel.Text = $"{Mathf.CeilToInt(AcceptDurationSeconds)}s";
			_timerLabel.AddThemeColorOverride("font_color", new Color(1f, 0.98f, 0.92f, 1f));
		}

		if (_readyBtn != null)
		{
			_readyBtn.Disabled = false;
			_readyBtn.Text = "Sẵn sàng";
			_readyBtn.Modulate = Colors.White;
		}

		BuildPlayerSlots();

		Visible = true;
		CallDeferred(CanvasItem.MethodName.MoveToFront);
		AudioManager.Instance?.PlaySfx("match", -7f, 0f);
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
		_mapId = GameCatalog.ResolveMapForMode(mapId, teamMode, playType).Id;
		float duration = Mathf.Max(5f, timeoutSeconds);
		_remainingSeconds = duration;
		_elapsed = 0f;
		_selfReady = false;
		_isActive = true;
		_lastUrgentCountdownSec = -1;
		_readyBtnPulseTime = 0f;
		MobileUiHelper.HapticHeavy();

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
		AudioManager.Instance?.PlaySfx("match", -7f, 0f);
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

		// Ô 0 luôn là bản thân người chơi: tuyệt đối KHÔNG tô xanh ô 0 khi đối thủ bấm Sẵn sàng trước
		if (_slots.Count > 0 && _selfReady && !_slots[0].IsReady)
		{
			SetSlotReady(_slots[0], true);
		}

		int othersTarget = Mathf.Max(0, acceptedCount - (_selfReady ? 1 : 0));
		int othersMarked = 0;
		for (int i = 1; i < _slots.Count; i++)
		{
			if (_slots[i].IsReady) othersMarked++;
		}
		for (int i = 1; i < _slots.Count && othersMarked < othersTarget; i++)
		{
			if (!_slots[i].IsReady)
			{
				SetSlotReady(_slots[i], true);
				othersMarked++;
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

		if (_dimBackdrop != null)
		{
			_dimBackdrop.Color = isRanked
				? new Color(0.05f, 0.14f, 0.09f, 0.72f)
				: new Color(0.05f, 0.08f, 0.14f, 0.62f);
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
		if (_leftTeamVBox != null)
		{
			foreach (Node child in _leftTeamVBox.GetChildren()) child.QueueFree();
		}
		if (_rightTeamVBox != null)
		{
			foreach (Node child in _rightTeamVBox.GetChildren()) child.QueueFree();
		}

		bool isDuo = _teamMode == TeamMode.Duo2v2 || (_isOnlineMode && _onlinePlayers.Count > 2);
		bool isRanked = _playType == PlayMatchType.Ranked;
		var data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		Texture2D defaultRankBadgeTex = null;
		if (isRanked)
		{
			int rankIdx = Mathf.Clamp(data?.CurrentSeasonRankIndex ?? 5, 0, ProfileModal.RankTiers.Length - 1);
			defaultRankBadgeTex = GD.Load<Texture2D>(ProfileModal.RankTiers[rankIdx].TexturePath);
		}

		// Giữ đúng tỉ lệ gốc bar_player_waiting/ready (612x186 ≈ 3.2903) để vòng tròn avatar không bị kéo méo hình bầu dục ở 2v2
		float barH = isDuo ? 126f : 146f;
		float barW = isDuo ? Mathf.Round(barH * (612f / 186f)) : 480f;

		if (_leftTeamVBox != null)
		{
			_leftTeamVBox.AddThemeConstantOverride("separation", isDuo ? 12 : 14);
			_leftTeamVBox.OffsetTop = isDuo ? 182f : 186f;
			_leftTeamVBox.OffsetBottom = isDuo ? 458f : 456f;
			_leftTeamVBox.OffsetLeft = isDuo ? 116f : 112f;
			_leftTeamVBox.OffsetRight = (isDuo ? 116f : 112f) + barW;
		}
		if (_rightTeamVBox != null)
		{
			_rightTeamVBox.AddThemeConstantOverride("separation", isDuo ? 12 : 14);
			_rightTeamVBox.OffsetTop = isDuo ? 182f : 186f;
			_rightTeamVBox.OffsetBottom = isDuo ? 458f : 456f;
			float rightEdge = isDuo ? 1124f : 1128f;
			_rightTeamVBox.OffsetLeft = rightEdge - barW;
			_rightTeamVBox.OffsetRight = rightEdge;
		}

		if (_isOnlineMode && _onlinePlayers.Count > 0)
		{
			string selfId = RealtimeMatchClient.Instance?.SelfPlayerId ?? string.Empty;
			RealtimePlayerDto selfPlayer = null;
			foreach (var p in _onlinePlayers)
			{
				if (!string.IsNullOrEmpty(selfId) && p.Id == selfId)
				{
					selfPlayer = p;
					break;
				}
			}

			int myTeam = selfPlayer?.Team ?? (RealtimeMatchClient.Instance?.ActiveYourTeam ?? 1);
			var leftPlayers = new List<RealtimePlayerDto>();
			var rightPlayers = new List<RealtimePlayerDto>();

			if (selfPlayer != null) leftPlayers.Add(selfPlayer);
			foreach (var p in _onlinePlayers)
			{
				if (selfPlayer != null && p.Id == selfPlayer.Id) continue;
				if (p.Team == myTeam) leftPlayers.Add(p);
				else rightPlayers.Add(p);
			}

			// Nếu dữ liệu team chưa phân bổ rõ (ví dụ tất cả cùng team 0), chia đều 2 bên
			if (rightPlayers.Count == 0 && leftPlayers.Count > 1)
			{
				int half = (leftPlayers.Count + 1) / 2;
				for (int i = leftPlayers.Count - 1; i >= half; i--)
				{
					rightPlayers.Insert(0, leftPlayers[i]);
					leftPlayers.RemoveAt(i);
				}
			}

			foreach (var p in leftPlayers)
			{
				bool isMe = !string.IsNullOrEmpty(selfId) && p.Id == selfId;
				string name = string.IsNullOrWhiteSpace(p.DisplayName)
					? (isMe ? "Bạn" : "Đồng đội")
					: (isMe ? $"{p.DisplayName} (Bạn)" : p.DisplayName);
				Texture2D badge = isRanked
					? GD.Load<Texture2D>(ProfileModal.RankTiers[Mathf.Clamp(p.RankTier, 0, ProfileModal.RankTiers.Length - 1)].TexturePath)
					: null;
				var slot = CreatePlayerBarWidget(name, isLeftSide: true, barW, barH, badge, autoReadyAt: 0f,
					avatarTex: PlayerAvatarCatalog.GetTexture(p.AvatarStyleIndex), playerId: p.Id);
				_leftTeamVBox?.AddChild(slot.Root);
				_slots.Add(slot);
			}

			foreach (var p in rightPlayers)
			{
				string name = string.IsNullOrWhiteSpace(p.DisplayName) ? "Đối thủ" : p.DisplayName;
				Texture2D badge = isRanked
					? GD.Load<Texture2D>(ProfileModal.RankTiers[Mathf.Clamp(p.RankTier, 0, ProfileModal.RankTiers.Length - 1)].TexturePath)
					: null;
				var slot = CreatePlayerBarWidget(name, isLeftSide: false, barW, barH, badge, autoReadyAt: 0f,
					avatarTex: PlayerAvatarCatalog.GetTexture(p.AvatarStyleIndex), playerId: p.Id);
				_rightTeamVBox?.AddChild(slot.Root);
				_slots.Add(slot);
			}
			return;
		}

		if (_playType == PlayMatchType.Bot)
		{
			GameCatalog.RollBotParticipantsForMatch();
		}

		// Slot 0: Bạn (bên trái)
		var selfSlot = CreatePlayerBarWidget("Bạn", isLeftSide: true, barW, barH, defaultRankBadgeTex, autoReadyAt: 0f,
			avatarTex: PlayerAvatarCatalog.GetTexture(data?.AvatarStyleIndex ?? 0));
		_leftTeamVBox?.AddChild(selfSlot.Root);
		_slots.Add(selfSlot);

		if (isDuo)
		{
			string mateName = _playType == PlayMatchType.Bot ? GameCatalog.GetActiveBotAllyName() : "Đồng đội";
			var mateSlot = CreatePlayerBarWidget(mateName, isLeftSide: true, barW, barH, defaultRankBadgeTex,
				autoReadyAt: _playType == PlayMatchType.Bot ? 0.55f : 1.05f,
				avatarTex: _playType == PlayMatchType.Bot ? PlayerAvatarCatalog.GetTexture(GameCatalog.GetActiveBotAllyAvatar()) : null);
			_leftTeamVBox?.AddChild(mateSlot.Root);
			_slots.Add(mateSlot);
		}

		string opp1Name = _playType == PlayMatchType.Bot ? GameCatalog.GetActiveBotEnemyName(0) : "Đối thủ 1";
		var opp1Slot = CreatePlayerBarWidget(opp1Name, isLeftSide: false, barW, barH, defaultRankBadgeTex,
			autoReadyAt: _playType == PlayMatchType.Bot ? 0.45f : 0.85f,
			avatarTex: _playType == PlayMatchType.Bot ? PlayerAvatarCatalog.GetTexture(GameCatalog.GetActiveBotEnemyAvatar(0)) : null);
		_rightTeamVBox?.AddChild(opp1Slot.Root);
		_slots.Add(opp1Slot);

		if (isDuo)
		{
			string opp2Name = _playType == PlayMatchType.Bot ? GameCatalog.GetActiveBotEnemyName(1) : "Đối thủ 2";
			var opp2Slot = CreatePlayerBarWidget(opp2Name, isLeftSide: false, barW, barH, defaultRankBadgeTex,
				autoReadyAt: _playType == PlayMatchType.Bot ? 0.80f : 1.55f,
				avatarTex: _playType == PlayMatchType.Bot ? PlayerAvatarCatalog.GetTexture(GameCatalog.GetActiveBotEnemyAvatar(1)) : null);
			_rightTeamVBox?.AddChild(opp2Slot.Root);
			_slots.Add(opp2Slot);
		}
	}

	private static PlayerSlotWidget CreatePlayerBarWidget(
		string playerName,
		bool isLeftSide,
		float barW,
		float barH,
		Texture2D rankBadgeTex,
		float autoReadyAt,
		Texture2D avatarTex = null,
		string playerId = null)
	{
		var root = new Control
		{
			CustomMinimumSize = new Vector2(barW, barH),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};

		// Thanh nền: bar_player_waiting có vòng tròn bên TRÁI, bar_player_ready có vòng tròn bên PHẢI
		var barBg = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			FlipH = !isLeftSide,
			MouseFilter = MouseFilterEnum.Ignore,
			Texture = TexBarWaiting
		};
		barBg.SetAnchorsPreset(LayoutPreset.FullRect);
		root.AddChild(barBg);

		// Avatar tròn lồng chính giữa vòng tròn socket ở đầu ngoài của thanh
		// bar_player_waiting/ready (612x186) có vòng tròn đường kính 174px tâm tại (93, 93)
		float ringCenterY = barH * 0.5f;
		float ringCenterX = isLeftSide ? (barH * 0.5f) : (barW - barH * 0.5f);
		float ringDiam = barH * (174f / 186f);
		float innerDiam = ringDiam * 0.80f;

		var avatarClip = new Panel
		{
			ClipChildren = ClipChildrenMode.Only,
			MouseFilter = MouseFilterEnum.Ignore
		};
		int cornerRad = Mathf.CeilToInt(innerDiam * 0.5f);
		avatarClip.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.28f, 0.24f, 0.44f, 1f),
			CornerRadiusTopLeft = cornerRad,
			CornerRadiusTopRight = cornerRad,
			CornerRadiusBottomRight = cornerRad,
			CornerRadiusBottomLeft = cornerRad
		});
		PlaceRect(avatarClip, ringCenterX - innerDiam * 0.5f, ringCenterY - innerDiam * 0.5f, innerDiam, innerDiam);
		root.AddChild(avatarClip);

		var resolvedAvatar = avatarTex ?? TexAvatar;
		if (resolvedAvatar != null)
		{
			var avatarNode = new TextureRect
			{
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
				MouseFilter = MouseFilterEnum.Ignore,
				Texture = resolvedAvatar
			};
			avatarNode.SetAnchorsPreset(LayoutPreset.FullRect);
			avatarClip.AddChild(avatarNode);
		}

		// Viền tròn vàng (chờ) / xanh ngọc (sẵn sàng) chồng khít lên vòng tròn trên thanh
		var avatarFrame = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore,
			Texture = TexAvatarFrameWaiting
		};
		PlaceRect(avatarFrame, ringCenterX - ringDiam * 0.5f, ringCenterY - ringDiam * 0.5f, ringDiam, ringDiam);
		root.AddChild(avatarFrame);

		// Huy hiệu Rank nhỏ gắn góc trên vòng tròn avatar (nếu đánh Xếp Hạng)
		if (rankBadgeTex != null)
		{
			float rankSz = barH * 0.34f;
			float rankX = isLeftSide
				? (ringCenterX + ringDiam * 0.5f - rankSz * 0.72f)
				: (ringCenterX - ringDiam * 0.5f - rankSz * 0.28f);
			float rankY = ringCenterY - ringDiam * 0.5f - rankSz * 0.08f;
			var rankIcon = new TextureRect
			{
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				MouseFilter = MouseFilterEnum.Ignore,
				Texture = rankBadgeTex
			};
			PlaceRect(rankIcon, rankX, rankY, rankSz, rankSz);
			root.AddChild(rankIcon);
		}

		// Dấu tick xanh nhỏ ở góc dưới phải vòng tròn avatar khi đã sẵn sàng
		float checkSz = barH * 0.30f;
		float checkX = ringCenterX + ringDiam * 0.5f - checkSz * 0.84f;
		float checkY = ringCenterY + ringDiam * 0.5f - checkSz * 0.88f;
		var readyCheckBadge = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			MouseFilter = MouseFilterEnum.Ignore,
			Visible = false,
			Texture = TexBadgeReadyCheck
		};
		PlaceRect(readyCheckBadge, checkX, checkY, checkSz, checkSz);
		root.AddChild(readyCheckBadge);

		// Khối chữ tên + trạng thái nằm giữa phần thanh ngang (tự co giãn theo barW, dùng TrimEllipsis để không cắt dở chữ)
		float tipMargin = barW * 0.145f;
		float textLeft = isLeftSide ? (ringCenterX + ringDiam * 0.5f + 12f) : tipMargin;
		float textRight = isLeftSide ? (barW - tipMargin) : (ringCenterX - ringDiam * 0.5f - 12f);
		var textVBox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		PlaceRect(textVBox, textLeft, 10f, Mathf.Max(120f, textRight - textLeft), barH - 20f);
		textVBox.AddThemeConstantOverride("separation", 2);
		root.AddChild(textVBox);

		var hAlign = isLeftSide ? HorizontalAlignment.Left : HorizontalAlignment.Right;

		var nameLbl = new Label
		{
			Text = playerName,
			HorizontalAlignment = hAlign,
			ClipText = true,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (OrcishFont != null) nameLbl.AddThemeFontOverride("font", OrcishFont);
		nameLbl.AddThemeFontSizeOverride("font_size", barH > 135f ? 32 : 25);
		nameLbl.AddThemeColorOverride("font_color", new Color(1f, 0.99f, 0.95f, 1f));
		nameLbl.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.12f, 0.12f, 0.92f));
		nameLbl.AddThemeConstantOverride("outline_size", 4);
		textVBox.AddChild(nameLbl);

		var statusLbl = new Label
		{
			Text = "Đang chờ...",
			HorizontalAlignment = hAlign,
			ClipText = true,
			TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (OrcishFont != null) statusLbl.AddThemeFontOverride("font", OrcishFont);
		statusLbl.AddThemeFontSizeOverride("font_size", barH > 135f ? 25 : 21);
		statusLbl.AddThemeColorOverride("font_color", new Color(0.92f, 0.94f, 0.88f, 0.92f));
		statusLbl.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.12f, 0.12f, 0.85f));
		statusLbl.AddThemeConstantOverride("outline_size", 3);
		textVBox.AddChild(statusLbl);

		return new PlayerSlotWidget
		{
			PlayerId = playerId,
			Root = root,
			BarBg = barBg,
			AvatarFrame = avatarFrame,
			ReadyCheckBadge = readyCheckBadge,
			StatusLabel = statusLbl,
			IsLeftSide = isLeftSide,
			IsReady = false,
			AutoReadyAt = autoReadyAt
		};
	}

	private static void PlaceRect(Control ctrl, float x, float y, float w, float h)
	{
		ctrl.SetAnchorsPreset(LayoutPreset.TopLeft);
		ctrl.OffsetLeft = x;
		ctrl.OffsetTop = y;
		ctrl.OffsetRight = x + w;
		ctrl.OffsetBottom = y + h;
		ctrl.CustomMinimumSize = new Vector2(w, h);
	}

	private void OnReadyPressed()
	{
		if (!_isActive || _selfReady) return;
		AudioManager.Instance?.PlaySfx("ready", -10f, 0f);
		_selfReady = true;
		MobileUiHelper.HapticMedium();

		if (_isOnlineMode)
		{
			string selfId = RealtimeMatchClient.Instance?.SelfPlayerId ?? string.Empty;
			int selfIdx = _slots.FindIndex(s => !string.IsNullOrEmpty(selfId) && s.PlayerId == selfId);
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

	private static void SetSlotReady(PlayerSlotWidget slot, bool ready)
	{
		slot.IsReady = ready;

		if (slot.BarBg != null)
		{
			// bar_player_waiting gốc hướng TRÁI, bar_player_ready gốc hướng PHẢI
			slot.BarBg.Texture = ready ? TexBarReady : TexBarWaiting;
			slot.BarBg.FlipH = ready ? slot.IsLeftSide : !slot.IsLeftSide;
		}
		if (slot.AvatarFrame != null)
		{
			slot.AvatarFrame.Texture = ready ? TexAvatarFrameReady : TexAvatarFrameWaiting;
		}
		if (slot.ReadyCheckBadge != null)
		{
			slot.ReadyCheckBadge.Visible = ready;
			if (ready)
			{
				slot.ReadyCheckBadge.PivotOffset = slot.ReadyCheckBadge.CustomMinimumSize * 0.5f;
				slot.ReadyCheckBadge.Scale = new Vector2(0.5f, 0.5f);
				var tw = slot.ReadyCheckBadge.CreateTween();
				tw.TweenProperty(slot.ReadyCheckBadge, "scale", Vector2.One, 0.22f)
					.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			}
		}
		if (slot.StatusLabel != null)
		{
			slot.StatusLabel.Text = ready ? "Sẵn sàng!" : "Đang chờ...";
			slot.StatusLabel.AddThemeColorOverride("font_color", ready
				? new Color(0.62f, 1.0f, 0.72f, 1f)
				: new Color(0.92f, 0.94f, 0.88f, 0.92f));
		}
	}
}
