shader_type canvas_item;

// Hiệu ứng nền động CỤC BỘ (100% ảnh nền giữ tĩnh, KHÔNG zoom/lắc toàn ảnh -> hoàn toàn không chóng mặt):
// 1. Mây 2D truyền thống trôi thật chậm & êm trên bầu trời đêm phía trên đầu nhân vật
// 2. Cô Út chớp mắt tự nhiên (khóa cứng theo hệ tọa độ UV nên chuẩn xác trên mọi tỉ lệ màn hình điện thoại)
// 3. Ánh đèn lồng thở ấm nhẹ, mặt nước sông lấp lánh dịu & vài ngôi sao nhấp nháy
uniform sampler2D cloud_tex : repeat_enable, filter_linear;
uniform sampler2D blink_tex : filter_linear;

uniform float cloud_speed = 0.010;
uniform float cloud_band_height = 0.237037; // 256 / 1080
uniform vec4 eye_uv_rect = vec4(0.4791667, 0.2814815, 0.0666667, 0.0444444); // x=920, y=304, w=128, h=48 on 1920x1080

uniform float glow_strength = 0.11;
uniform float water_shimmer = 0.045;

float soft_lamp(vec2 uv, vec2 pos, vec2 radius, float phase, float speed, float t) {
	vec2 d = (uv - pos) / radius;
	float falloff = exp(-dot(d, d) * 2.8);
	float pulse = 0.55 + 0.45 * sin(t * speed + phase);
	return falloff * pulse;
}

float star_twinkle(vec2 uv, vec2 pos, float phase, float t) {
	vec2 d = (uv - pos) * vec2(1.78, 1.0);
	float core = exp(-dot(d, d) * 24000.0);
	float tw = pow(0.5 + 0.5 * sin(t * 1.65 + phase), 3.0);
	return core * tw;
}

float blink_pulse(float local_t, float start_t) {
	float dt = local_t - start_t;
	// Nhắm nhanh (55ms) -> giữ nhắm (75ms) -> mở êm (65ms)
	float close_phase = smoothstep(0.0, 0.055, dt);
	float open_phase = 1.0 - smoothstep(0.130, 0.195, dt);
	return close_phase * open_phase;
}

