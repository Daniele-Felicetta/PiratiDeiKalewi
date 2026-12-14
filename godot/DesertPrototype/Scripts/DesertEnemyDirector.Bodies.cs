using System;
using Godot;
using GodotKit;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    public partial class DesertEnemyDirector
    {
        /// <summary>A dead body comes down: the dust of the ground it falls on (stone below ground, earth up on an island,
        /// sand on the sand) thrown out round it, as much as the fall was hard; a thud when it was.</summary>
        private void BodyDown(Vector3 at, float speed, float size)
        {
            ImpactFx fx = ImpactFx.Of(this);
            if (fx == null) return;
            ImpactSurface ground = DesertMode.Suspended ? ImpactSurface.Stone
                : at.Y > DesertWorld.Height(at.X, at.Z) + 12f ? ImpactSurface.Earth
                : ImpactSurface.Sand;
            float k = Math.Clamp(0.55f + speed * 0.12f, 0.6f, 1.5f) * Math.Clamp(size, 0.6f, 1.6f);
            float volume = 0f;
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.Tau / 4f + (float)_rng.NextDouble() * 0.8f;
                var round = new Vector3(MathF.Cos(a), 0.45f, MathF.Sin(a)).Normalized();
                fx.Surface(ground, at + round * 0.25f * k + Vector3.Up * 0.04f, round, Vector3.Zero, 1.7f * k, false, out volume, out _);
            }
            if (speed > 3.5f)
                OnPlaySound?.Invoke(ground == ImpactSurface.Stone ? "impact_stone" : ground == ImpactSurface.Earth ? "impact_earth" : "impact_sand",
                    at, Math.Min(1f, volume * speed / 7f), 0.55f);
        }
    }
}
