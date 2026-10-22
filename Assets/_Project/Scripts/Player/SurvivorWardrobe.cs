using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Finish the supplied rig with readable clothing regions; preserve skin weights and UVs.
    public sealed class SurvivorWardrobe : MonoBehaviour
    {
        private readonly List<Object> _owned = new List<Object>();
        public static void Attach(NetworkPlayerCharacter player)
        {
            if (player.GetComponent<SurvivorWardrobe>()) return;
            player.gameObject.AddComponent<SurvivorWardrobe>().Build(player);
        }
        private void Build(NetworkPlayerCharacter player)
        {
            // The CC4 survivors come fully textured; only the old shared rig needs painting.
            if (player.survivorVisualRoot && player.survivorVisualRoot.GetComponent<SurvivorLooks>()) return;
            Color[] coats = { new Color(.15f,.32f,.43f), new Color(.40f,.20f,.15f), new Color(.24f,.32f,.17f), new Color(.35f,.22f,.38f) };
            Color[] colors = { new Color(.66f,.46f,.33f), coats[player.NetworkObjectId % 4], new Color(.10f,.13f,.18f), new Color(.055f,.045f,.035f) };
            Dress(player.survivorVisualRoot, colors, _owned);
        }

        // Paints four clothing regions (skin, top, trousers, shoes) onto every readable skinned mesh under the root.
        // Also used for the ambient customers and staff, which share the survivor rig. Created assets go into owned.
        public static void Dress(GameObject root, Color[] colors, List<Object> owned)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var materials = new Material[4];
            for (int i = 0; i < 4; i++) { materials[i] = new Material(shader) { name = "Survivor wardrobe " + i, color = colors[i] }; owned.Add(materials[i]); }
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var original = renderer.sharedMesh;
                if (!original || !original.isReadable) continue;
                var mesh = Instantiate(original); mesh.name = original.name + " dressed"; owned.Add(mesh);
                var vertices = mesh.vertices; var groups = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
                var bounds = mesh.bounds; float height = Mathf.Max(.001f, bounds.size.y);
                foreach (var triangle in Triangles(original))
                {
                    Vector3 center = (vertices[triangle[0]] + vertices[triangle[1]] + vertices[triangle[2]]) / 3;
                    float h = (center.y - bounds.min.y) / height;
                    bool hands = h > .43f && h < .73f && Mathf.Abs(center.x - bounds.center.x) > bounds.extents.x * .72f;
                    int region = h > .81f || hands ? 0 : h < .12f ? 3 : h < .47f ? 2 : 1;
                    groups[region].AddRange(triangle);
                }
                mesh.subMeshCount = 4;
                for (int i = 0; i < 4; i++) mesh.SetTriangles(groups[i], i);
                renderer.sharedMesh = mesh; renderer.sharedMaterials = materials;
            }
        }
        private static IEnumerable<int[]> Triangles(Mesh mesh)
        {
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                var indices = mesh.GetTriangles(submesh);
                for (int i = 0; i + 2 < indices.Length; i += 3) yield return new[] { indices[i], indices[i+1], indices[i+2] };
            }
        }
        private void OnDestroy() { foreach (var item in _owned) if (item) Destroy(item); }
    }
}
