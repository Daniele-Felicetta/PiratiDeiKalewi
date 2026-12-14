using System;
using Godot;
using GodotKit;
using PryingEyes.Proc;
using ProcTheme = PryingEyes.Proc.Theme;

namespace DesertPrototype
{
    /// <summary>One kind of creature, with Unity's numbers (Enemy.cs, Enemy.Varianti.cs, EnemyTemi.cs).</summary>
    public sealed class Species
    {
        public string Model = "res://assets/Models/Monaco/monaco.fbx";
        /// <summary>A body built in code instead of the model.</summary>
        public Func<EnemyRig, Node3D> Build;
        public EnemyBehaviorKind Behavior = EnemyBehaviorKind.Walker;
        public bool Flying, Boss;
        public float Health, SpeedMin, SpeedMax, Scale = 1f;
        /// <summary>A blow does Damage plus up to Spread, from within Reach; walkers stop at Stop.</summary>
        public float Damage, Spread = 6f, Cooldown = 1.9f, Reach = 2.1f, Stop = 1.3f;
        public float EnrageDamage = 6f, EnrageSpeed = 1.25f;
        public float Resist = 1f, MeleeResist;
        public int Volley, EnragedVolley;
        public float BoltDamage, CastWindup = 1f, CastCooldown = 3f;
        public float SpottedEvery;
        public float BodyRadius, BodyHeight, HeadRadius;
        public Vector3 HeadAt;
        public Color Glow = new(0.95f, 0.35f, 0.18f);
        /// <summary>What a bullet throws out of it.</summary>
        public EnemyImpact Impact = EnemyImpact.Blood;
        /// <summary>Its voice, heard as it wakes and as it dies (a sound's name; null: none).</summary>
        public string Cry;
        /// <summary>The sound of its body breaking as it dies (a sound's name; null: none).</summary>
        public string Breaks;

        public float Speed(float roll) => Mathf.Lerp(SpeedMin, SpeedMax, roll);
    }

    public static class DesertBestiary
    {
        private const string AbbotModel = "res://assets/Models/Abate/abate.fbx";
        private const string EyeModel = "res://assets/Models/Occhio/occhio.fbx";

        public static bool IsFlying(string kind) => kind is "Occhio" or "Veglia" or "Medusa" or "Sentinella";

        /// <summary>Unity's PickType, for the sand and its buildings: mostly monks, more variety further from home; the
        /// theatres and sanatoria often have their own.</summary>
        public static string PickDesert(Rng rng, ProcTheme theme, float danger)
        {
            if (theme == ProcTheme.Teatro && rng.Chance(0.45)) return "Maschera";
            if (theme == ProcTheme.Sanatorio && rng.Chance(0.45)) return "Infermiere";
            double[] weights =
            {
                60.0,
                danger >= 1.3f ? 12.0 * (danger - 1f) : 0.0,
                danger >= 1.2f ? 13.0 : 0.0,
                danger >= 1.5f ? 9.0 : 0.0,
                danger >= 1.8f ? 7.0 : 0.0,
                danger >= 2.3f ? 4.0 : 0.0,
                danger >= 1.1f ? 16.0 : 0.0,
                danger >= 1.25f ? 9.0 + 4.0 * (danger - 1.25f) : 0.0
            };
            return rng.Weighted(weights) switch
            {
                1 => "Abate", 2 => "Occhio", 3 => "Flagellante", 4 => "Appestato", 5 => "Statua", 6 => "Predone", 7 => "Soldato",
                _ => "Monaco"
            };
        }

