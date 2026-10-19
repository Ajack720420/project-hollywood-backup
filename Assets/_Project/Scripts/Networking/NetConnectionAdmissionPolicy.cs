namespace ProjectHollywood.Networking
{
    public enum NetAdmissionVerdict : byte
    {
        Accepted,
        MalformedProtocol,
        MalformedBuild,
        ProtocolMismatch,
        BuildMismatch
    }

    /// <summary>Immutable result from the pure, server-side connection admission gate.</summary>
    public readonly struct NetAdmissionDecision
    {
        public NetAdmissionDecision(NetAdmissionVerdict verdict, string rejectionReason)
        {
            Verdict = verdict;
            RejectionReason = rejectionReason;
        }

        public NetAdmissionVerdict Verdict { get; }
        public string RejectionReason { get; }
        public bool Accepted => Verdict == NetAdmissionVerdict.Accepted;
    }

    /// <summary>
    /// Zero-trust validation for the join ticket's version strings (ported from Tales of a YN; the
    /// roster and scene checks were dropped because guests always load the host's scene here).
    /// Bounds are checked before equality and no rejection ever reflects untrusted client text back
    /// over the network or into host logs.
    /// </summary>
    public static class NetConnectionAdmissionPolicy
    {
        public const int MaxProtocolLength = 32;
        public const int MaxBuildLength = 128;
        public const int MaxRejectionReasonLength = 192;

        public static NetAdmissionDecision Evaluate(string clientProtocol, string clientBuild, string serverProtocol, string serverBuild)
        {
            if (!IsBoundedPrintable(clientProtocol, MaxProtocolLength))
                return Reject(NetAdmissionVerdict.MalformedProtocol, "Malformed protocol identifier.");
            if (!IsBoundedPrintable(clientBuild, MaxBuildLength))
                return Reject(NetAdmissionVerdict.MalformedBuild, "Malformed build identifier. Update the game to join this host.");
            if (clientProtocol != serverProtocol)
                return Reject(NetAdmissionVerdict.ProtocolMismatch,
                    "Different game version. Use the same build as the host (" + SafeServerValue(serverProtocol, MaxProtocolLength) + ").");
            if (clientBuild != serverBuild)
                return Reject(NetAdmissionVerdict.BuildMismatch,
                    "Different game build. Use the same build as the host (" + SafeServerValue(serverBuild, MaxBuildLength) + ").");
            return new NetAdmissionDecision(NetAdmissionVerdict.Accepted, null);
        }

        public static string SanitizeRemoteReason(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "The host rejected the connection.";
            int length = value.Length < MaxRejectionReasonLength ? value.Length : MaxRejectionReasonLength;
            var characters = new char[length];
            for (int i = 0; i < length; i++) characters[i] = char.IsControl(value[i]) ? ' ' : value[i];
            return new string(characters).Trim();
        }

        private static NetAdmissionDecision Reject(NetAdmissionVerdict verdict, string reason) => new NetAdmissionDecision(verdict, reason);

        private static bool IsBoundedPrintable(string value, int maximumLength)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength) return false;
            for (int i = 0; i < value.Length; i++) if (char.IsControl(value[i])) return false;
            return true;
        }

        private static string SafeServerValue(string value, int maximumLength) =>
            IsBoundedPrintable(value, maximumLength) ? value : "the current host configuration";
    }
}
