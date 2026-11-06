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
        // Found once (and again only if the canvas is rebuilt) rather than searched for by name every frame.
        private Transform _menuCanvas;
        private readonly System.Collections.Generic.List<Button> _pageButtons=new System.Collections.Generic.List<Button>();
        private void Update()
        {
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
            if(_menuCanvas!=null&&_menuCanvas.gameObject.activeInHierarchy)UiNavigation.RestoreFocus(_page!=null&&_page.gameObject.activeSelf?_page:_menuCanvas);
            var session=SessionController.Instance;
            if(_reconnectMenuButton!=null)_reconnectMenuButton.gameObject.SetActive(session!=null&&session.CanRetryConnection);
            if(_cancelReconnectMenuButton!=null)_cancelReconnectMenuButton.gameObject.SetActive(session!=null&&session.IsReconnecting);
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
            ApplyProfileToSessionController();
            for(int i=_page.childCount-1;i>=0;i--) {_page.GetChild(i).gameObject.SetActive(false);Destroy(_page.GetChild(i).gameObject);}
            _page.gameObject.SetActive(true);
            Label(_page,"PUBLIC LOBBIES",.07f,.84f,.87f,.96f,27);
            ActionButton("FindPublicButton","REFRESH",.07f,.70f,.47f,.80f,OnFindPublic);
            ActionButton("QuickJoinButton","QUICK JOIN",.53f,.70f,.92f,.80f,OnQuickJoin);
            ActionButton("BackToJoinButton","BACK",.07f,.04f,.92f,.13f,()=>ShowPage("join"));
            var entries=SessionController.Instance?.PublicSessions;
            if(entries==null||entries.Count==0)
                Label(_page,$"Find open lobbies running this game version.\nPC and phone players see each other's lobbies on the same build ({NetBuildIdentity.DisplayLabel}).\n\nInternet services must be configured by the host.\nLocal / LAN and join-code entry are on the Join page.",.07f,.27f,.92f,.65f,16);
            else for(int i=0;i<Mathf.Min(5,entries.Count);i++)
            {
                var entry=entries[i];float y=.57f-i*.09f;
                ActionButton("PublicLobby_"+i,$"{entry.Name} · {entry.Players}/{entry.Capacity}\n{entry.Map} · {(entry.AiHunter?"AI Diddy / Co-op":"Player Diddy")}",.07f,y,.92f,y+.08f,()=>JoinListing(entry));
            }
            UiNavigation.Wire(_page,"FindPublicButton");
        }
        private async void OnFindPublic()
        {
            ApplyProfileToSessionController();
            var session=SessionController.Instance;if(session==null)return;
            await session.FindPublicSessionsAsync();if(this!=null)ShowPublicBrowser();
        }
        // Quick Join and Find a Match share one rule: the fullest compatible lobby, else host one.
        private void OnQuickJoin()=>OnClickQuickMatch();
        private async void OnClickQuickMatch()
        {
            if(ProjectHollywood.Audio.AudioManager.Instance!=null)ProjectHollywood.Audio.AudioManager.Instance.Play2D(ProjectHollywood.Audio.SoundCue.UiClick);
            ApplyProfileToSessionController();
            var session=SessionController.Instance;if(session==null)return;
            await session.QuickPlayAsync(_selectedScene, _selectedAiHunter);
        }
        private async void JoinListing(PublicSessionListing listing)
        {
            ApplyProfileToSessionController();
            if(SessionController.Instance!=null)await SessionController.Instance.JoinPublicSessionAsync(listing);
        }
    }
}
