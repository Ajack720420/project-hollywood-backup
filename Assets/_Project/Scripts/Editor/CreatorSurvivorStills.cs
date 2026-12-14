#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using SlopCreator.Characters;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // Close-up stills of the creator survivor in the real map (front, back, side, full body) at a few spots, then the same
    // shots of the stock CC4 survivor for comparison: look-dev of how the character reads in the game's own lighting.
    // CS_RECIPE names a preset (default "imani_bagley"); CS_OUT the folder (default Recordings/CreatorSurvivor/stills).
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator ShootCreatorSurvivorStills()
        {
            string id = Environment.GetEnvironmentVariable("CS_RECIPE") ?? "imani_bagley";
            var recipe = SlopCharacters.Preset(id);
            Assert.IsNotNull(recipe, "preset " + id);
            string dir = Path.GetFullPath(Environment.GetEnvironmentVariable("CS_OUT") ?? Path.Combine(Application.dataPath, "../Recordings/CreatorSurvivor/stills"));
            Directory.CreateDirectory(dir);
            string path = SlopCharacters.PlayerCharacterPath;
            string before = File.Exists(path) ? File.ReadAllText(path) : null;
            SlopCharacters.SetPlayerCharacter(recipe);
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18797);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
                var me = NetworkPlayerCharacter.LocalPlayer;
                yield return Until(() => me.CreatorSurvivorShown && me.CreatorSurvivorShown.Retargeting, "the creator character was not drawn", 30);
                foreach (var c in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsInactive.Exclude))
                    if (c.IsSpawned && c.Role.Value == PlayerRole.Hunter && c.GetComponent<HunterBotController>()) c.GetComponent<HunterBotController>().enabled = false;

                var main = Camera.main; Assert.IsNotNull(main);
                var camGo = new GameObject("StillsCamera"); var cam = camGo.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false;
                var mainData = main.GetUniversalAdditionalCameraData(); var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true; data.volumeLayerMask = mainData.volumeLayerMask; data.volumeTrigger = camGo.transform; data.renderShadows = true;
                const int W = 1280, H = 720;
                var target = new RenderTexture(W, H, 24) { antiAliasing = 4 }; cam.targetTexture = target;
                var pixels = new Texture2D(W, H, TextureFormat.RGB24, false);

                var spots = new[] { ("arcade", new Vector3(-15f, .3f, 109f)), ("street", new Vector3(6f, .05f, 4f)) };
                foreach (var who in new[] { "creator", "stock" })
                {
                    foreach (var (spotName, raw) in spots)
                    {
                        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CS_VARIANTS"))) break;   // (variants only: straight to the experiment)
                        Vector3 pos = ShowcaseSpots.Floor(raw);
                        float yaw = ShowcaseSpots.OpenFacing(pos);
                        Vector3 fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward, right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                        for (int i = 0; i < 40; i++) { me.TeleportServer(pos, yaw); yield return null; }
                        var shots = new (string name, Vector3 at, Vector3 look)[]
                        {
                            ("front", pos + fwd * 1.9f + right * .35f + Vector3.up * 1.45f, pos + Vector3.up * 1.2f),
                            ("back", pos - fwd * 1.9f + right * .35f + Vector3.up * 1.5f, pos + Vector3.up * 1.25f),
                            ("side", pos + right * 2.0f + Vector3.up * 1.4f, pos + Vector3.up * 1.2f),
                            ("full", pos - fwd * 4.2f + right * 1.3f + Vector3.up * 1.4f, pos + Vector3.up * .95f),
                        };
                        foreach (var shot in shots)
                        {
                            cam.transform.position = shot.at; cam.transform.LookAt(shot.look);
                            yield return null;
                            cam.Render(); cam.Render();
                            RenderTexture.active = target;
                            pixels.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                            RenderTexture.active = null;
                            File.WriteAllBytes(Path.Combine(dir, $"{spotName}_{who}_{shot.name}.png"), pixels.EncodeToPNG());
                        }
                    }
                    // CS_VARIANTS=1: the street front shot again with one piece of the cloth / skin shading switched off at a time, to find what sparkles
                    if (who == "creator" && Environment.GetEnvironmentVariable("CS_VARIANTS") == "1")
                    {
                        Vector3 pos = ShowcaseSpots.Floor(spots[1].Item2); float yaw = ShowcaseSpots.OpenFacing(pos);
                        Vector3 fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward, right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                        var mats = new System.Collections.Generic.List<Material>();
                        foreach (var r in me.CreatorSurvivorShown.Character.GetComponentsInChildren<Renderer>(true))
                            foreach (var m in r.materials) if (m && m.shader && (m.shader.name == "SlopCreator/Cloth" || m.shader.name == "SlopCreator/Skin")) mats.Add(m);
                        var props = new[] { "_SpecularScale", "_Metallic", "_Sheen", "_BumpScale", "_RoughnessScale", "_BaseRoughness" };
                        var original = new System.Collections.Generic.Dictionary<(Material, string), float>();
                        foreach (var m in mats) foreach (var p in props) if (m.HasProperty(p)) original[(m, p)] = m.GetFloat(p);
                        var variants = new (string name, System.Action<Material> apply, bool post)[]
                        {
                            ("default", m => { }, true),
                            ("nopost", m => { }, false),
                            ("nospec", m => { if (m.HasProperty("_SpecularScale")) m.SetFloat("_SpecularScale", 0f); if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f); }, true),
                            ("nosheen", m => { if (m.HasProperty("_Sheen")) m.SetFloat("_Sheen", 0f); }, true),
                            ("nobump", m => { if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 0f); }, true),
                            ("rough1", m => { if (m.HasProperty("_RoughnessScale")) m.SetFloat("_RoughnessScale", 1.5f); if (m.HasProperty("_BaseRoughness")) m.SetFloat("_BaseRoughness", 1f); }, true),
                        };
                        foreach (var (vname, apply, post) in variants)
                        {
                            foreach (var m in mats) apply(m);
                            data.renderPostProcessing = post;
                            for (int i = 0; i < 6; i++) { me.TeleportServer(pos, yaw); yield return null; }
                            cam.transform.position = pos + fwd * 1.9f + right * .35f + Vector3.up * 1.45f; cam.transform.LookAt(pos + Vector3.up * 1.0f);
                            yield return null; cam.Render(); cam.Render();
                            RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, W, H), 0, 0); RenderTexture.active = null;
                            File.WriteAllBytes(Path.Combine(dir, $"variant_{vname}.png"), pixels.EncodeToPNG());
                            foreach (var m in mats) foreach (var p in props) if (m.HasProperty(p)) m.SetFloat(p, original[(m, p)]);
                        }
                        break;
                    }
                    // CS_VARIANTS=2: the same shot with whole parts switched off (skin, cloth, hair, everything else), to find which part holds the sparkles
                    if (who == "creator" && Environment.GetEnvironmentVariable("CS_VARIANTS") == "2")
                    {
                        Vector3 pos = ShowcaseSpots.Floor(spots[1].Item2); float yaw = ShowcaseSpots.OpenFacing(pos);
                        Vector3 fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward, right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                        var all = me.CreatorSurvivorShown.Character.GetComponentsInChildren<Renderer>(true);
                        var listing = new System.Text.StringBuilder();
                        foreach (var r in all) listing.AppendLine($"{r.name} | {string.Join(",", System.Array.ConvertAll(r.sharedMaterials, m => m ? m.shader.name + ":" + m.name : "null"))} | enabled {r.enabled} force-off {r.forceRenderingOff}");
                        File.WriteAllText(Path.Combine(dir, "renderers.txt"), listing.ToString());
                        bool IsSkin(Renderer r) => r.name == "Body" || r.name.StartsWith("Body");
                        bool IsHair(Renderer r) => r.name.StartsWith("Hair") || r.name.StartsWith("Brows") || r.name.StartsWith("Lashes") || r.name.StartsWith("Beard") || r.name.Contains("Eyebrow");
                        bool IsCloth(Renderer r) => r.name.StartsWith("Cloth");
                        var variants = new (string name, System.Func<Renderer, bool> keep)[]
                        {
                            ("all", r => true), ("noskin", r => !IsSkin(r)), ("nocloth", r => !IsCloth(r)), ("nohair", r => !IsHair(r)),
                            ("skinonly", r => IsSkin(r)), ("clothonly", r => IsCloth(r)), ("hairnoshadow", r => true),
                        };
                        // CS_SHOT=back: from behind at the shoulders (a brown patch under the braids on the hoodie's back: skin or the hair's shadow?)
                        bool fromBack = Environment.GetEnvironmentVariable("CS_SHOT") == "back";
                        var casts = new System.Collections.Generic.Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode>();
                        foreach (var r in all) if (r) casts[r] = r.shadowCastingMode;
                        foreach (var (vname, keep) in variants)
                        {
                            foreach (var r in all) if (r) { r.enabled = keep(r); r.shadowCastingMode = vname == "hairnoshadow" && IsHair(r) ? UnityEngine.Rendering.ShadowCastingMode.Off : casts[r]; }
                            for (int i = 0; i < 6; i++) { me.TeleportServer(pos, yaw); yield return null; }
                            if (fromBack) { cam.transform.position = pos - fwd * 1.6f + right * .3f + Vector3.up * 1.6f; cam.transform.LookAt(pos + Vector3.up * 1.2f); }
                            else { cam.transform.position = pos + fwd * 1.9f + right * .35f + Vector3.up * 1.45f; cam.transform.LookAt(pos + Vector3.up * 1.0f); }
                            yield return null; cam.Render(); cam.Render();
                            RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, W, H), 0, 0); RenderTexture.active = null;
                            File.WriteAllBytes(Path.Combine(dir, $"part_{vname}.png"), pixels.EncodeToPNG());
                        }
                        foreach (var r in all) if (r) r.shadowCastingMode = casts[r];
                        break;
                    }
                    // CS_VARIANTS=3: which light term makes the sparkles (indirect, main, additional lights alone) and which lights are near
                    if (who == "creator" && Environment.GetEnvironmentVariable("CS_VARIANTS") == "3")
                    {
                        Vector3 pos = ShowcaseSpots.Floor(spots[1].Item2); float yaw = ShowcaseSpots.OpenFacing(pos);
                        Vector3 fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward, right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                        var lights = new System.Text.StringBuilder();
                        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
                            if (l.enabled && (l.transform.position - pos).magnitude < 25f)
                                lights.AppendLine($"{l.name} | {l.type} | intensity {l.intensity} | range {l.range} | colour {l.color} | {(l.transform.position - pos).magnitude:0.0} m | shadows {l.shadows}");
                        File.WriteAllText(Path.Combine(dir, "lights.txt"), lights.ToString());
                        foreach (var (vname, value) in new[] { ("normal", 0f), ("gi", 1f), ("main", 2f), ("additional", 3f) })
                        {
                            Shader.SetGlobalFloat("_SlopClothDebug", value);
                            for (int i = 0; i < 6; i++) { me.TeleportServer(pos, yaw); yield return null; }
                            cam.transform.position = pos + fwd * 1.9f + right * .35f + Vector3.up * 1.45f; cam.transform.LookAt(pos + Vector3.up * 1.0f);
                            yield return null; cam.Render(); cam.Render();
                            RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, W, H), 0, 0); RenderTexture.active = null;
                            File.WriteAllBytes(Path.Combine(dir, $"light_{vname}.png"), pixels.EncodeToPNG());
                        }
                        Shader.SetGlobalFloat("_SlopClothDebug", 0f);
                        break;
                    }
                    // the second round shows the stock CC4 survivor: take the creator character away
                    if (who == "creator" && me.CreatorSurvivorShown) { me.CreatorSurvivorShown.Remove(); for (int i = 0; i < 20; i++) yield return null; }
                }                cam.targetTexture = null; target.Release(); Object.DestroyImmediate(target); Object.DestroyImmediate(pixels); Object.Destroy(camGo);
                Debug.Log($"[CreatorSurvivorStills] '{recipe.displayName}' stills in {dir}");
            }
            finally
            {
                if (before != null) File.WriteAllText(path, before); else if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}
#endif
