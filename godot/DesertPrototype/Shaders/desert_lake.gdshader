shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded, fog_disabled;

uniform sampler2D SCREEN_TEXTURE : hint_screen_texture, filter_linear_mipmap;
uniform sampler2D DEPTH_TEXTURE : hint_depth_texture, filter_nearest;

uniform vec4 _DSHorizon = vec4(0.76, 0.73, 0.64, 1.0);
uniform vec4 _DSZenith = vec4(0.13, 0.34, 0.84, 1.0);
uniform vec4 _DSFog = vec4(0.70, 0.67, 0.59, 1.0);
uniform vec4 _DSSunDir = vec4(0.40, 0.70, -0.50, 1.0);
uniform vec4 _DSSunColor = vec4(1.0, 0.94, 0.80, 1.0);
uniform vec4 _DSMoonDir = vec4(-0.40, -0.70, 0.50, 0.0);
uniform vec4 _DSParams = vec4(0.0, 0.0, 0.0, 1.0);
uniform vec4 _DSCloud = vec4(0.95, 0.93, 0.90, 0.27);
uniform float _DSNight = 0.0;
uniform float _DSWind = 0.2;
uniform float _DesertLakeRefraction = 1.0;
uniform float _UseLocalRadius = 0.0;

uniform vec4 _Swimmers[4];
uniform int _SwimmerCount = 0;
uniform vec4 _Impacts[12];                       // x, z, born (_Now), strength
uniform int _ImpactCount = 0;
uniform float _Now = 0.0;

varying vec3 v_world_pos;
varying float v_radius;
varying float v_eye_depth;
varying vec3 v_local_nrm;

vec2 LakeCellSite(vec2 lattice) {
	return fract(sin(vec2(dot(lattice, vec2(127.1, 311.7)), dot(lattice, vec2(269.5, 183.3)))) * 43758.5453);
}

float LakeNoise(vec2 uv) {
	vec2 cell = floor(uv);
	vec2 local = fract(uv);
	local = local * local * (3.0 - 2.0 * local);
	float lo = mix(LakeCellSite(cell).x, LakeCellSite(cell + vec2(1.0, 0.0)).x, local.x);
	float hi = mix(LakeCellSite(cell + vec2(0.0, 1.0)).x, LakeCellSite(cell + vec2(1.0, 1.0)).x, local.x);
	return mix(lo, hi, local.y);
}

float SceneEyeDepth(vec2 uv, mat4 inv_proj) {
	float raw_d = texture(DEPTH_TEXTURE, uv).x;
	if (raw_d <= 0.00001) return 1500.0;
	vec4 vp = inv_proj * vec4(uv * 2.0 - 1.0, raw_d, 1.0);
	vp.xyz /= vp.w;
	return -vp.z;
}

vec3 ReflectShore(vec3 surface, vec3 ray, vec3 sky, float distanceToEye, mat4 view_mat, mat4 proj_mat, mat4 inv_proj, mat4 inv_view) {
	if (ray.y < 0.016 || distanceToEye > 45.0) return sky;
	float previousStep = 0.22;
	for (int tap = 0; tap < 8; tap++) {
		float f_tap = float(tap);
		float stride = 0.36 + 0.30 * f_tap * f_tap;
		vec3 rayPosition = surface + ray * stride;
		vec4 clip = proj_mat * (view_mat * vec4(rayPosition, 1.0));
		if (clip.w < 0.04) break;
		vec2 uv = (clip.xy / clip.w) * 0.5 + 0.5;
		if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) break;
		float raw_d = texture(DEPTH_TEXTURE, uv).x;
		if (raw_d > 0.00001) {
			vec4 vp = inv_proj * vec4(uv * 2.0 - 1.0, raw_d, 1.0);
			vp.xyz /= vp.w;
			float scene_depth = -vp.z;
			float behind = clip.w - scene_depth;
			if (behind > 0.0) {
				vec3 hit = (inv_view * vec4(vp.xyz, 1.0)).xyz;
				float margin = min(min(uv.x, uv.y), min(1.0 - uv.x, 1.0 - uv.y));
				float confidence = smoothstep(0.015, 0.095, margin) *
					smoothstep(0.02, 0.22, hit.y - surface.y) *
					(1.0 - smoothstep(0.1, stride - previousStep + 0.5, behind)) *
					(1.0 - smoothstep(29.0, 45.0, distanceToEye));
				vec3 reflectionColor = textureLod(SCREEN_TEXTURE, clamp(uv, vec2(0.002), vec2(0.998)), 0.0).rgb;
				return mix(sky, reflectionColor * 0.78, confidence * 0.9);
			}
		}
		previousStep = stride;
	}
	return sky;
}

