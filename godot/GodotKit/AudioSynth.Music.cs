using System;
using Godot;

namespace GodotKit
{
    public partial class AudioSynth
    {
        // ==================================================================
        // Expressive Procedural Music Engine (22.05 kHz, seamless loop wrap)
        // ==================================================================
        private const int MusRate = 22050;
        private const float CombatBpm = 116f;
        private const int CombatBars = 16;

        private static float MidiHz(int midi) => 440f * MathF.Pow(2f, (midi - 69) / 12f);

        private static int CombatLoopSamples() => (int)Math.Round(CombatBars * 4f * (60f / CombatBpm) * MusRate);

        /// <summary>Karplus-Strong plucked string (acoustic lute / guitar / mandolin).</summary>
        private static void AddPluck(float[] buf, int loopLen, float at, int midi, float dur, float gain, float brightness, Random rng)
        {
            float f = MidiHz(midi);
            int period = Math.Clamp((int)MathF.Round(MusRate / f), 8, 2048);
            var ring = new float[period];
            // warm initial pluck excitation
            float lp = 0f;
            float a = Math.Clamp(brightness, 0.15f, 0.9f);
            for (int i = 0; i < period; i++)
            {
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += a * (n - lp);
                ring[i] = lp;
            }
            // remove DC
            float mean = 0f;
            for (int i = 0; i < period; i++) mean += ring[i];
            mean /= period;
            for (int i = 0; i < period; i++) ring[i] -= mean;

            int i0 = (int)Math.Round(at * MusRate);
            int total = (int)Math.Round((dur + 0.35f) * MusRate);
            float damp = Math.Clamp(0.992f + 0.005f * (1f - Math.Clamp((midi - 45) / 40f, 0f, 1f)), 0.985f, 0.997f);
            int idx = 0;
            for (int k = 0; k < total; k++)
            {
                float t = (float)k / MusRate;
                float env = t > dur ? MathF.Exp(-(t - dur) / 0.09f) : 1f;
                float v = ring[idx];
                int next = (idx + 1) % period;
                ring[idx] = 0.5f * (v + ring[next]) * damp;
                idx = next;
                buf[(i0 + k) % loopLen] += v * env * gain;
            }
        }

        /// <summary>Warm detuned concertina / accordion reed with bellows envelope and gentle vibrato.</summary>
        private static void AddConcertina(float[] buf, int loopLen, float at, int midi, float dur, float gain)
        {
            float f = MidiHz(midi);
            int i0 = (int)Math.Round(at * MusRate);
            int total = (int)Math.Round((dur + 0.22f) * MusRate);
            Biquad body = Biquad.LowPass(Math.Clamp(f * 5.2f, 900f, 4400f), 0.72f, MusRate);
            double ph1 = 0, ph2 = 0;
            for (int k = 0; k < total; k++)
            {
                float t = (float)k / MusRate;
                float atk = Math.Clamp(t / 0.032f, 0f, 1f);
                float rel = t > dur ? MathF.Exp(-(t - dur) / 0.075f) : 1f;
                float bellows = 0.90f + 0.10f * MathF.Sin(MathF.PI * Math.Clamp(t / MathF.Max(0.05f, dur), 0f, 1f));
                float vib = 1f + 0.0045f * Math.Clamp((t - 0.08f) / 0.2f, 0f, 1f) * MathF.Sin(TwoPi * 5.2f * t);
                ph1 += f * vib / MusRate;
                ph2 += f * 1.0028f * vib / MusRate;
                float w1 = TwoPi * (float)(ph1 - Math.Floor(ph1));
                float w2 = TwoPi * (float)(ph2 - Math.Floor(ph2));
                float r1 = 0.62f * MathF.Sin(w1) + 0.34f * MathF.Sin(2f * w1) + 0.22f * MathF.Sin(3f * w1) + 0.11f * MathF.Sin(4f * w1);
                float r2 = 0.52f * MathF.Sin(w2) + 0.26f * MathF.Sin(2f * w2) + 0.14f * MathF.Sin(3f * w2);
                float v = body.Run((r1 + r2) * 0.55f);
                buf[(i0 + k) % loopLen] += v * atk * rel * bellows * gain;
            }
        }

