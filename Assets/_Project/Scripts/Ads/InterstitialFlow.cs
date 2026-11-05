using System;

namespace ProjectHollywood.Ads
{
    public enum ConsentOutcome { Gathered, Error }

    /// <summary>
    /// The consent layer (Google's UMP in the AdMob adapter), in two steps so the game decides when UI may appear:
    /// Refresh only asks for the player's consent information (no UI), and ShowFormIfRequired presents the consent form,
    /// which InterstitialFlow only does in a safe menu context. CanRequestAds is asked live every time, never cached.
    /// </summary>
    public interface IAdConsent
    {
        /// <summary>Update the consent information. No UI. Calls done once (perhaps late, perhaps never).</summary>
        void Refresh(Action<ConsentOutcome> done);
        /// <summary>The refreshed information says this player must see the consent form before ads.</summary>
        bool FormRequired { get; }
        /// <summary>Present the consent form if it is still required. Full-screen native UI. Calls done once.</summary>
        void ShowFormIfRequired(Action<ConsentOutcome> done);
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

    public enum FlowEnd { Shown, Skipped, NoConsent, InitFailed, LoadFailed, Timeout, ShowFailed, Abandoned, NotEligible }

    /// <summary>
    /// One interstitial at a time, from consent to close, with a continuation (what the button the player pressed does)
    /// that runs exactly once whatever happens: shown and closed, no consent, offline or no fill, initialisation failure,
    /// a timeout, a show failure, a callback that never comes, or the moment no longer being safe. Stale and repeated
    /// callbacks (from a step that already timed out or finished) are ignored by generation. Engine-free: the clock is
    /// passed in, and Tick drives timeouts.
    ///
    /// Native UI only ever appears when the caller's predicate says so at that instant: each Run carries its own
    /// "may an ad cover the screen now?" check, asked on every Tick while waiting and again immediately before Show, and
    /// the consent form appears only when the consent predicate allows (a safe menu, no session). A load that finishes
    /// after the player started hosting or joining therefore never puts an ad over the new game.
    /// </summary>
    public sealed class InterstitialFlow
    {
        private enum Step { Idle, Initializing, Loading, Showing }
        // Consent runs on its own track and generation, so an ad run ending never orphans a consent callback.
        private enum ConsentStep { Idle, Refreshing, Form }

        private readonly IAdConsent _consent;
        private readonly IInterstitialBackend _backend;
        private readonly IAdPresentation _presentation;
        private readonly AdCadence _cadence;
        private readonly Func<double> _clock;
        private readonly Func<bool> _consentFormAllowed;
        private readonly string _unitId;

        private Step _step = Step.Idle;
        private ConsentStep _consentStep = ConsentStep.Idle;
        private int _generation, _consentGeneration;
        private bool _refreshed, _formHandled, _initialized, _covering;
        private int _loadAttempts, _refreshAttempts;
        private double _deadline = double.PositiveInfinity, _refreshDeadline = double.PositiveInfinity;
        private Action _continuation;
        private Func<bool> _mayPresent;

        /// <param name="consentFormAllowed">May the consent form appear right now (a safe menu, no session)? Null: never.</param>
        public InterstitialFlow(IAdConsent consent, IInterstitialBackend backend, IAdPresentation presentation,
            AdCadence cadence, Func<double> clock, string unitId, Func<bool> consentFormAllowed = null)
        {
            _consent = consent ?? throw new ArgumentNullException(nameof(consent));
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
            _presentation = presentation;
            _cadence = cadence ?? new AdCadence();
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _unitId = unitId ?? "";
            _consentFormAllowed = consentFormAllowed;
        }

        /// <summary>A continuation is waiting (buttons stay disabled until it runs).</summary>
        public bool Busy => _continuation != null || _step == Step.Showing;
        /// <summary>An ad covers the game right now.</summary>
        public bool Showing => _step == Step.Showing;
        /// <summary>The consent form is up (only ever at a safe menu).</summary>
        public bool ConsentFormShowing => _consentStep == ConsentStep.Form;
        public FlowEnd LastEnd { get; private set; } = FlowEnd.Skipped;
        /// <summary>Called when an ad actually opened (the ledger counts it).</summary>
        public event Action Opened;
        /// <summary>Called once per Run, with how it ended.</summary>
        public event Action<FlowEnd> Ended;

        /// <summary>
        /// Refresh consent information, without UI, at start-up (Google advises every launch). Bounded attempts per run of
        /// the app, each with a timeout; an unanswered or failed refresh leaves the player on the no-ad path. When the
        /// answer arrives, the form is presented only if the consent predicate allows it at that moment.
        /// </summary>
        public void GatherConsent()
        {
            if (_refreshed || _consentStep != ConsentStep.Idle || _refreshAttempts >= _cadence.MaxConsentRefreshes) return;
            _refreshAttempts++;
            int generation = ++_consentGeneration;
            _consentStep = ConsentStep.Refreshing;
            _refreshDeadline = _clock() + _cadence.ConsentTimeoutSeconds;
            void Done(ConsentOutcome _)
            {
                if (generation != _consentGeneration || _consentStep != ConsentStep.Refreshing) return;
                _refreshed = true;   // refreshed (or failed); CanRequestAds is asked live from here on
                _consentStep = ConsentStep.Idle;
                _refreshDeadline = double.PositiveInfinity;
                TryPresentConsentForm();
                if (_continuation != null && _step == Step.Idle) Advance();
            }
            try { _consent.Refresh(Done); }
            catch (Exception) { Done(ConsentOutcome.Error); }
        }

