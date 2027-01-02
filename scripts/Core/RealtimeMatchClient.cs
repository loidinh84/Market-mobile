using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace MarketMobile.Core;

public sealed class RealtimePlayerLoadoutCharDto
{
	public int CharacterId { get; set; }
	public int DamageLevel { get; set; }
	public int HealthLevel { get; set; }
	public int DefenseLevel { get; set; }
}

public sealed class RealtimePlayerLoadoutDto
{
	public List<int> CharacterIds { get; set; } = new();
	public List<string> ItemIds { get; set; } = new();
	public string EquippedSkinId { get; set; }
	public List<RealtimePlayerLoadoutCharDto> Characters { get; set; } = new();
}

public sealed class RealtimePrepPreviewDto
{
	public List<int> CharacterIds { get; set; } = new();
	public List<string> ItemIds { get; set; } = new();
}

public sealed class RealtimePlayerDto
{
	public string Id { get; set; }
	public string PlayerCode { get; set; }
	public string DisplayName { get; set; }
	public int AvatarStyleIndex { get; set; }
	public int AvatarFrameIndex { get; set; }
	public int SelectedCharacterId { get; set; }
	public int Level { get; set; }
	public int RankTier { get; set; }
	public int RankPoints { get; set; }
	public int Team { get; set; }
	public int SlotIndex { get; set; } = -1;
	public bool IsHost { get; set; }
	public bool IsReady { get; set; }
	public RealtimePlayerLoadoutDto Loadout { get; set; }
	public RealtimePrepPreviewDto PrepPreview { get; set; }
}

public sealed class RealtimeBattleRejoinDto
{
	public bool InBattle { get; set; }
	public bool AutoDetected { get; set; }
	public string RoomId { get; set; }
	public string MatchId { get; set; }
	public string Phase { get; set; }
	public PlayMatchType PlayType { get; set; } = PlayMatchType.Normal;
	public TeamMode TeamMode { get; set; } = TeamMode.Solo1v1;
	public string MapId { get; set; } = "map_cho_dau_moi";
	public int YourTeam { get; set; } = 1;
	public string HostPlayerId { get; set; } = string.Empty;
	public int HostTeam { get; set; } = 1;
	public int PrepRemainingSeconds { get; set; }
	public bool GoSent { get; set; }
	public long ServerGoTime { get; set; }
	public List<string> ReadyPlayerIds { get; set; } = new();
	public List<RealtimePlayerDto> Players { get; set; } = new();
	public RealtimeBattleActionDto LastStateSync { get; set; }
}

public sealed class RealtimeCustomRoomDto
{
	public string RoomCode { get; set; }
	public string HostId { get; set; }
	public string PlayType { get; set; } = "Custom";
	public string TeamMode { get; set; }
	public string MapId { get; set; }
	public Dictionary<string, JsonElement> CustomConfig { get; set; }
	public bool IsSearching { get; set; }
	public long? SearchStartedAt { get; set; }
	public int MaxPlayers { get; set; }
	public List<RealtimePlayerDto> Members { get; set; } = new();
}

public sealed class RealtimeCustomInviteDto
{
	public string RoomCode { get; set; }
	public string HostName { get; set; }
	public string HostCode { get; set; }
	public string PlayType { get; set; } = "Custom";
	public string TeamMode { get; set; }
	public string MapId { get; set; }
}

public sealed class RealtimeBattleActionDto
{
	public string RoomId { get; set; }
	public int Seq { get; set; }
	public string SenderId { get; set; }
	public int SenderTeam { get; set; }
	public int SenderSlotIndex { get; set; } = -1;
	public string Action { get; set; }
	public JsonElement Data { get; set; }
	public long ServerTime { get; set; }
}

public sealed class RealtimeBattleEndedDto
{
	public string RoomId { get; set; }
	public string MatchId { get; set; }
	public string PlayType { get; set; }
	public int Team { get; set; }
	public int? WinnerTeam { get; set; }
	public string Result { get; set; }
	public string Reason { get; set; }
	public string Message { get; set; }
	public MatchRewardsDto Rewards { get; set; }
	public MatchProgressionDto Progression { get; set; }
	public BalanceDto Balance { get; set; }
	public List<int> NewlyUnlockedFrameIndices { get; set; } = new();

	public FinishMatchResultDto ToFinishMatchResultDto() => new()
	{
		MatchId = MatchId,
		PlayType = PlayType,
		Result = Result,
		Rewards = Rewards,
		Progression = Progression,
		Balance = Balance,
		NewlyUnlockedFrameIndices = NewlyUnlockedFrameIndices ?? new List<int>()
	};
}

public sealed class RealtimeChatMessageEventDto
{
	public string ConversationId { get; set; }
	public string FriendId { get; set; }
	public ChatMessageDto Message { get; set; }
}

public sealed class RealtimeChatReadEventDto
{
	public string ConversationId { get; set; }
	public string ReaderId { get; set; }
	public string LastReadMessageId { get; set; }
}

public sealed class RealtimeChannelChatEventDto
{
	public string ConversationId { get; set; }
	public string Channel { get; set; }
	public string Scope { get; set; }
	public string RoomCode { get; set; }
	public ChatMessageDto Message { get; set; }
}

/// <summary>
/// Autoload quản lý 1 đường ống WebSocket duy nhất (/ws) tới Market-backend cho:
/// - Tìm trận thời gian thực (1v1 / 2v2, Thường / Xếp hạng) & Ready Check
/// - Phòng Custom & Mời bạn bè trực tuyến
/// - Chuẩn bị đội hình (Pre-Match Prep) & Chuyển tiếp thao tác PvP trong trận (0 query DB)
/// Tất cả event được đưa về Main Thread của Godot qua ConcurrentQueue trong _Process().
/// </summary>
public partial class RealtimeMatchClient : Node
{
	public static RealtimeMatchClient Instance { get; private set; }

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNameCaseInsensitive = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private readonly ConcurrentQueue<(string Type, JsonElement Payload, long ServerTs)> _incomingQueue = new();
	private readonly ConcurrentQueue<string> _queuedOutbound = new();
	private readonly Queue<RealtimeBattleActionDto> _pendingBattleActions = new();
	private string _pendingAutoInvitePlayerId = string.Empty;
	private readonly SemaphoreSlim _sendLock = new(1, 1);

	private ClientWebSocket _ws;
	private CancellationTokenSource _cts;
	private bool _shouldStayConnected = false;
	private bool _kickedByAnotherDevice = false;
	private bool _battleSceneAttached = false;
	private bool _hasClockOffset = false;
	private float _reconnectTimer = 0f;
	private int _reconnectAttempt = 0;
	private float _pingProbeTimer = 0f;
	private long _lastPingSentUtcMs = 0;

	public bool IsSocketConnected => _ws != null && _ws.State == WebSocketState.Open;
	public bool IsConnecting { get; private set; }
	public string SelfPlayerId { get; private set; } = string.Empty;
	public int OnlineCount { get; private set; }
	public int CurrentPingMs { get; private set; } = -1;
	public long ServerClockOffsetMs { get; private set; }
	public long EstimatedServerNowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + ServerClockOffsetMs;

