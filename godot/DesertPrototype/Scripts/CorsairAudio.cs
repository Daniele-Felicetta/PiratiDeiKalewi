using System;
using System.Collections.Generic;
using Godot;
using GodotKit;

namespace DesertPrototype
{
    /// <summary>Short spatial cues for the pirate crew, built once and cached by the audio director.</summary>
    internal static class CorsairAudio
    {
        private readonly record struct Layer(float Start, float Length, float Gain, float Frequency,
            float Sweep = 0f, float Noise = 0f, float Roughness = 0.3f, float Attack = 0.008f, float Decay = 4f);

        private static readonly Dictionary<string, Layer[]> Cues = new(StringComparer.Ordinal)
        {
            ["corsair_ratchet"] = new Layer[]
            {
                new(0f, .10f, .46f, 960f, -300f, .55f), new(.22f, .10f, .46f, 1020f, -300f, .57f),
                new(.44f, .10f, .52f, 1090f, -300f, .62f), new(.66f, .24f, .59f, 680f, -240f, .45f)
            },
            ["corsair_shark_cry"] = new Layer[]
            {
                new(0f, .38f, .62f, 165f, -95f, .72f, .34f, .03f, 2.8f),
                new(.05f, .26f, .38f, 410f, -220f, .80f, .45f, .02f, 3.6f)
            },
            ["corsair_shout"] = new Layer[]
            {
                new(0f, .24f, .56f, 260f, -70f, .38f, .42f, .018f, 3.8f),
                new(.03f, .19f, .34f, 520f, -140f, .55f, .50f, .02f, 4.5f)
            },
            ["corsair_harpoon"] = new Layer[]
            {
                new(0f, .12f, .58f, 125f, -55f, .55f, .22f), new(.02f, .36f, .48f, 1800f, -1350f, .85f, .48f, .035f),
                new(.07f, .19f, .19f, 530f, -260f)
            },
            ["corsair_impact"] = new Layer[]
            {
                new(0f, .17f, .55f, 145f, -75f, .49f, .10f), new(.009f, .23f, .30f, 2100f, -1050f, .41f)
            },
            ["corsair_sand_breach"] = new Layer[]
            {
                new(0f, .65f, .78f, 95f, -55f, .8f, .08f, .05f, 3f),
                new(.04f, .41f, .48f, 510f, -285f, .86f, .38f, .045f)
            },
            ["corsair_fuse"] = new Layer[]
            {
                new(0f, .76f, .61f, 3100f, 1300f, .95f, .49f, .045f, .9f), new(.01f, .08f, .32f, 950f, -410f, .85f),
                new(.27f, .075f, .34f, 2900f, -1500f, .83f), new(.57f, .07f, .40f, 2500f, 1500f, .92f)
            },
            ["corsair_bomb_throw"] = new Layer[]
            {
                new(0f, .18f, .47f, 500f, -320f, .87f, .23f, .025f), new(.04f, .10f, .28f, 940f, -560f, .38f)
            },
            ["corsair_bomb_bounce"] = new Layer[]
            {
                new(0f, .15f, .60f, 275f, -130f, .58f, .22f), new(.007f, .12f, .25f, 1910f, -1200f, .38f)
            },
            ["corsair_bomb_blast"] = new Layer[]
            {
                new(0f, .2f, .84f, 300f, -230f, .82f, .34f), new(.018f, .65f, .58f, 77f, -43f, .52f, .055f, .02f)
            },
            ["corsair_keg_blast"] = new Layer[]
            {
                new(0f, .26f, .78f, 130f, -70f, .78f, .22f), new(.014f, .95f, .77f, 63f, -31f, .5f, .048f, .027f, 3f),
                new(.10f, .52f, .32f, 660f, -320f, .86f, .2f)
            },
            ["corsair_bones_down"] = new Layer[]
            {
                new(0f, .17f, .56f, 285f, -140f, .56f), new(.043f, .10f, .44f, 1210f, -535f, .39f),
                new(.105f, .14f, .36f, 850f, -430f, .53f), new(.22f, .13f, .27f, 1580f, -720f, .65f)
            },
            ["corsair_bones_up"] = new Layer[]
            {
                new(0f, .58f, .67f, 220f, 215f, .48f, .08f, .08f, 1.8f),
                new(.14f, .09f, .24f, 760f, 160f, .58f), new(.3f, .09f, .36f, 980f, 125f, .48f),
                new(.46f, .11f, .46f, 1100f, -390f, .55f)
            },
            ["corsair_board"] = new Layer[]
            {
                new(0f, .67f, .59f, 390f, -230f, .79f, .14f, .048f, 1.4f),
                new(.09f, .40f, .42f, 1220f, -680f, .66f, .31f, .06f),
                new(.23f, .10f, .27f, 1700f, -720f, .45f)
            },
            ["corsair_land"] = new Layer[]
            {
                new(0f, .31f, .75f, 104f, -54f, .6f, .09f), new(.075f, .19f, .46f, 126f, -65f, .7f, .14f),
                new(.044f, .21f, .24f, 1680f, -1100f, .57f)
            },
            ["corsair_axe"] = new Layer[]
            {
                new(0f, .08f, .47f, 780f, -280f, .32f), new(.07f, .28f, .54f, 800f, -480f, .9f, .34f, .07f)
            },
            ["corsair_macaw"] = new Layer[]
            {
                new(0f, .29f, .59f, 1100f, -490f, .27f, .32f, .028f, 2.2f),
                new(.19f, .24f, .51f, 1540f, -800f, .28f, .38f, .026f, 2.1f),
                new(.42f, .19f, .39f, 1290f, -610f, .30f, .39f, .02f)
            },
            ["corsair_haul_release"] = new Layer[]
            {
                new(0f, .18f, .56f, 180f, 100f, .54f, .12f, .025f), new(.08f, .27f, .48f, 290f, -120f, .36f, .2f, .03f)
            },
            ["corsair_haul_grab"] = new Layer[]
            {
                new(0f, .32f, .64f, 310f, -190f, .73f, .15f, .03f), new(.11f, .16f, .36f, 140f, -75f, .65f, .08f)
            }
        };

