using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Godot;

namespace MarketMobile.Core;

public enum PlayMatchType
{
	Normal = 0,
	Ranked = 1,
	Bot = 2,
	Custom = 3
}

public enum TeamMode
{
	Solo1v1 = 0,
	Duo2v2 = 1
}

public enum BotDifficulty
{
	Easy = 0,
	Medium = 1,
	Hard = 2
}

public sealed class MapMeta
{
	public string Id { get; init; }
	public string Name { get; init; }
	public string Subtitle { get; init; }
	public string TexturePath { get; init; }
	public string ScenePath { get; init; } = "res://scenes/gameplay/map_01_market_village.tscn";
	public string ScenePath2v2 { get; init; } = "";
	public Color BannerTint { get; init; } = Colors.White;
	public Color TitleColor { get; init; } = Colors.White;
	public bool AllowInRanked { get; init; } = true;
	public bool AllowIn1v1 { get; init; } = true;
	public bool AllowIn2v2 { get; init; } = false;
	public bool IsComingSoon { get; init; } = false;
}

public sealed class ConsumableItemMeta
{
	public string Id { get; init; }
	public string Name { get; init; }
	public string Tag { get; init; }
	public string Summary { get; init; }
	public string Description { get; init; }
	public int Price { get; init; }
	public CurrencyType Currency { get; init; }
	public string IconPath { get; init; }
	public Color IconTint { get; init; } = Colors.White;
	public bool IsConsumable { get; init; } = false;
}

public sealed class SkinItemMeta
{
	public string Id { get; init; }
	public string Name { get; init; }
	public string Tag { get; init; }
	public string Summary { get; init; }
	public string Description { get; init; }
	public int Price { get; init; }
	public CurrencyType Currency { get; init; }
	public string IconPath { get; init; }
	public Color IconTint { get; init; } = Colors.White;
}

public sealed class GiftBagMeta
{
	public string Id { get; init; }
	public string Name { get; init; }
	public string Tag { get; init; }
	public string Summary { get; init; }
	public string Description { get; init; }
	public string IconPath { get; init; }
	public Color IconTint { get; init; } = Colors.White;
}

public sealed class FriendMeta
{
	public string Id { get; init; }
	public string PlayerCode { get; init; }
	public string Name { get; init; }
	public int AvatarStyleIndex { get; init; } = 0;
	public int Level { get; init; } = 1;
	public int RankTier { get; init; } = 0;
	public string RelationshipStatus { get; init; } = "none";
	public bool IsOnline { get; init; } = true;
	public bool IsInMatch { get; init; } = false;
	public int AffinityPoints { get; init; } = 0;
	public int AffinityLevel { get; init; } = 0;

	public string DisplayCode => !string.IsNullOrWhiteSpace(PlayerCode) ? PlayerCode : Id;
}

public sealed class StickerMeta
{
	public string Id { get; init; }
	public string PackId { get; init; }
	public string Label { get; init; }
	public string TexturePath { get; init; }
}

public sealed class StickerPackMeta
{
	public string Id { get; init; }
	public string Name { get; init; }
	public string CoverPath { get; init; }
	public StickerMeta[] Items { get; init; }
}

public sealed class RankTierMeta
{
	public int Index { get; init; }
	public string Name { get; init; }
	public int MinRp { get; init; }
	public string IconPath { get; init; }
	public Color AccentColor { get; init; }
	public int RewardGold { get; init; }
	public int RewardRau { get; init; }
	public int RewardTickets { get; init; }
}

/// <summary>
/// Danh mục vật phẩm và trang phục dùng chung giữa Cửa hàng và Túi đồ.
/// </summary>
public static class GameCatalog
{
	public const float RedRadishIntervalSeconds = 3.0f;
	public const float WhiteRadishIntervalSeconds = 5.0f;
	public const int MaxCustomSpectators = 4;
	public static readonly int[] AllowedSpectatorPresets = { 0, 2, 4 };

	public static int NormalizeSpectatorCount(int raw)
	{
		if (raw <= 0) return 0;
		if (raw <= 2) return 2;
		return MaxCustomSpectators;
	}

	public static readonly FriendMeta[] SampleFriends =
	{
		new() { Id = "100001", Name = "Nguyễn Trọng Nhân", IsOnline = true },
		new() { Id = "100002", Name = "Trần Minh Khoa", IsOnline = true },
		new() { Id = "100003", Name = "Lê Hoàng Nam", IsOnline = true },
		new() { Id = "100004", Name = "Phạm Gia Bảo", IsOnline = true },
		new() { Id = "100005", Name = "Võ Thanh Tùng", IsOnline = true, IsInMatch = true },
		new() { Id = "100006", Name = "Nguyễn Thị Mai", IsOnline = true },
		new() { Id = "100007", Name = "Đặng Quốc Huy", IsOnline = true },
		new() { Id = "100008", Name = "Bùi Ngọc Anh", IsOnline = true },
		new() { Id = "100009", Name = "Huỳnh Tấn Phát", IsOnline = true, IsInMatch = true },
		new() { Id = "100010", Name = "Đỗ Khánh Linh", IsOnline = true },
		new() { Id = "100011", Name = "Phan Văn Đức", IsOnline = true },
		new() { Id = "100012", Name = "Ngô Thùy Dương", IsOnline = false },
		new() { Id = "100013", Name = "Lý Minh Tuấn", IsOnline = false },
		new() { Id = "100014", Name = "Trương Hoàng Phúc", IsOnline = true },
		new() { Id = "100015", Name = "Cao Thảo Vy", IsOnline = false }
	};

