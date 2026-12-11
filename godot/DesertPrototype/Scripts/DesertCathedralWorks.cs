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
        private const float GarageRowPitch = 3.4f;
        private const int GarageBays = 10;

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

        public Market.Check TryBuyMarketOffer(string offerId)
        {
            EnsureEconomyInitialized();
            var res = CathedralMarket.TryBuy(offerId, Bank);
            if (res == Market.Check.Ok) Persist();   // the stock drops after the goods are deposited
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
            var openings = new List<WallOpening>(plan.openings.Count);
            foreach (var op in plan.openings)
            {
                openings.Add(new WallOpening(
                    op.alongX,
                    op.line * 0.1f,
                    op.Lo * 0.1f,
                    op.Hi * 0.1f,
                    op.sill,
                    op.top,
                    op.Gap,
                    op.Pointed,
                    op.RiseFactor));
            }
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

    /// <summary>
    /// Open-air corrugated-tin shed beside the Cathedral stairs ("Garage di Bozzo Moto"):
    /// 10 bike bays per seat row, concrete slab, 5 under-roof night lamps + totem sign lamp,
    /// workbench props, and bay name boards.
    /// </summary>
    public partial class DesertGarageSiteNode : Node3D
    {
        private const float X0 = 30f;
        private const float Pitch = 2.0f;
        private const float RowZ0 = -9.0f;
        private const float RowPitch = 3.4f;
        private const int Bays = 10;
        private static readonly Color SignGold = new Color(0.95f, 0.78f, 0.38f);

        private readonly List<OmniLight3D> _lamps = new();
        private readonly List<MeshInstance3D> _bulbs = new();
        private readonly List<Label3D> _nameBoards = new();
        private Material _bulbOn = null!;
        private Material _bulbOff = null!;
        private IDesertAtmosphereState? _atmosphere;
        private int _rows = 1;
        private bool _lit;
        private float _tickTimer;

        public IReadOnlyList<Label3D> NameBoards => _nameBoards;
        public bool LampsOn => _lit;

        public static DesertGarageSiteNode Build(Node3D parent, int rows, IDesertAtmosphereState? atmosphere)
        {
            var node = new DesertGarageSiteNode
            {
                Name = "DesertGarageSite",
                _rows = Math.Clamp(rows, 1, 4),
                _atmosphere = atmosphere
            };
            parent.AddChild(node);
            node.BuildGeometry();
            node.RefreshNames(null);
            return node;
        }

        private void BuildGeometry()
        {
            float gy = DesertWorld.GroundY;
            float xa = X0 - 1.6f, xb = X0 + Pitch * (Bays - 1) + 1.6f;
            float zN = RowZ0 + 2.7f, zS = RowZ0 - RowPitch * (_rows - 1) - 2.7f;
            float cx = (xa + xb) * 0.5f, w = xb - xa, cz = (zN + zS) * 0.5f, d = zN - zS;

            var concrete = Lit(new Color(0.34f, 0.33f, 0.31f), 0f, 0.78f);
            var line = Lit(new Color(0.78f, 0.76f, 0.68f), 0f, 0.80f);
            var steel = Lit(new Color(0.11f, 0.11f, 0.12f), 0.55f, 0.55f);
            var rust = Lit(new Color(0.34f, 0.17f, 0.10f), 0.35f, 0.68f);
            var rustLight = Lit(new Color(0.42f, 0.24f, 0.14f), 0.30f, 0.70f);
            var wood = Lit(new Color(0.20f, 0.13f, 0.08f), 0f, 0.82f);
            var board = Lit(new Color(0.07f, 0.06f, 0.055f), 0.2f, 0.60f);
            var rubber = Lit(new Color(0.03f, 0.03f, 0.032f), 0f, 0.88f);
            _bulbOn = Glow(new Color(1f, 0.86f, 0.55f), 2.4f);
            _bulbOff = Glow(new Color(1f, 0.86f, 0.55f), 0.15f);

            var solid = new StaticBody3D { Name = "GarageSolid" };
            AddChild(solid);

            Box("Slab", new Vector3(cx, gy + 0.012f, cz), new Vector3(w, 0.05f, d), concrete);
            Box("NorthCurb", new Vector3(cx, gy + 0.03f, zN - 0.05f), new Vector3(w, 0.07f, 0.1f), line);
            for (int r = 0; r < _rows; r++)
            {
                float zr = RowZ0 - RowPitch * r;
                for (int k = 0; k <= Bays; k++)
                {
                    float x = X0 + Pitch * (k - 0.5f);
                    Box($"BayLine_{r}_{k}", new Vector3(x, gy + 0.04f, zr), new Vector3(0.07f, 0.012f, 2.9f), line);
                }
            }

            const float hN = 3.4f, hS = 2.65f;
            for (int k = 0; k <= Bays; k += 2)
            {
                float x = X0 + Pitch * (k - 0.5f);
                Box($"PostN_{k}", new Vector3(x, gy + hN * 0.5f, zN - 0.12f), new Vector3(0.16f, hN, 0.16f), steel, solid);
                Box($"PostS_{k}", new Vector3(x, gy + hS * 0.5f, zS + 0.12f), new Vector3(0.16f, hS, 0.16f), steel, solid);
            }

            float slope = Mathf.Atan2(hN - hS, d);
            float len = MathF.Sqrt(d * d + (hN - hS) * (hN - hS)) + 0.9f;
            var tilt = Basis.FromEuler(new Vector3(-slope, 0f, 0f));
            var roofC = new Vector3(cx, gy + (hN + hS) * 0.5f + 0.08f, cz);
            BoxRot("TinRoof", roofC, new Vector3(w + 0.9f, 0.07f, len), tilt, rust);
            for (int i = 0; i < (int)(w / 0.55f); i++)
            {
                float x = xa - 0.35f + i * 0.55f;
                BoxRot($"RoofRib_{i}", roofC + new Vector3(x - cx, 0.06f, 0f), new Vector3(0.09f, 0.05f, len), tilt, rustLight);
            }

            Box("Fascia", new Vector3(cx, gy + hN - 0.22f, zN + 0.34f), new Vector3(w + 0.9f, 0.55f, 0.1f), board);
            AddChild(new Label3D
            {
                Name = "GarageSign",
                Text = "GARAGE  ·  BOZZO MOTO",
                Position = new Vector3(cx, gy + hN - 0.22f, zN + 0.405f),
                FontSize = 64,
                PixelSize = 0.0055f,
                Modulate = SignGold,
                Scale = Handedness.Mirror
            });

            // 5 under-roof night lamps
            for (int i = 0; i < 5; i++)
            {
                float x = Mathf.Lerp(xa + 2f, xb - 2f, i / 4f);
                float y = gy + Mathf.Lerp(hN, hS, 0.5f) - 0.5f;
                Box($"LampStem_{i}", new Vector3(x, y + 0.34f, cz), new Vector3(0.025f, 0.55f, 0.025f), steel);
                Cyl($"LampShade_{i}", new Vector3(x, y + 0.04f, cz), 0.17f, 0.12f, steel);
                var bulb = new MeshInstance3D
                {
                    Name = $"Bulb_{i}",
                    Mesh = new SphereMesh { Radius = 0.065f, Height = 0.13f },
                    Position = new Vector3(x, y - 0.04f, cz),
                    MaterialOverride = _bulbOff
                };
                AddChild(bulb);
                _bulbs.Add(bulb);

                var light = new OmniLight3D
                {
                    Name = $"LampLight_{i}",
                    Position = new Vector3(x, y - 0.25f, cz),
                    LightColor = new Color(1f, 0.82f, 0.55f),
                    LightEnergy = 2.6f,
                    OmniRange = 13f,
                    OmniAttenuation = 2f,
                    Visible = false
                };
                AddChild(light);
                _lamps.Add(light);
            }

            // West totem sign + 1 night lamp
            float tx = xa - 1.2f, tz = RowZ0 + 1.4f;
            Box("TotemPost", new Vector3(tx, gy + 2.2f, tz), new Vector3(0.22f, 4.4f, 0.22f), steel, solid);
            Box("TotemSign", new Vector3(tx, gy + 3.45f, tz), new Vector3(0.30f, 1.7f, 1.45f), board);
            AddChild(new Label3D { Text = "GARAGE\nBozzo\nMoto", Position = new Vector3(tx - 0.16f, gy + 3.45f, tz), Rotation = new Vector3(0f, -Mathf.Pi * 0.5f, 0f), FontSize = 48, PixelSize = 0.005f, Modulate = SignGold, Scale = Handedness.Mirror });
            AddChild(new Label3D { Text = "GARAGE\nBozzo\nMoto", Position = new Vector3(tx + 0.16f, gy + 3.45f, tz), Rotation = new Vector3(0f, Mathf.Pi * 0.5f, 0f), FontSize = 48, PixelSize = 0.005f, Modulate = SignGold, Scale = Handedness.Mirror });

            var tBulb = new MeshInstance3D { Name = "TotemBulb", Mesh = new SphereMesh { Radius = 0.10f, Height = 0.20f }, Position = new Vector3(tx, gy + 4.5f, tz), MaterialOverride = _bulbOff };
            AddChild(tBulb);
            _bulbs.Add(tBulb);
            var tLight = new OmniLight3D { Name = "TotemLight", Position = new Vector3(tx, gy + 4.3f, tz), LightColor = new Color(1f, 0.82f, 0.55f), LightEnergy = 2.2f, OmniRange = 11f, OmniAttenuation = 2f, Visible = false };
            AddChild(tLight);
            _lamps.Add(tLight);

            // 10 bay name boards facing south
            for (int k = 0; k < Bays; k++)
            {
                float x = X0 + Pitch * k;
                float z = RowZ0 + 1.85f;
                Box($"BayPost_{k}", new Vector3(x, gy + 0.805f, z), new Vector3(0.06f, 1.61f, 0.06f), steel);
                Box($"BayBoard_{k}", new Vector3(x, gy + 1.78f, z), new Vector3(0.92f, 0.34f, 0.04f), board);
                var lbl = new Label3D
                {
                    Name = $"BayName_{k + 1}",
                    Text = "libera",
                    Position = new Vector3(x, gy + 1.78f, z - 0.03f),
                    Rotation = new Vector3(0f, Mathf.Pi, 0f),
                    FontSize = 36,
                    PixelSize = 0.0045f,
                    Modulate = new Color(SignGold.R, SignGold.G, SignGold.B, 0.28f),
                    Scale = Handedness.Mirror
                };
                AddChild(lbl);
                _nameBoards.Add(lbl);
            }

            // Workbench + vise + toolbox + barrels + tire stack + jerrycans
            float bx = xb + 1.5f, bz = RowZ0 + 0.4f;
            Box("Workbench", new Vector3(bx, gy + 0.46f, bz), new Vector3(2.4f, 0.1f, 0.9f), wood, solid);
            foreach (float lx in new[] { -1.05f, 1.05f })
                foreach (float lz in new[] { -0.35f, 0.35f })
                    Box("BenchLeg", new Vector3(bx + lx, gy + 0.22f, bz + lz), new Vector3(0.07f, 0.44f, 0.07f), steel);
            Box("Vise", new Vector3(bx - 0.8f, gy + 0.6f, bz), new Vector3(0.18f, 0.18f, 0.22f), steel);
            Box("Toolbox", new Vector3(bx + 0.5f, gy + 0.62f, bz + 0.12f), new Vector3(0.5f, 0.2f, 0.24f), Lit(new Color(0.5f, 0.07f, 0.05f), 0.2f, 0.6f));
            Box("Shelf", new Vector3(bx, gy + 1.5f, bz + 0.4f), new Vector3(2.4f, 0.05f, 0.3f), wood);
            Box("BackWall", new Vector3(bx, gy + 1.1f, bz + 0.58f), new Vector3(2.5f, 2.2f, 0.06f), wood, solid);

            var barrelMats = new[] { Lit(new Color(0.5f, 0.07f, 0.05f), 0.3f, 0.6f), Lit(new Color(0.10f, 0.20f, 0.38f), 0.3f, 0.6f), rust };
            for (int i = 0; i < 3; i++)
                Cyl($"Barrel_{i}", new Vector3(bx + 2.1f, gy + 0.46f, bz - 0.5f + i * 0.62f), 0.28f, 0.92f, barrelMats[i], solid);
            for (int i = 0; i < 4; i++)
                Cyl($"Tire_{i}", new Vector3(xa - 0.4f, gy + 0.09f + i * 0.17f, RowZ0 + 0.9f), 0.31f, 0.17f, rubber);
            var jerry = Lit(new Color(0.18f, 0.28f, 0.12f), 0.15f, 0.65f);
            Box("Jerrycan1", new Vector3(bx - 1.0f, gy + 0.14f, bz - 0.7f), new Vector3(0.32f, 0.5f, 0.17f), jerry);
            Box("Jerrycan2", new Vector3(bx - 0.6f, gy + 0.14f, bz - 0.74f), new Vector3(0.32f, 0.5f, 0.17f), jerry);
        }

        public void RefreshNames(IReadOnlyList<string>? ownedBikeNames)
        {
            for (int k = 0; k < _nameBoards.Count; k++)
            {
                bool has = ownedBikeNames != null && k < ownedBikeNames.Count;
                _nameBoards[k].Text = has ? ownedBikeNames![k].ToUpperInvariant() : (k == 0 ? "RUGGINE" : "libera");
                bool litName = has || k == 0;
                _nameBoards[k].Modulate = litName ? SignGold : new Color(SignGold.R, SignGold.G, SignGold.B, 0.22f);
            }
        }

        public override void _Process(double delta)
        {
            _tickTimer -= (float)delta;
            if (_tickTimer > 0f) return;
            _tickTimer = 0.5f;

            bool dark = _atmosphere != null && _atmosphere.Night > 0.28f;
            if (dark == _lit) return;
            _lit = dark;
            for (int i = 0; i < _lamps.Count; i++)
                _lamps[i].Visible = dark;
            for (int i = 0; i < _bulbs.Count; i++)
                _bulbs[i].MaterialOverride = dark ? _bulbOn : _bulbOff;
        }

        private static Material Lit(Color c, float metallic, float roughness) => new StandardMaterial3D { AlbedoColor = c, Metallic = metallic, Roughness = roughness };
        private static Material Glow(Color c, float k) => new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.05f, 0.05f), EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = k };

        private void Box(string name, Vector3 pos, Vector3 size, Material mat, StaticBody3D? solid = null)
        {
            AddChild(new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = size }, Position = pos, MaterialOverride = mat });
            solid?.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = pos });
        }

        private void BoxRot(string name, Vector3 pos, Vector3 size, Basis rot, Material mat)
        {
            AddChild(new MeshInstance3D { Name = name, Mesh = new BoxMesh { Size = size }, Transform = new Transform3D(rot, pos), MaterialOverride = mat });
        }

        private void Cyl(string name, Vector3 pos, float r, float h, Material mat, StaticBody3D? solid = null)
        {
            AddChild(new MeshInstance3D { Name = name, Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = h, RadialSegments = 12 }, Position = pos, MaterialOverride = mat });
            solid?.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = r, Height = h }, Position = pos });
        }
    }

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

    public partial class BibliotecaNode : Node3D
    {
        public const float RenewDelaySeconds = 45f;
        public const float HoldRange = 5f;   // the books wait while someone is this close (Unity)

        // Names and effects from Unity's Perks.All. PassiDiCenere and Velo are left out as in Unity's desert:
        // there is no stealth here, whoever has noticed you hunts you.
        public static readonly PerkOffer[] Catalog =
        {
            new(PerkId.PelleDiPietra, Edition.T("Il Libro della Pietra"), Edition.T("Pelle di pietra"), "+50% di vita", new Color(0.90f, 0.46f, 0.30f)),
            new(PerkId.ManiSvelte, Edition.T("Il Libro delle Dita"), "Mani svelte", "ricarichi il 40% più in fretta", new Color(0.40f, 0.66f, 1.00f)),
            new(PerkId.DoppioColpo, Edition.T("Il Libro del Doppio"), "Doppio colpo", "cadenza di fuoco +33%", new Color(0.98f, 0.80f, 0.30f)),
            new(PerkId.Rinascita, Edition.T("Il Libro della Fenice"), Edition.T("Rinascita"), Edition.T("una rinascita al giorno, sul posto"), new Color(0.46f, 0.88f, 0.52f)),
            new(PerkId.SeteDiSangue, Edition.T("Il Libro del Sangue"), Edition.T("Sete di sangue"), "le uccisioni col coltello ti curano", new Color(0.92f, 0.20f, 0.24f)),
            new(PerkId.Occhio, Edition.T("Il Libro dell'Occhio"), Edition.T("Occhio della Torre"), "testa ×1,25; [G] vedi i nemici nei muri", new Color(0.30f, 0.90f, 0.78f))
        };

        public static string NameOf(PerkId id)
        {
            foreach (PerkOffer offer in Catalog)
                if (offer.Id == id) return offer.Name;
            return id.ToString();
        }

        public readonly List<BookStandNode> Stands = new();
        public bool Chosen { get; private set; }
        private float _renewCountdown = -1f;
        private Node3D? _viewer;
        private PlayerPerks _perks = null!;
        private Func<Vector3, bool>? _someoneNear;
        private Func<PerkId, bool>? _everyoneHas;

        public static BibliotecaNode Place(Node3D parent, Vector3 pos, bool alongX, Node3D? viewer, PlayerPerks perks,
            Func<Vector3, bool>? someoneNear = null, Func<PerkId, bool>? everyoneHas = null)
        {
            var lib = new BibliotecaNode
            {
                Name = Edition.T("Biblioteca"),
                Position = pos,
                _viewer = viewer,
                _perks = perks,
                _someoneNear = someoneNear,
                _everyoneHas = everyoneHas
            };
            parent.AddChild(lib);

            const float spacing = 1.75f;
            var offers = lib.PickOffers(3);
            for (int i = 0; i < offers.Count; i++)
            {
                float off = (i - (offers.Count - 1) * 0.5f) * spacing;
                Vector3 lp = alongX ? new Vector3(off, 0f, 0f) : new Vector3(0f, 0f, off);
                lib.Stands.Add(BookStandNode.Create(lib, lp, offers[i], i * 1.4f));
            }
            return lib;
        }

        public void OnStandBought(BookStandNode taken)
        {
            Chosen = true;
            _renewCountdown = RenewDelaySeconds;
            for (int i = 0; i < Stands.Count; i++)
            {
                if (Stands[i] == taken) Stands[i].Take();
                else Stands[i].Seal();
            }
        }

        public void RenewNow()
        {
            Chosen = false;
            _renewCountdown = -1f;
            var offers = PickOffers(Stands.Count);
            for (int i = 0; i < Stands.Count && i < offers.Count; i++)
                Stands[i].SetOffer(offers[i]);
        }

        public override void _Process(double delta)
        {
            if (_renewCountdown < 0f) return;
            if (_someoneNear?.Invoke(GlobalPosition) ?? (_viewer != null && IsInstanceValid(_viewer) && _viewer.GlobalPosition.DistanceTo(GlobalPosition) < HoldRange))
                return;

            _renewCountdown -= (float)delta;
            if (_renewCountdown <= 0f)
                RenewNow();
        }

        private List<PerkOffer> PickOffers(int count)
        {
            var pool = new List<PerkOffer>();
            for (int i = 0; i < Catalog.Length; i++)
            {
                if (!(_everyoneHas?.Invoke(Catalog[i].Id) ?? _perks.Has(Catalog[i].Id))) pool.Add(Catalog[i]);
            }
            if (pool.Count == 0) pool.AddRange(Catalog);
            int seed = unchecked((int)Time.GetTicksMsec() ^ (Stands.Count * 97));
            var rng = new Rng(seed);
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = rng.Range(0, i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            if (pool.Count > count) pool.RemoveRange(count, pool.Count - count);
            return pool;
        }
    }

    public partial class AltareNode : Node3D
    {
        public const int Price = 3000;
        public int Uses { get; private set; }
        private OmniLight3D _glow = null!;
        private float _flare;

        public static AltareNode Place(Node3D parent, Vector3 pos)
        {
            var altar = new AltareNode { Name = "Altare", Position = pos };
            parent.AddChild(altar);

            var stoneDark = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.23f, 0.25f), Roughness = 0.88f };
            var gold = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.74f, 0.26f), EmissionEnabled = true, Emission = new Color(1f, 0.74f, 0.26f), EmissionEnergyMultiplier = 2.6f };
            var iron = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.22f, 0.24f), Metallic = 0.8f, Roughness = 0.45f };

            if (Edition.Pirate) altar.AddChild(DesertPirateProps.Anvil());
            else
            {
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.5f, 0.18f, 0.9f) }, Position = new Vector3(0f, 0.09f, 0f), MaterialOverride = stoneDark });
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.26f, 0.62f, 0.68f) }, Position = new Vector3(0f, 0.49f, 0f), MaterialOverride = stoneDark });
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.5f, 0.12f, 0.9f) }, Position = new Vector3(0f, 0.86f, 0f), MaterialOverride = stoneDark });
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.008f, 0.66f) }, Position = new Vector3(0f, 0.924f, 0f), MaterialOverride = gold });
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.40f, 0.008f, 0.06f) }, Position = new Vector3(0f, 0.924f, 0.12f), MaterialOverride = gold });
                altar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.18f, 0.10f, 0.10f) }, Position = new Vector3(0.44f, 0.97f, 0f), MaterialOverride = iron });
            }

            var sb = new StaticBody3D();
            sb.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.5f, 0.95f, 0.9f) }, Position = new Vector3(0f, 0.475f, 0f) });
            altar.AddChild(sb);

            altar._glow = new OmniLight3D { Position = new Vector3(0f, 2.1f, 0f), LightColor = new Color(1f, 0.82f, 0.40f), LightEnergy = 1.5f, OmniRange = 7.5f, OmniAttenuation = 2f }.Pooled();
            altar.AddChild(altar._glow);
            return altar;
        }

        public string GetPrompt(string weaponName, bool alreadyUpgraded, int playerScore)
        {
            if (alreadyUpgraded) return Edition.T("L'ARMA IN MANO È GIÀ CONSACRATA");
            return playerScore >= Price
                ? Edition.F($"CONSACRAZIONE — {weaponName}: danno x1.7, caricatore x1.5 — {Price} punti")
                : Edition.F($"CONSACRAZIONE — {weaponName} — {Price} punti (ti mancano {Price - playerScore})");
        }

        public bool TryConsecrate(IDesertWorldServices world, bool alreadyUpgraded)
        {
            if (alreadyUpgraded || !world.TrySpendPoints(Price)) return false;
            Uses++;
            _flare = 1f;
            return true;
        }

        public override void _Process(double delta)
        {
            if (_flare > 0f)
            {
                _flare = MathF.Max(0f, _flare - (float)delta / 2.2f);
                _glow.LightEnergy = Mathf.Lerp(1.5f, 5.0f, _flare);
            }
        }
    }
}
