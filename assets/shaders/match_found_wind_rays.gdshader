shader_type canvas_item;
render_mode blend_add;

// Bầu không khí Cuồng Phong Rừng Tre (giống ảnh concept):
// 1. Tia nắng vàng chiếu xiên từ góc trên-phải xuyên qua tán tre.
// 2. Vòng gió xoáy mềm cuộn tròn quanh hộp Tìm thấy trận ở trung tâm.
uniform float aspect_ratio = 1.7777;
uniform float rays_intensity : hint_range(0.0, 1.5) = 0.44;
uniform float wind_intensity : hint_range(0.0, 1.5) = 0.46;
uniform float wind_speed : hint_range(0.1, 3.0) = 0.90;
uniform vec3 sun_color : source_color = vec3(1.0, 0.84, 0.44);
uniform vec3 wind_color : source_color = vec3(0.90, 0.95, 0.82);

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.23);
	return fract(p.x * p.y);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

void fragment() {
	vec4 base_mod = COLOR;
	float t = TIME;

	// --- 1. TIA NẮNG VÀNG CHIẾU XIÊN TỪ GÓC TRÊN-PHẢI ---
	// Chuyển về tọa độ cân tỉ lệ quanh nguồn sáng đặt ở trên-phải (0.86 * aspect, -0.18)
	vec2 p = vec2(UV.x * aspect_ratio, UV.y);
	vec2 sun_origin = vec2(aspect_ratio * 0.84, -0.22);
	vec2 from_sun = p - sun_origin;
	float sun_dist = length(from_sun);
	float sun_angle = atan(from_sun.y, from_sun.x);

	// 4-5 dải tia nắng mềm đung đưa nhẹ như xuyên qua kẽ lá tre
	float beam1 = pow(0.5 + 0.5 * sin(sun_angle * 15.0 + t * 0.28), 2.6);
	float beam2 = pow(0.5 + 0.5 * sin(sun_angle * 23.0 - t * 0.22 + 1.9), 3.2);
	float beams = beam1 * 0.62 + beam2 * 0.38;

	// Giới hạn tia nắng tập trung chiếu chéo từ góc trên-phải sang giữa và mờ dần về dưới-trái
	float angle_cone = smoothstep(0.95, 1.85, sun_angle) * (1.0 - smoothstep(2.45, 3.05, sun_angle));
	float radial_fade = (1.0 - smoothstep(0.15, aspect_ratio * 1.05, sun_dist)) * smoothstep(0.0, 0.25, sun_dist);
	float corner_haze = pow(1.0 - smoothstep(0.0, aspect_ratio * 0.72, sun_dist), 2.2) * 0.48;
	float sun_val = (beams * angle_cone * radial_fade * 0.88 + corner_haze) * rays_intensity;

	// --- 2. VÒNG GIÓ XOÁY MỀM CUỘN QUANH HỘP TRUNG TÂM ---
	vec2 c = (UV - vec2(0.5, 0.5)) * vec2(aspect_ratio, 1.0);
	// Hình elip ôm gọn bên ngoài hộp 820x490 ở giữa màn hình
	vec2 ec = vec2(c.x * 0.78, c.y * 1.18);
	float r = length(ec);
	float ang = atan(ec.y, ec.x);

	// Vành gió xoáy tập trung ở vùng thoáng xung quanh hộp giữa (r từ ~0.28 -> 0.88)
	float ring_mask = smoothstep(0.26, 0.40, r) * (1.0 - smoothstep(0.58, 0.88, r));

	// Noise tuần hoàn theo góc (dùng cos/sin để tuyệt đối không bị đường nối ở -PI/+PI)
	float n_ang = ang - t * wind_speed * 0.38;
	float n_mod = vnoise(vec2(cos(n_ang) * 1.8 + r * 3.2, sin(n_ang) * 1.8 + r * 3.2));

	// 2 lớp dải xoắn cuộn mượt ngược chiều kim đồng hồ: nền khí mỏng + vệt gió mảnh sắc
	float swirl_phase1 = ang * 2.0 + r * 10.5 - t * wind_speed * 1.25 + n_mod * 1.15;
	float swirl_phase2 = ang * 3.0 + r * 15.5 - t * wind_speed * 1.75 + 2.1 - n_mod * 0.90;

	float s1 = 0.5 + 0.5 * sin(swirl_phase1);
	float s2 = 0.5 + 0.5 * sin(swirl_phase2);
	float wind_mist = pow(s1, 2.2) * 0.58 + pow(s2, 2.8) * 0.42;
	float wind_streak = pow(s1, 6.0) * 0.62 + pow(s2, 8.0) * 0.38;

	// Biến thiên mờ dọc theo cung để các luồng gió lướt thanh thoát, nhẹ nhàng
	float arc_a = ang - t * wind_speed * 0.62;
	float arc_fade = 0.45 + 0.55 * vnoise(vec2(cos(arc_a) * 1.5 + 4.2, sin(arc_a) * 1.5 + 4.2));
	float wind_eff = (wind_mist * 0.17 + wind_streak * 0.33) * ring_mask * arc_fade * wind_intensity;

	// blend_add cộng tuyến tính (rgb * alpha) nên giữ cường độ nắng chuẩn như cũ và gió hiển thị đều 360°
	float sun_eff = sun_val * (0.36 + sun_val * 0.42);
	vec3 final_rgb = clamp(sun_color * sun_eff + wind_color * wind_eff, vec3(0.0), vec3(0.95));

	COLOR = vec4(final_rgb * base_mod.rgb, base_mod.a);
}
