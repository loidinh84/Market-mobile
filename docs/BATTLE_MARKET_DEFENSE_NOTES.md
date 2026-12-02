# Ghi Chú Thiết Kế & Cân Bằng: Hệ Thống Phòng Thủ Chợ (Cây Thực Phẩm)

> Tài liệu ghi chú tổng hợp ý tưởng, thông số cân bằng ban đầu, luật chống bế tắc và danh sách dữ liệu/asset cần chuẩn bị cho tính năng **Tiểu thương thủ Chợ ném Thực phẩm theo nhánh**.

---

## 1. Kiến trúc 2 Chế Độ Phòng Thủ (Chống Thủ Rùa)

Để Chợ vừa cứu nguy được lúc người chơi thiếu Củ cải / chưa kịp ra lính, vừa **không biến trận đấu thành thế thủ rùa bế tắc**:

1. **Chế độ A — Hỗ trợ khẩn cấp tự động (Auto-Assist):**
   - **Điều kiện kích hoạt:** Chỉ ném khi có lính địch lọt vào vùng sân cổng Chợ (`DefenseRange = 340–360px`, tuyệt đối không chạm tới Cờ Giữa `1920px`).
   - **Cơ chế Rổ Hàng (Ammo / Stamina chống bắn vô hạn):**
     - Chợ có **Rổ Hàng tối đa `6` phát ném** (tăng nhẹ lên `8` phát ở Chợ Lv3).
     - Khi địch đánh cổng Chợ, tiểu thương ném hỗ trợ nhịp vừa phải (`1.35s – 1.50s / phát`).
     - Hết rổ sẽ cần **`4.5s` nạp lại** (hoặc tự hồi `1` phát mỗi `2.4s` khi rảnh) → đủ để cầm cự cứu nguy khi thiếu lính, nhưng nếu bỏ mặc không ra quân thì Chợ vẫn sẽ sập.
2. **Chế độ B — Kỹ năng Chủ Động của Chợ (*Xả Kho Phòng Thủ*):**
   - **Kích hoạt thủ công** trong bảng Nâng cấp (hoặc nút nhanh cạnh nút Nâng cấp), tốn **`Tiền Lẻ`** + có **hồi chiêu `25–30s`**.
   - **Hiệu ứng:** Nạp đầy rổ tức thì và tung **cơn mưa thực phẩm liên hoàn trong `3.5s – 4.0s`** mang hiệu ứng cường hóa của **đúng nhánh thực phẩm đang chọn**!

---

## 2. Cây Tiến Hóa & Rẽ Nhánh Thực Phẩm

- **Chợ Lv1 (Mặc định):** **Cà Chua Chín** — ném đơn mục tiêu theo quỹ đạo cầu vồng (parabol), sát thương nhẹ (`24`), làm quen cơ chế thủ nhà.
- **Mở khóa rẽ nhánh (từ Chợ Lv2):** Người chơi chọn **1 nhánh chuyên hóa duy nhất trong trận** (nâng sâu 3 cấp: `Bậc 1 → Bậc 2 → Bậc 3 MAX`), đồng thời thay đổi hẳn thực phẩm tiểu thương cầm trên tay:

