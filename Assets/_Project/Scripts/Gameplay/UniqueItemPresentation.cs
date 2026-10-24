using System.Collections.Generic;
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
        private SurvivorLooks _looks; private Transform _headBone; private MeshFilter _helmetFilter; private Mesh _helmetMesh; private int _helmetLook = -2;

        // A head with no fitted measurements gets an average one, centred on the brow just above the head joint.
        private static readonly Vector3 AverageHead = new Vector3(.1f, .12f, .118f);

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
            _helmetShell = Make("Hockey helmet shell", new Color(.55f, .05f, .06f), .78f);
            _cage = Make("Hockey helmet rim", new Color(.04f, .04f, .045f), .35f);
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

            // Hockey helmet: a shell fitted to the character's own head (SurvivorLooks), hung from the head bone so it turns
            // and nods with it. Rebuilt when the look changes.
            _looks = player.survivorVisualRoot.GetComponent<SurvivorLooks>();
            _headBone = _looks ? _looks.HeadBone : null;
            _helmet = Root("Hockey helmet", player.transform);
            var shell = new GameObject("Helmet shell", typeof(MeshFilter), typeof(MeshRenderer));
            shell.transform.SetParent(_helmet, false);
            _helmetFilter = shell.GetComponent<MeshFilter>();
            var shellRenderer = shell.GetComponent<MeshRenderer>();
            shellRenderer.sharedMaterials = new[] { _helmetShell, _cage };
            shellRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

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
            if (helmet) FitHelmet();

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

        // Sits on this character's own head: parented to the head bone at the measured brow, sized to the measured skull.
        private void FitHelmet()
        {
            var look = _looks ? _looks.Active : null;
            int index = _looks ? _looks.Current : -1;
            bool fitted = look != null && _headBone && look.helmetRadii.sqrMagnitude > 0f;
            if (index != _helmetLook || !_helmetMesh)
            {
                _helmetLook = index;
                if (_helmetMesh) Destroy(_helmetMesh);
                _helmetMesh = HelmetMesh(fitted ? look.helmetRadii : AverageHead);
                _helmetFilter.sharedMesh = _helmetMesh;
                if (fitted)
                {
                    _helmet.SetParent(_headBone, false);
                    _helmet.localPosition = look.helmetCentre; _helmet.localRotation = look.helmetRotation;
                    float metres = _headBone.lossyScale.x;
                    _helmet.localScale = Vector3.one / (metres > 1e-5f ? metres : 1f);
                }
                else _helmet.SetParent(_player.transform, false);
            }
            if (!fitted)
            {
                Vector3 brow = _head ? _head.position + Vector3.up * .07f : _player.transform.TransformPoint(new Vector3(0, 1.62f, 0));
                _helmet.SetPositionAndRotation(brow, Quaternion.Euler(0, _player.transform.eulerAngles.y, 0));
            }
        }

        /// <summary>How far the shell's skirt drops below the brow line (metres) at an angle round the head (0 = the front):
        /// a lip over the forehead, deeper over the ears and deepest at the nape.</summary>
        public static float HelmetSkirt(float azimuth)
        {
            float back = (1f - Mathf.Cos(azimuth)) * .5f;
            return Mathf.Lerp(.014f, .062f, Mathf.SmoothStep(0f, 1f, back));
        }

        /// <summary>How much narrower the shell is at the bottom of the skirt than at the brow (it tucks in over the ears and
        /// nape like a real shell instead of flaring like a bowl): the horizontal radius scale at <paramref name="below"/> m
        /// under the brow.</summary>
        public static float HelmetTuck(float below) => 1f - .14f * Mathf.Clamp01(below / .062f);

        public const float HelmetThickness = .009f;
        private const int HelmetAround = 48, HelmetDome = 12;

        /// <summary>
        /// The shell in its own frame (origin at the brow-line centre, x across, y up, z to the front): an ellipsoid dome over
        /// <paramref name="radii"/>, straight sides down to the skirt, a matching inner surface and a dark rubber rim joining
        /// them. Submesh 0 is the shell, 1 the rim.
        /// </summary>
        public static Mesh HelmetMesh(Vector3 radii)
        {
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var shell = new List<int>(); var rim = new List<int>();
            int rows = HelmetDome + 3;   // skirt bottom, skirt middle, then the dome from the brow to the crown
            Vector3 Point(Vector3 r, int row, int column, out Vector3 normal)
            {
                float a = column * Mathf.PI * 2f / HelmetAround, s = Mathf.Sin(a), c = Mathf.Cos(a);
                if (row < 2)
                {
                    float below = HelmetSkirt(a) * (row == 0 ? 1f : .5f), tuck = HelmetTuck(below);
                    normal = (new Vector3(s / r.x, 0f, c / r.z).normalized + Vector3.down * .25f).normalized;
                    return new Vector3(r.x * s * tuck, -below, r.z * c * tuck);
                }
                // The dome is a little flatter on top than an ellipsoid (a superellipse), the way a shell sits on a skull.
                float lat = (row - 2) * Mathf.PI * .5f / HelmetDome, cl = Mathf.Pow(Mathf.Cos(lat), .85f), sl = Mathf.Pow(Mathf.Sin(lat), 1.15f);
                var p = new Vector3(r.x * cl * s, r.y * sl, r.z * cl * c);
                normal = new Vector3(p.x / (r.x * r.x), p.y / (r.y * r.y), p.z / (r.z * r.z)).normalized;
                return p;
            }
            void Surface(Vector3 r, bool inside)
            {
                int start = vertices.Count;
                for (int row = 0; row < rows; row++)
                    for (int column = 0; column <= HelmetAround; column++)
                    { vertices.Add(Point(r, row, column, out var n)); normals.Add(inside ? -n : n); }
                for (int row = 0; row < rows - 1; row++)
                    for (int column = 0; column < HelmetAround; column++)
                    {
                        int a = start + row * (HelmetAround + 1) + column, b = a + 1, d = a + HelmetAround + 1, e = d + 1;
                        if (inside) shell.AddRange(new[] { a, d, b, b, d, e }); else shell.AddRange(new[] { a, b, d, b, e, d });
                    }
            }
            var inner = new Vector3(radii.x - HelmetThickness, radii.y - HelmetThickness, radii.z - HelmetThickness);
            Surface(radii, false); Surface(inner, true);
            // The rim: a flat band under the skirt from the outer edge to the inner one, plus a thin rubber edge outside.
            int band = vertices.Count;
            for (int column = 0; column <= HelmetAround; column++)
            {
                var o = Point(radii, 0, column, out var n); var i = Point(inner, 0, column, out _);
                vertices.Add(o + n * .0025f + Vector3.up * .007f); normals.Add(n);
                vertices.Add(o + n * .0025f - Vector3.up * .002f); normals.Add(Vector3.down);
                vertices.Add(i - Vector3.up * .002f); normals.Add(Vector3.down);
            }
            for (int column = 0; column < HelmetAround; column++)
            {
                int a = band + column * 3, b = a + 3;
                rim.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                rim.AddRange(new[] { a + 1, a + 2, b + 1, b + 1, a + 2, b + 2 });
            }
            // Three vent slots over the crown, front to back: dark strips laid just proud of the shell.
            foreach (float across in new[] { -.32f, 0f, .32f })
            {
                int start = vertices.Count, steps = 10;
                for (int k = 0; k <= steps; k++)
                {
                    float t = Mathf.Lerp(-.55f, .45f, k / (float)steps);   // fraction of the way from the back to the front
                    foreach (float edge in new[] { -1f, 1f })
                    {
                        // On the dome: horizontal reach h = cos(lat)^.85, height = sin(lat)^1.15 (as in Point).
                        float x = across + edge * .045f, z = t, h = Mathf.Min(.999f, Mathf.Sqrt(x * x + z * z));
                        float cl = Mathf.Pow(h, 1f / .85f), y = Mathf.Pow(Mathf.Sqrt(1f - cl * cl), 1.15f);
                        var p = new Vector3(radii.x * x, radii.y * y, radii.z * z);
                        var n = new Vector3(p.x / (radii.x * radii.x), p.y / (radii.y * radii.y), p.z / (radii.z * radii.z)).normalized;
                        vertices.Add(p + n * .0015f); normals.Add(n);
                    }
                }
                for (int k = 0; k < steps; k++) { int a = start + k * 2; rim.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }); }
            }
            var mesh = new Mesh { name = "Hockey helmet (fitted)" };
            mesh.SetVertices(vertices); mesh.SetNormals(normals);
            mesh.subMeshCount = 2; mesh.SetTriangles(shell, 0); mesh.SetTriangles(rim, 1);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnDestroy()
        {
            if (_helmetMesh) Destroy(_helmetMesh);
            foreach (var m in new[] { _steel, _wood, _helmetShell, _cage, _gold, _neon, _jugPlastic, _jugCap, _jugLabel }) if (m) Destroy(m);
        }
    }
}
