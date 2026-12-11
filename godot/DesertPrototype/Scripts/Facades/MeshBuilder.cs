// Translated for the Godot port from the Unity edition's Scripts/Proc/MeshBuilder.cs:
// the same drawing, with the few Unity maths types it uses replaced by UnityMath.cs.
using System;
using System.Collections.Generic;
using PryingEyes.Proc;
using Material = Godot.Material;

namespace DesertPrototype.Facades
{
    /// <summary>Un'apertura (porta, arcata, finestra) vista da una faccia di muro: centro e semiluce lungo il muro, in metri.</summary>
    public struct WallHole
    {
        public float c, hw;
        public Opening o;
    }

    /// <summary>Costruisce mesh a runtime, una sottomesh per materiale. Unity: faccia anteriore = giro orario visto da
    /// davanti, normale = Cross(b-a, c-a). Tutte le funzioni prendono la direzione verso cui la faccia deve guardare e
    /// riordinano i vertici da sole. UV in metri (le texture hanno il tiling nel materiale).</summary>
    public sealed class MeshBuilder
    {
        public sealed class Sub
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
            /// <summary>Colori dei vertici: solo per i materiali che li leggono (la sabbia del deserto, QuadSmoothC); gli altri restano senza e la mesh finale li riempie di bianco.</summary>
            public readonly List<Color32> c = new List<Color32>();
        }

        readonly Dictionary<Material, Sub> subs = new Dictionary<Material, Sub>();
        readonly List<Material> order = new List<Material>();

        public Sub S(Material m)
        {
            if (!subs.TryGetValue(m, out var s)) { s = new Sub(); subs[m] = s; order.Add(m); }
            return s;
        }

        public bool Empty => order.Count == 0;

