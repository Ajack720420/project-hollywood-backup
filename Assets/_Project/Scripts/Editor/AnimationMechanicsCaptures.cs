#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in review captures of every mechanic on the real rigs in the real level (hosted match, both roles), each frame
    // taken at a known moment of the replicated action. Output: Recordings/AnimationMechanics_2026-10-20/gameplay/*.png
    public sealed partial class ControllerMenuPlayTests
    {
        static IEnumerator Shot(string name, Vector3 focus, Vector3 from, float fov = 48)
        {
            string dir = MechanicsReport + "/gameplay"; Directory.CreateDirectory(dir);
            from = ClearViewpoint(focus, from);
            var go = new GameObject("Mechanics review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = .05f; cam.farClipPlane = 120;
            go.transform.position = from; go.transform.LookAt(focus);
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
            // Night scene: a soft key and fill on the subject only for the review shot.
            var key = new GameObject("Review key").AddComponent<Light>(); key.type = LightType.Point; key.range = 9; key.intensity = 7; key.color = new Color(1, .93f, .85f);
            key.transform.position = from + Vector3.up * 1.2f + (focus - from).normalized * .8f;
            var fill = new GameObject("Review fill").AddComponent<Light>(); fill.type = LightType.Point; fill.range = 7; fill.intensity = 3; fill.color = new Color(.7f, .8f, 1f);
            fill.transform.position = focus + (focus - from).normalized * 1.6f + Vector3.up * 2f;
            yield return null;
            var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render(); cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = prev; cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release(); Object.Destroy(rt); Object.Destroy(go); Object.Destroy(key.gameObject); Object.Destroy(fill.gameObject);
        }

        // Shelving and walls are everywhere in the store: keep the preferred angle if the camera is in open air with a clear
        // line to the subject, otherwise swing round the subject (same height and distance, then closer) until it is.
        static Vector3 ClearViewpoint(Vector3 focus, Vector3 preferred)
        {
            bool Clear(Vector3 eye)
            {
                if (Physics.CheckSphere(eye, .25f, ~0, QueryTriggerInteraction.Ignore)) return false;
                Vector3 d = focus - eye; float reach = d.magnitude - .7f;
                return reach <= 0 || !Physics.SphereCast(eye, .08f, d.normalized, out _, reach, ~0, QueryTriggerInteraction.Ignore);
            }
            if (Clear(preferred)) return preferred;
            Vector3 offset = preferred - focus; float height = offset.y; offset.y = 0;
            foreach (float scale in new[] { 1f, .8f, .62f })
                for (int step = 1; step < 12; step++)
                    foreach (int sign in new[] { 1, -1 })
                    {
                        Vector3 eye = focus + Quaternion.Euler(0, sign * step * 30f, 0) * offset * scale + Vector3.up * height;
                        if (Clear(eye)) return eye;
                    }
            return preferred;
        }

        static Vector3 Around(NetworkPlayerCharacter p, float right, float up, float forward) => p.transform.position + p.transform.rotation * new Vector3(right, up, forward);
        static IEnumerator AtElapsed(NetworkPlayerCharacter p, float seconds) { yield return new WaitUntil(() => p.BodyActionElapsed >= seconds || !p.BodyActionBusy); }

        [UnityTest, Explicit, Timeout(1500000)]
        public IEnumerator MechanicsGameplayCaptures()
        {
            yield return StartExpandedMatch(7933);
            var hunter = NetworkPlayerCharacter.LocalPlayer; var survivor = BotSurvivor();
            var world = MechanicsWorldDirector.Instance;
            var store = GameObject.Find(ExpansionStore.RootName).transform;
            Vector3 open = OnFloor(store.TransformPoint(new Vector3(-9f, .05f, 7.2f)));
            yield return Place(hunter, open + store.right * 12, store.eulerAngles.y);

            // Seats (with the ambient customers at the next table) and sodas.
            var seat = Object.FindObjectsByType<SeatInteractable>().Where(s => !s.npcOnly).OrderBy(s => (s.transform.position - Object.FindObjectsByType<SeatInteractable>().First(n => n.npcOnly).transform.position).sqrMagnitude).First();
            yield return Place(survivor, seat.ApproachPoint, seat.FacingYaw);
            Assert.IsTrue(survivor.TrySitServer(seat));
            yield return AtElapsed(survivor, .9f); yield return Shot("seat_enter_mid", seat.PelvisTarget, Around(survivor, 1.6f, 1.3f, 2.2f));
            yield return new WaitUntil(() => !survivor.BodyActionBusy); yield return GameFrames(20);
            yield return Shot("seat_idle_with_customers", seat.PelvisTarget, seat.PelvisTarget + Quaternion.Euler(0, seat.FacingYaw, 0) * new Vector3(2.6f, 1.2f, 2.8f), 58);
            survivor.SodaCount.Value = 1; Assert.IsTrue(survivor.PerformDrinkServer());
            yield return AtElapsed(survivor, 1.5f); yield return Shot("seat_drink_sip", seat.PelvisTarget + Vector3.up * .4f, Around(survivor, .9f, 1.2f, 1.5f));
            yield return new WaitUntil(() => !survivor.BodyActionBusy);
            Assert.IsTrue(survivor.TryStandServer()); yield return AtElapsed(survivor, .9f);
            yield return Shot("seat_exit_mid", seat.PelvisTarget, Around(survivor, 1.6f, 1.3f, 2.2f));
            yield return new WaitUntil(() => survivor.Hold.Value.kind == HoldKind.None); yield return GameSeconds(.3f);
            survivor.SodaCount.Value = 1; Assert.IsTrue(survivor.PerformDrinkServer());
            yield return AtElapsed(survivor, .95f); yield return Shot("soda_standing_cup", Around(survivor, 0, 1.4f, 0), Around(survivor, .6f, 1.5f, 1.6f));

            // Emotes on both rigs.
            yield return Place(survivor, open, store.eulerAngles.y); yield return GameSeconds(1f);
            foreach (var (emote, at) in new[] { (EmoteId.Chicken, 1.2f), (EmoteId.Clap, .7f), (EmoteId.Victory, 1.8f), (EmoteId.Point, .5f) })
            {
                yield return new WaitUntil(() => !survivor.BodyActionBusy || survivor.IsBodyAction(BodyActionKind.Emote));
                yield return GameSeconds(.7f);
                Assert.IsTrue(survivor.PerformEmoteServer(emote), emote.ToString());
                yield return AtElapsed(survivor, at); yield return Shot("emote_survivor_" + emote.ToString().ToLowerInvariant(), Around(survivor, 0, 1.1f, 0), Around(survivor, 0, 1.4f, 3.2f));
                survivor.InterruptMechanicsServer(MechanicsInterrupt.Combat);
            }
            // Fear: the hunter steps into view after being away (before he comes over for his own emotes).
            yield return new WaitUntil(() => !survivor.BodyActionBusy);
            yield return Place(hunter, Around(survivor, 0, 0, 4.5f), survivor.transform.eulerAngles.y + 180);
            float fearBy = Time.time + 4;
            yield return new WaitUntil(() => survivor.IsBodyAction(BodyActionKind.Reaction) || Time.time > fearBy);
            yield return AtElapsed(survivor, .9f); yield return Shot("react_fear", Around(survivor, 0, 1f, 0), Around(survivor, 2.2f, 1.4f, 2.4f));
            yield return new WaitUntil(() => !survivor.BodyActionBusy);
            yield return Place(hunter, open + store.forward * 4f, store.eulerAngles.y + 180); yield return GameSeconds(.8f);
            foreach (var (emote, at) in new[] { (EmoteId.Taunt, .5f), (EmoteId.SillyDance, 1.4f) })
            {
                yield return GameSeconds(.7f);
                Assert.IsTrue(hunter.PerformEmoteServer(emote), "hunter " + emote);
                yield return AtElapsed(hunter, at); yield return Shot("emote_hunter_" + emote.ToString().ToLowerInvariant(), Around(hunter, 0, 1.1f, 0), Around(hunter, 0, 1.4f, 3.4f));
                hunter.InterruptMechanicsServer(MechanicsInterrupt.Combat);
            }
            yield return Place(hunter, open + store.right * 12, store.eulerAngles.y);

            // Dodges and oil.
            yield return new WaitUntil(() => !survivor.BodyActionBusy); yield return GameSeconds(1.5f);
            yield return Place(survivor, open, store.eulerAngles.y);
            Assert.IsTrue(survivor.PerformDodgeServer(DodgeDirection.Forward));
            foreach (float t in new[] { .3f, .55f, .85f, 1.15f })
            { yield return AtElapsed(survivor, t); yield return Shot($"dodge_roll_{t:F2}", Around(survivor, 0, .6f, 0), Around(survivor, 3.4f, 1.3f, .6f)); }
            yield return new WaitUntil(() => !survivor.IsDodging); yield return GameSeconds(1.6f);
            Assert.IsTrue(survivor.PerformDodgeServer(DodgeDirection.Left));
            yield return AtElapsed(survivor, .35f); yield return Shot("dodge_side_left", Around(survivor, 0, 1f, 0), Around(survivor, 0, 1.4f, 3.4f));
            yield return new WaitUntil(() => !survivor.IsDodging);
            yield return Place(survivor, open, store.eulerAngles.y);
            survivor.ApplyOilSlowServer(12); yield return GameFrames(3);
            yield return AtElapsed(survivor, .4f); yield return Shot("oil_stagger", Around(survivor, 0, 1f, 0), Around(survivor, 2.4f, 1.4f, 2.4f));
            yield return GameSeconds(1f);
            Assert.IsTrue(survivor.TryKnockdownServer(MechanicsRules.SlipKnockdown));
            foreach (float t in new[] { .35f, .8f, 1.3f, 2.1f, 2.7f })
            { yield return AtElapsed(survivor, t); yield return Shot($"oil_knockdown_{t:F2}", Around(survivor, 0, .6f, 0), Around(survivor, 3.2f, 1.5f, 1.2f)); }
            yield return new WaitUntil(() => !survivor.IsKnockedDown);

            // Wal-Debt: carry, search, cart, staff.
            var carton = world.cartons[0];
            yield return Place(survivor, carton.transform.position - carton.transform.forward * .9f, carton.transform.eulerAngles.y);
            Assert.IsTrue(survivor.TryPickUpCartonServer(carton)); yield return GameSeconds(1.2f);
            yield return Shot("carry_carton", Around(survivor, 0, 1f, 0), Around(survivor, 2f, 1.5f, 2.2f));
            var shelf = world.shelves.First(s => s.reward == ProjectHollywood.Gameplay.PickupItemType.Medkit);
            yield return Place(survivor, shelf.StandPoint, shelf.FacingYaw);
            survivor.PerformInteractServer();   // the carton goes onto the shelf only if it is empty; otherwise it is put down
            if (survivor.IsCarryingCarton) survivor.InterruptMechanicsServer(MechanicsInterrupt.Combat);
            yield return GameSeconds(.6f);
            survivor.MedkitCount.Value = 0; shelf.InteractServer(survivor);
            yield return AtElapsed(survivor, 1.2f); yield return Shot("shelf_search", Around(survivor, 0, 1.3f, .3f), Around(survivor, -1.8f, 1.6f, -1.6f));
            yield return new WaitUntil(() => !survivor.BodyActionBusy);
            var cart = world.carts.Single(); float cartYaw = cart.transform.eulerAngles.y;
            yield return Place(survivor, cart.StandPoint(cart.transform.position, cartYaw), cartYaw);
            Assert.IsTrue(survivor.TryGrabCartServer(cart));
            yield return AtElapsed(survivor, .45f); yield return Shot("cart_take_hold", Around(survivor, 0, 1f, .6f), Around(survivor, 2.4f, 1.4f, 1.2f));
            yield return new WaitUntil(() => !survivor.BodyActionBusy);
            survivor.SetBotInputServer(new Vector2(0, 1), cartYaw, false); yield return GameSeconds(.9f);
            yield return Shot("cart_push", Around(survivor, 0, 1f, .6f), Around(survivor, 2.6f, 1.4f, 1f));
            survivor.SetBotInputServer(Vector2.zero, cartYaw, false);
            foreach (var npc in Object.FindObjectsByType<AmbientNpc>())
                yield return Shot("staff_" + npc.name.Split('(')[0].Trim().Replace(' ', '_').ToLowerInvariant(), npc.transform.position + Vector3.up * 1.1f,
                    npc.transform.position + npc.transform.rotation * new Vector3(1.2f, 1.5f, 2.6f));
        }
    }
}
#endif
