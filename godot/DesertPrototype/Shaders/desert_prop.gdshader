shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

// The translation of Unity's DesertProp.shader. vertex colour: rgb the colour, alpha the sway in the wind (or the amount of
// paving, with _Paving). UV.x the light of its own, UV.y the matter: 0 stone, 1 organic, 2 smooth, 3 bark, 4 ice, 5 rust.

uniform float _Smooth : hint_range(0.0, 1.0) = 0.12;
uniform float _Fixed : hint_range(0.0, 1.0) = 0.0;
uniform float _DetailScale : hint_range(0.02, 1.0) = 1.0;
uniform float _Paving : hint_range(0.0, 1.0) = 0.0;
uniform float _FogFloor : hint_range(0.0, 1.0) = 0.45;
uniform float _FogMul : hint_range(0.0, 1.0) = 1.0;
uniform float _Bounce : hint_range(0.0, 1.0) = 0.0;
uniform float _Cliff : hint_range(0.0, 1.0) = 0.0;
uniform float _NightGlow : hint_range(0.0, 8.0) = 0.0;
uniform float _WindSway : hint_range(0.0, 1.0) = 1.0;
// a photograph of stone on the three planes of the object (the flying island's rock): 0 none
uniform float _RockPhoto : hint_range(0.0, 1.0) = 0.0;
uniform float _RockTile = 1.6;
uniform sampler2D _RockBase : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D _RockNormal : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
// the height of the shadow of contact at the foot (1: up to 40 cm) and the height of the ground in the object's space
uniform float _Contact = 1.0;
uniform float _Ground = 0.0;

uniform float _DSWind = 0.2;
uniform float _DSNight = 0.0;
uniform vec4 _DSCloudShadow = vec4(0.0, 0.0, 0.30, 0.27);
uniform vec4 _DSSunDir = vec4(0.40, 0.70, -0.50, 1.0);
uniform vec4 _DSSunColor = vec4(1.0, 0.94, 0.80, 1.0);
uniform vec4 _DSFog = vec4(0.70, 0.67, 0.59, 1.0);
// the fog on surfaces, linear (the environment's); _DSFog is the sky's haze
uniform vec3 _DSSceneFog = vec3(0.45, 0.40, 0.31);
uniform float _DSFogDensity = 0.0016;
uniform vec4 _DSParams = vec4(0.0, 0.0, 0.0, 1.0);

varying vec3 v_world_pos;
varying vec3 v_world_nrm;
varying vec3 v_albedo;
varying float v_emit;
varying float v_flame;
varying vec4 v_detail;
varying float v_surf;
varying float v_pave;
varying vec3 v_obj_nrm;

