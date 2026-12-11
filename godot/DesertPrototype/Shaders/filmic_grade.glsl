#[compute]
#version 450

// Develops the linear HDR scene in place, before Godot's post processing (FilmicGradeEffect):
// vignette, exposure, contrast around mid grey in ACEScc, colour filter, split toning, saturation and the
// ACES filmic curve (RRT and ODT fit, no exposure bias). Out comes a display-linear image in [0, 1].

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(rgba16f, set = 0, binding = 0) uniform image2D color_image;

layout(push_constant, std430) uniform Params {
	vec2 raster_size;
	vec2 pad;
	vec4 tone;        // x exposure multiplier, y contrast multiplier, z saturation multiplier, w split balance (-1..1)
	vec4 filter_vig;  // rgb colour filter (linear), a vignette intensity (0..1)
	vec4 shadows;     // rgb split toning shadows (gamma), a vignette smoothness
	vec4 highlights;  // rgb split toning highlights (gamma)
} p;

// the matrices are written row by row as in the ACES tables: apply them as v * M
const mat3 SRGB_2_AP0 = mat3(
		0.4397010, 0.3829780, 0.1773350,
		0.0897923, 0.8134230, 0.0967616,
		0.0175440, 0.1115440, 0.8707040);
const mat3 AP0_2_AP1 = mat3(
		1.4514393161, -0.2365107469, -0.2149285693,
		-0.0765537734, 1.1762296998, -0.0996759264,
		0.0083161484, -0.0060324498, 0.9977163014);
const mat3 AP1_2_AP0 = mat3(
		0.6954522414, 0.1406786965, 0.1638690622,
		0.0447945634, 0.8596711185, 0.0955343182,
		-0.0055258826, 0.0040252103, 1.0015006723);
const mat3 AP1_2_XYZ = mat3(
		0.6624541811, 0.1340042065, 0.1561876870,
		0.2722287168, 0.6740817658, 0.0536895174,
		-0.0055746495, 0.0040607335, 1.0103391003);
const mat3 XYZ_2_AP1 = mat3(
		1.6410233797, -0.3248032942, -0.2364246952,
		-0.6636628587, 1.6153315917, 0.0167563477,
		0.0117218943, -0.0082844420, 0.9883948585);
const mat3 XYZ_2_REC709 = mat3(
		3.2409699419, -1.5373831776, -0.4986107603,
		-0.9692436363, 1.8759675015, 0.0415550574,
		0.0556300797, -0.2039769589, 1.0569715142);
const mat3 D60_2_D65 = mat3(
		0.98722400, -0.00611327, 0.0159533,
		-0.00759836, 1.00186000, 0.0053302,
		0.00307257, -0.00509595, 1.0816800);
const vec3 AP1_RGB2Y = vec3(0.272229, 0.674082, 0.0536895);
const float ACESCC_MIDGRAY = 0.4135884;

vec3 to_acescc(vec3 x) {
	x = max(x, vec3(0.0));
	vec3 low = (log2(vec3(0.00001525878) + x * 0.5) + 9.72) / 17.52;
	vec3 high = (log2(max(x, vec3(1e-10))) + 9.72) / 17.52;
	return mix(high, low, vec3(lessThan(x, vec3(0.00003051757))));
}

vec3 from_acescc(vec3 x) {
	vec3 low = (exp2(x * 17.52 - 9.72) - exp2(-16.0)) * 2.0;
	vec3 high = exp2(x * 17.52 - 9.72);
	return mix(high, low, vec3(lessThan(x, vec3(-0.3013698630))));
}

vec3 soft_light(vec3 base, vec3 blend) {
	vec3 r1 = 2.0 * base * blend + base * base * (1.0 - 2.0 * blend);
	vec3 r2 = sqrt(base) * (2.0 * blend - 1.0) + 2.0 * base * (1.0 - blend);
	return mix(r1, r2, step(vec3(0.5), blend));
}