	public static readonly FriendMeta[] SearchablePlayers =
	{
		new() { Id = "200101", Name = "Thành Lợi", IsOnline = true },
		new() { Id = "200102", Name = "Anh Tèo", IsOnline = true },
		new() { Id = "200103", Name = "Chị Hằng", IsOnline = true },
		new() { Id = "200104", Name = "Chú Cuội", IsOnline = true },
		new() { Id = "200105", Name = "Hai Lúa Miền Tây", IsOnline = true },
		new() { Id = "200106", Name = "Sát Thủ Rau Củ", IsOnline = false },
		new() { Id = "200107", Name = "Vua Chợ Đêm", IsOnline = true },
		new() { Id = "200108", Name = "Bà Năm Bán Cá", IsOnline = false },
		new() { Id = "200109", Name = "Cô Ba Sài Gòn", IsOnline = true },
		new() { Id = "200110", Name = "Đại Gia Hạt Dẻ", IsOnline = true }
	};

	public static readonly FriendMeta[] SampleFriendRequests =
	{
		new() { Id = "300101", Name = "Nguyễn Minh Anh", IsOnline = true },
		new() { Id = "300102", Name = "Trần Quốc Bảo", IsOnline = true },
		new() { Id = "300103", Name = "Lê Thu Hà", IsOnline = false },
		new() { Id = "300104", Name = "Phạm Tuấn Kiệt", IsOnline = true },
		new() { Id = "300105", Name = "Hoàng Gia Hân", IsOnline = true },
		new() { Id = "300106", Name = "Vũ Đức Mạnh", IsOnline = false }
	};

