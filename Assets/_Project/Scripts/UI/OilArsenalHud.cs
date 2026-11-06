using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public sealed class OilArsenalHud:MonoBehaviour
    {
        private NetworkPlayerCharacter _player;
        private Text _text,_notice,_reticle,_amount,_lockName,_lockHint;
        private HudStrokes _lockMark;
        private Canvas _canvas;
        private NetworkPlayerCharacter _lockNamed;
        private int _lockMetres=-1;
        private NetworkPlayerCharacter _hintTarget;
        private float _hintCheckAt;
        private RectTransform _supply;
        private Image _supplyFill;
        private int _lastPressure=-1,_lastBottles=-1;
        private float _supplyUsedAt=-10;
        private RectTransform _panel;
        private float _noticeUntil;
        public static void Attach(NetworkPlayerCharacter player)
        {
            if(player.GetComponentInChildren<OilArsenalHud>())return;
            var go=new GameObject("Oil Arsenal HUD",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            go.transform.SetParent(player.transform,false);go.AddComponent<OilArsenalHud>().Build(player);
        }
        private void Build(NetworkPlayerCharacter player)
        {
            _player=player;var canvas=GetComponent<Canvas>();_canvas=canvas;canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=2;
            var scaler=GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;UiScale.Apply(scaler,new Vector2(1280,720));scaler.matchWidthOrHeight=.5f;
            _panel=UiFactory.CreatePanel(transform,"Oil weapon status",new Vector2(.67f,.025f),new Vector2(.985f,.25f),Vector2.zero,Vector2.zero,new Color(.04f,.08f,.095f,.9f));
            _text=UiFactory.CreateText(_panel,"Oil weapon readout","",15,TextAnchor.UpperLeft,new Color(1,.86f,.4f),Vector2.zero,Vector2.one,new Vector2(12,8),new Vector2(-12,-8));
            _notice=UiFactory.CreateText(transform,"Oil event notice","",20,TextAnchor.MiddleCenter,new Color(1,.85f,.35f),new Vector2(.28f,.62f),new Vector2(.83f,.7f),Vector2.zero,Vector2.zero);
            _reticle=UiFactory.CreateText(transform,"Oil aiming dot","+",22,TextAnchor.MiddleCenter,new Color(1,.9f,.5f),new Vector2(.48f,.48f),new Vector2(.52f,.52f),Vector2.zero,Vector2.zero);
            // Corners round the guest the lock-on or the oil gun is on, sized to them, with who it is under a real lock.
            _lockMark=HudKit.Make<HudStrokes>(transform,"Lock on mark");_lockMark.thickness=3f;_lockMark.color=new Color(1f,.32f,.22f);_lockMark.Draw(HudIcons.LockCorners);
            var mark=_lockMark.rectTransform;mark.anchorMin=mark.anchorMax=new Vector2(.5f,.5f);_lockMark.enabled=false;
            _lockName=UiFactory.CreateText(transform,"Lock on name","",14,TextAnchor.MiddleCenter,new Color(1f,.42f,.32f),new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,Vector2.zero);
            _lockName.rectTransform.sizeDelta=new Vector2(280,24);_lockName.enabled=false;_lockName.supportRichText=false;
            _lockName.gameObject.AddComponent<Outline>().effectColor=new Color(0,0,0,.85f);
            // A controller, the first few times: how to get the camera back from an automatic lock, or what to press for a guest it can't reach, right where the guest is.
            _lockHint=UiFactory.CreateText(transform,"Lock on hint","",15,TextAnchor.MiddleCenter,HudKit.Gold,new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,Vector2.zero);
            _lockHint.rectTransform.sizeDelta=new Vector2(380,28);_lockHint.enabled=false;
            _lockHint.gameObject.AddComponent<Outline>().effectColor=new Color(0,0,0,.85f);
            _supply=UiFactory.CreatePanel(transform,"Clear oil quantity",new Vector2(.405f,.405f),new Vector2(.595f,.442f),Vector2.zero,Vector2.zero,new Color(.015f,.035f,.055f,.78f));
            _amount=UiFactory.CreateText(_supply,"Actual oil charges","",13,TextAnchor.MiddleCenter,new Color(.88f,.96f,1),Vector2.zero,Vector2.one,new Vector2(6,3),new Vector2(-6,1));
            var fill=UiFactory.CreatePanel(_supply,"Oil pressure fill",new Vector2(.025f,0),new Vector2(.975f,.08f),Vector2.zero,Vector2.zero,new Color(.66f,.88f,1,.95f));
            _supplyFill=fill.GetComponent<Image>();
            foreach(var graphic in GetComponentsInChildren<Graphic>())graphic.raycastTarget=false;
        }
        public static void Notice(NetworkPlayerCharacter player,string message,float seconds)
        {
            var hud=player.GetComponentInChildren<OilArsenalHud>();if(!hud)return;
            hud._notice.text=message;hud._noticeUntil=Time.unscaledTime+seconds;
        }
        // Lit when the weapon in hand would reach a guest: the axe (with its lunge) by distance and facing, the oil gun by
        // the crosshair ray and its assist.
        private bool OnTarget()
        {
            var cam=Camera.main;
            if(_player.ActiveHunterEquipment.Value!=HunterEquipment.Axe&&_player.TouchOilTarget()!=null)return true;
            foreach(var other in NetworkPlayerCharacter.MechanicsActors)
            {
                if(other==null||other==_player||!other.IsSpawned||!other.IsAlive.Value||other.IsHidden.Value||other.Role.Value!=PlayerRole.Survivor)continue;
                Vector3 to=other.transform.position-_player.transform.position;to.y=0;
                if(_player.ActiveHunterEquipment.Value==HunterEquipment.Axe)
                {
                    float reach=Config.GameConfig.Instance!=null?Config.GameConfig.Instance.hunterMeleeRange:2.4f;
                    if(to.magnitude<=reach+CombatAimRules.AxeLungeReach*.5f&&to.sqrMagnitude>.01f&&Vector3.Dot(_player.transform.forward,to.normalized)>.55f)return true;
                }
                else if(_player.ActiveHunterEquipment.Value==HunterEquipment.OilGun&&cam)
                {
                    Vector3 origin=_player.transform.position+Vector3.up*1.35f,direction=_player.CrosshairAimPoint()-origin;
                    if(CombatAimRules.WithinOilAssist(origin,direction,other.transform.position+Vector3.up,OilArsenalRules.Range,NetworkPlayerCharacter.PadAim,out _))return true;
                }
            }
            return false;
        }

        private void ShowLockHint(bool hunter)
        {
            bool allowed=hunter&&GameControls.UsingController&&GameplayHudUI.IsEssentialHudVisible&&!PlayerMenuUI.IsOpen;
            bool auto=allowed&&_player.LockOnIsAuto&&ControlHints.TeachAutoLock,teach=allowed&&!_player.LockOnActive&&ControlHints.TeachLock;
            if(!auto&&!teach){_lockHint.enabled=false;_hintTarget=null;return;}
            if(auto){_hintTarget=_player.LockOnTarget;_hintCheckAt=0f;}
            else if(Time.unscaledTime>=_hintCheckAt){_hintCheckAt=Time.unscaledTime+.25f;_hintTarget=_player.TriggerOnlyCandidate();}
            var cam=Camera.main;
            Vector3 screen=_hintTarget!=null&&cam?cam.WorldToScreenPoint(_hintTarget.transform.position+Vector3.up*2.15f):Vector3.zero;
            _lockHint.enabled=_hintTarget!=null&&screen.z>0f;
            if(!_lockHint.enabled)return;
            if(auto)screen.y+=20f*Mathf.Max(.01f,_canvas.scaleFactor);   // clear of the brackets round them
            string text=auto?ControlHints.AutoLockLine:$"{GameControls.LockOnLabel.ToUpperInvariant()}: LOCK ON";
            if(_lockHint.text!=text)_lockHint.text=text;
            _lockHint.rectTransform.position=new Vector3(screen.x,screen.y,0f);
        }

        private void ShowTouchLock(bool show)
        {
            var target=show?(_player.LockOnTarget!=null?_player.LockOnTarget:_player.TouchOilTarget()):null;var cam=Camera.main;
            Vector3 feet=target!=null&&cam?cam.WorldToScreenPoint(target.transform.position):Vector3.zero;
            Vector3 head=target!=null&&cam?cam.WorldToScreenPoint(target.transform.position+Vector3.up*1.9f):Vector3.zero;
            bool on=target!=null&&feet.z>0f&&head.z>0f;
            _lockMark.enabled=on;
            bool named=on&&target==_player.LockOnTarget;
            _lockName.enabled=named;
            if(!on)return;
            float units=Mathf.Max(.01f,_canvas.scaleFactor),height=Mathf.Clamp((head.y-feet.y)/units*1.14f,46f,430f);
            float pulse=named?1f+.035f*Mathf.Sin(Time.unscaledTime*7f):1f;
            _lockMark.rectTransform.position=new Vector3((feet.x+head.x)*.5f,(feet.y+head.y)*.5f,0f);
            _lockMark.rectTransform.sizeDelta=new Vector2(height*.62f,height)*pulse;
            if(!named)return;
            _lockName.rectTransform.position=new Vector3(feet.x,feet.y-16f*units,0f);
            int metres=Mathf.RoundToInt(Vector3.Distance(_player.transform.position,target.transform.position));
            if(target!=_lockNamed||metres!=_lockMetres)
            {
                _lockNamed=target;_lockMetres=metres;
                _lockName.text=$"{target.PlayerNameNet.Value.ToString().ToUpperInvariant()}  ·  {metres} M";
            }
        }

        private void Update()
        {
            if(!_player)return;
            bool playing=_player.IsAlive.Value&&MatchStateNetwork.Instance!=null&&MatchStateNetwork.Instance.Phase.Value==MatchPhase.Playing;
            bool hunter=playing&&_player.Role.Value==PlayerRole.Hunter;
            bool sliding=playing&&_player.IsOilSliding.Value;
            int oil=_player.OilGunPressure.Value,bottles=_player.BabyOilCount.Value;
            if((_lastPressure>=0&&oil!=_lastPressure)||(_lastBottles>=0&&bottles!=_lastBottles))_supplyUsedAt=Time.unscaledTime;
            _lastPressure=oil;_lastBottles=bottles;
            // Touch screens show his oil on the summary card (GameplayHudUI.Phone); the mid-screen bar was clutter there.
            bool showSupply=hunter&&!PhoneHudLayout.MatchHud&&GameplayHudUI.IsEssentialHudVisible&&!PlayerMenuUI.IsOpen&&
                (_player.ActiveHunterEquipment.Value!=HunterEquipment.Axe||_player.OilRushRemaining.Value>0||Time.unscaledTime-_supplyUsedAt<1.8f);
            _supply.gameObject.SetActive(showSupply);
            if(showSupply)
            {
                _amount.text=$"OIL {oil}/{_player.OilGunCapacity}  ·  BOTTLES {bottles}";
                _supplyFill.rectTransform.anchorMax=new Vector2(Mathf.Lerp(.025f,.975f,Mathf.Clamp01(oil/(float)Mathf.Max(1,_player.OilGunCapacity))),.08f);
                _supplyFill.color=oil>0?new Color(.66f,.88f,1,.95f):new Color(1,.65f,.3f,.95f);
            }
            _panel.gameObject.SetActive(false);
            _reticle.enabled=hunter&&GameplayHudUI.IsEssentialHudVisible&&!PlayerMenuUI.IsOpen;
            if(_reticle.enabled)
            {
                bool onTarget=OnTarget();
                _reticle.color=onTarget?new Color(1f,.32f,.22f):new Color(1,.9f,.5f);
                _reticle.fontSize=onTarget?28:22;
            }
            ShowTouchLock(hunter&&GameplayHudUI.IsEssentialHudVisible&&!PlayerMenuUI.IsOpen);
            ShowLockHint(hunter);
            if(!playing||!GameplayHudUI.IsEssentialHudVisible||Time.unscaledTime>=_noticeUntil)_notice.text="";
            if(sliding){_text.text=$"OIL SLIDE  {_player.OilSlideRemaining.Value:0.0}s\nSteer sideways into cover.\nStun the hunter with your bat to break free.";return;}
            if(!hunter)return;
            int kills=_player.OilEliminations.Value;
            int pressure=_player.OilGunPressure.Value;
            string fire=pressure<1?"RECHARGING":_player.OilFireCooldown.Value>0?$"{_player.OilFireCooldown.Value:0.0}s":"READY";
            string spray=!_player.SprayUnlocked?"IN THE POWER CASE":_player.OilSprayCooldown.Value>0?$"{_player.OilSprayCooldown.Value:0.0}s":pressure<3?"NEEDS 3 PRESSURE":"READY · 3 PRESSURE";
            string rush=!_player.RushUnlocked?"IN THE POWER CASE":_player.OilRushCooldown.Value>0?$"{_player.OilRushCooldown.Value:0.0}s":pressure<2?"NEEDS 2 PRESSURE":"READY · 2 PRESSURE";
            string gun=GameControls.Hint(GameControls.FireLabel,"OIL GUN","G / MMB");
            string sprayKey=GameControls.Hint(GameControls.PadName(PadLayout.Left),"WIDE SPRAY","R");
            string rushKey=GameControls.Hint(GameControls.PadName(PadLayout.Right),"OIL RUSH","T");
            string axe=GameControls.Hint(GameControls.AttackLabel,"ATTACK","LMB / V");
            string bottle=GameControls.Hint(GameControls.PadName(PadLayout.Item),"BOTTLE","B");
            var trapMatch=MatchStateNetwork.Instance;
            string traps=trapMatch!=null&&trapMatch.OilTraps!=null?$"\n[Hold {bottle}] Slip trap — {trapMatch.OilTrapCharges.Value} ready · {trapMatch.OilTraps.Count}/{OilTrapRules.MaxActive} set{(trapMatch.OilTrapCharges.Value<OilTrapRules.MaxCharges?$" · next {trapMatch.OilTrapRecharge.Value:0}s":"")}":"";
            _text.text=$"BABY OIL GUN  {_player.OilGunPressure.Value}/{_player.OilGunCapacity}   ·   {kills} KILLS\n[{gun}] Fire — {fire}\n[{sprayKey}] Wide spray — {spray}\n[{rushKey}] Oil rush — {rush}\n[{axe}] Axe   [{bottle}] Throw oil bottle\nPressure recharges every {OilArsenalRules.RechargeSeconds(kills):0}s{traps}";
        }
    }
}
