using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using PryingEyes.Deserto;

namespace DesertPrototype
{
    /// <summary>
    /// Topographic parchment map painter + 10x10 ring-buffered 64m tile streamer (DesertMapGen)
    /// and live Flying Island card renderer for MinimapHud, BigMapHud, and Select Hub Mappa tab.
    /// </summary>
    public static class DesertMapPainter
    {
        public static ImageTexture BuildTopographicMap(float centerX, float centerZ, float halfRange, int size = 256)
        {
            var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
            float step = (halfRange * 2f) / size;

            for (int py = 0; py < size; py++)
            {
                // North (+Z) is top (py = 0)
                float wz = centerZ + halfRange - (py + 0.5f) * step;
                for (int px = 0; px < size; px++)
                {
                    float wx = centerX - halfRange + (px + 0.5f) * step;
                    float h = DesertWorld.Height(wx, wz);

                    bool inLake = false;
                    foreach (var lk in DesertWorld.Lakes)
                    {
                        if (lk.RadiusAt(wx, wz) <= 1.0f) { inLake = true; break; }
                    }

                    Color col;
                    if (inLake)
                    {
                        col = new Color(0.32f, 0.56f, 0.68f, 0.96f);
                    }
                    else
                    {
                        Region reg = DesertWorld.RegionAt(wx, wz);
                        col = reg switch
                        {
                            Region.Badlands => new Color(0.84f, 0.68f, 0.56f, 0.96f),
                            Region.Salt => new Color(0.92f, 0.90f, 0.85f, 0.96f),
                            Region.Holy => new Color(0.90f, 0.85f, 0.75f, 0.96f),
                            Region.DeadTown => new Color(0.76f, 0.72f, 0.66f, 0.96f),
                            _ => new Color(0.88f, 0.81f, 0.68f, 0.96f)
                        };
                        float contour = Mathf.Abs(Mathf.PosMod(h, 6f) - 3f);
                        if (contour > 2.72f)
                            col = col.Darkened(0.22f);
                    }
                    img.SetPixel(px, py, col);
                }
            }

            return ImageTexture.CreateFromImage(img);
        }

        private static ImageTexture _cachedIslandCardTex;

        public static ImageTexture GetOrBuildIslandCardTexture()
        {
            if (_cachedIslandCardTex != null) return _cachedIslandCardTex;

            int w = DesertMapGen.CardW;
            int h = DesertMapGen.CardH;
            byte[] px = new byte[w * h * 4];
            DesertMapGen.PaintIsland(px);

            // DesertMapGen.PaintIsland row 0 is south (CardZ0); Godot Image row 0 is north (top).
            byte[] flipped = new byte[w * h * 4];
            int rowBytes = w * 4;
            for (int j = 0; j < h; j++)
            {
                Buffer.BlockCopy(px, j * rowBytes, flipped, (h - 1 - j) * rowBytes, rowBytes);
            }

            var img = Image.CreateFromData(w, h, false, Image.Format.Rgba8, flipped);
            _cachedIslandCardTex = ImageTexture.CreateFromImage(img);
            return _cachedIslandCardTex;
        }
    }

    /// <summary>
    /// Rolling 10x10 ring-buffered 64m topographic tile streamer (320x320 ImageTexture, 512m window)
    /// painting DesertMapGen tiles asynchronously on worker threads and applying up to 4 per frame.
    /// </summary>
    public sealed class DesertTileStreamer : IDisposable
    {
        public const int Slots = DesertMapGen.Slots;
        public const int TilePx = DesertMapGen.TilePx;
        public const int TexSize = Slots * TilePx;
        private const int MaxJobs = 3;
        private const int MaxApply = 4;
        private const float HalfWindowMargin = DesertMapGen.WindowSize * 0.5f + 12f;

        private sealed class TileJob
        {
            public int Slot;
            public int Tx;
            public int Tz;
            public Task<byte[]> Task;
        }

        private readonly Image _image;
        private readonly ImageTexture _texture;
        private readonly byte[] _rgbaBuffer;
        private readonly byte[] _blankTile = new byte[TilePx * TilePx * 4];
        private readonly int[] _slotX = new int[Slots * Slots];
        private readonly int[] _slotZ = new int[Slots * Slots];
        private readonly bool[] _ready = new bool[Slots * Slots];
        private readonly List<TileJob> _jobs = new();
        private readonly List<(float distSq, int tx, int tz)> _wanted = new();
        private bool _dirty = false;
        private bool _disposed = false;
        private bool _cathedralOnSand = false;

        public Texture2D Texture => _texture;
        public int WantedCount { get; private set; }
        public int ReadyCount { get; private set; }
        public int PaintedCount { get; private set; }
        public int FailedCount { get; private set; }

        public DesertTileStreamer(bool cathedralOnSand = false)
        {
            _cathedralOnSand = cathedralOnSand;
            _rgbaBuffer = new byte[TexSize * TexSize * 4];
            DesertMapGen.Blank(_blankTile);
            for (int k = 0; k < Slots * Slots; k++)
            {
                _slotX[k] = int.MinValue;
                _slotZ[k] = int.MinValue;
                WriteTile(k, _blankTile);
            }
            _image = Image.CreateFromData(TexSize, TexSize, false, Image.Format.Rgba8, _rgbaBuffer);
            _texture = ImageTexture.CreateFromImage(_image);
            _dirty = false;
        }

