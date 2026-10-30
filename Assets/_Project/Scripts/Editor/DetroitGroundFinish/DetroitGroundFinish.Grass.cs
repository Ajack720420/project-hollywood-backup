#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitGroundFinish
    {
        sealed class GrassCell
        {
            public readonly Dictionary<(Material,int),GrassMesh> meshes=new Dictionary<(Material,int),GrassMesh>();
        }
        sealed class GrassSource
        {
            public Mesh mesh;public Vector3[] vertices,normals;public Vector2[] uv;public Vector4[] tangents;public int[] indices;
            public GrassSource(Mesh mesh)
            {this.mesh=mesh;vertices=mesh.vertices;normals=mesh.normals;uv=mesh.uv;tangents=mesh.tangents;indices=mesh.triangles;}
        }
        // Grass has no tangent-space normal or secondary UV. Keeping those pavement attributes in
        // every blade doubled the editor's temporary memory, especially during repeat verification.
        sealed class GrassMesh
        {
            readonly Vector3 origin;readonly List<Vector3> vertices=new List<Vector3>(),normals=new List<Vector3>();
            readonly List<Vector2> uv=new List<Vector2>();readonly List<Color32> colors=new List<Color32>();readonly List<int> indices=new List<int>();
            public GrassMesh(Vector3 origin){this.origin=origin;}
            public void Instance(GrassSource source,Matrix4x4 matrix,Color32 color)
            {
                int start=vertices.Count;var normal=matrix.inverse.transpose;
                for(int i=0;i<source.vertices.Length;i++)
                {
                    vertices.Add(matrix.MultiplyPoint3x4(source.vertices[i])-origin);
                    var n=source.normals.Length==source.vertices.Length?normal.MultiplyVector(source.normals[i]).normalized:Vector3.up;
                    normals.Add(n.sqrMagnitude<.5f?Vector3.up:n);uv.Add(source.uv.Length==source.vertices.Length?source.uv[i]:Vector2.zero);colors.Add(color);
                }
                foreach(int i in source.indices) indices.Add(start+i);
            }
            public Mesh Mesh(string name)
            {
                var m=new Mesh{name=name,indexFormat=vertices.Count>65000?IndexFormat.UInt32:IndexFormat.UInt16};
                m.SetVertices(vertices);m.SetNormals(normals);m.SetUVs(0,uv);m.SetColors(colors);m.SetTriangles(indices,0);m.RecalculateBounds();return m;
            }
        }
        static readonly Dictionary<Vector2Int,GrassCell> grassCells=new Dictionary<Vector2Int,GrassCell>();
        static readonly List<string> grassGrounding=new List<string>();
        static float DistanceToEdge(Vector3 p,Edge e)
        {
            var a=new Vector2(e.a.x,e.a.z);var b=new Vector2(e.b.x,e.b.z);var q=new Vector2(p.x,p.z);var d=b-a;
            return Vector2.Distance(q,a+d*Mathf.Clamp01(Vector2.Dot(q-a,d)/d.sqrMagnitude));
        }
        static void BuildEdgeGrass(MeshRenderer[] all)
        {
            grassCells.Clear();grassGrounding.Clear();
            var approved=all.Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&
                (f.sharedMesh.name=="DHB_Grass_Clump_A"||f.sharedMesh.name=="DHB_Grass_Clump_B")).ToArray();
            var sources=approved.Select(r=>r.GetComponent<MeshFilter>().sharedMesh).Distinct().OrderBy(m=>m.name).Select(m=>new GrassSource(m)).ToArray();
            if(sources.Length<2) throw new InvalidOperationException("Approved short-grass source meshes unavailable.");
            var sourceMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/DetroitHouseBuilder/Generated/Materials/GrassCard_V0.mat");
            var material=Material("Living lawn blades","ProjectHollywood/Detroit Lawn Blades");
            material.SetTexture("_BaseMap",sourceMaterial.GetTexture("_BaseMap"));material.SetTextureScale("_BaseMap",Vector2.one);
            // These palette values are linear reflectance. Color shader properties expect sRGB input.
            material.SetColor("_RootColor",new Color(.055f,.105f,.023f,1).gamma);material.SetColor("_TipColor",new Color(.155f,.235f,.060f,1).gamma);
            material.SetFloat("_Cutoff",.38f);material.SetFloat("_Wind",.009f);EditorUtility.SetDirty(material);

            // The former pass only dressed a 25 cm pavement fringe. Replace its isolated source tufts
            // with one continuous lawn, including the actual spaces between houses and their fences.
            foreach(var r in approved.Where(r=>r.enabled&&Mathf.Abs(r.bounds.center.x)<50&&Mathf.Abs(r.bounds.center.z)<41)) {Hide(r);oldTufts++;}
            var obstacles=new Dictionary<Vector2Int,List<Bounds>>();
            // Broad terrain and ground-fill mesh bounds contain the entire neighborhood; they are
            // supporting surfaces, not solid placement obstacles. Keep only local structures/props here.
            foreach(var c in Object.FindObjectsByType<Collider>().Where(c=>c.enabled&&!c.isTrigger&&c.bounds.max.y>.105f&&c.bounds.min.y<.45f&&c.bounds.size.y<8&&c.bounds.size.x<35&&c.bounds.size.z<35))
            {
                var b=c.bounds;b.Expand(new Vector3(.08f,0,.08f));
                foreach(var cell in Cells(b)) {if(!obstacles.TryGetValue(cell,out var list)) obstacles[cell]=list=new List<Bounds>();list.Add(b);}
            }
            bool Blocked(Vector3 p,float margin)
            {
                var bound=new Bounds(p,new Vector3(margin*2+.001f,.2f,margin*2+.001f));
                foreach(var cell in Cells(bound)) if(obstacles.TryGetValue(cell,out var list)) foreach(var b in list)
                    if(p.x>b.min.x-margin&&p.x<b.max.x+margin&&p.z>b.min.z-margin&&p.z<b.max.z+margin&&p.y+.24f>b.min.y&&p.y<b.max.y) return true;
                return false;
            }
            float Shelter(Vector3 p)
            {
                float nearest=1.2f;var bound=new Bounds(p,new Vector3(2.4f,.2f,2.4f));
                foreach(var cell in Cells(bound)) if(obstacles.TryGetValue(cell,out var list)) foreach(var b in list)
                {
                    float dx=Mathf.Max(Mathf.Max(b.min.x-p.x,0),p.x-b.max.x),dz=Mathf.Max(Mathf.Max(b.min.z-p.z,0),p.z-b.max.z);
                    nearest=Mathf.Min(nearest,Mathf.Sqrt(dx*dx+dz*dz));
                }
                return 1-Mathf.SmoothStep(0,1,nearest/1.2f);
            }
            var used=new HashSet<Vector2Int>();int accepted=0,rejected=0,baseCount=0,accentCount=0,edgeCount=0;
            var random=new System.Random(291028);float Rand()=>(float)random.NextDouble();
            bool Place(Vector3 point,float height,float width,string layer)
            {
                var key=new Vector2Int(Mathf.RoundToInt(point.x/.035f),Mathf.RoundToInt(point.z/.035f));
                if(used.Contains(key)) return false;
                var source=sources[Rand()<.72f?0:1];var mesh=source.mesh;
                var scale=new Vector3(width/mesh.bounds.size.x,height/mesh.bounds.size.y,width/mesh.bounds.size.z*(.83f+Rand()*.34f));
                var rotation=Quaternion.Euler((Rand()-.5f)*3,Rand()*360,(Rand()-.5f)*3);
                var rs=Matrix4x4.TRS(Vector3.zero,rotation,scale);var transformed=source.vertices.Select(rs.MultiplyPoint3x4).ToArray();var bounds=BoundsOf(transformed);
                float radius=Mathf.Max(Mathf.Abs(bounds.min.x),Mathf.Abs(bounds.max.x),Mathf.Abs(bounds.min.z),Mathf.Abs(bounds.max.z))+.004f;
                if(OnPavement(point,radius)||!Probe(point,out var g,out _)||g.n.y<.93f||Blocked(g.p,radius)) {rejected++;return false;}
                foreach(var offset in new[]{V(-radius,0,-radius),V(radius,0,-radius),V(radius,0,radius),V(-radius,0,radius)})
                    if(!Probe(point+offset,out var support,out _)||Mathf.Abs(support.p.y-g.p.y)>.025f) {rejected++;return false;}
                // Final visible vertex minimum, after yaw and scale, meets the sampled supporting surface.
                var origin=V(point.x,g.p.y-bounds.min.y-.001f,point.z);var matrix=Matrix4x4.TRS(origin,rotation,scale);
                float patch=Noise(point*.15f,72);var tint=new Color(.83f+patch*.27f,.86f+patch*.24f,.80f+patch*.24f,1)*(.95f+Rand()*.10f);
                tint.a=1;float lodPick=Rand();AppendGrass(source,matrix,material,point,tint,lodPick);
                if(accepted%113==0) grassGrounding.Add($"{point.x:F5}\t{point.z:F5}\t{g.p.y:F6}\t{origin.y+bounds.min.y:F6}\t{height:F4}\t{radius:F4}\t{layer}");
                if(Mathf.Abs((origin.y+bounds.min.y)-g.p.y+.001f)>.00001f) throw new InvalidOperationException("Grass grounding invariant failed.");
                used.Add(key);accepted++;return true;
            }
            // Jittered, overlapping clumps. A local seed, broad density patches and individual yaw prevent
            // rows or copied islands while keeping a reapplication reproducible.
            const float spacing=.175f;
            for(float x=-49.5f;x<49.5f;x+=spacing) for(float z=-40;z<40;z+=spacing)
            {
                var point=V(x+(Rand()-.5f)*spacing*.94f,0,z+(Rand()-.5f)*spacing*.94f);
                float patch=Noise(point*.30f,18);if(Rand()>.84f+patch*.16f) continue;
                if(!Probe(point,out var g,out _)||OnPavement(point)||Blocked(g.p,.01f)) {rejected++;continue;}
                float shelter=Shelter(g.p),height=.045f+Rand()*.030f+patch*.012f;
                bool accent=shelter>.25f&&Rand()<shelter*.34f;
                if(accent) height=.11f+Rand()*.055f;
                if(Place(point,height,.29f+Rand()*.13f,accent?"sheltered accent":"lawn base")) {if(accent) accentCount++;else baseCount++;}
            }
            // A shorter, narrow transition reaches the graded pavement edge without invading its surface.
            foreach(var edge in exposed)
            {
                float length=Vector3.Distance(edge.a,edge.b);int steps=Mathf.Max(1,Mathf.CeilToInt(length/.11f));
                for(int row=0;row<3;row++) for(int j=0;j<steps;j++)
                {
                    // Fill the space between the clipped lip and the wider lawn clumps. Using only
                    // one narrow row left an artificial bare strip despite a correct pavement mask.
                    float offset=.038f+row*.062f+Rand()*.018f;
                    var point=Vector3.Lerp(edge.a,edge.b,(j+.15f+Rand()*.7f)/steps)+edge.outward*offset;
                    if(Place(point,.025f+row*.010f+Rand()*.015f,.040f+row*.035f+Rand()*.022f,"short pavement transition")) edgeCount++;
                }
            }
            if(baseCount<20000) throw new InvalidOperationException("Lawn coverage incomplete: "+baseCount);
            grassCount=accepted;EmitGrass();grassCells.Clear();GC.Collect();
            File.WriteAllLines(Output+"/grass-grounding.tsv",new[]{"x\tz\tsupportY\tvisibleMinY\theight\tradius\tlayer"}.Concat(grassGrounding));
            report.Add($"Grass: {accepted:N0} clumps — {baseCount:N0} mown lawn base (4.5–9 cm), {accentCount:N0} sheltered accents (11–17 cm), {edgeCount:N0} graded clipped transitions (2.5–6 cm); {rejected:N0} exclusions; {oldTufts} isolated source tufts replaced.");
            report.Add("All clumps reuse DHB_Grass_Clump_A/B and the approved grass-card atlas. Exact final mesh minima embedded 1 mm; paving and low obstacles exclude complete footprints.");
        }
        static void AppendGrass(GrassSource source,Matrix4x4 matrix,Material material,Vector3 point,Color color,float lodPick)
        {
            var cell=Cell(point);if(!grassCells.TryGetValue(cell,out var group)) grassCells[cell]=group=new GrassCell();
            for(int lod=0;lod<3;lod++)
            {
                if(lod==1&&lodPick>.42f||lod==2&&lodPick>.14f) continue;
                if(!group.meshes.TryGetValue((material,lod),out var batch)) group.meshes[(material,lod)]=batch=new GrassMesh(V(cell.x*8,0,cell.y*8));
                batch.Instance(source,matrix,color);
            }
        }
        static void EmitGrass()
        {
            foreach(var item in grassCells)
            {
                var cell=item.Key;string name=$"Living_lawn_{cell.x}_{cell.y}";var go=new GameObject(name);go.transform.SetParent(generated,false);go.transform.position=V(cell.x*8,0,cell.y*8);
                var renderers=new[]{new List<Renderer>(),new List<Renderer>(),new List<Renderer>()};
                foreach(var kv in item.Value.meshes)
                {
                    var (mat,level)=kv.Key;string key=name+"_L"+level;var part=new GameObject(key);part.transform.SetParent(go.transform,false);
                    var mesh=kv.Value.Mesh(key);MeshUtility.SetMeshCompression(mesh,ModelImporterMeshCompression.Low);
                    part.AddComponent<MeshFilter>().sharedMesh=SaveMesh(mesh,key,true);var r=part.AddComponent<MeshRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=true;
                    r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                    GameObjectUtility.SetStaticEditorFlags(part,StaticEditorFlags.OccludeeStatic);renderers[level].Add(r);
                }
                var lod=go.AddComponent<LODGroup>();lod.fadeMode=LODFadeMode.CrossFade;lod.animateCrossFading=true;
                lod.SetLODs(new[]{new LOD(.15f,renderers[0].ToArray()),new LOD(.065f,renderers[1].ToArray()),new LOD(.025f,renderers[2].ToArray())});
                lod.RecalculateBounds(); // A forced tiny size culled the previous grass too early.
            }
            report.Add($"Lawn collected into {grassCells.Count} spatial LOD groups: full / 42% / 14% density, dithered transitions, one shared material, no colliders or grass shadows.");
        }
    }
}
#endif
