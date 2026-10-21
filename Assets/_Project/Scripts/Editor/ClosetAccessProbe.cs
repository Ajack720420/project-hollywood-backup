#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Read-only review aid: for every hiding spot with a physical access volume, reports whether a survivor standing on
    // its entry point is inside that volume (HidingSpotInteractable.CanInteract requires it). Never saves the scene.
    // -executeMethod ProjectHollywood.Editor.ClosetAccessProbe.Run   [-closetScene <path>] [-closetReport <file>]
    public static class ClosetAccessProbe
    {
        public static void Run()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            string Arg(string name, string fallback) { int i = System.Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
            string scenePath = Arg("-closetScene", "Assets/_Project/Scenes/DetroitNeighborhood.unity");
            string reportPath = Arg("-closetReport", Path.GetFullPath("Recordings/ClosetAccess_2026-10-20/report.txt"));
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var report = new StringBuilder($"Scene {scenePath}\n");
            foreach (var spot in Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None).OrderBy(s => s.name))
            {
                if (spot.accessVolume == null) continue;
                var volume = spot.accessVolume as BoxCollider;
                Vector3 entry = spot.entryPoint ? spot.entryPoint.position : spot.transform.position;
                Vector3 chest = entry + Vector3.up * .05f + Vector3.up * .9f;
                bool inside = (spot.accessVolume.ClosestPoint(chest) - chest).sqrMagnitude <= .0001f;
                Vector3 entryLocal = spot.transform.InverseTransformPoint(entry);
                Vector3 volumeCentre = volume ? spot.transform.InverseTransformPoint(volume.transform.TransformPoint(volume.center)) : Vector3.zero;
                Vector3 hiddenLocal = spot.hiddenPoint ? spot.transform.InverseTransformPoint(spot.hiddenPoint.position) : Vector3.zero;
                var door = spot.GetComponentInChildren<BuiltInClosetDoor>(true);
                report.AppendLine($"{(inside ? "OK  " : "FAIL")} {spot.spotDisplayName} [{spot.name}] active={spot.gameObject.activeInHierarchy} volumeEnabled={spot.accessVolume.enabled && spot.accessVolume.gameObject.activeInHierarchy}");
                report.AppendLine($"     entry local {entryLocal:F2}  hidden local {hiddenLocal:F2}  volume centre local {volumeCentre:F2} size {(volume ? volume.size : Vector3.zero):F2} (volume scale {(volume ? volume.transform.lossyScale : Vector3.one):F2})");
                report.AppendLine($"     spot pos {spot.transform.position:F2} yaw {spot.transform.eulerAngles.y:F1}  door {(door ? door.name : "none")} slide={(door ? door.slideLeaves : false)}  dist entry->spot {Vector3.Distance(entry, spot.transform.position):F2}");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
            File.WriteAllText(reportPath, report.ToString());
            Debug.Log("[ClosetAccess]\n" + report);
        }
    }
}
#endif
