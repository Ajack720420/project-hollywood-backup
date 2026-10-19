// Hand stubs for closed-source Unity Gaming Services packages (surface used by the project only).
using System.Collections.Generic;
using System.Threading.Tasks;
namespace Unity.Services.Core
{
    public enum ServicesInitializationState { Uninitialized, Initializing, Initialized }
    public class InitializationOptions { }
    public static class UnityServices { public static ServicesInitializationState State => throw null; public static Task InitializeAsync(InitializationOptions options = null) => throw null; }
}
namespace Unity.Services.Authentication
{
    public class SignInOptions { }
    public interface IAuthenticationService { bool IsSignedIn { get; } string PlayerId { get; } Task SignInAnonymouslyAsync(SignInOptions options = null); void SignOut(bool clearCredentials = false); }
    public static class AuthenticationService { public static IAuthenticationService Instance => throw null; }
    public static class AuthenticationExtensions { public static Core.InitializationOptions SetProfile(this Core.InitializationOptions options, string profile) => throw null; }
}
namespace Unity.Services.Multiplayer
{
    public enum VisibilityPropertyOptions { Public, Member, Private }
    public enum PropertyIndex { Default, String1, String2, String3, String4, String5, Number1, Number2, Number3, Number4, Number5 }
    public enum FilterField { MaxPlayers, AvailableSlots, Name, CreationTime, LastUpdated, IsLocked, HasPassword, StringIndex1, StringIndex2, StringIndex3, StringIndex4, StringIndex5, NumberIndex1, NumberIndex2, NumberIndex3, NumberIndex4, NumberIndex5 }
    public enum FilterOperation { Contains, Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual }
    public class SessionProperty { public SessionProperty(string value, VisibilityPropertyOptions visibility = VisibilityPropertyOptions.Public, PropertyIndex index = PropertyIndex.Default) => throw null; public string Value => throw null; public VisibilityPropertyOptions Visibility => throw null; public PropertyIndex Index => throw null; }
    public class PlayerProperty { public PlayerProperty(string value, VisibilityPropertyOptions visibility = VisibilityPropertyOptions.Member) => throw null; public string Value => throw null; public VisibilityPropertyOptions Visibility => throw null; }
    public class SessionOptions { public string Name { get; set; } public int MaxPlayers { get; set; } public bool IsPrivate { get; set; } public bool IsLocked { get; set; } public string Password { get; set; } public Dictionary<string, SessionProperty> SessionProperties { get; set; } public Dictionary<string, PlayerProperty> PlayerProperties { get; set; } }
    public class JoinSessionOptions { public string Password { get; set; } public Dictionary<string, PlayerProperty> PlayerProperties { get; set; } }
    public static class SessionOptionsExtensions { public static T WithRelayNetwork<T>(this T options, string region = null) where T : SessionOptions => throw null; }
    public class FilterOption { public FilterOption(FilterField field, string value, FilterOperation operation) => throw null; }
    public class QuerySessionsOptions { public int Count { get; set; } public int Skip { get; set; } public List<FilterOption> FilterOptions { get; set; } }
    public interface ISessionInfo { string Id { get; } string Name { get; } string HostId { get; } int MaxPlayers { get; } int AvailableSlots { get; } bool IsLocked { get; } bool HasPassword { get; } IReadOnlyDictionary<string, SessionProperty> Properties { get; } }
    public class QuerySessionsResults { public IList<ISessionInfo> Sessions => throw null; }
    public interface IReadOnlyPlayer { string Id { get; } IReadOnlyDictionary<string, PlayerProperty> Properties { get; } }
    public interface IPlayer : IReadOnlyPlayer { void SetProperty(string key, PlayerProperty property); }
    public interface ISession
    {
        string Id { get; } string Code { get; } string Name { get; } string Host { get; } bool IsHost { get; }
        int MaxPlayers { get; } int AvailableSlots { get; } bool IsLocked { get; } bool IsPrivate { get; }
        IPlayer CurrentPlayer { get; } IReadOnlyList<IReadOnlyPlayer> Players { get; } IReadOnlyDictionary<string, SessionProperty> Properties { get; }
        IHostSession AsHost(); Task LeaveAsync(); Task RefreshAsync(); Task SaveCurrentPlayerDataAsync(); Task ReconnectAsync();
    }
    public interface IHostSession : ISession
    {
        new IReadOnlyList<IPlayer> Players { get; }
        bool IsLocked { get; set; } bool IsPrivate { get; set; }
        void SetProperty(string key, SessionProperty property); Task SavePropertiesAsync(); Task RemovePlayerAsync(string playerId); Task DeleteAsync();
    }
    public interface IMultiplayerService
    {
        Task<IHostSession> CreateSessionAsync(SessionOptions sessionOptions);
        Task<ISession> JoinSessionByCodeAsync(string sessionCode, JoinSessionOptions options = null);
        Task<ISession> JoinSessionByIdAsync(string sessionId, JoinSessionOptions options = null);
        Task<QuerySessionsResults> QuerySessionsAsync(QuerySessionsOptions queryOptions);
        Task<ISession> ReconnectToSessionAsync(string sessionId, ReconnectSessionOptions options = null);
    }
    public class ReconnectSessionOptions { }
    public static class MultiplayerService { public static IMultiplayerService Instance => throw null; }
}
namespace UnityEngine.TestTools
{
    public interface IEditModeTestYieldInstruction { bool ExpectDomainReload { get; } bool ExpectedPlaymodeState { get; } System.Collections.IEnumerator Perform(); }
    public class EnterPlayMode : IEditModeTestYieldInstruction { public EnterPlayMode() { } public EnterPlayMode(bool expectDomainReload) { } public bool ExpectDomainReload => throw null; public bool ExpectedPlaymodeState => throw null; public System.Collections.IEnumerator Perform() => throw null; }
    public class ExitPlayMode : IEditModeTestYieldInstruction { public bool ExpectDomainReload => throw null; public bool ExpectedPlaymodeState => throw null; public System.Collections.IEnumerator Perform() => throw null; }
    public class RecompileScripts : IEditModeTestYieldInstruction { public RecompileScripts() { } public RecompileScripts(bool expectScriptCompilation) { } public bool ExpectDomainReload => throw null; public bool ExpectedPlaymodeState => throw null; public System.Collections.IEnumerator Perform() => throw null; }
}
