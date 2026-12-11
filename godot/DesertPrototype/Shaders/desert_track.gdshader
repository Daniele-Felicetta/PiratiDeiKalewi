shader_type spatial;
render_mode blend_mul, depth_draw_never, cull_disabled, unshaded;

uniform vec4 _DSSunDir = vec4(0.40, 0.70, -0.50, 1.0);
uniform float _RemapUvX = 0.0;

varying vec2 v_uv;
varying vec4 v_col;
varying vec3 v_world_pos;

float Depth(vec2 p, float lug) {
	float ax = abs(p.x);
	float groove = 1.0 - smoothstep(0.28, 0.60, ax);
	float q = (ax - 0.74) / 0.15;
	float berm = exp(-q * q) * (1.0 - smoothstep(0.86, 1.0, ax));
	float t = fract(p.y * 9.0 + ax * 1.1);
	float block = smoothstep(0.28, 0.42, t) * (1.0 - smoothstep(0.78, 0.92, t));
	return groove * (0.62 + 0.38 * block * lug) - 0.38 * berm;
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_uv = _RemapUvX > 0.5 ? vec2(UV.x * 2.0 - 1.0, UV.y) : UV;
	v_col = COLOR;
	vec4 clip = PROJECTION_MATRIX * (MODELVIEW_MATRIX * vec4(VERTEX, 1.0));
	clip.z += 0.00003 * clip.w;
	POSITION = clip;
}

void fragment() {
	vec2 p = v_uv;
	float age = v_col.b;
	float deep = v_col.a;
	vec2 F = v_col.rg * 2.0 - 1.0;
	if (dot(F, F) < 1e-4) {
		F = vec2(0.0, 1.0);
	} else {
		F = normalize(F);
	}
	vec2 R = vec2(F.y, -F.x);
	float dist = distance(v_world_pos, CAMERA_POSITION_WORLD);
	float lug = 1.0 - smoothstep(5.0, 18.0, dist);
	float d = Depth(p, lug);
	const float ex = 0.04;
	const float ey = 0.004;
	float gx = (Depth(p + vec2(ex, 0.0), lug) - Depth(p - vec2(ex, 0.0), lug)) / (2.0 * ex) / 0.15;
	float gy = (Depth(p + vec2(0.0, ey), lug) - Depth(p - vec2(0.0, ey), lug)) / (2.0 * ey);
	float amp = 0.022 * mix(0.55, 1.6, deep) * (1.0 - 0.7 * age);
	vec2 g = (R * gx + F * gy) * amp;
	vec3 n = normalize(vec3(g.x, 1.0, g.y));
	vec3 L = normalize(_DSSunDir.xyz);
	float fl = max(L.y, 0.03);
	float nl = clamp(dot(n, L), 0.0, 1.0);
	float sunK = clamp(L.y * 5.0 + 0.2, 0.0, 1.0) * _DSSunDir.w;
	const float amb = 0.38;
	float lit = (nl + amb) / (fl + amb);
	float shade = mix(1.0, lit, sunK) * (1.0 - 0.26 * clamp(d, 0.0, 1.0) * mix(0.6, 1.2, deep) * (1.0 - 0.6 * age));
	float fade = (1.0 - smoothstep(0.55, 1.0, age)) * (1.0 - smoothstep(35.0, 75.0, dist));
	ALBEDO = vec3(mix(1.0, shade, fade));
	ALPHA = 1.0;
}
