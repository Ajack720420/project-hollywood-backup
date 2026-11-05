namespace ProjectHollywood.Ads
{
    /// <summary>How often the free edition may show a between-match interstitial. Every number is a tuning knob.</summary>
    public sealed class AdCadence
    {
        /// <summary>Matches shorter than this (a quick wipe, a test round) never earn an ad.</summary>
        public double MinMatchSeconds = 150;
        /// <summary>An ad at most every Nth qualifying match (1 = after each).</summary>
        public int MatchesPerAd = 1;
        /// <summary>At least this long between two ads, whatever the match count says.</summary>
        public double CooldownSeconds = 240;
        /// <summary>At most this many ads per run of the app.</summary>
        public int MaxPerSession = 6;
        /// <summary>How long a transition waits for consent, start-up and loading before it carries on without an ad.</summary>
        public double LoadTimeoutSeconds = 6;
        /// <summary>Load attempts per opportunity (the first plus bounded retries), all inside LoadTimeoutSeconds.</summary>
        public int MaxLoadAttempts = 2;
        /// <summary>If an ad never reports closing, the game takes itself back after this long.</summary>
        public double MaxShowSeconds = 150;
        /// <summary>How long one consent refresh (no UI) may take before the player stays on the no-ad path.</summary>
        public double ConsentTimeoutSeconds = 10;
        /// <summary>Consent refreshes per run of the app (start-up, then at most this many retries at later safe moments).</summary>
        public int MaxConsentRefreshes = 3;
        /// <summary>How long the consent form may take to load before the attempt is dropped (it is never shown late).</summary>
        public double ConsentFormLoadSeconds = 8;
        /// <summary>Consent form loads per run of the app.</summary>
        public int MaxConsentFormLoads = 3;
        /// <summary>
        /// Native consent UI (the form, the privacy options) that never reports closing stops being waited for after this,
        /// so sessions are never blocked indefinitely.
        /// </summary>
        public double ConsentUiMaxSeconds = 120;
        /// <summary>A "leave to menu" opportunity must reach the menu within this long, or it's dropped.</summary>
        public double MenuArrivalSeconds = 30;
    }

    /// <summary>Where the game is when it asks for an ad.</summary>
    public enum AdMoment
    {
        /// <summary>PLAY AGAIN on a solo match's results: the only player is this phone (bots on a local host).</summary>
        SoloPlayAgain,
        /// <summary>The main menu, reached by RETURN TO MAIN MENU from results (solo or online): no session, no peers.</summary>
        MenuAfterLeavingResults,
        /// <summary>PLAY REMATCH by an online host, or a client on results: never (peers are waiting on this phone).</summary>
        OnlineResults,
    }

    public enum AdSkip
    {
        None, NoOpportunity, TooShort, Cadence, Cooldown, SessionCap, Hangout, PeersConnected, OnlineMatch, Stale,
    }

    /// <summary>
    /// One between-match ad opportunity per normally completed match, and when it may be used. A match's result arriving
    /// (the host's MatchResultRpc, after this player's progression was recorded) stores an opportunity under that match's
    /// token; repeats for the same token are ignored. The opportunity is consumed at most once, only at a safe moment
    /// (AdMoment), and is dropped when gameplay resumes or the player leaves any other way (a disconnect, the host ending
    /// it). Pure and engine-free: the clock is passed in.
    /// </summary>
    public sealed class AdOpportunityLedger
    {
        private readonly AdCadence _cadence;
        private long _pendingToken = -1, _lastRecordedToken = -1, _lastConsumedToken = -1;
        private bool _pendingSolo;
        private double _leftResultsAt = double.NaN;
        private int _qualifying, _shown;
        private double _lastShownAt = double.NegativeInfinity;

        public AdOpportunityLedger(AdCadence cadence) { _cadence = cadence ?? new AdCadence(); }

        public bool HasPending => _pendingToken >= 0;
        public long PendingToken => _pendingToken;
        public int ShownThisSession => _shown;

        /// <summary>
        /// A match finished normally and its result was recorded here. Returns the reason it earns no ad, or None when an
        /// opportunity is now pending. A second call for the same token (a repeated RPC or Results event) changes nothing.
        /// </summary>
        public AdSkip RecordCompletedMatch(long token, double matchSeconds, bool hangout, bool solo)
        {
            if (token < 0 || token == _lastRecordedToken) return AdSkip.Stale;
            _lastRecordedToken = token;
            _pendingToken = -1; _leftResultsAt = double.NaN;
            if (hangout) return AdSkip.Hangout;
            if (!(matchSeconds >= _cadence.MinMatchSeconds)) return AdSkip.TooShort;
            _qualifying++;
            int every = _cadence.MatchesPerAd < 1 ? 1 : _cadence.MatchesPerAd;
            if (_qualifying % every != 0) return AdSkip.Cadence;
            _pendingToken = token; _pendingSolo = solo;
            return AdSkip.None;
        }

        /// <summary>A rematch countdown or a new match started: an ad never follows the player back into play.</summary>
        public void GameplayResumed() { _pendingToken = -1; _leftResultsAt = double.NaN; }

        /// <summary>RETURN TO MAIN MENU from results: the opportunity waits for the menu (the session is closed by then).</summary>
        public void LeftResultsVoluntarily(double now) { if (HasPending) _leftResultsAt = now; }

        /// <summary>The menu came up some other way (disconnect, host ended it, a failed join): nothing is shown.</summary>
        public void ReachedMenuOtherwise() { _pendingToken = -1; _leftResultsAt = double.NaN; }

        /// <summary>
        /// RETURN TO MAIN MENU was pressed and the menu may still be settling: a guest's menu loads as soon as its connection
        /// closes, while leaving the internet session can take a few more seconds. Worth waiting for an idle menu (within
        /// MenuArrivalSeconds) rather than dropping the opportunity at the first look.
        /// </summary>
        public bool AwaitingMenu(double now) => HasPending && !double.IsNaN(_leftResultsAt) && now - _leftResultsAt <= _cadence.MenuArrivalSeconds;

        /// <summary>
        /// May an ad be shown now? On None the opportunity is consumed (token returned) and can't be used again.
        /// </summary>
        public AdSkip TryConsume(AdMoment moment, double now, int remotePeers, out long token)
        {
            token = -1;
            if (!HasPending) return AdSkip.NoOpportunity;
            switch (moment)
            {
                case AdMoment.OnlineResults:
                    return AdSkip.OnlineMatch;
                case AdMoment.SoloPlayAgain:
                    if (!_pendingSolo) return AdSkip.OnlineMatch;
                    if (remotePeers > 0) return AdSkip.PeersConnected;
                    break;
                case AdMoment.MenuAfterLeavingResults:
                    if (double.IsNaN(_leftResultsAt)) return AdSkip.NoOpportunity;
                    if (remotePeers > 0) return AdSkip.PeersConnected;
                    if (now - _leftResultsAt > _cadence.MenuArrivalSeconds) { ReachedMenuOtherwise(); return AdSkip.Stale; }
                    break;
            }
            if (_pendingToken == _lastConsumedToken) { _pendingToken = -1; return AdSkip.Stale; }
            if (_shown >= _cadence.MaxPerSession) return Drop(AdSkip.SessionCap);
            if (now - _lastShownAt < _cadence.CooldownSeconds) return Drop(AdSkip.Cooldown);
            token = _pendingToken;
            _lastConsumedToken = token;
            _pendingToken = -1; _leftResultsAt = double.NaN;
            return AdSkip.None;
        }

        /// <summary>An ad actually opened (counts against the cap and starts the cooldown). No-fill and errors don't count.</summary>
        public void AdShown(double now) { _shown++; _lastShownAt = now; }

        private AdSkip Drop(AdSkip why) { _pendingToken = -1; _leftResultsAt = double.NaN; return why; }
    }
}
