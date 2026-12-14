using System;
using System.IO;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Unity Editor dialog for Headshot-style photo matching (<c>tools/photo_match/photo_match.py</c>):
    /// pick a front face photo (plus an optional angled photo for extra depth), choose Male/Female and Full vs Fast mode,
    /// run offline on CPU + Blender without freezing Unity, and load the resulting character straight into the creator.
    /// </summary>
    public class PhotoMatchWindow : EditorWindow
    {
        static readonly string[] AncestryIds = { "auto", "black", "south_asian", "east_asian" };
        static readonly string[] AncestryLabels = { "Auto", "Black features", "South Asian / Middle Eastern", "East Asian" };
        static readonly string[] BodyLabels = { "Male", "Female" };
        static readonly string[] ModeLabels =
        {
            "Full Headshot (3D Shape + Skin + Beard, ~1-2 min)",
            "Fast Sliders Only (~5 sec)",
        };

        string _photoPath = "";
        string _morePath = "";
        string _displayName = "";
        int _bodyIdx;
        bool _fullHeadshot = true;
        int _styleIdx;                       // art style of the result (SlopCreator.Characters.ArtStyles.All)
        int _ancestryIdx;
        bool _overrideTone;
        float _tone = 0.65f;

        Texture2D _photoThumb;
        CharacterCreatorController.PhotoMatchJob _job;
        string _lastError;
        string _doneReport, _doneOverlay, _doneAsset;
        Action<string, string> _onCompleted;
        double _nextRepaintAt;

        [MenuItem("Slop Creator/Match Character from Photo...", priority = 16)]
        public static void ShowMenu() => Open("Male", null);

        public static void Open(string bodyType, Action<string, string> onCompleted)
        {
            var win = GetWindow<PhotoMatchWindow>(true, "Match Character from Photo", true);
            win.minSize = new Vector2(520f, 520f);
            win.maxSize = new Vector2(680f, 700f);
            if (win._job == null || win._job.isDone)
                win._bodyIdx = bodyType == "Female" ? 1 : 0;
            win._onCompleted = onCompleted;
            win.ShowUtility();
        }

        void OnDisable() => ClearThumb();

        void OnDestroy()
        {
            if (_job != null && !_job.isDone)
            {
                try { _job.cancel?.Invoke(); } catch { }
                _job = null;
            }
            ClearThumb();
        }

        void ClearThumb()
        {
            if (_photoThumb != null)
            {
                DestroyImmediate(_photoThumb);
                _photoThumb = null;
            }
        }

        void LoadThumb(string path)
        {
            ClearThumb();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            _photoThumb = EditorPhotoMatch.LoadPreviewThumbnail(path, 512, out var err);
            if (!string.IsNullOrEmpty(err)) _lastError = err;
            else _lastError = null;
        }

        void Update()
        {
            if (_job == null) return;
            if (!_job.isDone)
            {
                // Throttle UI repaint (~6 Hz) so IMGUI doesn't burn CPU/GPU while Blender is rendering.
                if (EditorApplication.timeSinceStartup >= _nextRepaintAt)
                {
                    _nextRepaintAt = EditorApplication.timeSinceStartup + 0.15;
                    Repaint();
                }
                return;
            }
            var finished = _job;
            _job = null;
            if (!string.IsNullOrEmpty(finished.error))
            {
                _lastError = finished.error;
            }
            else
            {
                _lastError = null;
                _doneAsset = finished.presetAssetPath;
                _doneReport = finished.reportPath;
                _doneOverlay = finished.overlayPath;
                try { _onCompleted?.Invoke(finished.recipeId, finished.presetAssetPath); }
                catch (Exception e) { Debug.LogException(e); }
            }
            Repaint();
        }

        void OnGUI()
        {
            GUILayout.Space(8f);
            EditorGUILayout.LabelField("HEADSHOT / PHOTO MATCH", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Generates a character from a face photo offline on your PC (MediaPipe + Blender). Photos never leave your machine.\n" +
                "Best results: front-facing neutral photo at arm's length in even lighting.",
                MessageType.Info);

            bool running = _job != null && !_job.isDone;
            EditorGUI.BeginDisabledGroup(running);

            EditorGUILayout.BeginHorizontal();
            var thumbRect = GUILayoutUtility.GetRect(136f, 168f, GUILayout.Width(136f), GUILayout.Height(168f));
            EditorGUI.DrawRect(thumbRect, new Color(0.12f, 0.125f, 0.14f));
            if (_photoThumb != null)
                GUI.DrawTexture(thumbRect, _photoThumb, ScaleMode.ScaleToFit);
            else
                GUI.Label(thumbRect, "No photo\nselected", EditorStyles.centeredGreyMiniLabel);

            EditorGUILayout.BeginVertical();
            EditorGUILayout.LabelField("Front Photo *", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            // typed or pasted paths count too (the field's value used to be thrown away, so they snapped back)
            string typed = EditorGUILayout.TextField(_photoPath).Trim().Trim('"');
            if (typed != _photoPath)
            {
                _photoPath = typed;
                if (File.Exists(typed)) LoadThumb(typed);
                else ClearThumb();
            }
            if (GUILayout.Button("Browse...", GUILayout.Width(76f)))
            {
                var p = EditorPhotoMatch.PickImageFile("Select Front Face Photo");
                if (!string.IsNullOrEmpty(p))
                {
                    _photoPath = p;
                    if (string.IsNullOrWhiteSpace(_displayName))
                        _displayName = Path.GetFileNameWithoutExtension(p).Replace('_', ' ').Replace('-', ' ');
                    LoadThumb(p);
                }
            }
            EditorGUILayout.EndHorizontal();

            GUILayout.Space(6f);
            EditorGUILayout.LabelField("Angled Photo (optional, adds 3D depth)", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            _morePath = EditorGUILayout.TextField(_morePath).Trim().Trim('"');
            if (GUILayout.Button("Add...", GUILayout.Width(54f)))
            {
                var p = EditorPhotoMatch.PickImageFile("Select Angled Face Photo (25-45 deg)");
                if (!string.IsNullOrEmpty(p)) _morePath = p;
            }
            if (!string.IsNullOrEmpty(_morePath) && GUILayout.Button("X", GUILayout.Width(22f))) _morePath = "";
            EditorGUILayout.EndHorizontal();

            GUILayout.Space(8f);
            _displayName = EditorGUILayout.TextField("Character Name", _displayName);
            _bodyIdx = EditorGUILayout.Popup("Body", _bodyIdx, BodyLabels);
            _styleIdx = EditorGUILayout.Popup(new GUIContent("Style", "Same fit, drawn realistic or anime"), _styleIdx, new[] { "Realistic", "Anime" });
            _ancestryIdx = EditorGUILayout.Popup("Ancestry Hint", _ancestryIdx, AncestryLabels);
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();

            GUILayout.Space(8f);
            EditorGUILayout.LabelField("MODE", EditorStyles.boldLabel);
            _fullHeadshot = GUILayout.SelectionGrid(_fullHeadshot ? 0 : 1, ModeLabels, 2) == 0;

            GUILayout.Space(4f);
            _overrideTone = EditorGUILayout.Toggle("Override Skin Tone", _overrideTone);
            if (_overrideTone)
                _tone = EditorGUILayout.Slider("Skin Tone (fair - deep)", _tone, 0f, 1f);

            EditorGUI.EndDisabledGroup();

            GUILayout.Space(10f);
            if (running)
            {
                EditorGUILayout.HelpBox(_job.status, MessageType.None);
                var r = GUILayoutUtility.GetRect(100f, 20f);
                EditorGUI.ProgressBar(r, (float)(EditorApplication.timeSinceStartup * 0.25 % 1.0), _job.status);
                GUILayout.Space(6f);
                if (GUILayout.Button("Cancel Photo Match", GUILayout.Height(28f)))
                    _job.cancel?.Invoke();
            }
            else
            {
                if (!string.IsNullOrEmpty(_lastError))
                    EditorGUILayout.HelpBox(_lastError, MessageType.Error);
                else if (!string.IsNullOrEmpty(_doneAsset))
                {
                    EditorGUILayout.HelpBox($"Installed preset: {_doneAsset}", MessageType.Info);
                    EditorGUILayout.BeginHorizontal();
                    if (!string.IsNullOrEmpty(_doneOverlay) && File.Exists(_doneOverlay) && GUILayout.Button("Open Fit Overlay Image"))
                        Application.OpenURL("file:///" + _doneOverlay.Replace('\\', '/'));
                    if (!string.IsNullOrEmpty(_doneReport) && File.Exists(_doneReport) && GUILayout.Button("Open Report"))
                        Application.OpenURL("file:///" + _doneReport.Replace('\\', '/'));
                    EditorGUILayout.EndHorizontal();
                }

                GUILayout.FlexibleSpace();
                bool canRun = !EditorPhotoMatch.IsJobRunning && !string.IsNullOrEmpty(_photoPath) && File.Exists(_photoPath);
                EditorGUI.BeginDisabledGroup(!canRun);
                var prevBg = GUI.backgroundColor;
                GUI.backgroundColor = new Color(0.95f, 0.72f, 0.2f);
                if (GUILayout.Button("Match Character from Photo", GUILayout.Height(34f)))
                    StartRun();
                GUI.backgroundColor = prevBg;
                EditorGUI.EndDisabledGroup();
            }
            GUILayout.Space(6f);
        }

        void StartRun()
        {
            _lastError = null;
            _doneAsset = _doneReport = _doneOverlay = null;
            _job = EditorPhotoMatch.StartJob(new CharacterCreatorController.PhotoMatchRequest
            {
                photoPath = _photoPath,
                morePhotoPath = _morePath,
                bodyType = _bodyIdx == 1 ? "Female" : "Male",
                displayName = _displayName,
                ancestry = AncestryIds[Mathf.Clamp(_ancestryIdx, 0, AncestryIds.Length - 1)],
                skinToneOverride = _overrideTone ? _tone : (float?)null,
                personalFace = _fullHeadshot,
                style = SlopCreator.Characters.ArtStyles.All[Mathf.Clamp(_styleIdx, 0, 1)],
            });
            _nextRepaintAt = 0;
        }
    }
}
