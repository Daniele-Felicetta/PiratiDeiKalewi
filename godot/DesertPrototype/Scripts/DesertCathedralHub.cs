#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using GodotKit;
using Production.Economy;
using PryingEyes;
using PryingEyes.Cattedrale;
using PryingEyes.Proc;

namespace DesertPrototype
{
    /// <summary>Something in the cathedral used with F, as Unity's HubCosa. The node sits at the point you walk up to.</summary>
    public partial class HubThingNode : Node3D
    {
        public string Id = "";                              // the work or the market offer
        public float Radius = 2.2f;
        public Func<string> Describe = () => "";
        public Func<string?> Act = () => null;              // returns what to tell the player
    }

    /// <summary>
    /// What the cathedral shows for each work, as Unity's RoomKits.Hub: a building site until it is built, its
    /// furnishing afterwards; the four market stalls on the sagrato and the register in the narthex.
    /// Left out on purpose: the blessing candles and the catacomb gates, which do nothing in the desert.
    /// </summary>
    public partial class DesertCathedralWorks
    {
        // plan directions (Unity's forward is North)
        private static readonly Vector3 North = new(0f, 0f, 1f), South = new(0f, 0f, -1f), East = new(1f, 0f, 0f), West = new(-1f, 0f, 0f);
        private static readonly Color Warm = new(1f, 0.70f, 0.40f);
        private static readonly Color Lantern = new(1f, 0.78f, 0.50f);
        private static readonly Color CandleLight = new(1f, 0.70f, 0.38f);

        private readonly List<HubThingNode> _hubThings = new();
        private Node? _register;
        private Node3D? _registerReader;

        /// <summary>Split screen: who reads the register next and the cell it opens in (unset: player 1, whole screen).</summary>
        public Node3D? Reader { get; set; }
        public Control? ReaderCell { get; set; }
        private Vector3 _registerAt;

        private StandardMaterial3D _wood = null!, _stone = null!, _paper = null!, _iron = null!, _brass = null!;

        public IReadOnlyList<HubThingNode> HubThings => _hubThings;
        public bool RegisterOpen => _register != null && IsInstanceValid(_register);

        /// <summary>Supplies are used on the spot: the desert has no expedition to take them on.</summary>
        public Func<string, bool>? CanUseSupply { get; set; }
        public Action<string>? UseSupply { get; set; }

        public HubThingNode? FindHubThing(Vector3 eye)
        {
            HubThingNode? best = null;
            float bestD = float.MaxValue;
            foreach (var t in _hubThings)
            {
                if (!IsInstanceValid(t)) continue;
                float d = t.GlobalPosition.DistanceTo(eye);
                if (d <= t.Radius && d < bestD) { best = t; bestD = d; }
            }
            return best;
        }

        // ------------------------------------------------------------------ building sites

        public string CostText(Bundle cost)
        {
            var sb = new StringBuilder();
            foreach (var r in Risorse.Tutte)
            {
                int need = cost[r.id];
                if (need <= 0) continue;
                if (sb.Length > 0) sb.Append("  ·  ");
                sb.Append(r.nome).Append(' ').Append(Math.Min(Bank.Get(r.id), need)).Append('/').Append(need);
            }
            return sb.ToString();
        }

        public string DescribeWork(string id)
        {
            var d = Opere.Of(id);
            if (d == null || CathedralWorks.Stands(id)) return "";
            string name = d.nome.ToUpperInvariant();
            switch (CathedralWorks.CanBuild(id, Bank))
            {
                case WorkTree.Check.Locked:
                    var first = new List<string>();
                    foreach (string need in d.richiede)
                        if (!CathedralWorks.Stands(need)) first.Add(Opere.Of(need).nome);
                    return $"{name} — prima: {string.Join(", ", first)}";
                case WorkTree.Check.Ok:
                    return $"COSTRUISCI {name} — {CostText(d.costo)}\n{d.effetto}";
                default:
                    return $"{name} — {CostText(d.costo)}\n{d.effetto}  ·  {(Followed == id ? "è il tuo progetto" : "usa per seguirla")}";
            }
        }

        private string? UseWork(string id)
        {
            var d = Opere.Of(id);
            if (d == null) return null;
            return TryBuildWork(id) switch
            {
                WorkTree.Check.Unaffordable => "Mancano " + Risorse.Testo(Bank.Missing(d.costo)) + ". " + Follow(id),
                WorkTree.Check.Locked => "Prima servono le opere che la reggono. " + Follow(id),
                _ => null   // built: OnWorkBuilt tells it
            };
        }

        // ------------------------------------------------------------------ the market

        private static string? SupplyOf(Market.Offer offer)
        {
            foreach (var e in offer.Goods)
                if (Rifornimenti.Is(e.Key)) return e.Key;
            return null;
        }

        private static string SupplyEffect(string id) => id switch
        {
            Rifornimenti.Acquasanta => Edition.T("un'acqua santa in più, subito"),
            Rifornimenti.Carillon => "un carillon in più, subito",
            Rifornimenti.Mina => "una mina in più, subito",
            Rifornimenti.Lettera => "+500 punti, subito",
            Rifornimenti.Cero => Edition.T("il libro della Rinascita, subito"),
            _ => ""
        };

