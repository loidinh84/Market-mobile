using System;
using Godot;
using MarketMobile.Core;

namespace MarketMobile.Gameplay;

/// <summary>
/// Thực thể tiểu thương di chuyển & giao tranh trên đường chợ trong trận đấu.
/// Hiệu ứng trạng thái trực quan chuyên sâu:
/// - Làm chậm & Đóng băng: hơi lạnh phủ chân + shader đóng băng tinh thể dâng từ chân lên đầu + cụm gai băng nhọn mọc quanh chân (không dùng khối vuông).
/// - Icon trạng thái trực quan (bông tuyết, mũi tên suy yếu tím, tăng tốc xanh, sao khách sộp) thay thế hoàn toàn các chấm màu.
/// </summary>
public partial class BattleUnit : Node2D
{
	private static readonly PackedScene Mrs7Scene = GD.Load<PackedScene>("res://prefabs/characters/mrs_7.tscn");
	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/Nunito-ExtraBold.ttf");
	private static readonly Shader UnitStatusShader = GD.Load<Shader>("res://assets/shaders/unit_status_fx.gdshader");
	private static readonly Shader IceShellRevealShader = GD.Load<Shader>("res://assets/shaders/ice_shell_reveal.gdshader");
	private static readonly Texture2D TexIceCrystalShell = GD.Load<Texture2D>("res://assets/sprites/vfx/vfx_ice_crystal_shell.png");
	private static readonly Texture2D TexIconChill = GD.Load<Texture2D>("res://assets/sprites/icons/status/icon_status_chill.png");
	private static readonly Texture2D TexIconWeaken = GD.Load<Texture2D>("res://assets/sprites/icons/status/icon_status_weaken.png");
	private static readonly Texture2D TexIconHaste = GD.Load<Texture2D>("res://assets/sprites/icons/status/icon_status_haste.png");
	private static readonly Texture2D TexIconVip = GD.Load<Texture2D>("res://assets/sprites/icons/status/icon_status_vip.png");
	private static readonly Texture2D TexIconStealth = GD.Load<Texture2D>("res://assets/sprites/icons/status/icon_status_stealth.png");
	private static readonly Texture2D TexIconLoot = GD.Load<Texture2D>("res://assets/sprites/icons/status/icon_status_loot.png");

	public enum LooterPhase
	{
		None = 0,
		HidingInBush = 1,
		SneakingOut = 2,
		StealingAtMarket = 3,
		EscapingHome = 4,
		CompletedAtHome = 5
	}

	public bool IsAlly { get; private set; }
	public int OwnerSlot { get; set; } = -1;
	public int TeamId { get; set; } = 1;
	public int LaneIndex { get; set; } = 0;
	public BattleUnit FocusEnemyTarget { get; set; }
	public Vector2? ManualRallyPoint { get; set; }
	public int? PendingRebindLane { get; set; }
	public bool ManualFocusBypassEnRoute { get; set; }
	/// <summary>
	/// Thời gian bứt thoát giao tranh (kiểu Rise of Kingdoms) sau lệnh kéo/chạm tay để quân rời khỏi đám đông đang đánh nhau.
	/// </summary>
	public float ManualDisengageTimer { get; set; } = 0f;
	public BattleUnit CurrentCombatTarget { get; set; }
	public BattleUnit LastAttackerUnit { get; private set; }
	private float _lastAttackerTimer = 0f;

	public void NotifyAttackedBy(BattleUnit attacker)
	{
		if (attacker == null || !IsInstanceValid(attacker) || attacker.IsDead || attacker.IsAlly == IsAlly) return;
		LastAttackerUnit = attacker;
		_lastAttackerTimer = 3.0f;
	}

	public BattleUnit GetActiveRetaliationTarget()
	{
		if (_lastAttackerTimer <= 0f || LastAttackerUnit == null || !IsInstanceValid(LastAttackerUnit) || LastAttackerUnit.IsDead)
		{
			LastAttackerUnit = null;
			return null;
		}
		return LastAttackerUnit;
	}

	public void ClearManualOrder()
	{
		FocusEnemyTarget = null;
		ManualRallyPoint = null;
		PendingRebindLane = null;
		ManualFocusBypassEnRoute = false;
		ManualDisengageTimer = 0f;
	}

	/// <summary>
	/// Tọa độ neo trên trục làn hiện tại để đo khoảng cách lệch làn (RTS Corridor Leash).
	/// </summary>
	public Vector2 GetLaneAnchorPoint()
	{
		if (FollowsLaneCurve && _laneCurve != null && _laneLength > 0.01f)
		{
			float closestOff = _laneCurve.GetClosestOffset(FootGlobalPosition);
			return _laneCurve.SampleBaked(closestOff);
		}
		return new Vector2(FootGlobalPosition.X, _laneY);
	}

	/// <summary>
	/// Vector hướng tiến chuẩn theo làn (phân biệt kẻ địch chắn trực diện phía trước với kẻ địch đi ngang / sau lưng).
	/// </summary>
	public Vector2 GetLaneForwardDirection()
	{
		if (FollowsLaneCurve && _laneCurve != null && _laneLength > 0.01f)
		{
			float offset = (_reverseDirection ? 1f - PathProgress : PathProgress) * _laneLength;
			float step = Mathf.Min(18f, _laneLength * 0.03f);
			float prevOff = Mathf.Clamp(offset - step, 0f, _laneLength);
			float nextOff = Mathf.Clamp(offset + step, 0f, _laneLength);
			Vector2 tangent = _laneCurve.SampleBaked(nextOff) - _laneCurve.SampleBaked(prevOff);
			if (_reverseDirection) tangent = -tangent;
			if (tangent.LengthSquared() > 0.001f) return tangent.Normalized();
		}
		if (_currentMoveDir.LengthSquared() > 0.001f) return _currentMoveDir.Normalized();
		return new Vector2(IsAlly ? 1f : -1f, 0f);
	}
	public float PathProgress { get; private set; } = 0f;
	public bool UseDualLaneCurve { get; private set; } = false;
	public Vector2 CurveTargetPos { get; private set; } = Vector2.Zero;
	public bool IsLocalPlayerOwned { get; set; } = true;
	public int NetUnitId { get; set; } = 0;
	public int PendingClientSpawnId { get; set; } = 0;
	public float PredictedSpawnTimeSec { get; set; } = 0f;
	public bool KillRewardGranted { get; set; } = false;
	public bool IsAttackingState => _isAttacking;
	public int CharacterId { get; private set; }
	public string DisplayName { get; private set; }
	public int UnitLevel { get; private set; } = 1;
	public bool IsRanged { get; private set; }
	public bool IsCryoController { get; private set; }
	public bool IsAssassin { get; private set; }
	public bool IsTank { get; private set; }
	public bool IsLooter { get; private set; }
	public LooterPhase CurrentLooterPhase { get; private set; } = LooterPhase.None;
	public int CarriedLootCash { get; private set; } = 0;
	public bool IsStealthed => IsLooter && !IsDead && (CurrentLooterPhase == LooterPhase.HidingInBush || CurrentLooterPhase == LooterPhase.SneakingOut);
	public bool IsInBushDisguise => IsLooter && !IsDead && (CurrentLooterPhase == LooterPhase.SneakingOut || (CurrentLooterPhase == LooterPhase.HidingInBush && _bushHideTimer >= LooterUnitConfig.BushHideDurationSeconds * 0.56f));
	public bool IsTargetableByMarketDefense => !IsDead && (!IsLooter || (!IsStealthed && _defenderDetectDelay <= 0.01f && CurrentLooterPhase != LooterPhase.CompletedAtHome));
	public bool IsDead { get; private set; }
	public int MaxHp { get; private set; }
	public int CurrentHp { get; private set; }
	public int BaseDamage { get; private set; }
	public int Defense { get; private set; }
	public float MoveSpeed { get; private set; }
	public float AttackRange { get; private set; }
	public float AttackInterval { get; private set; }
	public int KillGoldReward { get; private set; }

	public bool IsFrozen => _freezeTimer > 0.01f;
	public bool IsSlowed => _slowTimer > 0.01f;
	public bool IsWeakened => _weakenTimer > 0.01f;
	public bool IsInKillRush => _killRushTimer > 0.01f;
	public bool IsTrayGuardActive => _trayGuardTimer > 0.01f;
	public bool HasBonusCashMark => _bonusCashTimer > 0.01f;
	public float FreezeDurationAccumulated { get; private set; }

	private Node2D _rig;
	private Node2D _visualNode;
	private AnimatedSprite2D _sprite;
	private ShaderMaterial _statusMat;
	private ProgressBar _hpBar;
	private Label _nameLabel;
	private HBoxContainer _statusIconRow;
	private TextureRect _chillBadgeIcon;
	private Label _chillStackLabel;
	private TextureRect _weakenBadgeIcon;
	private TextureRect _hasteBadgeIcon;
	private TextureRect _vipBadgeIcon;
	private TextureRect _stealthBadgeIcon;
	private TextureRect _lootBadgeIcon;
	private Sprite2D _iceShellSprite;
	private ShaderMaterial _iceShellMat;
	private UnitStatusOverlay _statusOverlay;

	private float _attackCooldown = 0f;
	private float _hitFlashTimer = 0f;
	private float _laneY;
	private UnitFootShadow _footShadow;
	private Curve2D _laneCurve;
	private float _laneLength;
	private float _lateralOffsetY;
	private float _curveFootOffsetY;
	private bool _reverseDirection;
	private bool FollowsLaneCurve => UseDualLaneCurve && !IsLooter;
	public Vector2 FootGlobalPosition => GlobalPosition + new Vector2(0f, _curveFootOffsetY > 0.01f ? _curveFootOffsetY : 92f);
	public float CrowdSepOffsetY => _crowdSepOffset.Y;
	private Vector2 _crowdSepOffset = Vector2.Zero;
	private float _centerRoadY = 1152f;
	private bool _isAttacking;

	// Trạng thái riêng cho vai trò Cướp Bóc / Đánh Vòng (Tý Chuột — móc bụi cỏ trốn đi rón rén, cướp đúng 1 chuyến!)
	private float _flankSide = -1f; // -1 = cánh cỏ rộng phía trên, +1 = cánh cỏ rộng phía dưới
	private Vector2[] _cachedLooterRoute;
	private Vector2 _cachedLooterHome;
	private Vector2 _cachedLooterEnemy;
	private Vector2? _cachedLooterBank;
	private bool _cachedLooterTopFlank;
	private bool _cachedLooterCrossMap;
	private int _looterWaypointIdx = 1;
	private float _bushHideTimer = 0f;
	private float _stealTimer = 0f;
	private bool _hasTriggeredSteal = false;
	private float _defenderDetectDelay = 0f;
	private float _currentFacingSign = 1f;
	private Vector2 _currentMoveDir = Vector2.Right;
	private float _walkDirLockTimer = 0f;
	private int _walkDirMode = 0; // 0 = Horizontal ("walk"), 1 = Up ("walk_up"), 2 = Down ("walk_down")
	private int _attackDirMode = 0; // 0 = Horizontal ("attack"), 1 = Up ("attack_up"), 2 = Down ("attack_down")
	private Tween _turnFlipTween;
	private Tween _verticalLungeTween;
	private Tween _hitRecoilTween;
	private Vector2 _spriteBaseScale = new(0.2f, 0.2f);
	private bool _compactOverheadUi = false;
	private float _hpBarBaseY = -112f;
	private float _nameLabelBaseY = -138f;
	private float _statusRowBaseY = -166f;
	private float _overheadCrouchOffsetY = 0f;

	// Bộ đếm hiệu ứng trạng thái
	private float _slowTimer = 0f;
	private float _slowPct = 0f;
	private int _chillStacks = 0;
	private float _chillDecayTimer = 0f;
	private float _freezeTimer = 0f;
	private float _freezeImmunityTimer = 0f;
	private float _freezeVisualProgress = 0f; // 0..1: đóng băng bò từ chân lên đầu

	private float _weakenTimer = 0f;
	private float _weakenPct = 0f;
	private float _dotTimer = 0f;
	private float _dotTickAccum = 0f;
	private float _dotDamagePerSec = 0f;

	private float _hasteTimer = 0f;
	private float _hastePct = 0f;

	private float _killRushTimer = 0f;
	private float _killRushMoveBonusPct = 0f;
	private float _killRushAtkBonusPct = 0f;

	private bool _hasTriggeredTrayGuard = false;
	private bool _trayGuardJustTriggered = false;
	private float _trayGuardTimer = 0f;
	private int _tankHitCounter = 0;

	private float _bonusCashTimer = 0f;
	private float _bonusCashPct = 0f;

	public override void _EnterTree()
	{
		MapPropOccluder.RegisterCharacter(this);
		SyncDepthZ();
	}

	public override void _ExitTree()
	{
		MapPropOccluder.UnregisterCharacter(this);
	}

	public override void _Process(double delta)
	{
		SyncDepthZ();
		Sync2DSprintLean((float)delta);
	}

	private void Sync2DSprintLean(float dt)
	{
		if (_visualNode == null || !IsInstanceValid(_visualNode)) return;
		if (_verticalLungeTween != null && _verticalLungeTween.IsValid() && _verticalLungeTween.IsRunning()) return;
		bool sprintingHorizontal = !IsDead && !IsFrozen && !_isAttacking && _walkDirMode == 0
			&& (IsInKillRush || (IsLooter && CurrentLooterPhase == LooterPhase.EscapingHome));
		float targetRot = sprintingHorizontal ? _currentFacingSign * 0.055f : 0f;
		_visualNode.Rotation = Mathf.Lerp(_visualNode.Rotation, targetRot, Mathf.Clamp(dt * 10f, 0f, 1f));
	}

	public void SyncDepthZ()
	{
		ZAsRelative = false;
		ZIndex = MapPropOccluder.ComputeDepthZ(FootGlobalPosition.Y + _crowdSepOffset.Y);
	}

