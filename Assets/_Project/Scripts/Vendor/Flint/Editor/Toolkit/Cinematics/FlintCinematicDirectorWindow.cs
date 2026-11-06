using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Flint.WorldBuilder.Editor
{
    public sealed class FlintCinematicDirectorWindow : EditorWindow
    {
        [SerializeField] private FlintCinematicSequence sequence;
        private float seconds;
        private bool playing;
        private bool thirds = true;
        private double lastTick;
        private Vector2 scroll;
        private string status = string.Empty;
        private MessageType statusType = MessageType.Info;
        private Camera camera;
        private RenderTexture preview;
        private FlintCinematicSceneContext context;
        private bool needsRender = true;
        private bool hasRendered;
        private FlintCinematicSample rendered;
        private string renderError;

        [MenuItem("Tools/Flint/Cinematic Director")]
        public static void Open()
        {
            var window = GetWindow<FlintCinematicDirectorWindow>("Flint Director");
            window.minSize = new Vector2(640f, 600f);
            if (Selection.activeObject is FlintCinematicSequence selected) window.Select(selected);
            window.Show();
        }

        private void OnEnable() { EditorApplication.update += Tick; lastTick = EditorApplication.timeSinceStartup; }
        private void OnDisable() { EditorApplication.update -= Tick; Release(); }
        private void OnSelectionChange()
        {
            if (Selection.activeObject is FlintCinematicSequence selected && sequence != selected) Select(selected);
        }
        // Pick up inspector edits, plan imports, and moved bound actors; the preview re-renders only if the frame changed.
        private void OnInspectorUpdate() { if (sequence != null && !playing) Repaint(); }
        private void Select(FlintCinematicSequence selected)
        {
            Release(); sequence = selected; seconds = 0f; playing = false; status = string.Empty; needsRender = true; Repaint();
        }

        private void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (playing && sequence != null && !EditorApplication.isPlaying)
            {
                seconds = Mathf.Min(seconds + (float)(now - lastTick), FlintCinematicEvaluation.Duration(sequence));
                if (seconds >= FlintCinematicEvaluation.Duration(sequence)) playing = false;
                needsRender = true;
                Repaint();
            }
            lastTick = now;
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Cinematic Director", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var selected = (FlintCinematicSequence)EditorGUILayout.ObjectField("Sequence", sequence, typeof(FlintCinematicSequence), false);
            if (EditorGUI.EndChangeCheck()) Select(selected);
            if (sequence == null) { EditorGUILayout.HelpBox("Select a cinematic sequence, or import a JSON director plan through the Toolkit console.", MessageType.Info); return; }
            EditorGUILayout.LabelField(sequence.dramaticPurpose, EditorStyles.wordWrappedLabel);
            if (EditorApplication.isPlaying)
            {
                playing = false;
                Release();
                EditorGUILayout.HelpBox("Camera preview requires edit mode. Use FlintCinematicPlayer for runtime playback.", MessageType.Info);
                return;
            }
            float duration = FlintCinematicEvaluation.Duration(sequence);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(playing ? "Pause" : "Play", GUILayout.Width(70f)))
            { if (!playing && seconds >= duration) seconds = 0f; playing = !playing; lastTick = EditorApplication.timeSinceStartup; needsRender = true; }
            EditorGUI.BeginChangeCheck();
            seconds = EditorGUILayout.Slider(seconds, 0f, duration);
            thirds = GUILayout.Toggle(thirds, "Thirds", GUILayout.Width(65f));
            if (EditorGUI.EndChangeCheck()) needsRender = true;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Previous Frame")) { seconds = Mathf.Max(0f, seconds - 1f / Mathf.Max(1, sequence.frameRate)); needsRender = true; }
            if (GUILayout.Button("Next Frame")) { seconds = Mathf.Min(duration, seconds + 1f / Mathf.Max(1, sequence.frameRate)); needsRender = true; }
            if (GUILayout.Button("Refresh Scene")) { Release(); needsRender = true; }
            EditorGUILayout.EndHorizontal();

            FlintCinematicSample sample = default;
            string problem = null;
            try
            {
                FlintCinematicAuthoring.RequireValid(sequence);
                if (context == null) context = new FlintCinematicSceneContext(sequence);
                EnsureCamera();
                if (!FlintCinematicEvaluation.TrySample(sequence, seconds, out sample, context.ResolveActor)) problem = "The sequence has no shot to sample.";
            }
            catch (Exception ex) { problem = ex.Message; }
            if (problem != null)
            {
                playing = false;
                EditorGUILayout.HelpBox(problem, MessageType.Warning);
            }
            else
            {
                // IMGUI needs the same controls in its Layout and later events, so everything below is drawn
                // unconditionally; only rendering is limited to Repaint, and its failures surface on the next pass.
                string renderNote = renderError;
                Rect view = GUILayoutUtility.GetAspectRect(sequence.aspectRatio);
                if (Event.current.type == EventType.Repaint)
                {
                    if (needsRender || !hasRendered || !SameFrame(sample, rendered)) RenderPreview(sample);
                    GUI.DrawTexture(view, preview, ScaleMode.ScaleToFit, false);
                    if (sample.fadeOpacity > 0f) EditorGUI.DrawRect(view, new Color(0f, 0f, 0f, sample.fadeOpacity));
                    if (thirds)
                        for (int i = 1; i <= 2; i++)
                        {
                            EditorGUI.DrawRect(new Rect(view.x + view.width * i / 3f, view.y, 1f, view.height), new Color(1f, 1f, 1f, 0.25f));
                            EditorGUI.DrawRect(new Rect(view.x, view.y + view.height * i / 3f, view.width, 1f), new Color(1f, 1f, 1f, 0.25f));
                        }
                }
                if (!string.IsNullOrEmpty(renderNote)) EditorGUILayout.HelpBox(renderNote, MessageType.Warning);
                EditorGUILayout.LabelField($"{seconds:0.00}s / {duration:0.00}s    Frame {Mathf.RoundToInt(seconds * sequence.frameRate)}    {sample.shotId}    FOV {sample.fieldOfView:0.0}°    Focus {sample.focusDistance:0.00}m", EditorStyles.miniLabel);
                EditorGUILayout.HelpBox(DialogueAt(seconds), MessageType.None);
            }
            EditorGUILayout.BeginHorizontal();
            // Commands run after this GUI event so the status message cannot change the control count mid-event.
            if (GUILayout.Button("Audit")) Defer("audit");
            if (GUILayout.Button("Capture Frames")) Defer("frames");
            if (GUILayout.Button("Export IDE Workspace")) Defer("workspace");
            EditorGUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, statusType);
            scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.MinHeight(120f));
            float start = 0f;
            for (int i = 0; i < (sequence.shots?.Count ?? 0); i++)
            {
                FlintCinematicShot shot = sequence.shots[i];
                if (shot == null) continue;
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button($"{i + 1:00}  {start:0.0}s  {shot.label}", GUILayout.Width(250f)))
                { seconds = start; playing = false; needsRender = true; }
                EditorGUILayout.LabelField(shot.intent, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.EndHorizontal();
                start += FlintCinematicEvaluation.ShotDuration(shot);
            }
            EditorGUILayout.EndScrollView();
        }

        private string DialogueAt(float time)
        {
            string lines = string.Join("\n", (sequence.cues ?? Enumerable.Empty<FlintCinematicCue>())
                .Where(cue => cue != null && cue.kind == FlintCinematicCueKind.Dialogue)
                .Where(cue => { float at = FlintCinematicEvaluation.CueTime(sequence, cue); return at >= 0f && at <= time && time < at + cue.durationSeconds; })
                .Select(cue => (string.IsNullOrEmpty(cue.actorId) ? "" : cue.actorId + ": ") + cue.text));
            return lines.Length > 0 ? lines : "No dialogue at this time.";
        }

        private void RenderPreview(FlintCinematicSample sample)
        {
            rendered = sample;
            hasRendered = true;
            needsRender = false;
            try
            {
                // Pose actors for this frame only; AnimationMode and blocking are undone before the next GUI event.
                using (var poses = new FlintCinematicActorPreview(sequence, context, true))
                {
                    poses.Apply(sample.sequenceTime);
                    FlintCinematicEvaluation.Apply(camera, sequence, sample);
                    FlintCinematicRendering.Render(camera, preview);
                }
                renderError = null;
            }
            catch (Exception ex)
            {
                playing = false;
                renderError = "Preview rendering failed: " + ex.Message;
                Repaint();
            }
        }

        private static bool SameFrame(FlintCinematicSample a, FlintCinematicSample b)
        {
            // Time matters too: actors animate and walk even while the camera holds still.
            return a.shotIndex == b.shotIndex && a.position == b.position && a.rotation == b.rotation
                && Mathf.Approximately(a.fieldOfView, b.fieldOfView) && Mathf.Approximately(a.sequenceTime, b.sequenceTime);
        }

        private void Defer(string action)
        {
            EditorApplication.delayCall += () =>
            {
                if (this == null || sequence == null) return;
                Run(action);
                Repaint();
            };
        }

        private void Run(string action)
        {
            try
            {
                string path = AssetDatabase.GetAssetPath(sequence);
                string json = FlintCinematicApi.Execute(action, string.IsNullOrEmpty(path) ? sequence.sequenceId : path);
                if (action == "audit")
                {
                    FlintCinematicAuditReport audit = JsonUtility.FromJson<FlintCinematicAuditReport>(json);
                    status = "Audit " + (audit.passed ? "passed" : "failed") + ": score " + audit.score + " (" + audit.band + "), "
                        + audit.errorCount + " error(s), " + audit.warningCount + " warning(s)."
                        + string.Concat(audit.findings.OrderByDescending(finding => finding.scoreCost).Take(3)
                            .Select(finding => "\n• " + (string.IsNullOrEmpty(finding.shotId) ? "" : finding.shotId + ": ") + finding.detail))
                        + "\nFull report: " + FlintCinematicArtifacts.Root(sequence.sequenceId) + "/audit.md";
                    statusType = audit.passed ? MessageType.Info : MessageType.Warning;
                }
                else
                {
                    FlintCinematicCommandResult result = JsonUtility.FromJson<FlintCinematicCommandResult>(json);
                    status = result.message + (string.IsNullOrEmpty(result.path) ? "" : "\n" + result.path);
                    statusType = MessageType.Info;
                }
                if (action == "workspace" || action == "frames")
                    EditorUtility.RevealInFinder(FlintToolkitPaths.ProjectPath(FlintCinematicArtifacts.Root(sequence.sequenceId)));
            }
            catch (Exception ex) { status = ex.Message; statusType = MessageType.Warning; }
        }

        private void EnsureCamera()
        {
            Vector2Int size = FlintCinematicRendering.FrameSize(sequence.aspectRatio);
            if (camera == null)
            {
                var go = new GameObject("FlintDirectorPreviewCamera") { hideFlags = HideFlags.HideAndDontSave };
                camera = go.AddComponent<Camera>(); camera.enabled = false;
            }
            if (preview != null && preview.height == size.y && preview.width == size.x) return;
            if (preview != null) { preview.Release(); DestroyImmediate(preview); }
            preview = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.HideAndDontSave };
            needsRender = true;
        }

        private void Release()
        {
            if (camera != null) { camera.targetTexture = null; DestroyImmediate(camera.gameObject); camera = null; }
            if (preview != null) { preview.Release(); DestroyImmediate(preview); preview = null; }
            context?.Dispose(); context = null;
            hasRendered = false;
            renderError = null;
        }
    }
}
