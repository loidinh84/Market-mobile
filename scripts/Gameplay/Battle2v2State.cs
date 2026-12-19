using System;
using System.Collections.Generic;
using Godot;

namespace MarketMobile.Gameplay;

/// <summary>
/// Chế độ điều khiển của từng slot người chơi trong trận 2v2.
/// </summary>
public enum SlotControlMode
{
	Human = 0,
	OfflineBot = 1,
	AfkBotTakeover = 2
}

/// <summary>
/// Trạng thái độc lập của từng người chơi (4 slot: 0,1 = Đội 1; 2,3 = Đội 2) trong trận 2v2.
/// Mỗi slot sở hữu kinh tế củ cải/tiền lẻ riêng, giới hạn quân riêng và bảng thống kê đóng góp thật.
/// </summary>
public class PlayerSlotState
{
	public int SlotIndex { get; set; }
	public int TeamId { get; set; } = 1;
	public string PlayerId { get; set; } = "";
	public string DisplayName { get; set; } = "";
	public string Avatar { get; set; } = "";
	public bool IsLocalPlayer { get; set; }
	public bool IsAllyTeam { get; set; }
	public bool IsDisconnected { get; set; }
	public SlotControlMode ControlMode { get; set; } = SlotControlMode.Human;
	public int SelectedLane { get; set; } = 0;
	public int MaxUnits { get; set; } = 12;
	public List<int> Lineup { get; set; } = new();
	public BattleRadishEconomy Economy { get; } = new();
	public float LastActivityTime { get; set; } = 0f;
	public float BotThinkTimer { get; set; } = 2.4f;
	public int UnitsDeployed { get; set; } = 0;
	public int Kills { get; set; } = 0;
	public float DamageDealt { get; set; } = 0f;
	public float BaseDamageDealt { get; set; } = 0f;

	public bool IsBotControlled =>
		ControlMode == SlotControlMode.OfflineBot || ControlMode == SlotControlMode.AfkBotTakeover;
}

/// <summary>
/// Điều hướng 2 làn uốn lượn (LanePath_Top / LanePath_Bottom) và vùng giao tranh Ngã Tư Chợ Giữa cho chế độ 2v2.
/// Khi chưa cấu hình 2 làn (map 1v1 cũ), HasDualLanes = false và mọi giao tranh giữ nguyên hành vi 1v1.
/// </summary>
public class DualLaneNavigation
{
	public const float DefaultCrossroadsHalfWidth = 380f;

	public Curve2D TopCurve { get; private set; }
	public Curve2D BottomCurve { get; private set; }
	public float CrossroadsCenterX { get; set; } = 0f;
	public float CrossroadsHalfWidth { get; set; } = DefaultCrossroadsHalfWidth;

	public bool HasDualLanes =>
		TopCurve != null &&
		BottomCurve != null &&
		TopCurve.GetBakedLength() > 1f &&
		BottomCurve.GetBakedLength() > 1f;

	public void Configure(
		Curve2D topCurve,
		Curve2D bottomCurve,
		float crossroadsCenterX = 0f,
		float crossroadsHalfWidth = DefaultCrossroadsHalfWidth)
	{
		TopCurve = topCurve;
		BottomCurve = bottomCurve;
		CrossroadsCenterX = crossroadsCenterX;
		CrossroadsHalfWidth = Mathf.Max(60f, crossroadsHalfWidth);
	}

	public Curve2D GetCurve(int laneIndex)
	{
		return laneIndex == 1 ? BottomCurve : TopCurve;
	}

	public bool IsInCrossroads(Vector2 worldPos)
	{
		return Mathf.Abs(worldPos.X - CrossroadsCenterX) <= CrossroadsHalfWidth;
	}

	public bool CanUnitsEngage(BattleUnit a, BattleUnit b)
	{
		if (a == null || b == null) return false;
		if (!HasDualLanes) return true;
		if (a.LaneIndex == b.LaneIndex) return true;
		return IsInCrossroads(a.GlobalPosition) || IsInCrossroads(b.GlobalPosition);
	}

	public Vector2 SampleLanePoint(int laneIndex, float progress, bool reverse)
	{
		var curve = GetCurve(laneIndex);
		if (curve == null) return Vector2.Zero;

		float bakedLength = curve.GetBakedLength();
		if (bakedLength <= 0.001f)
		{
			return curve.PointCount > 0 ? curve.GetPointPosition(0) : Vector2.Zero;
		}

		float clamped = Mathf.Clamp(progress, 0f, 1f);
		float dist = reverse ? (1f - clamped) * bakedLength : clamped * bakedLength;
		return curve.SampleBaked(dist);
	}
}
