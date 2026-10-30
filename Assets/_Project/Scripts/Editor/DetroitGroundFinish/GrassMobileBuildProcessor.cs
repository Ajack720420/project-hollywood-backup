#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using ProjectHollywood.Config;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    /// <summary>Mobile player scenes only: keep every authored clump and pack its buffers before dependency collection.</summary>
    public sealed class GrassMobileBuildProcessor : IProcessSceneWithReport
    {
        public const string MaterialFolder=DetroitGroundFinish.AssetRoot+"/Materials";
        public int callbackOrder=>100;

        public void OnProcessScene(Scene scene,BuildReport report)
        {
            // Unity also calls scene processors for Play mode (null report); never rewrite editor play scenes.
            if(report==null||report.summary.platform!=BuildTarget.Android&&report.summary.platform!=BuildTarget.iOS) return;
            var stats=Process(scene);
            Debug.Log($"[MobileGrass] {scene.name}: {stats.lawnCells} lawn cells + {stats.woodlandCells} woodland cells; full authored coverage, packed {stats.meshes} meshes; {stats.packedBytes:N0} GPU bytes, no CPU mesh copies.");
        }

        [StructLayout(LayoutKind.Sequential,Pack=1)]
        struct Vertex
        {
            public Vector3 position;public Color32 color;public ushort u,v;
        }
        [Serializable] public sealed class ProcessingStats {public int lawnCells,woodlandCells,meshes;public long vertices,triangles,packedBytes,originalCoverageTriangles;public bool originalCoveragePreserved;}

        public static ProcessingStats Process(Scene scene)
        {
            var stats=new ProcessingStats();var packed=new Dictionary<Mesh,Mesh>();var materials=new Dictionary<Material,Material>();
            var groups=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<LODGroup>(true)).Where(g=>g.name.StartsWith("Living_lawn_",StringComparison.Ordinal)).ToArray();
            foreach(var group in groups)
            {
                var levels=group.GetLODs();if(levels.Length<2) continue;
                // Preserve the complete original lawn. Android savings come from buffer packing,
                // simpler lighting and a metre-based draw budget, never random holes in coverage.
                var kept=levels.Where(l=>l.renderers.Any(r=>r)).Take(1).ToArray();
                var keep=new HashSet<Renderer>(kept.SelectMany(l=>l.renderers));
                var discard=levels.SelectMany(l=>l.renderers).Where(r=>r&&!keep.Contains(r)).ToArray();
                group.SetLODs(kept);
                foreach(var renderer in discard) Object.DestroyImmediate(renderer.gameObject);
                foreach(var renderer in keep.OfType<MeshRenderer>()) Replace(renderer);
                group.fadeMode=LODFadeMode.None;group.animateCrossFading=false;group.RecalculateBounds();stats.lawnCells++;
            }
            // Woodland keeps its exact placement too; add native distance culling to its existing cells.
            var woods=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<MeshRenderer>(true))
                .Where(r=>r.enabled&&r.name.StartsWith("Grass patch ",StringComparison.Ordinal)&&!r.GetComponent<LODGroup>()).ToArray();
            foreach(var renderer in woods)
            {
                var filter=renderer.GetComponent<MeshFilter>();if(!filter||!filter.sharedMesh) continue;
                Replace(renderer);
                var group=renderer.gameObject.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.1f,new Renderer[]{renderer})});
                group.RecalculateBounds();group.fadeMode=LODFadeMode.None;stats.woodlandCells++;
            }
            foreach(var mesh in packed.Values)
            {
                stats.meshes++;stats.vertices+=mesh.vertexCount;stats.triangles+=(long)mesh.GetIndexCount(0)/3;
                stats.packedBytes+=(long)mesh.vertexCount*mesh.GetVertexBufferStride(0)+(long)mesh.GetIndexCount(0)*(mesh.indexFormat==IndexFormat.UInt16?2:4);
            }
            foreach(var source in packed.Keys) for(int sub=0;sub<source.subMeshCount;sub++) stats.originalCoverageTriangles+=(long)source.GetIndexCount(sub)/3;
            stats.originalCoveragePreserved=stats.originalCoverageTriangles==stats.triangles;
            if(!stats.originalCoveragePreserved) throw new BuildFailedException("Mobile grass changed original blade coverage.");
            foreach(var group in scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<LODGroup>(true)).Where(g=>GrassQualityController.IsPatch(g.name)))
                GrassQualityController.Configure(group,true,1,60,1);
            return stats;

            Mesh Packed(Mesh source)
            {
                if(packed.TryGetValue(source,out var cached)) return cached;
                return packed[source]=Pack(source);
            }
            Material MobileMaterial(Material source)
            {
                if(materials.TryGetValue(source,out var cached)) return cached;
                string key=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
                var material=AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder+"/Mobile_grass_"+key+".mat");
                if(!material) throw new BuildFailedException("Mobile grass material missing for "+source.name+". Run ProjectHollywood > Detroit > Prepare mobile grass assets before building.");
                return materials[source]=material;
            }
            void Replace(MeshRenderer renderer)
            {
                var filter=renderer.GetComponent<MeshFilter>();if(!filter||!filter.sharedMesh) return;
                filter.sharedMesh=Packed(filter.sharedMesh);renderer.sharedMaterial=MobileMaterial(renderer.sharedMaterial);ConfigureRenderer(renderer);
            }
        }

        static void ConfigureRenderer(MeshRenderer renderer)
        {
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=true;
            renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            // Avoid static batching copying our packed mesh into another combined CPU/GPU buffer.
            GameObjectUtility.SetStaticEditorFlags(renderer.gameObject,StaticEditorFlags.OccludeeStatic);
        }

        static Mesh Pack(Mesh source)
        {
            var vertices=source.vertices;var uv=source.uv;var colors=source.colors32;var indices=source.triangles;
            var data=new List<Vertex>();var triangles=new List<int>();var remap=new Dictionary<int,int>();
            // Copy every original triangle and exact vertex position. Only UV precision and unused
            // attributes change; no clump, blade card, height, footprint or local colour is removed.
            for(int j=0;j<indices.Length;j++)
            {
                int index=indices[j];
                if(!remap.TryGetValue(index,out int to))
                {
                    to=data.Count;remap[index]=to;var tex=uv.Length==vertices.Length?uv[index]:Vector2.zero;
                    data.Add(new Vertex{position=vertices[index],u=Mathf.FloatToHalf(tex.x),v=Mathf.FloatToHalf(tex.y),color=colors.Length==vertices.Length?colors[index]:new Color32(255,255,255,255)});
                }
                triangles.Add(to);
            }
            var mesh=new Mesh{name=source.name+" mobile",indexFormat=data.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            // Unity's interleaved attribute order is position, colour, UV: 12 + 4 + 4 bytes.
            mesh.SetVertexBufferParams(data.Count,new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
                new VertexAttributeDescriptor(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4),new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float16,2));
            if(Marshal.SizeOf<Vertex>()!=20||mesh.GetVertexBufferStride(0)!=20||mesh.GetVertexAttributeOffset(VertexAttribute.Color)!=12||mesh.GetVertexAttributeOffset(VertexAttribute.TexCoord0)!=16)
                throw new BuildFailedException("Unexpected mobile grass vertex layout.");
            mesh.SetVertexBufferData(data.ToArray(),0,0,data.Count,0);
            mesh.SetTriangles(triangles,0);mesh.bounds=source.bounds;mesh.UploadMeshData(true);return mesh;
        }

        [MenuItem("ProjectHollywood/Detroit/Prepare mobile grass assets")]
        public static void PrepareMaterials()
        {
            var shader=Shader.Find("ProjectHollywood/Mobile Lawn Blades");if(!shader) throw new InvalidOperationException("Mobile grass shader missing.");
            // These sources cover all lawn cells and the kit's woodland grass/weed variants. The
            // assets are only referenced by processed mobile build scenes, so desktop doesn't load them.
            var sources=AssetDatabase.FindAssets("t:Material",new[]{MaterialFolder,"Assets/DetroitHouseBuilder/Generated/Materials"})
                .Select(AssetDatabase.GUIDToAssetPath).Where(p=>p.EndsWith("/Living_lawn_blades.mat",StringComparison.Ordinal)||p.Contains("/GrassCard_V")||p.Contains("/WeedsCard_V"));
            foreach(var path in sources)
            {
                var source=AssetDatabase.LoadAssetAtPath<Material>(path);string key=AssetDatabase.AssetPathToGUID(path);
                string target=MaterialFolder+"/Mobile_grass_"+key+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(target);
                if(!material) {material=new Material(shader);AssetDatabase.CreateAsset(material,target);}else material.shader=shader;
                material.name="Mobile grass "+source.name;material.SetTexture("_BaseMap",source.GetTexture("_BaseMap"));
                material.SetColor("_RootColor",source.HasProperty("_RootColor")?source.GetColor("_RootColor"):new Color(.055f,.105f,.023f,1).gamma);
                material.SetColor("_TipColor",source.HasProperty("_TipColor")?source.GetColor("_TipColor"):new Color(.155f,.235f,.060f,1).gamma);
                material.SetFloat("_Cutoff",source.HasProperty("_Cutoff")?source.GetFloat("_Cutoff"):.4f);material.SetFloat("_Wind",.006f);
                GrassQualityController.ConfigureMaterial(material,1);material.enableInstancing=true;EditorUtility.SetDirty(material);
                var texture=source.GetTexture("_BaseMap");var importer=texture?AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture)) as TextureImporter:null;
                if(importer)
                {
                    var settings=importer.GetPlatformTextureSettings("Android");
                    if(!settings.overridden||settings.format!=TextureImporterFormat.ASTC_6x6||settings.maxTextureSize!=512)
                    {settings.overridden=true;settings.format=TextureImporterFormat.ASTC_6x6;settings.maxTextureSize=512;importer.SetPlatformTextureSettings(settings);importer.SaveAndReimport();}
                }
            }
            AssetDatabase.SaveAssets();
        }
    }
}
#endif
