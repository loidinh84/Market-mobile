using System;
using System.Collections.Generic;
using Godot;

namespace MarketMobile.Gameplay;

public enum MarketDefenseBranchId
{
	TomatoBase = 0,
	IceFreeze = 1,
	ShrimpPasteWeaken = 2,
	DurianBurst = 3,
	TeaSupply = 4,
	ScavengerScale = 5
}

public sealed class MarketDefenseTierConfig
{
	public MarketDefenseBranchId BranchId { get; init; }
	public int Tier { get; init; } // 0 = Cà chua gốc, 1..MaxTier = bậc nâng cấp nhánh
	public string BranchName { get; init; }
	public string RoleBadge { get; init; }
	public string ShortEffect { get; init; }
	public string BurstSkillTitle { get; init; }
	public string BurstSkillDesc { get; init; }
	public string IconPath { get; init; }
	public int UpgradeCost { get; init; }

	// Thông số chiến đấu (khóa tầm <= 360px theo luật cân bằng chống thủ rùa)
	public float Range { get; init; } = 350f;
	public float FireInterval { get; init; } = 1.45f;
	public int BaseDamage { get; init; } = 24;
	public float SplashRadius { get; init; } = 0f;
	public bool TargetsAllies { get; init; } = false;

	// Khống chế (Đá lạnh: 5 bậc — làm chậm dần, đạt Bậc 5 mới mở Đóng Băng hoàn chỉnh!)
	public float SlowPct { get; init; } = 0f;
	public float SlowDuration { get; init; } = 0f;
	public int FreezeStacksRequired { get; init; } = 0;
	public float FreezeDuration { get; init; } = 0f;
	public float FreezeImmunityDuration { get; init; } = 4.0f;

	// Suy yếu (Mắm tôm: 4 bậc — giảm Công/Giáp + rút % Máu tối đa có trần)
	public float WeakenPct { get; init; } = 0f;
	public float WeakenDuration { get; init; } = 0f;
	public float MaxHpDotPctPerSec { get; init; } = 0f;
	public float DotDuration { get; init; } = 0f;
	public int MaxDotCapPerSec { get; init; } = 50;

	// Tiếp tế đồng minh (tùy chọn mở rộng)
	public float AllyHealPct { get; init; } = 0f;
	public float AllyHastePct { get; init; } = 0f;
	public float AllyBuffDuration { get; init; } = 0f;
	public bool CleanseDebuffs { get; init; } = false;

	// Đẩy lùi & Vơ vét
	public float KnockbackX { get; init; } = 0f;
	public float BonusCashPct { get; init; } = 0f;
	public float BonusCashDuration { get; init; } = 0f;

	// Cơ chế Rổ Hàng chống thủ rùa
	public int AmmoCapacity { get; init; } = 6;
	public float ReloadSeconds { get; init; } = 4.5f;

	public Color ProjectileTint { get; init; } = Colors.White;
	public Color SplatColor { get; init; } = new(0.95f, 0.28f, 0.22f, 0.92f);
}

public sealed class MarketDefenseBranchChoiceView
{
	public MarketDefenseBranchId BranchId { get; init; }
	public string Title { get; init; }
	public string RoleBadge { get; init; }
	public string TierDepthBadge { get; init; }
	public string Tier1Summary { get; init; }
	public string MaxTierSummary { get; init; }
	public string IconPath { get; init; }
	public Color AccentColor { get; init; }
}

/// <summary>
/// Cây Phòng Thủ Chợ với 3 nhánh chủ lực kiểu lõi TFT & độ sâu cấp độ KHÔNG ĐỐI XỨNG theo sức mạnh:
/// - Chợ Lv1 mặc định: Cà Chua Chín (1 tiểu thương canh bên cổng).
/// - Lên Chợ Lv2: hiện 3 thẻ nổi kiểu TFT để chọn 1 nhánh (mở 2 tiểu thương dạt ra 2 bên cổng chọi luân phiên):
///   1. Sầu Riêng Gai (Sát thương nổ · mạnh sớm)      -> hoàn thiện nhanh trong 3 Bậc.
///   2. Hũ Mắm Tôm    (Suy yếu + rút % máu · trị Tank) -> cần 4 Bậc để đạt sức mạnh tối đa.
///   3. Chọi Đá Lạnh  (Làm chậm -> Đóng Băng · cực mạnh về cuối) -> cần 5 Bậc mới mở khóa Đóng Băng hoàn chỉnh!
/// </summary>
public static class MarketDefenseCatalog
{
	public const int BranchUnlockCost = 80;
	public const int BurstSkillCost = 80;
	public const float BurstSkillCooldown = 25f;
	public const float BurstSkillDuration = 3.8f;

