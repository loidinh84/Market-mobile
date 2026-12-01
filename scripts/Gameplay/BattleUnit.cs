using System;
using Godot;
using MarketMobile.Core;

namespace MarketMobile.Gameplay;

/// <summary>
/// Thực thể tiểu thương di chuyển & giao tranh trên đường chợ trong trận đấu.
/// Bọc prefab mrs_7.tscn để tận dụng trọn bộ animation walk / attack / hit / die mà không làm thay đổi file prefab gốc.
/// </summary>
public partial class BattleUnit : Node2D
{
	private static readonly PackedScene Mrs7Scene = GD.Load<PackedScene>("res://prefabs/characters/mrs_7.tscn");
	private static readonly Font OrcishFont = GD.Load<Font>("res://assets/fonts/FZ-Orcish.ttf");

	public bool IsAlly { get; private set; }
	public int CharacterId { get; private set; }
	public string DisplayName { get; private set; }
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

	private Node2D _rig;
	private AnimatedSprite2D _sprite;
	private ProgressBar _hpBar;
	private Label _nameLabel;
	private float _attackCooldown = 0f;
	private float _hitFlashTimer = 0f;
	private float _laneY;
	private bool _isAttacking;

	public void Initialize(CharacterProfile profile, bool isAlly, float laneY, float statMultiplier = 1.0f)
	{
		IsAlly = isAlly;
		CharacterId = profile?.Id ?? 0;
		DisplayName = profile?.Name ?? "Bà Bảy";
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

		float scaleFactor = isTank ? 1.14f : (isAssassin ? 0.96f : 1.0f);

		if (Mrs7Scene != null)
		{
			_rig = Mrs7Scene.Instantiate<Node2D>();
			_rig.Scale = new Vector2(scaleFactor, scaleFactor);
			AddChild(_rig);

			var visual = _rig.GetNodeOrNull<Node2D>("Visual");
			if (visual != null)
			{
				// mrs_7.tscn mặc định quay mặt sang phải (flip_h = true) -> đội Địch lật ngược sang trái
				visual.Scale = new Vector2(isAlly ? 1f : -1f, 1f);
			}

			// Giữ nguyên màu gốc tự nhiên của nhân vật — KHÔNG tô phủ đỏ/xanh lên sprite và KHÔNG đặt vòng tròn chân dễ lệch
			_sprite = _rig.GetNodeOrNull<AnimatedSprite2D>("Visual/AnimatedSprite2D");
			if (_sprite != null)
			{
				_sprite.Modulate = Colors.White;
				_sprite.Play("walk");
			}

			_hpBar = _rig.GetNodeOrNull<ProgressBar>("HealthBar");
			if (_hpBar != null)
			{
				StyleHealthBar(_hpBar, isAlly);
				_hpBar.MaxValue = MaxHp;
				_hpBar.Value = CurrentHp;
			}

			// Phân biệt phe bằng màu tên rõ ràng (Xanh phe Ta / Đỏ phe Địch) ngay phía trên thanh máu
			_nameLabel = CreateTeamNameLabel(DisplayName, isAlly);
			_rig.AddChild(_nameLabel);
		}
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

		if (_attackCooldown > 0f)
		{
			_attackCooldown = Mathf.Max(0f, _attackCooldown - dt);
		}

		// Kiểm tra mục tiêu trong tầm đánh (ưu tiên tiểu thương địch gần nhất, sau đó là Chợ Địch)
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
				int dmg = Mathf.Max(5, Mathf.RoundToInt(BaseDamage * damageMult));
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
			float nextX = GlobalPosition.X + dir * MoveSpeed * moveSpeedMult * dt;
			float nextY = Mathf.MoveToward(GlobalPosition.Y, _laneY, 90f * dt);
			GlobalPosition = new Vector2(nextX, nextY);
		}
	}

	public int TakeDamage(int rawDamage, float damageTakenMultiplier = 1.0f)
	{
		if (IsDead) return 0;

		float mitigation = 100f / (100f + Mathf.Max(0, Defense));
		int finalDmg = Mathf.Max(4, Mathf.RoundToInt(rawDamage * mitigation * damageTakenMultiplier));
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
			Position = new Vector2(-96f, -124f),
			Size = new Vector2(192f, 26f),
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
		bar.OffsetTop = -94f;
		bar.OffsetBottom = -86f;
	}
}
