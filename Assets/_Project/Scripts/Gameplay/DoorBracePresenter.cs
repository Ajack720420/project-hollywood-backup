using System.Collections.Generic;
using ProjectHollywood.Interaction;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A chair wedged under the handle of every braced house door (DoorInteractable.Braced), on the inside, on every
    /// peer. It shudders as Diddy kicks and is gone once the door gives. Built from boxes in the door's own wood; no
    /// collision (the door itself does the blocking). Presentation only.
    /// </summary>
    public sealed class DoorBracePresenter : MonoBehaviour
    {
        private sealed class Wedge { public DoorInteractable door; public GameObject chair; public int kicks; public float kickedAt = -10f; public Vector3 rest; public Quaternion restRotation; }

        private readonly List<Wedge> _wedges = new List<Wedge>();
        private float _scanAt;
        private Material _wood;

        private void Update()
        {
            if (Time.time >= _scanAt) { _scanAt = Time.time + 2f; Scan(); }
            foreach (var w in _wedges)
            {
                if (w.door == null) continue;
                bool braced = w.door.Braced;
                if (braced && w.chair == null) Build(w);
                if (w.chair == null) continue;
                if (w.chair.activeSelf != braced) { w.chair.SetActive(braced); w.kicks = w.door.BraceKicks.Value; }
                if (!braced) continue;
                if (w.door.BraceKicks.Value != w.kicks) { w.kicks = w.door.BraceKicks.Value; w.kickedAt = Time.time; }
                // A kick jolts the chair; it settles back in a quarter of a second.
                float jolt = Mathf.Clamp01(1f - (Time.time - w.kickedAt) / .25f);
                w.chair.transform.SetPositionAndRotation(w.rest + Random.insideUnitSphere * .025f * jolt,
                    w.restRotation * Quaternion.Euler(Random.Range(-4f, 4f) * jolt, 0f, Random.Range(-4f, 4f) * jolt));
            }
        }

        // The block houses' outside doors (found again now and then: doors spawn with the match).
        private void Scan()
        {
            foreach (var door in FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None))
            {
                if (!door.IsSpawned || door.OutsideHouse == null || door.hingePivot == null) continue;
                bool known = false;
                foreach (var w in _wedges) if (w.door == door) { known = true; break; }
                if (!known) _wedges.Add(new Wedge { door = door });
            }
        }

        private void Build(Wedge w)
        {
            var door = w.door;
            Vector3 normal = door.TraversalNormal; normal.y = 0f; normal.Normalize();
            var house = door.OutsideHouse;
            Vector3 inward = normal * Mathf.Sign(Vector3.Dot(house.walls.center - door.TraversalCenter, normal));
            Vector3 latch = door.TraversalCenter - door.hingePivot.position; latch.y = 0f;
            Vector3 handle = door.TraversalCenter + (latch.sqrMagnitude > .01f ? latch.normalized * .3f : Vector3.zero);
            Vector3 floorAbove = handle + inward * .55f + Vector3.up * .6f;
            float floorY = StaticScenery.Raycast(floorAbove, Vector3.down, 2.5f, out var hit) ? hit.point.y : door.TraversalCenter.y - 1f;
            w.rest = new Vector3(handle.x, floorY, handle.z) + inward * .48f;
            // Facing into the room, tipped back so the top rail sits under the handle.
            w.restRotation = Quaternion.LookRotation(inward) * Quaternion.Euler(-24f, 0f, 0f);
            w.chair = MakeChair(Wood(door));
            w.chair.transform.SetParent(transform, false);
            w.chair.transform.SetPositionAndRotation(w.rest, w.restRotation);
        }

        private Material Wood(DoorInteractable door)
        {
            if (_wood != null) return _wood;
            foreach (var r in door.hingePivot.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.name.IndexOf("Wood", System.StringComparison.OrdinalIgnoreCase) >= 0) return _wood = m;
            foreach (var r in door.hingePivot.GetComponentsInChildren<Renderer>(true))
                if (r.sharedMaterial != null) return _wood = r.sharedMaterial;
            return null;
        }

        // A plain kitchen chair: seat, four legs and a two-rail back, about 0.9 m tall.
        private static GameObject MakeChair(Material material)
        {
            var root = new GameObject("Brace chair") { layer = 2 };
            void Part(string name, Vector3 centre, Vector3 size)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                part.name = name; part.layer = 2;
                Object.Destroy(part.GetComponent<Collider>());
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = centre; part.transform.localScale = size;
                var renderer = part.GetComponent<MeshRenderer>();
                if (material != null) renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            Part("Seat", new Vector3(0f, .46f, 0f), new Vector3(.44f, .045f, .42f));
            foreach (float x in new[] { -.19f, .19f })
            {
                Part("Front leg", new Vector3(x, .225f, .18f), new Vector3(.04f, .45f, .04f));
                Part("Back leg", new Vector3(x, .45f, -.19f), new Vector3(.045f, .9f, .045f));
            }
            Part("Back rail", new Vector3(0f, .84f, -.19f), new Vector3(.42f, .09f, .035f));
            Part("Back rail", new Vector3(0f, .64f, -.19f), new Vector3(.42f, .05f, .03f));
            return root;
        }
    }
}