        /// <summary>
        /// Present the consent form if the refreshed information requires it, nothing else is in progress, and the
        /// consent predicate allows UI right now. Safe to call often (PostMatchAds calls it when the menu is idle).
        /// </summary>
        public void TryPresentConsentForm()
        {
            if (!_refreshed || _formHandled || _consentStep != ConsentStep.Idle || _step != Step.Idle || _continuation != null) return;
            // No predicate means never: the form is native full-screen UI and needs a caller that knows the menu is safe.
            if (_consentFormAllowed == null || !SafeFormRequired() || !Allowed(_consentFormAllowed)) return;
            int generation = ++_consentGeneration;
            _consentStep = ConsentStep.Form;
            void Done(ConsentOutcome _)
            {
                if (generation != _consentGeneration || _consentStep != ConsentStep.Form) return;
                _formHandled = true;
                _consentStep = ConsentStep.Idle;
            }
            try { _consent.ShowFormIfRequired(Done); }
            catch (Exception) { Done(ConsentOutcome.Error); }
        }

        /// <summary>Load ahead while the results are up, so a later Run shows at once. Never shows anything.</summary>
        public void Prepare()
        {
            if (_step != Step.Idle || _backend.Ready || _continuation != null) return;
            if (!_refreshed) { GatherConsent(); return; }
            if (!_consent.CanRequestAds || _consentStep != ConsentStep.Idle) return;
            _loadAttempts = 0;
            Advance();
        }

        /// <summary>
        /// Show an interstitial, then run <paramref name="continuation"/>. <paramref name="mayPresent"/> is asked on every
        /// Tick while waiting and immediately before the ad covers the screen; once it says no, the run ends at once
        /// (NotEligible) and the continuation runs. False (and the continuation is not taken) if a flow is already waiting:
        /// a second tap does nothing, and the first one's continuation still runs.
        /// </summary>
        public bool Run(Action continuation, Func<bool> mayPresent = null)
        {
            if (continuation == null) throw new ArgumentNullException(nameof(continuation));
            if (Busy) return false;
            _continuation = continuation;
            _mayPresent = mayPresent;
            _loadAttempts = 0;
            _deadline = _clock() + _cadence.LoadTimeoutSeconds;
            if (!Allowed(_mayPresent)) { Finish(FlowEnd.NotEligible); return true; }
            if (_step == Step.Idle) Advance();
            return true;
        }

        /// <summary>Drives timeouts and the eligibility check. Call every frame (unscaled real time).</summary>
        public void Tick()
        {
            double now = _clock();
            if (_step == Step.Showing)
            {
                if (now >= _deadline) Finish(FlowEnd.Timeout);
                return;
            }
            if (_consentStep == ConsentStep.Refreshing && now >= _refreshDeadline)
            {
                // Consent never answered: stay unresolved (no ads) and stop waiting; a later safe moment may try again.
                ++_consentGeneration;
                _consentStep = ConsentStep.Idle;
                _refreshDeadline = double.PositiveInfinity;
            }
            if (_continuation == null) return;
            if (!Allowed(_mayPresent)) { Finish(FlowEnd.NotEligible); return; }
            if (now >= _deadline) { Finish(FlowEnd.Timeout); return; }
            if (_step == Step.Idle) Advance();   // e.g. after a consent timeout: carry on to NoConsent without waiting
        }

        /// <summary>
        /// The game moved on by itself (a new session, a scene change, a disconnect, gameplay resumed): stop, put audio and
        /// input back, and drop the continuation (what it would have done no longer applies). Late callbacks are ignored.
        /// </summary>
        public void Abandon()
        {
            if (_continuation == null && !_covering && _step == Step.Idle) return;
            bool running = _continuation != null || _step == Step.Showing;
            _continuation = null;
            Finish(FlowEnd.Abandoned, running);
        }

        private void Advance()
        {
            if (!_refreshed)
            {
                if (_consentStep == ConsentStep.Idle) GatherConsent();
                // Out of refresh attempts: no ads. A refresh in flight: its answer (or Tick's deadline) decides.
                if (!_refreshed && _consentStep == ConsentStep.Idle) Finish(FlowEnd.NoConsent);
                return;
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
            // The last word before native UI covers the game: is this moment still safe (no new session, same menu or
            // results), and does consent still allow ads (the privacy options form may have changed it)?
            if (!Allowed(_mayPresent) || _consentStep == ConsentStep.Form) { Finish(FlowEnd.NotEligible); return; }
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
            // A used, failed, timed-out, abandoned or no-longer-eligible ad is never shown later. No consent / no start-up:
            // nothing is held. Consent (its own track) is left to finish on its own.
            if (end != FlowEnd.NoConsent && end != FlowEnd.InitFailed) _backend.Discard();
            _step = Step.Idle;
            _deadline = double.PositiveInfinity;
            _mayPresent = null;
            if (_covering) { _covering = false; _presentation?.AdGone(); }
            var continuation = _continuation;
            _continuation = null;
            if (!hadRun) return;   // a Prepare that failed or was dropped: nobody was waiting
            LastEnd = end;
            Ended?.Invoke(end);
            continuation?.Invoke();
        }

        private bool SafeFormRequired()
        {
            try { return _consent.FormRequired; } catch (Exception) { return false; }
        }

        // A missing predicate allows (Prepare, tests); a predicate that throws does not.
        private static bool Allowed(Func<bool> predicate)
        {
            if (predicate == null) return true;
            try { return predicate(); } catch (Exception) { return false; }
        }
    }
}
