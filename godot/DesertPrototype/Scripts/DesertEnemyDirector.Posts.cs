using Godot;
using GodotKit;

namespace DesertPrototype
{
    public partial class DesertEnemyDirector
    {
        /// <summary>Is one of a place's guards on its feet within a distance of a point (a gun's gunner at his post)?</summary>
        public bool GuardNear((long, int) unit, Vector3 at, float within) => NearestGuard(unit, at)?.GlobalPosition.DistanceTo(at) < within;

        /// <summary>The guard of a place on its feet nearest a point, or null.</summary>
        public EnemyRig NearestGuard((long, int) unit, Vector3 at)
        {
            if (!_holdings.TryGetValue(unit, out Holding held)) return null;
            EnemyRig best = null;
            float nearest = float.MaxValue;
            foreach (EnemyRig r in held.Guards)
            {
                if (!GodotObject.IsInstanceValid(r) || r.IsQueuedForDeletion() || r.IsDead) continue;
                float d = r.GlobalPosition.DistanceSquaredTo(at);
                if (d >= nearest) continue;
                nearest = d;
                best = r;
            }
            return best;
        }
    }
}