	// Trạng thái Ready Check hiện tại
	public string ActivePendingId { get; private set; } = string.Empty;
	public PlayMatchType PendingPlayType { get; private set; } = PlayMatchType.Normal;
	public TeamMode PendingTeamMode { get; private set; } = TeamMode.Solo1v1;
	public string PendingMapId { get; private set; } = "map_cho_dau_moi";
	public int PendingYourTeam { get; private set; } = 1;
	public int PendingTimeoutSeconds { get; private set; } = 15;
	public List<RealtimePlayerDto> PendingPlayers { get; private set; } = new();
	public bool LastQueueJoinedRequeued { get; private set; }
	public bool LastMatchCancelRequeued { get; private set; }
	public int LastMatchCancelPenaltySeconds { get; private set; }

	// Trạng thái Custom Room hiện tại
	public RealtimeCustomRoomDto ActiveCustomRoom { get; private set; }
	public RealtimeCustomInviteDto PendingCustomInvite { get; private set; }
	private string _lastCreatedRoomPlayType = "Custom";

	// Trạng thái Phòng Trận Đấu PvP hiện tại
	public string ActiveRoomId { get; private set; } = string.Empty;
	public string ActiveMatchId { get; private set; } = string.Empty;
	public PlayMatchType ActivePlayType { get; private set; } = PlayMatchType.Normal;
	public TeamMode ActiveTeamMode { get; private set; } = TeamMode.Solo1v1;
	public string ActiveMapId { get; private set; } = "map_cho_dau_moi";
	public int ActiveYourTeam { get; private set; } = 1;
	public string ActiveHostPlayerId { get; private set; } = string.Empty;
	public int ActiveHostTeam { get; private set; } = 1;
	public int ActivePrepTimeoutSeconds { get; private set; } = 35;
	public string ActiveBattlePhase { get; private set; } = string.Empty;
	public Dictionary<string, JsonElement> ActiveCustomConfig { get; private set; }
	public List<RealtimePlayerDto> ActivePlayers { get; private set; } = new();
	public HashSet<string> ActiveReadyPlayerIds { get; } = new();
	public Dictionary<string, RealtimePrepPreviewDto> ActivePrepPreviews { get; } = new();
	public RealtimeBattleEndedDto LastBattleEnded { get; private set; }
	public RealtimeBattleRejoinDto PendingRejoin { get; private set; }
	public bool HasReceivedBattleGo { get; private set; }
	public long ServerGoTimeMs { get; private set; }

	public bool HasActiveBattle => !string.IsNullOrEmpty(ActiveRoomId);
	public bool IsInOnlinePvpMatch => HasActiveBattle && ActivePlayType != PlayMatchType.Bot;
	public bool IsBattleSceneAttached => _battleSceneAttached;
	public bool IsLocalBattleHost =>
		!IsInOnlinePvpMatch ||
		(!string.IsNullOrEmpty(ActiveHostPlayerId) && !string.IsNullOrEmpty(SelfPlayerId)
			? string.Equals(ActiveHostPlayerId, SelfPlayerId, StringComparison.Ordinal)
			: ActiveYourTeam == 1);

	// Main-thread events
	public event Action<bool> ConnectionStateChanged;
	public event Action<string> ServerErrorReceived;
	public event Action<string> KickedReceived;
	public event Action<PlayMatchType, TeamMode, string, int> QueueJoined;
	public event Action QueueCancelled;
	public event Action<string, PlayMatchType, TeamMode, string, int, int, List<RealtimePlayerDto>> MatchFoundReceived;
	public event Action<string, int, int> MatchAcceptProgress;
	public event Action<string, string, bool> MatchCancelled;
	public event Action<RealtimeCustomRoomDto> CustomRoomUpdated;
	public event Action CustomRoomLeft;
	public event Action<string, string> CustomKicked;
	public event Action<RealtimeCustomInviteDto> CustomInviteReceived;
	public event Action<string> CustomInviteSent;
	public event Action<string, string, string> FriendRequestReceived;
	public event Action<string, string, string> FriendRequestAccepted;
	public event Action<JsonElement> MarketListingSold;
	public event Action<JsonElement> AdminNoticeReceived;
	public event Action<string, string, PlayMatchType, TeamMode, string, int, int, List<RealtimePlayerDto>> BattleCreated;
	public event Action<string, string, List<int>, List<string>> BattlePrepSelectionReceived;
	public event Action<string, string, int, int> BattleLoadoutProgress;
	public event Action<string, string, List<RealtimePlayerDto>> BattleStarted;
	public event Action<string, int, int> BattleLoadProgress;
	public event Action<string, long> BattleGoReceived;
	public event Action<string, int> BattleHostChanged;
	public event Action<RealtimeBattleActionDto> BattleActionReceived;
	public event Action<string, int> BattlePlayerDisconnected;
	public event Action<string> BattlePlayerReconnected;
	public event Action<string, string, int, string> BattlePlayerForfeited;
	public event Action<RealtimeBattleRejoinDto> BattleRejoinReceived;
	public event Action<RealtimeBattleEndedDto> BattleEnded;
	public event Action<string> BattleError;
	public event Action<RealtimeChatMessageEventDto> ChatMessageReceived;
	public event Action<RealtimeChatReadEventDto> ChatReadReceived;
	public event Action<RealtimeChannelChatEventDto> WorldChatMessageReceived;
	public event Action<RealtimeChannelChatEventDto> TeamChatMessageReceived;

	public override void _EnterTree()
	{
		Instance = this;
	}

	private volatile bool _disposed;

	public override void _ExitTree()
	{
		_disposed = true;
		Disconnect();
		if (Instance == this)
		{
			Instance = null;
		}
		try { _sendLock.Dispose(); } catch { }
	}

	public override void _Process(double delta)
	{
		int processed = 0;
		while (processed < 64 && _incomingQueue.TryDequeue(out var msg))
		{
			processed++;
			if (msg.ServerTs > 0)
			{
				long localNow = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
				long sampleOffset = msg.ServerTs - localNow;
				ServerClockOffsetMs = _hasClockOffset
					? (long)(ServerClockOffsetMs * 0.8 + sampleOffset * 0.2)
					: sampleOffset;
				_hasClockOffset = true;
			}
			DispatchMainThreadMessage(msg.Type, msg.Payload);
		}

		if (IsSocketConnected && IsInOnlinePvpMatch)
		{
			_pingProbeTimer -= (float)delta;
			if (_pingProbeTimer <= 0f)
			{
				_pingProbeTimer = 3.5f;
				SendPing();
			}
		}
		else
		{
			_pingProbeTimer = 0.5f;
		}

		if (_shouldStayConnected && !_kickedByAnotherDevice && !IsSocketConnected && !IsConnecting)
		{
			var api = ApiClient.Instance;
			if (api != null && !string.IsNullOrWhiteSpace(api.AccessToken))
			{
				_reconnectTimer -= (float)delta;
				if (_reconnectTimer <= 0f)
				{
					_ = ConnectInternalAsync();
				}
			}
		}
	}

	public void ConnectIfLoggedIn()
	{
		var api = ApiClient.Instance;
		if (api == null || string.IsNullOrWhiteSpace(api.AccessToken)) return;

		_shouldStayConnected = true;
		_kickedByAnotherDevice = false;

		if (IsSocketConnected || IsConnecting) return;
		_reconnectTimer = 0f;
		_ = ConnectInternalAsync();
	}