        /// <summary>Expressive bowed fiddle / string voice with smooth bow attack and vibrato.</summary>
        private static void AddFiddle(float[] buf, int loopLen, float at, int midi, float dur, float gain)
        {
            float f = MidiHz(midi);
            int i0 = (int)Math.Round(at * MusRate);
            int total = (int)Math.Round((dur + 0.28f) * MusRate);
            Biquad body = Biquad.LowPass(Math.Clamp(f * 4.5f, 1100f, 5200f), 0.85f, MusRate);
            double ph = 0;
            for (int k = 0; k < total; k++)
            {
                float t = (float)k / MusRate;
                float atk = Math.Clamp(t / 0.055f, 0f, 1f);
                float rel = t > dur ? MathF.Exp(-(t - dur) / 0.095f) : 1f;
                float vib = 1f + 0.0065f * Math.Clamp((t - 0.06f) / 0.18f, 0f, 1f) * MathF.Sin(TwoPi * 5.6f * t);
                ph += f * vib / MusRate;
                float w = TwoPi * (float)(ph - Math.Floor(ph));
                float raw = 0.58f * MathF.Sin(w) + 0.36f * MathF.Sin(2f * w) + 0.24f * MathF.Sin(3f * w)
                    + 0.15f * MathF.Sin(4f * w) + 0.09f * MathF.Sin(5f * w);
                float v = body.Run(raw);
                buf[(i0 + k) % loopLen] += v * atk * rel * gain;
            }
        }

        /// <summary>Warm brass horn voice for boarding accents, boss ostinatos and victory fanfares.</summary>
        private static void AddBrass(float[] buf, int loopLen, float at, int midi, float dur, float gain)
        {
            float f = MidiHz(midi);
            int i0 = (int)Math.Round(at * MusRate);
            int total = (int)Math.Round((dur + 0.25f) * MusRate);
            Biquad lp = Biquad.LowPass(Math.Clamp(f * 5.8f, 650f, 3400f), 0.9f, MusRate);
            double ph = 0;
            for (int k = 0; k < total; k++)
            {
                float t = (float)k / MusRate;
                float atk = Math.Clamp(t / 0.045f, 0f, 1f);
                float rel = t > dur ? MathF.Exp(-(t - dur) / 0.09f) : 1f;
                float brassiness = 0.45f + 0.55f * Math.Clamp(t / 0.12f, 0f, 1f);
                ph += f / MusRate;
                float w = TwoPi * (float)(ph - Math.Floor(ph));
                float raw = 0.60f * MathF.Sin(w)
                    + (0.42f * brassiness) * MathF.Sin(2f * w)
                    + (0.28f * brassiness) * MathF.Sin(3f * w)
                    + (0.16f * brassiness) * MathF.Sin(4f * w)
                    + (0.09f * brassiness) * MathF.Sin(5f * w);
                float v = lp.Run(raw);
                buf[(i0 + k) % loopLen] += v * atk * rel * gain;
            }
        }

        /// <summary>Warm plucked upright / acoustic bass.</summary>
        private static void AddBassNote(float[] buf, int loopLen, float at, int midi, float dur, float gain)
        {
            float f = MidiHz(midi);
            int i0 = (int)Math.Round(at * MusRate);
            int total = (int)Math.Round((dur + 0.18f) * MusRate);
            for (int k = 0; k < total; k++)
            {
                float t = (float)k / MusRate;
                float atk = Math.Clamp(t / 0.010f, 0f, 1f);
                float dec = MathF.Exp(-t * 3.4f);
                float rel = t > dur ? MathF.Exp(-(t - dur) / 0.06f) : 1f;
                float w = TwoPi * f * t;
                float v = 0.78f * MathF.Sin(w) + 0.34f * MathF.Sin(2f * w) * MathF.Exp(-t * 4f) + 0.14f * MathF.Sin(3f * w) * MathF.Exp(-t * 7f);
                buf[(i0 + k) % loopLen] += v * atk * dec * rel * gain;
            }
        }