	public void Initialize(CharacterProfile profile, bool isAlly, float laneY, float statMultiplier = 1.0f, int unitLevel = 1, float flankSide = -1f, float centerRoadY = 1152f)
	{
		IsAlly = isAlly;
		CharacterId = profile?.Id ?? 0;
		DisplayName = profile?.Name ?? "Bà Bảy";
		UnitLevel = Mathf.Max(1, unitLevel);
		_laneY = laneY;
		_centerRoadY = centerRoadY;
		_flankSide = flankSide >= 0f ? 1f : -1f;

		string role = profile?.Role ?? "Cận chiến";
		IsCryoController = role.Contains("Khống chế", StringComparison.OrdinalIgnoreCase) || CharacterId == 5;
		IsAssassin = role.Contains("Sát thủ", StringComparison.OrdinalIgnoreCase) || CharacterId == 3;
		IsRanged = role.Contains("Xạ thủ", StringComparison.OrdinalIgnoreCase) || IsCryoController;
		IsLooter = role.Contains("Cướp bóc", StringComparison.OrdinalIgnoreCase) || CharacterId == 4;
		IsTank = role.Contains("Đỡ đòn", StringComparison.OrdinalIgnoreCase) || CharacterId == 1;

		_hasTriggeredTrayGuard = false;
		_trayGuardJustTriggered = false;
		_trayGuardTimer = 0f;
		_tankHitCounter = 0;

		MaxHp = Mathf.Max(60, Mathf.RoundToInt((profile?.Health ?? 250) * statMultiplier));
		CurrentHp = MaxHp;
		BaseDamage = Mathf.Max(8, Mathf.RoundToInt((profile?.Damage ?? 15) * statMultiplier));
		Defense = profile?.Defense ?? 15;

		MoveSpeed = IsLooter ? LooterUnitConfig.SneakMoveSpeed : (IsCryoController ? CryoUnitConfig.MoveSpeed : (IsAssassin ? AssassinUnitConfig.BaseMoveSpeed : (IsTank ? TankUnitConfig.MoveSpeed : (IsRanged ? 142f : 156f))));
		AttackRange = IsCryoController ? CryoUnitConfig.AttackRange : (IsAssassin ? AssassinUnitConfig.AttackRange : (IsRanged ? 285f : (IsTank ? TankUnitConfig.AttackRange : 104f)));
		AttackInterval = IsCryoController ? CryoUnitConfig.AttackInterval : (IsAssassin ? AssassinUnitConfig.AttackInterval : (IsTank ? TankUnitConfig.AttackInterval : (IsRanged ? 1.05f : 0.92f)));
		KillGoldReward = IsLooter ? 22 : (IsCryoController ? CryoUnitConfig.KillGoldReward : (IsAssassin ? AssassinUnitConfig.KillGoldReward : (IsTank ? TankUnitConfig.KillGoldReward : (IsRanged ? 22 : 16))));

		_currentFacingSign = isAlly ? 1f : -1f;

		if (IsLooter)
		{
			CurrentLooterPhase = LooterPhase.HidingInBush;
			_looterWaypointIdx = 1;
			_bushHideTimer = 0f;
			CarriedLootCash = 0;
			_stealTimer = 0f;
			_hasTriggeredSteal = false;
			_defenderDetectDelay = 0f;
		}

		// Giữ đồng nhất chiều cao hiển thị của tiểu thương (Mrs. 7 = ~190px) để các nhân vật không bị lệch kích thước trong trận
		const float scaleFactor = 1.0f;

		if (Mrs7Scene != null)
		{
			_rig = Mrs7Scene.Instantiate<Node2D>();
			_rig.Scale = new Vector2(scaleFactor, scaleFactor);
			AddChild(_rig);

			_visualNode = _rig.GetNodeOrNull<Node2D>("Visual");
			if (_visualNode != null)
			{
				_visualNode.Scale = new Vector2(isAlly ? 1f : -1f, 1f);
			}

			_sprite = _rig.GetNodeOrNull<AnimatedSprite2D>("Visual/AnimatedSprite2D");
			if (_sprite != null)
			{
				CharacterVisualCatalog.ApplyToBattleSprite(_sprite, CharacterId);
				_spriteBaseScale = _sprite.Scale;
				_sprite.Modulate = Colors.White;
				_sprite.Material = null;
				if (IsLooter && _sprite.SpriteFrames != null && _sprite.SpriteFrames.HasAnimation("bush_hide"))
				{
					_sprite.Play("bush_hide");
				}
				else
				{
					_sprite.Play("walk");
				}
			}

			_hpBar = _rig.GetNodeOrNull<ProgressBar>("HealthBar");
			if (_hpBar != null)
			{
				StyleHealthBar(_hpBar, isAlly);
				_hpBar.MaxValue = MaxHp;
				_hpBar.Value = CurrentHp;
				_hpBar.ZIndex = 2900;
				_hpBar.ZAsRelative = false;
				_hpBarBaseY = _hpBar.Position.Y;
			}

			_nameLabel = CreateTeamNameLabel(FormatNameWithLevel(DisplayName, UnitLevel), isAlly);
			_nameLabel.ZIndex = 2900;
			_nameLabel.ZAsRelative = false;
			_nameLabelBaseY = _nameLabel.Position.Y;
			_rig.AddChild(_nameLabel);

			BuildOverheadStatusIcons(_rig);
			if (_statusIconRow != null) _statusRowBaseY = _statusIconRow.Position.Y;

			// Vỏ tinh thể băng vẽ tay đặt đúng mặt đất dưới đế giày Mrs. 7 (localY = +96.4 -> +104) và bọc trọn tới quá đỉnh đầu (-104)
			if (TexIceCrystalShell != null)
			{
				_iceShellSprite = new Sprite2D
				{
					Name = "IceCrystalShell",
					Texture = TexIceCrystalShell,
					Centered = true,
					Offset = new Vector2(0f, -241f), // Đáy tuyết của texture (Y=497/512) trùng khớp chính xác Position.Y
					Position = new Vector2(0f, 104f),
					Scale = new Vector2(0.43f, 0.43f), // 484px * 0.43 = 208px bao phủ trọn nhân vật 190px từ chân lên đầu
					Visible = false,
					ZIndex = 1
				};
				_rig.AddChild(_iceShellSprite);
			}

			// Bóng tiếp đất mềm nằm phía sau đế giày (ZIndex = -1) giúp nhân vật bám mặt đường tự nhiên
			_footShadow = new UnitFootShadow { Name = "FootShadow", ZIndex = -1, Unit = this };
			_rig.AddChild(_footShadow);

			_statusOverlay = new UnitStatusOverlay { Name = "StatusOverlay", ZIndex = 1 };
			_rig.AddChild(_statusOverlay);
		}
		ApplyOverheadDisplayPreference(PlayerDataManager.Instance?.CompactUnitOverheadUi ?? false);
		SyncDepthZ();
	}

	public void ApplyOverheadDisplayPreference(bool compactMode)
	{
		_compactOverheadUi = compactMode;
		if (_nameLabel != null)
		{
			_nameLabel.Visible = !compactMode;
		}
		SyncCompactHpBarVisibility();
	}

	private void SyncCompactHpBarVisibility()
	{
		if (_hpBar == null) return;
		_hpBar.Visible = !_compactOverheadUi || (CurrentHp < MaxHp && !IsDead);
	}

