using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>What hangs under the rock (where, <see cref="DesertIslandGen.Roots"/> and <see cref="DesertIslandGen.Lanterns"/>):
    /// the roots torn out of the earth of the edge, which move a little in the wind, and iron lanterns on chains whose glass and
    /// light come on at night. The translation of Unity's DesertIslandBody.Under.cs. Nothing here is solid.</summary>
    public partial class DesertIslandSystem
    {
        private static readonly Color RootDark = new(0.15f, 0.095f, 0.055f), RootPale = new(0.25f, 0.175f, 0.095f),
            ChainIron = new(0.10f, 0.095f, 0.09f), Amber = new(0.60f, 0.38f, 0.13f);

        private void BuildUnder(int seed)
        {
            // the alpha of the roots is how much the wind bends them (no paving)
            ShaderMaterial bark = ProceduralMaterials.CreateProp(
                smooth: 0.12f, fixedBrightness: true, fogMul: IslandFogMul, bounce: 0.45f);
            var roots = new IslandMesh { Surf = IslandMesh.Organic };
            var all = DesertIslandGen.Roots(seed);
            for (int i = 0; i < all.Count; i++) HangRoot(roots, all[i], i, seed + 73);
            HungMesh("Roots", roots.ToMesh(bark));

            ShaderMaterial glazing = ProceduralMaterials.CreateProp(
                smooth: 0.55f, fixedBrightness: true, fogMul: IslandFogMul, nightGlow: 6f, windSway: false);
            var iron = new IslandMesh { Surf = IslandMesh.Smooth };
            var glass = new IslandMesh { Surf = IslandMesh.Smooth, Emit = 0.46f };
            foreach (DesertIslandGen.Lantern lantern in DesertIslandGen.Lanterns(seed)) HangLantern(iron, glass, lantern);
            HungMesh("ChainsAndLanterns", iron.ToMesh(FixtureMaterial()));
            HungMesh("LanternGlass", glass.ToMesh(glazing));
        }

        private void HungMesh(string name, ArrayMesh mesh) => AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = new Vector3(0f, DesertIsland.FloorY - IslandMesh.Lift, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        /// <summary>A root: tapering pieces along its line, bent by the wind more the further they are from the rock, with a
        /// thin shoot here and there.</summary>
        internal static void HangRoot(IslandMesh m, DesertIslandGen.Root r, int i, int s)
        {
            int n = r.x.Length;
            Color wood = RootDark.Lerp(RootPale, DesertNoise.Hash01(i, 3, s));
            for (int k = 0; k + 1 < n; k++)
            {
                float s0 = k / (float)(n - 1), s1 = (k + 1) / (float)(n - 1);
                Vector3 a = new(r.x[k], r.y[k], r.z[k]), b = new(r.x[k + 1], r.y[k + 1], r.z[k + 1]);
                float ra = Mathf.Lerp(r.thick, r.thin, s0), rb = Mathf.Lerp(r.thick, r.thin, s1);
                m.Pave = s1 * s1 * 0.85f;   // the alpha: how much the wind bends it
                m.Frustum(a, b, ra, rb, k < 3 ? 6 : 4, wood, k == 0, k + 2 == n);
                if (k == 0 || k + 2 >= n || DesertNoise.Hash01(i, 30 + k, s) < 0.55f) continue;
                float turn = DesertNoise.Hash01(i, 50 + k, s) * 6.283f, reach = 0.5f + 1.8f * DesertNoise.Hash01(i, 70 + k, s);
                Vector3 way = new Vector3(Mathf.Cos(turn) * 0.8f, -0.75f, Mathf.Sin(turn) * 0.8f).Normalized();
                Vector3 knee = a + way * reach * 0.55f, end = knee + (way + Vector3.Down * 0.9f).Normalized() * reach * 0.5f;
                m.Pave = Mathf.Min(1f, s1 * s1 + 0.25f);
                m.Frustum(a, knee, ra * 0.55f, ra * 0.32f, 3, wood, false, false);
                m.Frustum(knee, end, ra * 0.32f, 0.008f, 3, wood, false, false);
            }
            m.Pave = 0f;
        }

        /// <summary>A lantern on its chain, with its light.</summary>
        private void HangLantern(IslandMesh iron, IslandMesh glass, DesertIslandGen.Lantern l)
        {
            Vector3 under = LanternOnChain(iron, glass, l);
            var light = new OmniLight3D
            {
                LightColor = new Color(1f, 0.64f, 0.30f),
                // Unity's point light: intensity 38, falling off with the square of the distance
                LightEnergy = 38f,
                OmniAttenuation = 2f,
                OmniRange = 32f,
                Position = under + Vector3.Up * DesertIsland.FloorY,
                Visible = false
            };
            AddChild(light);
            _nightLanterns.Add(light);
        }

        /// <summary>The iron and the glass of a lantern on its chain: a staple in the rock, links turned one against the other,
        /// a roof, eight posts round the amber glass, a foot with a drop. Where its light goes, under its foot (inside the
        /// cage it would burn the iron white); both over the floor of the island.</summary>
        internal static Vector3 LanternOnChain(IslandMesh iron, IslandMesh glass, DesertIslandGen.Lantern l)
        {
            Vector3 At(float y) => new(l.x, y, l.z);
            iron.Frustum(At(l.y + 0.6f), At(l.y - 0.2f), 0.6f, 0.3f, 8, ChainIron);
            float top = l.y - l.chain;
            int link = 0;
            for (float y = l.y - 0.1f; y > top; y -= 0.46f, link++)
            {
                float low = Mathf.Max(y - 0.6f, top - 0.06f);
                Vector3 side = (link & 1) == 0 ? Vector3.Right : new Vector3(0f, 0f, 1f), hi = At(y), lo = At(low);
                iron.Beam(hi + side * 0.14f, lo + side * 0.14f, 0.075f, 0.075f, ChainIron);
                iron.Beam(hi - side * 0.14f, lo - side * 0.14f, 0.075f, 0.075f, ChainIron);
                iron.Beam(hi - side * 0.175f, hi + side * 0.175f, 0.075f, 0.075f, ChainIron);
                iron.Beam(lo - side * 0.175f, lo + side * 0.175f, 0.075f, 0.075f, ChainIron);
            }
            iron.Frustum(At(top + 0.04f), At(top - 0.18f), 0.12f, 0.12f, 8, ChainIron);
            iron.Frustum(At(top - 0.16f), At(top - 0.48f), 0.14f, 0.74f, 8, ChainIron);   // the roof
            iron.Frustum(At(top - 0.48f), At(top - 0.57f), 0.78f, 0.70f, 8, ChainIron);
            for (int k = 0; k < 8; k++)
            {
                float a = (k + 0.5f) * Mathf.Pi / 4f;
                Vector3 post = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.56f;
                iron.Beam(At(top - 0.52f) + post, At(top - 1.36f) + post, 0.07f, 0.07f, ChainIron);
            }
            iron.Frustum(At(top - 0.92f), At(top - 0.98f), 0.59f, 0.59f, 8, ChainIron, false, false);
            iron.Frustum(At(top - 1.33f), At(top - 1.48f), 0.66f, 0.50f, 8, ChainIron);
            iron.Frustum(At(top - 1.48f), At(top - DesertIslandGen.LanternHeight - 0.12f), 0.28f, 0.03f, 8, ChainIron);
            glass.Frustum(At(top - 0.57f), At(top - 1.33f), 0.45f, 0.45f, 8, Amber, false, false);
            return At(top - DesertIslandGen.LanternHeight - 0.45f);
        }
    }
}
