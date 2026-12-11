using System;
using Godot;
using GodotKit;
using PryingEyes.Proc;
using Side = PryingEyes.Proc.Side;

namespace DesertPrototype
{
    // Unity's theatre (RoomKitsTeatro.cs) and sanatorium (RoomKitsSanatorio.cs)
    internal static partial class DesertRoomKits
    {
        // the side of the widest opening towards a room of that kind
        private static bool SideTo(Ctx c, RoomKind kind, out Side side, out Opening opening)
        {
            side = Side.S;
            opening = null;
            int widest = -1;
            foreach (var (s, o) in Doors(c))
            {
                if (Other(c, o).kind != kind || o.width <= widest) continue;
                widest = o.width;
                side = s;
                opening = o;
            }
            return opening != null;
        }

        private static void CorridoioTeatro(Ctx c, Frame fr)
        {
            float Lf = fr.Lf, Lr = fr.Lr;
            int n = Math.Max(2, Mathf.RoundToInt(Lf / 5f));
            for (int i = 0; i < n; i++)
                PendantBulb(c, fr.P((i + 0.5f) / n * Lf, Lr * 0.5f, c.R.wallH - 0.45f), c.Rng.Chance(0.75), 9f, 10f);
            if (c.Rng.Chance(0.5)) HugWallAny(c, fr, "arr_carrello", 3f);
            if (c.Rng.Chance(0.35)) HugWallAny(c, fr, "arr_armadio");
        }

        // rows of tip-up seats towards the stage, an aisle in the middle and one along each wall; many are gone
        private static void Platea(Ctx c)
        {
            Vector3 toStage = SideTo(c, RoomKind.Palcoscenico, out Side stage, out _) ? -Inward(stage) : MinusX;
            var fr = MakeFrame(c, toStage);
            float Lf = fr.Lf, Lr = fr.Lr, mid = Lr * 0.5f;
            const float rowStep = 1.15f, centreHalf = 1.1f, sideLane = 2.0f, rowW = 2.4f, f0 = 5.5f;
            int rows = Math.Max(0, Mathf.FloorToInt((Lf - 5.2f - f0) / rowStep) + 1);
            float block = mid - sideLane - centreHalf;
            int per = Mathf.FloorToInt(block / (rowW * 0.88f));
            float sx = per > 0 ? Mathf.Clamp(block / (per * rowW), 0.88f, 1.15f) : 1f;
            string[] variants = { "tea_fila", "tea_fila_b", "tea_fila_c" };
            for (int i = 0; i < rows; i++)
            {
                float f = f0 + i * rowStep;
                foreach (float sg in new[] { -1f, 1f })
                    for (int k = 0; k < per; k++)
                    {
                        if (c.Rng.Chance(0.14)) continue;
                        float rc = mid + sg * (centreHalf + (k + 0.5f) * block / per);
                        string name = variants[c.Rng.Weighted(new[] { 0.55, 0.25, 0.20 })];
                        float yaw = c.Rng.Chance(0.08) ? c.Rng.Range(-6f, 6f) : c.Rng.Range(-1.5f, 1.5f);
                        Prop(c, name, fr.P(f + c.Rng.Range(-0.04f, 0.04f), rc), fr.F, sx, true, 0f, yaw);
                    }
            }
            for (int i = 0; i < 3; i++)
                Crown(c, fr.P(Lf * (0.26f + 0.24f * i), mid, c.R.wallH - 0.5f), i == 0 || c.Rng.Chance(0.55), 4.5f, 24f);
            int sconces = Math.Max(2, Mathf.RoundToInt(Lf / 4.5f));
            for (int i = 0; i < sconces; i++)
            {
                float f = (i + 0.5f) / sconces * Lf;
                foreach (bool left in new[] { true, false })
                {
                    if (!Fits(c, Around(fr.P(f, left ? 0.3f : Lr - 0.3f), 0.5f, 0.3f), 0f)) continue;
                    Sconce(c, fr.P(f, left ? 0.02f : Lr - 0.02f, 2.5f), left ? fr.R : -fr.R, c.Rng.Chance(0.55), 5.5f, 10f);
                }
            }
            // the glow that comes from the stage, and the green way out over the foyer's door
            Lamp(c, fr.P(Lf - 1.2f, mid, 1.6f), StageWarm, 3.2f, 11f);
            if (SideTo(c, RoomKind.Foyer, out Side foyer, out var door)) ExitSign(c, WallPoint(c, foyer, door.center * 0.1f), Inward(foyer));
        }

