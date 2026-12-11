using System;
using Godot;
using PryingEyes.Proc;
using Side = PryingEyes.Proc.Side;

namespace DesertPrototype
{
    // Unity's church rooms (RoomKitsChiesa.cs)
    internal static partial class DesertRoomKits
    {
        // two candle sconces by every pointed arch between rooms of the church
        private static void PortalCandles(Ctx c)
        {
            if (c.R.kind is not (RoomKind.Nartece or RoomKind.Navata or RoomKind.Presbiterio or RoomKind.Cappella)) return;
            foreach (Side side in Sides)
            {
                var openings = c.Plan.OpeningsOn(c.R, side);
                Vector3 inward = Inward(side);
                foreach (var o in openings)
                {
                    if (o.style != OpenStyle.Arco || o.b < 0) continue;
                    var other = Other(c, o);
                    if (!other.church) continue;
                    foreach (float s in new[] { o.Lo * 0.1f - 0.62f, o.Hi * 0.1f + 0.62f })
                    {
                        // the open leaf takes the right side of the narthex: a candle behind it would light it from inside
                        Vector3 along = o.alongX ? PlusX : PlusZ;
                        if (c.R.kind == RoomKind.Nartece && other.kind == RoomKind.Navata
                            && Vector3.Up.Cross(-inward).Dot(along) * (s - o.center * 0.1f) > 0f) continue;
                        if (s < (o.alongX ? c.Ix0 : c.Iz0) + 0.35f || s > (o.alongX ? c.Ix1 : c.Iz1) - 0.35f) continue;
                        if (openings.Exists(h => s > h.Lo * 0.1f - 0.18f && s < h.Hi * 0.1f + 0.18f)) continue;
                        Vector3 wall = o.alongX ? new Vector3(s, c.Floor + 1.67f, o.line * 0.1f) : new Vector3(o.line * 0.1f, c.Floor + 1.67f, s);
                        Sconce(c, wall + inward * (TH + 0.008f), inward, true, 0.44f, 4.8f, true);
                    }
                }
            }
        }

