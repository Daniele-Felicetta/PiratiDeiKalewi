using System;
using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes;

namespace DesertPrototype
{
    /// <summary>The engraved icons of the grimoire nodes, drawn from signed distances as in Unity's GrimoireIcons.</summary>
    internal static class GrimoireArt
    {
        // The shapes below are Unity's, verbatim: these two stand in for the names they use.
        private readonly struct Vector2
        {
            public readonly float x, y;
            public Vector2(float x, float y) { this.x = x; this.y = y; }
            public float magnitude => MathF.Sqrt(x * x + y * y);
            public float sqrMagnitude => x * x + y * y;
            public static Vector2 zero => new Vector2(0f, 0f);
            public static float Dot(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;
            public static Vector2 Max(Vector2 a, Vector2 b) => new Vector2(MathF.Max(a.x, b.x), MathF.Max(a.y, b.y));
            public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
            public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
            public static Vector2 operator *(Vector2 a, float k) => new Vector2(a.x * k, a.y * k);
            public static Vector2 operator /(Vector2 a, float k) => new Vector2(a.x / k, a.y / k);
        }

        private static class Mathf
        {
            public const float PI = MathF.PI, Rad2Deg = 180f / MathF.PI, Deg2Rad = MathF.PI / 180f;
            public static float Abs(float v) => MathF.Abs(v);
            public static float Min(float a, float b) => MathF.Min(a, b);
            public static float Max(float a, float b) => MathF.Max(a, b);
            public static float Clamp01(float v) => Math.Clamp(v, 0f, 1f);
            public static float Sqrt(float v) => MathF.Sqrt(v);
            public static float Atan2(float y, float x) => MathF.Atan2(y, x);
            public static float Cos(float v) => MathF.Cos(v);
            public static float Sin(float v) => MathF.Sin(v);
            public static float Pow(float a, float b) => MathF.Pow(a, b);
            public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
            public static float DeltaAngle(float current, float target)
            {
                float d = (target - current) % 360f;
                if (d > 180f) d -= 360f;
                else if (d < -180f) d += 360f;
                return d;
            }
        }

        // ------------------------------------------------------------------ distanze con segno (negative dentro), spazio [-1,1]
        static float Circle(Vector2 p, float x, float y, float r) => (p - new Vector2(x, y)).magnitude - r;
        static float Ring(Vector2 p, float x, float y, float r, float w) => Mathf.Abs((p - new Vector2(x, y)).magnitude - r) - w;
        static float Ellipse(Vector2 p, float x, float y, float rx, float ry)
        {
            Vector2 q = new Vector2((p.x - x) / rx, (p.y - y) / ry);
            return (q.magnitude - 1f) * Mathf.Min(rx, ry);
        }
        static float Seg(Vector2 p, float ax, float ay, float bx, float by, float r)
        {
            Vector2 a = new Vector2(ax, ay), b = new Vector2(bx, by), pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-6f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude - r;
        }
        static float Box(Vector2 p, float x, float y, float hx, float hy, float rr = 0f)
        {
            Vector2 d = new Vector2(Mathf.Abs(p.x - x) - hx + rr, Mathf.Abs(p.y - y) - hy + rr);
            return Vector2.Max(d, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0f) - rr;
        }
        static float Poly(Vector2 p, params float[] xy)
        {
            int n = xy.Length / 2;
            float d = float.MaxValue; bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 vi = new Vector2(xy[i * 2], xy[i * 2 + 1]), vj = new Vector2(xy[j * 2], xy[j * 2 + 1]);
                Vector2 e = vj - vi, w = p - vi;
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Mathf.Max(1e-6f, Vector2.Dot(e, e)));
                d = Mathf.Min(d, b.sqrMagnitude);
                if ((vi.y > p.y) != (vj.y > p.y) && p.x < (vj.x - vi.x) * (p.y - vi.y) / (vj.y - vi.y) + vi.x) inside = !inside;
            }
            return (inside ? -1f : 1f) * Mathf.Sqrt(d);
        }
        /// <summary>Arco di cerchio (spessore w) tra gli angoli a0 e a1 (radianti, antiorario da +x).</summary>
        static float Arc(Vector2 p, float x, float y, float r, float a0, float a1, float w)
        {
            Vector2 q = p - new Vector2(x, y);
            float a = Mathf.Atan2(q.y, q.x);
            float mid = (a0 + a1) * 0.5f, half = Mathf.Abs(a1 - a0) * 0.5f;
            float da = Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, mid * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
            if (da <= half) return Mathf.Abs(q.magnitude - r) - w;
            Vector2 e0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r, e1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r;
            return Mathf.Min((q - e0).magnitude, (q - e1).magnitude) - w;
        }
        static float U(float a, float b) => Mathf.Min(a, b);
        static float U(params float[] v) { float m = float.MaxValue; foreach (var x in v) m = Mathf.Min(m, x); return m; }
        static float Sub(float a, float b) => Mathf.Max(a, -b);
        static Vector2 Rot(Vector2 p, float deg) { float c = Mathf.Cos(deg * Mathf.Deg2Rad), s = Mathf.Sin(deg * Mathf.Deg2Rad); return new Vector2(c * p.x + s * p.y, -s * p.x + c * p.y); }

