using System;
using System.Collections.Generic;
using PryingEyes.Proc;

namespace PryingEyes.Deserto
{
    /// <summary>The pitched roofs of a theatre: the hall (hipped at the stage, a gable over the foyer), the stage house (a gable with its ridge across), the boxes and the bar (leaning on the taller room).</summary>
    public enum TheatreRoofKind { Flat, HipGable, Gable, LeanTo }

    public struct TheatreRoof
    {
        public TheatreRoofKind kind;
        public Side side;           // HipGable: the end with the gable; Gable: an end of the axis the ridge runs across; LeanTo: the high side
        public float rise;          // m above the flat roof it covers
    }

    /// <summary>One stroke of a letter of the sign, in units of the letter's height; thin ones are serifs.</summary>
    public struct Stroke
    {
        public float x0, y0, x1, y1;
        public bool thin;
        public Stroke(float x0, float y0, float x1, float y1, bool thin = false) { this.x0 = x0; this.y0 = y0; this.x1 = x1; this.y1 = y1; this.thin = thin; }
    }

    /// <summary>The composition of the front of the house along its wall: x in metres from the start of the wall's segment.</summary>
    public sealed class TheatreFront
    {
        public float len;
        public float c, hw, top;            // the central opening
        public bool opening, door;          // false: nothing is there and a walled doorway stands for it
        public readonly List<float> columns = new List<float>();
        public float pediment;              // half width, 0: none
        public float letters;               // height of the letters of the sign, 0: no room
        public readonly List<(float x, float w)> posters = new List<(float, float)>();
        public readonly List<float> oculi = new List<float>();
    }

    /// <summary>What the outside of a desert theatre is, decided from its plan without the engine (Scripts/Proc/FloorBuilder.Theatre.cs draws it, tools/desertlab checks it): which wall is its front,
    /// where the columns, the pediment, the sign, the posters and the round windows stand clear of the real openings, how the tall walls of the hall and the stage house are divided into bays, which
    /// roofs are pitched and how high they are at every point, the letters of the sign and the playbills.</summary>
    public static class TheatreDress
    {
        public const float Inset = 0.15f;               // m: half a wall (FloorBuilder.TH): the pitched roofs start at the inner face of the parapet
        public const float Rustic = 1.15f;              // the rusticated foot of the tall walls
        public const float ColumnRadius = 0.19f, ColumnHalf = 0.26f, ColumnTop = 4.35f, EntablatureTop = 5.35f, PedimentRise = 1.6f;
        public const float TallestDoor = ColumnTop - 0.35f;     // a taller opening onto the sand (the great arch left where a theatre split in two) would cross the entablature
        public const float CornerPilaster = 0.55f;      // from either end of the front nothing but the corner pilaster stands
        public const float OculusY = 3.65f, OculusRadius = 0.32f;
        public const string Sign = "TEATRO";
        public const float LetterGap = 0.26f;

        public static bool Is(Plan p) => p != null && p.theme == Theme.Teatro && !p.catacombe && Find(p, RoomKind.Platea) != null;

        public static Room Find(Plan p, RoomKind kind)
        {
            foreach (var r in p.rooms) if (r.kind == kind && !r.church) return r;
            return null;
        }

        /// <summary>The side of 'from' that looks towards 'to': the longer of the two distances between their centres decides.</summary>
        public static Side Towards(Room from, Room to)
        {
            float dx = to.CenterX - from.CenterX, dz = to.CenterZ - from.CenterZ;
            if (Math.Abs(dx) >= Math.Abs(dz)) return dx >= 0f ? Side.E : Side.W;
            return dz >= 0f ? Side.N : Side.S;
        }

        /// <summary>The side of 'r' along which most of the wall has 'other' behind it, or false.</summary>
        public static bool SideOnto(Plan p, Room r, Room other, out Side side)
        {
            side = Side.S;
            float best = 0f;
            foreach (Side s in new[] { Side.S, Side.N, Side.W, Side.E })
            {
                Plan.Span(r, s, out int lo, out int hi);
                int covered = 0;
                foreach (var g in p.Segments(r, s)) if (g.other == other.id) covered += g.a1 - g.a0;
                float f = covered / (float)Math.Max(1, hi - lo);
                if (f > best) { best = f; side = s; }
            }
            return best >= 0.6f;
        }

