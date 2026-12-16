shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D biome_ground : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
// raw values (as Unity reads it, sRGB off): 0.5 is no grain; read as a colour it darkened the sand near the camera
uniform sampler2D sand_grain : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 sand_light : source_color = vec3(0.80, 0.64, 0.42);
uniform vec3 sand_dark  : source_color = vec3(0.62, 0.43, 0.26);
uniform vec3 sand_red   : source_color = vec3(0.67, 0.42, 0.26);
uniform vec3 rock_col   : source_color = vec3(0.45, 0.33, 0.24);
uniform vec2 wind_dir = vec2(0.82, 0.57);

// Synchronized atmospheric & lake uniforms (driven by SkyRig / DesertAtmosphere)
uniform vec4 _DSHorizon = vec4(0.76, 0.73, 0.64, 1.0);
uniform vec4 _DSZenith = vec4(0.13, 0.34, 0.84, 1.0);
uniform vec4 _DSFog = vec4(0.70, 0.67, 0.59, 1.0);
// the fog on surfaces, linear (the environment's); _DSFog is the sky's haze
uniform vec3 _DSSceneFog = vec3(0.45, 0.40, 0.31);
uniform vec4 _DSSunDir = vec4(0.40, 0.70, -0.50, 1.0);
uniform vec4 _DSSunColor = vec4(1.0, 0.94, 0.80, 1.0);
uniform vec4 _DSMoonDir = vec4(-0.40, -0.70, 0.50, 0.0);
uniform vec4 _DSCloud = vec4(0.95, 0.93, 0.90, 0.27);
uniform vec4 _DSCloudShadow = vec4(0.0, 0.0, 0.30, 0.27);
uniform vec4 _DSParams = vec4(0.0, 0.0, 0.0, 1.0);
uniform float _DSSunGlow = 1.0;
uniform float _DSPebbleBoost = 0.0;
uniform float _DSNight = 0.0;
uniform float _DSFogDensity = 0.0016;
uniform vec4 _DSLakes[2];
uniform vec4 _DSLakeLevels = vec4(0.0);
uniform int _DSLakeCount = 0;
// the flying islands, for their shadows beyond the reach of the shadow map: centre x, deck height, centre z, corner radius
uniform vec4 _DSCasters[10];
uniform vec2 _DSCasterHalves[10];
uniform int _DSCasterCount = 0;
uniform float _DSCasterFrom = 220.0;

varying vec3 v_world_pos;
varying vec3 v_world_nrm;
varying vec4 v_tint;
varying vec4 v_biome;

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

// how much of the sun the flying islands take from a point (Unity's IslandShadow.hlsl): each outline, a rounded box with a
// torn edge, traced towards the sun
float IslandShade(vec3 P, vec3 L) {
	if (L.y < 0.04) {
		return 0.0;
	}
	float shade = 0.0;
	for (int i = 0; i < _DSCasterCount; i++) {
		vec4 isle = _DSCasters[i];
		float below = isle.y - P.y;
		if (below < 20.0) {
			continue;
		}
		float t = (below - 4.0) / L.y;
		vec2 q = P.xz + L.xz * t - isle.xz;
		vec2 d = abs(q) - (_DSCasterHalves[i] - vec2(isle.w));
		float outline = length(max(d, vec2(0.0))) + min(max(d.x, d.y), 0.0) - isle.w;
		float soft = 0.6 + t * 0.009;
		if (outline > soft + 3.5) {
			continue;
		}
		outline += (VNoise(q * 0.13 + float(i) * 7.3) - 0.5) * 5.0 + (VNoise(q * 0.41 + 19.0) - 0.5) * 2.0;
		shade = max(shade, 1.0 - smoothstep(-soft, soft, outline));
	}
	return shade;
}

float Fbm2(vec2 p) {
	float s = 0.0;
	float a = 0.5;
	for (int k = 0; k < 4; k++) {
		s += VNoise(p) * a;
		p = p * 2.03 + 17.1;
		a *= 0.5;
	}
	return s;
}

float WarpN(vec2 q) {
	return VNoise(q * 0.008 + 13.7) * 0.65 + VNoise(q * 0.021 + 3.3) * 0.35;
}

vec2 RippleBend(vec2 q) {
	return (vec2(VNoise(q * 0.11 + 3.1), VNoise(q * 0.11 + 9.7)) - 0.5) * 7.0;
}

vec3 GroundTile(vec2 uv, vec2 dx, vec2 dy, vec2 quadrant) {
	vec2 tile = fract(uv * 0.5) * 2.0;
	vec2 direction = 1.0 - step(1.0, tile) * 2.0;
	vec2 within = 1.0 - abs(tile - 1.0);
	return textureGrad(
		biome_ground,
		quadrant + 0.016 + within * 0.468,
		dx * direction * 0.468,
		dy * direction * 0.468
	).rgb;
}

