using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.Gameplay;
using MarketMobile.Utils;

namespace MarketMobile.UI;

public partial class MatchLoadingScreen : Control
{
	private sealed class LoadingPlayerCard
	{
		public Button RootBtn;
		public Control FrontView;
		public Control BackView;
		public Label PercentLabel;
		public TextureProgressBar CardProgress;
		public bool IsFlipped;
		public bool IsSelf;
		public float LoadSpeed;
		public float SimulatedPercent;
	}

	private const float MinVisualLoadSeconds = 3.2f;
	private const int MaxCharSlotDisplay = 5;
	private const int MaxItemSlotDisplay = 3;

	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/Nunito-ExtraBold.ttf");
	private static readonly Texture2D TexAvatar = GD.Load<Texture2D>("res://assets/sprites/icons/avatar_character.png");

	// Loading screen UI textures
	private static readonly Texture2D TexCardLeftTeal = GD.Load<Texture2D>("res://assets/sprites/ui/loading/02_PlayerCards/card_player_left_teal.png");
	private static readonly Texture2D TexCardRightRed = GD.Load<Texture2D>("res://assets/sprites/ui/loading/02_PlayerCards/card_player_right_red.png");
	private static readonly Texture2D TexBarFillGreen = GD.Load<Texture2D>("res://assets/sprites/ui/loading/02_PlayerCards/bar_card_fill_green.png");
	private static readonly Texture2D TexBarFillRed = GD.Load<Texture2D>("res://assets/sprites/ui/loading/02_PlayerCards/bar_card_fill_red.png");
	private static readonly Texture2D TexSlotCharFrame = GD.Load<Texture2D>("res://assets/sprites/ui/loading/03_SlotsAndHeader/slot_character_frame.png");
	private static readonly Texture2D TexSlotItemFrame = GD.Load<Texture2D>("res://assets/sprites/ui/loading/03_SlotsAndHeader/slot_item_frame.png");
	private static readonly Texture2D TexSlotEmptyDashed = GD.Load<Texture2D>("res://assets/sprites/ui/loading/03_SlotsAndHeader/slot_empty_dashed.png");

	private static readonly string[] RankIconPaths =
	{
		"res://assets/sprites/ui/ranks_128x128/rank_01_dong.png",
		"res://assets/sprites/ui/ranks_128x128/rank_02_bac.png",
		"res://assets/sprites/ui/ranks_128x128/rank_03_vang.png",
		"res://assets/sprites/ui/ranks_128x128/rank_04_ngoc_bich.png",
		"res://assets/sprites/ui/ranks_128x128/rank_05_kim_cuong.png",
		"res://assets/sprites/ui/ranks_128x128/rank_06_dai_cao_thu.png",
		"res://assets/sprites/ui/ranks_128x128/rank_07_thach_dau.png"
	};

	private static readonly StyleBoxEmpty TransparentStyle = new();

	private TextureRect _mapBgFallback;
	private SubViewportContainer _mapBgViewportContainer;
	private SubViewport _mapBgViewport;
	private Control _topHeader;
	private Control _arenaCenter;
	private Label _mapTitleLabel;
	private VBoxContainer _blueTeamVBox;
	private Control _vsBadge;
	private VBoxContainer _redTeamVBox;
	private Control _loadingTipPanel;
	private Tween _vsPulseTween;

	private PlayerDataManager _data;
	private RealtimeMatchClient _realtime;
	private bool _isOnlinePvp = false;
	private bool _sentBattleLoaded = false;
	private bool _battleGoReceived = false;
	private float _waitingForGoElapsed = 0f;
	private int _onlineLoadedCount = 0;
	private int _onlineTotalCount = 2;
	private string _targetScenePath = "res://scenes/gameplay/map_01_market_village.tscn";
	private bool _threadedRequested = false;
	private bool _sceneTransitioned = false;
	private float _elapsed = 0f;
	private float _realProgress = 0f;
	private float _displayedProgress = 0f;

	private readonly List<LoadingPlayerCard> _playerCards = new();
	private readonly Godot.Collections.Array _threadedProgressArray = new();
	private Label _loadingTipLabel;
	private int _loadingTipStartIdx = 0;
	private int _loadingTipShownIdx = -1;

	public override void _Ready()
	{
		AudioManager.Instance?.PlayBgm("prep");
		MobileUiHelper.ConfigureMobileBackNavigation(this);
		MobileUiHelper.SetKeepScreenOn(true);

		_mapBgFallback = GetNodeOrNull<TextureRect>("MapBgFallback");
		_mapBgViewportContainer = GetNodeOrNull<SubViewportContainer>("MapBgViewportContainer");
		_mapBgViewport = GetNodeOrNull<SubViewport>("MapBgViewportContainer/MapBgViewport");
		_topHeader = GetNodeOrNull<Control>("TopHeader");
		_arenaCenter = GetNodeOrNull<Control>("ArenaCenter");
		_mapTitleLabel = GetNodeOrNull<Label>("TopHeader/ModeHeaderPlaque/MapTitleLabel");
		_blueTeamVBox = GetNodeOrNull<VBoxContainer>("ArenaCenter/VersusHBox/BlueTeamVBox");
		_vsBadge = GetNodeOrNull<Control>("ArenaCenter/VersusHBox/VsBadge");
		_redTeamVBox = GetNodeOrNull<VBoxContainer>("ArenaCenter/VersusHBox/RedTeamVBox");

		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		var map = GameCatalog.FindMap(_data?.SelectedMapId);
		_targetScenePath = !string.IsNullOrEmpty(_data?.ActiveMatchScenePath)
			? _data.ActiveMatchScenePath
			: (map?.ScenePath ?? "res://scenes/gameplay/map_01_market_village.tscn");

		if (_mapTitleLabel != null)
		{
			var playType = _data != null ? _data.SelectedPlayType : PlayMatchType.Normal;
			var teamMode = _data != null ? _data.SelectedTeamMode : TeamMode.Solo1v1;
			_mapTitleLabel.Text = $"{map?.Name ?? "Chợ Đầu Mối"} · {GameCatalog.GetPlayTypeShortLabel(playType)} · {GameCatalog.GetTeamModeLabel(teamMode)}";
		}

		_realtime = RealtimeMatchClient.Instance ?? GetNodeOrNull<RealtimeMatchClient>("/root/RealtimeMatchClient");
		_isOnlinePvp = _realtime != null && _realtime.IsInOnlinePvpMatch;
		if (_isOnlinePvp)
		{
			_onlineTotalCount = Mathf.Max(2, _realtime.ActivePlayers?.Count ?? 2);
			_battleGoReceived = _realtime.HasReceivedBattleGo;
			_realtime.BattleLoadProgress += OnRealtimeBattleLoadProgress;
			_realtime.BattleGoReceived += OnRealtimeBattleGo;
			_realtime.BattleRejoinReceived += OnRealtimeBattleRejoinDuringLoad;
			_realtime.BattleEnded += OnRealtimeBattleEndedDuringLoad;
		}
		else if (_data != null && _data.IsOnlineSession && _data.SelectedPlayType == PlayMatchType.Bot && ApiClient.Instance != null)
		{
			_ = RegisterServerMatchStartAsync();
		}

		SetupMapBackground(map);
		BuildVersusCards();
		SetupRotatingTipBanner();
		ApplyLoadingSafeArea();
		MobileUiHelper.WatchSafeArea(this, ApplyLoadingSafeArea);
		PlayIntroAnimation();
		BeginThreadedMapLoad();
	}

