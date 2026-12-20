namespace MarketMobile.Gameplay;

/// <summary>
/// Bảng thông số cân bằng tập trung cho vai trò Đỡ Đòn tuyến đầu (Chú Tư Bán Cá).
/// - Nội tại 1 (Mâm Nhôm Chắn Đòn): Lần đầu tiên máu tụt xuống dưới 50%, kích hoạt "Chắn mâm!" giảm 30% sát thương nhận vào trong 3.5 giây.
/// - Nội tại 2 (Vả Cá Đẩy Lùi): Mỗi đòn đánh thứ 3 lên lính địch sẽ vả mạnh bằng cá, đẩy lùi mục tiêu và tung nước bắn bảo vệ tuyến sau.
/// </summary>
public static class TankUnitConfig
{
	/// <summary>Tốc độ di chuyển chậm chắc tuyến đầu (px/giây).</summary>
	public const float MoveSpeed = 122f;

	/// <summary>Tầm đánh cận chiến vả cá (px).</summary>
	public const float AttackRange = 96f;

	/// <summary>Chu kỳ vả cá cơ bản (giây).</summary>
	public const float AttackInterval = 0.92f;

	/// <summary>Tiền lẻ thưởng khi hạ gục Chú Tư Bán Cá.</summary>
	public const int KillGoldReward = 25;

	/// <summary>Ngưỡng tỉ lệ máu kích hoạt "Chắn mâm!" lần đầu trong đời lính (50% HP).</summary>
	public const float GuardTriggerHpRatio = 0.50f;

	/// <summary>Tỉ lệ giảm sát thương nhận vào trong lúc đang "Chắn mâm!" (-30% sát thương).</summary>
	public const float GuardDamageReductionPct = 0.30f;

	/// <summary>Thời gian duy trì hiệu ứng "Chắn mâm!" (giây).</summary>
	public const float GuardDurationSeconds = 3.5f;

	/// <summary>Số đòn đánh cận chiến để kích hoạt 1 cú "Vả cá!" đẩy lùi (mỗi đòn thứ 3).</summary>
	public const int HeavySlapEveryNHits = 3;

	/// <summary>Khoảng cách đẩy lùi nhẹ mỗi cú "Vả cá!" (px).</summary>
	public const float HeavySlapKnockbackX = 36f;
}

