using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.Characters;
using SlopCreator.LipSync;
using UnityEngine;

namespace SlopCreator.CharacterCreator
{
    /// <summary>
    /// The creator's model: one character on the stage and the <see cref="CharacterRecipe"/> being edited.
    /// Every change goes into the recipe first and then onto the character through the same code that loads
    /// recipes everywhere else (CharacterRecipeApplier, CharacterBlendshapes.Set, CharacterAppearance,
    /// CharacterParts + HairLibrary), so what you see here is what a saved recipe rebuilds in the game.
    /// Small edits (a slider) touch only what they change; body, preset, reset and randomize re-apply the recipe.
    /// The scene is made by Slop Creator/Build Character Creator Scene, which fills in the references.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [DisallowMultipleComponent]
    [AddComponentMenu("Slop Creator/Character Creator")]
    public class CharacterCreatorController : MonoBehaviour
    {
        public const string PresetsAssetFolder = "Assets/CharacterCreator/Presets";
        /// <summary>Inside the presets folder, ignored by git: characters made from photos.</summary>
        public const string PhotoPresetsFolder = "PhotoMatch";

        [Header("Characters (filled in by the scene builder)")]
        public GameObject malePrefab;
        public GameObject femalePrefab;
        public HairLibrary hairLibrary;
        public Transform characterSpot;
        public StudioCameraController studioCamera;
        [Tooltip("Standing height (meters) of each body at height scale 1: height_m from Characters/<Body>/<Body>_manifest.json.")]
        public float maleHeight = 1.79f, femaleHeight = 1.79f;

        [Header("Presets")]
        [Tooltip("Recipe files (one recipe, or {\"presets\":[...]}). In the editor the Presets folder is also rescanned on Play.")]
        public List<TextAsset> presetFiles = new List<TextAsset>();
        [Tooltip("Preset id or name shown first.")]
        public string startPreset = "dre";

        [Header("Lip sync test")]
        public List<LipSyncClip> lipSyncClips = new List<LipSyncClip>();

        [Header("Motion preview")]
        [Tooltip("Moves the creator can play on the character in place (Assets/CharacterCreator/Motion; filled in by the scene builder, " +
                 "and in the editor read from that folder when empty). That folder stays out of the package: a game project's scene has none.")]
        public List<CreatorMotionClip> motionClips = new List<CreatorMotionClip>();

        public sealed class PresetInfo
        {
            public string label, source;
            public CharacterRecipe recipe;
        }

        public CharacterRecipe Recipe { get; private set; }
        public GameObject Character { get; private set; }
        public CharacterBlendshapes Shapes { get; private set; }
        public CharacterAppearance Look { get; private set; }
        public IReadOnlyList<PresetInfo> Presets => _presets;
        /// <summary>Index into Presets of the loaded preset, -1 for a new character.</summary>
        public int PresetIndex { get; private set; } = -1;
        /// <summary>Height of the current body at height scale 1 (meters), from the export manifest.</summary>
        public float BaseHeight => Recipe != null && Recipe.bodyType == "Female" ? femaleHeight : maleHeight;
        /// <summary>Why there is no character (characters not imported yet), else null.</summary>
        public string Problem { get; private set; }

        /// <summary>Request parameters for Editor Photo Match (wired by EditorPhotoMatch on domain load).</summary>
        public sealed class PhotoMatchRequest
        {
            public string photoPath;
            public string morePhotoPath;
            public string bodyType = "Male";
            public string displayName = "";
            public string ancestry = "auto"; // auto | black | south_asian | east_asian
            public float? skinToneOverride;
            public bool personalFace = true; // true = Full Headshot (shape + skin + beard); false = Fast sliders only
            public string style = "";        // art style written into the recipe (ArtStyles); empty = drawn in the creator's style
        }

        /// <summary>Live handle for a running Photo Match job.</summary>
        public sealed class PhotoMatchJob
        {
            public string status = "Starting Photo Match...";
            public bool isDone;
            public string error;
            public string presetAssetPath;
            public string recipeId;
            public string reportPath;
            public string overlayPath;
            public Action cancel;
        }

        /// <summary>Optional editor-supplied bake handler (wired by CharacterBaker on domain load) so the creator UI can offer
        /// one-click Prefab baking in the Editor without Runtime referencing UnityEditor.</summary>
        public static Func<CharacterRecipe, string> BakeHandler;

        /// <summary>Set by a game that opens the creator from its own menu: what BACK TO GAME does (no button without it).</summary>
        public static Action ExitHandler;

        /// <summary>The player character (<see cref="SlopCharacters.PlayerCharacter(int)"/> slot) to start with, -1 = the start preset.</summary>
        public static int StartSlot = -1;

        /// <summary>Optional editor-supplied Photo Match runner (wired by EditorPhotoMatch on domain load).</summary>
        public static Func<PhotoMatchRequest, PhotoMatchJob> PhotoMatchStarter;

        /// <summary>Optional editor-supplied image file picker (title -> selected path or empty).</summary>
        public static Func<string, string> PhotoFilePicker;

        public static bool HasPhotoMatch => PhotoMatchStarter != null && PhotoFilePicker != null;

        /// <summary>A new character instance, body, preset, reset or randomize: everything may have changed.</summary>
        public event Action Rebuilt;
        /// <summary>The preset list changed (after a save).</summary>
        public event Action PresetsChanged;
        public event Action<bool> LipSyncStateChanged;
        /// <summary>Undo or redo availability changed.</summary>
        public event Action HistoryChanged;
        /// <summary>Non-destructive studio expression preview changed.</summary>
        public event Action ExpressionChanged;
        /// <summary>The move playing on the character, or its speed, changed.</summary>
        public event Action MotionChanged;

        const int MaxUndo = 48;
        const float CoalesceSeconds = 0.85f;

        readonly List<PresetInfo> _presets = new List<PresetInfo>();
        readonly List<(string json, int presetIndex)> _undo = new List<(string, int)>();
        readonly List<(string json, int presetIndex)> _redo = new List<(string, int)>();
        string _lastCoalesceKey;
        float _lastCoalesceTime = -999f;
        HairLibrary.Entry _hairEntry;
        string _characterBody;
        LipSyncPlayer _lipSync;
        string _expressionId = "neutral";
        readonly CreatorMotion _motion = new CreatorMotion();
        string _motionId = "";
        float _motionSpeed = 1f;

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;
        public string ExpressionId => _expressionId;

        // ------------------------------------------------------------------ lifecycle

        void Start()
        {
#if UNITY_EDITOR
            // a Single scene load can unload a library we were holding: get it again by path
            if (hairLibrary == null)
                hairLibrary = UnityEditor.AssetDatabase.LoadAssetAtPath<HairLibrary>("Assets/CharacterCreator/Characters/HairLibrary.asset");
#endif
            RefreshPresetList();
            RefreshLipSyncClips();
            RefreshMotionClips();
            if (AutosaveOn)
            {
                PendingRestore = ReadAutosave(); // before anything is written over it
                // and a copy on disk: once this session edits, its own autosave replaces the file (the RESTORE offer may be gone by then)
                if (PendingRestore != null)
                    try { File.Copy(AutosaveFile, PreviousAutosaveFile, true); }
                    catch (Exception e) { Debug.LogWarning("[Creator] autosave backup: " + e.Message); }
            }
            int start = FindPreset(startPreset);
            if (start >= 0) LoadPreset(start);
            else NewCharacter("Male");
            var mine = SlopCharacters.PlayerCharacter(StartSlot);
            if (mine != null)
            {
                PresetIndex = -1;
                Recipe = Clone(mine);
                Rebuild();
                MarkClean();
            }
            ClearHistory();
            _autosavedVersion = _editVersion; // the start preset is not an edit to autosave
        }

        void OnDestroy()
        {
            _motion.Dispose();
            if (_lipSync != null) _lipSync.Finished -= OnLipSyncFinished;
            // closing (or leaving the scene) within a moment of the last edit: Update's 1.5 s wait never came
            if (AutosaveOn && Recipe != null && _autosavedVersion != _editVersion) WriteAutosave();
        }

        // ------------------------------------------------------------------ presets

        public int FindPreset(string idOrName)
        {
            if (string.IsNullOrEmpty(idOrName)) return _presets.Count > 0 ? 0 : -1;
            string key = CreatorCatalog.Slug(idOrName);
            for (int i = 0; i < _presets.Count; i++)
            {
                var r = _presets[i].recipe;
                if (CreatorCatalog.Slug(r.id) == key || CreatorCatalog.Slug(r.displayName) == key) return i;
            }
            return _presets.Count > 0 ? 0 : -1;
        }

        /// <summary>Read every preset file again: the serialized list, plus (editor) the Presets folder and
        /// (builds) recipes saved under persistentDataPath/Presets.</summary>
        public void RefreshPresetList()
        {
            // a save adds a file and shifts the list: undo steps and the loaded preset keep pointing at the same preset, not the same slot
            var before = _presets.Select(p => (p.source, p.recipe.id)).ToList();
            _presets.Clear();
            var texts = new List<(string source, string text)>();
            var seen = new HashSet<string>();
            foreach (var ta in presetFiles)
                if (ta != null && seen.Add(ta.name)) texts.Add((ta.name, ta.text));
#if UNITY_EDITOR
            if (UnityEditor.AssetDatabase.IsValidFolder(PresetsAssetFolder))
                foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:TextAsset", new[] { PresetsAssetFolder }))
                {
                    var ta = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                    if (ta != null && seen.Add(ta.name)) texts.Add((ta.name, ta.text));
                }
#else
            // the player's own saves: one named like a shipped preset file is the player's edit of it and takes its place (2026-12-07:
            // it used to be skipped, so a save under such a name never showed up)
            var dir = Path.Combine(Application.persistentDataPath, "Presets");
            if (Directory.Exists(dir))
                foreach (var f in Directory.GetFiles(dir, "*.json"))
                {
                    string stem = Path.GetFileNameWithoutExtension(f);
                    string text = File.ReadAllText(f);
                    if (seen.Add(stem)) texts.Add((stem, text));
                    else
                    {
                        int at = texts.FindIndex(t => t.source == stem);
                        if (at >= 0) texts[at] = (stem, text);
                    }
                }
#endif
            foreach (var (source, raw) in texts)
                foreach (var r in ParseRecipes(raw))
                    _presets.Add(new PresetInfo { source = source, recipe = r });
            // unique labels for the dropdown: people with the same name are told apart by what they do, then by their file
            var used = new HashSet<string>();
            foreach (var p in _presets)
            {
                var name = string.IsNullOrEmpty(p.recipe.displayName) ? p.recipe.id : p.recipe.displayName;
                bool twin = _presets.Count(o => o.recipe.displayName == p.recipe.displayName) > 1;
                p.label = twin && !string.IsNullOrEmpty(p.recipe.archetype) ? $"{name} ({p.recipe.archetype.Replace('/', ',')})" : name.Replace('/', ',');
                if (!used.Add(p.label)) used.Add(p.label = $"{p.label} [{p.source} {p.recipe.id}]");
            }
            int Remap(int i) => i >= 0 && i < before.Count
                ? _presets.FindIndex(p => p.source == before[i].source && p.recipe.id == before[i].id)
                : -1;
            for (int k = 0; k < _undo.Count; k++) _undo[k] = (_undo[k].json, Remap(_undo[k].presetIndex));
            for (int k = 0; k < _redo.Count; k++) _redo[k] = (_redo[k].json, Remap(_redo[k].presetIndex));
            PresetIndex = Remap(PresetIndex);
        }

