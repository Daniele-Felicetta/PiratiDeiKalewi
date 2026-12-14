#nullable enable
using System;
using PryingEyes;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Cattedrale;
using PryingEyes.Combat;
using PryingEyes.Deserto;
using PryingEyes.Proc;

namespace DesertPrototype
{
    /// <summary>
    /// Shared Desert mode session state (active/suspended state, world seed, clock day/hour,
    /// persistent Taken items, BossesDown, and DungeonsWon registry).
    /// </summary>
    public static class DesertMode
    {
        public static bool Active { get; private set; } = true;
        public static bool Suspended { get; private set; }
        public static bool Alive => Active || Suspended;
        public static int Seed { get; private set; } = 1;
        public static float ClockHour { get; set; } = 8.5f;
        public static int ClockDay { get; set; }

        public static readonly HashSet<long> DungeonsWon = new();
        public static readonly HashSet<long> Taken = new();
        public static readonly HashSet<long> BossesDown = new();

        public static long DungeonKey(Site s) => Pack(s, 0, 900);
        public static bool IsWon(Site s) => s != null && DungeonsWon.Contains(DungeonKey(s));

        public static long Pack(Site s, int level, int index) =>
            ((long)(s.cx + 4096) << 40) ^ ((long)(s.cz + 4096) << 24) ^ ((long)(level & 0xff) << 16) ^ (uint)(index & 0xffff);

        public static void Begin(int seed)
        {
            Active = true;
            Suspended = false;
            Seed = seed;
            DesertWorld.Reset(seed);
            ClockHour = 8.5f;
            ClockDay = 0;
            Taken.Clear();
            BossesDown.Clear();
            DungeonsWon.Clear();
            Opere.IncludeDesert = true;
        }

        public static void End()
        {
            Active = false;
            Suspended = false;
            Opere.IncludeDesert = false;
        }

        public static void Suspend()
        {
            if (!Active) return;
            Active = false;
            Suspended = true;
        }

        public static void Resume()
        {
            if (!Suspended) return;
            Suspended = false;
            Active = true;
        }

        public static float Danger(float x, float z)
        {
            float d = MathF.Sqrt(x * x + z * z);
            return 1f + MathF.Min(3f, d / 1500f);
        }

        public static int BranchOf(Site s) =>
            (int)((uint)DesertNoise.Hash(s.cx, s.cz, Seed + 91) % 4u);

        public static int DungeonBranch(Site s) =>
            Math.Clamp((int)((Danger(s.x, s.z) - 1f) / 0.75f), 0, 3);
    }
}
