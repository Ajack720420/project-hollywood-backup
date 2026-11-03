#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // The party's guests and the staff: AmbientNpc characters (the finished CC4 cast the Detroit map uses) who talk, take calls
    // and dance in the places people would stand: the pool deck, the terrace, the motor court and the gatehouse, the Walk of Fame,
    // behind the counters of the open shops, the tent's dance floor. They are presentation only (no collider, no network object,
    // never a spawn or a hiding-spot user), so each is stood on the nearest clear floor to where it was meant to be, clear of
    // doors, hiding spots and spawns; the staff and guests are in on Diddy's plan and cheer him on, they never cower.
    public static partial class FreakwoodHillsBuilder
    {
        static void Crowd()
        {
            var root = new GameObject("14 Ambient crowd (local presentation, no collision)").transform;
            var talk = new[] { NpcActivity.Talk, NpcActivity.Idle };
            var chat = new[] { NpcActivity.Talk, NpcActivity.Phone, NpcActivity.Idle };
            var call = new[] { NpcActivity.Phone, NpcActivity.Idle, NpcActivity.Phone };
            var dance = new[] { NpcActivity.Dance };
            float up = L.Podium;
            // "spare" marks the extras a phone leaves out (AmbientNpc.phoneOptional): it keeps the staff, the dancers, the gate and
            // a pair at the pool and on the terrace.
            void N(string name, string export, NpcActivity[] acts, float x, float y, float z, float yaw, int seed, bool spare = false) => AddNpc(root, name, export, acts, new Vector3(x, y, z), yaw, seed, spare);

            // The pool deck and the bar.
            N("Valentina - poolside", "Lucia_ClubDancer_V2", chat, -21f, 0f, 13.6f, 90f, 83);
            N("Jordan - poolside", "Malik_Shopper_LODGroup", chat, -19.6f, 0f, 13.6f, 270f, 53);
            N("Kaliyah - pool loungers", "Imani_Shopper", chat, -28.5f, 0f, 4f, 90f, 67, true);
            N("Madison - pool bar", "Madison_ClubDancer_V1", chat, 11f, 0f, -.2f, 180f, 97, true);
            // The terrace, the motor court, the gatehouse.
            N("Devon - terrace security", "Malik_RetailStaff_LODGroup", talk, -27f, up, 24f, 90f, 41, true);
            N("Aubree - terrace", "Aubs", chat, 3f, up, 24.5f, 90f, 29);
            N("Jalen - terrace", "Jalen", chat, 4.4f, up, 24.5f, 270f, 31);
            N("Valet - motor court", "Nadia_RetailStaff", talk, -20f, 0f, 60f, 0f, 71, true);
            N("Security - gatehouse", "Malik_RetailStaff_LODGroup", talk, -5.5f, 0f, 75f, 270f, 44);
            // The Walk of Fame.
            N("Tourist - Walk of Fame", "Sora_ClubDancer_V2", chat, 26.5f, 0f, 21f, 0f, 12);
            N("Shopper - Walk of Fame", "Imani_Shopper", call, 30.5f, 0f, 31f, 90f, 22);
            N("Couple A - Walk of Fame", "Lucia_ClubDancer_V2", chat, 26f, 0f, -18f, 90f, 33, true);
            N("Couple B - Walk of Fame", "Malik_Shopper_LODGroup", chat, 27.3f, 0f, -18f, 270f, 34, true);
            N("Fan - Walk of Fame", "Madison_ClubDancer_V1", chat, 25f, 0f, 52f, 0f, 63, true);
            // Inside the open shops.
            N("Café cashier", "Nadia_FastFoodStaff", talk, 46.8f, 0f, 17.2f, 270f, 11);
            N("Café guest", "Nadia_RetailStaff", chat, 39.3f, 0f, 15.2f, 90f, 12, true);
            N("Jeweller", "Malik_RetailStaff_LODGroup", talk, 44f, 0f, 49f, 270f, 13);
            N("Louis cashier", "Nadia_RetailStaff", talk, 47.2f, 0f, -11.5f, 270f, 14);
            N("Louis customer", "Malik_Shopper_LODGroup", chat, 38.5f, 0f, -17f, 180f, 15, true);
            N("Star Maps clerk", "Imani_Shopper", talk, 47.2f, 0f, -52f, 270f, 16);
            // The tent: three dancers facing the DJ, a guest at a high table.
            N("Imani - tent dancer", "Imani_ClubDancer_LODGroup", dance, 5.8f, 0f, -35f, 180f, 91);
            N("Lucia - tent dancer", "Lucia_ClubDancer_V2", dance, 8f, 0f, -35f, 180f, 92);
            N("Sora - tent dancer", "Sora_ClubDancer_V2", dance, 10.2f, 0f, -35f, 180f, 93);
            N("Madison - tent guest", "Madison_ClubDancer_V1", chat, 3.9f, 0f, -26f, 270f, 94, true);
            log.Add($"crowd {root.childCount} ambient characters");
        }

        static void AddNpc(Transform parent, string name, string export, NpcActivity[] acts, Vector3 want, float yaw, int seed, bool phoneOptional = false)
        {
            var spot = CrowdSpot(want);
            if (spot == null) { log.Add("WARN no crowd spot near " + want + " for " + name); return; }
            string visualPath, pack;
            if (export == "Aubs" || export == "Jalen") { visualPath = CC4Survivors.RigPath(export); pack = CC4Survivors.PackName(export); }
            else { visualPath = NpcCastIntegration.VisualPath(export); pack = NpcCastIntegration.PackName(export); }
            var visual = AssetDatabase.LoadAssetAtPath<GameObject>(visualPath);
            if (!visual) { log.Add("WARN missing NPC visual " + visualPath); return; }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(spot.Value, Quaternion.Euler(0, yaw, 0));
            var npc = go.AddComponent<AmbientNpc>();
            npc.visualPrefab = visual; npc.motionPack = pack; npc.preserveMaterials = true; npc.activities = acts;
            npc.seed = seed; npc.segmentSeconds = 8f + seed % 5; npc.phoneOptional = phoneOptional;
        }

        /// <summary>The nearest floor (rings out to 3 m, within half a metre of the wanted height) where a person stands clear of
        /// every collider, 2 m from any door, hiding spot or spawn; null when there is none.</summary>
        static Vector3? CrowdSpot(Vector3 want)
        {
            Physics.SyncTransforms();
            var avoid = new List<Vector3>(reservedDoors);
            avoid.AddRange(guestSpawns); avoid.AddRange(hunterSpawns.Select(h => h.at));
            avoid.AddRange(Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).Select(h => h.transform.position));
            for (float r = 0f; r <= 3.01f; r += .25f)
                for (int i = 0; i < (r == 0f ? 1 : 16); i++)
                {
                    var c = want + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * r;
                    if (!Physics.Raycast(c + Vector3.up * 2.4f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    var feet = hit.point + Vector3.up * .03f;
                    if (Mathf.Abs(feet.y - want.y) > .5f || !GameplayPhysics.CanOccupy(feet, 1.8f, .45f, null)) continue;
                    if (avoid.Any(a => new Vector2(a.x - feet.x, a.z - feet.z).sqrMagnitude < 4f)) continue;
                    return feet;
                }
            return null;
        }
    }
}
#endif
