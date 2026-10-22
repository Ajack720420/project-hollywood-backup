#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    /// <summary>
    /// Brings the original mansion's underground club (Mansion.unity, package /Game/Club/) into Detroit under the moved
    /// mansion, in the same source frame the mansion copy uses, opens the lower-level wall that sealed its corridor and
    /// lights it. Re-runnable: the club root is rebuilt each time. Backup: Recordings/ClubPass_2026-10-21.
    /// </summary>
    public static class ClubPass
    {
        public const string RootName = "19 Mansion club — underground";
        const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        const string MansionRoot = "10 Original mansion — recovered architecture and interior";
        const string MansionFrame = "Recovered mansion pieces (source frame)";
        const string Seal = "Lower level seal where the excluded club corridor joined";
        const string Report = "Recordings/ClubPass_2026-10-21";
        // The club in the source scene (below the mansion's lower level, west of it).
        static readonly Bounds ClubSource = new Bounds(new Vector3(-78f, -9f, 12f), new Vector3(80f, 14f, 56f));

        public static void Apply()
        {
            var log = new StringBuilder();
            Directory.CreateDirectory(Report);
            string backup = Path.Combine(Report, "DetroitNeighborhood.before-club.unity");
            if (!File.Exists(backup)) File.Copy(ScenePath, backup);

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            // The club access, hospitality and atmosphere passes (Recordings/Club*_2026-10-21) build on this root, so a
            // re-run would throw their work away. Restore this pass's backup first if the import really must be redone.
            if (scene.GetRootGameObjects().Any(g => g.name == RootName))
            {
                Debug.LogError($"[ClubPass] '{RootName}' is already in the scene and later passes build on it; not re-importing.");
                return;
            }
            var mansion = scene.GetRootGameObjects().First(g => g.name == MansionRoot).transform;
            var frame = mansion.Find(MansionFrame);
            var club = new GameObject(RootName).transform;
            club.SetPositionAndRotation(frame.position, frame.rotation); club.localScale = frame.lossyScale;
            club.gameObject.AddComponent<IndoorShelter>();
            var pieces = new GameObject("Club pieces (source frame)").transform; pieces.SetParent(club, false);
            var lights = new GameObject("Club lights (source frame)").transform; lights.SetParent(club, false);

            var source = EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity", OpenSceneMode.Additive);
            int copied = 0, lit = 0;
            try
            {
                var env = source.GetRootGameObjects().First(g => g.name == "Original_Mansion_Environment").transform;
                foreach (Transform piece in env)
                {
                    var info = piece.GetComponentInChildren<RecoveredPlacementInfo>(true);
                    var filter = info ? info.GetComponent<MeshFilter>() : null;
                    var r = info ? info.GetComponent<Renderer>() : null;
                    if (!info || !filter || !filter.sharedMesh || !r || info.sourceHidden || info.sourceEditorOnly || info.sourceClass != "StaticMeshComponent") continue;
                    if (!(info.sourcePackage ?? "").Contains("/Game/Club/") || !ClubSource.Contains(r.bounds.center)) continue;
                    var copy = Object.Instantiate(piece.gameObject, pieces, false); copy.name = piece.name; copied++;
                }
                // The club's own lights (the mansion copy left all lights out); shadows off for the forward light budget.
                foreach (var light in source.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Light>(true)))
                {
                    if (light.type == LightType.Directional || !ClubSource.Contains(light.transform.position)) continue;
                    var copy = new GameObject("Club light " + light.name).AddComponent<Light>();
                    copy.transform.SetParent(lights, false);
                    copy.transform.localPosition = env.InverseTransformPoint(light.transform.position);
                    copy.transform.localRotation = Quaternion.Inverse(env.rotation) * light.transform.rotation;
                    copy.type = light.type; copy.color = light.color; copy.spotAngle = light.spotAngle;
                    copy.range = Mathf.Min(light.range, 12f); copy.intensity = Mathf.Clamp(light.intensity, 1.5f, 8f);
                    copy.shadows = LightShadows.None; lit++;
                }
            }
            finally { EditorSceneManager.CloseScene(source, true); }

            // Loose props and rugs lose collision (they snag the character controller), as in the mansion copy.
            int loose = 0;
            foreach (var c in pieces.GetComponentsInChildren<MeshCollider>(true))
            {
                var rr = c.GetComponent<Renderer>(); if (!rr) continue;
                var size = rr.bounds.size;
                bool rug = c.sharedMesh && c.sharedMesh.name.Contains("Rug") && size.y < .1f;
                if (Mathf.Max(size.x, size.y, size.z) < .45f || rug) { Object.DestroyImmediate(c); loose++; }
            }
            // No source lights: wash the floor with club colours so it isn't pitch black underground.
            if (lit == 0)
            {
                var colours = new[] { new Color(1f, .25f, .7f), new Color(.35f, .4f, 1f), new Color(1f, .6f, .25f), new Color(.3f, 1f, .9f) };
                int k = 0;
                for (float x = -108f; x <= -46f; x += 10f)
                    for (float z = -8f; z <= 32f; z += 10f)
                    {
                        var l = new GameObject("Club wash light").AddComponent<Light>();
                        l.transform.SetParent(lights, false); l.transform.localPosition = new Vector3(x, -6.2f, z);
                        l.type = LightType.Point; l.range = 11f; l.intensity = 4f; l.color = colours[k++ % colours.Length]; l.shadows = LightShadows.None;
                        lit++;
                    }
            }

            var seal = mansion.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == Seal);
            if (seal) seal.gameObject.SetActive(false);

            var all = pieces.GetComponentsInChildren<Renderer>(true);
            var b = all.Length > 0 ? all[0].bounds : new Bounds(club.position, Vector3.one);
            foreach (var r in all) b.Encapsulate(r.bounds);
            log.AppendLine($"club: {copied} pieces, {lit} lights, {loose} loose colliders removed, seal {(seal ? "opened" : "NOT FOUND")}");
            log.AppendLine($"club world bounds centre {b.center} size {b.size}");
            foreach (var (name, p) in new[] { ("centre floor", new Vector3(-78f, -10.2f, 12f)), ("corridor", new Vector3(-50f, -10.2f, 22f)), ("west floor", new Vector3(-100f, -10.2f, 12f)),
                ("north floor", new Vector3(-78f, -10.2f, 30f)), ("south floor", new Vector3(-78f, -10.2f, -6f)), ("east floor", new Vector3(-62f, -10.2f, 12f)) })
                log.AppendLine($"  {name}: source {p} -> world {pieces.TransformPoint(p)}");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(Path.Combine(Report, "club_pass.txt"), log.ToString());
            Debug.Log(log.ToString());
        }
    }
}
#endif
