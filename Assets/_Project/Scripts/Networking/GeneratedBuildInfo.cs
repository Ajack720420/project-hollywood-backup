namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Baked multiplayer build marker. Release/dev-build automation should overwrite
    /// <see cref="MultiplayerBuildId"/> with a real content hash or shared build id. While it is
    /// null, player builds fall back to Unity's build GUID and editor runs fall back to a coarse
    /// Application.version|unityVersion|dev marker. Same-content enforcement should still be baked
    /// by the release pipeline before broad distribution.
    /// </summary>
    internal static class GeneratedBuildInfo
    {
        public const string MultiplayerBuildId = null;
    }
}