	public static readonly ConsumableItemMeta[] Consumables =
	{
		new()
		{
			Id = "item_tra_da", Name = "Bình Trà Thảo Mộc", Tag = "Hồi phục",
			Summary = "Hồi +45% Máu & giải khống chế",
			Description = "Ấm trà thảo mộc thanh nhiệt hồi ngay 45% Máu và hóa giải toàn bộ đóng băng, làm chậm, suy yếu cho đội hình đang trên sân.",
			Price = 150, Currency = CurrencyType.Gold,
			IconPath = "res://assets/sprites/icons/battle/icon_item_herbal_tea.png", IconTint = Colors.White,
			IsConsumable = true
		},
		new()
		{
			Id = "item_gio_hang", Name = "Trống Thúc Chợ", Tag = "Hào khí",
			Summary = "+35% Tốc chạy & +20% Tốc đánh (14s)",
			Description = "Hồi trống chợ vang dội thúc toàn quân xung phong, tăng 35% tốc chạy và 20% tốc độ ra đòn trong 14 giây.",
			Price = 250, Currency = CurrencyType.Gold,
			IconPath = "res://assets/sprites/icons/battle/icon_item_market_drum.png", IconTint = Colors.White,
			IsConsumable = false
		},
		new()
		{
			Id = "item_nuoc_mia", Name = "Ớt Hiểm Cay Nồng", Tag = "Tấn công",
			Summary = "+30% Sát thương toàn đội (16s)",
			Description = "Vị cay bùng lửa giúp toàn bộ tiểu thương phe ta tăng mạnh 30% sát thương đòn đánh trong 16 giây.",
			Price = 200, Currency = CurrencyType.Gold,
			IconPath = "res://assets/sprites/icons/battle/icon_item_chili_fire.png", IconTint = Colors.White,
			IsConsumable = true
		},
		new()
		{
			Id = "item_bua_x2", Name = "Lộc Vàng Thần Tài", Tag = "Kinh tế",
			Summary = "+60 Tiền lẻ & nhân đôi Tiền lẻ (20s)",
			Description = "Thỉnh lộc khai trương: nhận ngay 60 Tiền lẻ tức thì và nhân đôi toàn bộ Tiền lẻ thu được trong 20 giây.",
			Price = 80, Currency = CurrencyType.Rau,
			IconPath = "res://assets/sprites/icons/battle/icon_item_lucky_gold.png", IconTint = Colors.White,
			IsConsumable = true
		},
		new()
		{
			Id = "item_hat_giong", Name = "Gánh Bội Thu", Tag = "Thu hoạch",
			Summary = "+4 CCĐ, +2 CCT & +60% tốc sinh (10s)",
			Description = "Gánh rau củ đầy ắp: thu hoạch tức thì 4 Củ cải Đỏ, 2 Củ cải Trắng và tăng +60% tốc sinh cả 2 loại trong 10 giây.",
			Price = 400, Currency = CurrencyType.Gold,
			IconPath = "res://assets/sprites/icons/battle/icon_item_harvest_basket.png", IconTint = Colors.White,
			IsConsumable = true
		},
		new()
		{
			Id = "item_giap_noi", Name = "Chiêng Đồng Hộ Chợ", Tag = "Phòng thủ",
			Summary = "Giảm 30% sát thương (14s) & +220 HP Chợ",
			Description = "Tiếng chiêng đồng cổ tạo kết giới giảm 30% sát thương nhận trong 14 giây và lập tức gia cố +220 Máu cho Chợ Ta.",
			Price = 120, Currency = CurrencyType.Rau,
			IconPath = "res://assets/sprites/icons/battle/icon_item_bronze_gong.png", IconTint = Colors.White,
			IsConsumable = false
		},
		new()
		{
			Id = "item_boost_ccd", Name = "Tăng tốc CCĐ", Tag = "Tài nguyên",
			Summary = "+60% tốc sinh Củ cải Đỏ (12s)",
			Description = "Bón phân hữu cơ siêu tốc cho luống Củ cải Đỏ, tăng 60% tốc độ thu hoạch trong 12 giây.",
			Price = 180, Currency = CurrencyType.Gold,
			IconPath = "res://assets/sprites/icons/battle/icon_boost_ccd.png", IconTint = Colors.White,
			IsConsumable = true
		},
		new()
		{
			Id = "item_boost_cct", Name = "Tăng tốc CCT", Tag = "Tài nguyên",
			Summary = "+60% tốc sinh Củ cải Trắng (12s)",
			Description = "Kích hoạt tưới tiêu tự động cho luống Củ cải Trắng, tăng 60% tốc độ thu hoạch trong 12 giây.",
			Price = 200, Currency = CurrencyType.Gold,
			IconPath = "res://assets/sprites/icons/battle/icon_boost_cct.png", IconTint = Colors.White,
			IsConsumable = true
		},
		new()
		{
			Id = "item_boost_spawn", Name = "Gọi quân nhanh", Tag = "Chiến thuật",
			Summary = "-45% hồi chiêu gọi quân (15s)",
			Description = "Rút ngắn 45% thời gian chờ triển khai toàn bộ tiểu thương trong 15 giây để dồn đợt tổng công.",
			Price = 220, Currency = CurrencyType.Gold,
			IconPath = "res://assets/sprites/icons/battle/icon_boost_spawn.png", IconTint = Colors.White,
			IsConsumable = true
		},
		new()
		{
			Id = "item_the_doi_ten", Name = "Lệnh Bài Đổi Danh", Tag = "Hồ sơ",
			Summary = "Đổi tên tiểu thương 1 lần",
			Description = "Lệnh bài khắc tên giúp bạn đổi danh hiệu hiển thị mới trong Hồ Sơ Tiểu Thương (tốn 1 Lệnh bài mỗi lần đổi).",
			Price = 500, Currency = CurrencyType.Gold,
			IconPath = "res://assets/sprites/icons/battle/icon_item_rename_scroll.png", IconTint = Colors.White,
			IsConsumable = false
		}
	};

	/// <summary>
	/// Khóa tạm thời tính năng Trang phục ở cả màn Nhân vật và Cửa hàng cho tới khi hoàn tất bộ skin riêng cho từng nhân vật.
	/// Đổi thành false khi sẵn sàng mở bán & trang bị skin.
	/// </summary>
	public static readonly bool IsSkinsFeatureLocked = true;

	public static readonly SkinItemMeta[] Skins =
	{
		new()
		{
			Id = "outfit_default", Name = "Áo Dài Đỏ", Tag = "Mặc định",
			Summary = "Trang phục gốc Bà Bảy",
			Description = "Bộ áo dài truyền thống đã mở sẵn và đồng bộ với mục Nhân vật.",
			Price = 0, Currency = CurrencyType.Gold,
			IconPath = "res://assets/sprites/icons/ao_dai.png", IconTint = Colors.White
		},
		new()
		{
			Id = "hat_pink", Name = "Nón Hoa Hồng", Tag = "Phụ kiện",
			Summary = "Đồng bộ mục Nhân vật",
			Description = "Chiếc nón thanh lịch dành riêng cho Bà Bảy. Mua 1 lần dùng chung ở cả hai mục.",
			Price = 1500, Currency = CurrencyType.Gold,
			IconPath = "res://assets/sprites/icons/hat_pink.png", IconTint = Colors.White
		},
		new()
		{
			Id = "skin_apron_gold", Name = "Áo Dài Hoàng Kim", Tag = "Hiếm",
			Summary = "+5% Vàng rơi thêm",
			Description = "Phiên bản áo dài sắc vàng rực rỡ dành cho tiểu thương nổi bật nhất chợ.",
			Price = 350, Currency = CurrencyType.Rau,
			IconPath = "res://assets/sprites/icons/ao_dai.png", IconTint = new Color(1.0f, 0.88f, 0.42f, 1f)
		},
		new()
		{
			Id = "skin_hat_jade", Name = "Nón Ngọc Bích", Tag = "Độc quyền",
			Summary = "Nổi bật khi đứng sảnh",
			Description = "Chiếc nón ánh ngọc bích mát mắt, mở khóa bằng Rau sạch.",
			Price = 450, Currency = CurrencyType.Rau,
			IconPath = "res://assets/sprites/icons/hat_pink.png", IconTint = new Color(0.55f, 1.0f, 0.85f, 1f)
		},
		new()
		{
			Id = "skin_night_violet", Name = "Áo Dài Chợ Đêm", Tag = "Đặc biệt",
			Summary = "Sắc tím đèn lồng",
			Description = "Trang phục tím huyền ảo lấy cảm hứng từ phiên chợ đêm lung linh.",
			Price = 2800, Currency = CurrencyType.Gold,
			IconPath = "res://assets/sprites/icons/ao_dai.png", IconTint = new Color(0.75f, 0.58f, 1.0f, 1f)
		}
	};

