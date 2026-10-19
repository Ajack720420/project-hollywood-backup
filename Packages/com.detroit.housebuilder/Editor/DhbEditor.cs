using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DetroitHouseBuilder.Editor
{
    /// <summary>
    /// Editor operations shared by the builder window, inspector, Scene overlay, menus and shortcuts:
    /// undoable generation, selection helpers, create/duplicate, spec clipboard.
    /// </summary>
    public static class DhbEditor
    {
        public const string MenuRoot = "Tools/Detroit House Builder/";

        /// <summary>Raised after any undoable generation (window/overlay repaint, caches).</summary>
        public static event Action<DetroitProperty> Generated;

        public static int NewSeed() => UnityEngine.Random.Range(1, 999999);

        // ------------------------------------------------------------------ preferences
        public static bool Live
        {
            get => EditorPrefs.GetBool("DHB.Live", false);
            set => EditorPrefs.SetBool("DHB.Live", value);
        }

        // ------------------------------------------------------------------ selection
        public static DetroitProperty Active()
        {
            var go = Selection.activeGameObject;
            return go != null ? go.GetComponentInParent<DetroitProperty>() : null;
        }

        public static List<DetroitProperty> SelectedProperties()
        {
            var r = new List<DetroitProperty>();
            foreach (var go in Selection.gameObjects)
            {
                var p = go != null ? go.GetComponentInParent<DetroitProperty>() : null;
                if (p != null && !r.Contains(p)) r.Add(p);
            }
            return r;
        }

        // ------------------------------------------------------------------ generation
        /// <summary>Undoable generation of one property: destroyed objects are recorded, new section children registered.</summary>
        public static void Generate(DetroitProperty p, string label, Action<DetroitProperty> action) =>
            GenerateMany(new[] { p }, label, action);

        /// <summary>
        /// Several properties in one undo step (multi-selection). With joinCurrentGroup the work is
        /// folded into the undo group already open (e.g. "New Property" = create + generate).
        /// </summary>
        public static void GenerateMany(IList<DetroitProperty> props, string label, Action<DetroitProperty> action, bool joinCurrentGroup = false)
        {
            if (props == null || props.Count == 0) return;
            if (!joinCurrentGroup) Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(label);
            foreach (var p in props)
            {
                if (p == null) continue;
                if (!EnsureData(p) && !SetupKit()) { Debug.LogWarning("[DHB] Kit is not set up; run Tools > Detroit House Builder > Setup Kit."); return; }
                EnsureData(p);
                Undo.RegisterCompleteObjectUndo(p, label);
                // never destroy assets (e.g. meshes a user saved by hand); everything else is undoable
                PropertyBuilder.DestroyHook = o => { if (o != null && !EditorUtility.IsPersistent(o)) Undo.DestroyObjectImmediate(o); };
                try
                {
                    action(p);
                }
                catch (Exception e)
                {
                    Debug.LogException(e, p);
                }
                finally
                {
                    PropertyBuilder.DestroyHook = null;
                }
                RegisterCreated(p, label);
                EditorUtility.SetDirty(p);
                if (!Application.isPlaying && p.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(p.gameObject.scene);
            }
            Undo.CollapseUndoOperations(group);
            foreach (var p in props) if (p != null) Generated?.Invoke(p);
        }

        static void RegisterCreated(DetroitProperty p, string label)
        {
            foreach (var s in p.lastRebuilt)
            {
                var root = p.transform.Find(PropertyBuilder.NameOf(s));
                if (root == null) continue;
                foreach (Transform c in root) Undo.RegisterCreatedObjectUndo(c.gameObject, label);
            }
            var veg = p.transform.Find("VEGETATION");
            if (veg != null) foreach (Transform c in veg) foreach (Transform cc in c) Undo.RegisterCreatedObjectUndo(cc.gameObject, label);
        }

        public static bool EnsureData(DetroitProperty p)
        {
            bool changed = false;
            if (p.catalog == null) { p.catalog = AssetDatabase.LoadAssetAtPath<KitCatalog>(KitCatalogBuilder.CatalogPath); changed = true; }
            if (p.materials == null) { p.materials = AssetDatabase.LoadAssetAtPath<MaterialLibrary>(MaterialLibraryBuilder.LibraryPath); changed = true; }
            if (changed) EditorUtility.SetDirty(p);
            return p.catalog != null && p.materials != null;
        }

        public static bool SetupKit()
        {
            try
            {
                EditorUtility.DisplayProgressBar("Detroit House Builder", "Importing kit...", 0.05f);
                AssetDatabase.Refresh();
                var cat = KitCatalogBuilder.Build();
                var lib = MaterialLibraryBuilder.Build();
                return cat != null && lib != null;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ------------------------------------------------------------------ menu: actions on the selection
        [MenuItem(MenuRoot + "Generate Selected #&g", priority = 40)]
        static void GenerateSelected() => GenerateMany(SelectedProperties(), "Generate Property", p => p.Generate());

        [MenuItem(MenuRoot + "Randomize Selected #&r", priority = 41)]
        static void RandomizeSelected() => GenerateMany(SelectedProperties(), "Randomize Property", p => p.Randomize(NewSeed()));

        [MenuItem(MenuRoot + "Previous Seed #&LEFT", priority = 42)]
        static void PreviousSeed() => StepHistory(-1);

        [MenuItem(MenuRoot + "Next Seed #&RIGHT", priority = 43)]
        static void NextSeed() => StepHistory(+1);

        [MenuItem(MenuRoot + "Duplicate With New Seed #&d", priority = 44)]
        static void DuplicateSelected()
        {
            var created = new List<GameObject>();
            foreach (var p in SelectedProperties()) { var c = Duplicate(p, true); if (c != null) created.Add(c.gameObject); }
            if (created.Count > 0) Selection.objects = created.ToArray();
        }

        [MenuItem(MenuRoot + "Star Current Variant #&s", priority = 45)]
        static void StarSelected()
        {
            foreach (var p in SelectedProperties())
            {
                Undo.RecordObject(p, "Star Variant");
                p.SaveFavorite();
                EditorUtility.SetDirty(p);
            }
        }

        [MenuItem(MenuRoot + "Generate Selected #&g", true)]
        [MenuItem(MenuRoot + "Randomize Selected #&r", true)]
        [MenuItem(MenuRoot + "Duplicate With New Seed #&d", true)]
        [MenuItem(MenuRoot + "Star Current Variant #&s", true)]
        static bool HasSelection() => Active() != null;

        [MenuItem(MenuRoot + "Previous Seed #&LEFT", true)]
        static bool CanPrevious() { var p = Active(); return p != null && p.CanStepHistory(-1); }

        [MenuItem(MenuRoot + "Next Seed #&RIGHT", true)]
        static bool CanNext() { var p = Active(); return p != null && p.CanStepHistory(+1); }

        public static void StepHistory(int dir)
        {
            var list = SelectedProperties().FindAll(p => p.CanStepHistory(dir));
            GenerateMany(list, dir < 0 ? "Previous Seed" : "Next Seed", p => p.StepHistory(dir));
        }

        [MenuItem(MenuRoot + "Regenerate All Properties In Scene", priority = 60)]
        public static void RegenerateAll()
        {
            var all = new List<DetroitProperty>(UnityEngine.Object.FindObjectsByType<DetroitProperty>());
            GenerateMany(all, "Regenerate All Properties", p => p.Generate());
            Debug.Log($"[DHB] Regenerated {all.Count} properties.");
        }

        // ------------------------------------------------------------------ create
        [MenuItem("GameObject/Detroit House Builder/Property", false, 10)]
        static void CreateAtPivot(MenuCommand cmd) => CreateAtSceneView(cmd.context as GameObject);

        /// <summary>New property centered on the Scene view pivot (on the ground), selected.</summary>
        public static DetroitProperty CreateAtSceneView(GameObject parent = null, PropertySpec spec = null)
        {
            var sv = SceneView.lastActiveSceneView;
            var s = spec ?? new PropertySpec();
            Vector3 pos = sv != null ? sv.pivot : Vector3.zero;
            pos = new Vector3(Mathf.Round((pos.x - s.lotWidth * 0.5f) * 10f) / 10f, 0f, Mathf.Round((pos.z - s.lotDepth * 0.4f) * 10f) / 10f);
            var p = Create(pos, parent, s);
            if (p != null) Selection.activeGameObject = p.gameObject;
            return p;
        }

        /// <summary>New generated property at a world position (optionally under a parent).</summary>
        public static DetroitProperty Create(Vector3 worldPos, GameObject parent = null, PropertySpec spec = null, int seed = 0)
        {
            if (AssetDatabase.LoadAssetAtPath<KitCatalog>(KitCatalogBuilder.CatalogPath) == null) SetupKit();
            Undo.IncrementCurrentGroup();
            var go = new GameObject(NextName());
            Undo.RegisterCreatedObjectUndo(go, "New Property");
            if (parent != null) Undo.SetTransformParent(go.transform, parent.transform, "New Property");
            go.transform.position = worldPos;
            var p = go.AddComponent<DetroitProperty>();
            if (spec != null) p.spec = spec.Clone();
            p.seeds.master = seed != 0 ? seed : NewSeed();
            EnsureData(p);
            GenerateMany(new[] { p }, "New Property", q => q.Generate(), joinCurrentGroup: true);
            return p;
        }

        public static string NextName()
        {
            int n = 0;
            foreach (var e in UnityEngine.Object.FindObjectsByType<DetroitProperty>())
            {
                var name = e.gameObject.name;
                if (name.StartsWith("PROPERTY_") && int.TryParse(name.Substring(9), out int k)) n = Mathf.Max(n, k);
            }
            return $"PROPERTY_{n + 1:000}";
        }

        /// <summary>
        /// Copy of a property placed on the next free lot to its right (same spec, locks and data);
        /// with newSeed it becomes a sibling variation instead of an exact copy.
        /// </summary>
        public static DetroitProperty Duplicate(DetroitProperty src, bool newSeed)
        {
            if (src == null) return null;
            var t = src.transform;
            Vector3 pos = t.position;
            var others = UnityEngine.Object.FindObjectsByType<DetroitProperty>();
            for (int guard = 0; guard < 64; guard++)
            {
                pos += t.right * src.spec.lotWidth;
                bool taken = false;
                foreach (var o in others)
                    if (o != src && Vector3.Distance(o.transform.position, pos) < 0.5f) { taken = true; break; }
                if (!taken) break;
            }
            Undo.IncrementCurrentGroup();
            var go = new GameObject(NextName());
            Undo.RegisterCreatedObjectUndo(go, "Duplicate Property");
            if (t.parent != null) go.transform.SetParent(t.parent, true);
            go.transform.SetPositionAndRotation(pos, t.rotation);
            var p = go.AddComponent<DetroitProperty>();
            p.spec = src.spec.Clone();
            p.seeds = src.seeds.Clone();
            p.locks = new SectionLocks();       // locks refer to the source's stored plan; start free
            p.catalog = src.catalog;
            p.materials = src.materials;
            p.archetype = src.archetype;
            p.buildColliders = src.buildColliders;
            if (newSeed) { p.seeds.ClearOverrides(); p.seeds.master = NewSeed(); }
            GenerateMany(new[] { p }, "Duplicate Property", q => q.Generate(), joinCurrentGroup: true);
            return p;
        }

        // ------------------------------------------------------------------ spec clipboard
        [Serializable]
        class SpecClip
        {
            public PropertySpec spec;
            public SeedSet seeds;
        }

        const string ClipTag = "DHB-SPEC:";

        public static void CopySpec(DetroitProperty p)
        {
            EditorGUIUtility.systemCopyBuffer = ClipTag + JsonUtility.ToJson(new SpecClip { spec = p.spec, seeds = p.seeds }, true);
        }

        public static bool ClipboardHasSpec() => EditorGUIUtility.systemCopyBuffer != null && EditorGUIUtility.systemCopyBuffer.StartsWith(ClipTag);

        /// <summary>Paste the copied spec; withSeeds reproduces the copied property exactly.</summary>
        public static bool PasteSpec(IList<DetroitProperty> targets, bool withSeeds)
        {
            if (!ClipboardHasSpec()) return false;
            SpecClip clip;
            try { clip = JsonUtility.FromJson<SpecClip>(EditorGUIUtility.systemCopyBuffer.Substring(ClipTag.Length)); }
            catch (Exception) { return false; }
            if (clip?.spec == null) return false;
            GenerateMany(targets, withSeeds ? "Paste Property" : "Paste Style", p =>
            {
                p.spec = clip.spec.Clone();
                if (withSeeds && clip.seeds != null) p.seeds = clip.seeds.Clone();
                p.Generate();
            });
            return true;
        }

        // ------------------------------------------------------------------ scene helpers
        public static void Frame(DetroitProperty p, Vector3 lotPos, float radius)
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null || p == null) return;
            sv.Frame(new Bounds(p.transform.TransformPoint(lotPos), Vector3.one * radius * 2f), false);
        }

        public static void FrameProperty(DetroitProperty p)
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null || p == null || p.plan == null) return;
            var lot = p.plan.lot;
            var c = p.transform.TransformPoint(new Vector3(lot.width * 0.5f, 2f, lot.depth * 0.4f));
            sv.Frame(new Bounds(c, new Vector3(lot.width, 8f, lot.depth * 0.9f)), false);
        }
    }
}
