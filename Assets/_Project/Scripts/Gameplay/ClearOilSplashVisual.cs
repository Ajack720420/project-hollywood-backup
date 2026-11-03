using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>A short local splash crown. Only the replicated weapon event creates it.</summary>
    public sealed class ClearOilSplashVisual : MonoBehaviour
    {
        Renderer _renderer;
        MaterialPropertyBlock _block;
        float _age, _size;

        public static void Spawn(Transform parent, Vector3 at, float size)
        {
            var face=WeaponFx.Surface(parent,"Clear oil impact crown",at+Vector3.up*size*.22f,Vector3.back,size,WeaponFx.FxMaterial("ClearOilCrown"));
            face.AddComponent<ClearOilSplashVisual>().Initialize(size);
        }

        void Initialize(float size)
        {
            _size=size; _renderer=GetComponent<Renderer>(); _block=new MaterialPropertyBlock();
            SetAge(0);
        }

        public void SetAge(float age)
        {
            _age=age;
            transform.localScale=Vector3.one*(_size*Mathf.Lerp(.6f,1.12f,Mathf.Clamp01(age/.4f)));
            var camera=Camera.main;
            if(camera)
            {
                Vector3 facing=transform.position-camera.transform.position; facing.y=0;
                if(facing.sqrMagnitude>.001f)transform.rotation=Quaternion.LookRotation(facing.normalized,Vector3.up);
            }
            _block.SetColor("_BaseColor",new Color(.94f,.98f,1,1-Mathf.Clamp01((age-.16f)/.48f)));
            _renderer.SetPropertyBlock(_block);
        }

        void Update() { SetAge(_age+Time.deltaTime); if(_age>=.66f)Destroy(gameObject); }
    }
}
