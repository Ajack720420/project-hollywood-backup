#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    public static class WorldModelAudit
    {
        public static void Run()
        {
            const string output="Recordings/WorldArt_2026-11-09/ModelReview";
            Directory.CreateDirectory(output);ShaderUtil.allowAsyncCompilation=false;
            var rows=new List<string>{"index,path,meshes,vertices,triangles,missingNormals,missingUV"};
            var preview=new PreviewRenderUtility();
            try
            {
                preview.camera.fieldOfView=32;preview.camera.nearClipPlane=.01f;preview.camera.farClipPlane=100000;
                preview.lights[0].intensity=1.4f;preview.lights[0].transform.rotation=Quaternion.Euler(45,35,0);
                preview.lights[1].intensity=.7f;preview.ambientColor=new Color(.35f,.35f,.35f);
                int index=0;
                foreach(var path in AssetDatabase.FindAssets("t:Model",new[]{"Assets"}).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p=>p))
                {
                    var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(!asset)continue;
                    var meshes=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToArray();
                    rows.Add($"{index},\"{path}\",{meshes.Length},{meshes.Sum(m=>(long)m.vertexCount)},{meshes.Sum(m=>(long)m.triangles.Length/3)},{meshes.Count(m=>m.normals.Length==0)},{meshes.Count(m=>m.uv.Length==0)}");
                    if(meshes.Length==0){index++;continue;}
                    var go=UnityEngine.Object.Instantiate(asset);go.hideFlags=HideFlags.HideAndDontSave;
                    preview.AddSingleGO(go);
                    var renderers=go.GetComponentsInChildren<Renderer>(true);if(renderers.Length==0){UnityEngine.Object.DestroyImmediate(go);index++;continue;}
                    var bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
                    float size=Mathf.Max(.01f,bounds.size.magnitude);
                    preview.camera.transform.position=bounds.center+new Vector3(1,.55f,-1).normalized*size*2;
                    preview.camera.transform.LookAt(bounds.center);
                    preview.BeginStaticPreview(new Rect(0,0,256,224));preview.camera.Render();
                    var image=preview.EndStaticPreview();File.WriteAllBytes(output+"/"+index.ToString("D3")+".png",image.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(go);index++;
                    if(index%25==0){File.WriteAllLines(output+"/models.csv",rows);Debug.Log("[ModelReview] "+index);}
                }
            }
            finally { preview.Cleanup();File.WriteAllLines(output+"/models.csv",rows); }
        }
    }
}
#endif
