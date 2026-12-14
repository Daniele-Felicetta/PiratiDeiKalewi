using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using PryingEyes;
using PryingEyes.Deserto;
using PryingEyes.Proc;

// The open desert: noise, clock, ground, sand, what lies on it, the air and the light.
static partial class Program
{
    // ------------------------------------------------------------------ noise
    static void Noise()
    {
        bool same = true, range = true;
        for (int i = 0; i < 2000; i++)
        {
            float x = i * 3.17f - 1000f, z = i * 1.91f + 55f;
            float a = DesertNoise.Fbm(x, z, 7), b = DesertNoise.Fbm(x, z, 7);
            if (a != b) same = false;
            if (a < 0f || a >= 1f || DesertNoise.Ridged(x, z, 3) < 0f || DesertNoise.Ridged(x, z, 3) > 1f || DesertNoise.Value(x, z, 1) < 0f || DesertNoise.Value(x, z, 1) >= 1f) range = false;
        }
        Check("NOISE_DETERMINISTIC", same, "same seed, same value");
        Check("NOISE_RANGE", range, "fbm, ridged and value stay inside their ranges");
        int below = 0;
        for (int i = 0; i < 4000; i++) if (DesertNoise.Hash01(i, -i * 7, 5) < 0.5f) below++;
        Check("NOISE_HASH_BALANCED", below > 1850 && below < 2150, below + " of 4000 under one half");
    }

    // ------------------------------------------------------------------ clock
    static void Clock()
    {
        var start = DesertClock.Evaluate(DesertClock.StartHour);
        var noon = DesertClock.Evaluate(12f);
        var midnight = DesertClock.Evaluate(0f);
        Check("CLOCK_STARTS_IN_DAYLIGHT", start.daylight > 0.55f && start.sunHeight > 0.1f, $"07:00 daylight {start.daylight:F2}, sun height {start.sunHeight:F2}");
        Check("CLOCK_NOON_HIGHEST", noon.sunHeight > start.sunHeight && noon.sunHeight > 0.9f, $"noon sun height {noon.sunHeight:F2}");
        Check("CLOCK_MIDNIGHT_DARK", midnight.daylight < 0.01f && midnight.night > 0.95f && midnight.stars > 0.9f && midnight.moonY > 0.5f, $"midnight daylight {midnight.daylight:F2} stars {midnight.stars:F2}");
        Check("CLOCK_SUN_AND_MOON_OPPOSITE", Math.Abs(noon.sunY + noon.moonY) < 1e-5f && Math.Abs(noon.sunX + noon.moonX) < 1e-5f, "the moon is always opposite the sun");
        bool unit = true, monotone = true;
        float prev = -2f;
        for (float h = 0f; h < 24f; h += 0.25f)
        {
            var s = DesertClock.Evaluate(h);
            float len = (float)Math.Sqrt(s.sunX * s.sunX + s.sunY * s.sunY + s.sunZ * s.sunZ);
            if (Math.Abs(len - 1f) > 1e-3f) unit = false;
            if (h >= 6f && h <= 12f) { if (s.sunHeight < prev - 1e-4f) monotone = false; prev = s.sunHeight; }
        }
        Check("CLOCK_SUN_DIRECTION_UNIT", unit, "the sun direction is a unit vector all day");
        Check("CLOCK_SUN_RISES_UNTIL_NOON", monotone, "sun height only grows from 06:00 to 12:00");
        var dawn = DesertClock.Evaluate(6.2f);
        Check("CLOCK_DAWN_IS_ORANGE", dawn.sunColor.r > dawn.sunColor.b * 1.6f, $"dawn sun colour {dawn.sunColor.r:F2}/{dawn.sunColor.g:F2}/{dawn.sunColor.b:F2}");
        var clock = new DesertClock();
        for (int i = 0; i < 1200; i++) clock.Advance(1f);
        Check("CLOCK_FULL_DAY_LENGTH", clock.day == 1 && Math.Abs(clock.hour - DesertClock.StartHour) < 0.05f, $"after {DesertClock.DaySeconds}s: day {clock.day}, hour {clock.hour:F2}");
    }

