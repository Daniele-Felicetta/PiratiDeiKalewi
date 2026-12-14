#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using GodotKit;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;
using PryingEyes.Proc;

using ProcTheme = PryingEyes.Proc.Theme;
using ProcSide = PryingEyes.Proc.Side;

namespace DesertPrototype
{
    /// <summary>
    /// Unity's Scrigno: the mystery chest. In a dungeon's shop it costs 950 points a turn; the tall towers hold free ones
    /// that open once. The lid goes up, the weapons rise one after another, ever more slowly, until one stays for nine
    /// seconds: take it, or it goes back in and the points are lost.
    /// </summary>
    public partial class ScrignoChestNode : Node3D
    {
        public const int ShopPrice = 950;
        private const float Unlatch = 0.18f, OpenDur = 1.30f, RollAt = 1.0f, RollTime = 3.2f, OfferTime = 9f,
            CloseDelay = 0.25f, CloseDur = 0.62f, LidMax = 116f, RestY = 0.52f, ShowY = 0.98f;

        private enum ChestState { Closed, Rolling, Offering, Closing }

        public int Price;
        public int MinGrade = 3;
        public bool OneShot = true;
        /// <summary>The floor the chest stands on: the deeper, the likelier the high grades.</summary>
        public int Depth = 1;
        public bool Spent { get; private set; }
        public string? OfferedWeaponId { get; private set; }
        public bool IsOffering => _phase == ChestState.Offering;
        public Action? OnSpent;
        /// <summary>While this says why, the chest stays shut and says so.</summary>
        public Func<string?>? Shut;

        private Node3D _lidPivot = null!;
        private Node3D _show = null!;
        private OmniLight3D _glow = null!;
        private ChestState _phase;
        private float _t;
        private float _nextSwap;
        private int _shown;

