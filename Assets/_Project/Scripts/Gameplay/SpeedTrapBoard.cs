using ProjectHollywood.Audio;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The board over the open world's speed trap (SpeedTrapRules), placed by HangoutWorldBuilder: its record and last-car
    /// lines follow MatchStateNetwork.SpeedTrap on every peer, and its cameras flash when a car is clocked (a lit lens, a
    /// shutter sound, and on a PC a real light; twice for a new record). Presentation only: the host does the clocking.
    /// </summary>
    public sealed class SpeedTrapBoard : MonoBehaviour
    {
        public TextMesh[] recordLines = new TextMesh[0], lastLines = new TextMesh[0];
        /// <summary>The cameras' lenses, dark and lit (the lit ones are shown during a flash).</summary>
        public GameObject[] lensesOff = new GameObject[0], lensesOn = new GameObject[0];
        public Vector3 flashPoint;

        public static SpeedTrapBoard Active { get; private set; }

        private Light _light;
        private float _flashFrom = -10f;
        private bool _record, _lit;
        private SpeedTrapState _shown;
        private bool _shownOnce;

        private const float FlashSeconds = .13f, SecondFlashAt = .28f;

        private void Awake()
        {
            Active = this;
            if (!Application.isMobilePlatform && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                _light = new GameObject("Speed trap flash").AddComponent<Light>();
                _light.transform.SetParent(transform, false);
                _light.transform.position = flashPoint;
                _light.type = LightType.Point; _light.range = 32f; _light.intensity = 9f; _light.color = new Color(.92f, .95f, 1f);
                _light.shadows = LightShadows.None; _light.enabled = false;
            }
            SetLit(false);
        }

        private void OnDestroy() { if (Active == this) Active = null; }

        /// <summary>Every peer (MatchStateNetwork.SpeedTrapFlashRpc): the cameras flash.</summary>
        public static void FlashActive(bool record) { if (Active != null) Active.Flash(record); }

        public void Flash(bool record)
        {
            _flashFrom = Time.unscaledTime; _record = record;
            AudioManager.Instance?.Play3D(SoundCue.CameraFlash, flashPoint, 60f, 1f);
        }

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            var board = match != null && match.IsSpawned ? match.SpeedTrap.Value : default;
            if (!_shownOnce || !board.Equals(_shown))
            {
                _shownOnce = true; _shown = board;
                string record = SpeedTrapRules.RecordLine(board), last = SpeedTrapRules.LastLine(board);
                foreach (var t in recordLines) if (t) t.text = record;
                foreach (var t in lastLines) if (t) t.text = last;
            }
            float since = Time.unscaledTime - _flashFrom;
            bool lit = since < FlashSeconds || (_record && since >= SecondFlashAt && since < SecondFlashAt + FlashSeconds);
            if (lit != _lit) SetLit(lit);
        }

        private void SetLit(bool lit)
        {
            _lit = lit;
            foreach (var g in lensesOn) if (g) g.SetActive(lit);
            foreach (var g in lensesOff) if (g) g.SetActive(!lit);
            if (_light) _light.enabled = lit;
        }
    }
}
