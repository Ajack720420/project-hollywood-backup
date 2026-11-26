using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    [Serializable]
    public sealed class JoinTicket
    {
        // 6: the ticket carries the multiplayer build id (NetBuildIdentity) checked by NetConnectionAdmissionPolicy.
        // 7: the ticket and the roster carry the player's platform (PC or phone), for crossplay lobbies.
        // 8: hangouts (MatchStateNetwork.HangoutMode and the hangout RPCs).
        // 9: hangout guns and cars (HangoutGunId, the HangoutVehicle prefab and its RPCs).
        // 10: the authoritative co-op AI-Hunter mode adds a MatchStateNetwork variable.
        // 11: persistent oil spills, acknowledged results and per-player voice fallback capability.
        // 12: the hangout's open world (MatchStateNetwork.WorldSession, WorldTrip and SpeedTrap, the travel and speed trap RPCs).
        // 13: hangout car radio (HangoutVehicle.Station and the RequestRadioRpc).
        // 14: NetworkPlayerCharacter.PresentationFlags (the owner's aiming and lock-on, for how the drawn body faces).
        // 15: NetworkPlayerCharacter.VaultShown (each vault's kind and line, so every peer plays it by distance).
        // 16: MovementSnapshot.planar (the movement weight's ground velocity, for the owner's prediction).
        // 17: NetworkPlayerCharacter.SayVoiceLineRpc (character voice lines: the host picks each line and take).
        public const string Protocol = "PH-NGO-GAMEPLAY-17";
        public string protocol, build;
        public string name, peer, capability;
        public int role, platform;
        public bool autoReady;
        public static JoinTicket Create(string playerName, PlayerRole preference)
        {
            var bytes = new byte[32]; using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return new JoinTicket { protocol = Protocol, build = NetBuildIdentity.Current, name = CleanName(playerName), role = (int)preference,
                platform = (int)PlayerPlatforms.Local,
                peer = Guid.NewGuid().ToString("N"), capability = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant() };
        }
        public static string CleanName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "Player";
            var result = new StringBuilder();
            raw = raw.Trim(); int bytes = 0;
            for (int i = 0; i < raw.Length && result.Length < 24; i++)
            {
                char c = raw[i]; if (char.IsControl(c) || c == '<' || c == '>' || Invisible(c)) continue;
                if (char.IsHighSurrogate(c) && i + 1 < raw.Length && char.IsLowSurrogate(raw[i + 1]))
                {
                    if (bytes + 4 > 48 || result.Length + 2 > 24) break;
                    result.Append(c).Append(raw[++i]); bytes += 4; continue;
                }
                if (char.IsSurrogate(c)) continue;
                int cost = c < 128 ? 1 : c < 2048 ? 2 : 3;
                if (bytes + cost > 48) break;
                result.Append(c); bytes += cost;
            }
            // Dropping tags or invisible characters can expose spaces ("< >", "<b> Bob"), so trim again.
            string clean = result.ToString().Trim();
            return clean.Length == 0 ? "Player" : clean;
        }
        // Zero-width and bidi-override characters (Unicode Cf) and line/paragraph separators draw nothing, so they
        // would allow blank names or a "Bob" that looks exactly like another player's "Bob" in the roster and kick list.
        private static bool Invisible(char c)
        {
            var category = char.GetUnicodeCategory(c);
            return category == System.Globalization.UnicodeCategory.Format ||
                   category == System.Globalization.UnicodeCategory.LineSeparator ||
                   category == System.Globalization.UnicodeCategory.ParagraphSeparator;
        }
        public static bool Hex(string value, int count)
        {
            if (value == null || value.Length != count) return false;
            foreach (char c in value) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }
        public static bool TryDecode(byte[] payload, out JoinTicket ticket, out string error)
        {
            ticket = null; error = "Invalid connection request.";
            if (payload == null || payload.Length == 0 || payload.Length > 512) return false;
            try { ticket = JsonUtility.FromJson<JoinTicket>(Encoding.UTF8.GetString(payload)); } catch { return false; }
            if (ticket == null) return false;
            var admission = NetConnectionAdmissionPolicy.Evaluate(ticket.protocol, ticket.build, Protocol, NetBuildIdentity.Current);
            if (!admission.Accepted) { error = admission.RejectionReason; return false; }
            if (!Hex(ticket.peer, 32) || !Hex(ticket.capability, 64)) return false;
            ticket.name = CleanName(ticket.name);
            if (ticket.role != 1 && ticket.role != 2) ticket.role = 0;
            ticket.platform = (int)PlayerPlatforms.Parse(ticket.platform);
            error = ""; return true;
        }
        public byte[] Encode() => Encoding.UTF8.GetBytes(JsonUtility.ToJson(this));
    }

    [Serializable]
    public sealed class RecoverablePlayerState
    {
        public ulong previousClientId;
        public string name;
        public PlayerRole role, preference;
        public Vector3 position;
        public float yaw;
        public int health, medkits, oil, bat;
        public int spatula, grease, helmet;
        public float sugarRush;
        public int oilGunPressure, oilEliminations;
        public int freezeCharges, timeCharges;
        public Gameplay.SurvivorWeapon survivorWeapon;
        public float freezeCooldown, timeCooldown, frozen, freezeImmunity, timeSlow, timeImmunity;
        public float switchCharge, switchRecovery;
        public float oilFireCooldown, oilSprayCooldown, oilRushCooldown, oilRecharge;
        public bool alive, crouching, flashlight;
        public float stun, oilSlow, cloak, reveal, meleeCooldown, cloakCooldown, revealCooldown;
        // Diddy's match powers (DiddyPowerSetRules, the shades, the pink) and his X-ray (XRayRules).
        public Gameplay.DiddyPower diddyPowers;
        public bool shades, pinkUsed;
        public float pink, xray, xrayCooldown;
        // Invisibility switched on (the cloak meter alone can't tell: with the shades it stays charged while off).
        public bool cloaked;
        // The 360 Deal (DealRules): down, carried or at a table, and whether they signed. Times are server presentation
        // time, so they keep running while the player is away.
        public Gameplay.DealState deal;
        public bool traitor;
        public byte traitorOil;
        public double tripReadyAt, lockReadyAt, oilReadyAt;
        // A guest's gadget, decoy burners and soda, whether they got out through the gate, the character they play, and
        // Diddy's wait to shout again.
        public Gameplay.Gadget gadget;
        public int gadgetCharges;
        public byte decoys, sodas, look;
        public bool escaped;
        public float shoutCooldown;
        public double capturedAt;

        /// <summary>A separate copy (every field is a value or a string), for the AI that stands in for a departed Diddy.</summary>
        public RecoverablePlayerState Clone() => (RecoverablePlayerState)MemberwiseClone();
    }

    public sealed class RecoveryReservation
    {
        public string peer, capabilityHash;
        public RecoverablePlayerState state;
        public double expiresAt;
    }

    /// <summary>YN-style capability-protected, one-use reconnect reservations. Host memory only.</summary>
    public sealed class RecoveryLedger
    {
        public const double GraceSeconds = 45;
        private readonly Dictionary<string, RecoveryReservation> _records = new Dictionary<string, RecoveryReservation>();
        public int Count => _records.Count;
        public IEnumerable<RecoveryReservation> Records => _records.Values;
        public static string Hash(string value)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? "")));
        }
        private static bool Equal(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int difference = 0; for (int i = 0; i < a.Length; i++) difference |= a[i] ^ b[i];
            return difference == 0;
        }
        public void Capture(JoinTicket ticket, RecoverablePlayerState state, double now)
        {
            if (ticket == null || state == null) return;
            double expires = _records.TryGetValue(ticket.peer, out var old) ? old.expiresAt : now + GraceSeconds;
            _records[ticket.peer] = new RecoveryReservation { peer = ticket.peer, capabilityHash = Hash(ticket.capability), state = state, expiresAt = expires };
        }
        public bool HasPeer(string peer) => peer != null && _records.ContainsKey(peer);
        /// <summary>The reservation held for <paramref name="peer"/>, without claiming it.</summary>
        public bool TryGet(string peer, out RecoveryReservation record)
        { record = null; return peer != null && _records.TryGetValue(peer, out record); }
        public bool CanClaim(JoinTicket ticket, double now)
            => ticket != null && _records.TryGetValue(ticket.peer, out var value) && now < value.expiresAt
                && Equal(value.capabilityHash, Hash(ticket.capability));
        public RecoveryReservation Claim(JoinTicket ticket, double now)
        {
            if (!CanClaim(ticket, now)) return null;
            var result = _records[ticket.peer]; _records.Remove(ticket.peer); return result;
        }
        public List<RecoveryReservation> Expire(double now)
        {
            var expired = new List<RecoveryReservation>();
            foreach (var value in _records.Values) if (now >= value.expiresAt) expired.Add(value);
            foreach (var value in expired) _records.Remove(value.peer);
            return expired;
        }
        public bool ContainsClient(ulong client) { foreach (var entry in _records.Values) if (entry.state.previousClientId == client) return true; return false; }
        public void Remove(string peer) { if (peer != null) _records.Remove(peer); }
        public void Clear() => _records.Clear();
    }
}
