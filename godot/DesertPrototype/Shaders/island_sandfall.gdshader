shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_lambert, specular_disabled;

// The sand that pours off the edge of the flying island: the translation of Unity's IslandSandFall.shader. The mesh is only
// the middle line of a stream, each point given twice: here the two are drawn apart, sideways as the camera sees the stream.
// UV: x the side (-1 or 1), y the way down (0..1). UV2: x the width at that point (m), y the metres fallen.

uniform vec3 _Color = vec3(0.55, 0.41, 0.25);   // linear
uniform float _FogFloor : hint_range(0.0, 1.0) = 0.45;
uniform float _FogMul : hint_range(0.0, 1.0) = 0.4;

uniform vec4 _DSCloudShadow = vec4(0.0, 0.0, 0.30, 0.27);
uniform vec4 _DSFog = vec4(0.70, 0.67, 0.59, 1.0);
// the fog on surfaces, linear (the environment's); _DSFog is the sky's haze
uniform vec3 _DSSceneFog = vec3(0.45, 0.40, 0.31);
uniform float _DSFogDensity = 0.0016;

varying vec3 v_world_pos;

float H21(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float VNoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(H21(i), H21(i + vec2(1.0, 0.0)), f.x),
		mix(H21(i + vec2(0.0, 1.0)), H21(i + vec2(1.0, 1.0)), f.x),
		f.y
	);
}

void vertex() {
	vec3 p = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 side = cross(vec3(0.0, 1.0, 0.0), CAMERA_POSITION_WORLD - p);
	side = dot(side, side) > 1e-6 ? normalize(side) : vec3(1.0, 0.0, 0.0);
	// the stream sways a little in the wind, more the further it has fallen
	float sway = (VNoise(vec2(UV2.y * 0.07 - TIME * 0.35, 3.7)) - 0.5) * UV.y * 1.6;
	p += side * (UV.x * UV2.x * 0.5 + sway);
	v_world_pos = p;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(p, 1.0)).xyz;
}

float HeightFog(vec3 P, vec3 cam_pos) {
	const float k = 0.015;
	float hc = max(cam_pos.y + 2.4, 0.0);
	float hp = max(P.y + 2.4, 0.0);
	float a = exp(-k * hc);
	float b = exp(-k * hp);
	float dh = k * (hp - hc);
	return max(abs(dh) < 0.002 ? a : (a - b) / dh, _FogFloor) * _FogMul;
}

vec3 CloudShade(vec2 p, float t_sec) {
	vec2 q = (p + vec2(0.82, 0.57) * (t_sec * 5.5)) / 430.0 + 9.3;
	float nn = 0.0;
	float a = 0.5;
	for (int k = 0; k < 4; k++) {
		nn += VNoise(q) * a;
		q = q * 2.03 + 17.1;
		a *= 0.5;
	}
	float centre = 0.69 - _DSCloudShadow.w * 0.62;
	float dens = smoothstep(centre - 0.07, centre + 0.07, nn);
	return 1.0 - (_DSCloudShadow.z * dens) * vec3(1.0, 0.88, 0.62);
}

void fragment() {
	float across = UV.x;
	float way = UV.y;
	float metres = UV2.y;
	float width = UV2.x;
	float t = TIME;
	// long ropes of grains that run down at different speeds, and a fine glitter
	float ropes = VNoise(vec2(across * width * 1.7 + metres * 0.05, metres * 0.22 - t * 2.6));
	float finer = VNoise(vec2(across * width * 5.5 + 11.0, metres * 0.9 - t * 7.5));
	float grains = VNoise(vec2(across * width * 19.0, metres * 5.5 - t * 31.0));
	float breaks = VNoise(vec2(metres * 0.09 - t * 0.8, 5.0));
	float edge = clamp(1.0 - across * across, 0.0, 1.0);
	float body = edge * edge * smoothstep(0.18, 0.78, ropes * 0.62 + finer * 0.38) + edge * 0.10;
	body *= 0.72 + 0.56 * grains;
	body *= mix(1.0, 0.55 + 0.9 * breaks, clamp(way * 2.0, 0.0, 1.0));   // it comes in gusts further down
	float fade = smoothstep(0.0, 0.007, way) * (1.0 - smoothstep(0.38, 1.0, way));
	float alpha = clamp(body * fade * mix(1.25, 0.55, way), 0.0, 1.0);
	if (alpha < 0.004) {
		discard;
	}
	ALBEDO = _Color * (0.82 + 0.36 * finer) * CloudShade(v_world_pos.xz, t);
	ALPHA = alpha;
	ROUGHNESS = 1.0;
	// lit as a level surface: sun and sky from above
	NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
	float dist = distance(v_world_pos, CAMERA_POSITION_WORLD);
	float hfog = HeightFog(v_world_pos, CAMERA_POSITION_WORLD);
	FOG = vec4(_DSSceneFog, clamp(1.0 - exp(-dist * _DSFogDensity * hfog), 0.0, 1.0));
}
