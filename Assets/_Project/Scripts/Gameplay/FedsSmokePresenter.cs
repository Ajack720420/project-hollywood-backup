using System.Collections.Generic;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The Feds' smoke canisters on every screen (MatchStateNetwork.FedsSmokes): the canister arcs in over the fence from
    /// the gate, flashes where it lands, and a thick grey cloud hangs there for FedsSmokeRules.CloudSeconds. Drawn from
    /// the synced list, so a late joiner sees a cloud already hanging.
    /// </summary>
    public sealed class FedsSmokePresenter : MonoBehaviour
    {
        private sealed class Shown
        {
            public FedsSmokeSlot slot;
            public GameObject root, canister;
            public ParticleSystem cloud;
            public Light flash;
            public bool landed, stopped;
        }

        private readonly Dictionary<double, Shown> _shown = new Dictionary<double, Shown>();
        private readonly List<double> _gone = new List<double>();
        private static Material _puff, _flash;
        private bool _headless;

        private void Awake() => _headless = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

        private void Update()
        {
            var match = MatchStateNetwork.Instance;
            if (_headless || match == null || !match.IsSpawned || match.FedsSmokes == null) { Clear(); return; }
            double now = match.NetworkManager != null ? MatchClock.Now(match.NetworkManager) : Time.timeAsDouble;
            for (int i = 0; i < match.FedsSmokes.Count; i++)
            {
                var slot = match.FedsSmokes[i];
                if (!_shown.ContainsKey(slot.thrownAt)) _shown[slot.thrownAt] = Begin(slot);
            }
            _gone.Clear();
            foreach (var pair in _shown)
            {
                var shown = pair.Value;
                float age = (float)(now - shown.slot.thrownAt);
                bool listed = false;
                for (int i = 0; i < match.FedsSmokes.Count && !listed; i++) listed = match.FedsSmokes[i].thrownAt == pair.Key;
                if (!listed && age > FedsSmokeRules.FlightSeconds + FedsSmokeRules.CloudSeconds + 4f) { _gone.Add(pair.Key); continue; }
                Step(shown, age);
            }
            foreach (double key in _gone) { if (_shown[key].root != null) Destroy(_shown[key].root); _shown.Remove(key); }
        }

        private void OnDestroy() => Clear();

        private void Clear()
        {
            foreach (var shown in _shown.Values) if (shown.root != null) Destroy(shown.root);
            _shown.Clear();
        }

        private Shown Begin(FedsSmokeSlot slot)
        {
            var root = new GameObject("Feds smoke");
            root.transform.SetParent(transform, false);
            var canister = ReceiptWorldPresenter.Part(root.transform, "Smoke canister", PrimitiveType.Cylinder, Vector3.zero, new Vector3(.12f, .14f, .12f),
                ReceiptWorldPresenter.Mat("FedsCanister", new Color(.12f, .14f, .1f)));
            canister.transform.position = slot.from;
            return new Shown { slot = slot, root = root, canister = canister };
        }

        // Flight on an arc, then the bang and the cloud; the cloud stops feeding as it clears and fades on its own.
        private void Step(Shown shown, float age)
        {
            var slot = shown.slot;
            if (age < FedsSmokeRules.FlightSeconds)
            {
                float t = Mathf.Clamp01(age / FedsSmokeRules.FlightSeconds);
                Vector3 p = Vector3.Lerp(slot.from, slot.position + Vector3.up * .1f, t) + Vector3.up * (4f * t * (1f - t) * 3f);
                shown.canister.transform.SetPositionAndRotation(p, Quaternion.Euler(age * 720f, age * 300f, 0f));
                return;
            }
            if (!shown.landed)
            {
                shown.landed = true;
                shown.canister.transform.SetPositionAndRotation(slot.position + Vector3.up * .07f, Quaternion.Euler(0f, 0f, 90f));
                shown.cloud = Cloud(shown.root.transform, slot.position);
                shown.flash = new GameObject("Flash-bang").AddComponent<Light>();
                shown.flash.transform.SetParent(shown.root.transform, false);
                shown.flash.transform.position = slot.position + Vector3.up * 1.2f;
                shown.flash.type = LightType.Point; shown.flash.range = 22f; shown.flash.color = new Color(1f, .95f, .85f); shown.flash.shadows = LightShadows.None;
                FlashSprite(shown.root.transform, slot.position + Vector3.up * 1f);
            }
            float sinceLanding = age - FedsSmokeRules.FlightSeconds;
            if (shown.flash != null)
            {
                shown.flash.intensity = Mathf.Lerp(30f, 0f, sinceLanding / .35f);
                if (sinceLanding > .35f) { Destroy(shown.flash.gameObject); shown.flash = null; }
            }
            // Stop feeding the cloud about as long before it clears as a puff lives, so it thins out on time.
            if (!shown.stopped && shown.cloud != null && sinceLanding > FedsSmokeRules.CloudSeconds - 3f)
            {
                shown.stopped = true;
                shown.cloud.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private static ParticleSystem Cloud(Transform parent, Vector3 at)
        {
            if (_puff == null) _puff = Resources.Load<Material>("Vfx/Vfx_Puff");
            var go = new GameObject("Smoke cloud");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(at + Vector3.up * .3f, Quaternion.Euler(-90f, 0f, 0f));
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false; main.loop = true; main.duration = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            // Puffs of mixed size and shade billowing up into a column about FedsSmokeRules.CloudHeight tall, slowly turning.
            main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 4.2f);
            // Some puffs hang low, so the base stays as thick as the top (nobody shows through it at head height).
            main.startSpeed = new ParticleSystem.MinMaxCurve(.15f, 1.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.8f, 4.2f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.34f, .35f, .38f, .92f), new Color(.56f, .57f, .6f, .85f));
            main.gravityModifier = -.05f; main.maxParticles = 300;
            var emission = system.emission;
            emission.rateOverTime = 65f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)50) });
            var shape = system.shape;
            shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 35f;
            shape.radius = FedsSmokeRules.CloudRadius * .5f;
            var drag = system.limitVelocityOverLifetime; drag.enabled = true; drag.limit = 1.1f; drag.dampen = .25f;
            var spin = system.rotationOverLifetime; spin.enabled = true; spin.z = new ParticleSystem.MinMaxCurve(-.4f, .4f);
            var grow = system.sizeOverLifetime; grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .5f), new Keyframe(.35f, 1f), new Keyframe(1f, 1.3f)));
            var fade = system.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .12f), new GradientAlphaKey(.9f, .7f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _puff;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            // Big puffs right in front of the camera still cover the screen: standing in it, you see nothing.
            renderer.maxParticleSize = 4f;
            system.Play();
            return system;
        }

        private static void FlashSprite(Transform parent, Vector3 at)
        {
            if (_flash == null) _flash = Resources.Load<Material>("Vfx/Vfx_FlashHot");
            if (_flash == null) return;
            var go = new GameObject("Flash-bang sprite");
            go.transform.SetParent(parent, false);
            go.transform.position = at;
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false; main.loop = false; main.duration = .3f;
            main.startLifetime = .3f; main.startSpeed = 0f; main.startSize = 6f; main.maxParticles = 1;
            var emission = system.emission; emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)1) });
            var shape = system.shape; shape.enabled = false;
            var fade = system.colorOverLifetime; fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _flash;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            system.Play();
        }
    }
}
