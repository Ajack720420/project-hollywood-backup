#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.WhiteParty;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitGroundFinish
    {
        static void BuildPavement(Pavement p)
        {
            if(p.fitted)
            {
                p.mesh=SaveMesh(p.mesh,"Support_"+Safe(p.label));
                AppendMetric(p.mesh,Matrix4x4.identity,PavementMaterial(p.asphalt,Mathf.FloorToInt(Noise(p.bounds.center)*3.999f)),p.bounds.center);
                if(!p.label.StartsWith("Sidewalk_")) AddPavementSupport(p.mesh,p.label);
                slabCount++;return;
            }
            if(p.longPath)
            {
                int columns=p.bounds.size.x>2.5f?2:1,rows=Mathf.CeilToInt(p.bounds.size.z/1.5f);
                float width=p.bounds.size.x/columns,length=p.bounds.size.z/rows;
                for(int x=0;x<columns;x++) for(int z=0;z<rows;z++)
                {
                    var center=V(p.bounds.min.x+(x+.5f)*width,p.Height(p.bounds.center)-.06f,p.bounds.min.z+(z+.5f)*length);
                    var slab=new PropMesh();slab.SoftBox(center,new Vector3(width-.004f,.12f,length-.004f),.008f);
                    var mesh=slab.ToMesh("Pavement slab");AppendMetric(mesh,Matrix4x4.identity,PavementMaterial(false,(x+z*3)%4),center);
                    Object.DestroyImmediate(mesh);slabCount++;
                }
            }
            else
            {
                int variant=Mathf.FloorToInt(Noise(p.bounds.center)*3.999f);
                if(p.asphalt) BuildAsphalt(p);
                else AppendMetric(p.mesh,p.source.localToWorldMatrix,PavementMaterial(false,variant),p.bounds.center,true);
                slabCount++;
                if(!p.asphalt&&p.bounds.size.x<4&&Noise(p.bounds.center,19)>.79f) Hairline(p,variant);
            }
            if(p.source) Hide(p.source);
        }
        static void AppendMetric(Mesh mesh,Matrix4x4 matrix,Material material,Vector3 position,bool tightenBevel=false)
        {
            var local=mesh.vertices;
            if(tightenBevel&&mesh.name!="DHB_Drive_Apron")
            {
                var bound=mesh.bounds;
                for(int i=0;i<local.Length;i++)
                {
                    var v=local[i];
                    if(Mathf.Abs(v.x-bound.min.x-.008f)<.0001f) v.x=bound.min.x+.003f;
                    if(Mathf.Abs(v.x-bound.max.x+.008f)<.0001f) v.x=bound.max.x-.003f;
                    if(Mathf.Abs(v.z-bound.min.z-.008f)<.0001f) v.z=bound.min.z+.003f;
                    if(Mathf.Abs(v.z-bound.max.z+.008f)<.0001f) v.z=bound.max.z-.003f;
                    if(Mathf.Abs(v.y-bound.max.y+.008f)<.0001f) v.y=bound.max.y-.003f;local[i]=v;
                }
            }
            var points=local.Select(matrix.MultiplyPoint3x4).ToArray();var outline=Hull(points);var indices=mesh.triangles;var batch=Batch(material,position);
            for(int i=0;i<indices.Length;i+=3)
            {
                var a=points[indices[i]];var b=points[indices[i+1]];var c=points[indices[i+2]];
                if(Vector3.Cross(b-a,c-a).normalized.y>.995f) TopTriangle(batch,a,b,c,outline);
                else batch.Face(a,b,c,new Color(0,.075f,0,1));
            }
        }
        static float BorderDistance(Vector3 p,Vector2[] outline)
        {
            var q=new Vector2(p.x,p.z);float distance=float.PositiveInfinity;
            for(int i=0;i<outline.Length;i++)
            {
                var a=outline[i];var d=outline[(i+1)%outline.Length]-a;var nearest=a+d*Mathf.Clamp01(Vector2.Dot(q-a,d)/d.sqrMagnitude);
                distance=Mathf.Min(distance,Vector2.Distance(nearest,q));
            }
            return distance;
        }
        static void TopTriangle(GroundMesh batch,Vector3 a,Vector3 b,Vector3 c,Vector2[] outline,bool asphalt=false)
        {
            var cross=Vector3.Cross(b-a,c-a);if(cross.sqrMagnitude<1e-20f) return;var n=cross/Mathf.Sqrt(cross.sqrMagnitude);
            var tangent=Vector3.ProjectOnPlane(Vector3.right,n).normalized;
            VertexData Vertex(Vector3 p)
            {
                float edge=1-Mathf.SmoothStep(0,1,BorderDistance(p,outline)/.095f);
                return new VertexData {p=p,n=n,uv=new Vector2(p.x,p.z),tangent=new Vector4(tangent.x,tangent.y,tangent.z,-1),
                    color=new Color(0,.025f+Noise(p*.23f,27)*.045f+edge*(asphalt?.08f:.15f),0,1)};
            }
            int steps=Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(Vector3.Distance(a,b),Vector3.Distance(b,c),Vector3.Distance(c,a))/.30f),1,24);
            Vector3 Point(int i,int j)=>a+(b-a)*(i/(float)steps)+(c-a)*(j/(float)steps);
            for(int i=0;i<steps;i++) for(int j=0;j<steps-i;j++)
            {
                var aa=Vertex(Point(i,j));var bb=Vertex(Point(i+1,j));var cc=Vertex(Point(i,j+1));batch.Triangle(aa,bb,cc);
                if(i+j<steps-1) batch.Triangle(bb,Vertex(Point(i+1,j+1)),cc);
            }
        }
        static void BuildAsphalt(Pavement p)
        {
            int count=p.outline.Length;var outward=new Vector3[count];var roll=new float[count];
            for(int i=0;i<count;i++)
            {
                var a=p.outline[i];var b=p.outline[(i+1)%count];var delta=b-a;outward[i]=V(delta.y,0,-delta.x).normalized;
                var mid=V((a.x+b.x)*.5f,0,(a.y+b.y)*.5f)+outward[i]*.03f;
                roll[i]=!OnPavement(mid,0,p)&&Probe(mid,out var g,out _)&&Mathf.Abs(g.p.y-p.Height(mid))<.12f?.065f:0;
            }
            var inner=new Vector3[count];
            for(int i=0;i<count;i++)
            {
                var corner=p.outline[i];int previous=(i+count-1)%count;
                inner[i]=V(corner.x,0,corner.y)-outward[previous]*roll[previous]-outward[i]*roll[i];inner[i].y=p.Height(inner[i]);
            }
            var center=V(p.bounds.center.x,p.Height(p.bounds.center),p.bounds.center.z);var batch=Batch(PavementMaterial(true,0),center);
            for(int i=0;i<count;i++)
            {
                int next=(i+1)%count;TopTriangle(batch,center,inner[next],inner[i],p.outline,true);
                var a=p.outline[i];var b=p.outline[next];int steps=Mathf.CeilToInt(Vector2.Distance(a,b)/.13f);
                for(int j=0;j<steps;j++)
                {
                    var section=new Vector3[2,3];
                    for(int end=0;end<2;end++)
                    {
                        float t=(j+end)/(float)steps;var q=Vector2.Lerp(a,b,t);var outer=V(q.x,0,q.y);outer.y=p.Height(outer);
                        var top=Vector3.Lerp(inner[i],inner[next],t);
                        if(roll[i]>.001f)
                        {
                            float irregular=(.003f+Noise(outer*3,42)*.014f)*Mathf.Sin(t*Mathf.PI);outer-=outward[i]*irregular;
                            if(Probe(outer+outward[i]*.025f,out var g,out _)) outer.y=g.p.y+.0015f;
                        }
                        section[end,0]=top;section[end,1]=Vector3.Lerp(top,outer,.66f);section[end,1].y=Mathf.Lerp(top.y,outer.y,.35f);section[end,2]=outer;
                    }
                    for(int ring=0;ring<2;ring++)
                    {
                        var aa=section[0,ring];var bb=section[1,ring];var cc=section[1,ring+1];var dd=section[0,ring+1];
                        if((aa-dd).sqrMagnitude<1e-9f) continue;
                        batch.Face(aa,bb,cc,new Color(0,.10f,0,1));batch.Face(aa,cc,dd,new Color(0,.10f,0,1));
                    }
                }
            }
            report.Add($"Asphalt at {p.bounds.center:F2}: {roll.Count(x=>x>.001f)} exposed sides with irregular rolled edges.");
        }
        static VertexData SurfaceVertex(Vector3 point,Plane plane,float grime=0)
        {
            var n=plane.normal;point.y=-(n.x*point.x+n.z*point.z+plane.distance)/n.y+.0008f;
            var t=Vector3.ProjectOnPlane(Vector3.right,n).normalized;
            return new VertexData {p=point,n=n,uv=new Vector2(point.x,point.z),tangent=new Vector4(t.x,t.y,t.z,-1),color=new Color(0,grime,0,1)};
        }
        static void Hairline(Pavement p,int variant)
        {
            // An occasional millimetre-wide fracture; most slabs stay intact rather than repeating a baked crack image.
            var random=new System.Random(Mathf.RoundToInt(p.bounds.center.x*313+p.bounds.center.z*787));
            float Rand()=>(float)random.NextDouble();
            var start=V(p.bounds.min.x+p.bounds.size.x*.16f,0,p.bounds.min.z+p.bounds.size.z*(.22f+Rand()*.25f));
            var direction=V(.65f,0,.25f+Rand()*.35f);var batch=Batch(PavementMaterial(false,variant),p.bounds.center);
            var previous=start;
            for(int i=1;i<=7;i++)
            {
                var next=start+direction*(i/7f)+V(0,0,(Rand()-.5f)*.045f);
                if(!Inside(p,next,-.04f)||!Inside(p,previous,-.04f)) break;
                var normal=Vector3.Cross(next-previous,Vector3.up).normalized*.002f;
                var a=SurfaceVertex(previous-normal,p.plane,.32f);var b=SurfaceVertex(next-normal,p.plane,.32f);
                var c=SurfaceVertex(next+normal,p.plane,.32f);var d=SurfaceVertex(previous+normal,p.plane,.32f);
                batch.Triangle(a,d,c);batch.Triangle(a,c,b);previous=next;
            }
        }
        static void FinishCurbs(MeshRenderer[] all)
        {
            int count=0;
            foreach(var r in all.Where(r=>r.name=="Low weathered curb"&&r.bounds.size.x>40))
            {
                // A fitted shell covers the stretched box UVs without disturbing its collision or the older draw merge.
                int pieces=Mathf.CeilToInt(r.bounds.size.x/1.5f);float length=r.bounds.size.x/pieces;
                for(int i=0;i<pieces;i++)
                {
                    var center=V(r.bounds.min.x+(i+.5f)*length,r.bounds.center.y+.001f,r.bounds.center.z);
                    float top=r.bounds.max.y+.004f,bottom=r.bounds.min.y-.003f;
                    float half=.106f;var section=new[] {new Vector2(-half,bottom),new Vector2(-half,top-.022f),
                        new Vector2(-half+.012f,top-.006f),new Vector2(-half+.026f,top),new Vector2(half-.026f,top),
                        new Vector2(half-.012f,top-.006f),new Vector2(half,top-.022f),new Vector2(half,bottom)};
                    var batch=Batch(PavementMaterial(false,i%4),center);float x0=center.x-length*.5f-.0002f,x1=center.x+length*.5f+.0002f;
                    for(int j=0;j<section.Length-1;j++)
                    {
                        var a=V(x0,section[j].y,center.z+section[j].x);var b=V(x1,section[j].y,center.z+section[j].x);
                        var c=V(x1,section[j+1].y,center.z+section[j+1].x);var d=V(x0,section[j+1].y,center.z+section[j+1].x);
                        batch.Face(a,c,b,Color.clear);batch.Face(a,d,c,Color.clear);
                    }
                    // The original curb remains inside the continuous shell; dark, flush score lines mark pours.
                    if(i>0)
                    {
                        var a=V(x0-.001f,top+.0005f,center.z-half+.021f);var b=a+V(.002f,0,0);var c=b+V(0,0,half*2-.042f);var d=c-V(.002f,0,0);
                        batch.Face(a,c,b,new Color(0,.55f,0,1));batch.Face(a,d,c,new Color(0,.55f,0,1));
                    }
                    count++;
                }
            }
            report.Add($"{count} curb sections with rounded noses, metric concrete and fine score joints.");
        }
        static void BuildShoulders()
        {
            int faces=0;
            var support=new List<(VertexData,VertexData,VertexData,Material)>();
            foreach(var edge in exposed)
            {
                // Sample both ends, so the ribbon shares the supporting lawn UVs and fades back into that same material.
                float Width(Vector3 p)=>.028f+Noise(p,4)*.012f;
                var sections=new float[]{.0015f,.006f,.016f,1};
                var vertices=new VertexData[2,4];var materials=new Material[2,4];bool valid=true;
                for(int end=0;end<2;end++) for(int j=0;j<4;j++)
                {
                    var p=end==0?edge.a:edge.b;
                    float width=Width(p);float offset=j==3?width:sections[j];p+=edge.outward*offset;
                    if(OnPavement(p,0,edge.pavement)||!Probe(p,out var v,out var material)||Mathf.Abs(v.p.y-edge.pavement.Height(p))>.15f) {valid=false;break;}
                    float fade=j==0?1:j==1?.80f:j==2?.40f:0;
                    // Turf stays on the actual ground. Raising a green ribbon to the slab created
                    // a plastic-looking bevel. The concrete side is exposed, with a thin soil line below.
                    v.p.y+=.0008f;
                    v.color=new Color(fade*(.30f+Noise(p,8)*.10f),0,0,1);vertices[end,j]=v;materials[end,j]=material;
                }
                if(!valid) continue;
                for(int j=0;j<3;j++)
                {
                    var a=vertices[0,j];var b=vertices[1,j];var c=vertices[1,j+1];var d=vertices[0,j+1];
                    var material=ShoulderMaterial(materials[0,j]);var batch=Batch(material,(a.p+b.p)*.5f);
                    // Convex outlines wind counter-clockwise in XZ; this order faces up on every edge.
                    batch.Triangle(a,b,c);batch.Triangle(a,c,d);faces+=2;
                    support.Add((a,b,c,material));support.Add((a,c,d,material));
                }
            }
            // Register after all ribbons are built so overlapping corner probes cannot raise a shoulder twice.
            // Grass rests on the same thin visible soil surface as its surrounding lawn.
            foreach(var tri in support) RegisterShoulderSupport(tri.Item1,tri.Item2,tri.Item3,tri.Item4);
            report.Add($"{faces:N0} triangles of flush soil contact, 28–40 mm wide, blended to the original lawn UVs; no raised green ribbons.");
        }
    }
}
#endif