vec3 ReflectedSky(vec3 reflected, float t_sec) {
	float height = clamp(reflected.y, 0.0, 1.0);
	vec3 sky = mix(_DSHorizon.rgb * vec3(0.41, 0.56, 0.67), _DSZenith.rgb * 0.84, 1.0 - exp(-height * 2.2));
	vec2 drift = vec2(t_sec * 0.004, t_sec * 0.0016);
	vec2 p = reflected.xz / (height + 0.19) + drift;
	float cloud = LakeNoise(p * 0.41) * 0.65 + LakeNoise(p * 1.63 + 3.2) * 0.35;
	float cloudCut = 0.71 - _DSCloud.a * 0.63;
	float cover = smoothstep(cloudCut - 0.09, cloudCut + 0.14, cloud) * smoothstep(0.0, 0.15, height);
	vec3 cloudColor = mix(_DSZenith.rgb, _DSCloud.rgb * 0.83, 0.78 + 0.22 * cloud);
	return mix(sky, cloudColor, cover * 0.84);
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_local_nrm = NORMAL;
	v_radius = _UseLocalRadius > 0.5 ? length(VERTEX.xz) : UV.x;
	vec4 view_pos = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	v_eye_depth = -view_pos.z;
}

void fragment() {
	if (_UseLocalRadius > 0.5 && v_local_nrm.y < 0.2) {
		discard;
	}

	vec2 p = v_world_pos.xz;
	float t = TIME;
	float t_sky = _DSParams.y > 0.001 ? _DSParams.y : TIME;
	vec3 view = normalize(CAMERA_POSITION_WORLD - v_world_pos);
	vec2 warp = vec2(sin(p.x * 0.73 + p.y * 0.45 - t * 0.37), cos(p.x * 0.38 - p.y * 0.69 + t * 0.43));
	warp += vec2(sin(p.y * 0.32 - t * 0.71), cos(p.x * 0.41 + t * 0.61)) * 0.69;
	float detail = 1.0 - clamp(max(length(dFdx(p)), length(dFdy(p))) * 3.1, 0.0, 1.0);

	vec2 slope = vec2(0.58, 0.83) * cos(dot(p + warp * 0.86, vec2(1.72, 2.44)) - t * 1.6) * 0.65;
	slope += vec2(0.91, -0.41) * cos(dot(p + warp * 0.31, vec2(4.1, -1.9)) + t * 2.4) * 0.58;
	slope += vec2(-0.43, 0.90) * cos(dot(p, vec2(-4.7, 9.8)) - t * 3.2) * (0.48 * detail);
	slope += vec2(0.96, 0.29) * cos(dot(p + warp * 0.09, vec2(17.0, 5.1)) + t * 5.6) * (0.26 * detail * detail);
	slope += vec2(-0.48, 0.88) * cos(dot(p + warp * 0.05, vec2(-13.6, 24.8)) - t * 6.1) * (0.20 * detail * detail);

	// the water a body or a hand disturbs. Soft and broken up on purpose: with the numbers of the original shader the
	// swimmer sat in the middle of a white bull's-eye
	float wake = 0.0;
	float chop = LakeNoise(p * 3.1 + vec2(t * 0.35, -t * 0.27));
	int swimmer_n = clamp(_SwimmerCount, 0, 4);
	for (int k = 0; k < swimmer_n; k++) {
		vec4 swimmer = _Swimmers[k];
		float strength = length(swimmer.zw);
		vec2 direction = swimmer.zw / max(0.01, strength);
		vec2 delta = p - swimmer.xy;
		float behind = -dot(delta, direction);
		float lateral = abs(dot(delta, vec2(direction.y, -direction.x)));
		float v = lateral - 0.28 - 0.39 * behind + (chop - 0.5) * 0.18;
		float trail = smoothstep(-0.1, 0.48, behind) * (1.0 - smoothstep(0.6, 3.2, behind)) * exp(-v * v * 14.0);
		float radius = length(delta);
		float ripple = sin((radius + (chop - 0.5) * 0.24) * 15.0 - t * 6.0);
		float ring = smoothstep(0.18, 0.45, radius) * (1.0 - smoothstep(0.55, 1.35, radius));
		slope += delta / max(0.1, radius) * ripple * ring * 0.4;
		wake += trail * strength * (0.05 + 0.17 * pow(clamp(sin(v * 17.0 + t * 6.0), 0.0, 1.0), 3.0)) * smoothstep(0.2, 0.8, chop);
		wake += ring * pow(clamp(ripple, 0.0, 1.0), 5.0) * (0.02 + 0.05 * strength) * chop;
	}

	int impact_n = clamp(_ImpactCount, 0, 12);
	for (int ri = 0; ri < impact_n; ri++) {
		vec4 impact = _Impacts[ri];
		float age = _Now - impact.z;
		if (age > 1.65 || age < 0.0) continue;
		vec2 delta = p - impact.xy;
		float r = length(delta);
		float front = r - (0.035 + age * (1.26 + impact.w * 0.42));
		float ripple = sin(front * (24.0 - age * 7.0));
		float envelope = exp(-abs(front + 0.075) * (8.0 - age * 2.4)) * (1.0 - smoothstep(0.18, 1.65, age)) * impact.w;
		slope += delta / max(0.08, r) * ripple * envelope * 0.6;
		wake += envelope * (pow(clamp(ripple, 0.0, 1.0), 3.0) * 0.24 + 0.05) * (0.4 + chop);
	}

	vec3 normal = normalize(vec3(slope.x * (0.046 + 0.047 * _DSWind), 1.0, slope.y * (0.046 + 0.047 * _DSWind)));
	vec3 macroNormal = normalize(vec3(normal.x * 0.48, 1.0, normal.z * 0.48));
	vec3 reflected = reflect(-view, macroNormal);
	vec3 spark = reflect(-view, normal);
	vec3 sky = ReflectedSky(reflected, t_sky);
	float fresnel = 0.0204 + 0.89 * pow(1.0 - clamp(abs(dot(view, macroNormal)), 0.0, 1.0), 5.0);
	float metres = max(0.0, 3.5 * (1.0 - v_radius * v_radius) + 4.7 * (1.0 - smoothstep(0.13, 0.80, v_radius)));
	float distanceToEye = distance(v_world_pos, CAMERA_POSITION_WORLD);

	if (CAMERA_POSITION_WORLD.y < v_world_pos.y - 0.024) {
		float snellWindow = smoothstep(0.62, 0.76, abs(dot(view, normal)));
		vec3 mirror = vec3(0.034, 0.14, 0.117);
		if (_DesertLakeRefraction > 0.5 && snellWindow < 0.98) {
			vec4 clip = PROJECTION_MATRIX * (VIEW_MATRIX * vec4(v_world_pos + spark * min(0.55 + metres * 0.63, 5.0), 1.0));
			vec2 uv = (clip.xy / max(0.001, clip.w)) * 0.5 + 0.5;
			if (clip.w > 0.04 && all(greaterThan(uv, vec2(0.01))) && all(lessThan(uv, vec2(0.99)))) {
				float surfaceDepth = SceneEyeDepth(uv, INV_PROJECTION_MATRIX) - v_eye_depth;
				float reflectedBed = smoothstep(-1.5, 0.32, surfaceDepth) * (1.0 - smoothstep(4.0, 12.0, surfaceDepth));
				mirror = mix(mirror, textureLod(SCREEN_TEXTURE, uv, 0.0).rgb * vec3(0.30, 0.52, 0.48), reflectedBed * 0.64);
			}
		}
		vec3 overhead = mix(mirror, sky * 0.66, snellWindow);
		float flecks = pow(clamp(dot(spark, -_DSSunDir.xyz), 0.0, 1.0), 26.0) * _DSSunDir.w;
		overhead += flecks * vec3(0.26, 0.32, 0.26);
		ALBEDO = overhead;
		ALPHA = mix(0.87, 0.10, snellWindow);
	} else {
		float pathLength = metres * mix(1.5, 0.75, clamp(abs(view.y), 0.0, 1.0));
		vec3 water = mix(vec3(0.063, 0.262, 0.198), vec3(0.017, 0.093, 0.111), smoothstep(0.0, 4.7, metres));
		water *= mix(1.0, 0.16, _DSNight);
		vec3 transmitted = water;
		float shore = 1.0 - smoothstep(0.0, 0.32, metres);

		if (_DesertLakeRefraction > 0.5) {
			vec2 uv = SCREEN_UV;
			float depth = SceneEyeDepth(uv, INV_PROJECTION_MATRIX) - v_eye_depth;
			pathLength = clamp(depth * distanceToEye / max(0.1, v_eye_depth), 0.0, 9.5);
			vec2 normalVS = (VIEW_MATRIX * vec4(normal - vec3(0.0, 1.0, 0.0), 0.0)).xy;
			vec2 bend = vec2(normalVS.x, -normalVS.y) * (0.076 * clamp(pathLength, 0.0, 1.0) / (0.85 + sqrt(distanceToEye)));
			vec2 refractedUV = clamp(uv + bend, vec2(0.002), vec2(0.998));
			float refractedDepth = SceneEyeDepth(refractedUV, INV_PROJECTION_MATRIX) - v_eye_depth;
			vec3 background = textureLod(SCREEN_TEXTURE, refractedDepth < 0.045 ? uv : refractedUV, 0.0).rgb;
			vec3 transmission = exp(-vec3(0.74, 0.41, 0.30) * pathLength);
			transmitted = background * transmission + water * (1.0 - transmission);
			shore *= 0.32 + 0.68 * (1.0 - smoothstep(0.03, 0.65, pathLength));
			if (fresnel > 0.115) sky = ReflectShore(v_world_pos, reflected, sky, distanceToEye, VIEW_MATRIX, PROJECTION_MATRIX, INV_PROJECTION_MATRIX, INV_VIEW_MATRIX);
		}

		vec3 color = mix(transmitted, sky, fresnel);
		float glint = pow(clamp(dot(spark, _DSSunDir.xyz), 0.0, 1.0), 220.0) * _DSSunDir.w;
		color += glint * _DSSunColor.rgb * (2.0 * _DSParams.w);
		color += pow(clamp(dot(spark, _DSMoonDir.xyz), 0.0, 1.0), 170.0) * _DSMoonDir.w * vec3(0.09, 0.15, 0.23);

		float shoreWave = 0.56 + 0.25 * sin(dot(p + warp * 0.44, vec2(2.2, 1.4)) - t * 1.3)
			+ 0.19 * sin(dot(p + warp * 0.38, vec2(-4.2, 5.4)) + t * 2.1);
		float lapping = 1.0 - smoothstep(0.025, 0.19, abs(metres - 0.10 - shoreWave * 0.18));
		float brokenEdge = lapping * smoothstep(0.43, 0.83, shoreWave + slope.x * 0.078);
		vec3 whiteWater = mix(vec3(0.64, 0.80, 0.77), vec3(0.032, 0.080, 0.10), _DSNight);
		color = mix(color, whiteWater, clamp(wake * 0.76 + brokenEdge * (0.16 + shore * 0.33), 0.0, 1.0));

		float edge = 1.0 - smoothstep(0.988, 1.038, v_radius);
		float fog = 1.0 - exp(-distanceToEye * 0.0022);
		float alpha = _DesertLakeRefraction > 0.5 ? 0.97 : clamp(0.21 + pathLength * 0.23 + fresnel + wake * 0.24, 0.0, 1.0);
		ALBEDO = mix(color, _DSFog.rgb, fog);
		ALPHA = clamp(edge * alpha, 0.0, 1.0);
	}
}
