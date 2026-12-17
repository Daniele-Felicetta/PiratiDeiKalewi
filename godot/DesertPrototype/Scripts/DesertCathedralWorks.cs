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
    /// <summary>
    /// Authoritative desert world services implementation (terrain/lake/biome/surface queries,
    /// scatter keep-clear registry, Sanctuary bounds, Production.Economy ledger/worktree/market/expedition)
    /// plus the Cathedral (HubPlan), monumental stairs & plinth, open-air Bozzo Moto Sand Garage shed,
    /// Sagrato market awnings, Cathedral Armoury 2x WallBuy panels, Biblioteca 3 perk lecterns (45s renewal),
    /// and Altare consecration station.
    /// </summary>
    public partial class DesertCathedralWorks : Node3D, IDesertWorldServices
    {
        public static DesertCathedralWorks? Instance { get; private set; }

        public const int StairSteps = 12;
        private const float StairRun = 0.4f;
        private const float StairRise = 0.2f;
        private const float StairLanding = 1.0f;
        private const float SandClearance = 0.02f;

        private const float GarageX0 = 30f;
        private const float GaragePitch = 2.0f;
        private const float GarageRowZ0 = -9.0f;

        public Ledger Bank { get; } = new();   // one instance for the whole run: the island holds on to it
        public WorkTree CathedralWorks { get; private set; } = null!;
        public Market CathedralMarket { get; private set; } = null!;
        public Expedition CurrentExpedition { get; private set; } = null!;

        public bool ForceGroundCathedral { get; set; } = true;
        public int CoopRows { get; set; } = 1;
        public IDesertAtmosphereState? Atmosphere { get; set; }
        public PlayerPerks Perks { get; set; } = new();
        public Node3D? Viewer { get; set; }
        /// <summary>Anyone of the team near this point, and a perk every one of them already has (split screen).</summary>
        public Func<Vector3, bool>? SomeoneAtTheBooks { get; set; }
        public Func<PerkId, bool>? EveryoneHasPerk { get; set; }

        public int BankOboli => Bank.Get(Risorse.Oboli);
        public int RunPoints { get; private set; } = 500;
        // the desert's two works: the perk books and the consecration altar come back to the cathedral
        public bool IsLibraryBuilt => CathedralWorks.Stands("biblioteca_voti");
        public bool IsAltarBuilt => CathedralWorks.Stands("consacrazione");

        public BibliotecaNode? Library { get; private set; }
        public AltareNode? Altar { get; private set; }
        public DesertGarageSiteNode? SandGarage { get; private set; }
        public IReadOnlyList<WallBuyPanelNode> ArmouryPanels => _armouryPanels;

        public event Action? OnAllowancesRenewed;
        public event Action<string>? OnWorkBuilt;
        /// <summary>A branch boss fell: its trophy, already in the warehouse.</summary>
        public event Action<int, Bundle>? OnTrophy;
        /// <summary>How the owner of this node rebuilds it (the flying island needs its own way); unset, it rebuilds in place.</summary>
        public Action? RebuildRequested { get; set; }
        public event Action<int>? OnPointsChanged;
        /// <summary>The character's saved cathedral has changed and wants writing to disk.</summary>
        public event Action? OnStateChanged;

        private DesertCathedralData? _record;
        private readonly List<string> _unknownWorks = new();   // from a newer catalogue: kept in the file

        private readonly HashSet<string> _bossesDown = new(StringComparer.Ordinal);
        private readonly List<WallBuyPanelNode> _armouryPanels = new();
        private readonly List<DesertBanner> _banners = new();
        private Node3D? _cathedralRoot;
        private Node3D? _garageRoot;

        public override void _EnterTree()
        {
            Instance = this;
        }

        public override void _ExitTree()
        {
            if (Instance == this) Instance = null;
        }

        public override void _Ready()
        {
            EnsureEconomyInitialized();
        }

        public void EnsureEconomyInitialized()
        {
            if (CathedralWorks != null) return;
            Opere.IncludeDesert = true;
            CathedralWorks = Opere.Albero();
            CathedralMarket = Giro.Nuovo(Round);
            CurrentExpedition = new Expedition(Bank);
            Bank.Changed += _ => Persist();
        }

        /// <summary>A new run: points and fallen bosses start over, the cathedral stays.</summary>
        public void ResetSession(int startPoints = 500)
        {
            EnsureEconomyInitialized();
            RunPoints = Math.Max(0, startPoints);
            _bossesDown.Clear();
            CurrentExpedition = new Expedition(Bank);
        }

        /// <summary>Loads a character's cathedral (as Unity's Fabbrica does); later changes are written back into it.</summary>
        public void Restore(DesertCathedralData record)
        {
            EnsureEconomyInitialized();
            _record = null;   // nothing to write back while loading
            CathedralWorks.Restore(record.Opere);
            _unknownWorks.Clear();
            foreach (string id in record.Opere)
                if (!CathedralWorks.Exists(id)) _unknownWorks.Add(id);
            RestoreWorkshop(record);
            CathedralMarket = Giro.Nuovo(Round);
            foreach (var left in record.Scorte)
                if (CathedralMarket.Exists(left.Key)) CathedralMarket.RestoreLeft(left.Key, left.Value);
            Bank.Restore(new Bundle(record.Banca));
            _record = record;
        }

        private void Persist()
        {
            if (_record == null) return;
            _record.Banca.Clear();
            foreach (var e in Bank.Snapshot()) _record.Banca[e.Key] = e.Value;
            _record.Opere.Clear();
            _record.Opere.AddRange(CathedralWorks.BuiltIds());
            _record.Opere.AddRange(_unknownWorks);
            _record.Scorte.Clear();
            foreach (var offer in CathedralMarket.All)
                if (offer.Stock >= 0) _record.Scorte[offer.Id] = CathedralMarket.Left(offer.Id);
            PersistWorkshop(_record);
            OnStateChanged?.Invoke();
        }

        // ---- IDesertWorldServices ----
        public float GetGroundHeight(float x, float z) => DesertWorld.Height(x, z);

        public float? GetWaterSurfaceY(Vector3 worldPos)
        {
            var lakes = DesertWorld.Lakes;
            for (int i = 0; i < lakes.Count; i++)
            {
                var lk = lakes[i];
                float r = lk.RadiusAt(worldPos.X, worldPos.Z);
                if (r < 1.04f)
                {
                    float bed = lk.Surface - DesertLake.BedDepth(r);
                    if (worldPos.Y <= lk.Surface + 0.5f && bed < lk.Surface)
                        return lk.Surface;
                }
            }
            return null;
        }

        public Biome GetBiomeAt(float x, float z) => DesertBiomes.At(x, z, DesertWorld.Seed).Dominant;

        public DesertSurfaceKind GetSurfaceAt(Vector3 worldPos)
        {
            float? waterY = GetWaterSurfaceY(worldPos);
            if (waterY.HasValue && worldPos.Y <= waterY.Value + 0.15f)
                return DesertSurfaceKind.Water;

            if (IsInSanctuary(worldPos))
                return DesertSurfaceKind.Stone;

            var biome = GetBiomeAt(worldPos.X, worldPos.Z);
            return biome switch
            {
                Biome.Ice => DesertSurfaceKind.Ice,
                Biome.Forest => DesertSurfaceKind.Forest,
                Biome.Meadow => DesertSurfaceKind.Meadow,
                _ => DesertSurfaceKind.Sand
            };
        }

        public void KeepSandClear(Vector3 worldPos, float radius) => ScatterBatch.KeepSandClear(worldPos, radius);

        public bool IsInSanctuary(Vector3 worldPos)
        {
            if (worldPos.X >= DesertWorld.CathX0 - 4f && worldPos.X <= DesertWorld.CathX1 + 6f &&
                worldPos.Z >= DesertWorld.CathZ0 - 16f && worldPos.Z <= DesertWorld.CathZ1 + 4f)
                return true;

            DesertWorld.CathedralCentre(out float cx, out float cz);
            float dx = worldPos.X - cx;
            float dz = worldPos.Z - cz;
            return dx * dx + dz * dz <= 42f * 42f;
        }

        public bool TrySpendPoints(int amount)
        {
            if (amount <= 0) return true;
            if (RunPoints < amount) return false;
            RunPoints -= amount;
            OnPointsChanged?.Invoke(RunPoints);
            return true;
        }

        public void AddPoints(int amount)
        {
            if (amount == 0) return;
            RunPoints = Math.Max(0, RunPoints + amount);
            OnPointsChanged?.Invoke(RunPoints);
        }

        public void DepositOboli(int amount)
        {
            if (amount <= 0) return;
            Bank.Deposit(Risorse.Oboli, amount);
        }

        public void DepositResource(string resourceId, int amount)
        {
            if (string.IsNullOrWhiteSpace(resourceId) || amount <= 0) return;
            Bank.Deposit(resourceId, amount);
        }

        public void RenewFloorAllowances()
        {
            Library?.RenewNow();
            Persist();   // the market waits for dawn (Dawn), as in Unity's desert
            OnAllowancesRenewed?.Invoke();
        }

        /// <summary>As Unity's Fabbrica.Trofeo: the branch's trophy goes straight into the warehouse.</summary>
        public void RecordBossDown(string bossId)
        {
            if (string.IsNullOrEmpty(bossId)) return;
            _bossesDown.Add(bossId);
            int branch = BranchOfBoss(bossId);
            if (branch < 0) return;
            EnsureEconomyInitialized();
            int floor = Rami.Piano(branch, Rami.LivelliPerRamo);
            bool first = ((_record?.BossVinti ?? 0) & (1 << branch)) == 0;
            var rng = new Random(floor * 31 + (_record?.BossUccisi ?? 0) * 977 + 5);
            Bundle trophy = Bottino.Boss(floor, first, rng.NextDouble);
            if (_record != null)
            {
                _record.BossVinti |= 1 << branch;
                _record.BossUccisi++;
            }
            Bank.Deposit(trophy);
            OnTrophy?.Invoke(branch, trophy);
        }

        private static int BranchOfBoss(string bossId)
        {
            // the title first: the Cardinale's body is also the Conte's
            for (int i = 0; i < Rami.Tutti.Length; i++)
                if (Rami.Tutti[i].bossTitolo == bossId) return i;
            for (int i = 0; i < Rami.Tutti.Length; i++)
                if (Rami.Tutti[i].bossTipo == bossId) return i;
            return -1;
        }

        public bool IsBossDown(string bossId) => !string.IsNullOrEmpty(bossId) && _bossesDown.Contains(bossId);

        public WorkTree.Check TryBuildWork(string workId)
        {
            EnsureEconomyInitialized();
            var res = CathedralWorks.TryBuild(workId, Bank);
            if (res == WorkTree.Check.Ok)
            {
                if (Followed == workId) Followed = "";
                Persist();   // the payment fired before the work was marked built
                OnWorkBuilt?.Invoke(workId);
                if (RebuildRequested != null) RebuildRequested();
                else RebuildCathedral(ForceGroundCathedral);
            }
            return res;
        }

        public Func<float>? GetMarketDiscount { get; set; }

        public Market.Check TryBuyMarketOffer(string offerId)
        {
            EnsureEconomyInitialized();
            int oboliBefore = Bank.Get(Risorse.Oboli);
            var res = CathedralMarket.TryBuy(offerId, Bank);
            if (res == Market.Check.Ok)
            {
                int spent = oboliBefore - Bank.Get(Risorse.Oboli);
                float disc = GetMarketDiscount?.Invoke() ?? 0f;
                if (disc > 0f && spent > 0)
                {
                    int rebate = Math.Max(1, (int)MathF.Round(spent * Math.Clamp(disc, 0f, 0.5f)));
                    Bank.Deposit(Risorse.Oboli, rebate);
                }
                Persist();   // the stock drops after the goods are deposited
            }
            return res;
        }

        // ---- Cathedral + Sagrato + Sand Garage Build ----
        public void RebuildCathedral(bool onSandGround)
        {
            EnsureEconomyInitialized();
            ForceGroundCathedral = onSandGround;

            if (_cathedralRoot != null && IsInstanceValid(_cathedralRoot))
                _cathedralRoot.QueueFree();
            if (_garageRoot != null && IsInstanceValid(_garageRoot))
                _garageRoot.QueueFree();

            _armouryPanels.Clear();
            _banners.Clear();
            _hubThings.Clear();
            CloseRegister();
            Library = null;
            Altar = null;
            SandGarage = null;

            _cathedralRoot = new Node3D { Name = "Cathedral" };
            AddChild(_cathedralRoot);

            var plan = HubPlan.Build(id => CathedralWorks.Stands(id), desert: true);
            var st = ShellKit.For(plan.theme, true, 0);
            Material floorM = MakeCathedralFloorMat();

            var roomBoxes = new List<RoomBox>(plan.rooms.Count);
            foreach (var room in plan.rooms)
            {
                if (room.Open) continue;
                roomBoxes.Add(DesertSiteBuilder.RoomBoxFromPlan(room));
            }
            var openings = DesertSiteBuilder.WallOpeningsOf(plan);
            _cathedralRoot.AddChild(RoomPlanMeshBuilder.BuildFloor("CathedralShell", 0f, roomBoxes, openings, st.Wall, floorM, st.Ceiling));

            var sagrato = plan.rooms[HubPlan.Sagrato];
            BuildSagratoFloor(_cathedralRoot, sagrato);
            BuildCathedralOutside(_cathedralRoot, plan);

            DressCathedralInterior(_cathedralRoot, plan);
            if (PryingEyes.Edition.Pirate)
            {
                var carpentry = new Facades.MeshBuilder();
                Facades.FloorBuilder.ShipInterior(plan, carpentry);
                carpentry.Flush(_cathedralRoot, "ShipCarpentry");
            }
            BuildHubWorks(_cathedralRoot, plan);
            foreach (var room in plan.rooms)                 // what comes in at the windows, as Unity's HubDress
                if (!room.Open) DesertRoomLights.Windows(_cathedralRoot, plan, room, 0f);
            BuildSagratoWellAndBanners(_cathedralRoot);
            BuildArmouryPanels(_cathedralRoot, plan);
            BuildSanctuaryStations(_cathedralRoot, plan);

            if (onSandGround)
            {
                BuildPlinthAndStairs(_cathedralRoot, plan);
                BuildSandGarage();
                KeepSandClear(new Vector3(23.5f, 0f, 24f), 46f);
                KeepSandClear(new Vector3(GarageX0 + GaragePitch * 4.5f, 0f, GarageRowZ0), 22f);
            }
        }

        private void BuildSagratoFloor(Node3D parent, Room sagrato)
        {
            float x0 = sagrato.x0 * 0.1f, x1 = sagrato.x1 * 0.1f;
            float z0 = sagrato.z0 * 0.1f, z1 = sagrato.z1 * 0.1f;
            var size = new Vector3(x1 - x0, 0.24f, z1 - z0);
            var center = new Vector3((x0 + x1) * 0.5f, -0.12f, (z0 + z1) * 0.5f);
            // stone slabs, as in Unity: the marble chequer is for inside
            var slabs = new Facades.MeshBuilder();
            slabs.Box(PryingEyes.Edition.Pirate ? Facades.FacadeKit.Cathedral().roofFlat : Facades.FacadeKit.Kit("pav_lastre"), center, size);
            slabs.Flush(parent, "SagratoSlab");
            var sb = new StaticBody3D { Name = "SagratoFloorSolid" };
            sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = center });
            parent.AddChild(sb);
        }

        /// <summary>The outside of the cathedral, drawn as Unity draws it (Scripts/Facades): stone by stone, with its
        /// front, buttresses, roofs, parapet and corner turrets, and what of it stops a walker or can be stood on.</summary>
        private static void BuildCathedralOutside(Node3D parent, Plan plan)
        {
            var drawing = new Facades.MeshBuilder();
            var roof = new Facades.MeshBuilder();
            var solids = new List<(Facades.Vector3 centre, Facades.Vector3 size)>();
            Facades.FloorBuilder.CathedralOutside(plan, drawing, solids, roof);
            Facades.FloorBuilder.Glazing(plan, drawing, false);
            drawing.Flush(parent, "CathedralFacade");
            DesertSiteBuilder.AddOutsideSolid(parent, "CathedralOutsideSolid", solids, roof);
        }

        private void DressCathedralInterior(Node3D parent, Plan plan)
        {
            var wood = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.22f, 0.15f), Roughness = 0.85f };
            void PlaceProp(string path, string name, Vector3 pos, float yawDeg, Material? untextured = null)
            {
                Node3D node = DesertPirateProps.For(path) ?? AssetLoader.InstantiateOrFallback(path, () => new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(1.1f, 0.9f, 1.1f) },
                    MaterialOverride = wood
                }, untextured);
                node.Name = name;
                node.Position = pos;
                node.Rotation = new Vector3(0f, Mathf.DegToRad(yawDeg), 0f);
                node.Scale = Handedness.Mirror;
                parent.AddChild(node);
            }

            PlaceProp("res://assets/Models/Chiesa/chi_pulpito.fbx", "Pulpit", new Vector3(13.5f, 0f, 48f), 90f, wood);
        }

        /// <summary>The churchyard as Unity dresses it: the well in the middle, four lamp posts, two lit braziers by the gate
        /// and the two banners with the eye on iron poles at its sides.</summary>
        private void BuildSagratoWellAndBanners(Node3D parent)
        {
            DesertYardProps.Well(parent, new Vector3(18f, 0f, 7.65f));
            foreach (int side in new[] { -1, 1 })
            {
                DesertYardProps.LampPost(parent, new Vector3(18f + side * 6.85f, 0f, 5.15f));
                DesertYardProps.LampPost(parent, new Vector3(18f + side * 4.3f, 0f, 14.95f));
            }
            DesertYardProps.Brazier(parent, new Vector3(HubPlan.StairX0 + 0.6f, 0f, 0.6f));
            DesertYardProps.Brazier(parent, new Vector3(HubPlan.StairX1 - 0.6f, 0f, 0.6f));
            var bLeft = DesertBanner.Place(parent, new Vector3(HubPlan.StairX0 - 1.6f, 0f, 0.8f), Vector3.Forward, 0.7f, 1.0f, true, false);
            var bRight = DesertBanner.Place(parent, new Vector3(HubPlan.StairX1 + 1.6f, 0f, 0.8f), Vector3.Forward, 2.8f, 1.0f, true, false);
            bLeft.Atmosphere = Atmosphere;
            bRight.Atmosphere = Atmosphere;
            _banners.Add(bLeft);
            _banners.Add(bRight);
        }

        /// <summary>As Unity's HubArmory: every weapon but the starting pistol, one panel each along the walls from the
        /// plainest to the relics, at twice the usual price; warm lights in the corners and a table in the middle.</summary>
        private void BuildArmouryPanels(Node3D parent, Plan plan)
        {
            if (plan.rooms.Count <= HubPlan.Armeria) return;
            var room = plan.rooms[HubPlan.Armeria];
            var r = Inner.Of(room);

            var picks = new List<Production.Weapons.WeaponDef>();
            foreach (var d in DesertCatalog.WeaponDefinitions)
                if (d.id != "p9_pieta" && !d.cityOnly) picks.Add(d);
            picks.Sort((a, b) => a.grade != b.grade ? a.grade.CompareTo(b.grade) : a.price.CompareTo(b.price));

            const float y = 1.55f, pitch = 1.62f, off = 0.035f, doorZ = 31f;   // the door from the east aisle
            var slots = new List<(Vector3 pos, Vector3 face)>();
            void Run(bool alongX, float line, float from, float to, Vector3 inward, bool door = false)
            {
                for (float at = from; at <= to + 0.001f; at += pitch)
                {
                    if (door && at > doorZ - 1.5f && at < doorZ + 1.5f) continue;
                    var pos = alongX ? new Vector3(at, y, line + inward.Z * off) : new Vector3(line + inward.X * off, y, at);
                    slots.Add((pos, inward));
                }
            }
            Run(false, r.X0, r.Z0 + 1f, r.Z1 - 1f, East, door: true);
            Run(true, r.Z0, r.X0 + 1f, r.X1 - 1f, North);
            Run(false, r.X1, r.Z0 + 1f, r.Z1 - 1f, West);
            Run(true, r.Z1, r.X0 + 1f, r.X1 - 1f, South);

            for (int i = 0; i < picks.Count && i < slots.Count; i++)
            {
                var def = picks[i];
                var (pos, face) = slots[i];
                Color tint = def.grade >= 4 ? new Color(0.95f, 0.78f, 0.28f)
                    : def.grade == 3 ? new Color(0.74f, 0.42f, 0.92f)
                    : new Color(0.32f, 0.68f, 0.95f);
                // the chalk face is the panel's +Z: it looks into the room
                _armouryPanels.Add(WallBuyPanelNode.Place(parent, def.id, def.price * 2, pos,
                    Basis.FromEuler(new Vector3(0f, Mathf.Atan2(face.X, face.Z), 0f)), tint, false));
            }

            foreach (float fx in new[] { 0.25f, 0.75f })
                foreach (float fz in new[] { 0.28f, 0.72f })
                    Light(parent, new Vector3(Mathf.Lerp(r.X0, r.X1, fx), room.wallH - 0.7f, Mathf.Lerp(r.Z0, r.Z1, fz)), Warm, 4.2f, 10f);
            Prop(parent, "Arredi/arr_tavolo", r.Centre, North);
            Candles(parent, r.Centre + new Vector3(0.9f, 0f, 0.5f), 0f, 1);
        }

        private void BuildSanctuaryStations(Node3D parent, Plan plan)
        {
            // Unity puts the lecterns in the nave and the consecration altar in the presbytery
            if (IsLibraryBuilt) Library = BibliotecaNode.Place(parent, new Vector3(18f, 0f, 40f), true, Viewer, Perks, SomeoneAtTheBooks, EveryoneHasPerk);
            if (IsAltarBuilt) Altar = AltareNode.Place(parent, new Vector3(18f, 0f, 57.5f));
        }

        private void BuildPlinthAndStairs(Node3D parent, Plan plan)
        {
            var plinthRoot = new Node3D { Name = "BasamentoEscalinate" };
            parent.AddChild(plinthRoot);

            var st = Facades.FacadeKit.Cathedral();
            var block = st.stones[0];          // the dressed stone of the risers, the cheeks and the pillars
            var mb = new Facades.MeshBuilder();
            var solidBody = new StaticBody3D { Name = "CathedralPlinthAndStairsSolid" };
            plinthRoot.AddChild(solidBody);

            void Solid(Vector3 c, Vector3 sz)
            {
                solidBody.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = sz }, Position = c });
            }

            float bottom = DesertWorld.GroundY - 1.0f;
            float top = -0.04f;
            foreach (var r in plan.rooms)
            {
                float x0 = r.x0 * 0.1f - 0.3f, x1 = r.x1 * 0.1f + 0.3f;
                float z0 = r.z0 * 0.1f - 0.3f, z1 = r.z1 * 0.1f + 0.3f;
                var c = new Vector3((x0 + x1) * 0.5f, (top + bottom) * 0.5f, (z0 + z1) * 0.5f);
                var sz = new Vector3(x1 - x0, top - bottom, z1 - z0);
                Solid(c, sz);
                mb.Box(st.plinth, c, sz, 0f, false, false);
                mb.Box(st.trim, new Vector3(c.X, top - 0.14f, c.Z), new Vector3(sz.X + 0.24f, 0.28f, sz.Z + 0.24f), 0f, true, true);
                mb.Box(st.trim, new Vector3(c.X, DesertWorld.GroundY + 0.19f, c.Z), new Vector3(sz.X + 0.16f, 0.38f, sz.Z + 0.16f), 0f, true, false);
            }

            float xa = HubPlan.StairX0, xb = HubPlan.StairX1, cx = (xa + xb) * 0.5f, w = xb - xa;
            float floorBot = DesertWorld.GroundY - 0.3f;
            const float Slab = 0.045f, Nose = 0.03f;

            void StepBlock(float z0, float z1, float topY, bool nose)
            {
                var c = new Vector3(cx, (topY + floorBot) * 0.5f, (z0 + z1) * 0.5f);
                Solid(c, new Vector3(w, topY - floorBot, z1 - z0));
                float bodyTop = topY - Slab;
                mb.Box(block, new Vector3(cx, (bodyTop + floorBot) * 0.5f, c.Z), new Vector3(w, bodyTop - floorBot, z1 - z0), 0f, false, false);
                float n = nose ? Nose : 0f;
                mb.Box(st.trim, new Vector3(cx, topY - Slab * 0.5f, c.Z - n * 0.5f), new Vector3(w, Slab, z1 - z0 + n), 0f, true, true);
            }

            StepBlock(-StairLanding, 0f, 0f, false);
            for (int i = 1; i <= StairSteps; i++)
            {
                float z1 = -StairLanding - StairRun * (i - 1), z0 = z1 - StairRun;
                float topY = i == StairSteps ? DesertWorld.GroundY + SandClearance : -StairRise * i;
                StepBlock(z0, z1, topY, true);
            }

            float zEnd = -StairLanding - StairRun * StairSteps;
            float slope = StairRise / StairRun;
            float Ltop(float z) => z >= -StairLanding ? 1.0f : 1.0f + slope * (z + StairLanding);

            foreach (int side in new[] { -1, 1 })
            {
                float xo = side < 0 ? xa - 0.3f : xb + 0.3f, xi = side < 0 ? xa : xb, xc = (xo + xi) * 0.5f;
                Solid(new Vector3(xc, (1.0f + floorBot) * 0.5f, -StairLanding * 0.5f), new Vector3(0.3f, 1.0f - floorBot, StairLanding));
                for (int i = 1; i <= StairSteps; i++)
                {
                    float z1 = -StairLanding - StairRun * (i - 1), z0 = z1 - StairRun;
                    Solid(new Vector3(xc, (-StairRise * i + 1.0f + floorBot) * 0.5f, (z0 + z1) * 0.5f), new Vector3(0.3f, -StairRise * i + 1.0f - floorBot, z1 - z0));
                }

                foreach (float fx in new[] { xo, xi })
                {
                    var face = new Vector3(fx < xc ? -1f : 1f, 0f, 0f);
                    mb.QuadW(block, new Vector3(fx, floorBot, 0f), new Vector3(fx, floorBot, -StairLanding), new Vector3(fx, 1.0f, -StairLanding), new Vector3(fx, 1.0f, 0f), face);
                    mb.QuadW(block, new Vector3(fx, floorBot, -StairLanding), new Vector3(fx, floorBot, zEnd), new Vector3(fx, Ltop(zEnd), zEnd), new Vector3(fx, 1.0f, -StairLanding), face);
                }

                mb.QuadW(block, new Vector3(xo, floorBot, zEnd), new Vector3(xi, floorBot, zEnd), new Vector3(xi, Ltop(zEnd), zEnd), new Vector3(xo, Ltop(zEnd), zEnd), Vector3.Forward);

                mb.Beam(st.trim, new Vector3(xc, 1.05f, 0f), new Vector3(xc, 1.05f, -StairLanding - 0.12f), 0.42f, 0.10f, Vector3.Up);
                mb.Beam(st.trim, new Vector3(xc, 1.05f, -StairLanding), new Vector3(xc, Ltop(zEnd) + 0.05f, zEnd), 0.42f, 0.10f, Vector3.Up);

                float pz = zEnd - 0.2f;
                var pc = new Vector3(xc, (floorBot + Ltop(zEnd) + 0.2f) * 0.5f, pz);
                Solid(pc, new Vector3(0.5f, Ltop(zEnd) + 0.2f - floorBot, 0.5f));
                mb.Box(block, pc, new Vector3(0.5f, Ltop(zEnd) + 0.2f - floorBot, 0.5f), 0f, false, false);
                mb.Box(st.trim, new Vector3(xc, Ltop(zEnd) + 0.24f, pz), new Vector3(0.62f, 0.08f, 0.62f), 0f, true, true);
            }

            mb.Flush(plinthRoot, "StonePlinthAndStairs");
        }

        private void BuildSandGarage()
        {
            _garageRoot = new Node3D { Name = "BozzoMotoSandGarage" };
            AddChild(_garageRoot);
            SandGarage = DesertGarageSiteNode.Build(_garageRoot, CoopRows, Atmosphere);
        }

        private static Material MakeCathedralFloorMat()
        {
            bool deck = PryingEyes.Edition.Pirate;           // the ship's deck where the marble chequer was
            string set = deck ? "parquet" : "marmo_pavimento";
            var albedo = AssetLoader.LoadTextureOrNull($"res://assets/Textures/Hotel/{set}_base.png");
            var normal = AssetLoader.LoadTextureOrNull($"res://assets/Textures/Hotel/{set}_normal.png");
            var m = new StandardMaterial3D
            {
                // pale planks: dark ones swallowed the little light the marble chequer gives back
                AlbedoColor = deck ? new Color(2.05f, 2.2f, 2.3f) : new Color(0.76f, 0.72f, 0.66f),
                Roughness = 0.55f
            };
            if (albedo != null)
            {
                m.AlbedoTexture = albedo;
                m.Uv1Triplanar = true;
                m.Uv1Scale = new Vector3(0.35f, 0.35f, 0.35f);
            }
            if (normal != null)
            {
                m.NormalEnabled = true;
                m.NormalTexture = normal;
            }
            return m;
        }

        private static void BuildAwningAndDrape(Node3D stall, float len, float sideSign, Color clothColor)
        {
            const float Stripe = 0.16f;
            float a0 = -0.15f, a1 = len + 0.15f;
            const float dBack = -0.72f, dFront = 0.80f, yBack = 2.60f, yFront = 2.42f;
            int na = Math.Max(6, Mathf.CeilToInt((a1 - a0) / 0.30f));
            const int nd = 4;

            float Sag(float a) => -0.07f * Mathf.Sin(Mathf.Pi * Math.Clamp((a - a0) / (a1 - a0), 0f, 1f));
            Vector3 P(float a, float d, float y) => new Vector3(sideSign * a, y, d);

            var img = Image.CreateEmpty(4, 2, false, Image.Format.Rgba8);
            Color light = clothColor.Lerp(Colors.White, 0.58f);
            for (int y = 0; y < 2; y++)
            {
                img.SetPixel(0, y, clothColor);
                img.SetPixel(1, y, clothColor);
                img.SetPixel(2, y, light);
                img.SetPixel(3, y, light);
            }
            var mat = new StandardMaterial3D
            {
                AlbedoTexture = ImageTexture.CreateFromImage(img),
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                Roughness = 0.85f
            };

            var st = new SurfaceTool();
            st.Begin(Mesh.PrimitiveType.Triangles);

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            for (int j = 0; j <= nd; j++)
            {
                float d = Mathf.Lerp(dBack, dFront, j / (float)nd);
                float y0 = Mathf.Lerp(yBack, yFront, j / (float)nd);
                for (int i = 0; i <= na; i++)
                {
                    float a = Mathf.Lerp(a0, a1, i / (float)na);
                    verts.Add(P(a, d, y0 + Sag(a) * (0.4f + 0.6f * j / nd)));
                    uvs.Add(new Vector2((a - a0) / (Stripe * 2f), 0.5f));
                }
            }

            void EmitQuad(int i0, int i1, int i2, int i3)
            {
                st.SetUV(uvs[i0]); st.AddVertex(verts[i0]);
                st.SetUV(uvs[i1]); st.AddVertex(verts[i1]);
                st.SetUV(uvs[i2]); st.AddVertex(verts[i2]);

                st.SetUV(uvs[i0]); st.AddVertex(verts[i0]);
                st.SetUV(uvs[i2]); st.AddVertex(verts[i2]);
                st.SetUV(uvs[i3]); st.AddVertex(verts[i3]);
            }

            for (int j = 0; j < nd; j++)
                for (int i = 0; i < na; i++)
                {
                    int p = j * (na + 1) + i, q = p + 1, r = p + na + 1, s = r + 1;
                    EmitQuad(p, q, s, r);
                }

            int sc = Math.Max(4, Mathf.RoundToInt((a1 - a0) / 0.30f));
            const int seg = 5;
            int valStart = verts.Count;
            for (int k = 0; k <= sc * seg; k++)
            {
                float u = k / (float)(sc * seg);
                float a = Mathf.Lerp(a0, a1, u);
                float within = (k % seg) / (float)seg;
                float drop = 0.10f + 0.15f * Mathf.Sqrt(MathF.Max(0f, 1f - (2f * within - 1f) * (2f * within - 1f)));
                if (k > 0 && k % seg == 0) drop = 0.10f;
                float yTop = yFront + Sag(a);
                verts.Add(P(a, dFront, yTop)); uvs.Add(new Vector2((a - a0) / (Stripe * 2f), 0.5f));
                verts.Add(P(a, dFront + 0.04f, yTop - drop)); uvs.Add(new Vector2((a - a0) / (Stripe * 2f), 0.5f));
            }
            for (int k = 0; k < sc * seg; k++)
            {
                int p = valStart + k * 2, q = p + 2, r = p + 1, s = p + 3;
                EmitQuad(p, q, s, r);
            }

            st.GenerateNormals();
            stall.AddChild(new MeshInstance3D { Name = "Awning", Mesh = st.Commit(), MaterialOverride = mat });
        }
    }
}
