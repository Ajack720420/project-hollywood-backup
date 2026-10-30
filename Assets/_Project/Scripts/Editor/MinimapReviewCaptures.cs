#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Review shots (opt in) of the minimap: its raw overhead snapshot, and the HUD from a few spots and headings in a solo
    // match as a guest, with the map's numbers logged. Written to Recordings/Minimap_<date>/ (or $AAA_REVIEW_FOLDER).
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator MinimapReviewShots()
        {
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("AAA_REVIEW_FOLDER")))
                System.Environment.SetEnvironmentVariable("AAA_REVIEW_FOLDER", "Minimap_2026-10-23");
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18793);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 180);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 90);
            var local = NetworkPlayerCharacter.LocalPlayer;
            var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).First(c => c.Role.Value == PlayerRole.Hunter);
            diddy.GetComponent<HunterBotController>().enabled = false;
            diddy.TeleportServer(FloorAt(new Vector3(0f, 0f, 150f)), 0f);
            yield return GameSeconds(1.5f);

            var minimap = Object.FindFirstObjectByType<MinimapHud>();
            Assert.IsNotNull(minimap, "the minimap is up");
            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            var t = typeof(MinimapHud);
            var snapshot = t.GetField("_snapshot", Private).GetValue(minimap) as RenderTexture;
            Assert.IsNotNull(snapshot, "the overhead snapshot was taken");
            Debug.Log($"[MinimapReview] span {t.GetField("_span", Private).GetValue(minimap)} min {t.GetField("_min", Private).GetValue(minimap)} " +
                $"snapshot {snapshot.width}x{snapshot.height} tip lines {match.TipLine(0)} {match.TipLine(1)} receipts {match.Receipts.Count}");
            var previous = RenderTexture.active;
            var texture = new Texture2D(snapshot.width, snapshot.height, TextureFormat.RGB24, false);
            RenderTexture.active = snapshot; texture.ReadPixels(new Rect(0, 0, snapshot.width, snapshot.height), 0, 0); texture.Apply();
            RenderTexture.active = previous;
            Directory.CreateDirectory(ReviewFolder);
            File.WriteAllBytes(Path.Combine(ReviewFolder, "snapshot.png"), texture.EncodeToPNG());
            Object.Destroy(texture);

            var spots = new[] { (new Vector3(-4f, 0f, -2f), "street"), (new Vector3(0f, 0f, 96f), "mansion"), (new Vector3(30f, 0f, -20f), "east") };
            foreach (var (spot, label) in spots)
            {
                Vector3 at = FloorAt(spot);
                foreach (float yaw in new[] { 0f, 90f })
                {
                    local.TeleportServer(at, yaw); yield return GameFrames(3);
                    Aim(local, yaw, 8f);
                    yield return GameSeconds(.8f);
                    Debug.Log($"[MinimapReview] {label} yaw {yaw}: player {local.transform.position} body {local.transform.eulerAngles.y:0} camera {Camera.main.transform.eulerAngles.y:0}");
                    yield return Shot($"minimap_{label}_{yaw:0}");
                }
            }
        }
    }
}
#endif
