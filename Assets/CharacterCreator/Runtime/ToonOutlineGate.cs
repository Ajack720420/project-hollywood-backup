using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// The anime outline pass, drawn only where an anime character needs it (2026-12-06, cost pass: <c>work/perf/STATUS.md</c>).
    /// SlopCreator/Skin, Cloth and Hair carry an inverted-hull "Outline" pass whose LightMode is SRPDefaultUnlit. URP draws that
    /// LightMode in its forward queue, so a REALISTIC character drew every mesh a second time with NaN vertices (nothing visible):
    /// six dressed men cost 3.2 ms (garments only) to 3.8-4.8 ms (everything) a frame for it, at 25 m as much as at 6.6 m, because
    /// the price is the second draw and its vertex work, not pixels.
    /// The pass is OFF in the material assets (the pipeline's report keeps it so: <c>ToonOutlinePasses.Sweep</c>). An anime
    /// <see cref="CharacterStyle"/> turns it on for the materials it draws with (<see cref="Wear"/>) and the last one using a
    /// material turns it off again (<see cref="Release"/>). Materials are shared assets, so in a scene that mixes both styles the
    /// realistic characters on a material an anime one wears pay for the pass again (as before); nothing looks different.
    /// </summary>
    public static class ToonOutlineGate
    {
        /// <summary>LightMode of the pass: the tag <see cref="Material.SetShaderPassEnabled"/> takes (not the pass's name).</summary>
        public const string PassTag = "SRPDefaultUnlit";
        /// <summary>Name of the pass in the three shaders.</summary>
        public const string PassName = "Outline";
        /// <summary>The shaders that have it. By name, not by asking the material for the pass: <c>Material.FindPass</c> answers -1
        /// in a batch-mode editor, and may skip a pass that is switched off.</summary>
        public static readonly string[] Shaders = { "SlopCreator/Skin", "SlopCreator/Cloth", "SlopCreator/Hair" };

        static readonly Dictionary<Shader, bool> HasPass = new Dictionary<Shader, bool>();
        static readonly Dictionary<Material, int> Users = new Dictionary<Material, int>();           // anime characters drawing with it
        static readonly Dictionary<Object, HashSet<Material>> Held = new Dictionary<Object, HashSet<Material>>();

        /// <summary>True when the material's shader has the outline pass (Skin, Cloth, Hair).</summary>
        public static bool Capable(Material m)
        {
            if (m == null) return false;
            var sh = m.shader;
            if (sh == null) return false;
            if (!HasPass.TryGetValue(sh, out bool has))
                HasPass[sh] = has = System.Array.IndexOf(Shaders, sh.name) >= 0;
            return has;
        }

        /// <summary>True while an anime character holds the material (its pass stays on).</summary>
        public static bool IsHeld(Material m) => m != null && Users.ContainsKey(m);

        /// <summary>Materials with the pass on for anime characters right now (tests, reports).</summary>
        public static int HeldMaterials => Users.Count;

        /// <summary>An anime character draws with these renderers' materials: their outline pass is on. Call again whenever its
        /// parts change; materials it no longer draws with are let go.</summary>
        public static void Wear(Object owner, IEnumerable<Renderer> renderers)
        {
            if (owner == null) return;
            var now = new HashSet<Material>();
            foreach (var r in renderers)
            {
                if (r == null) continue;
                foreach (var m in r.sharedMaterials)
                    if (Capable(m)) now.Add(m);
            }
            Held.TryGetValue(owner, out var had);
            if (had != null)
                foreach (var m in had)
                    if (!now.Contains(m)) Drop(m);
            foreach (var m in now)
                if (had == null || !had.Contains(m)) Take(m);
            Held[owner] = now;
        }

        /// <summary>The character is realistic now, or gone: its materials lose its claim (the pass goes off with the last claim).</summary>
        public static void Release(Object owner)
        {
            if (ReferenceEquals(owner, null) || !Held.TryGetValue(owner, out var had)) return;   // a destroyed owner still lets go
            Held.Remove(owner);
            foreach (var m in had) Drop(m);
        }

        static void Take(Material m)
        {
            Users.TryGetValue(m, out int n);
            Users[m] = n + 1;
            if (n == 0 && m != null) m.SetShaderPassEnabled(PassTag, true);
        }

        static void Drop(Material m)
        {
            if (!Users.TryGetValue(m, out int n)) return;
            if (n > 1) { Users[m] = n - 1; return; }
            Users.Remove(m);
            if (m != null) m.SetShaderPassEnabled(PassTag, false);
        }
    }
}
