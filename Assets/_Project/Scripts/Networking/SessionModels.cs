using System;

namespace ProjectHollywood.Networking
{
    [Serializable]
    public struct SessionResult
    {
        public bool success;
        public string joinCodeOrEndpoint;
        public string errorMessage;

        public static SessionResult Ok(string endpointOrCode) => new SessionResult
        {
            success = true,
            joinCodeOrEndpoint = endpointOrCode,
            errorMessage = string.Empty
        };

        public static SessionResult Fail(string error) => new SessionResult
        {
            success = false,
            joinCodeOrEndpoint = string.Empty,
            errorMessage = error
        };
    }

    public sealed class PublicSessionListing
    {
        public string Id, Name, Map;
        public int Players, Capacity;
        public bool AiHunter;
    }
}