	private static readonly MarketDefenseTierConfig TomatoLv1 = new()
	{
		BranchId = MarketDefenseBranchId.TomatoBase,
		Tier = 0,
		BranchName = "Cà Chua Chín",
		RoleBadge = "Cơ bản",
		ShortEffect = "1 tiểu thương ném cà chua · Lên Lv2 chọn nhánh",
		BurstSkillTitle = "Mưa Cà Chua",
		BurstSkillDesc = "Xả mưa cà chua & đẩy lùi địch ép cổng",
		IconPath = "res://assets/sprites/icons/battle/icon_food_tomato.png",
		UpgradeCost = BranchUnlockCost,
		Range = 345f,
		FireInterval = 1.45f,
		BaseDamage = 24,
		SplashRadius = 0f,
		AmmoCapacity = 6,
		ReloadSeconds = 4.5f,
		SplatColor = new Color(0.96f, 0.28f, 0.20f, 0.92f)
	};

	private static readonly Dictionary<MarketDefenseBranchId, MarketDefenseTierConfig[]> BranchTiers = new()
	{
		// NHÁNH SÁT THƯƠNG: Sầu Riêng Gai — Cân bằng lại thành 4 Bậc, giảm sát thương & tầm nổ, bỏ đẩy lùi mạnh (chỉ hỗ trợ cấu rỉa, BẮT BUỘC có lính giữ đường!)
		[MarketDefenseBranchId.DurianBurst] = new[]
		{
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.DurianBurst, Tier = 1,
				BranchName = "Sầu Riêng Gai", RoleBadge = "Sát thương",
				ShortEffect = "Nổ hẹp 58px · 26 dmg · Ném chậm nặng tay",
				BurstSkillTitle = "Mưa Sầu Riêng",
				BurstSkillDesc = "Thả liên hoàn sầu riêng nổ lan hỗ trợ dọn địch",
				IconPath = "res://assets/sprites/icons/battle/icon_food_durian.png",
				UpgradeCost = BranchUnlockCost,
				Range = 345f, FireInterval = 1.95f, BaseDamage = 26, SplashRadius = 58f,
				AmmoCapacity = 5, ReloadSeconds = 5.2f,
				SplatColor = new Color(0.84f, 0.82f, 0.24f, 0.92f)
			},
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.DurianBurst, Tier = 2,
				BranchName = "Sầu Riêng Gai", RoleBadge = "Sát thương",
				ShortEffect = "Nổ 72px · 34 dmg (nổ lan 68% mục tiêu phụ)",
				BurstSkillTitle = "Mưa Sầu Riêng",
				BurstSkillDesc = "Thả liên hoàn sầu riêng nổ lan hỗ trợ dọn địch",
				IconPath = "res://assets/sprites/icons/battle/icon_food_durian.png",
				UpgradeCost = 145,
				Range = 350f, FireInterval = 1.88f, BaseDamage = 34, SplashRadius = 72f,
				AmmoCapacity = 5, ReloadSeconds = 5.0f,
				SplatColor = new Color(0.88f, 0.85f, 0.25f, 0.94f)
			},
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.DurianBurst, Tier = 3,
				BranchName = "Sầu Riêng Gai", RoleBadge = "Nổ lan",
				ShortEffect = "Nổ 86px · 43 dmg · Tăng rổ 6 quả",
				BurstSkillTitle = "Mưa Sầu Riêng",
				BurstSkillDesc = "Thả liên hoàn sầu riêng nổ lan hỗ trợ dọn địch",
				IconPath = "res://assets/sprites/icons/battle/icon_food_durian.png",
				UpgradeCost = 215,
				Range = 355f, FireInterval = 1.80f, BaseDamage = 43, SplashRadius = 86f,
				AmmoCapacity = 6, ReloadSeconds = 4.8f,
				SplatColor = new Color(0.92f, 0.88f, 0.26f, 0.95f)
			},
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.DurianBurst, Tier = 4,
				BranchName = "Sầu Riêng Gai", RoleBadge = "Nổ gai",
				ShortEffect = "Nổ 100px · 52 dmg & khựng đẩy nhẹ 34px",
				BurstSkillTitle = "Mưa Sầu Riêng",
				BurstSkillDesc = "Thả liên hoàn sầu riêng nổ lan hỗ trợ dọn địch",
				IconPath = "res://assets/sprites/icons/battle/icon_food_durian.png",
				UpgradeCost = 295,
				Range = 360f, FireInterval = 1.72f, BaseDamage = 52, SplashRadius = 100f,
				KnockbackX = 34f,
				AmmoCapacity = 6, ReloadSeconds = 4.6f,
				SplatColor = new Color(0.96f, 0.90f, 0.28f, 0.96f)
			}
		},

		// NHÁNH SUY YẾU: Hũ Mắm Tôm — Hoàn thiện trong 4 Bậc (khắc tinh Tank máu trâu về giữa-cuối trận)
		[MarketDefenseBranchId.ShrimpPasteWeaken] = new[]
		{
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.ShrimpPasteWeaken, Tier = 1,
				BranchName = "Hũ Mắm Tôm", RoleBadge = "Suy yếu",
				ShortEffect = "Giảm 10% Công/Giáp + rút 2% máu/s",
				BurstSkillTitle = "Bom Mắm Tôm",
				BurstSkillDesc = "Phủ vũng mắm tím suy yếu & rút % máu diện rộng",
				IconPath = "res://assets/sprites/icons/battle/icon_food_shrimp_paste.png",
				UpgradeCost = BranchUnlockCost,
				Range = 350f, FireInterval = 1.48f, BaseDamage = 16, SplashRadius = 55f,
				WeakenPct = 0.10f, WeakenDuration = 2.4f,
				MaxHpDotPctPerSec = 0.020f, DotDuration = 2.0f, MaxDotCapPerSec = 40,
				AmmoCapacity = 6, ReloadSeconds = 4.5f,
				SplatColor = new Color(0.68f, 0.28f, 0.88f, 0.92f)
			},
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.ShrimpPasteWeaken, Tier = 2,
				BranchName = "Hũ Mắm Tôm", RoleBadge = "Suy yếu",
				ShortEffect = "Giảm 18% Công/Giáp + rút 3.2% máu/s",
				BurstSkillTitle = "Bom Mắm Tôm",
				BurstSkillDesc = "Phủ vũng mắm tím suy yếu & rút % máu diện rộng",
				IconPath = "res://assets/sprites/icons/battle/icon_food_shrimp_paste.png",
				UpgradeCost = 110,
				Range = 355f, FireInterval = 1.42f, BaseDamage = 20, SplashRadius = 75f,
				WeakenPct = 0.18f, WeakenDuration = 2.8f,
				MaxHpDotPctPerSec = 0.032f, DotDuration = 2.4f, MaxDotCapPerSec = 48,
				AmmoCapacity = 7, ReloadSeconds = 4.3f,
				SplatColor = new Color(0.72f, 0.30f, 0.92f, 0.94f)
			},
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.ShrimpPasteWeaken, Tier = 3,
				BranchName = "Hũ Mắm Tôm", RoleBadge = "Suy yếu",
				ShortEffect = "Giảm 26% Công/Giáp + rút 4.4% máu/s",
				BurstSkillTitle = "Bom Mắm Tôm",
				BurstSkillDesc = "Phủ vũng mắm tím suy yếu & rút % máu diện rộng",
				IconPath = "res://assets/sprites/icons/battle/icon_food_shrimp_paste.png",
				UpgradeCost = 165,
				Range = 360f, FireInterval = 1.36f, BaseDamage = 24, SplashRadius = 92f,
				WeakenPct = 0.26f, WeakenDuration = 3.2f,
				MaxHpDotPctPerSec = 0.044f, DotDuration = 2.8f, MaxDotCapPerSec = 55,
				AmmoCapacity = 7, ReloadSeconds = 4.1f,
				SplatColor = new Color(0.76f, 0.32f, 0.95f, 0.95f)
			},
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.ShrimpPasteWeaken, Tier = 4,
				BranchName = "Hũ Mắm Tôm", RoleBadge = "Khắc Tank",
				ShortEffect = "Giảm 34% Công/Giáp + rút 5.8% máu/s (vũng lớn)",
				BurstSkillTitle = "Bom Mắm Tôm",
				BurstSkillDesc = "Phủ vũng mắm tím suy yếu & rút % máu diện rộng",
				IconPath = "res://assets/sprites/icons/battle/icon_food_shrimp_paste.png",
				UpgradeCost = 230,
				Range = 360f, FireInterval = 1.30f, BaseDamage = 28, SplashRadius = 112f,
				WeakenPct = 0.34f, WeakenDuration = 3.6f,
				MaxHpDotPctPerSec = 0.058f, DotDuration = 3.2f, MaxDotCapPerSec = 62,
				AmmoCapacity = 8, ReloadSeconds = 4.0f,
				SplatColor = new Color(0.80f, 0.34f, 1.0f, 0.96f)
			}
		},

		// NHÁNH KHỐNG CHẾ: Chọi Đá Lạnh — Hoàn thiện trong 5 Bậc (vì Đóng Băng cực mạnh nên cần đầu tư sâu nhất!)
		[MarketDefenseBranchId.IceFreeze] = new[]
		{
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.IceFreeze, Tier = 1,
				BranchName = "Chọi Đá Lạnh", RoleBadge = "Làm chậm",
				ShortEffect = "Làm chậm 12% chạy & đánh (1.4s)",
				BurstSkillTitle = "Mưa Đá Lạnh",
				BurstSkillDesc = "Mưa đá lạnh làm chậm mạnh & đóng băng địch sát cổng",
				IconPath = "res://assets/sprites/icons/battle/icon_food_ice.png",
				UpgradeCost = BranchUnlockCost,
				Range = 350f, FireInterval = 1.42f, BaseDamage = 18, SplashRadius = 0f,
				SlowPct = 0.12f, SlowDuration = 1.4f,
				AmmoCapacity = 6, ReloadSeconds = 4.5f,
				SplatColor = new Color(0.45f, 0.88f, 1.0f, 0.92f)
			},
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.IceFreeze, Tier = 2,
				BranchName = "Chọi Đá Lạnh", RoleBadge = "Làm chậm",
				ShortEffect = "Làm chậm 19% (1.6s), sát thương 22",
				BurstSkillTitle = "Mưa Đá Lạnh",
				BurstSkillDesc = "Mưa đá lạnh làm chậm mạnh & đóng băng địch sát cổng",
				IconPath = "res://assets/sprites/icons/battle/icon_food_ice.png",
				UpgradeCost = 95,
				Range = 355f, FireInterval = 1.36f, BaseDamage = 22, SplashRadius = 50f,
				SlowPct = 0.19f, SlowDuration = 1.6f,
				AmmoCapacity = 6, ReloadSeconds = 4.4f,
				SplatColor = new Color(0.46f, 0.90f, 1.0f, 0.93f)
			},
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.IceFreeze, Tier = 3,
				BranchName = "Chọi Đá Lạnh", RoleBadge = "Làm chậm",
				ShortEffect = "Làm chậm 26% (1.8s), nổ vụn đá 70px",
				BurstSkillTitle = "Mưa Đá Lạnh",
				BurstSkillDesc = "Mưa đá lạnh làm chậm mạnh & đóng băng địch sát cổng",
				IconPath = "res://assets/sprites/icons/battle/icon_food_ice.png",
				UpgradeCost = 135,
				Range = 360f, FireInterval = 1.30f, BaseDamage = 26, SplashRadius = 70f,
				SlowPct = 0.26f, SlowDuration = 1.8f,
				AmmoCapacity = 7, ReloadSeconds = 4.2f,
				SplatColor = new Color(0.48f, 0.92f, 1.0f, 0.94f)
			},
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.IceFreeze, Tier = 4,
				BranchName = "Chọi Đá Lạnh", RoleBadge = "Tê cóng",
				ShortEffect = "Làm chậm 32% · Tích 4 cục Đóng băng 0.9s",
				BurstSkillTitle = "Mưa Đá Lạnh",
				BurstSkillDesc = "Mưa đá lạnh làm chậm mạnh & đóng băng địch sát cổng",
				IconPath = "res://assets/sprites/icons/battle/icon_food_ice.png",
				UpgradeCost = 185,
				Range = 360f, FireInterval = 1.24f, BaseDamage = 30, SplashRadius = 82f,
				SlowPct = 0.32f, SlowDuration = 2.0f,
				FreezeStacksRequired = 4, FreezeDuration = 0.9f, FreezeImmunityDuration = 4.2f,
				AmmoCapacity = 7, ReloadSeconds = 4.1f,
				SplatColor = new Color(0.52f, 0.94f, 1.0f, 0.95f)
			},
			new MarketDefenseTierConfig
			{
				BranchId = MarketDefenseBranchId.IceFreeze, Tier = 5,
				BranchName = "Chọi Đá Lạnh", RoleBadge = "Đóng băng",
				ShortEffect = "Chậm 38% · 3 cục Đóng băng từ chân lên đầu 1.3s",
				BurstSkillTitle = "Mưa Đá Lạnh",
				BurstSkillDesc = "Mưa đá lạnh làm chậm mạnh & đóng băng địch sát cổng",
				IconPath = "res://assets/sprites/icons/battle/icon_food_ice.png",
				UpgradeCost = 250,
				Range = 360f, FireInterval = 1.18f, BaseDamage = 34, SplashRadius = 92f,
				SlowPct = 0.38f, SlowDuration = 2.2f,
				FreezeStacksRequired = 3, FreezeDuration = 1.3f, FreezeImmunityDuration = 4.0f,
				AmmoCapacity = 8, ReloadSeconds = 4.0f,
				SplatColor = new Color(0.58f, 0.96f, 1.0f, 0.96f)
			}
		}
	};

	public static int GetMaxTier(MarketDefenseBranchId branch)
	{
		if (branch == MarketDefenseBranchId.TomatoBase) return 0;
		return BranchTiers.TryGetValue(branch, out var tiers) ? tiers.Length : 3;
	}

	public static MarketDefenseTierConfig GetConfig(MarketDefenseBranchId branch, int tier)
	{
		if (branch == MarketDefenseBranchId.TomatoBase || tier <= 0)
		{
			return TomatoLv1;
		}

		if (BranchTiers.TryGetValue(branch, out var tiers) && tiers.Length > 0)
		{
			int idx = Mathf.Clamp(tier - 1, 0, tiers.Length - 1);
			return tiers[idx];
		}

		return TomatoLv1;
	}

	public static int GetNextUpgradeCost(MarketDefenseBranchId branch, int currentTier)
	{
		if (branch == MarketDefenseBranchId.TomatoBase || currentTier <= 0)
		{
			return BranchUnlockCost;
		}
		if (BranchTiers.TryGetValue(branch, out var tiers) && currentTier < tiers.Length)
		{
			return tiers[currentTier].UpgradeCost;
		}
		return 0;
	}

	/// <summary>
	/// 3 nhánh chủ lực hiển thị dạng 3 thẻ lõi TFT nổi trực tiếp giữa màn hình (gọn, to rõ, cân bằng theo độ sâu cấp bậc).
	/// </summary>
	public static IReadOnlyList<MarketDefenseBranchChoiceView> GetSelectableBranches() => new[]
	{
		new MarketDefenseBranchChoiceView
		{
			BranchId = MarketDefenseBranchId.IceFreeze,
			Title = "Chọi Đá Lạnh",
			RoleBadge = "Khống chế · Đóng băng",
			TierDepthBadge = "5 bậc nâng cấp",
			Tier1Summary = "Làm chậm chạy & đánh tăng dần theo bậc",
			MaxTierSummary = "Bậc 5: Đóng băng từ chân lên đầu 1.3s",
			IconPath = "res://assets/sprites/icons/battle/icon_food_ice.png",
			AccentColor = new Color(0.20f, 0.64f, 0.90f, 1f)
		},
		new MarketDefenseBranchChoiceView
		{
			BranchId = MarketDefenseBranchId.ShrimpPasteWeaken,
			Title = "Hũ Mắm Tôm",
			RoleBadge = "Suy yếu · Trị Tank",
			TierDepthBadge = "4 bậc nâng cấp",
			Tier1Summary = "Giảm Công/Giáp + rút % máu theo giây",
			MaxTierSummary = "Bậc 4: -34% Công/Giáp & 5.8% máu/s",
			IconPath = "res://assets/sprites/icons/battle/icon_food_shrimp_paste.png",
			AccentColor = new Color(0.60f, 0.24f, 0.80f, 1f)
		},
		new MarketDefenseBranchChoiceView
		{
			BranchId = MarketDefenseBranchId.DurianBurst,
			Title = "Sầu Riêng Gai",
			RoleBadge = "Sát thương nổ lan",
			TierDepthBadge = "4 bậc nâng cấp",
			Tier1Summary = "Nổ lan hẹp hỗ trợ dọn lính (ném chậm nặng tay)",
			MaxTierSummary = "Bậc 4: Nổ 100px (52 dmg) + khựng đẩy nhẹ",
			IconPath = "res://assets/sprites/icons/battle/icon_food_durian.png",
			AccentColor = new Color(0.68f, 0.58f, 0.12f, 1f)
		}
	};
}
