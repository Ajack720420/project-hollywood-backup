using System.Collections.Generic;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Draws Diddy's slip traps (MatchStateNetwork.OilTraps) on every peer and tells Diddy when one goes off. Diddy sees all
    /// of his, a little pink so they read as his; a guest sees only a faint sheen within OilTrapRules.GuestSeeDistance. A
    /// sprung trap puts a "SLIPPED!" ping on Diddy's screen and map (PartyEventPresenter.Pings) and a notice. Presentation only.
    /// </summary>
    public sealed class OilTrapPresenter : MonoBehaviour
    {
        private static readonly Color DiddyTint = new Color(1f, .78f, .9f, .62f), GuestTint = new Color(1f, 1f, 1f, .3f), PingColour = new Color(1f, .45f, .8f);
        private readonly List<(Vector3 position, GameObject visual, bool diddyLook)> _shown = new List<(Vector3, GameObject, bool)>();
        // Asked in Awake: Unity won't answer while a MonoBehaviour is being constructed.
        private bool _headless;
        private void Awake() { _headless = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null; }

        private void OnEnable() { MatchStateNetwork.OilTrapSprung += OnSprung; }
        private void OnDisable() { MatchStateNetwork.OilTrapSprung -= OnSprung; Clear(); }

        private void Clear()
        {
            foreach (var s in _shown) if (s.visual) Destroy(s.visual);
            _shown.Clear();
        }

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            if (_headless || match == null || !match.IsSpawned || match.OilTraps == null || match.Phase.Value != MatchPhase.Playing) { if (_shown.Count > 0) Clear(); return; }
            var local = NetworkPlayerCharacter.LocalPlayer;
            bool diddy = local != null && local.Role.Value == PlayerRole.Hunter;
            // Rebuild when the list changed (traps come and go a few times a match).
            bool same = _shown.Count == match.OilTraps.Count;
            for (int i = 0; same && i < _shown.Count; i++) same = _shown[i].position == match.OilTraps[i].position && _shown[i].diddyLook == diddy;
            if (!same)
            {
                Clear();
                for (int i = 0; i < match.OilTraps.Count; i++)
                {
                    var root = new GameObject("Baby oil slip trap " + i);
                    root.transform.position = match.OilTraps[i].position + Vector3.up * .05f;
                    WeaponFx.Slick(root.transform, OilTrapRules.Radius, diddy ? DiddyTint : GuestTint, float.MaxValue);
                    _shown.Add((match.OilTraps[i].position, root, diddy));
                }
            }
            // Guests only make out the sheen up close.
            Vector3 eye = Camera.main != null ? Camera.main.transform.position : local != null ? local.transform.position : Vector3.zero;
            Vector3 me = local != null ? local.transform.position : eye;
            foreach (var s in _shown)
            {
                if (!s.visual) continue;
                bool visible = diddy || Vector3.Distance(me, s.position) <= OilTrapRules.GuestSeeDistance;
                if (s.visual.activeSelf != visible) s.visual.SetActive(visible);
            }
        }

        private void OnSprung(Vector3 at, string victim)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local == null || local.Role.Value != PlayerRole.Hunter) return;
            PartyEventPresenter.Pings.Add(new PartyEventPresenter.EventPing { at = at + Vector3.up * 2.2f, label = "SLIPPED!", color = PingColour,
                until = Time.time + OilTrapRules.SprungPingSeconds, forDiddy = true });
            UI.OilArsenalHud.Notice(local, string.IsNullOrEmpty(victim) ? "TRAP SPRUNG!" : $"TRAP SPRUNG — {victim} SLIPPED", 2.5f);
        }
    }
}
