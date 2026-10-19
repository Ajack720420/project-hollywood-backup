#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectHollywood.Player;

namespace ProjectHollywood.Editor
{
    // Explicit later integration gate. NOT an import callback or automatic test.
    public static class OriginalHunterWeightVerification
    {
        [Serializable] class PoseResult { public string name;public float bakeMaxErrorM,legacyBakeMaxErrorM,fullVersusLegacyMaxM,gpuFullMeanError,gpuLegacyMeanError; }
        [Serializable] class Report
        {
            public string graphicsDevice,previousQuality,resourceHash;
            public int sourcePoints,vertices,bones,verticesOverFour,maximumInfluences;
            public float maxStoredWeightError;
            public bool originalUnchanged,ownedMeshesReleased,mismatchRejected,survivorUntouched;
            public string qualityPolicy="Verification requires the existing default Unlimited setting. No global quality mutation; runtime sets only renderer Auto. Lower user quality caps remain intentional.";
            public PoseResult[] poses;
        }
        sealed class Source
        {
            public int vertices,points,bones;public byte[] counts;public int[] offsets,map;public ushort[] indices,weights;
            // Separate source decoder for analytic/BakeMesh checks; does not call bridge internals.
            public Source(byte[] bytes)
            {
                using var reader=new BinaryReader(new GZipStream(new MemoryStream(bytes),CompressionMode.Decompress));
                if(Encoding.ASCII.GetString(reader.ReadBytes(8))!="PHWG0001")throw new InvalidDataException();
                vertices=reader.ReadInt32();points=reader.ReadInt32();bones=reader.ReadInt32();int total=reader.ReadInt32();reader.ReadBytes(96);
                for(int i=0;i<bones;i++) { reader.ReadBytes(reader.ReadInt32());reader.ReadBytes(44); }
                counts=reader.ReadBytes(points);offsets=new int[points+1];for(int i=0;i<points;i++)offsets[i+1]=offsets[i]+counts[i];Check(offsets[points]==total,"source count");
                indices=new ushort[total];weights=new ushort[total];for(int i=0;i<total;i++) { indices[i]=reader.ReadUInt16();weights[i]=reader.ReadUInt16(); }
                map=new int[vertices];for(int i=0;i<vertices;i++)map[i]=reader.ReadInt32();Check(reader.BaseStream.ReadByte()==-1,"trailing source bytes");
            }
            public Vector3[] Analytic(Mesh original,SkinnedMeshRenderer renderer,bool four)
            {
                var input=original.vertices;var output=new Vector3[vertices];var bind=original.bindposes;
                var matrices=renderer.bones.Select((bone,index)=>renderer.transform.worldToLocalMatrix*bone.localToWorldMatrix*bind[index]).ToArray();
                for(int v=0;v<vertices;v++)
                {
                    int point=map[v],begin=offsets[point],end=four?Math.Min(begin+4,offsets[point+1]):offsets[point+1];float sum=0;
                    for(int i=begin;i<end;i++)sum+=weights[i];
                    for(int i=begin;i<end;i++)output[v]+=matrices[indices[i]].MultiplyPoint3x4(input[v])*(weights[i]/sum);
                }
                return output;
            }
        }
        static void Check(bool okay,string message) { if(!okay)throw new InvalidOperationException("[HunterWeightVerify] "+message); }
        // Invoke the managed cleanup method directly in EditMode. Native SendMessage
        // asserts for ordinary non-ExecuteAlways components outside Play Mode.
        // Actual callback dispatch is checked separately by the built DEV probe.
        static void CleanupCallback(RecoveredHunterWeights bridge)
        {
            typeof(RecoveredHunterWeights).GetMethod("OnDisable",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(bridge,null);
        }
        static float Difference(Vector3[] a,Vector3[] b) { float max=0;for(int i=0;i<a.Length;i++)max=Mathf.Max(max,(a[i]-b[i]).magnitude);return max; }
        static Color32[] Render(Camera camera,string path)
        {
            var rt=new RenderTexture(1024,1024,24);var image=new Texture2D(1024,1024,TextureFormat.RGB24,false);var previous=RenderTexture.active;
            try
            {
                for(int i=0;i<3;i++)RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest { destination=rt });
                RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,1024,1024),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());return image.GetPixels32();
            }
            finally { RenderTexture.active=previous;UnityEngine.Object.DestroyImmediate(image);rt.Release();UnityEngine.Object.DestroyImmediate(rt); }
        }
        static float ImageError(Color32[] a,Color32[] b)
        { double sum=0;for(int i=0;i<a.Length;i++)sum+=Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);return (float)(sum/(a.Length*3*255)); }
        public static void Verify()
        {
            Check(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Real graphics required; do not use -nographics");
            var args=Environment.GetCommandLineArgs();int outputFlag=Array.IndexOf(args,"-hunterWeightVerificationOutput");
            string folder=Path.GetFullPath(outputFlag>=0 && outputFlag+1<args.Length?args[outputFlag+1]:"../Porting/SkinWeightRecovery/Verification");Directory.CreateDirectory(folder);
            var previousQuality=QualitySettings.skinWeights;var cleanups=new List<UnityEngine.Object>();
            Check(previousQuality==SkinWeights.Unlimited,"Expected current Standalone default Unlimited; lower quality levels intentionally do not verify full-influence rendering");
            var report=new Report { graphicsDevice=SystemInfo.graphicsDeviceType.ToString(),previousQuality=previousQuality.ToString() };
            try
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                var bytes=File.ReadAllBytes("Assets/Resources/OriginalHunterFullWeights.bytes");var source=new Source(bytes);
                using(var hash=System.Security.Cryptography.SHA256.Create())report.resourceHash=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Recovered/Models/OriginalHunter.phmesh");
                var go=UnityEngine.Object.Instantiate(prefab);cleanups.Add(go);var renderer=go.GetComponent<SkinnedMeshRenderer>();
                var original=renderer.sharedMesh;string before=RecoveredHunterWeights.Fingerprint(original);
                renderer.forceMatrixRecalculationPerRender=true;renderer.updateWhenOffscreen=true;
                // Two instances must own different clones, preserving the immutable imported mesh.
                var other=UnityEngine.Object.Instantiate(prefab);cleanups.Add(other);var otherRenderer=other.GetComponent<SkinnedMeshRenderer>();other.SetActive(false);
                var bridge=go.AddComponent<RecoveredHunterWeights>();bridge.ApplyOrThrow();Check(bridge.Applied,"bridge applied");
                var second=other.AddComponent<RecoveredHunterWeights>();second.ApplyOrThrow();Check(renderer.sharedMesh!=otherRenderer.sharedMesh,"per-renderer clone ownership");
                var secondOwned=otherRenderer.sharedMesh;other.SetActive(true);second.enabled=false;
                // Non-ExecuteAlways behaviours need not receive play-mode callbacks
                // during an EditMode executeMethod. Exercise the same callback
                // explicitly as well; repeated cleanup must be safe.
                CleanupCallback(second);other.SetActive(false);Check(otherRenderer.sharedMesh==original && secondOwned==null,"disable callback releases owned clone");
                Check(renderer.quality==SkinQuality.Auto && QualitySettings.skinWeights==previousQuality,"runtime global quality unchanged");
                var counts=renderer.sharedMesh.GetBonesPerVertex();var weights=renderer.sharedMesh.GetAllBoneWeights();int cursor=0;
                for(int v=0;v<source.vertices;v++)
                {
                    int point=source.map[v];Check(counts[v]==source.counts[point],"all source influences stored");
                    report.maximumInfluences=Math.Max(report.maximumInfluences,counts[v]);if(counts[v]>4)report.verticesOverFour++;
                    ulong low=0,high=0;
                    for(int j=0;j<counts[v];j++)
                    {
                        var actual=weights[cursor++];int match=-1;
                        for(int i=source.offsets[point];i<source.offsets[point+1];i++)if(source.indices[i]==actual.boneIndex)match=i;
                        Check(match>=0,"source bone identity preserved");
                        ulong bit=1UL<<(actual.boneIndex%64);
                        if(actual.boneIndex<64) { Check((low&bit)==0,"duplicate returned influence");low|=bit; }
                        else { Check((high&bit)==0,"duplicate returned influence");high|=bit; }
                        report.maxStoredWeightError=Mathf.Max(report.maxStoredWeightError,Mathf.Abs(actual.weight-source.weights[match]/65535f));
                    }
                }
                Check(cursor==weights.Length && report.maximumInfluences==8 && report.verticesOverFour==8372 && report.maxStoredWeightError<2f/65535,"weight-count/value roundtrip");
                report.vertices=source.vertices;report.sourcePoints=source.points;report.bones=source.bones;
                // Wrong vertex order must fail closed, without touching the wrong renderer mesh.
                var bad=UnityEngine.Object.Instantiate(prefab);cleanups.Add(bad);bad.SetActive(false);var badRenderer=bad.GetComponent<SkinnedMeshRenderer>();
                var wrong=UnityEngine.Object.Instantiate(original);cleanups.Add(wrong);var positions=wrong.vertices;positions[0].x+=.01f;wrong.vertices=positions;badRenderer.sharedMesh=wrong;
                var badBridge=bad.AddComponent<RecoveredHunterWeights>();try { badBridge.ApplyOrThrow(); }catch(InvalidDataException) { report.mismatchRejected=badRenderer.sharedMesh==wrong; }Check(report.mismatchRejected,"wrong mesh rejected");
                var survivor=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Recovered/Models/OriginalSurvivor.phmesh"));cleanups.Add(survivor);var survivorMesh=survivor.GetComponent<SkinnedMeshRenderer>().sharedMesh;RecoveredHunterWeights.Ensure(survivor);
                report.survivorUntouched=survivor.GetComponent<RecoveredHunterWeights>()==null && survivor.GetComponent<SkinnedMeshRenderer>().sharedMesh==survivorMesh;Check(report.survivorUntouched,"unaffected survivor");survivor.SetActive(false);
                var material=new Material(Shader.Find("Universal Render Pipeline/Unlit"));cleanups.Add(material);material.SetColor("_BaseColor",Color.white);
                renderer.sharedMaterials=Enumerable.Repeat(material,original.subMeshCount).ToArray();
                var reference=new GameObject("AnalyticFullWeightsReference");cleanups.Add(reference);var filter=reference.AddComponent<MeshFilter>();var staticRenderer=reference.AddComponent<MeshRenderer>();staticRenderer.sharedMaterials=renderer.sharedMaterials;
                var referenceMesh=UnityEngine.Object.Instantiate(original);cleanups.Add(referenceMesh);filter.sharedMesh=referenceMesh;
                var cameraObject=new GameObject("SkinningProofCamera");cleanups.Add(cameraObject);var camera=cameraObject.AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.orthographic=true;camera.orthographicSize=1.35f;camera.nearClipPlane=.01f;camera.farClipPlane=100;camera.allowHDR=false;
                var bones=renderer.bones;var bindPositions=bones.Select(b=>b.localPosition).ToArray();var bindRotations=bones.Select(b=>b.localRotation).ToArray();var bindScales=bones.Select(b=>b.localScale).ToArray();
                var baked=new Mesh();var oldBaked=new Mesh();cleanups.Add(baked);cleanups.Add(oldBaked);var corrected=renderer.sharedMesh;var results=new List<PoseResult>();
                foreach(string pose in new[]{"AS_Killer_Idle","AS_KillerWalk","AS_KillerRun","diagnostic_source_bones"})
                {
                    for(int i=0;i<bones.Length;i++) { bones[i].localPosition=bindPositions[i];bones[i].localRotation=bindRotations[i];bones[i].localScale=bindScales[i]; }
                    if(pose=="diagnostic_source_bones")for(int i=1;i<bones.Length;i++)
                    {
                        bones[i].localRotation*=Quaternion.Euler(15*Mathf.Sin(i),20*Mathf.Cos(i*1.7f),12*Mathf.Sin(i*.7f));
                        // Deliberately exaggerated, disposable diagnostic translations
                        // expose extra-influence deformation at silhouette pixel scale.
                        // This pose is not used by or evidence for gameplay animation.
                        bones[i].localPosition+=new Vector3(.13f*Mathf.Sin(i*.91f),.11f*Mathf.Cos(i*1.31f),.09f*Mathf.Sin(i*1.73f));
                    }
                    else { var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/_Project/Recovered/Animations/"+pose+".phanim");Check(clip!=null,"source clip "+pose);clip.SampleAnimation(go,clip.length*.37f); }
                    var expected=source.Analytic(original,renderer,false);var expectedLegacy=source.Analytic(original,renderer,true);
                    renderer.sharedMesh=corrected;renderer.BakeMesh(baked);renderer.sharedMesh=original;renderer.BakeMesh(oldBaked);renderer.sharedMesh=corrected;
                    var row=new PoseResult { name=pose,bakeMaxErrorM=Difference(expected,baked.vertices),legacyBakeMaxErrorM=Difference(expectedLegacy,oldBaked.vertices),fullVersusLegacyMaxM=Difference(expected,expectedLegacy) };
                    Check(row.bakeMaxErrorM<.0002f && row.legacyBakeMaxErrorM<.0002f,"analytic/BakeMesh source pose "+pose);
                    referenceMesh.vertices=expected;referenceMesh.RecalculateBounds();var bounds=referenceMesh.bounds;camera.transform.position=bounds.center+new Vector3(2,1,3);camera.transform.LookAt(bounds.center);
                    staticRenderer.enabled=false;renderer.enabled=true;var actualPixels=Render(camera,Path.Combine(folder,pose+"_actual_full.png"));
                    staticRenderer.enabled=true;renderer.enabled=false;var expectedPixels=Render(camera,Path.Combine(folder,pose+"_analytic_full.png"));
                    staticRenderer.enabled=false;renderer.enabled=true;renderer.sharedMesh=original;var legacyPixels=Render(camera,Path.Combine(folder,pose+"_legacy_four.png"));renderer.sharedMesh=corrected;
                    row.gpuFullMeanError=ImageError(actualPixels,expectedPixels);row.gpuLegacyMeanError=ImageError(legacyPixels,expectedPixels);
                    Check(row.gpuFullMeanError<.002f,"real GPU agrees with full-source analytic mesh "+pose);results.Add(row);
                }
                report.poses=results.ToArray();
                File.WriteAllText(Path.Combine(folder,"pose_metrics.json"),JsonUtility.ToJson(report,true));
                Check(results.Max(r=>r.fullVersusLegacyMaxM)>.0001f,"pose exposes lost influence deformation");
                Check(results.Any(r=>r.gpuLegacyMeanError>r.gpuFullMeanError+.00001f),"real GPU distinguishes all-source skinning from legacy four weights");
                report.poses=results.ToArray();report.originalUnchanged=RecoveredHunterWeights.Fingerprint(original)==before;Check(report.originalUnchanged,"imported original unchanged");
                var owned=renderer.sharedMesh;bridge.enabled=false;CleanupCallback(bridge);report.ownedMeshesReleased=owned==null && renderer.sharedMesh==original;Check(report.ownedMeshesReleased,"owned native mesh cleanup");
                File.WriteAllText(Path.Combine(folder,"unity_verification.json"),JsonUtility.ToJson(report,true));Debug.Log("[HunterWeightVerify] All source-count, BakeMesh, GPU, ownership and isolation gates passed.");
            }
            finally
            {
                for(int i=cleanups.Count-1;i>=0;i--)if(cleanups[i]!=null)UnityEngine.Object.DestroyImmediate(cleanups[i]);
            }
        }
    }
}
#endif