	public static readonly GiftBagMeta[] GiftBags =
	{
		new()
		{
			Id = "gift_tan_thu", Name = "Túi Quà Tân Thủ", Tag = "Túi quà",
			Summary = "+300 Vàng · +50 Rau · x2 Bình Trà Thảo Mộc",
			Description = "Phần quà chào mừng tiểu thương mới ra chợ. Mở ngay để nhận Vàng, Rau sạch và Bình Trà Thảo Mộc!",
			IconPath = "res://assets/sprites/icons/animation_chest/chest_full_00.png", IconTint = Colors.White
		},
		new()
		{
			Id = "gift_loc_cho", Name = "Túi Lộc Phiên Chợ", Tag = "Quà may mắn",
			Summary = "Ngẫu nhiên Vàng, Rau & Vật phẩm",
			Description = "Mở ra để nhận ngẫu nhiên Vàng, Rau sạch hoặc vật phẩm chiến thuật hỗ trợ giao tranh.",
			IconPath = "res://assets/sprites/icons/battle/icon_item_gift_pouch.png", IconTint = Colors.White
		}
	};

	public static readonly MapMeta[] Maps =
	{
		new()
		{
			Id = "map_cho_dau_moi",
			Name = "Chợ Đầu Mối",
			Subtitle = "Bản đồ 1v1 · Nhịp độ cân bằng",
			TexturePath = "res://assets/sprites/ui/maps/map_cho_dau_moi.png",
			ScenePath = "res://scenes/gameplay/map_1.tscn",
			BannerTint = Colors.White,
			TitleColor = new Color(1.0f, 0.94f, 0.60f, 1f),
			AllowInRanked = true,
			AllowIn1v1 = true,
			AllowIn2v2 = false
		},
		new()
		{
			Id = "map_nga_tu_thu_duc",
			Name = "Ngã Tư Thủ Đức",
			Subtitle = "Bản đồ 1v1 · Đang hoàn thiện",
			TexturePath = "res://assets/sprites/ui/maps/map_nga_tu_thu_duc.png",
			ScenePath = "res://scenes/gameplay/map_01_market_village.tscn",
			BannerTint = Colors.White,
			TitleColor = new Color(1.0f, 0.86f, 0.56f, 1f),
			AllowInRanked = false,
			AllowIn1v1 = true,
			AllowIn2v2 = false,
			IsComingSoon = true
		},
		new()
		{
			Id = "map_2v2_cho_phien",
			Name = "Ngã Tư Chợ Phiên",
			Subtitle = "Bản đồ 2v2 · Ngã tư 4 nhánh đồng đội",
			TexturePath = "res://assets/sprites/ui/maps/map_2v2_cho_phien.png",
			ScenePath = "res://scenes/gameplay/map_2v2_cho_phien.tscn",
			ScenePath2v2 = "res://scenes/gameplay/map_2v2_cho_phien.tscn",
			BannerTint = Colors.White,
			TitleColor = new Color(1.0f, 0.94f, 0.58f, 1f),
			AllowInRanked = true,
			AllowIn1v1 = false,
			AllowIn2v2 = true
		},
		new()
		{
			Id = "map_sap_ra_mat",
			Name = "Sắp Ra Mắt",
			Subtitle = "Đang xây dựng thêm khu chợ mới",
			TexturePath = "res://assets/sprites/ui/maps/map_sap_ra_mat.png",
			BannerTint = Colors.White,
			TitleColor = new Color(0.92f, 0.93f, 0.98f, 0.96f),
			AllowInRanked = false,
			AllowIn1v1 = true,
			AllowIn2v2 = true,
			IsComingSoon = true
		}
	};

