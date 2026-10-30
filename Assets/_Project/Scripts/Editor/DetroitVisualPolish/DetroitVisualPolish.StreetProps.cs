#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        const string StreetPrefix="ND_Street_Prop_";
        static int streetInstances;

        static void AttachStreetModel(Transform frame,Bounds target,Model high,Model low,MeshRenderer original=null,string instanceName=null,bool keepDistant=false)
        {
            var item=new GameObject(instanceName??(StreetPrefix+(++streetInstances).ToString("00")+" "+high.name)).transform;
            item.SetParent(root,false);item.SetPositionAndRotation(frame.position,frame.rotation);item.localScale=frame.lossyScale;
            var near=Attach(high,"Close detail");Renderer[] far;
            if(original)
            {
                var go=new GameObject("Original distant silhouette");go.transform.SetParent(item,false);
                go.AddComponent<MeshFilter>().sharedMesh=original.GetComponent<MeshFilter>().sharedMesh;
                var r=go.AddComponent<MeshRenderer>();r.sharedMaterials=original.sharedMaterials;Flags(r);far=new Renderer[]{r};
            }
            else far=Attach(low,"Distant sheet-metal silhouette");
            var group=item.gameObject.AddComponent<LODGroup>();
            group.SetLODs(new[]{new LOD(.3f,near),new LOD(.05f,far)});group.RecalculateBounds();
            float scale=Mathf.Max(item.lossyScale.x,item.lossyScale.y,item.lossyScale.z),size=group.size*scale;
            group.SetLODs(new[]{new LOD(Mathf.Clamp(size/(2*12*.57735f),.001f,.9f),near),new LOD(keepDistant?0:Mathf.Clamp(size/(2*45*.57735f),.0001f,.5f),far)});
            group.fadeMode=LODFadeMode.None;

            Renderer[] Attach(Model model,string name)
            {
                var holder=new GameObject(name).transform;holder.SetParent(item,false);
                var s=V(target.size.x/model.bounds.size.x,target.size.y/model.bounds.size.y,target.size.z/model.bounds.size.z);
                holder.localPosition=target.center-Vector3.Scale(model.bounds.center,s);holder.localScale=s;
                var renderers=new List<Renderer>();
                foreach(var part in model.baked)
                {
                    var go=new GameObject(part.material.name);go.transform.SetParent(holder,false);
                    go.AddComponent<MeshFilter>().sharedMesh=part.mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=part.material;Flags(r);
                    if(part.material.name.Contains("net")||part.material.name.Contains("seam")) r.shadowCastingMode=ShadowCastingMode.Off;
                    renderers.Add(r);
                }
                return renderers.ToArray();
            }
            void Flags(MeshRenderer r)
            {
                r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject,StaticEditorFlags.OccludeeStatic);
            }
        }

        static void ApplyStreetCabinets(HashSet<MeshRenderer> merged)
        {
            var high=GetModel("Folded steel garden cabinet",m=>GardenCabinet(m,true));
            var low=GetModel("Garden cabinet distant shell",m=>GardenCabinet(m,false));int replaced=0;
            foreach(var cabinet in Object.FindObjectsByType<Transform>().Where(t=>t.name.StartsWith("Yard tool locker Yard_",StringComparison.Ordinal)).OrderBy(t=>PathOf(t),StringComparer.Ordinal))
            {
                var sources=cabinet.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled||merged.Contains(r)).ToArray();
                if(sources.Length==0) continue;
                var bounds=LocalBounds(cabinet,sources);
                foreach(var r in sources)
                {
                    if(merged.Contains(r)) CutSourceFromDrawCells(r);
                    r.enabled=false;hidden.Add(r);
                }
                AttachStreetModel(cabinet,bounds,high,low);replaced++;
            }
            counts[high.name]=replaced;
            report.Add($"Street/recreation detail: {streetInstances} props have shared close meshes, cheap distant silhouettes and 45 m culling; no double-draw LOD crossfades.");
        }

        static Material ChairResin=>Mat("Garden chair aged ivory resin",new Color(.73f,.72f,.64f),.24f);
        static Material ChairTeal=>Mat("Garden shell faded blue green",new Color(.22f,.37f,.37f),.25f);

        // A thin, closed sheet with shared analytic normals gives seats actual concavity and a
        // rounded lip, without building them out of intersecting cubes or transparent planes.
        static void CurvedSheet(Model model,Material material,Func<float,float,Vector3> point,int columns,int rows,float thickness,bool flip=false)
        {
            var v=new List<Vector3>();var n=new List<Vector3>();var uv=new List<Vector2>();var indices=new List<int>();
            for(int side=0;side<2;side++) for(int y=0;y<=rows;y++) for(int x=0;x<=columns;x++)
            {
                float u=x/(float)columns,w=y/(float)rows;
                var du=point(Mathf.Min(1,u+.002f),w)-point(Mathf.Max(0,u-.002f),w);
                var dv=point(u,Mathf.Min(1,w+.002f))-point(u,Mathf.Max(0,w-.002f));
                var cross=Vector3.Cross(dv,du);float lengthSquared=cross.sqrMagnitude;
                var normal=(lengthSquared>1e-30f?cross/Mathf.Sqrt(lengthSquared):Vector3.up)*(flip?-1:1);int sign=side==0?1:-1;
                v.Add(point(u,w)+normal*(sign*thickness*.5f));n.Add(normal*sign);uv.Add(new Vector2(u,w));
            }
            int stride=columns+1,layer=stride*(rows+1);
            void Face(int a,int b,int c,int d,bool reverse)
            {if(reverse)indices.AddRange(new[]{a,c,b,a,d,c});else indices.AddRange(new[]{a,b,c,a,c,d});}
            for(int side=0;side<2;side++) for(int y=0;y<rows;y++) for(int x=0;x<columns;x++)
            {int a=side*layer+y*stride+x;Face(a,a+stride,a+stride+1,a+1,(side==1)^flip);}
            for(int x=0;x<columns;x++) {Face(x,x+1,x+1+layer,x+layer,flip);int a=rows*stride+x;Face(a+1,a,a+layer,a+1+layer,flip);}
            for(int y=0;y<rows;y++) {int a=y*stride;Face(a+stride,a,a+layer,a+stride+layer,flip);a+=columns;Face(a,a+stride,a+stride+layer,a+layer,flip);}
            var mesh=new Mesh();mesh.SetVertices(v);mesh.SetNormals(n);mesh.SetUVs(0,uv);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
            model.P(material).Append(mesh,0,Matrix4x4.identity);Object.DestroyImmediate(mesh);
        }

        static void GardenArmchair(Model m)
        {
            m.fittingBounds=new Bounds(V(0,.455f,0),V(.62f,.91f,.62f));
            CurvedSheet(m,ChairResin,(u,w)=> {float x=(u-.5f)*(.48f+w*.025f),z=-.22f+w*.47f;return V(x,.43f+.025f*Mathf.Pow(x/.25f,2)-.008f*Mathf.Sin(w*Mathf.PI),z);},8,6,.025f);
            // The gaps run all the way through the back. Five curved ribs read from a normal yard camera.
            for(int rib=0;rib<5;rib++)
            {
                float centre=-.19f+rib*.095f;
                CurvedSheet(m,ChairResin,(u,w)=>
                {
                    float x=centre+(u-.5f)*.056f,top=.865f+.035f*(1-Mathf.Pow(x/.24f,2))-.017f;
                    return V(x,Mathf.Lerp(.46f,top,w),-.23f-w*.065f-.012f*Mathf.Sin(w*Mathf.PI));
                },2,6,.020f,true);
            }
            m.Rod(ChairResin,V(-.24f,.46f,-.23f),V(.24f,.46f,-.23f),.021f,10);
            var top=new List<Vector3>();var radius=new List<float>();
            for(int i=0;i<=12;i++){float x=-.24f+i*.04f;top.Add(V(x,.865f+.035f*(1-Mathf.Pow(x/.24f,2)),-.295f));radius.Add(.024f);}
            m.P(ChairResin).Tube(top,radius,8);
            foreach(int side in new[]{-1,1})
            {
                m.P(ChairResin).Tube(new[]{V(side*.28f,.43f,.20f),V(side*.29f,.60f,.19f),V(side*.285f,.655f,.13f),V(side*.28f,.65f,-.12f),V(side*.24f,.53f,-.25f)},new[]{.026f,.027f,.032f,.032f,.026f},8);
                foreach(int front in new[]{-1,1})
                {
                    var foot=V(side*.285f,.025f,front*.285f);var joint=V(side*.215f,.425f,front*.19f);
                    m.P(ChairResin).Rod(foot,joint,.019f,.029f,8);m.P(Dark).Ellipsoid(V(foot.x,.013f,foot.z),V(.024f,.013f,.026f),3,8);
                }
                m.Rod(ChairResin,V(side*.22f,.35f,-.19f),V(side*.22f,.35f,.20f),.018f,8);
                m.P(ChairResin).Tube(new[]{V(side*.215f,.45f,-.22f),V(side*.23f,.64f,-.255f),V(side*.24f,.85f,-.295f)},new[]{.023f,.023f,.024f},8);
            }
            m.Box(ChairResin,V(0,.397f,.18f),V(.45f,.045f,.045f),.015f);
        }

        static void ShellGardenChair(Model m)
        {
            m.fittingBounds=new Bounds(V(0,.476f,0),V(.62f,.952f,.62f));
            // Bent sheet back and seat remain visibly separate from the open tubular base.
            CurvedSheet(m,ChairTeal,(u,w)=> {float x=(u-.5f)*(.48f+.025f*Mathf.Sin(w*Mathf.PI));return V(x,.445f+.035f*Mathf.Pow(x/.25f,2),-.20f+w*.46f);},9,6,.022f);
            CurvedSheet(m,ChairTeal,(u,w)=> {float x=(u-.5f)*(.47f-.035f*w);return V(x,.50f+w*.39f,-.235f-w*.065f+.045f*Mathf.Pow(x/.24f,2));},9,7,.020f,true);
            foreach(int side in new[]{-1,1})
            {
                m.P(Iron).Tube(new[]{V(side*.29f,.025f,.28f),V(side*.26f,.11f,.24f),V(side*.215f,.42f,.17f),V(side*.22f,.47f,-.18f),V(side*.255f,.13f,-.26f),V(side*.29f,.025f,-.29f)},new[]{.017f,.019f,.019f,.019f,.019f,.017f},10);
                m.P(Iron).Tube(new[]{V(side*.22f,.42f,-.18f),V(side*.23f,.60f,-.235f),V(side*.21f,.85f,-.29f)},new[]{.016f,.016f,.016f},8);
                m.P(Iron).Tube(new[]{V(side*.26f,.14f,.23f),V(side*.28f,.56f,.19f),V(side*.28f,.65f,.10f),V(side*.27f,.65f,-.17f),V(side*.23f,.56f,-.25f)},new[]{.015f,.015f,.016f,.016f,.015f},8);
                m.Box(ChairTeal,V(side*.28f,.665f,-.025f),V(.067f,.027f,.29f),.012f);
                foreach(float z in new[]{-.28f,.27f}) m.P(Dark).Ellipsoid(V(side*.29f,.014f,z),V(.028f,.014f,.035f),3,8);
                foreach(float y in new[]{.55f,.82f}) m.P(Steel).Ellipsoid(V(side*.185f,y,-.249f-(y-.55f)*.16f),V(.007f,.007f,.004f),3,6);
            }
            m.Rod(Iron,V(-.23f,.19f,-.22f),V(.23f,.19f,-.22f),.013f,8);
        }

        static void CourtHoop(Model m)
        {
            m.fittingBounds=new Bounds(V(0,.36f,.421f),V(1.1f,.72f,.842f));
            var board=Mat("Court backboard aged off white",new Color(.76f,.77f,.71f),.19f);
            var rim=Mat("Court rim worn orange enamel",new Color(.65f,.20f,.055f),.3f,.25f);
            var cord=Mat("Court braided net off white",new Color(.74f,.72f,.63f),.10f);
            m.Box(Iron,V(0,.42f,.056f),V(1.10f,.60f,.055f),.018f);
            m.Box(board,V(0,.42f,.090f),V(1.055f,.555f,.027f),.012f);
            foreach(int side in new[]{-1,1})
            {
                m.Box(Iron,V(side*.176f,.355f,.107f),V(.014f,.225f,.004f),.001f);
                m.Box(Iron,V(0,.355f+side*.1125f,.107f),V(.366f,.014f,.004f),.001f);
                m.Rod(Steel,V(side*.20f,.24f,.018f),V(side*.08f,.21f,.27f),.015f,8);
                m.Box(rim,V(side*.042f,.23f,.195f),V(.026f,.045f,.17f),.006f);
            }
            var centre=V(0,.224f,.51f);m.P(rim).Ring(centre,Vector3.up,.23f,.012f,32,6);
            m.Box(rim,V(0,.255f,.137f),V(.16f,.14f,.035f),.007f);
            Bolts(m,V(0,.255f,.158f),Vector3.right,Vector3.up,.11f,.09f);
            for(int i=0;i<12;i++)
            {
                float a=i*Mathf.PI/6;var at=centre+V(Mathf.Cos(a)*.22f,-.010f,Mathf.Sin(a)*.22f);
                for(int side=-1;side<=1;side+=2)
                {
                    float b=a+side*Mathf.PI/12,c=b+side*Mathf.PI/12;
                    var middle=centre+V(Mathf.Cos(b)*.17f,-.15f,Mathf.Sin(b)*.17f);
                    var end=centre+V(Mathf.Cos(c)*.115f,-.31f,Mathf.Sin(c)*.115f);
                    m.P(cord).Tube(new[]{at,middle,end},new[]{.0035f,.0035f,.0035f},4);
                }
            }
            m.P(cord).Ring(centre-Vector3.up*.31f,Vector3.up,.115f,.0035f,24,4);
        }

        static void Basketball(Model m)
        {
            var rubber=Mat("Basketball burnt orange rubber",new Color(.47f,.18f,.060f),.17f);
            var grain=AssetDatabase.LoadAssetAtPath<Texture2D>("Packages/com.detroit.housebuilder/Kit/Textures/plastic_Normal.png");
            if(!grain) throw new InvalidOperationException("Missing shared rubber grain normal.");
            rubber.SetTexture("_BumpMap",grain);rubber.SetFloat("_BumpScale",.30f);
            rubber.SetTextureScale("_BaseMap",Vector2.one*8);rubber.EnableKeyword("_NORMALMAP");
            var seam=Mat("Basketball recessed dark seams",new Color(.045f,.038f,.030f),.11f);
            m.P(rubber).Ellipsoid(V(0,.12f,0),Vector3.one*.1185f,14,24);
            foreach(var normal in new[]{Vector3.up,Vector3.right,Vector3.forward})m.P(seam).Ring(V(0,.12f,0),normal,.1187f,.0017f,40,4);
            m.P(seam).Ellipsoid(V(.076f,.19f,.058f),Vector3.one*.0035f,3,7);
        }

        static void GardenCabinet(Model m,bool detail)
        {
            var paint=Mat("Garden cabinet aged sage steel",new Color(.28f,.35f,.29f),.24f,.22f);
            // The folded geometry catches the light; it shares paint instead of adding a draw
            // for every trim colour. A cabinet has four material draws at close range.
            var fold=paint;
            m.fittingBounds=new Bounds(V(0,1.16f,0),V(1.46f,2.32f,1.09f));
            foreach(int side in new[]{-1,1})
            {
                m.Box(Steel,V(side*.59f,.045f,0),V(.09f,.09f,.94f),.012f);
                m.Box(paint,V(side*.68f,1.17f,0),V(.04f,2.17f,.97f),.010f);
                m.Box(fold,V(side*.67f,1.17f,.49f),V(.065f,2.15f,.055f),.009f);
                m.Box(fold,V(side*.67f,1.17f,-.49f),V(.065f,2.15f,.055f),.009f);
                m.Box(paint,V(side*.337f,1.18f,.489f),V(.652f,2.025f,.033f),.009f);
            }
            m.Box(paint,V(0,1.17f,-.477f),V(1.34f,2.17f,.035f),.008f);
            m.Box(fold,V(0,.13f,0),V(1.40f,.09f,1.0f),.012f);
            m.Box(Dark,V(0,1.18f,.492f),V(.012f,2.035f,.008f),.001f);
            m.Box(paint,V(0,2.263f,0),V(1.45f,.07f,1.055f),.018f,Quaternion.Euler(-2,0,0));
            m.Box(fold,V(0,2.226f,.52f),V(1.46f,.055f,.035f),.007f);
            m.Box(Steel,V(.050f,1.17f,.524f),V(.035f,.17f,.014f),.005f);
            m.Rod(Steel,V(.01f,1.20f,.551f),V(.105f,1.20f,.551f),.009f,8);
            if(!detail) return;
            foreach(int side in new[]{-1,1})
            {
                foreach(float y in new[]{.42f,1.18f,1.94f})
                {
                    m.Rod(Steel,V(side*.676f,y-.055f,.523f),V(side*.676f,y+.055f,.523f),.011f,10);
                    m.Box(Steel,V(side*.65f,y,.512f),V(.06f,.056f,.010f),.004f);
                }
                foreach(float y0 in new[]{.27f,1.73f}) for(int row=0;row<5;row++)
                {
                    float y=y0+row*.045f;
                    m.Box(Dark,V(side*.337f,y,.510f),V(.43f,.015f,.006f),.001f);
                    m.Box(fold,V(side*.337f,y+.013f,.521f),V(.452f,.020f,.026f),.004f,Quaternion.Euler(-22,0,0));
                }
                foreach(float y in new[]{.62f,1.44f})m.Box(fold,V(side*.337f,y,.514f),V(.51f,.025f,.015f),.004f);
                for(int rib=0;rib<5;rib++)m.Box(fold,V(side*.705f,1.17f,-.35f+rib*.17f),V(.020f,1.89f,.025f),.005f);
            }
            for(int rib=0;rib<9;rib++)m.Box(fold,V(-.56f+rib*.14f,1.17f,-.503f),V(.027f,1.91f,.018f),.005f);
            m.Box(Steel,V(-.024f,1.09f,.542f),V(.047f,.056f,.023f),.008f);
            m.P(Steel).Ring(V(-.024f,1.126f,.54f),Vector3.forward,.017f,.004f,12,5);
            m.Box(Dark,V(-.024f,1.087f,.555f),V(.006f,.012f,.002f),.001f);
            m.Box(Dark,V(-.337f,1.56f,.513f),V(.45f,.145f,.010f),.005f);
            Label(m,"GARDEN TOOLS",V(-.337f,1.575f,.520f),.38f,Cream);
            Label(m,"KEEP DRY",V(-.337f,1.535f,.520f),.23f,Cream);
            foreach(int x in new[]{-1,1})foreach(int z in new[]{-1,1})
                m.P(Dark).Ellipsoid(V(x*.59f,.093f,z*.36f),V(.009f,.006f,.009f),3,6);
        }
    }
}
#endif
