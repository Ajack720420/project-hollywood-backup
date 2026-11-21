using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        // A dive through a back window rides the vault's timer, with its own arc (high enough to clear the sill) and no
        // collision check on the way: the frame and the wall round it are exactly what it goes through.
        private float _vaultArc;
        private bool _vaultThroughWall;

        /// <summary>
        /// Server: dive from <paramref name="from"/> (the stand point on this side) through a window whose sill is at
        /// <paramref name="sillY"/> to <paramref name="destination"/>. False when something stops it (busy, holding, landing blocked).
        /// </summary>
        public bool PerformWindowDiveServer(Vector3 destination, Vector3 from, float sillY, Transform window)
        {
            if (!CanActServer || IsHidden.Value || IsOilSliding.Value || OilRushRemaining.Value > 0 || _vaultTimer > 0f || !GameplayPhysics.IsFinite(destination)) return false;
            if (Hold.Value.kind != HoldKind.None || MechanicsMovementLocked || ActionBusy) return false;
            if (!GameplayPhysics.CanOccupy(destination + Vector3.up * .03f, _cc.height, _cc.radius, transform)) return false;
            _vaultCarrySpeed = _serverPlanar.magnitude;
            ResetMovementEpochServer();
            Vector3 start = transform.position;
            // Lined up with the window first, so the arc goes through the opening and not the wall beside it.
            if (new Vector2(start.x - from.x, start.z - from.z).sqrMagnitude > .04f) start = new Vector3(from.x, start.y, from.z);
            _vaultStartPos = start;
            _vaultTargetPos = destination;
            _vaultObstacle = window;
            _vaultDuration = HouseEscapeRules.DiveSeconds;
            _vaultTimer = _vaultDuration;
            // Feet clear the sill where the arc crosses the window face (about 40% of the way).
            float crossing = .4f, lineY = Mathf.Lerp(start.y, destination.y, crossing);
            _vaultArc = Mathf.Max(.8f, (sillY + .1f - lineY) / Mathf.Sin(crossing * Mathf.PI));
            _vaultThroughWall = true;
            ShowVaultServer(VaultKind.Window, start, destination);
            Vector3 heading = destination - start; heading.y = 0f;
            if (heading.sqrMagnitude > .01f) { _serverLookYaw = Quaternion.LookRotation(heading).eulerAngles.y; transform.rotation = Quaternion.Euler(0f, _serverLookYaw, 0f); SyncedYaw.Value = _serverLookYaw; }
            _cc.enabled = false;
            PresentInteractionServer(InteractionKind.Pickup);
            return true;
        }

        /// <summary>Jump at a back window (facing it, close): dive through, like the interact does.</summary>
        private bool TryDiveWindowByJumpServer()
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || Role.Value != PlayerRole.Survivor) return false;
            int index = match.DiveableWindowFor(this);
            if (index < 0) return false;
            var slot = match.EscapeWindows[index];
            Vector3 toWindow = slot.face - transform.position; toWindow.y = 0f;
            if (toWindow.sqrMagnitude < .0001f || Vector3.Dot(transform.forward, toWindow.normalized) < .5f) return false;
            return match.DiveWindowServer(this, index);
        }
    }
}
