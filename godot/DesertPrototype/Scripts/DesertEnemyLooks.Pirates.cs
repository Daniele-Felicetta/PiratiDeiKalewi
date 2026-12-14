using System;
using System.Collections.Generic;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>
    /// Pirati dei Kalewi: the crew in the monks' place. Same bodies and animations, so the same fight; the staff and the
    /// pendant with their crosses, the abbot's halo and monstrance and the embroidered cloth are gone.
    /// </summary>
    public static partial class DesertEnemyLooks
    {
        private static readonly Dictionary<Color, StandardMaterial3D> Coats = new();
        private static StandardMaterial3D _figurehead, _paint;

        // only the kinds that wear the monk's body: the eyes, the jellyfish, the lantern and the chest dress themselves
        private static Action<Node3D> PirateFor(string kind) => kind switch
        {
            "Medusa" => DesertJellyRig.Attach,   // no costume: what moves it, the same in both editions
            "Monaco" => Buccaneer,
            "Abate" => Captain,
            "Cardinale" => Commodore,
            "Flagellante" => Flogger,
            "Appestato" => Scurvy,
            "Statua" => Figurehead,
            "Infermiere" => Surgeon,
            "Maschera" or "Direttore" or "Primario" => visual => { Strip(visual); Dress(visual, Looks[kind]); },
            _ => null
        };

        private static void Buccaneer(Node3D visual)
        {
            Strip(visual);
            Coat(visual, new Color(0.50f, 0.72f, 1.45f));
            Head(visual, DesertCreatureModels.Tricorn(false), new Vector3(0f, 1.665f, 0.015f));
            Waist(visual, new Color(0.52f, 0.05f, 0.04f));
            Hand(visual, DesertCreatureModels.Cutlass());
        }

        private static void Captain(Node3D visual)
        {
            Strip(visual);
            Coat(visual, new Color(0.30f, 0.20f, 0.24f));
            Head(visual, DesertCreatureModels.Tricorn(true), new Vector3(0f, 1.675f, 0.015f));
            Head(visual, DesertCreatureModels.Feather(new Color(0.80f, 0.07f, 0.05f)), new Vector3(0.10f, 1.77f, 0.02f));
            Shoulders(visual);
            Waist(visual, new Color(0.60f, 0.42f, 0.08f));
            Hand(visual, DesertCreatureModels.Cutlass(), 1.18f);
        }

        private static void Commodore(Node3D visual)
        {
            Strip(visual);
            Coat(visual, new Color(0.26f, 0.42f, 1.55f));
            Head(visual, DesertCreatureModels.Bicorn(), new Vector3(0f, 1.68f, 0.015f));
            Head(visual, DesertCreatureModels.Feather(new Color(0.92f, 0.90f, 0.84f)), new Vector3(-0.12f, 1.80f, 0.0f));
            Shoulders(visual);
            Waist(visual, new Color(0.88f, 0.84f, 0.74f));
            Hand(visual, DesertCreatureModels.Cutlass(), 1.25f);
        }

        private static void Flogger(Node3D visual)
        {
            Strip(visual);
            Coat(visual, new Color(1.05f, 0.62f, 0.34f));
            Head(visual, DesertCreatureModels.Bandana(new Color(0.66f, 0.05f, 0.04f)), new Vector3(0f, 1.665f, 0.0f));
            Waist(visual, new Color(0.10f, 0.07f, 0.05f));
            Hand(visual, DesertCreatureModels.Whip());
            visual.Scale *= new Vector3(0.94f, 1.03f, 0.94f);
        }

        private static void Scurvy(Node3D visual)
        {
            Plague(visual);
            Strip(visual);
            Coat(visual, new Color(0.95f, 1.00f, 0.55f));
            Head(visual, DesertCreatureModels.Bandana(new Color(0.55f, 0.40f, 0.12f)), new Vector3(0f, 1.665f, 0.0f));
            Hand(visual, DesertCreatureModels.Cutlass(), 0.9f);
        }

        /// <summary>A ship's figurehead come down from the bow: carved wood with what is left of its paint.</summary>
        private static void Figurehead(Node3D visual)
        {
            Strip(visual);
            _figurehead ??= new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.20f, 0.10f), Roughness = 0.72f };
            _paint ??= new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.34f, 0.36f), Roughness = 0.6f };
            Cover(visual, _figurehead);
            Recoat(visual, _paint, _figurehead);
            Waist(visual, new Color(0.66f, 0.46f, 0.12f));
            visual.AddChild(DesertCreatureModels.StatueEyes());
        }

        /// <summary>The ship's surgeon: the nurse's drip without her crosses.</summary>
        private static void Surgeon(Node3D visual)
        {
            Strip(visual);
            Dress(visual, Looks["Infermiere"]);
            Coat(visual, new Color(1.25f, 1.55f, 1.45f));
            Head(visual, DesertCreatureModels.Bandana(new Color(0.86f, 0.84f, 0.76f)), new Vector3(0f, 1.665f, 0.0f));
            Waist(visual, new Color(0.16f, 0.09f, 0.05f));
        }

        /// <summary>Takes away what makes the body a monk's: the staff and the pendant with their crosses, the halo and the monstrance.</summary>
        private static void Strip(Node3D visual)
        {
            foreach (string part in new[] { "legno", "metallo", "aureola", "ostensorio" })
                if (visual.FindChild(part, true, false) is MeshInstance3D mesh) mesh.Visible = false;
        }

        /// <summary>A plain coat of the monk's weave (no embroidery) over the whole habit, tinted.</summary>
        private static void Coat(Node3D visual, Color tint)
        {
            Recoat(visual, CoatCloth(tint), CoatCloth(tint * 0.5f));
        }

        private static StandardMaterial3D CoatCloth(Color tint)
        {
            tint.A = 1f;
            if (Coats.TryGetValue(tint, out StandardMaterial3D m)) return m;
            m = new StandardMaterial3D
            {
                AlbedoTexture = AssetLoader.LoadTextureOrNull("res://assets/Models/Monaco/Textures/monaco_stoffa_base.png"),
                AlbedoColor = tint,
                Roughness = 0.72f
            };
            var weave = AssetLoader.LoadTextureOrNull("res://assets/Models/Monaco/Textures/monaco_stoffa_normal.png");
            if (weave != null) { m.NormalEnabled = true; m.NormalTexture = weave; }
            return Coats[tint] = m;
        }

        private static void Recoat(Node node, Material outside, Material inside)
        {
            if (node is MeshInstance3D mi && mi.Mesh != null)
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    string name = mi.Mesh.SurfaceGetMaterial(s)?.ResourceName;
                    if (name is "M_stoffa" or "M_fibre") mi.SetSurfaceOverrideMaterial(s, outside);
                    else if (name == "M_stoffa_interno") mi.SetSurfaceOverrideMaterial(s, inside);
                }
            foreach (Node child in node.GetChildren()) Recoat(child, outside, inside);
        }

        private static void Head(Node3D visual, Node3D piece, Vector3 at) => Stick(visual, "testa", piece, at, Vector3.One);

        /// <summary>The men at the island's ropes are its crew: a tricorn on the old one, a kerchief on the others. Their
        /// heads are smaller than the monks'.</summary>
        public static void DressHauler(Node3D visual, int look, int k)
        {
            Color[] kerchiefs = { new(0.66f, 0.05f, 0.04f), new(0.05f, 0.30f, 0.36f), new(0.55f, 0.40f, 0.12f), new(0.86f, 0.84f, 0.76f) };
            Node3D piece = look == 0 ? DesertCreatureModels.Tricorn(false) : DesertCreatureModels.Bandana(kerchiefs[k % kerchiefs.Length]);
            Stick(visual, "Head", piece, new Vector3(0f, look == 0 ? 1.70f : 1.672f, 0.012f), Vector3.One * 0.68f);
        }

        private static void Waist(Node3D visual, Color color) =>
            Stick(visual, "spina", DesertCreatureModels.Sash(color, 0.185f, 0.165f), new Vector3(0f, 0.98f, -0.005f), Vector3.One);

        /// <summary>In the hand that held the staff, so the swing of the attack swings it.</summary>
        private static void Hand(Node3D visual, Node3D piece, float size = 1f) =>
            Stick(visual, "bastone", piece, new Vector3(0.27f, 1.02f, 0.37f), Vector3.One * size,
                Basis.FromEuler(new Vector3(Mathf.DegToRad(14f), 0f, 0f)));

        private static void Shoulders(Node3D visual)
        {
            if (visual.FindChild("Skeleton3D", true, false) is not Skeleton3D skeleton) return;
            foreach (string side in new[] { "d", "s" })
            {
                int arm = skeleton.FindBone("braccio_" + side);
                if (arm < 0) continue;
                Vector3 at = visual.GlobalTransform.AffineInverse() * (skeleton.GlobalTransform * skeleton.GetBoneGlobalRest(arm).Origin);
                Stick(visual, "clavicola_" + side, DesertCreatureModels.Epaulette(), new Vector3(at.X * 1.08f, at.Y + 0.075f, at.Z), Vector3.One);
            }
        }
    }
}