	// Khóa tạm chế độ 2v2 khi đang hoàn thiện (đổi thành false để mở khóa lại toàn hệ thống)
	public static readonly bool Is2v2Locked = true;

	public static TeamMode NormalizeAvailableTeamMode(TeamMode mode) =>
		Is2v2Locked && mode == TeamMode.Duo2v2 ? TeamMode.Solo1v1 : mode;

	public const string Default1v1MapId = "map_cho_dau_moi";
	public const string Default2v2MapId = "map_2v2_cho_phien";
	public const string Default2v2ScenePath = "res://scenes/gameplay/map_2v2_cho_phien.tscn";

	public static MapMeta FindMapExact(string mapId)
	{
		if (string.IsNullOrWhiteSpace(mapId)) return null;
		foreach (var m in Maps)
		{
			if (string.Equals(m.Id, mapId, StringComparison.Ordinal)) return m;
		}
		return null;
	}

	public static MapMeta FindMap(string mapId)
	{
		return FindMapExact(mapId) ?? Maps[0];
	}

	public static bool IsMapAllowedForMode(MapMeta map, TeamMode mode)
	{
		if (map == null) return false;
		return mode == TeamMode.Duo2v2 ? map.AllowIn2v2 : map.AllowIn1v1;
	}

	public static bool IsMapPlayableFor(MapMeta map, TeamMode mode, PlayMatchType playType = PlayMatchType.Normal)
	{
		if (map == null || map.IsComingSoon) return false;
		if (!IsMapAllowedForMode(map, mode)) return false;
		if (playType == PlayMatchType.Ranked && !map.AllowInRanked) return false;
		return true;
	}

	public static MapMeta GetDefaultMapForMode(TeamMode mode, PlayMatchType playType = PlayMatchType.Normal)
	{
		string preferredId = mode == TeamMode.Duo2v2 ? Default2v2MapId : Default1v1MapId;
		var preferred = FindMapExact(preferredId);
		if (IsMapPlayableFor(preferred, mode, playType)) return preferred;

		foreach (var m in Maps)
		{
			if (IsMapPlayableFor(m, mode, playType)) return m;
		}
		foreach (var m in Maps)
		{
			if (!m.IsComingSoon && IsMapAllowedForMode(m, mode)) return m;
		}
		return Maps[0];
	}

	public static MapMeta ResolveMapForMode(string mapId, TeamMode mode, PlayMatchType playType = PlayMatchType.Normal)
	{
		var exact = FindMapExact(mapId);
		if (IsMapPlayableFor(exact, mode, playType)) return exact;
		return GetDefaultMapForMode(mode, playType);
	}

	public static List<MapMeta> GetMapsForMode(TeamMode mode, bool rankedOnly = false)
	{
		var list = new List<MapMeta>();
		foreach (var m in Maps)
		{
			if (!IsMapAllowedForMode(m, mode)) continue;
			if (rankedOnly && (!m.AllowInRanked || m.IsComingSoon)) continue;
			list.Add(m);
		}
		return list;
	}

	public static string GetScenePathForMode(string mapId, TeamMode mode)
	{
		var map = ResolveMapForMode(mapId, mode);
		if (mode == TeamMode.Duo2v2)
		{
			if (!string.IsNullOrWhiteSpace(map.ScenePath2v2)) return map.ScenePath2v2;
			if (!string.IsNullOrWhiteSpace(map.ScenePath)) return map.ScenePath;
			return Default2v2ScenePath;
		}
		return map.ScenePath;
	}

	public static string GetPlayTypeShortLabel(PlayMatchType type) => type switch
	{
		PlayMatchType.Ranked => "Xếp hạng",
		PlayMatchType.Bot => "Đấu máy",
		PlayMatchType.Custom => "Custom",
		_ => "Thường"
	};

	public static string GetTeamModeLabel(TeamMode mode) => mode == TeamMode.Duo2v2 ? "2 VS 2" : "1 VS 1";

	public static string GetBotDifficultyLabel(BotDifficulty diff) => diff switch
	{
		BotDifficulty.Hard => "Khó",
		BotDifficulty.Medium => "Vừa",
		_ => "Dễ"
	};

	// Tên đấu máy ngẫu nhiên lấy cảm hứng từ dàn tiểu thương trong game (không dùng "Bot #1 / Bot #2")
	private static readonly string[] BotTraderNamePool =
	{
		"Bà Bảy Đầu Chợ",
		"Chú Tư Bán Cá",
		"Bé Ba Bán Hoa",
		"Cậu Năm Shipper",
		"Tý Chuột Lanh Lợi",
		"Ông Chín Bán Kem",
		"Cô Sáu Sạp Rau",
		"Dì Tám Hàng Chè",
		"Anh Hai Xe Đẩy",
		"Chị Bảy Cá Kho",
		"Bác Ba Miệt Vườn",
		"Út Nhỏ Trái Cây"
	};

