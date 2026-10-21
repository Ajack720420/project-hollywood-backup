#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static ProjectHollywood.Editor.ModelKit;

namespace ProjectHollywood.Editor.Expansion
{
    public static partial class LevelInteriorPass
    {
        const string StudioOutput = "Recordings/LevelPolish_2026-10-20/rude_boys_studio";
        const float StudioFloor = 1.381624f;
        static Material studioBlack, studioMetal, studioBronze, studioWood, studioFabric, studioIvory, studioLed;

        // All dimensions below use the recovered mansion's source frame. The group inherits its transform,
        // but stays under this pass's single replaceable root. Nothing here creates or changes collision.
        static GameObject StudioBox(Transform parent, string name, Vector3 at, Vector3 size, Material mat, Vector3? euler = null, float bevel = .006f)
        {
            string key = "RBMG_Box_" + F(size.x) + "_" + F(size.y) + "_" + F(size.z) + "_" + F(bevel);
            return Part(parent, name, RoundedBox(key, size, bevel, 2), mat, at, euler);
        }

        static void StudioRod(Transform parent, string name, Vector3 a, Vector3 b, float radius, Material mat)
        {
            var go = Part(parent, name, Rod("RBMG_Rod_" + F(radius) + "_" + F(Vector3.Distance(a, b)), radius, Vector3.Distance(a, b)), mat, (a+b)*.5f);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b-a);
        }

        // The native font faces -z, so rotate it to the same +z front as the modelled panels.
        static void StudioText(Transform parent, string text, Vector3 at, float width, float height, Color color, bool bold = true)
        {
            var go = new GameObject("RBMG lettering — " + text); go.transform.SetParent(parent, false);
            go.transform.localPosition = at; go.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            font.RequestCharactersInTexture(text, 96, bold ? FontStyle.Bold : FontStyle.Normal);
            var tm = go.AddComponent<TextMesh>(); tm.font = font; tm.text = text; tm.fontSize = 96; tm.characterSize = .02f;
            tm.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = color;
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = font.material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            var size = renderer.localBounds.size;
            if (size.x > .0001f && size.y > .0001f) tm.characterSize *= Mathf.Min(width / size.x, height / size.y);
        }

        static Transform StudioGroup(Transform parent, string name, Vector3 at, float yaw = 0)
        {
            var g = ExpansionKit.Group(parent, name); g.localPosition = at; g.localRotation = Quaternion.Euler(0, yaw, 0); return g;
        }

        static void StudioSpeaker(Transform parent, string name, Vector3 at, float yaw)
        {
            var g = StudioGroup(parent, name, at, yaw);
            StudioBox(g, "Isolation foam pad", new Vector3(0, .022f, 0), new Vector3(.34f, .044f, .30f), studioFabric);
            StudioBox(g, "Nearfield sculpted cabinet", new Vector3(0, .25f, 0), new Vector3(.31f, .43f, .29f), studioBlack, null, .025f);
            StudioBox(g, "Graphite baffle", new Vector3(0, .25f, .15f), new Vector3(.285f, .40f, .017f), studioMetal);
            foreach (var driver in new[] { (y: .19f, radius: .092f), (y: .36f, radius: .035f) })
            {
                Part(g, "Rubber driver surround", Arc("RBMG_DriverSurround_" + F(driver.radius), driver.radius, .009f, 0, 360, 32, 8), studioBlack, new Vector3(0, driver.y, .164f));
                Part(g, "Recessed speaker cone", Lathe("RBMG_DriverCone_" + F(driver.radius), new[] { new Vector2(0, 0), new Vector2(driver.radius*.25f, -.012f), new Vector2(driver.radius*.9f, .006f), new Vector2(driver.radius, .011f) }, 28), studioMetal, new Vector3(0, driver.y, .16f), new Vector3(90, 0, 0));
            }
            StudioBox(g, "Power indicator", new Vector3(.105f, .08f, .163f), new Vector3(.012f, .007f, .004f), studioLed, null, .001f);
        }

