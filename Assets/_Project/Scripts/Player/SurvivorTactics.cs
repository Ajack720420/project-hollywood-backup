using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Player
{
    [RequireComponent(typeof(NetworkPlayerCharacter), typeof(BotPathFollower))]
    public sealed class SurvivorTactics : MonoBehaviour
    {
        private NetworkPlayerCharacter _actor, _hunter;
        private BotPathFollower _route;
        private Vector3 _rememberedHunter;
        private float _seenAt = -100, _decisionAt, _senseAt, _hiddenAt;
        private HidingSpotInteractable _hiding;
        private WorldItemPickup _pickup;
        private VaultObstacle _vault;
        private float _vaultRetryAfter, _drinkCheckAt;
        private void Awake() { _actor = GetComponent<NetworkPlayerCharacter>(); _route = GetComponent<BotPathFollower>(); }
        private void Update()
        {
            if (!_actor.IsSpawned || !_actor.IsServer || !_actor.IsBot.Value || _actor.Role.Value != PlayerRole.Survivor) return;
            if (!_actor.CanActServer) { _route.Stop(); return; }
            if (Time.time >= _senseAt)
            {
                _senseAt = Time.time + .25f; _hunter = null;
                foreach (var candidate in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                    if (candidate.IsAlive.Value && candidate.Role.Value == PlayerRole.Hunter && !candidate.IsCloaked.Value &&
                        Vector3.Distance(transform.position, candidate.transform.position) < 18 &&
                        GameplayPhysics.HasLineOfSight(transform.position + Vector3.up, candidate.transform.position + Vector3.up, transform, candidate.transform))
                    { _hunter = candidate; _rememberedHunter = candidate.transform.position; _seenAt = Time.time; break; }
            }
            bool threatened = Time.time - _seenAt < 4.5f;
            if (_actor.IsHidden.Value)
            {
                _route.Stop();
                if (!threatened && Time.time - _hiddenAt > 5) { _actor.PerformInteractServer(); _hiding = null; _decisionAt = 0; }
                return;
            }
            if (!threatened && _actor.Health.Value <= 75 && _actor.MedkitCount.Value > 0) _actor.PerformHealServer();
            if (_hunter && !_hunter.IsStunned.Value && !_hunter.GadgetStunImmune && _actor.HeldGadget.Value != Gadget.None &&
                !_actor.ActionBusy && AimGadget()) return;
            // Chased past a cooler: drink now (energy drinks are never picked up by walking over them).
            if (threatened && Time.time >= _drinkCheckAt)
            {
                _drinkCheckAt = Time.time + .5f;
                foreach (var drink in FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None))
                    if (drink.itemType == PickupItemType.EnergyDrink && drink.CanInteract(_actor)) { drink.InteractServer(_actor); break; }
            }
            if (_hunter && !_hunter.IsStunned.Value && Vector3.Distance(transform.position, _hunter.transform.position) < 2.1f && _actor.HasMeleeWeapon)
            {
                _actor.EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat;
                Vector3 delta = _hunter.transform.position - transform.position; delta.y = 0;
                float yaw = Quaternion.LookRotation(delta.sqrMagnitude > .01f ? delta : transform.forward).eulerAngles.y;
                _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 360 * Time.deltaTime), false);
                if (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, yaw)) < 25) _actor.PerformPrimaryAttackServer();
                return;
            }
            if (_actor.ActionBusy || _actor.IsVaulting) { _route.Stop(); return; }
            var match = MatchStateNetwork.Instance;
            if (match != null)
                for (int i = 0; i < match.Gadgets.Count; i++)
                    if (match.CanGrabGadget(_actor, i)) { match.GrabGadgetServer(_actor, i); _decisionAt = 0; break; }
            if (match != null && match.ReceiptMode.Value && ObjectiveTick(match, threatened)) return;
            if (_vault && _vault.CanInteract(_actor) && _route.Reached)
            {
                _vault.InteractServer(_actor);
                _vault = null; _vaultRetryAfter = Time.time + 3;
                if (_actor.IsVaulting) { _route.Clear(); return; }
            }
            if (Time.time >= _decisionAt || !_route.HasRoute || _route.Reached)
            { _decisionAt = Time.time + (threatened ? 1.0f : 3.5f); Decide(threatened); }
            if (_hiding && _hiding.CanInteract(_actor) && !_hiding.IsOccupied.Value &&
                (!_hunter || Vector3.Distance(_hunter.transform.position, transform.position) > 7))
            { _hiding.InteractServer(_actor); if (_actor.IsHidden.Value) _hiddenAt = Time.time; }
            if (!threatened && _pickup && _pickup.IsAvailable.Value && _pickup.CanInteract(_actor)) _pickup.InteractServer(_actor);
            _route.Tick(false);
        }
        private void Decide(bool threatened)
        {
            var path = new NavMeshPath(); float best = float.NegativeInfinity;
            Vector3 destination = transform.position; _hiding = null; _pickup = null; _vault = null;
            float phase = (_actor.NetworkObjectId % 8) * 37;
            for (int i = 0; i < 16; i++)
            {
                float angle = (phase + i * 22.5f) * Mathf.Deg2Rad;
                Vector3 candidate = transform.position + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (i % 2 == 0 ? 5 : 9);
                // A generated escape point can be on lower outdoor ground. Project it
                // before path validation; carrying the indoor floor height traps bots inside.
                if (!NavMesh.SamplePosition(candidate,out var ground,2,NavMesh.AllAreas) ||
                    ground.position.y > transform.position.y + .4f ||
                    !BotNavigationWorld.Path(transform.position, ground.position, path, out var sampled)) continue;
                float length = BotNavigationWorld.Length(path);
                if (length < 2 || length > 22) continue;
                float score = threatened ? Vector3.Distance(sampled, _rememberedHunter) * 2 - length * .35f : Random.value * 8 - length * .1f;
                if (threatened && !GameplayPhysics.HasLineOfSight(_rememberedHunter + Vector3.up, sampled + Vector3.up, _hunter ? _hunter.transform : null, null)) score += 10;
                if (threatened && path.corners.Length > 1 && Vector3.Distance(path.corners[1], _rememberedHunter) < 2.7f) score -= 30;
                if (score > best) { best = score; destination = sampled; }
            }
            if (threatened && !_hunter)
                foreach (var spot in FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None))
                {
                    var approach = spot.accessVolume && spot.hiddenPoint ? spot.hiddenPoint : spot.entryPoint;
                    if (spot.IsOccupied.Value || !approach || !BotNavigationWorld.Path(transform.position, approach.position, path, out var sampled)) continue;
                    float length = BotNavigationWorld.Length(path);
                    if (length > 7 || GameplayPhysics.HasLineOfSight(_rememberedHunter + Vector3.up, sampled + Vector3.up, null, spot.transform)) continue;
                    float score = Vector3.Distance(sampled, _rememberedHunter) * 2 + 14 - length;
                    if (score > best) { best = score; destination = sampled; _hiding = spot; }
                }
            if (threatened && Time.time >= _vaultRetryAfter)
                foreach (var vault in FindObjectsByType<VaultObstacle>())
                {
                    Vector3 direction = vault.transform.position - transform.position; direction.y = 0;
                    if (direction.sqrMagnitude < .1f || direction.magnitude > 5) continue;
                    direction.Normalize();
                    Vector3 approach = vault.transform.position - direction * 1.15f; approach.y = transform.position.y;
                    Vector3 landing = vault.transform.position + direction * (vault.vaultDistance * .65f); landing.y = transform.position.y;
                    if (!BotNavigationWorld.Path(transform.position, approach, path, out var sampled) ||
                        !NavMesh.SamplePosition(landing, out var ground, .45f, NavMesh.AllAreas) || Mathf.Abs(ground.position.y - landing.y) > .35f ||
                        !GameplayPhysics.CanOccupy(landing, 1.8f, .34f, transform) ||
                        Vector3.Distance(landing, _rememberedHunter) < Vector3.Distance(transform.position, _rememberedHunter) + 1) continue;
                    float score = Vector3.Distance(landing, _rememberedHunter) * 2 + 2 - BotNavigationWorld.Length(path) * .35f;
                    if (!GameplayPhysics.HasLineOfSight(_rememberedHunter + Vector3.up, landing + Vector3.up, null, null)) score += 10;
                    if (score > best) { best = score; destination = sampled; _vault = vault; _hiding = null; }
                }
            if (!threatened)
                foreach (var pickup in FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None))
                {
                    if (pickup.itemType == PickupItemType.BabyOil || pickup.itemType == PickupItemType.EnergyDrink ||
                        ((pickup.itemType == PickupItemType.BaseballBat || pickup.itemType == PickupItemType.Spatula) && _actor.HasMeleeWeapon) ||
                        (pickup.itemType == PickupItemType.Medkit && _actor.MedkitCount.Value >= 3) ||
                        (pickup.itemType == PickupItemType.CookingOil && _actor.GreaseCharges.Value >= UniqueItemRules.MaxGrease) ||
                        (pickup.itemType == PickupItemType.Helmet && _actor.HelmetCharges.Value >= UniqueItemRules.MaxHelmet)) continue;
                    if (!pickup.IsAvailable.Value || !BotNavigationWorld.InteractionPath(transform.position, pickup.transform, path, out var sampled)) continue;
                    float length = BotNavigationWorld.Length(path);
                    if (length > 20) continue;
                    float score = 18 - length;
                    if (score > best) { best = score; destination = sampled; _pickup = pickup; }
                }
            var match = MatchStateNetwork.Instance;
            // A gadget is worth a short detour: it's the only way to buy an escape from close range.
            if (match != null && !threatened && _actor.HeldGadget.Value == Gadget.None)
                for (int i = 0; i < match.Gadgets.Count; i++)
                {
                    if (!match.Gadgets[i].available || !BotNavigationWorld.Path(transform.position, match.Gadgets[i].position, path, out var sampled)) continue;
                    float length = BotNavigationWorld.Length(path);
                    if (length > 24) continue;
                    float score = 24 - length * .6f;
                    if (score > best) { best = score; destination = sampled; _hiding = null; _pickup = null; _vault = null; }
                }
            // Leak the receipts: grab one, get it to a tip line, then sprint for the raided gate.
            bool raid = match != null && match.Raid.Value != RaidStage.None;
            if (match != null && (!threatened || raid || (_actor.CarriedReceipt.Value >= 0 && !_hunter)) &&
                match.TryGetSurvivorGoal(_actor, out var goal, out _, out _) &&
                BotNavigationWorld.Path(transform.position, goal, path, out var objectiveTarget))
            {
                float length = BotNavigationWorld.Length(path);
                float score = (raid ? 60 : 26) - length * .25f;
                if (threatened && path.corners.Length > 1 && Vector3.Distance(path.corners[1], _rememberedHunter) < 3f) score -= 40;
                if (score > best) { best = score; destination = objectiveTarget; _hiding = null; _pickup = null; _vault = null; }
            }
            if (best > float.NegativeInfinity) _route.SetDestination(destination, true);
            else _route.Clear();
        }

        // Face Diddy and fire the held gadget when its specific condition is met.
        private bool AimGadget()
        {
            Vector3 delta = _hunter.transform.position - transform.position; delta.y = 0;
            float distance = delta.magnitude;
            if (distance < .1f) return false;
            var gadget = _actor.HeldGadget.Value;
            bool usable = gadget switch
            {
                Gadget.AirHorn => distance < GadgetRules.HornRadius - .6f,
                Gadget.PaparazziCamera => distance < GadgetRules.CameraRange - 1.5f &&
                    Vector3.Dot(_hunter.transform.forward, -delta / distance) > GadgetRules.CameraFacingDot + .15f,
                Gadget.Subpoena => distance > 3f && distance < GadgetRules.SubpoenaRange - 3f,
                _ => false
            };
            if (!usable || !GameplayPhysics.HasLineOfSight(transform.position + Vector3.up * 1.3f, _hunter.transform.position + Vector3.up * 1.4f, transform, _hunter.transform))
                return false;
            float yaw = Quaternion.LookRotation(delta).eulerAngles.y;
            _actor.SetBotInputServer(Vector2.zero, Mathf.MoveTowardsAngle(transform.eulerAngles.y, yaw, 540 * Time.deltaTime), false);
            if (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, yaw)) < 6) _actor.PerformGadgetServer();
            return true;
        }

        private bool ObjectiveTick(MatchStateNetwork match, bool threatened)
        {
            bool hunterClose = _hunter && Vector3.Distance(_hunter.transform.position, transform.position) < 7f;
            if (match.IsUploading(_actor))
            {
                // Hold still on the phone unless Diddy is right on top of us.
                if (!hunterClose) { _route.Stop(); return true; }
                match.CancelUploadServer(_actor);
                _decisionAt = 0;
                return false;
            }
            if (!hunterClose)
                for (int tip = 0; tip < 2; tip++)
                    if (match.CanUseTipLine(_actor, tip)) { match.BeginUploadServer(_actor, tip); _route.Stop(); return true; }
            for (int i = 0; i < match.Receipts.Count; i++)
                if (match.CanGrabReceipt(_actor, i)) { match.InteractReceiptServer(_actor, i); _decisionAt = 0; break; }
            return false;
        }
    }
}