float H21(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float Hash3(vec3 p) {
	p = fract(p * 0.3183099 + 0.1);
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float VNoise2(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(H21(i), H21(i + vec2(1.0, 0.0)), f.x),
		mix(H21(i + vec2(0.0, 1.0)), H21(i + vec2(1.0, 1.0)), f.x),
		f.y
	);
}

// distances to the nearest and second nearest point of a jittered grid, and a number for the nearest cell: the blocks of
// the rock that looks down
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

float HeightFog(vec3 P, vec3 cam_pos) {
	const float k = 0.015;
	float hc = max(cam_pos.y + 2.4, 0.0);
	float hp = max(P.y + 2.4, 0.0);
	float a = exp(-k * hc);
	float b = exp(-k * hp);
	float dh = k * (hp - hc);
	return max(abs(dh) < 0.002 ? a : (a - b) / dh, _FogFloor) * _FogMul;
}

vec4 NoiseD(vec3 x) {
	vec3 i = floor(x);
	vec3 f = fract(x);
	vec3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
	vec3 du = 30.0 * f * f * (f * (f - 2.0) + 1.0);
	float a = Hash3(i);
	float b = Hash3(i + vec3(1.0, 0.0, 0.0));
	float c = Hash3(i + vec3(0.0, 1.0, 0.0));
	float d = Hash3(i + vec3(1.0, 1.0, 0.0));
	float e = Hash3(i + vec3(0.0, 0.0, 1.0));
	float g = Hash3(i + vec3(1.0, 0.0, 1.0));
	float h = Hash3(i + vec3(0.0, 1.0, 1.0));
	float k = Hash3(i + vec3(1.0, 1.0, 1.0));
	float k1 = b - a;
	float k2 = c - a;
	float k3 = e - a;
	float k4 = a - b - c + d;
	float k5 = a - c - e + h;
	float k6 = a - b - e + g;
	float k7 = -a + b + c - d + e - g - h + k;
	float v = a + k1 * u.x + k2 * u.y + k3 * u.z + k4 * u.x * u.y + k5 * u.y * u.z + k6 * u.z * u.x + k7 * u.x * u.y * u.z;
	vec3 dv = du * vec3(k1 + k4 * u.y + k6 * u.z + k7 * u.y * u.z, k2 + k5 * u.z + k4 * u.x + k7 * u.z * u.x, k3 + k6 * u.x + k5 * u.y + k7 * u.x * u.y);
	return vec4(dv, v);
}

vec4 FbmD(vec3 p) {
	vec4 s = vec4(0.0);
	float a = 0.5;
	float fq = 1.0;
	for (int o = 0; o < 3; o++) {
		vec4 n = NoiseD(p * fq + float(o) * 17.3);
		s += vec4(n.xyz * fq, n.w) * a;
		fq *= 2.03;
		a *= 0.5;
	}
	return s;
}

void vertex() {
	vec2 origin = vec2(MODEL_MATRIX[3][0], MODEL_MATRIX[3][2]);
	float h = mix(H21(origin * 0.37), 0.5, step(0.5, _Fixed));
	float t_sec = TIME;
	float emitK = UV.x;
	float flame = step(0.5, emitK);
	v_flame = flame;
	float flick = sin(t_sec * 13.0 + h * 40.0 + VERTEX.y * 7.0);
	vec3 posOS = VERTEX;
	posOS.y *= mix(1.0, _DSNight * (0.92 + 0.10 * flick), flame);
	posOS.xz *= 1.0 + flame * 0.10 * sin(t_sec * 9.0 + posOS.y * 11.0 + h * 30.0);

	vec3 posWS = (MODEL_MATRIX * vec4(posOS, 1.0)).xyz;
	float pavingOn = step(0.5, _Paving);
	float sway = COLOR.a * (1.0 - pavingOn) * _WindSway;
	float wind = max(_DSWind, 0.22);
	float w = sin(t_sec * 1.6 + h * 6.283 + posWS.x * 0.21) * 0.6 + sin(t_sec * 0.83 + h * 11.0 + posWS.z * 0.17) * 0.4;
	posWS.xz += vec2(0.82, 0.57) * (w * sway * sway * 0.11 * wind);

	VERTEX = (inverse(MODEL_MATRIX) * vec4(posWS, 1.0)).xyz;
	v_world_pos = posWS;
	v_world_nrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_obj_nrm = NORMAL;
	v_albedo = COLOR.rgb * (0.80 + 0.40 * h);
	v_detail = vec4(posOS, h);
	v_surf = UV.y;
	v_pave = COLOR.a * pavingOn;
	// brighter than this the tone mapping bleaches a flame to cream
	float emit = emitK * mix(1.0, 1.35 + 0.45 * flick, flame) * mix(1.0, _DSNight, flame);
	if (_NightGlow > 0.001) {
		emit *= _DSNight * _NightGlow * (0.96 + 0.04 * flick);
	}
	v_emit = emit;
}

void fragment() {
	vec3 P = v_world_pos;
	vec3 N = normalize(v_world_nrm);
	float dist = distance(P, CAMERA_POSITION_WORLD);
	float t_sec = _DSParams.y > 0.001 ? _DSParams.y : TIME;

	vec3 q = v_detail.xyz;
	float hh = v_detail.w;
	float s = v_surf;
	float stoneW = 1.0 - step(0.5, s);
	float orgW = step(0.5, s) * (1.0 - step(1.5, s));
	vec3 off = vec3(hh * 31.7, hh * 17.3, hh * 53.1);
	float ds = _DetailScale;
	float fadeNear = clamp(1.0 - dist * ds / 45.0, 0.0, 1.0);
	vec4 big = FbmD(q * (2.6 * ds) + off);
	vec4 fine = FbmD(q * (9.5 * ds) + off + 7.7);
	float pixelSize = max(fwidth(q.x), fwidth(q.z));
	float bigV = big.w / 0.875;
	float fineV = fine.w / 0.875;
	vec3 base = v_albedo;
	const vec3 sandCol = vec3(0.58, 0.43, 0.26);

	// Stone: patches, horizontal strata, sand dust on upward faces & near ground
	float strata = sin((q.y + (bigV - 0.5) * (0.45 / ds)) * (24.0 * ds));
	float downward = 1.0 - smoothstep(-0.66, -0.12, N.y);   // 1 on a face that looks down
	vec3 stoneAlb = base * mix(0.70, 1.24, bigV) * mix(0.86, 1.14, mix(0.5, fineV, fadeNear));
	stoneAlb *= 1.0 - (0.11 + 0.15 * (1.0 - ds)) * smoothstep(0.5, 1.0, strata) * fadeNear * (1.0 - downward * _Cliff);
	float dust = smoothstep(0.50, 0.92, clamp(N.y, 0.0, 1.0) + (fineV - 0.5) * 0.5 + (bigV - 0.5) * 0.3) * 0.34;
	float foot = (q.y - _Ground) / max(_Contact, 0.05);   // the height over the ground, in units of the contact shadow
	dust = max(dust, (1.0 - smoothstep(0.08, 0.42, foot + (bigV - 0.5) * 0.2)) * 0.30);
	stoneAlb = mix(stoneAlb, sandCol * (0.80 + 0.40 * bigV), dust) * 0.82;

	// Stone slab paving (1.8 x 1.2m staggered slabs)
	if (_Paving > 0.5) {
		float pm = clamp(v_pave, 0.0, 1.0) * smoothstep(0.90, 0.98, N.y) * stoneW;
		const vec2 slab = vec2(1.8, 1.2);
		float rowI = floor(q.z / slab.y);
		vec2 pq = vec2(q.x / slab.x + 0.5 * mod(abs(rowI), 2.0), q.z / slab.y);
		vec2 cell = floor(pq);
		vec2 dj = min(fract(pq), 1.0 - fract(pq)) * slab;
		float jointD = min(dj.x, dj.y);
		float joint = (1.0 - smoothstep(0.02, 0.05 + pixelSize, jointD)) * clamp(1.0 - pixelSize * 6.0, 0.0, 1.0);
		float slabLum = mix(0.76, 1.14, H21(cell + vec2(rowI * 0.173, 3.1)));
		vec3 slabTint = mix(vec3(0.96, 0.98, 1.04), vec3(1.05, 1.00, 0.94), H21(cell.yx * 1.7 + 9.0));
		stoneAlb *= mix(vec3(1.0), slabLum * slabTint * (1.0 - 0.55 * joint), pm);
	}

	vec3 gS = big.xyz * 0.5 + fine.xyz * 0.16 * fadeNear;
	vec3 NS = normalize(N - 0.30 * (gS - dot(gS, N) * N));

	// The cliff of the island: beds that run round it and upright cracks, on what does not look up
	float bedPixel = fwidth(q.y);
	if (_Cliff > 0.001) {
		vec4 bend = FbmD(q * vec3(0.09, 0.06, 0.09) + 3.7);
		float yb = q.y + (bend.w / 0.875 - 0.5) * 3.0;
		vec4 beds = FbmD(vec3(q.x * 0.07, yb * 1.15, q.z * 0.07) + 11.3);
		float keep = clamp(1.5 - bedPixel * 1.6, 0.0, 1.0);   // a bed thinner than a pixel would shimmer
		float bedShade = mix(0.74, 1.24, smoothstep(0.30, 0.70, beds.w / 0.875));
		vec4 crack = FbmD(vec3(q.x * 0.42, yb * 0.06, q.z * 0.42) + 23.1);
		float crackLine = (1.0 - smoothstep(0.0, 0.034, abs(crack.w / 0.875 - 0.5))) * clamp(1.4 - pixelSize * 1.5, 0.0, 1.0);
		float cliff = (1.0 - smoothstep(0.55, 0.88, N.y)) * (1.0 - 0.85 * downward) * stoneW * _Cliff;
		stoneAlb *= mix(1.0, mix(1.0, bedShade, keep) * (1.0 - 0.45 * crackLine), cliff);
		vec3 gB = vec3(beds.x * 0.07, beds.y * 1.15, beds.z * 0.07) * 0.11 * keep * cliff;
		NS = normalize(NS - (gB - dot(gB, NS) * NS));
		// what looks down is broken into blocks, dark joints between them, each lying its own way
		float under = downward * stoneW * _Cliff;
		if (under > 0.001) {
			float freq = 4.3 * ds;   // blocks of about three metres on the island's rock
			vec2 warp = vec2(bend.w, beds.w) - 0.44;
			vec2 at = q.xz * freq + warp * 1.4 + (vec2(bigV, fineV) - 0.5) * vec2(1.3, 0.55);
			float cells = pixelSize * freq;
			float keepB = clamp(1.4 - cells * 3.0, 0.0, 1.0);
			vec3 block = Plates(at);
			float seen = mix(0.12, 1.0, smoothstep(0.36, 0.62, crack.w / 0.875));
			float joint = (1.0 - smoothstep(0.012, 0.085 + cells, block.y - block.x)) * keepB * seen;
			float tone = 1.0 + (block.z - 0.5) * 0.30 * keepB;
			vec2 tilt = (vec2(H21(block.z * vec2(97.1, 31.7)), H21(block.z * vec2(13.3, 71.9))) - 0.5) * keepB;
			float keepS = clamp(1.4 - cells * 10.0, 0.0, 1.0);
			if (keepS > 0.001) {
				vec3 crumb = Plates(at * 3.3 + warp * 3.0 + 7.3);
				joint = max(joint, (1.0 - smoothstep(0.02, 0.12 + cells * 3.3, crumb.y - crumb.x)) * keepS * 0.55 * seen);
				tone *= 1.0 + (crumb.z - 0.5) * 0.22 * keepS;
				tilt += (vec2(H21(crumb.z * vec2(57.3, 11.9)), H21(crumb.z * vec2(23.7, 83.1))) - 0.5) * 0.45 * keepS;
			}
			stoneAlb *= mix(1.0, tone * (1.0 - 0.42 * joint) * 0.86, under);
			NS = normalize(NS + vec3(tilt.x, 0.0, tilt.y) * (1.05 * under));
		}
	}

	// a photograph of stone on the three planes of the object: its lightness round the mean, and its relief. Unity reads a
	// picture from the bottom row and Godot from the top one, hence the minus on v
	if (_RockPhoto > 0.001) {
		vec3 side = pow(abs(normalize(v_obj_nrm)), vec3(4.0));
		side /= side.x + side.y + side.z;
		vec3 t = q / _RockTile;
		vec2 uvx = vec2(t.z, -t.y);
		vec2 uvy = vec2(t.x, -t.z);
		vec2 uvz = vec2(t.x, -t.y);
		vec3 photo = texture(_RockBase, uvx).rgb * side.x + texture(_RockBase, uvy).rgb * side.y + texture(_RockBase, uvz).rgb * side.z;
		stoneAlb *= mix(1.0, dot(photo, vec3(0.2126, 0.7152, 0.0722)) / 0.135, _RockPhoto);   // 0.135: its mean lightness
		vec2 nx = texture(_RockNormal, uvx).xy * 2.0 - 1.0;
		vec2 ny = texture(_RockNormal, uvy).xy * 2.0 - 1.0;
		vec2 nz = texture(_RockNormal, uvz).xy * 2.0 - 1.0;
		vec3 bumps = side.x * vec3(0.0, nx.y, nx.x) + side.y * vec3(ny.x, 0.0, ny.y) + side.z * vec3(nz.x, nz.y, 0.0);
		NS = normalize(NS + (MODEL_MATRIX * vec4(bumps, 0.0)).xyz * (1.4 * _RockPhoto));
	}

	// Organic (wood, plants, cloth): vertical grain streaks
	vec4 streak = FbmD(vec3(q.x * 9.0, q.y * 1.5, q.z * 9.0) + off);
	vec3 orgAlb = base * mix(0.66, 1.28, streak.w / 0.875) * mix(0.90, 1.10, fineV);
	vec3 gO = streak.xyz * vec3(1.0, 0.15, 1.0) * 0.10;
	vec3 NO = normalize(N - 0.30 * (gO - dot(gO, N) * N));

	vec3 plainAlb = base * mix(0.90, 1.10, fineV);
	vec3 albedo = mix(mix(plainAlb, orgAlb, orgW), stoneAlb, stoneW);
	vec3 Nd = normalize(mix(mix(N, NO, orgW), NS, stoneW));
	float smoothness = _Smooth * (1.0 - 0.6 * dust * stoneW);
	vec3 translucency = vec3(0.0);

	if (s > 2.5 && s < 3.5) {
		vec3 grainScale = vec3(21.0, 1.25, 21.0);
		vec4 bark = FbmD(q * grainScale + off);
		float fissure = smoothstep(0.42, 0.65, bark.w / 0.875);
		albedo = base * mix(0.56, 1.45, fissure) * (0.71 + bigV * 0.54);
		albedo = mix(albedo, albedo * vec3(0.65, 1.20, 0.68), smoothstep(0.52, 0.75, bigV) * (1.0 - clamp(q.y, 0.0, 1.0)));
		vec3 gradient = bark.xyz * vec3(1.0, 0.19, 1.0);
		Nd = normalize(N - 0.24 * (gradient - dot(gradient, N) * N) * fadeNear);
		smoothness = 0.15;
	}
	if (s > 3.5 && s < 4.5) {
		float layering = q.y * 19.0 + 3.2 * bigV + q.x * 1.8;
		float seam = pow(clamp(sin(layering), 0.0, 1.0), 14.0) * fadeNear;
		float frost = smoothstep(0.30, 0.69, N.y + (fineV - 0.5) * 0.55);
		albedo = mix(base * vec3(0.48, 0.66, 0.85) + seam * vec3(0.044, 0.083, 0.096),
			vec3(0.63, 0.72, 0.77) * (0.68 + fineV * 0.45), frost);
		smoothness = mix(0.79, 0.26, frost);
		Nd = normalize(N - 0.025 * (fine.xyz - dot(fine.xyz, N) * N) * fadeNear);
		translucency = albedo * vec3(0.032, 0.078, 0.096) * (1.0 - _DSNight);
	}

	if (s > 4.5) {   // the old iron of the island's works: rust in patches and streaks, paint or steel left where it holds
		vec4 blot = FbmD(q * 1.6 + off);
		vec4 run = FbmD(vec3(q.x * 4.5, q.y * 0.55, q.z * 4.5) + off + 3.1);
		float rust = smoothstep(0.43, 0.61, blot.w / 0.875 * 0.62 + run.w / 0.875 * 0.38);
		rust = mix(0.45, rust, clamp(1.4 - max(pixelSize, bedPixel) * 1.8, 0.0, 1.0));
		vec3 rustAlb = mix(vec3(0.14, 0.058, 0.026), vec3(0.33, 0.15, 0.055), mix(0.5, fineV, fadeNear)) * (0.75 + 0.5 * bigV);
		albedo = mix(base * (0.80 + 0.40 * bigV), rustAlb, rust * 0.9);
		albedo = mix(albedo, sandCol * 0.8, smoothstep(0.75, 0.98, N.y) * smoothstep(0.35, 0.75, fineV) * 0.35);
		smoothness = mix(0.30, 0.06, rust);
		Nd = normalize(N - 0.20 * (fine.xyz - dot(fine.xyz, N) * N) * fadeNear * (0.3 + rust));
	}

	// Base contact AO
	float contact = mix(0.55, 1.0, smoothstep(0.05, 0.40, foot + (bigV - 0.5) * 0.25));
	float contact_k = clamp(stoneW + orgW, 0.0, 1.0);
	albedo *= mix(1.0, contact, contact_k);

	// (a flame is deeper than its vertex colours: bright light washes out towards white)
	vec3 emission = v_albedo * v_emit * mix(vec3(1.0), vec3(0.85, 0.28, 0.07), v_flame) + translucency;
	if (_Bounce > 0.001) {
		vec3 sun_d = normalize(_DSSunDir.xyz);
		vec3 fromSand = normalize(vec3(sun_d.x, -0.6, sun_d.z));
		emission += albedo * _DSSunColor.rgb * (_Bounce * (0.45 * clamp(-Nd.y, 0.0, 1.0) + 0.75 * clamp(dot(Nd, fromSand), 0.0, 1.0)) * _DSSunDir.w);
	}

	vec3 cloud_shade = CloudShade(P.xz, t_sec);
	albedo *= cloud_shade;
	emission *= cloud_shade;

	float hfog = HeightFog(P, CAMERA_POSITION_WORLD);
	float fog_amt = 1.0 - exp(-dist * _DSFogDensity * hfog);
	FOG = vec4(_DSSceneFog, clamp(fog_amt, 0.0, 1.0));

	// a flame is light, not something the light of its own fire falls on (that sits inside it and bleaches it)
	ALBEDO = albedo * (1.0 - v_flame);
	SPECULAR = 0.5 * (1.0 - v_flame);
	EMISSION = emission;
	AO = mix(1.0, contact, contact_k);
	ROUGHNESS = clamp(1.0 - smoothness, 0.04, 0.98);
	METALLIC = 0.0;
	NORMAL = normalize((VIEW_MATRIX * vec4(Nd, 0.0)).xyz);
}
