using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Hand grip pose coordinates parsed from Data/presa_{destra,sinistra}.json.
    /// Coordinates are in weapon-local metres.
    /// </summary>
    public sealed class HandGripPose
    {
        public string Id { get; init; } = "";
        public Vector3 Wrist { get; init; }
        public Vector3 Elbow { get; init; }
        public Vector3 Shoulder { get; init; }
        public Vector3 Palm { get; init; }
        public Vector3 Back { get; init; }
        public Vector3[] Fingers { get; init; } = Array.Empty<Vector3>();
        public Vector3[] Thumb { get; init; } = Array.Empty<Vector3>();
        public Vector3[] Trigger { get; init; } = Array.Empty<Vector3>();
    }

    /// <summary>
    /// Normalized 2D node placement triplets (x, y, radius in plate pixel coordinates)
    /// parsed from Grimori/tavole.json.
    /// </summary>
    public sealed class GrimoirePlateData
    {
        public string Book { get; init; } = "";
        public int Width { get; init; }
        public int Height { get; init; }
        public Vector3[] Outer { get; init; } = Array.Empty<Vector3>();
        public Vector3[] Inner { get; init; } = Array.Empty<Vector3>();
        public Vector3 Center { get; init; }
    }

    /// <summary>
    /// Reusable loader for exported .fbx/.glb/.tscn assets, PBR textures, and validated JSON data
    /// under res://assets/ with strict virtual-path validation and graceful fallbacks.
    /// </summary>
    public static class AssetLoader
    {
        public const int DefaultMaxJsonBytes = 8 * 1024 * 1024;
        public const int DefaultMaxJsonDepth = 64;

        /// <summary>
        /// Validate a Godot virtual resource path (requires res:// prefix, rejects backslashes,
        /// drive letters, null bytes, leading slashes after res://, and '.' / '..' traversal segments).
        /// Does not pass virtual res:// paths to System.IO.Path.GetFullPath.
        /// </summary>
        public static bool ValidateResPath(string resPath, out string normalized)
        {
            normalized = "";
            if (string.IsNullOrWhiteSpace(resPath)) return false;
            if (resPath.IndexOf('\\') >= 0 || resPath.IndexOf('\0') >= 0) return false;
            if (!resPath.StartsWith("res://", StringComparison.Ordinal)) return false;

            string rel = resPath.Substring(6);
            if (string.IsNullOrEmpty(rel) || rel.StartsWith("/", StringComparison.Ordinal)) return false;
            if (rel.IndexOf(':') >= 0) return false;

            string[] parts = rel.Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                string seg = parts[i];
                if (string.IsNullOrEmpty(seg) || seg == "." || seg == "..")
                    return false;
            }

            normalized = "res://" + string.Join("/", parts);
            return true;
        }

        // A resource read from C# gets a managed twin. Left to the garbage collector, its finalizer runs while the engine
        // is counting references to the same resource, and the engine logs "Handle is not initialized". So what is read
        // from files stays referenced here for as long as the game runs.
        private static readonly Dictionary<string, Resource> Loaded = new(StringComparer.Ordinal);
        private static readonly HashSet<Resource> Kept = new();
        private static readonly HashSet<string> KeptModels = new(StringComparer.Ordinal);

        /// <summary>When true (low-RAM machines), models with LOD1/LOD2 drop their heavy LOD0 meshes and PackedScenes are not pinned forever.</summary>
        public static bool PreferLowerDetail { get; set; }

        /// <summary>Explicitly disposes cached PackedScene handles on the main thread (safe against the GC finalizer race) so unloaded zones free RAM.</summary>
        public static void ReleasePackedScenes()
        {
            var keys = new List<string>();
            foreach (var kv in Loaded)
                if (kv.Value is PackedScene) keys.Add(kv.Key);
            foreach (string k in keys)
            {
                if (Loaded.Remove(k, out Resource res))
                    res?.Dispose();
            }
        }

        /// <summary>ResourceLoader.Load, once per path. Main thread only.</summary>
        public static T Load<T>(string resPath) where T : Resource
        {
            if (Loaded.TryGetValue(resPath, out Resource known) && known is T cached) return cached;
            T loaded = ResourceLoader.Load<T>(resPath);
            if (loaded != null) Loaded[resPath] = loaded;
            return loaded;
        }

        private static void KeepResources(Node node)
        {
            if (node is MeshInstance3D mi)
            {
                Mesh mesh = mi.Mesh;
                if (mesh != null && Kept.Add(mesh))
                    for (int s = 0; s < mesh.GetSurfaceCount(); s++) KeepMaterial(mesh.SurfaceGetMaterial(s));
                for (int s = 0; s < mi.GetSurfaceOverrideMaterialCount(); s++) KeepMaterial(mi.GetSurfaceOverrideMaterial(s));
                if (mi.Skin != null) Kept.Add(mi.Skin);
            }
            if (node is AnimationPlayer player)
                foreach (string name in player.GetAnimationList()) Kept.Add(player.GetAnimation(name));
            foreach (Node child in node.GetChildren()) KeepResources(child);
        }

        private static void KeepMaterial(Material material)
        {
            if (material == null || !Kept.Add(material) || material is not BaseMaterial3D surface) return;
            for (var slot = BaseMaterial3D.TextureParam.Albedo; slot < BaseMaterial3D.TextureParam.Max; slot++)
                if (surface.GetTexture(slot) is Texture2D texture) Kept.Add(texture);
        }

        /// <summary>Called with the path of every model instantiated here: for materials the model files do not carry.</summary>
        public static Action<string, Node3D> ModelDresser { get; set; }

        public static Node3D InstantiateOrFallback(
            string resPath,
            Func<Node3D> fallbackFactory,
            Material fallbackSurfaceMaterial = null)
        {
            if (ValidateResPath(resPath, out string safePath) && ResourceLoader.Exists(safePath))
            {
                PackedScene packed = PreferLowerDetail
                    ? ResourceLoader.Load<PackedScene>(safePath)
                    : Load<PackedScene>(safePath);
                if (packed != null)
                {
                    var inst = packed.Instantiate<Node3D>();
                    if (PreferLowerDetail) packed.Dispose();
                    if (inst != null)
                    {
                        // the first one of a model: its meshes and materials are shared by all the others
                        bool first = KeptModels.Add(safePath);
                        if (first) KeepResources(inst);
                        ModelDresser?.Invoke(safePath, inst);
                        if (first) KeepResources(inst);
                        if (fallbackSurfaceMaterial != null)
                            ApplyMaterialIfUntextured(inst, fallbackSurfaceMaterial);
                        ApplyDetailLevels(inst);
                        return inst;
                    }
                }
            }
            return fallbackFactory?.Invoke();
        }

        /// <summary>Meshes named *_LOD1_* and *_LOD2_* beside the full ones are the same thing with fewer triangles: one level
        /// is drawn at a time, by distance. The full one up to 5 times the size of the thing, the next up to 15, the last up
        /// to 100, then nothing. A model without those names stays as it is.</summary>
        private static void ApplyDetailLevels(Node3D model)
        {
            var found = Meshes(model);
            bool near = false, far = false;
            foreach (var (_, level, _) in found)
            {
                near |= level == 1;
                far |= level == 2;
            }
            if (!near || !far) return;
            float size = ModelBounds(model).GetLongestAxisSize();
            foreach (var (mesh, level, _) in found)
            {
                if (PreferLowerDetail && level == 0)
                {
                    mesh.QueueFree();
                    continue;
                }
                if (PreferLowerDetail)
                {
                    mesh.VisibilityRangeBegin = level == 1 ? 0f : size * 15f;
                    mesh.VisibilityRangeEnd = size * (level == 1 ? 15f : 80f);
                }
                else
                {
                    mesh.VisibilityRangeBegin = level == 0 ? 0f : size * (level == 1 ? 5f : 15f);
                    mesh.VisibilityRangeEnd = size * (level == 0 ? 5f : level == 1 ? 15f : 100f);
                }
            }
        }

        /// <summary>The box of a model's own meshes (not its lower detail copies), in the space of its root: where the root
        /// stands and how it is turned or scaled is not in it.</summary>
        public static Aabb ModelBounds(Node3D model)
        {
            Aabb whole = default;
            bool any = false;
            foreach (var (_, level, box) in Meshes(model))
            {
                if (level != 0) continue;
                whole = any ? whole.Merge(box) : box;
                any = true;
            }
            return whole;
        }

        private static List<(MeshInstance3D mesh, int level, Aabb box)> Meshes(Node3D model)
        {
            var found = new List<(MeshInstance3D mesh, int level, Aabb box)>();
            Collect(model, Transform3D.Identity);
            return found;

            void Collect(Node node, Transform3D parent)
            {
                Transform3D at = node is Node3D n && node != model ? parent * n.Transform : parent;
                if (node is MeshInstance3D mi && mi.Mesh != null)
                {
                    string name = mi.Name;
                    int level = name.Contains("_LOD2_") ? 2 : name.Contains("_LOD1_") ? 1 : 0;
                    found.Add((mi, level, at * mi.Mesh.GetAabb()));
                }
                foreach (Node child in node.GetChildren()) Collect(child, at);
            }
        }

        public static Texture2D LoadTextureOrNull(string resPath)
        {
            if (!ValidateResPath(resPath, out string safePath)) return null;
            if (!ResourceLoader.Exists(safePath)) return null;
            return Load<Texture2D>(safePath);
        }

        /// <summary>A PNG kept as .bytes, so that no importer touches it, with mipmaps; null when missing.</summary>
        public static Texture2D LoadPngBytesOrNull(string resPath)
        {
            if (!ValidateResPath(resPath, out string safePath) || !FileAccess.FileExists(safePath)) return null;
            var image = new Image();
            if (image.LoadPngFromBuffer(FileAccess.GetFileAsBytes(safePath)) != Error.Ok) return null;
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }

        public static Shader LoadShaderOrNull(string resPath)
        {
            if (!ValidateResPath(resPath, out string safePath)) return null;
            if (!ResourceLoader.Exists(safePath)) return null;
            return Load<Shader>(safePath);
        }

        public static StandardMaterial3D CreatePbrMaterial(
            string baseTexPath,
            string normalTexPath = null,
            string maskTexPath = null,
            float roughness = 0.82f,
            float metallic = 0f,
            float uvScale = 1f,
            bool triplanar = false)
        {
            var mat = new StandardMaterial3D
            {
                Roughness = roughness,
                Metallic = metallic,
                Uv1Scale = new Vector3(uvScale, uvScale, uvScale),
                Uv1Triplanar = triplanar
            };

            Texture2D albedo = LoadTextureOrNull(baseTexPath);
            if (albedo != null)
                mat.AlbedoTexture = albedo;

            Texture2D normal = LoadTextureOrNull(normalTexPath);
            if (normal != null)
            {
                mat.NormalEnabled = true;
                mat.NormalTexture = normal;
            }

            Texture2D mask = LoadTextureOrNull(maskTexPath);
            if (mask != null)
            {
                mat.RoughnessTexture = mask;
                mat.RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Green;
            }

            return mat;
        }

        public static void ApplyMaterialIfUntextured(Node node, Material fallbackMat)
        {
            if (node == null || fallbackMat == null) return;
            if (node is MeshInstance3D mi && mi.Mesh != null)
            {
                int surfCount = mi.Mesh.GetSurfaceCount();
                for (int s = 0; s < surfCount; s++)
                {
                    Material existing = mi.GetActiveMaterial(s);
                    bool needsMat = existing == null ||
                        (existing is StandardMaterial3D std && std.AlbedoTexture == null &&
                         std.AlbedoColor.IsEqualApprox(Colors.White));
                    if (needsMat)
                        mi.SetSurfaceOverrideMaterial(s, fallbackMat);
                }
            }
            foreach (Node child in node.GetChildren())
                ApplyMaterialIfUntextured(child, fallbackMat);
        }

        public static string LoadJsonText(string resPath, int maxBytes = DefaultMaxJsonBytes)
        {
            if (!ValidateResPath(resPath, out string safePath)) return null;
            if (!FileAccess.FileExists(safePath)) return null;
            using var file = FileAccess.Open(safePath, FileAccess.ModeFlags.Read);
            if (file == null) return null;
            ulong len = file.GetLength();
            if (len == 0 || len > (ulong)Math.Max(1, maxBytes)) return null;
            return file.GetAsText();
        }

        public static JsonDocument LoadJsonDocument(string resPath, int maxBytes = DefaultMaxJsonBytes)
        {
            string text = LoadJsonText(resPath, maxBytes);
            if (string.IsNullOrWhiteSpace(text)) return null;
            try
            {
                return JsonDocument.Parse(text, new JsonDocumentOptions
                {
                    MaxDepth = DefaultMaxJsonDepth,
                    CommentHandling = JsonCommentHandling.Disallow,
                    AllowTrailingCommas = false
                });
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public static Dictionary<string, HandGripPose> LoadHandGripLibrary(string resPath)
        {
            var result = new Dictionary<string, HandGripPose>(StringComparer.Ordinal);
            using JsonDocument doc = LoadJsonDocument(resPath);
            if (doc == null || doc.RootElement.ValueKind != JsonValueKind.Object) return result;
            if (!doc.RootElement.TryGetProperty("armi", out JsonElement armi) || armi.ValueKind != JsonValueKind.Array)
                return result;

            foreach (JsonElement entry in armi.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object) continue;
                string id = entry.TryGetProperty("id", out JsonElement idEl) && idEl.ValueKind == JsonValueKind.String
                    ? idEl.GetString() ?? ""
                    : "";
                if (string.IsNullOrEmpty(id)) continue;

                result[id] = new HandGripPose
                {
                    Id = id,
                    Wrist = ReadVec3(entry, "polso"),
                    Elbow = ReadVec3(entry, "gomito"),
                    Shoulder = ReadVec3(entry, "spalla"),
                    Palm = ReadVec3(entry, "palmo"),
                    Back = ReadVec3(entry, "dorso"),
                    Fingers = ReadVec3Array(entry, "dita"),
                    Thumb = ReadVec3Array(entry, "pollice"),
                    Trigger = ReadVec3Array(entry, "grilletto")
                };
            }
            return result;
        }

        public static List<GrimoirePlateData> LoadGrimoirePlates(string resPath = "res://assets/Grimori/tavole.json")
        {
            var result = new List<GrimoirePlateData>(2);
            using JsonDocument doc = LoadJsonDocument(resPath);
            if (doc == null || doc.RootElement.ValueKind != JsonValueKind.Object) return result;
            if (!doc.RootElement.TryGetProperty("plates", out JsonElement plates) || plates.ValueKind != JsonValueKind.Array)
                return result;

            foreach (JsonElement p in plates.EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.Object) continue;
                string book = p.TryGetProperty("book", out JsonElement bEl) && bEl.ValueKind == JsonValueKind.String
                    ? bEl.GetString() ?? ""
                    : "";
                int w = p.TryGetProperty("w", out JsonElement wEl) && wEl.TryGetInt32(out int wv) ? wv : 1;
                int h = p.TryGetProperty("h", out JsonElement hEl) && hEl.TryGetInt32(out int hv) ? hv : 1;
                result.Add(new GrimoirePlateData
                {
                    Book = book,
                    Width = Math.Max(1, w),
                    Height = Math.Max(1, h),
                    Outer = ReadVec3Array(p, "outer"),
                    Inner = ReadVec3Array(p, "inner"),
                    Center = ReadVec3(p, "center")
                });
            }
            return result;
        }

        private static Vector3 ReadVec3(JsonElement obj, string prop)
        {
            if (!obj.TryGetProperty(prop, out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                return Vector3.Zero;
            float[] vals = new float[3];
            int idx = 0;
            foreach (JsonElement el in arr.EnumerateArray())
            {
                if (idx >= 3) break;
                vals[idx++] = el.TryGetSingle(out float v) && float.IsFinite(v) ? v : 0f;
            }
            return new Vector3(vals[0], vals[1], vals[2]);
        }

        private static Vector3[] ReadVec3Array(JsonElement obj, string prop)
        {
            if (!obj.TryGetProperty(prop, out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                return Array.Empty<Vector3>();
            var flat = new List<float>();
            foreach (JsonElement el in arr.EnumerateArray())
                flat.Add(el.TryGetSingle(out float v) && float.IsFinite(v) ? v : 0f);
            int count = flat.Count / 3;
            var outArr = new Vector3[count];
            for (int i = 0; i < count; i++)
                outArr[i] = new Vector3(flat[i * 3], flat[i * 3 + 1], flat[i * 3 + 2]);
            return outArr;
        }
    }
}