        public static Vector2 WindowTopLeftPx(float centerX, float centerZ)
        {
            float xLeft = centerX - DesertMapGen.WindowSize * 0.5f;
            float zTop = centerZ + DesertMapGen.WindowSize * 0.5f;
            float px = Mathf.PosMod(xLeft / DesertMapGen.Mpp, TexSize);
            float py = Mathf.PosMod(TexSize - (zTop / DesertMapGen.Mpp), TexSize);
            return new Vector2(px, py);
        }

        public bool IsReady(int tx, int tz)
        {
            int slot = DesertMapGen.SlotOf(tx) + Slots * DesertMapGen.SlotOf(tz);
            return _slotX[slot] == tx && _slotZ[slot] == tz && _ready[slot];
        }

        public void Update(float centerX, float centerZ, bool cathedralOnSand)
        {
            if (_disposed) return;

            if (cathedralOnSand != _cathedralOnSand)
            {
                _cathedralOnSand = cathedralOnSand;
                ForgetAll();
            }

            CollectCompleted();

            _wanted.Clear();
            int t0x = DesertMapGen.TileOf(centerX - HalfWindowMargin);
            int t1x = DesertMapGen.TileOf(centerX + HalfWindowMargin);
            int t0z = DesertMapGen.TileOf(centerZ - HalfWindowMargin);
            int t1z = DesertMapGen.TileOf(centerZ + HalfWindowMargin);

            for (int tz = t0z; tz <= t1z; tz++)
            {
                for (int tx = t0x; tx <= t1x; tx++)
                {
                    float dx = (tx + 0.5f) * DesertMapGen.TileSize - centerX;
                    float dz = (tz + 0.5f) * DesertMapGen.TileSize - centerZ;
                    _wanted.Add((dx * dx + dz * dz, tx, tz));
                }
            }
            _wanted.Sort((a, b) => a.distSq.CompareTo(b.distSq));
            WantedCount = _wanted.Count;

            int done = 0;
            for (int i = 0; i < _wanted.Count; i++)
            {
                var w = _wanted[i];
                int slot = DesertMapGen.SlotOf(w.tx) + Slots * DesertMapGen.SlotOf(w.tz);
                if (_slotX[slot] != w.tx || _slotZ[slot] != w.tz)
                {
                    _slotX[slot] = w.tx;
                    _slotZ[slot] = w.tz;
                    _ready[slot] = false;
                    WriteTile(slot, _blankTile);
                }

                if (_ready[slot])
                {
                    done++;
                    continue;
                }

                if (_jobs.Count >= MaxJobs || IsSlotRunning(slot)) continue;

                float x0 = w.tx * DesertMapGen.TileSize;
                float z0 = w.tz * DesertMapGen.TileSize;
                int txCopy = w.tx;
                int tzCopy = w.tz;
                bool withCathedral = _cathedralOnSand;

                _jobs.Add(new TileJob
                {
                    Slot = slot,
                    Tx = txCopy,
                    Tz = tzCopy,
                    Task = Task.Run(() =>
                    {
                        // Sites the terrain has not visited are made here, so every tile paints: off the main thread, as one costs milliseconds.
                        var near = new List<Site>();
                        DesertWorld.SitesNear(x0 + DesertMapGen.TileSize * 0.5f, z0 + DesertMapGen.TileSize * 0.5f, DesertMapGen.SiteReach, near);
                        byte[] px = new byte[TilePx * TilePx * 4];
                        DesertMapGen.Paint(txCopy, tzCopy, near.ToArray(), px, withCathedral);
                        return px;
                    })
                });
            }

            ReadyCount = done;
            if (_dirty)
            {
                _image.SetData(TexSize, TexSize, false, Image.Format.Rgba8, _rgbaBuffer);
                _texture.Update(_image);
                _dirty = false;
            }
        }

        private void ForgetAll()
        {
            _jobs.Clear();
            for (int k = 0; k < Slots * Slots; k++)
            {
                _slotX[k] = int.MinValue;
                _slotZ[k] = int.MinValue;
                _ready[k] = false;
                WriteTile(k, _blankTile);
            }
        }

        private bool IsSlotRunning(int slot)
        {
            for (int i = 0; i < _jobs.Count; i++)
                if (_jobs[i].Slot == slot) return true;
            return false;
        }

        private void CollectCompleted()
        {
            int applied = 0;
            for (int k = _jobs.Count - 1; k >= 0 && applied < MaxApply; k--)
            {
                TileJob job = _jobs[k];
                if (!job.Task.IsCompleted) continue;
                _jobs.RemoveAt(k);

                bool current = _slotX[job.Slot] == job.Tx && _slotZ[job.Slot] == job.Tz;
                if (job.Task.IsFaulted)
                {
                    FailedCount++;
                    if (current) _ready[job.Slot] = true;
                    continue;
                }
                if (!current) continue;

                WriteTile(job.Slot, job.Task.Result);
                _ready[job.Slot] = true;
                PaintedCount++;
                applied++;
            }
        }

        private void WriteTile(int slot, byte[] tilePx)
        {
            int sx = slot % Slots;
            int sz = slot / Slots;
            int rowBytes = TilePx * 4;

            // DesertMapGen row j=0 is south (oz); Godot Image row 0 is north (top).
            // Place slot sz at (Slots - 1 - sz) vertically and flip rows inside each tile.
            int dstTileRow = Slots - 1 - sz;
            for (int j = 0; j < TilePx; j++)
            {
                int dstY = dstTileRow * TilePx + (TilePx - 1 - j);
                int dstOffset = (dstY * TexSize + sx * TilePx) * 4;
                Buffer.BlockCopy(tilePx, j * rowBytes, _rgbaBuffer, dstOffset, rowBytes);
            }
            _dirty = true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _jobs.Clear();
        }
    }
}
