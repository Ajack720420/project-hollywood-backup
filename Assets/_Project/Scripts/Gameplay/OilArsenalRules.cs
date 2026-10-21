using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Match-local tuning; no saved progression or changes to the imported map assets.
    public static class OilArsenalRules
    {
        public const float Range=16f, ShotRadius=.2f, FireCooldown=.85f;
        public const float SlideDuration=2.8f, SlideSpeed=6.5f, ReachDistance=1.55f, SlideImmunity=1.25f;
        public const float SpreadCooldown=7f, RushCooldown=10f, RushDuration=.5f, RushSpeed=10f, RamReach=1.3f;
        public static int Capacity(int kills)=>kills>=1?8:6;
        public static float RechargeSeconds(int kills)=>kills>=1?3f:4f;
        public static bool SprayUnlocked(int kills)=>kills>=2;
        public static bool RushUnlocked(int kills)=>kills>=3;
        public static Vector3 SlideVelocity(Vector3 towards,Vector3 steering,float distance,float dt)
        {
            towards.y=steering.y=0;
            if(distance<=ReachDistance||dt<=0)return Vector3.zero;
            var direction=towards.normalized;
            // Limited sideways control lets a survivor steer into cover without reversing the pull.
            var lateral=Vector3.ClampMagnitude(steering-direction*Vector3.Dot(steering,direction),1)*1.25f;
            return direction*Mathf.Min(SlideSpeed,(distance-ReachDistance)/dt)+lateral;
        }
    }
}