        /// <summary>One recipe or a {"presets":[...]} list (same rule as CharacterPipeline.LoadPresets).</summary>
        public static List<CharacterRecipe> ParseRecipes(string raw)
        {
            var list = new List<CharacterRecipe>();
            if (string.IsNullOrEmpty(raw)) return list;
            var text = raw.TrimStart('﻿', ' ', '\n', '\r', '\t');
            try
            {
                if (text.Contains("\"presets\""))
                {
                    var many = JsonUtility.FromJson<CharacterRecipeList>(text);
                    if (many?.presets != null) list.AddRange(many.presets.Where(r => r != null));
                }
                else if (text.StartsWith("{"))
                {
                    var one = CharacterRecipe.FromJson(text);
                    if (one != null) list.Add(one);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Creator] skipped a preset file that is not a recipe: " + e.Message);
            }
            foreach (var r in list) Sanitize(r);
            return list;
        }

        static void Sanitize(CharacterRecipe r)
        {
            // "female" written by hand is a woman too (the code everywhere compares with "Female")
            r.bodyType = string.Equals(r.bodyType?.Trim(), "Female", System.StringComparison.OrdinalIgnoreCase) ? "Female" : "Male";
            r.hair ??= new HairSettings();
            r.beard ??= new BeardSettings();
            r.shapes ??= new List<ShapeValue>();
            r.personalFace ??= new PersonalFaceSetting();
            r.photoSkin ??= new PhotoSkinSetting();
            r.photoBeard ??= new PhotoBeardSetting();
            r.decals ??= new List<DecalSetting>();
            r.outfit ??= new List<OutfitSetting>();
            r.outfitIdeas ??= new List<string>();
            r.accessories ??= new List<string>();
            r.build ??= "";
            if (r.heightScale <= 0f) r.heightScale = 1f;
            LiteEdition.Fit(r); // a lite project: what it left out -> what it has
        }

        public static CharacterRecipe Clone(CharacterRecipe r)
        {
            var copy = CharacterRecipe.FromJson(r.ToJson(false));
            Sanitize(copy);
            return copy;
        }

        public void LoadPreset(int index)
        {
            if (index < 0 || index >= _presets.Count) return;
            RecordUndo();
            PresetIndex = index;
            Recipe = Clone(_presets[index].recipe);
            Rebuild();
            MarkClean();
        }

        /// <summary>Rescan presets (including Presets/PhotoMatch) and load the matching preset by id or JSON file path.</summary>
        public bool LoadInstalledPreset(string id, string jsonAssetPath = null)
        {
            RefreshPresetList();
            string key = CreatorCatalog.Slug(id);
            string resolvedPath = jsonAssetPath;
            if (!string.IsNullOrEmpty(resolvedPath) && !File.Exists(resolvedPath) &&
                resolvedPath.Replace('\\', '/').StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                resolvedPath = Path.Combine(Application.dataPath, resolvedPath.Substring("Assets/".Length));
            }
            bool hasFile = !string.IsNullOrEmpty(resolvedPath) && File.Exists(resolvedPath);
            // with a file given, the preset must be THAT file's recipe (2026-12-07: a Photo Match result with the id of a shipped preset
            // loaded the shipped one); without one, the id decides
            var parsed = hasFile ? ParseRecipes(File.ReadAllText(resolvedPath)) : null;
            string fileJson = parsed != null && parsed.Count > 0 ? parsed[0].ToJson(false) : null;
            int idx = _presets.FindIndex(p => (string.Equals(p.recipe.id, id, StringComparison.OrdinalIgnoreCase) ||
                                               CreatorCatalog.Slug(p.recipe.id) == key) &&
                                              (fileJson == null || p.recipe.ToJson(false) == fileJson));
            if (idx >= 0)
            {
                LoadPreset(idx);
                PresetsChanged?.Invoke();
                return true;
            }
            if (hasFile)
            {
                if (parsed.Count > 0)
                {
                    RecordUndo();
                    PresetIndex = -1;
                    Recipe = Clone(parsed[0]);
                    Rebuild();
                    MarkClean();
                    PresetsChanged?.Invoke();
                    return true;
                }
            }
            PresetsChanged?.Invoke();
            return false;
        }

        public void NewCharacter(string body)
        {
            RecordUndo();
            PresetIndex = -1;
            Recipe = DefaultRecipe(body);
            Rebuild();
            MarkClean();
        }

        // ------------------------------------------------------------------ undo / redo

        public void ClearHistory()
        {
            _undo.Clear();
            _redo.Clear();
            _lastCoalesceKey = null;
            _lastCoalesceTime = -999f;
            HistoryChanged?.Invoke();
        }

        /// <summary>Snapshot the current recipe before a mutation. Passing a non-null <paramref name="coalesceKey"/>
        /// groups continuous edits on the same control (e.g. dragging a slider) into a single undo step.</summary>
        public void RecordUndo(string coalesceKey = null)
        {
            if (Recipe == null) return;
            _editVersion++; // every edit, coalesced or not, may change HasUnsavedChanges
            float now = Time.realtimeSinceStartup;
            if (!string.IsNullOrEmpty(coalesceKey) && coalesceKey == _lastCoalesceKey && now - _lastCoalesceTime <= CoalesceSeconds)
            {
                _lastCoalesceTime = now;
                return;
            }
            _undo.Add((Recipe.ToJson(false), PresetIndex));
            if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
            _redo.Clear();
            _lastCoalesceKey = coalesceKey;
            _lastCoalesceTime = now;
            HistoryChanged?.Invoke();
        }

        public bool Undo()
        {
            if (_undo.Count == 0 || Recipe == null) return false;
            _redo.Add((Recipe.ToJson(false), PresetIndex));
            var (json, presetIndex) = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            _lastCoalesceKey = null;
            Recipe = CharacterRecipe.FromJson(json);
            Sanitize(Recipe);
            PresetIndex = presetIndex < _presets.Count ? presetIndex : -1;
            Rebuild();
            HistoryChanged?.Invoke();
            return true;
        }

        public bool Redo()
        {
            if (_redo.Count == 0 || Recipe == null) return false;
            _undo.Add((Recipe.ToJson(false), PresetIndex));
            var (json, presetIndex) = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            _lastCoalesceKey = null;
            Recipe = CharacterRecipe.FromJson(json);
            Sanitize(Recipe);
            PresetIndex = presetIndex < _presets.Count ? presetIndex : -1;
            Rebuild();
            HistoryChanged?.Invoke();
            return true;
        }

        public static CharacterRecipe DefaultRecipe(string body)
        {
            bool female = body == "Female";
            var r = new CharacterRecipe
            {
                id = "new_character", displayName = "New Character", bodyType = female ? "Female" : "Male", age = 24,
                skinTone = 0.72f, undertone = 0.3f, redness = 0.18f, lipTint = 0.1f, oiliness = 0.5f, eyeColor = "DarkBrown",
                hair = new HairSettings { style = female ? "twa" : "taper_fade", color = "#141110" },
                beard = new BeardSettings { style = BeardStyles.None, color = "#141110" },
            };
            CreatorCatalog.ApplyPaintedDefaults(r.hair, r.hair.style);
            if (!female) r.hair.waves = 0.45f;
            void S(string n, float v) => r.shapes.Add(new ShapeValue { name = n, value = v });
            if (female)
            {
                foreach (var kv in CreatorCatalog.FaceTypeValues(CreatorCatalog.FemaleFaceTypes[0], "Female"))
                    if (kv.Value > 0f) S(kv.Key, kv.Value);
                S("eyeBlinkLeft", FemaleLook.Blink);
                S("eyeBlinkRight", FemaleLook.Blink);
                S("eyeSquintLeft", FemaleLook.Squint);
                S("eyeSquintRight", FemaleLook.Squint);
            }
            else
            {
                // male realism pass (2026-11-24): the "classic" face type (smaller refined nose, defined jaw and cheekbones),
                // light lids and brows. Brows pushed down 0.6 with squint 0.34 + blink 0.19 sat the brow bar on half-closed
                // eyes (an angry cartoon); nose width 0.3 on top of Black features made the nose far too big.
                foreach (var kv in CreatorCatalog.FaceTypeValues(CreatorCatalog.MaleFaceTypes[0], "Male"))
                    if (kv.Value > 0f) S(kv.Key, kv.Value);
                S("eyeBlinkLeft", MaleLook.Blink);
                S("eyeBlinkRight", MaleLook.Blink);
                S("eyeSquintLeft", MaleLook.Squint);
                S("eyeSquintRight", MaleLook.Squint);
            }
            // the "average" body build (CreatorCatalog.BodyTypes)
            var average = CreatorCatalog.BodyTypeById("average");
            foreach (var kv in CreatorCatalog.BodyTypeValues(average, r.bodyType))
                if (kv.Value > 0f) S(kv.Key, kv.Value);
            r.build = average.id;
            return r;
        }

        // ------------------------------------------------------------------ whole-character changes

