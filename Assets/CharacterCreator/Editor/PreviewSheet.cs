using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SlopCreator.Characters.Editor
{
    /// <summary>A grid of preview cells rendered with one camera, filled left to right, top to bottom, saved as one PNG.</summary>
    sealed class PreviewSheet
    {
        readonly Texture2D _tex;
        readonly int _cw, _ch, _cols, _rows;
        readonly Camera _cam;
        readonly string _out, _tmp;
        int _next;

        public PreviewSheet(Camera cam, string outPath, int cols, int count, int cw, int ch)
        {
            _cam = cam;
            _out = outPath;
            _tmp = Path.Combine(Path.GetDirectoryName(outPath)!, "_cell.png");
            _cw = cw;
            _ch = ch;
            _cols = cols;
            _rows = Mathf.Max(1, (count + cols - 1) / cols);
            _tex = new Texture2D(cw * cols, ch * _rows, TextureFormat.RGB24, false);
            _tex.SetPixels(Enumerable.Repeat(new Color(0.25f, 0.25f, 0.26f), _tex.width * _tex.height).ToArray());
        }

        /// <summary>The next cell: the camera at target + from, looking at the target.</summary>
        public void Add(Vector3 target, Vector3 from, float fov)
        {
            _cam.fieldOfView = fov;
            _cam.transform.position = target + from;
            _cam.transform.LookAt(target);
            CharacterPipeline.Snap(_cam, _cw, _ch, _tmp);
            var cell = new Texture2D(2, 2);
            cell.LoadImage(File.ReadAllBytes(_tmp));
            _tex.SetPixels(_next % _cols * _cw, (_rows - 1 - _next / _cols) * _ch, _cw, _ch, cell.GetPixels());
            Object.DestroyImmediate(cell);
            _next++;
        }

        /// <summary>Leave a cell empty.</summary>
        public void Skip() => _next++;

        public void Save()
        {
            _tex.Apply();
            File.WriteAllBytes(_out, _tex.EncodeToPNG());
            Object.DestroyImmediate(_tex);
            File.Delete(_tmp);
            Debug.Log("[SlopCreator] wrote " + Path.GetFileName(_out));
        }

        /// <summary>A character wearing the recipe, relaxed, standing at x (the sheets keep out of each other's shadows).</summary>
        public static GameObject Spawn(Scene scene, CharacterRecipe r, HairLibrary lib, float x)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPipeline.PrefabPath(r.bodyType));
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.transform.position = new Vector3(x, 0f, 0f);
            CharacterRecipeApplier.Apply(go, r, lib);
            CreatorPose.Relax(go);
            HatHairClip.UpdatePose(go);
            return go;
        }

        public static Vector3 Bone(GameObject go, HumanBodyBones b) => go.GetComponent<Animator>().GetBoneTransform(b).position;
    }
}
