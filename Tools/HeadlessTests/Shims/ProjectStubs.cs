// Project types that pure rule files name but that live in engine-bound files (MonoBehaviours, UGS services).
// Each mirror is checked against the real declaration by SourceMirrorTests, so it cannot silently drift.
namespace ProjectHollywood.Player
{
    /// <summary>Compile-only: GameplayPhysics.ResolveCameraPosition filters camera hits on characters.</summary>
    public class NetworkPlayerCharacter : UnityEngine.Component { }
}

namespace ProjectHollywood.Config
{
    /// <summary>Compile-only: GameConfig names it for its two character fields (the real one holds colours and a prefab).</summary>
    public class CharacterDefinition : UnityEngine.ScriptableObject { }
}

namespace ProjectHollywood.Gameplay
{
    // Mirror of the enum in Gameplay/WorldItemPickup.cs.
    public enum PickupItemType : byte
    {
        BabyOil = 0,
        BaseballBat = 1,
        Medkit = 2,
        Spatula = 3,
        CookingOil = 4,
        EnergyDrink = 5,
        Helmet = 6
    }
}

namespace ProjectHollywood.Gameplay
{
    // Mirror of the enum in Gameplay/DiddyDares.cs (the dare tracker beside it needs the match and player objects).
    public enum DiddyDare : byte
    {
        None = 0,
        // Guests
        Ghost, LightsOff, DoubleLeak, BatterUp, Untouched, ShoppingSpree, Served, GateCrasher,
        // Hunter
        Speedrun, Unshakeable, InTheDark, PaperShredder, ClosetRaid, BigBrother,
    }
}

namespace ProjectHollywood.Networking
{
    // Mirror of the class in Networking/MpsSessionService.Browser.cs.
    public sealed class PublicSessionListing
    {
        public string Id, Name, Map;
        public int Players, Capacity;
        public bool AiHunter;
    }
}

namespace ProjectHollywood.Networking
{
    // Mirror of SessionController.AllowsFreshPlayers in Networking/SessionController.cs (the rest is engine-bound).
    public partial class SessionController
    {
        public static bool AllowsFreshPlayers(MatchPhase phase)
            => phase == MatchPhase.WaitingForPlayers || phase == MatchPhase.Countdown;
    }
}

namespace ProjectHollywood.Platform
{
    // Mirror of PlatformInviteInbox in Platform/PlatformInviteDirector.cs (the director beside it is a MonoBehaviour).
    public static class PlatformInviteInbox
    {
        public const double LifetimeSeconds = 300;

        private static PlatformInvite _pending;
        private static bool _hasPending;
        private static double _receivedAt;

        public static bool HasPending => _hasPending;

        public static void Accept(PlatformInvite invite, double now)
        {
            _pending = invite; _hasPending = true; _receivedAt = now;
        }

        public static bool TryPeek(double now, out PlatformInvite invite)
        {
            if (_hasPending && now - _receivedAt > LifetimeSeconds) Clear();
            invite = _pending;
            return _hasPending;
        }

        public static void Clear() { _pending = default; _hasPending = false; }
    }
}
