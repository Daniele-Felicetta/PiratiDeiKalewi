using System;
using System.Collections.Generic;
using Godot;

namespace GodotKit
{
    /// <summary>
    /// Reusable procedural PCM audio synthesis library and 3D spatial player pool.
    /// Engine-free and game-agnostic: generates all waveforms, Biquad filters, loops,
    /// weapons, footsteps, ambient weather, engines, and adaptive music layers in memory.
    /// </summary>
    public partial class AudioSynth : Node
    {
        public const int SampleRate = 44100;
        public const int MusicRateDrums = 32000;
        public const int MusicRateLow = 22050;
        private const float TwoPi = MathF.PI * 2f;

        private AudioStreamPlayer _player;
        private AudioStreamPlayer _windPlayer;
        private AudioStreamWav _shotWav;
        private AudioStreamWav _hitWav;
        private readonly List<AudioStreamPlayer3D> _pool3D = new();
        private readonly Dictionary<string, AudioStreamWav> _cache = new(StringComparer.Ordinal);
        private int _poolCursor = 0;

        /// <summary>RBJ Biquad filter for procedural DSP synthesis.</summary>
        public struct Biquad
        {
            private float _b0, _b1, _b2, _a1, _a2, _x1, _x2, _y1, _y2;

            public static Biquad LowPass(float f, float q = 0.707f, int rate = SampleRate)
            {
                var b = new Biquad();
                b.SetLowPass(f, q, rate);
                return b;
            }

            public static Biquad HighPass(float f, float q = 0.707f, int rate = SampleRate)
            {
                var b = new Biquad();
                b.SetHighPass(f, q, rate);
                return b;
            }

            public static Biquad BandPass(float f, float q, int rate = SampleRate)
            {
                var b = new Biquad();
                b.SetBandPass(f, q, rate);
                return b;
            }

            private static void Coefs(float f, float q, int rate, out float c, out float alpha)
            {
                float w = TwoPi * Math.Clamp(f, 10f, rate * 0.45f) / rate;
                c = MathF.Cos(w);
                alpha = MathF.Sin(w) / (2f * Math.Max(q, 0.05f));
            }

            public void SetLowPass(float f, float q, int rate)
            {
                Coefs(f, q, rate, out float c, out float al);
                float a0 = 1f + al;
                _b0 = (1f - c) * 0.5f / a0;
                _b1 = (1f - c) / a0;
                _b2 = _b0;
                _a1 = -2f * c / a0;
                _a2 = (1f - al) / a0;
            }

            public void SetHighPass(float f, float q, int rate)
            {
                Coefs(f, q, rate, out float c, out float al);
                float a0 = 1f + al;
                _b0 = (1f + c) * 0.5f / a0;
                _b1 = -(1f + c) / a0;
                _b2 = _b0;
                _a1 = -2f * c / a0;
                _a2 = (1f - al) / a0;
            }

            public void SetBandPass(float f, float q, int rate)
            {
                Coefs(f, q, rate, out float c, out float al);
                float a0 = 1f + al;
                _b0 = al / a0;
                _b1 = 0f;
                _b2 = -al / a0;
                _a1 = -2f * c / a0;
                _a2 = (1f - al) / a0;
            }

            public float Run(float x)
            {
                float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
                _x2 = _x1;
                _x1 = x;
                _y2 = _y1;
                _y1 = y;
                return y;
            }
        }

        public override void _Ready()
        {
            _player = new AudioStreamPlayer { Name = "SfxPlayer", VolumeDb = -8f };
            AddChild(_player);

            _shotWav = BuildGunshotWav("rifle", 42);
            _hitWav = BuildHitTickWav();

            var windWav = BuildWindLoopWav(7, 22050);
            _windPlayer = new AudioStreamPlayer
            {
                Name = "DesertWindLoop",
                Stream = windWav,
                VolumeDb = -20f,
                Autoplay = true
            };
            AddChild(_windPlayer);

            EnsurePool(16);
        }

        public void EnsurePool(int size)
        {
            while (_pool3D.Count < size)
            {
                var p = new AudioStreamPlayer3D
                {
                    Name = $"SpatialPool_{_pool3D.Count}",
                    UnitSize = 4f,
                    MaxDistance = 120f,
                    AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance
                };
                AddChild(p);
                _pool3D.Add(p);
            }
        }

        public void SetWindIntensity(float storm01)
        {
            if (_windPlayer != null)
                _windPlayer.VolumeDb = Mathf.Lerp(-22f, -10f, Mathf.Clamp(storm01, 0f, 1f));
        }

        public void SetWindEnabled(bool enabled)
        {
            if (_windPlayer == null) return;
            if (enabled && !_windPlayer.Playing) _windPlayer.Play();
            else if (!enabled && _windPlayer.Playing) _windPlayer.Stop();
        }

        public void PlayShot()
        {
            if (_player == null) return;
            _player.Stream = _shotWav;
            _player.PitchScale = 1f;
            _player.Play();
        }

        public void PlayHit()
        {
            if (_player == null) return;
            _player.Stream = _hitWav;
            _player.PitchScale = 1f;
            _player.Play();
        }

        public void PlayUi(AudioStreamWav clip, float volumeDb = -6f, float pitch = 1f, string bus = "Master")
        {
            if (_player == null || clip == null) return;
            _player.Bus = bus;
            _player.Stream = clip;
            _player.VolumeDb = volumeDb;
            _player.PitchScale = Math.Clamp(pitch, 0.25f, 3f);
            _player.Play();
        }

        public void PlayAt(
            AudioStreamWav clip,
            Vector3 worldPos,
            float volumeDb = -4f,
            float pitch = 1f,
            float unitSize = 4f,
            float maxDistance = 80f,
            string bus = "Master")
        {
            if (clip == null || !IsInsideTree()) return;
            if (_pool3D.Count == 0) EnsurePool(16);

            AudioStreamPlayer3D chosen = null;
            for (int i = 0; i < _pool3D.Count; i++)
            {
                int idx = (_poolCursor + i) % _pool3D.Count;
                if (!_pool3D[idx].Playing)
                {
                    chosen = _pool3D[idx];
                    _poolCursor = (idx + 1) % _pool3D.Count;
                    break;
                }
            }
            if (chosen == null)
            {
                chosen = _pool3D[_poolCursor];
                _poolCursor = (_poolCursor + 1) % _pool3D.Count;
            }

            chosen.Bus = bus;
            chosen.Stream = clip;
            chosen.VolumeDb = volumeDb;
            chosen.PitchScale = Math.Clamp(pitch, 0.25f, 3.5f);
            chosen.UnitSize = Math.Max(0.5f, unitSize);
            chosen.MaxDistance = Math.Max(4f, maxDistance);
            chosen.GlobalPosition = worldPos;
            chosen.Play();
        }

        public AudioStreamWav GetOrBuild(string key, Func<AudioStreamWav> factory)
        {
            if (_cache.TryGetValue(key, out AudioStreamWav existing))
                return existing;
            AudioStreamWav created = factory();
            _cache[key] = created;
            return created;
        }

