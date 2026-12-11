shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// The deck of the flying island: the translation of Unity's IslandGround.shader. What it is made of at each point comes from
// the map the rules paint from the world's seed (DesertIslandScenery.Map: r old paving, g earth trodden hard, b bare rock,
// a dry grass; what is none of them is dry earth with gravel), drawn with the flagstones of the churchyard, the gravel and
// grass of the desert's ground atlas, and noise. Positions are those of the object (the island frame in x and z), so that
// everything stays put while the island moves.
//
// Textures: Unity reads a picture from its bottom row, Godot from its top row, so a photograph read at Unity's (u, v) is
// read here at (u, -v) (and its derivatives turned the same way). _Zone is raw data and needs no turn.

uniform sampler2D _Zone : hint_default_black, filter_linear_mipmap, repeat_disable;
uniform vec4 _ZoneRect = vec4(-36.0, -36.0, 0.00833, 0.00704);
uniform sampler2D _SlabBase : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D _SlabNormal : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D _SlabMask : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float _SlabTile = 4.8;
uniform float _Slabs = 0.0;                     // 1 when the flagstone textures are there
uniform sampler2D _BiomeGround : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D _SandGrain : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 _Runway = vec4(72.0, 3.6, 92.0, 0.0);
uniform float _FogFloor : hint_range(0.0, 1.0) = 0.45;
uniform float _FogMul : hint_range(0.0, 1.0) = 0.4;

uniform vec4 _DSCloudShadow = vec4(0.0, 0.0, 0.30, 0.27);
uniform vec4 _DSFog = vec4(0.70, 0.67, 0.59, 1.0);
// the fog on surfaces, linear (the environment's); _DSFog is the sky's haze
uniform vec3 _DSSceneFog = vec3(0.45, 0.40, 0.31);
uniform float _DSFogDensity = 0.0016;
uniform vec4 _DSParams = vec4(0.0, 0.0, 0.0, 1.0);

varying vec3 v_world_pos;
varying vec3 v_world_nrm;
varying vec2 v_plan;

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_world_nrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_plan = VERTEX.xz;
}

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

float Fbm3(vec2 p) {
	float s = 0.0;
	float a = 0.5;
	for (int k = 0; k < 3; k++) {
		s += VNoise(p) * a;
		p = p * 2.03 + 17.1;
		a *= 0.5;
	}
	return s * 1.143;
}

// distances to the nearest and second nearest point of a jittered grid, and a number for the nearest cell: where the two
// are equal are the joints of broken rock
vec3 Plates(vec2 p) {
	vec2 n = floor(p);
	vec2 f = p - n;
	float f1 = 8.0;
	float f2 = 8.0;
	float id = 0.0;
	for (int j = -1; j <= 1; j++) {
		for (int i = -1; i <= 1; i++) {
			vec2 g = vec2(float(i), float(j));
			vec2 c = n + g;
			vec2 r = g + 0.1 + 0.8 * vec2(H21(c + 0.37), H21(c + 19.7)) - f;
			float d = dot(r, r);
			if (d < f1) {
				f2 = f1;
				f1 = d;
				id = H21(c + 41.3);
			} else if (d < f2) {
				f2 = d;
			}
		}
	}
	return vec3(sqrt(f1), sqrt(f2), id);
}

// a quadrant of the atlas (given with Unity's numbers), repeated mirrored so that it stays continuous
vec3 AtlasTile(vec2 uv, vec2 dx, vec2 dy, vec2 quadrant) {
	vec2 tile = fract(uv * 0.5) * 2.0;
	vec2 direction = 1.0 - step(vec2(1.0), tile) * 2.0;
	vec2 within = 1.0 - abs(tile - 1.0);
	vec2 at = quadrant + 0.016 + within * 0.468;
	vec2 ax = dx * direction * 0.468;
	vec2 ay = dy * direction * 0.468;
	return textureGrad(_BiomeGround, vec2(at.x, 1.0 - at.y), vec2(ax.x, -ax.y), vec2(ay.x, -ay.y)).rgb;
}

