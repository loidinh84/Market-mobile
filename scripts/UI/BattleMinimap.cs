using System;
using System.Collections.Generic;
using Godot;
using MarketMobile.Utils;

namespace MarketMobile.UI;

/// <summary>
/// Bản đồ thu nhỏ tương tác góc trên bên phải màn hình trận đấu:
/// - Hiển thị hình khối bản đồ, con đường giữa, Chợ Ta (Xanh), Chợ Địch (Đỏ), Cờ Trung Tâm và toàn bộ tiểu thương 2 bên theo thời gian thực.
/// - Hiển thị khung chữ nhật vùng nhìn hiện tại của BattleCamera.
/// - Chạm hoặc kéo tay trực tiếp trên Minimap để lướt camera tới vị trí tương ứng.
/// </summary>
public partial class BattleMinimap : Control
{
	public event Action<Vector2> WorldPositionRequested;

	public Vector2 AllyBasePos => _allyBasePos;
	public Vector2 EnemyBasePos => _enemyBasePos;

	private Rect2 _worldBounds = new(0, 0, 3840, 2304);
	private Vector2 _allyBasePos = new(820, 1152);
	private Vector2 _enemyBasePos = new(3020, 1152);
	private Vector2 _midFlagPos = new(1920, 1152);
	private int _midFlagOwner = 0; // 0 = neutral, 1 = ally, -1 = enemy
	private Rect2 _cameraViewRect = new(0, 432, 2560, 1440);
	private readonly List<Vector2> _allyUnits = new();
	private readonly List<Vector2> _enemyUnits = new();
	private Vector2? _vipCaravanPos;
	private bool _isDragging = false;
	private int _activeTouchIndex = -1;
	private Vector2 _pingLocalPos;
	private float _pingTimer = 0f;
	private const float PingDuration = 0.36f;

	private const float TacticalDuration = 3.2f;
	private readonly List<(Vector2 World, Color Tint, float Age)> _signals = new(4);
	private Vector2[] _topLane, _bottomLane;
	private Vector2[][] _crossArms;
	private Vector2? _allySecondaryBasePos;
	private Vector2? _enemySecondaryBasePos;

	public void ConfigureDualLanes(Curve2D topCurve, Curve2D bottomCurve)
	{
		_crossArms = null;
		_allySecondaryBasePos = null;
		_enemySecondaryBasePos = null;
		_topLane = _bottomLane = null;
		if (topCurve is { PointCount: >= 2 } && bottomCurve is { PointCount: >= 2 } &&
			topCurve.GetBakedLength() > 0f && bottomCurve.GetBakedLength() > 0f)
		{
			_topLane = topCurve.Tessellate();
			_bottomLane = bottomCurve.Tessellate();
		}
		QueueRedraw();
	}

	public void ConfigureCrossMap(
		Curve2D westArm,
		Curve2D northArm,
		Curve2D eastArm,
		Curve2D southArm,
		Vector2 allySecondaryBasePos,
		Vector2 enemySecondaryBasePos)
	{
		_topLane = _bottomLane = null;
		var arms = new List<Vector2[]>(4);
		foreach (var arm in new[] { westArm, northArm, eastArm, southArm })
		{
			if (arm is { PointCount: >= 2 } && arm.GetBakedLength() > 0f)
			{
				arms.Add(arm.Tessellate());
			}
		}
		_crossArms = arms.Count == 4 ? arms.ToArray() : null;
		_allySecondaryBasePos = _crossArms != null ? allySecondaryBasePos : null;
		_enemySecondaryBasePos = _crossArms != null ? enemySecondaryBasePos : null;
		QueueRedraw();
	}

	private void DrawLaneStroke(Vector2[] points, Color color, float width)
	{
		Span<Vector2> path = points.Length <= 256 ? stackalloc Vector2[points.Length] : new Vector2[points.Length];
		for (int i = 0; i < points.Length; i++) path[i] = WorldToMini(points[i]);
		DrawPolyline(path, color, width, true);
	}

	private void DrawLane(Vector2[] points)
	{
		DrawLaneStroke(points, new Color("96522c"), 13f);
		DrawLaneStroke(points, new Color("edbe71"), 9f);
	}

	internal static Color PingColor(string pingType) => pingType switch
	{
		"push_top" => new Color("62caff"),
		"push_bottom" => new Color("40ffbf"),
		"defend_base" => new Color("ff7043"),
		_ => new Color("ffdf24")
	};

