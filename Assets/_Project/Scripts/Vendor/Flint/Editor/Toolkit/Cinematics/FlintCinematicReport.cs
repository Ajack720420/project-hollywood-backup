using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Flint.WorldBuilder.Editor
{
    [Serializable]
    internal sealed class FlintCinematicShotReportEntry
    {
        public int index;
        public string id;
        public string beatId;
        public string label;
        public string intent;
        public string shotSize;
        public float framing;
        public float inSeconds;
        public float outSeconds;
        public int inFrame;
        public int outFrame;
        public string transition;
        public float transitionSeconds;
        public bool handheld;
        public string subjectActorId;
        public string partnerActorId;
        public bool framePartner;
        public float lensMm;
        public float verticalFov;
        public float endVerticalFov;
        public float startDistance;
        public float endDistance;
        public float elevationDegrees;
        public string movement;
        public float travelMeters;
        public Vector3 subjectStart;
        public Vector3 subjectMiddle;
        public Vector3 subjectEnd;
        public Vector3 partnerMiddle;
        public List<string> cues = new List<string>();
        public List<string> findings = new List<string>();
    }

    [Serializable]
    internal sealed class FlintCinematicShotReport
    {
        public string schema = "flint-cinematic-shots.v1";
        public string sequenceId;
        public string displayName;
        public string dramaticPurpose;
        public float durationSeconds;
        public int frameRate;
        public float aspectRatio;
        public float fadeOutSeconds;
        public List<FlintCinematicShotReportEntry> shots = new List<FlintCinematicShotReportEntry>();
    }

    /// <summary>
    /// Describes every shot in plain cinematographic terms (lens, distance, angle, movement, screen positions,
    /// cues) so an IDE agent can review a cut as text, using the same camera evaluator as playback and audits.
    /// </summary>
    internal static class FlintCinematicReport
    {
        /// <param name="annotate">Optional extra detail for a cue, such as the clip length behind an Animation cue.</param>
        internal static FlintCinematicShotReport Build(FlintCinematicSequence sequence, Func<string, Transform> resolveActor = null,
            Func<FlintCinematicCue, string> annotate = null)
        {
            var report = new FlintCinematicShotReport
            {
                sequenceId = sequence.sequenceId, displayName = sequence.displayName, dramaticPurpose = sequence.dramaticPurpose,
                durationSeconds = FlintCinematicEvaluation.Duration(sequence), frameRate = sequence.frameRate,
                aspectRatio = sequence.aspectRatio, fadeOutSeconds = sequence.fadeOutSeconds
            };
            float start = 0f;
            for (int i = 0; i < (sequence.shots?.Count ?? 0); i++)
            {
                FlintCinematicShot shot = sequence.shots[i];
                if (shot == null) continue;
                float duration = FlintCinematicEvaluation.ShotDuration(shot);
                FlintCinematicSample first = FlintCinematicEvaluation.EvaluateShot(sequence, i, 0f, start, resolveActor);
                FlintCinematicSample middle = FlintCinematicEvaluation.EvaluateShot(sequence, i, duration * 0.5f, start + duration * 0.5f, resolveActor);
                FlintCinematicSample last = FlintCinematicEvaluation.EvaluateShot(sequence, i, duration, start + duration, resolveActor);
                Vector3 aimFirst = AimPoint(first, shot), aimLast = AimPoint(last, shot);
                var entry = new FlintCinematicShotReportEntry
                {
                    index = i, id = shot.id, beatId = shot.beatId, label = shot.label, intent = shot.intent,
                    shotSize = shot.shotSize.ToString(), framing = FlintCinematicDirector.MeasuredFraming(sequence, i, resolveActor),
                    inSeconds = start, outSeconds = start + duration,
                    inFrame = Mathf.RoundToInt(start * sequence.frameRate), outFrame = Mathf.RoundToInt((start + duration) * sequence.frameRate),
                    transition = shot.transition.ToString(), transitionSeconds = shot.transitionSeconds, handheld = shot.handheld,
                    subjectActorId = shot.subjectActorId, partnerActorId = shot.partnerActorId, framePartner = shot.framePartner,
                    verticalFov = first.fieldOfView, endVerticalFov = last.fieldOfView,
                    lensMm = LensMm(first.fieldOfView, sequence.aspectRatio),
                    startDistance = Vector3.Distance(first.position, aimFirst), endDistance = Vector3.Distance(last.position, aimLast),
                    elevationDegrees = Elevation(first.position, aimFirst),
                    subjectStart = Viewport(first, sequence.aspectRatio, aimFirst),
                    subjectMiddle = Viewport(middle, sequence.aspectRatio, AimPoint(middle, shot)),
                    subjectEnd = Viewport(last, sequence.aspectRatio, aimLast)
                };
                FlintCinematicSample previous = first;
                for (int step = 1; step <= 12; step++)
                {
                    float time = duration * step / 12f;
                    FlintCinematicSample next = FlintCinematicEvaluation.EvaluateShot(sequence, i, time, start + time, resolveActor);
                    entry.travelMeters += Vector3.Distance(previous.position, next.position);
                    previous = next;
                }
                entry.movement = Movement(shot, entry);
                FlintCinematicActor partner = FlintCinematicEvaluation.FindActor(sequence, shot.partnerActorId);
                if (partner != null)
                {
                    Transform bound = resolveActor?.Invoke(partner.id);
                    Vector3 partnerAim = (bound != null ? bound.position : partner.position) + Vector3.up * partner.height * shot.aimHeightNormalized;
                    entry.partnerMiddle = Viewport(middle, sequence.aspectRatio, partnerAim);
                }
                var cues = new List<KeyValuePair<float, string>>();
                foreach (FlintCinematicCue cue in sequence.cues ?? new List<FlintCinematicCue>())
                {
                    float at = FlintCinematicEvaluation.CueTime(sequence, cue);
                    bool inShot = cue != null && (string.Equals(cue.shotId, shot.id, StringComparison.OrdinalIgnoreCase)
                        || (string.IsNullOrEmpty(cue.shotId) && at >= start && at < start + duration));
                    if (inShot) cues.Add(new KeyValuePair<float, string>(at - start, DescribeCue(sequence, cue, at - start, annotate)));
                }
                entry.cues.AddRange(cues.OrderBy(cue => cue.Key).Select(cue => cue.Value));
                report.shots.Add(entry);
                start += duration;
            }
            return report;
        }

        internal static string ToMarkdown(FlintCinematicShotReport report)
        {
            var text = new StringBuilder();
            text.Append("# ").Append(report.displayName).AppendLine(" — shot report").AppendLine();
            if (!string.IsNullOrWhiteSpace(report.dramaticPurpose)) text.AppendLine(report.dramaticPurpose).AppendLine();
            text.Append(report.shots.Count).Append(" shots · ").Append(F(report.durationSeconds)).Append(" s at ").Append(report.frameRate)
                .Append(" fps · aspect ").Append(F(report.aspectRatio)).Append(":1");
            if (report.fadeOutSeconds > 0f) text.Append(" · fades out over ").Append(F(report.fadeOutSeconds)).Append(" s");
            text.AppendLine().AppendLine();
            text.AppendLine("Screen positions are viewport fractions (x 0 = left, 1 = right; y 0 = bottom, 1 = top) of each shot's aim point, the eyeline for character coverage. Thirds lines sit at 0.33 and 0.67.").AppendLine();
            foreach (FlintCinematicShotReportEntry shot in report.shots)
            {
                // Planned labels read "<Coverage> — <id>"; the id already leads the heading.
                string label = string.IsNullOrEmpty(shot.label) ? string.Empty : shot.label;
                if (label.EndsWith(" — " + shot.id, StringComparison.Ordinal)) label = label.Substring(0, label.Length - shot.id.Length - 3);
                text.Append("## ").Append(shot.index + 1).Append(". ").Append(shot.id);
                if (label.Length > 0 && !string.Equals(label, shot.id, StringComparison.Ordinal)) text.Append(" — ").Append(label);
                text.Append(" · ").Append(shot.shotSize)
                    .Append(" (framing ").Append(F(shot.framing)).AppendLine(")");
                text.Append("- Time: ").Append(F(shot.inSeconds)).Append("–").Append(F(shot.outSeconds)).Append(" s (frames ")
                    .Append(shot.inFrame).Append("–").Append(shot.outFrame).Append(")");
                if (shot.transition == nameof(FlintCinematicTransition.FadeToBlack)) text.Append(", fades in from black over ").Append(F(shot.transitionSeconds)).Append(" s");
                else if (shot.transition != nameof(FlintCinematicTransition.Cut)) text.Append(", ").Append(shot.transition).Append(" in (").Append(F(shot.transitionSeconds)).Append(" s, compositor metadata)");
                else text.Append(", cut in");
                text.AppendLine();
                if (!string.IsNullOrWhiteSpace(shot.intent)) text.Append("- Intent: ").AppendLine(shot.intent);
                text.Append("- Camera: ").Append(F(shot.lensMm, "0")).Append(" mm (").Append(F(shot.verticalFov, "0.0")).Append("° vertical");
                if (Mathf.Abs(shot.endVerticalFov - shot.verticalFov) > 0.05f) text.Append(" → ").Append(F(shot.endVerticalFov, "0.0")).Append("°");
                text.Append("), ").Append(F(shot.startDistance)).Append(" m");
                if (Mathf.Abs(shot.endDistance - shot.startDistance) > 0.01f) text.Append(" → ").Append(F(shot.endDistance)).Append(" m");
                text.Append(" from ").Append(string.IsNullOrEmpty(shot.subjectActorId) ? "the subject" : shot.subjectActorId).Append(", ")
                    .Append(Angle(shot.elevationDegrees)).Append(", ").Append(shot.movement).Append(shot.handheld ? ", handheld" : string.Empty).AppendLine();
                string framed = string.IsNullOrEmpty(shot.subjectActorId) ? "subject"
                    : shot.framePartner ? shot.subjectActorId + " & " + shot.partnerActorId + " midpoint" : shot.subjectActorId;
                text.Append("- Screen: ").Append(framed).Append(" ").Append(Where(shot.subjectStart));
                if (new Vector2(shot.subjectEnd.x - shot.subjectStart.x, shot.subjectEnd.y - shot.subjectStart.y).magnitude > 0.01f) text.Append(" → ").Append(Where(shot.subjectEnd));
                if (!string.IsNullOrEmpty(shot.partnerActorId) && !shot.framePartner) text.Append("; ").Append(shot.partnerActorId).Append(" ").Append(Where(shot.partnerMiddle)).Append(" mid-shot");
                text.AppendLine();
                text.Append("- Cues: ").AppendLine(shot.cues.Count == 0 ? "none" : string.Join(" · ", shot.cues));
                text.Append("- Audit: ").AppendLine(shot.findings.Count == 0 ? "no findings" : string.Join("; ", shot.findings));
                text.AppendLine();
            }
            return text.ToString();
        }

        internal static float LensMm(float verticalFov, float aspectRatio)
        {
            // Full-frame 36 mm horizontal gate, matching the director's lens choice.
            return 36f / (2f * aspectRatio * Mathf.Tan(verticalFov * Mathf.Deg2Rad * 0.5f));
        }

        /// <summary>Viewport position (x, y) and camera-space depth (z) of a world point for a camera sample.</summary>
        internal static Vector3 Viewport(FlintCinematicSample sample, float aspectRatio, Vector3 world)
        {
            Vector3 local = Quaternion.Inverse(sample.rotation) * (world - sample.position);
            float tangent = Mathf.Tan(sample.fieldOfView * Mathf.Deg2Rad * 0.5f);
            float depth = Mathf.Abs(local.z) < 0.0001f ? 0.0001f : local.z;
            return new Vector3(local.x / (depth * tangent * aspectRatio) * 0.5f + 0.5f, local.y / (depth * tangent) * 0.5f + 0.5f, local.z);
        }

        private static Vector3 AimPoint(FlintCinematicSample sample, FlintCinematicShot shot) =>
            sample.subjectPosition + Vector3.up * sample.subjectHeight * shot.aimHeightNormalized;

        private static float Elevation(Vector3 camera, Vector3 aim)
        {
            Vector3 offset = camera - aim;
            return offset.sqrMagnitude < 0.0001f ? 0f : Mathf.Asin(Mathf.Clamp(offset.y / offset.magnitude, -1f, 1f)) * Mathf.Rad2Deg;
        }

        private static string Movement(FlintCinematicShot shot, FlintCinematicShotReportEntry entry)
        {
            if (entry.travelMeters < 0.02f) return "static";
            if (shot.motion == FlintCinematicMotion.Orbit) return "arc " + F(Mathf.Abs(shot.orbitDegrees), "0") + "° (" + F(entry.travelMeters) + " m)";
            float change = entry.endDistance - entry.startDistance;
            string path = shot.motion == FlintCinematicMotion.Bezier ? " on a curve" : string.Empty;
            if (change < -0.05f * entry.startDistance) return "push-in " + F(-change) + " m" + path;
            if (change > 0.05f * entry.startDistance) return "pull-back " + F(change) + " m" + path;
            return "track " + F(entry.travelMeters) + " m" + path;
        }

        private static string Angle(float elevation)
        {
            if (Mathf.Abs(elevation) < 1f) return "eye level";
            return (elevation > 0f ? "high angle " : "low angle ") + F(Mathf.Abs(elevation), "0") + "°";
        }

        private static string Where(Vector3 viewport)
        {
            if (viewport.z <= 0f) return "behind camera";
            string position = "(" + F(viewport.x) + ", " + F(viewport.y) + ")";
            if (viewport.x < 0f) return position + " off-screen left";
            if (viewport.x > 1f) return position + " off-screen right";
            if (viewport.y < 0f) return position + " below frame";
            if (viewport.y > 1f) return position + " above frame";
            return position;
        }

        private static string DescribeCue(FlintCinematicSequence sequence, FlintCinematicCue cue, float local, Func<FlintCinematicCue, string> annotate)
        {
            var text = new StringBuilder("+").Append(F(local)).Append(" s ").Append(cue.kind);
            if (!string.IsNullOrEmpty(cue.actorId)) text.Append(' ').Append(cue.actorId);
            switch (cue.kind)
            {
                case FlintCinematicCueKind.Dialogue:
                    text.Append(": \"").Append(cue.text).Append('"');
                    if (cue.durationSeconds > 0f) text.Append(" (").Append(F(cue.durationSeconds)).Append(" s)");
                    break;
                case FlintCinematicCueKind.Animation:
                    text.Append(' ').Append(cue.value);
                    var details = new List<string>();
                    if (cue.layer >= 0) details.Add("layer " + cue.layer);
                    details.Add("blend " + F(cue.blendSeconds) + " s");
                    if (cue.offsetSeconds > 0f) details.Add("from +" + F(cue.offsetSeconds) + " s");
                    text.Append(" (").Append(string.Join(", ", details)).Append(')');
                    break;
                case FlintCinematicCueKind.Move:
                    FlintCinematicActor actor = FlintCinematicEvaluation.FindActor(sequence, cue.actorId);
                    float at = FlintCinematicEvaluation.CueTime(sequence, cue);
                    Vector3 from = actor != null ? FlintCinematicEvaluation.ActorPosition(sequence, actor, at) : cue.position;
                    Vector3 travel = cue.position - from;
                    float distance = new Vector2(travel.x, travel.z).magnitude;
                    text.Append(" → (").Append(F(cue.position.x)).Append(", ").Append(F(cue.position.y)).Append(", ").Append(F(cue.position.z)).Append(')');
                    if (cue.durationSeconds > 0f) text.Append(" over ").Append(F(cue.durationSeconds)).Append(" s (").Append(F(distance)).Append(" m, ")
                        .Append(F(distance / cue.durationSeconds)).Append(" m/s)");
                    else text.Append(" (snaps ").Append(F(distance)).Append(" m)");
                    if (!string.IsNullOrEmpty(cue.targetActorId)) text.Append(", then faces ").Append(cue.targetActorId);
                    break;
                case FlintCinematicCueKind.LookAt:
                    if (string.IsNullOrEmpty(cue.targetActorId)) text.Append(" releases the look over ").Append(F(cue.blendSeconds)).Append(" s");
                    else text.Append(" → ").Append(cue.targetActorId).Append(" (blend ").Append(F(cue.blendSeconds)).Append(" s, ")
                        .Append(cue.durationSeconds > 0f ? "holds " + F(cue.durationSeconds) + " s)" : "holds)");
                    break;
                default:
                    text.Append(' ').Append(cue.value);
                    if (cue.durationSeconds > 0f) text.Append(" (").Append(F(cue.durationSeconds)).Append(" s)");
                    break;
            }
            string note = annotate?.Invoke(cue);
            if (!string.IsNullOrEmpty(note)) text.Append(" [").Append(note).Append(']');
            return text.ToString();
        }

        private static string F(float value, string format = "0.00") => value.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Builds one labelled contact-sheet image from captured frames so a multimodal agent can review the
    /// whole cut in a single read. Pixel buffers use Unity texture order: row 0 is the bottom row.
    /// </summary>
    internal static class FlintCinematicContactSheet
    {
        internal const int TileWidth = 320;
        internal const int Gutter = 4;
        internal const int MaxSheetHeight = 4096;

        internal static int TileHeight(float aspectRatio) => Mathf.Clamp(Mathf.RoundToInt(TileWidth / Mathf.Max(0.1f, aspectRatio)), 40, 640);
        internal static int SheetWidth(int columns) => Gutter + columns * (TileWidth + Gutter);
        internal static int RowsPerSheet(int tileHeight) => Mathf.Max(1, (MaxSheetHeight - Gutter) / (tileHeight + Gutter));
        internal static int SheetHeight(int rows, int tileHeight) => Gutter + rows * (tileHeight + Gutter);

        /// <summary>Box-filters a frame into the tile at (column, row), counting rows from the top of the sheet.</summary>
        internal static void PlaceFrame(Color32[] frame, int frameWidth, int frameHeight, Color32[] sheet, int sheetWidth, int sheetHeight,
            int column, int row, int tileHeight)
        {
            int left = Gutter + column * (TileWidth + Gutter);
            int top = Gutter + row * (tileHeight + Gutter);
            for (int y = 0; y < tileHeight; y++)
            {
                // Tile row y counts down from the tile's top; source rows count up from the frame's bottom.
                int sourceTop = (int)((long)(tileHeight - 1 - y) * frameHeight / tileHeight);
                int sourceBottom = Math.Max(sourceTop + 1, (int)((long)(tileHeight - y) * frameHeight / tileHeight));
                int sheetRow = sheetHeight - 1 - (top + y);
                for (int x = 0; x < TileWidth; x++)
                {
                    int sourceLeft = (int)((long)x * frameWidth / TileWidth);
                    int sourceRight = Math.Max(sourceLeft + 1, (int)((long)(x + 1) * frameWidth / TileWidth));
                    int r = 0, g = 0, b = 0, count = 0;
                    for (int sy = sourceTop; sy < sourceBottom && sy < frameHeight; sy++)
                        for (int sx = sourceLeft; sx < sourceRight && sx < frameWidth; sx++)
                        {
                            Color32 pixel = frame[sy * frameWidth + sx];
                            r += pixel.r; g += pixel.g; b += pixel.b; count++;
                        }
                    if (count == 0) count = 1;
                    sheet[sheetRow * sheetWidth + left + x] = new Color32((byte)(r / count), (byte)(g / count), (byte)(b / count), 255);
                }
            }
        }

        /// <summary>Stamps a label such as "3.2 7.45s" into a tile's top-left corner on a dark plate.</summary>
        internal static void Label(Color32[] sheet, int sheetWidth, int sheetHeight, int column, int row, int tileHeight, string text, int scale = 2)
        {
            int left = Gutter + column * (TileWidth + Gutter) + 4;
            int top = Gutter + row * (tileHeight + Gutter) + 4;
            int width = (text.Length * 4 + 1) * scale, height = 7 * scale;
            Fill(sheet, sheetWidth, sheetHeight, left, top, width, height, new Color32(0, 0, 0, 255));
            int cursor = left + scale;
            foreach (char c in text)
            {
                if (Glyphs.TryGetValue(c, out string[] glyph))
                    for (int gy = 0; gy < 5; gy++)
                        for (int gx = 0; gx < 3; gx++)
                            if (glyph[gy][gx] == '#')
                                Fill(sheet, sheetWidth, sheetHeight, cursor + gx * scale, top + scale + gy * scale, scale, scale, new Color32(255, 255, 255, 255));
                cursor += 4 * scale;
            }
        }

        private static void Fill(Color32[] sheet, int sheetWidth, int sheetHeight, int left, int top, int width, int height, Color32 color)
        {
            for (int y = top; y < top + height; y++)
            {
                if (y < 0 || y >= sheetHeight) continue;
                int row = sheetHeight - 1 - y;
                for (int x = left; x < left + width; x++)
                    if (x >= 0 && x < sheetWidth) sheet[row * sheetWidth + x] = color;
            }
        }

        private static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
        {
            ['0'] = new[] { "###", "#.#", "#.#", "#.#", "###" },
            ['1'] = new[] { ".#.", "##.", ".#.", ".#.", "###" },
            ['2'] = new[] { "###", "..#", "###", "#..", "###" },
            ['3'] = new[] { "###", "..#", ".##", "..#", "###" },
            ['4'] = new[] { "#.#", "#.#", "###", "..#", "..#" },
            ['5'] = new[] { "###", "#..", "###", "..#", "###" },
            ['6'] = new[] { "###", "#..", "###", "#.#", "###" },
            ['7'] = new[] { "###", "..#", ".#.", ".#.", ".#." },
            ['8'] = new[] { "###", "#.#", "###", "#.#", "###" },
            ['9'] = new[] { "###", "#.#", "###", "..#", "###" },
            ['.'] = new[] { "...", "...", "...", "...", ".#." },
            ['s'] = new[] { "...", ".##", "##.", "..#", "##." },
            [' '] = new[] { "...", "...", "...", "...", "..." },
        };
    }
}
