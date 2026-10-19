using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DetroitHouseBuilder.Editor
{
    /// <summary>
    /// MATERIALS section: the property's palette, one row per role with a swatch, a library pick
    /// limited to sensible families, and the tint variant. Editing a role locks MATERIALS.
    /// </summary>
    public static class PaletteGUI
    {
        struct RoleInfo
        {
            public string role, label;
            public string[] families;
            public bool common;
            public RoleInfo(string r, string l, bool c, params string[] f) { role = r; label = l; common = c; families = f; }
        }

        static readonly RoleInfo[] Roles =
        {
            new RoleInfo("R_Brick", "Brick", true, "Brick"),
            new RoleInfo("R_Roof", "Roof", true, "Roof"),
            new RoleInfo("R_Trim", "Trim / Fascia", true, "Paint"),
            new RoleInfo("R_WinFrame", "Window Frames", true, "Paint"),
            new RoleInfo("R_Door", "Front Door", true, "Paint", "Wood"),
            new RoleInfo("R_Sill", "Sills", true, "Stone"),
            new RoleInfo("R_Accent", "Stone Accent", true, "Stone"),
            new RoleInfo("R_Gutter", "Gutters", true, "Metal", "Paint"),
            new RoleInfo("R_Awning", "Awnings", true, "Awning"),
            new RoleInfo("R_Iron", "Iron / Railings", true, "Metal", "Paint"),
            new RoleInfo("R_Drive", "Driveway Concrete", true, "Concrete"),
            new RoleInfo("R_Walk", "Walks", true, "Concrete"),
            new RoleInfo("R_Concrete", "Stoops / Slabs", true, "Concrete"),
            new RoleInfo("R_GarageWall", "Garage Siding", true, "Siding", "Wood"),
            new RoleInfo("R_GarageDoor", "Garage Door", true, "GarageDoor", "Wood"),
            new RoleInfo("R_Siding", "Siding", true, "Siding", "Wood"),
            new RoleInfo("R_Shakes", "Gable Shakes", false, "Siding", "Wood"),
            new RoleInfo("R_Stucco", "Gable Stucco", false, "Siding"),
            new RoleInfo("R_Timber", "Half-timbers", false, "Paint", "Wood"),
            new RoleInfo("R_PorchCeiling", "Porch Ceiling", false, "Wood", "Paint"),
            new RoleInfo("R_Lattice", "Porch Lattice", false, "Wood"),
            new RoleInfo("R_Cornice", "Cornice", false, "Paint", "Metal"),
            new RoleInfo("R_PorchSwing", "Porch Swing", false, "Wood", "Paint"),
            new RoleInfo("R_PorchChair", "Porch Chairs", false, "Paint", "Metal", "Plastic"),
            new RoleInfo("R_Shutter", "Shutters", false, "Paint"),
            new RoleInfo("R_Foundation", "Foundation", false, "Concrete"),
            new RoleInfo("R_ChainLink", "Chain-link", false, "Fence"),
            new RoleInfo("R_FenceMetal", "Fence Posts", false, "Metal", "Paint"),
            new RoleInfo("R_FenceWood", "Wood Fence", false, "Wood"),
            new RoleInfo("R_FencePicket", "Picket Fence", false, "Wood", "Paint"),
            new RoleInfo("R_Mulch", "Mulch Beds", false, "Ground"),
            new RoleInfo("R_CartBody", "City Carts", false, "Plastic"),
            new RoleInfo("R_CartLid", "Cart Lids", false, "Plastic"),
            new RoleInfo("R_Plastic", "Yard Plastic", false, "Plastic"),
            new RoleInfo("R_ShedWall", "Shed Walls", false, "Awning", "Siding", "Metal"),
            new RoleInfo("R_ShedRoof", "Shed Roof", false, "Metal", "Roof"),
            new RoleInfo("R_Glass", "Glass", false, "Glass"),
        };

        static bool _showAll;
        static MaterialLibrary _optsLib;
        static readonly Dictionary<string, string[]> _opts = new Dictionary<string, string[]>();

        static string[] OptionsFor(MaterialLibrary lib, RoleInfo ri, string current)
        {
            if (_optsLib != lib) { _opts.Clear(); _optsLib = lib; }
            if (_opts.TryGetValue(ri.role, out var cached) && Array.IndexOf(cached, current) >= 0) return cached;
            var list = new List<string>();
            foreach (var e in lib.entries)
                if (e != null && Array.IndexOf(ri.families, e.family) >= 0) list.Add(e.id);
            if (!string.IsNullOrEmpty(current) && !list.Contains(current)) list.Add(current);
            list.Sort(StringComparer.Ordinal);
            var arr = list.ToArray();
            _opts[ri.role] = arr;
            return arr;
        }

        public static void Draw(DetroitProperty p, Action<Action> defer)
        {
            if (p.plan == null || !p.plan.valid || p.materials == null)
            {
                EditorGUILayout.HelpBox("Generate the property first.", MessageType.None);
                return;
            }
            var lib = p.materials;
            var pal = p.plan.palette;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(p.locks.materials ? "MATERIALS locked: palette kept on Generate/Randomize" : "Palette from the material seed",
                                EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                _showAll = GUILayout.Toggle(_showAll, new GUIContent("All roles", "Also show fences, carts, glass and other minor roles"), EditorStyles.miniButton, GUILayout.Width(62));
            }
            foreach (var ri in Roles)
            {
                if (!ri.common && !_showAll) continue;
                var pick = pal.Get(ri.role);
                if (pick == null) continue;
                var opts = OptionsFor(lib, ri, pick.id);
                int idx = Array.IndexOf(opts, pick.id);
                int variants = Mathf.Max(1, lib.VariantCount(pick.id));
                using (new EditorGUILayout.HorizontalScope())
                {
                    var sw = GUILayoutUtility.GetRect(18, 18, GUILayout.Width(18), GUILayout.Height(18));
                    Swatch(sw, lib.Get(pick.id, pick.variant));
                    GUILayout.Label(new GUIContent(ri.label, ri.role), GUILayout.Width(100));
                    int ni = EditorGUILayout.Popup(idx, opts, GUILayout.MinWidth(90));
                    int nv = pick.variant;
                    using (new EditorGUI.DisabledScope(variants <= 1))
                    {
                        if (GUILayout.Button(new GUIContent("<", "Previous tint variant"), EditorStyles.miniButtonLeft, GUILayout.Width(20))) nv = (pick.variant - 1 + variants) % variants;
                        GUILayout.Label($"{pick.variant % variants + 1}/{variants}", EditorStyles.centeredGreyMiniLabel, GUILayout.Width(28));
                        if (GUILayout.Button(new GUIContent(">", "Next tint variant"), EditorStyles.miniButtonRight, GUILayout.Width(20))) nv = (pick.variant + 1) % variants;
                    }
                    if (ni != idx && ni >= 0)
                    {
                        string id = opts[ni];
                        defer(() => DhbEditor.Generate(p, "Change Material", q => q.SetMaterial(ri.role, id, 0)));
                    }
                    else if (nv != pick.variant)
                    {
                        string id = pick.id;
                        int v = nv;
                        defer(() => DhbEditor.Generate(p, "Change Material Tint", q => q.SetMaterial(ri.role, id, v)));
                    }
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("New Palette", "Roll a new material seed (keeps every plan)")))
                    defer(() => DhbEditor.Generate(p, "New Materials", q => { q.locks.materials = false; q.RegenerateMaterials(DhbEditor.NewSeed()); }));
                using (new EditorGUI.DisabledScope(!p.locks.materials))
                    if (GUILayout.Button(new GUIContent("Reset to Seed", "Drop hand-picked materials and unlock MATERIALS")))
                        defer(() => DhbEditor.Generate(p, "Reset Materials", q => q.ResetMaterials()));
            }
        }

        /// <summary>Base map tinted by the base color, like the material reads from a distance.</summary>
        public static void Swatch(Rect r, Material m)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (m == null) { EditorGUI.DrawRect(r, new Color(0.8f, 0.2f, 0.8f)); return; }
            Texture tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            c.a = 1f;
            EditorGUI.DrawRect(r, new Color(0f, 0f, 0f, 0.4f));
            var inner = new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2);
            if (tex != null)
            {
                var old = GUI.color;
                GUI.color = c;
                GUI.DrawTexture(inner, tex, ScaleMode.ScaleAndCrop, false);
                GUI.color = old;
            }
            else EditorGUI.DrawRect(inner, c);
        }
    }
}
