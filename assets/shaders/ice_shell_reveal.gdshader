shader_type canvas_item;

uniform float reveal_progress : hint_range(0.0, 1.0) = 0.0;
uniform float shell_opacity : hint_range(0.0, 1.0) = 0.88;

void fragment() {
	vec4 tex = texture(TEXTURE, UV);
	if (tex.a <= 0.01 || reveal_progress <= 0.005) {
		discard;
	}

	// Độ cao tính từ chân (0.0 ở đáy tuyết -> 1.0 ở đỉnh gai băng)
	float from_bottom = 1.0 - UV.y;
	// Mép đóng băng dạng tinh thể răng cưa leo từ chân lên đầu
	float jag = sin(UV.x * 26.0) * 0.045 + cos(UV.x * 13.0 + 1.2) * 0.03;
	float edge = reveal_progress * 1.12 + jag;

	float mask = 1.0 - smoothstep(edge - 0.07, edge + 0.02, from_bottom);
	if (mask <= 0.01) {
		discard;
	}

	// Đường viền tinh thể sáng lấp lánh ngay tại ranh giới đóng băng đang leo lên
	float front_glow = smoothstep(0.10, 0.0, abs(from_bottom - edge)) * step(reveal_progress, 0.98);
	float sparkle = 0.92 + 0.08 * sin(TIME * 6.0 + UV.x * 18.0 + UV.y * 14.0);

	vec3 col = tex.rgb * sparkle + vec3(0.45, 0.85, 1.0) * front_glow * 0.55;
	// Hơi làm trong nhẹ vùng lõi giữa để nhìn rõ nhân vật bị đóng băng bên trong
	float center_dist = length((UV - vec2(0.5, 0.56)) * vec2(1.4, 1.1));
	float hollow_alpha = mix(0.68, 1.0, smoothstep(0.18, 0.52, center_dist));

	COLOR = vec4(col, tex.a * mask * shell_opacity * hollow_alpha);
}