        /// <summary>The front of the house: the foyer and its side away from the hall.</summary>
        public static bool Front(Plan p, out Room foyer, out Side side)
        {
            side = Side.S;
            foyer = Find(p, RoomKind.Foyer);
            var hall = Find(p, RoomKind.Platea);
            if (foyer == null || hall == null) return false;
            side = Plan.Opposite(SideOnto(p, foyer, hall, out var onto) ? onto : Towards(foyer, hall));
            return true;
        }

        /// <summary>The longest stretch of the front wall that gives on the sand, or null.</summary>
        public static Seg FrontStretch(Plan p, Room foyer, Side side)
        {
            Seg best = null;
            foreach (var g in p.Segments(foyer, side)) if (g.other < 0 && (best == null || g.a1 - g.a0 > best.a1 - best.a0)) best = g;
            return best;
        }

        /// <summary>The openings of a stretch of outside wall, in metres from its start: centre, half width, sill and head.</summary>
        public static List<(float c, float hw, float sill, float top)> Openings(Plan p, Room r, Side s, Seg g)
        {
            var list = new List<(float, float, float, float)>();
            float len = (g.a1 - g.a0) * 0.1f;
            foreach (var o in p.OpeningsOn(r, s))
            {
                if (o.b >= 0 || o.oneSided) continue;
                float c = (o.center - g.a0) * 0.1f, hw = o.width * 0.05f;
                if (c - hw < -0.001f || c + hw > len + 0.001f) continue;
                list.Add((c, hw, o.sill, o.top));
            }
            list.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            return list;
        }

        /// <summary>The composition of a stretch of outside wall of the theatre, if it has one: the front of the house, and every stretch of the foyer or of the hall with a door onto the sand (most
        /// theatres are entered from a side of the hall), around that door. A stretch with a great arch onto the sand has none: it is a breach, and a portico across it would hang in the air.</summary>
        public static TheatreFront Composition(Plan p, Room r, Side s, Seg g)
        {
            if (!Is(p) || g.other >= 0 || (r.kind != RoomKind.Foyer && r.kind != RoomKind.Platea) || g.a1 - g.a0 < 30) return null;
            var open = Openings(p, r, s, g);
            foreach (var o in open) if (o.sill < 0.01f && o.top > TallestDoor) return null;
            float len = (g.a1 - g.a0) * 0.1f;
            int door = -1;
            for (int i = 0; i < open.Count; i++) if (open[i].sill < 0.01f && (door < 0 || open[i].hw > open[door].hw)) door = i;
            bool front = Front(p, out var foyer, out var side) && r == foyer && s == side && FrontStretch(p, foyer, side).a0 == g.a0;
            if (front) return Layout(len, open);
            return door < 0 ? null : Layout(len, open, door);
        }

