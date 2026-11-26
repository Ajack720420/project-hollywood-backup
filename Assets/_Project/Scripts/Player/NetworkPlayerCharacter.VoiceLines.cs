using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Character voice lines (Audio/VoiceLineRules). The host decides who says what, after what (the hooks call SayServer
    // where things happen to a character), picks the take and tells every peer; each peer plays it from that character's
    // head (Audio/CharacterVoice). A line with no recorded takes yet is still decided (cooldowns, the odds, the tests),
    // it just sends nothing. Files go in Resources/Audio/Voice (Assets/_Project/Audio/VoiceLines/README.md).
    public partial class NetworkPlayerCharacter
    {
        /// <summary>Tests only: the 0-1 roll each line's odds are checked against (0 = always speak). Null = random.</summary>
        public static System.Func<float> VoiceRollOverride;
        /// <summary>Host: a line came up and passed its odds and cooldown (the int is how many takes it has; 0 = silent for now).</summary>
        public static event System.Action<NetworkPlayerCharacter, VoiceLine, int> VoiceLineDecided;

        private readonly VoiceMemory _voiceMemory = new VoiceMemory();
        private VoiceSpeaker _voiceMemoryFor;
        private CharacterVoice _voice;
        private double _nextProwlLineAt, _nextCarriedLineAt;
        // The chase as the voice sees it (ChaseRules hysteresis), the hunter who has this guest in sight, and since when.
        private bool _voiceChasing;
        private double _voiceChaseSince;
        private NetworkPlayerCharacter _voiceChaser, _chaseSeenBy;

        /// <summary>The voice this character speaks with now; false for nobody (no role yet).</summary>
        public bool TryVoiceSpeaker(out VoiceSpeaker speaker)
        {
            speaker = Role.Value == PlayerRole.Hunter ? VoiceSpeaker.Diddy : VoiceSpeaker.Guest;
            return Role.Value == PlayerRole.Hunter || Role.Value == PlayerRole.Survivor;
        }

        /// <summary>Whose voice a guest has: their character's folder (falling back to the shared guest voice).</summary>
        public string VoiceCharacter => Role.Value == PlayerRole.Survivor ? SurvivorCharacters.Key(SurvivorLook.Value) : null;

        /// <summary>This peer's voice for the character (made the first time it is needed).</summary>
        public CharacterVoice SpeakingVoice => _voice != null ? _voice : _voice = CharacterVoice.Create(transform, name);

        /// <summary>
        /// Host: <paramref name="line"/> just came up for this character. Said if this speaker has the line, its cooldown is
        /// over, nothing more important is being said and its odds come up; true when it went out to every peer.
        /// </summary>
        public bool SayServer(VoiceLine line)
        {
            if (!IsServer || !IsSpawned || IsRecoveryProxy.Value || line == VoiceLine.None) return false;
            if (!TryVoiceSpeaker(out var speaker) || !VoiceLineRules.Says(speaker, line)) return false;
            // A hidden guest keeps quiet whatever happens (a gasp would give the hiding spot away).
            if (speaker == VoiceSpeaker.Guest && IsHidden.Value && line != VoiceLine.Death) return false;
            if (speaker != _voiceMemoryFor) { _voiceMemory.Clear(); _voiceMemoryFor = speaker; }
            double now = Time.unscaledTimeAsDouble;
            float roll = VoiceRollOverride != null ? VoiceRollOverride() : Random.value;
            if (!_voiceMemory.ShouldSay(speaker, line, now, roll)) return false;
            var takes = VoiceBank.Takes(speaker, VoiceCharacter, line);
            int take = VoiceLineRules.PickTake(takes.Length, _voiceMemory.LastTake(line), Random.Range(0, int.MaxValue));
            float seconds = take >= 0 && takes[take] != null ? takes[take].length : VoiceLineRules.NominalSeconds;
            _voiceMemory.Said(speaker, line, take, now, seconds);
            VoiceLineDecided?.Invoke(this, line, takes.Length);
            if (take < 0) return false;
            SayVoiceLineRpc(line, (byte)Mathf.Min(take, 255));
            return true;
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void SayVoiceLineRpc(VoiceLine line, byte take)
        {
            if (!TryVoiceSpeaker(out var speaker)) return;
            var takes = VoiceBank.Takes(speaker, VoiceCharacter, line);
            int local = VoiceLineRules.LocalTake(take, takes.Length);
            if (local < 0 || takes[local] == null) return;
            SpeakingVoice.Play(takes[local], VoiceLineRules.Spec(speaker, line), line);
        }

        private void InitializeVoice()
        {
            WarmVoice();
            Role.OnValueChanged += (_, _) => WarmVoice();
            SurvivorLook.OnValueChanged += (_, _) => WarmVoice();
        }

        // Loads this character's takes now, so their first line of the match doesn't wait on the disk.
        private void WarmVoice()
        {
            if (TryVoiceSpeaker(out var speaker)) VoiceBank.Warm(speaker, VoiceCharacter);
        }

        private void ShutdownVoice()
        {
            if (_voice != null) _voice.Release();
            _voice = null;
            _voiceChasing = false; _voiceChaser = _chaseSeenBy = null;
        }

        // ---------------------------------------------------------------- lines on a clock
        private void TickVoiceServer()
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsSpawned || match.Phase.Value != MatchPhase.Playing || match.HangoutMode.Value ||
                !IsAlive.Value || IsRecoveryProxy.Value) { _nextProwlLineAt = 0; return; }
            double now = Time.unscaledTimeAsDouble;
            if (Role.Value == PlayerRole.Hunter)
            {
                // The first mutter comes a while into the round, then every 24-42 s while nobody is in sight.
                if (_nextProwlLineAt <= 0) _nextProwlLineAt = now + NextProwlDelay();
                if (now < _nextProwlLineAt) return;
                _nextProwlLineAt = now + NextProwlDelay();
                if (ChaseHeat.Value == 0 && !IsCloaked.Value && !IsStunned.Value && !IsHidden.Value && !IsCarryingGuest) SayServer(VoiceLine.Prowl);
            }
            else if (IsCarried && now >= _nextCarriedLineAt)
            {
                _nextCarriedLineAt = now + VoiceLineRules.Between(VoiceLineRules.CarriedMinSeconds, VoiceLineRules.CarriedMaxSeconds, Random.value);
                SayServer(VoiceLine.Carried);
            }
        }

        private static float NextProwlDelay() => VoiceLineRules.Between(VoiceLineRules.ProwlMinSeconds, VoiceLineRules.ProwlMaxSeconds, Random.value);

        /// <summary>Host: picked up for the 360 Deal: protest straight away, then now and again while carried.</summary>
        private void StartCarriedVoiceServer()
        {
            SayServer(VoiceLine.Carried);
            _nextCarriedLineAt = Time.unscaledTimeAsDouble + VoiceLineRules.Between(VoiceLineRules.CarriedMinSeconds, VoiceLineRules.CarriedMaxSeconds, Random.value);
        }

        // ---------------------------------------------------------------- chases
        // Called by TickChaseServer for a guest every tick. Diddy calls them out as a chase starts (and they gasp); when
        // one that lasted ends with the guest still out there, he says something half the time and they breathe out.
        private void NoteChaseVoiceServer(bool free)
        {
            if (Role.Value != PlayerRole.Survivor) { _voiceChasing = false; return; }
            bool chasing = free && ChaseRules.Chasing(_voiceChasing, _chaseHeat);
            if (chasing == _voiceChasing)
            {
                if (chasing && _chaseSeenBy != null) _voiceChaser = _chaseSeenBy;
                return;
            }
            _voiceChasing = chasing;
            double now = Time.unscaledTimeAsDouble;
            if (chasing)
            {
                _voiceChaseSince = now;
                _voiceChaser = _chaseSeenBy;
                if (_voiceChaser != null) _voiceChaser.SayServer(VoiceLine.Spotted);
                SayServer(VoiceLine.Scared);
                return;
            }
            // Out of the game, on the floor or over his shoulder is not getting away (those have their own lines).
            if (!VoiceLineRules.ChaseLost(now - _voiceChaseSince, free)) return;
            var hunter = _voiceChaser;
            _voiceChaser = null;
            // Still chasing somebody else: he has better things to say.
            if (hunter != null && hunter.IsSpawned && hunter.IsAlive.Value && hunter.Role.Value == PlayerRole.Hunter &&
                !ChaseRules.Chasing(false, hunter._chaseHeat)) hunter.SayServer(VoiceLine.LostThem);
            SayServer(VoiceLine.GotAway);
        }

        // ---------------------------------------------------------------- who did it
        /// <summary>Host: the hunter to credit with what just happened to this guest: the one whose owner did it, else the
        /// nearest; nobody past VoiceLineRules.KillCreditRange (or any range when <paramref name="anywhere"/>).</summary>
        private NetworkPlayerCharacter VoiceCulpritServer(ulong attackerId, bool anywhere = false)
        {
            NetworkPlayerCharacter best = null; float bestDistance = float.MaxValue; bool bestOwns = false;
            for (int i = 0; i < MechanicsActors.Count; i++)
            {
                var other = MechanicsActors[i];
                if (other == null || other == this || !other.IsSpawned || other.Role.Value != PlayerRole.Hunter || !other.IsAlive.Value || other.IsRecoveryProxy.Value) continue;
                float distance = Vector3.Distance(other.transform.position, transform.position);
                if (!anywhere && distance > VoiceLineRules.KillCreditRange) continue;
                bool owns = attackerId != ulong.MaxValue && other.OwnerClientId == attackerId;
                if (best == null || (owns && !bestOwns) || (owns == bestOwns && distance < bestDistance)) { best = other; bestDistance = distance; bestOwns = owns; }
            }
            return best;
        }

        /// <summary>Host: this guest is out of the game: their last scream, and the hunter who got them takes the credit.</summary>
        private void SayEliminatedServer(ulong attackerId)
        {
            SayServer(VoiceLine.Death);
            var match = MatchStateNetwork.Instance;
            if (Role.Value == PlayerRole.Survivor && (match == null || !match.HangoutMode.Value)) VoiceCulpritServer(attackerId)?.SayServer(VoiceLine.Kill);
        }
    }
}
