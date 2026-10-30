#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.WhiteParty;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        const string FixturePrefix="ND_Fixture_Prop_";
        static int fixtureInstances;
        static string NextFixtureName(string name)=>FixturePrefix+(++fixtureInstances).ToString("00")+" "+name;

        static void ApplyParkFixtures(HashSet<MeshRenderer> merged)
        {
            foreach(var frame in Object.FindObjectsByType<Transform>().Where(t=>t.name=="Park bench (modelled)"||
                (t.name=="Wayfinding post"&&t.parent&&t.parent.name=="District wayfinding posts")).OrderBy(PathOf,StringComparer.Ordinal))
            {
                bool sign=frame.name=="Wayfinding post";
                // TextMesh owns its own renderer: keep its authored wording, poses and one-sided material.
                var sources=frame.GetComponentsInChildren<MeshRenderer>().Where(r=>(r.enabled||merged.Contains(r))&&
                    r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&!r.GetComponent<TextMesh>()).ToArray();
                if(sources.Length==0) throw new InvalidOperationException("Missing fixture source: "+PathOf(frame));
                var bounds=LocalBounds(frame,sources);
                var high=GetModel(sign?"Framed district guidepost":"Contoured timber park bench",m=>{if(sign)DistrictGuidepost(m,true);else ParkBench(m,true);});
                var low=GetModel(sign?"District guidepost distant shell":"Park bench distant silhouette",m=>{if(sign)DistrictGuidepost(m,false);else ParkBench(m,false);});
                CutFixtureSources(frame,sources.Where(merged.Contains));
                foreach(var r in sources){r.enabled=false;hidden.Add(r);}
                // The original sign text has no distance cull. Retain its cheap backing at every distance too.
                AttachStreetModel(frame,bounds,high,low,null,NextFixtureName(high.name),sign);
                counts[high.name]=counts.TryGetValue(high.name,out var n)?n+1:1;
            }
            report.Add($"Fixtures: {fixtureInstances} shared close/far groups; guideposts keep distant backings behind the original sign text.");
        }

        static void CutFixtureSources(Transform frame,IEnumerable<MeshRenderer> sources)
        {
            // Bench scrolls and armrests share small overlapping edges. Match a complete fixture
            // per material so touching pieces are removed together; the original exact vertex,
            // material and complete triangle-count assertions remain in force.
            var parts=new Dictionary<Material,PropMesh>();
            foreach(var r in sources)
            {
                var mesh=r.GetComponent<MeshFilter>().sharedMesh;
                for(int sub=0;sub<mesh.subMeshCount;sub++)
                {
                    var mat=r.sharedMaterials[sub];if(!parts.TryGetValue(mat,out var part))parts[mat]=part=new PropMesh();
                    part.Append(mesh,sub,frame.worldToLocalMatrix*r.transform.localToWorldMatrix);
                }
            }
            foreach(var part in parts)
            {
                var go=new GameObject("Complete fixture source: "+frame.name+" / "+part.Key.name);
                go.transform.SetPositionAndRotation(frame.position,frame.rotation);go.transform.localScale=frame.lossyScale;
                var mesh=part.Value.ToMesh(go.name);go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=part.Key;
                try{CutSourceFromDrawCells(r);}
                finally{Object.DestroyImmediate(go);Object.DestroyImmediate(mesh);}
            }
        }

        static void BracedSawhorse(Model m)
        {
            m.fittingBounds=new Bounds(V(0,.3914f,0),V(1.10f,.8171f,.6456f));
            m.Box(WoodLight,V(0,.778f,0),V(1.10f,.084f,.13f),.009f);
            foreach(float x in new[]{-.41f,.41f})
            {
                foreach(int side in new[]{-1,1})
                {
                    Timber(m,V(x,.045f,side*.275f),V(x,.735f,side*.038f),new Vector2(.075f,.085f));
                    m.Box(Dark,V(x,.001f,side*.275f),V(.083f,.036f,.09f),.006f);
                    m.Box(Steel,V(x,.65f,side*.073f),V(.10f,.13f,.007f),.003f,Quaternion.Euler(side*-17,0,0));
                    m.P(Iron).Ellipsoid(V(x,.685f,side*.09f),V(.011f,.011f,.005f),3,8);
                }
                Timber(m,V(x,.24f,-.215f),V(x,.24f,.215f),new Vector2(.05f,.06f));
                m.Rod(Steel,V(x,.34f,-.177f),V(x,.34f,.177f),.008f,8);
            }
            foreach(int side in new[]{-1,1})
            {
                Timber(m,V(-.41f,.25f,side*.20f),V(.41f,.25f,side*.20f),new Vector2(.043f,.055f));
                Timber(m,V(-.41f,.25f,side*.20f),V(.41f,.69f,side*.055f),new Vector2(.027f,.037f));
                foreach(float x in new[]{-.41f,.41f})m.P(Steel).Ellipsoid(V(x,.25f,side*.23f),V(.008f,.008f,.004f),3,7);
            }
            foreach(float x in new[]{-.42f,.42f})m.P(Iron).Ellipsoid(V(x,.822f,0),V(.004f,.0018f,.004f),3,6);
        }

        static void LumberStack(Model m)
        {
            m.fittingBounds=new Bounds(V(0,.069f,0),V(2.465f,.138f,.60f));
            foreach(float x in new[]{-.75f,.75f})m.Box(Wood,V(x,.008f,0),V(.085f,.016f,.59f),.002f);
            for(int layer=0;layer<3;layer++)
            {
                float y=.031f+layer*.041f;
                for(int board=0;board<4;board++)
                {
                    float z=-.225f+board*.15f,offset=((board+layer)%3-1)*.024f,length=2.36f+((board*3+layer)%4)*.019f;
                    m.Box((board+layer)%3==0?WoodLight:Wood,V(offset,y,z),V(length,.027f,.133f),.003f);
                    foreach(int side in new[]{-1,1})
                    {
                        float end=offset+side*(length*.5f+.001f);
                        m.Box(WoodLight,V(end,y,z),V(.003f,.025f,.129f),.001f);
                        // Tiny checks in the cut ends, shared with the existing dark material.
                        m.Rod(Dark,V(end+side*.002f,y-.008f,z-.02f),V(end+side*.002f,y+.006f,z-.017f),.00065f,4);
                    }
                }
                if(layer<2)foreach(float x in new[]{-.75f,.75f})m.Box(WoodLight,V(x,y+.0205f,0),V(.045f,.014f,.595f),.001f);
            }
            // Two thin shipping straps follow the stack instead of reading as solid black bars.
            foreach(float x in new[]{-.68f,.68f})
            {
                m.Box(Iron,V(x,.1285f,0),V(.014f,.002f,.586f),.0005f);
                foreach(int side in new[]{-1,1})m.Box(Iron,V(x,.070f,side*.296f),V(.014f,.118f,.002f),.0005f);
                m.Box(Steel,V(x,.130f,.14f),V(.025f,.003f,.034f),.001f);
            }
        }

        static void ParkBench(Model m,bool detail)
        {
            // The original's angled rear leg extends below its planted feet. Retain that
            // reference bound so fitting does not bury the new, level cast-iron footplates.
            m.fittingBounds=new Bounds(V(0,.4600f,-.0609f),V(1.8f,.9615f,.7179f));
            if(!detail)
            {
                m.Box(Wood,V(0,.455f,0),V(1.80f,.05f,.43f),.003f);
                m.Box(Wood,V(0,.75f,-.33f),V(1.80f,.35f,.04f),.003f,Quaternion.Euler(-12,0,0));
                foreach(float x in new[]{-.75f,.75f})foreach(int side in new[]{-1,1})m.Box(Iron,V(x,.22f,side*.22f),V(.045f,.44f,.045f),.002f);
                return;
            }
            for(int slat=0;slat<5;slat++)
            {
                float z=-.208f+slat*.104f,y=.45f+.022f*Mathf.Pow(z/.208f,2);
                m.Box(slat==1?WoodLight:Wood,V(0,y,z),V(1.80f,.040f,.094f),.011f,Quaternion.Euler(-z*45,0,0));
                y=.57f+slat*.088f;z=-.28f-(y-.50f)*.22f;
                m.Box(slat==3?WoodLight:Wood,V(0,y,z),V(1.80f,.079f,.035f),.010f,Quaternion.Euler(-12,0,0));
                foreach(float x in new[]{-.74f,.74f})
                {
                    m.P(Steel).Ellipsoid(V(x,.472f+.022f*Mathf.Pow((-.208f+slat*.104f)/.208f,2),-.208f+slat*.104f),V(.006f,.002f,.006f),3,6);
                    m.P(Steel).Ellipsoid(V(x,y,z+.019f),V(.006f,.006f,.0025f),3,6);
                }
            }
            foreach(float x in new[]{-.74f,.74f})
            {
                m.P(Iron).Tube(new[]{V(x,.026f,.27f),V(x,.15f,.24f),V(x,.37f,.16f),V(x,.42f,.04f),V(x,.43f,-.19f),V(x,.32f,-.245f),V(x,.026f,-.30f)},new[]{.025f,.027f,.030f,.032f,.032f,.027f,.025f},10);
                m.P(Iron).Tube(new[]{V(x,.04f,-.30f),V(x,.42f,-.29f),V(x,.67f,-.33f),V(x,.94f,-.39f)},new[]{.021f,.023f,.023f,.018f},10);
                m.P(Iron).Tube(new[]{V(x,.43f,.19f),V(x,.61f,.24f),V(x,.665f,.19f),V(x,.68f,.10f),V(x,.68f,-.19f),V(x,.72f,-.34f)},new[]{.021f,.024f,.027f,.027f,.025f,.02f},10);
                m.P(Iron).Ring(V(x,.565f,.14f),Vector3.right,.054f,.008f,20,5);
                foreach(float z in new[]{-.30f,.27f})
                {
                    m.Box(Iron,V(x,.013f,z),V(.10f,.026f,.13f),.009f);
                    foreach(float dx in new[]{-.029f,.029f})m.P(Steel).Ellipsoid(V(x+dx,.028f,z),V(.007f,.004f,.007f),3,6);
                }
            }
            foreach(float y in new[]{.20f,.40f})m.Rod(Iron,V(-.74f,y,-.21f),V(.74f,y,-.21f),.014f,10);
        }

        static void DistrictGuidepost(Model m,bool detail)
        {
            m.fittingBounds=new Bounds(V(0,1.325f,.07f),V(2.16f,2.65f,.10f));
            var green=Mat("District guidepost evergreen enamel",new Color(.10f,.29f,.22f),.27f,.25f);
            // Faces stand behind the original TextMesh at z=.046/.094, preserving both directions.
            m.Box(green,V(0,2.30f,.07f),V(2.10f,.62f,.038f),detail?.025f:.003f);
            if(!detail){m.Rod(Iron,V(0,0,.07f),V(0,2.02f,.07f),.043f,8);return;}
            m.P(Iron).Lathe(V(0,0,.07f),new[]{R(0,0),R(.083f,0),R(.083f,.026f),R(.052f,.04f),R(.044f,.12f),R(.044f,1.96f),R(.054f,1.98f),R(0,2.0f)},16);
            m.Box(Iron,V(0,.013f,.07f),V(.19f,.026f,.18f),.008f);
            foreach(int x in new[]{-1,1})foreach(int z in new[]{-1,1})m.P(Steel).Ellipsoid(V(x*.064f,.031f,.07f+z*.06f),V(.009f,.005f,.009f),3,7);
            var rim=new List<Vector3>();var radii=new List<float>();
            for(int corner=0;corner<4;corner++)for(int i=0;i<=5;i++)
            {
                float a=(corner*90+i*18)*Mathf.Deg2Rad;
                rim.Add(V(Mathf.Cos(a)*.045f+(corner==0||corner==3?1.01f:-1.01f),2.30f+Mathf.Sin(a)*.045f+(corner<2?.27f:-.27f),.07f));radii.Add(.014f);
            }
            rim.Add(rim[0]);radii.Add(.014f);m.P(Steel).Tube(rim,radii,6);
            foreach(float x in new[]{-.94f,.94f})foreach(float y in new[]{2.06f,2.54f})foreach(int side in new[]{-1,1})
                m.P(Steel).Ellipsoid(V(x,y,.07f+side*.021f),V(.009f,.009f,.003f),3,7);
            foreach(float y in new[]{1.90f,1.98f})
            {
                m.P(Steel).Ring(V(0,y,.07f),Vector3.up,.047f,.005f,14,5);
                m.Box(Iron,V(0,y,.11f),V(.22f,.035f,.035f),.006f);
            }
        }
    }
}
#endif