        /// <summary>Lays out a front over a wall of 'len' metres with these openings: the central opening ('central', or the one nearest the middle, or a walled doorway if the middle is bare), two
        /// columns on each side of it where they fit, the pediment over them, the sign, round windows over the side openings and playbills in what is left of the wall.</summary>
        public static TheatreFront Layout(float len, IReadOnlyList<(float c, float hw, float sill, float top)> openings, int central = -1)
        {
            var f = new TheatreFront { len = len, c = len * 0.5f, hw = 1.0f, top = 2.45f };
            int near = central;
            if (near < 0)
                for (int i = 0; i < openings.Count; i++)
                    if (near < 0 || Math.Abs(openings[i].c - len * 0.5f) < Math.Abs(openings[near].c - len * 0.5f)) near = i;
            if (near >= 0)
            {
                var o = openings[near];
                if (central >= 0 || Math.Abs(o.c - len * 0.5f) < 1.2f || Math.Abs(o.c - len * 0.5f) < f.hw + 0.35f + o.hw)
                { f.c = o.c; f.hw = o.hw; f.top = o.top; f.opening = true; f.door = o.sill < 0.01f; }
            }
            bool Clear(float a, float b)
            {
                for (int i = 0; i < openings.Count; i++)
                {
                    var o = openings[i];
                    if (f.opening && i == near) continue;
                    if (b > o.c - o.hw - 0.12f && a < o.c + o.hw + 0.12f) return false;
                }
                return true;
            }
            float inner = f.hw + 0.55f, widest = 0f;
            foreach (int sign in new[] { -1, 1 })
                foreach (float off in new[] { inner, inner + 1.0f })
                {
                    float x = f.c + sign * off;
                    if (x - ColumnHalf < CornerPilaster || x + ColumnHalf > len - CornerPilaster || !Clear(x - ColumnHalf, x + ColumnHalf)) continue;
                    f.columns.Add(x);
                    widest = Math.Max(widest, off);
                }
            float room = Math.Min(f.c, len - f.c) + 0.1f;
            float half = Math.Max(1.6f, Math.Max(widest, inner) + 0.42f);
            f.pediment = room >= 1.2f ? Math.Min(half, room) : 0f;
            if (f.pediment > 0f)
            {
                float available = Math.Min(2f * f.pediment + 0.5f, 2f * Math.Min(f.c, len - f.c) - 0.3f);
                float h = Math.Min(0.46f, available / WordWidth(Sign));
                f.letters = h >= 0.24f ? h : 0f;
            }
            for (int i = 0; i < openings.Count; i++)
            {
                var o = openings[i];
                if (i == near && f.opening || o.sill < 0.01f || o.top + 0.55f > OculusY - OculusRadius) continue;
                bool free = true;
                foreach (var x in f.columns) if (Math.Abs(x - o.c) < ColumnHalf + OculusRadius + 0.1f) free = false;
                if (free && o.c - OculusRadius > 0.2f && o.c + OculusRadius < len - 0.2f) f.oculi.Add(o.c);
            }
            // the playbills in the free stretches between the corners, the openings, the columns and the central doorway
            var taken = new List<(float a, float b)> { (-9f, CornerPilaster), (len - CornerPilaster, len + 9f), (f.c - f.hw - 0.3f, f.c + f.hw + 0.3f) };
            foreach (var o in openings) taken.Add((o.c - o.hw - 0.16f, o.c + o.hw + 0.16f));
            foreach (var x in f.columns) taken.Add((x - ColumnHalf, x + ColumnHalf));
            taken.Sort((a, b) => a.a.CompareTo(b.a));
            float at = -9f;
            foreach (var t in taken)
            {
                float gap = t.a - at;
                if (gap >= 0.46f && gap < 5f && f.posters.Count < 4) f.posters.Add(((at + t.a) * 0.5f, Math.Min(0.8f, gap - 0.06f)));
                at = Math.Max(at, t.b);
            }
            return f;
        }

        /// <summary>The bays of a tall wall of 'len' metres: pilasters between them (the corners have their own) and the centres of the bays wide and free enough for a tall window.</summary>
        public static void Bays(float len, IReadOnlyList<(float a, float b)> taken, List<float> pilasters, List<float> windows)
        {
            pilasters.Clear(); windows.Clear();
            int n = Math.Max(1, (int)Math.Round(len / 3.9f));
            bool Clear(float a, float b)
            {
                foreach (var t in taken) if (b > t.a && a < t.b) return false;
                return true;
            }
            for (int i = 1; i < n; i++)
            {
                float x = len * i / n;
                if (Clear(x - 0.3f, x + 0.3f)) pilasters.Add(x);
            }
            float bay = len / n;
            if (bay < 2.3f) return;
            for (int i = 0; i < n; i++)
            {
                float x = bay * (i + 0.5f);
                if (Clear(x - 0.85f, x + 0.85f)) windows.Add(x);
            }
        }

        // ------------------------------------------------------------------ the roofs
        static float Across(Room r, Side axis) => (Plan.AlongX(axis) ? r.D : r.W) * 0.1f;     // the size along the axis through 'axis' (a side looks along the axis perpendicular to it)

        /// <summary>The size of the room measured along the axis that comes out of the side 's' (S, N: along z; W, E: along x).</summary>
        public static float Depth(Room r, Side s) => (Plan.AlongX(s) ? r.D : r.W) * 0.1f;
        public static float Breadth(Room r, Side s) => (Plan.AlongX(s) ? r.W : r.D) * 0.1f;

        static bool Roofed(Room r) => !(r.ruined || r.noCeil || r.noFloor || r.Open || r.IsLift || r.church || r.ceil == CeilKind.Open);