        // ------------------------------------------------------------------ simboli
        static float Flame(Vector2 p, float sc = 1f)
        {
            p /= sc;
            float outer = U(Circle(p, 0f, -0.28f, 0.42f), Poly(p, -0.40f, -0.18f, 0.0f, 0.78f, 0.40f, -0.18f));
            float tongue = U(Circle(p, -0.02f, -0.36f, 0.2f), Poly(p, -0.2f, -0.3f, 0.06f, 0.25f, 0.2f, -0.3f));
            return Sub(outer, tongue) * sc;
        }
        static float Bolt(Vector2 p, float sc = 1f)
        {
            p /= sc;
            return Poly(p, 0.18f, 0.85f, -0.38f, 0.02f, -0.02f, 0.02f, -0.22f, -0.85f, 0.40f, 0.08f, 0.02f, 0.08f) * sc;
        }
        static float Snow(Vector2 p)
        {
            float d = float.MaxValue;
            for (int k = 0; k < 6; k++)
            {
                Vector2 q = Rot(p, k * 60f);
                d = U(d, Seg(q, 0f, 0f, 0f, 0.8f, 0.055f), Seg(q, 0f, 0.45f, 0.2f, 0.62f, 0.045f), Seg(q, 0f, 0.45f, -0.2f, 0.62f, 0.045f));
            }
            return U(d, Circle(p, 0, 0, 0.12f));
        }
        static float Drop(Vector2 p, float sc = 1f)
        {
            p /= sc;
            return U(Circle(p, 0f, -0.25f, 0.45f), Poly(p, -0.39f, -0.04f, 0f, 0.8f, 0.39f, -0.04f)) * sc;
        }
        static float Skull(Vector2 p, float sc = 1f)
        {
            p /= sc;
            float head = U(Circle(p, 0f, 0.15f, 0.58f), Box(p, 0f, -0.35f, 0.32f, 0.22f, 0.08f));
            float holes = U(Circle(p, -0.22f, 0.08f, 0.15f), Circle(p, 0.22f, 0.08f, 0.15f), Poly(p, -0.07f, -0.2f, 0f, -0.05f, 0.07f, -0.2f));
            float teeth = U(Box(p, -0.1f, -0.48f, 0.025f, 0.12f), Box(p, 0.1f, -0.48f, 0.025f, 0.12f), Box(p, 0f, -0.48f, 0.025f, 0.12f));
            return Sub(Sub(head, holes), teeth) * sc;
        }
        static float Eye(Vector2 p, float sc = 1f)
        {
            p /= sc;
            float lid = Mathf.Max(Circle(p, 0f, -0.55f, 0.85f), Circle(p, 0f, 0.55f, 0.85f));
            float white = Sub(lid, U(Circle(p, 0f, 0f, 0.26f)));
            return U(white, Circle(p, 0f, 0f, 0.13f)) * sc;
        }
        static float Bullet(Vector2 p, float x, float y, float sc, float deg = 0f)
        {
            Vector2 q = Rot(new Vector2(p.x - x, p.y - y), deg) / sc;
            return U(Box(q, 0f, -0.25f, 0.16f, 0.42f), Ellipse(q, 0f, 0.18f, 0.16f, 0.36f), Box(q, 0f, -0.7f, 0.19f, 0.05f)) * sc;
        }
        static float Hourglass(Vector2 p)
        {
            float glass = U(Poly(p, -0.45f, 0.62f, 0.45f, 0.62f, 0.06f, 0f, -0.06f, 0f), Poly(p, -0.06f, 0f, 0.06f, 0f, 0.45f, -0.62f, -0.45f, -0.62f));
            float hollow = U(Poly(p, -0.32f, 0.52f, 0.32f, 0.52f, 0.02f, 0.06f, -0.02f, 0.06f), Poly(p, -0.02f, -0.06f, 0.02f, -0.06f, 0.32f, -0.52f, -0.32f, -0.52f));
            float sand = U(Poly(p, -0.18f, -0.52f, 0.18f, -0.52f, 0f, -0.3f), Poly(p, -0.14f, 0.32f, 0.14f, 0.32f, 0f, 0.1f));
            return U(Sub(glass, hollow), sand, Box(p, 0f, 0.7f, 0.55f, 0.06f), Box(p, 0f, -0.7f, 0.55f, 0.06f));
        }
        static float Crosshair(Vector2 p) =>
            U(Ring(p, 0, 0, 0.55f, 0.055f), Seg(p, 0f, 0.25f, 0f, 0.85f, 0.05f), Seg(p, 0f, -0.25f, 0f, -0.85f, 0.05f),
              Seg(p, 0.25f, 0f, 0.85f, 0f, 0.05f), Seg(p, -0.25f, 0f, -0.85f, 0f, 0.05f), Circle(p, 0, 0, 0.07f));