        public static ScrignoChestNode Build(Node3D parent, Vector3 pos, float yawDeg, int price, int minGrade, bool oneShot)
        {
            var chest = new ScrignoChestNode
            {
                Name = "ScrignoChest",
                Position = pos,
                Rotation = new Vector3(0f, Mathf.DegToRad(yawDeg), 0f),
                Price = price,
                MinGrade = minGrade,
                OneShot = oneShot
            };
            parent.AddChild(chest);

            // blackened wood, rusty iron, and an eye for a lock
            var wood = new StandardMaterial3D { AlbedoColor = new Color(0.17f, 0.11f, 0.07f), Roughness = 0.72f };
            var iron = new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.25f, 0.18f), Metallic = 0.7f, Roughness = 0.48f };
            Vector3 front = new(Mathf.Pi * 0.5f, 0f, 0f);
            void Box(Node3D on, Vector3 size, Vector3 at, Material mat, float pitch = 0f) =>
                on.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, Rotation = new Vector3(pitch, 0f, 0f), MaterialOverride = mat });
            void Disc(float radius, float z, Color color, float glow) => chest.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = 0.012f, RadialSegments = 20 },
                Position = new Vector3(0f, 0.23f, z), Rotation = front,
                MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.25f, EmissionEnabled = glow > 0f, Emission = color, EmissionEnergyMultiplier = glow }
            });

            // hollow, with a dull heap of old coin that the open lid uncovers
            Box(chest, new Vector3(1.29f, 0.06f, 0.66f), new Vector3(0f, 0.03f, 0f), iron);
            foreach (float z in new[] { -0.29f, 0.29f })
            {
                Box(chest, new Vector3(1.25f, 0.50f, 0.05f), new Vector3(0f, 0.25f, z), wood);
                Box(chest, new Vector3(1.29f, 0.05f, 0.075f), new Vector3(0f, 0.49f, z), iron);
                foreach (float x in new[] { -0.61f, -0.38f, 0.38f, 0.61f })
                    Box(chest, new Vector3(0.055f, 0.50f, 0.065f), new Vector3(x, 0.25f, z), iron);
            }
            foreach (float x in new[] { -0.60f, 0.60f })
            {
                Box(chest, new Vector3(0.05f, 0.50f, 0.58f), new Vector3(x, 0.25f, 0f), wood);
                Box(chest, new Vector3(0.075f, 0.05f, 0.58f), new Vector3(x, 0.49f, 0f), iron);
            }
            Box(chest, new Vector3(1.16f, 0.03f, 0.54f), new Vector3(0f, 0.24f, 0f),
                new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.17f, 0.06f), Metallic = 0.8f, Roughness = 0.55f });
            if (PryingEyes.Edition.Pirate)
            {
                // a brass lock plate with its keyhole instead of the eye
                Disc(0.090f, 0.315f, new Color(0.78f, 0.58f, 0.20f), 0f);
                Disc(0.028f, 0.322f, new Color(0.01f, 0.005f, 0.005f), 0f);
                Box(chest, new Vector3(0.022f, 0.058f, 0.008f), new Vector3(0f, 0.195f, 0.324f),
                    new StandardMaterial3D { AlbedoColor = new Color(0.01f, 0.005f, 0.005f) });
            }
            else
            {
                Disc(0.095f, 0.315f, new Color(0.30f, 0.22f, 0.16f), 0f);
                Disc(0.062f, 0.322f, new Color(0.62f, 0.07f, 0.05f), 1.3f);
                Disc(0.020f, 0.329f, new Color(0.01f, 0.005f, 0.005f), 0f);
            }

            // the barrel lid, stave by stave, with two bands over it
            chest._lidPivot = new Node3D { Name = "LidPivot", Position = new Vector3(0f, 0.50f, -0.31f) };
            chest.AddChild(chest._lidPivot);
            const float R = 0.31f;
            const int Staves = 6;
            for (int i = 0; i < Staves; i++)
            {
                float a = (i + 0.5f) * Mathf.Pi / Staves, width = R * Mathf.Pi / Staves + 0.012f;
                var radial = new Vector3(0f, Mathf.Sin(a), Mathf.Cos(a));
                Vector3 mid = new Vector3(0f, 0f, R) + radial * R * 0.97f;
                Box(chest._lidPivot, new Vector3(1.25f, 0.035f, width), mid, wood, Mathf.Pi * 0.5f - a);
                foreach (float x in new[] { -0.38f, 0.38f })
                    Box(chest._lidPivot, new Vector3(0.055f, 0.045f, width), mid + radial * 0.006f + new Vector3(x, 0f, 0f), iron, Mathf.Pi * 0.5f - a);
            }
            foreach (float x in new[] { -0.61f, 0.61f })
            {
                Box(chest._lidPivot, new Vector3(0.04f, R * 0.62f, R * 1.85f), new Vector3(x, R * 0.31f, R), wood);
                Box(chest._lidPivot, new Vector3(0.042f, R * 0.34f, R * 1.15f), new Vector3(x, R * 0.78f, R), wood);
            }

            // the weapon on show: sideways to whoever stands in front, and mirrored back like anything seen in the world
            chest._show = new Node3D { Name = "Offer", Position = new Vector3(0f, RestY, 0f), Scale = Handedness.Mirror, Visible = false };
            chest.AddChild(chest._show);
            chest._glow = new OmniLight3D
            {
                Position = new Vector3(0f, 0.75f, 0.15f),
                LightColor = new Color(0.55f, 0.82f, 1.0f),
                LightEnergy = 0.9f,
                OmniRange = 2.6f,
                Visible = false
            };
            chest.AddChild(chest._glow);

            var body = new StaticBody3D();
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.28f, 0.72f, 0.68f) }, Position = new Vector3(0f, 0.36f, 0f) });
            chest.AddChild(body);
            return chest;
        }

        public string GetPrompt(int playerScore)
        {
            if (Spent) return string.Empty;
            if (_phase == ChestState.Offering && OfferedWeaponId != null)
            {
                var def = DesertCatalog.FindWeaponDef(OfferedWeaponId);
                return def == null ? "PRENDI" : $"PRENDI {def.name} — {def.cls.ToLowerInvariant()}, grado {def.grade}";
            }
            if (_phase != ChestState.Closed) return string.Empty;
            if (Shut?.Invoke() is { Length: > 0 } why) return why;
            if (Price <= 0) return "SCRIGNO ANTICO — un'arma rara, gratis";
            return playerScore >= Price ? $"SCRIGNO — un'arma a caso — {Price} punti" : $"SCRIGNO — un'arma a caso — {Price} punti (ti mancano {Price - playerScore})";
        }

        /// <summary>Pays and sets the roll going, or hands over the weapon on show (the only time it returns true).</summary>
        public bool TryInteract(IDesertWorldServices? world, Func<string, bool> owns, out string? grantedWeaponId)
        {
            grantedWeaponId = null;
            if (Spent) return false;
            if (_phase == ChestState.Offering)
            {
                grantedWeaponId = OfferedWeaponId;
                Spent = OneShot;
                Close();
                OnSpent?.Invoke();
                return true;
            }
            if (_phase != ChestState.Closed) return false;
            if (Shut?.Invoke() is { Length: > 0 }) return false;
            if (Price > 0 && (world == null || !world.TrySpendPoints(Price))) return false;

            OfferedWeaponId = PickWeaponId(owns, Depth, MinGrade);
            _phase = ChestState.Rolling;
            _t = 0f;
            _nextSwap = RollAt;
            return false;
        }

        public override void _Process(double delta)
        {
            if (_phase == ChestState.Closed) return;
            _t += (float)delta;
            if (_phase == ChestState.Rolling)
            {
                Lid(Smooth((_t - Unlatch) / (OpenDur - Unlatch)));
                if (_t < RollAt) return;
                float k = Math.Min(1f, (_t - RollAt) / RollTime);
                _show.Visible = _glow.Visible = true;
                _show.Position = new Vector3(0f, Mathf.Lerp(RestY, ShowY, Smooth(k * 2.6f)), 0f);
                if (k >= 1f)
                {
                    Show(OfferedWeaponId!);
                    _phase = ChestState.Offering;
                    _t = 0f;
                }
                else if (_t >= _nextSwap)
                {
                    var defs = DesertCatalog.WeaponDefinitions;
                    _shown = (_shown + 1 + (int)(GD.Randi() % 5)) % defs.Length;
                    Show(defs[_shown].id);
                    _nextSwap = _t + Mathf.Lerp(0.09f, 0.42f, k * k);
                }
            }
            else if (_phase == ChestState.Offering)
            {
                _show.Position = new Vector3(0f, ShowY + Mathf.Sin(_t * 3f) * 0.035f, 0f);
                if (_t >= OfferTime) Close();
            }
            else
            {
                // first the weapon goes back in, then the lid drops
                _show.Position = new Vector3(0f, Mathf.Lerp(ShowY, RestY, Smooth(_t / CloseDelay)), 0f);
                float fall = Math.Clamp((_t - CloseDelay) / CloseDur, 0f, 1f);
                _show.Visible = _glow.Visible = _t < CloseDelay;
                Lid(1f - fall * fall);
                if (fall >= 1f) _phase = ChestState.Closed;
            }
        }

        private void Close()
        {
            _phase = ChestState.Closing;
            _t = 0f;
        }

        private void Lid(float open) => _lidPivot.Rotation = new Vector3(-Mathf.DegToRad(LidMax * open), 0f, 0f);

        private static float Smooth(float x)
        {
            x = Math.Clamp(x, 0f, 1f);
            return x * x * (3f - 2f * x);
        }

        private void Show(string weaponId)
        {
            foreach (Node old in _show.GetChildren()) { _show.RemoveChild(old); old.QueueFree(); }
            Node3D model = AssetLoader.InstantiateOrFallback($"res://assets/Models/Armi/{weaponId}.fbx", () => new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.10f, 0.44f) }
            });
            var side = new Node3D { Rotation = new Vector3(0f, Mathf.Pi * 0.5f, 0f) };
            model.Position = -AssetLoader.ModelBounds(model).GetCenter();
            side.AddChild(model);
            _show.AddChild(side);
        }

        /// <summary>Unity's PickWeapon: one you do not carry, never the starting pistol, weighted by grade and depth.</summary>
        public static string PickWeaponId(Func<string, bool> owns, int depth, int minGrade)
        {
            float[] shallow = { 30f, 28f, 22f, 12f, 5f }, deep = { 8f, 16f, 26f, 30f, 22f };
            float f = Math.Clamp((depth - 1) / 6f, 0f, 1f);
            var pool = new List<(string Id, float Weight)>();
            float sum = 0f;
            // a tower's treasure asks for a high grade; with all of those already carried, any other will do
            for (int pass = 0; pass < 2 && pool.Count == 0; pass++)
                foreach (var w in DesertCatalog.WeaponDefinitions)
                {
                    if (w.id == "p9_pieta" || w.cityOnly || w.grade < (pass == 0 ? minGrade : 1) || owns(w.id)) continue;
                    int g = Math.Clamp(w.grade, 1, 5) - 1;
                    float weight = Mathf.Lerp(shallow[g], deep[g], f);
                    pool.Add((w.id, weight));
                    sum += weight;
                }
            if (pool.Count == 0) return "p9_pieta";
            float r = GD.Randf() * sum;
            foreach (var (id, weight) in pool)
            {
                r -= weight;
                if (r <= 0f) return id;
            }
            return pool[^1].Id;
        }
    }
}
