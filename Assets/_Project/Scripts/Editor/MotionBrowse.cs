#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Rasterises stick-figure contact sheets straight from imported source FBX clips (no GPU, no rig needed)
    // so candidate clips can be reviewed by eye before they are added to the bake manifest.
    //   Unity -executeMethod ProjectHollywood.Editor.MotionBrowse.RunFromCommandLine -browseList <txt> -browseOut <prefix>
    // The list holds one FBX asset path per line; row order in the sheets follows the list.
    public static class MotionBrowse
    {
        private const int Frames = 6, TileW = 150, TileH = 190, Rows = 10;

        private static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        private static void Line(Texture2D t, int x0, int y0, int x1, int y1, Color c)
        {
            int dx = Mathf.Abs(x1 - x0), dy = Mathf.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx - dy;
            for (int guard = 0; guard < 2000; guard++)
            {
                for (int ox = 0; ox < 2; ox++) for (int oy = 0; oy < 2; oy++)
                {
                    int px = x0 + ox, py = y0 + oy;
                    if (px >= 0 && py >= 0 && px < t.width && py < t.height) t.SetPixel(px, py, c);
                }
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 > -dy) { err -= dy; x0 += sx; }
                if (e2 < dx) { err += dx; y0 += sy; }
            }
        }

        public static void RunFromCommandLine()
        {
            string listFile = Arg("-browseList"), prefix = Arg("-browseOut");
            AssetDatabase.Refresh();
            var paths = File.ReadAllLines(listFile).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var tposeGo = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MotionImportSettings.SourceFolder + "tpose.fbx"));
            var idx = tposeGo.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
            var fsInv = Quaternion.Inverse(MotionBake.Frame(idx));
            var map = MotionBake.BuildMap(); var set = new HashSet<string>(map.Select(m => m.src));
            var edges = new List<(Transform a, Transform b, Color c)>();
            foreach (var name in set)
            {
                var p = idx[name].parent; while (p != null && !set.Contains(p.name)) p = p.parent;
                if (p == null) continue;
                Color c = name.EndsWith("_l") ? new Color(0.1f, 0.3f, 0.95f) : name.EndsWith("_r") ? new Color(0.9f, 0.15f, 0.1f) : Color.black;
                edges.Add((p, idx[name], c));
            }
            int sheetIndex = 0;
            for (int start = 0; start < paths.Count; start += Rows)
            {
                var chunk = paths.Skip(start).Take(Rows).ToList();
                var sheet = new Texture2D(TileW * 2 * Frames, TileH * chunk.Count, TextureFormat.RGBA32, false);
                var bg = Enumerable.Repeat(new Color(0.93f, 0.93f, 0.9f), sheet.width * sheet.height).ToArray(); sheet.SetPixels(bg);
                for (int r = 0; r < chunk.Count; r++)
                {
                    var clip = AssetDatabase.LoadAllAssetsAtPath(chunk[r]).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
                    int yBase = (chunk.Count - 1 - r) * TileH;
                    if (clip == null) { Line(sheet, 5, yBase + 5, 200, yBase + 100, Color.magenta); continue; }
                    for (int f = 0; f < Frames; f++)
                    {
                        clip.SampleAnimation(tposeGo, clip.length * f / Frames);
                        Vector3 pelvis = fsInv * idx["pelvis"].position;
                        for (int view = 0; view < 2; view++)
                        {
                            int ox = (f * 2 + view) * TileW + TileW / 2;
                            Vector2Int P(Transform t)
                            {
                                Vector3 c = fsInv * t.position;
                                float h = view == 0 ? c.z - pelvis.z : c.x - pelvis.x;   // side view: forward -> right; front view: char right -> right
                                return new Vector2Int(ox + Mathf.RoundToInt(h * 62), yBase + 8 + Mathf.RoundToInt(c.y * 62));
                            }
                            foreach (var (a, b, c) in edges) { var pa = P(a); var pb = P(b); Line(sheet, pa.x, pa.y, pb.x, pb.y, c); }
                            Line(sheet, ox - TileW / 2 + 4, yBase + 8, ox + TileW / 2 - 4, yBase + 8, new Color(0.6f, 0.6f, 0.6f));
                        }
                    }
                    Line(sheet, 0, yBase, sheet.width - 1, yBase, new Color(0.3f, 0.3f, 0.3f));
                }
                sheet.Apply();
                string file = prefix + "_" + sheetIndex++ + ".png";
                File.WriteAllBytes(file, sheet.EncodeToPNG());
                Debug.Log("[MotionBrowse] " + file + " rows: " + string.Join(" | ", chunk.Select(Path.GetFileNameWithoutExtension)));
                UnityEngine.Object.DestroyImmediate(sheet);
            }
            UnityEngine.Object.DestroyImmediate(tposeGo);
        }
    }
}
#endif
