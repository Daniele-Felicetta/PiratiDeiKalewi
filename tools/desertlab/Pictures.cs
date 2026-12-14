using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using PryingEyes;
using PryingEyes.Deserto;
using PryingEyes.Proc;

// The minimap's painting, checked, and the pictures and probes asked for on the command line.
static partial class Program
{
    // ------------------------------------------------------------------ a picture of the ground
    /// <summary>--map out.ppm x z size pixels [seed]: a hill-shaded picture of the ground (the sun low in the north-west) with the sites as dots, to look at the landforms without Unity.
    /// The colour is the region's sand, rock where the ground is steep; red dots are the sites.</summary>
    static int Map(string[] a, int i)
    {
        string path = a[i + 1];
        float x0 = float.Parse(a[i + 2], System.Globalization.CultureInfo.InvariantCulture), z0 = float.Parse(a[i + 3], System.Globalization.CultureInfo.InvariantCulture);
        float size = float.Parse(a[i + 4], System.Globalization.CultureInfo.InvariantCulture); int px = int.Parse(a[i + 5]);
        DesertWorld.Reset(a.Length > i + 6 ? int.Parse(a[i + 6]) : 1000);
        bool heights = a.Length > i + 7 && a[i + 7] == "h";
        float step = size / px;
        var h = new float[px + 2, px + 2];
        for (int r = 0; r < px + 2; r++)
            for (int c = 0; c < px + 2; c++) h[c, r] = DesertWorld.Height(x0 + (c - 1) * step, z0 + (r - 1) * step);
        var bytes = new byte[px * px * 3];
        float[] lightDir = { -0.6f, 0.45f, 0.66f };
        for (int r = 0; r < px; r++)
            for (int c = 0; c < px; c++)
            {
                float dx = (h[c + 2, r + 1] - h[c, r + 1]) / (2f * step), dz = (h[c + 1, r + 2] - h[c + 1, r]) / (2f * step);
                float nx = -dx, ny = 1f, nz = -dz, len = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                nx /= len; ny /= len; nz /= len;
                float shade = Math.Max(0f, nx * lightDir[0] + ny * lightDir[1] + nz * lightDir[2]);
                float slope = (float)Math.Sqrt(dx * dx + dz * dz);
                DesertWorld.TintAt(x0 + c * step, z0 + r * step, out float tr, out float tg, out float tb, out float des);
                float rock = Math.Min(1f, Math.Max(0f, (slope - 0.6f) / 0.5f));
                float cr = 0.80f * tr, cg = 0.64f * tg, cb = 0.42f * tb;
                cr = cr * (1f - rock) + 0.45f * rock; cg = cg * (1f - rock) + 0.33f * rock; cb = cb * (1f - rock) + 0.24f * rock;
                float lum = 0.3f * cr + 0.59f * cg + 0.11f * cb;
                cr += (lum - cr) * des; cg += (lum - cg) * des; cb += (lum - cb) * des;
                float k = 0.28f + 0.95f * shade;
                int o = (r * px + c) * 3;
                bytes[o] = (byte)Math.Min(255, cr * k * 255f); bytes[o + 1] = (byte)Math.Min(255, cg * k * 255f); bytes[o + 2] = (byte)Math.Min(255, cb * k * 255f);
                if (heights)
                {
                    // elevation: a colour ramp every 40 m of height above the flat sand, with a contour line every 4 m, over the shading
                    float e = h[c + 1, r + 1] - DesertWorld.GroundY;
                    float t = Math.Min(1f, e / 40f);
                    float rr = t < 0.5f ? 0.15f + 1.2f * t : 0.75f + 0.5f * (t - 0.5f), gg = t < 0.5f ? 0.35f + 1.0f * t : 0.85f - 1.4f * (t - 0.5f), bb = t < 0.5f ? 0.60f - 1.1f * t : 0.05f + 0.3f * (t - 0.5f);
                    float cont = Math.Abs(e / 4f - (float)Math.Round(e / 4f)) < 0.5f * step / 4f * Math.Max(0.5f, slope * 2f) ? 0.55f : 1f;
                    float sh = 0.55f + 0.6f * shade;
                    bytes[o] = (byte)Math.Min(255, rr * sh * cont * 255f); bytes[o + 1] = (byte)Math.Min(255, gg * sh * cont * 255f); bytes[o + 2] = (byte)Math.Min(255, bb * sh * cont * 255f);
                }
            }
        var list = new List<Site>();
        DesertWorld.SitesNear(x0 + size * 0.5f, z0 + size * 0.5f, size * 0.75f, list);
        foreach (var s in list)
        {
            int cx = (int)((s.CentreX - x0) / step), cz = (int)((s.CentreZ - z0) / step);
            for (int dz2 = -1; dz2 <= 1; dz2++)
                for (int dx2 = -1; dx2 <= 1; dx2++)
                {
                    int c = cx + dx2, r = cz + dz2;
                    if (c < 0 || r < 0 || c >= px || r >= px) continue;
                    int o = (r * px + c) * 3; bytes[o] = 230; bytes[o + 1] = 30; bytes[o + 2] = 30;
                }
        }
        using (var f = System.IO.File.Create(path))
        {
            var head = System.Text.Encoding.ASCII.GetBytes("P6\n" + px + " " + px + "\n255\n");
            f.Write(head, 0, head.Length); f.Write(bytes, 0, bytes.Length);
        }
        Console.WriteLine($"{path}: {px}x{px}, {size} m, from ({x0}, {z0}), seed {DesertWorld.Seed}");
        return 0;
    }