vec3 aces_tonemap(vec3 aces) {
	// glow module
	float mi = min(min(aces.r, aces.g), aces.b);
	float ma = max(max(aces.r, aces.g), aces.b);
	float saturation = (max(ma, 1e-4) - max(mi, 1e-4)) / max(ma, 1e-2);
	float chroma = sqrt(max(aces.b * (aces.b - aces.g) + aces.g * (aces.g - aces.r) + aces.r * (aces.r - aces.b), 0.0));
	float yc = (aces.b + aces.g + aces.r + 1.75 * chroma) / 3.0;
	float sx = (saturation - 0.4) / 0.2;
	float t = max(1.0 - abs(sx / 2.0), 0.0);
	float s = (1.0 + sign(sx) * (1.0 - t * t)) / 2.0;
	float gain = 0.05 * s;
	float glow = yc <= 2.0 / 3.0 * 0.08 ? gain : (yc >= 2.0 * 0.08 ? 0.0 : gain * (0.08 / yc - 0.5));
	aces *= 1.0 + glow;
	// red modifier
	float hue = (aces.r == aces.g && aces.g == aces.b) ? 0.0 : degrees(atan(sqrt(3.0) * (aces.g - aces.b), 2.0 * aces.r - aces.g - aces.b));
	if (hue < 0.0) hue += 360.0;
	if (hue > 180.0) hue -= 360.0;
	float w = smoothstep(0.0, 1.0, 1.0 - abs(2.0 * hue / 135.0));
	w *= w;
	aces.r += w * saturation * (0.03 - aces.r) * (1.0 - 0.82);
	// rendering space, global desaturation, curve
	vec3 cg = max(aces * AP0_2_AP1, vec3(0.0));
	cg = mix(vec3(dot(cg, AP1_RGB2Y)), cg, 0.96);
	vec3 post = (cg * (cg + 0.0245786) - 0.000090537) / (cg * (0.983729 * cg + 0.4329510) + 0.238081);
	// dim surround
	vec3 xyz = post * AP1_2_XYZ;
	float div = max(xyz.x + xyz.y + xyz.z, 1e-4);
	vec2 xy = xyz.xy / div;
	float yy = pow(max(xyz.y, 0.0), 0.9811);
	float m = yy / max(xy.y, 1e-4);
	xyz = vec3(xy.x * m, yy, (1.0 - xy.x - xy.y) * m);
	vec3 cv = xyz * XYZ_2_AP1;
	cv = mix(vec3(dot(cv, AP1_RGB2Y)), cv, 0.93);
	return ((cv * AP1_2_XYZ) * D60_2_D65) * XYZ_2_REC709;
}

void main() {
	ivec2 pixel = ivec2(gl_GlobalInvocationID.xy);
	if (pixel.x >= int(p.raster_size.x) || pixel.y >= int(p.raster_size.y))
		return;
	vec4 source = imageLoad(color_image, pixel);
	vec3 col = max(source.rgb, vec3(0.0));

	// vignette on the scene, then exposure
	vec2 uv = (vec2(pixel) + 0.5) / p.raster_size;
	vec2 d = abs(uv - 0.5) * (p.filter_vig.a * 3.0);
	col *= pow(clamp(1.0 - dot(d, d), 0.0, 1.0), max(p.shadows.a * 5.0, 1e-3));
	col = min(col * p.tone.x, vec3(58.85));

	// contrast in log, colour filter
	vec3 cc = to_acescc(col * SRGB_2_AP0);
	cc = (cc - ACESCC_MIDGRAY) * p.tone.y + ACESCC_MIDGRAY;
	col = from_acescc(cc) * AP0_2_AP1;
	col = max(col * p.filter_vig.rgb, vec3(0.0));

	// split toning, in gamma space
	vec3 gam = pow(col, vec3(1.0 / 2.2));
	float luma = clamp(dot(clamp(gam, 0.0, 1.0), AP1_RGB2Y) + p.tone.w, 0.0, 1.0);
	gam = soft_light(gam, mix(vec3(0.5), p.shadows.rgb, 1.0 - luma));
	gam = soft_light(gam, mix(vec3(0.5), p.highlights.rgb, luma));
	col = pow(max(gam, vec3(0.0)), vec3(2.2));

	// saturation, then the filmic curve
	float y = dot(col, AP1_RGB2Y);
	col = max(vec3(y) + (col - vec3(y)) * p.tone.z, vec3(0.0));
	col = aces_tonemap(col * AP1_2_AP0);

	imageStore(color_image, pixel, vec4(clamp(col, 0.0, 1.0), source.a));
}
