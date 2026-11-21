#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Editor.MapSafety
{
    /// <summary>
    /// Interactive Editor window for running stuck-area and fall-through audits and framing findings in the Scene view.
    /// </summary>
    public sealed class MapSafetyAuditWindow : EditorWindow
    {
        private readonly List<MapSafetyReport> _reports = new List<MapSafetyReport>();
        private Vector2 _scroll;
        private bool _showGizmos = true;
        private bool _filterErrorsOnly = false;
        private SafetyIssueKind? _kindFilter;
        private int _selectedReportIndex;

        [MenuItem("ProjectHollywood/Map Safety/Audit Window")]
        public static void Open()
        {
            var win = GetWindow<MapSafetyAuditWindow>("Map Safety Audit");
            win.minSize = new Vector2(540f, 380f);
            win.Show();
        }

        private void OnEnable()
        {
            SceneView.duringSceneGui += OnSceneGui;
            if (_reports.Count == 0 && MapSafetyAudit.LastReport != null)
                _reports.Add(MapSafetyAudit.LastReport);
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGui;
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(4f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Audit Current Scene", GUILayout.Height(28f)))
                {
                    SetReports(new List<MapSafetyReport> { MapSafetyAudit.AuditCurrentOpenScene(writeArtifacts: true) });
                }
                if (GUILayout.Button("Audit All Playable Maps", GUILayout.Height(28f)))
                {
                    SetReports(MapSafetyAudit.AuditAllPlayableMaps(writeArtifacts: true));
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Quick Scene:", GUILayout.Width(82f));
                foreach (string scenePath in MapSafetyAudit.PlayableScenes)
                {
                    string shortName = System.IO.Path.GetFileNameWithoutExtension(scenePath);
                    if (GUILayout.Button(shortName))
                    {
                        SetReports(new List<MapSafetyReport> { MapSafetyAudit.AuditScene(scenePath, writeArtifacts: true) });
                    }
                }
            }

            EditorGUILayout.Space(4f);
            using (new EditorGUILayout.HorizontalScope())
            {
                bool nextGizmos = EditorGUILayout.ToggleLeft("Scene Gizmos", _showGizmos, GUILayout.Width(110f));
                if (nextGizmos != _showGizmos) { _showGizmos = nextGizmos; SceneView.RepaintAll(); }

                _filterErrorsOnly = EditorGUILayout.ToggleLeft("Errors Only", _filterErrorsOnly, GUILayout.Width(95f));

                string[] kindNames = new[] { "All Kinds" }.Concat(Enum.GetNames(typeof(SafetyIssueKind))).ToArray();
                int curKind = _kindFilter.HasValue ? (int)_kindFilter.Value + 1 : 0;
                int nextKind = EditorGUILayout.Popup(curKind, kindNames, GUILayout.Width(160f));
                _kindFilter = nextKind == 0 ? null : (SafetyIssueKind)(nextKind - 1);
            }

            if (_reports.Count == 0)
            {
                EditorGUILayout.HelpBox("Run an audit on the current scene or all playable maps to inspect fall-through holes and stuck pockets.", MessageType.Info);
                return;
            }

            if (_reports.Count > 1)
            {
                string[] tabs = _reports.Select(r => $"{r.sceneName} ({r.ErrorCount}E/{r.WarningCount}W)").ToArray();
                _selectedReportIndex = GUILayout.Toolbar(Mathf.Clamp(_selectedReportIndex, 0, _reports.Count - 1), tabs);
            }
            else
            {
                _selectedReportIndex = 0;
            }

            var report = _reports[_selectedReportIndex];
            var msgType = report.Passed ? MessageType.Info : MessageType.Error;
            EditorGUILayout.HelpBox(
                $"{report.sceneName}: {(report.Passed ? "PASS" : "FAIL")} | Errors: {report.ErrorCount} | Warnings: {report.WarningCount} | " +
                $"NavTris: {report.navTriangles} ({report.navComponents} comps) | FloorSamples: {report.floorSamplesChecked} | " +
                $"EdgeProbes: {report.boundaryEdgesChecked} | Interactables: {report.interactablesChecked} | Doors: {report.doorsChecked} | {report.elapsedMs} ms",
                msgType);

            var visible = report.findings.Where(f =>
                (!_filterErrorsOnly || f.severity == SafetyIssueSeverity.Error) &&
                (!_kindFilter.HasValue || f.kind == _kindFilter.Value)).ToList();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var f in visible)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        var oldColor = GUI.color;
                        GUI.color = f.severity == SafetyIssueSeverity.Error ? new Color(1f, 0.55f, 0.55f) : new Color(1f, 0.9f, 0.5f);
                        GUILayout.Label($"[{f.severity}] {f.kind}", EditorStyles.boldLabel, GUILayout.Width(210f));
                        GUI.color = oldColor;

                        GUILayout.Label($"Pos: {f.position:F2}", GUILayout.Width(170f));
                        GUILayout.FlexibleSpace();
                        if (GUILayout.Button("Focus", GUILayout.Width(64f)))
                        {
                            FocusFinding(report, f);
                        }
                    }
                    EditorGUILayout.LabelField(f.message, EditorStyles.wordWrappedLabel);
                    if (!string.IsNullOrEmpty(f.objectPath))
                        EditorGUILayout.LabelField("Object: " + f.objectPath, EditorStyles.miniLabel);
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private void SetReports(List<MapSafetyReport> reports)
        {
            _reports.Clear();
            _reports.AddRange(reports);
            _selectedReportIndex = 0;
            SceneView.RepaintAll();
            Repaint();
        }

        private static void FocusFinding(MapSafetyReport report, SafetyFinding f)
        {
            if (!string.IsNullOrEmpty(report.scenePath) && SceneManager.GetActiveScene().path != report.scenePath)
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    EditorSceneManager.OpenScene(report.scenePath, OpenSceneMode.Single);
            }

            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.LookAt(f.position + Vector3.up * 0.9f, Quaternion.Euler(35f, 45f, 0f), 6f);
                SceneView.lastActiveSceneView.Repaint();
            }
        }

        private void OnSceneGui(SceneView view)
        {
            if (!_showGizmos || _reports.Count == 0) return;
            var report = _reports[Mathf.Clamp(_selectedReportIndex, 0, _reports.Count - 1)];
            string active = SceneManager.GetActiveScene().name;
            if (!string.IsNullOrEmpty(report.sceneName) && report.sceneName != "UnsavedScene" && active != report.sceneName) return;

            foreach (var f in report.findings)
            {
                if (_filterErrorsOnly && f.severity != SafetyIssueSeverity.Error) continue;
                if (_kindFilter.HasValue && f.kind != _kindFilter.Value) continue;

                Handles.color = f.kind == SafetyIssueKind.FallThroughHole || f.kind == SafetyIssueKind.EdgeDropOut || f.kind == SafetyIssueKind.BrokenMeshCollider
                    ? new Color(1f, 0.2f, 0.2f, 0.9f)
                    : new Color(1f, 0.65f, 0.1f, 0.9f);

                Handles.DrawWireDisc(f.position, Vector3.up, 0.42f);
                Handles.DrawWireDisc(f.position + Vector3.up * 1.8f, Vector3.up, 0.42f);
                if (f.endPosition != Vector3.zero)
                {
                    Handles.DrawLine(f.position + Vector3.up * 0.9f, f.endPosition + Vector3.up * 0.9f);
                    Handles.SphereHandleCap(0, f.endPosition, Quaternion.identity, 0.25f, EventType.Repaint);
                }
            }
        }
    }
}
#endif
