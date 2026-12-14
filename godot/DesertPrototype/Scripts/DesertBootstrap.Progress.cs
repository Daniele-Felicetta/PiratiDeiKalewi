using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using GodotKit;
using Production.Economy;
using Production.Saves;
using Production.Weapons;
using PryingEyes;
using PryingEyes.Cattedrale;
using PryingEyes.Characters;
using PryingEyes.Combat;
using PryingEyes.Deserto;
using PryingEyes.Multiplayer;
using PryingEyes.Proc;

namespace DesertPrototype
{
    public partial class DesertBootstrap
    {
        // ------------------------------------------------------------------ the cathedral's works and market

        private bool Stands(string work) => _cathedralWorks.CathedralWorks.Stands(work);

        private int LocalLevel => LevelOf(_p1);
        private int LevelOf(Seat s) => Leveling.LevelFor(RecordOf(s)?.xp ?? 0);

        /// <summary>A new run: the starting points (Unity's Fabbrica.PuntiIniziali) and the chapels' books.</summary>
        private void StartSession()
        {
            _cathedralWorks.ResetSession(StartPoints(_p1));
            foreach (Seat s in _seats)
            {
                s.Medals.Reset();
                s.HudController?.ResetStats();
                if (s.Index > 0) s.Points = StartPoints(s);
                if (Stands("cappella_pietra")) s.Perks.Add(PerkId.PelleDiPietra);
                if (Stands("cappella_mani")) s.Perks.Add(PerkId.ManiSvelte);
                if (s.Perks.Has(PerkId.PelleDiPietra)) s.Health = s.MaxHealth;
            }
        }

        private int StartPoints(Seat s) => 500 + (Stands("volte") ? 250 : 0) + Leveling.StartPointsBonus(LevelOf(s));

        /// <summary>What the standing works give while they stand (Unity's Fabbrica multipliers).</summary>
        private void ApplyCathedralBonuses()
        {
            PlayerPerks.BonusHp = (Stands("vetrata_primario") ? 25f : 0f) + _cathedralWorks.BoonHealth + Leveling.HpBonus(LocalLevel);
            BookStandNode.PriceMul = Stands("vetrata_conte") ? 0.6f : 1f;
            if (_dungeonController != null) _dungeonController.DoorPriceMul = (Stands("vetrata_direttore") ? 0.75f : 1f) * _cathedralWorks.BoonDoorPrice;
            foreach (Seat s in _seats) OnPerksChanged(s, s.Health >= s.MaxHealth);
        }

        /// <summary>A candle lit or out, a temper struck: what they give applies at once, and added health arrives full.</summary>
        private void OnBoonsChanged()
        {
            float before = PlayerPerks.BonusHp;
            ApplyCathedralBonuses();
            float more = PlayerPerks.BonusHp - before;
            if (more <= 0f) return;
            foreach (Seat s in _seats)
                if (!s.Dead && !s.Downed) s.Health = MathF.Min(s.MaxHealth, s.Health + more * s.Perks.MaxHpMult);
        }

        /// <summary>Unity's dawn on the sand: a new market round, three new candles, the font's holy water and the bought supplies.</summary>
        private void OnDawn()
        {
            foreach (Seat s in _seats) s.Bench?.Leave();
            _cathedralWorks.Dawn();
            _enemies.Dawn();
            foreach (Seat s in _seats)
            {
                _actor = s;
                try
                {
                    if (Stands("fonte")) s.Combat.AddEquipment(Math.Max(0, 3 - s.Combat.Grenades), 0, 0);
                    _cathedralWorks.TakeSupplies();
                    Toast(s, Edition.T("L'alba: il mercato fa un giro nuovo e sull'altare ci sono tre ceri nuovi."));
                }
                finally
                {
                    _actor = null;
                }
            }
        }

        /// <summary>A master's bench, in the part of the screen of whoever asked for it.</summary>
        private void OpenBench(BancoDef banco)
        {
            Seat s = Actor;
            s.Bench?.Leave();
            var panel = new DesertWorkshopPanel { Name = "Bottega", Keyboard = s.Index == 0 };
            panel.RunAs = what =>
            {
                Seat before = _actor;
                _actor = s;
                try { what(); }
                finally { _actor = before; }
            };
            Node home;
            if (IsSplitScreen) home = _split.Overlay(s.Index);
            else AddChild(home = new CanvasLayer { Name = "Bottega", Layer = 20 });
            home.AddChild(panel);
            panel.Closed = () =>
            {
                if (s.Bench != panel) return;
                s.Bench = null;
                if (!IsSplitScreen) home.QueueFree();
                ApplyPausedUiState(_menuController != null && _menuController.IsPaused);
            };
            s.Bench = panel;
            panel.Open(banco, () => _cathedralWorks.BenchRows(banco),
                () => $"Magazzino: {Risorse.Testo(_cathedralWorks.Bank.Snapshot(), "vuoto")}");
            if (s.Index == 0 && !_isAutomated) Input.MouseMode = Input.MouseModeEnum.Visible;
        }