        public static TheatreRoof Roof(Plan p, Room r)
        {
            var none = new TheatreRoof { kind = TheatreRoofKind.Flat };
            if (!Is(p) || !Roofed(r)) return none;
            var hall = Find(p, RoomKind.Platea);
            switch (r.kind)
            {
                case RoomKind.Platea:
                {
                    var foyer = Find(p, RoomKind.Foyer);
                    var side = foyer == null ? Side.E : SideOnto(p, r, foyer, out var onto) ? onto : Towards(r, foyer);
                    return new TheatreRoof { kind = TheatreRoofKind.HipGable, side = side, rise = Math.Max(1.6f, Math.Min(2.8f, Breadth(r, side) * 0.125f)) };
                }
                case RoomKind.Palcoscenico:
                {
                    var side = Towards(r, hall);
                    return new TheatreRoof { kind = TheatreRoofKind.Gable, side = side, rise = Math.Max(1.4f, Math.Min(2.4f, Depth(r, side) * 0.12f)) };
                }
                case RoomKind.Palco:
                case RoomKind.Ridotto:
                {
                    var tall = Find(p, r.kind == RoomKind.Palco ? RoomKind.Platea : RoomKind.Foyer);
                    if (tall == null || !SideOnto(p, r, tall, out var side)) return none;
                    float rise = Math.Max(0.5f, Math.Min(1.0f, Depth(r, side) * 0.19f));
                    return tall.wallH > r.wallH + rise + 0.4f ? new TheatreRoof { kind = TheatreRoofKind.LeanTo, side = side, rise = rise } : none;
                }
                default: return none;
            }
        }

        /// <summary>The horizontal run of the hipped end of the hall's roof (m).</summary>
        public static float HipRun(Room r, Side gable) => Math.Min(Depth(r, gable) * 0.35f, (Breadth(r, gable) * 0.5f - Inset) * 0.65f);

        /// <summary>How far above the flat roof it covers the roof of 'r' stands at the point (x, z) in plan metres (0 outside it and on a flat roof).</summary>
        public static float Height(Plan p, Room r, float x, float z)
        {
            var roof = Roof(p, r);
            if (roof.kind == TheatreRoofKind.Flat) return 0f;
            float x0 = r.x0 * 0.1f, x1 = r.x1 * 0.1f, z0 = r.z0 * 0.1f, z1 = r.z1 * 0.1f;
            if (x < x0 || x > x1 || z < z0 || z > z1) return 0f;
            // 'along' from the side of the roof (0 there) towards the opposite one, 'across' from the middle line
            bool alongZ = Plan.AlongX(roof.side);
            float depth = alongZ ? z1 - z0 : x1 - x0;
            float along = roof.side == Side.S ? z - z0 : roof.side == Side.N ? z1 - z : roof.side == Side.W ? x - x0 : x1 - x;
            float across = alongZ ? Math.Abs(x - (x0 + x1) * 0.5f) : Math.Abs(z - (z0 + z1) * 0.5f);
            float half = (alongZ ? x1 - x0 : z1 - z0) * 0.5f;
            switch (roof.kind)
            {
                case TheatreRoofKind.HipGable:
                {
                    float side = Math.Max(0f, 1f - across / (half - Inset));
                    float hip = Math.Max(0f, Math.Min(1f, (depth - Inset - along) / HipRun(r, roof.side)));
                    return roof.rise * Math.Min(side, hip);
                }
                case TheatreRoofKind.Gable:
                    return roof.rise * Math.Max(0f, 1f - Math.Abs(along - depth * 0.5f) / (depth * 0.5f - Inset));
                default:
                    return roof.rise * Math.Max(0f, Math.Min(1f, (depth - Inset - along) / (depth - 2f * Inset)));
            }
        }

        /// <summary>The height of the roof over the middle of the room: where a dungeon's mast stands on it.</summary>
        public static float Lift(Plan p, Room r) => Height(p, r, r.CenterX, r.CenterZ);

        // ------------------------------------------------------------------ the colours
        /// <summary>Which wash the house is painted with (0 faded rose, 1 ochre, 2 sea green) for a site's palette.</summary>
        public static int Wash(int palette) => ((palette % 3) + 3) % 3;