	private void ApplyLoadingSafeArea()
	{
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		Vector4 safe = MobileUiHelper.GetSafeAreaMargins(this);
		float leftExtra = MobileUiHelper.ComputeExtraInset(safe.X, builtInMargin: 24f, extraGap: 6f, maxExtra: 72f);
		float rightExtra = MobileUiHelper.ComputeExtraInset(safe.Z, builtInMargin: 24f, extraGap: 6f, maxExtra: 72f);
		float topExtra = MobileUiHelper.ComputeExtraInset(safe.Y, builtInMargin: 28f, extraGap: 4f, maxExtra: 24f);
		float bottomExtra = MobileUiHelper.ComputeExtraInset(safe.W, builtInMargin: 24f, extraGap: 6f, maxExtra: 32f);

		if (_topHeader != null && IsInstanceValid(_topHeader))
		{
			_topHeader.OffsetTop = 28f + topExtra;
			_topHeader.OffsetBottom = 148f + topExtra;
		}
		if (_arenaCenter != null && IsInstanceValid(_arenaCenter))
		{
			_arenaCenter.OffsetLeft = leftExtra;
			_arenaCenter.OffsetRight = -rightExtra;
			_arenaCenter.OffsetTop = 132f + topExtra;
			_arenaCenter.OffsetBottom = -(84f + bottomExtra);
		}
		if (_loadingTipPanel != null && IsInstanceValid(_loadingTipPanel))
		{
			_loadingTipPanel.OffsetBottom = -(16f + bottomExtra);
			_loadingTipPanel.OffsetTop = -(96f + bottomExtra);
		}
	}

	private void SetupRotatingTipBanner()
	{
		_loadingTipPanel = MobileUiHelper.CreateSoftScrimBanner(
			"LoadingTipBanner",
			out _loadingTipLabel,
			fontSize: 24,
			padX: 84f,
			padY: 18f);
		_loadingTipPanel.SetAnchorsPreset(LayoutPreset.CenterBottom);
		_loadingTipPanel.OffsetLeft = -640f;
		_loadingTipPanel.OffsetRight = 640f;
		_loadingTipPanel.OffsetTop = -96f;
		_loadingTipPanel.OffsetBottom = -16f;
		AddChild(_loadingTipPanel);

		_loadingTipStartIdx = (int)(Time.GetTicksMsec() % (ulong)MobileUiHelper.GameplayTips.Length);
		_loadingTipShownIdx = _loadingTipStartIdx;
		_loadingTipLabel.Text = MobileUiHelper.GetGameplayTip(_loadingTipShownIdx);
	}

	public override void _ExitTree()
	{
		_vsPulseTween?.Kill();
		if (_realtime != null)
		{
			_realtime.BattleLoadProgress -= OnRealtimeBattleLoadProgress;
			_realtime.BattleGoReceived -= OnRealtimeBattleGo;
			_realtime.BattleRejoinReceived -= OnRealtimeBattleRejoinDuringLoad;
			_realtime.BattleEnded -= OnRealtimeBattleEndedDuringLoad;
		}
	}

	private async void OnRealtimeBattleRejoinDuringLoad(RealtimeBattleRejoinDto rejoin)
	{
		if (_sceneTransitioned || !_isOnlinePvp) return;
		if (rejoin == null || !rejoin.InBattle)
		{
			_sceneTransitioned = true;
			ShowUrgentLoadStatus("Trận đấu đã kết thúc, đang quay về sảnh...");
			await ToSignal(GetTree().CreateTimer(0.75), SceneTreeTimer.SignalName.Timeout);
			if (!IsInstanceValid(this) || !IsInsideTree()) return;
			GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
			return;
		}
		if (rejoin.GoSent)
		{
			_battleGoReceived = true;
		}
	}

	private async void OnRealtimeBattleEndedDuringLoad(RealtimeBattleEndedDto ended)
	{
		if (_sceneTransitioned || !_isOnlinePvp) return;
		_sceneTransitioned = true;
		if (ended != null) _data?.ApplyServerMatchFinished(ended.ToFinishMatchResultDto());
		_realtime?.ClearBattleState();
		ShowUrgentLoadStatus("Trận đấu đã kết thúc, đang quay về sảnh...");
		await ToSignal(GetTree().CreateTimer(0.75), SceneTreeTimer.SignalName.Timeout);
		if (!IsInstanceValid(this) || !IsInsideTree()) return;
		GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
	}

