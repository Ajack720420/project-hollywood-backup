using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Small hand props for the animation mechanics, built once at runtime: a Combover paper cup with lid and straw, and
    // a phone. Shared by players (the soda) and ambient customers/staff (cups and phones).
    public static class MechanicsPropMeshes
    {
        private static Mesh _cup, _lid, _straw, _phone;
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        public static Mesh Cup => _cup ? _cup : _cup = Lathe("Combover cup", new[] { new Vector2(.032f, 0), new Vector2(.045f, .145f), new Vector2(.043f, .145f), new Vector2(.03f, .006f) }, 18);
        public static Mesh Lid => _lid ? _lid : _lid = Lathe("Combover cup lid", new[] { new Vector2(0, .162f), new Vector2(.047f, .156f), new Vector2(.047f, .145f), new Vector2(0, .147f) }, 18);
        public static Mesh Straw => _straw ? _straw : _straw = Lathe("Straw", new[] { new Vector2(.0035f, 0), new Vector2(.0035f, .09f), new Vector2(0, .09f) }, 6);
        public static Mesh Phone => _phone ? _phone : _phone = Box("Phone", new Vector3(.072f, .15f, .009f));

        public static Material Colour(string name, Color colour, float smoothness = .35f, Color? emission = null)
        {
            if (Materials.TryGetValue(name, out var m) && m) return m;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(shader) { name = name, color = colour, hideFlags = HideFlags.DontSave };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue && m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); }
            // The lathed props are thin shells seen from both sides.
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            Materials[name] = m;
            return m;
        }

        // A soda cup (red Combover cup, white lid, straw). The pivot is the cup's base centre.
        public static GameObject BuildCup(Transform parent)
        {
            var root = new GameObject("Combover soda cup");
            root.transform.SetParent(parent, false);
            Part(root.transform, "Cup", Cup, Colour("Mechanics cup red", new Color(.62f, .07f, .05f)), Vector3.zero);
            Part(root.transform, "Lid", Lid, Colour("Mechanics cup lid", new Color(.93f, .92f, .88f), .5f), Vector3.zero);
            Part(root.transform, "Straw", Straw, Colour("Mechanics straw", new Color(.95f, .8f, .2f), .5f), new Vector3(.012f, .15f, 0));
            return root;
        }

        public static GameObject BuildPhone(Transform parent)
        {
            var root = new GameObject("Phone");
            root.transform.SetParent(parent, false);
            Part(root.transform, "Body", Phone, Colour("Mechanics phone", new Color(.05f, .05f, .06f), .7f), Vector3.zero);
            var screen = Part(root.transform, "Screen", Box("Phone screen", new Vector3(.064f, .132f, .001f)),
                Colour("Mechanics phone screen", new Color(.2f, .35f, .5f), .9f, new Color(.25f, .45f, .7f)), new Vector3(0, 0, -.0052f));
            screen.transform.localScale = Vector3.one;
            return root;
        }

        private static GameObject Part(Transform parent, string name, Mesh mesh, Material material, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false); go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private static Mesh Lathe(string name, Vector2[] profile, int sides)
        {
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            for (int s = 0; s <= sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides;
                foreach (var p in profile) vertices.Add(new Vector3(Mathf.Cos(a) * p.x, p.y, Mathf.Sin(a) * p.x));
            }
            int rows = profile.Length;
            for (int s = 0; s < sides; s++)
                for (int r = 0; r < rows - 1; r++)
                {
                    int a = s * rows + r, b = (s + 1) * rows + r;
                    triangles.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                }
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh Box(string name, Vector3 size)
        {
            var temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = Object.Instantiate(temp.GetComponent<MeshFilter>().sharedMesh);
            Object.DestroyImmediate(temp);
            var v = mesh.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], size);
            mesh.vertices = v; mesh.name = name; mesh.hideFlags = HideFlags.DontSave; mesh.RecalculateBounds();
            return mesh;
        }
    }
}