	private static string _activeBotAllyName = "Bé Ba Bán Hoa";
	private static string _activeBotEnemy1Name = "Chú Tư Bán Cá";
	private static string _activeBotEnemy2Name = "Ông Chín Bán Kem";
	private static int _activeBotAllyAvatar = 2;
	private static int _activeBotEnemy1Avatar = 1;
	private static int _activeBotEnemy2Avatar = 3;

	public static void RollBotParticipantsForMatch()
	{
		var pool = new List<string>(BotTraderNamePool);
		var rng = new System.Random();
		string PopRandom()
		{
			int idx = rng.Next(pool.Count);
			string picked = pool[idx];
			pool.RemoveAt(idx);
			return picked;
		}
		_activeBotAllyName = PopRandom();
		_activeBotEnemy1Name = PopRandom();
		_activeBotEnemy2Name = PopRandom();
		_activeBotAllyAvatar = rng.Next(0, PlayerAvatarCatalog.Count);
		_activeBotEnemy1Avatar = rng.Next(0, PlayerAvatarCatalog.Count);
		_activeBotEnemy2Avatar = rng.Next(0, PlayerAvatarCatalog.Count);
	}

	public static string GetActiveBotAllyName() => _activeBotAllyName;
	public static string GetActiveBotEnemyName(int index) => index == 0 ? _activeBotEnemy1Name : _activeBotEnemy2Name;
	public static int GetActiveBotAllyAvatar() => _activeBotAllyAvatar;
	public static int GetActiveBotEnemyAvatar(int index) => index == 0 ? _activeBotEnemy1Avatar : _activeBotEnemy2Avatar;

	public static ConsumableItemMeta FindConsumable(string itemId)
	{
		if (string.IsNullOrEmpty(itemId)) return null;
		foreach (var item in Consumables)
		{
			if (item.Id == itemId) return item;
		}
		return null;
	}

	public static GiftBagMeta FindGiftBag(string giftId)
	{
		if (string.IsNullOrEmpty(giftId)) return null;
		foreach (var bag in GiftBags)
		{
			if (bag.Id == giftId) return bag;
		}
		return null;
	}

	private static StickerMeta[] BuildStickerPackItems(string packId, string folder, params string[] labels)
	{
		var items = new StickerMeta[labels.Length];
		for (int i = 0; i < labels.Length; i++)
		{
			string code = $"{packId}_{(i + 1):D2}";
			items[i] = new StickerMeta
			{
				Id = code,
				PackId = packId,
				Label = labels[i],
				TexturePath = $"res://assets/sprites/stickers/packs/{folder}/{code}.png"
			};
		}
		return items;
	}

	public static readonly StickerPackMeta[] StickerPacks =
	{
		new()
		{
			Id = "vit_non_la",
			Name = "Vịt Nón Lá",
			CoverPath = "res://assets/sprites/stickers/packs/vit_non_la/vit_non_la_01.png",
			Items = BuildStickerPackItems(
				"vit_non_la", "vit_non_la",
				"Xin chào", "Thả tim", "Cười tít", "Cố lên!",
				"Ngại quá", "Quá đỉnh", "Ngủ khò", "Hết tiền"
			)
		},
		new()
		{
			Id = "cu_cai_cho",
			Name = "Bé Củ Cải",
			CoverPath = "res://assets/sprites/stickers/packs/cu_cai_cho/cu_cai_cho_01.png",
			Items = BuildStickerPackItems(
				"cu_cai_cho", "cu_cai_cho",
				"Đắt hàng!", "Chiến thôi!", "Cứu tui!", "Chốt đơn!",
				"Ngon lành!", "Hú hồn!", "Cạn lời...", "Vô địch!"
			)
		}
	};

	public static readonly string[] QuickChatPhrases =
	{
		"Làm ván 1v1 giao hữu không?",
		"Lập phòng nhé!",
		"Đợi mình xíu nha!",
		"Sẵn sàng rồi nè!",
		"Hay quá bạn ơi!",
		"Cố lên nào!",
		"Thiếu 1 người nữa!",
		"Trận hay, cảm ơn nha!"
	};

	public static StickerMeta FindSticker(string stickerId)
	{
		if (string.IsNullOrEmpty(stickerId)) return null;
		foreach (var pack in StickerPacks)
		{
			foreach (var item in pack.Items)
			{
				if (item.Id == stickerId) return item;
			}
		}
		return null;
	}

	public static int CurrentSeasonNumber { get; private set; } = 1;
	public static string CurrentSeasonName { get; private set; } = "Mùa 1";
	public static DateTime Season1EndDateUtc { get; private set; } = new(2026, 12, 24, 23, 59, 59, DateTimeKind.Utc);

