using System;

namespace ProjectHollywood.Ads
{
    public enum ConsentOutcome { Gathered, Error }

    /// <summary>
    /// The consent layer (Google's UMP in the AdMob adapter). CanRequestAds is asked live every time, never cached: the
    /// player can change their choice in the privacy options form at any point.
    /// </summary>
    public interface IAdConsent
    {
        /// <summary>Refresh consent info and show the consent form if this player needs one. Calls done once.</summary>
        void Gather(Action<ConsentOutcome> done);
        bool CanRequestAds { get; }
        /// <summary>The player's region requires a way to reopen the privacy choices (a menu entry).</summary>
        bool PrivacyOptionsRequired { get; }
        void ShowPrivacyOptions(Action done);
    }

    /// <summary>
    /// A full-screen interstitial ad network adapter. An interstitial may be a video or a static ad: the network decides,
    /// and nothing here promises video. It is not a rewarded ad: the player gets nothing for watching and nothing is held
    /// back for skipping. Callbacks may come late, twice or never; InterstitialFlow guards against all three.
    /// </summary>
    public interface IInterstitialBackend
    {
        void Initialize(Action<bool> done);
        void Load(string unitId, Action<bool, string> done);
        /// <summary>A loaded ad is held and can still be shown.</summary>
        bool Ready { get; }
        /// <summary>Shows the held ad: opened when it covers the screen, then closed(true) or closed(false, error) once.</summary>
        void Show(Action opened, Action<bool, string> closed);
        /// <summary>Drops the held ad and every callback subscription.</summary>
        void Discard();
    }

    /// <summary>What the game does around a full-screen ad (mute, input reset, pause-menu suppression, and back).</summary>
    public interface IAdPresentation
    {
        void AdCovering();
        void AdGone();
    }

    public enum FlowEnd { Shown, Skipped, NoConsent, InitFailed, LoadFailed, Timeout, ShowFailed, Abandoned }

    /// <summary>
    /// One interstitial at a time, from consent to close, with a continuation (what the button the player pressed does)
    /// that runs exactly once whatever happens: shown and closed, no consent, offline or no fill, initialisation failure,
    /// a timeout, a show failure, or a callback that never comes. Stale and repeated callbacks (from a step that already
    /// timed out or finished) are ignored by generation. Engine-free: the clock is passed in, and Tick drives timeouts.
    /// </summary>
    public sealed class InterstitialFlow
    {
        private enum Step { Idle, Gathering, Initializing, Loading, Showing }

        private readonly IAdConsent _consent;
        private readonly IInterstitialBackend _backend;
        private readonly IAdPresentation _presentation;
        private readonly AdCadence _cadence;
        private readonly Func<double> _clock;
        private readonly string _unitId;

        private Step _step = Step.Idle;
        private int _generation;
        private bool _consentGathered, _initialized, _covering;
        private int _loadAttempts;
        private double _deadline = double.PositiveInfinity;
        private Action _continuation;

        public InterstitialFlow(IAdConsent consent, IInterstitialBackend backend, IAdPresentation presentation,
            AdCadence cadence, Func<double> clock, string unitId)
        {
            _consent = consent ?? throw new ArgumentNullException(nameof(consent));
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
            _presentation = presentation;
            _cadence = cadence ?? new AdCadence();
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _unitId = unitId ?? "";
        }

        /// <summary>A continuation is waiting (buttons stay disabled until it runs).</summary>
        public bool Busy => _continuation != null || _step == Step.Showing;
        /// <summary>An ad covers the game right now.</summary>
        public bool Showing => _step == Step.Showing;
        public FlowEnd LastEnd { get; private set; } = FlowEnd.Skipped;
        /// <summary>Called when an ad actually opened (the ledger counts it).</summary>
        public event Action Opened;
        /// <summary>Called once per Run, with how it ended.</summary>
        public event Action<FlowEnd> Ended;

        /// <summary>
        /// Consent first, once per run of the app (at start-up, never in the middle of a transition). Safe to call again.
        /// </summary>
        public void GatherConsent()
        {
            if (_consentGathered || _step != Step.Idle) return;
            int generation = ++_generation;
            _step = Step.Gathering;
            void Done(ConsentOutcome _)
            {
                if (generation != _generation || _step != Step.Gathering) return;
                _consentGathered = true;   // gathered (or failed); CanRequestAds is asked live from here on
                _step = Step.Idle;
                if (_continuation != null) Advance();
            }
            try { _consent.Gather(Done); }
            catch (Exception) { Done(ConsentOutcome.Error); }
        }

        /// <summary>Load ahead while the results are up, so a later Run shows at once. Never shows anything.</summary>
        public void Prepare()
        {
            if (_step != Step.Idle || _backend.Ready || _continuation != null) return;
            if (!_consentGathered) { GatherConsent(); return; }
            if (!_consent.CanRequestAds) return;
            _loadAttempts = 0;
            Advance();
        }

