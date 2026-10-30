using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        // Remote players start manual until their owner has sent preferences; the host's local save never controls them.
        private bool _autoPickup, _protectPickupLoad = true, _autoDoors;
        private float _nextPickupCheck;
        private Collider[] _pickupHits = new Collider[32];
        public bool AutoDoorEntryEnabled => _autoDoors;

        private void InitializeGameplayAssists()
        {
            _autoPickup = _autoDoors = IsServer && IsBot.Value;
            _protectPickupLoad = true; _nextPickupCheck = 0f;
            GameplayAssistPreferences.Changed -= SendGameplayAssists;
            if (!IsOwner || IsBot.Value || IsRecoveryProxy.Value) return;
            GameplayAssistPreferences.Changed += SendGameplayAssists;
            SendGameplayAssists();
        }

        private void ShutdownGameplayAssists()
        {
            GameplayAssistPreferences.Changed -= SendGameplayAssists;
            _autoPickup = _autoDoors = false;
        }

        private void SendGameplayAssists()
        {
            if (IsSpawned && IsOwner && !IsBot.Value && !IsRecoveryProxy.Value)
                SetGameplayAssistsRpc(GameplayAssistPreferences.AutoPickup, GameplayAssistPreferences.ProtectLoad, GameplayAssistPreferences.AutoDoors);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void SetGameplayAssistsRpc(bool autoPickup, bool protectLoad, bool autoDoors)
        {
            _autoPickup = autoPickup; _protectPickupLoad = protectLoad; _autoDoors = autoDoors;
            _nextPickupCheck = 0f;
        }

        private bool CanAutoCollect => _autoPickup && CanActServer && !IsHidden.Value && !IsCarryingGuest &&
            !MechanicsMovementLocked && !ActionBusy && !BodyActionLocksInteraction && !_serverJumpCancelled &&
            !IsVaulting && !IsOilSliding.Value && OilRushRemaining.Value <= 0f && Hold.Value.kind == HoldKind.None;

        private bool PickupInReach(Vector3 point) => Mathf.Abs(point.y - transform.position.y) <= AutoPickupRules.HeightReach &&
            new Vector2(point.x - transform.position.x, point.z - transform.position.z).sqrMagnitude <= AutoPickupRules.Reach * AutoPickupRules.Reach;

        public bool CanAutoCollectItem(WorldItemPickup pickup) => CanAutoCollect && pickup != null && pickup.IsSpawned &&
            pickup.isActiveAndEnabled && PickupInReach(pickup.transform.position) &&
            AutoPickupRules.WorldItem(pickup.itemType, HasMeleeWeapon, GreaseCharges.Value > 0, ItemsInHand, _protectPickupLoad);

        private void TickAutoPickupServer()
        {
            if (!CanAutoCollect || Time.time < _nextPickupCheck) return;
            _nextPickupCheck = Time.time + AutoPickupRules.CheckSeconds;
            Vector3 eye = transform.position + Vector3.up * .9f;
            int count;
            do
            {
                count = Physics.OverlapSphereNonAlloc(eye, AutoPickupRules.Reach + .5f, _pickupHits,
                    Physics.AllLayers, QueryTriggerInteraction.Collide);
                if (count < _pickupHits.Length) break;
                _pickupHits = new Collider[_pickupHits.Length * 2];
            } while (true);

            WorldItemPickup best = null; float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var item = _pickupHits[i].GetComponentInParent<WorldItemPickup>();
                if (item == null || item == best || !CanAutoCollectItem(item) || !item.CanInteract(this)) continue;
                float distance = (item.transform.position - transform.position).sqrMagnitude;
                if (distance >= nearest || !GameplayPhysics.HasLineOfSight(eye, item.transform.position, transform, item.transform)) continue;
                best = item; nearest = distance;
            }

            int gadgetIndex = -1;
            var match = MatchStateNetwork.Instance;
            if (match != null && match.IsSpawned && Role.Value == PlayerRole.Survivor)
            {
                for (int i = 0; i < match.Gadgets.Count; i++)
                {
                    var slot = match.Gadgets[i];
                    if (!slot.available || !PickupInReach(slot.position) || !match.CanGrabGadget(this, i) ||
                        !AutoPickupRules.GadgetItem(slot.gadget, HeldGadget.Value, FreezeCharges.Value > 0, TimeCharges.Value > 0, ItemsInHand, _protectPickupLoad)) continue;
                    float distance = (slot.position - transform.position).sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance; gadgetIndex = i;
                }
            }
            // One per check: an item taken here may change the carry limit or slowdown before the next candidate.
            if (gadgetIndex >= 0)
            {
                var gadget = match.Gadgets[gadgetIndex].gadget;
                match.GrabGadgetServer(this, gadgetIndex, false);
                ItemNoticeRpc("PICKED UP " + GadgetRules.Name(gadget));
            }
            else if (best != null) best.TryAutoCollectServer(this);
        }
    }
}
