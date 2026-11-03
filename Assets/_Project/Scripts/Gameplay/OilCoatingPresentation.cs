using System.Collections.Generic;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>Per-character clear mineral-oil film, driven by replicated oil status on every peer.</summary>
    [DefaultExecutionOrder(250)]
    public sealed class OilCoatingPresentation : MonoBehaviour
    {
        sealed class Coat
        {
            public Renderer renderer;
            public Material[] dry, wet;
            public float[] smoothness;
        }
        readonly List<Coat> _coats=new List<Coat>();
        NetworkPlayerCharacter _player;
        public float Wetness {get;private set;}
        public int CoatedRendererCount=>_coats.Count;
        public static void Attach(NetworkPlayerCharacter player)
        {
            if(player.GetComponent<OilCoatingPresentation>())return;
            player.gameObject.AddComponent<OilCoatingPresentation>()._player=player;
            ClearOilDrips.Attach(player);
        }
        void LateUpdate()
        {
            if(!_player)return;
            bool visible=_player.IsSpawned&&_player.IsAlive.Value&&!_player.IsRecoveryProxy.Value;
            float desired=visible&&_player.IsOilSlowed.Value?Mathf.Clamp01(_player.OilSlowRemaining.Value/1.2f):0;
            if(visible&&_player.IsOilSliding.Value)desired=1;
            Wetness=visible?Mathf.MoveTowards(Wetness,desired,Time.deltaTime*(desired>Wetness?9:2.5f)):0;
            if(Wetness>.001f)
            {
                if(_coats.Count==0)CreateCoats();
                foreach(var coat in _coats)for(int i=0;i<coat.wet.Length;i++)
                {
                    var m=coat.wet[i];if(!m||m==coat.dry[i])continue;
                    m.SetFloat("_ClearCoatMask",Wetness);m.SetFloat("_ClearCoatSmoothness",.99f);
                    m.SetFloat("_Smoothness",Mathf.Lerp(coat.smoothness[i],Mathf.Max(.88f,coat.smoothness[i]),Wetness));
                }
            }
            else if(_coats.Count>0)Release();
        }
        void CreateCoats()
        {
            var template=Resources.Load<Material>("WeaponPolish/M_PlayerOilCoat");if(!template)return;
            foreach(var root in new[]{_player.hunterVisualRoot,_player.survivorVisualRoot})
            {
                if(!root)continue;
                var renderers=root.GetComponentsInChildren<Renderer>(true);
                foreach(var renderer in renderers)
                {
                    // Source bodies are skinned. Primitive fallback body parts are supported too.
                    if(!(renderer is SkinnedMeshRenderer)&&renderer.name!="Torso"&&renderer.name!="Head")continue;
                    var dry=renderer.sharedMaterials;var wet=(Material[])dry.Clone();var smooth=new float[dry.Length];bool changed=false;
                    for(int i=0;i<dry.Length;i++)
                    {
                        var source=dry[i];
                        if(!source||!source.HasProperty("_Smoothness")||source.name=="M_Hidden"||source.name=="Axe"||(source.HasProperty("_Surface")&&source.GetFloat("_Surface")>.5f))continue;
                        var film=new Material(source){name=source.name+" (local clear oil film)",shader=template.shader};
                        film.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");film.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");film.DisableKeyword("_CLEARCOATMAP");film.EnableKeyword("_CLEARCOAT");
                        film.SetFloat("_EnvironmentReflections",1);film.SetFloat("_SpecularHighlights",1);film.SetFloat("_ClearCoat",1);
                        film.SetFloat("_ClearCoatMask",1);film.SetFloat("_ClearCoatSmoothness",.96f);
                        smooth[i]=source.GetFloat("_Smoothness");wet[i]=film;changed=true;
                    }
                    if(changed){renderer.sharedMaterials=wet;_coats.Add(new Coat{renderer=renderer,dry=dry,wet=wet,smoothness=smooth});}
                }
            }
        }
        void Release()
        {
            foreach(var coat in _coats)
            {
                if(coat.renderer)
                {
                    var current=coat.renderer.sharedMaterials;
                    for(int i=0;i<current.Length&&i<coat.wet.Length;i++)if(current[i]==coat.wet[i])current[i]=coat.dry[i];
                    coat.renderer.sharedMaterials=current;
                }
                for(int i=0;i<coat.wet.Length;i++)if(coat.wet[i]&&coat.wet[i]!=coat.dry[i])Destroy(coat.wet[i]);
            }
            _coats.Clear();
        }
        void OnDisable(){Wetness=0;Release();}
        void OnDestroy()=>Release();
    }
}
