shader_type spatial;
// The ropes of the flying islands (Unity's IslandRope.shader). A line as thin as a rope seen against the sky is never lit
// like a stone: lit, it came out black. So it has a colour of its own, darker at night, twisted strands up close (7 cm to
// a turn, darker at the edges) that fade out when they are finer than a pixel, and the low haze of the desert.
// Drawn on one-metre cylinders stretched along the rope: the strands are counted in metres of the world.
render_mode unshaded;

uniform vec4 _Color : source_color = vec4(0.50, 0.39, 0.25, 1.0);
uniform float _DSNight = 0.0;
uniform vec3 _DSSceneFog = vec3(0.45, 0.40, 0.31);
uniform float _DSFogDensity = 0.0016;

varying float v_along;
varying float v_turn;
varying vec3 v_world;

void vertex() {
	vec3 axis = normalize(MODEL_MATRIX[1].xyz);
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_along = dot(v_world, axis);
	v_turn = atan(VERTEX.z, VERTEX.x) / TAU;
}

void fragment() {
	float phase = v_along * 14.0 + v_turn * 3.0;
	float aa = clamp(1.0 - fwidth(v_along * 14.0) * 1.6, 0.0, 1.0);
	float strand = smoothstep(0.0, 1.0, abs(fract(phase) - 0.5) * 2.0);
	float side = sqrt(max(0.0, 1.0 - pow(abs(dot(NORMAL, VIEW)), 2.0)));
	float round_look = 1.0 - 0.38 * pow(side, 2.5);
	vec3 c = _Color.rgb * (1.0 - 0.62 * clamp(_DSNight, 0.0, 1.0));
	ALBEDO = c * mix(1.0, mix(0.66, 1.08, strand) * round_look, aa);

	const float k = 0.015;
	float hc = max(CAMERA_POSITION_WORLD.y + 2.4, 0.0);
	float hp = max(v_world.y + 2.4, 0.0);
	float a = exp(-k * hc);
	float b = exp(-k * hp);
	float dh = k * (hp - hc);
	float low = max(abs(dh) < 0.002 ? a : (a - b) / dh, 0.45);
	float dist = distance(CAMERA_POSITION_WORLD, v_world);
	FOG = vec4(_DSSceneFog, clamp(1.0 - exp(-dist * _DSFogDensity * low), 0.0, 1.0));
}
