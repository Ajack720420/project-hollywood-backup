using UnityEngine;
using UnityEngine.UI;
using ProjectHollywood.Audio;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;

namespace ProjectHollywood.UI
{
    public partial class MainMenuUI
    {
        private RectTransform _page;
        private Font _displayFont;
        private readonly Color _paper = new Color(.92f, .90f, .84f);
        private readonly Color _accent = new Color(.91f, .34f, .22f);
        private readonly Color _panel = new Color(.055f, .065f, .075f, .95f);

        private void BuildMenuUi()
        {
            var canvas = UiFactory.EnsureCanvasAndEventSystem("MainMenuCanvas");
            for (int i = canvas.transform.childCount - 1; i >= 0; i--) Destroy(canvas.transform.GetChild(i).gameObject);
            _displayFont = Resources.Load<Font>("OriginalMenuFont");
            var shade = UiFactory.CreatePanel(canvas.transform, "LeftShade", Vector2.zero, new Vector2(.36f, 1), Vector2.zero, Vector2.zero, new Color(.02f, .026f, .035f, .91f));
            shade.GetComponent<Image>().raycastTarget = false;
            UiFactory.CreatePanel(shade, "AccentRule", new Vector2(.12f, .83f), new Vector2(.27f, .837f), Vector2.zero, Vector2.zero, _accent);
            Text title = UiFactory.CreateText(shade, "Title", "PROJECT\nHOLLYWOOD", 38, TextAnchor.UpperLeft, _paper, new Vector2(.12f,.67f),new Vector2(.95f,.81f),Vector2.zero,Vector2.zero);
            if (_displayFont != null) title.font = _displayFont;
            Label(shade, "ONE HUNTER. FOUR GUESTS.\nNOBODY LEAVES QUIETLY.", .12f,.57f,.94f,.66f,14,new Color(.67f,.69f,.68f));
            Nav(shade, "QUICK PLAY", .49f, () => ShowPage("host"));
            Nav(shade, "JOIN GAME", .42f, () => ShowPage("join"));
            Nav(shade, "OPTIONS", .35f, () => PlayerMenuUI.Instance?.OpenSettings());
            Nav(shade, "STATS", .28f, () => PlayerMenuUI.Instance?.OpenStats());
            Nav(shade, "CREDITS", .21f, () => ShowPage("credits"));
            Nav(shade, "EXIT", .14f, Application.Quit);
            Label(shade,"REDUMBRELLA GAMES · ORIGINAL PROJECT",.12f,.04f,.96f,.09f,10,new Color(.45f,.48f,.49f));
            _page = UiFactory.CreatePanel(canvas.transform,"MenuPage",new Vector2(.385f,.13f),new Vector2(.91f,.86f),Vector2.zero,Vector2.zero,_panel);
            _page.gameObject.SetActive(false);
            _statusLabel = Label(canvas.transform,"Ready.",.40f,.03f,.97f,.095f,14,_paper);
            _reconnectMenuButton=UiFactory.CreateButton(canvas.transform,"ReconnectButton","RECONNECT",13,_accent,_paper,
                new Vector2(.78f,.095f),new Vector2(.96f,.13f),Vector2.zero,Vector2.zero,
                ()=>SessionController.Instance?.RetryLastConnection());
            _cancelReconnectMenuButton=UiFactory.CreateButton(canvas.transform,"CancelReconnectButton","CANCEL RECONNECT",12,_panel,_paper,
                new Vector2(.58f,.095f),new Vector2(.77f,.13f),Vector2.zero,Vector2.zero,
                ()=>SessionController.Instance?.LeaveSessionAndReturnToMenu());
            UiNavigation.Wire(shade, "Nav_QUICK PLAY");
        }

        private Text Label(Transform parent,string text,float x0,float y0,float x1,float y1,int size=16,Color? color=null)
            => UiFactory.CreateText(parent,"Text_"+text.Split('\n')[0],text,size,TextAnchor.MiddleLeft,color??_paper,new Vector2(x0,y0),new Vector2(x1,y1),Vector2.zero,Vector2.zero);

        private void Nav(Transform parent,string text,float y,UnityEngine.Events.UnityAction action)
        {
            var button=UiFactory.CreateButton(parent,"Nav_"+text,text,21,new Color(1,1,1,.015f),_paper,new Vector2(.10f,y),new Vector2(.95f,y+.065f),Vector2.zero,Vector2.zero,()=>{ AudioManager.Instance?.Play2D(SoundCue.UiClick);action(); });
            var label=button.GetComponentInChildren<Text>();label.alignment=TextAnchor.MiddleLeft;
            if(_displayFont!=null)label.font=_displayFont;
            var colors=button.colors;colors.highlightedColor=new Color(.9f,.35f,.22f,.55f);colors.selectedColor=colors.highlightedColor;button.colors=colors;
        }

        private Button ActionButton(string name,string text,float x0,float y0,float x1,float y1,UnityEngine.Events.UnityAction action)
            => UiFactory.CreateButton(_page,name,text,16,_accent,_paper,new Vector2(x0,y0),new Vector2(x1,y1),Vector2.zero,Vector2.zero,action);