        // Pirati dei Kalewi: no eye in the palm, scythe, rune or goat head
        static float PirateShape(int id, Vector2 p)
        {
            switch (id)
            {
                case 2:  // Occhio del Gabbiano: a spyglass and gull wings instead of a giant eye
                    return U(Seg(p, -0.68f, -0.28f, 0.58f, 0.24f, 0.13f), Seg(p, 0.18f, 0.08f, 0.66f, 0.28f, 0.17f),
                             Arc(p, -0.35f, 0.42f, 0.34f, 0.2f, 2.2f, 0.06f), Arc(p, 0.25f, 0.42f, 0.34f, 0.9f, 2.9f, 0.06f));
                case 4:  // Gesto Rapido: an open hand with a coin in the palm
                {
                    float palm = Box(p, 0f, -0.2f, 0.38f, 0.38f, 0.18f);
                    float fingers = U(Box(p, -0.27f, 0.38f, 0.075f, 0.28f, 0.07f), Box(p, -0.09f, 0.45f, 0.075f, 0.33f, 0.07f), Box(p, 0.09f, 0.43f, 0.075f, 0.31f, 0.07f), Box(p, 0.26f, 0.33f, 0.07f, 0.24f, 0.07f));
                    return Sub(U(palm, fingers, Seg(p, -0.32f, -0.3f, -0.66f, 0.02f, 0.085f)), Ring(p, 0f, -0.2f, 0.18f, 0.035f));
                }
                case 8:  // Saccheggio: a treasure chest
                {
                    float chest = U(Box(p, 0f, -0.30f, 0.66f, 0.34f, 0.05f), Sub(Ellipse(p, 0f, 0.10f, 0.66f, 0.46f), Box(p, 0f, -0.40f, 0.8f, 0.50f)));
                    chest = Sub(chest, U(Box(p, 0f, 0.07f, 0.8f, 0.03f), Box(p, -0.40f, 0f, 0.028f, 0.8f), Box(p, 0.40f, 0f, 0.028f, 0.8f), Box(p, 0f, -0.04f, 0.19f, 0.21f, 0.06f)));
                    return U(chest, Sub(Box(p, 0f, -0.04f, 0.13f, 0.15f, 0.05f), Circle(p, 0f, -0.02f, 0.05f)));
                }
                case 10: // Cuoio Salato: an anchor
                    return U(Ring(p, 0f, 0.66f, 0.15f, 0.055f), Seg(p, 0f, 0.50f, 0f, -0.68f, 0.075f), Seg(p, -0.34f, 0.32f, 0.34f, 0.32f, 0.06f),
                             Arc(p, 0f, -0.18f, 0.52f, -Mathf.PI * 0.92f, -Mathf.PI * 0.08f, 0.075f),
                             Poly(p, -0.76f, -0.30f, -0.48f, -0.04f, -0.32f, -0.42f), Poly(p, 0.76f, -0.30f, 0.48f, -0.04f, 0.32f, -0.42f));
                case 26: // Furia del Capitano: the captain's hat over a skull
                    return U(Sub(Skull(p - new Vector2(0f, -0.22f), 0.72f), Box(p, 0f, 0.24f, 0.7f, 0.05f)),
                             Poly(p, -0.90f, 0.30f, -0.52f, 0.48f, -0.32f, 0.80f, 0f, 0.90f, 0.32f, 0.80f, 0.52f, 0.48f, 0.90f, 0.30f, 0.34f, 0.40f, -0.34f, 0.40f));
                default: return float.NaN;
            }
        }