        /// <summary>4-tap warm low-pass filtered hall tail wrapped cleanly around a loop buffer.</summary>
        private static void ApplyWarmHall(float[] s, float wet = 0.22f, bool wrap = true)
        {
            int n = s.Length;
            int[] taps = { (int)(0.067f * MusRate), (int)(0.113f * MusRate), (int)(0.173f * MusRate), (int)(0.241f * MusRate) };
            float[] gains = { 0.42f, 0.30f, 0.20f, 0.12f };
            var tail = new float[n];
            Biquad lp = Biquad.LowPass(2400f, 0.7f, MusRate);
            for (int i = 0; i < n; i++)
            {
                float sum = 0f;
                for (int t = 0; t < taps.Length; t++)
                {
                    int src = i - taps[t];
                    if (wrap) src = (src % n + n) % n;
                    else if (src < 0) continue;
                    sum += s[src] * gains[t];
                }
                tail[i] = lp.Run(sum);
            }
            for (int i = 0; i < n; i++) s[i] += tail[i] * wet;
        }

        // ==================================================================
        // 1. Menu Music — "Valzer dei Kalewi" (Pirate 32-bar 3/4) / Classic Waltz
        // ==================================================================
        public static AudioStreamWav BuildMenuWaltzLoopWav(bool pirate = false)
        {
            if (!pirate) return BuildClassicMenuWaltz();

            float beat = 60f / 108f; // brisk 3/4 seafaring waltz
            const int bars = 32;
            int n = (int)Math.Round(bars * 3f * beat * MusRate);
            var s = new float[n];
            var rng = new Random(1707);

            // Harmonic progression (32 bars in D minor Dorian: A - A' - B - C)
            int[] bass =
            {
                // A (bars 0..7): Dm - Dm - C - Dm | Bb - F - Gm - A7
                38, 38, 36, 38, 34, 41, 43, 45,
                // A' (bars 8..15): Dm - C - Bb - Am | Gm - Dm - A7 - Dm
                38, 36, 34, 45, 43, 38, 45, 38,
                // B (bars 16..23): F - C - Gm - Dm | Bb - F - C - A7
                41, 36, 43, 38, 34, 41, 36, 45,
                // C (bars 24..31): Dm - C - Bb - A7 | Gm - A7 - Dm - Dm
                38, 36, 34, 45, 43, 45, 38, 38
            };
            int[][] chords =
            {
                new[] { 50, 53, 57 }, new[] { 50, 53, 57 }, new[] { 48, 52, 55 }, new[] { 50, 53, 57 },
                new[] { 46, 50, 53 }, new[] { 48, 53, 57 }, new[] { 43, 46, 50 }, new[] { 45, 49, 55 },

                new[] { 50, 53, 57 }, new[] { 48, 52, 55 }, new[] { 46, 50, 53 }, new[] { 45, 48, 52 },
                new[] { 43, 46, 50 }, new[] { 50, 53, 57 }, new[] { 45, 49, 55 }, new[] { 50, 53, 57 },

                new[] { 53, 57, 60 }, new[] { 48, 52, 55 }, new[] { 43, 46, 50 }, new[] { 50, 53, 57 },
                new[] { 46, 50, 53 }, new[] { 53, 57, 60 }, new[] { 48, 52, 55 }, new[] { 45, 49, 55 },

                new[] { 50, 53, 57 }, new[] { 48, 52, 55 }, new[] { 46, 50, 53 }, new[] { 45, 49, 55 },
                new[] { 43, 46, 50 }, new[] { 45, 49, 55 }, new[] { 50, 53, 57 }, new[] { 50, 53, 57 }
            };

            // Expressive 3-beat phrases (beat 0, beat 1.5 or 1, beat 2) — 0 means rest/tie
            int[][] mel =
            {
                // A
                new[] { 62, 65, 69 }, new[] { 69, 67, 65 }, new[] { 64, 67, 64 }, new[] { 62, 0, 57 },
                new[] { 65, 69, 65 }, new[] { 64, 60, 65 }, new[] { 67, 65, 62 }, new[] { 64, 0, 61 },
                // A'
                new[] { 62, 65, 69 }, new[] { 72, 71, 67 }, new[] { 69, 65, 62 }, new[] { 64, 69, 64 },
                new[] { 67, 65, 64 }, new[] { 62, 65, 69 }, new[] { 64, 61, 64 }, new[] { 62, 0, 0 },
                // B (soaring sea-shanty lift)
                new[] { 69, 72, 74 }, new[] { 72, 67, 64 }, new[] { 67, 70, 69 }, new[] { 69, 65, 62 },
                new[] { 70, 69, 65 }, new[] { 69, 72, 69 }, new[] { 67, 72, 67 }, new[] { 69, 67, 64 },
                // C (grand return)
                new[] { 74, 72, 69 }, new[] { 72, 67, 64 }, new[] { 69, 65, 62 }, new[] { 64, 69, 61 },
                new[] { 67, 69, 70 }, new[] { 69, 64, 61 }, new[] { 62, 65, 69 }, new[] { 62, 0, 0 }
            };

            var drumTmp = new float[n + MusRate];
            for (int b = 0; b < bars; b++)
            {
                float t0 = b * 3f * beat;
                // Bass + soft deck drum pulse on beat 1
                AddBassNote(s, n, t0, bass[b], 1.55f * beat, 0.38f);
                Thump(drumTmp, t0, 74f, 46f, 0.07f, 0.22f, b % 4 == 0 ? 0.24f : 0.16f, MusRate);
                if (b >= 8) Burst(drumTmp, t0 + 2f * beat, 5200f, 1.5f, 0.015f, 0.07f, rng, MusRate);

                // Karplus-Strong lute arpeggio across the 3 beats
                int[] ch = chords[b];
                AddPluck(s, n, t0, ch[0] - 12, 1.1f * beat, 0.14f, 0.45f, rng);
                AddPluck(s, n, t0 + beat, ch[1], 0.9f * beat, 0.13f, 0.55f, rng);
                AddPluck(s, n, t0 + 1.5f * beat, ch[2], 0.8f * beat, 0.11f, 0.60f, rng);
                AddPluck(s, n, t0 + 2f * beat, ch[0] + 12, 0.9f * beat, 0.12f, 0.50f, rng);

                // Soft concertina backing chord on beats 2 & 3
                foreach (int note in ch)
                {
                    AddConcertina(s, n, t0 + beat, note, 0.62f * beat, 0.055f);
                    AddConcertina(s, n, t0 + 2f * beat, note, 0.55f * beat, 0.045f);
                }

                // Lead melody: concertina in A/C, fiddle in B, duet in A'/C
                int[] m = mel[b];
                for (int step = 0; step < 3; step++)
                {
                    int note = m[step];
                    if (note <= 0) continue;
                    float dur = (step == 0 && m[1] == 0) ? 1.85f * beat : (step == 1 && m[2] == 0) ? 1.4f * beat : 0.92f * beat;
                    float at = t0 + step * beat;
                    if (b < 16 || b >= 24)
                        AddConcertina(s, n, at, note, dur, 0.24f);
                    if (b >= 16)
                        AddFiddle(s, n, at, note + (b >= 24 && step == 0 ? 0 : 0), dur, b < 24 ? 0.28f : 0.17f);
                    else if (b >= 8 && step == 0)
                        AddFiddle(s, n, at, note + 12, dur * 1.1f, 0.09f);
                }

                // Warm low brass swell in Section C climax
                if (b >= 24 && b <= 29 && b % 2 == 0)
                    AddBrass(s, n, t0, bass[b] + 12, 2.6f * beat, 0.13f);
            }
            for (int i = 0; i < n; i++) s[i] += drumTmp[i] + (i + n < drumTmp.Length ? drumTmp[i + n] : 0f);
            ApplyWarmHall(s, 0.24f, wrap: true);
            Normalize(s, 0.68f);
            return ToWav(s, MusRate, loop: true);
        }

