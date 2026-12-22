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

	public void ResetForNewMatch()
	{
		IsDisconnected = false;
		LastActivityTime = 0f;
		BotThinkTimer = 2.4f;
		UnitsDeployed = 0;
		Kills = 0;
		DamageDealt = 0f;
		BaseDamageDealt = 0f;
		Lineup.Clear();
	}
}

/// <summary>
/// Điều hướng chiến trường 2v2:
/// - Hỗ trợ bản đồ Chợ Ngã Tư 4 Hướng hình dấu cộng (+) chuẩn (Tây - Bắc - Đông - Nam giao tại Ngã Tư Trung Tâm):
///   Đội Ta đóng tại nhánh Tây (Slot 0) & Bắc (Slot 1); Đội Địch đóng tại nhánh Đông (Slot 2) & Nam (Slot 3).
///   Quân xuất phát từ Chợ nhà đi vào Ngã Tư rồi tiến thẳng hoặc rẽ sang 1 trong 2 Chợ địch theo hướng mục tiêu đã chọn.
/// - Giữ tương thích ngược với map 2 làn ngang cũ (LanePath_Top / LanePath_Bottom) nếu tồn tại.
/// </summary>
public class DualLaneNavigation
{
	public const float DefaultCrossroadsHalfWidth = 360f;

	public Curve2D TopCurve { get; private set; }
	public Curve2D BottomCurve { get; private set; }
	public Curve2D WestArm { get; private set; }
	public Curve2D NorthArm { get; private set; }
	public Curve2D EastArm { get; private set; }
	public Curve2D SouthArm { get; private set; }
	public Vector2 CrossroadsCenter { get; private set; } = Vector2.Zero;
	public float CrossroadsCenterX { get; set; } = 0f;
	public float CrossroadsHalfWidth { get; set; } = DefaultCrossroadsHalfWidth;

	private readonly Dictionary<int, Curve2D> _crossRouteCache = new();

	public bool HasCrossMap =>
		WestArm != null && NorthArm != null && EastArm != null && SouthArm != null &&
		WestArm.GetBakedLength() > 1f && NorthArm.GetBakedLength() > 1f &&
		EastArm.GetBakedLength() > 1f && SouthArm.GetBakedLength() > 1f;

	public bool HasDualLanes =>
		HasCrossMap ||
		(TopCurve != null &&
		 BottomCurve != null &&
		 TopCurve.GetBakedLength() > 1f &&
		 BottomCurve.GetBakedLength() > 1f);

	public void Configure(
		Curve2D topCurve,
		Curve2D bottomCurve,
		float crossroadsCenterX = 0f,
		float crossroadsHalfWidth = DefaultCrossroadsHalfWidth)
	{
		WestArm = NorthArm = EastArm = SouthArm = null;
		_crossRouteCache.Clear();
		TopCurve = topCurve;
		BottomCurve = bottomCurve;
		CrossroadsCenter = new Vector2(crossroadsCenterX, 0f);
		CrossroadsCenterX = crossroadsCenterX;
		CrossroadsHalfWidth = Mathf.Max(60f, crossroadsHalfWidth);
	}

	public void ConfigureCrossArms(
		Curve2D westArm,
		Curve2D northArm,
		Curve2D eastArm,
		Curve2D southArm,
		Vector2 crossroadsCenter,
		float crossroadsHalfWidth = DefaultCrossroadsHalfWidth)
	{
		TopCurve = BottomCurve = null;
		_crossRouteCache.Clear();
		WestArm = westArm;
		NorthArm = northArm;
		EastArm = eastArm;
		SouthArm = southArm;
		CrossroadsCenter = crossroadsCenter;
		CrossroadsCenterX = crossroadsCenter.X;
		CrossroadsHalfWidth = Mathf.Max(80f, crossroadsHalfWidth);
	}

