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
        private RectTransform _frontNavigation;
        private Text _frontTitle, _frontTagline, _frontFooter;
        private RectTransform _frontRule;
        private readonly System.Collections.Generic.List<RectTransform> _frontButtons = new System.Collections.Generic.List<RectTransform>();
        private readonly Color _paper = HollywoodUiTheme.Paper;
        private readonly Color _accent = HollywoodUiTheme.Coral;
        private readonly Color _panel = new Color(.024f, .032f, .041f, .89f);

        private void BuildMenuUi()
        {
            _frontButtons.Clear();
            var canvas = UiFactory.EnsureCanvasAndEventSystem("MainMenuCanvas");
            for (int i = canvas.transform.childCount - 1; i >= 0; i--) Destroy(canvas.transform.GetChild(i).gameObject);
            var backdrop = UiFactory.CreatePanel(canvas.transform, "MansionBackdrop", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, Color.white);
            HollywoodUiTheme.ApplyMansionBackdrop(backdrop.GetComponent<Image>(), .88f);
            var sceneShade = UiFactory.CreatePanel(canvas.transform, "CinematicShade", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, new Color(.008f, .014f, .023f, .20f));
            sceneShade.GetComponent<Image>().raycastTarget = false;
            Transform content = SafeAreaFitter.ContentRoot(canvas.transform);
            var shade = UiFactory.CreatePanel(content, "LeftShade", Vector2.zero, new Vector2(.36f, 1),
                Vector2.zero, Vector2.zero, new Color(.014f, .021f, .030f, .79f));
            shade.GetComponent<Image>().raycastTarget = false;
            _frontNavigation = shade;
            _frontRule = UiFactory.CreatePanel(shade, "AccentRule", new Vector2(.12f, .83f), new Vector2(.25f, .836f), Vector2.zero, Vector2.zero, _accent);
            Text title = UiFactory.CreateText(shade, "Title", "FREAK OFF:\nTHE GAME", 38, TextAnchor.UpperLeft, _paper, new Vector2(.12f,.67f),new Vector2(.95f,.81f),Vector2.zero,Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(title, true);
            _frontTitle = title;
            title.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, .65f);
            _frontTagline = Label(shade, "ONE HUNTER. FOUR GUESTS.\nNOBODY LEAVES QUIETLY.", .12f,.57f,.94f,.66f,14,new Color(.67f,.69f,.68f));
            Nav(shade, "PLAY SOLO", .515f, () => ShowPage("solo"));
            Nav(shade, "HANGOUT", .462f, () => ShowPage("hangout"));
            Nav(shade, "QUICK PLAY", .409f, () => ShowPage("host"));
            Nav(shade, "JOIN GAME", .356f, () => ShowPage("join"));
            Nav(shade, "OPTIONS", .303f, () => PlayerMenuUI.Instance?.OpenSettings());
            Nav(shade, "STATS", .25f, () => PlayerMenuUI.Instance?.OpenStats());
            Nav(shade, "CREDITS", .197f, () => ShowPage("credits"));
            Nav(shade, "EXIT", .144f, ExitMenu);
            _frontFooter = Label(shade,"REDUMBRELLA GAMES · FREAK OFF: THE GAME",.12f,.04f,.96f,.09f,10,new Color(.45f,.48f,.49f));
            _page = UiFactory.CreatePanel(content,"MenuPage",new Vector2(.385f,.13f),new Vector2(.91f,.86f),Vector2.zero,Vector2.zero,_panel);
            _page.gameObject.SetActive(false);
            _statusLabel = Label(content,"Ready.",.40f,.03f,.97f,.095f,14,_paper);
            _reconnectMenuButton=UiFactory.CreateButton(content,"ReconnectButton","RECONNECT",13,_accent,_paper,
                new Vector2(.78f,.095f),new Vector2(.96f,.13f),Vector2.zero,Vector2.zero,
                ()=>SessionController.Instance?.RetryLastConnection());
            HollywoodUiTheme.StyleButton(_reconnectMenuButton, true);
            _cancelReconnectMenuButton=UiFactory.CreateButton(content,"CancelReconnectButton","CANCEL RECONNECT",12,_panel,_paper,
                new Vector2(.58f,.095f),new Vector2(.77f,.13f),Vector2.zero,Vector2.zero,
                ()=>SessionController.Instance?.LeaveSessionAndReturnToMenu());
            HollywoodUiTheme.StyleButton(_cancelReconnectMenuButton);
            RememberFrontLayout();
            UpdatePhoneFrontLayout();
            UiNavigation.Wire(shade, "Nav_PLAY SOLO");
        }

        private static void ExitMenu()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            AndroidPlatformServices.SendToBackground();
#else
            Application.Quit();
