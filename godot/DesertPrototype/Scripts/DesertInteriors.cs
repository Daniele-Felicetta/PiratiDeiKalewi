using System.Collections.Generic;
using Godot;
using GodotKit;
using PryingEyes.Deserto;
using PryingEyes.Proc;
using ProcTheme = PryingEyes.Proc.Theme;

namespace DesertPrototype
{
    /// <summary>The inside of each room by its kind, with the materials of Unity's kit: the translation of the table of
    /// FloorBuilder.StyleOf (walls, floor, ceiling and the dado) and of FloorBuilder.Surface (what a step sounds like).
    /// In Pirati dei Kalewi the rooms of a church are those of a fort (<see cref="Fort"/>).</summary>
    public static class DesertInteriors
    {
        private static readonly Dictionary<string, RoomSurfaces> Made = new();
        private static readonly string[] Damask = { "mur_damasco", "mur_damasco_verde", "mur_damasco_ocra" };

        private static Material Kit(string name) => name == null ? null : Facades.FacadeKit.Kit(name);

        private static RoomSurfaces Set(string floor, string wall, string ceiling, string dado = null, float dadoH = 0f, string trim = null)
        {
            string key = $"{floor}|{wall}|{ceiling}|{dado}|{dadoH}|{trim}";
            if (!Made.TryGetValue(key, out RoomSurfaces s))
                Made[key] = s = new RoomSurfaces
                {
                    Floor = Kit(floor), Wall = Kit(wall), Ceiling = Kit(ceiling), Dado = Kit(dado), DadoHeight = dadoH, Trim = Kit(trim)
                };
            return s;
        }

        /// <summary>The churches of Pirati dei Kalewi are its forts and customs houses (stone outside, like every church of
        /// the sand): inside the same stone, with a deck underfoot, a wainscot of planks and timber overhead; darker below.</summary>
        private static RoomSurfaces Fort(bool below)
        {
            string key = below ? "fort-below" : "fort";
            if (!Made.TryGetValue(key, out RoomSurfaces s))
            {
                float dim = below ? 0.7f : 1f;
                Made[key] = s = new RoomSurfaces
                {
                    Wall = Facades.FacadeKit.Tinted("mur_pietra", new Color(1.25f * dim, 1.12f * dim, 0.96f * dim), key),
                    Floor = Facades.FacadeKit.Tinted("legno_ponte", new Color(1.70f * dim, 1.50f * dim, 1.30f * dim), key + "-deck"),
                    Ceiling = Facades.FacadeKit.Tinted("legno_scafo", new Color(2.30f * dim, 2.00f * dim, 1.70f * dim), key + "-beams"),
                    Dado = Facades.FacadeKit.Tinted("legno_scafo", new Color(1.95f * dim, 1.70f * dim, 1.50f * dim), key + "-wainscot"),
                    DadoHeight = 1.05f,
                    Trim = Facades.FacadeKit.Tinted("legno_scafo", new Color(2.80f * dim, 2.40f * dim, 2.05f * dim), key + "-rail")
                };
            }
            return s;
        }

        private static string Marble(Room r) => ((r.id + r.variant) & 1) == 1 ? "pav_marmo_venato" : "pav_marmo";

