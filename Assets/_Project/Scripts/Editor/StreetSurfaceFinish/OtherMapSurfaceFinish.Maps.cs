#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.SurfaceArt
{
    public static partial class OtherMapSurfaceFinish
    {
        sealed class Drive {public float side,z,width;public string name;}
        static readonly List<Drive> drives=new List<Drive>();
        static Collider woodland;
        static Transform Lot(Transform t) {while(t&&!t.name.StartsWith("AfterParty_Lot_",StringComparison.Ordinal)) t=t.parent;return t;}
        static float Window(float at,float center,float halfWidth,float taper=.65f)=>1-Mathf.SmoothStep(0,1,Mathf.Clamp01((Mathf.Abs(at-center)-halfWidth)/taper));
        static float AfterWalk(float x,float z)
        {
            float h=Mathf.Lerp(.025f,.04f,Mathf.InverseLerp(7.5f,9,Mathf.Abs(x)));
            h=Mathf.Lerp(h,.11f,Mathf.Clamp01((z+9.2f)/1.2f));
            if(z<-63&&woodland&&woodland.Raycast(new Ray(V(x,3,z),Vector3.down),out var hit,6))
            {
                float ground=hit.point.y;if(z>=-65) ground=Mathf.Max(0,ground);
                h=Mathf.Lerp(h,ground+.035f,Mathf.Clamp01(-z-63));
            }
            return h;
        }
        static float Avenue(float x,float z)
        {
            if(z<0) return .11f;
            // Preserve a level metre-wide pedestrian strip at the back of each crossover.
            float t=Mathf.InverseLerp(5.5f,7,z),h=.11f;
            h=Mathf.Min(h,Mathf.Lerp(.11f,Mathf.Lerp(.015f,.11f,t),Window(x,-35.5f,3.25f)));
            h=Mathf.Min(h,Mathf.Lerp(.11f,Mathf.Lerp(.015f,.11f,t),Window(x,53,2.4f)));
            return h;
        }
        static void BuildAfterParty(MeshRenderer[] all)
        {
            drives.Clear();woodland=Object.FindObjectsByType<Collider>().FirstOrDefault(c=>c.name=="Woodland floor with trail loop");var concrete=Concrete();
            foreach(var r in all.Where(r=>r.enabled&&r.bounds.max.y<.35f&&r.sharedMaterials.Any(m=>m&&(m.name=="AP_DryLawn"||m.name=="AP_DryGround"||m.name.StartsWith("Lawn_")))))
            {
                Remember(r);var changed=r.sharedMaterials.ToArray();
                for(int i=0;i<changed.Length;i++) if(changed[i]&&(changed[i].name=="AP_DryLawn"||changed[i].name=="AP_DryGround"||changed[i].name.StartsWith("Lawn_"))) changed[i]=DryLawn(changed[i]);
                r.sharedMaterials=changed;
            }
            int index=0;
            foreach(var r in all.Where(r=>r.enabled&&r.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("DHB_")))
            {
                string mesh=r.GetComponent<MeshFilter>().sharedMesh.name;
                if(mesh=="DHB_Drive_Apron")
                {
                    var lot=Lot(r.transform);if(!lot) continue;
                    var lane=lot.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(x=>x.name.StartsWith("Drive_"));
                    if(!lane) throw new InvalidOperationException("Driveway lane missing for "+lot.name);
                    drives.Add(new Drive {side=Mathf.Sign(lot.position.x),z=lane.bounds.center.z,width=lane.bounds.size.z,name=lot.name});Remember(r,true);
                }
                else if(mesh=="DHB_Walk_Public_150"||mesh.StartsWith("DHB_Curb_")) Remember(r,true);
                else if(mesh.StartsWith("DHB_Walk_")||mesh.StartsWith("DHB_Drive_"))
                    CopyMetric(r,mesh.Contains("Asphalt")?Clone("Driveway_asphalt",r.sharedMaterial):concrete,"Private_pavement_"+index++,mesh.StartsWith("DHB_Walk_"));
            }
            if(drives.Count!=6) throw new InvalidOperationException("Expected six AfterParty driveways.");
            foreach(float side in new[]{-1f,1f})
            {
                float x0=side<0?-9:7.5f,x1=side<0?-7.5f:9;
                Rectangle("Continuous_Freak_St_sidewalk_"+side,x0,-64,x1,-8,AfterWalk,concrete);
                Rectangle("Graded_woodland_trail_link_"+side,x0,-72,x1,-64,AfterWalk,concrete,true,true,.10f);
                for(float z=-71.8f;z<-8.05f;z+=.23f) {float h=AfterWalk(side*8.25f,z);probes.Add((V(side*8.25f,0,z),h-.014f,h+.018f,"Freak St sidewalk"));}
                var sideDrives=drives.Where(d=>d.side==side).ToArray();
                float H(float z)
                {
                    float h=.105f;
                    foreach(var d in sideDrives) h=Mathf.Min(h,Mathf.Lerp(.105f,.023f,Window(z,d.z,d.width*.5f+.5f,.65f)));
                    return h;
                }
                Curb("Freak_St_curb_"+side,V(side*5.43f,0,-64),V(side*5.43f,0,-8.05f),V(-side,0,0),t=>H(Mathf.Lerp(-64,-8.05f,t)),concrete);
            }
            foreach(var d in drives)
            {
                float half=d.width*.5f;
                Fan("Road_apron_"+d.name,new[]{V(d.side*5.15f,.024f,d.z-half-.5f),V(d.side*7.5f,AfterWalk(d.side*7.5f,d.z-half),d.z-half),
                    V(d.side*7.5f,AfterWalk(d.side*7.5f,d.z+half),d.z+half),V(d.side*5.15f,.024f,d.z+half+.5f)},concrete);
                foreach(float across in new[]{-.32f,0f,.32f}) for(float x=5.2f;x<=9.02f;x+=.14f) probes.Add((V(d.side*x,0,d.z+across*d.width),.018f,.13f,d.name+" road-to-drive"));
            }
            index=0;
            foreach(var r in all.Where(r=>r.enabled&&(r.name=="Ave sidewalk north"||r.name=="Ave sidewalk south")))
            {
                Remember(r,true,true);var b=r.bounds;Rectangle("Avenue_sidewalk_"+index++,b.min.x,b.min.z,b.max.x,b.max.z,Avenue,concrete);
            }
            foreach(var r in all.Where(r=>r.enabled&&r.name=="Ave curb")) Remember(r,true);
            foreach(float side in new[]{-1f,1f})
            {
                if(side>0) Curb("Avenue_north_curb",V(-64,0,5.56f),V(64,0,5.56f),Vector3.back,t=>Avenue(Mathf.Lerp(-64,64,t),5.56f),concrete);
                else foreach(float end in new[]{-1f,1f})
                {
                    float x0=end<0?-64:5.4f,x1=end<0?-5.4f:64;
                    Curb("Avenue_south_curb_"+end,V(x0,0,-5.56f),V(x1,0,-5.56f),Vector3.forward,t=>.11f,concrete);
                }
            }
            Rectangle("Salvage_truck_gate_approach",-38.75f,8,-32.25f,10.15f,(x,z)=>Mathf.Lerp(.11f,.018f,Mathf.InverseLerp(8,10.15f,z)),concrete,true,false);
            Rectangle("Parking_aisle_grade_transition",50.6f,8,55.4f,10.5f,(x,z)=>Mathf.Lerp(.11f,.022f,Mathf.InverseLerp(8,10.5f,z)),concrete,true,false);
            Rectangle("Party_lot_pedestrian_approach",2.8f,8,5.2f,11,(x,z)=>Mathf.Lerp(.11f,.012f,Mathf.InverseLerp(8,11,z)),concrete);
            foreach(float x in new[]{-37f,-35.5f,-34f,51.5f,53f,54.5f})
            {
                for(float z=5.6f;z<8.01f;z+=.17f) probes.Add((V(x,0,z),.01f,.125f,"Commercial vehicle crossing"));
                probes.Add((V(x,0,7.5f),.105f,.125f,"Level pedestrian strip across entrance"));
            }
            for(float z=8.05f;z<10.1f;z+=.15f) probes.Add((V(-35.5f,0,z),.01f,.12f,"Salvage gate apron"));
            report.Add("Six full-width concrete residential aprons meet the actual Freak St asphalt, through fitted curb openings. Both sidewalk runs join the Avenue and southern trail; private entrance walks receive metric broom concrete.");
            report.Add("Parking entrance placed in the clear aisle at x=53 m, away from the existing lamp. The salvage truck gate receives a continuous paved approach; the party lot receives a pedestrian connection. Existing Avenue collision is replaced only by the matching graded surfaces.");
        }
        static float Corner(float x,float z)
        {
            float ax=Mathf.Abs(x),az=Mathf.Abs(z);
            float a=Window(ax,8.6f,.8f,.5f)*(1-Mathf.Clamp01((az-5)/2.4f));
            float b=Window(az,6.6f,.8f,.5f)*(1-Mathf.Clamp01((ax-7)/2.4f));
            return .11f-.098f*Mathf.Max(a,b);
        }
        static float Mews(float x,float z)
        {
            float ramp=Mathf.Lerp(.012f,.09f,Mathf.InverseLerp(7,11.5f,x));
            return Mathf.Lerp(.11f,ramp,Window(z,56,2.2f,.65f));
        }
        static void BuildWhiteParty(MeshRenderer[] all)
        {
            var concrete=Concrete();int index=0;
            foreach(var r in all.Where(r=>r.enabled&&r.name=="Sidewalk"&&PathOf(r.transform).StartsWith("01 Streets and sidewalks/Sidewalks/",StringComparison.Ordinal)))
            {
                var b=r.bounds;bool corner=Mathf.Abs(Mathf.Abs(b.center.x)-9.75f)<.03f&&Mathf.Abs(Mathf.Abs(b.center.z)-7.25f)<.03f;
                bool mews=b.center.x>9.2f&&b.center.x<9.3f&&b.center.z>50&&b.size.z>85;
                if(corner||mews)
                {
                    Remember(r,true,true);Rectangle((corner?"Corner_ramps_":"Mews_vehicle_crossing_")+index++,b.min.x,b.min.z,b.max.x,b.max.z,corner?(Func<float,float,float>)Corner:Mews,concrete,true,true,corner?.16f:.30f);
                }
                else {CopyMetric(r,concrete,"City_sidewalk_"+index++);ScoreBounds(b,concrete);}
            }
            foreach(var r in all.Where(r=>r.enabled&&r.name=="Granite kerbs")) Remember(r,true);
            foreach(float sx in new[]{-1f,1f}) foreach(float sz in new[]{-1f,1f})
            {
                float Hx(float x)=>Mathf.Lerp(.12f,.012f,Window(Mathf.Abs(x),8.6f,.8f,.5f));
                float Hz(float z)
                {
                    float h=Mathf.Lerp(.12f,.012f,Window(Mathf.Abs(z),6.6f,.8f,.5f));
                    if(sx>0&&sz>0) h=Mathf.Min(h,Mathf.Lerp(.12f,.012f,Window(z,56,2.2f,.65f)));
                    return h;
                }
                Curb($"Granite_street_kerb_{sx}_{sz}",V(sx*7,0,sz*5.08f),V(sx*100,0,sz*5.08f),V(0,0,-sz),t=>Hx(Mathf.Lerp(sx*7,sx*100,t)),concrete);
                Curb($"Granite_blvd_kerb_{sx}_{sz}",V(sx*7.08f,0,sz*5),V(sx*7.08f,0,sz*100),V(-sx,0,0),t=>Hz(Mathf.Lerp(sz*5,sz*100,t)),concrete);
                foreach(float across in new[]{-.45f,0f,.45f}) for(float distance=.12f;distance<2.35f;distance+=.13f)
                {
                    probes.Add((V(sx*(8.6f+across),0,sz*(5+distance)),.006f,.125f,"360th crossing ramp"));
                    probes.Add((V(sx*(7+distance),0,sz*(6.6f+across)),.006f,.125f,"Blvd crossing ramp"));
                }
            }
            foreach(float z in new[]{54.6f,56f,57.4f}) for(float x=7.15f;x<11.6f;x+=.18f) probes.Add((V(x,0,z),.005f,.115f,"Mews road entrance"));
            foreach(var r in all.Where(r=>r.enabled&&(r.name=="Garden paths"||r.name=="Park paths"||r.name=="The mews"||r.name=="Side passage")))
            {
                var material=Clone("Winter_surface_"+r.name.Replace(' ','_'),r.sharedMaterial);
                foreach(string property in new[]{"_BaseMap","_BumpMap","_MetallicGlossMap","_OcclusionMap"}) if(material.HasProperty(property)) material.SetTextureScale(property,Vector2.one*.5f);
                CopyMetric(r,material,"Winter_route_"+index++,r.name=="Garden paths"||r.name=="Park paths");
            }
            foreach(var r in all.Where(r=>r.enabled&&r.name=="Sidewalk snow")) Remember(r,true);
            BuildSidewalkSnow(all);
            foreach(var p in new[]{V(35,0,33),V(35,0,35.7f),V(37,0,45),V(28.5f,0,-40),V(46,0,-20),V(54,0,-40),V(20,0,-42)}) probes.Add((p,.09f,.20f,"Winter path continuity"));
            report.Add("Four corner landings have eight graded crosswalk ramps. Granite kerbs taper into those crossings; the mews has a clear vehicle entrance from Bad Boy Blvd, continuous with the cobbled drive.");
            report.Add("Sidewalks retain their exact stairwell openings. Park and garden route geometry stays connected; packed snow, pavers and cobbles receive world-metre UVs and fitted snow contact instead of cutout slab edges.");
        }
        static void ScoreBounds(Bounds b,Material unused)
        {
            var score=Batch(Joint());bool x=b.size.x>b.size.z;float length=x?b.size.x:b.size.z;int count=Mathf.Max(1,Mathf.RoundToInt(length/1.5f));
            for(int i=1;i<count;i++)
            {
                if(x) {float at=Mathf.Lerp(b.min.x,b.max.x,i/(float)count);score.Quad(V(at-.0012f,b.max.y+.0007f,b.min.z),V(at+.0012f,b.max.y+.0007f,b.min.z),V(at+.0012f,b.max.y+.0007f,b.max.z),V(at-.0012f,b.max.y+.0007f,b.max.z));}
                else {float at=Mathf.Lerp(b.min.z,b.max.z,i/(float)count);score.Quad(V(b.min.x,b.max.y+.0007f,at-.0012f),V(b.max.x,b.max.y+.0007f,at-.0012f),V(b.max.x,b.max.y+.0007f,at+.0012f),V(b.min.x,b.max.y+.0007f,at+.0012f));}
            }
        }
        static Material DryLawn(Material original)
        {
            // Keep turf on the project's standard opaque lawn pipeline. Sharing the custom
            // pavement shader with these broad lawn meshes allowed its depth pass to mask slabs.
            var m=Clone("Drought_lawn",original);
            m.SetTexture("_BaseMap",UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Packages/com.detroit.housebuilder/Kit/Textures/lawn_maintained_BaseColor.jpg"));
            m.SetColor("_BaseColor",new Color(.84f,.90f,.62f));m.SetTexture("_BumpMap",null);m.DisableKeyword("_NORMALMAP");m.SetFloat("_BumpScale",0);m.SetFloat("_Smoothness",.06f);return m;
        }
    }
}
#endif