        static float Shape(int id, Vector2 p)
        {
            if (Edition.Pirate)
            {
                float told = PirateShape(id, p);
                if (!float.IsNaN(told)) return told;
            }
            switch (id)
            {
                // ---- Stregoneria, esterni
                case 1:  // Lingua di Serpe: serpe a S e lingua biforcuta
                {
                    float body = U(Arc(p, 0.05f, 0.28f, 0.3f, Mathf.PI * 0.1f, Mathf.PI * 1.45f, 0.1f), Arc(p, -0.05f, -0.3f, 0.3f, -Mathf.PI * 0.9f, Mathf.PI * 0.45f, 0.1f));
                    float head = Ellipse(p, 0.36f, 0.42f, 0.16f, 0.11f);
                    return U(body, head, Seg(p, 0.5f, 0.45f, 0.72f, 0.5f, 0.025f), Seg(p, 0.72f, 0.5f, 0.85f, 0.6f, 0.022f), Seg(p, 0.72f, 0.5f, 0.86f, 0.42f, 0.022f));
                }
                case 2: return U(Eye(p, 0.95f), Poly(p, 0.55f, 0.15f, 0.95f, 0.0f, 0.55f, -0.1f));       // Occhio del Corvo: occhio col becco
                case 3: return Sub(Hourglass(p), Seg(p, -0.6f, 0.3f, 0.6f, -0.25f, 0.05f));               // Clessidra Rotta
                case 4:  // Gesto Rapido: mano aperta con l'occhio nel palmo
                {
                    float palm = Box(p, 0f, -0.2f, 0.38f, 0.38f, 0.18f);
                    float fingers = U(Box(p, -0.27f, 0.38f, 0.075f, 0.28f, 0.07f), Box(p, -0.09f, 0.45f, 0.075f, 0.33f, 0.07f), Box(p, 0.09f, 0.43f, 0.075f, 0.31f, 0.07f), Box(p, 0.26f, 0.33f, 0.07f, 0.24f, 0.07f));
                    float thumb = Seg(p, -0.32f, -0.3f, -0.66f, 0.02f, 0.085f);
                    return Sub(U(palm, fingers, thumb), Sub(Eye(p - new Vector2(0f, -0.2f), 0.42f), Circle(p, 0f, -0.2f, 0.04f)));
                }
                case 5: return Sub(Circle(p, 0f, 0f, 0.7f), Circle(p, 0.32f, 0.12f, 0.62f));              // Luna Calante
                case 6:  // Radici Cave: albero con chioma di rami e radici
                {
                    float trunk = Poly(p, -0.12f, -0.55f, 0.12f, -0.55f, 0.08f, 0.15f, -0.08f, 0.15f);
                    float br = U(Seg(p, 0f, 0.1f, -0.5f, 0.55f, 0.06f), Seg(p, 0f, 0.1f, 0.5f, 0.55f, 0.06f), Seg(p, 0f, 0.15f, 0f, 0.75f, 0.06f), Seg(p, -0.25f, 0.33f, -0.22f, 0.7f, 0.045f), Seg(p, 0.25f, 0.33f, 0.24f, 0.7f, 0.045f));
                    float roots = U(Seg(p, 0f, -0.5f, -0.55f, -0.75f, 0.05f), Seg(p, 0f, -0.5f, 0.55f, -0.75f, 0.05f), Seg(p, 0f, -0.5f, 0f, -0.82f, 0.05f));
                    return Sub(U(trunk, br, roots), Ellipse(p, 0f, -0.15f, 0.05f, 0.12f));
                }
                case 7: return U(Drop(p, 0.85f), Sub(Ring(p, 0f, -0.2f, 0.62f, 0.05f), Box(p, 0f, 0.3f, 0.3f, 0.4f)));   // Patto di Sangue: goccia nel cerchio
                case 8:  // Mietitura: falce
                    return U(Seg(p, -0.45f, -0.8f, 0.2f, 0.65f, 0.06f), Sub(Arc(p, 0.05f, 0.25f, 0.55f, Mathf.PI * 0.08f, Mathf.PI * 0.95f, 0.1f), Circle(p, 0.08f, 0.1f, 0.42f)));
                case 9:  // Eco del Rito: sfera armillare
                    return U(Ring(p, 0, 0, 0.62f, 0.05f), Sub(Ellipse(p, 0, 0, 0.66f, 0.24f), Ellipse(p, 0, 0, 0.56f, 0.15f)),
                             Sub(Ellipse(Rot(p, 60f), 0, 0, 0.66f, 0.24f), Ellipse(Rot(p, 60f), 0, 0, 0.56f, 0.15f)), Circle(p, 0, 0, 0.13f), Seg(p, 0f, -0.65f, 0f, -0.9f, 0.05f), Box(p, 0f, -0.9f, 0.3f, 0.05f));
                case 10: // Pelle di Runa: runa a rombo
                    return U(Sub(Poly(p, 0f, 0.8f, 0.55f, 0f, 0f, -0.8f, -0.55f, 0f), Poly(p, 0f, 0.62f, 0.4f, 0f, 0f, -0.62f, -0.4f, 0f)), Seg(p, 0f, 0.62f, 0f, -0.62f, 0.05f), Seg(p, -0.3f, 0.15f, 0.3f, -0.15f, 0.05f));
                case 11: // Pozzo Profondo: cristallo
                    return Sub(Poly(p, 0f, 0.85f, 0.38f, 0.35f, 0.3f, -0.6f, 0f, -0.85f, -0.3f, -0.6f, -0.38f, 0.35f), U(Seg(p, 0f, 0.85f, 0f, -0.85f, 0.03f), Seg(p, -0.38f, 0.35f, 0.38f, 0.35f, 0.03f)));
                case 12: // Sorgente Nera: ampolla
                {
                    float flask = U(Circle(p, 0f, -0.3f, 0.48f), Box(p, 0f, 0.35f, 0.13f, 0.3f), Box(p, 0f, 0.68f, 0.2f, 0.06f));
                    return Sub(flask, Sub(Circle(p, 0f, -0.3f, 0.36f), Box(p, 0f, 0f, 0.6f, 0.24f)));
                }
                // ---- Stregoneria, interni e supremo
                case 20: return Flame(p);
                case 21: return Bolt(p);
                case 22: return Snow(p);
                case 23: return U(Sub(Drop(p, 0.75f), Drop(p - new Vector2(0.08f, -0.05f), 0.32f)), Ring(p, 0f, -0.15f, 0.74f, 0.045f));
                case 24: // Passo d'Ombra: ala
                {
                    float wing = Poly(p, -0.75f, -0.3f, -0.4f, 0.55f, 0.15f, 0.8f, 0.75f, 0.55f, 0.35f, 0.3f, 0.55f, 0.05f, 0.2f, -0.05f, 0.35f, -0.35f, -0.05f, -0.3f);
                    return Sub(wing, U(Seg(p, -0.3f, 0.2f, 0.4f, 0.55f, 0.025f), Seg(p, -0.3f, 0.05f, 0.25f, 0.15f, 0.025f)));
                }
                case 25: return U(Circle(p, -0.55f, 0f, 0.13f), Arc(p, -0.55f, 0f, 0.42f, -0.9f, 0.9f, 0.06f), Arc(p, -0.55f, 0f, 0.72f, -0.75f, 0.75f, 0.06f), Arc(p, -0.55f, 0f, 1.02f, -0.6f, 0.6f, 0.06f));
                case 26: // Essenza Maledetta: testa di caprone con le corna
                {
                    float head = Poly(p, -0.32f, 0.3f, 0.32f, 0.3f, 0.2f, -0.45f, 0f, -0.75f, -0.2f, -0.45f);
                    float horns = U(Arc(p, -0.45f, 0.42f, 0.28f, -0.3f, Mathf.PI * 1.1f, 0.09f), Arc(p, 0.45f, 0.42f, 0.28f, -Mathf.PI * 0.1f, Mathf.PI * 1.3f, 0.09f));
                    float eyes = U(Poly(p, -0.24f, 0.08f, -0.06f, 0.0f, -0.2f, -0.06f), Poly(p, 0.24f, 0.08f, 0.06f, 0.0f, 0.2f, -0.06f));
                    return U(Sub(head, eyes), horns, Sub(Ring(p, 0f, -0.05f, 0.88f, 0.03f), Box(p, 0f, 0.6f, 0.5f, 0.3f)));
                }
                // ---- Arsenale, esterni
                case 30: return Crosshair(p);
                case 31: return U(Skull(p, 0.62f), Sub(Ring(p, 0, 0, 0.82f, 0.05f), U(Box(p, 0f, 0f, 0.08f, 1f), Box(p, 0f, 0f, 1f, 0.08f))));
                case 32: return U(Bullet(p, 0.1f, 0.1f, 0.9f, -45f), Seg(p, -0.6f, 0.15f, -0.25f, 0.5f, 0.04f), Seg(p, -0.45f, -0.2f, -0.1f, 0.15f, 0.04f), Seg(p, -0.25f, -0.5f, 0.1f, -0.15f, 0.04f));
                case 33: // Forza d'Impatto: stella dell'esplosione
                {
                    var xy = new float[32];
                    for (int k = 0; k < 16; k++) { float a = k * Mathf.PI / 8f, r = k % 2 == 0 ? 0.85f : 0.35f; xy[k * 2] = Mathf.Cos(a) * r; xy[k * 2 + 1] = Mathf.Sin(a) * r; }
                    return Sub(Poly(p, xy), Circle(p, 0, 0, 0.16f));
                }
                case 34: return U(Bullet(p, -0.42f, 0f, 0.7f), Bullet(p, 0f, 0.1f, 0.7f), Bullet(p, 0.42f, 0f, 0.7f));
                case 35: return U(Circle(p, -0.1f, -0.15f, 0.52f), Box(p, 0.25f, 0.42f, 0.12f, 0.1f), Seg(p, 0.3f, 0.5f, 0.55f, 0.72f, 0.035f), Circle(p, 0.62f, 0.78f, 0.1f));
                case 36: return U(Sub(Bullet(p, 0f, 0f, 0.8f), Bullet(p, 0f, 0f, 0.55f)), Arc(p, 0f, 0f, 0.78f, 0.3f, Mathf.PI * 1.6f, 0.05f), Poly(p, 0.62f, 0.62f, 0.88f, 0.38f, 0.5f, 0.3f));
                case 37: return U(Sub(Poly(p, -0.35f, 0.7f, 0.1f, 0.7f, 0.25f, -0.7f, -0.2f, -0.7f), Poly(p, -0.24f, 0.58f, 0.0f, 0.58f, 0.13f, -0.58f, -0.11f, -0.58f)), Box(p, 0.58f, 0.45f, 0.24f, 0.06f), Box(p, 0.58f, 0.45f, 0.06f, 0.24f));
                case 38: // Maneggevolezza: pistola
                    return U(Box(p, -0.05f, 0.25f, 0.62f, 0.15f, 0.04f), Poly(p, -0.38f, 0.12f, -0.08f, 0.12f, -0.2f, -0.7f, -0.55f, -0.7f), Sub(Ring(p, 0.06f, -0.05f, 0.14f, 0.035f), Box(p, 0.06f, 0.1f, 0.2f, 0.1f)));
                case 39: return U(Bullet(p, 0f, 0f, 0.62f), Arc(p, 0f, 0f, 0.75f, 0.4f, 2.7f, 0.06f), Arc(p, 0f, 0f, 0.75f, 3.54f, 5.84f, 0.06f), Poly(p, -0.62f, 0.62f, -0.82f, 0.25f, -0.4f, 0.35f), Poly(p, 0.62f, -0.62f, 0.82f, -0.25f, 0.4f, -0.35f));
                case 40: // Stabilita' Oscura: fucile con le frecce
                    return U(Box(p, 0.05f, 0.0f, 0.75f, 0.08f), Poly(p, -0.7f, 0.08f, -0.35f, 0.08f, -0.42f, -0.3f, -0.75f, -0.3f), Box(p, 0.1f, -0.15f, 0.06f, 0.15f),
                             Seg(p, 0.3f, 0.25f, 0.3f, 0.65f, 0.04f), Poly(p, 0.15f, 0.55f, 0.45f, 0.55f, 0.3f, 0.8f), Seg(p, 0.3f, -0.25f, 0.3f, -0.6f, 0.04f), Poly(p, 0.15f, -0.5f, 0.45f, -0.5f, 0.3f, -0.75f));
                case 41: return U(Hourglass(p * 1.1f) / 1.1f, Bullet(p, 0f, -0.42f, 0.32f));
                // ---- Arsenale, interni e supremo
                case 50: return U(Skull(p, 0.82f), Seg(p, -0.75f, -0.75f, -0.45f, -0.45f, 0.05f), Seg(p, 0.75f, -0.75f, 0.45f, -0.45f, 0.05f));
                case 51: return U(Drop(p, 0.9f), Drop(p - new Vector2(0.55f, -0.5f), 0.32f), Drop(p - new Vector2(-0.55f, -0.55f), 0.26f));
                case 52: return U(Flame(p, 0.85f), Bullet(p, 0f, -0.55f, 0.32f));
                case 53: return U(Skull(p - new Vector2(0f, 0.15f), 0.68f), Drop(p - new Vector2(-0.3f, -0.62f), 0.2f), Drop(p - new Vector2(0.25f, -0.7f), 0.22f));
                case 54: return U(Bolt(p - new Vector2(-0.28f, 0f), 0.78f), Bolt(p - new Vector2(0.3f, 0.05f), 0.78f));
                case 55: return Snow(p * 1.05f) / 1.05f;
                case 56: // Arma Maledetta: corona
                    return U(Poly(p, -0.7f, -0.35f, -0.75f, 0.45f, -0.38f, 0.1f, 0f, 0.6f, 0.38f, 0.1f, 0.75f, 0.45f, 0.7f, -0.35f), Box(p, 0f, -0.5f, 0.72f, 0.1f),
                             Circle(p, -0.75f, 0.52f, 0.09f), Circle(p, 0f, 0.68f, 0.09f), Circle(p, 0.75f, 0.52f, 0.09f));
                default: return Circle(p, 0, 0, 0.5f);
            }
        }

