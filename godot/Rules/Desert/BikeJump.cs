using System;

namespace PryingEyes.Deserto
{
    /// <summary>The leap off a moving desert bike, as numbers. Nothing here knows the engine, a bike or a player: <see cref="PlayerController"/> asks it how high to throw the rider and how much of the
    /// bike's speed the rider keeps, and <see cref="DesertBike"/> asks it how a bike with nobody on it slows down. The height grows with the speed at which the rider leaves (the faster bike is the dearer
    /// one, so the old rule of the store, "the dearer the bike the higher the leap", is still true), but the way it grows is a ramp with a floor and a ceiling and not a doubling at each price: in the first
    /// version of this rule the dearest bike threw the rider 1,280 m up.
    /// <list type="bullet">
    /// <item>Under <see cref="MinSpeed"/> (14 km/h), on the ground, the rider steps off, there is no leap. In the air there is always one (<see cref="Leaps"/>): the rider may leave the bike whenever he
    /// wants, on the island, on the lift and on the slide too, and off the rim of the island.</item>
    /// <item>In the air the leap is a push off the bike (<see cref="AirPush"/>) on top of the way the bike was going, up or down (<see cref="AirLaunch"/>); a plane in the air is left in the same way when
    /// the Use key is held for <see cref="BailHold"/> seconds (a tap still lands it). What nobody rides then falls (<see cref="FallGravity"/>, <see cref="FallTerminal"/>) and is parked where it comes down.</item>
    /// <item>The height is <see cref="HeightPerSpeed"/> metres for every m/s of speed, from <see cref="MinHeight"/> to <see cref="MaxHeight"/>: 2.5 m at the 23 m/s (83 km/h) that the first bike reaches, 3.6 m at the
    /// 33 m/s of the fastest, never more than 4 m, not even with the turbo.</item>
    /// <item>The rider keeps the speed of the bike up to <see cref="MaxCarry"/>: the leap is a long arc and not a shot.</item>
    /// </list></summary>
    public static class BikeJump
    {
        /// <summary>Slowest speed (m/s) at which Use leaps instead of stepping off.</summary>
        public const float MinSpeed = 4f;
        /// <summary>Height (m above the take-off point) for every m/s of speed: 2.5 m at 23 m/s, the speed of the first bike.</summary>
        public const float HeightPerSpeed = 2.5f / 23f;
        /// <summary>The lowest and the highest leap, in metres above the take-off point.</summary>
        public const float MinHeight = 1f, MaxHeight = 4f;
        /// <summary>The most horizontal speed (m/s, 108 km/h) the rider keeps from the bike.</summary>
        public const float MaxCarry = 30f;
        /// <summary>The seconds, from the take-off, in which the flying rider catches a wall that is in reach by holding forward (the parkour of PlayerController.Parkour.cs).</summary>
        public const float WallCatchWindow = 1.4f;
        /// <summary>The seconds after a leap in which the first landing is a roll that keeps the speed (PlayerController.Landing.cs).</summary>
        public const float RollWindow = 4f;

        /// <summary>How high the rider goes (metres above the take-off point) when leaving a bike that runs at <paramref name="speed"/> m/s.</summary>
        public static float Height(float speed) => Math.Min(MaxHeight, Math.Max(MinHeight, HeightPerSpeed * Math.Abs(speed)));

        /// <summary>The upward speed that reaches <see cref="Height"/> under <paramref name="gravity"/>.</summary>
        public static float TakeoffVelocity(float speed, float gravity) => (float)Math.Sqrt(2f * gravity * Height(speed));

        /// <summary>The horizontal speed the rider keeps: all of the bike's, up to <see cref="MaxCarry"/>.</summary>
        public static float CarriedSpeed(float speed) => Math.Min(Math.Abs(speed), MaxCarry);

        /// <summary>Whether Use at this speed (m/s, along the heading) is a leap: on the wheels from <see cref="MinSpeed"/> up (slower it is the ordinary step off), and always in the air (the rider leaves a
        /// bike that is flying, and until now was refused: "touch the ground to jump off the bike").</summary>
        public static bool Leaps(float speed, bool grounded) => !grounded || Math.Abs(speed) >= MinSpeed;

        /// <summary>The push (m/s) of a leap made in the air: there is no ground to push off, only the bike, which falls with the rider, so the body keeps the way the bike had (up or down) and adds this.</summary>
        public const float AirPush = 4.5f;

        /// <summary>The upward speed (m/s, negative: down) of a rider who leaves a bike or a plane in the air that is climbing at <paramref name="climb"/> m/s (negative: falling).</summary>
        public static float AirLaunch(float climb) => climb + AirPush;

        /// <summary>The seconds the Use key must be held, in a plane that is in the air, to leave it: a tap is the landing that it always was (a hold that is let go sooner lands, and on the pad Use itself needs
        /// a quarter of a second held, so the leap is a second of hold in all).</summary>
        public const float BailHold = 0.6f;

        /// <summary>The fall of a bike or a plane that nobody rides any more (m/s squared and m/s: the gravity of the body, and a cap under the terminal speed of the free fall of the bike's own ride, 30).</summary>
        public const float FallGravity = 17.5f, FallTerminal = 40f;

        /// <summary>A bike or a plane that lands (m/s of downward speed) at this speed or more leaves its horizontal speed in the ground: it stops where it comes down; a softer landing rolls on (<see cref="CoastDeceleration"/>).</summary>
        public const float FallStops = 20f;

        /// <summary>The downward speed (m/s) from which the landing of the fallen bike is a thud (0 at <see cref="FallThud"/>, 1 at <see cref="FallStops"/>).</summary>
        public const float FallThud = 6f;

        /// <summary>The loudness 0..1 of the thud of a bike that lands falling at <paramref name="fall"/> m/s.</summary>
        public static float LandingThud(float fall) => Math.Min(1f, Math.Max(0f, (fall - FallThud) / (FallStops - FallThud)));

        /// <summary>How hard a bike with nobody on it slows down (m/s squared): the engine brakes, the front wheel is free and the bike drags a handlebar in the sand, so it is more than a ridden bike coasting.</summary>
        public static float CoastDeceleration(float speed) => 6f + 0.20f * Math.Abs(speed);

        /// <summary>How long a riderless bike rolls at most (seconds): from the full speed of the fastest bike it stops well before this.</summary>
        public const float CoastMaxTime = 4.5f;
    }
}