        static void StudioHeadphones(Transform parent, Vector3 at, float yaw)
        {
            var g = StudioGroup(parent, "RBMG closed-back tracking headphones", at, yaw);
            Part(g, "Padded spring headband", Arc("RBMG_Headband", .105f, .014f, 0, 180, 24, 8), studioBlack, new Vector3(0, .12f, 0));
            foreach (int side in new[] { -1, 1 })
            {
                StudioBox(g, "Ear cup", new Vector3(side*.105f, .075f, 0), new Vector3(.05f, .12f, .09f), studioMetal, null, .018f);
                StudioBox(g, "Soft ear cushion", new Vector3(side*.078f, .075f, 0), new Vector3(.025f, .105f, .08f), studioBlack, null, .01f);
            }
            StudioRod(g, "Headphone cable", new Vector3(-.105f, .02f, 0), new Vector3(-.12f, -.24f, -.03f), .003f, studioBlack);
        }

        static void StudioMicrophone(Transform parent)
        {
            var g = StudioGroup(parent, "RBMG large diaphragm vocal microphone and pop screen", new Vector3(-38.50f, StudioFloor, 23.10f), 90);
            Part(g, "Weighted microphone stand base", Lathe("RBMG_MicBase", new[] { new Vector2(0, 0), new Vector2(.20f, 0), new Vector2(.20f, .028f), new Vector2(.14f, .046f), new Vector2(0, .046f) }, 36), studioBlack, Vector3.zero);
            StudioRod(g, "Telescoping stand", new Vector3(0, .04f, 0), new Vector3(0, 1.49f, 0), .012f, studioMetal);
            StudioBox(g, "Height clutch", new Vector3(0, .96f, 0), new Vector3(.045f, .085f, .045f), studioBlack);
            StudioRod(g, "Short boom", new Vector3(0, 1.45f, 0), new Vector3(0, 1.62f, .23f), .009f, studioMetal);
            var body = Lathe("RBMG_CondenserBody", new[] { new Vector2(0, -.11f), new Vector2(.026f, -.11f), new Vector2(.034f, -.095f), new Vector2(.034f, .04f), new Vector2(.03f, .055f), new Vector2(0, .055f) }, 28);
            Part(g, "Satin nickel condenser body", body, studioBronze, new Vector3(0, 1.66f, .23f));
            StudioBox(g, "Fine grille capsule", new Vector3(0, 1.77f, .23f), new Vector3(.065f, .13f, .05f), studioMetal, null, .022f);
            for (int k=0;k<10;k++) StudioRod(g, "Grille weave", new Vector3(-.027f, 1.716f+k*.011f, .258f), new Vector3(.027f, 1.716f+k*.011f, .258f), .0014f, studioBlack);
            Part(g, "Suspension shock-mount ring", Arc("RBMG_ShockMount", .065f, .006f, 0, 360, 28, 8), studioBlack, new Vector3(0, 1.61f, .23f), new Vector3(90, 0, 0));
            foreach (int side in new[] {-1,1}) StudioRod(g, "Shock-mount elastic", new Vector3(side*.06f, 1.61f, .23f), new Vector3(-side*.025f, 1.70f, .23f), .002f, studioBlack);
            StudioRod(g, "Pop-filter gooseneck", new Vector3(0, 1.3f, .02f), new Vector3(0, 1.66f, .43f), .004f, studioBlack);
            Part(g, "Circular pop filter frame", Arc("RBMG_PopFilter", .10f, .006f, 0, 360, 36, 8), studioBlack, new Vector3(0, 1.77f, .43f));
            for(int k=-6;k<=6;k++)
            {
                float x=k*.014f, y=Mathf.Sqrt(.094f*.094f-x*x);
                StudioRod(g,"Pop screen mesh",new Vector3(x,1.77f-y,.43f),new Vector3(x,1.77f+y,.43f),.0012f,studioBlack);
            }
            StudioRod(g, "Balanced XLR lead", new Vector3(0, 1.55f, .23f), new Vector3(-.035f, .08f, .04f), .003f, studioBlack);
            for(int i=0;i<3;i++) Part(g,"Coiled microphone lead",Arc("RBMG_CableLoop_"+i,.18f+i*.018f,.003f,0,360,40,6),studioBlack,new Vector3(.17f,.012f+i*.006f,0),new Vector3(90,0,0));
            var lyric = StudioGroup(parent, "RBMG perforated lyric stand", new Vector3(-38.16f,StudioFloor,22.32f), 12);
            StudioRod(lyric,"Music stand stem",new Vector3(0,.02f,0),new Vector3(0,1.25f,0),.012f,studioBlack);
            for(int i=0;i<3;i++) { var direction=Quaternion.Euler(0,i*120,0)*Vector3.forward*.24f;StudioRod(lyric,"Tripod foot",new Vector3(0,.19f,0),direction,.008f,studioBlack); }
            StudioBox(lyric,"Lyric rest",new Vector3(0,1.32f,0),new Vector3(.42f,.29f,.012f),studioBlack,new Vector3(-16,0,0));
            StudioBox(lyric,"Marked-up lyric sheet",new Vector3(0,1.33f,.011f),new Vector3(.22f,.27f,.002f),studioIvory,new Vector3(-16,0,0),.001f);
        }

