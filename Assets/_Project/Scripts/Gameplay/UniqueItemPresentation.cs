using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Cosmetic only: shows the shop items a guest is carrying (spatula in hand, hockey helmet, the fryer-oil jug on the
    // hip and in the hand while spilling it, energy-drink trail). Every gameplay decision is made by the host in
    // NetworkPlayerCharacter.UniqueItems.
    [DefaultExecutionOrder(210)]
    public sealed class UniqueItemPresentation : MonoBehaviour
    {
        private NetworkPlayerCharacter _player;
        private Transform _hand, _head, _spatulaGrip, _helmet, _jug;
        private LineRenderer _stream;
        private TrailRenderer _rush;
        private Material _steel, _wood, _helmetShell, _cage, _gold, _neon, _jugPlastic, _jugCap, _jugLabel;
        private SurvivorArms _arms;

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
            _gold = Make("Cooking oil", new Color(1f, .7f, .16f), .92f, 0, .35f);
            _jugPlastic = Make("Fryer jug plastic", new Color(.95f, .9f, .78f), .55f);
            _jugCap = Make("Fryer jug cap", new Color(.75f, .1f, .08f), .45f);
            _jugLabel = Make("Fryer jug label", new Color(.1f, .32f, .16f), .3f);
            _neon = Make("Energy drink trail", new Color(.45f, 1f, .2f), .5f, 0, 2.5f);

            foreach (var t in player.survivorVisualRoot.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (n == "hand_r" || n == "cc_base_r_hand") _hand = t;
                if (n == "head" || n == "cc_base_head" || n == "mixamorig:head") _head = t;
            }
            // CC4 survivors: sockets turned onto the old bone axes, so the spatula and helmet offsets still fit.
            foreach (var t in player.survivorVisualRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "grip_r") _hand = t;
                else if (t.name == "head_socket") _head = t;
            }

            // Spatula: held like the bat (same socket orientation), blade up along the socket's Y.
            _spatulaGrip = Root("Spatula hand socket", player.survivorVisualRoot.transform);
            WeaponModelFactory.Spatula(_spatulaGrip);

            // Hockey helmet: shell, brim and a wire cage over the face.
            _helmet = Root("Hockey helmet", player.transform);
            Part(_helmet, "Helmet shell", PrimitiveType.Sphere, new Vector3(0, .02f, -.01f), new Vector3(.27f, .2f, .3f), _helmetShell);
            Part(_helmet, "Helmet brim", PrimitiveType.Cube, new Vector3(0, -.03f, .1f), new Vector3(.25f, .03f, .08f), _helmetShell);
            for (int i = 0; i < 3; i++)
                Part(_helmet, "Cage bar", PrimitiveType.Cube, new Vector3(0, -.08f - i * .055f, .15f), new Vector3(.2f, .012f, .012f), _cage);
            foreach (float x in new[] { -.06f, 0f, .06f })
                Part(_helmet, "Cage strut", PrimitiveType.Cube, new Vector3(x, -.14f, .155f), new Vector3(.012f, .15f, .012f), _cage);

            // Fryer oil: a two-litre restaurant jug (cream plastic body with the amber oil showing, handle, red cap, green
            // label). Its origin is the handle, so it hangs from the hip clip and sits in the palm the same way.
            _jug = Root("Fryer oil jug", player.transform);
            Part(_jug, "Jug body", PrimitiveType.Cube, new Vector3(0, -.13f, 0), new Vector3(.12f, .19f, .075f), _jugPlastic);
            Part(_jug, "Oil inside", PrimitiveType.Cube, new Vector3(0, -.155f, 0), new Vector3(.122f, .14f, .077f), _gold);
            Part(_jug, "Jug shoulder", PrimitiveType.Capsule, new Vector3(0, -.035f, 0), new Vector3(.11f, .03f, .072f), _jugPlastic, new Vector3(0, 0, 90));
            Part(_jug, "Jug neck", PrimitiveType.Cylinder, new Vector3(.035f, -.005f, 0), new Vector3(.035f, .02f, .035f), _jugPlastic);
            Part(_jug, "Jug cap", PrimitiveType.Cylinder, new Vector3(.035f, .02f, 0), new Vector3(.04f, .012f, .04f), _jugCap);
            Part(_jug, "Handle grip", PrimitiveType.Cube, new Vector3(-.025f, .01f, 0), new Vector3(.06f, .016f, .02f), _jugPlastic);
            Part(_jug, "Handle post", PrimitiveType.Cube, new Vector3(-.052f, -.02f, 0), new Vector3(.014f, .05f, .02f), _jugPlastic);
            Part(_jug, "Label", PrimitiveType.Cube, new Vector3(0, -.13f, .0385f), new Vector3(.1f, .075f, .002f), _jugLabel);
            Part(_jug, "Label stripe", PrimitiveType.Cube, new Vector3(0, -.11f, .0395f), new Vector3(.1f, .012f, .002f), _jugCap);
            // The oil running out of the spout while they pour.
            _stream = Root("Fryer oil stream", player.transform).gameObject.AddComponent<LineRenderer>();
            _stream.positionCount = 2; _stream.startWidth = .03f; _stream.endWidth = .045f; _stream.sharedMaterial = _gold;
            _stream.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; _stream.enabled = false;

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

            bool spatula = visible && _player.HoldingSpatula && _player.EquippedSurvivorWeapon.Value == SurvivorWeapon.Bat && !_player.HandsOccupiedByMechanics;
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

            // The fryer jug: clipped to the back of the left hip, label out. To spill it the left arm swings out and back
            // (IK over whatever the legs are doing, so they keep running) and the jug tips until the oil runs out behind them.
            bool pouring = SurvivorHold.Pouring(_player) && !_player.HandsOccupiedByMechanics;
            bool jug = visible && !_player.HandsOccupiedByMechanics && (_player.GreaseCharges.Value > 0 || pouring);
            _jug.gameObject.SetActive(jug);
            _arms ??= SurvivorArms.Of(_player);
            bool stream = false;
            if (jug)
            {
                var actor = _player.transform;
                Vector3 hipPosition = _arms != null ? _arms.Belt(actor, -1f, .16f) - actor.right * .03f : actor.TransformPoint(new Vector3(-.23f, .9f, -.1f));
                Quaternion hipRotation = actor.rotation * Quaternion.Euler(0f, -90f, 0f);
                if (pouring && _arms != null && _arms.LeftArm)
                {
                    float e = _player.ActionElapsed, length = UniqueItemRules.OilSpillActionSeconds;
                    float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(Mathf.Min(e / .1f, (length - e) / .12f)));
                    float tip = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(e / UniqueItemRules.OilSpillContact));
                    Vector3 hand = actor.position + Vector3.up * .98f - actor.right * .3f - actor.forward * .2f;
                    TwoBoneIK.Solve(_arms.upperL, _arms.lowerL, _arms.handL, hand, Quaternion.identity, -actor.right * .7f - actor.forward * .1f, weight, false);
                    _arms.Palm(actor, false, out var palm, out _);
                    Quaternion tipped = Quaternion.AngleAxis(-125f * tip, actor.right) * hipRotation;
                    _jug.SetPositionAndRotation(Vector3.Lerp(hipPosition, palm, weight), Quaternion.Slerp(hipRotation, tipped, weight));
                    if (tip > .7f && weight > .5f)
                    {
                        Vector3 spout = _jug.TransformPoint(new Vector3(.035f, .03f, 0f));
                        _stream.SetPosition(0, spout);
                        _stream.SetPosition(1, new Vector3(spout.x, actor.position.y + .02f, spout.z) - actor.forward * .08f);
                        stream = true;
                    }
                }
                else _jug.SetPositionAndRotation(hipPosition, hipRotation);
            }
            _stream.enabled = stream;

            _rush.emitting = visible && _player.SugarRushRemaining.Value > 0;
        }

        private void OnDestroy()
        {
            foreach (var m in new[] { _steel, _wood, _helmetShell, _cage, _gold, _neon, _jugPlastic, _jugCap, _jugLabel }) if (m) Destroy(m);
        }
    }
}
