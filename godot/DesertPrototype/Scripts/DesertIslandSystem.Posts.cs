using Godot;
using GodotKit;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>What the player uses on the island: the bell that hires a man (a timber gallows with the bronze bell, the
    /// lectern with the ledger and the board that says what it is for) and the lever that stops the men or lets them go on.
    /// The translation of Unity's DesertIslandBody.Posts.cs: same pieces, same numbers.</summary>
    public partial class DesertIslandSystem
    {
        /// <summary>Where the board of the bell stands, west of the gallows (x in the frame of the gallows, m): its frame is a
        /// metre clear of the west post, so that one can walk between them.</summary>
        private const float BoardX = -3.9f;
        private static readonly Color BellBronze = new(0.66f, 0.44f, 0.17f);

        /// <summary>The lines on the board at the bell: what the bell is for, and how things stand now.</summary>
        public string HireBoardText()
        {
            int men = HaulersHired;
            string uomini = men == 1 ? "1 UOMO" : $"{men} UOMINI";
            string now = men == 0
                ? "ORA: NESSUN UOMO, L'ISOLA È FERMA"
                : $"ORA: {uomini} · {(Halted ? "FRENATA" : _speed < 0.05f ? "SI METTE IN MOTO" : _speed.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " m/s")} · {Mathf.RoundToInt(_path)} m";
            string next;
            if (men >= DesertIsland.MaxMen) next = "TUTTI GLI UOMINI SONO ALLE CORDE";
            else
            {
                DesertIsland.HireCost c = DesertIsland.Cost(men);
                next = $"IL PROSSIMO: {c.points} punti, {Risorse.Testo(MaterialsFor(c))}";
            }
            return $"ASSOLDA GLI UOMINI CHE TIRANO L'ISOLA\nDa sola non si muove: più uomini tirano le corde, più va veloce.\nSUONA LA CAMPANA per assoldarne uno\n{now}\n{next}";
        }

        private void BuildHireAndHaltPosts()
        {
            float top = DesertIsland.FloorY + DesertIsland.DeckY;

            // ---- the bell: a timber gallows with the bronze bell, and a stone lectern with the ledger where the men are
            // signed on. The board stands on its own a few steps west, facing north (the side one comes from), with a
            // lantern over it
            var hire = new StaticBody3D { Name = "HireBellPost", Position = new Vector3(HirePosition.X, top, HirePosition.Z) };
            AddChild(hire);
            var m = new IslandMesh { Surf = IslandMesh.Organic };
            for (int s = -1; s <= 1; s += 2)
            {
                m.Box(new Vector3(1.25f * s, 1.55f, 0f), new Vector3(0.24f, 3.1f, 0.24f), PierTimber);
                m.Beam(new Vector3(1.25f * s, 2.25f, 0f), new Vector3(0.55f * s, 2.98f, 0f), 0.12f, 0.12f, PierTimber);
            }
            m.Beam(new Vector3(-1.4f, 3.06f, 0f), new Vector3(1.4f, 3.06f, 0f), 0.26f, 0.28f, PierTimber);
            m.Surf = IslandMesh.Stone;
            m.Box(new Vector3(0f, 0.5f, 0.9f), new Vector3(1.0f, 1.0f, 0.6f), PierStone);
            m.Box(new Vector3(0f, 1.05f, 0.9f), new Vector3(1.16f, 0.1f, 0.74f), PierDark);
            m.Surf = IslandMesh.Organic;
            m.Box(new Vector3(0f, 1.14f, 0.9f), new Vector3(0.52f, 0.08f, 0.4f), new Color(0.78f, 0.72f, 0.56f));
            for (int s = -1; s <= 1; s += 2) m.Box(new Vector3(BoardX + 1.32f * s, 1.65f, -0.1f), new Vector3(0.2f, 3.3f, 0.2f), PierTimber);
            m.Beam(new Vector3(BoardX - 1.5f, 3.2f, -0.1f), new Vector3(BoardX + 1.5f, 3.2f, -0.1f), 0.22f, 0.22f, PierTimber);
            m.Box(new Vector3(BoardX, 1.9f, 0f), new Vector3(2.8f, 1.5f, 0.07f), new Color(0.17f, 0.11f, 0.07f));
            m.Box(new Vector3(BoardX, 1.9f, -0.03f), new Vector3(2.9f, 1.6f, 0.03f), PierTimber);
            m.Surf = IslandMesh.Smooth;
            m.Beam(new Vector3(BoardX, 3.16f, 0f), new Vector3(BoardX, 3.16f, 0.16f), 0.045f, 0.045f, PierIron);          // the arm the lantern hangs from
            m.Box(new Vector3(BoardX, 3.1f, 0.14f), new Vector3(0.02f, 0.1f, 0.02f), PierIron);
            m.Lantern(new Vector3(BoardX, 2.76f, 0.14f), 0.26f, 0.3f, PierIron, PierLamp);
            AttachIslandMesh(hire, m);

            Solid(hire, new Vector3(0f, 0.55f, 0.9f), new Vector3(1.0f, 1.1f, 0.6f));
            for (int s = -1; s <= 1; s += 2)
            {
                Solid(hire, new Vector3(1.25f * s, 1.55f, 0f), new Vector3(0.24f, 3.1f, 0.24f));
                Solid(hire, new Vector3(BoardX + 1.32f * s, 1.65f, -0.1f), new Vector3(0.2f, 3.3f, 0.2f));
            }

            _hireBoardLabel = new Label3D
            {
                Text = HireBoardText(),
                Modulate = new Color(0.95f, 0.86f, 0.62f),
                FontSize = 44,
                OutlineSize = 0,
                PixelSize = 0.0028f,
                Width = 2.6f / 0.0028f,
                AutowrapMode = TextServer.AutowrapMode.Word,
                HorizontalAlignment = HorizontalAlignment.Left,
                Position = new Vector3(BoardX + 1.3f, 1.9f, 0.045f),         // left-aligned text starts at the node
                Scale = Handedness.Mirror                                    // and runs towards -x
            };
            hire.AddChild(_hireBoardLabel);

            _bellPivot = new Node3D { Name = "BellPivot", Position = new Vector3(0f, 3.0f, 0f) };
            hire.AddChild(_bellPivot);
            var bell = new IslandMesh { Surf = IslandMesh.Smooth };
            bell.Frustum(Vector3.Zero, new Vector3(0f, -0.14f, 0f), 0.05f, 0.05f, 8, PierIron);
            bell.Frustum(new Vector3(0f, -0.14f, 0f), new Vector3(0f, -0.62f, 0f), 0.13f, 0.34f, 16, BellBronze, true, false);
            bell.Frustum(new Vector3(0f, -0.14f, 0f), new Vector3(0f, -0.62f, 0f), 0.10f, 0.31f, 16, new Color(0.34f, 0.22f, 0.09f), false, false, true);          // the inside, seen from under it
            bell.Frustum(new Vector3(0f, -0.62f, 0f), new Vector3(0f, -0.71f, 0f), 0.34f, 0.37f, 16, new Color(0.52f, 0.34f, 0.13f), false, false);
            bell.Frustum(new Vector3(0f, -0.66f, 0f), new Vector3(0f, -0.84f, 0f), 0.04f, 0.07f, 8, PierIron);
            AttachIslandMesh(_bellPivot, bell);

            // ---- the lever: a stone stand with a long timber handle, forward when the men go, back when they are stopped
            var halt = new StaticBody3D { Name = "HaltLeverPost", Position = new Vector3(HaltPosition.X, top, HaltPosition.Z) };
            AddChild(halt);
            var l = new IslandMesh { Surf = IslandMesh.Stone };
            l.Box(new Vector3(0f, 0.45f, 0f), new Vector3(0.72f, 0.9f, 0.72f), PierStone);
            l.Box(new Vector3(0f, 0.95f, 0f), new Vector3(0.9f, 0.1f, 0.9f), PierDark);
            l.Surf = IslandMesh.Smooth;
            l.Box(new Vector3(0f, 1.02f, 0f), new Vector3(0.16f, 0.05f, 0.62f), PierIron);
            AttachIslandMesh(halt, l);
            Solid(halt, new Vector3(0f, 0.5f, 0f), new Vector3(0.72f, 1.0f, 0.72f));

            _haltLeverPivot = new Node3D { Name = "HaltArm", Position = new Vector3(0f, 1.02f, 0f), Rotation = new Vector3(Mathf.DegToRad(_haltLeverAngleDeg), 0f, 0f) };
            halt.AddChild(_haltLeverPivot);
            var arm = new IslandMesh { Surf = IslandMesh.Organic };
            arm.Beam(Vector3.Zero, new Vector3(0f, 1.3f, 0f), 0.1f, 0.1f, PierTimber);
            arm.Surf = IslandMesh.Smooth;
            arm.Knob(new Vector3(0f, 1.36f, 0f), 0.11f, PierIron);
            AttachIslandMesh(_haltLeverPivot, arm);
        }

        /// <summary>A mesh of <see cref="IslandMesh"/> under a node: lowered by the lift its vertices carry.</summary>
        private MeshInstance3D AttachIslandMesh(Node3D parent, IslandMesh mesh)
        {
            var instance = new MeshInstance3D { Mesh = mesh.ToMesh(FixtureMaterial()), Position = new Vector3(0f, -IslandMesh.Lift, 0f) };
            parent.AddChild(instance);
            return instance;
        }

        private static void Solid(Node3D body, Vector3 centre, Vector3 size) =>
            body.AddChild(new CollisionShape3D { Position = centre, Shape = new BoxShape3D { Size = size } });
    }
}