        static void MansionStudio(UnityEngine.SceneManagement.Scene scene, Transform root)
        {
            var mansion = scene.GetRootGameObjects().First(g => g.name == ExpansionMansion.RootName).transform;
            int before = All(scene).Sum(t => t.GetComponents<Collider>().Length);
            var source = All(scene).Where(t => !t.IsChildOf(root)).ToArray();
            var group = ExpansionKit.Group(root, "Rude Boys Music Group — P Doddy / Studio A");
            group.SetPositionAndRotation(mansion.position, mansion.rotation);
            studioBlack = Mat("RBMG graphite enamel", new Color(.027f,.033f,.038f), .36f, .15f);
            studioMetal = Mat("RBMG satin aluminium", new Color(.34f,.38f,.4f), .48f, .68f);
            studioBronze = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/MansionLuxury20261019/Materials/Brushed champagne accents.mat") ?? Mat("RBMG champagne bronze",new Color(.55f,.39f,.18f),.5f,.7f);
            studioWood = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/MansionRoomPolish20261019/Materials/Fitted library warm oak - generated and Flint Wood095.mat") ?? Mat("RBMG walnut",new Color(.20f,.11f,.065f),.32f);
            var wool = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/MansionCollection20261019/Materials/Studio acoustic wool.mat");
            studioFabric = Mat("RBMG midnight acoustic textile",new Color(.075f,.10f,.105f),.12f,0,wool ? wool.GetTexture("_BaseMap") : null,new Vector2(2,2));
            studioIvory = Mat("RBMG warm paper",new Color(.86f,.82f,.7f),.14f);
            studioLed = Mat("RBMG meter green",new Color(.10f,.6f,.40f),.2f,0,null,null,new Color(.12f,.8f,.50f));
            var amber=Mat("RBMG meter amber",new Color(.9f,.46f,.08f),.25f,0,null,null,new Color(.9f,.4f,.06f));
            var red=Mat("RBMG recording red",new Color(.6f,.025f,.015f),.3f,0,null,null,new Color(1.2f,.035f,.018f));
            var glow=Mat("RBMG warm concealed light",new Color(.9f,.70f,.40f),.3f,0,null,null,new Color(1.7f,1.1f,.50f));

            // Replace only the old studio visuals, keeping every original collider and interaction identity.
            var names = new[] { "Studio production workstation", "Studio keyboard", "Studio mouse", "Studio left monitor speaker", "Studio right monitor speaker", "Landing study bookcase", "Landing study bookcase tailored fitted library" };
            foreach(var t in source.Where(t=>names.Contains(t.name) || t.name=="Studio walnut acoustic frame" || t.name=="Studio fabric acoustic absorber")) HideRenderers(t);
            var desk=source.FirstOrDefault(t=>t.name=="Studio production workstation");
            float top=desk ? Bounds(desk.gameObject).max.y-mansion.position.y : StudioFloor+.78f;
            var console=StudioGroup(group,"RBMG 24-channel production console",new Vector3(-43.43f,StudioFloor,23.15f),90);
            float deck=top-StudioFloor;
            StudioBox(console,"Walnut console worktop",new Vector3(0,deck-.028f,0),new Vector3(2.65f,.056f,1.02f),studioWood,null,.018f);
            foreach(int side in new[]{-1,1})
            {
                StudioBox(console,"Graphite console pedestal",new Vector3(side*1.12f,(deck-.06f)/2,-.05f),new Vector3(.25f,deck-.06f,.77f),studioBlack);
                StudioBox(console,"Side cheek",new Vector3(side*1.30f,deck+.035f,.07f),new Vector3(.045f,.11f,.86f),studioWood,null,.015f);
            }
            StudioBox(console,"Recessed mixing deck",new Vector3(0,deck+.008f,.10f),new Vector3(2.40f,.024f,.59f),studioBlack);
            for(int channel=0;channel<24;channel++)
            {
                float x=-1.10f+channel*.0955f;
                StudioBox(console,"Channel fader slot",new Vector3(x,deck+.023f,.22f),new Vector3(.007f,.003f,.19f),studioMetal,null,.001f);
                StudioBox(console,"Fader cap",new Vector3(x,deck+.032f,.15f+(channel%5)*.027f),new Vector3(.045f,.016f,.022f),studioIvory,null,.003f);
                foreach(float z in new[]{-.10f,-.035f,.03f}) Part(console,"EQ rotary encoder",Rod("RBMG_EQKnob",.014f,.018f,10),channel%8==0?studioBronze:studioMetal,new Vector3(x,deck+.032f,z));
                for(int k=0;k<5;k++) StudioBox(console,"Channel signal meter",new Vector3(x,deck+.024f,-.16f-k*.012f),new Vector3(.017f,.003f,.007f),k==4?amber:studioLed,null,.001f);
            }
            StudioBox(console,"Pull-out MIDI keyboard tray",new Vector3(0,deck-.16f,.69f),new Vector3(1.50f,.055f,.30f),studioBlack);
            for(int key=0;key<29;key++)
            {
                float x=-.69f+key*.048f;
                StudioBox(console,"Ivory MIDI key",new Vector3(x,deck-.121f,.72f),new Vector3(.045f,.018f,.22f),studioIvory,null,.003f);
                if(new[]{0,1,3,4,5}.Contains(key%7))StudioBox(console,"Black MIDI key",new Vector3(x+.024f,deck-.102f,.66f),new Vector3(.026f,.025f,.12f),studioBlack,null,.003f);
            }
            StudioSpeaker(console,"Left professional nearfield",new Vector3(-1.02f,deck,-.32f),14);
            StudioSpeaker(console,"Right professional nearfield",new Vector3(1.02f,deck,-.32f),-14);
            StudioBox(console,"Desktop monitor controller",new Vector3(.70f,deck+.055f,.43f),new Vector3(.30f,.07f,.16f),studioMetal);
            Part(console,"Master monitor level",Rod("RBMG_MasterKnob",.038f,.02f,24),studioBlack,new Vector3(.72f,deck+.10f,.44f));
            StudioBox(console,"Compact DAW typing keyboard",new Vector3(0,deck+.035f,.44f),new Vector3(.45f,.025f,.12f),studioBlack);
            for(int row=0;row<4;row++)for(int key=0;key<12;key++)StudioBox(console,"Typing key",new Vector3(-.19f+key*.034f,deck+.052f,.40f+row*.025f),new Vector3(.027f,.007f,.018f),studioMetal,null,.001f);
            StudioBox(console,"DAW mouse",new Vector3(.40f,deck+.04f,.44f),new Vector3(.06f,.028f,.10f),studioBlack,null,.013f);

            var rack=StudioGroup(group,"RBMG outboard mastering rack",new Vector3(-43.45f,StudioFloor,25.25f),90);
            StudioBox(rack,"Rack shell",new Vector3(0,.48f,0),new Vector3(.65f,.96f,.62f),studioWood,null,.015f);
            StudioBox(rack,"Rack recessed front",new Vector3(0,.49f,.32f),new Vector3(.57f,.85f,.025f),studioBlack);
            for(int unit=0;unit<4;unit++)
            {
                float y=.20f+unit*.20f;
                StudioBox(rack,"19 inch rack unit",new Vector3(0,y,.345f),new Vector3(.53f,.17f,.035f),unit%2==0?studioMetal:studioBlack);
                foreach(int side in new[]{-1,1})
                {
                    StudioBox(rack,"Backlit VU meter",new Vector3(side*.12f,y+.02f,.367f),new Vector3(.105f,.065f,.006f),amber,null,.002f);
                    StudioRod(rack,"VU needle",new Vector3(side*.12f-.022f,y-.003f,.372f),new Vector3(side*.12f+.012f,y+.035f,.372f),.0015f,studioBlack);
                }
                for(int knob=0;knob<3;knob++) Part(rack,"Rack control",Rod("RBMG_RackKnob",.013f,.018f,12),studioBronze,new Vector3(-.18f+knob*.18f,y-.047f,.372f),new Vector3(90,0,0));
            }
            StudioText(rack,"RBMG  /  MASTER BUS",new Vector3(0,.93f,.365f),.50f,.035f,new Color(.8f,.75f,.62f));
            StudioHeadphones(rack,new Vector3(0,1.14f,0),0);
            StudioRod(rack,"Headphone rest",new Vector3(0,.96f,0),new Vector3(0,1.25f,0),.008f,studioBronze);

            // Independent vocal pod against the former fitted bookcase: its old collision stays behind
            // the new rear absorber wall, leaving the singer and the open doorway clear.
            var booth=StudioGroup(group,"RBMG VOCAL BOOTH — glazed tracking pod",Vector3.zero);
            const float front=-39.0f,back=-36.65f,south=21.72f,north=24.65f,height=2.86f;
            StudioBox(booth,"Booth isolated floor plinth",new Vector3((front+back)/2,StudioFloor+.025f,(south+north)/2),new Vector3(back-front,.05f,north-south),studioBlack);
            StudioBox(booth,"Booth charcoal rug",new Vector3((front+back)/2,StudioFloor+.054f,(south+north)/2),new Vector3(back-front-.12f,.012f,north-south-.12f),studioFabric);
            StudioBox(booth,"Booth acoustic rear wall concealing retained joinery",new Vector3(-37.02f,StudioFloor+height/2,(south+north)/2),new Vector3(.12f,height,north-south),studioBlack);
            StudioBox(booth,"Booth south isolation wall",new Vector3((front+back)/2,StudioFloor+height/2,south),new Vector3(back-front,height,.10f),studioFabric);
            StudioBox(booth,"Booth roof acoustic cap",new Vector3((front+back)/2,StudioFloor+height+.055f,(south+north)/2),new Vector3(back-front+.10f,.11f,north-south+.10f),studioBlack,null,.012f);
            foreach(float z in new[]{south,north}) StudioBox(booth,"Booth front structural mullion",new Vector3(front,StudioFloor+height/2,z),new Vector3(.08f,height,.08f),studioBronze);
            foreach(float y in new[]{.10f,.75f,height-.08f}) StudioBox(booth,"Booth glazing rail",new Vector3(front,StudioFloor+y,(south+north)/2),new Vector3(.075f,.065f,north-south),studioBlack);
            StudioBox(booth,"Booth control-room facing lower absorber",new Vector3(front+.01f,StudioFloor+.41f,(south+north)/2),new Vector3(.085f,.62f,north-south-.10f),studioFabric);
            var glass=Mat("RBMG low tint acoustic glazing",new Color(.38f,.62f,.68f,.09f),.92f);
            glass.SetFloat("_Surface",1);glass.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);glass.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_ZWrite",0);glass.SetFloat("_Cull",0);glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");glass.renderQueue=3000;EditorUtility.SetDirty(glass);
            StudioBox(booth,"Double glazed sight line to producer",new Vector3(front,StudioFloor+1.77f,(south+north)/2),new Vector3(.012f,1.92f,north-south-.11f),glass,null,.001f);
            // The side door is parked inward. The clear opening is 0.95 m; it adds no new gameplay doorway.
            StudioBox(booth,"Booth north acoustic return",new Vector3(-37.35f,StudioFloor+height/2,north),new Vector3(1.29f,height,.10f),studioBlack);
            foreach(float x in new[]{-38.96f,-37.96f})StudioBox(booth,"Booth doorway jamb",new Vector3(x,StudioFloor+height/2,north),new Vector3(.065f,height,.075f),studioBronze);
            StudioBox(booth,"Booth doorway lintel",new Vector3(-38.46f,StudioFloor+height-.12f,north),new Vector3(1.02f,.24f,.08f),studioBlack);
            var door=StudioGroup(booth,"Open booth acoustic door",new Vector3(-37.96f,StudioFloor,north),-68);
            foreach(float x in new[]{-.89f,-.03f}) StudioBox(door,"Solid door stile",new Vector3(x,1.27f,0),new Vector3(.06f,2.54f,.065f),studioWood);
            StudioBox(door,"Acoustic door lower panel",new Vector3(-.46f,.47f,0),new Vector3(.86f,.94f,.065f),studioWood,null,.012f);
            StudioBox(door,"Acoustic door upper rail",new Vector3(-.46f,2.38f,0),new Vector3(.86f,.32f,.065f),studioWood);
            StudioBox(door,"Acoustic door middle rail",new Vector3(-.46f,1.0f,0),new Vector3(.86f,.08f,.065f),studioWood);
            StudioBox(door,"Door vision pane",new Vector3(-.46f,1.63f,0),new Vector3(.80f,1.18f,.01f),glass,null,.001f);
            StudioRod(door,"Brushed pull",new Vector3(-.82f,1.03f,-.073f),new Vector3(-.82f,1.31f,-.073f),.011f,studioBronze);
            foreach(float z in new[]{22.20f,22.9f,23.6f,24.2f})
            {
                StudioBox(booth,"Deep broadband rear absorber",new Vector3(-37.14f,StudioFloor+1.55f,z),new Vector3(.15f,1.96f,.53f),studioFabric,null,.018f);
                for(int k=0;k<3;k++)StudioBox(booth,"Walnut acoustic scattering batten",new Vector3(-37.23f,StudioFloor+1.55f,z-.18f+k*.18f),new Vector3(.025f,1.96f,.025f),studioWood);
            }
            StudioBox(booth,"Booth ceiling cloud",new Vector3(-38.05f,StudioFloor+2.69f,23.14f),new Vector3(1.54f,.12f,2.18f),studioFabric,null,.018f);
            StudioBox(booth,"Booth warm cove",new Vector3(front+.09f,StudioFloor+height-.12f,23.18f),new Vector3(.015f,.018f,2.55f),glow);
            var boothLight=ExpansionKit.Group(booth,"RBMG booth soft working light").gameObject.AddComponent<Light>();boothLight.type=LightType.Point;boothLight.transform.localPosition=new Vector3(-38.10f,StudioFloor+2.49f,23.23f);boothLight.color=new Color(1,.82f,.60f);boothLight.intensity=2.7f;boothLight.range=3.7f;boothLight.shadows=LightShadows.None;
            StudioMicrophone(booth);
            StudioHeadphones(booth,new Vector3(-37.34f,StudioFloor+1.15f,24.12f),90);
            var cue=StudioGroup(booth,"RBMG performer headphone cue mix",new Vector3(-37.27f,StudioFloor+1.18f,24.22f),-90);
            StudioBox(cue,"Headphone amplifier",Vector3.zero,new Vector3(.25f,.14f,.06f),studioBlack);
            StudioText(cue,"CUE 01",new Vector3(0,.026f,.035f),.19f,.035f,new Color(.7f,.8f,.72f));
            foreach(var r in booth.GetComponentsInChildren<MeshRenderer>().Where(r=>r.sharedMaterial==glass)) { r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false; }

            // Room-scale treatment: absorbers at the console, two suspended clouds, corner traps and a
            // timber diffuser behind the listening sofa. Keep all walkable approaches and existing doors.
            foreach(float z in new[]{22.25f,23.15f,24.05f,26.85f,27.65f})
            {
                StudioBox(group,"RBMG framed broadband absorber",new Vector3(-44.26f,StudioFloor+1.93f,z),new Vector3(.14f,1.72f,.69f),studioWood);
                StudioBox(group,"RBMG dark woven absorber face",new Vector3(-44.17f,StudioFloor+1.93f,z),new Vector3(.045f,1.61f,.58f),studioFabric,null,.012f);
            }
            foreach(float z in new[]{22.2f,24.0f})
            {
                StudioBox(group,"RBMG suspended control-room cloud",new Vector3(-42.45f,StudioFloor+3.10f,z),new Vector3(2.45f,.15f,1.30f),studioFabric,null,.025f);
                foreach(float x in new[]{-43.35f,-41.55f})foreach(float dz in new[]{-.45f,.45f}) StudioRod(group,"Cloud suspension cable",new Vector3(x,StudioFloor+3.2f,z+dz),new Vector3(x,5.64f,z+dz),.0025f,studioMetal);
            }
            foreach(float z in new[]{21.94f,28.80f})StudioBox(group,"RBMG corner bass trap",new Vector3(-44.21f,StudioFloor+1.45f,z),new Vector3(.36f,2.90f,.37f),studioFabric,null,.035f);
            for(int i=0;i<25;i++)StudioBox(group,"RBMG listening-wall walnut diffuser",new Vector3(-42.3f+i*.16f,StudioFloor+1.92f,29.02f-(i%4)*.018f),new Vector3(.055f,1.45f,.07f+(i%4)*.025f),studioWood);

            var badge=StudioGroup(group,"RUDE BOYS MUSIC GROUP — original satirical label identity",new Vector3(-44.12f,StudioFloor+3.31f,23.43f),90);
            StudioBox(badge,"Floating charcoal label plaque",Vector3.zero,new Vector3(3.10f,.78f,.055f),studioBlack,null,.015f);
            foreach(int side in new[]{-1,1})StudioBox(badge,"Champagne plaque rule",new Vector3(0,side*.356f,.032f),new Vector3(2.94f,.012f,.01f),studioBronze);
            StudioText(badge,"RUDE BOYS",new Vector3(0,.16f,.035f),2.78f,.28f,new Color(.90f,.82f,.64f));
            StudioText(badge,"M U S I C   G R O U P",new Vector3(0,-.08f,.035f),2.62f,.11f,new Color(.77f,.73f,.64f));
            StudioText(badge,"P DODDY  /  STUDIO A",new Vector3(0,-.265f,.035f),2.15f,.075f,new Color(.58f,.61f,.59f),false);
            var onAir=StudioGroup(group,"RBMG vocal booth recording indicator",new Vector3(front-.06f,StudioFloor+2.61f,23.18f),-90);
            StudioBox(onAir,"Backlit recording sign",Vector3.zero,new Vector3(1.32f,.16f,.045f),studioBlack);
            StudioText(onAir,"RECORDING  /  BOOTH 01",new Vector3(0,0,.028f),1.19f,.075f,new Color(1,.18f,.11f));
            StudioBox(onAir,"Recording tally lamp",new Vector3(-.61f,0,.029f),new Vector3(.035f,.095f,.008f),red);
            // A pair of plausible award plaques delivers the joke through fictional releases.
            for(int award=0;award<2;award++)
            {
                var plaque=StudioGroup(group,"RBMG certified fictional release",new Vector3(-43.15f+award*1.02f,StudioFloor+2.28f,21.57f),0);
                StudioBox(plaque,"Award walnut frame",Vector3.zero,new Vector3(.78f,1.05f,.045f),studioWood);
                StudioBox(plaque,"Award midnight mount",new Vector3(0,0,.027f),new Vector3(.71f,.98f,.012f),studioBlack);
                Part(plaque,"Gold record",Lathe("RBMG_GoldRecord",new[]{new Vector2(0,0),new Vector2(.23f,0),new Vector2(.23f,.005f),new Vector2(0,.005f)},48),studioBronze,new Vector3(0,.13f,.039f),new Vector3(90,0,0));
                Part(plaque,"Record centre label",Lathe("RBMG_RecordLabel",new[]{new Vector2(0,0),new Vector2(.068f,0),new Vector2(.068f,.002f),new Vector2(0,.002f)},32),studioBlack,new Vector3(0,.13f,.046f),new Vector3(90,0,0));
                StudioText(plaque,award==0?"BAD DECISIONS":"CEASE & DESIST",new Vector3(0,-.22f,.045f),.65f,.048f,new Color(.84f,.78f,.65f));
                StudioText(plaque,award==0?"GOOD TAKES":"THE DELUXE EDITION",new Vector3(0,-.31f,.045f),.62f,.04f,new Color(.60f,.64f,.63f),false);
                StudioText(plaque,"RUDE BOYS MUSIC GROUP",new Vector3(0,-.42f,.045f),.65f,.029f,new Color(.70f,.65f,.53f),false);
            }
            var session=StudioGroup(group,"RBMG session slate",new Vector3(-43.08f,StudioFloor+1.12f,25.25f),90);
            StudioBox(session,"Session notes clipboard",Vector3.zero,new Vector3(.38f,.30f,.024f),studioBlack);
            StudioText(session,"STUDIO A\nALL HITS. NO MANNERS.",new Vector3(0,0,.018f),.34f,.11f,new Color(.85f,.81f,.69f));
            int added=All(scene).Sum(t=>t.GetComponents<Collider>().Length)-before;
            Log.Add($"studio: Rude Boys Music Group / P Doddy Studio A; 24-channel console, MIDI keys, paired nearfields, 4-unit outboard rack, two overhead clouds, bass traps, diffuser, satirical label plaque and two gold records; vocal booth 2.35 x 2.93 m with microphone, shock mount, pop screen, lyric stand and headphones; added colliders {added}, added lights 1");
            if(added!=0)throw new System.InvalidOperationException("Studio dressing must remain render-only.");
        }

        static readonly (string name, Vector3 from, Vector3 to)[] StudioViews =
        {
            ("s01_control_room",new Vector3(-37.8f,3.05f,27.8f),new Vector3(-43.05f,2.85f,23.65f)),
            ("s02_console",new Vector3(-41.05f,2.90f,24.35f),new Vector3(-43.45f,2.25f,23.15f)),
            ("s03_vocal_booth",new Vector3(-41.5f,3.02f,25.3f),new Vector3(-37.85f,2.90f,23.15f)),
            ("s04_inside_booth",new Vector3(-38.55f,2.95f,24.20f),new Vector3(-37.95f,2.97f,22.65f)),
            ("s05_label_identity",new Vector3(-40.75f,4.05f,23.4f),new Vector3(-44.15f,4.56f,23.43f)),
            ("s06_listening_lounge",new Vector3(-42.5f,3.0f,24.9f),new Vector3(-39.8f,2.70f,27.9f)),
        };

        public static void StudioApplyAndShoot()
        {
            Directory.CreateDirectory(StudioOutput);
            string backup=StudioOutput+"/DetroitNeighborhood.before-studio.unity";
            if(!File.Exists(backup))
            {
                File.Copy(ExpansionBuilder.ScenePath,backup);
                EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath,OpenSceneMode.Single);
                StudioShots("before");
            }
            Apply();
            StudioShots("after");
        }

        public static void StudioVerify()
        {
            StudioApplyAndShoot();
            ExpansionBuilder.BakePlayerNavigation();
            ExpansionValidation.Run();
        }

        static void StudioShots(string phase)
        {
            string folder=StudioOutput+"/"+phase;Directory.CreateDirectory(folder);
            var mansion=GameObject.Find(ExpansionMansion.RootName).transform;
            foreach(var view in StudioViews)
                ExpansionCapture.View("../../../"+folder+"/"+view.name+".png",mansion.TransformPoint(view.from),mansion.TransformPoint(view.to),65,1280,720,160);
            // A plan at the booth ceiling line verifies the door approach and retained room circulation.
            var corners=new[]{mansion.TransformPoint(new Vector3(-44.8f,0,21.4f)),mansion.TransformPoint(new Vector3(-36.25f,0,29.3f))};
            ExpansionCapture.Plan("../../../"+folder+"/s07_studio_plan.png",new Vector2(Mathf.Min(corners[0].x,corners[1].x),Mathf.Min(corners[0].z,corners[1].z)),new Vector2(Mathf.Max(corners[0].x,corners[1].x),Mathf.Max(corners[0].z,corners[1].z)),mansion.position.y+StudioFloor+2.5f,mansion.position.y+StudioFloor-.1f,90,true,1);
        }
    }
}
#endif
