using System;
using Godot;
using GodotKit;
using PryingEyes;

namespace DesertPrototype
{
    /// <summary>What the game puts on the kit's menus: the words of the Grand Hotel, its guide and its engraved
    /// eye; in Pirati dei Kalewi the ship's words and its wheel.</summary>
    internal static class DesertMenuArt
    {
        public static MenuBranding Branding() => new()
        {
            House = Edition.T("GRAND HOTEL / IL DESERTO"),
            Motto = Edition.T("NESSUNA STANZA È VUOTA"),
            Kicker = Edition.T("IL VOSTRO SOGGIORNO COMINCIA QUI"),
            TitleLines = new[] { Edition.T("PRYING"), Edition.T("EYES") },
            TitleSize = Edition.Pirate ? 62 : 79,
            Subtitle = Edition.T("Il Grand Hotel non chiude mai."),
            Tagline = Edition.T("Voi guardate. Lui vi vede."),
            Version = ProjectSettings.GetSetting("application/config/version", "ANTEPRIMA GODOT").AsString(),
            SettingsTitle = Edition.T("Il vostro soggiorno"),
            SettingsKicker = Edition.T("IMPOSTAZIONI   /   REGISTRO PERSONALE"),
            GuideKicker = Edition.T("COME SI GIOCA   /   GUIDA DELL'OSPITE"),
            Tips = Edition.Pirate ? new[]
            {
                "Alt (o R3 tenuto) lancia il rampino: si aggancia a rocce, alberi e scafi.",
                "Le armi appese ai muri si comprano con F (o tieni X): il cartello dice il prezzo.",
                "T (o croce su) accende la torcia; quando si indebolisce, Y cambia la pila.",
                Edition.T("M apre la mappa, Tab il registro."),
                "Chi muore perde metà dei punti e l'ultimo perk: spendeteli prima di allontanarvi.",
                "Abbatti i tiratori sulle corde per rallentare una nave-isola nemica, poi sali dalla corda di poppa.",
                "Spingarde sui fianchi e granatieri sul ponte: muoviti di lato quando vedi la miccia accendersi.",
                "Conquista una nave nemica ripulendo ponte, stiva e ponte cannoni: il bottino resta ad attenderti.",
                "Premi 3 per estrarre la sciabola d'abbordaggio: tieni Mouse dx per parare i colpi, Maiusc+Click per un fendente pesante.",
                "Usa i cannoni sulle fiancate della tua isola con F (R cambia palla piena / incatenata) per affondare le navi nemiche.",
                "Segui la X rossa sulla mappa per dissotterrare tesori sepolti e completare le Taglie della spedizione."
            } : new[]
            {
                "Alt lancia il rampino: si aggancia a quello che inquadri.",
                "Le armi appese ai muri si comprano con F: il cartello dice il prezzo.",
                "T accende la torcia; quando si indebolisce, Y cambia la pila.",
                Edition.T("M apre la mappa, Tab il registro."),
                "Chi muore perde metà dei punti e l'ultimo perk: spendeteli prima di allontanarvi.",
                Edition.T("Torri, catacombe e dungeon custodiscono i boss.")
            },
            RestartText = "Ricomincia nel deserto",
            StayText = "Resta nel deserto",
            LeaveNote = Edition.T("La cattedrale, il magazzino e i veicoli acquistati restano salvati nel personaggio.\nPunti, armi in mano e perk della spedizione in corso andranno persi."),
            RespawnText = Edition.T("Rinasci alla scalinata della cattedrale"),
            DeathNote = Edition.T("Le moto rimaste nel deserto tornano al garage della cattedrale."),
            CharactersNote = Edition.T("Ogni personaggio ha il suo nome, il suo livello e la sua cattedrale: si sceglie con un clic."),
            GuideTitle = "Il deserto",
            Guide = new[]
            {
                new MenuGuidePage
                {
                    Title = "Obiettivo",
                    Text = Edition.T("Esplorate le terre attorno alla cattedrale: scalate le torri, scendete nelle catacombe, vincete i dungeon e abbattete i boss.\n\nDa soli, la cattedrale vola sull'Isola: assoldate gli uomini alla corda, usate l'ascensore o lo scivolo.\n\nArmi migliori, perk (Biblioteca) e grimori si acquistano coi punti.\nChi muore perde metà dei punti e l'ultimo perk.")
                },
                new MenuGuidePage
                {
                    Title = "Tastiera",
                    Columns = new[]
                    {
                        "#MOVIMENTO\nW A S D|Muoviti\nMaiusc|Corri\nC / Ctrl|Abbassati\nSpazio|Salta, aliante\nAlt|Rampino\n"
                            + "Q / E in mira|Sporgiti\nF|Usa, cannoni, scava, moto\n\n#COMBATTIMENTO\nMouse sx|Spara / fendente\nMouse dx|Mira / parata\nR|Ricarica / munizione cannone\n"
                            + "1 / 2 / 3|Armi / Sciabola\nB|Modo di fuoco\nV|Coltello\nI|Ispeziona arma",
                        Edition.T("#EQUIPAGGIAMENTO\nZ (o 3)|Acqua santa\n4|Carillon\n5|Mina\nT|Torcia\nY|Cambia la pila\n\n#MAGIE\nQ|Magia\nX|Sigillo\nG|Occhio della Torre"),
                        Edition.T("#ORIENTARSI\nM|Mappa\nTab|Registro\nF8|Tabellone\n\n#ALTRO\nF5|Visuale\nEsc|Pausa")
                    }
                },
                new MenuGuidePage
                {
                    Title = "Controller",
                    Columns = new[]
                    {
                        "#MOVIMENTO\nLevetta sx|Muoviti\nL3|Corri\nLevetta dx|Guarda\nA|Salta, aliante\nB|Abbassati\n"
                            + "R3 tenuta|Rampino\n\n#COMBATTIMENTO\nRT|Spara\nLT|Mira\nX|Ricarica\nX tenuto|Usa\nY|Cambia arma\n"
                            + "Y tenuto|Modo di fuoco\nR3 tocco|Coltello",
                        Edition.T("#MAGIE E ATTREZZI\nLB|Magia\nLB tenuto|Sigillo\nRB|Acqua santa\nCroce giù|Carillon\n... tenuta|Mina\nCroce sx|Sigillo seguente\n... tenuta|Visuale\nCroce dx|Magia seguente\n... tenuta|Occhio della Torre\nCroce su|Torcia\n... tenuta|Cambia la pila"),
                        Edition.T("#ALTRO\nBack|Registro e mappa\n... tenuto|Tabellone\nStart|Pausa\n\n#IN MOTO\nRB o L3|Turbo\nA|Freno\nR3|Clacson")
                    },
                    Footnote = Edition.T("Nel registro: croce o levetta scelgono, A conferma, LB e RB cambiano pagina, B o Back chiudono.\nA terra (schermo condiviso): tieni X per rialzarti da solo, una volta al giorno; un compagno ti rialza tenendo X accanto a te.")
                }
            },
            Picture = menu => Edition.Pirate ? new IslandShipPicture { Menu = menu } : new HotelEye { Menu = menu },
            Palette = Edition.Pirate ? PirateMenuLook.Palette() : null,
            Backdrop = Edition.Pirate ? menu => new PirateBackdrop { Menu = menu } : null
        };
    }

