#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Motion;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Rules for the animation mechanics (no scene needed).
    public sealed class AnimationMechanicsRulesTests
    {
        [Test]
        public void EmoteWheelUsesBakedClipsAndEveryEntryIsUnique()
        {
            foreach (var rig in new[] { "Hunter", "Survivor" })
            {
                var pack = MotionPack.FromBytes(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Resources/Motion/" + rig + "Pack.bytes").bytes);
                foreach (var e in MechanicsRules.Emotes)
                {
                    var clip = pack.Get(e.clip);
                    Assert.IsNotNull(clip, rig + " lacks " + e.clip);
                    Assert.AreEqual(e.loop, clip.loop, e.clip + " loop flag must match the bake");
                    if (!e.loop) Assert.AreEqual(clip.duration, e.seconds, clip.duration * .3f, e.clip + " should play near its recorded speed");
                }
            }
            Assert.AreEqual(MechanicsRules.Emotes.Length, MechanicsRules.Emotes.Select(e => e.id).Distinct().Count());
            Assert.LessOrEqual(MechanicsRules.Emotes.Length, 9, "The wheel maps slots to keys 1-9");
        }

        [Test]
        public void RequestLimiterRejectsSpamAndRecovers()
        {
            var limiter = new RequestLimiter();
            Assert.IsTrue(limiter.Allow(0, .5f, 3, 6));
            Assert.IsFalse(limiter.Allow(.2, .5f, 3, 6), "inside the minimum interval");
            Assert.IsTrue(limiter.Allow(.6, .5f, 3, 6));
            Assert.IsTrue(limiter.Allow(1.2, .5f, 3, 6));
            Assert.IsFalse(limiter.Allow(1.8, .5f, 3, 6), "burst of three used up in the window");
            Assert.IsTrue(limiter.Allow(6.5, .5f, 3, 6), "a new window opens");
        }

        [Test]
        public void DodgeEnvelopesFollowTheirClipsAndAreBounded()
        {
            var roll = MechanicsRules.Envelope(DodgeDirection.Forward);
            var side = MechanicsRules.Envelope(DodgeDirection.Left);
            Assert.Greater(roll.distance, side.distance * 1.5f, "the dive roll covers more ground than a side step");
            Assert.LessOrEqual(roll.distance, 4f); Assert.LessOrEqual(side.distance, 2.2f);
            foreach (var env in new[] { roll, side })
            {
                float last = 0;
                for (int i = 0; i <= 50; i++)
                {
                    float p = MechanicsRules.DodgeProgress(env, i / 50f);
                    Assert.GreaterOrEqual(p, last - 1e-5f, "travel never goes backwards"); last = p;
                }
                Assert.AreEqual(0, MechanicsRules.DodgeProgress(env, 0), 1e-4f);
                Assert.AreEqual(1, MechanicsRules.DodgeProgress(env, 1), 1e-4f);
            }
            Assert.AreEqual(DodgeDirection.Left, MechanicsRules.DirectionFromInput(new Vector2(-1, .2f)));
            Assert.AreEqual(DodgeDirection.Right, MechanicsRules.DirectionFromInput(new Vector2(.9f, -.3f)));
            Assert.AreEqual(DodgeDirection.Forward, MechanicsRules.DirectionFromInput(new Vector2(.2f, 1)));
            Assert.AreEqual(DodgeDirection.Forward, MechanicsRules.DirectionFromInput(Vector2.zero));
            var tuning = ScriptableObject.CreateInstance<MechanicsTuning>();
            Assert.IsTrue(MechanicsRules.CanRoleDodge(PlayerRole.Survivor, tuning));
            Assert.IsFalse(MechanicsRules.CanRoleDodge(PlayerRole.Hunter, tuning), "hunters do not dodge by default");
            Assert.IsFalse(MechanicsRules.CanRoleDodge(PlayerRole.Spectator, tuning));
            Object.DestroyImmediate(tuning);
        }

        [Test]
        public void KnockdownIsBoundedAndPhasesAreContiguous()
        {
            foreach (var variant in new[] { MechanicsRules.SlipKnockdown, MechanicsRules.StumbleKnockdown, MechanicsRules.LaunchKnockdown })
            {
                float total = MechanicsRules.KnockdownSeconds(variant);
                Assert.Less(total, 4f, "a knockdown is short");
                Assert.AreEqual(MechanicsRules.KnockdownPhase.Falling, MechanicsRules.Knockdown(variant, 0, out _));
                Assert.AreEqual(MechanicsRules.KnockdownPhase.Down, MechanicsRules.Knockdown(variant, MechanicsRules.KnockdownFall(variant) + .01f, out _));
                Assert.AreEqual(MechanicsRules.KnockdownPhase.GettingUp, MechanicsRules.Knockdown(variant, total - .01f, out var t));
                Assert.Greater(t, 0);
                Assert.AreEqual(MechanicsRules.KnockdownPhase.Done, MechanicsRules.Knockdown(variant, total + .01f, out _));
            }
            // A slip on one of Diddy's traps (2026-11-17): the same fall and get-up, twice as long in all, the extra time on the floor.
            byte trap = MechanicsRules.TrapSlipKnockdown;
            Assert.IsTrue(MechanicsRules.IsSlip(trap) && MechanicsRules.IsSlip(MechanicsRules.SlipKnockdown) && !MechanicsRules.IsSlip(MechanicsRules.StumbleKnockdown));
            Assert.AreEqual(2f * MechanicsRules.KnockdownSeconds(MechanicsRules.SlipKnockdown), MechanicsRules.KnockdownSeconds(trap), .001f, "twice a puddle slip");
            Assert.AreEqual(MechanicsRules.KnockdownFall(MechanicsRules.SlipKnockdown), MechanicsRules.KnockdownFall(trap), "the same fall");
            Assert.AreEqual(MechanicsRules.KnockdownPhase.Down, MechanicsRules.Knockdown(trap, MechanicsRules.KnockdownFall(trap) + 3f, out _), "still on the floor 3 s after landing");
            Assert.AreEqual(MechanicsRules.KnockdownPhase.GettingUp, MechanicsRules.Knockdown(trap, MechanicsRules.KnockdownSeconds(trap) - .01f, out _));
            Assert.AreEqual(MechanicsRules.KnockdownPhase.Done, MechanicsRules.Knockdown(trap, MechanicsRules.KnockdownSeconds(trap) + .01f, out _));
            Assert.Greater(MechanicsTuning.Instance.knockdownImmunity, 3f, "immunity prevents chains");
        }

        [Test]
        public void StaminaWaitsThenRegeneratesToTheCap()
        {
            var t = ScriptableObject.CreateInstance<MechanicsTuning>();
            Assert.AreEqual(10f, MechanicsRules.RegenerateStamina(10f, .5f, .1f, t), "no regen right after spending");
            Assert.Greater(MechanicsRules.RegenerateStamina(10f, .5f, 2f, t), 10f);
            Assert.AreEqual(t.staminaMax, MechanicsRules.RegenerateStamina(t.staminaMax - .1f, 1f, 5f, t));
            Object.DestroyImmediate(t);
        }

        [Test]
        public void WheelSlotsGoClockwiseFromTheTop()
        {
            int n = MechanicsRules.Emotes.Length;
            Assert.AreEqual(0, NetworkPlayerCharacter.WheelSlot(Vector2.up, n));
            Assert.AreEqual(Mathf.RoundToInt(n / 4f) % n, NetworkPlayerCharacter.WheelSlot(Vector2.right, n));
            Assert.AreEqual(Mathf.RoundToInt(3 * n / 4f) % n, NetworkPlayerCharacter.WheelSlot(Vector2.left, n));
        }

        [Test]
        public void ReplicatedMechanicsStateRoundTrips()
        {
            var action = new BodyActionState { kind = BodyActionKind.Drink, variant = 1, sequence = 7, started = 12.5, duration = 3.2f };
            var hold = new HoldState { kind = HoldKind.Seat, id = 4, since = 9.25 };
            var prop = new PropState { holder = 99, position = new Vector3(1, 2, 3), yaw = 45, flags = PropState.Placed };
            var stock = new ShelfStock().With(2, 33.5).With(5, 1);
            using (var writer = new FastBufferWriter(256, Unity.Collections.Allocator.Temp))
            {
                writer.WriteNetworkSerializable(action); writer.WriteNetworkSerializable(hold); writer.WriteNetworkSerializable(prop); writer.WriteNetworkSerializable(stock);
                using (var reader = new FastBufferReader(writer, Unity.Collections.Allocator.Temp))
                {
                    reader.ReadNetworkSerializable(out BodyActionState a); reader.ReadNetworkSerializable(out HoldState h);
                    reader.ReadNetworkSerializable(out PropState p); reader.ReadNetworkSerializable(out ShelfStock s);
                    Assert.IsTrue(a.Equals(action)); Assert.IsTrue(h.Equals(hold)); Assert.IsTrue(p.Equals(prop)); Assert.IsTrue(s.Equals(stock));
                    Assert.AreEqual(33.5, s.Get(2)); Assert.AreEqual(0, s.Get(0));
                }
            }
        }
    }

    // The authored layer in the saved DetroitNeighborhood scene.
    public sealed class AnimationMechanicsSceneTests
    {
        [Test]
        public void DetroitNeighborhoodHasTheMechanicsLayer()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().SingleOrDefault(g => g.name == AnimationMechanicsPass.RootName);
            Assert.IsNotNull(root, "Run AnimationMechanicsPass.ApplyAndVerify");
            var seats = root.GetComponentsInChildren<SeatInteractable>(true);
            Assert.GreaterOrEqual(seats.Count(s => !s.npcOnly), 10, "Combover player seats");
            Assert.AreEqual(seats.Length, seats.Select(s => s.seatId).Distinct().Count(), "seat ids are unique");
            foreach (var seat in seats)
            {
                Assert.IsNotNull(seat.seatPoint); Assert.IsNotNull(seat.approachPoint);
                Assert.Greater(seat.PelvisTarget.y - seat.ApproachPoint.y, .4f, seat.name + " pelvis target sits on the cushion");
                Assert.Less(seat.PelvisTarget.y - seat.ApproachPoint.y, .75f);
            }
            var npcs = root.GetComponentsInChildren<AmbientNpc>(true);
            // The mechanics pass's own handful, plus the NPC cast's two groups added under the same parent (NpcCastIntegration).
            int cast = npcs.Count(n => n.GetComponentsInParent<Transform>(true).Any(t => t.name == "Imported character NPC cast (added)" || t.name == "Additional party crowd (added)"));
            Assert.GreaterOrEqual(npcs.Length - cast, 3); Assert.LessOrEqual(npcs.Length - cast, 8, "a small number of ambient characters");
            Assert.LessOrEqual(cast, 12, "the imported cast: six club guests and six party guests");
            foreach (var npc in npcs)
            {
                Assert.IsNotNull(npc.visualPrefab, npc.name);
                Assert.AreEqual(0, npc.GetComponentsInChildren<Collider>(true).Length, npc.name + " never blocks anything");
                if (npc.seat != null) Assert.IsTrue(npc.seat.npcOnly, npc.name + " must not take a player seat");
            }
            Assert.AreEqual(1, root.GetComponentsInChildren<SodaFountainInteractable>(true).Length);
            var cart = root.GetComponentsInChildren<ShoppingCartProp>(true).Single();
            Assert.IsNotNull(cart.GetComponent<NavMeshObstacle>(), "the parked cart carves the navmesh");
            Assert.IsFalse(cart.GetComponent<BoxCollider>().isTrigger, "the cart is solid");
            Assert.IsTrue(cart.InZone(cart.transform.position));
            var cartons = root.GetComponentsInChildren<SupplyCartonProp>(true);
            Assert.AreEqual(3, cartons.Length);
            foreach (var c in cartons) Assert.IsTrue(c.GetComponentsInChildren<Collider>(true).All(x => x.isTrigger), "cartons never block doors or nav");
            Assert.AreEqual(4, root.GetComponentsInChildren<ShelfSearchSpot>(true).Length);
            var director = root.GetComponentInChildren<MechanicsWorldDirector>(true);
            Assert.IsNotNull(director); Assert.AreEqual(3, director.cartons.Length); Assert.AreEqual(4, director.shelves.Length); Assert.AreEqual(1, director.carts.Length);
            Assert.AreEqual(0, root.GetComponentsInChildren<NetworkObject>(true).Length, "no new network identities");
            var props = cartons.Select(c => c.propIndex).Concat(new[] { cart.propIndex }).ToList();
            Assert.AreEqual(props.Count, props.Distinct().Count()); Assert.IsTrue(props.All(i => i >= 0 && i < MatchStateNetwork.MechanicsPropCount));
            Assert.IsTrue(AssetDatabase.LoadAssetAtPath<MechanicsTuning>("Assets/_Project/Resources/MechanicsTuning.asset") != null);
        }
    }

    // Hosted DetroitNeighborhood matches: real controllers, the authored props, the host rules and the motion layer.
    public sealed partial class ControllerMenuPlayTests
    {
        const string MechanicsReport = "Recordings/AnimationMechanics_2026-10-20";

        static IEnumerator UntilKey(System.Func<string> key, string expected, string what, float seconds)
        {
            float start = Time.realtimeSinceStartup;
            while (key() != expected && Time.realtimeSinceStartup < start + seconds) yield return null;
            Assert.AreEqual(expected, key(), what);
        }

        static IEnumerator WaitGameSeconds(float s) { float t = Time.time; yield return new WaitUntil(() => Time.time > t + s); }

        // Everything TickReactionsServer and TryReactServer check before a guest flinches at Diddy.
        static string FearReport(NetworkPlayerCharacter guest, NetworkPlayerCharacter hunter)
        {
            object Field(string name) => typeof(NetworkPlayerCharacter).GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(guest);
            Vector3 d = hunter.transform.position - guest.transform.position; d.y = 0;
            bool sight = GameplayPhysics.HasLineOfSight(guest.transform.position + Vector3.up * 1.5f, hunter.transform.position + Vector3.up * 1.5f, guest.transform, hunter.transform);
            var blocker = Physics.Linecast(guest.transform.position + Vector3.up * 1.5f, hunter.transform.position + Vector3.up * 1.5f, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.collider.name : "none";
            return $"guest {guest.transform.position:F2} Diddy {hunter.transform.position:F2} at {d.magnitude:F2} m (radius {MechanicsTuning.Instance.fearRadius}), " +
                $"facing {Vector3.Dot(guest.transform.forward, d.normalized):F2}, sight {sight} (first hit {blocker}), away {Field("_hunterAwayFor")} s, " +
                $"next fear {Field("_nextFearAt")} now {guest.PresentationTime:F1}, body {guest.BodyAction.Value.kind} busy {guest.BodyActionBusy}, " +
                $"action busy {guest.ActionBusy}, hold {guest.Hold.Value.kind}, hidden {guest.IsHidden.Value}, cloaked {hunter.IsCloaked.Value}";
        }
        static MotionDriver DriverOf(NetworkPlayerCharacter p) => p.GetComponent<SkeletalActionPresentation>().Motion;

        static Vector3 OnFloor(Vector3 p) => Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore) ? hit.point + Vector3.up * .02f : p;

        static IEnumerator Place(NetworkPlayerCharacter p, Vector3 position, float yaw)
        {
            p.TeleportServer(position, yaw); Physics.SyncTransforms();
            int f = Time.frameCount; yield return new WaitUntil(() => Time.frameCount > f + 3);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator MechanicsSeatsSodasStorePropsAndStaffWork()
        {
            var log = new List<string>();
            yield return StartExpandedMatch(7931);
            var hunter = NetworkPlayerCharacter.LocalPlayer; var survivor = BotSurvivor();
            var motion = DriverOf(survivor);
            var world = MechanicsWorldDirector.Instance;
            Assert.IsNotNull(world, "The mechanics world director is in the scene");

            // ---- Seats: reserve, sit, block a second sitter, align the pelvis, sip a soda once, stand up onto a clear exit.
            var seat = Object.FindObjectsByType<SeatInteractable>().Where(s => !s.npcOnly).OrderBy(s => s.seatId).First();
            yield return Place(survivor, seat.ApproachPoint, seat.FacingYaw);
            Assert.IsTrue(seat.CanInteract(survivor)); Assert.AreEqual("[F] Sit down", seat.GetPromptText(survivor));
            Assert.IsTrue(survivor.TrySitServer(seat));
            Assert.AreEqual(HoldKind.Seat, survivor.Hold.Value.kind); Assert.AreEqual(seat.seatId, survivor.Hold.Value.id);
            yield return UntilKey(() => motion.CurrentKey, "seat_enter", "sit-down plays", 5);
            yield return Place(hunter, seat.ApproachPoint + Vector3.right * .05f, 0);
            Assert.IsFalse(hunter.TrySitServer(seat), "two players cannot share a seat");
            Assert.AreEqual("Seat taken", seat.GetPromptText(hunter));
            yield return Place(hunter, seat.ApproachPoint + (seat.ApproachPoint - seat.SeatFeet).normalized * 4f, 0);
            yield return Until(() => !survivor.BodyActionBusy, "sit-down finished", 6);
            yield return UntilKey(() => motion.CurrentKey, "seat_idle", "seated idle", 3);
            yield return GameFrames(5);
            float onSeat = Vector3.Distance(new Vector3(survivor.transform.position.x, 0, survivor.transform.position.z), new Vector3(seat.SeatFeet.x, 0, seat.SeatFeet.z));
            Assert.Less(onSeat, .05f, "the capsule is parked on the seat");
            Assert.Less(motion.SeatAlignment, .2f, "the retargeted seated pelvis needs only a small fit onto the cushion");
            log.Add($"seat {seat.seatId}: parked {onSeat:F3} m from seat, pelvis fit {motion.SeatAlignment:F3} m");

            // Pocket pat when there is no soda; then pour one, sip it seated, and the benefit lands once.
            survivor.SodaCount.Value = 0;
            Assert.IsFalse(survivor.PerformDrinkServer());
            var fountain = Object.FindAnyObjectByType<SodaFountainInteractable>();
            Assert.IsFalse(survivor.TryPourSodaServer(fountain), "cannot pour from across the room while seated");
            survivor.SodaCount.Value = 1;
            survivor.Health.Value = 50;
            Assert.IsTrue(survivor.PerformDrinkServer());
            Assert.AreEqual(1, survivor.BodyAction.Value.variant, "seated sip");
            Assert.IsFalse(survivor.PerformDrinkServer(), "no second drink while drinking");
            yield return UntilKey(() => motion.CurrentKey, "seat_drink", "seated drink plays", 3);
            yield return Until(() => survivor.SodaCount.Value == 0, "soda consumed", 5);
            Assert.AreEqual(50 + Mathf.RoundToInt(MechanicsTuning.Instance.sodaHeal), survivor.Health.Value);
            yield return Until(() => !survivor.IsBodyAction(BodyActionKind.Drink), "drink finished", 5);
            Assert.AreEqual(60, survivor.Health.Value, "the benefit landed exactly once");

            // Interrupted sip: damage before the consume point keeps the soda and stands the guest up at once.
            survivor.SodaCount.Value = 1;
            Assert.IsTrue(survivor.PerformDrinkServer());
            yield return WaitGameSeconds(.3f);
            survivor.ApplyDamageServer(5, hunter.OwnerClientId);
            yield return GameFrames(3);
            Assert.AreEqual(1, survivor.SodaCount.Value, "an interrupted sip keeps the soda");
            Assert.AreEqual(HoldKind.None, survivor.Hold.Value.kind, "a hit stands the sitter up");
            Assert.IsNull(SeatInteractable.ReservedBy(seat.seatId), "the seat is free again");
            Assert.IsTrue(GameplayPhysics.CanOccupy(survivor.transform.position, 1.8f, .38f, survivor.transform), "stood up onto clear floor");

            // Blocked exits: the guest cannot stand into furniture and stays seated until there is room.
            yield return Place(survivor, seat.ApproachPoint, seat.FacingYaw);
            Assert.IsTrue(survivor.TrySitServer(seat));
            yield return Until(() => !survivor.BodyActionBusy, "sat again", 6);
            var blockers = new List<GameObject>();
            foreach (var p in new[] { seat.ApproachPoint }.Concat(seat.exitPoints.Select(e => e.position)))
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cube); b.transform.position = p + Vector3.up * .9f; b.transform.localScale = new Vector3(.5f, 1.6f, .5f); blockers.Add(b);
            }
            Physics.SyncTransforms();
            Assert.IsFalse(survivor.TryStandServer(), "no exit while every exit is blocked");
            Assert.AreEqual(HoldKind.Seat, survivor.Hold.Value.kind);
            foreach (var b in blockers) Object.Destroy(b);
            yield return GameFrames(2); Physics.SyncTransforms();
            Assert.IsTrue(survivor.TryStandServer());
            yield return UntilKey(() => motion.CurrentKey, "seat_exit", "stand-up plays", 3);
            yield return Until(() => survivor.Hold.Value.kind == HoldKind.None, "stood up", 6);
            Assert.IsTrue(GameplayPhysics.CanOccupy(survivor.transform.position, 1.8f, .38f, survivor.transform));

            // Fountain: pour one soda, the per-guest cooldown refuses a second, the hunter cannot pour.
            survivor.SodaCount.Value = 0;
            yield return Place(survivor, OnFloor(fountain.transform.position + fountain.transform.forward * 1.05f), 0);
            Assert.IsTrue(fountain.CanInteract(survivor), "close enough to pour from " + survivor.transform.position);
            Assert.IsTrue(survivor.TryPourSodaServer(fountain));
            Assert.AreEqual(1, survivor.SodaCount.Value);
            survivor.SodaCount.Value = 0;
            Assert.IsFalse(survivor.TryPourSodaServer(fountain), "refill cooldown");
            Assert.IsFalse(fountain.CanInteract(hunter));
            // Standing sip with the cup in the drinking hand.
            survivor.SodaCount.Value = 1; survivor.Health.Value = 70;
            yield return Until(() => !survivor.InteractionBusy, "pour animation finished", 3);
            Assert.IsTrue(survivor.PerformDrinkServer());
            Assert.AreEqual(0, survivor.BodyAction.Value.variant, "standing sip");
            yield return UntilKey(() => motion.MechanicsLayerKey, "interact_heal", "standing sip uses the drinking motion", 3);
            var cup = survivor.transform.Find("Combover soda cup");
            Assert.IsTrue(cup != null && cup.gameObject.activeInHierarchy, "a cup is in the hand while drinking");
            yield return Until(() => survivor.SodaCount.Value == 0 && survivor.Health.Value == 80, "standing soda consumed once", 5);
            // A drink is never cut short by another request: the shelf waits for the sip to end.
            yield return Until(() => !survivor.BodyActionBusy, "standing sip finished", 3);
            yield return GameFrames(2);
            Assert.IsFalse(cup.gameObject.activeInHierarchy, "the cup is put away after the sip");

            // ---- Shelves: one reserved search grants one medkit; a picked-clean shelf refuses; a carton restocks it.
            var shelf = world.shelves.First(s => s.reward == PickupItemType.Medkit);
            survivor.MedkitCount.Value = 0;
            yield return Place(survivor, shelf.StandPoint, shelf.FacingYaw);
            Assert.IsTrue(world.ShelfReady(shelf.spotIndex));
            shelf.InteractServer(survivor);
            Assert.IsTrue(survivor.IsBodyAction(BodyActionKind.Search));
            yield return UntilKey(() => motion.CurrentKey, "store_search_high", "high shelf search plays", 3);
            Assert.AreEqual(0, survivor.MedkitCount.Value, "nothing is granted before the search completes");
            yield return Until(() => survivor.MedkitCount.Value == 1, "search granted a medkit", 6);
            yield return GameFrames(5);
            Assert.AreEqual(1, survivor.MedkitCount.Value, "exactly one grant");
            Assert.IsFalse(world.ShelfReady(shelf.spotIndex), "picked clean");
            shelf.InteractServer(survivor);
            Assert.IsFalse(survivor.IsBodyAction(BodyActionKind.Search), "a picked-clean shelf refuses another search");
            // Interrupted search on another shelf: moving cancels it and nothing is granted.
            var other = world.shelves.First(s => s.reward == PickupItemType.CookingOil);
            int grease = survivor.GreaseCharges.Value;
            yield return Place(survivor, other.StandPoint, other.FacingYaw);
            other.InteractServer(survivor);
            Assert.IsTrue(survivor.IsBodyAction(BodyActionKind.Search));
            survivor.SetBotInputServer(new Vector2(0, -1), other.FacingYaw, false);
            yield return GameFrames(6);
            survivor.SetBotInputServer(Vector2.zero, other.FacingYaw, false);
            Assert.IsFalse(survivor.IsBodyAction(BodyActionKind.Search), "moving away cancels the search");
            yield return WaitGameSeconds(MechanicsTuning.Instance.shelfSearchSeconds);
            Assert.AreEqual(grease, survivor.GreaseCharges.Value, "a cancelled search grants nothing");
            Assert.IsTrue(world.ShelfReady(other.spotIndex), "a cancelled search does not spend the shelf");

            // Carton: one holder at a time; carried to the empty shelf it restocks it and is used up.
            var carton = world.cartons.First();
            yield return Place(survivor, carton.transform.position - carton.transform.forward * .9f, carton.transform.eulerAngles.y);
            Assert.IsTrue(survivor.TryPickUpCartonServer(carton));
            Assert.AreEqual(HoldKind.Carton, survivor.Hold.Value.kind);
            Assert.IsFalse(world.PropAvailable(carton.propIndex));
            yield return Place(hunter, carton.transform.position + Vector3.right, 0);
            Assert.IsFalse(carton.CanInteract(hunter), "hunters do not carry supply cartons");
            yield return UntilKey(() => motion.MechanicsLayerKey, "store_carry", "carry pose plays over locomotion", 3);
            Assert.IsFalse(survivor.PerformEmoteServer(EmoteId.Cheer), "hands full");
            Assert.IsFalse(survivor.PerformDodgeServer(DodgeDirection.Forward), "no dodging while carrying");
            yield return Place(survivor, shelf.StandPoint, shelf.FacingYaw);
            survivor.PerformInteractServer();
            Assert.IsTrue(world.ShelfReady(shelf.spotIndex), "the carton restocked the shelf");
            Assert.AreEqual(HoldKind.None, survivor.Hold.Value.kind);
            Assert.AreNotEqual(0, world.Prop(carton.propIndex).flags & PropState.Consumed, "the carton was used up");
            // Put-down on open floor.
            var second = world.cartons[1];
            yield return Place(survivor, second.transform.position - second.transform.forward * .9f, second.transform.eulerAngles.y);
            Assert.IsTrue(survivor.TryPickUpCartonServer(second));
            var stockroom = GameObject.Find(ExpansionStore.RootName).transform;
            yield return Place(survivor, OnFloor(second.HomePosition - stockroom.forward * .9f), stockroom.eulerAngles.y);
            survivor.PerformInteractServer();
            Assert.AreEqual(HoldKind.None, survivor.Hold.Value.kind, "put down");
            var placed = world.Prop(second.propIndex);
            Assert.AreEqual(PropState.Placed, placed.flags); Assert.AreEqual(0, placed.holder);
            log.Add($"carton put down at {placed.position:F2}");

            // ---- Cart: one pusher; the host sweeps the box so it never overlaps walls or players and stays in the store.
            var cart = world.carts.Single();
            float cartYaw = cart.transform.eulerAngles.y;
            yield return Place(survivor, cart.StandPoint(cart.transform.position, cartYaw), cartYaw);
            Assert.IsTrue(survivor.TryGrabCartServer(cart));
            yield return Place(hunter, cart.StandPoint(cart.transform.position, cartYaw) - cart.transform.forward * .9f, cartYaw);
            Assert.IsFalse(hunter.TryGrabCartServer(cart), "one pusher at a time");
            yield return Place(hunter, seat.ApproachPoint, 0);
            yield return Until(() => !survivor.IsBodyAction(BodyActionKind.PushEnter), "took hold of the cart", 3);
            Assert.IsTrue(cart, "the cart is still there once taken hold of");
            Vector3 start = cart.transform.position; float worst = 0; int overlaps = 0; bool pushPose = false;
            // Two and a half seconds of game time: straight ahead, then steering 70 degrees to the right.
            float pushStart = Time.time; int pushFrame = Time.frameCount;
            while (Time.time < pushStart + 2.5f)
            {
                survivor.SetBotInputServer(new Vector2(0, 1), cartYaw + (Time.time > pushStart + 1.25f ? 70 : 0), false);
                yield return new WaitUntil(() => Time.frameCount > pushFrame); pushFrame = Time.frameCount;
                if (!cart.PoseClear(cart.transform.position, cart.transform.eulerAngles.y, survivor.transform)) overlaps++;
                worst = Mathf.Max(worst, Vector3.Distance(start, cart.transform.position));
                pushPose |= motion.MechanicsLayerKey == "store_push_loop";
                Assert.IsTrue(cart.InZone(cart.transform.position), "the cart stays inside the store");
            }
            survivor.SetBotInputServer(Vector2.zero, cartYaw, false);
            Assert.Greater(worst, .8f, "the cart was pushed");
            Assert.AreEqual(0, overlaps, "the cart never overlaps walls, shelves or players");
            Assert.IsTrue(pushPose, "the push pose plays over the legs while pushing");
            survivor.PerformInteractServer();
            yield return Until(() => survivor.Hold.Value.kind == HoldKind.None, "let go of the cart", 3);
            var rest = world.Prop(cart.propIndex);
            Assert.AreEqual(0, rest.holder); Assert.AreEqual(PropState.Placed, rest.flags);
            Assert.Less(Vector3.Distance(rest.position, cart.transform.position), .01f, "left where it stopped");
            log.Add($"cart pushed {worst:F2} m, rests at {rest.position:F2}");
            // Death while pushing frees the cart for everyone.
            Assert.IsTrue(survivor.TryGrabCartServer(cart));
            yield return Until(() => !survivor.IsBodyAction(BodyActionKind.PushEnter), "took hold again", 3);
            survivor.Health.Value = 10; survivor.ApplyDamageServer(50, hunter.OwnerClientId);
            yield return GameFrames(3);
            Assert.IsTrue(world.PropAvailable(cart.propIndex), "a pusher's death releases the cart");

            // ---- Ambient staff: present, unarmed, deterministic, and in on the plan: they cheer Diddy on, never cower.
            var npcs = Object.FindObjectsByType<AmbientNpc>();
            Assert.GreaterOrEqual(npcs.Length, 3);
            foreach (var npc in npcs)
            {
                Assert.AreEqual(npc.ActivityAt(123.4), npc.ActivityAt(123.4));
                Assert.AreEqual(0, npc.GetComponentsInChildren<Collider>(true).Length);
                Assert.IsNull(npc.GetComponent<NetworkPlayerCharacter>());
            }
            var cashier = npcs.Where(n => n.seat == null).OrderBy(n => n.name).First(n => n.name.StartsWith("Combover"));
            yield return Until(() => cashier.CurrentKey != null, "ambient character animates", 5);
            // Stand the hunter on clear floor within the fear radius, in the cashier's view (not inside the counter).
            Vector3 eye = cashier.transform.position + Vector3.up * 1.5f, near = Vector3.zero; bool clear = false;
            foreach (float d in new[] { 2.5f, 2f, 3.5f, 1.6f, 4.5f })
            {
                for (int k = 0; k < 12 && !clear; k++)
                {
                    Vector3 p = OnFloor(cashier.transform.position + Quaternion.Euler(0, k * 30, 0) * cashier.transform.forward * d);
                    clear = GameplayPhysics.CanOccupy(p, 1.8f, .38f, hunter.transform) && GameplayPhysics.HasLineOfSight(eye, p + Vector3.up * 1.5f, cashier.transform, hunter.transform);
                    if (clear) near = p;
                }
                if (clear) break;
            }
            Assert.IsTrue(clear, "a clear spot in view of the cashier");
            yield return Place(hunter, near, Quaternion.LookRotation(cashier.transform.position - near).eulerAngles.y);
            yield return Until(() => cashier.Hyped, "staff cheer when Diddy walks up", 5);
            Assert.AreEqual("emote_cheer", cashier.ReactionKey, "a cheer, not a cower");
            Assert.AreEqual(MatchStateNetwork.Instance.Players.Count, Object.FindObjectsByType<NetworkPlayerCharacter>().Count(p => !p.IsRecoveryProxy.Value),
                "ambient characters are never registered as players");
            Directory.CreateDirectory(MechanicsReport);
            File.WriteAllLines(MechanicsReport + "/play_seats_store_staff.txt", log);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator MechanicsEmotesDodgesOilAndCelebrationsWork()
        {
            var log = new List<string>();
            yield return StartExpandedMatch(7932);
            var hunter = NetworkPlayerCharacter.LocalPlayer; var survivor = BotSurvivor();
            var motion = DriverOf(survivor); var hunterMotion = DriverOf(hunter);
            var original = MechanicsTuning.Instance;
            try
            {
                // Open floor in the Wal-Debt sales area.
                var store = GameObject.Find(ExpansionStore.RootName).transform;
                Vector3 open = OnFloor(store.TransformPoint(new Vector3(-9f, .05f, 7.2f)));
                yield return Place(survivor, open, store.eulerAngles.y);
                // Out of the guest's fear radius until the fear step, even after the 2.2 m side evade towards him: a flinch
                // any earlier starts its cooldown and the fear step can't fire.
                yield return Place(hunter, OnFloor(open + store.right * 11f), store.eulerAngles.y);

                // ---- Emotes: replicate, spam-limited, loop until moving, never grant movement.
                Assert.IsTrue(survivor.PerformEmoteServer(EmoteId.Chicken));
                yield return UntilKey(() => motion.CurrentKey, "emote_chicken", "chicken dance plays", 3);
                Vector3 before = survivor.transform.position;
                yield return WaitGameSeconds(.5f);
                Assert.Less(Vector3.Distance(before, survivor.transform.position), .05f, "emotes never move the capsule");
                int accepted = 0;
                for (int i = 0; i < 12; i++) if (survivor.PerformEmoteServer(EmoteId.Cheer)) accepted++;
                Assert.LessOrEqual(accepted, 1, "request spam is limited");
                survivor.SetBotInputServer(new Vector2(0, 1), store.eulerAngles.y, false);
                yield return GameFrames(4);
                survivor.SetBotInputServer(Vector2.zero, store.eulerAngles.y, false);
                Assert.IsFalse(survivor.IsBodyAction(BodyActionKind.Emote), "moving ends the emote");
                yield return WaitGameSeconds(.8f);
                yield return Place(survivor, open, store.eulerAngles.y);
                Assert.IsTrue(survivor.PerformEmoteServer(EmoteId.Clap));
                yield return UntilKey(() => motion.CurrentKey, "emote_clap", "applause plays", 3);
                survivor.ApplyDamageServer(1, hunter.OwnerClientId);
                yield return GameFrames(3);
                Assert.IsFalse(survivor.IsBodyAction(BodyActionKind.Emote), "damage ends the emote");
                // A late joiner derives the same phase from the replicated state alone.
                yield return WaitGameSeconds(.8f);
                Assert.IsTrue(survivor.PerformEmoteServer(EmoteId.SillyDance));
                yield return WaitGameSeconds(.5f);
                var lateJoiner = MotionDriver.Create(survivor);
                lateJoiner.Apply(.016f);
                Assert.AreEqual("emote_silly_dance", lateJoiner.CurrentKey, "a fresh observer picks the running emote");
                survivor.InterruptMechanicsServer(MechanicsInterrupt.Combat);
                Assert.IsTrue(hunter.PerformEmoteServer(EmoteId.Taunt), "both roles can emote");
                yield return UntilKey(() => hunterMotion.CurrentKey, "emote_taunt", "hunter taunt on the hunter rig", 3);
                yield return Until(() => !hunter.BodyActionBusy, "taunt finished", 4);

                // ---- Dodge: host-controlled, fitted to the clip, stamina-limited, collision-limited. Only the axe's sweep passes
                // through it (EvadeAndAxePlayTests).
                yield return WaitGameSeconds(1f);
                yield return Place(survivor, open, store.eulerAngles.y);
                float stamina = survivor.StaminaPercent.Value;
                before = survivor.transform.position;
                Assert.IsTrue(survivor.PerformDodgeServer(DodgeDirection.Right));
                Assert.IsFalse(survivor.PerformDodgeServer(DodgeDirection.Left), "cooldown");
                yield return UntilKey(() => motion.CurrentKey, "dodge_right", "side evade plays", 2);
                yield return Until(() => !survivor.IsDodging, "evade finished", 3);
                float side = Vector3.Distance(before, survivor.transform.position);
                Assert.AreEqual(MechanicsRules.Envelope(DodgeDirection.Right).distance, side, .35f, "side evade covers its fitted distance");
                Assert.Less(survivor.StaminaPercent.Value, stamina, "the dodge spent stamina");
                Assert.Less(Vector3.Dot(survivor.transform.position - before, Quaternion.Euler(0, store.eulerAngles.y, 0) * Vector3.right), side + .01f);
                yield return WaitGameSeconds(MechanicsTuning.Instance.dodgeCooldown + .2f);
                yield return Place(survivor, open, store.eulerAngles.y);
                before = survivor.transform.position;
                Assert.IsTrue(survivor.PerformDodgeServer(DodgeDirection.Forward));
                yield return UntilKey(() => motion.CurrentKey, "dodge_forward", "dive roll plays", 2);
                int hp = survivor.Health.Value;
                survivor.ApplyDamageServer(5, hunter.OwnerClientId);
                Assert.AreEqual(hp - 5, survivor.Health.Value, "other damage still lands mid-roll");
                Assert.IsTrue(survivor.IsDodging, "a hit does not cancel the roll");
                yield return Until(() => !survivor.IsDodging, "roll finished", 3);
                float roll = Vector3.Distance(before, survivor.transform.position);
                log.Add($"side evade {side:F2} m, dive roll {roll:F2} m (allowed {survivor.DodgeAllowedDistance:F2} m)");
                Assert.Greater(roll, 2f, "the roll covers ground");
                Assert.IsFalse(hunter.PerformDodgeServer(DodgeDirection.Forward), "hunters cannot dodge by default");
                // Into a wall: displacement stops at the wall, never through it.
                yield return WaitGameSeconds(MechanicsTuning.Instance.dodgeCooldown + .5f);
                yield return Place(survivor, open, store.eulerAngles.y);
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = survivor.transform.position + survivor.transform.forward * 1.3f + Vector3.up; wall.transform.rotation = survivor.transform.rotation; wall.transform.localScale = new Vector3(4, 3, .3f);
                Physics.SyncTransforms();
                before = survivor.transform.position;
                Assert.IsTrue(survivor.PerformDodgeServer(DodgeDirection.Forward));
                yield return Until(() => !survivor.IsDodging, "blocked roll finished", 3);
                float blocked = Vector3.Dot(survivor.transform.position - before, survivor.transform.forward);
                Assert.Less(blocked, 1.3f - .14f, "stopped at the wall");
                Assert.IsTrue(GameplayPhysics.CanOccupy(survivor.transform.position, 1.8f, .38f, survivor.transform), "never inside the wall");
                Object.Destroy(wall);
                log.Add($"roll into a wall at 1.3 m travelled {blocked:F2} m");
                // Exhaustion with tuning that removes regeneration and cooldown.
                var tired = Object.Instantiate(original); tired.staminaRegenPerSecond = 0; tired.dodgeCooldown = 0; MechanicsTuning.Instance = tired;
                yield return GameFrames(2);
                int rolls = 0;
                for (int i = 0; i < 5; i++)
                {
                    if (survivor.PerformDodgeServer(DodgeDirection.Left)) rolls++;
                    yield return Until(() => !survivor.IsDodging, "evade", 3);
                }
                Assert.Less(rolls, 5, "stamina runs out");
                MechanicsTuning.Instance = original; Object.Destroy(tired);

                // ---- Vaults and dodges never overlap: neither starts while the other runs; an ordinary vault still works.
                yield return WaitGameSeconds(3f);
                bool vaulted = false;
                foreach (var vault in Object.FindObjectsByType<ProjectHollywood.Interaction.VaultObstacle>())
                {
                    foreach (var face in new[] { vault.transform.forward, -vault.transform.forward, vault.transform.right, -vault.transform.right })
                    {
                        Vector3 stand = OnFloor(vault.transform.position + face * 1.6f);
                        if (!GameplayPhysics.CanOccupy(stand, 1.8f, .38f, survivor.transform)) continue;
                        yield return Place(survivor, stand, Quaternion.LookRotation(-face).eulerAngles.y);
                        yield return WaitGameSeconds(MechanicsTuning.Instance.dodgeCooldown + .3f);
                        Assert.IsTrue(survivor.PerformDodgeServer(DodgeDirection.Left));
                        vault.InteractServer(survivor);
                        Assert.IsFalse(survivor.IsVaulting, "no vault from inside a dodge");
                        yield return Until(() => !survivor.IsDodging, "evade finished", 3);
                        yield return Place(survivor, stand, Quaternion.LookRotation(-face).eulerAngles.y);
                        vault.InteractServer(survivor);
                        if (!survivor.IsVaulting) continue;
                        Assert.IsFalse(survivor.PerformDodgeServer(DodgeDirection.Forward), "no dodge from inside a vault");
                        Assert.IsFalse(survivor.PerformEmoteServer(EmoteId.Cheer), "no emote from inside a vault");
                        yield return UntilKey(() => motion.CurrentKey, "vault", "the vault still plays", 2);
                        yield return Until(() => !survivor.IsVaulting, "vault finished", 3);
                        vaulted = true; break;
                    }
                    if (vaulted) break;
                }
                Assert.IsTrue(vaulted, "an ordinary vault still works next to the new mechanics");
                yield return WaitGameSeconds(1f);

                // ---- Oil: a fresh coat staggers; moving through a slick slips; immunity prevents chains; a hit skips to the get-up.
                yield return Place(survivor, open, store.eulerAngles.y);
                survivor.IsOilSlowed.Value = false; survivor.OilSlowRemaining.Value = 0; survivor.GreaseCharges.Value = 0;
                yield return GameFrames(2);
                survivor.ApplyOilSlowServer(10);
                yield return GameFrames(2);
                Assert.IsTrue(survivor.IsBodyAction(BodyActionKind.OilStumble), "a fresh coat of oil staggers");
                yield return UntilKey(() => motion.CurrentKey, "oil_stumble_back", "stagger plays", 2);
                survivor.SetBotInputServer(new Vector2(0, 1), store.eulerAngles.y, false);
                for (int i = 0; i < 60 && !survivor.IsKnockedDown; i++) { survivor.AccumulateSlickServer(.02f); yield return null; }
                Assert.IsTrue(survivor.IsKnockedDown, "moving through a slick slips the guest over");
                before = survivor.transform.position;
                // The fall is a physics ragdoll (BodyRagdoll): the baked layers, and so the slip clip, stay off the rig
                // until the get-up. With PH_NO_RAGDOLL=1 the clip plays instead.
                var ragdoll = survivor.GetComponent<SkeletalActionPresentation>().Ragdoll;
                if (System.Environment.GetEnvironmentVariable("PH_NO_RAGDOLL") == "1") yield return UntilKey(() => motion.CurrentKey, "oil_slip", "slip plays", 2);
                else yield return Until(() => ragdoll.Active && ragdoll.Current == BodyRagdoll.Kind.Slip, "the slip flops as a ragdoll", 2);
                yield return WaitGameSeconds(.6f);
                Assert.Less(Vector3.Distance(new Vector3(before.x, 0, before.z), new Vector3(survivor.transform.position.x, 0, survivor.transform.position.z)), .05f, "no control while down");
                var late = MotionDriver.Create(survivor); late.Apply(.016f);
                Assert.IsTrue(late.CurrentKey == "oil_slip" || late.CurrentKey == "oil_get_up", "a late joiner sees the knockdown phase, got " + late.CurrentKey);
                survivor.ApplyDamageServer(5, hunter.OwnerClientId);
                yield return GameFrames(2);
                byte variant = survivor.BodyAction.Value.variant;
                Assert.GreaterOrEqual(survivor.BodyActionElapsed, MechanicsRules.KnockdownFall(variant) + MechanicsRules.KnockdownDown(variant) - .05f, "a hit skips straight to getting up");
                yield return UntilKey(() => motion.CurrentKey, "oil_get_up", "get-up plays", 2);
                yield return Until(() => !survivor.IsKnockedDown, "got up", 4);
                survivor.SetBotInputServer(Vector2.zero, store.eulerAngles.y, false);
                Assert.IsFalse(survivor.TryKnockdownServer(MechanicsRules.SlipKnockdown), "immunity after getting up");
                survivor.NoteDirectSplashServer();
                Assert.IsFalse(survivor.IsKnockedDown, "no chain from a second splash during immunity");

                // ---- Fear: the hunter stepping in close makes the guest flinch (cooldown-limited).
                yield return Place(hunter, survivor.transform.position + survivor.transform.forward * 4f, survivor.transform.eulerAngles.y + 180);
                bool Flinched() => survivor.IsBodyAction(BodyActionKind.Reaction) && survivor.BodyAction.Value.variant == (byte)ReactionKind.Fear;
                float fearFrom = Time.realtimeSinceStartup;
                while (!Flinched() && Time.realtimeSinceStartup < fearFrom + 3) yield return null;
                Assert.IsTrue(Flinched(), "fear reaction: " + FearReport(survivor, hunter));
                yield return UntilKey(() => motion.CurrentKey, "react_fear", "fear plays", 2);

                // ---- Round end: the living winner celebrates and the loser is disappointed.
                yield return Until(() => !survivor.BodyActionBusy && !hunter.BodyActionBusy, "quiet before the results", 4);
                MatchStateNetwork.Instance.EndMatchWithResultsServer(MatchWinReason.SurvivorsOutlastedTimer);
                yield return GameFrames(3);
                Assert.AreEqual(BodyActionKind.Emote, survivor.BodyAction.Value.kind); Assert.AreEqual((byte)EmoteId.Victory, survivor.BodyAction.Value.variant);
                Assert.AreEqual(BodyActionKind.Emote, hunter.BodyAction.Value.kind); Assert.AreEqual((byte)EmoteId.Disappointed, hunter.BodyAction.Value.variant);
                yield return UntilKey(() => motion.CurrentKey, "emote_victory", "victory pose", 3);
                Directory.CreateDirectory(MechanicsReport);
                File.WriteAllLines(MechanicsReport + "/play_emotes_dodge_oil.txt", log);
            }
            finally { MechanicsTuning.Instance = original; }
        }
    }
}
#endif
