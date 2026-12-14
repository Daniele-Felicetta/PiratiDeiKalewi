#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using Production.Economy;
using PryingEyes;
using PryingEyes.Cattedrale;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    public readonly struct PerkOffer
    {
        public readonly PerkId Id;
        public readonly string BookTitle;
        public readonly string Name;
        public readonly string Effect;
        public readonly Color Color;

        public PerkOffer(PerkId id, string bookTitle, string name, string effect, Color color)
        {
            Id = id;
            BookTitle = bookTitle;
            Name = name;
            Effect = effect;
            Color = color;
        }
    }

    public partial class BookStandNode : Node3D
    {
        public PerkOffer Perk { get; private set; }
        public bool Sealed { get; private set; }
        public bool Taken { get; private set; }

        private Node3D _book = null!;
        private OmniLight3D _glow = null!;
        private float _spin;
        private float _phase;
        private float _gone;
        private float _settle;
        private BibliotecaNode _library = null!;

        private const float HoverY = 1.32f;
        private const float LyingY = 0.972f;
        private const float BookScale = 1.35f;

        public static BookStandNode Create(BibliotecaNode lib, Vector3 localPos, PerkOffer perk, float phase)
        {
            var stand = new BookStandNode
            {
                Name = $"Leggio_{perk.Id}",
                Position = localPos,
                Perk = perk,
                _library = lib,
                _phase = phase
            };
            lib.AddChild(stand);

            var stone = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.34f, 0.31f), Roughness = 0.88f };
            var rune = new StandardMaterial3D { AlbedoColor = perk.Color, EmissionEnabled = true, Emission = perk.Color, EmissionEnergyMultiplier = 1.8f };
            if (Edition.Pirate) stand.AddChild(DesertPirateProps.StandBarrel());   // the cambusa's bottles stand on barrels
            else stand.AddChild(new MeshInstance3D { Name = "PedestalBase", Mesh = new CylinderMesh { TopRadius = 0.24f, BottomRadius = 0.32f, Height = 0.92f, RadialSegments = 16 }, Position = new Vector3(0f, 0.46f, 0f), MaterialOverride = stone });
            stand.AddChild(new MeshInstance3D { Name = "RuneRing", Mesh = new CylinderMesh { TopRadius = 0.26f, BottomRadius = 0.26f, Height = 0.02f, RadialSegments = 20 }, Position = new Vector3(0f, 0.925f, 0f), MaterialOverride = rune });

            var sb = new StaticBody3D();
            sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.66f, 0.92f, 0.66f) }, Position = new Vector3(0f, 0.46f, 0f) });
            stand.AddChild(sb);

            if (Edition.Pirate) stand.AddChild(stand._book = DesertPirateProps.Bottle(perk.Color));
            else stand._book = BuildBook(stand, perk.Color);
            stand._book.Position = new Vector3(0f, HoverY, 0f);
            stand._book.Scale = Vector3.One * BookScale;

            stand._glow = new OmniLight3D { Position = new Vector3(0f, 1.95f, 0f), LightColor = perk.Color, LightEnergy = 1.6f, OmniRange = 7f, OmniAttenuation = 2f }.Pooled();
            stand.AddChild(stand._glow);
            return stand;
        }

        public void SetOffer(PerkOffer perk)
        {
            Perk = perk;
            Sealed = false;
            Taken = false;
            _gone = 0f;
            _settle = 0f;
            _book.Visible = true;
            _book.Position = new Vector3(0f, HoverY, 0f);
            _book.Scale = Vector3.One * BookScale;
            _glow.LightColor = perk.Color;
            _glow.LightEnergy = 1.6f;
            _glow.Visible = true;
        }

        /// <summary>The Conte's window takes 40% off the books (Unity's Perks.PriceMul).</summary>
        public static float PriceMul = 1f;
        public static int PriceFor(PlayerPerks perks) => (int)MathF.Round(perks.NextPrice * PriceMul / 10f) * 10;

        public void Seal() { if (!Sealed && !Taken) Sealed = true; }
        public void Take() { Taken = true; }

        public string GetPrompt(PlayerPerks perks, int playerScore)
        {
            if (Taken) return string.Empty;
            if (Sealed) return Edition.T("IL LIBRO È SIGILLATO — ne è stato scelto un altro");
            if (perks.Has(Perk.Id)) return $"{Perk.BookTitle.ToUpperInvariant()} — {Perk.Name} ce l'hai già";
            if (perks.Full) return $"{Perk.BookTitle.ToUpperInvariant()} — i quattro posti sono pieni";
            int price = PriceFor(perks);
            return playerScore >= price
                ? $"{Perk.BookTitle.ToUpperInvariant()}: {Perk.Name.ToUpperInvariant()} — {Perk.Effect} — {price} punti"
                : $"{Perk.BookTitle.ToUpperInvariant()}: {Perk.Name.ToUpperInvariant()} — {price} punti (ti mancano {price - playerScore})";
        }

        public bool TryBuy(IDesertWorldServices world, PlayerPerks perks)
        {
            if (Sealed || Taken || perks.Full || perks.Has(Perk.Id)) return false;
            if (!world.TrySpendPoints(PriceFor(perks))) return false;
            perks.Add(Perk.Id);
            _library.OnStandBought(this);
            return true;
        }

        public override void _Process(double delta)
        {
            float dt = (float)delta;
            if (Taken)
            {
                _gone += dt;
                float k = Math.Clamp(_gone / 0.9f, 0f, 1f);
                _book.Position = new Vector3(0f, HoverY + k * 0.9f, 0f);
                _book.Scale = Vector3.One * (BookScale * (1f - k * k));
                _spin += Mathf.DegToRad(420f) * dt;
                _book.Rotation = new Vector3(Mathf.DegToRad(20f), _spin, 0f);
                _glow.LightEnergy = Mathf.Lerp(3.2f, 0f, k);
                if (k >= 1f) { _book.Visible = false; _glow.Visible = false; }
                return;
            }
            if (Sealed)
            {
                _settle = MathF.Min(1f, _settle + dt / 0.7f);
                float k = _settle * _settle * (3f - 2f * _settle);
                _book.Position = new Vector3(0f, Mathf.Lerp(_book.Position.Y, LyingY, k), 0f);
                _book.Rotation = _book.Rotation.Lerp(new Vector3(0f, _spin, 0f), k);
                _glow.LightEnergy = Mathf.Lerp(1.6f, 0f, k);
                if (_settle >= 1f) _glow.Visible = false;
                return;
            }
            _spin += Mathf.DegToRad(62f) * dt;
            float t = (float)Time.GetTicksMsec() * 0.001f + _phase;
            _book.Position = new Vector3(0f, HoverY + 0.055f * Mathf.Sin(t * 1.7f), 0f);
            _book.Rotation = new Vector3(Mathf.DegToRad(20f + 4f * Mathf.Sin(t * 1.1f)), _spin, 0f);
        }

        private static Node3D BuildBook(Node3D parent, Color glowColor)
        {
            var b = new Node3D { Name = "Book" };
            parent.AddChild(b);
            var leather = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.10f, 0.07f), Roughness = 0.85f };
            var paper = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.79f, 0.68f), Roughness = 0.90f };
            var brass = new StandardMaterial3D { AlbedoColor = new Color(0.82f, 0.64f, 0.24f), Metallic = 0.88f, Roughness = 0.30f };
            var seal = new StandardMaterial3D { AlbedoColor = glowColor, EmissionEnabled = true, Emission = glowColor, EmissionEnergyMultiplier = 2.8f };

            b.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.205f, 0.012f, 0.285f) }, Position = new Vector3(0f, -0.031f, 0f), MaterialOverride = leather });
            b.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.205f, 0.012f, 0.285f) }, Position = new Vector3(0f, 0.031f, 0f), MaterialOverride = leather });
            b.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.016f, 0.074f, 0.285f) }, Position = new Vector3(-0.1f, 0f, 0f), MaterialOverride = leather });
            b.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.19f, 0.052f, 0.27f) }, Position = new Vector3(0.004f, 0f, 0f), MaterialOverride = paper });
            b.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.012f, 0.078f, 0.07f) }, Position = new Vector3(0.099f, 0f, 0f), MaterialOverride = brass });
            b.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.048f, BottomRadius = 0.048f, Height = 0.004f, RadialSegments = 14 }, Position = new Vector3(0f, 0.039f, 0f), MaterialOverride = seal });
            return b;
        }
    }
}
