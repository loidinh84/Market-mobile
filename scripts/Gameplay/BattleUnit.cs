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
	public float PathProgress { get; private set; } = 0f;
	public bool UseDualLaneCurve { get; private set; } = false;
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
	private bool _reverseDirection;
	private bool FollowsLaneCurve => UseDualLaneCurve && !IsLooter;
	private float _centerRoadY = 1152f;
	private bool _isAttacking;

	// Trạng thái riêng cho vai trò Cướp Bóc / Đánh Vòng (Tý Chuột — móc bụi cỏ trốn đi rón rén, cướp đúng 1 chuyến!)
	private float _flankSide = -1f; // -1 = cánh cỏ rộng phía trên, +1 = cánh cỏ rộng phía dưới
	private Vector2[] _cachedLooterRoute;
	private Vector2 _cachedLooterHome;
	private Vector2 _cachedLooterEnemy;
	private Vector2? _cachedLooterBank;
	private bool _cachedLooterTopFlank;
	private int _looterWaypointIdx = 1;
	private float _bushHideTimer = 0f;
	private float _stealTimer = 0f;
	private bool _hasTriggeredSteal = false;
	private float _defenderDetectDelay = 0f;
	private float _currentFacingSign = 1f;
	private Tween _turnFlipTween;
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
	}

	public override void _ExitTree()
	{
		MapPropOccluder.UnregisterCharacter(this);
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

		MaxHp = Mathf.Max(60, Mathf.RoundToInt((profile?.Health ?? 250) * statMultiplier));
		CurrentHp = MaxHp;
		BaseDamage = Mathf.Max(8, Mathf.RoundToInt((profile?.Damage ?? 15) * statMultiplier));
		Defense = profile?.Defense ?? 15;

		MoveSpeed = IsLooter ? LooterUnitConfig.SneakMoveSpeed : (IsCryoController ? CryoUnitConfig.MoveSpeed : (IsAssassin ? AssassinUnitConfig.BaseMoveSpeed : (IsTank ? TankUnitConfig.MoveSpeed : (IsRanged ? 142f : 156f))));
		AttackRange = IsCryoController ? CryoUnitConfig.AttackRange : (IsAssassin ? AssassinUnitConfig.AttackRange : (IsRanged ? 285f : (IsTank ? TankUnitConfig.AttackRange : 104f)));
		AttackInterval = IsCryoController ? CryoUnitConfig.AttackInterval : (IsAssassin ? AssassinUnitConfig.AttackInterval : (IsTank ? TankUnitConfig.AttackInterval : (IsRanged ? 1.05f : 0.92f)));
		KillGoldReward = IsLooter ? 22 : (IsCryoController ? CryoUnitConfig.KillGoldReward : (IsAssassin ? AssassinUnitConfig.KillGoldReward : (IsTank ? TankUnitConfig.KillGoldReward : (IsRanged ? 22 : 16))));

		if (IsLooter)
		{
			CurrentLooterPhase = LooterPhase.HidingInBush;
			_looterWaypointIdx = 1;
			_bushHideTimer = 0f;
			CarriedLootCash = 0;
			_stealTimer = 0f;
			_hasTriggeredSteal = false;
			_defenderDetectDelay = 0f;
			_currentFacingSign = isAlly ? 1f : -1f;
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
				_hpBar.ZIndex = 24;
				_hpBar.ZAsRelative = false;
				_hpBarBaseY = _hpBar.Position.Y;
			}

			_nameLabel = CreateTeamNameLabel(FormatNameWithLevel(DisplayName, UnitLevel), isAlly);
			_nameLabel.ZIndex = 24;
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
					ZIndex = 7
				};
				_rig.AddChild(_iceShellSprite);
			}

			// Bóng tiếp đất mềm nằm phía sau đế giày (ZIndex = -1) giúp nhân vật bám mặt đường tự nhiên
			_footShadow = new UnitFootShadow { Name = "FootShadow", ZIndex = -1, Unit = this };
			_rig.AddChild(_footShadow);

			_statusOverlay = new UnitStatusOverlay { Name = "StatusOverlay", ZIndex = 8 };
			_rig.AddChild(_statusOverlay);
		}
	}

	private void BuildOverheadStatusIcons(Node2D rig)
	{
		_statusIconRow = new HBoxContainer
		{
			Name = "StatusIconsRow",
			Position = new Vector2(-64f, -166f),
			Size = new Vector2(128f, 24f),
			Alignment = BoxContainer.AlignmentMode.Center,
			ZIndex = 24,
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

		// Badge Tăng tốc (Trà đá)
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
		if (_sprite != null)
		{
			_sprite.SelfModulate = new Color(1.55f, 0.72f, 0.72f, 1f);
			_hitFlashTimer = 0.12f;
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
	public void ConfigureLanePath(Curve2D curve, int laneIndex, bool reverseDirection, float initialProgress = 0f, float lateralOffsetY = 0f)
	{
		LaneIndex = Mathf.Clamp(laneIndex, 0, 1);
		_laneCurve = curve;
		_laneLength = curve?.GetBakedLength() ?? 0f;
		_reverseDirection = reverseDirection;
		_lateralOffsetY = lateralOffsetY;
		UseDualLaneCurve = _laneLength > 0f && !IsLooter;
		PathProgress = 0f;
		if (FollowsLaneCurve) SetPathProgress(initialProgress);
	}

	private void SetPathProgress(float progress)
	{
		PathProgress = Mathf.Clamp(progress, 0f, 1f);
		float offset = (_reverseDirection ? 1f - PathProgress : PathProgress) * _laneLength;
		GlobalPosition = _laneCurve.SampleBaked(offset) + new Vector2(0f, _lateralOffsetY);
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
		int looterPhaseInt)
	{
		if (IsDead) return;

		Vector2 targetPos = new(targetX, targetY);
		if (FollowsLaneCurve)
		{
			float fraction = _laneCurve.GetClosestOffset(targetPos - new Vector2(0f, _lateralOffsetY)) / _laneLength;
			ApplyPathProgressSync(_reverseDirection ? 1f - fraction : fraction);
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

	public int StepStatusEffects(float dt)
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
				dotDealt = TakeTrueDotDamage(tickDmg);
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
			facingSign: IsAlly ? 1f : -1f,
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
		Action<int> onAttackEnemyBase)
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

		if (IsFrozen) return;

		float slowFactor = 1f - (_slowTimer > 0.01f ? _slowPct : 0f);
		float hasteFactor = (1f + (_hasteTimer > 0.01f ? _hastePct : 0f))
			* (1f + (IsInKillRush ? _killRushAtkBonusPct : 0f));
		float weakenAtkFactor = 1f - (_weakenTimer > 0.01f ? _weakenPct : 0f);

		if (_attackCooldown > 0f)
		{
			_attackCooldown = Mathf.Max(0f, _attackCooldown - dt * slowFactor * hasteFactor);
		}

		bool enemyUnitInRange = nearestEnemy != null
			&& !nearestEnemy.IsDead
			&& Mathf.Abs(nearestEnemy.GlobalPosition.X - GlobalPosition.X) <= AttackRange;

		float distToBase = IsAlly
			? (enemyBaseFrontX - GlobalPosition.X)
			: (GlobalPosition.X - enemyBaseFrontX);
		bool enemyBaseInRange = distToBase <= AttackRange;

		if (enemyUnitInRange || enemyBaseInRange)
		{
			if (!_isAttacking)
			{
				_isAttacking = true;
				if (_sprite != null && _sprite.SpriteFrames.HasAnimation("attack"))
				{
					_sprite.Play("attack");
				}
			}

			if (_attackCooldown <= 0f)
			{
				_attackCooldown = AttackInterval;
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
				if (_sprite != null && _sprite.SpriteFrames.HasAnimation("walk"))
				{
					_sprite.Play("walk");
				}
			}

			float dir = IsAlly ? 1f : -1f;
			float speedMult = moveSpeedMult * slowFactor
				* (1f + (_hasteTimer > 0.01f ? _hastePct * 0.45f : 0f))
				* (1f + (IsInKillRush ? _killRushMoveBonusPct : 0f));
			if (FollowsLaneCurve)
			{
				AdvancePathByPixels(MoveSpeed * speedMult * dt);
				return;
			}
			float nextX = GlobalPosition.X + dir * MoveSpeed * speedMult * dt;
			float nextY = Mathf.MoveToward(GlobalPosition.Y, _laneY, 90f * dt);
			GlobalPosition = new Vector2(nextX, nextY);
		}
	}

	public bool IsTargetableByUnit(BattleUnit attacker)
	{
		if (IsDead || attacker == null) return false;
		if (IsStealthed || CurrentLooterPhase == LooterPhase.CompletedAtHome) return false;
		if (IsLooter)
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
		Vector2? targetBankPos = null)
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
			|| _cachedLooterTopFlank != isTopFlank)
		{
			_cachedLooterHome = homeBasePos;
			_cachedLooterEnemy = enemyBasePos;
			_cachedLooterBank = targetBankPos;
			_cachedLooterTopFlank = isTopFlank;
			_cachedLooterRoute = BuildLooterRoute(homeBasePos, enemyBasePos, dirOut, isTopFlank, targetBankPos);
		}
		Vector2[] route = _cachedLooterRoute;
		int lastIdx = route.Length - 1;
		float clampMinX = 580f;
		float clampMaxX = 3260f;
		if (targetBankPos.HasValue)
		{
			clampMinX = Mathf.Min(Mathf.Min(homeBasePos.X, enemyBasePos.X), targetBankPos.Value.X) - 400f;
			clampMaxX = Mathf.Max(Mathf.Max(homeBasePos.X, enemyBasePos.X), targetBankPos.Value.X) + 400f;
		}

		// Giữ ZIndex = 0 để Node2D_Entities tự động Y-Sort tự nhiên với Nhà Chợ, tảng đá và quân Thủ Chợ
		ZIndex = 0;

		switch (CurrentLooterPhase)
		{
			case LooterPhase.HidingInBush:
			{
				SetFacing(dirOut);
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

				MoveLooterAvoidingRocks(targetWp, speed, dt, dirOut, rockObstacles, clampMinX, clampMaxX);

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
						SetFacing(-dirOut);
						PlayAnimIfChanged("attack", restart: true);
						onRevealAtEnemyBase?.Invoke();
					}
				}
				break;
			}

			case LooterPhase.StealingAtMarket:
			{
				SetFacing(-dirOut);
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
					SetFacing(-dirOut);
					PlayAnimIfChanged("run", restart: true);
				}
				break;
			}

			case LooterPhase.EscapingHome:
			{
				PlayAnimIfChanged("run");
				float speed = MoveSpeed * LooterUnitConfig.EscapeSpeedMultiplier * moveSpeedMult * slowFactor * (1f + (_hasteTimer > 0.01f ? _hastePct * 0.45f : 0f));
				int targetIdx = Mathf.Clamp(_looterWaypointIdx, 0, lastIdx - 1);
				Vector2 targetWp = route[targetIdx];

				MoveLooterAvoidingRocks(targetWp, speed, dt, -dirOut, rockObstacles, clampMinX, clampMaxX);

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

	private static Vector2[] BuildLooterRoute(Vector2 homeBasePos, Vector2 enemyBasePos, float dirOut, bool isTopFlank, Vector2? targetBankPos = null)
	{
		if (targetBankPos.HasValue)
		{
			// Map có khu chợ & Ngân Hàng riêng (map_1, map_2...):
			// 1. Xuất phát bên hông cổng nhà -> vòng qua bãi cỏ trên/dưới giữa sân -> luồn qua cổng địch vào trục đường chợ -> tới đúng cửa Ngân Hàng địch mới cướp!
			Vector2 bank = targetBankPos.Value;
			float meadowY = isTopFlank ? (homeBasePos.Y - 500f) : (homeBasePos.Y + 340f);
			float bankStealY = bank.Y + 90f;
			float marketStreetY = bankStealY + 40f;

			return new[]
			{
				new Vector2(homeBasePos.X - dirOut * 120f, meadowY),     // 0: Hông cổng nhà mình (xuất phát & về nộp tiền)
				new Vector2(homeBasePos.X + dirOut * 360f, meadowY),     // 1: Ra bãi cỏ ngoài đường chính
				new Vector2(enemyBasePos.X - dirOut * 360f, meadowY),    // 2: Lẻn dọc bãi cỏ sang sát cổng địch
				new Vector2(enemyBasePos.X + dirOut * 240f, marketStreetY), // 3: Lách qua cổng địch vào đường nội khu chợ địch
				new Vector2(bank.X, bankStealY)                          // 4: Đứng ngay trước cửa Ngân Hàng địch -> lộ diện & cướp!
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

	private void MoveLooterAvoidingRocks(Vector2 targetWp, float speed, float dt, float fallbackFacing, System.Collections.Generic.IReadOnlyList<Vector2> rockObstacles, float minX, float maxX)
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

		// Giữ an toàn bên trong vùng bản đồ hiện tại
		nextPos.X = Mathf.Clamp(nextPos.X, minX, maxX);
		nextPos.Y = Mathf.Clamp(nextPos.Y, 440f, 1860f);
		GlobalPosition = nextPos;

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
		if (Mathf.IsEqualApprox(nextSign, _currentFacingSign))
		{
			if (_turnFlipTween == null || !_turnFlipTween.IsValid())
			{
				_visualNode.Scale = new Vector2(_currentFacingSign, 1f);
			}
			return;
		}

		// Hiệu ứng xoay người mượt (0.14s) thay vì giật lật tức thì khi Tý Chuột quay đầu bỏ chạy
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
		PlayAnimIfChanged(_isAttacking ? "attack" : "walk");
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

		if (_sprite != null)
		{
			_sprite.SelfModulate = new Color(1.55f, 0.72f, 0.72f, 1f);
			_hitFlashTimer = 0.12f;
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

	private int TakeTrueDotDamage(int amount)
	{
		if (IsDead || amount <= 0) return 0;
		CurrentHp = Mathf.Max(0, CurrentHp - amount);
		if (_hpBar != null) _hpBar.Value = CurrentHp;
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
