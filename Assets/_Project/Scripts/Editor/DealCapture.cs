#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Review sheets for the 360 Deal on the Detroit map: every signing table with a guest sat at it (context and close
    // views, plus what the desk overlaps), and the poses (going down, crawling, carried, kneeling to help, tearing up a
    // contract, Diddy's own camera while carrying). Written to $DEAL_CAPTURE_DIR (default Recordings/Deal_2026-10-22/capture).
    public sealed partial class ControllerMenuPlayTests
    {
        static Camera DealCaptureCamera(out GameObject camGo, out RenderTexture rt)
        {
            camGo = new GameObject("Deal capture camera"); var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 50f; cam.nearClipPlane = .05f; cam.enabled = false;
            camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            rt = new RenderTexture(480, 360, 24) { antiAliasing = 4 }; cam.targetTexture = rt;
            return cam;
        }

        static Texture2D DealShot(Camera cam, Vector3 from, Vector3 at, Camera use = null)
        {
            use ??= cam;
            if (use == cam) { cam.transform.position = from; cam.transform.LookAt(at); }
            var target = use.targetTexture; var temp = target ?? RenderTexture.GetTemporary(480, 360, 24);
            use.targetTexture = temp; use.Render(); use.targetTexture = target;
            RenderTexture.active = temp;
            var tex = new Texture2D(temp.width, temp.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, temp.width, temp.height), 0, 0); tex.Apply();
            RenderTexture.active = null;
            if (target == null) RenderTexture.ReleaseTemporary(temp);
            return tex;
        }

        static void DealSheet(string dir, string name, List<Texture2D> tiles, int cols)
        {
            int w = tiles[0].width, h = tiles[0].height, rows = (tiles.Count + cols - 1) / cols;
            var page = new Texture2D(w * cols, h * rows, TextureFormat.RGB24, false);
            for (int i = 0; i < tiles.Count; i++) page.SetPixels((i % cols) * w, (rows - 1 - i / cols) * h, w, h, tiles[i].GetPixels());
            page.Apply(); File.WriteAllBytes(Path.Combine(dir, name), page.EncodeToPNG());
        }

        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator DealCapture()
        {
            yield return StartExpandedMatch(7912);
            var match = MatchStateNetwork.Instance;
            var diddy = NetworkPlayerCharacter.LocalPlayer; var guest = BotSurvivor();
            var helper = match.SpawnBotSurvivorServer(); helper.GetComponent<SurvivorTactics>().enabled = false;
            diddy.GetComponent<HunterBotController>().enabled = false;
            var settings = RuntimePlayerSettings.Data; settings.brightness = 3.8f; RuntimePlayerSettings.Apply();

            string dir = System.Environment.GetEnvironmentVariable("DEAL_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = "Recordings/Deal_2026-10-22/capture";
            Directory.CreateDirectory(dir);
            var log = new List<string>();
            var cam = DealCaptureCamera(out var camGo, out var rt);
            Texture2D Shot(Vector3 from, Vector3 at, Camera use = null) => DealShot(cam, from, at, use);
            void Sheet(string name, List<Texture2D> tiles, int cols) => DealSheet(dir, name, tiles, cols);

            // Every candidate spot: is it on the navmesh, and where is the nearest open floor if not.
            for (int i = 0; i < DealRules.Tables.Length; i++)
            {
                var spot = DealRules.Tables[i];
                bool placed = Enumerable.Range(0, match.DealTables.Count).Any(t => match.DealTables[t].label == i);
                string near = "";
                if (!placed)
                    for (float r = 1.5f; r <= 8f && near == ""; r += 1.5f)
                        if (UnityEngine.AI.NavMesh.SamplePosition(spot.position, out var hit, r, UnityEngine.AI.NavMesh.AllAreas)) near = $" nearest nav {hit.position:F1} at {r}m";
                log.Add($"{spot.label}: {(placed ? "placed" : "MISSING")}{near}");
            }

            // Look round each spot for open floor: desk and chair clear of everything, the chair and the side Diddy walks
            // up to both on the navmesh. Suggestions go in the log (copy them into DealRules.Tables) and the tables are
            // moved there for the sheet.
            bool Clear(Vector3 at, float yaw)
            {
                Quaternion f = Quaternion.Euler(0f, yaw, 0f);
                if (Physics.OverlapBox(at + Vector3.up * .75f + f * new Vector3(0f, 0f, -.2f), new Vector3(.75f, .6f, .85f), f, ~0, QueryTriggerInteraction.Ignore)
                    .Any(c => !c.GetComponentInParent<NetworkPlayerCharacter>())) return false;
                Vector3 front = at + f * Vector3.forward * 1.3f, chairAt = DealRules.ChairPoint(at, yaw);
                return UnityEngine.AI.NavMesh.SamplePosition(front, out var a, .5f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(a.position.y - at.y) < .4f &&
                    UnityEngine.AI.NavMesh.SamplePosition(chairAt, out var b, .6f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(b.position.y - at.y) < .4f;
            }
            bool Suggest(Vector3 origin, float preferred, out Vector3 at, out float yaw)
            {
                for (float r = 0f; r <= 7f; r += .75f)
                    for (float angle = 0f; angle < 360f; angle += r == 0f ? 360f : 30f)
                    {
                        Vector3 p = origin + new Vector3(Mathf.Cos(angle * Mathf.Deg2Rad), 0f, Mathf.Sin(angle * Mathf.Deg2Rad)) * r;
                        if (!UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, .6f, UnityEngine.AI.NavMesh.AllAreas) || Mathf.Abs(hit.position.y - origin.y) > .9f) continue;
                        foreach (float turn in new[] { 0f, 90f, 270f, 180f })
                            if (Clear(hit.position, preferred + turn)) { at = hit.position; yaw = Mathf.Repeat(preferred + turn, 360f); return true; }
                    }
                at = origin; yaw = preferred; return false;
            }
            var suggestions = new List<string>();
            for (int i = 0; i < DealRules.Tables.Length; i++)
            {
                var spot = DealRules.Tables[i];
                bool found = Suggest(spot.position, spot.yaw, out var at, out var yaw);
                suggestions.Add(found ? $"            (\"{spot.label}\", new Vector3({at.x:F2}f, {at.y:F2}f, {at.z:F2}f), {yaw:0}f),   // moved {Vector3.Distance(at, spot.position):F1} m"
                                      : $"            // {spot.label}: NO CLEAR SPOT within 7 m of {spot.position}");
                int t = Enumerable.Range(0, match.DealTables.Count).FirstOrDefault(k => match.DealTables[k].label == i);
                if (found)
                {
                    var slot = new DealTableSlot { position = at, yaw = yaw, label = (byte)i, occupant = DealRules.NoOne };
                    if (Enumerable.Range(0, match.DealTables.Count).Any(k => match.DealTables[k].label == i)) match.DealTables[t] = slot;
                    else match.DealTables.Add(slot);
                }
            }
            log.Add("suggested tables:\n" + string.Join("\n", suggestions));
            yield return GameFrames(3);

            // Each table with the guest sat at it.
            var tiles = new List<Texture2D>();
            for (int t = 0; t < match.DealTables.Count; t++)
            {
                var slot = match.DealTables[t];
                Quaternion facing = Quaternion.Euler(0f, slot.yaw, 0f);
                var blockers = Physics.OverlapBox(slot.position + Vector3.up * .8f + facing * new Vector3(0f, 0f, -.2f), new Vector3(.7f, .65f, .75f), facing, ~0, QueryTriggerInteraction.Ignore)
                    .Where(c => !c.GetComponentInParent<NetworkPlayerCharacter>()).Select(c => c.name).Distinct().Take(6).ToList();
                if (!guest.IsAlive.Value) break;
                var deal = guest.Deal.Value; deal.strikes = 0; guest.Deal.Value = deal;
                // A survey, not a match: every table gets its own first signature.
                match.DealSigned.Value = false; guest.IsTraitor.Value = false;
                guest.TeleportServer(FrontOfTable(match, t), 0f); yield return GameFrames(2);
                guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .1f);
                diddy.TeleportServer(guest.transform.position + Vector3.back * 1.1f, 0f); yield return GameFrames(3);
                bool picked = diddy.TryPickUpGuestServer(guest);
                diddy.TeleportServer(FrontOfTable(match, t), slot.yaw + 180f); yield return GameFrames(4);
                bool sat = picked && diddy.TryPlaceOnTableServer(t);
                diddy.TeleportServer(slot.position + facing * Vector3.forward * 9f, 0f);
                yield return GameSeconds(.8f);
                log.Add($"table {match.TableLabel(t)} at {slot.position:F1} yaw {slot.yaw:0}: sat {sat}; overlaps [{string.Join(", ", blockers)}]");
                Vector3 desk = slot.position + Vector3.up * .8f;
                tiles.Add(Shot(slot.position + facing * new Vector3(2.5f, 3.2f, 5.5f), desk));
                tiles.Add(Shot(slot.position + facing * new Vector3(1.4f, 1.5f, 1.9f), desk + Vector3.up * .1f));
                if (sat)
                {
                    helper.TeleportServer(FrontOfTable(match, t), slot.yaw + 180f); yield return GameFrames(3);
                    if (helper.TryFreeFromTableServer(guest))
                    {
                        yield return GameSeconds(1.2f);
                        if (t == 0) tiles.Add(Shot(slot.position + facing * new Vector3(-2f, 1.6f, 2.6f), desk));
                        yield return GameSeconds(DealRules.FreeSeconds);
                    }
                    else guest.SignDealServer();
                }
                yield return GameSeconds(DealRules.GetUpSeconds);
            }
            if (tiles.Count > 0) Sheet("tables.png", tiles, 2);

            // The poses, in the open service court.
            var poses = new List<Texture2D>();
            Vector3 court = FloorAt(new Vector3(103, 0, -14));
            var d2 = guest.Deal.Value; d2.strikes = 0; guest.Deal.Value = d2;
            guest.TeleportServer(court, 0f); diddy.TeleportServer(court + Vector3.back * 6f, 0f); helper.TeleportServer(court + Vector3.left * 9f, 90f); yield return GameFrames(3);
            Vector3 Focus(NetworkPlayerCharacter c, float up) => c.transform.position + Vector3.up * up;
            guest.DownServer(diddy.OwnerClientId);
            yield return GameSeconds(.5f); poses.Add(Shot(Focus(guest, 1f) + new Vector3(2.4f, .6f, 1.4f), Focus(guest, .6f)));
            yield return GameSeconds(1.4f); poses.Add(Shot(Focus(guest, .3f) + new Vector3(2.2f, 1f, .8f), Focus(guest, .2f)));
            guest.SetBotInputServer(Vector2.up, 0f, false); yield return GameSeconds(.6f);
            poses.Add(Shot(Focus(guest, .3f) + new Vector3(2f, .9f, 1.2f), Focus(guest, .2f)));
            guest.SetBotInputServer(Vector2.zero, 0f, false);
            helper.TeleportServer(guest.transform.position + Vector3.left * 1.1f, 90f); yield return GameFrames(3);
            helper.TryHelpUpServer(guest); yield return GameSeconds(1.2f);
            poses.Add(Shot(Focus(helper, 1f) + new Vector3(-.5f, .7f, 2.8f), Focus(helper, .6f)));
            yield return GameSeconds(DealRules.HelpUpSeconds);
            yield return GameSeconds(.3f); poses.Add(Shot(Focus(guest, 1f) + new Vector3(2.4f, .5f, 1.6f), Focus(guest, .8f)));
            yield return GameSeconds(DealRules.GetUpSeconds);
            // Carried: Diddy walking with them, from the side, the front and behind.
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .1f);
            diddy.TeleportServer(guest.transform.position + Vector3.back * 1.1f, 0f); yield return GameFrames(3);
            diddy.TryPickUpGuestServer(guest);
            diddy.SetBotInputServer(Vector2.up, 0f, false); yield return GameSeconds(.8f);
            poses.Add(Shot(Focus(diddy, 1.2f) + new Vector3(3.2f, .4f, .6f), Focus(diddy, 1.1f)));
            poses.Add(Shot(Focus(diddy, 1.2f) + new Vector3(.8f, .5f, 3.3f), Focus(diddy, 1.1f)));
            poses.Add(Shot(Focus(diddy, 1.2f) + new Vector3(-1f, .9f, -3.2f), Focus(diddy, 1.1f)));
            var main = Camera.main;
            if (main != null) { yield return null; poses.Add(Shot(Vector3.zero, Vector3.zero, main)); }
            diddy.SetBotInputServer(Vector2.zero, 0f, false);
            Sheet("poses.png", poses, 3);
            File.WriteAllText(Path.Combine(dir, "deal_capture.txt"), string.Join("\n", log));
            Debug.Log("[DealCapture]\n" + string.Join("\n", log));
            Object.Destroy(camGo); Object.Destroy(rt);
        }
    }
}
#endif
