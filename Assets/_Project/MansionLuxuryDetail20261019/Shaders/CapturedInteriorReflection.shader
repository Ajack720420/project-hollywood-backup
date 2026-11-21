Shader "ProjectHollywood/Captured Interior Reflection"
{
 Properties
 {
  _EnvironmentCube("Captured room", Cube) = "black" {}
  _EnvironmentCube_HDR("HDR decode", Vector) = (1,1,0,0)
  _ReflectionTint("Reflection tint", Color) = (.94,.95,.94,1)
  _ReflectionStrength("Reflection strength", Float) = 1.2
  _ReflectionBlur("Reflection softness", Range(0,5)) = .5
  _ProbePosition("Capture position", Vector) = (0,0,0,1)
  _ProbeBoxMin("Room bounds minimum", Vector) = (0,0,0,0)
  _ProbeBoxMax("Room bounds maximum", Vector) = (1,1,1,0)
 }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
  Pass
  {
   Name "CapturedRoomReflection"
   Tags { "LightMode"="UniversalForward" }
   Cull Back
   ZWrite On
   HLSLPROGRAM
   #pragma target 3.0
   #pragma multi_compile_fog
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/EntityLighting.hlsl"
   TEXTURECUBE(_EnvironmentCube); SAMPLER(sampler_EnvironmentCube);
   CBUFFER_START(UnityPerMaterial)
    float4 _EnvironmentCube_HDR;
    float4 _ReflectionTint;
    float4 _ProbePosition;
    float4 _ProbeBoxMin;
    float4 _ProbeBoxMax;
    float _ReflectionStrength;
    float _ReflectionBlur;
   CBUFFER_END
   struct Attributes { float3 positionOS:POSITION; float3 normalOS:NORMAL; };
   struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; float3 normalWS:TEXCOORD1; half fogCoord:TEXCOORD2; };
   Varyings Vert(Attributes v)
   {
    Varyings o;o.positionWS=TransformObjectToWorld(v.positionOS);o.positionCS=TransformWorldToHClip(o.positionWS);o.normalWS=TransformObjectToWorldNormal(v.normalOS);o.fogCoord=ComputeFogFactor(o.positionCS.z);return o;
   }
   half4 Frag(Varyings i):SV_Target
   {
    float3 direction=reflect(-normalize(GetCameraPositionWS()-i.positionWS),normalize(i.normalWS));
    float3 signs=step(0,direction)*2-1;
    float3 safeDirection=signs*max(abs(direction),.0001);
    float3 distances=lerp((_ProbeBoxMin.xyz-i.positionWS)/safeDirection,(_ProbeBoxMax.xyz-i.positionWS)/safeDirection,step(0,safeDirection));
    float distanceToWall=max(0,min(distances.x,min(distances.y,distances.z)));
    float3 captureDirection=i.positionWS+safeDirection*distanceToWall-_ProbePosition.xyz;
    half4 captured=SAMPLE_TEXTURECUBE_LOD(_EnvironmentCube,sampler_EnvironmentCube,captureDirection,_ReflectionBlur);
    half3 reflected=DecodeHDREnvironment(captured,_EnvironmentCube_HDR);
    return half4(MixFog(reflected*_ReflectionTint.rgb*_ReflectionStrength,i.fogCoord),1);
   }
   ENDHLSL
  }
 }
}
