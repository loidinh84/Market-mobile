namespace MarketMobile.Gameplay;

/// <summary>
/// Bảng thông số cân bằng tập trung cho vai trò Sát Thủ cận chiến (Cậu Năm Shipper).
/// Khởi đầu chạy ngang tốc độ chuẩn đội hình; mỗi khi hạ gục 1 địch sẽ kích hoạt "Vào số 3!"
/// tăng mạnh tốc chạy và tốc đánh trong 2 giây để áp sát và càn quét liên hoàn.
/// </summary>
public static class AssassinUnitConfig
{
	/// <summary>Tốc độ chạy ban đầu trước khi vào số 3 (px/giây — bằng tốc độ chuẩn của Bà Bảy).</summary>
	public const float BaseMoveSpeed = 156f;

	/// <summary>Tầm đánh cận chiến đập kiện hàng (px).</summary>
	public const float AttackRange = 104f;

	/// <summary>Chu kỳ đánh cơ bản (giây).</summary>
	public const float AttackInterval = 0.72f;

	/// <summary>Tiền lẻ thưởng khi hạ gục Cậu Năm Shipper.</summary>
	public const int KillGoldReward = 25;

	/// <summary>Thời gian duy trì hiệu ứng "Vào số 3!" sau mỗi lần hạ gục kẻ địch (giây).</summary>
	public const float KillRushDurationSeconds = 2.0f;

	/// <summary>Tỉ lệ tăng tốc chạy khi đang "Vào số 3!" (+40%: 156 -> ~218 px/giây).</summary>
	public const float KillRushMoveSpeedBonusPct = 0.40f;

	/// <summary>Tỉ lệ tăng tốc đánh khi đang "Vào số 3!" (+35%: 0.72s -> ~0.53s/đòn).</summary>
	public const float KillRushAttackSpeedBonusPct = 0.35f;

	/// <summary>Hệ số tăng tốc hoạt ảnh chạy/đập trong lúc đang "Vào số 3!".</summary>
	public const float KillRushAnimSpeedScale = 1.35f;
}

