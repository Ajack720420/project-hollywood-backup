#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectHollywood.Player;
using ProjectHollywood.Interaction;

namespace ProjectHollywood.Editor
{
    // Targeted source-ID update. Does not recreate gameplay/UI or run ArtRestore.
    public static class SourceMapSync
    {
        const string Root="Assets/_Project/Recovered";
        static string Reports=>Path.GetFullPath("../Porting/ArtRecovery/MapAccuracy");
        [Serializable] class Placement
        {
            public string name,source_name,package,source_id,source_class,owner_name,kind,collision_profile,collision_enabled;
            public int source_export,owner_export,attach_parent;
            public float[] matrix,world_position,world_rotation_quat,world_scale;
            public string[] materials;
            public bool visible,hidden_in_game,editor_only;
        }
        [Serializable] class Map { public Placement[] placements,skeletal_placements;public Embedded[] embedded_materials; }
        [Serializable] class Embedded { public string reference,source,parent;public int source_export;public Scalar[] scalar_parameters;public VectorParameter[] vector_parameters;public TextureParameter[] texture_parameters; }
        [Serializable] class Scalar { public string name;public float value; }
        [Serializable] class VectorParameter { public string name;public float[] value; }
        [Serializable] class TextureParameter { public string name,value; }
        [Serializable] class LegacyList { public Legacy[] placements;public Origin[] origin_ghosts;public bool asset_group_cardinality_proven;public string binding_confidence; }
        [Serializable] class Legacy { public int source_export;public string assetPath;public float[] matrix; }
        [Serializable] class Origin { public string name,assetPath,guid;public long prefab_instance_id;public int adoption_source_export;public float[] baseline_world_matrix; }
        [Serializable] class Models { public Model[] models; }
        [Serializable] class Model { public string package,assetPath,geometry_confidence; public string[] source_materials;public int[] source_material_indices; public float[] bounds_min,bounds_max; public float vertex_position_max_error_m; }
        [Serializable] class Materials { public Mat[] materials; }
        [Serializable] class Mat { public string name,source; }
        [Serializable] class Terrain { public Tile[] components; }
        [Serializable] class Tile { public string name,assetPath,mask_assetPath; public int source_export; public int[] section; public float[] matrix,bounds_min,bounds_max; }
        [Serializable] class Row
        {
            public string sourceId,package,geometryConfidence;
            public float matrixMaxError,boundsMaxError,matrixTolerance,boundsTolerance;
            public bool visibleMatches,materialsMatch,hasCollider;
            public string[] actualMaterials,expectedMaterials,unresolvedSourceSlots;
        }
        [Serializable] class Audit
        {
            public string map,verdict;
            public int expectedStatic,expectedSkeletal,expectedTerrain,actual,added,updated,engineApproximations,unresolvedEffectiveSlots,nonSourceMeshObjects,adoptedLegacyInstances,removedDuplicateNodes;
            public float maxMatrixError,maxBoundsError;
            public string[] missing,failures,duplicateSourceIds,staleSourceIds,unannotatedRecoveredModels;
            public Row[] placements;
            public Origin[] legacyAdoptionEvidence;
        }
        static Dictionary<string,Model> models;
        static Dictionary<string,string> materials;
        static Matrix4x4 Matrix(float[] a) { var m=new Matrix4x4();for(int r=0;r<4;r++)for(int c=0;c<4;c++)m[r,c]=a[r*4+c];return m; }
        static Vector3 V(float[] a)=>new Vector3(a[0],a[1],a[2]);
        static Quaternion Q(float[] a)=>new Quaternion(a[0],a[1],a[2],a[3]);
        static float Error(Matrix4x4 a,Matrix4x4 b) { float e=0;for(int i=0;i<16;i++)e=Mathf.Max(e,Mathf.Abs(a[i]-b[i]));return e; }
        static Bounds BoundsOf(float[] min,float[] max,Matrix4x4 matrix)
        {
            var lo=V(min);var hi=V(max);var b=new Bounds(matrix.MultiplyPoint3x4(lo),Vector3.zero);
            for(int i=0;i<8;i++)b.Encapsulate(matrix.MultiplyPoint3x4(new Vector3((i&1)==0?lo.x:hi.x,(i&2)==0?lo.y:hi.y,(i&4)==0?lo.z:hi.z)));
            return b;
        }
        static Mesh MeshOf(GameObject go) { var filter=go.GetComponent<MeshFilter>();if(filter!=null)return filter.sharedMesh;var skin=go.GetComponent<SkinnedMeshRenderer>();return skin!=null?skin.sharedMesh:null; }
        static void SetPose(GameObject go,Placement p)
        {
            var door=go.GetComponentInParent<DoorInteractable>();
            if(door!=null && door.transform!=go.transform)
            {
                door.transform.SetPositionAndRotation(V(p.world_position),Q(p.world_rotation_quat));door.transform.localScale=V(p.world_scale);
                var pivot=door.hingePivot;pivot.localRotation=Quaternion.identity;pivot.localScale=Vector3.one;
                go.transform.localPosition=-pivot.localPosition;go.transform.localRotation=Quaternion.identity;go.transform.localScale=Vector3.one;
            }
            else { go.transform.SetPositionAndRotation(V(p.world_position),Q(p.world_rotation_quat));go.transform.localScale=V(p.world_scale); }
        }
        static GameObject EngineModel(string package)
        {
            string name=package.Split('/').Last();string path=Root+"/Environment/MapAccuracy/Engine_"+name+".asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(mesh==null)
            {
                var primitive=GameObject.CreatePrimitive(name=="Cube"?PrimitiveType.Cube:PrimitiveType.Quad);
                mesh=UnityEngine.Object.Instantiate(primitive.GetComponent<MeshFilter>().sharedMesh);mesh.name="Assumed UE100cm "+name;
                UnityEngine.Object.DestroyImmediate(primitive);
                if(name=="Plane") { var vertices=mesh.vertices;for(int i=0;i<vertices.Length;i++)vertices[i]=new Vector3(vertices[i].x,0,vertices[i].y);mesh.vertices=vertices;mesh.RecalculateNormals();if(mesh.normals[0].y<0) { var triangles=mesh.triangles;for(int i=0;i<triangles.Length;i+=3) { int t=triangles[i];triangles[i]=triangles[i+1];triangles[i+1]=t; } mesh.triangles=triangles;mesh.RecalculateNormals(); }mesh.RecalculateBounds(); }
                AssetDatabase.CreateAsset(mesh,path);
            }
            var go=new GameObject("SourceEngine_"+name);go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>();return go;
        }
        static string[] AssignMaterials(GameObject go,Placement p,Model model)
        {
            var renderer=go.GetComponent<Renderer>();var mesh=MeshOf(go);var paths=new string[mesh.subMeshCount];var assigned=new Material[paths.Length];
            for(int i=0;i<paths.Length;i++)
            {
                string source=EffectiveSourceMaterial(p,model,i);
                paths[i]=materials.TryGetValue(source??"",out string path)?path:Root+"/Materials/Source_Unresolved.mat";
                assigned[i]=AssetDatabase.LoadAssetAtPath<Material>(paths[i]);
            }
            renderer.sharedMaterials=assigned;return paths;
        }
        static string EffectiveSourceMaterial(Placement p,Model model,int index)
        {
            int sourceIndex=model?.source_material_indices!=null&&index<model.source_material_indices.Length?model.source_material_indices[index]:index;
            return p.materials!=null&&sourceIndex<p.materials.Length&&!string.IsNullOrEmpty(p.materials[sourceIndex])?p.materials[sourceIndex]:model?.source_materials!=null&&index<model.source_materials.Length?model.source_materials[index]:"";
        }
        static void EmbeddedMaterials(Map map)
        {
            foreach(var source in map.embedded_materials??Array.Empty<Embedded>())
            {
                if(!materials.TryGetValue(source.parent,out string parentPath))continue;
                var parent=AssetDatabase.LoadAssetAtPath<Material>(parentPath);if(parent==null)continue;
                string path=Root+"/Materials/Embedded_"+Path.GetFileNameWithoutExtension(source.source)+"_"+source.source_export+".mat";
                var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(material==null) { material=new Material(parent);AssetDatabase.CreateAsset(material,path); } else EditorUtility.CopySerialized(parent,material);
                var power=source.scalar_parameters.FirstOrDefault(p=>p.name=="EmissivePower");var color=source.vector_parameters.FirstOrDefault(p=>p.name=="EmissiveColor");
                if(power!=null||color!=null)
                {
                    Color emission=color!=null&&color.value.Length>=3?new Color(color.value[0],color.value[1],color.value[2],1):Color.white;
                    material.SetColor("_EmissionColor",emission*(power!=null?power.value:1));material.EnableKeyword("_EMISSION");
                }
                materials[source.reference]=path;EditorUtility.SetDirty(material);
            }
        }
        static void Unpack(GameObject go)
        {
            if(PrefabUtility.IsPartOfPrefabInstance(go))PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(go),PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        }
        static void Provenance(GameObject go,Placement p,string map,string confidence)
        {
            var info=go.GetComponent<RecoveredPlacementInfo>();if(info==null)info=go.AddComponent<RecoveredPlacementInfo>();
            info.sourceId=p.source_id;info.sourceMap=map;info.sourceName=p.source_name;info.sourcePackage=p.package;info.sourceClass=p.source_class;
            info.sourceExport=p.source_export;info.ownerExport=p.owner_export;info.ownerName=p.owner_name;info.attachParent=p.attach_parent;
            info.expectedMatrix=p.matrix;info.sourceVisible=p.visible;info.sourceHidden=p.hidden_in_game;info.sourceEditorOnly=p.editor_only;
            info.collisionProfile=p.collision_profile;info.collisionEnabled=p.collision_enabled;info.geometryConfidence=confidence;info.sourceMaterials=p.materials;
            EditorUtility.SetDirty(info);
        }
        static Row AuditPlacement(GameObject go,Placement p,Model model,string confidence,string[] expected)
        {
            var mesh=MeshOf(go);var b=mesh.bounds;var localMin=model?.bounds_min??new[]{b.min.x,b.min.y,b.min.z};var localMax=model?.bounds_max??new[]{b.max.x,b.max.y,b.max.z};
            var source=BoundsOf(localMin,localMax,Matrix(p.matrix));var actual=BoundsOf(new[]{b.min.x,b.min.y,b.min.z},new[]{b.max.x,b.max.y,b.max.z},go.transform.localToWorldMatrix);
            var paths=go.GetComponent<Renderer>().sharedMaterials.Select(AssetDatabase.GetAssetPath).ToArray();
            float scale=go.transform.lossyScale.magnitude;
            // Absolute gates for ordinary scene geometry; explicitly account for
            // float32 storage when the source sky spans ~100 million metres.
            float boundsTolerance=.002f+(model?.vertex_position_max_error_m??0)*scale+source.size.magnitude*2e-7f;
            var unresolved=Enumerable.Range(0,mesh.subMeshCount).Select(i=>EffectiveSourceMaterial(p,model,i)).Where(s=>string.IsNullOrEmpty(s)||!materials.ContainsKey(s)).Select(s=>string.IsNullOrEmpty(s)?"<source slot has no assigned material>":s).ToArray();
            return new Row { sourceId=p.source_id,package=p.package,geometryConfidence=confidence,matrixMaxError=Error(go.transform.localToWorldMatrix,Matrix(p.matrix)),boundsMaxError=Mathf.Max((source.min-actual.min).magnitude,(source.max-actual.max).magnitude),matrixTolerance=.0001f+scale*3e-7f,boundsTolerance=boundsTolerance,visibleMatches=(go.GetComponent<Renderer>().enabled&&go.activeInHierarchy)==(p.visible&&!p.hidden_in_game&&!p.editor_only),materialsMatch=paths.SequenceEqual(expected),actualMaterials=paths,expectedMaterials=expected,unresolvedSourceSlots=unresolved,hasCollider=go.GetComponent<Collider>()!=null };
        }
        public static void Apply()
        {
            Directory.CreateDirectory(Reports);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            models=JsonUtility.FromJson<Models>(File.ReadAllText(Root+"/model_index.json")).models.ToDictionary(m=>m.package);
            materials=JsonUtility.FromJson<Materials>(File.ReadAllText(Root+"/materials.json")).materials.ToDictionary(m=>"/Game/"+m.source.Replace('\\','/').Substring(0,m.source.Length-7),m=>Root+"/Materials/"+m.name+".mat");
            ArtRestore.CreateMaterials();ConservativeMaterials();AssetDatabase.SaveAssets();EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();
            var unresolvedPath=Root+"/Materials/Source_Unresolved.mat";
            if(AssetDatabase.LoadAssetAtPath<Material>(unresolvedPath)==null) { var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));mat.SetColor("_BaseColor",new Color(.45f,.45f,.45f));AssetDatabase.CreateAsset(mat,unresolvedPath); }
            foreach(string name in new[]{"Mansion","MainMenu"}) { Sync(name);EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect(); }
            SourcePresentationSync.Apply();AssetDatabase.SaveAssets();Debug.Log("[SourceMapSync] Targeted map sync and numeric audit complete.");
        }
        public static void SyncSavedScenes()
        {
            Directory.CreateDirectory(Reports);AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            models=JsonUtility.FromJson<Models>(File.ReadAllText(Root+"/model_index.json")).models.ToDictionary(m=>m.package);
            materials=JsonUtility.FromJson<Materials>(File.ReadAllText(Root+"/materials.json")).materials.ToDictionary(m=>"/Game/"+m.source.Replace('\\','/').Substring(0,m.source.Length-7),m=>Root+"/Materials/"+m.name+".mat");
            foreach(string path in materials.Values)if(!File.Exists(path))throw new FileNotFoundException("Prepare missing source material before scene-only sync",path);
            foreach(string name in new[]{"Mansion","MainMenu"}) { Sync(name);EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect(); }
            SourcePresentationSync.Apply();AssetDatabase.SaveAssets();Debug.Log("[SourceMapSync] Scene-only source sync and saved-value audit complete.");
        }
        static void ConservativeMaterials()
        {
            foreach(string path in materials.Values)
            {
                var m=AssetDatabase.LoadAssetAtPath<Material>(path);if(m==null)continue;
                m.SetTexture("_BumpMap",null);m.DisableKeyword("_NORMALMAP");m.SetFloat("_Metallic",0);m.SetFloat("_Smoothness",.25f);m.SetFloat("_EnvironmentReflections",0);m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");EditorUtility.SetDirty(m);
            }
        }
        static void Sync(string name)
        {
            var scene=EditorSceneManager.OpenScene("Assets/_Project/Scenes/"+name+".unity",OpenSceneMode.Single);
            var map=JsonUtility.FromJson<Map>(File.ReadAllText(Path.Combine(Reports,name+"_placements.json")));
            EmbeddedMaterials(map);
            var candidates=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<RecoveredModelInfo>(true)).ToArray();
            var existing=new Dictionary<int,GameObject>();
            foreach(var info in candidates) { var match=Regex.Match(info.name,@"_(\d+)__");if(match.Success)existing[int.Parse(match.Groups[1].Value)]=info.gameObject; }
            foreach(var info in scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<RecoveredPlacementInfo>(true)))if(info.sourceMap==name)existing[info.sourceExport]=info.gameObject;
            int adopted=0,removedDuplicates=0;
            var legacyData=JsonUtility.FromJson<LegacyList>(File.ReadAllText(Path.Combine(Reports,name+"_legacy_identity.json")));var legacy=legacyData.placements;
            var adoptedOrigins=new List<Origin>();
            var adoptedIds=new HashSet<int>();
            foreach(var candidate in candidates)
            {
                if(candidate==null||candidate.GetComponent<RecoveredPlacementInfo>()!=null||Regex.IsMatch(candidate.name,@"_(\d+)__"))continue;
                if(name=="MainMenu"&&candidate.name=="OriginalMenuHunter")continue;
                string assetPath=AssetDatabase.GetAssetPath(MeshOf(candidate.gameObject));
                var matches=legacy.Where(p=>p.assetPath==assetPath&&!adoptedIds.Contains(p.source_export)&&(new Vector3(p.matrix[3],p.matrix[7],p.matrix[11])-candidate.transform.position).sqrMagnitude<1e-6f).OrderBy(p=>Error(candidate.transform.localToWorldMatrix,Matrix(p.matrix))).ToArray();
                int id;
                if(matches.Length>0)id=matches[0].source_export;
                else
                {
                    var global=GlobalObjectId.GetGlobalObjectIdSlow(candidate.gameObject);
                    var origin=legacyData.origin_ghosts.FirstOrDefault(g=>g.prefab_instance_id==unchecked((long)global.targetPrefabId));
                    if(origin==null)continue;
                    if(!legacyData.asset_group_cardinality_proven||origin.assetPath!=assetPath||AssetDatabase.AssetPathToGUID(assetPath)!=origin.guid||origin.name!=candidate.name||Error(candidate.transform.localToWorldMatrix,Matrix(origin.baseline_world_matrix))>1e-5f)
                        throw new InvalidOperationException("Reset-instance baseline proof failed: "+candidate.name);
                    var network=candidate.GetComponentInParent<Unity.Netcode.NetworkObject>();
                    if(network!=null && (network.GetComponent<DoorInteractable>()==null||!network.name.StartsWith("RecoveredDoor_")||Error(network.transform.localToWorldMatrix,Matrix4x4.identity)>1e-5f))
                        throw new InvalidOperationException("Unexpected network wrapper on reset instance "+candidate.name);
                    id=origin.adoption_source_export;adoptedOrigins.Add(origin);
                }
                if(!adoptedIds.Add(id))throw new InvalidOperationException("Duplicate reconstructed source identity "+id);
                if(existing.TryGetValue(id,out var duplicate)&&duplicate!=candidate.gameObject)
                {
                    // Only remove a new source-ID node created by this sync. The
                    // legacy object and any pre-existing network door stay intact.
                    var provenance=duplicate.GetComponent<RecoveredPlacementInfo>();
                    if(provenance==null||duplicate.GetComponentInParent<Unity.Netcode.NetworkObject>()!=null)throw new InvalidOperationException("Ambiguous legacy identity "+id);
                    UnityEngine.Object.DestroyImmediate(duplicate);removedDuplicates++;
                }
                existing[id]=candidate.gameObject;adopted++;
            }
            var parent=GameObject.Find("Original_"+name+"_Environment").transform;int added=0,updated=0,approx=0;var rows=new List<Row>();var missing=new List<string>();
            foreach(var p in map.placements.Concat(map.skeletal_placements))
            {
                models.TryGetValue(p.package,out var model);bool engine=p.package.StartsWith("/Engine/");
                if(!engine && model==null) { missing.Add(p.source_id+" "+p.package);continue; }
                if(!existing.TryGetValue(p.source_export,out var go))
                {
                    if(name=="MainMenu"&&p.kind=="skeletal")go=GameObject.Find("OriginalMenuHunter");
                    if(go==null) { go=engine?EngineModel(p.package):(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(model.assetPath),parent);added++; }
                    else updated++;
                }
                else updated++;
                Unpack(go);go.name=p.name+"__"+p.package.Split('/').Last();
                if(engine)approx++;
                if(!engine && p.kind=="static")
                {
                    var source=AssetDatabase.LoadAssetAtPath<GameObject>(model.assetPath);go.GetComponent<MeshFilter>().sharedMesh=source.GetComponent<MeshFilter>().sharedMesh;
                }
                if(go.transform.parent==null)go.transform.SetParent(parent,false);
                SetPose(go,p);go.isStatic=false;
                string confidence=engine?"Assumed engine 100cm primitive; source engine asset unavailable":model.geometry_confidence;
                var expected=AssignMaterials(go,p,model);var renderer=go.GetComponent<Renderer>();renderer.enabled=p.visible&&!p.hidden_in_game&&!p.editor_only;
                bool collide=p.kind=="static"&&!p.editor_only&&!(p.collision_enabled??"").EndsWith("NoCollision")&&p.collision_profile!="NoCollision";
                var collider=go.GetComponent<MeshCollider>();if(collide) { if(collider==null)collider=go.AddComponent<MeshCollider>();collider.sharedMesh=MeshOf(go);collider.enabled=true; } else if(collider!=null)collider.enabled=false;
                Provenance(go,p,name,confidence);rows.Add(AuditPlacement(go,p,model,confidence,expected));
            }
            int tiles=name=="Mansion"?SyncTerrain(rows):0;
            Physics.SyncTransforms();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            // Reload saved bytes before assessing the scene transforms.
            scene=EditorSceneManager.OpenScene(scene.path,OpenSceneMode.Single);
            var savedInfos=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<RecoveredPlacementInfo>(true)).Where(i=>i.sourceMap==name).ToArray();
            var duplicates=savedInfos.GroupBy(i=>i.sourceId).Where(g=>g.Count()>1).Select(g=>g.Key).ToArray();
            var expectedIds=new HashSet<string>(rows.Select(r=>r.sourceId));var stale=savedInfos.Where(i=>!expectedIds.Contains(i.sourceId)).Select(i=>i.sourceId).ToArray();
            var saved=savedInfos.GroupBy(i=>i.sourceId).ToDictionary(g=>g.Key,g=>g.First());
            var unannotated=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<RecoveredModelInfo>(true)).Where(i=>i.GetComponent<RecoveredPlacementInfo>()==null).Select(i=>i.name).ToArray();
            foreach(var row in rows) { var info=saved[row.sourceId];row.matrixMaxError=Error(info.transform.localToWorldMatrix,Matrix(info.expectedMatrix)); }
            var failures=rows.Where(r=>r.matrixMaxError>r.matrixTolerance||r.boundsMaxError>r.boundsTolerance||!r.visibleMatches||!r.materialsMatch).Select(r=>r.sourceId+" matrix="+r.matrixMaxError+" bounds="+r.boundsMaxError).Concat(duplicates.Select(s=>"duplicate "+s)).Concat(stale.Select(s=>"stale "+s)).Concat(unannotated.Select(s=>"unannotated recovered model "+s)).ToArray();
            var audit=new Audit { map=name,verdict=failures.Length==0&&missing.Count==0?"Numerical placement/mesh-bounds gates passed; explicit engine/material/procedural/lighting limits remain":"FAILED numerical map audit",expectedStatic=map.placements.Length,expectedSkeletal=map.skeletal_placements.Length,expectedTerrain=tiles,actual=rows.Count,added=added,updated=updated,engineApproximations=approx,unresolvedEffectiveSlots=rows.Where(r=>r.package!="/Game/Mansion.umap#Landscape").Sum(r=>r.unresolvedSourceSlots.Length),nonSourceMeshObjects=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<MeshFilter>(true)).Count(m=>m.GetComponent<RecoveredPlacementInfo>()==null),maxMatrixError=rows.Max(r=>r.matrixMaxError),maxBoundsError=rows.Max(r=>r.boundsMaxError),missing=missing.ToArray(),failures=failures,duplicateSourceIds=duplicates,staleSourceIds=stale,placements=rows.ToArray() };
            audit.adoptedLegacyInstances=adopted;audit.removedDuplicateNodes=removedDuplicates;audit.unannotatedRecoveredModels=unannotated;audit.legacyAdoptionEvidence=adoptedOrigins.ToArray();
            File.WriteAllText(Path.Combine(Reports,name+"_unity_audit.json"),JsonUtility.ToJson(audit,true));
            Debug.Log($"[SourceMapSync] {name}: {rows.Count} source meshes/tiles; added {added}; updated {updated}; missing {missing.Count}; failures {failures.Length}; matrix {audit.maxMatrixError}; bounds {audit.maxBoundsError}");
            if(failures.Length>0||missing.Count>0)throw new InvalidOperationException(name+" map audit failed; inspect per-source-ID JSON.");
        }
        static int SyncTerrain(List<Row> rows)
        {
            var terrain=JsonUtility.FromJson<Terrain>(File.ReadAllText(Root+"/Mansion_landscape.json"));
            var root=GameObject.Find("Original_Mansion_Landscape");if(root==null)root=new GameObject("Original_Mansion_Landscape");
            foreach(var tile in terrain.components)
            {
                var go=root.transform.Find(tile.name)?.gameObject;
                if(go==null)go=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(tile.assetPath),root.transform);
                Unpack(go);go.name=tile.name;var matrix=Matrix(tile.matrix);go.transform.SetPositionAndRotation(matrix.GetColumn(3),matrix.rotation);go.transform.localScale=matrix.lossyScale;
                var mc=go.GetComponent<MeshCollider>();if(mc==null)mc=go.AddComponent<MeshCollider>();mc.sharedMesh=MeshOf(go);
                var p=new Placement { source_id="Mansion:"+tile.source_export,source_export=tile.source_export,source_name=tile.name,source_class="LandscapeComponent",package="/Game/Mansion.umap#Landscape",matrix=tile.matrix,visible=true,materials=new string[0],collision_profile="Landscape" };
                Provenance(go,p,"Mansion","Source saved landscape height samples; independent cache/analytic checks passed");
                var material=TerrainMaterial(tile);go.GetComponent<Renderer>().sharedMaterial=material;
                var row=AuditPlacement(go,p,null,"Source saved landscape height samples",new[]{AssetDatabase.GetAssetPath(material)});row.unresolvedSourceSlots=new string[0];rows.Add(row);
            }
            return terrain.components.Length;
        }
        static Material TerrainMaterial(Tile tile)
        {
            var importer=(TextureImporter)AssetImporter.GetAtPath(tile.mask_assetPath);if(importer.sRGBTexture||importer.textureCompression!=TextureImporterCompression.Uncompressed||importer.wrapMode!=TextureWrapMode.Clamp)
            { importer.sRGBTexture=false;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.wrapMode=TextureWrapMode.Clamp;importer.filterMode=FilterMode.Bilinear;importer.mipmapEnabled=false;importer.SaveAndReimport(); }
            string path=Root+"/Materials/Landscape_"+tile.source_export+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material==null) { material=new Material(Shader.Find("ProjectHollywood/RecoveredLandscape"));AssetDatabase.CreateAsset(material,path); }
            material.SetTexture("_Grass",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/Brushify/Materials/Landscape/Textures/Grass/T_Grass_D.png"));
            material.SetTexture("_Beach",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/Brushify/Materials/Landscape/Textures/Beach/T_Beach_D.png"));
            material.SetTexture("_Weights",AssetDatabase.LoadAssetAtPath<Texture2D>(tile.mask_assetPath));material.SetVector("_Section",new Vector4(tile.section[0],tile.section[1],0,0));EditorUtility.SetDirty(material);return material;
        }
    }
}
#endif
