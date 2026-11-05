using System;
using System.Collections.Generic;

namespace ProjectHollywood.Ads
{
    /// <summary>
    /// A scripted consent layer for tests and the editor, in the same stages as UMP: Refresh, LoadForm, the form's Show,
    /// and the privacy options. Each stage answers at once or holds its callback (Respond / FormLoadResponds /
    /// FormResponds / OptionsResponds = false) for the test to deliver late, twice or never. FormsShown counts only real
    /// presentations (the form's Show), FormLoads the loads.
    /// </summary>
    public sealed class FakeAdConsent : IAdConsent
    {
        public bool Respond = true, FormLoadResponds = true, FormLoadOk = true, FormResponds = true, OptionsResponds = true;
        public bool Allow = true;
        public bool OptionsRequired;
        /// <summary>What the refreshed information says: the form is needed (until it has been answered).</summary>
        public bool NeedsForm;
        /// <summary>Allow becomes this once the form is answered (true: the player agreed).</summary>
        public bool AllowAfterForm = true;
        public ConsentOutcome Outcome = ConsentOutcome.Gathered;
        public int RefreshCalls { get; private set; }
        public int FormLoads { get; private set; }
        public int FormsShown { get; private set; }
        public int OptionsShown { get; private set; }
        public int GatherCalls => RefreshCalls;
        private Action<ConsentOutcome> _pending;
        private Action<IConsentFormHandle> _pendingLoad;
        private Action _pendingForm, _pendingOptions;

        public bool CanRequestAds => Allow;
        public bool FormRequired => NeedsForm;
        public bool PrivacyOptionsRequired => OptionsRequired;

        public void Refresh(Action<ConsentOutcome> done)
        {
            RefreshCalls++;
            if (Respond) done(Outcome); else _pending = done;
        }

        /// <summary>Delivers the held refresh answer (again, if called twice: a duplicate callback).</summary>
        public void Complete() => _pending?.Invoke(Outcome);

        public void LoadForm(Action<IConsentFormHandle> done)
        {
            FormLoads++;
            if (FormLoadResponds) done(FormLoadOk ? new Form(this) : null); else _pendingLoad = done;
        }

        /// <summary>Delivers the held form load (again, if called twice).</summary>
        public void CompleteFormLoad(bool ok = true) => _pendingLoad?.Invoke(ok ? new Form(this) : null);

        public void CompleteForm() { var form = _pendingForm; _pendingForm = null; form?.Invoke(); }

        public void ShowPrivacyOptions(Action done)
        {
            OptionsShown++;
            if (OptionsResponds) done?.Invoke(); else _pendingOptions = done;
        }

        public void CompleteOptions() { var options = _pendingOptions; _pendingOptions = null; options?.Invoke(); }

        private sealed class Form : IConsentFormHandle
        {
            private readonly FakeAdConsent _owner;
            public Form(FakeAdConsent owner) { _owner = owner; }

            public void Show(Action done)
            {
                _owner.FormsShown++;
                void Answer() { _owner.NeedsForm = false; _owner.Allow = _owner.AllowAfterForm; done?.Invoke(); }
                if (_owner.FormResponds) Answer(); else _owner._pendingForm = Answer;
            }
        }
    }

    public enum FakeLoad { Fill, NoFill, Offline, Hold }
    public enum FakeShow { OpenAndClose, Fail, OpenAndHold }

    /// <summary>
    /// A deterministic interstitial network. Each Load takes the next scripted result (Fill once the script runs out);
    /// Hold keeps the callback for the test to deliver later. Records every call, never touches a real SDK or the network.
    /// </summary>
    public sealed class FakeInterstitialBackend : IInterstitialBackend
    {
        public bool InitOk = true, InitResponds = true;
        public readonly Queue<FakeLoad> Loads = new Queue<FakeLoad>();
        public FakeShow ShowResult = FakeShow.OpenAndClose;
        public int InitCalls, LoadCalls, ShowCalls, DiscardCalls;
        public string LastUnit;
        private bool _ready;
        private int _generation;
        private readonly List<Action<bool, string>> _heldLoads = new List<Action<bool, string>>();
        private Action<bool> _heldInit;
        private Action _heldOpen;
        private Action<bool, string> _heldClose;

        public bool Ready => _ready;

        public void Initialize(Action<bool> done)
        {
            InitCalls++;
            if (InitResponds) done(InitOk); else _heldInit = done;
        }

        public void Load(string unitId, Action<bool, string> done)
        {
            LoadCalls++; LastUnit = unitId;
            var result = Loads.Count > 0 ? Loads.Dequeue() : FakeLoad.Fill;
            int generation = _generation;
            switch (result)
            {
                case FakeLoad.Fill: _ready = true; done(true, null); break;
                case FakeLoad.NoFill: done(false, "No fill."); break;
                case FakeLoad.Offline: done(false, "Network error."); break;
                case FakeLoad.Hold:
                    // Like a real SDK: an ad that arrives after Discard is thrown away, not kept for later.
                    _heldLoads.Add((ok, error) => { if (ok && generation == _generation) _ready = true; done(ok, error); });
                    break;
            }
        }

        public void Show(Action opened, Action<bool, string> closed)
        {
            ShowCalls++;
            if (!_ready) { closed(false, "Ad not ready."); return; }
            _ready = false;
            switch (ShowResult)
            {
                case FakeShow.OpenAndClose: opened(); closed(true, null); break;
                case FakeShow.Fail: closed(false, "Show failed."); break;
                case FakeShow.OpenAndHold: opened(); _heldOpen = opened; _heldClose = closed; break;
            }
        }

        public void Discard() { DiscardCalls++; _ready = false; _generation++; }

        public void CompleteInit(bool ok) => _heldInit?.Invoke(ok);
        /// <summary>Answers the oldest held load (or the one at <paramref name="index"/>, oldest first).</summary>
        public void CompleteLoad(bool ok, int index = 0)
        {
            if (index >= _heldLoads.Count) return;
            var load = _heldLoads[index];
            _heldLoads.RemoveAt(index);
            load(ok, ok ? null : "Late failure.");
        }
        public void CompleteShow(bool ok) => _heldClose?.Invoke(ok, ok ? null : "Late failure.");
        public void RepeatOpened() => _heldOpen?.Invoke();
    }

    /// <summary>Counts presentation calls (tests check that every cover has exactly one restore).</summary>
    public sealed class RecordingAdPresentation : IAdPresentation
    {
        public int Covered, Restored;
        public bool Covering => Covered > Restored;
        public void AdCovering() => Covered++;
        public void AdGone() => Restored++;
    }
}
