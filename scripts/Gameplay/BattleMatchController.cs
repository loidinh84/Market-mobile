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
	[Export] public Vector2 AllySecondaryBasePos { get; set; } = Vector2.Zero;
	[Export] public Vector2 EnemySecondaryBasePos { get; set; } = Vector2.Zero;
	[Export] public Vector2 MidFlagPos { get; set; } = new(1920f, 1152f);
	[Export] public float AllySpawnX { get; set; } = 1100f;
	[Export] public float EnemySpawnX { get; set; } = 2740f;
	[Export] public float AllyBaseFrontX { get; set; } = 1055f;
	[Export] public float EnemyBaseFrontX { get; set; } = 2785f;
	[Export] public NodePath ExistingAllyBasePath { get; set; } = new();
	[Export] public NodePath ExistingEnemyBasePath { get; set; } = new();
	[Export] public NodePath ExistingAllySecondaryBasePath { get; set; } = new();
	[Export] public NodePath ExistingEnemySecondaryBasePath { get; set; } = new();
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
	public bool HasCrossMap => _dualLaneNav.HasCrossMap;
	public int LocalSlotIndex { get; private set; } = 0;
	public int LocalSelectedLane { get; private set; } = 0;
	public event Action<string, string, Vector2, int> TacticalPingReceived;
	public event Action<string, string, int, int> StickerReceived;
	public event Action<string, int, int, bool, string> TeammateStatusChanged;
	private const int MaxUsesPerItemPerMatch = 2;
	private int _botSupportUses;
	private const float SharedItemCooldownSeconds = 12f;

	private static readonly float[] LaneYOffsets = { -54f, 0f, 54f };
	private static readonly float[] CrossRoadSpreadOffsets = { -46f, 38f, -14f, 48f, -34f };
	private readonly int[] _duoSpreadCursors = new int[4];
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
	private float _enemyBuffAttackSpeedTimer = 0f;
	private float _enemyBuffDamageTimer = 0f;
	private float _enemyBuffShieldTimer = 0f;
	private BattleCamera _camera;
	private Node2D _entitiesHost;
	private BattleRadishEconomy _economy;
	private BattleHud _hud;

	private Node2D _allyBaseNode;
	private Node2D _enemyBaseNode;
	private Node2D _allySecondaryBaseNode;
	private Node2D _enemySecondaryBaseNode;
	private ProgressBar _allyWorldHpBar;
	private Label _allyWorldLvLabel;
	private BaseAmmoPipsVisual _allyAmmoVisual;
	private ProgressBar _allySecondaryWorldHpBar;
	private Label _allySecondaryWorldLvLabel;
	private BaseAmmoPipsVisual _allySecondaryAmmoVisual;
	private ProgressBar _enemyWorldHpBar;
	private Label _enemyWorldLvLabel;
	private BaseAmmoPipsVisual _enemyAmmoVisual;
	private ProgressBar _enemySecondaryWorldHpBar;
	private Label _enemySecondaryWorldLvLabel;
	private BaseAmmoPipsVisual _enemySecondaryAmmoVisual;
	private readonly MarketDefenderActor[] _allyDefenders = new MarketDefenderActor[2];
	private readonly MarketDefenderActor[] _enemyDefenders = new MarketDefenderActor[2];
	private int _allyDefenderCursor = 0;
	private int _enemyDefenderCursor = 0;
	private MidFlagVisual _midFlagVisual;
	private PinnedTargetReticle _pinnedTargetReticle;
	private RokRedirectOverlay _rokRedirectOverlay;

	// Rise-of-Kingdoms hold-and-drag: đè vào 1 quân trên sân (0.22s) và kéo đổi mục tiêu tức thì
	private enum RokTargetKind { Cancel, EnemyUnit, VipCaravan, LaneGate, RallyPoint }
	private readonly struct RokResolvedTarget
	{
		public RokTargetKind Kind { get; init; }
		public Vector2 WorldPos { get; init; }
		public int LaneIndex { get; init; }
		public BattleUnit EnemyUnit { get; init; }
		public string Label { get; init; }
		public Color Accent { get; init; }
	}
	private const float RokHoldActivateSeconds = 0.13f;
	private const float RokHoldMaxDriftPx = 46f;
	private const float RokTapSelectDuration = 5.5f;
	private bool _rokEmulateTouchFromMouse = false;
	private BattleUnit _rokCandidateUnit;
	private BattleUnit _rokSelectedUnit;
	private float _rokSelectedTimer = 0f;
	private int _rokTouchIndex = -1;
	private bool _rokUsingMouse = false;
	private bool _rokDragActive = false;
	private float _rokHoldElapsed = 0f;
	private Vector2 _rokStartScreenPos = Vector2.Zero;
	private Vector2 _rokCurrentScreenPos = Vector2.Zero;
	private RokResolvedTarget _rokResolvedTarget;
	private int _escalationPhase = 0; // 0: 0..3p Khai cuộc, 1: 3..6p Cao trào, 2: 6p+ Giờ Quyết Định
	private int _vipWaveCount = 0;
	private float _vipCombatSlowTimer = 0f;

	private readonly Dictionary<string, Texture2D> _foodTexCache = new();
	private readonly List<CharacterProfile> _lineup = new();
	private readonly List<BattleUnit> _allyUnits = new();
	private readonly List<BattleUnit> _enemyUnits = new();
	private readonly List<Vector2> _allyPosScratch = new();
	private readonly List<Vector2> _enemyPosScratch = new();
	private readonly List<Vector2> _mapRockObstacles = new();
	private readonly List<(Vector2 Pos, float Radius)> _mapObstacles = new();

	// Trạng thái 3 ô Vật phẩm mang vào trận
	private sealed class EquippedItemRuntime
	{
		public string ItemId;
		public ConsumableItemMeta Meta;
		public int UsesLeft = MaxUsesPerItemPerMatch;
		public float ActiveRemaining = 0f;
	}
	private readonly EquippedItemRuntime[] _equippedItems = new EquippedItemRuntime[4];
	private float _sharedItemCooldown = 0f;

	// Trạng thái trận đấu & nâng cấp
	private bool _matchEnded = false;
	private bool _isPaused = false;
	private bool _pausedByPauseModal = false;
	private bool _pausedByUpgradeDrawer = false;
	private bool _pausedByBranchPicker = false;
	private bool _pausedByTutorial = false;
	private bool _isTutorialMatch = false;

	private enum BattleTutorialStep
	{
		None = 0,
		PendingStart = 1,
		Step1_DeployUnit = 2,
		WaitForStep2 = 3,
		Step2_CameraMinimap = 4,
		WaitForStep3 = 5,
		Step3_MidFlagAndBase = 6,
		WaitForStep4Upgrade = 7,
		Step4_Upgrade = 8,
		WaitForStep5Items = 9,
		Step5_Items = 10,
		Completed = 11
	}

	private TutorialSpotlightOverlay _tutorialOverlay;
	private BattleTutorialStep _battleTutorialStep = BattleTutorialStep.None;
	private float _battleTutorialTimer = 0f;
	private bool _battleTutorialIsReplay = false;
	private Vector2 _battleTutorialCameraStartPos = Vector2.Zero;
	private bool _isUnlimitedMatchTime = false;
	private float _matchDurationTotal = 300f;
	private float _matchTimeRemaining = 300f;
	private float _matchElapsedSeconds = 0f;
	private bool _suddenDeathAnnounced = false;

	private int _allyMaxHp = 1500;
	private int _allyHp = 1500;
	private int _enemyMaxHp = 1500;
	private int _enemyHp = 1500;
	private CharacterProfile[] _enemyDefaultCharsCache;
	private readonly List<(BattleUnit unit, float score)> _autoTrackCandidatesCache = new(16);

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

	// 2v2 Idea 1: 2 cổng chợ độc lập mỗi phe (0 = chính Tây/Đông, 1 = phụ Bắc/Nam)
	private readonly int[] _allyGateHp = new int[2];
	private readonly int[] _enemyGateHp = new int[2];
	private int _allyGateMaxHp = 1200;
	private int _enemyGateMaxHp = 1200;
	private readonly bool[] _allyGateRuined = new bool[2];
	private readonly bool[] _enemyGateRuined = new bool[2];

	// 2v2 Idea 3: Đoàn Khách VIP diễu hành thông minh + dừng lại nghênh chiến chuẩn MOBA (Rồng / Tà Thần) kèm bộ chiêu thức riêng từng Boss
	private enum VipBehaviorState
	{
		Patrolling = 0,
		Engaged = 1,
		Disengaging = 2
	}

	private sealed class VipCaravanMember
	{
		public Node2D Root;
		public AnimatedSprite2D Sprite;
		public Panel GlowRing;
		public float AttackAnimTimer;
		public float AttackCooldown;
		public Vector2 FacingDir = Vector2.Right;
		public float FacingFlipCooldown;
		public Panel CrownNode;
		public float CrownBaseY;
		public ColorRect HpFill;
		public ColorRect ShieldFill;
		public float HpFillMaxW;
		public Label HpTextLabel;
		public int Hp;
		public int MaxHp;
		public bool IsLeader;
		public Vector2 LocalTrailOffset;
		public bool IsDead;
		public float HitFlashTimer;
	}

	private sealed class VipPendingSkillCast
	{
		public int SkillId; // 1 = Đập Gậy Trấn Chợ, 2 = Vũ Điệu Lụa Băng, 3 = Bão Lụa Xoáy
		public Vector2 CenterPos;
		public float Radius;
		public float Elapsed;
		public float Duration;
		public bool IsPullWave;
		public Color PrimaryColor;
		public VipSkillTelegraphNode VisualNode;
	}

	private const float VipArenaRadius = 295f;
	private const float VipEngageTriggerRadius = 225f;
	private const float VipDisengageTimeout = 5.0f;
	private const float VipDisengageDuration = 2.4f;

	private static readonly string[] VipMerchantNames = { "Ông Chủ VIP", "Đại Gia Chợ Phiên", "Thương Nhân Hoàng Kim" };
	private static readonly string[] VipMatriarchNames = { "Bà Trùm Lụa Là", "Bà Chủ Kim Hoàn", "Phú Bà Chợ Phiên" };
	private static readonly string[] VipEdgeNames = { "Tây Bắc", "Đông Bắc", "Tây Nam", "Đông Nam" };
	private readonly Random _vipRng = new();
	private float _vipNextSpawnTimer = 110f;
	private bool _vipActive = false;
	private float _vipCaptureProgress = 0f; // GIỮ cho sync cũ + tiến độ % máu thủ lĩnh VIP còn lại
	private int _vipArchetype = 0; // 0 = Đại Gia Chợ Phiên (Đấu sĩ nặng · Đập Gậy & Giáp Vàng), 1 = Bà Trùm Lụa Là (Pháp sư · Lụa Băng & Bão Lụa)
	private int _vipLastArchetype = -1;
	private int _vipDirIdx = 0;
	private int _vipLastDirIdx = -1;
	private int _vipNameIdx = 0;

	private VipBehaviorState _vipState = VipBehaviorState.Patrolling;
	private Vector2 _vipAnchorPos = Vector2.Zero;
	private Vector2 _vipFocusTargetPos = Vector2.Zero;
	private float _vipLastThreatTimer = 0f;
	private float _vipDisengageTimer = 0f;
	private float _vipDisengageHealAccum = 0f;
	private float _vipVisitPauseTimer = 0f;
	private int _vipVisitedStops = 0;
	private Vector2 _vipLastStopPos = Vector2.Zero;
	private Vector2 _vipCurrentGoal = Vector2.Zero;
	private float _vipSkill1Cooldown = 4.2f;
	private float _vipSkill2Cooldown = 9.5f;
	private int _vipSkill2ThresholdStage = 0;
	private int _vipLeaderShield = 0;
	private int _vipLeaderShieldMax = 220;
	private float _vipLeaderShieldTimer = 0f;
	private float _vipEscortFrenzyTimer = 0f;
	private VipArenaRingNode _vipArenaRing;
	private readonly List<VipPendingSkillCast> _vipPendingCasts = new();

	private string GetCurrentVipLeaderName()
	{
		string[] pool = _vipArchetype == 1 ? VipMatriarchNames : VipMerchantNames;
		return pool[Mathf.Abs(_vipNameIdx) % pool.Length];
	}

	private string GetCurrentVipLeaderFramesPath()
	{
		if (_vipArchetype == 1)
		{
			const string matriarchPath = "res://resources/sprite_frames/vip_matriarch_frames.tres";
			if (ResourceLoader.Exists(matriarchPath)) return matriarchPath;
		}
		const string leaderPath = "res://resources/sprite_frames/vip_leader_frames.tres";
		return ResourceLoader.Exists(leaderPath) ? leaderPath : "res://resources/sprite_frames/chu_tu_frames.tres";
	}

	private float ComputeFirstVipSpawnDelay()
	{
		if (_isUnlimitedMatchTime || _matchDurationTotal <= 0f)
		{
			return _vipRng.Next(95, 136);
		}
		// Xuất hiện trong khoảng 1/3 trận đến gần giữa trận (34%..48% thời lượng trận; trận 5 phút -> 102s..144s)
		int minSec = Mathf.Max(38, Mathf.RoundToInt(_matchDurationTotal * 0.34f));
		int maxSec = Mathf.Max(minSec + 10, Mathf.RoundToInt(_matchDurationTotal * 0.48f));
		return _vipRng.Next(minSec, maxSec + 1);
	}

	private float ComputeRespawnVipDelay() => _vipRng.Next(78, 97);
	private bool _vipAnnouncedCountdown = false;
	private bool _vipHasPendingPlan = false;
	private Vector2 _vipStartPos = Vector2.Zero;
	private Vector2 _vipMidWaypoint = Vector2.Zero;
	private Vector2 _vipEndPos = Vector2.Zero;
	private int _vipLegIndex = 0; // 0: góc xuất phát -> điểm trung tâm tính toán, 1: điểm trung tâm -> góc thoát
	private Vector2 _vipLeaderPos = Vector2.Zero;
	private Vector2 _vipMoveDir = Vector2.Right;
	private float _vipAttackTickAccum = 0f;
	private float _vipCounterAttackAccum = 0f;
	private readonly List<VipCaravanMember> _vipMembers = new();
	private Node2D _vipMarker;
	private Label _vipMarkerLabel;
	private float _vipPulseTime = 0f;

	// Buffs tạm thời từ Vật phẩm
	private float _buffRedBoostTimer = 0f;
	private float _buffWhiteBoostTimer = 0f;
	private float _buffSpawnCdTimer = 0f;
	private float _buffMoveSpeedTimer = 0f;
	private float _buffAttackSpeedTimer = 0f;
	private float _buffDamageTimer = 0f;
	private float _buffShieldTimer = 0f;
	private float _buffCashDoubleTimer = 0f;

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
		var westArm = GetParent()?.FindChild("CrossArm_West", true, false) as Path2D;
		var northArm = GetParent()?.FindChild("CrossArm_North", true, false) as Path2D;
		var eastArm = GetParent()?.FindChild("CrossArm_East", true, false) as Path2D;
		var southArm = GetParent()?.FindChild("CrossArm_South", true, false) as Path2D;
		bool hasCrossPaths = westArm?.Curve != null && northArm?.Curve != null && eastArm?.Curve != null && southArm?.Curve != null;

		var top = GetParent()?.FindChild("LanePath_Top", true, false) as Path2D;
		var bottom = GetParent()?.FindChild("LanePath_Bottom", true, false) as Path2D;
		Is2v2Mode = IsOnlinePvp
			? _realtime.ActiveTeamMode == TeamMode.Duo2v2 || (_realtime.ActivePlayers?.Count ?? 0) > 2
			: _data?.SelectedTeamMode == TeamMode.Duo2v2 || hasCrossPaths || (top != null && bottom != null);
		if (!Is2v2Mode) return;
		if (hasCrossPaths)
		{
			_dualLaneNav.ConfigureCrossArms(
				westArm.Curve,
				northArm.Curve,
				eastArm.Curve,
				southArm.Curve,
				MidFlagPos,
				DualLaneNavigation.DefaultCrossroadsHalfWidth);
		}
		else if (top?.Curve != null && bottom?.Curve != null)
		{
			_dualLaneNav.Configure(top.Curve, bottom.Curve, MidFlagPos.X, DualLaneNavigation.DefaultCrossroadsHalfWidth);
		}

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

	private int ResolveEffectiveSpawnBranch(bool isAlly, int ownerSlot)
	{
		int preferred = ownerSlot >= 0 ? (ownerSlot & 1) : 0;
		if (!HasCrossMap) return preferred;
		var ruined = isAlly ? _allyGateRuined : _enemyGateRuined;
		if (ruined[preferred] && !ruined[1 - preferred])
		{
			return 1 - preferred;
		}
		return preferred;
	}

	private void ConfigureDuoUnit(BattleUnit unit, int owner, int lane, bool isAlly, float initialProgress = 0f)
	{
		unit.ConfigureOwnership(owner, owner / 2 + 1, owner == LocalSlotIndex);
		unit.LaneIndex = lane;
		if (!HasDualLanes || unit.IsLooter) return;
		if (HasCrossMap)
		{
			int preferredBranch = owner & 1;
			int homeBranch = ResolveEffectiveSpawnBranch(isAlly, owner);
			int routeTargetLane = lane == 3 ? homeBranch : lane;
			// Nếu chợ chủ đã sập và đang xuất kích từ chợ đồng đội, đi chi viện sẽ đẩy thẳng mặt trận trước chợ đồng đội
			if (homeBranch != preferredBranch && routeTargetLane == 2)
			{
				routeTargetLane = homeBranch;
			}
			// Nếu mục tiêu cổng địch đã sập, tự chuyển sang cổng địch còn đứng
			if (routeTargetLane is 0 or 1)
			{
				var oppRuined = isAlly ? _enemyGateRuined : _allyGateRuined;
				if (oppRuined[routeTargetLane] && !oppRuined[1 - routeTargetLane])
				{
					routeTargetLane = 1 - routeTargetLane;
				}
			}
			var route = _dualLaneNav.GetCrossRoute(isAlly, homeBranch, routeTargetLane);
			int slotBucket = Mathf.PosMod(owner, _duoSpreadCursors.Length);
			float spread = CrossRoadSpreadOffsets[_duoSpreadCursors[slotBucket]++ % CrossRoadSpreadOffsets.Length];
			unit.ConfigureLanePath(route, lane, reverseDirection: false, initialProgress: initialProgress,
				lateralOffsetY: spread, footOffsetY: 86f);
		}
		else
		{
			unit.ConfigureLanePath(_dualLaneNav.GetCurve(lane), lane, !isAlly, initialProgress: initialProgress,
				lateralOffsetY: owner % 2 == 0 ? -12f : 12f);
		}
	}

	private Vector2 ResolveCrossMapHomeBasePos(bool isAlly, int ownerSlot)
	{
		int branch = HasCrossMap ? ResolveEffectiveSpawnBranch(isAlly, ownerSlot) : 0;
		bool useSecondary = HasCrossMap && branch == 1;
		if (isAlly)
		{
			return useSecondary && AllySecondaryBasePos != Vector2.Zero ? AllySecondaryBasePos : AllyBasePos;
		}
		return useSecondary && EnemySecondaryBasePos != Vector2.Zero ? EnemySecondaryBasePos : EnemyBasePos;
	}

	public void SetLocalSelectedLane(int laneIndex)
	{
		if (!Is2v2Mode || _matchEnded) return;
		int maxLane = HasCrossMap ? (_vipActive ? 3 : 2) : 1;
		LocalSelectedLane = Mathf.Clamp(laneIndex, 0, maxLane);
		if (_playerSlots[LocalSlotIndex] != null) _playerSlots[LocalSlotIndex].SelectedLane = LocalSelectedLane;
		MarkInput(LocalSlotIndex);
		_hud?.UpdateSelectedLane(LocalSelectedLane);
		_pinnedTargetReticle?.TriggerPulse();
		SyncPinnedTargetReticle(0f);
	}

	private Vector2? PingPosition(string type) => HasCrossMap
		? type switch
		{
			"push_top" => new Vector2(EnemyBasePos.X * 0.56f, EnemyBasePos.Y),
			"push_bottom" => new Vector2(EnemySecondaryBasePos.X, EnemySecondaryBasePos.Y * 0.56f),
			"defend_base" => (LocalSlotIndex & 1) == 1 && AllySecondaryBasePos != Vector2.Zero ? AllySecondaryBasePos : AllyBasePos,
			"all_out" => MidFlagPos,
			_ => null
		}
		: type switch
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
		_rokEmulateTouchFromMouse = ProjectSettings.GetSetting("input_devices/pointing/emulate_touch_from_mouse", false).AsBool();
		CacheMapRockObstacles();

		SpawnMarketBasesAndMidFlag();

		// Nếu bản đồ đang nhúng trong SubViewport làm nền preview (PreMatchPrepScreen / MatchLoadingScreen) thì chỉ dựng 2 Nhà Chợ, ẩn HUD & dừng logic
		if (GetViewport() is SubViewport)
		{
			SetProcess(false);
			return;
		}

		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		if (_data != null)
		{
			_data.GameplaySettingsChanged -= OnGameplaySettingsChanged;
			_data.GameplaySettingsChanged += OnGameplaySettingsChanged;
		}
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
		CancelRokUnitRedirect();
		if (_data != null)
		{
			_data.GameplaySettingsChanged -= OnGameplaySettingsChanged;
		}
		TacticalPingReceived -= OnTacticalPingForHud;
		StickerReceived -= OnStickerForHud;
		TeammateStatusChanged -= OnTeammateStatusForHud;
		_realtime?.SetBattleSceneAttached(false);
		UnbindRealtimeBattleEvents();
	}

	public override void _Process(double delta)
	{
		if (_matchEnded) return;
		float rawDt = Mathf.Min((float)delta, 0.1f);
		if (rawDt > 0f) StepBattleTutorial(rawDt);
		if (_isPaused && !IsOnlinePvp) return;
		float dt = rawDt;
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
				UpdateVipCaravan(PvpFixedStep);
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
			UpdateVipCaravan(dt);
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
		SyncPinnedTargetReticle(dt);
		UpdateAutoTrackCombatCamera(dt);
		UpdateRokUnitRedirect(dt);
	}

	private void OnGameplaySettingsChanged()
	{
		if (_camera != null)
		{
			_camera.DragSensitivity = _data?.CameraPanSensitivity ?? 1.0f;
		}
		_hud?.ApplyControlsOpacity(_data?.BattleControlsOpacity ?? 1.0f);
		bool compact = _data?.CompactUnitOverheadUi ?? false;
		for (int i = 0; i < _allyUnits.Count; i++)
		{
			if (IsInstanceValid(_allyUnits[i])) _allyUnits[i].ApplyOverheadDisplayPreference(compact);
		}
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			if (IsInstanceValid(_enemyUnits[i])) _enemyUnits[i].ApplyOverheadDisplayPreference(compact);
		}
		SyncPinnedTargetReticle(0f);
	}

	private void UpdateAutoTrackCombatCamera(float dt)
	{
		if (_data == null || !_data.AutoTrackCombatCamera || _camera == null || _matchEnded || _isPaused) return;
		double nowSec = Time.GetTicksMsec() / 1000.0;
		if (nowSec - _camera.LastManualInteractSec < 3.5) return;

		Vector2 sum = Vector2.Zero;
		int count = 0;

		// 1) Ưu tiên tối đa cụm giao tranh (tối đa 4 quân ta đang giao chiến hoặc cách địch <= 360px)
		for (int pass = 0; pass < 2 && count == 0; pass++)
		{
			bool preferLocalOnly = Is2v2Mode && pass == 0;
			for (int i = 0; i < _allyUnits.Count && count < 4; i++)
			{
				var u = _allyUnits[i];
				if (!IsInstanceValid(u) || u.IsDead) continue;
				if (preferLocalOnly && u.OwnerSlot != LocalSlotIndex) continue;
				bool inFight = false;
				for (int j = 0; j < _enemyUnits.Count; j++)
				{
					var e = _enemyUnits[j];
					if (IsInstanceValid(e) && !e.IsDead && u.GlobalPosition.DistanceSquaredTo(e.GlobalPosition) <= 360f * 360f)
					{
						inFight = true;
						break;
					}
				}
				if (inFight)
				{
					sum += u.GlobalPosition;
					count++;
				}
			}
		}

		// 2) Nếu đang ghim Săn Đoàn VIP thì bám theo thủ lĩnh/đoàn VIP
		if (count == 0 && Is2v2Mode && HasCrossMap && LocalSelectedLane == 3 && _vipActive)
		{
			var vipTarget = GetNearestAliveVipMember(MidFlagPos);
			if (vipTarget != null && IsInstanceValid(vipTarget.Root))
			{
				_camera.SmoothTrackToward(vipTarget.Root.Position, dt, 2.2f);
				return;
			}
		}

		// 3) Không có giao tranh sát thì bám theo mũi nhọn tiến xa nhất (tối đa 3 quân)
		if (count == 0)
		{
			var candidates = _autoTrackCandidatesCache;
			candidates.Clear();
			for (int i = 0; i < _allyUnits.Count; i++)
			{
				var u = _allyUnits[i];
				if (!IsInstanceValid(u) || u.IsDead) continue;
				if (Is2v2Mode && u.OwnerSlot != LocalSlotIndex) continue;
				float score = HasCrossMap ? u.PathProgress : u.GlobalPosition.X;
				candidates.Add((u, score));
			}
			if (candidates.Count == 0 && Is2v2Mode)
			{
				for (int i = 0; i < _allyUnits.Count; i++)
				{
					var u = _allyUnits[i];
					if (!IsInstanceValid(u) || u.IsDead) continue;
					float score = HasCrossMap ? u.PathProgress : u.GlobalPosition.X;
					candidates.Add((u, score));
				}
			}
			if (candidates.Count == 0) return;
			candidates.Sort((a, b) => b.score.CompareTo(a.score));
			int take = Mathf.Min(3, candidates.Count);
			for (int i = 0; i < take; i++)
			{
				sum += candidates[i].unit.GlobalPosition;
				count++;
			}
		}

		if (count > 0)
		{
			_camera.SmoothTrackToward(sum / count, dt, 2.2f);
		}
	}

	/// <summary>
	/// Xác định thế đánh chiến thuật cho từng quân (tham khảo StarCraft II / Liên Quân / Clash Royale / RoK):
	/// 0 = Đánh dọc đường (Attack-Move + dây xích bám làn), 1 = Thông minh (Tactical Hybrid mặc định), 2 = Đâm thẳng (Siege Rush + chống chết vô ích).
	/// </summary>
	private int ResolveUnitCombatMode(BattleUnit unit)
	{
		if (unit == null) return 1;
		// Lệnh Chi viện (lane 2) luôn chặn đánh địch bảo vệ Chợ nhà & Chợ đồng đội
		if (Is2v2Mode && HasCrossMap && unit.LaneIndex == 2) return 0;
		if (unit.ManualFocusBypassEnRoute) return 2;
		if (unit.IsAlly && (!Is2v2Mode || unit.OwnerSlot == LocalSlotIndex))
		{
			return _data != null ? Mathf.Clamp(_data.PinTargetBehaviorMode, 0, 2) : 1;
		}
		// AI địch & Bot đồng đội dùng chế độ Thông minh để biết tự vệ, dọn chặn cửa và dồn Chợ thấp máu
		return 1;
	}

	private bool ShouldUnitBypassMidRouteEnemies(BattleUnit unit) => ResolveUnitCombatMode(unit) == 2;

	public override void _Input(InputEvent @event)
	{
		if (_rokCandidateUnit == null && !_rokDragActive) return;

		if (@event is InputEventScreenTouch st && !st.Pressed)
		{
			if (!_rokUsingMouse && (_rokTouchIndex < 0 || st.Index == _rokTouchIndex))
			{
				FinishOrCancelRokPointer(st.Position);
			}
		}
		else if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && !mb.Pressed)
		{
			if (_rokUsingMouse || _rokEmulateTouchFromMouse)
			{
				FinishOrCancelRokPointer(mb.Position);
			}
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (_matchEnded || _isPaused || (_hud?.IsDragDeployActive == true))
		{
			if (_rokCandidateUnit != null || _rokDragActive) CancelRokUnitRedirect();
			return;
		}

		if (@event is InputEventScreenTouch st)
		{
			if (st.Pressed && _rokCandidateUnit == null)
			{
				TryBeginRokUnitHold(st.Position, touchIndex: st.Index, usingMouse: false);
			}
			return;
		}

		if (@event is InputEventScreenDrag sd)
		{
			if (!_rokUsingMouse && _rokCandidateUnit != null && sd.Index == _rokTouchIndex)
			{
				HandleRokPointerMove(sd.Position);
				if (_rokDragActive) GetViewport().SetInputAsHandled();
			}
			return;
		}

		if (_rokEmulateTouchFromMouse) return;

		if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
		{
			if (mb.Pressed && _rokCandidateUnit == null)
			{
				TryBeginRokUnitHold(mb.Position, touchIndex: -1, usingMouse: true);
			}
			return;
		}

		if (@event is InputEventMouseMotion mm && _rokUsingMouse && _rokCandidateUnit != null)
		{
			HandleRokPointerMove(mm.Position);
			if (_rokDragActive) GetViewport().SetInputAsHandled();
		}
	}

	private Vector2 ScreenToBattleWorld(Vector2 screenPos)
	{
		var vp = GetViewport();
		if (vp == null) return screenPos;
		return vp.GetCanvasTransform().AffineInverse() * screenPos;
	}

	private BattleUnit FindControllableAllyUnitAtWorld(Vector2 worldPos, float maxRadius = 128f)
	{
		BattleUnit best = null;
		float bestDistSq = maxRadius * maxRadius;
		for (int i = 0; i < _allyUnits.Count; i++)
		{
			var u = _allyUnits[i];
			if (!IsInstanceValid(u) || u.IsDead || u.IsLooter) continue;
			if (Is2v2Mode && u.OwnerSlot != LocalSlotIndex) continue;
			Vector2 bodyCenter = u.FootGlobalPosition + new Vector2(0f, -54f);
			float dSq = bodyCenter.DistanceSquaredTo(worldPos);
			if (dSq < bestDistSq)
			{
				bestDistSq = dSq;
				best = u;
			}
		}
		return best;
	}

	private void TryBeginRokUnitHold(Vector2 screenPos, int touchIndex, bool usingMouse)
	{
		// Nếu đang có quân được chọn từ thao tác Chạm-để-chọn trước đó: chạm vào bất kỳ mục tiêu nào sẽ ra lệnh ngay!
		if (IsInstanceValid(_rokSelectedUnit) && !_rokSelectedUnit.IsDead)
		{
			int quickLane = _hud?.HitTestUnitRedirectQuickTarget(screenPos) ?? -1;
			Vector2 tapWorld = ScreenToBattleWorld(screenPos);
			if (quickLane >= 0)
			{
				var chosen = _rokSelectedUnit;
				ClearRokSelectedUnit();
				ExecuteRokUnitRedirect(chosen, BuildRokLaneTarget(quickLane, tapWorld), broadcastNetwork: true);
				GetViewport().SetInputAsHandled();
				return;
			}

			var tappedOwn = FindControllableAllyUnitAtWorld(tapWorld, 118f);
			if (tappedOwn != null)
			{
				if (tappedOwn == _rokSelectedUnit)
				{
					// Chạm lại chính quân đó -> hủy chọn hoặc giữ kéo
					_rokCandidateUnit = tappedOwn;
					_rokTouchIndex = touchIndex;
					_rokUsingMouse = usingMouse;
					_rokDragActive = false;
					_rokHoldElapsed = 0f;
					_rokStartScreenPos = screenPos;
					_rokCurrentScreenPos = screenPos;
					return;
				}
				// Đổi sang chọn quân ta khác
				SelectRokUnit(tappedOwn);
				_rokCandidateUnit = tappedOwn;
				_rokTouchIndex = touchIndex;
				_rokUsingMouse = usingMouse;
				_rokDragActive = false;
				_rokHoldElapsed = 0f;
				_rokStartScreenPos = screenPos;
				_rokCurrentScreenPos = screenPos;
				return;
			}

			// Chạm vào mục tiêu bất kỳ trên sân (lính địch, Boss VIP, Chợ địch, điểm đường) để ra lệnh ngay cho quân đang chọn!
			var target = ResolveRokTargetForUnit(_rokSelectedUnit, screenPos);
			var cmdUnit = _rokSelectedUnit;
			ClearRokSelectedUnit();
			if (target.Kind != RokTargetKind.Cancel)
			{
				ExecuteRokUnitRedirect(cmdUnit, target, broadcastNetwork: true);
				GetViewport().SetInputAsHandled();
			}
			return;
		}

		Vector2 worldPos = ScreenToBattleWorld(screenPos);
		var hitUnit = FindControllableAllyUnitAtWorld(worldPos);
		if (hitUnit == null) return;

		_rokCandidateUnit = hitUnit;
		_rokTouchIndex = touchIndex;
		_rokUsingMouse = usingMouse;
		_rokDragActive = false;
		_rokHoldElapsed = 0f;
		_rokStartScreenPos = screenPos;
		_rokCurrentScreenPos = screenPos;
	}

	private void SelectRokUnit(BattleUnit unit)
	{
		if (!IsInstanceValid(unit) || unit.IsDead) return;
		_rokSelectedUnit = unit;
		_rokSelectedTimer = RokTapSelectDuration;
		EnsureRokRedirectOverlay();
		MarketMobile.Utils.MobileUiHelper.HapticLight();
		AudioManager.Instance?.PlaySliderPing();
		_hud?.ShowUnitRedirectQuickTargets(true, HasCrossMap, _vipActive);
	}

	private void ClearRokSelectedUnit()
	{
		_rokSelectedUnit = null;
		_rokSelectedTimer = 0f;
		if (!_rokDragActive)
		{
			_hud?.ShowUnitRedirectQuickTargets(false, HasCrossMap, _vipActive);
			if (IsInstanceValid(_rokRedirectOverlay)) _rokRedirectOverlay.HideOverlay();
		}
	}

	private void HandleRokPointerMove(Vector2 screenPos)
	{
		_rokCurrentScreenPos = screenPos;
		if (!_rokDragActive)
		{
			if (screenPos.DistanceTo(_rokStartScreenPos) > RokHoldMaxDriftPx)
			{
				CancelRokUnitRedirect(keepSelected: true);
			}
			return;
		}
		RefreshRokResolvedTarget();
	}

	private void FinishOrCancelRokPointer(Vector2 screenPos)
	{
		_rokCurrentScreenPos = screenPos;
		if (_rokDragActive && IsInstanceValid(_rokCandidateUnit) && !_rokCandidateUnit.IsDead)
		{
			RefreshRokResolvedTarget();
			var unit = _rokCandidateUnit;
			var resolved = _rokResolvedTarget;
			CancelRokUnitRedirect(keepSelected: false);
			if (resolved.Kind != RokTargetKind.Cancel)
			{
				ExecuteRokUnitRedirect(unit, resolved, broadcastNetwork: true);
			}
			return;
		}

		// Chạm nhanh (< 0.13s, không kéo) vào 1 quân đang di chuyển -> Bật chế độ Chạm-chọn kiểu Rise of Kingdoms!
		if (!_rokDragActive && IsInstanceValid(_rokCandidateUnit) && !_rokCandidateUnit.IsDead
			&& screenPos.DistanceTo(_rokStartScreenPos) <= 28f)
		{
			var tapped = _rokCandidateUnit;
			bool wasSameSelected = _rokSelectedUnit == tapped;
			CancelRokUnitRedirect(keepSelected: false);
			if (!wasSameSelected)
			{
				SelectRokUnit(tapped);
			}
			return;
		}

		CancelRokUnitRedirect(keepSelected: true);
	}

	private void CancelRokUnitRedirect(bool keepSelected = false)
	{
		bool wasDrag = _rokDragActive;
		_rokCandidateUnit = null;
		_rokTouchIndex = -1;
		_rokUsingMouse = false;
		_rokDragActive = false;
		_rokHoldElapsed = 0f;
		if (!keepSelected)
		{
			_rokSelectedUnit = null;
			_rokSelectedTimer = 0f;
		}
		if (wasDrag && _camera != null)
		{
			_camera.IsPanLocked = false;
		}
		if (!IsInstanceValid(_rokSelectedUnit) || _rokSelectedUnit.IsDead)
		{
			_hud?.ShowUnitRedirectQuickTargets(false, HasCrossMap, _vipActive);
			if (IsInstanceValid(_rokRedirectOverlay))
			{
				_rokRedirectOverlay.HideOverlay();
			}
		}
	}

	private void EnsureRokRedirectOverlay()
	{
		if (IsInstanceValid(_rokRedirectOverlay)) return;
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		_rokRedirectOverlay = new RokRedirectOverlay
		{
			Name = "RokRedirectOverlay",
			Visible = false,
			ZAsRelative = false,
			ZIndex = 2850
		};
		parent.AddChild(_rokRedirectOverlay);
	}

	private void UpdateRokUnitRedirect(float dt)
	{
		if (_rokSelectedUnit != null)
		{
			_rokSelectedTimer -= dt;
			if (!IsInstanceValid(_rokSelectedUnit) || _rokSelectedUnit.IsDead || _rokSelectedTimer <= 0f || _matchEnded || _isPaused)
			{
				ClearRokSelectedUnit();
			}
			else if (_rokCandidateUnit == null && !_rokDragActive)
			{
				EnsureRokRedirectOverlay();
				_rokRedirectOverlay?.ShowSelectedUnitRing(dt, _rokSelectedUnit.FootGlobalPosition, _rokSelectedUnit.DisplayName);
			}
		}

		if (_rokCandidateUnit == null) return;
		if (!IsInstanceValid(_rokCandidateUnit) || _rokCandidateUnit.IsDead || _matchEnded || _isPaused)
		{
			CancelRokUnitRedirect();
			return;
		}

		// Bảo vệ chống kẹt nếu chuột đã thả ngoài cửa sổ
		if ((_rokUsingMouse || _rokEmulateTouchFromMouse) && !Input.IsMouseButtonPressed(MouseButton.Left))
		{
			FinishOrCancelRokPointer(_rokCurrentScreenPos);
			return;
		}

		EnsureRokRedirectOverlay();
		if (!_rokDragActive)
		{
			_rokHoldElapsed += dt;
			float progress = Mathf.Clamp(_rokHoldElapsed / RokHoldActivateSeconds, 0f, 1f);
			if (progress >= 0.25f)
			{
				_rokRedirectOverlay?.ShowHoldProgress(_rokCandidateUnit.FootGlobalPosition, progress);
			}
			if (_rokHoldElapsed >= RokHoldActivateSeconds)
			{
				_rokDragActive = true;
				_rokSelectedUnit = null;
				_rokSelectedTimer = 0f;
				if (_camera != null)
				{
					_camera.IsPanLocked = true;
					_camera.CancelActiveDrag();
				}
				MarketMobile.Utils.MobileUiHelper.HapticMedium();
				AudioManager.Instance?.PlaySliderPing();
				_hud?.ShowUnitRedirectQuickTargets(true, HasCrossMap, _vipActive);
				RefreshRokResolvedTarget();
			}
			return;
		}

		RefreshRokResolvedTarget();
		_rokRedirectOverlay?.ShowActiveArrow(
			dt,
			_rokCandidateUnit.FootGlobalPosition,
			_rokResolvedTarget.WorldPos,
			_rokResolvedTarget.Accent,
			_rokResolvedTarget.Label,
			_rokResolvedTarget.Kind != RokTargetKind.Cancel && _rokResolvedTarget.Kind != RokTargetKind.RallyPoint);
	}

	private void RefreshRokResolvedTarget()
	{
		if (!IsInstanceValid(_rokCandidateUnit)) return;
		_rokResolvedTarget = ResolveRokTargetForUnit(_rokCandidateUnit, _rokCurrentScreenPos);
	}

	private RokResolvedTarget ResolveRokTargetForUnit(BattleUnit subjectUnit, Vector2 screenPos)
	{
		Vector2 worldPos = ScreenToBattleWorld(screenPos);
		Vector2 unitFoot = subjectUnit.FootGlobalPosition;
		Vector2 unitCenter = unitFoot + new Vector2(0f, -54f);

		// 1) Kiểm tra thanh mục tiêu nhanh phía trên (dùng cho chợ địch/đồng đội ngoài khung hình)
		int quickLane = _hud?.HitTestUnitRedirectQuickTarget(screenPos) ?? -1;
		if (quickLane >= 0)
		{
			return BuildRokLaneTarget(quickLane, worldPos);
		}

		// 2) Thả ngay trên người quân đang chọn -> hủy lệnh
		if (worldPos.DistanceTo(unitCenter) < 52f || worldPos.DistanceTo(unitFoot) < 48f)
		{
			return new RokResolvedTarget
			{
				Kind = RokTargetKind.Cancel,
				WorldPos = unitFoot,
				LaneIndex = -1,
				Label = "Thả để hủy",
				Accent = new Color(0.74f, 0.80f, 0.84f, 0.92f)
			};
		}

		// 3) Đoàn Khách VIP trên sân
		if (_vipActive)
		{
			var vip = GetNearestAliveVipMember(worldPos);
			if (vip != null && IsInstanceValid(vip.Root) && vip.Root.Position.DistanceTo(worldPos) <= 200f)
			{
				return new RokResolvedTarget
				{
					Kind = RokTargetKind.VipCaravan,
					WorldPos = vip.Root.Position,
					LaneIndex = 3,
					Label = $"Săn {GetCurrentVipLeaderName()}",
					Accent = new Color(1f, 0.88f, 0.28f, 1f)
				};
			}
		}

		// 4) Đích danh 1 quân địch đang đi trên đường
		BattleUnit bestFoe = null;
		float bestFoeDistSq = 132f * 132f;
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var foe = _enemyUnits[i];
			if (!IsInstanceValid(foe) || foe.IsDead || !foe.IsTargetableByUnit(subjectUnit)) continue;
			float dSq = (foe.FootGlobalPosition + new Vector2(0f, -46f)).DistanceSquaredTo(worldPos);
			if (dSq < bestFoeDistSq)
			{
				bestFoeDistSq = dSq;
				bestFoe = foe;
			}
		}
		if (bestFoe != null)
		{
			return new RokResolvedTarget
			{
				Kind = RokTargetKind.EnemyUnit,
				WorldPos = bestFoe.FootGlobalPosition,
				LaneIndex = -1,
				EnemyUnit = bestFoe,
				Label = $"Đánh {bestFoe.DisplayName}",
				Accent = new Color(1f, 0.42f, 0.28f, 1f)
			};
		}

		// 5) Cổng Chợ Địch 0 / 1 & Chợ Đồng Đội (2v2 CrossMap)
		if (HasCrossMap)
		{
			if (!_enemyGateRuined[0] && EnemyBasePos.DistanceTo(worldPos) <= 245f)
			{
				return BuildRokLaneTarget(0, EnemyBasePos);
			}
			if (!_enemyGateRuined[1] && EnemySecondaryBasePos != Vector2.Zero && EnemySecondaryBasePos.DistanceTo(worldPos) <= 245f)
			{
				return BuildRokLaneTarget(1, EnemySecondaryBasePos);
			}
			if (Is2v2Mode)
			{
				Vector2 matePos = ResolveCrossMapHomeBasePos(isAlly: true, LocalSlotIndex ^ 1);
				if (matePos.DistanceTo(worldPos) <= 245f)
				{
					return BuildRokLaneTarget(2, matePos);
				}
			}
		}
		else if (EnemyBasePos.DistanceTo(worldPos) <= 245f)
		{
			return new RokResolvedTarget
			{
				Kind = RokTargetKind.LaneGate,
				WorldPos = EnemyBasePos,
				LaneIndex = 0,
				Label = "Công Chợ Địch",
				Accent = new Color(1f, 0.42f, 0.28f, 1f)
			};
		}

		// 6) Điểm tập kết chiến thuật tự do trên sân (kiểu Rise of Kingdoms)
		Vector2 clamped = worldPos;
		if (_camera != null)
		{
			Rect2 bounds = _camera.GetMapBounds();
			if (bounds.Size.X > 10f && bounds.Size.Y > 10f)
			{
				clamped = new Vector2(
					Mathf.Clamp(worldPos.X, bounds.Position.X + 70f, bounds.End.X - 70f),
					Mathf.Clamp(worldPos.Y, bounds.Position.Y + 70f, bounds.End.Y - 70f));
			}
		}
		clamped = ResolveObstaclePushOut(clamped, actorRadius: 36f);
		return new RokResolvedTarget
		{
			Kind = RokTargetKind.RallyPoint,
			WorldPos = clamped,
			LaneIndex = -1,
			Label = "Di chuyển đến đây",
			Accent = new Color(0.42f, 0.94f, 1f, 1f)
		};
	}

	private RokResolvedTarget BuildRokLaneTarget(int laneIdx, Vector2 fallbackPos)
	{
		if (laneIdx == 3)
		{
			var vip = GetNearestAliveVipMember(MidFlagPos);
			return new RokResolvedTarget
			{
				Kind = RokTargetKind.VipCaravan,
				WorldPos = vip != null && IsInstanceValid(vip.Root) ? vip.Root.Position : fallbackPos,
				LaneIndex = 3,
				Label = $"Săn {GetCurrentVipLeaderName()}",
				Accent = new Color(1f, 0.88f, 0.28f, 1f)
			};
		}
		if (laneIdx == 2)
		{
			Vector2 matePos = ResolveCrossMapHomeBasePos(isAlly: true, LocalSlotIndex ^ 1);
			string mateName = GetGateOwnerLabel(true, (LocalSlotIndex ^ 1) & 1, shortName: true);
			return new RokResolvedTarget
			{
				Kind = RokTargetKind.LaneGate,
				WorldPos = fallbackPos == Vector2.Zero ? matePos : fallbackPos,
				LaneIndex = 2,
				Label = $"Chi viện {mateName}",
				Accent = new Color(0.32f, 0.96f, 0.78f, 1f)
			};
		}
		int gate = Mathf.Clamp(laneIdx, 0, 1);
		Vector2 gatePos = gate == 1 && EnemySecondaryBasePos != Vector2.Zero ? EnemySecondaryBasePos : EnemyBasePos;
		string enemyName = HasCrossMap ? GetGateOwnerLabel(false, gate, shortName: true) : "Chợ Địch";
		return new RokResolvedTarget
		{
			Kind = RokTargetKind.LaneGate,
			WorldPos = fallbackPos == Vector2.Zero ? gatePos : fallbackPos,
			LaneIndex = gate,
			Label = $"Công {enemyName}",
			Accent = new Color(1f, 0.42f, 0.28f, 1f)
		};
	}

	private void ExecuteRokUnitRedirect(BattleUnit unit, RokResolvedTarget target, bool broadcastNetwork)
	{
		if (!IsInstanceValid(unit) || unit.IsDead) return;
		if (Is2v2Mode && unit.IsAlly && unit.OwnerSlot == LocalSlotIndex) MarkInput(LocalSlotIndex);

		unit.ClearManualOrder();
		Vector2 ripplePos = target.WorldPos;
		string orderKind = "rally";

		switch (target.Kind)
		{
			case RokTargetKind.EnemyUnit when IsInstanceValid(target.EnemyUnit) && !target.EnemyUnit.IsDead:
				unit.FocusEnemyTarget = target.EnemyUnit;
				unit.ManualFocusBypassEnRoute = true;
				unit.ManualDisengageTimer = 2.2f;
				ripplePos = target.EnemyUnit.FootGlobalPosition;
				orderKind = "enemy_unit";
				break;

			case RokTargetKind.VipCaravan:
				unit.LaneIndex = 3;
				unit.ManualFocusBypassEnRoute = false;
				unit.ManualDisengageTimer = 2.2f; // Bứt thoát đám đông hiện tại kiểu Rise of Kingdoms rồi săn VIP theo thế đánh đã chọn
				orderKind = "vip";
				break;

			case RokTargetKind.LaneGate:
				RebindUnitToLaneRoute(unit, target.LaneIndex, allowMidWaypoint: true);
				unit.ManualFocusBypassEnRoute = false;
				unit.ManualDisengageTimer = target.LaneIndex == 2 ? 1.4f : 2.2f; // Bứt thoát dứt khoát khỏi giao tranh cũ, sau đó tuân thủ thế đánh (0/1/2)
				orderKind = "lane";
				break;

			case RokTargetKind.RallyPoint:
				unit.ManualRallyPoint = target.WorldPos;
				unit.ManualFocusBypassEnRoute = false;
				unit.ManualDisengageTimer = 2.4f;
				orderKind = "rally";
				break;

			default:
				return;
		}

		if (unit.IsAlly && (!Is2v2Mode || unit.OwnerSlot == LocalSlotIndex))
		{
			MarketMobile.Utils.MobileUiHelper.HapticMedium();
			AudioManager.Instance?.PlaySliderPing();
			SpawnFloatingText($"→ {target.Label}", unit.GlobalPosition + new Vector2(0f, -154f), target.Accent);
			SpawnOrderRipple(ripplePos, target.Accent);
		}

		if (broadcastNetwork && IsOnlinePvp && unit.NetUnitId > 0)
		{
			var payload = new Dictionary<string, object>
			{
				["netId"] = unit.NetUnitId,
				["orderKind"] = orderKind,
				["laneIdx"] = target.LaneIndex,
				["targetNetId"] = target.EnemyUnit?.NetUnitId ?? 0,
				["x"] = target.WorldPos.X,
				["y"] = target.WorldPos.Y
			};
			if (Is2v2Mode) payload["ownerSlot"] = LocalSlotIndex;
			_realtime.SendBattleAction("redirect_unit", payload);
		}
	}

	private void RebindUnitToLaneRoute(BattleUnit unit, int targetLane, bool allowMidWaypoint)
	{
		if (!IsInstanceValid(unit) || unit.IsLooter) return;
		unit.LaneIndex = Mathf.Clamp(targetLane, 0, HasCrossMap ? 3 : 1);
		if (!HasDualLanes) return;

		if (HasCrossMap)
		{
			int owner = unit.OwnerSlot >= 0 ? unit.OwnerSlot : (unit.IsAlly ? 0 : 2);
			int preferredBranch = owner & 1;
			int homeBranch = ResolveEffectiveSpawnBranch(unit.IsAlly, owner);
			int routeTargetLane = targetLane == 3 ? homeBranch : targetLane;
			if (homeBranch != preferredBranch && routeTargetLane == 2) routeTargetLane = homeBranch;
			if (routeTargetLane is 0 or 1)
			{
				var oppRuined = unit.IsAlly ? _enemyGateRuined : _allyGateRuined;
				if (oppRuined[routeTargetLane] && !oppRuined[1 - routeTargetLane]) routeTargetLane = 1 - routeTargetLane;
			}
			var route = _dualLaneNav.GetCrossRoute(unit.IsAlly, homeBranch, routeTargetLane);
			if (!unit.RebindLaneCurveFromCurrentPos(route, targetLane, reverseDirection: false, maxDirectSnapDist: 185f, footOffsetY: 86f))
			{
				if (allowMidWaypoint && unit.FootGlobalPosition.DistanceTo(MidFlagPos) > 120f)
				{
					// Hành quân ngược về Ngã Tư trên mặt đường rồi mới rẽ sang nhánh mới (không cắt ngang bãi cỏ!)
					unit.ManualRallyPoint = MidFlagPos;
					unit.PendingRebindLane = targetLane;
				}
				else
				{
					// Đã ở sát Ngã Tư: gắn thẳng vào đường cong mới
					unit.RebindLaneCurveFromCurrentPos(route, targetLane, reverseDirection: false, maxDirectSnapDist: 9999f, footOffsetY: 86f);
				}
			}
		}
		else
		{
			var curve = _dualLaneNav.GetCurve(targetLane);
			unit.RebindLaneCurveFromCurrentPos(curve, targetLane, reverseDirection: !unit.IsAlly, maxDirectSnapDist: 9999f, footOffsetY: 0f);
		}
	}

	private void SpawnOrderRipple(Vector2 worldPos, Color accent)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var ripple = new OrderConfirmRipple(accent)
		{
			Position = worldPos,
			ZAsRelative = false,
			ZIndex = 2780
		};
		parent.AddChild(ripple);
	}

	private bool TryStepManualUnitOrder(
		BattleUnit unit,
		float dt,
		float moveSpeedMult,
		float damageMult,
		float atkSpeedMult,
		float foeTakenMult,
		float enemyBaseFrontX,
		Action<BattleUnit, int> onAttackUnit,
		Action<int> onAttackBase)
	{
		if (unit.FocusEnemyTarget != null)
		{
			var focus = unit.FocusEnemyTarget;
			if (!IsInstanceValid(focus) || focus.IsDead || !focus.IsTargetableByUnit(unit))
			{
				unit.FocusEnemyTarget = null;
				unit.ManualFocusBypassEnRoute = false;
				unit.ProjectPathProgressToCurrentPos();
				return false;
			}

			float distToFocus = unit.FootGlobalPosition.DistanceTo(focus.FootGlobalPosition);
			if (distToFocus <= unit.AttackRange)
			{
				unit.StepUnit(dt, moveSpeedMult, damageMult, focus, enemyBaseFrontX, onAttackUnit, onAttackBase, atkSpeedMult);
				return true;
			}

			Vector2 rawDir = (focus.FootGlobalPosition - unit.FootGlobalPosition).Normalized();
			Vector2 safeDir = ComputeObstacleAvoidanceDir(unit.FootGlobalPosition, rawDir, actorRadius: 38f);
			Vector2 goalPos = unit.FootGlobalPosition + safeDir * distToFocus;
			unit.StepTowardWorldPoint(dt, moveSpeedMult, goalPos, Mathf.Max(48f, unit.AttackRange * 0.88f));
			Vector2 cleared = ResolveObstaclePushOut(unit.FootGlobalPosition, actorRadius: 34f);
			Vector2 deltaFix = cleared - unit.FootGlobalPosition;
			if (deltaFix.LengthSquared() > 0.25f) unit.GlobalPosition += deltaFix;
			return true;
		}

		if (unit.ManualRallyPoint.HasValue)
		{
			Vector2 rally = unit.ManualRallyPoint.Value;
			float dist = unit.FootGlobalPosition.DistanceTo(rally);
			if (dist <= 56f)
			{
				unit.ManualRallyPoint = null;
				if (unit.PendingRebindLane.HasValue)
				{
					int nextLane = unit.PendingRebindLane.Value;
					unit.PendingRebindLane = null;
					RebindUnitToLaneRoute(unit, nextLane, allowMidWaypoint: false);
					unit.ManualFocusBypassEnRoute = false;
				}
				else
				{
					unit.ManualFocusBypassEnRoute = false;
					unit.ProjectPathProgressToCurrentPos();
				}
				return false;
			}

			Vector2 rawDir = (rally - unit.FootGlobalPosition).Normalized();
			Vector2 safeDir = ComputeObstacleAvoidanceDir(unit.FootGlobalPosition, rawDir, actorRadius: 38f);
			Vector2 goalPos = unit.FootGlobalPosition + safeDir * dist;
			unit.StepTowardWorldPoint(dt, moveSpeedMult, goalPos, stopDistance: 44f);
			Vector2 cleared = ResolveObstaclePushOut(unit.FootGlobalPosition, actorRadius: 34f);
			Vector2 deltaFix = cleared - unit.FootGlobalPosition;
			if (deltaFix.LengthSquared() > 0.25f) unit.GlobalPosition += deltaFix;
			return true;
		}

		return false;
	}

	private void EnsurePinnedTargetReticle()
	{
		if (!Is2v2Mode || !HasCrossMap) return;
		if (IsInstanceValid(_pinnedTargetReticle)) return;
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		_pinnedTargetReticle = new PinnedTargetReticle
		{
			Name = "PinnedTargetReticle",
			Visible = false,
			ZAsRelative = false,
			ZIndex = 2750
		};
		parent.AddChild(_pinnedTargetReticle);
	}

	private void SyncPinnedTargetReticle(float dt)
	{
		if (!Is2v2Mode || !HasCrossMap || !(_data?.ShowPinnedTargetMarker ?? true) || _matchEnded)
		{
			if (IsInstanceValid(_pinnedTargetReticle)) _pinnedTargetReticle.Visible = false;
			return;
		}
		EnsurePinnedTargetReticle();
		if (!IsInstanceValid(_pinnedTargetReticle)) return;

		Vector2 targetPos;
		string badge;
		Color accent;
		if (LocalSelectedLane == 3)
		{
			if (!_vipActive)
			{
				_pinnedTargetReticle.Visible = false;
				return;
			}
			var vipTarget = GetNearestAliveVipMember(MidFlagPos);
			if (vipTarget == null || !IsInstanceValid(vipTarget.Root))
			{
				_pinnedTargetReticle.Visible = false;
				return;
			}
			targetPos = vipTarget.Root.Position + new Vector2(0f, -20f);
			badge = "GHIM · SĂN VIP";
			accent = new Color(1f, 0.88f, 0.28f, 1f);
		}
		else if (LocalSelectedLane == 2)
		{
			targetPos = ResolveCrossMapHomeBasePos(isAlly: true, LocalSlotIndex ^ 1) + new Vector2(0f, -40f);
			badge = "GHIM · CHI VIỆN";
			accent = new Color(0.32f, 0.96f, 0.78f, 1f);
		}
		else
		{
			int gateIdx = Mathf.Clamp(LocalSelectedLane, 0, 1);
			if (_enemyGateRuined[gateIdx] && !_enemyGateRuined[1 - gateIdx])
			{
				gateIdx = 1 - gateIdx;
			}
			targetPos = (gateIdx == 1 && EnemySecondaryBasePos != Vector2.Zero ? EnemySecondaryBasePos : EnemyBasePos)
				+ new Vector2(0f, -40f);
			int stanceMode = _data != null ? Mathf.Clamp(_data.PinTargetBehaviorMode, 0, 2) : 1;
			badge = stanceMode switch
			{
				0 => "GHIM · ĐÁNH DỌC ĐƯỜNG",
				2 => "GHIM · ĐÂM THẲNG",
				_ => "GHIM · THÔNG MINH"
			};
			accent = stanceMode == 2
				? new Color(1f, 0.56f, 0.22f, 1f)
				: (stanceMode == 1 ? new Color(1f, 0.78f, 0.30f, 1f) : new Color(1f, 0.42f, 0.30f, 1f));
		}

		_pinnedTargetReticle.Visible = true;
		_pinnedTargetReticle.Position = targetPos;
		_pinnedTargetReticle.UpdateVisual(dt, badge, accent);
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
		_camera.EnableZoom = true;
		_camera.DragSensitivity = _data?.CameraPanSensitivity ?? 1.0f;
		if (HasCrossMap)
		{
			// Bản đồ 2v2 Dấu Cộng 4 hướng: mở rộng biên độ zoom xa để bao quát toàn bộ Ngã Tư & cả 4 nhánh + kéo tự do 2 chiều
			_camera.StartFocus = BattleCamera.InitialFocusMode.MapCenter;
			_camera.LockVerticalAxis = false;
			_camera.MinZoom = 0.34f;
			_camera.MaxZoom = 1.35f;
			_camera.FixedZoom = 0.62f;
			_camera.WheelZoomStep = 0.10f;
		}
		else
		{
			_camera.StartFocus = BattleCamera.InitialFocusMode.LeftCenter;
			_camera.MinZoom = 0.80f;
			_camera.MaxZoom = 1.28f;
			_camera.FixedZoom = 1.0f;
		}
		CallDeferred(nameof(SnapCameraToAllyBase));
	}

	private void SnapCameraToAllyBase()
	{
		if (_camera == null) return;
		_camera.ReapplyCameraConfiguration();
		Rect2 bounds = _camera.GetMapBounds();
		if (HasCrossMap)
		{
			// Khởi đầu ở góc nhìn bao quát giữa Chợ nhà của người chơi và Ngã Tư Chợ Giữa
			Vector2 myHome = (LocalSlotIndex & 1) == 1 && AllySecondaryBasePos != Vector2.Zero ? AllySecondaryBasePos : AllyBasePos;
			_camera.SnapTo(MidFlagPos.Lerp(myHome, 0.36f));
			_hud?.Minimap?.ConfigureBounds(bounds, AllyBasePos, EnemyBasePos, MidFlagPos);
			_hud?.Minimap?.ConfigureCrossMap(
				_dualLaneNav.WestArm,
				_dualLaneNav.NorthArm,
				_dualLaneNav.EastArm,
				_dualLaneNav.SouthArm,
				AllySecondaryBasePos,
				EnemySecondaryBasePos);
			return;
		}
		float focusX = !ExistingAllyBasePath.IsEmpty ? (AllyBasePos.X + 260f) : bounds.Position.X;
		_camera.SnapTo(new Vector2(focusX, AllyBasePos.Y));
		_hud?.Minimap?.ConfigureBounds(bounds, AllyBasePos, EnemyBasePos, MidFlagPos);
		if (HasDualLanes)
			_hud?.Minimap?.ConfigureDualLanes(_dualLaneNav.TopCurve, _dualLaneNav.BottomCurve);
	}

	private void CacheMapRockObstacles()
	{
		_mapRockObstacles.Clear();
		_mapObstacles.Clear();
		if (_entitiesHost == null) return;
		foreach (Node child in _entitiesHost.GetChildren())
		{
			if (child is Node2D n2 && n2.Visible)
			{
				string nm = n2.Name.ToString();
				bool isRock = nm.Contains("Rock", StringComparison.OrdinalIgnoreCase);
				bool isBamboo = nm.Contains("Bamboo", StringComparison.OrdinalIgnoreCase);
				bool isTreeOrBush = nm.Contains("Tree", StringComparison.OrdinalIgnoreCase)
					|| nm.Contains("Bush", StringComparison.OrdinalIgnoreCase);
				if (isRock || isBamboo || isTreeOrBush)
				{
					Vector2 pos = n2.GlobalPosition;
					float radius = isBamboo ? 112f : (isRock ? 98f : 94f);
					_mapRockObstacles.Add(pos);
					_mapObstacles.Add((pos, radius));
				}
			}
			else if (child is TileMapLayer propLayer && propLayer.Visible &&
				propLayer.Name.ToString().Contains("Prop", StringComparison.OrdinalIgnoreCase))
			{
				foreach (Vector2I cell in propLayer.GetUsedCells())
				{
					Vector2 pos = propLayer.ToGlobal(propLayer.MapToLocal(cell));
					_mapRockObstacles.Add(pos);
					_mapObstacles.Add((pos, 72f));
				}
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

		// 2b. Chợ phụ hướng Bắc (Đội Ta) & hướng Nam (Đội Địch) trên bản đồ 2v2 Dấu Cộng 4 hướng
		if (!ExistingAllySecondaryBasePath.IsEmpty)
		{
			_allySecondaryBaseNode = GetNodeOrNull<Node2D>(ExistingAllySecondaryBasePath);
			if (_allySecondaryBaseNode != null)
			{
				(_allySecondaryWorldHpBar, _allySecondaryWorldLvLabel, _allySecondaryAmmoVisual) =
					AttachBaseOverheadWidget(_allySecondaryBaseNode, "Chợ Bắc · Lv1", isAlly: true);
			}
		}
		if (!ExistingEnemySecondaryBasePath.IsEmpty)
		{
			_enemySecondaryBaseNode = GetNodeOrNull<Node2D>(ExistingEnemySecondaryBasePath);
			if (_enemySecondaryBaseNode != null)
			{
				(_enemySecondaryWorldHpBar, _enemySecondaryWorldLvLabel, _enemySecondaryAmmoVisual) =
					AttachBaseOverheadWidget(_enemySecondaryBaseNode, "Chợ Nam · Lv1", isAlly: false);
			}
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

		// 4. Cờ Sạp Trung Tâm ở giữa đường (đồng bộ chiều sâu 2.5D theo chân cột cờ)
		_midFlagVisual = new MidFlagVisual
		{
			Name = "MidCaptureFlag",
			Position = MidFlagPos,
			ZAsRelative = false,
			ZIndex = MapPropOccluder.ComputeDepthZ(MidFlagPos.Y)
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
				ZAsRelative = false,
				ZIndex = MapPropOccluder.ComputeDepthZ(doorPos.Y)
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
			ZIndex = 2940,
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
		_hud.CharacterSlotDraggedToLane += OnCharacterSlotDraggedToLane;
		_hud.ItemSlotPressed += OnItemSlotPressed;
		_hud.UpgradePressed += OnUpgradePressed;
		_hud.DefenseBranchSelected += OnDefenseBranchSelected;
		_hud.DefenseBranchModalClosed += OnDefenseBranchModalClosed;
		_hud.MinimapWorldRequested += pos =>
		{
			_camera?.PanTo(pos, 0.14f);
			OnBattleTutorialCameraUsed();
		};
		_hud.UpgradeDrawerOpened += OnBattleTutorialUpgradeDrawerOpened;
		_hud.UpgradeDrawerToggled += OnUpgradeDrawerToggled;
		_hud.PauseModalToggled += OnPauseModalToggled;
		_hud.SetBattleModeOnlinePvp(IsOnlinePvp);
		_hud.SetReplayTutorialButtonVisible(false);
		_hud.EdgeAlertFocusRequested += pos => _camera?.PanTo(pos, 0.36f);
		_hud.CameraPanLockChanged += locked =>
		{
			if (_camera == null) return;
			_camera.IsPanLocked = locked;
			if (locked) _camera.CancelActiveDrag();
		};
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

		_hud.Configure2v2Mode(Is2v2Mode, HasDualLanes, LocalSelectedLane, HasCrossMap);
		_hud.ApplyControlsOpacity(_data?.BattleControlsOpacity ?? 1.0f);
		if (Is2v2Mode)
		{
			Sync2v2TargetNamesToHud();
		}
		if (HasCrossMap)
		{
			_hud.Minimap?.ConfigureCrossMap(
				_dualLaneNav.WestArm,
				_dualLaneNav.NorthArm,
				_dualLaneNav.EastArm,
				_dualLaneNav.SouthArm,
				AllySecondaryBasePos,
				EnemySecondaryBasePos);
		}
		else if (HasDualLanes)
		{
			_hud.Minimap?.ConfigureDualLanes(_dualLaneNav.TopCurve, _dualLaneNav.BottomCurve);
		}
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
				: (i < fallbackItems.Length ? fallbackItems[i] : null);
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
		_pausedByPauseModal = false;
		_pausedByUpgradeDrawer = false;
		_pausedByBranchPicker = false;
		_pausedByTutorial = false;
		_isTutorialMatch = false;
		bool isCustom = _data != null && _data.SelectedPlayType == PlayMatchType.Custom;
		// Chuẩn MOBA (Liên Quân): Thường / Xếp hạng / Đấu máy không cắt ngang ở phút 5 — đếm xuôi từ 00:00 lên kèm leo thang nhịp độ!
		// Riêng Custom giữ đúng lựa chọn thời gian của chủ phòng (3/5/7p đếm ngược, 0 = không giới hạn đếm xuôi).
		bool isCustomTimed = isCustom && _data.CustomMatchMinutes > 0;
		_isUnlimitedMatchTime = !isCustomTimed;
		_matchDurationTotal = _isUnlimitedMatchTime ? 0f : _data.CustomMatchMinutes * 60f;
		_matchTimeRemaining = _matchDurationTotal;
		_matchElapsedSeconds = 0f;
		_suddenDeathAnnounced = false;
		_escalationPhase = 0;
		_vipWaveCount = 0;
		_vipCombatSlowTimer = 0f;

		_allyMaxHp = Is2v2Mode ? Mathf.RoundToInt(BaseMaxHpDefault * 1.6f) : BaseMaxHpDefault;
		_allyHp = _allyMaxHp;
		_enemyMaxHp = _allyMaxHp;
		_enemyHp = _enemyMaxHp;

		_allyGateMaxHp = _allyMaxHp / 2;
		_enemyGateMaxHp = _enemyMaxHp / 2;
		_allyGateHp[0] = _allyGateMaxHp;
		_allyGateHp[1] = _allyMaxHp - _allyGateMaxHp;
		_enemyGateHp[0] = _enemyGateMaxHp;
		_enemyGateHp[1] = _enemyMaxHp - _enemyGateMaxHp;
		_allyGateRuined[0] = false; _allyGateRuined[1] = false;
		_enemyGateRuined[0] = false; _enemyGateRuined[1] = false;
		if (IsInstanceValid(_allyBaseNode)) _allyBaseNode.Modulate = Colors.White;
		if (IsInstanceValid(_allySecondaryBaseNode)) _allySecondaryBaseNode.Modulate = Colors.White;
		if (IsInstanceValid(_enemyBaseNode)) _enemyBaseNode.Modulate = Colors.White;
		if (IsInstanceValid(_enemySecondaryBaseNode)) _enemySecondaryBaseNode.Modulate = Colors.White;

		_vipNextSpawnTimer = ComputeFirstVipSpawnDelay();
		_vipActive = false;
		_vipCaptureProgress = 0f;
		_vipLastArchetype = -1;
		_vipHasPendingPlan = false;
		_vipAnnouncedCountdown = false;
		_vipState = VipBehaviorState.Patrolling;
		_vipAnchorPos = Vector2.Zero;
		_vipFocusTargetPos = Vector2.Zero;
		_vipLastThreatTimer = 0f;
		_vipDisengageTimer = 0f;
		_vipDisengageHealAccum = 0f;
		_vipVisitPauseTimer = 0f;
		_vipVisitedStops = 0;
		_vipLastStopPos = Vector2.Zero;
		_vipCurrentGoal = Vector2.Zero;
		_vipSkill1Cooldown = 4.2f;
		_vipSkill2Cooldown = 9.5f;
		_vipSkill2ThresholdStage = 0;
		_vipLeaderShield = 0;
		_vipLeaderShieldTimer = 0f;
		_vipEscortFrenzyTimer = 0f;
		ClearVipCaravan();
		if (IsInstanceValid(_vipMarker)) _vipMarker.Visible = false;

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
		_enemyBuffAttackSpeedTimer = 0f;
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
		_buffAttackSpeedTimer = 0f;
		_buffDamageTimer = 0f;
		_buffShieldTimer = 0f;
		_buffCashDoubleTimer = 0f;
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
		TryStartBattleTutorialIfNeeded();
	}

	private void RecomputePauseState()
	{
		if (IsOnlinePvp)
		{
			// Chế độ PvP trực tuyến KHÔNG BAO GIỜ tạm dừng trận đấu khi mở Cài đặt hay Nâng cấp
			_isPaused = false;
			if (_economy != null) _economy.IsPaused = _matchEnded;
			return;
		}
		// Chế độ Đấu máy / Hướng dẫn: tạm dừng đồng bộ cả đồng hồ, củ cải & giao tranh khi mở Cài đặt, Nâng cấp, Chọn nhánh hoặc bước hướng dẫn chặn nền
		_isPaused = _pausedByPauseModal || _pausedByUpgradeDrawer || _pausedByBranchPicker || _pausedByTutorial;
		if (_economy != null) _economy.IsPaused = _matchEnded || _isPaused;
	}

	private void OnPauseModalToggled(bool open)
	{
		if (IsOnlinePvp) return;
		_pausedByPauseModal = open;
		RecomputePauseState();
	}

	private void OnUpgradeDrawerToggled(bool open)
	{
		if (IsOnlinePvp) return;
		_pausedByUpgradeDrawer = open;
		RecomputePauseState();
	}

	private void TryStartBattleTutorialIfNeeded()
	{
		_pausedByTutorial = false;
		_battleTutorialStep = BattleTutorialStep.None;
		_battleTutorialTimer = 0f;
		_battleTutorialIsReplay = false;
		_isTutorialMatch = false;
		_tutorialOverlay?.HideOverlay();

		if (IsOnlinePvp || Is2v2Mode || _data == null) return;
		if (_data.SelectedPlayType == PlayMatchType.Custom && !_data.PendingTutorialBattleMatch) return;
		bool shouldRun = _data.PendingTutorialBattleMatch
			|| _data.CurrentOnboardingStage == OnboardingStage.NotStarted;
		if (!shouldRun) return;

		_data.PendingTutorialBattleMatch = false;
		BeginBattleTutorial(isReplay: _data.CurrentOnboardingStage != OnboardingStage.NotStarted);
	}

	private void BeginBattleTutorial(bool isReplay)
	{
		_isTutorialMatch = true;
		_battleTutorialIsReplay = isReplay;
		_battleTutorialStep = BattleTutorialStep.PendingStart;
		_battleTutorialTimer = 0.55f;
		// Giảm độ khó trận hướng dẫn để tân thủ làm quen mượt và thắng chắc tay
		_enemyMaxHp = 900;
		_enemyHp = 900;
		_enemySpawnTimer = 5.5f;
		SyncBaseWorldHpBars();
		UpdateEconomyModifiers();
		EnsureBattleTutorialOverlay();
	}

	private TutorialSpotlightOverlay EnsureBattleTutorialOverlay()
	{
		if (_tutorialOverlay != null && IsInstanceValid(_tutorialOverlay)) return _tutorialOverlay;
		_tutorialOverlay = new TutorialSpotlightOverlay { Name = "BattleTutorialOverlay" };
		AddChild(_tutorialOverlay);
		return _tutorialOverlay;
	}

	private void SetTutorialSoftPause(bool paused)
	{
		_pausedByTutorial = paused;
		RecomputePauseState();
	}

	private void SkipBattleTutorial()
	{
		SetTutorialSoftPause(false);
		_battleTutorialStep = BattleTutorialStep.Completed;
		_tutorialOverlay?.HideOverlay();
		// Chỉ bỏ qua các bước hướng dẫn trong trận, vẫn giữ nguyên Chặng 2 (Quà 14 ngày) & Chặng 3 (Quay Rương) ở Sảnh
		if (!_battleTutorialIsReplay && _data != null && _data.CurrentOnboardingStage == OnboardingStage.NotStarted)
		{
			_data.SetOnboardingStage(OnboardingStage.BattleDoneNeedDailyLogin);
		}
		_hud?.ShowEventBanner("Đã bỏ qua hướng dẫn trận đấu — tự do chiến đấu!", new Color(0.86f, 0.94f, 1f, 1f), 2.2f);
	}

	private bool HasAnyUsableEquippedItem()
	{
		for (int i = 0; i < _equippedItems.Length; i++)
		{
			if (_equippedItems[i] != null && _equippedItems[i].UsesLeft > 0) return true;
		}
		return false;
	}

	private void StepBattleTutorial(float dt)
	{
		if (IsOnlinePvp || Is2v2Mode || _matchEnded) return;
		if (_battleTutorialStep == BattleTutorialStep.None || _battleTutorialStep == BattleTutorialStep.Completed) return;
		// Không đếm lùi sang bước kế tiếp khi người chơi đang mở Ngăn kéo Nâng cấp, Cài đặt hoặc Chọn nhánh Thủ Chợ
		if (_pausedByBranchPicker || _pausedByUpgradeDrawer || _pausedByPauseModal) return;

		switch (_battleTutorialStep)
		{
			case BattleTutorialStep.PendingStart:
			{
				_battleTutorialTimer -= dt;
				if (_battleTutorialTimer <= 0f)
				{
					ShowBattleTutorialStep1Deploy();
				}
				break;
			}
			case BattleTutorialStep.WaitForStep2:
			{
				_battleTutorialTimer -= dt;
				if (_battleTutorialTimer <= 0f)
				{
					ShowBattleTutorialStep2Camera();
				}
				break;
			}
			case BattleTutorialStep.Step2_CameraMinimap:
			{
				if (_camera != null && (_camera.IsUserInteracting || _camera.GlobalPosition.DistanceTo(_battleTutorialCameraStartPos) > 120f))
				{
					OnBattleTutorialCameraUsed();
				}
				break;
			}
			case BattleTutorialStep.WaitForStep3:
			{
				_battleTutorialTimer -= dt;
				if (_battleTutorialTimer <= 0f)
				{
					ShowBattleTutorialStep3MidFlag();
				}
				break;
			}
			case BattleTutorialStep.WaitForStep4Upgrade:
			{
				if (_economy != null && _economy.MatchGold >= 50)
				{
					ShowBattleTutorialStep4Upgrade();
				}
				break;
			}
			case BattleTutorialStep.WaitForStep5Items:
			{
				_battleTutorialTimer -= dt;
				if (_battleTutorialTimer <= 0f)
				{
					if (HasAnyUsableEquippedItem())
					{
						ShowBattleTutorialStep5Items();
					}
					else
					{
						FinishBattleTutorialFlow();
					}
				}
				break;
			}
		}
	}

	private void ShowBattleTutorialStep1Deploy()
	{
		if (_economy != null && _economy.RedRadish < 3)
		{
			_economy.GrantBonusRadishes(3 - _economy.RedRadish, 0);
			SyncAllHudState();
		}
		_battleTutorialStep = BattleTutorialStep.Step1_DeployUnit;
		SetTutorialSoftPause(true);
		var overlay = EnsureBattleTutorialOverlay();
		Control slot0 = _hud?.GetTutorialControl("char_slot_0");
		overlay.ShowStep(
			badge: "CHẶNG 1 · BƯỚC 1/5",
			title: "Củ Cải & Triệu hồi tiểu thương",
			body: "Củ Cải Đỏ/Trắng ở góc dưới trái sẽ tự hồi theo thời gian. Bạn đang có sẵn 3 Củ Cải Đỏ — chạm ngay vào thẻ Bà Bảy để xuất quân đầu tiên!",
			mode: TutorialSpotlightOverlay.DisplayMode.HoleAction,
			targetControl: slot0,
			holePadding: 10f,
			onSkip: SkipBattleTutorial);
	}

	private void OnBattleTutorialUnitDeployed()
	{
		if (_battleTutorialStep != BattleTutorialStep.Step1_DeployUnit) return;
		_tutorialOverlay?.HideOverlay();
		SetTutorialSoftPause(false);
		_battleTutorialStep = BattleTutorialStep.WaitForStep2;
		_battleTutorialTimer = 2.2f;
	}

	private void ShowBattleTutorialStep2Camera()
	{
		_battleTutorialStep = BattleTutorialStep.Step2_CameraMinimap;
		_battleTutorialCameraStartPos = _camera?.GlobalPosition ?? Vector2.Zero;
		var overlay = EnsureBattleTutorialOverlay();
		Control minimap = _hud?.GetTutorialControl("minimap");
		overlay.ShowStep(
			badge: "CHẶNG 1 · BƯỚC 2/5",
			title: "Quan sát toàn chiến trường",
			body: "Vuốt ngang màn hình hoặc chạm vào bản đồ nhỏ (Minimap) góc trên phải để xem đường tiến quân và Chợ Địch.",
			mode: TutorialSpotlightOverlay.DisplayMode.FullPassThrough,
			targetControl: minimap,
			holePadding: 8f,
			primaryText: "Đã hiểu",
			onPrimary: OnBattleTutorialCameraUsed,
			onSkip: SkipBattleTutorial);
	}

	private void OnBattleTutorialCameraUsed()
	{
		if (_battleTutorialStep != BattleTutorialStep.Step2_CameraMinimap) return;
		_tutorialOverlay?.HideOverlay();
		_battleTutorialStep = BattleTutorialStep.WaitForStep3;
		_battleTutorialTimer = 1.6f;
	}

	private void ShowBattleTutorialStep3MidFlag()
	{
		_battleTutorialStep = BattleTutorialStep.Step3_MidFlagAndBase;
		SetTutorialSoftPause(true);
		_camera?.PanTo(MidFlagPos, 0.45f);
		var overlay = EnsureBattleTutorialOverlay();
		Control topStatus = _hud?.GetTutorialControl("top_status");
		overlay.ShowStep(
			badge: "CHẶNG 1 · BƯỚC 3/5",
			title: "Chiếm Cờ Giữa & Phá Chợ Địch",
			body: "Đẩy quân giữ Cờ Trung Tâm để tăng +20% tốc độ ra Củ Cải và cộng thêm Tiền lẻ. Phá sập thanh máu Chợ Địch bên phải để chiến thắng!",
			mode: TutorialSpotlightOverlay.DisplayMode.CardOnly,
			targetControl: topStatus,
			holePadding: 8f,
			primaryText: "Tiếp tục chiến!",
			onPrimary: () =>
			{
				_tutorialOverlay?.HideOverlay();
				SetTutorialSoftPause(false);
				_battleTutorialStep = BattleTutorialStep.WaitForStep4Upgrade;
			},
			onSkip: SkipBattleTutorial);
	}

	private void ShowBattleTutorialStep4Upgrade()
	{
		_battleTutorialStep = BattleTutorialStep.Step4_Upgrade;
		SetTutorialSoftPause(true);
		var overlay = EnsureBattleTutorialOverlay();
		Control upgradeBtn = _hud?.GetTutorialControl("upgrade_btn");
		overlay.ShowStep(
			badge: "CHẶNG 1 · BƯỚC 4/5",
			title: "Tiền lẻ & Nâng cấp trong trận",
			body: "Hạ quân địch sẽ nhận Tiền lẻ! Chạm nút Nâng cấp để tăng tốc Vườn Củ Cải, nâng Chợ mở Thủ Chợ hoặc tăng Tay Nghề Quân.",
			mode: TutorialSpotlightOverlay.DisplayMode.HoleAction,
			targetControl: upgradeBtn,
			holePadding: 10f,
			primaryText: "Đã hiểu",
			onPrimary: OnBattleTutorialUpgradeDrawerOpened,
			onSkip: SkipBattleTutorial);
	}

	private void OnBattleTutorialUpgradeDrawerOpened()
	{
		if (_battleTutorialStep != BattleTutorialStep.Step4_Upgrade) return;
		_tutorialOverlay?.HideOverlay();
		SetTutorialSoftPause(false);
		_battleTutorialStep = BattleTutorialStep.WaitForStep5Items;
		_battleTutorialTimer = 4.5f;
	}

	private void ShowBattleTutorialStep5Items()
	{
		_battleTutorialStep = BattleTutorialStep.Step5_Items;
		SetTutorialSoftPause(true);
		var overlay = EnsureBattleTutorialOverlay();
		Control itemRow = _hud?.GetTutorialControl("item_row");
		overlay.ShowStep(
			badge: "CHẶNG 1 · BƯỚC 5/5",
			title: "Vật phẩm bổ trợ lật kèo",
			body: "Sử dụng các Vật phẩm bổ trợ đúng thời điểm để tăng tốc hồi Củ Cải hoặc cường hóa sức mạnh toàn đội hình!",
			mode: TutorialSpotlightOverlay.DisplayMode.CardOnly,
			targetControl: itemRow,
			holePadding: 8f,
			primaryText: "Sẵn sàng chiến thắng!",
			onPrimary: FinishBattleTutorialFlow,
			onSkip: SkipBattleTutorial);
	}

	private void FinishBattleTutorialFlow()
	{
		_tutorialOverlay?.HideOverlay();
		SetTutorialSoftPause(false);
		_battleTutorialStep = BattleTutorialStep.Completed;
		_hud?.ShowEventBanner(
			_battleTutorialIsReplay
				? "Hoàn tất hướng dẫn chiến đấu!"
				: "Bạn đã nắm vững cách chơi! Phá Chợ Địch để về nhận Quà 14 ngày!",
			new Color(0.62f, 1f, 0.76f, 1f),
			3.2f);
	}

	private float GetEscalationRadishMult()
	{
		if (!_isUnlimitedMatchTime)
		{
			return _matchTimeRemaining <= 90f ? 2.0f : 1.0f;
		}
		return _escalationPhase switch
		{
			>= 2 => 1.60f,
			1 => 1.25f,
			_ => 1.0f
		};
	}

	private float GetEscalationBaseDamageMult()
	{
		if (!_isUnlimitedMatchTime) return 1.0f;
		return _escalationPhase switch
		{
			>= 2 => 1.35f,
			1 => 1.15f,
			_ => 1.0f
		};
	}

	private void UpdateTimersAndBuffs(float dt)
	{
		_matchElapsedSeconds += dt;
		if (_isUnlimitedMatchTime)
		{
			if (_escalationPhase < 1 && _matchElapsedSeconds >= 180f)
			{
				_escalationPhase = 1;
				AudioManager.Instance?.PlaySfx("flag", -8f, 0f);
				_hud?.ShowEventBanner("Phiên chợ cao trào (03:00)! Củ cải +25% · Sát thương Chợ +15%!", new Color(1f, 0.90f, 0.36f, 1f), 3.4f);
			}
			else if (_escalationPhase < 2 && _matchElapsedSeconds >= 360f)
			{
				_escalationPhase = 2;
				AudioManager.Instance?.PlaySfx("urgent", -8f, 0f);
				_hud?.ShowEventBanner("Giờ Quyết Định (06:00)! Củ cải x1.6 · Sát thương Chợ +35%!", new Color(1f, 0.56f, 0.34f, 1f), 3.6f);
			}
		}
		else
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
		if (_buffAttackSpeedTimer > 0f) _buffAttackSpeedTimer = Mathf.Max(0f, _buffAttackSpeedTimer - dt);
		if (_buffDamageTimer > 0f) _buffDamageTimer = Mathf.Max(0f, _buffDamageTimer - dt);
		if (_buffShieldTimer > 0f) _buffShieldTimer = Mathf.Max(0f, _buffShieldTimer - dt);
		if (_buffCashDoubleTimer > 0f) _buffCashDoubleTimer = Mathf.Max(0f, _buffCashDoubleTimer - dt);
		if (_enemyBuffMoveSpeedTimer > 0f) _enemyBuffMoveSpeedTimer = Mathf.Max(0f, _enemyBuffMoveSpeedTimer - dt);
		if (_enemyBuffAttackSpeedTimer > 0f) _enemyBuffAttackSpeedTimer = Mathf.Max(0f, _enemyBuffAttackSpeedTimer - dt);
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
		float captureRadius = HasCrossMap ? 260f : 210f;
		int allyNear = 0;
		int enemyNear = 0;

		for (int i = 0; i < _allyUnits.Count; i++)
		{
			var u = _allyUnits[i];
			if (!IsInstanceValid(u) || u.IsDead || u.IsLooter) continue;
			bool inZone = HasCrossMap
				? u.FootGlobalPosition.DistanceTo(MidFlagPos) <= captureRadius
				: Mathf.Abs(u.GlobalPosition.X - MidFlagPos.X) <= captureRadius;
			if (inZone) allyNear++;
		}
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var u = _enemyUnits[i];
			if (!IsInstanceValid(u) || u.IsDead || u.IsLooter) continue;
			bool inZone = HasCrossMap
				? u.FootGlobalPosition.DistanceTo(MidFlagPos) <= captureRadius
				: Mathf.Abs(u.GlobalPosition.X - MidFlagPos.X) <= captureRadius;
			if (inZone) enemyNear++;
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
		float suddenMult = GetEscalationRadishMult();
		float tutorialMult = _isTutorialMatch ? 1.18f : 1.0f;

		_economy.MaxRedRadish = 15 + _gardenLevel * 3;
		_economy.MaxWhiteRadish = 10 + _gardenLevel * 2;
		_economy.RedSpeedMultiplier = gardenMult * midMult * suddenMult * tutorialMult * (_buffRedBoostTimer > 0f ? 1.60f : 1.0f);
		_economy.WhiteSpeedMultiplier = gardenMult * midMult * suddenMult * tutorialMult * (_buffWhiteBoostTimer > 0f ? 1.60f : 1.0f);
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
			slot.ResetForNewMatch();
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
			if (slot.Economy.GetParent() == null)
			{
				AddChild(slot.Economy);
			}
			slot.Economy.ResetForNewMatch();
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
		if (!IsOnlinePvp)
		{
			UpdateOffline2v2EnemyMarketProgression();
		}
		BotDifficulty diff = _data?.SelectedBotDifficulty ?? BotDifficulty.Easy;
		float enemyBotSpeedScale = !IsOnlinePvp
			? diff switch { BotDifficulty.Hard => 1.15f, BotDifficulty.Medium => 1.0f, _ => 0.85f }
			: 1f;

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
					float sudden = GetEscalationRadishMult();
					econ.RedSpeedMultiplier = econ.WhiteSpeedMultiplier = sudden * (_midFlagOwner < 0 ? 1.2f : 1f) * enemyBotSpeedScale;
					econ.CooldownMultiplier = 1f - _enemyCraftLevel * 0.08f;
				}
				econ._Process(dt);
			}
			// Không bao giờ tự tiếp quản slot của chính Host (người chơi cục bộ đang tích củ cải)
			if (IsOnlinePvp && i != LocalSlotIndex && slot.ControlMode == SlotControlMode.Human &&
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

	private void UpdateOffline2v2EnemyMarketProgression()
	{
		float elapsed = _isUnlimitedMatchTime ? _matchElapsedSeconds : (_matchDurationTotal - _matchTimeRemaining);
		if (elapsed > 150f && _enemyMarketLevel < 3)
		{
			_enemyMarketLevel = 3;
			_enemyDefenseTier = Mathf.Max(_enemyDefenseTier, 2);
			_enemyCraftLevel = Mathf.Max(_enemyCraftLevel, 2);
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
			_enemyCraftLevel = Mathf.Max(_enemyCraftLevel, 1);
			_enemyMaxHp += 600;
			_enemyHp = Mathf.Min(_enemyMaxHp, _enemyHp + 600);
			SyncMarketDefendersVisuals();
			SyncBaseWorldHpBars();
			var enemyCfg = MarketDefenseCatalog.GetConfig(_enemyDefenseBranch, _enemyDefenseTier);
			_hud?.ShowEventBanner($"Chợ Địch lên Lv2 · Nhánh {enemyCfg.BranchName}", new Color(1f, 0.78f, 0.66f, 1f), 2.3f);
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
		_buffDamageTimer = 16f;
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
		float botDiffMult = (!IsOnlinePvp && !ally)
			? (_data?.SelectedBotDifficulty switch { BotDifficulty.Hard => 1.08f, BotDifficulty.Medium => 0.98f, _ => 0.88f })
			: 1f;
		var unit = SpawnUnit(profile, ally, (1f + craft * 0.12f) * botDiffMult, 1 + craft, lane, ownerSlot: owner);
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
		int enemyCap = _isTutorialMatch ? 3 : MaxUnitsPerTeam;
		if (_enemyUnits.Count >= enemyCap)
		{
			_enemySpawnTimer = _isTutorialMatch ? 3.5f : 2.0f;
			return;
		}

		BotDifficulty diff = _data != null ? _data.SelectedBotDifficulty : BotDifficulty.Easy;
		float baseInterval = _isTutorialMatch
			? 10.6f
			: diff switch
			{
				BotDifficulty.Hard => 4.2f,
				BotDifficulty.Medium => 5.4f,
				_ => 6.6f
			};
		if (!_isTutorialMatch && !_isUnlimitedMatchTime && _matchTimeRemaining <= 90f) baseInterval *= 0.72f;
		_enemySpawnTimer = baseInterval + (float)GD.RandRange(-0.5, 0.9);

		// Trong trận hướng dẫn: Bot KHÔNG tự nâng cấp Chợ Lv2/Lv3 để tân thủ làm quen và thắng đẹp!
		float elapsed = _isUnlimitedMatchTime ? _matchElapsedSeconds : (_matchDurationTotal - _matchTimeRemaining);
		if (!_isTutorialMatch && elapsed > 150f && _enemyMarketLevel < 3)
		{
			_enemyMarketLevel = 3;
			_enemyDefenseTier = Mathf.Max(_enemyDefenseTier, 2);
			_enemyMaxHp += 600;
			_enemyHp = Mathf.Min(_enemyMaxHp, _enemyHp + 600);
			SyncBaseWorldHpBars();
		}
		else if (!_isTutorialMatch && elapsed > 72f && _enemyMarketLevel < 2)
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

		var defaults = _enemyDefaultCharsCache ??= PlayerDataManager.CreateDefaultCharacters();
		int roll = GD.RandRange(0, 99);
		int chosenIdx;
		if (_isTutorialMatch)
		{
			// Chỉ gọi lính cơ bản (Bà Bảy / Bé Ba), không gọi Tý Chuột cướp hay Ông Chín đóng băng
			chosenIdx = roll < 74 ? 0 : 1;
		}
		else
		{
			chosenIdx = roll < 38 ? 0 : (roll < 56 ? 1 : (roll < 70 ? 2 : (roll < 80 ? 3 : (roll < 90 ? (defaults.Length > 4 ? 4 : 3) : (defaults.Length > 5 ? 5 : 3)))));
			// Giới hạn công bằng tối đa 1 Tý Chuột hoạt động cùng lúc cho cả phe địch
			if (chosenIdx == 4 && HasActiveLooterOnField(_enemyUnits))
			{
				chosenIdx = GD.RandRange(0, 3);
			}
		}
		float aiStatMult = _isTutorialMatch
			? 0.56f
			: diff switch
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
			int dot = ally.StepStatusEffects(dt, nonLethal: IsPvpClient);
			if (dot > 0)
			{
				SpawnFloatingText($"-{dot}", ally.GlobalPosition + new Vector2(0, -106), new Color(0.82f, 0.44f, 1f, 1f), isDamageNumber: true);
			}
			CheckAndNotifyTankTrayGuard(ally);
		}

		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var enemy = _enemyUnits[i];
			if (!IsInstanceValid(enemy) || enemy.IsDead) continue;
			float prevFreeze = enemy.FreezeDurationAccumulated;
			int dot = enemy.StepStatusEffects(dt, nonLethal: IsPvpClient);
			_totalEnemyFreezeSeconds += Mathf.Max(0f, enemy.FreezeDurationAccumulated - prevFreeze);
			if (dot > 0)
			{
				_totalBaseDefenseDamageDealt += dot;
				SpawnFloatingText($"-{dot}", enemy.GlobalPosition + new Vector2(0, -126), new Color(0.84f, 0.46f, 1f, 1f), isDamageNumber: true);
				if (!IsPvpClient && enemy.IsDead)
				{
					RegisterEnemyDefeated(enemy);
				}
			}
			CheckAndNotifyTankTrayGuard(enemy);
		}

		// Đối xứng 100% giữa 2 phe: Tay Nghề Quân đã được nhân vào BaseDamage lúc SpawnUnit & UpgradeLevelInMatch, không nhân trùng lần 2!
		float allySpeedMult = _buffMoveSpeedTimer > 0f ? 1.35f : 1.0f;
		float allyAtkSpeedMult = _buffAttackSpeedTimer > 0f ? 1.20f : 1.0f;
		float allyDmgMult = _buffDamageTimer > 0f ? 1.30f : 1.0f;
		float allyTakenMult = _buffShieldTimer > 0f ? 0.70f : 1.0f;

		float enemySpeedMult = _enemyBuffMoveSpeedTimer > 0f ? 1.35f : 1.0f;
		float enemyAtkSpeedMult = _enemyBuffAttackSpeedTimer > 0f ? 1.20f : 1.0f;
		float enemyDmgMult = _enemyBuffDamageTimer > 0f ? 1.30f : 1.0f;
		float enemyTakenMult = _enemyBuffShieldTimer > 0f ? 0.70f : 1.0f;

		for (int i = 0; i < _allyUnits.Count; i++)
		{
			var unit = _allyUnits[i];
			if (!IsInstanceValid(unit) || unit.IsDead) continue;

			if (unit.IsLooter)
			{
				// Kéo Tý Chuột vào Săn Đoàn VIP: lao thẳng ra móc túi Đoàn VIP nếu VIP đang trên sân!
				if (HasCrossMap && unit.LaneIndex == 3 && TryStepVipHunter(unit, dt, allySpeedMult))
				{
					continue;
				}
				int looterHomeSlot = (HasCrossMap && unit.LaneIndex == 2 && unit.OwnerSlot >= 0) ? (unit.OwnerSlot ^ 1) : unit.OwnerSlot;
				Vector2 looterHomePos = ResolveCrossMapHomeBasePos(isAlly: true, looterHomeSlot);
				var (looterTargetPos, looterBankPos, looterGateIdx) = ResolveLooterTarget(isAlly: true, unit.LaneIndex, unit.OwnerSlot);
				unit.StepLooter(
					dt,
					allySpeedMult,
					allyDmgMult,
					looterHomePos,
					looterTargetPos,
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
						DamageEnemyBase(baseDmg, unit, looterGateIdx);
						SpawnFloatingText($"Chôm {lootCash} Tiền lẻ!", unit.GlobalPosition + new Vector2(0, -148), new Color(1f, 0.92f, 0.32f, 1f));
						if (ammoDrain > 0)
						{
							SpawnFloatingText($"-{ammoDrain} Rổ Hàng", looterTargetPos + new Vector2(-110, -210), new Color(1f, 0.68f, 0.34f, 1f));
						}
					},
					deliveredCash =>
					{
						if (deliveredCash > 0)
						{
							GrantMatchGold(deliveredCash, unit.GlobalPosition);
							SpawnBoostFloatingText($"+{deliveredCash} Tiền lẻ về ví!", looterHomePos + new Vector2(96f, -180f), new Color(1f, 0.94f, 0.38f, 1f));
						}
						// Tý Chuột đi Chi viện đồng đội mang chiến lợi phẩm về tiếp tế hồi +120 HP cho Chợ Đồng Đội!
						if (HasCrossMap && unit.LaneIndex == 2)
						{
							int mateGateIdx = ResolveEffectiveSpawnBranch(isAlly: true, unit.OwnerSlot ^ 1);
							int healed = HealSpecificGate(isAlly: true, mateGateIdx, 120);
							if (healed > 0)
							{
								string mateLabel = GetGateOwnerLabel(isAlly: true, mateGateIdx, shortName: true);
								SpawnBoostFloatingText($"+{healed} HP Chợ {mateLabel}!", looterHomePos + new Vector2(0f, -220f), new Color(0.46f, 1f, 0.72f, 1f));
							}
						}
					},
					looterBankPos,
					isCrossMap: HasCrossMap);
				if (unit.IsDead) SyncLooterActiveCapHud();
				continue;
			}

			Action<BattleUnit, int> onAllyHitEnemy = (enemy, dmg) =>
			{
				int hpBefore = enemy.CurrentHp;
				int dealt = IsPvpClient
					? enemy.ApplyNonLethalPreviewDamage(dmg, enemyTakenMult)
					: enemy.TakeDamage(dmg, enemyTakenMult);
				enemy.NotifyAttackedBy(unit);
				if (Is2v2Mode && IsPvpHost) RecordHit(unit, hpBefore - enemy.CurrentHp, enemy.IsDead);
				_totalUnitDamageDealt += dealt;
				if (unit.IsRanged) SpawnUnitRangedProjectile(unit, enemy.GlobalPosition + new Vector2(0, -24), new Color(1f, 0.86f, 0.36f, 1f));
				else if (unit.IsAssassin) AudioManager.Instance?.PlaySfx("slash", -13f, 0.09f);
				else AudioManager.Instance?.PlayHitSfx();
				if (unit.IsCryoController && !enemy.IsDead) ApplyCryoControllerOnHit(enemy);
				if (unit.IsTank && !enemy.IsDead && unit.RegisterTankAttackHitAndCheckKnockback()) TriggerTankHeavyFishSlap(unit, enemy);
				CheckAndNotifyTankTrayGuard(enemy);
				SpawnFloatingText($"-{dealt}", enemy.GlobalPosition + new Vector2(0, -126), new Color(1f, 0.90f, 0.42f, 1f), isDamageNumber: true);
				if (enemy.IsDead)
				{
					if (unit.IsAssassin) TriggerAssassinKillRush(unit);
					RegisterEnemyDefeated(enemy);
				}
			};
			Action<int> onAllyHitBase = dmg =>
			{
				int effDmg = Mathf.RoundToInt(dmg * enemyTakenMult);
				_totalUnitDamageDealt += effDmg;
				Vector2 hitBasePos = HasCrossMap && unit.UseDualLaneCurve
					? unit.CurveTargetPos + new Vector2(0f, -30f)
					: EnemyBasePos + new Vector2(-140, -30);
				if (unit.IsRanged) SpawnUnitRangedProjectile(unit, hitBasePos, new Color(1f, 0.86f, 0.36f, 1f));
				DamageEnemyBase(effDmg, unit);
			};

			if (TryStepManualUnitOrder(unit, dt, allySpeedMult, allyDmgMult, allyAtkSpeedMult, enemyTakenMult, EnemyBaseFrontX, onAllyHitEnemy, onAllyHitBase))
			{
				continue;
			}

			if (HasCrossMap && unit.LaneIndex == 3 && TryStepVipHunter(unit, dt, allySpeedMult))
			{
				continue;
			}

			BattleUnit target = FindSmartTarget(unit, _enemyUnits, out bool inAttackRange);
			unit.CurrentCombatTarget = target;
			if (target != null && !inAttackRange)
			{
				Vector2 rawDir = (target.FootGlobalPosition - unit.FootGlobalPosition).Normalized();
				Vector2 safeDir = ComputeObstacleAvoidanceDir(unit.FootGlobalPosition, rawDir, actorRadius: 36f);
				float distT = unit.FootGlobalPosition.DistanceTo(target.FootGlobalPosition);
				Vector2 goalPos = unit.FootGlobalPosition + safeDir * distT;
				unit.StepTowardWorldPoint(dt, allySpeedMult, goalPos, Mathf.Max(50f, unit.AttackRange * 0.88f));
				Vector2 cleared = ResolveObstaclePushOut(unit.FootGlobalPosition, actorRadius: 34f);
				Vector2 deltaFix = cleared - unit.FootGlobalPosition;
				if (deltaFix.LengthSquared() > 0.25f) unit.GlobalPosition += deltaFix;
				unit.ProjectPathProgressToCurrentPos();
				continue;
			}
			unit.StepUnit(
				dt,
				allySpeedMult,
				allyDmgMult,
				inAttackRange ? target : null,
				EnemyBaseFrontX,
				onAllyHitEnemy,
				onAllyHitBase,
				allyAtkSpeedMult);
		}

		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var unit = _enemyUnits[i];
			if (!IsInstanceValid(unit) || unit.IsDead) continue;

			if (unit.IsLooter)
			{
				if (HasCrossMap && unit.LaneIndex == 3 && TryStepVipHunter(unit, dt, enemySpeedMult))
				{
					continue;
				}
				int looterHomeSlot = (HasCrossMap && unit.LaneIndex == 2 && unit.OwnerSlot >= 0) ? (unit.OwnerSlot ^ 1) : unit.OwnerSlot;
				Vector2 looterHomePos = ResolveCrossMapHomeBasePos(isAlly: false, looterHomeSlot);
				var (looterTargetPos, looterBankPos, looterGateIdx) = ResolveLooterTarget(isAlly: false, unit.LaneIndex, unit.OwnerSlot);
				unit.StepLooter(
					dt,
					enemySpeedMult,
					enemyDmgMult,
					looterHomePos,
					looterTargetPos,
					EnemySpawnX,
					_mapRockObstacles,
					() =>
					{
						SpawnBushPopLeafBurst(unit.GlobalPosition + new Vector2(0f, -12f));
						_allyBaseDamagedAlertTimer = Mathf.Max(_allyBaseDamagedAlertTimer, 2.8f);
						string stealLabel = looterBankPos.HasValue ? "Tý Chuột cướp Ngân Hàng!" : "Tý Chuột móc Chợ!";
						string alertBanner = looterBankPos.HasValue ? "Cảnh báo! Tý Chuột địch đang cướp Ngân Hàng Ta!" : "Cảnh báo! Tý Chuột địch đang lẻn móc Chợ Ta!";
						SpawnFloatingText(stealLabel, unit.GlobalPosition + new Vector2(0, -148), new Color(1f, 0.46f, 0.36f, 1f));
						TriggerDefendersAlertExclamation(_allyDefenders, _marketLevel >= 2 ? 2 : 1);
						_hud?.ShowEventBanner(alertBanner, new Color(1f, 0.72f, 0.46f, 1f), 2.1f);
					},
					(lootCash, ammoDrain, scratchDmg) =>
					{
						_allyDefenseAmmo = Mathf.Max(0, _allyDefenseAmmo - ammoDrain);
						int baseDmg = Mathf.RoundToInt(scratchDmg * allyTakenMult);
						_totalEnemyDamageDealt += Mathf.Max(0, baseDmg);
						DamageAllyBase(baseDmg, unit, looterGateIdx);
						if (ammoDrain > 0)
						{
							SpawnFloatingText($"Bị chôm -{ammoDrain} Rổ Hàng!", looterTargetPos + new Vector2(110, -210), new Color(1f, 0.48f, 0.42f, 1f));
						}
					},
					_ =>
					{
						SpawnFloatingText("Trốn thoát!", unit.GlobalPosition + new Vector2(0, -138), new Color(1f, 0.62f, 0.48f, 1f));
					},
					looterBankPos,
					isCrossMap: HasCrossMap);
				continue;
			}

			Action<BattleUnit, int> onEnemyHitAlly = (ally, dmg) =>
			{
				int hpBefore = ally.CurrentHp;
				int dealt = IsPvpClient
					? ally.ApplyNonLethalPreviewDamage(dmg, allyTakenMult)
					: ally.TakeDamage(dmg, allyTakenMult);
				ally.NotifyAttackedBy(unit);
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
				SpawnFloatingText($"-{dealt}", ally.GlobalPosition + new Vector2(0, -126), new Color(1f, 0.48f, 0.44f, 1f), isDamageNumber: true);
			};
			Action<int> onEnemyHitBase = dmg =>
			{
				Vector2 hitBasePos = HasCrossMap && unit.UseDualLaneCurve
					? unit.CurveTargetPos + new Vector2(0f, -30f)
					: AllyBasePos + new Vector2(140, -30);
				if (unit.IsRanged) SpawnUnitRangedProjectile(unit, hitBasePos, new Color(1f, 0.44f, 0.40f, 1f));
				int baseDmg = Mathf.RoundToInt(dmg * allyTakenMult);
				_totalEnemyDamageDealt += Mathf.Max(0, baseDmg);
				DamageAllyBase(baseDmg, unit);
			};

			if (TryStepManualUnitOrder(unit, dt, enemySpeedMult, enemyDmgMult, enemyAtkSpeedMult, allyTakenMult, AllyBaseFrontX, onEnemyHitAlly, onEnemyHitBase))
			{
				continue;
			}

			if (HasCrossMap && unit.LaneIndex == 3 && TryStepVipHunter(unit, dt, enemySpeedMult))
			{
				continue;
			}

			BattleUnit target = FindSmartTarget(unit, _allyUnits, out bool inAttackRange);
			unit.CurrentCombatTarget = target;
			if (target != null && !inAttackRange)
			{
				Vector2 rawDir = (target.FootGlobalPosition - unit.FootGlobalPosition).Normalized();
				Vector2 safeDir = ComputeObstacleAvoidanceDir(unit.FootGlobalPosition, rawDir, actorRadius: 36f);
				float distT = unit.FootGlobalPosition.DistanceTo(target.FootGlobalPosition);
				Vector2 goalPos = unit.FootGlobalPosition + safeDir * distT;
				unit.StepTowardWorldPoint(dt, enemySpeedMult, goalPos, Mathf.Max(50f, unit.AttackRange * 0.88f));
				Vector2 cleared = ResolveObstaclePushOut(unit.FootGlobalPosition, actorRadius: 34f);
				Vector2 deltaFix = cleared - unit.FootGlobalPosition;
				if (deltaFix.LengthSquared() > 0.25f) unit.GlobalPosition += deltaFix;
				unit.ProjectPathProgressToCurrentPos();
				continue;
			}
			unit.StepUnit(
				dt,
				enemySpeedMult,
				enemyDmgMult,
				inAttackRange ? target : null,
				AllyBaseFrontX,
				onEnemyHitAlly,
				onEnemyHitBase,
				enemyAtkSpeedMult);
		}

		if (HasCrossMap)
		{
			Vector2? vipLeaderWorldPos = null;
			if (_vipActive)
			{
				for (int i = 0; i < _vipMembers.Count; i++)
				{
					if (_vipMembers[i].IsLeader && !_vipMembers[i].IsDead && IsInstanceValid(_vipMembers[i].Root))
					{
						vipLeaderWorldPos = _vipMembers[i].Root.Position;
						break;
					}
				}
			}
			ApplyCrossMapCrowdSeparation(_allyUnits, _enemyUnits, vipLeaderWorldPos, dt);
			ApplyCrossMapCrowdSeparation(_enemyUnits, _allyUnits, vipLeaderWorldPos, dt);
		}
	}

	private static void ApplyCrossMapCrowdSeparation(List<BattleUnit> units, List<BattleUnit> opposingUnits, Vector2? vipLeaderPos, float dt)
	{
		const float minSpacing = 74f;
		const float minSpacingSq = minSpacing * minSpacing;
		const float crossTeamSpacing = 54f;
		const float crossTeamSpacingSq = crossTeamSpacing * crossTeamSpacing;
		const float vipPartingRadius = 136f;
		const float vipPartingRadiusSq = vipPartingRadius * vipPartingRadius;
		int count = units.Count;
		int oppCount = opposingUnits != null ? opposingUnits.Count : 0;
		for (int i = 0; i < count; i++)
		{
			var a = units[i];
			if (!IsInstanceValid(a) || a.IsDead || a.IsLooter) continue;

			Vector2 push = Vector2.Zero;
			Vector2 posA = a.GlobalPosition;
			for (int j = 0; j < count; j++)
			{
				if (i == j) continue;
				var b = units[j];
				if (!IsInstanceValid(b) || b.IsDead || b.IsLooter) continue;

				Vector2 delta = posA - b.GlobalPosition;
				float dSq = delta.LengthSquared();
				if (dSq >= minSpacingSq) continue;

				if (dSq < 1f)
				{
					float angle = ((i * 73 + j * 137) % 360) * (Mathf.Pi / 180f);
					push += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 26f;
				}
				else
				{
					float d = Mathf.Sqrt(dSq);
					push += (delta / d) * ((minSpacing - d) * 0.72f);
				}
			}

			// Giãn nhẹ 2 phe khi chồng khít lên nhau ngay tâm Ngã Tư để nhìn rõ từng tiểu thương
			for (int j = 0; j < oppCount; j++)
			{
				var opp = opposingUnits[j];
				if (!IsInstanceValid(opp) || opp.IsDead || opp.IsLooter) continue;
				Vector2 delta = posA - opp.GlobalPosition;
				float dSq = delta.LengthSquared();
				if (dSq >= crossTeamSpacingSq || dSq < 0.5f) continue;
				float d = Mathf.Sqrt(dSq);
				push += (delta / d) * ((crossTeamSpacing - d) * 0.45f);
			}

			// Tự động dạt nhẹ hai bên quanh thủ lĩnh Đoàn VIP để đoàn diễu hành nổi bật, không bị lấp giữa đám đông
			if (vipLeaderPos.HasValue)
			{
				Vector2 deltaVip = posA - vipLeaderPos.Value;
				float dVipSq = deltaVip.LengthSquared();
				if (dVipSq < vipPartingRadiusSq)
				{
					float dVip = Mathf.Sqrt(Mathf.Max(1f, dVipSq));
					Vector2 dirOut = dVipSq < 1f ? new Vector2(0f, 1f) : (deltaVip / dVip);
					push += dirOut * ((vipPartingRadius - dVip) * 0.62f);
				}
			}

			a.ApplyCrowdSeparation(push, dt);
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
		float allyAmmoRatio = _allyDefenseReloadTimer > 0f ? 1f - (_allyDefenseReloadTimer / Mathf.Max(0.1f, allyReloadSec)) : 0f;
		var allyFoodTex = LoadFoodTex(allyCfg.IconPath);
		_allyAmmoVisual?.SyncAmmo(_allyDefenseAmmo, allyAmmoCap, allyAmmoRatio, _allyDefenseReloadTimer > 0f, _allyBurstRemaining > 0f, allyFoodTex);
		_allySecondaryAmmoVisual?.SyncAmmo(_allyDefenseAmmo, allyAmmoCap, allyAmmoRatio, _allyDefenseReloadTimer > 0f, _allyBurstRemaining > 0f, allyFoodTex);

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
		float enemyAmmoRatio = _enemyDefenseReloadTimer > 0f ? 1f - (_enemyDefenseReloadTimer / Mathf.Max(0.1f, enemyReloadSec)) : 0f;
		var enemyFoodTex = LoadFoodTex(enemyCfg.IconPath);
		_enemyAmmoVisual?.SyncAmmo(_enemyDefenseAmmo, enemyAmmoCap, enemyAmmoRatio, _enemyDefenseReloadTimer > 0f, _enemyBurstRemaining > 0f, enemyFoodTex);
		_enemySecondaryAmmoVisual?.SyncAmmo(_enemyDefenseAmmo, enemyAmmoCap, enemyAmmoRatio, _enemyDefenseReloadTimer > 0f, _enemyBurstRemaining > 0f, enemyFoodTex);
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
		Vector2 primaryGate = isAlly ? AllyBasePos : EnemyBasePos;
		Vector2 secondaryGate = isAlly ? AllySecondaryBasePos : EnemySecondaryBasePos;
		var ruined = isAlly ? _allyGateRuined : _enemyGateRuined;
		bool primaryAlive = !HasCrossMap || !ruined[0];
		bool checkSecondary = HasCrossMap && secondaryGate != Vector2.Zero && !ruined[1];
		if (HasCrossMap && !primaryAlive && !checkSecondary) return null;

		float DistanceToNearestOwnGate(BattleUnit u)
		{
			if (!HasCrossMap) return Mathf.Abs(u.GlobalPosition.X - frontX);
			Vector2 pos = u.IsLooter ? u.GlobalPosition : u.FootGlobalPosition;
			float d1 = primaryAlive ? pos.DistanceTo(primaryGate) : float.MaxValue;
			float d2 = checkSecondary ? pos.DistanceTo(secondaryGate) : float.MaxValue;
			return Mathf.Min(d1, d2);
		}

		if (cfg.TargetsAllies)
		{
			var friends = isAlly ? _allyUnits : _enemyUnits;
			BattleUnit best = null;
			float bestScore = float.MaxValue;
			for (int i = 0; i < friends.Count; i++)
			{
				var u = friends[i];
				if (!IsInstanceValid(u) || u.IsDead) continue;
				float dist = DistanceToNearestOwnGate(u);
				if (dist > searchRange) continue;
				// Ưu tiên đồng minh đang mất máu nhiều nhất gần cổng chợ
				float hpRatio = (float)u.CurrentHp / Mathf.Max(1, u.MaxHp);
				float score = hpRatio * 1000f + dist * 0.25f;
				if (score < bestScore)
				{
					bestScore = score;
					best = u;
				}
			}
			return best;
		}

		var foes = isAlly ? _enemyUnits : _allyUnits;
		if (HasCrossMap)
		{
			BattleUnit best = null;
			float bestDist = searchRange + 150f;
			for (int i = 0; i < foes.Count; i++)
			{
				var u = foes[i];
				if (!IsInstanceValid(u) || !u.IsTargetableByMarketDefense) continue;
				float d = DistanceToNearestOwnGate(u);
				float effRange = u.IsLooter ? (searchRange + 150f) : searchRange;
				if (d <= effRange && d < bestDist)
				{
					bestDist = d;
					best = u;
				}
			}
			return best;
		}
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

		BattleUnit threat = HasCrossMap
			? FindMarketDefenseTarget(cfg, isAlly, extraRange: 140f)
			: FindClosestUnitToX(isAlly ? _enemyUnits : _allyUnits, isAlly ? AllyBaseFrontX : EnemyBaseFrontX, cfg.Range + 110f);
		if (threat != null)
		{
			LaunchMarketFoodThrow(cfg, threat, isAlly: isAlly, isBurstShot: true);
		}
	}

	private void LaunchMarketFoodThrow(MarketDefenseTierConfig cfg, BattleUnit primaryTarget, bool isAlly, bool isBurstShot)
	{
		if (primaryTarget == null || !IsInstanceValid(primaryTarget)) return;

		Vector2 fallbackImpact = primaryTarget.GlobalPosition + new Vector2(0f, -26f);

		// Trên map Dấu Cộng 4 hướng, chỉ ném từ cổng còn đứng (không bao giờ ném từ cổng đã sập!)
		Vector2 secondaryGate = isAlly ? AllySecondaryBasePos : EnemySecondaryBasePos;
		Vector2 primaryGate = isAlly ? AllyBasePos : EnemyBasePos;
		var ruined = isAlly ? _allyGateRuined : _enemyGateRuined;
		bool primaryAlive = !HasCrossMap || !ruined[0];
		bool secondaryAlive = HasCrossMap && secondaryGate != Vector2.Zero && !ruined[1];
		if (HasCrossMap && !primaryAlive && !secondaryAlive) return;
		bool useSecondaryGate = secondaryAlive
			&& (!primaryAlive || primaryTarget.GlobalPosition.DistanceTo(secondaryGate) < primaryTarget.GlobalPosition.DistanceTo(primaryGate));
		if (useSecondaryGate)
		{
			Vector2 secLaunch = secondaryGate + new Vector2(0f, isAlly ? -160f : -160f);
			SpawnParabolicFoodProjectile(
				secLaunch,
				fallbackImpact,
				cfg.IconPath,
				cfg.SplatColor,
				isBurstShot ? 1.18f : 1.0f,
				() => ResolveMarketFoodImpact(cfg, primaryTarget, fallbackImpact, isAlly, isBurstShot));
			return;
		}

		// Chọn tiểu thương Thủ Chợ dạt bên trái/phải (cánh trên/dưới) luân phiên ném thực phẩm từ đúng tay nhân vật!
		var defenders = isAlly ? _allyDefenders : _enemyDefenders;
		int activeCount = (isAlly ? _marketLevel : _enemyMarketLevel) >= 2 ? 2 : 1;
		int idx = isAlly
			? (_allyDefenderCursor++ % activeCount)
			: (_enemyDefenderCursor++ % activeCount);

		MarketDefenderActor thrower = idx < defenders.Length ? defenders[idx] : null;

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
			? (_enemyBuffShieldTimer > 0f ? 0.70f : 1.0f)
			: (_buffShieldTimer > 0f ? 0.70f : 1.0f);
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

			SpawnFloatingText($"-{dealt}", foe.GlobalPosition + new Vector2(0, -126), cfg.SplatColor.Lightened(0.25f), isDamageNumber: true);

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

	private void OnCharacterSlotDraggedToLane(int slotIndex, int targetLane)
	{
		// Nếu bật "Kéo thả tự động ghim mục tiêu", đồng bộ mục tiêu ghim theo nơi thả thẻ
		if (Is2v2Mode && _data != null && _data.DragDeployPinsTarget)
		{
			SetLocalSelectedLane(targetLane);
		}
		OnCharacterSlotPressedWithLane(slotIndex, Is2v2Mode ? targetLane : null);
	}

	private void OnCharacterSlotPressed(int slotIndex) => OnCharacterSlotPressedWithLane(slotIndex, null);

	private void OnCharacterSlotPressedWithLane(int slotIndex, int? draggedLaneOverride)
	{
		bool tutorialAllowSlot0 = _pausedByTutorial
			&& _battleTutorialStep == BattleTutorialStep.Step1_DeployUnit
			&& slotIndex == 0;
		if ((_isPaused && !tutorialAllowSlot0) || _matchEnded || _economy == null) return;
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

		if (tutorialAllowSlot0) _economy.IsPaused = false;
		if (!_economy.TryDeployCharacter(profile))
		{
			if (tutorialAllowSlot0) _economy.IsPaused = true;
			AudioManager.Instance?.PlaySfx("error", -14f);
			return;
		}
		if (tutorialAllowSlot0) OnBattleTutorialUnitDeployed();

		_unitsDeployedCount++;
		float hpAndDmgMult = 1f + _craftLevel * 0.12f;
		int maxCrossLane = HasCrossMap ? (_vipActive ? 3 : 2) : 1;
		int chosenLaneIdx = Is2v2Mode
			? Mathf.Clamp(draggedLaneOverride ?? LocalSelectedLane, 0, maxCrossLane)
			: _allyLaneCursor % LaneYOffsets.Length;
		float chosenFlankSide = IsLooterProfile(profile) ? ((_allyLooterFlankCursor % 2 == 0) ? -1f : 1f) : -1f;
		var spawned = SpawnUnit(profile, isAlly: true, hpAndDmgMult, unitLevelOverride: Math.Max(1, profile.UpgradeLevel) + _craftLevel, laneIdxOverride: chosenLaneIdx, flankSideOverride: chosenFlankSide, ownerSlot: LocalSlotIndex);
		if (IsLooterProfile(profile)) SyncLooterActiveCapHud();

		if (spawned != null)
		{
			AudioManager.Instance?.PlaySpawnSfx();
			if (Is2v2Mode && HasCrossMap && draggedLaneOverride.HasValue)
			{
				string orderTag = chosenLaneIdx switch
				{
					3 => spawned.IsLooter ? "→ Móc túi Đoàn VIP" : "→ Săn Đoàn VIP",
					2 => spawned.IsLooter
						? $"→ Tiếp tế Chợ {GetGateOwnerLabel(true, (LocalSlotIndex ^ 1) & 1, true)}"
						: $"→ Chi viện {GetGateOwnerLabel(true, (LocalSlotIndex ^ 1) & 1, true)}",
					1 => $"→ Công {GetGateOwnerLabel(false, 1, true)}",
					_ => $"→ Công {GetGateOwnerLabel(false, 0, true)}"
				};
				Color tagCol = chosenLaneIdx switch
				{
					3 => new Color(1f, 0.90f, 0.34f, 1f),
					2 => new Color(0.42f, 0.98f, 0.88f, 1f),
					_ => new Color(1f, 0.72f, 0.44f, 1f)
				};
				SpawnFloatingText(orderTag, spawned.GlobalPosition + new Vector2(0f, -152f), tagCol);
			}
		}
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
				["unitLevel"] = Math.Max(1, profile.UpgradeLevel) + _craftLevel,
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
		int ownerSlot = -1,
		float? initialProgressOverride = null)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return null;
		if (Is2v2Mode)
		{
			if (ownerSlot is < 0 or > 3 || IsAllySlot(ownerSlot) != isAlly) return null;
			if (ActiveCount(ownerSlot) >= _playerSlots[ownerSlot].MaxUnits) return null;
			laneIdxOverride = Mathf.Clamp(laneIdxOverride ?? _playerSlots[ownerSlot].SelectedLane, 0, HasCrossMap ? 3 : 1);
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
		if (Is2v2Mode && HasCrossMap)
		{
			// Giữ nguyên đầy đủ 4 mục tiêu 0..3 (Công Địch 1 / Công Địch 2 / Chi viện / Săn VIP), KHÔNG modulo theo LaneYOffsets (3)!
			laneIdx = Mathf.Clamp(laneIdxOverride ?? _playerSlots[ownerSlot].SelectedLane, 0, 3);
		}
		else if (laneIdxOverride.HasValue)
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
			if (HasCrossMap)
			{
				// Nếu Tý Chuột được kéo đi Chi viện (lane 2), xuất phát thẳng từ cánh Chợ Đồng Đội để móc cánh & tiếp tế!
				int looterStartSlot = (laneIdx == 2 && ownerSlot >= 0) ? (ownerSlot ^ 1) : ownerSlot;
				Vector2 crossHomePos = ResolveCrossMapHomeBasePos(isAlly, looterStartSlot);
				var (crossTargetPos, _, _) = ResolveLooterTarget(isAlly, laneIdx, ownerSlot);
				spawnPos = BattleUnit.GetCrossMapLooterStartPos(crossHomePos, crossTargetPos, isTop);
				laneY = spawnPos.Y;
			}
			else if (hasBanks)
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
			laneY = AllyBasePos.Y + LaneYOffsets[Mathf.PosMod(laneIdx, LaneYOffsets.Length)];
			spawnPos = new Vector2(isAlly ? AllySpawnX : EnemySpawnX, laneY);
		}

		if (explicitPosOverride.HasValue)
		{
			spawnPos = explicitPosOverride.Value;
			laneY = explicitPosOverride.Value.Y;
		}

		int baseCharLv = (isAlly && profile != null) ? Math.Max(1, profile.UpgradeLevel) : 1;
		int unitLevel = unitLevelOverride ?? (isAlly ? (baseCharLv + _craftLevel) : (IsOnlinePvp ? (1 + _enemyCraftLevel) : (1 + Mathf.Max(0, _enemyMarketLevel - 1))));
		var unit = new BattleUnit
		{
			Position = spawnPos
		};
		unit.Initialize(profile, isAlly, laneY, statMult, unitLevel, flankSide, AllyBasePos.Y);
		Color unitTint = CharacterVisualCatalog.GetEffectiveTintWithSkin(profile, isAlly ? _data?.EquippedShopSkinId : null);
		unit.ApplyVisualTint(unitTint);

		// Bù trễ mạng khi nhận lính PvP từ máy đối thủ để 2 màn hình khớp vị trí ngay từ frame đầu
		float catchupDist = (!explicitPosOverride.HasValue && !isLooter && latencyCatchupSec > 0.01f)
			? Mathf.Min(150f, unit.MoveSpeed * Mathf.Clamp(latencyCatchupSec, 0f, 0.55f))
			: 0f;
		if (catchupDist > 0.01f && !(Is2v2Mode && HasDualLanes))
		{
			unit.Position = new Vector2(unit.Position.X + dirOut * catchupDist, unit.Position.Y);
		}

		parent.AddChild(unit);
		if (Is2v2Mode)
		{
			ConfigureDuoUnit(unit, ownerSlot, laneIdx, isAlly, initialProgressOverride ?? 0f);
			if (catchupDist > 0.01f && HasDualLanes && !isLooter)
			{
				unit.AdvancePathByPixels(catchupDist);
			}
			if (!IsPvpClient && !explicitPosOverride.HasValue) _playerSlots[ownerSlot].UnitsDeployed++;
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
				int cleansedCount = 0;
				for (int i = 0; i < _allyUnits.Count; i++)
				{
					var u = _allyUnits[i];
					if (IsInstanceValid(u) && !u.IsDead)
					{
						if (u.IsFrozen || u.IsSlowed || u.IsWeakened) cleansedCount++;
						u.CleanseNegativeEffects();
						int h = u.HealPercent(0.45f);
						if (h > 0) SpawnFloatingText($"+{h}", u.GlobalPosition + new Vector2(0, -110), new Color(0.46f, 1f, 0.68f, 1f));
						healedCount++;
					}
				}
				string cleanseText = cleansedCount > 0 ? $" & giải khống chế ({cleansedCount})" : " & giải khống chế";
				_hud?.ShowEventBanner($"Bình Trà Thảo Mộc! Hồi +45% máu{cleanseText} cho {healedCount} tiểu thương", new Color(0.54f, 1f, 0.86f, 1f), 2.2f);
				break;

			case "item_gio_hang":
				_buffMoveSpeedTimer = Mathf.Max(_buffMoveSpeedTimer, 14f);
				_buffAttackSpeedTimer = Mathf.Max(_buffAttackSpeedTimer, 14f);
				slot.ActiveRemaining = 14f;
				_hud?.ShowEventBanner("Trống Thúc Chợ! +35% tốc chạy & +20% tốc đánh (14s)", new Color(1f, 0.88f, 0.44f, 1f), 2.2f);
				break;

			case "item_nuoc_mia":
				_buffDamageTimer = Mathf.Max(_buffDamageTimer, 16f);
				slot.ActiveRemaining = 16f;
				_hud?.ShowEventBanner("Ớt Hiểm Cay Nồng! +30% sát thương toàn đội (16s)", new Color(1f, 0.56f, 0.36f, 1f), 2.2f);
				break;

			case "item_giap_noi":
				_buffShieldTimer = Mathf.Max(_buffShieldTimer, 14f);
				int baseHealed = HealTeamBase(isAlly: true, 220);
				if (baseHealed > 0)
				{
					SpawnFloatingText($"+{baseHealed} HP Chợ", AllyBasePos + new Vector2(80, -140), new Color(0.56f, 0.94f, 1f, 1f));
				}
				slot.ActiveRemaining = 14f;
				_hud?.ShowEventBanner(
					baseHealed > 0
						? $"Chiêng Đồng Hộ Chợ! Giảm 30% sát thương (14s) & +{baseHealed} HP Chợ"
						: "Chiêng Đồng Hộ Chợ! Giảm 30% sát thương nhận (14s)",
					new Color(0.66f, 0.92f, 1f, 1f), 2.2f);
				break;

			case "item_bua_x2":
				GrantMatchGold(60, AllyBasePos + new Vector2(120, -40));
				_buffCashDoubleTimer = Mathf.Max(_buffCashDoubleTimer, 20f);
				slot.ActiveRemaining = 20f;
				_hud?.ShowEventBanner("Lộc Vàng Thần Tài! +60 Tiền lẻ & nhân đôi doanh thu (20s)", new Color(1f, 0.90f, 0.34f, 1f), 2.2f);
				break;

			case "item_hat_giong":
				_economy?.GrantBonusRadishes(4, 2);
				_buffRedBoostTimer = Mathf.Max(_buffRedBoostTimer, 10f);
				_buffWhiteBoostTimer = Mathf.Max(_buffWhiteBoostTimer, 10f);
				slot.ActiveRemaining = 10f;
				_hud?.ShowEventBanner("Gánh Bội Thu! +4 CCĐ, +2 CCT & tăng +60% tốc sinh (10s)", new Color(0.54f, 0.98f, 0.66f, 1f), 2.2f);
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
		bool blockedByOtherPause = _pausedByPauseModal || _pausedByBranchPicker
			|| (_pausedByTutorial && _battleTutorialStep != BattleTutorialStep.Step4_Upgrade);
		if (blockedByOtherPause || _matchEnded || _economy == null) return;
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
			{
				int effectiveMaxHp = GetEffectiveSurvivingMaxHp(isAlly: true);
				if (_quickRepairCooldown > 0.05f || _allyHp >= effectiveMaxHp || !_economy.TrySpendMatchGold(QuickRepairCost))
				{
					AudioManager.Instance?.PlaySfx("error", -14f);
					return;
				}
				_quickRepairCooldown = QuickRepairCooldownSeconds;
				int actualHealed = HealTeamBase(isAlly: true, QuickRepairHealAmount);
				SyncBaseWorldHpBars();
				SpawnBoostFloatingText($"+{actualHealed} Máu Chợ", AllyBasePos + new Vector2(85, -215), new Color(0.46f, 1f, 0.68f, 1f));
				_hud?.ShowEventBanner($"Sửa Chợ Nhanh! Hồi ngay +{actualHealed} Máu Chợ", new Color(0.56f, 1f, 0.72f, 1f), 2.0f);
				if (IsOnlinePvp)
				{
					_realtime.SendBattleAction("quick_repair", new { heal = actualHealed });
				}
				break;
			}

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
			RecomputePauseState();
		}
		_hud.ToggleUpgradeDrawer(false);
		_hud.ShowDefenseBranchPicker(MarketDefenseCatalog.GetSelectableBranches(), MarketDefenseCatalog.BranchUnlockCost);
	}

	private void OnDefenseBranchModalClosed()
	{
		if (!_pausedByBranchPicker) return;
		_pausedByBranchPicker = false;
		RecomputePauseState();
	}

	private void OnDefenseBranchSelected(MarketDefenseBranchId branchId)
	{
		_pausedByBranchPicker = false;
		RecomputePauseState();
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

	private (Vector2 TargetPos, Vector2? BankPos, int GateIdx) ResolveLooterTarget(bool isAlly, int laneIndex, int ownerSlot = -1)
	{
		if (!HasCrossMap)
		{
			return (isAlly ? EnemyBasePos : AllyBasePos, isAlly ? _enemyBankPos : _allyBankPos, 0);
		}
		int idx;
		if (laneIndex == 2 && ownerSlot >= 0)
		{
			// Chi viện đồng đội: ưu tiên móc Chợ địch đối diện với cánh của đồng đội để giảm áp lực trực tiếp
			idx = (ownerSlot ^ 1) & 1;
		}
		else
		{
			idx = laneIndex == 1 ? 1 : 0;
		}
		var ruined = isAlly ? _enemyGateRuined : _allyGateRuined;
		if (ruined[idx] && !ruined[1 - idx]) idx = 1 - idx;

		Vector2 primaryPos = isAlly ? EnemyBasePos : AllyBasePos;
		Vector2 secondaryPos = isAlly ? EnemySecondaryBasePos : AllySecondaryBasePos;
		Vector2 targetPos = (idx == 1 && secondaryPos != Vector2.Zero) ? secondaryPos : primaryPos;
		// Trên bản đồ 2v2 Dấu Cộng, luôn cướp ngay sạp mặt tiền Chợ địch (trong tầm Thủ Chợ), KHÔNG kéo ra tận Ngân Hàng cuối hẻm (+940px)
		return (targetPos, null, idx);
	}

	private int ResolveCrossGateIdxForUnit(bool targetIsAlly, BattleUnit attacker)
	{
		var ruined = targetIsAlly ? _allyGateRuined : _enemyGateRuined;
		int idx = 0;
		if (attacker != null)
		{
			Vector2 secPos = targetIsAlly ? AllySecondaryBasePos : EnemySecondaryBasePos;
			if (secPos != Vector2.Zero && attacker.CurveTargetPos != Vector2.Zero)
			{
				Vector2 priPos = targetIsAlly ? AllyBasePos : EnemyBasePos;
				idx = attacker.CurveTargetPos.DistanceSquaredTo(secPos) < attacker.CurveTargetPos.DistanceSquaredTo(priPos) ? 1 : 0;
			}
			else
			{
				idx = attacker.LaneIndex == 1 ? 1 : 0;
			}
		}
		if (ruined[idx] && !ruined[1 - idx]) idx = 1 - idx;
		return idx;
	}

	private int GetEffectiveSurvivingMaxHp(bool isAlly)
	{
		int maxTotal = isAlly ? _allyMaxHp : _enemyMaxHp;
		if (!HasCrossMap) return maxTotal;
		var ruined = isAlly ? _allyGateRuined : _enemyGateRuined;
		int perGateMax = Mathf.Max(1, maxTotal / 2);
		int aliveGates = (!ruined[0] ? 1 : 0) + (!ruined[1] ? 1 : 0);
		return aliveGates > 0 ? aliveGates * perGateMax : maxTotal;
	}

	private void SyncGatesFromExternalTotal(bool isAlly)
	{
		if (!HasCrossMap) return;
		var gates = isAlly ? _allyGateHp : _enemyGateHp;
		var ruined = isAlly ? _allyGateRuined : _enemyGateRuined;
		int total = isAlly ? _allyHp : _enemyHp;
		int maxTotal = isAlly ? _allyMaxHp : _enemyMaxHp;
		int perGateMax = Mathf.Max(1, maxTotal / 2);
		if (isAlly) _allyGateMaxHp = perGateMax;
		else _enemyGateMaxHp = perGateMax;

		int curSum = gates[0] + gates[1];
		int diff = total - curSum;
		if (diff == 0) return;

		int aliveCount = (!ruined[0] ? 1 : 0) + (!ruined[1] ? 1 : 0);
		if (aliveCount == 0)
		{
			gates[0] = Mathf.Clamp(total / 2, 0, perGateMax);
			gates[1] = Mathf.Clamp(total - gates[0], 0, perGateMax);
		}
		else if (aliveCount == 1)
		{
			int a = !ruined[0] ? 0 : 1;
			gates[a] = Mathf.Clamp(gates[a] + diff, 0, perGateMax);
			gates[1 - a] = 0;
		}
		else
		{
			int half = diff / 2;
			gates[0] = Mathf.Clamp(gates[0] + half, 0, perGateMax);
			gates[1] = Mathf.Clamp(gates[1] + (diff - half), 0, perGateMax);
		}
		if (isAlly) _allyHp = gates[0] + gates[1];
		else _enemyHp = gates[0] + gates[1];
	}

	private void RedirectUnitsAwayFromRuinedGate(bool targetIsAlly, int ruinedIdx)
	{
		int fallbackLane = ruinedIdx == 0 ? 1 : 0;
		var attackers = targetIsAlly ? _enemyUnits : _allyUnits;
		for (int i = 0; i < attackers.Count; i++)
		{
			var u = attackers[i];
			if (!IsInstanceValid(u) || u.IsDead || u.IsLooter) continue;
			if (u.LaneIndex == ruinedIdx)
			{
				RebindUnitToLaneRoute(u, fallbackLane, allowMidWaypoint: true);
			}
		}
	}

	private void MarkGateRuined(bool isAlly, int gateIdx)
	{
		var ruined = isAlly ? _allyGateRuined : _enemyGateRuined;
		if (ruined[gateIdx]) return;
		ruined[gateIdx] = true;
		var node = isAlly
			? (gateIdx == 1 ? _allySecondaryBaseNode : _allyBaseNode)
			: (gateIdx == 1 ? _enemySecondaryBaseNode : _enemyBaseNode);
		if (IsInstanceValid(node)) node.Modulate = new Color(0.42f, 0.38f, 0.36f, 0.72f);

		if (!ruined[1 - gateIdx])
		{
			string ownerName = GetGateOwnerLabel(isAlly, gateIdx, shortName: false);
			string survivorName = GetGateOwnerLabel(isAlly, 1 - gateIdx, shortName: false);
			if (!isAlly)
			{
				Vector2 gPos = gateIdx == 1 && EnemySecondaryBasePos != Vector2.Zero ? EnemySecondaryBasePos : EnemyBasePos;
				GrantMatchGold(150, gPos + new Vector2(0f, -120f));
				_hud?.ShowEventBanner($"Phá sập Chợ {ownerName}! +150 Tiền lẻ", new Color(1f, 0.92f, 0.34f, 1f), 2.8f);
			}
			else if (ownerName == "Bạn")
			{
				_hud?.ShowEventBanner($"Chợ Bạn đã sập! Quân của bạn sẽ dồn xuất kích từ Chợ {survivorName}!", new Color(1f, 0.62f, 0.44f, 1f), 3.4f);
			}
			else
			{
				_hud?.ShowEventBanner($"Chợ {ownerName} đã sập! Toàn đội dồn sức giữ Chợ {survivorName}!", new Color(1f, 0.56f, 0.44f, 1f), 3.2f);
			}
			RedirectUnitsAwayFromRuinedGate(isAlly, gateIdx);
		}
	}

	private void ClearVipCaravan()
	{
		for (int i = 0; i < _vipMembers.Count; i++)
		{
			if (IsInstanceValid(_vipMembers[i].Root))
			{
				MapPropOccluder.UnregisterCharacter(_vipMembers[i].Root);
				_vipMembers[i].Root.QueueFree();
			}
		}
		_vipMembers.Clear();
		ClearVipPendingSkillCasts();
		if (IsInstanceValid(_vipArenaRing))
		{
			_vipArenaRing.QueueFree();
			_vipArenaRing = null;
		}
		_vipState = VipBehaviorState.Patrolling;
		_vipLeaderShield = 0;
		_vipLeaderShieldTimer = 0f;
		_vipEscortFrenzyTimer = 0f;
		_vipLastThreatTimer = 0f;
		_vipDisengageTimer = 0f;
		_vipVisitPauseTimer = 0f;
		_hud?.Minimap?.SetVipCaravanPosition(null);
		ReleaseVipHuntersToStandingGate();
	}

	private void ClearVipPendingSkillCasts()
	{
		for (int i = 0; i < _vipPendingCasts.Count; i++)
		{
			if (IsInstanceValid(_vipPendingCasts[i].VisualNode))
			{
				_vipPendingCasts[i].VisualNode.QueueFree();
			}
		}
		_vipPendingCasts.Clear();
	}

	private void EnsureVipArenaRing(Node parent)
	{
		if (IsInstanceValid(_vipArenaRing) || parent == null) return;
		bool isMatriarch = _vipArchetype == 1;
		_vipArenaRing = new VipArenaRingNode
		{
			Name = "VipBossArenaRing",
			ArenaRadius = VipArenaRadius,
			AccentColor = isMatriarch ? new Color(1f, 0.34f, 0.50f, 1f) : new Color(1f, 0.78f, 0.18f, 1f),
			ZAsRelative = false,
			ZIndex = 11,
			Position = _vipAnchorPos != Vector2.Zero ? _vipAnchorPos : _vipLeaderPos,
			Visible = false
		};
		parent.AddChild(_vipArenaRing);
	}

	private void SpawnVipShockwave(Vector2 pos, float radius, Color color, bool inward = false)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var wave = new VipShockwaveBurstNode(radius, color, inward)
		{
			Position = pos,
			ZAsRelative = false,
			ZIndex = 15
		};
		parent.AddChild(wave);
	}

	private float GetMinDistanceToAnyMarketBase(Vector2 pos)
	{
		float d = pos.DistanceTo(AllyBasePos);
		d = Mathf.Min(d, pos.DistanceTo(EnemyBasePos));
		if (AllySecondaryBasePos != Vector2.Zero) d = Mathf.Min(d, pos.DistanceTo(AllySecondaryBasePos));
		if (EnemySecondaryBasePos != Vector2.Zero) d = Mathf.Min(d, pos.DistanceTo(EnemySecondaryBasePos));
		return d;
	}

	private int CountCombatUnitsNear(Vector2 pos, float radius)
	{
		float rSq = radius * radius;
		int count = 0;
		for (int i = 0; i < _allyUnits.Count; i++)
		{
			var u = _allyUnits[i];
			if (IsInstanceValid(u) && !u.IsDead && !u.IsLooter && u.FootGlobalPosition.DistanceSquaredTo(pos) <= rSq) count++;
		}
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var u = _enemyUnits[i];
			if (IsInstanceValid(u) && !u.IsDead && !u.IsLooter && u.FootGlobalPosition.DistanceSquaredTo(pos) <= rSq) count++;
		}
		return count;
	}

	private Vector2 ClampVipToMapBounds(Vector2 pos)
	{
		if (_camera == null) return pos;
		Rect2 bounds = _camera.GetMapBounds();
		if (bounds.Size.X < 400f || bounds.Size.Y < 400f) return pos;
		const float margin = 120f;
		return new Vector2(
			Mathf.Clamp(pos.X, bounds.Position.X + margin, bounds.End.X - margin),
			Mathf.Clamp(pos.Y, bounds.Position.Y + margin, bounds.End.Y - margin));
	}

	/// <summary>
	/// Diễu hành thông minh: đánh giá trực tiếp mật độ quân, khoảng cách tới 4 Chợ, chướng ngại vật
	/// và thế trận hiện tại để chọn bãi đất trống thoáng đãng (tránh kẹt đá, tránh đi qua Chợ, tránh chìm giữa đám đông).
	/// </summary>
	private Vector2 ChooseSmartVipStop(Vector2 fromPos, Vector2 avoidPos)
	{
		Vector2[] offsets =
		{
			new(-350f, -295f), new(350f, -295f), new(-350f, 295f), new(350f, 295f),
			new(-510f, -430f), new(510f, -430f), new(-510f, 430f), new(510f, 430f)
		};
		float allyPct = _allyMaxHp > 0 ? (float)_allyHp / _allyMaxHp : 1f;
		float enemyPct = _enemyMaxHp > 0 ? (float)_enemyHp / _enemyMaxHp : 1f;
		Vector2 currentHeading = _vipMoveDir.LengthSquared() > 0.01f ? _vipMoveDir.Normalized() : Vector2.Right;

		Vector2 bestPos = ResolveObstaclePushOut(MidFlagPos + offsets[0], actorRadius: 76f);
		float bestScore = float.MinValue;

		for (int i = 0; i < offsets.Length; i++)
		{
			Vector2 jitter = new Vector2(_vipRng.Next(-36, 37), _vipRng.Next(-32, 33));
			Vector2 cand = ResolveObstaclePushOut(ClampVipToMapBounds(MidFlagPos + offsets[i] + jitter), actorRadius: 76f);

			float score = (float)_vipRng.Next(-12, 13);
			float baseClearance = GetMinDistanceToAnyMarketBase(cand);
			if (baseClearance < 420f) score -= (420f - baseClearance) * 0.45f;
			else score += Mathf.Min(35f, (baseClearance - 420f) * 0.08f);

			// Tránh đứng trùng điểm cũ hoặc quá sát vị trí hiện tại
			float distFromCur = cand.DistanceTo(fromPos);
			float distFromPrev = cand.DistanceTo(avoidPos);
			if (distFromCur < 280f) score -= 110f;
			if (distFromPrev < 340f) score -= 95f;

			// Đánh giá mật độ quân quanh bãi: thích vùng có 1..4 lính gần để mở giao tranh đẹp, né đám đông hỗn loạn >= 7 lính
			int nearbyUnits = CountCombatUnitsNear(cand, 275f);
			if (nearbyUnits >= 1 && nearbyUnits <= 4) score += 26f;
			else if (nearbyUnits >= 7) score -= (nearbyUnits - 5) * 18f;

			// Cân bằng tinh tế về phía đội đang thua thiệt máu Chợ (nhưng vẫn là bãi cỏ trung lập thoáng)
			if (allyPct + 0.08f < enemyPct && cand.X < MidFlagPos.X) score += 24f;
			else if (enemyPct + 0.08f < allyPct && cand.X > MidFlagPos.X) score += 24f;

			// Ưu tiên đổi góc rẽ tự nhiên (45°..125°) thay vì đi thẳng mù quáng
			Vector2 toCand = cand - fromPos;
			if (toCand.LengthSquared() > 100f)
			{
				float dot = toCand.Normalized().Dot(currentHeading);
				if (dot >= -0.45f && dot <= 0.72f) score += 18f;
			}

			if (score > bestScore)
			{
				bestScore = score;
				bestPos = cand;
			}
		}
		return bestPos;
	}

	private Vector2 ChooseSmartVipExitCorner(Vector2 fromPos)
	{
		Vector2[] corners =
		{
			MidFlagPos + new Vector2(-1360f, -1160f),
			MidFlagPos + new Vector2(1360f, -1160f),
			MidFlagPos + new Vector2(-1360f, 1160f),
			MidFlagPos + new Vector2(1360f, 1160f)
		};
		Vector2 best = ResolveObstaclePushOut(corners[0], actorRadius: 68f);
		float bestScore = float.MinValue;
		for (int i = 0; i < corners.Length; i++)
		{
			Vector2 c = ResolveObstaclePushOut(corners[i], actorRadius: 68f);
			float dist = c.DistanceTo(fromPos);
			// Chọn góc thoát đủ xa để người chơi có cơ hội chặn đánh, đồng thời ít vướng khu đông quân nhất
			float score = Mathf.Clamp(dist, 500f, 1950f) * 0.04f - CountCombatUnitsNear(c, 420f) * 8f + _vipRng.Next(-10, 11);
			if (score > bestScore)
			{
				bestScore = score;
				best = c;
			}
		}
		return best;
	}

	private Vector2 ComputeSmartVipPatrolDir(Vector2 fromPos, Vector2 desiredDir, float actorRadius = 64f)
	{
		Vector2 steer = ComputeObstacleAvoidanceDir(fromPos, desiredDir, actorRadius);
		// Đẩy tiếp tuyến mượt tránh đi cắt ngang sân Chợ của bất kỳ người chơi nào
		Vector2[] bases = { AllyBasePos, EnemyBasePos, AllySecondaryBasePos, EnemySecondaryBasePos };
		for (int i = 0; i < bases.Length; i++)
		{
			if (bases[i] == Vector2.Zero) continue;
			const float safeBaseDist = 420f;
			Vector2 diff = fromPos - bases[i];
			float dist = diff.Length();
			if (dist > 0.01f && dist < safeBaseDist)
			{
				Vector2 away = diff / dist;
				float weight = (safeBaseDist - dist) / safeBaseDist;
				Vector2 tanA = new Vector2(-away.Y, away.X);
				Vector2 tanB = new Vector2(away.Y, -away.X);
				Vector2 slide = tanA.Dot(desiredDir) >= tanB.Dot(desiredDir) ? tanA : tanB;
				steer += away * (weight * 2.4f) + slide * (weight * 1.6f);
			}
		}
		return steer.LengthSquared() > 0.001f ? steer.Normalized() : desiredDir;
	}

	private void ReleaseVipHuntersToStandingGate()
	{
		if (LocalSelectedLane == 3)
		{
			LocalSelectedLane = 0;
			if (_playerSlots[LocalSlotIndex] != null) _playerSlots[LocalSlotIndex].SelectedLane = 0;
			_hud?.UpdateSelectedLane(0);
		}
		RedirectHuntersToEnemyGate(_allyUnits, isAlly: true);
		RedirectHuntersToEnemyGate(_enemyUnits, isAlly: false);
	}

	private void RedirectHuntersToEnemyGate(List<BattleUnit> units, bool isAlly)
	{
		var ruined = isAlly ? _enemyGateRuined : _allyGateRuined;
		int fallbackLane = !ruined[0] ? 0 : 1;
		for (int i = 0; i < units.Count; i++)
		{
			var u = units[i];
			if (!IsInstanceValid(u) || u.IsDead || u.IsLooter || u.LaneIndex != 3) continue;
			if (HasCrossMap)
			{
				RebindUnitToLaneRoute(u, fallbackLane, allowMidWaypoint: true);
			}
			else
			{
				u.LaneIndex = fallbackLane;
			}
		}
	}

	private VipCaravanMember GetNearestAliveVipMember(Vector2 fromPos)
	{
		VipCaravanMember best = null;
		float bestDist = float.MaxValue;
		for (int i = 0; i < _vipMembers.Count; i++)
		{
			var m = _vipMembers[i];
			if (m.IsDead || !IsInstanceValid(m.Root)) continue;
			float d = fromPos.DistanceSquaredTo(m.Root.Position);
			if (d < bestDist) { bestDist = d; best = m; }
		}
		return best;
	}

	private Vector2 ComputeObstacleAvoidanceDir(Vector2 fromPos, Vector2 desiredDir, float actorRadius = 56f)
	{
		Vector2 steer = desiredDir;
		for (int i = 0; i < _mapObstacles.Count; i++)
		{
			var ob = _mapObstacles[i];
			float safeDist = ob.Radius + actorRadius + 78f;
			Vector2 diff = fromPos - ob.Pos;
			float dist = diff.Length();
			if (dist > 0.01f && dist < safeDist)
			{
				Vector2 away = diff / dist;
				float weight = (safeDist - dist) / safeDist;
				// Chọn hướng tiếp tuyến thuận chiều di chuyển để vòng quanh hòn đá / bụi tre thay vì bị kẹt đối đầu
				Vector2 tangentA = new Vector2(-away.Y, away.X);
				Vector2 tangentB = new Vector2(away.Y, -away.X);
				Vector2 slide = tangentA.Dot(desiredDir) >= tangentB.Dot(desiredDir) ? tangentA : tangentB;
				steer += away * (weight * 2.2f) + slide * (weight * 1.9f);
			}
		}
		return steer.LengthSquared() > 0.001f ? steer.Normalized() : desiredDir;
	}

	private Vector2 ResolveObstaclePushOut(Vector2 pos, float actorRadius = 52f)
	{
		Vector2 cur = pos;
		for (int iter = 0; iter < 3; iter++)
		{
			bool pushed = false;
			for (int i = 0; i < _mapObstacles.Count; i++)
			{
				var ob = _mapObstacles[i];
				float minDist = ob.Radius + actorRadius;
				Vector2 diff = cur - ob.Pos;
				float distSq = diff.LengthSquared();
				if (distSq < minDist * minDist)
				{
					float dist = Mathf.Sqrt(Mathf.Max(0.01f, distSq));
					Vector2 away = distSq < 0.01f ? new Vector2(0f, 1f) : (diff / dist);
					cur = ob.Pos + away * (minDist + 2f);
					pushed = true;
				}
			}
			if (!pushed) break;
		}
		return cur;
	}

	private bool TryStepVipHunter(BattleUnit unit, float dt, float speedMult)
	{
		if (!_vipActive) return false;
		var targetVip = GetNearestAliveVipMember(unit.FootGlobalPosition);
		if (targetVip == null) return false;

		Vector2 vipPos = targetVip.Root.Position;
		float distToVip = unit.FootGlobalPosition.DistanceTo(vipPos);
		int stance = ResolveUnitCombatMode(unit);
		bool isDisengaging = unit.ManualDisengageTimer > 0.01f;

		// Đánh giá thông minh xem có nên tạm dừng để giao tranh lính địch trên đường săn Boss hay tiếp tục lao vào Boss:
		// - Đã áp sát bãi Boss (<= 240px): chế độ Thông minh (1) & Đâm thẳng (2) khóa chặt Boss để săn/cướp last-hit chuẩn MOBA!
		// - Đang hành quân tới Boss: tôn trọng Tank chặn đầu, lính chắn trực diện phía trước (góc < 60°), cơ hội 1-hit kill và tự vệ.
		bool commitToBossPit = distToVip <= 240f && (stance >= 1 || isDisengaging);
		if (!commitToBossPit)
		{
			var blockers = unit.IsAlly ? _enemyUnits : _allyUnits;
			Vector2 toVipDir = distToVip > 1f ? (vipPos - unit.FootGlobalPosition) / distToVip : Vector2.Right;
			int closeAggressors = 0;
			bool shouldPauseForEnemy = false;

			for (int i = 0; i < blockers.Count; i++)
			{
				var b = blockers[i];
				if (!IsInstanceValid(b) || b.IsDead || !b.IsTargetableByUnit(unit)) continue;
				Vector2 toB = b.FootGlobalPosition - unit.FootGlobalPosition;
				float d = toB.Length();
				if (d > Mathf.Max(unit.AttackRange + 45f, 220f)) continue;
				if (d <= 125f && b.CurrentCombatTarget == unit) closeAggressors++;

				float fwdDot = d > 1f ? (toB / d).Dot(toVipDir) : 1f;
				float bHpRatio = b.MaxHp > 0 ? (float)b.CurrentHp / b.MaxHp : 1f;

				if (isDisengaging)
				{
					// Đang bứt thoát RoK: chỉ dừng nếu bị Tank địch chặn cứng ngay trước mặt (<= 85px)
					if (b.IsTank && d <= 85f && fwdDot >= 0.55f) { shouldPauseForEnemy = true; break; }
					continue;
				}

				if (stance == 0)
				{
					// Đánh dọc đường: đánh địch trong tầm công hoặc địch chắn trước mặt trong hành lang 195px
					if (d <= unit.AttackRange || (d <= 195f && fwdDot >= 0.20f)) { shouldPauseForEnemy = true; break; }
				}
				else if (stance == 1)
				{
					// Thông minh: chỉ đánh khi bị Tank khiêu khích, địch chắn trực diện phía trước, hoặc địch sắp chết ngay trong tầm
					bool tankBlock = b.IsTank && d <= (unit.IsAssassin ? 95f : 150f) && fwdDot >= 0.15f;
					bool frontBlock = d <= (unit.IsRanged ? 175f : 122f) && fwdDot >= 0.44f;
					bool freeKill = d <= unit.AttackRange && bHpRatio <= 0.34f;
					if (tankBlock || frontBlock || freeKill) { shouldPauseForEnemy = true; break; }
				}
				else
				{
					// Đâm thẳng (chống tự sát): chỉ phá vây nếu bị Tank chặn sát mặt (<= 92px)
					if (b.IsTank && d <= 92f && fwdDot >= 0.50f) { shouldPauseForEnemy = true; break; }
				}
			}

			// Phản xạ tự vệ chống chết vô ích: nếu ở xa Boss và bị 2+ địch vây đánh sát mặt khi máu < 45% -> quay ra phá vây
			float selfHpRatio = unit.MaxHp > 0 ? (float)unit.CurrentHp / unit.MaxHp : 1f;
			if (!shouldPauseForEnemy && !isDisengaging && distToVip > 290f && closeAggressors >= 2 && selfHpRatio <= 0.45f)
			{
				shouldPauseForEnemy = true;
			}

			if (shouldPauseForEnemy)
			{
				return false;
			}
		}

		// Tự động bẻ lái mượt + trượt tiếp tuyến vòng quanh đá/bụi tre thay vì đi xuyên vật cản
		Vector2 goalPos = vipPos;
		float stopDist = Mathf.Max(82f, unit.AttackRange * 0.90f);
		if (distToVip > stopDist + 24f)
		{
			Vector2 rawDir = (goalPos - unit.FootGlobalPosition).Normalized();
			Vector2 safeDir = ComputeObstacleAvoidanceDir(unit.FootGlobalPosition, rawDir, actorRadius: 42f);
			goalPos = unit.FootGlobalPosition + safeDir * distToVip;
		}
		unit.StepTowardWorldPoint(dt, speedMult, goalPos, stopDist);
		Vector2 clearedFoot = ResolveObstaclePushOut(unit.FootGlobalPosition, actorRadius: 34f);
		Vector2 deltaFix = clearedFoot - unit.FootGlobalPosition;
		if (deltaFix.LengthSquared() > 0.25f) unit.GlobalPosition += deltaFix;
		return true;
	}

	private void PlanNextVipSpawn()
	{
		// Tính toán âm thầm để giữ cân bằng (ưu tiên xuất hiện gần phe đang yếu thế hơn 12% máu), nhưng với người chơi vẫn là góc bãi cỏ ngẫu nhiên!
		float allyPct = _allyMaxHp > 0 ? (float)_allyHp / _allyMaxHp : 1f;
		float enemyPct = _enemyMaxHp > 0 ? (float)_enemyHp / _enemyMaxHp : 1f;
		int[] candidates = { 0, 1, 2, 3 }; // 0=NW, 1=NE, 2=SW, 3=SE
		if (allyPct + 0.12f < enemyPct && _vipRng.NextDouble() < 0.70)
		{
			candidates = new[] { 0, 2 }; // Phía Tây gần Chợ Ta hơn
		}
		else if (enemyPct + 0.12f < allyPct && _vipRng.NextDouble() < 0.70)
		{
			candidates = new[] { 1, 3 }; // Phía Đông gần Chợ Địch hơn
		}

		int nextDir = candidates[_vipRng.Next(0, candidates.Length)];
		if (nextDir == _vipLastDirIdx)
		{
			nextDir = candidates[(Array.IndexOf(candidates, nextDir) + 1) % candidates.Length];
			if (nextDir == _vipLastDirIdx) nextDir = (nextDir + 1) % 4;
		}
		_vipDirIdx = nextDir;
		_vipLastDirIdx = nextDir;
		// Random giữa 2 thủ lĩnh VIP khác nhau (đợt sau ưu tiên 75% luân phiên sang người còn lại cho đa dạng)
		int nextArch = _vipLastArchetype < 0
			? _vipRng.Next(0, 2)
			: (_vipRng.NextDouble() < 0.75 ? (1 - _vipLastArchetype) : _vipLastArchetype);
		_vipArchetype = nextArch;
		_vipLastArchetype = nextArch;
		string[] namePool = _vipArchetype == 1 ? VipMatriarchNames : VipMerchantNames;
		_vipNameIdx = _vipRng.Next(0, namePool.Length);
		_vipHasPendingPlan = true;
		_vipAnnouncedCountdown = false;
	}

	private void SpawnVipCaravanSquad()
	{
		ClearVipCaravan();
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		if (!_vipHasPendingPlan) PlanNextVipSpawn();
		_vipHasPendingPlan = false;
		_vipAnnouncedCountdown = false;

		// Luôn xuất hiện từ 4 bãi cỏ góc chéo ngoài rìa bản đồ (né đá/tre và TUYỆT ĐỐI không xuất phát từ trong Chợ!)
		switch (_vipDirIdx % 4)
		{
			case 0: // Tây Bắc -> Đông Nam
				_vipStartPos = MidFlagPos + new Vector2(-1360f, -1160f);
				_vipEndPos = MidFlagPos + new Vector2(1360f, 1160f);
				break;
			case 1: // Đông Bắc -> Tây Nam
				_vipStartPos = MidFlagPos + new Vector2(1360f, -1160f);
				_vipEndPos = MidFlagPos + new Vector2(-1360f, 1160f);
				break;
			case 2: // Tây Nam -> Đông Bắc
				_vipStartPos = MidFlagPos + new Vector2(-1360f, 1160f);
				_vipEndPos = MidFlagPos + new Vector2(1360f, -1160f);
				break;
			default: // Đông Nam -> Tây Bắc
				_vipStartPos = MidFlagPos + new Vector2(1360f, 1160f);
				_vipEndPos = MidFlagPos + new Vector2(-1360f, -1160f);
				break;
		}

		// Lộ trình diễu hành thông minh: xuất phát từ 1 góc bãi cỏ ngoài rìa -> dừng ngắm 2 bãi thoáng chiến thuật -> chọn góc thoát hợp lý
		_vipStartPos = ResolveObstaclePushOut(_vipStartPos, actorRadius: 68f);
		_vipLeaderPos = _vipStartPos;
		_vipMoveDir = (MidFlagPos - _vipStartPos).Normalized();
		_vipMidWaypoint = ChooseSmartVipStop(_vipStartPos, _vipStartPos);
		_vipEndPos = ChooseSmartVipExitCorner(_vipMidWaypoint);
		_vipCurrentGoal = _vipMidWaypoint;
		_vipLastStopPos = _vipStartPos;
		_vipVisitedStops = 0;
		_vipVisitPauseTimer = 0f;
		_vipLegIndex = 0;

		_vipMoveDir = (_vipCurrentGoal - _vipStartPos).Normalized();
		Vector2 perp = new Vector2(-_vipMoveDir.Y, _vipMoveDir.X);

		string leaderFrames = GetCurrentVipLeaderFramesPath();
		string vipEscortPath = "res://resources/sprite_frames/vip_escort_frames.tres";
		string escortA = ResourceLoader.Exists(vipEscortPath) ? vipEscortPath : "res://resources/sprite_frames/defender_male_frames.tres";
		string escortB = ResourceLoader.Exists(vipEscortPath) ? vipEscortPath : "res://resources/sprite_frames/defender_female_frames.tres";

		int waveScale = Math.Max(0, _vipWaveCount++);
		int leaderMaxHp = (_vipArchetype == 1 ? 1080 : 1180) + waveScale * 180;
		int escortMaxHp = (_vipArchetype == 1 ? 340 : 380) + waveScale * 55;
		_vipCombatSlowTimer = 0f;
		_vipState = VipBehaviorState.Patrolling;
		_vipAnchorPos = _vipStartPos;
		_vipFocusTargetPos = _vipCurrentGoal;
		_vipLastThreatTimer = 0f;
		_vipDisengageTimer = 0f;
		_vipDisengageHealAccum = 0f;
		_vipSkill1Cooldown = 3.6f;
		_vipSkill2Cooldown = 8.5f;
		_vipSkill2ThresholdStage = 0;
		_vipLeaderShield = 0;
		_vipLeaderShieldMax = 220 + waveScale * 30;
		_vipLeaderShieldTimer = 0f;
		_vipEscortFrenzyTimer = 0f;

		_vipMembers.Add(CreateVipMember(parent, leaderFrames, isLeader: true, maxHp: leaderMaxHp, offset: Vector2.Zero));
		_vipMembers.Add(CreateVipMember(parent, escortA, isLeader: false, maxHp: escortMaxHp, offset: -_vipMoveDir * 116f + perp * 98f));
		_vipMembers.Add(CreateVipMember(parent, escortB, isLeader: false, maxHp: escortMaxHp, offset: -_vipMoveDir * 116f - perp * 98f));
		EnsureVipArenaRing(parent);
		_vipActive = true;
		_vipCaptureProgress = 1f;
		_vipAttackTickAccum = 0f;
		_vipCounterAttackAccum = 0f;
	}

	private VipCaravanMember CreateVipMember(Node parent, string framesPath, bool isLeader, int maxHp, Vector2 offset)
	{
		Vector2 spawnPos = ResolveObstaclePushOut(_vipLeaderPos + offset, isLeader ? 60f : 42f);
		var root = new Node2D
		{
			Name = isLeader ? "VipLeaderBoss" : "VipEscort",
			Position = spawnPos,
			ZAsRelative = false,
			ZIndex = MapPropOccluder.ComputeDepthZ(spawnPos.Y)
		};
		MapPropOccluder.RegisterCharacter(root);

		// Vòng hào quang sáng nổi bật dưới chân (ZIndex = -1 bám mặt đất, nhịp thở rõ giữa đám đông)
		var glow = new Panel
		{
			Size = isLeader ? new Vector2(216f, 84f) : new Vector2(120f, 48f),
			Position = isLeader ? new Vector2(-108f, -28f) : new Vector2(-60f, -16f),
			PivotOffset = isLeader ? new Vector2(108f, 42f) : new Vector2(60f, 24f),
			ZIndex = -1,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		bool isMatriarch = _vipArchetype == 1;
		glow.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = isLeader
				? (isMatriarch ? new Color(0.98f, 0.24f, 0.38f, 0.36f) : new Color(1f, 0.76f, 0.14f, 0.38f))
				: new Color(1f, 0.78f, 0.24f, 0.22f),
			BorderColor = isLeader
				? (isMatriarch ? new Color(1f, 0.80f, 0.44f, 1f) : new Color(1f, 0.92f, 0.34f, 1f))
				: new Color(1f, 0.88f, 0.38f, 0.78f),
			BorderWidthLeft = isLeader ? 5 : 2, BorderWidthTop = isLeader ? 5 : 2, BorderWidthRight = isLeader ? 5 : 2, BorderWidthBottom = isLeader ? 5 : 2,
			CornerRadiusTopLeft = 90, CornerRadiusTopRight = 90, CornerRadiusBottomRight = 90, CornerRadiusBottomLeft = 90
		});
		root.AddChild(glow);

		var frames = GD.Load<SpriteFrames>(framesPath);
		var sprite = new AnimatedSprite2D
		{
			SpriteFrames = frames,
			Scale = isLeader ? new Vector2(0.52f, 0.52f) : new Vector2(0.35f, 0.35f),
			Position = new Vector2(0f, isLeader ? -106f : -72f),
			Modulate = Colors.White
		};
		ApplyVipWalkAnim(sprite);
		root.AddChild(sprite);

		// Khung nhãn tên & thanh máu đặt trên tầng ZIndex cao hơn hẳn nhãn lính thường (2960/2930 > 2900) để KHÔNG BAO GIỜ bị đám đông che khuất!
		var overhead = new Node2D
		{
			Name = "VipOverheadUi",
			ZIndex = isLeader ? 2960 : 2930,
			ZAsRelative = false
		};
		root.AddChild(overhead);

		// Thanh máu mảnh sắc nét (KHÔNG dùng ProgressBar để tránh phình chiều cao mặc định theo font!)
		float barW = isLeader ? 168f : 88f;
		float barH = isLeader ? 13f : 7f;
		float barY = isLeader ? -232f : -152f;
		var track = new Panel
		{
			Position = new Vector2(-barW * 0.5f, barY),
			Size = new Vector2(barW, barH),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		track.AddThemeStyleboxOverride("panel", new StyleBoxFlat
		{
			BgColor = new Color(0.10f, 0.04f, 0.02f, 0.96f),
			BorderColor = new Color(1f, 0.88f, 0.34f, 0.98f),
			BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
			CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5
		});
		overhead.AddChild(track);

		float fillMaxW = barW - 4f;
		var fill = new ColorRect
		{
			Color = isLeader
				? (isMatriarch ? new Color(0.96f, 0.28f, 0.42f, 1f) : new Color(1f, 0.72f, 0.14f, 1f))
				: new Color(1f, 0.84f, 0.24f, 1f),
			Position = new Vector2(2f, 2f),
			Size = new Vector2(fillMaxW, barH - 4f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		track.AddChild(fill);

		ColorRect shieldFill = null;
		if (isLeader)
		{
			// Thanh lá chắn Giáp Vàng chồng mảnh trên thanh máu khi Đại Gia bật Kim Tiền Hộ Thể
			shieldFill = new ColorRect
			{
				Color = new Color(0.98f, 0.99f, 0.84f, 0.96f),
				Position = new Vector2(2f, 1f),
				Size = new Vector2(0f, 4f),
				Visible = false,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			track.AddChild(shieldFill);
		}

		Label hpTextLbl = null;
		Panel crownNode = null;
		float crownBaseY = barY - 74f;
		if (isLeader)
		{
			string bossName = GetCurrentVipLeaderName();

			// Biểu tượng kim cương vương miện nhấp nhô phía trên nhãn tên để nhận diện từ xa
			crownNode = new Panel
			{
				Position = new Vector2(-11f, crownBaseY),
				Size = new Vector2(22f, 22f),
				PivotOffset = new Vector2(11f, 11f),
				Rotation = Mathf.Pi * 0.25f,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			crownNode.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = isMatriarch ? new Color(1f, 0.42f, 0.54f, 1f) : new Color(1f, 0.86f, 0.18f, 1f),
				BorderColor = new Color(1f, 0.96f, 0.72f, 0.98f),
				BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2
			});
			overhead.AddChild(crownNode);

			hpTextLbl = new Label
			{
				Text = $"{maxHp}/{maxHp}",
				Position = new Vector2(-94f, barY - 20f),
				Size = new Vector2(188f, 18f),
				HorizontalAlignment = HorizontalAlignment.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			hpTextLbl.AddThemeFontOverride("font", MarketMobile.Utils.MobileUiHelper.DisplayFont);
			hpTextLbl.AddThemeFontSizeOverride("font_size", 15);
			hpTextLbl.AddThemeColorOverride("font_color", Colors.White);
			hpTextLbl.AddThemeColorOverride("font_outline_color", new Color(0.14f, 0.05f, 0.01f, 0.98f));
			hpTextLbl.AddThemeConstantOverride("outline_size", 4);
			overhead.AddChild(hpTextLbl);

			// Nền thẻ tối viền vàng mỏng bọc sau tên thủ lĩnh VIP giúp chữ nổi bật tuyệt đối giữa đám đông Ngã Tư
			var namePill = new Panel
			{
				Position = new Vector2(-128f, barY - 50f),
				Size = new Vector2(256f, 28f),
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			namePill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = isMatriarch ? new Color(0.28f, 0.05f, 0.10f, 0.86f) : new Color(0.18f, 0.11f, 0.02f, 0.86f),
				BorderColor = isMatriarch ? new Color(1f, 0.72f, 0.46f, 0.92f) : new Color(1f, 0.86f, 0.34f, 0.92f),
				BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
				CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10
			});
			overhead.AddChild(namePill);

			var title = new Label
			{
				Text = bossName,
				Position = new Vector2(-148f, barY - 49f),
				Size = new Vector2(296f, 26f),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			title.AddThemeFontOverride("font", MarketMobile.Utils.MobileUiHelper.DisplayFont);
			title.AddThemeFontSizeOverride("font_size", 20);
			title.AddThemeColorOverride("font_color", new Color(1f, 0.96f, 0.56f, 1f));
			title.AddThemeColorOverride("font_outline_color", new Color(0.20f, 0.06f, 0.01f, 0.98f));
			title.AddThemeConstantOverride("outline_size", 4);
			overhead.AddChild(title);

			// Vùng nhấn giữ trực tiếp lên thủ lĩnh đoàn VIP (tọa độ quy đổi chuẩn về màn hình qua GetGlobalTransformWithCanvas!)
			var holdZone = new Control
			{
				Position = new Vector2(-84f, -245f),
				Size = new Vector2(168f, 245f),
				MouseFilter = Control.MouseFilterEnum.Pass
			};
			overhead.AddChild(holdZone);
			string rewardTip = isMatriarch
				? "BỘ CHIÊU THỨC:\n• Quạt Lụa Hồng: Đánh 3 mục tiêu & làm chậm 28%\n• Vũ Điệu Lụa Băng: Đóng băng lan kẻ bị chậm & đốt máu\n• Bão Lụa Xoáy: Kéo lính tầm xa & tăng +40% tốc đánh Vệ Sĩ\n\nPHẦN THƯỞNG HẠ GỤC:\n• +200 Tiền lẻ ngay lập tức\n• Giảm hồi chiêu gọi quân -45% (12s)\n• +35% Tốc chạy toàn đội (12s)\n• Hồi +250 HP Chợ Ta\n• Hạ mỗi Vệ Sĩ VIP: +45 Tiền lẻ"
				: "BỘ CHIÊU THỨC:\n• Trượng Hoàng Kim: Đập nặng 2 mục tiêu cận chiến\n• Đập Gậy Trấn Chợ: Nổ lan AOE đẩy lùi & làm chậm 35%\n• Kim Tiền Hộ Thể: Tạo Giáp Vàng + hồi máu cho Vệ Sĩ\n\nPHẦN THƯỞNG HẠ GỤC:\n• +180 Tiền lẻ ngay lập tức\n• Củ cải +60% trong 10 giây\n• +30% Sát thương trong 12 giây\n• Hồi +200 HP Chợ Ta\n• Hạ mỗi Vệ Sĩ VIP: +45 Tiền lẻ";
			MarketMobile.Utils.MobileUiHelper.AttachHoldTooltip(
				holdZone,
				$"{bossName} (Dừng lại nghênh chiến)",
				rewardTip);
		}

		parent.AddChild(root);
		return new VipCaravanMember
		{
			Root = root,
			Sprite = sprite,
			GlowRing = glow,
			CrownNode = crownNode,
			CrownBaseY = crownBaseY,
			HpFill = fill,
			ShieldFill = shieldFill,
			HpFillMaxW = fillMaxW,
			HpTextLabel = hpTextLbl,
			Hp = maxHp,
			MaxHp = maxHp,
			IsLeader = isLeader,
			LocalTrailOffset = offset,
			FacingDir = _vipMoveDir
		};
	}

	private void SyncVipMemberHpVisual(VipCaravanMember m)
	{
		if (m.HpFill != null)
		{
			float ratio = Mathf.Clamp((float)m.Hp / Math.Max(1, m.MaxHp), 0f, 1f);
			m.HpFill.Size = new Vector2(Mathf.Max(0f, m.HpFillMaxW * ratio), m.HpFill.Size.Y);
		}
		if (m.IsLeader && m.ShieldFill != null)
		{
			bool hasShield = _vipLeaderShield > 0 && _vipLeaderShieldMax > 0;
			m.ShieldFill.Visible = hasShield;
			if (hasShield)
			{
				float sRatio = Mathf.Clamp((float)_vipLeaderShield / _vipLeaderShieldMax, 0f, 1f);
				m.ShieldFill.Size = new Vector2(Mathf.Max(4f, m.HpFillMaxW * sRatio), m.ShieldFill.Size.Y);
			}
		}
		if (m.HpTextLabel != null)
		{
			m.HpTextLabel.Text = m.IsLeader && _vipLeaderShield > 0
				? $"{Math.Max(0, m.Hp)}/{m.MaxHp} (+{_vipLeaderShield})"
				: $"{Math.Max(0, m.Hp)}/{m.MaxHp}";
		}
	}

	private void SpawnVipStrikeTracer(Vector2 fromPos, Vector2 toPos, Color color)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var line = new Line2D
		{
			Width = 6f,
			DefaultColor = color,
			ZAsRelative = false,
			ZIndex = 2780
		};
		line.AddPoint(fromPos + new Vector2(0f, -40f));
		line.AddPoint(toPos + new Vector2(0f, -58f));
		parent.AddChild(line);
		var tw = line.CreateTween();
		tw.TweenProperty(line, "modulate:a", 0f, 0.16f);
		tw.Chain().TweenCallback(Callable.From(() => { if (IsInstanceValid(line)) line.QueueFree(); }));
	}

	private void ApplyVipWalkAnim(AnimatedSprite2D sprite)
	{
		ApplyVipPoseAnim(sprite, _vipMoveDir, isMoving: true);
	}

	private static void ApplyVipPoseAnim(AnimatedSprite2D sprite, Vector2 faceDir, bool isMoving)
	{
		if (sprite?.SpriteFrames == null) return;
		bool desiredFlip = sprite.FlipH;
		if (Mathf.Abs(faceDir.X) > 0.14f) desiredFlip = faceDir.X < 0f;

		string desiredAnim;
		if (!isMoving)
		{
			desiredAnim = sprite.SpriteFrames.HasAnimation("idle") ? "idle" : "walk";
		}
		else
		{
			desiredAnim = "walk";
			if (Mathf.Abs(faceDir.Y) > Mathf.Abs(faceDir.X) * 1.15f)
			{
				string vert = faceDir.Y > 0 ? "walk_down" : "walk_up";
				if (sprite.SpriteFrames.HasAnimation(vert))
				{
					desiredAnim = vert;
					desiredFlip = false;
				}
			}
		}

		if (sprite.FlipH != desiredFlip) sprite.FlipH = desiredFlip;
		if (sprite.Animation != desiredAnim || !sprite.IsPlaying())
		{
			sprite.Play(desiredAnim);
		}
	}

	private static void TriggerVipMemberAttackAnim(VipCaravanMember m, float duration = 0.56f, float baseScale = 0.52f)
	{
		if (m == null || !IsInstanceValid(m.Sprite) || !m.Sprite.Visible) return;
		m.AttackAnimTimer = Mathf.Max(m.AttackAnimTimer, duration);
		if (m.Sprite.SpriteFrames != null && m.Sprite.SpriteFrames.HasAnimation("attack"))
		{
			m.Sprite.Frame = 0;
			m.Sprite.Play("attack");
		}
		m.Sprite.Scale = new Vector2(baseScale * 1.12f, baseScale * 0.92f);
		var pulseTw = m.Sprite.CreateTween();
		pulseTw.TweenProperty(m.Sprite, "scale", new Vector2(baseScale, baseScale), 0.18f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	private List<int[]> PackVipMembersForSync(bool hostIsTeam1, float mirrorSumX)
	{
		var packed = new List<int[]>(_vipMembers.Count);
		float mirrorSumY = MidFlagPos.Y * 2f;
		for (int i = 0; i < _vipMembers.Count; i++)
		{
			var m = _vipMembers[i];
			float px = IsInstanceValid(m.Root) ? m.Root.Position.X : _vipLeaderPos.X;
			float py = IsInstanceValid(m.Root) ? m.Root.Position.Y : _vipLeaderPos.Y;
			if (!hostIsTeam1)
			{
				px = mirrorSumX - px;
				py = mirrorSumY - py;
			}
			packed.Add(new[]
			{
				m.IsLeader ? 1 : 0,
				Mathf.RoundToInt(px),
				Mathf.RoundToInt(py),
				Math.Max(0, m.Hp),
				Math.Max(1, m.MaxHp),
				m.IsDead ? 1 : 0
			});
		}
		return packed;
	}

	private void EnsureClientVipMembers(JsonElement data, bool myScreenIsTeam1, float mirrorSumX, float mirrorSumY)
	{
		if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("vipM", out var vipArr) || vipArr.ValueKind != JsonValueKind.Array)
		{
			return;
		}
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		int count = vipArr.GetArrayLength();
		if (_vipMembers.Count != count && count > 0)
		{
			ClearVipCaravan();
			string leaderFrames = GetCurrentVipLeaderFramesPath();
			string escortFrames = "res://resources/sprite_frames/vip_escort_frames.tres";
			string escortA = ResourceLoader.Exists(escortFrames) ? escortFrames : "res://resources/sprite_frames/defender_male_frames.tres";
			string escortB = ResourceLoader.Exists(escortFrames) ? escortFrames : "res://resources/sprite_frames/defender_female_frames.tres";
			int escortIdx = 0;
			for (int i = 0; i < count; i++)
			{
				var el = vipArr[i];
				if (el.ValueKind != JsonValueKind.Array || el.GetArrayLength() < 6) continue;
				bool isLeader = el[0].GetInt32() == 1;
				int maxHp = Math.Max(1, el[4].GetInt32());
				string framesPath = isLeader ? leaderFrames : (escortIdx++ == 0 ? escortA : escortB);
				_vipMembers.Add(CreateVipMember(parent, framesPath, isLeader, maxHp, Vector2.Zero));
			}
		}

		for (int i = 0; i < Math.Min(count, _vipMembers.Count); i++)
		{
			var el = vipArr[i];
			if (el.ValueKind != JsonValueKind.Array || el.GetArrayLength() < 6) continue;
			var m = _vipMembers[i];
			float px = el[1].GetInt32();
			float py = el[2].GetInt32();
			float mappedX = myScreenIsTeam1 ? px : (mirrorSumX - px);
			float mappedY = myScreenIsTeam1 ? py : (mirrorSumY - py);
			Vector2 targetPos = new Vector2(mappedX, mappedY);
			int prevHp = m.Hp;
			m.Hp = Math.Max(0, el[3].GetInt32());
			m.MaxHp = Math.Max(1, el[4].GetInt32());
			m.IsDead = el[5].GetInt32() == 1 || m.Hp <= 0;
			if (m.Hp < prevHp && !m.IsDead) m.HitFlashTimer = 0.14f;
			if (IsInstanceValid(m.Root))
			{
				m.Root.Visible = !m.IsDead;
				if (!m.IsDead)
				{
					m.Root.Position = m.Root.Position.DistanceTo(targetPos) > 220f
						? targetPos
						: m.Root.Position.Lerp(targetPos, 0.45f);
					m.LocalTrailOffset = targetPos - _vipLeaderPos;
				}
			}
			if (IsInstanceValid(m.Sprite) && !m.IsDead)
			{
				ApplyVipWalkAnim(m.Sprite);
			}
			SyncVipMemberHpVisual(m);
		}
	}

	private void UpdateVipCaravan(float dt)
	{
		if (!HasCrossMap || _matchEnded) return;

		if (!_vipActive)
		{
			if (IsPvpClient)
			{
				_hud?.Minimap?.SetVipCaravanPosition(null);
				return;
			}
			_vipNextSpawnTimer -= dt;
			if (!_vipHasPendingPlan && _vipNextSpawnTimer <= 10.5f)
			{
				PlanNextVipSpawn();
			}
			if (_vipHasPendingPlan && !_vipAnnouncedCountdown && _vipNextSpawnTimer <= 10.0f)
			{
				_vipAnnouncedCountdown = true;
				string bossName = GetCurrentVipLeaderName();
				string edgeName = VipEdgeNames[_vipDirIdx % VipEdgeNames.Length];
				AudioManager.Instance?.PlaySfx("flag", -10f, 0f);
				_hud?.ShowEventBanner($"10 giây nữa {bossName} xuất hiện ở phía {edgeName}!", new Color(1f, 0.86f, 0.34f, 1f), 3.0f);
			}
			if (_vipNextSpawnTimer <= 0f)
			{
				SpawnVipCaravanSquad();
				AudioManager.Instance?.PlaySfx("flag", -7f, 0f);
				string bossName = GetCurrentVipLeaderName();
				string edgeName = VipEdgeNames[_vipDirIdx % VipEdgeNames.Length];
				_hud?.ShowEventBanner($"{bossName} đã xuất hiện từ phía {edgeName}! Ai hạ trước nhận thưởng lớn!", new Color(1f, 0.90f, 0.28f, 1f), 3.6f);
			}
			return;
		}

		if (IsPvpClient)
		{
			_vipPulseTime += dt * 3.8f;
			float pulse = 0.5f + 0.5f * Mathf.Sin(_vipPulseTime);
			EnsureVipArenaRing((Node)_entitiesHost ?? GetParent());
			UpdateVipArenaRingVisual();
			bool clientMoving = _vipState == VipBehaviorState.Patrolling;
			for (int i = 0; i < _vipMembers.Count; i++)
			{
				var m = _vipMembers[i];
				if (m.IsDead || !IsInstanceValid(m.Root)) continue;
				m.Root.Position = ResolveObstaclePushOut(
					m.Root.Position.Lerp(_vipLeaderPos + m.LocalTrailOffset, Mathf.Clamp(dt * 8f, 0f, 1f)),
					m.IsLeader ? 56f : 40f);
				m.Root.ZIndex = MapPropOccluder.ComputeDepthZ(m.Root.GlobalPosition.Y);
				if (IsInstanceValid(m.Sprite))
				{
					ApplyVipPoseAnim(m.Sprite, _vipMoveDir, isMoving: clientMoving);
				}
				if (m.IsLeader)
				{
					if (IsInstanceValid(m.GlowRing))
					{
						float sc = 0.96f + 0.10f * pulse;
						m.GlowRing.Scale = new Vector2(sc, sc);
					}
					if (IsInstanceValid(m.CrownNode))
					{
						m.CrownNode.Position = new Vector2(m.CrownNode.Position.X, m.CrownBaseY - 7f * pulse);
					}
				}
				SyncVipMemberHpVisual(m);
				if (m.HitFlashTimer > 0f)
				{
					m.HitFlashTimer = Mathf.Max(0f, m.HitFlashTimer - dt);
					if (m.Sprite != null)
						m.Sprite.Modulate = m.HitFlashTimer > 0f
							? new Color(1.5f, 0.65f, 0.55f, 1f)
							: Colors.White;
				}
			}
			return;
		}

		VipCaravanMember leader = null;
		int aliveCount = 0;
		for (int i = 0; i < _vipMembers.Count; i++)
		{
			var m = _vipMembers[i];
			if (m.IsDead || !IsInstanceValid(m.Root)) continue;
			aliveCount++;
			if (m.IsLeader) leader = m;
		}

		if (aliveCount == 0 || leader == null)
		{
			_vipActive = false;
			_vipNextSpawnTimer = ComputeRespawnVipDelay();
			ClearVipCaravan();
			return;
		}

		_vipPulseTime += dt * 3.8f;
		if (_vipCombatSlowTimer > 0f) _vipCombatSlowTimer = Mathf.Max(0f, _vipCombatSlowTimer - dt);
		if (_vipEscortFrenzyTimer > 0f) _vipEscortFrenzyTimer = Mathf.Max(0f, _vipEscortFrenzyTimer - dt);
		if (_vipLeaderShieldTimer > 0f)
		{
			_vipLeaderShieldTimer = Mathf.Max(0f, _vipLeaderShieldTimer - dt);
			if (_vipLeaderShieldTimer <= 0f && _vipLeaderShield > 0)
			{
				_vipLeaderShield = 0;
				SyncVipMemberHpVisual(leader);
			}
		}

		bool leaderMoving = false;
		switch (_vipState)
		{
			case VipBehaviorState.Patrolling:
				if (StepVipSmartPatrol(leader, dt, out leaderMoving))
				{
					return; // Đoàn VIP đã hoàn tất lộ trình và rời Ngã Tư
				}
				// Khi đã tiến vào vùng sân chơi chính, phát hiện quân áp sát -> dừng hẳn lại nghênh chiến ngay kiểu Rồng / Tà Thần!
				if (_vipLeaderPos.DistanceTo(MidFlagPos) <= 1080f)
				{
					BattleUnit nearbyThreat = FindNearestHostileToVip(_vipLeaderPos, VipEngageTriggerRadius);
					if (nearbyThreat != null)
					{
						EnterVipEngagedState(leader, nearbyThreat.FootGlobalPosition);
						leaderMoving = false;
					}
				}
				break;

			case VipBehaviorState.Engaged:
				// DỪNG HẲN TẠI CHỖ NGHÊNH CHIẾN: không di chuyển chạy trốn nên lính vây đánh cực mượt, hết giật frame!
				_vipLeaderPos = ResolveObstaclePushOut(_vipAnchorPos, actorRadius: 58f);
				leaderMoving = false;
				BattleUnit arenaThreat = FindNearestHostileToVip(_vipAnchorPos, VipArenaRadius + 35f);
				if (arenaThreat != null)
				{
					_vipFocusTargetPos = arenaThreat.FootGlobalPosition;
					_vipLastThreatTimer = VipDisengageTimeout;
					UpdateVipMemberFacing(leader, _vipFocusTargetPos - leader.Root.Position, dt);
				}
				else
				{
					_vipLastThreatTimer -= dt;
					if (_vipLastThreatTimer <= 0f)
					{
						BeginVipDisengage(leader);
					}
				}
				break;

			case VipBehaviorState.Disengaging:
				leaderMoving = false;
				// Nếu có quân quay lại áp sát hoặc đánh trúng trong lúc thoát chiến -> lập tức quay lại giao tranh!
				BattleUnit ambush = FindNearestHostileToVip(_vipLeaderPos, 200f);
				if (ambush != null)
				{
					EnterVipEngagedState(leader, ambush.FootGlobalPosition);
					break;
				}
				_vipDisengageTimer -= dt;
				// Hồi ~12% MaxHP mượt trong 2.4s thoát giao tranh (giống Rồng / Tà Thần reset nhẹ khi bỏ dở)
				float healPerSec = (leader.MaxHp * 0.12f) / VipDisengageDuration;
				_vipDisengageHealAccum += healPerSec * dt;
				if (_vipDisengageHealAccum >= 8f)
				{
					int healAmt = Mathf.FloorToInt(_vipDisengageHealAccum);
					_vipDisengageHealAccum -= healAmt;
					int prevHp = leader.Hp;
					leader.Hp = Mathf.Min(leader.MaxHp, leader.Hp + healAmt);
					if (leader.Hp > prevHp) SyncVipMemberHpVisual(leader);
					for (int i = 0; i < _vipMembers.Count; i++)
					{
						var em = _vipMembers[i];
						if (!em.IsLeader && !em.IsDead)
						{
							em.Hp = Mathf.Min(em.MaxHp, em.Hp + Mathf.Max(4, healAmt / 3));
							SyncVipMemberHpVisual(em);
						}
					}
				}
				if (_vipDisengageTimer <= 0f)
				{
					_vipLeaderShield = 0;
					_vipLeaderShieldTimer = 0f;
					_vipEscortFrenzyTimer = 0f;
					_vipState = VipBehaviorState.Patrolling;
					_vipCurrentGoal = _vipVisitedStops < 2
						? ChooseSmartVipStop(_vipLeaderPos, _vipLastStopPos)
						: ChooseSmartVipExitCorner(_vipLeaderPos);
					Vector2 toGoal = _vipCurrentGoal - _vipLeaderPos;
					if (toGoal.LengthSquared() > 1f) _vipMoveDir = toGoal.Normalized();
					RefreshVipEscortFormationOffsets();
				}
				break;
		}

		// Cập nhật vị trí, hình ảnh, hoạt ảnh Idle/Walk/Attack cho Thủ lĩnh và 2 Vệ Sĩ
		if (_vipState == VipBehaviorState.Engaged)
		{
			UpdateVipLeaderEngagedVisual(leader, dt);
			UpdateVipEscortsCombat(dt);
		}
		else
		{
			UpdateVipCaravanFormationVisuals(dt, leaderMoving);
		}

		EnsureVipArenaRing((Node)_entitiesHost ?? GetParent());
		UpdateVipArenaRingVisual();
		_hud?.Minimap?.SetVipCaravanPosition(_vipLeaderPos);
		_vipCaptureProgress = Mathf.Clamp((float)leader.Hp / Math.Max(1, leader.MaxHp), 0f, 1f);

		// Cập nhật các đòn đánh của 2 đội lên Đoàn VIP (chạm đòn là Boss dừng lại nghênh chiến ngay!)
		_vipAttackTickAccum += dt;
		if (_vipAttackTickAccum >= 0.72f)
		{
			_vipAttackTickAccum = 0f;
			ApplyTeamAttacksOnVipCaravan(_allyUnits, attackerIsAlly: true);
			ApplyTeamAttacksOnVipCaravan(_enemyUnits, attackerIsAlly: false);
		}

		// Nếu Thủ lĩnh vừa bị hạ trong nhịp trên thì dừng xử lý kỹ năng ngay
		if (leader.IsDead || !IsInstanceValid(leader.Root))
		{
			ClearVipPendingSkillCasts();
			_vipActive = false;
			_vipNextSpawnTimer = ComputeRespawnVipDelay();
			ClearVipCaravan();
			return;
		}

		// Khi đang đứng nghênh chiến: đánh thường + tung bộ chiêu thức riêng của từng Boss!
		if (_vipState == VipBehaviorState.Engaged)
		{
			UpdateVipPendingSkillCasts(leader, dt);
			TryTriggerVipBossSkills(leader, dt);

			_vipCounterAttackAccum += dt;
			float counterCd = _vipArchetype == 1 ? 1.65f : 1.75f;
			int maxCounterTargets = _vipArchetype == 1 ? 3 : 2;
			if (_vipPendingCasts.Count == 0 && _vipCounterAttackAccum >= counterCd)
			{
				_vipCounterAttackAccum = 0f;
				float allyTakenMult = _buffShieldTimer > 0f ? 0.70f : 1.0f;
				float enemyTakenMult = _enemyBuffShieldTimer > 0f ? 0.70f : 1.0f;
				int hitCount = ApplyBossCounterStrike(leader.Root.Position, _allyUnits, maxCounterTargets, allyTakenMult);
				if (hitCount < maxCounterTargets) hitCount += ApplyBossCounterStrike(leader.Root.Position, _enemyUnits, maxCounterTargets - hitCount, enemyTakenMult);
				if (hitCount > 0)
				{
					TriggerVipMemberAttackAnim(leader, duration: 0.52f, baseScale: 0.52f);
				}
			}
		}
		else if (_vipPendingCasts.Count > 0)
		{
			ClearVipPendingSkillCasts();
		}
	}

	private bool StepVipSmartPatrol(VipCaravanMember leader, float dt, out bool isMoving)
	{
		if (_vipVisitPauseTimer > 0f)
		{
			_vipVisitPauseTimer = Mathf.Max(0f, _vipVisitPauseTimer - dt);
			isMoving = false;
			return false;
		}

		float speed = _vipArchetype == 1 ? 58f : 52f;
		Vector2 toTarget = _vipCurrentGoal - _vipLeaderPos;
		float stepDist = speed * dt;
		if (toTarget.Length() <= Mathf.Max(32f, stepDist))
		{
			if (_vipVisitedStops < 2)
			{
				_vipVisitedStops++;
				_vipLastStopPos = _vipLeaderPos;
				// Dừng ngắn 2.2s ngắm chợ phiên ở bãi thoáng (mở cơ hội cho 2 đội phục kích bắt Boss!)
				_vipVisitPauseTimer = 2.2f;
				_vipCurrentGoal = _vipVisitedStops < 2
					? ChooseSmartVipStop(_vipLeaderPos, _vipLastStopPos)
					: ChooseSmartVipExitCorner(_vipLeaderPos);
				Vector2 nextVec = _vipCurrentGoal - _vipLeaderPos;
				if (nextVec.LengthSquared() > 1f) _vipMoveDir = nextVec.Normalized();
				RefreshVipEscortFormationOffsets();
				isMoving = false;
				return false;
			}
			string departedName = GetCurrentVipLeaderName();
			_vipActive = false;
			_vipNextSpawnTimer = ComputeRespawnVipDelay();
			ClearVipCaravan();
			_hud?.ShowEventBanner($"{departedName} đã rời khỏi Ngã Tư!", new Color(0.95f, 0.88f, 0.62f, 1f), 2.2f);
			isMoving = false;
			return true;
		}

		Vector2 rawDir = toTarget.Normalized();
		_vipMoveDir = ComputeSmartVipPatrolDir(_vipLeaderPos, rawDir, actorRadius: 64f);
		Vector2 stepped = _vipLeaderPos + _vipMoveDir * stepDist;
		_vipLeaderPos = ResolveObstaclePushOut(stepped, actorRadius: 58f);
		RefreshVipEscortFormationOffsets();
		isMoving = true;
		return false;
	}

	private void RefreshVipEscortFormationOffsets()
	{
		Vector2 dir = _vipMoveDir.LengthSquared() > 0.01f ? _vipMoveDir.Normalized() : Vector2.Right;
		Vector2 perp = new Vector2(-dir.Y, dir.X);
		int escortIdx = 0;
		for (int i = 0; i < _vipMembers.Count; i++)
		{
			var em = _vipMembers[i];
			if (em.IsLeader) continue;
			float side = escortIdx == 0 ? 1f : -1f;
			em.LocalTrailOffset = -dir * 116f + perp * (98f * side);
			escortIdx++;
		}
	}

	private void EnterVipEngagedState(VipCaravanMember leader, Vector2 threatPos)
	{
		bool freshEngage = _vipState != VipBehaviorState.Engaged;
		_vipState = VipBehaviorState.Engaged;
		_vipVisitPauseTimer = 0f;
		_vipDisengageTimer = 0f;
		_vipLastThreatTimer = VipDisengageTimeout;
		_vipFocusTargetPos = threatPos;
		if (freshEngage && leader != null && IsInstanceValid(leader.Root))
		{
			_vipAnchorPos = ResolveObstaclePushOut(leader.Root.Position, actorRadius: 58f);
			_vipLeaderPos = _vipAnchorPos;
			_vipCounterAttackAccum = 0.85f;
			_vipSkill1Cooldown = Mathf.Min(_vipSkill1Cooldown, 2.8f);
			Vector2 face = threatPos - _vipAnchorPos;
			if (face.LengthSquared() > 1f) leader.FacingDir = face.Normalized();
			SpawnFloatingText(
				"Nghênh chiến!",
				_vipAnchorPos + new Vector2(0f, -210f),
				_vipArchetype == 1 ? new Color(1f, 0.56f, 0.72f, 1f) : new Color(1f, 0.88f, 0.30f, 1f));
		}
	}

	private void BeginVipDisengage(VipCaravanMember leader)
	{
		ClearVipPendingSkillCasts();
		_vipState = VipBehaviorState.Disengaging;
		_vipDisengageTimer = VipDisengageDuration;
		_vipDisengageHealAccum = 0f;
		if (leader != null && IsInstanceValid(leader.Root))
		{
			SpawnFloatingText("Thoát giao tranh · Hồi máu", leader.Root.Position + new Vector2(0f, -205f), new Color(0.84f, 0.94f, 1f, 1f));
		}
	}

	private void UpdateVipArenaRingVisual()
	{
		if (!IsInstanceValid(_vipArenaRing)) return;
		_vipArenaRing.Position = _vipState == VipBehaviorState.Engaged ? _vipAnchorPos : _vipLeaderPos;
		_vipArenaRing.IsEngaged = _vipState == VipBehaviorState.Engaged;
		_vipArenaRing.IsDisengaging = _vipState == VipBehaviorState.Disengaging;
		_vipArenaRing.IsCasting = _vipPendingCasts.Count > 0;
	}

	private static void UpdateVipMemberFacing(VipCaravanMember m, Vector2 toTarget, float dt)
	{
		if (m == null) return;
		if (m.FacingFlipCooldown > 0f) m.FacingFlipCooldown = Mathf.Max(0f, m.FacingFlipCooldown - dt);
		if (toTarget.LengthSquared() < 16f) return;
		// Vùng chết ngang 24px để Boss/Vệ Sĩ không bị lật qua lật lại khi lính đứng thẳng trên/dưới đầu
		if (Mathf.Abs(toTarget.X) >= 24f && m.FacingFlipCooldown <= 0f)
		{
			bool wantLeft = toTarget.X < 0f;
			bool curLeft = m.FacingDir.X < 0f;
			if (wantLeft != curLeft)
			{
				m.FacingDir = toTarget.Normalized();
				m.FacingFlipCooldown = 0.26f;
			}
		}
	}

	private void UpdateVipLeaderEngagedVisual(VipCaravanMember leader, float dt)
	{
		if (leader == null || leader.IsDead || !IsInstanceValid(leader.Root)) return;
		leader.Root.Position = leader.Root.Position.Lerp(_vipAnchorPos, Mathf.Clamp(dt * 8f, 0f, 1f));
		leader.Root.ZIndex = MapPropOccluder.ComputeDepthZ(leader.Root.GlobalPosition.Y);

		if (leader.AttackAnimTimer > 0f)
		{
			leader.AttackAnimTimer = Mathf.Max(0f, leader.AttackAnimTimer - dt);
		}
		else if (IsInstanceValid(leader.Sprite))
		{
			ApplyVipPoseAnim(leader.Sprite, leader.FacingDir, isMoving: false);
		}

		float pulse = 0.5f + 0.5f * Mathf.Sin(_vipPulseTime * (_vipPendingCasts.Count > 0 ? 2.1f : 1f));
		if (IsInstanceValid(leader.GlowRing))
		{
			float sc = (_vipLeaderShield > 0 ? 1.08f : 0.98f) + 0.10f * pulse;
			leader.GlowRing.Scale = new Vector2(sc, sc);
		}
		if (IsInstanceValid(leader.CrownNode))
		{
			leader.CrownNode.Position = new Vector2(leader.CrownNode.Position.X, leader.CrownBaseY - 7f * pulse);
		}
		SyncVipMemberHpVisual(leader);
		if (leader.HitFlashTimer > 0f)
		{
			leader.HitFlashTimer = Mathf.Max(0f, leader.HitFlashTimer - dt);
			if (leader.Sprite != null)
				leader.Sprite.Modulate = leader.HitFlashTimer > 0f
					? new Color(1.6f, 0.6f, 0.5f, 1f)
					: (_vipLeaderShield > 0 ? new Color(1.16f, 1.12f, 0.88f, 1f) : Colors.White);
		}
		else if (leader.Sprite != null)
		{
			leader.Sprite.Modulate = _vipLeaderShield > 0 ? new Color(1.14f, 1.10f, 0.86f, 1f) : Colors.White;
		}
	}

	/// <summary>
	/// 2 Vệ Sĩ VIP chủ động bước lên che chắn & đánh trả quân áp sát trong vòng lãnh địa Boss thay vì đứng làm cảnh!
	/// </summary>
	private void UpdateVipEscortsCombat(float dt)
	{
		float escortAtkCd = _vipEscortFrenzyTimer > 0f ? 0.95f : 1.35f;
		int escortDmg = _vipEscortFrenzyTimer > 0f ? 18 : 15;
		Color tracerCol = _vipArchetype == 1 ? new Color(1f, 0.52f, 0.68f, 0.92f) : new Color(1f, 0.82f, 0.34f, 0.92f);

		for (int i = 0; i < _vipMembers.Count; i++)
		{
			var em = _vipMembers[i];
			if (em.IsLeader || em.IsDead || !IsInstanceValid(em.Root)) continue;

			if (em.AttackCooldown > 0f) em.AttackCooldown = Mathf.Max(0f, em.AttackCooldown - dt);
			BattleUnit target = FindNearestHostileToVip(em.Root.Position, VipArenaRadius + 45f);
			bool escortMoving = false;

			if (target != null && target.FootGlobalPosition.DistanceTo(_vipAnchorPos) <= VipArenaRadius + 60f)
			{
				Vector2 toT = target.FootGlobalPosition - em.Root.Position;
				float dist = toT.Length();
				UpdateVipMemberFacing(em, toT, dt);

				if (dist > 88f)
				{
					Vector2 dir = ComputeObstacleAvoidanceDir(em.Root.Position, toT / Mathf.Max(1f, dist), actorRadius: 38f);
					Vector2 cand = em.Root.Position + dir * (118f * dt);
					// Giữ Vệ Sĩ trong vòng bảo vệ 245px quanh Thủ lĩnh, không lạc ra ngoài sân
					Vector2 fromAnchor = cand - _vipAnchorPos;
					if (fromAnchor.Length() > 245f)
					{
						cand = _vipAnchorPos + fromAnchor.Normalized() * 245f;
					}
					em.Root.Position = ResolveObstaclePushOut(cand, actorRadius: 38f);
					escortMoving = true;
				}
				else if (em.AttackCooldown <= 0f)
				{
					em.AttackCooldown = escortAtkCd;
					SpawnVipStrikeTracer(em.Root.Position, target.GlobalPosition, tracerCol);
					int dealt = target.TakeDamage(escortDmg, 1.0f);
					SpawnFloatingText($"-{dealt}", target.GlobalPosition + new Vector2(0f, -104f), new Color(1f, 0.82f, 0.42f, 1f), isDamageNumber: true);
					TriggerVipMemberAttackAnim(em, duration: 0.44f, baseScale: 0.35f);
				}
			}
			else
			{
				Vector2 guardPos = ResolveObstaclePushOut(_vipAnchorPos + em.LocalTrailOffset, actorRadius: 42f);
				if (em.Root.Position.DistanceTo(guardPos) > 18f)
				{
					Vector2 stepDir = (guardPos - em.Root.Position).Normalized();
					UpdateVipMemberFacing(em, stepDir, dt);
					em.Root.Position = ResolveObstaclePushOut(em.Root.Position + stepDir * (105f * dt), actorRadius: 38f);
					escortMoving = true;
				}
			}

			em.Root.ZIndex = MapPropOccluder.ComputeDepthZ(em.Root.GlobalPosition.Y);
			if (em.AttackAnimTimer > 0f)
			{
				em.AttackAnimTimer = Mathf.Max(0f, em.AttackAnimTimer - dt);
			}
			else if (IsInstanceValid(em.Sprite))
			{
				ApplyVipPoseAnim(em.Sprite, em.FacingDir, isMoving: escortMoving);
			}
			SyncVipMemberHpVisual(em);
			if (em.HitFlashTimer > 0f)
			{
				em.HitFlashTimer = Mathf.Max(0f, em.HitFlashTimer - dt);
				if (em.Sprite != null)
					em.Sprite.Modulate = em.HitFlashTimer > 0f
						? new Color(1.6f, 0.6f, 0.5f, 1f)
						: (_vipEscortFrenzyTimer > 0f ? new Color(1.22f, 0.90f, 0.98f, 1f) : Colors.White);
			}
			else if (em.Sprite != null)
			{
				em.Sprite.Modulate = _vipEscortFrenzyTimer > 0f ? new Color(1.20f, 0.88f, 0.96f, 1f) : Colors.White;
			}
		}
	}

	private void UpdateVipCaravanFormationVisuals(float dt, bool isMoving)
	{
		for (int i = 0; i < _vipMembers.Count; i++)
		{
			var m = _vipMembers[i];
			if (m.IsDead || !IsInstanceValid(m.Root)) continue;
			Vector2 desiredPos = ResolveObstaclePushOut(_vipLeaderPos + m.LocalTrailOffset, m.IsLeader ? 58f : 42f);
			Vector2 nextPos = m.Root.Position.Lerp(desiredPos, Mathf.Clamp(dt * 4.8f, 0f, 1f));
			float movedSq = nextPos.DistanceSquaredTo(m.Root.Position);
			m.Root.Position = ResolveObstaclePushOut(nextPos, m.IsLeader ? 56f : 40f);
			m.Root.ZIndex = MapPropOccluder.ComputeDepthZ(m.Root.GlobalPosition.Y);
			m.FacingDir = _vipMoveDir;
			bool memberMoving = isMoving || movedSq > 0.35f;
			if (m.AttackAnimTimer > 0f)
			{
				m.AttackAnimTimer = Mathf.Max(0f, m.AttackAnimTimer - dt);
			}
			else if (IsInstanceValid(m.Sprite))
			{
				ApplyVipPoseAnim(m.Sprite, m.FacingDir, isMoving: memberMoving);
			}
			if (m.IsLeader)
			{
				float pulse = 0.5f + 0.5f * Mathf.Sin(_vipPulseTime);
				if (IsInstanceValid(m.GlowRing))
				{
					float sc = 0.96f + 0.10f * pulse;
					m.GlowRing.Scale = new Vector2(sc, sc);
				}
				if (IsInstanceValid(m.CrownNode))
				{
					m.CrownNode.Position = new Vector2(m.CrownNode.Position.X, m.CrownBaseY - 7f * pulse);
				}
			}
			SyncVipMemberHpVisual(m);
			if (m.HitFlashTimer > 0f)
			{
				m.HitFlashTimer = Mathf.Max(0f, m.HitFlashTimer - dt);
				if (m.Sprite != null)
					m.Sprite.Modulate = m.HitFlashTimer > 0f
						? new Color(1.6f, 0.6f, 0.5f, 1f)
						: Colors.White;
			}
		}
	}

	private BattleUnit FindNearestHostileToVip(Vector2 center, float maxRadius)
	{
		float bestSq = maxRadius * maxRadius;
		BattleUnit best = null;
		ScanSquadForNearestVipThreat(_allyUnits, center, ref bestSq, ref best);
		ScanSquadForNearestVipThreat(_enemyUnits, center, ref bestSq, ref best);
		return best;
	}

	private static void ScanSquadForNearestVipThreat(List<BattleUnit> squad, Vector2 center, ref float bestSq, ref BattleUnit best)
	{
		for (int i = 0; i < squad.Count; i++)
		{
			var u = squad[i];
			if (!IsInstanceValid(u) || u.IsDead || (u.IsLooter && u.LaneIndex != 3)) continue;
			float dSq = u.FootGlobalPosition.DistanceSquaredTo(center);
			if (dSq < bestSq)
			{
				bestSq = dSq;
				best = u;
			}
		}
	}

	private Vector2? FindDensestCombatClusterNear(Vector2 bossPos, float maxRange, float clusterRadius)
	{
		var candidates = new List<BattleUnit>(12);
		float maxSq = maxRange * maxRange;
		for (int i = 0; i < _allyUnits.Count; i++)
		{
			var u = _allyUnits[i];
			if (IsInstanceValid(u) && !u.IsDead && (!u.IsLooter || u.LaneIndex == 3) && u.FootGlobalPosition.DistanceSquaredTo(bossPos) <= maxSq)
				candidates.Add(u);
		}
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var u = _enemyUnits[i];
			if (IsInstanceValid(u) && !u.IsDead && (!u.IsLooter || u.LaneIndex == 3) && u.FootGlobalPosition.DistanceSquaredTo(bossPos) <= maxSq)
				candidates.Add(u);
		}
		if (candidates.Count == 0) return null;

		float cSq = clusterRadius * clusterRadius;
		Vector2 bestCenter = candidates[0].FootGlobalPosition;
		int bestScore = -1;
		for (int i = 0; i < candidates.Count; i++)
		{
			Vector2 pivot = candidates[i].FootGlobalPosition;
			Vector2 sum = Vector2.Zero;
			int cnt = 0;
			int slowedBonus = 0;
			for (int j = 0; j < candidates.Count; j++)
			{
				if (candidates[j].FootGlobalPosition.DistanceSquaredTo(pivot) <= cSq)
				{
					sum += candidates[j].FootGlobalPosition;
					cnt++;
					if (candidates[j].IsSlowed) slowedBonus++;
				}
			}
			int score = cnt * 3 + slowedBonus * 2;
			if (score > bestScore)
			{
				bestScore = score;
				bestCenter = sum / Mathf.Max(1, cnt);
			}
		}
		return bestCenter;
	}

	/// <summary>
	/// Bộ chiêu thức riêng biệt cho từng Boss:
	/// - Đại Gia Chợ Phiên (0): [1] Đập Gậy Trấn Chợ (AOE đẩy lùi + làm chậm) · [2] Kim Tiền Hộ Thể (Giáp Vàng + hồi máu Vệ Sĩ)
	/// - Bà Trùm Lụa Là (1):   [1] Vũ Điệu Lụa Băng (khóa cụm đông, đóng băng kẻ bị chậm + đốt máu) · [2] Bão Lụa Xoáy (hút tầm xa + cuồng nộ Vệ Sĩ)
	/// </summary>
	private void TryTriggerVipBossSkills(VipCaravanMember leader, float dt)
	{
		if (leader == null || leader.IsDead || !IsInstanceValid(leader.Root)) return;
		if (_vipSkill1Cooldown > 0f) _vipSkill1Cooldown = Mathf.Max(0f, _vipSkill1Cooldown - dt);
		if (_vipSkill2Cooldown > 0f) _vipSkill2Cooldown = Mathf.Max(0f, _vipSkill2Cooldown - dt);
		if (_vipPendingCasts.Count > 0) return;

		float hpRatio = (float)leader.Hp / Math.Max(1, leader.MaxHp);
		Vector2 bossPos = leader.Root.Position;
		bool isMatriarch = _vipArchetype == 1;

		if (!isMatriarch)
		{
			// ĐẠI GIA CHỢ PHIÊN — Chiêu 2: Kim Tiền Hộ Thể (bật ở mốc 62% HP, 28% HP hoặc khi hồi xong)
			bool thresholdReady = (_vipSkill2ThresholdStage == 0 && hpRatio <= 0.62f)
				|| (_vipSkill2ThresholdStage == 1 && hpRatio <= 0.28f);
			if ((thresholdReady || _vipSkill2Cooldown <= 0f) && _vipLeaderShield <= 0)
			{
				if (thresholdReady) _vipSkill2ThresholdStage++;
				_vipSkill2Cooldown = 14.5f;
				_vipLeaderShield = _vipLeaderShieldMax;
				_vipLeaderShieldTimer = 5.5f;
				SyncVipMemberHpVisual(leader);
				TriggerVipMemberAttackAnim(leader, duration: 0.56f, baseScale: 0.52f);
				SpawnVipShockwave(bossPos, 190f, new Color(1f, 0.88f, 0.24f, 1f), inward: false);
				AudioManager.Instance?.PlaySfx("flag", -11f, 0.08f);
				SpawnFloatingText($"Kim Tiền Hộ Thể! +{_vipLeaderShield} Giáp", bossPos + new Vector2(0f, -216f), new Color(1f, 0.96f, 0.42f, 1f));

				// Hồi +85 HP cho mỗi Vệ Sĩ VIP còn sống (tạo động lực chiến thuật hạ Vệ Sĩ trước!)
				for (int i = 0; i < _vipMembers.Count; i++)
				{
					var em = _vipMembers[i];
					if (em.IsLeader || em.IsDead || !IsInstanceValid(em.Root)) continue;
					int prev = em.Hp;
					em.Hp = Mathf.Min(em.MaxHp, em.Hp + 85);
					if (em.Hp > prev)
					{
						SyncVipMemberHpVisual(em);
						SpawnFloatingText($"+{em.Hp - prev}", em.Root.Position + new Vector2(0f, -150f), new Color(0.54f, 1f, 0.56f, 1f));
					}
				}
				return;
			}

			// ĐẠI GIA CHỢ PHIÊN — Chiêu 1: Đập Gậy Trấn Chợ (cảnh báo vòng tròn 0.95s -> nổ lan + đẩy lùi)
			if (_vipSkill1Cooldown <= 0f && FindNearestHostileToVip(bossPos, 215f) != null)
			{
				_vipSkill1Cooldown = 6.5f;
				StartVipTelegraphSkill(
					skillId: 1,
					centerPos: bossPos,
					radius: 205f,
					duration: 0.95f,
					isPullWave: false,
					color: new Color(1f, 0.52f, 0.14f, 1f),
					shoutText: "Đập Gậy Trấn Chợ!",
					leader: leader);
			}
		}
		else
		{
			// BÀ TRÙM LỤA LÀ — Chiêu 2: Bão Lụa Xoáy (ở mốc 65% HP, 30% HP hoặc hồi xong)
			bool thresholdReady = (_vipSkill2ThresholdStage == 0 && hpRatio <= 0.65f)
				|| (_vipSkill2ThresholdStage == 1 && hpRatio <= 0.30f);
			if ((thresholdReady || _vipSkill2Cooldown <= 0f) && FindNearestHostileToVip(bossPos, 265f) != null)
			{
				if (thresholdReady) _vipSkill2ThresholdStage++;
				_vipSkill2Cooldown = 13.5f;
				StartVipTelegraphSkill(
					skillId: 3,
					centerPos: bossPos,
					radius: 250f,
					duration: 0.85f,
					isPullWave: true,
					color: new Color(1f, 0.28f, 0.54f, 1f),
					shoutText: "Bão Lụa Xoáy!",
					leader: leader);
				return;
			}

			// BÀ TRÙM LỤA LÀ — Chiêu 1: Vũ Điệu Lụa Băng (khóa cụm lính đông nhất -> cảnh báo 1.0s -> đóng băng + suy yếu)
			if (_vipSkill1Cooldown <= 0f)
			{
				Vector2? cluster = FindDensestCombatClusterNear(bossPos, maxRange: 290f, clusterRadius: 160f);
				if (cluster.HasValue)
				{
					_vipSkill1Cooldown = 6.0f;
					StartVipTelegraphSkill(
						skillId: 2,
						centerPos: cluster.Value,
						radius: 165f,
						duration: 1.0f,
						isPullWave: false,
						color: new Color(0.98f, 0.32f, 0.52f, 1f),
						shoutText: "Vũ Điệu Lụa Băng!",
						leader: leader);
				}
			}
		}
	}

	private void StartVipTelegraphSkill(int skillId, Vector2 centerPos, float radius, float duration, bool isPullWave, Color color, string shoutText, VipCaravanMember leader)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var vis = new VipSkillTelegraphNode
		{
			Position = centerPos,
			Radius = radius,
			Progress = 0f,
			IsPullWave = isPullWave,
			PrimaryColor = color,
			ZAsRelative = false,
			ZIndex = 13
		};
		parent.AddChild(vis);
		_vipPendingCasts.Add(new VipPendingSkillCast
		{
			SkillId = skillId,
			CenterPos = centerPos,
			Radius = radius,
			Elapsed = 0f,
			Duration = duration,
			IsPullWave = isPullWave,
			PrimaryColor = color,
			VisualNode = vis
		});
		if (leader != null && IsInstanceValid(leader.Root))
		{
			SpawnFloatingText(shoutText, leader.Root.Position + new Vector2(0f, -216f), color.Lerp(Colors.White, 0.35f));
		}
	}

	private void UpdateVipPendingSkillCasts(VipCaravanMember leader, float dt)
	{
		for (int i = _vipPendingCasts.Count - 1; i >= 0; i--)
		{
			var cast = _vipPendingCasts[i];
			cast.Elapsed += dt;
			if (IsInstanceValid(cast.VisualNode))
			{
				cast.VisualNode.Progress = Mathf.Clamp(cast.Elapsed / Mathf.Max(0.1f, cast.Duration), 0f, 1f);
			}
			if (cast.Elapsed < cast.Duration) continue;

			if (IsInstanceValid(cast.VisualNode)) cast.VisualNode.QueueFree();
			_vipPendingCasts.RemoveAt(i);
			ExecuteVipSkillImpact(cast, leader);
		}
	}

	private void ExecuteVipSkillImpact(VipPendingSkillCast cast, VipCaravanMember leader)
	{
		if (leader == null || leader.IsDead || !IsInstanceValid(leader.Root)) return;
		TriggerVipMemberAttackAnim(leader, duration: 0.60f, baseScale: 0.52f);
		SpawnVipShockwave(cast.CenterPos, cast.Radius, cast.PrimaryColor, inward: cast.IsPullWave);
		AudioManager.Instance?.PlayHitSfx();

		float allyTakenMult = _buffShieldTimer > 0f ? 0.70f : 1.0f;
		float enemyTakenMult = _enemyBuffShieldTimer > 0f ? 0.70f : 1.0f;
		if (cast.SkillId == 1)
		{
			// ĐẠI GIA: Đập Gậy Trấn Chợ -> 54 dmg AOE + đẩy lùi 82px + làm chậm 35% (1.6s)
			_camera?.TriggerShake(3.2f, 0.16f);
			ApplyVipSkillToSquad(_allyUnits, cast, bossPos: leader.Root.Position, allyTakenMult);
			ApplyVipSkillToSquad(_enemyUnits, cast, bossPos: leader.Root.Position, enemyTakenMult);
		}
		else if (cast.SkillId == 2)
		{
			// BÀ TRÙM: Vũ Điệu Lụa Băng -> 44 dmg + suy yếu & đốt máu + ĐÓNG BĂNG kẻ đang bị chậm!
			ApplyVipSkillToSquad(_allyUnits, cast, bossPos: leader.Root.Position, allyTakenMult);
			ApplyVipSkillToSquad(_enemyUnits, cast, bossPos: leader.Root.Position, enemyTakenMult);
		}
		else if (cast.SkillId == 3)
		{
			// BÀ TRÙM: Bão Lụa Xoáy -> 36 dmg + kéo lính tầm xa vào / đẩy nhẹ cận chiến + Cuồng nộ Vệ Sĩ (+40% tốc đánh 4.5s)
			_vipEscortFrenzyTimer = 4.5f;
			ApplyVipSkillToSquad(_allyUnits, cast, bossPos: leader.Root.Position, allyTakenMult);
			ApplyVipSkillToSquad(_enemyUnits, cast, bossPos: leader.Root.Position, enemyTakenMult);
			for (int i = 0; i < _vipMembers.Count; i++)
			{
				var em = _vipMembers[i];
				if (!em.IsLeader && !em.IsDead && IsInstanceValid(em.Root))
				{
					SpawnFloatingText("Cuồng nộ!", em.Root.Position + new Vector2(0f, -150f), new Color(1f, 0.58f, 0.78f, 1f));
				}
			}
		}
	}

	private void ApplyVipSkillToSquad(List<BattleUnit> squad, VipPendingSkillCast cast, Vector2 bossPos, float damageTakenMult = 1.0f)
	{
		float rSq = cast.Radius * cast.Radius;
		for (int i = 0; i < squad.Count; i++)
		{
			var u = squad[i];
			if (!IsInstanceValid(u) || u.IsDead || (u.IsLooter && u.LaneIndex != 3)) continue;
			if (u.FootGlobalPosition.DistanceSquaredTo(cast.CenterPos) > rSq) continue;

			if (cast.SkillId == 1)
			{
				int dealt = u.TakeDamage(54, damageTakenMult);
				SpawnFloatingText($"-{dealt}", u.GlobalPosition + new Vector2(0f, -118f), new Color(1f, 0.66f, 0.18f, 1f), isDamageNumber: true);
				if (!u.IsDead)
				{
					u.ApplySlow(0.35f, 1.6f);
					Vector2 pushDir = u.FootGlobalPosition - bossPos;
					pushDir = pushDir.LengthSquared() > 1f ? pushDir.Normalized() : Vector2.Right;
					Vector2 desiredFoot = ClampVipToMapBounds(ResolveObstaclePushOut(u.FootGlobalPosition + pushDir * 82f, actorRadius: 34f));
					u.ApplyRadialDisplacement(desiredFoot - u.FootGlobalPosition);
				}
			}
			else if (cast.SkillId == 2)
			{
				bool wasSlowed = u.IsSlowed;
				int dealt = u.TakeDamage(44, damageTakenMult);
				SpawnFloatingText($"-{dealt}", u.GlobalPosition + new Vector2(0f, -118f), new Color(1f, 0.46f, 0.66f, 1f), isDamageNumber: true);
				if (!u.IsDead)
				{
					u.ApplyWeakenAndDot(0.25f, 3.0f, 0.03f, 3.0f, 22);
					if (wasSlowed)
					{
						if (u.TryForceFreeze(1.25f, 3.5f))
						{
							SpawnFloatingText("Đóng băng!", u.GlobalPosition + new Vector2(0f, -146f), new Color(0.68f, 0.94f, 1f, 1f));
						}
					}
					else
					{
						u.ApplySlow(0.42f, 2.2f);
					}
				}
			}
			else if (cast.SkillId == 3)
			{
				int dealt = u.TakeDamage(36, damageTakenMult);
				SpawnFloatingText($"-{dealt}", u.GlobalPosition + new Vector2(0f, -118f), new Color(1f, 0.44f, 0.72f, 1f), isDamageNumber: true);
				if (!u.IsDead)
				{
					u.ApplySlow(0.26f, 1.8f);
					Vector2 fromBoss = u.FootGlobalPosition - bossPos;
					float dist = fromBoss.Length();
					if (dist > 12f)
					{
						Vector2 unitDir = fromBoss / dist;
						// Kéo lính tầm xa vào gần vòng giao tranh; đẩy nhẹ cận chiến ra để tạo khoảng trống
						Vector2 disp = u.IsRanged ? (-unitDir * Mathf.Min(48f, dist - 78f)) : (unitDir * 34f);
						Vector2 desiredFoot = ClampVipToMapBounds(ResolveObstaclePushOut(u.FootGlobalPosition + disp, actorRadius: 34f));
						u.ApplyRadialDisplacement(desiredFoot - u.FootGlobalPosition);
					}
				}
			}
		}
	}

	private int ApplyBossCounterStrike(Vector2 bossPos, List<BattleUnit> units, int maxTargets, float damageTakenMult = 1.0f)
	{
		bool isMatriarch = _vipArchetype == 1;
		float radius = isMatriarch ? 215f : 185f;
		int dmgAmount = isMatriarch ? 19 : 24;
		Color tracerColor = isMatriarch ? new Color(1f, 0.34f, 0.50f, 0.96f) : new Color(1f, 0.68f, 0.14f, 0.96f);
		Color dmgColor = isMatriarch ? new Color(1f, 0.56f, 0.70f, 1f) : new Color(1f, 0.76f, 0.24f, 1f);
		int struck = 0;
		for (int i = 0; i < units.Count && struck < maxTargets; i++)
		{
			var u = units[i];
			if (!IsInstanceValid(u) || u.IsDead || (u.IsLooter && u.LaneIndex != 3)) continue;
			if (u.FootGlobalPosition.DistanceTo(bossPos) > radius) continue;
			SpawnVipStrikeTracer(bossPos, u.GlobalPosition, tracerColor);
			int dealt = u.TakeDamage(dmgAmount, damageTakenMult);
			if (isMatriarch && !u.IsDead) u.ApplySlow(0.28f, 1.6f);
			SpawnFloatingText($"-{dealt}", u.GlobalPosition + new Vector2(0, -110), dmgColor, isDamageNumber: true);
			struck++;
		}
		return struck;
	}

	private void ApplyTeamAttacksOnVipCaravan(List<BattleUnit> squad, bool attackerIsAlly)
	{
		VipCaravanMember leaderRef = null;
		for (int k = 0; k < _vipMembers.Count; k++)
		{
			if (_vipMembers[k].IsLeader && !_vipMembers[k].IsDead && IsInstanceValid(_vipMembers[k].Root))
			{
				leaderRef = _vipMembers[k];
				break;
			}
		}

		for (int i = 0; i < squad.Count; i++)
		{
			var u = squad[i];
			if (!IsInstanceValid(u) || u.IsDead || u.IsFrozen || (u.IsLooter && u.LaneIndex != 3)) continue;

			VipCaravanMember closest = null;
			float bestDist = u.LaneIndex == 3 ? 250f : 185f;
			for (int j = 0; j < _vipMembers.Count; j++)
			{
				var m = _vipMembers[j];
				if (m.IsDead || !IsInstanceValid(m.Root)) continue;
				float d = u.FootGlobalPosition.DistanceTo(m.Root.Position);
				if (d <= bestDist) { bestDist = d; closest = m; }
			}
			if (closest == null) continue;

			// Ngay khi bị đánh trúng -> Boss DỪNG HẲN LẠI NGHÊNH CHIẾN chuẩn MOBA!
			if (leaderRef != null)
			{
				EnterVipEngagedState(leaderRef, u.FootGlobalPosition);
			}

			float focusMult = u.LaneIndex == 3 ? 1.15f : 0.68f;
			int dmg = Mathf.Max(8, Mathf.RoundToInt(u.BaseDamage * focusMult));
			int hpDmg = dmg;
			int shieldAbsorbed = 0;
			if (closest.IsLeader && _vipLeaderShield > 0)
			{
				shieldAbsorbed = Math.Min(_vipLeaderShield, dmg);
				_vipLeaderShield -= shieldAbsorbed;
				hpDmg = dmg - shieldAbsorbed;
				if (_vipLeaderShield <= 0) _vipLeaderShieldTimer = 0f;
			}

			closest.Hp = Mathf.Max(0, closest.Hp - hpDmg);
			closest.HitFlashTimer = 0.14f;
			_vipCombatSlowTimer = 1.6f;
			SyncVipMemberHpVisual(closest);
			u.TriggerQuickStrikeToward(closest.Root.Position);
			SpawnVipStrikeTracer(
				u.GlobalPosition,
				closest.Root.Position,
				attackerIsAlly ? new Color(0.46f, 0.94f, 1f, 0.92f) : new Color(1f, 0.44f, 0.36f, 0.92f));
			AudioManager.Instance?.PlayHitSfx();
			if (hpDmg > 0)
			{
				SpawnFloatingText($"-{hpDmg}", closest.Root.Position + new Vector2(0, -126), attackerIsAlly ? new Color(1f, 0.90f, 0.34f, 1f) : new Color(1f, 0.46f, 0.38f, 1f), isDamageNumber: true);
			}
			else if (shieldAbsorbed > 0)
			{
				SpawnFloatingText($"-{shieldAbsorbed} Giáp", closest.Root.Position + new Vector2(0, -126), new Color(0.98f, 0.98f, 0.80f, 1f), isDamageNumber: true);
			}
			if (u.IsLooter && attackerIsAlly && closest.Hp > 0)
			{
				GrantMatchGold(10, closest.Root.Position + new Vector2(0, -90));
				SpawnFloatingText("+10 Móc túi", u.GlobalPosition + new Vector2(0, -148), new Color(1f, 0.94f, 0.38f, 1f));
			}

			if (closest.Hp <= 0)
			{
				closest.IsDead = true;
				Vector2 pos = closest.Root.Position;
				if (IsInstanceValid(closest.Root)) closest.Root.QueueFree();

				if (closest.IsLeader)
				{
					ClearVipPendingSkillCasts();
					string defeatedName = GetCurrentVipLeaderName();
					bool isMatriarch = _vipArchetype == 1;
					if (attackerIsAlly)
					{
						if (isMatriarch)
						{
							GrantMatchGold(200, pos + new Vector2(0, -60));
							_buffSpawnCdTimer = Mathf.Max(_buffSpawnCdTimer, 12f);
							_buffMoveSpeedTimer = Mathf.Max(_buffMoveSpeedTimer, 12f);
							HealTeamBase(isAlly: true, 250);
							UpdateEconomyModifiers();
							AudioManager.Instance?.PlaySfx("reward", -8f, 0f);
							_hud?.ShowEventBanner($"Chợ Ta hạ {defeatedName}! +200 Tiền lẻ, Giảm hồi quân & +35% Tốc chạy!", new Color(1f, 0.80f, 0.86f, 1f), 3.4f);
						}
						else
						{
							GrantMatchGold(180, pos + new Vector2(0, -60));
							_buffRedBoostTimer = Mathf.Max(_buffRedBoostTimer, 10f);
							_buffWhiteBoostTimer = Mathf.Max(_buffWhiteBoostTimer, 10f);
							_buffDamageTimer = Mathf.Max(_buffDamageTimer, 12f);
							HealTeamBase(isAlly: true, 200);
							UpdateEconomyModifiers();
							AudioManager.Instance?.PlaySfx("reward", -8f, 0f);
							_hud?.ShowEventBanner($"Chợ Ta hạ {defeatedName}! +180 Tiền lẻ, Củ cải +60% & +30% Công!", new Color(1f, 0.92f, 0.34f, 1f), 3.4f);
						}
					}
					else
					{
						HealTeamBase(isAlly: false, isMatriarch ? 250 : 200);
						if (isMatriarch)
						{
							_enemyBuffMoveSpeedTimer = Mathf.Max(_enemyBuffMoveSpeedTimer, 12f);
							_enemyBuffAttackSpeedTimer = Mathf.Max(_enemyBuffAttackSpeedTimer, 12f);
						}
						else
						{
							_enemyBuffDamageTimer = Mathf.Max(_enemyBuffDamageTimer, 12f);
						}
						AudioManager.Instance?.PlaySfx("lost", -8f, 0f);
						_hud?.ShowEventBanner($"Chợ Địch đã hạ {defeatedName} và đoạt thưởng!", new Color(1f, 0.56f, 0.42f, 1f), 3.0f);
					}
					if (IsOnlinePvp && IsPvpHost)
					{
						int rewardTeam = attackerIsAlly ? _realtime.ActiveYourTeam : (_realtime.ActiveYourTeam == 1 ? 2 : 1);
						_realtime.SendBattleAction("vip_defeated", new
						{
							winnerTeam = rewardTeam,
							archetype = _vipArchetype,
							bossName = defeatedName
						});
					}
				}
				else if (attackerIsAlly)
				{
					GrantMatchGold(45, pos + new Vector2(0, -40));
					SpawnFloatingText("Hạ Vệ Sĩ VIP! +45", pos + new Vector2(0, -138), new Color(1f, 0.94f, 0.44f, 1f));
				}
			}
		}
	}

	private void EnsureVipMarker() { }
	private void SpawnVipEscortUnit(bool isAlly) { }

	private void DamageAllyBase(int dmg, BattleUnit attacker, int explicitGateIdx = -1)
	{
		if (_matchEnded) return;
		int effDmg = Mathf.Max(1, Mathf.RoundToInt(dmg * GetEscalationBaseDamageMult()));
		int gateIdx = HasCrossMap ? (explicitGateIdx >= 0 ? Mathf.Clamp(explicitGateIdx, 0, 1) : ResolveCrossGateIdxForUnit(true, attacker)) : 0;
		if (Is2v2Mode && IsPvpHost) RecordHit(attacker, Mathf.Min(_allyHp, effDmg), hitBase: true);
		_allyBaseDamagedAlertTimer = 3.5f;
		_hud?.FlashAllyBaseDamage();
		_camera?.TriggerShake(4.8f, 0.14f);
		Vector2 allyPopPos = HasCrossMap && gateIdx == 1 && AllySecondaryBasePos != Vector2.Zero
			? AllySecondaryBasePos + new Vector2(0f, -150f)
			: AllyBasePos + new Vector2(110, -140);
		SpawnFloatingText($"-{effDmg}", allyPopPos, new Color(1f, 0.36f, 0.32f, 1f), isDamageNumber: true);

		if (IsPvpClient)
		{
			_allyHp = Mathf.Max(1, _allyHp - effDmg);
			SyncBaseWorldHpBars();
			return;
		}

		if (HasCrossMap)
		{
			SyncGatesFromExternalTotal(isAlly: true);
			_allyGateHp[gateIdx] = Mathf.Max(0, _allyGateHp[gateIdx] - effDmg);
			if (_allyGateHp[gateIdx] <= 0) MarkGateRuined(isAlly: true, gateIdx);
			_allyHp = _allyGateHp[0] + _allyGateHp[1];
		}
		else
		{
			_allyHp = Mathf.Max(0, _allyHp - effDmg);
		}
		SyncBaseWorldHpBars();
		if (_allyHp <= 0)
		{
			EndMatch(victory: false, "Chợ Nhà đã sập trước sức ép của đối thủ!");
		}
	}

	private void DamageEnemyBase(int dmg, BattleUnit attacker, int explicitGateIdx = -1)
	{
		if (_matchEnded) return;
		int effDmg = Mathf.Max(1, Mathf.RoundToInt(dmg * GetEscalationBaseDamageMult()));
		int gateIdx = HasCrossMap ? (explicitGateIdx >= 0 ? Mathf.Clamp(explicitGateIdx, 0, 1) : ResolveCrossGateIdxForUnit(false, attacker)) : 0;
		if (Is2v2Mode && IsPvpHost) RecordHit(attacker, Mathf.Min(_enemyHp, effDmg), hitBase: true);
		AudioManager.Instance?.PlaySfx("base_hit", -13f, 0.1f);
		Vector2 enemyPopPos = HasCrossMap && gateIdx == 1 && EnemySecondaryBasePos != Vector2.Zero
			? EnemySecondaryBasePos + new Vector2(0f, -150f)
			: EnemyBasePos + new Vector2(-110, -140);
		SpawnFloatingText($"-{effDmg}", enemyPopPos, new Color(1f, 0.90f, 0.34f, 1f), isDamageNumber: true);

		if (IsPvpClient)
		{
			_enemyHp = Mathf.Max(1, _enemyHp - effDmg);
			SyncBaseWorldHpBars();
			return;
		}

		if (HasCrossMap)
		{
			SyncGatesFromExternalTotal(isAlly: false);
			_enemyGateHp[gateIdx] = Mathf.Max(0, _enemyGateHp[gateIdx] - effDmg);
			if (_enemyGateHp[gateIdx] <= 0) MarkGateRuined(isAlly: false, gateIdx);
			_enemyHp = _enemyGateHp[0] + _enemyGateHp[1];
		}
		else
		{
			_enemyHp = Mathf.Max(0, _enemyHp - effDmg);
		}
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
		_pausedByTutorial = false;
		_pausedByPauseModal = false;
		_pausedByUpgradeDrawer = false;
		_isPaused = false;
		_battleTutorialStep = BattleTutorialStep.Completed;
		_tutorialOverlay?.HideOverlay();
		_hud?.ClosePauseModal();
		_hud?.ToggleUpgradeDrawer(false);
		if (!IsOnlinePvp && _data != null && _data.CurrentOnboardingStage == OnboardingStage.NotStarted)
		{
			// Hoàn tất Chặng 1 (trận tập đầu tiên) -> về Sảnh sẽ nối tiếp Chặng 2 (Quà 14 ngày) & Chặng 3 (Quay Rương 1 lần)
			_data.SetOnboardingStage(OnboardingStage.BattleDoneNeedDailyLogin);
		}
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
				_data.RecordOfflineMatchResult(victory, out int cDelta, out int rDelta, out int eDelta, out int rpDelta, out var bonusOutcome);
				var offlineSummary = BuildAndStoreMatchSummary(
					victory,
					elapsedSec,
					cDelta,
					rDelta,
					eDelta,
					rpDelta,
					matchId: string.Empty,
					playType: currentPlayType,
					isDraw: isDraw);
				if (offlineSummary != null && bonusOutcome != null)
				{
					offlineSummary.GachaTicketsDelta = bonusOutcome.GachaTicketsDelta;
					offlineSummary.BonusItemId = bonusOutcome.BonusItemId;
					offlineSummary.BonusItemAmount = bonusOutcome.BonusItemAmount;
					offlineSummary.UnlockedCharacterId = bonusOutcome.UnlockedCharacterId;
					offlineSummary.FirstWinHeroApplied = bonusOutcome.FirstWinHeroApplied;
					offlineSummary.FirstWinOfDayApplied = bonusOutcome.FirstWinOfDayApplied;
					offlineSummary.MilestoneTicketApplied = bonusOutcome.MilestoneTicketApplied;
					offlineSummary.BonusReasonLabel = bonusOutcome.BonusReasonLabel;
				}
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
		if (_buffCashDoubleTimer > 0.05f)
		{
			amount *= 2;
		}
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
		_realtime.ConnectionStateChanged += OnRealtimeConnectionStateChanged;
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
		_realtime.ConnectionStateChanged -= OnRealtimeConnectionStateChanged;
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
			["t1G0"] = hostIsTeam1 ? _allyGateHp[0] : _enemyGateHp[0],
			["t1G1"] = hostIsTeam1 ? _allyGateHp[1] : _enemyGateHp[1],
			["t2G0"] = hostIsTeam1 ? _enemyGateHp[0] : _allyGateHp[0],
			["t2G1"] = hostIsTeam1 ? _enemyGateHp[1] : _allyGateHp[1],
			["vipOn"] = _vipActive ? 1 : 0,
			["vipProg"] = _vipCaptureProgress,
			["vipX"] = Mathf.RoundToInt(hostIsTeam1 ? _vipLeaderPos.X : (mirrorSumX - _vipLeaderPos.X)),
			["vipY"] = Mathf.RoundToInt(hostIsTeam1 ? _vipLeaderPos.Y : (MidFlagPos.Y * 2f - _vipLeaderPos.Y)),
			["vipDirX"] = hostIsTeam1 ? _vipMoveDir.X : -_vipMoveDir.X,
			["vipDirY"] = hostIsTeam1 ? _vipMoveDir.Y : -_vipMoveDir.Y,
			["vipName"] = _vipNameIdx,
			["vipType"] = _vipArchetype,
			["vipEdge"] = _vipDirIdx,
			["vipState"] = (int)_vipState,
			["vipSh"] = _vipLeaderShield,
			["vipShMax"] = _vipLeaderShieldMax,
			["vipAx"] = Mathf.RoundToInt(hostIsTeam1 ? _vipAnchorPos.X : (mirrorSumX - _vipAnchorPos.X)),
			["vipAy"] = Mathf.RoundToInt(hostIsTeam1 ? _vipAnchorPos.Y : (MidFlagPos.Y * 2f - _vipAnchorPos.Y)),
			["vipPlan"] = (!_vipActive && _vipHasPendingPlan) ? Mathf.Max(0, Mathf.CeilToInt(_vipNextSpawnTimer)) : 0,
			["vipM"] = PackVipMembersForSync(hostIsTeam1, mirrorSumX),
			["timeRem"] = _isUnlimitedMatchTime ? -1f : _matchTimeRemaining,
			["elapsed"] = _matchElapsedSeconds,
			["escPhase"] = _escalationPhase,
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
			float mirrorSumY = MidFlagPos.Y * 2f;
			float canonicalY = (mirrorToTeam1Space && HasCrossMap) ? (mirrorSumY - u.GlobalPosition.Y) : u.GlobalPosition.Y;

			var fields = new[]
			{
				u.NetUnitId,
				teamNumber,
				u.CharacterId,
				Mathf.RoundToInt(canonicalX),
				Mathf.RoundToInt(canonicalY),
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
		if (HasJsonProp(data, "elapsed"))
		{
			float hostElapsed = Mathf.Max(0f, ReadJsonFloat(data, "elapsed", _matchElapsedSeconds));
			if (Mathf.Abs(hostElapsed - _matchElapsedSeconds) > 0.35f) _matchElapsedSeconds = hostElapsed;
		}
		if (HasJsonProp(data, "escPhase"))
		{
			_escalationPhase = Mathf.Clamp(ReadJsonInt(data, "escPhase", _escalationPhase), 0, 2);
		}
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
			int tr = Mathf.Clamp(ReadJsonInt(data, allyTierKey, _allyDefenseTier), 0, 5);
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
			int tr = Mathf.Clamp(ReadJsonInt(data, enemyTierKey, _enemyDefenseTier), 0, 5);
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
		if (HasCrossMap)
		{
			int gA0 = ReadJsonInt(data, allyPrefix + "G0", -1);
			int gA1 = ReadJsonInt(data, allyPrefix + "G1", -1);
			int gE0 = ReadJsonInt(data, enemyPrefix + "G0", -1);
			int gE1 = ReadJsonInt(data, enemyPrefix + "G1", -1);
			if (gA0 >= 0 && gA1 >= 0) { _allyGateHp[0] = gA0; _allyGateHp[1] = gA1; if (gA0 <= 0) MarkGateRuined(true, 0); if (gA1 <= 0) MarkGateRuined(true, 1); }
			if (gE0 >= 0 && gE1 >= 0) { _enemyGateHp[0] = gE0; _enemyGateHp[1] = gE1; if (gE0 <= 0) MarkGateRuined(false, 0); if (gE1 <= 0) MarkGateRuined(false, 1); }
			bool wasVipOn = _vipActive;
			bool wasVipPlan = _vipHasPendingPlan;
			_vipActive = ReadJsonInt(data, "vipOn", 0) == 1;
			_vipCaptureProgress = Mathf.Clamp(ReadJsonFloat(data, "vipProg", 0f), 0f, 1f);
			_vipNameIdx = Mathf.Max(0, ReadJsonInt(data, "vipName", _vipNameIdx));
			int syncedArch = Mathf.Clamp(ReadJsonInt(data, "vipType", _vipArchetype), 0, 1);
			if (syncedArch != _vipArchetype)
			{
				_vipArchetype = syncedArch;
				if (_vipMembers.Count > 0) ClearVipCaravan();
			}
			_vipDirIdx = Mathf.Max(0, ReadJsonInt(data, "vipEdge", _vipDirIdx));
			if (_vipActive)
			{
				_vipHasPendingPlan = false;
				float mirrorSumX = AllyBasePos.X + EnemyBasePos.X;
				float mirrorSumY = MidFlagPos.Y * 2f;
				float hostVx = ReadJsonFloat(data, "vipX", MidFlagPos.X);
				float hostVy = ReadJsonFloat(data, "vipY", MidFlagPos.Y);
				float mappedX = myScreenIsTeam1 ? hostVx : (mirrorSumX - hostVx);
				float mappedY = myScreenIsTeam1 ? hostVy : (mirrorSumY - hostVy);
				_vipLeaderPos = new Vector2(mappedX, mappedY);
				int syncedState = Mathf.Clamp(ReadJsonInt(data, "vipState", 0), 0, 2);
				_vipState = (VipBehaviorState)syncedState;
				_vipLeaderShield = Math.Max(0, ReadJsonInt(data, "vipSh", 0));
				_vipLeaderShieldMax = Math.Max(1, ReadJsonInt(data, "vipShMax", _vipLeaderShieldMax));
				float hostAx = ReadJsonFloat(data, "vipAx", hostVx);
				float hostAy = ReadJsonFloat(data, "vipAy", hostVy);
				_vipAnchorPos = new Vector2(myScreenIsTeam1 ? hostAx : (mirrorSumX - hostAx), myScreenIsTeam1 ? hostAy : (mirrorSumY - hostAy));
				float dirX = ReadJsonFloat(data, "vipDirX", _vipMoveDir.X);
				float dirY = ReadJsonFloat(data, "vipDirY", _vipMoveDir.Y);
				Vector2 mappedDir = new Vector2(myScreenIsTeam1 ? dirX : -dirX, myScreenIsTeam1 ? dirY : -dirY);
				if (mappedDir.LengthSquared() > 0.001f) _vipMoveDir = mappedDir.Normalized();

				EnsureClientVipMembers(data, myScreenIsTeam1, mirrorSumX, mirrorSumY);
				_hud?.Minimap?.SetVipCaravanPosition(_vipLeaderPos);
				if (!wasVipOn)
				{
					string bossName = GetCurrentVipLeaderName();
					string edgeName = VipEdgeNames[_vipDirIdx % VipEdgeNames.Length];
					AudioManager.Instance?.PlaySfx("flag", -7f, 0f);
					_hud?.ShowEventBanner($"{bossName} đã xuất hiện từ phía {edgeName}! Ai hạ trước nhận thưởng lớn!", new Color(1f, 0.90f, 0.28f, 1f), 3.6f);
				}
			}
			else
			{
				int planSec = ReadJsonInt(data, "vipPlan", 0);
				if (planSec > 0)
				{
					_vipHasPendingPlan = true;
					_vipNextSpawnTimer = planSec;
					if (!wasVipPlan)
					{
						string bossName = GetCurrentVipLeaderName();
						string edgeName = VipEdgeNames[_vipDirIdx % VipEdgeNames.Length];
						AudioManager.Instance?.PlaySfx("flag", -10f, 0f);
						_hud?.ShowEventBanner($"{planSec} giây nữa {bossName} xuất hiện ở phía {edgeName}!", new Color(1f, 0.86f, 0.34f, 1f), 3.0f);
					}
				}
				else
				{
					_vipHasPendingPlan = false;
				}
				if (wasVipOn)
				{
					ClearVipCaravan();
					_hud?.Minimap?.SetVipCaravanPosition(null);
					ReleaseVipHuntersToStandingGate();
				}
			}
		}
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
				int? lane = extended ? Mathf.Clamp(item[11].GetInt32(), 0, 3) : null;

				if (netId <= 0) continue;
				aliveNetIds.Add(netId);

				bool isAllyOnMyScreen = team == _realtime.ActiveYourTeam;
				float targetX = myScreenIsTeam1 ? canonicalTeam1X : (mirrorSumX - canonicalTeam1X);
				float mirrorSumY = MidFlagPos.Y * 2f;
				float targetY = (myScreenIsTeam1 || !HasCrossMap) ? hostY : (mirrorSumY - hostY);
				bool isAttacking = (flags & 1) != 0;
				int looterPhase = (flags >> 4) & 7;
				float? syncedProgress = extended ? item[12].GetSingle() : null;

				BattleUnit unit = FindUnitByNetId(netId);
				if (unit == null && isAllyOnMyScreen && cSpawnId > 0)
				{
					unit = FindPredictedAllyByClientSpawnId(cSpawnId, owner);
					if (unit != null)
					{
						unit.NetUnitId = netId;
					}
				}

				bool newlySpawnedFromSync = false;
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
							laneIdxOverride: lane,
							ownerSlot: owner,
							explicitPosOverride: new Vector2(targetX, targetY),
							initialProgressOverride: syncedProgress);
						if (unit != null)
						{
							newlySpawnedFromSync = true;
							unit.NetUnitId = netId;
							unit.ApplyAuthoritativeStats(maxHp, profile.Damage, profile.Defense);
						}
					}
				}

				if (extended && unit != null && (unit.OwnerSlot != owner || unit.LaneIndex != lane.Value))
				{
					ConfigureDuoUnit(unit, owner, lane.Value, isAllyOnMyScreen, syncedProgress ?? unit.PathProgress);
				}

				bool useCurveSync = extended && lane.Value != 3 && (unit == null || !unit.IsLooter);
				unit?.ReconcileFromHostSnapshot(targetX, targetY, hp, maxHp, lv, isAttacking, looterPhase, skipCurvePositionSync: useCurveSync);
				if (useCurveSync && unit != null && syncedProgress.HasValue)
				{
					if (newlySpawnedFromSync) unit.SnapPathProgress(syncedProgress.Value);
					else unit.ApplyPathProgressSync(syncedProgress.Value);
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
				case "spawn_unit":
				case "redirect_unit":
				case "vip_defeated": break;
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
				if (!fromAllyTeam && HasCrossMap && flankSide.HasValue)
				{
					// Bản đồ 2v2 Dấu Cộng xoay gương 180 độ giữa 2 đội -> đảo dấu cánh trên/dưới cho khớp thực tế
					flankSide = -flankSide.Value;
				}
				int remoteMaxHp = ReadJsonInt(data, "maxHp", 0);
				int remoteBaseDmg = ReadJsonInt(data, "baseDmg", 0);
				int remoteDef = ReadJsonInt(data, "def", -1);

				if (Is2v2Mode)
				{
					int maxLane = HasCrossMap ? 3 : 1;
					if (ReadJsonInt(data, "ownerSlot", senderSlot) != senderSlot || laneIdx is < 0 || laneIdx > maxLane) return;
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
					int applied = HealTeamBase(isAlly: true, heal);
					SpawnBoostFloatingText($"+{applied} Máu Chợ", AllyBasePos + new Vector2(85, -215), new Color(0.46f, 1f, 0.68f, 1f));
					_hud?.ShowEventBanner($"Đồng đội vừa Sửa Chợ Nhanh (+{applied} Máu)!", new Color(0.56f, 1f, 0.72f, 1f), 2.0f);
				}
				else
				{
					int applied = HealTeamBase(isAlly: false, heal);
					SpawnBoostFloatingText($"+{applied} Máu Chợ", EnemyBasePos + new Vector2(-85, -215), new Color(1f, 0.76f, 0.56f, 1f));
					_hud?.ShowEventBanner($"Chợ Địch vừa Sửa Chợ Nhanh (+{applied} Máu)!", new Color(1f, 0.78f, 0.66f, 1f), 2.0f);
				}
				SyncBaseWorldHpBars();
				SyncAllHudState();
				break;
			}

			case "defense_branch":
			{
				int branchInt = ReadJsonInt(data, "branch", 0);
				int tier = Mathf.Clamp(ReadJsonInt(data, "tier", 1), 0, 5);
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
						var u = targetUnits[i];
						if (IsInstanceValid(u) && !u.IsDead)
						{
							u.CleanseNegativeEffects();
							int h = u.HealPercent(0.45f);
							if (h > 0) SpawnFloatingText($"+{h}", u.GlobalPosition + new Vector2(0, -110), new Color(0.46f, 1f, 0.68f, 1f));
						}
					}
					if (fromAllyTeam)
					{
						_hud?.ShowEventBanner("Đồng đội dùng Bình Trà Thảo Mộc hồi sức & giải khống chế!", new Color(0.54f, 1f, 0.86f, 1f), 2.0f);
					}
					else
					{
						_hud?.ShowEventBanner("Đối thủ dùng Bình Trà Thảo Mộc hồi sức & giải khống chế!", new Color(1f, 0.80f, 0.64f, 1f), 2.0f);
					}
				}
				else if (fromAllyTeam && !string.IsNullOrEmpty(itemId))
				{
					if (itemId == "item_boost_ccd") _buffRedBoostTimer = Mathf.Max(_buffRedBoostTimer, 12f);
					else if (itemId == "item_boost_cct") _buffWhiteBoostTimer = Mathf.Max(_buffWhiteBoostTimer, 12f);
					else if (itemId == "item_boost_spawn") _buffSpawnCdTimer = Mathf.Max(_buffSpawnCdTimer, 15f);
					else if (itemId == "item_gio_hang")
					{
						_buffMoveSpeedTimer = Mathf.Max(_buffMoveSpeedTimer, 14f);
						_buffAttackSpeedTimer = Mathf.Max(_buffAttackSpeedTimer, 14f);
					}
					else if (itemId == "item_nuoc_mia") _buffDamageTimer = Mathf.Max(_buffDamageTimer, 16f);
					else if (itemId == "item_giap_noi")
					{
						_buffShieldTimer = Mathf.Max(_buffShieldTimer, 14f);
						HealTeamBase(isAlly: true, 220);
					}
					else if (itemId == "item_bua_x2") _buffCashDoubleTimer = Mathf.Max(_buffCashDoubleTimer, 20f);
					else if (itemId == "item_hat_giong")
					{
						_economy?.GrantBonusRadishes(2, 1);
						_buffRedBoostTimer = Mathf.Max(_buffRedBoostTimer, 10f);
						_buffWhiteBoostTimer = Mathf.Max(_buffWhiteBoostTimer, 10f);
					}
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
					if (itemId == "item_gio_hang")
					{
						_enemyBuffMoveSpeedTimer = Mathf.Max(_enemyBuffMoveSpeedTimer, 14f);
						_enemyBuffAttackSpeedTimer = Mathf.Max(_enemyBuffAttackSpeedTimer, 14f);
					}
					else if (itemId == "item_nuoc_mia") _enemyBuffDamageTimer = Mathf.Max(_enemyBuffDamageTimer, 16f);
					else if (itemId == "item_giap_noi")
					{
						_enemyBuffShieldTimer = Mathf.Max(_enemyBuffShieldTimer, 14f);
						HealTeamBase(isAlly: false, 220);
					}

					var meta = GameCatalog.FindConsumable(itemId);
					if (meta != null)
					{
						_hud?.ShowEventBanner($"Đối thủ kích hoạt {meta.Name}!", new Color(1f, 0.82f, 0.64f, 1f), 1.8f);
					}
				}
				if (Is2v2Mode && fromAllyTeam) ShowTeamSupport();
				break;
			}

			case "redirect_unit":
			{
				if (!IsPvpHost) break;
				int netId = ReadJsonInt(data, "netId", 0);
				var targetUnit = netId > 0 ? FindUnitByNetId(netId) : null;
				if (targetUnit == null || targetUnit.IsDead || targetUnit.IsLooter) break;
				if (targetUnit.IsAlly != fromAllyTeam) break;
				if (Is2v2Mode && senderSlot >= 0 && targetUnit.OwnerSlot != senderSlot) break;

				string kindStr = ReadJsonString(data, "orderKind");
				int laneIdx = ReadJsonInt(data, "laneIdx", 0);
				int targetNetId = ReadJsonInt(data, "targetNetId", 0);
				float rx = ReadJsonFloat(data, "x", targetUnit.FootGlobalPosition.X);
				float ry = ReadJsonFloat(data, "y", targetUnit.FootGlobalPosition.Y);
				if (!fromAllyTeam)
				{
					// Quy đổi toạ độ Rally từ hệ quy chiếu đảo gương của Đội 2 sang không gian Host
					rx = (AllyBasePos.X + EnemyBasePos.X) - rx;
					if (HasCrossMap) ry = (MidFlagPos.Y * 2f) - ry;
				}
				Vector2 worldTarget = new(rx, ry);

				var resolved = kindStr switch
				{
					"vip" => new RokResolvedTarget { Kind = RokTargetKind.VipCaravan, WorldPos = worldTarget, LaneIndex = 3 },
					"lane" => new RokResolvedTarget { Kind = RokTargetKind.LaneGate, WorldPos = worldTarget, LaneIndex = Mathf.Clamp(laneIdx, 0, HasCrossMap ? 2 : 1) },
					"enemy_unit" => new RokResolvedTarget { Kind = RokTargetKind.EnemyUnit, WorldPos = worldTarget, EnemyUnit = targetNetId > 0 ? FindUnitByNetId(targetNetId) : null },
					_ => new RokResolvedTarget { Kind = RokTargetKind.RallyPoint, WorldPos = ResolveObstaclePushOut(worldTarget, 36f) }
				};
				ExecuteRokUnitRedirect(targetUnit, resolved, broadcastNetwork: false);
				break;
			}

			case "vip_defeated":
			{
				if (IsPvpHost) break;
				int winnerTeam = ReadJsonInt(data, "winnerTeam", 0);
				int arch = ReadJsonInt(data, "archetype", _vipArchetype);
				string bossName = ReadJsonString(data, "bossName", GetCurrentVipLeaderName());
				bool myTeamWon = winnerTeam == _realtime.ActiveYourTeam;
				bool isMatriarch = arch == 1;
				if (myTeamWon)
				{
					if (isMatriarch)
					{
						GrantMatchGold(200, _vipLeaderPos + new Vector2(0, -60));
						_buffSpawnCdTimer = Mathf.Max(_buffSpawnCdTimer, 12f);
						_buffMoveSpeedTimer = Mathf.Max(_buffMoveSpeedTimer, 12f);
						UpdateEconomyModifiers();
						AudioManager.Instance?.PlaySfx("reward", -8f, 0f);
						_hud?.ShowEventBanner($"Chợ Ta hạ {bossName}! +200 Tiền lẻ, Giảm hồi quân & +35% Tốc chạy!", new Color(1f, 0.80f, 0.86f, 1f), 3.4f);
					}
					else
					{
						GrantMatchGold(180, _vipLeaderPos + new Vector2(0, -60));
						_buffRedBoostTimer = Mathf.Max(_buffRedBoostTimer, 10f);
						_buffWhiteBoostTimer = Mathf.Max(_buffWhiteBoostTimer, 10f);
						_buffDamageTimer = Mathf.Max(_buffDamageTimer, 12f);
						UpdateEconomyModifiers();
						AudioManager.Instance?.PlaySfx("reward", -8f, 0f);
						_hud?.ShowEventBanner($"Chợ Ta hạ {bossName}! +180 Tiền lẻ, Củ cải +60% & +30% Công!", new Color(1f, 0.92f, 0.34f, 1f), 3.4f);
					}
				}
				else
				{
					if (isMatriarch)
					{
						_enemyBuffMoveSpeedTimer = Mathf.Max(_enemyBuffMoveSpeedTimer, 12f);
						_enemyBuffAttackSpeedTimer = Mathf.Max(_enemyBuffAttackSpeedTimer, 12f);
					}
					else
					{
						_enemyBuffDamageTimer = Mathf.Max(_enemyBuffDamageTimer, 12f);
					}
					AudioManager.Instance?.PlaySfx("lost", -8f, 0f);
					_hud?.ShowEventBanner($"Chợ Địch đã hạ {bossName} và đoạt thưởng!", new Color(1f, 0.56f, 0.42f, 1f), 3.0f);
				}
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
		if (Is2v2Mode && IsPvpHost && (reason == "disconnect" || reason == "forfeit"))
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

	private void OnRealtimeConnectionStateChanged(bool connected)
	{
		if (!IsOnlinePvp || _matchEnded) return;
		_hud?.SetLocalConnectionState(true, connected, _realtime?.CurrentPingMs ?? -1);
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
		if (!string.IsNullOrEmpty(_realtime?.ActiveRoomId)
			&& !string.IsNullOrEmpty(ended.RoomId)
			&& !string.Equals(ended.RoomId, _realtime.ActiveRoomId, StringComparison.OrdinalIgnoreCase))
		{
			return;
		}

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
			playType: endedPlayType,
			isDraw: isDraw);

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

	private int HealSpecificGate(bool isAlly, int gateIdx, int amount)
	{
		if (amount <= 0) return 0;
		if (!HasCrossMap) return HealTeamBase(isAlly, amount);
		var gates = isAlly ? _allyGateHp : _enemyGateHp;
		int gateMax = isAlly ? _allyGateMaxHp : _enemyGateMaxHp;
		int idx = gateIdx & 1;
		if (gates[idx] <= 0) return 0;
		int prev = gates[idx];
		gates[idx] = Mathf.Min(gateMax, gates[idx] + amount);
		int healed = gates[idx] - prev;
		if (healed > 0)
		{
			if (isAlly) _allyHp = gates[0] + gates[1];
			else _enemyHp = gates[0] + gates[1];
			SyncBaseWorldHpBars();
		}
		return healed;
	}

	private int HealTeamBase(bool isAlly, int amount)
	{
		if (amount <= 0) return 0;
		int healed = 0;
		if (HasCrossMap)
		{
			var gates = isAlly ? _allyGateHp : _enemyGateHp;
			int gateMax = isAlly ? _allyGateMaxHp : _enemyGateMaxHp;
			bool g0Alive = gates[0] > 0;
			bool g1Alive = gates[1] > 0;
			if (g0Alive && g1Alive)
			{
				int half = amount / 2;
				int add0 = Mathf.Min(gateMax - gates[0], half);
				gates[0] += add0;
				int rem = amount - add0;
				int add1 = Mathf.Min(gateMax - gates[1], rem);
				gates[1] += add1;
				int leftover = rem - add1;
				if (leftover > 0 && gates[0] < gateMax)
				{
					int extra0 = Mathf.Min(gateMax - gates[0], leftover);
					gates[0] += extra0;
					add0 += extra0;
				}
				healed = add0 + add1;
			}
			else if (g0Alive)
			{
				healed = Mathf.Min(gateMax - gates[0], amount);
				gates[0] += healed;
			}
			else if (g1Alive)
			{
				healed = Mathf.Min(gateMax - gates[1], amount);
				gates[1] += healed;
			}

			if (isAlly) _allyHp = gates[0] + gates[1];
			else _enemyHp = gates[0] + gates[1];
		}
		else if (isAlly)
		{
			int prev = _allyHp;
			_allyHp = Mathf.Min(_allyMaxHp, _allyHp + amount);
			healed = _allyHp - prev;
		}
		else
		{
			int prev = _enemyHp;
			_enemyHp = Mathf.Min(_enemyMaxHp, _enemyHp + amount);
			healed = _enemyHp - prev;
		}

		if (healed > 0) SyncBaseWorldHpBars();
		return healed;
	}

	private string GetGateOwnerLabel(bool isAlly, int gateIdx, bool shortName = false)
	{
		int baseSlot = isAlly ? (LocalSlotIndex < 2 ? 0 : 2) : (LocalSlotIndex < 2 ? 2 : 0);
		int slot = baseSlot + (gateIdx & 1);
		if (slot == LocalSlotIndex) return "Bạn";
		string raw = SlotName(slot);
		if (string.IsNullOrWhiteSpace(raw)) return isAlly ? "Đồng đội" : $"Địch {(gateIdx & 1) + 1}";
		int maxLen = shortName ? 9 : 14;
		return raw.Length <= maxLen ? raw : raw[..(maxLen - 1)].TrimEnd() + "…";
	}

	private void SyncBaseWorldHpBars()
	{
		var allyCfg = MarketDefenseCatalog.GetConfig(_allyDefenseBranch, _allyDefenseTier);
		var enemyCfg = MarketDefenseCatalog.GetConfig(_enemyDefenseBranch, _enemyDefenseTier);
		string allyTitle = _allyDefenseTier > 0
			? $"Chợ Ta · Lv{_marketLevel} ({allyCfg.BranchName})"
			: $"Chợ Ta · Lv{_marketLevel}";
		string enemyTitle = _enemyDefenseTier > 0
			? $"Chợ Địch · Lv{_enemyMarketLevel} ({enemyCfg.BranchName})"
			: $"Chợ Địch · Lv{_enemyMarketLevel}";

		if (HasCrossMap)
		{
			SyncGatesFromExternalTotal(isAlly: true);
			SyncGatesFromExternalTotal(isAlly: false);
			string a0 = GetGateOwnerLabel(isAlly: true, 0);
			string a1 = GetGateOwnerLabel(isAlly: true, 1);
			string e0 = GetGateOwnerLabel(isAlly: false, 0);
			string e1 = GetGateOwnerLabel(isAlly: false, 1);
			if (_allyWorldHpBar != null) { _allyWorldHpBar.MaxValue = _allyGateMaxHp; _allyWorldHpBar.Value = _allyGateHp[0]; }
			if (_allyWorldLvLabel != null) _allyWorldLvLabel.Text = _allyGateHp[0] > 0 ? $"Chợ {a0} · Lv{_marketLevel}" : $"Chợ {a0} · SẬP";
			if (_allySecondaryWorldHpBar != null) { _allySecondaryWorldHpBar.MaxValue = _allyGateMaxHp; _allySecondaryWorldHpBar.Value = _allyGateHp[1]; }
			if (_allySecondaryWorldLvLabel != null) _allySecondaryWorldLvLabel.Text = _allyGateHp[1] > 0 ? $"Chợ {a1} · Lv{_marketLevel}" : $"Chợ {a1} · SẬP";

			if (_enemyWorldHpBar != null) { _enemyWorldHpBar.MaxValue = _enemyGateMaxHp; _enemyWorldHpBar.Value = _enemyGateHp[0]; }
			if (_enemyWorldLvLabel != null) _enemyWorldLvLabel.Text = _enemyGateHp[0] > 0 ? $"Chợ {e0} · Lv{_enemyMarketLevel}" : $"Chợ {e0} · SẬP";
			if (_enemySecondaryWorldHpBar != null) { _enemySecondaryWorldHpBar.MaxValue = _enemyGateMaxHp; _enemySecondaryWorldHpBar.Value = _enemyGateHp[1]; }
			if (_enemySecondaryWorldLvLabel != null) _enemySecondaryWorldLvLabel.Text = _enemyGateHp[1] > 0 ? $"Chợ {e1} · Lv{_enemyMarketLevel}" : $"Chợ {e1} · SẬP";
			return;
		}
		if (_allyWorldHpBar != null) { _allyWorldHpBar.MaxValue = _allyMaxHp; _allyWorldHpBar.Value = _allyHp; }
		if (_allyWorldLvLabel != null) _allyWorldLvLabel.Text = allyTitle;
		if (_allySecondaryWorldHpBar != null) { _allySecondaryWorldHpBar.MaxValue = _allyMaxHp; _allySecondaryWorldHpBar.Value = _allyHp; }
		if (_allySecondaryWorldLvLabel != null) _allySecondaryWorldLvLabel.Text = allyTitle;

		if (_enemyWorldHpBar != null) { _enemyWorldHpBar.MaxValue = _enemyMaxHp; _enemyWorldHpBar.Value = _enemyHp; }
		if (_enemyWorldLvLabel != null) _enemyWorldLvLabel.Text = enemyTitle;
		if (_enemySecondaryWorldHpBar != null) { _enemySecondaryWorldHpBar.MaxValue = _enemyMaxHp; _enemySecondaryWorldHpBar.Value = _enemyHp; }
		if (_enemySecondaryWorldLvLabel != null) _enemySecondaryWorldLvLabel.Text = enemyTitle;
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
			Sync2v2TargetNamesToHud();
		}
		_hud.UpdateMatchHeader(
			_allyHp, _allyMaxHp, _marketLevel,
			_enemyHp, _enemyMaxHp, _enemyMarketLevel,
			_isUnlimitedMatchTime ? -1f : _matchTimeRemaining,
			!_isUnlimitedMatchTime && _matchTimeRemaining <= 90f,
			_midFlagOwner,
			_matchElapsedSeconds,
			_escalationPhase);
		_hud.Update2v2GateStatus(
			HasCrossMap,
			_allyGateHp[0], _allyGateHp[1], _enemyGateHp[0], _enemyGateHp[1], _allyGateMaxHp,
			_vipActive, _vipCaptureProgress,
			(!_vipActive && _vipHasPendingPlan) ? Mathf.Max(0, Mathf.CeilToInt(_vipNextSpawnTimer)) : 0,
			GetCurrentVipLeaderName(),
			VipEdgeNames[_vipDirIdx % VipEdgeNames.Length],
			_vipArchetype,
			GetGateOwnerLabel(isAlly: true, 0, shortName: true),
			GetGateOwnerLabel(isAlly: true, 1, shortName: true),
			GetGateOwnerLabel(isAlly: false, 0, shortName: true),
			GetGateOwnerLabel(isAlly: false, 1, shortName: true),
			_vipActive && _vipState == VipBehaviorState.Engaged);

		OnRadishesChanged(_economy.RedRadish, _economy.WhiteRadish, _economy.RedProgress, _economy.WhiteProgress);
		SyncLooterActiveCapHud();
		SyncUpgradeHud();
		SyncItemHud();
		SyncBuffsHud();
		SyncMinimapHud();
		_hud.SetLocalConnectionState(IsOnlinePvp, _realtime?.IsSocketConnected ?? true, _realtime?.CurrentPingMs ?? -1);
	}

	private void Sync2v2TargetNamesToHud()
	{
		if (!Is2v2Mode || _hud == null) return;
		int enemyBaseSlot = LocalSlotIndex < 2 ? 2 : 0;
		int mateSlot = LocalSlotIndex ^ 1;
		_hud.Update2v2TargetNames(SlotName(enemyBaseSlot), SlotName(enemyBaseSlot + 1), SlotName(mateSlot));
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
				EffectText = _allyHp >= GetEffectiveSurvivingMaxHp(isAlly: true) ? "Máu Chợ đang đầy" : $"Hồi ngay +{QuickRepairHealAmount} Máu",
				IconPath = "res://assets/sprites/icons/ruong_vang_cho.png",
				IsActiveSkill = true, GoldCost = QuickRepairCost,
				CooldownRemaining = _quickRepairCooldown,
				CanAfford = _allyHp < GetEffectiveSurvivingMaxHp(isAlly: true) && _quickRepairCooldown <= 0.05f && gold >= QuickRepairCost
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
		if (_buffMoveSpeedTimer > 0.05f) buffs.Add(new BattleBuffView { Label = _buffAttackSpeedTimer > 0.05f ? "Trống Thúc +35%" : "Tốc chạy +35%", RemainingSeconds = _buffMoveSpeedTimer, Accent = new Color(1f, 0.88f, 0.42f, 1f) });
		if (_buffDamageTimer > 0.05f) buffs.Add(new BattleBuffView { Label = "Ớt Hiểm +30%", RemainingSeconds = _buffDamageTimer, Accent = new Color(1f, 0.56f, 0.34f, 1f) });
		if (_buffShieldTimer > 0.05f) buffs.Add(new BattleBuffView { Label = "Chiêng Hộ -30%", RemainingSeconds = _buffShieldTimer, Accent = new Color(0.60f, 0.88f, 1f, 1f) });
		if (_buffCashDoubleTimer > 0.05f) buffs.Add(new BattleBuffView { Label = "Lộc Vàng x2", RemainingSeconds = _buffCashDoubleTimer, Accent = new Color(1f, 0.88f, 0.30f, 1f) });
		_hud.UpdateActiveBuffs(buffs);
	}

	private void SyncMinimapHud()
	{
		if (_hud?.Minimap == null || _camera == null) return;

		_allyPosScratch.Clear();
		for (int i = 0; i < _allyUnits.Count; i++)
		{
			if (IsInstanceValid(_allyUnits[i]) && !_allyUnits[i].IsDead)
			{
				_allyPosScratch.Add(HasCrossMap && !_allyUnits[i].IsLooter ? _allyUnits[i].FootGlobalPosition : _allyUnits[i].GlobalPosition);
			}
		}
		_enemyPosScratch.Clear();
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			if (IsInstanceValid(_enemyUnits[i]) && !_enemyUnits[i].IsDead && !_enemyUnits[i].IsStealthed)
			{
				_enemyPosScratch.Add(HasCrossMap && !_enemyUnits[i].IsLooter ? _enemyUnits[i].FootGlobalPosition : _enemyUnits[i].GlobalPosition);
			}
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
		Vector2 threatenedGate = AllyBasePos;
		int nearPrimary = 0;
		int nearSecondary = 0;
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var e = _enemyUnits[i];
			if (!IsInstanceValid(e) || e.IsDead || e.IsStealthed) continue;
			if (HasCrossMap)
			{
				if (e.GlobalPosition.DistanceTo(AllyBasePos) <= 460f) { nearbyEnemyCount++; nearPrimary++; }
				else if (AllySecondaryBasePos != Vector2.Zero && e.GlobalPosition.DistanceTo(AllySecondaryBasePos) <= 460f) { nearbyEnemyCount++; nearSecondary++; }
			}
			else if (Mathf.Abs(e.GlobalPosition.X - AllyBaseFrontX) <= 440f)
			{
				nearbyEnemyCount++;
				nearPrimary++;
			}
		}
		if (HasCrossMap && nearSecondary > nearPrimary && AllySecondaryBasePos != Vector2.Zero)
		{
			threatenedGate = AllySecondaryBasePos;
		}

		bool allyThreatened = _allyBaseDamagedAlertTimer > 0.05f || nearbyEnemyCount > 0;
		bool allyOffLeft = HasCrossMap
			? !camRect.Grow(-40f).HasPoint(threatenedGate)
			: AllyBaseFrontX < camLeft + 45f;

		bool midUnderEnemyCapture = _midFlagOwner >= 0 && _midFlagCaptureProgress < -0.15f;
		bool midOffLeft = MidFlagPos.X < camLeft + 25f;
		bool midOffRight = MidFlagPos.X > camRight - 25f;

		bool showLeft = false;
		string leftText = "";
		bool leftUrgent = true;
		Vector2 leftTarget = HasCrossMap ? threatenedGate : new Vector2(AllyBasePos.X + 260f, AllyBasePos.Y);

		if (allyThreatened && allyOffLeft)
		{
			showLeft = true;
			int hpPct = Mathf.Clamp(Mathf.RoundToInt(_allyHp * 100f / Mathf.Max(1, _allyMaxHp)), 0, 100);
			leftText = nearbyEnemyCount > 0
				? $"Chợ Ta ({hpPct}%) · {nearbyEnemyCount} địch"
				: $"Chợ Ta bị đánh! ({hpPct}%)";
			leftUrgent = true;
			leftTarget = HasCrossMap ? threatenedGate : new Vector2(AllyBasePos.X + 260f, AllyBasePos.Y);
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
		"Gọi quân nhanh" => "Gọi nhanh",
		"Bình Trà Thảo Mộc" => "Trà Thảo Mộc",
		"Trống Thúc Chợ" => "Trống Thúc",
		"Ớt Hiểm Cay Nồng" => "Ớt Hiểm",
		"Chiêng Đồng Hộ Chợ" => "Chiêng Đồng",
		"Lộc Vàng Thần Tài" => "Lộc Vàng",
		"Gánh Bội Thu" => "Gánh Bội Thu",
		"Lệnh Bài Đổi Danh" => "Đổi Danh",
		_ => name
	};

	private float GetTargetMarketGateHpRatio(BattleUnit attacker)
	{
		if (HasCrossMap)
		{
			int gateIdx = ResolveCrossGateIdxForUnit(targetIsAlly: !attacker.IsAlly, attacker);
			int gateHp = attacker.IsAlly ? _enemyGateHp[gateIdx] : _allyGateHp[gateIdx];
			int gateMax = Math.Max(1, attacker.IsAlly ? _enemyGateMaxHp : _allyGateMaxHp);
			return Mathf.Clamp((float)gateHp / gateMax, 0f, 1f);
		}
		int hp = attacker.IsAlly ? _enemyHp : _allyHp;
		int maxHp = Math.Max(1, attacker.IsAlly ? _enemyMaxHp : _allyMaxHp);
		return Mathf.Clamp((float)hp / maxHp, 0f, 1f);
	}

	/// <summary>
	/// Bộ não chọn mục tiêu chiến thuật 3 chế độ (tham khảo StarCraft II, Liên Quân Mobile, Clash Royale & Rise of Kingdoms):
	/// - Mode 0 (Đánh dọc đường): Attack-Move bám hành lang có dây xích (Corridor Leash) chống đuổi lạc đường, vẫn dứt điểm Chợ hấp hối (<18% HP).
	/// - Mode 1 (Thông minh): Bỏ qua địch ở rìa/sau lưng; chỉ đánh khi bị Tank khiêu khích, địch chắn trực diện phía trước, cơ hội 1-hit kill (<34% HP), hoặc phản xạ tự vệ khi bị vây đánh.
	/// - Mode 2 (Đâm thẳng): Tập trung 100% vào Chợ / mục tiêu ghim; chỉ phá vây khi bị Tank chặn cứng sát mặt (<=95px) hoặc bị vây sắp chết ở xa Chợ (chống tự sát vô ích).
	/// - Cửa sổ RoK Disengage (2.2s sau lệnh tay): giúp quân bứt thoát dứt khoát khỏi đám đông cũ để chạy đúng lệnh người chơi!
	/// </summary>
	private BattleUnit FindSmartTarget(BattleUnit attacker, List<BattleUnit> enemies, out bool isWithinAttackRange)
	{
		isWithinAttackRange = false;
		if (attacker == null || enemies == null || enemies.Count == 0) return null;

		bool dualLanes = Is2v2Mode && HasDualLanes;
		int stance = ResolveUnitCombatMode(attacker);
		bool isDisengaging = attacker.ManualDisengageTimer > 0.01f;
		float aggroRadius = Mathf.Max(attacker.AttackRange + 40f, attacker.IsRanged ? 315f : 235f);
		var retaliationUnit = attacker.GetActiveRetaliationTarget();
		Vector2 attackerFoot = attacker.FootGlobalPosition;
		float attackerHpRatio = attacker.MaxHp > 0 ? (float)attacker.CurrentHp / attacker.MaxHp : 1f;

		// Xác định Chợ mục tiêu, Chợ nhà, trục hành lang và hướng tiến chuẩn
		Vector2 oppGatePos = attacker.IsAlly ? EnemyBasePos : AllyBasePos;
		Vector2 homeGatePos = attacker.IsAlly ? AllyBasePos : EnemyBasePos;
		if (HasCrossMap && attacker.UseDualLaneCurve)
		{
			oppGatePos = attacker.CurveTargetPos + new Vector2(0f, 86f);
			int ownerSlot = attacker.OwnerSlot >= 0 ? attacker.OwnerSlot : (attacker.IsAlly ? 0 : 2);
			homeGatePos = ResolveCrossMapHomeBasePos(attacker.IsAlly, ownerSlot);
		}
		float distToOppGate = attackerFoot.DistanceTo(oppGatePos);
		float oppGateHpRatio = GetTargetMarketGateHpRatio(attacker);
		bool isHuntingVip = HasCrossMap && attacker.LaneIndex == 3 && _vipActive;
		bool attackerNearOppGate = !isHuntingVip && distToOppGate <= 300f;
		bool isInBaseStrikeZone = !isHuntingVip && distToOppGate <= Mathf.Max(attacker.AttackRange + 42f, 175f);
		bool attackerDefendingHome = (HasCrossMap && attacker.LaneIndex == 2) || attackerFoot.DistanceTo(homeGatePos) <= 440f;

		// Ở chế độ Đâm thẳng (Mode 2), khi đã tới sát tầm đập Chợ -> khóa 100% dồn sát thương Chợ (Backdoor / Siege commitment)!
		if (stance == 2 && isInBaseStrikeZone && !attackerDefendingHome)
		{
			return null;
		}

		Vector2 laneAnchor = attacker.GetLaneAnchorPoint();
		float offLaneDist = isHuntingVip ? 0f : attackerFoot.DistanceTo(laneAnchor);
		Vector2 forwardDir = attacker.GetLaneForwardDirection();
		if (isHuntingVip)
		{
			var vipTarget = GetNearestAliveVipMember(attackerFoot);
			if (vipTarget != null && IsInstanceValid(vipTarget.Root))
			{
				Vector2 toVip = vipTarget.Root.Position - attackerFoot;
				if (toVip.LengthSquared() > 1f) forwardDir = toVip.Normalized();
			}
		}

		// Đếm áp lực bị vây đánh sát mặt để kích hoạt phản xạ tự vệ thông minh (chống đi bộ chịu chết)
		int meleeCrowdPressure = 0;
		for (int k = 0; k < enemies.Count; k++)
		{
			var ek = enemies[k];
			if (!IsInstanceValid(ek) || ek.IsDead) continue;
			if (ek.FootGlobalPosition.DistanceSquaredTo(attackerFoot) <= 135f * 135f
				&& (ek.CurrentCombatTarget == attacker || ek == retaliationUnit))
			{
				meleeCrowdPressure++;
			}
		}

		BattleUnit best = null;
		float bestScore = float.MaxValue;
		bool bestInRange = false;

		for (int i = 0; i < enemies.Count; i++)
		{
			var e = enemies[i];
			if (!IsInstanceValid(e) || !e.IsTargetableByUnit(attacker)) continue;

			float dist;
			bool inRange;
			Vector2 toEnemy = e.FootGlobalPosition - attackerFoot;
			if (dualLanes)
			{
				if (!_dualLaneNav.CanUnitsEngage(attacker, e)) continue;
				dist = toEnemy.Length();
				inRange = dist <= attacker.AttackRange;
			}
			else
			{
				float dx = Mathf.Abs(e.GlobalPosition.X - attacker.GlobalPosition.X);
				float dy = Mathf.Abs(e.GlobalPosition.Y - attacker.GlobalPosition.Y);
				dist = dx + dy * 0.25f;
				inRange = dx <= attacker.AttackRange;
			}

			bool isRetaliation = retaliationUnit == e && dist <= Mathf.Max(aggroRadius + 35f, 260f);
			if (!isRetaliation && dist > aggroRadius) continue;

			float fwdDot = toEnemy.LengthSquared() > 1f ? toEnemy.Normalized().Dot(forwardDir) : 1f;
			float eHpRatio = e.MaxHp > 0 ? (float)e.CurrentHp / e.MaxHp : 1f;
			bool enemyNearHomeGate = e.FootGlobalPosition.DistanceTo(homeGatePos) <= 320f;
			bool enemyBlockingOppGate = attackerNearOppGate && e.FootGlobalPosition.DistanceTo(oppGatePos) <= 265f;

			// === LỌC THEO THẾ ĐÁNH CHIẾN THUẬT (AAA STANCE FILTER) ===
			if (isDisengaging)
			{
				// Cửa sổ bứt thoát RoK (2.2s): bỏ qua mọi kẻ địch TRỪ Tank địch chặn cứng sát mặt phía trước (<= 85px)
				bool tankHardStop = e.IsTank && dist <= 85f && fwdDot >= 0.55f;
				if (!tankHardStop) continue;
			}
			else if (stance == 0)
			{
				// MODE 0 — ĐÁNH DỌC ĐƯỜNG (StarCraft Attack-Move + Corridor Leash):
				// 1) Dây xích bám làn: không bỏ đường chạy đuổi kẻ địch rẽ sang nhánh khác (>245px khỏi trục làn)
				if (!inRange && !attackerDefendingHome && !isHuntingVip && !enemyNearHomeGate)
				{
					float enemyOffLane = e.FootGlobalPosition.DistanceTo(laneAnchor);
					if (enemyOffLane > 245f || offLaneDist > 220f) continue;
				}
				// 2) Chợ địch đang hấp hối (<18% HP) & ta đã đứng trong tầm đập Chợ: chỉ đánh lại nếu bị chặn cực sát
				if (isInBaseStrikeZone && oppGateHpRatio <= 0.18f && dist > 110f && !isRetaliation)
				{
					continue;
				}
			}
			else if (stance == 1)
			{
				// MODE 1 — THÔNG MINH (Tactical Hybrid chuẩn Liên Quân / Clash Royale / RoK):
				if (isInBaseStrikeZone && !attackerDefendingHome)
				{
					// Đã áp sát tầm đánh Chợ địch:
					// - Chợ <= 30% HP -> ưu tiên tuyệt đối kết liễu Chợ (chỉ quay lại nếu bị Tank chặn sát mặt)
					if (oppGateHpRatio <= 0.30f)
					{
						if (!(e.IsTank && dist <= 95f)) continue;
					}
					else
					{
						// Chợ còn nhiều máu: đánh trả lính thủ Chợ đang đánh mình hoặc đứng chắn ngay cửa Chợ (<=155px)
						if (!isRetaliation && !(enemyBlockingOppGate && dist <= 155f)) continue;
					}
				}
				else if (!attackerDefendingHome)
				{
					// Đang hành quân trên đường: bỏ qua lính rìa / khác nhánh / sau lưng; chỉ giao chiến khi thật sự có lợi hoặc bị chặn!
					bool tankTaunt = e.IsTank && dist <= (attacker.IsAssassin ? 96f : 165f) && fwdDot >= 0.10f;
					bool directBlocker = dist <= (attacker.IsRanged ? 185f : 128f) && fwdDot >= 0.42f;
					bool freeKill = inRange && eHpRatio <= 0.34f;
					bool selfDefense = isRetaliation && dist <= attacker.AttackRange + 28f
						&& (meleeCrowdPressure >= 2 || attackerHpRatio <= 0.58f || dist <= 118f);
					bool assassinDive = attacker.IsAssassin && (e.IsRanged || e.IsCryoController) && dist <= 180f && fwdDot >= 0.15f;
					if (!tankTaunt && !directBlocker && !freeKill && !selfDefense && !assassinDive)
					{
						continue;
					}
				}
			}
			else
			{
				// MODE 2 — ĐÂM THẲNG (Siege Rush thông minh, chống tự sát vô ích):
				// Bỏ qua toàn bộ lính rỉa máu & đi ngang; CHỈ phá vây trong 2 trường hợp:
				// (a) Bị Đỡ đòn (Chú Tư) chặn cứng ngay trước mũi (<= 95px)
				// (b) Còn cách xa Chợ (> 320px) mà bị vây sát mặt sắp gục -> đánh phá vây thay vì đứng chịu chết!
				bool tankHardBlock = e.IsTank && dist <= 95f && fwdDot >= 0.50f;
				bool emergencyBreakout = distToOppGate > 320f && dist <= 88f
					&& (meleeCrowdPressure >= 2 || (isRetaliation && attackerHpRatio <= 0.35f));
				if (!tankHardBlock && !emergencyBreakout)
				{
					continue;
				}
			}

			float score = dist;

			// 1) Ưu tiên cao mục tiêu đang sẵn trong tầm đánh để không bỏ lỡ nhịp đòn
			if (inRange) score -= 55f;

			// 2) Đánh trả người vừa đánh mình (khi địch đánh Chợ mà ta thả quân ra đánh lại -> địch quay ra nghênh chiến!)
			if (isRetaliation) score -= 95f;

			// 3) Khi áp sát Chợ địch và có quân phòng thủ đứng chắn ngay trước cổng -> ưu tiên dọn quân chặn cửa
			if (enemyBlockingOppGate) score -= 80f;

			// 4) Quân đang thủ nhà / Chi viện ưu tiên cao nhất địch đang đứng sát Chợ nhà
			if (attackerDefendingHome && enemyNearHomeGate) score -= 75f;

			// 5) Khiêu khích của Đỡ đòn (Chú Tư Bán Cá) bảo kê tuyến sau & Chợ
			if (e.IsTank && dist <= 200f)
			{
				score -= attacker.IsAssassin ? 25f : 85f;
			}

			// 6) Logic theo vai trò: Sát thủ săn máu yếu & tuyến sau; Khống chế chia đóng băng đều
			if (attacker.IsAssassin)
			{
				if (eHpRatio <= 0.45f) score -= 75f;
				if (e.IsRanged || e.IsCryoController) score -= 60f;
			}
			else if (attacker.IsCryoController && !e.IsFrozen)
			{
				score -= 45f;
			}

			// 7) Ưu tiên địch chắn đúng hướng phía trước hơn địch đứng lệch ngang
			if (fwdDot >= 0.50f) score -= 24f;

			// 8) Độ dính mục tiêu (Hysteresis) chống giật đổi qua lại giữa 2 kẻ địch bằng khoảng cách
			if (e == attacker.CurrentCombatTarget && dist <= attacker.AttackRange + 28f)
			{
				score -= 38f;
			}

			if (score < bestScore)
			{
				bestScore = score;
				best = e;
				bestInRange = inRange;
			}
		}

		isWithinAttackRange = best != null && bestInRange;
		return best;
	}

	private BattleUnit FindNearestTarget(BattleUnit attacker, List<BattleUnit> enemies) =>
		FindSmartTarget(attacker, enemies, out _);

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

	private void SpawnFloatingText(string text, Vector2 worldPos, Color color, bool isDamageNumber = false)
	{
		if (isDamageNumber && _data != null && !_data.ShowFloatingDamageNumbers) return;
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		var lbl = new Label
		{
			Text = text,
			Position = worldPos + new Vector2((float)GD.RandRange(-16, 16), 0f),
			ZAsRelative = false,
			ZIndex = 3000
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
			ZAsRelative = false,
			ZIndex = 3020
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
			ZAsRelative = false,
			ZIndex = 2780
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
			ZAsRelative = false,
			ZIndex = lingeringPuddle ? 10 : 2800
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
		Vector2 delta = target.FootGlobalPosition - tank.FootGlobalPosition;
		Vector2 splashDir = delta.LengthSquared() > 1f ? delta.Normalized() : new Vector2(pushDir, 0f);
		target.ApplyKnockback(pushDir * TankUnitConfig.HeavySlapKnockbackX, AllyBaseFrontX + 60f, EnemyBaseFrontX - 60f);
		SpawnWaterSplashBurst(target.GlobalPosition + new Vector2(-splashDir.X * 14f, -18f), splashDir);
		SpawnFloatingText("Vả cá!", target.GlobalPosition + new Vector2(0, -148), new Color(0.56f, 0.90f, 1.0f, 1f));
	}

	private void SpawnTrayShieldBurst(Vector2 worldPos)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var burst = new TrayShieldBurstVfx
		{
			Position = worldPos,
			ZAsRelative = false,
			ZIndex = 2800
		};
		parent.AddChild(burst);
	}

	private void SpawnWaterSplashBurst(Vector2 worldPos, Vector2 splashDir)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;
		var burst = new WaterSplashBurstVfx(splashDir)
		{
			Position = worldPos,
			ZAsRelative = false,
			ZIndex = 2800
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

		private readonly float _baseAngle;
		private readonly Droplet[] _drops = new Droplet[9];
		private readonly Vector2[] _pts = new Vector2[4];
		private float _elapsed = 0f;
		private const float Duration = 0.36f;

		public WaterSplashBurstVfx(Vector2 splashDir)
		{
			_baseAngle = splashDir.LengthSquared() > 0.001f ? Mathf.Atan2(splashDir.Y, splashDir.X) : 0f;
		}

		public override void _Ready()
		{
			for (int i = 0; i < _drops.Length; i++)
			{
				float spread = (float)GD.RandRange(-1.15, 1.15);
				float a = _baseAngle + spread;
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
			ZAsRelative = false,
			ZIndex = 2800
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
			ZAsRelative = false,
			ZIndex = 2780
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
			ZAsRelative = false,
			ZIndex = 2800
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
			ZAsRelative = false,
			ZIndex = 2780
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
			ZAsRelative = false,
			ZIndex = 2800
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
			ZAsRelative = false,
			ZIndex = 2800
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
			ZAsRelative = false,
			ZIndex = 2780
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
				ZIndex = 1
			};
			_bodyRoot.AddChild(_heldFoodSprite);

			_roleTag = new Label
			{
				Text = $"Lv.1 {_baseTitle}",
				Position = new Vector2(-92f, -226f),
				Size = new Vector2(184f, 24f),
				HorizontalAlignment = HorizontalAlignment.Center,
				ZAsRelative = false,
				ZIndex = 2910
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
			if (_sprite != null && (_sprite.Animation == "attack" || _sprite.Animation == "attack_up" || _sprite.Animation == "attack_down"))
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
				ZAsRelative = false,
				ZIndex = 3020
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
			string throwAnim = "attack";
			bool verticalThrow = false;
			if (targetWorldPos.HasValue)
			{
				float dx = targetWorldPos.Value.X - GlobalPosition.X;
				float dy = targetWorldPos.Value.Y - (GlobalPosition.Y - 120f);
				string cand = dy < 0f ? "attack_up" : "attack_down";
				if (Mathf.Abs(dy) > Mathf.Abs(dx) * 1.15f && Mathf.Abs(dy) > 24f
					&& _sprite?.SpriteFrames != null && _sprite.SpriteFrames.HasAnimation(cand))
				{
					throwAnim = cand;
					verticalThrow = true;
					_throwAimTilt = 0f;
				}
				else
				{
					_throwAimTilt = Mathf.Clamp(dy / 1600f, -0.08f, 0.08f) * outwardSign;
				}
			}
			else
			{
				_throwAimTilt = 0f;
			}
			if (verticalThrow && _bodyRoot != null && IsInstanceValid(_bodyRoot))
			{
				_bodyRoot.Scale = Vector2.One;
				_bodyRoot.Rotation = 0f;
				_bodyRoot.Skew = 0f;
			}
			else
			{
				SetFacingSign(outwardSign, diagonalStance: true);
			}
			if (_sprite != null && _sprite.SpriteFrames != null && _sprite.SpriteFrames.HasAnimation(throwAnim))
			{
				_sprite.Scale = new Vector2(_attackScale, _attackScale);
				_sprite.SpeedScale = speedScale;
				_sprite.Frame = 0;
				_sprite.Play(throwAnim);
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
			Vector2 moveDelta = desired - Position;
			float speed = _isRetreating ? RetreatSpeed : SprintOutSpeed;
			float distToTarget = moveDelta.Length();
			bool isMoving = distToTarget > 3f;

			if (isMoving)
			{
				Position = Position.MoveToward(desired, speed * dt);
			}
			ZAsRelative = false;
			ZIndex = MapPropOccluder.ComputeDepthZ(GlobalPosition.Y);

			// Cập nhật độ mờ mượt khi bước ra khỏi cửa Chợ (0 -> 1) và khi lui ngược vào cửa Chợ (1 -> 0)
			float distFromDoor = Position.DistanceTo(_doorPos);
			float alpha = Mathf.Clamp(distFromDoor / (totalPath * 0.28f), 0f, 1f);
			Modulate = new Color(1f, 1f, 1f, alpha);

			if (_isRetreating && distFromDoor <= 4f)
			{
				ResetHiddenInMarket();
				return;
			}

			bool useVerticalWalk = isMoving
				&& !_isThrowing
				&& Mathf.Abs(moveDelta.Y) > Mathf.Abs(moveDelta.X) * 1.1f
				&& _sprite?.SpriteFrames != null
				&& _sprite.SpriteFrames.HasAnimation("walk_up")
				&& _sprite.SpriteFrames.HasAnimation("walk_down");

			if (useVerticalWalk)
			{
				_throwAimTilt = 0f;
				if (_bodyRoot != null && IsInstanceValid(_bodyRoot))
				{
					_bodyRoot.Scale = Vector2.One;
					_bodyRoot.Rotation = 0f;
					_bodyRoot.Skew = 0f;
				}
			}
			else if (_isThrowing || !_isRetreating)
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
				string moveAnim = useVerticalWalk
					? (moveDelta.Y < 0f ? "walk_up" : "walk_down")
					: "walk";
				if (_sprite != null && (!_sprite.IsPlaying() || _sprite.Animation != moveAnim))
				{
					_sprite.Scale = new Vector2(_walkScale, _walkScale);
					_sprite.SpeedScale = 1.0f;
					_sprite.Play(moveAnim);
				}
				if (_heldFoodSprite != null)
				{
					_heldFoodSprite.Visible = !reloading && !_isRetreating;
					int wf = _sprite != null ? _sprite.Frame : 0;
					float bobY = (wf % 2 == 0) ? -116f : -122f;
					_heldFoodSprite.Position = new Vector2(useVerticalWalk ? 22f : 31f, bobY);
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
				ZIndex = 0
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

	private sealed partial class PinnedTargetReticle : Node2D
	{
		private float _pulseTime = 0f;
		private float _popScale = 1.0f;
		private string _badgeText = "GHIM";
		private Color _accent = new(1f, 0.42f, 0.30f, 1f);
		private Label _badgeLabel;

		public override void _Ready()
		{
			_badgeLabel = new Label
			{
				Text = _badgeText,
				Position = new Vector2(-120f, -92f),
				Size = new Vector2(240f, 34f),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			if (OrcishFont != null) _badgeLabel.AddThemeFontOverride("font", OrcishFont);
			_badgeLabel.AddThemeFontSizeOverride("font_size", 22);
			_badgeLabel.AddThemeColorOverride("font_color", _accent);
			_badgeLabel.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.02f, 0.96f));
			_badgeLabel.AddThemeConstantOverride("outline_size", 5);
			AddChild(_badgeLabel);
		}

		public void TriggerPulse()
		{
			_popScale = 1.38f;
			_pulseTime = 0f;
			QueueRedraw();
		}

		public void UpdateVisual(float dt, string badgeText, Color accent)
		{
			_pulseTime += dt * 4.2f;
			_popScale = Mathf.Lerp(_popScale, 1.0f, Mathf.Clamp(dt * 9.0f, 0f, 1f));
			bool changed = _badgeText != badgeText || !_accent.IsEqualApprox(accent);
			_badgeText = badgeText;
			_accent = accent;
			if (_badgeLabel != null && changed)
			{
				_badgeLabel.Text = badgeText;
				_badgeLabel.AddThemeColorOverride("font_color", accent);
			}
			QueueRedraw();
		}

		public override void _Draw()
		{
			float wave = 0.5f + 0.5f * Mathf.Sin(_pulseTime);
			float r = (104f + 10f * wave) * _popScale;
			Color ringCol = new(_accent.R, _accent.G, _accent.B, 0.58f + 0.30f * wave);
			Color fillCol = new(_accent.R, _accent.G, _accent.B, 0.08f + 0.05f * wave);

			DrawSetTransform(Vector2.Zero, 0f, new Vector2(1f, 0.56f));
			DrawCircle(Vector2.Zero, r, fillCol);
			DrawArc(Vector2.Zero, r, 0f, Mathf.Tau, 44, ringCol, 5.5f);
			DrawArc(Vector2.Zero, r * 0.72f, 0f, Mathf.Tau, 32, new Color(ringCol.R, ringCol.G, ringCol.B, 0.42f), 2.5f);

			float tickIn = r * 0.86f;
			float tickOut = r * 1.18f;
			for (int k = 0; k < 4; k++)
			{
				float ang = k * Mathf.Pi * 0.5f;
				Vector2 d = new(Mathf.Cos(ang), Mathf.Sin(ang));
				DrawLine(d * tickIn, d * tickOut, new Color(1f, 0.96f, 0.84f, 0.92f), 5.0f);
			}
		}
	}

	private sealed partial class RokRedirectOverlay : Node2D
	{
		private bool _holdOnly;
		private bool _selectedOnly;
		private float _holdProgress;
		private float _animTime;
		private Vector2 _startPos;
		private Vector2 _endPos;
		private Color _accent = new(1f, 0.88f, 0.36f, 1f);
		private bool _isSnappedTarget;
		private PanelContainer _pill;
		private Label _pillLabel;

		public override void _Ready()
		{
			_pill = new PanelContainer
			{
				Visible = false,
				MouseFilter = Control.MouseFilterEnum.Ignore
			};
			_pill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
			{
				BgColor = new Color(0.04f, 0.12f, 0.16f, 0.90f),
				BorderColor = new Color(1f, 0.88f, 0.44f, 0.92f),
				BorderWidthLeft = 2,
				BorderWidthTop = 2,
				BorderWidthRight = 2,
				BorderWidthBottom = 2,
				CornerRadiusTopLeft = 14,
				CornerRadiusTopRight = 14,
				CornerRadiusBottomRight = 14,
				CornerRadiusBottomLeft = 14,
				ContentMarginLeft = 16,
				ContentMarginRight = 16,
				ContentMarginTop = 6,
				ContentMarginBottom = 6
			});
			_pillLabel = new Label
			{
				Text = "",
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			if (OrcishFont != null) _pillLabel.AddThemeFontOverride("font", OrcishFont);
			_pillLabel.AddThemeFontSizeOverride("font_size", 22);
			_pillLabel.AddThemeColorOverride("font_color", Colors.White);
			_pillLabel.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.04f, 0.02f, 0.96f));
			_pillLabel.AddThemeConstantOverride("outline_size", 4);
			_pill.AddChild(_pillLabel);
			AddChild(_pill);
		}

		public void HideOverlay()
		{
			Visible = false;
			if (_pill != null) _pill.Visible = false;
		}

		public void ShowHoldProgress(Vector2 unitFootPos, float progress)
		{
			Visible = true;
			_holdOnly = true;
			_selectedOnly = false;
			_holdProgress = Mathf.Clamp(progress, 0f, 1f);
			_startPos = unitFootPos;
			if (_pill != null) _pill.Visible = false;
			QueueRedraw();
		}

		public void ShowSelectedUnitRing(float dt, Vector2 unitFootPos, string unitName)
		{
			Visible = true;
			_holdOnly = false;
			_selectedOnly = true;
			_animTime += dt * 4.5f;
			_startPos = unitFootPos;
			_accent = new Color(1f, 0.90f, 0.34f, 1f);
			if (_pill != null && _pillLabel != null)
			{
				_pill.Visible = true;
				_pillLabel.Text = $"{unitName} · Chạm mục tiêu";
				_pillLabel.AddThemeColorOverride("font_color", _accent);
				if (_pill.GetThemeStylebox("panel") is StyleBoxFlat sb)
				{
					sb.BorderColor = new Color(_accent.R, _accent.G, _accent.B, 0.95f);
				}
				Vector2 minSz = _pill.GetCombinedMinimumSize();
				_pill.Position = unitFootPos + new Vector2(-minSz.X * 0.5f, -188f);
			}
			QueueRedraw();
		}

		public void ShowActiveArrow(float dt, Vector2 startPos, Vector2 endPos, Color accent, string label, bool isSnappedTarget)
		{
			Visible = true;
			_holdOnly = false;
			_selectedOnly = false;
			_animTime += dt * 4.5f;
			_startPos = startPos;
			_endPos = endPos;
			_accent = accent;
			_isSnappedTarget = isSnappedTarget;

			if (_pill != null && _pillLabel != null)
			{
				_pill.Visible = !string.IsNullOrEmpty(label);
				_pillLabel.Text = label ?? string.Empty;
				_pillLabel.AddThemeColorOverride("font_color", accent);
				if (_pill.GetThemeStylebox("panel") is StyleBoxFlat sb)
				{
					sb.BorderColor = new Color(accent.R, accent.G, accent.B, 0.95f);
				}
				Vector2 minSz = _pill.GetCombinedMinimumSize();
				_pill.Position = endPos + new Vector2(-minSz.X * 0.5f, -minSz.Y - 48f);
			}
			QueueRedraw();
		}

		public override void _Draw()
		{
			if (_holdOnly)
			{
				DrawSetTransform(_startPos, 0f, new Vector2(1f, 0.58f));
				DrawArc(Vector2.Zero, 62f, 0f, Mathf.Tau, 32, new Color(1f, 0.92f, 0.56f, 0.28f), 5f);
				DrawArc(Vector2.Zero, 62f, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + Mathf.Tau * _holdProgress, 32, new Color(1f, 0.90f, 0.36f, 0.96f), 7f);
				return;
			}

			if (_selectedOnly)
			{
				float selWave = 0.5f + 0.5f * Mathf.Sin(_animTime * 1.4f);
				float sr = 62f + 6f * selWave;
				DrawSetTransform(_startPos, 0f, new Vector2(1f, 0.58f));
				DrawCircle(Vector2.Zero, sr, new Color(1f, 0.90f, 0.34f, 0.16f));
				DrawArc(Vector2.Zero, sr, 0f, Mathf.Tau, 36, new Color(1f, 0.94f, 0.48f, 0.96f), 5.5f);
				return;
			}

			// 1) Vòng chọn sáng dưới chân quân đang được điều phối
			DrawSetTransform(_startPos, 0f, new Vector2(1f, 0.58f));
			DrawCircle(Vector2.Zero, 58f, new Color(_accent.R, _accent.G, _accent.B, 0.16f));
			DrawArc(Vector2.Zero, 58f, 0f, Mathf.Tau, 36, new Color(1f, 0.95f, 0.64f, 0.95f), 5.5f);

			// Reset transform để vẽ mũi tên chiến thuật mượt dạng đường cong Bezier
			DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

			Vector2 delta = _endPos - _startPos;
			float dist = delta.Length();
			if (dist >= 34f)
			{
				Vector2 mid = (_startPos + _endPos) * 0.5f + new Vector2(0f, -Mathf.Clamp(dist * 0.16f, 22f, 110f));
				const int segments = 26;
				float dashPhase = (_animTime * 0.42f) % 1.0f;

				for (int i = 0; i < segments; i++)
				{
					float t0 = (float)i / segments;
					float t1 = (float)(i + 1) / segments;
					Vector2 p0 = EvalQuadBezier(_startPos, mid, _endPos, t0);
					Vector2 p1 = EvalQuadBezier(_startPos, mid, _endPos, t1);
					if (i % 2 == 0)
					{
						float glow = 0.55f + 0.45f * Mathf.Sin((t0 - dashPhase) * Mathf.Tau * 2f);
						DrawLine(p0, p1, new Color(0.05f, 0.05f, 0.05f, 0.55f), 11f, true);
						DrawLine(p0, p1, new Color(_accent.R, _accent.G, _accent.B, 0.72f + 0.28f * glow), 6.5f, true);
					}
				}

				Vector2 tipDir = (_endPos - EvalQuadBezier(_startPos, mid, _endPos, 0.92f)).Normalized();
				Vector2 perp = new(-tipDir.Y, tipDir.X);
				Vector2 tip = _endPos;
				Vector2 left = tip - tipDir * 28f + perp * 16f;
				Vector2 right = tip - tipDir * 28f - perp * 16f;
				DrawColoredPolygon(new[] { tip, left, right }, _accent);
				DrawPolyline(new[] { tip, left, right, tip }, new Color(1f, 0.98f, 0.90f, 0.94f), 2.5f, true);
			}

			// 2) Vòng ngắm mục tiêu tại đích đến
			float wave = 0.5f + 0.5f * Mathf.Sin(_animTime * 1.4f);
			float r = _isSnappedTarget ? (74f + 8f * wave) : (48f + 5f * wave);
			DrawSetTransform(_endPos, 0f, new Vector2(1f, 0.58f));
			DrawCircle(Vector2.Zero, r, new Color(_accent.R, _accent.G, _accent.B, 0.14f));
			DrawArc(Vector2.Zero, r, 0f, Mathf.Tau, 36, new Color(_accent.R, _accent.G, _accent.B, 0.92f), 5f);
			if (_isSnappedTarget)
			{
				for (int k = 0; k < 4; k++)
				{
					float a = k * Mathf.Pi * 0.5f;
					Vector2 d = new(Mathf.Cos(a), Mathf.Sin(a));
					DrawLine(d * (r * 0.80f), d * (r * 1.18f), Colors.White, 4.5f);
				}
			}
		}

		private static Vector2 EvalQuadBezier(Vector2 a, Vector2 b, Vector2 c, float t)
		{
			float u = 1f - t;
			return u * u * a + 2f * u * t * b + t * t * c;
		}
	}

	private sealed partial class OrderConfirmRipple : Node2D
	{
		private readonly Color _accent;
		private float _elapsed;
		private const float Duration = 0.42f;

		public OrderConfirmRipple(Color accent)
		{
			_accent = accent;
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
			float r = Mathf.Lerp(22f, 94f, 1f - (1f - t) * (1f - t));
			float alpha = (1f - t) * 0.92f;
			DrawSetTransform(Vector2.Zero, 0f, new Vector2(1f, 0.58f));
			DrawArc(Vector2.Zero, r, 0f, Mathf.Tau, 36, new Color(_accent.R, _accent.G, _accent.B, alpha), 5.5f * (1f - 0.5f * t));
		}
	}

	/// <summary>
	/// Vòng lãnh địa giao tranh chuẩn MOBA dưới chân Boss VIP khi dừng lại nghênh chiến (hiển thị rõ vùng leash & trạng thái).
	/// </summary>
	private sealed partial class VipArenaRingNode : Node2D
	{
		public float ArenaRadius = 295f;
		public Color AccentColor = new(1f, 0.78f, 0.20f, 1f);
		public bool IsEngaged = false;
		public bool IsDisengaging = false;
		public bool IsCasting = false;
		private float _fade = 0f;
		private float _time = 0f;

		public override void _Process(double delta)
		{
			float dt = (float)delta;
			_time += dt;
			float targetFade = IsEngaged ? 1f : (IsDisengaging ? 0.48f : 0f);
			_fade = Mathf.MoveToward(_fade, targetFade, dt * 3.4f);
			Visible = _fade > 0.02f;
			if (Visible) QueueRedraw();
		}

		public override void _Draw()
		{
			if (_fade <= 0.02f) return;
			float pulse = 0.5f + 0.5f * Mathf.Sin(_time * (IsCasting ? 9.5f : 3.4f));
			Color baseCol = IsDisengaging
				? new Color(0.76f, 0.88f, 1f, 1f)
				: (IsCasting ? AccentColor.Lerp(new Color(1f, 0.34f, 0.22f, 1f), 0.55f) : AccentColor);

			// Nền sàn lãnh địa mờ
			DrawCircle(Vector2.Zero, ArenaRadius, new Color(baseCol.R, baseCol.G, baseCol.B, (0.055f + 0.035f * pulse) * _fade));
			// Vòng tròn trong báo tầm đánh cơ bản
			DrawArc(Vector2.Zero, ArenaRadius * 0.62f, 0f, Mathf.Tau, 48, new Color(baseCol.R, baseCol.G, baseCol.B, 0.22f * _fade), 2.0f, antialiased: true);

			// Viền ngoài đứt nét xoay chậm (chuẩn MOBA Rồng / Tà Thần)
			const int segments = 24;
			float rotOffset = _time * (IsCasting ? 0.55f : 0.18f);
			float segArc = Mathf.Tau / segments;
			for (int i = 0; i < segments; i++)
			{
				float a0 = rotOffset + i * segArc;
				float a1 = a0 + segArc * 0.60f;
				DrawArc(Vector2.Zero, ArenaRadius, a0, a1, 5, new Color(baseCol.R, baseCol.G, baseCol.B, (0.64f + 0.26f * pulse) * _fade), IsCasting ? 4.4f : 3.2f, antialiased: true);
			}

			// 4 vạch định vị 4 hướng
			for (int k = 0; k < 4; k++)
			{
				float ang = k * Mathf.Pi * 0.5f + rotOffset * 0.5f;
				Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
				DrawLine(dir * (ArenaRadius - 14f), dir * (ArenaRadius + 8f), new Color(1f, 0.96f, 0.78f, 0.85f * _fade), 3.0f, antialiased: true);
			}
		}
	}

	/// <summary>
	/// Vòng cảnh báo kỹ năng AOE trên mặt đất: nạp đầy từ 0% -> 100% đúng bán kính thật để người chơi đọc chiêu và né/điều quân.
	/// </summary>
	private sealed partial class VipSkillTelegraphNode : Node2D
	{
		public float Radius = 180f;
		public float Progress = 0f;
		public bool IsPullWave = false;
		public Color PrimaryColor = new(1f, 0.45f, 0.14f, 1f);
		private float _pulse = 0f;

		public override void _Process(double delta)
		{
			_pulse += (float)delta * 10f;
			QueueRedraw();
		}

		public override void _Draw()
		{
			float p = Mathf.Clamp(Progress, 0f, 1f);
			float warnAlpha = 0.72f + 0.25f * Mathf.Sin(_pulse);

			// Nền cảnh báo ngoài
			DrawCircle(Vector2.Zero, Radius, new Color(PrimaryColor.R, PrimaryColor.G, PrimaryColor.B, 0.14f + 0.10f * p));

			if (IsPullWave)
			{
				// Sóng lụa xoáy thu vào trong (từ ngoài co về tâm)
				float ringR = Mathf.Lerp(Radius, Radius * 0.18f, p);
				DrawArc(Vector2.Zero, ringR, 0f, Mathf.Tau, 44, new Color(1f, 0.88f, 0.94f, 0.85f), 4.0f, antialiased: true);
				DrawArc(Vector2.Zero, Mathf.Min(Radius, ringR + 36f), 0f, Mathf.Tau, 40, new Color(PrimaryColor.R, PrimaryColor.G, PrimaryColor.B, 0.55f), 2.5f, antialiased: true);
			}
			else
			{
				// Đòn nổ lan dâng từ tâm ra rìa đúng tới 100% là kích nổ
				float fillR = Mathf.Max(8f, Radius * p);
				DrawCircle(Vector2.Zero, fillR, new Color(PrimaryColor.R, PrimaryColor.G, PrimaryColor.B, 0.24f + 0.22f * p));
				DrawArc(Vector2.Zero, fillR, 0f, Mathf.Tau, 44, new Color(1f, 0.96f, 0.76f, 0.90f), 3.4f, antialiased: true);
			}

			// Viền định giới sát thương chính xác
			DrawArc(Vector2.Zero, Radius, 0f, Mathf.Tau, 52, new Color(PrimaryColor.R, PrimaryColor.G, PrimaryColor.B, warnAlpha), 4.2f, antialiased: true);
			// Tâm báo hiệu
			DrawCircle(Vector2.Zero, 8f + 4f * p, new Color(1f, 0.96f, 0.82f, 0.88f));
		}
	}

	/// <summary>
	/// Hiệu ứng sóng nổ lan một nhịp khi Boss kích hoạt kỹ năng hoặc lá chắn.
	/// </summary>
	private sealed partial class VipShockwaveBurstNode : Node2D
	{
		private readonly float _maxRadius;
		private readonly Color _color;
		private readonly bool _inward;
		private float _elapsed = 0f;
		private const float Duration = 0.36f;

		public VipShockwaveBurstNode(float maxRadius, Color color, bool inward = false)
		{
			_maxRadius = maxRadius;
			_color = color;
			_inward = inward;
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
			float eased = 1f - (1f - t) * (1f - t);
			float r = _inward ? Mathf.Lerp(_maxRadius, 18f, eased) : Mathf.Lerp(24f, _maxRadius, eased);
			float alpha = (1f - t) * 0.92f;
			DrawCircle(Vector2.Zero, r, new Color(_color.R, _color.G, _color.B, alpha * 0.16f));
			DrawArc(Vector2.Zero, r, 0f, Mathf.Tau, 48, new Color(_color.R, _color.G, _color.B, alpha), 7.5f * (1f - 0.55f * t), antialiased: true);
			DrawArc(Vector2.Zero, r * 0.78f, 0f, Mathf.Tau, 40, new Color(1f, 0.96f, 0.82f, alpha * 0.75f), 3.0f, antialiased: true);
		}
	}
}
