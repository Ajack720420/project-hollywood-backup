using Unity.Netcode;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The clock the match's deadlines and actions run on: door jams, hiding-spot locks, hunter stations, attacks, vaults and
    /// other body actions, and the traitor tip. It is the server's network clock, kept in step with a solo match's own time
    /// (SoloMatch): frozen while paused and slowed for an impact beat. Spectating preserves the match's normal pace.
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