        private void OnCathedralWorkBuilt(string id)
        {
            var work = Opere.Of(id);
            BannerAll(work?.nome ?? id, work?.effetto ?? "");
            ApplyCathedralBonuses();
            foreach (Seat s in _seats)
            {
                if (id == "cappella_pietra") s.Perks.Add(PerkId.PelleDiPietra);
                if (id == "cappella_mani") s.Perks.Add(PerkId.ManiSvelte);
            }
        }

        private bool CanUseSupply(string supply) => supply switch
        {
            Rifornimenti.Acquasanta => Actor.Combat.Grenades < DesertCombatController.MaxGrenades,
            Rifornimenti.Carillon => Actor.Combat.Lures < DesertCombatController.MaxLures,
            Rifornimenti.Mina => Actor.Combat.Mines < DesertCombatController.MaxMines,
            Rifornimenti.Cero => !Actor.Perks.Full && !Actor.Perks.Has(PerkId.Rinascita),
            _ => true
        };

        private void UseSupply(string supply)
        {
            if (supply == Rifornimenti.Acquasanta) Actor.Combat.AddEquipment(1, 0, 0);
            else if (supply == Rifornimenti.Carillon) Actor.Combat.AddEquipment(0, 1, 0);
            else if (supply == Rifornimenti.Mina) Actor.Combat.AddEquipment(0, 0, 1);
            else if (supply == Rifornimenti.Lettera) _worldRouter.AddPoints(500);
            else if (supply == Rifornimenti.Cero) Actor.Perks.Add(PerkId.Rinascita);
        }

        /// <summary>Unity's survival floors: the shield comes back after each wave, and the organ doubles it and heals.</summary>
        private void OnDungeonWaveCleared()
        {
            bool organ = Stands("organo");
            _playerShield = organ ? 100f : _playerMaxShield;
            if (organ) _playerHealth = _playerMaxHealth;
            _combat.AddAmmoFraction(0.25f);
        }

        private void OnPerksChanged(Seat s, bool healToFull)
        {
            // the works' bonus is everyone's, the level's is each character's own
            s.MaxHealth = s.Index == 0 ? s.Perks.MaxHp
                : (100f + (Stands("vetrata_primario") ? 25f : 0f) + _cathedralWorks.BoonHealth + Leveling.HpBonus(LevelOf(s))) * s.Perks.MaxHpMult;
            if (!s.Dead && !s.Downed) s.Health = healToFull ? s.MaxHealth : MathF.Min(s.Health, s.MaxHealth);
            var owned = new List<PerkId>(s.Perks.Count);
            for (int i = 0; i < s.Perks.Count; i++) owned.Add(s.Perks.At(i));
            s.HudController?.SetPerks(owned);
        }

        /// <summary>Unity's CreditKill: essence for every kill; the character's count and experience for those that pay.</summary>
        private void CreditKill(Seat s, DamageSource src, bool headshot)
        {
            s.Kills++;
            if (headshot) s.Headshots++;
            s.Magic?.State.OnKill();
            CharacterRecord rec = RecordOf(s);
            if (rec == null || Punti.PerUccisione(src, headshot) <= 0) return;
            rec.stats.kills++;
            if (headshot) rec.stats.headshots++;
            AwardXp(s, rec, Leveling.KillAward(headshot, src is DamageSource.Knife or DamageSource.Takedown));
        }

        private void AwardXp(Seat s, CharacterRecord rec, long xp)
        {
            if (rec == null) return;
            if (rec.AddXp(xp) > 0) s.Hud?.ShowBanner($"{rec.name}: livello {rec.Level}", "");
            _saveController.MarkDirty(rec);
        }

        private void SyncCharacterProgress()
        {
            foreach (Seat s in _seats)
            {
                CharacterRecord rec = RecordOf(s);
                if (rec != null) _saveController.MarkDirty(rec);
            }
        }
    }
}
