using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Imports the animation FBXs in Assets/CharacterCreator/Motion as Humanoid clips, so they play on every creator character: Unity's own
    /// Humanoid retargeting moves a clip between skeletons (our bones are exactly HumanBodyBones names, the clips come from the Unreal
    /// mannequin skeleton: pelvis, spine_01..05, thigh_l ...). No baked copies: the clip stays the source's, the avatar does the retargeting.
    ///
    /// The clips are in place (the root does not travel), so the whole body motion, sway and bob included, is baked into the pose and the
    /// preview moves the ground instead (MotionPreview). The folder is gitignored: they are Mixamo clips copied from the Project Hollywood
    /// library (C:\Users\aubre\Downloads\ProjectHollywood (1)\...\Animation\Source), not ours to redistribute.
    /// </summary>
    public class MotionImportPostprocessor : AssetPostprocessor
    {
        public const string Folder = "Assets/CharacterCreator/Motion/";

        /// <summary>The Unreal mannequin's bones for each Humanoid bone (left and right filled in by <see cref="Map"/>). Twist bones, IK
        /// bones, the metacarpals, neck_02 and spine_04/05 are not part of the Humanoid (these clips never move spine_04/05 or neck_02: checked
        /// with Blender). Unity's own auto-mapping gets the hips wrong: it takes the static `root` bone above the pelvis, so the pelvis's
        /// sway and bob (9-23 degrees of rotation in the jog and sprint) are lost. The fingers here use the three curling joints
        /// (01..03), where the auto-mapping takes the metacarpal and drops the fingertip.</summary>
        static readonly (string human, string bone)[] Center =
        {
            ("Hips", "pelvis"), ("Spine", "spine_01"), ("Chest", "spine_02"), ("UpperChest", "spine_03"), ("Neck", "neck_01"), ("Head", "head"),
        };

        static readonly (string human, string bone)[] Sided =
        {
            ("{0}Shoulder", "clavicle_{1}"), ("{0}UpperArm", "upperarm_{1}"), ("{0}LowerArm", "lowerarm_{1}"), ("{0}Hand", "hand_{1}"),
            ("{0}UpperLeg", "thigh_{1}"), ("{0}LowerLeg", "calf_{1}"), ("{0}Foot", "foot_{1}"), ("{0}Toes", "ball_{1}"),
            ("{0} Thumb Proximal", "thumb_01_{1}"), ("{0} Thumb Intermediate", "thumb_02_{1}"), ("{0} Thumb Distal", "thumb_03_{1}"),
            ("{0} Index Proximal", "index_01_{1}"), ("{0} Index Intermediate", "index_02_{1}"), ("{0} Index Distal", "index_03_{1}"),
            ("{0} Middle Proximal", "middle_01_{1}"), ("{0} Middle Intermediate", "middle_02_{1}"), ("{0} Middle Distal", "middle_03_{1}"),
            ("{0} Ring Proximal", "ring_01_{1}"), ("{0} Ring Intermediate", "ring_02_{1}"), ("{0} Ring Distal", "ring_03_{1}"),
            ("{0} Little Proximal", "pinky_01_{1}"), ("{0} Little Intermediate", "pinky_02_{1}"), ("{0} Little Distal", "pinky_03_{1}"),
        };

        /// <summary>Humanoid bone name -> skeleton bone name for the mannequin.</summary>
        public static Dictionary<string, string> Map()
        {
            var map = new Dictionary<string, string>();
            foreach (var (h, b) in Center) map[h] = b;
            foreach (var (h, b) in Sided)
            {
                map[string.Format(h, "Left")] = string.Format(b.Replace("{1}", "{0}"), "l");
                map[string.Format(h, "Right")] = string.Format(b.Replace("{1}", "{0}"), "r");
            }
            return map;
        }

        static bool Ours(string path) => path.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) && path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        void OnPreprocessModel()
        {
            if (!Ours(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Human;
            mi.importAnimation = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importBlendShapes = false;
            mi.importCameras = false;
            mi.importLights = false;
            if (assetPath.Contains("_auto_probe"))
            {
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                return;     // (the probe keeps Unity's own mapping, to compare with ours)
            }
            bool isTpose = System.IO.Path.GetFileNameWithoutExtension(assetPath).Equals("tpose", System.StringComparison.OrdinalIgnoreCase);
            string tposePath = Folder + "tpose.fbx";
            UnityEngine.Avatar tposeAvatar = !isTpose && File.Exists(tposePath)
                ? AssetDatabase.LoadAllAssetsAtPath(tposePath).OfType<UnityEngine.Avatar>().FirstOrDefault()
                : null;
            if (!isTpose && tposeAvatar != null)
            {
                // Always copy the neutral T-pose avatar so running clips do not bake frame-0 lean/fist into 0-muscle rest space.
                mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                mi.sourceAvatar = tposeAvatar;
                return;
            }
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.sourceAvatar = null;
            // the mapping: what the importer worked out on its own (every bone of the skeleton, in the pose of the file) with our names on top
            var hd = mi.humanDescription;
            if (hd.skeleton != null && hd.skeleton.Length > 0)
            {
                var names = new HashSet<string>(hd.skeleton.Select(s => s.name));
                var map = Map();
                hd.human = map.Where(kv => names.Contains(kv.Value))
                    .Select(kv => new HumanBone { humanName = kv.Key, boneName = kv.Value, limit = new HumanLimit { useDefaultValues = true } }).ToArray();
                mi.humanDescription = hd;
                mi.autoGenerateAvatarMappingIfUnspecified = false;
            }
            else
            {
                mi.autoGenerateAvatarMappingIfUnspecified = true;
            }
        }

        void OnPreprocessAnimation()
        {
            if (!Ours(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            for (int i = 0; i < clips.Length; i++)
            {
                var c = clips[i];
                c.name = clips.Length == 1 ? name : name + "_" + i;
                bool loops = name != "tpose";
                c.loopTime = loops;
                c.loopPose = loops;
                // in place: the forward travel of the pelvis is root motion (the preview does not apply it: the ground moves instead); its bob
                // (height) and its turns stay in the pose. Baking the travel into the pose too made the body surge ahead and snap back every cycle.
                c.lockRootRotation = true;
                c.lockRootHeightY = true;
                c.lockRootPositionXZ = false;
                c.keepOriginalOrientation = true;
                c.keepOriginalPositionY = true;
                c.keepOriginalPositionXZ = true;
                clips[i] = c;
            }
            mi.clipAnimations = clips;
        }

        /// <summary>Menu / batch: what Unity's own auto-mapping picks for the mannequin (the copy _auto_probe.fbx), and which of our names it lacks.</summary>
        public static void ProbeAutoMapping()
        {
            AssetDatabase.ImportAsset(Folder + "_auto_probe.fbx", ImportAssetOptions.ForceUpdate);
            var mi = (ModelImporter)AssetImporter.GetAtPath(Folder + "_auto_probe.fbx");
            var ours = Map();
            foreach (var h in mi.humanDescription.human)
                Debug.Log($"[Motion] auto: {h.humanName,-26} = {h.boneName,-22} (ours: {(ours.TryGetValue(h.humanName, out var b) ? b : "-")})");
            Debug.Log($"[Motion] auto mapping has {mi.humanDescription.human.Length} bones, ours {ours.Count}; our names not in Unity's list: " +
                      string.Join(", ", ours.Keys.Where(k => !UnityEngine.HumanTrait.BoneName.Contains(k))));
            AssetDatabase.DeleteAsset(Folder + "_auto_probe.fbx");
            UnityEditor.EditorApplication.Exit(0);
        }

        /// <summary>The clip of an imported motion FBX (by file name), or null.</summary>
        public static AnimationClip Clip(string key)
        {
            string path = Folder + key + ".fbx";
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        }

        /// <summary>The Humanoid avatar made from a motion FBX.</summary>
        public static Avatar AvatarOf(string key) =>
            AssetDatabase.LoadAllAssetsAtPath(Folder + key + ".fbx").OfType<Avatar>().FirstOrDefault();

        /// <summary>Menu / batch: reimport every motion FBX with the settings above and say whether each one became a valid Humanoid.</summary>
        [MenuItem("Slop Creator/Reimport Motion Clips")]
        public static void ReimportAll()
        {
            if (!Directory.Exists(Folder.TrimEnd('/'))) return;
            // Import tpose.fbx first (twice if its skeleton/human map wasn't populated on pass 1) so other clips copy it.
            string tposePath = Folder + "tpose.fbx";
            if (File.Exists(tposePath))
            {
                AssetDatabase.ImportAsset(tposePath, ImportAssetOptions.ForceUpdate);
                var tposeMi = AssetImporter.GetAtPath(tposePath) as ModelImporter;
                if (tposeMi != null && (tposeMi.humanDescription.skeleton == null || tposeMi.humanDescription.skeleton.Length == 0 ||
                    tposeMi.humanDescription.human == null || tposeMi.humanDescription.human.Length < 48))
                {
                    AssetDatabase.ImportAsset(tposePath, ImportAssetOptions.ForceUpdate);
                }
            }
            foreach (var f in Directory.GetFiles(Folder.TrimEnd('/'), "*.fbx"))
            {
                string path = f.Replace('\\', '/');
                if (path.Equals(tposePath, System.StringComparison.OrdinalIgnoreCase)) continue;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            foreach (var f in Directory.GetFiles(Folder.TrimEnd('/'), "*.fbx"))
            {
                string key = Path.GetFileNameWithoutExtension(f);
                var avatar = AvatarOf(key);
                var clip = Clip(key);
                Debug.Log($"[Motion] {key}: avatar {(avatar == null ? "none" : avatar.isHuman ? "human, valid" : "NOT human")}, " +
                          $"clip {(clip == null ? "none" : $"{clip.length:0.00} s, {clip.frameRate:0} fps, loops {clip.isLooping}, humanMotion {clip.isHumanMotion}")}");
            }
        }
    }
}