	public void Disconnect()
	{
		_shouldStayConnected = false;
		_kickedByAnotherDevice = false;
		IsConnecting = false;

		while (_queuedOutbound.TryDequeue(out _)) { }
		ClearAllRealtimeState();

		var oldCts = _cts;
		_cts = null;
		try { oldCts?.Cancel(); } catch { }
		try { oldCts?.Dispose(); } catch { }

		var oldWs = _ws;
		_ws = null;
		if (oldWs != null)
		{
			try
			{
				if (oldWs.State == WebSocketState.Open || oldWs.State == WebSocketState.CloseReceived)
				{
					_ = oldWs.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client disconnect", CancellationToken.None);
				}
			}
			catch { }
			try { oldWs.Dispose(); } catch { }
		}
	}

	public void ClearBattleState()
	{
		ActiveRoomId = string.Empty;
		ActiveMatchId = string.Empty;
		ActiveBattlePhase = string.Empty;
		ActiveHostPlayerId = string.Empty;
		ActiveHostTeam = 1;
		ActiveCustomConfig = null;
		ActivePlayers = new List<RealtimePlayerDto>();
		ActiveReadyPlayerIds.Clear();
		ActivePrepPreviews.Clear();
		PendingRejoin = null;
		ActivePendingId = string.Empty;
		PendingPlayers = new List<RealtimePlayerDto>();
		HasReceivedBattleGo = false;
		ServerGoTimeMs = 0;
		_battleSceneAttached = false;
		_pendingBattleActions.Clear();
	}

	public RealtimeBattleRejoinDto ConsumePendingRejoin()
	{
		var r = PendingRejoin;
		PendingRejoin = null;
		return r;
	}

	public void SetBattleSceneAttached(bool attached)
	{
		_battleSceneAttached = attached;
	}

	public List<RealtimeBattleActionDto> ConsumePendingBattleActions()
	{
		var list = new List<RealtimeBattleActionDto>(_pendingBattleActions.Count);
		while (_pendingBattleActions.Count > 0)
		{
			list.Add(_pendingBattleActions.Dequeue());
		}
		return list;
	}

	public void SendBattleLoaded()
	{
		if (!IsInOnlinePvpMatch) return;
		SendMessage("battle_loaded", new { });
	}

	public void SendPing()
	{
		if (!IsSocketConnected) return;
		_lastPingSentUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		SendMessage("ping", new { });
	}

	public void ClearAllRealtimeState()
	{
		ClearBattleState();
		ActiveCustomRoom = null;
		PendingCustomInvite = null;
		LastBattleEnded = null;
	}

	public void DismissPendingCustomInvite()
	{
		PendingCustomInvite = null;
	}

	public void SendQueueJoin(PlayMatchType playType, TeamMode teamMode, string mapId)
	{
		ConnectIfLoggedIn();
		SendMessage("queue_join", new
		{
			playType = FormatPlayType(playType),
			teamMode = FormatTeamMode(teamMode),
			mapId = GameCatalog.ResolveMapForMode(mapId, teamMode, playType).Id
		});
	}

	public void SendQueueCancel()
	{
		SendMessage("queue_cancel", new { });
	}

	public void SendMatchAccept(string pendingId = null)
	{
		string id = string.IsNullOrWhiteSpace(pendingId) ? ActivePendingId : pendingId;
		SendMessage("match_accept", new { pendingId = id });
	}

	public void SendMatchDecline(string pendingId = null)
	{
		string id = string.IsNullOrWhiteSpace(pendingId) ? ActivePendingId : pendingId;
		SendMessage("match_decline", new { pendingId = id });
	}

	public void SendCustomCreate(TeamMode teamMode, string mapId, Dictionary<string, object> customConfig = null, PlayMatchType playType = PlayMatchType.Custom)
	{
		ConnectIfLoggedIn();
		var data = PlayerDataManager.Instance;
		string playTypeStr = playType switch
		{
			PlayMatchType.Normal => "Normal",
			PlayMatchType.Ranked => "Ranked",
			_ => "Custom"
		};
		_lastCreatedRoomPlayType = playTypeStr;
		SendMessage("custom_create", new
		{
			playType = playTypeStr,
			teamMode = FormatTeamMode(teamMode),
			mapId = GameCatalog.ResolveMapForMode(mapId, teamMode, playType).Id,
			customConfig = customConfig ?? new Dictionary<string, object>(),
			selectedCharacterId = data?.ActiveCharacter?.Id ?? 0,
			avatarFrameIndex = data?.AvatarFrameIndex ?? 0,
			avatarStyleIndex = data?.AvatarStyleIndex ?? 0
		});
	}

	public void SendCustomJoin(string roomCode)
	{
		if (string.IsNullOrWhiteSpace(roomCode)) return;
		ConnectIfLoggedIn();
		if (PendingCustomInvite != null && !string.IsNullOrWhiteSpace(PendingCustomInvite.PlayType))
		{
			_lastCreatedRoomPlayType = PendingCustomInvite.PlayType;
		}
		else
		{
			_lastCreatedRoomPlayType = "Custom";
		}
		PendingCustomInvite = null;
		var data = PlayerDataManager.Instance;
		SendMessage("custom_join", new
		{
			roomCode = roomCode.Trim().ToUpperInvariant(),
			selectedCharacterId = data?.ActiveCharacter?.Id ?? 0,
			avatarFrameIndex = data?.AvatarFrameIndex ?? 0,
			avatarStyleIndex = data?.AvatarStyleIndex ?? 0
		});
	}

	public void SendCustomSwitchTeam()
	{
		SendMessage("custom_switch_team", new { });
	}

	public void SendCustomToggleReady()
	{
		SendMessage("custom_toggle_ready", new { });
	}

	public void SendCustomCancelSearch()
	{
		SendMessage("custom_cancel_search", new { });
	}

	public void SendCustomUpdateSettings(TeamMode teamMode, string mapId, Dictionary<string, object> customConfig)
	{
		SendMessage("custom_update_settings", new
		{
			teamMode = FormatTeamMode(teamMode),
			mapId = GameCatalog.ResolveMapForMode(mapId, teamMode, PlayMatchType.Custom).Id,
			customConfig = customConfig ?? new Dictionary<string, object>()
		});
	}

	public void SendCustomSyncProfile(int selectedCharacterId, int avatarFrameIndex, int avatarStyleIndex)
	{
		if (ActiveCustomRoom == null) return;
		SendMessage("custom_sync_profile", new
		{
			selectedCharacterId,
			avatarFrameIndex,
			avatarStyleIndex
		});
	}

	public void QueueAutoInviteOnNextRoom(string targetPlayerId)
	{
		_pendingAutoInvitePlayerId = targetPlayerId?.Trim() ?? string.Empty;
	}

	public void SendCustomInvite(string targetPlayerId)
	{
		if (string.IsNullOrWhiteSpace(targetPlayerId)) return;
		ConnectIfLoggedIn();
		SendMessage("custom_invite", new { targetPlayerId = targetPlayerId.Trim() });
	}

	public void SendCustomLeave()
	{
		SendMessage("custom_leave", new { });
	}

	public void SendCustomKick(string targetPlayerId)
	{
		if (string.IsNullOrWhiteSpace(targetPlayerId)) return;
		SendMessage("custom_kick", new { targetPlayerId = targetPlayerId.Trim() });
	}

	public void SendCustomStart()
	{
		SendMessage("custom_start", new { });
	}

