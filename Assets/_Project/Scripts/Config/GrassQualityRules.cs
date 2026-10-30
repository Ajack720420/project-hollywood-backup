using UnityEngine;

namespace ProjectHollywood.Config
{
    /// <summary>Metre budgets for decorative grass, independent of the global LOD bias and screen resolution.</summary>
    public readonly struct GrassQualityProfile
    {
        public readonly float near, middle, distance, fade;
        public readonly int localLights;
        public GrassQualityProfile(float near,float middle,float distance,int localLights)
        {this.near=near;this.middle=middle;this.distance=distance;fade=distance*.75f;this.localLights=localLights;}
    }

    public static class GrassQualityRules
    {
        public static GrassQualityProfile Profile(bool mobile,int tier)
        {
            if(mobile) return tier<=0?new GrassQualityProfile(6,10,16,2):tier==1?new GrassQualityProfile(9,16,24,4):new GrassQualityProfile(12,22,32,4);
            return tier<=0?new GrassQualityProfile(12,25,45,0):tier==1?new GrassQualityProfile(24,50,90,0):new GrassQualityProfile(32,64,110,0);
        }

        // Unity multiplies apparent LOD size by lodBias. Cancel it here so changing a preset/FOV
        // cannot quietly turn the phone's 24 m grass budget into 100+ m.
        public static float Threshold(float size,float distance,float fieldOfView,float lodBias)
            => Mathf.Clamp(size*Mathf.Max(.01f,lodBias)/(2*Mathf.Max(.1f,distance)*Mathf.Tan(Mathf.Clamp(fieldOfView,10,120)*Mathf.Deg2Rad*.5f)),.0001f,.95f);
    }
}