	public static void ApplyServerBootstrap(BootstrapDataDto dto)
	{
		if (dto == null) return;

		if (dto.CurrentSeason != null)
		{
			if (dto.CurrentSeason.Id > 0)
			{
				CurrentSeasonNumber = dto.CurrentSeason.Id;
			}
			if (!string.IsNullOrWhiteSpace(dto.CurrentSeason.Name))
			{
				CurrentSeasonName = dto.CurrentSeason.Name.Trim();
			}
			if (!string.IsNullOrWhiteSpace(dto.CurrentSeason.EndsAt)
				&& DateTime.TryParse(
					dto.CurrentSeason.EndsAt,
					CultureInfo.InvariantCulture,
					DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
					out DateTime parsedEnd))
			{
				Season1EndDateUtc = parsedEnd;
			}
		}

		if (dto.Catalog == null) return;

		if (dto.Catalog.RankTiers != null)
		{
			foreach (var rt in dto.Catalog.RankTiers)
			{
				if (rt == null || rt.Tier < 0 || rt.Tier >= RankTiers.Length) continue;
				var existing = RankTiers[rt.Tier];
				RankTiers[rt.Tier] = new RankTierMeta
				{
					Index = rt.Tier,
					Name = !string.IsNullOrWhiteSpace(rt.Name) ? rt.Name.Trim() : existing.Name,
					MinRp = Mathf.Max(0, rt.MinRp),
					IconPath = existing.IconPath,
					AccentColor = existing.AccentColor,
					RewardGold = Mathf.Max(0, rt.RewardCoins),
					RewardRau = Mathf.Max(0, rt.RewardRau),
					RewardTickets = Mathf.Max(0, rt.RewardGachaTickets)
				};
			}
		}

		if (dto.Catalog.Skins != null)
		{
			foreach (var sk in dto.Catalog.Skins)
			{
				if (sk == null || string.IsNullOrWhiteSpace(sk.Id)) continue;
				for (int i = 0; i < Skins.Length; i++)
				{
					if (!string.Equals(Skins[i].Id, sk.Id, StringComparison.Ordinal)) continue;
					var existing = Skins[i];
					int price = existing.Price;
					CurrencyType currency = existing.Currency;
					if (sk.IsDefault)
					{
						price = 0;
						currency = CurrencyType.Gold;
					}
					else if (sk.PriceRau.HasValue && sk.PriceRau.Value > 0 && (!sk.PriceCoins.HasValue || sk.PriceCoins.Value <= 0))
					{
						price = sk.PriceRau.Value;
						currency = CurrencyType.Rau;
					}
					else if (sk.PriceCoins.HasValue && sk.PriceCoins.Value > 0)
					{
						price = sk.PriceCoins.Value;
						currency = CurrencyType.Gold;
					}

					Skins[i] = new SkinItemMeta
					{
						Id = existing.Id,
						Name = !string.IsNullOrWhiteSpace(sk.Name) ? sk.Name.Trim() : existing.Name,
						Tag = existing.Tag,
						Summary = existing.Summary,
						Description = existing.Description,
						Price = price,
						Currency = currency,
						IconPath = existing.IconPath,
						IconTint = existing.IconTint
					};
					break;
				}
			}
		}

		if (dto.Catalog.Maps != null)
		{
			foreach (var mp in dto.Catalog.Maps)
			{
				if (mp == null || string.IsNullOrWhiteSpace(mp.Id)) continue;
				for (int i = 0; i < Maps.Length; i++)
				{
					if (!string.Equals(Maps[i].Id, mp.Id, StringComparison.Ordinal)) continue;
					var existing = Maps[i];
					Maps[i] = new MapMeta
					{
						Id = existing.Id,
						Name = !string.IsNullOrWhiteSpace(mp.Name) ? mp.Name.Trim() : existing.Name,
						Subtitle = existing.Subtitle,
						TexturePath = existing.TexturePath,
						ScenePath = existing.ScenePath,
						ScenePath2v2 = existing.ScenePath2v2,
						BannerTint = existing.BannerTint,
						TitleColor = existing.TitleColor,
						AllowInRanked = mp.AllowInRanked,
						AllowIn1v1 = mp.AllowIn1v1 ?? existing.AllowIn1v1,
						AllowIn2v2 = mp.AllowIn2v2 ?? existing.AllowIn2v2,
						IsComingSoon = existing.IsComingSoon || mp.IsComingSoon
					};
					break;
				}
			}
		}

		if (dto.Config != null
			&& dto.Config.TryGetValue("shop_item_prices", out var itemPricesEl)
			&& itemPricesEl.ValueKind == JsonValueKind.Object)
		{
			for (int i = 0; i < Consumables.Length; i++)
			{
				var existing = Consumables[i];
				if (!itemPricesEl.TryGetProperty(existing.Id, out var entryEl) || entryEl.ValueKind != JsonValueKind.Object)
					continue;

				int price = existing.Price;
				CurrencyType currency = existing.Currency;
				if (entryEl.TryGetProperty("rau", out var rauEl) && rauEl.TryGetInt32(out int rauVal) && rauVal > 0)
				{
					price = rauVal;
					currency = CurrencyType.Rau;
				}
				else if (entryEl.TryGetProperty("coins", out var coinsEl) && coinsEl.TryGetInt32(out int coinsVal) && coinsVal > 0)
				{
					price = coinsVal;
					currency = CurrencyType.Gold;
				}

				Consumables[i] = new ConsumableItemMeta
				{
					Id = existing.Id,
					Name = existing.Name,
					Tag = existing.Tag,
					Summary = existing.Summary,
					Description = existing.Description,
					Price = price,
					Currency = currency,
					IconPath = existing.IconPath,
					IconTint = existing.IconTint,
					IsConsumable = existing.IsConsumable
				};
			}
		}

		if (dto.Config != null)
		{
			var remoteIconIds = RemoteAssetCache.SyncFromBootstrap(dto.Config);
			for (int i = 0; i < Consumables.Length; i++)
			{
				var existing = Consumables[i];
				RemoteAssetCache.RegisterFallback(existing.Id, existing.IconPath);
				if (remoteIconIds.Contains(existing.Id))
				{
					Consumables[i] = new ConsumableItemMeta
					{
						Id = existing.Id,
						Name = existing.Name,
						Tag = existing.Tag,
						Summary = existing.Summary,
						Description = existing.Description,
						Price = existing.Price,
						Currency = existing.Currency,
						IconPath = RemoteAssetCache.RemotePrefix + existing.Id,
						IconTint = Colors.White,
						IsConsumable = existing.IsConsumable
					};
				}
			}
		}
	}

