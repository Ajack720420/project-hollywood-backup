using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Where and how a receipt's evidence prop is shown around its replicated floor point. A prop that fits goes on the
    /// nearest table, counter, desk or bar top within reach (flat, clear above, in view of the floor point); anything
    /// else sits on a taped-up box marked DIDDY — PERSONAL, so nothing lies flat on the grass. Over it: a soft gold light,
    /// a faint beam (stopped by the ceiling) and a ring on the surface, and a tag with the name and one line of satire
    /// that fades in as you come close. Computed from static scenery only, so every peer stages it in the same place.
    /// </summary>
    public static class EvidenceStaging
    {
        // Tables and counters (seat height to bar height above the floor), searched in rings out to arm's reach of the floor point.
        public const float MinLift = .38f, MaxLift = 1.25f;
        private static readonly float[] Rings = { .5f, .75f, 1f };
        private const float TagNear = 6f, TagFar = 11f;
        private static Material _glow;
        private static Mesh _beam, _ring;

        public sealed class Staged
        {
            public Transform root;
            public bool onSurface;
            public TextMesh name, caption;
            public Transform ring;
            public Light light;
            internal Color nameColour, captionColour;
            /// <summary>Photographed already: it stays where it stands, without its glow, tagged PHOTOGRAPHED.</summary>
            public bool spent;
            internal string itemName;

            public void SetSpent(bool value)
            {
                if (spent == value) return;
                spent = value;
                if (ring != null) ring.gameObject.SetActive(!value);
                if (light != null) light.gameObject.SetActive(!value);
                if (name != null) name.text = value ? "PHOTOGRAPHED" : itemName;
                nameColour = value ? new Color(.66f, .68f, .7f) : new Color(1f, .82f, .32f);
                if (caption != null && value) caption.gameObject.SetActive(false);
            }

            public void Animate(float time, Transform view)
            {
                if (root == null) return;
                float pulse = .5f + .5f * Mathf.Sin(time * 3f);
                if (ring != null) ring.localScale = Vector3.one * (1f + .12f * pulse);
                if (light != null) light.intensity = 1.3f + .7f * pulse;
                if (name == null) return;
                float distance = view != null ? Vector3.Distance(view.position, name.transform.position) : 0f;
                float alpha = 1f - Mathf.InverseLerp(TagNear, TagFar, distance);
                bool visible = alpha > .01f;
                if (name.gameObject.activeSelf != visible) name.gameObject.SetActive(visible);
                if (caption.gameObject.activeSelf != (visible && !spent)) caption.gameObject.SetActive(visible && !spent);
                if (!visible) return;
                name.color = new Color(nameColour.r, nameColour.g, nameColour.b, alpha);
                caption.color = new Color(captionColour.r, captionColour.g, captionColour.b, alpha * .9f);
            }
        }

        public static Staged Stage(Transform parent, int item, Vector3 floor, int seed)
        {
            var staged = new Staged();
            var root = new GameObject("Staged evidence") { layer = 2 }.transform;
            root.SetParent(parent, false);
            staged.root = root;
            float yaw = Hash(floor, seed) * 360f, surfaceYaw = 0f;
            Vector3 surface = floor;
            staged.onSurface = !ReceiptRules.ItemOnFloor(item) && FindSurface(item, floor, seed, out surface, out surfaceYaw);
            float lift = 0f;
            if (staged.onSurface) root.SetPositionAndRotation(surface, Quaternion.Euler(0f, surfaceYaw, 0f));
            else
            {
                Vector3 ground = FindFloor(item, floor, yaw);
                root.SetPositionAndRotation(ground, Quaternion.Euler(0f, yaw, 0f));
                if (!ReceiptRules.ItemOnFloor(item)) lift = Pedestal(root);
            }
            var model = EvidenceModels.BuildWorld(item, root);
            model.localPosition = Vector3.up * lift;
            float top = lift + EvidenceModels.Height(item);

            var light = new GameObject("Evidence glow").AddComponent<Light>();
            light.transform.SetParent(root, false); light.transform.localPosition = new Vector3(0f, top + .35f, .25f);
            light.type = LightType.Point; light.range = 2.8f; light.intensity = 1.6f; light.color = new Color(1f, .8f, .4f);
            light.shadows = LightShadows.None;
            staged.light = light;

            // A faint beam up from the prop, stopped short of the ceiling so it never pokes into the room above.
            float beam = 1.9f;
            if (StaticScenery.Raycast(root.position + Vector3.up * (top + .05f), Vector3.up, beam + .3f, out var ceiling)) beam = Mathf.Max(0f, ceiling.distance - .25f);
            // From the surface it stands on, up past the prop.
            float length = top - lift + beam;
            if (beam > .3f) Glow(root, "Evidence beam", BeamMesh(), new Vector3(0f, lift + length * .5f, 0f), new Vector3(1f, length, 1f));
            staged.ring = Glow(root, "Evidence ring", RingMesh(), new Vector3(0f, lift + .012f, 0f), Vector3.one * Mathf.Max(EvidenceModels.Footprint(item).x, EvidenceModels.Footprint(item).y) * 1.6f);

            // The tag: name in gold, the joke under it, always turned to the camera.
            var tag = new GameObject("Evidence tag").transform;
            tag.SetParent(root, false); tag.localPosition = Vector3.up * (top + .38f);
            tag.gameObject.AddComponent<FaceCamera>();
            staged.nameColour = new Color(1f, .82f, .32f); staged.captionColour = new Color(1f, 1f, 1f);
            staged.itemName = ReceiptRules.ItemName(item);
            staged.name = ReceiptWorldPresenter.Sign(tag, staged.itemName, Vector3.up * .06f, .012f, staged.nameColour);
            staged.caption = ReceiptWorldPresenter.Sign(tag, ReceiptRules.ItemCaption(item), Vector3.down * .03f, .0058f, staged.captionColour);
            return staged;
        }

        /// <summary>
        /// The nearest flat, clear, static surface at table-to-bar height within reach of <paramref name="floor"/> that is in
        /// view of it, with the prop turned to face the floor point (where the guest walks up from).
        /// </summary>
        public static bool FindSurface(int item, Vector3 floor, int seed, out Vector3 top, out float yaw)
        {
            top = floor; yaw = 0f;
            Vector2 half = EvidenceModels.Footprint(item);
            float height = EvidenceModels.Height(item), start = Hash(floor, seed) * 360f;
            foreach (float radius in Rings)
                for (int k = 0; k < 12; k++)
                {
                    Vector3 probe = floor + Quaternion.Euler(0f, start + k * 30f, 0f) * Vector3.forward * radius;
                    if (!StaticScenery.Raycast(probe + Vector3.up * (MaxLift + .6f), Vector3.down, MaxLift + .6f, out var hit)) continue;
                    float lift = hit.point.y - floor.y;
                    if (lift < MinLift || lift > MaxLift || hit.normal.y < .95f) continue;
                    Vector3 toFloor = floor - hit.point; toFloor.y = 0f;
                    var facing = Quaternion.LookRotation(toFloor.sqrMagnitude > .0001f ? toFloor.normalized : Vector3.forward);
                    if (BarricadeAt(hit.point, Mathf.Max(half.x, half.y)) || !Flat(hit.point, facing, half) ||
                        StaticScenery.Blocked(hit.point + Vector3.up * (height * .5f + .03f), new Vector3(half.x, height * .5f, half.y), facing) ||
                        StaticScenery.Between(floor + Vector3.up * 1.2f, hit.point + Vector3.up * .15f)) continue;
                    top = hit.point; yaw = facing.eulerAngles.y;
                    return true;
                }
            return false;
        }

        // On the floor: the floor point itself if the prop (and the box it may stand on) has room there, else the nearest
        // clear patch of the same floor within reach, so it never sits inside a bar stool or an arcade cabinet.
        private static Vector3 FindFloor(int item, Vector3 floor, float yaw)
        {
            Vector2 half = EvidenceModels.Footprint(item);
            float height = EvidenceModels.Height(item) + (ReceiptRules.ItemOnFloor(item) ? 0f : .4f);
            var facing = Quaternion.Euler(0f, yaw, 0f);
            foreach (float radius in new[] { 0f, .45f, .8f, 1.1f })
                for (int k = 0; k < (radius == 0f ? 1 : 10); k++)
                {
                    Vector3 p = floor + Quaternion.Euler(0f, k * 36f, 0f) * Vector3.forward * radius;
                    if (!StaticScenery.Raycast(p + Vector3.up * .5f, Vector3.down, 1.2f, out var hit) || Mathf.Abs(hit.point.y - floor.y) > .2f ||
                        BarricadeAt(hit.point, Mathf.Max(half.x, half.y) + .1f)) continue;
                    if (!StaticScenery.Blocked(hit.point + Vector3.up * (height * .5f + .04f), new Vector3(Mathf.Max(half.x, .31f), height * .5f, Mathf.Max(half.y, .25f)), facing)) return hit.point;
                }
            return StaticScenery.Raycast(floor + Vector3.up * .5f, Vector3.down, 1.5f, out var under) ? under.point : floor;
        }

        // Barricades are left out of StaticScenery (they move), so ask the match: not inside one, nor where one will fall.
        private static bool BarricadeAt(Vector3 point, float pad) =>
            Networking.MatchStateNetwork.Instance != null && Networking.MatchStateNetwork.Instance.NearBarricade(point, pad);

        // All four corners of the footprint land on the same surface.
        private static bool Flat(Vector3 centre, Quaternion facing, Vector2 half)
        {
            foreach (var corner in new[] { new Vector3(half.x, 0f, half.y), new Vector3(-half.x, 0f, half.y), new Vector3(half.x, 0f, -half.y), new Vector3(-half.x, 0f, -half.y) })
            {
                Vector3 p = centre + facing * corner;
                if (!StaticScenery.Raycast(p + Vector3.up * .25f, Vector3.down, .4f, out var hit) || Mathf.Abs(hit.point.y - centre.y) > .02f) return false;
            }
            return true;
        }

        // A taped cardboard box to stand the evidence on when there is no furniture near. Returns its height.
        private static float Pedestal(Transform root)
        {
            const float h = .4f;
            var card = Material("Cardboard", new Color(.62f, .47f, .3f));
            var t = WeaponModelFactory.Box(root, "Evidence box", new Vector3(0f, h * .5f, 0f), new Vector3(.62f, h, .5f), "Hidden", .01f);
            t.GetComponent<Renderer>().sharedMaterial = card;
            var tape = WeaponModelFactory.Box(root, "Packing tape", new Vector3(0f, h + .001f, 0f), new Vector3(.08f, .003f, .51f), "Hidden", .001f);
            tape.GetComponent<Renderer>().sharedMaterial = Material("Tape", new Color(.75f, .62f, .4f), .7f);
            var ink = new Color(.12f, .08f, .05f);
            var label = ReceiptWorldPresenter.Sign(root, "DIDDY — PERSONAL", new Vector3(0f, .25f, .253f), .0105f, ink);
            label.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var warn = ReceiptWorldPresenter.Sign(root, "DO NOT OPEN. SERIOUSLY.", new Vector3(0f, .15f, .253f), .006f, new Color(.6f, .06f, .04f));
            warn.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var back = ReceiptWorldPresenter.Sign(root, "FRAGILE  ·  THIS SIDE UP", new Vector3(0f, .2f, -.253f), .007f, ink);
            back.transform.localRotation = Quaternion.identity;
            return h;
        }

        private static Transform Glow(Transform root, string name, Mesh mesh, Vector3 position, Vector3 scale)
        {
            var go = new GameObject(name) { layer = 2 };
            go.transform.SetParent(root, false); go.transform.localPosition = position; go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            if (_glow == null) _glow = Resources.Load<Material>("Vfx/Vfx_Spark");
            renderer.sharedMaterial = _glow;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            return go.transform;
        }

        // An open tube, height 1 centred on its origin, gold at the foot fading to nothing at the top. The additive spark
        // material samples the middle of its soft dot, so the vertex colour alone sets the glow.
        private static Mesh BeamMesh()
        {
            if (_beam != null) return _beam;
            const int sides = 20; const float radius = .09f;
            var vertices = new Vector3[(sides + 1) * 2]; var colours = new Color[vertices.Length]; var uv = new Vector2[vertices.Length];
            var triangles = new int[sides * 6];
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                vertices[i] = new Vector3(Mathf.Cos(a) * radius, -.5f, Mathf.Sin(a) * radius);
                vertices[i + sides + 1] = new Vector3(Mathf.Cos(a) * radius * .6f, .5f, Mathf.Sin(a) * radius * .6f);
                colours[i] = new Color(1f, .78f, .35f, .2f); colours[i + sides + 1] = new Color(1f, .78f, .35f, 0f);
                uv[i] = uv[i + sides + 1] = new Vector2(.5f, .5f);
            }
            for (int i = 0; i < sides; i++)
            {
                int a = i, b = i + 1, c = i + sides + 1, d = i + sides + 2;
                triangles[i * 6] = a; triangles[i * 6 + 1] = c; triangles[i * 6 + 2] = b;
                triangles[i * 6 + 3] = b; triangles[i * 6 + 4] = c; triangles[i * 6 + 5] = d;
            }
            _beam = new Mesh { name = "Evidence beam", vertices = vertices, colors = colours, uv = uv, triangles = triangles };
            _beam.RecalculateBounds();
            return _beam;
        }

        // A flat ring, radius about 1 (scaled to the footprint), brightest at its middle band.
        private static Mesh RingMesh()
        {
            if (_ring != null) return _ring;
            const int sides = 40;
            float[] radii = { .8f, .92f, 1f };
            float[] alpha = { 0f, .55f, 0f };
            var vertices = new Vector3[(sides + 1) * 3]; var colours = new Color[vertices.Length]; var uv = new Vector2[vertices.Length];
            var triangles = new int[sides * 12];
            for (int band = 0; band < 3; band++)
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides; int v = band * (sides + 1) + i;
                    vertices[v] = new Vector3(Mathf.Cos(a) * radii[band], 0f, Mathf.Sin(a) * radii[band]);
                    colours[v] = new Color(1f, .8f, .4f, alpha[band]); uv[v] = new Vector2(.5f, .5f);
                }
            int t = 0;
            for (int band = 0; band < 2; band++)
                for (int i = 0; i < sides; i++)
                {
                    int a = band * (sides + 1) + i, b = a + 1, c = a + sides + 1, d = c + 1;
                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            _ring = new Mesh { name = "Evidence ring", vertices = vertices, colors = colours, uv = uv, triangles = triangles };
            _ring.RecalculateBounds();
            return _ring;
        }

        private static readonly System.Collections.Generic.Dictionary<string, Material> Materials = new System.Collections.Generic.Dictionary<string, Material>();
        private static Material Material(string name, Color color, float smoothness = .15f)
        {
            if (Materials.TryGetValue(name, out var cached) && cached != null) return cached;
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { name = "Evidence " + name };
            material.SetColor("_BaseColor", color); material.SetFloat("_Smoothness", smoothness);
            return Materials[name] = material;
        }

        // 0..1 from the floor point and slot, the same on every peer.
        private static float Hash(Vector3 p, int seed)
        {
            unchecked
            {
                int h = Mathf.RoundToInt(p.x * 10f) * 73856093 ^ Mathf.RoundToInt(p.z * 10f) * 19349663 ^ seed * 83492791;
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (h & 0xffff) / 65535f;
            }
        }
    }
}
