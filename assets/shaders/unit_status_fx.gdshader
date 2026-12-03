shader_type canvas_item;

// Shader trạng thái trực tiếp trên sprite nhân vật (gl_compatibility mobile-safe):
// - freeze_progress (0..1): đóng băng tinh thể dâng dần từ CHÂN (UV.y = 1.0) lên ĐẦU (UV.y = 0.0) với đường ranh băng răng cưa lấp lánh
// - chill_amount (0..1): hơi lạnh phủ nhẹ phần chân & viền lạnh trước khi đông cứng
// - weaken_amount (0..1): ám khí tím nhẹ vùng vai/chân khi trúng Mắm Tôm (không biến toàn bộ nhân vật thành 1 khối màu bệt)
uniform float freeze_progress : hint_range(0.0, 1.0) = 0.0;
uniform float chill_amount : hint_range(0.0, 1.0) = 0.0;
uniform float weaken_amount : hint_range(0.0, 1.0) = 0.0;

void fragment() {
	vec4 modulate_color = COLOR;
	vec4 tex = texture(TEXTURE, UV);

	if (tex.a < 0.01) {
		COLOR = vec4(0.0);
	} else {
		vec3 rgb = tex.rgb;

		// 1. Hiệu ứng hơi lạnh phủ từ dưới chân lên nhẹ khi bị làm chậm / tích đá lạnh
		if (chill_amount > 0.01) {
			float cold_rise = smoothstep(1.05 - chill_amount * 0.72, 1.0, UV.y);
			vec3 cold_tint = mix(rgb, vec3(0.55, 0.88, 1.0), 0.42 * chill_amount * cold_rise);
			float frost_sparkle = smoothstep(0.86, 1.0, sin(UV.x * 26.0 + UV.y * 18.0 - TIME * 4.5));
			rgb = cold_tint + vec3(0.32, 0.55, 0.72) * (frost_sparkle * 0.25 * chill_amount * cold_rise);
		}

		// 2. Hiệu ứng Đóng Băng dâng dần từ CHÂN (UV.y = 1) lên ĐẦU (UV.y = 0) với mép băng tinh thể răng cưa
		if (freeze_progress > 0.005) {
			float jagged = (sin(UV.x * 22.0) * 0.035 + cos(UV.x * 47.0 + 1.3) * 0.020);
			float frontier = (1.02 - freeze_progress * 1.12) + jagged;
			float frozen_mask = smoothstep(frontier - 0.035, frontier + 0.035, UV.y);

			// Chuyển vùng đã đóng băng sang sắc băng pha lê trong xanh kèm vân phản chiếu tinh thể
			float luma = dot(rgb, vec3(0.299, 0.587, 0.114));
			vec3 ice_base = mix(vec3(0.32, 0.76, 0.98), vec3(0.86, 0.98, 1.0), clamp(luma * 1.15, 0.0, 1.0));
			float facet = smoothstep(0.65, 0.96, sin((UV.x * 16.0 - UV.y * 12.0) + 0.8) * cos(UV.x * 9.0 + UV.y * 15.0));
			float shine = smoothstep(0.90, 1.0, sin((UV.x * 2.5 + UV.y * 1.8) * 3.14159 - TIME * 2.4));
			vec3 ice_col = ice_base + vec3(0.28, 0.40, 0.46) * facet + vec3(0.45, 0.55, 0.60) * shine;

			// Đường viền tuyết trắng sáng ngay mặt cắt đóng băng đang bò lên
			float edge_band = (1.0 - smoothstep(0.0, 0.065, abs(UV.y - frontier))) * step(0.02, freeze_progress) * step(freeze_progress, 0.98);
			rgb = mix(rgb, ice_col, frozen_mask * 0.84);
			rgb += vec3(0.70, 0.95, 1.0) * (edge_band * 0.65);
		}

		// 3. Ám mùi tím nhẹ ở phần chân/mép khi dính Mắm Tôm
		if (weaken_amount > 0.01) {
			float stink_rise = smoothstep(0.40, 1.0, UV.y);
			float pulse = 0.75 + 0.25 * sin(TIME * 5.0 + UV.y * 8.0);
			rgb = mix(rgb, vec3(0.72, 0.36, 0.92), 0.28 * weaken_amount * stink_rise * pulse);
		}

		COLOR = vec4(rgb, tex.a) * modulate_color;
	}
}
