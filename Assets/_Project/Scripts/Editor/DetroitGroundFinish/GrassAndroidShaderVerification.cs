#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    /// <summary>Compile mobile grass for the actual Android shader backends without switching/importing the whole project.</summary>
    public static class GrassAndroidShaderVerification
    {
        [Serializable] sealed class Variant
        {public string platform,pass,stage,keywords;public bool success;public int bytes;public string[] messages;}
        [Serializable] sealed class Results {public bool passed;public Variant[] variants;}
        public static void Run()
        {
            var shader=Shader.Find("ProjectHollywood/Mobile Lawn Blades");if(!shader) throw new InvalidOperationException("Mobile grass shader not found.");
            var sub=ShaderUtil.GetShaderData(shader).GetSubshader(0);var records=new List<Variant>();
            var combinations=new[]{Array.Empty<string>(),new[]{"_CLUSTER_LIGHT_LOOP","_ADDITIONAL_LIGHTS"},
                new[]{"_CLUSTER_LIGHT_LOOP","_ADDITIONAL_LIGHTS","_MAIN_LIGHT_SHADOWS_CASCADE","_GRASS_SHADOWS","FOG_EXP2"},
                new[]{"_ADDITIONAL_LIGHTS_VERTEX","_MAIN_LIGHT_SHADOWS","_GRASS_SHADOWS","FOG_LINEAR"}};
            foreach(var platform in new[]{ShaderCompilerPlatform.Vulkan,ShaderCompilerPlatform.GLES3x})
                for(int pass=0;pass<sub.PassCount;pass++)
                    foreach(var keywords in pass==0?combinations:new[]{Array.Empty<string>()})
                        foreach(var stage in new[]{ShaderType.Vertex,ShaderType.Fragment})
                        {
                            var result=sub.GetPass(pass).CompileVariant(stage,keywords,platform,BuildTarget.Android);
                            records.Add(new Variant{platform=platform.ToString(),pass=sub.GetPass(pass).Name,stage=stage.ToString(),keywords=string.Join(" ",keywords),success=result.Success,
                                bytes=result.ShaderData?.Length??0,messages=result.Messages?.Select(m=>m.severity+": "+m.message).ToArray()??Array.Empty<string>()});
                        }
            var output=new Results{passed=records.All(v=>v.success),variants=records.ToArray()};Directory.CreateDirectory(GrassOptimizationReview.Output);
            File.WriteAllText(GrassOptimizationReview.Output+"/android-shader-verification.json",JsonUtility.ToJson(output,true));
            if(!output.passed) throw new InvalidOperationException("Android grass shader compilation failed: "+string.Join(" | ",records.Where(v=>!v.success).SelectMany(v=>v.messages)));
            Debug.Log($"[MobileGrassShader] PASS {records.Count} Android Vulkan/GLES3 vertex and fragment variants, including Forward+, shadows and depth passes.");
        }

        public static void CompileAndroidScripts()
        {
            var results=new List<string>();
            foreach(bool development in new[]{false,true})
            {
                string folder=GrassOptimizationReview.Output+"/android-csharp-"+(development?"development":"release");Directory.CreateDirectory(folder);
                var result=UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts(new UnityEditor.Build.Player.ScriptCompilationSettings
                {
                    target=BuildTarget.Android,group=BuildTargetGroup.Android,
                    options=development?UnityEditor.Build.Player.ScriptCompilationOptions.DevelopmentBuild:UnityEditor.Build.Player.ScriptCompilationOptions.None,
                },folder);
                if(result.assemblies==null||result.assemblies.Count==0||result.typeDB==null) throw new InvalidOperationException("Android player script compilation failed.");
                results.Add((development?"development":"release")+": PASS "+result.assemblies.Count+" player assemblies");
            }
            File.WriteAllLines(GrassOptimizationReview.Output+"/android-player-compilation.txt",results);Debug.Log("[MobileGrassCSharp] "+string.Join(" | ",results));
        }
    }
}
#endif
