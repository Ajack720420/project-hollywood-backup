using System.Collections.Generic;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Runs Vivox voice (NetVivoxVoiceService, ported from Tales of a YN) for the current match: picks the match's
    /// channels from MatchStateNetwork.VoiceChannelId, feeds in the local player's state for proximity routing,
    /// and draws a small voice line plus "speaking" tags over players you can actually hear. Client-side only;
    /// voice never touches gameplay state.
    /// </summary>
    public sealed class VoiceChatDirector : MonoBehaviour, IVoiceSessionHost
    {
        public static VoiceChatDirector Instance { get; private set; }
        public NetVivoxVoiceService Voice { get; private set; }

        private string _channelSeed, _displayName;
        private bool _wasActive, _tripHadRemoteHuman;
        private Text _status;
        private readonly List<Text> _tags = new List<Text>();
        private string _toast; private float _toastUntil;
        private bool _applicationFocused = true, _applicationPaused;

        public static void Attach(GameObject host)
        {
            // Not in batch/CI runs (tests would sign anonymous accounts into the cloud project) or headless servers.
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if (!host.GetComponent<VoiceChatDirector>()) host.AddComponent<VoiceChatDirector>();
        }

        private void Awake()
        {
            Instance = this;
            Voice = new NetVivoxVoiceService(this);
            _applicationFocused = Application.isFocused;
            UpdateApplicationVoice();
            var canvasGo = new GameObject("Voice chat HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 4;
            var scaler = canvasGo.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            ProjectHollywood.UI.UiScale.Apply(scaler, new Vector2(1280, 720)); scaler.matchWidthOrHeight = .5f;
            // Bottom right on desktop; touch screens keep their thumb buttons there, so the line goes under the round timer.
            bool touch = ProjectHollywood.Player.TouchControls.Enabled;
            _status = UiFactory.CreateText(canvasGo.transform, "Voice status", "", 12, touch ? TextAnchor.UpperCenter : TextAnchor.LowerRight,
                new Color(.8f, .95f, .85f), touch ? new Vector2(.3f, .845f) : new Vector2(.6f, .155f), touch ? new Vector2(.7f, .885f) : new Vector2(.985f, .2f),
                Vector2.zero, Vector2.zero);
            for (int i = 0; i < 5; i++)
            {
                var tag = UiFactory.CreateText(canvasGo.transform, "Speaking tag", "", 13, TextAnchor.MiddleCenter, new Color(.45f, 1f, .5f),
                    new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-90, -12), new Vector2(90, 12));
                tag.gameObject.SetActive(false); _tags.Add(tag);
            }
            foreach (var graphic in canvasGo.GetComponentsInChildren<Graphic>()) graphic.raycastTarget = false;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Voice?.LeaveSession();
        }

        private void OnApplicationFocus(bool focused)
        {
            _applicationFocused = focused;
            UpdateApplicationVoice();
        }

        private void OnApplicationPause(bool paused)
        {
            _applicationPaused = paused;
            UpdateApplicationVoice();
        }

        private void UpdateApplicationVoice()
        {
            if (!Application.isMobilePlatform) return;
            bool active = _applicationFocused && !_applicationPaused;
            // A latched TALK button must not reopen the mic when returning from a call or another app.
            if (!active) TouchControls.Reset();
            Voice?.SetApplicationActive(active);
        }

        public bool SessionActive
        {
            get
            {
                var network = NetworkManager.Singleton; var match = MatchStateNetwork.Instance;
                return network != null && (network.IsClient || network.IsServer) && match != null && match.IsSpawned && !match.VoiceChannelId.Value.IsEmpty;
            }
        }

        public void Toast(string message) { _toast = message; _toastUntil = Time.unscaledTime + 4f; }

        private void Update()
        {
            bool active = SessionActive;
            // An open-world trip (WorldTripRules): for a few seconds there is no match object while the next scene loads, and
            // the party arrives on the same channel. Stay on the line instead of leaving and rejoining it.
            bool tripHold = !active && _wasActive && ProjectHollywood.UI.LoadingScreen.TripLoading &&
                NetworkManager.Singleton != null && (NetworkManager.Singleton.IsServer || NetworkManager.Singleton.IsConnectedClient);
            if (active)
            {
                var match = MatchStateNetwork.Instance; var local = NetworkPlayerCharacter.LocalPlayer;
                _tripHadRemoteHuman = HasRemoteHumanPlayer();
                Voice.SetRemoteHumanPresent(_tripHadRemoteHuman);
                string seed = "ph-" + match.VoiceChannelId.Value;
                string name = JoinTicket.CleanName(local != null ? local.PlayerNameNet.Value.ToString() : SessionController.Instance?.localPlayerName);
                if (seed != _channelSeed || name != _displayName) { _channelSeed = seed; _displayName = name; Voice.SetSessionChannel(seed, name); }
                if (local != null && local.IsSpawned && local.IsOwner)
                    local.VoiceNeedsGroupFallback.Value = Voice.DesiredEnabled && Voice.IsConnected && !Voice.ProximityAvailable;
                // Keep the whole room reachable when any connected voice peer could only join the group channel.
                bool playing = !NetworkPlayerCharacter.RoomNeedsGroupVoice &&
                    ProjectHollywood.Gameplay.HangoutRules.RoundVoice(match.Phase.Value == MatchPhase.Playing, match.HangoutMode.Value);
                bool alive = local != null && local.IsAlive.Value;
                bool spectator = local == null || local.Role.Value == PlayerRole.Spectator;
                Voice.SetRouting(VoiceRoutingRules.UseProximity(playing, alive, spectator), VoiceRoutingRules.MuteGroupOutput(playing, alive, spectator), local != null ? local.gameObject : null);
            }
            else
            {
                if (!tripHold) _tripHadRemoteHuman = false;
                Voice.SetRemoteHumanPresent(_tripHadRemoteHuman);
            }
            if (!active && _wasActive && !tripHold)
            {
                Voice.LeaveSession(); _channelSeed = _displayName = null;
            }
            _wasActive = active || tripHold;
            Voice.UpdateRuntime();
            Present(active);
        }

        private static bool HasRemoteHumanPlayer()
        {
            var network = NetworkManager.Singleton;
            if (network != null && network.IsServer && network.ConnectedClientsIds.Count > 1) return true;
            var match = MatchStateNetwork.Instance;
            if (match != null && match.IsSpawned)
            {
                int rosterHumans = 0;
                foreach (var player in match.Players)
                {
                    if (!player.isBot && player.isConnected && ++rosterHumans > 1) return true;
                }
            }
            var local = NetworkPlayerCharacter.LocalPlayer;
            int actorHumans = 0;
            foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
            {
                if (actor == null || !actor.IsSpawned || actor.IsBot.Value || actor.IsRecoveryProxy.Value) continue;
                if ((local != null && actor != local) || ++actorHumans > 1) return true;
            }
            return false;
        }

        private void Present(bool active)
        {
            bool show = active && GameplayHudUI.IsGameplayHudVisible && !PlayerMenuUI.IsOpen;
            // In proximity mode the line never names speakers: who is talking far away is not yours to know.
            string mic = !VoiceMicrophone.CanTalk ? "Listening only" : Voice.IsMicMuted ? (Voice.PushToTalk ? NetVivoxVoiceService.TalkHint + " to talk" : "Mic muted") : "Mic live";
            string line = !show ? "" : Time.unscaledTime < _toastUntil ? _toast : !Voice.DesiredEnabled ? ""
                : Voice.RoutingProximity ? mic + "  ·  PROXIMITY VOICE" : Voice.DescribeHudText();
            _status.text = line;

            int used = 0; var camera = Camera.main; var local = NetworkPlayerCharacter.LocalPlayer;
            if (show && camera != null && Voice.IsConnected && Voice.SpeakingDisplayNames.Count > 0)
                foreach (var player in NetworkPlayerCharacter.MechanicsActors)
                {
                    if (used >= _tags.Count) break;
                    if (player == null || player == local || !player.IsAlive.Value || player.IsHidden.Value || !IsSpeaking(player)) continue;
                    if (local != null && !VoiceRoutingRules.CanHear(Voice.RoutingProximity, Vector3.Distance(local.transform.position, player.transform.position))) continue;
                    Vector3 screen = camera.WorldToScreenPoint(player.transform.position + Vector3.up * 2.15f);
                    if (screen.z <= 0) continue;
                    var tag = _tags[used++]; tag.gameObject.SetActive(true);
                    tag.text = "((( " + player.PlayerNameNet.Value + " )))";
                    var canvasRect = (RectTransform)tag.canvas.transform;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out var point);
                    ((RectTransform)tag.transform).anchoredPosition = point;
                }
            for (int i = used; i < _tags.Count; i++) if (_tags[i].gameObject.activeSelf) _tags[i].gameObject.SetActive(false);
        }

        private bool IsSpeaking(NetworkPlayerCharacter player)
        {
            string name = player.PlayerNameNet.Value.ToString();
            foreach (var speaker in Voice.SpeakingDisplayNames) if (NetMuteRoster.NameMatches(speaker, name)) return true;
            return false;
        }
    }
}
