using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A guest's spilled fryer oil: an amber slick on every peer; on the host, Diddy running through it slips and goes
    /// down for a moment (UniqueItemRules.OilSlip*). One slip per slick; it stays shiny until it dries.
    /// </summary>
    public sealed class CookingOilSlick : MonoBehaviour
    {
        public static readonly Color Amber = new Color(1f, .68f, .16f, .78f);
        private static readonly List<CookingOilSlick> Live = new List<CookingOilSlick>();

        private bool _server, _tripped;
        private ulong _spiller;
        private float _age;
        private readonly Dictionary<NetworkPlayerCharacter, Vector3> _last = new Dictionary<NetworkPlayerCharacter, Vector3>();

        public bool Tripped => _tripped;
        public static IReadOnlyList<CookingOilSlick> All => Live;

        public static CookingOilSlick Spawn(Vector3 point, bool server, ulong spiller)
        {
            var go = new GameObject("CookingOilSlick");
            go.transform.position = point + Vector3.up * .03f;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                WeaponFx.Slick(go.transform, UniqueItemRules.OilSlickRadius, Amber, UniqueItemRules.OilSlickSeconds);
                WeaponFx.Splash(point + Vector3.up * .08f);
            }
            AudioManager.Instance?.Play3D(SoundCue.BabyOilSplash, point, 18f);
            var slick = go.AddComponent<CookingOilSlick>();
            slick._server = server; slick._spiller = spiller;
            return slick;
        }

        private void OnEnable() => Live.Add(this);
        private void OnDisable() => Live.Remove(this);

        private void Update()
        {
            var match = MatchStateNetwork.Instance;
            _age += Time.deltaTime;
            if (match == null || match.Phase.Value != MatchPhase.Playing || _age >= UniqueItemRules.OilSlickSeconds) { Destroy(gameObject); return; }
            if (!_server || _tripped || Time.deltaTime <= 0f) return;
            foreach (var c in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            {
                if (!c.IsSpawned || c.Role.Value != PlayerRole.Hunter || !c.IsAlive.Value || c.IsStunned.Value) continue;
                Vector3 p = c.transform.position;
                bool moving = _last.TryGetValue(c, out var before) && SurvivorTacticsRules.Flat(p, before) / Time.deltaTime >= UniqueItemRules.OilSlipSpeed;
                _last[c] = p;
                if (!moving || SurvivorTacticsRules.Flat(p, transform.position) > UniqueItemRules.OilSlickRadius || Mathf.Abs(p.y - transform.position.y) > 1f) continue;
                NetworkPlayerCharacter spiller = null;
                foreach (var g in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)) if (g.NetworkObjectId == _spiller) { spiller = g; break; }
                c.SlipOnCookingOilServer(spiller);
                _tripped = true;
                break;
            }
        }
    }
}
