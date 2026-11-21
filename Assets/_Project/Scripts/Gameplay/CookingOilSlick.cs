using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A guest's spilled fryer oil: an amber slick on every peer; on the host, Diddy running through it slips and goes
    /// down for a moment (UniqueItemRules.OilSlip*). One slip per slick; it stays shiny until it dries. Diddy's traitor
    /// pours baby oil instead: a pale slick that trips the first loyal guest who runs through it (DealRules).
    /// </summary>
    public sealed class CookingOilSlick : MonoBehaviour
    {
        public static readonly Color Amber = new Color(1f, .68f, .16f, .78f);
        public static readonly Color BabyOil = new Color(.95f, .93f, .86f, .55f);
        private static readonly List<CookingOilSlick> Live = new List<CookingOilSlick>();

        private bool _server, _tripped, _forGuests;
        private ulong _spiller;
        private float _age, _life = UniqueItemRules.OilSlickSeconds;
        private readonly Dictionary<NetworkPlayerCharacter, Vector3> _last = new Dictionary<NetworkPlayerCharacter, Vector3>();

        public bool Tripped => _tripped;
        public static IReadOnlyList<CookingOilSlick> All => Live;

        public static CookingOilSlick Spawn(Vector3 point, bool server, ulong spiller, bool forGuests = false,
            float lifetime = UniqueItemRules.OilSlickSeconds, bool playSplash = true)
        {
            var go = new GameObject(forGuests ? "TraitorBabyOilSlick" : "CookingOilSlick");
            go.transform.position = point + Vector3.up * .03f;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                WeaponFx.Slick(go.transform, UniqueItemRules.OilSlickRadius, forGuests ? BabyOil : Amber, lifetime);
                if (playSplash && !forGuests) WeaponFx.Splash(point + Vector3.up * .08f);
            }
            // The traitor's pour is quiet: a guest has to notice the sheen, not hear it.
            if (playSplash) AudioManager.Instance?.Play3D(SoundCue.BabyOilSplash, point, forGuests ? 4f : 18f);
            var slick = go.AddComponent<CookingOilSlick>();
            slick._server = server; slick._spiller = spiller; slick._forGuests = forGuests; slick._life = lifetime;
            return slick;
        }

        private void OnEnable() => Live.Add(this);
        private void OnDisable() => Live.Remove(this);

        private void Update()
        {
            var match = MatchStateNetwork.Instance;
            _age += Time.deltaTime;
            if (match == null || match.Phase.Value != MatchPhase.Playing || _age >= _life) { Destroy(gameObject); return; }
            if (!_server || _tripped || Time.deltaTime <= 0f) return;
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
            {
                if (c == null) continue;
                if (_forGuests ? !c.IsFreeGuest || c.NetworkObjectId == _spiller || c.IsKnockedDown
                    : !c.IsSpawned || c.Role.Value != PlayerRole.Hunter || !c.IsAlive.Value || c.IsStunned.Value) continue;
                Vector3 p = c.transform.position;
                bool moving = _last.TryGetValue(c, out var before) && SurvivorTacticsRules.Flat(p, before) / Time.deltaTime >= UniqueItemRules.OilSlipSpeed;
                _last[c] = p;
                if (!moving || SurvivorTacticsRules.Flat(p, transform.position) > UniqueItemRules.OilSlickRadius || Mathf.Abs(p.y - transform.position.y) > 1f) continue;
                if (_forGuests) { if (!c.TryKnockdownServer(MechanicsRules.SlipKnockdown, "SLIPPED! WHO SPILLED BABY OIL HERE?")) continue; }
                else
                {
                    NetworkPlayerCharacter spiller = null;
                    foreach (var g in NetworkPlayerCharacter.MechanicsActors) if (g != null && g.NetworkObjectId == _spiller) { spiller = g; break; }
                    c.SlipOnCookingOilServer(spiller);
                }
                _tripped = true;
                break;
            }
        }
    }
}
