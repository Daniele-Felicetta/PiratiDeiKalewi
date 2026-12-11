using System;
using Godot;
using PryingEyes.Proc;
using Side = PryingEyes.Proc.Side;
using Theme = PryingEyes.Proc.Theme;

namespace DesertPrototype
{
    // Unity's hotel rooms (RoomKitsAlbergo.cs and RoomKits.Spaces.cs)
    internal static partial class DesertRoomKits
    {
        private static void Corridoio(Ctx c)
        {
            var fr = MakeFrame(c, LongAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            // the middle stays clear: a cart and a palm on opposite walls shut a corridor for the walkable mesh
            float lane = c.Plan.theme == Theme.Albergo ? 0.8f : 0.65f;
            c.Taken.Add(Between(fr.P(0f, Lr * 0.5f - lane), fr.P(Lf, Lr * 0.5f + lane)));
            if (c.Plan.theme == Theme.Teatro) { CorridoioTeatro(c, fr); return; }
            if (c.Plan.theme == Theme.Sanatorio) { CorridoioIstituto(c, fr); return; }
            // a sconce every five metres and a half or so, on one wall and then the other, none before a door
            int n = Math.Max(2, Mathf.RoundToInt(Lf / 5.5f));
            for (int i = 0; i < n; i++)
            {
                float f = (i + 0.5f) / n * Lf;
                bool left = i % 2 == 0;
                if (!Fits(c, Around(fr.P(f, left ? 0.3f : Lr - 0.3f), 0.5f, 0.3f), 0f)) continue;
                Sconce(c, fr.P(f, left ? 0.02f : Lr - 0.02f, 2.1f), left ? fr.R : -fr.R, c.Rng.Chance(0.62));
            }
            if (c.Rng.Chance(0.4)) Prop(c, "arr_carrello", fr.P(Lf * c.Rng.Range(0.2f, 0.8f), c.Rng.Chance(0.5) ? 0.5f : Lr - 0.5f), fr.R, 1f, true, 0f, c.Rng.Range(-20f, 20f));
            if (c.Rng.Chance(0.35)) Prop(c, "arr_palma", fr.P(Lf * c.Rng.Range(0.2f, 0.8f), Lr - 0.45f), -fr.R, 1f, true, 0f, c.Rng.Range(0f, 360f));
        }

        private static void Atrio(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c, RoomKind.Corridoio)));
            float Lf = fr.Lf, Lr = fr.Lr;
            Vector3 toDoor = -fr.F;
            // the reception: the key cabinet against the far wall and one desk before it, free at both ends
            Prop(c, "arr_chiavi", fr.P(Lf - 0.3f, Lr * 0.5f), toDoor, MathF.Min(1f, (Lr - 0.8f) / 5.1f));
            Prop(c, "arr_banco", fr.P(Lf - 1.75f, Lr * 0.5f), toDoor);
            bool left = c.Rng.Chance(0.5);
            float rw = left ? 0.6f : Lr - 0.6f;
            Vector3 inL = left ? fr.R : -fr.R;
            float fs = Lf * 0.42f;
            Prop(c, "arr_divano", fr.P(fs, rw + (left ? 0.1f : -0.1f)), inL);
            Prop(c, "arr_tavolino", fr.P(fs, left ? 2.3f : Lr - 2.3f), inL);
            Prop(c, "arr_poltrona", fr.P(fs - 2.0f, left ? 2.2f : Lr - 2.2f), Turned(-fr.F, left ? 40f : -40f));
            FloorLamp(c, fr.P(fs + 1.7f, rw), inL, c.Rng.Chance(0.7));
            Prop(c, "arr_palma", fr.P(0.7f, 0.7f), fr.F, 1f, true, 0f, c.Rng.Range(0f, 360f));
            Prop(c, "arr_palma", fr.P(0.7f, Lr - 0.7f), fr.F, 1f, true, 0f, c.Rng.Range(0f, 360f));
            Prop(c, "arr_orologio", fr.P(Lf * 0.5f, left ? Lr - 0.3f : 0.3f), left ? -fr.R : fr.R);
            if (c.Rng.Chance(0.5)) Prop(c, "arr_carrello", fr.P(Lf * 0.8f, left ? Lr - 0.6f : 0.6f), left ? -fr.R : fr.R, 1f, true, 0f, c.Rng.Range(-30f, 30f));
            Chandelier(c, c.Center, c.Rng.Chance(0.75));
        }

        private static void Camera(Ctx c, bool suite)
        {
            var rng = c.Rng;
            var fr = MakeFrame(c, Inward(MainSide(c, RoomKind.Corridoio)));
            float Lf = fr.Lf, Lr = fr.Lr;
            bool left = rng.Chance(0.5);
            Vector3 inL = left ? fr.R : -fr.R;                  // from the bed's wall into the room
            float wallR = left ? 0f : Lr, sgn = left ? 1f : -1f;
            float bedF = Mathf.Clamp(Lf - 1.35f - (suite ? 0.4f : 0f), 1.5f, MathF.Max(1.5f, Lf - 1.0f));
            var bed = Prop(c, "arr_letto", fr.P(bedF, wallR + sgn * (Size("arr_letto").d * 0.5f + 0.04f)), inL);
            if (bed != null)
            {
                foreach (float k in new[] { -1f, 1f })
                    Prop(c, "arr_comodino", fr.P(bedF + k * 1.2f, wallR + sgn * 0.25f), inL);
                NightLamp(c, fr.P(bedF + 1.2f, wallR + sgn * 0.25f, 0.55f), rng.Chance(0.5));
            }
            // the wardrobe against the other wall, by the door
            float oppR = left ? Lr : 0f;
            Prop(c, "arr_armadio", fr.P(1.1f, oppR - sgn * 0.35f), -inL);
            // the desk against the far wall and its chair askew
            float dr = Mathf.Clamp(Lr * rng.Range(0.35f, 0.65f), 1.0f, MathF.Max(1.0f, Lr - 1.0f));
            if (Prop(c, "arr_scrivania", fr.P(Lf - 0.35f, dr), -fr.F) != null)
                Prop(c, "arr_sedia", fr.P(Lf - 1.05f, dr + rng.Range(-0.2f, 0.2f)), fr.F, 1f, true, 0f, rng.Range(-35f, 35f));
            if (suite)
            {
                Prop(c, "arr_divano", fr.P(Lf * 0.5f, oppR - sgn * 0.62f), -inL);
                Prop(c, "arr_poltrona", fr.P(Lf * 0.5f + 1.7f, oppR - sgn * 0.8f), -inL, 1f, true, 0f, rng.Range(-25f, 25f));
                Prop(c, "arr_tavolino", fr.P(Lf * 0.5f, oppR - sgn * 1.9f), -inL);
            }
            if (rng.Chance(0.35)) Prop(c, "arr_palma", fr.P(Lf - 0.6f, oppR - sgn * 0.6f), fr.F, 1f, true, 0f, rng.Range(0f, 360f));
            PendantBulb(c, new Vector3(c.Center.X, c.Ceiling - 0.5f, c.Center.Z), rng.Chance(0.6), suite ? 7.5f : 6f, suite ? 11f : 9f);
        }

        private static void Servizio(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c)));
            float Lf = fr.Lf, Lr = fr.Lr;
            Prop(c, "arr_scaffale", fr.P(Lf - 0.25f, Lr * 0.5f), -fr.F, MathF.Min(1f, (Lr - 0.2f) / 1.2f));
            if (Lr > 2.3f && Lf > 2.6f) Prop(c, "arr_carrello", fr.P(Lf * 0.5f, 0.55f), fr.R, 1f, true, 0f, c.Rng.Range(-25f, 25f));
            PendantBulb(c, new Vector3(c.Center.X, c.Ceiling - 0.6f, c.Center.Z), c.Rng.Chance(0.5), 4.5f, 7f);
        }

        private static void Ristorante(Ctx c)
        {
            var fr = MakeFrame(c, LongAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            Prop(c, "arr_banco", fr.P(Lf - 0.8f, Lr * 0.5f), -fr.F);     // the bar
            int nf = Math.Max(1, Mathf.FloorToInt((Lf - 2.6f) / 2.3f)), nr = Math.Max(1, Mathf.FloorToInt((Lr - 1.0f) / 2.3f));
            for (int i = 0; i < nf; i++)
                for (int j = 0; j < nr; j++)
                {
                    if (c.Rng.Chance(0.12)) continue;
                    float f = 1.6f + i * 2.3f + (Lf - 2.6f - nf * 2.3f) * 0.2f, rr = (j + 0.5f) * (Lr / nr);
                    if (Prop(c, "arr_tavolo", fr.P(f, rr), fr.F) == null) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        if (c.Rng.Chance(0.25)) continue;
                        Vector3 dir = k == 0 ? fr.F : k == 1 ? -fr.F : k == 2 ? fr.R : -fr.R;
                        Prop(c, "arr_sedia", fr.P(f, rr) + dir * 0.78f, -dir, 1f, true, 0f, c.Rng.Range(-30f, 30f));
                    }
                }
            int lamps = Math.Max(1, Mathf.RoundToInt(Lf / 5f));
            for (int i = 0; i < lamps; i++)
                Chandelier(c, fr.P((i + 0.5f) / lamps * Lf, Lr * 0.5f), c.Rng.Chance(0.55));
        }

        private static void Cucina(Ctx c)
        {
            var fr = MakeFrame(c, LongAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            int n = Math.Max(1, Mathf.FloorToInt(Lf / 1.9f));
            for (int i = 0; i < n; i++)
                Prop(c, "arr_fornello", fr.P((i + 0.5f) * (Lf / n), Lr - 0.45f), -fr.R);
            for (int i = 0; i < Math.Max(1, n - 1); i++)
                Prop(c, "arr_tavolo_acciaio", fr.P((i + 0.5f) * (Lf / Math.Max(1, n - 1)), Lr * 0.4f), fr.F);
            Prop(c, "arr_scaffale", fr.P(0.3f, 0.3f), fr.F);
            PendantBulb(c, new Vector3(c.Center.X, c.Ceiling - 0.6f, c.Center.Z), c.Rng.Chance(0.55), 7f, 10f);
        }

        private static void SalaBallo(Ctx c)
        {
            var fr = MakeFrame(c, LongAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            Prop(c, "arr_pianoforte", fr.P(Lf - 1.6f, Lr * 0.5f), -fr.F);
            // chairs along the long walls
            int n = Math.Max(2, Mathf.FloorToInt((Lf - 2f) / 1.4f));
            for (int i = 0; i < n; i++)
                foreach (float rr in new[] { 0.4f, Lr - 0.4f })
                {
                    if (c.Rng.Chance(0.3)) continue;
                    Prop(c, "arr_sedia", fr.P(1.2f + i * 1.4f, rr), rr < 1f ? fr.R : -fr.R, 1f, true, 0f, c.Rng.Range(-20f, 20f));
                }
            int lamps = Math.Max(2, Mathf.RoundToInt(Lf / 5.5f));
            for (int i = 0; i < lamps; i++)
                Chandelier(c, fr.P((i + 0.5f) / lamps * Lf, Lr * 0.5f), c.Rng.Chance(0.5));
        }

        // a low monument in the middle, four places to sit round it, a beam from above and four sconces
        private static void Rotonda(Ctx c)
        {
            Prop(c, "chi_fonte", c.Center, PlusZ, 1.3f, false);
            Prop(c, "chi_lampadario", c.Center, PlusZ, 1f, false, c.R.wallH - 1.8f);
            float height = c.R.wallH - 1.1f;
            Spot(c, c.Center + Vector3.Up * height, Vector3.Down, new Color(0.91f, 0.87f, 0.75f),
                45f * MathF.Pow(height / 5.1f, 2f), MathF.Max(c.W, c.D), 140f);
            float orbit = MathF.Min(c.W, c.D) * 0.28f;
            for (int i = 0; i < 4; i++)
            {
                float angle = Mathf.DegToRad(45f + i * 90f);
                var radial = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
                Prop(c, c.R.church ? "chi_panca" : "arr_divano", c.Center + radial * orbit, -radial);
                bool east = i is 0 or 3, north = i < 2;
                var corner = new Vector3(east ? c.R.x1 * 0.1f - c.R.cornerRadius : c.R.x0 * 0.1f + c.R.cornerRadius,
                    c.Floor + 2.6f, north ? c.R.z1 * 0.1f - c.R.cornerRadius : c.R.z0 * 0.1f + c.R.cornerRadius);
                Sconce(c, corner + radial * (c.R.cornerRadius - TH - 0.03f), -radial, true);
            }
        }

        // a green sitting room: pots and armchairs in a ring, the middle and the ways in clear, two floor lamps
        private static void GiardinoInverno(Ctx c)
        {
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.Pi * 0.25f;
                var radial = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
                Vector3 at = c.Center + new Vector3(radial.X * c.W * 0.29f, 0f, radial.Z * c.D * 0.29f);
                Prop(c, "arr_palma", at, -radial, 1.4f);
                if (i % 2 == 0) Prop(c, "arr_poltrona", at - radial * 1.1f, -radial);
            }
            foreach (int side in new[] { -1, 1 })
                FloorLamp(c, c.Center + PlusX * (side * c.W * 0.27f), PlusX * -side, true);
        }
    }
}
