using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Gameplay
{
    /// <summary>A small, bounded clear-oil drip emitter following the existing wet-coat status.</summary>
    [DefaultExecutionOrder(260)]
    public sealed class ClearOilDrips : MonoBehaviour
    {
        NetworkPlayerCharacter _player;
        OilCoatingPresentation _coat;
        ParticleSystem _drips;

        public static void Attach(NetworkPlayerCharacter player)
        {
            if(player.GetComponent<ClearOilDrips>())return;
            var effect=player.gameObject.AddComponent<ClearOilDrips>();effect._player=player;
            effect._coat=player.GetComponent<OilCoatingPresentation>();
        }

        void LateUpdate()
        {
            bool wet=_player&&_coat&&_player.IsSpawned&&_player.IsAlive.Value&&!_player.IsHidden.Value&&!_player.IsRecoveryProxy.Value&&_coat.Wetness>.1f;
            if(wet&&!_drips)Build();
            if(!_drips)return;
            if(wet&&!_drips.isPlaying)_drips.Play();
            else if(!wet&&_drips.isEmitting)_drips.Stop(true,ParticleSystemStopBehavior.StopEmitting);
        }

        void Build()
        {
            var go=new GameObject("Clear baby-oil drips"){layer=2};go.transform.SetParent(transform,false);
            go.transform.localPosition=new Vector3(0,.85f,0);go.transform.localRotation=Quaternion.Euler(90,0,0);
            _drips=go.AddComponent<ParticleSystem>();_drips.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=_drips.main;main.playOnAwake=false;main.loop=true;main.duration=1;
            main.startLifetime=new ParticleSystem.MinMaxCurve(.35f,.65f);main.startSpeed=new ParticleSystem.MinMaxCurve(.2f,.6f);
            main.startSize=new ParticleSystem.MinMaxCurve(.045f,.09f);main.startColor=new Color(.92f,.98f,1,.85f);
            main.gravityModifier=.55f;main.maxParticles=Application.isMobilePlatform?16:24;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=_drips.emission;emission.rateOverTime=Application.isMobilePlatform?6:10;
            var shape=_drips.shape;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(.5f,.35f,1.05f);
            var fade=_drips.colorOverLifetime;fade.enabled=true;
            var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.12f),new GradientAlphaKey(0,1)});fade.color=gradient;
            var renderer=_drips.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=WeaponFx.FxMaterial("ClearOilDroplet");
            renderer.renderMode=ParticleSystemRenderMode.Billboard;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
        }

        void OnDisable(){if(_drips)_drips.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);}
    }
}
