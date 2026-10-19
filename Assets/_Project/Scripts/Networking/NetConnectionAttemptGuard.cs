using System;
using System.Collections.Generic;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Bounded per-address authentication limiter. The authenticator owns the instance so state
    /// cannot leak between server lifetimes and the address table cannot grow without limit.
    /// </summary>
    public sealed class NetConnectionAttemptGuard
    {
        public const int MaxAttemptsPerWindow = 6;
        public const int MaxTrackedAddresses = 64;
        public const float WindowSeconds = 30f;

        private readonly Dictionary<string, AttemptWindow> attempts =
            new Dictionary<string, AttemptWindow>(StringComparer.Ordinal);

        public int RateLimitedCount { get; private set; }
        public int CapacityLimitedCount { get; private set; }
        public int TrackedAddressCount => attempts.Count;

        public bool TryAdmit(string remoteAddress, float now)
        {
            string key = NormalizeAddress(remoteAddress);
            if (attempts.TryGetValue(key, out AttemptWindow window))
            {
                if (now - window.StartedAt >= WindowSeconds || now < window.StartedAt)
                {
                    attempts[key] = new AttemptWindow(now, 1);
                    return true;
                }

                if (window.Attempts >= MaxAttemptsPerWindow)
                {
                    RateLimitedCount++;
                    return false;
                }

                attempts[key] = new AttemptWindow(window.StartedAt, window.Attempts + 1);
                return true;
            }

            RemoveExpired(now);
            if (attempts.Count >= MaxTrackedAddresses)
            {
                CapacityLimitedCount++;
                return false;
            }

            attempts.Add(key, new AttemptWindow(now, 1));
            return true;
        }

        public void Clear()
        {
            attempts.Clear();
            RateLimitedCount = 0;
            CapacityLimitedCount = 0;
        }

        private void RemoveExpired(float now)
        {
            var expired = new List<string>();
            foreach (KeyValuePair<string, AttemptWindow> entry in attempts)
            {
                if (now - entry.Value.StartedAt >= WindowSeconds || now < entry.Value.StartedAt)
                {
                    expired.Add(entry.Key);
                }
            }

            for (int i = 0; i < expired.Count; i++)
            {
                attempts.Remove(expired[i]);
            }
        }

        private static string NormalizeAddress(string remoteAddress)
        {
            if (string.IsNullOrWhiteSpace(remoteAddress))
            {
                return "<unknown>";
            }

            string value = remoteAddress.Trim();
            if (value.Length > 128)
            {
                value = value.Substring(0, 128);
            }

            // Transports commonly append :port. Collapse source ports into one host key.
            if (value[0] == '[')
            {
                int closingBracket = value.IndexOf(']');
                if (closingBracket > 0)
                {
                    return value.Substring(0, closingBracket + 1);
                }
            }

            int lastColon = value.LastIndexOf(':');
            if (lastColon > 0 && value.IndexOf(':') == lastColon)
            {
                value = value.Substring(0, lastColon);
            }

            return value;
        }

        private readonly struct AttemptWindow
        {
            public AttemptWindow(float startedAt, int attempts)
            {
                StartedAt = startedAt;
                Attempts = attempts;
            }

            public float StartedAt { get; }
            public int Attempts { get; }
        }
    }
}
