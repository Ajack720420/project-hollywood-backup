using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The open world's trees (HangoutWorldBuilder.Lands): tens of thousands of them along the roads, drawn with GPU
    /// instancing a cell at a time instead of as scene objects, so the scene stays small and loads fast on a phone. Near
    /// cells draw the real model, far cells a cheap stand-in (a cone or a blob), and past the draw distance nothing (the
    /// fog has them by then). Every peer adds a trunk collider per tree, so cars and people stop at them.
    /// The placements come from a binary file the builder writes (kind, position, yaw, scale per tree).
    /// </summary>
    [DefaultExecutionOrder(150)]
    public sealed class WorldScatter : MonoBehaviour
    {
        [Serializable]
        public sealed class Part
        {
            public Mesh mesh;
            public Material[] materials = new Material[0];
            /// <summary>The model's own offset from the tree's foot (imported models carry a rotation and scale on their parts).</summary>
            public Matrix4x4 local = Matrix4x4.identity;
            public bool castShadows = true;
        }

        [Serializable]
        public sealed class Kind
        {
            public string name;
            public Part[] near = new Part[0];
            public Part[] far = new Part[0];
            /// <summary>Trunk collider: radius and height at scale 1 (zero radius: no collider, e.g. bushes).</summary>
            public float trunkRadius = .3f, trunkHeight = 6f;
            /// <summary>Optional per-kind draw cutoff (0 = use global drawDistance); undergrowth culls sooner than tall trees.</summary>
            public float maxDistance;
        }

        public Kind[] kinds = new Kind[0];
        public TextAsset placements;
        public float drawDistance = 380f, nearDistance = 300f, shadowDistance = 80f;
        public float phoneDrawDistance = 170f, phoneNearDistance = 55f;
        public const float CellSize = 128f;

        private sealed class Cell
        {
            public Vector3 centre;
            public List<Matrix4x4>[] perKind;
            public Matrix4x4[][] near, far;   // per kind, per part: one flat array of instance matrices each
        }

        private readonly Dictionary<long, Cell> _cells = new Dictionary<long, Cell>();
        private readonly List<Cell> _cellList = new List<Cell>();
        private Matrix4x4[] _batch = new Matrix4x4[1023];
        private bool _phone;
        public int TreeCount { get; private set; }
        public int ColliderCount { get; private set; }
        public int DrawnLastFrame { get; private set; }

        private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        private bool _loaded;

        private void Awake()
        {
            _phone = Application.isMobilePlatform || PhoneEmulation;
            Load();
            BuildColliders();
        }

        /// <summary>Loads the placements for drawing outside play mode (review shots); no colliders.</summary>
        public void Prepare() { if (!_loaded) Load(); }

        /// <summary>The phone profile on a PC (PH_EMULATE_PHONE=1), for the phone draw survey.</summary>
        private static bool PhoneEmulation => Environment.GetEnvironmentVariable("PH_EMULATE_PHONE") == "1";

        /// <summary>Reads the placements: int count, then per tree byte kind, float x, y, z, yaw (degrees), scale.</summary>
        public static List<(int kind, Vector3 at, float yaw, float scale)> Read(byte[] bytes)
        {
            var list = new List<(int, Vector3, float, float)>();
            if (bytes == null || bytes.Length < 4) return list;
            using (var reader = new BinaryReader(new MemoryStream(bytes)))
            {
                int count = reader.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    int kind = reader.ReadByte();
                    var at = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    float yaw = reader.ReadSingle(), scale = reader.ReadSingle();
                    list.Add((kind, at, yaw, scale));
                }
            }
            return list;
        }

        public static byte[] Write(IList<(int kind, Vector3 at, float yaw, float scale)> trees)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(trees.Count);
                foreach (var t in trees)
                {
                    writer.Write((byte)t.kind); writer.Write(t.at.x); writer.Write(t.at.y); writer.Write(t.at.z); writer.Write(t.yaw); writer.Write(t.scale);
                }
                writer.Flush();
                return stream.ToArray();
            }
        }

        private void Load()
        {
            _loaded = true;
            _cells.Clear(); _cellList.Clear();
            if (placements == null || kinds == null || kinds.Length == 0) return;
            var trees = Read(placements.bytes);
            TreeCount = trees.Count;
            foreach (var (kind, at, yaw, scale) in trees)
            {
                if (kind < 0 || kind >= kinds.Length) continue;
                int cx = Mathf.FloorToInt(at.x / CellSize), cz = Mathf.FloorToInt(at.z / CellSize);
                long key = Key(cx, cz);
                if (!_cells.TryGetValue(key, out var cell))
                {
                    cell = new Cell { centre = new Vector3((cx + .5f) * CellSize, at.y, (cz + .5f) * CellSize), perKind = new List<Matrix4x4>[kinds.Length] };
                    _cells[key] = cell; _cellList.Add(cell);
                }
                (cell.perKind[kind] ??= new List<Matrix4x4>()).Add(Matrix4x4.TRS(at, Quaternion.Euler(0f, yaw, 0f), Vector3.one * scale));
            }
            // Flatten: the instance matrix of every part of every tree, ready to hand to the GPU.
            foreach (var cell in _cellList)
            {
                cell.near = new Matrix4x4[kinds.Length][]; cell.far = new Matrix4x4[kinds.Length][];
                float y = 0f; int n = 0;
                for (int k = 0; k < kinds.Length; k++)
                {
                    var roots = cell.perKind[k];
                    if (roots == null) continue;
                    foreach (var m in roots) { y += m.m13; n++; }
                }
                if (n > 0) cell.centre.y = y / n;
            }
        }

        private void BuildColliders()
        {
            ColliderCount = 0;
            foreach (var cell in _cellList)
            {
                GameObject holder = null;
                for (int k = 0; k < kinds.Length; k++)
                {
                    var roots = cell.perKind[k];
                    if (roots == null || kinds[k].trunkRadius <= 0f) continue;
                    if (holder == null)
                    {
                        holder = new GameObject("Tree trunks");
                        holder.transform.SetParent(transform, false);
                        holder.isStatic = true;
                    }
                    foreach (var m in roots)
                    {
                        float scale = m.lossyScale.x;
                        var capsule = holder.AddComponent<CapsuleCollider>();
                        float height = kinds[k].trunkHeight * scale, radius = Mathf.Max(.12f, kinds[k].trunkRadius * scale);
                        capsule.center = new Vector3(m.m03, m.m13 + height * .5f, m.m23);
                        capsule.radius = radius; capsule.height = Mathf.Max(height, radius * 2f); capsule.direction = 1;
                        ColliderCount++;
                    }
                }
            }
        }

        private void LateUpdate()
        {
            DrawnLastFrame = 0;
            var cam = Camera.main;
            if (cam == null || kinds == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            Draw(cam.transform.position, cam);
        }

        /// <summary>Draws every cell in reach of a point (for a camera, or a review tool's own camera) with GPU instancing.</summary>
        public void Draw(Vector3 view, Camera camera) => ForVisible(view, camera, DrawPart);

        /// <summary>
        /// Review tools outside play mode: the trees a view would draw, as plain renderers under one object, to destroy after
        /// the shot. Instanced draws queued outside play mode pile up from shot to shot (the frame never ends), and draws aimed
        /// at a single camera are not drawn by a render request at all, so review shots use real renderers instead.
        /// </summary>
        public GameObject BuildPreview(Vector3 view, Camera camera)
        {
            var holder = new GameObject("Tree preview (review shot)");
            Material hidden = null;
            ForVisible(view, camera, (part, roots, shadows) =>
            {
                if (part.mesh == null) return;
                var materials = (Material[])part.materials.Clone();
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] == null) materials[i] = hidden ??= HiddenMaterial();
                foreach (var root in roots)
                {
                    var m = root * part.local;
                    var go = new GameObject(part.mesh.name);
                    go.transform.SetParent(holder.transform, false);
                    go.transform.SetPositionAndRotation(m.GetPosition(), m.rotation);
                    go.transform.localScale = m.lossyScale;
                    go.AddComponent<MeshFilter>().sharedMesh = part.mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterials = materials;
                    r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    DrawnLastFrame += 1;
                }
            });
            return holder;
        }

        // A submesh a kind leaves out (a bare snag's needles) still needs a material on a plain renderer: one that clips away.
        private static Material HiddenMaterial()
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = "Tree preview: hidden" };
            m.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0f)); m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", .5f);
            m.EnableKeyword("_ALPHATEST_ON");
            return m;
        }

        private void ForVisible(Vector3 view, Camera camera, Action<Part, List<Matrix4x4>, bool> draw)
        {
            float reach = _phone ? phoneDrawDistance : drawDistance, nearReach = _phone ? phoneNearDistance : nearDistance;
            float far2 = (reach + CellSize * .71f) * (reach + CellSize * .71f);
            var planes = camera != null ? GeometryUtility.CalculateFrustumPlanes(camera) : null;
            foreach (var cell in _cellList)
            {
                Vector3 d = cell.centre - view; d.y = 0f;
                float dist2 = d.sqrMagnitude;
                if (dist2 > far2) continue;
                if (planes != null && !GeometryUtility.TestPlanesAABB(planes, new Bounds(cell.centre + Vector3.up * 8f, new Vector3(CellSize, 60f, CellSize)))) continue;
                float dist = Mathf.Sqrt(dist2);
                bool near = dist < nearReach + CellSize * .5f;
                bool shadows = !_phone && dist < shadowDistance + CellSize * .5f;
                for (int k = 0; k < kinds.Length; k++)
                {
                    var roots = cell.perKind[k];
                    if (roots == null || roots.Count == 0) continue;
                    if (kinds[k].maxDistance > 0f)
                    {
                        float kindReach = _phone ? kinds[k].maxDistance * .48f : kinds[k].maxDistance;
                        if (dist > kindReach + CellSize * .55f) continue;
                    }
                    var parts = near || kinds[k].far.Length == 0 ? kinds[k].near : kinds[k].far;
                    foreach (var part in parts) draw(part, roots, shadows && part.castShadows);
                }
            }
        }

        private void DrawPart(Part part, List<Matrix4x4> roots, bool shadows)
        {
            if (part.mesh == null) return;
            int sub = Mathf.Min(part.mesh.subMeshCount, part.materials.Length);
            for (int start = 0; start < roots.Count; start += _batch.Length)
            {
                int count = Mathf.Min(_batch.Length, roots.Count - start);
                for (int i = 0; i < count; i++) _batch[i] = roots[start + i] * part.local;
                for (int s = 0; s < sub; s++)
                {
                    var material = part.materials[s];
                    if (material == null) continue;
                    var rp = new RenderParams(material)
                    {
                        shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                        receiveShadows = true, camera = null, layer = gameObject.layer,
                    };
                    Graphics.RenderMeshInstanced(rp, part.mesh, s, _batch, count);
                    DrawnLastFrame += count;
                }
            }
        }
    }
}
