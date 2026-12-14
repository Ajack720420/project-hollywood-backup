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
        private RectTransform _pageModeButtonsRoot, _pageLaunchButtonsRoot;
        private Button _opponentModeBtn;
        private string _activePageName;
        private RectTransform _frontNavigation;
        private Text _frontTitle, _frontTagline, _frontFooter;
        private GameObject _createButton;
        private RectTransform _frontRule, _frontFade, _liveChip;
        private Text _liveLabel;
        private int _liveLine = -1;
        private readonly System.Collections.Generic.List<RectTransform> _frontButtons = new System.Collections.Generic.List<RectTransform>();
        private readonly Color _paper = HollywoodUiTheme.Paper;
        private readonly Color _accent = HollywoodUiTheme.Coral;
        private readonly Color _panel = new Color(.024f, .032f, .041f, .89f);

        private void BuildMenuUi()
        {
            _frontButtons.Clear();
            var canvas = UiFactory.EnsureCanvasAndEventSystem("MainMenuCanvas");
            for (int i = canvas.transform.childCount - 1; i >= 0; i--) Destroy(canvas.transform.GetChild(i).gameObject);
            // No backdrop image or full-screen tint: the 3D club stage (MainMenuStage) is the background. PC keeps the old dark
            // side panel behind the options list (Diddy dances in the clear to its right); a phone gets a soft fade instead.
            _frontFade = UiFactory.CreatePanel(canvas.transform, "LeftFade", Vector2.zero, new Vector2(.56f, 1),
                Vector2.zero, Vector2.zero, Color.white);
            var fade = _frontFade.GetComponent<Image>(); fade.sprite = FadeSprite(); fade.type = Image.Type.Simple; fade.raycastTarget = false;
            Transform content = SafeAreaFitter.ContentRoot(canvas.transform);
            var shade = UiFactory.CreatePanel(content, "LeftShade", Vector2.zero, new Vector2(.36f, 1),
                Vector2.zero, Vector2.zero, PcSideShade);
            shade.GetComponent<Image>().raycastTarget = false;
            _liveChip = LiveChip(content);
            _frontNavigation = shade;
            _frontRule = UiFactory.CreatePanel(shade, "AccentRule", new Vector2(.12f, .83f), new Vector2(.34f, .836f), Vector2.zero, Vector2.zero, HollywoodUiTheme.Gold);
            Text title = UiFactory.CreateText(shade, "Title", "FREAK OFF:\nTHE GAME", 38, TextAnchor.UpperLeft, _paper, new Vector2(.12f,.66f),new Vector2(.95f,.815f),Vector2.zero,Vector2.zero);
            HollywoodUiTheme.ApplyHeroTitleFont(title);
            _frontTitle = title;
            _frontTagline = Label(shade, "ONE HUNTER. FOUR GUESTS.\nNOBODY LEAVES QUIETLY.", .12f,.57f,.94f,.655f,14,HollywoodUiTheme.Gold);
            Nav(shade, "PLAY SOLO", .515f, () => { ShowPage("solo"); SurvivorSelectionUI.OpenFlow(MenuFlowMode.Solo, this); SyncFlowRoots(); });
            Nav(shade, "HANGOUT", .462f, () => { ShowPage("hangout"); SurvivorSelectionUI.OpenFlow(MenuFlowMode.Hangout, this); SyncFlowRoots(); });
            Nav(shade, "QUICK PLAY", .409f, () => { ShowPage("host"); SurvivorSelectionUI.OpenFlow(MenuFlowMode.QuickPlay, this); SyncFlowRoots(); });
            Nav(shade, "JOIN GAME", .356f, () => ShowPage("join"));
            // The character creator (PC). It goes last in _frontButtons, so a phone's grid (which hides it) keeps its places.
            RectTransform create = null; float below = 0f;
            if (Application.CanStreamedLevelBeLoaded(CharacterCreatorLauncher.SceneName))
            {
                Nav(shade, "CREATE CHARACTER", .303f, () => CharacterCreatorLauncher.Open(ProjectHollywood.Gameplay.CreatedCharacters.Active));
                create = _frontButtons[_frontButtons.Count - 1]; _frontButtons.Remove(create); below = .053f;
            }
            _createButton = create != null ? create.gameObject : null;
            Nav(shade, "OPTIONS", .303f - below, () => PlayerMenuUI.Instance?.OpenSettings());
            Nav(shade, "STATS", .25f - below, () => PlayerMenuUI.Instance?.OpenStats());
            Nav(shade, "CREDITS", .197f - below, () => ShowPage("credits"));
            // iOS apps don't close themselves (MobilePlatformRules.HasExitButton); the other buttons keep their places.
            if (MobilePlatformRules.HasExitButton(MobilePlatformRules.Current)) Nav(shade, "EXIT", .144f - below, ExitMenu);
            if (create != null) _frontButtons.Add(create);
            _frontFooter = Label(shade,$"Build {NetBuildIdentity.DisplayLabel}  ·  found a bug? Pause > REPORT BUG (F8)",.12f,.04f,.96f,.09f,12,HollywoodUiTheme.Muted);
            _page = UiFactory.CreatePanel(content,"MenuPage",new Vector2(0f,0f),new Vector2(.36f,1f),Vector2.zero,Vector2.zero,new Color(.032f, .014f, .048f, .96f));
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
            _cancelConnectionLabel = _cancelReconnectMenuButton.GetComponentInChildren<Text>();
            RememberFrontLayout();
            UpdatePhoneFrontLayout();
            UiNavigation.Wire(shade, "Nav_PLAY SOLO");
        }

        /// <summary>The dark panel behind the options list on PC and tablet (a phone clears it so Diddy stays in view).</summary>
        public static readonly Color PcSideShade = new Color(.035f, .015f, .054f, .84f);
        private static Sprite _fadeSprite;

        // Ink on the left easing to nothing by the right edge (alpha .86 -> 0, smooth), as a 64x1 strip.
        private static Sprite FadeSprite()
        {
            if (_fadeSprite) return _fadeSprite;
            var texture = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Menu left fade" };
            for (int x = 0; x < 64; x++)
            {
                float t = x / 63f;
                float a = .86f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, 1f, t)));
                texture.SetPixel(x, 0, new Color(.012f, .008f, .02f, a));
            }
            texture.Apply(false, true);
            return _fadeSprite = Sprite.Create(texture, new Rect(0, 0, 64, 1), new Vector2(.5f, .5f));
        }

        // "● LIVE  DIDDY'S AFTER-HOURS" tag in the top-right corner, like a stream overlay of the party.
        private RectTransform LiveChip(Transform parent)
        {
            var chip = UiFactory.CreatePanel(parent, "LiveChip", new Vector2(.70f, .91f), new Vector2(.965f, .965f), Vector2.zero, Vector2.zero, new Color(.02f, .012f, .03f, .72f));
            chip.GetComponent<Image>().raycastTarget = false;
            var dot = UiFactory.CreatePanel(chip, "LiveDot", new Vector2(.04f, .3f), new Vector2(.075f, .7f), Vector2.zero, Vector2.zero, new Color(1f, .16f, .3f));
            dot.GetComponent<Image>().raycastTarget = false;
            var label = UiFactory.CreateText(chip, "LiveLabel", "LIVE  ·  DIDDY'S AFTER-HOURS", 14, TextAnchor.MiddleLeft, _paper,
                new Vector2(.11f, 0), new Vector2(.98f, 1), Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(label, true);
            label.raycastTarget = false;
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 9; label.resizeTextMaxSize = 14;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            _liveLabel = label;
            return chip;
        }

        private void PulseLiveChip()
        {
            // The LIVE dot blinks on the music's beat (or once a second without it).
            if (_liveChip == null) return;
            var dot = _liveChip.Find("LiveDot");
            if (dot == null) return;
            float phase;
            var music = PartyMusicDirector.Instance;
            if (music == null || !music.TryBeat(out _, out phase)) phase = Mathf.Repeat(Time.unscaledTime, 1f);
            dot.GetComponent<Image>().color = new Color(1f, .16f, .3f, phase < .5f ? 1f : .35f);
            RunChyron();
        }

        // The news chyron: deadpan one-liners in the LIVE chip, one every few seconds, fading in and out.
        private static readonly string[] Chyron =
        {
            "LIVE  ·  DIDDY'S AFTER-HOURS",
            "BREAKING: PARTY STILL GOING. NOBODY KNOWS WHY.",
            "SECURITY GUY DEREK HAS SEEN NOTHING. AGAIN.",
            "COAT CHECK: 4 PHONES, 0 DIGNITY",
            "WEATHER: 100% CHANCE OF OIL",
            "THE FEDS HAVE BEEN ASKED TO PLEASE NOT",
            "FOUNTAIN IS NOT FOR DRINKING (SECOND WARNING)",
            "MANAGEMENT NOT LIABLE FOR SLIPS, FALLS OR VIBES",
            "EXITS: THEORETICALLY",
            null,   // how long you have been staring at this menu
        };
        private const float ChyronSeconds = 5.2f;

        private void RunChyron()
        {
            if (_liveLabel == null) return;
            float t = Time.unscaledTime;
            int line = Mathf.FloorToInt(t / ChyronSeconds) % Chyron.Length;
            float local = t % ChyronSeconds;
            if (Chyron[line] == null)
            {
                int seconds = Mathf.FloorToInt(Time.timeSinceLevelLoad);
                _liveLabel.text = $"YOU'VE BEEN ON THIS MENU {seconds / 60}:{seconds % 60:00}. WE'RE FLATTERED.";
            }
            else if (line != _liveLine) _liveLabel.text = Chyron[line];
            _liveLine = line;
            float alpha = Mathf.Clamp01(local / .35f) * Mathf.Clamp01((ChyronSeconds - local) / .45f);
            _liveLabel.color = new Color(_paper.r, _paper.g, _paper.b, alpha);
        }

        private static void ExitMenu()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            AndroidPlatformServices.SendToBackground();
#elif UNITY_IOS && !UNITY_EDITOR
            // Never reached: iOS has no EXIT button (an app quitting itself looks like a crash there, Apple QA1561).
#else
            Application.Quit();
#endif
        }

        private Text Label(Transform parent,string text,float x0,float y0,float x1,float y1,int size=16,Color? color=null)
        {
            Text label = UiFactory.CreateText(parent,"Text_"+text.Split('\n')[0],text,size,TextAnchor.MiddleLeft,color??_paper,
                new Vector2(x0,y0),new Vector2(x1,y1),Vector2.zero,Vector2.zero);
            if (size >= 26) HollywoodUiTheme.ApplyHeroTitleFont(label);
            else if (size <= 14) HollywoodUiTheme.ApplyBodyFont(label);
            else HollywoodUiTheme.ApplyDisplayFont(label);
            return label;
        }

        private void Nav(Transform parent,string text,float y,UnityEngine.Events.UnityAction action)
        {
            var button=UiFactory.CreateButton(parent,"Nav_"+text,text,22,new Color(1,1,1,.015f),_paper,new Vector2(.10f,y),new Vector2(.95f,y+.05f),Vector2.zero,Vector2.zero,()=>{ AudioManager.Instance?.Play2D(SoundCue.UiClick);action(); });
            _frontButtons.Add((RectTransform)button.transform);
            var label=button.GetComponentInChildren<Text>();label.alignment=TextAnchor.MiddleLeft;
            label.rectTransform.offsetMin = new Vector2(22f, 2f);
            HollywoodUiTheme.ApplyDisplayFont(label, true);
            var colors=button.colors;colors.highlightedColor=new Color(.85f,.14f,.39f,.85f);colors.selectedColor=HollywoodUiTheme.Gold;colors.pressedColor=new Color(.64f,.09f,.28f,1f);colors.fadeDuration=.06f;button.colors=colors;
            button.transition = Selectable.Transition.ColorTint;
        }

        private Button ActionButton(string name,string text,float x0,float y0,float x1,float y1,UnityEngine.Events.UnityAction action)
            => ActionButtonIn(_page, name, text, x0, y0, x1, y1, action);

        private Button ActionButtonIn(Transform parent,string name,string text,float x0,float y0,float x1,float y1,UnityEngine.Events.UnityAction action)
        {
            bool primary = name == "StartSoloBtn" || name == "QuickMatchBtn" || name == "HostLocalBtn" || name == "JoinLocalBtn" || name == "JoinRelayBtn" || name == "HostHangoutBtn";
            var button = UiFactory.CreateButton(parent != null ? parent : _page,name,text,15,primary ? _accent : HollywoodUiTheme.ButtonInk,_paper,
                new Vector2(x0,y0),new Vector2(x1,y1),Vector2.zero,Vector2.zero,action);
            HollywoodUiTheme.StyleButton(button, primary);
            var label = button.GetComponentInChildren<Text>();
            if (label != null) { label.resizeTextForBestFit = true; label.resizeTextMinSize = 9; label.resizeTextMaxSize = 15; }
            return button;
        }

        private InputField Field(string name,string value,string placeholder,float y,float width=.86f)
            => FieldIn(_page, name, value, placeholder, y, width);

        private InputField FieldIn(Transform parent,string name,string value,string placeholder,float y,float width=.86f)
        {
            var field = UiFactory.CreateInputField(parent != null ? parent : _page,name,value,placeholder,new Vector2(.07f,y),new Vector2(width,y+.07f),Vector2.zero,Vector2.zero);
            field.GetComponent<Image>().color = new Color(.055f, .070f, .082f, .96f);
            return field;
        }

        public void SyncFlowRoots()
        {
            if (_pageModeButtonsRoot != null)
            {
                bool showMode = !SurvivorSelectionUI.IsOpen && !MapSelectionUI.IsOpen;
                if (_pageModeButtonsRoot.gameObject.activeSelf != showMode)
                    _pageModeButtonsRoot.gameObject.SetActive(showMode);
            }
            if (_pageLaunchButtonsRoot != null)
            {
                bool showLaunch = !MapSelectionUI.IsOpen;
                if (_pageLaunchButtonsRoot.gameObject.activeSelf != showLaunch)
                    _pageLaunchButtonsRoot.gameObject.SetActive(showLaunch);
            }
        }

        private void ShowPage(string page)
        {
            _onlinePageRevision++;
            _showingPublicBrowser=false;
            // Free edition: a menu ad still loading gives way to what the player chose (PostMatchAds.MenuIntent).
            ProjectHollywood.Ads.PostMatchAds.MenuIntent();
            if(page=="options") { PlayerMenuUI.Instance?.OpenSettings(); return; }
            if(page=="join" || page=="credits")
            {
                SurvivorSelectionUI.Instance?.DismissForSubPicker(null);
                MapSelectionUI.Instance?.Cancel();
            }
            _activePageName = page;
            for(int i=_page.childCount-1;i>=0;i--) { _page.GetChild(i).gameObject.SetActive(false);Destroy(_page.GetChild(i).gameObject); }
            _page.gameObject.SetActive(true);
            UpdatePhoneFrontLayout();
            _playerNameInput=null;_portInput=null;_ipAddressInput=null;_relayJoinCodeInput=null;_opponentModeBtn=null;

            var rightBorder = UiFactory.CreatePanel(_page, "SideShadeRightBorder", new Vector2(.990f, 0f), Vector2.one, Vector2.zero, Vector2.zero, HollywoodUiTheme.ChampagneBorder);
            rightBorder.GetComponent<Image>().raycastTarget = false;
            _pageModeButtonsRoot = UiFactory.CreatePanel(_page, "PageModeButtonsRoot", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Color.clear);
            _pageModeButtonsRoot.GetComponent<Image>().raycastTarget = false;
            _pageLaunchButtonsRoot = UiFactory.CreatePanel(_page, "PageLaunchButtonsRoot", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Color.clear);
            _pageLaunchButtonsRoot.GetComponent<Image>().raycastTarget = false;

            var badge = Label(_page, page=="join" ? "★  VIP VELVET ROPE  ·  PARTY ENTRY  ★" : page=="credits" ? "★  STUDIO CREDITS  ·  THE TEAM  ★" : "★  AFTER-HOURS VIP SETUP  ★", .07f, .935f, .85f, .972f, 12, HollywoodUiTheme.Gold);
            badge.fontStyle = FontStyle.Bold;
            UiFactory.CreatePanel(_page, "PageAccent", new Vector2(.07f, .848f), new Vector2(.92f, .853f),
                Vector2.zero, Vector2.zero, HollywoodUiTheme.ChampagneBorder).GetComponent<Image>().raycastTarget = false;
            var pageTitle = Label(_page,page=="host"?"QUICK PLAY":page=="join"?"JOIN GAME":page=="solo"?"PLAY SOLO":page=="hangout"?"HANGOUT":page.ToUpperInvariant(),.07f,.858f,.85f,.935f,32);
            HollywoodUiTheme.ApplyHeroTitleFont(pageTitle);
            UiFactory.CreateButton(_page,"ClosePage","×",24,new Color(0,0,0,0),HollywoodUiTheme.Gold,new Vector2(.86f,.875f),new Vector2(.96f,.965f),Vector2.zero,Vector2.zero,ClosePage);
            if(page=="host")
            {
                VoiceMicrophone.AskIfNeeded(NetVivoxVoiceService.VoiceEnabledSetting);
                Label(_page,"YOUR NAME",.07f,.74f,.8f,.79f,11);
                string initial=PlayerPrefs.GetString("PlayerName",PlatformServices.DefaultPlayerName(SessionController.Instance!=null?SessionController.Instance.localPlayerName:"Player"));
                _playerNameInput=FieldIn(_pageModeButtonsRoot,"PlayerNameInput",initial,"Name",.66f);_playerNameInput.characterLimit=16;
                _playerNameInput.onEndEdit.AddListener(v=>{PlayerPrefs.SetString("PlayerName",v);PlayerPrefs.Save();});
                _rolePrefLabel=Label(_page,"Preferred role: "+RoleLabel(),.07f,.56f,.63f,.64f,14);
                ActionButtonIn(_pageModeButtonsRoot,"CycleRoleBtn","CHANGE ROLE",.65f,.575f,.92f,.63f,CycleRolePreference);
                _sceneSelectLabel=Label(_page,"Arena: "+ArenaLabel(_selectedScene),.07f,.46f,.66f,.54f,14);
                ActionButton("ChangeMapBtn","CHANGE MAP",.68f,.47f,.92f,.53f,OpenHostMapPicker);
                _opponentModeBtn = ActionButtonIn(_pageModeButtonsRoot,"OpponentModeBtn",OpponentLabel(),.07f,.36f,.92f,.44f,ToggleQuickPlayOpponent);
                _ipAddressInput=null;
                ActionButtonIn(_pageLaunchButtonsRoot,"QuickMatchBtn","FIND A MATCH (INTERNET)",.07f,.27f,.92f,.35f,OnClickQuickMatch);
                ActionButtonIn(_pageLaunchButtonsRoot,"HostLocalBtn","HOST LOCAL / LAN",.07f,.17f,.92f,.25f,OnClickHostLocal);
                ActionButtonIn(_pageLaunchButtonsRoot,"HostRelayBtn","HOST INTERNET",.07f,.07f,.92f,.15f,OnClickHostRelay);
                Label(_page,$"Your build: {NetBuildIdentity.DisplayLabel}",.07f,.015f,.92f,.06f,11,HollywoodUiTheme.Muted);
            }
            else if(page=="join")
            {
                VoiceMicrophone.AskIfNeeded(NetVivoxVoiceService.VoiceEnabledSetting);
                // Card 1: Guest Identity & Preferred Role (4-sided Champagne Gold frame, no 4px stripe)
                var idCard = UiFactory.CreatePanel(_page, "JoinIdentityCard", new Vector2(.055f, .625f), new Vector2(.945f, .835f), Vector2.zero, Vector2.zero, HollywoodUiTheme.VelvetCard);
                idCard.GetComponent<Image>().raycastTarget = false;
                HollywoodUiTheme.FramePanel(idCard, HollywoodUiTheme.ChampagneBorder, .005f, .024f);
                Label(_page, "★  VIP GUEST CHECK-IN & ROLE", .08f, .79f, .92f, .825f, 12, HollywoodUiTheme.Gold).fontStyle = FontStyle.Bold;
                string initial=PlayerPrefs.GetString("PlayerName",PlatformServices.DefaultPlayerName(SessionController.Instance!=null?SessionController.Instance.localPlayerName:"Player"));
                _playerNameInput=UiFactory.CreateInputField(_page,"PlayerNameInput",initial,"Your display name",new Vector2(.08f,.71f),new Vector2(.92f,.78f),Vector2.zero,Vector2.zero);
                _playerNameInput.GetComponent<Image>().color = HollywoodUiTheme.VelvetInput;
                _playerNameInput.characterLimit=16;
                _playerNameInput.onEndEdit.AddListener(v=>{PlayerPrefs.SetString("PlayerName",v);PlayerPrefs.Save();});
                _rolePrefLabel=Label(_page,"Preferred role: "+RoleLabel(),.08f,.638f,.62f,.70f,13);
                ActionButton("CycleRoleBtn","CHANGE ROLE",.64f,.642f,.92f,.698f,CycleRolePreference);

                // Card 2: Internet Party Join Code (4-sided Champagne Gold frame)
                var codeCard = UiFactory.CreatePanel(_page, "JoinCodeCard", new Vector2(.055f, .435f), new Vector2(.945f, .61f), Vector2.zero, Vector2.zero, HollywoodUiTheme.VelvetCard);
                codeCard.GetComponent<Image>().raycastTarget = false;
                HollywoodUiTheme.FramePanel(codeCard, HollywoodUiTheme.ChampagneBorder, .005f, .026f);
                Label(_page, "★  VELVET ROPE INVITE CODE (INTERNET)", .08f, .565f, .92f, .60f, 12, HollywoodUiTheme.Gold).fontStyle = FontStyle.Bold;
                _relayJoinCodeInput=UiFactory.CreateInputField(_page,"RelayCodeInput",PlayerPrefs.GetString("LastJoinCode",""),"Enter join code",new Vector2(.08f,.455f),new Vector2(.46f,.55f),Vector2.zero,Vector2.zero);
                _relayJoinCodeInput.GetComponent<Image>().color = HollywoodUiTheme.VelvetInput;
                _relayJoinCodeInput.keyboardType=TouchScreenKeyboardType.ASCIICapable;
                ActionButton("PasteCodeBtn","PASTE",.475f,.455f,.625f,.55f,PasteJoinCode);
                ActionButton("JoinRelayBtn","JOIN CODE",.64f,.455f,.92f,.55f,OnClickJoinRelay);

                // Card 3: Public Browser & Character Pick
                ActionButton("BrowsePublicButton","FIND PUBLIC LOBBIES",.055f,.355f,.62f,.42f,ShowPublicBrowser);
                ActionButton("JoinSurvivorBtn","SURVIVOR >",.635f,.355f,.945f,.42f,()=>SurvivorSelectionUI.Open());

                // Card 4: Local / Same Wi-Fi (LAN)
                var lanCard = UiFactory.CreatePanel(_page, "JoinLanCard", new Vector2(.055f, .105f), new Vector2(.945f, .34f), Vector2.zero, Vector2.zero, HollywoodUiTheme.VelvetCard);
                lanCard.GetComponent<Image>().raycastTarget = false;
                HollywoodUiTheme.FramePanel(lanCard, HollywoodUiTheme.ChampagneBorder, .005f, .022f);
                Label(_page, "◆  PRIVATE LAN / SAME WI-FI", .08f, .295f, .92f, .33f, 12, HollywoodUiTheme.Gold).fontStyle = FontStyle.Bold;
                _ipAddressInput=UiFactory.CreateInputField(_page,"IpInput",PlayerPrefs.GetString("LastHostAddress",""),"Host LAN IP",new Vector2(.08f,.205f),new Vector2(.67f,.285f),Vector2.zero,Vector2.zero);
                _ipAddressInput.GetComponent<Image>().color = HollywoodUiTheme.VelvetInput;
                _ipAddressInput.keyboardType=TouchScreenKeyboardType.NumbersAndPunctuation;
                _portInput=UiFactory.CreateInputField(_page,"PortInput",PlayerPrefs.GetString("LastHostPort","7777"),"Port",new Vector2(.69f,.205f),new Vector2(.92f,.285f),Vector2.zero,Vector2.zero);
                _portInput.GetComponent<Image>().color = HollywoodUiTheme.VelvetInput;
                _portInput.contentType=InputField.ContentType.IntegerNumber;
                _portInput.characterLimit=5;
                _portInput.keyboardType=TouchScreenKeyboardType.NumberPad;
                ActionButton("JoinLocalBtn","JOIN LOCAL / LAN",.08f,.12f,.92f,.19f,OnClickJoinLocal);

                ActionButton("JoinBackBtn","BACK",.055f,.035f,.28f,.09f,ClosePage);
                Label(_page,$"Build {NetBuildIdentity.DisplayLabel} · same build required",.30f,.035f,.945f,.09f,11,HollywoodUiTheme.Muted);
            }
            else if(page=="solo") BuildSoloPage();
            else if(page=="hangout") BuildHangoutPage();
            else
            {
                Label(_page,"FREAK OFF: THE GAME\nRedUmbrella Games\n\nDesign, Gameplay & Systems Engineering\nRedUmbrella Studio\n\nEnvironment, Character & Lighting Art\nProject Hollywood Art Team\n\nMusic, Sound Design & Voice Integration\nParty Audio Direction\n\nBuilt with Unity Engine, Universal Render Pipeline,\nUnity Netcode for GameObjects, Unity Transport & Unity Vivox.",.07f,.18f,.92f,.80f,15);
                if(ProjectHollywood.Ads.PostMatchAds.PrivacyOptionsRequired)
                    ActionButton("AdPrivacyBtn","AD PRIVACY CHOICES",.07f,.10f,.92f,.16f,ProjectHollywood.Ads.PostMatchAds.ShowPrivacyOptions);
                ActionButton("CreditsBackBtn","BACK",.07f,.03f,.35f,.085f,ClosePage);
            }
            SyncFlowRoots();
            UiNavigation.Wire(_page, page=="host"?"QuickMatchBtn":page=="join"?"JoinRelayBtn":page=="solo"?"StartSoloBtn":page=="hangout"?"HostHangoutBtn":"ClosePage", byLayout: true);
        }

        private void PasteJoinCode()
        {
            if(_relayJoinCodeInput!=null)_relayJoinCodeInput.text=PlatformServices.JoinCodeFrom(GUIUtility.systemCopyBuffer);
        }

        public void ClosePage()
        {
            _onlinePageRevision++;
            _showingPublicBrowser=false;
            _activePageName=null;
            _pageModeButtonsRoot=null;
            _pageLaunchButtonsRoot=null;
            _page.gameObject.SetActive(false);
            UpdatePhoneFrontLayout();
            var canvas = GameObject.Find("MainMenuCanvas");
            if(canvas!=null) UiNavigation.Wire(canvas.transform, "Nav_PLAY SOLO");
        }

        private void OpenHostMapPicker()
        {
            MapSelectionUI.Open(_selectedScene, chosen =>
            {
                _selectedScene = chosen;
                ApplyProfileToSessionController();
                if (_sceneSelectLabel != null) _sceneSelectLabel.text = "Arena: " + ArenaLabel(_selectedScene);
            });
        }

        public void OpenActiveMapPicker()
        {
            if (_activePageName == "hangout") OpenHangoutMapPicker();
            else if (_activePageName == "host") OpenHostMapPicker();
            else OpenSoloMapPicker();
        }

        private string RoleLabel() => _selectedRolePref==PlayerRole.Hunter?"Hunter (P. Diddy)":_selectedRolePref==PlayerRole.Survivor?"Survivor (Guest)":"Any";
    }
}