	public static int GetSeasonDaysRemaining()
	{
		TimeSpan remaining = Season1EndDateUtc - DateTime.UtcNow;
		if (remaining.TotalDays >= 1.0)
		{
			return Mathf.CeilToInt((float)remaining.TotalDays);
		}
		return 1;
	}

	public static readonly RankTierMeta[] RankTiers =
	{
		new()
		{
			Index = 0,
			Name = "Đồng",
			MinRp = 0,
			IconPath = "res://assets/sprites/ui/ranks_128x128/rank_01_dong.png",
			AccentColor = new Color(0.90f, 0.64f, 0.44f, 1f),
			RewardGold = 500,
			RewardRau = 50,
			RewardTickets = 0
		},
		new()
		{
			Index = 1,
			Name = "Bạc",
			MinRp = 500,
			IconPath = "res://assets/sprites/ui/ranks_128x128/rank_02_bac.png",
			AccentColor = new Color(0.86f, 0.92f, 0.98f, 1f),
			RewardGold = 1000,
			RewardRau = 100,
			RewardTickets = 1
		},
		new()
		{
			Index = 2,
			Name = "Vàng",
			MinRp = 1000,
			IconPath = "res://assets/sprites/ui/ranks_128x128/rank_03_vang.png",
			AccentColor = new Color(1.00f, 0.85f, 0.36f, 1f),
			RewardGold = 1800,
			RewardRau = 150,
			RewardTickets = 1
		},
		new()
		{
			Index = 3,
			Name = "Ngọc Bích",
			MinRp = 1500,
			IconPath = "res://assets/sprites/ui/ranks_128x128/rank_04_ngoc_bich.png",
			AccentColor = new Color(0.45f, 0.96f, 0.72f, 1f),
			RewardGold = 2500,
			RewardRau = 220,
			RewardTickets = 2
		},
		new()
		{
			Index = 4,
			Name = "Kim Cương",
			MinRp = 2000,
			IconPath = "res://assets/sprites/ui/ranks_128x128/rank_05_kim_cuong.png",
			AccentColor = new Color(0.50f, 0.91f, 1.00f, 1f),
			RewardGold = 4000,
			RewardRau = 320,
			RewardTickets = 3
		},
		new()
		{
			Index = 5,
			Name = "Đại Cao Thủ",
			MinRp = 2600,
			IconPath = "res://assets/sprites/ui/ranks_128x128/rank_06_dai_cao_thu.png",
			AccentColor = new Color(0.84f, 0.62f, 1.00f, 1f),
			RewardGold = 6000,
			RewardRau = 450,
			RewardTickets = 5
		},
		new()
		{
			Index = 6,
			Name = "Thách Đấu",
			MinRp = 3300,
			IconPath = "res://assets/sprites/ui/ranks_128x128/rank_07_thach_dau.png",
			AccentColor = new Color(1.00f, 0.64f, 0.32f, 1f),
			RewardGold = 10000,
			RewardRau = 700,
			RewardTickets = 8
		}
	};

	public static RankTierMeta GetRankTier(int index)
	{
		return RankTiers[Mathf.Clamp(index, 0, RankTiers.Length - 1)];
	}

	public static RankTierMeta GetNextRankTier(int currentIndex)
	{
		int next = currentIndex + 1;
		return next >= 0 && next < RankTiers.Length ? RankTiers[next] : null;
	}

	public static int GetRankIndexForRp(int rp)
	{
		int matched = 0;
		for (int i = 0; i < RankTiers.Length; i++)
		{
			if (rp >= RankTiers[i].MinRp)
			{
				matched = i;
			}
		}
		return matched;
	}
}
