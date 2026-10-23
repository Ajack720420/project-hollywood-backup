using Unity.Netcode;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The clock the match's deadlines run on: door jams, hiding-spot locks, hunter stations, body actions and the traitor
    /// tip. It is the server's network clock less any time a solo match has spent paused (SoloMatch), because the network
    /// clock keeps running through a pause. Online nothing pauses, and it is exactly the network clock.
    /// </summary>
    public static class MatchClock
    {
        public static double Now(NetworkManager manager)
        {
            double serverNow = manager.ServerTime.Time;
            return serverNow - SoloMatch.PausedNetworkSeconds(serverNow);
        }
    }
}
