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
        private Text _text,_notice,_reticle;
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
            _player=player;var canvas=GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=2;
            var scaler=GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;UiScale.Apply(scaler,new Vector2(1280,720));scaler.matchWidthOrHeight=.5f;
            _panel=UiFactory.CreatePanel(transform,"Oil weapon status",new Vector2(.67f,.025f),new Vector2(.985f,.25f),Vector2.zero,Vector2.zero,new Color(.04f,.08f,.095f,.9f));
            _text=UiFactory.CreateText(_panel,"Oil weapon readout","",15,TextAnchor.UpperLeft,new Color(1,.86f,.4f),Vector2.zero,Vector2.one,new Vector2(12,8),new Vector2(-12,-8));
            _notice=UiFactory.CreateText(transform,"Oil event notice","",20,TextAnchor.MiddleCenter,new Color(1,.85f,.35f),new Vector2(.28f,.62f),new Vector2(.83f,.7f),Vector2.zero,Vector2.zero);
            _reticle=UiFactory.CreateText(transform,"Oil aiming dot","+",22,TextAnchor.MiddleCenter,new Color(1,.9f,.5f),new Vector2(.48f,.48f),new Vector2(.52f,.52f),Vector2.zero,Vector2.zero);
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
                    if(CombatAimRules.WithinOilAssist(origin,direction,other.transform.position+Vector3.up,OilArsenalRules.Range,out _))return true;
                }
            }
            return false;
        }

        private void Update()
        {
            if(!_player)return;
            bool playing=_player.IsAlive.Value&&MatchStateNetwork.Instance!=null&&MatchStateNetwork.Instance.Phase.Value==MatchPhase.Playing;
            bool hunter=playing&&_player.Role.Value==PlayerRole.Hunter;
            bool sliding=playing&&_player.IsOilSliding.Value;
            _panel.gameObject.SetActive(false);
            _reticle.enabled=hunter&&GameplayHudUI.IsGameplayHudVisible&&!PlayerMenuUI.IsOpen;
            if(_reticle.enabled)
            {
                bool onTarget=OnTarget();
                _reticle.color=onTarget?new Color(1f,.32f,.22f):new Color(1,.9f,.5f);
                _reticle.fontSize=onTarget?28:22;
            }
            if(!playing||!GameplayHudUI.IsGameplayHudVisible||Time.unscaledTime>=_noticeUntil)_notice.text="";
            if(sliding){_text.text=$"OIL SLIDE  {_player.OilSlideRemaining.Value:0.0}s\nSteer sideways into cover.\nStun the hunter with your bat to break free.";return;}
            if(!hunter)return;
            int kills=_player.OilEliminations.Value;
            int pressure=_player.OilGunPressure.Value;
            string fire=pressure<1?"RECHARGING":_player.OilFireCooldown.Value>0?$"{_player.OilFireCooldown.Value:0.0}s":"READY";
            string spray=!_player.SprayUnlocked?"IN THE POWER CASE":_player.OilSprayCooldown.Value>0?$"{_player.OilSprayCooldown.Value:0.0}s":pressure<3?"NEEDS 3 PRESSURE":"READY · 3 PRESSURE";
            string rush=!_player.RushUnlocked?"IN THE POWER CASE":_player.OilRushCooldown.Value>0?$"{_player.OilRushCooldown.Value:0.0}s":pressure<2?"NEEDS 2 PRESSURE":"READY · 2 PRESSURE";
            string gun=GameControls.Hint(GameControls.LT,"OIL GUN","G / MMB");
            string sprayKey=GameControls.Hint("D-pad Left","WIDE SPRAY","R");
            string rushKey=GameControls.Hint("D-pad Right","OIL RUSH","T");
            string axe=GameControls.Hint(GameControls.RT,"ATTACK","LMB / V");
            string bottle=GameControls.Hint(GameControls.RB,"BOTTLE","B");
            var trapMatch=MatchStateNetwork.Instance;
            string traps=trapMatch!=null&&trapMatch.OilTraps!=null?$"\n[Hold {bottle}] Slip trap — {trapMatch.OilTrapCharges.Value} ready · {trapMatch.OilTraps.Count}/{OilTrapRules.MaxActive} set{(trapMatch.OilTrapCharges.Value<OilTrapRules.MaxCharges?$" · next {trapMatch.OilTrapRecharge.Value:0}s":"")}":"";
            _text.text=$"BABY OIL GUN  {_player.OilGunPressure.Value}/{_player.OilGunCapacity}   ·   {kills} KILLS\n[{gun}] Fire — {fire}\n[{sprayKey}] Wide spray — {spray}\n[{rushKey}] Oil rush — {rush}\n[{axe}] Axe   [{bottle}] Throw oil bottle\nPressure recharges every {OilArsenalRules.RechargeSeconds(kills):0}s{traps}";
        }
    }
}
