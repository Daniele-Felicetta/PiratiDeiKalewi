using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Combat;

namespace DesertPrototype
{
    /// <summary>What the pirates' island-ships (DesertSkyIslandSystem.Ships) ask of the director: a crew that comes aboard at
    /// once and is carried as the ship sails and turns, the men who haul it over the sand, the grenadiers' bombs leaving
    /// from the rail, and boarders let down on ropes.</summary>
    public partial class DesertEnemyDirector
    {
        /// <summary>A guard of a place, at once (not one a frame: a ship does not wait), and quiet about it.</summary>
        public EnemyRig SpawnGuardNow((long, int) unit, SiteGuard g) => SpawnGuard(unit, g, quiet: true);

        /// <summary>Everyone and everything of a place is moved along with it (its guards, the fallen too, and what lies there).</summary>
        public void CarryHolding((long, int) unit, Transform3D move)
        {
            if (!_holdings.TryGetValue(unit, out Holding held)) return;
            foreach (EnemyRig r in held.Guards)
                if (GodotObject.IsInstanceValid(r) && !r.IsQueuedForDeletion()) r.Carry(move);
            foreach (PickupRig p in held.Finds)
                if (GodotObject.IsInstanceValid(p) && !p.IsQueuedForDeletion()) p.GlobalPosition = move * p.GlobalPosition;
        }

        /// <summary>The living guards of a place.</summary>
        public IEnumerable<EnemyRig> GuardsOf((long, int) unit)
        {
            if (!_holdings.TryGetValue(unit, out Holding held)) yield break;
            foreach (EnemyRig r in held.Guards)
                if (GodotObject.IsInstanceValid(r) && !r.IsQueuedForDeletion() && !r.IsDead) yield return r;
        }

        /// <summary>Its bombs leave from where <paramref name="from"/> says (hand, quarry's feet → the point), not its hand.</summary>
        public void ThrowFrom(EnemyRig rig, Func<Vector3, Vector3, Vector3> from)
        {
            TrackedEnemy t = _enemies.Find(e => e.Rig == rig);
            if (t != null) t.ThrowFrom = from;
        }

        /// <summary>One of the men who haul a ship, on the sand, already on his rope.</summary>
        public EnemyRig SpawnHauler(Vector3 at, Vector3 ahead, float health)
        {
            EnemyRig rig = SpawnEnemy(Corsairs.Hauler, at, dormant: false, health: _ => health);
            if (rig == null) return null;
            rig.HaulPlace = at;
            rig.HaulAhead = ahead;
            rig.Rotation = new Vector3(0f, Mathf.Atan2(-ahead.X, -ahead.Z), 0f);
            return rig;
        }

        /// <summary>A boarder let down from a ship on a rope from <paramref name="top"/>: he slides as fast as he must to be
        /// down within a few seconds, and fights where he lands. One of those about on the sand.</summary>
        public EnemyRig DropBoarder(Vector3 top)
        {
            float drop = top.Y - SampleGround(top.X, top.Z);
            EnemyRig rig = SpawnEnemy(Corsairs.Boarder, top, dormant: false);
            if (rig == null) return null;
            rig.DropSpeed = MathF.Max(7f, drop / 4.5f);
            rig.DropIn();
            Roam(rig);
            return rig;
        }
    }
}