	private void ShowUrgentLoadStatus(string text)
	{
		if (_loadingTipLabel == null || !IsInstanceValid(_loadingTipLabel)) return;
		_loadingTipLabel.Modulate = Colors.White;
		_loadingTipLabel.Text = text;
	}

	private void OnRealtimeBattleLoadProgress(string roomId, int loadedCount, int totalCount)
	{
		_onlineLoadedCount = loadedCount;
		_onlineTotalCount = Mathf.Max(2, totalCount);
	}

	private void OnRealtimeBattleGo(string roomId, long serverGoTimeMs)
	{
		_battleGoReceived = true;
	}

	public override void _Process(double delta)
	{
		if (_sceneTransitioned) return;

		float dt = (float)delta;
		_elapsed += dt;

		bool waitingForOnlinePeers = _isOnlinePvp && _sentBattleLoaded && !_battleGoReceived && _displayedProgress >= 0.99f;
		if (_loadingTipLabel != null)
		{
			if (_isOnlinePvp && _battleGoReceived && _displayedProgress >= 0.99f)
			{
				_loadingTipLabel.Text = "Tất cả đã sẵn sàng — Bắt đầu!";
			}
			else if (waitingForOnlinePeers)
			{
				_loadingTipLabel.Text = _waitingForGoElapsed >= 6.0f
					? $"Đang chờ kết nối, sắp bắt đầu trận đấu ({_onlineLoadedCount}/{_onlineTotalCount})..."
					: $"Bạn đã sẵn sàng! Đang chờ người chơi khác ({_onlineLoadedCount}/{_onlineTotalCount})...";
			}
			else if (MobileUiHelper.GameplayTips.Length > 0)
			{
				int nextTip = (_loadingTipStartIdx + (int)(_elapsed / 3.2f)) % MobileUiHelper.GameplayTips.Length;
				if (nextTip != _loadingTipShownIdx)
				{
					_loadingTipShownIdx = nextTip;
					string tipText = MobileUiHelper.GetGameplayTip(nextTip);
					var tipTw = _loadingTipLabel.CreateTween();
					tipTw.TweenProperty(_loadingTipLabel, "modulate:a", 0f, 0.14f);
					tipTw.TweenCallback(Callable.From(() =>
					{
						if (IsInstanceValid(_loadingTipLabel)) _loadingTipLabel.Text = tipText;
					}));
					tipTw.TweenProperty(_loadingTipLabel, "modulate:a", 1f, 0.18f);
				}
			}
		}

		bool realLoaded = false;
		if (_threadedRequested)
		{
			var status = ResourceLoader.LoadThreadedGetStatus(_targetScenePath, _threadedProgressArray);
			if (_threadedProgressArray.Count > 0)
			{
				_realProgress = Mathf.Clamp(_threadedProgressArray[0].AsSingle(), 0f, 1f);
			}
			if (status == ResourceLoader.ThreadLoadStatus.Loaded
				|| status == ResourceLoader.ThreadLoadStatus.Failed
				|| status == ResourceLoader.ThreadLoadStatus.InvalidResource)
			{
				_realProgress = 1f;
				realLoaded = true;
			}
		}
		else
		{
			_realProgress = 1f;
			realLoaded = true;
		}

		float minLoadSec = _isOnlinePvp ? 1.4f : MinVisualLoadSeconds;
		float timeProgress = Mathf.Clamp(_elapsed / minLoadSec, 0f, 1f);
		float targetVisual = Mathf.Min(_realProgress, timeProgress);
		_displayedProgress = Mathf.MoveToward(_displayedProgress, targetVisual, dt * 1.15f);

		int pct = Mathf.Clamp(Mathf.RoundToInt(_displayedProgress * 100f), 0, 100);
		if (_isOnlinePvp)
		{
			if (realLoaded && !_sentBattleLoaded)
			{
				_sentBattleLoaded = true;
				_realtime?.SendBattleLoaded();
			}

			if (_sentBattleLoaded && !_battleGoReceived)
			{
				_waitingForGoElapsed += dt;
			}
		}

		foreach (var card in _playerCards)
		{
			if (card.IsSelf)
			{
				card.SimulatedPercent = pct;
			}
			else if (_isOnlinePvp)
			{
				float peerTarget = _battleGoReceived
					? 100f
					: (_onlineLoadedCount >= _onlineTotalCount ? 100f : Mathf.Min(95f, timeProgress * 92f * card.LoadSpeed));
				card.SimulatedPercent = Mathf.MoveToward(card.SimulatedPercent, peerTarget, dt * 75f);
			}
			else
			{
				float npcTarget = Mathf.Clamp(timeProgress * 100f * card.LoadSpeed, 0f, 100f);
				card.SimulatedPercent = Mathf.MoveToward(card.SimulatedPercent, npcTarget, dt * 65f);
			}

			int cardPct = Mathf.RoundToInt(card.SimulatedPercent);
			if (card.PercentLabel != null) card.PercentLabel.Text = $"{cardPct}%";
			if (card.CardProgress != null) card.CardProgress.Value = cardPct;
		}

		bool canEnter = _isOnlinePvp
			? (realLoaded && _displayedProgress >= 0.999f && (_battleGoReceived || _waitingForGoElapsed >= 12.5f))
			: (realLoaded && _displayedProgress >= 0.999f && _elapsed >= MinVisualLoadSeconds);

		if (canEnter)
		{
			EnterBattleScene();
		}
	}

	private void BeginThreadedMapLoad()
	{
		if (string.IsNullOrEmpty(_targetScenePath)) return;
		var err = ResourceLoader.LoadThreadedRequest(_targetScenePath);
		_threadedRequested = err == Error.Ok;
	}

