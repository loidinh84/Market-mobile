shader_type canvas_item;

// Vệt ánh sáng vàng kim lướt chéo định kỳ trên nút khi đang ở chế độ Xếp Hạng.
uniform float shine_strength : hint_range(0.0, 1.0) = 0.0;
uniform vec4 shine_color : source_color = vec4(1.0, 0.94, 0.72, 1.0);
uniform float cycle_seconds = 3.4;
uniform float sweep_seconds = 0.62;
uniform float band_width = 0.14;

void fragment() {
	vec4 base_mod = COLOR;
	vec4 tex = texture(TEXTURE, UV);
	vec4 result = tex * base_mod;

	if (shine_strength > 0.001 && tex.a > 0.05) {
		float phase = mod(TIME, cycle_seconds);
		if (phase < sweep_seconds) {
			float progress = phase / sweep_seconds;
			float diag = UV.x * 0.85 + UV.y * 0.35;
			float center = mix(-0.35, 1.55, progress);
			float band = 1.0 - smoothstep(0.0, band_width, abs(diag - center));
			result.rgb += shine_color.rgb * band * shine_strength;
		}
	}

	COLOR = result;
}