        // ------------------------------------------------------------------ the sign
        static readonly Dictionary<char, (float w, Stroke[] strokes)> letters = new Dictionary<char, (float, Stroke[])>
        {
            ['T'] = (0.80f, new[] { new Stroke(0f, 0.93f, 0.80f, 0.93f), new Stroke(0.40f, 0f, 0.40f, 0.93f), new Stroke(0.04f, 0.93f, 0.04f, 0.76f, true), new Stroke(0.76f, 0.93f, 0.76f, 0.76f, true),
                new Stroke(0.24f, 0.04f, 0.56f, 0.04f, true) }),
            ['E'] = (0.66f, new[] { new Stroke(0.13f, 0f, 0.13f, 1f), new Stroke(0f, 0.93f, 0.66f, 0.93f), new Stroke(0.13f, 0.52f, 0.50f, 0.52f), new Stroke(0f, 0.07f, 0.66f, 0.07f),
                new Stroke(0.62f, 0.93f, 0.62f, 0.76f, true), new Stroke(0.62f, 0.07f, 0.62f, 0.26f, true) }),
            ['A'] = (0.92f, new[] { new Stroke(0.12f, 0.04f, 0.46f, 0.97f, true), new Stroke(0.46f, 0.97f, 0.80f, 0.04f), new Stroke(0.26f, 0.34f, 0.66f, 0.34f, true), new Stroke(0f, 0.04f, 0.24f, 0.04f, true),
                new Stroke(0.66f, 0.04f, 0.92f, 0.04f, true) }),
            ['R'] = (0.78f, new[] { new Stroke(0.13f, 0f, 0.13f, 1f), new Stroke(0f, 0.93f, 0.52f, 0.93f), new Stroke(0.50f, 0.93f, 0.66f, 0.80f), new Stroke(0.66f, 0.80f, 0.66f, 0.64f),
                new Stroke(0.66f, 0.64f, 0.50f, 0.50f), new Stroke(0.13f, 0.50f, 0.52f, 0.50f, true), new Stroke(0.36f, 0.50f, 0.70f, 0.04f), new Stroke(0f, 0.04f, 0.27f, 0.04f, true),
                new Stroke(0.60f, 0.04f, 0.78f, 0.04f, true) }),
            ['O'] = (0.86f, new[] { new Stroke(0.28f, 0.04f, 0.58f, 0.04f, true), new Stroke(0.58f, 0.04f, 0.80f, 0.24f), new Stroke(0.80f, 0.24f, 0.80f, 0.76f), new Stroke(0.80f, 0.76f, 0.58f, 0.96f),
                new Stroke(0.58f, 0.96f, 0.28f, 0.96f, true), new Stroke(0.28f, 0.96f, 0.06f, 0.76f), new Stroke(0.06f, 0.76f, 0.06f, 0.24f), new Stroke(0.06f, 0.24f, 0.28f, 0.04f) }),
        };

        public static bool Letter(char c, out float width, out Stroke[] strokes)
        {
            bool found = letters.TryGetValue(c, out var l);
            width = found ? l.w : 0f; strokes = found ? l.strokes : null;
            return found;
        }

        /// <summary>The width of a word in letter heights.</summary>
        public static float WordWidth(string word)
        {
            float w = 0f;
            foreach (var c in word) if (Letter(c, out float one, out _)) w += one + LetterGap;
            return Math.Max(0f, w - LetterGap);
        }

        // ------------------------------------------------------------------ the playbills
        public const int PosterW = 96, PosterH = 144, Posters = 3;
        public const byte Paper = 0, Ink = 1, Red = 2, Gilt = 3, Shade = 4;

        static readonly Dictionary<char, string> glyphs = new Dictionary<char, string>
        {
            ['A'] = "01110100011000111111100011000110001", ['C'] = "01110100011000010000100001000101110", ['E'] = "11111100001000011110100001000011111",
            ['G'] = "01110100011000010111100011000101111", ['H'] = "10001100011000111111100011000110001", ['I'] = "11111001000010000100001000010011111",
            ['L'] = "10000100001000010000100001000011111", ['N'] = "10001110011010110011100011000110001", ['O'] = "01110100011000110001100011000101110",
            ['R'] = "11110100011000111110101001001010001", ['S'] = "01111100001000001110000010000111110", ['T'] = "11111001000010000100001000010000100",
            ['V'] = "10001100011000110001100010101000100", ['\''] = "00100001000010000000000000000000000",
        };

