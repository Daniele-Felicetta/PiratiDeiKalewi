shader_type sky;

uniform vec4 _DSHorizon = vec4(0.76, 0.73, 0.64, 1.0);
uniform vec4 _DSZenith = vec4(0.13, 0.34, 0.84, 1.0);
uniform vec4 _DSFog = vec4(0.70, 0.67, 0.59, 1.0);
uniform vec4 _DSSunDir = vec4(0.40, 0.70, -0.50, 1.0);
uniform vec4 _DSSunColor = vec4(1.0, 0.94, 0.80, 1.0);
uniform vec4 _DSMoonDir = vec4(-0.40, -0.70, 0.50, 0.0);
uniform vec4 _DSCloud = vec4(0.95, 0.93, 0.90, 0.27);
uniform vec4 _DSParams = vec4(0.0, 0.0, 0.0, 1.0); // x: stars, y: time, z: twilight, w: visibility
uniform float _DSSunGlow = 1.0;

float Hash3(vec3 p) {
	p = fract(p * 0.3183099 + 0.1);
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float Noise3(vec3 x) {
	vec3 i = floor(x);
	vec3 f = fract(x);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(mix(Hash3(i + vec3(0.0, 0.0, 0.0)), Hash3(i + vec3(1.0, 0.0, 0.0)), f.x),
			mix(Hash3(i + vec3(0.0, 1.0, 0.0)), Hash3(i + vec3(1.0, 1.0, 0.0)), f.x), f.y),
		mix(mix(Hash3(i + vec3(0.0, 0.0, 1.0)), Hash3(i + vec3(1.0, 0.0, 1.0)), f.x),
			mix(Hash3(i + vec3(0.0, 1.0, 1.0)), Hash3(i + vec3(1.0, 1.0, 1.0)), f.x), f.y),
		f.z
	);
}

float Fbm3(vec3 p) {
	float s = 0.0;
	float a = 0.5;
	for (int k = 0; k < 4; k++) {
		s += Noise3(p) * a;
		p = p * 2.07 + 11.3;
		a *= 0.5;
	}
	return s;
}

float CloudField(vec2 uv, vec2 w) {
	return Fbm3(vec3(uv * 0.45 + w, 3.0)) * 0.66 + Fbm3(vec3(uv * 1.53 + w * 1.6, 8.0)) * 0.34;
}

