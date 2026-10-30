using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Wal-Debt interactions: carry and set down a supply carton, restock a shelf with it, search a shelf for an existing
    // supply, and push the shopping cart. The host owns the carried object's identity (one holder at a time), the shelf
    // reservation and the single grant at the end of a search, and every cart step's collision.
    public partial class NetworkPlayerCharacter
    {
        private ShelfSearchSpot _searchSpot;
        private uint _searchSequence;
        private float _searchYaw;
        private Vector3 _cartFrom;
        private float _cartFromYaw, _cartYaw;

        public ShelfSearchSpot SearchingSpot => _searchSpot;

        private static SupplyCartonProp CartonByIndex(int index)
        {
            var world = MechanicsWorldDirector.Instance;
            if (world == null) return null;
            foreach (var c in world.cartons) if (c && c.propIndex == index) return c;
            return null;
        }

        private bool HandsFreeForPropServer(bool survivorOnly)
        {
            if (!IsServer || !CanActServer || IsHidden.Value || (survivorOnly && Role.Value != PlayerRole.Survivor)) return false;
            if (Hold.Value.kind != HoldKind.None) { MechanicsNoticeServer("YOUR HANDS ARE FULL"); return false; }
            if (ActionBusy || _vaultTimer > 0 || IsOilSliding.Value || OilRushRemaining.Value > 0 || BodyActionLocksInteraction || SwitchActive.Value) return false;
            return !BodyActionBusy || IsSoftBodyAction;
        }

        // ---------------------------------------------------------------- cartons
        public bool TryPickUpCartonServer(SupplyCartonProp carton)
        {
            var world = MechanicsWorldDirector.Instance;
            if (carton == null || world == null || !HandsFreeForPropServer(true)) return false;
            if (!world.PropAvailable(carton.propIndex)) { MechanicsNoticeServer("SOMEONE ALREADY HAS THAT CARTON"); return false; }
            if ((transform.position - carton.transform.position).sqrMagnitude > 2.6f * 2.6f) return false;
            if (BodyActionBusy) CancelBodyActionServer();
            world.SetHeldServer(carton.propIndex, NetworkObjectId);
            Hold.Value = new HoldState { kind = HoldKind.Carton, id = (short)carton.propIndex, since = PresentationTime };
            IsCrouching.Value = false;
            PresentInteractionServer(InteractionKind.Pickup);
            MechanicsNoticeServer("SUPPLY CARTON — CARRY IT TO A PICKED-CLEAN SHELF");
            return true;
        }

        // Puts the carton on clear floor in front (forced drops use the feet when there is no room), never through a wall.
        private void DropCartonServer(bool forced)
        {
            if (Hold.Value.kind != HoldKind.Carton) return;
            int index = Hold.Value.id;
            var world = MechanicsWorldDirector.Instance; var carton = CartonByIndex(index);
            if (!TryFindCartonSpot(carton, out var spot))
            {
                if (!forced) { MechanicsNoticeServer("NO ROOM TO PUT IT DOWN HERE"); return; }
                spot = MechanicsWorldDirector.GroundBelow(transform.position + Vector3.up * .3f);
            }
            world?.PlaceServer(index, spot, transform.eulerAngles.y);
            Hold.Value = new HoldState { since = PresentationTime };
        }

        private bool TryFindCartonSpot(SupplyCartonProp carton, out Vector3 spot)
        {
            Vector3 half = carton ? carton.halfExtents : new Vector3(.24f, .17f, .2f);
            var rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            Vector3 eye = transform.position + Vector3.up * 1.2f;
            foreach (float d in new[] { .75f, .55f, .35f })
            {
                Vector3 p = transform.position + rotation * Vector3.forward * d;
                if (!Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var hit, 2.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < .7f) continue;
                if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                Vector3 centre = hit.point + Vector3.up * (half.y + .02f);
                if (Blocked(centre, half * .95f, rotation) || !GameplayPhysics.HasLineOfSight(eye, centre, transform, null)) continue;
                spot = hit.point; return true;
            }
            spot = default; return false;
        }

        private bool Blocked(Vector3 centre, Vector3 half, Quaternion rotation)
        {
            int n = Physics.OverlapBoxNonAlloc(centre, half, PropHits, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!PropHits[i].transform.IsChildOf(transform)) return true;
            return false;
        }
        private static readonly Collider[] PropHits = new Collider[16];

        // ---------------------------------------------------------------- shelves
        public void InteractShelfServer(ShelfSearchSpot spot)
        {
            if (spot == null) return;
            if (Hold.Value.kind == HoldKind.Carton) TryRestockShelfServer(spot);
            else TryStartShelfSearchServer(spot);
        }

        private bool CanHoldReward(PickupItemType type)
        {
            var cfg = GameConfig.Instance;
            switch (type)
            {
                case PickupItemType.Medkit: return MedkitCount.Value < 3;
                case PickupItemType.BaseballBat: return BatDurability.Value <= 0 && !HoldingSpatula && !IsTraitor.Value;
                case PickupItemType.EnergyDrink: return SugarRushRemaining.Value <= 0;
                case PickupItemType.CookingOil: return GreaseCharges.Value < UniqueItemRules.MaxGrease;
                case PickupItemType.Helmet: return HelmetCharges.Value < UniqueItemRules.MaxHelmet;
                case PickupItemType.Spatula: return !HoldingSpatula;
                default: return false;
            }
        }

        private bool TryStartShelfSearchServer(ShelfSearchSpot spot)
        {
            var world = MechanicsWorldDirector.Instance;
            if (world == null || !HandsFreeForPropServer(true)) return false;
            if ((transform.position - spot.StandPoint).sqrMagnitude > 2.4f * 2.4f) return false;
            if (!world.ShelfReady(spot.spotIndex))
            {
                TryReactServer(ReactionKind.Disappointed);
                MechanicsNoticeServer($"PICKED CLEAN — RESTOCKS IN {Mathf.CeilToInt(world.ShelfRestockIn(spot.spotIndex))}s, OR BRING A SUPPLY CARTON");
                return false;
            }
            if (!CanHoldReward(spot.Reward)) { MechanicsNoticeServer("YOU CAN'T CARRY ANY MORE OF THAT"); return false; }
            if (!ShelfSearchSpot.TryReserveServer(spot, this)) { MechanicsNoticeServer("SOMEONE IS ALREADY SEARCHING THERE"); return false; }
            if (BodyActionBusy) CancelBodyActionServer();
            Vector3 toShelf = spot.transform.position - transform.position; toShelf.y = 0;
            _searchYaw = toShelf.sqrMagnitude > .01f ? Quaternion.LookRotation(toShelf).eulerAngles.y : spot.FacingYaw;
            _searchSpot = spot;
            BeginBodyActionServer(BodyActionKind.Search, (byte)SearchKind.Shelf, MechanicsTuning.Instance.shelfSearchSeconds);
            _searchSequence = BodyAction.Value.sequence;
            ResetMovementEpochServer(); SendMovementSnapshot(true);
            return true;
        }

        // Exactly one grant per completed search: the shelf is reserved for this searcher, and its stock is spent here.
        private void CompleteShelfSearchServer()
        {
            var spot = _searchSpot;
            ReleaseSearchServer();
            EndBodyActionServer();
            ResetMovementEpochServer(); SendMovementSnapshot(true);
            var world = MechanicsWorldDirector.Instance;
            if (spot == null || world == null || !world.ShelfReady(spot.spotIndex)) return;
            var reward = spot.Reward;
            if (TryCollectItemServer(reward))
            {
                world.MarkShelfSearchedServer(spot.spotIndex, MechanicsTuning.Instance.shelfRestockSeconds);
                if (reward == PickupItemType.BaseballBat) MatchStateNetwork.Instance?.NoteShelfBatGivenServer();
                MechanicsNoticeServer("FOUND " + ShelfSearchSpot.RewardName(reward).ToUpperInvariant());
            }
            else MechanicsNoticeServer("NOTHING YOU CAN CARRY");
        }

        private void ReleaseSearchServer()
        {
            if (_searchSpot != null) ShelfSearchSpot.ReleaseServer(_searchSpot, this);
            _searchSpot = null;
        }

        private void TryRestockShelfServer(ShelfSearchSpot spot)
        {
            var world = MechanicsWorldDirector.Instance;
            if (world == null || Hold.Value.kind != HoldKind.Carton || !CanActServer) return;
            if ((transform.position - spot.StandPoint).sqrMagnitude > 2.4f * 2.4f) return;
            if (world.ShelfReady(spot.spotIndex)) { MechanicsNoticeServer("THAT SHELF IS ALREADY STOCKED"); return; }
            world.ConsumeServer(Hold.Value.id, MechanicsTuning.Instance.cartonRespawnSeconds);
            world.RestockShelfServer(spot.spotIndex);
            Hold.Value = new HoldState { since = PresentationTime };
            PresentInteractionServer(InteractionKind.Pickup);
            MechanicsNoticeServer("SHELF RESTOCKED — SEARCH IT");
        }

        // ---------------------------------------------------------------- shopping cart
        public bool TryGrabCartServer(ShoppingCartProp cart)
        {
            var world = MechanicsWorldDirector.Instance;
            if (cart == null || world == null || !HandsFreeForPropServer(false)) return false;
            if (!world.PropAvailable(cart.propIndex)) { MechanicsNoticeServer("SOMEONE IS ALREADY PUSHING IT"); return false; }
            float yaw = cart.transform.eulerAngles.y;
            Vector3 stand = cart.StandPoint(cart.transform.position, yaw);
            if ((transform.position - stand).sqrMagnitude > 2.2f * 2.2f) return false;
            if (!GameplayPhysics.CanOccupy(stand, 1.8f, CapsuleRadius, transform, cart.transform)) { MechanicsNoticeServer("NO ROOM BEHIND THE CART"); return false; }
            if (BodyActionBusy) CancelBodyActionServer();
            world.SetHeldServer(cart.propIndex, NetworkObjectId);
            Hold.Value = new HoldState { kind = HoldKind.Cart, id = (short)cart.propIndex, since = PresentationTime };
            _cartFrom = transform.position; _cartFromYaw = transform.eulerAngles.y; _cartYaw = yaw;
            IsCrouching.Value = false;
            BeginBodyActionServer(BodyActionKind.PushEnter, 0, MechanicsRules.PushEnterSeconds);
            ResetMovementEpochServer(); SendMovementSnapshot(true);
            return true;
        }

        private void TickCartServer(float dt)
        {
            var cart = ShoppingCartProp.ByIndex(Hold.Value.id);
            if (cart == null) { ReleaseCartServer(); return; }
            Vector3 position = transform.position; float yaw = transform.eulerAngles.y;
            _serverJumpRequested = false; IsSprinting.Value = false;
            if (IsBodyAction(BodyActionKind.PushEnter))
            {
                // Step up to the handle and turn to the cart's heading; the cart itself does not move yet.
                float t = Mathf.SmoothStep(0, 1, BodyActionElapsed / Mathf.Max(.01f, BodyAction.Value.duration));
                position = Vector3.Lerp(_cartFrom, cart.StandPoint(cart.transform.position, _cartYaw), t);
                yaw = Mathf.LerpAngle(_cartFromYaw, _cartYaw, t);
                PlacePusher(position, yaw);
                return;
            }
            if (IsBodyAction(BodyActionKind.PushExit)) { PlacePusher(position, yaw); return; }

            // Steer toward the camera heading at a limited turn rate; forward/back input drives (backing up is slower).
            var tuning = MechanicsTuning.Instance;
            float newYaw = _cartYaw + Mathf.Clamp(Mathf.DeltaAngle(_cartYaw, _serverLookYaw), -tuning.cartTurnDegreesPerSecond * dt, tuning.cartTurnDegreesPerSecond * dt);
            float drive = Mathf.Clamp(_serverMoveInput.y, -.5f, 1f) * tuning.cartPushSpeed * ItemSpeedFactor() * ArsenalSpeedFactor();
            if (TryCartStep(cart, position, newYaw, drive * dt, out var moved)) { _cartYaw = newYaw; position = moved; }
            else if (TryCartStep(cart, position, _cartYaw, drive * dt, out moved)) position = moved;
            else if (TryCartStep(cart, position, newYaw, 0, out moved)) _cartYaw = newYaw;
            PlacePusher(position, _cartYaw);
            cart.SetPose(cart.CartPosition(position, _cartYaw), _cartYaw);
        }

        // One collision-checked cart step: the cart box must be clear (no wall, no other player) and inside the store,
        // and the pusher's capsule must fit behind it.
        private bool TryCartStep(ShoppingCartProp cart, Vector3 pusher, float yaw, float distance, out Vector3 next)
        {
            next = pusher + Quaternion.Euler(0, yaw, 0) * Vector3.forward * distance;
            if (Physics.Raycast(next + Vector3.up * .5f, Vector3.down, out var ground, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) next.y = ground.point.y;
            Vector3 cartAt = cart.CartPosition(next, yaw);
            return cart.InZone(cartAt) && cart.PoseClear(cartAt, yaw, transform) && GameplayPhysics.CanOccupy(next, 1.8f, CapsuleRadius, transform, cart.transform);
        }

        private void PlacePusher(Vector3 position, float yaw)
        {
            if (_cc != null) _cc.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            if (_cc != null) _cc.enabled = IsAlive.Value && !IsHidden.Value;
            _verticalVelocity = 0;
            SyncedPosition.Value = position; SyncedYaw.Value = yaw;
        }

        public void TryReleaseCartServer()
        {
            if (Hold.Value.kind != HoldKind.Cart || IsBodyAction(BodyActionKind.PushEnter) || IsBodyAction(BodyActionKind.PushExit)) return;
            BeginBodyActionServer(BodyActionKind.PushExit, 0, MechanicsRules.PushExitSeconds);
        }

        private void FinishCartReleaseServer()
        {
            EndBodyActionServer();
            ReleaseCartServer();
        }

        // Leaves the cart exactly where it stands, for everyone; the pusher keeps a position already checked as clear.
        private void ReleaseCartServer()
        {
            if (Hold.Value.kind != HoldKind.Cart) return;
            var cart = ShoppingCartProp.ByIndex(Hold.Value.id);
            var world = MechanicsWorldDirector.Instance;
            if (cart != null && world != null) world.PlaceServer(cart.propIndex, cart.transform.position, cart.transform.eulerAngles.y);
            if (IsBodyAction(BodyActionKind.PushEnter) || IsBodyAction(BodyActionKind.PushExit)) EndBodyActionServer();
            Hold.Value = new HoldState { since = PresentationTime };
            PlaceOnFootServer(transform.position, transform.eulerAngles.y);
        }
    }
}
