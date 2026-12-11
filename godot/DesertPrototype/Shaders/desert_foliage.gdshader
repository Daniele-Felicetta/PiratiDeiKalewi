shader_type spatial;
render_mode cull_disabled, depth_draw_opaque, specular_disabled;

// The leaves and fir fronds of the trees (the translation of Unity's PistaFoliage.shader): cards cut out by a texture and lit
// with the normals of the crown instead of their own, glowing when the sun is behind them, swaying by the alpha of the
// vertex colour (rgb: darker inside the crown, a little different from tree to tree).

uniform sampler2D _LeafMap : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform float _Cutoff = 0.43;
uniform float _Sway = 0.10;
uniform float _Trans = 0.62;
uniform float _Fill = 0.14;
uniform float _Frost = 0.0;

uniform float _DSNight = 0.0;
uniform vec4 _DSCloudShadow = vec4(0.0, 0.0, 0.30, 0.27);
uniform vec3 _DSSceneFog = vec3(0.45, 0.40, 0.31);
uniform float _DSFogDensity = 0.0016;

varying vec3 v_world_pos;
varying vec3 v_world_nrm;
varying vec3 v_crown;

float H21(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float VNoise2(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(H21(i), H21(i + vec2(1.0, 0.0)), f.x), mix(H21(i + vec2(0.0, 1.0)), H21(i + vec2(1.0, 1.0)), f.x), f.y);
}

vec3 CloudShade(vec2 p, float t_sec) {
	vec2 q = (p + vec2(0.82, 0.57) * (t_sec * 5.5)) / 430.0 + 9.3;
	float nn = 0.0;
	float a = 0.5;
	for (int k = 0; k < 4; k++) {
		nn += VNoise2(q) * a;
		q = q * 2.03 + 17.1;
		a *= 0.5;
	}
	float centre = 0.69 - _DSCloudShadow.w * 0.62;
	float dens = smoothstep(centre - 0.07, centre + 0.07, nn);
	return 1.0 - (_DSCloudShadow.z * dens) * vec3(1.0, 0.88, 0.62);
}

// the same haze as the other things on the sand
float HeightFog(vec3 P, vec3 cam_pos) {
	const float k = 0.015;
	float hc = max(cam_pos.y + 2.4, 0.0);
	float hp = max(P.y + 2.4, 0.0);
	float a = exp(-k * hc);
	float b = exp(-k * hp);
	float dh = k * (hp - hc);
	return max(abs(dh) < 0.002 ? a : (a - b) / dh, 0.45);
}

void vertex() {
	vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	// a slow sway and a faster flutter, out of step from place to place
	float ph = world.x * 0.31 + world.z * 0.23;
	vec3 d = vec3(sin(TIME * 1.7 + ph) + 0.5 * sin(TIME * 3.9 + ph * 2.3), 0.15 * sin(TIME * 2.3 + ph), cos(TIME * 1.3 + ph * 1.4) + 0.4 * sin(TIME * 4.3 + ph * 3.1));
	world += d * (_Sway * COLOR.a);
	v_world_pos = world;
	v_world_nrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_crown = (VIEW_MATRIX * vec4(v_world_nrm, 0.0)).xyz;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(world, 1.0)).xyz;
}

void fragment() {
	vec4 leaf = texture(_LeafMap, UV);
	ALPHA = leaf.a;
	ALPHA_SCISSOR_THRESHOLD = _Cutoff;
	vec3 albedo = leaf.rgb * COLOR.rgb;
	if (_Frost > 0.001) {
		float cap = smoothstep(0.03, 0.62, normalize(v_world_nrm).y + (VNoise2(v_world_pos.xz * 1.55 + v_world_pos.y * 0.28) - 0.5) * 0.58);
		albedo = mix(albedo, vec3(0.65, 0.74, 0.78) * (0.64 + leaf.g * 0.36), cap * _Frost);
	}
	vec3 shade = CloudShade(v_world_pos.xz, TIME);
	ALBEDO = albedo * shade;
	// the underside of a crown never sees the sun and the ambient light is low: a little of its own colour, so that its
	// shade is green and not black (by day: a tree does not glow at night)
	EMISSION = albedo * shade * (_Fill * (1.0 - 0.85 * _DSNight));
	ROUGHNESS = 0.9;
	NORMAL = normalize(v_crown);   // of the crown, whichever side of the card is seen
	float dist = distance(v_world_pos, CAMERA_POSITION_WORLD);
	FOG = vec4(_DSSceneFog, clamp(1.0 - exp(-dist * _DSFogDensity * HeightFog(v_world_pos, CAMERA_POSITION_WORLD)), 0.0, 1.0));
}

void light() {
	float lit = clamp(dot(NORMAL, LIGHT), 0.0, 1.0);
	// the sun through the leaf, strongest when it stands behind the card seen from the eye
	if (LIGHT_IS_DIRECTIONAL) {
		lit += pow(clamp(-dot(VIEW, LIGHT), 0.0, 1.0), 3.0) * _Trans;
	}
	DIFFUSE_LIGHT += lit * ATTENUATION * LIGHT_COLOR / PI;
}