        /// <summary>Put the recipe on the stage: a new instance when the body type changes, else re-apply in place.</summary>
        public void Rebuild()
        {
            _editVersion++;
            LiteEdition.Fit(Recipe); // also what the randomizer drew
            StopLipSync(true);
            var prefab = Recipe.bodyType == "Female" ? femalePrefab : malePrefab;
            if (prefab == null)
            {
                Problem = $"No {Recipe.bodyType} character imported yet: run tools\\build_characters.ps1, then rebuild this scene.";
                Debug.LogWarning("[Creator] " + Problem);
                Rebuilt?.Invoke();
                return;
            }
            Problem = null;
            if (Character == null || _characterBody != Recipe.bodyType)
            {
                _motion.Release();   // its graph plays on the old character's Animator
                if (Character != null)
                {
                    // Immediately trigger OnDisable() so 2048x2048 CharacterDecals RenderTextures release before allocating the new body.
                    Character.SetActive(false);
                    Destroy(Character);
                }
                var spot = characterSpot != null ? characterSpot : transform;
                Character = Instantiate(prefab, spot.position, spot.rotation);
                Character.name = prefab.name;
                _characterBody = Recipe.bodyType;
                _lipSync = null;
                // TryGetComponent: in the editor's Play mode a missing component is a "fake null" that ?? lets through
                Shapes = Character.TryGetComponent<CharacterBlendshapes>(out var shapes) ? shapes : Character.AddComponent<CharacterBlendshapes>();
                Look = Character.GetComponent<CharacterAppearance>();
                var anim = Character.GetComponent<Animator>();
                if (anim != null) anim.applyRootMotion = false;
                CreatorPose.Relax(Character);
            }
            // the art style: a recipe without one is drawn in the creator's style, one that names a style switches the creator to it
            if (string.IsNullOrEmpty(Recipe.style)) Recipe.style = Style;
            else Style = Recipe.style;
            CharacterRecipeApplier.Apply(Character, Recipe, hairLibrary);
            ApplyPreviewExpression();
            if (studioCamera != null)
            {
                studioCamera.target = Character.transform;
                if (_motion.Target == null) studioCamera.Reframe();   // the standing head (a new character still stands here)
            }
            if (_motionId.Length > 0 && _motion.Target == null) _motion.Play(Character, MotionById(_motionId));
            if (studioCamera != null) studioCamera.FollowMove(MoveHead());
            _hairEntry = hairLibrary != null ? hairLibrary.FindEntry(Recipe.hair.style, Recipe.bodyType) : null;
            Rebuilt?.Invoke();
        }

        // ------------------------------------------------------------------ art style

        const string StylePref = "SlopCreator.ArtStyle";
        string _style;

        /// <summary>The creator's art style (ArtStyles: realistic | anime). It is the screen's setting: presets, new characters and
        /// Photo Match results (recipes without a style) come in drawn in it; a saved recipe that names a style brings its own.
        /// Remembered between sessions.</summary>
        public string Style
        {
            get
            {
                if (_style == null)
                {
                    // batch runs (tests, preview sheets) always start realistic, whatever the last person picked
                    try { _style = Application.isBatchMode ? ArtStyles.Realistic : ArtStyles.Normalize(PlayerPrefs.GetString(StylePref, ArtStyles.Realistic)); }
                    catch (Exception) { _style = ArtStyles.Realistic; }
                }
                return _style;
            }
            private set
            {
                _style = ArtStyles.Normalize(value);
                try { if (!Application.isBatchMode) PlayerPrefs.SetString(StylePref, _style); }
                catch (Exception) { }
            }
        }

        /// <summary>Same character, other look: the sliders, hair, clothes and everything else stay as they are.</summary>
        public void SetStyle(string style)
        {
            style = ArtStyles.Normalize(style);
            if (Recipe == null || (ArtStyles.Normalize(Recipe.style) == style && Style == style)) return;
            RecordUndo();
            Style = style;
            Recipe.style = style;
            if (Character == null)
            {
                Rebuilt?.Invoke();
                return;
            }
            StopLipSync(true);   // like Rebuild: the whole face is applied again under the line
            // a photo's measured skin and lips are realistic-only, so the look and decals are applied again with the shapes
            CharacterRecipeApplier.Apply(Character, Recipe, hairLibrary);
            ApplyPreviewExpression();
            Rebuilt?.Invoke();
        }

        public void SetBody(string body)
        {
            body = body == "Female" ? "Female" : "Male";
            if (Recipe == null || Recipe.bodyType == body) return;
            RecordUndo();
            Recipe.bodyType = body;
            // a man's 5 o'clock shadow set by hand stayed on the woman (the beard controls are hidden for women): automatic = none
            if (body == "Female") { BeardStyles.ApplyTo(Recipe.beard, BeardStyles.None); Recipe.beard.shadow = -1f; }
            KeepHairOnBody();
            ClampBodyInRecipe(Recipe);
            Rebuild();
            // strip shapes that only existed on the previous body (e.g. male detail shapes on Female, or BodyBreastsSmall on Male)
            if (Shapes != null && Recipe.shapes.RemoveAll(s => !Shapes.Has(s.name)) > 0)
            {
                Recipe.build = CreatorCatalog.ClassifyBuild(GetShape, body);
                _editVersion++; // changed after Rebuild: compare again for unsaved changes and the autosave
            }
        }

        /// <summary>Keep the hairstyle when this body has it too, else fall back to a painted cut.</summary>
        void KeepHairOnBody()
        {
            var body = Recipe.bodyType;
            if (CreatorCatalog.Painted(Recipe.hair.style) == null && (hairLibrary == null || hairLibrary.FindEntry(Recipe.hair.style, body) == null))
            {
                Recipe.hair.style = body == "Female" ? "buzz" : "taper_fade";
                CreatorCatalog.ApplyPaintedDefaults(Recipe.hair, Recipe.hair.style);
            }
        }

        static void ClampBodyInRecipe(CharacterRecipe r)
        {
            if (r == null) return;
            var bodyValues = r.shapes.Where(s => s.name != null && s.name.StartsWith("Body", StringComparison.Ordinal))
                .GroupBy(s => s.name).ToDictionary(g => g.Key, g => g.Last().value);
            CreatorCatalog.ClampBody(bodyValues, r.bodyType);
            foreach (var s in r.shapes)
                if (s.name != null && bodyValues.TryGetValue(s.name, out var clamped)) s.value = clamped;
            r.shapes.RemoveAll(s => string.IsNullOrEmpty(s.name) || s.value <= 0.0005f);
            r.build = CreatorCatalog.ClassifyBuild(n => bodyValues.TryGetValue(n, out var v) ? v : 0f, r.bodyType);
        }

        public void ResetCharacter()
        {
            if (PresetIndex >= 0) LoadPreset(PresetIndex);
            else NewCharacter(Recipe != null ? Recipe.bodyType : "Male");
        }

        /// <summary>A whole new person (the parts that are not locked), dressed in an outfit that suits one season and one look
        /// (<see cref="OutfitSeasonSetting"/>, <see cref="OutfitVibeSetting"/>).</summary>
        public void Randomize(int? seed = null)
        {
            if (Recipe == null) return;
            RecordUndo();
            var rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random();
            var meshStyles = new HashSet<string>(MeshHairStyles().Select(e => e.style));
            if (_locked.Count == 0 || _locked.All(l => l == Part.Outfit))
                CreatorRandomizer.Fill(Recipe, meshStyles, new HashSet<string>(EyeColors()), rng);
            else
            {
                var source = Clone(Recipe);
                CreatorRandomizer.Fill(source, meshStyles, new HashSet<string>(EyeColors()), rng);
                foreach (var part in new[] { Part.Face, Part.Body, Part.Skin, Part.Hair })
                    if (!_locked.Contains(part)) CopyPart(source, part, null);
                if (!_locked.Contains(Part.Face))
                {
                    // somebody new: not the person from the photo. A locked skin keeps the photo's skin; a locked beard ("From photo")
                    // keeps the photo's beard (cleared, the locked beard style pointed at nothing and the beard vanished)
                    if (!_locked.Contains(Part.Skin)) Recipe.photoSkin = new PhotoSkinSetting();
                    if (!_locked.Contains(Part.Hair)) Recipe.photoBeard = new PhotoBeardSetting();
                }
            }
            // dressed from the outfit rules (drawn last, so the person above stays the same draw as before)
            if (!_locked.Contains(Part.Outfit) && Clothing != null) Recipe.outfit = GenerateOutfit(rng);
            Rebuild();
        }

        // ------------------------------------------------------------------ locks and outfit settings

        readonly HashSet<Part> _locked = new HashSet<Part>();

        /// <summary>A locked part stays as it is when RANDOMIZE draws a new person (the tabs' LOCK chips).</summary>
        public bool IsLocked(Part part) => _locked.Contains(part);

        public void SetLocked(Part part, bool locked)
        {
            if (locked) _locked.Add(part);
            else _locked.Remove(part);
        }

        public IEnumerable<Part> LockedParts => _locked.OrderBy(p => p);

        /// <summary>The weather random outfits are dressed for (RANDOMIZE, SHUFFLE OUTFIT). Any = a different one each time.</summary>
        public OutfitSeason OutfitSeasonSetting { get; set; } = OutfitSeason.Any;

        /// <summary>The look random outfits go for. Any = the top decides.</summary>
        public OutfitVibe OutfitVibeSetting { get; set; } = OutfitVibe.Any;

        List<OutfitSetting> GenerateOutfit(System.Random rng)
        {
            var lib = Clothing;
            if (lib == null || Recipe == null) return new List<OutfitSetting>();
            return OutfitGenerator.Generate(lib, new OutfitGenerator.Request
            {
                body = Recipe.bodyType,
                season = OutfitSeasonSetting,
                vibe = OutfitVibeSetting,
                hairStyle = Recipe.hair?.style ?? "",
                hairIsMesh = hairLibrary != null && Recipe.hair != null && hairLibrary.FindEntry(Recipe.hair.style, Recipe.bodyType)?.HasModel == true,
                available = HasClothingModel,
            }, rng);
        }

        /// <summary>New colors for the clothes worn, chosen to go together (the pieces stay). One undo step.</summary>
        public void RecolorOutfit(int? seed = null)
        {
            var lib = Clothing;
            if (Recipe == null || lib == null || Recipe.outfit.Count == 0) return;
            RecordUndo();
            Recipe.outfit = OutfitGenerator.Recolor(lib, Recipe.outfit, Recipe.bodyType, seed.HasValue ? new System.Random(seed.Value) : new System.Random());
            ApplyOutfit();
        }