#endif
        }

        private Text Label(Transform parent,string text,float x0,float y0,float x1,float y1,int size=16,Color? color=null)
        {
            Text label = UiFactory.CreateText(parent,"Text_"+text.Split('\n')[0],text,size,TextAnchor.MiddleLeft,color??_paper,
                new Vector2(x0,y0),new Vector2(x1,y1),Vector2.zero,Vector2.zero);
            if (size >= 26) HollywoodUiTheme.ApplyDisplayFont(label, true);
            return label;
        }

        private void Nav(Transform parent,string text,float y,UnityEngine.Events.UnityAction action)
        {
            var button=UiFactory.CreateButton(parent,"Nav_"+text,text,21,new Color(1,1,1,.015f),_paper,new Vector2(.10f,y),new Vector2(.95f,y+.05f),Vector2.zero,Vector2.zero,()=>{ AudioManager.Instance?.Play2D(SoundCue.UiClick);action(); });
            _frontButtons.Add((RectTransform)button.transform);
            var label=button.GetComponentInChildren<Text>();label.alignment=TextAnchor.MiddleLeft;
            HollywoodUiTheme.ApplyDisplayFont(label, true);
            var colors=button.colors;colors.highlightedColor=new Color(.91f,.34f,.22f,.38f);colors.selectedColor=colors.highlightedColor;colors.pressedColor=new Color(.65f,.22f,.16f,.62f);button.colors=colors;
        }

        private Button ActionButton(string name,string text,float x0,float y0,float x1,float y1,UnityEngine.Events.UnityAction action)
        {
            bool primary = name == "StartSoloBtn" || name == "QuickMatchBtn" || name == "HostLocalBtn" || name == "JoinLocalBtn" || name == "HostHangoutBtn";
            var button = UiFactory.CreateButton(_page,name,text,16,primary ? _accent : HollywoodUiTheme.ButtonInk,_paper,
                new Vector2(x0,y0),new Vector2(x1,y1),Vector2.zero,Vector2.zero,action);
            HollywoodUiTheme.StyleButton(button, primary);
            return button;
        }

        private InputField Field(string name,string value,string placeholder,float y,float width=.86f)
        {
            var field = UiFactory.CreateInputField(_page,name,value,placeholder,new Vector2(.07f,y),new Vector2(width,y+.075f),Vector2.zero,Vector2.zero);
            field.GetComponent<Image>().color = new Color(.055f, .070f, .082f, .96f);
            return field;
        }

        private void ShowPage(string page)
        {
            if(page=="options") { PlayerMenuUI.Instance?.OpenSettings(); return; }
            for(int i=_page.childCount-1;i>=0;i--) { _page.GetChild(i).gameObject.SetActive(false);Destroy(_page.GetChild(i).gameObject); }
            _page.gameObject.SetActive(true);
            UpdatePhoneFrontLayout();
            _playerNameInput=null;_portInput=null;_ipAddressInput=null;_relayJoinCodeInput=null;
            UiFactory.CreatePanel(_page, "PageAccent", new Vector2(.07f, .79f), new Vector2(.20f, .797f),
                Vector2.zero, Vector2.zero, _accent);
            var pageTitle = Label(_page,page=="host"?"QUICK PLAY":page=="join"?"JOIN GAME":page=="solo"?"PLAY SOLO":page=="hangout"?"HANGOUT":page.ToUpperInvariant(),.07f,.83f,.85f,.95f,28);
            HollywoodUiTheme.ApplyDisplayFont(pageTitle, true);
            UiFactory.CreateButton(_page,"ClosePage","×",24,new Color(0,0,0,0),_paper,new Vector2(.88f,.87f),new Vector2(.98f,.97f),Vector2.zero,Vector2.zero,ClosePage);
            if(page=="host"||page=="join")
            {
                // Android asks for the mic here, before going online: the prompt pauses the game, which a lobby can't wait out.
                VoiceMicrophone.AskIfNeeded(NetVivoxVoiceService.VoiceEnabledSetting);
                Label(_page,"YOUR NAME",.07f,.74f,.8f,.79f,11);
                string initial=PlayerPrefs.GetString("PlayerName",PlatformServices.DefaultPlayerName(SessionController.Instance!=null?SessionController.Instance.localPlayerName:"Player"));
                _playerNameInput=Field("PlayerNameInput",initial,"Name",.66f);_playerNameInput.characterLimit=16;
                _playerNameInput.onEndEdit.AddListener(v=>{PlayerPrefs.SetString("PlayerName",v);PlayerPrefs.Save();});
                _rolePrefLabel=Label(_page,"Preferred role: "+RoleLabel(),.07f,.56f,.8f,.64f,15);
                ActionButton("CycleRoleBtn","CHANGE ROLE",.65f,.575f,.92f,.63f,CycleRolePreference);
                _portInput=UiFactory.CreateInputField(_page,"PortInput",PlayerPrefs.GetString("LastHostPort","7777"),"Port",new Vector2(.71f,.37f),new Vector2(.92f,.445f),Vector2.zero,Vector2.zero);
                _portInput.contentType=InputField.ContentType.IntegerNumber;_portInput.characterLimit=5;
                // Phone keyboards (desktop ignores these): digits for the port and address, letters and digits for a code.
                _portInput.keyboardType=TouchScreenKeyboardType.NumberPad;
                if(page=="host")
                {
                    _sceneSelectLabel=Label(_page,"Arena: "+ArenaLabel(_selectedScene),.07f,.46f,.66f,.54f,14);
                    ActionButton("ChangeMapBtn","CHANGE MAP",.68f,.47f,.92f,.53f,ToggleSelectedScene);
                    Label(_page,"One Hunter + up to four Survivors\nEveryone gets a secret Diddy's Dare",.07f,.36f,.69f,.44f,13);
                    _ipAddressInput=null;
                    ActionButton("QuickMatchBtn","FIND A MATCH (INTERNET)",.07f,.27f,.92f,.35f,OnClickQuickMatch);
                    ActionButton("HostLocalBtn","HOST LOCAL / LAN",.07f,.17f,.92f,.25f,OnClickHostLocal);
                    ActionButton("HostRelayBtn","HOST INTERNET",.07f,.07f,.92f,.15f,OnClickHostRelay);
                }
                else
                {
                    _ipAddressInput=UiFactory.CreateInputField(_page,"IpInput",PlayerPrefs.GetString("LastHostAddress","127.0.0.1"),"Host IP",new Vector2(.07f,.37f),new Vector2(.68f,.445f),Vector2.zero,Vector2.zero);
                    _ipAddressInput.keyboardType=TouchScreenKeyboardType.NumbersAndPunctuation;
                    ActionButton("JoinLocalBtn","JOIN LOCAL / LAN",.07f,.26f,.92f,.35f,OnClickJoinLocal);
                    ActionButton("BrowsePublicButton","FIND PUBLIC LOBBIES",.07f,.20f,.92f,.25f,ShowPublicBrowser);
                    // Touch screens have no Ctrl+V: PASTE takes the code out of a copied invite or lobby line.
                    bool paste=ProjectHollywood.Player.TouchControls.Enabled;
                    _relayJoinCodeInput=UiFactory.CreateInputField(_page,"RelayCodeInput",PlayerPrefs.GetString("LastJoinCode",""),"Internet join code",new Vector2(.07f,.10f),new Vector2(paste?.40f:.56f,.19f),Vector2.zero,Vector2.zero);
                    _relayJoinCodeInput.keyboardType=TouchScreenKeyboardType.ASCIICapable;
                    if(paste)ActionButton("PasteCodeBtn","PASTE",.42f,.10f,.56f,.19f,PasteJoinCode);
                    ActionButton("JoinRelayBtn","JOIN CODE",.59f,.10f,.92f,.19f,OnClickJoinRelay);
                }
                // PC and phone players only see and join each other's lobbies on the same build, so it is shown where they compare.
                Label(_page,$"Your build: {NetBuildIdentity.DisplayLabel}  ·  friends on PC or phone need the same build",.07f,.015f,.92f,.065f,11,HollywoodUiTheme.Muted);
            }
            else if(page=="solo") BuildSoloPage();
            else if(page=="hangout") BuildHangoutPage();
            else Label(_page,"FREAK OFF: THE GAME\n\nOriginal Unreal project: RedUmbrella Games\n\nCharacter meshes, environments, textures and fonts\nrecovered from the supplied project.\nUnity gameplay and presentation adapted for this port.",.07f,.12f,.92f,.78f,18);
            UiNavigation.Wire(_page, page=="host"?"HostLocalBtn":page=="join"?"JoinLocalBtn":page=="solo"?"StartSoloBtn":page=="hangout"?"HostHangoutBtn":"ClosePage");
        }

        private void PasteJoinCode()
        {
            if(_relayJoinCodeInput!=null)_relayJoinCodeInput.text=PlatformServices.JoinCodeFrom(GUIUtility.systemCopyBuffer);
        }

        private void ClosePage()
        {
            _page.gameObject.SetActive(false);
            UpdatePhoneFrontLayout();
            var canvas = GameObject.Find("MainMenuCanvas");
            if(canvas!=null) UiNavigation.Wire(canvas.transform, "Nav_PLAY SOLO");
        }

        private string RoleLabel() => _selectedRolePref==PlayerRole.Hunter?"P. Diddy / Hunter":_selectedRolePref==PlayerRole.Survivor?"Survivor":"Any";
    }
}
