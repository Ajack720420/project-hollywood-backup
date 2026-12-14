using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// The body's bind pose (T-pose) in one fixed frame, whatever pose, scale or mesh axes the instance has: meters,
    /// +X = the character's right, +Y up, +Z forward. Read from the mesh and its bind poses only, so it is the same for a
    /// prefab, a posed character and a scaled one. Skin decals and clothing zones are laid out in it.
    /// </summary>
    public sealed class BodyBind
    {
        /// <summary>Mesh vertex position -> body frame.</summary>
        public Matrix4x4 meshToBody;
        public Mesh mesh;
        readonly Dictionary<string, Vector3> _bones = new Dictionary<string, Vector3>();
        Vector3[] _vertices;

        static readonly Dictionary<Mesh, BodyBind> Cache = new Dictionary<Mesh, BodyBind>();

        /// <summary>Bind position of a bone in the body frame (bone names are HumanBodyBones names).</summary>
        public Vector3 Bone(string name) =>
            _bones.TryGetValue(name, out var p) ? p : throw new KeyNotFoundException($"BodyBind: no bone {name}");

        public bool Has(string name) => _bones.ContainsKey(name);

        /// <summary>Every mesh vertex in the body frame.</summary>
        public Vector3[] Vertices
        {
            get
            {
                if (_vertices == null)
                {
                    _vertices = mesh.vertices;
                    for (int i = 0; i < _vertices.Length; i++) _vertices[i] = meshToBody.MultiplyPoint3x4(_vertices[i]);
                }
                return _vertices;
            }
        }

        public static SkinnedMeshRenderer BodyRenderer(GameObject character) =>
            character == null ? null : character.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "Body");

        public static BodyBind Of(GameObject character) => Of(BodyRenderer(character));

        public static BodyBind Of(SkinnedMeshRenderer body)
        {
            if (body == null || body.sharedMesh == null) return null;
            if (Cache.TryGetValue(body.sharedMesh, out var known) && known.mesh != null) return known;
            var b = Build(body);
            if (b != null) Cache[body.sharedMesh] = b; // a mesh without the skeleton's bones is asked again (and answered null)
            return b;
        }

        /// <summary>A mesh copy is going away.</summary>
        public static void Forget(Mesh mesh)
        {
            if (!ReferenceEquals(mesh, null)) Cache.Remove(mesh);
        }

        static readonly string[] Required = { "Head", "Hips", "LeftUpperArm", "RightUpperArm", "LeftFoot", "RightFoot", "LeftToes", "RightToes" };

        static BodyBind Build(SkinnedMeshRenderer body)
        {
            var mesh = body.sharedMesh;
            var binds = mesh.bindposes;
            var bones = body.bones;
            var raw = new Dictionary<string, Vector3>();
            for (int i = 0; i < bones.Length && i < binds.Length; i++)
                if (bones[i] != null) raw[bones[i].name] = binds[i].inverse.GetColumn(3); // where the bone sits in mesh space

            // meters per mesh unit: the skinning matrix without the character's own scale
            int any = bones == null ? -1 : System.Array.FindIndex(bones, t => t != null);
            if (any < 0 || any >= binds.Length) return null; // no bones bound (an unskinned or broken part)
            foreach (var need in Required)
                if (!raw.ContainsKey(need)) return null;     // not our skeleton: no body frame to give
            var character = bones[any];
            while (character.parent != null && character.GetComponent<Animator>() == null) character = character.parent;
            var skin = character.worldToLocalMatrix * bones[any].localToWorldMatrix * binds[any];
            float meters = Mathf.Pow(Mathf.Abs(skin.determinant), 1f / 3f);

            Vector3 up = Axis(raw["Head"] - raw["Hips"]);
            Vector3 right = Axis(raw["RightUpperArm"] - raw["LeftUpperArm"]);
            Vector3 toes = (raw["LeftToes"] - raw["LeftFoot"]) + (raw["RightToes"] - raw["RightFoot"]);
            Vector3 forward = Vector3.Cross(right, up);
            if (Vector3.Dot(forward, toes) < 0f) forward = -forward;

            var m = Matrix4x4.identity;
            m.SetRow(0, right * meters);
            m.SetRow(1, up * meters);
            m.SetRow(2, forward * meters);
            m.SetRow(3, new Vector4(0f, 0f, 0f, 1f));
            var b = new BodyBind { mesh = mesh, meshToBody = m };
            foreach (var kv in raw) b._bones[kv.Key] = m.MultiplyPoint3x4(kv.Value);
            return b;
        }

        /// <summary>The bind pose is symmetric and the mesh axes are exact: the closest one.</summary>
        static Vector3 Axis(Vector3 v)
        {
            float x = Mathf.Abs(v.x), y = Mathf.Abs(v.y), z = Mathf.Abs(v.z);
            if (x >= y && x >= z) return new Vector3(Mathf.Sign(v.x), 0f, 0f);
            return y >= z ? new Vector3(0f, Mathf.Sign(v.y), 0f) : new Vector3(0f, 0f, Mathf.Sign(v.z));
        }
    }
}