	private void BuildOverheadStatusIcons(Node2D rig)
	{
		_statusIconRow = new HBoxContainer
		{
			Name = "StatusIconsRow",
			Position = new Vector2(-64f, -166f),
			Size = new Vector2(128f, 24f),
			Alignment = BoxContainer.AlignmentMode.Center,
			ZIndex = 2900,
			ZAsRelative = false,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_statusIconRow.AddThemeConstantOverride("separation", 4);
		rig.AddChild(_statusIconRow);

		// Badge Bông tuyết (Làm chậm / Tích Đóng Băng kèm số stack x2)
		_chillBadgeIcon = MakeStatusIconRect(TexIconChill);
		_chillStackLabel = new Label
		{
			Text = "",
			Position = new Vector2(10f, 8f),
			Size = new Vector2(18f, 16f),
			HorizontalAlignment = HorizontalAlignment.Right
		};
		if (OrcishFont != null) _chillStackLabel.AddThemeFontOverride("font", OrcishFont);
		_chillStackLabel.AddThemeFontSizeOverride("font_size", 12);
		_chillStackLabel.AddThemeColorOverride("font_color", Colors.White);
		_chillStackLabel.AddThemeColorOverride("font_outline_color", new Color(0.04f, 0.14f, 0.28f, 0.96f));
		_chillStackLabel.AddThemeConstantOverride("outline_size", 3);
		_chillBadgeIcon.AddChild(_chillStackLabel);
		_statusIconRow.AddChild(_chillBadgeIcon);

		// Badge Suy yếu tím (Mắm tôm)
		_weakenBadgeIcon = MakeStatusIconRect(TexIconWeaken);
		_statusIconRow.AddChild(_weakenBadgeIcon);

		// Badge Tăng tốc (Bình Trà / Hào khí)
		_hasteBadgeIcon = MakeStatusIconRect(TexIconHaste);
		_statusIconRow.AddChild(_hasteBadgeIcon);

		// Badge Sao vàng Khách Sộp (Quả cân)
		_vipBadgeIcon = MakeStatusIconRect(TexIconVip);
		_statusIconRow.AddChild(_vipBadgeIcon);

		// Badge Mắt gạch chéo (Giả dạng Ăn Mày né Thủ Chợ) & Bát đầy xu vàng (Đang ôm tiền chạy về)
		_stealthBadgeIcon = MakeStatusIconRect(TexIconStealth);
		_statusIconRow.AddChild(_stealthBadgeIcon);

		_lootBadgeIcon = MakeStatusIconRect(TexIconLoot);
		_statusIconRow.AddChild(_lootBadgeIcon);
	}

	private static TextureRect MakeStatusIconRect(Texture2D tex) => new()
	{
		Texture = tex,
		Visible = false,
		CustomMinimumSize = new Vector2(24, 24),
		ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
		StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
		MouseFilter = Control.MouseFilterEnum.Ignore
	};

	public void ApplyVisualTint(Color tint)
	{
		if (_sprite == null) return;
		float alpha = _sprite.Modulate.A;
		_sprite.Modulate = new Color(tint.R, tint.G, tint.B, alpha);
	}

	public void UpgradeLevelInMatch(int newLevel, float hpBoostFraction = 0.12f)
	{
		if (IsDead || newLevel <= UnitLevel) return;
		int levelsGained = newLevel - UnitLevel;
		UnitLevel = newLevel;
		float mult = Mathf.Pow(1f + hpBoostFraction, levelsGained);
		int newMaxHp = Mathf.Max(MaxHp + 12 * levelsGained, Mathf.RoundToInt(MaxHp * mult));
		int bonusHp = newMaxHp - MaxHp;
		MaxHp = newMaxHp;
		CurrentHp = Mathf.Min(MaxHp, CurrentHp + bonusHp);
		BaseDamage = Mathf.Max(BaseDamage + 1, Mathf.RoundToInt(BaseDamage * mult));
		if (_hpBar != null)
		{
			_hpBar.MaxValue = MaxHp;
			_hpBar.Value = CurrentHp;
		}
		if (_nameLabel != null)
		{
			_nameLabel.Text = FormatNameWithLevel(DisplayName, UnitLevel);
		}
	}

	public void ApplyAuthoritativeStats(int maxHp, int baseDamage, int defense)
	{
		if (maxHp >= 40)
		{
			MaxHp = maxHp;
			CurrentHp = maxHp;
			if (_hpBar != null)
			{
				_hpBar.MaxValue = MaxHp;
				_hpBar.Value = CurrentHp;
			}
		}
		if (baseDamage >= 4) BaseDamage = baseDamage;
		if (defense >= 0) Defense = defense;
	}

	public int ApplyNonLethalPreviewDamage(int rawDamage, float damageTakenMultiplier = 1.0f)
	{
		if (IsDead) return 0;
		float armorBreakMult = _weakenTimer > 0.01f ? (1f + _weakenPct * 0.65f) : 1f;
		float trayGuardMult = IsTrayGuardActive ? (1f - TankUnitConfig.GuardDamageReductionPct) : 1f;
		float mitigation = 100f / (100f + Mathf.Max(0, Defense));
		int finalDmg = Mathf.Max(4, Mathf.RoundToInt(rawDamage * mitigation * damageTakenMultiplier * armorBreakMult * trayGuardMult));
		// Giữ tối thiểu 1 máu cho tới khi Host xác nhận hạ gục qua state_sync (166ms) để tránh chết lệch 2 màn hình
		CurrentHp = Mathf.Max(1, CurrentHp - finalDmg);
		if (_hpBar != null) _hpBar.Value = CurrentHp;
		SyncCompactHpBarVisibility();
		if (_sprite != null)
		{
			_sprite.SelfModulate = new Color(1.55f, 0.72f, 0.72f, 1f);
			_hitFlashTimer = 0.12f;
			if (CurrentHp > 0 && !IsFrozen)
			{
				if (_hitRecoilTween != null && _hitRecoilTween.IsValid()) _hitRecoilTween.Kill();
				_sprite.Scale = new Vector2(_spriteBaseScale.X * 1.055f, _spriteBaseScale.Y * 0.935f);
				_hitRecoilTween = CreateTween();
				_hitRecoilTween.TweenProperty(_sprite, "scale", _spriteBaseScale, 0.11f)
					.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			}
		}
		TryActivateTankTrayGuard();
		return finalDmg;
	}

	public void ConfigureOwnership(int ownerSlot, int teamId, bool isLocalPlayerOwned)
	{
		OwnerSlot = ownerSlot;
		TeamId = teamId;
		IsLocalPlayerOwned = isLocalPlayerOwned;
		_footShadow?.QueueRedraw();
	}

	// Curve2D dùng tọa độ thế giới. Tiến độ luôn tính từ phía xuất phát của quân.
	public void ConfigureLanePath(Curve2D curve, int laneIndex, bool reverseDirection, float initialProgress = 0f, float lateralOffsetY = 0f, float footOffsetY = 0f)
	{
		LaneIndex = Mathf.Clamp(laneIndex, 0, 3);
		_laneCurve = curve;
		_laneLength = curve?.GetBakedLength() ?? 0f;
		_reverseDirection = reverseDirection;
		_lateralOffsetY = lateralOffsetY;
		_curveFootOffsetY = Mathf.Max(0f, footOffsetY);
		UseDualLaneCurve = _laneLength > 0f && !IsLooter;
		PathProgress = 0f;
		if (FollowsLaneCurve)
		{
			CurveTargetPos = _laneCurve.SampleBaked(_reverseDirection ? 0f : _laneLength) - new Vector2(0f, _curveFootOffsetY);
			SetPathProgress(initialProgress);
		}
	}

	public bool RebindLaneCurveFromCurrentPos(Curve2D curve, int laneIndex, bool reverseDirection, float maxDirectSnapDist = 175f, float footOffsetY = 86f)
	{
		LaneIndex = Mathf.Clamp(laneIndex, 0, 3);
		if (curve == null || IsLooter) return false;
		float len = curve.GetBakedLength();
		if (len <= 0.01f) return false;

		Vector2 curFoot = FootGlobalPosition;
		float closestOff = curve.GetClosestOffset(curFoot);
		Vector2 closestPt = curve.SampleBaked(closestOff);
		if (curFoot.DistanceTo(closestPt) > maxDirectSnapDist)
		{
			return false;
		}

		_laneCurve = curve;
		_laneLength = len;
		_reverseDirection = reverseDirection;
		_curveFootOffsetY = Mathf.Max(0f, footOffsetY);
		UseDualLaneCurve = true;
		CurveTargetPos = _laneCurve.SampleBaked(_reverseDirection ? 0f : _laneLength) - new Vector2(0f, _curveFootOffsetY);
		float frac = Mathf.Clamp(closestOff / _laneLength, 0f, 1f);
		PathProgress = _reverseDirection ? 1f - frac : frac;
		return true;
	}

	public void ProjectPathProgressToCurrentPos()
	{
		if (!FollowsLaneCurve || _laneCurve == null || _laneLength <= 0.01f) return;
		float closestOff = _laneCurve.GetClosestOffset(FootGlobalPosition);
		float frac = Mathf.Clamp(closestOff / _laneLength, 0f, 1f);
		PathProgress = _reverseDirection ? 1f - frac : frac;
	}

	public void ApplyCrowdSeparation(Vector2 targetOffset, float dt)
	{
		if (_rig == null || IsDead) return;
		const float maxOffset = 54f;
		if (targetOffset.LengthSquared() > maxOffset * maxOffset)
		{
			targetOffset = targetOffset.Normalized() * maxOffset;
		}
		_crowdSepOffset = _crowdSepOffset.Lerp(targetOffset, Mathf.Clamp(dt * 7.5f, 0f, 1f));
		_rig.Position = _crowdSepOffset;
	}

	public void SnapPathProgress(float progress)
	{
		if (!FollowsLaneCurve || IsDead || !float.IsFinite(progress)) return;
		SetPathProgress(progress);
	}

	private void SetPathProgress(float progress)
	{
		PathProgress = Mathf.Clamp(progress, 0f, 1f);
		float offset = (_reverseDirection ? 1f - PathProgress : PathProgress) * _laneLength;
		Vector2 basePt = _laneCurve.SampleBaked(offset);

		// Tính tiếp tuyến di chuyển để dịch ngang vuông góc với mặt đường (hỗ trợ cả trục ngang lẫn trục dọc trên map dấu cộng)
		float step = Mathf.Min(12f, _laneLength * 0.02f);
		float prevOff = Mathf.Clamp(offset - step, 0f, _laneLength);
		float nextOff = Mathf.Clamp(offset + step, 0f, _laneLength);
		Vector2 tangent = _laneCurve.SampleBaked(nextOff) - _laneCurve.SampleBaked(prevOff);
		if (_reverseDirection) tangent = -tangent;

		Vector2 dir = tangent.LengthSquared() > 0.001f ? tangent.Normalized() : new Vector2(IsAlly ? 1f : -1f, 0f);
		_currentMoveDir = dir;
		Vector2 lateralVec = Mathf.Abs(_lateralOffsetY) > 0.01f
			? new Vector2(-dir.Y, dir.X) * _lateralOffsetY
			: Vector2.Zero;

		// Neo CHÂN nhân vật bám đúng tâm mặt đường thay vì tâm bụng (+96px) để không đạp sát mép cỏ dưới
		GlobalPosition = basePt + lateralVec - new Vector2(0f, _curveFootOffsetY);

		// Tự chọn hoạt ảnh 4 hướng (walk / walk_up / walk_down) mượt theo tiếp tuyến mặt đường
		if (_visualNode != null && !_isAttacking)
		{
			UpdateDirectionalWalkVisual(dir);
		}
	}

	private static float ComputePerspectiveSpeedScale(Vector2 moveDir)
	{
		// Bù phối cảnh 2.5D trục dọc (~0.84x) giúp mắt thường thấy tốc độ đi dọc khớp đi ngang trên màn hình 16:9
		// đồng thời cân bằng thời gian quân từ cả 4 chợ tới Ngã Tư Trung Tâm (< 2% chênh lệch)
		float ax = Mathf.Abs(moveDir.X);
		float ay = Mathf.Abs(moveDir.Y);
		float len = Mathf.Sqrt(ax * ax + ay * ay);
		if (len <= 0.001f) return 1f;
		float ny = ay / len;
		return Mathf.Lerp(1.0f, 0.84f, ny * ny);
	}

	private string GetVerticalAttackAnimName(int dirMode)
	{
		string desired = dirMode == 1 ? "attack_up" : "attack_down";
		if (_sprite?.SpriteFrames != null && _sprite.SpriteFrames.HasAnimation(desired))
		{
			return desired;
		}
		return dirMode == 1 ? "walk_up" : "walk_down";
	}

	private bool HasDedicatedVerticalAttackAnim(int dirMode)
	{
		string desired = dirMode == 1 ? "attack_up" : "attack_down";
		return _sprite?.SpriteFrames != null && _sprite.SpriteFrames.HasAnimation(desired);
	}

	private void UpdateDirectionalWalkVisual(Vector2 dir)
	{
		bool hasVerticalAnims = _sprite?.SpriteFrames != null
			&& _sprite.SpriteFrames.HasAnimation("walk_up")
			&& _sprite.SpriteFrames.HasAnimation("walk_down");

		if (hasVerticalAnims)
		{
			float ax = Mathf.Abs(dir.X);
			float ay = Mathf.Abs(dir.Y);
			int nextMode = _walkDirMode;
			if (_walkDirMode == 0)
			{
				if (ay > ax * 1.18f && ay > 0.42f)
				{
					nextMode = dir.Y < 0f ? 1 : 2;
				}
			}
			else
			{
				if (ax > ay * 1.28f && ax > 0.42f)
				{
					nextMode = 0;
				}
				else if (ay > 0.35f)
				{
					nextMode = dir.Y < 0f ? 1 : 2;
				}
			}
			if (nextMode != _walkDirMode && _walkDirLockTimer <= 0f)
			{
				_walkDirMode = nextMode;
				_walkDirLockTimer = 0.22f;
			}
		}
		else
		{
			_walkDirMode = 0;
		}

		if (_walkDirMode != 0)
		{
			// Góc chính diện (walk_down) / sau lưng (walk_up): giữ đứng thẳng không lật ngang méo hình
			if (_turnFlipTween != null && _turnFlipTween.IsValid()) _turnFlipTween.Kill();
			_turnFlipTween = null;
			_visualNode.Scale = Vector2.One;
			_visualNode.Rotation = Mathf.Lerp(_visualNode.Rotation, 0f, 0.25f);
			if (!IsFrozen)
			{
				PlayAnimIfChanged(_walkDirMode == 1 ? "walk_up" : "walk_down");
			}
			return;
		}

		if (Mathf.Abs(dir.X) > 0.18f)
		{
			SetFacing(dir.X);
		}
		else
		{
			float lookAheadDx = CurveTargetPos.X - GlobalPosition.X;
			if (Mathf.Abs(lookAheadDx) > 80f)
			{
				SetFacing(lookAheadDx);
			}
			else
			{
				SetFacing(IsAlly ? 1f : -1f);
			}
		}

		float targetTilt = (Mathf.Abs(dir.Y) > Mathf.Abs(dir.X) * 1.15f)
			? 0f
			: (Mathf.Abs(dir.Y) > 0.35f
				? Mathf.Clamp(dir.Y * _currentFacingSign * 0.045f, -0.045f, 0.045f)
				: 0f);
		_visualNode.Rotation = Mathf.Lerp(_visualNode.Rotation, targetTilt, 0.18f);
		if (!IsFrozen)
		{
			PlayAnimIfChanged("walk");
		}
	}

	private string GetActiveWalkAnimName()
	{
		if (_walkDirMode == 1 && _sprite?.SpriteFrames?.HasAnimation("walk_up") == true) return "walk_up";
		if (_walkDirMode == 2 && _sprite?.SpriteFrames?.HasAnimation("walk_down") == true) return "walk_down";
		return "walk";
	}

	public void ApplyPathProgressSync(float progress)
	{
		if (!FollowsLaneCurve || IsDead || !float.IsFinite(progress)) return;
		float target = Mathf.Clamp(progress, 0f, 1f);
		float errorPx = Mathf.Abs(target - PathProgress) * _laneLength;
		SetPathProgress(errorPx > 110f || errorPx < 0.5f ? target : Mathf.Lerp(PathProgress, target, 0.48f));
	}

	public void AdvancePathByPixels(float deltaPixels)
	{
		if (!FollowsLaneCurve || IsDead || !float.IsFinite(deltaPixels)) return;
		SetPathProgress(PathProgress + deltaPixels / _laneLength);
	}

	public void ReconcileFromHostSnapshot(
		float targetX,
		float targetY,
		int hp,
		int maxHp,
		int unitLevel,
		bool isAttacking,
		int looterPhaseInt,
		bool skipCurvePositionSync = false)
	{
		if (IsDead) return;

		Vector2 targetPos = new(targetX, targetY);
		if (FollowsLaneCurve)
		{
			if (!skipCurvePositionSync)
			{
				Vector2 curveSampleTarget = targetPos + new Vector2(0f, _curveFootOffsetY);
				float fraction = _laneCurve.GetClosestOffset(curveSampleTarget) / _laneLength;
				ApplyPathProgressSync(_reverseDirection ? 1f - fraction : fraction);
			}
		}
		else
		{
			float dist = GlobalPosition.DistanceTo(targetPos);
			if (dist > 110f)
			{
				GlobalPosition = targetPos;
			}
			else if (dist > 8f)
			{
				GlobalPosition = GlobalPosition.Lerp(targetPos, 0.48f);
			}
			_laneY = targetY;
			if (!IsLooter && !IsFrozen)
			{
				_walkDirMode = 0;
				if (!isAttacking)
				{
					// Bản đồ 1v1 ngang: luôn giữ hướng mặt tiến về thành địch (tránh bị giật quay ngược khi đồng bộ trễ mạng)
					SetFacing(IsAlly ? 1f : -1f);
				}
			}
		}

		if (maxHp >= 40 && maxHp != MaxHp)
		{
			MaxHp = maxHp;
			if (_hpBar != null) _hpBar.MaxValue = MaxHp;
		}
		int clampedHp = Mathf.Clamp(hp, 1, MaxHp);
		if (clampedHp < CurrentHp && _sprite != null)
		{
			_sprite.SelfModulate = new Color(1.45f, 0.78f, 0.78f, 1f);
			_hitFlashTimer = 0.10f;
		}
		CurrentHp = clampedHp;
		if (_hpBar != null) _hpBar.Value = CurrentHp;
		SyncCompactHpBarVisibility();

		if (unitLevel >= 1 && unitLevel != UnitLevel)
		{
			UnitLevel = unitLevel;
			if (_nameLabel != null) _nameLabel.Text = FormatNameWithLevel(DisplayName, UnitLevel);
		}

		if (IsLooter && looterPhaseInt >= 0 && looterPhaseInt <= (int)LooterPhase.CompletedAtHome)
		{
			var nextPhase = (LooterPhase)looterPhaseInt;
			if (nextPhase != CurrentLooterPhase)
			{
				CurrentLooterPhase = nextPhase;
				PlayDesiredMovementOrAttackAnim();
			}
		}
		else if (!IsFrozen && _isAttacking != isAttacking)
		{
			_isAttacking = isAttacking;
			PlayDesiredMovementOrAttackAnim();
		}
	}

	public void ForceKillFromHost()
	{
		if (IsDead) return;
		CurrentHp = 0;
		if (_hpBar != null) _hpBar.Value = 0;
		Die();
	}

	private static string FormatNameWithLevel(string name, int level) => $"Lv.{Mathf.Max(1, level)} {name}";

	public int GetEffectiveKillCashReward()
	{
		float mult = _bonusCashTimer > 0.01f ? (1f + _bonusCashPct) : 1f;
		return Mathf.Max(1, Mathf.RoundToInt(KillGoldReward * mult));
	}

	public void ApplySlow(float slowPct, float duration)
	{
		if (IsDead || slowPct <= 0f || duration <= 0f) return;
		_slowPct = Mathf.Max(_slowPct, Mathf.Clamp(slowPct, 0f, 0.55f));
		_slowTimer = Mathf.Max(_slowTimer, duration);
	}

	public bool AddChillStackAndMaybeFreeze(int stacksRequired, float freezeDuration, float immunityDuration)
	{
		if (IsDead || stacksRequired <= 0 || freezeDuration <= 0f) return false;
		if (_freezeTimer > 0.01f || _freezeImmunityTimer > 0.01f) return false;

		_chillStacks++;
		_chillDecayTimer = 4.5f;
		if (_chillStacks >= stacksRequired)
		{
			_chillStacks = 0;
			return TryForceFreeze(freezeDuration, immunityDuration);
		}
		return false;
	}

	public bool TryForceFreeze(float freezeDuration, float immunityDuration)
	{
		if (IsDead || freezeDuration <= 0f) return false;
		if (_freezeImmunityTimer > 0.01f || _freezeTimer > 0.01f) return false;

		AudioManager.Instance?.PlaySfx("freeze", -12f, 0.03f);
		_freezeTimer = freezeDuration;
		_freezeImmunityTimer = freezeDuration + Mathf.Max(1.0f, immunityDuration);
		_chillStacks = 0;
		_sprite?.Pause();
		return true;
	}

	public void ApplyWeakenAndDot(float weakenPct, float weakenDuration, float maxHpPctPerSec, float dotDuration, int maxDotCapPerSec)
	{
		if (IsDead) return;
		if (weakenPct > 0f && weakenDuration > 0f)
		{
			_weakenPct = Mathf.Max(_weakenPct, Mathf.Clamp(weakenPct, 0f, 0.50f));
			_weakenTimer = Mathf.Max(_weakenTimer, weakenDuration);
		}
		if (maxHpPctPerSec > 0f && dotDuration > 0f)
		{
			float rawDps = MaxHp * maxHpPctPerSec;
			float cappedDps = Mathf.Min(rawDps, Mathf.Max(10f, maxDotCapPerSec));
			_dotDamagePerSec = Mathf.Max(_dotDamagePerSec, cappedDps);
			_dotTimer = Mathf.Max(_dotTimer, dotDuration);
		}
	}

	public void ApplyAllyHaste(float hastePct, float duration)
	{
		if (IsDead || hastePct <= 0f || duration <= 0f) return;
		_hastePct = Mathf.Max(_hastePct, Mathf.Clamp(hastePct, 0f, 0.50f));
		_hasteTimer = Mathf.Max(_hasteTimer, duration);
	}

	/// <summary>
	/// Nội tại "Vào số 3!" của Cậu Năm Shipper: sau khi hạ gục 1 kẻ địch sẽ tăng tốc chạy và tốc đánh trong 2 giây.
	/// </summary>
	public void TriggerKillRush(float duration, float moveBonusPct, float atkBonusPct)
	{
		if (IsDead || duration <= 0f) return;
		_killRushTimer = Mathf.Max(_killRushTimer, duration);
		_killRushMoveBonusPct = Mathf.Max(_killRushMoveBonusPct, Mathf.Clamp(moveBonusPct, 0f, 0.75f));
		_killRushAtkBonusPct = Mathf.Max(_killRushAtkBonusPct, Mathf.Clamp(atkBonusPct, 0f, 0.75f));
		if (_sprite != null)
		{
			_sprite.SpeedScale = AssassinUnitConfig.KillRushAnimSpeedScale;
			_sprite.SelfModulate = new Color(1.22f, 1.06f, 0.86f, 1f);
			_hitFlashTimer = 0.16f;
		}
	}

	/// <summary>
	/// Trả về true đúng 1 lần ngay khi Chú Tư vừa kích hoạt nội tại "Chắn mâm!" dưới 50% HP để BattleMatchController phát VFX & chữ nổi.
	/// </summary>
	public bool ConsumeTrayGuardJustTriggered()
	{
		if (!_trayGuardJustTriggered) return false;
		_trayGuardJustTriggered = false;
		return true;
	}

	/// <summary>
	/// Nội tại "Vả Cá Đẩy Lùi" của Chú Tư Bán Cá: mỗi đòn đánh thứ 3 vào lính địch trả về true để đẩy lùi mục tiêu và tung nước bắn.
	/// </summary>
	public bool RegisterTankAttackHitAndCheckKnockback()
	{
		if (!IsTank || IsDead) return false;
		_tankHitCounter++;
		if (_tankHitCounter >= TankUnitConfig.HeavySlapEveryNHits)
		{
			_tankHitCounter = 0;
			return true;
		}
		return false;
	}

	private void TryActivateTankTrayGuard()
	{
		if (!IsTank || IsDead || _hasTriggeredTrayGuard || MaxHp <= 0 || CurrentHp <= 0) return;
		if (CurrentHp <= Mathf.RoundToInt(MaxHp * TankUnitConfig.GuardTriggerHpRatio))
		{
			_hasTriggeredTrayGuard = true;
			_trayGuardJustTriggered = true;
			_trayGuardTimer = TankUnitConfig.GuardDurationSeconds;
			if (_sprite != null)
			{
				_sprite.SelfModulate = new Color(0.84f, 1.20f, 1.50f, 1f);
				_hitFlashTimer = 0.24f;
			}
		}
	}

	public void CleanseNegativeEffects()
	{
		if (IsDead) return;
		bool wasFrozen = _freezeTimer > 0.01f;
		_slowTimer = 0f;
		_slowPct = 0f;
		_chillStacks = 0;
		_freezeTimer = 0f;
		_weakenTimer = 0f;
		_weakenPct = 0f;
		_dotTimer = 0f;
		_dotDamagePerSec = 0f;
		if (wasFrozen && _sprite != null)
		{
			PlayDesiredMovementOrAttackAnim();
		}
	}

	public void ApplyBonusCashMark(float bonusPct, float duration)
	{
		if (IsDead || bonusPct <= 0f || duration <= 0f) return;
		_bonusCashPct = Mathf.Max(_bonusCashPct, bonusPct);
		_bonusCashTimer = Mathf.Max(_bonusCashTimer, duration);
	}

	public int StepStatusEffects(float dt, bool nonLethal = false)
	{
		if (IsDead) return 0;

		if (_freezeImmunityTimer > 0f)
		{
			_freezeImmunityTimer = Mathf.Max(0f, _freezeImmunityTimer - dt);
		}

		if (_freezeTimer > 0f)
		{
			float used = Mathf.Min(dt, _freezeTimer);
			FreezeDurationAccumulated += used;
			_freezeTimer = Mathf.Max(0f, _freezeTimer - dt);
			// Đóng băng dâng nhanh từ chân lên đỉnh đầu (~0.28s) rồi bắt đầu tan nhẹ ở cuối thời gian băng
			float targetVis = _freezeTimer > 0.22f ? 1.0f : Mathf.Clamp(_freezeTimer / 0.22f, 0f, 1f);
			_freezeVisualProgress = Mathf.MoveToward(_freezeVisualProgress, targetVis, dt * 3.8f);
			if (_freezeTimer <= 0.001f && _sprite != null)
			{
				PlayDesiredMovementOrAttackAnim();
			}
		}
		else if (_freezeVisualProgress > 0f)
		{
			_freezeVisualProgress = Mathf.MoveToward(_freezeVisualProgress, 0f, dt * 4.5f);
		}

		if (_slowTimer > 0f)
		{
			_slowTimer = Mathf.Max(0f, _slowTimer - dt);
			if (_slowTimer <= 0.001f) _slowPct = 0f;
		}

		if (_chillStacks > 0)
		{
			_chillDecayTimer -= dt;
			if (_chillDecayTimer <= 0f) _chillStacks = 0;
		}

		if (_weakenTimer > 0f)
		{
			_weakenTimer = Mathf.Max(0f, _weakenTimer - dt);
			if (_weakenTimer <= 0.001f) _weakenPct = 0f;
		}

		if (_hasteTimer > 0f)
		{
			_hasteTimer = Mathf.Max(0f, _hasteTimer - dt);
			if (_hasteTimer <= 0.001f) _hastePct = 0f;
		}

		if (_killRushTimer > 0f)
		{
			_killRushTimer = Mathf.Max(0f, _killRushTimer - dt);
			if (_killRushTimer <= 0.001f)
			{
				_killRushMoveBonusPct = 0f;
				_killRushAtkBonusPct = 0f;
				if (_sprite != null) _sprite.SpeedScale = 1.0f;
			}
			else if (_sprite != null)
			{
				_sprite.SpeedScale = AssassinUnitConfig.KillRushAnimSpeedScale;
			}
		}

		if (_trayGuardTimer > 0f)
		{
			_trayGuardTimer = Mathf.Max(0f, _trayGuardTimer - dt);
		}

		if (_bonusCashTimer > 0f)
		{
			_bonusCashTimer = Mathf.Max(0f, _bonusCashTimer - dt);
			if (_bonusCashTimer <= 0.001f) _bonusCashPct = 0f;
		}

		int dotDealt = 0;
		if (_dotTimer > 0f && _dotDamagePerSec > 0.1f)
		{
			_dotTimer = Mathf.Max(0f, _dotTimer - dt);
			_dotTickAccum += dt;
			if (_dotTickAccum >= 0.50f)
			{
				_dotTickAccum -= 0.50f;
				int tickDmg = Mathf.Max(3, Mathf.RoundToInt(_dotDamagePerSec * 0.50f));
				dotDealt = TakeTrueDotDamage(tickDmg, nonLethal);
			}
			if (_dotTimer <= 0.001f)
			{
				_dotDamagePerSec = 0f;
				_dotTickAccum = 0f;
			}
		}

		// Chỉ gắn ShaderMaterial khi lính thực sự dính Băng/Chậm/Mắm tôm để giữ batching GPU tối đa khi đông lính
		if (_sprite != null && UnitStatusShader != null)
		{
			float chillAmt = IsSlowed || _chillStacks > 0
				? Mathf.Clamp(0.32f + _chillStacks * 0.24f + _slowPct, 0f, 1f)
				: 0f;
			float weakAmt = IsWeakened || _dotTimer > 0.01f ? 1.0f : 0f;
			bool needsStatusShader = _freezeVisualProgress > 0.005f || chillAmt > 0.005f || weakAmt > 0.005f;

			if (needsStatusShader)
			{
				if (_statusMat == null)
				{
					_statusMat = new ShaderMaterial { Shader = UnitStatusShader };
				}
				if (_sprite.Material != _statusMat)
				{
					_sprite.Material = _statusMat;
				}
				_statusMat.SetShaderParameter("freeze_progress", _freezeVisualProgress);
				_statusMat.SetShaderParameter("chill_amount", chillAmt);
				_statusMat.SetShaderParameter("weaken_amount", weakAmt);
			}
			else if (_sprite.Material != null)
			{
				_sprite.Material = null;
			}
		}

		// Đồng bộ hàng icon trạng thái trực quan phía trên tên nhân vật
		if (_chillBadgeIcon != null)
		{
			bool showChill = IsFrozen || IsSlowed || _chillStacks > 0;
			_chillBadgeIcon.Visible = showChill;
			if (showChill && _chillStackLabel != null)
			{
				_chillStackLabel.Text = IsFrozen ? "" : (_chillStacks > 0 ? $"x{_chillStacks}" : "");
			}
		}
		if (_weakenBadgeIcon != null) _weakenBadgeIcon.Visible = IsWeakened || _dotTimer > 0.01f;
		if (_hasteBadgeIcon != null) _hasteBadgeIcon.Visible = _hasteTimer > 0.01f || IsInKillRush;
		if (_vipBadgeIcon != null) _vipBadgeIcon.Visible = HasBonusCashMark;
		if (_stealthBadgeIcon != null) _stealthBadgeIcon.Visible = IsStealthed;
		if (_lootBadgeIcon != null) _lootBadgeIcon.Visible = IsLooter && CarriedLootCash > 0 && CurrentLooterPhase == LooterPhase.EscapingHome;

		if (_sprite != null && IsLooter)
		{
			// Không còn làm mờ tàng hình: khi chui vào bụi cỏ sprite hiển thị rõ nét 100% (StealthSpriteAlpha = 1.0f)!
			float targetAlpha = CurrentLooterPhase == LooterPhase.CompletedAtHome
				? 0.0f
				: (IsStealthed ? LooterUnitConfig.StealthSpriteAlpha : 1.0f);
			Color curMod = _sprite.Modulate;
			float nextA = Mathf.MoveToward(curMod.A, targetAlpha, dt * 4.5f);
			_sprite.Modulate = new Color(curMod.R, curMod.G, curMod.B, nextA);

			// Hạ nhẹ cụm thanh máu + tên + icon xuống sát đỉnh bụi cỏ khi Tý Chuột đang núp trong bụi
			float targetOffset = IsInBushDisguise ? 34f : 0f;
			_overheadCrouchOffsetY = Mathf.Lerp(_overheadCrouchOffsetY, targetOffset, Mathf.Clamp(dt * 10f, 0f, 1f));
			if (_hpBar != null) _hpBar.Position = new Vector2(_hpBar.Position.X, _hpBarBaseY + _overheadCrouchOffsetY);
			if (_nameLabel != null) _nameLabel.Position = new Vector2(_nameLabel.Position.X, _nameLabelBaseY + _overheadCrouchOffsetY);
			if (_statusIconRow != null) _statusIconRow.Position = new Vector2(_statusIconRow.Position.X, _statusRowBaseY + _overheadCrouchOffsetY);
		}

		// Đồng bộ vỏ băng vẽ tay mọc từ đế giày (+104) leo dần lên trùm đỉnh đầu (-104) theo _freezeVisualProgress
		if (_iceShellSprite != null)
		{
			bool showShell = _freezeVisualProgress > 0.01f;
			_iceShellSprite.Visible = showShell;
			if (showShell)
			{
				if (_iceShellMat == null && IceShellRevealShader != null)
				{
					_iceShellMat = new ShaderMaterial { Shader = IceShellRevealShader };
					_iceShellMat.SetShaderParameter("shell_opacity", 0.90f);
					_iceShellSprite.Material = _iceShellMat;
				}
				_iceShellMat?.SetShaderParameter("reveal_progress", _freezeVisualProgress);
				float growY = Mathf.Lerp(0.32f, 0.43f, _freezeVisualProgress);
				_iceShellSprite.Scale = new Vector2(0.43f, growY);
			}
		}

		_statusOverlay?.SyncState(
			freezeProgress: _freezeVisualProgress,
			slowed: IsSlowed || _chillStacks > 0,
			weakened: IsWeakened || _dotTimer > 0.01f,
			trayGuarded: IsTrayGuardActive,
			facingSign: _currentFacingSign,
			hasIceShellSprite: _iceShellSprite != null,
			dt: dt);

		return dotDealt;
	}

	public void StepUnit(
		float dt,
		float moveSpeedMult,
		float damageMult,
		BattleUnit nearestEnemy,
		float enemyBaseFrontX,
		Action<BattleUnit, int> onAttackUnit,
		Action<int> onAttackEnemyBase,
		float attackSpeedMult = 1.0f)
	{
		if (IsDead) return;

		if (_hitFlashTimer > 0f)
		{
			_hitFlashTimer -= dt;
			if (_hitFlashTimer <= 0f && _sprite != null)
			{
				_sprite.SelfModulate = Colors.White;
			}
		}

		if (_walkDirLockTimer > 0f)
		{
			_walkDirLockTimer = Mathf.Max(0f, _walkDirLockTimer - dt);
		}
		if (_lastAttackerTimer > 0f)
		{
			_lastAttackerTimer = Mathf.Max(0f, _lastAttackerTimer - dt);
			if (_lastAttackerTimer <= 0f) LastAttackerUnit = null;
		}
		if (ManualDisengageTimer > 0f)
		{
			ManualDisengageTimer = Mathf.Max(0f, ManualDisengageTimer - dt);
		}

		if (IsFrozen) return;

		float slowFactor = 1f - (_slowTimer > 0.01f ? _slowPct : 0f);
		float hasteFactor = (1f + (_hasteTimer > 0.01f ? _hastePct : 0f))
			* (1f + (IsInKillRush ? _killRushAtkBonusPct : 0f))
			* Mathf.Max(0.25f, attackSpeedMult);
		float weakenAtkFactor = 1f - (_weakenTimer > 0.01f ? _weakenPct : 0f);

		if (_attackCooldown > 0f)
		{
			_attackCooldown = Mathf.Max(0f, _attackCooldown - dt * slowFactor * hasteFactor);
		}

		bool enemyUnitInRange = nearestEnemy != null
			&& !nearestEnemy.IsDead
			&& (FollowsLaneCurve
				? FootGlobalPosition.DistanceTo(nearestEnemy.FootGlobalPosition) <= AttackRange
				: Mathf.Abs(nearestEnemy.GlobalPosition.X - GlobalPosition.X) <= AttackRange);

		bool enemyBaseInRange;
		if (FollowsLaneCurve)
		{
			float remainingPathPx = Mathf.Max(0f, (1f - PathProgress) * _laneLength);
			Vector2 baseFootPos = CurveTargetPos + new Vector2(0f, _curveFootOffsetY);
			enemyBaseInRange = remainingPathPx <= AttackRange || FootGlobalPosition.DistanceTo(baseFootPos) <= AttackRange + 24f;
		}
		else
		{
			float distToBase = IsAlly
				? (enemyBaseFrontX - GlobalPosition.X)
				: (GlobalPosition.X - enemyBaseFrontX);
			enemyBaseInRange = distToBase <= AttackRange;
		}

		if (enemyUnitInRange || enemyBaseInRange)
		{
			Vector2 targetWorld = enemyUnitInRange
				? nearestEnemy.FootGlobalPosition
				: (FollowsLaneCurve ? (CurveTargetPos + new Vector2(0f, _curveFootOffsetY)) : new Vector2(enemyBaseFrontX, FootGlobalPosition.Y));
			float faceDx = targetWorld.X - FootGlobalPosition.X;
			float faceDy = targetWorld.Y - FootGlobalPosition.Y;

			bool hasVertAnim = FollowsLaneCurve
				&& _sprite?.SpriteFrames != null
				&& ((_sprite.SpriteFrames.HasAnimation("attack_up") && _sprite.SpriteFrames.HasAnimation("attack_down"))
					|| (_sprite.SpriteFrames.HasAnimation("walk_up") && _sprite.SpriteFrames.HasAnimation("walk_down")));
			bool useVerticalAttack = hasVertAnim && Mathf.Abs(faceDy) > Mathf.Abs(faceDx) * 1.15f && Mathf.Abs(faceDy) > 18f;
			int nextAttackDir = useVerticalAttack ? (faceDy < 0f ? 1 : 2) : 0;

			if (_visualNode != null)
			{
				if (useVerticalAttack)
				{
					// Giữ dáng chính diện / sau lưng tự nhiên khi giao tranh dọc trục Bắc–Nam (không xoay ngang giật)
					if (_turnFlipTween != null && _turnFlipTween.IsValid()) _turnFlipTween.Kill();
					_turnFlipTween = null;
					if (_verticalLungeTween == null || !_verticalLungeTween.IsValid())
					{
						_visualNode.Scale = Vector2.One;
					}
					_visualNode.Rotation = Mathf.Lerp(_visualNode.Rotation, 0f, Mathf.Clamp(dt * 14f, 0f, 1f));
				}
				else
				{
					if (_verticalLungeTween != null && _verticalLungeTween.IsValid())
					{
						_verticalLungeTween.Kill();
						_visualNode.Position = Vector2.Zero;
					}
					float forwardSign = IsAlly ? 1f : -1f;
					if (!enemyUnitInRange && !FollowsLaneCurve)
					{
						// Đánh thành trên bản đồ 1v1: luôn quay mặt thẳng về phía thành địch, tránh quay lưng khi đứng sát mép cổng
						SetFacing(forwardSign);
					}
					else if (Mathf.Abs(faceDx) > 8f)
					{
						SetFacing(faceDx);
					}
					else
					{
						SetFacing(_currentFacingSign);
					}
					_visualNode.Rotation = Mathf.Lerp(_visualNode.Rotation, 0f, Mathf.Clamp(dt * 14f, 0f, 1f));
				}
			}

			if (!_isAttacking || _attackDirMode != nextAttackDir)
			{
				_isAttacking = true;
				_attackDirMode = nextAttackDir;
				if (useVerticalAttack)
				{
					PlayAnimIfChanged(GetVerticalAttackAnimName(nextAttackDir));
				}
				else if (_sprite != null && _sprite.SpriteFrames.HasAnimation("attack"))
				{
					_sprite.Play("attack");
				}
			}

			if (_attackCooldown <= 0f)
			{
				_attackCooldown = AttackInterval;
				if (useVerticalAttack && _visualNode != null)
				{
					if (HasDedicatedVerticalAttackAnim(nextAttackDir))
					{
						// Đã có bộ sprite attack_up / attack_down vẽ riêng: phát lại từ frame 0 khớp nhịp ra đòn, không nhún giả!
						_sprite?.Play(GetVerticalAttackAnimName(nextAttackDir));
						if (_sprite != null) _sprite.Frame = 0;
					}
					else
					{
						PlayVerticalAttackLunge(nextAttackDir == 1 ? -1f : 1f);
					}
				}
				int dmg = Mathf.Max(4, Mathf.RoundToInt(BaseDamage * damageMult * weakenAtkFactor));
				if (enemyUnitInRange)
				{
					onAttackUnit?.Invoke(nearestEnemy, dmg);
				}
				else
				{
					onAttackEnemyBase?.Invoke(dmg);
				}
			}
		}
		else
		{
			if (_isAttacking)
			{
				_isAttacking = false;
				_attackDirMode = 0;
				if (_verticalLungeTween != null && _verticalLungeTween.IsValid())
				{
					_verticalLungeTween.Kill();
					if (_visualNode != null) _visualNode.Position = Vector2.Zero;
				}
				PlayDesiredMovementOrAttackAnim();
			}

			float dir = IsAlly ? 1f : -1f;
			float speedMult = moveSpeedMult * slowFactor
				* (1f + (_hasteTimer > 0.01f ? _hastePct * 0.45f : 0f))
				* (1f + (IsInKillRush ? _killRushMoveBonusPct : 0f));
			if (FollowsLaneCurve)
			{
				float perspScale = ComputePerspectiveSpeedScale(_currentMoveDir);
				AdvancePathByPixels(MoveSpeed * speedMult * perspScale * dt);
				return;
			}
			// Bản đồ 1v1 trục ngang: luôn đặt lại hướng mặt & animation "walk" đúng chiều tiến về thành địch
			_walkDirMode = 0;
			_attackDirMode = 0;
			_currentMoveDir = new Vector2(dir, 0f);
			SetFacing(dir);
			if (_visualNode != null)
			{
				_visualNode.Rotation = Mathf.Lerp(_visualNode.Rotation, 0f, Mathf.Clamp(dt * 12f, 0f, 1f));
			}
			PlayAnimIfChanged("walk");
			float nextX = GlobalPosition.X + dir * MoveSpeed * speedMult * dt;
			float nextY = Mathf.MoveToward(GlobalPosition.Y, _laneY, 90f * dt);
			GlobalPosition = new Vector2(nextX, nextY);
		}
	}

	/// <summary>
	/// Điều phối quân săn mục tiêu tự do (ví dụ Đoàn Khách VIP diễu hành giữa Ngã Tư,
	/// hoặc đánh chặn kẻ địch vừa xuất hiện sát Chợ), có độ trễ hướng + khoảng đệm tầm đánh
	/// để nhân vật không bao giờ bị giật khung hình khi mục tiêu đang di chuyển!
	/// </summary>
	public bool StepTowardWorldPoint(float dt, float moveSpeedMult, Vector2 targetWorldPos, float stopDistance)
	{
		if (IsDead) return false;

		if (_hitFlashTimer > 0f)
		{
			_hitFlashTimer -= dt;
			if (_hitFlashTimer <= 0f && _sprite != null)
			{
				_sprite.SelfModulate = Colors.White;
			}
		}
		if (_attackCooldown > 0f)
		{
			_attackCooldown = Mathf.Max(0f, _attackCooldown - dt);
		}
		if (IsFrozen) return false;

		if (_walkDirLockTimer > 0f)
		{
			_walkDirLockTimer = Mathf.Max(0f, _walkDirLockTimer - dt);
		}
		if (_lastAttackerTimer > 0f)
		{
			_lastAttackerTimer = Mathf.Max(0f, _lastAttackerTimer - dt);
			if (_lastAttackerTimer <= 0f) LastAttackerUnit = null;
		}
		if (ManualDisengageTimer > 0f)
		{
			ManualDisengageTimer = Mathf.Max(0f, ManualDisengageTimer - dt);
		}

		Vector2 delta = targetWorldPos - FootGlobalPosition;
		float dist = delta.Length();
		// Chỉ dùng animation đi/đánh 4 hướng trên bản đồ đa làn 2v2; trên 1v1 ngang luôn giữ góc nhìn ngang
		bool hasVert = FollowsLaneCurve
			&& _sprite?.SpriteFrames != null
			&& _sprite.SpriteFrames.HasAnimation("walk_up")
			&& _sprite.SpriteFrames.HasAnimation("walk_down");

		// Hysteresis tầm đánh: đã áp sát đánh thì bám mượt theo mục tiêu đang đi mà KHÔNG cắt ngang animation attack!
		float exitAttackDist = stopDistance + 36f;
		bool inAttackBand = _isAttacking ? (dist <= exitAttackDist) : (dist <= stopDistance);

		if (inAttackBand)
		{
			// Nếu mục tiêu (như Đoàn VIP) đang nhích xa khỏi stopDistance một chút, trượt nhẹ theo để không rớt tầm
			if (dist > stopDistance * 0.88f && dist > 16f)
			{
				Vector2 followDir = delta / dist;
				float slowF = 1f - (_slowTimer > 0.01f ? _slowPct : 0f);
				float sMult = moveSpeedMult * slowF * 0.72f;
				GlobalPosition += followDir * (MoveSpeed * sMult * ComputePerspectiveSpeedScale(followDir) * dt);
			}

			int desiredAttackDir = _attackDirMode;
			if (hasVert)
			{
				float ax = Mathf.Abs(delta.X);
				float ay = Mathf.Abs(delta.Y);
				if (_attackDirMode == 0)
				{
					if (ay > ax * 1.28f && ay > 22f) desiredAttackDir = delta.Y < 0f ? 1 : 2;
				}
				else
				{
					if (ax > ay * 1.32f && ax > 22f) desiredAttackDir = 0;
					else if (ay > 18f) desiredAttackDir = delta.Y < 0f ? 1 : 2;
				}
			}
			else
			{
				desiredAttackDir = 0;
			}

			bool dirChanged = desiredAttackDir != _attackDirMode;
			if (dirChanged && (_walkDirLockTimer <= 0f || !_isAttacking))
			{
				_attackDirMode = desiredAttackDir;
				_walkDirMode = desiredAttackDir;
				_walkDirLockTimer = 0.30f;
			}

			if (_attackDirMode != 0 && hasVert)
			{
				if (_turnFlipTween != null && _turnFlipTween.IsValid()) _turnFlipTween.Kill();
				_turnFlipTween = null;
				if (_visualNode != null) { _visualNode.Scale = Vector2.One; _visualNode.Rotation = 0f; }
				PlayAnimIfChanged(GetVerticalAttackAnimName(_attackDirMode));
			}
			else
			{
				_attackDirMode = 0;
				_walkDirMode = 0;
				if (Mathf.Abs(delta.X) > 20f && (_walkDirLockTimer <= 0f || !_isAttacking))
				{
					SetFacing(delta.X);
					_walkDirLockTimer = 0.24f;
				}
				else
				{
					SetFacing(_currentFacingSign);
				}
				PlayAnimIfChanged("attack");
			}
			_isAttacking = true;
			return true;
		}

		if (_isAttacking)
		{
			_isAttacking = false;
			_attackDirMode = 0;
		}

		Vector2 dir = delta / Mathf.Max(0.001f, dist);
		_currentMoveDir = dir;
		float slowFactor = 1f - (_slowTimer > 0.01f ? _slowPct : 0f);
		float speedMult = moveSpeedMult * slowFactor
			* (1f + (_hasteTimer > 0.01f ? _hastePct * 0.45f : 0f))
			* (1f + (IsInKillRush ? _killRushMoveBonusPct : 0f));
		GlobalPosition += dir * (MoveSpeed * speedMult * ComputePerspectiveSpeedScale(dir) * dt);

		if (hasVert)
		{
			float ax = Mathf.Abs(dir.X);
			float ay = Mathf.Abs(dir.Y);
			int nextWalkDir = _walkDirMode;
			if (_walkDirMode == 0)
			{
				if (ay > ax * 1.24f && ay > 0.44f) nextWalkDir = dir.Y < 0f ? 1 : 2;
			}
			else
			{
				if (ax > ay * 1.30f && ax > 0.44f) nextWalkDir = 0;
				else if (ay > 0.35f) nextWalkDir = dir.Y < 0f ? 1 : 2;
			}
			if (nextWalkDir != _walkDirMode && _walkDirLockTimer <= 0f)
			{
				_walkDirMode = nextWalkDir;
				_walkDirLockTimer = 0.28f;
			}
		}
		else
		{
			_walkDirMode = 0;
		}

		if (_walkDirMode != 0 && hasVert)
		{
			if (_turnFlipTween != null && _turnFlipTween.IsValid()) _turnFlipTween.Kill();
			_turnFlipTween = null;
			if (_visualNode != null) { _visualNode.Scale = Vector2.One; _visualNode.Rotation = 0f; }
			PlayAnimIfChanged(_walkDirMode == 1 ? "walk_up" : "walk_down");
		}
		else
		{
			_walkDirMode = 0;
			if (Mathf.Abs(dir.X) > 0.14f) SetFacing(dir.X);
			else SetFacing(FollowsLaneCurve ? _currentFacingSign : (IsAlly ? 1f : -1f));
			PlayAnimIfChanged("walk");
		}
		return false;
	}

	/// <summary>
	/// Xoay mặt & tung đòn nhanh về phía mục tiêu trung lập (như Đoàn Boss VIP) khi đi ngang hoặc áp sát.
	/// Không ngắt ngang animation attack đang chạy mượt để tránh giật frame!
	/// </summary>
	public void TriggerQuickStrikeToward(Vector2 targetWorldPos)
	{
		if (IsDead || IsFrozen || _visualNode == null) return;
		Vector2 delta = targetWorldPos - FootGlobalPosition;

		// Nếu nhân vật ĐANG chạy animation đánh ổn định (từ StepTowardWorldPoint), tuyệt đối không reset Frame=0 hay đổi hướng giật cục!
		if (_isAttacking && _sprite != null && _sprite.IsPlaying())
		{
			string cur = _sprite.Animation.ToString();
			if (cur.StartsWith("attack", StringComparison.Ordinal))
			{
				if (_attackDirMode == 0 && Mathf.Abs(delta.X) > 26f && _walkDirLockTimer <= 0f)
				{
					SetFacing(delta.X);
					_walkDirLockTimer = 0.26f;
				}
				return;
			}
		}

		bool hasVert = FollowsLaneCurve
			&& _sprite?.SpriteFrames != null
			&& _sprite.SpriteFrames.HasAnimation("walk_up")
			&& _sprite.SpriteFrames.HasAnimation("walk_down");
		if (hasVert && Mathf.Abs(delta.Y) > Mathf.Abs(delta.X) * 1.25f && Mathf.Abs(delta.Y) > 18f)
		{
			_attackDirMode = delta.Y < 0f ? 1 : 2;
			_walkDirMode = _attackDirMode;
			_walkDirLockTimer = 0.28f;
			_visualNode.Scale = Vector2.One;
			PlayAnimIfChanged(GetVerticalAttackAnimName(_attackDirMode));
			if (!HasDedicatedVerticalAttackAnim(_attackDirMode))
			{
				PlayVerticalAttackLunge(delta.Y < 0f ? -1f : 1f);
			}
		}
		else
		{
			_attackDirMode = 0;
			_walkDirMode = 0;
			if (Mathf.Abs(delta.X) > 16f) SetFacing(delta.X);
			PlayAnimIfChanged("attack");
		}
	}

	public bool IsTargetableByUnit(BattleUnit attacker)
	{
		if (IsDead || attacker == null) return false;
		if (IsStealthed || CurrentLooterPhase == LooterPhase.CompletedAtHome) return false;
		if (IsLooter)
		{
			if (attacker.UseDualLaneCurve)
			{
				if (GlobalPosition.DistanceTo(attacker.GlobalPosition) > attacker.AttackRange + 45f)
				{
					return false;
				}
			}
			else
			{
				// Lính cận chiến trên trục đường giữa không dừng lại đấm vào không khí nếu Tý Chuột đang chạy tận mép cỏ
				if (!attacker.IsRanged && Mathf.Abs(GlobalPosition.Y - attacker.GlobalPosition.Y) > 155f)
				{
					return false;
				}
				// Xạ thủ dùng khoảng cách 2D thật để tỉa nếu Tý Chuột đã lộ diện trong tầm bắn
				if (attacker.IsRanged && GlobalPosition.DistanceTo(attacker.GlobalPosition) > attacker.AttackRange + 45f)
				{
					return false;
				}
			}
		}
		return true;
	}

	/// <summary>
	/// Luồng AI 3 nhịp riêng của Tý Chuột (Cướp Bóc / Đánh Vòng):
	/// - Đi theo tuyến 4 điểm mốc rõ ràng (KHÔNG dùng hàm mũ lượng giác để tránh tuyệt đối lỗi NaN).
	/// - Xuất phát từ bên hông sau Chợ nhà, uốn vòng thật rộng ra tận mép bãi cỏ trên/dưới (né sạch mái Chợ & tảng đá),
	///   rồi áp sát hông sau Chợ địch (đứng hẳn ngoài rào tre trên cỏ) để móc Tiền Lẻ + rút Rổ Hàng rồi chạy vòng về!
	/// </summary>
	public void StepLooter(
		float dt,
		float moveSpeedMult,
		float damageMult,
		Vector2 homeBasePos,
		Vector2 enemyBasePos,
		float homeGateX,
		System.Collections.Generic.IReadOnlyList<Vector2> rockObstacles,
		Action onRevealAtEnemyBase,
		Action<int, int, int> onStealFromEnemyBase,
		Action<int> onDepositLootAtHome,
		Vector2? targetBankPos = null,
		bool isCrossMap = false)
	{
		if (IsDead || !IsLooter) return;

		if (_hitFlashTimer > 0f)
		{
			_hitFlashTimer -= dt;
			if (_hitFlashTimer <= 0f && _sprite != null)
			{
				_sprite.SelfModulate = Colors.White;
			}
		}

		if (_defenderDetectDelay > 0f)
		{
			_defenderDetectDelay = Mathf.Max(0f, _defenderDetectDelay - dt);
		}

		if (IsFrozen) return;

		float slowFactor = 1f - (_slowTimer > 0.01f ? _slowPct : 0f);
		float hasteFactor = 1f + (_hasteTimer > 0.01f ? _hastePct : 0f);
		float dirOut = IsAlly ? 1f : -1f;

		// Xây tuyến mốc đường vòng (lưu cache để không cấp phát mảng mới mỗi khung hình vật lý!)
		bool isTopFlank = _flankSide < 0f;
		if (_cachedLooterRoute == null
			|| _cachedLooterHome != homeBasePos
			|| _cachedLooterEnemy != enemyBasePos
			|| _cachedLooterBank != targetBankPos
			|| _cachedLooterTopFlank != isTopFlank
			|| _cachedLooterCrossMap != isCrossMap)
		{
			_cachedLooterHome = homeBasePos;
			_cachedLooterEnemy = enemyBasePos;
			_cachedLooterBank = targetBankPos;
			_cachedLooterTopFlank = isTopFlank;
			_cachedLooterCrossMap = isCrossMap;
			_cachedLooterRoute = isCrossMap
				? BuildCrossMapLooterRoute(homeBasePos, enemyBasePos, IsAlly, isTopFlank, targetBankPos)
				: BuildLooterRoute(homeBasePos, enemyBasePos, dirOut, isTopFlank, targetBankPos);
		}
		Vector2[] route = _cachedLooterRoute;
		int lastIdx = route.Length - 1;
		float clampMinX = Mathf.Min(homeBasePos.X, enemyBasePos.X);
		float clampMaxX = Mathf.Max(homeBasePos.X, enemyBasePos.X);
		float clampMinY = Mathf.Min(homeBasePos.Y, enemyBasePos.Y);
		float clampMaxY = Mathf.Max(homeBasePos.Y, enemyBasePos.Y);
		for (int i = 0; i < route.Length; i++)
		{
			clampMinX = Mathf.Min(clampMinX, route[i].X);
			clampMaxX = Mathf.Max(clampMaxX, route[i].X);
			clampMinY = Mathf.Min(clampMinY, route[i].Y);
			clampMaxY = Mathf.Max(clampMaxY, route[i].Y);
		}
		if (targetBankPos.HasValue)
		{
			clampMinX = Mathf.Min(clampMinX, targetBankPos.Value.X);
			clampMaxX = Mathf.Max(clampMaxX, targetBankPos.Value.X);
			clampMinY = Mathf.Min(clampMinY, targetBankPos.Value.Y);
			clampMaxY = Mathf.Max(clampMaxY, targetBankPos.Value.Y);
		}
		clampMinX -= 360f;
		clampMaxX += 360f;
		clampMinY -= 320f;
		clampMaxY += 320f;

		// Chiều sâu 2.5D được đồng bộ chính xác theo toạ độ chân trong SyncDepthZ()
		SyncDepthZ();

		switch (CurrentLooterPhase)
		{
			case LooterPhase.HidingInBush:
			{
				float hideFace = route.Length > 1 ? (route[1].X - route[0].X) : dirOut;
				SetFacing(Mathf.Abs(hideFace) > 12f ? hideFace : dirOut);
				if (_visualNode != null)
				{
					_visualNode.Rotation = Mathf.Lerp(_visualNode.Rotation, 0f, Mathf.Clamp(dt * 12f, 0f, 1f));
				}
				if (_sprite != null && _sprite.SpriteFrames != null && _sprite.SpriteFrames.HasAnimation("bush_hide"))
				{
					if (_sprite.Animation != "bush_hide") _sprite.Play("bush_hide");
				}
				else
				{
					PlayAnimIfChanged("walk");
				}
				_bushHideTimer += dt * slowFactor * hasteFactor;
				if (_bushHideTimer >= LooterUnitConfig.BushHideDurationSeconds)
				{
					CurrentLooterPhase = LooterPhase.SneakingOut;
					PlayAnimIfChanged("bush_walk", restart: true);
				}
				break;
			}

			case LooterPhase.SneakingOut:
			{
				PlayAnimIfChanged("bush_walk");
				float speed = MoveSpeed * moveSpeedMult * slowFactor * (1f + (_hasteTimer > 0.01f ? _hastePct * 0.45f : 0f));
				int targetIdx = Mathf.Clamp(_looterWaypointIdx, 1, lastIdx);
				Vector2 targetWp = route[targetIdx];

				MoveLooterAvoidingRocks(targetWp, speed, dt, dirOut, rockObstacles, clampMinX, clampMaxX, clampMinY, clampMaxY);

				if (GlobalPosition.DistanceTo(targetWp) <= 18f)
				{
					if (_looterWaypointIdx < lastIdx)
					{
						_looterWaypointIdx++;
					}
					else
					{
						GlobalPosition = route[lastIdx];
						CurrentLooterPhase = LooterPhase.StealingAtMarket;
						_isAttacking = true;
						_stealTimer = 0f;
						_hasTriggeredSteal = false;
						_defenderDetectDelay = LooterUnitConfig.DefenderDetectDelaySeconds;
						float stealFace = enemyBasePos.X - GlobalPosition.X;
						SetFacing(Mathf.Abs(stealFace) > 12f ? stealFace : dirOut);
						PlayAnimIfChanged("attack", restart: true);
						onRevealAtEnemyBase?.Invoke();
					}
				}
				break;
			}

			case LooterPhase.StealingAtMarket:
			{
				float stealFace = enemyBasePos.X - GlobalPosition.X;
				SetFacing(Mathf.Abs(stealFace) > 12f ? stealFace : dirOut);
				if (_visualNode != null)
				{
					_visualNode.Rotation = Mathf.Lerp(_visualNode.Rotation, 0f, Mathf.Clamp(dt * 14f, 0f, 1f));
				}
				_stealTimer += dt * slowFactor * hasteFactor;

				if (!_hasTriggeredSteal && _stealTimer >= LooterUnitConfig.StealHitMomentSeconds)
				{
					_hasTriggeredSteal = true;
					int lootCash = LooterUnitConfig.BaseStealCashAmount + (UnitLevel - 1) * LooterUnitConfig.BonusStealCashPerLevel;
					CarriedLootCash = lootCash;
					float weakenAtkFactor = 1f - (_weakenTimer > 0.01f ? _weakenPct : 0f);
					int scratchDmg = Mathf.Max(5, Mathf.RoundToInt(BaseDamage * damageMult * weakenAtkFactor * LooterUnitConfig.MarketScratchDamageMultiplier));
					onStealFromEnemyBase?.Invoke(lootCash, LooterUnitConfig.DrainMarketAmmoAmount, scratchDmg);
				}

				if (_stealTimer >= LooterUnitConfig.StealActionSeconds)
				{
					_isAttacking = false;
					CurrentLooterPhase = LooterPhase.EscapingHome;
					_looterWaypointIdx = lastIdx - 1;
					float escFace = lastIdx > 0 ? (route[lastIdx - 1].X - GlobalPosition.X) : -dirOut;
					SetFacing(Mathf.Abs(escFace) > 12f ? escFace : -dirOut);
					PlayAnimIfChanged("run", restart: true);
				}
				break;
			}

			case LooterPhase.EscapingHome:
			{
				float speed = MoveSpeed * LooterUnitConfig.EscapeSpeedMultiplier * moveSpeedMult * slowFactor * (1f + (_hasteTimer > 0.01f ? _hastePct * 0.45f : 0f));
				int targetIdx = Mathf.Clamp(_looterWaypointIdx, 0, lastIdx - 1);
				Vector2 targetWp = route[targetIdx];

				MoveLooterAvoidingRocks(targetWp, speed, dt, -dirOut, rockObstacles, clampMinX, clampMaxX, clampMinY, clampMaxY, allowVerticalWalkAnim: isCrossMap);

				if (GlobalPosition.DistanceTo(targetWp) <= 18f)
				{
					if (_looterWaypointIdx > 0)
					{
						_looterWaypointIdx--;
					}
					else
					{
						int delivered = CarriedLootCash;
						CarriedLootCash = 0;
						onDepositLootAtHome?.Invoke(delivered);
						FinishLooterTripAtHome();
					}
				}
				break;
			}

			case LooterPhase.CompletedAtHome:
				break;
		}
	}

	/// <summary>
	/// Kết thúc gọn chuyến cướp duy nhất khi Tý Chuột ôm bát xu vàng chạy về tới hông Chợ nhà:
	/// nộp tiền xong sẽ bước khuất mượt vào trong Chợ và giải phóng node (KHÔNG đi tiếp chuyến 2).
	/// </summary>
	private void FinishLooterTripAtHome()
	{
		if (IsDead || CurrentLooterPhase == LooterPhase.CompletedAtHome) return;
		CurrentLooterPhase = LooterPhase.CompletedAtHome;
		IsDead = true;
		if (_hpBar != null) _hpBar.Visible = false;
		if (_nameLabel != null) _nameLabel.Visible = false;
		if (_statusIconRow != null) _statusIconRow.Visible = false;

		var tw = CreateTween().SetParallel(true);
		tw.TweenProperty(this, "modulate:a", 0f, 0.34f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.TweenProperty(this, "position:y", Position.Y + (_flankSide < 0f ? 28f : -28f), 0.34f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		tw.Chain().TweenCallback(Callable.From(QueueFree));
	}

	public static Vector2 GetCrossMapLooterStartPos(Vector2 homeBasePos, Vector2 enemyBasePos, bool isTopFlank)
	{
		bool homeIsVert = Mathf.Abs(homeBasePos.Y) > Mathf.Abs(homeBasePos.X) + 200f;
		bool enemyIsVert = Mathf.Abs(enemyBasePos.Y) > Mathf.Abs(enemyBasePos.X) + 200f;

		if (homeIsVert)
		{
			float hSignY = homeBasePos.Y < 0f ? -1f : 1f;
			float sideX = !enemyIsVert
				? (enemyBasePos.X >= 0f ? 360f : -360f)
				: (isTopFlank ? 360f : -360f);
			return new Vector2(sideX, homeBasePos.Y - hSignY * 220f);
		}

		float hSignX = homeBasePos.X < 0f ? -1f : 1f;
		float startY = enemyIsVert
			? (enemyBasePos.Y < 0f ? -360f : 360f)
			: (isTopFlank ? -380f : 380f);
		return new Vector2(homeBasePos.X - hSignX * 60f, startY);
	}

	private static Vector2[] BuildCrossMapLooterRoute(Vector2 homeBasePos, Vector2 enemyBasePos, bool isAlly, bool isTopFlank, Vector2? targetBankPos)
	{
		bool homeIsVert = Mathf.Abs(homeBasePos.Y) > Mathf.Abs(homeBasePos.X) + 200f;
		bool enemyIsVert = Mathf.Abs(enemyBasePos.Y) > Mathf.Abs(enemyBasePos.X) + 200f;
		Vector2 startPt = GetCrossMapLooterStartPos(homeBasePos, enemyBasePos, isTopFlank);

		// 1. Ngang -> Ngang (Tây <-> Đông): đi cánh cỏ trên hoặc dưới thoáng sạch, áp sát ngay sạp mặt tiền Chợ địch (cách tâm Chợ ~190-290px, nằm trọn trong tầm Thủ Chợ!)
		if (!homeIsVert && !enemyIsVert)
		{
			float hSignX = homeBasePos.X < 0f ? -1f : 1f;
			float eSignX = enemyBasePos.X < 0f ? -1f : 1f;
			if (isTopFlank)
			{
				Vector2 stealPt = new(eSignX * 2040f, -145f);
				if (hSignX < 0f)
				{
					// Tây -> Đông (cánh trên NW -> NE)
					return new[]
					{
						startPt,
						new Vector2(-1540f, -560f),
						new Vector2(-860f, -960f),
						new Vector2(0f, -920f),
						new Vector2(1120f, -760f),
						new Vector2(1660f, -360f),
						stealPt
					};
				}
				// Đông -> Tây (cánh trên NE -> NW)
				return new[]
				{
					startPt,
					new Vector2(1660f, -360f),
					new Vector2(1120f, -760f),
					new Vector2(0f, -920f),
					new Vector2(-860f, -960f),
					new Vector2(-1540f, -560f),
					stealPt
				};
			}
			else
			{
				Vector2 stealPt = new(eSignX * 2040f, 265f);
				if (hSignX < 0f)
				{
					// Tây -> Đông (cánh dưới SW -> SE)
					return new[]
					{
						startPt,
						new Vector2(-1120f, 760f),
						new Vector2(0f, 920f),
						new Vector2(860f, 960f),
						new Vector2(1540f, 560f),
						stealPt
					};
				}
				// Đông -> Tây (cánh dưới SE -> SW)
				return new[]
				{
					startPt,
					new Vector2(1540f, 560f),
					new Vector2(860f, 960f),
					new Vector2(0f, 920f),
					new Vector2(-1120f, 760f),
					stealPt
				};
			}
		}

		// 2. Ngang -> Dọc (Tây -> Nam, Tây -> Bắc, Đông -> Bắc, Đông -> Nam):
		// Đi thẳng qua đúng 1 góc phần tư cỏ giữa hai Chợ (KHÔNG BAO GIỜ quay ngược vào Ngã Tư (0,0)!),
		// luân phiên vòng cỏ trong / vòng cỏ ngoài và áp sát ngay sạp mặt tiền Chợ địch (~244px từ tâm Chợ).
		if (!homeIsVert && enemyIsVert)
		{
			float hSignX = homeBasePos.X < 0f ? -1f : 1f;
			float eSignY = enemyBasePos.Y < 0f ? -1f : 1f;
			Vector2 stealPt = new(hSignX * 210f, enemyBasePos.Y - eSignY * 124f);
			if (isTopFlank)
			{
				return new[]
				{
					startPt,
					new Vector2(hSignX * 1660f, eSignY * 640f),
					new Vector2(hSignX * 1140f, eSignY * 960f),
					new Vector2(hSignX * 640f, eSignY * 1340f),
					stealPt
				};
			}
			return new[]
			{
				startPt,
				new Vector2(hSignX * 1760f, eSignY * 860f),
				new Vector2(hSignX * 1320f, eSignY * 1320f),
				new Vector2(hSignX * 700f, eSignY * 1460f),
				stealPt
			};
		}

		// 3. Dọc -> Ngang (Bắc -> Đông, Bắc -> Tây, Nam -> Tây, Nam -> Đông):
		// Đi thẳng qua đúng 1 góc phần tư cỏ nối liền hai Chợ, áp sát ngay sạp mặt tiền Chợ Đông/Tây!
		if (homeIsVert && !enemyIsVert)
		{
			float hSignY = homeBasePos.Y < 0f ? -1f : 1f;
			float eSignX = enemyBasePos.X < 0f ? -1f : 1f;
			Vector2 stealPt = new(eSignX * 2040f, hSignY < 0f ? -145f : 265f);
			if (isTopFlank)
			{
				return new[]
				{
					startPt,
					new Vector2(eSignX * 640f, hSignY * 1340f),
					new Vector2(eSignX * 1140f, hSignY * 960f),
					new Vector2(eSignX * 1660f, hSignY * 640f),
					new Vector2(eSignX * 1760f, hSignY * 320f),
					stealPt
				};
			}
			return new[]
			{
				startPt,
				new Vector2(eSignX * 700f, hSignY * 1460f),
				new Vector2(eSignX * 1320f, hSignY * 1320f),
				new Vector2(eSignX * 1760f, hSignY * 860f),
				new Vector2(eSignX * 1840f, hSignY * 380f),
				stealPt
			};
		}

		// 4. Dọc -> Dọc (Bắc <-> Nam): vòng cánh cỏ Đông (X=+1240) hoặc Tây (X=-1240) tránh xa hoàn toàn Ngã Tư (0,0)
		{
			float hSignY = homeBasePos.Y < 0f ? -1f : 1f;
			float eSignY = enemyBasePos.Y < 0f ? -1f : 1f;
			float flankX = isTopFlank ? 1f : -1f;
			Vector2 stealPt = new(flankX * 210f, enemyBasePos.Y - eSignY * 124f);
			return new[]
			{
				startPt,
				new Vector2(flankX * 1160f, hSignY * 1020f),
				new Vector2(flankX * 1240f, 0f),
				new Vector2(flankX * 1160f, eSignY * 1020f),
				new Vector2(flankX * 640f, eSignY * 1380f),
				stealPt
			};
		}
	}

	private static Vector2[] BuildLooterRoute(Vector2 homeBasePos, Vector2 enemyBasePos, float dirOut, bool isTopFlank, Vector2? targetBankPos = null)
	{
		if (targetBankPos.HasValue)
		{
			// Map có khu chợ & Ngân Hàng riêng (map_1...):
			// Khống chế điểm cướp ngay sát cụm sạp đầu Chợ địch (tối đa +240px sau cổng) để nằm trong tầm Thủ Chợ & khung hình chiến đấu!
			Vector2 bank = targetBankPos.Value;
			bool bankTooDeep = Mathf.Abs(bank.X - enemyBasePos.X) > 420f;
			Vector2 stealPt = bankTooDeep
				? new Vector2(enemyBasePos.X + dirOut * 220f, enemyBasePos.Y + (isTopFlank ? -160f : 185f))
				: new Vector2(bank.X, bank.Y + 90f);
			float meadowY = isTopFlank ? (homeBasePos.Y - 460f) : (homeBasePos.Y + 340f);
			float entryY = isTopFlank ? (enemyBasePos.Y - 120f) : (enemyBasePos.Y + 150f);

			return new[]
			{
				new Vector2(homeBasePos.X - dirOut * 120f, meadowY),     // 0: Hông cổng nhà mình (xuất phát & về nộp tiền)
				new Vector2(homeBasePos.X + dirOut * 360f, meadowY),     // 1: Ra bãi cỏ ngoài đường chính
				new Vector2(enemyBasePos.X - dirOut * 360f, meadowY),    // 2: Lẻn dọc bãi cỏ sang sát cổng địch
				new Vector2(enemyBasePos.X - dirOut * 40f, entryY),      // 3: Áp sát mép cổng Chợ địch
				stealPt                                                  // 4: Móc ngay sạp đầu Chợ / Ngân Hàng địch -> lộ diện & cướp!
			};
		}

		float sideY = isTopFlank ? LooterUnitConfig.TopMarketSideY : LooterUnitConfig.BottomMarketSideY;
		float wideY = isTopFlank ? LooterUnitConfig.TopWideMeadowY : LooterUnitConfig.BottomWideMeadowY;
		float rearOff = isTopFlank ? LooterUnitConfig.MarketRearSideOffsetX : LooterUnitConfig.BottomRearSideOffsetX;
		float homeRearX = homeBasePos.X - dirOut * rearOff;
		float enemyRearX = enemyBasePos.X + dirOut * rearOff;

		if (isTopFlank)
		{
			// Cánh TRÊN: toàn bộ các đoạn đều đi ngang hoặc đi xéo góc nhẹ <= 26° (tuyệt đối KHÔNG đi dọc 90°!),
			// né sạch cả RockNW_01 (1140,620) lẫn RockNE_01 (2860,740) và mái Chợ (Y=900..1404)!
			if (dirOut > 0f)
			{
				return new[]
				{
					new Vector2(homeRearX, sideY),                          // 0: Hông sau trên Chợ Ta (740, 760)
					new Vector2(1220f, LooterUnitConfig.TopRockBypassY),    // 1: Tiến ngang nhẹ dưới RockNW_01 (1220, 752)
					new Vector2(1740f, wideY),                              // 2: Đi xéo 26° lên bãi cỏ rộng phía trên (1740, 496)
					new Vector2(2160f, wideY),                              // 3: Lướt ngang bãi cỏ rộng giữa sân (2160, 496)
					new Vector2(2680f, LooterUnitConfig.TopRockBypassY),    // 4: Đi xéo 26° xuống hành lang trước RockNE_01 (2680, 752)
					new Vector2(enemyRearX, sideY)                          // 5: Tiến ngang áp sát hông sau trên Chợ Địch (3100, 760)
				};
			}
			return new[]
			{
				new Vector2(homeRearX, sideY),                              // 0: Hông sau trên Chợ Địch (3100, 760)
				new Vector2(2680f, LooterUnitConfig.TopRockBypassY),        // 1: Tiến ngang nhẹ dưới RockNE_01 (2680, 752)
				new Vector2(2160f, wideY),                                  // 2: Đi xéo 26° lên bãi cỏ rộng phía trên (2160, 496)
				new Vector2(1740f, wideY),                                  // 3: Lướt ngang bãi cỏ rộng giữa sân (1740, 496)
				new Vector2(1220f, LooterUnitConfig.TopRockBypassY),        // 4: Đi xéo 26° xuống hành lang trước RockNW_01 (1220, 752)
				new Vector2(enemyRearX, sideY)                              // 5: Tiến ngang áp sát hông sau trên Chợ Ta (740, 760)
			};
		}

		// Cánh DƯỚI: đi xéo mượt góc ~35° (KHÔNG đi dọc 90°!), vòng hoàn toàn bên dưới cả 3 tảng đá (1520/1620/1660)!
		if (dirOut > 0f)
		{
			return new[]
			{
				new Vector2(homeRearX, sideY),                              // 0: Hông sau dưới Chợ Ta (680, 1480)
				new Vector2(1080f, wideY),                                  // 1: Đi xéo 35° xuống dưới RockSW_01 (1080, 1765)
				new Vector2(2800f, wideY),                                  // 2: Chạy ngang rộng bên dưới mọi tảng đá (2800, 1765)
				new Vector2(enemyRearX, sideY)                              // 3: Đi xéo 35° vượt phải RockSE_01 lên hông sau Chợ Địch (3160, 1480)
			};
		}
		return new[]
		{
			new Vector2(homeRearX, sideY),                                  // 0: Hông sau dưới Chợ Địch (3160, 1480)
			new Vector2(2800f, wideY),                                      // 1: Đi xéo 35° xuống dưới RockSE_01 (2800, 1765)
			new Vector2(1080f, wideY),                                      // 2: Chạy ngang rộng bên dưới mọi tảng đá (1080, 1765)
			new Vector2(enemyRearX, sideY)                                  // 3: Đi xéo 35° lên hông sau Chợ Ta (680, 1480)
		};
	}

	private void MoveLooterAvoidingRocks(Vector2 targetWp, float speed, float dt, float fallbackFacing, System.Collections.Generic.IReadOnlyList<Vector2> rockObstacles, float minX, float maxX, float minY, float maxY, bool allowVerticalWalkAnim = false)
	{
		Vector2 toTarget = targetWp - GlobalPosition;
		float dist = toTarget.Length();
		if (dist <= 0.5f) return;

		Vector2 desiredDir = toTarget / dist;
		Vector2 steer = desiredDir;

		// Lực né mượt tự động nếu có bất kỳ tảng đá nào nằm gần đường di chuyển (đo theo vị trí CHÂN = Position.Y + 96)
		if (rockObstacles != null)
		{
			Vector2 feetPos = new(GlobalPosition.X, GlobalPosition.Y + 96f);
			float avoidR = LooterUnitConfig.ObstacleAvoidRadius;
			for (int i = 0; i < rockObstacles.Count; i++)
			{
				Vector2 rock = rockObstacles[i];
				Vector2 away = feetPos - rock;
				float d = away.Length();
				if (d > 0.1f && d < avoidR)
				{
					float push = (1f - d / avoidR) * 2.1f;
					steer += (away / d) * push;
				}
			}
		}

		Vector2 moveDir = steer.LengthSquared() > 0.001f ? steer.Normalized() : desiredDir;
		float step = Mathf.Min(dist, speed * dt);
		Vector2 nextPos = GlobalPosition + moveDir * step;

		// Giữ an toàn bên trong vùng bản đồ hiện tại (tính động theo route để hỗ trợ cả map 1v1 lẫn map 2v2 tâm 0,0)
		nextPos.X = Mathf.Clamp(nextPos.X, minX, maxX);
		nextPos.Y = Mathf.Clamp(nextPos.Y, minY, maxY);
		GlobalPosition = nextPos;

		if (allowVerticalWalkAnim && _sprite?.SpriteFrames != null && _sprite.SpriteFrames.HasAnimation("walk_up") && _sprite.SpriteFrames.HasAnimation("walk_down"))
		{
			float ax = Mathf.Abs(moveDir.X);
			float ay = Mathf.Abs(moveDir.Y);
			if (_walkDirMode == 0 && ay > ax * 1.15f && ay > 0.42f)
			{
				_walkDirMode = moveDir.Y < 0f ? 1 : 2;
			}
			else if (_walkDirMode != 0 && ax > ay * 1.2f)
			{
				_walkDirMode = 0;
			}
			else if (_walkDirMode != 0 && ay > 0.25f)
			{
				_walkDirMode = moveDir.Y < 0f ? 1 : 2;
			}

			if (_walkDirMode != 0)
			{
				if (_turnFlipTween != null && _turnFlipTween.IsValid()) _turnFlipTween.Kill();
				_turnFlipTween = null;
				if (_visualNode != null)
				{
					_visualNode.Scale = Vector2.One;
					_visualNode.Rotation = Mathf.Lerp(_visualNode.Rotation, 0f, Mathf.Clamp(dt * 12f, 0f, 1f));
				}
				_sprite.SpeedScale = 1.45f;
				PlayAnimIfChanged(_walkDirMode == 1 ? "walk_up" : "walk_down");
				return;
			}
			_sprite.SpeedScale = 1.0f;
			PlayAnimIfChanged("run");
		}

		if (Mathf.Abs(moveDir.X) > 0.12f) SetFacing(moveDir.X);
		else SetFacing(fallbackFacing);

		// Nghiêng nhẹ góc thân (±3°) theo độ dốc xéo để di chuyển trên cỏ có cảm giác chạy xéo mượt tự nhiên
		if (_visualNode != null)
		{
			float targetTilt = Mathf.Clamp(moveDir.Y * _currentFacingSign * 0.055f, -0.055f, 0.055f);
			_visualNode.Rotation = Mathf.Lerp(_visualNode.Rotation, targetTilt, Mathf.Clamp(dt * 10f, 0f, 1f));
		}
	}

	private void SetFacing(float dirX)
	{
		if (_visualNode == null) return;
		float nextSign = dirX >= 0f ? 1f : -1f;
		bool tweenRunning = _turnFlipTween != null && _turnFlipTween.IsValid() && _turnFlipTween.IsRunning();
		if (Mathf.IsEqualApprox(nextSign, _currentFacingSign))
		{
			if (!tweenRunning)
			{
				_turnFlipTween = null;
				_visualNode.Scale = new Vector2(_currentFacingSign, 1f);
			}
			return;
		}

		// Hiệu ứng xoay người mượt (0.14s) thay vì giật lật tức thì khi quay đầu
		_currentFacingSign = nextSign;
		if (_turnFlipTween != null && _turnFlipTween.IsValid()) _turnFlipTween.Kill();
		_turnFlipTween = CreateTween();
		_turnFlipTween.TweenProperty(_visualNode, "scale:x", 0.08f * -nextSign, 0.06f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		_turnFlipTween.TweenProperty(_visualNode, "scale:x", nextSign, 0.08f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	private void PlayAnimIfChanged(string animName, bool restart = false)
	{
		if (_sprite == null || _sprite.SpriteFrames == null) return;
		if (!_sprite.SpriteFrames.HasAnimation(animName))
		{
			animName = (animName == "run" || animName == "bush_walk" || animName == "bush_hide") && _sprite.SpriteFrames.HasAnimation("walk")
				? "walk"
				: animName;
		}
		if (!_sprite.SpriteFrames.HasAnimation(animName)) return;
		if (restart || _sprite.Animation != animName || !_sprite.IsPlaying())
		{
			_sprite.Play(animName);
		}
	}

	private void PlayVerticalAttackLunge(float dirY)
	{
		if (_visualNode == null || IsDead) return;
		if (_verticalLungeTween != null && _verticalLungeTween.IsValid()) _verticalLungeTween.Kill();
		_visualNode.Position = Vector2.Zero;
		_visualNode.Scale = Vector2.One;
		_visualNode.Rotation = 0f;
		float swingSign = (CharacterId % 2 == 0 ? 1f : -1f) * (dirY >= 0f ? 1f : -1f);
		_verticalLungeTween = CreateTween();
		_verticalLungeTween.TweenProperty(_visualNode, "position:y", -dirY * 5f, 0.06f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		_verticalLungeTween.Parallel().TweenProperty(_visualNode, "rotation", -swingSign * 0.10f, 0.06f);
		_verticalLungeTween.TweenProperty(_visualNode, "position:y", dirY * 14f, 0.08f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		_verticalLungeTween.Parallel().TweenProperty(_visualNode, "rotation", swingSign * 0.13f, 0.08f);
		_verticalLungeTween.TweenProperty(_visualNode, "position:y", 0f, 0.14f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		_verticalLungeTween.Parallel().TweenProperty(_visualNode, "rotation", 0f, 0.14f);

		// Vệt vung đòn 2D định hướng lên/xuống cho các nhân vật tạm chưa có sprite attack_down riêng
		Color slashColor = CharacterId switch
		{
			1 => new Color(0.45f, 0.92f, 1.0f, 0.92f),
			2 => new Color(1.0f, 0.72f, 0.88f, 0.92f),
			3 => new Color(1.0f, 0.56f, 0.24f, 0.95f),
			_ => new Color(1.0f, 0.92f, 0.55f, 0.90f)
		};
		var arc = new VerticalSwingArcNode(dirY >= 0f, slashColor)
		{
			Position = new Vector2(0f, dirY >= 0f ? 32f : -26f),
			ZIndex = 2
		};
		_rig?.AddChild(arc);
	}

	private sealed partial class VerticalSwingArcNode : Node2D
	{
		private readonly bool _downward;
		private readonly Color _color;
		private float _elapsed = 0f;
		private const float Duration = 0.22f;

		public VerticalSwingArcNode(bool downward, Color color)
		{
			_downward = downward;
			_color = color;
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
			float alpha = (1f - t) * (1f - t);
			float radius = Mathf.Lerp(34f, 56f, t);
			float startAngle = _downward ? Mathf.DegToRad(24f) : Mathf.DegToRad(204f);
			float endAngle = _downward ? Mathf.DegToRad(156f) : Mathf.DegToRad(336f);
			DrawArc(Vector2.Zero, radius, startAngle, endAngle, 16, new Color(_color.R, _color.G, _color.B, _color.A * alpha), Mathf.Lerp(10f, 3f, t), true);
			DrawArc(Vector2.Zero, radius * 0.88f, startAngle + 0.14f, endAngle - 0.14f, 14, new Color(1f, 1f, 1f, 0.85f * alpha), Mathf.Lerp(4.5f, 1.5f, t), true);
		}
	}

	private void PlayDesiredMovementOrAttackAnim()
	{
		if (IsLooter)
		{
			string target = CurrentLooterPhase switch
			{
				LooterPhase.HidingInBush => "bush_hide",
				LooterPhase.SneakingOut => "bush_walk",
				LooterPhase.StealingAtMarket => "attack",
				LooterPhase.EscapingHome => "run",
				_ => "walk"
			};
			PlayAnimIfChanged(target);
			return;
		}
		if (_isAttacking)
		{
			if (_attackDirMode != 0)
			{
				if (_visualNode != null) _visualNode.Scale = Vector2.One;
				PlayAnimIfChanged(GetVerticalAttackAnimName(_attackDirMode));
				return;
			}
			if (_visualNode != null) SetFacing(_currentFacingSign);
			PlayAnimIfChanged("attack");
		}
		else
		{
			string walkAnim = GetActiveWalkAnimName();
			if (_visualNode != null)
			{
				if (_walkDirMode != 0) _visualNode.Scale = Vector2.One;
				else SetFacing(_currentFacingSign);
			}
			PlayAnimIfChanged(walkAnim);
		}
	}

	public int TakeDamage(int rawDamage, float damageTakenMultiplier = 1.0f)
	{
		if (IsDead) return 0;

		float armorBreakMult = _weakenTimer > 0.01f ? (1f + _weakenPct * 0.65f) : 1f;
		float trayGuardMult = IsTrayGuardActive ? (1f - TankUnitConfig.GuardDamageReductionPct) : 1f;
		float mitigation = 100f / (100f + Mathf.Max(0, Defense));
		int finalDmg = Mathf.Max(4, Mathf.RoundToInt(rawDamage * mitigation * damageTakenMultiplier * armorBreakMult * trayGuardMult));
		CurrentHp = Mathf.Max(0, CurrentHp - finalDmg);
		if (_hpBar != null) _hpBar.Value = CurrentHp;
		SyncCompactHpBarVisibility();

		if (_sprite != null)
		{
			_sprite.SelfModulate = new Color(1.55f, 0.72f, 0.72f, 1f);
			_hitFlashTimer = 0.12f;
			if (CurrentHp > 0 && !IsFrozen)
			{
				if (_hitRecoilTween != null && _hitRecoilTween.IsValid()) _hitRecoilTween.Kill();
				_sprite.Scale = new Vector2(_spriteBaseScale.X * 1.055f, _spriteBaseScale.Y * 0.935f);
				_hitRecoilTween = CreateTween();
				_hitRecoilTween.TweenProperty(_sprite, "scale", _spriteBaseScale, 0.11f)
					.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
			}
		}

		if (CurrentHp <= 0)
		{
			Die();
		}
		else
		{
			TryActivateTankTrayGuard();
		}
		return finalDmg;
	}

	private int TakeTrueDotDamage(int amount, bool nonLethal = false)
	{
		if (IsDead || amount <= 0) return 0;
		CurrentHp = Mathf.Max(nonLethal ? 1 : 0, CurrentHp - amount);
		if (_hpBar != null) _hpBar.Value = CurrentHp;
		SyncCompactHpBarVisibility();
		if (CurrentHp <= 0)
		{
			Die();
		}
		else
		{
			TryActivateTankTrayGuard();
		}
		return amount;
	}

	public int HealPercent(float fraction)
	{
		if (IsDead) return 0;
		int amount = Mathf.Max(1, Mathf.RoundToInt(MaxHp * fraction));
		int prev = CurrentHp;
		CurrentHp = Mathf.Min(MaxHp, CurrentHp + amount);
		if (_hpBar != null) _hpBar.Value = CurrentHp;
		SyncCompactHpBarVisibility();

		if (_sprite != null)
		{
			_sprite.SelfModulate = new Color(0.70f, 1.55f, 0.85f, 1f);
			_hitFlashTimer = 0.22f;
		}
		return CurrentHp - prev;
	}

	public void ApplyKnockback(float pushDeltaX, float minX, float maxX)
	{
		if (IsDead) return;
		if (FollowsLaneCurve)
		{
			AdvancePathByPixels(-Mathf.Abs(pushDeltaX));
			return;
		}
		float targetX = Mathf.Clamp(GlobalPosition.X + pushDeltaX, minX, maxX);
		var tw = CreateTween();
		tw.TweenProperty(this, "global_position:x", targetX, 0.24f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
	}

	/// <summary>
	/// Đẩy lùi hoặc hút theo vector 2D (dùng cho kỹ năng AOE của Boss VIP trên bản đồ Ngã Tư 4 hướng).
	/// Tự đồng bộ lại tiến độ đường đi nếu quân đang bám lane curve để không bị giật ngược về vị trí cũ.
	/// </summary>
	public void ApplyRadialDisplacement(Vector2 delta)
	{
		if (IsDead || delta.LengthSquared() < 1f) return;
		GlobalPosition += delta;
		if (FollowsLaneCurve)
		{
			ProjectPathProgressToCurrentPos();
		}
		if (_sprite != null)
		{
			_sprite.SelfModulate = new Color(1.35f, 1.05f, 0.78f, 1f);
			_hitFlashTimer = Mathf.Max(_hitFlashTimer, 0.14f);
		}
	}

	private void Die()
	{
		if (IsDead) return;
		AudioManager.Instance?.PlaySfx("poof", -15f, 0.10f);
		IsDead = true;
		if (_hpBar != null) _hpBar.Visible = false;
		if (_nameLabel != null) _nameLabel.Visible = false;
		if (_statusIconRow != null) _statusIconRow.Visible = false;
		if (_iceShellSprite != null) _iceShellSprite.Visible = false;
		if (_statusOverlay != null) _statusOverlay.Visible = false;
		if (_sprite != null)
		{
			_sprite.Material = null;
			_sprite.SpeedScale = 1.0f;
		}
		if (_statusMat != null)
		{
			_statusMat.SetShaderParameter("freeze_progress", 0f);
			_statusMat.SetShaderParameter("chill_amount", 0f);
			_statusMat.SetShaderParameter("weaken_amount", 0f);
		}

		bool hasDieAnim = _sprite != null && _sprite.SpriteFrames != null && _sprite.SpriteFrames.HasAnimation("die");
		if (hasDieAnim)
		{
			_sprite.Play("die");
		}
		else if (_sprite != null)
		{
			_sprite.Pause();
			var fallTw = CreateTween().SetParallel(true);
			fallTw.TweenProperty(_sprite, "rotation", IsAlly ? -1.18f : 1.18f, 0.34f)
				.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
			fallTw.TweenProperty(_sprite, "position:y", _sprite.Position.Y + 42f, 0.34f)
				.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
		}

		var tw = CreateTween();
		tw.TweenInterval(hasDieAnim ? 0.85f : 0.32f);
		tw.TweenProperty(this, "modulate:a", 0f, 0.28f);
		tw.TweenCallback(Callable.From(QueueFree));
	}

	private static Label CreateTeamNameLabel(string name, bool isAlly)
	{
		var lbl = new Label
		{
			Name = "TeamNameLabel",
			Text = name,
			Position = new Vector2(-118f, -138f),
			Size = new Vector2(236f, 26f),
			HorizontalAlignment = HorizontalAlignment.Center,
			ZIndex = 10
		};
		if (OrcishFont != null) lbl.AddThemeFontOverride("font", OrcishFont);
		lbl.AddThemeFontSizeOverride("font_size", 18);
		lbl.AddThemeColorOverride("font_color", isAlly
			? new Color(0.36f, 0.86f, 1.0f, 1f)
			: new Color(1.0f, 0.36f, 0.34f, 1f));
		lbl.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.03f, 0.02f, 0.94f));
		lbl.AddThemeConstantOverride("outline_size", 4);
		return lbl;
	}

	private static readonly StyleBoxFlat SharedHpBgStyle = new()
	{
		BgColor = new Color(0.08f, 0.05f, 0.05f, 0.86f),
		CornerRadiusTopLeft = 3,
		CornerRadiusTopRight = 3,
		CornerRadiusBottomRight = 3,
		CornerRadiusBottomLeft = 3
	};

	private static readonly StyleBoxFlat SharedHpFillAllyStyle = new()
	{
		BgColor = new Color(0.22f, 0.76f, 1.0f, 1f),
		CornerRadiusTopLeft = 3,
		CornerRadiusTopRight = 3,
		CornerRadiusBottomRight = 3,
		CornerRadiusBottomLeft = 3
	};

	private static readonly StyleBoxFlat SharedHpFillEnemyStyle = new()
	{
		BgColor = new Color(0.98f, 0.30f, 0.28f, 1f),
		CornerRadiusTopLeft = 3,
		CornerRadiusTopRight = 3,
		CornerRadiusBottomRight = 3,
		CornerRadiusBottomLeft = 3
	};

	private static void StyleHealthBar(ProgressBar bar, bool isAlly)
	{
		bar.AddThemeStyleboxOverride("background", SharedHpBgStyle);
		bar.AddThemeStyleboxOverride("fill", isAlly ? SharedHpFillAllyStyle : SharedHpFillEnemyStyle);
		bar.OffsetLeft = -34f;
		bar.OffsetRight = 34f;
		bar.OffsetTop = -110f;
		bar.OffsetBottom = -102f;
	}

	private sealed partial class UnitFootShadow : Node2D
	{
		public BattleUnit Unit { get; init; }

		public override void _Draw()
		{
			DrawSetTransform(new Vector2(0f, 96f), 0f, new Vector2(1f, 0.34f));
			DrawCircle(Vector2.Zero, 34f, new Color(0.05f, 0.03f, 0.02f, 0.24f));
			if (Unit.OwnerSlot < 0) return;
			Color ring = !Unit.IsAlly ? new Color(1.0f, 0.36f, 0.28f, 0.8f)
				: Unit.IsLocalPlayerOwned ? new Color(0.20f, 0.78f, 1.0f, 0.9f)
				: new Color(0.28f, 0.95f, 0.56f, 0.9f);
			DrawArc(Vector2.Zero, 39f, 0f, Mathf.Tau, 48, ring, 3f, true);
		}
	}

	/// <summary>
	/// Hiệu ứng tinh thể băng nhọn mọc dâng từ chân lên khi Đóng Băng + làn hơi lạnh mờ quanh gót chân + vệt khói tím Mắm Tôm.
	/// </summary>
	private sealed partial class UnitStatusOverlay : Node2D
	{
		private const int FrostSpikes = 8;
		private readonly Vector2[] _frostPoly = new Vector2[FrostSpikes * 2];
		private readonly Vector2[] _frostOutline = new Vector2[FrostSpikes * 2 + 1];
		private readonly Vector2[] _leftShard = new Vector2[5];
		private readonly Vector2[] _leftShardLine = new Vector2[4];
		private readonly Vector2[] _midShard = new Vector2[5];
		private readonly Vector2[] _rightShard = new Vector2[5];
		private readonly Vector2[] _rightShardLine = new Vector2[4];
		private readonly Vector2[] _curl = new Vector2[3];
		private bool _frostGeomInitialized = false;

		private void EnsureFrostGeometry()
		{
			if (_frostGeomInitialized) return;
			_frostGeomInitialized = true;
			for (int i = 0; i < FrostSpikes * 2; i++)
			{
				float a = (Mathf.Tau / (FrostSpikes * 2)) * i + 0.2f;
				float r = (i % 2 == 0)
					? (46f + 7f * Mathf.Sin(i * 1.9f))
					: (24f + 4f * Mathf.Cos(i * 2.3f));
				_frostPoly[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
				_frostOutline[i] = _frostPoly[i];
			}
			_frostOutline[FrostSpikes * 2] = _frostPoly[0];
		}
		private float _freezeProgress;
		private bool _slowed;
		private bool _weakened;
		private bool _trayGuarded;
		private float _facingSign = 1f;
		private bool _hasIceShellSprite;
		private float _animTime;

		public void SyncState(float freezeProgress, bool slowed, bool weakened, bool trayGuarded, float facingSign, bool hasIceShellSprite, float dt)
		{
			bool any = freezeProgress > 0.01f || slowed || weakened || trayGuarded;
			bool changed = !Mathf.IsEqualApprox(_freezeProgress, freezeProgress) || _slowed != slowed || _weakened != weakened || _trayGuarded != trayGuarded;
			_freezeProgress = freezeProgress;
			_slowed = slowed;
			_weakened = weakened;
			_trayGuarded = trayGuarded;
			_facingSign = facingSign >= 0f ? 1f : -1f;
			_hasIceShellSprite = hasIceShellSprite;

			if (any)
			{
				_animTime += dt;
				QueueRedraw();
			}
			else if (changed)
			{
				QueueRedraw();
			}
		}

		public override void _Draw()
		{
			// 1. Mảng sương băng tinh thể góc cạnh dưới đế giày trên mặt đường (KHÔNG dùng hình tròn đơn giản)
			if (_slowed || _freezeProgress > 0.01f)
			{
				EnsureFrostGeometry();
				float frostAlpha = _freezeProgress > 0.01f ? 0.62f : (0.34f + 0.10f * Mathf.Sin(_animTime * 4f));
				DrawSetTransform(new Vector2(0f, 96f), 0f, new Vector2(1f, 0.42f));
				DrawColoredPolygon(_frostPoly, new Color(0.56f, 0.92f, 1.0f, frostAlpha * 0.46f));
				DrawPolyline(_frostOutline, new Color(0.84f, 0.99f, 1.0f, frostAlpha), 2.4f);
				DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
			}

			// 2. Fallback vẽ gai băng vector nếu chưa có sprite vfx_ice_crystal_shell.png (từ chân +98 lên đầu -98)
			if (_freezeProgress > 0.01f && !_hasIceShellSprite)
			{
				float baseY = 98f;
				float growH = 196f * _freezeProgress;
				Color iceFill = new Color(0.56f, 0.92f, 1.0f, 0.34f * _freezeProgress);
				Color iceEdge = new Color(0.88f, 0.99f, 1.0f, 0.92f * _freezeProgress);

				// Gai băng trái
				_leftShard[0] = new Vector2(-30f, baseY);
				_leftShard[1] = new Vector2(-36f, baseY - growH * 0.46f);
				_leftShard[2] = new Vector2(-18f, baseY - growH * 0.78f);
				_leftShard[3] = new Vector2(-8f, baseY - growH * 0.30f);
				_leftShard[4] = new Vector2(-4f, baseY);
				_leftShardLine[0] = _leftShard[0];
				_leftShardLine[1] = _leftShard[1];
				_leftShardLine[2] = _leftShard[2];
				_leftShardLine[3] = _leftShard[3];
				DrawColoredPolygon(_leftShard, iceFill);
				DrawPolyline(_leftShardLine, iceEdge, 2.2f);

				// Gai băng chính giữa mọc cao trùm qua đầu nhân vật
				_midShard[0] = new Vector2(-18f, baseY + 2f);
				_midShard[1] = new Vector2(-14f, baseY - growH * 0.76f);
				_midShard[2] = new Vector2(0f, baseY - growH);
				_midShard[3] = new Vector2(15f, baseY - growH * 0.72f);
				_midShard[4] = new Vector2(18f, baseY + 2f);
				DrawColoredPolygon(_midShard, iceFill);
				DrawPolyline(_midShard, iceEdge, 2.5f);

				// Gai băng phải
				_rightShard[0] = new Vector2(6f, baseY);
				_rightShard[1] = new Vector2(12f, baseY - growH * 0.38f);
				_rightShard[2] = new Vector2(26f, baseY - growH * 0.70f);
				_rightShard[3] = new Vector2(34f, baseY - growH * 0.34f);
				_rightShard[4] = new Vector2(28f, baseY);
				_rightShardLine[0] = _rightShard[1];
				_rightShardLine[1] = _rightShard[2];
				_rightShardLine[2] = _rightShard[3];
				_rightShardLine[3] = _rightShard[4];
				DrawColoredPolygon(_rightShard, iceFill);
				DrawPolyline(_rightShardLine, iceEdge, 2.2f);
			}

			// 3. Làn khói mùi tím uốn lượn nhẹ bốc từ chân/thân lên vai khi dính Mắm Tôm
			if (_weakened)
			{
				for (int i = 0; i < 2; i++)
				{
					float phase = (_animTime * 1.15f + i * 0.5f) % 1f;
					float sx = (i == 0 ? -24f : 24f);
					float sy = 56f - phase * 104f;
					float alpha = (1f - phase) * 0.78f;
					_curl[0] = new Vector2(sx - 5f, sy + 10f);
					_curl[1] = new Vector2(sx + Mathf.Sin(_animTime * 5f + i) * 7f, sy);
					_curl[2] = new Vector2(sx - Mathf.Sin(_animTime * 5f + i) * 6f, sy - 10f);
					DrawPolyline(_curl, new Color(0.76f, 0.34f, 0.98f, alpha), 3.2f);
				}
			}

			// 4. Vòng ánh thép xanh bạc khi Chú Tư kích hoạt "Chắn mâm!" (-30% sát thương)
			if (_trayGuarded)
			{
				float pulse = 0.62f + 0.24f * Mathf.Sin(_animTime * 7.5f);
				float frontAngle = _facingSign >= 0f ? 0f : Mathf.Pi;
				DrawSetTransform(new Vector2(0f, 96f), 0f, new Vector2(1f, 0.38f));
				DrawArc(Vector2.Zero, 48f, 0f, Mathf.Tau, 28, new Color(0.74f, 0.92f, 1.0f, pulse * 0.85f), 4.0f);
				DrawArc(Vector2.Zero, 40f, 0f, Mathf.Tau, 24, new Color(0.95f, 0.99f, 1.0f, pulse * 0.55f), 2.2f);
				DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
				DrawArc(new Vector2(_facingSign * 6f, -6f), 54f, frontAngle - 0.78f, frontAngle + 0.78f, 16, new Color(0.86f, 0.96f, 1.0f, pulse * 0.72f), 3.4f);
			}
		}
	}
}