        /// <summary>What doesn't go together in the outfit worn (empty = it makes sense).</summary>
        public List<string> OutfitProblems() => OutfitGenerator.Check(Clothing, Recipe?.outfit, Recipe?.bodyType ?? "Male");

        // ------------------------------------------------------------------ one part at a time (the tabs' SHUFFLE / RESET)

        /// <summary>What a tab's SHUFFLE and RESET buttons change; everything else on the character stays as it is.</summary>
        public enum Part
        {
            /// <summary>Face sliders (every shape that is not Body*), and the photo's face shape when the whole face is taken.</summary>
            Face,
            /// <summary>Body* sliders, build and height.</summary>
            Body,
            /// <summary>Skin tone, undertone, flush, oil, roughness, lip tone and eye color (tattoos and marks stay).</summary>
            Skin,
            /// <summary>Hairstyle, painted scalp hair, hair color and facial hair.</summary>
            Hair,
            /// <summary>The clothes and jewelry.</summary>
            Outfit,
        }

        static bool IsBodyShapeName(string n) => n != null && n.StartsWith("Body", StringComparison.Ordinal);

        /// <summary>A random new <paramref name="part"/> for this character (the randomizer's draw, kept to that part). Face shuffles can be
        /// kept to some shapes (the Nose tab only draws a new nose). One undo step.</summary>
        public void ShufflePart(Part part, ICollection<string> onlyShapes = null, int? seed = null)
        {
            if (Recipe == null) return;
            var rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random();
            RecordUndo();
            if (part == Part.Outfit)
            {
                Recipe.outfit = GenerateOutfit(rng);
                ApplyOutfit();
                Rebuilt?.Invoke();
                return;
            }
            var source = Clone(Recipe);
            CreatorRandomizer.Fill(source, new HashSet<string>(MeshHairStyles().Select(e => e.style)), new HashSet<string>(EyeColors()), rng);
            CopyPart(source, part, onlyShapes);
            Rebuild();
        }

        /// <summary>Put <paramref name="part"/> back the way the loaded preset has it (a new character: the defaults). One undo step.</summary>
        public void ResetPart(Part part, ICollection<string> onlyShapes = null)
        {
            if (Recipe == null) return;
            var source = PresetIndex >= 0 && PresetIndex < _presets.Count ? Clone(_presets[PresetIndex].recipe) : null;
            if (source == null || source.bodyType != Recipe.bodyType) source = DefaultRecipe(Recipe.bodyType);
            RecordUndo();
            CopyPart(source, part, onlyShapes);
            Rebuild();
        }

        void CopyPart(CharacterRecipe from, Part part, ICollection<string> onlyShapes)
        {
            ShapeValue Copy(ShapeValue s) => new ShapeValue { name = s.name, value = s.value };
            void TakeShapes(Func<string, bool> take)
            {
                Recipe.shapes.RemoveAll(s => take(s.name));
                Recipe.shapes.AddRange(from.shapes.Where(s => take(s.name)).Select(Copy));
            }
            switch (part)
            {
                case Part.Face:
                    TakeShapes(n => !IsBodyShapeName(n) && (onlyShapes == null || onlyShapes.Contains(n)));
                    if (onlyShapes == null) Recipe.personalFace = CharacterRecipe.FromJson(from.ToJson(false)).personalFace ?? new PersonalFaceSetting();
                    break;
                case Part.Body:
                    TakeShapes(n => IsBodyShapeName(n) && (onlyShapes == null || onlyShapes.Contains(n)));
                    Recipe.heightScale = from.heightScale > 0f ? from.heightScale : 1f;
                    ClampBodyInRecipe(Recipe);
                    break;
                case Part.Skin:
                    Recipe.skinTone = from.skinTone;
                    Recipe.undertone = from.undertone;
                    Recipe.redness = from.redness;
                    Recipe.lipTint = from.lipTint;
                    Recipe.oiliness = from.oiliness;
                    Recipe.roughness = from.roughness;
                    Recipe.eyeColor = from.eyeColor;
                    break;
                case Part.Hair:
                    var copy = CharacterRecipe.FromJson(from.ToJson(false));
                    Recipe.hair = copy.hair ?? new HairSettings();
                    Recipe.beard = copy.beard ?? new BeardSettings();
                    if (Recipe.beard.style == PhotoBeard.Style && !HasPhotoBeard) BeardStyles.ApplyTo(Recipe.beard, BeardStyles.None);
                    if (Recipe.bodyType == "Female") { BeardStyles.ApplyTo(Recipe.beard, BeardStyles.None); Recipe.beard.shadow = -1f; }
                    break;
                case Part.Outfit:
                    Recipe.outfit = CharacterRecipe.FromJson(from.ToJson(false)).outfit ?? new List<OutfitSetting>();
                    break;
            }
        }

        // ------------------------------------------------------------------ copy / paste a part between characters

        sealed class PartClip
        {
            public Part part;
            public HashSet<string> shapes;
            public CharacterRecipe recipe;
            public string who;
        }

        PartClip _clip;

        /// <summary>Remember this character's <paramref name="part"/> (a tab's COPY) to put on another character with <see cref="PastePart"/>.</summary>
        public void CopyPartToClipboard(Part part, ICollection<string> onlyShapes = null)
        {
            if (Recipe == null) return;
            _clip = new PartClip
            {
                part = part,
                shapes = onlyShapes != null ? new HashSet<string>(onlyShapes) : null,
                recipe = Clone(Recipe),
                who = string.IsNullOrWhiteSpace(Recipe.displayName) ? "the copied character" : Recipe.displayName,
            };
        }

        /// <summary>Who the copied part came from, when it can be pasted on this tab (same part, same shapes), else null.</summary>
        public string CopiedFrom(Part part, ICollection<string> onlyShapes = null)
        {
            if (_clip == null || _clip.part != part) return null;
            bool same = _clip.shapes == null ? onlyShapes == null : onlyShapes != null && _clip.shapes.SetEquals(onlyShapes);
            return same ? _clip.who : null;
        }

        /// <summary>Put the copied part on this character (one undo step). Works across bodies: shapes the body lacks are dropped, a
        /// hairstyle the body has no model for falls back to a painted cut, women get no beard.</summary>
        public bool PastePart()
        {
            if (Recipe == null || _clip == null) return false;
            RecordUndo();
            CopyPart(_clip.recipe, _clip.part, _clip.shapes);
            if (_clip.part == Part.Hair) KeepHairOnBody();
            if (_clip.part == Part.Body) ClampBodyInRecipe(Recipe);
            Rebuild();
            if (Shapes != null && Recipe.shapes.RemoveAll(sv => !Shapes.Has(sv.name)) > 0)
            {
                if (_clip.part == Part.Body) Recipe.build = CreatorCatalog.ClassifyBuild(GetShape, Recipe.bodyType);
                _editVersion++;
            }
            return true;
        }

        // ------------------------------------------------------------------ autosave

        /// <summary>Unsaved work is written here a moment after each edit, and offered back (RESTORE) the next time the creator opens.
        /// Off in batch runs (tests, sheets) unless a test sets it.</summary>
        public bool autosave = true;
        public string AutosavePath { get; set; }
        string AutosaveFile => AutosavePath ?? Path.Combine(Application.persistentDataPath, "SlopCreator", "creator_autosave.json");
        /// <summary>Last session's unsaved character, copied at start-up before this session's autosave can replace it.</summary>
        string PreviousAutosaveFile => Path.ChangeExtension(AutosaveFile, null) + "_previous.json";
        bool AutosaveOn => autosave && (!Application.isBatchMode || AutosavePath != null);
        int _autosavedVersion = -1;
        float _lastEditTime;
        int _lastSeenVersion = -1;

        void Update()
        {
            if (_motionId.Length > 0)
            {
                if (_motion.Target == null && Character != null) _motion.Play(Character, MotionById(_motionId));
                _motion.Tick(Time.deltaTime * _motionSpeed);
            }
            if (!AutosaveOn || Recipe == null) return;
            if (_editVersion != _lastSeenVersion)
            {
                _lastSeenVersion = _editVersion;
                _lastEditTime = Time.realtimeSinceStartup;
            }
            // a moment after the last edit (not every frame of a slider drag)
            if (_autosavedVersion != _editVersion && Time.realtimeSinceStartup - _lastEditTime > 1.5f) WriteAutosave();
        }

        /// <summary>Write the autosave now: the recipe while it has unsaved changes, none once it is saved (or unchanged).</summary>
        public void WriteAutosave()
        {
            _autosavedVersion = _editVersion;
            try
            {
                var file = AutosaveFile;
                if (HasUnsavedChanges)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllText(file, Recipe.ToJson(false));
                }
                else if (File.Exists(file)) File.Delete(file);
            }
            catch (Exception e) { Debug.LogWarning("[Creator] autosave: " + e.Message); }
        }

