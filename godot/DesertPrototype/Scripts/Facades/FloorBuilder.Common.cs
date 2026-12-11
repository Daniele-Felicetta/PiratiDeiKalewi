// The helpers the facade drawing borrows from the rest of Unity's FloorBuilder (FloorBuilder.cs, .Open.cs, .Garden.cs,
// .Annex.cs), translated with it.
using System;
using System.Collections.Generic;
using PryingEyes.Proc;
using Material = Godot.Material;

namespace DesertPrototype.Facades
{
    public static partial class FloorBuilder
    {
        public const float TH = 0.15f;          // half the thickness of a wall
        public const float Bay = 4.5f;          // the step of the bays
        public const float Parapet = Opening.ParapetTop;
        const float Eps = 0.0015f;

        static float M(int dm) => dm * 0.1f;

        static Material cathedralPatina, bronze;
        static Material cathedralBronze => bronze ??= ShrineKit.Lit("Cathedral aged bronze", new Godot.Color(0.55f, 0.34f, 0.14f), 0.26f, 0.39f);

        public static Vector3 Dir(float deg) { float a = deg * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)); }

        internal static float H(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        /// <summary>The top of a wall along its face: flat, a gable, a barrel vault, or the teeth of a crumbled one.</summary>
        static void TopFunc(Room r, bool faceAlongX, float len, out Func<float, float> top, out float[] breaks, int salt = 0)
        {
            float H = r.wallH;
            breaks = null;
            top = x => H;
            if (exteriorBuild && r.crumble && r.ruined) { Jag(r, len, salt, out top, out breaks); return; }
            bool parallel = r.ridgeAlongX == faceAlongX;
            if (parallel) return;
            if (r.ceil == CeilKind.Gable)
            {
                float R = r.ridgeH - H, half = len * 0.5f;
                top = x => H + R * Mathf.Clamp01(1f - Mathf.Abs(x - half) / half);
                breaks = new[] { half };
            }
            else if (r.ceil == CeilKind.BarrelRound || r.ceil == CeilKind.BarrelPointed)
            {
                float rise = r.ridgeH - H, a = len * 0.5f;
                bool pt = r.ceil == CeilKind.BarrelPointed;
                top = x => H + Arch.Y(x - a, a, rise, pt);
                int n = 28;
                breaks = new float[n - 1];
                for (int i = 1; i < n; i++) breaks[i - 1] = len * i / n;
            }
        }

        static void CarvedStone(MeshBuilder mesh, Material stone, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
                                Vector3 facing, float depth, float bevel)
        {
            Vector3 center = (a + b + c + d) * 0.25f;
            Vector3 rim = facing * (depth - bevel);
            Vector3 Top(Vector3 p) => Vector3.MoveTowards(p, center, bevel * 1.4f) + facing * depth;
            void Edge(Vector3 p, Vector3 q)
            {
                mesh.QuadW(stone, p, q, q + rim, p + rim, (p + q) * 0.5f - center);
                mesh.QuadW(stone, p + rim, q + rim, Top(q), Top(p), facing);
            }
            Edge(a, b); Edge(b, c); Edge(c, d); Edge(d, a);
            mesh.QuadW(stone, Top(a), Top(b), Top(c), Top(d), facing);
        }

        static void OpenTop(Plan plan, Room r, Side s, float faceStart, out Func<float, float> top, out float[] breaks)
        {
            var ends = new List<float>(); var hs = new List<float>();
            foreach (var seg in plan.Segments(r, s))
            {
                float h = Parapet;
                if (seg.other >= 0)
                {
                    var nb = plan.rooms[seg.other];
                    h = nb.Open ? 3f : Mathf.Max(nb.wallH, nb.ridgeH) + 0.3f;
                }
                ends.Add(M(seg.a1) - faceStart); hs.Add(h);
            }
            var br = new List<float>();
            for (int i = 0; i + 1 < ends.Count; i++)
            {
                if (Mathf.Abs(hs[i] - hs[i + 1]) < 0.01f) continue;
                br.Add(ends[i] - Eps); br.Add(ends[i] + Eps);
            }
            breaks = br.ToArray();
            top = x =>
            {
                for (int i = 0; i < ends.Count; i++)
                    if (x <= ends[i] - Eps * 0.5f) return hs[i];
                return hs[hs.Count - 1];
            };
        }
    }

    /// <summary>The two materials the cathedral's eye asks of Unity's ShrineKit.</summary>
    internal static class ShrineKit
    {
        public static Material Lit(string name, Godot.Color colour, float metallic, float smooth) =>
            FacadeKit.Plain(name, colour, smooth, metallic);
    }
}
