using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Hangout extras (HangoutRules): a game of TAG anyone can start, and the host's tools to call everyone over and to
    /// bring back the cars. Everything is decided here on the host; peers read HangoutTagIt / HangoutTagLeft for the HUD.
    /// </summary>
    public partial class MatchStateNetwork
    {
        /// <summary>The SessionClientId of whoever is IT, or HangoutRules.NoTag when no game of tag is running.</summary>
        public NetworkVariable<ulong> HangoutTagIt = new NetworkVariable<ulong>(HangoutRules.NoTag,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>Seconds left in the running game of tag.</summary>
        public NetworkVariable<float> HangoutTagLeft = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public bool HangoutTagRunning => HangoutLive && HangoutTagIt.Value != HangoutRules.NoTag;

        /// <summary>Host: GATHER and BRING BACK THE CARS share a short cooldown so a double press doesn't fire twice.</summary>
        public bool HangoutHostToolReady => Time.unscaledTime >= _nextHostToolAt;

        // Server: each player's time spent IT this game, in the order they joined it, and who just handed it over.
        private readonly List<ulong> _tagOrder = new List<ulong>(8);
        private readonly Dictionary<ulong, float> _tagSeconds = new Dictionary<ulong, float>();
        private readonly Dictionary<ulong, string> _tagNames = new Dictionary<ulong, string>();
        private readonly List<NetworkPlayerCharacter> _tagPlayers = new List<NetworkPlayerCharacter>(8);
        private ulong _tagLastIt = HangoutRules.NoTag;
        private float _tagBackUntil, _nextHostToolAt;

        /// <summary>Anyone standing in the hangout and not chilling plays (a chilling guest can't be slapped, so can't be tagged).</summary>
        private static bool TagPlayer(NetworkPlayerCharacter character) =>
            character != null && character.IsSpawned && !character.IsRecoveryProxy.Value && !character.HangoutChill.Value &&
            character.Role.Value == PlayerRole.Survivor;

        private void CollectTagPlayers(ulong except = HangoutRules.NoTag)
        {
            _tagPlayers.Clear();
            foreach (var character in NetworkPlayerCharacter.MechanicsActors)
                if (TagPlayer(character) && character.SessionClientId != except) _tagPlayers.Add(character);
            _tagPlayers.Sort((a, b) => a.SessionClientId.CompareTo(b.SessionClientId));
        }

        private static NetworkPlayerCharacter FindGuest(ulong sessionClientId)
        {
            foreach (var character in NetworkPlayerCharacter.MechanicsActors)
                if (character != null && character.IsSpawned && !character.IsRecoveryProxy.Value && character.SessionClientId == sessionClientId)
                    return character;
            return null;
        }

        private void JoinTagServer(NetworkPlayerCharacter character)
        {
            ulong id = character.SessionClientId;
            if (_tagSeconds.ContainsKey(id)) return;
            _tagNames[id] = character.PlayerNameNet.Value.ToString();
            _tagSeconds[id] = 0f;
            _tagOrder.Add(id);
        }

        /// <summary>Server: start a game of tag with everyone who isn't chilling. False (and a note to the asker) when it can't.</summary>
        public bool StartHangoutTagServer(NetworkPlayerCharacter asker)
        {
            if (!IsServer || !HangoutLive) return false;
            CollectTagPlayers();
            if (!HangoutRules.CanStartTag(HangoutTagIt.Value != HangoutRules.NoTag, _tagPlayers.Count))
            {
                if (asker != null) asker.ItemNoticeRpc(new Unity.Collections.FixedString128Bytes(HangoutTagIt.Value != HangoutRules.NoTag
                    ? "TAG IS ALREADY ON" : "TAG NEEDS 2 PEOPLE OUT OF CHILL MODE"));
                return false;
            }
            ResetTagServer();
            foreach (var character in _tagPlayers) JoinTagServer(character);
            var it = _tagPlayers[HangoutRules.PickIt(_tagPlayers.Count, Random.Range(0, 1 << 20))];
            HangoutTagLeft.Value = HangoutRules.TagSeconds;
            HangoutTagIt.Value = it.SessionClientId;
            Announce(AnnouncementKind.Event, HangoutRules.TagStarted(it.PlayerNameNet.Value.ToString()));
            SessionController.Instance?.WriteTelemetry($"HANGOUT_TAG_START players={_tagPlayers.Count}");
            return true;
        }

        /// <summary>Server: end the running game, announcing the result when <paramref name="results"/> is set.</summary>
        public void EndHangoutTagServer(bool results)
        {
            if (!IsServer || HangoutTagIt.Value == HangoutRules.NoTag) return;
            if (results)
            {
                var names = new string[_tagOrder.Count];
                var seconds = new float[_tagOrder.Count];
                for (int i = 0; i < names.Length; i++)
                {
                    names[i] = _tagNames.TryGetValue(_tagOrder[i], out var name) ? name : "";
                    seconds[i] = _tagSeconds[_tagOrder[i]];
                }
                Announce(AnnouncementKind.Event, HangoutRules.TagResults(names, seconds));
            }
            else Announce(AnnouncementKind.Info, "THE HOST ENDED TAG");
            SessionController.Instance?.WriteTelemetry($"HANGOUT_TAG_END results={results} players={_tagOrder.Count}");
            ResetTagServer();
        }

        private void ResetTagServer()
        {
            HangoutTagIt.Value = HangoutRules.NoTag;
            HangoutTagLeft.Value = 0f;
            _tagOrder.Clear(); _tagSeconds.Clear(); _tagNames.Clear();
            _tagLastIt = HangoutRules.NoTag; _tagBackUntil = 0f;
        }

        // Every frame of a live hangout: IT's time adds up, newcomers join in, and IT leaving or chilling hands it on.
        private void TickHangoutTagServer(float dt)
        {
            ulong itId = HangoutTagIt.Value;
            if (itId == HangoutRules.NoTag) return;
            CollectTagPlayers();
            foreach (var character in _tagPlayers) JoinTagServer(character);
            var it = FindGuest(itId);
            if (!TagPlayer(it))
            {
                CollectTagPlayers(itId);
                if (_tagPlayers.Count < HangoutRules.TagMinPlayers) { Announce(AnnouncementKind.Info, "TAG'S OFF · NOT ENOUGH PEOPLE PLAYING"); ResetTagServer(); return; }
                var next = _tagPlayers[HangoutRules.PickIt(_tagPlayers.Count, Random.Range(0, 1 << 20))];
                HangoutTagIt.Value = next.SessionClientId;
                _tagLastIt = HangoutRules.NoTag;
                Announce(AnnouncementKind.Info, HangoutRules.Tagged(next.PlayerNameNet.Value.ToString()));
                return;
            }
            _tagSeconds[itId] += dt;
            HangoutTagLeft.Value = Mathf.Max(0f, HangoutTagLeft.Value - dt);
            if (HangoutTagLeft.Value <= 0f) EndHangoutTagServer(true);
        }

        /// <summary>Server (a hangout slap landed): IT's slap passes it to the friend it hit. True when it did.</summary>
        public bool HangoutSlapLandedServer(NetworkPlayerCharacter slapper, NetworkPlayerCharacter target)
        {
            if (!IsServer || !HangoutTagRunning || slapper == null || !TagPlayer(target)) return false;
            if (!HangoutRules.PassesTag(HangoutTagIt.Value, slapper.SessionClientId, target.SessionClientId, _tagLastIt, Time.time, _tagBackUntil))
            {
                if (slapper.SessionClientId == HangoutTagIt.Value && target.SessionClientId == _tagLastIt)
                    slapper.ItemNoticeRpc(new Unity.Collections.FixedString128Bytes("NO TAG-BACKS · GET SOMEBODY ELSE"));
                return false;
            }
            JoinTagServer(target);
            _tagLastIt = slapper.SessionClientId;
            _tagBackUntil = Time.time + HangoutRules.TagBackSeconds;
            HangoutTagIt.Value = target.SessionClientId;
            Announce(AnnouncementKind.Info, HangoutRules.Tagged(target.PlayerNameNet.Value.ToString()));
            return true;
        }

        /// <summary>
        /// Server (host's menu): pull every guest who can meet up (standing, not hiding, swimming, riding, or chilling) into
        /// rings around the host. Returns how many moved.
        /// </summary>
        public int GatherHangoutServer(NetworkPlayerCharacter host)
        {
            if (!IsServer || !HangoutLive || host == null || !host.CanMeetUpInHangout || Time.unscaledTime < _nextHostToolAt) return 0;
            _nextHostToolAt = Time.unscaledTime + HangoutRules.HostToolCooldown;
            var guests = new List<NetworkPlayerCharacter>(8);
            int stayed = 0;
            foreach (var character in NetworkPlayerCharacter.MechanicsActors)
            {
                if (character == null || character == host || !character.IsSpawned || character.IsRecoveryProxy.Value ||
                    character.Role.Value != PlayerRole.Survivor) continue;
                if (character.CanMeetUpInHangout && !character.HangoutChill.Value) guests.Add(character);
                else stayed++;
            }
            guests.Sort((a, b) => a.SessionClientId.CompareTo(b.SessionClientId));
            var taken = new List<Vector3>(guests.Count);
            int moved = 0;
            foreach (var guest in guests)
            {
                if (guest.GatherToServer(host, taken)) moved++;
                else stayed++;
            }
            Announce(AnnouncementKind.Info, HangoutRules.Gathered(host.PlayerNameNet.Value.ToString(), moved, stayed));
            SessionController.Instance?.WriteTelemetry($"HANGOUT_GATHER moved={moved} stayed={stayed}");
            return moved;
        }

        /// <summary>Server (host's menu): put a fresh set of cars back out by the spawns. Anyone in a car is put on their feet.</summary>
        public int BringBackHangoutCarsServer()
        {
            if (!IsServer || !HangoutLive || !HangoutVehicles.Available || Time.unscaledTime < _nextHostToolAt) return 0;
            _nextHostToolAt = Time.unscaledTime + HangoutRules.HostToolCooldown;
            int cars = SpawnHangoutVehiclesServer();
            Announce(AnnouncementKind.Info, cars > 0 ? "FRESH CARS ARE OUT BY THE SPAWNS" : "NO ROOM FOR THE CARS RIGHT NOW");
            return cars;
        }
    }
}
