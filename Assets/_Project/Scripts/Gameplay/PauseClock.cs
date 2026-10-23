using System;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// How long a clock has spent paused, still counting while it is (MatchClock takes it off the network clock, so a
    /// paused solo match's deadlines wait along with everything else). Pure, for the headless tests.
    /// </summary>
    public struct PauseClock
    {
        private double _total, _since;

        public bool Paused { get; private set; }

        public void Pause(double now)
        {
            if (Paused) return;
            Paused = true; _since = now;
        }

        public void Resume(double now)
        {
            if (!Paused) return;
            Paused = false; _total += Math.Max(0d, now - _since);
        }

        /// <summary>Seconds spent paused up to <paramref name="now"/>.</summary>
        public double PausedSeconds(double now) => _total + (Paused ? Math.Max(0d, now - _since) : 0d);
    }
}