        public string DescribeOffer(string id)
        {
            if (!CathedralMarket.Exists(id)) return "";
            var o = CathedralMarket.Get(id);
            if (o.Goods[Risorse.Oboli] > 0)
            {
                int have = 0;
                foreach (var e in o.Price) have = Bank.Get(e.Key);
                return Edition.F($"VENDI {Risorse.Testo(o.Price).ToUpperInvariant()} — {o.Goods[Risorse.Oboli]} OBOLI  (ne hai {have})");
            }
            int left = CathedralMarket.Left(id);
            string stock = left < 0 ? "" : left == 0 ? "  ·  esaurito fino a domani" : $"  ·  ne restano {left}";
            string? supply = SupplyOf(o);
            string effect = supply == null ? "" : "\n" + SupplyEffect(supply);
            string deal = "";
            foreach (var banco in Listino.Banchi)
                if (Giro.Affare(Round, banco) == id) deal = "  ·  AFFARE DI QUESTO GIRO";
            return Edition.F($"COMPRA {Risorse.Testo(o.Goods).ToUpperInvariant()} — {o.Price[Risorse.Oboli]} OBOLI{stock}{deal}{effect}  (hai {BankOboli} oboli)");
        }

        public string? UseOffer(string id)
        {
            if (!CathedralMarket.Exists(id)) return null;
            var o = CathedralMarket.Get(id);
            string? supply = SupplyOf(o);
            if (supply != null && CanUseSupply?.Invoke(supply) == false) return "Adesso non puoi portarne altri.";
            switch (TryBuyMarketOffer(id))
            {
                case Market.Check.Ok:
                    if (supply != null && Bank.TryWithdraw(supply, o.Goods[supply])) UseSupply?.Invoke(supply);
                    return o.Goods[Risorse.Oboli] > 0 ? $"Venduto: {Risorse.Testo(o.Price)}." : $"Comprato: {Risorse.Testo(o.Goods)}.";
                case Market.Check.SoldOut:
                    return "Esaurito: il mercante si rifornisce domani.";
                case Market.Check.Unaffordable:
                    return "Mancano " + Risorse.Testo(Bank.Missing(o.Price)) + ".";
                default:
                    return null;
            }
        }

        // ------------------------------------------------------------------ the register

