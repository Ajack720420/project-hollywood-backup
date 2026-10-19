using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Cosmetic only: shows the shop items a guest is carrying (spatula in hand, hockey helmet, grease sheen,
    // energy-drink trail). Every gameplay decision is made by the host in NetworkPlayerCharacter.UniqueItems.
    [DefaultExecutionOrder(210)]
    public sealed class UniqueItemPresentation : MonoBehaviour
    {
        private NetworkPlayerCharacter _player;
        private Transform _hand, _head, _spatulaGrip, _helmet, _grease;
        private TrailRenderer _rush;
        private Material _steel, _wood, _helmetShell, _cage, _gold, _neon;

        public static void Attach(NetworkPlayerCharacter player)
        {
            if (player.GetComponent<UniqueItemPresentation>()) return;
            player.gameObject.AddComponent<UniqueItemPresentation>().Build(player);
        }

        private static Material Make(string name, Color color, float smoothness, float metallic = 0, float glow = 0)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader) { name = name, color = color };
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (glow > 0 && mat.HasProperty("_EmissionColor")) { mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", color * glow); }
            return mat;
        }

        private static Transform Root(string name, Transform parent)
        { var t = new GameObject(name).transform; t.SetParent(parent, false); return t; }

        private static Transform Part(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(type); go.name = name; go.transform.SetParent(parent, false);
            go.transform.localPosition = position; go.transform.localScale = scale; go.transform.localRotation = Quaternion.Euler(euler);
            var collider = go.GetComponent<Collider>(); if (collider) { collider.enabled = false; Destroy(collider); }
            var renderer = go.GetComponent<Renderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        private void Build(NetworkPlayerCharacter player)
        {
            _player = player;
            _steel = Make("Spatula steel", new Color(.78f, .8f, .82f), .75f, .9f);
            _wood = Make("Spatula handle", new Color(.16f, .1f, .07f), .35f);
            _helmetShell = Make("Hockey helmet shell", new Color(.62f, .07f, .08f), .6f);
            _cage = Make("Hockey helmet cage", new Color(.85f, .85f, .82f), .7f, .8f);
            _gold = Make("Cooking oil sheen", new Color(1f, .74f, .18f), .9f, 0, 1.2f);
            _neon = Make("Energy drink trail", new Color(.45f, 1f, .2f), .5f, 0, 2.5f);

            foreach (var t in player.survivorVisualRoot.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (n == "hand_r" || n == "cc_base_r_hand") _hand = t;
                if (n == "head" || n == "cc_base_head" || n == "mixamorig:head") _head = t;
            }

            // Spatula: held like the bat (same socket orientation), blade up along the socket's Y.
            _spatulaGrip = Root("Spatula hand socket", player.survivorVisualRoot.transform);
            Part(_spatulaGrip, "Spatula handle", PrimitiveType.Cube, new Vector3(0, .1f, 0), new Vector3(.032f, .24f, .032f), _wood);
            Part(_spatulaGrip, "Spatula rivets", PrimitiveType.Cube, new Vector3(0, .12f, 0), new Vector3(.036f, .02f, .036f), _steel);
            Part(_spatulaGrip, "Spatula neck", PrimitiveType.Cube, new Vector3(0, .25f, .012f), new Vector3(.018f, .08f, .01f), _steel, new Vector3(-12, 0, 0));
            Part(_spatulaGrip, "Spatula blade", PrimitiveType.Cube, new Vector3(0, .34f, .03f), new Vector3(.11f, .13f, .006f), _steel, new Vector3(-12, 0, 0));

            // Hockey helmet: shell, brim and a wire cage over the face.
            _helmet = Root("Hockey helmet", player.transform);
            Part(_helmet, "Helmet shell", PrimitiveType.Sphere, new Vector3(0, .02f, -.01f), new Vector3(.27f, .2f, .3f), _helmetShell);
            Part(_helmet, "Helmet brim", PrimitiveType.Cube, new Vector3(0, -.03f, .1f), new Vector3(.25f, .03f, .08f), _helmetShell);
            for (int i = 0; i < 3; i++)
                Part(_helmet, "Cage bar", PrimitiveType.Cube, new Vector3(0, -.08f - i * .055f, .15f), new Vector3(.2f, .012f, .012f), _cage);
            foreach (float x in new[] { -.06f, 0f, .06f })
                Part(_helmet, "Cage strut", PrimitiveType.Cube, new Vector3(x, -.14f, .155f), new Vector3(.012f, .15f, .012f), _cage);

            // Cooking oil: a slow golden halo while greased.
            _grease = Root("Cooking oil sheen", player.transform);
            var ring = _grease.gameObject.AddComponent<LineRenderer>(); ring.useWorldSpace = false; ring.loop = true;
            ring.positionCount = 32; ring.startWidth = ring.endWidth = .03f; ring.sharedMaterial = _gold;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i = 0; i < 32; i++) { float a = i * Mathf.PI * 2 / 32; ring.SetPosition(i, new Vector3(Mathf.Cos(a) * .46f, Mathf.Sin(a * 3) * .05f, Mathf.Sin(a) * .46f)); }
            _grease.localPosition = Vector3.up * .95f;

            // Energy drink: a neon trail behind the guest while the rush lasts.
            var trail = Root("Energy drink trail", player.transform); trail.localPosition = new Vector3(0, .9f, -.15f);
            _rush = trail.gameObject.AddComponent<TrailRenderer>();
            _rush.time = .35f; _rush.startWidth = .28f; _rush.endWidth = 0; _rush.sharedMaterial = _neon;
            _rush.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _rush.emitting = false;
        }

        private void LateUpdate()
        {
            if (!_player) return;
            bool visible = _player.IsSpawned && _player.IsAlive.Value && !_player.IsHidden.Value && !_player.IsRecoveryProxy.Value &&
                _player.Role.Value == PlayerRole.Survivor && _player.survivorVisualRoot && _player.survivorVisualRoot.activeInHierarchy;

            bool spatula = visible && _player.HoldingSpatula && _player.EquippedSurvivorWeapon.Value == SurvivorWeapon.Bat;
            _spatulaGrip.gameObject.SetActive(spatula);
            // Drawn a little oversized (like the pickups) so it reads at third-person distance.
            if (spatula) WeaponGrip.Follow(_spatulaGrip, _hand, _player.transform, new Vector3(.32f, 1.1f, .3f), Vector3.zero, new Vector3(0, 90, -90), 1.25f);

            bool helmet = visible && _player.HelmetCharges.Value > 0;
            _helmet.gameObject.SetActive(helmet);
            if (helmet)
            {
                Vector3 top = _head ? _head.position + Vector3.up * .1f : _player.transform.TransformPoint(new Vector3(0, 1.68f, 0));
                _helmet.SetPositionAndRotation(top, Quaternion.Euler(0, _player.transform.eulerAngles.y, 0));
            }

            bool greased = visible && _player.GreaseCharges.Value > 0;
            _grease.gameObject.SetActive(greased);
            if (greased) _grease.Rotate(0, Time.deltaTime * 70, 0, Space.Self);

            _rush.emitting = visible && _player.SugarRushRemaining.Value > 0;
        }

        // A bottle of cooking oil just turned a baby oil hit away.
        public void Repel()
        {
            Vector3 chest = transform.position + Vector3.up * 1.1f;
            CombatImpactEffects.Play(ImpactEffectKind.GreaseRepel, chest, transform.forward);
        }

        private void OnDestroy()
        {
            foreach (var m in new[] { _steel, _wood, _helmetShell, _cage, _gold, _neon }) if (m) Destroy(m);
        }
    }
}