        private static AudioStreamWav BuildClassicMenuWaltz()
        {
            float beat = 60f / 84f;
            const int bars = 16;
            int n = (int)Math.Round(bars * 3f * beat * MusRate);
            var s = new float[n];
            var rng = new Random(901);
            int[] bass = { 45, 45, 50, 40, 45, 41, 50, 40, 48, 43, 45, 40, 41, 43, 50, 40 };
            int[][] chords =
            {
                new[] { 57, 60, 64 }, new[] { 57, 60, 64 }, new[] { 57, 62, 65 }, new[] { 56, 59, 62 },
                new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 57, 62, 65 }, new[] { 56, 59, 64 },
                new[] { 60, 64, 67 }, new[] { 55, 59, 62 }, new[] { 57, 60, 64 }, new[] { 56, 59, 64 },
                new[] { 53, 57, 60 }, new[] { 55, 59, 62 }, new[] { 57, 62, 65 }, new[] { 56, 59, 64 }
            };
            int[] mel = { 76, 72, 69, 74, 77, 76, 74, 71, 79, 76, 72, 74, 76, 74, 72, 71 };
            int[] mel2 = { 72, 76, 74, 71, 76, 72, 69, 68, 76, 74, 76, 71, 72, 71, 69, 68 };
            for (int b = 0; b < bars; b++)
            {
                float t0 = b * 3f * beat;
                AddBassNote(s, n, t0, bass[b], 1.3f * beat, 0.34f);
                foreach (int ch in chords[b])
                {
                    AddPluck(s, n, t0 + beat, ch, 0.85f * beat, 0.12f, 0.4f, rng);
                    AddPluck(s, n, t0 + 2f * beat, ch, 0.85f * beat, 0.09f, 0.35f, rng);
                }
                AddFiddle(s, n, t0, mel[b], 1.75f * beat, 0.25f);
                AddFiddle(s, n, t0 + 2f * beat, mel2[b], 0.95f * beat, 0.18f);
            }
            ApplyWarmHall(s, 0.28f, wrap: true);
            Normalize(s, 0.65f);
            return ToWav(s, MusRate, loop: true);
        }

