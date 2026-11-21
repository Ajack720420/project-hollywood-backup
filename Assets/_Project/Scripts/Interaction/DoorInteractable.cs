using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// Host-authoritative door interactable ported from Bp_Door.
    /// Rotates smoothly between closed (0 deg) and open (-90 deg yaw) states and updates colliders.
    /// </summary>
    public class DoorInteractable : NetworkBehaviour, IInteractable, IInteractionAvailability
    {
        [Header("Door Configuration (Bp_Door)")]
        public Transform hingePivot;
        public float openAngleYaw = -90f;
        public float rotationSpeed = 280f;
        public Collider blockingCollider;

        public NetworkVariable<bool> IsOpen = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // Jammed shut by Diddy's traitor (server time it frees up): guests can't open it until then; Diddy can.
        public NetworkVariable<double> JammedUntil = new NetworkVariable<double>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public bool Jammed => IsSpawned && MatchClock.Now(NetworkManager) < JammedUntil.Value;

        // Braced from inside a house (HouseEscapeRules): a guest who shuts one of a house's outside doors from inside wedges
        // a chair under the handle. Guests outside can't open it; Diddy has to kick it in (KicksToBreak kicks); a guest
        // inside just pulls the chair away. Server time it gives way on its own, and the kicks it has taken.
        public NetworkVariable<double> BracedUntil = new NetworkVariable<double>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<byte> BraceKicks = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        // When Diddy began his latest kick, and when a kick last burst the door open (server clock): the kick animation, the
        // shudder, the dust and the fast swing-open on every peer follow these.
        public NetworkVariable<double> KickWindupAt = new NetworkVariable<double>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<double> BurstAt = new NetworkVariable<double>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private double _kickDue; private bool _burstSwing;
        public bool Braced => IsSpawned && !IsOpen.Value && (MatchClock.Now(NetworkManager) < BracedUntil.Value || LockedDown);

        // Locked down by security (round two, MatchStateNetwork.Variety): shut and braced for everyone, inside or out, until
        // LockedUntil. Diddy can still kick it in; a guest inside has to find a window.
        public NetworkVariable<double> LockedUntil = new NetworkVariable<double>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public bool LockedDown => IsSpawned && !IsOpen.Value && MatchClock.Now(NetworkManager) < LockedUntil.Value;

        /// <summary>Server: shut the door and lock it down until <paramref name="until"/> (match clock).</summary>
        public void LockDownServer(double until)
        {
            if (!IsServer) return;
            if (IsOpen.Value) IsOpen.Value = false;
            LockedUntil.Value = until;
            BraceKicks.Value = 0;
        }
        private double _braceReadyAt, _kickReadyAt;
        private int _houseIndex = -2;

        /// <summary>Server: a new match. Shut, with no brace, jam, lockdown, kick or brace cooldown left over from the last one.</summary>
        public void ResetForMatchServer()
        {
            if (!IsServer) return;
            if (IsOpen.Value) IsOpen.Value = false;
            JammedUntil.Value = 0; BracedUntil.Value = 0; BraceKicks.Value = 0; LockedUntil.Value = 0;
            _braceReadyAt = _kickReadyAt = 0; _kickDue = 0; _kicker = null;
        }

        /// <summary>The house this is an outside door of (on its wall line), or null for any other door.</summary>
        public HouseLayout.House OutsideHouse
        {
            get
            {
                if (_houseIndex == -2) { var house = HouseLayout.OutsideDoorHouse(TraversalCenter); _houseIndex = house != null ? house.index : -1; }
                return _houseIndex >= 0 && _houseIndex < HouseLayout.All.Count ? HouseLayout.All[_houseIndex] : null;
            }
        }

        /// <summary>Is <paramref name="point"/> on the house's side of this outside door?</summary>
        public bool InsideHouse(Vector3 point)
        {
            var house = OutsideHouse;
            if (house == null) return false;
            return Vector3.Dot(point - TraversalCenter, HouseInward(house)) > 0f;
        }

        private Vector3 HouseInward(HouseLayout.House house)
        {
            Vector3 normal = TraversalNormal; normal.y = 0f;
            return normal.normalized * Mathf.Sign(Vector3.Dot(house.walls.center - TraversalCenter, normal));
        }

        // Which way is in through a door that isn't a family house's (restaurant, store, mansion): +1 along TraversalNormal,
        // -1 against it, 0 for a door between two rooms or two yards. Measured once: the buildings don't move.
        private int _entrySide = 2;

        /// <summary>
        /// Is this an outside door of a building, and which way is in? A house's from its walls; any other building's from
        /// which side is indoors a couple of metres either side of it (NightLightingDirector.ProbeIndoors: a ceiling over
        /// and walls around). Doors between rooms have indoors on both sides and are not entries.
        /// </summary>
        public bool EntryInward(out Vector3 inward)
        {
            var house = OutsideHouse;
            if (house != null) { inward = HouseInward(house); return true; }
            Vector3 normal = TraversalNormal; normal.y = 0f;
            if (_entrySide == 2)
            {
                _entrySide = 0;
                if (normal.sqrMagnitude > .01f && !InsideAnyHouse(TraversalCenter))
                {
                    Vector3 n = normal.normalized;
                    Vector3 frontAt = TraversalCenter + n * AutoDoorRules.EntryProbeDistance, backAt = TraversalCenter - n * AutoDoorRules.EntryProbeDistance;
                    // In: a ceiling over and walls around. Out: open sky straight up (rooms without ceiling colliders, upstairs
                    // landings and porches never count as the street).
                    bool frontIn = NightLightingDirector.ProbeIndoors(frontAt), backIn = NightLightingDirector.ProbeIndoors(backAt);
                    // A porch roof or portico over the step: the sky a few metres further out still counts.
                    float d = AutoDoorRules.EntryProbeDistance;
                    if (frontIn && !backIn && (OpenSky(backAt) || OpenSky(backAt - n * d))) _entrySide = 1;
                    else if (backIn && !frontIn && (OpenSky(frontAt) || OpenSky(frontAt + n * d))) _entrySide = -1;
                }
            }
            inward = _entrySide != 0 ? normal.normalized * _entrySide : Vector3.zero;
            return _entrySide != 0;
        }

        private bool OpenSky(Vector3 at)
        {
            foreach (var hit in Physics.RaycastAll(at, Vector3.up, AutoDoorRules.OpenSkyReach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(transform)) return false;
            return true;
        }

        // A family house's own doors are judged by its walls (OutsideHouse); the ones within them are between rooms.
        private static bool InsideAnyHouse(Vector3 at)
        {
            foreach (var house in HouseLayout.All)
            {
                var b = house.walls;
                if (at.x > b.min.x && at.x < b.max.x && at.z > b.min.z && at.z < b.max.z && at.y > b.min.y - 1f && at.y < b.max.y) return true;
            }
            return false;
        }

        /// <summary>Automatic entry belongs to someone heading in through an unobstructed outside door, or an electric scooter rider riding straight through any unobstructed unlocked door from either side.</summary>
        public bool CanAutoOpenFromServer(NetworkPlayerCharacter player, Vector3 velocity)
        {
            if (!IsServer || !IsSpawned || IsOpen.Value || player == null || !player.CanActServer || !CanInteract(player) ||
                Braced || LockedDown || Jammed || player.IsVaulting || player.IsOilSliding.Value || player.OilRushRemaining.Value > 0f ||
                player.MechanicsMovementLocked || player.IsSwimming) return false;

            if (player.IsRidingScooter)
            {
                if (!AutoDoorRules.ScooterApproaching(player.transform.position, TraversalCenter, TraversalNormal, velocity))
                    return false;
                return GameplayPhysics.HasLineOfSight(player.transform.position + Vector3.up * .9f, TraversalCenter, player.transform, transform);
            }

            if (!player.AutoDoorEntryEnabled) return false;
            if (!EntryInward(out var inward) || !AutoDoorRules.Approaching(player.transform.position, TraversalCenter, inward, velocity, player.IsCrouching.Value))
                return false;
            return GameplayPhysics.HasLineOfSight(player.transform.position + Vector3.up * .9f, TraversalCenter, player.transform, transform);
        }

        public bool TryAutoOpenServer(NetworkPlayerCharacter player, Vector3 velocity) =>
            CanAutoOpenFromServer(player, velocity) && RequestOpenServer(player);

        /// <summary>Would shutting it now brace it? A loyal guest inside, at an outside door, not braced too recently.</summary>
        public bool CanBraceFrom(NetworkPlayerCharacter player) =>
            IsSpawned && IsOpen.Value && player != null && player.IsLoyalGuest && OutsideHouse != null && InsideHouse(player.transform.position) &&
            MatchClock.Now(NetworkManager) >= _braceReadyAt;

        /// <summary>Kicks still needed to break the brace.</summary>
        public int KicksLeft => HouseEscapeRules.KicksLeft(BraceKicks.Value);

        // Diddy kicks a braced door: every few tenths of a second one lands; the last bursts it open.
        // Diddy starts a kick: his leg goes up (every peer plays it from KickWindupAt), and the kick lands a moment later
        // (TickKick). Returns false: the door has not given way yet.
        private NetworkPlayerCharacter _kicker;
        private bool KickServer(NetworkPlayerCharacter hunter)
        {
            double now = MatchClock.Now(NetworkManager);
            if (_kickDue > 0 || now < _kickReadyAt) return false;
            _kickReadyAt = now + HouseEscapeRules.KickSeconds;
            _kickDue = now + HouseEscapeRules.KickWindupSeconds; _kicker = hunter;
            KickWindupAt.Value = now;
            return false;
        }

        // The kick lands: the brace takes it, or (the last one) the door bursts open.
        private void TickKick()
        {
            if (_kickDue <= 0) return;
            // Cancel throughout the windup, even if a brief interruption would end before contact.
            if (!Braced || _kicker == null || !_kicker.IsSpawned || !_kicker.CanActServer ||
                _kicker.Role.Value != Networking.PlayerRole.Hunter || !CanInteract(_kicker) ||
                !GameplayPhysics.HasLineOfSight(_kicker.transform.position + Vector3.up * .9f, TraversalCenter, _kicker.transform, transform))
            { _kickDue = 0; _kicker = null; return; }
            double now = MatchClock.Now(NetworkManager);
            if (now < _kickDue) return;
            var hunter = _kicker; _kickDue = 0; _kicker = null;
            if (!Braced) return;   // it gave way (or was pulled away) in the meantime
            BraceKicks.Value = (byte)Mathf.Min(255, BraceKicks.Value + 1);
            if (BraceKicks.Value < HouseEscapeRules.KicksToBreak)
            {
                if (hunter != null) hunter.ItemNoticeRpc($"KICK IT · {KicksLeft} MORE");
                return;
            }
            BracedUntil.Value = 0; BraceKicks.Value = 0; LockedUntil.Value = 0;
            _braceReadyAt = now + HouseEscapeRules.BraceCooldown;
            BurstAt.Value = now;
            IsOpen.Value = true;
        }

        private void BraceServer(NetworkPlayerCharacter guest)
        {
            double now = MatchClock.Now(NetworkManager);
            BracedUntil.Value = now + HouseEscapeRules.BraceSeconds;
            BraceKicks.Value = 0;
            _braceReadyAt = now + HouseEscapeRules.BraceSeconds + HouseEscapeRules.BraceCooldown;
            guest.ItemNoticeRpc("DOOR BRACED · GET OUT THE BACK");
        }

        public void JamServer(float seconds)
        {
            if (!IsServer) return;
            if (IsOpen.Value) IsOpen.Value = false;
            JammedUntil.Value = MatchClock.Now(NetworkManager) + seconds;
        }

        private Quaternion _closedLocalRot;
        private Quaternion _openLocalRot;
        private Collider[] _swingColliders;
        // Leaf position, 0 closed .. 1 open, eased toward IsOpen by DoorSwingFeel. Presentation only.
        private float _swing, _swingFrom, _swingTarget, _swingElapsed, _swingDuration, _reboundElapsed = -1f, _reboundDegrees;
        public Vector3 TraversalCenter { get; private set; }
        public Vector3 TraversalNormal { get; private set; }
        // Where the leaf's centre rests when open. With TraversalCenter (closed) it tells AI which side the leaf sweeps.
        public Vector3 OpenLeafCenter { get; private set; }
        public bool HasTraversalClearance => IsSpawned && IsOpen.Value && hingePivot &&
            Quaternion.Angle(hingePivot.localRotation, _openLocalRot) < 12f;

        // A full circle around the hinge rejects safe positions behind it in small rooms.
        // Test the actual moving leaf through its arc, including positions between the endpoints.
        public bool SweepIntersects(CapsuleCollider probe, Vector3 feet, Quaternion actorRotation, float actorRadius) =>
            SweepIntersects(probe, feet, actorRotation, actorRadius, 0f);

        // openEndDegrees leaves the last part of the arc out, so someone resting against the open leaf is not "in" the swing.
        private bool SweepIntersects(CapsuleCollider probe, Vector3 feet, Quaternion actorRotation, float actorRadius, float openEndDegrees)
        {
            if (!hingePivot || !probe) return false;
            if (_swingColliders == null || _swingColliders.Length == 0)
                _swingColliders = hingePivot.GetComponentsInChildren<Collider>(true);
            Quaternion parent = hingePivot.parent ? hingePivot.parent.rotation : Quaternion.identity;
            Quaternion closed = parent * _closedLocalRot, open = parent * _openLocalRot;
            Quaternion inverseCurrent = Quaternion.Inverse(hingePivot.rotation);
            int steps = Mathf.Max(1, Mathf.CeilToInt(Quaternion.Angle(closed, open) / 3f));
            float originalRadius = probe.radius;
            // Six centimetres covers the space between the sampled poses of these door leaves.
            probe.radius = Mathf.Max(originalRadius, actorRadius + .06f);
            try
            {
                float arc = Quaternion.Angle(closed, open), end = arc > 0f ? Mathf.Clamp01(1f - openEndDegrees / arc) : 1f;
                for (int step = 0; step <= steps; step++)
                {
                    Quaternion delta = Quaternion.Slerp(closed, open, (float)step / steps * end) * inverseCurrent;
                    foreach (var leaf in _swingColliders)
                    {
                        if (!leaf || !leaf.enabled || leaf.isTrigger || !leaf.gameObject.activeInHierarchy) continue;
                        Vector3 position = hingePivot.position + delta * (leaf.transform.position - hingePivot.position);
                        Quaternion rotation = delta * leaf.transform.rotation;
                        if (Physics.ComputePenetration(probe, feet, actorRotation, leaf, position, rotation, out _, out _)) return true;
                    }
                }
                return false;
            }
            finally { probe.radius = originalRadius; }
        }

        // Idempotent AI operation: an open door can never be closed by route recovery.
        public bool RequestOpenServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || !IsSpawned || player == null || !player.CanActServer || !CanInteract(player)) return false;
            if (!IsOpen.Value && Jammed && player.IsLoyalGuest) return false;
            if (Braced)
            {
                // Diddy's bot kicks it in like a player; a guest bot outside waits, one inside pulls the chair away.
                if (player.Role.Value == Networking.PlayerRole.Hunter) return KickServer(player);
                if (LockedDown || !InsideHouse(player.transform.position)) return false;
                BracedUntil.Value = 0; BraceKicks.Value = 0;
            }
            if (!IsOpen.Value) player.PresentInteractionServer(InteractionKind.Door);
            IsOpen.Value = true;
            return true;
        }

        private static CapsuleCollider _closeProbe;
        private readonly DoorLeafPassThrough _passThrough = new DoorLeafPassThrough();

        private Collider[] Leaves()
        {
            if (_swingColliders == null || _swingColliders.Length == 0) _swingColliders = hingePivot.GetComponentsInChildren<Collider>(true);
            return _swingColliders;
        }

        // A door can't be slammed through someone else standing in its swing (e.g. a hunter shutting it on a survivor).
        // The player closing it is ignored: opening already swings through them, and closing should mirror that.
        public bool ClosingBlockedByCharacter(NetworkPlayerCharacter closer = null)
        {
            if (!hingePivot) return false;
            if (_closeProbe == null) _closeProbe = BotCollisionSteering.CreateProbe(null);
            foreach (var character in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            {
                if (character == null || character == closer || !character.IsSpawned || !character.IsAlive.Value || character.IsHidden.Value ||
                    character.Role.Value == Networking.PlayerRole.Spectator) continue;
                Vector3 feet = character.transform.position;
                if ((feet - hingePivot.position).sqrMagnitude > 9f) continue;
                var controller = character.GetComponent<CharacterController>();
                float radius = controller ? controller.radius : .38f;
                if (SweepIntersects(_closeProbe, feet, character.transform.rotation, radius, 9f)) return true;
            }
            return false;
        }

        private void Awake()
        {
            if (hingePivot == null)
            {
                hingePivot = transform;
            }

            _closedLocalRot = hingePivot.localRotation;
            _openLocalRot = _closedLocalRot * Quaternion.Euler(0f, openAngleYaw, 0f);
            TraversalCenter = blockingCollider ? blockingCollider.bounds.center : transform.position;
            TraversalNormal = hingePivot.forward;
            // Some recovered leaves have a hinge whose forward runs along the wall: walk through the leaf's thin axis instead.
            if (blockingCollider)
            {
                var size = blockingCollider.bounds.size;
                Vector3 thin = size.x < size.z ? Vector3.right : Vector3.forward;
                if (Mathf.Abs(size.x - size.z) > .3f && Mathf.Abs(Vector3.Dot(TraversalNormal, thin)) < .5f)
                    TraversalNormal = Vector3.Dot(hingePivot.right, thin) < 0 ? -thin : thin;
            }
            Vector3 leaf = Vector3.Scale(hingePivot.localScale, hingePivot.InverseTransformPoint(TraversalCenter));
            Vector3 open = hingePivot.localPosition + _openLocalRot * leaf;
            OpenLeafCenter = hingePivot.parent ? hingePivot.parent.TransformPoint(open) : open;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            IsOpen.OnValueChanged += OnDoorStateChanged;
            ApplyImmediateVisual(IsOpen.Value);
            DoorNavigationObstacle.Attach(blockingCollider, this);
        }

        public override void OnNetworkDespawn()
        {
            if (hingePivot != null) _passThrough.Release(Leaves());
            IsOpen.OnValueChanged -= OnDoorStateChanged;
            base.OnNetworkDespawn();
        }

        private void OnDoorStateChanged(bool previousValue, bool newValue)
        {
            // The close thud waits for the leaf to reach the frame (see Latched).
            if (newValue && AudioManager.Instance != null)
            {
                AudioManager.Instance.Play3D(SoundCue.DoorToggle, transform.position);
            }
        }

        private void Update()
        {
            if (IsServer && IsSpawned) TickKick();
            if (hingePivot == null) return;
            float target = IsSpawned && IsOpen.Value ? 1f : 0f, arc = Mathf.Abs(openAngleYaw);
            // The leaf passes through whoever is in its way instead of shoving them aside (DoorLeafPassThrough).
            bool moving = target != _swingTarget || _swing != target || _reboundElapsed >= 0f;
            if (moving || _passThrough.Active)
            {
                if (_closeProbe == null) _closeProbe = BotCollisionSteering.CreateProbe(null);
                _passThrough.Tick(Leaves(), hingePivot.position, moving, _closeProbe);
            }
            if (target != _swingTarget)
            {
                _swingFrom = _swing; _swingTarget = target; _swingElapsed = 0f; _reboundElapsed = -1f;
                _swingDuration = DoorSwingFeel.Duration((target - _swing) * arc, rotationSpeed);
                // Kicked open: the leaf flies back, then bounces hard off its stop.
                _burstSwing = target > .5f && IsSpawned && BurstAt.Value > 0 && MatchClock.Now(NetworkManager) - BurstAt.Value < .6;
                if (_burstSwing) _swingDuration *= HouseEscapeRules.BurstSwingFactor;
            }
            else if (_swing == target && _reboundElapsed < 0f) return; // settled

            if (_swing != target)
            {
                _swingElapsed += Time.deltaTime;
                float t = _swingDuration > 0f ? _swingElapsed / _swingDuration : 1f;
                _swing = t >= 1f ? target : Mathf.Lerp(_swingFrom, target, DoorSwingFeel.Ease(t, target > .5f));
                if (_swing == target) Latched(Mathf.Abs(target - _swingFrom) * arc);
            }
            else _reboundElapsed += Time.deltaTime;

            float rebound = DoorSwingFeel.Rebound(_reboundElapsed, _reboundDegrees);
            if (_reboundElapsed >= DoorSwingFeel.ReboundSeconds) _reboundElapsed = -1f;
            float pose = arc > 0f ? _swing + (target > .5f ? -rebound : rebound) / arc : _swing;
            hingePivot.localRotation = Quaternion.SlerpUnclamped(_closedLocalRot, _openLocalRot, pose);
        }

        // The leaf hit a stop: bounce back a little, and thud if it shut into the frame.
        private void Latched(float travelled)
        {
            bool opened = _swingTarget > .5f;
            _reboundDegrees = DoorSwingFeel.ReboundDegrees(travelled, opened) * (opened && _burstSwing ? HouseEscapeRules.BurstReboundFactor : 1f);
            _reboundElapsed = _reboundDegrees > 0f ? 0f : -1f;
            if (!opened && travelled > 5f && AudioManager.Instance != null)
                AudioManager.Instance.Play3D(SoundCue.DoorClose, transform.position);
        }

        private void ApplyImmediateVisual(bool open)
        {
            if (hingePivot == null) return;
            _swing = _swingFrom = _swingTarget = open ? 1f : 0f; _reboundElapsed = -1f;
            hingePivot.localRotation = open ? _openLocalRot : _closedLocalRot;
        }

        public bool HasAvailableAction(NetworkPlayerCharacter player)
        {
            if (player == null) return false;
            if (IsOpen.Value) return true;
            if (Jammed && player.IsLoyalGuest) return false;
            return !Braced || player.Role.Value == Networking.PlayerRole.Hunter || (!LockedDown && InsideHouse(player.transform.position));
        }

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            bool open = IsSpawned && IsOpen.Value;
            if (!open && Jammed && player != null && player.IsLoyalGuest) return "THE DOOR WON'T BUDGE — IT'S JAMMED";
            if (!open && Braced && player != null)
            {
                if (player.Role.Value == Networking.PlayerRole.Hunter) return $"[F] KICK IT IN  ({KicksLeft} left)";
                if (LockedDown) return "LOCKED DOWN BY SECURITY — FIND A WINDOW";
                return InsideHouse(player.transform.position) ? "[F] Pull the chair away and open" : "IT'S BRACED FROM INSIDE";
            }
            if (open && CanBraceFrom(player)) return "[F] Slam the door and brace it";
            return open ? "[F] Close Door" : "[F] Open Door";
        }

        public bool CanInteract(NetworkPlayerCharacter player)
        {
            if (player == null || !player.IsAlive.Value || player.IsHidden.Value || player.IsStunned.Value)
            {
                return false;
            }
            return Vector3.Distance(player.transform.position, transform.position) <= 3.0f;
        }

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || player == null || !player.CanActServer || !CanInteract(player)) return;
            if (IsOpen.Value && ClosingBlockedByCharacter(player)) { player.ItemNoticeRpc("SOMEONE IS IN THE DOORWAY"); return; }
            if (!IsOpen.Value && Jammed && player.IsLoyalGuest) { player.ItemNoticeRpc("IT'S JAMMED — IT WON'T OPEN"); return; }
            if (Braced)
            {
                if (player.Role.Value == Networking.PlayerRole.Hunter) { KickServer(player); return; }
                if (LockedDown) { player.ItemNoticeRpc("LOCKED DOWN BY SECURITY — FIND A WINDOW"); return; }
                if (!InsideHouse(player.transform.position)) { player.ItemNoticeRpc("IT'S BRACED FROM INSIDE"); return; }
                BracedUntil.Value = 0; BraceKicks.Value = 0;   // pulled the chair away
                _braceReadyAt = MatchClock.Now(NetworkManager) + 3.0;
            }
            bool brace = IsOpen.Value && CanBraceFrom(player);
            IsOpen.Value = !IsOpen.Value;
            if (brace) BraceServer(player);
            player.PresentInteractionServer(InteractionKind.Door);
        }
    }
}
