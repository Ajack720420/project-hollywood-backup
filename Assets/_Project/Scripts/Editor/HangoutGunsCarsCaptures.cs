#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // Review shots (opt in) of the hangout's cars and guns on a map: the cars where they were put, each gun held and firing,
        // a friend hit by a shotgun blast, and the driving view. HANGOUT_MAP picks the map (default DetroitNeighborhood); the
        // pictures go to Recordings/HangoutReview_<map>/.
        //   Unity -runTests -testPlatform EditMode -testFilter ...HangoutGunsAndCarsShots   (with HANGOUT_MAP set)
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator HangoutGunsAndCarsShots()
        {
            string map = System.Environment.GetEnvironmentVariable("HANGOUT_MAP") is { Length: > 0 } chosen ? chosen : "DetroitNeighborhood";
            System.Environment.SetEnvironmentVariable("AAA_REVIEW_FOLDER", "HangoutReview_" + map);
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 18816, map, hangout: true);
            yield return Until(() => start.IsCompleted, "Hangout host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Hangout scene did not load", 240);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "the hangout never opened", 60);
            var local = NetworkPlayerCharacter.LocalPlayer;
            yield return GameSeconds(2f);

            var report = new StringBuilder();
            var cars = HangoutVehicle.All.Where(c => c != null && c.IsSpawned).ToList();
            report.AppendLine($"map {map}: {cars.Count} cars spawned (prefab available: {HangoutVehicles.Available})");
            report.AppendLine($"player at {local.transform.position:F1}");
            foreach (var car in cars) report.AppendLine($"  {car.DisplayName} at {car.transform.position:F1} yaw {car.transform.eulerAngles.y:F0}, {Vector3.Distance(car.transform.position, local.transform.position):F0} m from the player");
            Directory.CreateDirectory(ReviewFolder);
            File.WriteAllText(Path.Combine(ReviewFolder, "report.txt"), report.ToString());
            Debug.Log("[HangoutReview] " + report);

            // Where the cars stand, from outside.
            for (int i = 0; i < Mathf.Min(cars.Count, 4); i++)
            {
                var car = cars[i];
                Vector3 at = car.transform.position + Quaternion.Euler(0f, car.transform.eulerAngles.y + 38f, 0f) * Vector3.forward * 7.5f + Vector3.up * 2.4f;
                var facing = Quaternion.LookRotation(car.transform.position + Vector3.up * .8f - at);
                yield return Shot($"car_{i}_{car.DisplayName.Replace(' ', '_')}", at, facing);
            }

            // Each gun, held: from the front and the side, then firing.
            Vector3 PlayerFront(float side, float height, float ahead) =>
                local.transform.position + local.transform.forward * ahead + local.transform.right * side + Vector3.up * height;
            local.TeleportServer(local.transform.position, local.transform.eulerAngles.y);
            yield return GameSeconds(.5f);
            foreach (var gun in new[] { HangoutGun.Pistol, HangoutGun.Smg, HangoutGun.Shotgun })
            {
                local.SelectHangoutGunServer((int)gun);
                yield return GameSeconds(.8f);
                Vector3 at = PlayerFront(1.2f, 1.55f, 2.1f);
                var facing = Quaternion.LookRotation(local.transform.position + Vector3.up * 1.25f - at);
                yield return Shot($"gun_{gun}_held_front", at, facing);
                Vector3 side = PlayerFront(2.3f, 1.4f, .3f);
                yield return Shot($"gun_{gun}_held_side", side, Quaternion.LookRotation(local.transform.position + Vector3.up * 1.25f - side));
                local.PerformHangoutShotServer(local.transform.position + local.transform.forward * 25f + Vector3.up * 1.3f);
                yield return GameFrames(1);
                yield return Shot($"gun_{gun}_firing", at, facing);
                yield return GameSeconds(1f);
            }
            // The player's own view with a gun out: crosshair and the hint line.
            local.SelectHangoutGunServer((int)HangoutGun.Pistol);
            Aim(local, local.transform.eulerAngles.y, 6f);
            yield return GameSeconds(1.2f);
            yield return Shot("hud_pistol_view");

            // A shotgun blast on a friend (a bot standing in for them), caught as they fly.
            if (FindOpenLine(local.transform.position, 8f, out float lineYaw))
            {
                var friend = match.SpawnBotSurvivorServer();
                if (friend != null)
                {
                    Still(friend);
                    yield return null;
                    local.TeleportServer(local.transform.position, lineYaw);
                    friend.TeleportServer(local.transform.position + Quaternion.Euler(0f, lineYaw, 0f) * Vector3.forward * 4.5f, lineYaw + 180f);
                    Aim(local, lineYaw, 6f);
                    local.SelectHangoutGunServer((int)HangoutGun.Shotgun);
                    yield return GameSeconds(1.2f);
                    local.PerformHangoutShotServer(friend.transform.position + Vector3.up * 1.1f);
                    yield return GameSeconds(.3f);
                    yield return Shot("hud_shotgun_hit_friend");
                    yield return GameSeconds(2.5f);
                }
            }

            // Driving: into the nearest car, a burst of speed, and the view from the back seat of the camera.
            var drive = cars.OrderBy(c => Vector3.Distance(c.transform.position, local.transform.position)).FirstOrDefault();
            if (drive != null)
            {
                local.TeleportServer(drive.transform.position - drive.transform.right * 2.3f, drive.transform.eulerAngles.y + 90f);
                yield return GameSeconds(.4f);
                Assert.IsTrue(drive.TryEnterServer(local), "could not get into the nearest car");
                Aim(local, drive.transform.eulerAngles.y, 12f);
                yield return GameSeconds(.8f);
                yield return Shot("drive_01_seated");
                float until = Time.time + 1.6f;
                while (Time.time < until) { local.SetDriveInputServer(DriveInput.Clean(1f, .0f, false)); yield return null; }
                yield return Shot("drive_02_moving");
                until = Time.time + 1.1f;
                while (Time.time < until) { local.SetDriveInputServer(DriveInput.Clean(1f, .7f, false)); yield return null; }
                yield return Shot("drive_03_turning");
                until = Time.time + 2.5f;
                while (Time.time < until && Mathf.Abs(drive.SpeedMetresPerSecond) > 1f) { local.SetDriveInputServer(DriveInput.Clean(0f, 0f, true)); yield return null; }
                yield return Shot("drive_04_stopped");
                local.PerformInteractServer();
                yield return GameSeconds(.8f);
                yield return Shot("drive_05_out");
            }
            Debug.Log("[HangoutReview] done");
        }
    }
}
#endif
