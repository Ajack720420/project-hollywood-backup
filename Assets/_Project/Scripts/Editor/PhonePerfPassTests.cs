#if UNITY_EDITOR
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>
    /// Guards for the 2 Nov 2026 phone pass's build steps: the moon-shadow lists still name the pieces they were made for
    /// (re-run MoonShadowedCasters.Find after a map's pieces change), the mist list never takes a glowing or moving piece,
    /// and the heavy props have their Mesh LOD copies.
    /// </summary>
    public sealed class PhonePerfPassTests
    {
        [TestCase("DetroitNeighborhood")]
        [TestCase("AfterParty")]
        public void TheMapsPhoneListsStillFitTheScene(string map)
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                var scene = EditorSceneManager.OpenScene($"Assets/_Project/Scenes/{map}.unity", OpenSceneMode.Single);
                var roots = scene.GetRootGameObjects();

                // Every listed piece is still there, the same mesh in the same place, and still casts as the scene has it.
                var lines = File.ReadAllLines(MoonShadowedCasters.ListPath(map)).Where(l => l.Length > 0 && l[0] != '#').ToArray();
                Assert.Greater(lines.Length, 100, "the list has the map's shaded furniture");
                int stale = lines.Count(l => MoonShadowedCasters.Resolve(roots, l) == null);
                Assert.AreEqual(0, stale, $"{stale} of {lines.Length} listed pieces changed: run ProjectHollywood > Performance > Find moon-shadowed casters");

                // The mist list: only static pieces with fogged, non-glowing materials.
                var listed = FogDetailCullingProcessor.Collect(scene, out _);
                Assert.Greater(listed.Count, 1000, "the map's static pieces are listed");
                foreach (var r in listed)
                {
                    Assert.IsFalse(OcclusionCullingBake.Moves(r.transform), r.name + " moves");
                    Assert.IsFalse(r.sharedMaterials.Any(m => m == null || FogDetailCullingProcessor.Glows(m) || !FogDetailCullingProcessor.TakesFog(m.shader)),
                        r.name + " glows or has its own fog");
                }

                // Heavy props: the parked cars (and the rest) have Mesh LOD copies to swap to.
                var heavy = HeavyPropMeshLods.Candidates(scene).Select(f => f.sharedMesh).Distinct().ToList();
                Assert.Greater(heavy.Count, 0);
                int copies = heavy.Count(m => HeavyPropMeshLods.CopyFor(m) != null);
                Assert.GreaterOrEqual(copies, heavy.Count - 1, "every heavy prop but the one that won't simplify has a copy: run Make Mesh LODs for heavy props");
            }
            finally
            {
                if (setup.Length > 0 && System.Array.TrueForAll(setup, s => !string.IsNullOrEmpty(s.path))) EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
        }

        [Test]
        public void GlowingMaterialsAreNeverMistCulled()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var plain = new Material(lit);
            var neon = new Material(lit); neon.EnableKeyword("_EMISSION"); neon.SetColor("_EmissionColor", Color.magenta * 4f);
            var unlit = new Material(Shader.Find("Universal Render Pipeline/Unlit")); unlit.SetColor("_BaseColor", new Color(3f, .5f, 2f));
            try
            {
                Assert.IsFalse(FogDetailCullingProcessor.Glows(plain));
                Assert.IsTrue(FogDetailCullingProcessor.Glows(neon));
                Assert.IsTrue(FogDetailCullingProcessor.Glows(unlit));
                Assert.IsTrue(FogDetailCullingProcessor.TakesFog(lit));
                Assert.IsFalse(FogDetailCullingProcessor.TakesFog(Shader.Find("ProjectHollywood/World sign text")));
            }
            finally { Object.DestroyImmediate(plain); Object.DestroyImmediate(neon); Object.DestroyImmediate(unlit); }
        }
    }
}
#endif
