shader_type spatial;
render_mode blend_premul_alpha, depth_test_disabled, depth_draw_never, cull_disabled, unshaded;

uniform sampler2D DEPTH_TEXTURE : hint_depth_texture, filter_nearest;

uniform vec4 _LakeVolume = vec4(0.0, -9999.0, 0.0, 0.0); // xz: center, y: surface Y, w: shore turn
uniform vec4 _LakeRadii = vec4(1.0, 1.0, 0.0, 0.0);      // xy: 1/rx, 1/rz
uniform vec4 _DSSunDir = vec4(0.40, 0.70, -0.50, 1.0);
uniform vec4 _DSSunColor = vec4(1.0, 0.94, 0.80, 1.0);
uniform vec4 _DSParams = vec4(0.0, 0.0, 0.0, 1.0);
uniform float _DSNight = 0.0;

float LakeRadius(vec2 offset, float turn) {
	float angle = atan(offset.y, offset.x + 1e-8) + turn;
	float edge = 1.0 + 0.132 * sin(3.0 * angle + 0.7) + 0.065 * cos(2.0 * angle + 0.2) + 0.038 * cos(5.0 * angle - 0.45);
	return length(offset) / edge;
}

float SunShaft(vec3 position, float time_s) {
	float depth = max(0.0, _LakeVolume.y - position.y);
	vec2 uv = position.xz + depth * _DSSunDir.xz / max(0.32, _DSSunDir.y + 0.28);
	float phase = sin(uv.y * 0.77 + time_s * 0.56) * 1.22 + sin(uv.x * 0.24 - uv.y * 0.45) * 0.81;
	float fan = 0.50 + 0.28 * sin(dot(uv, vec2(1.39, 0.82)) + phase) +
		0.22 * sin(dot(uv, vec2(-0.48, 2.09)) - phase * 0.6 - time_s * 0.67);
	return pow(clamp(fan, 0.0, 1.0), 5.0) * exp(-depth * 0.32);
}

void vertex() {
	POSITION = vec4(VERTEX.xy, 0.5, 1.0);
}

void fragment() {
	vec3 eye = CAMERA_POSITION_WORLD;
	float depth = _LakeVolume.y - eye.y;
	if (depth < 0.007) {
		discard;
	}
	vec2 offset = (eye.xz - _LakeVolume.xz) * _LakeRadii.xy;
	float radius = LakeRadius(offset, _LakeVolume.w);
	if (radius > 1.003) {
		discard;
	}

	float raw_d = texture(DEPTH_TEXTURE, SCREEN_UV).x;
	vec3 ray;
	float travel;
	if (raw_d <= 0.00001) {
		vec4 far_vp = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, 0.5, 1.0);
		far_vp.xyz /= far_vp.w;
		vec3 dir_ws = (INV_VIEW_MATRIX * vec4(normalize(far_vp.xyz), 0.0)).xyz;
		ray = normalize(dir_ws);
		travel = 45.0;
	} else {
		vec4 vp = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw_d, 1.0);
		vp.xyz /= vp.w;
		vec3 world = (INV_VIEW_MATRIX * vec4(vp.xyz, 1.0)).xyz;
		vec3 delta = world - eye;
		float len = length(delta);
		ray = delta / max(len, 1e-5);
		travel = min(len, 45.0);
	}

	float exitTravel = ray.y > 0.005 ? depth / ray.y : 45.0;
	travel = min(travel, exitTravel);

	float onset = smoothstep(0.007, 0.13, depth);
	float turbidity = 0.047 + depth * 0.009;
	float opacity = (1.0 - exp(-travel * turbidity)) * onset;
	// Clearer Snell's window cone when looking steeply up through the water surface
	float snellClear = smoothstep(0.66, 0.84, ray.y);
	opacity *= mix(1.0, 0.42, snellClear);

	vec3 haze = mix(vec3(0.038, 0.139, 0.129), vec3(0.017, 0.066, 0.090), clamp(depth * 0.17, 0.0, 1.0));
	haze *= mix(1.0, 0.20, _DSNight);

	float time_s = TIME;
	float scatterDistance = min(travel, 16.0);
	float shafts = SunShaft(eye + ray * (scatterDistance * 0.23), time_s) * 0.52
		+ SunShaft(eye + ray * (scatterDistance * 0.54), time_s) * 0.32
		+ SunShaft(eye + ray * (scatterDistance * 0.85), time_s) * 0.16;
	float viewLight = clamp(dot(ray, normalize(vec3(_DSSunDir.x, _DSSunDir.y + 0.35, _DSSunDir.z))), 0.0, 1.0);
	float glow = shafts * (0.23 + viewLight * viewLight * 0.77) * _DSSunDir.w * _DSParams.w * onset *
		(1.0 - exp(-scatterDistance * 0.28)) * 0.28;

	ALBEDO = haze * opacity + glow * _DSSunColor.rgb * vec3(0.33, 0.90, 0.79);
	ALPHA = clamp(opacity, 0.0, 1.0);
}