        /// <summary>The lines of a playbill: the title in its banner and what is under the picture, with the scale of their letters.</summary>
        public static void PosterText(int kind, out string title, out string line, out int lineScale)
        {
            switch (((kind % Posters) + Posters) % Posters)
            {
                case 0: title = "TEATRO"; line = "L'OCCHIO"; lineScale = 1; break;
                case 1: title = "STASERA"; line = Edition.T("LA VEGLIA"); lineScale = 1; break;
                default: title = "GRAN"; line = Edition.T("VEGLIA"); lineScale = 2; break;
            }
        }

        public static bool HasGlyph(char c) => c == ' ' || glyphs.ContainsKey(c);

        /// <summary>The width in pixels of a line of playbill lettering at a scale.</summary>
        public static int TextWidth(string s, int scale) => s.Length * 6 * scale - scale;

        static void Fill(byte[] map, int x0, int y0, int x1, int y1, byte colour)
        {
            for (int y = Math.Max(0, y0); y < Math.Min(PosterH, y1); y++)
                for (int x = Math.Max(0, x0); x < Math.Min(PosterW, x1); x++) map[y * PosterW + x] = colour;
        }

        static void Text(byte[] map, string s, int top, int scale, byte colour)
        {
            int x = (PosterW - TextWidth(s, scale)) / 2;
            foreach (var c in s)
            {
                if (glyphs.TryGetValue(c, out var bits))
                    for (int j = 0; j < 7; j++)
                        for (int i = 0; i < 5; i++)
                            if (bits[j * 5 + i] == '1') Fill(map, x + i * scale, top + j * scale, x + (i + 1) * scale, top + (j + 1) * scale, colour);
                x += 6 * scale;
            }
        }

        static void Disc(byte[] map, float cx, float cy, float rx, float ry, byte colour)
        {
            for (int y = (int)(cy - ry) - 1; y <= cy + ry + 1; y++)
                for (int x = (int)(cx - rx) - 1; x <= cx + rx + 1; x++)
                {
                    float u = (x + 0.5f - cx) / rx, v = (y + 0.5f - cy) / ry;
                    if (u * u + v * v <= 1f && x >= 0 && y >= 0 && x < PosterW && y < PosterH) map[y * PosterW + x] = colour;
                }
        }

        /// <summary>A playbill as a map of colours, rows from the top: a banner with a title, the house's eye or a mask, and the lines under it.</summary>
        public static byte[] Poster(int kind)
        {
            var map = new byte[PosterW * PosterH];
            Fill(map, 3, 3, PosterW - 3, 5, Ink); Fill(map, 3, PosterH - 5, PosterW - 3, PosterH - 3, Ink);
            Fill(map, 3, 3, 5, PosterH - 3, Ink); Fill(map, PosterW - 5, 3, PosterW - 3, PosterH - 3, Ink);
            Fill(map, 6, 10, PosterW - 6, 34, Red);
            kind = ((kind % Posters) + Posters) % Posters;
            PosterText(kind, out string title, out string line, out int lineScale);
            Text(map, title, 15, 2, Paper);
            if (kind == 1)
            {
                // a mask: the face, two eyes and a mouth
                Disc(map, 48f, 72f, 22f, 27f, Ink); Disc(map, 48f, 72f, 19f, 24f, Shade);
                Disc(map, 40f, 65f, 5f, 3.5f, Ink); Disc(map, 56f, 65f, 5f, 3.5f, Ink); Disc(map, 48f, 85f, 8f, 4f, Ink); Disc(map, 48f, 82f, 8f, 3f, Shade);
            }
            else
            {
                // the house's eye: rays, the almond, the iris and the pupil
                for (int a = 0; a < 12; a++)
                {
                    float t = a * (float)Math.PI / 6f;
                    for (float s = 24f; s < 36f; s += 0.5f) Disc(map, 48f + (float)Math.Cos(t) * s, 72f + (float)Math.Sin(t) * s, 1.2f, 1.2f, kind == 0 ? Gilt : Red);
                }
                Disc(map, 48f, 72f, 25f, 14f, Ink); Disc(map, 48f, 72f, 22f, 11f, Paper);
                Disc(map, 48f, 72f, 9f, 9f, kind == 0 ? Red : Gilt); Disc(map, 48f, 72f, 4f, 4f, Ink);
            }
            Text(map, line, 112, lineScale, Ink);
            for (int i = 0; i < 3; i++) Fill(map, 18 + i * 3, 128 + i * 4, PosterW - 18 - i * 3, 129 + i * 4, Shade);
            return map;
        }
    }
}
