using System;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;

namespace DetroitHouseBuilder.Editor
{
    /// <summary>
    /// Scene view panel that appears while a property is selected: seed, summary, history,
    /// Generate / Randomize / Star, Live and the Scene tool toggles. Acts on every selected property.
    /// </summary>
    [Overlay(typeof(SceneView), "dhb-property-overlay", "Detroit Builder", true)]
    public class DetroitSceneOverlay : IMGUIOverlay, ITransientOverlay
    {
        public bool visible => DhbEditor.Active() != null;

        static void Later(Action a) => EditorApplication.delayCall += () => a();

        public override void OnGUI()
        {
            var p = DhbEditor.Active();
            if (p == null) return;
            var all = DhbEditor.SelectedProperties();
            using (new GUILayout.VerticalScope(GUILayout.Width(230)))
            {
                GUILayout.Label(all.Count > 1 ? $"{all.Count} properties" : $"{p.name}   seed {p.seeds.master}", EditorStyles.boldLabel);
                if (all.Count == 1) GUILayout.Label(p.Summary(), EditorStyles.miniLabel);
                using (new GUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!p.CanStepHistory(-1)))
                        if (GUILayout.Button(new GUIContent("<", "Previous seed (Shift+Alt+Left)"), EditorStyles.miniButtonLeft, GUILayout.Width(22))) Later(() => DhbEditor.StepHistory(-1));
                    using (new EditorGUI.DisabledScope(!p.CanStepHistory(+1)))
                        if (GUILayout.Button(new GUIContent(">", "Next seed (Shift+Alt+Right)"), EditorStyles.miniButtonMid, GUILayout.Width(22))) Later(() => DhbEditor.StepHistory(+1));
                    if (GUILayout.Button(new GUIContent("Generate", "Shift+Alt+G"), EditorStyles.miniButtonMid))
                        Later(() => DhbEditor.GenerateMany(all, "Generate Property", q => q.Generate()));
                    if (GUILayout.Button(new GUIContent("Randomize", "Shift+Alt+R"), EditorStyles.miniButtonRight))
                        Later(() => DhbEditor.GenerateMany(all, "Randomize Property", q => q.Randomize(DhbEditor.NewSeed())));
                }
                using (new GUILayout.HorizontalScope())
                {
                    bool live = GUILayout.Toggle(DhbEditor.Live, new GUIContent("Live", "Regenerate automatically after changes in the builder window"), EditorStyles.miniButtonLeft);
                    if (live != DhbEditor.Live) DhbEditor.Live = live;
                    bool h = GUILayout.Toggle(SceneTools.ShowHandles, new GUIContent("Handles", "Lot width / depth / setback handles"), EditorStyles.miniButtonMid);
                    if (h != SceneTools.ShowHandles) { SceneTools.ShowHandles = h; SceneView.RepaintAll(); }
                    bool m = GUILayout.Toggle(SceneTools.ShowIssueMarkers, new GUIContent("Issues", "Markers where rules fail"), EditorStyles.miniButtonMid);
                    if (m != SceneTools.ShowIssueMarkers) { SceneTools.ShowIssueMarkers = m; SceneView.RepaintAll(); }
                    if (GUILayout.Button(new GUIContent("Star", "Save to Favorites (Shift+Alt+S)"), EditorStyles.miniButtonMid))
                        Later(() => { foreach (var q in all) { Undo.RecordObject(q, "Star Variant"); q.SaveFavorite(); EditorUtility.SetDirty(q); } });
                    if (GUILayout.Button(new GUIContent("Window", "Open the builder window"), EditorStyles.miniButtonRight)) Later(DetroitBuilderWindow.Open);
                }
                int e = 0, w = 0;
                foreach (var i in p.issues) { if (i.severity == IssueSeverity.Error) e++; else if (i.severity == IssueSeverity.Warning) w++; }
                var style = new GUIStyle(EditorStyles.miniBoldLabel);
                style.normal.textColor = e > 0 ? new Color(1f, 0.35f, 0.3f) : w > 0 ? new Color(1f, 0.75f, 0.2f) : new Color(0.35f, 0.85f, 0.4f);
                GUILayout.Label(e == 0 && w == 0 ? "All rules pass" : $"{e} errors, {w} warnings", style);
            }
        }
    }

    /// <summary>Hierarchy hints: seed and rule status on PROPERTY roots, a lock on locked sections.</summary>
    [InitializeOnLoad]
    static class HierarchyBadges
    {
        static GUIContent _lock;
        static GUIStyle _style;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool("DHB.HierarchyBadges", true);
            set => EditorPrefs.SetBool("DHB.HierarchyBadges", value);
        }

        static HierarchyBadges()
        {
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += OnItem;
        }

        static void OnItem(EntityId id, Rect r)
        {
            if (!Enabled || Event.current.type != EventType.Repaint) return;
            var go = EditorUtility.EntityIdToObject(id) as GameObject;
            if (go == null) return;
            if (_style == null)
            {
                _style = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
                _lock = EditorGUIUtility.IconContent("InspectorLock");
            }
            var p = go.GetComponent<DetroitProperty>();
            if (p != null)
            {
                int e = p.ErrorCount;
                var old = _style.normal.textColor;
                _style.normal.textColor = e > 0 ? new Color(1f, 0.4f, 0.35f) : new Color(0.6f, 0.6f, 0.6f);
                GUI.Label(new Rect(r.xMax - 150, r.y, 146, r.height), e > 0 ? $"{e} errors  seed {p.seeds.master}" : $"seed {p.seeds.master}", _style);
                _style.normal.textColor = old;
                return;
            }
            var parent = go.transform.parent;
            if (parent == null) return;
            var owner = parent.GetComponent<DetroitProperty>();
            if (owner == null) return;
            int idx = Array.IndexOf(PropertyBuilder.SectionNames, go.name);
            if (idx >= 0 && owner.locks.IsLocked((Section)idx) && _lock != null)
                GUI.Label(new Rect(r.xMax - 18, r.y, 16, r.height), _lock);
        }
    }

    /// <summary>
    /// Rebuilds the kit catalog and material library whenever Blender re-exports the kit
    /// (kit_manifest.json is reimported), so a Blender build shows up in Unity without extra steps.
    /// </summary>
    public class KitAutoRefresh : AssetPostprocessor
    {
        static bool _scheduled;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool("DHB.AutoKitRefresh", true);
            set => EditorPrefs.SetBool("DHB.AutoKitRefresh", value);
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!Enabled || Application.isBatchMode) return;
            foreach (var a in imported)
                if (IsManifest(a)) { Schedule(); return; }
        }

        public static bool IsManifest(string assetPath) =>
            string.Equals(assetPath.Replace('\\', '/'), KitCatalogBuilder.ManifestPath, StringComparison.OrdinalIgnoreCase);

        static void Schedule()
        {
            if (_scheduled) return;
            _scheduled = true;
            EditorApplication.delayCall += Run;
        }

        static void Run()
        {
            _scheduled = false;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { Schedule(); return; }
            var cat = KitCatalogBuilder.Build();
            var lib = MaterialLibraryBuilder.Build();
            if (cat == null || lib == null) return;
            Debug.Log($"[DHB] Kit re-exported: catalog rebuilt ({cat.pieces.Count} pieces, {lib.entries.Count} materials). " +
                      "Existing properties update in place; regenerate them to use new pieces (Tools > Detroit House Builder > Regenerate All Properties In Scene).");
            foreach (SceneView sv in SceneView.sceneViews) sv.ShowNotification(new GUIContent($"Detroit kit refreshed: {cat.pieces.Count} pieces"), 2.5);
        }
    }
}
