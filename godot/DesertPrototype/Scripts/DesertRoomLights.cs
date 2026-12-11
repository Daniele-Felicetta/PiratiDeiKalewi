#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Proc;
using Theme = PryingEyes.Proc.Theme;

namespace DesertPrototype
{
    /// <summary>The lights Unity gives every closed room (RoomKits.WindowLights and Fill): the glow that comes in at
    /// each window, and a shadowless lamp standing in for what bounces off the walls, so that a room reads with its
    /// lamps out. The candles and lamps of the furniture are <see cref="DesertRoomKits"/>'; a room it has no recipe
    /// for gets a stronger fill to make up for them.</summary>
    internal static class DesertRoomLights
    {
        // how much of a stained window's light gets through its leads and arch (the mean of Unity's cookie)
        private const float StainedGlass = 0.66f;

        /// <summary>The group of the lamps that cast a shadow, and whether the picture is the lighter one.</summary>
        internal const string ShadowedLamps = "shadowed_lamps";
        internal static bool LightPicture;
        // the share taken on by the fill: of Unity's bounce in a room with lamps, of the lamps too in one without
        private const float FillWithLamps = 1.2f, FillForLamps = 2.5f;

        public static void Add(Node3D parent, Plan plan, Room room, float floorY, List<Node3D> into, bool lamps)
        {
            if (room.Open || room.IsLift) return;
            bool stained = Windows(parent, plan, room, floorY, into);
            Fill(parent, plan, room, floorY, stained, lamps ? FillWithLamps : FillForLamps, into);
        }

        /// <summary>The window lights alone, for a building lit by its own lamps. True when the room has a church
        /// window.</summary>
        public static bool Windows(Node3D parent, Plan plan, Room room, float floorY, List<Node3D>? into = null)
        {
            bool stained = false;
            foreach (var o in plan.openings)
            {
                if (o.a != room.id || o.b >= 0 || o.style == OpenStyle.Feritoia) continue;
                float line = o.line * 0.1f, along = o.center * 0.1f;
                var inward = o.alongX
                    ? new Vector3(0f, 0f, MathF.Sign(room.CenterZ - line))
                    : new Vector3(MathF.Sign(room.CenterX - line), 0f, 0f);
                float y = Mathf.Lerp(o.sill, o.top, 0.72f);
                var origin = (o.alongX ? new Vector3(along, floorY + y, line) : new Vector3(line, floorY + y, along))
                    + inward * (Facades.FloorBuilder.TH + 0.25f);

                bool church = o.style == OpenStyle.Lancetta;
                var colour = church ? new Color(0.73f, 0.82f, 1f).Lerp(Glass(o.variant), 0.22f)
                    : plan.theme == Theme.Sanatorio ? new Color(0.62f, 0.84f, 0.80f)
                    : plan.theme == Theme.Guardaroba ? new Color(0.80f, 0.46f, 0.60f)
                    : new Color(0.62f, 0.74f, 1f);
                float energy = church ? (o.oneSided ? 26f : 38f) : 14f;
                float range = church ? 17f : 12f;
                var direction = inward + Vector3.Down * (o.oneSided ? 1.5f : 0.7f);
                // the windows of the great halls start much higher: stronger, longer and steeper
                if (church && plan.grid && y > 6f)
                {
                    energy *= Mathf.Clamp(Mathf.Pow(y / 3.9f, 1.6f), 1f, 6f);
                    range += y * 0.9f;
                    direction = inward + Vector3.Down * (o.oneSided ? 1.3f : 1.0f);
                }
                if (church && room.kind == RoomKind.Nartece)
                {
                    colour = new Color(0.74f, 0.84f, 1f);
                    energy = 18f;
                }

                var lamp = new SpotLight3D
                {
                    Name = "Window",
                    Position = origin,
                    Basis = Basis.LookingAt(direction.Normalized(), Vector3.Up),
                    LightColor = colour,
                    LightEnergy = church ? energy * StainedGlass : energy,
                    SpotRange = range,
                    SpotAngle = church ? 43f : 45f,          // half of Unity's cone
                    SpotAngleAttenuation = 1.5f,
                    SpotAttenuation = 2f,
                    ShadowEnabled = church && !LightPicture
                }.Pooled();
                parent.AddChild(lamp, true);
                if (church) lamp.AddToGroup(ShadowedLamps);
                into?.Add(lamp);
                stained |= church;
            }
            return stained;
        }

        private static Color Glass(int variant) => (variant & 3) switch
        {
            0 => new Color(1f, 0.38f, 0.30f),
            1 => new Color(0.35f, 0.55f, 1f),
            2 => new Color(0.45f, 0.95f, 0.55f),
            _ => new Color(1f, 0.78f, 0.35f)
        };

        /// <summary>Cool in the church wings, tinted by theme elsewhere; above the ceiling of a low room, so that it
        /// leaves no hot spot on it.</summary>
        private static void Fill(Node3D parent, Plan plan, Room room, float floorY, bool stained, float share, List<Node3D> into)
        {
            float w = room.W * 0.1f, d = room.D * 0.1f, size = Math.Max(w, d);
            var colour = room.church ? new Color(0.65f, 0.74f, 0.83f) : new Color(0.95f, 0.78f, 0.6f);
            float power = room.church ? (stained ? 3.65f : 5.6f) : 2.6f;
            if (!room.church && plan.theme == Theme.Teatro)
            {
                colour = new Color(0.95f, 0.64f, 0.50f);
                power = room.wallH > 5.2f ? 11f : room.kind == RoomKind.Palco ? 9f : 4.6f;
            }
            else if (!room.church && plan.theme == Theme.Sanatorio)
            {
                colour = new Color(0.72f, 0.88f, 0.82f);
                power = 2.7f;
            }
            else if (plan.theme == Theme.Guardaroba)
            {
                colour = new Color(0.95f, 0.62f, 0.52f);
                power = 3.0f;
                if (room.kind == RoomKind.Forgia) { colour = new Color(1f, 0.52f, 0.26f); power = 4.2f; }
                else if (room.kind == RoomKind.Sepolcreto) { colour = new Color(0.82f, 0.46f, 0.60f); power = 2.3f; }
            }

            float y = room.wallH < 5.2f ? room.wallH + 1.2f : 5.0f;
            float energy = share * power * (y / 3.6f) * (y / 3.6f);
            float range = Math.Min(size * 0.55f + y + 1.5f, 22f);
            int count = size > 14f ? Mathf.RoundToInt(size / 12f) : 1;
            var axis = w >= d ? Vector3.Right : Vector3.Back;
            for (int i = 0; i < count; i++)
            {
                float t = ((i + 0.5f) / count - 0.5f) * size;
                var lamp = new OmniLight3D
                {
                    Name = "Fill",
                    Position = new Vector3(room.CenterX, floorY + y, room.CenterZ) + axis * t,
                    LightColor = colour,
                    LightEnergy = energy,
                    OmniRange = range,
                    OmniAttenuation = 2f
                }.Pooled();
                parent.AddChild(lamp, true);
                into.Add(lamp);
            }
        }
    }
}
