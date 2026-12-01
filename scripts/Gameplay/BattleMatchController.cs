using System;
using System.Collections.Generic;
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
	private static readonly PackedScene MarketBaseEastScene = GD.Load<PackedScene>("res://prefabs/environment/market_base_lv1/market_base_lv1_east.tscn");
	private static readonly PackedScene MarketBaseWestScene = GD.Load<PackedScene>("res://prefabs/environment/market_base_lv1/market_base_lv1_west.tscn");
	private static readonly Texture2D TexFlagPoleLantern = GD.Load<Texture2D>("res://assets/sprites/map/props/flag_pole_lantern_8f.png");
	private static readonly Texture2D TexFlagClothTintable = GD.Load<Texture2D>("res://assets/sprites/map/props/flag_cloth_tintable_8f.png");
	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/FZ-Orcish.ttf");

	// Tọa độ chuẩn trên đảo map_01_market_village (World 0..3840 x 0..2304, trục đường giữa Y = 1152)
	private static readonly Vector2 AllyBasePos = new(820f, 1152f);
	private static readonly Vector2 EnemyBasePos = new(3020f, 1152f);
	private static readonly Vector2 MidFlagPos = new(1920f, 1152f);
	private const float AllySpawnX = 1100f;
	private const float EnemySpawnX = 2740f;
	private const float AllyBaseFrontX = 1055f;
	private const float EnemyBaseFrontX = 2785f;
	private const float BaseDefenseRange = 360f;
	private const int MaxUnitsPerTeam = 16;
	private const int MaxUsesPerItemPerMatch = 2;
	private const float SharedItemCooldownSeconds = 12f;

	private static readonly float[] LaneYOffsets = { -54f, 0f, 54f };
	private static readonly int[] GardenCosts = { 50, 120, 230, 380 };
	private static readonly int[] MarketCosts = { 80, 200 };
	private static readonly int[] CraftCosts = { 60, 140, 260, 420 };
	private const int FlashSaleSkillCost = 90;
	private const float FlashSaleCooldownTotal = 25f;

	private PlayerDataManager _data;
	private BattleCamera _camera;
	private Node2D _entitiesHost;
	private BattleRadishEconomy _economy;
	private BattleHud _hud;

	private Node2D _allyBaseNode;
	private Node2D _enemyBaseNode;
	private ProgressBar _allyWorldHpBar;
	private Label _allyWorldLvLabel;
	private ProgressBar _enemyWorldHpBar;
	private Label _enemyWorldLvLabel;
	private MidFlagVisual _midFlagVisual;

	private readonly List<CharacterProfile> _lineup = new();
	private readonly List<BattleUnit> _allyUnits = new();
	private readonly List<BattleUnit> _enemyUnits = new();
	private readonly List<Vector2> _allyPosScratch = new();
	private readonly List<Vector2> _enemyPosScratch = new();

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
	private float _matchDurationTotal = 300f;
	private float _matchTimeRemaining = 300f;
	private bool _suddenDeathAnnounced = false;

	private int _allyMaxHp = 1500;
	private int _allyHp = 1500;
	private int _enemyMaxHp = 1500;
	private int _enemyHp = 1500;

	private int _gardenLevel = 0; // 0..4
	private int _marketLevel = 1; // 1..3
	private int _craftLevel = 0;  // 0..4
	private int _enemyMarketLevel = 1;
	private float _flashSaleCooldown = 0f;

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
	private float _hudRefreshAccum = 0f;

	// Thống kê cuối trận
	private int _unitsDeployedCount = 0;
	private int _enemiesDefeatedCount = 0;
	private int _totalGoldEarned = 0;

	public override void _Ready()
	{
		_entitiesHost = GetParent()?.GetNodeOrNull<Node2D>("Node2D_Entities");
		_camera = GetParent()?.GetNodeOrNull<BattleCamera>("BattleCamera");

		SpawnMarketBasesAndMidFlag();

		// Nếu bản đồ đang nhúng trong SubViewport làm nền preview (PreMatchPrepScreen / MatchLoadingScreen) thì chỉ dựng 2 Nhà Chợ, ẩn HUD & dừng logic
		if (GetViewport() is SubViewport)
		{
			SetProcess(false);
			return;
		}

		_data = PlayerDataManager.Instance ?? GetNodeOrNull<PlayerDataManager>("/root/PlayerDataManager");
		ConfigureCameraForBattle();
		SetupEconomyAndHud();
		LoadPlayerLineupAndItems();
		StartNewMatchState();
	}

	public override void _Process(double delta)
	{
		if (_isPaused || _matchEnded) return;
		float dt = (float)delta;
		if (dt <= 0f) return;

		UpdateTimersAndBuffs(dt);
		UpdateMidFlagCapture(dt);
		UpdateEconomyModifiers();
		UpdateEnemyAiSpawner(dt);
		UpdateUnitsCombat(dt);
		UpdateBaseDefenseTurrets(dt);

		_hudRefreshAccum += dt;
		if (_hudRefreshAccum >= 0.08f)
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
			_camera.BoundsPadding = new Vector2(64f, 48f);
		}
		_camera.StartFocus = BattleCamera.InitialFocusMode.LeftCenter;
		_camera.EnableZoom = true;
		_camera.MinZoom = 0.80f;
		_camera.MaxZoom = 1.28f;
		_camera.FixedZoom = 1.0f;
		_camera.CallDeferred(nameof(SnapCameraToAllyBase));
	}

	private void SnapCameraToAllyBase()
	{
		if (_camera == null) return;
		_camera.ReapplyCameraConfiguration();
		Rect2 bounds = _camera.GetMapBounds();
		_camera.SnapTo(new Vector2(bounds.Position.X, AllyBasePos.Y));
		_hud?.Minimap?.ConfigureBounds(bounds, AllyBasePos, EnemyBasePos, MidFlagPos);
	}

	private void SpawnMarketBasesAndMidFlag()
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		// 1. Chợ Ta (Trái, cửa quay sang phải)
		if (MarketBaseEastScene != null)
		{
			_allyBaseNode = MarketBaseEastScene.Instantiate<Node2D>();
			_allyBaseNode.Name = "AllyMarketBase";
			_allyBaseNode.Position = AllyBasePos;
			_allyBaseNode.Scale = new Vector2(0.58f, 0.58f);
			parent.AddChild(_allyBaseNode);
			(_allyWorldHpBar, _allyWorldLvLabel) = AttachBaseOverheadWidget(_allyBaseNode, "Chợ Ta · Lv1", isAlly: true);
		}

		// 2. Chợ Địch (Phải, cửa quay sang trái — giữ nguyên màu gốc, phân biệt bằng tên & thanh máu Đỏ)
		if (MarketBaseWestScene != null)
		{
			_enemyBaseNode = MarketBaseWestScene.Instantiate<Node2D>();
			_enemyBaseNode.Name = "EnemyMarketBase";
			_enemyBaseNode.Position = EnemyBasePos;
			_enemyBaseNode.Scale = new Vector2(0.58f, 0.58f);
			parent.AddChild(_enemyBaseNode);
			(_enemyWorldHpBar, _enemyWorldLvLabel) = AttachBaseOverheadWidget(_enemyBaseNode, "Chợ Địch · Lv1", isAlly: false);
		}

		// 3. Cờ Sạp Trung Tâm ở giữa đường
		_midFlagVisual = new MidFlagVisual
		{
			Name = "MidCaptureFlag",
			Position = MidFlagPos
		};
		parent.AddChild(_midFlagVisual);
	}

	private static (ProgressBar bar, Label title) AttachBaseOverheadWidget(Node2D baseNode, string labelText, bool isAlly)
	{
		// Bù ngược scale 0.58 của base để thanh máu world-space luôn sắc nét chuẩn tỉ lệ
		float invScale = 1f / 0.58f;
		var holder = new Node2D
		{
			Name = "BaseOverheadUI",
			Position = new Vector2(0f, -490f),
			Scale = new Vector2(invScale, invScale),
			ZIndex = 12
		};
		baseNode.AddChild(holder);

		var lbl = new Label
		{
			Text = labelText,
			Position = new Vector2(-110f, -42f),
			Size = new Vector2(220f, 28f),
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

		return (bar, lbl);
	}

	private void SetupEconomyAndHud()
	{
		_economy = new BattleRadishEconomy { Name = "BattleRadishEconomy" };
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
		_hud.MinimapWorldRequested += pos => _camera?.PanTo(pos, 0.14f);
		_hud.PauseToggled += OnPauseToggled;
		_hud.RestartRequested += RestartMatch;
		_hud.ExitToLobbyRequested += ExitToLobby;
	}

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
			for (int i = 0; i < catalogChars.Length && _lineup.Count < 3; i++)
			{
				if (catalogChars[i].IsUnlocked || i == 0) _lineup.Add(catalogChars[i]);
			}
		}

		_hud?.BindCharacterLineup(_lineup);

		// Nạp 3 ô Vật phẩm mang vào trận (ưu tiên đúng danh sách người chơi chọn ở PreMatchPrepScreen; nếu rỗng thì nạp mặc định 3 món Figma)
		string[] chosenItems = _data?.ActiveMatchItemIds;
		string[] fallbackItems = { "item_boost_ccd", "item_boost_cct", "item_boost_spawn" };
		bool hasChosen = chosenItems != null && chosenItems.Length > 0;

		for (int i = 0; i < _equippedItems.Length; i++)
		{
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
		_matchDurationTotal = isCustom && _data.CustomMatchMinutes > 0 ? _data.CustomMatchMinutes * 60f : 300f;
		_matchTimeRemaining = _matchDurationTotal;
		_suddenDeathAnnounced = false;

		_allyMaxHp = 1500;
		_allyHp = _allyMaxHp;
		_enemyMaxHp = 1500;
		_enemyHp = _enemyMaxHp;

		_gardenLevel = 0;
		_marketLevel = 1;
		_craftLevel = 0;
		_enemyMarketLevel = 1;
		_flashSaleCooldown = 0f;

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
		_enemiesDefeatedCount = 0;
		_totalGoldEarned = 0;

		_economy?.ResetForNewMatch();
		SyncBaseWorldHpBars();
		SyncAllHudState();
		_hud?.ShowEventBanner("Bắt đầu phiên chợ! Hãy bảo vệ Chợ nhà!", new Color(1f, 0.94f, 0.56f, 1f), 2.5f);
	}

	private void UpdateTimersAndBuffs(float dt)
	{
		_matchTimeRemaining = Mathf.Max(0f, _matchTimeRemaining - dt);
		bool isSuddenDeath = _matchTimeRemaining <= 90f;
		if (isSuddenDeath && !_suddenDeathAnnounced)
		{
			_suddenDeathAnnounced = true;
			_hud?.ShowEventBanner("Giờ chợ tan! Tốc độ củ cải x2!", new Color(1f, 0.90f, 0.36f, 1f), 3.0f);
		}

		if (_matchTimeRemaining <= 0f)
		{
			bool allyWins = _allyHp >= _enemyHp;
			EndMatch(allyWins, allyWins ? "Hết giờ — Chợ Ta giữ vững máu cao hơn!" : "Hết giờ — Chợ Địch còn nhiều máu hơn!");
			return;
		}

		if (_flashSaleCooldown > 0f) _flashSaleCooldown = Mathf.Max(0f, _flashSaleCooldown - dt);
		if (_sharedItemCooldown > 0f) _sharedItemCooldown = Mathf.Max(0f, _sharedItemCooldown - dt);
		if (_buffRedBoostTimer > 0f) _buffRedBoostTimer = Mathf.Max(0f, _buffRedBoostTimer - dt);
		if (_buffWhiteBoostTimer > 0f) _buffWhiteBoostTimer = Mathf.Max(0f, _buffWhiteBoostTimer - dt);
		if (_buffSpawnCdTimer > 0f) _buffSpawnCdTimer = Mathf.Max(0f, _buffSpawnCdTimer - dt);
		if (_buffMoveSpeedTimer > 0f) _buffMoveSpeedTimer = Mathf.Max(0f, _buffMoveSpeedTimer - dt);
		if (_buffDamageTimer > 0f) _buffDamageTimer = Mathf.Max(0f, _buffDamageTimer - dt);
		if (_buffShieldTimer > 0f) _buffShieldTimer = Mathf.Max(0f, _buffShieldTimer - dt);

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
			if (IsInstanceValid(_allyUnits[i]) && !_allyUnits[i].IsDead && Mathf.Abs(_allyUnits[i].GlobalPosition.X - MidFlagPos.X) <= captureRadius)
				allyNear++;
		}
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			if (IsInstanceValid(_enemyUnits[i]) && !_enemyUnits[i].IsDead && Mathf.Abs(_enemyUnits[i].GlobalPosition.X - MidFlagPos.X) <= captureRadius)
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
		float suddenMult = _matchTimeRemaining <= 90f ? 2.0f : 1.0f;

		_economy.MaxRedRadish = 15 + _gardenLevel * 3;
		_economy.MaxWhiteRadish = 10 + _gardenLevel * 2;
		_economy.RedSpeedMultiplier = gardenMult * midMult * suddenMult * (_buffRedBoostTimer > 0f ? 1.60f : 1.0f);
		_economy.WhiteSpeedMultiplier = gardenMult * midMult * suddenMult * (_buffWhiteBoostTimer > 0f ? 1.60f : 1.0f);
		_economy.CooldownMultiplier = (1f - _craftLevel * 0.08f) * (_buffSpawnCdTimer > 0f ? 0.55f : 1.0f);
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
		if (_matchTimeRemaining <= 90f) baseInterval *= 0.72f;
		_enemySpawnTimer = baseInterval + (float)GD.RandRange(-0.5, 0.8);

		// Enemy tự lên cấp Chợ giữa trận cho hấp dẫn
		float elapsed = _matchDurationTotal - _matchTimeRemaining;
		if (elapsed > 140f) _enemyMarketLevel = 3;
		else if (elapsed > 65f) _enemyMarketLevel = 2;

		var defaults = PlayerDataManager.CreateDefaultCharacters();
		int roll = GD.RandRange(0, 99);
		int chosenIdx = roll < 52 ? 0 : (roll < 74 ? 1 : (roll < 90 ? 2 : 3));
		float aiStatMult = diff switch
		{
			BotDifficulty.Hard => 1.08f,
			BotDifficulty.Medium => 0.96f,
			_ => 0.85f
		};
		SpawnUnit(defaults[chosenIdx], isAlly: false, aiStatMult);
	}

	private void UpdateUnitsCombat(float dt)
	{
		PruneDeadUnits(_allyUnits);
		PruneDeadUnits(_enemyUnits);

		float allySpeedMult = _buffMoveSpeedTimer > 0f ? 1.25f : 1.0f;
		float allyDmgMult = (1f + _craftLevel * 0.12f) * (_buffDamageTimer > 0f ? 1.20f : 1.0f);
		float allyTakenMult = _buffShieldTimer > 0f ? 0.75f : 1.0f;

		for (int i = 0; i < _allyUnits.Count; i++)
		{
			var unit = _allyUnits[i];
			if (!IsInstanceValid(unit) || unit.IsDead) continue;

			BattleUnit target = FindNearestTarget(unit, _enemyUnits);
			unit.StepUnit(
				dt,
				allySpeedMult,
				allyDmgMult,
				target,
				EnemyBaseFrontX,
				(enemy, dmg) =>
				{
					int dealt = enemy.TakeDamage(dmg);
					if (unit.IsRanged) SpawnProjectileVisual(unit.GlobalPosition + new Vector2(20, -24), enemy.GlobalPosition + new Vector2(0, -24), new Color(1f, 0.86f, 0.36f, 1f));
					SpawnFloatingText($"-{dealt}", enemy.GlobalPosition + new Vector2(0, -108), new Color(1f, 0.90f, 0.42f, 1f));
					if (enemy.IsDead)
					{
						_enemiesDefeatedCount++;
						GrantMatchGold(enemy.KillGoldReward, enemy.GlobalPosition);
					}
				},
				dmg =>
				{
					if (unit.IsRanged) SpawnProjectileVisual(unit.GlobalPosition + new Vector2(20, -24), EnemyBasePos + new Vector2(-140, -30), new Color(1f, 0.86f, 0.36f, 1f));
					DamageEnemyBase(dmg);
				});
		}

		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var unit = _enemyUnits[i];
			if (!IsInstanceValid(unit) || unit.IsDead) continue;

			BattleUnit target = FindNearestTarget(unit, _allyUnits);
			unit.StepUnit(
				dt,
				1.0f,
				1.0f,
				target,
				AllyBaseFrontX,
				(ally, dmg) =>
				{
					int dealt = ally.TakeDamage(dmg, allyTakenMult);
					if (unit.IsRanged) SpawnProjectileVisual(unit.GlobalPosition + new Vector2(-20, -24), ally.GlobalPosition + new Vector2(0, -24), new Color(1f, 0.44f, 0.40f, 1f));
					SpawnFloatingText($"-{dealt}", ally.GlobalPosition + new Vector2(0, -108), new Color(1f, 0.48f, 0.44f, 1f));
				},
				dmg =>
				{
					if (unit.IsRanged) SpawnProjectileVisual(unit.GlobalPosition + new Vector2(-20, -24), AllyBasePos + new Vector2(140, -30), new Color(1f, 0.44f, 0.40f, 1f));
					DamageAllyBase(Mathf.RoundToInt(dmg * allyTakenMult));
				});
		}
	}

	private void UpdateBaseDefenseTurrets(float dt)
	{
		// Pháo tự vệ Chợ Ta (mạnh hơn khi Nâng Đời Chợ Lv1 -> Lv3)
		if (_allyTurretCd > 0f) _allyTurretCd -= dt;
		else
		{
			BattleUnit threat = FindClosestUnitToX(_enemyUnits, AllyBaseFrontX, BaseDefenseRange);
			if (threat != null)
			{
				_allyTurretCd = Mathf.Max(0.75f, 1.45f - (_marketLevel - 1) * 0.25f);
				int dmg = 26 + (_marketLevel - 1) * 18;
				SpawnProjectileVisual(AllyBasePos + new Vector2(90, -120), threat.GlobalPosition + new Vector2(0, -24), new Color(0.45f, 0.90f, 1f, 1f));
				int dealt = threat.TakeDamage(dmg);
				SpawnFloatingText($"Chợ -{dealt}", threat.GlobalPosition + new Vector2(0, -125), new Color(0.55f, 0.92f, 1f, 1f));
				if (threat.IsDead)
				{
					_enemiesDefeatedCount++;
					GrantMatchGold(threat.KillGoldReward, threat.GlobalPosition);
				}
			}
		}

		// Pháo tự vệ Chợ Địch
		if (_enemyTurretCd > 0f) _enemyTurretCd -= dt;
		else
		{
			BattleUnit threat = FindClosestUnitToX(_allyUnits, EnemyBaseFrontX, BaseDefenseRange);
			if (threat != null)
			{
				_enemyTurretCd = Mathf.Max(0.85f, 1.55f - (_enemyMarketLevel - 1) * 0.20f);
				int dmg = 22 + (_enemyMarketLevel - 1) * 14;
				SpawnProjectileVisual(EnemyBasePos + new Vector2(-90, -120), threat.GlobalPosition + new Vector2(0, -24), new Color(1f, 0.42f, 0.36f, 1f));
				int dealt = threat.TakeDamage(dmg, _buffShieldTimer > 0f ? 0.75f : 1.0f);
				SpawnFloatingText($"-{dealt}", threat.GlobalPosition + new Vector2(0, -125), new Color(1f, 0.45f, 0.40f, 1f));
			}
		}
	}

	private void OnCharacterSlotPressed(int slotIndex)
	{
		if (_isPaused || _matchEnded || _economy == null) return;
		if (slotIndex < 0 || slotIndex >= _lineup.Count) return;

		var profile = _lineup[slotIndex];
		if (profile == null) return;

		PruneDeadUnits(_allyUnits);
		if (_allyUnits.Count >= MaxUnitsPerTeam)
		{
			_hud?.ShowEventBanner($"Đã đạt giới hạn {MaxUnitsPerTeam} tiểu thương trên sân!", new Color(1f, 0.76f, 0.42f, 1f), 1.6f);
			return;
		}

		if (!_economy.TryDeployCharacter(profile)) return;

		_unitsDeployedCount++;
		float hpAndDmgMult = 1f + _craftLevel * 0.12f;
		SpawnUnit(profile, isAlly: true, hpAndDmgMult);
	}

	private void SpawnUnit(CharacterProfile profile, bool isAlly, float statMult)
	{
		Node parent = (Node)_entitiesHost ?? GetParent();
		if (parent == null) return;

		int laneIdx = isAlly ? (_allyLaneCursor++ % LaneYOffsets.Length) : (_enemyLaneCursor++ % LaneYOffsets.Length);
		float laneY = AllyBasePos.Y + LaneYOffsets[laneIdx];

		var unit = new BattleUnit
		{
			Position = new Vector2(isAlly ? AllySpawnX : EnemySpawnX, laneY)
		};
		unit.Initialize(profile, isAlly, laneY, statMult);
		parent.AddChild(unit);

		if (isAlly) _allyUnits.Add(unit);
		else _enemyUnits.Add(unit);
	}

	private void OnItemSlotPressed(int slotIndex)
	{
		if (_isPaused || _matchEnded) return;
		if (slotIndex < 0 || slotIndex >= _equippedItems.Length) return;
		if (_sharedItemCooldown > 0.05f) return;

		var slot = _equippedItems[slotIndex];
		if (slot == null || string.IsNullOrEmpty(slot.ItemId) || slot.UsesLeft <= 0) return;

		int qty = GetEffectiveItemInventoryQty(slot.ItemId);
		if (qty <= 0) return;

		// Nếu có PlayerDataManager thật và vật phẩm là tiêu hao, trừ 1 trong túi
		if (_data != null && slot.Meta != null && slot.Meta.IsConsumable && _data.GetItemQuantity(slot.ItemId) > 0)
		{
			_data.TryConsumeItem(slot.ItemId, 1);
		}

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
	}

	private void OnUpgradePressed(string upgradeId)
	{
		if (_isPaused || _matchEnded || _economy == null) return;

		switch (upgradeId)
		{
			case "garden":
				if (_gardenLevel >= GardenCosts.Length) return;
				if (!_economy.TrySpendMatchGold(GardenCosts[_gardenLevel])) return;
				_gardenLevel++;
				UpdateEconomyModifiers();
				_hud?.ShowEventBanner($"Vườn Củ Cải Lv.{_gardenLevel} · Tăng tốc sinh & sức chứa", new Color(0.68f, 1f, 0.64f, 1f), 2.2f);
				break;

			case "market":
				int idx = _marketLevel - 1;
				if (idx < 0 || idx >= MarketCosts.Length) return;
				if (!_economy.TrySpendMatchGold(MarketCosts[idx])) return;
				_marketLevel++;
				_allyMaxHp += 600;
				_allyHp = Mathf.Min(_allyMaxHp, _allyHp + 600);
				if (_allyBaseNode != null)
				{
					// Phóng nhẹ & nâng cấp sắc sáng Chợ Ta khi lên Đời Chợ
					var tw = _allyBaseNode.CreateTween();
					tw.TweenProperty(_allyBaseNode, "scale", new Vector2(0.64f, 0.64f), 0.14f);
					tw.TweenProperty(_allyBaseNode, "scale", new Vector2(0.58f + (_marketLevel - 1) * 0.03f, 0.58f + (_marketLevel - 1) * 0.03f), 0.18f);
				}
				SyncBaseWorldHpBars();
				_hud?.ShowEventBanner($"Nâng Đời Chợ Lv.{_marketLevel} · +600 Máu & tăng phòng thủ", new Color(0.64f, 0.94f, 1f, 1f), 2.4f);
				break;

			case "craft":
				if (_craftLevel >= CraftCosts.Length) return;
				if (!_economy.TrySpendMatchGold(CraftCosts[_craftLevel])) return;
				_craftLevel++;
				UpdateEconomyModifiers();
				_hud?.ShowEventBanner($"Tay Nghề Quân Lv.{_craftLevel} · +12% Công/Máu & giảm hồi", new Color(1f, 0.90f, 0.52f, 1f), 2.2f);
				break;

			case "sale":
				if (_flashSaleCooldown > 0.05f) return;
				if (!_economy.TrySpendMatchGold(FlashSaleSkillCost)) return;
				_flashSaleCooldown = FlashSaleCooldownTotal;
				TriggerFlashSalePushSkill();
				break;
		}

		SyncAllHudState();
	}

	private void TriggerFlashSalePushSkill()
	{
		// Đẩy lùi toàn bộ quân địch đứng gần Chợ Ta / giữa đường + gây sát thương mạnh để lật kèo
		int hitCount = 0;
		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			var e = _enemyUnits[i];
			if (!IsInstanceValid(e) || e.IsDead) continue;
			if (e.GlobalPosition.X <= MidFlagPos.X + 420f)
			{
				e.ApplyKnockback(320f, AllyBaseFrontX + 80f, EnemySpawnX);
				int dealt = e.TakeDamage(95 + (_marketLevel - 1) * 35);
				SpawnFloatingText($"Đại Hạ Giá -{dealt}", e.GlobalPosition + new Vector2(0, -125), new Color(1f, 0.88f, 0.34f, 1f));
				if (e.IsDead)
				{
					_enemiesDefeatedCount++;
					GrantMatchGold(e.KillGoldReward, e.GlobalPosition);
				}
				hitCount++;
			}
		}
		_hud?.ShowEventBanner(
			hitCount > 0 ? $"Giờ Đại Hạ Giá! Đẩy lùi {hitCount} địch đang ép Chợ" : "Giờ Đại Hạ Giá! Quét sạch cổng Chợ",
			new Color(1f, 0.88f, 0.44f, 1f), 2.3f);
	}

	private void DamageAllyBase(int dmg)
	{
		if (_matchEnded) return;
		_allyHp = Mathf.Max(0, _allyHp - Mathf.Max(1, dmg));
		SyncBaseWorldHpBars();
		SpawnFloatingText($"-{dmg}", AllyBasePos + new Vector2(110, -140), new Color(1f, 0.36f, 0.32f, 1f));
		if (_allyHp <= 0)
		{
			EndMatch(victory: false, "Chợ Nhà đã sập trước sức ép của đối thủ!");
		}
	}

	private void DamageEnemyBase(int dmg)
	{
		if (_matchEnded) return;
		_enemyHp = Mathf.Max(0, _enemyHp - Mathf.Max(1, dmg));
		SyncBaseWorldHpBars();
		SpawnFloatingText($"-{dmg}", EnemyBasePos + new Vector2(-110, -140), new Color(1f, 0.90f, 0.34f, 1f));
		if (_enemyHp <= 0)
		{
			EndMatch(victory: true, "Bạn đã phá sập Chợ Địch và làm chủ phiên chợ!");
		}
	}

	private void EndMatch(bool victory, string subtitle)
	{
		if (_matchEnded) return;
		_matchEnded = true;
		if (_economy != null) _economy.IsPaused = true;

		int elapsedSec = Mathf.RoundToInt(_matchDurationTotal - _matchTimeRemaining);
		string stats = $"Thời gian: {elapsedSec / 60:00}:{elapsedSec % 60:00}  ·  Tiểu thương gọi: {_unitsDeployedCount}\n" +
		               $"Địch đã hạ: {_enemiesDefeatedCount}  ·  Tiền Lẻ tích lũy: {_totalGoldEarned:N0}";
		_hud?.ShowMatchResult(victory, subtitle, stats);
	}

	private void GrantMatchGold(int amount, Vector2 worldDropPos)
	{
		if (amount <= 0 || _economy == null) return;
		_totalGoldEarned += amount;
		_economy.AddKillGold(amount);
		_hud?.SpawnFlyingBillFromWorld(worldDropPos, amount, showRewardPopup: true);
	}

	private void OnRadishesChanged(int red, int white, float redProg, float whiteProg)
	{
		if (_hud == null || _economy == null) return;
		_hud.UpdateRadishState(
			red, _economy.MaxRedRadish, redProg, _economy.RedRemainingSeconds, _economy.UnlimitedRedRadish, _economy.RedSpeedMultiplier > 1.05f,
			white, _economy.MaxWhiteRadish, whiteProg, _economy.WhiteRemainingSeconds, _economy.UnlimitedWhiteRadish, _economy.WhiteSpeedMultiplier > 1.05f);
	}

	private void OnPauseToggled(bool paused)
	{
		_isPaused = paused;
		if (_economy != null) _economy.IsPaused = paused || _matchEnded;
	}

	private void RestartMatch()
	{
		StartNewMatchState();
		SnapCameraToAllyBase();
	}

	private void ExitToLobby()
	{
		_isPaused = false;
		GetTree().ChangeSceneToFile("res://scenes/ui/lobby_screen.tscn");
	}

	private void SyncBaseWorldHpBars()
	{
		if (_allyWorldHpBar != null) { _allyWorldHpBar.MaxValue = _allyMaxHp; _allyWorldHpBar.Value = _allyHp; }
		if (_allyWorldLvLabel != null) _allyWorldLvLabel.Text = $"Chợ Ta · Lv{_marketLevel}";
		if (_enemyWorldHpBar != null) { _enemyWorldHpBar.MaxValue = _enemyMaxHp; _enemyWorldHpBar.Value = _enemyHp; }
		if (_enemyWorldLvLabel != null) _enemyWorldLvLabel.Text = $"Chợ Địch · Lv{_enemyMarketLevel}";
	}

	private void SyncAllHudState()
	{
		if (_hud == null || _economy == null) return;

		_hud.UpdateMatchHeader(
			_allyHp, _allyMaxHp, _marketLevel,
			_enemyHp, _enemyMaxHp, _enemyMarketLevel,
			_matchTimeRemaining, _matchTimeRemaining <= 90f, _midFlagOwner);

		OnRadishesChanged(_economy.RedRadish, _economy.WhiteRadish, _economy.RedProgress, _economy.WhiteProgress);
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
		int mIdx = _marketLevel - 1;
		int mCost = mIdx < MarketCosts.Length ? MarketCosts[mIdx] : 0;
		int cCost = _craftLevel < CraftCosts.Length ? CraftCosts[_craftLevel] : 0;

		var views = new List<BattleUpgradeView>
		{
			new()
			{
				Id = "garden", Title = "Vườn Củ Cải",
				EffectText = "+16% tốc sinh & trần chứa",
				IconPath = "res://assets/sprites/icons/battle/icon_upgrade_garden.png",
				Level = _gardenLevel, MaxLevel = GardenCosts.Length,
				GoldCost = gCost, CanAfford = gold >= gCost
			},
			new()
			{
				Id = "market", Title = "Nâng Đời Chợ",
				EffectText = "+600 Máu & Pháo tự vệ",
				IconPath = "res://assets/sprites/icons/battle/icon_upgrade_market.png",
				Level = _marketLevel, MaxLevel = 3,
				GoldCost = mCost, CanAfford = gold >= mCost
			},
			new()
			{
				Id = "craft", Title = "Tay Nghề Quân",
				EffectText = "+12% Công/Máu, -8% hồi",
				IconPath = "res://assets/sprites/icons/battle/icon_upgrade_craft.png",
				Level = _craftLevel, MaxLevel = CraftCosts.Length,
				GoldCost = cCost, CanAfford = gold >= cCost
			},
			new()
			{
				Id = "sale", Title = "Đại Hạ Giá!",
				EffectText = "Đẩy lùi & đánh địch gần Chợ",
				IconPath = "res://assets/sprites/icons/battle/icon_upgrade_sale.png",
				IsActiveSkill = true, GoldCost = FlashSaleSkillCost,
				CooldownRemaining = _flashSaleCooldown,
				CanAfford = gold >= FlashSaleSkillCost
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
			if (IsInstanceValid(_enemyUnits[i]) && !_enemyUnits[i].IsDead) _enemyPosScratch.Add(_enemyUnits[i].GlobalPosition);
		}

		Vector2 viewSize = GetViewport().GetVisibleRect().Size / _camera.Zoom;
		Rect2 camRect = new Rect2(_camera.GlobalPosition - viewSize * 0.5f, viewSize);
		_hud.Minimap.UpdateLiveSnapshot(camRect, _allyPosScratch, _enemyPosScratch, _midFlagOwner);
	}

	private int GetEffectiveItemInventoryQty(string itemId)
	{
		if (_data == null) return 3;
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

	private static BattleUnit FindNearestTarget(BattleUnit attacker, List<BattleUnit> enemies)
	{
		BattleUnit best = null;
		float bestDist = float.MaxValue;
		for (int i = 0; i < enemies.Count; i++)
		{
			var e = enemies[i];
			if (!IsInstanceValid(e) || e.IsDead) continue;
			float dx = Mathf.Abs(e.GlobalPosition.X - attacker.GlobalPosition.X);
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
			if (!IsInstanceValid(u) || u.IsDead) continue;
			float dx = Mathf.Abs(u.GlobalPosition.X - refX);
			if (dx <= bestDist)
			{
				bestDist = dx;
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
					Hframes = FrameCount,
					Vframes = 1,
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
					Hframes = FrameCount,
					Vframes = 1,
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
