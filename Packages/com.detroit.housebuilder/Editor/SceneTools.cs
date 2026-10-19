using UnityEditor;
using UnityEngine;

namespace DetroitHouseBuilder.Editor
{
    /// <summary>
    /// Scene view tools for the selected property: lot dimension labels, drag handles for lot width,
    /// lot depth and front setback (snapped to whole feet / 10 cm, regenerating on release), and
    /// markers where validation rules fail.
    /// </summary>
    public static class SceneTools
    {
        const float Ft = 0.3048f;

        public static bool ShowIssueMarkers
        {
            get => EditorPrefs.GetBool("DHB.ShowIssues", true);
            set => EditorPrefs.SetBool("DHB.ShowIssues", value);
        }

        public static bool ShowHandles
        {
            get => EditorPrefs.GetBool("DHB.ShowHandles", true);
            set => EditorPrefs.SetBool("DHB.ShowHandles", value);
        }

        static DetroitProperty _dragProp;
        static DetroitProperty _flashProp;
        static ValidationIssue _flashIssue;
        static double _flashUntil;
        static GUIStyle _label;

        static GUIStyle LabelStyle
        {
            get
            {
                if (_label == null)
                {
                    var bg = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                    bg.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.6f));
                    bg.Apply();
                    _label = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, padding = new RectOffset(4, 4, 1, 1) };
                    _label.normal.textColor = Color.white;
                    _label.normal.background = bg;
                }
                return _label;
            }
        }

        public static string FeetMeters(float m) => $"{m / Ft:F0}' ({m:F2} m)";

        /// <summary>Called from the property inspector's OnSceneGUI.</summary>
        public static void Draw(DetroitProperty p)
        {
            if (p == null || p.plan == null || !p.plan.valid) return;
            using (new Handles.DrawingScope(p.transform.localToWorldMatrix))
            {
                Dimensions(p);
                if (ShowHandles) LotHandles(p);
                if (ShowIssueMarkers) IssueMarkers(p);
                if (_flashProp == p && _flashIssue != null && EditorApplication.timeSinceStartup < _flashUntil) FlashMarker(_flashIssue);
            }
        }

        static void Dimensions(DetroitProperty p)
        {
            var s = p.spec;
            float w = s.lotWidth, d = s.lotDepth;
            bool pending = !Mathf.Approximately(w, p.plan.lot.width) || !Mathf.Approximately(d, p.plan.lot.depth);
            if (pending)
            {
                // the spec was changed (or is being dragged) but not generated yet: preview the new lot
                var c = new Color(1f, 0.85f, 0.2f, 1f);
                Handles.DrawSolidRectangleWithOutline(new[] { new Vector3(0, 0.04f, 0), new Vector3(w, 0.04f, 0), new Vector3(w, 0.04f, d), new Vector3(0, 0.04f, d) },
                                                      new Color(1f, 0.85f, 0.2f, 0.06f), c);
            }
            Handles.Label(new Vector3(w * 0.5f, 0.1f, -0.4f), FeetMeters(w), LabelStyle);
            Handles.Label(new Vector3(w + 0.4f, 0.1f, d * 0.5f), FeetMeters(d), LabelStyle);
            var h = p.plan.house;
            float fs = s.frontSetback > 0f ? s.frontSetback : h.z;
            Handles.color = new Color(1f, 0.45f, 0.4f, 0.8f);
            Handles.DrawDottedLine(new Vector3(h.x + h.width * 0.5f, 0.06f, 0f), new Vector3(h.x + h.width * 0.5f, 0.06f, fs), 3f);
            Handles.Label(new Vector3(h.x + h.width * 0.5f + 0.3f, 0.1f, fs * 0.5f), $"setback {fs:F1} m", LabelStyle);
        }

        static void LotHandles(DetroitProperty p)
        {
            var s = p.spec;
            var h = p.plan.house;
            float fs = s.frontSetback > 0f ? s.frontSetback : h.z;
            var wPos = new Vector3(s.lotWidth, 0.05f, s.lotDepth * 0.5f);
            var dPos = new Vector3(s.lotWidth * 0.5f, 0.05f, s.lotDepth);
            var fPos = new Vector3(h.x + h.width * 0.5f, 0.05f, fs);

            EditorGUI.BeginChangeCheck();
            Handles.color = new Color(1f, 0.85f, 0.2f);
            var nw = Handles.Slider(wPos, Vector3.right, HandleUtility.GetHandleSize(wPos) * 0.9f, Handles.ArrowHandleCap, 0f);
            var nd = Handles.Slider(dPos, Vector3.forward, HandleUtility.GetHandleSize(dPos) * 0.9f, Handles.ArrowHandleCap, 0f);
            Vector3 nf = fPos;
            if (!p.locks.house)
            {
                Handles.color = new Color(1f, 0.45f, 0.4f);
                nf = Handles.Slider(fPos, Vector3.back, HandleUtility.GetHandleSize(fPos) * 0.75f, Handles.ConeHandleCap, 0f);
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(p, "Resize Lot");
                // Detroit lots are platted in whole feet
                s.lotWidth = Mathf.Clamp(Mathf.Round(nw.x / Ft) * Ft, 30f * Ft, 100f * Ft);
                s.lotDepth = Mathf.Clamp(Mathf.Round(nd.z / Ft) * Ft, 80f * Ft, 200f * Ft);
                if (!Mathf.Approximately(nf.z, fPos.z)) s.frontSetback = Mathf.Clamp(Mathf.Round(nf.z * 10f) / 10f, 3.0f, 15f);
                EditorUtility.SetDirty(p);
                _dragProp = p;
            }
            // regenerate once the drag ends
            if (_dragProp == p && GUIUtility.hotControl == 0)
            {
                _dragProp = null;
                var target = p;
                EditorApplication.delayCall += () => { if (target != null) DhbEditor.Generate(target, "Resize Lot", q => q.Generate()); };
            }
        }

        static void IssueMarkers(DetroitProperty p)
        {
            foreach (var i in p.issues)
            {
                if (!i.hasLocation) continue;
                var c = i.severity == IssueSeverity.Error ? new Color(1f, 0.3f, 0.25f) : i.severity == IssueSeverity.Warning ? new Color(1f, 0.75f, 0.15f) : new Color(0.5f, 0.8f, 1f);
                Handles.color = c;
                var ground = new Vector3(i.location.x, 0.05f, i.location.z);
                Handles.DrawWireDisc(ground, Vector3.up, 0.5f);
                Handles.DrawLine(ground, i.location + Vector3.up * 0.8f);
                Handles.SphereHandleCap(0, i.location, Quaternion.identity, 0.25f, EventType.Repaint);
                LabelStyle.normal.textColor = c;
                Handles.Label(i.location + Vector3.up * 1.0f, i.rule, LabelStyle);
                LabelStyle.normal.textColor = Color.white;
            }
        }

        static void FlashMarker(ValidationIssue i)
        {
            float t = (float)((EditorApplication.timeSinceStartup * 1.6) % 1.0);
            Handles.color = new Color(1f, 1f, 1f, 1f - t);
            Handles.DrawWireDisc(new Vector3(i.location.x, 0.06f, i.location.z), Vector3.up, 0.5f + i.radius * 0.6f * t);
            Handles.DrawWireDisc(i.location, Vector3.up, 0.3f + 0.6f * t);
        }

        /// <summary>Pulse a marker at an issue for a moment (after framing it).</summary>
        public static void Flash(DetroitProperty p, ValidationIssue i)
        {
            _flashProp = p;
            _flashIssue = i;
            _flashUntil = EditorApplication.timeSinceStartup + 2.5;
            EditorApplication.update -= FlashTick;
            EditorApplication.update += FlashTick;
        }

        static void FlashTick()
        {
            SceneView.RepaintAll();
            if (EditorApplication.timeSinceStartup > _flashUntil)
            {
                EditorApplication.update -= FlashTick;
                _flashProp = null;
                _flashIssue = null;
            }
        }
    }

    [CustomEditor(typeof(DetroitProperty))]
    [CanEditMultipleObjects]
    public class DetroitPropertyEditor : UnityEditor.Editor
    {
        bool _raw;

        public override void OnInspectorGUI()
        {
            var props = new System.Collections.Generic.List<DetroitProperty>();
            foreach (var t in targets) if (t is DetroitProperty dp) props.Add(dp);
            var p = (DetroitProperty)target;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Open Builder", GUILayout.Height(26))) DetroitBuilderWindow.Open();
                if (GUILayout.Button(new GUIContent("Generate", "Shift+Alt+G"), GUILayout.Height(26)))
                {
                    DhbEditor.GenerateMany(props, "Generate Property", q => q.Generate());
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button(new GUIContent("Randomize", "Shift+Alt+R"), GUILayout.Height(26)))
                {
                    DhbEditor.GenerateMany(props, "Randomize Property", q => q.Randomize(DhbEditor.NewSeed()));
                    GUIUtility.ExitGUI();
                }
            }
            if (props.Count == 1)
            {
                EditorGUILayout.LabelField($"Seed {p.seeds.master}  ·  {p.Summary()}", EditorStyles.miniLabel);
                if (p.ErrorCount > 0) EditorGUILayout.HelpBox($"{p.ErrorCount} rule errors - see VALIDATION in the builder window.", MessageType.Error);
            }
            else EditorGUILayout.LabelField($"{props.Count} properties selected", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                bool h = GUILayout.Toggle(SceneTools.ShowHandles, new GUIContent("Lot handles", "Drag lot width/depth and the front setback in the Scene view"), EditorStyles.miniButtonLeft);
                if (h != SceneTools.ShowHandles) { SceneTools.ShowHandles = h; SceneView.RepaintAll(); }
                bool m = GUILayout.Toggle(SceneTools.ShowIssueMarkers, new GUIContent("Issue markers", "Show failing rules in the Scene view"), EditorStyles.miniButtonRight);
                if (m != SceneTools.ShowIssueMarkers) { SceneTools.ShowIssueMarkers = m; SceneView.RepaintAll(); }
            }
            EditorGUILayout.Space();
            _raw = EditorGUILayout.Foldout(_raw, "Raw data (spec, seeds, locks, plan)", true);
            if (_raw) DrawDefaultInspector();
        }

        void OnSceneGUI() => SceneTools.Draw((DetroitProperty)target);
    }
}