	private void EnterBattleScene()
	{
		if (_sceneTransitioned) return;
		_sceneTransitioned = true;
		MobileUiHelper.HapticMedium();

		if (_threadedRequested)
		{
			var loaded = ResourceLoader.LoadThreadedGet(_targetScenePath) as PackedScene;
			if (loaded != null)
			{
				GetTree().ChangeSceneToPacked(loaded);
				return;
			}
		}

		GetTree().ChangeSceneToFile(_targetScenePath);
	}

	private void SetupMapBackground(MapMeta map)
	{
		if (_mapBgFallback != null && map != null && !string.IsNullOrEmpty(map.TexturePath))
		{
			var fallbackTex = GD.Load<Texture2D>(map.TexturePath);
			if (fallbackTex != null) _mapBgFallback.Texture = fallbackTex;
			_mapBgFallback.Modulate = map.BannerTint;
		}

		// Trong PvP trực tuyến hoặc Android, dùng ảnh nền map tĩnh để tải map nhanh gấp 3 lần và đồng bộ tức thì 2 máy
		if (_isOnlinePvp || OS.GetName() == "Android" || _mapBgViewport == null || string.IsNullOrEmpty(_targetScenePath))
		{
			if (_mapBgViewportContainer != null) _mapBgViewportContainer.Visible = false;
			if (_mapBgFallback != null) _mapBgFallback.Visible = true;
			return;
		}

		var packedMap = GD.Load<PackedScene>(_targetScenePath);
		var mapInstance = packedMap?.Instantiate();
		if (mapInstance == null)
		{
			if (_mapBgViewportContainer != null) _mapBgViewportContainer.Visible = false;
			return;
		}

		ConfigureBackgroundPreviewCamera(mapInstance);
		_mapBgViewport.AddChild(mapInstance);
		if (_mapBgViewportContainer != null)
		{
			_mapBgViewportContainer.Modulate = map != null ? map.BannerTint : Colors.White;
			_mapBgViewportContainer.Visible = true;
		}
		if (_mapBgFallback != null) _mapBgFallback.Visible = false;
	}

	private static void ConfigureBackgroundPreviewCamera(Node root)
	{
		if (root is BattleCamera cam)
		{
			cam.StartFocus = BattleCamera.InitialFocusMode.MapCenter;
			cam.Ready += () =>
			{
				cam.SetProcessUnhandledInput(false);
				cam.SetProcess(false);
			};
		}

		foreach (Node child in root.GetChildren())
		{
			ConfigureBackgroundPreviewCamera(child);
		}
	}

	private void BuildVersusCards()
	{
		_playerCards.Clear();
		if (_blueTeamVBox != null)
		{
			foreach (Node child in _blueTeamVBox.GetChildren()) child.QueueFree();
		}
		if (_redTeamVBox != null)
		{
			foreach (Node child in _redTeamVBox.GetChildren()) child.QueueFree();
		}

		var playType = _data != null ? _data.SelectedPlayType : PlayMatchType.Normal;
		var teamMode = _data != null ? _data.SelectedTeamMode : TeamMode.Solo1v1;
		bool isDuo = teamMode == TeamMode.Duo2v2;

		string selfName = !string.IsNullOrEmpty(_data?.PlayerName) ? _data.PlayerName : "Bạn";
		int selfLevel = _data != null ? _data.PlayerLevel : 12;
		int selfRank = _data != null ? _data.CurrentSeasonRankIndex : 3;
		int selfMatches = _data != null ? _data.TotalMatches : 48;
		int selfWinRate = _data != null ? Mathf.RoundToInt(_data.WinRatePercent) : 68;
		int[] selfChars = _data?.ActiveMatchCharacterIndices is { Length: > 0 } ? _data.ActiveMatchCharacterIndices : new[] { 0 };
		string[] selfItems = _data?.ActiveMatchItemIds ?? Array.Empty<string>();

		var rt = RealtimeMatchClient.Instance;
		if (rt != null && rt.IsInOnlinePvpMatch && rt.ActivePlayers != null && rt.ActivePlayers.Count > 0)
		{
			int myTeam = rt.ActiveYourTeam;
			string selfId = rt.SelfPlayerId ?? string.Empty;
			bool onlineCompact = isDuo || rt.ActivePlayers.Count > 2;

			// Phe bạn (Trái - luôn đưa bản thân lên đầu)
			CreatePlayerCard(
				_blueTeamVBox, isBlueTeam: true, isSelf: true, isCompact: onlineCompact,
				selfName, selfLevel, selfRank, selfWinRate, selfMatches,
				selfChars, selfItems, loadSpeed: 1.0f, avatarStyleIndex: _data?.AvatarStyleIndex ?? 0);

			foreach (var p in rt.ActivePlayers)
			{
				bool isMe = !string.IsNullOrEmpty(selfId) && p.Id == selfId;
				if (isMe) continue;

				bool sameTeam = p.Team == myTeam;
				int[] pChars = p.Loadout?.CharacterIds is { Count: > 0 } ? p.Loadout.CharacterIds.ToArray() : new[] { 0 };
				string[] pItems = p.Loadout?.ItemIds is { Count: > 0 } ? p.Loadout.ItemIds.ToArray() : Array.Empty<string>();
				CreatePlayerCard(
					sameTeam ? _blueTeamVBox : _redTeamVBox,
					isBlueTeam: sameTeam,
					isSelf: false,
					isCompact: onlineCompact,
					string.IsNullOrWhiteSpace(p.DisplayName) ? "Tiểu thương" : p.DisplayName,
					Mathf.Max(1, p.Level),
					Mathf.Clamp(p.RankTier, 0, RankIconPaths.Length - 1),
					50,
					10,
					pChars,
					pItems,
					loadSpeed: sameTeam ? 1.08f : 1.12f,
					avatarStyleIndex: p.AvatarStyleIndex);
			}
			return;
		}

		// Phe bạn (Trái - xanh ngọc)
		CreatePlayerCard(
			_blueTeamVBox, isBlueTeam: true, isSelf: true, isCompact: isDuo,
			selfName, selfLevel, selfRank, selfWinRate, selfMatches,
			selfChars, selfItems, loadSpeed: 1.0f, avatarStyleIndex: _data?.AvatarStyleIndex ?? 0);

		if (isDuo)
		{
			string mateName = playType == PlayMatchType.Bot ? GameCatalog.GetActiveBotAllyName() : "Trần Minh Khoa";
			CreatePlayerCard(
				_blueTeamVBox, isBlueTeam: true, isSelf: false, isCompact: true,
				mateName, 14, 2, 62, 74,
				new[] { 0, 1, 2 }, new[] { "item_tra_da", "item_bua_x2" }, loadSpeed: 1.08f,
				avatarStyleIndex: playType == PlayMatchType.Bot ? GameCatalog.GetActiveBotAllyAvatar() : 2);
		}

		// Phe đối thủ (Phải - đỏ thẫm)
		string opp1Name = playType == PlayMatchType.Bot ? GameCatalog.GetActiveBotEnemyName(0) : "Hai Lúa Miền Tây";
		CreatePlayerCard(
			_redTeamVBox, isBlueTeam: false, isSelf: false, isCompact: isDuo,
			opp1Name, 15, 3, 59, 91,
			new[] { 1, 2, 3 }, new[] { "item_nuoc_mia", "item_giap_noi" }, loadSpeed: 1.15f,
			avatarStyleIndex: playType == PlayMatchType.Bot ? GameCatalog.GetActiveBotEnemyAvatar(0) : 1);

		if (isDuo)
		{
			string opp2Name = playType == PlayMatchType.Bot ? GameCatalog.GetActiveBotEnemyName(1) : "Chị Tư Sạp Rau";
			CreatePlayerCard(
				_redTeamVBox, isBlueTeam: false, isSelf: false, isCompact: true,
				opp2Name, 13, 2, 55, 63,
				new[] { 0, 3 }, new[] { "item_tra_da", "item_gio_hang" }, loadSpeed: 0.96f,
				avatarStyleIndex: playType == PlayMatchType.Bot ? GameCatalog.GetActiveBotEnemyAvatar(1) : 3);
		}
	}

