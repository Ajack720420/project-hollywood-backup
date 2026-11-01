using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Player
{
    // Bounded log-average exposure bridge for the saved UDS curve. This is an
    // approximation of Unreal's histogram/filmic pipeline, not shader parity.
    // Metering renders only64x36 once every2seconds; null-graphics runs skip it.
    [RequireComponent(typeof(Volume))]
    public sealed class SceneExposureBridge : MonoBehaviour
    {
        public AnimationCurve sourceCompensationCurve=AnimationCurve.Linear(-10,0,20,0);
        public float minimumEV100=-10,maximumEV100=20,sourceBias,initialExposure;
        public float samplingInterval=2;
        public bool automatic=true;
        public float lastLuminance,lastEV100,lastTargetExposure;
        ColorAdjustments settings;
        float nextSample;
        float nextCameraRefresh;
        bool meterFailed;

        void Start() { Ensure();lastTargetExposure=initialExposure;nextSample=Time.unscaledTime+.8f; }
        void Ensure()
        {
            if(settings!=null)return;
            var volume=GetComponent<Volume>();if(volume.profile!=null)volume.profile.TryGet(out settings);
        }
        void LateUpdate()
        {
            Ensure();if(settings==null)return;
            if(Time.unscaledTime>=nextCameraRefresh)
            {
                nextCameraRefresh=Time.unscaledTime+.2f;
                foreach(var camera in Camera.allCameras)
                { if(camera.cameraType!=CameraType.Game)continue;camera.allowHDR=true;var data=camera.GetComponent<UniversalAdditionalCameraData>();if(data==null)data=camera.gameObject.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true; }
            }
            if(Time.unscaledTime>=nextSample)
            {
                nextSample=Time.unscaledTime+Mathf.Max(1,samplingInterval);
                // A readback that never came back (device reset): give up on it rather than freezing the exposure for good.
                if(metering&&Time.unscaledTime-meterStartedAt>5)metering=false;
                if(automatic&&!meterFailed&&!metering&&Camera.main!=null&&SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
                {
                    try { StartMeter(Camera.main); }
                    catch(Exception error) { meterFailed=true;metering=false;Debug.LogWarning("[SourceExposure] Meter unavailable; retaining saved filmic exposure. "+error.Message); }
                }
            }
            float speed=lastTargetExposure<settings.postExposure.value?3:1;
            settings.postExposure.value=Mathf.MoveTowards(settings.postExposure.value,lastTargetExposure,Time.unscaledDeltaTime*speed);
        }
        public float ExposureForLuminance(float luminance)
        {
            lastLuminance=luminance;lastEV100=Mathf.Clamp(Mathf.Log(Mathf.Max(luminance,1e-5f)*8,2),minimumEV100,maximumEV100);
            float limitedLuminance=Mathf.Pow(2,lastEV100)/8;
            return Mathf.Clamp(Mathf.Log(.18f/limitedLuminance,2)+sourceBias+sourceCompensationCurve.Evaluate(lastEV100),-12,12);
        }
        void SetMeterTarget(Camera camera) { lastTargetExposure=ExposureForLuminance(MeasureLuminance(camera)); }
        // The periodic meter: the same tiny render as MeasureLuminance, read back without stalling the frame on the GPU
        // (ReadPixels waited for the whole queued frame every two seconds, a guaranteed hitch).
        bool metering;
        float meterStartedAt;
        void StartMeter(Camera camera)
        {
            var data=camera.GetComponent<UniversalAdditionalCameraData>();if(data==null)data=camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            bool oldPost=data.renderPostProcessing;data.renderPostProcessing=false;
            // URP's render graph wants a depth buffer on the target; without one it logs a stack-traced warning every meter.
            var rt=RenderTexture.GetTemporary(64,36,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
            try { RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination=rt }); }
            catch { RenderTexture.ReleaseTemporary(rt);throw; }
            finally { data.renderPostProcessing=oldPost; }
            metering=true;meterStartedAt=Time.unscaledTime;
            AsyncGPUReadback.Request(rt,0,request=>
            {
                metering=false;RenderTexture.ReleaseTemporary(rt);
                if(this==null||request.hasError)return;
                double sum=0;int count=0;
                foreach(var pixel in request.GetData<Vector4>())
                {
                    float luminance=pixel.x*.2126f+pixel.y*.7152f+pixel.z*.0722f;if(float.IsNaN(luminance)||float.IsInfinity(luminance))continue;
                    sum+=Math.Log(Math.Max(1e-5,Math.Min(luminance,1e8)));count++;
                }
                if(count>0)lastTargetExposure=ExposureForLuminance((float)Math.Exp(sum/count));
            });
        }
        public void AdaptImmediately(Camera camera)
        {
            Ensure();SetMeterTarget(camera);if(settings!=null)settings.postExposure.Override(lastTargetExposure);
        }
        public static float MeasureLuminance(Camera camera)
        {
            var data=camera.GetComponent<UniversalAdditionalCameraData>();if(data==null)data=camera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            bool oldPost=data.renderPostProcessing;data.renderPostProcessing=false;
            var rt=RenderTexture.GetTemporary(64,36,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
            var pixels=new Texture2D(64,36,TextureFormat.RGBAFloat,false,true);var old=RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination=rt });RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,64,36),0,0);pixels.Apply();
                double sum=0;int count=0;
                foreach(var pixel in pixels.GetPixels())
                {
                    float luminance=pixel.r*.2126f+pixel.g*.7152f+pixel.b*.0722f;if(float.IsNaN(luminance)||float.IsInfinity(luminance))continue;
                    sum+=Math.Log(Math.Max(1e-5,Math.Min(luminance,1e8)));count++;
                }
                if(count==0)throw new InvalidOperationException("No finite HDR luminance samples");return(float)Math.Exp(sum/count);
            }
            finally
            {
                data.renderPostProcessing=oldPost;RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);
                if(Application.isPlaying)Destroy(pixels);else DestroyImmediate(pixels);
            }
        }
    }
}
