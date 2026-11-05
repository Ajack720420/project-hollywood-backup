using System;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Ads
{
    /// <summary>
    /// The free edition's between-match interstitial, on this phone only. Ads are local UI: no RPC, network variable or
    /// gameplay rule knows about them, the host never waits for one, and nothing is granted for watching.
    ///
    /// When an ad may show (AdOpportunityLedger, MOBILE_ADS.md):
    /// - A normally completed match whose result was recorded here earns one opportunity (repeats are ignored).
    /// - Solo: PLAY AGAIN on the results shows it before the rematch (this phone runs the whole match; nothing is live).
    /// - Solo or online: RETURN TO MAIN MENU from the results shows it once the menu is up and the session is closed.
    /// - Never: online PLAY REMATCH or a client waiting on results (peers depend on this phone), app launch, gameplay,
    ///   round transitions, death or spectating, leaving early, disconnects, the host ending the session, the hangout.
    /// Paid / ad-free builds never install this, so they never initialise or request anything.
    /// </summary>
    public sealed class PostMatchAds : MonoBehaviour, IAdPresentation
    {
        private static PostMatchAds _instance;

        private AdOpportunityLedger _ledger;
        private InterstitialFlow _flow;
        private IAdConsent _consent;
        private long _matchToken;
        private double _matchStartedAt = double.NaN;
        private MatchPhase _lastPhase = MatchPhase.WaitingForPlayers;
        private bool _audioWasPaused;
        private float _menuCheckAt = -1f;

        /// <summary>An ad covers the game (the pause menu stays shut; PlayerMenuUI asks).</summary>
        public static bool Showing => _instance != null && _instance._flow.Showing;
        /// <summary>A transition is waiting on an ad (results buttons stay disabled).</summary>
        public static bool Busy => _instance != null && _instance._flow.Busy;
        public static bool Installed => _instance != null;
        /// <summary>The player's region needs a way back to their ad privacy choices.</summary>
        public static bool PrivacyOptionsRequired => _instance != null && _instance._consent.PrivacyOptionsRequired;
        public static void ShowPrivacyOptions() { if (_instance != null) _instance._consent.ShowPrivacyOptions(null); }

        private static double Now => Time.realtimeSinceStartupAsDouble;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (_instance != null || Application.isBatchMode) return;
            if (!TryCreate(out var consent, out var backend, out string unit, out var cadence, out string why))
            {
                if (AdEditionRules.Current == AdEdition.FreeAds) Debug.Log("[Ads] No ads in this build: " + why);
                return;
            }
            var go = new GameObject("Post-match ads");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<PostMatchAds>();
            _instance.Setup(consent, backend, unit, cadence);
            Debug.Log("[Ads] Free edition: " + why);
        }

        private static bool TryCreate(out IAdConsent consent, out IInterstitialBackend backend, out string unit, out AdCadence cadence, out string why)
        {
            consent = null; backend = null; unit = null; cadence = new AdCadence();
#if UNITY_EDITOR
            if (EditorDemo)
            {
                consent = new FakeAdConsent();
                backend = new EditorDemoInterstitial();
                unit = "editor-demo";
                cadence.MinMatchSeconds = 0; cadence.CooldownSeconds = 0;
                why = "editor demo with a fake interstitial (ProjectHollywood > Ads)";
                return true;
            }
#endif
            bool development = Debug.isDebugBuild;
            var plan = AdEditionRules.Plan(AdEditionRules.Current, MobilePlatformRules.Current, development,
                AdEditionRules.AdMobCompiledIn, AdsProductionSettings.Current);
            why = plan.Reason;
            if (!plan.Enabled) return false;
#if PH_ADMOB && (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            consent = new UmpConsent(AdsProductionSettings.Current.TagForUnderAgeOfConsent);
            backend = new AdMobInterstitialBackend(AdsProductionSettings.Current);
            unit = plan.InterstitialUnitId;
            return true;
#else
            why = "no ad adapter for this platform";
            return false;
#endif
        }

#if UNITY_EDITOR
        private const string EditorDemoKey = "ProjectHollywood.Ads.EditorDemo";
        public static bool EditorDemo
        {
            get => UnityEditor.EditorPrefs.GetBool(EditorDemoKey, false);
            set => UnityEditor.EditorPrefs.SetBool(EditorDemoKey, value);
        }
#endif

        private void Setup(IAdConsent consent, IInterstitialBackend backend, string unit, AdCadence cadence)
        {
            _consent = consent;
            _ledger = new AdOpportunityLedger(cadence);
            _flow = new InterstitialFlow(consent, backend, this, cadence, () => Now, unit);
            _flow.Opened += () => _ledger.AdShown(Now);
            _flow.Ended += end => Debug.Log("[Ads] Interstitial: " + end);
            // Consent at start-up (Google's advice: every launch), so no form ever appears mid-transition. Not an ad.
            _flow.GatherConsent();
        }

        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnDestroy()
        {
            if (_instance != this) return;
            _flow?.Abandon();
            _instance = null;
        }

        // ------------------------------------------------------------------ hooks the game calls

        /// <summary>MatchResultRpc, after this player's result and progression were recorded.</summary>
        public static void ResultRecorded()
        {
            if (_instance == null) return;
            var match = MatchStateNetwork.Instance;
            bool hangout = match != null && match.IsHangout;
            double seconds = double.IsNaN(_instance._matchStartedAt) ? 0 : Now - _instance._matchStartedAt;
            var skip = _instance._ledger.RecordCompletedMatch(_instance._matchToken, seconds, hangout, SoloMatch.Active);
            if (skip == AdSkip.None) _instance._flow.Prepare();   // load while the results are up
            else if (skip != AdSkip.Stale) Debug.Log("[Ads] No ad for this match: " + skip);
        }

        /// <summary>
        /// PLAY AGAIN / PLAY REMATCH on the results. Runs <paramref name="rematch"/> now, or after a solo interstitial. A tap
        /// while an ad flow is already waiting does nothing (the first tap's rematch still happens once).
        /// </summary>
        public static void PlayAgain(Action rematch)
        {
            if (rematch == null) return;
            if (_instance == null) { rematch(); return; }
            if (_instance._flow.Busy) return;
            var moment = SoloMatch.Active ? AdMoment.SoloPlayAgain : AdMoment.OnlineResults;
            var skip = _instance._ledger.TryConsume(moment, Now, RemotePeers(), out _);
            if (skip != AdSkip.None || !_instance._flow.Run(rematch)) rematch();
        }

        /// <summary>RETURN TO MAIN MENU on the results: any ad waits for the menu, after the session has closed.</summary>
        public static void LeavingResults()
        {
            if (_instance == null) return;
            if (_instance._flow.Busy) _instance._flow.Abandon();
            _instance._ledger.LeftResultsVoluntarily(Now);
        }

        // ------------------------------------------------------------------ the match and the scenes

        private void Update()
        {
            _flow.Tick();
            var match = MatchStateNetwork.Instance;
            MatchPhase phase = match != null && match.IsSpawned ? match.Phase.Value : MatchPhase.WaitingForPlayers;
            if (phase != _lastPhase)
            {
                // A new match (or a rematch countdown): a fresh token, and any old opportunity is gone with play resuming.
                if (phase == MatchPhase.Countdown || (phase == MatchPhase.Playing && _lastPhase != MatchPhase.RoundTransition))
                {
                    _ledger.GameplayResumed();
                    if (_flow.Busy) _flow.Abandon();
                }
                if (phase == MatchPhase.Playing && _lastPhase != MatchPhase.RoundTransition)
                {
                    _matchToken++;
                    _matchStartedAt = Now;
                }
                _lastPhase = phase;
            }
            if (_menuCheckAt >= 0f && Time.unscaledTime >= _menuCheckAt)
            {
                _menuCheckAt = -1f;
                OfferAtMenu();
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            _lastPhase = MatchPhase.WaitingForPlayers;
            // Whatever was waiting belonged to the scene that just went away.
            if (_flow.Busy) _flow.Abandon();
            if (scene.name == "MainMenu") _menuCheckAt = Time.unscaledTime + .75f;   // once the menu has built itself
            else _menuCheckAt = -1f;
        }

        private void OfferAtMenu()
        {
            var network = NetworkManager.Singleton;
            bool sessionOpen = network != null && network.IsListening;
            var skip = sessionOpen ? AdSkip.PeersConnected : _ledger.TryConsume(AdMoment.MenuAfterLeavingResults, Now, 0, out _);
            if (skip == AdSkip.None) _flow.Run(() => { });
            else _ledger.ReachedMenuOtherwise();
        }

        private static int RemotePeers()
        {
            var network = NetworkManager.Singleton;
            if (network == null || !network.IsListening) return 0;
            if (!network.IsServer) return 1;   // a client always has a host on the other end
            int count = 0;
            foreach (ulong id in network.ConnectedClientsIds) if (id != NetworkManager.ServerClientId) count++;
            return count;
        }

        // ------------------------------------------------------------------ IAdPresentation

        void IAdPresentation.AdCovering()
        {
            _audioWasPaused = AudioListener.pause;
            AudioListener.pause = true;
            TouchControls.Reset();
        }

        void IAdPresentation.AdGone()
        {
            AudioListener.pause = _audioWasPaused;
            TouchControls.Reset();
        }

#if UNITY_EDITOR
        /// <summary>The editor demo's interstitial: a labelled full-screen card for three seconds. No SDK, no network.</summary>
        private sealed class EditorDemoInterstitial : IInterstitialBackend
        {
            private bool _ready;
            private GameObject _card;
            public bool Ready => _ready;
            public void Initialize(Action<bool> done) => done(true);
            public void Load(string unitId, Action<bool, string> done) { _ready = true; done(true, null); }

            public void Show(Action opened, Action<bool, string> closed)
            {
                _ready = false;
                _card = new GameObject("Editor demo interstitial");
                var canvas = _card.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 30000;
                var panel = ProjectHollywood.UI.UiFactory.CreatePanel(_card.transform, "Card", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0, 0, 0, .96f));
                ProjectHollywood.UI.UiFactory.CreateText(panel, "Label", "TEST INTERSTITIAL (EDITOR FAKE)\nNot a real ad. Closes in 3 seconds.", 28,
                    TextAnchor.MiddleCenter, Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                opened();
                _instance.StartCoroutine(CloseLater(closed));
            }

            private System.Collections.IEnumerator CloseLater(Action<bool, string> closed)
            {
                yield return new WaitForSecondsRealtime(3f);
                Discard();
                closed(true, null);
            }

            public void Discard()
            {
                _ready = false;
                if (_card != null) UnityEngine.Object.Destroy(_card);
                _card = null;
            }
        }
#endif
    }
}
