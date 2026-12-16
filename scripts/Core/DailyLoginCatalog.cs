using System.Collections.Generic;
using Godot;

namespace MarketMobile.Core;

public sealed class DailyLoginRewardMeta
{
	public int Day { get; init; }
	public string Title { get; init; }
	public string AmountLabel { get; init; }
	public string DetailText { get; init; }
	public int Coins { get; init; }
	public int Rau { get; init; }
	public int GachaTickets { get; init; }
	public string ItemId { get; init; }
	public int ItemAmount { get; init; }
	public string IconPath { get; init; }
	public Color IconTint { get; init; } = Colors.White;
	public bool IsMilestone { get; init; }
	public string MilestoneTag { get; init; } = string.Empty;

	public string BuildSummaryText()
	{
		var parts = new List<string>(3);
		if (Coins > 0) parts.Add($"+{Coins:N0} Vàng");
		if (Rau > 0) parts.Add($"+{Rau:N0} Rau sạch");
		if (GachaTickets > 0) parts.Add($"+{GachaTickets} Vé rương");
		if (!string.IsNullOrWhiteSpace(ItemId) && ItemAmount > 0)
		{
			string itemName = GameCatalog.FindConsumable(ItemId)?.Name
				?? GameCatalog.FindGiftBag(ItemId)?.Name
				?? Title;
			parts.Add($"x{ItemAmount} {itemName}");
		}
		return parts.Count > 0 ? string.Join(" · ", parts) : DetailText;
	}
}

/// <summary>
/// Bảng quà điểm danh 14 ngày tăng dần giá trị (khớp 1-1 với DAILY_LOGIN_REWARDS ở Market_Backend).
/// </summary>
public static class DailyLoginCatalog
{
	public const int TotalDays = 14;

	public static readonly DailyLoginRewardMeta[] Days =
	{
		new()
		{
			Day = 1,
			Title = "Vàng Khởi Nghiệp",
			AmountLabel = "+200",
			DetailText = "+200 Vàng",
			Coins = 200,
			IconPath = "res://assets/sprites/icons/coin.png"
		},
		new()
		{
			Day = 2,
			Title = "Trà Đá Hồi Sức",
			AmountLabel = "x2",
			DetailText = "x2 Trà Đá Hồi Sức",
			ItemId = "item_tra_da",
			ItemAmount = 2,
			IconPath = "res://assets/sprites/icons/social/emotion.png",
			IconTint = new Color(0.55f, 0.95f, 1.0f, 1f)
		},
		new()
		{
			Day = 3,
			Title = "Rau Sạch Tươi",
			AmountLabel = "+30",
			DetailText = "+30 Rau sạch",
			Rau = 30,
			IconPath = "res://assets/sprites/icons/rau.png"
		},
		new()
		{
			Day = 4,
			Title = "Vàng Sạp Hàng",
			AmountLabel = "+400",
			DetailText = "+400 Vàng",
			Coins = 400,
			IconPath = "res://assets/sprites/icons/coin.png"
		},
		new()
		{
			Day = 5,
			Title = "Nước Mía Tăng Lực",
			AmountLabel = "x2",
			DetailText = "x2 Nước Mía Tăng Lực",
			ItemId = "item_nuoc_mia",
			ItemAmount = 2,
			IconPath = "res://assets/sprites/icons/upgrade.png",
			IconTint = new Color(1.0f, 0.85f, 0.35f, 1f)
		},
		new()
		{
			Day = 6,
			Title = "Vé Rương May Mắn",
			AmountLabel = "x1",
			DetailText = "+1 Vé rương may mắn",
			GachaTickets = 1,
			IconPath = "res://assets/sprites/icons/ticket.png"
		},
		new()
		{
			Day = 7,
			Title = "Túi Lộc Tuần 1",
			AmountLabel = "500V + 1 Lộc",
			DetailText = "+500 Vàng · x1 Túi Lộc Phiên Chợ",
			Coins = 500,
			ItemId = "gift_loc_cho",
			ItemAmount = 1,
			IconPath = "res://assets/sprites/icons/ruong_vang_cho.png",
			IsMilestone = true,
			MilestoneTag = "MỐC 7 NGÀY"
		},
		new()
		{
			Day = 8,
			Title = "Vàng Thương Lái",
			AmountLabel = "+600",
			DetailText = "+600 Vàng",
			Coins = 600,
			IconPath = "res://assets/sprites/icons/coin.png"
		},
		new()
		{
			Day = 9,
			Title = "Rau Sạch Chợ Sớm",
			AmountLabel = "+60",
			DetailText = "+60 Rau sạch",
			Rau = 60,
			IconPath = "res://assets/sprites/icons/rau.png"
		},
		new()
		{
			Day = 10,
			Title = "Bùa X2 Doanh Thu",
			AmountLabel = "x2",
			DetailText = "x2 Bùa X2 Doanh Thu",
			ItemId = "item_bua_x2",
			ItemAmount = 2,
			IconPath = "res://assets/sprites/icons/coin.png",
			IconTint = new Color(1.0f, 0.90f, 0.45f, 1f)
		},
		new()
		{
			Day = 11,
			Title = "Vàng Đại Lý",
			AmountLabel = "+900",
			DetailText = "+900 Vàng",
			Coins = 900,
			IconPath = "res://assets/sprites/icons/coin.png"
		},
		new()
		{
			Day = 12,
			Title = "Vé Rương May Mắn",
			AmountLabel = "x2",
			DetailText = "+2 Vé rương may mắn",
			GachaTickets = 2,
			IconPath = "res://assets/sprites/icons/ticket.png"
		},
		new()
		{
			Day = 13,
			Title = "Rau Sạch Thượng Hạng",
			AmountLabel = "+120",
			DetailText = "+120 Rau sạch",
			Rau = 120,
			IconPath = "res://assets/sprites/icons/rau.png"
		},
		new()
		{
			Day = 14,
			Title = "Đại Rương Thương Lái",
			AmountLabel = "2,000V + 3 Vé",
			DetailText = "+2,000 Vàng · +3 Vé rương · x2 Túi Lộc Phiên Chợ",
			Coins = 2000,
			GachaTickets = 3,
			ItemId = "gift_loc_cho",
			ItemAmount = 2,
			IconPath = "res://assets/sprites/icons/animation_chest/chest_full_00.png",
			IsMilestone = true,
			MilestoneTag = "ĐẠI THƯỞNG"
		}
	};

	public static DailyLoginRewardMeta GetDay(int day)
	{
		if (day < 1 || day > Days.Length) return Days[0];
		return Days[day - 1];
	}
}
