#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>
    /// Grades every shot the showcase camera cuts, with the rules and costs of Flint's cinematic audit
    /// (com.flint.worldbuilder, MIT, FlintCinematicAudit.cs): camera inside geometry, subject occluded, subject leaving the
    /// frame, headroom, camera speed and whip pans, shots under 0.65 s or over 10 s, a composition repeating the one before,
    /// and too little variety of shot sizes. Flint measures authored camera paths; these shots follow live action, so every
    /// frame is measured instead. Two rules of its own: a character's back covering the subject (an over-the-shoulder shot
    /// stuck behind the wrong shoulder) and the camera jumping across the line between two characters (the 180-degree rule).
    /// Score = 100 minus the costs; 90 and up is strong.
    /// </summary>
    sealed class ShowcaseShotAudit
    {
        private sealed class Shot
        {
            public int index; public string kind; public string subject; public float start, end;
            public int frames, occluded, blocked, offscreen, inWall, whip, fast, settle; public string wallName = "", occluderName = ""; public Vector3 camAt, subjectAt;
            public float coverage, headroom, viewportX, viewportY, travel, peakSpeed, peakTurn;
            public Vector3 firstPos, lastPos; public Quaternion firstRot, lastRot;
            public NetworkPlayerCharacter focus, near, far; public int side; public string sizeLabel = "";
            public float Seconds => end - start;
        }

        public sealed class Finding { public string severity, category, code, shot, detail; public int cost; }

        private readonly ShowcaseDirector _director; private readonly Camera _cam;
        private readonly List<Shot> _shots = new List<Shot>();
        private Shot _current; private int _seenCuts = -1; private Vector3 _lastPos; private Quaternion _lastRot;
        private readonly RaycastHit[] _hits = new RaycastHit[24]; private readonly Collider[] _overlaps = new Collider[16];
        public readonly List<Finding> Findings = new List<Finding>();
        public int Score { get; private set; } = 100;
        public int Normalised { get; private set; } = 100;
        public int CleanShots { get; private set; } = 100;
        public bool Enabled = true;

        public ShowcaseShotAudit(ShowcaseDirector director, Camera camera) { _director = director; _cam = camera; }

        private static string PathOf(Transform t) { string path = t.name; for (int up = 0; up < 3 && t.parent; up++) { t = t.parent; path = t.name + "/" + path; } return path; }
        private static bool IsCharacter(Collider c) => c && c.GetComponentInParent<NetworkPlayerCharacter>() != null;
        private static Vector3 Mid(NetworkPlayerCharacter c) => c.transform.position + Vector3.up * .94f;   // Flint: subject height x .52

        public void Sample(float now, float dt)
        {
            if (!Enabled || dt <= 0f) return;
            if (_director.Cuts != _seenCuts) { Close(now); Open(now); }
            var s = _current; if (s == null) return;
            var cam = _cam.transform;
            if (s.frames == 0) { s.firstPos = cam.position; s.firstRot = cam.rotation; }
            else
            {
                float step = Vector3.Distance(cam.position, _lastPos); s.travel += step;
                s.peakSpeed = Mathf.Max(s.peakSpeed, step / dt);
                s.peakTurn = Mathf.Max(s.peakTurn, Quaternion.Angle(cam.rotation, _lastRot) / dt);
            }
            s.lastPos = _lastPos = cam.position; s.lastRot = _lastRot = cam.rotation; s.frames++;
            // Wall collision (characters do not count: a lens beside a shoulder is the point).
            int n = Physics.OverlapSphereNonAlloc(cam.position, .2f, _overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!IsCharacter(_overlaps[i])) { s.inWall++; if (s.wallName.Length == 0) s.wallName = PathOf(_overlaps[i].transform) + " " + _overlaps[i].bounds.size.ToString("F1"); break; }
            var subject = _director.SubjectActor;
            if (subject == null || !subject.IsSpawned) return;
            s.settle++;
            if (s.settle == 8) { s.camAt = cam.position; s.subjectAt = subject.transform.position; }
            if (s.settle <= 3) return;   // the first frames after a cut are the camera arriving
            bool card = _director.Current == ShowcaseDirector.Shot.Card;
            Vector3 feet = _cam.WorldToViewportPoint(subject.transform.position), head = _cam.WorldToViewportPoint(subject.transform.position + Vector3.up * 1.8f),
                mid = _cam.WorldToViewportPoint(card ? subject.transform.position + Vector3.up * 1.6f : Mid(subject));
            bool visible = mid.z > 0f && mid.x >= 0f && mid.x <= 1f && mid.y >= 0f && mid.y <= 1f;
            if (!visible) s.offscreen++;
            s.viewportX += mid.x; s.viewportY += mid.y; s.coverage += Mathf.Abs(head.y - feet.y); s.headroom += 1f - head.y;
            // What stands between the lens and the subject's body: scenery (Flint's rule) and other characters (ours).
            Vector3[] body = { subject.transform.position + Vector3.up * 1.6f, subject.transform.position + Vector3.up * 1.2f, Mid(subject), subject.transform.position + Vector3.up * .5f };
            int wall = 0, people = 0;
            foreach (var point in body)
            {
                Vector3 to = point - cam.position; float distance = to.magnitude; if (distance < .15f) continue;
                int hits = Physics.RaycastNonAlloc(cam.position, to / distance, _hits, distance - .1f, ~0, QueryTriggerInteraction.Ignore);
                bool byWall = false, byPerson = false;
                for (int i = 0; i < hits; i++)
                {
                    var owner = _hits[i].collider.GetComponentInParent<NetworkPlayerCharacter>();
                    if (owner == subject) continue;
                    if (owner != null) byPerson = true; else { byWall = true; if (s.occluderName.Length == 0) s.occluderName = PathOf(_hits[i].collider.transform); }
                }
                if (byWall) wall++; else if (byPerson) people++;
            }
            if (card) return;
            if (wall >= 2) s.occluded++;
            if (people >= 3) s.blocked++;
        }

        private void Open(float now)
        {
            _seenCuts = _director.Cuts;
            _current = new Shot
            {
                index = _shots.Count + 1, start = now, kind = _director.Current + (_director.Current == ShowcaseDirector.Shot.Duel || _director.Current == ShowcaseDirector.Shot.Chase ? "/" + _director.Variant : ""),
                focus = _director.Focus, near = _director.NearActor, far = _director.SubjectActor,
                subject = _director.SubjectActor ? _director.SubjectActor.PlayerNameNet.Value.ToString() : "-"
            };
            if (_director.SubjectActor && _director.Diddy && _director.SubjectActor != _director.Diddy)
            {
                // Which side of the Diddy -> guest line the lens is on (the 180-degree rule).
                Vector3 axis = _director.SubjectActor.transform.position - _director.Diddy.transform.position; axis.y = 0;
                Vector3 off = _cam.transform.position - _director.Diddy.transform.position; off.y = 0;
                Vector3 across = _cam.transform.position - _director.SubjectActor.transform.position; across.y = 0;
                _current.side = axis.sqrMagnitude > .01f && across.magnitude > .6f ? (Vector3.Cross(axis, off).y >= 0f ? 1 : -1) : 0;
            }
            _shots.Add(_current);
        }

        private void Close(float now)
        {
            if (_current == null) return;
            _current.end = now;
            var s = _current; int measured = Mathf.Max(1, s.settle - 3);
            s.coverage /= measured; s.headroom /= measured; s.viewportX /= measured; s.viewportY /= measured;
            s.sizeLabel = s.far == null ? "Establishing" : s.coverage < .12f ? "ExtremeWide" : s.coverage < .3f ? "Wide" : s.coverage < .7f ? "Medium" : s.coverage < 1.1f ? "CloseUp" : "ExtremeCloseUp";
            _current = null;
        }

        private void Add(string severity, string category, string code, Shot shot, int cost, string detail)
            => Findings.Add(new Finding { severity = severity, category = category, code = code, shot = shot == null ? "" : "#" + shot.index + " " + shot.kind, cost = cost, detail = detail });

        public void Finish(float now, string folder, string title)
        {
            Close(now);
            Findings.Clear();
            var shots = _shots.Where(s => s.Seconds > 0f).ToList();
            for (int i = 0; i < shots.Count; i++)
            {
                var s = shots[i]; int measured = Mathf.Max(1, s.settle - 3);
                if (s.Seconds < .65f) Add("warning", "pacing", "shot_too_short", s, 4, $"{s.Seconds:0.00} s");
                else if (s.Seconds > 10f) Add("warning", "pacing", "shot_too_long", s, 5, $"{s.Seconds:0.0} s: add motion or cut away");
                if (s.inWall > 0) Add("error", "safety", "camera_collision", s, 20, $"{s.inWall}/{s.frames} frames with the lens inside geometry: {s.wallName}");
                if (s.far != null && s.settle > 6)
                {
                    float wall = s.occluded / (float)measured, off = s.offscreen / (float)measured, block = s.blocked / (float)measured;
                    if (wall > .25f) Add("error", "safety", "subject_occluded", s, 15, $"{wall:P0} of frames behind scenery: {s.occluderName}");
                    else if (wall > .05f) Add("warning", "safety", "subject_briefly_occluded", s, 5, $"{wall:P0} of frames behind scenery");
                    if (off > .1f) Add("error", "framing", "subject_leaves_frame", s, 18, $"{off:P0} of frames off screen; lens {s.camAt:F1}, subject {s.subjectAt:F1}");
                    if (block > .3f) Add("warning", "framing", "subject_blocked_by_person", s, 8, $"{block:P0} of frames mostly hidden behind another character");
                    // Flint wants .05-.35 for authored frames. Action shots leave room to look ahead, so the character sits lower.
                    bool action = s.kind.StartsWith("Follow") || s.kind.StartsWith("Chase") || s.kind.StartsWith("Duel");
                    if (s.kind != "Card" && (s.headroom < -.05f || s.headroom > (action ? .55f : .35f))) Add("warning", "framing", "headroom", s, 5, $"average headroom {s.headroom:0.00}");
                    if (s.kind != "Card" && (s.coverage < .06f)) Add("warning", "framing", "subject_too_small", s, 6, $"subject is {s.coverage:P0} of the frame height");
                }
                float avgSpeed = s.frames > 1 ? s.travel / Mathf.Max(.05f, s.Seconds) : 0f, avgTurn = s.frames > 1 ? Quaternion.Angle(s.firstRot, s.lastRot) / Mathf.Max(.05f, s.Seconds) : 0f;
                if (s.kind != "Orbit" && avgSpeed > 25f) Add("warning", "motion", "camera_speed", s, 6, $"{avgSpeed:0} m/s");
                if (s.kind != "Orbit" && avgTurn > 120f) Add("warning", "motion", "whip_pan", s, 6, $"{avgTurn:0} deg/s");
                if (i > 0)
                {
                    var p = shots[i - 1];
                    if (p.kind == s.kind && p.focus == s.focus && Vector3.Distance(p.lastPos, s.firstPos) < 1f && Quaternion.Angle(p.lastRot, s.firstRot) < 8f)
                        Add("warning", "editing", "repeated_composition", s, 5, "the same camera as the shot before");
                    else if (p.kind == s.kind && p.focus == s.focus && Vector3.Distance(p.lastPos, s.firstPos) < 4f && p.Seconds < 3f)
                        Add("warning", "editing", "jump_cut", s, 4, "the same kind of shot from almost the same place, a moment later");
                    bool pair = (p.kind.StartsWith("Chase") || p.kind.StartsWith("Duel")) && (s.kind.StartsWith("Chase") || s.kind.StartsWith("Duel"));
                    if (pair && p.side != 0 && s.side != 0 && p.side != s.side && p.far != null && p.far == s.far && Vector3.Distance(p.lastPos, s.firstPos) < 40f && s.start - p.end < .1f)
                        Add("warning", "editing", "crosses_the_line", s, 5, "jumped to the other side of the line between the two of them");
                }
            }
            // Pacing as a whole, and variety: no run of five shots of the same size.
            var sized = shots.Where(s => s.far != null).ToList();
            for (int i = 4; i < sized.Count; i++)
                if (sized.Skip(i - 4).Take(5).Select(s => s.sizeLabel).Distinct().Count() == 1)
                { Add("warning", "editing", "low_shot_variety", sized[i], 4, "five shots in a row of one size: " + sized[i].sizeLabel); break; }
            if (shots.Count >= 4 && shots.Select(s => s.kind.Split('/')[0]).Distinct().Count() < 3)
                Add("warning", "editing", "low_shot_variety", null, 10, "fewer than three kinds of shot");
            Score = Mathf.Clamp(100 - Findings.Sum(f => f.cost), 0, 100);
            // Flint adds every cost up, for a cutscene of a dozen shots. Per ten shots, a video is judged fairly.
            int totalCost = Findings.Sum(f => f.cost);
            Normalised = shots.Count == 0 ? 100 : Mathf.Clamp(Mathf.RoundToInt(100f - totalCost * 10f / shots.Count), 0, 100);
            CleanShots = shots.Count == 0 ? 100 : Mathf.RoundToInt(100f * shots.Count(s => !Findings.Any(f => f.shot == "#" + s.index + " " + s.kind && f.severity == "error")) / shots.Count);

            Directory.CreateDirectory(folder);
            var csv = new StringBuilder("index,kind,subject,start,seconds,size,coverage,headroom,viewportX,viewportY,occluded%,blocked%,offscreen%,peakSpeed,peakTurn,side\n");
            foreach (var s in shots)
            {
                int m = Mathf.Max(1, s.settle - 3);
                csv.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3:F2},{4:F2},{5},{6:F2},{7:F2},{8:F2},{9:F2},{10:F0},{11:F0},{12:F0},{13:F1},{14:F0},{15}", s.index, s.kind, s.subject, s.start, s.Seconds, s.sizeLabel,
                    s.coverage, s.headroom, s.viewportX, s.viewportY, 100f * s.occluded / m, 100f * s.blocked / m, 100f * s.offscreen / m, s.peakSpeed, s.peakTurn, s.side));
            }
            File.WriteAllText(Path.Combine(folder, "shots.csv"), csv.ToString());
            var md = new StringBuilder();
            string band = Score >= 90 ? "strong" : Score >= 72 ? "solid" : Score >= 50 ? "rough" : "early";
            md.AppendLine($"# {title}: camera audit (Flint rules)").AppendLine();
            md.AppendLine($"- Flint score: **{Score} / 100** ({band}); per ten shots **{Normalised} / 100**; {CleanShots}% of shots free of errors; {Findings.Count(f => f.severity == "error")} errors, {Findings.Count(f => f.severity == "warning")} warnings");
            md.AppendLine($"- {shots.Count} shots in {now:0} s, average {(shots.Count > 0 ? now / shots.Count : 0):0.0} s; kinds: " +
                string.Join(", ", shots.GroupBy(s => s.kind.Split('/')[0]).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
            md.AppendLine().AppendLine("## Findings, costliest first").AppendLine();
            if (Findings.Count == 0) md.AppendLine("None.");
            foreach (var f in Findings.OrderByDescending(f => f.cost)) md.AppendLine($"- **{f.severity.ToUpperInvariant()} {f.code}** {f.shot} (-{f.cost}): {f.detail}");
            File.WriteAllText(Path.Combine(folder, "audit.md"), md.ToString());
            Debug.Log($"[ShotAudit] {title}: Flint {Score}/100, per ten shots {Normalised}/100, {CleanShots}% clean ({band}), {shots.Count} shots, {Findings.Count(f => f.severity == "error")} errors, {Findings.Count(f => f.severity == "warning")} warnings\n" +
                string.Join("\n", Findings.OrderByDescending(f => f.cost).Take(14).Select(f => $"  {f.severity} {f.code} {f.shot}: {f.detail}")));
        }
    }
}
#endif
