#if UNITY_EDITOR
using System.Linq;
using Flint.WorldBuilder;
using Flint.WorldBuilder.Editor;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Motion;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>Every pre-match scene as Flint sees it: valid, the right length, and asking only for what the game has.</summary>
    public sealed class MatchCutsceneTests
    {
        private static CutsceneScript Build(CutsceneStage stage, bool diddy) => CutsceneStoryboard.Build(stage, diddy, at => at.y);

        private static System.Collections.Generic.IEnumerable<(CutsceneStage stage, bool diddy)> Scenes()
        {
            foreach (var stage in CutsceneStages.All) { yield return (stage, false); yield return (stage, true); }
        }

        [Test]
        public void EverySceneIsAValidFlintSequenceThatFitsTheCountdown()
        {
            foreach (var (stage, diddy) in Scenes())
            {
                var script = Build(stage, diddy);
                string name = script.sequence.sequenceId;
                var report = FlintCinematicJson.Validate(script.sequence);
                Assert.IsTrue(report.passed, name + ": " + string.Join("; ", report.errors.Select(e => e.path + " " + e.detail)));
                Assert.That(script.Duration, Is.InRange(8f, MatchCutsceneRules.MaxSeconds), name + " is the length that was asked for and ends before the 3-2-1");
                Assert.IsTrue(script.sequence.skippable, name);
                Assert.Greater(script.sequence.shots.Count, 3, name);
                Object.DestroyImmediate(script.sequence);
            }
        }

        [Test]
        public void EveryObjectiveHasItsOwnShotInOrder()
        {
            foreach (var (stage, diddy) in Scenes())
            {
                var script = Build(stage, diddy);
                Assert.Less(0, script.stepShots[0]);
                Assert.Less(script.stepShots[0], script.stepShots[1], "in the order you'll do them");
                Assert.Less(script.stepShots[1], script.stepShots[2]);
                Assert.Less(script.stepShots[2], script.sequence.shots.Count - 1, "and the scene goes out on its own shot");
                Object.DestroyImmediate(script.sequence);
            }
        }

        [Test]
        public void EveryCueAsksForASoundAndAClipTheGameHas()
        {
            var known = new System.Collections.Generic.HashSet<string>
            {
                CutsceneStoryboard.AxeCue, CutsceneStoryboard.Flash, CutsceneStoryboard.Blood, CutsceneStoryboard.Collapse,
                CutsceneStoryboard.Smoke, CutsceneStoryboard.XRay, CutsceneStoryboard.Jolt, CutsceneStoryboard.Music,
            };
            var hunter = MotionPack.Load("Hunter");
            var guest = MotionPack.Load("CC4IceSpice");
            Assert.IsNotNull(hunter); Assert.IsNotNull(guest);
            foreach (var (stage, diddy) in Scenes())
            {
                var script = Build(stage, diddy);
                foreach (var cue in script.sequence.cues)
                {
                    if (cue.kind == FlintCinematicCueKind.Move) continue;
                    if (cue.value.StartsWith(CutsceneStoryboard.SfxPrefix))
                    {
                        Assert.IsTrue(System.Enum.TryParse<SoundCue>(cue.value.Substring(CutsceneStoryboard.SfxPrefix.Length), out _), cue.value);
                        Assert.Greater(cue.blendSeconds, 0f, cue.value + " has a volume");
                    }
                    else if (cue.value.StartsWith(CutsceneStoryboard.ClipPrefix))
                    {
                        string clip = cue.value.Substring(CutsceneStoryboard.ClipPrefix.Length);
                        var pack = cue.actorId.StartsWith(CutsceneStoryboard.Diddy + ".") ? hunter : guest;
                        Assert.IsNotNull(pack.Get(clip), clip + " is in the pack");
                    }
                    else Assert.IsTrue(known.Contains(cue.value), "unknown cue " + cue.value);
                }
                Object.DestroyImmediate(script.sequence);
            }
        }

        [Test]
        public void EveryAppearanceIsAnActorInACastRole()
        {
            foreach (var (stage, diddy) in Scenes())
            {
                var script = Build(stage, diddy);
                var roles = script.cast.Select(r => r.key).ToList();
                foreach (var a in script.appearances)
                {
                    Assert.Contains(a.role, roles, a.actorId);
                    Assert.IsNotNull(FlintCinematicEvaluation.FindActor(script.sequence, a.actorId), a.actorId);
                    Assert.That(a.shot, Is.InRange(0, script.sequence.shots.Count - 1));
                }
                Object.DestroyImmediate(script.sequence);
            }
        }

        [Test]
        public void TheCrowdAndTheVictimAreTheFictionalCastNotARealPersonsLikeness()
        {
            string[] fictional = { "MalikRetailStaff", "MalikShopper" };
            foreach (string role in new[] { CutsceneStoryboard.Victim, CutsceneStoryboard.FanA, CutsceneStoryboard.FanB, CutsceneStoryboard.GhostA, CutsceneStoryboard.GhostB })
                Assert.Contains(SurvivorCharacters.Key(CutsceneStoryboard.LookFor(role, 3)), fictional, role);
            Assert.AreEqual(3, CutsceneStoryboard.LookFor(CutsceneStoryboard.Hero, 3), "the hero is the player's own character");
        }

        [Test]
        public void TheBriefingScreenStepsAsideOnlyWhereThereIsAScene()
        {
            foreach (var stage in CutsceneStages.All) Assert.IsNotNull(CutsceneStages.For(stage.scene));
            Assert.IsNull(CutsceneStages.For("Mansion"), "the old outlast mode has no evidence to show: it keeps the briefing");
            Assert.IsNull(CutsceneStages.For("NetworkTest"));
        }

        [Test]
        public void EveryMapInTheRotationThatPlaysForEvidenceHasAScene()
        {
            foreach (var scene in SoloRules.Maps)
                if (MapLandmarks.For(scene) != null) Assert.IsNotNull(CutsceneStages.For(scene), scene + " plays the evidence game, so it needs its scene");
        }
    }

    /// <summary>Saves a scene as a Flint sequence asset, so it can be scrubbed in Flint's Cinematic Director window.</summary>
    public static class MatchCutsceneFlintExport
    {
        private const string Folder = "Assets/FlintGenerated/Cinematics";

        [MenuItem("Tools/Project Hollywood/Export Pre-match Scenes To Flint")]
        public static void ExportOpenScene()
        {
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            var stage = CutsceneStages.For(scene);
            if (stage == null) { EditorUtility.DisplayDialog("Pre-match scenes", "Open a map with a scene first: " + string.Join(", ", CutsceneStages.All.Select(s => s.scene)), "OK"); return; }
            if (!AssetDatabase.IsValidFolder("Assets/FlintGenerated")) AssetDatabase.CreateFolder("Assets", "FlintGenerated");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/FlintGenerated", "Cinematics");
            foreach (bool diddy in new[] { false, true })
            {
                var script = CutsceneStoryboard.Build(stage, diddy, Ground);
                script.sequence.hideFlags = HideFlags.None;
                AssetDatabase.CreateAsset(script.sequence, $"{Folder}/{script.sequence.sequenceId}.asset");
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"Exported {scene}'s pre-match scenes to {Folder}. Open them in Tools > Flint > Cinematic Director. The game builds its own at run time, so these are for looking at.");
        }

        private static float Ground(Vector3 at)
        {
            var from = new Vector3(at.x, at.y + 1.7f, at.z);
            return Physics.Raycast(from, Vector3.down, out var hit, 9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.point.y : at.y;
        }
    }
}
#endif
