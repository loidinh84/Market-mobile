namespace MarketMobile.Gameplay;

/// <summary>
/// Bảng thông số tập trung cho vai trò Cướp Bóc / Đánh Vòng (Tý Chuột).
/// Bạn có thể chỉnh trực tiếp mọi con số cân bằng tại đây mà không cần lục sâu vào logic chiến đấu.
/// </summary>
public static class LooterUnitConfig
{
	/// <summary>Tốc độ di chuyển khi giả dạng ăn mày luồn cỏ sang Chợ địch (px/giây).</summary>
	public const float SneakMoveSpeed = 198f;

	/// <summary>Hệ số tăng tốc khi ôm bát xu vàng chạy nước rút vòng về Chợ nhà (+38%).</summary>
	public const float EscapeSpeedMultiplier = 1.38f;

	/// <summary>Tọa độ Y hành lang cỏ rộng phía TRÊN (cao trên hẳn các tảng đá, trong bờ nước Y=384).</summary>
	public const float TopWideMeadowY = 496f;

	/// <summary>Tọa độ Y hành lang cỏ rộng phía DƯỚI (dưới hẳn 3 tảng đá Y=1520..1660, trong bờ nước Y=1920).</summary>
	public const float BottomWideMeadowY = 1765f;

	/// <summary>Tọa độ Y điểm xuất phát & móc hàng sát NGOÀI rào tre trên của hông sau Chợ (chân tại Y=856, không chạm mái Y=900).</summary>
	public const float TopMarketSideY = 760f;

	/// <summary>Tọa độ Y điểm xuất phát & móc hàng sát NGOÀI rào tre dưới của hông sau Chợ (chân tại Y=1576, ngoài hẳn rào Y=1404).</summary>
	public const float BottomMarketSideY = 1480f;

	/// <summary>Tọa độ Y hành lang xéo lách phía trước tảng đá RockNW_01 & RockNE_01 (trên hẳn rào Chợ Y=900).</summary>
	public const float TopRockBypassY = 752f;

	/// <summary>Độ lệch X về phía hông sau tính từ tâm Nhà Chợ (cánh trên: 80px; cánh dưới: 140px để đi xéo né đá mượt).</summary>
	public const float MarketRearSideOffsetX = 80f;
	public const float BottomRearSideOffsetX = 140f;

	/// <summary>Bán kính né mượt tự động quanh các tảng đá vật cản trên bản đồ (px).</summary>
	public const float ObstacleAvoidRadius = 112f;

	/// <summary>Thời gian diễn hoạt ảnh móc bụi cỏ từ trong người và chui vào trốn ngay khi xuất quân (giây).</summary>
	public const float BushHideDurationSeconds = 0.78f;

	/// <summary>Thời gian diễn hoạt ảnh Attack vét Tiền Lẻ tại hông sau Chợ địch (giây).</summary>
	public const float StealActionSeconds = 0.86f;

	/// <summary>Thời điểm trong pha Attack mà Tiền Lẻ & Rổ Hàng bị rút thực sự — khớp đúng khung hốt xu vàng (giây).</summary>
	public const float StealHitMomentSeconds = 0.42f;

	/// <summary>Số Tiền Lẻ cơ bản móc được trong chuyến cướp (cộng thêm theo cấp Lv của Tý Chuột).</summary>
	public const int BaseStealCashAmount = 40;

	/// <summary>Tiền Lẻ móc thêm cho mỗi cấp nâng cấp Tay Nghề Quân (+Lv).</summary>
	public const int BonusStealCashPerLevel = 6;

	/// <summary>Số phát đạn trong Rổ Hàng của Chợ địch bị Tý Chuột rút trộm khi móc.</summary>
	public const int DrainMarketAmmoAmount = 1;

	/// <summary>Hệ số sát thương nhẹ gây lên máu Chợ địch khi móc sạp (nhân với BaseDamage).</summary>
	public const float MarketScratchDamageMultiplier = 1.25f;

	/// <summary>Thời gian phản ứng của Quân Thủ Chợ sau khi Tý Chuột lộ diện trước khi ném đuổi (giây).</summary>
	public const float DefenderDetectDelaySeconds = 1.0f;

	/// <summary>Độ đục của sprite khi trốn trong bụi cỏ (1.0f = rõ nét hoàn toàn, KHÔNG làm mờ tàng hình nữa).</summary>
	public const float StealthSpriteAlpha = 1.0f;
}