	public void SendBattlePrepSelection(int[] characterIds, string[] itemIds)
	{
		if (!IsInOnlinePvpMatch) return;
		SendMessage("battle_prep_selection", new
		{
			characterIds = characterIds ?? Array.Empty<int>(),
			itemIds = itemIds ?? Array.Empty<string>()
		});
	}

	public void SendBattleLoadoutReady(int[] characterIds, string[] itemIds)
	{
		SendMessage("battle_loadout_ready", new
		{
			characterIds = characterIds ?? Array.Empty<int>(),
			itemIds = itemIds ?? Array.Empty<string>()
		});
	}

	public void SendBattleRejoin()
	{
		if (!IsSocketConnected) return;
		SendMessage("battle_rejoin", new { });
	}

	public void SendBattleAction(string action, object data = null)
	{
		if (!IsInOnlinePvpMatch || string.IsNullOrWhiteSpace(action)) return;
		SendMessage("battle_action", new
		{
			action,
			data = data ?? new { }
		});
	}

	public void SendTeamPing(string pingType, Vector2 worldPos)
	{
		SendBattleAction("team_ping", new Dictionary<string, object>
		{
			["pingType"] = pingType ?? "",
			["x"] = worldPos.X,
			["y"] = worldPos.Y
		});
	}

	public void SendSticker(string stickerId)
	{
		SendBattleAction("sticker", new Dictionary<string, object>
		{
			["stickerId"] = stickerId ?? ""
		});
	}

	public void SendBattleFinishReport(int? winnerTeam, string result = null, bool authoritative = false, object summary = null)
	{
		if (!IsInOnlinePvpMatch) return;
		SendMessage("battle_finish_report", new
		{
			winnerTeam,
			result,
			authoritative,
			summary
		});
	}

	public void SendBattleForfeit()
	{
		if (!HasActiveBattle) return;
		SendMessage("battle_forfeit", new { });
	}

	private void SendMessage(string type, object payload)
	{
		string json = JsonSerializer.Serialize(new { type, payload }, JsonOptions);
		if (!IsSocketConnected)
		{
			if (_shouldStayConnected)
			{
				_queuedOutbound.Enqueue(json);
				if (!IsConnecting) _ = ConnectInternalAsync();
			}
			return;
		}
		_ = SendRawJsonAsync(json);
	}

	private async Task SendRawJsonAsync(string json)
	{
		if (_disposed) return;
		var socket = _ws;
		if (socket == null || socket.State != WebSocketState.Open) return;

		byte[] bytes = Encoding.UTF8.GetBytes(json);
		bool entered = false;
		try
		{
			await _sendLock.WaitAsync();
			entered = true;
			if (!_disposed && _ws != null && _ws.State == WebSocketState.Open)
			{
				await _ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
			}
		}
		catch (ObjectDisposedException)
		{
			// Autoload đang thoát — bỏ qua an toàn
		}
		catch (Exception ex)
		{
			GD.PushWarning($"[RealtimeMatchClient] Lỗi gửi WS: {ex.Message}");
		}
		finally
		{
			if (entered && !_disposed)
			{
				try { _sendLock.Release(); } catch (ObjectDisposedException) { }
			}
		}
	}

	private async Task ConnectInternalAsync()
	{
		if (IsConnecting || IsSocketConnected) return;

		var api = ApiClient.Instance;
		if (api == null || string.IsNullOrWhiteSpace(api.AccessToken)) return;

		IsConnecting = true;
		var socket = new ClientWebSocket();
		socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(25);
		var cts = new CancellationTokenSource();

		try
		{
			string wsUrl = BuildWebSocketUrl(api.BaseUrl, api.AccessToken);
			using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
			connectCts.CancelAfter(TimeSpan.FromSeconds(20));

			await socket.ConnectAsync(new Uri(wsUrl), connectCts.Token);

			_ws = socket;
			_cts = cts;
			IsConnecting = false;
			_reconnectAttempt = 0;

			_incomingQueue.Enqueue(("_ws_connected", default, 0));

			// Đẩy các lệnh đang chờ trong hàng đợi gửi
			while (_queuedOutbound.TryDequeue(out string pendingJson))
			{
				await SendRawJsonAsync(pendingJson);
			}

			// Nếu vừa mất mạng giữa trận rồi kết nối lại -> xin đồng bộ lại phòng trận
			if (HasActiveBattle)
			{
				string rejoinJson = JsonSerializer.Serialize(new { type = "battle_rejoin", payload = new { } }, JsonOptions);
				await SendRawJsonAsync(rejoinJson);
			}

			_ = Task.Run(() => ReceiveLoopAsync(socket, cts.Token));
		}
		catch (Exception ex)
		{
			IsConnecting = false;
			try { socket.Dispose(); } catch { }
			try { cts.Dispose(); } catch { }

			_reconnectAttempt = Mathf.Min(_reconnectAttempt + 1, 4);
			_reconnectTimer = _reconnectAttempt switch
			{
				1 => 3f,
				2 => 5f,
				3 => 8f,
				_ => 12f
			};
			GD.PushWarning($"[RealtimeMatchClient] Kết nối WS thất bại (thử lại sau {_reconnectTimer:0}s): {ex.Message}");
		}
	}