        // ==================================================================
        // 2. Exploration Music — "Vento sulle Dune" (16 bars @ 88 BPM, ~43.6s)
        // ==================================================================
        public static AudioStreamWav BuildMusicExploreLoopWav(bool pirate = false)
        {
            float beat = 60f / 88f;
            const int bars = 16;
            int n = (int)Math.Round(bars * 4f * beat * MusRate);
            var s = new float[n];
            var rng = new Random(pirate ? 2027 : 2029);

            // Spacious D Dorian progression
            int[] roots = { 38, 38, 36, 36, 43, 43, 38, 38, 34, 34, 41, 41, 43, 45, 38, 38 };
            int[][] arps =
            {
                new[] { 50, 57, 62, 65 }, new[] { 50, 57, 64, 62 }, new[] { 48, 55, 60, 64 }, new[] { 48, 55, 62, 60 },
                new[] { 43, 50, 55, 59 }, new[] { 43, 50, 57, 55 }, new[] { 50, 57, 62, 65 }, new[] { 50, 57, 60, 57 },
                new[] { 46, 53, 58, 62 }, new[] { 46, 53, 60, 58 }, new[] { 48, 53, 57, 60 }, new[] { 48, 53, 60, 64 },
                new[] { 43, 50, 53, 58 }, new[] { 45, 52, 57, 61 }, new[] { 50, 57, 62, 65 }, new[] { 50, 57, 62, 57 }
            };
            int[] theme = { 0, 69, 67, 64, 0, 62, 65, 69, 70, 69, 65, 64, 67, 64, 62, 0 };

            var perc = new float[n + MusRate];
            for (int b = 0; b < bars; b++)
            {
                float t0 = b * 4f * beat;
                AddBassNote(s, n, t0, roots[b], 3.2f * beat, 0.30f);

                // Flowing Karplus-Strong lute arpeggios
                int[] a = arps[b];
                for (int step = 0; step < 8; step++)
                {
                    int note = a[step % 4] + (step >= 4 && step % 2 == 1 ? 12 : 0);
                    float gain = step % 2 == 0 ? 0.14f : 0.09f;
                    AddPluck(s, n, t0 + step * 0.5f * beat, note, 1.15f * beat, gain, 0.42f, rng);
                }

                // Airy melody swells (concertina / fiddle)
                if (theme[b] > 0)
                {
                    if (pirate && b % 2 == 1)
                        AddConcertina(s, n, t0 + 0.5f * beat, theme[b], 2.6f * beat, 0.16f);
                    else
                        AddFiddle(s, n, t0 + 0.5f * beat, theme[b], 2.8f * beat, 0.17f);
                }

                // Very light desert shaker pulse
                for (int e = 0; e < 8; e++)
                    Burst(perc, t0 + e * 0.5f * beat, 5600f, 1.8f, 0.014f, e % 2 == 0 ? 0.055f : 0.03f, rng, MusRate);
            }
            for (int i = 0; i < n; i++) s[i] += perc[i] + (i + n < perc.Length ? perc[i + n] : 0f);
            ApplyWarmHall(s, 0.30f, wrap: true);
            Normalize(s, 0.58f);
            return ToWav(s, MusRate, loop: true);
        }