        // ------------------------------------------------------------------ textures
        private const int Size = 128;
        private static readonly Dictionary<int, Texture2D> Cache = new();
        private static Texture2D _glow;

        /// <summary>The icon of a node (Grimoire.Node.icon): gilded relief lit from the upper left, with a soft shadow.</summary>
        public static Texture2D Engraved(int icon)
        {
            if (!Cache.TryGetValue(icon, out Texture2D tex))
                Cache[icon] = tex = RenderEngraved(icon);
            return tex;
        }

        /// <summary>A soft round halo, tinted by whoever draws it.</summary>
        public static Texture2D Glow()
        {
            if (_glow != null) return _glow;
            const int n = 64;
            var px = new byte[n * n * 4];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x + 0.5f - n * 0.5f, y + 0.5f - n * 0.5f).magnitude / (n * 0.5f);
                    float a = Mathf.Clamp01(1f - r);
                    Put(px, n, x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
                }
            return _glow = ImageTexture.CreateFromImage(Image.CreateFromData(n, n, false, Image.Format.Rgba8, px));
        }

        // rows are counted from the bottom, as the shapes are
        private static void Put(byte[] px, int size, int x, int y, Color c)
        {
            int at = ((size - 1 - y) * size + x) * 4;
            px[at] = (byte)(Mathf.Clamp01(c.R) * 255f);
            px[at + 1] = (byte)(Mathf.Clamp01(c.G) * 255f);
            px[at + 2] = (byte)(Mathf.Clamp01(c.B) * 255f);
            px[at + 3] = (byte)(Mathf.Clamp01(c.A) * 255f);
        }

        private static float Grain(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFF) / 255f;
            }
        }

        private static Texture2D RenderEngraved(int icon)
        {
            const int wide = Size + 2;                       // a pixel more on each side for the gradient
            float pix = 2f / Size * 1.08f;
            var d = new float[wide * wide];
            for (int y = 0; y < wide; y++)
                for (int x = 0; x < wide; x++)
                    d[y * wide + x] = Shape(icon, new Vector2((x - 1 + 0.5f) / Size * 2f - 1f, (y - 1 + 0.5f) / Size * 2f - 1f) * 1.08f);
            float Dist(int x, int y) => x < 0 || y < 0 || x >= Size || y >= Size ? 1f : d[(y + 1) * wide + (x + 1)];

            Vector3 light = new Vector3(-0.55f, 0.66f, 0.52f).Normalized();
            Vector3 half = (light + new Vector3(0f, 0f, 1f)).Normalized();
            Color low = new Color(0.50f, 0.29f, 0.11f), high = new Color(0.98f, 0.80f, 0.50f), shade = new Color(0.03f, 0.008f, 0.006f);
            const float bevel = 0.085f;
            var px = new byte[Size * Size * 4];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float dc = Dist(x, y);
                    float cover = Mathf.Clamp01(0.5f - dc / pix);
                    float shadow = (1f - cover) * Mathf.Clamp01(0.5f - Dist(x - 2, y + 3) / (pix * 4.5f)) * 0.7f;
                    float alpha = cover + shadow;
                    if (alpha <= 0.002f) continue;
                    Color col = shade;
                    if (cover > 0f)
                    {
                        var g = new Vector2(Dist(x + 1, y) - Dist(x - 1, y), Dist(x, y + 1) - Dist(x, y - 1));
                        float length = g.magnitude;
                        g = length > 1e-5f ? g / length : Vector2.zero;
                        float t = Mathf.Clamp01(-dc / bevel);
                        float slope = 1f - t;
                        slope *= slope * 1.8f;
                        Vector3 normal = new Vector3(g.x * slope, g.y * slope, 1f).Normalized();
                        float diffuse = Mathf.Clamp01(normal.Dot(light));
                        float spec = Mathf.Pow(Mathf.Clamp01(normal.Dot(half)), 26f) * 0.85f * (1f - 0.5f * t);
                        Color albedo = low.Lerp(high, Mathf.Clamp01((y + 0.5f) / Size * 1.1f) * 0.9f);
                        float rim = Mathf.Lerp(0.5f, 1f, t / 0.18f);
                        col = albedo * ((0.30f + 0.95f * diffuse) * (0.92f + 0.16f * Grain(x, y)) * rim) + new Color(1f, 0.92f, 0.75f) * spec;
                        if (shadow > 0f) col = (col * cover + shade * shadow) / alpha;
                    }
                    col.A = alpha;
                    Put(px, Size, x, y, col);
                }
            Image image = Image.CreateFromData(Size, Size, false, Image.Format.Rgba8, px);
            image.GenerateMipmaps();
            return ImageTexture.CreateFromImage(image);
        }
    }

    /// <summary>One grimoire as its plate (Unity's GrimoireUI): the nodes sit in the plate's hollows, engraved by whether they
    /// are owned, offered or shut, with the veins lit between them. A click picks a node.</summary>
    public partial class DesertGrimoireView : Control, IPadTarget
    {
        private readonly Dictionary<Grimoire.Book, Texture2D> _pictures = new();
        private readonly Grimoire.Lock[] _status = new Grimoire.Lock[Grimoire.Count];
        private List<GrimoirePlateData> _plates;
        private Grimoire.Book _book;
        private int _selected, _active = -1;
        private double _time;

        public Action<int> Picked { get; set; }
        /// <summary>A pad on the chosen node: do what the card's button does.</summary>
        public Action Activated { get; set; }

        public DesertGrimoireView()
        {
            MouseFilter = MouseFilterEnum.Stop;
            MouseDefaultCursorShape = CursorShape.PointingHand;
            TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        }

        public void Present(Grimoire.Book book, int selected, int active, Func<int, Grimoire.Lock> status)
        {
            _book = book;
            _selected = selected;
            _active = active;
            for (int i = 0; i < Grimoire.Count; i++) _status[i] = status(i);
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree()) return;
            _time += delta;
            QueueRedraw();   // the chosen node's ring breathes
        }

        /// <summary>Where this edition's plates are: the maintainer's two grimoires, or the pirates' two sea charts
        /// (painted by modelli/pirati/paint_plates.py).</summary>
        public static string Plates => Edition.Pirate ? "res://PirateArt/Grimori/" : "res://assets/Grimori/";

        private GrimoirePlateData Plate()
        {
            _plates ??= AssetLoader.LoadGrimoirePlates(Plates + "tavole.json");
            string key = _book == Grimoire.Book.Stregoneria ? "stregoneria" : "arsenale";
            foreach (GrimoirePlateData p in _plates)
                if (p.Book == key && p.Outer.Length >= Grimoire.Outer && p.Inner.Length >= Grimoire.Inner)
                    return p;
            return null;
        }

        private Texture2D Picture(string book)
        {
            if (_pictures.TryGetValue(_book, out Texture2D tex)) return tex;
            // the plates ship as .bytes (PNG inside), so that Unity does not import them
            byte[] bytes = FileAccess.GetFileAsBytes($"{Plates}tavola_{book}.bytes");
            var image = new Image();
            if (bytes.Length > 0 && image.LoadPngFromBuffer(bytes) == Error.Ok)
            {
                image.GenerateMipmaps();
                tex = ImageTexture.CreateFromImage(image);
            }
            return _pictures[_book] = tex;
        }

        // where the plate sits in this control, and how much it is scaled
        private bool Frame(out GrimoirePlateData plate, out float scale, out Godot.Vector2 origin)
        {
            plate = Plate();
            scale = 1f;
            origin = Godot.Vector2.Zero;
            if (plate == null) return false;
            scale = MathF.Min(Size.X / plate.Width, Size.Y / plate.Height);
            origin = (Size - new Godot.Vector2(plate.Width, plate.Height) * scale) * 0.5f;
            return scale > 0f;
        }

        private static Vector3 Slot(GrimoirePlateData plate, int i) =>
            i < Grimoire.Outer ? plate.Outer[i] : i < Grimoire.Supreme ? plate.Inner[i - Grimoire.FirstInner] : plate.Center;

        private int NodeAt(Godot.Vector2 at)
        {
            if (!Frame(out GrimoirePlateData plate, out float scale, out Godot.Vector2 origin)) return -1;
            for (int i = 0; i < Grimoire.Count; i++)
            {
                Vector3 slot = Slot(plate, i);
                if (at.DistanceTo(origin + new Godot.Vector2(slot.X, slot.Y) * scale) <= slot.Z * scale * 1.15f) return i;
            }
            return -1;
        }

        public bool PadMove(Godot.Vector2 way)
        {
            int next = Towards(way);
            if (next < 0) return false;
            Picked?.Invoke(next);
            return true;
        }

        public void PadAccept() => Activated?.Invoke();

        /// <summary>The closest node from the chosen one in that direction, or -1 where the plate ends.</summary>
        private int Towards(Godot.Vector2 way)
        {
            if (!Frame(out GrimoirePlateData plate, out _, out _)) return -1;
            var from = new Godot.Vector2(Slot(plate, _selected).X, Slot(plate, _selected).Y);
            int best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < Grimoire.Count; i++)
            {
                Godot.Vector2 step = new Godot.Vector2(Slot(plate, i).X, Slot(plate, i).Y) - from;
                float along = step.Normalized().Dot(way);
                if (i == _selected || along < 0.45f) continue;
                float score = step.Length() / (along * along);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        public override void _GuiInput(InputEvent @event)
        {
            if (@event is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) return;
            int node = NodeAt(click.Position);
            if (node < 0) return;
            AcceptEvent();
            Picked?.Invoke(node);
        }

        public override string _GetTooltip(Godot.Vector2 atPosition)
        {
            int node = NodeAt(atPosition);
            return node < 0 ? "" : Grimoire.Of(_book)[node].name;
        }

        public override void _Draw()
        {
            if (!Frame(out GrimoirePlateData plate, out float scale, out Godot.Vector2 origin)) return;
            Texture2D picture = Picture(plate.Book);
            if (picture != null) DrawTextureRect(picture, new Rect2(origin, new Godot.Vector2(plate.Width, plate.Height) * scale), false);

            Godot.Vector2 At(int i) => origin + new Godot.Vector2(Slot(plate, i).X, Slot(plate, i).Y) * scale;
            float Radius(int i) => Slot(plate, i).Z * scale;
            float breathe = 0.5f + 0.5f * MathF.Sin((float)_time * 2.2f);

            // red between two of yours, amber from one of yours to one on offer
            for (int a = 0; a < Grimoire.Count; a++)
                foreach (int b in Grimoire.Neighbors(a))
                {
                    if (b < a) continue;
                    bool ownA = _status[a] == Grimoire.Lock.Posseduto, ownB = _status[b] == Grimoire.Lock.Posseduto;
                    bool freeA = _status[a] == Grimoire.Lock.Libero, freeB = _status[b] == Grimoire.Lock.Libero;
                    Color line;
                    if (ownA && ownB) line = new Color(0.98f, 0.16f, 0.10f, 0.95f);
                    else if ((ownA && freeB) || (ownB && freeA)) line = new Color(0.90f, 0.56f, 0.18f, 0.80f);
                    else continue;
                    Godot.Vector2 from = At(a), to = At(b), along = (to - from).Normalized();
                    from += along * Radius(a) * 1.2f;
                    to -= along * Radius(b) * 1.2f;
                    DrawLine(from, to, new Color(line.R, line.G, line.B, line.A * 0.28f), 13f * scale, true);
                    DrawLine(from, to, line, MathF.Max(1.5f, 4.5f * scale), true);
                }

            Grimoire.Node[] nodes = Grimoire.Of(_book);
            for (int i = 0; i < Grimoire.Count; i++)
            {
                Godot.Vector2 centre = At(i);
                float r = Radius(i);
                bool owned = _status[i] == Grimoire.Lock.Posseduto, free = _status[i] == Grimoire.Lock.Libero;
                bool supreme = i == Grimoire.Supreme;
                if (owned || free)
                {
                    Color halo = owned ? new Color(1f, 0.10f, 0.05f, 0.35f + 0.1f * breathe) : new Color(1f, 0.62f, 0.18f, 0.18f + 0.08f * breathe);
                    if (supreme) halo.A *= 0.4f;
                    DrawTextureRect(GrimoireArt.Glow(), new Rect2(centre - Godot.Vector2.One * r * 1.65f, Godot.Vector2.One * r * 3.3f), false, halo);
                }
                // the supreme node has its own emblem on the plate: it is only veiled
                if (supreme)
                    DrawCircle(centre, r, new Color(0.03f, 0.005f, 0.005f, owned ? 0f : free ? 0.25f : 0.5f));
                else
                    DrawTextureRect(GrimoireArt.Engraved(nodes[i].icon), new Rect2(centre - Godot.Vector2.One * r, Godot.Vector2.One * r * 2f), false,
                        owned ? Colors.White : free ? new Color(0.80f, 0.72f, 0.62f) : new Color(0.34f, 0.30f, 0.30f, 0.85f));

                if (i == _active) DrawArc(centre, r * 1.13f, 0f, MathF.Tau, 48, new Color(1f, 0.78f, 0.32f, 0.8f + 0.2f * breathe), MathF.Max(1.5f, r * 0.11f), true);
                else if (owned) DrawArc(centre, r * 1.13f, 0f, MathF.Tau, 48, new Color(1f, 0.20f, 0.10f, 0.8f), MathF.Max(1f, r * 0.08f), true);
                else if (free) DrawArc(centre, r * 1.13f, 0f, MathF.Tau, 48, new Color(0.88f, 0.62f, 0.26f, 0.42f), MathF.Max(1f, r * 0.08f), true);
            }
            float pulse = 0.55f + 0.35f * (0.5f + 0.5f * MathF.Sin((float)_time * 4f));
            DrawArc(At(_selected), Radius(_selected) * 1.32f, 0f, MathF.Tau, 56, new Color(1f, 0.88f, 0.55f, pulse), MathF.Max(2f, Radius(_selected) * 0.1f), true);
        }
    }
}