    /// <summary>The eye under the arches, drawn in thin brass and patina on the menus' page: it looks at what the player
    /// points at or has chosen, and blinks. It keeps still when the player turns movement off.</summary>
    public sealed partial class HotelEye : Control
    {
        public PauseMenuHud Menu;

        private static readonly Color Gold = new(0.69f, 0.53f, 0.30f, 0.75f);
        private static readonly Color Patina = new(0.19f, 0.36f, 0.33f, 0.55f);
        private static readonly Vector2 Centre = new(918f, 334f);          // on the page
        private Vector2 _gaze, _mouse;
        private float _time, _lid = 1f, _blink = -1f, _wait = 4f, _stirred = -10f;

        public override void _Process(double delta)
        {
            if (!IsVisibleInTree()) return;
            float dt = (float)delta;
            if (Menu.Settings.MotionIntensity <= 0.01f)
            {
                if (_gaze == Vector2.Zero && _lid == 1f) return;
                _gaze = Vector2.Zero;
                _lid = 1f;
                _blink = -1f;
                QueueRedraw();
                return;
            }
            _time += dt;

            float k = Mathf.Max(0.01f, Size.X / 1280f);
            Vector2 mouse = GetLocalMousePosition() / k;
            if (mouse.DistanceSquaredTo(_mouse) > 4f) _stirred = _time;
            _mouse = mouse;
            Vector2 at = mouse;
            // with the mouse still, it follows the entry under the keys or the pad
            if (_time - _stirred > 2f && GetViewport().GuiGetFocusOwner() is Control chosen)
                at = (chosen.GetGlobalRect().GetCenter() - GlobalPosition) / k;
            var towards = ((at - Centre) / 420f).LimitLength(1f);
            _gaze = _gaze.Lerp(towards, 1f - Mathf.Exp(-6f * dt));

            _wait -= dt;
            if (_wait <= 0f && _blink < 0f)
            {
                _blink = 0f;
                _wait = (float)GD.RandRange(3.5, 8.0);
            }
            if (_blink >= 0f)
            {
                _blink += dt / 0.30f;
                _lid = 1f - 0.94f * Mathf.Sin(Mathf.Clamp(_blink, 0f, 1f) * Mathf.Pi);
                if (_blink >= 1f)
                {
                    _blink = -1f;
                    _lid = 1f;
                }
            }
            QueueRedraw();
        }

