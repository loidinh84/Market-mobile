using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace MarketMobile.Core;

public enum MailCategory
{
	System = 0,
	Reward = 1,
	Event = 2,
	Friend = 3
}

public sealed class MailRewardEntry
{
	public string Type { get; set; } = "gold"; // "gold" | "rau" | "ticket"
	public int Amount { get; set; }
}

public sealed class MailEntry
{
	public string Id { get; set; } = string.Empty;
	public string Title { get; set; } = string.Empty;
	public string Sender { get; set; } = "BQL Chợ Việt";
	public MailCategory Category { get; set; } = MailCategory.System;
	public string DateText { get; set; } = string.Empty;
	public int ExpiresInDays { get; set; } = 30;
	public string Body { get; set; } = string.Empty;
	public List<MailRewardEntry> Rewards { get; set; } = new();
	public bool IsRead { get; set; }
	public bool IsClaimed { get; set; }
	public bool IsDeleted { get; set; }
	public string ActionType { get; set; } = string.Empty; // "" | "friend_request"
	public string ActionPlayerId { get; set; } = string.Empty;

	public bool HasRewards => Rewards != null && Rewards.Count > 0;
	public bool IsFriendRequest => ActionType == "friend_request" && !string.IsNullOrWhiteSpace(ActionPlayerId);
	public bool HasUnclaimedRewards => HasRewards && !IsClaimed;
	public bool NeedsAttention => !IsDeleted && (!IsRead || HasUnclaimedRewards || IsFriendRequest);
}

/// <summary>
/// Quản lý Hộp Thư thông báo & quà tặng đính kèm cho từng tài khoản (lưu cục bộ sẵn sàng mở rộng đồng bộ server).
/// </summary>
public static class MailInboxService
{
	private sealed class MailStorageDto
	{
		public List<MailEntry> Mails { get; set; } = new();
	}

	private static string _loadedKey = string.Empty;
	private static List<MailEntry> _mails = new();
	private static List<MailEntry> _liveFriendMails = new();
	private static readonly HashSet<string> _readFriendMailIds = new(StringComparer.OrdinalIgnoreCase);

