#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using SlopCreator.Characters;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // A Slop Creator character (the creator's USE IN GAME) plays the survivor: shared packed over the network, drawn in place
        // of the CC4 look (whose meshes are hidden) and posed from the survivor skeleton every frame, in the lobby and while a
        // guest runs round a live match; cleared, the CC4 look comes back.
        // Waits with GameFrames, not 'yield return null': that is one EDITOR tick here, and a batch editor ticks dozens of times per
        // game frame, so what LateUpdate does may not have happened yet.
        [UnityTest]
        public IEnumerator ACreatorCharacterPlaysTheSurvivor()
        {
            string path = SlopCharacters.PlayerCharacterPath;
            string before = File.Exists(path) ? File.ReadAllText(path) : null;
            var recipe = SlopCharacters.Presets().First(r => r.bodyType == "Male" && r.outfit != null && r.outfit.Count > 0);
            SlopCharacters.SetPlayerCharacter(recipe);
            NetworkPlayerCharacter.LogCreatorLook = true;
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor; SessionController.Instance.preferredRole = PlayerRole.Survivor;
                var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7893, "NetworkTest");
                yield return Until(() => host.IsCompleted, "Host startup timed out"); Assert.IsTrue(host.Result.success, host.Result.errorMessage);
                yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
                var me = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
                yield return Until(() => me.CreatorSurvivorShown, "the player's creator character was not drawn");
                string packed = me.CreatorLook.Value.ToString();
                Assert.Greater(packed.Length, 0, "the character is shared");
                Assert.AreEqual(recipe.id, SlopCharacters.Unpack(packed).id, "other peers can unpack it");
                Debug.Log($"[CreatorSurvivorTest] '{recipe.displayName}' shared in {packed.Length} bytes; lobby role {me.Role.Value}, visual shown {me.survivorVisualRoot.activeInHierarchy}");
                var looks = me.survivorVisualRoot.GetComponent<SurvivorLooks>();
                if (me.survivorVisualRoot.activeInHierarchy)
                {
                    yield return Until(() => me.CreatorSurvivorShown.Retargeting, "retargeting did not start in the lobby");
                    Assert.IsTrue(looks.Active.lod0.All(r => !r.enabled), "the CC4 look is hidden");
                    yield return GameFrames(2);
                    AssertFollows(me.survivorVisualRoot, me.CreatorSurvivorShown, "lobby");
                }

                // In a live match: a running guest's survivor body drives a creator character (the same path as a player's).
                var bot = match.SpawnBotSurvivorServer();
                me.SetLobbyReadyRpc(true);
                CloseHidingSpots();
                match.RequestAdvanceRoundOrEndServerRpc(); yield return GameFrames(1); match.RequestAdvanceRoundOrEndServerRpc(); yield return GameFrames(1);
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
                CloseHidingSpots(); // any the match added
                yield return Until(() => bot.survivorVisualRoot.activeInHierarchy, "the guest's body is not shown");
                var worn = CreatorSurvivor.Wear(bot.survivorVisualRoot, SlopCharacters.Presets().First(r => r.bodyType == "Female" && r.outfit != null && r.outfit.Count > 0));
                Assert.IsNotNull(worn);
                var motion = bot.GetComponent<SkeletalActionPresentation>().Motion;
                float until = Time.realtimeSinceStartup + 6f; float worst = 0; int frames = 0; var keys = new System.Collections.Generic.HashSet<string>();
                while (Time.realtimeSinceStartup < until)
                {
                    yield return GameFrames(1);
                    if (!bot.survivorVisualRoot.activeInHierarchy || !worn.Retargeting) continue;
                    worst = Mathf.Max(worst, HandGap(bot.survivorVisualRoot, worn)); frames++; keys.Add(motion?.CurrentKey ?? "none");
                }
                Debug.Log($"[CreatorSurvivorTest] guest in the match: {frames} frames, clips {string.Join(",", keys)}, worst hand gap {worst * 100:0} cm");
                Assert.Greater(frames, 10, "the guest was drawn");
                Assert.Less(worst, .2f, "the creator character's hands stay with the survivor's");
                // The game hides a body (fog culling, close camera, cutscenes) with forceRenderingOff on its meshes: the creator follows.
                var botLod = bot.survivorVisualRoot.GetComponent<SurvivorLooks>().Active.lod0;
                var was = botLod.Select(r => r.forceRenderingOff).ToArray();
                foreach (var r in botLod) r.forceRenderingOff = true;
                yield return GameFrames(1);
                Assert.IsFalse(worn.Drawn, "hidden with the survivor body");
                for (int i = 0; i < botLod.Length; i++) botLod[i].forceRenderingOff = was[i];
                yield return GameFrames(3);
                // (fog culling may hide a far guest on its own: the creator character follows whatever the game decided)
                bool gameShows = bot.survivorVisualRoot.activeInHierarchy && !botLod[0].forceRenderingOff;
                Debug.Log($"[CreatorSurvivorTest] after the hide: the game shows the guest {gameShows}, the creator character drawn {worn.Drawn}");
                Assert.AreEqual(gameShows, worn.Drawn, "drawn exactly when the survivor body is");
                var looksB = bot.survivorVisualRoot.GetComponent<SurvivorLooks>();
                string State() => $"look {looksB.Current}, lod0 enabled {string.Join("/", looksB.Active.lod0.Select(r => r.enabled))}, " +
                                   $"all looks enabled {looksB.looks.Sum(l => l.group.GetComponentsInChildren<Renderer>(true).Count(r => r.enabled))}";
                Debug.Log("[CreatorSurvivorTest] before Remove: " + State());
                worn.Remove();
                yield return Until(() => !worn, "the creator character was not destroyed", 5);
                Debug.Log($"[CreatorSurvivorTest] after Remove ({(worn ? "still there" : "gone")}): " + State());
                Assert.IsTrue(bot.survivorVisualRoot.GetComponent<SurvivorLooks>().Active.lod0.All(r => r.enabled), "the guest's CC4 look is back");

                // Cleared in the creator: the player's CC4 look comes back.
                var mine = me.CreatorSurvivorShown;
                SlopCharacters.ClearPlayerCharacter();
                Assert.IsNull(me.CreatorSurvivorShown ? me.CreatorSurvivorShown : null, "the player no longer wears it");
                yield return Until(() => !mine, "the creator character was not destroyed", 5);
                Assert.AreEqual(0, me.CreatorLook.Value.Length);
                Assert.IsTrue(looks.Active.lod0.All(r => r.enabled), "the CC4 look is back");
            }
            finally
            {
                NetworkPlayerCharacter.LogCreatorLook = false;
                if (before != null) File.WriteAllText(path, before); else if (File.Exists(path)) File.Delete(path);
            }
        }

        // The guest's AI may go straight into a hiding spot (its body is then hidden, and so is its creator character), but these
        // checks need to see it run.
        private static void CloseHidingSpots()
        {
            foreach (var spot in Object.FindObjectsByType<ProjectHollywood.Interaction.HidingSpotInteractable>(FindObjectsSortMode.None))
                spot.gameObject.SetActive(false);
        }

        private static float HandGap(GameObject visual, CreatorSurvivor creator)
        {
            var anim = creator.Character.GetComponent<Animator>();
            float worst = 0;
            foreach (var (h, bone) in new[] { (HumanBodyBones.LeftHand, "hand_l"), (HumanBodyBones.RightHand, "hand_r") })
            {
                var a = anim.GetBoneTransform(h); var b = visual.GetComponentsInChildren<Transform>(true).First(t => t.name == bone);
                worst = Mathf.Max(worst, (a.position - b.position).magnitude);
            }
            return worst;
        }

        private static void AssertFollows(GameObject visual, CreatorSurvivor creator, string where) =>
            Assert.Less(HandGap(visual, creator), .2f, $"{where}: the creator character's hands stay with the survivor's");
    }
}
#endif