        public override void _Draw()
        {
            float k = Size.X / 1280f, line = Mathf.Max(1f, k);
            Vector2 centre = Centre * k;
            Vector2 U(float x, float y) => centre + new Vector2(x, y) * k;

            // the arches and their posts
            Vector2 springing = U(0f, -15f);
            for (int i = 0; i < 5; i++)
            {
                float r = (185f + 10f * i) * k;
                DrawArc(springing, r, Mathf.Pi, Mathf.Tau, 72, i == 0 ? Gold : Patina, line, true);
                var post = new Color(Gold, Gold.A * 0.28f);
                for (int side = -1; side <= 1; side += 2)
                    DrawLine(springing + new Vector2(side * r, 0f), new Vector2(springing.X + side * r, centre.Y + 205f * k), post, line);
            }
            for (int i = 0; i <= 24; i++)
            {
                var direction = Vector2.FromAngle(Mathf.Pi + i * Mathf.Pi / 24f);
                DrawLine(springing + direction * 190f * k, springing + direction * 219f * k, Patina, line);
            }
            DrawLine(U(0f, -219f), U(0f, -105f), Gold, line);
            DrawLine(U(-7f, -210f), U(7f, -210f), Gold, line);

            // the lids
            var edge = new Vector2[65];
            for (int i = 0; i < 3; i++)
                for (int side = -1; side <= 1; side += 2)
                {
                    float height = (75f + 9f * i) * _lid;
                    for (int j = 0; j <= 64; j++)
                        edge[j] = U(-175f + 350f * j / 64f, -9f + side * height * Mathf.Sin(Mathf.Pi * j / 64f));
                    DrawPolyline(edge, i == 0 ? Gold : Patina, line, true);
                }

            // the iris turns to what it watches, and flattens under the closing lids
            float drift = Menu.Settings.MotionIntensity > 0.01f ? Mathf.Sin(_time * 0.23f) * 4f : 0f;
            DrawSetTransform(U(_gaze.X * 14f + drift, -9f + _gaze.Y * 6f * _lid), 0f, new Vector2(1f, _lid));
            for (int i = 0; i < 4; i++)
                DrawArc(Vector2.Zero, (62f + 6f * i) * k, 0f, Mathf.Tau, 96, i % 2 == 0 ? Gold : Patina, line, true);
            var ray = new Color(Gold, 0.55f);
            for (int i = 0; i < 96; i++)
            {
                var direction = Vector2.FromAngle(i * Mathf.Tau / 96f);
                DrawLine(direction * (28f + i % 3 * 3f) * k, direction * 58f * k, ray, line);
            }
            DrawArc(Vector2.Zero, 25f * k, 0f, Mathf.Tau, 64, Gold, 2f * line, true);
            DrawLine(new Vector2(0f, -21f * k), new Vector2(0f, 21f * k), new Color(0.85f, 0.77f, 0.52f), 5f * k);
            DrawSetTransform(Vector2.Zero);

            // the steps under it
            for (int i = 0; i < 6; i++)
                DrawLine(U(-(80f + 15f * i), 122f + 13f * i), U(80f + 15f * i, 122f + 13f * i), Patina, line);
        }
    }
}
