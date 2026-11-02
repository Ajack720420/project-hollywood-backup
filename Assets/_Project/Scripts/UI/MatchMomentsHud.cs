using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The big beats of a match, on every screen: 3-2-1 and LET'S PARTY! as the countdown runs out, the last ten
    /// seconds of the final round counted down large, and on the results screen your own verdict (VICTORY or DEFEAT,
    /// from your side: Diddy and his traitor win together) with a stinger. Presentation only.
    /// </summary>
    [DefaultExecutionOrder(240)]
    public sealed class MatchMomentsHud : MonoBehaviour
    {
        private static readonly Color Gold = new Color(1f, .82f, .3f), Danger = new Color(1f, .32f, .25f);

        private Canvas _canvas;
        private Text _big, _verdict, _verdictSub;
        private RectTransform _bigRect;
        private float _bigAge = 99f, _bigLife, _bigScale = 1f, _verdictAge = 99f;
        private MatchPhase _phase = MatchPhase.WaitingForPlayers;
        private int _lastCount = -1, _lastFinal = -1;
        private AudioSource _source;

        /// <summary>For tests: what the big centre text and the verdict say right now.</summary>
        public string BigText => _big != null && _big.gameObject.activeSelf ? _big.text : "";
        public string Verdict => _verdict != null && _verdict.gameObject.activeSelf ? _verdict.text : "";

        private void Awake()
        {
            var go = new GameObject("Match moments canvas");
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 10;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; UiScale.Apply(scaler, new Vector2(1920, 1080)); scaler.matchWidthOrHeight = .5f;

            _big = Label(go.transform, "Big", 150, TextAnchor.MiddleCenter, new Vector2(.2f, .5f), new Vector2(.8f, .78f));
            _bigRect = _big.rectTransform;
            _big.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, .9f);
            _big.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(4f, -4f);
            _verdict = Label(go.transform, "Verdict", 112, TextAnchor.LowerCenter, new Vector2(.55f, .5f), new Vector2(.98f, .72f));
            _verdict.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, .85f);
            _verdictSub = Label(go.transform, "VerdictLine", 26, TextAnchor.UpperCenter, new Vector2(.55f, .42f), new Vector2(.98f, .5f));
            _verdictSub.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, .85f);
            _big.gameObject.SetActive(false); _verdict.gameObject.SetActive(false); _verdictSub.gameObject.SetActive(false);
            StampVerdict();
        }

        // The verdict as a rubber stamp: heavy type in a thick frame of its colour, set a few degrees off square (the frame
        // is its child, so it scales and fades with it), with its line on a slanted dark chip drawn just behind the line.
        private HudShape _verdictFrame, _verdictChip;

        private void StampVerdict()
        {
            if (HudFonts.Display != null) { _big.font = HudFonts.Display; _verdict.font = HudFonts.Display; _big.fontStyle = _verdict.fontStyle = FontStyle.Normal; }
            _verdict.fontSize = 124;
            _verdict.alignment = TextAnchor.MiddleCenter;
            _verdict.rectTransform.localEulerAngles = new Vector3(0f, 0f, 5f);
            _verdictFrame = HudKit.Frame(_verdict.transform, "StampFrame", Color.white, 7f);
            HudFonts.Use(_verdictSub, false, 26, HollywoodUiTheme.Paper, FontStyle.Bold, 2f);
            _verdictChip = HudKit.Make<HudShape>(_verdictSub.transform.parent, "VerdictChip");
            _verdictChip.transform.SetSiblingIndex(_verdictSub.transform.GetSiblingIndex());
            _verdictChip.Slant(14, 0, 14, 0).Set(HudKit.InkTop, HudKit.InkBottom);
            _verdictChip.gameObject.SetActive(false);
        }

        private void FitStamp()
        {
            if (_verdictFrame == null) return;
            var frame = _verdictFrame.rectTransform;
            frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(.5f, .5f);
            frame.anchoredPosition = new Vector2(0f, -4f);
            frame.sizeDelta = new Vector2(_verdict.preferredWidth + 60f, _verdict.fontSize * 1.08f);
            _verdictFrame.outlineColor = _verdict.color; _verdictFrame.SetVerticesDirty();
            var sub = _verdictSub.rectTransform; var chip = _verdictChip.rectTransform;
            chip.anchorMin = chip.anchorMax = new Vector2((sub.anchorMin.x + sub.anchorMax.x) * .5f, sub.anchorMax.y);
            chip.pivot = new Vector2(.5f, 1f);
            chip.anchoredPosition = new Vector2(0f, 6f);
            chip.sizeDelta = new Vector2(_verdictSub.preferredWidth + 60f + 2f * _verdictSub.text.Length, 44f);
            _verdictChip.gameObject.SetActive(true);
        }

        private static Text Label(Transform parent, string name, int size, TextAnchor anchor, Vector2 min, Vector2 max)
        {
            var text = UiFactory.CreateText(parent, name, "", size, anchor, Color.white, min, max, Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(text, true);
            text.raycastTarget = false; text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (match == null || !match.IsSpawned) { Hide(); return; }
            var phase = match.Phase.Value;
            if (phase != _phase)
            {
                if (phase == MatchPhase.Playing && _phase == MatchPhase.Countdown) Big("LET'S PARTY!", Gold, 1.2f, 1f);
                // A hangout opens straight from the lobby, no countdown.
                if (phase == MatchPhase.Playing && _phase == MatchPhase.WaitingForPlayers && match.IsHangout) Big("PULL UP!", Gold, 1.2f, 1f);
                if (phase == MatchPhase.Results) ShowVerdict(match, local);
                else HideVerdict();
                _phase = phase;
            }

            if (phase == MatchPhase.Countdown)
            {
                int n = Mathf.CeilToInt(match.PhaseTimer.Value);
                if (n >= 1 && n <= 3 && n != _lastCount) { _lastCount = n; Big(n.ToString(), Color.white, .95f, 1f); }
            }
            else _lastCount = -1;

            // The last ten seconds of the match, large but see-through so you can still play.
            if (phase == MatchPhase.Playing && match.CurrentRound.Value == RoundStage.Round3)
            {
                int n = Mathf.CeilToInt(match.PhaseTimer.Value);
                if (n >= 1 && n <= 10 && n != _lastFinal) { _lastFinal = n; Big(n.ToString(), Danger, .9f, .55f); }
            }
            else _lastFinal = -1;

            AnimateBig();
            AnimateVerdict();
        }

        // The verdict lands: it punches in from large and fades up, then its line follows a beat later.
        private void AnimateVerdict()
        {
            if (!_verdict.gameObject.activeSelf) return;
            _verdictAge += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_verdictAge / .35f);
            _verdict.rectTransform.localScale = Vector3.one * (1f + .45f * (1f - t) * (1f - t));
            _verdict.canvasRenderer.SetAlpha(t);
            _verdictSub.canvasRenderer.SetAlpha(Mathf.Clamp01((_verdictAge - .3f) / .3f));
            if (_verdictFrame != null) _verdictFrame.canvasRenderer.SetAlpha(t);
            if (_verdictChip != null) _verdictChip.canvasRenderer.SetAlpha(.9f * Mathf.Clamp01((_verdictAge - .3f) / .3f));
        }

        private void Big(string text, Color color, float life, float alpha)
        {
            _big.text = text; color.a = alpha; _big.color = color;
            _bigAge = 0f; _bigLife = life;
            _bigScale = text.Length > 3 ? .7f : 1f;
            _big.gameObject.SetActive(!PlayerMenuUI.IsOpen);
        }

        private void AnimateBig()
        {
            if (!_big.gameObject.activeSelf) return;
            _bigAge += Time.unscaledDeltaTime;
            if (_bigAge >= _bigLife || PlayerMenuUI.IsOpen) { _big.gameObject.SetActive(false); return; }
            // Punch in, settle, fade out.
            float punch = 1f + .6f * Mathf.Exp(-_bigAge * 14f);
            _bigRect.localScale = Vector3.one * punch * _bigScale;
            _big.canvasRenderer.SetAlpha(Mathf.Clamp01((_bigLife - _bigAge) / .3f));
        }

        // Who won, from the local player's side (Diddy and the traitor are one side). Null: nobody to judge (a
        // spectator, or the host ended it).
        public static bool? Won(MatchWinReason reason, PlayerRole role, bool traitor)
        {
            bool? diddyWon = reason switch
            {
                MatchWinReason.HunterEliminatedAll or MatchWinReason.PartyNeverEnds => true,
                MatchWinReason.SurvivorsEscaped or MatchWinReason.SurvivorsOutlastedTimer => false,
                _ => null
            };
            if (diddyWon == null || role == PlayerRole.Spectator || role == PlayerRole.None) return null;
            bool diddySide = role == PlayerRole.Hunter || traitor;
            return diddySide ? diddyWon : !diddyWon;
        }

        private void ShowVerdict(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            if (local == null || !local.IsSpawned) { HideVerdict(); return; }
            bool traitor = local.IsTraitor.Value;
            var role = local.Role.Value;
            bool? won = Won(match.WinReason.Value, role, traitor);
            if (won == null) { HideVerdict(); return; }
            bool hunter = role == PlayerRole.Hunter;
            _verdict.text = won.Value ? "VICTORY" : "DEFEAT";
            _verdict.color = won.Value ? Gold : Danger;
            _verdictSub.text = won.Value
                ? hunter ? "NOBODY LEFT THE PARTY" : traitor ? "YOUR SECRET DEAL PAID OFF" : local.HasEscaped.Value ? "YOU GOT OUT" : "THE PARTY GOT OUT"
                : hunter ? "THE RECEIPTS GOT OUT" : traitor ? "THE GUESTS GOT AWAY FROM HIM" : "THE PARTY NEVER ENDS";
            _verdictSub.color = HollywoodUiTheme.Paper;
            _verdict.gameObject.SetActive(true); _verdictSub.gameObject.SetActive(true);
            FitStamp();
            _verdictAge = 0f;
            PlayStinger(won.Value ? "Result_Win" : "Result_Lose");
        }

        private void HideVerdict()
        {
            if (_verdictChip != null && _verdictChip.gameObject.activeSelf) _verdictChip.gameObject.SetActive(false);
            if (_verdict.gameObject.activeSelf) _verdict.gameObject.SetActive(false);
            if (_verdictSub.gameObject.activeSelf) _verdictSub.gameObject.SetActive(false);
        }

        private void Hide() { HideVerdict(); if (_big.gameObject.activeSelf) _big.gameObject.SetActive(false); }

        private void PlayStinger(string name)
        {
            var clip = Resources.Load<AudioClip>("Audio/Music/" + name);
            if (clip == null) return;
            if (_source == null) { _source = gameObject.AddComponent<AudioSource>(); _source.spatialBlend = 0f; _source.playOnAwake = false; }
            float master = ProjectHollywood.Audio.AudioManager.Instance != null ? ProjectHollywood.Audio.AudioManager.Instance.masterVolume : .65f;
            _source.PlayOneShot(clip, .9f * master);
        }
    }
}
