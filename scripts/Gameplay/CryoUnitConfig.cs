namespace MarketMobile.Gameplay;

/// <summary>
/// Bảng thông số cân bằng tập trung cho vai trò Khống Chế tầm trung (Ông Chín Bán Kem).
/// Có thể tinh chỉnh nhanh tốc độ, tầm ném, làm chậm và ngưỡng đóng băng mà không phải lục sâu vào logic chiến đấu.
/// </summary>
public static class CryoUnitConfig
{
	/// <summary>Tốc độ di chuyển trên đường chợ (px/giây).</summary>
	public const float MoveSpeed = 138f;

	/// <summary>Tầm ném que kem lạnh (px — ngắn hơn Xạ thủ Bé Ba 285px để giữ rõ vai trò khống chế tuyến giữa).</summary>
	public const float AttackRange = 255f;

	/// <summary>Chu kỳ ném mỗi que kem (giây).</summary>
	public const float AttackInterval = 1.12f;

	/// <summary>Tiền lẻ thưởng khi hạ gục Ông Chín.</summary>
	public const int KillGoldReward = 24;

	/// <summary>Tỉ lệ làm chậm tốc chạy & tốc đánh mỗi phát trúng (24%).</summary>
	public const float SlowPercent = 0.24f;

	/// <summary>Thời gian duy trì hiệu ứng làm chậm (giây).</summary>
	public const float SlowDurationSeconds = 1.85f;

	/// <summary>Số tầng lạnh cần tích để kích hoạt Đóng Băng cứng mục tiêu.</summary>
	public const int FreezeStacksRequired = 4;

	/// <summary>Thời gian Đóng Băng cứng mục tiêu (giây).</summary>
	public const float FreezeDurationSeconds = 1.15f;

	/// <summary>Thời gian miễn nhiễm Đóng Băng sau khi hết băng theo luật chống khóa cứng CC (giây).</summary>
	public const float FreezeImmunitySeconds = 4.5f;
}

