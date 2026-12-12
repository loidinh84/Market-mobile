shader_type canvas_item;

// Hướng chạy: từ góc dưới-trái lên góc trên-phải (X dương = sang phải, Y âm = đi lên)
uniform vec2 scroll_speed = vec2(0.055, -0.055);

// Độ rõ của lớp họa tiết nền
uniform float layer_opacity : hint_range(0.0, 1.0) = 0.13;

// Tông màu phủ giúp icon hòa chìm vào màu nền sảnh Layer 1 (#B5E2F5)
uniform vec4 tint_color : source_color = vec4(0.709804, 0.886275, 0.960784, 1.0);

// Độ mờ dần về phía 4 góc màn hình (0.0 = đều màu toàn khung)
uniform float edge_vignette : hint_range(0.0, 1.0) = 0.0;

// Tỷ lệ phóng to/thu nhỏ họa tiết (lớn hơn = icon nhỏ hơn, lặp nhiều hơn)
uniform float tile_scale : hint_range(0.5, 3.0) = 1.65;

// Độ lệch cộng thêm để tạo hiệu ứng trượt/chuyển động ngược mượt khi đổi tab
uniform vec2 manual_offset = vec2(0.0, 0.0);

void fragment() {
    // Tách fract() ra khỏi UV để giữ derivative liên tục (tránh đường seam khi wrap),
    // kết hợp với texture_repeat = Enabled trên TextureRect để cuộn vô tận mượt mà
    vec2 scroll_offset = fract(scroll_speed * TIME + manual_offset);
    vec2 scrolled_uv = UV * tile_scale - scroll_offset;
    vec4 tex = texture(TEXTURE, scrolled_uv);

    // Vignette chiều sâu mềm ở rìa màn hình (tắt khi edge_vignette = 0.0)
    vec2 centered = (UV - vec2(0.5, 0.5)) * vec2(1.6, 1.45);
    float dist = clamp(length(centered), 0.0, 1.0);
    float depth_fade = 1.0 - edge_vignette * pow(dist, 1.4);

    // Khử sắc tím gốc của texture về độ sáng xám rồi tô đúng tint_color (#B5E2F5)
    float luma = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
    float shade = clamp(mix(0.45, 1.08, luma), 0.0, 1.0);
    vec3 final_rgb = tint_color.rgb * shade;
    float final_alpha = tex.a * layer_opacity * tint_color.a * depth_fade;

    COLOR = vec4(final_rgb, final_alpha);
}