| Nhánh | Thực phẩm thay thế | Vai trò chiến thuật | Bậc 1 | Bậc 2 | Bậc 3 (Tối đa — Đột biến) | Khi bật Skill Chủ Động (*Xả Kho*) |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **1. Khống Chế** | **Cục Đá Lạnh** | Trị địch chạy nhanh / Sát thủ / Spam đông | Chậm `15%` chạy & đánh (`1.5s`), dmg `22` | Chậm `25%` (`1.8s`), nổ văng vụn đá nhỏ (`75px`), dmg `28` | Chậm `35%` (`2.0s`); tích đủ **3 cục** → **Đóng Băng cứng `1.2s`** (miễn đóng băng lại `4s`) | **Mưa Đá Lạnh:** Đóng băng toàn bộ địch đứng sát cổng `1.2s` + chậm `35%` trong `3s` |
| **2. Suy Yếu** | **Hũ Mắm Tôm** *(hoặc Chanh/Hành Tím)* | Trị tướng Đỡ Đòn (Tank) máu trâu | Giảm `12%` Công & Giáp (`2.5s`) + rút `2.5%` Máu tối đa/s (`2s`) | Giảm `22%` Công & Giáp (`3.0s`) + rút `4%` Máu tối đa/s (`2.5s`), vũng tím `85px` | Giảm `32%` Công & Giáp (`3.5s`) + rút `5.5%` Máu tối đa/s (`3s`), trần dmg/tick để cân bằng | **Bom Mắm Tôm:** Phủ vũng tím trước cổng `4s`, mọi địch bước vào dính ngay Suy Yếu max |
| **3. Sát Thương** | **Trái Sầu Riêng Gai** *(hoặc Ớt Hiểm)* | Dọn đợt lính đông / Ép sát thương nổ | Nổ hẹp `75px`, dmg `46` | Nổ vừa `105px`, dmg `64` + văng gai rỉa `12` | Nổ lớn `130px`, dmg `85` + **đẩy lùi nhẹ `70px`** khỏi cổng chợ | **Mưa Sầu Riêng:** Rơi 5 trái nổ lan liên tiếp dọn sạch cổng chợ & đẩy lùi |
| **4. Tiếp Tế** *(Gợi ý)* | **Ly Trà Đá / Bánh Mì** | Nuôi đội hình Tank + Xạ thủ phản công | Ném cho đồng minh gần cổng: hồi `6%` HP + `+12%` tốc đánh (`2.5s`) | Hồi `9%` HP + `+18%` tốc đánh (`3s`), lan `90px` | Hồi `12%` HP + `+25%` tốc đánh + xóa hiệu ứng chậm/suy yếu | **Tiệc Trà Đá:** Hồi `22%` HP & buff tốc đánh cho toàn bộ đồng minh nửa sân nhà |
| **5. Vơ Vét** *(Gợi ý)* | **Quả Cân / Chổi Lông Gà** | Chơi tham kinh tế, đẩy lùi câu giờ | Đẩy lùi `45px` + gắn ấn *Khách Sộp* (`+25%` Tiền Lẻ khi hạ) | Đẩy lùi `65px` + `+40%` Tiền Lẻ khi hạ (`4s`) | Đẩy lùi `85px` (nổ hẹp `80px`) + **`+60%` Tiền Lẻ** khi hạ | **Càn Quét Thu Tiền:** Đẩy lùi mạnh cả cổng & gắn ấn *Khách Sộp* lên mọi địch |

---

## 3. Bảng Chi Phí `Tiền Lẻ` & Luật Cân Bằng Bắt Buộc

### Chi phí dự kiến (`Tiền Lẻ` trong trận)
- Mở Chợ Lv2 & Chọn nhánh (Bậc 1): **`80`**
- Nâng nhánh lên Bậc 2: **`140`**
- Nâng nhánh lên Bậc 3 (Tối đa): **`240`**
- Kích hoạt Skill Chủ Động (*Xả Kho*): **`75` – `90`** (hồi chiêu `25s`)

### 5 Luật Khóa Cân Bằng (Tránh Phá Game)
1. **Miễn nhiễm khống chế lặp (CC Immunity):** Sau khi hết **Đóng Băng (`1.2s`)**, mục tiêu nhận miễn nhiễm đóng băng trong **`4.0s`** (vẫn chịu làm chậm nhẹ) để không bao giờ bị khóa cứng đứng im tới chết.
2. **Trần sát thương `% Máu`:** Nhánh Suy Yếu (Mắm Tôm) có **cap tối đa `45–60 dmg/giây`** để mạnh đúng vai trò trị Tank trâu nhưng không quá lỗi khi có Boss/sự kiện máu cực lớn.
3. **Khóa tầm phòng thủ (`<= 360px`):** Tuyệt đối không ném tới khu vực Cờ Giữa (`1920px`) để giữ nguyên giá trị tranh chấp giữa sân.
4. **Sát thương Chợ không cộng dồn với Buff Công tiểu thương:** Tách riêng hệ số để nâng *Tay Nghề Quân* không vô tình làm Chợ mạnh gấp đôi.
5. **Ma trận khắc chế rõ ràng (Counterplay):**
   - Gặp **Đá Lạnh** → Dùng **Xạ thủ đứng rìa tầm** hoặc **Khiên Nắp Vung** + đội hình trải đều lane.
   - Gặp **Mắm Tôm** → Dùng **lính rẻ spam nhanh** (Mắm Tôm rút `% máu` ít hiệu quả trên lính máu giấy).
   - Gặp **Sầu Riêng** → Dùng **Tank trâu đi tách nhịp** hoặc **Trà Đá Hồi Sức** đỡ đợt nổ.

---

## 4. Chỉ Số Thống Kê Cần Thu Thập Khi Playtest (Telemetry Checklist)

