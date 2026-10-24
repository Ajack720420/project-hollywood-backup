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
    // Batch tool for the scripted episode: every hiding spot (closet) with its entry point and the area it is in.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.EpisodeSurvey.Run -quit
    // Output: Recordings/Episode/survey.txt
    public static class EpisodeSurvey
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            var sb = new StringBuilder();
            foreach (var spot in Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Exclude).OrderBy(s => s.transform.position.z))
            {
                var entry = spot.entryPoint ? spot.entryPoint.position : spot.transform.position;
                var hidden = spot.hiddenPoint ? spot.hiddenPoint.position : spot.transform.position;
                sb.AppendLine($"{spot.spotDisplayName,-34} {spot.name,-44} at ({spot.transform.position.x:0.0},{spot.transform.position.y:0.0},{spot.transform.position.z:0.0}) entry ({entry.x:0.0},{entry.y:0.0},{entry.z:0.0}) hidden ({hidden.x:0.0},{hidden.y:0.0},{hidden.z:0.0})");
            }
            string path = Path.GetFullPath("Recordings/Episode/survey.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[EpisodeSurvey]\n" + sb);
        }
    }
}
#endif
