using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        private Collider[] _autoDoorHits = new Collider[64];
        private float _nextAutoDoorCheck;

        private void TryAutoOpenNearbyDoorServer(Vector3 velocity)
        {
            if (!AutoDoorEntryEnabled || !CanActServer || IsCrouching.Value || velocity.sqrMagnitude < AutoDoorRules.MinRunSpeed * AutoDoorRules.MinRunSpeed ||
                Time.time < _nextAutoDoorCheck) return;
            _nextAutoDoorCheck = Time.time + AutoDoorRules.CheckSeconds;
            Vector3 centre = transform.position + Vector3.up * .9f;
            int count;
            do
            {
                count = Physics.OverlapSphereNonAlloc(centre, AutoDoorRules.Reach, _autoDoorHits,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
                if (count < _autoDoorHits.Length) break;
                _autoDoorHits = new Collider[_autoDoorHits.Length * 2];
            } while (true);

            DoorInteractable best = null; float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var door = _autoDoorHits[i].GetComponentInParent<DoorInteractable>();
                if (door == null || door == best || door.IsOpen.Value) continue;
                float distance = (door.TraversalCenter - centre).sqrMagnitude;
                if (distance >= nearest || !door.CanAutoOpenFromServer(this, velocity)) continue;
                best = door; nearest = distance;
            }
            if (best != null) best.TryAutoOpenServer(this, velocity);
        }
    }
}
