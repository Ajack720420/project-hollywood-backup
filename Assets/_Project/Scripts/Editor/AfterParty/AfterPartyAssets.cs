#if UNITY_EDITOR
namespace ProjectHollywood.Editor.AfterParty
{
    /// <summary>Where the After-Party map's imported sources live.</summary>
    public static class AfterPartyAssets
    {
        public const string Root = "Assets/_Project/AfterParty";
        public const string FlintProps = Root + "/FlintProps";
        public const string Textures = Root + "/Textures";
        public const string Generated = Root + "/Generated";
        public const string DispensaryRoot = "Assets/Dispensary_A_HexLeaf";
        public const string DispensaryModel = DispensaryRoot + "/Models/HexLeaf_Interior.fbx";
        public static string DispensaryProp(string name) => DispensaryRoot + "/Props/" + name + ".fbx";
        public static string FlintProp(string name) => FlintProps + "/" + name + ".glb";
    }
}
#endif