	private static readonly JsonSerializerOptions JsonOpts = new()
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true
	};

	private static string ResolveAccountKey(PlayerDataManager data)
	{
		string raw = !string.IsNullOrWhiteSpace(data?.ServerUserId)
			? data.ServerUserId
			: data?.PlayerId;
		if (!string.IsNullOrWhiteSpace(raw))
		{
			string clean = new string(raw.Where(char.IsLetterOrDigit).ToArray());
			if (!string.IsNullOrEmpty(clean)) return clean.ToLowerInvariant();
		}
		return "local_default";
	}

	private static string GetFilePath(string accountKey) => $"user://mail_inbox_{accountKey}.json";

	public static void EnsureLoaded(PlayerDataManager data)
	{
		string key = ResolveAccountKey(data);
		if (_loadedKey == key && _mails.Count > 0) return;

		_loadedKey = key;
		_mails = new List<MailEntry>();

		string path = GetFilePath(key);
		if (FileAccess.FileExists(path))
		{
			try
			{
				using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
				string json = f?.GetAsText();
				if (!string.IsNullOrWhiteSpace(json))
				{
					var parsed = JsonSerializer.Deserialize<MailStorageDto>(json, JsonOpts);
					if (parsed?.Mails != null)
					{
						_mails = parsed.Mails;
					}
				}
			}
			catch (Exception ex)
			{
				GD.PrintErr($"[MailInboxService] Không thể đọc hộp thư: {ex.Message}");
			}
		}

		// Đảm bảo các thư hệ thống mặc định được khởi tạo lần đầu cho tài khoản mới
		bool added = false;
		foreach (var seed in BuildStarterMails())
		{
			if (_mails.All(m => m.Id != seed.Id))
			{
				_mails.Add(seed);
				added = true;
			}
		}

		if (added || !FileAccess.FileExists(path))
		{
			Save();
		}
	}

	public static void SyncPendingFriendRequests(PlayerDataManager data, IEnumerable<FriendPeerDto> incoming)
	{
		EnsureLoaded(data);
		_liveFriendMails = new List<MailEntry>();
		if (incoming == null) return;

		foreach (var peer in incoming)
		{
			if (peer == null || string.IsNullOrWhiteSpace(peer.PlayerId)) continue;
			string mailId = $"friend_req_{peer.PlayerId}";
			string code = string.IsNullOrWhiteSpace(peer.PlayerCode) ? "" : $" (ID: {peer.PlayerCode})";
			_liveFriendMails.Add(new MailEntry
			{
				Id = mailId,
				Title = $"Lời mời kết bạn từ {peer.DisplayName}",
				Sender = peer.DisplayName,
				Category = MailCategory.Friend,
				DateText = "Mới nhận",
				ExpiresInDays = 30,
				Body = $"{peer.DisplayName}{code} (Cấp {Math.Max(1, peer.Level)}) muốn kết bạn với bạn để cùng lập tổ đội 2v2 và tích lũy Điểm Thân Thiết!\n\nBấm Đồng ý để thêm bạn ngay hoặc Từ chối bên dưới.",
				Rewards = new List<MailRewardEntry>(),
				IsRead = _readFriendMailIds.Contains(mailId),
				IsClaimed = true,
				ActionType = "friend_request",
				ActionPlayerId = peer.PlayerId
			});
		}
	}

	public static void RemoveLiveFriendRequest(string targetPlayerId)
	{
		if (string.IsNullOrWhiteSpace(targetPlayerId)) return;
		string mailId = $"friend_req_{targetPlayerId}";
		_liveFriendMails.RemoveAll(m => m.Id == mailId);
		_readFriendMailIds.Remove(mailId);
	}

	public static void AddFriendMail(PlayerDataManager data, string senderName, string title, string body, List<MailRewardEntry> rewards = null)
	{
		EnsureLoaded(data);
		var entry = new MailEntry
		{
			Id = $"friend_msg_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
			Title = string.IsNullOrWhiteSpace(title) ? "Thư từ bạn bè" : title.Trim(),
			Sender = string.IsNullOrWhiteSpace(senderName) ? "Bạn bè" : senderName.Trim(),
			Category = MailCategory.Friend,
			DateText = DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
			ExpiresInDays = 30,
			Body = body ?? string.Empty,
			Rewards = rewards ?? new List<MailRewardEntry>(),
			IsRead = false,
			IsClaimed = rewards == null || rewards.Count == 0
		};
		_mails.Insert(0, entry);
		Save();
	}

	public static List<MailEntry> GetVisibleMails(PlayerDataManager data)
	{
		EnsureLoaded(data);
		return _liveFriendMails
			.Concat(_mails.Where(m => !m.IsDeleted))
			.OrderByDescending(m => m.IsFriendRequest)
			.ThenByDescending(m => m.HasUnclaimedRewards)
			.ThenBy(m => m.IsRead)
			.ToList();
	}

	public static int GetUnreadCount(PlayerDataManager data)
	{
		EnsureLoaded(data);
		return _mails.Count(m => !m.IsDeleted && !m.IsRead)
			+ _liveFriendMails.Count(m => !m.IsRead);
	}

	public static int GetUnreadOrUnclaimedCount(PlayerDataManager data)
	{
		EnsureLoaded(data);
		return _mails.Count(m => m.NeedsAttention)
			+ _liveFriendMails.Count(m => m.NeedsAttention);
	}

	public static int GetUnclaimedGiftMailCount(PlayerDataManager data)
	{
		EnsureLoaded(data);
		return _mails.Count(m => !m.IsDeleted && m.HasUnclaimedRewards);
	}

	public static void MarkRead(PlayerDataManager data, string mailId)
	{
		EnsureLoaded(data);
		var live = _liveFriendMails.FirstOrDefault(m => m.Id == mailId);
		if (live != null)
		{
			live.IsRead = true;
			_readFriendMailIds.Add(mailId);
			return;
		}
		var mail = _mails.FirstOrDefault(m => m.Id == mailId && !m.IsDeleted);
		if (mail == null || mail.IsRead) return;
		mail.IsRead = true;
		Save();
	}

	public static int MarkAllRead(PlayerDataManager data)
	{
		EnsureLoaded(data);
		int count = 0;
		foreach (var live in _liveFriendMails)
		{
			if (!live.IsRead)
			{
				live.IsRead = true;
				_readFriendMailIds.Add(live.Id);
				count++;
			}
		}
		foreach (var mail in _mails)
		{
			if (mail.IsDeleted || mail.IsRead) continue;
			mail.IsRead = true;
			count++;
		}
		if (count > 0) Save();
		return count;
	}

	public static bool TryClaimMail(PlayerDataManager data, string mailId, out string rewardSummary)
	{
		rewardSummary = string.Empty;
		EnsureLoaded(data);
		var mail = _mails.FirstOrDefault(m => m.Id == mailId && !m.IsDeleted);
		if (mail == null || !mail.HasUnclaimedRewards) return false;

		int gold = 0;
		int rau = 0;
		int tickets = 0;
		ApplyMailRewards(data, mail, ref gold, ref rau, ref tickets);
		mail.IsClaimed = true;
		mail.IsRead = true;
		Save();

		rewardSummary = FormatRewardSummary(gold, rau, tickets);
		return true;
	}

	public static int ClaimAllMails(PlayerDataManager data, out string rewardSummary)
	{
		EnsureLoaded(data);
		int claimed = 0;
		int gold = 0;
		int rau = 0;
		int tickets = 0;

		foreach (var mail in _mails)
		{
			if (mail.IsDeleted || !mail.HasUnclaimedRewards) continue;
			ApplyMailRewards(data, mail, ref gold, ref rau, ref tickets);
			mail.IsClaimed = true;
			mail.IsRead = true;
			claimed++;
		}

		if (claimed > 0) Save();
		rewardSummary = FormatRewardSummary(gold, rau, tickets);
		return claimed;
	}

	public static bool TryDeleteMail(PlayerDataManager data, string mailId)
	{
		EnsureLoaded(data);
		var mail = _mails.FirstOrDefault(m => m.Id == mailId && !m.IsDeleted);
		if (mail == null || mail.HasUnclaimedRewards) return false;
		mail.IsDeleted = true;
		Save();
		return true;
	}

	public static void AddAdminNoticeMail(PlayerDataManager data, string title, string body)
	{
		EnsureLoaded(data);
		var entry = new MailEntry
		{
			Id = $"admin_notice_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
			Title = string.IsNullOrWhiteSpace(title) ? "Thông báo từ Ban Quản Trị" : title.Trim(),
			Sender = "Ban Quản Trị",
			Category = MailCategory.System,
			DateText = DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
			ExpiresInDays = 30,
			Body = body ?? string.Empty,
			Rewards = new List<MailRewardEntry>(),
			IsRead = false,
			IsClaimed = true
		};
		_mails.Insert(0, entry);
		Save();
	}

	public static int DeleteAllReadMails(PlayerDataManager data)
	{
		EnsureLoaded(data);
		int deleted = 0;
		foreach (var mail in _mails)
		{
			if (mail.IsDeleted || !mail.IsRead || mail.HasUnclaimedRewards) continue;
			mail.IsDeleted = true;
			deleted++;
		}
		if (deleted > 0) Save();
		return deleted;
	}

	public static string GetRewardDisplayName(string type) => type switch
	{
		"gold" => "Vàng Chợ",
		"rau" => "Rau Sạch",
		"ticket" => "Vé Rương",
		_ => "Phần thưởng"
	};

	public static string GetRewardIconPath(string type) => type switch
	{
		"gold" => "res://assets/sprites/icons/coin.png",
		"rau" => "res://assets/sprites/icons/rau.png",
		"ticket" => "res://assets/sprites/icons/ticket.png",
		_ => "res://assets/sprites/icons/coin.png"
	};

	private static void ApplyMailRewards(PlayerDataManager data, MailEntry mail, ref int totalGold, ref int totalRau, ref int totalTickets)
	{
		if (mail.Rewards == null) return;
		foreach (var r in mail.Rewards)
		{
			if (r == null || r.Amount <= 0) continue;
			switch (r.Type)
			{
				case "gold":
					data?.AddCurrency(CurrencyType.Gold, r.Amount);
					totalGold += r.Amount;
					break;
				case "rau":
					data?.AddCurrency(CurrencyType.Rau, r.Amount);
					totalRau += r.Amount;
					break;
				case "ticket":
					data?.AddGachaTickets(r.Amount);
					totalTickets += r.Amount;
					break;
			}
		}
	}

	private static string FormatRewardSummary(int gold, int rau, int tickets)
	{
		var parts = new List<string>();
		if (gold > 0) parts.Add($"+{gold:N0} Vàng");
		if (rau > 0) parts.Add($"+{rau:N0} Rau");
		if (tickets > 0) parts.Add($"+{tickets:N0} Vé Rương");
		return string.Join(", ", parts);
	}

	private static void Save()
	{
		if (string.IsNullOrEmpty(_loadedKey)) return;
		try
		{
			using var f = FileAccess.Open(GetFilePath(_loadedKey), FileAccess.ModeFlags.Write);
			if (f != null)
			{
				string json = JsonSerializer.Serialize(new MailStorageDto { Mails = _mails }, JsonOpts);
				f.StoreString(json);
			}
		}
		catch (Exception ex)
		{
			GD.PrintErr($"[MailInboxService] Lỗi lưu hộp thư: {ex.Message}");
		}
	}

	private static List<MailEntry> BuildStarterMails()
	{
		string today = DateTime.Now.ToString("dd/MM/yyyy");
		return new List<MailEntry>
		{
			new()
			{
				Id = "mail_welcome_gift_v1",
				Title = "Chào mừng Tiểu Thương đến Chợ Việt!",
				Sender = "Ban Quản Lý Chợ",
				Category = MailCategory.Reward,
				DateText = today,
				ExpiresInDays = 30,
				Body = "Xin chào Tiểu Thương!\n\nCảm ơn bạn đã ghé thăm đấu trường Chợ Việt. Ban Quản Lý gửi tặng bạn phần quà khởi nghiệp gồm Vàng Chợ, Rau Sạch và Vé Rương May Mắn để nâng cấp đội hình và thử vận may ngay hôm nay.\n\nChúc bạn có những trận giữ chợ thật vui và bùng nổ!",
				Rewards = new List<MailRewardEntry>
				{
					new() { Type = "gold", Amount = 500 },
					new() { Type = "rau", Amount = 20 },
					new() { Type = "ticket", Amount = 2 }
				},
				IsRead = false,
				IsClaimed = false
			},
			new()
			{
				Id = "mail_maintenance_comp_v1",
				Title = "Quà tri ân cập nhật giao diện & kết nối",
				Sender = "Đội ngũ Phát triển",
				Category = MailCategory.Reward,
				DateText = today,
				ExpiresInDays = 14,
				Body = "Tiểu Thương thân mến,\n\nChúng tôi vừa hoàn tất bản nâng cấp tối ưu tốc độ đồng bộ trận đấu 1v1, mở rộng phông chữ thân thiện dễ đọc và tinh chỉnh giao diện mượt mà hơn trên thiết bị di động.\n\nXin gửi tặng một phần quà nhỏ thay lời cảm ơn bạn đã đồng hành góp ý!",
				Rewards = new List<MailRewardEntry>
				{
					new() { Type = "gold", Amount = 300 },
					new() { Type = "ticket", Amount = 1 }
				},
				IsRead = false,
				IsClaimed = false
			},
			new()
			{
				Id = "mail_season1_notice_v1",
				Title = "Khởi tranh Mùa 1 — Bảng Xếp Hạng Chợ Việt",
				Sender = "Hệ thống",
				Category = MailCategory.Event,
				DateText = today,
				ExpiresInDays = 24,
				Body = "Đấu Trường Xếp Hạng Mùa 1 đã chính thức mở cửa!\n\n• Đạt cấp 10 để mở khóa chế độ Xếp hạng 1vs1 và 2vs2.\n• Tích lũy điểm RP qua từng trận thắng để thăng bậc từ Đồng lên Thách Đấu.\n• Vào mục Chọn Chế Độ → BXH Mùa để nhận các mốc quà thưởng hấp dẫn cuối mùa.\n\nHẹn gặp bạn ở đỉnh vinh quang!",
				IsRead = false,
				IsClaimed = true
			},
			new()
			{
				Id = "mail_fairplay_rules_v1",
				Title = "Nội quy cộng đồng & Bảo mật tài khoản",
				Sender = "Hệ thống",
				Category = MailCategory.System,
				DateText = today,
				ExpiresInDays = 30,
				Body = "Để xây dựng môi trường Chợ Việt văn minh và an toàn:\n\n1. Giữ ngôn từ lịch sự trên kênh Thế Giới và trò chuyện Bạn bè (hệ thống kiểm soát ngôn ngữ hoạt động 24/7).\n2. Không chia sẻ mật khẩu hoặc mã xác thực tài khoản với người khác.\n3. Liên kết tài khoản Google trong Cài đặt để bảo vệ tiến trình chơi lâu dài.",
				IsRead = true,
				IsClaimed = true
			}
		};
	}
}
