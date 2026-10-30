using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Config
{
    /// <summary>Sets native LOD budgets once per settings change. Unity handles per-camera culling; no per-blade updates.</summary>
    public sealed class GrassQualityController : MonoBehaviour
    {
        readonly List<LODGroup> groups=new List<LODGroup>();
        readonly Dictionary<Material,Material> materials=new Dictionary<Material,Material>();
        int tier=-1;float fov,bias,nextCheck;bool phone;

        public static bool IsPatch(string name)=>name.StartsWith("Living_lawn_",System.StringComparison.Ordinal)||name.StartsWith("Grass patch ",System.StringComparison.Ordinal);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()=>SceneManager.sceneLoaded-=Loaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;
            Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);
        }

        static void Loaded(Scene scene,LoadSceneMode mode)
        {
            if(!scene.isLoaded) return;
            var roots=scene.GetRootGameObjects();
            foreach(var root in roots) if(root.GetComponent<GrassQualityController>()) return;
            var found=new List<LODGroup>();
            foreach(var root in roots) foreach(var group in root.GetComponentsInChildren<LODGroup>(true)) if(IsPatch(group.name)) found.Add(group);
            if(found.Count==0) return;
            var go=new GameObject("Grass rendering budget");SceneManager.MoveGameObjectToScene(go,scene);
            var controller=go.AddComponent<GrassQualityController>();controller.groups.AddRange(found);controller.Apply();
        }

        void Update()
        {
            if(Time.unscaledTime<nextCheck) return;nextCheck=Time.unscaledTime+.5f;
            var data=RuntimePlayerSettings.Data;
            if(tier!=data.shadows||fov!=data.fieldOfView||bias!=QualitySettings.lodBias||phone==RuntimePlayerSettings.DesktopDisplay) Apply();
        }

        void Apply()
        {
            tier=RuntimePlayerSettings.Data.shadows;fov=RuntimePlayerSettings.Data.fieldOfView;bias=QualitySettings.lodBias;phone=!RuntimePlayerSettings.DesktopDisplay;
            var profile=GrassQualityRules.Profile(phone,tier);
            foreach(var group in groups)
            {
                if(!group) continue;Configure(group,phone,tier,fov,bias);
                if(!phone) continue;
                foreach(var renderer in group.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var source=renderer.sharedMaterial;if(!source||!source.HasProperty("_GrassFadeEnd")) continue;
                    if(!materials.TryGetValue(source,out var copy))
                    {
                        // A renderer may already point at our clone after a previous settings change.
                        if(materials.ContainsValue(source)) continue;
                        copy=new Material(source){name=source.name+" (runtime)",hideFlags=HideFlags.DontSave};materials.Add(source,copy);
                    }
                    renderer.sharedMaterial=copy;
                }
            }
            foreach(var pair in materials) ConfigureMaterial(pair.Value,tier);
        }

        public static void ConfigureMaterial(Material material,int tier)
        {
            var profile=GrassQualityRules.Profile(true,tier);
            material.SetFloat("_GrassFadeStart",profile.fade);material.SetFloat("_GrassFadeEnd",profile.distance);
            material.SetFloat("_LocalLightLimit",profile.localLights);
            if(tier>0) material.EnableKeyword("_GRASS_SHADOWS");else material.DisableKeyword("_GRASS_SHADOWS");
        }

        public static void Configure(LODGroup group,bool mobile,int tier,float fieldOfView,float lodBias)
        {
            var levels=group.GetLODs();if(levels.Length==0) return;
            var profile=GrassQualityRules.Profile(mobile,tier);
            // Phones keep the original full-density level. Native culling and a shader fade limit
            // reach without thinning or redistributing the grass the player is standing in.
            var output=new LOD[mobile?1:levels.Length];
            float scale=Mathf.Max(Mathf.Abs(group.transform.lossyScale.x),Mathf.Abs(group.transform.lossyScale.y),Mathf.Abs(group.transform.lossyScale.z));
            float size=group.size*scale;
            for(int i=0;i<output.Length;i++)
            {
                float distance=i==output.Length-1?profile.distance+size*.5f:i==0?profile.near:profile.middle;
                output[i]=new LOD(GrassQualityRules.Threshold(size,distance,fieldOfView,lodBias),levels[i].renderers);
            }
            group.fadeMode=mobile?LODFadeMode.None:LODFadeMode.CrossFade;group.animateCrossFading=!mobile;
            group.SetLODs(output);
        }

        void OnDestroy()
        {
            foreach(var group in groups) if(group) foreach(var renderer in group.GetComponentsInChildren<MeshRenderer>(true))
                foreach(var pair in materials) if(renderer.sharedMaterial==pair.Value) {renderer.sharedMaterial=pair.Key;break;}
            foreach(var pair in materials) if(pair.Value) Destroy(pair.Value);
        }
    }
}
