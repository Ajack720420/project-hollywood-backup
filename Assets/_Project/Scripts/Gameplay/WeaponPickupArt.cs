using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public static class WeaponPickupArt
    {
        public static void Attach(WorldItemPickup pickup)
        {
            if(pickup.itemType!=PickupItemType.BabyOil||pickup.GetComponent<WeaponPickupArtMarker>()||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            var old=pickup.visualRoot;
            if(!old||old==pickup.transform)return;
            var renderers=old.GetComponentsInChildren<Renderer>(true);
            Vector3 centre=old.position;
            if(renderers.Length>0){var bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);centre=bounds.center;}
            // Keep the network root and every trigger intact. Only replace its rotating visual.
            foreach(var r in renderers)r.enabled=false;
            var bottle=WeaponModelFactory.Bottle(pickup.transform);var scale=pickup.transform.lossyScale;
            bottle.localScale=new Vector3(1.5f/Mathf.Abs(scale.x),1.5f/Mathf.Abs(scale.y),1.5f/Mathf.Abs(scale.z));
            bottle.position=centre-Vector3.up*.16f;pickup.visualRoot=bottle;
            pickup.gameObject.AddComponent<WeaponPickupArtMarker>();
        }
    }
    public sealed class WeaponPickupArtMarker:MonoBehaviour{}
}
