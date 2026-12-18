# Âm thanh Market-mobile

Bộ này có 4 bản nhạc và 38 hiệu ứng. Mã nguồn compose.py chứa giai điệu, hợp âm, nhịp trống, cách tổng hợp từng nhạc cụ, các hiệu ứng và hạt giống tạo nhiễu 361205. Âm thanh được tạo trên máy cho dự án từ sóng sin, nhiễu lọc, biến đổi cao độ và đường bao biên độ. Không dùng bản thu, giọng người, nhạc nền, MIDI, soundfont, sample hay vòng lặp của bên thứ ba. Mã tạo âm thanh được viết với sự hỗ trợ của AI.

## Nhạc nền

| Bản nhạc | File | Nhịp mỗi phút | Thời lượng |
| --- | --- | ---: | ---: |
| Chợ lên đèn | lobby.ogg | 100 | 76,80 giây |
| Sửa soạn | prep.ogg | 112 | 51,43 giây |
| Giữ chợ | battle.ogg | 136 | 70,59 giây |
| Tan phiên | summary.ogg | 84 | 45,71 giây |

Godot dùng OGG Vorbis stereo 32 kHz cho nhạc lặp và WAV PCM 16 bit mono 32 kHz cho hiệu ứng. Giữ các file .import đi cùng tài nguyên. Âm lượng tổng và tắt tiếng sử dụng AudioManager hiện có. Git LFS quản lý WAV và OGG trong dự án.

## Tạo lại trong một thư mục riêng

Dùng Python 3.13 với numpy 2.5.5, scipy 1.18.1 và soundfile 0.14.0. Đây là các công cụ xử lý và mã hóa, không cung cấp nội dung âm thanh. Game không cần cài các thư viện này.

Từ thư mục chứa mã tạo, chạy `python compose.py audio-rebuild`. Dùng thư mục đích mới để tránh ghi đè file đang dùng. Script chỉ tạo âm thanh. Godot tạo dữ liệu nhập riêng.

## Đối chiếu

manifest.csv ghi đường dẫn, sự kiện, thời lượng, tần số lấy mẫu, số kênh, mức đỉnh, SHA-256 file gốc và SHA-256 mẫu PCM 16 bit giải mã theo thứ tự little-endian xen kẽ hai kênh với nhạc stereo. Chuỗi định danh trong vỏ OGG có thể thay đổi khi tạo lại. So sánh thêm PCM với cùng môi trường nếu cần. Hãy giữ bản gốc, mã nguồn và bảng kê cùng phiên bản phát hành.

Mã SHA-256 của compose.py là `04af32e52aecb15084bb18da2ca7e00cbd6a51262bf96e5334af7f9bccada13b`.

## Giới hạn kiểm tra

Đã chạy thử trong Godot 4.7.2 .NET ở chế độ headless trên Windows với dự án thử tách biệt. Đã kiểm tra tải và gọi phát 38 hiệu ứng, 4 điểm lặp, chuyển nhạc, thao tác nút, tắt tiếng và tín hiệu thắng, thua, hòa. Chưa đánh giá trên loa điện thoại hoặc trong trận mạng thực tế. Trước khi phát hành, nên nghe bản Android trên loa ngoài và tai nghe, chuyển ứng dụng qua lại, thử nhiều đơn vị đánh cùng lúc và mở lại game sau khi tắt âm.

Bảng kê chỉ mô tả 42 tài nguyên âm thanh trong bộ này. Chưa thực hiện đối sánh với kho nhạc thương mại. Hồ sơ không xác nhận độc quyền, không bảo đảm không có khiếu nại hoặc kết quả xét duyệt của Google Play.