vec2 Turn(vec2 p) {
	return vec2(0.78 * p.x - 0.625 * p.y, 0.625 * p.x + 0.78 * p.y);
}

// two scales of it, one turned, so that the repetition does not show
vec3 Atlas(vec2 p, vec2 dx, vec2 dy, vec2 quadrant, float repeats) {
	vec3 fine = AtlasTile(p * repeats, dx * repeats, dy * repeats, quadrant);
	vec3 coarse = AtlasTile(Turn(p) * (repeats * 0.61) + 8.337, Turn(dx) * (repeats * 0.61), Turn(dy) * (repeats * 0.61), quadrant);
	return mix(fine, coarse, smoothstep(0.3, 0.7, VNoise(p * 0.37 + 9.6)));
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
	vec3 P = v_world_pos;
	vec2 p = v_plan;
	vec3 N = normalize(v_world_nrm);
	float dist = distance(P, CAMERA_POSITION_WORLD);
	vec2 dx = dFdx(p);
	vec2 dy = dFdy(p);
	float nearK = clamp(1.0 - dist / 28.0, 0.0, 1.0);

	// the map, read a little off its place: its borders then bend and chip
	vec2 bend = (vec2(VNoise(p * 0.83 + 3.1), VNoise(p * 0.83 + 17.9)) - 0.5) * 0.9 + (vec2(VNoise(p * 2.6 + 5.7), VNoise(p * 2.6 + 29.3)) - 0.5) * 0.34;
	vec4 zone = texture(_Zone, (p + bend - _ZoneRect.xy) * _ZoneRect.zw);

	float macro = Fbm3(p * 0.063 + 4.1);
	float middle = Fbm3(p * 0.39 + 9.3);
	float grain = textureGrad(_SandGrain, p * 0.71, dx * 0.71, dy * 0.71).r - 0.5;
	float relief = 0.0;

	// dry earth: two browns by great patches, sand that the wind has blown up here, and the gravel of the desert's atlas
	vec3 earth = mix(vec3(0.150, 0.100, 0.058), vec3(0.285, 0.200, 0.118), smoothstep(0.30, 0.70, macro)) * (0.80 + 0.40 * middle);
	float drift = smoothstep(0.52, 0.74, Fbm3(p * vec2(0.11, 0.17) + 31.0));
	vec3 blown = vec3(0.43, 0.31, 0.175) * (0.90 + 0.20 * middle);
	vec3 gravel = Atlas(p, dx, dy, vec2(0.5, 0.0), 0.62);
	float gLum = dot(gravel, vec3(0.23, 0.66, 0.11));
	float stony = smoothstep(0.32, 0.68, VNoise(p * 0.23 + 11.0));
	vec3 ground = mix(earth * (0.45 + gLum * 8.5), gravel * vec3(3.3, 2.55, 1.8), stony * 0.55);
	ground = mix(ground, blown * (0.85 + gLum * 2.2), drift * 0.75);
	relief += gLum * 0.075 * (1.0 - drift * 0.7);

	// bare rock: shades of the island's stone, broken into plates that lie each a little its own way, with narrow joints
	float rockK = smoothstep(0.34, 0.66, zone.b + (Fbm3(p * 0.77 + 2.0) - 0.5) * 0.65);
	vec2 plateTilt = vec2(0.0);
	if (rockK > 0.001) {
		float rn = Fbm3(p * 0.21 + 5.0);
		vec3 rock = mix(vec3(0.200, 0.132, 0.086), vec3(0.355, 0.265, 0.180), smoothstep(0.30, 0.70, rn));
		rock = mix(rock, vec3(0.29, 0.17, 0.11), smoothstep(0.55, 0.75, VNoise(p * 0.12 + 77.0)) * 0.75);
		vec2 warp = vec2(VNoise(p * 1.3 + 1.3), VNoise(p * 1.3 + 8.9)) - 0.5;
		vec2 chip = vec2(VNoise(p * 4.3 + 3.7), VNoise(p * 4.3 + 21.1)) - 0.5;
		float pixel = max(length(dx), length(dy));   // metres per pixel: a joint thinner than that fades instead of shimmering
		vec2 grit = (vec2(VNoise(p * 12.7 + 9.2), VNoise(p * 12.7 + 4.4)) - 0.5) * clamp(1.0 - pixel * 14.0, 0.0, 1.0);
		vec3 wide = Plates(p * 0.74 + warp * 0.34 + chip * 0.14 + grit * 0.065);
		float gape = 0.008 + 0.034 * VNoise(p * 1.9 + 71.0) * VNoise(p * 0.7 + 13.0);
		float filled = smoothstep(0.52, 0.70, VNoise(p * 0.45 + 61.0));
		float joint = (1.0 - smoothstep(gape * 0.35, gape + pixel * 0.74, wide.y - wide.x)) * clamp(1.5 - pixel * 5.0, 0.0, 1.0)
			* smoothstep(0.36, 0.62, VNoise(p * 0.58 + 33.0)) * (1.0 - filled);
		float tone = 0.88 + 0.22 * wide.z;
		float crumbs = 0.0;
		if (nearK > 0.001) {
			vec3 fine = Plates(p * 2.3 + warp * 1.4 + chip * 0.55 + grit * 0.17);
			crumbs = (1.0 - smoothstep(0.008, 0.045 + pixel * 2.3, fine.y - fine.x)) * nearK * smoothstep(0.48, 0.74, VNoise(p * 0.9 + 47.0));
			tone *= mix(1.0, 0.93 + 0.14 * fine.z, nearK);
		}
		rock *= tone * (0.86 + 0.28 * VNoise(p * 3.7 + 1.0)) * (1.0 + grain * 0.55);
		rock *= mix(1.0, 0.42 + gLum * 8.6, 0.6);
		rock = mix(rock, blown * 0.66, filled * smoothstep(0.30, 0.75, VNoise(p * 1.6 + 5.0)) * 0.45);
		rock *= (1.0 - 0.50 * joint) * (1.0 - 0.24 * crumbs);
		ground = mix(ground, rock, rockK);
		plateTilt = (vec2(H21(wide.z * vec2(91.7, 37.1)), H21(wide.z * vec2(47.3, 11.9))) - 0.5) * (0.18 * rockK);
		relief = mix(relief, Fbm3(p * 0.9 + 12.0) * 0.08 + VNoise(p * 5.1 + 2.0) * 0.018 + gLum * 0.055 - joint * 0.0025, rockK);
	}

	// dry grass: the turf of the atlas, bleached to straw, thinner at its edges
	float grassK = smoothstep(0.22, 0.72, zone.a + (Fbm3(p * 1.25 + 40.0) - 0.5) * 0.95);
	if (grassK > 0.001) {
		vec3 turf = Atlas(p, dx, dy, vec2(0.5, 0.5), 0.74);
		float tLum = dot(turf, vec3(0.22, 0.72, 0.06));
		vec3 straw = vec3(0.40, 0.31, 0.13) * (0.30 + tLum * 6.2);
		vec3 olive = turf * vec3(1.55, 1.30, 0.95);
		vec3 dry = mix(olive, straw, smoothstep(0.36, 0.62, VNoise(p * 0.29 + 7.0)));
		ground = mix(ground, dry, grassK * 0.9);
		relief = mix(relief, tLum * 0.09, grassK);
	}

	// dead leaves under the trees of the graveyard and the north
	float leaves = smoothstep(0.56, 0.74, Fbm3(p * 0.16 + 63.0)) * clamp((-p.x - 1.0) * 0.5 + (p.y - 68.0) * 0.5, 0.0, 1.0) * (1.0 - rockK);
	if (leaves > 0.001) {
		vec3 litter = Atlas(p, dx, dy, vec2(0.0, 0.5), 0.8);
		ground = mix(ground, litter * vec3(2.1, 1.75, 1.35), leaves * 0.7);
	}

	// earth trodden hard: smoother, paler, with the stones pressed in; the runway has the two ruts of the wheels
	float trodK = smoothstep(0.22, 0.78, zone.g + (VNoise(p * 1.7 + 51.0) - 0.5) * 0.45 + (VNoise(p * 5.3) - 0.5) * 0.18);
	if (trodK > 0.001) {
		vec3 path = mix(vec3(0.262, 0.186, 0.112), vec3(0.356, 0.262, 0.163), smoothstep(0.3, 0.7, Fbm3(p * 0.25 + 19.0))) * (0.74 + gLum * 3.6) * (1.0 + grain * 0.22);
		float side = abs(p.x - _Runway.x);
		float onRunway = step(side, _Runway.y + 0.6) * step(p.y, _Runway.z);
		float across = (side - 1.35 + (VNoise(vec2(p.y * 0.21, 3.0)) - 0.5) * 0.5) / 0.27;
		float rut = exp(-across * across) * onRunway;
		rut *= 0.55 + 0.45 * VNoise(vec2(p.x * 1.1, p.y * 0.14) + 8.0);
		path *= 1.0 - 0.34 * rut;
		path = mix(path, blown, onRunway * smoothstep(0.62, 0.8, VNoise(p * vec2(0.45, 0.07) + 12.0)) * 0.5);
		ground = mix(ground, path, trodK * 0.94);
		relief = mix(relief, gLum * 0.03 - rut * 0.035, trodK);
	}

	// chips of stone lying on the earth, seen from close: each cut by five straight edges
	vec3 Np = N;
	Np.xz += plateTilt;
	float loose = nearK * (1.0 - trodK * 0.6) * (1.0 - rockK * 0.8);
	if (loose > 0.01) {
		vec2 g = p * 5.2;
		vec2 gi = floor(g);
		vec2 gf = g - gi;
		if (H21(gi + 5.3) > 0.80) {
			vec2 d = gf - (vec2(H21(gi + 1.7), H21(gi + 9.1)) * 0.36 + 0.32);
			float rad = mix(0.07, 0.17, H21(gi + 3.9));
			float turn = H21(gi + 11.3) * 6.283;
			float reach = -1.0;
			vec2 way_out = vec2(0.0);
			for (int k = 0; k < 5; k++) {
				float a = turn + float(k) * 1.2566 + (H21(gi + 13.1 + float(k) * 2.7) - 0.5) * 0.7;
				vec2 way = vec2(cos(a), sin(a));
				float v = dot(d, way) * (0.8 + 0.55 * H21(gi + 23.7 + float(k) * 3.1));
				if (v > reach) {
					reach = v;
					way_out = way;
				}
			}
			float body = (1.0 - smoothstep(rad * 0.82, rad * 0.98, reach)) * loose;
			vec3 shard = mix(ground, dot(ground, vec3(0.3, 0.6, 0.1)) * vec3(1.0, 0.98, 0.95), 0.35) * mix(0.62, 1.45, H21(gi + 7.7));
			ground *= 1.0 - 0.28 * loose * (1.0 - body) * (1.0 - smoothstep(rad * 0.98, rad * 1.45, reach));
			ground = mix(ground, shard, body);
			Np.xz += way_out * (smoothstep(rad * 0.4, rad * 0.9, reach) * 0.5 * body);
		}
	}

	// the old flagstones of the churchyard, each patch a little warmer or colder, dirt and cracks over them, sand in the joints
	float pave = smoothstep(0.36, 0.64, zone.r + (VNoise(p * 2.3 + 3.0) - 0.5) * 0.52 + (VNoise(p * 7.9 + 21.0) - 0.5) * 0.2) * _Slabs;
	float smoothness = 0.05;
	float occlusion = 1.0;
	if (pave > 0.001) {
		vec2 suv = vec2(p.x, -p.y) / _SlabTile;
		vec2 sdx = vec2(dx.x, -dx.y) / _SlabTile;
		vec2 sdy = vec2(dy.x, -dy.y) / _SlabTile;
		vec3 slab = textureGrad(_SlabBase, suv, sdx, sdy).rgb;
		vec4 mask = textureGrad(_SlabMask, suv, sdx, sdy);
		vec2 tn_xy = textureGrad(_SlabNormal, suv, sdx, sdy).xy * 2.0 - 1.0;
		vec3 tn = vec3(tn_xy, sqrt(max(0.0, 1.0 - dot(tn_xy, tn_xy))));
		slab *= mix(vec3(0.78, 0.80, 0.86), vec3(1.22, 1.10, 0.94), smoothstep(0.28, 0.72, Fbm3(p * 0.085 + 3.0)));
		slab *= 0.86 + 0.30 * VNoise(p * 0.55 + 15.0);
		float dirt = smoothstep(0.48, 0.74, Fbm3(p * 0.29 + 8.0));
		slab = mix(slab, earth * 0.85, dirt * 0.45);
		float joint = clamp((0.86 - mask.g) * 3.2, 0.0, 1.0);
		slab = mix(slab, blown * 0.62, joint * smoothstep(0.35, 0.65, VNoise(p * 0.9 + 33.0)) * 0.7);
		// here and there a thin jagged crack across the stones, broken off
		float split = smoothstep(0.62, 0.74, VNoise(p * 0.33 + 13.0)) * smoothstep(0.34, 0.60, VNoise(p * 0.8 + 91.0));
		if (split > 0.001) {
			float step1 = max(length(dx), length(dy));
			vec2 sway = vec2(VNoise(p * 1.7 + 2.2), VNoise(p * 1.7 + 13.4)) - 0.5;
			vec2 jag = vec2(VNoise(p * 6.1 + 5.5), VNoise(p * 6.1 + 31.7)) - 0.5;
			vec2 tooth = (vec2(VNoise(p * 15.0 + 1.1), VNoise(p * 15.0 + 7.9)) - 0.5) * clamp(1.0 - step1 * 17.0, 0.0, 1.0);
			vec3 shards = Plates(p * 0.9 + sway * 0.5 + jag * 0.16 + tooth * 0.07);
			split *= (1.0 - smoothstep(0.004, 0.012 + step1 * 0.8, shards.y - shards.x)) * clamp(1.5 - step1 * 6.0, 0.0, 1.0);
			slab *= 1.0 - 0.5 * split;
		}
		slab = mix(slab, blown * (0.9 + grain * 0.3), clamp(drift * 0.55 + (1.0 - zone.r) * 0.8, 0.0, 1.0) * smoothstep(0.4, 0.7, VNoise(p * 1.4 + 71.0)) * 0.8);
		ground = mix(ground, slab * 1.06, pave);
		relief = mix(relief, 0.0, pave);
		vec3 slabN = normalize(vec3(tn.x * 1.25, max(tn.z, 0.2), tn.y * 1.25));
		Np = normalize(mix(Np, slabN, pave));
		smoothness = mix(smoothness, mask.a * 0.32 * (1.0 - dirt), pave);
		occlusion = mix(1.0, mask.g, pave * 0.8);
	}
	ground *= 1.0 + grain * 0.34 * clamp(1.0 - dist / 16.0, 0.0, 1.0);

	// the relief of everything that is not a flagstone, from its own light and dark
	vec3 dpX = dFdx(P);
	vec3 dpY = dFdy(P);
	vec3 axisX = cross(dpY, N);
	vec3 axisY = cross(N, dpX);
	float volume = dot(dpX, axisX);
	vec3 bump = (dFdx(relief) * axisX + dFdy(relief) * axisY) * sign(volume) / max(abs(volume), 1e-8);
	Np = normalize(Np - clamp(bump, vec3(-0.7), vec3(0.7)) * clamp(1.0 - dist / 90.0, 0.0, 1.0));

	float t_sec = _DSParams.y > 0.001 ? _DSParams.y : TIME;
	ALBEDO = ground * CloudShade(P.xz, t_sec);
	ROUGHNESS = clamp(1.0 - smoothness, 0.04, 0.98);
	METALLIC = 0.0;
	AO = occlusion;
	NORMAL = normalize((VIEW_MATRIX * vec4(Np, 0.0)).xyz);
	float hfog = HeightFog(P, CAMERA_POSITION_WORLD);
	FOG = vec4(_DSSceneFog, clamp(1.0 - exp(-dist * _DSFogDensity * hfog), 0.0, 1.0));
}
