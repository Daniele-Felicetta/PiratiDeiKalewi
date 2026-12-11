shader_type canvas_item;

// Film grain over the finished frame. Exposure, colour grading and vignette are applied to the 3D scene before this
// (filmic_grade.glsl).
uniform sampler2D SCREEN_TEXTURE : hint_screen_texture, filter_nearest;

uniform float _Grain = 0.12;
uniform float _TimeSec = 0.0;

float Hash12(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

void fragment() {
	vec3 col = textureLod(SCREEN_TEXTURE, SCREEN_UV, 0.0).rgb;
	float t_seed = _TimeSec > 0.001 ? _TimeSec : TIME;
	float g = Hash12(floor(FRAGCOORD.xy) + vec2(fract(t_seed * 24.0) * 193.0, fract(t_seed * 17.0) * 317.0)) - 0.5;
	col += g * clamp(_Grain, 0.0, 1.0) * 0.055;
	COLOR = vec4(clamp(col, 0.0, 1.0), 1.0);
}