void sky() {
	vec3 d = normalize(EYEDIR);
	float h = d.y;
	float t = clamp(h, 0.0, 1.0);
	float vis = _DSParams.w;
	float time_s = _DSParams.y > 0.001 ? _DSParams.y : TIME;

	// Exponential horizon -> zenith gradient + horizon/ground fog blend
	float g = 1.0 - exp(-t * 3.0);
	vec3 col = mix(_DSHorizon.rgb, _DSZenith.rgb, pow(g, 1.15));
	col = mix(col, _DSFog.rgb, exp(-t * 9.0));
	col = mix(col, _DSFog.rgb, clamp(-h * 6.0, 0.0, 1.0));

	// Sun halo & twilight glow
	vec3 sdir = normalize(_DSSunDir.xyz);
	float sd = dot(d, sdir);
	float sdp = clamp(sd, 0.0, 1.0);
	float hiSun = clamp(sdir.y * 2.2, 0.0, 1.0);
	float haloW = (pow(sdp, mix(5.0, 9.0, hiSun)) * 0.50 + pow(sdp, 36.0) * 0.40) * _DSSunDir.w * (0.35 + 0.65 * vis) * _DSSunGlow;
	float sunCore = pow(sdp, 220.0) * 1.2 + smoothstep(0.99965, 0.99985, sd) * 14.0;
	col = mix(col, _DSSunColor.rgb, clamp(haloW, 0.0, 1.0));
	col += _DSSunColor.rgb * pow(sdp, 2.0) * exp(-t * 7.0) * _DSParams.z * 0.45 * vis * _DSSunGlow;

	// Crepuscular sun beams (<60 deg around sun, sd > 0.50)
	if (sd > 0.50 && _DSSunDir.w > 0.01) {
		vec3 sT = normalize(cross(sdir, vec3(0.0, 1.0, 0.0)) + vec3(1e-5, 0.0, 0.0));
		vec3 sB = cross(sdir, sT);
		vec3 rel = d - sdir * sd;
		vec2 u2 = vec2(dot(rel, sT), dot(rel, sB));
		vec2 dir2 = u2 / (length(u2) + 1e-5);
		float tt = time_s * 0.01;
		float b1 = Noise3(vec3(dir2 * 3.2 + vec2(5.0, 0.0), tt));
		float b2 = Noise3(vec3(dir2 * 8.5 + vec2(1.0, 9.0), tt * 1.7 + 4.0));
		float beams = smoothstep(0.42, 0.88, b1 * 0.6 + b2 * 0.4);
		float fall = pow(clamp((sd - 0.50) / 0.50, 0.0, 1.0), 2.0);
		float low = 1.0 - clamp(sdir.y * 1.6, 0.0, 1.0);
		col += _DSSunColor.rgb * (beams * fall * (0.035 + 0.15 * low) * _DSSunDir.w * (0.35 + 0.65 * vis) * _DSSunGlow);
	}

	// Distant mountain ridge silhouettes (ridgeFar / ridgeNear) occluding low sun
	vec2 circ = normalize(d.xz + vec2(1e-5, 0.0));
	float r1 = Fbm3(vec3(circ * 2.2, 4.0));
	float r2 = Fbm3(vec3(circ * 4.6, 11.0));
	float ridgeFar = 0.018 + 0.085 * pow(clamp(r1 * 1.25 - 0.18, 0.0, 1.0), 1.5);
	float ridgeNear = 0.004 + 0.045 * pow(clamp(r2 * 1.25 - 0.20, 0.0, 1.0), 1.4);
	float base = smoothstep(-0.05, 0.0, h);
	vec3 mFar = mix(_DSFog.rgb, _DSZenith.rgb * 0.8, 0.42);
	vec3 mNear = mix(_DSFog.rgb, _DSZenith.rgb * 0.6, 0.55);
	float farMask = smoothstep(ridgeFar + 0.0015, ridgeFar - 0.0015, h);
	float nearMask = smoothstep(ridgeNear + 0.0015, ridgeNear - 0.0015, h);
	col = mix(col, mFar, farMask * base * 0.80 * vis);
	col = mix(col, mNear, nearMask * base * 0.85 * vis);
	float occl = max(farMask, nearMask);

	// Moon
	vec3 mdir = normalize(_DSMoonDir.xyz);
	float md = dot(d, mdir);
	float moon = smoothstep(0.99950, 0.99968, md);
	col += vec3(0.78, 0.85, 1.0) * (moon * 2.6 + pow(clamp(md, 0.0, 1.0), 120.0) * 0.10) * _DSMoonDir.w;

	// 3D star cells
	if (_DSParams.x > 0.02) {
		vec3 sp = d * 190.0;
		vec3 cell = floor(sp);
		float r = Hash3(cell);
		vec3 jitter = vec3(Hash3(cell + 3.1), Hash3(cell + 7.7), Hash3(cell + 9.3)) - 0.5;
		float dist = length(fract(sp) - 0.5 - jitter * 0.45);
		float core = clamp(1.0 - dist * 2.6, 0.0, 1.0);
		float star = step(0.9962, r) * core * core * (0.45 + 0.55 * Hash3(cell + 1.9)) * (0.78 + 0.22 * sin(time_s * 2.0 + r * 60.0));
		col += vec3(0.9, 0.93, 1.0) * star * _DSParams.x * clamp(h * 4.0 + 0.2, 0.0, 1.0) * 1.6;
	}

	// Milky Way band + dust lanes + faint star veil
	if (_DSParams.x > 0.02 && h > -0.05) {
		vec3 galN = normalize(vec3(0.35, 0.62, -0.70));
		float gb = dot(d, galN);
		float band = exp(-gb * gb / 0.022);
		if (band > 0.01) {
			vec3 gA = normalize(cross(galN, vec3(0.0, 1.0, 0.0)));
			vec3 gB = cross(galN, gA);
			vec2 gp = vec2(dot(d, gA), dot(d, gB));
			float along = atan(gp.y, gp.x);
			float bulge = 0.50 + 0.50 * exp(-pow(along - 0.6, 2.0) * 1.2);
			float cloudN = Fbm3(vec3(gp * 3.0 + 3.0, 17.0));
			float lane = smoothstep(0.42, 0.70, Fbm3(vec3(gp * 7.0 + 1.0, 31.0)));
			float mw = band * bulge * (0.35 + 0.65 * cloudN) * (1.0 - 0.7 * lane);
			vec3 sp2 = d * 420.0;
			vec3 cell2 = floor(sp2);
			float tiny = step(0.93, Hash3(cell2 + 5.5)) * pow(clamp(1.0 - length(fract(sp2) - 0.5) * 3.0, 0.0, 1.0), 2.0);
			float vis2 = _DSParams.x * clamp(h * 3.0 + 0.15, 0.0, 1.0) * (1.0 - 0.5 * _DSMoonDir.w);
			col += vec3(0.50, 0.58, 0.82) * mw * 0.28 * vis2;
			col += vec3(0.85, 0.90, 1.0) * tiny * band * (1.0 - 0.6 * lane) * 0.8 * vis2;
		}
	}

	// Cumulus cloud deck (thickness + sun-facing silver lining) + high streaky cirrus
	float cover = 0.0;
	if (h > 0.005) {
		vec2 w = vec2(time_s * 0.004, time_s * 0.0016);
		vec2 cuv = d.xz / (h + 0.10);
		float centre = 0.69 - _DSCloud.a * 0.62;
		float f0 = CloudField(cuv, w);
		float er = Noise3(vec3(cuv * 4.05 + w * 2.2, 14.0)) - 0.5;
		float body = f0 + er * 0.09;
		float dens = smoothstep(centre - 0.05, centre + 0.07, body);
		float fadeH = smoothstep(0.0, 0.16, h);
		if (dens > 0.003) {
			vec2 toSun = normalize(sdir.xz + vec2(1e-4, 0.0));
			float thick = clamp((body - centre) / 0.22, 0.0, 1.0);
			float f1 = CloudField(cuv + toSun * 0.06, w);
			float f2 = CloudField(cuv + toSun * 0.16, w);
			float lit = clamp(0.60 + (f0 - f1) * 6.0 + (f0 - f2) * 2.5, 0.0, 1.0);
			vec3 shadowCol = mix(_DSCloud.rgb * 0.46, _DSZenith.rgb * 0.95 + _DSCloud.rgb * 0.15, 0.35);
			float k = clamp(lit * (1.0 - 0.55 * thick) + 0.33 * (1.0 - thick), 0.0, 1.0);
			vec3 cc = mix(shadowCol, _DSCloud.rgb * 1.04, k);
			cc += _DSSunColor.rgb * (pow(sdp, 6.0) * (1.0 - thick) * 0.9 + pow(sdp, 8.0) * 0.30 * (1.0 - dens * 0.5)) * _DSSunDir.w;
			col = mix(col, cc, dens * fadeH * 0.92);
			cover = dens * fadeH;
		}
		vec2 cu2 = d.xz / (h + 0.45) * vec2(0.35, 2.4) + w * 0.5;
		float cirrus = smoothstep(0.50, 0.78, Fbm3(vec3(cu2, 21.0))) * smoothstep(0.02, 0.25, h) * (1.0 - 0.6 * _DSCloud.a);
		col = mix(col, mix(_DSCloud.rgb, col, 0.35), cirrus * 0.22 * vis);
	}

	col += _DSSunColor.rgb * (sunCore * _DSSunDir.w * vis * (1.0 - 0.85 * cover) * (1.0 - occl));
	COLOR = col;
}
