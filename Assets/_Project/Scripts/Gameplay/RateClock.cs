using System;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A clock that runs at a rate of another: frozen at 0, half speed at 0.5, triple speed at 3. Offset is how far ahead of
    /// (or behind) the source clock it has got. MatchClock adds it to the network clock, so a solo match's deadlines and
    /// actions stop with a pause and speed up with the fast-forward, like the rest of the game. Pure, for the headless tests.
    /// </summary>
    public struct RateClock
    {
        private double _anchor, _offset, _rate;
        private bool _started;

        /// <summary>The rate now (1 until the first SetRate).</summary>
        public double Rate => _started ? _rate : 1d;

        /// <summary>How far this clock is from the source clock at <paramref name="now"/> (0 until the first SetRate).</summary>
        public double Offset(double now) => _started ? _offset + Math.Max(0d, now - _anchor) * (_rate - 1d) : 0d;

        /// <summary>From <paramref name="now"/> on, run at <paramref name="rate"/> times the source clock.</summary>
        public void SetRate(double now, double rate)
        {
            if (_started) { _offset = Offset(now); if (now > _anchor) _anchor = now; }
            else { _started = true; _anchor = now; _offset = 0d; }
            _rate = Math.Max(0d, rate);
        }
    }
}
