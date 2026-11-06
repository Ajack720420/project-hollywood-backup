using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Flint.WorldBuilder;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Flint.WorldBuilder.Editor
{
    [Serializable]
    internal sealed class FlintCinematicCommandResult
    {
        public bool ok;
        public string status;
        public string sequenceId;
        public string message;
        public string path;
        public List<string> sequences = new List<string>();
        public List<string> artifacts = new List<string>();
    }

    [Serializable]
    internal sealed class FlintCinematicPolishChange
    {
        public string shotId;
        public string field;
        public string before;
        public string after;
        public string reason;
    }

    [Serializable]
    internal sealed class FlintCinematicPolishReport
    {
        public string schema = "flint-cinematic-polish.v1";
        public string sequenceId;
        public bool applied;
        public int changeCount;
        public List<FlintCinematicPolishChange> changes = new List<FlintCinematicPolishChange>();
    }

    internal static class FlintCinematicResolver
    {
        internal static FlintCinematicSequence Resolve(string idOrPath)
        {
            if (string.IsNullOrWhiteSpace(idOrPath)) throw new ArgumentException("A cinematic id or asset path is required.");
            if (idOrPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
            {
                FlintCinematicSequence direct = AssetDatabase.LoadAssetAtPath<FlintCinematicSequence>(idOrPath.Replace('\\', '/'));
                if (direct == null) throw new FileNotFoundException("Cinematic asset was not found.", idOrPath);
                return direct;
            }
            var matches = new List<FlintCinematicSequence>();
            foreach (string guid in AssetDatabase.FindAssets("t:FlintCinematicSequence"))
            {
                FlintCinematicSequence sequence = AssetDatabase.LoadAssetAtPath<FlintCinematicSequence>(AssetDatabase.GUIDToAssetPath(guid));
                if (sequence != null && string.Equals(sequence.sequenceId, idOrPath, StringComparison.OrdinalIgnoreCase)) matches.Add(sequence);
            }
            if (matches.Count > 1) throw new InvalidOperationException("Cinematic id '" + idOrPath + "' matches multiple assets. Use the full asset path.");
            if (matches.Count == 1) return matches[0];
            foreach (string guid in AssetDatabase.FindAssets("t:FlintCinematicAdapter"))
            {
                FlintCinematicAdapter adapter = AssetDatabase.LoadAssetAtPath<FlintCinematicAdapter>(AssetDatabase.GUIDToAssetPath(guid));
                string error = string.Empty;
                if (adapter != null && adapter.TryCreateSequence(idOrPath, out FlintCinematicSequence sequence, out error)) return sequence;
                if (!string.IsNullOrEmpty(error)) Debug.LogWarning("Flint cinematic adapter: " + error);
            }
            throw new FileNotFoundException("No Flint cinematic matched '" + idOrPath + "'.");
        }

        internal static List<string> List()
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string guid in AssetDatabase.FindAssets("t:FlintCinematicSequence"))
            {
                FlintCinematicSequence sequence = AssetDatabase.LoadAssetAtPath<FlintCinematicSequence>(AssetDatabase.GUIDToAssetPath(guid));
                if (sequence != null && !string.IsNullOrEmpty(sequence.sequenceId)) ids.Add(sequence.sequenceId);
            }
            foreach (string guid in AssetDatabase.FindAssets("t:FlintCinematicAdapter"))
            {
                FlintCinematicAdapter adapter = AssetDatabase.LoadAssetAtPath<FlintCinematicAdapter>(AssetDatabase.GUIDToAssetPath(guid));
                if (adapter == null) continue;
                foreach (string id in adapter.ListSequenceIds() ?? Array.Empty<string>()) if (!string.IsNullOrEmpty(id)) ids.Add(id);
            }
            return ids.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    [Serializable]
    internal sealed class FlintCinematicFrame
    {
        public string path;
        public FlintCinematicSample sample;
        // Viewport x/y and camera depth (z) of the shot's aim point, the eyeline for character coverage.
        public Vector3 subjectViewport;
        public bool subjectInFrame;
        public string sheet;
        public int row;
        public int column;
    }

    [Serializable]
    internal sealed class FlintCinematicFrameManifest
    {
        public string schema = "flint-cinematic-frames.v1";
        public string sequenceId;
        public int width;
        public int height;
        public List<string> sheets = new List<string>();
        public List<FlintCinematicFrame> frames = new List<FlintCinematicFrame>();
    }

    [Serializable]
    internal sealed class FlintCinematicReviewResult
    {
        public string schema = "flint-cinematic-review.v1";
        // ok: the pipeline ran; passed: the audit gate passed.
        public bool ok;
        public bool passed;
        public string status;
        public string sequenceId;
        public string planPath;
        public string assetPath;
        public int score;
        public string band;
        public int errorCount;
        public int warningCount;
        public string framesSkipped;
        public string next;
        public List<FlintCinematicValidationIssue> errors = new List<FlintCinematicValidationIssue>();
        public List<FlintCinematicFinding> findings = new List<FlintCinematicFinding>();
        public List<string> artifacts = new List<string>();
    }

    public static class FlintCinematicApi
    {
        private static readonly Regex FrameFileName = new Regex(@"^(\d{3}-[\w-]+-\d{2}|contact-sheet(-\d{2})?)\.png$", RegexOptions.CultureInvariant);

        public static string Execute(params string[] args)
        {
            if (args == null || args.Length == 0 || args[0].Equals("help", StringComparison.OrdinalIgnoreCase)) return Help();
            string action = args[0].ToLowerInvariant();
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Cinematic authoring commands require edit mode.");
            if (action == "schema") return FlintCinematicAuthoring.Schema(args.Length > 1 ? args[1] : string.Empty);
            if (action == "brief-template") return FlintCinematicAuthoring.BriefTemplate(args.Length > 1 ? args[1] : string.Empty);
            if (action == "direct")
            {
                if (args.Length < 2 || args.Length > 3) throw new ArgumentException("cinematic direct <brief.json> [plan.json]");
                return FlintCinematicAuthoring.Direct(args[1], args.Length > 2 ? args[2] : string.Empty);
            }
            if (action == "validate-brief")
            {
                if (args.Length != 2) throw new ArgumentException("cinematic validate-brief <brief.json>");
                return FlintCinematicAuthoring.ValidateBrief(args[1]);
            }
            if (action == "review")
            {
                if (args.Length < 3 || args.Length > 4) throw new ArgumentException("cinematic review <brief.json|plan.json> <Assets/path.asset> [samples-per-shot:0-9]");
                int reviewSamples = 3;
                if (args.Length > 3 && (!int.TryParse(args[3], out reviewSamples) || reviewSamples < 0 || reviewSamples > 9))
                    throw new ArgumentException("Review samples per shot must be 0–9 (0 skips frame capture).");
                return Review(args[1], args[2], reviewSamples);
            }
            if (action == "validate-json")
            {
                if (args.Length != 2) throw new ArgumentException("cinematic validate-json <plan.json>");
                return FlintCinematicAuthoring.ValidateJson(args[1]);
            }
            if (action == "import")
            {
                if (args.Length != 3) throw new ArgumentException("cinematic import <plan.json> <Assets/path.asset>");
                return FlintCinematicAuthoring.Import(args[1], args[2]);
            }
            if (action == "list") return JsonUtility.ToJson(new FlintCinematicCommandResult
                { ok = true, status = "ok", message = "Available cinematic ids.", sequences = FlintCinematicResolver.List() }, true);
            if (action == "template") return CreateTemplate(args.Length > 1 ? args[1] : "Assets/FlintGenerated/Cinematics/FlintCinematic.asset");
            if (action == "animations" && args.Length > 1 && args[1].Equals("scene", StringComparison.OrdinalIgnoreCase))
            {
                if (args.Length > 3) throw new ArgumentException("cinematic animations scene [Assets/Scene.unity]");
                return FlintCinematicAuthoring.WriteSceneAnimations(args.Length > 2 ? args[2] : string.Empty);
            }
            if (args.Length < 2) throw new ArgumentException("cinematic " + action + " requires a sequence id or asset path.");
            FlintCinematicSequence sequence = FlintCinematicResolver.Resolve(args[1]);
            switch (action)
            {
                case "inspect": return JsonUtility.ToJson(sequence, true);
                case "validate":
                case "audit": return JsonUtility.ToJson(FlintCinematicAudit.Run(sequence), true);
                case "storyboard": return Storyboard(sequence);
                case "frames":
                    int samples = 3;
                    if (args.Length > 2 && (!int.TryParse(args[2], out samples) || samples < 1 || samples > 9))
                        throw new ArgumentException("Frame samples per shot must be 1–9.");
                    return RenderFrames(sequence, samples);
                case "timeline": return FlintCinematicAuthoring.Timeline(sequence);
                case "animations":
                    string animationsPath = FlintCinematicAuthoring.WriteAnimations(sequence);
                    return JsonUtility.ToJson(new FlintCinematicCommandResult { ok = true, status = "created", sequenceId = sequence.sequenceId,
                        path = animationsPath, message = "Animator states, clip lengths, loops, root-motion speeds, events, and parameters for each actor.",
                        artifacts = new List<string> { animationsPath, Path.ChangeExtension(animationsPath, ".json") } }, true);
                case "report":
                    FlintCinematicAuditReport reportAudit = FlintCinematicAudit.Run(sequence);
                    string reportPath = FlintCinematicAuthoring.WriteShotReport(sequence, reportAudit);
                    return JsonUtility.ToJson(new FlintCinematicCommandResult { ok = true, status = "created", sequenceId = sequence.sequenceId,
                        path = reportPath, message = "Shot report written: lens, distance, angle, movement, screen positions, cues, and audit findings per shot.",
                        artifacts = new List<string> { reportPath, Path.ChangeExtension(reportPath, ".json") } }, true);
                case "workspace": return FlintCinematicAuthoring.Workspace(sequence);
                case "sample":
                    if (args.Length != 3) throw new ArgumentException("cinematic sample <id|asset> <seconds>");
                    return FlintCinematicAuthoring.Sample(sequence, args[2]);
                case "polish": return JsonUtility.ToJson(Polish(sequence,
                    args.Length > 2 && args[2].Equals("confirm", StringComparison.OrdinalIgnoreCase)), true);
                case "finish": return Finish(sequence);
                case "export": return FlintCinematicAuthoring.Export(sequence, args.Length > 2 ? args[2] : string.Empty);
                default: throw new ArgumentException("Unknown cinematic action '" + action + "'.");
            }
        }

        private static string CreateTemplate(string path)
        {
            path = FlintToolkitPaths.ToProjectRelative(Path.GetFullPath(Path.Combine(FlintToolkitPaths.ProjectRoot(), path.Replace('\\', '/'))));
            if (!path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) || !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Cinematic template path must be Assets/.../*.asset.");
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null) throw new IOException("An asset already exists at " + path);
            EnsureAssetFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            FlintCinematicSequence sequence = ScriptableObject.CreateInstance<FlintCinematicSequence>();
            sequence.sequenceId = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            sequence.displayName = Path.GetFileNameWithoutExtension(path);
            sequence.dramaticPurpose = "Establish the situation, reveal the change, and return control on a clear dramatic beat.";
            sequence.shots.Add(Shot("establish", FlintCinematicShotSize.Wide, 3.5f,
                new Vector3(-8f, 4f, -10f), new Vector3(12f, 0f, 0f), new Vector3(0f, 1.8f, 0f)));
            sequence.shots.Add(Shot("reveal", FlintCinematicShotSize.Medium, 3f,
                new Vector3(-4f, 2.2f, -5f), new Vector3(8f, 25f, 0f), new Vector3(0f, 1.8f, 0f)));
            sequence.shots.Add(Shot("reaction", FlintCinematicShotSize.CloseUp, 2.5f,
                new Vector3(1.2f, 1.8f, -2.4f), new Vector3(2f, -25f, 0f), new Vector3(0f, 1.8f, 0f)));
            AssetDatabase.CreateAsset(sequence, path);
            AssetDatabase.SaveAssets();
            return JsonUtility.ToJson(new FlintCinematicCommandResult
            {
                ok = true, status = "created", sequenceId = sequence.sequenceId, path = path,
                message = "Cinematic template created. Position cameras/subjects in the target scene, then audit."
            }, true);
        }

        private static FlintCinematicShot Shot(string id, FlintCinematicShotSize size, float duration,
            Vector3 position, Vector3 euler, Vector3 subject)
        {
            return new FlintCinematicShot
            {
                id = id, label = id, shotSize = size, durationSeconds = duration,
                cameraStartPosition = position, cameraEndPosition = position,
                cameraStartEuler = euler, cameraEndEuler = euler,
                subjectPosition = subject, transition = id == "establish" ? FlintCinematicTransition.FadeToBlack : FlintCinematicTransition.Cut
            };
        }

        private static FlintCinematicPolishReport Polish(FlintCinematicSequence sequence, bool apply)
        {
            FlintCinematicAuthoring.RequireValid(sequence);
            var report = new FlintCinematicPolishReport { sequenceId = sequence.sequenceId, applied = apply };
            if (apply) Undo.RecordObject(sequence, "Polish Flint Cinematic");
            for (int i = 0; i < (sequence.shots?.Count ?? 0); i++)
            {
                FlintCinematicShot shot = sequence.shots[i];
                if (shot == null) continue;
                float dialogueSeconds = FlintCinematicDirector.ReadingSeconds(shot.dialogue);
                float duration = Mathf.Max(shot.durationSeconds, shot.shotSize == FlintCinematicShotSize.Insert ? 0.1f : 0.75f);
                duration = Mathf.Max(duration, dialogueSeconds > 0f ? dialogueSeconds + 0.65f : 0f);
                if (!Mathf.Approximately(duration, shot.durationSeconds))
                {
                    report.changes.Add(new FlintCinematicPolishChange
                    {
                        shotId = shot.id, field = "durationSeconds", before = shot.durationSeconds.ToString("0.###"),
                        after = duration.ToString("0.###"), reason = "Preserve dialogue reading time and deliberate long takes while keeping coverage readable."
                    });
                    if (apply) shot.durationSeconds = duration;
                }
                if (shot.ease == FlintCinematicEase.Linear && Vector3.Distance(shot.cameraStartPosition, shot.cameraEndPosition) > 0.5f)
                {
                    report.changes.Add(new FlintCinematicPolishChange
                    {
                        shotId = shot.id, field = "ease", before = "Linear", after = "EaseInOut",
                        reason = "Prevent abrupt starts and stops on motivated camera moves."
                    });
                    if (apply) shot.ease = FlintCinematicEase.EaseInOut;
                }
            }
            report.changeCount = report.changes.Count;
            if (apply && report.changeCount > 0) { EditorUtility.SetDirty(sequence); AssetDatabase.SaveAssets(); }
            string root = FlintCinematicArtifacts.Root(sequence.sequenceId);
            FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(root + "/polish.json"), JsonUtility.ToJson(report, true));
            return report;
        }

        private static string Storyboard(FlintCinematicSequence sequence)
        {
            FlintCinematicAuthoring.RequireValid(sequence);
            FlintCinematicAuditReport audit = FlintCinematicAudit.Run(sequence, false);
            int cardWidth = 360;
            int cardHeight = 240;
            int columns = 3;
            int rows = Mathf.Max(1, Mathf.CeilToInt(audit.shots.Count / (float)columns));
            var svg = new StringBuilder();
            svg.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"").Append(columns * cardWidth)
                .Append("\" height=\"").Append(rows * cardHeight).Append("\" viewBox=\"0 0 ")
                .Append(columns * cardWidth).Append(' ').Append(rows * cardHeight).AppendLine("\">");
            svg.AppendLine("<rect width=\"100%\" height=\"100%\" fill=\"#11151b\"/>");
            for (int i = 0; i < audit.shots.Count; i++)
            {
                FlintCinematicShotMetrics shot = audit.shots[i];
                int x = i % columns * cardWidth;
                int y = i / columns * cardHeight;
                float subjectX = x + 20 + Mathf.Clamp01(shot.subjectViewportX) * (cardWidth - 40);
                float subjectY = y + 35 + (1f - Mathf.Clamp01(shot.subjectViewportY)) * 155f;
                svg.Append("<rect x=\"").Append(x + 10).Append("\" y=\"").Append(y + 10)
                    .Append("\" width=\"").Append(cardWidth - 20).Append("\" height=\"190\" rx=\"8\" fill=\"#202834\" stroke=\"#5e7188\"/>");
                svg.Append("<circle cx=\"").Append(subjectX.ToString("0.0", CultureInfo.InvariantCulture)).Append("\" cy=\"").Append(subjectY.ToString("0.0", CultureInfo.InvariantCulture))
                    .Append("\" r=\"").Append(Mathf.Clamp(shot.subjectCoverage * 45f, 5f, 55f).ToString("0.0", CultureInfo.InvariantCulture))
                    .Append("\" fill=\"#efb65b\" opacity=\"0.9\"/>");
                svg.Append("<text x=\"").Append(x + 20).Append("\" y=\"").Append(y + 220)
                    .Append("\" fill=\"#e7edf5\" font-family=\"sans-serif\" font-size=\"15\">")
                    .Append(EscapeXml((i + 1) + ". " + shot.shotId + " — " + shot.durationSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s"))
                    .AppendLine("</text>");
            }
            svg.AppendLine("</svg>");
            string relative = FlintCinematicArtifacts.Root(sequence.sequenceId) + "/storyboard.svg";
            FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(relative), svg.ToString());
            return JsonUtility.ToJson(new FlintCinematicCommandResult
            {
                ok = true, status = "created", sequenceId = sequence.sequenceId, path = relative,
                message = "Storyboard generated from audited framing.", artifacts = new List<string> { relative }
            }, true);
        }

        private static string RenderFrames(FlintCinematicSequence sequence, int samplesPerShot) =>
            JsonUtility.ToJson(CaptureFrames(sequence, samplesPerShot), true);

        internal static FlintCinematicCommandResult CaptureFrames(FlintCinematicSequence sequence, int samplesPerShot)
        {
            FlintCinematicAuthoring.RequireValid(sequence);
            using (var context = new FlintCinematicSceneContext(sequence))
            {
                var result = new FlintCinematicCommandResult
                    { ok = true, status = "created", sequenceId = sequence.sequenceId, message = "Camera samples, frame manifest, and contact sheet rendered against current scene state." };
                string relativeRoot = FlintCinematicArtifacts.Root(sequence.sequenceId) + "/frames";
                string absoluteRoot = FlintToolkitPaths.ProjectPath(relativeRoot);
                Directory.CreateDirectory(absoluteRoot);
                Vector2Int size = FlintCinematicRendering.FrameSize(sequence.aspectRatio);
                int width = size.x;
                int height = size.y;
                var manifest = new FlintCinematicFrameManifest { sequenceId = sequence.sequenceId, width = width, height = height };
                var cameraObject = new GameObject("FlintCinematicFrameCamera") { hideFlags = HideFlags.HideAndDontSave };
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                FlintCinematicActorPreview poses = null;
                var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
                // One labelled contact sheet (split only when very long) lets an agent review every sample in one image.
                int tileHeight = FlintCinematicContactSheet.TileHeight(sequence.aspectRatio);
                int rowsPerSheet = FlintCinematicContactSheet.RowsPerSheet(tileHeight);
                int sheetCount = Mathf.Max(1, Mathf.CeilToInt(sequence.shots.Count / (float)rowsPerSheet));
                int sheetWidth = FlintCinematicContactSheet.SheetWidth(samplesPerShot);
                var sheets = new Color32[sheetCount][];
                var sheetHeights = new int[sheetCount];
                var sheetNames = new string[sheetCount];
                for (int s = 0; s < sheetCount; s++)
                {
                    int rows = Mathf.Min(rowsPerSheet, sequence.shots.Count - s * rowsPerSheet);
                    sheetHeights[s] = FlintCinematicContactSheet.SheetHeight(rows, tileHeight);
                    sheets[s] = new Color32[sheetWidth * sheetHeights[s]];
                    sheetNames[s] = sheetCount == 1 ? "contact-sheet.png" : "contact-sheet-" + (s + 1).ToString("D2") + ".png";
                }
                var html = new StringBuilder("<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>Flint Cinematic Frames</title><style>body{background:#11151b;color:#e7edf5;font:15px system-ui;margin:24px}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(280px,1fr));gap:20px}figure{margin:0}img{width:100%}figcaption{padding:8px 0}p{color:#adbacb}</style><h1>");
                html.Append(EscapeXml(sequence.displayName)).Append("</h1><p>").Append(EscapeXml(sequence.dramaticPurpose))
                    .Append("</p><p>Camera samples against current scene state. Actor animation, audio, and gameplay events are not simulated.</p><main>");
                try
                {
                    // Frames show actors on their blocking marks, posed by the clip their latest Animation cue plays.
                    poses = new FlintCinematicActorPreview(sequence, context, true);
                    float start = 0f;
                    for (int i = 0; i < sequence.shots.Count; i++)
                    {
                        FlintCinematicShot shot = sequence.shots[i];
                        for (int j = 0; j < samplesPerShot; j++)
                        {
                            float fraction = samplesPerShot == 1 ? 0.5f : j / (float)(samplesPerShot - 1);
                            float local = shot.durationSeconds * fraction;
                            if (fraction == 1f && i < sequence.shots.Count - 1)
                                local -= Mathf.Min(0.5f / sequence.frameRate, shot.durationSeconds * 0.01f);
                            poses.Apply(start + local);
                            FlintCinematicSample sample = FlintCinematicEvaluation.EvaluateShot(sequence, i, local, start + local, context.ResolveActor);
                            FlintCinematicEvaluation.Apply(camera, sequence, sample);
                            FlintCinematicRendering.Render(camera, target);
                            FlintCinematicRendering.ReadPixels(target, texture, sample.fadeOpacity);
                            string name = (i + 1).ToString("D3") + "-" + SafeName(shot.id) + "-" + (j + 1).ToString("D2") + ".png";
                            File.WriteAllBytes(Path.Combine(absoluteRoot, name), texture.EncodeToPNG());
                            string relative = relativeRoot + "/" + name;
                            int sheet = i / rowsPerSheet, row = i % rowsPerSheet;
                            FlintCinematicContactSheet.PlaceFrame(texture.GetPixels32(), width, height, sheets[sheet], sheetWidth, sheetHeights[sheet], j, row, tileHeight);
                            FlintCinematicContactSheet.Label(sheets[sheet], sheetWidth, sheetHeights[sheet], j, row, tileHeight,
                                (i + 1) + "." + (j + 1) + " " + sample.sequenceTime.ToString("0.00", CultureInfo.InvariantCulture) + "s");
                            Vector3 aim = FlintCinematicReport.Viewport(sample, sequence.aspectRatio,
                                sample.subjectPosition + Vector3.up * sample.subjectHeight * shot.aimHeightNormalized);
                            manifest.frames.Add(new FlintCinematicFrame { path = relative, sample = sample, subjectViewport = aim,
                                subjectInFrame = aim.z > 0f && aim.x >= 0f && aim.x <= 1f && aim.y >= 0f && aim.y <= 1f,
                                sheet = relativeRoot + "/" + sheetNames[sheet], row = row, column = j });
                            result.artifacts.Add(relative);
                            html.Append("<figure><img loading=\"lazy\" src=\"").Append(EscapeXml(name)).Append("\" alt=\"")
                                .Append(EscapeXml(shot.label)).Append("\"><figcaption>").Append(EscapeXml(shot.id))
                                .Append(" · ").Append(sample.sequenceTime.ToString("0.00", CultureInfo.InvariantCulture))
                                .Append("s<br>").Append(EscapeXml(shot.intent)).Append("</figcaption></figure>");
                        }
                        start += shot.durationSeconds;
                    }
                }
                finally
                {
                    poses?.Dispose();
                    camera.targetTexture = null;
                    target.Release();
                    UnityEngine.Object.DestroyImmediate(target);
                    UnityEngine.Object.DestroyImmediate(texture);
                    UnityEngine.Object.DestroyImmediate(cameraObject);
                }
                for (int s = 0; s < sheetCount; s++)
                {
                    var sheetTexture = new Texture2D(sheetWidth, sheetHeights[s], TextureFormat.RGBA32, false);
                    try
                    {
                        sheetTexture.SetPixels32(sheets[s]);
                        sheetTexture.Apply();
                        File.WriteAllBytes(Path.Combine(absoluteRoot, sheetNames[s]), sheetTexture.EncodeToPNG());
                    }
                    finally { UnityEngine.Object.DestroyImmediate(sheetTexture); }
                    manifest.sheets.Add(relativeRoot + "/" + sheetNames[s]);
                    result.artifacts.Insert(s, relativeRoot + "/" + sheetNames[s]);
                }
                html.Append("</main><h2>Contact sheet</h2><p>Rows are shots; columns are samples. Labels read shot.sample and sequence seconds.</p>");
                foreach (string sheetName in sheetNames) html.Append("<p><img src=\"").Append(EscapeXml(sheetName)).Append("\" alt=\"Contact sheet\"></p>");
                html.Append("</html>");
                // Remove frames left by earlier captures (removed shots, fewer samples) so the folder mirrors this manifest.
                var current = new HashSet<string>(manifest.frames.Select(frame => Path.GetFileName(frame.path)).Concat(sheetNames), StringComparer.OrdinalIgnoreCase);
                foreach (string stale in Directory.GetFiles(absoluteRoot, "*.png"))
                    if (!current.Contains(Path.GetFileName(stale)) && FrameFileName.IsMatch(Path.GetFileName(stale))) File.Delete(stale);
                FlintToolkitPaths.WriteAtomic(Path.Combine(absoluteRoot, "index.html"), html.ToString());
                FlintToolkitPaths.WriteAtomic(Path.Combine(absoluteRoot, "manifest.json"), JsonUtility.ToJson(manifest, true));
                result.artifacts.Add(relativeRoot + "/index.html");
                result.artifacts.Add(relativeRoot + "/manifest.json");
                result.path = manifest.sheets[0];
                result.message = "Rendered " + manifest.frames.Count + " camera samples against current scene state. Read " + manifest.sheets[0]
                    + " for every sample in one image, index.html for full frames, and manifest.json for exact poses and subject positions."
                    + (string.IsNullOrEmpty(poses?.SkippedReason) ? string.Empty : " " + poses.SkippedReason);
                return result;
            }
        }

        /// <summary>
        /// One-shot IDE loop: plans a brief (or validates a plan), imports it, audits it, writes the shot report and
        /// timeline, captures a contact sheet, and summarizes what to fix in review.md.
        /// </summary>
        private static string Review(string input, string assetPath, int samplesPerShot)
        {
            var review = new FlintCinematicReviewResult { planPath = input };
            string json = FlintCinematicAuthoring.ReadProjectJson(input);
            if (FlintCinematicAuthoring.IsBrief(json))
            {
                FlintCinematicDirectorBrief brief;
                try { brief = JsonUtility.FromJson<FlintCinematicDirectorBrief>(json); }
                catch (ArgumentException ex) { return Rejected(review, "brief_invalid", new FlintCinematicValidationIssue { path = "json", detail = ex.Message }); }
                FlintCinematicValidationReport briefReport = FlintCinematicDirector.ValidateBrief(brief);
                if (!briefReport.passed) return Rejected(review, "brief_invalid", briefReport.errors.ToArray());
                FlintCinematicSequence plan = FlintCinematicDirector.Plan(brief);
                try
                {
                    review.planPath = FlintCinematicArtifacts.Root(plan.sequenceId) + "/sequence.json";
                    FlintCinematicAuthoring.WriteSpec(plan, FlintToolkitPaths.ProjectPath(review.planPath));
                    json = FlintCinematicJson.Export(plan);
                }
                finally { UnityEngine.Object.DestroyImmediate(plan); }
            }
            else
            {
                FlintCinematicValidationReport planReport = JsonUtility.FromJson<FlintCinematicValidationReport>(FlintCinematicAuthoring.ValidateJsonText(json));
                if (!planReport.passed) return Rejected(review, "plan_invalid", planReport.errors.ToArray());
            }
            FlintCinematicCommandResult imported = JsonUtility.FromJson<FlintCinematicCommandResult>(FlintCinematicAuthoring.ImportJson(json, assetPath));
            review.assetPath = imported.path;
            FlintCinematicSequence sequence = AssetDatabase.LoadAssetAtPath<FlintCinematicSequence>(imported.path);
            review.sequenceId = sequence.sequenceId;
            string root = FlintCinematicArtifacts.Root(sequence.sequenceId);
            FlintCinematicAuditReport audit = FlintCinematicAudit.Run(sequence);
            string shots = FlintCinematicAuthoring.WriteShotReport(sequence, audit);
            string animations = FlintCinematicAuthoring.WriteAnimations(sequence);
            FlintCinematicAuthoring.Timeline(sequence);
            review.artifacts.AddRange(new[] { root + "/review.md", shots, root + "/audit.md", animations, root + "/timeline.json", review.planPath });
            if (samplesPerShot == 0) review.framesSkipped = "Frame capture was not requested.";
            else if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) review.framesSkipped = "No graphics device (-nographics); shots.md still describes every shot.";
            else
            {
                try { review.artifacts.Insert(1, CaptureFrames(sequence, samplesPerShot).path); }
                catch (Exception ex) when (ex is InvalidOperationException || ex is NotSupportedException) { review.framesSkipped = ex.Message; }
            }
            review.ok = true;
            review.passed = audit.passed;
            review.status = audit.passed ? "passed" : "failed";
            review.score = audit.score;
            review.band = audit.band;
            review.errorCount = audit.errorCount;
            review.warningCount = audit.warningCount;
            review.findings = audit.findings.OrderByDescending(finding => finding.scoreCost).Take(10).ToList();
            review.next = review.findings.Count == 0
                ? "Read shots.md and the contact sheet for taste: pacing, coverage order, and performance cues."
                : "Fix the highest-cost finding: edit the brief beat with the same id (coverage, movement, angle, lensMm, durationSeconds) or the listed plan fields, then rerun cinematic review.";
            FlintToolkitPaths.WriteAtomic(FlintToolkitPaths.ProjectPath(root + "/review.md"), ReviewMarkdown(review, sequence));
            return JsonUtility.ToJson(review, true);
        }

        private static string Rejected(FlintCinematicReviewResult review, string status, params FlintCinematicValidationIssue[] errors)
        {
            review.ok = false;
            review.passed = false;
            review.status = status;
            review.errors.AddRange(errors);
            review.errorCount = errors.Length;
            review.next = "Fix each listed path in " + review.planPath + ", then rerun cinematic review.";
            return JsonUtility.ToJson(review, true);
        }

        private static string ReviewMarkdown(FlintCinematicReviewResult review, FlintCinematicSequence sequence)
        {
            var text = new StringBuilder("# Review: " + sequence.displayName + "\n\n");
            text.Append("- Result: **").Append(review.passed ? "PASS" : "FAIL").Append("** · score ").Append(review.score).Append(" (").Append(review.band)
                .Append(") · ").Append(review.errorCount).Append(" error(s) · ").Append(review.warningCount).AppendLine(" warning(s)");
            text.Append("- Plan: `").Append(review.planPath).Append("` · Asset: `").Append(review.assetPath).AppendLine("`");
            text.Append("- Read next: `shots.md` (every shot as text)");
            if (string.IsNullOrEmpty(review.framesSkipped)) text.Append(", `frames/contact-sheet.png` (every sample in one image)");
            else text.Append(" — frames skipped: ").Append(review.framesSkipped);
            text.AppendLine(", `audit.md`, `animations.md` (the states, clip lengths, and parameters each actor can perform)").AppendLine();
            text.AppendLine("## Top findings").AppendLine();
            if (review.findings.Count == 0) text.AppendLine("No findings.");
            foreach (FlintCinematicFinding finding in review.findings)
            {
                text.Append("- **").Append(finding.severity).Append("** `").Append(finding.code).Append('`');
                if (!string.IsNullOrEmpty(finding.shotId)) text.Append(" in `").Append(finding.shotId).Append('`');
                text.Append(": ").Append(finding.detail).Append(' ').Append(finding.action);
                if (finding.fields != null && finding.fields.Length > 0)
                    text.Append(" Edit: ").Append(string.Join(", ", finding.fields.Select(field => "`" + field + "`")));
                text.AppendLine();
            }
            text.AppendLine().AppendLine("## Iterate").AppendLine();
            text.AppendLine("1. Directed plans: change the brief beat whose id matches the shot (coverage, movement, angle, lensMm, durationSeconds, cues). Hand-tuned plans: edit the listed `sequence.json` fields.");
            text.AppendLine("2. Rerun `cinematic review <brief-or-plan.json> " + review.assetPath + "`.");
            text.AppendLine("3. When the audit passes, judge taste in `shots.md` and the contact sheet: shot order, size progression, look room, and when lines land.");
            return text.ToString();
        }

        private static string Finish(FlintCinematicSequence sequence)
        {
            FlintCinematicPolishReport polish = Polish(sequence, false);
            FlintCinematicAuditReport audit = FlintCinematicAudit.Run(sequence);
            Storyboard(sequence);
            FlintCinematicAuthoring.Timeline(sequence);
            string root = FlintCinematicArtifacts.Root(sequence.sequenceId);
            var result = new FlintCinematicCommandResult
            {
                ok = audit.passed,
                status = audit.passed ? "passed" : "failed",
                sequenceId = sequence.sequenceId,
                path = root + "/audit.md",
                message = "Finish preview found " + polish.changeCount + " polish change(s); audit score " + audit.score + ".",
                artifacts = new List<string> { root + "/audit.json", root + "/audit.md", root + "/storyboard.svg", root + "/polish.json", root + "/timeline.json" }
            };
            return JsonUtility.ToJson(result, true);
        }

        public static string ImportJson(string json, string assetPath) => FlintCinematicAuthoring.ImportJson(json, assetPath);

        private static void EnsureAssetFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureAssetFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        private static string SafeName(string value)
        {
            string safe = string.Concat((value ?? "shot").Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_'));
            return string.IsNullOrEmpty(safe) ? "shot" : safe;
        }

        private static string EscapeXml(string value)
        {
            return (value ?? string.Empty).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static string Help()
        {
            return "Cinematic tools:\n- cinematic template [Assets/path.asset]\n- cinematic list\n"
                + "- cinematic schema [output.json]\n- cinematic brief-template [brief.json]\n"
                + "- cinematic review <brief.json|plan.json> <Assets/path.asset> [samples-per-shot:0-9]  (plan, import, audit, report, contact sheet)\n"
                + "- cinematic validate-brief <brief.json>\n"
                + "- cinematic animations <id|asset>  |  cinematic animations scene [Assets/Scene.unity]\n"
                + "- cinematic direct <brief.json> [plan.json]\n- cinematic validate-json <plan.json>\n"
                + "- cinematic import <plan.json> <Assets/path.asset>\n"
                + "- cinematic inspect|validate|audit|report|finish|storyboard|timeline|workspace <id|asset>\n"
                + "- cinematic frames <id|asset> [samples-per-shot:1-9]\n- cinematic sample <id|asset> <seconds>\n"
                + "- cinematic polish <id|asset> [confirm]\n- cinematic export <id|asset> [output.json]";
        }
    }
}