        private InputField Field(string name,string value,string placeholder,float y,float width=.86f)
            => UiFactory.CreateInputField(_page,name,value,placeholder,new Vector2(.07f,y),new Vector2(width,y+.075f),Vector2.zero,Vector2.zero);

        private void ShowPage(string page)
        {
            if(page=="options") { PlayerMenuUI.Instance?.OpenSettings(); return; }
            for(int i=_page.childCount-1;i>=0;i--) { _page.GetChild(i).gameObject.SetActive(false);Destroy(_page.GetChild(i).gameObject); }
            _page.gameObject.SetActive(true);
            _playerNameInput=null;_portInput=null;_ipAddressInput=null;_relayJoinCodeInput=null;
            Label(_page,page=="host"?"QUICK PLAY":page=="join"?"JOIN GAME":page.ToUpperInvariant(),.07f,.83f,.85f,.95f,28);
            UiFactory.CreateButton(_page,"ClosePage","×",24,new Color(0,0,0,0),_paper,new Vector2(.88f,.87f),new Vector2(.98f,.97f),Vector2.zero,Vector2.zero,ClosePage);
            if(page=="host"||page=="join")
            {
                Label(_page,"YOUR NAME",.07f,.74f,.8f,.79f,11);
                string initial=PlayerPrefs.GetString("PlayerName",PlatformServices.DefaultPlayerName(SessionController.Instance!=null?SessionController.Instance.localPlayerName:"Player"));
                _playerNameInput=Field("PlayerNameInput",initial,"Name",.66f);_playerNameInput.characterLimit=16;
                _playerNameInput.onEndEdit.AddListener(v=>{PlayerPrefs.SetString("PlayerName",v);PlayerPrefs.Save();});
                _rolePrefLabel=Label(_page,"Preferred role: "+RoleLabel(),.07f,.56f,.8f,.64f,15);
                ActionButton("CycleRoleBtn","CHANGE ROLE",.65f,.575f,.92f,.63f,CycleRolePreference);
                _portInput=UiFactory.CreateInputField(_page,"PortInput",PlayerPrefs.GetString("LastHostPort","7777"),"Port",new Vector2(.71f,.37f),new Vector2(.92f,.445f),Vector2.zero,Vector2.zero);
                _portInput.contentType=InputField.ContentType.IntegerNumber;_portInput.characterLimit=5;
                if(page=="host")
                {
                    _sceneSelectLabel=Label(_page,"Arena: "+(_selectedScene=="DetroitNeighborhood"?"Detroit Neighborhood":_selectedScene),.07f,.46f,.66f,.54f,14);
                    ActionButton("ChangeMapBtn","CHANGE MAP",.68f,.47f,.92f,.53f,ToggleSelectedScene);
                    Label(_page,"One Hunter + up to four Survivors",.07f,.36f,.69f,.44f,15);
                    _ipAddressInput=null;
                    ActionButton("QuickMatchBtn","FIND A MATCH (INTERNET)",.07f,.27f,.92f,.35f,OnClickQuickMatch);
                    ActionButton("HostLocalBtn","HOST LOCAL / LAN",.07f,.17f,.92f,.25f,OnClickHostLocal);
                    ActionButton("HostRelayBtn","HOST INTERNET",.07f,.07f,.92f,.15f,OnClickHostRelay);
                }
                else
                {
                    _ipAddressInput=UiFactory.CreateInputField(_page,"IpInput",PlayerPrefs.GetString("LastHostAddress","127.0.0.1"),"Host IP",new Vector2(.07f,.37f),new Vector2(.68f,.445f),Vector2.zero,Vector2.zero);
                    ActionButton("JoinLocalBtn","JOIN LOCAL / LAN",.07f,.26f,.92f,.35f,OnClickJoinLocal);
                    ActionButton("BrowsePublicButton","FIND PUBLIC LOBBIES",.07f,.20f,.92f,.25f,ShowPublicBrowser);
                    _relayJoinCodeInput=UiFactory.CreateInputField(_page,"RelayCodeInput",PlayerPrefs.GetString("LastJoinCode",""),"Internet join code",new Vector2(.07f,.10f),new Vector2(.56f,.19f),Vector2.zero,Vector2.zero);
                    ActionButton("JoinRelayBtn","JOIN CODE",.59f,.10f,.92f,.19f,OnClickJoinRelay);
                }
            }
            else Label(_page,"PROJECT HOLLYWOOD\n\nOriginal Unreal project: RedUmbrella Games\n\nCharacter meshes, environments, textures and fonts\nrecovered from the supplied project.\nUnity gameplay and presentation adapted for this port.",.07f,.12f,.92f,.78f,18);
            UiNavigation.Wire(_page, page=="host"?"HostLocalBtn":page=="join"?"JoinLocalBtn":"ClosePage");
        }

        private void ClosePage()
        {
            _page.gameObject.SetActive(false);
            var canvas = GameObject.Find("MainMenuCanvas");
            if(canvas!=null) UiNavigation.Wire(canvas.transform, "Nav_QUICK PLAY");
        }

        private string RoleLabel() => _selectedRolePref==PlayerRole.Hunter?"P. Diddy / Hunter":_selectedRolePref==PlayerRole.Survivor?"Survivor":"Any";
    }
}