        private static void Palco(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c, RoomKind.Platea)));
            float Lf = fr.Lf, Lr = fr.Lr;
            float f = MathF.Min(2.5f, Lf - 1.4f), seat = MathF.Max(0.66f, Lr * 0.18f);
            foreach (float rr in new[] { seat, Lr - seat })
                Prop(c, "arr_poltrona", fr.P(f, rr), -fr.F, 1f, true, 0f, c.Rng.Range(-8f, 8f));
            if (Lf > 3.4f && c.Rng.Chance(0.6)) Prop(c, "arr_tavolino", fr.P(Lf - 0.55f, Lr * 0.5f), -fr.F, MathF.Min(1f, (Lr - 1.2f) / 1.4f));
            foreach (bool left in new[] { true, false })
                Sconce(c, fr.P(Lf * 0.62f, left ? 0.02f : Lr - 0.02f, 2.0f), left ? fr.R : -fr.R, true, 6.5f, 8f);
        }

        private static void Foyer(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c, RoomKind.Platea)));
            float Lf = fr.Lf, Lr = fr.Lr;
            Vector3 toDoor = -fr.F;
            Prop(c, "arr_chiavi", fr.P(Lf - 0.3f, Lr * 0.5f), toDoor, MathF.Min(1f, (Lr - 1.0f) / 5.1f));
            Prop(c, "arr_banco", fr.P(Lf - 1.75f, Lr * 0.5f), toDoor, MathF.Min(1f, (Lr - 2.2f) / 4.04f));
            bool left = c.Rng.Chance(0.5);
            float rw = left ? 0.6f : Lr - 0.6f;
            Vector3 inL = left ? fr.R : -fr.R;
            float fs = Lf * 0.36f;
            Prop(c, "arr_divano", fr.P(fs, rw + (left ? 0.1f : -0.1f)), inL);
            Prop(c, "arr_tavolino", fr.P(fs, left ? 2.3f : Lr - 2.3f), inL);
            Prop(c, "arr_poltrona", fr.P(fs - 2.0f, left ? 2.2f : Lr - 2.2f), Turned(-fr.F, left ? 40f : -40f));
            Prop(c, "arr_palma", fr.P(0.7f, 0.7f), fr.F, 1f, true, 0f, c.Rng.Range(0f, 360f));
            Prop(c, "arr_palma", fr.P(0.7f, Lr - 0.7f), fr.F, 1f, true, 0f, c.Rng.Range(0f, 360f));
            Prop(c, "arr_orologio", fr.P(Lf * 0.5f, left ? Lr - 0.3f : 0.3f), left ? -fr.R : fr.R);
            for (int i = 0; i < 2; i++)
                Crown(c, fr.P(Lf * (0.3f + 0.4f * i), Lr * 0.5f, c.R.wallH - 0.5f), i == 0 || c.Rng.Chance(0.5), 2.2f, 16f);
            int sconces = Math.Max(2, Mathf.RoundToInt(Lf / 4f));
            for (int i = 0; i < sconces; i++)
            {
                float f = (i + 0.5f) / sconces * Lf;
                foreach (bool l in new[] { true, false })
                {
                    if (!Fits(c, Around(fr.P(f, l ? 0.3f : Lr - 0.3f), 0.5f, 0.3f), 0f)) continue;
                    Sconce(c, fr.P(f, l ? 0.02f : Lr - 0.02f, 2.4f), l ? fr.R : -fr.R, c.Rng.Chance(0.6), 4.2f, 9f);
                }
            }
        }

        private static void Ridotto(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c, RoomKind.Foyer)));
            float Lf = fr.Lf, Lr = fr.Lr;
            Prop(c, "arr_scaffale", fr.P(Lf - 0.25f, Lr * 0.5f), -fr.F, MathF.Min(1f, (Lr - 0.3f) / 1.2f));
            Prop(c, "arr_banco", fr.P(Lf - 1.35f, Lr * 0.5f), -fr.F, MathF.Min(1f, (Lr - 1.2f) / 4.04f));
            if (Lf > 4.0f && Prop(c, "arr_tavolo", fr.P(2.6f, Lr * 0.3f), fr.F) != null)
                foreach (float s in new[] { -1f, 1f })
                    Prop(c, "arr_sedia", fr.P(2.6f, Lr * 0.3f + s * 0.78f), -fr.R * s, 1f, true, 0f, c.Rng.Range(-30f, 30f));
            foreach (bool left in new[] { true, false })
                Sconce(c, fr.P(Lf * 0.5f, left ? 0.02f : Lr - 0.02f, 2.1f), left ? fr.R : -fr.R, c.Rng.Chance(0.75), 3.6f, 7f);
            PendantBulb(c, new Vector3(c.Center.X, c.Ceiling - 0.7f, c.Center.Z), c.Rng.Chance(0.6), 4.6f, 8f);
        }

        // the red curtain gathered at the arch, footlights, one working lamp with a beam from above, black wings, and the
        // golden eye over the back door
        private static void Palcoscenico(Ctx c)
        {
            bool hasArch = SideTo(c, RoomKind.Platea, out Side sa, out var arch);
            var fr = MakeFrame(c, hasArch ? -Inward(sa) : PlusX);
            float Lf = fr.Lf, Lr = fr.Lr, mid = Lr * 0.5f, H = c.R.wallH;
            if (hasArch)
            {
                Vector3 along = arch.alongX ? PlusX : PlusZ;
                var wall = arch.alongX ? new Vector3(arch.center * 0.1f, c.Floor, arch.line * 0.1f) : new Vector3(arch.line * 0.1f, c.Floor, arch.center * 0.1f);
                float hw = arch.width * 0.05f, panel = MathF.Min(2.4f, hw * 0.5f);
                foreach (float sg in new[] { -1f, 1f })
                    Drape(c, "A_tenda", wall + along * (sg * hw), wall + along * (sg * (hw - panel)), 0.03f,
                        u => arch.Head(Mathf.Lerp(hw, hw - panel, u), hw) - 0.03f, 4f, 0.2f, Inward(sa));
                int bulbs = Math.Clamp(Mathf.RoundToInt(hw * 1.6f), 5, 12);
                var row = Fixture(c, "Footlights", wall + Inward(sa) * 0.5f + Vector3.Up * 0.12f);
                for (int i = 0; i < bulbs; i++)
                    Bulb(row, along * (((i + 0.5f) / bulbs - 0.5f) * (hw * 2f - 1.0f)), 0.11f, c.Rng.Chance(0.6));
                Lamp(c, wall + Inward(sa) * 0.8f + Vector3.Up * 0.4f, StageWarm, 7.0f, 12f);
            }

            Vector3 ghost = fr.P(Lf * 0.55f, mid);
            if (Prop(c, "arr_lampada", ghost, fr.F, 1f, false) != null)
            {
                c.Taken.Add(Around(ghost, 0.5f, 0.5f));
                LampFlicker.On(Lamp(c, ghost + Vector3.Up * 1.3f, new Color(1f, 0.74f, 0.45f), 14f, 13f, true), LampFlicker.Habit.Tired);
            }
            Spot(c, new Vector3(ghost.X, c.Floor + H - 1.0f, ghost.Z), Vector3.Down, new Color(1f, 0.86f, 0.64f), 520f, H + 2f, 50f, true);

            foreach (float share in new[] { 0.28f, 0.5f, 0.72f })
                foreach (bool left in new[] { true, false })
                    Drape(c, "A_tenda_nera", fr.P(Lf * share, left ? 0.06f : Lr - 0.06f), fr.P(Lf * share, left ? 2.6f : Lr - 2.6f), 0.1f, _ => H - 0.5f, 3f, 0.14f, fr.F);

            if (hasArch)
            {
                Side back = Plan.Opposite(sa);
                float t = Plan.AlongX(back) ? c.Center.X : c.Center.Z;
                foreach (var o in c.Plan.OpeningsOn(c.R, back)) if (o.b >= 0 && !o.oneSided) { t = o.center * 0.1f; break; }
                Vector3 eyeAt = WallPoint(c, back, t) + Inward(back) * 0.1f;
                var eye = Prop(c, "chi_occhio", eyeAt, Inward(back), 1f, false, 4.3f);
                if (eye != null)
                {
                    eye.Basis *= Basis.FromScale(Vector3.One * 3.2f);
                    // a narrow beam from above and before it: from the arch it shows like an icon in the dark
                    Vector3 from = eyeAt + Inward(back) * 6.0f + Vector3.Up * (H - 1.4f);
                    Spot(c, from, eyeAt + Vector3.Up * 6.1f - from, new Color(1f, 0.82f, 0.5f), 150f, 14f, 30f);
                }
            }

            Prop(c, "arr_pianoforte", fr.P(Lf - 4.2f, Lr * 0.22f), Turned(fr.F, c.Rng.Range(-25f, 25f)));
            int chairs = c.Rng.Range(3, 7);
            for (int i = 0; i < chairs; i++)
                Prop(c, "arr_sedia", fr.P(c.Rng.Range(Lf * 0.3f, Lf * 0.85f), c.Rng.Range(2.8f, MathF.Max(2.8f, Lr - 2.8f))), Turned(PlusZ, c.Rng.Range(0f, 360f)));
            if (c.Rng.Chance(0.6)) Prop(c, "arr_tavolo", fr.P(Lf * 0.4f, c.Rng.Range(3f, MathF.Max(3f, Lr - 3f))), fr.F, 1f, true, 0f, c.Rng.Range(-40f, 40f));
            if (c.Rng.Chance(0.5)) Prop(c, "arr_carrello", fr.P(2.0f, c.Rng.Chance(0.5) ? 3.2f : Lr - 3.2f), fr.R, 1f, true, 0f, c.Rng.Range(-30f, 30f));
            foreach (float rr in new[] { 2.6f, Lr - 2.6f })
            {
                Vector3 p = fr.P(Lf - 3.4f, rr);
                Vector3 toward = fr.P(Lf * 0.55f, mid) - p;
                toward.Y = 0f;
                Prop(c, "tea_faro", p, toward.Normalized(), 1f, true, 0f, c.Rng.Range(-10f, 10f));
            }
            if (c.Rng.Chance(0.45)) Prop(c, "tea_manichino", fr.P(c.Rng.Range(Lf * 0.25f, Lf * 0.5f), c.Rng.Chance(0.5) ? 3.4f : Lr - 3.4f), Turned(PlusZ, c.Rng.Range(0f, 360f)));
        }

        private static void Camerino(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c, RoomKind.Corridoio)));
            float Lf = fr.Lf, Lr = fr.Lr;
            int n = Math.Clamp(Mathf.FloorToInt(Lr / 1.9f), 1, 3);
            for (int i = 0; i < n; i++)
            {
                float r = (i + 0.5f) * Lr / n;
                if (Prop(c, "tea_toeletta", fr.P(Lf - 0.30f, r), -fr.F) == null) continue;
                Prop(c, "arr_sedia", fr.P(Lf - 0.95f, r + c.Rng.Range(-0.2f, 0.2f)), fr.F, 1f, true, 0f, c.Rng.Range(-35f, 35f));
                if (c.Rng.Chance(0.75)) Lamp(c, fr.P(Lf - 0.55f, r, 1.35f), new Color(1f, 0.74f, 0.46f), 3.2f, 4.6f);
            }
            if (c.Rng.Chance(0.65)) Prop(c, "tea_manichino", fr.P(c.Rng.Range(1.0f, MathF.Max(1.0f, Lf * 0.5f)), c.Rng.Chance(0.5) ? 0.6f : Lr - 0.6f), Turned(-fr.F, c.Rng.Range(-40f, 40f)));
            bool left = c.Rng.Chance(0.5);
            Prop(c, "arr_armadio", fr.P(2.6f, left ? 0.4f : Lr - 0.4f), left ? fr.R : -fr.R);
            if (c.Rng.Chance(0.5)) Prop(c, "arr_poltrona", fr.P(Lf * 0.55f, left ? Lr - 0.9f : 0.9f), left ? -fr.R : fr.R, 1f, true, 0f, c.Rng.Range(-20f, 20f));
            PendantBulb(c, new Vector3(c.Center.X, c.Ceiling - 0.5f, c.Center.Z), c.Rng.Chance(0.65), 6f, 9f);
        }

        private static void Deposito(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c)));
            float Lf = fr.Lf, Lr = fr.Lr;
            Row(c, "arr_scaffale", fr.P(Lf - 0.25f, 0.8f), fr.R * 1.25f, Math.Max(1, Mathf.FloorToInt((Lr - 0.4f) / 1.25f)), -fr.F, 0.15);
            if (Lr > 2.6f && Lf > 3f) Prop(c, "arr_carrello", fr.P(Lf * 0.5f, 0.55f), fr.R, 1f, true, 0f, c.Rng.Range(-25f, 25f));
            int chairs = c.Rng.Range(2, 6);
            for (int i = 0; i < chairs; i++)
                Prop(c, "arr_sedia", fr.P(c.Rng.Range(2.4f, MathF.Max(2.5f, Lf - 1.2f)), c.Rng.Range(0.5f, MathF.Max(0.5f, Lr - 0.5f))), Turned(PlusZ, c.Rng.Range(0f, 360f)));
            if (c.Rng.Chance(0.5)) Prop(c, "arr_tavolo", fr.P(Lf * 0.6f, Lr - 0.9f), fr.F, 1f, true, 0f, c.Rng.Range(-30f, 30f));
            int dummies = c.Rng.Range(1, 3);
            for (int i = 0; i < dummies; i++)
                Prop(c, "tea_manichino", fr.P(c.Rng.Range(2.4f, MathF.Max(2.5f, Lf - 1.2f)), c.Rng.Range(0.6f, MathF.Max(0.6f, Lr - 0.6f))), Turned(PlusZ, c.Rng.Range(0f, 360f)));
            PendantBulb(c, new Vector3(c.Center.X, c.Ceiling - 0.6f, c.Center.Z), c.Rng.Chance(0.6), 4.5f, 7f);
        }

        // ------------------------------------------------------------------ the sanatorium
        private static void CorridoioIstituto(Ctx c, Frame fr)
        {
            float Lf = fr.Lf, Lr = fr.Lr;
            int n = Math.Max(2, Mathf.RoundToInt(Lf / 5f));
            for (int i = 0; i < n; i++)
                Neon(c, fr.P((i + 0.5f) / n * Lf, Lr * 0.5f) with { Y = NeonY(c) }, fr.F, 1.25f, c.Rng.Chance(0.68));
            if (c.Rng.Chance(0.55)) HugWallAny(c, fr, "san_carrello", 4f);
            if (c.Rng.Chance(0.3)) HugWallAny(c, fr, "san_flebo", 14f);
            if (c.Rng.Chance(0.4)) HugWallAny(c, fr, "arr_scaffale");
        }

        // a tube over the frame's point (f, r)
        private static void Tube(Ctx c, Frame fr, float f, float r, double on, float energy, float range) =>
            Neon(c, fr.P(f, r) with { Y = NeonY(c) }, fr.R, 1.25f, c.Rng.Chance(on), energy, range);

        private static void Accettazione(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c, RoomKind.Corridoio)));
            float Lf = fr.Lf, Lr = fr.Lr;
            Vector3 toDoor = -fr.F;
            Prop(c, "arr_chiavi", fr.P(Lf - 0.3f, Lr * 0.5f), toDoor, MathF.Min(1f, (Lr - 0.8f) / 5.1f));
            Prop(c, "arr_banco", fr.P(Lf - 1.75f, Lr * 0.5f), toDoor, MathF.Min(1f, (Lr - 1.6f) / 4.04f));
            bool left = c.Rng.Chance(0.5);
            float rw = left ? 0.5f : Lr - 0.5f;
            Vector3 inL = left ? fr.R : -fr.R;
            Row(c, "arr_sedia", fr.P(2.4f, rw), fr.F * 0.62f, Math.Max(2, Mathf.FloorToInt((Lf - 4.2f) / 0.62f)), inL, 0.12);
            Prop(c, "arr_orologio", fr.P(Lf * 0.5f, left ? Lr - 0.3f : 0.3f), left ? -fr.R : fr.R);
            if (c.Rng.Chance(0.5)) Prop(c, "san_carrello", fr.P(Lf * 0.72f, left ? Lr - 0.6f : 0.6f), left ? -fr.R : fr.R, 1f, true, 0f, c.Rng.Range(-30f, 30f));
            if (c.Rng.Chance(0.6)) Prop(c, "san_sedia_ruote", fr.P(Lf * c.Rng.Range(0.35f, 0.6f), rw + (left ? 1.0f : -1.0f)), Turned(left ? fr.R : -fr.R, c.Rng.Range(-50f, 50f)));
            int n = Math.Clamp(Mathf.RoundToInt(Lf / 3.5f), 2, 4);
            for (int i = 0; i < n; i++) Tube(c, fr, (i + 0.5f) / n * Lf, Lr * 0.5f, 0.75, 5.6f, 9f);
        }

        // beds with their little tables in a row along the long walls, heads to the wall; two rows when a way of 1.3 m
        // is left between them
        private static void Degenza(Ctx c, bool big)
        {
            var fr = MakeFrame(c, Inward(MainSide(c, RoomKind.Corridoio)));
            float Lf = fr.Lf, Lr = fr.Lr;
            var (bw, _, bl, _) = Size("san_letto");
            bool both = Lr >= 2f * bl + 1.3f;
            if (both) c.Taken.Add(Between(fr.P(0f, Lr * 0.5f - 0.65f), fr.P(Lf, Lr * 0.5f + 0.65f)));
            int[] sides = both ? new[] { 0, 1 } : new[] { c.Rng.Chance(0.5) ? 0 : 1 };
            // (a second pass only if every bed was carried off: a ward without one reads as a room not furnished)
            int beds = 0;
            for (int pass = 0; pass < 2 && beds == 0; pass++)
            foreach (int sd in sides)
            {
                float wallR = sd == 0 ? 0f : Lr, sgn = sd == 0 ? 1f : -1f;
                Vector3 inW = sd == 0 ? fr.R : -fr.R;
                for (float f = 1.2f + bw * 0.5f; f + bw * 0.5f < Lf - 0.2f; f += bw + 0.65f)
                {
                    if (pass == 0 && c.Rng.Chance(big ? 0.1 : 0.22)) continue;  // a bed carried off
                    if (Prop(c, "san_letto", fr.P(f, wallR + sgn * (bl * 0.5f + 0.04f)), inW) == null) continue;
                    beds++;
                    if (c.Rng.Chance(0.75)) Prop(c, "arr_comodino", fr.P(f + bw * 0.5f + 0.35f, wallR + sgn * 0.25f), inW);
                    if (c.Rng.Chance(0.35)) Prop(c, "san_flebo", fr.P(f - bw * 0.5f - 0.325f, wallR + sgn * 0.95f), inW, 1f, true, 0f, c.Rng.Range(-8f, 8f));
                }
            }
            if (!both && Lr > 4.0f && c.Rng.Chance(0.6))
                Prop(c, "san_paravento", fr.P(Lf * c.Rng.Range(0.35f, 0.7f), (sides[0] == 0 ? Lr : 0f) + (sides[0] == 0 ? -0.35f : 0.35f)), sides[0] == 0 ? -fr.R : fr.R, 1f, true, 0f, c.Rng.Range(-10f, 10f));
            if (c.Rng.Chance(0.5)) Prop(c, "san_carrello", fr.P(Lf - 0.9f, Lr * 0.5f), -fr.F, 1f, true, 0f, c.Rng.Range(-25f, 25f));
            int n = Math.Clamp(Mathf.RoundToInt(Lf / (big ? 3.4f : 4.2f)), 1, 5);
            for (int i = 0; i < n; i++) Tube(c, fr, (i + 0.5f) / n * Lf, Lr * 0.5f, 0.7, 5.0f, 8.5f);
        }

        private static void Cella(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c)));
            float Lf = fr.Lf, Lr = fr.Lr;
            var (bw, _, bl, _) = Size("san_letto");
            bool left = c.Rng.Chance(0.5);
            Prop(c, "san_letto", fr.P(Lf - (bl * 0.5f + 0.04f), left ? bw * 0.5f + 0.1f : Lr - bw * 0.5f - 0.1f), -fr.F);
            if (c.Rng.Chance(0.4)) Prop(c, "arr_sedia", fr.P(Lf * 0.5f, left ? Lr - 0.4f : 0.4f), left ? -fr.R : fr.R, 1f, true, 0f, c.Rng.Range(-40f, 40f));
            PendantBulb(c, new Vector3(c.Center.X, c.Ceiling - 0.5f, c.Center.Z), c.Rng.Chance(0.55), 3.8f, 6f);
        }

        private static void Refettorio(Ctx c)
        {
            var fr = MakeFrame(c, LongAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            Prop(c, "arr_banco", fr.P(Lf - 0.9f, Lr * 0.5f), -fr.F, MathF.Min(1f, (Lr - 1.2f) / 4.04f));
            int tables = Math.Max(1, Mathf.FloorToInt((Lr - 1.0f) / 2.6f)), n = Math.Max(2, Mathf.FloorToInt((Lf - 4.6f) / 1.0f));
            for (int j = 0; j < tables; j++)
            {
                float rr = (j + 0.5f) * (Lr / tables);
                for (int i = 0; i < n; i++)
                {
                    float f = 1.6f + i * 1.0f;
                    if (Prop(c, "arr_tavolo", fr.P(f, rr), fr.F) == null) continue;
                    foreach (float s in new[] { -1f, 1f })
                        if (!c.Rng.Chance(0.3)) Prop(c, "arr_sedia", fr.P(f, rr + s * 0.78f), -fr.R * s, 1f, true, 0f, c.Rng.Range(-25f, 25f));
                }
            }
            int lamps = Math.Clamp(Mathf.RoundToInt(Lf / 3.6f), 2, 6);
            for (int i = 0; i < lamps; i++) Tube(c, fr, (i + 0.5f) / lamps * Lf, Lr * 0.5f, 0.7, 5.2f, 9f);
        }

        private static void SalaOperatoria(Ctx c)
        {
            Vector3 a = LongAxis(c), ctr = c.Center;
            if (Prop(c, "arr_tavolo_acciaio", ctr, a, 1f, false) != null)
            {
                c.Taken.Add(Footprint(ctr, 1.9f, 0.9f, a, 0f));
                Scialitica(c, ctr);
            }
            var fr = MakeFrame(c, a);
            float Lf = fr.Lf, Lr = fr.Lr;
            Row(c, "arr_scaffale", fr.P(1.2f, 0.3f), fr.F * 1.3f, Math.Max(1, Mathf.FloorToInt((Lf - 2.4f) / 1.3f)), fr.R, 0.35);
            if (c.Rng.Chance(0.8)) Prop(c, "san_carrello", fr.P(Lf * 0.5f + 2.0f, Lr * 0.5f + 1.6f), fr.R, 1f, true, 0f, c.Rng.Range(-30f, 30f));
            if (c.Rng.Chance(0.6)) Prop(c, "san_carrello", fr.P(Lf * 0.5f - 2.0f, Lr * 0.5f - 1.6f), -fr.R, 1f, true, 0f, c.Rng.Range(-30f, 30f));
            int n = Math.Clamp(Mathf.RoundToInt(Lf / 4f), 2, 5);
            for (int i = 0; i < n; i++) Tube(c, fr, (i + 0.5f) / n * Lf, Lr * (i % 2 == 0 ? 0.3f : 0.7f), 0.8, 7.0f, 10f);
        }

        private static void Lavanderia(Ctx c)
        {
            var fr = MakeFrame(c, LongAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            Row(c, "arr_vasca", fr.P(0.9f, Lr - (Size("arr_vasca").d * 0.5f + 0.05f)), fr.F * 1.0f, Math.Max(1, Mathf.FloorToInt((Lf - 1.2f) / 1.0f)), -fr.R, 0.15);
            int tables = Math.Clamp(Mathf.FloorToInt(Lf / 3.2f), 1, 3);
            for (int i = 0; i < tables; i++)
                Prop(c, "arr_tavolo_acciaio", fr.P((i + 0.5f) * Lf / tables, Lr * 0.28f), fr.R, 1f, true, 0f, c.Rng.Range(-8f, 8f));
            if (c.Rng.Chance(0.7)) Prop(c, "san_carrello", fr.P(Lf * c.Rng.Range(0.3f, 0.7f), 0.55f), fr.R, 1f, true, 0f, c.Rng.Range(-25f, 25f));
            int n = Math.Clamp(Mathf.RoundToInt(Lf / 3.4f), 1, 4);
            for (int i = 0; i < n; i++) Tube(c, fr, (i + 0.5f) / n * Lf, Lr * 0.5f, 0.72, 5.2f, 8.5f);
        }

        // double files of shelves back to back with aisles of 1.2 m, a desk
        private static void Archivio(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c)));
            float Lf = fr.Lf, Lr = fr.Lr;
            int rows = Math.Clamp(Mathf.FloorToInt((Lr - 0.3f) / 2.1f), 1, 4);
            float r0 = (Lr - (rows * 2.1f - 1.2f)) * 0.5f;
            for (int j = 0; j < rows; j++)
            {
                float rr = r0 + 0.45f + j * 2.1f;
                for (float f = 2.4f; f + 0.6f < Lf - 0.3f; f += 1.25f)
                {
                    if (c.Rng.Chance(0.2)) continue;
                    Prop(c, "arr_scaffale", fr.P(f, rr - 0.23f), -fr.R);
                    if (c.Rng.Chance(0.9)) Prop(c, "arr_scaffale", fr.P(f, rr + 0.23f), fr.R);
                }
            }
            if (Lf > 5f && c.Rng.Chance(0.6))
            {
                Prop(c, "arr_scrivania", fr.P(1.0f, 0.5f), fr.R);
                Prop(c, "arr_sedia", fr.P(1.0f, 1.3f), -fr.R, 1f, true, 0f, c.Rng.Range(-30f, 30f));
            }
            int n = Math.Clamp(Mathf.RoundToInt(Lf / 3.2f), 1, 4);
            for (int i = 0; i < n; i++) Tube(c, fr, (i + 0.5f) / n * Lf, Lr * 0.5f, 0.6, 4.6f, 8f);
        }

        private static void Obitorio(Ctx c)
        {
            var fr = MakeFrame(c, LongAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            int n = Math.Clamp(Mathf.FloorToInt((Lf - 1.0f) / 2.9f), 1, 3);
            foreach (float rr in new[] { Lr * 0.27f, Lr * 0.73f })
                for (int i = 0; i < n; i++)
                    if (!c.Rng.Chance(0.2)) Prop(c, "arr_tavolo_acciaio", fr.P(1.2f + (i + 0.5f) * (Lf - 2.4f) / n, rr), fr.R);
            Row(c, "arr_scaffale", fr.P(Lf - 0.25f, 0.8f), fr.R * 1.25f, Math.Max(1, Mathf.FloorToInt((Lr - 0.4f) / 1.25f)), -fr.F, 0.1);
            if (c.Rng.Chance(0.6)) Prop(c, "san_carrello", fr.P(Lf * 0.5f, Lr * 0.5f), fr.R, 1f, true, 0f, c.Rng.Range(-30f, 30f));
            int lamps = Math.Clamp(Mathf.RoundToInt(Lf / 3.2f), 1, 4);
            for (int i = 0; i < lamps; i++) Tube(c, fr, (i + 0.5f) / lamps * Lf, Lr * 0.5f, 0.8, 6.4f, 9f);
        }

        private static void SalaMedici(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c)));
            float Lf = fr.Lf, Lr = fr.Lr;
            int n = Math.Clamp(Mathf.FloorToInt(Lr / 2.0f), 1, 2);
            for (int i = 0; i < n; i++)
            {
                float r = (i + 0.5f) * Lr / n;
                if (Prop(c, "arr_scrivania", fr.P(Lf - 0.35f, r), -fr.F) != null)
                    Prop(c, "arr_sedia", fr.P(Lf - 1.05f, r + c.Rng.Range(-0.2f, 0.2f)), fr.F, 1f, true, 0f, c.Rng.Range(-35f, 35f));
            }
            bool left = c.Rng.Chance(0.5);
            Prop(c, "arr_scaffale", fr.P(2.6f, left ? 0.3f : Lr - 0.3f), left ? fr.R : -fr.R);
            FloorLamp(c, fr.P(2.2f, left ? Lr - 0.5f : 0.5f), fr.F, c.Rng.Chance(0.6));
            Neon(c, new Vector3(c.Center.X, NeonY(c), c.Center.Z), fr.R, 1.25f, c.Rng.Chance(0.7), 5.0f, 8f);
        }
    }
}
