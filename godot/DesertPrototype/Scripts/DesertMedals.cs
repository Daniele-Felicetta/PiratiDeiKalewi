using System;
using PryingEyes;

namespace DesertPrototype
{
    /// <summary>
    /// Unity's Medals: instant feats on the player's kills, paid in points and counted on the Tab board.
    /// Chains (kills under 0.75 s apart): Doppietta to Strage; five and ten head kills in a row; twenty-five
    /// kills unhurt; a kill under 15% health (once every 20 s); three in one blast; three knife kills in 5 s.
    /// </summary>
    public sealed class DesertMedals
    {
        public const double ChainGap = 0.75;

        public int Count { get; private set; }
        public Action<string, int> Awarded { get; set; }

        private double _lastKill = -99, _lastBreath = -99, _knifeStart = -99;
        private int _chain, _chainShown, _headRow, _cleanRow, _blastKills, _knifeKills;
        private ulong _blastFrame = ulong.MaxValue;

        public void Reset()
        {
            Count = 0;
            _lastKill = _lastBreath = _knifeStart = -99;
            _chain = _chainShown = _headRow = _cleanRow = _blastKills = _knifeKills = 0;
            _blastFrame = ulong.MaxValue;
        }

        public void OnHurt() => _cleanRow = 0;

        /// <param name="now">Seconds; <paramref name="frame"/> groups the kills of one blast.</param>
        public void OnKill(DamageSource src, bool headshot, float healthFraction, double now, ulong frame)
        {
            _chain = now - _lastKill <= ChainGap ? _chain + 1 : 1;
            _lastKill = now;
            if (_chain >= 2 && _chain > _chainShown)
            {
                _chainShown = _chain;
                if (_chain == 2) Award("Doppietta", 20);
                else if (_chain == 3) Award("Tripletta", 50);
                else if (_chain == 4) Award("Quaterna", 80);
                else if (_chain == 5) Award("Strage", 120);
            }
            if (_chain == 1) _chainShown = 1;

            _headRow = headshot ? _headRow + 1 : 0;
            if (_headRow == 5) Award(Edition.T("Mira divina"), 100);
            else if (_headRow == 10) Award(Edition.T("Occhio di Dio"), 250);

            if (++_cleanRow == 25) Award("Intoccabile", 150);

            if (healthFraction > 0f && healthFraction <= 0.15f && now - _lastBreath > 20)
            {
                _lastBreath = now;
                Award("Ultimo respiro", 50);
            }

            if (src == DamageSource.Esplosione)
            {
                if (frame != _blastFrame) { _blastFrame = frame; _blastKills = 0; }
                if (++_blastKills == 3) Award(Edition.T("Fuoco purificatore"), 75);
            }

            if (src == DamageSource.Knife || src == DamageSource.Takedown)
            {
                if (now - _knifeStart > 5) { _knifeStart = now; _knifeKills = 0; }
                if (++_knifeKills == 3) Award(Edition.T("Lama santa"), 60);
            }
        }

        private void Award(string name, int points)
        {
            Count++;
            Awarded?.Invoke(name, points);
        }
    }
}