	public void ShowTacticalPing(string pingType, Vector2 worldPos)
	{
		if (_signals.Count == 4) _signals.RemoveAt(0);
		_signals.Add((worldPos, PingColor(pingType), 0f));
		QueueRedraw();
	}

	internal void ResetTeamOverlay()
	{
		_signals.Clear();
		ConfigureDualLanes(null, null);
	}

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Stop;
		ClipContents = true;
	}

	public override void _Process(double delta)
	{
		if (_signals.Count > 0)
		{
			for (int i = _signals.Count - 1; i >= 0; i--)
			{
				var signal = _signals[i];
				signal.Age += (float)delta;
				if (signal.Age >= TacticalDuration) _signals.RemoveAt(i);
				else _signals[i] = signal;
			}
			QueueRedraw();
		}
		if (_pingTimer > 0f)
		{
			_pingTimer = Mathf.Max(0f, _pingTimer - (float)delta);
			QueueRedraw();
		}
	}

	public void ConfigureBounds(Rect2 worldBounds, Vector2 allyBasePos, Vector2 enemyBasePos, Vector2 midFlagPos)
	{
		if (worldBounds.Size.X > 1f && worldBounds.Size.Y > 1f)
		{
			_worldBounds = worldBounds;
		}
		_allyBasePos = allyBasePos;
		_enemyBasePos = enemyBasePos;
		_midFlagPos = midFlagPos;
		QueueRedraw();
	}

	public void SetVipCaravanPosition(Vector2? worldPos)
	{
		_vipCaravanPos = worldPos;
		QueueRedraw();
	}

	public void UpdateLiveSnapshot(Rect2 cameraViewRect, IReadOnlyList<Vector2> allyPositions, IReadOnlyList<Vector2> enemyPositions, int midFlagOwner)
	{
		_cameraViewRect = cameraViewRect;
		_midFlagOwner = midFlagOwner;

		_allyUnits.Clear();
		if (allyPositions != null)
		{
			for (int i = 0; i < allyPositions.Count; i++) _allyUnits.Add(allyPositions[i]);
		}

		_enemyUnits.Clear();
		if (enemyPositions != null)
		{
			for (int i = 0; i < enemyPositions.Count; i++) _enemyUnits.Add(enemyPositions[i]);
		}

		QueueRedraw();
	}

	public override void _GuiInput(InputEvent @event)
	{
		switch (@event)
		{
			case InputEventMouseButton mb when mb.ButtonIndex == MouseButton.Left:
				_isDragging = mb.Pressed;
				if (mb.Pressed)
				{
					TriggerTapPing(mb.Position);
					EmitWorldTarget(mb.Position);
				}
				AcceptEvent();
				break;

			case InputEventMouseMotion mm when _isDragging:
				EmitWorldTarget(mm.Position);
				AcceptEvent();
				break;

			case InputEventScreenTouch st:
				if (st.Pressed)
				{
					if (_activeTouchIndex < 0)
					{
						_activeTouchIndex = st.Index;
						_isDragging = true;
						MobileUiHelper.HapticLight();
						TriggerTapPing(st.Position);
						EmitWorldTarget(st.Position);
					}
				}
				else if (st.Index == _activeTouchIndex)
				{
					_activeTouchIndex = -1;
					_isDragging = false;
				}
				AcceptEvent();
				break;

			case InputEventScreenDrag sd:
				if (sd.Index == _activeTouchIndex)
				{
					EmitWorldTarget(sd.Position);
				}
				AcceptEvent();
				break;
		}
	}

	private void TriggerTapPing(Vector2 localPos)
	{
		_pingLocalPos = new Vector2(
			Mathf.Clamp(localPos.X, 4f, Mathf.Max(4f, Size.X - 4f)),
			Mathf.Clamp(localPos.Y, 4f, Mathf.Max(4f, Size.Y - 4f)));
		_pingTimer = PingDuration;
		QueueRedraw();
	}

	private void EmitWorldTarget(Vector2 localPos)
	{
		if (Size.X <= 1f || Size.Y <= 1f) return;
		float u = Mathf.Clamp(localPos.X / Size.X, 0f, 1f);
		float v = Mathf.Clamp(localPos.Y / Size.Y, 0f, 1f);
		Vector2 worldPos = new Vector2(
			_worldBounds.Position.X + u * _worldBounds.Size.X,
			_worldBounds.Position.Y + v * _worldBounds.Size.Y
		);
		WorldPositionRequested?.Invoke(worldPos);
	}

	private Vector2 WorldToMini(Vector2 worldPos)
	{
		float u = (_worldBounds.Size.X > 0.01f) ? (worldPos.X - _worldBounds.Position.X) / _worldBounds.Size.X : 0.5f;
		float v = (_worldBounds.Size.Y > 0.01f) ? (worldPos.Y - _worldBounds.Position.Y) / _worldBounds.Size.Y : 0.5f;
		return new Vector2(Mathf.Clamp(u, 0f, 1f) * Size.X, Mathf.Clamp(v, 0f, 1f) * Size.Y);
	}

	public override void _Draw()
	{
		if (Size.X <= 2f || Size.Y <= 2f) return;

		// 1. Nền viền nước bao quanh đảo làng chợ
		DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.20f, 0.56f, 0.74f, 0.94f), filled: true);

		// 2. Đảo cỏ xanh (khớp TileMapLayer_Ground chiếm gần trọn khung đảo)
		var islandRect = new Rect2(Size.X * 0.03f, Size.Y * 0.05f, Size.X * 0.94f, Size.Y * 0.90f);
		DrawRect(islandRect, new Color(0.38f, 0.68f, 0.30f, 1f), filled: true);
		DrawRect(islandRect, new Color(0.78f, 0.68f, 0.44f, 0.85f), filled: false, width: 2f);

		if (_crossArms != null)
		{
			// Vẽ lớp viền trước, lớp lòng đường sau để 4 nhánh uốn cong nối liền mượt tại Ngã Tư
			for (int i = 0; i < _crossArms.Length; i++)
			{
				DrawLaneStroke(_crossArms[i], new Color("96522c"), 13f);
			}
			Vector2 centerMini = WorldToMini(_midFlagPos);
			DrawCircle(centerMini, 13f, new Color("96522c"));
			for (int i = 0; i < _crossArms.Length; i++)
			{
				DrawLaneStroke(_crossArms[i], new Color("edbe71"), 9f);
			}
			DrawCircle(centerMini, 10.5f, new Color("edbe71"));
		}
		else if (_topLane != null && _bottomLane != null)
		{
			DrawLane(_topLane);
			DrawLane(_bottomLane);
		}
		else
		{
			// 3. Con đường đất giao tranh ngang giữa đảo + ngã tư giữa
			float roadY = WorldToMini(new Vector2(_midFlagPos.X, _midFlagPos.Y)).Y;
			float roadH = Mathf.Max(18f, Size.Y * 0.18f);
			var roadRect = new Rect2(Size.X * 0.06f, roadY - roadH * 0.5f, Size.X * 0.88f, roadH);
			DrawRect(roadRect, new Color(0.86f, 0.72f, 0.48f, 1f), filled: true);
			var plazaRect = new Rect2(Size.X * 0.36f, Size.Y * 0.16f, Size.X * 0.28f, Size.Y * 0.68f);
			DrawRect(plazaRect, new Color(0.86f, 0.72f, 0.48f, 0.92f), filled: true);
		}

		// 4. Điểm Cờ Sạp Trung Tâm ở giữa đường
		Vector2 midPt = WorldToMini(_midFlagPos);
		Color flagCol = _midFlagOwner switch
		{
			> 0 => new Color(0.28f, 0.76f, 1.0f, 1f),
			< 0 => new Color(1.0f, 0.36f, 0.34f, 1f),
			_ => new Color(1.0f, 0.88f, 0.32f, 1f)
		};
		DrawCircle(midPt, 6.5f, new Color(0.14f, 0.08f, 0.04f, 0.92f));
		DrawCircle(midPt, 4.8f, flagCol);

		// 5. Biểu tượng các Nhà Chợ (1v1: 2 Nhà Chợ; 2v2 Dấu Cộng: 4 Nhà Chợ 4 hướng Tây-Bắc / Đông-Nam)
		DrawBaseHouseIcon(WorldToMini(_allyBasePos), new Color(0.22f, 0.68f, 1.0f, 1f));
		DrawBaseHouseIcon(WorldToMini(_enemyBasePos), new Color(0.98f, 0.30f, 0.28f, 1f));
		if (_allySecondaryBasePos.HasValue)
		{
			DrawBaseHouseIcon(WorldToMini(_allySecondaryBasePos.Value), new Color(0.22f, 0.68f, 1.0f, 1f));
		}
		if (_enemySecondaryBasePos.HasValue)
		{
			DrawBaseHouseIcon(WorldToMini(_enemySecondaryBasePos.Value), new Color(0.98f, 0.30f, 0.28f, 1f));
		}

		// 6. Chấm tiểu thương 2 đội theo thời gian thực (tăng kích thước cho dễ nhìn trên màn hình điện thoại)
		for (int i = 0; i < _allyUnits.Count; i++)
		{
			Vector2 p = WorldToMini(_allyUnits[i]);
			DrawCircle(p, 5.0f, new Color(0.08f, 0.18f, 0.32f, 0.95f));
			DrawCircle(p, 3.6f, new Color(0.32f, 0.84f, 1.0f, 1f));
		}

		for (int i = 0; i < _enemyUnits.Count; i++)
		{
			Vector2 p = WorldToMini(_enemyUnits[i]);
			DrawCircle(p, 5.0f, new Color(0.32f, 0.06f, 0.06f, 0.95f));
			DrawCircle(p, 3.6f, new Color(1.0f, 0.34f, 0.30f, 1f));
		}

		// 6b. Chấm kim cương vàng Đoàn Khách VIP (nếu đang diễu hành)
		if (_vipCaravanPos.HasValue)
		{
			Vector2 vp = WorldToMini(_vipCaravanPos.Value);
			Vector2[] outer = { vp + new Vector2(0, -8), vp + new Vector2(8, 0), vp + new Vector2(0, 8), vp + new Vector2(-8, 0) };
			Vector2[] inner = { vp + new Vector2(0, -5.5f), vp + new Vector2(5.5f, 0), vp + new Vector2(0, 5.5f), vp + new Vector2(-5.5f, 0) };
			DrawColoredPolygon(outer, new Color(0.28f, 0.14f, 0.02f, 0.95f));
			DrawColoredPolygon(inner, new Color(1.0f, 0.90f, 0.24f, 1f));
		}

		// 7. Khung chữ nhật vùng nhìn hiện tại của BattleCamera
		Vector2 camTL = WorldToMini(_cameraViewRect.Position);
		Vector2 camBR = WorldToMini(_cameraViewRect.End);
		Rect2 camRect = new Rect2(camTL, (camBR - camTL).Max(new Vector2(12f, 10f)));
		DrawRect(camRect, new Color(1f, 0.92f, 0.42f, 0.16f), filled: true);
		DrawRect(camRect, new Color(1f, 0.94f, 0.50f, 0.98f), filled: false, width: 2.6f);

		foreach (var signal in _signals)
		{
			Vector2 center = WorldToMini(signal.World);
			float phase = signal.Age / 0.8f % 1f;
			DrawArc(center, 7f + 23f * phase, 0, Mathf.Tau, 32, new Color(signal.Tint, 1f - phase), 3f, true);
			DrawCircle(center, 6f, new Color("422218"));
			DrawCircle(center, 4.5f, signal.Tint);
		}

		// 8. Vòng sáng phản hồi tại vị trí người chơi vừa chạm
		if (_pingTimer > 0f)
		{
			float t = 1f - (_pingTimer / PingDuration);
			float radius = Mathf.Lerp(5f, 22f, t);
			float alpha = (1f - t) * 0.92f;
			DrawArc(_pingLocalPos, radius, 0f, Mathf.Tau, 24, new Color(1f, 0.95f, 0.52f, alpha), 2.4f, antialiased: true);
		}
	}

	private void DrawBaseHouseIcon(Vector2 center, Color color)
	{
		// Vẽ biểu tượng ngôi nhà nhỏ (thân + mái nhọn) dễ nhận diện ngay trên minimap
		var body = new Rect2(center.X - 9f, center.Y - 4f, 18f, 14f);
		DrawRect(body, color, filled: true);
		DrawRect(body, new Color(0.12f, 0.08f, 0.05f, 0.95f), filled: false, width: 2.0f);

		Vector2[] roof =
		{
			new(center.X - 12f, center.Y - 3f),
			new(center.X, center.Y - 13f),
			new(center.X + 12f, center.Y - 3f)
		};
		DrawColoredPolygon(roof, color.Lightened(0.18f));
		DrawPolyline(new[] { roof[0], roof[1], roof[2], roof[0] }, new Color(0.12f, 0.08f, 0.05f, 0.95f), 2.0f);
	}
}
