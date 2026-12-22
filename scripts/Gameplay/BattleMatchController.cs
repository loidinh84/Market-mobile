using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using MarketMobile.Core;
using MarketMobile.UI;

namespace MarketMobile.Gameplay;

/// <summary>
/// Bộ điều phối toàn bộ màn hình trận đấu trên map_01_market_village.tscn:
/// - Tự động tắt HUD & logic chiến đấu khi map được nhúng làm nền preview trong SubViewport (PreMatchPrepScreen / MatchLoadingScreen).
/// - Đặt 2 Nhà Chợ (Chợ Ta bên trái, Chợ Địch bên phải) + Cờ Sạp Trung Tâm ở giữa đường.
/// - Kết nối BattleRadishEconomy, BattleHud (5 ô tướng, 3 ô vật phẩm, khay Nâng cấp 4 nhánh, Minimap tương tác) và AI địch để test trực quan ngay.
/// </summary>
public partial class BattleMatchController : Node
{
	private static readonly PackedScene BattleHudScene = GD.Load<PackedScene>("res://scenes/ui/battle_hud.tscn");
	private static readonly PackedScene MarketBaseEastScene = GD.Load<PackedScene>("res://prefabs/environment/market/blu/cong_doc_cho_xanh_east.tscn");
	private static readonly PackedScene MarketBaseWestScene = GD.Load<PackedScene>("res://prefabs/environment/market/red/cong_doc_cho_do_west.tscn");
	private static readonly Texture2D TexFlagPoleLantern = GD.Load<Texture2D>("res://assets/sprites/map/props/flag_pole_lantern_8f.png");
	private static readonly Texture2D TexFlagClothTintable = GD.Load<Texture2D>("res://assets/sprites/map/props/flag_cloth_tintable_8f.png");
	private static readonly Texture2D TexArrowUpBoost = GD.Load<Texture2D>("res://assets/sprites/icons/battle/icon_arrow_up_boost.png");
	private static readonly Texture2D TexFlowerBouquet = GD.Load<Texture2D>("res://assets/sprites/vfx/vfx_proj_flower_bouquet.png");
	private static readonly Texture2D TexIcePopsicle = GD.Load<Texture2D>("res://assets/sprites/vfx/vfx_proj_ice_popsicle.png");
	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/Nunito-ExtraBold.ttf");

	// Tọa độ chuẩn (mặc định dùng cho map_01_market_village; các map khác như map_1 có thể chỉnh trực tiếp qua Inspector)
	[ExportGroup("Map Layout")]
	[Export] public Vector2 AllyBasePos { get; set; } = new(820f, 1152f);
	[Export] public Vector2 EnemyBasePos { get; set; } = new(3020f, 1152f);
	[Export] public Vector2 MidFlagPos { get; set; } = new(1920f, 1152f);
	[Export] public float AllySpawnX { get; set; } = 1100f;
	[Export] public float EnemySpawnX { get; set; } = 2740f;
	[Export] public float AllyBaseFrontX { get; set; } = 1055f;
	[Export] public float EnemyBaseFrontX { get; set; } = 2785f;
	[Export] public NodePath ExistingAllyBasePath { get; set; } = new();
	[Export] public NodePath ExistingEnemyBasePath { get; set; } = new();
	[Export] public NodePath ExistingAllyBankPath { get; set; } = new();
	[Export] public NodePath ExistingEnemyBankPath { get; set; } = new();
	private float _allyBaseInitialScale = 0.58f;
	private Vector2? _allyBankPos;
	private Vector2? _enemyBankPos;
	private const int MaxUnitsPerTeam = 16;
	private const int BaseMaxHpDefault = 1500;
	private readonly DualLaneNavigation _dualLaneNav = new();
	private readonly PlayerSlotState[] _playerSlots = new PlayerSlotState[4];
	private readonly RealtimePlayerDto[] _roster = new RealtimePlayerDto[4];
	public bool Is2v2Mode { get; private set; }
	public bool HasDualLanes => _dualLaneNav.HasDualLanes;
	public int LocalSlotIndex { get; private set; } = 0;
	public int LocalSelectedLane { get; private set; } = 0;
	public event Action<string, string, Vector2, int> TacticalPingReceived;
	public event Action<string, string, int, int> StickerReceived;
	public event Action<string, int, int, bool, string> TeammateStatusChanged;
	private const int MaxUsesPerItemPerMatch = 2;
	private int _botSupportUses;
	private const float SharedItemCooldownSeconds = 12f;

	private static readonly float[] LaneYOffsets = { -54f, 0f, 54f };
	private static readonly int[] GardenCosts = { 50, 120, 230, 380 };
	private static readonly int[] CraftCosts = { 60, 140, 260, 420 };
	private static readonly int[] MarketHpCosts = { 60, 125, 210, 320 };
	private static readonly int[] MarketStorageCosts = { 55, 115, 195, 290 };
	private static readonly int[] CashBoothCosts = { 70, 150, 260 };
	private const int QuickRepairCost = 65;
	private const float QuickRepairCooldownSeconds = 20f;
	private const int QuickRepairHealAmount = 450;

	private PlayerDataManager _data;
	private RealtimeMatchClient _realtime;
	private bool IsOnlinePvp => _realtime != null && _realtime.IsInOnlinePvpMatch;
	private bool IsPvpHost => !IsOnlinePvp || _realtime.IsLocalBattleHost;
	private bool IsPvpClient => IsOnlinePvp && !_realtime.IsLocalBattleHost;
	private readonly Dictionary<string, Dictionary<int, CharacterProfile>> _remoteProfilesByPlayer = new();
	private readonly Dictionary<string, int> _deployedCountByPlayerId = new();
	private CharacterProfile[] _defaultCharactersCache;
	private const float PvpFixedStep = 1f / 30f;
	private const float PvpStateSyncInterval = 0.16f;
	private float _pvpSimAccum = 0f;
	private float _pvpStateSyncAccum = 0f;
	private float _pvpElapsedSec = 0f;
	private int _nextNetUnitId = 0;
	private int _localClientSpawnSeq = 0;
	private int _enemyCraftLevel = 0;
	private int _enemyMarketStorageLevel = 0;
	private float _enemyBurstRemaining = 0f;
	private float _enemyBurstVolleyCd = 0f;
	private float _enemyBuffMoveSpeedTimer = 0f;
	private float _enemyBuffDamageTimer = 0f;
	private float _enemyBuffShieldTimer = 0f;
	private BattleCamera _camera;
	private Node2D _entitiesHost;
	private BattleRadishEconomy _economy;
	private BattleHud _hud;

	private Node2D _allyBaseNode;
	private Node2D _enemyBaseNode;
	private ProgressBar _allyWorldHpBar;
	private Label _allyWorldLvLabel;
	private BaseAmmoPipsVisual _allyAmmoVisual;
	private ProgressBar _enemyWorldHpBar;
	private Label _enemyWorldLvLabel;
	private BaseAmmoPipsVisual _enemyAmmoVisual;
	private readonly MarketDefenderActor[] _allyDefenders = new MarketDefenderActor[2];
	private readonly MarketDefenderActor[] _enemyDefenders = new MarketDefenderActor[2];
	private int _allyDefenderCursor = 0;
	private int _enemyDefenderCursor = 0;
	private MidFlagVisual _midFlagVisual;

	private readonly Dictionary<string, Texture2D> _foodTexCache = new();
	private readonly List<CharacterProfile> _lineup = new();
	private readonly List<BattleUnit> _allyUnits = new();
	private readonly List<BattleUnit> _enemyUnits = new();
	private readonly List<Vector2> _allyPosScratch = new();
	private readonly List<Vector2> _enemyPosScratch = new();
	private readonly List<Vector2> _mapRockObstacles = new();

	// Trạng thái 3 ô Vật phẩm mang vào trận
	private sealed class EquippedItemRuntime
	{
		public string ItemId;
		public ConsumableItemMeta Meta;
		public int UsesLeft = MaxUsesPerItemPerMatch;
		public float ActiveRemaining = 0f;
	}
	private readonly EquippedItemRuntime[] _equippedItems = new EquippedItemRuntime[3];
	private float _sharedItemCooldown = 0f;

	// Trạng thái trận đấu & nâng cấp
	private bool _matchEnded = false;
	private bool _isPaused = false;
	private bool _pausedByBranchPicker = false;
	private bool _isUnlimitedMatchTime = false;
	private float _matchDurationTotal = 300f;
	private float _matchTimeRemaining = 300f;
	private float _matchElapsedSeconds = 0f;
	private bool _suddenDeathAnnounced = false;

	private int _allyMaxHp = 1500;
	private int _allyHp = 1500;
	private int _enemyMaxHp = 1500;
	private int _enemyHp = 1500;

	private int _gardenLevel = 0;        // 0..4
	private int _marketLevel = 1;        // 1..3
	private int _craftLevel = 0;         // 0..4 (hiển thị trực tiếp Lv.1..Lv.5 trên đầu tiểu thương!)
	private int _marketHpLevel = 0;      // 0..4 (+500 Máu Chợ tối đa & hồi ngay +500 Máu)
	private int _marketStorageLevel = 0; // 0..4 (+2 sức chứa kho thực phẩm, -12% tốc nạp & +10% Tiền lẻ)
	private int _cashBoothLevel = 0;     // 0..3 (+15% Tiền lẻ hạ địch & +1 Tiền lẻ mỗi 4s)
	private float _cashBoothTick = 0f;
	private float _quickRepairCooldown = 0f;
	private float _allyBaseDamagedAlertTimer = 0f;
	private int _enemyMarketLevel = 1;
	private float _defenseBurstCooldown = 0f;

	// Hệ thống Phòng Thủ Chợ 2 chế độ (Rổ Hàng chống thủ rùa + Skill Chủ Động Xả Kho)
	private MarketDefenseBranchId _allyDefenseBranch = MarketDefenseBranchId.TomatoBase;
	private int _allyDefenseTier = 0; // 0 = Cà chua gốc Lv1, 1..3 = Bậc nhánh chuyên hóa
	private int _allyDefenseAmmo = 6;
	private float _allyDefenseReloadTimer = 0f;
	private float _allyDefensePassiveRegenTimer = 0f;
	private float _allyBurstRemaining = 0f;
	private float _allyBurstVolleyCd = 0f;

	private MarketDefenseBranchId _enemyDefenseBranch = MarketDefenseBranchId.TomatoBase;
	private int _enemyDefenseTier = 0;
	private int _enemyDefenseAmmo = 6;
	private float _enemyDefenseReloadTimer = 0f;
	private float _enemyDefensePassiveRegenTimer = 0f;

	private int _midFlagOwner = 0; // 0 = neutral, 1 = ally, -1 = enemy
	private float _midFlagCaptureProgress = 0f; // -1..+1
	private float _midFlagGoldTick = 0f;

	// Buffs tạm thời từ Vật phẩm
	private float _buffRedBoostTimer = 0f;
	private float _buffWhiteBoostTimer = 0f;
	private float _buffSpawnCdTimer = 0f;
	private float _buffMoveSpeedTimer = 0f;
	private float _buffDamageTimer = 0f;
	private float _buffShieldTimer = 0f;

	// Tự vệ Chợ & AI địch
	private float _allyTurretCd = 0f;
	private float _enemyTurretCd = 0f;
	private float _enemySpawnTimer = 2.5f;
	private int _allyLaneCursor = 0;
	private int _enemyLaneCursor = 0;
	private int _allyLooterFlankCursor = 0;
	private int _enemyLooterFlankCursor = 0;
	private float _hudRefreshAccum = 0f;

	// Thống kê cuối trận & KPI cân bằng playtest
	private int _unitsDeployedCount = 0;
	private int _enemyUnitsDeployedCount = 0;
	private int _enemiesDefeatedCount = 0;
	private int _alliesDefeatedCount = 0;
	private int _totalGoldEarned = 0;
	private int _totalUnitDamageDealt = 0;
	private int _totalBaseDefenseDamageDealt = 0;
	private int _totalEnemyDamageDealt = 0;
	private float _totalEnemyFreezeSeconds = 0f;

	private void ConfigureDualLaneMode()
	{
		var top = GetParent()?.FindChild("LanePath_Top", true, false) as Path2D;
		var bottom = GetParent()?.FindChild("LanePath_Bottom", true, false) as Path2D;
		Is2v2Mode = IsOnlinePvp
			? _realtime.ActiveTeamMode == TeamMode.Duo2v2 || (_realtime.ActivePlayers?.Count ?? 0) > 2
			: _data?.SelectedTeamMode == TeamMode.Duo2v2 || (top != null && bottom != null);
		if (!Is2v2Mode) return;
		if (top?.Curve != null && bottom?.Curve != null)
			_dualLaneNav.Configure(top.Curve, bottom.Curve, MidFlagPos.X, DualLaneNavigation.DefaultCrossroadsHalfWidth);

		if (!IsOnlinePvp) return;
		LocalSlotIndex = _realtime.ActiveYourTeam == 2 ? 2 : 0;
		if (_realtime.ActivePlayers == null) return;
		// Reserve explicit indices first. Older servers only provide team and roster order.
		foreach (var player in _realtime.ActivePlayers)
		{
			if (player == null || string.IsNullOrEmpty(player.Id) || player.SlotIndex is < 0 or > 3 || player.SlotIndex / 2 + 1 != player.Team) continue;
			_roster[player.SlotIndex] ??= player;
		}
		foreach (var player in _realtime.ActivePlayers)
		{
			if (player == null || string.IsNullOrEmpty(player.Id) || player.Team is not (1 or 2) || SlotFor(player.Id) >= 0) continue;
			int first = (player.Team - 1) * 2;
			if (_roster[first] == null) _roster[first] = player;
			else _roster[first + 1] ??= player;
		}
		int local = SlotFor(_realtime.SelfPlayerId);
		if (local >= 0) LocalSlotIndex = local;
		LocalSelectedLane = LocalSlotIndex % 2;
	}

	private int SlotFor(string id)
	{
		if (!string.IsNullOrEmpty(id))
			for (int i = 0; i < _roster.Length; i++)
				if (_roster[i]?.Id == id) return i;
		return -1;
	}

	private bool IsAllySlot(int index) => index / 2 == LocalSlotIndex / 2;

	private int ActiveCount(int index)
	{
		int count = 0;
		foreach (var unit in IsAllySlot(index) ? _allyUnits : _enemyUnits)
			if (IsInstanceValid(unit) && !unit.IsDead && unit.OwnerSlot == index) count++;
		return count;
	}

	private void ConfigureDuoUnit(BattleUnit unit, int owner, int lane, bool isAlly)
	{
		unit.ConfigureOwnership(owner, owner / 2 + 1, owner == LocalSlotIndex);
		unit.LaneIndex = lane;
		if (HasDualLanes && !unit.IsLooter)
			unit.ConfigureLanePath(_dualLaneNav.GetCurve(lane), lane, !isAlly, initialProgress: 0f,
				lateralOffsetY: owner % 2 == 0 ? -12f : 12f);
	}

	public void SetLocalSelectedLane(int laneIndex)
	{
		if (!Is2v2Mode || _matchEnded) return;
		LocalSelectedLane = Mathf.Clamp(laneIndex, 0, 1);
		if (_playerSlots[LocalSlotIndex] != null) _playerSlots[LocalSlotIndex].SelectedLane = LocalSelectedLane;
		MarkInput(LocalSlotIndex);
		_hud?.UpdateSelectedLane(LocalSelectedLane);
	}

	private Vector2? PingPosition(string type) => type switch
	{
		"push_top" => new Vector2(0, 960),
		"push_bottom" => new Vector2(0, 1380),
		"defend_base" => AllyBasePos,
		"all_out" => MidFlagPos,
		_ => null
	};

	// HUD event order: action id, display name, position (ping only), slot, team (sticker only).
	public void SendQuickPing(string pingType)
	{
		if (!Is2v2Mode || _matchEnded || PingPosition(pingType) is not Vector2 pos) return;
		MarkInput(LocalSlotIndex);
		TacticalPingReceived?.Invoke(pingType, SlotName(LocalSlotIndex), pos, LocalSlotIndex);
		if (IsOnlinePvp) _realtime.SendTeamPing(pingType, pos);
	}

	public void SendQuickSticker(string stickerId)
	{
		if (!Is2v2Mode || _matchEnded || string.IsNullOrWhiteSpace(stickerId)) return;
		MarkInput(LocalSlotIndex);
		StickerReceived?.Invoke(stickerId, SlotName(LocalSlotIndex), LocalSlotIndex, LocalSlotIndex / 2 + 1);
		if (IsOnlinePvp) _realtime.SendSticker(stickerId);
	}

	private string SlotName(int index) => index == LocalSlotIndex ? _data?.PlayerName ?? "Bạn"
		: _roster[index]?.DisplayName ?? (IsAllySlot(index) ? GameCatalog.GetActiveBotAllyName() : GameCatalog.GetActiveBotEnemyName(index % 2));

	private int SlotAvatar(int index) => index == LocalSlotIndex ? _data?.AvatarStyleIndex ?? 0
		: _roster[index]?.AvatarStyleIndex ?? (IsAllySlot(index) ? GameCatalog.GetActiveBotAllyAvatar() : GameCatalog.GetActiveBotEnemyAvatar(index % 2));

	private void RecordHit(BattleUnit attacker, int damage, bool killed = false, bool hitBase = false)
	{
		if (_matchEnded || attacker.OwnerSlot is < 0 or > 3) return;
		var slot = _playerSlots[attacker.OwnerSlot];
		if (hitBase) slot.BaseDamageDealt += damage;
		else slot.DamageDealt += damage;
		if (killed) slot.Kills++;
	}