        private void ToggleRegister(Vector3 at)
        {
            Node3D? reader = Reader ?? Viewer;
            if (RegisterOpen)
            {
                bool theirs = _registerReader == reader;
                CloseRegister();
                if (theirs) return;
            }
            _registerAt = at;
            _registerReader = reader;

            var back = new ColorRect { Color = new Color(0f, 0f, 0f, 0.86f), AnchorLeft = 0.08f, AnchorRight = 0.92f, AnchorTop = 0.05f, AnchorBottom = 0.95f };
            if (ReaderCell != null && IsInstanceValid(ReaderCell))
            {
                back.Name = "RegistroFabbrica";
                ReaderCell.AddChild(back);
                _register = back;
            }
            else
            {
                var layer = new CanvasLayer { Name = "RegistroFabbrica", Layer = 20 };
                AddChild(layer);
                layer.AddChild(back);
                _register = layer;
            }
            var margin = new MarginContainer { AnchorRight = 1f, AnchorBottom = 1f };
            foreach (string side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
                margin.AddThemeConstantOverride(side, 16);
            back.AddChild(margin);
            var page = new VBoxContainer();
            margin.AddChild(page);

            var head = Line(Edition.F($"[b]Il registro della Fabbrica — {CathedralWorks.BuiltCount}/{CathedralWorks.All.Count} opere[/b]\n") +
                            $"[color=#c8b48a]Magazzino:[/color] {Risorse.Testo(Bank.Snapshot(), "vuoto")}", 15);
            head.FitContent = true;
            page.AddChild(head);

            var columns = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            columns.AddThemeConstantOverride("separation", 18);
            page.AddChild(columns);

            var rows = new List<string>();
            foreach (var d in Opere.Elenco)
            {
                bool built = CathedralWorks.Stands(d.id);
                string state = built ? "[color=#8fd18f]fatta[/color]"
                    : CathedralWorks.CanBuild(d.id, Bank) == WorkTree.Check.Ok ? "[color=#ffd36b]si può costruire[/color]"
                    : CathedralWorks.Unlocked(d.id) ? "[color=#bbbbbb]da fare[/color]" : "[color=#777777]bloccata[/color]";
                string cost = built ? "" : "  —  " + CostText(d.costo);
                string mine = Followed == d.id ? "  [color=#ffd36b]· il tuo progetto[/color]" : "";
                rows.Add($"[b]{d.nome}[/b] · {state}{cost}{mine}\n[color=#a9a9a9]{d.effetto}[/color]\n");
            }
            int half = (rows.Count + 1) / 2;
            columns.AddChild(Line(string.Concat(rows.GetRange(0, half)), 11));
            columns.AddChild(Line(string.Concat(rows.GetRange(half, rows.Count - half)), 11));

            static RichTextLabel Line(string bbcode, int size)
            {
                var label = new RichTextLabel { BbcodeEnabled = true, Text = bbcode, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                label.AddThemeFontSizeOverride("normal_font_size", size);
                label.AddThemeFontSizeOverride("bold_font_size", size);
                return label;
            }
        }

        public void CloseRegister()
        {
            if (_register != null && IsInstanceValid(_register)) _register.QueueFree();
            _register = null;
        }

        public override void _Process(double delta)
        {
            if (_register == null) return;
            Node3D? reader = _registerReader;
            if (reader == null || !IsInstanceValid(reader) || reader.GlobalPosition.DistanceTo(ToGlobal(_registerAt)) > 4.5f)
                CloseRegister();
        }

        // ------------------------------------------------------------------ furnishing

        private readonly record struct Inner(float X0, float X1, float Z0, float Z1)
        {
            public Vector3 Centre => new((X0 + X1) * 0.5f, 0f, (Z0 + Z1) * 0.5f);
            public static Inner Of(Room r) => new(r.x0 * 0.1f + 0.15f, r.x1 * 0.1f - 0.15f, r.z0 * 0.1f + 0.15f, r.z1 * 0.1f - 0.15f);
        }

        private void BuildHubWorks(Node3D parent, Plan plan)
        {
            _wood = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.22f, 0.15f), Roughness = 0.85f };
            _stone = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.51f, 0.45f), Roughness = 0.92f };
            _paper = new StandardMaterial3D { AlbedoColor = new Color(0.82f, 0.76f, 0.62f), Roughness = 0.9f };
            _iron = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.18f, 0.2f), Metallic = 0.7f, Roughness = 0.5f };
            _brass = new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.58f, 0.22f), Metallic = 0.85f, Roughness = 0.35f };

            var hub = new Node3D { Name = "HubWorks" };
            parent.AddChild(hub);
            var rng = new Rng(plan.seed + 7);
            bool Built(string id) => CathedralWorks.Stands(id);

            Stalls(hub, Inner.Of(plan.rooms[HubPlan.Sagrato]));
            Baptistery(hub, plan.rooms[HubPlan.Battistero]);
            RegisterStand(hub, plan.rooms[HubPlan.Nartece]);

            var tower = plan.rooms[HubPlan.Campanile];
            var r = Inner.Of(tower);
            if (Built("campanile")) Bell(hub, r.Centre, tower.wallH);
            else
            {
                Rubble(hub, r.Centre, 1.6f, 9, rng);
                Site(hub, "campanile", r.Centre + South * 1.2f, South);
            }

            r = Inner.Of(plan.rooms[HubPlan.NavatellaO]);
            if (Built("confessionale")) Prop(hub, "Chiesa/chi_confessionale", new Vector3(r.X0 + 0.7f, 0f, r.Z0 + 7f), East);
            else Site(hub, "confessionale", new Vector3(r.X0 + 1.2f, 0f, r.Z0 + 7f), East);
            Candles(hub, new Vector3(r.X0 + 0.6f, 0f, r.Z1 - 4f), 0f, 1);

            r = Inner.Of(plan.rooms[HubPlan.NavatellaE]);
            Chapel(hub, "cappella_pietra", new Vector3(r.X1 - 0.9f, 0f, r.Z0 + 8f), new Color(0.75f, 0.85f, 1f));
            Chapel(hub, "cappella_mani", new Vector3(r.X1 - 0.9f, 0f, r.Z0 + 20f), new Color(1f, 0.72f, 0.45f));

            var nave = plan.rooms[HubPlan.Navata];
            Nave(hub, Inner.Of(nave), nave.wallH, rng);
            Choir(hub, Inner.Of(plan.rooms[HubPlan.Presbiterio]), plan.rooms[HubPlan.Presbiterio].wallH, rng);
            Sacristy(hub, Inner.Of(plan.rooms[HubPlan.Sacrestia]), plan.rooms[HubPlan.Sacrestia].wallH);

            r = Inner.Of(plan.rooms[HubPlan.Cripta]);
            var ossuary = new Vector3(r.X1 - 1.4f, 0f, r.Z0 + 1.2f);
            if (Built("ossario"))
            {
                Prop(hub, "Chiesa/chi_sarcofago", ossuary, West);
                for (int i = 0; i < 14 && !Edition.Pirate; i++)       // the strong room has no bones lying about
                {
                    var p = ossuary + new Vector3(rng.Range(-1.1f, 0.6f), 0.08f, rng.Range(1.2f, 2.6f));
                    Mesh bone = i % 4 == 0 ? new SphereMesh { Radius = 0.1f, Height = 0.2f } : new CapsuleMesh { Radius = 0.03f, Height = 0.4f };
                    hub.AddChild(new MeshInstance3D { Mesh = bone, Position = p, Rotation = new Vector3(Mathf.DegToRad(rng.Range(60f, 110f)), Mathf.DegToRad(rng.Range(0f, 180f)), 0f), MaterialOverride = _paper });
                }
            }
            else Site(hub, "ossario", ossuary + West * 0.6f + North * 1.2f, West, 1.6f);
            Light(hub, new Vector3(r.Centre.X, plan.rooms[HubPlan.Cripta].wallH - 0.7f, r.Centre.Z), Warm, 2.2f, 9f);
        }

        private void Baptistery(Node3D hub, Room room)
        {
            var r = Inner.Of(room);
            bool font = CathedralWorks.Stands("fonte");
            if (font)
            {
                Prop(hub, "Chiesa/chi_fonte", r.Centre, North);
                Candles(hub, r.Centre, 1.6f, 4);
            }
            else Site(hub, "fonte", r.Centre, South);
            Light(hub, new Vector3(r.Centre.X, room.wallH - 0.8f, r.Centre.Z), Warm, font ? 3.4f : 1.4f, 7f);
        }

        private void Chapel(Node3D hub, string work, Vector3 at, Color glow)
        {
            if (!CathedralWorks.Stands(work)) { Site(hub, work, at + West * 0.6f, West); return; }
            Prop(hub, "Chiesa/chi_statua", at, West);
            Prop(hub, "Chiesa/chi_inginocchiatoio", at + West * 1.4f, East);
            Candles(hub, at + West * 0.4f, 0.9f, 3);
            Light(hub, at + new Vector3(-0.8f, 2.8f, 0f), glow, 4.2f, 6f);
        }

        private void Nave(Node3D hub, Inner r, float wallH, Rng rng)
        {
            bool vaults = CathedralWorks.Stands("volte"), altar = CathedralWorks.Stands("altare");
            var c = r.Centre;
            if (!vaults)
            {
                Rubble(hub, c + new Vector3(-3f, 0f, 6f), 2.2f, 10, rng);
                Rubble(hub, c + new Vector3(3.4f, 0f, -5f), 1.8f, 8, rng);
                Site(hub, "volte", c + South * 2f, South, 3.2f);
            }
            if (CathedralWorks.Stands("organo")) Prop(hub, "Chiesa/chi_organo", new Vector3(r.X0 + 2.2f, 0f, r.Z0 + 1.2f), North);
            else if (vaults) Site(hub, "organo", new Vector3(r.X0 + 2.4f, 0f, r.Z0 + 2.2f), North);

            if (altar)
            {
                foreach (var (dz, energy, range) in new[] { (5f, 9f, 18f), (-6f, 7f, 16f) })
                {
                    var at = new Vector3(c.X, wallH - 2.8f, c.Z + dz);
                    var lamp = Prop(hub, "Chiesa/chi_lampadario", at, North);
                    lamp.Scale = Vector3.One * 2f;
                    Cylinder(hub, _iron, at + new Vector3(0f, 2.9f, 0f), 0.02f, 2.6f);
                    Light(hub, at, Warm, energy, range);
                }
            }
            else Light(hub, new Vector3(c.X, 3.5f, c.Z), Warm, 2f, 12f);

            // the desert's own work: the perk books come back to the nave
            if (!CathedralWorks.Stands("biblioteca_voti")) Site(hub, "biblioteca_voti", new Vector3(r.X1 - 1.4f, 0f, c.Z + 2f), West, 2.4f);

            if (vaults)
            {
                for (int i = 0; i < HubPlan.VetrateOpere.Length; i++)
                {
                    if (CathedralWorks.Stands(HubPlan.VetrateOpere[i])) continue;
                    var at = new Vector3(r.X0 + 1.1f, 0f, HubPlan.VetrateZ[i] * 0.1f + (i % 2 == 0 ? 1.4f : -1.4f));
                    Site(hub, HubPlan.VetrateOpere[i], at, East, 1.3f);
                }
                if (!CathedralWorks.Stands("rosone")) Site(hub, "rosone", new Vector3(r.X1 - 2.6f, 0f, r.Z0 + 1.6f), North, 1.6f);
            }
            Candles(hub, new Vector3(c.X - 2.4f, 0f, r.Z0 + 2.2f), 0f, 1);
            Candles(hub, new Vector3(c.X + 2.4f, 0f, r.Z0 + 2.2f), 0f, 1);
        }

        private void Choir(Node3D hub, Inner r, float wallH, Rng rng)
        {
            var c = r.Centre;
            var altarAt = new Vector3(c.X, 0f, r.Z1 - 2.6f);
            if (CathedralWorks.Stands("altare"))
            {
                Prop(hub, "Chiesa/chi_altare", altarAt, South);
                Prop(hub, "Chiesa/chi_pala", new Vector3(c.X, 0f, r.Z1 - 0.6f), South);
                Candles(hub, altarAt + South * 0.1f, 1.6f, 2);
                for (int i = 0; i < 3; i++) AltarCandle(hub, altarAt + South * 2.7f + East * ((i - 1) * 1.1f), i);
                Light(hub, new Vector3(c.X, wallH - 3f, c.Z), Warm, 7f, 16f);
                if (!CathedralWorks.Stands("consacrazione")) Site(hub, "consacrazione", new Vector3(r.X0 + 2.2f, 0f, c.Z - 1.5f), East, 2.2f);
            }
            else
            {
                Rubble(hub, altarAt + South * 1.5f, 1.4f, 7, rng);
                Site(hub, "altare", altarAt + South * 1.2f, South, 2.2f);
                Light(hub, new Vector3(c.X, 3.2f, c.Z), Warm, 1.6f, 10f);
            }
        }

        private void Sacristy(Node3D hub, Inner r, float wallH)
        {
            var c = r.Centre;
            bool sacristy = CathedralWorks.Stands("sacrestia"), forgeBuilt = CathedralWorks.Stands("forgia");
            if (sacristy)
            {
                Prop(hub, "Arredi/arr_armadio", new Vector3(r.X0 + 0.5f, 0f, r.Z1 - 2.2f), East);
                Prop(hub, "Arredi/arr_tavolo", new Vector3(c.X, 0f, c.Z + 0.5f), North);
                var picks = SacristyWeapons(forgeBuilt);
                for (int i = 0; i < picks.Count; i++)
                {
                    var def = picks[i];
                    var tint = def.grade >= 3 ? new Color(0.74f, 0.42f, 0.92f) : new Color(0.32f, 0.68f, 0.95f);
                    var panel = WallBuyPanelNode.Place(hub, def.id, 0, new Vector3(r.X0 + 2.2f + i * 2f, 1.55f, r.Z1 - 0.05f),
                        Basis.FromEuler(new Vector3(0f, Mathf.Pi, 0f)), tint, freeFind: true);
                    _armouryPanels.Add(panel);
                }
            }
            else Site(hub, "sacrestia", new Vector3(c.X - 1f, 0f, r.Z1 - 1.6f), South, 2.4f);

            var forge = new Vector3(r.X1 - 1.6f, 0f, r.Z0 + 1.8f);
            if (forgeBuilt)
            {
                Cylinder(hub, _wood, forge + new Vector3(0f, 0.3f, 0f), 0.25f, 0.6f);
                Box(hub, _iron, forge + new Vector3(0f, 0.72f, 0f), new Vector3(0.36f, 0.22f, 0.7f), solid: true);
                Box(hub, _iron, forge + new Vector3(0f, 0.76f, 0.45f), new Vector3(0.16f, 0.12f, 0.3f));
                var brazier = forge + new Vector3(-0.2f, 0f, 1.7f);
                Cylinder(hub, _iron, brazier + new Vector3(0f, 0.45f, 0f), 0.45f, 0.9f);
                var embers = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.4f, 0.1f), EmissionEnabled = true, Emission = new Color(1f, 0.4f, 0.1f), EmissionEnergyMultiplier = 3f };
                Cylinder(hub, embers, brazier + new Vector3(0f, 0.92f, 0f), 0.39f, 0.04f);
                Light(hub, brazier + new Vector3(0f, 1.75f, 0f), new Color(1f, 0.48f, 0.18f), 4.5f, 7f);
            }
            else if (sacristy) Site(hub, "forgia", forge + West * 0.4f, West, 1.6f);

            var treasury = new Vector3(r.X0 + 1.4f, 0f, r.Z0 + 1.4f);
            if (CathedralWorks.Stands("tesoro"))
            {
                foreach (float dz in new[] { 0f, 1.1f })
                {
                    Box(hub, _wood, treasury + new Vector3(0f, 0.3f, dz), new Vector3(0.9f, 0.6f, 0.6f), solid: true);
                    Box(hub, _iron, treasury + new Vector3(0f, 0.3f, dz), new Vector3(0.94f, 0.08f, 0.64f));
                    Box(hub, _brass, treasury + new Vector3(0.46f, 0.42f, dz), new Vector3(0.03f, 0.1f, 0.1f));
                }
                Prop(hub, "Arredi/arr_scaffale", treasury + North * 2.4f, East);
                Light(hub, treasury + Vector3.Up * 1.6f, new Color(1f, 0.82f, 0.4f), 2.6f, 4.5f);
            }
            else if (sacristy) Site(hub, "tesoro", treasury + East * 0.6f, East, 1.4f);
            Light(hub, new Vector3(c.X, wallH - 0.6f, c.Z), Warm, sacristy ? 3.4f : 1.4f, 9f);
        }

        /// <summary>Three free weapons: the first of grade 2, never the starting pistol; with the forge the third is of grade 3.</summary>
        private static List<Production.Weapons.WeaponDef> SacristyWeapons(bool forge)
        {
            var defs = DesertCatalog.WeaponDefinitions;
            var list = new List<Production.Weapons.WeaponDef>();
            for (int i = 1; i < defs.Length && list.Count < 3; i++)
                if (defs[i].grade == 2) list.Add(defs[i]);
            if (!forge) return list;
            for (int i = 1; i < defs.Length; i++)
            {
                if (defs[i].grade != 3) continue;
                if (list.Count >= 3) list[2] = defs[i]; else list.Add(defs[i]);
                break;
            }
            return list;
        }

        private void Site(Node3D parent, string work, Vector3 pos, Vector3 face, float w = 1.8f)
        {
            var site = new Node3D { Name = "Cantiere_" + work, Position = pos, Rotation = new Vector3(0f, Mathf.Atan2(face.X, face.Z), 0f) };
            parent.AddChild(site);
            foreach (float x in new[] { -w * 0.5f, w * 0.5f })
                foreach (float z in new[] { -0.35f, 0.35f })
                    Box(site, _wood, new Vector3(x, 1.25f, z), new Vector3(0.08f, 2.5f, 0.08f), solid: true);
            Box(site, _wood, new Vector3(0f, 1.32f, 0f), new Vector3(w + 0.1f, 0.05f, 0.8f), solid: true);
            Box(site, _wood, new Vector3(0f, 2.3f, -0.35f), new Vector3(w, 0.07f, 0.07f), new Vector3(0f, 0f, 9f));
            Box(site, _wood, new Vector3(0f, 0.8f, 0.36f), new Vector3(w * 1.08f, 0.06f, 0.05f), new Vector3(0f, 0f, 28f));
            for (int i = 0; i < 4; i++)
                Box(site, _stone, new Vector3(-w * 0.3f + i * 0.28f, 0.12f + (i % 2) * 0.1f, 0.62f), new Vector3(0.34f, 0.22f, 0.26f), new Vector3(0f, i * 23f, 0f), solid: true);

            float signX = w * 0.5f + 0.35f;
            Box(site, _wood, new Vector3(signX, 0.6f, 0.75f), new Vector3(0.06f, 1.2f, 0.06f));
            // the sheet holds a little light of its own: in the dark of the nave the name could not be read
            var sheet = (StandardMaterial3D)_paper.Duplicate();
            sheet.EmissionEnabled = true;
            sheet.Emission = _paper.AlbedoColor;
            sheet.EmissionEnergyMultiplier = 0.22f;
            Box(site, sheet, new Vector3(signX, 1.25f, 0.78f), new Vector3(0.5f, 0.34f, 0.03f));
            site.AddChild(new Label3D
            {
                Text = Opere.Of(work)?.nome ?? work,
                Position = new Vector3(signX, 1.25f, 0.80f),
                FontSize = 40,
                PixelSize = 0.0016f,
                Width = 290f,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Modulate = new Color(0.13f, 0.09f, 0.05f),
                OutlineSize = 0,
                DoubleSided = false,
                Scale = Handedness.Mirror
            });
            Light(site, new Vector3(-w * 0.5f, 2.4f, 0.4f), Lantern, 1.6f, 5.5f);
            Thing(site, new Vector3(signX, 1.25f, 0.8f), work, 2.6f, () => DescribeWork(work), () => UseWork(work));
        }

        private void Thing(Node3D parent, Vector3 pos, string id, float radius, Func<string> describe, Func<string?> act)
        {
            var thing = new HubThingNode { Name = "Uso_" + id, Position = pos, Id = id, Radius = radius, Describe = describe, Act = act };
            parent.AddChild(thing);
            _hubThings.Add(thing);
        }

        /// <summary>A votive candle on its iron stand: lighting it takes its blessing, until dawn.</summary>
        private void AltarCandle(Node3D hub, Vector3 at, int index)
        {
            var candle = new AltarCandleNode { Name = "CeroVotivo_" + index, Position = at, Works = this, Index = index };
            hub.AddChild(candle);
            Cylinder(candle, _iron, new Vector3(0f, 0.02f, 0f), 0.14f, 0.04f, solid: false);
            Box(candle, _iron, new Vector3(0f, 0.48f, 0f), new Vector3(0.045f, 0.92f, 0.045f));
            Cylinder(candle, _brass, new Vector3(0f, 0.955f, 0f), 0.095f, 0.025f, solid: false);
            // the wax holds a little light of its own: against the lit altar it would be a black stick
            var wax = new StandardMaterial3D { AlbedoColor = _paper.AlbedoColor, Roughness = 0.7f, EmissionEnabled = true, Emission = new Color(0.55f, 0.40f, 0.22f), EmissionEnergyMultiplier = 0.45f };
            Cylinder(candle, wax, new Vector3(0f, 1.12f, 0f), 0.045f, 0.31f, solid: false);
            Box(candle, _iron, new Vector3(0f, 1.29f, 0f), new Vector3(0.008f, 0.03f, 0.008f));

            var tongue = new Color(1f, 0.55f, 0.16f);
            var fire = new StandardMaterial3D { AlbedoColor = tongue, EmissionEnabled = true, Emission = tongue, EmissionEnergyMultiplier = 1.8f };
            var flame = new Node3D { Position = new Vector3(0f, 1.34f, 0f), Visible = false };
            flame.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.036f, Height = 0.15f, RadialSegments = 10, Rings = 5 }, MaterialOverride = fire });
            flame.AddChild(new OmniLight3D { LightColor = CandleLight, LightEnergy = 1.4f, OmniRange = 3.5f, OmniAttenuation = 2f });
            candle.AddChild(flame);
            candle.Flame = flame;

            Thing(candle, new Vector3(0f, 1.15f, 0f), "cero" + index, 1.7f,
                () =>
                {
                    var b = Benedizioni.Of(AltarBlessings()[index]);
                    return Blessing == b.id ? $"{b.Cero.ToUpperInvariant()} È ACCESO — {b.effetto}, fino all'alba" : $"ACCENDI {b.Cero.ToUpperInvariant()} — {b.effetto}";
                },
                () => Bless(AltarBlessings()[index]));
        }

        private void RegisterStand(Node3D hub, Room room)
        {
            var narthex = Inner.Of(room);
            var at = new Vector3(narthex.X0 + 1.3f, 0f, narthex.Z1 - 1.6f);
            var stand = new Node3D { Name = "Registro", Position = at };
            hub.AddChild(stand);
            Box(stand, _wood, new Vector3(0f, 0.55f, 0f), new Vector3(0.16f, 1.1f, 0.16f), solid: true);
            Box(stand, _wood, new Vector3(0f, 1.14f, 0f), new Vector3(0.62f, 0.05f, 0.46f), new Vector3(-18f, 90f, 0f));
            Box(stand, _paper, new Vector3(0f, 1.2f, 0f), new Vector3(0.5f, 0.04f, 0.36f), new Vector3(-18f, 90f, 0f));
            Thing(stand, new Vector3(0f, 1.2f, 0f), "registro", 2.2f,
                () => RegisterOpen ? Edition.T("CHIUDI IL REGISTRO DELLA FABBRICA") : Edition.T("LEGGI IL REGISTRO DELLA FABBRICA — le opere, i costi, gli effetti"),
                () =>
                {
                    ToggleRegister(at);
                    return null;
                });
            Candles(hub, at + new Vector3(0.6f, 0f, 0.4f), 0f, 1);
            Light(hub, new Vector3(narthex.Centre.X, room.wallH - 0.6f, narthex.Centre.Z), Warm, 2.6f, 9f);
        }

        private void Stalls(Node3D hub, Inner sagrato)
        {
            var spots = new (Vector3 start, Vector3 inward, Color cloth)[]
            {
                (new Vector3(sagrato.X0 + 3.2f, 0f, sagrato.Z0 + 3.0f), East, new Color(0.25f, 0.32f, 0.20f)),
                (new Vector3(sagrato.X0 + 3.2f, 0f, sagrato.Z0 + 10.2f), East, new Color(0.45f, 0.14f, 0.10f)),
                (new Vector3(sagrato.X1 - 3.2f, 0f, sagrato.Z0 + 1.6f), West, new Color(0.46f, 0.38f, 0.24f)),
                (new Vector3(sagrato.X1 - 3.2f, 0f, sagrato.Z0 + 9.4f), West, new Color(0.26f, 0.18f, 0.40f))
            };
            for (int i = 0; i < spots.Length && i < Listino.Banchi.Length; i++)
                Stall(hub, Listino.Banchi[i], spots[i].start, spots[i].inward, spots[i].cloth);
        }

        /// <summary>One counter, its awning and one object per offer, 0.95 m apart: you pick by standing in front of it.</summary>
        private void Stall(Node3D hub, BancoDef banco, Vector3 start, Vector3 inward, Color cloth)
        {
            var offers = new List<string>();
            foreach (string id in banco.offerte)
                if (id != Rifornimenti.Mappa && CathedralMarket.Exists(id)) offers.Add(id);   // the desert map needs no floor plans
            float len = offers.Count * 0.95f + 0.5f;

            var stall = new Node3D { Name = "Banco_" + banco.id, Position = start, Rotation = new Vector3(0f, Mathf.Atan2(inward.X, inward.Z), 0f) };
            hub.AddChild(stall);
            float side = -inward.X >= 0f ? 1f : -1f;        // the counter always runs north from its start
            Vector3 L(float a, float y, float d) => new(side * a, y, d);

            Box(stall, _wood, L(len * 0.5f, 0.47f, 0f), new Vector3(len, 0.94f, 0.72f), solid: true);
            Box(stall, _wood, L(len * 0.5f, 0.96f, 0.02f), new Vector3(len + 0.06f, 0.05f, 0.8f), solid: true);
            foreach (float a in new[] { 0.05f, len - 0.05f })
                foreach (float d in new[] { -0.6f, 0.45f })
                    Box(stall, _wood, L(a, 1.25f, d), new Vector3(0.07f, 2.5f, 0.07f));
            BuildAwningAndDrape(stall, len, side, cloth);
            // the lantern: a lit glass between two iron caps, on a short chain from the awning
            var glass = new StandardMaterial3D { AlbedoColor = Lantern, EmissionEnabled = true, Emission = Lantern, EmissionEnergyMultiplier = 1.8f };
            Box(stall, glass, L(len * 0.5f, 2.2f, 0.3f), new Vector3(0.1f, 0.15f, 0.1f));
            Box(stall, _iron, L(len * 0.5f, 2.29f, 0.3f), new Vector3(0.15f, 0.035f, 0.15f));
            Box(stall, _iron, L(len * 0.5f, 2.115f, 0.3f), new Vector3(0.13f, 0.025f, 0.13f));
            Box(stall, _iron, L(len * 0.5f, 2.38f, 0.3f), new Vector3(0.012f, 0.15f, 0.012f));
            Light(stall, L(len * 0.5f, 2.1f, 0.25f), Lantern, 2.2f, 6.5f);

            for (int i = 0; i < offers.Count; i++)
            {
                string id = offers[i];
                var offer = CathedralMarket.Get(id);
                bool sell = offer.Goods[Risorse.Oboli] > 0;
                string shown = "";
                foreach (var e in sell ? offer.Price : offer.Goods) { shown = e.Key; break; }
                var item = new Node3D { Name = "Offerta_" + id, Position = L(0.5f + i * 0.95f, 1.0f, 0.1f) };
                stall.AddChild(item);
                Goods(item, shown, sell);
                Thing(item, new Vector3(0f, 0.15f, 0f), id, 1.9f, () => DescribeOffer(id), () => UseOffer(id));
            }

            // the master's own bench: a block with the anvil and the hammer
            var bench = new Node3D { Name = "Maestro_" + banco.id, Position = L(len + 0.55f, 0f, 0.05f) };
            stall.AddChild(bench);
            Box(bench, _wood, new Vector3(0f, 0.41f, 0f), new Vector3(0.56f, 0.82f, 0.52f), solid: true);
            Box(bench, _iron, new Vector3(0f, 0.87f, 0f), new Vector3(0.16f, 0.1f, 0.14f));
            Box(bench, _iron, new Vector3(0f, 0.97f, 0f), new Vector3(0.4f, 0.09f, 0.18f));
            Box(bench, _iron, new Vector3(0.24f, 0.96f, 0f), new Vector3(0.1f, 0.05f, 0.09f));
            Box(bench, _wood, new Vector3(-0.08f, 1.04f, 0.04f), new Vector3(0.28f, 0.035f, 0.035f), new Vector3(0f, 34f, 0f));
            Box(bench, _iron, new Vector3(0.04f, 1.06f, -0.04f), new Vector3(0.07f, 0.07f, 0.13f), new Vector3(0f, 34f, 0f));
            Thing(bench, new Vector3(0f, 1.0f, 0f), "maestro_" + banco.id, 1.9f,
                () => $"{banco.mercante.ToUpperInvariant()} AL BANCO — commissione, lavori e tempre",
                () =>
                {
                    BenchRequested?.Invoke(banco);
                    return null;
                });
        }

        private void Goods(Node3D item, string id, bool sell)
        {
            var def = Risorse.Of(id);
            var colour = def != null ? new Color(def.r, def.g, def.b) : Colors.White;
            var m = new StandardMaterial3D { AlbedoColor = colour, Metallic = id == Risorse.Acciaio ? 0.8f : 0f, Roughness = 0.45f };
            if (def != null && def.grado >= Grado.Rara)
            {
                m.EmissionEnabled = true;
                m.Emission = colour;
                m.EmissionEnergyMultiplier = 0.8f;
            }
            if (sell)
            {
                Cylinder(item, _brass, new Vector3(0f, 0.02f, 0f), 0.16f, 0.02f, solid: false);
                Box(item, _brass, new Vector3(0f, 0.22f, -0.14f), new Vector3(0.02f, 0.42f, 0.02f));
            }
            if (Edition.Pirate && (id == Rifornimenti.Acquasanta || id == Rifornimenti.Cero || id == Rifornimenti.Mina))
            {
                // fiasks of rum and a keg of powder where the ampoule, the votive candle and the reliquary lay
                Node3D thing = id == Rifornimenti.Mina ? DesertPirateProps.Keg()
                    : DesertPirateProps.Bottle(id == Rifornimenti.Cero ? new Color(0.1f, 0.55f, 0.62f) : new Color(0.85f, 0.42f, 0.1f));
                thing.Position = new Vector3(0f, 0.04f, 0f);
                item.AddChild(thing);
                return;
            }
            switch (id)
            {
                case Rifornimenti.Acquasanta: Cylinder(item, m, new Vector3(0f, 0.1f, 0f), 0.045f, 0.2f, solid: false); return;
                case Rifornimenti.Lettera: Box(item, _paper, new Vector3(0f, 0.02f, 0f), new Vector3(0.24f, 0.01f, 0.17f), new Vector3(0f, 12f, 0f)); return;
                case Rifornimenti.Cero: Cylinder(item, _paper, new Vector3(0f, 0.16f, 0f), 0.035f, 0.32f, solid: false); return;
                case Rifornimenti.Mina: Box(item, _brass, new Vector3(0f, 0.06f, 0f), new Vector3(0.16f, 0.12f, 0.12f)); return;
                case Rifornimenti.Carillon: Box(item, _wood, new Vector3(0f, 0.06f, 0f), new Vector3(0.16f, 0.1f, 0.12f)); return;
            }
            for (int k = 0; k < (sell ? 1 : 3); k++)
            {
                Mesh mesh = id == Risorse.Ossa ? new CapsuleMesh { Radius = 0.025f, Height = 0.2f }
                    : id == Risorse.Brace || id == Risorse.Cuori ? new SphereMesh { Radius = 0.045f, Height = 0.08f }
                    : new BoxMesh { Size = id == Risorse.Legno ? new Vector3(0.06f, 0.06f, 0.22f) : new Vector3(0.09f, 0.07f, 0.09f) };
                item.AddChild(new MeshInstance3D
                {
                    Mesh = mesh,
                    MaterialOverride = m,
                    Position = new Vector3(-0.1f + k * 0.1f, 0.06f + (sell ? 0.04f : 0f), (k % 2) * 0.06f),
                    Rotation = new Vector3(0f, Mathf.DegToRad(k * 35f), id == Risorse.Ossa ? Mathf.Pi * 0.5f : 0f)
                });
            }
        }

        private void Bell(Node3D hub, Vector3 centre, float wallH)
        {
            var at = new Vector3(centre.X, wallH - 2.6f, centre.Z);
            hub.AddChild(new MeshInstance3D
            {
                Name = "Campana",
                Mesh = new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.8f, Height = 1.45f, RadialSegments = 20 },
                Position = at + new Vector3(0f, 0.75f, 0f),
                MaterialOverride = _brass
            });
            Box(hub, _wood, at + new Vector3(0f, 1.75f, 0f), new Vector3(2.4f, 0.22f, 0.3f));
            Cylinder(hub, _wood, new Vector3(at.X + 0.3f, at.Y * 0.5f + 0.4f, at.Z), 0.015f, at.Y - 0.8f, solid: false);
            Light(hub, centre + Vector3.Up * 3.2f, Warm, 2.2f, 8f);
        }

        private void Rubble(Node3D hub, Vector3 at, float radius, int count, Rng rng)
        {
            for (int i = 0; i < count; i++)
            {
                float a = rng.Range(0f, Mathf.Tau), d = rng.Range(0.2f, radius);
                var size = new Vector3(rng.Range(0.25f, 0.6f), rng.Range(0.15f, 0.4f), rng.Range(0.25f, 0.55f));
                Box(hub, _stone, at + new Vector3(Mathf.Cos(a) * d, size.Y * 0.5f, Mathf.Sin(a) * d), size,
                    new Vector3(rng.Range(-12f, 12f), rng.Range(0f, 90f), rng.Range(-12f, 12f)), solid: true);
            }
        }

        private void Candles(Node3D parent, Vector3 at, float radius, int count)
        {
            bool tapers = radius > 0f;
            for (int i = 0; i < count; i++)
            {
                float a = (i + 0.5f) / count * Mathf.Tau;
                var p = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                Prop(parent, tapers ? "Chiesa/chi_ceri" : "Chiesa/chi_candelabro", p, North);
                Light(parent, p + new Vector3(0f, tapers ? 1.35f : 2f, 0f), CandleLight, tapers ? 2.6f : 3.8f, 6.5f);
            }
        }

        /// <summary>The imported models look down -Z where Unity's looked down +Z.</summary>
        private Node3D Prop(Node3D parent, string model, Vector3 pos, Vector3 face)
        {
            Node3D node = DesertPirateProps.For($"res://assets/Models/{model}.fbx") ?? AssetLoader.InstantiateOrFallback($"res://assets/Models/{model}.fbx", () => new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.8f, 0.9f, 0.8f) },
                MaterialOverride = _wood
            }, _wood);
            node.Name = model.Substring(model.LastIndexOf('/') + 1);
            node.Position = pos;
            node.Rotation = new Vector3(0f, Mathf.Atan2(-face.X, -face.Z), 0f);
            node.Scale = Handedness.Mirror;
            parent.AddChild(node, forceReadableName: true);
            return node;
        }

        private static void Box(Node3D parent, Material m, Vector3 pos, Vector3 size, Vector3 rotationDegrees = default, bool solid = false)
        {
            var mesh = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = pos, RotationDegrees = rotationDegrees, MaterialOverride = m };
            parent.AddChild(mesh);
            if (!solid) return;
            var body = new StaticBody3D { Position = pos, RotationDegrees = rotationDegrees };
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
            parent.AddChild(body);
        }

        private static void Cylinder(Node3D parent, Material m, Vector3 pos, float radius, float height, bool solid = true)
        {
            parent.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = height, RadialSegments = 14 },
                Position = pos,
                MaterialOverride = m
            });
            if (!solid || radius < 0.1f) return;
            var body = new StaticBody3D { Position = pos };
            body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = radius, Height = height } });
            parent.AddChild(body);
        }

        /// <summary>A lamp with Unity's own numbers: it falls off with the square of the distance, as there.</summary>
        private static void Light(Node3D parent, Vector3 pos, Color colour, float energy, float range) =>
            parent.AddChild(new OmniLight3D { Position = pos, LightColor = colour, LightEnergy = energy, OmniRange = range, OmniAttenuation = 2f }.Pooled());
    }
}