	public Curve2D GetCurve(int laneIndex)
	{
		if (HasCrossMap)
		{
			return GetCrossRoute(isAlly: true, homeBranch: 0, targetLane: laneIndex);
		}
		return laneIndex == 1 ? BottomCurve : TopCurve;
	}

	/// <summary>
	/// Trả về đường cong di chuyển liên tục từ Cổng xuất phát -> Ngã Tư -> Cổng mục tiêu trên map dấu cộng (+).
	/// - targetLane 0 = tấn công địch nhánh chính (Đông/Tây); 1 = tấn công địch nhánh phụ (Nam/Bắc);
	/// - targetLane 2 = chi viện đồng đội (vòng qua nhánh đồng đội quét địch áp sát cổng rồi quay ra phản công qua Ngã Tư).
	/// </summary>
	public Curve2D GetCrossRoute(bool isAlly, int homeBranch, int targetLane)
	{
		if (!HasCrossMap) return GetCurve(targetLane);

		int hb = (homeBranch & 1);
		int tl = Mathf.Clamp(targetLane, 0, 2);
		int key = (isAlly ? 8 : 0) | (hb << 2) | tl;
		if (_crossRouteCache.TryGetValue(key, out var cached)) return cached;

		Curve2D startArm = isAlly
			? (hb == 0 ? WestArm : NorthArm)
			: (hb == 0 ? EastArm : SouthArm);

		Curve2D route;
		if (tl == 2)
		{
			Curve2D teammateArm = isAlly
				? (hb == 0 ? NorthArm : WestArm)
				: (hb == 0 ? SouthArm : EastArm);
			Curve2D counterEnemyArm = isAlly
				? (hb == 0 ? SouthArm : EastArm)
				: (hb == 0 ? NorthArm : WestArm);
			route = BuildRescueThenPushRoute(startArm, teammateArm, counterEnemyArm, CrossroadsCenter);
		}
		else
		{
			Curve2D endArm = isAlly
				? (tl == 0 ? EastArm : SouthArm)
				: (tl == 0 ? WestArm : NorthArm);
			route = BuildCompositeCrossRoute(startArm, endArm, CrossroadsCenter);
		}

		_crossRouteCache[key] = route;
		return route;
	}

	public Vector2 GetCrossArmStartPoint(bool isAlly, int branch)
	{
		if (!HasCrossMap) return CrossroadsCenter;
		Curve2D arm = isAlly
			? ((branch & 1) == 0 ? WestArm : NorthArm)
			: ((branch & 1) == 0 ? EastArm : SouthArm);
		return arm.PointCount > 0 ? arm.GetPointPosition(0) : CrossroadsCenter;
	}

