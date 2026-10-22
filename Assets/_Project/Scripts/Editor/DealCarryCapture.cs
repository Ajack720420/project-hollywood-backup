#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Review sheets for Diddy carrying a guest (DealCarryPresenter): the lift off the floor, the hold from every side
    // standing and walking, the guest struggling, each of the four guests in his arms, and setting them down at a table.
    // Written to $DEAL_CARRY_DIR (default Recordings/DealCarry_2026-10-22).
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator DealCarryCapture()
        {
            yield return StartExpandedMatch(7913);
            var match = MatchStateNetwork.Instance;
            var diddy = NetworkPlayerCharacter.LocalPlayer; var guest = BotSurvivor();
            guest.GetComponent<SurvivorTactics>().enabled = false;
            diddy.GetComponent<HunterBotController>().enabled = false;
            // Someone has to stay on their feet, or the first guest down signs on the spot and the match ends.
            var bystander = match.SpawnBotSurvivorServer(); bystander.GetComponent<SurvivorTactics>().enabled = false;
            var settings = RuntimePlayerSettings.Data; settings.brightness = 3.8f; RuntimePlayerSettings.Apply();

            string dir = System.Environment.GetEnvironmentVariable("DEAL_CARRY_DIR");
            if (string.IsNullOrEmpty(dir)) dir = "Recordings/DealCarry_2026-10-22";
            Directory.CreateDirectory(dir);
            var log = new List<string>();
            var cam = DealCaptureCamera(out var camGo, out var rt);
            // A shot from a point in Diddy's frame (right, up, forward from his feet) at his chest.
            Texture2D Around(Vector3 local, float lookUp = 1.15f)
            {
                var t = diddy.transform;
                log.Add($"{Time.frameCount}: stage {guest.DealStage} hand gap {DealCarryPresenter.HandGap:F3} struggle {DealCarryPresenter.Struggle:F2} guest at {t.InverseTransformPoint(guest.transform.position):F2}");
                return DealShot(cam, t.TransformPoint(local), t.position + Vector3.up * lookUp + t.forward * .2f);
            }
            var right = new Vector3(2.4f, 1.3f, .4f); var front = new Vector3(.3f, 1.4f, 2.6f); var left = new Vector3(-2.4f, 1.3f, .5f);
            var behind = new Vector3(-.8f, 1.6f, -2.5f); var quarter = new Vector3(1.6f, 1.9f, 1.9f); var close = new Vector3(1.1f, 1.25f, 1.2f);

            Vector3 court = FloorAt(new Vector3(103, 0, -14));
            bystander.TeleportServer(court + Vector3.left * 14f, 90f);
            guest.TeleportServer(court, 90f); yield return GameFrames(3);
            guest.DownServer(diddy.OwnerClientId); yield return GameSeconds(DealRules.FallSeconds + .2f);
            diddy.TeleportServer(guest.transform.position + Vector3.back * 1.1f, 0f); yield return GameFrames(3);

            // The lift.
            var lift = new List<Texture2D>();
            yield return Within(() => diddy.TryPickUpGuestServer(guest), 8f);
            Assert.IsTrue(guest.IsCarried, $"pick up: diddy can act {diddy.CanActServer} busy {diddy.ActionBusy} stunned {diddy.IsStunned.Value} " +
                $"guest downed {guest.IsDowned} falling {guest.IsFalling} {Vector3.Distance(diddy.transform.position, guest.transform.position):F2} m phase {match.Phase.Value}");
            for (int i = 0; i < 6; i++)
            {
                yield return GameSeconds(.11f);
                log.Add($"lift {guest.DealSince:F2} s in");
                lift.Add(Around(right));
            }
            DealSheet(dir, "lift.png", lift, 3);

            // Held, standing still, from every side.
            yield return GameSeconds(.6f);
            var hold = new List<Texture2D> { Around(right), Around(front), Around(left), Around(behind), Around(quarter), Around(close, 1.2f) };
            float gap = DealCarryPresenter.HandGap;
            DealSheet(dir, "hold.png", hold, 3);

            // Walking.
            var walk = new List<Texture2D>();
            diddy.SetBotInputServer(Vector2.up, 0f, false); yield return GameSeconds(.9f);
            walk.Add(Around(right)); yield return GameSeconds(.23f); walk.Add(Around(right));
            walk.Add(Around(front)); yield return GameSeconds(.31f); walk.Add(Around(quarter));
            diddy.SetBotInputServer(Vector2.zero, 0f, false); yield return GameSeconds(.15f);
            walk.Add(Around(right)); yield return GameSeconds(.5f); walk.Add(Around(right));
            DealSheet(dir, "walk.png", walk, 3);

            // Struggling.
            var fight = new List<Texture2D>();
            var d = guest.Deal.Value; d.deadline = guest.PresentationTime + 60; guest.Deal.Value = d;   // no kicking free mid-sheet
            guest.SetBotInputServer(Vector2.up, 0f, false); yield return GameSeconds(1f);
            float struggle = DealCarryPresenter.Struggle;
            foreach (float wait in new[] { 0f, .13f, .17f, .21f, .11f, .19f }) { yield return GameSeconds(wait); fight.Add(Around(fight.Count % 2 == 0 ? right : quarter)); }
            guest.SetBotInputServer(Vector2.zero, 0f, false);
            DealSheet(dir, "struggle.png", fight, 3);

            // Each guest in his arms.
            var looks = new List<Texture2D>();
            yield return GameSeconds(1.2f);
            for (int look = 0; look < SurvivorCharacters.Count; look++)
            {
                guest.SetSurvivorLookServer(look); yield return GameFrames(4); yield return GameSeconds(.3f);
                looks.Add(Around(right)); looks.Add(Around(quarter));
            }
            guest.SetSurvivorLookServer(0);
            DealSheet(dir, "guests.png", looks, 4);

            // Sat down at a table: eased out of his arms into the chair.
            var sit = new List<Texture2D>();
            int table = match.NearestFreeTable(diddy.transform.position, float.PositiveInfinity);
            var slot = match.DealTables[table];
            diddy.TeleportServer(FrontOfTable(match, table), slot.yaw + 180f); yield return GameSeconds(.5f);
            Quaternion facing = Quaternion.Euler(0f, slot.yaw, 0f);
            Texture2D Desk() => DealShot(cam, slot.position + facing * new Vector3(2.6f, 1.7f, .6f), slot.position + Vector3.up * .9f + facing * Vector3.forward * .4f);
            sit.Add(Desk());
            Assert.IsTrue(diddy.TryPlaceOnTableServer(table), "sit down");
            foreach (float wait in new[] { .06f, .08f, .08f, .1f, .5f }) { yield return GameSeconds(wait); sit.Add(Desk()); }
            DealSheet(dir, "table.png", sit, 3);

            log.Add($"standing hold hand gap {gap:F3}; struggling {struggle:F2}");
            File.WriteAllText(Path.Combine(dir, "carry_capture.txt"), string.Join("\n", log));
            Debug.Log("[DealCarryCapture]\n" + string.Join("\n", log));
            Object.Destroy(camGo); Object.Destroy(rt);
        }
    }
}
#endif