        public static Species Of(string kind) => kind switch
        {
            "Abate" => Heavy(320f, 1.10f, 1.35f),
            "Portachiavi" => With(Heavy(260f, 1.25f, 1.25f), s =>
            {
                s.Model = "";
                s.Build = DesertCreatureModels.KeyKeeper;
                s.Scale = 1f;
                s.BodyRadius = 0.46f;
                s.BodyHeight = 1.56f;
                s.HeadAt = new Vector3(0f, 0.96f, -0.41f);   // the keyhole on its front (the body faces -Z)
                s.HeadRadius = 0.16f;
                s.Glow = new Color(1f, 0.62f, 0.22f);
                s.Impact = EnemyImpact.Sparks;   // iron
            }),
            "Primario" => With(Heavy(360f, 1.0f, 1.2f), s =>
            {
                s.Model = "res://assets/Models/Monaco/monaco.fbx";
                s.SpottedEvery = 45f;   // calls for the ward
                s.Glow = new Color(0.76f, 0.98f, 0.90f);
            }),
            "Cardinale" => With(Heavy(3200f, 1.05f, 1.15f), s =>
            {
                s.Behavior = EnemyBehaviorKind.BossCaster;
                s.Boss = true;
                s.Scale = 1.52f;
                s.EnrageSpeed = 1f;   // the boss's own fury quickens it (EnemyRig)
                s.BoltDamage = 9f;
                s.Glow = new Color(1.00f, 0.32f, 0.16f);
            }),

            "Occhio" => PryingEyes.Edition.Pirate
                ? With(Flyer(80f, 2.5f, 3.3f, 8f, 4f, 1.8f), s =>
                {
                    // Pirati dei Kalewi: the frigatebird, the man-o'-war bird, flies in place of the eye
                    s.Model = "";
                    s.Build = DesertCreatureModels.Frigate;
                    s.BodyRadius = 0.34f;
                    s.BodyHeight = 0.8f;
                    s.HeadAt = new Vector3(0f, 0.55f, -0.4f);   // the head, in front (the body faces -Z)
                    s.HeadRadius = 0.12f;
                    s.Impact = EnemyImpact.Feathers;
                    s.Cry = "rattle";   // it drums its red pouch
                    s.Glow = new Color(1f, 0.32f, 0.2f);
                })
                : Flyer(80f, 2.5f, 3.3f, 8f, 4f, 1.8f),
            "Veglia" => With(Flyer(60f, 3.5f, 3.5f, 8f, 4f, 1.5f), s =>
            {
                s.Model = "";
                s.Build = DesertCreatureModels.Vigil;
                s.HeadAt = new Vector3(0f, 0.475f, -0.123f);   // the iris
                s.HeadRadius = 0.16f;
                s.Glow = new Color(1.00f, 0.64f, 0.24f);
                s.Impact = EnemyImpact.Sparks;   // a lantern
                if (PryingEyes.Edition.Pirate) s.Breaks = "impact_glass";
            }),
            "Medusa" => With(Flyer(140f, 1.9f, 1.9f, 15f, 4f, 2.6f), s =>
            {
                s.Model = "res://assets/Models/Medusa/medusa.fbx";
                s.Scale = 1.08f;
                s.Glow = new Color(0.28f, 0.92f, 0.78f);
                s.Impact = EnemyImpact.Ichor;
            }),
            "Sentinella" => With(Flyer(185f, 2.45f, 2.45f, 0f, 0f, 3.5f), s =>
            {
                s.Model = "";
                s.Build = DesertCreatureModels.Sentinel;
                s.Behavior = EnemyBehaviorKind.Marksman;
                s.BoltDamage = 16f;
                s.CastWindup = 0.85f;
                s.CastCooldown = 3.5f;
                s.BodyRadius = 0.40f;
                s.BodyHeight = 0.9f;
                s.HeadAt = new Vector3(0f, 0.49f, -0.36f);   // the lit eye
                s.HeadRadius = 0.14f;
                s.Glow = new Color(1.00f, 0.57f, 0.17f);
                s.Impact = EnemyImpact.Sparks;   // brass
                s.Breaks = "impact_metal";
            }),

            "Flagellante" => new Species
            {
                Health = 95f, SpeedMin = 2.35f, SpeedMax = 2.75f, Scale = 0.96f, Behavior = EnemyBehaviorKind.Leaper,
                Damage = 11f, Cooldown = 1.05f, Reach = 2.0f, Glow = new Color(0.92f, 0.16f, 0.14f)
            },
            "Appestato" => new Species
            {
                Health = 230f, SpeedMin = 0.95f, SpeedMax = 1.10f, Scale = 1.06f, Behavior = EnemyBehaviorKind.PlagueBurst,
                Damage = 0f, Glow = new Color(0.45f, 0.92f, 0.28f)
            },
            "Statua" => new Species
            {
                Health = 720f, SpeedMin = 5.2f, SpeedMax = 5.2f, Scale = 1.08f, Behavior = EnemyBehaviorKind.Statue,
                Damage = 38f, Cooldown = 1.5f, Resist = 0.40f, MeleeResist = 0.15f, Glow = new Color(0.9f, 0.85f, 0.75f),
                Impact = EnemyImpact.Splinters,   // a figurehead's carved wood
                Breaks = PryingEyes.Edition.Pirate ? "impact_wood" : "impact_stone"
            },
            "Maschera" => new Species
            {
                Health = 150f, SpeedMin = 1.55f, SpeedMax = 1.90f, Scale = 0.98f,
                Damage = 12f, Cooldown = 1.6f, Reach = 2.3f, SpottedEvery = 14f, Glow = new Color(1f, 0.46f, 0.12f)
            },
            "Direttore" => new Species
            {
                Health = 330f, SpeedMin = 0.95f, SpeedMax = 1.15f, Scale = 1.2f,
                Damage = 18f, Cooldown = 2.3f, Reach = 2.5f,
                Volley = 3, EnragedVolley = 2, BoltDamage = 7f, CastWindup = 1.2f, CastCooldown = 3.4f,
                Glow = new Color(0.72f, 0.82f, 1f)
            },
            "Infermiere" => new Species
            {
                Health = 190f, SpeedMin = 1.35f, SpeedMax = 1.70f, Scale = 1.02f,
                Damage = 10f, Cooldown = 1.5f, Reach = 2.2f, Glow = new Color(0.55f, 1f, 0.35f)
            },
            _ => new Species   // Monaco
            {
                Health = 200f, SpeedMin = 1.30f, SpeedMax = 1.60f,
                Damage = 16f
            }
        };

        /// <summary>The abbot's build: slow, hard-hitting, from further off.</summary>
        private static Species Heavy(float health, float speedMin, float speedMax) => new()
        {
            Model = AbbotModel, Health = health, SpeedMin = speedMin, SpeedMax = speedMax, Scale = 1.30f,
            Damage = 22f, Spread = 8f, Cooldown = 2.5f, Reach = 2.8f, Stop = 1.8f, EnrageSpeed = 1.3f,
            Glow = new Color(0.92f, 0.25f, 0.22f)
        };

        private static Species Flyer(float health, float speedMin, float speedMax, float damage, float spread, float cooldown) => new()
        {
            Model = EyeModel, Behavior = EnemyBehaviorKind.Flying, Flying = true, Health = health, SpeedMin = speedMin, SpeedMax = speedMax,
            Damage = damage, Spread = spread, Cooldown = cooldown, EnrageDamage = 0f, EnrageSpeed = 1.2f,
            Glow = new Color(0.98f, 0.65f, 0.22f)
        };

        private static Species With(Species s, Action<Species> change)
        {
            change(s);
            return s;
        }
    }
}
