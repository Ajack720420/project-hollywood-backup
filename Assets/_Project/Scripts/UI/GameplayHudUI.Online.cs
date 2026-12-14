using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public partial class GameplayHudUI
    {
        private RectTransform _lobbyControls, _hostTools, _lobbyToast, _hostSilence;
        private Text _lobbyInfo, _lobbyCode, _linkInfo, _lobbyToastText, _hostSilenceText;
        private string _lobbyCodeShown;
        private int _hostSilenceShown = -1;
        private Button _readyButton, _roleButton, _characterButton, _copyButton, _inviteButton, _advanceButton, _botButton;
        private readonly Button[] _kickButtons = new Button[4];
        private readonly Text[] _kickLabels = new Text[4];
        private readonly ulong[] _kickTargets = new ulong[4];
        private int _kickShown;
        private ulong _kickArmed = ulong.MaxValue;
        private float _kickArmedUntil, _toastUntil;
        private bool _lobbyNavigationDirty, _phoneHostWarned;
        private void BuildOnlineHud(Transform parent)
        {
            _lobbyControls = UiFactory.CreatePanel(parent, "LobbyControls", new Vector2(.68f,.02f), new Vector2(.99f,.34f),
                Vector2.zero, Vector2.zero, new Color(.022f,.031f,.041f,.90f));
            _lobbyInfo = UiFactory.CreateText(_lobbyControls,"LobbyInfo","",14,TextAnchor.UpperLeft,Color.white,
                new Vector2(.04f,.72f),new Vector2(.96f,.97f),Vector2.zero,Vector2.zero);
            // The code friends type in, big enough to read out across a room or off a phone held up to someone.
            _lobbyCode = UiFactory.CreateText(_lobbyControls,"LobbyJoinCode","",24,TextAnchor.MiddleLeft,HollywoodUiTheme.Gold,
                new Vector2(.04f,.535f),new Vector2(.96f,.72f),Vector2.zero,Vector2.zero);
            _lobbyCode.fontStyle=FontStyle.Bold;
            _lobbyCode.resizeTextForBestFit=true;_lobbyCode.resizeTextMinSize=14;_lobbyCode.resizeTextMaxSize=24;
            _readyButton = OnlineButton("ReadyButton","READY",.04f,.04f,.45f,.18f,()=>
            {
                var local=NetworkPlayerCharacter.LocalPlayer;var match=MatchStateNetwork.Instance;
                if(local==null||match==null)return;
                foreach(var player in match.Players) if(player.clientId==local.OwnerClientId)
                {local.SetLobbyReadyRpc(!player.isReady);break;}
            });
            _roleButton = OnlineButton("LobbyRoleButton","CHANGE ROLE",.51f,.04f,.96f,.18f,()=>
            {
                var local=NetworkPlayerCharacter.LocalPlayer;var match=MatchStateNetwork.Instance;
                if(local==null||match==null)return;
                foreach(var player in match.Players) if(player.clientId==local.OwnerClientId)
                {
                    var role=player.preferredRole==PlayerRole.None?PlayerRole.Hunter:player.preferredRole==PlayerRole.Hunter?PlayerRole.Survivor:PlayerRole.None;
                    local.SetLobbyRoleRpc(role);SessionController.Instance.preferredRole=role;break;
                }
            });
            // Which unlocked survivor to play as a guest; a character someone else picked first goes to the next free one.
            _characterButton = OnlineButton("LobbyCharacterButton","CHANGE CHARACTER",.04f,.21f,.96f,.35f,()=>
            {
                var local=NetworkPlayerCharacter.LocalPlayer;
                if(local==null)return;
                SurvivorSelectionUI.Open(() =>
                {
                    if (local != null && local.IsSpawned)
                        local.RequestSurvivorCharacterRpc((byte)ProjectHollywood.Progression.PlayerProgress.PlayableSurvivor);
                }, lobby: true);
            });
            _copyButton = OnlineButton("CopyJoinCodeButton","COPY CODE",.04f,.38f,.45f,.52f,CopyJoinCode);
            _inviteButton = OnlineButton("InviteButton","INVITE",.51f,.38f,.96f,.52f,InviteFriend);
            var link=UiFactory.CreatePanel(parent,"ConnectionDiagnostics",new Vector2(.67f,.37f),new Vector2(.99f,.48f),
                Vector2.zero,Vector2.zero,new Color(.022f,.031f,.041f,.86f));
            _linkInfo=UiFactory.CreateText(link,"ConnectionStatus","",12,TextAnchor.MiddleLeft,Color.white,
                new Vector2(.03f,.05f),new Vector2(.97f,.95f),Vector2.zero,Vector2.zero);

            // Host only, under the roster: one REMOVE button per guest; the first press arms it, the second kicks.
            _hostTools=UiFactory.CreatePanel(parent,"LobbyHostTools",new Vector2(.01f,.23f),new Vector2(.27f,.545f),
                Vector2.zero,Vector2.zero,new Color(.022f,.031f,.041f,.90f));
            UiFactory.CreateText(_hostTools,"HostToolsTitle","HOST · REMOVE A PLAYER",12,TextAnchor.MiddleLeft,new Color(.95f,.82f,.30f),
                new Vector2(.05f,.82f),new Vector2(.95f,.97f),Vector2.zero,Vector2.zero);
            for(int i=0;i<_kickButtons.Length;i++)
            {
                int slot=i;float y=.62f-i*.19f;
                _kickButtons[i]=UiFactory.CreateButton(_hostTools,"KickPlayerButton"+i,"",12,new Color(.45f,.18f,.18f),Color.white,
                    new Vector2(.05f,y),new Vector2(.95f,y+.16f),Vector2.zero,Vector2.zero,()=>PressKick(slot));
                HollywoodUiTheme.StyleButton(_kickButtons[i], true);
                _kickLabels[i]=_kickButtons[i].GetComponentInChildren<Text>();
                _kickButtons[i].gameObject.SetActive(false);
            }
            _hostTools.gameObject.SetActive(false);

            _lobbyToast=UiFactory.CreatePanel(parent,"LobbyToast",new Vector2(.30f,.775f),new Vector2(.70f,.83f),
                Vector2.zero,Vector2.zero,new Color(.022f,.031f,.041f,.94f));
            _lobbyToast.GetComponent<Image>().raycastTarget=false;
            _lobbyToastText=UiFactory.CreateText(_lobbyToast,"LobbyToastText","",14,TextAnchor.MiddleCenter,new Color(.95f,.93f,.88f),
                Vector2.zero,Vector2.one,new Vector2(10,2),new Vector2(-10,-2));
            _lobbyToast.gameObject.SetActive(false);

            // Guests: the host has gone quiet (UpdateHostSilence). Just above the crosshair, clear of the touch buttons.
            _hostSilence=UiFactory.CreatePanel(parent,"HostSilenceNotice",new Vector2(.25f,.58f),new Vector2(.75f,.645f),
                Vector2.zero,Vector2.zero,new Color(.022f,.031f,.041f,.92f));
            _hostSilence.GetComponent<Image>().raycastTarget=false;
            _hostSilenceText=UiFactory.CreateText(_hostSilence,"HostSilenceText","",14,TextAnchor.MiddleCenter,new Color(1f,.78f,.45f),
                Vector2.zero,Vector2.one,new Vector2(12,2),new Vector2(-12,-2));
            _hostSilence.gameObject.SetActive(false);
        }
        private Button OnlineButton(string name,string text,float x0,float y0,float x1,float y1,UnityEngine.Events.UnityAction click)
        {
            bool primary = name == "ReadyButton";
            var button = UiFactory.CreateButton(_lobbyControls,name,text,13,
                primary ? HollywoodUiTheme.Coral : HollywoodUiTheme.ButtonInk,HollywoodUiTheme.Paper,
                new Vector2(x0,y0),new Vector2(x1,y1),Vector2.zero,Vector2.zero,click);
            HollywoodUiTheme.StyleButton(button, primary);
            return button;
        }

        private void UpdateOnlineHud(MatchStateNetwork match)
        {
            bool host=NetworkManager.Singleton!=null&&NetworkManager.Singleton.IsServer;
            if(_advanceButton!=null)
            {
                bool waiting=match.Phase.Value==MatchPhase.WaitingForPlayers;
                _advanceButton.gameObject.SetActive(host&&(waiting||_developerHud));
                if(_advanceButton.gameObject.activeSelf)_advanceButton.GetComponentInChildren<Text>().text=waiting?"START MATCH":"NEXT PHASE";
            }
            if(_botButton!=null) _botButton.gameObject.SetActive(host&&match.Phase.Value==MatchPhase.WaitingForPlayers);
            // Solo has no lobby to manage: no ready-up, invites or join code, just the short countdown.
            bool lobby=(match.Phase.Value==MatchPhase.WaitingForPlayers||match.Phase.Value==MatchPhase.Countdown)&&!ProjectHollywood.Gameplay.SoloMatch.Active;
            _lobbyControls.gameObject.SetActive(lobby);
            UpdateHostTools(match,host&&lobby);
            if(_lobbyToast.gameObject.activeSelf&&(!lobby||Time.unscaledTime>=_toastUntil))_lobbyToast.gameObject.SetActive(false);
            // A phone that hosts stops the lobby for everyone when it goes to the background: say so once per lobby.
            if(!lobby)_phoneHostWarned=false;
            else if(host&&Application.isMobilePlatform&&!_phoneHostWarned){_phoneHostWarned=true;ShowLobbyToast(NetDisconnectRules.PhoneHostWarning,7f);}
            // The lobby panel and the connection line are hidden for most of a session (all of a match): their texts are
            // only built while they show, not as new strings every frame.
            if(lobby)
            {
                var local=NetworkPlayerCharacter.LocalPlayer;
                bool ready=false;PlayerRole preference=PlayerRole.None;
                foreach(var player in match.Players) if(local!=null&&player.clientId==local.OwnerClientId)
                {ready=player.isReady;preference=player.preferredRole;break;}
                _readyButton.GetComponentInChildren<Text>().text=ready?"NOT READY":"READY";
                _roleButton.interactable=!match.AiHunterMode.Value&&(match.Phase.Value==MatchPhase.WaitingForPlayers||match.Phase.Value==MatchPhase.Countdown);
                _roleButton.GetComponentInChildren<Text>().text=match.AiHunterMode.Value?"AI DIDDY · YOU PLAY GUEST":"CHANGE ROLE";
                _characterButton.interactable=match.Phase.Value!=MatchPhase.Playing;
                string role=match.AiHunterMode.Value?"Guest vs AI Diddy":preference==PlayerRole.Hunter?"Diddy":preference==PlayerRole.Survivor?"Guest":"Any";
                // The build goes with the code: a friend on PC or phone needs the same one to see and join this lobby.
                _lobbyInfo.text=$"LOBBY · {match.ReadyHumans} human {(match.ReadyHumans==1?"player":"players")} ready\nRole: {role} · Survivor: {LobbyCharacterText(local)}\n"+
                    "Friends need build "+NetBuildIdentity.DisplayLabel;
                UpdateLobbyCode();
            }
            var diagnostics=SessionController.Instance?.Diagnostics;
            bool showLink=_developerHud || SessionController.Instance != null && SessionController.Instance.IsReconnecting;
            _linkInfo.transform.parent.gameObject.SetActive(showLink);
            if(showLink)
            {
                _linkInfo.text=SessionController.Instance!=null&&SessionController.Instance.IsReconnecting?"Reconnecting to host…"
                    :diagnostics?.Status??"Waiting for connection data";
                _linkInfo.color=diagnostics!=null&&diagnostics.PoorConnection?new Color(1,.62f,.3f):new Color(.7f,.9f,.95f);
            }
            UpdateHostSilence(match,host,diagnostics);
        }

        // A guest's game stands still while the host is quiet (a phone host that switched apps, or a dropped link) until
        // the host is back or the connection times out. Say so rather than leave a frozen screen.
        private void UpdateHostSilence(MatchStateNetwork match,bool host,ConnectionDiagnostics diagnostics)
        {
            var manager=NetworkManager.Singleton;
            double silent=!host&&diagnostics!=null&&manager!=null&&manager.IsConnectedClient?diagnostics.HostSilentSeconds:0;
            int seconds=silent>=NetDisconnectRules.HostSilentNoticeSeconds?(int)silent:-1;
            if(seconds==_hostSilenceShown)return;
            _hostSilenceShown=seconds;
            _hostSilence.gameObject.SetActive(seconds>=0);
            if(seconds<0)return;
            bool phoneHost=false;
            foreach(var player in match.Players) if(player.clientId==NetworkManager.ServerClientId){phoneHost=player.platform==PlayerPlatform.Phone;break;}
            _hostSilenceText.text=NetDisconnectRules.HostSilentNotice(silent,phoneHost);
        }

        private static string LobbyCharacterText(NetworkPlayerCharacter local)
        {
            if(ProjectHollywood.Gameplay.CreatedCharacters.Active>=0)return ProjectHollywood.Gameplay.CreatedCharacters.PickName;
            int wanted=ProjectHollywood.Progression.PlayerProgress.PlayableSurvivor;
            if(local==null||local.Role.Value!=PlayerRole.Survivor)return ProjectHollywood.Gameplay.SurvivorCharacters.Name(wanted);
            int got=local.SurvivorLook.Value;
            // Your pick was taken and the free character the host gave you is one you haven't unlocked: it's yours this match.
            string loan=ProjectHollywood.Progression.PlayerProgress.IsSurvivorUnlocked(got)?"":", on loan";
            return got==wanted?ProjectHollywood.Gameplay.SurvivorCharacters.Name(got)
                :$"{ProjectHollywood.Gameplay.SurvivorCharacters.Name(got)} ({ProjectHollywood.Gameplay.SurvivorCharacters.Name(wanted)} taken{loan})";
        }

        private void UpdateHostTools(MatchStateNetwork match,bool show)
        {
            int used=0;bool changed=false;
            if(show) foreach(var player in match.Players)
            {
                if(used>=_kickButtons.Length)break;
                if(!NetKickRules.CanKick(match.Phase.Value,player.clientId,NetworkManager.ServerClientId,player.isBot,player.isConnected))continue;
                if(used>=_kickShown||_kickTargets[used]!=player.clientId)changed=true;
                _kickTargets[used]=player.clientId;
                bool armed=_kickArmed==player.clientId&&Time.unscaledTime<_kickArmedUntil;
                _kickLabels[used].text=armed?$"CONFIRM: REMOVE {player.playerName}?":$"REMOVE  {player.playerName}";
                used++;
            }
            if(used!=_kickShown)changed=true;
            if(!changed)return;
            _kickShown=used;
            for(int i=0;i<_kickButtons.Length;i++)_kickButtons[i].gameObject.SetActive(i<used);
            _hostTools.gameObject.SetActive(used>0);
            _lobbyNavigationDirty=true; // controller navigation must reach new buttons and skip removed ones
        }

        private void PressKick(int slot)
        {
            var match=MatchStateNetwork.Instance;var session=SessionController.Instance;
            if(match==null||session==null||slot>=_kickShown)return;
            ulong target=_kickTargets[slot];
            if(_kickArmed!=target||Time.unscaledTime>=_kickArmedUntil){_kickArmed=target;_kickArmedUntil=Time.unscaledTime+4f;return;}
            _kickArmed=ulong.MaxValue;
            string name="that player";
            foreach(var player in match.Players) if(player.clientId==target){name=player.playerName.ToString();break;}
            ShowLobbyToast(session.KickPlayerServer(target)?$"Removed {name} from the lobby.":$"Could not remove {name}.");
        }

        // Shown only when it changes. Every lobby code this player is in is one the main menu's invite banner never offers back.
        private void UpdateLobbyCode()
        {
            var session=SessionController.Instance;
            string code=session!=null?session.CopyableJoinCode:"";
            if(code==_lobbyCodeShown)return;
            _lobbyCodeShown=code;
            InviteClipboardBanner.MarkSeen(code);
            bool internet=session!=null&&session.ActiveService!=null&&session.ActiveService.Mode==SessionMode.MultiplayerRelay;
            _lobbyCode.text=string.IsNullOrEmpty(code)?"OPENING THE LOBBY…":internet?$"JOIN CODE  {code}":$"SAME WI-FI  {code}";
        }

        private void CopyJoinCode()
        {
            var session=SessionController.Instance;
            string code=session!=null?session.CopyableJoinCode:"";
            if(string.IsNullOrEmpty(code)){ShowLobbyToast("No join code yet. Wait for the lobby to finish opening.");return;}
            GUIUtility.systemCopyBuffer=code;
            bool internet=session.ActiveService!=null&&session.ActiveService.Mode==SessionMode.MultiplayerRelay;
            ShowLobbyToast((internet?"Join code ":"Address ")+code+" copied.");
        }

        private void InviteFriend()
        {
            var session=SessionController.Instance;if(session==null)return;
            bool internet=session.ActiveService!=null&&session.ActiveService.Mode==SessionMode.MultiplayerRelay;
            ShowLobbyToast(PlatformServices.Current.InviteFriend(new PlatformInvite(session.CopyableJoinCode,internet)).Message);
        }

        private void ShowLobbyToast(string message,float seconds=3f)
        {
            _lobbyToastText.text=message;_toastUntil=Time.unscaledTime+seconds;
            _lobbyToast.gameObject.SetActive(true);
        }

        private static string SelectedHudItem()
        {
            var current=EventSystem.current!=null?EventSystem.current.currentSelectedGameObject:null;
            return current!=null&&current.activeInHierarchy?current.name:null;
        }
    }
}
