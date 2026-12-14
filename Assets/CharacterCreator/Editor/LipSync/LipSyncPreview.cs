using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SlopCreator.Characters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SlopCreator.LipSync.Editor
{
    /// <summary>
    /// "Slop Creator/Lip Sync/Preview Newest Line": opens a new (unsaved) scene with the line's character
    /// (preset recipe applied, arms relaxed), a close-up camera on the face, and enters Play mode so the
    /// line plays with its audio. Nothing is saved to disk.
    /// </summary>
    public static class LipSyncPreview
    {
        const string CharactersRoot = "Assets/CharacterCreator/Characters/";
        const string PresetsDir = "Assets/CharacterCreator/Presets";

        [MenuItem("Slop Creator/Lip Sync/Preview Newest Line", priority = 201)]
        public static void PreviewNewest()
        {
            var newest = LipSyncImporter.AllJson().OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            LipSyncClip clip = null;
            if (newest != null)
            {
                var asset = newest.Substring(0, newest.Length - LipSyncImporter.JsonSuffix.Length) + ".asset";
                clip = AssetDatabase.LoadAssetAtPath<LipSyncClip>(asset);
                if (!clip) clip = LipSyncImporter.Build(newest);
            }
            if (!clip)
            {
                EditorUtility.DisplayDialog("Lip Sync", "No lip sync lines found under " + LipSyncImporter.Root +
                    "\n\nRun:\ntools\\.venv\\Scripts\\python.exe tools\\lipsync\\lipsync.py <audio> --character <Name>", "OK");
                return;
            }
            Preview(clip);
        }

        public static void Preview(LipSyncClip clip)
        {
            if (!clip) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // already playing: just play it on the preview character if there is one
                var existing = UnityEngine.Object.FindAnyObjectByType<LipSyncPlayer>();
                if (existing) existing.Play(clip);
                else Debug.LogWarning("[LipSync] stop Play mode first to open a preview scene");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var clipPath = AssetDatabase.GetAssetPath(clip);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            // a Single new scene unloads unused assets: load everything again after it
            clip = AssetDatabase.LoadAssetAtPath<LipSyncClip>(clipPath);
            var body = string.IsNullOrEmpty(clip.bodyType) ? "Male" : clip.bodyType;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{CharactersRoot}{body}/{body}_Character.prefab");
            if (!prefab)
            {
                EditorUtility.DisplayDialog("Lip Sync", $"No {body} character prefab yet. Build the characters first " +
                    "(tools\\build_characters.ps1).", "OK");
                return;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.name = $"{clip.character} (lip sync preview)";
            var recipe = FindRecipe(clip.character);
            if (recipe != null)
            {
                var hair = AssetDatabase.LoadAssetAtPath<HairLibrary>(CharactersRoot + "HairLibrary.asset");
                CharacterRecipeApplier.Apply(go, recipe, hair);
            }
            RelaxArms(go);
            var player = go.AddComponent<LipSyncPlayer>();
            player.clip = clip;
            player.playOnStart = true;
            player.loop = true;
            FrameFace(go);
            Selection.activeObject = go;
            EditorApplication.EnterPlaymode();
        }

        static void FrameFace(GameObject go)
        {
            var anim = go.GetComponent<Animator>();
            var head = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            var target = (head ? head.position : go.transform.position + Vector3.up * 1.6f) + Vector3.up * 0.06f;
            var cam = UnityEngine.Object.FindAnyObjectByType<Camera>();
            if (cam)
            {
                cam.transform.position = target + go.transform.forward * 0.75f + go.transform.right * 0.12f;
                cam.transform.LookAt(target);
                cam.fieldOfView = 24f;
                cam.nearClipPlane = 0.02f;
            }
            var sun = UnityEngine.Object.FindAnyObjectByType<Light>();
            if (sun) sun.transform.rotation = Quaternion.LookRotation(-go.transform.forward + Vector3.down * 0.45f + go.transform.right * 0.35f);
        }

        /// <summary>Arms down at the sides (Humanoid muscles), like the creator: the T-pose reads wrong in face shots.</summary>
        public static void RelaxArms(GameObject go)
        {
            var anim = go.GetComponent<Animator>();
            if (!anim || !anim.avatar || !anim.avatar.isHuman) return;
            var keepPos = go.transform.position;
            var keepScale = go.transform.localScale;
            var handler = new HumanPoseHandler(anim.avatar, go.transform);
            var pose = new HumanPose();
            handler.GetHumanPose(ref pose);
            var names = HumanTrait.MuscleName;
            for (int i = 0; i < pose.muscles.Length && i < names.Length; i++)
            {
                var n = names[i];
                if (n.EndsWith("Arm Down-Up")) pose.muscles[i] = -0.55f;
                else if (n.EndsWith("Arm Front-Back")) pose.muscles[i] = 0.2f;
                else if (n.EndsWith("Forearm Stretch")) pose.muscles[i] = 0.85f;
            }
            pose.bodyRotation = Quaternion.identity;
            handler.SetHumanPose(ref pose);
            handler.Dispose();
            go.transform.position = keepPos;
            go.transform.localScale = keepScale;
        }

        // ------------------------------------------------------------------ presets

        static string Key(string s) => Regex.Replace((s ?? "").ToLowerInvariant(), "[^a-z0-9]", "");

        /// <summary>The character's recipe from Assets/CharacterCreator/Presets (or presets_ai/ in the repo).</summary>
        public static CharacterRecipe FindRecipe(string character)
        {
            var want = Key(character);
            if (want.Length == 0) return null;
            CharacterRecipe firstName = null;
            foreach (var r in LoadRecipes())
            {
                if (Key(r.id) == want || Key(r.displayName) == want) return r;
                var first = (r.displayName ?? "").Split(' ').FirstOrDefault();
                if (firstName == null && Key(first) == want) firstName = r;
            }
            return firstName;
        }

        static IEnumerable<CharacterRecipe> LoadRecipes()
        {
            var texts = new List<string>();
            if (AssetDatabase.IsValidFolder(PresetsDir))
                foreach (var guid in AssetDatabase.FindAssets("t:TextAsset", new[] { PresetsDir }))
                {
                    var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(AssetDatabase.GUIDToAssetPath(guid));
                    if (ta) texts.Add(ta.text);
                }
            var ai = Path.Combine(Directory.GetParent(Application.dataPath)!.Parent!.FullName, "presets_ai");
            if (Directory.Exists(ai))
                foreach (var f in Directory.GetFiles(ai, "*.json")) texts.Add(File.ReadAllText(f));
            foreach (var raw in texts)
            {
                var text = raw.TrimStart('﻿', ' ', '\n', '\r', '\t');
                List<CharacterRecipe> list = null;
                try
                {
                    if (text.Contains("\"presets\"")) list = JsonUtility.FromJson<CharacterRecipeList>(text)?.presets;
                    else if (text.StartsWith("{")) list = new List<CharacterRecipe> { CharacterRecipe.FromJson(text) };
                }
                catch (Exception)
                {
                    // not a recipe file
                }
                if (list == null) continue;
                foreach (var r in list) if (r != null) yield return r;
            }
        }
    }
}
