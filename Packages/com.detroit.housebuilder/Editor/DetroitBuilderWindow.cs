using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DetroitHouseBuilder.Editor
{
    /// <summary>
    /// Detroit House Builder main window (Tools > Detroit House Builder > Builder Window, Ctrl+Shift+H).
    /// The action bar (seed, history, GENERATE, RANDOMIZE, Live) stays pinned above the scrolling
    /// PROPERTY / HOUSE / GARAGE / YARD sections and the tool sections below them.
    /// </summary>
    public class DetroitBuilderWindow : EditorWindow
    {
        DetroitProperty _target;
        Vector2 _scroll;
        [SerializeField] bool _fProperty = true, _fHouse = true, _fGarage = true, _fYard = true, _fMaterials, _fLocks = true,
                              _fVariations, _fHistory, _fSeeds, _fIssues = true, _fSections, _fStats, _fTools;
        [SerializeField] int _variationCount = 6;
        readonly VariationBoard _board = new VariationBoard();
        double _liveAt = -1;
        Action _deferred;
        static List<PropertyPreset> _presetAssets;

        static readonly (string label, float w, float d)[] LotPresets =
        {
            ("Detroit 30 x 100 ft", 9.14f, 30.48f), ("Detroit 35 x 110 ft", 10.67f, 33.53f), ("Detroit 40 x 120 ft", 12.19f, 36.58f),
            ("Detroit 45 x 120 ft", 13.72f, 36.58f), ("Detroit 50 x 120 ft", 15.24f, 36.58f), ("Detroit 60 x 125 ft", 18.29f, 38.10f),
        };

        [MenuItem("Tools/Detroit House Builder/Builder Window %#h", priority = 0)]
        [MenuItem("Window/Detroit House Builder")]
        public static void Open()
        {
            var w = GetWindow<DetroitBuilderWindow>("Detroit Builder");
            w.minSize = new Vector2(340, 420);
            w.OnSelectionChange();
        }

        void OnEnable()
        {
            titleContent = new GUIContent("Detroit Builder");
            DhbEditor.Generated += OnGenerated;
            Undo.undoRedoPerformed += Repaint;
            EditorApplication.update += OnUpdate;
            EditorApplication.projectChanged += OnProjectChanged;
            OnSelectionChange();
        }

        void OnDisable()
        {
            DhbEditor.Generated -= OnGenerated;
            Undo.undoRedoPerformed -= Repaint;
            EditorApplication.update -= OnUpdate;
            EditorApplication.projectChanged -= OnProjectChanged;
            _board.Clear();
        }

        void OnGenerated(DetroitProperty p) => Repaint();
        void OnHierarchyChange() => Repaint();
        static void OnProjectChanged() => _presetAssets = null;

        void OnSelectionChange()
        {
            var p = DhbEditor.Active();
            if (p != null && p != _target)
            {
                _target = p;
                _liveAt = -1;
            }
            Repaint();
        }

        void OnUpdate()
        {
            if (_liveAt < 0 || EditorApplication.timeSinceStartup < _liveAt) return;
            _liveAt = -1;
            if (_target != null) DhbEditor.Generate(_target, "Live Update", p => p.Generate());
            Repaint();
        }

        void ScheduleLive()
        {
            if (DhbEditor.Live) _liveAt = EditorApplication.timeSinceStartup + 0.35;
        }

        /// <summary>Run after the GUI pass, when no SerializedObject is mid-edit.</summary>
        void Defer(Action a) => _deferred += a;

        // ======================================================================= GUI
        void OnGUI()
        {
            DrawToolbar();
            if (_target == null)
            {
                _scroll = EditorGUILayout.BeginScrollView(_scroll);
                DrawNoTarget();
                DrawTools(null);
                EditorGUILayout.EndScrollView();
                RunDeferred();
                return;
            }
            DhbEditor.EnsureData(_target);
            var so = new SerializedObject(_target);
            so.Update();
            DrawActionBar(so);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            var spec = so.FindProperty("spec");
            var seeds = so.FindProperty("seeds");
            var locks = so.FindProperty("locks");

            EditorGUI.BeginChangeCheck();
            DrawPropertySection(spec);
            DrawHouseSection(spec);
            DrawGarageSection(spec);
            DrawYardSection(spec);
            if (EditorGUI.EndChangeCheck())
            {
                so.ApplyModifiedProperties();
                ScheduleLive();
            }

            if (Fold(ref _fMaterials, "MATERIALS", _target.locks.materials ? "locked" : null))
                PaletteGUI.Draw(_target, Defer);

            if (Fold(ref _fLocks, "LOCKS", LockBadge(_target.locks)))
                DrawLocks(locks);
            so.ApplyModifiedProperties();

            if (Fold(ref _fVariations, "VARIATIONS", _board.source == _target && _board.items.Count > 0 ? _board.items.Count.ToString() : null))
                DrawVariations();
            if (Fold(ref _fHistory, "HISTORY & FAVORITES", _target.favorites.Count > 0 ? _target.favorites.Count + " starred" : null))
                DrawHistory();
            if (Fold(ref _fSeeds, "SEEDS (advanced)", _target.seeds.AnyOverride ? "overrides" : null))
            {
                DrawSeeds(seeds);
                so.ApplyModifiedProperties();
            }
            if (Fold(ref _fIssues, "VALIDATION", IssueBadgeText(_target)))
                DrawIssues();
            if (Fold(ref _fSections, "SECTIONS"))
                DrawSections();
            if (Fold(ref _fStats, "STATS"))
                DrawStats();
            DrawTools(_target);
            EditorGUILayout.EndScrollView();
            RunDeferred();
        }

        void RunDeferred()
        {
            if (_deferred == null) return;
            var a = _deferred;
            _deferred = null;
            _liveAt = -1;      // the action generates anyway; a button click also flags GUI.changed
            a();
            Repaint();
            GUIUtility.ExitGUI();
        }

        // ----------------------------------------------------------------------- header
        void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("DETROIT HOUSE BUILDER", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("New", "New property centered on the Scene view"), EditorStyles.toolbarButton))
                    Defer(() => { _target = DhbEditor.CreateAtSceneView(); });
                using (new EditorGUI.DisabledScope(_target == null))
                    if (GUILayout.Button(new GUIContent("Frame", "Frame the property in the Scene view"), EditorStyles.toolbarButton))
                        DhbEditor.FrameProperty(_target);
            }
            var t = (DetroitProperty)EditorGUILayout.ObjectField("Property", _target, typeof(DetroitProperty), true);
            if (t != _target) { _target = t; _liveAt = -1; }
        }

        void DrawNoTarget()
        {
            EditorGUILayout.HelpBox("Select a PROPERTY or create a new one. A property is one Detroit residential lot: house, yards, " +
                                    "driveway, garage, fences and the public sidewalk.", MessageType.Info);
            if (GUILayout.Button("New Property", GUILayout.Height(30))) Defer(() => { _target = DhbEditor.CreateAtSceneView(); });
            var all = UnityEngine.Object.FindObjectsByType<DetroitProperty>();
            if (all.Length == 0) return;
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField($"In this scene ({all.Length})", EditorStyles.boldLabel);
            Array.Sort(all, (a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var p in all)
                if (GUILayout.Button(new GUIContent($"{p.name}   seed {p.seeds.master}", p.Summary()), EditorStyles.miniButton))
                {
                    Selection.activeGameObject = p.gameObject;
                    _target = p;
                }
        }

        void DrawActionBar(SerializedObject so)
        {
            var p = _target;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!p.CanStepHistory(-1)))
                        if (GUILayout.Button(new GUIContent("<", "Previous seed (Shift+Alt+Left)"), EditorStyles.miniButtonLeft, GUILayout.Width(24)))
                            Defer(() => DhbEditor.Generate(p, "Previous Seed", q => q.StepHistory(-1)));
                    using (new EditorGUI.DisabledScope(!p.CanStepHistory(+1)))
                        if (GUILayout.Button(new GUIContent(">", "Next seed (Shift+Alt+Right)"), EditorStyles.miniButtonRight, GUILayout.Width(24)))
                            Defer(() => DhbEditor.Generate(p, "Next Seed", q => q.StepHistory(+1)));
                    var master = so.FindProperty("seeds").FindPropertyRelative("master");
                    float lw = EditorGUIUtility.labelWidth;
                    EditorGUIUtility.labelWidth = 34;
                    EditorGUI.BeginChangeCheck();
                    EditorGUILayout.PropertyField(master, new GUIContent("Seed", "Master seed: every section derives its own stream from it"), GUILayout.MinWidth(100));
                    if (EditorGUI.EndChangeCheck()) { so.ApplyModifiedProperties(); ScheduleLive(); }
                    EditorGUIUtility.labelWidth = lw;
                    if (GUILayout.Button(new GUIContent("Copy", "Copy the seed"), EditorStyles.miniButton, GUILayout.Width(40)))
                        EditorGUIUtility.systemCopyBuffer = p.seeds.master.ToString();
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    var bg = GUI.backgroundColor;
                    GUI.backgroundColor = new Color(0.6f, 1f, 0.6f);
                    if (GUILayout.Button(new GUIContent("GENERATE", "Plan and build every unlocked section (Shift+Alt+G)"), GUILayout.Height(30)))
                        Defer(() => DhbEditor.Generate(p, "Generate Property", q => q.Generate()));
                    GUI.backgroundColor = bg;
                    if (GUILayout.Button(new GUIContent("RANDOMIZE", "New master seed, then generate. Locked sections are kept (Shift+Alt+R)"), GUILayout.Height(30), GUILayout.Width(104)))
                        Defer(() => DhbEditor.Generate(p, "Randomize Property", q => q.Randomize(DhbEditor.NewSeed())));
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool live = GUILayout.Toggle(DhbEditor.Live, new GUIContent("Live", "Regenerate automatically after each change"), EditorStyles.miniButtonLeft, GUILayout.Width(38));
                    if (live != DhbEditor.Live) DhbEditor.Live = live;
                    if (GUILayout.Button(new GUIContent("Star", "Save this exact result to Favorites (Shift+Alt+S)"), EditorStyles.miniButtonRight, GUILayout.Width(38)))
                        Defer(() => { Undo.RecordObject(p, "Star Variant"); p.SaveFavorite(); EditorUtility.SetDirty(p); _fHistory = true; });
                    GUILayout.Label(new GUIContent(StatusText(p), p.Summary()), EditorStyles.miniLabel, GUILayout.MinWidth(60));
                    GUILayout.FlexibleSpace();
                    DrawIssueBadge(p);
                }
            }
        }

        static string StatusText(DetroitProperty p)
        {
            if (p.plan == null || !p.plan.valid) return "not generated";
            var h = p.plan.house;
            var st = PropertyStats.Get(p);
            return $"{h.variant} {h.width:F1}x{h.depth:F1} m  ·  {p.lastSpawnCount} pcs  ·  {PropertyStats.Format(st.triangles)} tris  ·  {p.lastGenerateMs:F0} ms";
        }

        static (int errors, int warnings) Count(DetroitProperty p)
        {
            int e = 0, w = 0;
            foreach (var i in p.issues)
            {
                if (i.severity == IssueSeverity.Error) e++;
                else if (i.severity == IssueSeverity.Warning) w++;
            }
            return (e, w);
        }

        static string IssueBadgeText(DetroitProperty p)
        {
            var (e, w) = Count(p);
            if (e == 0 && w == 0) return "OK";
            return e > 0 ? $"{e} error{(e > 1 ? "s" : "")}" + (w > 0 ? $", {w} warn" : "") : $"{w} warning{(w > 1 ? "s" : "")}";
        }

        void DrawIssueBadge(DetroitProperty p)
        {
            var (e, w) = Count(p);
            var style = new GUIStyle(EditorStyles.miniBoldLabel);
            style.normal.textColor = e > 0 ? new Color(1f, 0.35f, 0.3f) : w > 0 ? new Color(1f, 0.75f, 0.2f) : new Color(0.35f, 0.85f, 0.4f);
            if (GUILayout.Button(new GUIContent(IssueBadgeText(p), "Rule check result (click to show)"), style, GUILayout.ExpandWidth(false)))
                _fIssues = true;
        }

        // ----------------------------------------------------------------------- spec sections
        void DrawPropertySection(SerializedProperty spec)
        {
            if (!Fold(ref _fProperty, "PROPERTY")) return;
            PresetRow();
            Prop(spec, "houseType", "House Type");
            var ht = _target.spec.houseType;
            if (ht == HouseType.DetroitRanch || ht == HouseType.Mixed) Prop(spec, "ranchVariant", ht == HouseType.Mixed ? "Ranch Variant" : "Variant");
            if (ht != HouseType.DetroitRanch) Prop(spec, "style", "Style");
            if (_target.plan != null && _target.plan.valid)
            {
                var hp = _target.plan.house;
                string built = hp.IsRanch ? $"Ranch ({hp.variant})" : $"{ObjectNames.NicifyVariableName(hp.style)} · {(hp.stories == 2 ? "2 stories" : hp.halfStory ? "1½ stories" : "1 story")}";
                EditorGUILayout.LabelField(" ", "Built: " + built, EditorStyles.miniLabel);
            }
            LotPresetRow(spec);
            LengthProp(spec, "lotWidth", "Lot Width");
            LengthProp(spec, "lotDepth", "Lot Depth");
            Prop(spec, "drivewaySide", "Driveway");
            Prop(spec, "garage", "Garage");
            Prop(spec, "fenceCoverage", "Fence");
            Prop(spec, "frontFence", "Front Fence");
            Prop(spec, "rearFence", "Rear / Side Fence");
            Prop(spec, "condition", "Condition");
            using (new EditorGUI.IndentLevelScope())
            {
                Prop(spec, "frontSetback", "Front Setback (0=auto)");
                Prop(spec, "sideSetback", "Side Setback (0=auto)");
                Prop(spec, "houseWidth", "House Width (0=auto)");
                Prop(spec, "houseDepth", "House Depth (0=auto)");
                Prop(spec, "treeLawnWidth", "Tree Lawn");
                Prop(spec, "hasAlley", "Rear Alley");
                Prop(spec, "includePublicRightOfWay", "Sidewalk + Curb");
            }
        }

        void DrawHouseSection(SerializedProperty spec)
        {
            if (!Fold(ref _fHouse, "HOUSE", _target.locks.house ? "locked" : null)) return;
            Prop(spec, "roof", "Roof Type");
            Prop(spec, "pitch", "Pitch");
            Prop(spec, "exterior", "Exterior");
            Prop(spec, "accent", "Accent");
            Prop(spec, "porch", "Porch");
            Prop(spec, "pictureWindow", "Picture Window");
            Prop(spec, "bedroomWindows", "Bedroom Windows");
            Prop(spec, "chimney", "Chimney");
            Prop(spec, "security", "Security");
            Prop(spec, "windowAwnings", "Window Awnings");
            Prop(spec, "windowAC", "Window AC Units");
            var p = _target;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (RerollButton("Re-roll House", "New house seed; the site is replanned around it", p.locks.house))
                    Defer(() => DhbEditor.Generate(p, "Regenerate House", q => q.Regenerate(Section.House, DhbEditor.NewSeed())));
                if (RerollButton("New Materials", "New material seed; geometry unchanged", p.locks.materials))
                    Defer(() => DhbEditor.Generate(p, "New Materials", q => q.RegenerateMaterials(DhbEditor.NewSeed())));
            }
        }

        /// <summary>A re-roll button that is disabled (and says why) while its section is locked.</summary>
        static bool RerollButton(string label, string tip, bool locked)
        {
            using (new EditorGUI.DisabledScope(locked))
                return GUILayout.Button(new GUIContent(label, locked ? "Locked: unlock it in LOCKS to re-roll" : tip));
        }

        void DrawGarageSection(SerializedProperty spec)
        {
            if (!Fold(ref _fGarage, "GARAGE", _target.locks.garage ? "locked" : null)) return;
            Prop(spec, "garage", "Type");
            Prop(spec, "garageMaterial", "Material");
            Prop(spec, "garageRoof", "Roof");
            Prop(spec, "garageAccess", "Access");
            var p = _target;
            if (RerollButton("Re-roll Garage", "New garage seed; the driveway and backyard adapt", p.locks.garage))
                Defer(() => DhbEditor.Generate(p, "Regenerate Garage", q => q.Regenerate(Section.Garage, DhbEditor.NewSeed())));
        }

        void DrawYardSection(SerializedProperty spec)
        {
            if (!Fold(ref _fYard, "YARD")) return;
            Prop(spec, "frontLawn", "Front Lawn");
            Prop(spec, "backyard", "Backyard");
            Prop(spec, "vegetation", "Vegetation");
            Prop(spec, "streetTree", "Street Tree");
            Prop(spec, "driveway", "Driveway Surface");
            Prop(spec, "frontWalk", "Front Walk");
            Prop(spec, "frontHedge", "Front Hedge");
            var p = _target;
            EditorGUILayout.LabelField("Re-roll", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (RerollButton("Front Yard", "New yard seed: walks, beds, plants", p.locks.frontYard)) Defer(() => DhbEditor.Generate(p, "Regenerate Front Yard", q => q.Regenerate(Section.FrontYard, DhbEditor.NewSeed())));
                if (RerollButton("Backyard", "New clutter seed: props, patio, plants", p.locks.backyard)) Defer(() => DhbEditor.Generate(p, "Regenerate Backyard", q => q.Regenerate(Section.Backyard, DhbEditor.NewSeed())));
                if (RerollButton("Fence", "New fence seed: gates and runs", p.locks.fence)) Defer(() => DhbEditor.Generate(p, "Regenerate Fence", q => q.Regenerate(Section.Fences, DhbEditor.NewSeed())));
                if (RerollButton("Driveway", "New driveway seed (surface, panels)", p.locks.driveway)) Defer(() => DhbEditor.Generate(p, "Regenerate Driveway", q => q.Regenerate(Section.Driveway, DhbEditor.NewSeed())));
            }
        }

        void PresetRow()
        {
            if (_presetAssets == null)
            {
                _presetAssets = new List<PropertyPreset>();
                foreach (var guid in AssetDatabase.FindAssets("t:PropertyPreset"))
                {
                    var a = AssetDatabase.LoadAssetAtPath<PropertyPreset>(AssetDatabase.GUIDToAssetPath(guid));
                    if (a != null) _presetAssets.Add(a);
                }
            }
            var names = new List<GUIContent> { new GUIContent("Choose...") };
            foreach (var b in BuiltInPresets.All) names.Add(new GUIContent(b.name, b.description));
            foreach (var a in _presetAssets) names.Add(new GUIContent("Saved/" + a.name, a.description));
            names.Add(new GUIContent("Save current as preset..."));
            int sel = EditorGUILayout.Popup(new GUIContent("Preset", "Start from a typical Detroit configuration (the seed is kept)"), 0, names.ToArray());
            if (sel <= 0) return;
            var p = _target;
            int nb = BuiltInPresets.All.Length;
            if (sel <= nb)
            {
                int i = sel - 1;
                Defer(() => DhbEditor.Generate(p, "Apply Preset", q => { q.spec = BuiltInPresets.Build(i); q.Generate(); }));
            }
            else if (sel <= nb + _presetAssets.Count)
            {
                var a = _presetAssets[sel - nb - 1];
                Defer(() => DhbEditor.Generate(p, "Apply Preset", q => { a.ApplyTo(q); q.Generate(); }));
            }
            else Defer(() => SavePreset(p));
        }

        static void SavePreset(DetroitProperty p)
        {
            const string folder = "Assets/DetroitHouseBuilder/Presets";
            KitCatalogBuilder.EnsureFolder(folder);
            string path = EditorUtility.SaveFilePanelInProject("Save Property Preset", "Preset_" + p.spec.condition, "asset",
                                                               "Save the current spec as a reusable preset.", folder);
            if (string.IsNullOrEmpty(path)) return;
            var preset = CreateInstance<PropertyPreset>();
            preset.spec = p.spec.Clone();
            preset.seeds = p.seeds.Clone();
            preset.description = p.Summary();
            AssetDatabase.CreateAsset(preset, path);
            AssetDatabase.SaveAssets();
            _presetAssets = null;
            EditorGUIUtility.PingObject(preset);
        }

        void LotPresetRow(SerializedProperty spec)
        {
            var labels = new string[LotPresets.Length + 1];
            labels[0] = "Lot size...";
            for (int i = 0; i < LotPresets.Length; i++) labels[i + 1] = LotPresets[i].label;
            int sel = EditorGUILayout.Popup(" ", 0, labels);
            if (sel > 0)
            {
                spec.FindPropertyRelative("lotWidth").floatValue = LotPresets[sel - 1].w;
                spec.FindPropertyRelative("lotDepth").floatValue = LotPresets[sel - 1].d;
                GUI.changed = true;
            }
        }

        // ----------------------------------------------------------------------- locks / seeds
        static string LockBadge(SectionLocks l)
        {
            int n = (l.house ? 1 : 0) + (l.roof ? 1 : 0) + (l.materials ? 1 : 0) + (l.garage ? 1 : 0) + (l.frontYard ? 1 : 0) + (l.backyard ? 1 : 0) + (l.fence ? 1 : 0) + (l.driveway ? 1 : 0);
            return n > 0 ? n + " locked" : null;
        }

        void DrawLocks(SerializedProperty locks)
        {
            EditorGUILayout.LabelField("Locked sections keep their plan and objects on Generate / Randomize.", EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                Toggle(locks, "house", "House"); Toggle(locks, "roof", "Roof"); Toggle(locks, "materials", "Materials"); Toggle(locks, "garage", "Garage");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                Toggle(locks, "frontYard", "Front Yard"); Toggle(locks, "backyard", "Backyard"); Toggle(locks, "fence", "Fence"); Toggle(locks, "driveway", "Driveway");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Lock All", EditorStyles.miniButtonLeft)) SetAll(locks, true);
                if (GUILayout.Button("Unlock All", EditorStyles.miniButtonRight)) SetAll(locks, false);
            }
        }

        static void SetAll(SerializedProperty locks, bool v)
        {
            foreach (var n in new[] { "house", "roof", "materials", "garage", "frontYard", "backyard", "fence", "driveway" })
                locks.FindPropertyRelative(n).boolValue = v;
        }

        void DrawSeeds(SerializedProperty seeds)
        {
            EditorGUILayout.LabelField("Every stream derives from the master seed unless overridden. Re-roll buttons set these.", EditorStyles.wordWrappedMiniLabel);
            SeedRow(seeds, "overrideHouse", "house", "House");
            SeedRow(seeds, "overrideMaterial", "material", "Material");
            SeedRow(seeds, "overrideGarage", "garage", "Garage");
            SeedRow(seeds, "overrideDriveway", "driveway", "Driveway");
            SeedRow(seeds, "overrideYard", "yard", "Yard");
            SeedRow(seeds, "overrideFence", "fence", "Fence");
            SeedRow(seeds, "overrideClutter", "clutter", "Backyard / Clutter");
            if (GUILayout.Button("Clear overrides (derive all from master)"))
                foreach (var n in new[] { "overrideHouse", "overrideMaterial", "overrideYard", "overrideGarage", "overrideClutter", "overrideDriveway", "overrideFence" })
                    seeds.FindPropertyRelative(n).boolValue = false;
        }

        // ----------------------------------------------------------------------- variations
        void DrawVariations()
        {
            EditorGUILayout.LabelField("Alternative seeds for this spec, rendered off-scene. Locked sections stay fixed. Click one to apply it.",
                                       EditorStyles.wordWrappedMiniLabel);
            var p = _target;
            using (new EditorGUILayout.HorizontalScope())
            {
                _variationCount = EditorGUILayout.IntSlider(_variationCount, 2, 12);
                if (GUILayout.Button(_board.items.Count > 0 && _board.source == p ? "Refresh" : "Render", GUILayout.Width(70)))
                {
                    int n = _variationCount;
                    Defer(() => _board.Build(p, n, 320, 200));
                }
            }
            if (_board.source != p || _board.items.Count == 0) return;
            const float cellW = 164f, thumbH = 102f;
            int cols = Mathf.Max(1, Mathf.FloorToInt((position.width - 24f) / cellW));
            for (int i = 0; i < _board.items.Count; i += cols)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int c = 0; c < cols && i + c < _board.items.Count; c++)
                    {
                        var it = _board.items[i + c];
                        using (new EditorGUILayout.VerticalScope(GUILayout.Width(cellW - 4)))
                        {
                            var r = GUILayoutUtility.GetRect(cellW - 4, thumbH, GUILayout.Width(cellW - 4), GUILayout.Height(thumbH));
                            bool current = it.seed == p.seeds.master;
                            if (GUI.Button(r, new GUIContent(it.thumb, $"Seed {it.seed}\n{it.summary}\nClick to apply")))
                            {
                                int seed = it.seed;
                                Defer(() => DhbEditor.Generate(p, "Apply Variation", q => q.Randomize(seed)));
                            }
                            if (current && Event.current.type == EventType.Repaint)
                                DrawFrame(r, new Color(0.3f, 0.8f, 1f), 2f);
                            string issues = it.errors > 0 ? $"  {it.errors} err" : it.warnings > 0 ? $"  {it.warnings} warn" : "";
                            GUILayout.Label($"seed {it.seed}{issues}", EditorStyles.centeredGreyMiniLabel);
                        }
                    }
                    GUILayout.FlexibleSpace();
                }
            }
        }

        static void DrawFrame(Rect r, Color c, float t)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, t), c);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - t, r.width, t), c);
            EditorGUI.DrawRect(new Rect(r.x, r.y, t, r.height), c);
            EditorGUI.DrawRect(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        // ----------------------------------------------------------------------- history / favorites
        void DrawHistory()
        {
            var p = _target;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"History  {p.historyIndex + 1} / {p.seedHistory.Count}", GUILayout.Width(110));
                using (new EditorGUI.DisabledScope(!p.CanStepHistory(-1)))
                    if (GUILayout.Button("<", EditorStyles.miniButtonLeft, GUILayout.Width(24))) Defer(() => DhbEditor.Generate(p, "Previous Seed", q => q.StepHistory(-1)));
                using (new EditorGUI.DisabledScope(!p.CanStepHistory(+1)))
                    if (GUILayout.Button(">", EditorStyles.miniButtonRight, GUILayout.Width(24))) Defer(() => DhbEditor.Generate(p, "Next Seed", q => q.StepHistory(+1)));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("Clear", "Forget the seed history"), EditorStyles.miniButton, GUILayout.Width(44)))
                {
                    Undo.RecordObject(p, "Clear History");
                    p.seedHistory.Clear();
                    p.historyIndex = -1;
                    EditorUtility.SetDirty(p);
                }
            }
            if (p.seedHistory.Count > 0)
            {
                // most recent seeds as quick buttons
                using (new EditorGUILayout.HorizontalScope())
                {
                    int shown = 0;
                    for (int i = p.seedHistory.Count - 1; i >= 0 && shown < 6; i--, shown++)
                    {
                        int idx = i;
                        bool cur = i == p.historyIndex;
                        if (GUILayout.Toggle(cur, p.seedHistory[i].ToString(), EditorStyles.miniButton) && !cur)
                            Defer(() => DhbEditor.Generate(p, "History Seed", q => q.StepHistory(idx - q.historyIndex)));
                    }
                    GUILayout.FlexibleSpace();
                }
            }
            EditorGUILayout.Space(4);
            if (p.favorites.Count == 0)
                EditorGUILayout.LabelField("No favorites yet: press Star (Shift+Alt+S) on a result you like.", EditorStyles.wordWrappedMiniLabel);
            for (int i = 0; i < p.favorites.Count; i++)
            {
                var f = p.favorites[i];
                int idx = i;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    string n = EditorGUILayout.DelayedTextField(f.name, GUILayout.Width(120));
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(p, "Rename Favorite");
                        f.name = n;
                        EditorUtility.SetDirty(p);
                    }
                    GUILayout.Label(new GUIContent(f.summary, f.summary), EditorStyles.miniLabel, GUILayout.MinWidth(40));
                    if (GUILayout.Button(new GUIContent("Apply", "Restore this spec and its seeds"), EditorStyles.miniButtonLeft, GUILayout.Width(44)))
                        Defer(() => DhbEditor.Generate(p, "Apply Favorite", q => q.ApplyFavorite(q.favorites[idx])));
                    if (GUILayout.Button(new GUIContent("x", "Remove"), EditorStyles.miniButtonRight, GUILayout.Width(20)))
                        Defer(() => { Undo.RecordObject(p, "Remove Favorite"); p.favorites.RemoveAt(idx); EditorUtility.SetDirty(p); });
                }
            }
        }

        // ----------------------------------------------------------------------- validation
        void DrawIssues()
        {
            var p = _target;
            if (p.plan != null && p.plan.valid)
            {
                var h = p.plan.house;
                EditorGUILayout.LabelField($"{h.variant} {h.width:F1} x {h.depth:F1} m, roof {h.roof.type} {h.roof.pitchId}, {h.openings.Count} openings, {p.lastSpawnCount} kit pieces",
                                           EditorStyles.miniLabel);
            }
            bool show = SceneTools.ShowIssueMarkers;
            bool ns = EditorGUILayout.ToggleLeft(new GUIContent("Show issue markers in the Scene view", "Colored markers where rules fail"), show);
            if (ns != show) { SceneTools.ShowIssueMarkers = ns; SceneView.RepaintAll(); }
            if (p.issues.Count == 0) EditorGUILayout.HelpBox("All rules pass.", MessageType.None);
            foreach (var i in p.issues)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var type = i.severity == IssueSeverity.Error ? MessageType.Error : i.severity == IssueSeverity.Warning ? MessageType.Warning : MessageType.Info;
                    EditorGUILayout.HelpBox($"{i.rule}: {i.message}", type);
                    if (i.hasLocation)
                    {
                        var issue = i;
                        if (GUILayout.Button(new GUIContent("Frame", "Show it in the Scene view"), GUILayout.Width(48), GUILayout.Height(36)))
                        {
                            Selection.activeGameObject = p.gameObject;
                            DhbEditor.Frame(p, issue.location, issue.radius);
                            SceneTools.Flash(p, issue);
                        }
                    }
                }
            }
            if (p.missingPieces.Count > 0)
                EditorGUILayout.HelpBox("Missing kit pieces: " + string.Join(", ", p.missingPieces) + "\nRebuild the kit in Blender, then Tools > Setup Kit.", MessageType.Warning);
        }

        // ----------------------------------------------------------------------- sections / stats
        void DrawSections()
        {
            var p = _target;
            var st = PropertyStats.Get(p);
            for (int i = 0; i < PropertyBuilder.SectionNames.Length; i++)
            {
                string name = PropertyBuilder.SectionNames[i];
                var t = p.transform.Find(name);
                if (t == null) continue;
                var go = t.gameObject;
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool hidden = SceneVisibilityManager.instance.IsHidden(go, true);
                    bool vis = GUILayout.Toggle(!hidden, GUIContent.none, GUILayout.Width(16));
                    if (vis == hidden) SceneVisibilityManager.instance.ToggleVisibility(go, true);
                    bool locked = p.locks.IsLocked((Section)i);
                    GUILayout.Label(new GUIContent(name + (locked ? "  (locked)" : ""), "Scene visibility only; nothing is deleted"), GUILayout.Width(150));
                    st.trisBySection.TryGetValue(name, out int tris);
                    GUILayout.Label($"{t.childCount} obj  {PropertyStats.Format(tris)} tris", EditorStyles.miniLabel);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Select", EditorStyles.miniButton, GUILayout.Width(48))) Selection.activeGameObject = go;
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Show All", EditorStyles.miniButtonLeft))
                    foreach (Transform c in p.transform) SceneVisibilityManager.instance.Show(c.gameObject, true);
                if (GUILayout.Button(new GUIContent("House Only", "Hide everything but the house"), EditorStyles.miniButtonRight))
                    foreach (Transform c in p.transform)
                    {
                        if (c.name == "HOUSE") SceneVisibilityManager.instance.Show(c.gameObject, true);
                        else SceneVisibilityManager.instance.Hide(c.gameObject, true);
                    }
            }
        }

        void DrawStats()
        {
            var p = _target;
            var s = PropertyStats.Get(p);
            Row("Kit pieces", p.lastSpawnCount.ToString());
            Row("Objects", s.objects.ToString());
            Row("Renderers (LOD0)", s.renderers.ToString());
            Row("Triangles (LOD0)", s.triangles.ToString("N0"));
            Row("Materials", s.materials.ToString());
            Row("LOD groups", s.lodGroups.ToString());
            Row("Colliders", s.colliders.ToString());
            Row("Last generate", $"{p.lastGenerateMs:F0} ms");
            Row("Bounds", $"{s.bounds.size.x:F1} x {s.bounds.size.y:F1} x {s.bounds.size.z:F1} m");
        }

        static void Row(string a, string b)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(a, EditorStyles.miniLabel, GUILayout.Width(120));
                GUILayout.Label(b, EditorStyles.miniBoldLabel);
            }
        }

        // ----------------------------------------------------------------------- tools
        void DrawTools(DetroitProperty p)
        {
            if (!Fold(ref _fTools, "TOOLS")) return;
            EditorGUILayout.LabelField("Kit", EditorStyles.miniBoldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Setup Kit", "Rebuild the kit catalog and material library from Kit/kit_manifest.json"))) Defer(() => DhbEditor.SetupKit());
                if (GUILayout.Button("Catalog")) Defer(() => KitCatalogBuilder.Build());
                if (GUILayout.Button("Materials")) Defer(() => MaterialLibraryBuilder.Build());
            }
            bool auto = KitAutoRefresh.Enabled;
            bool na = EditorGUILayout.ToggleLeft(new GUIContent("Auto-refresh when Blender re-exports the kit", "Rebuild catalog + materials whenever kit_manifest.json is reimported"), auto);
            if (na != auto) KitAutoRefresh.Enabled = na;
            var cat = p != null ? p.catalog : AssetDatabase.LoadAssetAtPath<KitCatalog>(KitCatalogBuilder.CatalogPath);
            var lib = p != null ? p.materials : AssetDatabase.LoadAssetAtPath<MaterialLibrary>(MaterialLibraryBuilder.LibraryPath);
            EditorGUILayout.LabelField(cat != null && lib != null ? $"{cat.pieces.Count} kit pieces, {lib.entries.Count} materials" : "Kit not set up", EditorStyles.miniLabel);

            if (p == null) return;
            EditorGUILayout.LabelField("Property", EditorStyles.miniBoldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Duplicate", "Exact copy on the next lot to the right"))) Defer(() => Selection.activeGameObject = DhbEditor.Duplicate(p, false).gameObject);
                if (GUILayout.Button(new GUIContent("Duplicate + New Seed", "Sibling variation on the next lot (Shift+Alt+D)"))) Defer(() => Selection.activeGameObject = DhbEditor.Duplicate(p, true).gameObject);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Copy Spec", "Copy spec + seeds to the clipboard (JSON)"))) DhbEditor.CopySpec(p);
                using (new EditorGUI.DisabledScope(!DhbEditor.ClipboardHasSpec()))
                {
                    if (GUILayout.Button(new GUIContent("Paste Style", "Apply the copied spec, keep this property's seeds"))) Defer(() => DhbEditor.PasteSpec(new[] { p }, false));
                    if (GUILayout.Button(new GUIContent("Paste Exact", "Apply the copied spec and seeds"))) Defer(() => DhbEditor.PasteSpec(new[] { p }, true));
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Bake to Prefab", "Static prefab with lightmap UVs; the property stays live"))) Defer(() =>
                {
                    string path = PropertyBaker.Bake(p);
                    EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                });
                if (GUILayout.Button(new GUIContent("Regenerate All in Scene", "Every property in the open scenes"))) Defer(DhbEditor.RegenerateAll);
            }
            EditorGUI.BeginChangeCheck();
            bool cols = EditorGUILayout.ToggleLeft("Build colliders", p.buildColliders);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(p, "Toggle Colliders");
                p.buildColliders = cols;
                EditorUtility.SetDirty(p);
            }
        }

        // ----------------------------------------------------------------------- widgets
        static bool Fold(ref bool state, string label, string badge = null)
        {
            EditorGUILayout.Space(3);
            state = EditorGUILayout.BeginFoldoutHeaderGroup(state, badge != null ? $"{label}   [{badge}]" : label);
            EditorGUILayout.EndFoldoutHeaderGroup();
            return state;
        }

        static void Prop(SerializedProperty parent, string name, string label)
        {
            var p = parent.FindPropertyRelative(name);
            if (p != null) EditorGUILayout.PropertyField(p, new GUIContent(label, p.tooltip));
        }

        static void LengthProp(SerializedProperty parent, string name, string label)
        {
            var p = parent.FindPropertyRelative(name);
            if (p == null) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(p, new GUIContent(label + " (m)", p.tooltip));
                GUILayout.Label($"{p.floatValue / 0.3048f:F0} ft", EditorStyles.miniLabel, GUILayout.Width(40));
            }
        }

        static void Toggle(SerializedProperty parent, string name, string label)
        {
            var p = parent.FindPropertyRelative(name);
            p.boolValue = GUILayout.Toggle(p.boolValue, label, "Button");
        }

        static void SeedRow(SerializedProperty seeds, string flag, string value, string label)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var f = seeds.FindPropertyRelative(flag);
                f.boolValue = EditorGUILayout.ToggleLeft(label, f.boolValue, GUILayout.Width(130));
                using (new EditorGUI.DisabledScope(!f.boolValue))
                    EditorGUILayout.PropertyField(seeds.FindPropertyRelative(value), GUIContent.none);
            }
        }

        // ----------------------------------------------------------------------- compatibility API
        public static void Generate(DetroitProperty p, string label, Action<DetroitProperty> action) => DhbEditor.Generate(p, label, action);
        public static bool EnsureData(DetroitProperty p) => DhbEditor.EnsureData(p);
        public static bool SetupKit() => DhbEditor.SetupKit();

        /// <summary>New property on the next free lot to the right of the existing ones.</summary>
        [MenuItem("Tools/Detroit House Builder/New Property", priority = 1)]
        public static DetroitProperty CreateProperty()
        {
            float x = 0f;
            foreach (var e in UnityEngine.Object.FindObjectsByType<DetroitProperty>())
                x = Mathf.Max(x, e.transform.position.x + e.spec.lotWidth);
            var p = DhbEditor.Create(new Vector3(x, 0f, 0f));
            Selection.activeGameObject = p.gameObject;
            return p;
        }
    }
}
