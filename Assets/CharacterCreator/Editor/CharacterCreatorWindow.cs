using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Unity Editor window for browsing presets, previewing characters in an isolated 3D turntable, tweaking core
    /// look/face/body/hair settings, validating recipes, spawning live characters into the active scene, and baking
    /// standalone game-ready prefabs via <see cref="CharacterBaker"/> — all without leaving Edit mode.
    /// </summary>
    public class CharacterCreatorWindow : EditorWindow
    {
        const string HairLibraryPath = CharacterImportPostprocessor.Root + "HairLibrary.asset";

        sealed class Entry
        {
            public string label, source, assetPath;
            public bool isSingleFile;
            public CharacterRecipe recipe;
        }

        readonly List<Entry> _entries = new List<Entry>();
        CharacterRecipe _recipe;
        string _selectedSourcePath;
        bool _selectedSingleFile;
        string _search = "";
        int _bodyFilter; // 0 = All, 1 = Male, 2 = Female
        Vector2 _listScroll, _inspectorScroll;
        string _statusMessage;
        MessageType _statusType = MessageType.None;
        string _expressionId = "neutral";
        List<string> _cachedProblems = new List<string>();

        // 3D turntable preview state
        PreviewRenderUtility _preview;
        GameObject _previewGo;
        string _previewBody;
        bool _previewDirty;
        float _yaw = 28f, _pitch = 4f, _zoom = 0.22f;
        Vector3 _headLocal = new Vector3(0f, 1.62f, 0f);

        GameObject _malePrefab, _femalePrefab;
        HairLibrary _hairLib;
        SkinDecalLibrary _decalLib;
        ClothingLibrary _clothLib;

        // Cached GUI label arrays (avoid LINQ allocations on every OnGUI event)
        static readonly string[] BodyFilterLabels = { "All", "Male", "Female" };
        static readonly string[] BodyLabels = { "Male", "Female" };
        static readonly string[] StyleLabels = { "Realistic", "Anime" };
        static readonly string[] ExpressionLabels = CreatorCatalog.Expressions.Select(e => e.label).ToArray();
        static readonly string[] BuildLabels = CreatorCatalog.BodyTypes.Select(b => b.label).ToArray();
        static readonly string[] BeardLabels = BeardStyles.All.Select(b => b.label).ToArray();
        List<string> _cachedEyeIds = new List<string>();
        string[] _cachedEyeLabels = Array.Empty<string>();
        List<(string id, string label)> _cachedHairStyles = new List<(string, string)>();
        string[] _cachedHairLabels = Array.Empty<string>();
        string _cachedOptionsBody;

        [MenuItem("Slop Creator/Character Creator Window", priority = 15)]
        public static void ShowWindow()
        {
            var win = GetWindow<CharacterCreatorWindow>("Slop Character Creator");
            win.minSize = new Vector2(980f, 600f);
            win.Show();
        }

        void OnEnable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            LoadLibraries();
            RefreshEntries();
            if (_recipe == null)
            {
                if (_entries.Count > 0) SelectEntry(_entries[0]);
                else StartNew("Male");
            }
            else _previewDirty = true;
        }

        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            DestroyPreview();
        }

        void OnDestroy()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            DestroyPreview();
        }

        void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                // Release preview RenderTextures & duplicate character rig while Play Mode runs (saves VRAM on 14 GB systems).
                DestroyPreview();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                _previewDirty = true;
                Repaint();
            }
        }

        void Update()
        {
            if (_previewDirty && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                _previewDirty = false;
                RebuildPreview();
            }
        }

        void LoadLibraries()
        {
            _malePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPipeline.PrefabPath("Male"));
            _femalePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPipeline.PrefabPath("Female"));
            _hairLib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath);
            _decalLib = _malePrefab != null && _malePrefab.TryGetComponent<CharacterDecals>(out var d) ? d.library : null;
            _clothLib = _malePrefab != null && _malePrefab.TryGetComponent<CharacterOutfit>(out var o) ? o.library : null;
        }

        void RefreshEntries()
        {
            _entries.Clear();
            string dir = CharacterCreatorController.PresetsAssetFolder;
            if (!AssetDatabase.IsValidFolder(dir)) return;
            var guids = AssetDatabase.FindAssets("t:TextAsset", new[] { dir });
            foreach (var guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (ta == null) continue;
                string source = Path.GetFileNameWithoutExtension(path);
                bool isList = ta.text.Contains("\"presets\"");
                foreach (var r in CharacterCreatorController.ParseRecipes(ta.text))
                {
                    string name = string.IsNullOrEmpty(r.displayName) ? r.id : r.displayName;
                    _entries.Add(new Entry
                    {
                        label = name,
                        source = source,
                        assetPath = path,
                        isSingleFile = !isList,
                        recipe = r,
                    });
                }
            }
            _entries.Sort((a, b) =>
            {
                int ga = a.source == PresetImport.LineupFile ? 0 : a.isSingleFile ? 1 : 2;
                int gb = b.source == PresetImport.LineupFile ? 0 : b.isSingleFile ? 1 : 2;
                int cmp = ga.CompareTo(gb);
                return cmp != 0 ? cmp : string.Compare(a.label, b.label, StringComparison.OrdinalIgnoreCase);
            });
        }

        void SelectEntry(Entry e)
        {
            _recipe = CharacterCreatorController.Clone(e.recipe);
            _selectedSourcePath = e.assetPath;
            _selectedSingleFile = e.isSingleFile;
            _statusMessage = null;
            RebuildPreview();
        }

        void StartNew(string body)
        {
            _recipe = CharacterCreatorController.DefaultRecipe(body);
            _selectedSourcePath = null;
            _selectedSingleFile = false;
            _statusMessage = null;
            RebuildPreview();
        }

        // ------------------------------------------------------------------ 3D preview

        void EnsurePreview()
        {
            if (_preview != null) return;
            _preview = new PreviewRenderUtility();
            _preview.cameraFieldOfView = 22f;
            _preview.camera.nearClipPlane = 0.03f;
            _preview.camera.farClipPlane = 60f;
            _preview.camera.clearFlags = CameraClearFlags.SolidColor;
            _preview.camera.backgroundColor = new Color(0.11f, 0.115f, 0.13f, 1f);
            _preview.ambientColor = new Color(0.32f, 0.33f, 0.35f, 1f);
            if (_preview.lights.Length > 0)
            {
                _preview.lights[0].color = new Color(1f, 0.96f, 0.91f);
                _preview.lights[0].intensity = 1.15f;
                _preview.lights[0].transform.rotation = Quaternion.Euler(36f, 138f, 0f);
            }
            if (_preview.lights.Length > 1)
            {
                _preview.lights[1].color = new Color(0.86f, 0.92f, 1f);
                _preview.lights[1].intensity = 0.55f;
                _preview.lights[1].transform.rotation = Quaternion.Euler(18f, -25f, 0f);
            }
        }

        void RebuildPreview()
        {
            if (_recipe == null) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                RefreshOptionCaches();
                RefreshValidation();
                return;
            }
            EnsurePreview();
            var prefab = _recipe.bodyType == "Female" ? _femalePrefab : _malePrefab;
            if (prefab == null)
            {
                LoadLibraries();
                prefab = _recipe.bodyType == "Female" ? _femalePrefab : _malePrefab;
            }
            if (prefab == null) return;

            if (_previewGo == null || _previewBody != _recipe.bodyType)
            {
                if (_previewGo != null)
                {
                    _previewGo.SetActive(false);
                    DestroyImmediate(_previewGo);
                }
                _previewGo = Instantiate(prefab);
                _previewGo.hideFlags = HideFlags.HideAndDontSave;
                _preview.AddSingleGO(_previewGo);
                _previewBody = _recipe.bodyType;
                CreatorPose.Relax(_previewGo);
                var anim = _previewGo.GetComponent<Animator>();
                var head = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                _headLocal = head != null ? _previewGo.transform.InverseTransformPoint(head.position) : new Vector3(0f, 1.62f, 0f);
            }

            CharacterRecipeApplier.Apply(_previewGo, _recipe, _hairLib);
            ApplyPreviewExpression();
            RefreshOptionCaches();
            RefreshValidation();
            Repaint();
        }

        void RefreshOptionCaches(bool force = false)
        {
            string body = _recipe?.bodyType ?? "Male";
            if (!force && _cachedOptionsBody == body && _cachedHairStyles.Count > 0) return;
            _cachedOptionsBody = body;
            _cachedEyeIds = EyeColors();
            _cachedEyeLabels = _cachedEyeIds.Select(CreatorCatalog.Humanize).ToArray();
            _cachedHairStyles = AvailableHairStyles();
            _cachedHairLabels = _cachedHairStyles.Select(s => s.label).ToArray();
        }

        void RefreshValidation()
        {
            var prefab = _recipe?.bodyType == "Female" ? _femalePrefab : _malePrefab;
            _cachedProblems = _recipe != null ? PresetImport.Check(_recipe, prefab, _hairLib, _decalLib, _clothLib) : new List<string>();
        }

        void ApplyPreviewExpression()
        {
            if (_previewGo == null || !_previewGo.TryGetComponent<CharacterBlendshapes>(out var shapes)) return;
            var expr = CreatorCatalog.ExpressionById(_expressionId);
            foreach (var other in CreatorCatalog.Expressions)
                foreach (var (s, _) in other.shapes)
                    if (shapes.Has(s)) shapes.Set(s, GetShape(s));
            foreach (var (s, v) in expr.shapes)
                if (shapes.Has(s)) shapes.Set(s, Mathf.Clamp01(GetShape(s) + v));
        }

        void DestroyPreview()
        {
            if (_previewGo != null)
            {
                _previewGo.SetActive(false); // fires CharacterDecals.OnDisable() immediately to release RenderTextures
                DestroyImmediate(_previewGo);
                _previewGo = null;
            }
            _previewBody = null;
            if (_preview != null)
            {
                try { _preview.Cleanup(); } catch { }
                _preview = null;
            }
        }

        // ------------------------------------------------------------------ GUI

        void OnGUI()
        {
            if (_recipe == null)
            {
                EditorGUILayout.HelpBox("No character loaded. Build the character prefabs first (tools\\build_characters.ps1).", MessageType.Info);
                return;
            }

            EditorGUILayout.BeginHorizontal();
            DrawLibraryPane();
            DrawPreviewPane();
            DrawInspectorPane();
            EditorGUILayout.EndHorizontal();
        }

        void DrawLibraryPane()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(260f));
            GUILayout.Space(6f);
            EditorGUILayout.LabelField("PRESETS & RECIPES", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
            if (GUILayout.Button("Refresh", EditorStyles.miniButton, GUILayout.Width(54f)))
            {
                LoadLibraries();
                RefreshEntries();
                RefreshOptionCaches(force: true);
            }
            EditorGUILayout.EndHorizontal();

            _bodyFilter = GUILayout.Toolbar(_bodyFilter, BodyFilterLabels);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ New Male")) StartNew("Male");
            if (GUILayout.Button("+ New Female")) StartNew("Female");
            EditorGUILayout.EndHorizontal();
            var prevMatchBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.95f, 0.72f, 0.2f);
            if (GUILayout.Button("Match from Photo (Headshot)...", GUILayout.Height(24f)))
                OpenPhotoMatch();
            GUI.backgroundColor = prevMatchBg;

            GUILayout.Space(4f);
            _listScroll = EditorGUILayout.BeginScrollView(_listScroll, EditorStyles.helpBox);
            string q = (_search ?? "").Trim();
            int shown = 0;
            foreach (var e in _entries)
            {
                if (_bodyFilter == 1 && e.recipe.bodyType != "Male") continue;
                if (_bodyFilter == 2 && e.recipe.bodyType != "Female") continue;
                if (q.Length > 0 &&
                    e.label.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (e.recipe.id ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (e.source ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                shown++;
                bool selected = e.recipe.id == _recipe.id && e.assetPath == _selectedSourcePath;
                var prevBg = GUI.backgroundColor;
                if (selected) GUI.backgroundColor = new Color(0.95f, 0.72f, 0.2f);
                string tag = e.recipe.bodyType == "Female" ? "F" : "M";
                string sub = string.IsNullOrEmpty(e.recipe.build) ? e.source : $"{e.recipe.build} · {e.source}";
                if (GUILayout.Button($"[{tag}] {e.label}   ({sub})", EditorStyles.miniButtonLeft, GUILayout.Height(24f)))
                    SelectEntry(e);
                GUI.backgroundColor = prevBg;
            }
            if (shown == 0) EditorGUILayout.LabelField("No matching presets.", EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.LabelField($"{shown} of {_entries.Count} presets", EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();
        }

        void DrawPreviewPane()
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            GUILayout.Space(6f);

            // Top viewport toolbar
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            foreach (var s in StudioCameraController.Shots)
            {
                if (GUILayout.Button(s.label, EditorStyles.toolbarButton))
                {
                    _yaw = s.yaw;
                    _pitch = s.pitch;
                    _zoom = s.zoom;
                }
            }
            GUILayout.FlexibleSpace();
            int exprIdx = Array.FindIndex(CreatorCatalog.Expressions, e => e.id == _expressionId);
            if (exprIdx < 0) exprIdx = 0;
            int nextExpr = EditorGUILayout.Popup(exprIdx, ExpressionLabels,
                EditorStyles.toolbarPopup, GUILayout.Width(90f));
            if (nextExpr != exprIdx)
            {
                _expressionId = CreatorCatalog.Expressions[nextExpr].id;
                ApplyPreviewExpression();
            }
            if (GUILayout.Button("Randomize", EditorStyles.toolbarButton, GUILayout.Width(76f)))
            {
                var meshStyles = _hairLib != null
                    ? new HashSet<string>(_hairLib.entries.Where(e => e.bodyType == _recipe.bodyType && e.HasModel).Select(e => e.style))
                    : new HashSet<string>();
                CreatorRandomizer.Fill(_recipe, meshStyles, new HashSet<string>(EyeColors()), new System.Random());
                RebuildPreview();
            }
            if (GUILayout.Button("Match Photo...", EditorStyles.toolbarButton, GUILayout.Width(92f)))
                OpenPhotoMatch();
            EditorGUILayout.EndHorizontal();

            // 3D viewport area
            var rect = GUILayoutUtility.GetRect(100f, 100f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (Event.current.type == EventType.MouseDrag && rect.Contains(Event.current.mousePosition))
            {
                _yaw += Event.current.delta.x * 0.45f;
                _pitch = Mathf.Clamp(_pitch + Event.current.delta.y * 0.3f, -15f, 38f);
                Event.current.Use();
                Repaint();
            }
            else if (Event.current.type == EventType.ScrollWheel && rect.Contains(Event.current.mousePosition))
            {
                _zoom = Mathf.Clamp01(_zoom + Event.current.delta.y * 0.04f);
                Event.current.Use();
                Repaint();
            }

            if (Event.current.type == EventType.Repaint && rect.width > 16f && rect.height > 16f)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    EditorGUI.DrawRect(rect, new Color(0.11f, 0.115f, 0.13f, 1f));
                    GUI.Label(rect, "3D turntable paused during Play Mode\n(saves GPU memory — use the Game view)", EditorStyles.centeredGreyMiniLabel);
                }
                else if (_preview == null || _previewGo == null)
                {
                    // Never Instantiate or run CommandBuffer GPU bakes inside EventType.Repaint: schedule for Update().
                    _previewDirty = true;
                    EditorGUI.DrawRect(rect, new Color(0.11f, 0.115f, 0.13f, 1f));
                    GUI.Label(rect, "Loading 3D preview...", EditorStyles.centeredGreyMiniLabel);
                }
                else
                {
                    var prevRt = RenderTexture.active;
                    Texture tex = null;
                    bool begun = false;
                    try
                    {
                        _preview.BeginPreview(rect, GUIStyle.none);
                        begun = true;
                        PositionPreviewCamera();
                        foreach (var smr in _previewGo.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                            smr.forceMatrixRecalculationPerRender = true;
                        _preview.camera.Render();
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[CharacterCreatorWindow] Preview render skipped: " + ex.Message);
                    }
                    finally
                    {
                        if (begun)
                        {
                            try { tex = _preview.EndPreview(); } catch { }
                        }
                        RenderTexture.active = prevRt;
                    }
                    if (tex != null) GUI.DrawTexture(rect, tex, ScaleMode.StretchToFill, false);
                }
            }

            EditorGUILayout.LabelField("Drag to orbit  |  Scroll to zoom  |  Use the full Creator Scene for fine-grained sliders & decals",
                EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.EndVertical();
        }

        void PositionPreviewCamera()
        {
            float scale = _previewGo.transform.lossyScale.y;
            Vector3 eyes = _previewGo.transform.TransformPoint(_headLocal + new Vector3(0f, 0.075f, 0f));
            Vector3 middle = _previewGo.transform.TransformPoint(new Vector3(_headLocal.x, (_headLocal.y + 0.14f) * 0.5f, _headLocal.z));
            float t = Mathf.Clamp01((_zoom - 0.05f) / 0.95f);
            t = t * t * (3f - 2f * t);
            Vector3 aim = Vector3.Lerp(eyes, middle, t);
            float dist = 1.0f * Mathf.Pow(6.2f / 1.0f, _zoom) * Mathf.Max(0.5f, scale);
            Vector3 dir = Quaternion.Euler(-_pitch, _yaw, 0f) * Vector3.forward;
            _preview.camera.transform.SetPositionAndRotation(aim + dir * dist, Quaternion.LookRotation(-dir, Vector3.up));
            if (_preview.lights.Length > 0)
                _preview.lights[0].transform.rotation = Quaternion.Euler(36f, 138f + _yaw * 0.5f, 0f);
        }

        void DrawInspectorPane()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(330f));
            GUILayout.Space(6f);
            _inspectorScroll = EditorGUILayout.BeginScrollView(_inspectorScroll);

            bool dirty = false;

            EditorGUILayout.LabelField("IDENTITY", EditorStyles.boldLabel);
            _recipe.displayName = EditorGUILayout.TextField("Display Name", _recipe.displayName);
            int bodyIdx = _recipe.bodyType == "Female" ? 1 : 0;
            int nextBody = EditorGUILayout.Popup("Body", bodyIdx, BodyLabels);
            if (nextBody != bodyIdx)
            {
                SwitchBody(nextBody == 1 ? "Female" : "Male");
                dirty = true;
            }
            int styleIdx = ArtStyles.IsAnime(_recipe.style) ? 1 : 0;
            int nextStyle = EditorGUILayout.Popup("Art Style", styleIdx, StyleLabels);
            if (nextStyle != styleIdx)
            {
                _recipe.style = nextStyle == 1 ? ArtStyles.Anime : ArtStyles.Realistic;
                dirty = true;
            }
            _recipe.age = EditorGUILayout.IntSlider("Age", Mathf.Clamp(_recipe.age, 18, 75), 18, 75);

            // Height + Body build
            float newHeight = EditorGUILayout.Slider("Height Scale", _recipe.heightScale <= 0f ? 1f : _recipe.heightScale,
                CharacterRecipeApplier.MinHeight, CharacterRecipeApplier.MaxHeight);
            if (!Mathf.Approximately(newHeight, _recipe.heightScale)) { _recipe.heightScale = newHeight; dirty = true; }

            var builds = CreatorCatalog.BodyTypes;
            string curBuild = CreatorCatalog.BodyTypeById(_recipe.build) != null
                ? _recipe.build : CreatorCatalog.ClassifyBuild(GetShape, _recipe.bodyType);
            int buildIdx = Math.Max(0, Array.FindIndex(builds, b => b.id == curBuild));
            int nextBuild = EditorGUILayout.Popup("Body Build", buildIdx, BuildLabels);
            if (nextBuild != buildIdx)
            {
                foreach (var kv in CreatorCatalog.BodyTypeValues(builds[nextBuild], _recipe.bodyType))
                    SetShape(kv.Key, kv.Value);
                _recipe.build = builds[nextBuild].id;
                dirty = true;
            }

            // Face Type (works for both Male & Female!)
            GUILayout.Space(8f);
            EditorGUILayout.LabelField("FACE TYPE", EditorStyles.boldLabel);
            var faceTypes = CreatorCatalog.FaceTypesFor(_recipe.bodyType);
            int ftCols = 2;
            for (int i = 0; i < faceTypes.Length; i += ftCols)
            {
                EditorGUILayout.BeginHorizontal();
                for (int c = 0; c < ftCols && i + c < faceTypes.Length; c++)
                {
                    var ft = faceTypes[i + c];
                    if (GUILayout.Button(ft.label, EditorStyles.miniButton))
                    {
                        foreach (var kv in CreatorCatalog.FaceTypeValues(ft, _recipe.bodyType))
                            SetShape(kv.Key, kv.Value);
                        if (_recipe.personalFace != null) _recipe.personalFace.strength = 0f;
                        dirty = true;
                    }
                }
                EditorGUILayout.EndHorizontal();
            }

            // Skin & Eyes
            RefreshOptionCaches();
            GUILayout.Space(8f);
            EditorGUILayout.LabelField("SKIN & EYES", EditorStyles.boldLabel);
            dirty |= Slider("Skin Tone", ref _recipe.skinTone, 0f, 1f);
            dirty |= Slider("Undertone", ref _recipe.undertone, -1f, 1f);
            dirty |= Slider("Oiliness", ref _recipe.oiliness, 0f, 1f);
            dirty |= Slider("Roughness", ref _recipe.roughness, -1f, 1f);
            dirty |= Slider("Lip Tone", ref _recipe.lipTint, -1f, 1f);

            if (_cachedEyeIds.Count > 0)
            {
                int eyeIdx = Math.Max(0, _cachedEyeIds.IndexOf(_recipe.eyeColor));
                int nextEye = EditorGUILayout.Popup("Eye Color", eyeIdx, _cachedEyeLabels);
                if (nextEye != eyeIdx) { _recipe.eyeColor = _cachedEyeIds[nextEye]; dirty = true; }
            }

            // Hair & Facial Hair
            GUILayout.Space(8f);
            EditorGUILayout.LabelField("HAIR", EditorStyles.boldLabel);
            int hairIdx = Math.Max(0, _cachedHairStyles.FindIndex(s => s.id == _recipe.hair.style));
            int nextHair = EditorGUILayout.Popup("Hairstyle", hairIdx, _cachedHairLabels);
            if (nextHair != hairIdx && nextHair >= 0 && nextHair < _cachedHairStyles.Count)
            {
                _recipe.hair.style = _cachedHairStyles[nextHair].id;
                CreatorCatalog.ApplyPaintedDefaults(_recipe.hair, _recipe.hair.style);
                dirty = true;
            }
            if (_recipe.hair.style != "bald")
            {
                dirty |= Slider("Hairline", ref _recipe.hair.hairline, -1f, 1f);
                string curHlShape = HairStyles.NormalizeHairlineShape(_recipe.hair.hairlineShape);
                int hlIdx = Math.Max(0, Array.FindIndex(HairStyles.HairlineShapes, s => s.id == curHlShape));
                var hlLabels = HairStyles.HairlineShapes.Select(s => s.label).ToArray();
                int nextHl = EditorGUILayout.Popup("Hairline Shape", hlIdx, hlLabels);
                if (nextHl != hlIdx && nextHl >= 0)
                {
                    _recipe.hair.hairlineShape = HairStyles.HairlineShapes[nextHl].id;
                    dirty = true;
                }
                string curEdges = HairStrandSystem.EdgesToId(HairStrandSystem.ParseEdges(_recipe.hair.edges));
                int edgeIdx = Math.Max(0, Array.FindIndex(HairStrandSystem.EdgesChoices, e => e.id == curEdges));
                var edgeLabels = HairStrandSystem.EdgesChoices.Select(e => e.label).ToArray();
                int nextEdge = EditorGUILayout.Popup("Baby Hairs / Edges", edgeIdx, edgeLabels);
                if (nextEdge != edgeIdx && nextEdge >= 0)
                {
                    _recipe.hair.edges = HairStrandSystem.EdgesChoices[nextEdge].id == HairStrandSystem.EdgesAuto ? "" : HairStrandSystem.EdgesChoices[nextEdge].id;
                    dirty = true;
                }
            }
            var hCol = CreatorCatalog.FromHex(_recipe.hair.color, Color.black);
            var nextHCol = EditorGUILayout.ColorField("Hair Color", hCol);
            if (nextHCol != hCol) { _recipe.hair.color = CreatorCatalog.ToHex(nextHCol); dirty = true; }

            if (_recipe.bodyType != "Female")
            {
                GUILayout.Space(6f);
                EditorGUILayout.LabelField("FACIAL HAIR", EditorStyles.boldLabel);
                string curBeard = BeardStyles.Resolve(_recipe.beard);
                // the photo beard (Photo Match) is no BeardStyles entry: say so instead of showing "None"
                bool photoBeard = curBeard == PhotoBeard.Style;
                if (photoBeard) EditorGUILayout.LabelField("Beard Style", "Photo beard (from the photo)");
                int bIdx = photoBeard ? -1 : Math.Max(0, Array.FindIndex(BeardStyles.All, b => b.id == curBeard));
                int nextB = EditorGUILayout.Popup(photoBeard ? "Replace With" : "Beard Style", bIdx, BeardLabels);
                if (nextB != bIdx && nextB >= 0)
                {
                    BeardStyles.ApplyTo(_recipe.beard, BeardStyles.All[nextB].id);
                    dirty = true;
                }
                dirty |= Slider("Beard Density", ref _recipe.beard.density, 0f, 1f);
                float shadow = _recipe.beard.ResolveShadow(_recipe.bodyType);
                float nextShadow = EditorGUILayout.Slider("5 O'Clock Shadow", shadow, 0f, 1f);
                if (!Mathf.Approximately(nextShadow, shadow)) { _recipe.beard.shadow = nextShadow; dirty = true; }
                var bCol = CreatorCatalog.FromHex(_recipe.beard.color, Color.black);
                var nextBCol = EditorGUILayout.ColorField("Beard Color", bCol);
                if (nextBCol != bCol) { _recipe.beard.color = CreatorCatalog.ToHex(nextBCol); dirty = true; }
            }

            if (dirty) RebuildPreview();

            // Validation summary (cached on rebuild / edit so OnGUI does not allocate every frame)
            GUILayout.Space(10f);
            if (_cachedProblems.Count == 0)
                EditorGUILayout.HelpBox("Recipe valid (all shapes, styles and ranges pass validation).", MessageType.Info);
            else
                EditorGUILayout.HelpBox("Validation issues:\n- " + string.Join("\n- ", _cachedProblems.Take(5)), MessageType.Warning);

            if (!string.IsNullOrEmpty(_statusMessage))
                EditorGUILayout.HelpBox(_statusMessage, _statusType);

            EditorGUILayout.EndScrollView();

            // Bottom action buttons
            GUILayout.Space(6f);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Save Recipe JSON", GUILayout.Height(28f))) SaveCurrentRecipe();
            var oldBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.95f, 0.72f, 0.2f);
            if (GUILayout.Button("Bake Game-Ready Prefab", GUILayout.Height(28f))) BakeCurrentRecipe();
            GUI.backgroundColor = oldBg;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Spawn Live in Scene", GUILayout.Height(24f))) SpawnInScene();
            if (GUILayout.Button("Open Creator Scene", GUILayout.Height(24f))) OpenCreatorScene();
            EditorGUILayout.EndHorizontal();

            if (_selectedSingleFile && !string.IsNullOrEmpty(_selectedSourcePath))
            {
                if (GUILayout.Button("Delete Saved Recipe File", GUILayout.Height(20f)) &&
                    EditorUtility.DisplayDialog("Delete Recipe", $"Delete {_selectedSourcePath}?", "Delete", "Cancel"))
                {
                    AssetDatabase.DeleteAsset(_selectedSourcePath);
                    AssetDatabase.Refresh();
                    RefreshEntries();
                    if (_entries.Count > 0) SelectEntry(_entries[0]);
                    else StartNew("Male");
                }
            }
            GUILayout.Space(6f);
            EditorGUILayout.EndVertical();
        }

        // ------------------------------------------------------------------ actions & helpers

        void SaveCurrentRecipe()
        {
            if (string.IsNullOrWhiteSpace(_recipe.displayName)) _recipe.displayName = "New Character";
            _recipe.id = CreatorCatalog.Slug(_recipe.displayName);
            PruneAndClamp(_recipe);
            bool likeness = (_recipe.personalFace != null && _recipe.personalFace.Has) ||
                            (_recipe.photoSkin != null && _recipe.photoSkin.Has) ||
                            (_recipe.photoBeard != null && _recipe.photoBeard.Has);
            string sub = likeness ? "/" + CharacterCreatorController.PhotoPresetsFolder : "";
            string folder = CharacterCreatorController.PresetsAssetFolder + sub;
            string fullDir = Path.GetFullPath(folder);
            Directory.CreateDirectory(fullDir);
            string assetPath = $"{folder}/{_recipe.id}.json";
            File.WriteAllText(Path.GetFullPath(assetPath), _recipe.ToJson(true));
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            _selectedSourcePath = assetPath;
            _selectedSingleFile = true;
            RefreshEntries();
            _statusMessage = "Saved recipe to " + assetPath;
            _statusType = MessageType.Info;
        }

        void BakeCurrentRecipe()
        {
            try
            {
                PruneAndClamp(_recipe);
                var res = CharacterBaker.Bake(_recipe);
                if (res?.prefab != null)
                {
                    EditorGUIUtility.PingObject(res.prefab);
                    Selection.activeObject = res.prefab;
                    _statusMessage = $"Baked {res.prefabPath} ({res.rendererCount} parts, {res.staticShapesFrozen} static shapes frozen, {res.animationShapesKept} anim shapes kept).";
                    _statusType = MessageType.Info;
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                _statusMessage = "Bake failed: " + e.Message;
                _statusType = MessageType.Error;
            }
        }

        void SpawnInScene()
        {
            var prefab = _recipe.bodyType == "Female" ? _femalePrefab : _malePrefab;
            if (prefab == null) { _statusMessage = "Base character prefab missing."; _statusType = MessageType.Error; return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = string.IsNullOrWhiteSpace(_recipe.displayName) ? _recipe.id : _recipe.displayName;
            CharacterRecipeApplier.Apply(go, _recipe, _hairLib);
            CreatorPose.Relax(go);
            Undo.RegisterCreatedObjectUndo(go, "Spawn Character");
            Selection.activeGameObject = go;
            _statusMessage = $"Spawned live '{go.name}' in active scene.";
            _statusType = MessageType.Info;
        }

        void OpenCreatorScene()
        {
            if (EditorApplication.isPlaying)
            {
                _statusMessage = "Exit Play Mode before opening CharacterCreator.unity.";
                _statusType = MessageType.Warning;
                return;
            }
            if (!File.Exists(CharacterCreatorSceneBuilder.ScenePath)) CharacterCreatorSceneBuilder.Build();
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(CharacterCreatorSceneBuilder.ScenePath, OpenSceneMode.Single);
            var ctrl = FindAnyObjectByType<CharacterCreatorController>();
            if (ctrl != null && !string.IsNullOrEmpty(_recipe.id)) ctrl.startPreset = _recipe.id;
            _statusMessage = "Opened CharacterCreator.unity. Press Play to customize with all sliders.";
            _statusType = MessageType.Info;
        }

        void OpenPhotoMatch()
        {
            PhotoMatchWindow.Open(_recipe?.bodyType ?? "Male", (recipeId, assetPath) =>
            {
                if (this == null) return; // window may have been closed while Photo Match was running
                RefreshEntries();
                var hit = _entries.Find(e => string.Equals(e.recipe.id, recipeId, StringComparison.OrdinalIgnoreCase) ||
                                             string.Equals(e.assetPath, assetPath, StringComparison.OrdinalIgnoreCase));
                if (hit != null)
                {
                    SelectEntry(hit);
                    _statusMessage = $"Matched '{hit.label}' from photo and loaded onto turntable.";
                    _statusType = MessageType.Info;
                }
            });
        }

        void SwitchBody(string body)
        {
            _recipe.bodyType = body;
            // like the creator (CharacterCreatorController.SetBody): no hand-set 5 o'clock shadow left on a woman
            if (body == "Female") { BeardStyles.ApplyTo(_recipe.beard, BeardStyles.None); _recipe.beard.shadow = -1f; }
            // pieces cut for the other body only (the women's crop tank on a man): this window has no clothing tab to take them off,
            // and PresetImport.Check flags them
            if (_clothLib != null && _recipe.outfit != null)
                _recipe.outfit.RemoveAll(o => o == null || (_clothLib.Find(o.id) is { } item && !item.Fits(body)));
            if (CreatorCatalog.Painted(_recipe.hair.style) == null && (_hairLib == null || _hairLib.FindEntry(_recipe.hair.style, body) == null))
            {
                _recipe.hair.style = body == "Female" ? "buzz" : "taper_fade";
                CreatorCatalog.ApplyPaintedDefaults(_recipe.hair, _recipe.hair.style);
            }
            PruneAndClamp(_recipe);
        }

        void PruneAndClamp(CharacterRecipe r)
        {
            var prefab = r.bodyType == "Female" ? _femalePrefab : _malePrefab;
            var body = prefab != null ? BodyBind.BodyRenderer(prefab) : null;
            if (body != null && body.sharedMesh != null)
            {
                var have = new HashSet<string>(Enumerable.Range(0, body.sharedMesh.blendShapeCount)
                    .Select(i => CharacterBlendshapes.CleanName(body.sharedMesh.GetBlendShapeName(i))));
                r.shapes.RemoveAll(s => string.IsNullOrEmpty(s.name) || !have.Contains(s.name));
            }
            var bodyVals = r.shapes.Where(s => s.name.StartsWith("Body", StringComparison.Ordinal))
                .GroupBy(s => s.name).ToDictionary(g => g.Key, g => g.Last().value);
            CreatorCatalog.ClampBody(bodyVals, r.bodyType);
            foreach (var s in r.shapes)
                if (bodyVals.TryGetValue(s.name, out var clamped)) s.value = clamped;
            r.shapes.RemoveAll(s => s.value <= 0.0005f);
            r.build = CreatorCatalog.ClassifyBuild(n => bodyVals.TryGetValue(n, out var v) ? v : 0f, r.bodyType);
        }

        float GetShape(string shape) => _recipe?.shapes.FirstOrDefault(s => s.name == shape)?.value ?? 0f;

        void SetShape(string shape, float value)
        {
            value = Mathf.Clamp01(value);
            int i = _recipe.shapes.FindIndex(s => s.name == shape);
            if (value <= 0.0005f) { if (i >= 0) _recipe.shapes.RemoveAt(i); }
            else if (i >= 0) _recipe.shapes[i].value = value;
            else _recipe.shapes.Add(new ShapeValue { name = shape, value = value });
        }

        static bool Slider(string label, ref float value, float min, float max)
        {
            float next = EditorGUILayout.Slider(label, value, min, max);
            if (Mathf.Approximately(next, value)) return false;
            value = next;
            return true;
        }

        List<string> EyeColors()
        {
            var prefab = _recipe?.bodyType == "Female" ? _femalePrefab : _malePrefab;
            var look = prefab != null ? prefab.GetComponent<CharacterAppearance>() : null;
            if (look == null || look.eyeTextures == null) return CreatorCatalog.EyeOrder.ToList();
            return look.eyeTextures.Where(t => t != null)
                .Select(t => t.name.StartsWith("EyeColor_") ? t.name.Substring("EyeColor_".Length) : t.name)
                .Distinct()
                .OrderBy(n => { int i = Array.IndexOf(CreatorCatalog.EyeOrder, n); return i < 0 ? 100 : i; })
                .ToList();
        }

        List<(string id, string label)> AvailableHairStyles()
        {
            var list = CreatorCatalog.PaintedStyles.Select(p => (p.id, p.label + " (Painted)")).ToList();
            if (_hairLib != null)
            {
                var entries = _hairLib.entries.Where(x => x.bodyType == _recipe.bodyType && x.HasModel).ToList();
                foreach (var e in entries.Where(x => !HairStyles.IsAnimeStyle(x.style)))
                {
                    string lbl = string.IsNullOrEmpty(e.label) ? CreatorCatalog.Humanize(e.style) : e.label;
                    if (HairStyles.TryGetShortCut(e.style, out var cut)) lbl = cut.label;
                    list.Add((e.style, lbl));
                }
                foreach (var e in entries.Where(x => HairStyles.IsAnimeStyle(x.style)))
                {
                    string lbl = string.IsNullOrEmpty(e.label) ? CreatorCatalog.Humanize(e.style) : e.label;
                    if (HairStyles.TryGetAnimeStyle(e.style, out var a) && (string.IsNullOrEmpty(e.label) || e.label == e.style)) lbl = a.label;
                    list.Add((e.style, lbl + " (Anime)"));
                }
            }
            return list;
        }
    }
}