	private static Curve2D BuildCompositeCrossRoute(Curve2D startArm, Curve2D endArm, Vector2 center)
	{
		var curve = new Curve2D();
		float startLen = startArm?.GetBakedLength() ?? 0f;
		float endLen = endArm?.GetBakedLength() ?? 0f;
		if (startLen <= 1f || endLen <= 1f)
		{
			curve.AddPoint(startArm?.SampleBaked(0f) ?? center);
			curve.AddPoint(center);
			curve.AddPoint(endArm?.SampleBaked(0f) ?? center);
			return curve;
		}

		// Hướng đi vào tâm Ngã Tư từ nhánh xuất phát & hướng đi ra khỏi tâm dọc nhánh đích
		float probe = Mathf.Min(90f, Mathf.Min(startLen, endLen) * 0.12f);
		Vector2 startCenterPt = startArm.SampleBaked(startLen);
		Vector2 endCenterPt = endArm.SampleBaked(endLen);
		Vector2 dirIn = (startCenterPt - startArm.SampleBaked(Mathf.Max(0f, startLen - probe))).Normalized();
		Vector2 dirOut = (endArm.SampleBaked(Mathf.Max(0f, endLen - probe)) - endCenterPt).Normalized();
		bool isStraight = dirIn.Dot(dirOut) > 0.65f;

		if (isStraight)
		{
			// Đi xuyên tâm Ngã Tư theo đúng dáng cong S-curve tự nhiên của cả 2 nhánh (Tây↔Đông hoặc Bắc↔Nam)
			const int samplesPerArm = 16;
			var pts = new List<Vector2>(samplesPerArm * 2 + 1);
			for (int i = 0; i <= samplesPerArm; i++)
			{
				pts.Add(startArm.SampleBaked(startLen * (i / (float)samplesPerArm)));
			}
			for (int i = 1; i <= samplesPerArm; i++)
			{
				float frac = 1f - (i / (float)samplesPerArm);
				pts.Add(endArm.SampleBaked(endLen * frac));
			}
			AddSmoothPolylineToCurve(curve, pts);
			return curve;
		}

		// Rẽ 90 độ tại Ngã Tư: bám trọn nhánh cong tới sát quảng trường đá, bo cua mượt qua tâm, rồi bám trọn nhánh cong đích
		float cornerTrim = Mathf.Min(215f, Mathf.Min(startLen, endLen) * 0.25f);
		float startEndDist = Mathf.Max(0f, startLen - cornerTrim);
		float endStartDist = Mathf.Max(0f, endLen - cornerTrim);
		const int armSamples = 14;

		var firstPts = new List<Vector2>(armSamples + 1);
		for (int i = 0; i <= armSamples; i++)
		{
			firstPts.Add(startArm.SampleBaked(startEndDist * (i / (float)armSamples)));
		}
		var secondPts = new List<Vector2>(armSamples + 1);
		for (int i = 0; i <= armSamples; i++)
		{
			float frac = 1f - (i / (float)armSamples);
			secondPts.Add(endArm.SampleBaked(endStartDist * frac));
		}

		Vector2 entryPt = firstPts[firstPts.Count - 1];
		Vector2 exitPt = secondPts[0];
		Vector2 entryTangent = (entryPt - startArm.SampleBaked(Mathf.Max(0f, startEndDist - probe))).Normalized();
		Vector2 exitTangent = (endArm.SampleBaked(Mathf.Max(0f, endStartDist - probe)) - exitPt).Normalized();
		float cornerHandleLen = cornerTrim * 0.56f;

		for (int i = 0; i < firstPts.Count; i++)
		{
			Vector2 inH = i > 0
				? -(firstPts[i] - firstPts[i - 1]) / (i == firstPts.Count - 1 ? 3f : 6f)
				: Vector2.Zero;
			Vector2 outH;
			if (i == firstPts.Count - 1)
			{
				outH = entryTangent * cornerHandleLen;
			}
			else if (i > 0)
			{
				inH = -(firstPts[i + 1] - firstPts[i - 1]) / 6f;
				outH = (firstPts[i + 1] - firstPts[i - 1]) / 6f;
			}
			else
			{
				outH = (firstPts[1] - firstPts[0]) / 3f;
			}
			curve.AddPoint(firstPts[i], inH, outH);
		}

		for (int i = 0; i < secondPts.Count; i++)
		{
			Vector2 inH;
			Vector2 outH;
			if (i == 0)
			{
				inH = -exitTangent * cornerHandleLen;
				outH = (secondPts[1] - secondPts[0]) / 3f;
			}
			else if (i == secondPts.Count - 1)
			{
				inH = -(secondPts[i] - secondPts[i - 1]) / 3f;
				outH = Vector2.Zero;
			}
			else
			{
				inH = -(secondPts[i + 1] - secondPts[i - 1]) / 6f;
				outH = (secondPts[i + 1] - secondPts[i - 1]) / 6f;
			}
			curve.AddPoint(secondPts[i], inH, outH);
		}

		return curve;
	}

