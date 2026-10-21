#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Motion;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    // Verifies the shipped baked motion packs: complete, finite, and bindable to the real rig prefabs.
    public sealed class MotionPackTests
    {
        private static readonly string[] RequiredClips =
        {
            "idle", "idle_crouch", "idle_injured", "idle_drunk", "idle_stun",
            "walk_f", "run_f", "run_b", "run_l", "run_r", "run_fa", "run_fb", "run_ba", "run_bb", "sprint_f",
            "crouch_f", "crouch_b", "crouch_l", "crouch_r", "injured_run", "injured_walk", "drunk_walk",
            "jump", "air", "land", "vault", "oil_slide", "hit_a", "hit_b", "hit_c", "hit_d",
            "death_back", "death_fwd", "death_left", "death_right", "bat_swing", "throw", "fire",
            "interact_door", "interact_pickup", "interact_heal", "interact_shout", "interact_phone",
            // Animation mechanics (MechanicsRules): oil footing, emotes, seats, store props, dodges, reactions, ambient staff.
            "oil_slip", "oil_stumble_back", "oil_get_up",
            "emote_silly_dance", "emote_chicken", "emote_point", "emote_clap", "emote_shrug", "emote_taunt", "emote_cheer", "emote_victory",
            "seat_enter", "seat_idle", "seat_exit", "seat_drink",
            "store_carry", "store_push_enter", "store_push_loop", "store_push_exit", "store_search_high", "store_search_pockets",
            "dodge_forward", "dodge_left", "dodge_right", "react_fear", "react_disappointed", "ambient_talk", "ambient_seated_talk", "ambient_phone",
        };

        private static MotionPack Load(string rig)
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Resources/Motion/" + rig + "Pack.bytes");
            Assert.IsNotNull(asset, rig + " motion pack is missing; run Tools > Project Hollywood > Bake Motion Packs");
            return MotionPack.FromBytes(asset.bytes);
        }

        [TestCase("Hunter")]
        [TestCase("Survivor")]
        public void Pack_ContainsEveryRequiredClip(string rig)
        {
            var pack = Load(rig);
            Assert.AreEqual(rig, pack.rig);
            foreach (var key in RequiredClips) Assert.IsNotNull(pack.Get(key), rig + " pack lacks clip '" + key + "'");
        }

        [TestCase("Hunter")]
        [TestCase("Survivor")]
        public void Pack_DataIsFiniteAndNormalised(string rig)
        {
            var pack = Load(rig);
            foreach (var clip in pack.clips.Values)
            {
                Assert.Greater(clip.frames, 1, clip.key); Assert.Greater(clip.duration, 0.1f, clip.key); Assert.Greater(clip.fps, 5, clip.key);
                Assert.AreEqual(pack.bones.Length, clip.rotations.Length, clip.key);
                foreach (var track in clip.rotations)
                {
                    Assert.AreEqual(clip.frames, track.Length, clip.key);
                    foreach (var q in track)
                    {
                        Assert.IsFalse(float.IsNaN(q.x + q.y + q.z + q.w), clip.key + " has NaN rotation");
                        Assert.AreEqual(1f, Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w), 0.01f, clip.key + " rotation not normalised");
                    }
                }
                foreach (var p in clip.pelvis)
                {
                    Assert.IsFalse(float.IsNaN(p.x + p.y + p.z) || p.magnitude > 5, clip.key + " pelvis position out of range");
                }
            }
        }

        [TestCase("Hunter")]
        [TestCase("Survivor")]
        public void LoopingClips_WrapWithoutAPop(string rig)
        {
            var pack = Load(rig);
            foreach (var clip in pack.clips.Values.Where(c => c.loop))
            {
                float worst = 0;
                for (int b = 0; b < clip.rotations.Length; b++)
                    worst = Mathf.Max(worst, Quaternion.Angle(clip.rotations[b][clip.frames - 1], clip.rotations[b][0]));
                // Consecutive-frame spacing at 30fps is the natural scale; a wrap must not exceed a plain frame step by much.
                float step = 0;
                for (int b = 0; b < clip.rotations.Length; b++)
                    for (int f = 1; f < clip.frames; f++) step = Mathf.Max(step, Quaternion.Angle(clip.rotations[b][f - 1], clip.rotations[b][f]));
                Assert.LessOrEqual(worst, step * 1.5f + 5f, $"{rig}/{clip.key} loop seam {worst:F1} deg vs max frame step {step:F1} deg");
            }
        }

        [TestCase("Hunter", "Assets/_Project/Prefabs/HunterVisual.prefab")]
        [TestCase("Survivor", "Assets/_Project/Prefabs/SurvivorVisual.prefab")]
        public void Pack_BindsToTheShippedRigAndStandsUpright(string rig, string prefab)
        {
            var pack = Load(rig);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab));
            try
            {
                var binding = MotionRigBinding.Bind(instance, pack);
                Assert.IsNotNull(binding, "Pack bones do not all exist on " + prefab);
                Assert.IsTrue(binding.upperBody.Count(u => u) > 20, "Upper-body mask should cover the arms, head and spine");
                binding.ApplyClip(pack.Get("idle"), 0);
                var byName = instance.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
                float headHeight = byName["head"].position.y - byName["pelvis"].position.y;
                Assert.Greater(headHeight, 0.45f, "Head should be well above the pelvis in the idle pose");
                Assert.Less(byName["foot_l"].position.y, byName["pelvis"].position.y - 0.5f, "Feet should be well below the pelvis in the idle pose");
                // A death pose must be clearly different from standing.
                binding.ApplyClip(pack.Get("death_back"), pack.Get("death_back").duration - 0.05f);
                Assert.Less(byName["head"].position.y - byName["pelvis"].position.y, headHeight * 0.7f, "Death pose should have the body collapsed");
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void InteractionTimeline_HasADurationForEveryKind()
        {
            foreach (ProjectHollywood.Gameplay.InteractionKind kind in System.Enum.GetValues(typeof(ProjectHollywood.Gameplay.InteractionKind)))
            {
                float duration = ProjectHollywood.Gameplay.InteractionTimeline.DurationOf(kind);
                if (kind == ProjectHollywood.Gameplay.InteractionKind.None) Assert.AreEqual(0, duration);
                else Assert.Greater(duration, 0.3f, kind.ToString());
            }
        }

        [Test]
        public void Sampling_WrapsLoopsAndClampsOneShots()
        {
            var pack = Load("Survivor");
            var rot = new Quaternion[pack.bones.Length];
            var loop = pack.Get("run_f");
            pack.Sample(loop, 0, rot, out var a); pack.Sample(loop, loop.duration, rot, out var b);
            Assert.AreEqual(a.y, b.y, 0.02f, "A loop sampled one period later returns to the same pose");
            var once = pack.Get("vault");
            pack.Sample(once, once.duration * 3, rot, out var end); pack.Sample(once, once.duration, rot, out var end2);
            Assert.AreEqual(end2.y, end.y, 0.0001f, "One-shot clips hold their final frame");
        }
    }
}
#endif
