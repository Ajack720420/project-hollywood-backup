using System;
using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Interaction
{
    /// <summary>A physical closet doorway, sharing its existing hiding spot's NetworkObject.</summary>
    public sealed class BuiltInClosetDoor : NetworkBehaviour, IInteractable, IInteractionAvailability
    {
        public HidingSpotInteractable hidingSpot;
        public Transform[] leafPivots = Array.Empty<Transform>();
        public float[] closedYaw = Array.Empty<float>();
        public float[] openYaw = Array.Empty<float>();
        public float openingWidth = 1.1f;
        public string doorStyle = "Paneled";
        public float rotationSpeed = 250f;
        public bool slideLeaves;
        public float slideSpeed = 2.2f;
        public Vector3[] closedLocalPositions = Array.Empty<Vector3>();
        public Vector3[] openLocalPositions = Array.Empty<Vector3>();
        public NetworkVariable<bool> IsOpen = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone,NetworkVariableWritePermission.Server);
        public bool HasTraversalClearance
        {
            get
            {
                if (!IsSpawned || !IsOpen.Value) return false;
                if (slideLeaves)
                {
                    for (int i = 0; i < leafPivots.Length; i++)
                        if (!leafPivots[i] || i >= openLocalPositions.Length ||
                            Vector3.Distance(leafPivots[i].localPosition, openLocalPositions[i]) > .04f) return false;
                    return true;
                }
                for (int i = 0; i < leafPivots.Length; i++)
                    if (leafPivots[i] && i < closedYaw.Length && i < openYaw.Length &&
                        Quaternion.Angle(leafPivots[i].localRotation, Quaternion.Euler(0,closedYaw[i]+openYaw[i],0)) > 12) return false;
                return true;
            }
        }
        public bool RequestOpenServer(NetworkPlayerCharacter player)
        {
            if (!IsServer || !IsSpawned || !player || !player.CanActServer || !CanInteract(player) || hidingSpot.IsOccupied.Value) return false;
            if (!IsOpen.Value) player.PresentInteractionServer(InteractionKind.Door);
            IsOpen.Value = true;
            return true;
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            IsOpen.OnValueChanged += DoorStateChanged;
            if(hidingSpot!=null)hidingSpot.IsOccupied.OnValueChanged += OccupancyChanged;
            ApplyPose(IsOpen.Value,true);
            foreach (var pivot in leafPivots)
                if (pivot) foreach (var collider in pivot.GetComponentsInChildren<Collider>())
                    DoorNavigationObstacle.Attach(collider, null, this);
        }

        public override void OnNetworkDespawn()
        {
            IsOpen.OnValueChanged -= DoorStateChanged;
            if(hidingSpot!=null)hidingSpot.IsOccupied.OnValueChanged -= OccupancyChanged;
            base.OnNetworkDespawn();
        }

        void Update()
        {
            if(IsSpawned)ApplyPose(IsOpen.Value,false);
        }

        void ApplyPose(bool open,bool immediate)
        {
            for(int i=0;i<leafPivots.Length;i++)
            {
                if(slideLeaves)
                {
                    if(!leafPivots[i]||i>=closedLocalPositions.Length||i>=openLocalPositions.Length)continue;
                    var position=open?openLocalPositions[i]:closedLocalPositions[i];
                    leafPivots[i].localPosition=immediate?position:Vector3.MoveTowards(leafPivots[i].localPosition,position,slideSpeed*Time.deltaTime);
                    continue;
                }
                if(!leafPivots[i]||i>=closedYaw.Length||i>=openYaw.Length)continue;
                var target=Quaternion.Euler(0,closedYaw[i]+(open?openYaw[i]:0),0);
                leafPivots[i].localRotation=immediate?target:Quaternion.RotateTowards(leafPivots[i].localRotation,target,rotationSpeed*Time.deltaTime);
            }
        }

        void DoorStateChanged(bool previous,bool current)
        {
            if(AudioManager.Instance!=null)AudioManager.Instance.Play3D(current?SoundCue.DoorToggle:SoundCue.DoorClose,transform.position);
        }

        void OccupancyChanged(bool previous,bool occupied)
        {
            if(!IsServer)return;
            if(occupied)IsOpen.Value=false;
            else if(previous)IsOpen.Value=true;
        }

        public bool HasAvailableAction(NetworkPlayerCharacter player) => hidingSpot == null || !hidingSpot.IsOccupied.Value ||
            (player != null && player.Role.Value == PlayerRole.Hunter) || hidingSpot.CanUnlockFromOutside(player);

        public string GetPromptText(NetworkPlayerCharacter player)
        {
            if(hidingSpot!=null&&hidingSpot.IsOccupied.Value)
            {
                // Diddy's traitor locked a teammate in: the hiding spot itself only answers from inside, so the door lets them out.
                if(hidingSpot.CanUnlockFromOutside(player))return $"[F] Unlock the {hidingSpot.spotDisplayName} — someone's locked in";
                return player!=null&&player.Role.Value==PlayerRole.Hunter?"[F] Search closet":"Closet occupied";
            }
            return IsOpen.Value?"[F] Close closet door":"[F] Open closet door";
        }

        public bool CanInteract(NetworkPlayerCharacter player)
        {
            if(player==null||!player.IsAlive.Value||player.IsStunned.Value||player.IsHidden.Value||hidingSpot==null)return false;
            if(player.Role.Value!=PlayerRole.Survivor&&player.Role.Value!=PlayerRole.Hunter)return false;
            if(Vector3.Distance(player.transform.position,transform.position)>3f)return false;
            if(hidingSpot.accessVolume==null||!hidingSpot.accessVolume.enabled||!hidingSpot.accessVolume.gameObject.activeInHierarchy)return false;
            var centre=player.transform.position+Vector3.up*.9f;
            if(hidingSpot.accessVolume!=null&&(hidingSpot.accessVolume.ClosestPoint(centre)-centre).sqrMagnitude<.0001f)return true;
            // Outside interaction is only available in front of the physical opening, never through a return wall.
            var local=transform.InverseTransformPoint(player.transform.position);
            return local.z>=-.12f&&local.z<=2.8f&&Mathf.Abs(local.x)<=openingWidth*.5f+.35f;
        }

        public void InteractServer(NetworkPlayerCharacter player)
        {
            if(!IsServer||player==null||!player.CanActServer||!CanInteract(player))return;
            if(hidingSpot.IsOccupied.Value)
            {
                if(player.Role.Value!=PlayerRole.Hunter){hidingSpot.UnlockFromOutsideServer(player);return;}
                if(NetworkManager!=null&&NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(hidingSpot.OccupantObjectId.Value,out var occupant))
                {
                    var survivor=occupant.GetComponent<NetworkPlayerCharacter>();
                    if(survivor!=null)hidingSpot.SearchOutServer(survivor);
                }
                // Existing safe-exit/occupancy code remains responsible for releasing the occupant.
                if(!hidingSpot.IsOccupied.Value)IsOpen.Value=true;
                player.PresentInteractionServer(InteractionKind.Door);
                return;
            }
            IsOpen.Value=!IsOpen.Value;
            player.PresentInteractionServer(InteractionKind.Door);
        }

#if UNITY_EDITOR
        public void PreviewPose(bool open) => ApplyPose(open,true);
#endif
    }
}
