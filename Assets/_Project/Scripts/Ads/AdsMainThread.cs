using System;
using System.Collections.Concurrent;

namespace ProjectHollywood.Ads
{
    /// <summary>
    /// Hands work from the ad SDKs' threads to Unity's main thread. On Android the Google SDKs call back on Android's own
    /// threads, and InterstitialFlow, the menus and every Unity API they touch are main-thread only. The adapter posts each
    /// SDK callback here; PostMatchAds.Update drains it once a frame. Thread-safe; engine-free so the tests can drive it.
    /// </summary>
    public sealed class MainThreadQueue
    {
        private readonly ConcurrentQueue<Action> _queue = new ConcurrentQueue<Action>();

        /// <summary>A callback that threw (the rest still run).</summary>
        public event Action<Exception> Failed;

        public int Pending => _queue.Count;

        /// <summary>Drops everything queued (a new play session must not run the last one's callbacks).</summary>
        public void Clear() { while (_queue.TryDequeue(out _)) { } }

        /// <summary>From any thread.</summary>
        public void Post(Action action) { if (action != null) _queue.Enqueue(action); }

        /// <summary>
        /// On the main thread: runs what was queued, in order, at most <paramref name="max"/> (a callback that posts more
        /// can't keep a frame busy forever). Returns how many ran.
        /// </summary>
        public int Drain(int max = 64)
        {
            int ran = 0;
            while (ran < max && _queue.TryDequeue(out var action))
            {
                ran++;
                try { action(); }
                catch (Exception ex) { Failed?.Invoke(ex); }
            }
            return ran;
        }
    }

    public static class AdsMainThread
    {
        public static readonly MainThreadQueue Queue = new MainThreadQueue();
    }
}
