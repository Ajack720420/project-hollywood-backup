using System.Collections.Generic;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// One-tap join from a copied invite. A friend copies the invite (or just the code) out of a chat and opens the game:
    /// the main menu shows "A FRIEND SENT YOU A GAME · JOIN" instead of making them find JOIN GAME, paste and press JOIN.
    /// The clipboard is read only when the main menu opens or the game gets focus back, never polled. A code is offered once:
    /// NOT NOW, JOIN, and the lobbies this player was in (their own code from COPY CODE / INVITE) are never offered again.
    /// Joining goes through PlatformInviteInbox, the same path a Steam invite takes.
    /// </summary>
    public sealed class InviteClipboardBanner : MonoBehaviour
    {
        /// <summary>Tests force it on; batch runs leave it off so a test's clipboard never pops a banner over its menu.</summary>
        public static bool? EnabledOverride;
        /// <summary>Tests: what JOIN does instead of joining.</summary>
        public static System.Action<PlatformInvite> JoinOverride;

        private static readonly HashSet<string> Seen = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        private static InviteClipboardBanner _instance;

        private RectTransform _banner;
        private Text _title, _detail;
        private PlatformInvite _offered;
        private float _checkAt = -1f;

        // Never on iOS, where an unprompted read shows the system's paste alert (MobilePlatformRules.ReadsClipboardUnprompted).
        private static bool Enabled => EnabledOverride ?? (!Application.isBatchMode && MobilePlatformRules.ReadsClipboardUnprompted(MobilePlatformRules.Current));

        /// <summary>A code this player has been in (or shared themselves): never offered back to them.</summary>
        public static void MarkSeen(string code)
        {
            if (!string.IsNullOrWhiteSpace(code)) Seen.Add(code.Trim());
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() { Seen.Clear(); EnabledOverride = null; JoinOverride = null; _instance = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("Invite clipboard banner");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<InviteClipboardBanner>();
        }

        private void OnEnable() { SceneManager.sceneLoaded += OnSceneLoaded; _checkAt = Time.unscaledTime + .8f; }
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) { _banner = null; _checkAt = Time.unscaledTime + .8f; }
        // Back from the chat app (or another window on PC): that's when a friend's code has just been copied.
        private void OnApplicationFocus(bool focused) { if (focused) _checkAt = Time.unscaledTime + .3f; }

        /// <summary>Read the clipboard now (tests; the banner otherwise checks on its own).</summary>
        public static void CheckNow() { if (_instance != null) _instance.Check(); }

        private void Update()
        {
            if (_checkAt >= 0f && Time.unscaledTime >= _checkAt) { _checkAt = -1f; Check(); }
            if (_banner != null && _banner.gameObject.activeSelf && !Free()) _banner.gameObject.SetActive(false);
        }

        // Only on the main menu, with no game running or being joined.
        private static bool Free()
        {
            if (SceneManager.GetActiveScene().name != "MainMenu") return false;
            var session = SessionController.Instance;
            if (session != null && (session.IsSessionBusy || session.IsReconnecting)) return false;
            var network = NetworkManager.Singleton;
            return network == null || !network.IsListening;
        }

        private void Check()
        {
            if (!Enabled || !Free()) return;
            string text;
            try { text = GUIUtility.systemCopyBuffer; }
            catch (System.Exception) { return; }
            if (!PlatformServices.TryInviteFromClipboard(text, out var invite) || Seen.Contains(invite.JoinCode)) return;
            if (_banner == null && !Build()) return;
            _offered = invite;
            _title.text = "A FRIEND SENT YOU A GAME";
            _detail.text = invite.InternetSession ? $"JOIN CODE  {invite.JoinCode}" : $"SAME WI-FI  {invite.JoinCode}";
            _banner.gameObject.SetActive(true);
            _banner.SetAsLastSibling();
        }

        // On the main menu's own canvas, above everything on it: along the bottom, under the menu buttons and clear of the
        // title, where a thumb reaches it; wider on phones.
        private bool Build()
        {
            var menu = GameObject.Find("MainMenuCanvas");
            if (menu == null) return false;
            bool phone = Application.isMobilePlatform || ProjectHollywood.Player.TouchControls.Enabled;
            float x0 = phone ? .08f : .30f, x1 = phone ? .92f : .86f;
            _banner = UiFactory.CreatePanel(menu.transform, "InviteBanner", new Vector2(x0, .075f), new Vector2(x1, .215f),
                Vector2.zero, Vector2.zero, new Color(.035f, .04f, .05f, .97f));
            var layer = _banner.gameObject.AddComponent<Canvas>();
            layer.overrideSorting = true; layer.sortingOrder = 400;
            _banner.gameObject.AddComponent<GraphicRaycaster>();
            var edge = UiFactory.CreatePanel(_banner, "InviteBannerEdge", new Vector2(0f, 0f), new Vector2(.012f, 1f), Vector2.zero, Vector2.zero, HollywoodUiTheme.Gold);
            edge.GetComponent<Image>().raycastTarget = false;
            _title = UiFactory.CreateText(_banner, "InviteBannerTitle", "", phone ? 16 : 14, TextAnchor.MiddleLeft, HollywoodUiTheme.Gold,
                new Vector2(.04f, .55f), new Vector2(.62f, .95f), Vector2.zero, Vector2.zero);
            _detail = UiFactory.CreateText(_banner, "InviteBannerCode", "", phone ? 24 : 21, TextAnchor.MiddleLeft, HollywoodUiTheme.Paper,
                new Vector2(.04f, .06f), new Vector2(.62f, .58f), Vector2.zero, Vector2.zero);
            _detail.fontStyle = FontStyle.Bold;
            var join = UiFactory.CreateButton(_banner, "InviteBannerJoin", "JOIN", phone ? 20 : 16, HollywoodUiTheme.Coral, HollywoodUiTheme.Paper,
                new Vector2(.64f, .14f), new Vector2(.83f, .86f), Vector2.zero, Vector2.zero, Join);
            HollywoodUiTheme.StyleButton(join, true);
            var later = UiFactory.CreateButton(_banner, "InviteBannerLater", "NOT NOW", phone ? 15 : 13, HollywoodUiTheme.ButtonInk, HollywoodUiTheme.Paper,
                new Vector2(.85f, .14f), new Vector2(.98f, .86f), Vector2.zero, Vector2.zero, Dismiss);
            HollywoodUiTheme.StyleButton(later);
            _banner.gameObject.SetActive(false);
            return true;
        }

        private void Join()
        {
            var invite = _offered;
            MarkSeen(invite.JoinCode);
            _banner.gameObject.SetActive(false);
            // The JOIN GAME page shows it too, in case this join fails and they want another go.
            if (invite.InternetSession) { PlayerPrefs.SetString("LastJoinCode", invite.JoinCode); PlayerPrefs.Save(); }
            if (JoinOverride != null) { JoinOverride(invite); return; }
            if (SessionController.Instance != null) PlatformInviteDirector.Attach(SessionController.Instance.gameObject);
            PlatformInviteInbox.Accept(invite, Time.realtimeSinceStartupAsDouble);
        }

        private void Dismiss()
        {
            MarkSeen(_offered.JoinCode);
            _banner.gameObject.SetActive(false);
        }
    }
}