        private static void Navata(Ctx c)
        {
            var fr = MakeFrame(c, ChurchAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            const float aisleHalf = 1.25f;
            // the middle aisle stays clear, and before every opening of the long walls a lane up to it: without them the
            // files of pews shut the chapels into pockets
            c.Taken.Add(Between(fr.P(0f, Lr * 0.5f - 1.15f), fr.P(Lf, Lr * 0.5f + 1.15f)));
            foreach (var (side, o) in Doors(c))
            {
                Vector3 inward = Inward(side);
                if (MathF.Abs(inward.Dot(fr.R)) < 0.5f) continue;       // the long walls only
                Vector3 at = WallPoint(c, side, o.center * 0.1f);
                float fo = (at - fr.O).Dot(fr.F);
                float hw = o.style == OpenStyle.Arcata ? 1.25f : o.width * 0.05f + 0.55f;
                bool near = (at - fr.O).Dot(fr.R) < Lr * 0.5f;
                c.Taken.Add(Between(fr.P(fo - hw, near ? 0f : Lr * 0.5f), fr.P(fo + hw, near ? Lr * 0.5f : Lr)));
            }
            float block = Lr * 0.5f - aisleHalf - 1.18f - 0.26f;
            float sx = Mathf.Clamp(block / Size("chi_panca").w, 0.42f, 1f);
            float pewW = 2.6f * sx;
            const float f0 = 2.8f;
            int rows = Math.Max(0, Mathf.FloorToInt((Lf - 7.8f - f0) / 1.38f) + 1);
            int crooked = rows > 3 && c.Rng.Chance(0.55) ? c.Rng.Range(1, rows - 1) : -1;     // one pew askew
            float crookedSide = c.Rng.Chance(0.5) ? -1f : 1f;
            for (int i = 0; i < rows; i++)
            {
                float f = f0 + i * 1.38f;
                foreach (float side in new[] { -1f, 1f })
                {
                    if (c.Rng.Chance(0.08)) continue;             // a pew carried off
                    if (i == crooked && side == crookedSide)
                    {
                        Prop(c, "chi_panca", fr.P(f + 0.1f, Lr * 0.5f + side * (aisleHalf + pewW * 0.5f + 0.15f)), fr.F, sx, true, 0f, side * c.Rng.Range(14f, 24f));
                        continue;
                    }
                    float rr = Lr * 0.5f + side * (aisleHalf + pewW * 0.5f + 0.12f + c.Rng.Range(0f, 0.12f));
                    Prop(c, "chi_panca", fr.P(f, rr), fr.F, sx, true, 0f, c.Rng.Range(-2.5f, 2.5f));     // facing the altar
                }
            }
            // candlesticks by the way in and before the altar, beside the aisle
            foreach (float f in new[] { 1.3f, Lf - 6.2f, Lf - 4.4f })
                foreach (float side in new[] { -1f, 1f })
                    if (c.Rng.Chance(0.75)) Candle(c, "chi_candelabro", fr.P(f, Lr * 0.5f + side * 2.2f), fr.R * -side, c.Rng.Chance(0.65));
            int crowns = Math.Max(1, Mathf.RoundToInt((Lf - 6f) / 8f));
            for (int i = 0; i < crowns; i++)
                Crown(c, fr.P(5f + i * ((Lf - 11f) / Math.Max(1, crowns - 1) + (crowns == 1 ? 1f : 0f)), Lr * 0.5f, c.R.wallH - 0.5f), c.Rng.Chance(0.6));
            Prop(c, "chi_pulpito", fr.P(Lf - 3.4f, Lr - 0.95f), -fr.R);
            if (c.Rng.Chance(0.5)) Prop(c, "chi_statua", fr.P(Lf - 0.7f, 0.9f), fr.R);
        }

        private static void Presbiterio(Ctx c)
        {
            var fr = MakeFrame(c, ChurchAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            Prop(c, "chi_pala", fr.P(Lf - 0.3f, Lr * 0.5f), -fr.F, 1f, !FarWallBlind(c, fr.F));
            Prop(c, "chi_altare", fr.P(Lf - 2.2f, Lr * 0.5f), -fr.F);
            Candle(c, "chi_candelabro", fr.P(Lf - 2.0f, Lr * 0.5f - 2.0f), -fr.F, true);
            Candle(c, "chi_candelabro", fr.P(Lf - 2.0f, Lr * 0.5f + 2.0f), -fr.F, true);
            Candle(c, "chi_candelabro", fr.P(Lf - 4.2f, Lr * 0.5f - 1.4f), -fr.F, c.Rng.Chance(0.6));
            Candle(c, "chi_candelabro", fr.P(Lf - 4.2f, Lr * 0.5f + 1.4f), -fr.F, c.Rng.Chance(0.6));
            // the choir stalls along the side walls
            int stalls = Math.Max(1, Mathf.FloorToInt((Lf - 3.2f) / 2.9f));
            for (int i = 0; i < stalls; i++)
            {
                float f = 1.0f + i * 2.9f + 1.45f;
                Prop(c, "chi_stallo", fr.P(f, 0.55f), fr.R);
                Prop(c, "chi_stallo", fr.P(f, Lr - 0.55f), -fr.R);
            }
            if (c.Rng.Chance(0.6)) Prop(c, "chi_organo", fr.P(2.4f, c.Rng.Chance(0.5) ? 0.8f : Lr - 0.8f), fr.R);
            Prop(c, "chi_statua", fr.P(Lf - 0.7f, 0.9f), fr.R);
            Prop(c, "chi_statua", fr.P(Lf - 0.7f, Lr - 0.9f), -fr.R);
            // the lamp of the sanctuary: red and low
            Lamp(c, fr.P(Lf - 2.4f, Lr * 0.5f, 3.2f), new Color(1f, 0.15f, 0.1f), 4f, 7f);
        }

        private static void Cappella(Ctx c)
        {
            var fr = MakeFrame(c, Inward(AltarEntrance(c)));
            float Lf = fr.Lf, Lr = fr.Lr;
            Vector3 toDoor = -fr.F;
            Prop(c, "chi_pala", fr.P(Lf - 0.28f, Lr * 0.5f), toDoor, MathF.Min(1f, (Lr - 0.3f) / 3.4f), !FarWallBlind(c, fr.F));
            Prop(c, "chi_altare", fr.P(Lf - 1.15f, Lr * 0.5f), toDoor, MathF.Min(1f, (Lr - 0.4f) / 2.4f));
            Candle(c, "chi_ceri", fr.P(Lf - 1.0f, Lr * 0.5f - 1.5f), toDoor, c.Rng.Chance(0.7));
            Candle(c, "chi_ceri", fr.P(Lf - 1.0f, Lr * 0.5f + 1.5f), toDoor, c.Rng.Chance(0.7));
            Prop(c, "chi_inginocchiatoio", fr.P(Lf - 2.4f, Lr * 0.5f - 0.5f), fr.F, 1f, true, 0f, c.Rng.Range(-10f, 10f));
            if (c.Rng.Chance(0.6)) Prop(c, "chi_inginocchiatoio", fr.P(Lf - 2.6f, Lr * 0.5f + 0.7f), fr.F, 1f, true, 0f, c.Rng.Range(-10f, 10f));
            if (c.Rng.Chance(0.5)) Prop(c, "chi_statua", fr.P(Lf - 0.5f, 0.5f), fr.R);
        }

        private static void Nartece(Ctx c)
        {
            var fr = MakeFrame(c, ChurchAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            Prop(c, "chi_fonte", fr.P(Lf * 0.5f, Lr * 0.5f - 4.5f), fr.F);
            Prop(c, "chi_fonte", fr.P(Lf * 0.5f, Lr * 0.5f + 4.5f), fr.F, 1f, true, 0f, 37f);
            Prop(c, "chi_statua", fr.P(Lf * 0.62f, 0.63f), fr.R);
            Prop(c, "chi_statua", fr.P(Lf * 0.38f, Lr - 0.58f), -fr.R);
            Candle(c, "chi_ceri", fr.P(0.4f, Lr * 0.5f - 2.0f), fr.F, c.Rng.Chance(0.7));
            Candle(c, "chi_ceri", fr.P(0.4f, Lr * 0.5f + 2.0f), fr.F, c.Rng.Chance(0.7));
            for (int i = 0; i < 2; i++)
                Prop(c, "chi_panca", fr.P(0.55f, Lr * 0.5f + (i == 0 ? -5.5f : 5.5f)), fr.F);
            Candle(c, "chi_candelabro", fr.P(Lf * 0.54f, 0.85f), fr.F, c.Rng.Chance(0.8));
            Candle(c, "chi_candelabro", fr.P(Lf * 0.54f, Lr - 0.85f), fr.F, c.Rng.Chance(0.8));
        }

        private static void Navatella(Ctx c)
        {
            var fr = MakeFrame(c, ChurchAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            // which side is the arcade: the one towards the nave
            var nave = c.Plan.FindIn(RoomKind.Navata, c.R.unit);
            Vector3 toNave = nave != null ? new Vector3(nave.CenterX - c.R.CenterX, 0f, nave.CenterZ - c.R.CenterZ) : fr.R;
            bool right = toNave.Dot(fr.R) > 0f;
            float outer = right ? 0f : Lr, sgn = right ? 1f : -1f;
            Vector3 inw = right ? fr.R : -fr.R;
            float bay = Facades.FloorBuilder.Bay;
            int bays = Mathf.RoundToInt(Lf / bay);
            for (int b = 1; b < bays; b++)
            {
                float f = b * bay, roll = c.Rng.Range(0f, 1f);
                if (roll < 0.35f) Prop(c, "chi_confessionale", fr.P(f, outer + sgn * 0.62f), inw);
                else if (roll < 0.6f) Prop(c, "chi_statua", fr.P(f, outer + sgn * 0.5f), inw);
                else if (roll < 0.8f) Candle(c, "chi_ceri", fr.P(f, outer + sgn * 0.3f), inw, c.Rng.Chance(0.7));
            }
            for (int b = 0; b < bays; b++)
                if (c.Rng.Chance(0.3)) Candle(c, "chi_candelabro", fr.P((b + 0.5f) * bay + 1.0f, Lr * 0.5f), inw, c.Rng.Chance(0.6), false);
            if (c.Rng.Chance(0.5)) Prop(c, "chi_panca", fr.P(Lf * c.Rng.Range(0.2f, 0.8f), outer + sgn * 0.5f), inw);
        }

        private static void Sacrestia(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c, RoomKind.Presbiterio)));
            float Lf = fr.Lf, Lr = fr.Lr;
            Prop(c, "arr_armadio", fr.P(Lf - 0.35f, 0.9f), -fr.F);
            Prop(c, "arr_armadio", fr.P(Lf - 0.35f, Lr - 0.9f), -fr.F);
            Prop(c, "arr_scrivania", fr.P(Lf * 0.5f, Lr * 0.5f), fr.F);
            Prop(c, "arr_sedia", fr.P(Lf * 0.5f - 0.8f, Lr * 0.5f + c.Rng.Range(-0.2f, 0.2f)), fr.F, 1f, true, 0f, c.Rng.Range(-40f, 40f));
            Candle(c, "chi_ceri", fr.P(0.4f, 0.5f), fr.F, c.Rng.Chance(0.75));
            if (c.Rng.Chance(0.5)) Prop(c, "chi_inginocchiatoio", fr.P(1.2f, Lr - 0.6f), -fr.R);
            PendantBulb(c, new Vector3(c.Center.X, c.Ceiling - 0.6f, c.Center.Z), c.Rng.Chance(0.5), 5f, 8f);
        }

        private static void Cripta(Ctx c)
        {
            var fr = MakeFrame(c, LongAxis(c));
            float Lf = fr.Lf, Lr = fr.Lr;
            int n = Math.Max(1, Mathf.FloorToInt((Lf - 1.2f) / 3.0f));
            foreach (float share in new[] { 0.28f, 0.72f })
                for (int i = 0; i < n; i++)
                {
                    if (c.Rng.Chance(0.12)) continue;
                    // a sarcophagus is long along its width: turned to follow the axis
                    Prop(c, "chi_sarcofago", fr.P(2.7f + i * 3.0f, Lr * share), fr.R, 1f, true, 0f, c.Rng.Range(-4f, 4f));
                }
            for (int i = 0; i < 3; i++)
                Candle(c, "chi_ceri", fr.P(c.Rng.Range(0.8f, Lf - 0.8f), c.Rng.Chance(0.5) ? 0.4f : Lr - 0.4f), fr.R, c.Rng.Chance(0.6));
            Lamp(c, c.Center + Vector3.Up * (c.R.wallH - 0.4f), new Color(0.9f, 0.68f, 0.45f), 4f, 8f, true);
        }

        private static void Campanile(Ctx c)
        {
            var fr = MakeFrame(c, Inward(MainSide(c)));
            Candle(c, "chi_candelabro", fr.P(fr.Lf * 0.5f, fr.Lr * 0.5f), fr.F, c.Rng.Chance(0.7), false);
            Lamp(c, c.Center + Vector3.Up * 4.4f, new Color(0.7f, 0.8f, 1f), 4f, 10f);     // the moon through the belfry
        }
    }
}
