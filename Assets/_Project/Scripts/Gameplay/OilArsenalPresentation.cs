using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>Shared, cosmetic weapon geometry and short effects; never applies damage or motion.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class OilArsenalPresentation:MonoBehaviour
    {
        private NetworkPlayerCharacter _player;
        private Transform _gun,_axe,_bottle,_rightHand;
        public Vector3 axeGripEuler = new Vector3(0, 90, -90);
        public Vector3 gunGripEuler = new Vector3(0, 90, -90);
        private TrailRenderer _rushTrail;
        private static Material _dark,_gold,_blue,_steel,_wood,_trail;
        public static void Attach(NetworkPlayerCharacter player)
        {
            if(player.GetComponent<OilArsenalPresentation>())return;
            var visual=player.gameObject.AddComponent<OilArsenalPresentation>();visual.Build(player);
        }
        private static Material Make(string name,Color color,bool unlit=false)
        {
            // Unlit is optional in saved-scene builds; Lit is already referenced by the map.
            var shader=Shader.Find(unlit?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit")
                ??Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");
            var m=new Material(shader){name=name,color=color};if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.48f);
            if(unlit&&m.HasProperty("_EmissionColor")){m.SetColor("_EmissionColor",color);m.EnableKeyword("_EMISSION");}
            return m;
        }
        private static void Materials()
        {
            if(_trail)return;
            _dark=Make("Oil gun black",new Color(.055f,.08f,.09f));_gold=Make("Oil gun tank",new Color(.95f,.68f,.16f));
            _blue=Make("Oil gun cap",new Color(.11f,.56f,.68f));_steel=Make("Axe steel",new Color(.62f,.68f,.71f));
            _wood=Make("Axe grip",new Color(.25f,.12f,.065f));_trail=Make("Oil pressure jet",new Color(1,.83f,.24f),true);
        }
        private static Transform Part(Transform parent,string name,PrimitiveType type,Vector3 position,Vector3 scale,Material mat)
        {
            var go=GameObject.CreatePrimitive(type);go.name=name;go.transform.SetParent(parent,false);
            go.transform.localPosition=position;go.transform.localScale=scale;
            var collider=go.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
            go.GetComponent<Renderer>().sharedMaterial=mat;return go.transform;
        }
        private void Build(NetworkPlayerCharacter player)
        {
            _player=player;Materials();var parent=player.hunterVisualRoot.transform;
            _gun=new GameObject("Baby Oil Pressure Gun").transform;_gun.SetParent(parent,false);
            Part(_gun,"Pressure receiver",PrimitiveType.Cube,new Vector3(0,.06f,.12f),new Vector3(.16f,.18f,.42f),_dark);
            var barrel=Part(_gun,"Nozzle",PrimitiveType.Cylinder,new Vector3(0,.07f,.42f),new Vector3(.09f,.17f,.09f),_steel);barrel.localRotation=Quaternion.Euler(90,0,0);
            Part(_gun,"Grip",PrimitiveType.Cube,new Vector3(0,-.1f,.02f),new Vector3(.11f,.23f,.14f),_dark);
            Part(_gun,"Baby oil reservoir",PrimitiveType.Capsule,new Vector3(0,.27f,.11f),new Vector3(.21f,.19f,.21f),_gold);
            Part(_gun,"Reservoir cap",PrimitiveType.Cylinder,new Vector3(0,.47f,.11f),new Vector3(.13f,.045f,.13f),_blue);
            Part(_gun,"Tank label",PrimitiveType.Cube,new Vector3(0,.28f,.214f),new Vector3(.13f,.16f,.015f),_steel);
            var label=new GameObject("BABY OIL label");label.transform.SetParent(_gun,false);
            label.transform.localPosition=new Vector3(0,.28f,.225f);label.transform.localScale=Vector3.one*.006f;
            var lettering=label.AddComponent<TextMesh>();lettering.text="BABY\nOIL";lettering.fontSize=28;
            lettering.characterSize=.5f;lettering.anchor=TextAnchor.MiddleCenter;lettering.alignment=TextAlignment.Center;lettering.color=Color.black;
            lettering.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");label.GetComponent<Renderer>().sharedMaterial=lettering.font.material;
            _axe=new GameObject("Hunter Axe").transform;_axe.SetParent(parent,false);
            Part(_axe,"Axe shaft",PrimitiveType.Cylinder,new Vector3(0,.18f,0),new Vector3(.045f,.44f,.045f),_wood);
            Part(_axe,"Steel axe head",PrimitiveType.Cube,new Vector3(.11f,.54f,0),new Vector3(.36f,.19f,.07f),_steel);
            var edge=Part(_axe,"Axe cutting edge",PrimitiveType.Cube,new Vector3(.28f,.54f,0),new Vector3(.08f,.28f,.035f),_steel);edge.localRotation=Quaternion.Euler(0,0,-12);
            Part(_axe,"Grip wrap",PrimitiveType.Cylinder,new Vector3(0,-.12f,0),new Vector3(.06f,.12f,.06f),_dark);
            _bottle=new GameObject("Held oil throwable").transform;_bottle.SetParent(parent,false);
            Part(_bottle,"Bottle",PrimitiveType.Capsule,new Vector3(0,.09f,0),new Vector3(.09f,.11f,.09f),_gold);
            Part(_bottle,"Cap",PrimitiveType.Cylinder,new Vector3(0,.22f,0),new Vector3(.055f,.025f,.055f),_blue);
            foreach(var t in parent.GetComponentsInChildren<Transform>(true))
            {
                string name=t.name.ToLowerInvariant();
                if(name=="hand_r"||name=="cc_base_r_hand")_rightHand=t;
            }
            if(player.equippedOilVisual)player.equippedOilVisual.SetActive(false);
            var trailObject=new GameObject("Oil rush wake");trailObject.transform.SetParent(player.transform,false);
            trailObject.transform.localPosition=new Vector3(0,.08f,0);
            _rushTrail=trailObject.AddComponent<TrailRenderer>();_rushTrail.sharedMaterial=_trail;
            _rushTrail.time=.3f;_rushTrail.startWidth=.65f;_rushTrail.endWidth=.02f;
            _rushTrail.minVertexDistance=.15f;_rushTrail.emitting=false;
        }
        private void LateUpdate()
        {
            if(!_player||!_gun)return;
            bool visible=_player.IsSpawned&&_player.IsAlive.Value&&!_player.IsHidden.Value&&!_player.IsRecoveryProxy.Value&&
                _player.Role.Value==Networking.PlayerRole.Hunter&&_player.hunterVisualRoot.activeInHierarchy;
            var equipment=_player.ActiveHunterEquipment.Value;
            _gun.gameObject.SetActive(visible&&equipment==HunterEquipment.OilGun);
            _axe.gameObject.SetActive(visible&&equipment==HunterEquipment.Axe);
            bool holdingBottle=_player.ActionBusy&&(_player.ActionState.Value.kind==CharacterAction.Equip ||
                (_player.ActionState.Value.kind==CharacterAction.Throw&&_player.ActionElapsed<CombatTimeline.ThrowContact));
            _bottle.gameObject.SetActive(visible&&equipment==HunterEquipment.Throwable&&holdingBottle);
            _rushTrail.emitting=visible&&(_player.OilRushRemaining.Value>0||_player.IsOilSliding.Value);
            var t=_player.transform;
            WeaponGrip.Follow(_gun,_rightHand,t,new Vector3(.32f,1.12f,.3f),new Vector3(.02f,.015f,0),gunGripEuler,.8f);
            WeaponGrip.Follow(_axe,_rightHand,t,new Vector3(.32f,1.05f,.25f),new Vector3(.02f,0,0),axeGripEuler,.8f);
            WeaponGrip.Follow(_bottle,_rightHand,t,new Vector3(.32f,1.15f,.3f),Vector3.zero,axeGripEuler);
            if(_player.equippedOilVisual)_player.equippedOilVisual.SetActive(false);
        }
        public void Fire(Vector3 start,Vector3 end,bool hit)
        {
            Materials();
            if(_gun)start=_gun.TransformPoint(new Vector3(0,.07f,.59f));
            var go=new GameObject("Oil gun jet");var line=go.AddComponent<LineRenderer>();
            line.sharedMaterial=_trail;line.positionCount=2;line.SetPosition(0,start);line.SetPosition(1,end);
            line.startWidth=.055f;line.endWidth=hit ? .12f : .04f;Destroy(go,.16f);
            var splash=Part(null,"Oil hit splash",PrimitiveType.Sphere,end,Vector3.one*(hit ? .28f : .12f),_gold);Destroy(splash.gameObject,.2f);
        }
        public void Rush(){if(_rushTrail)_rushTrail.Clear();}
    }
}
