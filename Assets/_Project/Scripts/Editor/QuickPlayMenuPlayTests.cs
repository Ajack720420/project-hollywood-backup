#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        private sealed class ControlledMatchmaking : MpsSessionService
        {
            public readonly TaskCompletionSource<List<PublicSessionListing>> Search = new TaskCompletionSource<List<PublicSessionListing>>();
            public readonly TaskCompletionSource<SessionResult> Join = new TaskCompletionSource<SessionResult>();
            public readonly TaskCompletionSource<SessionResult> Host = new TaskCompletionSource<SessionResult>();
            public int Searches, Joins, Hosts, Capacity;
            public string JoinedId;

            public override Task<List<PublicSessionListing>> BrowsePublicAsync() { Searches++; return Search.Task; }
            public override Task<SessionResult> JoinPublicAsync(string id) { Joins++; JoinedId = id; return Join.Task; }
            public override Task<SessionResult> HostSessionAsync(string address, ushort port, int maxPlayers)
            { Hosts++; Capacity = maxPlayers; return Host.Task; }

            public void CompletePending()
            {
                Search.TrySetResult(new List<PublicSessionListing>());
                Join.TrySetResult(SessionResult.Fail("Test finished."));
                Host.TrySetResult(SessionResult.Fail("Test finished."));
            }
        }

        private static readonly BindingFlags MatchmakingPrivate = BindingFlags.Instance | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator QuickPlayKeepsOneConnectionLockAndBypassesTheBrowserCooldown()
        {
            var session = SessionController.Instance;
            var field = typeof(SessionController).GetField("_mpsService", MatchmakingPrivate);
            var original = field.GetValue(session);
            var service = new ControlledMatchmaking();
            field.SetValue(session, service);
            try
            {
                typeof(SessionController).GetField("_nextPublicSearch", MatchmakingPrivate).SetValue(session, float.MaxValue);
                session.PublicSessions.Add(new PublicSessionListing { Id = "stale", Players = 4, Capacity = 5, AiHunter = true });
                var operation = session.QuickPlayAsync("NetworkTest", true);
                Assert.AreEqual(1, service.Searches, "Find a Match always gets fresh results, even just after REFRESH.");
                Assert.IsEmpty(session.PublicSessions);
                Assert.IsTrue(session.IsSessionBusy);
                Assert.IsTrue(session.IsFindingMatch);
                yield return Until(() => GameObject.Find("CancelReconnectButton") != null, "Cancel Search button did not become visible.");
                Assert.AreEqual("CANCEL SEARCH", GameObject.Find("CancelReconnectButton").GetComponentInChildren<Text>().text);

                var duplicate = session.QuickPlayAsync("Mansion");
                var host = session.StartRelayHostAsync("Mansion");
                Assert.IsTrue(duplicate.IsCompleted && !duplicate.Result.success);
                Assert.IsTrue(host.IsCompleted && !host.Result.success);
                Assert.AreEqual(1, service.Searches);
                Assert.AreEqual(0, service.Hosts);

                service.Search.SetResult(new List<PublicSessionListing>
                {
                    new PublicSessionListing { Id = "fresh", Name = "Fresh co-op", Players = 2, Capacity = 4, AiHunter = true },
                    new PublicSessionListing { Id = "other-mode", Name = "Player Diddy", Players = 4, Capacity = 5 },
                });
                yield return Until(() => service.Joins == 1, "Fresh lobby was not joined.");
                Assert.AreEqual("fresh", service.JoinedId);
                Assert.IsTrue(session.IsSessionBusy);
                Assert.IsTrue(session.IsFindingMatch);
                service.Join.SetResult(SessionResult.Fail("Lobby filled up."));
                yield return Until(() => service.Hosts == 1, "Fallback host was not started.");
                Assert.IsTrue(session.IsSessionBusy, "The lock is held while fallback hosting is pending.");
                Assert.IsTrue(session.HostAiHunter);
                Assert.AreEqual(session.config.maxPlayers - 1, service.Capacity);
                Assert.AreEqual("NetworkTest", session.selectedGameplayScene);
                service.Host.SetResult(SessionResult.Ok("FRESH1"));
                yield return Until(() => operation.IsCompleted, "Find a Match did not finish.");
                Assert.IsTrue(operation.Result.success, operation.Result.errorMessage);
                Assert.IsFalse(session.IsSessionBusy);
                Assert.IsFalse(session.IsFindingMatch);
            }
            finally
            {
                if (session.IsFindingMatch) session.LeaveSessionAndReturnToMenu();
                service.CompletePending();
                field.SetValue(session, original);
            }
        }

        [UnityTest]
        public IEnumerator CancelSearchButtonIgnoresALateSearchReplyAndAllowsANewAttempt()
        {
            var session = SessionController.Instance;
            var field = typeof(SessionController).GetField("_mpsService", MatchmakingPrivate);
            var original = field.GetValue(session);
            var service = new ControlledMatchmaking();
            field.SetValue(session, service);
            try
            {
                var operation = session.QuickPlayAsync("NetworkTest");
                yield return Until(() => GameObject.Find("CancelReconnectButton") != null, "Cancel Search button did not become visible.");
                var cancel = GameObject.Find("CancelReconnectButton").GetComponent<Button>();
                Assert.IsTrue(cancel.interactable);
                cancel.onClick.Invoke();
                Assert.IsFalse((session.StartRelayHostAsync("NetworkTest")).Result.success, "Leaving still owns the connection lock.");
                yield return Until(() => !(bool)typeof(SessionController).GetField("_leavingSession", MatchmakingPrivate).GetValue(session), "Cancel did not close the session.");
                Assert.IsTrue(session.IsSessionBusy, "The pending search still owns the lock.");
                // A late failure is as stale as a late success: neither may overwrite the cancellation or create a host.
                service.Search.SetException(new System.InvalidOperationException("Late service failure"));
                yield return Until(() => operation.IsCompleted, "Cancelled search did not settle.");
                Assert.IsFalse(operation.Result.success);
                StringAssert.Contains("cancelled", operation.Result.errorMessage);
                StringAssert.Contains("cancelled", session.LastStatusMessage);
                Assert.AreEqual(0, service.Joins);
                Assert.AreEqual(0, service.Hosts);
                Assert.IsFalse(session.IsSessionBusy);
                Assert.IsFalse(session.IsFindingMatch);

                service = new ControlledMatchmaking(); field.SetValue(session, service);
                var next = session.QuickPlayAsync("NetworkTest");
                Assert.AreEqual(1, service.Searches, "A new search is allowed immediately after cancellation.");
                service.Search.SetResult(new List<PublicSessionListing>());
                yield return Until(() => service.Hosts == 1, "A fresh search did not reach hosting.");
                service.Host.SetResult(SessionResult.Ok("AGAIN1"));
                yield return Until(() => next.IsCompleted, "Fresh search did not finish.");
                Assert.IsTrue(next.Result.success, next.Result.errorMessage);
                Assert.IsFalse(session.IsSessionBusy);
            }
            finally
            {
                if (session.IsFindingMatch) session.LeaveSessionAndReturnToMenu();
                service.CompletePending();
                field.SetValue(session, original);
            }
        }

        [UnityTest]
        public IEnumerator FailedMatchSearchClearsOldLobbiesWithoutHostingAndReleasesTheLock()
        {
            var session = SessionController.Instance;
            var field = typeof(SessionController).GetField("_mpsService", MatchmakingPrivate);
            var original = field.GetValue(session);
            var service = new ControlledMatchmaking();
            field.SetValue(session, service);
            try
            {
                session.PublicSessions.Add(new PublicSessionListing { Id = "stale", Players = 2, Capacity = 5 });
                var operation = session.QuickPlayAsync("NetworkTest");
                service.Search.SetException(new System.InvalidOperationException("No internet connection."));
                yield return Until(() => operation.IsCompleted, "Failed search did not finish.");
                Assert.IsFalse(operation.Result.success);
                StringAssert.Contains("No internet connection", session.LastStatusMessage);
                Assert.IsEmpty(session.PublicSessions);
                Assert.AreEqual(0, service.Joins);
                Assert.AreEqual(0, service.Hosts);
                Assert.IsFalse(session.IsSessionBusy);
                Assert.IsFalse(session.IsFindingMatch);
            }
            finally { service.CompletePending(); field.SetValue(session, original); }
        }

        [UnityTest]
        public IEnumerator LateLobbyRefreshRespectsNavigationAndFailedQuickJoinRemovesOldButtons()
        {
            var session = SessionController.Instance;
            var menu = Object.FindAnyObjectByType<MainMenuUI>();
            var field = typeof(SessionController).GetField("_mpsService", MatchmakingPrivate);
            var original = field.GetValue(session);
            var service = new ControlledMatchmaking();
            field.SetValue(session, service);
            void Menu(string method, params object[] args)
                => typeof(MainMenuUI).GetMethod(method, MatchmakingPrivate).Invoke(menu, args);
            var page = (RectTransform)typeof(MainMenuUI).GetField("_page", MatchmakingPrivate).GetValue(menu);
            try
            {
                Menu("ShowPage", "join");
                Menu("OnFindPublic");
                Assert.AreEqual(1, service.Searches);
                Menu("ClosePage");
                service.Search.SetResult(new List<PublicSessionListing>
                {
                    new PublicSessionListing { Id = "old", Name = "Old lobby", Players = 2, Capacity = 5 },
                });
                yield return Until(() => !session.IsSessionBusy, "Lobby refresh did not finish.");
                yield return null;
                Assert.IsFalse(page.gameObject.activeSelf, "A late refresh must not reopen the page the player closed.");

                Menu("ShowPage", "host");
                Menu("ShowPublicBrowser");
                Assert.IsNotNull(GameObject.Find("PublicLobby_0"));
                service = new ControlledMatchmaking(); field.SetValue(session, service);
                GameObject.Find("QuickJoinButton").GetComponent<Button>().onClick.Invoke();
                Assert.AreEqual(1, service.Searches);
                service.Search.SetException(new System.InvalidOperationException("No internet connection."));
                yield return Until(() => !session.IsSessionBusy && GameObject.Find("PublicLobby_0") == null,
                    "Failed quick join left a stale lobby button behind.");
                Assert.IsTrue(page.gameObject.activeSelf, "The browser stays open with the empty result.");
                Assert.IsEmpty(session.PublicSessions);
                Assert.AreEqual(0, service.Joins);
                Assert.AreEqual(0, service.Hosts);
            }
            finally
            {
                if (session.IsFindingMatch) session.LeaveSessionAndReturnToMenu();
                service.CompletePending();
                field.SetValue(session, original);
            }
        }
    }
}
#endif