vec3 GroundDetail(vec2 p, vec2 dx, vec2 dy, vec2 quadrant, float repeat, float blend_w) {
	vec3 fine = GroundTile(p * repeat, dx * repeat, dy * repeat, quadrant);
	vec2 rp = vec2(0.78 * p.x - 0.625 * p.y, 0.625 * p.x + 0.78 * p.y) * (repeat * 0.67) + 8.337;
	vec2 rdx = vec2(0.78 * dx.x - 0.625 * dx.y, 0.625 * dx.x + 0.78 * dx.y) * (repeat * 0.67);
	vec2 rdy = vec2(0.78 * dy.x - 0.625 * dy.y, 0.625 * dy.x + 0.78 * dy.y) * (repeat * 0.67);
	vec3 coarse = GroundTile(rp, rdx, rdy, quadrant);
	return mix(fine, coarse, blend_w);
}

float LakeRadius(vec2 offset, float turn) {
	float angle = atan(offset.y, offset.x + 1e-8) + turn;
	float edge = 1.0 + 0.132 * sin(3.0 * angle + 0.7) + 0.065 * cos(2.0 * angle + 0.2) + 0.038 * cos(5.0 * angle - 0.45);
	return length(offset) / edge;
}

vec2 LakeCellSite(vec2 lattice) {
	return fract(sin(vec2(dot(lattice, vec2(127.1, 311.7)), dot(lattice, vec2(269.5, 183.3)))) * 43758.5453);
}

float LakeCaustics(vec2 bed, float time_s, float depth) {
	vec2 p = bed * 1.46 + vec2(sin(bed.y * 1.45 + time_s * 0.82), sin(bed.x * 1.63 - time_s * 0.72)) * 0.25;
	vec2 cell = floor(p);
	vec2 within = fract(p);
	float nearest = 9.0;
	float second = 9.0;
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			vec2 neighbour = vec2(float(x), float(y));
			vec2 site = LakeCellSite(cell + neighbour);
			vec2 delta = neighbour + 0.5 + 0.37 * sin(site * 6.2831853 + time_s * 0.78) - within;
			float d2 = dot(delta, delta);
			second = min(second, max(nearest, d2));
			nearest = min(nearest, d2);
		}
	}
	float width = 0.052 + clamp(max(length(dFdx(p)), length(dFdy(p))), 0.0, 1.0) * 0.23;
	float ridge = 1.0 - smoothstep(0.009, width, sqrt(second) - sqrt(nearest));
	float focus = 0.72 + 0.28 * sin(dot(bed, vec2(2.14, -1.23)) + sin(bed.y * 1.78 + time_s * 0.66) - time_s);
	return ridge * ridge * focus * exp(-depth * 0.19);
}

vec3 CloudShade(vec2 p, float dist, float t_sec) {
	vec2 q = (p + vec2(0.82, 0.57) * (t_sec * 5.5)) / 430.0;
	float nn = Fbm2(q + 9.3);
	float centre = 0.69 - _DSCloudShadow.w * 0.62;
	float dens = smoothstep(centre - 0.07, centre + 0.07, nn);
	return 1.0 - (_DSCloudShadow.z * dens * clamp(1.3 - dist / 1100.0, 0.0, 1.0)) * vec3(1.0, 0.88, 0.62);
}

float HeightFog(vec3 P, vec3 cam_pos) {
	const float k = 0.015;
	float hc = max(cam_pos.y + 2.4, 0.0);
	float hp = max(P.y + 2.4, 0.0);
	float a = exp(-k * hc);
	float b = exp(-k * hp);
	float dh = k * (hp - hc);
	return max(abs(dh) < 0.002 ? a : (a - b) / dh, 0.45);
}

float SkyHash3(vec3 p) {
	p = fract(p * 0.3183099 + 0.1);
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float SkyNoise3(vec3 x) {
	vec3 i = floor(x);
	vec3 f = fract(x);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(mix(SkyHash3(i + vec3(0.0, 0.0, 0.0)), SkyHash3(i + vec3(1.0, 0.0, 0.0)), f.x),
			mix(SkyHash3(i + vec3(0.0, 1.0, 0.0)), SkyHash3(i + vec3(1.0, 1.0, 0.0)), f.x), f.y),
		mix(mix(SkyHash3(i + vec3(0.0, 0.0, 1.0)), SkyHash3(i + vec3(1.0, 0.0, 1.0)), f.x),
			mix(SkyHash3(i + vec3(0.0, 1.0, 1.0)), SkyHash3(i + vec3(1.0, 1.0, 1.0)), f.x), f.y),
		f.z
	);
}