        /// <summary>
        /// Show an interstitial, then run <paramref name="continuation"/>. False (and the continuation is not taken) if a
        /// flow is already waiting: a second tap of the same button does nothing, and the first one's continuation still runs.
        /// </summary>
        public bool Run(Action continuation)
        {
            if (continuation == null) throw new ArgumentNullException(nameof(continuation));
            if (Busy) return false;
            _continuation = continuation;
            _loadAttempts = 0;
            _deadline = _clock() + _cadence.LoadTimeoutSeconds;
            if (_step == Step.Idle) Advance();
            return true;
        }

        /// <summary>Drives timeouts. Call every frame (unscaled real time).</summary>
        public void Tick()
        {
            double now = _clock();
            if (_step == Step.Showing)
            {
                if (now >= _deadline) Finish(FlowEnd.Timeout);
                return;
            }
            if (_continuation != null && now >= _deadline) Finish(FlowEnd.Timeout);
        }

        /// <summary>
        /// The game moved on by itself (scene change, disconnect, gameplay resumed): stop, put audio and input back, and drop
        /// the continuation (what it would have done no longer applies). Late callbacks are ignored.
        /// </summary>
        public void Abandon()
        {
            if (_step == Step.Idle && _continuation == null && !_covering) return;
            bool running = _continuation != null || _step == Step.Showing;
            _continuation = null;
            Finish(FlowEnd.Abandoned, running);
        }

        private void Advance()
        {
            if (!_consentGathered)
            {
                if (_step == Step.Idle) GatherConsent();
                return;   // Gather's callback comes back here
            }
            if (!_consent.CanRequestAds) { Finish(FlowEnd.NoConsent); return; }
            if (!_initialized) { Initialize(); return; }
            if (_backend.Ready) { if (_continuation != null) Show(); else _step = Step.Idle; return; }
            Load();
        }

        private void Initialize()
        {
            int generation = ++_generation;
            _step = Step.Initializing;
            void Done(bool ok)
            {
                if (generation != _generation || _step != Step.Initializing) return;
                _step = Step.Idle;
                if (!ok) { Finish(FlowEnd.InitFailed); return; }
                _initialized = true;
                Advance();
            }
            try { _backend.Initialize(Done); }
            catch (Exception) { Done(false); }
        }

        private void Load()
        {
            int generation = ++_generation;
            _step = Step.Loading;
            _loadAttempts++;
            void Done(bool ok, string error)
            {
                if (generation != _generation || _step != Step.Loading) return;
                _step = Step.Idle;
                if (ok) { if (_continuation != null) Show(); return; }
                int attempts = _cadence.MaxLoadAttempts < 1 ? 1 : _cadence.MaxLoadAttempts;
                if (_loadAttempts < attempts && _consent.CanRequestAds) { Load(); return; }
                Finish(FlowEnd.LoadFailed);
            }
            try { _backend.Load(_unitId, Done); }
            catch (Exception ex) { Done(false, ex.Message); }
        }

        private void Show()
        {
            // Consent can change between loading and now (the privacy options form): ask again.
            if (!_consent.CanRequestAds || !_backend.Ready) { Finish(_backend.Ready ? FlowEnd.NoConsent : FlowEnd.LoadFailed); return; }
            int generation = ++_generation;
            _step = Step.Showing;
            _deadline = _clock() + _cadence.MaxShowSeconds;
            _covering = true;
            _presentation?.AdCovering();
            bool opened = false;
            void Open()
            {
                if (generation != _generation || _step != Step.Showing || opened) return;
                opened = true;
                Opened?.Invoke();
            }
            void Closed(bool ok, string error)
            {
                if (generation != _generation || _step != Step.Showing) return;
                Finish(ok ? FlowEnd.Shown : FlowEnd.ShowFailed);
            }
            try { _backend.Show(Open, Closed); }
            catch (Exception ex) { Closed(false, ex.Message); }
        }

        private void Finish(FlowEnd end, bool? running = null)
        {
            ++_generation;   // every callback still out there is stale now
            bool hadRun = running ?? (_continuation != null || _step == Step.Showing);
            // A used, failed, timed-out or abandoned ad is never shown later. No consent / no start-up: nothing is held.
            if (end != FlowEnd.NoConsent && end != FlowEnd.InitFailed) _backend.Discard();
            _step = Step.Idle;
            _deadline = double.PositiveInfinity;
            if (_covering) { _covering = false; _presentation?.AdGone(); }
            var continuation = _continuation;
            _continuation = null;
            if (!hadRun) return;   // a Prepare that failed: nobody was waiting
            LastEnd = end;
            Ended?.Invoke(end);
            continuation?.Invoke();
        }
    }
}
