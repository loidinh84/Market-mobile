shader_type canvas_item;

// Hiệu ứng sóng giấy 2.5D cho tờ Tiền Lẻ khi rơi chao và bay uốn lượn về ví
uniform float wave_amp : hint_range(0.0, 0.08) = 0.040;
uniform float wave_freq : hint_range(1.0, 14.0) = 6.2;
uniform float wave_speed : hint_range(0.0, 24.0) = 10.5;
uniform float phase_offset = 0.0;
uniform float twist_amount : hint_range(0.0, 0.25) = 0.085;
uniform float glint_strength : hint_range(0.0, 1.0) = 0.32;

void fragment() {
	vec4 modulate_color = COLOR;
	vec2 uv = UV;
	float t = TIME * wave_speed + phase_offset;

	// Sóng giấy uốn lượn dọc thân tờ tiền
	float wave_y = sin(uv.x * wave_freq - t) * wave_amp;
	// Độ co nhẹ ở 2 mép giấy khi tờ tiền uốn chữ S
	float edge_factor = abs(uv.x - 0.5) * 2.0;
	float wave_x = cos(uv.y * 4.6 + t * 0.85) * (wave_amp * 0.38 * edge_factor);
	// Độ xoắn nghiêng nhẹ tạo cảm giác lật giấy 2.5D
	float tilt_y = (uv.x - 0.5) * sin(t * 0.7) * twist_amount;

	vec2 warped_uv = uv + vec2(wave_x, wave_y + tilt_y);

	if (warped_uv.x < 0.0 || warped_uv.x > 1.0 || warped_uv.y < 0.0 || warped_uv.y > 1.0) {
		COLOR = vec4(0.0);
	} else {
		vec4 tex = texture(TEXTURE, warped_uv);
		// Đổ sáng/tối tinh tế theo nếp gấp sóng giấy
		float fold_shade = cos(uv.x * wave_freq - t) * 0.085 * clamp(wave_amp / 0.04, 0.0, 1.5);
		// Vệt ánh vàng lấp lánh chạy chéo tờ tiền khi bay trong gió
		float glint_band = smoothstep(0.91, 1.0, sin((uv.x * 2.2 + uv.y * 1.4) * 3.14159 - t * 0.65));
		tex.rgb += vec3(fold_shade) * tex.a;
		tex.rgb += vec3(1.0, 0.96, 0.72) * (glint_band * glint_strength * tex.a);
		COLOR = tex * modulate_color;
	}
}
