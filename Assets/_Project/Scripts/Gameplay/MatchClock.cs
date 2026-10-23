using Unity.Netcode;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The clock the match's deadlines and actions run on: door jams, hiding-spot locks, hunter stations, attacks, vaults and
    /// other body actions, and the traitor tip. It is the server's network clock, kept in step with a solo match's own time
    /// (SoloMatch): frozen while it's paused and three times as fast while it fast-forwards, as the network clock is neither.
    /// Online the game never changes speed, and it is exactly the network clock.
    /// </summary>
    public static class MatchClock
    {
        public static double Now(NetworkManager manager)
        {
            double serverNow = manager.ServerTime.Time;
            return serverNow + SoloMatch.ClockOffset(serverNow);
        }
    }
}
