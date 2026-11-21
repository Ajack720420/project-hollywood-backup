using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// Host-authoritative hiding spot ported from Bp_Hidden.
    /// Fixes the Unreal occupancy bug by tracking OccupantClientId so only the hidden survivor
    /// (or server cleanup on death/disconnect) can exit and clear occupancy.
    /// Also emits the 30-second periodic sound cue while occupied.
    /// </summary>
    public class HidingSpotInteractable : NetworkBehaviour, IInteractable
    {
        public const ulong NoOccupantId = ulong.MaxValue;

        [Header("Hiding Spot Transforms (Bp_Hidden)")]
        public string spotDisplayName = "Wardrobe";
        public Transform entryPoint;
        public Transform hiddenPoint;

        [Tooltip("Optional physical interior volume; null retains ordinary hiding-spot interaction.")]
        public Collider accessVolume;

        public NetworkVariable<bool> IsOccupied = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<ulong> OccupantClientId = new NetworkVariable<ulong>(
            NoOccupantId,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<ulong> OccupantObjectId = new NetworkVariable<ulong>(NoOccupantId);

        // Locked from outside by Diddy's traitor (server time it gives way). The guest inside can shove it open sooner,
        // and any other guest can open it from outside; Diddy searching it opens it too.
        public NetworkVariable<double> LockedUntil = new NetworkVariable<double>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public bool Locked => IsSpawned && IsOccupied.Value && MatchClock.Now(NetworkManager) < LockedUntil.Value;

        public bool LockServer(float seconds)
        {
            if (!IsServer || !IsOccupied.Value || Locked) return false;
            LockedUntil.Value = MatchClock.Now(NetworkManager) + seconds;
            FindOccupant()?.ItemNoticeRpc("SOMEONE LOCKED YOU IN! [F] TO FORCE IT OPEN");
            PlayHideTransitionClientRpc(transform.position);
            return true;
        }

        private float _noiseTimer;
        private double _lastShoveAt;

        // Ranges match the client sounds below, so bots hear exactly what a player could.
        // Closet doors are quiet enough that ducking in after rounding a corner is a real gamble, not a giveaway.
        public const float TransitionSoundRange = 12f, PingSoundRange = 26f;

        /// <summary>Server: this spot made a sound (range in metres) that a hunter bot can hear.</summary>
        public static event System.Action<HidingSpotInteractable, float> SoundServer;

        private void Awake()
        {
            if (entryPoint == null)
            {
                GameObject ep = new GameObject("EntryPoint");
                ep.transform.SetParent(transform, false);
                ep.transform.localPosition = new Vector3(0f, 0f, 1.35f);
                entryPoint = ep.transform;
            }

            if (hiddenPoint == null)
            {
                GameObject hp = new GameObject("HiddenPoint");
                hp.transform.SetParent(transform, false);
                hp.transform.localPosition = new Vector3(0f, 0.1f, 0f);
                hiddenPoint = hp.transform;
            }
        }

        private void Update()
        {
            if (!IsServer || !IsSpawned || !IsOccupied.Value) return;

            // Validate occupant still exists and is alive
            var occupant = FindOccupant();
            if (occupant == null || !occupant.IsAlive.Value || !occupant.IsHidden.Value)
            {
                ForceReleaseServer();
                return;
            }

            // Bp_Hidden: 30-second periodic sound cue while hidden
            float interval = GameConfig.Instance != null ? GameConfig.Instance.hidingNoiseIntervalSeconds : 30f;
            _noiseTimer += Time.deltaTime;
            if (_noiseTimer >= interval)
            {
                _noiseTimer = 0f;
                SoundServer?.Invoke(this, PingSoundRange);
                PlayHidingNoiseClientRpc(transform.position);
            }
        }

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            if (player == null) return string.Empty;
            if (player.Role.Value != PlayerRole.Survivor)
            {
                return IsOccupied.Value ? $"[F] Search {spotDisplayName}" : $"{spotDisplayName} (Empty)";
            }

            if (IsOccupied.Value)
            {
                if (OccupantObjectId.Value == player.NetworkObjectId)
                {
                    return Locked ? $"LOCKED IN! [F] Shove the {spotDisplayName} door" : $"[F] Exit {spotDisplayName}";
                }
                if (Locked && !player.IsTraitor.Value) return $"[F] Unlock the {spotDisplayName} — someone's locked in";
                return $"{spotDisplayName} (Occupied)";
            }

            return $"[F] Hide in {spotDisplayName}";
        }

        public bool CanInteract(NetworkPlayerCharacter player)
        {
            if (player == null || !player.IsAlive.Value || player.IsStunned.Value)
            {
                return false;
            }

            float dist = Vector3.Distance(player.transform.position, transform.position);
            if (dist > 3.2f) return false;

            if (accessVolume != null)
            {
                if (!accessVolume.enabled || !accessVolume.gameObject.activeInHierarchy) return false;
                Vector3 centre = player.transform.position + Vector3.up * 0.9f;
                if ((accessVolume.ClosestPoint(centre) - centre).sqrMagnitude > 0.0001f) return false;
            }

            if (player.Role.Value == PlayerRole.Hunter) return IsOccupied.Value && !player.IsHidden.Value;
            if (player.Role.Value != PlayerRole.Survivor) return false;

            if (!IsOccupied.Value && !player.IsHidden.Value)
            {
                return true;
            }

            if (IsOccupied.Value && OccupantObjectId.Value == player.NetworkObjectId)
            {
                return true;
            }

            // A teammate outside can let a locked-in guest out.
            return CanUnlockFromOutside(player);
        }

        /// <summary>
        /// Could this guest unlock the spot for whoever Diddy's traitor locked in? A built-in closet only takes interaction
        /// from inside its access volume, so outside it its door (BuiltInClosetDoor) asks this instead.
        /// </summary>
        public bool CanUnlockFromOutside(NetworkPlayerCharacter player) =>
            player != null && Locked && player.Role.Value == PlayerRole.Survivor && player.IsAlive.Value && !player.IsStunned.Value &&
            !player.IsHidden.Value && !player.IsTraitor.Value && !player.IsDealt && OccupantObjectId.Value != player.NetworkObjectId;

        /// <summary>Server: a teammate outside forces the lock. False when they can't (see CanUnlockFromOutside).</summary>
        public bool UnlockFromOutsideServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null || !player.CanActServer || !CanUnlockFromOutside(player)) return false;
            LockedUntil.Value = 0;
            player.PresentInteractionServer(InteractionKind.Door);
            FindOccupant()?.ItemNoticeRpc($"{player.PlayerNameNet.Value.ToString().ToUpperInvariant()} GOT THE DOOR OPEN");
            return true;
        }

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null || !player.CanActServer || !CanInteract(player)) return;

            if (player.Role.Value == PlayerRole.Hunter)
            {
                var occupant = FindOccupant();
                if (occupant != null) SearchOutServer(occupant);
                player.PresentInteractionServer(InteractionKind.Door);
                return;
            }

            if (Locked && OccupantObjectId.Value != player.NetworkObjectId)
            {
                UnlockFromOutsideServer(player);
                return;
            }
            if (!IsOccupied.Value)
            {
                IsOccupied.Value = true;
                OccupantClientId.Value = player.OwnerClientId;
                OccupantObjectId.Value = player.NetworkObjectId;
                _noiseTimer = 0f;

                Vector3 hidePos = hiddenPoint != null ? hiddenPoint.position : transform.position;
                Quaternion hideRot = entryPoint != null ? Quaternion.LookRotation((entryPoint.position - hidePos).normalized, Vector3.up) : transform.rotation;
                player.EnterHidingSpotServer(this, hidePos, hideRot);
                SoundServer?.Invoke(this, TransitionSoundRange);
                PlayHideTransitionClientRpc(transform.position);
            }
            else if (OccupantObjectId.Value == player.NetworkObjectId)
            {
                LeaveServer(player);
            }
        }

        /// <summary>The guest inside wants out: straight out, or one shove at a locked door (each takes a second off, loudly).</summary>
        public void LeaveServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null || OccupantObjectId.Value != player.NetworkObjectId) return;
            if (Locked)
            {
                double now = MatchClock.Now(NetworkManager);
                if (now - _lastShoveAt < ProjectHollywood.Gameplay.DealRules.ShoveInterval) return;
                _lastShoveAt = now;
                LockedUntil.Value -= ProjectHollywood.Gameplay.DealRules.LockForceSeconds;
                SoundServer?.Invoke(this, TransitionSoundRange);
                PlayHideTransitionClientRpc(transform.position);
                if (Locked) return;
            }
            ExitOccupantServer(player);
        }

        /// <summary>
        /// Hunter search: pulls the occupant out. A clear exit is preferred, but when the searcher (or clutter) blocks every
        /// clear spot the survivor is still put out at the entry point, so a search can never silently fail.
        /// </summary>
        public void SearchOutServer(NetworkPlayerCharacter occupant)
        {
            if (!IsServer || occupant == null || OccupantObjectId.Value != occupant.NetworkObjectId) return;
            ProjectHollywood.Networking.MatchStateNetwork.Instance?.NoteDareDragOutServer(); // Closet Raid
            if (ExitOccupantServer(occupant)) return;
            ForceReleaseServer();
            SoundServer?.Invoke(this, TransitionSoundRange);
            PlayHideTransitionClientRpc(transform.position);
        }

        /// <summary>Lets the occupant out at a clear spot; false (and still hidden) when every exit is blocked.</summary>
        public bool ExitOccupantServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null || OccupantObjectId.Value != player.NetworkObjectId) return false;

            if (!TryFindSafeExit(player, out Vector3 exitPos)) return false;
            Quaternion exitRot = transform.rotation;

            LockedUntil.Value = 0;
            IsOccupied.Value = false;
            OccupantClientId.Value = NoOccupantId;
            OccupantObjectId.Value = NoOccupantId;
            _noiseTimer = 0f;

            if (player != null)
            {
                player.ExitHidingSpotServer(exitPos, exitRot);
            }
            SoundServer?.Invoke(this, TransitionSoundRange);
            PlayHideTransitionClientRpc(transform.position);
            return true;
        }

        public void ForceReleaseServer()
        {
            if (!IsServer) return;
            var occupant = FindOccupant();
            LockedUntil.Value = 0;
            IsOccupied.Value = false;
            OccupantClientId.Value = NoOccupantId;
            OccupantObjectId.Value = NoOccupantId;
            _noiseTimer = 0f;

            if (occupant != null && occupant.IsHidden.Value)
            {
                TryFindSafeExit(occupant, out Vector3 exitPos);
                occupant.ExitHidingSpotServer(exitPos, transform.rotation);
            }
        }

        private NetworkPlayerCharacter FindOccupant()
        {
            if (NetworkManager.Singleton != null &&
                NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(OccupantObjectId.Value, out var obj))
                return obj.GetComponent<NetworkPlayerCharacter>();
            return null;
        }

        private bool TryFindSafeExit(NetworkPlayerCharacter player, out Vector3 position)
        {
            var capsule = player.GetComponent<CharacterController>();
            position = entryPoint.position;
            for (int ring = 0; ring <= 2; ring++)
            {
                for (int i = 0; i < (ring == 0 ? 1 : 8); i++)
                {
                    float angle = i * Mathf.PI / 4;
                    Vector3 candidate = entryPoint.position + (transform.right * Mathf.Sin(angle) + transform.forward * Mathf.Cos(angle)) * ring * 0.9f;
                    if (GameplayPhysics.CanOccupy(candidate, capsule.height, capsule.radius, player.transform))
                    {
                        position = candidate;
                        return true;
                    }
                }
            }
            return false;
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PlayHideTransitionClientRpc(Vector3 pos)
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.Play3D(SoundCue.HideEnterExit, pos);
            }
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PlayHidingNoiseClientRpc(Vector3 pos)
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.Play3D(SoundCue.HidingSpotPing, pos, PingSoundRange, 1.0f);
            }
        }
    }
}
