shader_type spatial;
render_mode unshaded, cull_back;

// Plant path of Unity's PryingEyes/LakeLife: UV.x is the height along the stem (how much it sways),
// vertex colour is the leaf colour.

uniform float _WaterLevel = 0.0;
uniform float _DSNight = 0.0;
uniform vec4 _DSSunDir = vec4(0.40, 0.70, -0.50, 1.0);
uniform vec4 _DSSunColor = vec4(1.0, 0.94, 0.80, 1.0);

varying vec3 v_world;

vec2 cell_site(vec2 lattice) {
	return fract(sin(vec2(dot(lattice, vec2(127.1, 311.7)), dot(lattice, vec2(269.5, 183.3)))) * 43758.5453);
}

float caustics(vec2 bed, float time, float depth) {
	vec2 p = bed * 1.46 + vec2(sin(bed.y * 1.45 + time * 0.82), sin(bed.x * 1.63 - time * 0.72)) * 0.25;
	vec2 cell = floor(p);
	vec2 within = fract(p);
	float nearest = 9.0;
	float second = 9.0;
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 neighbour = vec2(float(x), float(y));
			vec2 site = cell_site(cell + neighbour);
			vec2 delta = neighbour + 0.5 + 0.37 * sin(site * 6.2831853 + time * 0.78) - within;
			float distance2 = dot(delta, delta);
			second = min(second, max(nearest, distance2));
			nearest = min(nearest, distance2);
		}
	}
	float width = 0.052 + clamp(max(length(dFdx(p)), length(dFdy(p))), 0.0, 1.0) * 0.23;
	float ridge = 1.0 - smoothstep(0.009, width, sqrt(second) - sqrt(nearest));
	float focus = 0.72 + 0.28 * sin(dot(bed, vec2(2.14, -1.23)) + sin(bed.y * 1.78 + time * 0.66) - time);
	return ridge * ridge * focus * exp(-depth * 0.19);
}

void vertex() {
	vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float weight = UV.x * UV.x;
	VERTEX.x += sin(world.z * 0.58 + world.x * 0.19 + TIME * 1.25) * weight * 0.26;
	VERTEX.z += sin(world.x * 0.47 - world.z * 0.28 + TIME * 0.88) * weight * 0.17;
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// The leaves are two-sided and thin: take the face normal, turned towards the eye.
	vec3 n = normalize(cross(dFdx(v_world), dFdy(v_world)));
	vec3 to_eye = normalize(CAMERA_POSITION_WORLD - v_world);
	if (dot(n, to_eye) < 0.0) {
		n = -n;
	}
	float depth = max(0.0, _WaterLevel - v_world.y);
	float c = caustics(v_world.xz + _DSSunDir.xz * depth * 0.55, TIME, depth);
	float ndl = clamp(dot(n, _DSSunDir.xyz), 0.0, 1.0);
	float light = mix(0.87, 0.23, _DSNight) * (0.49 + ndl * 0.65 + c * _DSSunDir.w * 0.61);
	float sheen = pow(clamp(dot(n, normalize(to_eye + _DSSunDir.xyz)), 0.0, 1.0), 19.0);
	ALBEDO = COLOR.rgb * light + sheen * _DSSunColor.rgb * 0.028 * _DSSunDir.w;
}