        // ==================================================================
        // 3. Synchronized 4-Layer Combat Suite — "Arrembaggio!" (16 bars @ 116 BPM)
        // ==================================================================
        public static AudioStreamWav BuildMusicDrumsLoopWav(bool pirate = true)
        {
            float beat = 60f / CombatBpm;
            int n = CombatLoopSamples();
            var d = new float[n + MusRate];
            var rng = new Random(7301);

            for (int bar = 0; bar < CombatBars; bar++)
            {
                float b0 = bar * 4f * beat;
                // Driving pirate deck kick (1, 2.5, 3)
                Thump(d, b0, 88f, 44f, 0.075f, 0.22f, 1.0f, MusRate);
                Burst(d, b0, 380f, 0.9f, 0.025f, 0.45f, rng, MusRate);
                Thump(d, b0 + 1.5f * beat, 82f, 46f, 0.06f, 0.16f, 0.65f, MusRate);
                Thump(d, b0 + 2.5f * beat, 86f, 44f, 0.07f, 0.20f, 0.85f, MusRate);

                // Snare on 2 & 4 + subtle ghost notes
                Thump(d, b0 + beat, 185f, 125f, 0.028f, 0.09f, 0.50f, MusRate);
                Burst(d, b0 + beat, 1850f, 1.0f, 0.042f, 0.62f, rng, MusRate);
                Burst(d, b0 + 1.75f * beat, 2200f, 1.2f, 0.02f, 0.18f, rng, MusRate);

                if (bar % 4 != 3)
                {
                    Thump(d, b0 + 3f * beat, 185f, 125f, 0.028f, 0.09f, 0.55f, MusRate);
                    Burst(d, b0 + 3f * beat, 1850f, 1.0f, 0.045f, 0.66f, rng, MusRate);
                    if (bar % 2 == 1)
                        Thump(d, b0 + 3.5f * beat, 124f, 88f, 0.04f, 0.12f, 0.55f, MusRate);
                }
                else
                {
                    // Dramatic deck tom fill every 4th bar
                    float[] toms = bar == CombatBars - 1
                        ? new[] { 196f, 174f, 152f, 134f, 118f, 98f }
                        : new[] { 176f, 152f, 132f, 112f };
                    for (int k = 0; k < toms.Length; k++)
                    {
                        float at = b0 + 2.75f * beat + k * (1.25f * beat / toms.Length);
                        Thump(d, at, toms[k], toms[k] * 0.68f, 0.03f, 0.14f, 0.55f + 0.07f * k, MusRate);
                    }
                }

                // Brisk 8th-note shaker / rigging percussion
                for (int e = 0; e < 8; e++)
                    Burst(d, b0 + e * 0.5f * beat, 6400f, 1.7f, 0.012f, e % 2 == 0 ? 0.24f : 0.13f, rng, MusRate);
            }

            var s = new float[n];
            for (int i = 0; i < n; i++) s[i] = d[i] + (i + n < d.Length ? d[i + n] : 0f);
            Normalize(s, 0.80f);
            return ToWav(s, MusRate, loop: true);
        }