    // ------------------------------------------------------------------ ground
    static void Lakes()
    {
        int failures = 0;
        float shallowestVariation = float.PositiveInfinity;
        for (int seed = 960; seed < 1040; seed++)
        {
            DesertWorld.Reset(seed);
            if (DesertWorld.Lakes.Count != 2) failures++;
            foreach (var lake in DesertWorld.Lakes)
            {
                float shortest = float.PositiveInfinity, longest = 0f;
                if (!DesertWorld.LakeAt(lake.X, lake.Z, out _, out float depth) || depth < 7.5f) failures++;
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * (float)(Math.PI / 6);
                    var shore = lake.PointAt(angle, 1f);
                    float dx = (shore.x - lake.X) / lake.RadiusX, dz = (shore.z - lake.Z) / lake.RadiusZ;
                    float reach = (float)Math.Sqrt(dx * dx + dz * dz);
                    shortest = Math.Min(shortest, reach);
                    longest = Math.Max(longest, reach);
                    var outside = lake.PointAt(angle, 1.08f);
                    var inside = lake.PointAt(angle, 0.75f);
                    if (Math.Abs(DesertWorld.Height(shore.x, shore.z) - lake.Surface) > 0.01f ||
                        DesertWorld.Height(outside.x, outside.z) <= lake.Surface ||
                        DesertWorld.LakeAt(outside.x, outside.z, out _, out _) ||
                        !DesertWorld.LakeAt(inside.x, inside.z, out _, out depth) ||
                        Math.Abs(DesertWorld.Height(inside.x, inside.z) + depth - lake.Surface) > 0.01f)
                        failures++;
                }
                shallowestVariation = Math.Min(shallowestVariation, longest - shortest);
            }
        }
        Check("LAKES_SHARE_A_WALKABLE_SHORE_WITH_TERRAIN", failures == 0, $"{failures} mismatches across 80 seeds");
        Check("LAKES_HAVE_COVES_AND_HEADLANDS", shallowestVariation > 0.24f, $"minimum variation in normalized shore reach {shallowestVariation:F2}");
    }

    static void Ground()
    {
        DesertWorld.Reset(12345);
        float maxFlat = 0f;
        for (float x = -50f; x <= 90f; x += 7f)
            for (float z = -60f; z <= 12f; z += 6f)
                if (DesertWorld.DistToCathedral(x, z) < 30f) maxFlat = Math.Max(maxFlat, Math.Abs(DesertWorld.Height(x, z) - DesertWorld.GroundY));
        Check("GROUND_FLAT_AROUND_CATHEDRAL", maxFlat < 0.001f, $"largest deviation {maxFlat:F4} m within 30 m of the cathedral");
        // the same seed gives the same ground; another seed does not
        float a = DesertWorld.Height(1234.5f, -987.6f);
        DesertWorld.Reset(12345);
        float b = DesertWorld.Height(1234.5f, -987.6f);
        DesertWorld.Reset(999);
        float c = DesertWorld.Height(1234.5f, -987.6f);
        Check("GROUND_DETERMINISTIC", a == b && a != c, $"{a:F2} {b:F2} / other seed {c:F2}");
        DesertWorld.Reset(12345);
        // slopes on a 2 m grid, away from the sites' own pads: the sand must be walkable almost everywhere
        float worst = 0f, tall = float.MinValue, low = float.MaxValue;
        int steep = 0, n = 0;
        for (float x = -1500f; x <= 1500f; x += 31.3f)
            for (float z = -1500f; z <= 1500f; z += 29.7f)
            {
                float h0 = DesertWorld.Height(x, z), hx = DesertWorld.Height(x + 2f, z), hz = DesertWorld.Height(x, z + 2f);
                float slope = Math.Max(Math.Abs(hx - h0), Math.Abs(hz - h0)) / 2f;
                worst = Math.Max(worst, slope); tall = Math.Max(tall, h0);
                if (!DesertWorld.LakeAt(x, z, out _, out _)) low = Math.Min(low, h0);
                if (slope > 0.9f) steep++;
                n++;
            }
        Check("DRY_GROUND_NOT_BELOW_SEA", low >= DesertWorld.GroundY - 0.2f, $"lowest dry point {low:F2} m (sea level {DesertWorld.GroundY} m)");
        Check("GROUND_MOSTLY_WALKABLE", steep < n * 0.02f, $"{steep} of {n} samples steeper than 42 degrees (worst {Math.Atan(worst) * 57.3f:F0} deg), highest {tall:F1} m");
        // Compare exposed dunes near the cathedral with the dune fields in the southern desert.
        float nearMax = 0f, farMax = 0f;
        for (float x = -410f; x <= 410f; x += 13f)
            for (float z = -410f; z <= 410f; z += 13f)
                if (DesertBiomes.At(x, z, DesertWorld.Seed).Desert >= 0.999f)
                    nearMax = Math.Max(nearMax, DesertWorld.Raw(x, z) - DesertWorld.Buttes(x, z) - DesertWorld.GroundY);
        for (float x = -2100f; x <= 2100f; x += 23f)
            for (float z = -9000f; z <= -5000f; z += 27f)
                if (DesertWorld.RegionWeight(Region.Dunes, x, z) >= 0.99f)
                    farMax = Math.Max(farMax, DesertWorld.Raw(x, z) - DesertWorld.Buttes(x, z) - DesertWorld.GroundY);
        Check("GROUND_DUNES_GROW_WITH_DISTANCE", farMax > nearMax * 1.2f, $"{nearMax:F1} m near, {farMax:F1} m far");
        // the dunes have a long gentle windward face and a steep slip face: along the wind (u) the sand rises slowly and falls fast
        double up = 0, down = 0; int nu = 0, nd = 0, cliffs = 0, badSamples = 0;
        for (float x = -7000f; x <= 7000f; x += 41.3f)
            for (float z = -7000f; z <= 7000f; z += 43.7f)
            {
                if (DesertWorld.DistToCathedral(x, z) < 500f) continue;
                if (DesertBiomes.At(x, z, DesertWorld.Seed).Desert < 0.99f) continue;
                if (DesertWorld.RegionWeight(Region.Dunes, x, z) > 0.99f)
                {
                    float s0 = (DesertWorld.Height(x + 2.2f, z + 1.25f) - DesertWorld.Height(x - 2.2f, z - 1.25f)) / 5.06f;       // along the wind (0.87, 0.5)
                    if (s0 > 0.04f) { up += s0; nu++; } else if (s0 < -0.04f) { down -= s0; nd++; }
                }
                if (DesertWorld.RegionWeight(Region.Badlands, x, z) > 0.99f)
                {
                    badSamples++;
                    float g = Math.Max(Math.Abs(DesertWorld.Height(x + 2f, z) - DesertWorld.Height(x, z)), Math.Abs(DesertWorld.Height(x, z + 2f) - DesertWorld.Height(x, z))) / 2f;
                    if (g > 1.0f) cliffs++;
                }
            }
        double meanUp = nu > 0 ? up / nu : 0, meanDown = nd > 0 ? down / nd : 0;
        Check("GROUND_DUNES_HAVE_SLIP_FACES", nu > 200 && nd > 200 && meanDown > meanUp * 1.25, $"along the wind the sand rises at {meanUp:F2} on average ({nu} samples) and falls at {meanDown:F2} ({nd} samples): {(meanUp > 0 ? meanDown / meanUp : 0):F2} times steeper");
        Check("GROUND_BADLANDS_HAVE_CLIFFS", badSamples > 1000 && cliffs >= 8 && cliffs < badSamples * 0.15, $"{cliffs} of {badSamples} badlands samples are steeper than 45 degrees (walls of mesas, not most of the land)");

        // the brine on the salt flats: a film of water in lakes, only in the middle of the flats, riding on the top fifth of the vertex alpha
        DesertWorld.Reset(12345);
        int flats = 0, flooded = 0, stray = 0, badAlpha = 0, badDecode = 0, brineSamples = 0;
        for (float x = -9000f; x <= 9000f; x += 31.1f)
            for (float z = -9000f; z <= 9000f; z += 36.3f)
            {
                float bn = DesertWorld.Brine(x, z), sw = DesertWorld.RegionWeight(Region.Salt, x, z);
                if (bn > 0f && sw < 0.9f) stray++;
                if (sw > 0.99f && DesertBiomes.At(x, z, DesertWorld.Seed).Desert > 0.99f) { flats++; if (bn > 0.5f) flooded++; }
                DesertWorld.TintAt(x, z, out _, out _, out _, out float td);
                float al = DesertWorld.BrineAlpha(x, z, td);
                if (bn <= 0f) { if (Math.Abs(al - td) > 1e-6f) badAlpha++; }
                else
                {
                    brineSamples++;
                    if (al < 0.8f || al > 1.0001f) badAlpha++;
                    if (sw > 0.99f && Math.Abs((al - 0.8f) * 5f - bn) > 0.01f) badDecode++;
                }
            }
        Check("BRINE_ONLY_IN_THE_FLATS", stray == 0 && brineSamples > 500, $"{stray} samples with water where the flats are less than 90 % of the ground, {brineSamples} samples with water in all");
        Check("BRINE_COVERS_ABOUT_A_THIRD_OF_THE_FLATS", flats > 2000 && flooded > flats * 0.15f && flooded < flats * 0.40f, $"{flooded} of {flats} samples in the middle of the flats are more than half under water ({100.0 * flooded / Math.Max(1, flats):F0} %)");
        Check("BRINE_RIDES_ON_THE_TINT_ALPHA", badAlpha == 0 && badDecode == 0, $"{badAlpha} vertices whose alpha does not say what the water does (dry ones keep the region's alpha, wet ones sit between 0.8 and 1), {badDecode} where the shader would decode another depth");
        // the same seed gives the same lakes, whenever and in whatever order they are asked for (a worker thread makes the sand)
        int moved = 0;
        var wet = new List<(float x, float z, float b)>();
        for (float x = -9000f; x <= 9000f && wet.Count < 40; x += 211f)
            for (float z = -9000f; z <= 9000f && wet.Count < 40; z += 233f)
            {
                float bn = DesertWorld.Brine(x, z);
                if (bn > 0.5f) wet.Add((x, z, bn));
            }
        DesertWorld.Reset(999);
        DesertWorld.Reset(12345);
        for (int k = wet.Count - 1; k >= 0; k--) if (DesertWorld.Brine(wet[k].x, wet[k].z) != wet[k].b) moved++;
        Check("BRINE_DETERMINISTIC", wet.Count >= 10 && moved == 0, $"{wet.Count} wet places asked again after another seed and a reset, in reverse order: {moved} changed");
    }

    static void Biomes()
    {
        bool reachable = true, smooth = true;
        float smallestRidge = float.PositiveInfinity, smallestMeadow = float.PositiveInfinity;
        foreach (int seed in new[] { 1, 84, 1000, 1017, 431792, -3 })
        {
            DesertWorld.Reset(seed);
            foreach (Biome kind in Enum.GetValues(typeof(Biome)))
            {
                var (x, z) = DesertBiomes.Landmark(kind);
                reachable &= DesertBiomes.At(x, z, seed).Dominant == kind;
                if (kind == Biome.Desert) continue;
                BiomeMix previous = default;
                for (int i = 0; i <= 100; i++)
                {
                    float t = i / 100f;
                    var now = DesertBiomes.At(x * t, z * t, seed);
                    float sum = now.Desert + now.Forest + now.Meadow + now.Ice;
                    smooth &= Math.Abs(1f - sum) < 0.0001f && Math.Abs(now.Desert - previous.Desert) < 0.12f &&
                        Math.Abs(now.Forest - previous.Forest) < 0.12f && Math.Abs(now.Ice - previous.Ice) < 0.12f &&
                        Math.Abs(now.Meadow - previous.Meadow) < 0.12f;
                    previous = now;
                }
            }
            foreach (var lake in DesertWorld.Lakes)
                reachable &= DesertBiomes.At(lake.X, lake.Z, seed).Dominant == Biome.Desert;
            var (iceX, iceZ) = DesertBiomes.Landmark(Biome.Ice);
            float iceFloor = DesertWorld.Raw(iceX, iceZ), peak = iceFloor;
            for (float z = 1080f; z <= 1400f; z += 22f)
                for (float x = -155f; x <= 270f; x += 24f)
                    peak = Math.Max(peak, DesertWorld.Raw(x, z));
            smallestRidge = Math.Min(smallestRidge, peak - iceFloor);
            float meadowLow = float.PositiveInfinity, meadowHigh = float.NegativeInfinity;
            for (float x = -1000f; x < -620f; x += 23f)
                for (float z = -130f; z <= 290f; z += 28f)
                {
                    float h = DesertWorld.Raw(x, z);
                    meadowLow = Math.Min(meadowLow, h);
                    meadowHigh = Math.Max(meadowHigh, h);
                }
            smallestMeadow = Math.Min(smallestMeadow, meadowHigh - meadowLow);
        }
        Check("BIOMES_REACHABLE_AND_CATHEDRAL_STAYS_DESERT", reachable, "all four landmark climates and both desert lakes on six seeds");
        Check("BIOME_BOUNDARIES_BLEND", smooth, "weights stay normalized and continuous along three routes from the cathedral");
        Check("BIOMES_HAVE_LANDMARK_RELIEF", smallestRidge > 20f && smallestMeadow > 10f,
            $"at least {smallestRidge:F1} m from the icefield to the ridge and {smallestMeadow:F1} m from meadow valleys to hilltops on all six seeds");

        DesertWorld.Reset(1000);
        var groups = new Dictionary<Biome, int[]>();
        var props = new List<PropItem>();
        foreach (Biome kind in new[] { Biome.Forest, Biome.Ice, Biome.Meadow })
        {
            var (x, z) = DesertBiomes.Landmark(kind);
            int cx = (int)Math.Floor(x / DesertScatterGen.Chunk), cz = (int)Math.Floor(z / DesertScatterGen.Chunk);
            var tally = groups[kind] = new int[(int)Prop.Count];
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    DesertScatterGen.Build(cx + dx, cz + dz, props);
                    foreach (var prop in props) tally[prop.kind]++;
                }
        }
        int trees = groups[Biome.Forest][(int)Prop.Broadleaf] + groups[Biome.Forest][(int)Prop.Fir];
        int ferns = groups[Biome.Forest][(int)Prop.ForestFern];
        int frosted = groups[Biome.Ice][(int)Prop.FrostFir], glaciers = groups[Biome.Ice][(int)Prop.GlacierShard];
        int meadows = groups[Biome.Meadow][(int)Prop.MeadowGrass], flowers = groups[Biome.Meadow][(int)Prop.Wildflowers];
        Check("BIOMES_HAVE_DISTINCT_SCENERY", trees >= 90 && ferns >= 45 && frosted >= 12 && glaciers >= 12 && meadows >= 220 && flowers >= 90,
            $"{trees} woodland trees, {ferns} fern patches, {frosted} snowy trees, {glaciers} glacial rocks, {meadows} grass patches and {flowers} flower patches");
        var forest = DesertTerrainGen.Build(11, 2, 4f, null);
        var next = DesertTerrainGen.Build(12, 2, 4f, null);
        bool seam = true;
        for (int row = 0; row < 17; row++)
            for (int channel = 0; channel < 4; channel++)
                seam &= forest.biome[(row * 17 + 16) * 4 + channel] == next.biome[row * 17 * 4 + channel];
        Check("BIOME_TERRAIN_BORDERS_MATCH", seam && forest.biome[0] > 180, "vertex climate channels meet without seams on adjacent chunks");
    }

    // ------------------------------------------------------------------ the sand mesh
    /// <summary>Area of the chunk seen from above (m2), and whether every triangle faces the way it should: the sand up, the skirts outwards.</summary>
    static double Projected(ChunkData d, out bool facing, out bool unitNormals)
    {
        double area = 0; facing = true; unitNormals = true;
        float mid = DesertTerrainGen.ChunkSize * 0.5f;
        for (int t = 0; t < d.tris.Length; t += 3)
        {
            int i0 = d.tris[t] * 3, i1 = d.tris[t + 1] * 3, i2 = d.tris[t + 2] * 3;
            double ux = d.pos[i1] - d.pos[i0], uy = d.pos[i1 + 1] - d.pos[i0 + 1], uz = d.pos[i1 + 2] - d.pos[i0 + 2];
            double vx = d.pos[i2] - d.pos[i0], vy = d.pos[i2 + 1] - d.pos[i0 + 1], vz = d.pos[i2 + 2] - d.pos[i0 + 2];
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            area += Math.Abs(ny) * 0.5;      // the shadow of the triangle on the ground (ny is twice its area when seen from above)
            if (Math.Abs(ny) > 1e-9)
            {
                if (ny < 0) facing = false;
            }
            else if (Math.Abs(nx) + Math.Abs(nz) > 1e-9)
            {
                double cx = (d.pos[i0] + d.pos[i1] + d.pos[i2]) / 3.0 - mid, cz = (d.pos[i0 + 2] + d.pos[i1 + 2] + d.pos[i2 + 2]) / 3.0 - mid;
                if (nx * cx + nz * cz <= 0) facing = false;
            }
        }
        for (int v = 0; v < d.vertexCount; v++)
        {
            double len = Math.Sqrt(d.nrm[v * 3] * d.nrm[v * 3] + d.nrm[v * 3 + 1] * d.nrm[v * 3 + 1] + d.nrm[v * 3 + 2] * d.nrm[v * 3 + 2]);
            if (Math.Abs(len - 1.0) > 1e-3) unitNormals = false;
        }
        return area;
    }

    static void Terrain()
    {
        DesertWorld.Reset(20261118);
        var cuts = new List<float> { 13.37f, 20.01f, 20.2f, 63.9f, -5f, 70f };
        var ax = DesertTerrainGen.Axis(0f, 64f, 2f, cuts);
        float minGap = float.MaxValue;
        for (int i = 1; i < ax.Length; i++) minGap = Math.Min(minGap, ax[i] - ax[i - 1]);
        bool hits = ax[0] == 0f && ax[ax.Length - 1] == 64f;
        foreach (float c in new[] { 13.37f, 20.01f, 20.2f, 63.9f }) hits &= Array.IndexOf(ax, c) >= 0;
        Check("TERRAIN_AXIS_KEEPS_THE_EDGES_AND_THE_CUTS", hits && minGap >= 0.05f, $"{ax.Length} lines, narrowest gap {minGap:F2} m, both ends and the four cuts are lines");

        // a plain chunk covers its whole square
        var plain = DesertTerrainGen.Build(3, -2, 4f, null);
        double flat = Projected(plain, out bool plainFacing, out bool plainUnit);
        Check("TERRAIN_CHUNK_COVERS_THE_SQUARE", Math.Abs(flat - 4096.0) < 0.01, $"{flat:F3} m2 of 4096");
        Check("TERRAIN_FACES_AND_NORMALS", plainFacing && plainUnit, "the sand faces up, the skirts face out, every normal is a unit vector");

        // a catacomb's well is cut out exactly: the missing area is the hole's, whatever the step and wherever the chunk border runs
        int wells = 0, chunks = 0, bad = 0; double worst = 0; string first = "";
        for (int cx = -14; cx <= 14; cx++)
            for (int cz = -14; cz <= 14; cz++)
            {
                var s = DesertWorld.SiteOf(cx, cz);
                if (s == null || !s.WellRect(out var r)) continue;
                wells++;
                int px = (int)Math.Floor((r.x0 + r.x1) * 0.5f / DesertTerrainGen.ChunkSize), pz = (int)Math.Floor((r.z0 + r.z1) * 0.5f / DesertTerrainGen.ChunkSize);
                foreach (float step in new[] { 1.5f, 4f, 8f })
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            float ox = (px + dx) * DesertTerrainGen.ChunkSize, oz = (pz + dz) * DesertTerrainGen.ChunkSize;
                            var d = DesertTerrainGen.Build(px + dx, pz + dz, step, new[] { r });
                            float lx = Math.Min(r.x1, ox + 64f) - Math.Max(r.x0, ox), lz = Math.Min(r.z1, oz + 64f) - Math.Max(r.z0, oz);
                            // a hole edge less than 1 cm inside a chunk edge gets no grid line of its own (see Axis): that hair of sand is not cut
                            float overlap = lx < 0.0105f || lz < 0.0105f ? 0f : lx * lz;
                            double got = Projected(d, out bool facing, out bool unit);
                            double err = Math.Abs(got - (4096.0 - overlap));
                            worst = Math.Max(worst, err);
                            chunks++;
                            if (err > 0.02 || !facing || !unit) { bad++; if (first.Length < 400) first += $"\n     {s} step {step} chunk ({px + dx},{pz + dz}) off by {err:F3} m2, facing {facing}, unit {unit}, hole x {r.x0:F3}..{r.x1:F3} z {r.z0:F3}..{r.z1:F3}"; }
                        }
            }
        Check("TERRAIN_WELL_CUT_EXACTLY", wells > 0 && bad == 0, wells == 0 ? "no catacomb found" : bad == 0 ? $"{wells} wells, {chunks} chunks at three steps, worst error {worst:F4} m2" : bad + " bad chunks, first: " + first);

        // ... and nothing of the chunk hangs inside it either: a well that straddles the edge of two chunks must not have the skirt of that edge across it (in the game the player of the
        // catacomb of cell (0,-2), seed 1000, stopped on the stair landing against that wall of sand). Two synthetic holes, one over an edge and one over a corner, and the real wells.
        int across = 0, wallTris = 0, wallHoles = 0; string wallFirst = "";
        void NoWall(HoleRect r, string what)
        {
            int cx0 = (int)Math.Floor(r.x0 / DesertTerrainGen.ChunkSize), cx1 = (int)Math.Floor((r.x1 - 1e-3f) / DesertTerrainGen.ChunkSize);
            int cz0 = (int)Math.Floor(r.z0 / DesertTerrainGen.ChunkSize), cz1 = (int)Math.Floor((r.z1 - 1e-3f) / DesertTerrainGen.ChunkSize);
            wallHoles++;
            if (cx1 > cx0 || cz1 > cz0) across++;
            foreach (float step in new[] { 1.5f, 4f, 8f })
                for (int px = cx0; px <= cx1; px++)
                    for (int pz = cz0; pz <= cz1; pz++)
                    {
                        var d = DesertTerrainGen.Build(px, pz, step, new[] { r });
                        float ox = px * DesertTerrainGen.ChunkSize, oz = pz * DesertTerrainGen.ChunkSize;
                        for (int t = 0; t < d.tris.Length; t += 3)
                        {
                            int a = d.tris[t] * 3, b = d.tris[t + 1] * 3, c = d.tris[t + 2] * 3;
                            float mx = ox + (d.pos[a] + d.pos[b] + d.pos[c]) / 3f, mz = oz + (d.pos[a + 2] + d.pos[b + 2] + d.pos[c + 2]) / 3f;
                            if (r.Contains(mx, mz)) { wallTris++; if (wallFirst.Length == 0) wallFirst = $"{what}, chunk ({px},{pz}) step {step}"; }
                        }
                    }
        }
        NoWall(new HoleRect(40f, -195f, 46f, -189f), "a hole over the edge z = -192");
        NoWall(new HoleRect(61f, -195f, 67f, -189f), "a hole over the corner (64, -192)");
        for (int cx = -14; cx <= 14; cx++)
            for (int cz = -14; cz <= 14; cz++)
            {
                var s = DesertWorld.SiteOf(cx, cz);
                if (s != null && s.WellRect(out var r)) NoWall(r, s.ToString());
            }
        Check("TERRAIN_NO_WALL_ACROSS_A_WELL", across >= 2 && wallTris == 0, wallTris == 0 ? $"{wallHoles} holes ({across} over a chunk edge) at three steps: no triangle of the sand or of a skirt inside any" : $"{wallTris} triangles inside a hole, first: {wallFirst}");
    }

    // ------------------------------------------------------------------ the sand by the walls
    static void Yards(int radius)
    {
        DesertWorld.Reset(20261118);
        var yard = new List<DesertScatterGen.YardItem>(); var doors = new List<(float x, float z)>();
        int sites = 0, withYard = 0, items = 0, atDoor = 0, onFootprint = 0, doorsSeen = 0, badDoors = 0, wanted = 0, found = 0, twice = 0, sampled = 0;
        for (int i = -radius; i <= radius; i++)
            for (int j = -radius; j <= radius; j++)
            {
                var s = DesertWorld.SiteOf(i, j);
                if (s == null || s.plan == null || s.IsTower || s.IsCatacomb) continue;
                sites++;
                DesertScatterGen.Yard(s, yard);
                DesertScatterGen.Doors(s, doors);
                if (yard.Count > 0) withYard++;
                items += yard.Count;
                // a door sits on the wall of its room: for a wall along x the z is the room's edge and the x lies between its sides (and the other way round)
                foreach (var o in s.plan.openings)
                {
                    if (!(o.b < 0 && o.sill < 0.01f && !o.oneSided)) continue;
                    doorsSeen++;
                    var r = s.plan.rooms[o.a];
                    bool onEdge = o.alongX ? (Math.Abs(o.line - r.z0) <= 2 || Math.Abs(o.line - r.z1) <= 2) && o.center >= r.x0 && o.center <= r.x1
                                           : (Math.Abs(o.line - r.x0) <= 2 || Math.Abs(o.line - r.x1) <= 2) && o.center >= r.z0 && o.center <= r.z1;
                    if (!onEdge) badDoors++;
                }
                foreach (var y in yard)
                {
                    foreach (var dr in doors) if ((y.x - dr.x) * (y.x - dr.x) + (y.z - dr.z) * (y.z - dr.z) < 4f * 4f) atDoor++;
                    if (y.x > s.fx0 && y.x < s.fx1 && y.z > s.fz0 && y.z < s.fz1) onFootprint++;
                }
                // each prop of a yard comes out of the square that holds it, and out of no other
                if (sampled < 40 && (i + j) % 4 == 0 && yard.Count > 0)
                {
                    sampled++;
                    var cache = new Dictionary<(int, int), List<PropItem>>();
                    List<PropItem> Squares(int cx, int cz)
                    {
                        if (!cache.TryGetValue((cx, cz), out var l)) { l = new List<PropItem>(); DesertScatterGen.Build(cx, cz, l); cache[(cx, cz)] = l; }
                        return l;
                    }
                    foreach (var y in yard)
                    {
                        wanted++;
                        int hits = 0, mine = 0;
                        int hx = (int)Math.Floor(y.x / DesertScatterGen.Chunk), hz = (int)Math.Floor(y.z / DesertScatterGen.Chunk);
                        for (int a = -1; a <= 1; a++)
                            for (int b = -1; b <= 1; b++)
                                foreach (var it in Squares(hx + a, hz + b))
                                    if (it.kind == (byte)y.kind && Math.Abs(it.x - y.x) < 1e-3f && Math.Abs(it.z - y.z) < 1e-3f) { hits++; if (a == 0 && b == 0) mine++; }
                        if (hits > 1) twice++;
                        if (mine == 1) found++;
                    }
                }
            }
        Check("YARDS_EXIST", sites > 100 && withYard >= 0.9 * sites && items >= 2.5 * sites, $"{withYard} of {sites} buildings have a yard, {items} props ({(sites > 0 ? items / (float)sites : 0f):F1} each)");
        Check("YARDS_KEEP_THE_DOORS_CLEAR", doorsSeen > 100 && atDoor == 0, $"{atDoor} yard props within 4 m of one of {doorsSeen} doors");
        Check("YARDS_DOORS_SIT_ON_THEIR_ROOM_WALL", badDoors == 0, $"{badDoors} of {doorsSeen} doors are not on the wall of their room (the yards read the wrong place)");
        Check("YARDS_STAY_OFF_THE_BUILDINGS", onFootprint == 0, $"{onFootprint} yard props inside a footprint");
        Check("YARDS_COME_OUT_ONCE", wanted > 80 && twice == 0 && found >= 0.75 * wanted, $"{found} of {wanted} yard props come out of their square, {twice} out of two");
    }

    // ------------------------------------------------------------------ what lies on the sand
    static void Scatter(int radius)
    {
        DesertWorld.Reset(20261118);
        var items = new List<PropItem>(); var again = new List<PropItem>();
        int chunks = 0, inFootprint = 0, outOfChunk = 0, same = 0, tooMany = 0, badScale = 0, onCathedral = 0, total = 0;
        var byRegion = new Dictionary<Region, int[]>();
        var squares = new Dictionary<Region, int>();
        var sites = new List<Site>();
        int maxPer = 0;
        for (int cx = -radius; cx <= radius; cx++)
            for (int cz = -radius; cz <= radius; cz++)
            {
                DesertScatterGen.Build(cx, cz, items);
                DesertScatterGen.Build(cx, cz, again);
                chunks++;
                bool eq = items.Count == again.Count;
                for (int i = 0; eq && i < items.Count; i++) eq = items[i].kind == again[i].kind && items[i].x == again[i].x && items[i].z == again[i].z && items[i].y == again[i].y;
                if (eq) same++;
                maxPer = Math.Max(maxPer, items.Count);
                if (items.Count > 400) tooMany++;
                total += items.Count;
                float ox = cx * DesertScatterGen.Chunk, oz = cz * DesertScatterGen.Chunk;
                foreach (var it in items)
                {
                    float lk = DesertScatterGen.Leak;
                    if (it.x < ox - lk || it.x > ox + DesertScatterGen.Chunk + lk || it.z < oz - lk || it.z > oz + DesertScatterGen.Chunk + lk) outOfChunk++;
                    if (it.scale < 0.4f || it.scale > 2.6f) badScale++;
                    if (DesertWorld.DistToCathedral(it.x, it.z) < 14f) onCathedral++;
                    DesertWorld.SitesNear(it.x, it.z, 2f, sites);
                    foreach (var s in sites) if (it.x > s.fx0 && it.x < s.fx1 && it.z > s.fz0 && it.z < s.fz1) inFootprint++;
                }
            }
        Check("SCATTER_DETERMINISTIC", same == chunks, $"{same} of {chunks} squares give the same props twice");
        Check("SCATTER_NOT_ON_SITES", inFootprint == 0, $"{inFootprint} props inside a footprint, {total} props in {chunks} squares");
        Check("SCATTER_NOT_ON_THE_CATHEDRAL", onCathedral == 0, $"{onCathedral} props within 14 m of the cathedral");
        Check("SCATTER_STAYS_NEAR_ITS_SQUARE", outOfChunk == 0, $"{outOfChunk} props more than {DesertScatterGen.Leak:F0} m outside their square");
        Check("SCATTER_COUNT_IN_RANGE", tooMany == 0 && badScale == 0, $"{maxPer} props at most in a square, {badScale} out of scale");
        // per square, by the region of its middle: each region has its own look (a lattice over a few thousand metres, so that every region shows up)
        int span = radius > 14 ? 110 : 70;
        for (int cx = -span; cx <= span; cx += 7)
            for (int cz = -span; cz <= span; cz += 7)
            {
                float x = cx * DesertScatterGen.Chunk + 32f, z = cz * DesertScatterGen.Chunk + 32f;
                if (DesertBiomes.At(x, z, DesertWorld.Seed).Desert < 0.98f) continue;
                DesertScatterGen.Build(cx, cz, items);
                var reg = DesertWorld.RegionAt(x, z);
                if (!byRegion.TryGetValue(reg, out var counts)) byRegion[reg] = counts = new int[(int)Prop.Count];
                squares[reg] = (squares.TryGetValue(reg, out int sq) ? sq : 0) + 1;
                foreach (var it in items) counts[it.kind]++;
            }
        float Per(Region r, params Prop[] ps)
        {
            if (!byRegion.TryGetValue(r, out var c) || !squares.TryGetValue(r, out int n) || n == 0) return 0f;
            int t = 0; foreach (var p in ps) t += c[(int)p];
            return (float)t / n;
        }
        var reds = new[] { Prop.RockRed, Prop.BoulderRed };
        float badReds = Per(Region.Badlands, reds), saltReds = Per(Region.Salt, reds);
        float saltCacti = Per(Region.Salt, Prop.Cactus, Prop.Barrel), dunesCacti = Per(Region.Dunes, Prop.Cactus, Prop.Barrel);
        float holyStone = Per(Region.Holy, Prop.Column, Prop.Stele), dunesStone = Per(Region.Dunes, Prop.Column, Prop.Stele);
        float hamletBush = Per(Region.Hamlets, Prop.Bush), saltBush = Per(Region.Salt, Prop.Bush);
        bool every = squares.Count == 6;
        Check("SCATTER_FOLLOWS_THE_REGION", every && badReds > 3f * saltReds + 1f && saltCacti < 0.5f * dunesCacti && holyStone > 3f * dunesStone && hamletBush > 3f * saltBush,
              $"per square: red rocks {badReds:F1} in badlands vs {saltReds:F1} in salt; cacti {saltCacti:F1} in salt vs {dunesCacti:F1} in dunes; columns and steles {holyStone:F1} in holy land vs {dunesStone:F1} in dunes; bushes {hamletBush:F1} in hamlets vs {saltBush:F1} in salt ({squares.Count} regions seen)");
        // the solid ones have a size, the others none
        bool solidOk = true;
        for (int k = 0; k < (int)Prop.Count; k++)
        {
            DesertScatterGen.Solid((Prop)k, out float r, out float h);
            var p = (Prop)k;
            bool big = p == Prop.BoulderTan || p == Prop.BoulderDark || p == Prop.BoulderRed || p == Prop.Slab || p == Prop.Cactus || p == Prop.DeadTree || p == Prop.Column || p == Prop.Stele
                       || p == Prop.Tent || p == Prop.FirePit || p == Prop.Crate || p == Prop.Well || p == Prop.Obelisk || p == Prop.Windmill || p == Prop.Wagon
                       || p == Prop.Broadleaf || p == Prop.Fir || p == Prop.FrostFir || p == Prop.GlacierShard;
            if (big != (r > 0f) || (r > 0f && h <= 0f)) solidOk = false;
        }
        Check("SCATTER_SOLID_SHAPES", solidOk, "boulders, slabs, cacti, dead trees, columns, steles, tents, fires, crates, wells, obelisks, windmills and wagons are solid (a capsule with a radius and a height), the rest are not");
        // the small things cast no shadow (each view draws the casters again for the sun), and every one of them is drawn near
        bool shadowsOk = true;
        for (int k = 0; k < (int)Prop.Count; k++)
        {
            var p = (Prop)k;
            bool small = p == Prop.Tuft || p == Prop.Pebbles || p == Prop.Bones || p == Prop.Cairn || p == Prop.Barrel || p == Prop.FirePit || p == Prop.Crate
                         || p == Prop.MeadowGrass || p == Prop.Wildflowers || p == Prop.ForestFern;
            if (small == DesertScatterGen.CastsShadow(p) || (!DesertScatterGen.CastsShadow(p) && DesertScatterGen.Tier(p) > 1)) shadowsOk = false;
        }
        Check("SCATTER_SMALL_THINGS_CAST_NO_SHADOW", shadowsOk && DesertScatterGen.LodNear < DesertScatterGen.TierRadius[0],
            $"grass, flowers, ferns, pebbles, bones, cairns, barrels, crates and fire pits cast none, the rest do; simpler copies past {DesertScatterGen.LodNear:F0} m");
        // a camp: a fire with one to three tents round it, doors to the fire, and supplies
        int camps = 0, campsOk = 0, tentsTotal = 0, orphanTents = 0;
        for (int cx = -radius; cx <= radius; cx++)
            for (int cz = -radius; cz <= radius; cz++)
            {
                DesertScatterGen.Build(cx, cz, items);
                var fireList = new List<PropItem>(); var tentList = new List<PropItem>();
                foreach (var it in items) { if (it.kind == (byte)Prop.FirePit) fireList.Add(it); else if (it.kind == (byte)Prop.Tent) tentList.Add(it); }
                camps += fireList.Count; tentsTotal += tentList.Count;
                foreach (var f in fireList)
                {
                    int tents = 0; bool facing = true;
                    foreach (var t in tentList)
                    {
                        float dx = t.x - f.x, dz = t.z - f.z, d = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (d > 6.2f) continue;
                        tents++;
                        // the door looks at the fire: the tent's local -x, turned by its yaw, points towards the fire
                        double yr = t.yaw * Math.PI / 180.0;
                        double fx = -Math.Cos(yr), fz = Math.Sin(yr);       // local -x after Euler(0, yaw, 0): (-cos yaw, 0, +sin yaw)
                        if (fx * (-dx / d) + fz * (-dz / d) < 0.95) facing = false;
                    }
                    if (tents >= 1 && tents <= 3 && facing) campsOk++;
                }
                foreach (var t in tentList) { bool near = false; foreach (var f in fireList) { float dx = t.x - f.x, dz = t.z - f.z; if (dx * dx + dz * dz < 6.3f * 6.3f) near = true; } if (!near) orphanTents++; }
            }
        Check("SCATTER_CAMPS", camps >= 3 && campsOk >= camps - 2 && orphanTents <= camps, $"{camps} fires in {radius * 2 + 1}x{radius * 2 + 1} squares, {campsOk} with one to three tents with their doors to the fire, {tentsTotal} tents ({orphanTents} cut off from their fire by the edge of a square)");
        // somewhere to get behind: from open sand, how far is the nearest prop that hides a body
        var cache = new Dictionary<(int, int), List<PropItem>>();
        var rng = new Random(99);
        var gaps = new List<float>();
        for (int i = 0; i < 4000 && gaps.Count < 600; i++)
        {
            float x = (float)(rng.NextDouble() - 0.5) * 5000f, z = (float)(rng.NextDouble() - 0.5) * 5000f;
            if (DesertBiomes.At(x, z, DesertWorld.Seed).Desert < 0.98f || DesertWorld.DistToCathedral(x, z) < DesertScatterGen.CoverFromHome + 20f) continue;
            DesertWorld.SitesNear(x, z, 25f, sites);
            if (sites.Count > 0) continue;                  // by a building there is the building
            int cx = (int)Math.Floor(x / DesertScatterGen.Chunk), cz = (int)Math.Floor(z / DesertScatterGen.Chunk);
            float best = 999f;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!cache.TryGetValue((cx + dx, cz + dz), out var l)) { l = new List<PropItem>(); DesertScatterGen.Build(cx + dx, cz + dz, l); cache[(cx + dx, cz + dz)] = l; }
                    foreach (var it in l)
                        if (DesertScatterGen.Hides(it)) best = Math.Min(best, (float)Math.Sqrt((it.x - x) * (it.x - x) + (it.z - z) * (it.z - z)));
                }
            gaps.Add(best);
        }
        gaps.Sort();
        float half = gaps[gaps.Count / 2], most = gaps[gaps.Count * 9 / 10];
        Check("COVER_IS_NEVER_FAR", gaps.Count >= 300 && half < 22f && most < 40f, $"from {gaps.Count} points of open sand the nearest thing to get behind is {half:F0} m away at half of them, {most:F0} m at nine in ten (the farthest {gaps[gaps.Count - 1]:F0} m)");
        // the rolling bushes: never born already too far (from the island they used to jump about)
        float farthest = (float)Math.Sqrt(DesertWeeds.BornUpMax * DesertWeeds.BornUpMax + DesertWeeds.BornAside * DesertWeeds.BornAside);
        Check("WEED_IS_NOT_BORN_TOO_FAR", farthest < DesertWeeds.Keep && !DesertWeeds.TooFar(DesertWeeds.BornUpMax, DesertWeeds.BornAside) && DesertWeeds.TooFar(DesertWeeds.Keep + 1f, 0f),
              $"the farthest birth is {farthest:F0} m away on the flat, kept to {DesertWeeds.Keep:F0} m");
    }

    // ------------------------------------------------------------------ the air
    static void Weather()
    {
        bool det = true, range = true, firstClear = true, unit = true, smooth = true;
        float maxStep = 0f;
        for (int seed = 1; seed <= 40; seed++)
        {
            for (int day = 0; day < 12; day++)
                for (float h = 0f; h < 24f; h += 0.25f)
                {
                    float dl = DesertClock.Evaluate(h).daylight;
                    var a = DesertWeather.Evaluate(seed, day, h, dl);
                    var b = DesertWeather.Evaluate(seed, day, h, dl);
                    if (a.wind != b.wind || a.storm != b.storm || a.dirX != b.dirX) det = false;
                    if (a.wind < 0f || a.wind > 1f || a.gust < 0f || a.gust > 1f || a.storm < 0f || a.storm > 1f || a.fogMul < 1f || a.fogMul > 4f || a.sunMul < 0.4f || a.sunMul > 1f || a.sand < 0f || a.sand > 1f) range = false;
                    if (Math.Abs(a.dirX * a.dirX + a.dirZ * a.dirZ - 1f) > 1e-3f) unit = false;
                    if (day == 0 && h < DesertWeather.FirstClear && a.storm > 0f) firstClear = false;
                }
            // a storm grows and fades smoothly: no jump bigger than a few percent in a quarter of a game hour
            float prev = 0f;
            for (float t = 0f; t < 12f * 24f; t += 0.1f)
            {
                var s = DesertWeather.Evaluate(seed, (int)(t / 24f), t % 24f, 1f);
                if (t > 0f) maxStep = Math.Max(maxStep, Math.Abs(s.storm - prev));
                prev = s.storm;
            }
        }
        smooth = maxStep < 0.45f;
        Check("WEATHER_DETERMINISTIC", det, "the same seed, day and hour give the same weather");
        Check("WEATHER_RANGES", range && unit, "wind, gust, storm and sand stay in 0..1, the fog grows at most four times, the sun loses at most 60 %, the wind direction is a unit vector");
        Check("WEATHER_FIRST_MORNING_CLEAR", firstClear, "no storm before 12:00 of the first day, on forty worlds");
        Check("WEATHER_STORM_IS_SMOOTH", smooth, $"the storm never changes by more than {maxStep:F2} in a tenth of a game hour");
        int days = 0, stormy = 0; float peak = 0f, wettest = 0f;
        for (int day = 0; day < 200; day++)
        {
            if (DesertWeather.Storm(77, day, out float s0, out float len, out float str))
            {
                stormy++;
                if (len < 1.6f || len > 3.21f || str < 0.7f || str > 1.001f || s0 < day * 24f + 7.99f || s0 > day * 24f + 22.01f) peak = -99f;
            }
            days++;
        }
        for (float t = 0f; t < 24f * 200f; t += 0.2f)
        {
            var s = DesertWeather.Evaluate(77, (int)(t / 24f), t % 24f, 1f);
            peak = Math.Max(peak, s.storm);
            wettest = Math.Max(wettest, s.fogMul);
        }
        float rate = (float)stormy / days;
        Check("WEATHER_STORMS_HAPPEN", rate > 0.4f && rate < 0.7f && peak >= 0.7f, $"{stormy} of {days} days have a storm ({rate * 100f:F0} %), the strongest reaches {peak:F2} and thickens the day's fog {wettest:F1} times");
        var noon = DesertWeather.Evaluate(77, 0, 12f, 1f);
        float tStorm = 0f; bool found = false;
        for (int day = 1; day < 40 && !found; day++)
            if (DesertWeather.Storm(77, day, out float s0, out float len, out float str)) { tStorm = s0 + len * 0.5f; found = true; }
        var mid = DesertWeather.Evaluate(77, (int)(tStorm / 24f), tStorm % 24f, 1f);
        var dark = DesertWeather.Evaluate(77, (int)(tStorm / 24f), tStorm % 24f, 0f);
        Check("WEATHER_STORM_BLOWS_AND_DARKENS", found && mid.storm > 0.69f && mid.wind > 0.9f && mid.fogMul > 2.3f && mid.sunMul < 0.7f && dark.fogMul < mid.fogMul && noon.storm == 0f,
              $"in the middle of a storm: wind {mid.wind:F2}, fog x{mid.fogMul:F1} by day and x{dark.fogMul:F1} by night, sun x{mid.sunMul:F2}");
    }

    // ------------------------------------------------------------------ the picture's grading
    static void Grading()
    {
        bool range = true;
        float maxStep = 0f, minSat = 999f, maxSat = -999f;
        for (int seed = 1; seed <= 12; seed++)
            for (int day = 0; day < 4; day++)
            {
                Grade prev = default; bool havePrev = false;
                for (float h = 0f; h < 24f; h += 0.05f)
                {
                    var s = DesertClock.Evaluate(h);
                    var w = DesertWeather.Evaluate(seed, day, h, s.daylight);
                    var g = DesertGrade.Outdoors(s, w);
                    minSat = Math.Min(minSat, g.saturation); maxSat = Math.Max(maxSat, g.saturation);
                    if (g.saturation < -40f || g.saturation > 40f || g.contrast < 0f || g.contrast > 40f || g.bloom < 0.2f || g.bloom > 1.6f || g.bloomThreshold < 0.8f || g.bloomThreshold > 3.2f || g.vignette < 0.1f || g.vignette > 0.5f || g.grain < 0.05f || g.grain > 0.35f
                        || g.balance < -50f || g.balance > 50f) range = false;
                    foreach (var c in new[] { g.filter, g.shadows, g.highlights })
                        if (c.r < 0f || c.g < 0f || c.b < 0f || c.r > 1.5f || c.g > 1.5f || c.b > 1.5f) range = false;
                    // the clock alone (no weather) moves the grade smoothly: a storm has its own pace (the weather's, checked above)
                    var calm = DesertGrade.Outdoors(s, DesertWeather.WithStorm(w, 0f, s.daylight));
                    if (havePrev) maxStep = Math.Max(maxStep, Math.Max(Math.Abs(calm.saturation - prev.saturation), Math.Max(Math.Abs(calm.bloom - prev.bloom) * 20f, Math.Abs(calm.bloomThreshold - prev.bloomThreshold) * 3f)));
                    prev = calm; havePrev = true;
                }
            }
        bool smooth = maxStep < 3.0f;
        Check("GRADE_RANGES", range, $"saturation {minSat:F0}..{maxSat:F0}; contrast, bloom, vignette, grain, balance and the three tints stay in sane ranges for 12 worlds x 4 days x 24 hours");
        Check("GRADE_IS_SMOOTH", smooth, $"between two samples 3 game minutes apart the saturation changes by at most {maxStep:F1} points (and the bloom by a twentieth of that scale)");
        var none = DesertWeather.WithStorm(DesertWeather.Evaluate(1, 0, 12f, 1f), 0f, 1f);
        var noon = DesertGrade.Outdoors(DesertClock.Evaluate(12f), none);
        var gold = DesertGrade.Outdoors(DesertClock.Evaluate(17.9f), DesertWeather.WithStorm(DesertWeather.Evaluate(1, 0, 17.9f, DesertClock.Evaluate(17.9f).daylight), 0f, DesertClock.Evaluate(17.9f).daylight));
        var night = DesertGrade.Outdoors(DesertClock.Evaluate(0.5f), DesertWeather.WithStorm(DesertWeather.Evaluate(1, 0, 0.5f, 0f), 0f, 0f));
        var sand = DesertGrade.Outdoors(DesertClock.Evaluate(12f), DesertWeather.WithStorm(none, 1f, 1f));
        Check("GRADE_GOLDEN_HOUR_IS_WARM", gold.highlights.r - gold.highlights.b > noon.highlights.r - noon.highlights.b && gold.saturation > noon.saturation && gold.bloom > noon.bloom,
              $"at 17:54 the highlights are redder ({gold.highlights.r - gold.highlights.b:F2} vs {noon.highlights.r - noon.highlights.b:F2} at noon), the colours stronger ({gold.saturation:F0} vs {noon.saturation:F0}) and the bloom bigger ({gold.bloom:F2} vs {noon.bloom:F2})");
        Check("GRADE_NIGHT_IS_COOL", night.highlights.b > night.highlights.r && night.shadows.b > night.shadows.r && night.saturation < noon.saturation && night.grain > noon.grain,
              $"at midnight the lights and shadows lean blue, the colour is lower ({night.saturation:F0} vs {noon.saturation:F0} at noon) and the grain higher ({night.grain:F2} vs {noon.grain:F2})");
        Check("GRADE_STORM_IS_DUSTY", sand.saturation < noon.saturation - 15f && sand.filter.r > sand.filter.b + 0.1f && sand.vignette > noon.vignette,
              $"in a full sandstorm the colour drops ({sand.saturation:F0} vs {noon.saturation:F0}), the picture is filtered orange and the corners darken more");
        Check("GRADE_BLOOM_IS_HIGH_IN_THE_SUN", noon.bloomThreshold >= 2.2f && night.bloomThreshold <= 1.3f && gold.bloomThreshold < noon.bloomThreshold && gold.bloomThreshold > night.bloomThreshold,
              $"the bloom picks up only the very bright parts by day (threshold {noon.bloomThreshold:F1} at noon, {gold.bloomThreshold:F1} at golden hour, {night.bloomThreshold:F1} at night): the sand is above 1 almost everywhere in the sun, and with the rooms' threshold of 1 the whole picture glowed milky");
        Check("GRADE_DAY_PUSHES_COLOUR", noon.saturation > 5f && noon.contrast > 10f, $"a clear noon is graded with saturation {noon.saturation:F0} and contrast {noon.contrast:F0}: the rooms' grey look (-26) does not reach the sand");
        // URP's split toning is a 'soft light' blend: a warm tint on the highlights lifts the red of everything bright, the sky included, and a blue sky turns grey-lilac (it did, with 0.98 / 0.80 / 0.58)
        Check("GRADE_DAY_HIGHLIGHTS_KEEP_THE_SKY_BLUE", noon.highlights.r - noon.highlights.b < 0.20f && noon.highlights.r - noon.highlights.b >= 0f,
              $"by day the highlights are only a touch warm (red - blue = {noon.highlights.r - noon.highlights.b:F2}, golden hour {gold.highlights.r - gold.highlights.b:F2}): a strong tint made the blue sky grey-lilac");
    }

    // ------------------------------------------------------------------ the way home, said in words
    static void Compass()
    {
        bool good = true; string bad = "";
        for (int h = 0; h < 24; h++)
        {
            double th = h * Math.PI / 12 + 0.07, fx = Math.Sin(th), fz = Math.Cos(th);      // the heading, clockwise from +z
            for (int k = 0; k < 8; k++)
            {
                double a = th + k * Math.PI / 4 + (k % 2 == 0 ? 0.2 : -0.2);                // the target: k times 45 degrees to the right of the heading, a little off
                int s = DesertWorld.Sector((float)(Math.Sin(a) * 120.0), (float)(Math.Cos(a) * 120.0), (float)fx, (float)fz);
                if (s != k) { good = false; if (bad.Length < 90) bad += $" (heading {h}, sector {k} gave {s})"; }
            }
        }
        Check("COMPASS_SECTORS", good, good ? "24 headings x 8 targets: each lands in its own sector of 45 degrees (0 ahead, 2 right, 4 behind, 6 left)" : bad);
        Check("COMPASS_UNDEFINED", DesertWorld.Sector(0f, 0f, 0f, 1f) == -1 && DesertWorld.Sector(5f, 5f, 0f, 0f) == -1, "no sector when the target is on the spot or the look is undefined");
        DesertWorld.CathedralCentre(out float cx, out float cz);
        Check("COMPASS_CATHEDRAL_CENTRE", DesertWorld.DistToCathedral(cx, cz) < 0.001f, $"the landmark the HUD points to is inside the cathedral ({cx:F1}, {cz:F1})");
    }
}
