shader_type spatial;
render_mode blend_add, depth_draw_never, cull_back, unshaded;

uniform vec4 seal_color : source_color = vec4(1.0, 0.42, 0.08, 1.0);
uniform float intensity = 0.75;

varying vec3 v_local;

void vertex() {
	v_local = VERTEX;
}

void fragment() {
	float climb = smoothstep(0.18, -0.14, v_local.y);
	float pulse = 0.65 + 0.35 * sin(TIME * 5.2 + v_local.z * 14.0 + v_local.x * 9.0);
	float fresnel = pow(1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0), 1.8);
	float a = clamp((climb * 0.55 + fresnel * 0.75) * pulse * intensity, 0.0, 0.95);
	ALBEDO = seal_color.rgb * (1.2 + fresnel * 0.8);
	ALPHA = a;
}
