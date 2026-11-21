using System;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public partial class MainMenuUI
    {
        private Button _reconnectMenuButton, _cancelReconnectMenuButton;
        private Text _cancelConnectionLabel;
        private int _onlinePageRevision;
        private bool _showingPublicBrowser;
        private int _lobbyPage;
        private const int LobbiesPerPage=5;
        // Found once (and again only if the canvas is rebuilt) rather than searched for by name every frame.
        private Transform _menuCanvas;
        private readonly System.Collections.Generic.List<Button> _pageButtons=new System.Collections.Generic.List<Button>();
        private void Update()
        {
            SyncFlowRoots();
            UpdatePhoneFrontLayout();
            PulseLiveChip();
            if(PlayerMenuUI.BlocksGameplay)return;
            if(_page!=null && _page.gameObject.activeSelf && ProjectHollywood.Player.GameControls.BackPressed)
            { ClosePage(); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            // Back on the main menu itself (no page open) sends the game to the background, as Android apps do; a controller's
            // B (which some controllers echo as Back) doesn't.
            if((_page==null||!_page.gameObject.activeSelf)&&ProjectHollywood.Player.GameControls.SystemBackPressed)
            { ProjectHollywood.Platform.AndroidPlatformServices.SendToBackground(); return; }
#endif
            if(_menuCanvas==null){var canvas=GameObject.Find("MainMenuCanvas");if(canvas!=null)_menuCanvas=canvas.transform;}
            if(_menuCanvas!=null&&_menuCanvas.gameObject.activeInHierarchy){bool onPage=_page!=null&&_page.gameObject.activeSelf;UiNavigation.RestoreFocus(onPage?_page:_menuCanvas,byLayout:onPage);}
            var session=SessionController.Instance;
            if(_reconnectMenuButton!=null)_reconnectMenuButton.gameObject.SetActive(session!=null&&session.CanRetryConnection);
            if(_cancelReconnectMenuButton!=null)_cancelReconnectMenuButton.gameObject.SetActive(session!=null&&(session.IsReconnecting||session.IsFindingMatch));
            if(_cancelConnectionLabel!=null)_cancelConnectionLabel.text=session!=null&&session.IsFindingMatch?"CANCEL SEARCH":"CANCEL RECONNECT";
            if(_page==null||!_page.gameObject.activeSelf)return;
            bool busy=session!=null&&(session.IsSessionBusy||session.IsReconnecting)
                ||(NetworkManager.Singleton!=null&&NetworkManager.Singleton.IsListening);
            _page.GetComponentsInChildren(_pageButtons);
            foreach(var button in _pageButtons)
                if(button.name!="ClosePage"&&button.name!="CancelReconnectButton") button.interactable=!busy;
        }

        private void ShowPublicBrowser()
        {
            if(_page==null)return;
            _onlinePageRevision++;
            _showingPublicBrowser=true;
            _pageModeButtonsRoot=null;
            _pageLaunchButtonsRoot=null;
            ApplyProfileToSessionController();
            for(int i=_page.childCount-1;i>=0;i--) {_page.GetChild(i).gameObject.SetActive(false);Destroy(_page.GetChild(i).gameObject);}
            _page.gameObject.SetActive(true);
            UpdatePhoneFrontLayout();
            var rightBorder = UiFactory.CreatePanel(_page, "SideShadeRightBorder", new Vector2(.990f, 0f), Vector2.one, Vector2.zero, Vector2.zero, HollywoodUiTheme.ChampagneBorder);
            rightBorder.GetComponent<Image>().raycastTarget = false;
            Label(_page, "★  OPEN MANSION PARTIES  ·  PUBLIC DIRECTORY  ★", .07f, .935f, .85f, .972f, 12, HollywoodUiTheme.Gold).fontStyle = FontStyle.Bold;
            UiFactory.CreatePanel(_page, "PageAccent", new Vector2(.07f, .848f), new Vector2(.92f, .853f), Vector2.zero, Vector2.zero, HollywoodUiTheme.ChampagneBorder).GetComponent<Image>().raycastTarget = false;
            var title = Label(_page,"PUBLIC LOBBIES",.07f,.858f,.85f,.935f,31);
            HollywoodUiTheme.ApplyHeroTitleFont(title);
            UiFactory.CreateButton(_page,"ClosePage","×",24,new Color(0,0,0,0),HollywoodUiTheme.Gold,new Vector2(.86f,.875f),new Vector2(.96f,.965f),Vector2.zero,Vector2.zero,ClosePage);
            ActionButton("FindPublicButton","REFRESH",.07f,.74f,.48f,.82f,OnFindPublic);
            ActionButton("QuickJoinButton","QUICK JOIN",.51f,.74f,.92f,.82f,OnQuickJoin);
            ActionButton("BackToJoinButton","< BACK TO JOIN",.07f,.04f,.92f,.12f,()=>ShowPage("join"));
            var entries=SessionController.Instance?.PublicSessions;
            int pages=entries==null?1:Mathf.Max(1,Mathf.CeilToInt(entries.Count/(float)LobbiesPerPage));
            _lobbyPage=Mathf.Clamp(_lobbyPage,0,pages-1);
            if(pages>1)
            {
                // More than one page of lobbies: PREV / NEXT in the row above BACK.
                ActionButton("LobbyPrevButton","< PREV",.07f,.14f,.30f,.21f,()=>{_lobbyPage=(_lobbyPage+pages-1)%pages;ShowPublicBrowser();});
                Label(_page,$"Page {_lobbyPage+1} of {pages}",.34f,.14f,.66f,.21f,14);
                ActionButton("LobbyNextButton","NEXT >",.70f,.14f,.92f,.21f,()=>{_lobbyPage=(_lobbyPage+1)%pages;ShowPublicBrowser();});
            }
            if(entries==null||entries.Count==0)
                Label(_page,$"Find open lobbies running this game version.\nPC and phone players see each other's lobbies on the same build ({NetBuildIdentity.DisplayLabel}).\n\nNo open lobbies right now. Try REFRESH, host your own game, or enter a join code on the Join page.\nLocal / LAN and join-code entry are on the Join page.",.07f,.25f,.92f,.70f,14,new Color(.75f,.78f,.79f));
            else for(int i=0;i<Mathf.Min(LobbiesPerPage,entries.Count-_lobbyPage*LobbiesPerPage);i++)
            {
                var entry=entries[_lobbyPage*LobbiesPerPage+i];float y=.62f-i*.095f;
                ActionButton("PublicLobby_"+i,$"{entry.Name} · {entry.Players}/{entry.Capacity}\n{entry.Map} · {(entry.AiHunter?"AI Diddy / Co-op":"Player Diddy")}",.07f,y,.92f,y+.085f,()=>JoinListing(entry));
            }
            UiNavigation.Wire(_page,"FindPublicButton",byLayout:true);
        }
        private async void OnFindPublic()
        {
            ApplyProfileToSessionController();
            var session=SessionController.Instance;if(session==null)return;
            int revision=_onlinePageRevision;
            await session.FindPublicSessionsAsync();
            if(this!=null&&revision==_onlinePageRevision)ShowPublicBrowser();
        }
        // Quick Join and Find a Match share one rule: the fullest compatible lobby, else host one.
        private void OnQuickJoin()=>OnClickQuickMatch();
        private async void OnClickQuickMatch()
        {
            if(ProjectHollywood.Audio.AudioManager.Instance!=null)ProjectHollywood.Audio.AudioManager.Instance.Play2D(ProjectHollywood.Audio.SoundCue.UiClick);
            ApplyProfileToSessionController();
            var session=SessionController.Instance;if(session==null)return;
            int revision=_onlinePageRevision;
            var result=await session.QuickPlayAsync(_selectedScene, _selectedAiHunter);
            if(this!=null&&!result.success&&_showingPublicBrowser&&revision==_onlinePageRevision)ShowPublicBrowser();
        }
        private async void JoinListing(PublicSessionListing listing)
        {
            ApplyProfileToSessionController();
            if(SessionController.Instance!=null)await SessionController.Instance.JoinPublicSessionAsync(listing);
        }
    }
}
