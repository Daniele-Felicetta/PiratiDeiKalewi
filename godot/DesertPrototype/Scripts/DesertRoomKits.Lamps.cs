using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Proc;
using Side = PryingEyes.Proc.Side;

namespace DesertPrototype
{
    // the lamps of Unity's room kits: sconces, bare bulbs, night lamps, crowns of candles, neon tubes, and their glow
    internal static partial class DesertRoomKits
    {
        private static readonly Color CandleCol = new(1f, 0.70f, 0.38f);
        private static readonly Color StageWarm = new(1f, 0.66f, 0.38f);
        private static readonly Color NeonCol = new(0.80f, 0.94f, 0.88f);
        private const int ShadowedPerRoom = 3;

        // Unity's primitives, so that the recipes' sizes can be copied
        private static readonly SphereMesh Ball = new() { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 6 };
        private static readonly BoxMesh Cube = new() { Size = Vector3.One };
        private static readonly CylinderMesh Rod = new() { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 2f, RadialSegments = 8, Rings = 1 };

        private static Material Role(string name) => DesertModelMaterials.Role(name);
        private static Material Wood => Role("A_noce");

        private static MeshInstance3D Part(Node3D owner, Mesh mesh, Vector3 at, Vector3 size, Material mat)
        {
            var part = new MeshInstance3D { Mesh = mesh, Position = at, Scale = size, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            owner.AddChild(part);
            return part;
        }

        private static Node3D Fixture(Ctx c, string name, Vector3 at)
        {
            var node = new Node3D { Name = name, Position = at };
            Add(c, node);
            return node;
        }

        // Unity's lamps are as strong as written here, falling off with the square of the distance
        private static OmniLight3D Lamp(Ctx c, Vector3 at, Color colour, float energy, float range, bool shadow = false)
        {
            bool casts = shadow && c.Shadows > 0;
            if (casts) c.Shadows--;
            var lamp = new OmniLight3D
            {
                Name = "Lamp", Position = at, LightColor = colour, LightEnergy = energy, OmniRange = range, OmniAttenuation = 2f,
                ShadowEnabled = casts && !DesertRoomLights.LightPicture
            }.Pooled();
            Add(c, lamp);
            if (casts) lamp.AddToGroup(DesertRoomLights.ShadowedLamps);
            return lamp;
        }

        /// <summary>A spot with Unity's whole angle (degrees).</summary>
        private static SpotLight3D Spot(Ctx c, Vector3 at, Vector3 direction, Color colour, float energy, float range, float angle, bool shadow = false)
        {
            bool casts = shadow && c.Shadows > 0;
            if (casts) c.Shadows--;
            Vector3 way = direction.Normalized();
            var lamp = new SpotLight3D
            {
                Name = "Spot", Position = at, Basis = Basis.LookingAt(way, MathF.Abs(way.Y) > 0.99f ? Vector3.Forward : Vector3.Up),
                LightColor = colour, LightEnergy = energy, SpotRange = range, SpotAngle = angle * 0.5f, SpotAngleAttenuation = 1.5f,
                SpotAttenuation = 2f, ShadowEnabled = casts && !DesertRoomLights.LightPicture
            }.Pooled();
            Add(c, lamp);
            if (casts) lamp.AddToGroup(DesertRoomLights.ShadowedLamps);
            if (range >= 6f && angle <= 75f && !DesertRoomLights.LightPicture && c.Shafts < LightShaftRig.MaxPerFloor)
            {
                c.Shafts++;
                LightShaftRig.Attach(c.Parent, at + way * 0.25f, way, colour, MathF.Min(range * 0.72f, 9f), Math.Clamp(range * 0.18f, 0.9f, 2.2f), DesertRoomLights.LightPicture);
            }
            return lamp;
        }

        private static void Bulb(Node3D owner, Vector3 at, float size, bool on) =>
            Part(owner, Ball, at, Vector3.One * size, Role(on ? "A_lampadina" : "A_lampadina_spenta"));

        // ------------------------------------------------------------------ wall sconces
        /// <summary>A sconce at <paramref name="pt"/> on the wall: a brass one with a bulb (some are broken), or an iron
        /// one with two candles.</summary>
        private static void Sconce(Ctx c, Vector3 pt, Vector3 inward, bool on, float energy = 3.4f, float range = 8.5f, bool candle = false)
        {
            // not where something else will hang (a weapon on the wall)
            if (IsKept(c, Around(pt + inward * 0.15f, 0.3f, 0.3f))) return;
            var g = new Node3D { Name = on ? "Sconce" : "SconceDead", Position = pt, Basis = Basis.LookingAt(inward, Vector3.Up, true) };
            g.SetMeta("ground", Around(pt, 0.4f, 0.4f));       // and no weapon is hung over it later
            Add(c, g);
            var metal = Role(candle ? "A_ferro" : "A_ottone");
            MeshInstance3D glow = null;
            if (candle)
            {
                Part(g, Ball, new Vector3(0f, -0.022f, 0.02f), new Vector3(0.094f, 0.24f, 0.029f), metal);
                foreach (int side in new[] { -1, 1 })
                {
                    var a = new Vector3(side * 0.018f, -0.105f, 0.032f);
                    var b = new Vector3(side * 0.087f, -0.085f, 0.112f);
                    var d = new Vector3(side * 0.124f, 0.023f, 0.223f);
                    Beam(g, a, b, 0.022f, metal);
                    Beam(g, b, d, 0.019f, metal);
                    float h = side < 0 ? 0.109f : 0.143f;
                    Part(g, Rod, d, new Vector3(0.092f, 0.008f, 0.092f), metal);
                    Part(g, Rod, d + Vector3.Up * (h * 0.5f), new Vector3(0.038f, h * 0.5f, 0.038f), Role("A_cera"));
                    Part(g, Ball, d + Vector3.Up * (h + 0.023f), new Vector3(0.016f, 0.044f, 0.016f), Role("A_fiamma"));
                }
            }
            else
            {
                Part(g, Cube, new Vector3(0f, 0f, 0.02f), new Vector3(0.16f, 0.32f, 0.05f), metal);
                Part(g, Cube, new Vector3(0f, 0.05f, 0.1f), new Vector3(0.03f, 0.03f, 0.16f), metal);
                glow = Part(g, Ball, new Vector3(0f, 0.1f, 0.19f), Vector3.One * 0.11f, Role(on ? "A_lampadina" : "A_lampadina_spenta"));
            }
            if (!on) return;
            var lamp = Lamp(c, pt + inward * (candle ? 0.33f : 0.55f) + Vector3.Up * (candle ? 0.18f : 0.12f),
                candle ? CandleCol : new Color(1f, 0.74f, 0.48f), energy, range, !candle);
            if (candle) LampFlicker.On(lamp, LampFlicker.Habit.Flame);
            else if (c.Rng.Chance(0.4)) LampFlicker.On(lamp, LampFlicker.Habit.Tired, glow, Role("A_lampadina_spenta"));
        }

        // a bar from a to b, 'thick' on a side
        private static void Beam(Node3D owner, Vector3 a, Vector3 b, float thick, Material mat)
        {
            Vector3 along = b - a;
            var part = Part(owner, Cube, (a + b) * 0.5f, Vector3.One, mat);
            part.Basis = Basis.LookingAt(along.Normalized(), Vector3.Up) * Basis.FromScale(new Vector3(thick, thick, along.Length()));
        }

        // ------------------------------------------------------------------ bulbs and standing lamps
        private static void PendantBulb(Ctx c, Vector3 at, bool on, float energy = 6f, float range = 9f)
        {
            var g = Fixture(c, on ? "Bulb" : "BulbDead", at);
            float cord = c.Ceiling - at.Y;
            if (cord > 0.02f) Part(g, Rod, new Vector3(0f, cord * 0.5f, 0f), new Vector3(0.015f, cord * 0.5f, 0.015f), Role("A_ferro"));
            var glow = Part(g, Ball, Vector3.Zero, Vector3.One * 0.14f, Role(on ? "A_lampadina" : "A_lampadina_spenta"));
            if (!on) return;
            var lamp = Lamp(c, at + Vector3.Down * 0.15f, new Color(1f, 0.76f, 0.5f), energy, range, true);
            if (c.Rng.Chance(0.45)) LampFlicker.On(lamp, LampFlicker.Habit.Tired, glow, Role("A_lampadina_spenta"));
        }

        /// <summary>The bedside lamp: a turned brass foot, a bulb and a pleated shade (sometimes burnt out).</summary>
        private static void NightLamp(Ctx c, Vector3 at, bool on)
        {
            var g = Fixture(c, "NightLamp", at);
            Part(g, Rod, new Vector3(0f, 0.008f, 0f), new Vector3(0.128f, 0.008f, 0.128f), Role("A_ottone"));
            Part(g, Ball, new Vector3(0f, 0.062f, 0f), new Vector3(0.052f, 0.07f, 0.052f), Role("A_ottone"));
            Part(g, Rod, new Vector3(0f, 0.13f, 0f), new Vector3(0.019f, 0.07f, 0.019f), Role("A_ottone"));
            Bulb(g, new Vector3(0f, 0.222f, 0f), 0.045f, on);
            var shade = new MeshInstance3D { Mesh = ShadeMesh(), MaterialOverride = Role(on ? "A_paralume" : "A_paralume_spento"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            g.AddChild(shade);
            if (on) Lamp(c, at + Vector3.Up * 0.25f, new Color(1f, 0.72f, 0.42f), 2.0f, 6.5f);
        }

        private static ArrayMesh _shade;

        // an empire shade with pleats, open above and below and seen from both sides; u runs up it as on the floor lamp
        private static ArrayMesh ShadeMesh()
        {
            if (_shade != null) return _shade;
            const int segs = 44, rings = 4;
            const float bottom = 0.1f, top = 0.31f;
            Vector3 P(int ring, int j, float inset)
            {
                float h = ring / (float)(rings - 1), a = j / (float)segs * Mathf.Tau;
                float r = (Mathf.Lerp(0.128f, 0.074f, h) + 0.005f * MathF.Sin(Mathf.Pi * h)) * (j % 2 == 0 ? 1.035f : 0.965f) - inset;
                return new Vector3(r * MathF.Cos(a), Mathf.Lerp(bottom, top, h), r * MathF.Sin(a));
            }
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            foreach (bool inside in new[] { false, true })
                for (int ring = 0; ring < rings - 1; ring++)
                    for (int j = 0; j < segs; j++)
                    {
                        float inset = inside ? 0.0025f : 0f, u0 = 0.105f + 0.3f * ring / (rings - 1), u1 = 0.105f + 0.3f * (ring + 1) / (rings - 1);
                        Vector3 a = P(ring, j, inset), b = P(ring + 1, j, inset), d = P(ring + 1, j + 1, inset), e = P(ring, j + 1, inset);
                        Vector3 outward = (a + d) * 0.5f;
                        outward.Y = 0f;
                        if (inside) outward = -outward;
                        // flat: every fold catches its own light
                        Vector3 n = (b - a).Cross(d - a).Normalized();
                        if (n.Dot(outward) < 0f) n = -n;
                        Tri(st, n, a, new Vector2(u0, 0f), b, new Vector2(u1, 0f), d, new Vector2(u1, 1f));
                        Tri(st, n, a, new Vector2(u0, 0f), d, new Vector2(u1, 1f), e, new Vector2(u0, 1f));
                    }
            return _shade = st.Commit();
        }

        // a triangle that faces along n, whatever the order of its corners (Godot's front is clockwise)
        private static void Tri(SurfaceTool st, Vector3 n, Vector3 a, Vector2 ua, Vector3 b, Vector2 ub, Vector3 c, Vector2 uc)
        {
            if ((b - a).Cross(c - a).Dot(n) > 0f) (b, ub, c, uc) = (c, uc, b, ub);
            st.SetNormal(n); st.SetUV(ua); st.AddVertex(a);
            st.SetNormal(n); st.SetUV(ub); st.AddVertex(b);
            st.SetNormal(n); st.SetUV(uc); st.AddVertex(c);
        }

        private static void FloorLamp(Ctx c, Vector3 at, Vector3 face, bool on)
        {
            var g = Prop(c, "arr_lampada", at, face);
            if (g == null) return;
            if (on) { Lamp(c, at + Vector3.Up * 1.25f, new Color(1f, 0.72f, 0.42f), 4.5f, 8f, true); return; }
            Dim(g, "A_paralume", "A_paralume_spento");
            Dim(g, "A_lampadina", "A_lampadina_spenta");
        }

        // ------------------------------------------------------------------ candles
        /// <summary>A candlestick or a stand of candles with its warm light; unlit, its flames are not there.</summary>
        private static void Candle(Ctx c, string name, Vector3 at, Vector3 face, bool lit, bool check = true)
        {
            var g = Prop(c, name, at, face, 1f, check);
            if (g == null) return;
            Dim(g, "A_paralume", "A_vetro");     // a lantern for a flame has real glass
            if (!lit) { HideFlames(g); return; }
            // the pirate's lantern and bottles on their barrels burn lower than the church's candles
            float h = PryingEyes.Edition.Pirate ? name == "chi_ceri" ? 1.25f : 0.95f : Size(name).h;
            LampFlicker.On(Lamp(c, at + Vector3.Up * (h + 0.1f), CandleCol, name == "chi_ceri" ? 2.6f : 3.8f, 6.5f), LampFlicker.Habit.Flame);
        }

        private static void Chandelier(Ctx c, Vector3 at, bool lit) => Crown(c, new Vector3(at.X, c.Ceiling - 0.05f, at.Z), lit);

        /// <summary>An iron crown of candles on its chain, often out.</summary>
        private static void Crown(Ctx c, Vector3 top, bool lit, float gain = 1f, float range = 13f)
        {
            float drop = Mathf.Clamp(top.Y - c.Floor - 2.7f, 0.4f, 3.4f);
            Vector3 at = top + Vector3.Down * drop;
            var g = Prop(c, "chi_lampadario", at, PlusZ, 1f, false);
            if (g == null) return;
            // its wires round the light would throw wide black stripes that come and go with the flame
            foreach (var mi in Meshes(g)) mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            var chain = Fixture(c, "Chain", at + Vector3.Up * (0.8f + drop * 0.5f));
            Part(chain, Rod, Vector3.Zero, new Vector3(0.03f, drop * 0.5f, 0.03f), Role("A_ferro"));
            if (lit) LampFlicker.On(Lamp(c, at + Vector3.Up * 0.3f, CandleCol, 12f * gain, range, true), LampFlicker.Habit.Flame);
            else HideFlames(g);
        }

        private static IEnumerable<MeshInstance3D> Meshes(Node node)
        {
            if (node is MeshInstance3D mi && mi.Mesh != null) yield return mi;
            foreach (Node child in node.GetChildren())
                foreach (var below in Meshes(child)) yield return below;
        }

        // swaps one of the model's materials (by the name it has in Unity) for another
        private static void Dim(Node3D model, string from, string to)
        {
            foreach (var mi in Meshes(model))
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                    if (IsRole(mi, s, from)) mi.SetSurfaceOverrideMaterial(s, Role(to));
        }

        private static bool IsRole(MeshInstance3D mi, int surface, string role)
        {
            string name = mi.Mesh.SurfaceGetMaterial(surface)?.ResourceName;
            return name != null && (name == role || name.StartsWith(role + ".", StringComparison.Ordinal));
        }

        private static void HideFlames(Node3D model)
        {
            foreach (var mi in Meshes(model))
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                    if (IsRole(mi, s, "A_fiamma")) mi.SetSurfaceOverrideMaterial(s, Role("A_niente"));
        }

        // ------------------------------------------------------------------ neon and the operating lamp
        private static float NeonY(Ctx c) => c.Ceiling - (c.R.ceil == CeilKind.Beams ? 0.34f : 0.05f);

        /// <summary>A tube in its iron case, cold and flickering; dead when not on.</summary>
        private static void Neon(Ctx c, Vector3 at, Vector3 along, float len, bool on, float energy = 5.2f, float range = 8f)
        {
            var g = new Node3D { Name = on ? "Neon" : "NeonDead", Position = at, Basis = Basis.LookingAt(along, Vector3.Up, true) };
            Add(c, g);
            Part(g, Cube, Vector3.Zero, new Vector3(0.18f, 0.045f, len), Role("A_ferro"));
            var tube = Part(g, Cube, new Vector3(0f, -0.032f, 0f), new Vector3(0.11f, 0.03f, len - 0.06f), Role(on ? "A_neon" : "A_neon_spento"));
            if (on) LampFlicker.On(Lamp(c, at + Vector3.Down * 0.45f, NeonCol, energy, range, true), LampFlicker.Habit.Neon, tube, Role("A_neon_spento"));
        }

        /// <summary>The operating lamp on its rod from the ceiling, with a narrow white beam on the table.</summary>
        private static void Scialitica(Ctx c, Vector3 pos)
        {
            float y = MathF.Min(c.R.wallH - 1.3f, 2.5f);
            var at = new Vector3(pos.X, c.Floor, pos.Z);
            Prop(c, "san_scialitica", at, PlusZ, 1f, false, y);
            float top = y + 0.92f, arm = c.R.wallH - top;
            if (arm > 0.05f)
            {
                var rod = Fixture(c, "ScialiticaRod", at + Vector3.Up * (top + arm * 0.5f));
                Part(rod, Rod, Vector3.Zero, new Vector3(0.044f, arm * 0.5f, 0.044f), Role("A_acciaio"));
            }
            Spot(c, at + Vector3.Up * (y - 0.15f), Vector3.Down, new Color(0.92f, 0.98f, 1f), 18f, 6.5f, 70f, true);
        }

        /// <summary>The green sign over a way out.</summary>
        private static void ExitSign(Ctx c, Vector3 wallPt, Vector3 inward, float y = 2.75f)
        {
            Vector3 at = new Vector3(wallPt.X, c.Floor + y, wallPt.Z) + inward * 0.06f;
            var g = new Node3D { Name = "ExitSign", Position = at, Basis = Basis.LookingAt(inward, Vector3.Up, true) };
            Add(c, g);
            Part(g, Cube, Vector3.Zero, new Vector3(0.52f, 0.17f, 0.06f), Role("A_uscita"));
            Lamp(c, at + inward * 0.35f, new Color(0.35f, 1f, 0.5f), 0.9f, 4.5f);
        }

        /// <summary>A curtain in folds from a to b, from <paramref name="low"/> to <paramref name="top"/>(u) over the
        /// floor; it does not collide.</summary>
        private static void Drape(Ctx c, string role, Vector3 a, Vector3 b, float low, Func<float, float> top, float folds, float depth, Vector3 face)
        {
            var span = new Vector3(b.X - a.X, 0f, b.Z - a.Z);
            float len = span.Length();
            if (len < 0.05f) return;
            Vector3 dir = span / len;
            int seg = Math.Max(6, Mathf.CeilToInt(folds * 6f));
            float k = folds * Mathf.Tau;
            Vector3 P(float u, float y) => new Vector3(a.X, c.Floor + y, a.Z) + dir * (u * len) + face * (MathF.Sin(u * k) * depth * 0.5f);
            Vector3 N(float u) => (face - dir * (MathF.Cos(u * k) * k * depth * 0.5f / len)).Normalized();
            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);
            for (int i = 0; i < seg; i++)
            {
                float u0 = (float)i / seg, u1 = (float)(i + 1) / seg, t0 = top(u0), t1 = top(u1);
                foreach (float way in new[] { 1f, -1f })
                {
                    Vector3 n = N((u0 + u1) * 0.5f) * way;
                    Vector3 A = P(u0, low), B = P(u1, low), C = P(u1, t1), D = P(u0, t0);
                    Tri(st, n, A, new Vector2(u0 * len, -low), B, new Vector2(u1 * len, -low), C, new Vector2(u1 * len, -t1));
                    Tri(st, n, A, new Vector2(u0 * len, -low), C, new Vector2(u1 * len, -t1), D, new Vector2(u0 * len, -t0));
                }
            }
            st.GenerateTangents();
            Add(c, new MeshInstance3D { Name = "Curtain", Mesh = st.Commit(), MaterialOverride = Role(role), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }
}
