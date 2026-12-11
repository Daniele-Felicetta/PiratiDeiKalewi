#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    /// <summary>
    /// Far-distance building facade ("far skin") visible from 280m out to 760m (kept to 830m): the facade drawing
    /// without its details, with full walls and painted windows (Unity's SiteFacade). Inflated slightly outward (+0.04m)
    /// so true shells never z-fight while streaming in, and hidden once the full shell is ready while keeping
    /// rooftop/dungeon DesertBanners visible.
    /// </summary>
    public sealed class SiteFacade
    {
        public const float BuildRadius = 760f;
        public const float KeepRadius = 830f;
        private const int RoomsPerPiece = 14;

        public readonly Site Site;
        private readonly Node3D _root;
        private readonly List<(int Unit, int From, int To)> _pieces = new();
        private readonly List<DesertBanner> _banners = new();
        private int _next;
        private bool _shown = true;
        private bool _bannersDone;

        public bool Done => _next >= _pieces.Count;
        public bool Shown => _shown;
        public int Vertices { get; private set; }
        public int Pieces => _pieces.Count;

        private Plan PlanOf(int u) => Site.IsStack ? Site.levels[u] : Site.plan;
        private float YOf(int u) => Site.IsStack ? Site.LevelY(u) : Site.padY;

        public SiteFacade(Site site, Node3D parent)
        {
            Site = site;
            _root = new Node3D { Name = $"FarSkin_{site.cx}_{site.cz}_{site.kind}" };
            parent.AddChild(_root);

            if (!site.IsStack) AddPieces(0);
            else if (site.IsTower)
            {
                for (int u = 0; u < site.LevelCount; u++) AddPieces(u);
            }
            else AddPieces(site.entrance);
        }

        private void AddPieces(int u)
        {
            var plan = PlanOf(u);
            if (plan == null) return;
            int n = plan.rooms.Count;
            for (int a = 0; a < n; a += RoomsPerPiece)
                _pieces.Add((u, a, a + RoomsPerPiece));
        }

        public bool Step()
        {
            if (Done) return false;
            var pc = _pieces[_next++];
            var plan = PlanOf(pc.Unit);
            if (plan == null) return true;

            bool top = DesertSiteBuilder.TopFloor(Site, pc.Unit);
            var mb = new Facades.MeshBuilder();
            DesertSiteBuilder.SetFacadeSite(Site, pc.Unit, false);
            Facades.FloorBuilder.FacadeBuild(plan, YOf(pc.Unit), Site.palette, top, Site.IsStack && top, true, false,
                mb, mb, pc.From, pc.To, Site.IsTower && top);
            DesertSiteBuilder.ClearFacadeSite();

            Node3D bannerHost = (_root.GetParent() as Node3D) ?? _root;
            if (top && Site.IsTower && !_bannersDone && pc.To >= plan.rooms.Count)
            {
                _bannersDone = true;
                var bn = DesertBanner.OnTower(bannerHost, Site);
                if (bn != null) _banners.Add(bn);
                var wallBanners = DesertBanner.OnTowerWalls(bannerHost, Site);
                for (int i = 0; i < wallBanners.Count; i++) _banners.Add(wallBanners[i]);
            }
            else if (top && Site.IsDungeon && !_bannersDone && pc.To >= plan.rooms.Count)
            {
                _bannersDone = true;
                var bn = DesertBanner.OnDungeon(bannerHost, Site);
                if (bn != null) _banners.Add(bn);
            }

            if (mb.Empty) return true;

            var mesh = mb.ToMesh($"Far_{Site.cx}_{Site.cz}_{pc.Unit}_{pc.From}");
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                Vertices += mesh.SurfaceGetArrayLen(s);

            var pieceNode = new MeshInstance3D
            {
                Name = $"Piece_{pc.Unit}_{pc.From}",
                Mesh = mesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _root.AddChild(pieceNode);
            return true;
        }

        public void SetVisible(bool visible)
        {
            if (visible == _shown) return;
            _shown = visible;
            if (GodotObject.IsInstanceValid(_root))
                _root.Visible = visible;
        }

        public void SetBannerAtmosphere(IDesertAtmosphereState? atmo)
        {
            for (int i = 0; i < _banners.Count; i++)
            {
                if (GodotObject.IsInstanceValid(_banners[i]))
                    _banners[i].Atmosphere = atmo;
            }
        }

        public void Destroy()
        {
            if (GodotObject.IsInstanceValid(_root))
                _root.QueueFree();
            for (int i = 0; i < _banners.Count; i++)
            {
                if (GodotObject.IsInstanceValid(_banners[i]))
                    _banners[i].QueueFree();
            }
            _banners.Clear();
        }
    }

    /// <summary>
    /// Streams SiteFacade far skins across 280-830m around the player, coordinating visibility with DesertSiteManager.
    /// </summary>
    public partial class DesertFacadeBuilder : Node3D
    {
        public Node3D? Viewer { get; set; }
        /// <summary>The other players in split screen: the far skins stand around them too.</summary>
        public List<Vector3> AdditionalViewers { get; } = new();
        public DesertSiteManager? SiteManager { get; set; }
        public IDesertAtmosphereState? Atmosphere { get; set; }

        private readonly Dictionary<long, SiteFacade> _farOf = new();
        private readonly List<Site> _nearSites = new();
        private readonly List<Site> _otherSites = new();
        private readonly List<SiteFacade> _pending = new();
        private readonly List<long> _goneKeys = new();
        private readonly Stopwatch _watch = new();
        private float _planTimer;

        public int FarSkins => _farOf.Count;
        public int FarSkinsDone
        {
            get
            {
                int n = 0;
                foreach (var f in _farOf.Values) if (f.Done) n++;
                return n;
            }
        }
        public int FarSkinsShown
        {
            get
            {
                int n = 0;
                foreach (var f in _farOf.Values) if (f.Shown) n++;
                return n;
            }
        }

        public SiteFacade? GetFarSkin(Site s) => _farOf.TryGetValue(DesertSiteManager.Key(s), out var f) ? f : null;

        public override void _Process(double delta)
        {
            Vector3 primary = Viewer != null && IsInstanceValid(Viewer) ? Viewer.GlobalPosition : Vector3.Zero;
            _planTimer -= (float)delta;
            if (_planTimer <= 0f)
            {
                _planTimer = 0.25f;
                PlanFarSkins(primary);
            }
            StepBudget();
        }

        private float NearestFoot(Site s, Vector3 primary)
        {
            float d = SiteRuntime.FootDist(s, primary);
            for (int i = 0; i < AdditionalViewers.Count; i++)
                d = MathF.Min(d, SiteRuntime.FootDist(s, AdditionalViewers[i]));
            return d;
        }

        private void PlanFarSkins(Vector3 primary)
        {
            _nearSites.Clear();
            DesertWorld.SitesNear(primary.X, primary.Z, SiteFacade.BuildRadius, _nearSites);
            for (int i = 0; i < AdditionalViewers.Count; i++)
            {
                _otherSites.Clear();
                DesertWorld.SitesNear(AdditionalViewers[i].X, AdditionalViewers[i].Z, SiteFacade.BuildRadius, _otherSites);
                _nearSites.AddRange(_otherSites);
            }
            var keep = new HashSet<long>();

            for (int i = 0; i < _nearSites.Count; i++)
            {
                var s = _nearSites[i];
                float dist = NearestFoot(s, primary);
                if (dist > SiteFacade.BuildRadius) continue;
                long k = DesertSiteManager.Key(s);
                keep.Add(k);
                if (!_farOf.ContainsKey(k))
                    _farOf[k] = new SiteFacade(s, this);
            }

            _goneKeys.Clear();
            foreach (var kv in _farOf)
            {
                float dist = NearestFoot(kv.Value.Site, primary);
                if (dist > SiteFacade.KeepRadius && !keep.Contains(kv.Key))
                    _goneKeys.Add(kv.Key);
            }
            for (int i = 0; i < _goneKeys.Count; i++)
            {
                long k = _goneKeys[i];
                _farOf[k].Destroy();
                _farOf.Remove(k);
            }

            _pending.Clear();
            foreach (var f in _farOf.Values)
            {
                bool hideForShell = SiteManager != null && SiteManager.IsShellBuilt(f.Site);
                f.SetVisible(!hideForShell);
                f.SetBannerAtmosphere(Atmosphere);
                if (f.Shown && !f.Done)
                    _pending.Add(f);
            }
            _pending.Sort((a, b) => NearestFoot(a.Site, primary).CompareTo(NearestFoot(b.Site, primary)));
        }

        private void StepBudget()
        {
            if (_pending.Count == 0) return;
            _watch.Restart();
            const double budgetMs = 2.5;
            for (int i = 0; i < _pending.Count; i++)
            {
                var f = _pending[i];
                while (f.Step())
                {
                    if (_watch.Elapsed.TotalMilliseconds >= budgetMs) return;
                }
            }
        }

        public void ClearAll()
        {
            foreach (var f in _farOf.Values) f.Destroy();
            _farOf.Clear();
            _pending.Clear();
        }
    }
}