        public static IEnumerable<string> Names => Cues.Keys;

        public static AudioStreamWav Get(AudioSynth synth, string id) =>
            Cues.TryGetValue(id, out Layer[] layers) ? synth.GetOrBuild(id, () => Render(layers)) : null;

        private static AudioStreamWav Render(Layer[] layers)
        {
            const int rate = 24000;
            float duration = 0f;
            foreach (Layer layer in layers) duration = MathF.Max(duration, layer.Start + layer.Length);
            var samples = new float[(int)MathF.Ceiling(duration * rate)];
            var random = new Random(73);
            foreach (Layer layer in layers)
            {
                int start = (int)(layer.Start * rate);
                int count = (int)(layer.Length * rate);
                float filtered = 0f;
                for (int i = 0; i < count; i++)
                {
                    float t = i / (float)rate;
                    float p = t / layer.Length;
                    float phase = MathF.Tau * (layer.Frequency * t + layer.Sweep * t * p * 0.5f);
                    float white = random.NextSingle() * 2f - 1f;
                    filtered += layer.Roughness * (white - filtered);
                    float tone = MathF.Sin(phase + 0.7f * MathF.Sin(phase * 2.07f)) * (0.8f + 0.2f * MathF.Sin(t * 237f));
                    float envelope = MathF.Min(1f, t / layer.Attack) * MathF.Exp(-layer.Decay * p) * MathF.Min(1f, (1f - p) * 9f);
                    samples[start + i] += Mathf.Lerp(tone, filtered * 1.65f, layer.Noise) * layer.Gain * envelope;
                }
            }

            for (int i = 0; i < samples.Length; i++) samples[i] = MathF.Tanh(samples[i]);
            return AudioSynth.ToWav(samples, rate);
        }
    }
}
