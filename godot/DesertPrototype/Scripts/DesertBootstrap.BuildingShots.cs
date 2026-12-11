using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    public partial class DesertBootstrap
    {
        private Site _auditSite;
        private bool _auditFar;

        /// <summary>A place under the camera has to be built before it is photographed: its shells, or from far its skin.</summary>
        private bool AuditSiteReady()
        {
            if (_auditSite == null) return true;
            if (!_auditFar) return _siteManager.IsShellBuilt(_auditSite);
            return !_siteManager.IsShellBuilt(_auditSite) && _facades.GetFarSkin(_auditSite) is { Done: true, Shown: true };
        }

        /// <summary>Towers, theatres and houses from the viewpoints of Unity's photographs (DesertTest.Facades.cs and its
        /// "ext" shots), on the same places, to compare the two.</summary>
        private List<AuditShot> BuildingShots()
        {
            var shots = new List<AuditShot>();
            var seen = new HashSet<string>();
            var towers = new List<Site>();
            var landmark = DesertWorld.Landmark();
            static string TowerKey(Site s) => (s.church ? "chiesa" : s.theme.ToString()) + "/" + s.state;
            if (landmark != null) { towers.Add(landmark); seen.Add(TowerKey(landmark)); }
            PickDistinct(s => s.IsTower && s != landmark, TowerKey, 4, towers, seen);
            var theatres = new List<Site>();
            PickDistinct(s => s.kind == SiteKind.Teatro && s.plan != null, s => s.state.ToString(), 2, theatres, new HashSet<string>());
            var houses = new List<Site>();
            var welcome = DesertWorld.Welcome();
            if (welcome != null) houses.Add(welcome);
            PickDistinct(s => s != welcome && !s.IsStack && s.plan != null && s.state == BuildingState.Ruin, s => s.kind.ToString(), 3, houses, new HashSet<string>());

            // as a player standing there sees it: eyes over the ground, and the world streamed in around them
            void Add(string name, Site s, Vector3 from, Vector3 look, float hour, bool far = false, bool aloft = false)
            {
                if (!aloft) from.Y = DesertWorld.Height(from.X, from.Z) + 1.65f;
                shots.Add(new AuditShot(name, from, look, hour, () =>
                {
                    _atmosphere.ForceStorm(-1f);
                    _selectHub?.SetOpen(false);
                    _hudLayer.Visible = false;
                    _player.Teleport(new Vector3(from.X, DesertWorld.Height(from.X, from.Z) + 0.2f, from.Z));
                    _auditSite = s;
                    _auditFar = far;
                }));
            }

            if (towers.Count > 0)
            {
                var s = towers[0];
                var (door, face) = SandDoor(s);
                Vector3 side = Vector3.Up.Cross(face), centre = new(s.CentreX, s.padY, s.CentreZ);
                float h = s.Height, day = SunOn(face);
                Add("28_tower_door.png", s, door + face * 11f, new Vector3(door.X, s.padY + 6.5f, door.Z), day);
                Add("29_tower_whole.png", s, centre + (face * 0.8f + side * 0.6f).Normalized() * 78f, centre + Vector3.Up * h * 0.48f, day);
                Add("30_tower_night.png", s, centre + (face * 0.9f - side * 0.45f).Normalized() * 52f, centre + Vector3.Up * h * 0.36f, 22.8f);
                Add("31_tower_horizon.png", s, centre + face * 520f, centre + Vector3.Up * h * 0.5f, day, far: true);
            }
            for (int i = 1; i < towers.Count && i < 4; i++)
            {
                var s = towers[i];
                var (door, face) = SandDoor(s);
                Vector3 side = Vector3.Up.Cross(face), centre = new(s.CentreX, s.padY, s.CentreZ);
                Add($"3{1 + i}_tower{i + 1}_thirty.png", s, door + face * 28f + side * 13f, centre + Vector3.Up * s.Height * 0.4f, SunOn(face));
            }
            if (towers.Count > 1)
            {
                var s = towers[1];
                var wall = new Vector3(s.fx0 + (s.fx1 - s.fx0) * 0.62f, s.padY, s.fz0);
                Add("35_tower2_wall.png", s, wall + Vector3.Forward * 3.4f + Vector3.Left * 3.5f, wall + new Vector3(0.8f, 4.6f, 0f), SunOn(Vector3.Forward));
            }
            for (int i = 0; i < theatres.Count; i++)
            {
                var s = theatres[i];
                var foyer = s.plan.Find(RoomKind.Foyer);
                var hall = s.plan.Find(RoomKind.Platea);
                if (foyer == null || hall == null) continue;
                var away = new Vector3(foyer.CenterX - hall.CenterX, 0f, foyer.CenterZ - hall.CenterZ);
                var face = MathF.Abs(away.X) > MathF.Abs(away.Z) ? new Vector3(MathF.Sign(away.X), 0f, 0f) : new Vector3(0f, 0f, MathF.Sign(away.Z));
                var side = Vector3.Up.Cross(face);
                var front = new Vector3(foyer.CenterX, s.padY, foyer.CenterZ) + face * (MathF.Abs(face.X) > 0.5f ? foyer.W : foyer.D) * 0.05f;
                float day = SunOn(face);
                Add($"{36 + i * 2}_theatre{i + 1}_front.png", s, front + face * 17f, front + Vector3.Up * 4.2f, day);
                Add($"{37 + i * 2}_theatre{i + 1}_quarter.png", s, front + face * 19f + side * 19f, front + Vector3.Up * 4f - side * 1.5f, day);
            }
            for (int i = 0; i < houses.Count; i++)
            {
                var s = houses[i];
                float dist = MathF.Max(18f, 0.45f * MathF.Max(s.fx1 - s.fx0, s.fz1 - s.fz0) + 14f);
                var centre = new Vector3(s.CentreX, s.padY + 2.5f, s.CentreZ);
                Add($"{40 + i}_house{i + 1}.png", s, new Vector3(s.CentreX - dist, 0f, s.CentreZ - dist), centre, 10.5f);
                if (i == 1)
                    Add("43_house2_above.png", s, new Vector3(s.CentreX, s.padY + 56f, s.CentreZ - dist * 1.15f),
                        new Vector3(s.CentreX, s.padY + 3f, s.CentreZ), 10.5f, aloft: true);
            }
            return shots;
        }

        private static void PickDistinct(Func<Site, bool> want, Func<Site, string> key, int count, List<Site> into, HashSet<string> seen)
        {
            for (int ring = 1; ring <= 16 && into.Count < count; ring++)
                for (int cx = -ring; cx <= ring && into.Count < count; cx++)
                    for (int cz = -ring; cz <= ring && into.Count < count; cz++)
                    {
                        if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != ring) continue;
                        var s = DesertWorld.SiteOf(cx, cz);
                        if (s != null && want(s) && seen.Add(key(s))) into.Add(s);
                    }
        }

        /// <summary>The widest door onto the sand of a place and the way it looks; without doors, the south side.</summary>
        private static (Vector3 at, Vector3 outward) SandDoor(Site s)
        {
            var p = s.IsStack ? s.levels[s.entrance] : s.plan;
            Opening best = null;
            foreach (var o in p.openings)
                if (o.b < 0 && o.sill < 0.01f && !o.oneSided && o.style != OpenStyle.Ascensore && o.style != OpenStyle.Passaggio && (best == null || o.width > best.width))
                    best = o;
            if (best == null) return (new Vector3(s.CentreX, s.padY, s.fz0), Vector3.Forward);
            var r = p.rooms[best.a];
            float c = best.center * 0.1f, line = best.line * 0.1f;
            return best.alongX
                ? (new Vector3(c, s.padY, line), new Vector3(0f, 0f, MathF.Sign(line - r.CenterZ)))
                : (new Vector3(line, s.padY, c), new Vector3(MathF.Sign(line - r.CenterX), 0f, 0f));
        }

        /// <summary>The hour at which the sun strikes a wall looking towards 'face' aslant, so that its relief reads.</summary>
        private static float SunOn(Vector3 face)
        {
            float best = 11f, score = float.MaxValue;
            foreach (float h in new[] { 8.2f, 9.5f, 11f, 13f, 14.8f, 16.2f })
            {
                var e = DesertClock.Evaluate(h);
                float miss = MathF.Abs(new Vector3(e.sunX, 0f, e.sunZ).Normalized().Dot(face) - 0.62f);
                if (miss < score) { score = miss; best = h; }
            }
            return best;
        }
    }
}