        public static RoomSurfaces Of(Room r, ProcTheme theme, bool catacomb)
        {
            if (r.church && PryingEyes.Edition.Pirate) return Fort(r.kind == RoomKind.Cripta);
            int v = r.variant < 0 ? -r.variant : r.variant;
            switch (r.kind)
            {
                case RoomKind.Atrio:
                case RoomKind.Rotonda:
                case RoomKind.GiardinoInverno:
                case RoomKind.Foyer:
                    return Set(Marble(r), Damask[0], "sof_intonaco", "mur_boiserie", 1.3f, "cornice_legno");
                case RoomKind.Corridoio:
                case RoomKind.Galleria:
                    if (theme == ProcTheme.Sanatorio) return Set("pav_linoleo", "mur_intonaco_freddo", "sof_intonaco", "mur_vernice_verde", 1.4f, "mur_intonaco_freddo");
                    if (theme == ProcTheme.Teatro) return Set("pav_servizio", "mur_intonaco_nero", "sof_scuro");
                    return Set("pav_moquette", Damask[v % 3], "sof_intonaco", "mur_boiserie", 1.15f, "cornice_legno");
                case RoomKind.Camera:
                case RoomKind.Suite:
                    return Set(v % 3 == 0 ? "pav_moquette" : "pav_parquet", Damask[(v / 3) % 3], "sof_intonaco", "mur_boiserie", 1.0f, "cornice_legno");
                case RoomKind.Ristorante:
                    return Set("pav_parquet", Damask[(v / 3) % 3], "sof_intonaco", "mur_boiserie", 1.3f, "cornice_legno");
                case RoomKind.SalaBallo:
                    return Set(Marble(r), Damask[(v / 3) % 3], "sof_intonaco", "mur_boiserie", 1.3f, "cornice_legno");
                case RoomKind.Cucina: return Set("pav_piastrelle", "mur_intonaco", "sof_intonaco", "mur_piastrelle", 1.9f, "mur_intonaco");
                case RoomKind.Servizio: return Set("pav_servizio", "mur_intonaco", "sof_intonaco");
                case RoomKind.Nartece:
                case RoomKind.Navata:
                case RoomKind.Navatella:
                case RoomKind.Campanile:
                    return Set("pav_lastre", "mur_pietra", "sof_legno");
                case RoomKind.Cappella:
                case RoomKind.Presbiterio:
                    return Set("pav_lastre", "mur_pietra", "sof_volta");
                case RoomKind.Sacrestia: return Set("pav_parquet", "mur_intonaco", "sof_intonaco", "mur_boiserie", 1.4f, "cornice_legno");
                case RoomKind.Cripta:
                case RoomKind.Sepolcreto:
                    return Set("pav_cripta", "mur_cripta", "sof_volta");
                // the theatre: red velvet and dark wood in the hall, black and dust behind the curtain
                case RoomKind.Platea: return Set("pav_moquetta", "mur_velluto", "sof_scuro", "mur_boiserie", 1.5f, "cornice_legno");
                case RoomKind.Palco: return Set("pav_moquetta", "mur_velluto", "sof_scuro", "mur_boiserie", 1.0f, "cornice_legno");
                case RoomKind.Palcoscenico: return Set("pav_palco", "mur_intonaco_nero", "sof_scuro");
                case RoomKind.Camerino: return Set("pav_parquet", Damask[1], "sof_intonaco", "mur_boiserie", 1.0f, "cornice_legno");
                case RoomKind.Ridotto: return Set("pav_parquet", Damask[2], "sof_intonaco", "mur_boiserie", 1.1f, "cornice_legno");
                case RoomKind.Deposito: return Set("pav_servizio", "mur_intonaco_nero", "sof_scuro");
                // the institute: lino, green paint and cold plaster; white tiles where one operates and washes
                case RoomKind.Accettazione:
                case RoomKind.Corsia:
                    return Set("pav_linoleo", "mur_intonaco_freddo", "sof_intonaco", "mur_vernice_verde", 1.5f, "mur_intonaco_freddo");
                case RoomKind.Degenza: return Set("pav_linoleo", "mur_intonaco_freddo", "sof_intonaco", "mur_vernice_verde", 1.4f, "mur_intonaco_freddo");
                case RoomKind.Cella: return Set("pav_servizio", "mur_vernice_verde", "sof_scuro");
                case RoomKind.Obitorio: return Set("pav_piastrelle", "mur_intonaco_freddo", "sof_intonaco", "mur_piastrelle", 2.1f, "mur_intonaco_freddo");
                case RoomKind.Refettorio: return Set("pav_linoleo", "mur_intonaco_freddo", "sof_intonaco", "mur_vernice_verde", 1.3f, "mur_intonaco_freddo");
                case RoomKind.SalaOperatoria: return Set("pav_piastrelle", "mur_piastrelle", "sof_intonaco");
                case RoomKind.Lavanderia: return Set("pav_piastrelle", "mur_intonaco_freddo", "sof_intonaco", "mur_piastrelle", 1.9f, "mur_intonaco_freddo");
                case RoomKind.Archivio:
                case RoomKind.SalaMedici:
                    return Set("pav_parquet", "mur_intonaco_freddo", "sof_intonaco", "mur_boiserie", 1.3f, "cornice_legno");
                // the count's wardrobe
                case RoomKind.SalaArmadi: return Set("pav_parquet", Damask[1], "sof_legno", "mur_boiserie", 1.6f, "cornice_legno");
                case RoomKind.Sartoria: return Set("pav_parquet", "mur_intonaco", "sof_intonaco", "mur_boiserie", 1.2f, "cornice_legno");
                case RoomKind.Spogliatoio: return Set(Marble(r), Damask[2], "sof_intonaco", "mur_boiserie", 1.5f, "cornice_legno");
                case RoomKind.Forgia: return Set("pav_lastre", "mur_pietra", "sof_scuro");
                case RoomKind.Terrazza:
                case RoomKind.Sagrato:
                    return Set("pav_lastre", "mur_pietra", "sof_intonaco");
                case RoomKind.Ascensore:
                    // in the catacombs the cabin is the landing of a stone stair
                    return catacomb ? Set("pav_cripta", "mur_cripta", "sof_volta") : Set("pav_servizio", "mur_boiserie", "mur_boiserie");
                default: return null;   // the building's own
            }
        }

