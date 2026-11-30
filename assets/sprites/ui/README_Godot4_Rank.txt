HỖN CHIẾN CHỢ LỚN - BỘ ASSET UI & VFX TAB ĐẤU HẠNG (GODOT 4)
============================================================

1. CẤU TRÚC FILE (PNG NỀN TRONG SUỐT - RGBA):
- frames/frame_rank_info_9patch.png   (400 x 180 px) : Khung thẻ Thông tin Rank (viền đỏ son + tam giác Đông Sơn vàng đồng).
- effects/fx_rank_corner.png          (384 x 384 px) : Hiệu ứng lửa góc trên-trái (đã bỏ vệt sọc chéo, thu mảnh sát góc).
- effects/fx_rank_halo.png            (256 x 256 px) : Hào quang 12 tia xoay sau huy hiệu Rank.
- effects/fx_rank_ember_soft.png      (128 x 128 px) : Hạt tàn lửa tròn glow mềm (nhuộm màu trong GPUParticles2D).
- effects/fx_rank_ember_spark.png     (128 x 128 px) : Hạt ánh kim 4 cánh lóe sáng.
- buttons/btn_season_rewards.png      (128 x 128 px) : Nút tròn Thưởng mùa (tròn đều đối xứng, cúp trắng sắc nét).
- rank_assets_preview.png                            : Ảnh xem trước toàn bộ asset trên nền tối.

2. GỢI Ý CẤU HÌNH NHANH TRONG GODOT 4:
- frame_rank_info_9patch.png (NinePatchRect):
  + Patch Margin Left / Right / Top / Bottom: 36 px.
- fx_rank_corner.png (TextureRect ở 4 góc):
  + Góc trên-trái: bình thường; Trên-phải: Flip H; Dưới-trái: Flip V; Dưới-phải: Flip H + Flip V.
  + Gắn CanvasItemMaterial (Blend Mode = Add) + Tween modulate.a dao động 0.75 <-> 1.0 để lửa bập bùng nhẹ.
- fx_rank_halo.png:
  + Đặt Pivot Offset = (128, 128), xoay chậm trong _process(delta): rotation += delta * 0.35.
- btn_season_rewards.png (TextureButton):
  + Đặt Pivot Offset = size / 2 để khi bấm nhún (scale = 0.96) cân đối hoàn toàn.