        // ---------------------------------------------------------------- primitive
        /// <summary>Quadrilatero a-b-c-d (in giro) con UV, rivolto verso 'facing'. Normale piatta.</summary>
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 facing)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);
            if (n.sqrMagnitude < 1e-12f) return;
            if (Vector3.Dot(n, facing) < 0f)
            {
                // inverto il giro: a d c b
                var tv = b; b = d; d = tv;
                var tu = ub; ub = ud; ud = tu;
                n = -n;
            }
            // Vector3.Normalize azzera anche facce valide sotto 1e-5 m² (orli e fili sottili).
            n /= Mathf.Sqrt(n.sqrMagnitude);
            var s = S(m);
            int i = s.v.Count;
            s.v.Add(a); s.v.Add(b); s.v.Add(c); s.v.Add(d);
            s.n.Add(n); s.n.Add(n); s.n.Add(n); s.n.Add(n);
            s.uv.Add(ua); s.uv.Add(ub); s.uv.Add(uc); s.uv.Add(ud);
            s.t.Add(i); s.t.Add(i + 1); s.t.Add(i + 2);
            s.t.Add(i); s.t.Add(i + 2); s.t.Add(i + 3);
        }

        /// <summary>Quadrilatero con normali per vertice (superfici curve: volte, archi). L'ordine dei vertici dev'essere
        /// gia' quello giusto: a-b-c-d visto da davanti in senso orario.</summary>
        public void QuadSmooth(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd,
                               Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);
            if (n.sqrMagnitude < 1e-12f) return;
            // l'ordine puo' essere sbagliato: lo si corregge guardando le normali date
            if (Vector3.Dot(n, na + nb + nc + nd) < 0f)
            {
                var tv = b; b = d; d = tv;
                var tn = nb; nb = nd; nd = tn;
                var tu = ub; ub = ud; ud = tu;
            }
            var s = S(m);
            int i = s.v.Count;
            s.v.Add(a); s.v.Add(b); s.v.Add(c); s.v.Add(d);
            s.n.Add(na); s.n.Add(nb); s.n.Add(nc); s.n.Add(nd);
            s.uv.Add(ua); s.uv.Add(ub); s.uv.Add(uc); s.uv.Add(ud);
            s.t.Add(i); s.t.Add(i + 1); s.t.Add(i + 2);
            s.t.Add(i); s.t.Add(i + 2); s.t.Add(i + 3);
        }

        /// <summary>Come QuadSmooth, con un colore per vertice (la tinta della regione per la sabbia accumulata contro i muri). Un materiale che usa questa funzione la usa per tutti i suoi quadri.</summary>
        public void QuadSmoothC(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd,
                                Color32 ca, Color32 cb, Color32 cc, Color32 cd)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);
            if (n.sqrMagnitude < 1e-12f) return;
            if (Vector3.Dot(n, na + nb + nc + nd) < 0f)
            {
                var tv = b; b = d; d = tv;
                var tn = nb; nb = nd; nd = tn;
                var tc = cb; cb = cd; cd = tc;
            }
            var s = S(m);
            int i = s.v.Count;
            s.v.Add(a); s.v.Add(b); s.v.Add(c); s.v.Add(d);
            s.n.Add(na); s.n.Add(nb); s.n.Add(nc); s.n.Add(nd);
            s.uv.Add(Vector2.zero); s.uv.Add(Vector2.zero); s.uv.Add(Vector2.zero); s.uv.Add(Vector2.zero);
            s.c.Add(ca); s.c.Add(cb); s.c.Add(cc); s.c.Add(cd);
            s.t.Add(i); s.t.Add(i + 1); s.t.Add(i + 2);
            s.t.Add(i); s.t.Add(i + 2); s.t.Add(i + 3);
        }

        /// <summary>UV in metri con proiezione a scatola in coordinate del mondo (come MetricUV dell'albergo).</summary>
        public static Vector2 BoxUV(Vector3 p, Vector3 n)
        {
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            if (ay >= ax && ay >= az) return new Vector2(p.x, p.z);
            if (ax >= az) return new Vector2(n.x > 0 ? p.z : -p.z, p.y);
            return new Vector2(n.z > 0 ? -p.x : p.x, p.y);
        }

        public void QuadW(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, facing) < 0f) n = -n;
            Quad(m, a, b, c, d, BoxUV(a, n), BoxUV(b, n), BoxUV(c, n), BoxUV(d, n), facing);
        }

        /// <summary>Parallelepipedo orientato (6 facce, o 5 senza 'top'), UV a scatola. 'axisY' ruota attorno a Y.</summary>
        public void Box(Material m, Vector3 center, Vector3 size, float yaw = 0f, bool top = true, bool bottom = true)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 h = size * 0.5f;
            Vector3 P(float sx, float sy, float sz) => center + q * new Vector3(sx * h.x, sy * h.y, sz * h.z);
            Vector3 Nrm(Vector3 d) => q * d;
            // +X -X +Y -Y +Z -Z
            QuadW(m, P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), Nrm(Vector3.right));
            QuadW(m, P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1), Nrm(Vector3.left));
            if (top) QuadW(m, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), Vector3.up);
            if (bottom) QuadW(m, P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), Vector3.down);
            QuadW(m, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), Nrm(Vector3.forward));
            QuadW(m, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), Nrm(Vector3.back));
        }

        /// <summary>Trave a sezione rettangolare tra due punti (testa e coda piatte). 'up' orienta la sezione. 'top' falso: senza la faccia rivolta verso 'up' (una trave appesa a un soffitto
        /// non la mostra mai a chi sta sotto, e a chi sta sopra, se la trave arriva al soffitto, la faccia sta a filo del pavimento del piano di sopra e le due si contendono i pixel).</summary>
        public void Beam(Material m, Vector3 a, Vector3 b, float wide, float high, Vector3 up, bool top = true)
        {
            Vector3 d = (b - a);
            float len = d.magnitude;
            if (len < 1e-4f) return;
            d /= len;
            Vector3 side = Vector3.Cross(up, d);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(Vector3.right, d);
            side.Normalize();
            Vector3 u2 = Vector3.Cross(d, side).normalized;
            Vector3 sw = side * (wide * 0.5f), uh = u2 * (high * 0.5f);
            Vector3 a0 = a - sw - uh, a1 = a + sw - uh, a2 = a + sw + uh, a3 = a - sw + uh;
            Vector3 b0 = b - sw - uh, b1 = b + sw - uh, b2 = b + sw + uh, b3 = b - sw + uh;
            QuadW(m, a0, a1, b1, b0, -u2);
            if (top) QuadW(m, a3, a2, b2, b3, u2);
            QuadW(m, a0, a3, b3, b0, -side);
            QuadW(m, a1, a2, b2, b1, side);
            QuadW(m, a0, a1, a2, a3, -d);
            QuadW(m, b0, b1, b2, b3, d);
        }

        // ---------------------------------------------------------------- muri
        /// <summary>Faccia di muro tra yMin e top(x), con aperture. Parte da 'origin' lungo 'u' (orizzontale, unitario) per
        /// 'len' metri; guarda verso 'facing'. Le aperture sono fette verticali: sopra e sotto di ognuna resta il muro,
        /// la testa puo' essere un arco acuto. 'breaks' sono ascisse in cui 'top' cambia pendenza. Su una stessa fetta conta la
        /// prima apertura della lista; con 'stacked' anche quella che le sta tutta sopra (nella cattedrale le vetrate sopra le arcate).</summary>
        public const float ClimbCourse = 0.54f;

        public void WallFace(Material m, Vector3 origin, Vector3 u, Vector3 facing, float len, float yMin, Func<float, float> top,
                             List<WallHole> holes, float uOff = 0f, float[] breaks = null, Func<float, float> bottom = null, float[] bottomBreaks = null, bool grooves = false, bool stacked = false)
        {
            var xs = new List<float> { 0f, len };
            if (breaks != null) foreach (var b in breaks) if (b > 0.001f && b < len - 0.001f) xs.Add(b);
            if (bottomBreaks != null) foreach (var b in bottomBreaks) if (b > 0.001f && b < len - 0.001f) xs.Add(b);
            if (holes != null)
                foreach (var h in holes)
                {
                    float x0 = Mathf.Max(0f, h.c - h.hw), x1 = Mathf.Min(len, h.c + h.hw);
                    xs.Add(x0); xs.Add(x1);
                    if (h.o.Pointed)
                    {
                        int n = Mathf.Max(6, Mathf.CeilToInt((x1 - x0) / 0.18f));
                        for (int i = 1; i < n; i++) xs.Add(x0 + (x1 - x0) * i / n);
                    }
                }
            xs.Sort();
            for (int i = 0; i + 1 < xs.Count; i++)
            {
                float xa = xs[i], xb = xs[i + 1];
                if (xb - xa < 0.002f) continue;
                float mid = (xa + xb) * 0.5f;
                float ta = top(xa), tb = top(xb);
                // il bordo basso: costante, o (sopra un vicino crollato) a denti come il muro che gli sta sotto
                float lowA = bottom == null ? yMin : Mathf.Max(yMin, bottom(xa)), lowB = bottom == null ? yMin : Mathf.Max(yMin, bottom(xb));
                WallHole? hit = null;
                if (holes != null)
                    foreach (var h in holes) if (mid > h.c - h.hw && mid < h.c + h.hw) { hit = h; break; }
                if (hit == null) { Slab(m, origin, u, facing, xa, xb, lowA, lowB, ta, tb, uOff, grooves); continue; }
                var hl = hit.Value;
                WallHole? over = null;
                if (stacked)
                {
                    foreach (var h in holes) if (mid > h.c - h.hw && mid < h.c + h.hw && h.o.sill < hl.o.sill) hl = h;
                    foreach (var h in holes) if (mid > h.c - h.hw && mid < h.c + h.hw && h.o.sill >= hl.o.top - 1e-3f) { over = h; break; }
                }
                float sill = hl.o.sill;
                float ha = hl.o.Head(xa - hl.c, hl.hw), hb = hl.o.Head(xb - hl.c, hl.hw);
                // sotto la soglia
                float la = Mathf.Min(sill, ta), lb = Mathf.Min(sill, tb);
                if (la > lowA + 1e-4f || lb > lowB + 1e-4f) Slab(m, origin, u, facing, xa, xb, lowA, lowB, Mathf.Max(la, lowA), Mathf.Max(lb, lowB), uOff, grooves);
                // sopra la testa (un varco senza architrave, Opening.Gap, non ha il muro sopra)
                if (hl.o.Gap) continue;
                float ua2 = Mathf.Max(ha, lowA), ub2 = Mathf.Max(hb, lowB);
                if (over is WallHole up)
                {
                    // il muro tra l'apertura e quella che le sta sopra, poi si riparte dalla testa di questa
                    float ma = Mathf.Max(Mathf.Min(up.o.sill, ta), ua2), mb = Mathf.Max(Mathf.Min(up.o.sill, tb), ub2);
                    if (ma > ua2 + 1e-4f || mb > ub2 + 1e-4f) Slab(m, origin, u, facing, xa, xb, ua2, ub2, ma, mb, uOff, grooves);
                    ua2 = Mathf.Max(up.o.Head(xa - up.c, up.hw), ma); ub2 = Mathf.Max(up.o.Head(xb - up.c, up.hw), mb);
                }
                if (ta > ua2 + 1e-4f || tb > ub2 + 1e-4f) Slab(m, origin, u, facing, xa, xb, ua2, ub2, ta, tb, uOff, grooves);
            }
        }

        // fetta di muro tra xa e xb: bordo basso (ya0 in xa, yb0 in xb), bordo alto (ya1, yb1)
        void Slab(Material m, Vector3 origin, Vector3 u, Vector3 facing, float xa, float xb, float ya0, float yb0, float ya1, float yb1, float uOff, bool grooves = false)
        {
            if (grooves && xb - xa > 0.65f && Mathf.Abs(ya0 - yb0) < 0.001f && Mathf.Abs(ya1 - yb1) < 0.001f &&
                Mathf.Ceil((ya0 + 0.13f) / ClimbCourse) * ClimbCourse < ya1 - 0.13f)
            {
                GroovedSlab(m, origin, u, facing, xa, xb, ya0, ya1, uOff);
                return;
            }
            float da = ya1 - ya0, db = yb1 - yb0;
            if (!FloorBuilder.LegacyWalls)
            {
                // il profilo alto di un muro crollato (o il bordo basso sopra un vicino) taglia la testa di un'apertura dentro la fetta: un quadro con un lato sopra e uno sotto e' una farfalla,
                // due triangoli che girano in versi opposti, e uno dei due sparisce (si vede dentro il muro). Resta solo il triangolo dove l'alto sta sopra il basso.
                const float eps = 1e-4f;
                if (da <= eps && db <= eps) return;
                if (da < -eps || db < -eps)
                {
                    float k = da / (da - db);
                    float xc = Mathf.Lerp(xa, xb, k), yc = Mathf.Lerp(ya0, yb0, k);
                    Vector3 P(float x, float y) => origin + u * x + Vector3.up * y;
                    Vector2 T(float x, float y) => new Vector2(uOff + x, y);
                    if (da > eps) Quad(m, P(xa, ya0), P(xc, yc), P(xa, ya1), P(xa, ya1), T(xa, ya0), T(xc, yc), T(xa, ya1), T(xa, ya1), facing);
                    else Quad(m, P(xc, yc), P(xb, yb0), P(xb, yb1), P(xb, yb1), T(xc, yc), T(xb, yb0), T(xb, yb1), T(xb, yb1), facing);
                    return;
                }
            }
            Vector3 A = origin + u * xa + Vector3.up * ya0, B = origin + u * xb + Vector3.up * yb0;
            Vector3 C = origin + u * xb + Vector3.up * yb1, D = origin + u * xa + Vector3.up * ya1;
            Quad(m, A, B, C, D, new Vector2(uOff + xa, ya0), new Vector2(uOff + xb, yb0), new Vector2(uOff + xb, yb1), new Vector2(uOff + xa, ya1), facing);
        }

        void GroovedSlab(Material material, Vector3 origin, Vector3 along, Vector3 normal, float lo, float hi, float bottom, float top, float uv)
        {
            // Unity's groove is 3.8 cm deep; the port's inner walls stand 3 cm behind this face and would show through it
            const float half = 0.041f, inset = 0.025f;
            float left = lo + 0.13f, right = hi - 0.13f;
            float last = bottom;
            Vector3 P(float x, float y, float d = 0f) => origin + along * x + Vector3.up * y + normal * d;
            void Face(float x0, float x1, float y0, float y1, float depth = 0f) =>
                Quad(material, P(x0, y0, depth), P(x1, y0, depth), P(x1, y1, depth), P(x0, y1, depth),
                    new Vector2(x0 + uv, y0), new Vector2(x1 + uv, y0), new Vector2(x1 + uv, y1), new Vector2(x0 + uv, y1), normal);
            void Reveal(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing) =>
                Quad(material, a, b, c, d, Vector2.zero, new Vector2(Vector3.Distance(a, b), 0f),
                    new Vector2(Vector3.Distance(a, b), inset), new Vector2(0f, inset), facing);

            Face(lo, left, bottom, top);
            Face(right, hi, bottom, top);
            for (float y = Mathf.Ceil((bottom + 0.13f) / ClimbCourse) * ClimbCourse; y < top - 0.13f; y += ClimbCourse)
            {
                float a = y - half, b = y + half;
                Face(left, right, last, a);
                Face(left, right, a, b, -inset);
                Reveal(P(left, a), P(right, a), P(right, a, -inset), P(left, a, -inset), Vector3.up);
                Reveal(P(left, b), P(right, b), P(right, b, -inset), P(left, b, -inset), Vector3.down);
                Reveal(P(left, a), P(left, b), P(left, b, -inset), P(left, a, -inset), along);
                Reveal(P(right, a), P(right, b), P(right, b, -inset), P(right, a, -inset), -along);
                last = b;
            }
            Face(left, right, last, top);
        }

        // ---------------------------------------------------------------- mesh finale
        /// <summary>The Godot mesh: one surface per material. The triangles are collected in Unity's order, with Unity's
        /// normals, and turned round here: the port keeps Unity's numbers in a world of the other handedness, so what faces
        /// out there needs the other winding. No tangents: facade_pbr works its own out of the UVs.</summary>
        // passed on purpose: Godot's binding makes empty ones itself and the collector can take them mid call
        static readonly Godot.Collections.Array<Godot.Collections.Array> NoShapes = new();
        static readonly Godot.Collections.Dictionary NoLods = new();

        public Godot.ArrayMesh ToMesh(string name)
        {
            var mesh = new Godot.ArrayMesh { ResourceName = name };
            foreach (var m in order)
            {
                var s = subs[m];
                if (s.t.Count == 0) continue;
                var v = new Godot.Vector3[s.v.Count];
                var n = new Godot.Vector3[s.v.Count];
                var uv = new Godot.Vector2[s.v.Count];
                for (int i = 0; i < v.Length; i++) { v[i] = s.v[i]; n[i] = s.n[i]; uv[i] = s.uv[i]; }
                var index = s.t.ToArray();
                for (int k = 0; k + 2 < index.Length; k += 3) (index[k + 1], index[k + 2]) = (index[k + 2], index[k + 1]);

                using var arrays = new Godot.Collections.Array();
                arrays.Resize((int)Godot.Mesh.ArrayType.Max);
                arrays[(int)Godot.Mesh.ArrayType.Vertex] = v;
                arrays[(int)Godot.Mesh.ArrayType.Normal] = n;
                arrays[(int)Godot.Mesh.ArrayType.TexUV] = uv;
                if (s.c.Count > 0)
                {
                    var c = new Godot.Color[s.v.Count];
                    for (int i = 0; i < c.Length; i++)
                    {
                        var k = i < s.c.Count ? s.c[i] : new Color32(255, 255, 255, 255);
                        c[i] = new Godot.Color(k.r / 255f, k.g / 255f, k.b / 255f, k.a / 255f);
                    }
                    arrays[(int)Godot.Mesh.ArrayType.Color] = c;
                }
                arrays[(int)Godot.Mesh.ArrayType.Index] = index;
                mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays, NoShapes, NoLods);
                mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, m);
            }
            return mesh;
        }

        /// <summary>A mesh instance of what was drawn so far (nothing if nothing was).</summary>
        public Godot.MeshInstance3D Flush(Godot.Node3D parent, string name)
        {
            if (Empty) return null;
            var instance = new Godot.MeshInstance3D { Name = name, Mesh = ToMesh(name) };
            parent.AddChild(instance);
            return instance;
        }
    }

    /// <summary>Profili di volte e archi in funzione della distanza dall'asse.</summary>
    public static class Arch
    {
        /// <summary>Altezza sopra l'imposta alla distanza x dall'asse: semiluce a, altezza dell'apice 'rise'.
        /// Acuto (due centri) se rise > a, altrimenti ellittico.</summary>
        public static float Y(float x, float a, float rise, bool pointed)
        {
            x = Mathf.Abs(x);
            if (x >= a) return 0f;
            if (pointed && rise > a)
            {
                float d = (rise * rise - a * a) / (2f * a);
                float R = a + d;
                float xx = x + d;
                return Mathf.Sqrt(Mathf.Max(0f, R * R - xx * xx));
            }
            float q = x / a;
            return rise * Mathf.Sqrt(Mathf.Max(0f, 1f - q * q));
        }

        /// <summary>Normale (verso l'interno, cioe' verso chi guarda da sotto) della volta alla distanza x, nel piano (x, y).</summary>
        public static Vector2 InNormal(float x, float a, float rise, bool pointed)
        {
            float e = 0.01f;
            float y0 = Y(x - e, a, rise, pointed), y1 = Y(x + e, a, rise, pointed);
            var tg = new Vector2(2f * e, y1 - y0).normalized;
            return new Vector2(tg.y, -tg.x);   // ruotato: verso il basso e verso l'asse
        }
    }
}
