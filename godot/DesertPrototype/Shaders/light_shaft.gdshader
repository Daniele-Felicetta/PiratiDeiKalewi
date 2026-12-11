shader_type spatial;
// A shaft of light in the night air (the beams of a lighthouse): light added to what is behind, strongest where one looks
// through the middle of the cone and gone to nothing at its sides and far from the lamp. UV.x: 0 at the lamp, 1 at the end.
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, fog_disabled;

uniform vec4 _Color : source_color = vec4(1.0, 0.86, 0.55, 1.0);
uniform float _Strength = 0.2;

void fragment() {
	float across = abs(dot(NORMAL, VIEW));
	ALBEDO = _Color.rgb;
	ALPHA = _Strength * pow(1.0 - UV.x, 2.0) * pow(across, 2.5);
}
