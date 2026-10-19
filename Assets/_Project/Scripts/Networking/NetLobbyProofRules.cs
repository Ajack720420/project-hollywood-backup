using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace ProjectHollywood.Networking
{
    public enum LobbyProofRemoval { Removed, NoInternetLobby, NoMatch, Ambiguous }

    /// <summary>
    /// Ties an NGO client to its own UGS lobby member, so the host can remove a kicked or vanished guest from the MPS
    /// lobby (IHostSession.RemovePlayerAsync). The host sends each remote client a random proof over NGO, to that
    /// client only, and the guest writes it into its own lobby player data. Members can read each other's data and copy
    /// a proof, but nobody can put a proof into someone else's data, so a liar can only make a removal skip or get
    /// itself removed. A player id claimed in the join ticket could name an innocent member instead.
    /// </summary>
    public static class NetLobbyProofRules
    {
        public const string PropertyKey = "ph_proof";
        public const int ProofBytes = 16;
        public const int ProofLength = ProofBytes * 2; // lowercase hex
        // A live guest leaves its old membership within a few seconds of losing the host (its own leave after a final
        // disconnect, or ReconnectRoutine's first attempt), so a proof still listed after this belongs to a crashed or
        // offline guest.
        public const float DepartedCheckSeconds = 20f;

        public static string NewProof()
        {
            var bytes = new byte[ProofBytes]; using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }

        public static bool IsWellFormed(string proof)
        {
            if (proof == null || proof.Length != ProofLength) return false;
            foreach (char c in proof) if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }

        /// <summary>
        /// The one member other than the host whose proof equals <paramref name="proof"/>, or null when the proof is
        /// malformed or zero or several members carry it. <paramref name="matches"/> counts the distinct members that do.
        /// </summary>
        public static string FindMemberToRemove(string proof, string hostPlayerId,
            IEnumerable<(string playerId, string proof)> members, out int matches)
        {
            matches = 0;
            if (!IsWellFormed(proof) || members == null) return null;
            string found = null;
            foreach (var member in members)
            {
                if (string.IsNullOrEmpty(member.playerId) || member.playerId == hostPlayerId) continue;
                if (!string.Equals(member.proof, proof, StringComparison.Ordinal) || member.playerId == found) continue;
                matches++; found = member.playerId;
            }
            return matches == 1 ? found : null;
        }

        public static LobbyProofRemoval Classify(int matches) => matches == 1 ? LobbyProofRemoval.Removed
            : matches == 0 ? LobbyProofRemoval.NoMatch : LobbyProofRemoval.Ambiguous;
    }
}
