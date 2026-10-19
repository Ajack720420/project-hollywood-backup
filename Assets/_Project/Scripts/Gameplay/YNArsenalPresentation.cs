using System.Collections.Generic;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Cosmetic only: all hits, ammo and status durations are decided by the host.
    [DefaultExecutionOrder(200)]
    public sealed class YNArsenalPresentation : MonoBehaviour
    {
        private NetworkPlayerCharacter _player;
        private Transform _gun, _hand, _ice, _chrono, _switch, _batGrip;
        private Material _dark, _cryo, _amber;
        private Renderer[] _gunAccents;
        private float _recoil;
        private readonly List<AnimationState> _animationStates = new List<AnimationState>(4);
        private readonly List<float> _animationSpeeds = new List<float>(4);
        private float _animationFactor = 1;

        public static void Attach(NetworkPlayerCharacter player)
        {
            if (player.GetComponent<YNArsenalPresentation>()) return;
            player.gameObject.AddComponent<YNArsenalPresentation>().Build(player);
        }
        private Material Make(string name, Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader) { name = name, color = color };
            if (mat.HasProperty("_EmissionColor")) { mat.SetColor("_EmissionColor", color * .45f); mat.EnableKeyword("_EMISSION"); }
            return mat;
        }
        private Transform Root(string name, Transform parent)
        { var t = new GameObject(name).transform; t.SetParent(parent, false); return t; }
        private Transform Part(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false);
            go.transform.localPosition = position; go.transform.localScale = scale;
            var collider = go.GetComponent<Collider>(); collider.enabled = false; Destroy(collider);
            go.GetComponent<Renderer>().sharedMaterial = material; return go.transform;
        }
        private void Ring(Transform parent, string name, float radius, float height, Material material)
        {
            var ring = Root(name, parent); ring.localPosition = Vector3.up * height;
            var line = ring.gameObject.AddComponent<LineRenderer>(); line.useWorldSpace = false;
            line.loop = true; line.positionCount = 40; line.startWidth = line.endWidth = .035f; line.sharedMaterial = material;
            for (int i = 0; i < 40; i++)
            { float angle = i * Mathf.PI * 2 / 40; line.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius)); }
        }
        private void Build(NetworkPlayerCharacter player)
        {
            _player = player; _dark = Make("Utility gun body", new Color(.06f, .09f, .13f));
            _cryo = Make("Cryo coils", new Color(.18f, .8f, 1)); _amber = Make("Chrono coils", new Color(1, .67f, .12f));
            _gun = Root("Survivor utility ray", player.survivorVisualRoot.transform);
            Part(_gun, "Receiver", new Vector3(0, .02f, .12f), new Vector3(.15f, .18f, .38f), _dark);
            Part(_gun, "Grip", new Vector3(0, -.12f, .04f), new Vector3(.1f, .2f, .13f), _dark);
            for (int i = 0; i < 3; i++) Part(_gun, "Energy coil", new Vector3(0, .025f, .29f + i * .075f), new Vector3(.2f, .22f, .035f), _cryo);
            Part(_gun, "Power cell", new Vector3(0, .18f, .12f), new Vector3(.13f, .14f, .2f), _cryo);
            _gunAccents = _gun.GetComponentsInChildren<Renderer>();
            foreach (var hand in player.survivorVisualRoot.GetComponentsInChildren<Transform>(true))
            { string n = hand.name.ToLowerInvariant(); if (n == "hand_r" || n == "cc_base_r_hand") _hand = hand; }
            if (player.equippedBatVisual)
            {
                _batGrip = Root("Bat hand socket", player.survivorVisualRoot.transform);
                player.equippedBatVisual.transform.SetParent(_batGrip, false);
                player.equippedBatVisual.transform.localPosition = new Vector3(0,.24f,0);
                player.equippedBatVisual.transform.localRotation = Quaternion.identity;
            }
            _ice = Root("Frozen ice shards", player.transform);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4;
                var shard = Part(_ice, "Ice shard", new Vector3(Mathf.Cos(angle) * .5f, .22f + (i % 2) * .4f, Mathf.Sin(angle) * .5f), new Vector3(.10f, .65f, .1f), _cryo);
                shard.localRotation = Quaternion.Euler(i * 11, i * 45, 18);
            }
            Ring(_ice, "Cryo collar", .5f, 1.35f, _cryo);
            _chrono = Root("Time gun status", player.transform); Ring(_chrono, "Chrono ring", .65f, .5f, _amber); Ring(_chrono, "Chrono ring upper", .5f, 1.2f, _amber);
            _switch = Root("Switch stance ring", player.transform); Ring(_switch, "Switch ring", .8f, .08f, _amber);
        }
        private void LateUpdate()
        {
            if (!_player || !_gun) return;
            bool visible = _player.IsSpawned && _player.IsAlive.Value && !_player.IsHidden.Value && !_player.IsRecoveryProxy.Value;
            bool utility = _player.Role.Value == Networking.PlayerRole.Survivor && _player.EquippedSurvivorWeapon.Value != SurvivorWeapon.Bat;
            _gun.gameObject.SetActive(visible && utility);
            _recoil = Mathf.Max(0, _recoil - Time.deltaTime);
            _gun.position = _hand ? _hand.position : _player.transform.TransformPoint(new Vector3(.4f, 1.15f, .3f));
            WeaponGrip.Follow(_gun, _hand, _player.transform, new Vector3(.32f,1.15f,.3f), new Vector3(.02f,.015f,0), new Vector3(0,90,-90), .8f);
            if (_batGrip && _player.Role.Value == Networking.PlayerRole.Survivor)
                WeaponGrip.Follow(_batGrip, _hand, _player.transform, new Vector3(.32f,1.1f,.3f), Vector3.zero, new Vector3(0,90,-90), .8f);
            Material accent = _player.EquippedSurvivorWeapon.Value == SurvivorWeapon.TimeGun ? _amber : _cryo;
            foreach (var renderer in _gunAccents)
                if (renderer.sharedMaterial != _dark && renderer.sharedMaterial != accent) renderer.sharedMaterial = accent;
            _ice.gameObject.SetActive(visible && _player.FrozenRemaining.Value > 0);
            _chrono.gameObject.SetActive(visible && !_player.IsCloaked.Value && _player.TimeSlowRemaining.Value > 0);
            _switch.gameObject.SetActive(visible && _player.SwitchActive.Value);
            float animationFactor = _player.FrozenRemaining.Value > 0 ? 0 : _player.TimeSlowRemaining.Value > 0 ? YNArsenalRules.TimeSpeed : 1;
            ApplyAnimationFactor(animationFactor);
            _chrono.Rotate(0, Time.deltaTime * 60, 0);
            if (utility && _player.equippedBatVisual) _player.equippedBatVisual.SetActive(false);
        }
        public void Fire(Vector3 origin, Vector3 end, bool timeGun, bool hit)
        {
            _recoil = .16f;
            var go = new GameObject(timeGun ? "Chrono beam" : "Freeze beam"); go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>(); line.sharedMaterial = timeGun ? _amber : _cryo;
            line.positionCount = 2; line.SetPosition(0, origin); line.SetPosition(1, end);
            line.startWidth = .045f; line.endWidth = hit ? .14f : .025f; Destroy(go, .18f);
        }
        private void ApplyAnimationFactor(float factor)
        {
            if (Mathf.Approximately(factor, _animationFactor)) return;
            if (_animationStates.Count == 0 && factor != 1)
            {
                foreach (var animation in _player.hunterVisualRoot.GetComponentsInChildren<Animation>(true))
                    foreach (AnimationState state in animation)
                    { _animationStates.Add(state); _animationSpeeds.Add(state.speed); }
            }
            for (int i = 0; i < _animationStates.Count; i++)
                if (_animationStates[i] != null) _animationStates[i].speed = _animationSpeeds[i] * factor;
            _animationFactor = factor;
        }
        private void OnDestroy()
        {
            ApplyAnimationFactor(1);
            if (_dark) Destroy(_dark); if (_cryo) Destroy(_cryo); if (_amber) Destroy(_amber);
        }
    }
}
