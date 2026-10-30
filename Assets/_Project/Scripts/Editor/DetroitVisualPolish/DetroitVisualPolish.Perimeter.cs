#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        static void FencePost(Model m)
        {
            m.P(Steel).Lathe(Vector3.zero,new[]{R(0,0),R(.060f,0),R(.064f,.035f),R(.061f,.15f),R(.061f,5.99f),R(.072f,6.01f),R(.075f,6.08f),R(.068f,6.13f),R(0,6.15f)},20);
            m.Box(Steel,V(0,.014f,0),V(.15f,.028f,.15f),.006f);
            foreach(float y in new[]{.35f,2.0f,4.0f,5.85f})
            {
                m.P(Steel).Ring(V(0,y,0),Vector3.up,.065f,.006f,16,5);
                m.Box(Steel,V(0,y,.067f),V(.068f,.045f,.018f),.005f);
                m.P(Iron).Ellipsoid(V(0,y,.080f),V(.008f,.008f,.005f),3,6);
            }
            foreach(int x in new[]{-1,1}) foreach(int z in new[]{-1,1})
                m.P(Iron).Ellipsoid(V(x*.055f,.032f,z*.055f),V(.008f,.005f,.008f),3,6);
        }

        static void FenceArm(Model m)
        {
            m.P(Steel).Lathe(Vector3.zero,new[]{R(0,0),R(.47f,0),R(.50f,.025f),R(.50f,.07f),R(.39f,.09f),R(.39f,.90f),R(.48f,.92f),R(.48f,.97f),R(.44f,1f),R(0,1f)},14);
        }

        static void TrailMarker(Model m)
        {
            var timber=Mat("Trail stake weathered cedar",new Color(.55f,.49f,.37f),.16f,0,
                "Assets/DetroitHouseBuilder/Generated/Materials/Wood_Weathered_V0.mat");
            m.Box(timber,V(0,.625f,0),V(.13f,1.25f,.13f),.01f);
            var top=V(0,1.30f,0);
            var corners=new[]{V(-.065f,1.25f,-.065f),V(.065f,1.25f,-.065f),V(.065f,1.25f,.065f),V(-.065f,1.25f,.065f)};
            for(int i=0;i<4;i++) m.P(timber).Triangle(corners[i],top,corners[(i+1)%4]);
            var badge=new Model("Temporary trail badge");
            var orange=Mat("Trail marker ochre enamel",new Color(.67f,.32f,.075f),.23f,.25f);
            badge.Box(orange,V(0,1.1f,.077f),V(.145f,.15f,.012f),.008f);
            Label(badge,"TRAIL",V(0,1.125f,.084f),.115f,Cream);
            badge.Rod(Cream,V(0,1.04f,.085f),V(0,1.095f,.085f),.004f,6);
            badge.Rod(Cream,V(0,1.095f,.085f),V(-.018f,1.075f,.085f),.004f,6);
            badge.Rod(Cream,V(0,1.095f,.085f),V(.018f,1.075f,.085f),.004f,6);
            foreach(var part in badge.parts)
            {
                var mesh=part.Value.ToMesh("Temporary trail badge");
                for(int side=0;side<4;side++) m.P(part.Key).Append(mesh,0,Matrix4x4.Rotate(Quaternion.Euler(0,side*90,0)));
                Object.DestroyImmediate(mesh);
            }
        }

        static void AddServiceWayfinding()
        {
            int count=0;
            foreach(var t in Object.FindObjectsByType<Transform>().Where(t=>t.name=="Wayfinding marker (modelled)"))
            {
                var board=t.Find("Sign board");if(!board) continue;
                var f=board.GetComponent<MeshFilter>();if(!f || !f.sharedMesh) continue;
                var b=f.sharedMesh.bounds;var c=board.localPosition;
                string title=Mathf.Abs(t.position.x)>40?"WOODLAND TRAIL":t.position.z<0?"HALF COURT":"ESTATE WALK";
                string caption=Mathf.Abs(t.position.x)>40?"PUBLIC FOOTPATH":"EIGHT MILE COURT";
                var oldArrow=Object.FindObjectsByType<Transform>().Where(a=>a.name=="Direction arrow head")
                    .OrderBy(a=>(a.position-(t.position+Vector3.up*c.y)).sqrMagnitude).FirstOrDefault();
                float direction=oldArrow?Mathf.Sign(t.InverseTransformPoint(oldArrow.position).x-c.x):1;
                var model=GetModel("Wayfinding face "+title+(direction>0?" A":" B"),m=>
                {
                    var enamel=Mat("Public wayfinding teal enamel",new Color(.07f,.20f,.23f),.24f,.15f);
                    float z=b.extents.z+.055f;
                    foreach(int side in new[]{-1,1})
                    {
                        // Twin fitted faces stand clear of the support, so the post cannot cover the destination text.
                        m.Box(enamel,V(c.x,c.y,c.z+side*z),V(b.size.x-.035f,b.size.y-.03f,.012f),.009f);
                        float faceZ=c.z+side*(z+.008f);
                        m.Box(Cream,V(c.x-direction*.06f,c.y,faceZ),V(.42f,.055f,.005f),.002f);
                        m.P(Cream).Triangle(V(c.x+direction*.10f,c.y-.11f,faceZ+side*.003f),V(c.x+direction*.10f,c.y+.11f,faceZ+side*.003f),V(c.x+direction*.29f,c.y,faceZ+side*.003f),true);
                        foreach(int x in new[]{-1,1}) foreach(int y in new[]{-1,1})
                            m.P(Steel).Ellipsoid(V(c.x+x*(b.extents.x-.045f),c.y+y*(b.extents.y-.05f),faceZ),V(.006f,.006f,.003f),3,6);
                    }
                    var face=new Model("Temporary sign lettering");
                    Label(face,title,V(c.x,c.y+b.extents.y-.05f,z+.009f),b.size.x*.83f,Cream);
                    Label(face,caption,V(c.x,c.y-b.extents.y+.048f,z+.009f),b.size.x*.74f,Cream);
                    foreach(var part in face.parts)
                    {
                        var mesh=part.Value.ToMesh("Temporary sign lettering");
                        m.P(part.Key).Append(mesh,0,Matrix4x4.identity);
                        m.P(part.Key).Append(mesh,0,Matrix4x4.Rotate(Quaternion.Euler(0,180,0)));
                        Object.DestroyImmediate(mesh);
                    }
                });
                CollectModel(model,t.localToWorldMatrix,t.position);count++;
            }
            report.Add($"Public wayfinding: {count} existing arrow boards gain fitted double-sided faces, destination/district lettering and preserved arrow direction.");
        }
    }
}
#endif
