using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// One fresh search, up to three compatible joins, then a new host. The caller owns the connection lock
    /// for the whole operation. A search failure or cancellation must never turn into an unwanted host.
    /// </summary>
    public static class NetQuickPlayFlow
    {
        public const int MaxJoinAttempts = 3;

        public static async Task<SessionResult> RunAsync(bool aiHunter,
            Func<Task<List<PublicSessionListing>>> search,
            Func<PublicSessionListing, Task<SessionResult>> join,
            Func<Task<bool>> waitForShutdown,
            Func<Task<SessionResult>> host,
            CancellationToken cancellation = default)
        {
            cancellation.ThrowIfCancellationRequested();
            var listings = await search();
            cancellation.ThrowIfCancellationRequested();
            var ranked = NetQuickPlayRules.RankJoinable(listings, aiHunter);
            for (int i = 0; i < ranked.Count && i < MaxJoinAttempts; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var result = await join(ranked[i]);
                cancellation.ThrowIfCancellationRequested();
                if (result.success) return result;

                // The last failed join must finish shutting down too: the fallback host uses the same transport.
                bool stopped = await waitForShutdown();
                cancellation.ThrowIfCancellationRequested();
                if (!stopped) return SessionResult.Fail("The previous connection is still closing. Try Find a Match again in a moment.");
            }

            cancellation.ThrowIfCancellationRequested();
            var hosted = await host();
            cancellation.ThrowIfCancellationRequested();
            return hosted;
        }
    }
}