void fragment() {
	vec2 uv = UV;
	vec4 col = texture(TEXTURE, uv);
	float t = TIME;

	// 1. Mây 2D trôi nhẹ nhàng trên dải bầu trời đêm (uv.y < 256/1080, hoàn toàn phía trên đầu Cô Út)
	if (uv.y < cloud_band_height) {
		vec2 cloud_uv = vec2(fract(uv.x - t * cloud_speed), uv.y / cloud_band_height);
		vec4 cloud = texture(cloud_tex, cloud_uv);
		// Làm mờ cực dịu ở mép dưới dải mây (nếu có)
		float bottom_fade = 1.0 - smoothstep(0.90, 1.0, cloud_uv.y);
		col.rgb = mix(col.rgb, cloud.rgb, cloud.a * bottom_fade * 0.96);
	}

	// 2. Cô Út chớp mắt tự nhiên (chu kỳ 8.4s gồm 1 lần chớp đơn + 1 nhịp chớp kép dễ thương)
	float cycle = mod(t, 8.4);
	float blink = max(
		blink_pulse(cycle, 2.8),
		max(blink_pulse(cycle, 6.9), blink_pulse(cycle, 7.24))
	);
	if (blink > 0.002) {
		vec2 eye_uv = (uv - eye_uv_rect.xy) / eye_uv_rect.zw;
		if (eye_uv.x > 0.0 && eye_uv.x < 1.0 && eye_uv.y > 0.0 && eye_uv.y < 1.0) {
			vec4 eye_col = texture(blink_tex, eye_uv);
			float fx = smoothstep(0.0, 0.10, eye_uv.x) * (1.0 - smoothstep(0.90, 1.0, eye_uv.x));
			float fy = smoothstep(0.0, 0.14, eye_uv.y) * (1.0 - smoothstep(0.86, 1.0, eye_uv.y));
			col.rgb = mix(col.rgb, eye_col.rgb, blink * fx * fy);
		}
	}

	// 3. Ánh sáng ấm thở nhịp chậm cục bộ trên đèn hoa sen & các lồng đèn chợ đêm
	float warm_glow = 0.0;
	warm_glow += soft_lamp(uv, vec2(0.402, 0.455), vec2(0.068, 0.095), 0.0, 1.20, t) * 1.15;
	warm_glow += soft_lamp(uv, vec2(0.055, 0.460), vec2(0.048, 0.072), 1.1, 1.35, t) * 0.72;
	warm_glow += soft_lamp(uv, vec2(0.142, 0.475), vec2(0.036, 0.062), 2.3, 1.15, t) * 0.55;
	warm_glow += soft_lamp(uv, vec2(0.178, 0.475), vec2(0.036, 0.062), 3.4, 1.40, t) * 0.55;
	warm_glow += soft_lamp(uv, vec2(0.205, 0.475), vec2(0.036, 0.062), 4.6, 1.25, t) * 0.55;
	warm_glow += soft_lamp(uv, vec2(0.260, 0.495), vec2(0.038, 0.060), 0.7, 1.10, t) * 0.52;
	warm_glow += soft_lamp(uv, vec2(0.768, 0.495), vec2(0.038, 0.060), 1.9, 1.18, t) * 0.52;
	warm_glow += soft_lamp(uv, vec2(0.840, 0.475), vec2(0.036, 0.062), 2.8, 1.32, t) * 0.55;
	warm_glow += soft_lamp(uv, vec2(0.868, 0.475), vec2(0.036, 0.062), 4.1, 1.15, t) * 0.55;
	warm_glow += soft_lamp(uv, vec2(0.928, 0.472), vec2(0.038, 0.062), 5.2, 1.28, t) * 0.52;
	warm_glow += soft_lamp(uv, vec2(0.365, 0.618), vec2(0.030, 0.046), 1.6, 1.45, t) * 0.60;
	warm_glow += soft_lamp(uv, vec2(0.655, 0.638), vec2(0.032, 0.048), 3.7, 1.35, t) * 0.65;
	col.rgb += vec3(1.0, 0.86, 0.48) * warm_glow * glow_strength;

	// 4. Ánh nước lấp lánh siêu nhẹ CHỈ trên hai khoang mặt sông (tránh hoàn toàn vùng thân nhân vật ở giữa)
	float river_y = smoothstep(0.57, 0.61, uv.y) * (1.0 - smoothstep(0.69, 0.73, uv.y));
	float river_left = smoothstep(0.24, 0.29, uv.x) * (1.0 - smoothstep(0.41, 0.44, uv.x));
	float river_right = smoothstep(0.55, 0.58, uv.x) * (1.0 - smoothstep(0.73, 0.77, uv.x));
	float river_mask = river_y * max(river_left, river_right);
	float ripple = 0.5 + 0.5 * sin(uv.y * 120.0 - t * 1.4 + sin(uv.x * 26.0 + t * 0.6));
	ripple = smoothstep(0.62, 0.98, ripple);
	col.rgb += vec3(0.76, 0.94, 0.92) * river_mask * ripple * water_shimmer;

	// 5. Vài ngôi sao nhỏ trên bầu trời đêm nhấp nháy êm dịu
	float stars = 0.0;
	stars += star_twinkle(uv, vec2(0.123, 0.125), 0.3, t);
	stars += star_twinkle(uv, vec2(0.366, 0.121), 1.9, t);
	stars += star_twinkle(uv, vec2(0.600, 0.145), 3.6, t);
	stars += star_twinkle(uv, vec2(0.834, 0.115), 5.1, t);
	col.rgb += vec3(1.0, 0.98, 0.85) * stars * 0.32;

	COLOR = col * COLOR;
}