    /// <summary>--probe x0 z0 x1 z1 [n] [seed]: the ground and the regions along a line (height, the two regions that meet, how much the first counts, the sand tint), to see what a picture shows.</summary>
    static int Probe(string[] a, int i)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        float x0 = float.Parse(a[i + 1], inv), z0 = float.Parse(a[i + 2], inv), x1 = float.Parse(a[i + 3], inv), z1 = float.Parse(a[i + 4], inv);
        int n = a.Length > i + 5 ? int.Parse(a[i + 5]) : 20;
        DesertWorld.Reset(a.Length > i + 6 ? int.Parse(a[i + 6]) : 1000);
        for (int k = 0; k <= n; k++)
        {
            float t = (float)k / n, x = x0 + (x1 - x0) * t, z = z0 + (z1 - z0) * t;
            DesertWorld.RegionBlend(x, z, out var ra, out var rb, out float wa);
            DesertWorld.TintAt(x, z, out float r, out float g, out float b, out float d);
            Console.WriteLine(string.Format(inv, "({0,7:F1},{1,7:F1}) h {2,6:F2}  {3}/{4} {5:F2}  tint {6:F2} {7:F2} {8:F2} desat {9:F2}", x, z, DesertWorld.Height(x, z), ra, rb, wa, r, g, b, d));
        }
        return 0;
    }

    // ------------------------------------------------------------------ the minimap
    /// <summary>--minimap out.ppm cx cz [size] [seed]: the minimap of the game (DesertMapGen, 2 m a pixel) around a point, north up, to look at the paper without Unity.</summary>
    static int Minimap(string[] a, int i)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string path = a[i + 1];
        float cx = float.Parse(a[i + 2], inv), cz = float.Parse(a[i + 3], inv), size = a.Length > i + 4 ? float.Parse(a[i + 4], inv) : DesertMapGen.WindowSize;
        DesertWorld.Reset(a.Length > i + 5 ? int.Parse(a[i + 5]) : 1000);
        int t0x = DesertMapGen.TileOf(cx - size * 0.5f), t1x = DesertMapGen.TileOf(cx + size * 0.5f - 0.01f);
        int t0z = DesertMapGen.TileOf(cz - size * 0.5f), t1z = DesertMapGen.TileOf(cz + size * 0.5f - 0.01f);
        int T = DesertMapGen.TilePx, W = (t1x - t0x + 1) * T, H = (t1z - t0z + 1) * T;
        var img = new byte[W * H * 3];
        var tile = new byte[T * T * 4];
        var list = new List<Site>();
        var sw = Stopwatch.StartNew();
        int n = 0;
        for (int tz = t0z; tz <= t1z; tz++)
            for (int tx = t0x; tx <= t1x; tx++)
            {
                DesertWorld.SitesNear((tx + 0.5f) * DesertMapGen.TileSize, (tz + 0.5f) * DesertMapGen.TileSize, DesertMapGen.SiteReach, list);
                DesertMapGen.Paint(tx, tz, list, tile);
                n++;
                for (int j = 0; j < T; j++)
                    for (int c = 0; c < T; c++)
                    {
                        int X = (tx - t0x) * T + c, Y = H - 1 - ((tz - t0z) * T + j);
                        int o = (Y * W + X) * 3, s = (j * T + c) * 4;
                        img[o] = tile[s]; img[o + 1] = tile[s + 1]; img[o + 2] = tile[s + 2];
                    }
            }
        using (var f = System.IO.File.Create(path))
        {
            var head = System.Text.Encoding.ASCII.GetBytes("P6\n" + W + " " + H + "\n255\n");
            f.Write(head, 0, head.Length); f.Write(img, 0, img.Length);
        }
        Console.WriteLine($"{path}: {W}x{H} px, {n} tiles in {sw.ElapsedMilliseconds} ms ({(double)sw.ElapsedMilliseconds / n:F1} ms each), centre ({cx}, {cz}), seed {DesertWorld.Seed}");
        return 0;
    }

    static int Dark(byte[] px, int from = 0) { int n = 0; for (int k = from; k < px.Length; k += 4) if (px[k] < 70 && px[k + 1] < 70 && px[k + 2] < 70) n++; return n; }

    /// <summary>The pure painter of the minimap: same tile, same bytes; opaque; the cathedral, its golden stairs, a chapel and a tower show; the cost of a tile.</summary>
    static void MapPaint()
    {
        DesertWorld.Reset(1000);
        int T = DesertMapGen.TilePx;
        var a = new byte[T * T * 4]; var b = new byte[T * T * 4]; var list = new List<Site>();
        void PaintAt(int tx, int tz, byte[] into, bool cathedral = true)
        {
            DesertWorld.SitesNear((tx + 0.5f) * DesertMapGen.TileSize, (tz + 0.5f) * DesertMapGen.TileSize, DesertMapGen.SiteReach, list);
            DesertMapGen.Paint(tx, tz, list, into, cathedral);
        }
        int Stone(byte[] px) { int n = 0; for (int k = 0; k < px.Length; k += 4) if (px[k + 3] == 255 && Math.Abs(px[k] - 214) <= 4 && Math.Abs(px[k + 1] - 207) <= 4 && Math.Abs(px[k + 2] - 189) <= 4) n++; return n; }
        int Golden(byte[] px) { int n = 0; for (int k = 0; k < px.Length; k += 4) if (px[k + 3] == 255 && px[k] > 190 && px[k] > px[k + 1] + 25 && px[k + 1] > px[k + 2] + 40) n++; return n; }
        PaintAt(-3, 4, a); PaintAt(-3, 4, b);
        Check("MAP_TILE_IS_DETERMINISTIC", a.AsSpan().SequenceEqual(b), "the same tile painted twice gives the same bytes");
        bool opaque = true; int tiles = 0; var sw = Stopwatch.StartNew();
        for (int tz = -2; tz <= 2; tz++)
            for (int tx = -2; tx <= 2; tx++)
            {
                PaintAt(tx, tz, a); tiles++;
                for (int k = 3; k < a.Length; k += 4) if (a[k] != 255) opaque = false;
            }
        double ms = (double)sw.ElapsedMilliseconds / tiles;
        Check("MAP_TILES_ARE_OPAQUE", opaque, tiles + " tiles around the cathedral, every pixel alpha 255");
        Check("MAP_TILE_COST", ms < 60.0, $"{ms:F1} ms a tile on one thread (the game paints them on workers, three at a time)");
        // the cathedral: pale stone under a cross, and the stairs in gold
        PaintAt(0, 0, a);
        int stone = Stone(a);
        Check("MAP_CATHEDRAL_IS_STONE", stone >= 150, stone + " pale stone pixels in the tile of the cathedral (a nave, aisles, tower and armoury of about 2000 m2 are 500 pixels)");
        Check("MAP_CATHEDRAL_HAS_ITS_WALLS", Dark(a) >= 100, Dark(a) + " ink pixels in the tile of the cathedral");
        PaintAt(0, -1, a);
        int gold = 0;
        for (int j = 0; j < T; j++)
            for (int c = 0; c < T; c++)
            {
                float wx = (c + 0.5f) * DesertMapGen.Mpp, wz = -DesertMapGen.TileSize + (j + 0.5f) * DesertMapGen.Mpp;
                int o = (j * T + c) * 4;
                if (wx >= HubPlan.StairX0 && wx <= HubPlan.StairX1 && wz >= -6f && wz <= 0f && a[o] > 190 && a[o] > a[o + 1] + 25 && a[o + 1] > a[o + 2] + 40) gold++;
            }
        Check("MAP_STAIRS_ARE_GOLD", gold >= 14, gold + " golden pixels on the stairs of the churchyard (14 m x 6 m: 21 pixels)");
        // a ruined chapel and the tower on the horizon
        var chapel = DesertWorld.Welcome(); var tower = DesertWorld.Landmark();
        PaintAt(DesertMapGen.TileOf(chapel.CentreX), DesertMapGen.TileOf(chapel.CentreZ), a);
        Check("MAP_CHAPEL_SHOWS", Dark(a) >= 25, Dark(a) + " ink pixels where the welcome chapel stands");
        PaintAt(DesertMapGen.TileOf(tower.CentreX), DesertMapGen.TileOf(tower.CentreZ), a);
        Check("MAP_TOWER_SHOWS", Dark(a) >= 40, Dark(a) + " ink pixels where the landmark tower stands");
        // a dungeon is the only red on the paper: an arch with its bars, 11 x 11 pixels (the first one is always near the stairs)
        var dungeon = DesertWorld.FirstDungeon();
        PaintAt(DesertMapGen.TileOf(dungeon.CentreX), DesertMapGen.TileOf(dungeon.CentreZ), a);
        int red = 0;
        for (int k = 0; k < a.Length; k += 4) if (a[k] > 130 && a[k + 1] < 50 && a[k + 2] < 50) red++;
        Check("MAP_DUNGEON_IS_RED", red >= 30, red + " red pixels in the tile of the first dungeon (the whole glyph is 85, and a tile can hold only part of it)");
        PaintAt(DesertMapGen.TileOf(tower.CentreX), DesertMapGen.TileOf(tower.CentreZ), a);
        int towerRed = 0;
        for (int k = 0; k < a.Length; k += 4) if (a[k] > 130 && a[k + 1] < 50 && a[k + 2] < 50) towerRed++;
        Check("MAP_ONLY_DUNGEONS_ARE_RED", towerRed == 0, towerRed + " red pixels where the landmark tower stands (a tower is ink, never red)");
        // the sand away from everything: no ink at all, only paper and contour lines
        PaintAt(40, 40, a);
        Check("MAP_BARE_SAND_HAS_NO_INK", Dark(a) == 0 || list.Count > 0, "far sand: " + Dark(a) + " ink pixels, " + list.Count + " sites near");
        // with the flying island nothing of the cathedral stays on the sand: no stone, no golden stairs, no golden circle around it
        PaintAt(0, 0, a, false); PaintAt(0, -1, b, false);
        int left = Stone(a), goldLeft = Golden(a) + Golden(b);
        Check("MAP_NO_CATHEDRAL_ON_THE_SAND_WITH_THE_ISLAND", left < 10 && goldLeft < 5, $"{left} pale stone pixels and {goldLeft} golden ones where the cathedral stood, with the island");
        IslandCard();
    }

    /// <summary>The card of the flying island: transparent around, the plateau with its rim and golden sanctuary, the cathedral, the jetty through the rim, the knot of the rope and the shadow.</summary>
    static void IslandCard()
    {
        int w = DesertMapGen.CardW, h = DesertMapGen.CardH;
        var a = new byte[w * h * 4]; var b = new byte[w * h * 4];
        DesertMapGen.PaintIsland(a); DesertMapGen.PaintIsland(b);
        Check("MAP_CARD_IS_DETERMINISTIC", a.AsSpan().SequenceEqual(b), w + " x " + h + " pixels, the same twice");
        int At(float x, float z) => ((int)Math.Floor((z - DesertMapGen.CardZ0) / DesertMapGen.Mpp) * w + (int)Math.Floor((x - DesertMapGen.CardX0) / DesertMapGen.Mpp)) * 4;
        string Px(int o) => $"({a[o]},{a[o + 1]},{a[o + 2]},{a[o + 3]})";
        Check("MAP_CARD_IS_CLEAR_AROUND", a[3] == 0 && a[(w - 1) * 4 + 3] == 0 && a[(h - 1) * w * 4 + 3] == 0 && a[w * h * 4 - 1] == 0 && a[At(-35f, 40f) + 3] == 0, "the corners and the west of the island let the paper through");
        int deck = At(-20f, 40f), rim = At(-5f, -33f);
        Check("MAP_CARD_PLATEAU", a[deck + 3] == 255 && a[deck] > 190 && a[deck + 2] > 130 && a[rim + 3] == 255 && a[rim] < 70, "the deck is pale paper " + Px(deck) + " with an inked rim " + Px(rim));
        int stone = 0, gold = 0, edge = 0;
        for (int k = 0; k < a.Length; k += 4)
        {
            if (a[k + 3] != 255) continue;
            if (Math.Abs(a[k] - 214) <= 4 && Math.Abs(a[k + 1] - 207) <= 4 && Math.Abs(a[k + 2] - 189) <= 4) stone++;
            if (Math.Abs(a[k] - 237) <= 4 && Math.Abs(a[k + 1] - 189) <= 4 && Math.Abs(a[k + 2] - 77) <= 4) gold++;
            if (a[k] < 70 && a[k + 1] < 50) edge++;
        }
        Check("MAP_CARD_HAS_THE_CATHEDRAL", stone >= 150 && edge >= 100, $"{stone} pale stone pixels, {edge} of ink");
        int knot = At(DesertIsland.RopeX, DesertIsland.RopeZ);
        Check("MAP_CARD_GOLD", gold >= 60 && Math.Abs(a[knot] - 237) <= 4 && a[knot + 3] == 255, $"{gold} golden pixels (the sanctuary's dashes and the knot of the rope), the knot {Px(knot)}");
        bool planks(float x, float z) { int o = At(x, z); return a[o + 3] == 255 && a[o] > 95 && a[o] < 135 && a[o + 1] < 95 && a[o + 2] < 65; }
        Check("MAP_CARD_JETTY", planks(17f, -41f) && planks(17f, -33f) && planks(19f, -45f), "planks from the rim to the knot at its end " + Px(At(17f, -41f)) + " " + Px(At(17f, -33f)) + " " + Px(At(19f, -45f)));
        int shadow = At(84f, 40f);
        Check("MAP_CARD_CASTS_A_SHADOW", a[shadow + 3] > 40 && a[shadow + 3] < 130, "the shadow east of the island " + Px(shadow));
    }

    /// <summary>--island-card out.ppm: the card of the flying island laid on the paper colour, north up, to look at it without Unity.</summary>
    static int CardPicture(string path)
    {
        int w = DesertMapGen.CardW, h = DesertMapGen.CardH;
        var a = new byte[w * h * 4];
        DesertMapGen.PaintIsland(a);
        var img = new byte[w * h * 3];
        int[] paper = { 230, 207, 158 };
        for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
            {
                int s = (j * w + i) * 4, o = ((h - 1 - j) * w + i) * 3;
                for (int c = 0; c < 3; c++) img[o + c] = (byte)((a[s + c] * a[s + 3] + paper[c] * (255 - a[s + 3])) / 255);
            }
        using (var f = System.IO.File.Create(path))
        {
            var head = System.Text.Encoding.ASCII.GetBytes("P6\n" + w + " " + h + "\n255\n");
            f.Write(head, 0, head.Length); f.Write(img, 0, img.Length);
        }
        Console.WriteLine($"{path}: {w}x{h} px");
        return 0;
    }
}
