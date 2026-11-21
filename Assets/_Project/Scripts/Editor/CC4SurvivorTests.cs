#if UNITY_EDITOR
using ProjectHollywood.UI;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Motion;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public class CC4SurvivorTests
    {
        static readonly string[] Packs = { "CC4MalikRetailStaff", "CC4Nia", "CC4IceSpice" };
        static readonly string[] DiddyOnlyClips = { "kick_door" };

        static GameObject Visual() => (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CC4Survivors.VisualPath));

        [Test]
        public void TheSharedVisualCarriesTheRosterWithLodsAndSockets()
        {
            var go = Visual();
            try
            {
                var looks = go.GetComponent<SurvivorLooks>();
                Assert.IsNotNull(looks); Assert.AreEqual(SurvivorCharacters.Count, looks.Count);
                CollectionAssert.AreEqual(SurvivorCharacters.Keys, looks.looks.Select(l => l.key));
                foreach (var look in looks.looks)
                {
                    Assert.IsNotEmpty(look.lod0, look.key); Assert.IsNotEmpty(look.lod1, look.key); Assert.IsNotEmpty(look.lod2, look.key);
                    var rendererNames = look.group.GetComponentsInChildren<Renderer>(true).Select(r => r.name).ToArray();
                    if (rendererNames.Any(n => n.ToLowerInvariant().Contains("pants") || n.ToLowerInvariant().Contains("jeans") || n.ToLowerInvariant().Contains("shorts")))
                        Assert.IsFalse(rendererNames.Any(n => n.EndsWith("_Boxers", System.StringComparison.OrdinalIgnoreCase) || n.EndsWith("_Underwear_Bottoms", System.StringComparison.OrdinalIgnoreCase)), look.key + " has underwear clipping through trousers");
                    if (rendererNames.Any(n => n.IndexOf("T_shirts", System.StringComparison.OrdinalIgnoreCase) >= 0))
                        Assert.IsFalse(rendererNames.Any(n => n.EndsWith("_Bra", System.StringComparison.OrdinalIgnoreCase)), look.key + " has a bra clipping through a shirt");
                    foreach (var r in look.lod0.Concat(look.lod1).Concat(look.lod2))
                    {
                        Assert.IsTrue(((SkinnedMeshRenderer)r).bones.All(b => b && b.IsChildOf(go.transform)), $"{look.key} renderer bound outside the shared skeleton");
                        Assert.IsTrue(r.sharedMaterials.All(m => m), $"{look.key} has a missing material");
                    }
                }
                var names = go.GetComponentsInChildren<Transform>(true).Select(t => t.name).ToList();
                foreach (var socket in new[] { "grip_r", "grip_l", "head_socket", "pelvis", "spine_01", "hand_r", "head" })
                    Assert.AreEqual(1, names.Count(n => n == socket), socket + " should exist exactly once");
                Assert.IsNotNull(go.GetComponent<LODGroup>());
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ShowingALookSwapsMeshesAndProportions()
        {
            var go = Visual();
            try
            {
                var looks = go.GetComponent<SurvivorLooks>();
                var head = go.GetComponentsInChildren<Transform>(true).First(t => t.name == "head");
                float Height(int i) { looks.Apply(i, true); return head.position.y; }
                float malik = Height(0), ice = Height(2);
                Assert.Greater(malik, ice + .1f, "Malik stands taller than Ice Spice");
                looks.Apply(1);
                for (int i = 0; i < looks.Count; i++) Assert.AreEqual(i == 1, looks.looks[i].group.activeSelf);
                Assert.AreEqual("CC4Nia", looks.PackName);
                Assert.AreEqual(looks.looks[1].lod0[0], go.GetComponent<LODGroup>().GetLODs()[0].renderers[0]);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void PicksAreFirstComeFirstServedAndBotsFillTheRest()
        {
            CollectionAssert.AreEqual(new[] { 3, 0, 1, 2 }, SurvivorCharacters.Assign(new[] { 3, -1, -1, -1 }));
            CollectionAssert.AreEqual(new[] { 2, 0, 1 }, SurvivorCharacters.Assign(new[] { 2, 2, -1 }), "second asker of a taken character gets the first free one");
            CollectionAssert.AreEqual(new[] { 1, 3, 0, 2 }, SurvivorCharacters.Assign(new[] { 1, 3, -1, -1 }));
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 }, SurvivorCharacters.Assign(new[] { -1, -1, -1, -1, -1 }));
            CollectionAssert.AreEqual(SurvivorCharacters.Names, SoloRules.GuestBotNames, "bots go by the characters, no made-up names");
            // Unlocks are saved by key: the keys must name the looks the survivor body is built from, in the same order.
            CollectionAssert.DoesNotContain(SurvivorCharacters.Keys, "MalikShopper");
        }

        [TestCaseSource(nameof(Packs))]
        public void EachCharacterHasACompletePackThatBindsAndStands(string name)
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Resources/Motion/" + name + "Pack.bytes");
            Assert.IsNotNull(asset, name + " pack missing");
            var pack = MotionPack.FromBytes(asset.bytes);
            var survivor = MotionPack.FromBytes(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Resources/Motion/SurvivorPack.bytes").bytes);
            // The shared survivor bake also carries clips only Diddy plays (DoorBracePresenter's kick on his own body).
            var guestClips = survivor.clips.Keys.Where(k => !DiddyOnlyClips.Contains(k)).ToList();
            CollectionAssert.IsSubsetOf(guestClips, pack.clips.Keys.ToList(), "every survivor clip is baked for " + name);
            var go = Visual();
            try
            {
                var looks = go.GetComponent<SurvivorLooks>();
                looks.Apply(System.Array.IndexOf(Packs, name), true);
                var binding = MotionRigBinding.Bind(go, pack);
                Assert.IsNotNull(binding, "pack bones all exist on the shared skeleton");
                var b = go.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
                // Ankles stand as high as the character's own rest pose has them (heels lift Nia's).
                float restAnkle = Mathf.Min(b["foot_l"].position.y, b["foot_r"].position.y);
                binding.ApplyClip(pack.Get("idle"), 0);
                Assert.Greater(b["head"].position.y - b["pelvis"].position.y, .45f);
                Assert.AreEqual(restAnkle, Mathf.Min(b["foot_l"].position.y, b["foot_r"].position.y), .06f, "feet on the floor in idle");
                binding.ApplyClip(pack.Get("death_back"), pack.Get("death_back").duration - .05f);
                Assert.Less(b["head"].position.y - b["pelvis"].position.y, .35f, "death pose collapses");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        // A hosted match: every guest wears a different CC4 character, keeps its textures (no wardrobe repaint), is
        // animated from that character's own pack and holds the bat by the grip socket.
        [UnityTest]
        public IEnumerator EveryGuestWearsADifferentCharacter()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor; SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7899, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out"); Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance; hunter.SetLobbyReadyRpc(true);
            var guests = Enumerable.Range(0, 3).Select(_ => match.SpawnBotSurvivorServer()).ToList();
            foreach (var g in guests) { Assert.IsNotNull(g); g.GetComponent<SurvivorTactics>().enabled = false; }
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null; match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            yield return null;
            CollectionAssert.AllItemsAreUnique(guests.Select(g => g.SurvivorLook.Value), "each guest gets their own character");
            foreach (var g in guests) Assert.AreEqual(SurvivorCharacters.Name(g.SurvivorLook.Value), g.PlayerNameNet.Value.ToString(), "bots go by their character");
            foreach (var g in guests)
            {
                var looks = g.survivorVisualRoot.GetComponent<SurvivorLooks>();
                Assert.IsNotNull(looks);
                Assert.AreEqual(g.SurvivorLook.Value % looks.Count, looks.Current, "the shown character follows the replicated choice");
                var renderer = looks.Active.lod0[0];
                Assert.IsTrue(renderer.gameObject.activeInHierarchy);
                StringAssert.StartsWith(looks.Active.key + "_LOD0", renderer.sharedMaterial.name, "textured material kept (no wardrobe repaint)");
                var motion = g.GetComponent<SkeletalActionPresentation>().Motion;
                Assert.IsNotNull(motion);
                yield return Until(() => motion.CurrentKey == "idle", $"{g.SurvivorLookName} should idle from its pack, got {motion.CurrentKey}");
                var arsenal = g.GetComponent<ProjectHollywood.Gameplay.YNArsenalPresentation>();
                var hand = (Transform)typeof(ProjectHollywood.Gameplay.YNArsenalPresentation).GetField("_hand", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(arsenal);
                Assert.AreEqual("grip_r", hand.name, "held items use the grip socket");
            }
            // The host can hand out a different look mid-match; every peer follows.
            var first = guests[0]; int before = first.SurvivorLook.Value;
            first.SetSurvivorLookServer(3);
            yield return null;
            Assert.AreEqual(3, first.survivorVisualRoot.GetComponent<SurvivorLooks>().Current);
            yield return Until(() => first.GetComponent<SkeletalActionPresentation>().Motion.CurrentKey == "idle", "re-bound pack should idle");
            first.SetSurvivorLookServer(before);
        }

        // In the lobby a player's saved pick (Ice Spice) is theirs; switching to a character a bot has takes it over and the
        // bot moves on and is renamed. Once the match is running picks are locked. (The solo test covers playing the pick.)
        [UnityTest]
        public IEnumerator APlayerPlaysTheCharacterTheyPick()
        {
            int saved = SurvivorCharacters.Preferred;
            PlayerProgress.UseStore(MemoryProgressStore.WithEveryCharacter());   // about picking, not unlocking
            try
            {
                int ice = SurvivorCharacters.IndexOf("IceSpice");
                SurvivorCharacters.Preferred = ice;
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor; SessionController.Instance.preferredRole = PlayerRole.Survivor;
                var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7898, "NetworkTest");
                yield return Until(() => host.IsCompleted, "Host startup timed out"); Assert.IsTrue(host.Result.success, host.Result.errorMessage);
                yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
                var me = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
                var bots = Enumerable.Range(0, 3).Select(_ => match.SpawnBotSurvivorServer()).ToList();
                foreach (var b in bots) { Assert.IsNotNull(b); b.GetComponent<SurvivorTactics>().enabled = false; }
                yield return null;
                Assert.AreEqual(ice, me.SurvivorLook.Value, "the saved pick (Ice Spice) is asked for on spawn");
                CollectionAssert.AreEquivalent(new[] { "Malik (Retail)", "Nia Long", "Aubree" }, bots.Select(b => b.PlayerNameNet.Value.ToString()));

                // Browse a real 3D preview, then explicitly lock in Malik (Retail), whom a bot was playing.
                var malik = bots.First(b => b.SurvivorLook.Value == 0);
                GameObject.Find("LobbyCharacterButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                yield return null;
                Assert.IsTrue(SurvivorSelectionUI.IsOpen);
                SurvivorSelectionUI.Instance.Preview(0);
                Assert.AreEqual(ice, SurvivorCharacters.Preferred, "previewing has not changed the saved pick");
                SurvivorSelectionUI.Instance.Confirm();
                yield return Until(() => !SurvivorSelectionUI.IsOpen, "Character confirmation did not finish");
                yield return null; yield return null;
                Assert.AreEqual(0, SurvivorCharacters.Preferred, "the new pick is remembered");
                Assert.AreEqual(0, me.SurvivorLook.Value, "a person's pick beats a bot's");
                Assert.AreNotEqual(0, malik.SurvivorLook.Value);
                Assert.AreEqual(SurvivorCharacters.Name(malik.SurvivorLook.Value), malik.PlayerNameNet.Value.ToString());
                CollectionAssert.AllItemsAreUnique(bots.Select(b => b.SurvivorLook.Value).Append(me.SurvivorLook.Value));
                float settle = Time.realtimeSinceStartup + .4f;
                while (Time.realtimeSinceStartup < settle) yield return null;
                StringAssert.Contains("Survivor: Malik (Retail)\n", GameObject.Find("LobbyInfo").GetComponent<UnityEngine.UI.Text>().text);
                // Diddy goes round the lobby (DiddyRotationRules): the only person here is up next, and the banner says so.
                Assert.AreEqual(me.SessionClientId, match.NextDiddy.Value, "the only person online is up next as Diddy");
                Assert.AreEqual(DiddyRotationRules.NextIsYou, GameObject.Find("RoleBannerText").GetComponent<UnityEngine.UI.Text>().text);
                // The join code is shown big in the lobby, for reading out to friends (not buried in the info lines).
                StringAssert.StartsWith("SAME WI-FI  ", GameObject.Find("LobbyJoinCode").GetComponent<UnityEngine.UI.Text>().text);
                CaptureMenu("lobby_character", "GameplayHudCanvas");

                // The only person online hunts; the three bot guests then take the first three characters.
                me.SetLobbyReadyRpc(true);
                match.RequestAdvanceRoundOrEndServerRpc(); yield return null; match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
                yield return null;
                CollectionAssert.AreEquivalent(new[] { "Malik (Retail)", "Nia Long", "Ice Spice" }, bots.Select(b => b.PlayerNameNet.Value.ToString()));
                foreach (var b in bots) Assert.AreEqual(SurvivorCharacters.Name(b.SurvivorLook.Value), b.PlayerNameNet.Value.ToString());
                me.RequestSurvivorCharacterRpc(2);
                yield return null; yield return null;
                Assert.AreEqual(0, me.WantedSurvivorLookServer, "no changing character mid-match");
            }
            finally { SurvivorCharacters.Preferred = saved; PlayerProgress.UseStore(null); }
        }
    }
}
#endif