float SkyFbm3(vec3 p) {
	float s = 0.0;
	float a = 0.5;
	for (int k = 0; k < 4; k++) {
		s += SkyNoise3(p) * a;
		p = p * 2.07 + 11.3;
		a *= 0.5;
	}
	return s;
}

float SkyCloudField(vec2 uv, vec2 w) {
	return SkyFbm3(vec3(uv * 0.45 + w, 3.0)) * 0.66 + SkyFbm3(vec3(uv * 1.53 + w * 1.6, 8.0)) * 0.34;
}

vec3 MirrorSky(vec3 d) {
	float h = d.y;
	float t = clamp(h, 0.0, 1.0);
	float vis = _DSParams.w;
	float g = 1.0 - exp(-t * 3.0);
	vec3 col = mix(_DSHorizon.rgb, _DSZenith.rgb, pow(g, 1.15));
	col = mix(col, _DSFog.rgb, exp(-t * 9.0));
	float sd = dot(d, _DSSunDir.xyz);
	float sdp = clamp(sd, 0.0, 1.0);
	float hiSun = clamp(_DSSunDir.y * 2.2, 0.0, 1.0);
	float haloW = (pow(sdp, mix(5.0, 9.0, hiSun)) * 0.50 + pow(sdp, 36.0) * 0.40) * _DSSunDir.w * (0.35 + 0.65 * vis) * _DSSunGlow;
	col = mix(col, _DSSunColor.rgb, clamp(haloW, 0.0, 1.0));
	float md = dot(d, _DSMoonDir.xyz);
	col += vec3(0.78, 0.85, 1.0) * (smoothstep(0.99950, 0.99968, md) * 2.6 + pow(clamp(md, 0.0, 1.0), 120.0) * 0.10) * _DSMoonDir.w;
	if (_DSParams.x > 0.02) {
		vec3 sp = d * 190.0;
		vec3 cell = floor(sp);
		float r = SkyHash3(cell);
		vec3 jitter = vec3(SkyHash3(cell + 3.1), SkyHash3(cell + 7.7), SkyHash3(cell + 9.3)) - 0.5;
		float core = clamp(1.0 - length(fract(sp) - 0.5 - jitter * 0.45) * 2.6, 0.0, 1.0);
		float star = step(0.9962, r) * core * core * (0.45 + 0.55 * SkyHash3(cell + 1.9)) * (0.78 + 0.22 * sin(_DSParams.y * 2.0 + r * 60.0));
		col += vec3(0.9, 0.93, 1.0) * star * _DSParams.x * clamp(h * 4.0 + 0.2, 0.0, 1.0) * 1.6;
	}
	float cover = 0.0;
	if (h > 0.005) {
		vec2 w = vec2(_DSParams.y * 0.004, _DSParams.y * 0.0016);
		vec2 cuv = d.xz / (h + 0.10);
		float centre = 0.69 - _DSCloud.a * 0.62;
		float f0 = SkyCloudField(cuv, w);
		float er = SkyNoise3(vec3(cuv * 4.05 + w * 2.2, 14.0)) - 0.5;
		float body = f0 + er * 0.09;
		float dens = smoothstep(centre - 0.05, centre + 0.07, body);
		float fadeH = smoothstep(0.0, 0.16, h);
		if (dens > 0.003) {
			vec2 toSun = normalize(_DSSunDir.xz + vec2(1e-4, 0.0));
			float thick = clamp((body - centre) / 0.22, 0.0, 1.0);
			float f1 = SkyCloudField(cuv + toSun * 0.06, w);
			float f2 = SkyCloudField(cuv + toSun * 0.16, w);
			float lit = clamp(0.60 + (f0 - f1) * 6.0 + (f0 - f2) * 2.5, 0.0, 1.0);
			vec3 shadowCol = mix(_DSCloud.rgb * 0.46, _DSZenith.rgb * 0.95 + _DSCloud.rgb * 0.15, 0.35);
			float k = clamp(lit * (1.0 - 0.55 * thick) + 0.33 * (1.0 - thick), 0.0, 1.0);
			vec3 cc = mix(shadowCol, _DSCloud.rgb * 1.04, k);
			cc += _DSSunColor.rgb * (pow(sdp, 6.0) * (1.0 - thick) * 0.9 + pow(sdp, 8.0) * 0.30 * (1.0 - dens * 0.5)) * _DSSunDir.w;
			col = mix(col, cc, dens * fadeH * 0.92);
			cover = dens * fadeH;
		}
	}
	float sunCore = pow(sdp, 220.0) * 1.2 + smoothstep(0.99965, 0.99985, sd) * 14.0;
	col += _DSSunColor.rgb * (sunCore * _DSSunDir.w * vis * (1.0 - 0.85 * cover));
	return col;
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_world_nrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_tint = COLOR;
	v_biome = CUSTOM0;
}

