using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    public enum AtmosphereMaterialRole
    {
        All = 0,
        Terrain = 1,
        Sky = 2,
        Lake = 3,
        Underwater = 4,
        Prop = 5,
        Track = 6,
        Print = 7
    }

    public struct AtmosphereUniformState
    {
        public Vector4 Horizon;
        public Vector4 Zenith;
        public Vector4 Fog;
        public Vector4 SunDir;
        public Vector4 SunColor;
        public Vector4 MoonDir;
        public Vector4 Cloud;
        public Vector4 CloudShadow;
        public Vector4 Params;
        public float SunGlow;
        public float Night;
        public float Wind;
        public float FogDensity;
        public float LakeRefraction;
        public Vector4 Lake0;
        public Vector4 Lake1;
        public Vector4 LakeLevels;
        public int LakeCount;
        /// <summary>The fog on the surfaces, linear (the environment's fog, for shaders that write FOG themselves).
        /// <see cref="Fog"/> stays the haze of the sky's horizon.</summary>
        public Vector3 SceneFog;
    }

    /// <summary>
    /// Reusable Godot 4 materials supporting real PBR textures (albedo + normal map),
    /// triplanar mapping, procedural terrain/prop/water/underwater/track/print/grade shaders,
    /// and synchronized atmospheric shader uniform updates.
    /// </summary>
    public static class ProceduralMaterials
    {
        private readonly struct RegisteredMat
        {
            public readonly WeakReference<ShaderMaterial> Ref;
            public readonly AtmosphereMaterialRole Role;

            public RegisteredMat(ShaderMaterial mat, AtmosphereMaterialRole role)
            {
                Ref = new WeakReference<ShaderMaterial>(mat);
                Role = role;
            }
        }

        private static readonly object RegistryLock = new();
        private static readonly List<RegisteredMat> Registered = new();

        public static void RegisterAtmosphereMaterial(ShaderMaterial mat, AtmosphereMaterialRole role = AtmosphereMaterialRole.All)
        {
            if (mat == null) return;
            lock (RegistryLock)
            {
                for (int i = Registered.Count - 1; i >= 0; i--)
                {
                    if (!Registered[i].Ref.TryGetTarget(out ShaderMaterial existing))
                    {
                        Registered.RemoveAt(i);
                        continue;
                    }
                    if (ReferenceEquals(existing, mat))
                        return;
                }
                Registered.Add(new RegisteredMat(mat, role));
            }
        }

        public static void ApplyAtmosphereToAll(in AtmosphereUniformState state)
        {
            List<RegisteredMat> snapshot;
            lock (RegistryLock)
            {
                for (int i = Registered.Count - 1; i >= 0; i--)
                {
                    if (!Registered[i].Ref.TryGetTarget(out _))
                        Registered.RemoveAt(i);
                }
                if (Registered.Count == 0) return;
                snapshot = new List<RegisteredMat>(Registered);
            }

            for (int i = 0; i < snapshot.Count; i++)
            {
                if (snapshot[i].Ref.TryGetTarget(out ShaderMaterial mat) && GodotObject.IsInstanceValid(mat))
                    ApplyAtmosphereToMaterial(mat, snapshot[i].Role, state);
            }
        }

        // the uniforms' names, made once: a string passed to SetShaderParameter becomes a new StringName on every call
        private static readonly StringName UDSCloud = "_DSCloud";
        private static readonly StringName UDSCloudShadow = "_DSCloudShadow";
        private static readonly StringName UDSFog = "_DSFog";
        private static readonly StringName UDSFogDensity = "_DSFogDensity";
        private static readonly StringName UDSHorizon = "_DSHorizon";
        private static readonly StringName UDSLakeCount = "_DSLakeCount";
        private static readonly StringName UDSLakeLevels = "_DSLakeLevels";
        private static readonly StringName UDSLakes = "_DSLakes";
        private static readonly StringName UDSMoonDir = "_DSMoonDir";
        private static readonly StringName UDSNight = "_DSNight";
        private static readonly StringName UDSParams = "_DSParams";
        private static readonly StringName UDSSceneFog = "_DSSceneFog";
        private static readonly StringName UDSSunColor = "_DSSunColor";
        private static readonly StringName UDSSunDir = "_DSSunDir";
        private static readonly StringName UDSSunGlow = "_DSSunGlow";
        private static readonly StringName UDSWind = "_DSWind";
        private static readonly StringName UDSZenith = "_DSZenith";
        private static readonly StringName UDesertLakeRefraction = "_DesertLakeRefraction";

        private static Godot.Collections.Array<Vector4> _lakes;
        private static Vector4 _lake0, _lake1;

        /// <summary>The two lakes as the terrain's uniform array, the same array while they stay where they are.</summary>
        private static Godot.Collections.Array<Vector4> LakesOf(in AtmosphereUniformState s)
        {
            if (_lakes == null || s.Lake0 != _lake0 || s.Lake1 != _lake1)
            {
                _lake0 = s.Lake0;
                _lake1 = s.Lake1;
                _lakes = new Godot.Collections.Array<Vector4> { s.Lake0, s.Lake1 };
            }
            return _lakes;
        }

        public static void ApplyAtmosphereToMaterial(
            ShaderMaterial mat,
            AtmosphereMaterialRole role,
            in AtmosphereUniformState s)
        {
            if (mat == null) return;

            switch (role)
            {
                case AtmosphereMaterialRole.Sky:
                    mat.SetShaderParameter(UDSHorizon, s.Horizon);
                    mat.SetShaderParameter(UDSZenith, s.Zenith);
                    mat.SetShaderParameter(UDSFog, s.Fog);
                    mat.SetShaderParameter(UDSSunDir, s.SunDir);
                    mat.SetShaderParameter(UDSSunColor, s.SunColor);
                    mat.SetShaderParameter(UDSMoonDir, s.MoonDir);
                    mat.SetShaderParameter(UDSCloud, s.Cloud);
                    mat.SetShaderParameter(UDSParams, s.Params);
                    mat.SetShaderParameter(UDSSunGlow, s.SunGlow);
                    break;

                case AtmosphereMaterialRole.Terrain:
                    mat.SetShaderParameter(UDSHorizon, s.Horizon);
                    mat.SetShaderParameter(UDSZenith, s.Zenith);
                    mat.SetShaderParameter(UDSFog, s.Fog);
                    mat.SetShaderParameter(UDSSunDir, s.SunDir);
                    mat.SetShaderParameter(UDSSunColor, s.SunColor);
                    mat.SetShaderParameter(UDSMoonDir, s.MoonDir);
                    mat.SetShaderParameter(UDSCloud, s.Cloud);
                    mat.SetShaderParameter(UDSCloudShadow, s.CloudShadow);
                    mat.SetShaderParameter(UDSParams, s.Params);
                    mat.SetShaderParameter(UDSSunGlow, s.SunGlow);
                    mat.SetShaderParameter(UDSNight, s.Night);
                    mat.SetShaderParameter(UDSFogDensity, s.FogDensity);
                    mat.SetShaderParameter(UDSSceneFog, s.SceneFog);
                    mat.SetShaderParameter(UDSLakes, LakesOf(s));
                    mat.SetShaderParameter(UDSLakeLevels, s.LakeLevels);
                    mat.SetShaderParameter(UDSLakeCount, s.LakeCount);
                    break;

                case AtmosphereMaterialRole.Lake:
                    mat.SetShaderParameter(UDSHorizon, s.Horizon);
                    mat.SetShaderParameter(UDSZenith, s.Zenith);
                    mat.SetShaderParameter(UDSFog, s.Fog);
                    mat.SetShaderParameter(UDSSunDir, s.SunDir);
                    mat.SetShaderParameter(UDSSunColor, s.SunColor);
                    mat.SetShaderParameter(UDSMoonDir, s.MoonDir);
                    mat.SetShaderParameter(UDSCloud, s.Cloud);
                    mat.SetShaderParameter(UDSParams, s.Params);
                    mat.SetShaderParameter(UDSNight, s.Night);
                    mat.SetShaderParameter(UDSWind, s.Wind);
                    mat.SetShaderParameter(UDesertLakeRefraction, s.LakeRefraction);
                    break;

                case AtmosphereMaterialRole.Underwater:
                    mat.SetShaderParameter(UDSSunDir, s.SunDir);
                    mat.SetShaderParameter(UDSSunColor, s.SunColor);
                    mat.SetShaderParameter(UDSParams, s.Params);
                    mat.SetShaderParameter(UDSNight, s.Night);
                    break;

                case AtmosphereMaterialRole.Prop:
                    mat.SetShaderParameter(UDSWind, s.Wind);
                    mat.SetShaderParameter(UDSNight, s.Night);
                    mat.SetShaderParameter(UDSCloudShadow, s.CloudShadow);
                    mat.SetShaderParameter(UDSSunDir, s.SunDir);
                    mat.SetShaderParameter(UDSSunColor, s.SunColor);
                    mat.SetShaderParameter(UDSFog, s.Fog);
                    mat.SetShaderParameter(UDSFogDensity, s.FogDensity);
                    mat.SetShaderParameter(UDSSceneFog, s.SceneFog);
                    mat.SetShaderParameter(UDSParams, s.Params);
                    break;

                case AtmosphereMaterialRole.Track:
                case AtmosphereMaterialRole.Print:
                    mat.SetShaderParameter(UDSSunDir, s.SunDir);
                    break;

                default:
                    mat.SetShaderParameter(UDSHorizon, s.Horizon);
                    mat.SetShaderParameter(UDSZenith, s.Zenith);
                    mat.SetShaderParameter(UDSFog, s.Fog);
                    mat.SetShaderParameter(UDSSunDir, s.SunDir);
                    mat.SetShaderParameter(UDSSunColor, s.SunColor);
                    mat.SetShaderParameter(UDSMoonDir, s.MoonDir);
                    mat.SetShaderParameter(UDSCloud, s.Cloud);
                    mat.SetShaderParameter(UDSCloudShadow, s.CloudShadow);
                    mat.SetShaderParameter(UDSParams, s.Params);
                    mat.SetShaderParameter(UDSSunGlow, s.SunGlow);
                    mat.SetShaderParameter(UDSNight, s.Night);
                    mat.SetShaderParameter(UDSWind, s.Wind);
                    mat.SetShaderParameter(UDSFogDensity, s.FogDensity);
                    mat.SetShaderParameter(UDSSceneFog, s.SceneFog);
                    mat.SetShaderParameter(UDesertLakeRefraction, s.LakeRefraction);
                    break;
            }
        }

        public static Material CreateTriplanarPbr(
            string albedoResPath,
            string normalResPath = "",
            float uvScale = 0.25f,
            float roughness = 0.88f,
            bool multiplyVertexColor = true)
        {
            var mat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = multiplyVertexColor,
                Roughness = roughness,
                Metallic = 0.0f,
                Uv1Triplanar = true,
                Uv1WorldTriplanar = true,
                Uv1Scale = new Vector3(uvScale, uvScale, uvScale),
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            };

            if (!string.IsNullOrEmpty(albedoResPath) && ResourceLoader.Exists(albedoResPath))
                mat.AlbedoTexture = AssetLoader.Load<Texture2D>(albedoResPath);

            if (!string.IsNullOrEmpty(normalResPath) && ResourceLoader.Exists(normalResPath))
            {
                mat.NormalEnabled = true;
                mat.NormalTexture = AssetLoader.Load<Texture2D>(normalResPath);
                mat.NormalScale = 0.85f;
            }

            return mat;
        }

        public static ShaderMaterial CreateDesertSand(Shader shader = null)
        {
            shader ??= LoadShaderIfExists("res://Shaders/desert_sand.gdshader");
            if (shader != null)
            {
                var mat = new ShaderMaterial { Shader = shader };
                RegisterAtmosphereMaterial(mat, AtmosphereMaterialRole.Terrain);
                return mat;
            }

            var fallback = new Shader
            {
                Code = @"
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

varying vec3 v_world_pos;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
    float ripple = sin(v_world_pos.x * 1.4 + sin(v_world_pos.z * 0.35) * 2.0) * 0.5 + 0.5;
    float grain = fract(sin(dot(floor(v_world_pos.xz * 6.0), vec2(12.9898, 78.233))) * 43758.5453);
    vec3 col = COLOR.rgb * (0.94 + ripple * 0.08 + (grain - 0.5) * 0.05);
    ALBEDO = col;
    ROUGHNESS = 0.88 + ripple * 0.08;
    METALLIC = 0.0;
}
"
            };
            return new ShaderMaterial { Shader = fallback };
        }

        public static ShaderMaterial CreateIslandRock(Shader shader = null)
        {
            shader ??= LoadShaderIfExists("res://Shaders/desert_prop.gdshader");
            if (shader != null)
            {
                return CreateProp(
                    shader,
                    smooth: 0f,
                    fixedBrightness: true,
                    detailScale: 0.07f,
                    paving: 1f,
                    fogFloor: 0.45f,
                    fogMul: 0.4f,
                    bounce: 0.42f,
                    cliff: 1f,
                    nightGlow: 0f,
                    windSway: false);
            }

            var fallback = new Shader
            {
                Code = @"
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

varying vec3 v_world_pos;
varying vec3 v_world_nrm;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_world_nrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
    float strata = sin(v_world_pos.y * 0.85 + sin(v_world_pos.x * 0.12) * 1.5) * 0.5 + 0.5;
    float crack = sin(v_world_pos.x * 0.55 - v_world_pos.z * 0.48) * 0.5 + 0.5;
    float is_deck = smoothstep(0.65, 0.92, v_world_nrm.y);
    float slab_x = step(0.04, fract(v_world_pos.x * 0.55));
    float slab_z = step(0.04, fract(v_world_pos.z * 0.80 + floor(v_world_pos.x * 0.55) * 0.5));
    float slab_var = fract(sin(dot(floor(v_world_pos.xz * 0.55), vec2(12.9898, 78.233))) * 43758.5453);
    vec3 deck_col = vec3(0.46, 0.41, 0.34) * mix(0.84, 1.06, slab_var) * mix(0.72, 1.0, slab_x * slab_z);
    vec3 cliff_col = COLOR.rgb * mix(0.84, 1.14, strata) * mix(0.92, 1.04, crack);
    vec3 rock = mix(cliff_col, deck_col, is_deck);
    ALBEDO = rock;
    float cliff = 1.0 - max(v_world_nrm.y, 0.0);
    float underside = clamp(-v_world_nrm.y * 0.8 + cliff * 0.35, 0.0, 1.0);
    EMISSION = cliff_col * vec3(0.42, 0.31, 0.20) * underside * 0.52;
    ROUGHNESS = mix(0.90, 0.82, is_deck);
    METALLIC = 0.0;
}
"
            };
            return new ShaderMaterial { Shader = fallback };
        }

        public static ShaderMaterial CreateWater()
        {
            Shader shader = LoadShaderIfExists("res://Shaders/desert_lake.gdshader");
            if (shader != null)
                return CreateLakeWater(shader, useLocalRadius: true);

            var fallback = new Shader
            {
                Code = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_schlick_ggx;

varying vec3 v_world_pos;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float w1 = sin(v_world_pos.x * 0.42 + v_world_pos.z * 0.27 + TIME * 1.4);
    float w2 = cos(v_world_pos.x * 0.23 - v_world_pos.z * 0.51 + TIME * 1.1);
    VERTEX.y += (w1 + w2) * 0.035;
}

void fragment() {
    vec2 p = v_world_pos.xz;
    float r1 = sin(p.x * 0.65 + p.y * 0.41 + TIME * 1.5);
    float r2 = sin(p.x * -0.48 + p.y * 0.82 - TIME * 1.2);
    float r3 = cos(p.x * 1.15 - p.y * 0.73 + TIME * 1.9);
    float shimmer = (r1 + r2 + r3 * 0.5) * 0.2 + 0.5;
    ALBEDO = mix(vec3(0.08, 0.28, 0.38), vec3(0.16, 0.44, 0.52), clamp(shimmer, 0.0, 1.0));
    ALPHA = 0.84;
    ROUGHNESS = 0.08;
    METALLIC = 0.18;
}
"
            };
            return new ShaderMaterial { Shader = fallback };
        }

        public static ShaderMaterial CreateLakeWater(Shader shader = null, bool useLocalRadius = false)
        {
            shader ??= LoadShaderIfExists("res://Shaders/desert_lake.gdshader");
            if (shader == null) return CreateWater();

            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("_UseLocalRadius", useLocalRadius ? 1.0f : 0.0f);
            mat.SetShaderParameter("_DesertLakeRefraction", 1.0f);
            RegisterAtmosphereMaterial(mat, AtmosphereMaterialRole.Lake);
            return mat;
        }

        public static ShaderMaterial CreateUnderwaterOverlay(Shader shader = null)
        {
            shader ??= LoadShaderIfExists("res://Shaders/lake_underwater.gdshader");
            if (shader == null) return null;

            var mat = new ShaderMaterial
            {
                Shader = shader,
                RenderPriority = 90
            };
            RegisterAtmosphereMaterial(mat, AtmosphereMaterialRole.Underwater);
            return mat;
        }

        public static ShaderMaterial CreateProp(
            Shader shader = null,
            float smooth = 0.12f,
            bool fixedBrightness = false,
            float detailScale = 1f,
            float paving = 0f,
            float fogFloor = 0.45f,
            float fogMul = 1f,
            float bounce = 0f,
            float cliff = 0f,
            float nightGlow = 0f,
            bool windSway = true)
        {
            shader ??= LoadShaderIfExists("res://Shaders/desert_prop.gdshader");
            if (shader == null)
            {
                return new ShaderMaterial
                {
                    Shader = new Shader
                    {
                        Code = "shader_type spatial;\nvoid fragment() { ALBEDO = COLOR.rgb; ROUGHNESS = 0.88; }"
                    }
                };
            }

            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("_Smooth", smooth);
            mat.SetShaderParameter("_Fixed", fixedBrightness ? 1.0f : 0.0f);
            mat.SetShaderParameter("_DetailScale", detailScale);
            mat.SetShaderParameter("_Paving", paving);
            mat.SetShaderParameter("_FogFloor", fogFloor);
            mat.SetShaderParameter("_FogMul", fogMul);
            mat.SetShaderParameter("_Bounce", bounce);
            mat.SetShaderParameter("_Cliff", cliff);
            mat.SetShaderParameter("_NightGlow", nightGlow);
            mat.SetShaderParameter("_WindSway", windSway ? 1.0f : 0.0f);
            RegisterAtmosphereMaterial(mat, AtmosphereMaterialRole.Prop);
            return mat;
        }

        public static ShaderMaterial CreateTrack(Shader shader = null, bool remapUvX = false)
        {
            shader ??= LoadShaderIfExists("res://Shaders/desert_track.gdshader");
            if (shader == null) return null;

            var mat = new ShaderMaterial
            {
                Shader = shader,
                RenderPriority = 1
            };
            mat.SetShaderParameter("_RemapUvX", remapUvX ? 1.0f : 0.0f);
            RegisterAtmosphereMaterial(mat, AtmosphereMaterialRole.Track);
            return mat;
        }

        public static ShaderMaterial CreatePrint(Shader shader = null)
        {
            shader ??= LoadShaderIfExists("res://Shaders/desert_print.gdshader");
            if (shader == null) return null;

            var mat = new ShaderMaterial
            {
                Shader = shader,
                RenderPriority = 1
            };
            mat.SetShaderParameter("_Age", 0.0f);
            RegisterAtmosphereMaterial(mat, AtmosphereMaterialRole.Print);
            return mat;
        }

        public static ShaderMaterial CreateGradeOverlay(Shader shader = null)
        {
            shader ??= LoadShaderIfExists("res://Shaders/desert_grade.gdshader");
            if (shader == null) return null;
            return new ShaderMaterial { Shader = shader };
        }

        private static Shader LoadShaderIfExists(string resPath)
        {
            if (string.IsNullOrEmpty(resPath) || !ResourceLoader.Exists(resPath))
                return null;
            return AssetLoader.Load<Shader>(resPath);
        }
    }
}