	private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken ct)
	{
		byte[] buffer = new byte[8192];
		int closeCode = 0;

		try
		{
			while (!ct.IsCancellationRequested && socket.State == WebSocketState.Open)
			{
				using var ms = new MemoryStream();
				WebSocketReceiveResult result;
				do
				{
					result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
					if (result.MessageType == WebSocketMessageType.Close)
					{
						closeCode = (int)(result.CloseStatus ?? 0);
						break;
					}
					if (result.Count > 0)
					{
						ms.Write(buffer, 0, result.Count);
					}
				}
				while (!result.EndOfMessage);

				if (result.MessageType == WebSocketMessageType.Close)
				{
					break;
				}

				if (result.MessageType == WebSocketMessageType.Text && ms.Length > 0)
				{
					string text = Encoding.UTF8.GetString(ms.ToArray());
					try
					{
						using var doc = JsonDocument.Parse(text);
						var root = doc.RootElement;
						if (root.TryGetProperty("type", out var typeProp) && typeProp.ValueKind == JsonValueKind.String)
						{
							string type = typeProp.GetString() ?? string.Empty;
							JsonElement payload = root.TryGetProperty("payload", out var payloadProp)
								? payloadProp.Clone()
								: default;
							long serverTs = root.TryGetProperty("ts", out var tsProp) && tsProp.ValueKind == JsonValueKind.Number && tsProp.TryGetInt64(out long tsVal)
								? tsVal
								: 0;
							_incomingQueue.Enqueue((type, payload, serverTs));
						}
					}
					catch (Exception parseEx)
					{
						GD.PushWarning($"[RealtimeMatchClient] Lỗi đọc JSON WS: {parseEx.Message}");
					}
				}
			}
		}
		catch (OperationCanceledException) { }
		catch (Exception ex)
		{
			GD.PushWarning($"[RealtimeMatchClient] Ngắt kết nối WS: {ex.Message}");
		}
		finally
		{
			if (socket.CloseStatus.HasValue)
			{
				closeCode = (int)socket.CloseStatus.Value;
			}
			if (ReferenceEquals(_ws, socket))
			{
				_ws = null;
			}
			try { socket.Dispose(); } catch { }

			string disconnectPayload = JsonSerializer.Serialize(new { closeCode }, JsonOptions);
			using var doc = JsonDocument.Parse(disconnectPayload);
			_incomingQueue.Enqueue(("_ws_disconnected", doc.RootElement.Clone(), 0));
		}
	}

	private void DispatchMainThreadMessage(string type, JsonElement payload)
	{
		switch (type)
		{
			case "_ws_connected":
				ConnectionStateChanged?.Invoke(true);
				break;

			case "_ws_disconnected":
			{
				int closeCode = GetInt(payload, "closeCode", 0);
				ConnectionStateChanged?.Invoke(false);

				if (closeCode == 4002 || closeCode == 4003)
				{
					_kickedByAnotherDevice = true;
					_shouldStayConnected = false;
				}
				else if (closeCode == 4001 && _shouldStayConnected)
				{
					// AccessToken hết hạn -> làm mới token qua ApiClient trước khi nối lại WS
					_reconnectTimer = 4f;
					_ = RefreshAccessTokenBeforeReconnectAsync();
				}
				else if (_shouldStayConnected)
				{
					_reconnectAttempt = Mathf.Min(_reconnectAttempt + 1, 4);
					_reconnectTimer = _reconnectAttempt <= 1 ? 2.5f : 5f;
				}
				break;
			}

			case "pong":
				if (_lastPingSentUtcMs > 0)
				{
					long rtt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _lastPingSentUtcMs;
					if (rtt >= 0 && rtt < 15000)
					{
						CurrentPingMs = CurrentPingMs < 0
							? (int)rtt
							: Mathf.RoundToInt(CurrentPingMs * 0.65f + rtt * 0.35f);
					}
					_lastPingSentUtcMs = 0;
				}
				break;

			case "connected":
			{
				OnlineCount = GetInt(payload, "onlineCount", 1);
				if (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("player", out var pEl))
				{
					SelfPlayerId = GetString(pEl, "id");
				}
				GD.Print($"[RealtimeMatchClient] Đã kết nối WebSocket thành công! Online: {OnlineCount}");
				break;
			}

			case "kicked":
			{
				_kickedByAnotherDevice = true;
				_shouldStayConnected = false;
				string reason = GetString(payload, "reason", "Tài khoản đang đăng nhập ở thiết bị khác!");
				KickedReceived?.Invoke(reason);
				ServerErrorReceived?.Invoke(reason);
				break;
			}

			case "error":
			{
				string msg = GetString(payload, "message", "Đã xảy ra lỗi kết nối!");
				ServerErrorReceived?.Invoke(msg);
				break;
			}

			case "queue_joined":
			{
				var playType = ParsePlayType(GetString(payload, "playType"));
				var teamMode = ParseTeamMode(GetString(payload, "teamMode"));
				string mapId = GetString(payload, "mapId", "map_cho_dau_moi");
				int queueSize = GetInt(payload, "queueSize", 1);
				LastQueueJoinedRequeued = GetBool(payload, "requeued", false);
				QueueJoined?.Invoke(playType, teamMode, mapId, queueSize);
				break;
			}

			case "queue_cancelled":
				QueueCancelled?.Invoke();
				break;

			case "match_found":
			{
				ActiveCustomRoom = null;
				ActivePendingId = GetString(payload, "pendingId");
				PendingPlayType = ParsePlayType(GetString(payload, "playType"));
				PendingTeamMode = ParseTeamMode(GetString(payload, "teamMode"));
				PendingMapId = GetString(payload, "mapId", "map_cho_dau_moi");
				PendingYourTeam = GetInt(payload, "yourTeam", 1);
				PendingTimeoutSeconds = GetInt(payload, "timeoutSeconds", 15);
				PendingPlayers = DeserializeProp<List<RealtimePlayerDto>>(payload, "players") ?? new List<RealtimePlayerDto>();
				MatchFoundReceived?.Invoke(ActivePendingId, PendingPlayType, PendingTeamMode, PendingMapId, PendingYourTeam, PendingTimeoutSeconds, PendingPlayers);
				break;
			}

			case "match_accept_progress":
			{
				string pendingId = GetString(payload, "pendingId");
				int accepted = GetInt(payload, "acceptedCount", 0);
				int total = GetInt(payload, "totalCount", 2);
				MatchAcceptProgress?.Invoke(pendingId, accepted, total);
				break;
			}

			case "match_cancelled":
			{
				string pendingId = GetString(payload, "pendingId");
				string reason = GetString(payload, "reason", "Trận đấu đã bị hủy!");
				bool declinedByMe = GetBool(payload, "declinedByMe", false);
				LastMatchCancelRequeued = GetBool(payload, "requeued", false);
				LastMatchCancelPenaltySeconds = GetInt(payload, "penaltySeconds", 0);
				ActivePendingId = string.Empty;
				PendingPlayers = new List<RealtimePlayerDto>();
				MatchCancelled?.Invoke(pendingId, reason, declinedByMe);
				break;
			}

			case "custom_room_updated":
			{
				var room = DeserializeSelf<RealtimeCustomRoomDto>(payload);
				if (room != null)
				{
					// Dự phòng khi server chưa trả trường playType (chờ deploy backend mới)
					bool hasPlayTypeField = payload.ValueKind == JsonValueKind.Object
						&& payload.TryGetProperty("playType", out var ptEl)
						&& ptEl.ValueKind == JsonValueKind.String
						&& !string.IsNullOrWhiteSpace(ptEl.GetString());
					if (!hasPlayTypeField)
					{
						room.PlayType = !string.IsNullOrWhiteSpace(ActiveCustomRoom?.PlayType)
							? ActiveCustomRoom.PlayType
							: _lastCreatedRoomPlayType;
					}
				}
				ActiveCustomRoom = room;
				if (room?.CustomConfig != null)
				{
					ActiveCustomConfig = room.CustomConfig;
				}
				if (room != null && !string.IsNullOrWhiteSpace(SelfPlayerId)
					&& string.Equals(room.HostId, SelfPlayerId, StringComparison.Ordinal)
					&& !string.IsNullOrWhiteSpace(_pendingAutoInvitePlayerId))
				{
					string target = _pendingAutoInvitePlayerId;
					SendCustomInvite(target);
					_pendingAutoInvitePlayerId = string.Empty;
				}
				if (room != null) CustomRoomUpdated?.Invoke(room);
				break;
			}

			case "custom_left":
				ActiveCustomRoom = null;
				_lastCreatedRoomPlayType = "Custom";
				CustomRoomLeft?.Invoke();
				break;

			case "custom_kicked":
			{
				ActiveCustomRoom = null;
				string roomCode = GetString(payload, "roomCode");
				string reason = GetString(payload, "reason", "Bạn đã bị mời ra khỏi phòng Custom!");
				CustomKicked?.Invoke(roomCode, reason);
				break;
			}

			case "custom_invite_received":
			{
				var invite = DeserializeSelf<RealtimeCustomInviteDto>(payload);
				PendingCustomInvite = invite;
				if (invite != null) CustomInviteReceived?.Invoke(invite);
				break;
			}

			case "custom_invite_sent":
				CustomInviteSent?.Invoke(GetString(payload, "targetPlayerId"));
				break;

			case "battle_created":
			{
				ActiveCustomRoom = null;
				ActivePendingId = string.Empty;
				PendingPlayers = new List<RealtimePlayerDto>();
				LastBattleEnded = null;
				PendingRejoin = null;
				ActiveReadyPlayerIds.Clear();
				ActivePrepPreviews.Clear();

				ActiveRoomId = GetString(payload, "roomId");
				ActiveMatchId = GetString(payload, "matchId");
				ActivePlayType = ParsePlayType(GetString(payload, "playType"));
				ActiveTeamMode = ParseTeamMode(GetString(payload, "teamMode"));
				ActiveMapId = GetString(payload, "mapId", "map_cho_dau_moi");
				ActiveYourTeam = GetInt(payload, "yourTeam", 1);
				ActiveHostPlayerId = GetString(payload, "hostPlayerId");
				ActiveHostTeam = GetInt(payload, "hostTeam", 1);
				ActivePrepTimeoutSeconds = GetInt(payload, "prepTimeoutSeconds", 35);
				ActiveBattlePhase = "prep";
				ActiveCustomConfig = DeserializeProp<Dictionary<string, JsonElement>>(payload, "customConfig");
				ActivePlayers = DeserializeProp<List<RealtimePlayerDto>>(payload, "players") ?? new List<RealtimePlayerDto>();
				if (string.IsNullOrEmpty(ActiveHostPlayerId) && ActivePlayers.Count > 0)
				{
					var h = ActivePlayers.Find(p => p.IsHost) ?? ActivePlayers.Find(p => p.Team == 1) ?? ActivePlayers[0];
					ActiveHostPlayerId = h?.Id ?? string.Empty;
					ActiveHostTeam = h?.Team ?? 1;
				}

				SyncMatchConfigToPlayerData();

				BattleCreated?.Invoke(ActiveRoomId, ActiveMatchId, ActivePlayType, ActiveTeamMode, ActiveMapId, ActiveYourTeam, ActivePrepTimeoutSeconds, ActivePlayers);
				break;
			}

			case "battle_prep_selection":
			{
				string roomId = GetString(payload, "roomId", ActiveRoomId);
				string playerId = GetString(payload, "playerId");
				var charIds = DeserializeProp<List<int>>(payload, "characterIds") ?? new List<int>();
				var itemIds = DeserializeProp<List<string>>(payload, "itemIds") ?? new List<string>();
				if (!string.IsNullOrEmpty(playerId))
				{
					ActivePrepPreviews[playerId] = new RealtimePrepPreviewDto
					{
						CharacterIds = charIds,
						ItemIds = itemIds
					};
				}
				BattlePrepSelectionReceived?.Invoke(roomId, playerId, charIds, itemIds);
				break;
			}

			case "battle_loadout_progress":
			{
				string roomId = GetString(payload, "roomId");
				string playerId = GetString(payload, "playerId");
				int readyCount = GetInt(payload, "readyCount", 0);
				int totalCount = GetInt(payload, "totalCount", 2);
				if (!string.IsNullOrEmpty(playerId))
				{
					ActiveReadyPlayerIds.Add(playerId);
					var charIds = DeserializeProp<List<int>>(payload, "characterIds");
					var itemIds = DeserializeProp<List<string>>(payload, "itemIds");
					if (charIds != null || itemIds != null)
					{
						ActivePrepPreviews[playerId] = new RealtimePrepPreviewDto
						{
							CharacterIds = charIds ?? new List<int>(),
							ItemIds = itemIds ?? new List<string>()
						};
					}
				}
				BattleLoadoutProgress?.Invoke(roomId, playerId, readyCount, totalCount);
				break;
			}

			case "battle_start":
			{
				ActiveRoomId = GetString(payload, "roomId", ActiveRoomId);
				ActiveMatchId = GetString(payload, "matchId", ActiveMatchId);
				ActiveYourTeam = GetInt(payload, "yourTeam", ActiveYourTeam);
				string hostId = GetString(payload, "hostPlayerId");
				if (!string.IsNullOrEmpty(hostId)) ActiveHostPlayerId = hostId;
				ActiveHostTeam = GetInt(payload, "hostTeam", ActiveHostTeam);
				ActiveBattlePhase = "playing";
				HasReceivedBattleGo = false;
				ServerGoTimeMs = 0;
				_battleSceneAttached = false;
				_pendingBattleActions.Clear();
				var players = DeserializeProp<List<RealtimePlayerDto>>(payload, "players");
				if (players != null && players.Count > 0)
				{
					ActivePlayers = players;
					if (string.IsNullOrEmpty(ActiveHostPlayerId))
					{
						var h = players.Find(p => p.IsHost) ?? players.Find(p => p.Team == 1) ?? players[0];
						ActiveHostPlayerId = h?.Id ?? string.Empty;
						ActiveHostTeam = h?.Team ?? 1;
					}
					var selfPlayer = players.Find(p => !string.IsNullOrEmpty(SelfPlayerId) && p.Id == SelfPlayerId);
					if (selfPlayer?.Loadout?.ItemIds != null)
					{
						PlayerDataManager.Instance?.MarkOnlineMatchItemsPreConsumed(selfPlayer.Loadout.ItemIds);
					}
				}
				BattleStarted?.Invoke(ActiveRoomId, ActiveMatchId, ActivePlayers);
				break;
			}

			case "battle_host_changed":
			{
				string nextHostId = GetString(payload, "hostPlayerId");
				int nextHostTeam = GetInt(payload, "hostTeam", ActiveHostTeam);
				if (!string.IsNullOrEmpty(nextHostId))
				{
					ActiveHostPlayerId = nextHostId;
					ActiveHostTeam = nextHostTeam;
					if (ActivePlayers != null)
					{
						foreach (var p in ActivePlayers)
						{
							if (p != null) p.IsHost = string.Equals(p.Id, nextHostId, StringComparison.Ordinal);
						}
					}
					BattleHostChanged?.Invoke(ActiveHostPlayerId, ActiveHostTeam);
				}
				break;
			}

			case "battle_load_progress":
			{
				string roomId = GetString(payload, "roomId", ActiveRoomId);
				int loadedCount = GetInt(payload, "loadedCount", 1);
				int totalCount = GetInt(payload, "totalCount", 2);
				BattleLoadProgress?.Invoke(roomId, loadedCount, totalCount);
				break;
			}

			case "battle_go":
			{
				string roomId = GetString(payload, "roomId", ActiveRoomId);
				HasReceivedBattleGo = true;
				ServerGoTimeMs = GetLong(payload, "serverGoTime", EstimatedServerNowMs);
				BattleGoReceived?.Invoke(roomId, ServerGoTimeMs);
				break;
			}

			case "battle_action":
			{
				var actionDto = DeserializeSelf<RealtimeBattleActionDto>(payload);
				if (actionDto != null)
				{
					if (_battleSceneAttached)
					{
						BattleActionReceived?.Invoke(actionDto);
					}
					else if (_pendingBattleActions.Count < 64)
					{
						_pendingBattleActions.Enqueue(actionDto);
					}
				}
				break;
			}

			case "battle_player_disconnected":
				BattlePlayerDisconnected?.Invoke(GetString(payload, "playerId"), GetInt(payload, "graceSeconds", 15));
				break;

			case "battle_player_reconnected":
				BattlePlayerReconnected?.Invoke(GetString(payload, "playerId"));
				break;

			case "battle_player_forfeited":
				BattlePlayerForfeited?.Invoke(
					GetString(payload, "playerId"),
					GetString(payload, "displayName", "Người chơi"),
					GetInt(payload, "team", 1),
					GetString(payload, "reason", "forfeit"));
				break;

			case "battle_ended":
			{
				var endedDto = DeserializeSelf<RealtimeBattleEndedDto>(payload);
				ActiveBattlePhase = "ended";
				LastBattleEnded = endedDto;
				if (endedDto != null)
				{
					BattleEnded?.Invoke(endedDto);
				}
				break;
			}

			case "battle_error":
			{
				string msg = GetString(payload, "message", "Không thể khởi tạo phòng trận đấu!");
				ClearBattleState();
				BattleError?.Invoke(msg);
				ServerErrorReceived?.Invoke(msg);
				break;
			}

			case "battle_rejoin_result":
			{
				bool inBattle = GetBool(payload, "inBattle", false);
				if (!inBattle)
				{
					ClearBattleState();
					BattleRejoinReceived?.Invoke(new RealtimeBattleRejoinDto { InBattle = false });
				}
				else
				{
					ActiveRoomId = GetString(payload, "roomId", ActiveRoomId);
					ActiveMatchId = GetString(payload, "matchId", ActiveMatchId);
					ActiveBattlePhase = GetString(payload, "phase", ActiveBattlePhase);
					ActivePlayType = ParsePlayType(GetString(payload, "playType", FormatPlayType(ActivePlayType)));
					ActiveTeamMode = ParseTeamMode(GetString(payload, "teamMode", FormatTeamMode(ActiveTeamMode)));
					ActiveMapId = GetString(payload, "mapId", string.IsNullOrEmpty(ActiveMapId) ? "map_cho_dau_moi" : ActiveMapId);
					ActiveYourTeam = GetInt(payload, "yourTeam", ActiveYourTeam);
					string hostId = GetString(payload, "hostPlayerId");
					if (!string.IsNullOrEmpty(hostId)) ActiveHostPlayerId = hostId;
					ActiveHostTeam = GetInt(payload, "hostTeam", ActiveHostTeam);

					int prepRem = GetInt(payload, "prepRemainingSeconds", 0);
					if (prepRem > 0) ActivePrepTimeoutSeconds = prepRem;

					bool goSent = GetBool(payload, "goSent", HasReceivedBattleGo);
					HasReceivedBattleGo = goSent;
					ServerGoTimeMs = GetLong(payload, "serverGoTime", ServerGoTimeMs);

					var cfg = DeserializeProp<Dictionary<string, JsonElement>>(payload, "customConfig");
					if (cfg != null) ActiveCustomConfig = cfg;

					var players = DeserializeProp<List<RealtimePlayerDto>>(payload, "players");
					if (players != null && players.Count > 0) ActivePlayers = players;
					if (string.IsNullOrEmpty(ActiveHostPlayerId) && ActivePlayers.Count > 0)
					{
						var h = ActivePlayers.Find(p => p.IsHost) ?? ActivePlayers.Find(p => p.Team == 1) ?? ActivePlayers[0];
						ActiveHostPlayerId = h?.Id ?? string.Empty;
						ActiveHostTeam = h?.Team ?? 1;
					}

					var readyIds = DeserializeProp<List<string>>(payload, "readyPlayerIds") ?? new List<string>();
					ActiveReadyPlayerIds.Clear();
					foreach (string rid in readyIds)
					{
						if (!string.IsNullOrEmpty(rid)) ActiveReadyPlayerIds.Add(rid);
					}
					ActivePrepPreviews.Clear();
					foreach (var p in ActivePlayers)
					{
						if (p == null || string.IsNullOrEmpty(p.Id)) continue;
						if (p.PrepPreview != null)
						{
							ActivePrepPreviews[p.Id] = p.PrepPreview;
						}
						else if (p.Loadout != null)
						{
							ActivePrepPreviews[p.Id] = new RealtimePrepPreviewDto
							{
								CharacterIds = p.Loadout.CharacterIds ?? new List<int>(),
								ItemIds = p.Loadout.ItemIds ?? new List<string>()
							};
						}
					}

					SyncMatchConfigToPlayerData();

					// Khôi phục lại đội hình & vật phẩm của chính mình nếu app vừa mở lại giữa trận
					var data = PlayerDataManager.Instance;
					if (data != null)
					{
						string scenePath = GameCatalog.GetScenePathForMode(ActiveMapId, ActiveTeamMode);
						if (!string.IsNullOrEmpty(scenePath))
						{
							data.ActiveMatchScenePath = scenePath;
						}
						var selfPlayer = ActivePlayers.Find(p => !string.IsNullOrEmpty(SelfPlayerId) && p.Id == SelfPlayerId);
						if (selfPlayer?.Loadout != null)
						{
							if (selfPlayer.Loadout.CharacterIds is { Count: > 0 })
							{
								var charIndices = new List<int>();
								var catalogChars = data.Characters;
								foreach (int charId in selfPlayer.Loadout.CharacterIds)
								{
									for (int idx = 0; idx < catalogChars.Length; idx++)
									{
										if (catalogChars[idx].Id == charId)
										{
											charIndices.Add(idx);
											break;
										}
									}
								}
								if (charIndices.Count > 0) data.ActiveMatchCharacterIndices = charIndices.ToArray();
							}
							if (selfPlayer.Loadout.ItemIds != null)
							{
								data.ActiveMatchItemIds = selfPlayer.Loadout.ItemIds.ToArray();
								data.MarkOnlineMatchItemsPreConsumed(selfPlayer.Loadout.ItemIds);
							}
						}
					}

					RealtimeBattleActionDto lastSyncDto = null;
					if (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("lastStateSync", out var syncEl) && syncEl.ValueKind == JsonValueKind.Object)
					{
						lastSyncDto = new RealtimeBattleActionDto
						{
							RoomId = ActiveRoomId,
							Action = "state_sync",
							SenderId = GetString(syncEl, "senderId", ActiveHostPlayerId),
							SenderTeam = GetInt(syncEl, "senderTeam", ActiveHostTeam),
							ServerTime = GetLong(syncEl, "serverTime", EstimatedServerNowMs),
							Data = syncEl.TryGetProperty("data", out var dataEl) ? dataEl.Clone() : default
						};

						if (lastSyncDto.Data.ValueKind == JsonValueKind.Object)
						{
							if (_battleSceneAttached)
							{
								BattleActionReceived?.Invoke(lastSyncDto);
							}
							else
							{
								_pendingBattleActions.Enqueue(lastSyncDto);
							}
						}
					}

					var rejoinDto = new RealtimeBattleRejoinDto
					{
						InBattle = true,
						AutoDetected = GetBool(payload, "autoDetected", false),
						RoomId = ActiveRoomId,
						MatchId = ActiveMatchId,
						Phase = ActiveBattlePhase,
						PlayType = ActivePlayType,
						TeamMode = ActiveTeamMode,
						MapId = ActiveMapId,
						YourTeam = ActiveYourTeam,
						HostPlayerId = ActiveHostPlayerId,
						HostTeam = ActiveHostTeam,
						PrepRemainingSeconds = prepRem,
						GoSent = goSent,
						ServerGoTime = ServerGoTimeMs,
						ReadyPlayerIds = readyIds,
						Players = ActivePlayers,
						LastStateSync = lastSyncDto
					};

					if (!_battleSceneAttached)
					{
						PendingRejoin = rejoinDto;
					}
					BattleRejoinReceived?.Invoke(rejoinDto);
				}
				break;
			}

			case "chat_message":
			{
				var chatEvt = DeserializeSelf<RealtimeChatMessageEventDto>(payload);
				if (chatEvt?.Message != null)
				{
					ChatMessageReceived?.Invoke(chatEvt);
				}
				break;
			}

			case "chat_read":
			{
				var readEvt = DeserializeSelf<RealtimeChatReadEventDto>(payload);
				if (readEvt != null)
				{
					ChatReadReceived?.Invoke(readEvt);
				}
				break;
			}

			case "world_chat_message":
			{
				var worldEvt = DeserializeSelf<RealtimeChannelChatEventDto>(payload);
				if (worldEvt?.Message != null)
				{
					WorldChatMessageReceived?.Invoke(worldEvt);
				}
				break;
			}

			case "team_chat_message":
			{
				var teamEvt = DeserializeSelf<RealtimeChannelChatEventDto>(payload);
				if (teamEvt?.Message != null)
				{
					TeamChatMessageReceived?.Invoke(teamEvt);
				}
				break;
			}

			case "friend_request_received":
				FriendRequestReceived?.Invoke(
					GetString(payload, "fromPlayerId"),
					GetString(payload, "fromDisplayName", "Người chơi"),
					GetString(payload, "fromPlayerCode"));
				break;

			case "friend_request_accepted":
				FriendRequestAccepted?.Invoke(
					GetString(payload, "byPlayerId"),
					GetString(payload, "byDisplayName", "Người chơi"),
					GetString(payload, "byPlayerCode"));
				break;

			case "market_listing_sold":
				MarketListingSold?.Invoke(payload.Clone());
				break;

			case "admin_notice":
			case "admin_notification":
			case "admin_broadcast":
				AdminNoticeReceived?.Invoke(payload.Clone());
				break;
		}
	}

	private void SyncMatchConfigToPlayerData()
	{
		var data = PlayerDataManager.Instance;
		if (data == null) return;

		data.ActiveServerMatchId = ActiveMatchId;
		int specCount = ReadCustomInt(ActiveCustomConfig, "spectatorCount", "spectatorSeats", data.CustomSpectatorCount);
		int matchMins = ReadCustomInt(ActiveCustomConfig, "matchMinutes", null, data.CustomMatchMinutes);
		int startRed = ReadCustomInt(ActiveCustomConfig, "startingRedRadish", null, data.CustomStartingRedRadish);
		int startWhite = ReadCustomInt(ActiveCustomConfig, "startingWhiteRadish", null, data.CustomStartingWhiteRadish);
		bool allowCons = ReadCustomBool(ActiveCustomConfig, "allowConsumables", null, data.CustomAllowConsumables);
		bool isPriv = ReadCustomBool(ActiveCustomConfig, "isPrivate", "isPrivateRoom", data.CustomIsPrivate);

		data.SetMatchConfiguration(ActivePlayType, ActiveTeamMode, ActiveMapId, data.SelectedBotDifficulty,
			specCount, matchMins, startRed, startWhite, allowCons, isPriv, syncToServer: false);
		string scenePath = GameCatalog.GetScenePathForMode(ActiveMapId, ActiveTeamMode);
		if (!string.IsNullOrEmpty(scenePath))
		{
			data.ActiveMatchScenePath = scenePath;
		}
	}

	private static int ReadCustomInt(Dictionary<string, JsonElement> cfg, string key, string legacyKey, int fallback)
	{
		if (cfg == null) return fallback;
		if (cfg.TryGetValue(key, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v)) return v;
		if (!string.IsNullOrEmpty(legacyKey) && cfg.TryGetValue(legacyKey, out var leg) && leg.ValueKind == JsonValueKind.Number && leg.TryGetInt32(out int lv)) return lv;
		return fallback;
	}

	private static bool ReadCustomBool(Dictionary<string, JsonElement> cfg, string key, string legacyKey, bool fallback)
	{
		if (cfg == null) return fallback;
		if (cfg.TryGetValue(key, out var el) && (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False)) return el.GetBoolean();
		if (!string.IsNullOrEmpty(legacyKey) && cfg.TryGetValue(legacyKey, out var leg) && (leg.ValueKind == JsonValueKind.True || leg.ValueKind == JsonValueKind.False)) return leg.GetBoolean();
		return fallback;
	}

	private async Task RefreshAccessTokenBeforeReconnectAsync()
	{
		var api = ApiClient.Instance;
		if (api == null) return;
		try
		{
			await api.GetFullProfileAsync();
		}
		catch { }
	}

	private static string BuildWebSocketUrl(string baseUrl, string accessToken)
	{
		string trimmed = (baseUrl ?? ApiClient.DefaultBaseUrl).Trim().TrimEnd('/');
		string wsBase;
		if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			wsBase = "wss://" + trimmed.Substring("https://".Length);
		}
		else if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
		{
			wsBase = "ws://" + trimmed.Substring("http://".Length);
		}
		else
		{
			wsBase = "wss://" + trimmed;
		}
		return $"{wsBase}/ws?token={Uri.EscapeDataString(accessToken)}";
	}

	public static string FormatPlayType(PlayMatchType playType) => playType switch
	{
		PlayMatchType.Ranked => "Ranked",
		PlayMatchType.Bot => "Bot",
		PlayMatchType.Custom => "Custom",
		_ => "Normal"
	};

	public static string FormatTeamMode(TeamMode teamMode) =>
		teamMode == TeamMode.Duo2v2 ? "2v2" : "1v1";

	public static PlayMatchType ParsePlayType(string raw) => raw switch
	{
		"Ranked" => PlayMatchType.Ranked,
		"Bot" => PlayMatchType.Bot,
		"Custom" => PlayMatchType.Custom,
		_ => PlayMatchType.Normal
	};

	public static TeamMode ParseTeamMode(string raw) =>
		string.Equals(raw, "2v2", StringComparison.OrdinalIgnoreCase)
			? TeamMode.Duo2v2
			: TeamMode.Solo1v1;

	private static string GetString(JsonElement obj, string prop, string fallback = "")
	{
		if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String)
		{
			return el.GetString() ?? fallback;
		}
		return fallback;
	}

	private static int GetInt(JsonElement obj, string prop, int fallback = 0)
	{
		if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int val))
		{
			return val;
		}
		return fallback;
	}

	private static long GetLong(JsonElement obj, string prop, long fallback = 0)
	{
		if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out long val))
		{
			return val;
		}
		return fallback;
	}

	private static bool GetBool(JsonElement obj, string prop, bool fallback = false)
	{
		if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var el) && (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False))
		{
			return el.GetBoolean();
		}
		return fallback;
	}

	private static T DeserializeProp<T>(JsonElement obj, string prop)
	{
		if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var el) && el.ValueKind != JsonValueKind.Null && el.ValueKind != JsonValueKind.Undefined)
		{
			try { return JsonSerializer.Deserialize<T>(el.GetRawText(), JsonOptions); }
			catch { return default; }
		}
		return default;
	}

	private static T DeserializeSelf<T>(JsonElement obj)
	{
		if (obj.ValueKind == JsonValueKind.Object || obj.ValueKind == JsonValueKind.Array)
		{
			try { return JsonSerializer.Deserialize<T>(obj.GetRawText(), JsonOptions); }
			catch { return default; }
		}
		return default;
	}
}