	private void ApplySlotSnapshot(JsonElement data)
	{
		if (data.ValueKind != JsonValueKind.Object) return;
		data.TryGetProperty("slotCtrl", out var controls);
		data.TryGetProperty("slotStats", out var stats);
		for (int i = 0; i < _playerSlots.Length; i++)
		{
			var slot = _playerSlots[i];
			if (controls.ValueKind == JsonValueKind.Array && controls.GetArrayLength() > i &&
				controls[i].ValueKind == JsonValueKind.Number && controls[i].TryGetInt32(out int mode) && mode is >= 0 and <= 2)
				slot.ControlMode = (SlotControlMode)mode;
			if (stats.ValueKind != JsonValueKind.Array || stats.GetArrayLength() <= i) continue;
			var row = stats[i];
			if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() < 4) continue;
			slot.UnitsDeployed = row[0].GetInt32();
			slot.Kills = row[1].GetInt32();
			slot.DamageDealt = row[2].GetInt32();
			slot.BaseDamageDealt = row[3].GetInt32();
		}
	}

	public override void _Ready()
	{
		_entitiesHost = GetParent()?.GetNodeOrNull<Node2D>("Node2D_Entities");
		_camera = GetParent()?.GetNodeOrNull<BattleCamera>("BattleCamera");
		CacheMapRockObstacles();

		SpawnMarketBasesAndMidFlag();

		// Nếu bản đồ đang nhúng trong SubViewport làm nền preview (PreMatchPrepScreen / MatchLoadingScreen) thì chỉ dựng 2 Nhà Chợ, ẩn HUD & dừng logic
		if (GetViewport() is SubViewport)
		{
			SetProcess(false);
			return;
		}

		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		_realtime = RealtimeMatchClient.Instance ?? GetNodeOrNull<RealtimeMatchClient>("/root/RealtimeMatchClient");
		ConfigureDualLaneMode();
		ConfigureCameraForBattle();
		SetupEconomyAndHud();
		LoadPlayerLineupAndItems();
		if (IsOnlinePvp)
		{
			BuildRemotePlayerProfileLookup();
			BindRealtimeBattleEvents();
		}
		StartNewMatchState();

		if (IsOnlinePvp)
		{
			_realtime.SendPing();
			_realtime.SetBattleSceneAttached(true);
			var bufferedActions = _realtime.ConsumePendingBattleActions();
			for (int i = 0; i < bufferedActions.Count; i++)
			{
				OnRealtimeBattleAction(bufferedActions[i]);
			}

			if (_realtime.LastBattleEnded != null && _realtime.LastBattleEnded.RoomId == _realtime.ActiveRoomId)
			{
				OnRealtimeBattleEnded(_realtime.LastBattleEnded);
			}
		}
	}

	public override void _ExitTree()
	{
		TacticalPingReceived -= OnTacticalPingForHud;
		StickerReceived -= OnStickerForHud;
		TeammateStatusChanged -= OnTeammateStatusForHud;
		_realtime?.SetBattleSceneAttached(false);
		UnbindRealtimeBattleEvents();
	}

	public override void _Process(double delta)
	{
		if (_matchEnded) return;
		if (_isPaused && !IsOnlinePvp) return;
		float dt = Mathf.Min((float)delta, 0.1f);
		if (dt <= 0f) return;

		if (IsOnlinePvp)
		{
			_pvpElapsedSec += dt;
			// Dùng bước cố định 30Hz để PC (60-144 FPS) và Điện thoại (30-60 FPS) tính giao tranh đồng đều nhau
			_pvpSimAccum += dt;
			int maxSteps = 4;
			while (_pvpSimAccum >= PvpFixedStep && maxSteps-- > 0 && !_matchEnded)
			{
				_pvpSimAccum -= PvpFixedStep;
				UpdateTimersAndBuffs(PvpFixedStep);
				if (_matchEnded) break;
				UpdateMidFlagCapture(PvpFixedStep);
				UpdateEconomyModifiers();
				if (Is2v2Mode && IsPvpHost) TickDuoSlots(PvpFixedStep);
				UpdateUnitsCombat(PvpFixedStep);
				UpdateBaseDefenseTurrets(PvpFixedStep);
			}

			// Đội 1 (Host) gửi ảnh chụp chuẩn toàn bộ Lính + Máu Chợ + Đồng hồ + Cờ Giữa 6 lần/giây (~0.16s) để Đội 2 luôn đồng nhất 100%
			if (!_matchEnded && IsPvpHost)
			{
				_pvpStateSyncAccum += dt;
				if (_pvpStateSyncAccum >= PvpStateSyncInterval)
				{
					_pvpStateSyncAccum -= PvpStateSyncInterval;
					SendHostStateSync();
				}
			}
		}
		else
		{
			UpdateTimersAndBuffs(dt);
			UpdateMidFlagCapture(dt);
			UpdateEconomyModifiers();
			if (Is2v2Mode) TickDuoSlots(dt);
			else UpdateEnemyAiSpawner(dt);
			UpdateUnitsCombat(dt);
			UpdateBaseDefenseTurrets(dt);
		}

		_hudRefreshAccum += dt;
		if (_hudRefreshAccum >= 0.15f)
		{
			_hudRefreshAccum = 0f;
			SyncAllHudState();
		}
	}

	private void ConfigureCameraForBattle()
	{
		if (_camera == null) return;
		var groundLayer = GetParent()?.GetNodeOrNull<TileMapLayer>("TileMapLayer_Ground");
		if (groundLayer != null)
		{
			_camera.TargetTileMap = groundLayer;
			_camera.BoundsPadding = Vector2.Zero;
		}
		_camera.StartFocus = BattleCamera.InitialFocusMode.LeftCenter;
		_camera.EnableZoom = true;
		_camera.MinZoom = 0.80f;
		_camera.MaxZoom = 1.28f;
		_camera.FixedZoom = 1.0f;
		CallDeferred(nameof(SnapCameraToAllyBase));
	}

	private void SnapCameraToAllyBase()
	{
		if (_camera == null) return;
		_camera.ReapplyCameraConfiguration();
		Rect2 bounds = _camera.GetMapBounds();
		float focusX = !ExistingAllyBasePath.IsEmpty ? (AllyBasePos.X + 260f) : bounds.Position.X;
		_camera.SnapTo(new Vector2(focusX, AllyBasePos.Y));
		_hud?.Minimap?.ConfigureBounds(bounds, AllyBasePos, EnemyBasePos, MidFlagPos);
		if (HasDualLanes)
			_hud?.Minimap?.ConfigureDualLanes(_dualLaneNav.TopCurve, _dualLaneNav.BottomCurve);
	}

	private void CacheMapRockObstacles()
	{
		_mapRockObstacles.Clear();
		if (_entitiesHost == null) return;
		foreach (Node child in _entitiesHost.GetChildren())
		{
			if (child is Node2D n2 && n2.Visible && n2.Name.ToString().StartsWith("Rock", StringComparison.OrdinalIgnoreCase))
			{
				_mapRockObstacles.Add(n2.GlobalPosition);
			}
		}
	}

	private void SpawnMarketBasesAndMidFlag()
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		// 1. Chợ Ta (Trái, cửa quay sang phải) — tái sử dụng cổng sẵn trên map nếu được cấu hình
		if (!ExistingAllyBasePath.IsEmpty)
		{
			_allyBaseNode = GetNodeOrNull<Node2D>(ExistingAllyBasePath);
		}
		if (_allyBaseNode == null && MarketBaseEastScene != null)
		{
			_allyBaseNode = MarketBaseEastScene.Instantiate<Node2D>();
			_allyBaseNode.Name = "AllyMarketBase";
			_allyBaseNode.Position = AllyBasePos;
			_allyBaseNode.Scale = new Vector2(0.58f, 0.58f);
			parent.AddChild(_allyBaseNode);
		}
		if (_allyBaseNode != null)
		{
			_allyBaseInitialScale = Mathf.Max(0.1f, _allyBaseNode.Scale.X);
			(_allyWorldHpBar, _allyWorldLvLabel, _allyAmmoVisual) = AttachBaseOverheadWidget(_allyBaseNode, "Chợ Ta · Lv1", isAlly: true);
		}

		// 2. Chợ Địch (Phải, cửa quay sang trái — tái sử dụng cổng sẵn trên map nếu được cấu hình)
		if (!ExistingEnemyBasePath.IsEmpty)
		{
			_enemyBaseNode = GetNodeOrNull<Node2D>(ExistingEnemyBasePath);
		}
		if (_enemyBaseNode == null && MarketBaseWestScene != null)
		{
			_enemyBaseNode = MarketBaseWestScene.Instantiate<Node2D>();
			_enemyBaseNode.Name = "EnemyMarketBase";
			_enemyBaseNode.Position = EnemyBasePos;
			_enemyBaseNode.Scale = new Vector2(0.58f, 0.58f);
			parent.AddChild(_enemyBaseNode);
		}
		if (_enemyBaseNode != null)
		{
			(_enemyWorldHpBar, _enemyWorldLvLabel, _enemyAmmoVisual) = AttachBaseOverheadWidget(_enemyBaseNode, "Chợ Địch · Lv1", isAlly: false);
		}

		// Xác định vị trí Ngân Hàng 2 bên (nếu map có đặt sẵn) để Tý Chuột phải lẻn tới đúng Ngân Hàng mới cướp được
		if (!ExistingAllyBankPath.IsEmpty)
		{
			var allyBank = GetNodeOrNull<Node2D>(ExistingAllyBankPath);
			if (allyBank != null) _allyBankPos = allyBank.GlobalPosition;
		}
		if (!ExistingEnemyBankPath.IsEmpty)
		{
			var enemyBank = GetNodeOrNull<Node2D>(ExistingEnemyBankPath);
			if (enemyBank != null) _enemyBankPos = enemyBank.GlobalPosition;
		}

		// 3. Tiểu thương Thủ Chợ dạt ra 2 bên cổng (Chợ Lv1: 1 người bên trên; Chợ Lv2+: 2 người dạt cả 2 bên luân phiên chọi)
		SpawnMarketDefenders(parent, isAlly: true);
		SpawnMarketDefenders(parent, isAlly: false);

		// 4. Cờ Sạp Trung Tâm ở giữa đường
		_midFlagVisual = new MidFlagVisual
		{
			Name = "MidCaptureFlag",
			Position = MidFlagPos
		};
		parent.AddChild(_midFlagVisual);
	}

	private void SpawnMarketDefenders(Node parent, bool isAlly)
	{
		Vector2 basePos = isAlly ? AllyBasePos : EnemyBasePos;
		float dir = isAlly ? 1f : -1f;
		var arr = isAlly ? _allyDefenders : _enemyDefenders;
		Texture2D initialFoodTex = LoadFoodTex(MarketDefenseCatalog.GetConfig(MarketDefenseBranchId.TomatoBase, 0).IconPath);

		for (int i = 0; i < 2; i++)
		{
			float sideSign = i == 0 ? -1f : 1f; // 0 = Cô Thủ Chợ (bãi cỏ trên), 1 = Anh Thủ Chợ (bãi cỏ dưới)
			// Cửa Chợ ẩn bên trong mái hiên ngang mặt đất của làn lính (feet Mrs.7 = basePos.Y + 96)
			Vector2 doorPos = new Vector2(basePos.X + dir * 212f, basePos.Y + 90f + sideSign * 22f);
			// Lùi gọn gần 2 góc Chợ hơn & đứng xéo tự nhiên hướng vào làn địch:
			// - Cô Thủ Chợ: góc cỏ trên bên phải Chợ (+286, -228), nghiêng nhẹ xuống đường
			// - Anh Thủ Chợ: góc cỏ dưới sát hàng rào Chợ (+224, +340), nghiêng nhẹ lên đường & tránh tảng đá!
			float flankOffsetX = i == 0 ? 286f : 224f;
			float flankFeetY = i == 0 ? (basePos.Y - 228f) : (basePos.Y + 340f);
			Vector2 flankPos = new Vector2(basePos.X + dir * flankOffsetX, flankFeetY);

			var defender = new MarketDefenderActor
			{
				Name = isAlly ? $"AllyMarketDefender_{i}" : $"EnemyMarketDefender_{i}",
				Position = doorPos,
				ZIndex = i == 0 ? 2 : 6
			};
			defender.Initialize(isAlly, isFemale: i == 0, sideSign, doorPos, flankPos, initialFoodTex);
			parent.AddChild(defender);
			arr[i] = defender;
		}
	}

	private static (ProgressBar bar, Label title, BaseAmmoPipsVisual ammoVisual) AttachBaseOverheadWidget(Node2D baseNode, string labelText, bool isAlly)
	{
		// Bù ngược scale của base để thanh máu world-space luôn sắc nét và không trồi đè lên thanh HUD phía trên
		float baseScale = Mathf.Max(0.1f, baseNode.Scale.X);
		float invScale = 1f / baseScale;
		float offsetY = baseScale < 0.8f ? -395f : -625f;
		var holder = new Node2D
		{
			Name = "BaseOverheadUI",
			Position = new Vector2(0f, offsetY),
			Scale = new Vector2(invScale, invScale),
			ZIndex = 25,
			ZAsRelative = false
		};
		baseNode.AddChild(holder);

		var lbl = new Label
		{
			Text = labelText,
			Position = new Vector2(-130f, -44f),
			Size = new Vector2(260f, 28f),
			HorizontalAlignment = HorizontalAlignment.Center
		};
		if (OrcishFont != null) lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", 20);
		lbl.AddThemeColorOverride("font_color", isAlly ? new Color(0.52f, 0.90f, 1f, 1f) : new Color(1f, 0.52f, 0.48f, 1f));
		lbl.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.02f, 0.92f));
		lbl.AddThemeConstantOverride("outline_size", 5);
		holder.AddChild(lbl);

		var bar = new ProgressBar
		{
			Position = new Vector2(-105f, -12f),
			Size = new Vector2(210f, 18f),
			ShowPercentage = false,
			MaxValue = 1500,
			Value = 1500
		};
		bar.AddThemeStyleboxOverride("background", new StyleBoxFlat
		{
			BgColor = new Color(0.06f, 0.05f, 0.05f, 0.68f),
			BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
			BorderColor = new Color(0.08f, 0.05f, 0.04f, 0.85f),
			CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomRight = 6, CornerRadiusBottomLeft = 6
		});
		bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat
		{
			BgColor = isAlly ? new Color(0.18f, 0.72f, 0.98f, 1f) : new Color(0.96f, 0.28f, 0.28f, 1f),
			CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomRight = 5, CornerRadiusBottomLeft = 5
		});
		holder.AddChild(bar);

		// Dải chấm "Rổ Hàng" (số phát thực phẩm phòng thủ còn lại / thanh nạp lại) ngay bên dưới thanh máu Chợ
		var ammoVisual = new BaseAmmoPipsVisual
		{
			Name = "BaseAmmoPips",
			Position = new Vector2(0f, 18f)
		};
		holder.AddChild(ammoVisual);

		return (bar, lbl, ammoVisual);
	}

	private void SetupEconomyAndHud()
	{
		if (Is2v2Mode)
		{
			for (int i = 0; i < _playerSlots.Length; i++) _playerSlots[i] = new PlayerSlotState();
			_economy = _playerSlots[LocalSlotIndex].Economy;
			_economy.Name = "BattleRadishEconomy";
		}
		else _economy = new BattleRadishEconomy { Name = "BattleRadishEconomy" };
		AddChild(_economy);
		_economy.RadishesChanged += OnRadishesChanged;
		_economy.MatchGoldChanged += _ => SyncUpgradeHud();
		_economy.DeployCooldownChanged += (charId, rem, total) => _hud?.UpdateCharacterCooldown(charId, rem, total);

		if (BattleHudScene != null)
		{
			_hud = BattleHudScene.Instantiate<BattleHud>();
			AddChild(_hud);
		}
		else
		{
			_hud = new BattleHud { Name = "BattleHud" };
			AddChild(_hud);
		}

		_hud.CharacterSlotPressed += OnCharacterSlotPressed;
		_hud.ItemSlotPressed += OnItemSlotPressed;
		_hud.UpgradePressed += OnUpgradePressed;
		_hud.DefenseBranchSelected += OnDefenseBranchSelected;
		_hud.DefenseBranchModalClosed += OnDefenseBranchModalClosed;
		_hud.MinimapWorldRequested += pos => _camera?.PanTo(pos, 0.14f);
		_hud.EdgeAlertFocusRequested += pos => _camera?.PanTo(pos, 0.36f);
		_hud.SurrenderRequested += SurrenderMatch;
		_hud.ExitToLobbyRequested += ExitToLobby;
		_hud.MatchResultContinueRequested += OpenMatchSummaryScreen;
		_hud.LaneSwitchRequested += SetLocalSelectedLane;
		_hud.QuickPingRequested += SendQuickPing;
		_hud.QuickStickerRequested += SendQuickSticker;

		TacticalPingReceived -= OnTacticalPingForHud;
		TacticalPingReceived += OnTacticalPingForHud;
		StickerReceived -= OnStickerForHud;
		StickerReceived += OnStickerForHud;
		TeammateStatusChanged -= OnTeammateStatusForHud;
		TeammateStatusChanged += OnTeammateStatusForHud;

		_hud.Configure2v2Mode(Is2v2Mode, HasDualLanes, LocalSelectedLane);
		if (HasDualLanes)
			_hud.Minimap?.ConfigureDualLanes(_dualLaneNav.TopCurve, _dualLaneNav.BottomCurve);
	}

	private void OnTacticalPingForHud(string pingType, string senderName, Vector2 worldPos, int senderSlot) =>
		_hud?.ShowTacticalPing(pingType, senderName, worldPos, senderSlot);

	private void OnStickerForHud(string stickerId, string senderName, int senderSlot, int senderTeam) =>
		_hud?.ShowStickerBubble(stickerId, senderName, senderSlot, senderTeam);

	private void OnTeammateStatusForHud(string displayName, int activeUnits, int maxUnits, bool isAiTakeover, string avatarInfo) =>
		_hud?.UpdateTeammateStatus(displayName, activeUnits, maxUnits, isAiTakeover, avatarInfo);

	private void LoadPlayerLineupAndItems()
	{
		_lineup.Clear();
		CharacterProfile[] catalogChars = _data?.Characters ?? PlayerDataManager.CreateDefaultCharacters();
		int[] selectedIndices = _data?.ActiveMatchCharacterIndices;

		if (selectedIndices != null && selectedIndices.Length > 0)
		{
			foreach (int idx in selectedIndices)
			{
				if (idx >= 0 && idx < catalogChars.Length && _lineup.Count < 5)
				{
					_lineup.Add(catalogChars[idx]);
				}
			}
		}

		// Nếu chạy test F6 trực tiếp trên map (chưa đi qua PreMatchPrepScreen), tự nạp các tiểu thương để test ngay
		if (_lineup.Count == 0)
		{
			for (int i = 0; i < catalogChars.Length && _lineup.Count < 5; i++)
			{
				if (catalogChars[i].IsUnlocked || i == 0) _lineup.Add(catalogChars[i]);
			}
		}

		_hud?.BindCharacterLineup(_lineup);

		// Nạp 3 ô Vật phẩm mang vào trận (ưu tiên đúng danh sách người chơi chọn ở PreMatchPrepScreen; tắt hoàn toàn nếu phòng Custom tắt vật phẩm)
		bool allowConsumables = _data == null || _data.SelectedPlayType != PlayMatchType.Custom || _data.CustomAllowConsumables;
		string[] chosenItems = _data?.ActiveMatchItemIds;
		string[] fallbackItems = { "item_boost_ccd", "item_boost_cct", "item_boost_spawn" };
		bool hasChosen = chosenItems != null && chosenItems.Length > 0;

		for (int i = 0; i < _equippedItems.Length; i++)
		{
			if (!allowConsumables)
			{
				_equippedItems[i] = new EquippedItemRuntime
				{
					ItemId = null,
					Meta = null,
					UsesLeft = 0,
					ActiveRemaining = 0f
				};
				continue;
			}
			string itemId = hasChosen
				? (i < chosenItems.Length ? chosenItems[i] : null)
				: fallbackItems[i];
			var meta = !string.IsNullOrEmpty(itemId) ? GameCatalog.FindConsumable(itemId) : null;
			_equippedItems[i] = new EquippedItemRuntime
			{
				ItemId = meta?.Id,
				Meta = meta,
				UsesLeft = MaxUsesPerItemPerMatch,
				ActiveRemaining = 0f
			};
		}
	}

	private void StartNewMatchState()
	{
		ClearAllUnits();

		_matchEnded = false;
		_isPaused = false;
		bool isCustom = _data != null && _data.SelectedPlayType == PlayMatchType.Custom;
		_isUnlimitedMatchTime = isCustom && _data.CustomMatchMinutes == 0;
		_matchDurationTotal = _isUnlimitedMatchTime
			? 0f
			: (isCustom && _data.CustomMatchMinutes > 0 ? _data.CustomMatchMinutes * 60f : 300f);
		_matchTimeRemaining = _matchDurationTotal;
		_matchElapsedSeconds = 0f;
		_suddenDeathAnnounced = false;

		_allyMaxHp = Is2v2Mode ? Mathf.RoundToInt(BaseMaxHpDefault * 1.6f) : BaseMaxHpDefault;
		_allyHp = _allyMaxHp;
		_enemyMaxHp = _allyMaxHp;
		_enemyHp = _enemyMaxHp;

		_gardenLevel = 0;
		_marketLevel = 1;
		_craftLevel = 0;
		_marketHpLevel = 0;
		_marketStorageLevel = 0;
		_cashBoothLevel = 0;
		_cashBoothTick = 0f;
		_quickRepairCooldown = 0f;
		_allyBaseDamagedAlertTimer = 0f;
		_enemyMarketLevel = 1;
		_defenseBurstCooldown = 0f;
		_pausedByBranchPicker = false;

		_allyDefenseBranch = MarketDefenseBranchId.TomatoBase;
		_allyDefenseTier = 0;
		_allyDefenseAmmo = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, 0).AmmoCapacity;
		_allyDefenseReloadTimer = 0f;
		_allyDefensePassiveRegenTimer = 0f;
		_allyBurstRemaining = 0f;
		_allyBurstVolleyCd = 0f;
		_allyDefenderCursor = 0;

		_enemyDefenseBranch = MarketDefenseBranchId.TomatoBase;
		_enemyDefenseTier = 0;
		_enemyDefenseAmmo = MarketDefenseCatalog.GetConfig(_enemyDefenseBranch, 0).AmmoCapacity;
		_enemyDefenseReloadTimer = 0f;
		_enemyDefensePassiveRegenTimer = 0f;
		_enemyCraftLevel = 0;
		_enemyMarketStorageLevel = 0;
		_enemyBurstRemaining = 0f;
		_enemyBurstVolleyCd = 0f;
		_enemyBuffMoveSpeedTimer = 0f;
		_enemyBuffDamageTimer = 0f;
		_enemyBuffShieldTimer = 0f;
		_pvpSimAccum = 0f;
		_pvpStateSyncAccum = 0f;
		_pvpElapsedSec = 0f;
		_nextNetUnitId = 0;
		_localClientSpawnSeq = (Math.Abs((_realtime?.SelfPlayerId ?? string.Empty).GetHashCode()) % 800 + 1) * 1000;
		_enemyDefenderCursor = 0;

		ResetMarketDefendersToHidden();
		SyncMarketDefendersVisuals();

		_midFlagOwner = 0;
		_midFlagCaptureProgress = 0f;
		_midFlagGoldTick = 0f;
		_midFlagVisual?.SetState(0, 0f);

		_buffRedBoostTimer = 0f;
		_buffWhiteBoostTimer = 0f;
		_buffSpawnCdTimer = 0f;
		_buffMoveSpeedTimer = 0f;
		_buffDamageTimer = 0f;
		_buffShieldTimer = 0f;
		_sharedItemCooldown = 0f;

		for (int i = 0; i < _equippedItems.Length; i++)
		{
			if (_equippedItems[i] != null)
			{
				_equippedItems[i].UsesLeft = MaxUsesPerItemPerMatch;
				_equippedItems[i].ActiveRemaining = 0f;
			}
		}

		_allyTurretCd = 0f;
		_enemyTurretCd = 0f;
		_enemySpawnTimer = 2.8f;
		_unitsDeployedCount = 0;
		_enemyUnitsDeployedCount = 0;
		_deployedCountByPlayerId.Clear();
		_enemiesDefeatedCount = 0;
		_alliesDefeatedCount = 0;
		_totalGoldEarned = 0;
		_totalUnitDamageDealt = 0;
		_totalBaseDefenseDamageDealt = 0;
		_totalEnemyDamageDealt = 0;
		_totalEnemyFreezeSeconds = 0f;

		_economy?.ResetForNewMatch();
		if (Is2v2Mode) InitializeDuoSlots();
		SyncBaseWorldHpBars();
		SyncAllHudState();
		_hud?.HideDefenseBranchPicker();
		AudioManager.Instance?.PlaySfx("start", -8f, 0f);
		_hud?.ShowEventBanner("Bắt đầu phiên chợ! Hãy bảo vệ Chợ nhà!", new Color(1f, 0.94f, 0.56f, 1f), 2.5f);
	}

	private void UpdateTimersAndBuffs(float dt)
	{
		_matchElapsedSeconds += dt;
		if (!_isUnlimitedMatchTime)
		{
			_matchTimeRemaining = Mathf.Max(0f, _matchTimeRemaining - dt);
			bool isSuddenDeath = _matchTimeRemaining <= 90f;
			if (isSuddenDeath && !_suddenDeathAnnounced)
			{
				_suddenDeathAnnounced = true;
				AudioManager.Instance?.PlaySfx("urgent", -8f, 0f);
				_hud?.ShowEventBanner("Giờ chợ tan! Tốc độ củ cải x2!", new Color(1f, 0.90f, 0.36f, 1f), 3.0f);
			}

			if (_matchTimeRemaining <= 0f)
			{
				// Trong PvP online, chỉ Đội 1 (Host) quyết định hết giờ để tránh 2 máy lệch nhau báo 2 kết quả trái ngược
				if (IsPvpClient)
				{
					_matchTimeRemaining = 0f;
					return;
				}
				bool allyWins = _allyHp >= _enemyHp;
				EndMatch(allyWins, allyWins ? "Hết giờ — Chợ Ta giữ vững máu cao hơn!" : "Hết giờ — Chợ Địch còn nhiều máu hơn!");
				return;
			}
		}

		if (_defenseBurstCooldown > 0f) _defenseBurstCooldown = Mathf.Max(0f, _defenseBurstCooldown - dt);
		if (_quickRepairCooldown > 0f) _quickRepairCooldown = Mathf.Max(0f, _quickRepairCooldown - dt);
		if (_allyBaseDamagedAlertTimer > 0f) _allyBaseDamagedAlertTimer = Mathf.Max(0f, _allyBaseDamagedAlertTimer - dt);
		if (_cashBoothLevel > 0)
		{
			_cashBoothTick += dt;
			if (_cashBoothTick >= 4.0f)
			{
				_cashBoothTick -= 4.0f;
				int passiveCash = _cashBoothLevel;
				_totalGoldEarned += passiveCash;
				_economy?.AddKillGold(passiveCash);
			}
		}
		if (_sharedItemCooldown > 0f) _sharedItemCooldown = Mathf.Max(0f, _sharedItemCooldown - dt);
		if (_buffRedBoostTimer > 0f) _buffRedBoostTimer = Mathf.Max(0f, _buffRedBoostTimer - dt);
		if (_buffWhiteBoostTimer > 0f) _buffWhiteBoostTimer = Mathf.Max(0f, _buffWhiteBoostTimer - dt);
		if (_buffSpawnCdTimer > 0f) _buffSpawnCdTimer = Mathf.Max(0f, _buffSpawnCdTimer - dt);
		if (_buffMoveSpeedTimer > 0f) _buffMoveSpeedTimer = Mathf.Max(0f, _buffMoveSpeedTimer - dt);
		if (_buffDamageTimer > 0f) _buffDamageTimer = Mathf.Max(0f, _buffDamageTimer - dt);
		if (_buffShieldTimer > 0f) _buffShieldTimer = Mathf.Max(0f, _buffShieldTimer - dt);
		if (_enemyBuffMoveSpeedTimer > 0f) _enemyBuffMoveSpeedTimer = Mathf.Max(0f, _enemyBuffMoveSpeedTimer - dt);
		if (_enemyBuffDamageTimer > 0f) _enemyBuffDamageTimer = Mathf.Max(0f, _enemyBuffDamageTimer - dt);
		if (_enemyBuffShieldTimer > 0f) _enemyBuffShieldTimer = Mathf.Max(0f, _enemyBuffShieldTimer - dt);

		for (int i = 0; i < _equippedItems.Length; i++)
		{
			if (_equippedItems[i] != null && _equippedItems[i].ActiveRemaining > 0f)
			{
				_equippedItems[i].ActiveRemaining = Mathf.Max(0f, _equippedItems[i].ActiveRemaining - dt);
			}
		}
	}

	private void UpdateMidFlagCapture(float dt)
	{
		const float captureRadius = 210f;
		int allyNear = 0;
		int enemyNear = 0;

		for (int i = 0; i < _allyUnits.Count; i++)
		{
			if (IsInstanceValid(_allyUnits[i]) && !_allyUnits[i].IsDead && !_allyUnits[i].IsLooter && Mathf.Abs(_allyUnits[i].GlobalPosition.X - MidFlagPos.X) <= captureRadius)
				allyNear++;
		}
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			if (IsInstanceValid(_enemyUnits[i]) && !_enemyUnits[i].IsDead && !_enemyUnits[i].IsLooter && Mathf.Abs(_enemyUnits[i].GlobalPosition.X - MidFlagPos.X) <= captureRadius)
				enemyNear++;
		}

		if (allyNear > enemyNear)
		{
			_midFlagCaptureProgress = Mathf.Min(1f, _midFlagCaptureProgress + dt * 0.34f);
		}
		else if (enemyNear > allyNear)
		{
			_midFlagCaptureProgress = Mathf.Max(-1f, _midFlagCaptureProgress - dt * 0.34f);
		}

		int nextOwner = _midFlagOwner;
		if (_midFlagCaptureProgress >= 0.99f) nextOwner = 1;
		else if (_midFlagCaptureProgress <= -0.99f) nextOwner = -1;

		if (nextOwner != _midFlagOwner)
		{
			AudioManager.Instance?.PlaySfx(nextOwner > 0 ? "flag" : "lost", -9f, 0f);
			_midFlagOwner = nextOwner;
			if (_midFlagOwner > 0)
			{
				_hud?.ShowEventBanner("Chiếm Cờ Giữa! +20% Củ cải & Tiền lẻ", new Color(0.56f, 0.94f, 1f, 1f), 2.4f);
			}
			else if (_midFlagOwner < 0)
			{
				_hud?.ShowEventBanner("Chợ Địch đã chiếm Cờ Giữa!", new Color(1f, 0.78f, 0.66f, 1f), 2.2f);
			}
		}

		if (_midFlagOwner > 0)
		{
			_midFlagGoldTick += dt;
			if (_midFlagGoldTick >= 4.0f)
			{
				_midFlagGoldTick -= 4.0f;
				GrantMatchGold(10, MidFlagPos + new Vector2(0f, -60f));
			}
		}

		_midFlagVisual?.SetState(_midFlagOwner, _midFlagCaptureProgress);
	}

	private void UpdateEconomyModifiers()
	{
		if (_economy == null) return;
		float gardenMult = 1f + _gardenLevel * 0.16f;
		float midMult = _midFlagOwner > 0 ? 1.20f : 1.0f;
		float suddenMult = (!_isUnlimitedMatchTime && _matchTimeRemaining <= 90f) ? 2.0f : 1.0f;

		_economy.MaxRedRadish = 15 + _gardenLevel * 3;
		_economy.MaxWhiteRadish = 10 + _gardenLevel * 2;
		_economy.RedSpeedMultiplier = gardenMult * midMult * suddenMult * (_buffRedBoostTimer > 0f ? 1.60f : 1.0f);
		_economy.WhiteSpeedMultiplier = gardenMult * midMult * suddenMult * (_buffWhiteBoostTimer > 0f ? 1.60f : 1.0f);
		_economy.CooldownMultiplier = (1f - _craftLevel * 0.08f) * (_buffSpawnCdTimer > 0f ? 0.55f : 1.0f);
	}

	private void ShowTeamSupport()
	{
		SpawnBoostFloatingText("Đồng đội chi viện!", AllyBasePos + new Vector2(90, -220), new Color(0.64f, 1f, 0.82f));
		_hud?.ShowEventBanner("Đồng đội chi viện!", new Color(0.64f, 1f, 0.82f), 2f);
	}

	private void MarkInput(int index)
	{
		if (!IsOnlinePvp || !IsPvpHost || index < 0 || _playerSlots[index] == null) return;
		var slot = _playerSlots[index];
		slot.IsDisconnected = false;
		slot.LastActivityTime = _pvpElapsedSec;
		slot.ControlMode = SlotControlMode.Human;
	}

	private void InitializeDuoSlots()
	{
		_botSupportUses = 0;
		_defaultCharactersCache ??= PlayerDataManager.CreateDefaultCharacters();
		foreach (var profile in _defaultCharactersCache) profile.IsUnlocked = true;
		for (int i = 0; i < _playerSlots.Length; i++)
		{
			var slot = _playerSlots[i];
			slot.SlotIndex = i;
			slot.TeamId = i / 2 + 1;
			slot.MaxUnits = 12;
			slot.SelectedLane = i % 2;
			slot.PlayerId = _roster[i]?.Id ?? string.Empty;
			slot.DisplayName = SlotName(i);
			slot.Avatar = PlayerAvatarCatalog.GetInfo(SlotAvatar(i)).TexturePath;
			slot.IsAllyTeam = IsAllySlot(i);
			slot.IsLocalPlayer = i == LocalSlotIndex;
			slot.ControlMode = slot.IsLocalPlayer || IsOnlinePvp ? SlotControlMode.Human : SlotControlMode.OfflineBot;
			if (slot.IsLocalPlayer)
			{
				foreach (var profile in _lineup) slot.Lineup.Add(profile.Id);
				continue;
			}
			slot.Economy.Name = $"SlotEconomy{i}";
			AddChild(slot.Economy);
			// Tick these on the simulation clock, never twice via SceneTree.
			slot.Economy.SetProcess(false);
			if (_roster[i]?.Loadout?.CharacterIds is { Count: > 0 } ids) slot.Lineup.AddRange(ids);
			else if (_remoteProfilesByPlayer.TryGetValue(slot.PlayerId, out var profiles)) slot.Lineup.AddRange(profiles.Keys);
			if (slot.Lineup.Count == 0)
				foreach (var profile in _defaultCharactersCache)
					if (profile.Id != (i % 2 == 0 ? 5 : 4)) slot.Lineup.Add(profile.Id);
		}
	}

	private static (int top, int bottom) CountLanes(List<BattleUnit> units)
	{
		int top = 0, bottom = 0;
		foreach (var u in units)
		{
			if (!IsInstanceValid(u) || u.IsDead || u.IsLooter) continue;
			if (u.LaneIndex == 0) top++;
			else bottom++;
		}
		return (top, bottom);
	}

	private void TickDuoSlots(float dt)
	{
		if (_matchEnded) return;
		for (int i = 0; i < _playerSlots.Length; i++)
		{
			var slot = _playerSlots[i];
			bool ally = IsAllySlot(i);
			if (i != LocalSlotIndex)
			{
				var econ = slot.Economy;
				if (ally)
				{
					econ.MaxRedRadish = _economy.MaxRedRadish;
					econ.MaxWhiteRadish = _economy.MaxWhiteRadish;
					econ.RedSpeedMultiplier = _economy.RedSpeedMultiplier;
					econ.WhiteSpeedMultiplier = _economy.WhiteSpeedMultiplier;
					econ.CooldownMultiplier = _economy.CooldownMultiplier;
				}
				else
				{
					float sudden = !_isUnlimitedMatchTime && _matchTimeRemaining <= 90f ? 2f : 1f;
					econ.RedSpeedMultiplier = econ.WhiteSpeedMultiplier = sudden * (_midFlagOwner < 0 ? 1.2f : 1f);
					econ.CooldownMultiplier = 1f - _enemyCraftLevel * 0.08f;
				}
				econ._Process(dt);
			}
			if (IsOnlinePvp && slot.ControlMode == SlotControlMode.Human &&
				_pvpElapsedSec - slot.LastActivityTime >= Battle2v2BotBrain.AfkTakeoverTimeoutSeconds)
				slot.ControlMode = SlotControlMode.AfkBotTakeover;
			if (!slot.IsBotControlled) continue;
			// No lane scan or per-slot callback allocations between decisions.
			if (slot.BotThinkTimer > dt)
			{
				Battle2v2BotBrain.TickSlot(slot, dt, default, null, null, null);
				continue;
			}
			TickBotDecision(slot, dt);
		}
	}

	private void TickBotDecision(PlayerSlotState slot, float dt)
	{
		int i = slot.SlotIndex;
		bool ally = slot.IsAllyTeam;
		var friends = ally ? _allyUnits : _enemyUnits;
		var enemies = ally ? _enemyUnits : _allyUnits;
		var own = CountLanes(friends);
		var opp = CountLanes(enemies);
		var context = new Battle2v2BotBrain.BotDecisionContext
		{
			MatchElapsed = _matchElapsedSeconds,
			OwnBaseHpRatio = ally ? (float)_allyHp / _allyMaxHp : (float)_enemyHp / _enemyMaxHp,
			OwnActiveUnits = ActiveCount(i),
			TopLaneAllyCount = own.top, BottomLaneAllyCount = own.bottom,
			TopLaneEnemyCount = opp.top, BottomLaneEnemyCount = opp.bottom,
			IsHardDifficulty = _data?.SelectedBotDifficulty == BotDifficulty.Hard,
			CanUseBuffItem = CanSupport(slot)
		};
		Battle2v2BotBrain.TickSlot(slot, dt, context, id => CanDeployBotUnit(slot, id), DeployBotUnit, TryBotSupport);
	}

	private bool CanSupport(PlayerSlotState slot) => !IsOnlinePvp && slot.IsAllyTeam && _buffDamageTimer <= 0f &&
		_botSupportUses < MaxUsesPerItemPerMatch && _allyUnits.Count >= 3 &&
		(_data?.SelectedPlayType != PlayMatchType.Custom || _data.CustomAllowConsumables);

	private bool TryBotSupport(PlayerSlotState slot)
	{
		if (!CanSupport(slot)) return false;
		_botSupportUses++;
		_buffDamageTimer = 20f;
		ShowTeamSupport();
		return true;
	}

	private CharacterProfile BotProfile(PlayerSlotState slot, int id) => slot.IsLocalPlayer
		? _lineup.Find(profile => profile.Id == id)
		: ResolveRemoteCharacterProfile(slot.PlayerId, id);

	private bool CanDeployBotUnit(PlayerSlotState slot, int id)
	{
		var profile = BotProfile(slot, id);
		return profile != null && profile.Id == id && slot.Economy.CanDeployCharacter(profile) &&
			(!IsLooterProfile(profile) || !HasActiveLooterOnField(slot.IsAllyTeam ? _allyUnits : _enemyUnits));
	}

	private bool DeployBotUnit(PlayerSlotState slot, int id, int lane)
	{
		var profile = BotProfile(slot, id);
		int owner = slot.SlotIndex;
		bool ally = IsAllySlot(owner);
		if (profile == null || ActiveCount(owner) >= slot.MaxUnits) return false;
		if (IsLooterProfile(profile) && HasActiveLooterOnField(ally ? _allyUnits : _enemyUnits)) return false;
		if (!slot.Economy.TryDeployCharacter(profile)) return false;
		int craft = ally ? _craftLevel : _enemyCraftLevel;
		var unit = SpawnUnit(profile, ally, 1f + craft * 0.12f, 1 + craft, lane, ownerSlot: owner);
		if (unit == null) return false;
		// The host's own sender/team must never impersonate the AFK player's seat.
		// Send these units via the authoritative snapshot, not the host's spawn action.
		if (IsOnlinePvp) unit.NetUnitId = ++_nextNetUnitId;
		return true;
	}

	private void UpdateEnemyAiSpawner(float dt)
	{
		_enemySpawnTimer -= dt;
		if (_enemySpawnTimer > 0f) return;

		PruneDeadUnits(_enemyUnits);
		if (_enemyUnits.Count >= MaxUnitsPerTeam)
		{
			_enemySpawnTimer = 2.0f;
			return;
		}

		BotDifficulty diff = _data != null ? _data.SelectedBotDifficulty : BotDifficulty.Easy;
		float baseInterval = diff switch
		{
			BotDifficulty.Hard => 4.2f,
			BotDifficulty.Medium => 5.4f,
			_ => 6.6f
		};
		if (!_isUnlimitedMatchTime && _matchTimeRemaining <= 90f) baseInterval *= 0.72f;
		_enemySpawnTimer = baseInterval + (float)GD.RandRange(-0.5, 0.8);

		// Enemy tự lên cấp Chợ & chọn nhánh thực phẩm phòng thủ giữa trận cho kịch tính
		float elapsed = _isUnlimitedMatchTime ? _matchElapsedSeconds : (_matchDurationTotal - _matchTimeRemaining);
		if (elapsed > 150f && _enemyMarketLevel < 3)
		{
			_enemyMarketLevel = 3;
			_enemyDefenseTier = Mathf.Max(_enemyDefenseTier, 2);
			_enemyMaxHp += 600;
			_enemyHp = Mathf.Min(_enemyMaxHp, _enemyHp + 600);
			SyncBaseWorldHpBars();
		}
		else if (elapsed > 72f && _enemyMarketLevel < 2)
		{
			_enemyMarketLevel = 2;
			MarketDefenseBranchId[] aiBranches =
			{
				MarketDefenseBranchId.IceFreeze,
				MarketDefenseBranchId.ShrimpPasteWeaken,
				MarketDefenseBranchId.DurianBurst
			};
			_enemyDefenseBranch = aiBranches[GD.RandRange(0, aiBranches.Length - 1)];
			_enemyDefenseTier = 1;
			_enemyMaxHp += 600;
			_enemyHp = Mathf.Min(_enemyMaxHp, _enemyHp + 600);
			SyncMarketDefendersVisuals();
			SyncBaseWorldHpBars();
			var enemyCfg = MarketDefenseCatalog.GetConfig(_enemyDefenseBranch, _enemyDefenseTier);
			_hud?.ShowEventBanner($"Chợ Địch lên Lv2 · Nhánh {enemyCfg.BranchName}", new Color(1f, 0.78f, 0.66f, 1f), 2.3f);
		}

		var defaults = PlayerDataManager.CreateDefaultCharacters();
		int roll = GD.RandRange(0, 99);
		int chosenIdx = roll < 38 ? 0 : (roll < 56 ? 1 : (roll < 70 ? 2 : (roll < 80 ? 3 : (roll < 90 ? (defaults.Length > 4 ? 4 : 3) : (defaults.Length > 5 ? 5 : 3)))));
		// Giới hạn công bằng tối đa 1 Tý Chuột hoạt động cùng lúc cho cả phe địch
		if (chosenIdx == 4 && HasActiveLooterOnField(_enemyUnits))
		{
			chosenIdx = GD.RandRange(0, 3);
		}
		float aiStatMult = diff switch
		{
			BotDifficulty.Hard => 1.08f,
			BotDifficulty.Medium => 0.96f,
			_ => 0.85f
		};
		_enemyUnitsDeployedCount++;
		SpawnUnit(defaults[chosenIdx], isAlly: false, aiStatMult);
	}

	private void UpdateUnitsCombat(float dt)
	{
		PruneDeadUnits(_allyUnits);
		PruneDeadUnits(_enemyUnits);

		// Cập nhật hiệu ứng trạng thái (Đóng băng, Làm chậm, Suy yếu + rút % Máu Mắm tôm) trước nhịp di chuyển/đánh
		for (int i = 0; i < _allyUnits.Count; i++)
		{
			var ally = _allyUnits[i];
			if (!IsInstanceValid(ally) || ally.IsDead) continue;
			int dot = ally.StepStatusEffects(dt);
			if (dot > 0)
			{
				SpawnFloatingText($"-{dot}", ally.GlobalPosition + new Vector2(0, -106), new Color(0.82f, 0.44f, 1f, 1f));
			}
			CheckAndNotifyTankTrayGuard(ally);
		}

		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var enemy = _enemyUnits[i];
			if (!IsInstanceValid(enemy) || enemy.IsDead) continue;
			float prevFreeze = enemy.FreezeDurationAccumulated;
			int dot = enemy.StepStatusEffects(dt);
			_totalEnemyFreezeSeconds += Mathf.Max(0f, enemy.FreezeDurationAccumulated - prevFreeze);
			if (dot > 0)
			{
				_totalBaseDefenseDamageDealt += dot;
				SpawnFloatingText($"-{dot}", enemy.GlobalPosition + new Vector2(0, -126), new Color(0.84f, 0.46f, 1f, 1f));
				if (enemy.IsDead)
				{
					RegisterEnemyDefeated(enemy);
				}
			}
			CheckAndNotifyTankTrayGuard(enemy);
		}

		// Đối xứng 100% giữa 2 phe: Tay Nghề Quân đã được nhân vào BaseDamage lúc SpawnUnit & UpgradeLevelInMatch, không nhân trùng lần 2!
		float allySpeedMult = _buffMoveSpeedTimer > 0f ? 1.25f : 1.0f;
		float allyDmgMult = _buffDamageTimer > 0f ? 1.20f : 1.0f;
		float allyTakenMult = _buffShieldTimer > 0f ? 0.75f : 1.0f;

		float enemySpeedMult = _enemyBuffMoveSpeedTimer > 0f ? 1.25f : 1.0f;
		float enemyDmgMult = _enemyBuffDamageTimer > 0f ? 1.20f : 1.0f;
		float enemyTakenMult = _enemyBuffShieldTimer > 0f ? 0.75f : 1.0f;

		for (int i = 0; i < _allyUnits.Count; i++)
		{
			var unit = _allyUnits[i];
			if (!IsInstanceValid(unit) || unit.IsDead) continue;

			if (unit.IsLooter)
			{
				unit.StepLooter(
					dt,
					allySpeedMult,
					allyDmgMult,
					AllyBasePos,
					EnemyBasePos,
					AllySpawnX,
					_mapRockObstacles,
					() =>
					{
						SpawnBushPopLeafBurst(unit.GlobalPosition + new Vector2(0f, -12f));
						SpawnFloatingText("Lộ diện!", unit.GlobalPosition + new Vector2(0, -144), new Color(1f, 0.86f, 0.36f, 1f));
						TriggerDefendersAlertExclamation(_enemyDefenders, _enemyMarketLevel >= 2 ? 2 : 1);
					},
					(lootCash, ammoDrain, scratchDmg) =>
					{
						_enemyDefenseAmmo = Mathf.Max(0, _enemyDefenseAmmo - ammoDrain);
						int baseDmg = Is2v2Mode ? Mathf.RoundToInt(scratchDmg * enemyTakenMult) : scratchDmg;
						_totalUnitDamageDealt += baseDmg;
						DamageEnemyBase(baseDmg, unit);
						SpawnFloatingText($"Chôm {lootCash} Tiền lẻ!", unit.GlobalPosition + new Vector2(0, -148), new Color(1f, 0.92f, 0.32f, 1f));
						if (ammoDrain > 0)
						{
							SpawnFloatingText($"-{ammoDrain} Rổ Hàng", EnemyBasePos + new Vector2(-110, -210), new Color(1f, 0.68f, 0.34f, 1f));
						}
					},
					deliveredCash =>
					{
						if (deliveredCash > 0)
						{
							GrantMatchGold(deliveredCash, unit.GlobalPosition);
							SpawnBoostFloatingText($"+{deliveredCash} Tiền lẻ về ví!", AllyBasePos + new Vector2(96f, -180f), new Color(1f, 0.94f, 0.38f, 1f));
						}
					},
					_enemyBankPos);
				if (unit.IsDead) SyncLooterActiveCapHud();
				continue;
			}

			BattleUnit target = FindNearestTarget(unit, _enemyUnits);
			unit.StepUnit(
				dt,
				allySpeedMult,
				allyDmgMult,
				target,
				EnemyBaseFrontX,
				(enemy, dmg) =>
				{
					int hpBefore = enemy.CurrentHp;
					int dealt = IsPvpClient
						? enemy.ApplyNonLethalPreviewDamage(dmg, enemyTakenMult)
						: enemy.TakeDamage(dmg, enemyTakenMult);
					if (Is2v2Mode && IsPvpHost) RecordHit(unit, hpBefore - enemy.CurrentHp, enemy.IsDead);
					_totalUnitDamageDealt += dealt;
					if (unit.IsRanged) SpawnUnitRangedProjectile(unit, enemy.GlobalPosition + new Vector2(0, -24), new Color(1f, 0.86f, 0.36f, 1f));
					else if (unit.IsAssassin) AudioManager.Instance?.PlaySfx("slash", -13f, 0.09f);
					else AudioManager.Instance?.PlayHitSfx();
					if (unit.IsCryoController && !enemy.IsDead) ApplyCryoControllerOnHit(enemy);
					if (unit.IsTank && !enemy.IsDead && unit.RegisterTankAttackHitAndCheckKnockback()) TriggerTankHeavyFishSlap(unit, enemy);
					CheckAndNotifyTankTrayGuard(enemy);
					SpawnFloatingText($"-{dealt}", enemy.GlobalPosition + new Vector2(0, -126), new Color(1f, 0.90f, 0.42f, 1f));
					if (enemy.IsDead)
					{
						if (unit.IsAssassin) TriggerAssassinKillRush(unit);
						RegisterEnemyDefeated(enemy);
					}
				},
				dmg =>
				{
					int effDmg = Mathf.RoundToInt(dmg * enemyTakenMult);
					_totalUnitDamageDealt += effDmg;
					if (unit.IsRanged) SpawnUnitRangedProjectile(unit, EnemyBasePos + new Vector2(-140, -30), new Color(1f, 0.86f, 0.36f, 1f));
					DamageEnemyBase(effDmg, unit);
				});
		}

		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var unit = _enemyUnits[i];
			if (!IsInstanceValid(unit) || unit.IsDead) continue;

			if (unit.IsLooter)
			{
				unit.StepLooter(
					dt,
					enemySpeedMult,
					enemyDmgMult,
					EnemyBasePos,
					AllyBasePos,
					EnemySpawnX,
					_mapRockObstacles,
					() =>
					{
						SpawnBushPopLeafBurst(unit.GlobalPosition + new Vector2(0f, -12f));
						_allyBaseDamagedAlertTimer = Mathf.Max(_allyBaseDamagedAlertTimer, 2.8f);
						string stealLabel = _allyBankPos.HasValue ? "Tý Chuột cướp Ngân Hàng!" : "Tý Chuột móc Chợ!";
						string alertBanner = _allyBankPos.HasValue ? "Cảnh báo! Tý Chuột địch đang cướp Ngân Hàng Ta!" : "Cảnh báo! Tý Chuột địch đang lẻn móc Chợ Ta!";
						SpawnFloatingText(stealLabel, unit.GlobalPosition + new Vector2(0, -148), new Color(1f, 0.46f, 0.36f, 1f));
						TriggerDefendersAlertExclamation(_allyDefenders, _marketLevel >= 2 ? 2 : 1);
						_hud?.ShowEventBanner(alertBanner, new Color(1f, 0.72f, 0.46f, 1f), 2.1f);
					},
					(lootCash, ammoDrain, scratchDmg) =>
					{
						_allyDefenseAmmo = Mathf.Max(0, _allyDefenseAmmo - ammoDrain);
						int baseDmg = Mathf.RoundToInt(scratchDmg * allyTakenMult);
						_totalEnemyDamageDealt += Mathf.Max(0, baseDmg);
						DamageAllyBase(baseDmg, unit);
						if (ammoDrain > 0)
						{
							SpawnFloatingText($"Bị chôm -{ammoDrain} Rổ Hàng!", AllyBasePos + new Vector2(110, -210), new Color(1f, 0.48f, 0.42f, 1f));
						}
					},
					_ =>
					{
						SpawnFloatingText("Trốn thoát!", unit.GlobalPosition + new Vector2(0, -138), new Color(1f, 0.62f, 0.48f, 1f));
					},
					_allyBankPos);
				continue;
			}

			BattleUnit target = FindNearestTarget(unit, _allyUnits);
			unit.StepUnit(
				dt,
				enemySpeedMult,
				enemyDmgMult,
				target,
				AllyBaseFrontX,
				(ally, dmg) =>
				{
					int hpBefore = ally.CurrentHp;
					int dealt = IsPvpClient
						? ally.ApplyNonLethalPreviewDamage(dmg, allyTakenMult)
						: ally.TakeDamage(dmg, allyTakenMult);
					if (Is2v2Mode && IsPvpHost) RecordHit(unit, hpBefore - ally.CurrentHp, ally.IsDead);
					_totalEnemyDamageDealt += Mathf.Max(0, dealt);
					if (ally.IsDead)
					{
						_alliesDefeatedCount++;
						if (unit.IsAssassin) TriggerAssassinKillRush(unit);
					}
					if (unit.IsRanged) SpawnUnitRangedProjectile(unit, ally.GlobalPosition + new Vector2(0, -24), new Color(1f, 0.44f, 0.40f, 1f));
					else if (unit.IsAssassin) AudioManager.Instance?.PlaySfx("slash", -13f, 0.09f);
					else AudioManager.Instance?.PlayHitSfx();
					if (unit.IsCryoController && !ally.IsDead) ApplyCryoControllerOnHit(ally);
					if (unit.IsTank && !ally.IsDead && unit.RegisterTankAttackHitAndCheckKnockback()) TriggerTankHeavyFishSlap(unit, ally);
					CheckAndNotifyTankTrayGuard(ally);
					SpawnFloatingText($"-{dealt}", ally.GlobalPosition + new Vector2(0, -126), new Color(1f, 0.48f, 0.44f, 1f));
				},
				dmg =>
				{
					if (unit.IsRanged) SpawnUnitRangedProjectile(unit, AllyBasePos + new Vector2(140, -30), new Color(1f, 0.44f, 0.40f, 1f));
					int baseDmg = Mathf.RoundToInt(dmg * allyTakenMult);
					_totalEnemyDamageDealt += Mathf.Max(0, baseDmg);
					DamageAllyBase(baseDmg, unit);
				});
		}
	}

	private void TriggerDefendersAlertExclamation(MarketDefenderActor[] defenders, int activeCount)
	{
		for (int i = 0; i < defenders.Length && i < activeCount; i++)
		{
			var d = defenders[i];
			if (d != null && IsInstanceValid(d))
			{
				d.ForceEmergeForThrow();
				d.ShowAlertExclamation();
			}
		}
	}

	private void RegisterEnemyDefeated(BattleUnit enemy)
	{
		if (enemy == null || enemy.KillRewardGranted) return;
		enemy.KillRewardGranted = true;
		_enemiesDefeatedCount++;
		float cashMult = 1f + _marketStorageLevel * 0.10f + _cashBoothLevel * 0.15f;
		int reward = Mathf.Max(1, Mathf.RoundToInt(enemy.GetEffectiveKillCashReward() * cashMult));
		if (enemy.CarriedLootCash > 0)
		{
			int recovered = Mathf.Max(15, enemy.CarriedLootCash / 2);
			reward += recovered;
			SpawnFloatingText($"Thu hồi +{recovered} Tiền lẻ!", enemy.GlobalPosition + new Vector2(0, -152), new Color(1f, 0.94f, 0.36f, 1f));
		}
		GrantMatchGold(reward, enemy.GlobalPosition);
	}

	private int GetEffectiveAmmoCapacity(MarketDefenseTierConfig cfg, bool isAlly)
	{
		int storageLv = isAlly ? _marketStorageLevel : _enemyMarketStorageLevel;
		return Mathf.Max(1, cfg.AmmoCapacity + storageLv * 2);
	}

	private float GetEffectiveReloadSeconds(MarketDefenseTierConfig cfg, bool isAlly)
	{
		int storageLv = isAlly ? _marketStorageLevel : _enemyMarketStorageLevel;
		float speedFactor = Mathf.Max(0.45f, 1f - storageLv * 0.12f);
		return Mathf.Max(1.4f, cfg.ReloadSeconds * speedFactor);
	}

	private void UpdateBaseDefenseTurrets(float dt)
	{
		// --- 1. CHỢ TA: Hỗ trợ tự động có Rổ Hàng + Kỹ năng chủ động Xả Kho + 1->2 Tiểu thương Thủ Chợ dạt rộng 2 bên ---
		var allyCfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
		bool allyAlert = _allyBurstRemaining > 0.05f || FindMarketDefenseTarget(allyCfg, isAlly: true, extraRange: 110f) != null;
		StepMarketDefenders(dt, _allyDefenders, _marketLevel >= 2 ? 2 : 1, allyAlert, _allyDefenseReloadTimer > 0f);

		if (_allyBurstRemaining > 0f)
		{
			_allyBurstRemaining = Mathf.Max(0f, _allyBurstRemaining - dt);
			if (_allyBurstVolleyCd > 0f) _allyBurstVolleyCd -= dt;
			else
			{
				_allyBurstVolleyCd = allyCfg.BranchId switch
				{
					MarketDefenseBranchId.DurianBurst => 0.62f,
					MarketDefenseBranchId.TeaSupply => 0.72f,
					_ => 0.46f
				};
				FireMarketBurstVolley(allyCfg);
			}
		}
		else
		{
			StepBasketReload(
				dt, allyCfg,
				ref _allyDefenseAmmo,
				ref _allyDefenseReloadTimer,
				ref _allyDefensePassiveRegenTimer,
				ref _allyTurretCd,
				isAlly: true);
		}
		int allyAmmoCap = GetEffectiveAmmoCapacity(allyCfg, isAlly: true);
		float allyReloadSec = GetEffectiveReloadSeconds(allyCfg, isAlly: true);
		_allyAmmoVisual?.SyncAmmo(
			_allyDefenseAmmo,
			allyAmmoCap,
			_allyDefenseReloadTimer > 0f ? 1f - (_allyDefenseReloadTimer / Mathf.Max(0.1f, allyReloadSec)) : 0f,
			_allyDefenseReloadTimer > 0f,
			_allyBurstRemaining > 0f,
			LoadFoodTex(allyCfg.IconPath));

		// --- 2. CHỢ ĐỊCH: Tự vệ theo nhánh thực phẩm & tiểu thương dạt rộng 2 bên ---
		var enemyCfg = MarketDefenseCatalog.GetConfig(_enemyDefenseBranch, _enemyDefenseTier);
		bool enemyAlert = _enemyBurstRemaining > 0.05f || FindMarketDefenseTarget(enemyCfg, isAlly: false, extraRange: 110f) != null;
		StepMarketDefenders(dt, _enemyDefenders, _enemyMarketLevel >= 2 ? 2 : 1, enemyAlert, _enemyDefenseReloadTimer > 0f);

		if (_enemyBurstRemaining > 0f)
		{
			_enemyBurstRemaining = Mathf.Max(0f, _enemyBurstRemaining - dt);
			if (_enemyBurstVolleyCd > 0f) _enemyBurstVolleyCd -= dt;
			else
			{
				_enemyBurstVolleyCd = enemyCfg.BranchId switch
				{
					MarketDefenseBranchId.DurianBurst => 0.62f,
					MarketDefenseBranchId.TeaSupply => 0.72f,
					_ => 0.46f
				};
				FireMarketBurstVolley(enemyCfg, isAlly: false);
			}
		}
		else
		{
			StepBasketReload(
				dt, enemyCfg,
				ref _enemyDefenseAmmo,
				ref _enemyDefenseReloadTimer,
				ref _enemyDefensePassiveRegenTimer,
				ref _enemyTurretCd,
				isAlly: false);
		}
		int enemyAmmoCap = GetEffectiveAmmoCapacity(enemyCfg, isAlly: false);
		float enemyReloadSec = GetEffectiveReloadSeconds(enemyCfg, isAlly: false);
		_enemyAmmoVisual?.SyncAmmo(
			_enemyDefenseAmmo,
			enemyAmmoCap,
			_enemyDefenseReloadTimer > 0f ? 1f - (_enemyDefenseReloadTimer / Mathf.Max(0.1f, enemyReloadSec)) : 0f,
			_enemyDefenseReloadTimer > 0f,
			_enemyBurstRemaining > 0f,
			LoadFoodTex(enemyCfg.IconPath));
	}

	private void ResetMarketDefendersToHidden()
	{
		for (int i = 0; i < _allyDefenders.Length; i++)
		{
			if (_allyDefenders[i] != null && IsInstanceValid(_allyDefenders[i])) _allyDefenders[i].ResetHiddenInMarket();
		}
		for (int i = 0; i < _enemyDefenders.Length; i++)
		{
			if (_enemyDefenders[i] != null && IsInstanceValid(_enemyDefenders[i])) _enemyDefenders[i].ResetHiddenInMarket();
		}
	}

	private void SyncMarketDefendersVisuals()
	{
		var allyTex = LoadFoodTex(MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier).IconPath);
		int allyDefLv = Mathf.Max(1, _allyDefenseTier > 0 ? _allyDefenseTier : 1);
		for (int i = 0; i < _allyDefenders.Length; i++)
		{
			if (_allyDefenders[i] == null || !IsInstanceValid(_allyDefenders[i])) continue;
			_allyDefenders[i].SetHeldFoodTexture(allyTex);
			_allyDefenders[i].SetDefenderLevel(allyDefLv);
		}

		var enemyTex = LoadFoodTex(MarketDefenseCatalog.GetConfig(_enemyDefenseBranch, _enemyDefenseTier).IconPath);
		int enemyDefLv = Mathf.Max(1, _enemyDefenseTier > 0 ? _enemyDefenseTier : 1);
		for (int i = 0; i < _enemyDefenders.Length; i++)
		{
			if (_enemyDefenders[i] == null || !IsInstanceValid(_enemyDefenders[i])) continue;
			_enemyDefenders[i].SetHeldFoodTexture(enemyTex);
			_enemyDefenders[i].SetDefenderLevel(enemyDefLv);
		}
	}

	private static void StepMarketDefenders(float dt, MarketDefenderActor[] defenders, int activeCount, bool alert, bool reloading)
	{
		for (int i = 0; i < defenders.Length; i++)
		{
			var d = defenders[i];
			if (d == null || !IsInstanceValid(d)) continue;
			bool shouldDefend = i < activeCount && alert;
			d.StepDefender(dt, shouldDefend, reloading);
		}
	}

	private void StepBasketReload(
		float dt,
		MarketDefenseTierConfig cfg,
		ref int ammo,
		ref float reloadTimer,
		ref float passiveRegenTimer,
		ref float fireCd,
		bool isAlly)
	{
		int ammoCap = GetEffectiveAmmoCapacity(cfg, isAlly);
		float reloadSec = GetEffectiveReloadSeconds(cfg, isAlly);
		if (fireCd > 0f) fireCd = Mathf.Max(0f, fireCd - dt);

		if (reloadTimer > 0f)
		{
			reloadTimer = Mathf.Max(0f, reloadTimer - dt);
			if (reloadTimer <= 0.001f)
			{
				ammo = ammoCap;
				passiveRegenTimer = 0f;
			}
			return;
		}

		BattleUnit target = FindMarketDefenseTarget(cfg, isAlly);
		if (target == null)
		{
			// Khi cổng chợ rảnh tay, tiểu thương từ từ xếp thêm hàng vào rổ
			if (ammo < ammoCap)
			{
				passiveRegenTimer += dt;
				int storageLv = isAlly ? _marketStorageLevel : _enemyMarketStorageLevel;
				float regenSec = Mathf.Max(1.2f, 2.4f - storageLv * 0.25f);
				if (passiveRegenTimer >= regenSec)
				{
					passiveRegenTimer -= regenSec;
					ammo = Mathf.Min(ammoCap, ammo + 1);
				}
			}
			return;
		}

		passiveRegenTimer = 0f;
		if (fireCd > 0f || ammo <= 0) return;

		ammo--;
		fireCd = cfg.FireInterval;
		if (ammo <= 0)
		{
			reloadTimer = reloadSec;
		}

		LaunchMarketFoodThrow(cfg, target, isAlly, isBurstShot: false);
	}

	private BattleUnit FindMarketDefenseTarget(MarketDefenseTierConfig cfg, bool isAlly, float extraRange = 0f)
	{
		float frontX = isAlly ? AllyBaseFrontX : EnemyBaseFrontX;
		float searchRange = cfg.Range + extraRange;
		if (cfg.TargetsAllies)
		{
			var friends = isAlly ? _allyUnits : _enemyUnits;
			BattleUnit best = null;
			float bestScore = float.MaxValue;
			for (int i = 0; i < friends.Count; i++)
			{
				var u = friends[i];
				if (!IsInstanceValid(u) || u.IsDead) continue;
				float dx = Mathf.Abs(u.GlobalPosition.X - frontX);
				if (dx > searchRange) continue;
				// Ưu tiên đồng minh đang mất máu nhiều nhất gần cổng chợ
				float hpRatio = (float)u.CurrentHp / Mathf.Max(1, u.MaxHp);
				float score = hpRatio * 1000f + dx * 0.25f;
				if (score < bestScore)
				{
					bestScore = score;
					best = u;
				}
			}
			return best;
		}

		var foes = isAlly ? _enemyUnits : _allyUnits;
		return FindClosestUnitToX(foes, frontX, searchRange);
	}

	private void FireMarketBurstVolley(MarketDefenseTierConfig cfg, bool isAlly = true)
	{
		if (cfg.TargetsAllies)
		{
			var friends = isAlly ? _allyUnits : _enemyUnits;
			BattleUnit pick = null;
			float bestHp = 2f;
			for (int i = 0; i < friends.Count; i++)
			{
				var u = friends[i];
				if (!IsInstanceValid(u) || u.IsDead) continue;
				if (isAlly && u.GlobalPosition.X > MidFlagPos.X + 180f) continue;
				if (!isAlly && u.GlobalPosition.X < MidFlagPos.X - 180f) continue;
				float ratio = (float)u.CurrentHp / Mathf.Max(1, u.MaxHp);
				if (ratio < bestHp)
				{
					bestHp = ratio;
					pick = u;
				}
			}
			if (pick != null)
			{
				LaunchMarketFoodThrow(cfg, pick, isAlly: isAlly, isBurstShot: true);
			}
			return;
		}

		var targets = isAlly ? _enemyUnits : _allyUnits;
		float frontX = isAlly ? AllyBaseFrontX : EnemyBaseFrontX;
		BattleUnit threat = FindClosestUnitToX(targets, frontX, cfg.Range + 110f);
		if (threat != null)
		{
			LaunchMarketFoodThrow(cfg, threat, isAlly: isAlly, isBurstShot: true);
		}
	}

	private void LaunchMarketFoodThrow(MarketDefenseTierConfig cfg, BattleUnit primaryTarget, bool isAlly, bool isBurstShot)
	{
		if (primaryTarget == null || !IsInstanceValid(primaryTarget)) return;

		// Chọn tiểu thương Thủ Chợ dạt bên trái/phải (cánh trên/dưới) luân phiên ném thực phẩm từ đúng tay nhân vật!
		var defenders = isAlly ? _allyDefenders : _enemyDefenders;
		int activeCount = (isAlly ? _marketLevel : _enemyMarketLevel) >= 2 ? 2 : 1;
		int idx = isAlly
			? (_allyDefenderCursor++ % activeCount)
			: (_enemyDefenderCursor++ % activeCount);

		MarketDefenderActor thrower = idx < defenders.Length ? defenders[idx] : null;
		Vector2 fallbackImpact = primaryTarget.GlobalPosition + new Vector2(0f, -26f);

		if (thrower != null && IsInstanceValid(thrower))
		{
			thrower.ForceEmergeForThrow();
			// Đồng bộ đúng khung thứ 4 (khoảnh khắc vung tay ném trong 8-frame attack) + nghiêng chéo hướng vào mục tiêu
			float releaseDelay = isBurstShot ? 0.14f : 0.20f;
			thrower.TriggerThrowPose(isBurstShot ? 1.35f : 1.0f, fallbackImpact);

			var releaseTw = CreateTween();
			releaseTw.TweenInterval(releaseDelay);
			releaseTw.TweenCallback(Callable.From(() =>
			{
				if (_matchEnded) return;
				Vector2 launchPos = IsInstanceValid(thrower)
					? thrower.GetHandWorldPos()
					: (isAlly ? AllyBasePos + new Vector2(126f, -142f) : EnemyBasePos + new Vector2(-126f, -142f));
				Vector2 liveImpact = IsInstanceValid(primaryTarget) && !primaryTarget.IsDead
					? primaryTarget.GlobalPosition + new Vector2(0f, -26f)
					: fallbackImpact;

				SpawnParabolicFoodProjectile(
					launchPos,
					liveImpact,
					cfg.IconPath,
					cfg.SplatColor,
					isBurstShot ? 1.18f : 1.0f,
					() => ResolveMarketFoodImpact(cfg, primaryTarget, liveImpact, isAlly, isBurstShot));
			}));
			return;
		}

		Vector2 fallbackLaunch = isAlly
			? AllyBasePos + new Vector2(126f, -142f)
			: EnemyBasePos + new Vector2(-126f, -142f);

		SpawnParabolicFoodProjectile(
			fallbackLaunch,
			fallbackImpact,
			cfg.IconPath,
			cfg.SplatColor,
			isBurstShot ? 1.18f : 1.0f,
			() => ResolveMarketFoodImpact(cfg, primaryTarget, fallbackImpact, isAlly, isBurstShot));
	}

	private void ResolveMarketFoodImpact(
		MarketDefenseTierConfig cfg,
		BattleUnit primaryTarget,
		Vector2 impactPos,
		bool isAlly,
		bool isBurstShot)
	{
		if (_matchEnded) return;

		float splash = isBurstShot ? Mathf.Max(cfg.SplashRadius + 30f, 110f) : cfg.SplashRadius;
		SpawnFoodImpactVfx(impactPos, cfg.BranchId, cfg.SplatColor, Mathf.Max(46f, splash * 0.72f));

		if (cfg.TargetsAllies)
		{
			var friends = isAlly ? _allyUnits : _enemyUnits;
			float healPct = isBurstShot ? Mathf.Max(cfg.AllyHealPct, 0.14f) : cfg.AllyHealPct;
			float hastePct = isBurstShot ? Mathf.Max(cfg.AllyHastePct, 0.25f) : cfg.AllyHastePct;
			float dur = isBurstShot ? Mathf.Max(cfg.AllyBuffDuration, 3.2f) : cfg.AllyBuffDuration;

			for (int i = 0; i < friends.Count; i++)
			{
				var u = friends[i];
				if (!IsInstanceValid(u) || u.IsDead) continue;
				bool hit = u == primaryTarget || (splash > 1f && u.GlobalPosition.DistanceTo(impactPos) <= splash + 28f);
				if (!hit) continue;

				int healed = u.HealPercent(healPct);
				u.ApplyAllyHaste(hastePct, dur);
				if (cfg.CleanseDebuffs || isBurstShot) u.CleanseNegativeEffects();
				if (healed > 0) SpawnFloatingText($"+{healed}", u.GlobalPosition + new Vector2(0, -112), new Color(0.46f, 1f, 0.72f, 1f));
			}
			return;
		}

		// Xác định danh sách mục tiêu địch trúng đạn (đơn mục tiêu hoặc nổ lan AoE)
		var foes = isAlly ? _enemyUnits : _allyUnits;
		var affected = new List<BattleUnit>();
		if (splash <= 1f)
		{
			if (primaryTarget != null && IsInstanceValid(primaryTarget) && !primaryTarget.IsDead)
			{
				affected.Add(primaryTarget);
			}
		}
		else
		{
			for (int i = 0; i < foes.Count; i++)
			{
				var u = foes[i];
				if (!IsInstanceValid(u) || u.IsDead) continue;
				if (u == primaryTarget || u.GlobalPosition.DistanceTo(impactPos) <= splash + 26f)
				{
					affected.Add(u);
				}
			}
		}

		float takenMult = isAlly
			? (_enemyBuffShieldTimer > 0f ? 0.75f : 1.0f)
			: (_buffShieldTimer > 0f ? 0.75f : 1.0f);
		float pushDir = isAlly ? 1f : -1f;

		for (int i = 0; i < affected.Count; i++)
		{
			var foe = affected[i];
			if (!IsInstanceValid(foe) || foe.IsDead) continue;

			bool isPrimary = foe == primaryTarget;
			// Luật cân bằng chống thủ rùa: sát thương Chợ không cộng dồn với Tay Nghề Quân; mục tiêu nổ lan phụ chỉ chịu 68% sát thương
			int baseRaw = isBurstShot ? Mathf.RoundToInt(cfg.BaseDamage * 1.12f) : cfg.BaseDamage;
			int rawDmg = isPrimary ? baseRaw : Mathf.Max(4, Mathf.RoundToInt(baseRaw * 0.68f));
			int dealt = IsPvpClient
				? foe.ApplyNonLethalPreviewDamage(rawDmg, takenMult)
				: foe.TakeDamage(rawDmg, takenMult);
			if (isAlly) _totalBaseDefenseDamageDealt += dealt;

			SpawnFloatingText($"-{dealt}", foe.GlobalPosition + new Vector2(0, -126), cfg.SplatColor.Lightened(0.25f));

			// Áp dụng hiệu ứng đặc trưng theo từng nhánh thực phẩm
			if (cfg.SlowPct > 0f || (isBurstShot && cfg.BranchId == MarketDefenseBranchId.IceFreeze))
			{
				float sPct = isBurstShot ? Mathf.Max(cfg.SlowPct, 0.35f) : cfg.SlowPct;
				float sDur = isBurstShot ? Mathf.Max(cfg.SlowDuration, 3.0f) : cfg.SlowDuration;
				foe.ApplySlow(sPct, sDur);

				bool froze = isBurstShot
					? foe.TryForceFreeze(1.2f, cfg.FreezeImmunityDuration)
					: (cfg.FreezeStacksRequired > 0 && foe.AddChillStackAndMaybeFreeze(cfg.FreezeStacksRequired, cfg.FreezeDuration, cfg.FreezeImmunityDuration));
				if (froze)
				{
					SpawnFloatingText("Đóng băng!", foe.GlobalPosition + new Vector2(0, -148), new Color(0.62f, 0.96f, 1f, 1f));
				}
			}

			if (cfg.WeakenPct > 0f || cfg.MaxHpDotPctPerSec > 0f)
			{
				float wPct = isBurstShot ? Mathf.Max(cfg.WeakenPct, 0.32f) : cfg.WeakenPct;
				float wDur = isBurstShot ? Mathf.Max(cfg.WeakenDuration, 3.5f) : cfg.WeakenDuration;
				float dPct = isBurstShot ? Mathf.Max(cfg.MaxHpDotPctPerSec, 0.055f) : cfg.MaxHpDotPctPerSec;
				float dDur = isBurstShot ? Mathf.Max(cfg.DotDuration, 3.0f) : cfg.DotDuration;
				foe.ApplyWeakenAndDot(wPct, wDur, dPct, dDur, cfg.MaxDotCapPerSec);
			}

			float kb = cfg.KnockbackX;
			if (isBurstShot)
			{
				if (cfg.BranchId == MarketDefenseBranchId.TomatoBase) kb = Mathf.Max(kb, 110f);
				else if (cfg.BranchId == MarketDefenseBranchId.DurianBurst) kb = Mathf.Max(kb, 64f);
				else if (cfg.BranchId == MarketDefenseBranchId.ScavengerScale) kb = Mathf.Max(kb, 130f);
			}
			// Đẩy lùi Sầu Riêng chỉ tác dụng vào mục tiêu chính hoặc vùng tâm nổ (<= 65% bán kính) để tránh hất cả đàn lính vô tận
			bool inKnockbackCore = isPrimary || isBurstShot || splash <= 1f || foe.GlobalPosition.DistanceTo(impactPos) <= splash * 0.65f;
			if (kb > 1f && inKnockbackCore)
			{
				foe.ApplyKnockback(pushDir * kb, AllyBaseFrontX + 60f, EnemyBaseFrontX - 60f);
			}

			if (cfg.BonusCashPct > 0f && isAlly)
			{
				float bPct = isBurstShot ? Mathf.Max(cfg.BonusCashPct, 0.60f) : cfg.BonusCashPct;
				float bDur = isBurstShot ? Mathf.Max(cfg.BonusCashDuration, 5.0f) : cfg.BonusCashDuration;
				foe.ApplyBonusCashMark(bPct, bDur);
			}

			if (foe.IsDead)
			{
				if (isAlly) RegisterEnemyDefeated(foe);
				else _alliesDefeatedCount++;
			}
		}
	}

	private void OnCharacterSlotPressed(int slotIndex)
	{
		if (_isPaused || _matchEnded || _economy == null) return;
		if (slotIndex < 0 || slotIndex >= _lineup.Count) return;

		var profile = _lineup[slotIndex];
		if (profile == null) return;
		if (Is2v2Mode) MarkInput(LocalSlotIndex);

		PruneDeadUnits(_allyUnits);
		int cap = Is2v2Mode ? _playerSlots[LocalSlotIndex].MaxUnits : MaxUnitsPerTeam;
		if ((Is2v2Mode ? ActiveCount(LocalSlotIndex) : _allyUnits.Count) >= cap)
		{
			AudioManager.Instance?.PlaySfx("error", -14f);
			_hud?.ShowEventBanner($"Đã đạt giới hạn {cap} tiểu thương trên sân!", new Color(1f, 0.76f, 0.42f, 1f), 1.6f);
			return;
		}

		if (IsLooterProfile(profile) && HasActiveLooterOnField(_allyUnits))
		{
			AudioManager.Instance?.PlaySfx("error", -14f);
			if (_economy.GetRemainingCooldown(profile.Id) <= 0.02f)
			{
				_hud?.ShowEventBanner("Tý Chuột đang trên sân — chờ về Chợ hoặc bị hạ rồi gọi tiếp!", new Color(0.72f, 1f, 0.76f, 1f), 1.7f);
			}
			return;
		}

		if (!_economy.TryDeployCharacter(profile))
		{
			AudioManager.Instance?.PlaySfx("error", -14f);
			return;
		}

		_unitsDeployedCount++;
		float hpAndDmgMult = 1f + _craftLevel * 0.12f;
		int chosenLaneIdx = Is2v2Mode ? LocalSelectedLane : _allyLaneCursor % LaneYOffsets.Length;
		float chosenFlankSide = IsLooterProfile(profile) ? ((_allyLooterFlankCursor % 2 == 0) ? -1f : 1f) : -1f;
		var spawned = SpawnUnit(profile, isAlly: true, hpAndDmgMult, unitLevelOverride: 1 + _craftLevel, laneIdxOverride: chosenLaneIdx, flankSideOverride: chosenFlankSide, ownerSlot: LocalSlotIndex);
		if (IsLooterProfile(profile)) SyncLooterActiveCapHud();

		if (spawned != null) AudioManager.Instance?.PlaySpawnSfx();
		if (IsOnlinePvp && spawned != null)
		{
			int netId = 0;
			int clientSpawnId = 0;
			if (IsPvpHost)
			{
				netId = ++_nextNetUnitId;
				spawned.NetUnitId = netId;
			}
			else
			{
				clientSpawnId = ++_localClientSpawnSeq;
				spawned.PendingClientSpawnId = clientSpawnId;
				spawned.PredictedSpawnTimeSec = _pvpElapsedSec;
			}

			var spawn = new Dictionary<string, object>
			{
				["netId"] = netId,
				["clientSpawnId"] = clientSpawnId,
				["charId"] = profile.Id,
				["statMult"] = hpAndDmgMult,
				["unitLevel"] = 1 + _craftLevel,
				["laneIdx"] = chosenLaneIdx,
				["flankSide"] = chosenFlankSide,
				["maxHp"] = spawned.MaxHp,
				["baseDmg"] = spawned.BaseDamage,
				["def"] = spawned.Defense,
				["sentAt"] = _realtime.EstimatedServerNowMs
			};
			if (Is2v2Mode) spawn["ownerSlot"] = LocalSlotIndex;
			_realtime.SendBattleAction("spawn_unit", spawn);
		}
	}

	private static bool IsLooterProfile(CharacterProfile profile) =>
		profile != null && ((profile.Role?.Contains("Cướp bóc", StringComparison.OrdinalIgnoreCase) ?? false) || profile.Id == 4);

	private static bool HasActiveLooterOnField(List<BattleUnit> units)
	{
		for (int i = 0; i < units.Count; i++)
		{
			var u = units[i];
			if (IsInstanceValid(u) && !u.IsDead && u.IsLooter) return true;
		}
		return false;
	}

	private void SyncLooterActiveCapHud()
	{
		if (_hud == null) return;
		bool hasAllyLooter = HasActiveLooterOnField(_allyUnits);
		for (int i = 0; i < _lineup.Count; i++)
		{
			var ch = _lineup[i];
			if (IsLooterProfile(ch))
			{
				_hud.UpdateCharacterActiveCap(ch.Id, hasAllyLooter);
			}
		}
	}

	private BattleUnit SpawnUnit(
		CharacterProfile profile,
		bool isAlly,
		float statMult,
		int? unitLevelOverride = null,
		int? laneIdxOverride = null,
		float? flankSideOverride = null,
		float latencyCatchupSec = 0f,
		Vector2? explicitPosOverride = null,
		int ownerSlot = -1)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return null;
		if (Is2v2Mode)
		{
			if (ownerSlot is < 0 or > 3 || IsAllySlot(ownerSlot) != isAlly) return null;
			if (ActiveCount(ownerSlot) >= _playerSlots[ownerSlot].MaxUnits) return null;
			laneIdxOverride = Mathf.Clamp(laneIdxOverride ?? _playerSlots[ownerSlot].SelectedLane, 0, 1);
		}

		bool isLooter = (profile?.Role?.Contains("Cướp bóc", StringComparison.OrdinalIgnoreCase) ?? false) || (profile?.Id == 4);
		float flankSide;
		if (flankSideOverride.HasValue && isLooter)
		{
			flankSide = flankSideOverride.Value < 0f ? -1f : 1f;
			if (isAlly) _allyLooterFlankCursor++;
			else _enemyLooterFlankCursor++;
		}
		else
		{
			flankSide = isLooter
				? (((isAlly ? _allyLooterFlankCursor++ : _enemyLooterFlankCursor++) % 2 == 0) ? -1f : 1f)
				: -1f;
		}

		int laneIdx;
		if (laneIdxOverride.HasValue)
		{
			laneIdx = Mathf.PosMod(laneIdxOverride.Value, LaneYOffsets.Length);
			if (isAlly) _allyLaneCursor++;
			else _enemyLaneCursor++;
		}
		else
		{
			laneIdx = isAlly ? (_allyLaneCursor++ % LaneYOffsets.Length) : (_enemyLaneCursor++ % LaneYOffsets.Length);
		}
		float dirOut = isAlly ? 1f : -1f;
		Vector2 homeBasePos = isAlly ? AllyBasePos : EnemyBasePos;

		Vector2 spawnPos;
		float laneY;
		if (isLooter)
		{
			bool isTop = flankSide < 0f;
			bool hasBanks = _allyBankPos.HasValue || _enemyBankPos.HasValue;
			if (hasBanks)
			{
				float meadowY = isTop ? (homeBasePos.Y - 500f) : (homeBasePos.Y + 340f);
				spawnPos = new Vector2(homeBasePos.X - dirOut * 120f, meadowY);
				laneY = meadowY;
			}
			else
			{
				// Xuất phát từ bên hông sau Nhà Chợ (ngoài hẳn rào tre trên/dưới, không bao giờ leo lên mái nhà!)
				float sideY = isTop ? LooterUnitConfig.TopMarketSideY : LooterUnitConfig.BottomMarketSideY;
				float rearOff = isTop ? LooterUnitConfig.MarketRearSideOffsetX : LooterUnitConfig.BottomRearSideOffsetX;
				float rearX = homeBasePos.X - dirOut * rearOff;
				spawnPos = new Vector2(rearX, sideY);
				laneY = sideY;
			}
		}
		else
		{
			laneY = AllyBasePos.Y + LaneYOffsets[laneIdx];
			spawnPos = new Vector2(isAlly ? AllySpawnX : EnemySpawnX, laneY);
		}

		if (explicitPosOverride.HasValue)
		{
			spawnPos = explicitPosOverride.Value;
			laneY = explicitPosOverride.Value.Y;
		}

		int unitLevel = unitLevelOverride ?? (isAlly ? (1 + _craftLevel) : (IsOnlinePvp ? (1 + _enemyCraftLevel) : (1 + Mathf.Max(0, _enemyMarketLevel - 1))));
		var unit = new BattleUnit
		{
			Position = spawnPos
		};
		unit.Initialize(profile, isAlly, laneY, statMult, unitLevel, flankSide, AllyBasePos.Y);
		Color unitTint = CharacterVisualCatalog.GetEffectiveTintWithSkin(profile, isAlly ? _data?.EquippedShopSkinId : null);
		unit.ApplyVisualTint(unitTint);

		// Bù trễ mạng khi nhận lính PvP từ máy đối thủ để 2 màn hình khớp vị trí trên cầu ngay từ frame đầu
		if (!explicitPosOverride.HasValue && !isLooter && latencyCatchupSec > 0.01f)
		{
			float catchupDist = Mathf.Min(150f, unit.MoveSpeed * Mathf.Clamp(latencyCatchupSec, 0f, 0.55f));
			unit.Position = new Vector2(unit.Position.X + dirOut * catchupDist, unit.Position.Y);
		}

		parent.AddChild(unit);
		if (Is2v2Mode)
		{
			ConfigureDuoUnit(unit, ownerSlot, laneIdx, isAlly);
			if (IsPvpHost && !explicitPosOverride.HasValue) _playerSlots[ownerSlot].UnitsDeployed++;
		}

		if (isAlly) _allyUnits.Add(unit);
		else _enemyUnits.Add(unit);
		return unit;
	}

	private void OnItemSlotPressed(int slotIndex)
	{
		if (_isPaused || _matchEnded) return;
		if (_data != null && _data.SelectedPlayType == PlayMatchType.Custom && !_data.CustomAllowConsumables) return;
		if (slotIndex < 0 || slotIndex >= _equippedItems.Length) return;
		if (Is2v2Mode) MarkInput(LocalSlotIndex);
		if (_sharedItemCooldown > 0.05f) return;

		var slot = _equippedItems[slotIndex];
		if (slot == null || string.IsNullOrEmpty(slot.ItemId) || slot.UsesLeft <= 0) return;

		int qty = GetEffectiveItemInventoryQty(slot.ItemId);
		if (qty <= 0) return;

		// Nếu vật phẩm đã được server trừ khi bắt đầu trận online (Bot/PvP) thì không trừ trùng lần 2
		bool preConsumedByServer = _data != null && _data.IsMatchItemPreConsumedByServer(slot.ItemId);
		if (!preConsumedByServer && _data != null && slot.Meta != null && slot.Meta.IsConsumable && _data.GetItemQuantity(slot.ItemId) > 0)
		{
			_data.TryConsumeItem(slot.ItemId, 1);
		}

		AudioManager.Instance?.PlaySfx(slot.ItemId switch
		{
			"item_tra_da" => "heal",
			"item_giap_noi" => "shield",
			_ => "boost"
		}, -10f);
		slot.UsesLeft--;
		_sharedItemCooldown = SharedItemCooldownSeconds;

		switch (slot.ItemId)
		{
			case "item_boost_ccd":
				_buffRedBoostTimer = 12f;
				slot.ActiveRemaining = 12f;
				_hud?.ShowEventBanner("Tăng tốc Củ cải Đỏ +60% (12s)", new Color(1f, 0.78f, 0.68f, 1f), 2.0f);
				break;

			case "item_boost_cct":
				_buffWhiteBoostTimer = 12f;
				slot.ActiveRemaining = 12f;
				_hud?.ShowEventBanner("Tăng tốc Củ cải Trắng +60% (12s)", new Color(0.72f, 0.96f, 1f, 1f), 2.0f);
				break;

			case "item_boost_spawn":
				_buffSpawnCdTimer = 15f;
				slot.ActiveRemaining = 15f;
				_hud?.ShowEventBanner("Giảm hồi chiêu gọi quân -45% (15s)", new Color(0.62f, 1f, 0.74f, 1f), 2.0f);
				break;

			case "item_tra_da":
				int healedCount = 0;
				for (int i = 0; i < _allyUnits.Count; i++)
				{
					if (IsInstanceValid(_allyUnits[i]) && !_allyUnits[i].IsDead)
					{
						int h = _allyUnits[i].HealPercent(0.40f);
						if (h > 0) SpawnFloatingText($"+{h}", _allyUnits[i].GlobalPosition + new Vector2(0, -110), new Color(0.46f, 1f, 0.68f, 1f));
						healedCount++;
					}
				}
				_hud?.ShowEventBanner($"Trà Đá hồi sức! Hồi +40% máu cho {healedCount} tiểu thương", new Color(0.64f, 1f, 0.90f, 1f), 2.0f);
				break;

			case "item_gio_hang":
				_buffMoveSpeedTimer = 15f;
				slot.ActiveRemaining = 15f;
				_hud?.ShowEventBanner("Giỏ Hàng siêu tốc! +25% tốc chạy (15s)", new Color(1f, 0.94f, 0.58f, 1f), 2.0f);
				break;

			case "item_nuoc_mia":
				_buffDamageTimer = 20f;
				slot.ActiveRemaining = 20f;
				_hud?.ShowEventBanner("Nước Mía tăng lực! +20% sát thương (20s)", new Color(1f, 0.90f, 0.48f, 1f), 2.0f);
				break;

			case "item_giap_noi":
				_buffShieldTimer = 15f;
				slot.ActiveRemaining = 15f;
				_hud?.ShowEventBanner("Khiên Nắp Vung! Giảm 25% sát thương nhận (15s)", new Color(0.74f, 0.94f, 1f, 1f), 2.0f);
				break;

			default:
				GrantMatchGold(40, AllyBasePos + new Vector2(120, -40));
				_hud?.ShowEventBanner($"Kích hoạt {slot.Meta?.Name}! +40 Tiền lẻ", new Color(1f, 0.94f, 0.54f, 1f), 2.0f);
				break;
		}

		UpdateEconomyModifiers();
		SyncAllHudState();
		if (IsOnlinePvp)
		{
			_realtime.SendBattleAction("use_item", new { itemId = slot.ItemId });
		}
	}

	private void OnUpgradePressed(string upgradeId)
	{
		if (_isPaused || _matchEnded || _economy == null) return;
		if (Is2v2Mode) MarkInput(LocalSlotIndex);

		switch (upgradeId)
		{
			case "garden":
				if (_gardenLevel >= GardenCosts.Length || !_economy.TrySpendMatchGold(GardenCosts[_gardenLevel]))
				{
					AudioManager.Instance?.PlaySfx("error", -14f);
					return;
				}
				_gardenLevel++;
				UpdateEconomyModifiers();
				SpawnBoostFloatingText($"Vườn Củ Cải Lv.{_gardenLevel}", AllyBasePos + new Vector2(90, -210), new Color(0.58f, 1f, 0.56f, 1f));
				_hud?.ShowEventBanner($"Vườn Củ Cải Lv.{_gardenLevel} · Tăng tốc sinh & sức chứa", new Color(0.68f, 1f, 0.64f, 1f), 2.2f);
				if (IsOnlinePvp)
				{
					_realtime.SendBattleAction("upgrade_stat", new { stat = "garden", level = _gardenLevel });
				}
				break;

			case "market":
				if (_allyDefenseBranch == MarketDefenseBranchId.TomatoBase || _allyDefenseTier <= 0)
				{
					if (_economy.MatchGold < MarketDefenseCatalog.BranchUnlockCost)
					{
						AudioManager.Instance?.PlaySfx("error", -14f);
						return;
					}
					OpenDefenseBranchPicker();
					return;
				}
				int maxBranchTier = MarketDefenseCatalog.GetMaxTier(_allyDefenseBranch);
				if (_allyDefenseTier >= maxBranchTier)
				{
					AudioManager.Instance?.PlaySfx("error", -14f);
					return;
				}
				int nextCost = MarketDefenseCatalog.GetNextUpgradeCost(_allyDefenseBranch, _allyDefenseTier);
				if (!_economy.TrySpendMatchGold(nextCost))
				{
					AudioManager.Instance?.PlaySfx("error", -14f);
					return;
				}

				_allyDefenseTier++;
				if (_allyDefenseTier >= 2 && _marketLevel < 3)
				{
					_marketLevel = 3;
					AnimateAllyMarketLevelUp();
				}
				var upgradedCfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
				_allyDefenseAmmo = GetEffectiveAmmoCapacity(upgradedCfg, isAlly: true);
				_allyDefenseReloadTimer = 0f;
				SyncMarketDefendersVisuals();
				SyncBaseWorldHpBars();
				SpawnBoostFloatingText($"{upgradedCfg.BranchName} Bậc {_allyDefenseTier}", AllyBasePos + new Vector2(90, -215), new Color(0.56f, 0.96f, 1f, 1f));
				_hud?.ShowEventBanner($"{upgradedCfg.BranchName} Bậc {_allyDefenseTier}/{maxBranchTier} · {upgradedCfg.ShortEffect}", new Color(0.64f, 0.96f, 1f, 1f), 2.5f);
				if (IsOnlinePvp)
				{
					_realtime.SendBattleAction("defense_branch", new { branch = (int)_allyDefenseBranch, tier = _allyDefenseTier, marketLevel = _marketLevel, addHp = 0 });
				}
				break;

			case "market_hp":
				if (_marketHpLevel >= MarketHpCosts.Length || !_economy.TrySpendMatchGold(MarketHpCosts[_marketHpLevel]))
				{
					AudioManager.Instance?.PlaySfx("error", -14f);
					return;
				}
				_marketHpLevel++;
				_allyMaxHp += 500;
				_allyHp = Mathf.Min(_allyMaxHp, _allyHp + 500);
				AnimateAllyMarketLevelUp();
				SyncBaseWorldHpBars();
				SpawnBoostFloatingText("+500 Máu Chợ", AllyBasePos + new Vector2(85, -215), new Color(0.46f, 1f, 0.68f, 1f));
				_hud?.ShowEventBanner($"Gia Cố Máu Chợ Lv.{_marketHpLevel} · +500 Máu tối đa & hồi ngay", new Color(0.54f, 1f, 0.72f, 1f), 2.2f);
				if (IsOnlinePvp)
				{
					_realtime.SendBattleAction("upgrade_stat", new { stat = "market_hp", addHp = 500, level = _marketHpLevel });
				}
				break;

			case "market_storage":
				if (_marketStorageLevel >= MarketStorageCosts.Length || !_economy.TrySpendMatchGold(MarketStorageCosts[_marketStorageLevel]))
				{
					AudioManager.Instance?.PlaySfx("error", -14f);
					return;
				}
				_marketStorageLevel++;
				var curStorageCfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
				_allyDefenseAmmo = GetEffectiveAmmoCapacity(curStorageCfg, isAlly: true);
				_allyDefenseReloadTimer = 0f;
				AnimateAllyMarketLevelUp();
				SpawnBoostFloatingText("+2 Kho Thực Phẩm", AllyBasePos + new Vector2(85, -215), new Color(1f, 0.92f, 0.46f, 1f));
				_hud?.ShowEventBanner($"Mở Rộng Kho Lv.{_marketStorageLevel} · +2 sức chứa, nạp nhanh & +10% Tiền lẻ", new Color(1f, 0.94f, 0.54f, 1f), 2.3f);
				if (IsOnlinePvp)
				{
					_realtime.SendBattleAction("upgrade_stat", new { stat = "market_storage", level = _marketStorageLevel });
				}
				break;

			case "craft":
				if (_craftLevel >= CraftCosts.Length || !_economy.TrySpendMatchGold(CraftCosts[_craftLevel]))
				{
					AudioManager.Instance?.PlaySfx("error", -14f);
					return;
				}
				_craftLevel++;
				UpdateEconomyModifiers();
				int newAllyLv = 1 + _craftLevel;
				for (int i = 0; i < _allyUnits.Count; i++)
				{
					var u = _allyUnits[i];
					if (IsInstanceValid(u) && !u.IsDead)
					{
						u.UpgradeLevelInMatch(newAllyLv);
						SpawnBoostFloatingText($"Lv.{newAllyLv}", u.GlobalPosition + new Vector2(0, -152), new Color(1f, 0.94f, 0.48f, 1f));
					}
				}
				SpawnBoostFloatingText($"Tiểu thương Lv.{newAllyLv}", AllyBasePos + new Vector2(95, -210), new Color(1f, 0.92f, 0.48f, 1f));
				_hud?.ShowEventBanner($"Tay Nghề Quân Lv.{_craftLevel} · Tiểu thương lên Lv.{newAllyLv} (+12% Công/Máu)", new Color(1f, 0.90f, 0.52f, 1f), 2.2f);
				if (IsOnlinePvp)
				{
					_realtime.SendBattleAction("upgrade_stat", new { stat = "craft", level = _craftLevel });
				}
				break;

			case "cash_booth":
				if (_cashBoothLevel >= CashBoothCosts.Length || !_economy.TrySpendMatchGold(CashBoothCosts[_cashBoothLevel]))
				{
					AudioManager.Instance?.PlaySfx("error", -14f);
					return;
				}
				_cashBoothLevel++;
				SpawnBoostFloatingText($"+15% Tiền lẻ", AllyBasePos + new Vector2(85, -215), new Color(1f, 0.92f, 0.42f, 1f));
				_hud?.ShowEventBanner($"Quầy Tiền Lẻ Lv.{_cashBoothLevel} · +15% Tiền lẻ hạ địch & tự thu mỗi 4s", new Color(1f, 0.92f, 0.46f, 1f), 2.2f);
				if (IsOnlinePvp)
				{
					_realtime.SendBattleAction("upgrade_stat", new { stat = "cash_booth", level = _cashBoothLevel });
				}
				break;

			case "repair":
				if (_quickRepairCooldown > 0.05f || _allyHp >= _allyMaxHp || !_economy.TrySpendMatchGold(QuickRepairCost))
				{
					AudioManager.Instance?.PlaySfx("error", -14f);
					return;
				}
				_quickRepairCooldown = QuickRepairCooldownSeconds;
				int actualHealed = Mathf.Min(QuickRepairHealAmount, _allyMaxHp - _allyHp);
				_allyHp = Mathf.Min(_allyMaxHp, _allyHp + QuickRepairHealAmount);
				SyncBaseWorldHpBars();
				SpawnBoostFloatingText($"+{actualHealed} Máu Chợ", AllyBasePos + new Vector2(85, -215), new Color(0.46f, 1f, 0.68f, 1f));
				_hud?.ShowEventBanner($"Sửa Chợ Nhanh! Hồi ngay +{actualHealed} Máu Chợ", new Color(0.56f, 1f, 0.72f, 1f), 2.0f);
				if (IsOnlinePvp)
				{
					_realtime.SendBattleAction("quick_repair", new { heal = actualHealed });
				}
				break;

			case "sale":
				if (_defenseBurstCooldown > 0.05f || _allyBurstRemaining > 0.05f || !_economy.TrySpendMatchGold(MarketDefenseCatalog.BurstSkillCost))
				{
					AudioManager.Instance?.PlaySfx("error", -14f);
					return;
				}
				_defenseBurstCooldown = MarketDefenseCatalog.BurstSkillCooldown;
				TriggerDefenseBurstSkill();
				break;
			default:
				return;
		}

		AudioManager.Instance?.PlaySfx(upgradeId switch
		{
			"repair" => "heal",
			"sale" => "burst",
			_ => "upgrade"
		}, -9f, 0f);
		SyncAllHudState();
	}

	private void OpenDefenseBranchPicker()
	{
		if (_hud == null) return;
		if (!IsOnlinePvp)
		{
			_pausedByBranchPicker = true;
			_isPaused = true;
			if (_economy != null) _economy.IsPaused = true;
		}
		_hud.ToggleUpgradeDrawer(false);
		_hud.ShowDefenseBranchPicker(MarketDefenseCatalog.GetSelectableBranches(), MarketDefenseCatalog.BranchUnlockCost);
	}

	private void OnDefenseBranchModalClosed()
	{
		if (!_pausedByBranchPicker) return;
		_pausedByBranchPicker = false;
		_isPaused = false;
		if (_economy != null) _economy.IsPaused = _matchEnded;
	}

	private void OnDefenseBranchSelected(MarketDefenseBranchId branchId)
	{
		_pausedByBranchPicker = false;
		_isPaused = false;
		if (_economy != null) _economy.IsPaused = _matchEnded;
		if (Is2v2Mode) MarkInput(LocalSlotIndex);

		if (_matchEnded || _economy == null) return;
		if (_allyDefenseBranch != MarketDefenseBranchId.TomatoBase && _allyDefenseTier > 0) return;
		if (!_economy.TrySpendMatchGold(MarketDefenseCatalog.BranchUnlockCost))
		{
			AudioManager.Instance?.PlaySfx("error", -14f);
			return;
		}

		_allyDefenseBranch = branchId;
		_allyDefenseTier = 1;
		_marketLevel = Mathf.Max(_marketLevel, 2);
		_allyMaxHp += 600;
		_allyHp = Mathf.Min(_allyMaxHp, _allyHp + 600);
		AnimateAllyMarketLevelUp();

		var cfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
		_allyDefenseAmmo = GetEffectiveAmmoCapacity(cfg, isAlly: true);
		_allyDefenseReloadTimer = 0f;
		SyncMarketDefendersVisuals();
		SyncBaseWorldHpBars();
		SyncAllHudState();
		SpawnBoostFloatingText("2 Thủ Chợ · +600 Máu", AllyBasePos + new Vector2(85, -215), new Color(0.56f, 0.96f, 1f, 1f));
		AudioManager.Instance?.PlaySfx("upgrade", -10f, 0f);
		_hud?.ShowEventBanner($"Chợ Lv.2 · 2 Thủ Chợ ra trận · Nhánh {cfg.BranchName}!", new Color(0.64f, 0.96f, 1f, 1f), 2.6f);
		if (IsOnlinePvp)
		{
			_realtime.SendBattleAction("defense_branch", new
			{
				branch = (int)_allyDefenseBranch,
				tier = _allyDefenseTier,
				marketLevel = _marketLevel,
				addHp = 600
			});
		}
	}

	private void AnimateAllyMarketLevelUp()
	{
		if (_allyBaseNode == null || !IsInstanceValid(_allyBaseNode)) return;
		float targetSc = _allyBaseInitialScale + (_marketLevel - 1) * 0.03f;
		var tw = _allyBaseNode.CreateTween();
		tw.TweenProperty(_allyBaseNode, "scale", new Vector2(targetSc + 0.06f, targetSc + 0.06f), 0.14f);
		tw.TweenProperty(_allyBaseNode, "scale", new Vector2(targetSc, targetSc), 0.18f);
	}

	private void TriggerDefenseBurstSkill()
	{
		var cfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
		_allyDefenseAmmo = GetEffectiveAmmoCapacity(cfg, isAlly: true);
		_allyDefenseReloadTimer = 0f;
		_allyBurstRemaining = MarketDefenseCatalog.BurstSkillDuration;
		_allyBurstVolleyCd = 0f;

		// Phản hồi tức thì ngay khi bấm Xả Kho: tung 1 đợt đầu + rung nhẹ tạo uy lực!
		_camera?.TriggerShake(7.5f, 0.24f);
		FireMarketBurstVolley(cfg, isAlly: true);
		_hud?.ShowEventBanner($"Xả Kho: {cfg.BurstSkillTitle}! ({MarketDefenseCatalog.BurstSkillDuration:0.0}s)", new Color(1f, 0.90f, 0.44f, 1f), 2.4f);
		if (IsOnlinePvp)
		{
			_realtime.SendBattleAction("defense_burst", new
			{
				branch = (int)_allyDefenseBranch,
				tier = _allyDefenseTier
			});
		}
	}

	private void DamageAllyBase(int dmg, BattleUnit attacker)
	{
		if (_matchEnded) return;
		int effDmg = Mathf.Max(1, dmg);
		if (Is2v2Mode && IsPvpHost) RecordHit(attacker, Mathf.Min(_allyHp, effDmg), hitBase: true);
		_allyBaseDamagedAlertTimer = 3.5f;
		_hud?.FlashAllyBaseDamage();
		_camera?.TriggerShake(4.8f, 0.14f);
		SpawnFloatingText($"-{effDmg}", AllyBasePos + new Vector2(110, -140), new Color(1f, 0.36f, 0.32f, 1f));

		// Trên Đội 2 (Client), máu nhà chợ chuẩn do Đội 1 (Host) đồng bộ 6 lần/giây; giữ hiển thị >= 1 để tránh kết thúc lệch trước Host
		if (IsPvpClient)
		{
			_allyHp = Mathf.Max(1, _allyHp - effDmg);
			SyncBaseWorldHpBars();
			return;
		}

		_allyHp = Mathf.Max(0, _allyHp - effDmg);
		SyncBaseWorldHpBars();
		if (_allyHp <= 0)
		{
			EndMatch(victory: false, "Chợ Nhà đã sập trước sức ép của đối thủ!");
		}
	}

	private void DamageEnemyBase(int dmg, BattleUnit attacker)
	{
		if (_matchEnded) return;
		int effDmg = Mathf.Max(1, dmg);
		if (Is2v2Mode && IsPvpHost) RecordHit(attacker, Mathf.Min(_enemyHp, effDmg), hitBase: true);
		AudioManager.Instance?.PlaySfx("base_hit", -13f, 0.1f);
		SpawnFloatingText($"-{effDmg}", EnemyBasePos + new Vector2(-110, -140), new Color(1f, 0.90f, 0.34f, 1f));

		if (IsPvpClient)
		{
			_enemyHp = Mathf.Max(1, _enemyHp - effDmg);
			SyncBaseWorldHpBars();
			return;
		}

		_enemyHp = Mathf.Max(0, _enemyHp - effDmg);
		SyncBaseWorldHpBars();
		if (_enemyHp <= 0)
		{
			EndMatch(victory: true, "Bạn đã phá sập Chợ Địch và làm chủ phiên chợ!");
		}
	}

	private void EndMatch(bool victory, string subtitle, bool skipFinishReport = false)
	{
		if (_matchEnded) return;
		_matchEnded = true;
		_pausedByBranchPicker = false;
		if (_economy != null) _economy.IsPaused = true;
		_hud?.HideDefenseBranchPicker();

		float elapsedSecF = Mathf.Max(1f, _isUnlimitedMatchTime ? _matchElapsedSeconds : (_matchDurationTotal - _matchTimeRemaining));
		int elapsedSec = Mathf.RoundToInt(elapsedSecF);
		int totalDmg = Mathf.Max(1, _totalUnitDamageDealt + _totalBaseDefenseDamageDealt);
		float baseSharePct = (_totalBaseDefenseDamageDealt * 100f) / totalDmg;
		float cashPerMin = (_totalGoldEarned * 60f) / elapsedSecF;
		var defCfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
		string branchLabel = _allyDefenseTier > 0 ? $"{defCfg.BranchName} Bậc {_allyDefenseTier}" : defCfg.BranchName;

		// Ghi log đủ 5 chỉ số KPI cân bằng phục vụ playtest (docs/BATTLE_MARKET_DEFENSE_NOTES.md)
		GD.Print($"[BattleTelemetry] win={victory} duration={elapsedSec}s branch={_allyDefenseBranch}(T{_allyDefenseTier}) " +
		         $"baseDmgShare={baseSharePct:0.0}% ({_totalBaseDefenseDamageDealt}/{totalDmg}) " +
		         $"freezeTotal={_totalEnemyFreezeSeconds:0.1}s tienLePerMin={cashPerMin:0.0} | {subtitle}");

		bool isDraw = !_isUnlimitedMatchTime && _matchTimeRemaining <= 0f && _allyHp == _enemyHp;
		_data?.ClearPreConsumedOnlineMatchItems();
		string resultStr = isDraw ? "draw" : (victory ? "win" : "lose");
		PlayMatchType currentPlayType = IsOnlinePvp
			? _realtime.ActivePlayType
			: (_data?.SelectedPlayType ?? PlayMatchType.Bot);
		PlayerDataManager.GetExpectedMatchRewards(
			currentPlayType,
			resultStr,
			out int defaultCoins,
			out int defaultRau,
			out int defaultExp,
			out int defaultRp);

		if (IsOnlinePvp)
		{
			var summaryData = BuildAndStoreMatchSummary(
				victory,
				elapsedSec,
				defaultCoins,
				defaultRau,
				defaultExp,
				defaultRp,
				matchId: _realtime.ActiveMatchId,
				playType: currentPlayType,
				isDraw: isDraw);
			if (!skipFinishReport)
			{
				int? winnerTeam = isDraw
					? null
					: (victory ? _realtime.ActiveYourTeam : (_realtime.ActiveYourTeam == 1 ? 2 : 1));
				if (IsPvpHost)
				{
					// Gửi ngay ảnh chụp cuối (0 HP) để các máy Client khớp tức thì rồi báo cáo kết quả chuẩn lên server
					SendHostStateSync();
				}
				object summaryPayload = BuildServerSummaryPayload(summaryData, _realtime.ActiveYourTeam);
				_realtime.SendBattleFinishReport(winnerTeam, resultStr, authoritative: IsPvpHost, summary: summaryPayload);
			}
		}
		else if (_data != null && _data.IsOnlineSession && ApiClient.Instance != null && !string.IsNullOrWhiteSpace(_data.ActiveServerMatchId))
		{
			string matchId = _data.ActiveServerMatchId;
			_data.ActiveServerMatchId = string.Empty;
			var summaryData = BuildAndStoreMatchSummary(
				victory,
				elapsedSec,
				defaultCoins,
				defaultRau,
				defaultExp,
				defaultRp,
				matchId: matchId,
				playType: currentPlayType,
				isDraw: isDraw);
			object summaryPayload = BuildServerSummaryPayload(summaryData, selfTeam: 1);
			// Gửi kết quả qua Autoload PlayerDataManager để không bị hủy khi người chơi bấm Tiếp tục chuyển sang MatchSummaryScreen
			_ = _data.SubmitBotMatchFinishAsync(matchId, resultStr, summaryPayload);
		}
		else
		{
			if (_data != null)
			{
				_data.RecordOfflineMatchResult(victory, out int cDelta, out int rDelta, out int eDelta, out int rpDelta);
				BuildAndStoreMatchSummary(
					victory,
					elapsedSec,
					cDelta,
					rDelta,
					eDelta,
					rpDelta,
					matchId: string.Empty,
					playType: currentPlayType,
					isDraw: isDraw);
			}
		}

		_hud?.ShowMatchResult(victory, isDraw);
	}

	private static object BuildServerSummaryPayload(MatchSummaryData summary, int selfTeam)
	{
		if (summary == null) return null;
		int team1Hp = selfTeam == 1 ? summary.AllyBaseHpPercent : summary.EnemyBaseHpPercent;
		int team2Hp = selfTeam == 1 ? summary.EnemyBaseHpPercent : summary.AllyBaseHpPercent;
		var allRows = new List<object>();
		if (summary.AllyRows != null)
		{
			foreach (var r in summary.AllyRows) allRows.Add(ToSummaryRowPayload(r));
		}
		if (summary.EnemyRows != null)
		{
			foreach (var r in summary.EnemyRows) allRows.Add(ToSummaryRowPayload(r));
		}
		return new
		{
			team1BaseHpPercent = Mathf.Clamp(team1Hp, 0, 100),
			team2BaseHpPercent = Mathf.Clamp(team2Hp, 0, 100),
			durationSeconds = Mathf.Max(1, summary.DurationSeconds),
			rows = allRows
		};
	}

	private static object ToSummaryRowPayload(MatchSummaryPlayerRow r) => new
	{
		playerId = r.PlayerId ?? string.Empty,
		displayName = r.DisplayName ?? "Thương lái",
		level = Mathf.Max(1, r.Level),
		avatarStyleIndex = r.AvatarStyleIndex,
		team = r.Team == 2 ? 2 : 1,
		unitsDeployed = Mathf.Max(0, r.UnitsDeployed),
		kills = Mathf.Max(0, r.Kills),
		damage = Mathf.Max(0, r.Damage),
		marketLevel = Mathf.Clamp(r.MarketLevel, 1, 5),
		rankPointsDelta = r.RankPointsDelta,
		isMvp = r.IsMvp,
		isSvp = r.IsSvp
	};

	private MatchSummaryData BuildAndStoreMatchSummary(
		bool victory,
		int durationSec,
		int coinsDelta,
		int rauDelta,
		int expDelta,
		int rpDelta,
		string matchId = "",
		PlayMatchType? playType = null,
		bool isDraw = false)
	{
		if (_data == null) return null;

		PlayMatchType effectivePlayType = playType
			?? (IsOnlinePvp ? _realtime.ActivePlayType : _data.SelectedPlayType);
		bool isDuo = Is2v2Mode;

		string selfName = _data.PlayerName;
		int selfLevel = _data.PlayerLevel;
		int selfAvatar = _data.AvatarStyleIndex;
		string selfPlayerId = _realtime?.SelfPlayerId ?? string.Empty;
		int myTeam = IsOnlinePvp ? _realtime.ActiveYourTeam : 1;
		int oppTeam = myTeam == 1 ? 2 : 1;
		int teamAllyDmg = Mathf.Max(0, _totalUnitDamageDealt + _totalBaseDefenseDamageDealt);

		int oppRpDelta = effectivePlayType == PlayMatchType.Ranked
			? (victory ? -20 : 35)
			: 0;
		string modeText = isDuo ? "2v2" : "1v1";

		var allyRows = new List<MatchSummaryPlayerRow>();
		var enemyRows = new List<MatchSummaryPlayerRow>();

		if (Is2v2Mode)
		{
			// SelfRow is allyRows[0], including for the second seat and a team-2 host.
			for (int i = 0; i < _playerSlots.Length; i++)
			{
				var slot = _playerSlots[i];
				bool self = i == LocalSlotIndex;
				bool ally = IsAllySlot(i);
				var row = new MatchSummaryPlayerRow
				{
					PlayerId = self ? selfPlayerId : _roster[i]?.Id ?? string.Empty,
					DisplayName = SlotName(i),
					Level = self ? selfLevel : Mathf.Max(1, _roster[i]?.Level ?? (selfLevel - 1)),
					AvatarStyleIndex = PlayerAvatarCatalog.ClampIndex(SlotAvatar(i)),
					Team = i / 2 + 1,
					UnitsDeployed = slot.UnitsDeployed,
					Kills = slot.Kills,
					// The existing summary DTO exposes a single combined damage column.
					Damage = Mathf.RoundToInt(slot.DamageDealt + slot.BaseDamageDealt),
					MarketLevel = ally ? _marketLevel : _enemyMarketLevel,
					RankPointsDelta = ally ? rpDelta : oppRpDelta,
					IsSelf = self,
					IsAllyTeam = ally
				};
				if (self) allyRows.Insert(0, row);
				else (ally ? allyRows : enemyRows).Add(row);
			}
		}
		else if (IsOnlinePvp && _realtime?.ActivePlayers != null && _realtime.ActivePlayers.Count > 0)
		{
			var selfRow = new MatchSummaryPlayerRow
			{
				PlayerId = selfPlayerId,
				DisplayName = selfName,
				Level = selfLevel,
				AvatarStyleIndex = selfAvatar,
				Team = myTeam,
				UnitsDeployed = _unitsDeployedCount,
				Kills = _enemiesDefeatedCount,
				Damage = teamAllyDmg,
				MarketLevel = _marketLevel,
				RankPointsDelta = rpDelta,
				IsSelf = true,
				IsAllyTeam = true
			};
			allyRows.Add(selfRow);

			foreach (var opp in _realtime.ActivePlayers)
			{
				if (opp == null || opp.Team == myTeam || opp.Id == selfPlayerId) continue;
				int oppDeployed = !string.IsNullOrEmpty(opp.Id) && _deployedCountByPlayerId.TryGetValue(opp.Id, out int od) ? od : 0;
				enemyRows.Add(new MatchSummaryPlayerRow
				{
					PlayerId = opp.Id ?? string.Empty,
					DisplayName = string.IsNullOrWhiteSpace(opp.DisplayName) ? "Đối thủ" : opp.DisplayName,
					Level = Mathf.Max(1, opp.Level),
					AvatarStyleIndex = PlayerAvatarCatalog.ClampIndex(opp.AvatarStyleIndex),
					Team = oppTeam,
					UnitsDeployed = oppDeployed,
					Kills = _alliesDefeatedCount,
					Damage = _totalEnemyDamageDealt,
					MarketLevel = _enemyMarketLevel,
					RankPointsDelta = oppRpDelta,
					IsSelf = false,
					IsAllyTeam = false
				});
			}
		}

		if (allyRows.Count == 0)
		{
			allyRows.Add(new MatchSummaryPlayerRow
			{
				PlayerId = selfPlayerId,
				DisplayName = selfName,
				Level = selfLevel,
				AvatarStyleIndex = selfAvatar,
				Team = myTeam,
				UnitsDeployed = _unitsDeployedCount,
				Kills = _enemiesDefeatedCount,
				Damage = teamAllyDmg,
				MarketLevel = _marketLevel,
				RankPointsDelta = rpDelta,
				IsSelf = true,
				IsAllyTeam = true
			});
		}

		if (enemyRows.Count == 0)
		{
			enemyRows.Add(new MatchSummaryPlayerRow
			{
				DisplayName = effectivePlayType == PlayMatchType.Bot ? GameCatalog.GetActiveBotEnemyName(0) : "Ba Tèo",
				Level = Mathf.Max(1, selfLevel - 1),
				AvatarStyleIndex = effectivePlayType == PlayMatchType.Bot ? GameCatalog.GetActiveBotEnemyAvatar(0) : 1,
				Team = oppTeam,
				UnitsDeployed = _enemyUnitsDeployedCount,
				Kills = _alliesDefeatedCount,
				Damage = _totalEnemyDamageDealt,
				MarketLevel = _enemyMarketLevel,
				RankPointsDelta = oppRpDelta,
				IsSelf = false,
				IsAllyTeam = false
			});
		}

		// Chọn MVP ở đội thắng & SVP ở đội thua
		var winGroup = victory ? allyRows : enemyRows;
		var loseGroup = victory ? enemyRows : allyRows;
		MatchSummaryPlayerRow bestWin = null;
		foreach (var r in winGroup)
		{
			if (bestWin == null || r.Damage > bestWin.Damage || (r.Damage == bestWin.Damage && r.IsSelf))
				bestWin = r;
		}
		if (bestWin != null) bestWin.IsMvp = true;

		MatchSummaryPlayerRow bestLose = null;
		foreach (var r in loseGroup)
		{
			if (bestLose == null || r.Damage > bestLose.Damage || (r.Damage == bestLose.Damage && r.IsSelf))
				bestLose = r;
		}
		if (bestLose != null) bestLose.IsSvp = true;

		string activeMapId = IsOnlinePvp ? _realtime?.ActiveMapId : _data?.SelectedMapId;
		var mapMeta = GameCatalog.FindMap(activeMapId);
		int allyHpPct = _allyMaxHp > 0 ? Mathf.Clamp(Mathf.RoundToInt(100f * _allyHp / _allyMaxHp), 0, 100) : 0;
		int enemyHpPct = _enemyMaxHp > 0 ? Mathf.Clamp(Mathf.RoundToInt(100f * _enemyHp / _enemyMaxHp), 0, 100) : 0;

		var summary = new MatchSummaryData
		{
			MatchId = matchId ?? string.Empty,
			Victory = victory,
			IsDraw = isDraw,
			IsRanked = effectivePlayType == PlayMatchType.Ranked,
			IsOnlinePvp = IsOnlinePvp,
			HasDetailedStats = true,
			TeamModeLabel = modeText,
			MapName = mapMeta?.Name ?? "Chợ đầu mối",
			PlayTypeLabel = GameCatalog.GetPlayTypeShortLabel(effectivePlayType),
			AllyBaseHpPercent = allyHpPct,
			EnemyBaseHpPercent = enemyHpPct,
			DurationSeconds = Mathf.Max(1, durationSec),
			SelfRow = allyRows[0],
			OpponentRow = enemyRows[0],
			AllyRows = allyRows,
			EnemyRows = enemyRows,
			CoinsDelta = coinsDelta,
			RauDelta = rauDelta,
			ExpDelta = expDelta,
			RpDelta = rpDelta,
			RankTierAfter = _data.CurrentSeasonRankIndex,
			RankPointsAfter = _data.CurrentRankPoints,
			LevelAfter = _data.PlayerLevel,
			ExpAfter = _data.PlayerExp,
			ExpToNextLevel = _data.PlayerExpToNextLevel
		};

		_data.SetLastMatchSummary(summary);
		return summary;
	}

	private void OpenMatchSummaryScreen()
	{
		if (IsOnlinePvp && _realtime != null)
		{
			_realtime.SetBattleSceneAttached(false);
			// Chỉ xóa trạng thái phòng khi server đã trả battle_ended; nếu chưa kịp về thì PlayerDataManager sẽ tự nhận & cập nhật trực tiếp lên MatchSummaryScreen
			if (string.Equals(_realtime.ActiveBattlePhase, "ended", StringComparison.OrdinalIgnoreCase))
			{
				_realtime.ClearBattleState();
			}
		}
		_isPaused = false;
		GetTree().ChangeSceneToFile("res://scenes/ui/match_summary_screen.tscn");
	}

	private void GrantMatchGold(int amount, Vector2 worldDropPos)
	{
		if (amount <= 0 || _economy == null) return;
		if (string.Equals(_data?.EquippedShopSkinId, "skin_apron_gold", StringComparison.OrdinalIgnoreCase))
		{
			int bonus = amount >= 10 ? Mathf.Max(1, Mathf.RoundToInt(amount * 0.05f)) : 0;
			amount += bonus;
		}
		_totalGoldEarned += amount;
		_economy.AddKillGold(amount);
		AudioManager.Instance?.PlaySfx("cash", -16f, 0.04f);
		_hud?.SpawnFlyingBillFromWorld(worldDropPos, amount, showRewardPopup: true);
	}

	private void OnRadishesChanged(int red, int white, float redProg, float whiteProg)
	{
		if (_hud == null || _economy == null) return;
		_hud.UpdateRadishState(
			red, _economy.MaxRedRadish, redProg, _economy.RedRemainingSeconds, _economy.UnlimitedRedRadish, _economy.RedSpeedMultiplier > 1.05f,
			white, _economy.MaxWhiteRadish, whiteProg, _economy.WhiteRemainingSeconds, _economy.UnlimitedWhiteRadish, _economy.WhiteSpeedMultiplier > 1.05f);
	}

	private void SurrenderMatch()
	{
		if (_matchEnded) return;
		if (IsOnlinePvp)
		{
			_realtime.SendBattleForfeit();
		}
		EndMatch(victory: false, "Bạn đã đầu hàng trận đấu.", skipFinishReport: true);
	}

	private void ExitToLobby()
	{
		if (IsOnlinePvp)
		{
			if (!_matchEnded)
			{
				_realtime.SendBattleForfeit();
			}
			_realtime.ClearBattleState();
		}
		else if (!_matchEnded && _data != null && _data.IsOnlineSession && ApiClient.Instance != null && !string.IsNullOrWhiteSpace(_data.ActiveServerMatchId))
		{
			string abandonedId = _data.ActiveServerMatchId;
			_data.ActiveServerMatchId = string.Empty;
			_ = ApiClient.Instance.FinishMatchAsync(abandonedId, "left");
		}
		_data?.ClearPreConsumedOnlineMatchItems();
		_isPaused = false;
		GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
	}

	private void BindRealtimeBattleEvents()
	{
		if (_realtime == null) return;
		UnbindRealtimeBattleEvents();
		_realtime.BattleActionReceived += OnRealtimeBattleAction;
		_realtime.BattleHostChanged += OnRealtimeHostChanged;
		_realtime.BattlePlayerDisconnected += OnRealtimePlayerDisconnected;
		_realtime.BattlePlayerReconnected += OnRealtimePlayerReconnected;
		_realtime.BattlePlayerForfeited += OnRealtimePlayerForfeited;
		_realtime.BattleRejoinReceived += OnRealtimeBattleRejoin;
		_realtime.BattleEnded += OnRealtimeBattleEnded;
	}

	private void UnbindRealtimeBattleEvents()
	{
		if (_realtime == null) return;
		_realtime.BattleActionReceived -= OnRealtimeBattleAction;
		_realtime.BattleHostChanged -= OnRealtimeHostChanged;
		_realtime.BattlePlayerDisconnected -= OnRealtimePlayerDisconnected;
		_realtime.BattlePlayerReconnected -= OnRealtimePlayerReconnected;
		_realtime.BattlePlayerForfeited -= OnRealtimePlayerForfeited;
		_realtime.BattleRejoinReceived -= OnRealtimeBattleRejoin;
		_realtime.BattleEnded -= OnRealtimeBattleEnded;
	}

	private void BuildRemotePlayerProfileLookup()
	{
		_remoteProfilesByPlayer.Clear();
		if (_realtime?.ActivePlayers == null) return;

		var baseChars = PlayerDataManager.CreateDefaultCharacters();
		var baseById = new Dictionary<int, CharacterProfile>();
		foreach (var ch in baseChars) baseById[ch.Id] = ch;

		foreach (var p in _realtime.ActivePlayers)
		{
			if (string.IsNullOrEmpty(p.Id)) continue;
			var map = new Dictionary<int, CharacterProfile>();
			if (p.Loadout?.Characters != null)
			{
				foreach (var lc in p.Loadout.Characters)
				{
					if (!baseById.TryGetValue(lc.CharacterId, out var tmpl)) continue;
					map[lc.CharacterId] = new CharacterProfile
					{
						Id = tmpl.Id,
						Name = tmpl.Name,
						Role = tmpl.Role,
						DamageLevel = lc.DamageLevel,
						HealthLevel = lc.HealthLevel,
						DefenseLevel = lc.DefenseLevel,
						Damage = Mathf.Min(100, tmpl.Damage + lc.DamageLevel * 5),
						Health = tmpl.Health + lc.HealthLevel * 10,
						Defense = Mathf.Min(100, tmpl.Defense + lc.DefenseLevel * 5),
						IsUnlocked = true,
						Tint = tmpl.Tint,
						RedRadishCost = tmpl.RedRadishCost,
						WhiteRadishCost = tmpl.WhiteRadishCost,
						DeployCooldownSeconds = tmpl.DeployCooldownSeconds
					};
				}
			}
			_remoteProfilesByPlayer[p.Id] = map;
		}
	}

	private CharacterProfile ResolveRemoteCharacterProfile(string senderId, int charId)
	{
		if (!string.IsNullOrEmpty(senderId)
			&& _remoteProfilesByPlayer.TryGetValue(senderId, out var map)
			&& map.TryGetValue(charId, out var custom))
		{
			return custom;
		}

		_defaultCharactersCache ??= PlayerDataManager.CreateDefaultCharacters();
		foreach (var ch in _defaultCharactersCache)
		{
			if (ch.Id == charId) return ch;
		}
		return _defaultCharactersCache.Length > 0 ? _defaultCharactersCache[0] : null;
	}

	private void SendHostStateSync()
	{
		if (!IsOnlinePvp || !IsPvpHost || _realtime == null) return;

		PruneDeadUnits(_allyUnits);
		PruneDeadUnits(_enemyUnits);

		bool hostIsTeam1 = _realtime.ActiveYourTeam == 1;
		float mirrorSumX = AllyBasePos.X + EnemyBasePos.X;

		var packedUnits = new List<object>(_allyUnits.Count + _enemyUnits.Count);
		PackUnitsForHostSync(_allyUnits, teamNumber: hostIsTeam1 ? 1 : 2, mirrorToTeam1Space: !hostIsTeam1, mirrorSumX, packedUnits);
		PackUnitsForHostSync(_enemyUnits, teamNumber: hostIsTeam1 ? 2 : 1, mirrorToTeam1Space: !hostIsTeam1, mirrorSumX, packedUnits);

		// Luôn chuẩn hóa theo hệ tọa độ chuẩn Đội 1 (t1 = Đội 1, t2 = Đội 2) để cả Đồng đội Đội 1 lẫn Đội 2 giải mã chính xác trong 2v2
		var snapshot = new Dictionary<string, object>
		{
			["t1Hp"] = hostIsTeam1 ? _allyHp : _enemyHp,
			["t1Max"] = hostIsTeam1 ? _allyMaxHp : _enemyMaxHp,
			["t2Hp"] = hostIsTeam1 ? _enemyHp : _allyHp,
			["t2Max"] = hostIsTeam1 ? _enemyMaxHp : _allyMaxHp,
			["timeRem"] = _isUnlimitedMatchTime ? -1f : _matchTimeRemaining,
			["flagOwner"] = hostIsTeam1 ? _midFlagOwner : -_midFlagOwner,
			["flagProg"] = hostIsTeam1 ? _midFlagCaptureProgress : -_midFlagCaptureProgress,
			["t1Lv"] = hostIsTeam1 ? _marketLevel : _enemyMarketLevel,
			["t2Lv"] = hostIsTeam1 ? _enemyMarketLevel : _marketLevel,
			["t1Ammo"] = hostIsTeam1 ? _allyDefenseAmmo : _enemyDefenseAmmo,
			["t2Ammo"] = hostIsTeam1 ? _enemyDefenseAmmo : _allyDefenseAmmo,
			["t1Br"] = hostIsTeam1 ? (int)_allyDefenseBranch : (int)_enemyDefenseBranch,
			["t1Tier"] = hostIsTeam1 ? _allyDefenseTier : _enemyDefenseTier,
			["t2Br"] = hostIsTeam1 ? (int)_enemyDefenseBranch : (int)_allyDefenseBranch,
			["t2Tier"] = hostIsTeam1 ? _enemyDefenseTier : _allyDefenseTier,
			["t1Garden"] = hostIsTeam1 ? _gardenLevel : -1,
			["t1Craft"] = hostIsTeam1 ? _craftLevel : _enemyCraftLevel,
			["t1Storage"] = hostIsTeam1 ? _marketStorageLevel : _enemyMarketStorageLevel,
			["t1HpLv"] = hostIsTeam1 ? _marketHpLevel : -1,
			["t1Cash"] = hostIsTeam1 ? _cashBoothLevel : -1,
			["t2Garden"] = hostIsTeam1 ? -1 : _gardenLevel,
			["t2Craft"] = hostIsTeam1 ? _enemyCraftLevel : _craftLevel,
			["t2Storage"] = hostIsTeam1 ? _enemyMarketStorageLevel : _marketStorageLevel,
			["t2HpLv"] = hostIsTeam1 ? -1 : _marketHpLevel,
			["t2Cash"] = hostIsTeam1 ? -1 : _cashBoothLevel,
			["u"] = packedUnits
		};
		if (Is2v2Mode)
		{
			snapshot["slotCtrl"] = Array.ConvertAll(_playerSlots, slot => (int)slot.ControlMode);
			snapshot["slotStats"] = Array.ConvertAll(_playerSlots, slot => new[]
			{
				slot.UnitsDeployed, slot.Kills, Mathf.RoundToInt(slot.DamageDealt), Mathf.RoundToInt(slot.BaseDamageDealt)
			});
		}
		_realtime.SendBattleAction("state_sync", snapshot);
	}

	private void PackUnitsForHostSync(List<BattleUnit> list, int teamNumber, bool mirrorToTeam1Space, float mirrorSumX, List<object> dest)
	{
		for (int i = 0; i < list.Count; i++)
		{
			var u = list[i];
			if (!IsInstanceValid(u) || u.IsDead) continue;
			if (u.NetUnitId <= 0) u.NetUnitId = ++_nextNetUnitId;

			int flags = (u.IsAttackingState ? 1 : 0)
				| (u.IsFrozen ? 2 : 0)
				| (u.IsSlowed ? 4 : 0)
				| (u.IsWeakened ? 8 : 0)
				| (((int)u.CurrentLooterPhase & 7) << 4);

			float canonicalX = mirrorToTeam1Space ? (mirrorSumX - u.GlobalPosition.X) : u.GlobalPosition.X;

			var fields = new[]
			{
				u.NetUnitId,
				teamNumber,
				u.CharacterId,
				Mathf.RoundToInt(canonicalX),
				Mathf.RoundToInt(u.GlobalPosition.Y),
				u.CurrentHp,
				u.MaxHp,
				u.UnitLevel,
				flags,
				u.PendingClientSpawnId
			};
			if (!Is2v2Mode) dest.Add(fields);
			else
			{
				// Keep the original ten integers intact; progress is a normalized float.
				var extended = new object[fields.Length + 3];
				Array.Copy(fields, extended, fields.Length);
				extended[10] = u.OwnerSlot;
				extended[11] = u.LaneIndex;
				extended[12] = u.PathProgress;
				dest.Add(extended);
			}
		}
	}

	private BattleUnit FindUnitByNetId(int netId)
	{
		if (netId <= 0) return null;
		for (int i = 0; i < _allyUnits.Count; i++)
		{
			if (IsInstanceValid(_allyUnits[i]) && !_allyUnits[i].IsDead && _allyUnits[i].NetUnitId == netId)
				return _allyUnits[i];
		}
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			if (IsInstanceValid(_enemyUnits[i]) && !_enemyUnits[i].IsDead && _enemyUnits[i].NetUnitId == netId)
				return _enemyUnits[i];
		}
		return null;
	}

	private BattleUnit FindPredictedAllyByClientSpawnId(int clientSpawnId, int ownerSlot)
	{
		if (clientSpawnId <= 0) return null;
		for (int i = 0; i < _allyUnits.Count; i++)
		{
			var u = _allyUnits[i];
			if (IsInstanceValid(u) && !u.IsDead && u.NetUnitId <= 0 && u.PendingClientSpawnId == clientSpawnId
				&& (!Is2v2Mode || u.OwnerSlot == ownerSlot))
				return u;
		}
		return null;
	}

	private void ApplyHostStateSync(JsonElement data)
	{
		int prevAllyHp = _allyHp;
		bool myScreenIsTeam1 = _realtime.ActiveYourTeam == 1;

		int t1Max = Mathf.Clamp(ReadJsonInt(data, "t1Max", myScreenIsTeam1 ? _allyMaxHp : _enemyMaxHp), 500, 10000);
		int t1Hp = Mathf.Clamp(ReadJsonInt(data, "t1Hp", myScreenIsTeam1 ? _allyHp : _enemyHp), 0, t1Max);
		int t2Max = Mathf.Clamp(ReadJsonInt(data, "t2Max", myScreenIsTeam1 ? _enemyMaxHp : _allyMaxHp), 500, 10000);
		int t2Hp = Mathf.Clamp(ReadJsonInt(data, "t2Hp", myScreenIsTeam1 ? _enemyHp : _allyHp), 0, t2Max);
		float rawTimeRem = ReadJsonFloat(data, "timeRem", _isUnlimitedMatchTime ? -1f : _matchTimeRemaining);
		bool unlimitedFromHost = _isUnlimitedMatchTime || rawTimeRem < 0f;
		float timeRem = unlimitedFromHost ? 0f : Mathf.Clamp(rawTimeRem, 0f, Mathf.Max(1f, _matchDurationTotal));
		int hostFlagOwner = ReadJsonInt(data, "flagOwner", 0);
		float hostFlagProg = Mathf.Clamp(ReadJsonFloat(data, "flagProg", 0f), -1f, 1f);
		int t1Lv = Mathf.Clamp(ReadJsonInt(data, "t1Lv", myScreenIsTeam1 ? _marketLevel : _enemyMarketLevel), 1, 3);
		int t2Lv = Mathf.Clamp(ReadJsonInt(data, "t2Lv", myScreenIsTeam1 ? _enemyMarketLevel : _marketLevel), 1, 3);

		// Đội 1 (Đồng đội của Host trong 2v2): t1 là Chợ Ta, t2 là Chợ Địch, giữ nguyên hướng; Đội 2: đảo gương t2 <-> t1
		_allyMaxHp = myScreenIsTeam1 ? t1Max : t2Max;
		_allyHp = myScreenIsTeam1 ? t1Hp : t2Hp;
		_enemyMaxHp = myScreenIsTeam1 ? t2Max : t1Max;
		_enemyHp = myScreenIsTeam1 ? t2Hp : t1Hp;
		_marketLevel = Mathf.Max(_marketLevel, myScreenIsTeam1 ? t1Lv : t2Lv);
		_enemyMarketLevel = Mathf.Max(_enemyMarketLevel, myScreenIsTeam1 ? t2Lv : t1Lv);

		string allyAmmoKey = myScreenIsTeam1 ? "t1Ammo" : "t2Ammo";
		string enemyAmmoKey = myScreenIsTeam1 ? "t2Ammo" : "t1Ammo";
		if (HasJsonProp(data, allyAmmoKey)) _allyDefenseAmmo = Mathf.Max(0, ReadJsonInt(data, allyAmmoKey, _allyDefenseAmmo));
		if (HasJsonProp(data, enemyAmmoKey)) _enemyDefenseAmmo = Mathf.Max(0, ReadJsonInt(data, enemyAmmoKey, _enemyDefenseAmmo));

		bool defenderVisualDirty = false;
		string allyBrKey = myScreenIsTeam1 ? "t1Br" : "t2Br";
		string allyTierKey = myScreenIsTeam1 ? "t1Tier" : "t2Tier";
		if (HasJsonProp(data, allyBrKey) && HasJsonProp(data, allyTierKey))
		{
			int br = ReadJsonInt(data, allyBrKey, (int)_allyDefenseBranch);
			int tr = Mathf.Clamp(ReadJsonInt(data, allyTierKey, _allyDefenseTier), 0, 3);
			if (Enum.IsDefined(typeof(MarketDefenseBranchId), br))
			{
				var nextBr = (MarketDefenseBranchId)br;
				if (nextBr != _allyDefenseBranch || tr != _allyDefenseTier)
				{
					_allyDefenseBranch = nextBr;
					_allyDefenseTier = tr;
					defenderVisualDirty = true;
				}
			}
		}

		string enemyBrKey = myScreenIsTeam1 ? "t2Br" : "t1Br";
		string enemyTierKey = myScreenIsTeam1 ? "t2Tier" : "t1Tier";
		if (HasJsonProp(data, enemyBrKey) && HasJsonProp(data, enemyTierKey))
		{
			int br = ReadJsonInt(data, enemyBrKey, (int)_enemyDefenseBranch);
			int tr = Mathf.Clamp(ReadJsonInt(data, enemyTierKey, _enemyDefenseTier), 0, 3);
			if (Enum.IsDefined(typeof(MarketDefenseBranchId), br))
			{
				var nextBr = (MarketDefenseBranchId)br;
				if (nextBr != _enemyDefenseBranch || tr != _enemyDefenseTier)
				{
					_enemyDefenseBranch = nextBr;
					_enemyDefenseTier = tr;
					defenderVisualDirty = true;
				}
			}
		}
		if (defenderVisualDirty) SyncMarketDefendersVisuals();

		// Đồng bộ cấp nâng cấp dùng chung của đội khi rejoin hoặc chơi 2v2
		string allyPrefix = myScreenIsTeam1 ? "t1" : "t2";
		string enemyPrefix = myScreenIsTeam1 ? "t2" : "t1";
		bool econChanged = false;
		int syncGarden = ReadJsonInt(data, allyPrefix + "Garden", -1);
		if (syncGarden > _gardenLevel && syncGarden <= GardenCosts.Length) { _gardenLevel = syncGarden; econChanged = true; }
		int syncCraft = ReadJsonInt(data, allyPrefix + "Craft", -1);
		if (syncCraft > _craftLevel && syncCraft <= CraftCosts.Length) { _craftLevel = syncCraft; econChanged = true; }
		int syncStorage = ReadJsonInt(data, allyPrefix + "Storage", -1);
		if (syncStorage > _marketStorageLevel && syncStorage <= MarketStorageCosts.Length) { _marketStorageLevel = syncStorage; }
		int syncHpLv = ReadJsonInt(data, allyPrefix + "HpLv", -1);
		if (syncHpLv > _marketHpLevel && syncHpLv <= MarketHpCosts.Length) { _marketHpLevel = syncHpLv; }
		int syncCash = ReadJsonInt(data, allyPrefix + "Cash", -1);
		if (syncCash > _cashBoothLevel && syncCash <= CashBoothCosts.Length) { _cashBoothLevel = syncCash; }

		int syncEnemyCraft = ReadJsonInt(data, enemyPrefix + "Craft", -1);
		if (syncEnemyCraft > _enemyCraftLevel && syncEnemyCraft <= CraftCosts.Length) _enemyCraftLevel = syncEnemyCraft;
		int syncEnemyStorage = ReadJsonInt(data, enemyPrefix + "Storage", -1);
		if (syncEnemyStorage > _enemyMarketStorageLevel && syncEnemyStorage <= MarketStorageCosts.Length) _enemyMarketStorageLevel = syncEnemyStorage;
		if (econChanged) UpdateEconomyModifiers();

		if (_allyHp < prevAllyHp)
		{
			_allyBaseDamagedAlertTimer = 3.5f;
			_hud?.FlashAllyBaseDamage();
		}

		if (!unlimitedFromHost && _matchElapsedSeconds < 0.5f && timeRem <= 90f && !_suddenDeathAnnounced)
		{
			// Vào lại trận PvP đang ở giai đoạn Giờ chợ tan: đánh dấu im lặng để không hú lại còi urgent.
			_suddenDeathAnnounced = true;
		}
		if (!unlimitedFromHost && Mathf.Abs(_matchTimeRemaining - timeRem) > 0.15f)
		{
			_matchTimeRemaining = timeRem;
		}
		int newOwner = myScreenIsTeam1 ? hostFlagOwner : -hostFlagOwner;
		if (newOwner != 0 && newOwner != _midFlagOwner)
			AudioManager.Instance?.PlaySfx(newOwner > 0 ? "flag" : "lost", -9f, 0f);
		_midFlagOwner = newOwner;
		_midFlagCaptureProgress = myScreenIsTeam1 ? hostFlagProg : -hostFlagProg;
		_midFlagVisual?.SetState(_midFlagOwner, _midFlagCaptureProgress);
		SyncBaseWorldHpBars();

		// Đối chiếu & tự phục hồi toàn bộ danh sách lính theo ảnh chụp chuẩn từ Host
		if (Is2v2Mode) ApplySlotSnapshot(data);
		if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("u", out var unitsEl) && unitsEl.ValueKind == JsonValueKind.Array)
		{
			float mirrorSumX = AllyBasePos.X + EnemyBasePos.X;
			var aliveNetIds = new HashSet<int>();

			foreach (var item in unitsEl.EnumerateArray())
			{
				if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 9) continue;

				int netId = item[0].GetInt32();
				int team = item[1].GetInt32();
				int charId = item[2].GetInt32();
				float canonicalTeam1X = item[3].GetInt32();
				float hostY = item[4].GetInt32();
				int hp = item[5].GetInt32();
				int maxHp = item[6].GetInt32();
				int lv = item[7].GetInt32();
				int flags = item[8].GetInt32();
				int cSpawnId = item.GetArrayLength() >= 10 ? item[9].GetInt32() : 0;
				bool extended = Is2v2Mode && item.GetArrayLength() >= 13;
				int owner = extended ? item[10].GetInt32() : (team == 1 ? 0 : 2);
				if (Is2v2Mode && (owner is < 0 or > 3 || owner / 2 + 1 != team)) continue;
				int? lane = extended ? Mathf.Clamp(item[11].GetInt32(), 0, 1) : null;

				if (netId <= 0) continue;
				aliveNetIds.Add(netId);

				bool isAllyOnMyScreen = team == _realtime.ActiveYourTeam;
				float targetX = myScreenIsTeam1 ? canonicalTeam1X : (mirrorSumX - canonicalTeam1X);
				float targetY = hostY;
				bool isAttacking = (flags & 1) != 0;
				int looterPhase = (flags >> 4) & 7;

				BattleUnit unit = FindUnitByNetId(netId);
				if (unit == null && isAllyOnMyScreen && cSpawnId > 0)
				{
					unit = FindPredictedAllyByClientSpawnId(cSpawnId, owner);
					if (unit != null)
					{
						unit.NetUnitId = netId;
					}
				}

				if (unit == null)
				{
					var profile = ResolveRemoteCharacterProfile(Is2v2Mode ? _roster[owner]?.Id : null, charId);
					if (profile != null)
					{
						unit = SpawnUnit(
							profile,
							isAlly: isAllyOnMyScreen,
							statMult: 1f,
							unitLevelOverride: Mathf.Max(1, lv),
							laneIdxOverride: lane, ownerSlot: owner,
							explicitPosOverride: new Vector2(targetX, targetY));
						if (unit != null)
						{
							unit.NetUnitId = netId;
							unit.ApplyAuthoritativeStats(maxHp, profile.Damage, profile.Defense);
						}
					}
				}

				unit?.ReconcileFromHostSnapshot(targetX, targetY, hp, maxHp, lv, isAttacking, looterPhase);
				if (extended && unit != null)
				{
					if (unit.OwnerSlot != owner || unit.LaneIndex != lane.Value)
						ConfigureDuoUnit(unit, owner, lane.Value, isAllyOnMyScreen);
					unit.ApplyPathProgressSync(item[12].GetSingle());
				}
			}

			ReconcileDeadUnitsFromHost(_allyUnits, aliveNetIds, isEnemyList: false);
			ReconcileDeadUnitsFromHost(_enemyUnits, aliveNetIds, isEnemyList: true);
		}

		if (_allyHp <= 0)
		{
			EndMatch(victory: false, "Chợ Nhà đã sập trước sức ép của đối thủ!");
		}
		else if (_enemyHp <= 0)
		{
			EndMatch(victory: true, "Bạn đã phá sập Chợ Địch và làm chủ phiên chợ!");
		}
		else if (!unlimitedFromHost && _matchTimeRemaining <= 0.01f)
		{
			bool allyWins = _allyHp >= _enemyHp;
			EndMatch(allyWins, allyWins ? "Hết giờ — Chợ Ta giữ vững máu cao hơn!" : "Hết giờ — Chợ Địch còn nhiều máu hơn!");
		}
	}

	private void ReconcileDeadUnitsFromHost(List<BattleUnit> list, HashSet<int> aliveHostNetIds, bool isEnemyList)
	{
		for (int i = list.Count - 1; i >= 0; i--)
		{
			var u = list[i];
			if (!IsInstanceValid(u) || u.IsDead) continue;

			if (u.NetUnitId > 0 && !aliveHostNetIds.Contains(u.NetUnitId))
			{
				u.ForceKillFromHost();
				if (isEnemyList)
				{
					RegisterEnemyDefeated(u);
				}
			}
			else if (!isEnemyList && u.NetUnitId <= 0 && u.PendingClientSpawnId > 0 && (_pvpElapsedSec - u.PredictedSpawnTimeSec) > 2.5f)
			{
				// Xóa đơn vị dự đoán quá hạn không được Host xác nhận (VD: chạm giới hạn số lượng)
				u.ForceKillFromHost();
			}
		}
	}

	private void OnRealtimeBattleAction(RealtimeBattleActionDto act)
	{
		if (!IsOnlinePvp || _matchEnded || act == null) return;

		bool fromAllyTeam = act.SenderTeam == _realtime.ActiveYourTeam;
		JsonElement data = act.Data;
		int senderSlot = -1;
		if (Is2v2Mode && act.Action is not ("state_sync" or "base_hp_sync"))
		{
			senderSlot = SlotFor(act.SenderId);
			if (senderSlot < 0 || senderSlot == LocalSlotIndex || senderSlot / 2 + 1 != act.SenderTeam ||
				data.ValueKind != JsonValueKind.Object) return;
			switch (act.Action)
			{
				case "team_ping":
					string ping = ReadJsonString(data, "pingType");
					if (PingPosition(ping) is not Vector2 pos) return;
					MarkInput(senderSlot);
					if (fromAllyTeam)
					{
						var world = new Vector2(ReadJsonFloat(data, "x", pos.X), ReadJsonFloat(data, "y", pos.Y));
						TacticalPingReceived?.Invoke(ping, SlotName(senderSlot), world, senderSlot);
					}
					return;
				case "sticker":
					string sticker = ReadJsonString(data, "stickerId");
					if (string.IsNullOrWhiteSpace(sticker)) return;
					MarkInput(senderSlot);
					StickerReceived?.Invoke(sticker, SlotName(senderSlot), senderSlot, act.SenderTeam);
					return;
				case "upgrade_stat" when ReadJsonString(data, "stat") is "market_hp" or "market_storage" or "garden" or "craft" or "cash_booth":
				case "quick_repair":
				case "defense_branch":
				case "defense_burst":
				case "use_item" when GameCatalog.FindConsumable(ReadJsonString(data, "itemId")) != null:
					MarkInput(senderSlot);
					break;
				case "spawn_unit": break;
				default: return;
			}
		}

		switch (act.Action)
		{
			case "spawn_unit":
			{
				int netId = ReadJsonInt(data, "netId", 0);
				int clientSpawnId = ReadJsonInt(data, "clientSpawnId", 0);
				int charId = ReadJsonInt(data, "charId", 0);
				float statMult = Mathf.Clamp(ReadJsonFloat(data, "statMult", 1f), 0.5f, 3.0f);
				int unitLevel = Mathf.Clamp(ReadJsonInt(data, "unitLevel", 1), 1, 10);
				int? laneIdx = HasJsonProp(data, "laneIdx") ? ReadJsonInt(data, "laneIdx", 0) : null;
				float? flankSide = HasJsonProp(data, "flankSide") ? ReadJsonFloat(data, "flankSide", -1f) : null;
				int remoteMaxHp = ReadJsonInt(data, "maxHp", 0);
				int remoteBaseDmg = ReadJsonInt(data, "baseDmg", 0);
				int remoteDef = ReadJsonInt(data, "def", -1);

				if (Is2v2Mode)
				{
					if (ReadJsonInt(data, "ownerSlot", senderSlot) != senderSlot || laneIdx is < 0 or > 1) return;
					if (ReadJsonInt(data, "charId", -1) < 0) return;
					var ids = _roster[senderSlot]?.Loadout?.CharacterIds;
					if (ids is { Count: > 0 } && !ids.Contains(charId)) return;
					// Other clients' unnumbered spawns arrive in the host snapshot.
					if (IsPvpClient && netId <= 0) return;
				}
				if (IsPvpClient && netId > 0 && FindUnitByNetId(netId) != null)
				{
					return;
				}

				float latencySec = 0f;
				long sentAt = ReadJsonLong(data, "sentAt", 0);
				long refTime = sentAt > 0 ? sentAt : act.ServerTime;
				if (refTime > 0)
				{
					latencySec = Mathf.Clamp((_realtime.EstimatedServerNowMs - refTime) / 1000f, 0f, 0.55f);
				}

				var profile = ResolveRemoteCharacterProfile(act.SenderId, charId);
				if (profile == null) return;
				if (Is2v2Mode)
				{
					if (profile.Id != charId) return;
					MarkInput(senderSlot);
				}

				var teamList = fromAllyTeam ? _allyUnits : _enemyUnits;
				PruneDeadUnits(teamList);
				if (!Is2v2Mode && teamList.Count >= MaxUnitsPerTeam) return;
				if (IsLooterProfile(profile) && HasActiveLooterOnField(teamList)) return;

				var spawned = SpawnUnit(profile, isAlly: fromAllyTeam, statMult, unitLevel, laneIdx, flankSide, latencySec, ownerSlot: senderSlot);
				if (spawned != null)
				{
					if (remoteMaxHp >= 40 && remoteBaseDmg >= 4)
					{
						spawned.ApplyAuthoritativeStats(
							Mathf.Clamp(remoteMaxHp, 40, 4000),
							Mathf.Clamp(remoteBaseDmg, 4, 600),
							remoteDef >= 0 ? Mathf.Clamp(remoteDef, 0, 150) : spawned.Defense);
					}

					if (!string.IsNullOrEmpty(act.SenderId))
					{
						_deployedCountByPlayerId[act.SenderId] = _deployedCountByPlayerId.TryGetValue(act.SenderId, out int prev) ? prev + 1 : 1;
					}

					if (IsPvpHost)
					{
						if (Is2v2Mode)
						{
							var sender = _playerSlots[senderSlot];
							sender.SelectedLane = spawned.LaneIndex;
							sender.Economy.TryDeployCharacter(profile);
						}
						spawned.NetUnitId = ++_nextNetUnitId;
						spawned.PendingClientSpawnId = clientSpawnId;
						// Phản hồi ảnh chụp ngay lập tức để các máy Client khớp netId & không tạo trễ
						SendHostStateSync();
					}
					else if (netId > 0)
					{
						spawned.NetUnitId = netId;
					}
					else if (fromAllyTeam && clientSpawnId > 0)
					{
						// Trong 2v2: gắn PendingClientSpawnId cho lính dự đoán của đồng đội để không bị nhân đôi khi state_sync về
						spawned.PendingClientSpawnId = clientSpawnId;
						spawned.PredictedSpawnTimeSec = _pvpElapsedSec;
					}
				}
				break;
			}

			case "state_sync":
			case "base_hp_sync":
			{
				// Mọi Client (cả Đồng đội Đội 1 lẫn Đội 2) áp dụng ảnh chụp chuẩn từ Host duy nhất
				if (IsPvpHost) break;
				if (!string.IsNullOrEmpty(_realtime.ActiveHostPlayerId) &&
					!string.IsNullOrEmpty(act.SenderId) &&
					!string.Equals(act.SenderId, _realtime.ActiveHostPlayerId, StringComparison.Ordinal))
				{
					break;
				}
				ApplyHostStateSync(data);
				break;
			}

			case "upgrade_stat":
			{
				string stat = ReadJsonString(data, "stat");
				if (stat == "market_hp")
				{
					int addHp = Mathf.Clamp(ReadJsonInt(data, "addHp", 500), 100, 1000);
					int lv = Mathf.Clamp(ReadJsonInt(data, "level", _marketHpLevel + 1), 0, MarketHpCosts.Length);
					if (fromAllyTeam)
					{
						_marketHpLevel = Mathf.Max(_marketHpLevel, lv);
						_allyMaxHp += addHp;
						_allyHp = Mathf.Min(_allyMaxHp, _allyHp + addHp);
						SpawnBoostFloatingText($"+{addHp} Máu Chợ", AllyBasePos + new Vector2(85, -215), new Color(0.46f, 1f, 0.68f, 1f));
						_hud?.ShowEventBanner($"Đồng đội gia cố +{addHp} Máu Chợ!", new Color(0.54f, 1f, 0.72f, 1f), 2.0f);
					}
					else
					{
						_enemyMaxHp += addHp;
						_enemyHp = Mathf.Min(_enemyMaxHp, _enemyHp + addHp);
						SpawnBoostFloatingText($"+{addHp} Máu Chợ", EnemyBasePos + new Vector2(-85, -215), new Color(1f, 0.72f, 0.56f, 1f));
						_hud?.ShowEventBanner("Chợ Địch gia cố +500 Máu Chợ!", new Color(1f, 0.78f, 0.66f, 1f), 2.0f);
					}
					SyncBaseWorldHpBars();
					SyncAllHudState();
				}
				else if (stat == "market_storage")
				{
					int lv = Mathf.Clamp(ReadJsonInt(data, "level", 1), 0, MarketStorageCosts.Length);
					if (fromAllyTeam)
					{
						_marketStorageLevel = Mathf.Max(_marketStorageLevel, lv);
						var allyCfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
						_allyDefenseAmmo = GetEffectiveAmmoCapacity(allyCfg, isAlly: true);
						_allyDefenseReloadTimer = 0f;
						_hud?.ShowEventBanner($"Đồng đội Mở Rộng Kho Lv.{_marketStorageLevel}!", new Color(1f, 0.94f, 0.54f, 1f), 2.0f);
						SyncAllHudState();
					}
					else
					{
						_enemyMarketStorageLevel = Mathf.Max(_enemyMarketStorageLevel, lv);
						var enemyCfg = MarketDefenseCatalog.GetConfig(_enemyDefenseBranch, _enemyDefenseTier);
						_enemyDefenseAmmo = GetEffectiveAmmoCapacity(enemyCfg, isAlly: false);
						_enemyDefenseReloadTimer = 0f;
					}
				}
				else if (stat == "craft")
				{
					int lv = Mathf.Clamp(ReadJsonInt(data, "level", 1), 0, CraftCosts.Length);
					if (fromAllyTeam)
					{
						_craftLevel = Mathf.Max(_craftLevel, lv);
						UpdateEconomyModifiers();
						int newAllyLv = 1 + _craftLevel;
						for (int i = 0; i < _allyUnits.Count; i++)
						{
							var u = _allyUnits[i];
							if (IsInstanceValid(u) && !u.IsDead) u.UpgradeLevelInMatch(newAllyLv);
						}
						_hud?.ShowEventBanner($"Đồng đội nâng Tay Nghề Quân Lv.{_craftLevel}!", new Color(1f, 0.90f, 0.52f, 1f), 2.0f);
						SyncAllHudState();
					}
					else
					{
						_enemyCraftLevel = Mathf.Max(_enemyCraftLevel, lv);
						int newEnemyLv = 1 + _enemyCraftLevel;
						for (int i = 0; i < _enemyUnits.Count; i++)
						{
							var u = _enemyUnits[i];
							if (IsInstanceValid(u) && !u.IsDead) u.UpgradeLevelInMatch(newEnemyLv);
						}
					}
				}
				else if (stat == "garden")
				{
					int lv = Mathf.Clamp(ReadJsonInt(data, "level", 1), 0, GardenCosts.Length);
					if (fromAllyTeam && lv > _gardenLevel)
					{
						_gardenLevel = lv;
						UpdateEconomyModifiers();
						_hud?.ShowEventBanner($"Đồng đội nâng Vườn Củ Cải Lv.{_gardenLevel}!", new Color(0.68f, 1f, 0.64f, 1f), 2.0f);
						SyncAllHudState();
					}
				}
				else if (stat == "cash_booth")
				{
					int lv = Mathf.Clamp(ReadJsonInt(data, "level", 1), 0, CashBoothCosts.Length);
					if (fromAllyTeam && lv > _cashBoothLevel)
					{
						_cashBoothLevel = lv;
						_hud?.ShowEventBanner($"Đồng đội nâng Quầy Tiền Lẻ Lv.{_cashBoothLevel}!", new Color(1f, 0.92f, 0.46f, 1f), 2.0f);
						SyncAllHudState();
					}
				}
				break;
			}

			case "quick_repair":
			{
				int heal = Mathf.Clamp(ReadJsonInt(data, "heal", QuickRepairHealAmount), 1, 800);
				if (fromAllyTeam)
				{
					_quickRepairCooldown = QuickRepairCooldownSeconds;
					_allyHp = Mathf.Min(_allyMaxHp, _allyHp + heal);
					SpawnBoostFloatingText($"+{heal} Máu Chợ", AllyBasePos + new Vector2(85, -215), new Color(0.46f, 1f, 0.68f, 1f));
					_hud?.ShowEventBanner($"Đồng đội vừa Sửa Chợ Nhanh (+{heal} Máu)!", new Color(0.56f, 1f, 0.72f, 1f), 2.0f);
				}
				else
				{
					_enemyHp = Mathf.Min(_enemyMaxHp, _enemyHp + heal);
					SpawnBoostFloatingText($"+{heal} Máu Chợ", EnemyBasePos + new Vector2(-85, -215), new Color(1f, 0.76f, 0.56f, 1f));
					_hud?.ShowEventBanner($"Chợ Địch vừa Sửa Chợ Nhanh (+{heal} Máu)!", new Color(1f, 0.78f, 0.66f, 1f), 2.0f);
				}
				SyncBaseWorldHpBars();
				SyncAllHudState();
				break;
			}

			case "defense_branch":
			{
				int branchInt = ReadJsonInt(data, "branch", 0);
				int tier = Mathf.Clamp(ReadJsonInt(data, "tier", 1), 0, 3);
				int marketLv = Mathf.Clamp(ReadJsonInt(data, "marketLevel", 2), 1, 3);
				int addHp = Mathf.Clamp(ReadJsonInt(data, "addHp", 0), 0, 1000);
				var branchId = Enum.IsDefined(typeof(MarketDefenseBranchId), branchInt)
					? (MarketDefenseBranchId)branchInt
					: MarketDefenseBranchId.TomatoBase;

				if (fromAllyTeam)
				{
					_allyDefenseBranch = branchId;
					_allyDefenseTier = Mathf.Max(_allyDefenseTier, tier);
					_marketLevel = Mathf.Max(_marketLevel, marketLv);
					if (addHp > 0)
					{
						_allyMaxHp += addHp;
						_allyHp = Mathf.Min(_allyMaxHp, _allyHp + addHp);
					}
					var allyCfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
					_allyDefenseAmmo = GetEffectiveAmmoCapacity(allyCfg, isAlly: true);
					_allyDefenseReloadTimer = 0f;
					SyncMarketDefendersVisuals();
					SyncBaseWorldHpBars();
					SyncAllHudState();
					_hud?.ShowEventBanner($"Đồng đội nâng Chợ · {allyCfg.BranchName} Bậc {_allyDefenseTier}!", new Color(0.64f, 0.96f, 1f, 1f), 2.3f);
				}
				else
				{
					_enemyDefenseBranch = branchId;
					_enemyDefenseTier = tier;
					_enemyMarketLevel = Mathf.Max(_enemyMarketLevel, marketLv);
					if (addHp > 0)
					{
						_enemyMaxHp += addHp;
						_enemyHp = Mathf.Min(_enemyMaxHp, _enemyHp + addHp);
					}
					var enemyCfg = MarketDefenseCatalog.GetConfig(_enemyDefenseBranch, _enemyDefenseTier);
					_enemyDefenseAmmo = GetEffectiveAmmoCapacity(enemyCfg, isAlly: false);
					_enemyDefenseReloadTimer = 0f;
					SyncMarketDefendersVisuals();
					SyncBaseWorldHpBars();
					_hud?.ShowEventBanner($"Chợ Địch nâng cấp · {enemyCfg.BranchName} Bậc {_enemyDefenseTier}!", new Color(1f, 0.78f, 0.66f, 1f), 2.3f);
				}
				break;
			}

			case "defense_burst":
			{
				if (fromAllyTeam)
				{
					var allyCfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
					_allyDefenseAmmo = GetEffectiveAmmoCapacity(allyCfg, isAlly: true);
					_allyDefenseReloadTimer = 0f;
					_defenseBurstCooldown = MarketDefenseCatalog.BurstSkillCooldown;
					_allyBurstRemaining = MarketDefenseCatalog.BurstSkillDuration;
					_allyBurstVolleyCd = 0f;
					FireMarketBurstVolley(allyCfg, isAlly: true);
					_hud?.ShowEventBanner($"Đồng đội Xả Kho: {allyCfg.BurstSkillTitle}!", new Color(1f, 0.90f, 0.44f, 1f), 2.3f);
					SyncAllHudState();
				}
				else
				{
					var enemyCfg = MarketDefenseCatalog.GetConfig(_enemyDefenseBranch, _enemyDefenseTier);
					_enemyDefenseAmmo = GetEffectiveAmmoCapacity(enemyCfg, isAlly: false);
					_enemyDefenseReloadTimer = 0f;
					_enemyBurstRemaining = MarketDefenseCatalog.BurstSkillDuration;
					_enemyBurstVolleyCd = 0f;
					FireMarketBurstVolley(enemyCfg, isAlly: false);
					_hud?.ShowEventBanner($"Chợ Địch Xả Kho: {enemyCfg.BurstSkillTitle}!", new Color(1f, 0.68f, 0.52f, 1f), 2.3f);
				}
				break;
			}

			case "use_item":
			{
				string itemId = ReadJsonString(data, "itemId");
				var targetUnits = fromAllyTeam ? _allyUnits : _enemyUnits;
				if (itemId == "item_tra_da")
				{
					for (int i = 0; i < targetUnits.Count; i++)
					{
						if (IsInstanceValid(targetUnits[i]) && !targetUnits[i].IsDead)
						{
							int h = targetUnits[i].HealPercent(0.40f);
							if (h > 0) SpawnFloatingText($"+{h}", targetUnits[i].GlobalPosition + new Vector2(0, -110), new Color(0.46f, 1f, 0.68f, 1f));
						}
					}
					if (fromAllyTeam)
					{
						_hud?.ShowEventBanner("Đồng đội dùng Trà Đá hồi sức đội hình!", new Color(0.64f, 1f, 0.90f, 1f), 2.0f);
					}
					else
					{
						_hud?.ShowEventBanner("Đối thủ dùng Trà Đá hồi sức đội hình!", new Color(1f, 0.80f, 0.64f, 1f), 2.0f);
					}
				}
				else if (fromAllyTeam && !string.IsNullOrEmpty(itemId))
				{
					if (itemId == "item_boost_ccd") _buffRedBoostTimer = Mathf.Max(_buffRedBoostTimer, 12f);
					else if (itemId == "item_boost_cct") _buffWhiteBoostTimer = Mathf.Max(_buffWhiteBoostTimer, 12f);
					else if (itemId == "item_boost_spawn") _buffSpawnCdTimer = Mathf.Max(_buffSpawnCdTimer, 15f);
					else if (itemId == "item_gio_hang") _buffMoveSpeedTimer = Mathf.Max(_buffMoveSpeedTimer, 15f);
					else if (itemId == "item_nuoc_mia") _buffDamageTimer = Mathf.Max(_buffDamageTimer, 20f);
					else if (itemId == "item_giap_noi") _buffShieldTimer = Mathf.Max(_buffShieldTimer, 15f);
					UpdateEconomyModifiers();
					SyncAllHudState();

					var meta = GameCatalog.FindConsumable(itemId);
					if (meta != null)
					{
						_hud?.ShowEventBanner($"Đồng đội kích hoạt {meta.Name}!", new Color(0.64f, 1f, 0.82f, 1f), 1.9f);
					}
				}
				else if (!fromAllyTeam && !string.IsNullOrEmpty(itemId))
				{
					if (itemId == "item_gio_hang") _enemyBuffMoveSpeedTimer = 15f;
					else if (itemId == "item_nuoc_mia") _enemyBuffDamageTimer = 20f;
					else if (itemId == "item_giap_noi") _enemyBuffShieldTimer = 15f;

					var meta = GameCatalog.FindConsumable(itemId);
					if (meta != null)
					{
						_hud?.ShowEventBanner($"Đối thủ kích hoạt {meta.Name}!", new Color(1f, 0.82f, 0.64f, 1f), 1.8f);
					}
				}
				if (Is2v2Mode && fromAllyTeam) ShowTeamSupport();
				break;
			}
		}
	}

	private void OnRealtimeHostChanged(string hostPlayerId, int hostTeam)
	{
		if (!IsOnlinePvp || _matchEnded) return;
		if (IsPvpHost)
		{
			// Đảm bảo bộ đếm netId tiếp nối cao hơn mọi đơn vị đang sống trên sân rồi phát ngay state_sync
			int maxExisting = _nextNetUnitId;
			for (int i = 0; i < _allyUnits.Count; i++)
			{
				if (IsInstanceValid(_allyUnits[i]) && _allyUnits[i].NetUnitId > maxExisting)
					maxExisting = _allyUnits[i].NetUnitId;
			}
			for (int i = 0; i < _enemyUnits.Count; i++)
			{
				if (IsInstanceValid(_enemyUnits[i]) && _enemyUnits[i].NetUnitId > maxExisting)
					maxExisting = _enemyUnits[i].NetUnitId;
			}
			_nextNetUnitId = maxExisting;
			if (Is2v2Mode)
			{
				// Grant human slots a fresh grace period on authority migration.
				foreach (var slot in _playerSlots)
					if (slot.ControlMode == SlotControlMode.Human) slot.LastActivityTime = _pvpElapsedSec;
			}
			SendHostStateSync();
			_hud?.ShowEventBanner("Bạn đã tiếp quản đồng bộ trận đấu!", new Color(0.64f, 0.96f, 1f, 1f), 2.2f);
		}
	}

	private void OnRealtimePlayerForfeited(string playerId, string displayName, int team, string reason)
	{
		if (!IsOnlinePvp || _matchEnded) return;
		if (Is2v2Mode && IsPvpHost && reason == "disconnect")
		{
			int index = SlotFor(playerId);
			if (index >= 0)
			{
				_playerSlots[index].IsDisconnected = true;
				_playerSlots[index].ControlMode = SlotControlMode.AfkBotTakeover;
			}
		}
		bool sameTeam = team == _realtime.ActiveYourTeam;
		string name = string.IsNullOrWhiteSpace(displayName) ? "Người chơi" : displayName;
		if (sameTeam)
		{
			_hud?.ShowEventBanner($"Đồng đội {name} đã rời trận — bạn vẫn có thể tiếp tục chiến đấu!", new Color(1f, 0.80f, 0.42f, 1f), 3.2f);
		}
		else
		{
			_hud?.ShowEventBanner($"Đối thủ {name} đã rời trận!", new Color(0.56f, 0.96f, 0.72f, 1f), 2.6f);
		}
	}

	private void OnRealtimeBattleRejoin(RealtimeBattleRejoinDto rejoin)
	{
		if (!IsOnlinePvp || _matchEnded) return;
		if (rejoin == null || !rejoin.InBattle)
		{
			_hud?.ShowEventBanner("Trận đấu đã kết thúc.", new Color(1f, 0.84f, 0.48f, 1f), 2.2f);
			return;
		}
		BuildRemotePlayerProfileLookup();
		if (rejoin.LastStateSync != null && IsPvpClient && rejoin.LastStateSync.Data.ValueKind == JsonValueKind.Object)
		{
			ApplyHostStateSync(rejoin.LastStateSync.Data);
			SyncAllHudState();
		}
		_hud?.ShowEventBanner("Đã kết nối lại trận đấu!", new Color(0.56f, 1f, 0.72f, 1f), 2.2f);
	}

	private void OnRealtimePlayerDisconnected(string playerId, int graceSeconds)
	{
		if (!IsOnlinePvp || _matchEnded) return;
		_hud?.ShowEventBanner($"Một người chơi mất kết nối — chờ tối đa {graceSeconds}s...", new Color(1f, 0.84f, 0.44f, 1f), 3.0f);
	}

	private void OnRealtimePlayerReconnected(string playerId)
	{
		if (!IsOnlinePvp || _matchEnded) return;
		if (Is2v2Mode) MarkInput(SlotFor(playerId));
		_hud?.ShowEventBanner("Người chơi đã kết nối lại trận đấu!", new Color(0.56f, 1f, 0.72f, 1f), 2.2f);
	}

	private void OnRealtimeBattleEnded(RealtimeBattleEndedDto ended)
	{
		if (ended == null) return;

		bool isDraw = string.Equals(ended.Result, "draw", StringComparison.OrdinalIgnoreCase);
		bool victory = string.Equals(ended.Result, "win", StringComparison.OrdinalIgnoreCase);

		if (!_matchEnded)
		{
			_matchEnded = true;
			_pausedByBranchPicker = false;
			if (_economy != null) _economy.IsPaused = true;
			_hud?.HideDefenseBranchPicker();
		}

		if (isDraw)
		{
			_hud?.ShowEventBanner("Trận đấu kết thúc Hòa!", new Color(1f, 0.94f, 0.56f, 1f), 3.0f);
		}

		var finishDto = ended.ToFinishMatchResultDto();
		PlayMatchType endedPlayType = Enum.TryParse<PlayMatchType>(ended.PlayType, ignoreCase: true, out var parsedType)
			? parsedType
			: (_realtime?.ActivePlayType ?? _data?.SelectedPlayType ?? PlayMatchType.Normal);
		PlayerDataManager.GetExpectedMatchRewards(
			endedPlayType,
			ended.Result,
			out int fallbackC,
			out int fallbackR,
			out int fallbackE,
			out int fallbackRp);
		int elapsedSec = Mathf.Max(1, Mathf.RoundToInt(_isUnlimitedMatchTime ? _matchElapsedSeconds : (_matchDurationTotal - _matchTimeRemaining)));
		_data?.ClearPreConsumedOnlineMatchItems();
		int cDelta = finishDto.Rewards?.CoinsDelta ?? fallbackC;
		int rDelta = finishDto.Rewards?.RauDelta ?? fallbackR;
		int eDelta = finishDto.Rewards?.ExpDelta ?? fallbackE;
		int rpDelta = finishDto.Rewards?.RpDelta ?? fallbackRp;
		BuildAndStoreMatchSummary(
			victory,
			elapsedSec,
			cDelta,
			rDelta,
			eDelta,
			rpDelta,
			matchId: ended.MatchId ?? _realtime?.ActiveMatchId ?? string.Empty,
			playType: endedPlayType);

		_data?.ApplyServerMatchFinished(finishDto);
		_hud?.ShowMatchResult(victory, isDraw);
		_realtime?.ClearBattleState();
	}

	private static int ReadJsonInt(JsonElement obj, string prop, int fallback = 0)
	{
		if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v))
			return v;
		return fallback;
	}

	private static long ReadJsonLong(JsonElement obj, string prop, long fallback = 0)
	{
		if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out long v))
			return v;
		return fallback;
	}

	private static bool HasJsonProp(JsonElement obj, string prop) =>
		obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out _);

	private static float ReadJsonFloat(JsonElement obj, string prop, float fallback = 0f)
	{
		if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetSingle(out float v))
			return v;
		return fallback;
	}

	private static string ReadJsonString(JsonElement obj, string prop, string fallback = "")
	{
		if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String)
			return el.GetString() ?? fallback;
		return fallback;
	}

	private void SyncBaseWorldHpBars()
	{
		var allyCfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
		var enemyCfg = MarketDefenseCatalog.GetConfig(_enemyDefenseBranch, _enemyDefenseTier);
		if (_allyWorldHpBar != null) { _allyWorldHpBar.MaxValue = _allyMaxHp; _allyWorldHpBar.Value = _allyHp; }
		if (_allyWorldLvLabel != null)
		{
			_allyWorldLvLabel.Text = _allyDefenseTier > 0
				? $"Chợ Ta · Lv{_marketLevel} ({allyCfg.BranchName})"
				: $"Chợ Ta · Lv{_marketLevel}";
		}
		if (_enemyWorldHpBar != null) { _enemyWorldHpBar.MaxValue = _enemyMaxHp; _enemyWorldHpBar.Value = _enemyHp; }
		if (_enemyWorldLvLabel != null)
		{
			_enemyWorldLvLabel.Text = _enemyDefenseTier > 0
				? $"Chợ Địch · Lv{_enemyMarketLevel} ({enemyCfg.BranchName})"
				: $"Chợ Địch · Lv{_enemyMarketLevel}";
		}
	}

	private void SyncAllHudState()
	{
		if (_hud == null || _economy == null) return;

		if (Is2v2Mode)
		{
			int mate = LocalSlotIndex ^ 1;
			var slot = _playerSlots[mate];
			TeammateStatusChanged?.Invoke(SlotName(mate), ActiveCount(mate), slot.MaxUnits,
				slot.ControlMode == SlotControlMode.AfkBotTakeover, slot.Avatar);
		}
		_hud.UpdateMatchHeader(
			_allyHp, _allyMaxHp, _marketLevel,
			_enemyHp, _enemyMaxHp, _enemyMarketLevel,
			_isUnlimitedMatchTime ? -1f : _matchTimeRemaining, !_isUnlimitedMatchTime && _matchTimeRemaining <= 90f, _midFlagOwner);

		OnRadishesChanged(_economy.RedRadish, _economy.WhiteRadish, _economy.RedProgress, _economy.WhiteProgress);
		SyncLooterActiveCapHud();
		SyncUpgradeHud();
		SyncItemHud();
		SyncBuffsHud();
		SyncMinimapHud();
	}

	private void SyncUpgradeHud()
	{
		if (_hud == null || _economy == null) return;
		int gold = _economy.MatchGold;
		int gCost = _gardenLevel < GardenCosts.Length ? GardenCosts[_gardenLevel] : 0;
		int mCost = MarketDefenseCatalog.GetNextUpgradeCost(_allyDefenseBranch, _allyDefenseTier);
		int hpCost = _marketHpLevel < MarketHpCosts.Length ? MarketHpCosts[_marketHpLevel] : 0;
		int stCost = _marketStorageLevel < MarketStorageCosts.Length ? MarketStorageCosts[_marketStorageLevel] : 0;
		int cCost = _craftLevel < CraftCosts.Length ? CraftCosts[_craftLevel] : 0;
		int cashCost = _cashBoothLevel < CashBoothCosts.Length ? CashBoothCosts[_cashBoothLevel] : 0;

		var curDef = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
		int maxDefTier = _allyDefenseTier <= 0 ? 4 : MarketDefenseCatalog.GetMaxTier(_allyDefenseBranch);
		string marketTitle = _allyDefenseTier <= 0 ? "Chiêu Thủ Chợ" : curDef.BranchName;
		string marketEffect;
		if (_allyDefenseTier <= 0)
		{
			marketEffect = "Chọn nhánh thực phẩm & mở 2 Thủ Chợ";
		}
		else if (_allyDefenseTier < maxDefTier)
		{
			var nextDef = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier + 1);
			marketEffect = nextDef.ShortEffect;
		}
		else
		{
			marketEffect = curDef.ShortEffect;
		}

		// Chia gọn thành 2 Tab trong bảng Nâng cấp (mô tả ngắn gọn cân đối giữa thẻ, dùng icon_upgrade_storage.png cho Kho):
		var views = new List<BattleUpgradeView>
		{
			// --- TAB 0: NHÀ CHỢ ---
			new()
			{
				Id = "market", TabGroup = 0, Title = marketTitle,
				EffectText = _allyDefenseTier <= 0 ? "Chọn nhánh & mở 2 Thủ Chợ" : marketEffect,
				IconPath = _allyDefenseTier <= 0 ? "res://assets/sprites/icons/battle/icon_food_tomato.png" : curDef.IconPath,
				Level = _allyDefenseTier, MaxLevel = maxDefTier,
				GoldCost = mCost, CanAfford = mCost > 0 && gold >= mCost
			},
			new()
			{
				Id = "market_hp", TabGroup = 0, Title = "Gia Cố Máu Chợ",
				EffectText = "+500 Máu tối đa & hồi ngay",
				IconPath = "res://assets/sprites/icons/battle/icon_upgrade_market.png",
				Level = _marketHpLevel, MaxLevel = MarketHpCosts.Length,
				GoldCost = hpCost, CanAfford = hpCost > 0 && gold >= hpCost
			},
			new()
			{
				Id = "market_storage", TabGroup = 0, Title = "Mở Rộng Kho",
				EffectText = "+2 kho, nạp nhanh & +10% Tiền",
				IconPath = "res://assets/sprites/icons/battle/icon_upgrade_storage.png",
				Level = _marketStorageLevel, MaxLevel = MarketStorageCosts.Length,
				GoldCost = stCost, CanAfford = stCost > 0 && gold >= stCost
			},
			new()
			{
				Id = "sale", TabGroup = 0, Title = curDef.BurstSkillTitle,
				EffectText = curDef.BurstSkillDesc,
				IconPath = _allyDefenseTier <= 0 ? "res://assets/sprites/icons/battle/icon_upgrade_sale.png" : curDef.IconPath,
				IsActiveSkill = true, GoldCost = MarketDefenseCatalog.BurstSkillCost,
				CooldownRemaining = _allyBurstRemaining > 0.05f ? _allyBurstRemaining : _defenseBurstCooldown,
				CanAfford = _allyBurstRemaining <= 0.05f && gold >= MarketDefenseCatalog.BurstSkillCost
			},

			// --- TAB 1: QUÂN & VƯỜN ---
			new()
			{
				Id = "garden", TabGroup = 1, Title = "Vườn Củ Cải",
				EffectText = "+16% tốc sinh & +3 sức chứa",
				IconPath = "res://assets/sprites/icons/battle/icon_upgrade_garden.png",
				Level = _gardenLevel, MaxLevel = GardenCosts.Length,
				GoldCost = gCost, CanAfford = gCost > 0 && gold >= gCost
			},
			new()
			{
				Id = "craft", TabGroup = 1, Title = "Tay Nghề Quân",
				EffectText = "Lính +1 Cấp · +12% Công/Máu",
				IconPath = "res://assets/sprites/icons/battle/icon_upgrade_craft.png",
				Level = _craftLevel, MaxLevel = CraftCosts.Length,
				GoldCost = cCost, CanAfford = cCost > 0 && gold >= cCost
			},
			new()
			{
				Id = "cash_booth", TabGroup = 1, Title = "Quầy Tiền Lẻ",
				EffectText = "+15% Tiền hạ địch & thu 4s",
				IconPath = "res://assets/sprites/icons/battle/icon_cash_tien_le.png",
				Level = _cashBoothLevel, MaxLevel = CashBoothCosts.Length,
				GoldCost = cashCost, CanAfford = cashCost > 0 && gold >= cashCost
			},
			new()
			{
				Id = "repair", TabGroup = 1, Title = "Sửa Chợ Nhanh",
				EffectText = _allyHp >= _allyMaxHp ? "Máu Chợ đang đầy" : $"Hồi ngay +{QuickRepairHealAmount} Máu",
				IconPath = "res://assets/sprites/icons/ruong_vang_cho.png",
				IsActiveSkill = true, GoldCost = QuickRepairCost,
				CooldownRemaining = _quickRepairCooldown,
				CanAfford = _allyHp < _allyMaxHp && _quickRepairCooldown <= 0.05f && gold >= QuickRepairCost
			}
		};

		_hud.UpdateMatchGoldAndUpgrades(gold, views);
	}

	private void SyncItemHud()
	{
		if (_hud == null) return;
		var views = new List<BattleItemView>(3);
		bool allowConsumables = _data == null || _data.SelectedPlayType != PlayMatchType.Custom || _data.CustomAllowConsumables;

		for (int i = 0; i < _equippedItems.Length; i++)
		{
			var slot = _equippedItems[i];
			if (slot == null || slot.Meta == null)
			{
				views.Add(new BattleItemView { SlotIndex = i });
				continue;
			}

			views.Add(new BattleItemView
			{
				SlotIndex = i,
				ItemId = slot.ItemId,
				ShortName = ShortenItemName(slot.Meta.Name),
				IconPath = slot.Meta.IconPath,
				IconTint = slot.Meta.IconTint,
				InventoryQty = GetEffectiveItemInventoryQty(slot.ItemId),
				UsesLeft = slot.UsesLeft,
				MaxUses = MaxUsesPerItemPerMatch,
				ActiveRemaining = slot.ActiveRemaining,
				CooldownRemaining = _sharedItemCooldown,
				Enabled = allowConsumables && !_matchEnded
			});
		}

		_hud.UpdateItemSlots(views);
	}

	private void SyncBuffsHud()
	{
		if (_hud == null) return;
		var buffs = new List<BattleBuffView>();
		if (_allyBurstRemaining > 0.05f)
		{
			var cfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
			buffs.Add(new BattleBuffView { Label = cfg.BurstSkillTitle, RemainingSeconds = _allyBurstRemaining, Accent = cfg.SplatColor.Lightened(0.25f) });
		}
		if (_buffRedBoostTimer > 0.05f) buffs.Add(new BattleBuffView { Label = "Củ cải Đỏ +60%", RemainingSeconds = _buffRedBoostTimer, Accent = new Color(1f, 0.56f, 0.48f, 1f) });
		if (_buffWhiteBoostTimer > 0.05f) buffs.Add(new BattleBuffView { Label = "Củ cải Trắng +60%", RemainingSeconds = _buffWhiteBoostTimer, Accent = new Color(0.62f, 0.94f, 1f, 1f) });
		if (_buffSpawnCdTimer > 0.05f) buffs.Add(new BattleBuffView { Label = "Giảm hồi quân", RemainingSeconds = _buffSpawnCdTimer, Accent = new Color(0.46f, 0.98f, 0.66f, 1f) });
		if (_buffMoveSpeedTimer > 0.05f) buffs.Add(new BattleBuffView { Label = "Tốc chạy +25%", RemainingSeconds = _buffMoveSpeedTimer, Accent = new Color(1f, 0.92f, 0.48f, 1f) });
		if (_buffDamageTimer > 0.05f) buffs.Add(new BattleBuffView { Label = "Công +20%", RemainingSeconds = _buffDamageTimer, Accent = new Color(1f, 0.78f, 0.34f, 1f) });
		if (_buffShieldTimer > 0.05f) buffs.Add(new BattleBuffView { Label = "Khiên -25%", RemainingSeconds = _buffShieldTimer, Accent = new Color(0.60f, 0.88f, 1f, 1f) });
		_hud.UpdateActiveBuffs(buffs);
	}

	private void SyncMinimapHud()
	{
		if (_hud?.Minimap == null || _camera == null) return;

		_allyPosScratch.Clear();
		for (int i = 0; i < _allyUnits.Count; i++)
		{
			if (IsInstanceValid(_allyUnits[i]) && !_allyUnits[i].IsDead) _allyPosScratch.Add(_allyUnits[i].GlobalPosition);
		}
		_enemyPosScratch.Clear();
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			if (IsInstanceValid(_enemyUnits[i]) && !_enemyUnits[i].IsDead && !_enemyUnits[i].IsStealthed) _enemyPosScratch.Add(_enemyUnits[i].GlobalPosition);
		}

		Vector2 viewSize = GetViewport().GetVisibleRect().Size / _camera.Zoom;
		Rect2 camRect = new Rect2(_camera.GlobalPosition - viewSize * 0.5f, viewSize);
		_hud.Minimap.UpdateLiveSnapshot(camRect, _allyPosScratch, _enemyPosScratch, _midFlagOwner);
		SyncOffscreenAlerts(camRect);
	}

	/// <summary>
	/// Cảnh báo rìa màn hình khi người chơi kéo camera xa:
	/// - Ưu tiên cao nhất: Chợ Ta bị địch áp sát/đánh ở ngoài màn hình bên trái -> hiện nút đỏ "Chợ Ta bị đánh!"
	/// - Cảnh báo phụ: Cờ Giữa đang bị địch chiếm ở ngoài màn hình trái/phải -> hiện nút vàng "Cờ Giữa bị chiếm!"
	/// </summary>
	private void SyncOffscreenAlerts(Rect2 camRect)
	{
		if (_hud == null || _matchEnded) return;

		float camLeft = camRect.Position.X;
		float camRight = camRect.End.X;

		int nearbyEnemyCount = 0;
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var e = _enemyUnits[i];
			if (IsInstanceValid(e) && !e.IsDead && !e.IsStealthed && Mathf.Abs(e.GlobalPosition.X - AllyBaseFrontX) <= 440f)
			{
				nearbyEnemyCount++;
			}
		}

		bool allyThreatened = _allyBaseDamagedAlertTimer > 0.05f || nearbyEnemyCount > 0;
		bool allyOffLeft = AllyBaseFrontX < camLeft + 45f;

		bool midUnderEnemyCapture = _midFlagOwner >= 0 && _midFlagCaptureProgress < -0.15f;
		bool midOffLeft = MidFlagPos.X < camLeft + 25f;
		bool midOffRight = MidFlagPos.X > camRight - 25f;

		bool showLeft = false;
		string leftText = "";
		bool leftUrgent = true;
		Vector2 leftTarget = new Vector2(AllyBasePos.X + 260f, AllyBasePos.Y);

		if (allyThreatened && allyOffLeft)
		{
			showLeft = true;
			int hpPct = Mathf.Clamp(Mathf.RoundToInt(_allyHp * 100f / Mathf.Max(1, _allyMaxHp)), 0, 100);
			leftText = nearbyEnemyCount > 0
				? $"Chợ Ta ({hpPct}%) · {nearbyEnemyCount} địch"
				: $"Chợ Ta bị đánh! ({hpPct}%)";
			leftUrgent = true;
			leftTarget = new Vector2(AllyBasePos.X + 260f, AllyBasePos.Y);
		}
		else if (midUnderEnemyCapture && midOffLeft)
		{
			showLeft = true;
			leftText = "Cờ Giữa bị chiếm!";
			leftUrgent = false;
			leftTarget = MidFlagPos;
		}

		bool showRight = midUnderEnemyCapture && midOffRight;
		string rightText = "Cờ Giữa bị chiếm!";

		_hud.UpdateOffscreenAlerts(showLeft, leftText, leftUrgent, leftTarget, showRight, rightText, MidFlagPos);
	}

	private int GetEffectiveItemInventoryQty(string itemId)
	{
		if (_data == null) return 3;
		if (_data.IsMatchItemPreConsumedByServer(itemId))
		{
			return Mathf.Max(1, _data.GetItemQuantity(itemId));
		}
		int realQty = _data.GetItemQuantity(itemId);
		return realQty > 0 ? realQty : 0;
	}

	private static string ShortenItemName(string name) => name switch
	{
		"Tăng tốc CCĐ" => "Tăng tốc Đỏ",
		"Tăng tốc CCT" => "Tăng tốc Trắng",
		"Giảm Spawn" => "Giảm hồi",
		"Trà Đá Hồi Sức" => "Trà Đá",
		"Giỏ Hàng Siêu Tốc" => "Giỏ Hàng",
		"Nước Mía Tăng Lực" => "Nước Mía",
		"Khiên Nắp Vung" => "Khiên Vung",
		"Bùa X2 Doanh Thu" => "Bùa x2",
		"Túi Hạt Giống Quý" => "Hạt Giống",
		_ => name
	};

	private BattleUnit FindNearestTarget(BattleUnit attacker, List<BattleUnit> enemies)
	{
		BattleUnit best = null;
		float bestDist = float.MaxValue;
		bool dualLanes = Is2v2Mode && HasDualLanes;
		for (int i = 0; i < enemies.Count; i++)
		{
			var e = enemies[i];
			if (!IsInstanceValid(e) || !e.IsTargetableByUnit(attacker)) continue;
			float dx;
			if (dualLanes)
			{
				if (!_dualLaneNav.CanUnitsEngage(attacker, e)) continue;
				dx = e.GlobalPosition.DistanceTo(attacker.GlobalPosition);
				// StepUnit only tests X, so enforce the true range here.
				if (dx > attacker.AttackRange) continue;
			}
			else dx = Mathf.Abs(e.GlobalPosition.X - attacker.GlobalPosition.X);
			if (dx < bestDist)
			{
				bestDist = dx;
				best = e;
			}
		}
		return best;
	}

	private static BattleUnit FindClosestUnitToX(List<BattleUnit> units, float refX, float maxRange)
	{
		BattleUnit best = null;
		float bestDist = maxRange;
		for (int i = 0; i < units.Count; i++)
		{
			var u = units[i];
			if (!IsInstanceValid(u) || !u.IsTargetableByMarketDefense) continue;
			float dx = Mathf.Abs(u.GlobalPosition.X - refX);
			// Khi Tý Chuột đã lộ diện & ôm bát tiền chạy trốn, Thủ Chợ ưu tiên tầm ném đuổi rộng thêm +150px
			float effectiveRange = u.IsLooter ? (maxRange + 150f) : maxRange;
			if (dx <= effectiveRange && dx <= bestDist + (u.IsLooter ? 150f : 0f))
			{
				bestDist = Mathf.Min(bestDist, dx);
				best = u;
			}
		}
		return best;
	}

	private static void PruneDeadUnits(List<BattleUnit> list)
	{
		for (int i = list.Count - 1; i >= 0; i--)
		{
			if (!IsInstanceValid(list[i]) || list[i].IsDead) list.RemoveAt(i);
		}
	}

	private void ClearAllUnits()
	{
		for (int i = 0; i < _allyUnits.Count; i++)
		{
			if (IsInstanceValid(_allyUnits[i])) _allyUnits[i].QueueFree();
		}
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			if (IsInstanceValid(_enemyUnits[i])) _enemyUnits[i].QueueFree();
		}
		_allyUnits.Clear();
		_enemyUnits.Clear();
	}

	private void SpawnFloatingText(string text, Vector2 worldPos, Color color)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		var lbl = new Label
		{
			Text = text,
			Position = worldPos + new Vector2((float)GD.RandRange(-16, 16), 0f),
			ZIndex = 20
		};
		if (OrcishFont != null) lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", 20);
		lbl.AddThemeColorOverride("font_color", color);
		lbl.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.02f, 0.92f));
		lbl.AddThemeConstantOverride("outline_size", 4);
		parent.AddChild(lbl);

		var tw = lbl.CreateTween().SetParallel(true);
		tw.TweenProperty(lbl, "position:y", lbl.Position.Y - 46f, 0.65f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(lbl, "modulate:a", 0f, 0.40f).SetDelay(0.28f);
		tw.Chain().TweenCallback(Callable.From(lbl.QueueFree));
	}

	/// <summary>
	/// Hiệu ứng tăng sức mạnh trực tiếp trong màn hình: dùng ICON mũi tên PNG bóng đẹp (icon_arrow_up_boost.png) + chữ viền đậm, KHÔNG nền phía sau.
	/// </summary>
	private void SpawnBoostFloatingText(string text, Vector2 worldPos, Color color)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		var holder = new Node2D
		{
			Position = worldPos,
			ZIndex = 22
		};
		parent.AddChild(holder);

		if (TexArrowUpBoost != null)
		{
			holder.AddChild(new Sprite2D
			{
				Texture = TexArrowUpBoost,
				Position = new Vector2(-14f, 13f),
				Scale = new Vector2(0.24f, 0.24f)
			});
		}

		var lbl = new Label
		{
			Text = text,
			Position = new Vector2(6f, 0f)
		};
		if (OrcishFont != null) lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", 22);
		lbl.AddThemeColorOverride("font_color", color);
		lbl.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.03f, 0.02f, 0.94f));
		lbl.AddThemeConstantOverride("outline_size", 5);
		holder.AddChild(lbl);

		var tw = holder.CreateTween().SetParallel(true);
		tw.TweenProperty(holder, "position:y", holder.Position.Y - 62f, 1.05f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(holder, "modulate:a", 0f, 0.42f).SetDelay(0.62f);
		tw.Chain().TweenCallback(Callable.From(holder.QueueFree));
	}

	private Texture2D LoadFoodTex(string path)
	{
		if (string.IsNullOrEmpty(path)) return null;
		if (_foodTexCache.TryGetValue(path, out var cached)) return cached;
		var loaded = GD.Load<Texture2D>(path);
		_foodTexCache[path] = loaded;
		return loaded;
	}

	private void SpawnParabolicFoodProjectile(
		Vector2 from,
		Vector2 to,
		string iconPath,
		Color trailColor,
		float scaleMult,
		Action onImpact)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null)
		{
			onImpact?.Invoke();
			return;
		}

		Texture2D tex = LoadFoodTex(iconPath);
		var holder = new Node2D
		{
			Position = from,
			ZIndex = 18
		};
		parent.AddChild(holder);

		if (tex != null)
		{
			var spr = new Sprite2D
			{
				Texture = tex,
				Scale = new Vector2(0.21f * scaleMult, 0.21f * scaleMult)
			};
			holder.AddChild(spr);
		}
		else
		{
			holder.AddChild(new ProjectileOrb(trailColor));
		}

		float dist = from.DistanceTo(to);
		float flightDuration = Mathf.Clamp(dist / 780f, 0.30f, 0.56f);
		float arcHeight = Mathf.Clamp(dist * 0.36f, 88f, 185f);
		float spinDir = to.X >= from.X ? 1f : -1f;

		var tw = holder.CreateTween();
		tw.TweenMethod(Callable.From<float>(t =>
		{
			if (!IsInstanceValid(holder)) return;
			Vector2 linear = from.Lerp(to, t);
			float lift = 4f * arcHeight * t * (1f - t);
			holder.Position = new Vector2(linear.X, linear.Y - lift);
			holder.Rotation = t * Mathf.Tau * 1.35f * spinDir;
		}), 0f, 1f, flightDuration);

		tw.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(holder)) holder.QueueFree();
			onImpact?.Invoke();
		}));
	}

	private void SpawnFoodImpactVfx(Vector2 worldPos, MarketDefenseBranchId branch, Color color, float radius)
	{
		AudioManager.Instance?.PlaySfx(branch switch
		{
			MarketDefenseBranchId.IceFreeze => "ice",
			MarketDefenseBranchId.DurianBurst => "burst",
			_ => "splat"
		}, -13f, 0.09f);
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		bool lingeringPuddle = branch == MarketDefenseBranchId.ShrimpPasteWeaken;
		float life = lingeringPuddle ? 2.4f : 0.48f;
		// Vũng Mắm Tôm đặt sát mặt đường dưới chân tiểu thương (impactPos đang ở ngực -26 -> +118 = +92 sát đế giày +96)
		Vector2 vfxPos = lingeringPuddle ? (worldPos + new Vector2(0f, 118f)) : worldPos;
		var vfx = new FoodImpactVfx(branch, color, radius)
		{
			Position = vfxPos,
			ZIndex = lingeringPuddle ? 2 : 17
		};
		parent.AddChild(vfx);

		var tw = vfx.CreateTween();
		tw.TweenMethod(Callable.From<float>(p =>
		{
			if (IsInstanceValid(vfx)) vfx.SetProgress(p);
		}), 0f, 1f, life);
		tw.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(vfx)) vfx.QueueFree();
		}));
	}

	private void SpawnUnitRangedProjectile(BattleUnit attacker, Vector2 to, Color fallbackColor)
	{
		AudioManager.Instance?.PlaySfx("throw", -15f, 0.07f);
		float dir = attacker != null && attacker.IsAlly ? 1f : -1f;
		Vector2 from = attacker != null
			? attacker.GlobalPosition + new Vector2(dir * 32f, -38f)
			: to;

		// Bé Ba Bán Hoa (Id == 2) chọi bó hoa thật bay vòng cung + tung cánh hoa khi va chạm!
		if (attacker != null && attacker.CharacterId == 2 && TexFlowerBouquet != null)
		{
			SpawnFlowerBouquetThrow(from, to, dir);
			return;
		}

		// Ông Chín Bán Kem (Id == 5 / Khống chế) ném que kem lạnh bay xoáy + bung mảnh băng khi trúng!
		if (attacker != null && attacker.IsCryoController && TexIcePopsicle != null)
		{
			SpawnIcePopsicleThrow(from, to, dir);
			return;
		}

		SpawnProjectileVisual(from, to, fallbackColor);
	}

	private void TriggerAssassinKillRush(BattleUnit assassin)
	{
		if (assassin == null || !IsInstanceValid(assassin) || assassin.IsDead) return;
		assassin.TriggerKillRush(
			AssassinUnitConfig.KillRushDurationSeconds,
			AssassinUnitConfig.KillRushMoveSpeedBonusPct,
			AssassinUnitConfig.KillRushAttackSpeedBonusPct);
		SpawnFloatingText("Vào số 3!", assassin.GlobalPosition + new Vector2(0, -148), new Color(1.0f, 0.72f, 0.24f, 1f));
		SpawnSpeedRushBurst(assassin.GlobalPosition + new Vector2(0, -18f));
	}

	private void SpawnSpeedRushBurst(Vector2 worldPos)
	{
		AudioManager.Instance?.PlaySfx("boost", -15f, 0.07f);
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var burst = new SpeedRushBurstVfx
		{
			Position = worldPos,
			ZIndex = 18
		};
		parent.AddChild(burst);
	}

	private sealed partial class SpeedRushBurstVfx : Node2D
	{
		private struct Spark
		{
			public Vector2 Vel;
			public float Angle;
			public float Size;
			public Color Fill;
		}

		private static readonly Color[] Palette =
		{
			new(1.00f, 0.56f, 0.16f, 1f), // Cam lửa shipper
			new(1.00f, 0.86f, 0.28f, 1f), // Vàng tia sét
			new(1.00f, 0.96f, 0.82f, 1f)  // Trắng sáng tốc độ
		};

		private readonly Spark[] _sparks = new Spark[8];
		private readonly Vector2[] _pts = new Vector2[4];
		private float _elapsed = 0f;
		private const float Duration = 0.36f;

		public override void _Ready()
		{
			for (int i = 0; i < _sparks.Length; i++)
			{
				float a = (Mathf.Tau * i / _sparks.Length) + (float)GD.RandRange(-0.20, 0.20);
				float spd = (float)GD.RandRange(95.0, 175.0);
				_sparks[i] = new Spark
				{
					Vel = new Vector2(Mathf.Cos(a) * spd, Mathf.Sin(a) * spd * 0.65f - 20f),
					Angle = a,
					Size = (float)GD.RandRange(6.0, 10.5),
					Fill = Palette[i % Palette.Length]
				};
			}
		}

		public override void _Process(double delta)
		{
			_elapsed += (float)delta;
			if (_elapsed >= Duration)
			{
				QueueFree();
				return;
			}
			QueueRedraw();
		}

		public override void _Draw()
		{
			float t = Mathf.Clamp(_elapsed / Duration, 0f, 1f);
			float alpha = 1f - t;
			for (int i = 0; i < _sparks.Length; i++)
			{
				Spark p = _sparks[i];
				Vector2 pos = p.Vel * _elapsed * (1f - 0.32f * t);
				float s = p.Size * (1f - 0.35f * t);
				Vector2 fwd = new Vector2(Mathf.Cos(p.Angle), Mathf.Sin(p.Angle));
				Vector2 side = new Vector2(-fwd.Y, fwd.X);
				_pts[0] = pos + fwd * (s * 1.9f);
				_pts[1] = pos + side * (s * 0.42f);
				_pts[2] = pos - fwd * (s * 1.1f);
				_pts[3] = pos - side * (s * 0.42f);
				DrawColoredPolygon(_pts, new Color(p.Fill.R, p.Fill.G, p.Fill.B, alpha));
			}
		}
	}

	private void CheckAndNotifyTankTrayGuard(BattleUnit unit)
	{
		if (unit == null || !IsInstanceValid(unit) || unit.IsDead) return;
		if (!unit.ConsumeTrayGuardJustTriggered()) return;
		SpawnFloatingText("Chắn mâm!", unit.GlobalPosition + new Vector2(0, -150), new Color(0.76f, 0.94f, 1.0f, 1f));
		SpawnTrayShieldBurst(unit.GlobalPosition + new Vector2(0, -14f));
	}

	private void TriggerTankHeavyFishSlap(BattleUnit tank, BattleUnit target)
	{
		if (tank == null || target == null || !IsInstanceValid(tank) || !IsInstanceValid(target) || target.IsDead) return;
		float pushDir = tank.IsAlly ? 1f : -1f;
		target.ApplyKnockback(pushDir * TankUnitConfig.HeavySlapKnockbackX, AllyBaseFrontX + 60f, EnemyBaseFrontX - 60f);
		SpawnWaterSplashBurst(target.GlobalPosition + new Vector2(-pushDir * 14f, -18f), pushDir);
		SpawnFloatingText("Vả cá!", target.GlobalPosition + new Vector2(0, -148), new Color(0.56f, 0.90f, 1.0f, 1f));
	}

	private void SpawnTrayShieldBurst(Vector2 worldPos)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var burst = new TrayShieldBurstVfx
		{
			Position = worldPos,
			ZIndex = 18
		};
		parent.AddChild(burst);
	}

	private void SpawnWaterSplashBurst(Vector2 worldPos, float pushDir)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var burst = new WaterSplashBurstVfx(pushDir)
		{
			Position = worldPos,
			ZIndex = 18
		};
		parent.AddChild(burst);
	}

	private sealed partial class TrayShieldBurstVfx : Node2D
	{
		private float _elapsed = 0f;
		private const float Duration = 0.42f;

		public override void _Process(double delta)
		{
			_elapsed += (float)delta;
			if (_elapsed >= Duration)
			{
				QueueFree();
				return;
			}
			QueueRedraw();
		}

		public override void _Draw()
		{
			float t = Mathf.Clamp(_elapsed / Duration, 0f, 1f);
			float ease = 1f - (1f - t) * (1f - t);
			float alpha = 1f - t;
			float radius = Mathf.Lerp(20f, 76f, ease);
			DrawArc(Vector2.Zero, radius, 0f, Mathf.Tau, 28, new Color(0.76f, 0.94f, 1.0f, alpha * 0.85f), Mathf.Lerp(6f, 1.8f, t));
			DrawArc(Vector2.Zero, radius * 0.72f, 0f, Mathf.Tau, 22, new Color(0.96f, 0.99f, 1.0f, alpha * 0.60f), 2.5f);
		}
	}

	private sealed partial class WaterSplashBurstVfx : Node2D
	{
		private struct Droplet
		{
			public Vector2 Vel;
			public float Angle;
			public float Size;
			public Color Fill;
		}

		private static readonly Color[] Palette =
		{
			new(0.42f, 0.84f, 1.00f, 1f), // Xanh nước biển tươi
			new(0.72f, 0.94f, 1.00f, 1f), // Bọt nước sáng
			new(0.94f, 0.99f, 1.00f, 1f)  // Bọt trắng văng
		};

		private readonly float _pushDir;
		private readonly Droplet[] _drops = new Droplet[9];
		private readonly Vector2[] _pts = new Vector2[4];
		private float _elapsed = 0f;
		private const float Duration = 0.36f;

		public WaterSplashBurstVfx(float pushDir = 1f)
		{
			_pushDir = pushDir >= 0f ? 1f : -1f;
		}

		public override void _Ready()
		{
			for (int i = 0; i < _drops.Length; i++)
			{
				float spread = (float)GD.RandRange(-1.15, 1.15);
				float a = (_pushDir > 0f ? 0f : Mathf.Pi) + spread;
				float spd = (float)GD.RandRange(95.0, 195.0);
				_drops[i] = new Droplet
				{
					Vel = new Vector2(Mathf.Cos(a) * spd, Mathf.Sin(a) * spd - 48f),
					Angle = a,
					Size = (float)GD.RandRange(4.8, 8.8),
					Fill = Palette[i % Palette.Length]
				};
			}
		}

		public override void _Process(double delta)
		{
			_elapsed += (float)delta;
			if (_elapsed >= Duration)
			{
				QueueFree();
				return;
			}
			QueueRedraw();
		}

		public override void _Draw()
		{
			float t = Mathf.Clamp(_elapsed / Duration, 0f, 1f);
			float alpha = 1f - t;
			float gravityY = 260f * _elapsed * _elapsed;
			for (int i = 0; i < _drops.Length; i++)
			{
				Droplet d = _drops[i];
				Vector2 pos = d.Vel * _elapsed + new Vector2(0f, gravityY);
				float s = d.Size * (1f - 0.30f * t);
				Vector2 fwd = new Vector2(Mathf.Cos(d.Angle), Mathf.Sin(d.Angle));
				Vector2 side = new Vector2(-fwd.Y, fwd.X);
				_pts[0] = pos + fwd * (s * 1.55f);
				_pts[1] = pos + side * (s * 0.52f);
				_pts[2] = pos - fwd * (s * 0.85f);
				_pts[3] = pos - side * (s * 0.52f);
				DrawColoredPolygon(_pts, new Color(d.Fill.R, d.Fill.G, d.Fill.B, alpha));
			}
		}
	}

	private void ApplyCryoControllerOnHit(BattleUnit target)
	{
		if (target == null || !IsInstanceValid(target) || target.IsDead) return;
		target.ApplySlow(CryoUnitConfig.SlowPercent, CryoUnitConfig.SlowDurationSeconds);
		bool froze = target.AddChillStackAndMaybeFreeze(
			CryoUnitConfig.FreezeStacksRequired,
			CryoUnitConfig.FreezeDurationSeconds,
			CryoUnitConfig.FreezeImmunitySeconds);
		if (froze)
		{
			SpawnFloatingText("Đóng băng!", target.GlobalPosition + new Vector2(0, -148), new Color(0.62f, 0.96f, 1f, 1f));
		}
	}

	private void SpawnIcePopsicleThrow(Vector2 from, Vector2 to, float dir)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		var proj = new Node2D
		{
			Position = from,
			ZIndex = 17
		};
		var sp = new Sprite2D
		{
			Texture = TexIcePopsicle,
			Centered = true,
			Scale = new Vector2(0.30f * dir, 0.30f)
		};
		proj.AddChild(sp);
		parent.AddChild(proj);

		float dist = from.DistanceTo(to);
		float travelSec = Mathf.Clamp(dist / 940f, 0.20f, 0.34f);
		float arcHeight = Mathf.Clamp(dist * 0.20f, 38f, 68f);
		float spinRad = dir * Mathf.Tau * 1.65f;

		var tw = proj.CreateTween();
		tw.TweenMethod(Callable.From<float>(t =>
		{
			if (!IsInstanceValid(proj)) return;
			Vector2 pos = from.Lerp(to, t);
			pos.Y -= Mathf.Sin(t * Mathf.Pi) * arcHeight;
			proj.Position = pos;
			proj.Rotation = spinRad * t;
		}), 0f, 1f, travelSec).SetTrans(Tween.TransitionType.Linear);

		tw.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(proj)) proj.QueueFree();
			SpawnIceShardBurst(to);
		}));
	}

	private void SpawnIceShardBurst(Vector2 worldPos)
	{
		AudioManager.Instance?.PlaySfx("ice", -15f, 0.07f);
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var burst = new IceShardBurstVfx
		{
			Position = worldPos,
			ZIndex = 18
		};
		parent.AddChild(burst);
	}

	private sealed partial class IceShardBurstVfx : Node2D
	{
		private struct Shard
		{
			public Vector2 Vel;
			public float Angle;
			public float Spin;
			public float Size;
			public Color Fill;
		}

		private static readonly Color[] Palette =
		{
			new(0.46f, 0.90f, 1.00f, 1f), // Xanh băng sáng
			new(0.84f, 0.97f, 1.00f, 1f), // Tuyết trắng
			new(0.22f, 0.72f, 0.96f, 1f), // Xanh dương lạnh
			new(0.96f, 0.48f, 0.46f, 1f)  // Vụn kem dâu điểm nhấn
		};

		private readonly Shard[] _shards = new Shard[10];
		private float _elapsed = 0f;
		private const float Duration = 0.48f;
		private readonly Vector2[] _shardPts = new Vector2[4];
		private readonly Vector2[] _shardOutline = new Vector2[5];

		public override void _Ready()
		{
			for (int i = 0; i < _shards.Length; i++)
			{
				float a = (Mathf.Tau * i / _shards.Length) + (float)GD.RandRange(-0.26, 0.26);
				float spd = (float)GD.RandRange(64.0, 140.0);
				_shards[i] = new Shard
				{
					Vel = new Vector2(Mathf.Cos(a) * spd, Mathf.Sin(a) * spd - 36f),
					Angle = (float)GD.RandRange(0.0, Mathf.Tau),
					Spin = (float)GD.RandRange(-10.0, 10.0),
					Size = (float)GD.RandRange(4.8, 8.2),
					Fill = i < 8 ? Palette[i % 3] : Palette[3]
				};
			}
		}

		public override void _Process(double delta)
		{
			_elapsed += (float)delta;
			if (_elapsed >= Duration)
			{
				QueueFree();
				return;
			}
			QueueRedraw();
		}

		public override void _Draw()
		{
			float t = Mathf.Clamp(_elapsed / Duration, 0f, 1f);
			float alpha = t < 0.60f ? 1f : Mathf.Clamp(1f - (t - 0.60f) / 0.40f, 0f, 1f);
			for (int i = 0; i < _shards.Length; i++)
			{
				Shard p = _shards[i];
				Vector2 pos = new Vector2(
					p.Vel.X * _elapsed * (1f - 0.25f * t),
					p.Vel.Y * _elapsed + 210f * _elapsed * _elapsed);
				float ang = p.Angle + p.Spin * _elapsed;
				float s = p.Size * (1f - 0.24f * t);
				Vector2 fwd = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
				Vector2 side = new Vector2(-fwd.Y, fwd.X);
				// Tinh thể băng hình thoi sắc cạnh
				_shardPts[0] = pos + fwd * (s * 1.45f);
				_shardPts[1] = pos + side * (s * 0.56f);
				_shardPts[2] = pos - fwd * (s * 1.35f);
				_shardPts[3] = pos - side * (s * 0.56f);
				_shardOutline[0] = _shardPts[0];
				_shardOutline[1] = _shardPts[1];
				_shardOutline[2] = _shardPts[2];
				_shardOutline[3] = _shardPts[3];
				_shardOutline[4] = _shardPts[0];
				Color col = new Color(p.Fill.R, p.Fill.G, p.Fill.B, alpha);
				Color outline = new Color(0.08f, 0.24f, 0.44f, alpha * 0.78f);
				DrawColoredPolygon(_shardPts, col);
				DrawPolyline(_shardOutline, outline, 1.3f, true);
			}
		}
	}

	private void SpawnFlowerBouquetThrow(Vector2 from, Vector2 to, float dir)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		var proj = new Node2D
		{
			Position = from,
			ZIndex = 17
		};
		var sp = new Sprite2D
		{
			Texture = TexFlowerBouquet,
			Centered = true,
			Scale = new Vector2(0.32f * dir, 0.32f)
		};
		proj.AddChild(sp);
		parent.AddChild(proj);

		float dist = from.DistanceTo(to);
		float travelSec = Mathf.Clamp(dist / 980f, 0.22f, 0.36f);
		float arcHeight = Mathf.Clamp(dist * 0.22f, 44f, 76f);
		float spinRad = dir * Mathf.Tau * 1.45f;

		var tw = proj.CreateTween();
		tw.TweenMethod(Callable.From<float>(t =>
		{
			if (!IsInstanceValid(proj)) return;
			Vector2 pos = from.Lerp(to, t);
			pos.Y -= Mathf.Sin(t * Mathf.Pi) * arcHeight;
			proj.Position = pos;
			proj.Rotation = spinRad * t;
		}), 0f, 1f, travelSec).SetTrans(Tween.TransitionType.Linear);

		tw.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(proj)) proj.QueueFree();
			SpawnFlowerPetalBurst(to);
		}));
	}

	private void SpawnFlowerPetalBurst(Vector2 worldPos)
	{
		AudioManager.Instance?.PlaySfx("flower", -15f, 0.07f);
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var burst = new FlowerPetalBurstVfx
		{
			Position = worldPos,
			ZIndex = 18
		};
		parent.AddChild(burst);
	}

	private sealed partial class FlowerPetalBurstVfx : Node2D
	{
		private struct Petal
		{
			public Vector2 Vel;
			public float Angle;
			public float Spin;
			public float Size;
			public Color Fill;
		}

		private static readonly Color[] Palette =
		{
			new(0.96f, 0.44f, 0.68f, 1f), // Hồng sen
			new(0.99f, 0.80f, 0.20f, 1f), // Vàng cúc
			new(0.92f, 0.26f, 0.28f, 1f), // Đỏ hoa hồng
			new(0.98f, 0.56f, 0.22f, 1f), // Cam tươi
			new(0.42f, 0.76f, 0.96f, 1f), // Xanh thiên thanh
			new(0.32f, 0.66f, 0.28f, 1f)  // Lá xanh
		};

		private readonly Petal[] _petals = new Petal[11];
		private float _elapsed = 0f;
		private const float Duration = 0.56f;
		private readonly Vector2[] _petalPts = new Vector2[4];
		private readonly Vector2[] _petalOutline = new Vector2[5];

		public override void _Ready()
		{
			for (int i = 0; i < _petals.Length; i++)
			{
				float a = (Mathf.Tau * i / _petals.Length) + (float)GD.RandRange(-0.24, 0.24);
				float spd = (float)GD.RandRange(68.0, 148.0);
				_petals[i] = new Petal
				{
					Vel = new Vector2(Mathf.Cos(a) * spd, Mathf.Sin(a) * spd - 44f),
					Angle = (float)GD.RandRange(0.0, Mathf.Tau),
					Spin = (float)GD.RandRange(-8.5, 8.5),
					Size = (float)GD.RandRange(5.2, 8.8),
					Fill = Palette[i % Palette.Length]
				};
			}
		}

		public override void _Process(double delta)
		{
			_elapsed += (float)delta;
			if (_elapsed >= Duration)
			{
				QueueFree();
				return;
			}
			QueueRedraw();
		}

		public override void _Draw()
		{
			float t = Mathf.Clamp(_elapsed / Duration, 0f, 1f);
			float alpha = t < 0.65f ? 1f : Mathf.Clamp(1f - (t - 0.65f) / 0.35f, 0f, 1f);
			for (int i = 0; i < _petals.Length; i++)
			{
				Petal p = _petals[i];
				Vector2 pos = new Vector2(
					p.Vel.X * _elapsed * (1f - 0.28f * t),
					p.Vel.Y * _elapsed + 240f * _elapsed * _elapsed);
				float ang = p.Angle + p.Spin * _elapsed;
				float s = p.Size * (1f - 0.22f * t);
				Vector2 fwd = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
				Vector2 side = new Vector2(-fwd.Y, fwd.X);
				// Cánh hoa 4 đỉnh mềm hình giọt/cánh tự nhiên (không phải hình tròn)
				_petalPts[0] = pos + fwd * (s * 1.35f);
				_petalPts[1] = pos + side * (s * 0.68f);
				_petalPts[2] = pos - fwd * (s * 1.10f);
				_petalPts[3] = pos - side * (s * 0.68f);
				_petalOutline[0] = _petalPts[0];
				_petalOutline[1] = _petalPts[1];
				_petalOutline[2] = _petalPts[2];
				_petalOutline[3] = _petalPts[3];
				_petalOutline[4] = _petalPts[0];
				Color col = new Color(p.Fill.R, p.Fill.G, p.Fill.B, alpha);
				Color outline = new Color(0.16f, 0.10f, 0.12f, alpha * 0.72f);
				DrawColoredPolygon(_petalPts, col);
				DrawPolyline(_petalOutline, outline, 1.4f, true);
			}
		}
	}

	private void SpawnBushPopLeafBurst(Vector2 worldPos)
	{
		AudioManager.Instance?.PlaySfx("rustle", -15f, 0.07f);
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var burst = new BushPopLeafBurstVfx
		{
			Position = worldPos,
			ZIndex = 18
		};
		parent.AddChild(burst);
	}

	/// <summary>
	/// Hiệu ứng lá xanh + hoa cỏ dại tung tóe khi Tý Chuột bật khỏi bụi cỏ để móc Tiền Lẻ tại Chợ địch.
	/// </summary>
	private sealed partial class BushPopLeafBurstVfx : Node2D
	{
		private struct LeafParticle
		{
			public Vector2 Vel;
			public float Angle;
			public float Spin;
			public float Size;
			public Color Fill;
			public bool IsFlower;
		}

		private static readonly Color[] LeafPalette =
		{
			new(0.55f, 0.84f, 0.17f, 1f), // Xanh cốm nắng đỉnh bụi cỏ
			new(0.37f, 0.71f, 0.11f, 1f), // Xanh lá giữa
			new(0.22f, 0.49f, 0.09f, 1f), // Xanh lá đậm tán dưới
			new(0.66f, 0.88f, 0.22f, 1f)  // Mầm non sáng
		};

		private readonly LeafParticle[] _particles = new LeafParticle[15];
		private readonly Vector2[] _leafPts = new Vector2[4];
		private readonly Vector2[] _leafOutline = new Vector2[5];
		private float _elapsed = 0f;
		private const float Duration = 0.66f;

		public override void _Ready()
		{
			for (int i = 0; i < _particles.Length; i++)
			{
				float a = (Mathf.Tau * i / _particles.Length) + (float)GD.RandRange(-0.22, 0.22);
				float spd = (float)GD.RandRange(82.0, 178.0);
				bool isFlower = i >= 12;
				_particles[i] = new LeafParticle
				{
					Vel = new Vector2(Mathf.Cos(a) * spd, Mathf.Sin(a) * spd - 62f),
					Angle = (float)GD.RandRange(0.0, Mathf.Tau),
					Spin = (float)GD.RandRange(-9.0, 9.0),
					Size = isFlower ? (float)GD.RandRange(4.8, 6.4) : (float)GD.RandRange(7.2, 11.4),
					Fill = isFlower ? new Color(0.99f, 0.98f, 0.92f, 1f) : LeafPalette[i % LeafPalette.Length],
					IsFlower = isFlower
				};
			}
		}

		public override void _Process(double delta)
		{
			_elapsed += (float)delta;
			if (_elapsed >= Duration)
			{
				QueueFree();
				return;
			}
			QueueRedraw();
		}

		public override void _Draw()
		{
			float t = Mathf.Clamp(_elapsed / Duration, 0f, 1f);
			float alpha = t < 0.62f ? 1f : Mathf.Clamp(1f - (t - 0.62f) / 0.38f, 0f, 1f);
			for (int i = 0; i < _particles.Length; i++)
			{
				LeafParticle p = _particles[i];
				Vector2 pos = new Vector2(
					p.Vel.X * _elapsed * (1f - 0.32f * t),
					p.Vel.Y * _elapsed + 275f * _elapsed * _elapsed);
				float ang = p.Angle + p.Spin * _elapsed;
				float s = p.Size * (1f - 0.18f * t);

				if (p.IsFlower)
				{
					DrawCircle(pos, s, new Color(p.Fill.R, p.Fill.G, p.Fill.B, alpha));
					DrawCircle(pos, s * 0.42f, new Color(0.98f, 0.80f, 0.20f, alpha));
					continue;
				}

				Vector2 fwd = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
				Vector2 side = new Vector2(-fwd.Y, fwd.X);
				_leafPts[0] = pos + fwd * (s * 1.45f);
				_leafPts[1] = pos + side * (s * 0.64f);
				_leafPts[2] = pos - fwd * (s * 1.15f);
				_leafPts[3] = pos - side * (s * 0.64f);
				_leafOutline[0] = _leafPts[0];
				_leafOutline[1] = _leafPts[1];
				_leafOutline[2] = _leafPts[2];
				_leafOutline[3] = _leafPts[3];
				_leafOutline[4] = _leafPts[0];
				Color col = new Color(p.Fill.R, p.Fill.G, p.Fill.B, alpha);
				Color outline = new Color(0.12f, 0.24f, 0.08f, alpha * 0.82f);
				DrawColoredPolygon(_leafPts, col);
				DrawPolyline(_leafOutline, outline, 1.5f, true);
			}
		}
	}

	private void SpawnProjectileVisual(Vector2 from, Vector2 to, Color color)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		var orb = new ProjectileOrb(color)
		{
			Position = from,
			ZIndex = 16
		};
		parent.AddChild(orb);

		var tw = orb.CreateTween();
		tw.TweenProperty(orb, "position", to, 0.22f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.TweenCallback(Callable.From(orb.QueueFree));
	}

	private sealed partial class ProjectileOrb : Node2D
	{
		private readonly Color _color;

		public ProjectileOrb(Color color)
		{
			_color = color;
		}

		public override void _Draw()
		{
			DrawCircle(Vector2.Zero, 11f, new Color(_color.R, _color.G, _color.B, 0.35f));
			DrawCircle(Vector2.Zero, 6.5f, _color);
			DrawCircle(Vector2.Zero, 3f, Colors.White);
		}
	}

	/// <summary>
	/// Hiệu ứng va chạm thực phẩm trực quan & tự nhiên (KHÔNG dùng hình tròn/bầu dục đơn giản):
	/// - Mắm Tôm: vũng đổ loang tự nhiên kèm mảnh hũ gốm vỡ (vfx_splat_shrimp_paste.png) + bong bóng sủi & làn khói tím uốn lượn.
	/// - Cà Chua: vệt nước cà chua bắn tung tóe kèm hạt vàng (vfx_splat_tomato.png) + giọt nước hình giọt lệ rơi theo trọng lực.
	/// - Đá Lạnh: tia băng vỡ sắc nhọn (vfx_burst_ice_shatter.png) + 8 mảnh tinh thể băng hình thoi xoay văng ra ngoài.
	/// - Sầu Riêng: nổ gai sầu riêng phong cách truyện tranh (vfx_burst_durian.png) + 8 chiếc gai tam giác nhọn bắn tỏa ra xung quanh.
	/// </summary>
	private sealed partial class FoodImpactVfx : Node2D
	{
		private static readonly Texture2D TexSplatShrimp = GD.Load<Texture2D>("res://assets/sprites/vfx/vfx_splat_shrimp_paste.png");
		private static readonly Texture2D TexSplatTomato = GD.Load<Texture2D>("res://assets/sprites/vfx/vfx_splat_tomato.png");
		private static readonly Texture2D TexBurstIce = GD.Load<Texture2D>("res://assets/sprites/vfx/vfx_burst_ice_shatter.png");
		private static readonly Texture2D TexBurstDurian = GD.Load<Texture2D>("res://assets/sprites/vfx/vfx_burst_durian.png");

		private readonly MarketDefenseBranchId _branch;
		private readonly Color _color;
		private readonly float _radius;
		private readonly float _seedAngle;
		private readonly float _flipX;
		private Sprite2D _artSprite;
		private float _progress = 0f;

		public FoodImpactVfx(MarketDefenseBranchId branch, Color color, float radius)
		{
			_branch = branch;
			_color = color;
			_radius = Mathf.Max(48f, radius);
			_seedAngle = (float)GD.RandRange(0.0, Mathf.Tau);
			_flipX = GD.Randf() < 0.5f ? 1f : -1f;
		}

		public override void _Ready()
		{
			Texture2D tex = _branch switch
			{
				MarketDefenseBranchId.ShrimpPasteWeaken => TexSplatShrimp,
				MarketDefenseBranchId.IceFreeze => TexBurstIce,
				MarketDefenseBranchId.DurianBurst => TexBurstDurian,
				_ => TexSplatTomato
			};
			if (tex != null)
			{
				_artSprite = new Sprite2D
				{
					Texture = tex,
					Centered = true,
					Rotation = _branch == MarketDefenseBranchId.ShrimpPasteWeaken
						? (float)GD.RandRange(-0.10, 0.10)
						: _seedAngle,
					Scale = Vector2.Zero
				};
				AddChild(_artSprite);
			}
			UpdateSpriteTransform();
		}

		public void SetProgress(float p)
		{
			_progress = Mathf.Clamp(p, 0f, 1f);
			UpdateSpriteTransform();
			QueueRedraw();
		}

		private void UpdateSpriteTransform()
		{
			if (_artSprite == null || !IsInstanceValid(_artSprite)) return;

			if (_branch == MarketDefenseBranchId.ShrimpPasteWeaken)
			{
				// Vũng mắm tôm bắn loang tự nhiên (512x320) phủ vừa đúng bán kính ảnh hưởng, nổi dẻo rồi tan mượt
				float splashT = Mathf.Clamp(_progress / 0.10f, 0f, 1f);
				float elastic = splashT < 1f
					? Mathf.Lerp(0.32f, 1.07f, 1f - (1f - splashT) * (1f - splashT))
					: Mathf.Lerp(1.07f, 1.0f, Mathf.Clamp((_progress - 0.10f) / 0.10f, 0f, 1f));
				float fade = _progress < 0.74f ? 1f : (1f - (_progress - 0.74f) / 0.26f);
				float baseScale = (_radius * 2.55f) / 512f;
				_artSprite.Scale = new Vector2(baseScale * elastic * _flipX, baseScale * elastic);
				_artSprite.Modulate = new Color(1f, 1f, 1f, 0.94f * fade);
				return;
			}

			// Hiệu ứng nổ bép Cà chua / Đá lạnh / Sầu riêng (384x384): bung nhanh uy lực rồi mờ sạch
			float popT = Mathf.Clamp(_progress / 0.26f, 0f, 1f);
			float popScale = Mathf.Lerp(0.42f, 1.12f, 1f - (1f - popT) * (1f - popT));
			float outAlpha = _progress < 0.45f ? 1f : (1f - (_progress - 0.45f) / 0.55f);
			float targetDiam = _branch == MarketDefenseBranchId.DurianBurst
				? (_radius * 2.60f)
				: (_branch == MarketDefenseBranchId.IceFreeze ? (_radius * 2.35f) : 132f);
			float sc = (targetDiam / 384f) * popScale;
			_artSprite.Scale = new Vector2(sc * _flipX, sc);
			_artSprite.Modulate = new Color(1f, 1f, 1f, outAlpha);
		}

		public override void _Draw()
		{
			if (_branch == MarketDefenseBranchId.ShrimpPasteWeaken)
			{
				// Bong bóng mắm tôm sủi lên từ mặt vũng & làn hơi mùi tím uốn lượn bay lên trời
				float fade = _progress < 0.74f ? 1f : (1f - (_progress - 0.74f) / 0.26f);
				float spreadX = _radius * 0.72f;
				float spreadY = _radius * 0.34f;
				for (int i = 0; i < 5; i++)
				{
					float ph = (_progress * 3.8f + i * 0.21f) % 1f;
					float ang = _seedAngle + i * 1.35f;
					float bx = Mathf.Cos(ang) * spreadX * (0.35f + 0.55f * (i % 2));
					float by = Mathf.Sin(ang) * spreadY;
					float br = ph < 0.75f ? Mathf.Lerp(2.5f, 7.5f, ph / 0.75f) : Mathf.Lerp(7.5f, 10.5f, (ph - 0.75f) / 0.25f);
					float ba = (ph < 0.75f ? 0.90f : (1f - (ph - 0.75f) / 0.25f)) * fade;

					DrawCircle(new Vector2(bx, by - ph * 6f), br, new Color(0.82f, 0.50f, 0.98f, ba * 0.55f));
					DrawArc(new Vector2(bx, by - ph * 6f), br, 0f, Mathf.Tau, 14, new Color(0.30f, 0.08f, 0.36f, ba), 1.8f);
				}

				// 3 làn khói tím uốn lượn bốc lên tự nhiên
				for (int i = 0; i < 3; i++)
				{
					float ph = (_progress * 2.2f + i * 0.33f) % 1f;
					float sx = (i - 1) * spreadX * 0.45f;
					float sy = -8f - ph * 62f;
					float wa = (1f - ph) * 0.72f * fade;
					float wave = Mathf.Sin(_progress * 18f + i * 2.1f) * 8f;
					Vector2[] wisp =
					{
						new(sx - 4f, sy + 16f),
						new(sx + wave, sy + 4f),
						new(sx - wave * 0.8f, sy - 10f),
						new(sx + wave * 0.5f, sy - 22f)
					};
					DrawPolyline(wisp, new Color(0.76f, 0.36f, 0.96f, wa), 3.2f);
				}
				return;
			}

			float alpha = 1f - _progress;
			float travel = 1f - (1f - _progress) * (1f - _progress);

			if (_branch == MarketDefenseBranchId.IceFreeze)
			{
				// 8 mảnh tinh thể băng hình thoi xoay văng ra xung quanh
				for (int i = 0; i < 8; i++)
				{
					float ang = _seedAngle + (Mathf.Tau / 8f) * i;
					float d = _radius * (0.45f + 0.95f * travel);
					Vector2 center = new Vector2(Mathf.Cos(ang) * d, Mathf.Sin(ang) * d * 0.78f - travel * 16f);
					float sz = Mathf.Lerp(11f, 3.5f, _progress);
					float rot = ang + _progress * 4.5f;
					Vector2 dirV = new Vector2(Mathf.Cos(rot), Mathf.Sin(rot));
					Vector2 perpV = new Vector2(-dirV.Y, dirV.X);
					Vector2[] diamond =
					{
						center + dirV * sz * 1.4f,
						center + perpV * sz * 0.65f,
						center - dirV * sz * 1.1f,
						center - perpV * sz * 0.65f
					};
					DrawColoredPolygon(diamond, new Color(0.68f, 0.95f, 1.0f, 0.92f * alpha));
					DrawPolyline(new[] { diamond[0], diamond[1], diamond[2], diamond[3], diamond[0] }, new Color(0.10f, 0.44f, 0.62f, 0.90f * alpha), 1.8f);
				}
				return;
			}

			if (_branch == MarketDefenseBranchId.DurianBurst)
			{
				// 8 chiếc gai sầu riêng tam giác sắc nhọn bắn tỏa ra xung quanh
				for (int i = 0; i < 8; i++)
				{
					float ang = _seedAngle + (Mathf.Tau / 8f) * i;
					float d = _radius * (0.42f + 1.05f * travel);
					Vector2 center = new Vector2(Mathf.Cos(ang) * d, Mathf.Sin(ang) * d * 0.80f - travel * 14f);
					float sz = Mathf.Lerp(13f, 5f, _progress);
					Vector2 dirV = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
					Vector2 perpV = new Vector2(-dirV.Y, dirV.X);
					Vector2[] thorn =
					{
						center + dirV * sz * 1.55f,
						center - dirV * sz * 0.55f + perpV * sz * 0.62f,
						center - dirV * sz * 0.55f - perpV * sz * 0.62f
					};
					DrawColoredPolygon(thorn, new Color(0.74f, 0.72f, 0.22f, 0.95f * alpha));
					DrawPolyline(new[] { thorn[0], thorn[1], thorn[2], thorn[0] }, new Color(0.24f, 0.14f, 0.04f, 0.94f * alpha), 2.0f);
				}
				return;
			}

			// Cà Chua: 7 giọt nước hình giọt lệ bắn cong và rơi theo trọng lực
			for (int i = 0; i < 7; i++)
			{
				float ang = _seedAngle + (Mathf.Tau / 7f) * i;
				float d = 34f + 56f * travel;
				float gravityDrop = _progress * _progress * 44f;
				Vector2 pt = new Vector2(Mathf.Cos(ang) * d, Mathf.Sin(ang) * d * 0.72f - travel * 22f + gravityDrop);
				Vector2 velDir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) * 0.72f + _progress * 0.8f).Normalized();
				Vector2 perp = new Vector2(-velDir.Y, velDir.X);
				float sz = Mathf.Lerp(8.5f, 3.0f, _progress);
				Vector2[] drop =
				{
					pt + velDir * sz * 1.35f,
					pt + perp * sz * 0.62f,
					pt - velDir * sz * 0.95f,
					pt - perp * sz * 0.62f
				};
				DrawColoredPolygon(drop, new Color(_color.R, _color.G, _color.B, 0.94f * alpha));
				DrawPolyline(new[] { drop[0], drop[1], drop[2], drop[3], drop[0] }, new Color(0.32f, 0.06f, 0.04f, 0.85f * alpha), 1.6f);
			}
		}
	}

	private sealed partial class BaseAmmoPipsVisual : Node2D
	{
		private int _ammo = 6;
		private int _maxAmmo = 6;
		private float _reloadProgress = 0f;
		private bool _reloading = false;
		private bool _bursting = false;
		private Texture2D _foodTex;

		public void SyncAmmo(int ammo, int maxAmmo, float reloadProgress, bool reloading, bool bursting, Texture2D foodTex)
		{
			if (_ammo == ammo && _maxAmmo == maxAmmo && _reloading == reloading && _bursting == bursting
				&& Mathf.IsEqualApprox(_reloadProgress, reloadProgress) && _foodTex == foodTex)
			{
				return;
			}
			_ammo = ammo;
			_maxAmmo = Mathf.Max(1, maxAmmo);
			_reloadProgress = Mathf.Clamp(reloadProgress, 0f, 1f);
			_reloading = reloading;
			_bursting = bursting;
			_foodTex = foodTex;
			QueueRedraw();
		}

		public override void _Draw()
		{
			const float totalW = 166f;
			if (_reloading)
			{
				if (_foodTex != null)
				{
					DrawTextureRect(_foodTex, new Rect2(-totalW * 0.5f - 14f, -12f, 24f, 24f), false, new Color(1f, 1f, 1f, 0.85f));
				}
				var bg = new Rect2(-totalW * 0.5f + 14f, -5f, totalW - 14f, 10f);
				DrawRect(bg, new Color(0.08f, 0.05f, 0.04f, 0.84f), filled: true);
				DrawRect(new Rect2(bg.Position.X + 1f, bg.Position.Y + 1f, (bg.Size.X - 2f) * _reloadProgress, 8f),
					new Color(1f, 0.86f, 0.34f, 0.96f), filled: true);
				return;
			}

			// Hiển thị trực quan bằng các icon thực phẩm thu nhỏ (tự co giãn đều khi nâng Mở Rộng Kho lên 10-14 quả!)
			float maxSpan = 204f;
			float spacing = _maxAmmo <= 1 ? 24f : Mathf.Min(24f, maxSpan / (_maxAmmo - 1));
			float iconSize = Mathf.Clamp(spacing - 1.5f, 15f, 22f);
			float startX = -((_maxAmmo - 1) * spacing) * 0.5f;
			for (int i = 0; i < _maxAmmo; i++)
			{
				Vector2 c = new Vector2(startX + i * spacing, 2f);
				bool filled = _bursting || i < _ammo;
				if (_foodTex != null)
				{
					Color tint = _bursting
						? new Color(1.22f, 1.15f, 0.78f, 1f)
						: (filled ? Colors.White : new Color(0.20f, 0.16f, 0.14f, 0.36f));
					DrawTextureRect(_foodTex, new Rect2(c.X - iconSize * 0.5f, c.Y - iconSize * 0.5f, iconSize, iconSize), false, tint);
				}
				else
				{
					DrawCircle(c, 5.5f, filled ? new Color(1f, 0.86f, 0.34f, 1f) : new Color(0.28f, 0.22f, 0.18f, 0.65f));
				}
			}
		}
	}

	/// <summary>
	/// Nhân vật Tiểu Thương Thủ Chợ (Cô Thủ Chợ cánh trên & Anh Thủ Chợ cánh dưới — đồng bộ 8 khung Walk + 8 khung Attack như Mrs. 7):
	/// - Bình thường ẩn gọn trong cửa Chợ (Visible = false, không bao giờ đứng đè lên mái nhà!).
	/// - Khi địch tiến vào vùng phòng thủ: lao ra khỏi cửa Chợ, dạt rộng ra 2 bên lề thoáng phía trước cổng,
	///   diễn hoạt AnimatedSprite2D 8 khung chạy mượt & 8 khung vung tay ném thực phẩm khớp từng frame tay cầm.
	/// - Khi phòng thủ kết thúc: giữ cảnh giác ngắn rồi quay người chạy ngược vào cửa Chợ, mờ dần và biến mất hoàn toàn!
	/// </summary>
	private sealed partial class MarketDefenderActor : Node2D
	{
		private static readonly SpriteFrames FemaleFrames = GD.Load<SpriteFrames>("res://resources/sprite_frames/defender_female_frames.tres");
		private static readonly SpriteFrames MaleFrames = GD.Load<SpriteFrames>("res://resources/sprite_frames/defender_male_frames.tres");

		// Tọa độ tay cầm thực phẩm theo từng khung 0..7 của animation "attack" (đã cân chỉnh khớp tỉ lệ chiều cao ~193px bằng Mrs. 7)
		private static readonly Vector2[] AttackHandOffsets =
		{
			new(31f, -126f),  // Frame 0: Đứng thủ sẵn sàng
			new(-31f, -116f), // Frame 1: Kéo tay ra sau bắt đầu lấy đà
			new(-33f, -176f), // Frame 2: Nhấc cao tay sau vai
			new(-47f, -176f), // Frame 3: Đỉnh lấy đà (tay trước nhắm mục tiêu)
			new(40f, -178f),  // Frame 4: Quất tay thả thực phẩm!
			new(67f, -138f),  // Frame 5: Vươn hết tay theo đà
			new(31f, -114f),  // Frame 6: Thu tay giảm đà
			new(31f, -126f)   // Frame 7: Về thế đứng thủ
		};

		private const float SprintOutSpeed = 340f;
		private const float RetreatSpeed = 300f;
		private const float RetreatGraceSeconds = 1.05f;

		private bool _isAlly;
		private float _sideSign; // -1 = cánh trên (nghiêng xéo xuống đường), +1 = cánh dưới (nghiêng xéo lên đường)
		private string _baseTitle;
		private float _walkScale;
		private float _attackScale;
		private float _throwAimTilt = 0f;
		private Vector2 _doorPos;
		private Vector2 _flankPos;
		private Node2D _bodyRoot;
		private AnimatedSprite2D _sprite;
		private Sprite2D _heldFoodSprite;
		private Label _roleTag;

		private bool _isThrowing = false;
		private float _retreatDelayTimer = 0f;
		private bool _isDeployed = false;
		private bool _isRetreating = false;

		public void Initialize(bool isAlly, bool isFemale, float sideSign, Vector2 doorPos, Vector2 flankPos, Texture2D initialFoodTex)
		{
			_isAlly = isAlly;
			_sideSign = sideSign;
			_baseTitle = isFemale ? "Cô Thủ Chợ" : "Anh Thủ Chợ";
			// Khóa chính xác chiều cao hiển thị ~190-194px bằng hệt Mrs. 7 (190.4px) ở cả dáng chạy lẫn dáng ném!
			_walkScale = isFemale ? 0.415f : 0.412f;
			_attackScale = isFemale ? 0.418f : 0.428f;
			_doorPos = doorPos;
			_flankPos = flankPos;
			Position = doorPos;
			Visible = false;
			Modulate = new Color(1f, 1f, 1f, 0f);

			// Bóng tiếp đất xoay xéo nhẹ khớp thế đứng xéo hướng vào đường
			float outwardSign = isAlly ? 1f : -1f;
			AddChild(new DefenderFootShadow { Name = "FootShadow", ZIndex = -1, Rotation = outwardSign * -sideSign * 0.16f });

			_bodyRoot = new Node2D { Name = "DefenderBody" };
			AddChild(_bodyRoot);

			_sprite = new AnimatedSprite2D
			{
				Name = "CharacterSprite",
				SpriteFrames = isFemale ? FemaleFrames : MaleFrames,
				Animation = "walk",
				Centered = true,
				Offset = new Vector2(0f, -232f), // Đáy dép (Y=488/512) chạm chuẩn mặt đất local Y = 0.0
				Scale = new Vector2(_walkScale, _walkScale)
			};
			_sprite.AnimationFinished += OnSpriteAnimationFinished;
			_bodyRoot.AddChild(_sprite);

			// Thực phẩm cầm sẵn trên bàn tay (tự bám chính xác theo 8 khung animation)
			_heldFoodSprite = new Sprite2D
			{
				Name = "HeldFood",
				Texture = initialFoodTex,
				Position = AttackHandOffsets[0],
				Scale = new Vector2(0.145f, 0.145f),
				ZIndex = 4
			};
			_bodyRoot.AddChild(_heldFoodSprite);

			_roleTag = new Label
			{
				Text = $"Lv.1 {_baseTitle}",
				Position = new Vector2(-92f, -226f),
				Size = new Vector2(184f, 24f),
				HorizontalAlignment = HorizontalAlignment.Center,
				ZIndex = 9
			};
			if (OrcishFont != null) _roleTag.AddThemeFontOverride("font", OrcishFont);
			_roleTag.AddThemeFontSizeOverride("font_size", 15);
			_roleTag.AddThemeColorOverride("font_color", isAlly
				? new Color(0.56f, 0.94f, 1f, 1f)
				: new Color(1f, 0.56f, 0.52f, 1f));
			_roleTag.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.03f, 0.02f, 0.92f));
			_roleTag.AddThemeConstantOverride("outline_size", 4);
			AddChild(_roleTag);

			SetFacingSign(_isAlly ? 1f : -1f);
		}

		private void OnSpriteAnimationFinished()
		{
			if (_sprite != null && _sprite.Animation == "attack")
			{
				_isThrowing = false;
				_sprite.SpeedScale = 1.0f;
			}
		}

		public void ResetHiddenInMarket()
		{
			Position = _doorPos;
			Visible = false;
			Modulate = new Color(1f, 1f, 1f, 0f);
			_isThrowing = false;
			_throwAimTilt = 0f;
			_retreatDelayTimer = 0f;
			_isDeployed = false;
			_isRetreating = false;
			if (_sprite != null)
			{
				_sprite.Stop();
				_sprite.SpeedScale = 1.0f;
				_sprite.Animation = "walk";
				_sprite.Frame = 0;
			}
			if (_bodyRoot != null)
			{
				_bodyRoot.Position = Vector2.Zero;
				_bodyRoot.Rotation = 0f;
				_bodyRoot.Skew = 0f;
			}
			SetFacingSign(_isAlly ? 1f : -1f);
		}

		public void SetHeldFoodTexture(Texture2D tex)
		{
			if (_heldFoodSprite != null && IsInstanceValid(_heldFoodSprite))
			{
				_heldFoodSprite.Texture = tex;
			}
		}

		public void SetDefenderLevel(int level)
		{
			if (_roleTag != null && IsInstanceValid(_roleTag))
			{
				_roleTag.Text = $"Lv.{Mathf.Max(1, level)} {_baseTitle}";
			}
		}

		/// <summary>
		/// Hiện dấu chấm than (!) nảy bật trên đầu Quân Thủ Chợ khi phát hiện Tý Chuột lộ diện móc Chợ.
		/// </summary>
		public void ShowAlertExclamation()
		{
			var alertLbl = new Label
			{
				Text = "!",
				Position = new Vector2(-20f, -264f),
				Size = new Vector2(40f, 44f),
				HorizontalAlignment = HorizontalAlignment.Center,
				ZIndex = 18
			};
			if (OrcishFont != null) alertLbl.AddThemeFontOverride("font", OrcishFont);
			alertLbl.AddThemeFontSizeOverride("font_size", 36);
			alertLbl.AddThemeColorOverride("font_color", new Color(1f, 0.24f, 0.18f, 1f));
			alertLbl.AddThemeColorOverride("font_outline_color", new Color(1f, 0.96f, 0.68f, 1f));
			alertLbl.AddThemeConstantOverride("outline_size", 6);
			alertLbl.Scale = new Vector2(0.35f, 0.35f);
			alertLbl.PivotOffset = new Vector2(20f, 22f);
			AddChild(alertLbl);

			var tw = alertLbl.CreateTween();
			tw.TweenProperty(alertLbl, "scale", new Vector2(1.22f, 1.22f), 0.14f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			tw.TweenProperty(alertLbl, "scale", Vector2.One, 0.10f);
			tw.TweenInterval(0.72f);
			tw.TweenProperty(alertLbl, "modulate:a", 0f, 0.22f);
			tw.TweenCallback(Callable.From(alertLbl.QueueFree));
		}

		private sealed partial class DefenderFootShadow : Node2D
		{
			public override void _Draw()
			{
				DrawSetTransform(Vector2.Zero, 0f, new Vector2(1f, 0.34f));
				DrawCircle(Vector2.Zero, 36f, new Color(0.05f, 0.03f, 0.02f, 0.26f));
			}
		}

		public void ForceEmergeForThrow()
		{
			_isDeployed = true;
			_isRetreating = false;
			_retreatDelayTimer = RetreatGraceSeconds;
			Visible = true;
			if (Position.DistanceTo(_doorPos) < 42f)
			{
				Position = _doorPos.Lerp(_flankPos, 0.35f);
			}
			Modulate = new Color(1f, 1f, 1f, Mathf.Max(Modulate.A, 0.92f));
			SetFacingSign(_isAlly ? 1f : -1f);
		}

		public Vector2 GetHandWorldPos()
		{
			float dir = _isAlly ? 1f : -1f;
			return GlobalPosition + new Vector2(dir * 42f, -176f);
		}

		public void TriggerThrowPose(float speedScale = 1.0f, Vector2? targetWorldPos = null)
		{
			_isThrowing = true;
			float outwardSign = _isAlly ? 1f : -1f;
			if (targetWorldPos.HasValue)
			{
				float dy = targetWorldPos.Value.Y - (GlobalPosition.Y - 120f);
				_throwAimTilt = Mathf.Clamp(dy / 1600f, -0.08f, 0.08f) * outwardSign;
			}
			else
			{
				_throwAimTilt = 0f;
			}
			SetFacingSign(outwardSign, diagonalStance: true);
			if (_sprite != null && _sprite.SpriteFrames != null && _sprite.SpriteFrames.HasAnimation("attack"))
			{
				_sprite.Scale = new Vector2(_attackScale, _attackScale);
				_sprite.SpeedScale = speedScale;
				_sprite.Frame = 0;
				_sprite.Play("attack");
			}
		}

		private void SetFacingSign(float signX, bool diagonalStance = false)
		{
			if (_bodyRoot == null || !IsInstanceValid(_bodyRoot)) return;
			float s = signX >= 0f ? 1f : -1f;
			_bodyRoot.Scale = new Vector2(s, 1f);
			if (diagonalStance)
			{
				// Tư thế ĐỨNG XÉO hướng vào làn đường giữa (cánh trên nghiêng xéo xuống đường, cánh dưới nghiêng xéo lên đường)
				_bodyRoot.Rotation = s * -_sideSign * 0.068f + _throwAimTilt;
				_bodyRoot.Skew = s * _sideSign * 0.115f;
			}
			else
			{
				_bodyRoot.Rotation = 0f;
				_bodyRoot.Skew = 0f;
			}
		}

		public void StepDefender(float dt, bool shouldDefend, bool reloading)
		{
			float outwardSign = _isAlly ? 1f : -1f;
			float totalPath = Mathf.Max(1f, _doorPos.DistanceTo(_flankPos));

			if (shouldDefend)
			{
				_isDeployed = true;
				_isRetreating = false;
				_retreatDelayTimer = RetreatGraceSeconds;
				Visible = true;
			}
			else if (_isDeployed)
			{
				if (_retreatDelayTimer > 0f)
				{
					_retreatDelayTimer = Mathf.Max(0f, _retreatDelayTimer - dt);
				}
				else
				{
					_isRetreating = true;
				}
			}

			if (!_isDeployed)
			{
				if (Visible) Visible = false;
				return;
			}

			Vector2 desired = _isRetreating ? _doorPos : _flankPos;
			float speed = _isRetreating ? RetreatSpeed : SprintOutSpeed;
			float distToTarget = Position.DistanceTo(desired);
			bool isMoving = distToTarget > 3f;

			if (isMoving)
			{
				Position = Position.MoveToward(desired, speed * dt);
			}

			// Cập nhật độ mờ mượt khi bước ra khỏi cửa Chợ (0 -> 1) và khi lui ngược vào cửa Chợ (1 -> 0)
			float distFromDoor = Position.DistanceTo(_doorPos);
			float alpha = Mathf.Clamp(distFromDoor / (totalPath * 0.28f), 0f, 1f);
			Modulate = new Color(1f, 1f, 1f, alpha);

			if (_isRetreating && distFromDoor <= 4f)
			{
				ResetHiddenInMarket();
				return;
			}

			if (_isThrowing || !_isRetreating)
			{
				if (!_isThrowing) _throwAimTilt = Mathf.MoveToward(_throwAimTilt, 0f, dt * 0.45f);
				// Giữ thế đứng xéo tự nhiên hướng vào mặt đường khi đã ở vị trí thủ / đang vung tay ném
				SetFacingSign(outwardSign, diagonalStance: !isMoving || _isThrowing);
			}
			else
			{
				_throwAimTilt = 0f;
				SetFacingSign(-outwardSign, diagonalStance: false);
			}

			if (_isThrowing && _sprite != null)
			{
				int f = Mathf.Clamp(_sprite.Frame, 0, AttackHandOffsets.Length - 1);
				if (_heldFoodSprite != null)
				{
					// Thực phẩm nằm trên tay từ khung 0..3 (lấy đà), rời tay hoàn toàn ở khung 4..6, rồi cầm lại quả mới ở khung 7
					bool holding = (f <= 3 || f >= 7) && !reloading;
					_heldFoodSprite.Visible = holding;
					_heldFoodSprite.Position = AttackHandOffsets[f];
				}
				return;
			}

			if (isMoving)
			{
				if (_sprite != null && (!_sprite.IsPlaying() || _sprite.Animation != "walk"))
				{
					_sprite.Scale = new Vector2(_walkScale, _walkScale);
					_sprite.SpeedScale = 1.0f;
					_sprite.Play("walk");
				}
				if (_heldFoodSprite != null)
				{
					_heldFoodSprite.Visible = !reloading && !_isRetreating;
					int wf = _sprite != null ? _sprite.Frame : 0;
					float bobY = (wf % 2 == 0) ? -116f : -122f;
					_heldFoodSprite.Position = new Vector2(31f, bobY);
				}
			}
			else
			{
				// Đứng sẵn sàng ở khung 0 của tư thế thủ (cầm sẵn thực phẩm trước ngực)
				if (_sprite != null)
				{
					if (_sprite.IsPlaying() || _sprite.Animation != "attack" || _sprite.Frame != 0)
					{
						_sprite.Stop();
						_sprite.Scale = new Vector2(_attackScale, _attackScale);
						_sprite.Animation = "attack";
						_sprite.Frame = 0;
					}
				}
				if (_heldFoodSprite != null)
				{
					_heldFoodSprite.Visible = !reloading && !_isRetreating;
					_heldFoodSprite.Position = AttackHandOffsets[0];
				}
			}
		}
	}

	private sealed partial class MidFlagVisual : Node2D
	{
		private const int FrameCount = 8;
		private const float AnimFps = 11.5f;
		private static readonly Vector2 PedestalPivotOffset = new(-124f, -773f);

		private Sprite2D _poleSprite;
		private Sprite2D _clothSprite;
		private float _animAccum = 0f;
		private int _owner = 0;
		private float _progress = 0f;
		private Color _targetClothColor = Colors.White;

		public override void _Ready()
		{
			// Bộ cờ động 8 frame tách 2 lớp: cột tre + đèn lồng giữ nguyên màu, chỉ nhuộm màu lá cờ theo phe (Xanh / Đỏ / Kem trắng)
			var flagRig = new Node2D
			{
				Name = "AnimatedFlagRig",
				Position = new Vector2(0f, -124f),
				Scale = new Vector2(0.32f, 0.32f),
				ZIndex = 2
			};
			AddChild(flagRig);

			if (TexFlagPoleLantern != null)
			{
				_poleSprite = new Sprite2D
				{
					Name = "PoleLantern",
					Texture = TexFlagPoleLantern,
					Hframes = 4,
					Vframes = 2,
					Centered = false,
					Offset = PedestalPivotOffset
				};
				flagRig.AddChild(_poleSprite);
			}

			if (TexFlagClothTintable != null)
			{
				_clothSprite = new Sprite2D
				{
					Name = "ClothTintable",
					Texture = TexFlagClothTintable,
					Hframes = 4,
					Vframes = 2,
					Centered = false,
					Offset = PedestalPivotOffset,
					Modulate = _targetClothColor
				};
				flagRig.AddChild(_clothSprite);
			}
		}

		public override void _Process(double delta)
		{
			float dt = (float)delta;
			if (dt <= 0f) return;

			_animAccum += dt * AnimFps;
			int frame = Mathf.PosMod(Mathf.FloorToInt(_animAccum), FrameCount);
			if (_poleSprite != null) _poleSprite.Frame = frame;
			if (_clothSprite != null)
			{
				_clothSprite.Frame = frame;
				_clothSprite.Modulate = _clothSprite.Modulate.Lerp(_targetClothColor, Mathf.Clamp(dt * 8f, 0f, 1f));
			}
		}

		public void SetState(int owner, float progress)
		{
			if (_owner == owner && Mathf.IsEqualApprox(_progress, progress)) return;
			_owner = owner;
			_progress = progress;
			_targetClothColor = _owner switch
			{
				> 0 => new Color(0.24f, 0.58f, 1.0f, 1f),
				< 0 => new Color(1.0f, 0.30f, 0.28f, 1f),
				_ => Colors.White
			};
			QueueRedraw();
		}

		public override void _Draw()
		{
			Color ringCol = _owner switch
			{
				> 0 => new Color(0.24f, 0.80f, 1f, 0.45f),
				< 0 => new Color(1f, 0.34f, 0.32f, 0.45f),
				_ => new Color(1f, 0.86f, 0.34f, 0.38f)
			};

			// Vòng tròn tranh chấp trên mặt đường
			DrawSetTransform(Vector2.Zero, 0f, new Vector2(1f, 0.52f));
			DrawCircle(Vector2.Zero, 118f, new Color(ringCol.R, ringCol.G, ringCol.B, 0.16f));
			DrawArc(Vector2.Zero, 118f, 0f, Mathf.Tau, 40, ringCol, 6f);
			if (Mathf.Abs(_progress) > 0.02f)
			{
				Color progCol = _progress > 0 ? new Color(0.28f, 0.84f, 1f, 0.92f) : new Color(1f, 0.34f, 0.32f, 0.92f);
				DrawArc(Vector2.Zero, 118f, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + Mathf.Tau * Mathf.Abs(_progress), 32, progCol, 8f);
			}
		}
	}
}
