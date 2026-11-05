using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Where and how a receipt's evidence is shown around its replicated floor point. The prop stands on the floor beside that
    /// point (where a guest walks up to), as big as the room lets it, and solid: never in a doorway or plugging a corridor. So
    /// nobody takes it for a weapon to pick up, it has a yellow evidence marker in front, a camera's viewfinder floating round it,
    /// a soft light, a faint beam (stopped by the ceiling) and a ring on the floor, and a tag with the name and one line of satire
    /// that fades in as you come close. Computed from static scenery only, so every peer stages it in the same place.
    /// </summary>
    public static class EvidenceStaging
    {
        // The floor point stays clear (the guest stands there), a person can get by, and a door can still open.
        private const float StandOff = .6f, FrontGap = 1.15f, SideGap = .95f, DoorGap = 1.4f;
        // Full size wherever it fits; a small room gets a smaller prop rather than none.
        private static readonly float[] Scales = { 1f, .85f, .7f, .55f };
        private const float TagNear = 7f, TagFar = 13f, FinderFar = 26f;
        private static Material _glow, _finderGlow;
        private static Mesh _beam, _ring, _finder;

        public sealed class Staged
        {
            public Transform root, model, spinner, finder;
            /// <summary>0..1: how much of its full size the room let it have.</summary>
            public float scale = 1f;
            /// <summary>Middle of the prop in the world, for the HUD's marker.</summary>
            public Vector3 centre;
            public TextMesh name, caption, header;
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
                if (finder != null) finder.gameObject.SetActive(!value);
                if (header != null) header.gameObject.SetActive(!value);
                if (name != null) name.text = value ? "PHOTOGRAPHED" : itemName;
                nameColour = value ? new Color(.66f, .68f, .7f) : new Color(1f, .82f, .32f);
                if (caption != null && value) caption.gameObject.SetActive(false);
            }

            public void Animate(float time, Transform view)
            {
                if (root == null) return;
                float pulse = .5f + .5f * Mathf.Sin(time * 3f);
                if (ring != null) ring.localScale = _ringScale * (1f + .08f * pulse);
                if (light != null) light.intensity = 2.2f + 1f * pulse;
                if (spinner != null) spinner.Rotate(0f, 0f, -14f * Time.deltaTime, Space.Self);
                if (name == null) return;
                float distance = view != null ? Vector3.Distance(view.position, name.transform.position) : 0f;
                if (finder != null && !spent)
                {
                    bool near = distance < FinderFar;
                    if (finder.gameObject.activeSelf != near) finder.gameObject.SetActive(near);
                    if (near) finder.localScale = _finderScale * (1f + .035f * pulse);
                }
                float alpha = 1f - Mathf.InverseLerp(TagNear, TagFar, distance);
                bool visible = alpha > .01f;
                if (name.gameObject.activeSelf != visible) name.gameObject.SetActive(visible);
                if (caption.gameObject.activeSelf != (visible && !spent)) caption.gameObject.SetActive(visible && !spent);
                if (!visible) return;
                name.color = new Color(nameColour.r, nameColour.g, nameColour.b, alpha);
                caption.color = new Color(captionColour.r, captionColour.g, captionColour.b, alpha * .9f);
                if (header != null) { if (header.gameObject.activeSelf != (visible && !spent)) header.gameObject.SetActive(visible && !spent); header.color = new Color(1f, .3f, .24f, alpha); }
            }

            internal Vector3 _ringScale = Vector3.one, _finderScale = Vector3.one;
        }

        public static Staged Stage(Transform parent, int item, Vector3 floor, int seed)
        {
            var staged = new Staged();
            var root = new GameObject("Staged evidence") { layer = 2 }.transform;
            root.SetParent(parent, false);
            staged.root = root;
            bool solid = FindSpot(item, floor, seed, out Vector3 spot, out float yaw, out float scale);
            staged.scale = scale;
            root.SetPositionAndRotation(spot, Quaternion.Euler(0f, yaw, 0f));
            var model = EvidenceModels.BuildWorld(item, root);
            model.localScale = Vector3.one * scale;
            staged.model = model;
            staged.spinner = model.Find("Spinner");
            float top = EvidenceModels.Height(item) * scale;
            Vector2 half = EvidenceModels.Footprint(item) * scale;
            staged.centre = spot + Vector3.up * (top * .5f);
            if (solid) Body(root, item, scale);
            Marker(root, item, half);

            var light = new GameObject("Evidence glow").AddComponent<Light>();
            light.transform.SetParent(root, false); light.transform.localPosition = new Vector3(0f, top + .3f, half.y + .35f);
            light.type = LightType.Point; light.range = 5f + top; light.intensity = 2.6f; light.color = new Color(1f, .86f, .6f);
            light.shadows = LightShadows.None;
            staged.light = light;

            // A faint beam up from the prop, stopped short of the ceiling so it never pokes into the room above.
            float beam = 2.4f;
            if (StaticScenery.Raycast(root.position + Vector3.up * (top + .05f), Vector3.up, beam + .3f, out var ceiling)) beam = Mathf.Max(0f, ceiling.distance - .25f);
            float width = Mathf.Max(half.x, half.y) * 2.4f;
            if (beam > .3f) Glow(root, "Evidence beam", BeamMesh(), new Vector3(0f, top + beam * .5f, 0f), new Vector3(width, beam, width));
            staged._ringScale = Vector3.one * Mathf.Max(half.x, half.y) * 1.3f;
            staged.ring = Glow(root, "Evidence ring", RingMesh(), new Vector3(0f, .012f, 0f), staged._ringScale);

            // The viewfinder: a camera's corners floating round the whole prop, always turned to you. Nothing else in the game has it.
            var finder = Glow(root, "Evidence viewfinder", FinderMesh(), Vector3.up * (top * .56f), Vector3.one, FinderMaterial());
            finder.gameObject.AddComponent<FaceCamera>();
            staged._finderScale = new Vector3(Mathf.Max(half.x, half.y) * 2.5f, top * 1.08f, 1f);
            finder.localScale = staged._finderScale;
            staged.finder = finder;

            // The tag: EVIDENCE, its name in gold, the joke under it, always turned to the camera.
            var tag = new GameObject("Evidence tag").transform;
            // Over the prop; under a low ceiling, out in front of it.
            bool headroom = !StaticScenery.Raycast(root.position + Vector3.up * (top + .05f), Vector3.up, .85f, out _);
            tag.SetParent(root, false); tag.localPosition = headroom ? Vector3.up * (top + .46f) : new Vector3(0f, top * .62f, half.y + .45f);
            tag.gameObject.AddComponent<FaceCamera>();
            staged.nameColour = new Color(1f, .82f, .32f); staged.captionColour = new Color(1f, 1f, 1f);
            staged.itemName = ReceiptRules.ItemName(item);
            staged.header = ReceiptWorldPresenter.Sign(tag, "EVIDENCE", Vector3.up * .24f, .017f, new Color(1f, .3f, .24f));
            staged.name = ReceiptWorldPresenter.Sign(tag, staged.itemName, Vector3.up * .08f, .017f, staged.nameColour);
            staged.caption = ReceiptWorldPresenter.Sign(tag, ReceiptRules.ItemCaption(item), Vector3.down * .05f, .0078f, staged.captionColour);
            return staged;
        }

        /// <summary>
        /// A place on the floor beside <paramref name="floor"/> for the prop: the biggest size that fits, on level clear floor, in
        /// view of the floor point and facing it, clear of doors, leaving room to walk past. False when nothing passes: it then
        /// stands small and without collision right at the floor point, so it can never block anything.
        /// </summary>
        public static bool FindSpot(int item, Vector3 floor, int seed, out Vector3 spot, out float yaw, out float scale)
        {
            Vector2 full = EvidenceModels.Footprint(item);
            float height = EvidenceModels.Height(item), start = Hash(floor, seed) * 360f;
            foreach (float s in Scales)
            {
                Vector2 half = full * s;
                float offset = Mathf.Max(half.x, half.y) + StandOff;
                for (int k = 0; k < 12; k++)
                {
                    Vector3 away = Quaternion.Euler(0f, start + k * 30f, 0f) * Vector3.forward;
                    Vector3 probe = floor + away * offset;
                    if (!StaticScenery.Raycast(probe + Vector3.up * .6f, Vector3.down, 1.2f, out var hit) || Mathf.Abs(hit.point.y - floor.y) > .15f || hit.normal.y < .95f) continue;
                    var facing = Quaternion.LookRotation(-away);
                    if (BarricadeAt(hit.point, Mathf.Max(half.x, half.y) + .2f) || !Flat(hit.point, facing, half) ||
                        StaticScenery.Blocked(hit.point + Vector3.up * (height * s * .5f + .06f), new Vector3(half.x, height * s * .5f, half.y), facing) ||
                        StaticScenery.Between(floor + Vector3.up * 1.2f, hit.point + Vector3.up * Mathf.Min(1.2f, height * s * .6f)) ||
                        NearDoor(hit.point, Mathf.Max(half.x, half.y) + DoorGap) || !RoomToPass(floor, hit.point, facing, half)) continue;
                    spot = hit.point; yaw = facing.eulerAngles.y; scale = s;
                    return true;
                }
            }
            spot = StaticScenery.Raycast(floor + Vector3.up * .5f, Vector3.down, 1.5f, out var under) ? under.point : floor;
            yaw = start; scale = Scales[Scales.Length - 1];
            return false;
        }

        // Somebody can still get by: across from the prop past the floor point, and round at least one side of it.
        private static bool RoomToPass(Vector3 floor, Vector3 at, Quaternion facing, Vector2 half)
        {
            Vector3 waist = Vector3.up * .9f, front = facing * Vector3.forward, side = facing * Vector3.right;
            float across = StaticScenery.Raycast(floor + waist, front, FrontGap, out var hit) ? hit.distance : FrontGap;
            if (across + StandOff < FrontGap) return false;
            bool left = !StaticScenery.Raycast(at + waist, -side, half.x + SideGap, out _);
            bool right = !StaticScenery.Raycast(at + waist, side, half.x + SideGap, out _);
            return left || right;
        }

        private static bool NearDoor(Vector3 point, float reach)
        {
            foreach (var door in Object.FindObjectsByType<Interaction.DoorInteractable>(FindObjectsSortMode.None))
                if (door != null && (door.transform.position - point).sqrMagnitude < reach * reach) return true;
            return false;
        }

        // What you can't walk through: on the Default layer, so it blocks sight and movement like any wall, with a kinematic body
        // so StaticScenery passes over it (evidence that came out later mustn't change where the next prop is staged). Routes go
        // round it the same way they go round a Starlink.
        private static void Body(Transform root, int item, float scale)
        {
            var solid = EvidenceModels.Solid(item);
            var go = new GameObject("Evidence body");
            go.transform.SetParent(root, false);
            go.transform.localPosition = solid.center * scale;
            var box = go.AddComponent<BoxCollider>();
            box.size = solid.size * scale;
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true; body.useGravity = false;
            var obstacle = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            obstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box; obstacle.size = solid.size * scale;
            obstacle.carving = true; obstacle.carveOnlyStationary = true;
        }

        // The yellow folded card crime scenes use, on the floor in front of the prop, with the prop's letter.
        private static void Marker(Transform root, int item, Vector2 half)
        {
            var yellow = Material("MarkerYellow", new Color(.98f, .8f, .06f), .4f);
            var tent = WeaponModelFactory.Root(root, "Evidence marker");
            tent.localPosition = new Vector3(-half.x * .62f, 0f, half.y + .12f);
            tent.localRotation = Quaternion.Euler(0f, 14f, 0f);
            foreach (float s in new[] { 1f, -1f })
            {
                var leaf = WeaponModelFactory.Box(tent, "Marker leaf", new Vector3(0f, .13f, s * .05f), new Vector3(.26f, .28f, .006f), "Hidden", .002f, new Vector3(-s * 20f, 0f, 0f));
                leaf.GetComponent<Renderer>().sharedMaterial = yellow;
            }
            var ink = new Color(.06f, .05f, .03f);
            var letter = ReceiptWorldPresenter.Sign(tent, EvidenceModels.MarkerLetter(item), new Vector3(0f, .16f, .045f), .024f, ink);
            letter.transform.localRotation = Quaternion.Euler(20f, 180f, 0f);
            var word = ReceiptWorldPresenter.Sign(tent, "EVIDENCE", new Vector3(0f, .05f, .087f), .0088f, ink);
            word.transform.localRotation = Quaternion.Euler(20f, 180f, 0f);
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

        private static Transform Glow(Transform root, string name, Mesh mesh, Vector3 position, Vector3 scale, Material material = null)
        {
            var go = new GameObject(name) { layer = 2 };
            go.transform.SetParent(root, false); go.transform.localPosition = position; go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            if (_glow == null) _glow = Resources.Load<Material>("Vfx/Vfx_Spark");
            renderer.sharedMaterial = material != null ? material : _glow;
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

        // The viewfinder's corners and its REC dot, in a unit square centred on the origin. Drawn over everything near it: it has to
        // read against the prop it frames, and it's what says "take a picture of this".
        private static Mesh FinderMesh()
        {
            if (_finder != null) return _finder;
            var vertices = new System.Collections.Generic.List<Vector3>();
            var colours = new System.Collections.Generic.List<Color>();
            var uv = new System.Collections.Generic.List<Vector2>();
            var triangles = new System.Collections.Generic.List<int>();
            void Quad(float x0, float y0, float x1, float y1, Color c)
            {
                int n = vertices.Count;
                vertices.Add(new Vector3(x0, y0)); vertices.Add(new Vector3(x1, y0)); vertices.Add(new Vector3(x1, y1)); vertices.Add(new Vector3(x0, y1));
                for (int i = 0; i < 4; i++) { colours.Add(c); uv.Add(new Vector2(.5f, .5f)); }
                triangles.AddRange(new[] { n, n + 2, n + 1, n, n + 3, n + 2 });
            }
            const float e = .5f, arm = .17f, t = .014f;
            Color white = new Color(1f, 1f, 1f, .95f);
            foreach (float sx in new[] { -1f, 1f })
                foreach (float sy in new[] { -1f, 1f })
                {
                    Quad(sx * e, sy * e, sx * (e - arm), sy * (e - t * 1.6f), white);
                    Quad(sx * e, sy * e, sx * (e - t), sy * (e - arm), white);
                }
            Quad(-e + .05f, e - .1f, -e + .09f, e - .06f, new Color(1f, .15f, .12f, 1f));
            _finder = new Mesh { name = "Evidence viewfinder" };
            _finder.SetVertices(vertices); _finder.SetColors(colours); _finder.SetUVs(0, uv); _finder.SetTriangles(triangles, 0);
            _finder.RecalculateBounds();
            return _finder;
        }

        private static Material FinderMaterial()
        {
            if (_finderGlow != null) return _finderGlow;
            if (_glow == null) _glow = Resources.Load<Material>("Vfx/Vfx_Spark");
            _finderGlow = new Material(_glow) { name = "Evidence viewfinder", renderQueue = 3100 };
            return _finderGlow;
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