        public static AudioStreamWav BuildMusicBassLoopWav(bool pirate = true)
        {
            float beat = 60f / CombatBpm;
            int n = CombatLoopSamples();
            var s = new float[n];
            var rng = new Random(7302);

            // 16-bar D minor pirate progression: Dm - Dm - Bb - C | Gm - Dm - A7 - Dm (x2)
            int[] roots = { 38, 38, 34, 36, 43, 38, 45, 38, 38, 36, 34, 36, 43, 41, 45, 38 };
            for (int bar = 0; bar < CombatBars; bar++)
            {
                float b0 = bar * 4f * beat;
                int root = roots[bar];
                // Syncopated driving bass pattern (1, 1.5, 2.5, 3, 3.5)
                float[] hits = { 0f, 0.5f, 1.5f, 2f, 2.5f, 3.5f };
                int[] offsets = { 0, 0, 7, 12, 0, 7 };
                for (int h = 0; h < hits.Length; h++)
                {
                    float at = b0 + hits[h] * beat;
                    float g = h == 0 ? 0.50f : h == 3 ? 0.42f : 0.34f;
                    AddBassNote(s, n, at, root + offsets[h], 0.42f * beat, g);
                }
                // Offbeat rhythmic lute chops
                if (pirate)
                {
                    int third = (root == 34 || root == 36 || root == 41) ? 4 : 3;
                    for (int e = 0; e < 4; e++)
                    {
                        float at = b0 + (e + 0.5f) * beat;
                        AddPluck(s, n, at, root + 12, 0.22f * beat, 0.14f, 0.7f, rng);
                        AddPluck(s, n, at, root + 12 + third, 0.22f * beat, 0.12f, 0.75f, rng);
                        AddPluck(s, n, at, root + 19, 0.22f * beat, 0.11f, 0.75f, rng);
                    }
                }
            }
            ApplyWarmHall(s, 0.14f, wrap: true);
            Normalize(s, 0.74f);
            return ToWav(s, MusRate, loop: true);
        }

        public static AudioStreamWav BuildMusicTensionLoopWav(bool pirate = true)
        {
            float beat = 60f / CombatBpm;
            int n = CombatLoopSamples();
            var s = new float[n];

            // Energetic pirate boarding melody (fiddle + concertina) in D minor
            int[][] phrases =
            {
                // First 8 bars
                new[] { 62, 65, 69, 69, 67, 65, 64, 62 },
                new[] { 65, 69, 74, 72, 69, 67, 65, 0 },
                new[] { 70, 70, 69, 65, 62, 65, 69, 70 },
                new[] { 72, 72, 67, 64, 67, 72, 74, 0 },
                new[] { 67, 70, 74, 72, 70, 69, 67, 65 },
                new[] { 69, 65, 62, 65, 69, 72, 69, 0 },
                new[] { 69, 67, 64, 61, 64, 67, 69, 73 },
                new[] { 74, 0, 69, 65, 62, 0, 0, 0 },
                // Second 8 bars (climactic climb)
                new[] { 74, 74, 72, 69, 74, 76, 77, 74 },
                new[] { 72, 72, 69, 67, 72, 74, 76, 72 },
                new[] { 70, 74, 77, 74, 70, 69, 65, 69 },
                new[] { 72, 76, 79, 76, 72, 67, 72, 0 },
                new[] { 74, 70, 67, 70, 74, 77, 74, 70 },
                new[] { 72, 69, 65, 69, 72, 76, 72, 69 },
                new[] { 73, 69, 64, 69, 73, 76, 73, 69 },
                new[] { 74, 74, 69, 65, 62, 0, 0, 0 }
            };

            for (int bar = 0; bar < CombatBars; bar++)
            {
                float b0 = bar * 4f * beat;
                int[] p = phrases[bar];
                for (int e = 0; e < 8; e++)
                {
                    int note = p[e];
                    if (note <= 0) continue;
                    float dur = (e < 7 && p[e + 1] == 0) ? 0.85f * beat : 0.44f * beat;
                    float at = b0 + e * 0.5f * beat;
                    AddFiddle(s, n, at, note, dur, 0.25f);
                    if (pirate && (e % 2 == 0 || bar >= 8))
                        AddConcertina(s, n, at, note - 12, dur * 0.95f, 0.14f);
                }
            }
            ApplyWarmHall(s, 0.20f, wrap: true);
            Normalize(s, 0.72f);
            return ToWav(s, MusRate, loop: true);
        }

