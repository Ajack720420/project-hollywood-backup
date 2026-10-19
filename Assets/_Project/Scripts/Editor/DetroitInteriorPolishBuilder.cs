#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ProjectHollywood.Interaction;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    /// <summary>Existing Flint PBR finishes; changes rendering only, preserving the furnished collision layout.</summary>
    public static class DetroitInteriorPolishBuilder
    {
        const string Assets="Assets/_Project/DetroitInteriorPolish";
        const string Evidence="../Porting/DetroitNeighborhood/InteriorPolish";
        const string RootName="08 Flint interior finishes and lighting";
        [Serializable] public class FlintSet {public string id,color,normal,ao,roughness,metallicSmoothness;public float[] tileMetres;}
        [Serializable] public class FlintSets {public FlintSet[] sets;}
        static Dictionary<string,FlintSet> sets;
        static readonly HashSet<Material> used=new HashSet<Material>();
        static readonly Dictionary<string,Material> materialCache=new Dictionary<string,Material>();
        static readonly Color[] WallTints={new Color(.94f,.91f,.85f),new Color(.91f,.93f,.86f),new Color(.93f,.92f,.89f),new Color(.89f,.92f,.95f),new Color(.95f,.90f,.88f),new Color(.95f,.92f,.86f),new Color(.88f,.93f,.91f),new Color(.92f,.94f,.88f)};
        static readonly Color[] AccentTints={new Color(.65f,.69f,.61f),new Color(.65f,.70f,.58f),new Color(.58f,.66f,.68f),new Color(.54f,.64f,.73f),new Color(.72f,.59f,.58f),new Color(.73f,.67f,.55f),new Color(.56f,.67f,.61f),new Color(.63f,.72f,.62f)};
        static int remapped,curtainPairs,trimPieces,sourceCopies;

        [MenuItem("ProjectHollywood/Detroit/Polish Interiors With Flint PBR")]
        public static void ApplyAndValidate()
        {
            Directory.CreateDirectory(Evidence);Directory.CreateDirectory(Assets+"/Materials");Directory.CreateDirectory(Assets+"/Meshes");
            string backup=Evidence+"/DetroitNeighborhood.before-interior-polish.unity";
            if(!File.Exists(backup))File.Copy(DetroitNeighborhoodBuilder.ScenePath,backup);
            var scene=EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);
            string before=CollisionSignature();File.WriteAllText(Evidence+"/collision_before.sha256",before);
            if(!File.Exists(Evidence+"/before/Home_01_LivingKitchen.png"))CaptureViews("before");
            var old=GameObject.Find(RootName);if(old)UnityEngine.Object.DestroyImmediate(old);
            var root=Group(null,RootName);used.Clear();materialCache.Clear();remapped=curtainPairs=trimPieces=sourceCopies=0;
            sets=JsonUtility.FromJson<FlintSets>(File.ReadAllText(Assets+"/flint_materials.json")).sets.ToDictionary(x=>x.id);
            ValidateSourceImporters();
            var homes=Homes();var lots=GameObject.Find("02 Modular Detroit lots").transform;
            AssetDatabase.StartAssetEditing();
            try
            {
                for(int i=0;i<homes.Length;i++)
                {
                    var home=homes[i];var house=lots.GetChild(i).Find("HOUSE");
                    var layer=Group(root,"Home "+(i+1).ToString("00")+" interior finish");layer.SetPositionAndRotation(home.position,home.rotation);
                    FinishHome(house,home,layer,i);
                }
            }
            finally{AssetDatabase.StopAssetEditing();}
            DetroitHorrorPresentation.ApplyNightLighting();
            AssetDatabase.SaveAssets();Physics.SyncTransforms();
            if(CollisionSignature()!=before)throw new InvalidOperationException("Interior rendering pass changed existing collision geometry or enabled state.");
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            try
            {
                DetroitNeighborhoodBuilder.Validate();DetroitWildernessBuilder.ValidatePerimeter();DetroitPolishBuilder.ValidateDestinations();
                DetroitHouseholdDressingBuilder.ValidateFurnishing();DetroitHouseholdDressingBuilder.ValidateHouseholdContents();
                ValidateSavedInterior(before);
            }
            finally{CaptureViews("after");}
            var decoration=GameObject.Find(RootName);var visualFilters=decoration.GetComponentsInChildren<MeshFilter>(true);
            int visualTriangles=visualFilters.Sum(f=>f.sharedMesh.triangles.Length/3);
            File.WriteAllText(Evidence+"/applied.txt",$"Homes: {homes.Length}\nFurniture renderers remapped: {remapped}\nWindow curtain pairs: {curtainPairs}\nTrim/tile finish pieces: {trimPieces}\nVisual meshes copied for metric UV/tangents: {sourceCopies}\nMaterials used: {used.Count}\nNew decoration renderers: {visualFilters.Length}\nNew decoration triangles: {visualTriangles}\nNew decoration colliders: {decoration.GetComponentsInChildren<Collider>(true).Length}\nReflection environment: preserved neighborhood skybox; no added local probes\nOriginal colliders unchanged: {before}\nNo custom artwork generated; existing Flint maps retained.\n");
            Debug.Log("[DetroitInterior] Saved Flint PBR interior pass and all rendering/access/collision gates passed.");
        }
        static Transform[] Homes()=>GameObject.Find("07 Furnished households and daily life").transform.Cast<Transform>().Where(t=>t.name.StartsWith("Home ")).ToArray();
        static Transform Group(Transform parent,string name){var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
        static Texture2D Texture(string path)=>string.IsNullOrEmpty(path)?null:AssetDatabase.LoadAssetAtPath<Texture2D>(path)??throw new InvalidOperationException("Missing Flint 2D map "+path);
        static Material Finish(string id,string name,Color tint,Vector2? scale=null,float normal=.5f,bool twoSided=false,bool emission=false)
        {
            if(materialCache.TryGetValue(name,out var cached))return cached;
            var entry=sets[id];var shader=Shader.Find("Universal Render Pipeline/Lit");if(!shader)throw new InvalidOperationException("URP Lit missing.");
            string path=Assets+"/Materials/"+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);bool create=!mat;if(create)mat=new Material(shader);
            mat.shader=shader;mat.shaderKeywords=Array.Empty<string>();mat.enableInstancing=true;mat.SetFloat("_WorkflowMode",1);mat.SetFloat("_Surface",0);mat.SetFloat("_AlphaClip",0);
            mat.SetFloat("_Metallic",0);mat.SetFloat("_Smoothness",1);mat.SetFloat("_BumpScale",normal);mat.SetFloat("_Cull",twoSided?0:2);mat.doubleSidedGI=twoSided;
            mat.SetColor("_BaseColor",tint);mat.SetColor("_Color",tint);
            var uv=scale??new Vector2(1/entry.tileMetres[0],1/entry.tileMetres[1]);
            foreach(var pair in new[]{new[]{"_BaseMap",entry.color},new[]{"_BumpMap",entry.normal},new[]{"_MetallicGlossMap",entry.metallicSmoothness},new[]{"_OcclusionMap",entry.ao}})
            {mat.SetTexture(pair[0],Texture(pair[1]));mat.SetTextureScale(pair[0],uv);}
            mat.EnableKeyword("_NORMALMAP");mat.EnableKeyword("_METALLICSPECGLOSSMAP");if(!string.IsNullOrEmpty(entry.ao))mat.EnableKeyword("_OCCLUSIONMAP");
            mat.SetFloat("_OcclusionStrength",id=="Plaster001"?.25f:.75f);
            mat.globalIlluminationFlags=emission?MaterialGlobalIlluminationFlags.BakedEmissive:MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            if(emission){mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",new Color(1,.9f,.74f)*1.6f);}else mat.SetColor("_EmissionColor",Color.black);
            if(create)AssetDatabase.CreateAsset(mat,path);EditorUtility.SetDirty(mat);used.Add(mat);materialCache[name]=mat;return mat;
        }
        static void FinishHome(Transform house,Transform home,Transform layer,int index)
        {
            string suffix="_Home"+(index+1).ToString("00");
            var wall=Finish("Plaster001","Flint_PaintedPlaster"+suffix,WallTints[index],Vector2.one*1.8f,.1f);
            var ceiling=Finish("Plaster001","Flint_Ceiling"+suffix,new Color(1,.99f,.97f),Vector2.one*2.2f,.06f);
            var trim=Finish("Plaster001","Flint_Trim"+suffix,new Color(.94f,.93f,.90f),Vector2.one*2,.08f);
            var accent=Finish("Plaster001","Flint_Accent"+suffix,AccentTints[index],Vector2.one*1.8f,.1f);
            var floor=Finish("WoodFloor054","Flint_Parquet"+suffix,index%3==0?new Color(.94f,.90f,.83f):Color.white,normal:.65f);
            var kitchen=Finish("Tiles139","Flint_KitchenFloor"+suffix,new Color(.96f,.96f,.91f),normal:.65f);
            var tile=Finish("Tiles002","Flint_BathTile"+suffix,index%2==0?new Color(.84f,.93f,.89f):new Color(.94f,.94f,.89f),normal:.65f);
            foreach(var filter in house.GetComponentsInChildren<MeshFilter>(true))
            {
                bool liner=filter.name.IndexOf("lining",StringComparison.OrdinalIgnoreCase)>=0||filter.name.IndexOf("liner",StringComparison.OrdinalIgnoreCase)>=0;
                if(liner||filter.name=="Ground floor ceiling"||filter.name=="Room divider")
                {MetricMesh(filter,home,filter.name+suffix);filter.GetComponent<Renderer>().sharedMaterial=filter.name=="Ground floor ceiling"?ceiling:filter.name=="Room divider"?accent:wall;}
            }
            foreach(Transform child in home)
            {
                if(child.name=="Timber floor finish"||child.name=="Kitchen tile finish"||child.name=="Bathroom tile finish")
                {var mf=child.GetComponent<MeshFilter>();MetricMesh(mf,home,child.name+suffix);child.GetComponent<Renderer>().sharedMaterial=child.name=="Timber floor finish"?floor:child.name=="Kitchen tile finish"?kitchen:tile;}
                if(child.name=="Bathroom privacy partition")
                {MetricMesh(child.GetComponent<MeshFilter>(),home,child.name+child.localPosition.x.ToString("F2")+suffix);child.GetComponent<Renderer>().sharedMaterial=wall;}
            }
            RemapFurniture(home,index);
            Baseboards(home,layer,trim);
            DecorBox(layer,"Bathroom inner tile front",new Vector3(1.28f,.58f,7.807f),new Vector3(2.12f,1.1f,.009f),tile,home);
            DecorBox(layer,"Bathroom inner tile return",new Vector3(3.543f,.58f,8.85f),new Vector3(.009f,1.1f,2.06f),tile,home);
            DecorBox(layer,"Bathroom tile cap front",new Vector3(1.28f,1.15f,7.816f),new Vector3(2.14f,.035f,.035f),trim,home);
            DecorBox(layer,"Bathroom tile cap return",new Vector3(3.534f,1.15f,8.85f),new Vector3(.035f,.035f,2.08f),trim,home);
            Backsplash(house,home,layer,tile);
            Curtains(house,home,layer,index);
            InteriorLighting(house,home,layer,index);
        }
        static void RemapFurniture(Transform home,int index)
        {
            foreach(var group in home.GetComponentsInChildren<LODGroup>(true))foreach(var renderer in group.GetComponentsInChildren<Renderer>(true))
            {
                var slots=renderer.sharedMaterials;bool changed=false;
                for(int slot=0;slot<slots.Length;slot++)
                {
                    var original=slots[slot];if(!original||original.name.StartsWith("Flint_"))continue;
                    string id=original.name.Split(new[]{"__palette"},StringSplitOptions.None)[0];string source=null;float normal=.6f;
                    if(id=="DHI_oak"||id=="DHI_walnut"||id=="DHI_oak_joinery")source="Wood095";
                    else if(id=="DHI_counter")source="AIGenTerrazzo001";
                    else if(id=="DHI_ceramic"||id=="DMH12_Ceramic_White")source="Porcelain001";
                    else if(id=="DHI_linen"||id=="DHI_fabric"||id=="DHI_navy")
                    {
                        bool stripeAccent=(group.name.StartsWith("bed")&&(index==2||index==6))||(group.name.StartsWith("dining_chair")&&index%3==1);
                        if(stripeAccent)source="Fabric076";
                    }
                    else if(id=="DHI_rug")source="Carpet001";
                    else if(id=="DMH5_Stitched_Leather")source="AIGenLeather001";
                    if(source==null)continue;
                    Color tint=Color.white;Vector2 uv=Vector2.one;
                    if(source=="Wood095")tint=Color.Lerp(original.GetColor("_BaseColor"),Color.white,.68f);
                    if(source=="Fabric076"){tint=Color.Lerp(original.GetColor("_BaseColor"),Color.white,.7f);uv=Vector2.one*2;}
                    if(source=="Carpet001"){tint=new Color(.58f,.51f,.44f);uv=Vector2.one*3;normal=.85f;}
                    slots[slot]=Finish(source,"Flint_"+id+"_Home"+(index+1).ToString("00"),tint,uv,normal);changed=true;
                }
                if(changed){renderer.sharedMaterials=slots;renderer.reflectionProbeUsage=ReflectionProbeUsage.BlendProbes;remapped++;}
            }
        }
        static Mesh SaveMesh(Mesh mesh,string name)
        {
            string safe=string.Concat(name.Select(c=>char.IsLetterOrDigit(c)||c=='_'?c:'_'));string path=Assets+"/Meshes/"+safe+".asset";
            var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(old){EditorUtility.CopySerialized(mesh,old);UnityEngine.Object.DestroyImmediate(mesh);EditorUtility.SetDirty(old);return old;}
            mesh.name=safe;AssetDatabase.CreateAsset(mesh,path);return mesh;
        }
        static void MetricMesh(MeshFilter filter,Transform home,string name)
        {
            if(!filter||!filter.sharedMesh)return;
            var mesh=UnityEngine.Object.Instantiate(filter.sharedMesh);var vertices=mesh.vertices;var normals=mesh.normals;var uv=new Vector2[vertices.Length];
            for(int i=0;i<vertices.Length;i++)
            {
                var p=home.InverseTransformPoint(filter.transform.TransformPoint(vertices[i]));var n=home.InverseTransformDirection(filter.transform.TransformDirection(normals[i]));
                uv[i]=Mathf.Abs(n.y)>.55f?new Vector2(p.x,p.z):Mathf.Abs(n.x)>.55f?new Vector2(p.z,p.y):new Vector2(p.x,p.y);
            }
            mesh.uv=uv;mesh.RecalculateTangents();filter.sharedMesh=SaveMesh(mesh,name);sourceCopies++;
        }
        static void DecorBox(Transform layer,string name,Vector3 at,Vector3 size,Material material,Transform home)
        {
            var go=ProjectSetup.CreateStaticBox(layer,name,at,size,material);foreach(var c in go.GetComponents<Collider>())UnityEngine.Object.DestroyImmediate(c);
            MetricMesh(go.GetComponent<MeshFilter>(),home,layer.name+"_"+name+"_"+at.x.ToString("F2")+"_"+at.z.ToString("F2"));trimPieces++;
        }
        static void Baseboards(Transform home,Transform layer,Material material)
        {
            var doors=UnityEngine.Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None);
            for(int side=0;side<4;side++)
            {
                bool alongX=side<2;float length=alongX?9:10;var gaps=new List<Vector2>();
                foreach(var door in doors)
                {
                    float width=door.hingePivot.GetChild(0).localScale.x+.06f;var a=home.InverseTransformPoint(door.transform.position);var b=home.InverseTransformPoint(door.transform.position+door.transform.right*width);
                    if(Mathf.Abs(a.y)>.4f)continue;float plane=alongX?a.z:a.x,target=side==0?0:side==1?10:side==2?0:9;
                    if(Mathf.Abs(plane-target)>.26f)continue;float p=alongX?a.x:a.z,q=alongX?b.x:b.z;gaps.Add(new Vector2(Mathf.Min(p,q)-.12f,Mathf.Max(p,q)+.12f));
                }
                float cursor=.12f;gaps.Add(new Vector2(length-.12f,length));
                foreach(var gap in gaps.OrderBy(g=>g.x))
                {
                    float end=Mathf.Clamp(gap.x,.12f,length-.12f);
                    if(end-cursor>.08f)
                    {
                        float mid=(cursor+end)*.5f;var p=alongX?new Vector3(mid,.065f,side==0?.105f:9.895f):new Vector3(side==2?.105f:8.895f,.065f,mid);
                        DecorBox(layer,"Painted skirting "+side,p,alongX?new Vector3(end-cursor,.13f,.035f):new Vector3(.035f,.13f,end-cursor),material,home);
                    }
                    cursor=Mathf.Max(cursor,gap.y);
                }
            }
        }
        static bool OpaqueSupport(Transform home,Vector3 local)
        {
            var from=home.TransformPoint(local+Vector3.right*.12f);var direction=home.TransformDirection(Vector3.left);
            return Physics.Raycast(from,direction,out var hit,.5f,~0,QueryTriggerInteraction.Ignore)&&hit.collider.name!="Window collision";
        }
        static void Backsplash(Transform house,Transform home,Transform layer,Material material)
        {
            for(int column=0;column<10;column++)for(int row=0;row<2;row++)
            {
                var p=new Vector3(.115f,1.12f+row*.25f,5.05f+column*.25f);
                if(!new[]{new Vector3(0,-.115f,-.115f),new Vector3(0,-.115f,.115f),new Vector3(0,.115f,-.115f),new Vector3(0,.115f,.115f)}.All(o=>OpaqueSupport(home,p+o)))continue;
                DecorBox(layer,"Kitchen backsplash "+column+"_"+row,p,new Vector3(.008f,.25f,.25f),material,home);
            }
        }
        static void Curtains(Transform house,Transform home,Transform layer,int index)
        {
            var cloth=Finish("Fabric076","Flint_Curtain_Home"+(index+1).ToString("00"),Color.Lerp(WallTints[index],Color.white,.6f),Vector2.one,.55f,true);
            var rod=AssetDatabase.LoadAssetAtPath<Material>("Assets/DetroitModularHomes2026/Generated/Materials/DHI_black_metal.mat");
            int window=0;
            foreach(var c in house.GetComponentsInChildren<BoxCollider>().Where(c=>c.name=="Window collision"))
            {
                var local=home.InverseTransformPoint(c.bounds.center);if(local.y>2.35f||c.size.x<.7f)continue;
                var inward=-c.transform.forward;var at=c.bounds.center+inward*.18f+Vector3.up*(c.size.y*.5f+.12f);
                float top=Mathf.Min(home.InverseTransformPoint(at).y,2.49f);at=home.TransformPoint(new Vector3(home.InverseTransformPoint(at).x,top,home.InverseTransformPoint(at).z));
                var frame=Group(layer,"Curtain window "+(++window));frame.SetPositionAndRotation(at,Quaternion.LookRotation(inward));
                float panelWidth=Mathf.Clamp(c.size.x*.18f,.18f,.32f),height=Mathf.Clamp(top-.42f,.8f,2.05f);
                foreach(int sign in new[]{-1,1})
                {
                    var panel=Group(frame,"Pleated cloth "+sign).gameObject;panel.transform.localPosition=Vector3.right*(sign*(c.size.x*.5f-panelWidth*.2f));
                    const int folds=24;var v=new Vector3[(folds+1)*2];var uv=new Vector2[v.Length];var triangles=new int[folds*6];
                    for(int n=0;n<=folds;n++){float t=(float)n/folds;float z=Mathf.Sin(t*Mathf.PI*8)*.026f;v[n*2]=new Vector3((t-.5f)*panelWidth,0,z);v[n*2+1]=new Vector3((t-.5f)*panelWidth,-height,z+.012f);uv[n*2]=new Vector2(t,0);uv[n*2+1]=new Vector2(t,height*1.6f);if(n<folds){int k=n*6,a=n*2;triangles[k]=a;triangles[k+1]=a+1;triangles[k+2]=a+2;triangles[k+3]=a+2;triangles[k+4]=a+1;triangles[k+5]=a+3;}}
                    var mesh=new Mesh{vertices=v,uv=uv,triangles=triangles};mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
                    panel.AddComponent<MeshFilter>().sharedMesh=SaveMesh(mesh,layer.name+"_Curtain_"+window+"_"+sign);var renderer=panel.AddComponent<MeshRenderer>();renderer.sharedMaterial=cloth;renderer.shadowCastingMode=ShadowCastingMode.TwoSided;panel.isStatic=true;
                }
                var pole=ProjectSetup.CreateStaticBox(frame,"Curtain pole",new Vector3(0,.04f,0),new Vector3(c.size.x+.23f,.025f,.025f),rod);UnityEngine.Object.DestroyImmediate(pole.GetComponent<Collider>());curtainPairs++;
            }
        }
        static void InteriorLighting(Transform house,Transform home,Transform layer,int index)
        {
            var old=house.Find("Warm interior light");if(old){var l=old.GetComponent<Light>();l.intensity=.12f;l.color=new Color(1,.94f,.85f);}
            var fixture=Finish("Porcelain001","Flint_LuminousFixture",new Color(1,.98f,.93f),normal:.15f,emission:true);
            foreach(var p in new[]{new Vector3(2.1f,2.48f,2.6f),new Vector3(1.8f,2.48f,6.15f),new Vector3(6.6f,2.4f,2.25f),new Vector3(6.3f,2.48f,8.1f)})
            {
                var t=Group(layer,"Interior downward light "+p.z.ToString("F1"));t.localPosition=p;t.localRotation=Quaternion.Euler(90,0,0);var light=t.gameObject.AddComponent<Light>();light.type=LightType.Spot;light.range=5;light.spotAngle=112;light.innerSpotAngle=78;light.intensity=1.4f;light.color=new Color(1,.95f,.87f);light.shadows=LightShadows.Soft;light.shadowStrength=.7f;light.shadowBias=.035f;light.shadowNormalBias=.12f;light.shadowResolution=LightShadowResolution.Low;
                if(p.z!=2.25f)DecorBox(layer,"Small ceiling luminaire",p+Vector3.up*.055f,new Vector3(.25f,.035f,.25f),fixture,home);
            }
            foreach(var lamp in home.GetComponentsInChildren<LODGroup>(true).Where(g=>g.name.StartsWith("table_lamp")))
            {
                var renderers=lamp.GetLODs()[0].renderers;var bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
                var t=Group(layer,"Warm table lamp glow");t.position=new Vector3(bounds.center.x,bounds.max.y-.15f,bounds.center.z);var light=t.gameObject.AddComponent<Light>();light.type=LightType.Point;light.range=2.2f;light.intensity=.15f;light.color=new Color(1,.83f,.59f);light.shadows=LightShadows.None;
            }
            // Preserve the neighborhood environment reflections: local baked probes darken the existing stainless assets.
        }
        static void ValidateSourceImporters()
        {
            var lines=new List<string>();
            foreach(var e in sets.Values)foreach(var path in new[]{e.color,e.normal,e.ao,e.roughness,e.metallicSmoothness}.Where(p=>!string.IsNullOrEmpty(p)))
            {
                var importer=AssetImporter.GetAtPath(path) as TextureImporter;bool normal=path==e.normal;
                bool pass=Texture(path)&&importer&&importer.textureShape==TextureImporterShape.Texture2D&&importer.sRGBTexture==(path==e.color)&&importer.textureType==(normal?TextureImporterType.NormalMap:TextureImporterType.Default);
                lines.Add((pass?"PASS ":"FAIL ")+path);if(!pass)throw new InvalidOperationException("Incorrect Flint map type/color space "+path);
            }
            File.WriteAllLines(Evidence+"/pbr_source_imports.txt",lines);
        }
        static string CollisionSignature()
        {
            var lines=UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Select(c=>
            {
                var names=new List<string>();var t=c.transform;while(t){names.Add(t.name+"#"+t.GetSiblingIndex());t=t.parent;}
                string shape=c is BoxCollider b?"box "+b.center.ToString("F5")+b.size.ToString("F5"):c is MeshCollider m?"mesh "+m.sharedMesh.vertexCount+" "+m.sharedMesh.bounds.ToString("F5")+" "+m.convex:c is CapsuleCollider cap?"capsule "+cap.radius+" "+cap.height:c.GetType().Name;
                return string.Join("/",names)+" "+c.enabled+" "+c.isTrigger+" "+c.transform.position.ToString("F5")+c.transform.rotation.ToString("F5")+c.transform.lossyScale.ToString("F5")+shape;
            }).OrderBy(x=>x);
            using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",lines)))).Replace("-","").ToLowerInvariant();
        }
        static void ValidateSavedInterior(string before)
        {
            var lines=new List<string>();var failures=new List<string>();string after=CollisionSignature();File.WriteAllText(Evidence+"/collision_after.sha256",after);
            Action<bool,string> check=(pass,name)=>{lines.Add((pass?"PASS ":"FAIL ")+name);if(!pass)failures.Add(name);};
            check(before==after,"Existing collision transforms, shapes and enabled states unchanged after saved-scene reload");
            check(UnityEngine.Object.FindObjectsByType<NetworkObject>(FindObjectsSortMode.None).Length==52,"Original 52 network objects retained");
            check(GameObject.Find("07 Furnished households and daily life").GetComponentsInChildren<LODGroup>(true).Length==416,"All416furniture instances retained");
            foreach(var home in Homes())
            {
                foreach(var floor in home.GetComponentsInChildren<MeshFilter>().Where(f=>f.name.EndsWith("floor finish")||f.name.EndsWith("tile finish")))check(floor.sharedMesh.tangents.Length==floor.sharedMesh.vertexCount,home.name+" / "+floor.name+" metric UV/tangent basis");
            }
            foreach(var mat in used)
            {
                bool pass=mat&&mat.shader.name=="Universal Render Pipeline/Lit"&&mat.GetTexture("_BaseMap") is Texture2D&&mat.GetTexture("_BumpMap") is Texture2D&&mat.GetTexture("_MetallicGlossMap") is Texture2D&&mat.GetFloat("_Metallic")==0&&mat.GetFloat("_Smoothness")==1;
                check(pass,"Flint full PBR bindings / "+mat.name);
            }
            check(GameObject.Find(RootName).GetComponentsInChildren<ReflectionProbe>(true).Length==0,"Preserved environment reflections; no added interior probes");
            check(GameObject.Find(RootName).GetComponentsInChildren<Collider>(true).Length==0,"New interior decoration is visual only");
            var luminous=AssetDatabase.LoadAssetAtPath<Material>(Assets+"/Materials/Flint_LuminousFixture.mat");check(luminous&&luminous.IsKeywordEnabled("_EMISSION"),"Ceiling fixture emission survives material import");
            lines.Add("Failures: "+failures.Count);File.WriteAllLines(Evidence+"/interior_validation.txt",lines);if(failures.Count>0)throw new InvalidOperationException(string.Join("; ",failures));
        }
        public static void CaptureViews(string phase)
        {
            var camera=Camera.main;var homes=Homes();string output=Evidence+"/"+phase;
            var oldPosition=camera.transform.position;var oldRotation=camera.transform.rotation;float oldFov=camera.fieldOfView;
            try
            {
            for(int i=0;i<homes.Length;i++)
            {
                var h=homes[i];DetroitHouseholdLibraryBuilder.Capture(camera,output+$"/Home_{i+1:00}_LivingKitchen.png",h.TransformPoint(new Vector3(4.2f,1.7f,1)),h.TransformPoint(new Vector3(1.6f,1,4.4f)),83);
                DetroitHouseholdLibraryBuilder.Capture(camera,output+$"/Home_{i+1:00}_Bedroom.png",h.TransformPoint(new Vector3(4.7f,1.65f,6.3f)),h.TransformPoint(new Vector3(6.8f,.8f,8.6f)),73);
                if(i%2==1){EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();}
            }
            var bath=homes[0];DetroitHouseholdLibraryBuilder.Capture(camera,output+"/Bathroom.png",bath.TransformPoint(new Vector3(2.95f,1.6f,8.1f)),bath.TransformPoint(new Vector3(.85f,.9f,9.25f)),76);
            var dining=homes[3];DetroitHouseholdLibraryBuilder.Capture(camera,output+"/DiningLaundry.png",dining.TransformPoint(new Vector3(4.2f,1.7f,1)),dining.TransformPoint(new Vector3(7,1,3.7f)),80);
            }
            finally{camera.transform.SetPositionAndRotation(oldPosition,oldRotation);camera.fieldOfView=oldFov;}
        }
        public static void FinalizeReflectionFallback()
        {
            var scene=EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);
            string before=File.ReadAllText(Evidence+"/collision_before.sha256").Trim();
            if(CollisionSignature()!=before)throw new InvalidOperationException("Collision baseline changed before reflection fallback.");
            var mode=RenderSettings.defaultReflectionMode;float intensity=RenderSettings.reflectionIntensity;
            var custom=RenderSettings.customReflectionTexture;var skybox=RenderSettings.skybox;
            var probes=GameObject.Find(RootName).GetComponentsInChildren<ReflectionProbe>(true);
            foreach(var probe in probes)UnityEngine.Object.DestroyImmediate(probe.gameObject);
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            DetroitNeighborhoodBuilder.Validate();DetroitWildernessBuilder.ValidatePerimeter();DetroitPolishBuilder.ValidateDestinations();
            DetroitHouseholdDressingBuilder.ValidateFurnishing();DetroitHouseholdDressingBuilder.ValidateHouseholdContents();
            if(mode!=RenderSettings.defaultReflectionMode||intensity!=RenderSettings.reflectionIntensity||custom!=RenderSettings.customReflectionTexture||skybox!=RenderSettings.skybox)
                throw new InvalidOperationException("Existing global reflection environment changed.");
            sets=JsonUtility.FromJson<FlintSets>(File.ReadAllText(Assets+"/flint_materials.json")).sets.ToDictionary(x=>x.id);ValidateSourceImporters();
            used.Clear();foreach(var mat in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).SelectMany(r=>r.sharedMaterials).Where(m=>m&&AssetDatabase.GetAssetPath(m).StartsWith(Assets+"/Materials/")))used.Add(mat);
            ValidateSavedInterior(before);
            string applied=File.ReadAllText(Evidence+"/applied.txt");
            applied=applied.Replace("Static reflection cubemaps: 8 at128pixels, custom static mode, no runtime rebaking","Reflection environment: preserved neighborhood skybox; no added local probes");
            File.WriteAllText(Evidence+"/applied.txt",applied);
            File.WriteAllText(Evidence+"/reflection_fallback.txt",$"Removed added local probes: {probes.Length}\nGlobal reflection mode unchanged: {mode}\nGlobal reflection intensity unchanged: {intensity}\nGlobal skybox and custom reflection references unchanged\nOriginal steel/chrome/mirror materials unchanged\nValidated PBR materials in saved scene: {used.Count}\nFresh capture waits for editor frame updates after saved-scene reload.\n");
            double next=EditorApplication.timeSinceStartup+1.5;
            EditorApplication.CallbackFunction tick=null;
            tick=()=>
            {
                EditorApplication.QueuePlayerLoopUpdate();
                if(EditorApplication.timeSinceStartup<next)return;
                try
                {
                    EditorApplication.update-=tick;CaptureViews("after");
                    File.AppendAllText(Evidence+"/reflection_fallback.txt","PASS: 18 fresh saved-scene camera captures completed after editor frame updates.\n");
                    Debug.Log("[DetroitInterior] Preserved reflection environment; final saved-scene PBR/access/collision gates and 18 captures PASS.");
                    EditorApplication.Exit(0);
                }
                catch(Exception e){Debug.LogException(e);EditorApplication.update-=tick;EditorApplication.Exit(1);}
            };
            EditorApplication.update+=tick;
        }
    }
}
#endif
