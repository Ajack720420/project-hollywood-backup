using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    public enum WeaponShotStyle { Oil, Cryo, Chrono, Bullet }

    /// <summary>Local, bounded VFX driven only by the existing confirmed weapon events.</summary>
    public static class WeaponFx
    {
        static readonly List<WeaponShotFx> Live=new List<WeaponShotFx>();
        public const int MaxLiveShots=24;
        public static int LiveShotCount {get {Live.RemoveAll(x=>!x);return Live.Count;}}
        public static Material FxMaterial(string name)
        {
            string liquid=name=="OilStream"?"ClearOilStream":name=="OilDecal"?"ClearOilPuddle":name;
            return Resources.Load<Material>("WeaponPolish/M_"+liquid)??Resources.Load<Material>("WeaponPolish/M_"+name)??WeaponModelFactory.Material("PressureLight");
        }
        public static WeaponShotFx Shot(Vector3 start,Vector3 end,WeaponShotStyle style,bool hit)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null||!GameplayPhysics.IsFinite(start)||!GameplayPhysics.IsFinite(end))return null;
            Live.RemoveAll(x=>!x);
            while(Live.Count>=MaxLiveShots){var old=Live[0];Live.RemoveAt(0);if(old)Object.Destroy(old.gameObject);}
            var go=new GameObject("WeaponFx_"+style){layer=2};var fx=go.AddComponent<WeaponShotFx>();Live.Add(fx);fx.Build(start,end,style,hit);return fx;
        }
        internal static void Released(WeaponShotFx fx)=>Live.Remove(fx);
        public static void Pulse(Vector3 point,float radius,Color colour)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            var root=new GameObject("WeaponFx_AcousticPulse"){layer=2};root.transform.position=point;
            root.AddComponent<WeaponPulseFx>().Initialize(radius,colour);
        }
        public static void Splash(Vector3 point)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            var root=new GameObject("WeaponFx_OilBottleSplash"){layer=2};root.transform.position=point;
            Burst(root.transform,"Heavy clear oil droplets",point,Vector3.up,new Color(.92f,.98f,1,.95f),48,4.2f,.17f,.85f,false,true);
            Burst(root.transform,"Oil atomization",point,Vector3.up,new Color(.9f,.95f,1,.15f),8,1.2f,.26f,.6f,true);
            ClearOilSplashVisual.Spawn(root.transform,point,1.6f);
            Object.Destroy(root,1.05f);
        }
        public static TrailRenderer SwingTrail(Transform parent,Vector3 tip,bool axe)
        {
            var t=WeaponModelFactory.Root(parent,axe?"Axe blade trail":"Bat tip trail");t.localPosition=tip;
            var trail=t.gameObject.AddComponent<TrailRenderer>();trail.sharedMaterial=FxMaterial("Beam");trail.time=.11f;
            trail.minVertexDistance=.035f;trail.startWidth=axe?.15f:.065f;trail.endWidth=0;
            trail.startColor=axe?new Color(.92f,.76f,.45f,.38f):new Color(.65f,.84f,1,.32f);trail.endColor=new Color(1,1,1,0);
            trail.numCornerVertices=2;trail.numCapVertices=2;trail.shadowCastingMode=ShadowCastingMode.Off;trail.emitting=false;return trail;
        }
        public static void Slick(Transform root,float radius)=>Slick(root,radius,null);
        // Tinted: the same slick in another oil's colour and lifetime (the guests' amber fryer oil).
        public static void Slick(Transform root,float radius,Color? tint,float lifetime=7f)
        {
            var visual=WeaponModelFactory.Root(root,"Oil slick grounded artwork");
            float nearest=float.MaxValue,footprint=radius;Vector3 ground=root.position,normal=Vector3.up;
            foreach(var hit in Physics.RaycastAll(root.position+Vector3.up*.12f,Vector3.down,5f,~(1<<2),QueryTriggerInteraction.Ignore))
            {
                if(hit.distance>=nearest||hit.normal.y<.5f||hit.collider.GetComponentInParent<ProjectHollywood.Player.NetworkPlayerCharacter>())continue;
                nearest=hit.distance;ground=hit.point+hit.normal*.018f;normal=hit.normal;
            }
            visual.position=ground;visual.rotation=Quaternion.FromToRotation(Vector3.up,normal);
            // The original slow zone is spherical. Show its true footprint on the floor.
            float height=Mathf.Abs(Vector3.Dot(root.position-ground,normal));footprint=Mathf.Sqrt(Mathf.Max(.01f,radius*radius-height*height));
            var decal=FxMaterial("OilDecal");
            var face=Surface(visual,"Oil slick — generated liquid decal",Vector3.zero,Vector3.up,footprint*2.35f,decal);
            face.transform.localPosition=Vector3.zero;face.transform.localRotation=Quaternion.Euler(90,0,0);
            var rim=WeaponModelFactory.Root(visual,"Oil slick radius warning");var points=new Vector3[80];
            for(int i=0;i<80;i++){float a=i*Mathf.PI*2/80;points[i]=new Vector3(Mathf.Cos(a)*footprint,.014f,Mathf.Sin(a)*footprint);}
            var line=rim.gameObject.AddComponent<LineRenderer>();line.useWorldSpace=false;line.loop=true;line.positionCount=points.Length;line.SetPositions(points);
            line.widthMultiplier=.02f;line.sharedMaterial=FxMaterial("Beam");line.startColor=line.endColor=new Color(.82f,.94f,1,.28f);line.shadowCastingMode=ShadowCastingMode.Off;
            root.gameObject.AddComponent<WeaponSlickVisual>().Initialize(face.GetComponent<Renderer>(),line,tint??new Color(1,1,1,.85f),lifetime);
        }
        public static GameObject Surface(Transform parent,string name,Vector3 position,Vector3 normal,float size,Material material)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Quad);go.name=name;go.layer=2;
            var collider=go.GetComponent<Collider>();collider.enabled=false;
            if(Application.isPlaying)Object.Destroy(collider);else Object.DestroyImmediate(collider);
            go.transform.SetParent(parent,false);go.transform.position=position;
            go.transform.rotation=Quaternion.LookRotation(normal.sqrMagnitude>.001f?normal:Vector3.up);
            go.transform.localScale=Vector3.one*size;
            var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            return go;
        }
        public static ParticleSystem Burst(Transform root,string name,Vector3 position,Vector3 axis,Color colour,int count,float speed,float size,float life,bool mist=false,bool oil=false)
        {
            var go=new GameObject(name){layer=2};go.transform.SetParent(root,false);go.transform.position=position;
            go.transform.rotation=Quaternion.LookRotation(axis.sqrMagnitude>.001f?axis:Vector3.up);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            if(oil&&Application.isMobilePlatform)count=Mathf.CeilToInt(count*.65f);
            var main=ps.main;main.playOnAwake=false;main.loop=false;main.duration=life;main.startLifetime=new ParticleSystem.MinMaxCurve(life*.55f,life);
            main.startSpeed=new ParticleSystem.MinMaxCurve(speed*.35f,speed);main.startSize=new ParticleSystem.MinMaxCurve(size*.5f,size);
            main.startColor=colour;main.gravityModifier=mist?-.06f:1.1f;main.maxParticles=count;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=ps.emission;emission.rateOverTime=0;emission.SetBursts(new[]{new ParticleSystem.Burst(0,(short)count)});
            var shape=ps.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Cone;shape.angle=mist?32:52;shape.radius=.025f;
            var fade=ps.colorOverLifetime;fade.enabled=true;var gradient=new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.08f),new GradientAlphaKey(.65f,.55f),new GradientAlphaKey(0,1)});fade.color=gradient;
            var sizeOver=ps.sizeOverLifetime;sizeOver.enabled=true;sizeOver.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,mist?.6f:1),new Keyframe(1,mist?1.8f:.15f)));
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=FxMaterial(oil?"ClearOilDroplet":mist?"Mist":"Droplet");renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            renderer.renderMode=mist?ParticleSystemRenderMode.Billboard:ParticleSystemRenderMode.Stretch;renderer.velocityScale=mist?0:.025f;renderer.lengthScale=mist?1:1.2f;
            if(Application.isPlaying)ps.Play();return ps;
        }
    }

    public sealed class WeaponShotFx:MonoBehaviour
    {
        Vector3 _start,_end,_axis,_side,_up;WeaponShotStyle _style;
        LineRenderer _core,_sheath;readonly List<LineRenderer> _rings=new List<LineRenderer>();
        readonly List<ParticleSystem> _particles=new List<ParticleSystem>();
        float _age;Color _colour;Light _flash;
        public float Lifetime=>.85f;
        public void Build(Vector3 start,Vector3 end,WeaponShotStyle style,bool hit)
        {
            _start=start;_end=end;_style=style;_axis=(end-start).sqrMagnitude>.0001f?(end-start).normalized:Vector3.forward;
            _side=Vector3.Cross(_axis,Vector3.up);if(_side.sqrMagnitude<.01f)_side=Vector3.right;_side.Normalize();_up=Vector3.Cross(_side,_axis).normalized;
            _colour=style==WeaponShotStyle.Oil?new Color(.94f,.98f,1,1):style==WeaponShotStyle.Cryo?new Color(.24f,.77f,1):style==WeaponShotStyle.Bullet?new Color(1f,.82f,.42f):new Color(1,.58f,.14f);
            _core=Line("Jet core",style==WeaponShotStyle.Oil?.28f:style==WeaponShotStyle.Bullet?.012f:.018f,style==WeaponShotStyle.Oil?_colour:style==WeaponShotStyle.Bullet?new Color(1f,.95f,.72f):new Color(.9f,.98f,1));
            _sheath=Line("Soft moving sheath",style==WeaponShotStyle.Oil?.46f:.065f,new Color(_colour.r,_colour.g,_colour.b,.25f));
            if(style==WeaponShotStyle.Oil)
            {
                _core.sharedMaterial=_sheath.sharedMaterial=WeaponFx.FxMaterial("OilStream");
                var beads=WeaponFx.Burst(transform,"Clear suspended jet beads",(start+end)*.5f,_axis,new Color(.94f,.98f,1,.95f),Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(start,end)*7),24,64),.65f,.14f,.44f,false,true);
                beads.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var shape=beads.shape;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(.1f,.1f,Vector3.Distance(start,end));
                if(Application.isPlaying)beads.Play();_particles.Add(beads);
            }
            _particles.Add(WeaponFx.Burst(transform,"Muzzle droplets or ions",start,_axis,_colour,style==WeaponShotStyle.Oil?18:9,2.1f,style==WeaponShotStyle.Oil?.13f:.055f,style==WeaponShotStyle.Oil?.4f:.35f,false,style==WeaponShotStyle.Oil));
            _particles.Add(WeaponFx.Burst(transform,"Nozzle vapor",start,_axis,new Color(_colour.r,_colour.g,_colour.b,.17f),5,.65f,.17f,.45f,true));
            bool surface=hit;Vector3 normal=-_axis;
            foreach(var h in Physics.RaycastAll(start,_axis,Vector3.Distance(start,end)+.15f,~(1<<2),QueryTriggerInteraction.Ignore))
                if(Vector3.Distance(h.point,end)<.25f){surface=true;normal=h.normal;break;}
            if(surface)
            {
                _particles.Add(WeaponFx.Burst(transform,"Impact droplets or shards",end,normal,_colour,style==WeaponShotStyle.Oil?(hit?30:18):(hit?28:14),3.5f,style==WeaponShotStyle.Oil?.16f:.08f,style==WeaponShotStyle.Oil?.8f:.7f,false,style==WeaponShotStyle.Oil));
                _particles.Add(WeaponFx.Burst(transform,"Impact vapor",end,normal,new Color(_colour.r,_colour.g,_colour.b,.25f),6,.75f,.3f,.65f,true));
            }
            if(style!=WeaponShotStyle.Oil&&style!=WeaponShotStyle.Bullet)
                for(int i=0;i<(style==WeaponShotStyle.Chrono?5:2);i++)
                {
                    var ring=Line("Expanding "+style+" pulse",.014f,new Color(_colour.r,_colour.g,_colour.b,.7f));ring.loop=true;ring.positionCount=40;_rings.Add(ring);
                }
            if(surface&&style==WeaponShotStyle.Oil)
            {
                ClearOilSplashVisual.Spawn(transform,end,hit?.95f:.7f);
                var mark=WeaponFx.Surface(transform,"Brief wet contact",end+normal*.018f,normal,hit?.7f:.5f,WeaponFx.FxMaterial("OilDecal"));
                mark.transform.Rotate(0,0,47,Space.Self);
            }
            var lightGo=new GameObject("Brief muzzle light"){layer=2};lightGo.transform.SetParent(transform,false);lightGo.transform.position=start;
            _flash=lightGo.AddComponent<Light>();_flash.type=LightType.Point;_flash.color=_colour;_flash.range=2;_flash.intensity=style==WeaponShotStyle.Oil?0:1.6f;_flash.shadows=LightShadows.None;
            SetAge(0);
        }
        LineRenderer Line(string name,float width,Color c)
        {
            var t=new GameObject(name){layer=2};t.transform.SetParent(transform,false);var l=t.AddComponent<LineRenderer>();
            l.sharedMaterial=WeaponFx.FxMaterial("Beam");l.startWidth=width;l.endWidth=width*.6f;l.startColor=l.endColor=c;
            l.positionCount=12;l.numCapVertices=3;l.numCornerVertices=2;l.generateLightingData=true;l.shadowCastingMode=ShadowCastingMode.Off;l.receiveShadows=false;return l;
        }
        public void SetAge(float age)
        {
            _age=age;float duration=_style==WeaponShotStyle.Oil?.32f:.18f;float fade=1-Mathf.Clamp01(age/duration);
            if(_core)
            {
                _core.enabled=_sheath.enabled=fade>0;
                for(int i=0;i<12;i++)
                {
                    float t=i/11f;float wiggle=_style==WeaponShotStyle.Oil?Mathf.Sin(t*22-age*65)*.04f:_style==WeaponShotStyle.Bullet?0f:Mathf.Sin(t*32-age*48)*.012f;
                    Vector3 p=Vector3.Lerp(_start,_end,t)+_side*(wiggle*Mathf.Sin(t*Mathf.PI));
                    if(_style==WeaponShotStyle.Oil)p+=_up*(Mathf.Sin(t*18-age*28)*.018f*Mathf.Sin(t*Mathf.PI));
                    _core.SetPosition(i,p);_sheath.SetPosition(i,p);
                }
                var core=_style==WeaponShotStyle.Oil?_colour:_style==WeaponShotStyle.Bullet?new Color(1f,.95f,.72f):new Color(.88f,.97f,1);core.a=fade;
                core.a*= _style==WeaponShotStyle.Oil?.92f:1;
                _core.startColor=_core.endColor=core;_sheath.startColor=_sheath.endColor=new Color(_colour.r,_colour.g,_colour.b,fade*(_style==WeaponShotStyle.Oil?.3f:.24f));
            }
            for(int n=0;n<_rings.Count;n++)
            {
                float t=Mathf.Clamp01(age/.38f+n*.12f);Vector3 centre=Vector3.Lerp(_start,_end,Mathf.Clamp01(t+n*.08f));float radius=.055f+age*(_style==WeaponShotStyle.Chrono?.65f:1.1f);
                for(int i=0;i<40;i++){float a=i*Mathf.PI*2/40+age*4;_rings[n].SetPosition(i,centre+(_side*Mathf.Cos(a)+_up*Mathf.Sin(a))*radius);}
                _rings[n].startColor=_rings[n].endColor=new Color(_colour.r,_colour.g,_colour.b,(1-Mathf.Clamp01(age/.48f))*.65f);
            }
            if(_flash)_flash.intensity=Mathf.Max(0,1-age/.075f)*(_style==WeaponShotStyle.Oil?0:1.6f);
        }
        public void SimulateForCapture(float age)
        {SetAge(age);foreach(var ps in _particles)if(ps)ps.Simulate(age,true,true,true);foreach(var splash in GetComponentsInChildren<ClearOilSplashVisual>())splash.SetAge(age);}
        void Update(){SetAge(_age+Time.deltaTime);if(_age>=Lifetime)Destroy(gameObject);}
        void OnDestroy()=>WeaponFx.Released(this);
    }

    public sealed class WeaponSlickVisual:MonoBehaviour
    {
        Renderer _face;LineRenderer _rim;float _age,_life=7f;MaterialPropertyBlock _block;Color _tint=new Color(1,1,1,.85f),_rimTint=new Color(.82f,.94f,1);
        public void Initialize(Renderer face,LineRenderer rim,Color tint,float lifetime)
        {
            _face=face;_rim=rim;_block=new MaterialPropertyBlock();_tint=tint;_life=lifetime;
            if(tint!=new Color(1,1,1,.85f))_rimTint=Color.Lerp(tint,Color.white,.35f);
        }
        void Update()
        {
            _age+=Time.deltaTime;float fade=1-Mathf.Clamp01((_age-(_life-.75f))/.75f);
            if(_face){var c=_tint;c.a*=fade;_block.SetColor("_BaseColor",c);_face.SetPropertyBlock(_block);}
            if(_rim)_rim.startColor=_rim.endColor=new Color(_rimTint.r,_rimTint.g,_rimTint.b,(.24f+Mathf.Sin(_age*4)*.035f)*fade);
        }
    }

    public sealed class WeaponPulseFx:MonoBehaviour
    {
        readonly List<LineRenderer> _rings=new List<LineRenderer>();float _radius,_age;Color _colour;
        public void Initialize(float radius,Color colour)
        {
            _radius=radius;_colour=colour;
            for(int i=0;i<3;i++)
            {
                var child=WeaponModelFactory.Root(transform,"Sound pressure wave");var l=child.gameObject.AddComponent<LineRenderer>();
                l.sharedMaterial=WeaponFx.FxMaterial("Beam");l.loop=true;l.useWorldSpace=false;l.positionCount=64;l.widthMultiplier=.025f;
                l.shadowCastingMode=ShadowCastingMode.Off;_rings.Add(l);
            }
        }
        void Update()
        {
            _age+=Time.deltaTime;
            for(int n=0;n<_rings.Count;n++)
            {
                float t=(_age-n*.07f)/.35f;_rings[n].enabled=t>=0&&t<1;
                for(int i=0;i<64;i++){float a=i*Mathf.PI*2/64;_rings[n].SetPosition(i,new Vector3(Mathf.Cos(a)*_radius*Mathf.Clamp01(t),0,Mathf.Sin(a)*_radius*Mathf.Clamp01(t)));}
                _rings[n].startColor=_rings[n].endColor=new Color(_colour.r,_colour.g,_colour.b,(1-Mathf.Clamp01(t))*.45f);
            }
            if(_age>.55f)Destroy(gameObject);
        }
    }
}
