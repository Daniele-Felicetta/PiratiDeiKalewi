using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>Whoever can say what a bullet struck in the world (a combat controller looks for it among its parents).</summary>
    public interface IDesertShotSurfaces
    {
        ImpactSurface ShotSurfaceAt(Vector3 at, Vector3 normal, Node collider);
    }

    public partial class DesertBootstrap : IDesertShotSurfaces
    {
        /// <summary>The family of what a bullet struck (docs/game/feel-and-reflections.md): vehicles are metal, players cloth;
        /// elsewhere the kind of ground the footsteps hear there, read for a floor, a wall or a ceiling (a wall in the sand
        /// is stone, a trunk in the forest wood, a ceiling plaster, ice glass).</summary>
        public ImpactSurface ShotSurfaceAt(Vector3 at, Vector3 normal, Node collider)
        {
            if (collider is VehicleBikeRig or PlaneRig) return ImpactSurface.Metal;
            if (collider is PlayerRig) return ImpactSurface.Fabric;
            if (normal.Y < -0.55f) return ImpactSurface.Plaster;
            bool floor = normal.Y > 0.55f;
            DesertSurfaceKind kind = _worldRouter != null ? _worldRouter.GetSurfaceAt(at - normal * 0.02f) : DesertSurfaceKind.Sand;
            return kind switch
            {
                DesertSurfaceKind.Stone => ImpactSurface.Stone,
                DesertSurfaceKind.Wood => ImpactSurface.Wood,
                DesertSurfaceKind.Metal => ImpactSurface.Metal,
                DesertSurfaceKind.Water => ImpactSurface.Water,
                DesertSurfaceKind.Ice => ImpactSurface.Glass,
                DesertSurfaceKind.Carpet => floor ? ImpactSurface.Fabric : ImpactSurface.Plaster,
                DesertSurfaceKind.Forest => floor ? ImpactSurface.Earth : ImpactSurface.Wood,
                DesertSurfaceKind.Meadow => floor ? ImpactSurface.Earth : ImpactSurface.Stone,
                _ => floor ? ImpactSurface.Sand : ImpactSurface.Stone
            };
        }
    }
}