Khi bắt đầu thử nghiệm cân bằng, cần log các chỉ số sau vào cuối mỗi trận để tinh chỉnh số liệu:
- `avg_match_duration_sec` — Mục tiêu **`180s – 270s`** (nếu thường xuyên chạm `300s` hết giờ là Chợ đang thủ quá khỏe → giảm Rổ Hàng hoặc tăng hồi nạp).
- `base_defense_damage_share` — Tỉ lệ sát thương do Chợ gây ra / tổng sát thương toàn trận (mục tiêu **`12% – 22%`**, vượt `30%` là dấu hiệu thủ rùa).
- `branch_pick_rate` & `branch_win_rate` — Tỉ lệ chọn & tỉ lệ thắng giữa 3–5 nhánh (mục tiêu winrate lệch nhau `< ±6%`).
- `avg_freeze_uptime_pct` — Tỉ lệ thời gian 1 Tank bị đóng băng trước cổng (mục tiêu **`< 25%`**).
- `tien_le_earned_per_min` — Lượng `Tiền Lẻ` kiếm trung bình mỗi phút (mục tiêu đủ lên tối đa 1 nhánh + 2–3 lần bật Skill trong trận 4 phút).

---

## 5. Dữ Liệu & Asset Cần Chuẩn Bị Khi Triển Khai

### Cấu trúc dữ liệu C# dự kiến (`scripts/Gameplay/MarketDefenseCatalog.cs`)
- `MarketDefenseBranchId`: `TomatoBase`, `IceFreeze`, `ShrimpPasteWeaken`, `DurianBurst`, `TeaSupply`, `ScavengerScale`
- `MarketDefenseTierConfig`: `Cost`, `Range`, `FireInterval`, `BaseDamage`, `SplashRadius`, `SlowPct`, `SlowDuration`, `FreezeStacks`, `FreezeDuration`, `WeakenPct`, `MaxHpDotPct`, `MaxDotCap`, `KnockbackX`, `BonusCashPct`, `AmmoCapacity`, `ReloadSeconds`

### Bộ Asset Sprite / VFX cần vẽ khi chốt nhánh
1. Sprite tiểu thương thủ chợ đứng trên chòi/cổng (2–3 frame ném tay cho từng cấp Chợ).
2. Icon & đạn bay cho từng loại thực phẩm: **Cà chua chín**, **Cục đá lạnh**, **Hũ mắm tôm tím**, **Trái sầu riêng gai** (và **Ly trà đá** / **Quả cân** nếu lấy thêm nhánh 4–5).
3. Hiệu ứng nổ bép (splat/impact): vệt nước cà chua đỏ, tinh thể băng vỡ + khung đóng băng bọc nhân vật, vũng mùi mắm tôm tím + icon choáng, gai sầu riêng văng nổ.

---

## 6. Ghi Chú Hạng Mục Làm Sau (Art & Audio Backlog)

Theo chốt của người dùng, 3 hạng mục thẩm mỹ & âm thanh lớn dưới đây sẽ được triển khai ở giai đoạn tiếp theo sau khi chốt gọn toàn bộ gameplay và HUD:

1. **Ngoại hình riêng cho từng Tiểu thương chiến đấu (8 khung Walk / Attack / Hit / Die):**
   - Tạo bộ sprite riêng cho từng vai trò (`Bé Ba Bán Hoa`, `Cậu Năm Shipper`, `Chú Tư Bán Cá`, Tank, Xạ thủ, Sát thủ) đồng bộ tỉ lệ ~190px với `Mrs. 7` và 2 Thủ Chợ (`DefenderFemale`, `DefenderMale`) để dễ đọc giao tranh khi đông quân.
2. **Tiến hóa ngoại hình Nhà Chợ theo cấp & trạng thái hư hại:**
   - Dựng thêm prefab/sprite **Chợ Lv2 & Chợ Lv3** (mái ngói/tre nâng cấp, đèn lồng, giỏ thực phẩm theo nhánh).
   - Hiệu ứng **Chợ dưới 30% máu:** rung nhẹ khi bị đánh + khói cảnh báo trên mái để tăng cảm giác khẩn cấp.
3. **Âm thanh SFX & Phản hồi xúc giác (Game Feel):**
   - Bộ SFX đặc trưng cho từng loại thực phẩm (*bép* cà chua, *choang* vỡ đá lạnh, *bụp* hũ mắm tôm, *rầm* sầu riêng), tiếng *ting* tờ Tiền lẻ bay vào ví, tiếng nâng cấp Chợ và rung màn hình nhẹ (`Screen Shake`) khi bật `Xả Kho!`.
