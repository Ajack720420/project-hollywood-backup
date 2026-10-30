using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Owner only: while Diddy has the oil bottle in hand, draw the arc it would fly from the crosshair aim and a ring the
    /// size of its splash where it would land. Uses the same launch solve and gravity as the server's throw.
    /// </summary>
    public sealed class OilBottleAimPreview : MonoBehaviour
    {
        private const int Steps = 48, RingPoints = 33;
        private const float StepSeconds = .05f;
        private NetworkPlayerCharacter _player;
        private LineRenderer _arc, _ring;
        private readonly Vector3[] _points = new Vector3[Steps + 1];
        private readonly Vector3[] _ringPoints = new Vector3[RingPoints];

        public static void Attach(NetworkPlayerCharacter player)
        {
            if (player.GetComponentInChildren<OilBottleAimPreview>()) return;
            var go = new GameObject("Oil bottle aim preview");
            go.transform.SetParent(player.transform, false);
            go.AddComponent<OilBottleAimPreview>()._player = player;
        }

        private void Awake()
        {
            _arc = Line("Arc", .08f, new Color(1f, .82f, .35f, .95f));
            _ring = Line("Splash ring", .06f, new Color(1f, .62f, .2f, .9f));
            _ring.loop = true;
        }

        private LineRenderer Line(string name, float width, Color colour)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = true; line.sharedMaterial = WeaponFx.FxMaterial("Beam");
            line.startWidth = line.endWidth = width; line.startColor = line.endColor = colour;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; line.receiveShadows = false;
            line.numCapVertices = 2; line.enabled = false;
            return line;
        }

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            bool show = _player && _player.IsSpawned && _player.IsOwner && _player.IsAlive.Value && _player.Role.Value == PlayerRole.Hunter &&
                _player.ActiveHunterEquipment.Value == HunterEquipment.Throwable && _player.BabyOilCount.Value > 0 &&
                match != null && match.Phase.Value == MatchPhase.Playing && !UI.PlayerMenuUI.IsOpen;
            _arc.enabled = _ring.enabled = show;
            if (!show) return;

            var cfg = GameConfig.Instance;
            float speed = cfg != null ? cfg.babyOilThrowSpeed : 18f, splash = cfg != null ? cfg.babyOilSplashRadius : 2.5f;
            Vector3 from = CombatAimRules.BottleLaunchPoint(_player.transform.position, _player.transform.forward);
            CombatAimRules.BottleLaunch(from, _player.BottleTarget(_player.CrosshairAimPoint()), speed, CombatAimRules.BottleGravity, out var velocity);

            int count = 0; Vector3 previous = from, land = from;
            _points[count++] = from;
            for (int i = 1; i <= Steps; i++)
            {
                Vector3 next = CombatAimRules.BottleAt(from, velocity, CombatAimRules.BottleGravity, i * StepSeconds);
                Vector3 step = next - previous;
                if (step.sqrMagnitude > 1e-6f && Physics.SphereCast(previous, .18f, step.normalized, out var hit, step.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    !hit.transform.IsChildOf(_player.transform))
                { land = hit.point; _points[count++] = land; break; }
                _points[count++] = land = next; previous = next;
            }
            _arc.positionCount = count; _arc.SetPositions(_points);
            for (int i = 0; i < RingPoints; i++)
            {
                float a = i * Mathf.PI * 2f / (RingPoints - 1);
                _ringPoints[i] = land + new Vector3(Mathf.Cos(a) * splash, .06f, Mathf.Sin(a) * splash);
            }
            _ring.positionCount = RingPoints; _ring.SetPositions(_ringPoints);
        }
    }
}