        /// <summary>4th adaptive combat layer for Bosses and Flagship battles (sample-locked to 16 bars @ 116 BPM).</summary>
        public static AudioStreamWav BuildMusicBossLoopWav(bool pirate = true)
        {
            float beat = 60f / CombatBpm;
            int n = CombatLoopSamples();
            var s = new float[n];

            // Heavy low brass power fifths + dramatic counter-fanfare
            int[] roots = { 38, 38, 34, 36, 43, 38, 45, 38, 38, 36, 34, 36, 43, 41, 45, 38 };
            int[] calls = { 62, 65, 62, 67, 70, 69, 64, 62, 74, 72, 70, 72, 74, 77, 76, 74 };

            for (int bar = 0; bar < CombatBars; bar++)
            {
                float b0 = bar * 4f * beat;
                int r = roots[bar];
                // Heavy brass stabs on beat 1 and beat 3
                AddBrass(s, n, b0, r, 1.45f * beat, 0.34f);
                AddBrass(s, n, b0, r + 7, 1.45f * beat, 0.24f);
                AddBrass(s, n, b0 + 2f * beat, r, 0.9f * beat, 0.28f);
                AddBrass(s, n, b0 + 3f * beat, r + 12, 0.75f * beat, 0.22f);

                // Epic horn call every 2 bars
                if (bar % 2 == 0)
                {
                    AddBrass(s, n, b0 + 0.5f * beat, calls[bar], 1.3f * beat, 0.26f);
                    AddBrass(s, n, b0 + 2.5f * beat, calls[bar + 1], 1.4f * beat, 0.28f);
                }
                else if (pirate)
                {
                    AddFiddle(s, n, b0, calls[bar] + 12, 1.8f * beat, 0.14f);
                }
            }
            ApplyWarmHall(s, 0.26f, wrap: true);
            Normalize(s, 0.74f);
            return ToWav(s, MusRate, loop: true);
        }

        // ==================================================================
        // 4. Victory / Cleared Sting — Pirate Brass & Lute Fanfare / Classic Chime
        // ==================================================================
        public static AudioStreamWav BuildMusicClearedStingWav(bool pirate = false)
        {
            if (!pirate) return BuildClassicClearedSting();

            const float len = 3.2f;
            int n = (int)(len * MusRate);
            var s = new float[n];
            var rng = new Random(8801);

            // Bright D-major pirate fanfare: A4 -> D5 -> F#5 -> A5
            AddBrass(s, n, 0.04f, 57, 0.20f, 0.28f);
            AddBrass(s, n, 0.24f, 62, 0.22f, 0.32f);
            AddBrass(s, n, 0.46f, 66, 0.24f, 0.34f);
            AddBrass(s, n, 0.70f, 69, 1.35f, 0.38f);
            AddBrass(s, n, 0.70f, 50, 1.45f, 0.34f);
            AddBrass(s, n, 0.70f, 57, 1.40f, 0.26f);

            // Joyful Karplus-Strong lute D-major strum on the final chord
            int[] strum = { 50, 57, 62, 66, 69, 74 };
            for (int i = 0; i < strum.Length; i++)
                AddPluck(s, n, 0.70f + i * 0.025f, strum[i], 1.6f, 0.22f, 0.72f, rng);

            // Crisp deck drum punctuation
            Thump(s, 0.04f, 92f, 48f, 0.07f, 0.20f, 0.45f, MusRate);
            Thump(s, 0.70f, 84f, 44f, 0.08f, 0.28f, 0.65f, MusRate);

            ApplyWarmHall(s, 0.25f, wrap: false);
            Normalize(s, 0.75f);
            return ToWav(s, MusRate);
        }

        private static AudioStreamWav BuildClassicClearedSting()
        {
            var s = Buf(3.5f, MusRate);
            double[] notes = { 73.42, 146.83, 220.0, 293.66, 174.61, 185.0 };
            for (int i = 0; i < s.Length; i++)
            {
                double t = (double)i / MusRate;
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
            Chime(s, 1.0f, 587.33f, 0.8f, new[] { 1f, 2f, 3.01f }, new[] { 1f, 0.4f, 0.2f }, 0.45f, MusRate);
            Normalize(s, 0.72f);
            return ToWav(s, MusRate);
        }

        /// <summary>Soft wooden/parchment tick for menu focus hover navigation.</summary>
        public static AudioStreamWav BuildUiHoverWav()
        {
            const int rate = 22050;
            int n = (int)(0.045f * rate);
            var s = new float[n];
            var rng = new Random(551);
            Biquad bp = Biquad.BandPass(1650f, 2.2f, rate);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float env = Math.Clamp(t / 0.003f, 0f, 1f) * MathF.Exp(-t * 85f);
                float wood = MathF.Sin(TwoPi * 740f * t) * 0.45f + bp.Run((float)(rng.NextDouble() * 2.0 - 1.0)) * 0.55f;
                s[i] = wood * env;
            }
            Normalize(s, 0.38f);
            return ToWav(s, rate);
        }
    }
}
