using ProjectHollywood.Config;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Per-character blood from replicated state, on every peer. Guests: drips while hurt (faster the worse they are, so a
    /// wounded guest leaves a trail), a pool that spreads under them when they go down or die, and smears as they crawl.
    /// Diddy: his axe blade picks up blood with every hit and darkens as it dries. Anyone who walks through a wet pool or
    /// splatter tracks bloody footprints for a few steps (Diddy leaving a kill, a guest stepping over a teammate).
    /// Reads state only; never writes it.
    /// Everything resets when BloodDecals wipes the world for the next match.
    /// </summary>
    public sealed class BloodPresenter : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Smoothness = Shader.PropertyToID("_Smoothness"),
            Metallic = Shader.PropertyToID("_Metallic");
        private static readonly Color Wet = new Color(.36f, .015f, .015f), Dry = new Color(.14f, .02f, .015f);

        private NetworkPlayerCharacter _actor;
        private int _generation;
        private bool _wasAlive = true, _deathPooled, _downPooled;
        private float _deathAt, _dripClock, _travel;
        private Vector3 _lastPosition;
        // Footprints: distance since the last foot came down, which foot is next, prints left on the soles, smoothed speed.
        private float _stepTravel, _speed, _lastY;
        private bool _leftFoot;
        private int _bloodySteps;
        private Transform _pelvis;
        // The axe.
        private float _axeBlood, _lastAxeHit;
        private Renderer[] _blade;
        private Color[] _bladeColour;
        private MaterialPropertyBlock _block;

        public float AxeBlood => _axeBlood;

        public static void Attach(NetworkPlayerCharacter actor) => For(actor);

        public static BloodPresenter For(NetworkPlayerCharacter actor)
        {
            if (actor == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
            if (!actor.TryGetComponent<BloodPresenter>(out var presenter))
            {
                presenter = actor.gameObject.AddComponent<BloodPresenter>();
                presenter._actor = actor; presenter._generation = BloodDecals.Generation; presenter._lastPosition = actor.transform.position;
                presenter._footPosition = actor.transform.position; presenter._lastY = actor.transform.position.y;
            }
            return presenter;
        }

        /// <summary>Diddy's axe landed: more blood on the blade.</summary>
        public void BloodyAxe(float amount)
        {
            if (!BloodDecals.Enabled) return;
            _axeBlood = Mathf.Clamp01(_axeBlood + amount);
            _lastAxeHit = Time.time;
            PaintAxe();
        }

        /// <summary>Prints still to come off this character's soles (for tests).</summary>
        public int BloodySteps => _bloodySteps;

        private void Update()
        {
            if (_actor == null || !_actor.IsSpawned) return;
            if (_generation != BloodDecals.Generation) NewMatch();
            Footprints();
            if (_actor.Role.Value == PlayerRole.Survivor) Guest();
            else _wasAlive = _actor.IsAlive.Value;
            if (_axeBlood > 0f && _actor.Role.Value == PlayerRole.Hunter && Time.frameCount % 15 == 0) PaintAxe();
        }

        private void NewMatch()
        {
            _generation = BloodDecals.Generation;
            // A body already lying there when the blood is wiped does not get a fresh pool.
            _wasAlive = _actor.IsAlive.Value; _deathPooled = !_wasAlive; _downPooled = _actor.IsDowned; _dripClock = _travel = 0f;
            _bloodySteps = 0; _stepTravel = 0f;
            _axeBlood = 0f; PaintAxe();
        }

        // A foot comes down every stride (shorter walking, longer running). Landing in wet blood loads the soles; each
        // print after that is fainter, alternating left and right of the line walked, toes the way the body faces.
        private void Footprints()
        {
            Vector3 position = _actor.transform.position;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 moved = position - _footPosition; moved.y = 0f;
            float rise = (position.y - _lastY) / dt;
            _footPosition = position; _lastY = position.y;
            float step = moved.magnitude < 3f ? moved.magnitude : 0f; // a respawn or a teleport is not a walk
            _speed = Mathf.Lerp(_speed, step / dt, 1f - Mathf.Exp(-dt * 6f));
            bool onFeet = _actor.IsAlive.Value && !_actor.IsDowned && !_actor.IsDealt && !_actor.IsHidden.Value && !_actor.IsSwimming &&
                Mathf.Abs(rise) < BloodRules.AirborneSpeed && BloodDecals.Enabled;
            if (!onFeet) { _stepTravel = 0f; if (!_actor.IsAlive.Value || _actor.IsSwimming) _bloodySteps = 0; return; }
            // Standing or walking in wet blood loads the soles (checked a few times a second, not only as a foot lands: a
            // running stride is longer than a small pool is wide).
            if (Time.time >= _wetCheckAt) { _wetCheckAt = Time.time + .1f; if (BloodDecals.WetBloodAt(position)) _bloodySteps = BloodRules.FootprintSteps; }
            _stepTravel += step;
            if (_stepTravel < BloodRules.StrideLength(_speed)) return;
            _stepTravel = 0f;
            _leftFoot = !_leftFoot;
            if (_bloodySteps <= 0) return;
            Vector3 facing = _actor.transform.forward; facing.y = 0f;
            if (facing.sqrMagnitude < .01f) facing = moved;
            facing.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, facing) * (_leftFoot ? -BloodRules.FootSpread : BloodRules.FootSpread);
            BloodDecals.Footprint(position + side, facing, _leftFoot, BloodRules.FootprintLevel(_bloodySteps));
            _bloodySteps--;
        }

        private Vector3 _footPosition;
        private float _wetCheckAt;

        private void Guest()
        {
            Vector3 position = _actor.transform.position;
            Vector3 moved = position - _lastPosition; moved.y = 0f;
            _lastPosition = position;
            float step = moved.magnitude < 3f ? moved.magnitude : 0f; // a respawn or a teleport is not a walk
            bool alive = _actor.IsAlive.Value;
            if (alive && !_wasAlive) { _deathPooled = false; _dripClock = _travel = 0f; }
            if (!alive && _wasAlive) { _deathAt = Time.time; _deathPooled = false; }
            _wasAlive = alive;
            if (!alive)
            {
                if (!_deathPooled && Time.time - _deathAt >= BloodRules.PoolDelay) { BloodDecals.Pool(Body(), BloodRules.EliminationPool); _deathPooled = true; }
                return;
            }

            // Down on the floor: a pool once they have fallen, then smears behind them as they crawl.
            if (_actor.IsDowned)
            {
                if (!_downPooled && !_actor.IsFalling) { BloodDecals.Pool(Body(), BloodRules.DownedPool); _downPooled = true; _travel = 0f; }
                _travel += step;
                if (_downPooled && _travel >= BloodRules.SmearSpacing) { BloodDecals.Smear(Body(), moved); _travel = 0f; }
                return;
            }
            _downPooled = false;
            if (_actor.IsDealt || _actor.IsHidden.Value) return; // carried, at the table or inside a hiding spot: no trail

            int maximum = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
            float health = maximum > 0 ? (float)_actor.Health.Value / maximum : 1f;
            float interval = BloodRules.DripInterval(health);
            if (interval <= 0f) { _dripClock = _travel = 0f; return; }
            _dripClock += Time.deltaTime; _travel += step;
            if (_dripClock >= interval || _travel >= BloodRules.DripSpacing(health))
            {
                BloodDecals.Drip(position);
                _dripClock = _travel = 0f;
            }
        }

        private Vector3 Body()
        {
            if (_pelvis == null && _actor.survivorVisualRoot != null)
                foreach (var t in _actor.survivorVisualRoot.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name.ToLowerInvariant();
                    if (n == "pelvis" || n == "cc_base_hip") { _pelvis = t; break; }
                }
            return _pelvis != null && _pelvis.gameObject.activeInHierarchy ? _pelvis.position : _actor.transform.position + Vector3.up * .3f;
        }

        // Blood on the axe head: wet red after a hit, drying darker over the next minute; clean again next match.
        private void PaintAxe()
        {
            if (_blade == null || _blade.Length == 0 || _blade[0] == null) FindBlade();
            if (_blade == null) return;
            _block ??= new MaterialPropertyBlock();
            float dry = Mathf.Clamp01((Time.time - _lastAxeHit) / BloodRules.AxeDrySeconds);
            Color blood = Color.Lerp(Wet, Dry, dry);
            float cover = _axeBlood * .85f;
            for (int i = 0; i < _blade.Length; i++)
            {
                if (_blade[i] == null) continue;
                if (_axeBlood <= 0f) { _blade[i].SetPropertyBlock(null); continue; }
                _blade[i].GetPropertyBlock(_block);
                _block.SetColor(BaseColor, Color.Lerp(_bladeColour[i], blood, cover));
                _block.SetFloat(Smoothness, Mathf.Lerp(.65f, .85f - dry * .45f, cover));
                _block.SetFloat(Metallic, Mathf.Lerp(.7f, .15f, cover));
                _blade[i].SetPropertyBlock(_block);
            }
        }

        private void FindBlade()
        {
            _blade = null;
            if (_actor.hunterVisualRoot == null) return;
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (var r in _actor.hunterVisualRoot.GetComponentsInChildren<Renderer>(true))
                if (r.name == "Honed axe bevel" || r.name == "Forged axe cheek") list.Add(r);
            if (list.Count == 0) return;
            _blade = list.ToArray();
            _bladeColour = new Color[_blade.Length];
            for (int i = 0; i < _blade.Length; i++)
                _bladeColour[i] = _blade[i].sharedMaterial != null && _blade[i].sharedMaterial.HasProperty(BaseColor) ? _blade[i].sharedMaterial.GetColor(BaseColor) : Color.grey;
        }
    }
}
