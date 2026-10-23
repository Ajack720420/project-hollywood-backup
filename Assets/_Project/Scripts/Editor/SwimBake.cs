#if UNITY_EDITOR
namespace ProjectHollywood.Editor
{
    // Re-bakes every motion pack (hunter, stand-in survivor, the four CC4 survivors) in one batch call, e.g. after adding
    // the swim clips: -executeMethod ProjectHollywood.Editor.SwimBake.BakeEveryPack
    public static class SwimBake
    {
        public static void BakeEveryPack()
        {
            MotionBake.Bake();
            CC4Survivors.Bake();
        }
    }
}
#endif
