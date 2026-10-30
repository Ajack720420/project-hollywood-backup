#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        const string InteriorDoorDetail="ND_Interior_Door_Detail";
        static Material DoorPaintTemplate=>Mat("Interior door paint template",new Color(.73f,.72f,.68f),.24f);

        static DoorInteractable[] InteriorDoors()=>Object.FindObjectsByType<DoorInteractable>()
            .Where(d=>d.transform.root.name=="09 Enclosed bedrooms and bathrooms"&&d.hingePivot&&d.hingePivot.Find("DoorLeaf"))
            .OrderBy(d=>GlobalObjectId.GetGlobalObjectIdSlow(d).ToString(),StringComparer.Ordinal).ToArray();

        static void ApplyInteriorDoorDetails()
        {
            materials.Clear();models.Clear();var doors=InteriorDoors();
            if(doors.Length!=16)throw new InvalidOperationException("Expected sixteen household interior doors: "+doors.Length);
            foreach(var door in doors)
            {
                var leaf=door.hingePivot.Find("DoorLeaf");var old=leaf.Find(InteriorDoorDetail);var group=door.hingePivot.GetComponent<LODGroup>();
                if(old)
                {
                    if(!group||group.GetLODs().Length!=2||group.GetLODs()[0].renderers.Any(r=>!r||!r.transform.IsChildOf(old)))
                        throw new InvalidOperationException("Interior door detail ownership mismatch.");
                    Object.DestroyImmediate(group);Object.DestroyImmediate(old.gameObject);
                }
                else if(group)throw new InvalidOperationException("Interior door already has an unrelated LODGroup.");
                var far=door.hingePivot.GetComponentsInChildren<MeshRenderer>().Where(r=>
                    r.name=="Door raised panel"||r.name=="Door handle escutcheon"||r.name=="Door lever").Cast<Renderer>().ToArray();
                if(far.Length!=8||far.Any(r=>!r.enabled))throw new InvalidOperationException("Missing original door decoration: "+door.name);
                bool bath=door.name.IndexOf("Bathroom door",StringComparison.OrdinalIgnoreCase)>=0;
                var model=GetModel(bath?"Profiled bathroom door furniture":"Profiled bedroom door furniture",m=>InteriorDoorFurniture(m,bath));
                var f=leaf.GetComponent<MeshFilter>();var b=f.sharedMesh.bounds;var paint=leaf.GetComponent<MeshRenderer>().sharedMaterial;
                var holder=new GameObject(InteriorDoorDetail).transform;holder.SetParent(leaf,false);
                var scale=V(b.size.x/model.bounds.size.x,b.size.y/model.bounds.size.y,b.size.z/model.bounds.size.z);
                holder.localScale=scale;holder.localPosition=b.center-Vector3.Scale(model.bounds.center,scale);
                var near=new List<Renderer>();
                foreach(var part in model.baked)
                {
                    var go=new GameObject(part.material==DoorPaintTemplate?"Profiled painted panels":"Rounded door hardware");go.layer=leaf.gameObject.layer;go.transform.SetParent(holder,false);
                    go.AddComponent<MeshFilter>().sharedMesh=part.mesh;var r=go.AddComponent<MeshRenderer>();
                    r.sharedMaterial=part.material==DoorPaintTemplate?paint:part.material;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
                    if(part.material!=DoorPaintTemplate)r.shadowCastingMode=ShadowCastingMode.Off;
                    GameObjectUtility.SetStaticEditorFlags(go,0);near.Add(r);
                }
                // Both levels are descendants of the same moving pivot. The original slab and
                // all original colliders/renderers remain intact; only native LOD visibility changes.
                group=door.hingePivot.gameObject.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.2f,near.ToArray()),new LOD(0,far)});group.RecalculateBounds();
                float size=group.size*Mathf.Max(door.hingePivot.lossyScale.x,door.hingePivot.lossyScale.y,door.hingePivot.lossyScale.z);
                group.SetLODs(new[]{new LOD(Mathf.Clamp(size/(2*9*.57735f),.01f,.9f),near.ToArray()),new LOD(0,far)});group.fadeMode=LODFadeMode.None;
            }
        }

        static void InteriorDoorFurniture(Model m,bool bath)
        {
            float width=bath?1.05f:1.17f;
            m.fittingBounds=new Bounds(Vector3.zero,V(width,2.12f,.075f));var paint=DoorPaintTemplate;
            foreach(int side in new[]{-1,1})
            {
                if(bath)
                {Panel(0,-.51f,width-.33f,.80f,side);Panel(0,.48f,width-.33f,.88f,side);}
                else foreach(float x in new[]{-(width-.27f)*.25f,(width-.27f)*.25f})
                {Panel(x,-.72f,(width-.39f)*.5f,.45f,side);Panel(x,-.13f,(width-.39f)*.5f,.50f,side);Panel(x,.59f,(width-.39f)*.5f,.70f,side);}
                float handleX=width*.5f-.115f,handleY=-.055f;var q=Quaternion.Euler(side*90,0,0);
                m.P(Steel).Lathe(V(handleX,handleY,side*.038f),new[]{R(0,0),R(.034f,0),R(.038f,.003f),R(.038f,.007f),R(.034f,.010f),R(0,.010f)},16,q);
                m.Rod(Steel,V(handleX,handleY,side*.047f),V(handleX,handleY,side*.085f),.010f,10);
                m.P(Steel).Tube(new[]{V(handleX,handleY,side*.078f),V(handleX-.018f,handleY,side*.105f),V(handleX-.095f,handleY-.006f,side*.112f),V(handleX-.135f,handleY+.002f,side*.105f)},new[]{.012f,.012f,.013f,.011f},10);
                m.P(Steel).Lathe(V(handleX,handleY-.12f,side*.038f),new[]{R(0,0),R(.020f,0),R(.020f,.008f),R(0,.008f)},14,q);
                if(bath)m.Box(Dark,V(handleX,handleY-.12f,side*.048f),V(.027f,.008f,.005f),.002f);
                else
                {
                    m.P(Dark).Ellipsoid(V(handleX,handleY-.117f,side*.048f),V(.0045f,.005f,.0015f),3,8);
                    m.Box(Dark,V(handleX,handleY-.125f,side*.048f),V(.004f,.011f,.002f),.0005f);
                }
                foreach(float y in new[]{-.72f,0,.72f})
                {
                    float x=-width*.5f+.035f;m.Box(Steel,V(x,y,side*.039f),V(.055f,.10f,.004f),.001f);
                    foreach(float dy in new[]{-.030f,.030f})m.P(Dark).Ellipsoid(V(x+.01f,y+dy,side*.042f),V(.0035f,.0035f,.0012f),3,6);
                }
            }
            foreach(float y in new[]{-.72f,0,.72f})
            {
                float x=-width*.5f-.015f;m.Rod(Steel,V(x,y-.055f,0),V(x,y+.055f,0),.010f,10);
                foreach(float dy in new[]{-.020f,.020f})m.P(Steel).Ring(V(x,y+dy,0),Vector3.up,.0105f,.0015f,10,3);
            }
            void Panel(float x,float y,float w,float h,int side)
            {
                m.Box(paint,V(x,y,side*.0455f),V(w,h,.018f),.008f);
                var points=new List<Vector3>();var radii=new List<float>();float radius=.014f;
                for(int corner=0;corner<4;corner++)for(int step=0;step<3;step++)
                {
                    float a=(corner*90+step*45)*Mathf.Deg2Rad;
                    points.Add(V(x+Mathf.Cos(a)*radius+(corner==0||corner==3?w*.5f-.025f:-w*.5f+.025f),y+Mathf.Sin(a)*radius+(corner<2?h*.5f-.025f:-h*.5f+.025f),side*.058f));radii.Add(.0045f);
                }
                points.Add(points[0]);radii.Add(.0045f);m.P(paint).Tube(points,radii,5,false);
            }
        }

        static void AuditInteriorDoorDetails(bool probeMotion)
        {
            long near=0,far=0;int renderers=0;
            foreach(var door in InteriorDoors())
            {
                var leaf=door.hingePivot.Find("DoorLeaf");var detail=leaf.Find(InteriorDoorDetail);var group=door.hingePivot.GetComponent<LODGroup>();
                if(!detail||!group||group.GetLODs().Length!=2||!leaf.GetComponent<MeshRenderer>().enabled)throw new InvalidOperationException("Missing moving door detail or original core.");
                var levels=group.GetLODs();
                if(levels[0].renderers.Length!=3||levels[1].renderers.Length!=8||levels[1].screenRelativeTransitionHeight!=0||group.fadeMode!=LODFadeMode.None)
                    throw new InvalidOperationException("Unexpected door LOD arrangement.");
                if(detail.GetComponentsInChildren<Collider>(true).Length>0||detail.GetComponentsInChildren<MonoBehaviour>(true).Length>0||detail.GetComponentsInChildren<Light>(true).Length>0)
                    throw new InvalidOperationException("Door decoration contains gameplay components.");
                foreach(var r in levels[0].renderers)
                {
                    if(!r.transform.IsChildOf(detail)||GameObjectUtility.GetStaticEditorFlags(r.gameObject)!=0||r.isPartOfStaticBatch)throw new InvalidOperationException("Door detail is detached or static.");
                    var mesh=r.GetComponent<MeshFilter>().sharedMesh;
                    if(!mesh||!r.sharedMaterial||r.sharedMaterial.shader.name.Contains("InternalError"))throw new InvalidOperationException("Missing door mesh/material.");
                    foreach(var n in mesh.normals)if(!float.IsFinite(n.x)||!float.IsFinite(n.y)||!float.IsFinite(n.z)||n.sqrMagnitude<.25f)throw new InvalidOperationException("Invalid door normal.");
                    foreach(var p in mesh.vertices)if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z))throw new InvalidOperationException("Invalid door vertex.");
                    near+=(long)mesh.GetIndexCount(0)/3;renderers++;
                }
                foreach(var r in levels[1].renderers)
                {if(!r.enabled||!r.transform.IsChildOf(door.hingePivot))throw new InvalidOperationException("Original door detail lost.");far+=(long)r.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0)/3;}
                if(probeMotion)
                {
                    var pivot=door.hingePivot;var rotation=pivot.localRotation;
                    var relative=levels[0].renderers.Select(r=>leaf.worldToLocalMatrix*r.localToWorldMatrix).ToArray();
                    try
                    {
                        foreach(float fraction in new[]{0,.25f,.5f,.75f,1f})
                        {
                            pivot.localRotation=rotation*Quaternion.Euler(0,door.openAngleYaw*fraction,0);Physics.SyncTransforms();
                            for(int i=0;i<relative.Length;i++)
                            {
                                var actual=levels[0].renderers[i].localToWorldMatrix;var expected=leaf.localToWorldMatrix*relative[i];
                                for(int element=0;element<16;element++)if(Mathf.Abs(actual[element]-expected[element])>.0002f)throw new InvalidOperationException("Door detail does not follow its moving leaf.");
                            }
                        }
                    }
                    finally{pivot.localRotation=rotation;Physics.SyncTransforms();}
                }
            }
            if(renderers!=48||near>90000||far!=1536)throw new InvalidOperationException($"Door detail count/budget mismatch: {renderers}/{near}/{far}.");
            report.Add($"Interior doors: 16 moving groups, {renderers} near renderers; {near:N0} near / {far:N0} original distant triangles; nine-metre detail switch.");
            if(probeMotion)report.Add("PASS all 16 door decorations follow their original hinge through closed, quarter, half, three-quarter and fully open positions.");
        }
    }
}
#endif