        /// <summary>The character the creator was left with last time without saving, or null.</summary>
        public CharacterRecipe ReadAutosave()
        {
            try
            {
                var file = AutosaveFile;
                return File.Exists(file) ? ParseRecipes(File.ReadAllText(file)).FirstOrDefault() : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Load the autosaved character (one undo step). False when there is none.</summary>
        public bool RestoreAutosave()
        {
            // the start-up copy first: a moment after this session's first edit the file holds THIS session's work, not last time's
            var r = PendingRestore ?? ReadAutosave();
            PendingRestore = null;
            if (r == null) return false;
            RecordUndo();
            PresetIndex = -1;
            Recipe = Clone(r); // differs from what was loaded and saved, so it shows as unsaved; undo goes back to clean
            Rebuild();
            return true;
        }

        public void ClearAutosave()
        {
            try
            {
                if (File.Exists(AutosaveFile)) File.Delete(AutosaveFile);
            }
            catch (Exception) { }
        }

        /// <summary>Set at Start when an autosave from last time is waiting (the UI offers RESTORE).</summary>
        public CharacterRecipe PendingRestore { get; private set; }

        // ------------------------------------------------------------------ share codes

        public const string ShareCodePrefix = "SLOP1:";

        /// <summary>The character as a short text code to paste into a chat (SlopCharacters.Pack: photo likeness data is left out).</summary>
        public string ShareCode() => Recipe == null ? "" : ShareCodePrefix + SlopCharacters.Pack(Recipe);

        /// <summary>Load a character from a share code (or a pasted recipe JSON). False when the text is not a character.</summary>
        public bool LoadShareCode(string code)
        {
            code = (code ?? "").Trim();
            if (code.Length == 0) return false;
            CharacterRecipe r = null;
            if (code.StartsWith("{")) r = ParseRecipes(code).FirstOrDefault();
            else
            {
                if (code.StartsWith(ShareCodePrefix, StringComparison.OrdinalIgnoreCase)) code = code.Substring(ShareCodePrefix.Length);
                code = new string(code.Where(ch => !char.IsWhiteSpace(ch)).ToArray()); // chat apps wrap long lines
                r = SlopCharacters.Unpack(code);
            }
            if (r == null) return false;
            Sanitize(r);
            RecordUndo();
            PresetIndex = -1;
            Recipe = Clone(r);
            Rebuild();
            return true;
        }

        // ------------------------------------------------------------------ unsaved changes

        string _cleanJson;
        int _editVersion, _dirtyVersion = -1;
        bool _dirty;

        /// <summary>The recipe differs from the preset or file it came from (or the last save). Cheap to poll: the recipe is only
        /// compared again after an edit.</summary>
        public bool HasUnsavedChanges
        {
            get
            {
                if (Recipe == null || _cleanJson == null) return false;
                if (_dirtyVersion != _editVersion)
                {
                    _dirty = Recipe.ToJson(false) != _cleanJson;
                    _dirtyVersion = _editVersion;
                }
                return _dirty;
            }
        }

        void MarkClean()
        {
            _cleanJson = Recipe?.ToJson(false);
            _editVersion++;
        }

        // ------------------------------------------------------------------ live edits

        public void SetDisplayName(string name)
        {
            if (Recipe == null || Recipe.displayName == name) return;
            RecordUndo("name");
            Recipe.displayName = name;
        }

        public bool HasShape(string shape) => Shapes != null && Shapes.Has(shape);

        public float GetShape(string shape)
        {
            if (Recipe == null) return 0f;
            foreach (var s in Recipe.shapes) if (s.name == shape) return s.value;
            return 0f;
        }

        void SetShapeCore(string shape, float value)
        {
            if (Recipe == null) return;
            value = Mathf.Clamp01(value);
            int i = Recipe.shapes.FindIndex(s => s.name == shape);
            if (value <= 0.0005f)
            {
                if (i >= 0) Recipe.shapes.RemoveAt(i);
                value = 0f;
            }
            else if (i >= 0) Recipe.shapes[i].value = value;
            else Recipe.shapes.Add(new ShapeValue { name = shape, value = value });
            if (Shapes != null) Shapes.Set(shape, value);
            if (_lipSync != null) _lipSync.SetRest(shape, value);   // an eyelid / brow slider during a line
            if (shape.StartsWith("Body", StringComparison.Ordinal) && Character != null && Character.TryGetComponent<CharacterOutfit>(out var outfit))
            {
                outfit.RefreshHairPush();
                outfit.RefreshCover();   // the skin the clothes hide depends on the build shapes worn (SkinCover)
            }
        }

        public void SetShape(string shape, float value)
        {
            if (Recipe == null) return;
            RecordUndo("shape:" + shape);
            SetShapeCore(shape, value);
        }

        /// <summary>Set one or more shapes of a slider as a single coalesced undo step (e.g. left+right eyelids or a two-sided pair).</summary>
        public void SetSliderShapes(CreatorCatalog.ShapeDef def, float value)
        {
            if (Recipe == null || def == null) return;
            RecordUndo("slider:" + def.Key);
            if (def.IsPair)
            {
                foreach (var s in def.shapes) SetShapeCore(s, Mathf.Max(value, 0f));
                foreach (var s in def.negShapes) SetShapeCore(s, Mathf.Max(-value, 0f));
            }
            else
            {
                foreach (var s in def.shapes) SetShapeCore(s, value);
            }
            if (def.AllShapes.Any(CreatorRandomizer.MovesScalp)) RefreshHairStrands();
        }

        /// <summary>Body-group shapes this character has (Body*), in catalog order, then any new ones.</summary>
        public List<string> BodyShapes()
        {
            if (Shapes == null) return new List<string>();
            var have = new HashSet<string>(Shapes.Names.Where(n => n.StartsWith("Body", StringComparison.Ordinal)));
            var ordered = CreatorCatalog.Body.Select(d => d.Key).Where(have.Contains).ToList();
            ordered.AddRange(have.Where(n => !ordered.Contains(n)).OrderBy(n => n));
            return ordered;
        }

        /// <summary>Face type: sets every slider the type owns (CreatorCatalog.FaceTypeShapes), clearing the others it owns.
        /// Ears, asymmetry, brow size and the resting lids stay as they are.</summary>
        public void ApplyFaceType(CreatorCatalog.FaceType type)
        {
            if (Recipe == null || type == null) return;
            RecordUndo();
            SetPersonalStrengthCore(0f); // another face: the person from the photo stays in the recipe, at strength 0
            foreach (var kv in CreatorCatalog.FaceTypeValues(type, Recipe.bodyType))
                if (HasShape(kv.Key)) SetShapeCore(kv.Key, kv.Value);
            RefreshHairStrands();
        }

        /// <summary>The face type the current sliders match exactly, or null once they have been fine-tuned.</summary>
        public string CurrentFaceType()
        {
            if (Recipe == null) return null;
            foreach (var type in CreatorCatalog.FaceTypesFor(Recipe.bodyType))
                if (CreatorCatalog.FaceTypeValues(type, Recipe.bodyType).All(kv => !HasShape(kv.Key) || Mathf.Abs(GetShape(kv.Key) - kv.Value) < 0.01f))
                    return type.id;
            return null;
        }

        /// <summary>The recipe holds the person's own skin details, brows and lip color (from a photo).</summary>
        public bool HasPhotoSkin => PhotoSkinSetting.Of(Recipe) != null;

        public void SetPhotoSkin(float strength)
        {
            if (!HasPhotoSkin) return;
            RecordUndo("photoskin");
            Recipe.photoSkin.strength = Mathf.Clamp01(strength);
            if (Character == null) return;
            CharacterRecipeApplier.ApplyDecals(Character, Recipe);
            ApplyLook();
        }

        public void RemovePhotoSkin()
        {
            if (Recipe == null) return;
            RecordUndo();
            Recipe.photoSkin = new PhotoSkinSetting();
            if (Character == null) return;
            CharacterRecipeApplier.ApplyDecals(Character, Recipe);
            ApplyLook();
        }

        // ------------------------------------------------------------------ personal face (Photo Match)

        /// <summary>The recipe holds a person's own face shape (from a photo).</summary>
        public bool HasPersonalFace => PersonalFaceSetting.Of(Recipe) != null;

        /// <summary>Why it can't be shown on this head, or null.</summary>
        public string PersonalFaceProblem =>
            !HasPersonalFace || Character == null ? null
            : !Character.TryGetComponent<PersonalFace>(out var p) ? "this body can't show a personal face yet: rebuild the characters"
            : p.Problem;

        void SetPersonalStrengthCore(float value)
        {
            if (!HasPersonalFace) return;
            Recipe.personalFace.strength = Mathf.Clamp01(value);
            if (Character != null && Character.TryGetComponent<PersonalFace>(out var p)) p.SetStrength(Recipe.personalFace.strength);
        }

        public void SetPersonalStrength(float value)
        {
            if (!HasPersonalFace) return;
            RecordUndo("personal");
            SetPersonalStrengthCore(value);
        }

        /// <summary>Take the photo's face out of the recipe (the sliders stay).</summary>
        public void RemovePersonalFace()
        {
            if (Recipe == null) return;
            RecordUndo();
            Recipe.personalFace = new PersonalFaceSetting();
            if (Character != null) CharacterRecipeApplier.ApplyPersonalFace(Character, Recipe);
        }

        /// <summary>Body type (Body tab): sets every build slider the type owns (CreatorCatalog.BodyTypeShapes) to the type's body for
        /// this sex. The figure sliders (hips, glutes, waist, chest) stay as they are.</summary>
        public void ApplyBodyType(CreatorCatalog.BodyType type)
        {
            if (Recipe == null || type == null) return;
            RecordUndo();
            var values = CreatorCatalog.BodyTypeValues(type, Recipe.bodyType);
            foreach (var kv in values)
                if (HasShape(kv.Key)) SetShapeCore(kv.Key, kv.Value);
            // the figure sliders give way where they and the type's build pass a pair limit (BodyLimits), as a slider move would:
            // a full bust + Heavy went past BodyHeavy + BodySuperBreast 1.4 on screen, and Save clamped the file only
            ClampBodyShapes(values.Keys.ToArray());
            Recipe.build = type.id;
        }

        /// <summary>Brings the body inside the creator's limits on the character AND in the recipe (the shapes in <paramref name="keep"/>
        /// win a pair limit).</summary>
        void ClampBodyShapes(params string[] keep)
        {
            if (Recipe == null) return;
            var body = Recipe.shapes.Where(s => s.name != null && s.name.StartsWith("Body", StringComparison.Ordinal))
                .GroupBy(s => s.name).ToDictionary(g => g.Key, g => g.Last().value);
            var before = new Dictionary<string, float>(body);
            CreatorCatalog.ClampBody(body, Recipe.bodyType, keep);
            foreach (var kv in body)
                if (!before.TryGetValue(kv.Key, out var was) || Mathf.Abs(kv.Value - was) > 1e-5f) SetShapeCore(kv.Key, kv.Value);
        }

        float SetBodyShapeCore(string shape, float value)
        {
            if (Recipe == null) return 0f;
            value = Mathf.Min(Mathf.Max(value, 0f), CreatorCatalog.BodyRoom(shape, GetShape, Recipe.bodyType));
            SetShapeCore(shape, value);
            Recipe.build = CreatorCatalog.ClassifyBuild(GetShape, Recipe.bodyType);
            return value;
        }

        /// <summary>A body slider from the Body tab: held inside its realistic range given the others (CreatorCatalog.BodyRoom), and the
        /// recipe's build follows the body. Returns the value it got.</summary>
        public float SetBodyShape(string shape, float value)
        {
            if (Recipe == null) return 0f;
            RecordUndo("body:" + shape);
            return SetBodyShapeCore(shape, value);
        }

        /// <summary>Move a body slider (one-sided or two-sided Weight) as a single coalesced undo step.</summary>
        public void SetBodySlider(CreatorCatalog.ShapeDef def, float value)
        {
            if (Recipe == null || def == null) return;
            RecordUndo("body:" + def.Key);
            if (def.IsPair)
            {
                foreach (var s in value >= 0f ? def.negShapes : def.shapes) SetBodyShapeCore(s, 0f);
                foreach (var s in value >= 0f ? def.shapes : def.negShapes) SetBodyShapeCore(s, Mathf.Abs(value));
            }
            else
            {
                foreach (var s in def.shapes) SetBodyShapeCore(s, value);
            }
        }

        /// <summary>The body type the Body tab shows as picked: the recipe's build, or (older recipes) the closest one.</summary>
        public string CurrentBodyType()
        {
            if (Recipe == null) return null;
            return CreatorCatalog.BodyTypeById(Recipe.build) != null ? Recipe.build : CreatorCatalog.ClassifyBuild(GetShape, Recipe.bodyType);
        }

        public void SetHeight(float scale)
        {
            if (Recipe == null) return;
            RecordUndo("height");
            Recipe.heightScale = Mathf.Clamp(scale, CharacterRecipeApplier.MinHeight, CharacterRecipeApplier.MaxHeight);
            if (Character != null) CharacterRecipeApplier.ApplyHeight(Character, Recipe);
        }

        /// <summary>Change look fields of the recipe (skin, eyes, painted hair, beard zones, colors) and show them.</summary>
        public void EditLook(Action<CharacterRecipe> edit) => EditLook(edit, null);

        public void EditLook(Action<CharacterRecipe> edit, string coalesceKey)
        {
            if (Recipe == null) return;
            RecordUndo(coalesceKey);
            edit(Recipe);
            ApplyLook();
        }

        public void ApplyLook()
        {
            if (Character == null) return;
            CharacterRecipeApplier.ApplyLook(Character, Recipe, _hairEntry);
            if (HasPhotoBeard) CharacterRecipeApplier.ApplyDecals(Character, Recipe); // its paint is in the decal map
        }

        public void SetHairStyle(string style)
        {
            if (Recipe == null || string.IsNullOrEmpty(style)) return;
            RecordUndo();
            Recipe.hair.style = style;
            CreatorCatalog.ApplyPaintedDefaults(Recipe.hair, style);
            if (Character == null) return;
            _hairEntry = CharacterRecipeApplier.ApplyHairStyle(Character, Recipe, hairLibrary);
            ApplyLook();
            CharacterRecipeApplier.ApplyOutfit(Character, Recipe); // headwear hides the new hair too
            CharacterRecipeApplier.ApplyHairStrands(Character, Recipe);
        }

        /// <summary>The drapes the current hairstyle can be worn in (HairDrapes: front, back, over one shoulder), empty when it has none.</summary>
        public IReadOnlyList<string> HairDrapesAvailable() =>
            Recipe == null ? Array.Empty<string>() : HairDrapes.Of(hairLibrary, Recipe.hair.style, Recipe.bodyType);

        /// <summary>How the hairstyle is worn now (the recipe's drape when the style has it, else its default; "" = not draped).</summary>
        public string CurrentHairDrape()
        {
            var have = HairDrapesAvailable();
            if (have.Count == 0) return "";
            return have.Contains(Recipe.hair.drape) ? Recipe.hair.drape : have[0];
        }

        /// <summary>Wear long hair another way (front over both shoulders, swept back, over one shoulder). One undo step.</summary>
        public void SetHairDrape(string drape)
        {
            if (Recipe == null || drape == null) return;
            var have = HairDrapesAvailable();
            if (have.Count > 0 && !have.Contains(drape)) return;
            string next = have.Count > 0 && drape == have[0] ? "" : drape;   // the default is stored as "" (older recipes match it)
            if ((Recipe.hair.drape ?? "") == next) return;
            RecordUndo();
            Recipe.hair.drape = next;
            if (Character == null) return;
            _hairEntry = CharacterRecipeApplier.ApplyHairStyle(Character, Recipe, hairLibrary);
            ApplyLook();
            CharacterRecipeApplier.ApplyOutfit(Character, Recipe); // the cloth / hood lifts and hats act on the new hair
            CharacterRecipeApplier.ApplyHairStrands(Character, Recipe);
        }

        /// <summary>Current effective strand hair engine mode ID ("strands" | "hybrid" | "legacy").</summary>
        public string CurrentHairStrandMode() =>
            Recipe == null ? HairStrandSystem.ModeToId(HairStrandSystem.GlobalMode)
                : HairStrandSystem.ModeToId(HairStrandSystem.ResolveMode(Recipe));

        /// <summary>Switch between individual XPBD Strands, Hybrid, and 100% original Legacy cards/tubes. One undo step.</summary>
        public void SetHairStrandMode(string modeId)
        {
            if (Recipe == null || string.IsNullOrEmpty(modeId)) return;
            var mode = HairStrandSystem.ParseMode(modeId, HairStrandSystem.GlobalMode);
            string next = HairStrandSystem.ModeToId(mode);
            if ((Recipe.hair.strandMode ?? "") == next) return;
            RecordUndo();
            Recipe.hair.strandMode = next;
            if (Character != null) CharacterRecipeApplier.ApplyHairStrands(Character, Recipe);
        }

        /// <summary>Current hairline baby-hair / laid-edges mode ID ("auto" | "laid" | "natural" | "none").</summary>
        public string CurrentHairEdges() =>
            Recipe == null ? HairStrandSystem.EdgesAuto : HairStrandSystem.EdgesToId(HairStrandSystem.ParseEdges(Recipe.hair.edges));

        /// <summary>Change hairline baby hairs &amp; laid edges ("auto" | "laid" | "natural" | "none"). One undo step.</summary>
        public void SetHairEdges(string edgesId)
        {
            if (Recipe == null || string.IsNullOrEmpty(edgesId)) return;
            var parsed = HairStrandSystem.ParseEdges(edgesId);
            string next = parsed == HairEdgesMode.Auto ? "" : HairStrandSystem.EdgesToId(parsed);
            if ((Recipe.hair.edges ?? "") == next) return;
            RecordUndo();
            Recipe.hair.edges = next;
            if (Character != null) CharacterRecipeApplier.ApplyHairStrands(Character, Recipe);
        }

        /// <summary>Current flyaways intensity (0..1).</summary>
        public float CurrentHairFlyaways() =>
            Recipe == null ? HairStrandSystem.DefaultFlyaways : HairStrandSystem.ResolveFlyaways(Recipe);

        /// <summary>Adjust 3D backlit flyaways density (0..1). Coalesced undo step.</summary>
        public void SetHairFlyaways(float value)
        {
            if (Recipe == null) return;
            RecordUndo("hair:flyaways");
            Recipe.hair.flyaways = Mathf.Clamp01(value);
            if (Character != null) CharacterRecipeApplier.ApplyHairStrands(Character, Recipe);
        }

        /// <summary>Refresh strand hair geometry after hairline slider or shape edits.</summary>
        public void RefreshHairStrands()
        {
            if (Character != null && Recipe != null) CharacterRecipeApplier.ApplyHairStrands(Character, Recipe);
        }

        // ------------------------------------------------------------------ skin decals

        /// <summary>The decals this character can wear (null until the pipeline has built them).</summary>
        public SkinDecalLibrary Decals => Character != null && Character.TryGetComponent<CharacterDecals>(out var d) ? d.library : null;

        public bool HasDecal(string id) => Recipe != null && Recipe.decals.Any(d => d.id == id);

        /// <summary>Put a decal on, in its own spot, or on the other side when that spot is taken. Returns it.</summary>
        public DecalSetting AddDecal(string id)
        {
            var entry = Decals != null ? Decals.Find(id) : null;
            if (Recipe == null || entry == null) return null;
            RecordUndo();
            string spot = entry.placement;
            if (Recipe.decals.Any(d => d.placement == spot)) spot = DecalPlacements.OtherSide(spot);
            var added = new DecalSetting { id = id, placement = spot };
            Recipe.decals.Add(added);
            CharacterRecipeApplier.ApplyDecals(Character, Recipe);
            return added;
        }

        public void RemoveDecal(string id)
        {
            if (Recipe == null || Character == null || !Recipe.decals.Any(d => d.id == id)) return;
            RecordUndo();
            Recipe.decals.RemoveAll(d => d.id == id);
            CharacterRecipeApplier.ApplyDecals(Character, Recipe);
        }

        public void EditDecal(DecalSetting decal, Action<DecalSetting> edit) => EditDecal(decal, edit, null);

        public void EditDecal(DecalSetting decal, Action<DecalSetting> edit, string coalesceKey)
        {
            if (Recipe == null || Character == null || decal == null || edit == null || !Recipe.decals.Contains(decal)) return;
            RecordUndo(coalesceKey);
            edit(decal);
            CharacterRecipeApplier.ApplyDecals(Character, Recipe);
        }

        // ------------------------------------------------------------------ clothing

        /// <summary>The wardrobe this character can wear (null until the pipeline has built it).</summary>
        public ClothingLibrary Clothing => Character != null && Character.TryGetComponent<CharacterOutfit>(out var o) ? o.library : null;

        /// <summary>Pieces for the current body in this slot, inner layers first.</summary>
        public List<ClothingLibrary.Item> ClothingFor(ClothingSlot slot)
        {
            var lib = Clothing;
            if (lib == null || Recipe == null) return new List<ClothingLibrary.Item>();
            return lib.items.Where(i => i.slot == slot && i.Fits(Recipe.bodyType)).OrderBy(i => i.layer).ThenBy(i => i.label).ToList();
        }

        /// <summary>True when the piece has a 3D model for the current body. Without one it can still be picked (the recipe keeps it), it
        /// just shows nothing until Blender exports it. Nothing is loaded to tell (clothing loads on demand).</summary>
        public bool HasClothingModel(ClothingLibrary.Item item) => item != null && Recipe != null && item.HasModel(Recipe.bodyType);

        /// <summary>What the recipe wears in this slot on the current body (the last entry wins, as in CharacterOutfit).</summary>
        public OutfitSetting Worn(ClothingSlot slot)
        {
            var lib = Clothing;
            if (lib == null || Recipe == null) return null;
            return Recipe.outfit.LastOrDefault(o =>
            {
                var item = lib.Find(o.id);
                return item != null && item.slot == slot && item.Fits(Recipe.bodyType);
            });
        }

        public bool IsWearing(string id) => Recipe != null && Recipe.outfit.Any(o => o.id == id);

        /// <summary>Put a piece on. It replaces what the recipe has in the same slot; a piece already worn keeps its colorway unless one is
        /// given. Returns its outfit entry (null when the piece is unknown or does not fit this body).</summary>
        public OutfitSetting Wear(string id, string colorway = null)
        {
            var lib = Clothing;
            var item = lib != null ? lib.Find(id) : null;
            if (Recipe == null || item == null || !item.Fits(Recipe.bodyType)) return null;
            var worn = Recipe.outfit.FirstOrDefault(o => o.id == id);
            bool alone = worn != null && !Recipe.outfit.Any(o => o != worn && lib.Find(o.id) is { } same && same.slot == item.slot);
            if (alone && (colorway == null || colorway == worn.colorway)) return worn; // already worn as asked: no undo step
            RecordUndo();
            Recipe.outfit.RemoveAll(o => o != worn && lib.Find(o.id) is { } other && other.slot == item.slot);
            if (worn == null)
            {
                worn = new OutfitSetting { id = id, colorway = item.colorways.Count > 0 ? item.colorways[0].name : "" };
                Recipe.outfit.Add(worn);
            }
            if (colorway != null) worn.colorway = colorway;
            ApplyOutfit();
            return worn;
        }

        /// <summary>Take off whatever this slot holds.</summary>
        public void TakeOff(ClothingSlot slot)
        {
            var lib = Clothing;
            if (Recipe == null || lib == null || !Recipe.outfit.Any(o => lib.Find(o.id) is { } item && item.slot == slot)) return;
            RecordUndo();
            if (Recipe.outfit.RemoveAll(o => lib.Find(o.id) is { } item && item.slot == slot) > 0) ApplyOutfit();
        }

        public void SetColorway(string id, string colorway)
        {
            var worn = Recipe?.outfit.FirstOrDefault(o => o.id == id);
            if (worn == null || worn.colorway == (colorway ?? "")) return;
            RecordUndo();
            worn.colorway = colorway ?? "";
            ApplyOutfit();
        }

        /// <summary>Sock colour (sRGB hex, empty = white) for a worn piece that comes with socks.</summary>
        public void SetSockColor(string id, string hex)
        {
            var worn = Recipe?.outfit.FirstOrDefault(o => o.id == id);
            if (worn == null || (worn.sock ?? "") == (hex ?? "")) return;
            RecordUndo();
            worn.sock = hex ?? "";
            ApplyOutfit();
        }

        /// <summary>Sock style (CreatorCatalog.SockStyles: "" crew, "striped", "noshow") for a worn piece that comes with socks.</summary>
        public void SetSockStyle(string id, string style)
        {
            var worn = Recipe?.outfit.FirstOrDefault(o => o.id == id);
            if (worn == null || (worn.sockStyle ?? "") == (style ?? "")) return;
            RecordUndo();
            worn.sockStyle = style ?? "";
            ApplyOutfit();
        }

        /// <summary>Stripe colour (sRGB hex, empty = CreatorCatalog.DefaultSockStripe) of a striped sock.</summary>
        public void SetSockStripe(string id, string hex)
        {
            var worn = Recipe?.outfit.FirstOrDefault(o => o.id == id);
            if (worn == null || (worn.sockStripe ?? "") == (hex ?? "")) return;
            RecordUndo();
            worn.sockStripe = hex ?? "";
            ApplyOutfit();
        }

        /// <summary>True when the piece's model for this body carries a sock (a material named *Sock*).</summary>
        public bool HasSock(string id)
        {
            var item = Clothing?.Find(id);
            var model = item != null && Recipe != null ? item.Model(Recipe.bodyType) : null;
            return model != null && model.GetComponentsInChildren<Renderer>(true)
                .Any(r => r.sharedMaterials.Any(m => m != null && m.name.Contains("Sock")));
        }

        public void SetClothingFit(string id, string fit)
        {
            var worn = Recipe?.outfit.FirstOrDefault(o => o.id == id);
            if (worn == null || Clothing?.Find(id) is not { } item || !item.HasFit(Recipe.bodyType, fit)) return;
            string next = fit == item.defaultFit ? "" : fit;
            if ((worn.fit ?? "") == next) return;
            RecordUndo();
            worn.fit = next;
            ApplyOutfit();
        }

        /// <summary>Back to the default underwear.</summary>
        public void ClearOutfit()
        {
            if (Recipe == null || Recipe.outfit.Count == 0) return;
            RecordUndo();
            Recipe.outfit.Clear();
            ApplyOutfit();
        }

        void ApplyOutfit()
        {
            if (Character == null) return;
            CharacterRecipeApplier.ApplyOutfit(Character, Recipe);
            CharacterRecipeApplier.ApplyHairStrands(Character, Recipe);
        }

        /// <summary>The preset before (-1) or after (+1) the current one, wrapping around.</summary>
        public void StepPreset(int step)
        {
            if (_presets.Count == 0) return;
            int from = PresetIndex < 0 ? (step > 0 ? -1 : 0) : PresetIndex;
            LoadPreset(((from + step) % _presets.Count + _presets.Count) % _presets.Count);
        }

        public void SetBeardStyle(string style)
        {
            if (Recipe == null) return;
            RecordUndo();
            if (style == PhotoBeard.Style && HasPhotoBeard)
            {
                Recipe.beard.style = PhotoBeard.Style;
                Recipe.beard.density = 0.9f;
            }
            else BeardStyles.ApplyTo(Recipe.beard, style);
            if (Character == null) return;
            CharacterRecipeApplier.ApplyBeardStyle(Character, Recipe, hairLibrary);
            ApplyLook();
        }

        /// <summary>How long the photo's facial hair is worn: 0 = trimmed to the skin, 1 = as in the photo, 2 = twice that.</summary>
        public void SetPhotoBeardLength(float length)
        {
            if (!HasPhotoBeard) return;
            RecordUndo("photobeard");
            Recipe.photoBeard.length = Mathf.Clamp(length, 0f, 2f);
            if (Character == null || Recipe.beard.style != PhotoBeard.Style) return;
            if (!Character.TryGetComponent<CharacterParts>(out var parts) ||
                !PhotoBeard.Trim(parts, CharacterRecipeApplier.BeardShellSlot, Recipe.photoBeard.length))
                CharacterRecipeApplier.ApplyBeardStyle(Character, Recipe, hairLibrary);
        }

        /// <summary>The recipe holds the facial hair of a photo (men), worn with beard style "photo".</summary>
        public bool HasPhotoBeard => Recipe != null && Recipe.bodyType != "Female" && Recipe.photoBeard != null && Recipe.photoBeard.Has;

        /// <summary>Hairstyle meshes imported for the current body.</summary>
        public IEnumerable<HairLibrary.Entry> MeshHairStyles()
        {
            if (hairLibrary == null || Recipe == null) return Enumerable.Empty<HairLibrary.Entry>();
            return hairLibrary.entries.Where(e => e.bodyType == Recipe.bodyType && e.HasModel);
        }

        /// <summary>True when a volumetric beard model is imported for this style and body.</summary>
        public bool HasBeardModel(string style) =>
            hairLibrary != null && Recipe != null && hairLibrary.FindBeard(style, Recipe.bodyType)?.HasModel == true;

        /// <summary>Iris colors of the current body (EyeColor_* textures), darkest first.</summary>
        public List<string> EyeColors()
        {
            if (Look == null || Look.eyeTextures == null) return new List<string>();
            var names = Look.eyeTextures.Where(t => t != null)
                .Select(t => t.name.StartsWith("EyeColor_") ? t.name.Substring("EyeColor_".Length) : t.name).Distinct().ToList();
            return names.OrderBy(n =>
            {
                int i = Array.IndexOf(CreatorCatalog.EyeOrder, n);
                return i < 0 ? 100 : i;
            }).ThenBy(n => n).ToList();
        }

        // ------------------------------------------------------------------ save

        /// <summary>Write the recipe as JSON: Assets/CharacterCreator/Presets/&lt;name&gt;.json in the editor,
        /// persistentDataPath/Presets in a build, or <paramref name="directory"/>. Returns the file path.</summary>
        public string Save(string directory = null)
        {
            if (Recipe == null) return null;
            if (string.IsNullOrWhiteSpace(Recipe.displayName)) Recipe.displayName = "New Character";
            Recipe.id = CreatorCatalog.Slug(Recipe.displayName);
            if (Shapes != null) Recipe.shapes.RemoveAll(s => string.IsNullOrEmpty(s.name) || !Shapes.Has(s.name));
            ClampBodyShapes();          // what is saved is what is shown: a clamp reaches the character too
            ClampBodyInRecipe(Recipe);
            Recipe.shapes = Recipe.shapes.Where(s => !string.IsNullOrEmpty(s.name) && s.value > 0.0005f)
                .Select(s => new ShapeValue { name = s.name, value = (float)Math.Round(Mathf.Clamp01(s.value), 3) }).ToList();
            bool intoAssets = directory == null && Application.isEditor;
            // somebody's likeness from a photo stays in the folder git ignores
            bool likeness = (Recipe.personalFace != null && Recipe.personalFace.Has) || (Recipe.photoSkin != null && Recipe.photoSkin.Has) ||
                (Recipe.photoBeard != null && Recipe.photoBeard.Has);
            string sub = likeness ? "/" + PhotoPresetsFolder : "";
            string dir = directory ?? (Application.isEditor
                ? Path.Combine(Application.dataPath, "CharacterCreator", "Presets") + sub
                : Path.Combine(Application.persistentDataPath, "Presets"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, Recipe.id + ".json");
            File.WriteAllText(path, Recipe.ToJson(true));
#if UNITY_EDITOR
            if (intoAssets)
            {
                string assetPath = PresetsAssetFolder + sub + "/" + Recipe.id + ".json";
                UnityEditor.AssetDatabase.ImportAsset(assetPath, UnityEditor.ImportAssetOptions.ForceUpdate);
            }
#endif
            if (intoAssets || directory == null)
            {
                var saved = Clone(Recipe);
                RefreshPresetList();
                PresetIndex = _presets.FindIndex(p => p.recipe.id == saved.id && p.source == saved.id);
                PresetsChanged?.Invoke();
            }
            MarkClean();
            Debug.Log($"[Creator] saved {path}");
            return path;
        }

        // ------------------------------------------------------------------ expression preview (non-destructive)

        /// <summary>Preview a facial expression (CreatorCatalog.Expressions) on the live character without changing Recipe.shapes.</summary>
        public void SetExpression(string id)
        {
            var prev = CreatorCatalog.ExpressionById(_expressionId);
            var next = CreatorCatalog.ExpressionById(id);
            if (Shapes != null)
                foreach (var (shape, _) in prev.shapes)
                    if (Shapes.Has(shape)) Shapes.Set(shape, GetShape(shape));
            _expressionId = next.id;
            if (_expressionId != "neutral" && IsLipSyncPlaying) StopLipSync(true);
            ApplyPreviewExpression();
            ExpressionChanged?.Invoke();
        }

        public void CycleExpression()
        {
            var all = CreatorCatalog.Expressions;
            int i = Array.FindIndex(all, e => e.id == _expressionId);
            SetExpression(all[(i + 1) % all.Length].id);
        }

        void ApplyPreviewExpression()
        {
            if (Shapes == null || _expressionId == "neutral") return;
            var expr = CreatorCatalog.ExpressionById(_expressionId);
            foreach (var (shape, value) in expr.shapes)
                if (Shapes.Has(shape)) Shapes.Set(shape, Mathf.Clamp01(GetShape(shape) + value));
        }

        // ------------------------------------------------------------------ motion preview

        /// <summary>The moves that can play (a clip that is a Humanoid motion), in the scene's order.</summary>
        public IReadOnlyList<CreatorMotionClip> Motions => motionClips.Where(m => m != null && m.Usable).ToList();
        /// <summary>The move playing ("" = standing still in the creator's pose).</summary>
        public string MotionId => _motionId;
        /// <summary>Playback speed of the move (1 = real time; 0.5 and 0.25 = slow motion, to check cloth and hair).</summary>
        public float MotionSpeed => _motionSpeed;
        /// <summary>Seconds into the playing move's cycle (0 when still).</summary>
        public double MotionTime => _motion.Playing != null ? _motion.Time : 0.0;
        public static readonly float[] MotionSpeeds = { 1f, 0.5f, 0.25f };

        CreatorMotionClip MotionById(string id) => motionClips.FirstOrDefault(m => m != null && m.Usable && m.id == id);

        /// <summary>Play a move on the character ("" or an unknown id = stand still). A view setting, like the expression preview:
        /// nothing goes into the recipe, and a new body or preset keeps moving.</summary>
        public void SetMotion(string id)
        {
            var m = string.IsNullOrEmpty(id) ? null : MotionById(id);
            string next = m != null ? m.id : "";
            if (next == _motionId && (next.Length == 0 || _motion.Target != null)) return;
            _motionId = next;
            if (m == null) _motion.Stop(Character);
            else if (Character != null && !_motion.Play(Character, m))
            {
                _motion.Stop(Character); // Play gave up before letting go of the move playing until now
                _motionId = "";
            }
            _posedTime = MotionTime;
            if (studioCamera != null) studioCamera.FollowMove(MoveHead());
            MotionChanged?.Invoke();
        }

        /// <summary>Where the playing move holds the head on average (character space), null while standing.</summary>
        Vector3? MoveHead() => _motion.TryGetCycleHead(out var head) ? head : (Vector3?)null;

        double _posedTime;   // the move's time the last LateUpdates saw (strand hair, cloth correctives)

        void LateUpdate() => _posedTime = MotionTime;

        /// <summary>Render by hand (PHOTO) with the pose the hair and cloth were last fitted to. Between this frame's Update (a new
        /// pose) and the LateUpdates (hair, cloth), the strand hair would be drawn a frame behind a running head.</summary>
        public void RenderSettled(Action render)
        {
            if (_motion.Playing == null) { render(); return; }
            _motion.PoseAt(_posedTime);
            try { render(); }
            finally { _motion.PoseAt(_motion.Time); }
        }

        /// <summary>Still, then each move in turn.</summary>
        public void CycleMotion()
        {
            var all = Motions;
            if (all.Count == 0) return;
            int i = -1;
            for (int k = 0; k < all.Count; k++) if (all[k].id == _motionId) i = k;
            SetMotion(i + 1 < all.Count ? all[i + 1].id : "");
        }

        /// <summary>1x, 0.5x, 0.25x.</summary>
        public void CycleMotionSpeed() => SetMotionSpeed(MotionSpeeds[(Array.IndexOf(MotionSpeeds, _motionSpeed) + 1) % MotionSpeeds.Length]);

        public void SetMotionSpeed(float speed)
        {
            speed = Mathf.Clamp(speed, 0.05f, 2f);
            if (Mathf.Approximately(speed, _motionSpeed)) return;
            _motionSpeed = speed;
            MotionChanged?.Invoke();
        }

        /// <summary>In the editor, an empty list (a scene built before the motion preview) is read from the Motion folder.</summary>
        public void RefreshMotionClips()
        {
#if UNITY_EDITOR
            if (motionClips.Any(m => m != null && m.Usable)) return;
            motionClips = DefaultMotions.Select(d => new CreatorMotionClip
            {
                id = d.id, label = d.label,
                clip = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(MotionFolder + d.file + ".fbx")
                    .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__")),
            }).Where(m => m.clip != null).ToList();
#endif
        }

        /// <summary>Where the motion clips are (MotionImportPostprocessor.Folder) and which the creator offers: id, label, file name.</summary>
        public const string MotionFolder = "Assets/CharacterCreator/Motion/";
        public static readonly (string id, string label, string file)[] DefaultMotions =
        {
            ("idle", "Idle", "idle"), ("walk", "Walk", "walk_f"), ("jog", "Jog", "run_f"), ("sprint", "Sprint", "sprint_f"),
        };

        // ------------------------------------------------------------------ lip sync test

        public void RefreshLipSyncClips()
        {
#if UNITY_EDITOR
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:LipSyncClip"))
            {
                var clip = UnityEditor.AssetDatabase.LoadAssetAtPath<LipSyncClip>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (clip != null && !lipSyncClips.Contains(clip)) lipSyncClips.Add(clip);
            }
#endif
            lipSyncClips.RemoveAll(c => c == null);
        }

        public bool HasLipSync => lipSyncClips.Any(c => c != null);
        public bool IsLipSyncPlaying => _lipSync != null && _lipSync.IsPlaying;

        /// <summary>The sample line for this body (a line recorded for the same body type when there is one).</summary>
        public LipSyncClip LipSyncClipForBody()
        {
            if (Recipe == null) return null;
            return lipSyncClips.FirstOrDefault(c => c != null && c.bodyType == Recipe.bodyType) ?? lipSyncClips.FirstOrDefault(c => c != null);
        }

        public bool PlayLipSync()
        {
            var clip = LipSyncClipForBody();
            if (clip == null || Character == null) return false;
            if (_expressionId != "neutral") SetExpression("neutral");
            if (_lipSync == null)
            {
                _lipSync = Character.TryGetComponent<LipSyncPlayer>(out var player) ? player : Character.AddComponent<LipSyncPlayer>();
                _lipSync.Finished += OnLipSyncFinished;
            }
            _lipSync.loop = false;
            _lipSync.Play(clip);
            LipSyncStateChanged?.Invoke(true);
            return true;
        }

        public void StopLipSync(bool immediate = false)
        {
            // also while the line eases out or waits for its audio: left running, its last frames and Release put the old
            // character's resting eyes and brows on the next preset
            if (_lipSync == null || !_lipSync.IsBusy) return;
            _lipSync.Stop(immediate);
            LipSyncStateChanged?.Invoke(false);
        }

        void OnLipSyncFinished(LipSyncPlayer player) => LipSyncStateChanged?.Invoke(false);
    }

    /// <summary>Relaxed standing pose through the Humanoid avatar (creator and every pipeline preview): the avatar's own T-pose with the
    /// arms down and the fingers loose, so the legs and feet stand the way they were modelled (zeroed muscles splay and tilt them).
    /// The prefab's Animator has no controller, so the pose stays until something animates the character.</summary>
    public static class CreatorPose
    {
        public static void Relax(GameObject go, float armDown = -0.55f)
        {
            var anim = go.GetComponent<Animator>();
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman) return;
            var keepPos = go.transform.position;
            var keepRot = go.transform.rotation;
            var keepScale = go.transform.localScale;
            ResetToTPose(go, anim.avatar);
            var handler = new HumanPoseHandler(anim.avatar, go.transform);
            var pose = new HumanPose();
            handler.GetHumanPose(ref pose);
            var names = HumanTrait.MuscleName;
            void Set(string muscle, float v)
            {
                int i = Array.IndexOf(names, muscle);
                if (i >= 0 && i < pose.muscles.Length) pose.muscles[i] = v;
            }
            for (int i = 0; i < pose.muscles.Length; i++)
                if (HumanTrait.BoneFromMuscle(i) >= (int)HumanBodyBones.LeftThumbProximal) pose.muscles[i] *= 0.45f; // loose fingers
            foreach (var s in new[] { "Left", "Right" })
            {
                // Natural relaxed clavicle drop (~6 deg) so shoulders slope organically instead of sitting in a horizontal T-pose shelf;
                // compensate Arm Down-Up slightly so total hand-to-hip clearance stays identical for heavy builds and hoodies.
                Set($"{s} Shoulder Down-Up", -0.40f);
                Set($"{s} Arm Down-Up", Mathf.Clamp(armDown + 0.06f, -1f, 1f));
                Set($"{s} Arm Front-Back", 0.16f);
                Set($"{s} Forearm Stretch", 0.86f);
            }
            pose.bodyPosition = new Vector3(0f, pose.bodyPosition.y, 0f); // (the world position would be added to the hips again)
            pose.bodyRotation = Quaternion.identity;
            handler.SetHumanPose(ref pose);
            handler.Dispose();
            go.transform.SetPositionAndRotation(keepPos, keepRot);
            go.transform.localScale = keepScale;
            if (go.TryGetComponent<CharacterRig>(out var rig)) rig.FinishPose();
        }

        /// <summary>Every avatar bone back to the rotation it has in the avatar's T-pose, whatever pose the character is in now.</summary>
        static void ResetToTPose(GameObject go, Avatar avatar)
        {
            var bones = new Dictionary<string, Transform>();
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            foreach (var b in avatar.humanDescription.skeleton)
                if (bones.TryGetValue(b.name, out var t) && t != go.transform)
                {
                    t.localRotation = b.rotation;
                    t.localPosition = b.position;
                }
        }
    }
}