	private static Curve2D BuildRescueThenPushRoute(Curve2D startArm, Curve2D teammateArm, Curve2D counterEnemyArm, Vector2 center)
	{
		var curve = new Curve2D();
		float startLen = startArm?.GetBakedLength() ?? 0f;
		float allyLen = teammateArm?.GetBakedLength() ?? 0f;
		float enemyLen = counterEnemyArm?.GetBakedLength() ?? 0f;
		if (startLen <= 1f || allyLen <= 1f || enemyLen <= 1f)
		{
			return BuildCompositeCrossRoute(startArm, counterEnemyArm, center);
		}

		var pts = new List<Vector2>(56);
		float cornerTrim = Mathf.Min(210f, Mathf.Min(startLen, allyLen) * 0.24f);
		float startStop = Mathf.Max(0f, startLen - cornerTrim);
		float allyEntry = Mathf.Max(0f, allyLen - cornerTrim);
		float allyRally = allyLen * 0.24f; // Tới sát trước cổng chợ đồng đội để chặn quân địch đang ép cổng

		// Chặng 1: từ cổng nhà đi tới sát Ngã Tư
		const int seg1 = 12;
		for (int i = 0; i <= seg1; i++)
		{
			pts.Add(startArm.SampleBaked(startStop * (i / (float)seg1)));
		}

		// Bo góc rẽ sang nhánh đồng đội và tiến lên sát cổng đồng đội (lệch nhẹ 24px để tách làn đi/về)
		const int seg2 = 12;
		for (int i = 0; i <= seg2; i++)
		{
			float d = Mathf.Lerp(allyEntry, allyRally, i / (float)seg2);
			pts.Add(teammateArm.SampleBaked(d));
		}

		// Chặng 2: sau khi dọn sạch địch ở nhánh đồng đội, quay đầu tiến thẳng qua Ngã Tư phản công Chợ địch đối diện
		const int seg3 = 12;
		for (int i = 1; i <= seg3; i++)
		{
			float d = Mathf.Lerp(allyRally, allyLen, i / (float)seg3);
			pts.Add(teammateArm.SampleBaked(d));
		}

		const int seg4 = 14;
		for (int i = 1; i <= seg4; i++)
		{
			float frac = 1f - (i / (float)seg4);
			pts.Add(counterEnemyArm.SampleBaked(enemyLen * frac));
		}

		AddSmoothPolylineToCurve(curve, pts);
		return curve;
	}

	private static void AddSmoothPolylineToCurve(Curve2D curve, List<Vector2> pts)
	{
		int n = pts.Count;
		for (int i = 0; i < n; i++)
		{
			Vector2 inH = Vector2.Zero;
			Vector2 outH = Vector2.Zero;
			if (i == 0 && n > 1)
			{
				outH = (pts[1] - pts[0]) / 3f;
			}
			else if (i == n - 1 && n > 1)
			{
				inH = -(pts[n - 1] - pts[n - 2]) / 3f;
			}
			else if (n > 2)
			{
				Vector2 span = (pts[i + 1] - pts[i - 1]) / 6f;
				inH = -span;
				outH = span;
			}
			curve.AddPoint(pts[i], inH, outH);
		}
	}

	public bool IsInCrossroads(Vector2 worldPos)
	{
		if (HasCrossMap)
		{
			return worldPos.DistanceTo(CrossroadsCenter) <= CrossroadsHalfWidth;
		}
		return Mathf.Abs(worldPos.X - CrossroadsCenterX) <= CrossroadsHalfWidth;
	}

	public bool CanUnitsEngage(BattleUnit a, BattleUnit b)
	{
		if (a == null || b == null) return false;
		if (!HasDualLanes) return true;
		// Trên map dấu cộng (+), 4 nhánh tách biệt hoàn toàn trong không gian 2D nên dùng cự ly 2D thực
		if (HasCrossMap) return true;
		if (a.LaneIndex == b.LaneIndex) return true;
		return IsInCrossroads(a.GlobalPosition) && IsInCrossroads(b.GlobalPosition);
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