void fragment() {
	vec3 P = v_world_pos;
	vec3 N = normalize(v_world_nrm);
	float dist = distance(P, CAMERA_POSITION_WORLD);
	vec2 p = P.xz;
	float t_sec = _DSParams.y > 0.001 ? _DSParams.y : TIME;

	vec2 wd = normalize(wind_dir + vec2(1e-5, 0.0));
	vec2 perpW = vec2(-wd.y, wd.x);

	// Macro sand variation + wind streaks
	float broad = Fbm2(p * 0.0035 + 3.7);
	float mid = Fbm2(p * 0.021 + 11.3);
	float red = smoothstep(0.52, 0.78, Fbm2(p * 0.0021 - 8.9));
	vec3 sand = mix(sand_dark, sand_light, smoothstep(0.30, 0.70, broad));
	sand = mix(sand, sand_red, red * 0.55);
	sand *= 0.88 + 0.24 * mid;
	sand *= 0.92 + 0.16 * Fbm2(vec2(dot(p, wd) * 0.007, dot(p, perpW) * 0.13) + 4.4);

	// Region tint + desaturation (salt, ash, chalk)
	vec3 regionMul = v_tint.rgb * 2.0;
	float lum = dot(sand, vec3(0.30, 0.59, 0.11));
	sand = mix(sand, vec3(lum), v_tint.a) * regionMul;

	// High-noon sun pale balancing
	float noonK = smoothstep(0.40, 0.90, _DSSunDir.y);
	float lumN = dot(sand, vec3(0.30, 0.59, 0.11));
	sand = mix(sand, vec3(lumN, lumN, lumN * 1.04), 0.30 * noonK);

	// Asymmetric windward/leeward ripples (26m / 85m / 450m)
	float wide = Fbm2(p * 0.045 + 31.7);
	const float warpAmp = 100.0;
	float wN0 = WarpN(p);
	vec2 gWarp = vec2(WarpN(p + vec2(0.7, 0.0)) - wN0, WarpN(p + vec2(0.0, 0.7)) - wN0) * (warpAmp / 0.7);
	float warp = (wN0 - 0.5) * warpAmp;
	vec2 bend0 = RippleBend(p);
	vec2 bendX = RippleBend(p + vec2(0.5, 0.0));
	vec2 bendZ = RippleBend(p + vec2(0.0, 0.5));
	vec2 gBend = vec2(dot(bendX - bend0, wd), dot(bendZ - bend0, wd)) * 2.0;
	vec2 gdir = normalize((wd + gBend) * 5.4 + gWarp);
	vec2 pb = p + bend0;
	float phaseA = dot(pb, wd) * 5.4 + warp + wide * 22.0 + Fbm2(p * 0.19 + 5.3) * 2.6;
	float ampA = mix(0.25, 1.0, smoothstep(0.30, 0.72, Fbm2(p * 0.021 + 9.1)));
	float dA = cos(phaseA) + 0.45 * cos(2.0 * phaseA + 1.3);
	float ripple = sin(phaseA) + 0.45 * 0.5 * sin(2.0 * phaseA + 1.3);
	float rip = clamp(ripple * 0.5 + 0.5, 0.0, 1.0);
	float fade = clamp(1.0 - dist / 85.0, 0.0, 1.0);
	float slopeFlat = smoothstep(0.62, 0.93, N.y);
	vec3 Np = N;
	Np.xz += gdir * (dA * 0.15 * ampA * fade * slopeFlat);

	float fineFade = clamp(1.0 - dist / 26.0, 0.0, 1.0) * slopeFlat;
	float phaseB = dot(pb, wd) * 21.0 + warp * 3.9 + Fbm2(p * 0.55 + 2.2) * 9.0;
	Np.xz += gdir * (cos(phaseB) * 0.075 * fineFade * (0.4 + 0.6 * ampA));

	float midFade = clamp(1.0 - dist / 450.0, 0.0, 1.0) * slopeFlat;
	Np.xz += gdir * (cos(dot(p, wd) * 0.62 + warp * 0.115 + wide * 7.0) * 0.060 * midFade);

	// Close-range sand grain + ripple valley/crest shading
	float grainFade = clamp(1.0 - dist / 14.0, 0.0, 1.0);
	vec2 grainUV = p * 0.64;
	vec2 grainDx = dFdx(grainUV);
	vec2 grainDy = dFdy(grainUV);
	float grain = 0.0;
	if (grainFade > 0.0) {
		grain = textureGrad(sand_grain, grainUV, grainDx, grainDy).r - 0.5;
	}
	sand *= 1.0 + grain * 0.78 * grainFade;
	sand *= 1.0 - 0.13 * (1.0 - rip) * fade * (0.5 + 0.5 * ampA);
	sand *= 1.0 + 0.05 * rip * fade * ampA;

	// Leeward slip-face darkening vs windward brightening
	float lee = clamp(dot(N.xz, wd) * 2.4, 0.0, 1.0);
	float windw = clamp(-dot(N.xz, wd) * 2.4, 0.0, 1.0);
	sand *= (1.0 - 0.24 * lee + 0.06 * windw) * mix(vec3(1.0), vec3(1.05, 0.96, 0.88), lee);

	// Voronoi salt-flat crust cracks (<90m)
	float salt = smoothstep(0.55, 0.80, v_tint.a);
	if (salt > 0.01 && dist < 90.0) {
		vec2 q = p * 0.22;
		vec2 g = floor(q);
		vec2 f = fract(q);
		float d1 = 8.0;
		float d2 = 8.0;
		for (int j = -1; j <= 1; j++) {
			for (int i = -1; i <= 1; i++) {
				vec2 o = vec2(float(i), float(j));
				float dd = length(o + vec2(H21(g + o), H21(g + o + 31.7)) - f);
				if (dd < d1) {
					d2 = d1;
					d1 = dd;
				} else if (dd < d2) {
					d2 = dd;
				}
			}
		}
		float crack = 1.0 - smoothstep(0.0, 0.07, d2 - d1);
		sand *= 1.0 - 0.38 * crack * salt * clamp(1.0 - dist / 90.0, 0.0, 1.0);
	}

	// Brine pools on salt flats
	float wetRaw = clamp((v_tint.a - 0.8) * 5.0, 0.0, 1.0);
	float wet = 0.0;
	float damp = 0.0;
	if (wetRaw > 0.001) {
		float shore = wetRaw + (Fbm2(p * 0.09 + 61.0) - 0.47) * 0.25 + (VNoise(p * 0.8 + 7.0) - 0.5) * 0.08;
		wet = smoothstep(0.44, 0.50, shore) * slopeFlat;
		damp = smoothstep(0.10, 0.44, shore) * (1.0 - wet);
	}

	// Two-scale pebble pavement (<34m) with domed normals & contact AO
	float pebbleMask = max(smoothstep(0.50, 0.64, Fbm2(p * 0.011 + 71.3)), _DSPebbleBoost) * slopeFlat * (1.0 - salt);
	float pebbleFade = clamp(1.0 - dist / 34.0, 0.0, 1.0);
	if (pebbleMask * pebbleFade > 0.01) {
		for (int sc = 0; sc < 2; sc++) {
			float scale_f = sc == 0 ? 6.0 : 2.0;
			vec2 g = p * scale_f + float(sc) * 17.0;
			vec2 gi = floor(g);
			vec2 gf = fract(g);
			float has = step(sc == 0 ? 0.30 : 0.60, H21(gi + 5.3));
			vec2 c = vec2(H21(gi + 1.7), H21(gi + 9.1)) * 0.5 + 0.25;
			float rad = mix(0.14, 0.30, H21(gi + 3.9)) * (sc == 0 ? 1.0 : 1.2);
			vec2 dv = gf - c;
			float rr = H21(gi + 11.3);
			float ang = atan(dv.y, dv.x);
			float wob = 1.0 + 0.12 * sin(ang * 3.0 + rr * 6.283) + 0.07 * sin(ang * 5.0 + rr * 17.0);
			float stretch = mix(1.0, 1.35, H21(gi + 13.1));
			float cr = cos(rr * 6.283);
			float sr = sin(rr * 6.283);
			vec2 dr = vec2(cr * dv.x + sr * dv.y, -sr * dv.x + cr * dv.y);
			float d2 = length(vec2(dr.x / stretch, dr.y * sqrt(stretch))) / wob;
			float body = has * (1.0 - smoothstep(rad * 0.82, rad, d2));
			float k = pebbleMask * pebbleFade;
			float tone = H21(gi + 7.7);
			float hue = H21(gi + 19.3);
			vec3 stoneCol;
			if (hue < 0.45) {
				stoneCol = mix(vec3(0.16, 0.12, 0.09), vec3(0.27, 0.19, 0.13), tone);
			} else if (hue < 0.72) {
				stoneCol = mix(vec3(0.26, 0.15, 0.10), vec3(0.40, 0.22, 0.13), tone);
			} else if (hue < 0.92) {
				stoneCol = mix(vec3(0.20, 0.19, 0.18), vec3(0.33, 0.31, 0.28), tone);
			} else {
				stoneCol = mix(vec3(0.40, 0.34, 0.26), vec3(0.58, 0.51, 0.40), tone);
			}
			float topK = clamp(1.0 - d2 / rad, 0.0, 1.0);
			stoneCol *= mix(0.78, 1.18, topK);
			sand = mix(sand, stoneCol, body * k * 0.92);
			sand *= 1.0 - 0.26 * has * k * smoothstep(rad * 1.45, rad * 0.95, d2) * (1.0 - body);
			Np.xz += (dv / rad) * (topK * 0.85 * body * k);
		}
	}
	Np = normalize(Np);

	if (wet > 0.001) {
		vec2 rq = p * 1.9 - wd * (t_sec * 0.55);
		float ra = mix(0.006, 0.026, clamp(1.0 - dist / 70.0, 0.0, 1.0));
		vec3 Nw = normalize(vec3((VNoise(rq) - 0.5) * 2.0 * ra, 1.0, (VNoise(rq + 17.3) - 0.5) * 2.0 * ra));
		Np = normalize(mix(Np, Nw, wet));
	}

	// Stratified rock cliff beds (rock > 0.002)
	float rock = 1.0 - smoothstep(0.55, 0.80, N.y);
	vec3 albedo = sand;
	if (rock > 0.002) {
		float yy = P.y + (VNoise(p * 0.012) - 0.5) * 7.0 + (VNoise(p * 0.07) - 0.5) * 1.5;
		float coarse = yy * 0.115;
		float cI = floor(coarse);
		float cF = fract(coarse);
		float pick = mix(H21(vec2(cI, 7.3)), H21(vec2(cI + 1.0, 7.3)), smoothstep(0.55, 1.0, cF));
		float tp = pick * 3.0;
		vec3 pal1 = vec3(0.62, 0.43, 0.28);
		vec3 pal2 = vec3(0.55, 0.30, 0.20);
		vec3 pal3 = vec3(0.74, 0.60, 0.44);
		vec3 layer = tp < 1.0 ? mix(rock_col, pal1, tp) : (tp < 2.0 ? mix(pal1, pal2, tp - 1.0) : mix(pal2, pal3, tp - 2.0));
		layer *= 0.88 + 0.24 * H21(vec2(cI, 3.1));
		float fn = fract(yy * 1.1);
		layer *= 0.84 + 0.16 * smoothstep(0.0, 0.16, fn) * smoothstep(1.0, 0.84, fn);
		vec2 tang = normalize(vec2(-N.z, N.x) + vec2(1e-4, 0.0));
		float along = dot(p, tang);
		layer *= 0.74 + 0.40 * VNoise(vec2(along * 0.45, P.y * 0.03));
		layer *= 0.86 + 0.26 * VNoise(vec2(along * 2.6, P.y * 0.10));
		layer *= 0.90 + 0.18 * VNoise(vec2(p.x * 0.8 + p.y * 0.35, P.y * 6.0));
		albedo = mix(sand, layer * mix(vec3(1.0), regionMul, 0.6), rock);
	}

	// Biome blending (Forest = r, Ice = g, Meadow = b, PackIce = a)
	// Note BiomeGround.png quadrants in Godot/Vulkan UV (0,0 = top-left):
	// (0.0, 0.0) = Forest litter, (0.5, 0.0) = Meadow turf, (0.0, 0.5) = Snow/Ice crystal, (0.5, 0.5) = Lake gravel
	float w_forest = v_biome.r;
	float w_ice = v_biome.g;
	float w_meadow = v_biome.b;
	float temperate = clamp(w_forest + w_meadow, 0.0, 1.0);
	float biomeCover = clamp(temperate + w_ice, 0.0, 1.0);
	float packIce = 0.0;
	albedo *= 1.0 - 0.34 * damp;
	albedo = mix(albedo, albedo * vec3(0.45, 0.52, 0.55), wet);

	vec2 texDx = dFdx(p);
	vec2 texDy = dFdy(p);
	float relief = 0.0;
	float textureFade = 1.0 - smoothstep(42.0, 105.0, dist);
	float mixTiles = smoothstep(0.28, 0.72, VNoise(p * 0.39 + 9.6));

	if (biomeCover > 0.001) {
		float meadowTexture = VNoise(p * 0.21 + vec2(14.3, -8.6)) * 0.67 + VNoise(p * 1.47) * 0.33;
		float grit = VNoise(p * vec2(28.0, 13.0)) - 0.5;
		float moss = smoothstep(0.29, 0.72, meadowTexture) * smoothstep(0.49, 0.91, N.y);
		vec3 loam = mix(vec3(0.145, 0.108, 0.065), vec3(0.126, 0.219, 0.077), moss);
		float meadowPatches = VNoise(p * 0.038 + vec2(3.1, 12.7)) * 0.72 + meadowTexture * 0.28;
		vec3 grass = mix(vec3(0.125, 0.188, 0.053), vec3(0.35, 0.385, 0.116), smoothstep(0.25, 0.77, meadowPatches));
		loam *= 1.0 + grit * 0.38;
		grass *= 1.0 + grit * 0.26;
		if (textureFade > 0.001) {
			if (w_forest > 0.002) {
				vec3 litter = GroundDetail(p, texDx, texDy, vec2(0.0, 0.0), 0.85, mixTiles);
				loam = mix(loam, litter * vec3(1.98, 1.87, 1.65) * (0.74 + moss * 0.39), textureFade * 0.88);
				relief += dot(litter, vec3(0.25, 0.61, 0.14)) * 0.061 * w_forest;
			}
			if (w_meadow > 0.002) {
				vec3 turf = GroundDetail(p, texDx, texDy, vec2(0.5, 0.0), 0.77, mixTiles);
				grass = mix(grass, turf * vec3(1.14, 1.28, 1.15) * (0.78 + meadowPatches * 0.55), textureFade * 0.89);
				relief += dot(turf, vec3(0.22, 0.72, 0.06)) * 0.033 * w_meadow;
			}
		}
		packIce = smoothstep(0.35, 0.76, v_biome.a) * smoothstep(0.78, 0.99, N.y);
		float stone = (1.0 - smoothstep(0.62, 0.89, N.y + meadowTexture * 0.095)) * (1.0 - packIce * 0.45);
		vec3 frost = mix(vec3(0.57, 0.65, 0.70), vec3(0.79, 0.86, 0.89), meadowTexture);
		vec3 frozen = mix(vec3(0.19, 0.36, 0.46), vec3(0.46, 0.65, 0.72), meadowTexture);
		if (w_ice > 0.002 && textureFade > 0.001) {
			vec3 crystal = GroundDetail(p, texDx, texDy, vec2(0.0, 0.5), 0.62, mixTiles);
			frost = mix(frost, crystal * vec3(1.13, 1.19, 1.23), textureFade * 0.92);
			frozen *= mix(vec3(1.0), crystal * 1.31 + 0.24, textureFade);
			relief += dot(crystal, vec3(0.21, 0.71, 0.08)) * mix(0.024, 0.006, packIce) * w_ice;
		}
		float stratum = 0.82 + 0.18 * sin(P.y * 0.62 + VNoise(p * 0.074) * 3.8);
		vec3 slate = mix(vec3(0.115, 0.151, 0.177), vec3(0.25, 0.266, 0.261), meadowTexture) * stratum;
		vec3 cold = mix(mix(frost, frozen, packIce), slate, stone * 0.92);
		albedo = albedo * (1.0 - biomeCover) + loam * w_forest + grass * w_meadow + cold * w_ice;
		Np = normalize(mix(Np, N, biomeCover * 0.92));
	}

	// Lake shoreline wetness + underwater bed + LakeCaustics
	float bankWet = 0.0;
	float underwater = 0.0;
	int lake_n = clamp(_DSLakeCount, 0, 2);
	for (int lake = 0; lake < lake_n; lake++) {
		vec2 offset = (p - _DSLakes[lake].xy) * _DSLakes[lake].zw;
		float squared = dot(offset, offset);
		if (squared > 1.84) continue;
		float turn = lake == 0 ? _DSLakeLevels.z : _DSLakeLevels.w;
		float level_y = lake == 0 ? _DSLakeLevels.x : _DSLakeLevels.y;
		float radius = LakeRadius(offset, turn);
		if (radius < 1.0) underwater = max(underwater, level_y - P.y);
		float shore = 1.0 - smoothstep(1.008, 1.068 + VNoise(p * 0.82) * 0.016, radius);
		bankWet = max(bankWet, shore * smoothstep(0.90, 0.966, radius));
	}
	albedo *= mix(vec3(1.0), vec3(0.71, 0.61, 0.53), bankWet);

	float sediment = clamp(underwater * 3.2 + bankWet * 0.84, 0.0, 1.0);
	if (sediment > 0.002 && textureFade > 0.001) {
		vec3 gravel = GroundDetail(p, texDx, texDy, vec2(0.5, 0.5), 0.54, mixTiles);
		float stones = smoothstep(0.27, 0.72, VNoise(p * 0.24 + 11.3));
		vec3 silt = mix(vec3(0.22, 0.17, 0.10), vec3(0.10, 0.15, 0.10), VNoise(p * 0.13 + 2.7));
		vec3 bed = mix(silt, gravel * vec3(1.75, 1.67, 1.58), 0.36 + stones * 0.62);
		albedo = mix(albedo, bed, sediment * textureFade * 0.98);
		relief += dot(gravel, vec3(0.23, 0.66, 0.11)) * 0.057 * sediment * (0.45 + stones * 0.55);
	}

	vec3 dpX = dFdx(P);
	vec3 dpY = dFdy(P);
	vec3 axisX = cross(dpY, N);
	vec3 axisY = cross(N, dpX);
	float volume = dot(dpX, axisX);
	vec3 bump = (dFdx(relief) * axisX + dFdy(relief) * axisY) * sign(volume) / max(abs(volume), 1e-8);
	Np = normalize(Np - clamp(bump, -0.6, 0.6) * textureFade);

	float smoothness = mix(0.06 + 0.10 * clamp(grain * 2.0 + 0.5, 0.0, 1.0) * grainFade, 0.55, max(wet, bankWet * 0.68));
	smoothness = mix(smoothness, 0.68, packIce);

	vec3 emission = vec3(0.0);
	if (underwater > 0.01) {
		float caustic = LakeCaustics(p + _DSSunDir.xz * underwater * 0.55, t_sec, underwater);
		albedo *= mix(vec3(1.0), vec3(0.62, 0.77, 0.68), smoothstep(0.0, 5.8, underwater));
		emission += (vec3(0.025, 0.064, 0.053) + albedo * 0.34) * caustic * _DSSunDir.w;
	}

	// Cloud shadow tint (cooler blue shadows under drifting clouds)
	vec3 cloud_shade = CloudShade(p, dist, t_sec);
	albedo *= cloud_shade;
	emission *= cloud_shade;

	// the shadows of the flying islands, where the shadow map has given out
	float isle_far = smoothstep(_DSCasterFrom * 0.8, _DSCasterFrom, dist) * _DSSunDir.w;
	if (_DSCasterCount > 0 && isle_far > 0.001) {
		float taken = 0.55 * isle_far * IslandShade(P, normalize(_DSSunDir.xyz));
		albedo *= 1.0 - taken;
		emission *= 1.0 - taken;
	}

	// Quartz sparkle glints (<13m)
	float sparkFade = clamp(1.0 - dist / 13.0, 0.0, 1.0) * slopeFlat * (1.0 - rock) * (1.0 - wet) * (1.0 - biomeCover) *
		(1.0 - max(bankWet, smoothstep(0.0, 0.25, underwater)));
	if (sparkFade > 0.01 && _DSSunDir.w > 0.01) {
		vec3 Vw = normalize(CAMERA_POSITION_WORLD - P);
		vec3 sun_d = normalize(_DSSunDir.xyz);
		float sun_vis = clamp(dot(N, sun_d) * 3.0, 0.0, 1.0);
		vec2 sc = floor(p * 170.0);
		vec3 fn = normalize(vec3(H21(sc) - 0.5, 0.45 + 0.55 * H21(sc + 17.3), H21(sc + 41.9) - 0.5) * vec3(1.3, 1.0, 1.3));
		vec3 hv = normalize(sun_d + Vw);
		float glint = pow(clamp(dot(fn, hv), 0.0, 1.0), 500.0);
		emission += _DSSunColor.rgb * (glint * 0.55 * sparkFade * _DSSunDir.w * sun_vis);
	}

	// Salt-flat brine pool MirrorSky Fresnel reflection
	float wet_fresnel = 0.0;
	if (wet > 0.001) {
		vec3 Vw = normalize(CAMERA_POSITION_WORLD - P);
		float streak = 0.84 + 0.16 * VNoise(vec2(dot(p, wd) * 0.018, dot(p, perpW) * 0.33) + 5.0);
		float F = (0.03 + 0.80 * pow(1.0 - clamp(dot(Np, Vw), 0.0, 1.0), 4.5)) * streak;
		wet_fresnel = clamp(F * wet, 0.0, 1.0);
		vec3 Rw = reflect(-Vw, Np);
		Rw.y = max(Rw.y, 0.004);
		vec3 mirror = MirrorSky(normalize(Rw)) * vec3(0.92, 0.98, 1.0);
		albedo *= (1.0 - wet_fresnel);
		emission = mix(emission, mirror, wet_fresnel);
	}

	// HeightFog attenuation on scene exponential fog
	float hfog = HeightFog(P, CAMERA_POSITION_WORLD);
	float fog_amt = 1.0 - exp(-dist * _DSFogDensity * hfog);
	FOG = vec4(_DSSceneFog, clamp(fog_amt, 0.0, 1.0));

	ALBEDO = albedo;
	EMISSION = emission;
	ROUGHNESS = clamp(1.0 - smoothness, 0.04, 0.98);
	METALLIC = 0.0;
	SPECULAR = mix(0.35, 0.55, max(max(wet, bankWet * 0.68), packIce));
	NORMAL = normalize((VIEW_MATRIX * vec4(Np, 0.0)).xyz);
}
