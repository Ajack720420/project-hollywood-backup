#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Category("BotMatchCommandLine")]
        public IEnumerator CloudOwnerBotMatchRespectsTheCheckedTravelAllowance()
        {
            if (!HunterBotController.BotMatchRequested)
                Assert.Ignore("Run this fixture with Unity's -botMatch command-line argument.");
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 18881, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Owner bot-match host did not start");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance &&
                MatchStateNetwork.Instance.IsSpawned, "Owner bot-match host did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            hunter.GetComponent<HunterBotController>().enabled = false;
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Players.Count == 5, "Bot-match mode did not fill the survivor slots");
            foreach (var actor in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                if (actor.TryGetComponent<SurvivorTactics>(out var tactics)) tactics.enabled = false;
            hunter.SetLobbyReadyRpc(true);
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Owner bot-match did not begin");
            Assert.IsTrue(hunter.IsOwner && hunter.IsServer);
            Assert.IsFalse(hunter.IsBot.Value, "Automatic match mode controls the host's ordinary owner avatar");
            hunter.TeleportServer(new Vector3(0, .1f, -10), 0);
            Vector3 start = hunter.transform.position;
            hunter.SetBotInputServer(Vector2.right, 0, false, .25f);
            // Reproduce the catch-up steps of one slow decision frame without depending on
            // this PC's render rate or letting the ordinary owner-input timeout end the command.
            var tick = typeof(NetworkPlayerCharacter).GetMethod("TickServerMovement",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            for (int step = 0; step < 16; step++) tick.Invoke(hunter, new object[] { .02f });
            hunter.SetBotInputServer(Vector2.zero, 0, false);
            float travelled = Vector3.ProjectOnPlane(hunter.transform.position - start, Vector3.up).magnitude;
            Assert.That(travelled, Is.InRange(.20f, .30f),
                "The host hunter must stop after the checked 0.25 m, even across several physics steps");
        }
    }
}
#endif
