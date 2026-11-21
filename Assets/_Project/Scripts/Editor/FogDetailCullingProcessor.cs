#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Lists, for each map with night mist, the pieces FogDetailCulling may skip once the mist hides them: mesh renderers
    /// the occlusion bake marked as never moving (Occludee Static), whose materials all take the scene's fog. Runs for
    /// player builds and for scenes loaded in Play mode (static flags are editor data, so the list is made here).
    /// </summary>
    public sealed class FogDetailCullingProcessor : IProcessSceneWithReport
    {
        // After the mobile grass processor (100), which replaces lawn renderers.
        public int callbackOrder => 200;

        /// <summary>The maps whose mist is exponential-squared night fog.</summary>
        public static readonly string[] Maps = { "DetroitNeighborhood", AfterPartyLayout.Scene, WhitePartyLayout.Scene, FreakwoodHillsLayout.Scene, CristalLakeLayout.Scene, HangoutWorldLayout.Scene };

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (Array.IndexOf(Maps, scene.name) < 0) return;
            var list = Collect(scene, out int skippedShader);
            var spheres = new Vector4[list.Count];
            var classes = new byte[list.Count];
            var tops = new float[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                var bounds = WorldBounds(list[i]);
                spheres[i] = new Vector4(bounds.center.x, bounds.center.y, bounds.center.z, bounds.extents.magnitude);
                // Pieces too big for the mist rule (the far clip's) are listed for the normals prepass skip only.
                classes[i] = bounds.size.magnitude > FogCullRules.LargestSize ? FogDetailCulling.PrepassOnly
                    : (byte)Mathf.Min(FogCullRules.SizeClass(bounds.size.magnitude), FogCullRules.ClassCount - 1);
                tops[i] = bounds.max.y;
            }
            var go = new GameObject("Fog detail culling");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<FogDetailCulling>().SetRenderers(list.ToArray(), spheres, classes, tops);
            if (report != null) Debug.Log($"[FogDetailCulling] {scene.name}: {list.Count} static pieces listed ({skippedShader} kept for their own shaders)");
        }

        /// <summary>Shaders that apply the scene's fog the standard way; anything else (signs, LED walls, sky, glows) is never skipped.</summary>
        public static bool TakesFog(Shader shader)
        {
            if (shader == null) return false;
            string name = shader.name;
            return name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal) && !name.Contains("Particles")
                || name.StartsWith("Shader Graphs/", StringComparison.Ordinal)
                || name == "ProjectHollywood/Detroit Ground Surface" || name == "ProjectHollywood/Detroit Lawn Blades"
                || name == "ProjectHollywood/Mobile Lawn Blades" || name == "ProjectHollywood/Printed Item Text"
                || name == "ProjectHollywood/World Ground";
        }

        /// <summary>
        /// Emissive or HDR-bright materials (lit windows, neon): the mist leaves a share of their colour, and a share of a
        /// light many times brighter than white still shows through it, so they are never skipped.
        /// </summary>
        public static bool Glows(Material material)
        {
            bool urp = material.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal);
            if (material.HasProperty("_EmissionColor") && material.GetColor("_EmissionColor").maxColorComponent > .01f &&
                (!urp || material.IsKeywordEnabled("_EMISSION"))) return true;
            return material.HasProperty("_BaseColor") && material.GetColor("_BaseColor").maxColorComponent > 1.01f
                || material.HasProperty("_Color") && material.GetColor("_Color").maxColorComponent > 1.01f;
        }

        public static List<MeshRenderer> Collect(Scene scene, out int skippedShader)
        {
            var list = new List<MeshRenderer>();
            skippedShader = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if ((GameObjectUtility.GetStaticEditorFlags(renderer.gameObject) & StaticEditorFlags.OccludeeStatic) == 0) continue;
                    if (OcclusionCullingBake.Moves(renderer.transform)) continue;   // flagged before it was made to move
                    if (!renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
                    bool fogged = true;
                    foreach (var material in renderer.sharedMaterials)
                        if (material == null || !TakesFog(material.shader) || Glows(material)) { fogged = false; break; }
                    if (!fogged) { skippedShader++; continue; }
                    list.Add(renderer);
                }
            return list;
        }

        /// <summary>The world box round a piece's mesh (works for switched-off renderers, whose bounds are empty).</summary>
        public static Bounds WorldBounds(MeshRenderer renderer)
        {
            var local = renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
            var m = renderer.transform.localToWorldMatrix;
            var world = new Bounds(m.MultiplyPoint3x4(local.center), Vector3.zero);
            var e = local.extents;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                        world.Encapsulate(m.MultiplyPoint3x4(local.center + Vector3.Scale(e, new Vector3(x, y, z))));
            return world;
        }
    }
}
#endif