        /// <summary>What a step on this room's floor is heard as (FloorBuilder.Surface).</summary>
        public static DesertSurfaceKind StepOn(Room r, ProcTheme theme)
        {
            if (r.church && PryingEyes.Edition.Pirate) return DesertSurfaceKind.Wood;
            if (!r.church && theme == ProcTheme.Teatro)
                switch (r.kind)
                {
                    case RoomKind.Platea: case RoomKind.Palco: return DesertSurfaceKind.Carpet;
                    case RoomKind.Palcoscenico: case RoomKind.Camerino: case RoomKind.Ridotto: return DesertSurfaceKind.Wood;
                    default: return DesertSurfaceKind.Stone;
                }
            if (!r.church && theme == ProcTheme.Sanatorio)
                return r.kind == RoomKind.Archivio || r.kind == RoomKind.SalaMedici ? DesertSurfaceKind.Wood : DesertSurfaceKind.Stone;
            if (theme == ProcTheme.Guardaroba)
                switch (r.kind)
                {
                    case RoomKind.SalaArmadi: case RoomKind.Sartoria: case RoomKind.Spogliatoio: return DesertSurfaceKind.Wood;
                    default: return DesertSurfaceKind.Stone;
                }
            switch (r.kind)
            {
                case RoomKind.Corridoio: case RoomKind.Galleria: return DesertSurfaceKind.Carpet;
                case RoomKind.Camera: case RoomKind.Suite: return r.variant % 3 == 0 ? DesertSurfaceKind.Carpet : DesertSurfaceKind.Wood;
                case RoomKind.Ristorante: case RoomKind.Sacrestia: return DesertSurfaceKind.Wood;
                default: return DesertSurfaceKind.Stone;
            }
        }

        /// <summary>The floor under these feet in a floor plan standing at floorY (null: not in a room of it).</summary>
        public static DesertSurfaceKind? StepIn(Plan plan, float floorY, Vector3 feet)
        {
            if (plan == null || feet.Y < floorY - 0.6f || feet.Y > floorY + 2.5f) return null;
            foreach (Room r in plan.rooms)
                if (!r.Open && feet.X >= r.x0 * 0.1f && feet.X <= r.x1 * 0.1f && feet.Z >= r.z0 * 0.1f && feet.Z <= r.z1 * 0.1f)
                    return StepOn(r, plan.theme);
            return null;
        }

        /// <summary>The floor under these feet inside a building of the desert (null: out of doors).</summary>
        public static DesertSurfaceKind? StepInSite(Vector3 feet)
        {
            Site s = DesertWorld.SiteOf(DesertWorld.CellOf(feet.X), DesertWorld.CellOf(feet.Z));
            if (s == null || feet.X < s.fx0 - 1f || feet.X > s.fx1 + 1f || feet.Z < s.fz0 - 1f || feet.Z > s.fz1 + 1f) return null;
            if (!s.IsStack) return StepIn(s.plan, s.padY, feet);
            for (int u = 0; u < s.LevelCount; u++)
                if (StepIn(s.levels[u], s.LevelY(u), feet) is { } found) return found;
            return null;
        }
    }
}
