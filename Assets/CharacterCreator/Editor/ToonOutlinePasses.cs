using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Keeps the anime outline pass OFF in every shared material asset (<see cref="ToonOutlineGate"/>): the realistic look never
    /// needs it, and URP draws it anyway while it is on. Run by the validation report on every pipeline step, so a material made
    /// or reset by the build (new M_Skin, a cloth fabric, a hair material) is brought in line before anything else reads it.
    /// Materials an anime character holds right now keep their pass; baked prefabs (<c>Assets/CharacterCreator/Baked</c>) are not
    /// touched: each one carries the pass its own style needs.
    /// </summary>
    public static class ToonOutlinePasses
    {
        /// <summary>Turns the pass off in every shared material with it. Returns how many materials have the pass, how many this
        /// call turned off, how many are still on (and not held by an anime character), how many anime characters hold right now.</summary>
        public static (int materials, int turnedOff, int stillOn, int held) Sweep()
        {
            int found = 0, off = 0, on = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { CharacterImportPostprocessor.Root.TrimEnd('/') }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (!ToonOutlineGate.Capable(m)) continue;
                found++;
                if (ToonOutlineGate.IsHeld(m)) continue;
                if (m.GetShaderPassEnabled(ToonOutlineGate.PassTag))
                {
                    m.SetShaderPassEnabled(ToonOutlineGate.PassTag, false);
                    EditorUtility.SetDirty(m);
                    off++;
                }
                if (m.GetShaderPassEnabled(ToonOutlineGate.PassTag)) on++;
            }
            if (off > 0) AssetDatabase.SaveAssets();
            return (found, off, on, ToonOutlineGate.HeldMaterials);
        }

        [MenuItem("Slop Creator/Turn Off Outline Passes (realistic)")]
        static void SweepMenu()
        {
            var r = Sweep();
            Debug.Log($"[ToonOutlinePasses] {r.materials} materials with the pass, {r.turnedOff} turned off, {r.stillOn} still on, {r.held} held by anime characters");
        }

        /// <summary>Batch: <c>-executeMethod SlopCreator.Characters.Editor.ToonOutlinePasses.Batch</c> (also the quick way to set it right).</summary>
        public static void Batch()
        {
            var all = AssetDatabase.FindAssets("t:Material", new[] { CharacterImportPostprocessor.Root.TrimEnd('/') });
            var byShader = new System.Collections.Generic.SortedDictionary<string, int>();
            foreach (var guid in all)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                string key = m == null ? "(null)" : (m.shader != null ? m.shader.name : "(no shader)") + (ToonOutlineGate.Capable(m) ? " [outline]" : "");
                byShader[key] = byShader.TryGetValue(key, out int c) ? c + 1 : 1;
            }
            Debug.Log($"[ToonOutlinePasses] {all.Length} materials under {CharacterImportPostprocessor.Root}: " + string.Join("; ", byShader.Select(kv => kv.Key + " x" + kv.Value)));
            var r = Sweep();
            Debug.Log($"[ToonOutlinePasses] {r.materials} materials with the pass, {r.turnedOff} turned off, {r.stillOn} still on, {r.held} held by anime characters");
            EditorApplication.Exit(r.stillOn == 0 ? 0 : 2);
        }
    }
}
