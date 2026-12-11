shader_type spatial;
render_mode blend_mul, depth_draw_never, cull_disabled, unshaded;

uniform vec4 _DSSunDir = vec4(0.40, 0.70, -0.50, 1.0);
uniform float _Age = 0.0;                        // 0 fresh .. 1 gone
uniform vec2 _HalfSize = vec2(0.14, 0.22);       // half the quad: toe towards local +Z

varying vec2 v_uv;
varying vec2 v_fwd;
varying vec3 v_world_pos;

float Pit(vec2 p) {
	vec2 a = (p - vec2(0.0, 0.30)) / vec2(0.58, 0.50);
	vec2 b = (p - vec2(0.0, -0.58)) / vec2(0.44, 0.30);
	float sole = 1.0 - smoothstep(0.50, 1.0, length(a));
	float heel = 1.0 - smoothstep(0.50, 1.0, length(b));
	return max(sole, heel);
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_uv = VERTEX.xz / _HalfSize;
	v_fwd = (MODEL_MATRIX * vec4(0.0, 0.0, 1.0, 0.0)).xz;
	vec4 clip = PROJECTION_MATRIX * (MODELVIEW_MATRIX * vec4(VERTEX, 1.0));
	clip.z += 0.00003 * clip.w;
	POSITION = clip;
}

void fragment() {
	vec2 p = v_uv;
	float age = _Age;
	vec2 F = dot(v_fwd, v_fwd) < 1e-4 ? vec2(0.0, 1.0) : normalize(v_fwd);
	vec2 R = vec2(F.y, -F.x);
	float pit = Pit(p);
	const float e = 0.05;
	float gx = (Pit(p + vec2(e, 0.0)) - Pit(p - vec2(e, 0.0))) / (2.0 * e) / 0.15;
	float gy = (Pit(p + vec2(0.0, e)) - Pit(p - vec2(0.0, e))) / (2.0 * e) / 0.24;
	vec2 g = (R * gx + F * gy) * 0.030;
	vec3 n = normalize(vec3(g.x, 1.0, g.y));
	vec3 L = normalize(_DSSunDir.xyz);
	float fl = max(L.y, 0.03);
	float nl = clamp(dot(n, L), 0.0, 1.0);
	float sunK = clamp(L.y * 5.0 + 0.2, 0.0, 1.0) * _DSSunDir.w;
	const float amb = 0.38;
	float lit = (nl + amb) / (fl + amb);
	float shade = mix(1.0, lit, sunK) * (1.0 - 0.20 * pit);
	float dist = distance(v_world_pos, CAMERA_POSITION_WORLD);
	float fade = (1.0 - smoothstep(0.50, 1.0, age)) * (1.0 - smoothstep(28.0, 60.0, dist));
	ALBEDO = vec3(mix(1.0, shade, fade));
	ALPHA = 1.0;
}
