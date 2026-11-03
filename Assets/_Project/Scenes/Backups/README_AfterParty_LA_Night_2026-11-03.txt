Backup of the LA level as it was on 2026-11-03, before the Freakwood Hills (Beverly Hills, daytime) revamp.

- AfterParty_LA_Night_2026-11-03.unity is a byte-for-byte copy of Assets/_Project/Scenes/AfterParty.unity.
- The original scene, its builder (Scripts/Editor/AfterParty/AfterPartyBuilder*.cs, menu ProjectHollywood/After-Party/Build Level),
  its layout (Scripts/Gameplay/AfterPartyLayout.cs), navigation (Resources/Navigation/AfterParty.asset) and tests are all still
  in the project, unchanged. Only the menus' map rotation now points at the new map (FreakwoodHills) instead.
- To play the old level again, put AfterPartyLayout.Scene back in SoloRules.Maps (Gameplay/SoloMatch.cs) and in
  MainMenuUI.ToggleSelectedScene, or start a solo match on the "AfterParty" scene from a test.
