shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// The surfaces of the buildings of the desert (Scripts/Facades/FacadeKit.cs), lit like Unity's URP Lit with a mask map
// (r metal, g occlusion, a smoothness). UV are metres, as Unity writes them (v goes up); one repeat is _Tile metres.

uniform vec3 _Tint = vec3(1.0);                 // linear, may exceed 1
uniform sampler2D _Base : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D _Normal : hint_default_transparent, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D _Mask : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float _Tile = 1.0;
uniform float _Metallic = 0.0;
uniform float _Smooth = 0.2;
uniform bool _UseNormal = false;
uniform bool _UseMask = false;
uniform vec3 _Emission = vec3(0.0);             // linear
uniform vec3 _EmissionByBase = vec3(0.0);       // linear: the picture itself glows (stained glass)

void fragment() {
	vec2 uv = UV / max(_Tile, 0.001);
	vec2 image = vec2(uv.x, -uv.y);             // Unity's images are read from the bottom row
	ALBEDO = texture(_Base, image).rgb * _Tint;
	float metal = _Metallic;
	float smoothness = _Smooth;
	if (_UseMask) {
		vec4 mask = texture(_Mask, image);
		metal = mask.r;
		smoothness = mask.a;
		AO = mask.g;
	}
	METALLIC = metal;
	ROUGHNESS = clamp(1.0 - smoothness, 0.04, 1.0);
	SPECULAR = 0.5;
	EMISSION = _Emission + texture(_Base, image).rgb * _EmissionByBase;
	if (_UseNormal) {
		vec3 n = vec3(texture(_Normal, image).rg * 2.0 - 1.0, 0.0);
		n.z = sqrt(max(0.0, 1.0 - dot(n.xy, n.xy)));
		// a tangent frame from the metres themselves: these meshes carry none
		vec3 dp1 = dFdx(VERTEX);
		vec3 dp2 = dFdy(VERTEX);
		vec2 duv1 = dFdx(uv);
		vec2 duv2 = dFdy(uv);
		vec3 dp2perp = cross(dp2, NORMAL);
		vec3 dp1perp = cross(NORMAL, dp1);
		vec3 t = dp2perp * duv1.x + dp1perp * duv2.x;
		vec3 b = dp2perp * duv1.y + dp1perp * duv2.y;
		float len = max(dot(t, t), dot(b, b));
		if (len > 1e-12) {
			float inv = inversesqrt(len);
			NORMAL = normalize(mat3(t * inv, b * inv, NORMAL) * n);
		}
	}
}
