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
	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/FZ-Orcish.ttf");
	private static readonly Shader UnitStatusShader = GD.Load<Shader>("res://assets/shaders/unit_status_fx.gdshader");
	private static readonly Shader IceShellRevealShader = GD.Load<Shader>("res://assets/shaders/ice_shell_reveal.gdshader");
	private static readonly Texture2D TexIceCrystalShell = GD.Load<Texture2D>("res://assets/sprites/vfx/vfx_ice_crystal_shell.png");
	private static readonly Texture2D TexIconChill = GD.Load<Texture2D>("res://assets/sprites/icons/status/icon_status_chill.png");
	private static readonly Texture2D TexIconWeaken = GD.Load<Texture2D>("res://assets/sprites/icons/status/icon_status_weaken.png");
	private static readonly Texture2D TexIconHaste = GD.Load<Texture2D>("res://assets/sprites/icons/status/icon_status_haste.png");
	private static readonly Texture2D TexIconVip = GD.Load<Texture2D>("res://assets/sprites/icons/status/icon_status_vip.png");

	public bool IsAlly { get; private set; }
	public int CharacterId { get; private set; }
	public string DisplayName { get; private set; }
	public int UnitLevel { get; private set; } = 1;
	public bool IsRanged { get; private set; }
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
	public bool HasBonusCashMark => _bonusCashTimer > 0.01f;
	public float FreezeDurationAccumulated { get; private set; }

	private Node2D _rig;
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
	private Sprite2D _iceShellSprite;
	private ShaderMaterial _iceShellMat;
	private UnitStatusOverlay _statusOverlay;

	private float _attackCooldown = 0f;
	private float _hitFlashTimer = 0f;
	private float _laneY;
	private bool _isAttacking;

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

	private float _bonusCashTimer = 0f;
	private float _bonusCashPct = 0f;

	public void Initialize(CharacterProfile profile, bool isAlly, float laneY, float statMultiplier = 1.0f, int unitLevel = 1)
	{
		IsAlly = isAlly;
		CharacterId = profile?.Id ?? 0;
		DisplayName = profile?.Name ?? "Bà Bảy";
		UnitLevel = Mathf.Max(1, unitLevel);
		_laneY = laneY;

		string role = profile?.Role ?? "Cận chiến";
		IsRanged = role.Contains("Xạ thủ", StringComparison.OrdinalIgnoreCase);
		bool isTank = role.Contains("Đỡ đòn", StringComparison.OrdinalIgnoreCase);
		bool isAssassin = role.Contains("Sát thủ", StringComparison.OrdinalIgnoreCase);

		MaxHp = Mathf.Max(60, Mathf.RoundToInt((profile?.Health ?? 250) * statMultiplier));
		CurrentHp = MaxHp;
		BaseDamage = Mathf.Max(8, Mathf.RoundToInt((profile?.Damage ?? 15) * statMultiplier));
		Defense = profile?.Defense ?? 15;

		MoveSpeed = isAssassin ? 215f : (isTank ? 122f : (IsRanged ? 142f : 156f));
		AttackRange = IsRanged ? 285f : (isTank ? 96f : 104f);
		AttackInterval = isAssassin ? 0.72f : (IsRanged ? 1.05f : 0.92f);
		KillGoldReward = isTank || isAssassin ? 25 : (IsRanged ? 22 : 16);

		// Giữ đồng nhất chiều cao hiển thị của tiểu thương (Mrs. 7 = ~190px) để các nhân vật không bị lệch kích thước trong trận
		const float scaleFactor = 1.0f;

		if (Mrs7Scene != null)
		{
			_rig = Mrs7Scene.Instantiate<Node2D>();
			_rig.Scale = new Vector2(scaleFactor, scaleFactor);
			AddChild(_rig);

			var visual = _rig.GetNodeOrNull<Node2D>("Visual");
			if (visual != null)
			{
				visual.Scale = new Vector2(isAlly ? 1f : -1f, 1f);
			}

			_sprite = _rig.GetNodeOrNull<AnimatedSprite2D>("Visual/AnimatedSprite2D");
			if (_sprite != null)
			{
				_sprite.Modulate = Colors.White;
				if (UnitStatusShader != null)
				{
					_statusMat = new ShaderMaterial { Shader = UnitStatusShader };
					_statusMat.SetShaderParameter("freeze_progress", 0f);
					_statusMat.SetShaderParameter("chill_amount", 0f);
					_statusMat.SetShaderParameter("weaken_amount", 0f);
					_sprite.Material = _statusMat;
				}
				_sprite.Play("walk");
			}

			_hpBar = _rig.GetNodeOrNull<ProgressBar>("HealthBar");
			if (_hpBar != null)
			{
				StyleHealthBar(_hpBar, isAlly);
				_hpBar.MaxValue = MaxHp;
				_hpBar.Value = CurrentHp;
			}

			_nameLabel = CreateTeamNameLabel(FormatNameWithLevel(DisplayName, UnitLevel), isAlly);
			_rig.AddChild(_nameLabel);

			BuildOverheadStatusIcons(_rig);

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
				if (IceShellRevealShader != null)
				{
					_iceShellMat = new ShaderMaterial { Shader = IceShellRevealShader };
					_iceShellMat.SetShaderParameter("reveal_progress", 0f);
					_iceShellMat.SetShaderParameter("shell_opacity", 0.90f);
					_iceShellSprite.Material = _iceShellMat;
				}
				_rig.AddChild(_iceShellSprite);
			}

			// Bóng tiếp đất mềm nằm phía sau đế giày (ZIndex = -1) giúp nhân vật bám mặt đường tự nhiên
			_rig.AddChild(new UnitFootShadow { Name = "FootShadow", ZIndex = -1 });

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
			ZIndex = 12,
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

	public void UpgradeLevelInMatch(int newLevel, float hpBoostFraction = 0.12f)
	{
		if (IsDead || newLevel <= UnitLevel) return;
		UnitLevel = newLevel;
		int bonusHp = Mathf.Max(12, Mathf.RoundToInt(MaxHp * hpBoostFraction));
		MaxHp += bonusHp;
		CurrentHp = Mathf.Min(MaxHp, CurrentHp + bonusHp);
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
			_sprite.Play(_isAttacking ? "attack" : "walk");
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
				_sprite.Play(_isAttacking ? "attack" : "walk");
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

		// Đồng bộ shader đóng băng từ chân lên đầu & hơi lạnh / ám tím trực tiếp trên sprite tiểu thương
		if (_statusMat != null)
		{
			float chillAmt = IsSlowed || _chillStacks > 0
				? Mathf.Clamp(0.32f + _chillStacks * 0.24f + _slowPct, 0f, 1f)
				: 0f;
			float weakAmt = IsWeakened || _dotTimer > 0.01f ? 1.0f : 0f;
			_statusMat.SetShaderParameter("freeze_progress", _freezeVisualProgress);
			_statusMat.SetShaderParameter("chill_amount", chillAmt);
			_statusMat.SetShaderParameter("weaken_amount", weakAmt);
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
		if (_hasteBadgeIcon != null) _hasteBadgeIcon.Visible = _hasteTimer > 0.01f;
		if (_vipBadgeIcon != null) _vipBadgeIcon.Visible = HasBonusCashMark;

		// Đồng bộ vỏ băng vẽ tay mọc từ đế giày (+104) leo dần lên trùm đỉnh đầu (-104) theo _freezeVisualProgress
		if (_iceShellSprite != null)
		{
			bool showShell = _freezeVisualProgress > 0.01f;
			_iceShellSprite.Visible = showShell;
			if (showShell)
			{
				_iceShellMat?.SetShaderParameter("reveal_progress", _freezeVisualProgress);
				float growY = Mathf.Lerp(0.32f, 0.43f, _freezeVisualProgress);
				_iceShellSprite.Scale = new Vector2(0.43f, growY);
			}
		}

		_statusOverlay?.SyncState(
			freezeProgress: _freezeVisualProgress,
			slowed: IsSlowed || _chillStacks > 0,
			weakened: IsWeakened || _dotTimer > 0.01f,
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
		float hasteFactor = 1f + (_hasteTimer > 0.01f ? _hastePct : 0f);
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
			float speedMult = moveSpeedMult * slowFactor * (1f + (_hasteTimer > 0.01f ? _hastePct * 0.45f : 0f));
			float nextX = GlobalPosition.X + dir * MoveSpeed * speedMult * dt;
			float nextY = Mathf.MoveToward(GlobalPosition.Y, _laneY, 90f * dt);
			GlobalPosition = new Vector2(nextX, nextY);
		}
	}

	public int TakeDamage(int rawDamage, float damageTakenMultiplier = 1.0f)
	{
		if (IsDead) return 0;

		float armorBreakMult = _weakenTimer > 0.01f ? (1f + _weakenPct * 0.65f) : 1f;
		float mitigation = 100f / (100f + Mathf.Max(0, Defense));
		int finalDmg = Mathf.Max(4, Mathf.RoundToInt(rawDamage * mitigation * damageTakenMultiplier * armorBreakMult));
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
		float targetX = Mathf.Clamp(GlobalPosition.X + pushDeltaX, minX, maxX);
		var tw = CreateTween();
		tw.TweenProperty(this, "global_position:x", targetX, 0.24f)
			.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
	}

	private void Die()
	{
		if (IsDead) return;
		IsDead = true;
		if (_hpBar != null) _hpBar.Visible = false;
		if (_nameLabel != null) _nameLabel.Visible = false;
		if (_statusIconRow != null) _statusIconRow.Visible = false;
		if (_iceShellSprite != null) _iceShellSprite.Visible = false;
		if (_statusOverlay != null) _statusOverlay.Visible = false;
		if (_statusMat != null)
		{
			_statusMat.SetShaderParameter("freeze_progress", 0f);
			_statusMat.SetShaderParameter("chill_amount", 0f);
			_statusMat.SetShaderParameter("weaken_amount", 0f);
		}

		if (_sprite != null && _sprite.SpriteFrames.HasAnimation("die"))
		{
			_sprite.Play("die");
		}

		var tw = CreateTween();
		tw.TweenInterval(0.32f);
		tw.TweenProperty(this, "modulate:a", 0f, 0.26f);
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

	private static void StyleHealthBar(ProgressBar bar, bool isAlly)
	{
		var bg = new StyleBoxFlat
		{
			BgColor = new Color(0.08f, 0.05f, 0.05f, 0.86f),
			CornerRadiusTopLeft = 3,
			CornerRadiusTopRight = 3,
			CornerRadiusBottomRight = 3,
			CornerRadiusBottomLeft = 3
		};
		var fill = new StyleBoxFlat
		{
			BgColor = isAlly ? new Color(0.22f, 0.76f, 1.0f, 1f) : new Color(0.98f, 0.30f, 0.28f, 1f),
			CornerRadiusTopLeft = 3,
			CornerRadiusTopRight = 3,
			CornerRadiusBottomRight = 3,
			CornerRadiusBottomLeft = 3
		};
		bar.AddThemeStyleboxOverride("background", bg);
		bar.AddThemeStyleboxOverride("fill", fill);
		bar.OffsetLeft = -34f;
		bar.OffsetRight = 34f;
		bar.OffsetTop = -110f;
		bar.OffsetBottom = -102f;
	}

	private sealed partial class UnitFootShadow : Node2D
	{
		public override void _Draw()
		{
			DrawSetTransform(new Vector2(0f, 96f), 0f, new Vector2(1f, 0.34f));
			DrawCircle(Vector2.Zero, 34f, new Color(0.05f, 0.03f, 0.02f, 0.24f));
		}
	}

	/// <summary>
	/// Hiệu ứng tinh thể băng nhọn mọc dâng từ chân lên khi Đóng Băng + làn hơi lạnh mờ quanh gót chân + vệt khói tím Mắm Tôm.
	/// </summary>
	private sealed partial class UnitStatusOverlay : Node2D
	{
		private float _freezeProgress;
		private bool _slowed;
		private bool _weakened;
		private bool _hasIceShellSprite;
		private float _animTime;

		public void SyncState(float freezeProgress, bool slowed, bool weakened, bool hasIceShellSprite, float dt)
		{
			bool any = freezeProgress > 0.01f || slowed || weakened;
			bool changed = !Mathf.IsEqualApprox(_freezeProgress, freezeProgress) || _slowed != slowed || _weakened != weakened;
			_freezeProgress = freezeProgress;
			_slowed = slowed;
			_weakened = weakened;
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
				float frostAlpha = _freezeProgress > 0.01f ? 0.62f : (0.34f + 0.10f * Mathf.Sin(_animTime * 4f));
				DrawSetTransform(new Vector2(0f, 96f), 0f, new Vector2(1f, 0.42f));
				const int spikes = 8;
				var frostPoly = new Vector2[spikes * 2];
				var frostOutline = new Vector2[spikes * 2 + 1];
				for (int i = 0; i < spikes * 2; i++)
				{
					float a = (Mathf.Tau / (spikes * 2)) * i + 0.2f;
					float r = (i % 2 == 0)
						? (46f + 7f * Mathf.Sin(i * 1.9f))
						: (24f + 4f * Mathf.Cos(i * 2.3f));
					frostPoly[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
					frostOutline[i] = frostPoly[i];
				}
				frostOutline[spikes * 2] = frostPoly[0];
				DrawColoredPolygon(frostPoly, new Color(0.56f, 0.92f, 1.0f, frostAlpha * 0.46f));
				DrawPolyline(frostOutline, new Color(0.84f, 0.99f, 1.0f, frostAlpha), 2.4f);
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
				Vector2[] leftShard =
				{
					new(-30f, baseY),
					new(-36f, baseY - growH * 0.46f),
					new(-18f, baseY - growH * 0.78f),
					new(-8f, baseY - growH * 0.30f),
					new(-4f, baseY)
				};
				DrawColoredPolygon(leftShard, iceFill);
				DrawPolyline(new[] { leftShard[0], leftShard[1], leftShard[2], leftShard[3] }, iceEdge, 2.2f);

				// Gai băng chính giữa mọc cao trùm qua đầu nhân vật
				Vector2[] midShard =
				{
					new(-18f, baseY + 2f),
					new(-14f, baseY - growH * 0.76f),
					new(0f, baseY - growH),
					new(15f, baseY - growH * 0.72f),
					new(18f, baseY + 2f)
				};
				DrawColoredPolygon(midShard, iceFill);
				DrawPolyline(new[] { midShard[0], midShard[1], midShard[2], midShard[3], midShard[4] }, iceEdge, 2.5f);

				// Gai băng phải
				Vector2[] rightShard =
				{
					new(6f, baseY),
					new(12f, baseY - growH * 0.38f),
					new(26f, baseY - growH * 0.70f),
					new(34f, baseY - growH * 0.34f),
					new(28f, baseY)
				};
				DrawColoredPolygon(rightShard, iceFill);
				DrawPolyline(new[] { rightShard[1], rightShard[2], rightShard[3], rightShard[4] }, iceEdge, 2.2f);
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
					Vector2[] curl =
					{
						new(sx - 5f, sy + 10f),
						new(sx + Mathf.Sin(_animTime * 5f + i) * 7f, sy),
						new(sx - Mathf.Sin(_animTime * 5f + i) * 6f, sy - 10f)
					};
					DrawPolyline(curl, new Color(0.76f, 0.34f, 0.98f, alpha), 3.2f);
				}
			}
		}
	}
}
