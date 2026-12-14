using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.LipSync.Editor
{
    /// <summary>Inspector for a LipSyncClip: transcript, QA (M/B/P seals, F/V tucks, unsure words) and buttons.</summary>
    [CustomEditor(typeof(LipSyncClip))]
    public class LipSyncClipEditor : UnityEditor.Editor
    {
        bool _showData;

        public override void OnInspectorGUI()
        {
            var clip = (LipSyncClip)target;
            EditorGUILayout.LabelField($"{clip.character} / {clip.clipName}", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"{clip.Length:F2} s, {clip.frameCount} frames @ {clip.fps:g} fps, emotion {clip.emotion}, " +
                                       $"{clip.channels.Count} moving channels", EditorStyles.miniLabel);
            if (!string.IsNullOrEmpty(clip.transcript))
                EditorGUILayout.HelpBox("“" + clip.transcript + "”", MessageType.None);

            var qa = clip.qa ?? new LipSyncQA();
            var type = qa.Passed ? MessageType.Info : MessageType.Warning;
            var lines = $"M/B/P lip closures: {qa.bilabialClosed}/{qa.bilabialCount}\n" +
                        $"F/V lip tucks: {qa.labiodentalTucked}/{qa.labiodentalCount}\n" +
                        $"Timing: {qa.alignMethod}, jaw peak {qa.jawPeak:F2}";
            if (qa.lowConfidenceWords != null && qa.lowConfidenceWords.Count > 0)
                lines += "\nUnsure words: " + string.Join(", ", qa.lowConfidenceWords.Take(12)) +
                         "\n(re-run with --text \"exact words\" if they are wrong)";
            EditorGUILayout.HelpBox(lines, type);
            if (!clip.audioClip) EditorGUILayout.HelpBox("The .wav next to the json is not imported yet.", MessageType.Warning);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Preview (Play mode)")) LipSyncPreview.Preview(clip);
                using (new EditorGUI.DisabledScope(LipSyncImporter.JsonFor(clip) == null))
                    if (GUILayout.Button("Rebuild from JSON")) LipSyncImporter.Build(LipSyncImporter.JsonFor(clip));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!clip.audioClip))
                    if (GUILayout.Button("Select Audio")) EditorGUIUtility.PingObject(clip.audioClip);
                using (new EditorGUI.DisabledScope(!clip.animationClip))
                    if (GUILayout.Button("Select AnimationClip")) EditorGUIUtility.PingObject(clip.animationClip);
            }

            EditorGUILayout.Space();
            _showData = EditorGUILayout.Foldout(_showData, "Data (curves, words, phonemes)", true);
            if (_showData) DrawDefaultInspector();
        }
    }
}
