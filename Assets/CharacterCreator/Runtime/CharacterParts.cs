using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Attaches skinned parts (hair now, clothing later) to a character by re-binding their bones by
    /// name to the character's own skeleton. Every part is exported from the same skeleton, so the
    /// bind poses match and nothing floats, clips or detaches (the CC4 problem).
    /// Parts are children named "&lt;slot&gt;:&lt;mesh&gt;". The slot table is not serialized, so parts attached
    /// before a reload (saved in a scene, or attached in the editor before Play) are found again by that name.
    /// </summary>
    [DisallowMultipleComponent]
    public class CharacterParts : MonoBehaviour
    {
        readonly Dictionary<string, List<SkinnedMeshRenderer>> _slots = new();
        Dictionary<string, Transform> _bones;

        Dictionary<string, Transform> Bones()
        {
            if (_bones != null && _bones.Count > 0 && _bones.Values.All(b => b != null)) return _bones;
            var armature = transform.Find("Armature");
            var root = armature != null ? armature : transform;
            _bones = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (!_bones.ContainsKey(t.name)) _bones[t.name] = t;
            return _bones;
        }

        public IReadOnlyList<SkinnedMeshRenderer> Get(string slot)
        {
            if (_slots.TryGetValue(slot, out var list)) return list;
            // adopt parts attached before a reload
            var found = SlotChildren(slot).Select(t => t.GetComponent<SkinnedMeshRenderer>()).ToList();
            if (found.Count == 0) return Array.Empty<SkinnedMeshRenderer>();
            _slots[slot] = found;
            return found;
        }

        /// <summary>Attach every SkinnedMeshRenderer of <paramref name="source"/> (a model or prefab) to this character.
        /// <paramref name="meshOf"/>: another mesh for a renderer (made for this part, it goes with it), null to leave it out.</summary>
        public List<SkinnedMeshRenderer> Attach(string slot, GameObject source, Func<SkinnedMeshRenderer, Mesh> meshOf = null)
        {
            FarShapes.RestoreAll(gameObject); // far copies off: this reads and copies the renderers' own meshes (FarShapes)
            RemoveParts(slot);
            var bones = Bones();
            var list = new List<SkinnedMeshRenderer>();
            foreach (var src in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var own = meshOf?.Invoke(src);
                if (meshOf != null && own == null) continue;
                var go = new GameObject($"{slot}:{src.name}");
                go.transform.SetParent(transform, false);
                var smr = go.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = own != null ? own : src.sharedMesh;
                if (own != null) go.AddComponent<OwnedMesh>().mesh = own;
                smr.sharedMaterials = src.sharedMaterials;
                var missing = new List<string>();
                smr.bones = src.bones.Select(b =>
                {
                    if (b != null && bones.TryGetValue(b.name, out var t)) return t;
                    missing.Add(b != null ? b.name : "null");
                    return null;
                }).ToArray();
                if (missing.Count > 0) Debug.LogWarning($"[CharacterParts] {slot}: bones not found on {name}: {string.Join(", ", missing)}");
                Transform rootBone = null;
                if (src.rootBone != null) bones.TryGetValue(src.rootBone.name, out rootBone);
                smr.rootBone = rootBone != null ? rootBone : (bones.TryGetValue("Hips", out var hips) ? hips : transform);
                smr.localBounds = src.localBounds;
                BindBounds(smr, own != null);
                smr.quality = src.quality;
                smr.updateWhenOffscreen = false;
                list.Add(smr);
            }
            _slots[slot] = list;
            if (TryGetComponent<PersonalFace>(out var personal)) personal.Adopt(list); // moves with the person's own face too
            var shapes = GetComponent<CharacterBlendshapes>();
            if (shapes != null) shapes.Build(true); // parts follow the same face/body sliders
            return list;
        }

        /// <summary>Keep frustum-culling bounds anchored to the part itself. A small limb or head piece (watch on a T-posed wrist,
        /// earrings, glasses, hat) imported with Hips as its rootBone keeps its T-pose bounds up at shoulder height when the arm lowers,
        /// so close-up cameras cull it. Re-rooting to its dominant bone with bind-pose bounds moves the box with the limb at zero cost.</summary>
        static void BindBounds(SkinnedMeshRenderer smr, bool expanded)
        {
            var mesh = smr.sharedMesh;
            if (mesh != null && mesh.isReadable && smr.bones != null && smr.bones.Length > 0)
            {
                var bw = mesh.boneWeights;
                var binds = mesh.bindposes;
                if (bw.Length > 0 && binds.Length == smr.bones.Length)
                {
                    var totals = new float[smr.bones.Length];
                    float sum = 0f;
                    foreach (var w in bw)
                    {
                        if (w.weight0 > 0f && w.boneIndex0 < totals.Length) { totals[w.boneIndex0] += w.weight0; sum += w.weight0; }
                        if (w.weight1 > 0f && w.boneIndex1 < totals.Length) { totals[w.boneIndex1] += w.weight1; sum += w.weight1; }
                        if (w.weight2 > 0f && w.boneIndex2 < totals.Length) { totals[w.boneIndex2] += w.weight2; sum += w.weight2; }
                        if (w.weight3 > 0f && w.boneIndex3 < totals.Length) { totals[w.boneIndex3] += w.weight3; sum += w.weight3; }
                    }
                    int dom = -1;
                    float best = 0f;
                    for (int i = 0; i < totals.Length; i++)
                        if (smr.bones[i] != null && totals[i] > best) { best = totals[i]; dom = i; }
                    if (dom >= 0 && sum > 0f && best / sum >= 0.70f)
                    {
                        var verts = mesh.vertices;
                        if (verts.Length > 0)
                        {
                            var m = binds[dom];
                            var b = new Bounds(m.MultiplyPoint3x4(verts[0]), Vector3.zero);
                            for (int i = 1; i < verts.Length; i++) b.Encapsulate(m.MultiplyPoint3x4(verts[i]));
                            b.Expand(expanded ? Mathf.Max(0.12f, b.size.magnitude * 0.5f) : 0.08f);
                            smr.rootBone = smr.bones[dom];
                            smr.localBounds = b;
                            // then a cube round that bone that holds it in any pose AND with every shape on (PartBounds): the bind-pose box
                            // above is the fallback only. Lashes, brows and earrings follow the face sliders and the personal face, and the
                            // face shapes carry them past it (lashes 2.4 cm out on a preset's face, AnimationReadyTests, 2026-12-08)
                            PartBounds.Fit(smr, expanded ? PartBounds.Margin + 0.06f : PartBounds.Margin);
                            return;
                        }
                    }
                }
            }
            // Anything else (shoes, the beard shell, chains, hair, clothes, gloves, rings on both hands): a cube round its root that
            // holds it in any pose its bones can take (PartBounds, 2026-12-08). The T-pose box let a crouch put the shoes 82 cm outside
            // it and a reach the beard shell 39 (work/anim_ready/probe/probe.txt); the rest is the old way, for meshes it can't read.
            float margin = expanded ? PartBounds.Margin + 0.06f : PartBounds.Margin;
            if (PartBounds.Fit(smr, margin)) return;
            var lb = smr.localBounds;
            // A piece that reaches out along the T-posed arms (gloves, rings on both hands, sleeves) moves its parts a metre away from
            // that box once the arms come down: give it the body's whole reach around its root (2026-11-27: gloves were culled).
            if (lb.extents.magnitude > 0.5f)
            {
                smr.localBounds = new Bounds(Vector3.zero, new Vector3(2.4f, 2.4f, 2.4f));
                return;
            }
            lb.Expand(expanded ? lb.size * 0.5f : new Vector3(0.12f, 0.12f, 0.12f));
            smr.localBounds = lb;
        }

        public void Remove(string slot)
        {
            if (!RemoveParts(slot)) return;
            var shapes = GetComponent<CharacterBlendshapes>();
            if (shapes != null) shapes.Build(true);
        }

        bool RemoveParts(string slot)
        {
            bool removed = false;
            // the person's own face lets go of these parts' copies now (play mode destroys the parts only at the end of the frame)
            if (TryGetComponent<PersonalFace>(out var personal))
            {
                var gone = new List<SkinnedMeshRenderer>();
                if (_slots.TryGetValue(slot, out var parts)) gone.AddRange(parts.Where(p => p != null));
                foreach (var t in SlotChildren(slot)) gone.AddRange(t.GetComponentsInChildren<SkinnedMeshRenderer>(true));
                if (gone.Count > 0) personal.Forget(gone);
            }
            if (_slots.TryGetValue(slot, out var list))
            {
                foreach (var smr in list)
                    if (smr != null)
                    {
                        Discard(smr.gameObject);
                        removed = true;
                    }
                _slots.Remove(slot);
            }
            foreach (var t in SlotChildren(slot).ToList())
            {
                Discard(t.gameObject);
                removed = true;
            }
            return removed;
        }

        IEnumerable<Transform> SlotChildren(string slot)
        {
            string prefix = slot + ":";
            for (int i = 0; i < transform.childCount; i++)
            {
                var child = transform.GetChild(i);
                if (child.name.StartsWith(prefix, StringComparison.Ordinal) && child.GetComponent<SkinnedMeshRenderer>() != null)
                    yield return child;
            }
        }

        static void Discard(GameObject go)
        {
            if (Application.isPlaying)
            {
                // Destroy waits for the end of the frame: take it out of the character now, so renderer scans
                // (blendshapes, appearance) done this frame never see the old part
                go.SetActive(false);
                go.transform.SetParent(null, false);
                Destroy(go);
            }
            else DestroyImmediate(go);
        }
    }
}
