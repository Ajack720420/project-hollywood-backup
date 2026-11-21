using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Headless.Tests
{
    public sealed class QuickPlayFlowTests
    {
        private static PublicSessionListing Lobby(string id, int players = 1, bool coop = false, int capacity = 5)
            => new PublicSessionListing { Id = id, Name = id, Players = players, Capacity = capacity, AiHunter = coop };

        private sealed class Service
        {
            public readonly List<string> Calls = new List<string>();
            public List<PublicSessionListing> Listings = new List<PublicSessionListing>();
            public Func<Task<List<PublicSessionListing>>> Search;
            public Func<string, Task<SessionResult>> Join;
            public Func<Task<bool>> Shutdown;
            public Func<Task<SessionResult>> Host;

            public Task<SessionResult> Run(bool coop = false, CancellationToken cancellation = default)
                => NetQuickPlayFlow.RunAsync(coop,
                    () => { Calls.Add("search"); return Search != null ? Search() : Task.FromResult(Listings); },
                    listing => { Calls.Add("join:" + listing.Id); return Join != null ? Join(listing.Id) : Task.FromResult(SessionResult.Fail("Filled up.")); },
                    () => { Calls.Add("shutdown"); return Shutdown != null ? Shutdown() : Task.FromResult(true); },
                    () => { Calls.Add("host"); return Host != null ? Host() : Task.FromResult(SessionResult.Ok("NEW123")); },
                    cancellation);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task JoinsTheFullestLobbyForTheChosenOpponentAndKeepsTheJoinResult(bool coop)
        {
            var service = new Service
            {
                Listings = new List<PublicSessionListing>
                {
                    Lobby("other-mode", 4, !coop), Lobby("small", 1, coop), Lobby("fullest", 3, coop),
                },
                Join = id => Task.FromResult(SessionResult.Ok("JOIN12"))
            };
            var result = await service.Run(coop);
            Assert.IsTrue(result.success);
            Assert.AreEqual("JOIN12", result.joinCodeOrEndpoint);
            CollectionAssert.AreEqual(new[] { "search", "join:fullest" }, service.Calls);
        }

        [Test]
        public async Task EachRunSearchesAgainAndDoesNotReuseThePreviousResult()
        {
            var service = new Service { Listings = new List<PublicSessionListing> { Lobby("old") },
                Join = id => Task.FromResult(SessionResult.Ok(id)) };
            Assert.AreEqual("old", (await service.Run()).joinCodeOrEndpoint);
            service.Listings = new List<PublicSessionListing> { Lobby("new") };
            Assert.AreEqual("new", (await service.Run()).joinCodeOrEndpoint);
            CollectionAssert.AreEqual(new[] { "search", "join:old", "search", "join:new" }, service.Calls);
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task AnEmptyOrIncompatibleSearchHostsOnce(bool incompatible)
        {
            var service = new Service();
            if (incompatible) service.Listings.Add(Lobby("coop-only", 2, true));
            var result = await service.Run();
            Assert.IsTrue(result.success);
            Assert.AreEqual("NEW123", result.joinCodeOrEndpoint);
            CollectionAssert.AreEqual(new[] { "search", "host" }, service.Calls);
        }

        [Test]
        public void AFailedSearchNeverJoinsOrHosts()
        {
            var service = new Service { Search = () => Task.FromException<List<PublicSessionListing>>(new InvalidOperationException("Offline")) };
            var error = Assert.ThrowsAsync<InvalidOperationException>(async () => await service.Run());
            Assert.AreEqual("Offline", error.Message);
            CollectionAssert.AreEqual(new[] { "search" }, service.Calls);
        }

        [Test]
        public void AnUnexpectedJoinExceptionDoesNotCreateAnUnwantedHost()
        {
            var service = new Service { Listings = new List<PublicSessionListing> { Lobby("a") },
                Join = id => Task.FromException<SessionResult>(new InvalidOperationException("Service unavailable")) };
            Assert.ThrowsAsync<InvalidOperationException>(async () => await service.Run());
            CollectionAssert.AreEqual(new[] { "search", "join:a" }, service.Calls);
        }

        [Test]
        public async Task AFailedJoinMustFinishShutdownBeforeTheNextLobbyCanStart()
        {
            var closed = new TaskCompletionSource<bool>();
            var service = new Service { Listings = new List<PublicSessionListing> { Lobby("a", 3), Lobby("b", 2) },
                Shutdown = () => closed.Task,
                Join = id => Task.FromResult(id == "a" ? SessionResult.Fail("Full") : SessionResult.Ok("B12345")) };
            var operation = service.Run();
            Assert.IsFalse(operation.IsCompleted);
            CollectionAssert.AreEqual(new[] { "search", "join:a", "shutdown" }, service.Calls);
            closed.SetResult(true);
            Assert.IsTrue((await operation).success);
            CollectionAssert.AreEqual(new[] { "search", "join:a", "shutdown", "join:b" }, service.Calls);
        }

        [Test]
        public async Task TheLastFailedJoinMustFinishShutdownBeforeFallbackHosting()
        {
            var closed = new TaskCompletionSource<bool>();
            var service = new Service { Listings = new List<PublicSessionListing> { Lobby("a") }, Shutdown = () => closed.Task };
            var operation = service.Run();
            Assert.IsFalse(operation.IsCompleted);
            Assert.IsFalse(service.Calls.Contains("host"));
            closed.SetResult(true);
            Assert.IsTrue((await operation).success);
            CollectionAssert.AreEqual(new[] { "search", "join:a", "shutdown", "host" }, service.Calls);
        }

        [Test]
        public async Task AConnectionThatCannotCloseStopsFurtherJoinsAndHosting()
        {
            var service = new Service { Listings = new List<PublicSessionListing> { Lobby("a", 3), Lobby("b", 2) },
                Shutdown = () => Task.FromResult(false) };
            var result = await service.Run();
            Assert.IsFalse(result.success);
            StringAssert.Contains("still closing", result.errorMessage);
            CollectionAssert.AreEqual(new[] { "search", "join:a", "shutdown" }, service.Calls);
        }

        [Test]
        public async Task RetriesAtMostThreeDistinctValidLobbiesBeforeHosting()
        {
            var service = new Service { Listings = new List<PublicSessionListing>
            {
                Lobby("a", 4), Lobby("a", 4), Lobby("b", 3), Lobby("c", 2), Lobby("d", 1),
                Lobby("full", 5), Lobby("bad-capacity", 3, capacity: 0), Lobby("empty-host", 0),
                Lobby("negative", -1), Lobby("   ", 4), null,
            } };
            Assert.IsTrue((await service.Run()).success);
            CollectionAssert.AreEqual(new[] { "search", "join:a", "shutdown", "join:b", "shutdown", "join:c", "shutdown", "host" }, service.Calls);
        }

        [TestCase("search")]
        [TestCase("join")]
        [TestCase("shutdown")]
        [TestCase("host")]
        public async Task CancellationAtEveryAwaitPreventsAllFollowingSteps(string stage)
        {
            using (var cancel = new CancellationTokenSource())
            {
                var searched = new TaskCompletionSource<List<PublicSessionListing>>();
                var joined = new TaskCompletionSource<SessionResult>();
                var closed = new TaskCompletionSource<bool>();
                var hosted = new TaskCompletionSource<SessionResult>();
                var service = new Service { Listings = new List<PublicSessionListing> { Lobby("a") } };
                if (stage == "search") service.Search = () => searched.Task;
                if (stage == "join") service.Join = id => joined.Task;
                if (stage == "shutdown") service.Shutdown = () => closed.Task;
                if (stage == "host") service.Host = () => hosted.Task;
                var operation = service.Run(cancellation: cancel.Token);
                Assert.IsFalse(operation.IsCompleted);
                var callsBeforeCancel = service.Calls.ToArray();
                cancel.Cancel();
                searched.SetResult(service.Listings);
                joined.SetResult(SessionResult.Ok("LATE12"));
                closed.SetResult(true);
                hosted.SetResult(SessionResult.Ok("LATE34"));
                try { await operation; Assert.Fail("A cancelled search must not report a successful session."); }
                catch (OperationCanceledException) { }
                CollectionAssert.AreEqual(callsBeforeCancel, service.Calls);
            }
        }

        [Test]
        public void CancellationBeforeStartingDoesNotEvenSearch()
        {
            using (var cancel = new CancellationTokenSource())
            {
                cancel.Cancel();
                var service = new Service();
                Assert.ThrowsAsync<OperationCanceledException>(async () => await service.Run(cancellation: cancel.Token));
                Assert.IsEmpty(service.Calls);
            }
        }

        [Test]
        public async Task HostFailureIsReturnedWithoutAFalseSuccess()
        {
            var service = new Service { Host = () => Task.FromResult(SessionResult.Fail("No internet connection.")) };
            var result = await service.Run();
            Assert.IsFalse(result.success);
            Assert.AreEqual("No internet connection.", result.errorMessage);
            CollectionAssert.AreEqual(new[] { "search", "host" }, service.Calls);
        }
    }
}