	private LoadingPlayerCard CreatePlayerCard(
		VBoxContainer parent,
		bool isBlueTeam,
		bool isSelf,
		bool isCompact,
		string playerName,
		int level,
		int rankIndex,
		int winRatePct,
		int totalMatches,
		int[] charIndices,
		string[] itemIds,
		float loadSpeed,
		int avatarStyleIndex = 0)
	{
		float cardW = isCompact ? 536f : 648f;
		float cardH = isCompact ? 406f : 620f;

		var btn = new Button
		{
			CustomMinimumSize = new Vector2(cardW, cardH),
			FocusMode = FocusModeEnum.None,
			MouseDefaultCursorShape = CursorShape.PointingHand
		};
		btn.AddThemeStyleboxOverride("normal", TransparentStyle);
		btn.AddThemeStyleboxOverride("hover", TransparentStyle);
		btn.AddThemeStyleboxOverride("pressed", TransparentStyle);
		btn.AddThemeStyleboxOverride("focus", TransparentStyle);

		// 1. Avatar tròn đặt DƯỚI lỗ tròn trong suốt của card_player_left_teal / card_player_right_red (476x468, tâm lỗ 74.5, đường kính 120)
		float holeCx = isBlueTeam ? (cardW * (74.5f / 476f)) : (cardW * ((477f - 74.5f) / 477f));
		float holeCy = cardH * (74.5f / 468f);
		float holeDiam = Mathf.Min(cardW * (128f / 476f), cardH * (128f / 468f));

		var avatarClip = new Panel
		{
			ClipChildren = ClipChildrenMode.Only,
			MouseFilter = MouseFilterEnum.Ignore
		};
		int avatarRad = Mathf.CeilToInt(holeDiam * 0.5f);
		avatarClip.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = isBlueTeam ? new Color(0.14f, 0.36f, 0.36f, 1f) : new Color(0.46f, 0.16f, 0.16f, 1f),
			CornerRadiusTopLeft = avatarRad,
			CornerRadiusTopRight = avatarRad,
			CornerRadiusBottomRight = avatarRad,
			CornerRadiusBottomLeft = avatarRad
		});
		PlaceRect(avatarClip, holeCx - holeDiam * 0.5f, holeCy - holeDiam * 0.5f, holeDiam, holeDiam);
		btn.AddChild(avatarClip);

		Texture2D cardAvatarTex = PlayerAvatarCatalog.GetTexture(avatarStyleIndex) ?? TexAvatar;
		if (cardAvatarTex != null)
		{
			var avTex = new TextureRect
			{
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
				MouseFilter = MouseFilterEnum.Ignore,
				Texture = cardAvatarTex
			};
			avTex.SetAnchorsPreset(LayoutPreset.FullRect);
			avatarClip.AddChild(avTex);
		}

		// 2. Nền thẻ chính phủ lên trên viền lỗ tròn avatar
		var cardBg = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = MouseFilterEnum.Ignore,
			Texture = isBlueTeam ? TexCardLeftTeal : TexCardRightRed
		};
		cardBg.SetAnchorsPreset(LayoutPreset.FullRect);
		btn.AddChild(cardBg);

		// 3. Nội dung Header (dải xanh/đỏ: y = 8%..25.6% của thẻ)
		float hdrTop = cardH * 0.082f;
		float hdrH = cardH * 0.172f;
		float rankColW = cardW * 0.145f;
		float textX = isBlueTeam ? (cardW * 0.315f) : (cardW * 0.245f);
		float textW = cardW * 0.44f;
		float rankColX = isBlueTeam ? (cardW * 0.755f) : (cardW * 0.095f);

		var nameVBox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		nameVBox.AddThemeConstantOverride("separation", isCompact ? 1 : 3);
		PlaceRect(nameVBox, textX, hdrTop, textW, hdrH);
		btn.AddChild(nameVBox);

		string displayName = isSelf ? $"{playerName} (Bạn)" : playerName;
		var nameLbl = MakeOutlinedLabel(displayName, new Color(1f, 0.99f, 0.94f, 1f), isCompact ? 24 : 30, expandFill: true, clip: true);
		nameLbl.HorizontalAlignment = HorizontalAlignment.Center;
		nameVBox.AddChild(nameLbl);

		var subLbl = MakeOutlinedLabel(
			$"Cấp {level} · Chạm để xem chi tiết",
			isBlueTeam ? new Color(0.84f, 0.95f, 0.94f, 0.92f) : new Color(0.98f, 0.88f, 0.84f, 0.92f),
			isCompact ? 17 : 21,
			expandFill: true,
			clip: true,
			outlineSize: 2);
		subLbl.HorizontalAlignment = HorizontalAlignment.Center;
		nameVBox.AddChild(subLbl);

		// Cột Rank + % Load
		var rankVBox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		rankVBox.AddThemeConstantOverride("separation", 0);
		PlaceRect(rankVBox, rankColX, hdrTop - 2f, rankColW, hdrH + 4f);
		btn.AddChild(rankVBox);

		int clampedRank = Mathf.Clamp(rankIndex, 0, RankIconPaths.Length - 1);
		var rankTex = GD.Load<Texture2D>(RankIconPaths[clampedRank]);
		if (rankTex != null)
		{
			float rankIconSz = isCompact ? 36f : 50f;
			var rankIcon = new TextureRect
			{
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
				CustomMinimumSize = new Vector2(rankIconSz, rankIconSz),
				SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
				MouseFilter = MouseFilterEnum.Ignore,
				Texture = rankTex
			};
			rankVBox.AddChild(rankIcon);
		}

		var pctLbl = MakeOutlinedLabel(
			"0%",
			new Color(0.60f, 0.98f, 0.72f, 1f),
			isCompact ? 20 : 25,
			expandFill: false,
			clip: false,
			outlineSize: 3);
		pctLbl.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
		pctLbl.HorizontalAlignment = HorizontalAlignment.Center;
		rankVBox.AddChild(pctLbl);

		// 4. Vùng thân giấy kem (x = 9.8%..90.2%, y = 29%..85.5%)
		float bodyX = cardW * 0.098f;
		float bodyY = cardH * 0.292f;
		float bodyW = cardW * 0.804f;
		float bodyH = cardH * 0.562f;

		// Mặt trước: Đội hình (5 ô) + Vật phẩm (3 ô) giống ảnh mẫu
		var frontView = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		frontView.AddThemeConstantOverride("separation", isCompact ? 8 : 14);
		PlaceRect(frontView, bodyX, bodyY, bodyW, bodyH);
		btn.AddChild(frontView);

		frontView.AddChild(MakeSectionDivider("Đội hình", isCompact ? 19 : 24));

		var charsRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		charsRow.AddThemeConstantOverride("separation", isCompact ? 8 : 11);
		frontView.AddChild(charsRow);

		var chars = _data?.Characters ?? PlayerDataManager.CreateDefaultCharacters();
		float charSlotW = isCompact ? 76f : 92f;
		float charSlotH = isCompact ? 86f : 112f;

		for (int i = 0; i < MaxCharSlotDisplay; i++)
		{
			bool hasChar = charIndices != null && i < charIndices.Length && charIndices[i] >= 0 && charIndices[i] < chars.Length;
			if (hasChar)
			{
				var ch = chars[charIndices[i]];
				var portraitTex = CharacterVisualCatalog.GetPortraitTexture(ch.Id) ?? TexAvatar;
				charsRow.AddChild(BuildSlotTile(
					portraitTex,
					CharacterVisualCatalog.GetEffectiveTint(ch),
					TexSlotCharFrame,
					ch.Name,
					charSlotW,
					charSlotH,
					isCompact ? 16 : 19,
					isItem: false));
			}
			else
			{
				charsRow.AddChild(BuildEmptyDashedSlot(charSlotW, charSlotH, isCompact ? 16 : 19));
			}
		}

		frontView.AddChild(MakeSectionDivider("Vật phẩm", isCompact ? 19 : 24));

		var itemsRow = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		itemsRow.AddThemeConstantOverride("separation", isCompact ? 16 : 22);
		frontView.AddChild(itemsRow);

		float itemSlotSz = isCompact ? 68f : 94f;
		for (int i = 0; i < MaxItemSlotDisplay; i++)
		{
			var meta = (itemIds != null && i < itemIds.Length && !string.IsNullOrEmpty(itemIds[i]))
				? GameCatalog.FindConsumable(itemIds[i])
				: null;
			if (meta != null)
			{
				var tex = !string.IsNullOrEmpty(meta.IconPath) ? RemoteAssetCache.LoadTexture(meta.IconPath) : null;
				itemsRow.AddChild(BuildSlotTile(
					tex,
					meta.IconTint,
					TexSlotItemFrame,
					meta.Name,
					itemSlotSz,
					itemSlotSz,
					isCompact ? 16 : 19,
					isItem: true));
			}
			else
			{
				itemsRow.AddChild(BuildEmptyDashedSlot(itemSlotSz, itemSlotSz, isCompact ? 16 : 19));
			}
		}

		// Mặt sau (khi chạm vào thẻ): Thông tin chi tiết chỉ số & vật phẩm
		var backView = new VBoxContainer
		{
			Visible = false,
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		backView.AddThemeConstantOverride("separation", isCompact ? 8 : 14);
		PlaceRect(backView, bodyX + 12f, bodyY, bodyW - 24f, bodyH);
		btn.AddChild(backView);

		backView.AddChild(MakeSectionDivider("Hồ sơ chiến đấu", isCompact ? 19 : 24));
		var statsLbl = MakeDarkLabel($"Tỉ lệ thắng: {winRatePct}%  ·  Tổng trận: {totalMatches}", isCompact ? 21 : 26);
		statsLbl.HorizontalAlignment = HorizontalAlignment.Center;
		backView.AddChild(statsLbl);

		var heroNames = new List<string>();
		if (charIndices != null)
		{
			foreach (int ci in charIndices)
			{
				if (ci >= 0 && ci < chars.Length) heroNames.Add($"{chars[ci].Name} ({chars[ci].Role})");
			}
		}
		var heroesSummary = MakeDarkLabel(
			heroNames.Count > 0 ? $"Tướng ra trận:\n{string.Join(" · ", heroNames)}" : "Chưa chọn tướng",
			isCompact ? 18 : 22);
		heroesSummary.HorizontalAlignment = HorizontalAlignment.Center;
		heroesSummary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		backView.AddChild(heroesSummary);

		var itemNames = new List<string>();
		if (itemIds != null)
		{
			foreach (string id in itemIds)
			{
				var meta = GameCatalog.FindConsumable(id);
				if (meta != null) itemNames.Add(meta.Name);
			}
		}
		var itemsSummary = MakeDarkLabel(
			itemNames.Count > 0 ? $"Vật phẩm mang theo: {string.Join(", ", itemNames)}" : "Không mang vật phẩm",
			isCompact ? 18 : 22);
		itemsSummary.HorizontalAlignment = HorizontalAlignment.Center;
		itemsSummary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		backView.AddChild(itemsSummary);

		// 5. Thanh tiến độ xanh/đỏ đặt khít trong rãnh nâu đáy thẻ (x = 15.13%..85.50%, y = 87.82%..90.60%)
		float barX = cardW * 0.151f;
		float barY = cardH * 0.876f;
		float barW = cardW * 0.704f;
		float barH = Mathf.Max(14f, cardH * 0.032f);

		var cardProgress = new TextureProgressBar
		{
			MinValue = 0,
			MaxValue = 100,
			Value = 0,
			Step = 0.5,
			NinePatchStretch = true,
			TextureProgress = isBlueTeam ? TexBarFillGreen : TexBarFillRed,
			MouseFilter = MouseFilterEnum.Ignore
		};
		PlaceRect(cardProgress, barX, barY, barW, barH);
		btn.AddChild(cardProgress);

		var model = new LoadingPlayerCard
		{
			RootBtn = btn,
			FrontView = frontView,
			BackView = backView,
			PercentLabel = pctLbl,
			CardProgress = cardProgress,
			IsSelf = isSelf,
			LoadSpeed = loadSpeed
		};

		btn.Pressed += () => FlipCard(model);

		parent?.AddChild(btn);
		_playerCards.Add(model);
		return model;
	}

	private static Control MakeSectionDivider(string title, int fontSize)
	{
		var row = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		row.AddThemeConstantOverride("separation", 12);

		var lineColor = new Color(0.68f, 0.58f, 0.44f, 0.55f);
		row.AddChild(new ColorRect
		{
			Color = lineColor,
			CustomMinimumSize = new Vector2(0, 2),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		});

		var lbl = MakeDarkLabel(title, fontSize);
		lbl.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
		row.AddChild(lbl);

		row.AddChild(new ColorRect
		{
			Color = lineColor,
			CustomMinimumSize = new Vector2(0, 2),
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		});

		return row;
	}

	private static Control BuildSlotTile(
		Texture2D iconTex,
		Color iconTint,
		Texture2D frameTex,
		string labelText,
		float slotW,
		float slotH,
		int labelFontSize,
		bool isItem)
	{
		var vbox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Begin,
			MouseFilter = MouseFilterEnum.Ignore
		};
		vbox.AddThemeConstantOverride("separation", 4);

		var frameHost = new Control
		{
			CustomMinimumSize = new Vector2(slotW, slotH),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore
		};
		vbox.AddChild(frameHost);

		float inset = isItem ? 10f : 7f;
		var innerBg = new Panel
		{
			ClipChildren = ClipChildrenMode.Only,
			MouseFilter = MouseFilterEnum.Ignore
		};
		innerBg.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = isItem ? new Color(0.96f, 0.93f, 0.84f, 1f) : new Color(0.32f, 0.27f, 0.48f, 1f),
			CornerRadiusTopLeft = 6,
			CornerRadiusTopRight = 6,
			CornerRadiusBottomRight = 6,
			CornerRadiusBottomLeft = 6
		});
		PlaceRect(innerBg, inset, inset, slotW - inset * 2f, slotH - inset * 2f);
		frameHost.AddChild(innerBg);

		if (iconTex != null)
		{
			var iconRect = new TextureRect
			{
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = isItem ? TextureRect.StretchModeEnum.KeepAspectCentered : TextureRect.StretchModeEnum.KeepAspectCovered,
				Modulate = iconTint,
				MouseFilter = MouseFilterEnum.Ignore,
				Texture = iconTex
			};
			iconRect.SetAnchorsPreset(LayoutPreset.FullRect);
			if (isItem)
			{
				iconRect.OffsetLeft = 4f;
				iconRect.OffsetTop = 4f;
				iconRect.OffsetRight = -4f;
				iconRect.OffsetBottom = -4f;
			}
			innerBg.AddChild(iconRect);
		}

		if (frameTex != null)
		{
			var frameRect = new TextureRect
			{
				ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
				StretchMode = TextureRect.StretchModeEnum.Scale,
				MouseFilter = MouseFilterEnum.Ignore,
				Texture = frameTex
			};
			frameRect.SetAnchorsPreset(LayoutPreset.FullRect);
			frameHost.AddChild(frameRect);
		}

		var lbl = MakeDarkLabel(labelText, labelFontSize);
		lbl.CustomMinimumSize = new Vector2(slotW + 4f, 0);
		lbl.HorizontalAlignment = HorizontalAlignment.Center;
		lbl.ClipText = true;
		vbox.AddChild(lbl);

		return vbox;
	}

	private static Control BuildEmptyDashedSlot(float slotW, float slotH, int labelFontSize)
	{
		var vbox = new VBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Begin,
			MouseFilter = MouseFilterEnum.Ignore
		};
		vbox.AddThemeConstantOverride("separation", 4);

		var dashed = new TextureRect
		{
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			CustomMinimumSize = new Vector2(slotW, slotH),
			SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
			MouseFilter = MouseFilterEnum.Ignore,
			Texture = TexSlotEmptyDashed
		};
		vbox.AddChild(dashed);

		// Giữ cùng chiều cao dòng chữ để 5 ô thẳng hàng nhau
		var spacerLbl = MakeDarkLabel(" ", labelFontSize);
		spacerLbl.CustomMinimumSize = new Vector2(slotW + 4f, 0);
		vbox.AddChild(spacerLbl);

		return vbox;
	}

	private static void FlipCard(LoadingPlayerCard card)
	{
		if (card?.RootBtn == null || !IsInstanceValid(card.RootBtn)) return;
		MobileUiHelper.HapticLight();
		card.RootBtn.PivotOffset = card.RootBtn.Size * 0.5f;

		var tw = card.RootBtn.CreateTween();
		tw.TweenProperty(card.RootBtn, "scale:x", 0.04f, 0.11f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.TweenCallback(Callable.From(() =>
		{
			card.IsFlipped = !card.IsFlipped;
			if (card.FrontView != null) card.FrontView.Visible = !card.IsFlipped;
			if (card.BackView != null) card.BackView.Visible = card.IsFlipped;
		}));
		tw.TweenProperty(card.RootBtn, "scale:x", 1.0f, 0.14f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	private async Task RegisterServerMatchStartAsync()
	{
		var api = ApiClient.Instance;
		if (api == null || _data == null) return;

		_data.ActiveServerMatchId = string.Empty;
		_data.BuildServerMatchStartPayload(out int[] charIds, out string[] itemIds, out var customCfg);

		var res = await api.StartMatchAsync(
			_data.SelectedPlayType,
			_data.SelectedTeamMode,
			_data.SelectedMapId,
			_data.SelectedBotDifficulty,
			charIds,
			itemIds,
			customCfg);

		if ((!res.Success || res.Data == null) && res.StatusCode == 400 && itemIds.Length > 0)
		{
			res = await api.StartMatchAsync(
				_data.SelectedPlayType,
				_data.SelectedTeamMode,
				_data.SelectedMapId,
				_data.SelectedBotDifficulty,
				charIds,
				Array.Empty<string>(),
				customCfg);
		}

		if (res.Success && res.Data != null)
		{
			_data.ApplyServerMatchStarted(res.Data);
			GD.Print($"[MatchLoadingScreen] Đã ghi nhận trận trên server: matchId={res.Data.MatchId}");
		}
		else
		{
			GD.PushWarning($"[MatchLoadingScreen] Không gọi được /api/matches/start: {res.Message}");
		}
	}

	private void PlayIntroAnimation()
	{
		if (_vsBadge != null)
		{
			_vsBadge.PivotOffset = _vsBadge.CustomMinimumSize * 0.5f;
			_vsBadge.Scale = new Vector2(0.3f, 0.3f);
			_vsBadge.Modulate = new Color(1, 1, 1, 0);
			var tw = _vsBadge.CreateTween().SetParallel(true);
			tw.TweenProperty(_vsBadge, "modulate:a", 1f, 0.28f).SetDelay(0.12f);
			tw.TweenProperty(_vsBadge, "scale", Vector2.One, 0.45f).SetDelay(0.12f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			tw.Chain().TweenCallback(Callable.From(() =>
			{
				if (_vsBadge == null || !IsInstanceValid(_vsBadge)) return;
				_vsPulseTween?.Kill();
				_vsPulseTween = _vsBadge.CreateTween().SetLoops();
				_vsPulseTween.TweenProperty(_vsBadge, "scale", new Vector2(1.055f, 1.055f), 0.90f)
					.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
				_vsPulseTween.TweenProperty(_vsBadge, "scale", Vector2.One, 0.90f)
					.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
			}));
		}

		for (int i = 0; i < _playerCards.Count; i++)
		{
			var btn = _playerCards[i].RootBtn;
			if (btn == null) continue;
			btn.Modulate = new Color(1, 1, 1, 0);
			var tw = btn.CreateTween();
			tw.TweenProperty(btn, "modulate:a", 1f, 0.30f).SetDelay(0.06f * i);
		}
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

	private static Label MakeOutlinedLabel(string text, Color color, int fontSize, bool expandFill, bool clip, int outlineSize = 4)
	{
		var lbl = new Label
		{
			Text = text,
			SizeFlagsHorizontal = expandFill ? SizeFlags.ExpandFill : SizeFlags.ShrinkBegin,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			VerticalAlignment = VerticalAlignment.Center,
			ClipText = clip,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (OrcishFont != null) lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", fontSize);
		lbl.AddThemeColorOverride("font_color", color);
		lbl.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.08f, 0.08f, 0.85f));
		lbl.AddThemeConstantOverride("outline_size", outlineSize);
		return lbl;
	}

	private static Label MakeDarkLabel(string text, int fontSize)
	{
		var lbl = new Label
		{
			Text = text,
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ShrinkCenter,
			VerticalAlignment = VerticalAlignment.Center,
			MouseFilter = MouseFilterEnum.Ignore
		};
		if (OrcishFont != null) lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", fontSize);
		lbl.AddThemeColorOverride("font_color", new Color(0.28f, 0.18f, 0.10f, 1f));
		return lbl;
	}
}
