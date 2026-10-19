using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Interaction
{
    // Closed leaves are interaction gates; open leaves carve their actual swing footprint.
    // No transform movement is owned by this navigation component.
    public sealed class DoorNavigationObstacle : MonoBehaviour
    {
        private NavMeshObstacle _obstacle;
        private DoorInteractable _door;
        private BuiltInClosetDoor _closet;
        public static void Attach(Collider collider, DoorInteractable door = null, BuiltInClosetDoor closet = null)
        {
            if (!collider || collider.isTrigger || collider.GetComponent<DoorNavigationObstacle>()) return;
            var helper = collider.gameObject.AddComponent<DoorNavigationObstacle>();
            helper._door = door; helper._closet = closet;
            helper._obstacle = collider.GetComponent<NavMeshObstacle>();
            if (!helper._obstacle) helper._obstacle = collider.gameObject.AddComponent<NavMeshObstacle>();
            helper._obstacle.shape = NavMeshObstacleShape.Box;
            if (collider is BoxCollider box) { helper._obstacle.center = box.center; helper._obstacle.size = box.size; }
            else
            {
                var scale = collider.transform.lossyScale;
                helper._obstacle.center = collider.transform.InverseTransformPoint(collider.bounds.center);
                helper._obstacle.size = new Vector3(collider.bounds.size.x / Mathf.Max(.001f,Mathf.Abs(scale.x)),
                    collider.bounds.size.y / Mathf.Max(.001f,Mathf.Abs(scale.y)), collider.bounds.size.z / Mathf.Max(.001f,Mathf.Abs(scale.z)));
            }
            helper._obstacle.carveOnlyStationary = true;
            helper._obstacle.carvingMoveThreshold = .03f;
            helper._obstacle.carvingTimeToStationary = .08f;
            helper._obstacle.carving = false;
        }
        private void Update()
        {
            if (!_obstacle) return;
            _obstacle.carving = _door ? _door.IsSpawned && _door.IsOpen.Value : _closet && _closet.IsSpawned && _closet.IsOpen.Value;
        }
    }
}
