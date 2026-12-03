using Godot;

namespace MarketMobile.Gameplay;

/// <summary>
/// Điều khiển di chuyển tự động theo trục ngang (Trái / Phải) cho nhân vật Bà 7 khi đặt trực tiếp lên bản đồ.
/// Nếu prefab mrs_7.tscn được nhúng làm rig hiển thị bên trong BattleUnit, script tự động tắt để nhường quyền cho BattleUnit.
/// </summary>
public partial class Mrs7Unit : Node2D
{
	public enum MoveDirection
	{
		Left = -1,
		Right = 1
	}

	[ExportGroup("Auto Movement")]
	[Export] public MoveDirection Direction { get; set; } = MoveDirection.Right;
	[Export(PropertyHint.Range, "20,800,5")] public float MoveSpeed { get; set; } = 140f;
	[Export] public bool AutoMove { get; set; } = true;

	[ExportGroup("Map Bounds")]
	[Export] public bool StopAtMapBounds { get; set; } = true;
	[Export] public bool ReverseAtMapBounds { get; set; } = true;
	[Export] public float EdgeMargin { get; set; } = 64f;

	private Node2D _visual;
	private AnimatedSprite2D _sprite;
	private float _visualBaseScaleX = 1f;

	private bool _hasBounds;
	private float _minWorldX;
	private float _maxWorldX;
	private bool _isStopped;
	private bool _managedByBattleUnit;

	public override void _Ready()
	{
		// Nếu mrs_7.tscn đang làm rig hiển thị con bên trong BattleUnit (trận đấu chính), nhường hoàn toàn quyền điều khiển cho BattleUnit
		if (GetParent() is BattleUnit)
		{
			_managedByBattleUnit = true;
			AutoMove = false;
			SetPhysicsProcess(false);
			return;
		}

		// Chạy độc lập trên map test (map_1, map_2...): đặt ZIndex = 10 để nằm trên Đất/Cầu (0..3) và dưới Vật Thể lớp trên cùng (20)
		ZIndex = 10;
		ZAsRelative = false;

		MapPropOccluder.RegisterCharacter(this);

		_visual = GetNodeOrNull<Node2D>("Visual");
		_sprite = GetNodeOrNull<AnimatedSprite2D>("Visual/AnimatedSprite2D");

		if (_visual != null)
		{
			_visualBaseScaleX = Mathf.Abs(_visual.Scale.X) > 0.001f ? Mathf.Abs(_visual.Scale.X) : 1f;
		}

		ApplyFacing();
		UpdateWalkAnimation();

		// Đọc biên map sau khi BattleCamera hoàn tất _Ready()
		CallDeferred(MethodName.CacheMapBoundsFromCamera);
	}

	public override void _ExitTree()
	{
		if (!_managedByBattleUnit)
		{
			MapPropOccluder.UnregisterCharacter(this);
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		if (_managedByBattleUnit || !AutoMove || _isStopped)
		{
			return;
		}

		float dt = (float)delta;
		if (dt <= 0f)
		{
			return;
		}

		float dirSign = (int)Direction;
		Vector2 nextPos = GlobalPosition + new Vector2(dirSign * MoveSpeed * dt, 0f);

		if (_hasBounds && (StopAtMapBounds || ReverseAtMapBounds))
		{
			float minX = _minWorldX + EdgeMargin;
			float maxX = _maxWorldX - EdgeMargin;

			if (minX < maxX)
			{
				if (dirSign > 0f && nextPos.X >= maxX)
				{
					nextPos.X = maxX;
					HandleReachedEdge();
				}
				else if (dirSign < 0f && nextPos.X <= minX)
				{
					nextPos.X = minX;
					HandleReachedEdge();
				}
			}
		}

		GlobalPosition = nextPos;
	}

	/// <summary>
	/// Đổi hướng di chuyển (Trái / Phải) và tự động lật hình + tầm đánh.
	/// </summary>
	public void SetDirection(MoveDirection direction)
	{
		Direction = direction;
		_isStopped = false;
		ApplyFacing();
		UpdateWalkAnimation();
	}

	/// <summary>
	/// Bật hoặc tạm dừng di chuyển tự động (dùng khi vào trạng thái đánh / chết).
	/// </summary>
	public void SetMoving(bool moving)
	{
		AutoMove = moving;
		_isStopped = !moving;
		UpdateWalkAnimation();
	}

	private void HandleReachedEdge()
	{
		if (ReverseAtMapBounds)
		{
			Direction = Direction == MoveDirection.Right ? MoveDirection.Left : MoveDirection.Right;
			ApplyFacing();
		}
		else if (StopAtMapBounds)
		{
			_isStopped = true;
			UpdateWalkAnimation();
		}
	}

	private void ApplyFacing()
	{
		if (_visual != null)
		{
			// Trong prefab mrs_7.tscn, Visual mặc định quay sang Phải (AnimatedSprite2D.flip_h = true, AttackRange x = +26.5).
			// Đổi dấu Visual.Scale.X sẽ tự lật đồng bộ cả hình ảnh lẫn vùng AttackRange.
			float sign = Direction == MoveDirection.Right ? 1f : -1f;
			_visual.Scale = new Vector2(_visualBaseScaleX * sign, _visual.Scale.Y);
		}
		else if (_sprite != null)
		{
			_sprite.FlipH = Direction == MoveDirection.Right;
		}
	}

	private void UpdateWalkAnimation()
	{
		if (_sprite == null)
		{
			return;
		}

		if (AutoMove && !_isStopped)
		{
			if (_sprite.SpriteFrames != null && _sprite.SpriteFrames.HasAnimation("walk"))
			{
				if (_sprite.Animation != "walk" || !_sprite.IsPlaying())
				{
					_sprite.Play("walk");
				}
			}
		}
		else if (_sprite.IsPlaying() && _sprite.Animation == "walk")
		{
			_sprite.Pause();
		}
	}

	private void CacheMapBoundsFromCamera()
	{
		Node sceneRoot = GetTree()?.CurrentScene;
		if (sceneRoot == null)
		{
			return;
		}

		BattleCamera cam = sceneRoot.GetNodeOrNull<BattleCamera>("BattleCamera")
			?? FindBattleCameraRecursive(sceneRoot);

		if (cam == null)
		{
			return;
		}

		Rect2 bounds = cam.GetMapBounds();
		if (bounds.Size.X > 0f)
		{
			_minWorldX = bounds.Position.X;
			_maxWorldX = bounds.End.X;
			_hasBounds = true;
		}
	}

	private static BattleCamera FindBattleCameraRecursive(Node root)
	{
		if (root is BattleCamera cam)
		{
			return cam;
		}

		int count = root.GetChildCount();
		for (int i = 0; i < count; i++)
		{
			BattleCamera found = FindBattleCameraRecursive(root.GetChild(i));
			if (found != null)
			{
				return found;
			}
		}

		return null;
	}
}
