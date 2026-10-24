#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>The satire evidence and the knock-over barricades, without a running game.</summary>
    public sealed class ReceiptsAndBarricadesRulesTests
    {
        [Test]
        public void EveryPieceOfEvidenceHasANameAndAJoke()
        {
            Assert.AreEqual(ReceiptRules.ItemNames.Length, ReceiptRules.ItemCaptions.Length);
            Assert.AreEqual(ReceiptRules.ItemNames.Length, ReceiptRules.ItemNames.Distinct().Count(), "every item reads differently");
            Assert.GreaterOrEqual(ReceiptRules.ItemNames.Length, ReceiptRules.MaxReceipts, "a match never shows the same prop twice");
            for (int i = 0; i < ReceiptRules.ItemNames.Length; i++)
            {
                Assert.That(ReceiptRules.ItemName(i).Length, Is.InRange(6, 24), "fits the tag and the HUD marker");
                Assert.That(ReceiptRules.ItemCaption(i).Length, Is.InRange(10, 52), "one line under the name");
                Assert.AreEqual(i == 0, ReceiptRules.ItemOnFloor(i), "only the crate is too big for a table");
            }
        }

        [Test]
        public void BarricadesFitTheirPassageAndFallLikeTheyMeanIt()
        {
            Assert.IsFalse(BarricadeRules.Choose(1.4f, 0, out _, out _), "a squeeze too narrow for real furniture gets nothing");
            Assert.IsFalse(BarricadeRules.Choose(6f, 0, out _, out _), "nothing believable spans a street");
            for (float passage = BarricadeRules.MinPassage; passage <= BarricadeRules.MaxPassage; passage += .1f)
                for (int pick = 0; pick < BarricadeRules.Kinds.Length; pick++)
                {
                    if (!BarricadeRules.Choose(passage, pick, out int kind, out float height)) continue;
                    var k = BarricadeRules.Of(kind);
                    Assert.That(height, Is.InRange(k.minHeight, k.maxHeight), k.name + " at a believable height");
                    Assert.AreEqual(passage, height + k.depth, .06f, k.name + " lies wall to wall");
                }
            Assert.IsTrue(BarricadeRules.Choose(2.2f, 0, out int hall, out _) && BarricadeRules.Width(hall) < 2f, "a hallway gets furniture");
            Assert.IsTrue(BarricadeRules.Choose(4f, 0, out int alley, out float tall) && tall > 3f, "a wide alley gets a press wall or a speaker stack");
            Assert.AreEqual(0f, BarricadeRules.FallAngle(0f));
            Assert.Less(BarricadeRules.FallAngle(BarricadeRules.FallSeconds * .5f), 45f, "a topple speeds up as it goes");
            Assert.AreEqual(90f, BarricadeRules.FallAngle(BarricadeRules.FallSeconds), .01f);
            Assert.AreEqual(90f, BarricadeRules.FallAngle(2f), .01f, "and lies flat");
            Assert.IsTrue(BarricadeRules.WorthDropping(-1.5f, .1f, 2f, .7f), "Diddy right in the gap");
            Assert.IsTrue(BarricadeRules.WorthDropping(-1.5f, 1.8f, 2.5f, .7f), "Diddy coming through from the other side");
            Assert.IsFalse(BarricadeRules.WorthDropping(-1.5f, -2.5f, 1.5f, .7f), "Diddy on the guest's own side: it would only block the guest");
            Assert.IsFalse(BarricadeRules.WorthDropping(-1.5f, 2f, 9f, .7f), "Diddy nowhere near");
        }
    }

    // Real Detroit match: barricades are planned in narrow passages and every peer can stand on them; a guest pulls one
    // onto Diddy (stunned, pushed clear), vaults it, Diddy chops through it, a bot guest drops one on him by itself;
    // and the receipts are staged as their own satire props, carried as their own hand piece.
    public sealed partial class ControllerMenuPlayTests
    {
        const string ReceiptsBarricadesReport = "Recordings/ReceiptsBarricades_2026-10-24";

        [UnityTest, Timeout(600000)]
        public IEnumerator BarricadesAndStagedEvidenceWorkInDetroit()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            var log = new ProgressLog(ReceiptsBarricadesReport + "/play.txt");
            yield return StartExpandedMatch(7894);
            var hunter = NetworkPlayerCharacter.LocalPlayer; var survivor = BotSurvivor(); var match = MatchStateNetwork.Instance;
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            yield return Frames(5);

            // ---- Planned and built.
            log.Add("planner: " + BarricadePlanner.LastReport);
            File.WriteAllLines(ReceiptsBarricadesReport + "/planner_rejects.tsv", BarricadePlanner.Rejected.Select(r =>
                $"{r.reason}	{r.point.x:0.0}	{r.point.y:0.0}	{r.point.z:0.0}	{r.width:0.00}	{MapLandmarks.PhoneLabel(r.point)}"));
            Assert.GreaterOrEqual(match.Barricades.Count, 3, "Detroit has real corridors for barricades: " + BarricadePlanner.LastReport);
            for (int i = 0; i < match.Barricades.Count; i++)
            {
                var s = match.Barricades[i];
                log.Add($"barricade {i} {BarricadeRules.Name(s.kind)} at {s.position} yaw {s.yaw:0} height {s.height:0.00}");
                Assert.AreEqual(BarricadeState.Standing, s.state);
                var root = GameObject.Find("Barricade_" + i);
                Assert.IsNotNull(root, "every peer builds barricade " + i);
                Assert.IsTrue(root.GetComponent<BoxCollider>().enabled, "a standing barricade is solid");
                Assert.That(s.height, Is.InRange(BarricadeRules.Of(s.kind).minHeight, BarricadeRules.Of(s.kind).maxHeight), "a believable piece for its corridor");
                foreach (float step in new[] { -(s.Width * .5f + .3f), s.Width * .5f + .3f })
                {
                    Vector3 eye = s.FallenCentre + Vector3.up + s.Along * step;
                    Assert.IsTrue(StaticScenery.Raycast(eye, s.Fall, s.height + 1f, out _) && StaticScenery.Raycast(eye, -s.Fall, s.height + 1f, out _),
                        $"barricade {i}: walls carry on either side (a corridor, not a doorway)");
                }
            }
            for (int i = 0; i < match.Barricades.Count; i++)
                for (int j = i + 1; j < match.Barricades.Count; j++)
                    Assert.Greater(Vector3.Distance(match.Barricades[i].position, match.Barricades[j].position), BarricadeRules.Spacing - .01f, "spread out");

            // ---- A guest pulls one onto Diddy.
            var slot = match.Barricades[0];
            float Along(NetworkPlayerCharacter p) => Vector3.Dot(p.transform.position - slot.FallenCentre, slot.Along);
            // Diddy well away first (the bot guest would pull it on him by itself), then into the gap and straight down it comes.
            yield return Place(hunter, OnFloor(slot.FallenCentre + slot.Along * 12f), slot.yaw + 90f);
            yield return Place(survivor, OnFloor(slot.position + slot.Fall * (slot.Depth * .5f + .4f) - slot.Along * (slot.Width * .5f + .9f)), slot.yaw);
            Assert.IsTrue(match.CanPullBarricade(survivor, 0), "the guest can reach it");
            Assert.IsFalse(match.CanPullBarricade(hunter, 0), "Diddy can't pull them");
            hunter.TeleportServer(OnFloor(slot.FallenCentre), slot.yaw + 90f); Physics.SyncTransforms();
            match.PullBarricadeServer(survivor, 0);
            slot = match.Barricades[0];
            Assert.AreEqual(BarricadeState.Down, slot.state);
            Assert.IsTrue(hunter.IsStunned.Value, "Diddy under it is stunned");
            Assert.Greater(Mathf.Abs(Along(hunter)), slot.Width * .5f, "and pushed out from under it");
            yield return Frames(3);
            var body = GameObject.Find("Barricade_0").GetComponent<BoxCollider>();
            Assert.GreaterOrEqual(body.size.y, BarricadeRules.FallenBlockHeight - .01f, "fallen, it can't just be stepped over");
            Assert.AreEqual(slot.height, body.size.z, .01f, "across the passage");
            log.Add($"pulled 0: Diddy stunned, along {Along(hunter):0.00}");

            // ---- The guest vaults it (Diddy, pushed out on one side, sent off first so he isn't stood in the way).
            yield return Place(hunter, OnFloor(slot.FallenCentre + slot.Along * 14f), 0f);
            float before = Along(survivor);
            match.VaultBarricadeServer(survivor, 0, BarricadeWorldPresenter.FallenBody(0));
            yield return Until(() => Mathf.Sign(Along(survivor)) != Mathf.Sign(before) && !survivor.IsVaulting, "the guest vaults over it", 3);
            log.Add($"vaulted 0: along {before:0.00} -> {Along(survivor):0.00}");

            // ---- Diddy chops through it (the guest out of the swing's reach).
            yield return Place(survivor, OnFloor(slot.FallenCentre + slot.Along * 14f), 0f);
            yield return Until(() => !hunter.IsStunned.Value, "Diddy's stun wears off", BarricadeRules.StunSeconds + 2f);
            yield return Place(hunter, OnFloor(slot.FallenCentre + slot.Along * Mathf.Sign(Along(hunter)) * (slot.Width * .5f + .75f)),
                Quaternion.LookRotation(-slot.Along * Mathf.Sign(Along(hunter))).eulerAngles.y);
            hunter.PerformPrimaryAttackServer();
            yield return Until(() => match.Barricades[0].chops == 1, "the first chop lands", 2);
            yield return WaitGameSeconds(1.1f);
            hunter.PerformPrimaryAttackServer();
            yield return Until(() => match.Barricades[0].state == BarricadeState.Broken, "the second chop breaks it", 2);
            yield return Frames(3);
            Assert.IsFalse(GameObject.Find("Barricade_0").GetComponent<BoxCollider>().enabled, "broken: nothing left to block");
            log.Add("chopped 0 in two");

            // ---- A bot guest drops one on Diddy coming through, by itself.
            var other = match.Barricades[1];
            yield return Place(survivor, OnFloor(other.position + other.Fall * (other.Depth * .5f + .4f) - other.Along * (other.Width * .5f + .9f)), other.yaw);
            yield return Place(hunter, OnFloor(other.FallenCentre + other.Along * .2f), other.yaw - 90f);
            yield return Until(() => match.Barricades[1].state == BarricadeState.Down, "the bot guest pulls it on Diddy", 3);
            Assert.IsTrue(hunter.IsStunned.Value);
            log.Add("bot guest dropped 1 on Diddy");

            // ---- The evidence: every prop builds, sized as promised; the staged ones carry their own model and tag.
            var bench = new GameObject("Evidence bench").transform;
            for (int item = 0; item < ReceiptRules.ItemNames.Length; item++)
            {
                var world = EvidenceModels.BuildWorld(item, bench);
                var bounds = Bounds(world);
                Assert.Greater(world.GetComponentsInChildren<Renderer>().Length, 4, ReceiptRules.ItemName(item) + " is a real model");
                Assert.LessOrEqual(bounds.size.y, EvidenceModels.Height(item) + .15f, ReceiptRules.ItemName(item) + " height");
                Assert.Greater(Mathf.Max(bounds.size.x, bounds.size.z), .25f, ReceiptRules.ItemName(item) + " reads from across a room");
                var carry = EvidenceModels.BuildCarry(item, bench);
                Assert.Less(Bounds(carry).size.magnitude, .45f, ReceiptRules.ItemName(item) + " fits in a hand");
                log.Add($"evidence {ReceiptRules.ItemName(item)}: world {bounds.size} carry {Bounds(carry).size}");
            }
            Object.Destroy(bench.gameObject);

            yield return Until(() => Enumerable.Range(0, match.Receipts.Count).Any(i => match.Receipts[i].state == ReceiptState.Available), "a receipt is out", 5);
            yield return Frames(3);
            int shown = 0;
            for (int i = 0; i < match.Receipts.Count; i++)
            {
                var receipt = match.Receipts[i];
                if (receipt.state != ReceiptState.Available) continue;
                var prop = GameObject.Find("Receipt_" + i);
                var staged = prop.transform.Find("Staged evidence");
                Assert.IsNotNull(staged, "receipt " + i + " is staged");
                Assert.IsNotNull(staged.Find("Evidence_" + ReceiptRules.ItemName(receipt.item)), "as its own prop");
                Assert.IsTrue(staged.GetComponentsInChildren<TextMesh>(true).Any(t => t.text == ReceiptRules.ItemName(receipt.item)), "with its name tag");
                Assert.Less(Vector3.Distance(Ground(staged.position), Ground(receipt.position)), 1.2f, "within reach of where it was dropped");
                log.Add($"receipt {i} {ReceiptRules.ItemName(receipt.item)} staged {(staged.position.y - receipt.position.y > .3f ? "on a surface" : "on the floor")} at {staged.position}");
                shown++;
            }
            Assert.Greater(shown, 0);

            // ---- Grabbing it puts that item in the guest's hand.
            int grab = Enumerable.Range(0, match.Receipts.Count).First(i => match.Receipts[i].state == ReceiptState.Available);
            int grabbed = match.Receipts[grab].item;
            yield return Until(() => !hunter.IsStunned.Value, "Diddy recovers", 4);
            yield return Place(hunter, OnFloor(match.Receipts[grab].position + Vector3.forward * 30f), 0f);
            yield return Place(survivor, OnFloor(match.Receipts[grab].position), 0f);
            match.InteractReceiptServer(survivor, grab);
            Assert.AreEqual(grab, survivor.CarriedReceipt.Value);
            yield return Frames(3);
            var carried = GameObject.Find("CarriedEvidence");
            Assert.IsNotNull(carried, "the carrier holds it");
            Assert.IsNotNull(carried.transform.Find("Carried_" + ReceiptRules.ItemName(grabbed)), "the piece of what they grabbed, not a generic phone");
            log.Add($"grabbed {ReceiptRules.ItemName(grabbed)}");

            log.Add("done");
        }

        sealed class ProgressLog
        {
            readonly string _path; readonly List<string> _lines = new List<string>();
            public ProgressLog(string path) { _path = path; Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, ""); }
            public void Add(string line) { _lines.Add(line); File.WriteAllLines(_path, _lines); }
        }

        static Vector3 Ground(Vector3 p) => new Vector3(p.x, 0f, p.z);

        static Bounds Bounds(Transform root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>().Where(r => !(r is MeshRenderer) || r.GetComponent<TextMesh>() == null).ToArray();
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        // Opt-in: photographs every evidence prop staged at real stash spots, the barricades standing, falling and down,
        // and a guest carrying a receipt. Output: Recordings/ReceiptsBarricades_2026-10-24/*.png
        [Explicit("Writes review images; not part of the regular suite")]
        [UnityTest, Timeout(900000)]
        public IEnumerator ReceiptsAndBarricadesReviewShots()
        {
            yield return StartExpandedMatch(7895);
            var hunter = NetworkPlayerCharacter.LocalPlayer; var survivor = BotSurvivor(); var match = MatchStateNetwork.Instance;
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            yield return Place(hunter, OnFloor(new Vector3(-40f, 0f, -30f)), 0f);
            yield return Frames(10);

            // The barricades: one of each kind standing, then the first one falling and down.
            foreach (int index in Enumerable.Range(0, match.Barricades.Count).GroupBy(i => match.Barricades[i].kind).Select(g => g.First()))
            {
                var s = match.Barricades[index]; int kind = s.kind;
                Vector3 mid = s.position + Vector3.up * (s.height * .55f);
                yield return ReviewShot($"barricade_{kind}_{BarricadeRules.Name(kind).Replace(' ', '_')}_standing", mid, mid + s.Along * (s.Width * .5f + 2.6f) + s.Fall * 1.4f + Vector3.up * .3f, 55);
            }
            var first = match.Barricades[0];
            yield return Place(survivor, OnFloor(first.position + first.Fall * (first.Depth * .5f + .4f) - first.Along * (first.Width * .5f + .9f)), first.yaw);
            match.PullBarricadeServer(survivor, 0);
            yield return WaitGameSeconds(BarricadeRules.FallSeconds * .55f);
            Vector3 centre = first.FallenCentre + Vector3.up * .6f;
            yield return ReviewShot("barricade_0_falling", centre, centre + first.Along * 3.4f + Vector3.up * .8f, 55);
            yield return WaitGameSeconds(1f);
            yield return ReviewShot("barricade_0_down", centre, centre + first.Along * 3.4f + Vector3.up * .8f, 55);

            // Each prop where a receipt could turn up (the first stash spots that stage it, on furniture where there is some).
            var stage = new GameObject("Review staging").transform;
            var spots = MapLandmarks.Stashes.Select(s => s.position).ToList();
            int spot = 0;
            for (int item = 0; item < ReceiptRules.ItemNames.Length; item++)
            {
                EvidenceStaging.Staged staged = null; Vector3 floor = default;
                for (int tries = 0; tries < spots.Count && staged == null; tries++, spot++)
                {
                    if (!UnityEngine.AI.NavMesh.SamplePosition(spots[spot % spots.Count], out var hit, 2f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    floor = hit.position;
                    bool surface = EvidenceStaging.FindSurface(item, floor, item, out _, out _);
                    if (!surface && !ReceiptRules.ItemOnFloor(item) && tries < spots.Count / 2) continue;
                    staged = EvidenceStaging.Stage(stage, item, floor, item);
                }
                spot++;
                yield return Frames(2);
                Vector3 focus = staged.root.position + Vector3.up * (EvidenceModels.Height(item) * .5f);
                Vector3 front = staged.root.rotation * Vector3.forward;
                var view = new GameObject("Review view").transform; view.position = focus + front * 2.1f + Vector3.up * .9f;
                staged.Animate(Time.time, view);
                yield return ReviewShot($"evidence_{item}_{ReceiptRules.ItemName(item).Replace(' ', '_')}", focus + Vector3.up * .15f, focus + front * 1.6f + Vector3.up * .55f, 50);
                Object.Destroy(view.gameObject); Object.Destroy(staged.root.gameObject);
            }

            // A guest holding what they grabbed.
            yield return Until(() => Enumerable.Range(0, match.Receipts.Count).Any(i => match.Receipts[i].state == ReceiptState.Available), "a receipt is out", 30);
            int grab = Enumerable.Range(0, match.Receipts.Count).First(i => match.Receipts[i].state == ReceiptState.Available);
            yield return Place(survivor, OnFloor(match.Receipts[grab].position), 0f);
            match.InteractReceiptServer(survivor, grab);
            yield return Frames(30);
            yield return ReviewShot("carried_" + ReceiptRules.ItemName(match.Receipts[grab].item).Replace(' ', '_'),
                survivor.transform.position + Vector3.up * 1.1f, survivor.transform.position + survivor.transform.rotation * new Vector3(-.9f, 1.4f, 1.6f), 45);
            Object.Destroy(stage.gameObject);
        }

        static IEnumerator ReviewShot(string name, Vector3 focus, Vector3 from, float fov)
        {
            Directory.CreateDirectory(ReceiptsBarricadesReport);
            from = ClearViewpoint(focus, from);
            var go = new GameObject("Review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = .05f; cam.farClipPlane = 120;
            go.transform.position = from; go.transform.LookAt(focus);
            go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing = true;
            yield return null;
            // The game's follow camera is Camera.main: turn the floating tags to this one by hand for the shot.
            go.transform.position = from; go.transform.LookAt(focus);
            foreach (var face in Object.FindObjectsByType<FaceCamera>(FindObjectsSortMode.None))
            {
                Vector3 away = face.transform.position - from; away.y = 0f;
                if (away.sqrMagnitude > .01f) face.transform.rotation = Quaternion.LookRotation(away);
            }
            var rt = new RenderTexture(1280, 720, 24);
            cam.targetTexture = rt; cam.Render(); cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = prev; cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(ReceiptsBarricadesReport, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release(); Object.Destroy(rt); Object.Destroy(go);
        }
    }
}
#endif