        // ------------------------------------------------------------------ WAV & DSP primitives
        private static float[] Buf(float seconds, int rate = SampleRate) => new float[Math.Max(1, (int)MathF.Ceiling(seconds * rate))];
        private static float N(Random r) => (float)(r.NextDouble() * 2.0 - 1.0);
        private static float U(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        private static float SmoothStep(float a, float b, float x)
        {
            float t = Math.Clamp((x - a) / Math.Max(1e-6f, b - a), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        public static void Normalize(float[] s, float peak)
        {
            float m = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                float a = MathF.Abs(s[i]);
                if (a > m) m = a;
            }
            if (m < 1e-6f || float.IsNaN(m)) return;
            float k = peak / m;
            for (int i = 0; i < s.Length; i++) s[i] *= k;
        }

        private static void SoftClip(float[] s, float drive)
        {
            float norm = 1f / (float)Math.Tanh(drive);
            for (int i = 0; i < s.Length; i++)
                s[i] = (float)Math.Tanh(s[i] * drive) * norm;
        }

        private static float[] LoopSeamless(float[] s, int n)
        {
            if (n <= 0 || n >= s.Length) return s;
            var o = new float[s.Length - n];
            Array.Copy(s, o, o.Length);
            for (int i = 0; i < n; i++)
            {
                float w = (float)i / n;
                o[i] = s[i] * w + s[s.Length - n + i] * (1f - w);
            }
            return o;
        }

        private static void Burst(float[] s, float at, float freq, float q, float decay, float gain, Random r, int rate = SampleRate)
        {
            var bp = Biquad.BandPass(freq, q, rate);
            int i0 = (int)(at * rate);
            int n = (int)(decay * 7f * rate);
            for (int k = 0; k < n && i0 + k < s.Length; k++)
            {
                if (i0 + k < 0) continue;
                s[i0 + k] += bp.Run(N(r)) * MathF.Exp(-(float)k / rate / decay) * gain;
            }
        }

        private static void Thump(float[] s, float at, float f0, float f1, float glide, float decay, float gain, int rate = SampleRate)
        {
            int i0 = (int)(at * rate);
            int n = (int)(decay * 7f * rate);
            double ph = 0;
            for (int k = 0; k < n && i0 + k < s.Length; k++)
            {
                if (i0 + k < 0) continue;
                float t = (float)k / rate;
                float f = f0 + (f1 - f0) * Math.Clamp(t / Math.Max(1e-4f, glide), 0f, 1f);
                ph += TwoPi * f / rate;
                float att = Math.Clamp(t / 0.002f, 0f, 1f);
                s[i0 + k] += (float)Math.Sin(ph) * att * MathF.Exp(-t / decay) * gain;
            }
        }

        private static void Chime(float[] s, float at, float f, float decay, float[] ratios, float[] amps, float gain, int rate = SampleRate)
        {
            int i0 = (int)(at * rate);
            int n = (int)(decay * 6f * rate);
            for (int k = 0; k < n && i0 + k < s.Length; k++)
            {
                if (i0 + k < 0) continue;
                float t = (float)k / rate;
                float v = 0f;
                for (int p = 0; p < ratios.Length; p++)
                {
                    float fp = f * ratios[p];
                    if (fp > rate * 0.45f) continue;
                    v += amps[p] * (float)Math.Sin(2.0 * Math.PI * fp * t + p) * MathF.Exp(-t / (decay / (1f + 0.8f * p)));
                }
                s[i0 + k] += v * Math.Clamp(t / 0.003f, 0f, 1f) * gain;
            }
        }

        public static AudioStreamWav ToWav(float[] samples, int rate = SampleRate, bool loop = false, bool stereo = false)
        {
            int count = samples.Length;
            var pcm = new byte[count * 2];
            for (int i = 0; i < count; i++)
            {
                float v = float.IsFinite(samples[i]) ? Math.Clamp(samples[i], -1f, 1f) : 0f;
                short s = (short)(v * 32767f);
                pcm[i * 2] = (byte)(s & 0xFF);
                pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
            }
            int frames = stereo ? count / 2 : count;
            return new AudioStreamWav
            {
                Format = AudioStreamWav.FormatEnum.Format16Bits,
                MixRate = rate,
                Stereo = stereo,
                LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
                LoopBegin = 0,
                LoopEnd = frames,
                Data = pcm
            };
        }

        // ------------------------------------------------------------------ Weapons & Combat
        private struct GunProfile
        {
            public float hp, crackD, lp, bodyD, f0, f1, thumpD, tl, tailD, dur, crack, body, thump, tail, drive;
        }

        private static GunProfile ProfileOf(string set) => set switch
        {
            "pistol" => new GunProfile { hp = 3000, crackD = 0.0025f, lp = 2400, bodyD = 0.032f, f0 = 170, f1 = 80, thumpD = 0.04f, tl = 900, tailD = 0.16f, dur = 0.55f, crack = 1.5f, body = 1.3f, thump = 0.7f, tail = 0.5f, drive = 1.6f },
            "pistol45" => new GunProfile { hp = 2600, crackD = 0.003f, lp = 1700, bodyD = 0.045f, f0 = 130, f1 = 60, thumpD = 0.06f, tl = 650, tailD = 0.2f, dur = 0.6f, crack = 1.3f, body = 1.5f, thump = 0.95f, tail = 0.55f, drive = 1.7f },
            "revolver" => new GunProfile { hp = 2300, crackD = 0.0035f, lp = 1300, bodyD = 0.07f, f0 = 95, f1 = 40, thumpD = 0.11f, tl = 520, tailD = 0.32f, dur = 0.95f, crack = 1.4f, body = 1.6f, thump = 1.2f, tail = 0.75f, drive = 1.9f },
            "magnum" => new GunProfile { hp = 2000, crackD = 0.004f, lp = 1000, bodyD = 0.09f, f0 = 72, f1 = 30, thumpD = 0.16f, tl = 420, tailD = 0.42f, dur = 1.1f, crack = 1.4f, body = 1.8f, thump = 1.5f, tail = 0.9f, drive = 2.1f },
            "smg" => new GunProfile { hp = 3200, crackD = 0.0022f, lp = 2600, bodyD = 0.028f, f0 = 150, f1 = 85, thumpD = 0.035f, tl = 1000, tailD = 0.13f, dur = 0.42f, crack = 1.5f, body = 1.2f, thump = 0.6f, tail = 0.45f, drive = 1.5f },
            "smg45" => new GunProfile { hp = 2800, crackD = 0.0026f, lp = 1900, bodyD = 0.038f, f0 = 125, f1 = 62, thumpD = 0.05f, tl = 750, tailD = 0.16f, dur = 0.48f, crack = 1.4f, body = 1.4f, thump = 0.85f, tail = 0.5f, drive = 1.6f },
            "ak" => new GunProfile { hp = 1900, crackD = 0.0042f, lp = 1350, bodyD = 0.06f, f0 = 105, f1 = 40, thumpD = 0.085f, tl = 430, tailD = 0.32f, dur = 0.95f, crack = 1.5f, body = 1.7f, thump = 1.0f, tail = 0.65f, drive = 1.8f },
            "br" => new GunProfile { hp = 1700, crackD = 0.0048f, lp = 1050, bodyD = 0.07f, f0 = 88, f1 = 33, thumpD = 0.11f, tl = 380, tailD = 0.40f, dur = 1.05f, crack = 1.5f, body = 1.8f, thump = 1.25f, tail = 0.75f, drive = 1.9f },
            "lever" => new GunProfile { hp = 2000, crackD = 0.0045f, lp = 1450, bodyD = 0.06f, f0 = 100, f1 = 38, thumpD = 0.09f, tl = 460, tailD = 0.34f, dur = 0.9f, crack = 1.5f, body = 1.6f, thump = 1.0f, tail = 0.7f, drive = 1.8f },
            "sniper" => new GunProfile { hp = 1500, crackD = 0.006f, lp = 800, bodyD = 0.09f, f0 = 66, f1 = 28, thumpD = 0.16f, tl = 300, tailD = 0.6f, dur = 1.45f, crack = 1.6f, body = 1.9f, thump = 1.4f, tail = 1.0f, drive = 2.0f },
            "amr" => new GunProfile { hp = 1200, crackD = 0.008f, lp = 600, bodyD = 0.12f, f0 = 48, f1 = 22, thumpD = 0.28f, tl = 250, tailD = 0.9f, dur = 1.9f, crack = 1.6f, body = 2.0f, thump = 1.8f, tail = 1.2f, drive = 2.4f },
            "shotgun" => new GunProfile { hp = 1300, crackD = 0.009f, lp = 950, bodyD = 0.10f, f0 = 72, f1 = 32, thumpD = 0.14f, tl = 360, tailD = 0.5f, dur = 1.05f, crack = 1.2f, body = 2.0f, thump = 1.2f, tail = 0.9f, drive = 2.0f },
            "lmg" => new GunProfile { hp = 2000, crackD = 0.0035f, lp = 1450, bodyD = 0.045f, f0 = 95, f1 = 46, thumpD = 0.07f, tl = 460, tailD = 0.25f, dur = 0.75f, crack = 1.4f, body = 1.6f, thump = 1.0f, tail = 0.6f, drive = 1.8f },
            _ => new GunProfile { hp = 2200, crackD = 0.0035f, lp = 1700, bodyD = 0.05f, f0 = 120, f1 = 42, thumpD = 0.075f, tl = 480, tailD = 0.28f, dur = 0.9f, crack = 1.4f, body = 1.6f, thump = 0.9f, tail = 0.6f, drive = 1.6f }
        };

        public static AudioStreamWav BuildGunshotWav(string set, int seed = 1, bool suppressed = false)
        {
            if (set == "flame" || set == "beam" || set == "spine")
                return BuildSpecialShotWav(set, seed);

            var p = ProfileOf(set ?? "rifle");
            var r = new Random(seed * 17 + (set?.Length ?? 0) * 101);
            var s = Buf(suppressed ? p.dur * 0.55f : p.dur);
            var hp = Biquad.HighPass(p.hp * U(r, 0.94f, 1.06f) * (suppressed ? 1.35f : 1f), 0.7f);
            var lp = Biquad.LowPass(p.lp * U(r, 0.94f, 1.06f) * (suppressed ? 0.55f : 1f), 0.8f);
            var tl = Biquad.LowPass(p.tl, 0.7f);
            double ph = 0;
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / SampleRate;
                float n = N(r);
                float crack = hp.Run(n) * MathF.Exp(-t / p.crackD) * p.crack * (suppressed ? 0.45f : 1f);
                float body = lp.Run(n) * MathF.Exp(-t / p.bodyD) * p.body * (suppressed ? 0.55f : 1f);
                ph += TwoPi * (p.f0 + (p.f1 - p.f0) * Math.Clamp(t / (p.thumpD * 1.2f), 0f, 1f)) / SampleRate;
                float thump = (float)Math.Sin(ph) * MathF.Exp(-t / p.thumpD) * p.thump * (suppressed ? 0.5f : 1f);
                float tail = tl.Run(n) * MathF.Exp(-t / p.tailD) * p.tail * (suppressed ? 0.22f : 1f);
                s[i] = crack + body + thump + tail;
            }
            SoftClip(s, p.drive);
            Normalize(s, suppressed ? 0.58f : 0.94f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildSpecialShotWav(string set, int seed = 1)
        {
            var r = new Random(seed * 23 + (set?.Length ?? 0) * 37);
            float[] s;
            if (set == "flame")
            {
                s = Buf(0.42f);
                var lp = Biquad.LowPass(1500f, 0.7f);
                var lp2 = Biquad.LowPass(420f, 0.8f);
                double ph = 0;
                for (int i = 0; i < s.Length; i++)
                {
                    float t = (float)i / SampleRate;
                    float n = N(r);
                    float env = Math.Clamp(t / 0.035f, 0f, 1f) * MathF.Exp(-t / 0.17f);
                    ph += TwoPi * (62f + 18f * MathF.Sin(t * 31f)) / SampleRate;
                    s[i] = (lp.Run(n) * 1.0f + lp2.Run(n) * 1.4f + (float)Math.Sin(ph) * 0.45f) * env;
                }
                SoftClip(s, 1.5f);
                Normalize(s, 0.85f);
            }
            else if (set == "beam")
            {
                s = Buf(0.95f);
                double ph = 0, ph2 = 0;
                var hp = Biquad.HighPass(3200f, 0.7f);
                for (int i = 0; i < s.Length; i++)
                {
                    float t = (float)i / SampleRate;
                    float n = N(r);
                    float f = 2600f + (150f - 2600f) * (1f - MathF.Exp(-t / 0.05f));
                    ph += TwoPi * f / SampleRate;
                    ph2 += TwoPi * f * 1.5f / SampleRate;
                    float body = ((float)Math.Sin(ph) + 0.5f * (float)Math.Sin(ph2)) * MathF.Exp(-t / 0.16f);
                    float crack = hp.Run(n) * MathF.Exp(-t / 0.012f) * 1.2f;
                    s[i] = body + crack;
                }
                Chime(s, 0.01f, 1700f, 0.5f, new[] { 1f, 2.41f, 3.73f, 5.1f }, new[] { 0.35f, 0.22f, 0.14f, 0.08f }, 1f);
                SoftClip(s, 1.4f);
                Normalize(s, 0.92f);
            }
            else
            {
                s = Buf(0.60f);
                var bp = Biquad.BandPass(650f, 1.5f);
                var hp = Biquad.HighPass(5000f, 0.7f);
                var hp2 = Biquad.HighPass(3200f, 0.7f);
                double ph = 0;
                for (int i = 0; i < s.Length; i++)
                {
                    float t = (float)i / SampleRate;
                    float n = N(r);
                    ph += TwoPi * (125f + (52f - 125f) * Math.Clamp(t / 0.12f, 0f, 1f)) / SampleRate;
                    float thump = (float)Math.Sin(ph) * MathF.Exp(-t / 0.07f) * 1.1f;
                    float wet = bp.Run(n) * MathF.Exp(-t / 0.09f) * 1.5f;
                    float hiss = hp.Run(n) * MathF.Exp(-t / 0.22f) * 0.45f;
                    float crack = hp2.Run(n) * MathF.Exp(-t / 0.004f) * 1.1f;
                    s[i] = thump + wet + hiss + crack;
                }
                SoftClip(s, 1.7f);
                Normalize(s, 0.92f);
            }
            return ToWav(s);
        }

        public static AudioStreamWav BuildMechWav(string name, int seed = 1)
        {
            string safe = string.IsNullOrEmpty(name) ? "draw" : name;
            var r = new Random(seed * 13 + safe.Length * 7 + safe[0]);
            float[] s;
            switch (safe)
            {
                case "magout":
                    s = Buf(0.32f);
                    Burst(s, 0f, 2600f, 3f, 0.012f, 1f, r);
                    Chime(s, 0f, 3200f, 0.05f, new[] { 1f }, new[] { 0.3f }, 1f);
                    Thump(s, 0.09f, 150f, 80f, 0.05f, 0.05f, 0.5f);
                    Burst(s, 0.09f, 900f, 2f, 0.02f, 0.5f, r);
                    break;
                case "magin":
                    s = Buf(0.30f);
                    Thump(s, 0f, 140f, 90f, 0.05f, 0.045f, 0.7f);
                    Burst(s, 0f, 1900f, 3f, 0.011f, 1f, r);
                    Burst(s, 0.045f, 3100f, 5f, 0.006f, 0.8f, r);
                    Chime(s, 0.04f, 2700f, 0.04f, new[] { 1f, 1.6f }, new[] { 0.3f, 0.15f }, 1f);
                    break;
                case "boltfwd":
                case "slidefwd":
                    s = Buf(0.26f);
                    Burst(s, 0f, 2100f, 3.5f, 0.012f, 1.3f, r);
                    Thump(s, 0f, 140f, 75f, 0.04f, 0.05f, 0.8f);
                    Chime(s, 0f, 2600f, 0.05f, new[] { 1f, 2.2f }, new[] { 0.3f, 0.15f }, 1f);
                    break;
                case "boltup":
                case "boltback":
                case "pumpback":
                case "leverdown":
                    s = Buf(0.28f);
                    Burst(s, 0f, 1600f, 1.6f, 0.08f, 0.85f, r);
                    Burst(s, 0.10f, 2400f, 4f, 0.01f, 0.9f, r);
                    break;
                case "shellin":
                    s = Buf(0.20f);
                    Burst(s, 0f, 3400f, 6f, 0.006f, 0.9f, r);
                    Thump(s, 0.012f, 220f, 120f, 0.03f, 0.03f, 0.5f);
                    Chime(s, 0f, 4200f, 0.03f, new[] { 1f }, new[] { 0.25f }, 1f);
                    break;
                case "dry":
                    s = Buf(0.10f);
                    Burst(s, 0f, 3400f, 7f, 0.004f, 1.2f, r);
                    Thump(s, 0f, 220f, 140f, 0.02f, 0.02f, 0.3f);
                    break;
                case "click":
                    s = Buf(0.08f);
                    Burst(s, 0f, 3000f, 6f, 0.005f, 1f, r);
                    break;
                case "reload":
                    s = Buf(1.35f);
                    Burst(s, 0.05f, 2600f, 3f, 0.012f, 1f, r);
                    Chime(s, 0.05f, 3200f, 0.05f, new[] { 1f }, new[] { 0.3f }, 1f);
                    Thump(s, 0.70f, 140f, 90f, 0.05f, 0.04f, 0.6f);
                    Burst(s, 0.70f, 1900f, 3f, 0.01f, 1f, r);
                    Burst(s, 1.12f, 2300f, 4f, 0.008f, 1f, r);
                    break;
                default:
                    s = Buf(0.28f);
                    Burst(s, 0f, 800f, 0.8f, 0.08f, 0.9f, r);
                    Burst(s, 0.12f, 2400f, 4f, 0.01f, 0.8f, r);
                    Thump(s, 0.12f, 150f, 90f, 0.04f, 0.04f, 0.4f);
                    break;
            }
            Normalize(s, 0.78f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildCasingDropWav(string kind, int seed = 1)
        {
            var r = new Random(seed * 5 + (kind?.Length ?? 0));
            var s = Buf(0.32f);
            if (kind == "shell")
            {
                Burst(s, 0f, 1100f, 1.5f, 0.02f, 1f, r);
                Thump(s, 0f, 260f, 150f, 0.03f, 0.03f, 0.6f);
                Burst(s, 0.09f, 1400f, 2f, 0.015f, 0.4f, r);
            }
            else
            {
                float f = kind == "pistol" ? 5200f : kind == "big" ? 3000f : 4200f;
                Chime(s, 0f, f, 0.07f, new[] { 1f, 2.76f, 5.4f }, new[] { 0.5f, 0.25f, 0.1f }, 1f);
                Chime(s, 0.08f, f * 1.1f, 0.05f, new[] { 1f, 2.76f }, new[] { 0.35f, 0.15f }, 1f);
            }
            Normalize(s, 0.65f);
            return ToWav(s);
        }

        /// <summary>A bullet striking a surface (Unity's SoundGen.SurfaceHit; three variants a family by seed): plaster that
        /// crumbles, stone that snaps, tile that tinkles, wood that knocks, metal that rings, cloth that thuds, glass that
        /// cracks and rains down, sand and earth that swallow the blow; water splashes.</summary>
        public static AudioStreamWav BuildSurfaceHitWav(ImpactSurface surface, int seed)
        {
            if (surface == ImpactSurface.Water) return BuildSplashWav(seed);
            var r = new Random(seed);
            float[] s;
            switch (surface)
            {
                case ImpactSurface.Stone:
                    s = Buf(0.4f);
                    Burst(s, 0f, U(r, 3200f, 4000f), 1.2f, 0.006f, 1.0f, r);                                   // the snap
                    Chime(s, 0f, U(r, 1900f, 2600f), 0.025f, new[] { 1f, 2.3f, 3.9f }, new[] { 1f, 0.5f, 0.3f }, 0.35f);
                    Thump(s, 0f, 240f, 150f, 0.015f, 0.03f, 0.45f);
                    for (int k = 0; k < 5; k++) Burst(s, 0.02f + (float)r.NextDouble() * 0.2f, U(r, 4000f, 8000f), 2.5f, 0.003f, U(r, 0.1f, 0.3f), r);
                    break;
                case ImpactSurface.Tile:
                    s = Buf(0.45f);
                    Burst(s, 0f, U(r, 4200f, 5200f), 1.3f, 0.005f, 1.0f, r);
                    Chime(s, 0f, U(r, 2900f, 3700f), 0.04f, new[] { 1f, 1.6f, 2.9f }, new[] { 1f, 0.55f, 0.3f }, 0.5f);
                    Thump(s, 0f, 300f, 180f, 0.012f, 0.025f, 0.35f);
                    for (int k = 0; k < 6; k++) Burst(s, 0.03f + (float)r.NextDouble() * 0.28f, U(r, 5000f, 9000f), 3f, 0.0025f, U(r, 0.12f, 0.32f), r);
                    break;
                case ImpactSurface.Wood:
                    s = Buf(0.4f);
                    Thump(s, 0f, U(r, 420f, 560f), U(r, 290f, 370f), 0.02f, 0.05f, 0.9f);                      // the board answering
                    Burst(s, 0f, U(r, 1100f, 1500f), 1.3f, 0.018f, 0.8f, r);
                    Burst(s, 0f, 4200f, 1.5f, 0.004f, 0.35f, r);
                    for (int k = 0; k < 4; k++) Burst(s, 0.01f + (float)r.NextDouble() * 0.12f, U(r, 2000f, 4500f), 3f, 0.003f, U(r, 0.1f, 0.25f), r);
                    break;
                case ImpactSurface.Metal:
                    s = Buf(0.9f);
                    Chime(s, 0f, U(r, 900f, 1700f), 0.22f, new[] { 1f, 2.76f, 5.40f, 8.93f, 1.51f }, new[] { 1f, 0.7f, 0.45f, 0.25f, 0.5f }, 0.7f);
                    Burst(s, 0f, 6000f, 1.5f, 0.004f, 0.8f, r);
                    Thump(s, 0f, 320f, 220f, 0.01f, 0.03f, 0.35f);
                    break;
                case ImpactSurface.Fabric:
                {
                    s = Buf(0.25f);
                    var lp = Biquad.LowPass(520f, 0.7f);
                    int n = (int)(0.08f * SampleRate);
                    for (int i = 0; i < n; i++) s[i] += lp.Run(N(r)) * MathF.Exp(-(float)i / SampleRate / 0.018f) * 2.2f;
                    Thump(s, 0f, 130f, 90f, 0.02f, 0.04f, 0.5f);
                    break;
                }
                case ImpactSurface.Glass:
                    s = Buf(0.8f);
                    Burst(s, 0f, 5200f, 1.0f, 0.008f, 1.0f, r);                                                 // the crack
                    for (int k = 0; k < 9; k++)                                                                  // the shards falling
                        Chime(s, (float)r.NextDouble() * 0.35f, U(r, 2800f, 7200f), U(r, 0.03f, 0.09f), new[] { 1f, 2.32f, 4.25f }, new[] { 1f, 0.4f, 0.2f }, U(r, 0.15f, 0.4f));
                    break;
                case ImpactSurface.Sand:
                case ImpactSurface.Earth:
                {
                    // a dull thud that swallows itself, the hiss of the grains moved, a few falling back (earth: lower, shorter)
                    bool earth = surface == ImpactSurface.Earth;
                    s = Buf(0.4f);
                    Thump(s, 0f, earth ? 95f : 110f, earth ? 60f : 70f, 0.03f, earth ? 0.06f : 0.07f, 0.9f);
                    var lp = Biquad.LowPass(earth ? 700f : 900f, 0.7f);
                    int n = (int)((earth ? 0.18f : 0.22f) * SampleRate);
                    for (int i = 0; i < n; i++) s[i] += lp.Run(N(r)) * MathF.Exp(-(float)i / SampleRate / (earth ? 0.05f : 0.07f)) * (earth ? 1.5f : 1.6f);
                    for (int k = 0; k < (earth ? 5 : 8); k++)
                        Burst(s, 0.02f + (float)r.NextDouble() * 0.2f, U(r, earth ? 2000f : 3000f, earth ? 4500f : 6500f), 3f, 0.0025f, U(r, 0.04f, 0.14f), r);
                    break;
                }
                default:                                                                                         // plaster
                    s = Buf(0.45f);
                    Burst(s, 0f, U(r, 1500f, 2200f), 0.8f, 0.03f, 0.9f, r);
                    Thump(s, 0f, 190f, 120f, 0.02f, 0.045f, 0.6f);
                    Burst(s, 0f, 5200f, 1.0f, 0.006f, 0.5f, r);
                    for (int k = 0; k < 7; k++) Burst(s, 0.03f + (float)r.NextDouble() * 0.3f, U(r, 2500f, 6000f), 2f, 0.004f, U(r, 0.08f, 0.25f), r);   // the crumbs
                    break;
            }
            Normalize(s, 0.9f);
            return ToWav(s);
        }

        /// <summary>A bullet glancing off (Unity's SoundGen.Ricochet): a whine falling from 3-4 kHz to 1-1.5 kHz in half a
        /// second with a quick tremble, after the sharp knock.</summary>
        public static AudioStreamWav BuildRicochetWav(int seed)
        {
            var r = new Random(seed);
            var s = Buf(0.5f);
            double ph = 0;
            float fA = U(r, 3200f, 4200f), fB = U(r, 1000f, 1500f);
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / SampleRate, k = t / 0.45f;
                float f = (fA + (fB - fA) * MathF.Pow(Math.Clamp(k, 0f, 1f), 0.6f)) * (1f + 0.02f * MathF.Sin(TwoPi * 37f * t));
                ph += TwoPi * f / SampleRate;
                float env = Math.Clamp(t / 0.01f, 0f, 1f) * MathF.Exp(-t / 0.16f);
                s[i] = (float)Math.Sin(ph) * env * 0.6f + (float)Math.Sin(2 * ph) * env * 0.15f;
            }
            Burst(s, 0f, 5000f, 1.2f, 0.004f, 0.6f, r);
            Normalize(s, 0.8f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildHitTickWav()
        {
            var r = new Random(5);
            var s = Buf(0.07f);
            Burst(s, 0f, 3400f, 2.5f, 0.006f, 1.5f, r);
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / SampleRate;
                s[i] += MathF.Sin(TwoPi * 1650f * t) * MathF.Exp(-t / 0.018f) * 0.4f;
            }
            Normalize(s, 0.7f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildKillThunkWav()
        {
            var r = new Random(6);
            var s = Buf(0.35f);
            Thump(s, 0f, 190f, 80f, 0.12f, 0.09f, 1f);
            Burst(s, 0f, 900f, 0.8f, 0.04f, 1.2f, r);
            Normalize(s, 0.85f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildHurtWav()
        {
            var r = new Random(7);
            var s = Buf(0.45f);
            Thump(s, 0f, 90f, 60f, 0.1f, 0.12f, 1f);
            Burst(s, 0f, 400f, 0.7f, 0.05f, 1.4f, r);
            Burst(s, 0.01f, 220f, 2f, 0.15f, 0.6f, r);
            Normalize(s, 0.9f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildWhizzWav(int seed = 910)
        {
            var r = new Random(seed);
            var s = Buf(0.3f);
            var band = Biquad.BandPass(5500f, 3.2f);
            float from = U(r, 5200f, 6800f), to = U(r, 1300f, 2000f), peak = U(r, 0.07f, 0.1f);
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / SampleRate;
                if ((i & 31) == 0)
                    band.SetBandPass(from + (to - from) * Math.Clamp((t - peak + 0.08f) / 0.18f, 0f, 1f), 3.2f, SampleRate);
                float k = (t - peak) / 0.045f;
                s[i] = band.Run(N(r)) * MathF.Exp(-k * k) * 2.4f;
            }
            Burst(s, peak - 0.008f, U(r, 7000f, 9000f), 1.5f, 0.004f, 0.35f, r);
            Normalize(s, 0.85f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildScopeToneWav()
        {
            var s = Buf(0.6f);
            Chime(s, 0f, 2350f, 0.16f, new[] { 1f, 1.5f, 2.01f }, new[] { 1f, 0.4f, 0.22f }, 0.5f);
            Chime(s, 0.09f, 3140f, 0.14f, new[] { 1f, 2f }, new[] { 1f, 0.28f }, 0.4f);
            Normalize(s, 0.6f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildKnifeSwishWav(int seed = 101)
        {
            var r = new Random(seed);
            var s = Buf(0.22f);
            var bp = Biquad.BandPass(1100f, 1.1f);
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / SampleRate;
                if ((i & 31) == 0) bp.SetBandPass(800f + 1400f * MathF.Sin(MathF.PI * Math.Clamp(t / 0.20f, 0f, 1f)), 1.2f, SampleRate);
                float env = MathF.Sin(MathF.PI * Math.Clamp(t / 0.22f, 0f, 1f));
                s[i] = bp.Run(N(r)) * env * 1.6f;
            }
            Normalize(s, 0.75f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildKnifeStabWav(int seed = 102)
        {
            var r = new Random(seed);
            var s = Buf(0.28f);
            Thump(s, 0f, 180f, 70f, 0.06f, 0.07f, 1f);
            Burst(s, 0f, 1200f, 1.2f, 0.025f, 1.1f, r);
            Burst(s, 0.01f, 3200f, 2.5f, 0.008f, 0.5f, r);
            Normalize(s, 0.85f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildBlastWav(int seed = 103)
        {
            var r = new Random(seed);
            var s = Buf(1.4f);
            var lp = Biquad.LowPass(280f, 0.7f);
            var mid = Biquad.BandPass(700f, 0.8f);
            Thump(s, 0f, 110f, 28f, 0.22f, 0.32f, 1.2f);
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / SampleRate;
                float n = N(r);
                s[i] += lp.Run(n) * MathF.Exp(-t / 0.38f) * 2.2f + mid.Run(n) * MathF.Exp(-t / 0.14f) * 1.4f;
            }
            Burst(s, 0f, 2600f, 1.1f, 0.02f, 1.2f, r);
            SoftClip(s, 1.8f);
            Normalize(s, 0.94f);
            return ToWav(s);
        }

        // ------------------------------------------------------------------ Footsteps & Splashes
        /// <summary>
        /// Surface index: 0 stone, 1 meadow/turf, 2 wood, 3 sand, 4 water, 5 ice, 6 metal.
        /// A step is two contacts, the heel and then the ball of the foot, each made of what that ground gives:
        /// a dull knock, the hiss of a sole dragging over it and, on loose ground, many tiny grains giving way.
        /// </summary>
        public static AudioStreamWav BuildFootstepWav(int surface, int seed = 1)
        {
            if (surface == 4) return BuildSplashWav(seed, false);
            var r = new Random(seed * 31 + surface);
            var s = Buf(0.36f);
            float toe = U(r, 0.075f, 0.11f);     // the ball of the foot lands this long after the heel
            switch (surface)
            {
                case 3:   // sand: no click at all, the foot sinks and the grains move
                    Swell(s, 0f, Biquad.LowPass(U(r, 120f, 170f), 0.7f), 0.012f, 0.035f, 0.9f, r);
                    Swell(s, 0.004f, Biquad.BandPass(U(r, 750f, 1100f), 0.6f), 0.022f, 0.055f, 0.55f, r);
                    Swell(s, toe, Biquad.BandPass(U(r, 1100f, 1600f), 0.6f), 0.03f, 0.05f, 0.34f, r);
                    Grains(s, 0.008f, 0.085f, 150, 1500f, 4200f, 0.20f, r);
                    Grains(s, toe, 0.12f, 120, 1800f, 4800f, 0.13f, r);
                    break;
                case 1:   // turf: a soft thud and stalks brushing
                    Swell(s, 0f, Biquad.LowPass(U(r, 170f, 240f), 0.8f), 0.008f, 0.032f, 1.1f, r);
                    Swell(s, 0.012f, Biquad.BandPass(U(r, 1500f, 2400f), 0.7f), 0.028f, 0.055f, 0.13f, r);
                    Swell(s, toe, Biquad.BandPass(U(r, 2000f, 3000f), 0.8f), 0.024f, 0.045f, 0.08f, r);
                    Grains(s, 0.01f, 0.15f, 45, 1600f, 4200f, 0.045f, r);
                    break;
                case 2:   // planks: a hollow knock, and the board answering
                    Swell(s, 0f, Biquad.LowPass(U(r, 650f, 850f), 0.7f), 0.002f, 0.016f, 0.75f, r);
                    Thump(s, 0f, U(r, 150f, 185f), U(r, 105f, 125f), 0.04f, 0.04f, 0.55f);
                    Burst(s, 0f, U(r, 360f, 480f), 5f, 0.028f, 1.1f, r);
                    Burst(s, 0.001f, U(r, 1200f, 1700f), 2f, 0.005f, 0.3f, r);
                    Swell(s, toe, Biquad.LowPass(900f, 0.7f), 0.003f, 0.014f, 0.35f, r);
                    Burst(s, toe, U(r, 520f, 680f), 4f, 0.016f, 0.25f, r);
                    break;
                case 5:   // frozen ground: the crust breaks under the weight
                    Swell(s, 0f, Biquad.LowPass(190f, 0.8f), 0.01f, 0.03f, 0.7f, r);
                    Swell(s, 0.004f, Biquad.BandPass(U(r, 1000f, 1500f), 0.8f), 0.016f, 0.05f, 0.35f, r);
                    Grains(s, 0.004f, 0.09f, 130, 1600f, 3600f, 0.28f, r);
                    Grains(s, toe, 0.09f, 80, 2000f, 4200f, 0.18f, r);
                    break;
                case 7:   // carpet: a muffled thud and the pile brushing
                    Swell(s, 0f, Biquad.LowPass(U(r, 150f, 210f), 0.8f), 0.006f, 0.028f, 0.9f, r);
                    Swell(s, 0.008f, Biquad.BandPass(U(r, 650f, 950f), 0.7f), 0.02f, 0.04f, 0.10f, r);
                    Swell(s, toe, Biquad.LowPass(320f, 0.7f), 0.006f, 0.02f, 0.3f, r);
                    break;
                case 6:   // plate: a knock with a short ring
                    Swell(s, 0f, Biquad.LowPass(1100f, 0.7f), 0.002f, 0.014f, 0.8f, r);
                    Chime(s, 0f, U(r, 380f, 520f), 0.07f, new[] { 1f, 2.76f, 5.4f }, new[] { 0.22f, 0.10f, 0.05f }, 1f);
                    Swell(s, toe, Biquad.BandPass(2400f, 1f), 0.004f, 0.016f, 0.2f, r);
                    break;
                default:  // stone: the heel's dry knock, then the sole's scuff
                    Swell(s, 0f, Biquad.LowPass(U(r, 480f, 620f), 0.8f), 0.002f, 0.018f, 1.0f, r);
                    Burst(s, 0.001f, U(r, 1100f, 1600f), 1.2f, 0.006f, 0.35f, r);
                    Swell(s, toe, Biquad.LowPass(700f, 0.7f), 0.003f, 0.016f, 0.4f, r);
                    Swell(s, toe, Biquad.BandPass(U(r, 2200f, 3200f), 0.9f), 0.012f, 0.026f, 0.055f, r);
                    Grains(s, toe, 0.045f, 9, 1800f, 3600f, 0.045f, r);
                    break;
            }
            // nothing sharper than the ear needs, and the spikes of the grains held in
            var air = Biquad.LowPass(6500f, 0.7f);
            for (int i = 0; i < s.Length; i++) s[i] = MathF.Tanh(air.Run(s[i]) * 1.4f);
            Normalize(s, 0.7f);
            int tail = SampleRate / 100;
            for (int i = 0; i < tail; i++) s[s.Length - 1 - i] *= (float)i / tail;
            return ToWav(s);
        }

        // filtered noise that comes up in `rise` seconds and dies away with `decay`
        private static void Swell(float[] s, float at, Biquad filter, float rise, float decay, float gain, Random r)
        {
            int i0 = (int)(at * SampleRate);
            int n = (int)((rise + decay * 6f) * SampleRate);
            for (int k = 0; k < n && i0 + k < s.Length; k++)
            {
                float t = (float)k / SampleRate;
                float env = t < rise ? t / rise : MathF.Exp(-(t - rise) / decay);
                s[i0 + k] += filter.Run(N(r)) * env * gain * 2f;
            }
        }

        // `count` tiny clicks of one or two thousandths of a second, thickest early in the span: sand, snow, grit
        private static void Grains(float[] s, float at, float span, int count, float low, float high, float gain, Random r)
        {
            for (int g = 0; g < count; g++)
            {
                float when = at + span * MathF.Pow((float)r.NextDouble(), 1.6f);
                float strength = gain * (0.15f + 0.85f * MathF.Pow((float)r.NextDouble(), 3f));
                Burst(s, when, U(r, low, high), 1.8f, U(r, 0.0004f, 0.0012f), strength, r);
            }
        }

        /// <summary>A steel hook biting into stone: the knock, the ring of the prongs, a few chips.</summary>
        public static AudioStreamWav BuildHookBiteWav(int seed = 880)
        {
            var r = new Random(seed);
            var s = Buf(0.4f);
            Swell(s, 0f, Biquad.LowPass(900f, 0.8f), 0.001f, 0.022f, 0.9f, r);
            Chime(s, 0.002f, 1450f, 0.085f, new[] { 1f, 2.31f, 3.9f }, new[] { 0.34f, 0.18f, 0.08f }, 1f);
            Grains(s, 0.012f, 0.14f, 26, 1600f, 4200f, 0.09f, r);
            Normalize(s, 0.74f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildSplashWav(int seed = 700, bool stroke = false)
        {
            var r = new Random(seed);
            var s = Buf(0.42f);
            var thud = Biquad.LowPass(stroke ? 620f : 420f, 0.8f);
            var wash = Biquad.BandPass(stroke ? U(r, 1000f, 1800f) : U(r, 1500f, 2300f), 0.7f);
            var hiss = Biquad.HighPass(3000f, 0.6f);
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / SampleRate;
                float n = N(r);
                float eThud = Math.Clamp(t / 0.006f, 0f, 1f) * MathF.Exp(-t * 28f);
                float eWash = Math.Clamp(t / 0.012f, 0f, 1f) * MathF.Exp(-t * (stroke ? 8.2f : 11f));
                s[i] = thud.Run(n) * eThud * (stroke ? 0.8f : 1.6f) + wash.Run(n) * eWash * 0.9f + hiss.Run(n) * eWash * eWash * 0.25f;
            }
            int drops = r.Next(5, 9);
            for (int k = 0; k < drops; k++)
            {
                float at = U(r, 0.03f, 0.30f), f0 = U(r, 1100f, 2600f), len = U(r, 0.025f, 0.05f), g = U(r, 0.12f, 0.35f);
                int i0 = (int)(at * SampleRate), n = (int)(len * SampleRate);
                double ph = 0;
                for (int i = 0; i < n && i0 + i < s.Length; i++)
                {
                    float u = (float)i / n;
                    float env = MathF.Sin(MathF.PI * u);
                    ph += TwoPi * f0 * (1f + 1.2f * u) / SampleRate;
                    s[i0 + i] += (float)Math.Sin(ph) * env * env * g;
                }
            }
            Normalize(s, 0.8f);
            return ToWav(s);
        }

        // ------------------------------------------------------------------ Desert & Ambience Loops
        public static AudioStreamWav BuildWindLoopWav(int seed = 10, int rate = 22050)
        {
            var r = new Random(seed);
            var s = Buf(9f, rate);
            var bp = new Biquad();
            var wh = new Biquad();
            var lp = Biquad.LowPass(1200f, 0.5f, rate);
            float p1 = U(r, 0f, 6f), p2 = U(r, 0f, 6f), p3 = U(r, 0f, 6f), p4 = U(r, 0f, 6f), p5 = U(r, 0f, 6f);
            float brown = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate, n = N(r);
                brown = brown * 0.985f + n * 0.15f;
                float gust = 0.55f + 0.25f * MathF.Sin(TwoPi * t / 4.0f + p1) + 0.15f * MathF.Sin(TwoPi * t / 2.6f + p2) + 0.1f * MathF.Sin(TwoPi * t / 8.0f + p3);
                if ((i & 63) == 0)
                {
                    bp.SetBandPass(380f + 420f * (0.5f + 0.5f * MathF.Sin(TwoPi * t / 6.7f + p4)) * gust, 0.9f, rate);
                    wh.SetBandPass(1250f + 250f * MathF.Sin(TwoPi * t / 4.3f + p5), 12f, rate);
                }
                s[i] = bp.Run(brown * 3f) * gust + wh.Run(n) * 0.15f * gust * gust + lp.Run(n) * 0.04f;
            }
            s = LoopSeamless(s, rate);
            Normalize(s, 0.55f);
            return ToWav(s, rate, loop: true);
        }

        public static AudioStreamWav BuildSandHissLoopWav(int seed = 21)
        {
            const int rate = 22050;
            var r = new Random(seed);
            var s = Buf(7f, rate);
            var hp = Biquad.HighPass(1500f, 0.6f, rate);
            var lp = Biquad.LowPass(7800f, 0.6f, rate);
            var bp = new Biquad();
            float p1 = U(r, 0f, 6f), p2 = U(r, 0f, 6f), p3 = U(r, 0f, 6f);
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate, n = N(r);
                float gust = 0.55f + 0.28f * MathF.Sin(TwoPi * t / 3.0f + p1) + 0.17f * MathF.Sin(TwoPi * t / 2.0f + p2);
                if ((i & 63) == 0)
                    bp.SetBandPass(3000f + 1300f * MathF.Sin(TwoPi * t / 5.7f + p3) * gust, 0.8f, rate);
                s[i] = (lp.Run(hp.Run(n)) * 0.5f + bp.Run(n) * 1.1f) * gust * gust;
            }
            s = LoopSeamless(s, rate);
            Normalize(s, 0.6f);
            return ToWav(s, rate, loop: true);
        }

        public static AudioStreamWav BuildCricketsLoopWav(int seed = 22)
        {
            const int rate = 22050;
            const float dur = 6f;
            var r = new Random(seed);
            var s = Buf(dur, rate);
            int n = s.Length;
            for (int v = 0; v < 10; v++)
            {
                int count = r.Next(7, 12);
                float period = dur / count, f = U(r, 4100f, 5300f), pulse = U(r, 26f, 38f), len = U(r, 0.13f, 0.22f), start = U(r, 0f, period), gain = U(r, 0.35f, 1f);
                int chirp = (int)(len * rate);
                for (int k = 0; k < count; k++)
                {
                    int i0 = (int)((start + k * period) * rate);
                    float fj = f * U(r, 0.985f, 1.015f);
                    double ph = U(r, 0f, TwoPi);
                    for (int i = 0; i < chirp; i++)
                    {
                        float t = (float)i / rate, u = (float)i / chirp;
                        float c = 0.5f + 0.5f * MathF.Cos(TwoPi * pulse * t);
                        float env = c * c * MathF.Sin(MathF.PI * u);
                        ph += TwoPi * fj / rate;
                        s[(i0 + i) % n] += (float)Math.Sin(ph) * env * gain;
                    }
                }
            }
            Normalize(s, 0.55f);
            return ToWav(s, rate, loop: true);
        }

        public static AudioStreamWav BuildCawWav(int seed = 500)
        {
            var r = new Random(seed);
            var s = Buf(1.15f);
            var f1 = Biquad.BandPass(U(r, 850f, 1150f), 3f);
            var f2 = Biquad.BandPass(U(r, 2000f, 2800f), 4f);
            var lp = Biquad.LowPass(6000f);
            int caws = r.Next(2, 4);
            double ph = 0;
            float at = 0.02f;
            for (int k = 0; k < caws; k++)
            {
                float len = U(r, 0.17f, 0.24f), f0 = U(r, 440f, 600f);
                int i0 = (int)(at * SampleRate), n = (int)(len * SampleRate);
                for (int i = 0; i < n && i0 + i < s.Length; i++)
                {
                    float t = (float)i / SampleRate, u = (float)i / n;
                    ph += TwoPi * f0 * (1.1f - 0.35f * u) / SampleRate;
                    float saw = 2f * (float)(ph / TwoPi - Math.Floor(ph / TwoPi)) - 1f;
                    float x = saw * 0.8f + N(r) * 0.35f;
                    float env = Math.Clamp(t / 0.012f, 0f, 1f) * (1f - SmoothStep(0f, 1f, (u - 0.55f) / 0.45f));
                    s[i0 + i] += (f1.Run(x) + f2.Run(x) * 0.7f + lp.Run(x) * 0.15f) * env;
                }
                at += len + U(r, 0.07f, 0.13f);
            }
            Normalize(s, 0.8f);
            return ToWav(s);
        }

        /// <summary>A throat drummed like a skin: a roll of hollow knocks that quickens and swells, and over its second half a
        /// thin wavering cry (a seabird's, whose red pouch is what it drums).</summary>
        public static AudioStreamWav BuildThroatRattleWav(int seed = 940)
        {
            var r = new Random(seed);
            float dur = U(r, 0.95f, 1.15f);
            var raw = Buf(dur);
            float knockHz = U(r, 150f, 200f), from = U(r, 10f, 13f), to = U(r, 20f, 26f);
            for (double at = 0.012; at < dur - 0.1; )
            {
                float u = (float)(at / dur);
                float amp = (0.55f + 0.45f * MathF.Sin(MathF.PI * MathF.Min(1f, u * 1.4f))) * U(r, 0.8f, 1.1f);
                float f = knockHz * U(r, 0.92f, 1.08f) * (1f + 0.25f * u);
                int i0 = (int)(at * SampleRate), n = (int)(0.05f * SampleRate);
                for (int i = 0; i < n && i0 + i < raw.Length; i++)
                {
                    float t = (float)i / SampleRate;
                    raw[i0 + i] += amp * (MathF.Sin(TwoPi * f * t) * MathF.Exp(-t / 0.014f) + N(r) * 0.6f * MathF.Exp(-t / 0.003f));
                }
                at += 1.0 / (from + (to - from) * u) * U(r, 0.85f, 1.15f);
            }
            var hollow = Biquad.BandPass(knockHz * 1.1f, 1.6f);
            var click = Biquad.BandPass(U(r, 900f, 1300f), 2.5f);
            var s = Buf(dur);
            for (int i = 0; i < s.Length; i++) s[i] = hollow.Run(raw[i]) * 1.5f + click.Run(raw[i]) * 0.35f;

            // the cry: a nasal whinny that wavers and falls
            var nose = Biquad.BandPass(U(r, 1900f, 2500f), 4f);
            float c0 = U(r, 0.38f, 0.48f) * dur, c1 = dur - 0.04f, f0 = U(r, 1150f, 1400f), wob = U(r, 8f, 11f);
            double ph = 0;
            for (int i = (int)(c0 * SampleRate); i < s.Length && i < (int)(c1 * SampleRate); i++)
            {
                float t = (float)i / SampleRate, u = (t - c0) / (c1 - c0);
                float f = f0 * (1.12f - 0.3f * u) * (1f + 0.06f * MathF.Sin(TwoPi * wob * t));
                ph += TwoPi * f / SampleRate;
                float x = (float)(Math.Sin(ph) + 0.55 * Math.Sin(2 * ph) + 0.3 * Math.Sin(3 * ph + 0.7));
                float env = SmoothStep(0f, 1f, u / 0.15f) * (1f - SmoothStep(0f, 1f, (u - 0.65f) / 0.35f));
                s[i] += (nose.Run(x) * 0.9f + x * 0.08f) * env * 0.55f;
            }
            Normalize(s, 0.8f);
            return ToWav(s);
        }

        public static AudioStreamWav BuildHowlWav(int seed = 600)
        {
            const int rate = 22050;
            var r = new Random(seed);
            float dur = U(r, 3.1f, 3.9f);
            var s = Buf(dur, rate);
            var lp = Biquad.LowPass(2400f, 0.7f, rate);
            var breath = Biquad.BandPass(1100f, 1.2f, rate);
            float f0 = U(r, 330f, 410f), f1 = U(r, 560f, 690f), f2 = f0 * U(r, 1.0f, 1.18f), vib = U(r, 4.6f, 6.0f);
            double ph = 0;
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate, u = t / dur;
                float f = u < 0.34f ? f0 + (f1 - f0) * SmoothStep(0f, 1f, u / 0.34f)
                        : u < 0.62f ? f1 + (f1 * 0.04f) * ((u - 0.34f) / 0.28f)
                        : f1 * 1.04f + (f2 - f1 * 1.04f) * SmoothStep(0f, 1f, (u - 0.62f) / 0.38f);
                f *= 1f + 0.014f * MathF.Sin(TwoPi * vib * t) * Math.Clamp(u * 4f, 0f, 1f);
                ph += TwoPi * f / rate;
                float tone = (float)(Math.Sin(ph) + 0.45 * Math.Sin(2 * ph + 0.4) + 0.2 * Math.Sin(3 * ph + 1.1) + 0.07 * Math.Sin(4 * ph));
                float env = SmoothStep(0f, 1f, t / 0.5f) * (1f - SmoothStep(0f, 1f, (t - (dur - 1f)) / 1f));
                s[i] = lp.Run((tone * 0.6f + breath.Run(N(r)) * 0.25f) * env);
            }
            Normalize(s, 0.8f);
            return ToWav(s, rate);
        }

        public static AudioStreamWav BuildFireCrackleLoopWav(int seed = 23)
        {
            const int rate = 22050;
            var r = new Random(seed);
            var s = Buf(5.5f, rate);
            var lp = Biquad.LowPass(380f, 0.7f, rate);
            float brown = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                brown = brown * 0.996f + N(r) * 0.06f;
                float t = (float)i / rate;
                s[i] = lp.Run(brown) * (0.65f + 0.35f * MathF.Sin(TwoPi * t / 1.9f)) * 1.4f;
            }
            for (int k = 0; k < 120; k++)
            {
                float g = U(r, 0.1f, 1f);
                g *= g;
                Burst(s, U(r, 0f, 5.3f), U(r, 1400f, 5200f), U(r, 1.2f, 3f), U(r, 0.0012f, 0.006f), g * 1.1f, r, rate);
            }
            s = LoopSeamless(s, rate / 2);
            Normalize(s, 0.75f);
            return ToWav(s, rate, loop: true);
        }

        public static AudioStreamWav BuildRoomToneLoopWav()
        {
            const int rate = 22050;
            var r = new Random(11);
            var s = Buf(6f, rate);
            var lp = Biquad.LowPass(80f, 0.7f, rate);
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate;
                s[i] = lp.Run(N(r)) * 3f + MathF.Sin(TwoPi * 50f * t) * 0.05f + MathF.Sin(TwoPi * 100f * t) * 0.02f;
            }
            s = LoopSeamless(s, rate / 2);
            Normalize(s, 0.32f);
            return ToWav(s, rate, loop: true);
        }

        public static AudioStreamWav BuildOrganDroneLoopWav()
        {
            const int rate = 22050;
            var r = new Random(22);
            var s = Buf(9f, rate);
            float[] notes = { 73.42f, 110.0f, 146.83f, 220.0f, 164.81f * 0.5f, 233.1f };
            float[] amps = { 1.0f, 0.7f, 0.5f, 0.28f, 0.22f, 0.10f };
            var lp = Biquad.LowPass(900f, 0.6f, rate);
            var br = Biquad.BandPass(1300f, 1.2f, rate);
            var ph = new double[notes.Length * 3];
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate;
                float v = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float det = 1f + (n % 2 == 0 ? 0.0018f : -0.0023f);
                    float swell = 0.65f + 0.35f * MathF.Sin(TwoPi * t / (7f + n * 1.3f) + n);
                    for (int h = 0; h < 3; h++)
                    {
                        float f = notes[n] * (h == 0 ? 1f : h == 1 ? 2f : 3f) * det;
                        ph[n * 3 + h] += TwoPi * f / rate;
                        v += (float)Math.Sin(ph[n * 3 + h]) * amps[n] * swell / (1f + h * 1.6f);
                    }
                }
                float breath = br.Run(N(r)) * 0.03f * (0.5f + 0.5f * MathF.Sin(TwoPi * t / 6.1f));
                s[i] = lp.Run(v * (1f + 0.06f * MathF.Sin(TwoPi * 5.3f * t)) + breath);
            }
            s = LoopSeamless(s, rate);
            Normalize(s, 0.45f);
            return ToWav(s, rate, loop: true);
        }

        // ------------------------------------------------------------------ Island & Rope Audio
        public static AudioStreamWav BuildIslandRumbleLoopWav()
        {
            const int rate = 22050;
            var r = new Random(61);
            var s = Buf(7f, rate);
            var low = Biquad.LowPass(95f, 0.9f, rate);
            var cut = Biquad.HighPass(34f, 0.7f, rate);
            var body = Biquad.BandPass(125f, 2f, rate);
            float brown = 0f, p1 = U(r, 0f, 6f), p2 = U(r, 0f, 6f);
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate;
                brown = brown * 0.995f + N(r) * 0.1f;
                float swell = 0.72f + 0.18f * MathF.Sin(TwoPi * t / 3.2f + p1) + 0.1f * MathF.Sin(TwoPi * t / 1.45f + p2);
                float deep = cut.Run(low.Run(brown));
                s[i] = (deep * 3f + body.Run(N(r)) * 6f + MathF.Sin(TwoPi * 41f * t) * 0.08f) * swell;
            }
            for (int k = 0; k < 12; k++)
                Burst(s, U(r, 0.05f, 6.5f), U(r, 650f, 1600f), 3f, U(r, 0.005f, 0.018f), U(r, 1.5f, 4f), r, rate);
            s = LoopSeamless(s, rate / 2);
            Normalize(s, 0.62f);
            return ToWav(s, rate, loop: true);
        }

        public static AudioStreamWav BuildRockGroanWav(int seed = 810)
        {
            const int rate = 22050;
            var r = new Random(seed);
            float dur = U(r, 2.2f, 3.0f);
            var s = Buf(dur, rate);
            var res = Biquad.BandPass(U(r, 85f, 115f), 7f, rate);
            var res2 = Biquad.BandPass(U(r, 190f, 260f), 8f, rate);
            var stone = Biquad.LowPass(1000f, 0.7f, rate);
            float p0 = 1f / U(r, 26f, 36f), p1 = 1f / U(r, 13f, 18f), next = 0.05f;
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate, u = t / dur, x = 0f;
                if (t >= next)
                {
                    x = U(r, 0.6f, 1.4f);
                    next = t + (p0 + (p1 - p0) * u) * U(r, 0.85f, 1.15f);
                }
                float env = SmoothStep(0f, 1f, t / 0.5f) * (1f - SmoothStep(0f, 1f, (u - 0.6f) / 0.4f));
                s[i] = stone.Run(res.Run(x) * 3f + res2.Run(x) * 2.2f) * env;
            }
            Normalize(s, 0.85f);
            return ToWav(s, rate);
        }

        public static AudioStreamWav BuildRopeStrainWav(int seed = 820)
        {
            const int rate = 22050;
            var r = new Random(seed);
            float dur = U(r, 0.5f, 1.0f);
            var s = Buf(dur, rate);
            var res = Biquad.BandPass(U(r, 260f, 400f), 13f, rate);
            var res2 = Biquad.BandPass(U(r, 700f, 980f), 11f, rate);
            var rasp = Biquad.BandPass(U(r, 1500f, 2200f), 1.4f, rate);
            float p0 = 1f / U(r, 52f, 70f), p1 = 1f / U(r, 25f, 34f), next = 0f, grit = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate, u = t / dur, x = 0f;
                if (t >= next)
                {
                    x = U(r, 0.5f, 1.5f);
                    grit = x;
                    next = t + (p0 + (p1 - p0) * u) * U(r, 0.8f, 1.2f);
                }
                grit *= 0.991f;
                float env = MathF.Sin(MathF.PI * Math.Clamp(u, 0f, 1f));
                s[i] = (res.Run(x) * 1.3f + res2.Run(x) * 0.5f + rasp.Run(N(r)) * grit * 0.009f) * env * env;
            }
            Normalize(s, 0.8f);
            return ToWav(s, rate);
        }

        public static AudioStreamWav BuildHaulCallWav(int seed = 830, int voices = 3)
        {
            const int rate = 22050;
            var r = new Random(seed);
            var s = Buf(1.15f, rate);
            float pitch = U(r, 0.9f, 1.12f), hold = U(r, 0.34f, 0.42f);
            for (int v = 0; v < voices; v++)
            {
                float late = v == 0 ? 0f : U(r, 0.015f, 0.075f);
                float own = pitch * (v == 0 ? 1f : U(r, 0.88f, 1.12f));
                float loud = v == 0 ? 1f : U(r, 0.5f, 0.75f);
                Shout(s, 0.02f + late, hold, 108f * own, 126f * own, 460f, 820f, 0.7f * loud, r, rate);
                Shout(s, 0.14f + hold + late + U(r, 0f, 0.03f), U(r, 0.2f, 0.28f), 168f * own, 118f * own, 690f, 1180f, loud, r, rate);
            }
            Normalize(s, 0.85f);
            return ToWav(s, rate);
        }

        private static void Shout(float[] s, float at, float len, float f0, float f1, float formant1, float formant2, float gain, Random r, int rate)
        {
            var a = Biquad.BandPass(formant1, 5f, rate);
            var b = Biquad.BandPass(formant2, 7f, rate);
            var c = Biquad.BandPass(2500f, 8f, rate);
            var soft = Biquad.LowPass(1100f, 0.6f, rate);
            var breath = Biquad.BandPass(formant2 * 1.2f, 1.2f, rate);
            int i0 = (int)(at * rate), n = (int)(len * rate);
            double ph = U(r, 0f, 1f);
            float jitter = 0f;
            for (int i = 0; i < n && i0 + i < s.Length; i++)
            {
                float t = (float)i / rate, u = (float)i / n;
                jitter = jitter * 0.997f + N(r) * 0.0016f;
                ph += (f0 + (f1 - f0) * u) * (1f + jitter) / rate;
                ph -= Math.Floor(ph);
                float src = soft.Run(2f * (float)ph - 1f) + N(r) * 0.06f;
                float env = SmoothStep(0f, 1f, (t - 0.03f) / 0.045f) * (1f - SmoothStep(0f, 1f, (u - 0.68f) / 0.32f));
                float d = (t - 0.025f) / 0.018f;
                float huff = breath.Run(N(r)) * MathF.Exp(-d * d) * 0.35f;
                s[i0 + i] += ((a.Run(src) * 1.4f + b.Run(src) * 1.2f + c.Run(src) * 0.45f) * env + huff) * gain;
            }
        }

        public static AudioStreamWav BuildRopeWinchLoopWav()
        {
            const int rate = 22050;
            var r = new Random(63);
            var s = Buf(3.0f, rate);
            var motor = Biquad.LowPass(1400f, 0.9f, rate);
            var drum = Biquad.BandPass(430f, 3f, rate);
            var hiss = Biquad.BandPass(2500f, 1.1f, rate);
            double ph = 0, ph2 = 0;
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate;
                float wob = 1f + 0.012f * MathF.Sin(TwoPi * 6f * t);
                ph += 172.0 * wob / rate;
                ph -= Math.Floor(ph);
                ph2 += 345.0 * wob / rate;
                ph2 -= Math.Floor(ph2);
                float whine = motor.Run((float)(2.0 * ph - 1.0) * 0.5f + (ph2 < 0.5 ? 0.16f : -0.16f));
                s[i] = whine * (0.72f + 0.28f * MathF.Sin(TwoPi * 31f * t)) * 0.5f + drum.Run(N(r)) * 0.8f
                       + hiss.Run(N(r)) * 0.35f * (0.8f + 0.2f * MathF.Sin(TwoPi * 2f * t));
            }
            for (int k = 0; k < 28; k++)
                Burst(s, 0.05f + k * 0.1f, U(r, 3000f, 3600f), 4f, 0.002f, 0.9f, r, rate);
            s = LoopSeamless(s, rate / 2);
            Normalize(s, 0.55f);
            return ToWav(s, rate, loop: true);
        }

        // ------------------------------------------------------------------ Vehicles (Bikes & Plane)
        public static AudioStreamWav BuildEngineLoopWav(string voiceKind = "inline4", int seed = 31)
        {
            const int rate = 22050;
            const float dur = 1.2f;
            int pulses = voiceKind == "twin" ? 28 : voiceKind == "prop" ? 24 : 41;
            var r = new Random(seed);
            int loop = (int)Math.Round(dur * rate), seam = 600;
            var s = new float[loop + seam];
            float f0 = pulses / dur;
            float[] amp = voiceKind == "prop"
                ? new[] { 0.80f, 0.65f, 0.55f, 0.42f, 0.28f, 0.18f, 0.12f }
                : new[] { 0.55f, 0.70f, 0.62f, 0.72f, 0.52f, 0.55f, 0.38f, 0.42f, 0.30f, 0.30f, 0.22f, 0.24f };
            var valves = Biquad.BandPass(voiceKind == "prop" ? 950f : 2600f, 1.6f, rate);
            var rumble = Biquad.LowPass(180f, 0.8f, rate);
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate;
                float u = t * f0 - MathF.Floor(t * f0);
                float env = MathF.Exp(-u * 5.5f);
                float kick = Math.Clamp(u / 0.035f, 0f, 1f);
                float body = 0f;
                for (int k = 0; k < amp.Length; k++)
                    body += amp[k] * MathF.Sin(TwoPi * f0 * (k + 1) * t + k * 0.9f);
                float shape = 0.30f + 0.70f * env * kick;
                float noise = N(r);
                s[i] = body * shape * 0.22f + rumble.Run(noise) * 1.7f * env * kick + valves.Run(noise) * 0.10f * (0.35f + 0.65f * env);
            }
            SoftClip(s, 1.6f);
            var o = LoopSeamless(s, seam);
            double mean = 0;
            for (int i = 0; i < o.Length; i++) mean += o[i];
            float dc = (float)(mean / o.Length);
            for (int i = 0; i < o.Length; i++) o[i] -= dc;
            Normalize(o, 0.75f);
            return ToWav(o, rate, loop: true);
        }

        /// <summary>A sports four at 4800 rpm (play it at rpm / 4800): firings at 160 Hz with growl, hiss and rumble.</summary>
        public static AudioStreamWav BuildSportEngineLoopWav(int seed = 41)
        {
            const int rate = 22050, seam = 450;
            const float f0 = 160f;
            var r = new Random(seed);
            var s = new float[rate + seam];
            float[] amp = { 1.0f, 0.60f, 0.72f, 0.40f, 0.45f, 0.26f, 0.28f, 0.15f, 0.16f, 0.09f, 0.08f, 0.05f };
            float[] ph = { 0.0f, 1.3f, 2.6f, 0.4f, 2.1f, 3.0f, 0.9f, 1.8f, 2.7f, 0.6f, 1.5f, 2.4f };
            var growl = Biquad.BandPass(520f, 1.1f, rate);
            var hiss = Biquad.BandPass(3100f, 1.4f, rate);
            var rumble = Biquad.LowPass(240f, 0.8f, rate);
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate;
                float u = t * f0 - MathF.Floor(t * f0);
                float pulse = MathF.Exp(-u * 4.5f) * Math.Clamp(u / 0.03f, 0f, 1f);
                float body = 0.22f * MathF.Sin(TwoPi * 80f * t + 0.7f);
                for (int k = 0; k < amp.Length; k++)
                    body += amp[k] * MathF.Sin(TwoPi * f0 * (k + 1) * t + ph[k]);
                float noise = N(r);
                s[i] = body * (0.28f + 0.72f * pulse) * 0.16f + growl.Run(noise) * 0.9f * pulse
                     + hiss.Run(noise) * 0.07f * (0.4f + 0.6f * pulse) + rumble.Run(noise) * 0.5f * pulse;
            }
            SoftClip(s, 1.5f);
            var o = LoopSeamless(s, seam);
            double mean = 0;
            for (int i = 0; i < o.Length; i++) mean += o[i];
            float dc = (float)(mean / o.Length);
            for (int i = 0; i < o.Length; i++) o[i] -= dc;
            Normalize(o, 0.72f);
            return ToWav(o, rate, loop: true);
        }

        public static AudioStreamWav BuildBikeCrashWav(int seed = 32)
        {
            var r = new Random(seed);
            var s = Buf(0.9f);
            Thump(s, 0f, 120f, 42f, 0.14f, 0.11f, 0.45f);
            Burst(s, 0f, 900f, 0.9f, 0.05f, 0.85f, r);
            Burst(s, 0.02f, 2200f, 1.2f, 0.035f, 0.55f, r);
            Burst(s, 0.05f, 700f, 1.0f, 0.12f, 0.45f, r);
            Burst(s, 0.09f, 420f, 1.0f, 0.10f, 0.50f, r);
            SoftClip(s, 1.5f);
            Normalize(s, 0.85f);
            return ToWav(s);
        }

        // ------------------------------------------------------------------ Bells, Roars & Adaptive Music
        public static AudioStreamWav BuildBellTollWav()
        {
            const int rate = 22050;
            var r = new Random(23);
            var s = Buf(7.5f, rate);
            Chime(s, 0f, 196f, 3.6f, new[] { 0.5f, 1f, 1.19f, 1.5f, 2f, 2.51f, 3f }, new[] { 0.6f, 1f, 0.7f, 0.5f, 0.4f, 0.25f, 0.18f }, 1f, rate);
            Thump(s, 0f, 196f, 96f, 0.02f, 0.5f, 0.35f, rate);
            Normalize(s, 0.8f);
            return ToWav(s, rate);
        }

        public static AudioStreamWav BuildBossRoarWav(int seed = 44)
        {
            const int rate = 22050;
            var r = new Random(seed);
            var s = Buf(1.8f, rate);
            var bp = Biquad.BandPass(220f, 2.2f, rate);
            double ph = 0;
            for (int i = 0; i < s.Length; i++)
            {
                float t = (float)i / rate;
                float env = SmoothStep(0f, 1f, t / 0.18f) * MathF.Exp(-Math.Max(0f, t - 0.3f) / 0.6f);
                float f = 92f - 28f * Math.Clamp(t / 1.8f, 0f, 1f);
                ph += TwoPi * f / rate;
                float voice = (float)(Math.Sin(ph) + 0.55 * Math.Sin(2 * ph) + 0.3 * Math.Sin(3 * ph));
                s[i] = (voice * 0.6f + bp.Run(N(r)) * 1.4f) * env;
            }
            SoftClip(s, 1.8f);
            Normalize(s, 0.88f);
            return ToWav(s, rate);
        }

        public static AudioStreamWav BuildMusicDrumsLoopWav()
        {
            const int R = 22050;
            const float beat = 0.75f, loopSec = 12f; // 4 bars @ 80 bpm
            var r = new Random(73);
            int N = (int)(loopSec * R);
            var d = new float[N + R];
            for (int bar = 0; bar < 4; bar++)
            {
                float b0 = bar * 4 * beat;
                Thump(d, b0, 78f, 50f, 0.08f, 0.22f, 1.0f, R);
                Burst(d, b0, 420f, 0.8f, 0.03f, 0.5f, r, R);
                Thump(d, b0 + 2 * beat, 78f, 50f, 0.08f, 0.22f, 0.82f, R);
                Thump(d, b0 + beat, 170f, 120f, 0.03f, 0.09f, 0.45f, R);
                Burst(d, b0 + beat, 1600f, 1.0f, 0.035f, 0.55f, r, R);
                if (bar < 3)
                {
                    Thump(d, b0 + 3 * beat, 170f, 120f, 0.03f, 0.09f, 0.5f, R);
                    Burst(d, b0 + 3 * beat, 1600f, 1.0f, 0.035f, 0.6f, r, R);
                }
                else
                {
                    float[] tf = { 176f, 152f, 130f, 112f };
                    for (int k = 0; k < 4; k++)
                        Thump(d, b0 + 3 * beat + k * beat * 0.25f, tf[k], tf[k] * 0.7f, 0.03f, 0.13f, 0.45f + 0.08f * k, R);
                }
                for (int e = 0; e < 8; e++)
                    Burst(d, b0 + e * beat * 0.5f, 6800f, 1.6f, 0.01f, e % 2 == 0 ? 0.25f : 0.15f, r, R);
            }
            var s = new float[N];
            for (int i = 0; i < N; i++) s[i] = d[i] + (i + N < d.Length ? d[i + N] : 0f);
            Normalize(s, 0.82f);
            return ToWav(s, R, loop: true);
        }

        public static AudioStreamWav BuildMusicBassLoopWav()
        {
            const int R = 22050;
            const float beat = 0.75f, loopSec = 12f;
            int N = (int)(loopSec * R);
            var s = new float[N];
            int[] roots = { 38, 38, 39, 34, 38, 38, 41, 33 };
            for (int bar = 0; bar < 4; bar++)
            {
                for (int e = 0; e < 8; e++)
                {
                    int midi = roots[bar * 2 + (e >= 4 ? 1 : 0)];
                    double f = 440.0 * Math.Pow(2.0, (midi - 69) / 12.0);
                    float at = (bar * 8 + e) * beat * 0.5f;
                    int i0 = (int)(at * R), len = (int)(0.28f * R);
                    float gain = e == 0 ? 0.8f : e % 2 == 0 ? 0.65f : 0.48f;
                    for (int k = 0; k < len; k++)
                    {
                        float t = (float)k / R;
                        float env = Math.Clamp(t / 0.008f, 0f, 1f) * MathF.Exp(-t * 6.5f);
                        float v = (float)(Math.Sin(TwoPi * f * t) + 0.45 * Math.Sin(2 * TwoPi * f * t) + 0.2 * Math.Sin(3 * TwoPi * f * t));
                        s[(i0 + k) % N] += v * env * gain * 0.35f;
                    }
                }
            }
            Normalize(s, 0.75f);
            return ToWav(s, R, loop: true);
        }

        public static AudioStreamWav BuildMusicTensionLoopWav()
        {
            const int R = 22050;
            const float loopSec = 12f;
            int N = (int)(loopSec * R);
            var s = new float[N];
            double[] notes = { 293.66, 440.0, 587.33, 622.25 };
            double[] amps = { 0.28, 0.20, 0.24, 0.18 };
            for (int i = 0; i < N; i++)
            {
                double t = (double)i / R;
                double v = 0;
                double swell = 0.65 + 0.35 * Math.Sin(TwoPi * t / 6.0);
                for (int n = 0; n < notes.Length; n++)
                {
                    double f = Math.Round(notes[n] * loopSec) / loopSec;
                    double th = TwoPi * f * t;
                    v += (Math.Sin(th) + 0.4 * Math.Sin(2 * th) + 0.18 * Math.Sin(3 * th)) * amps[n];
                }
                s[i] = (float)(v * swell);
            }
            Normalize(s, 0.7f);
            return ToWav(s, R, loop: true);
        }

        public static AudioStreamWav BuildMusicClearedStingWav()
        {
            const int R = 22050;
            var s = Buf(3.5f, R);
            double[] notes = { 73.42, 146.83, 220.0, 293.66, 174.61, 185.0 };
            for (int i = 0; i < s.Length; i++)
            {
                double t = (double)i / R;
                double x = Math.Clamp((t - 1.0) / 0.12, 0.0, 1.0);
                double env = Math.Clamp(t / 0.15, 0.0, 1.0) * Math.Clamp((3.2 - t) / 1.2, 0.0, 1.0);
                double v = 0;
                for (int n = 0; n < notes.Length; n++)
                {
                    double gate = n == 4 ? 1.0 - x : n == 5 ? x : 1.0;
                    double th = TwoPi * notes[n] * t;
                    v += (Math.Sin(th) + 0.45 * Math.Sin(2 * th) + 0.2 * Math.Sin(3 * th)) * gate * 0.25;
                }
                s[i] = (float)(v * env);
            }
            Chime(s, 1.0f, 587.33f, 0.8f, new[] { 1f, 2f, 3.01f }, new[] { 1f, 0.4f, 0.2f }, 0.45f, R);
            Normalize(s, 0.72f);
            return ToWav(s, R);
        }

        public static AudioStreamWav BuildMenuWaltzLoopWav()
        {
            const int R = 22050;
            float beat = 60f / 84f;
            const int bars = 8;
            int N = (int)Math.Round(bars * 3 * beat * R);
            var s = new float[N];
            int[] bass = { 45, 45, 50, 40, 45, 41, 50, 40 };
            int[][] chords =
            {
                new[] { 57, 60, 64 }, new[] { 57, 60, 64 }, new[] { 57, 62, 65 }, new[] { 56, 59, 62 },
                new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 57, 62, 65 }, new[] { 56, 59, 64 }
            };
            int[] mel = { 76, 72, 69, 74, 77, 76, 74, 71 };
            for (int b = 0; b < bars; b++)
            {
                float t0 = b * 3 * beat;
                AddPianoNote(s, R, N, t0, bass[b], 1.1f * beat, 0.45f);
                foreach (int ch in chords[b])
                {
                    AddPianoNote(s, R, N, t0 + beat, ch, 0.7f * beat, 0.15f);
                    AddPianoNote(s, R, N, t0 + 2 * beat, ch, 0.7f * beat, 0.12f);
                }
                AddPianoNote(s, R, N, t0, mel[b], 2.2f * beat, 0.38f);
            }
            Normalize(s, 0.65f);
            return ToWav(s, R, loop: true);
        }

        private static void AddPianoNote(float[] buf, int rate, int loopLen, float at, int midi, float dur, float gain)
        {
            float f = 440f * MathF.Pow(2f, (midi - 69) / 12f);
            int i0 = (int)Math.Round(at * rate);
            int n = (int)Math.Round((dur + 0.45f) * rate);
            for (int k = 0; k < n; k++)
            {
                float t = (float)k / rate;
                float env = Math.Clamp(t / 0.005f, 0f, 1f) * MathF.Exp(-t * 2.2f) * (t > dur ? MathF.Exp(-(t - dur) / 0.08f) : 1f);
                float w = TwoPi * f * t;
                float v = MathF.Sin(w) + 0.45f * MathF.Sin(2f * w) * MathF.Exp(-t * 3f) + 0.22f * MathF.Sin(3f * w) * MathF.Exp(-t * 5f);
                buf[(i0 + k) % loopLen] += v * env * gain;
            }
        }
    }
}
