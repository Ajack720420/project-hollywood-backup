#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectHollywood.Player;

namespace ProjectHollywood.Editor
{
    [ScriptedImporter(1, "phmesh")]
    public sealed class RecoveredModelImporter : ScriptedImporter
    {
        internal static string ReadString(BinaryReader r)
        {
            int count = r.ReadInt32();
            if (count < 0 || count > 16384) throw new InvalidDataException("Invalid string length.");
            return Encoding.UTF8.GetString(r.ReadBytes(count));
        }

        private static Vector3 ReadVector(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        public override void OnImportAsset(AssetImportContext ctx)
        {
            using var r = new BinaryReader(File.OpenRead(ctx.assetPath));
            if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "PHMESH01") throw new InvalidDataException("Invalid PHMESH header.");
            int nv = r.ReadInt32(), nt = r.ReadInt32(), nm = r.ReadInt32(), nb = r.ReadInt32();
            if (nv <= 0 || nv > 3000000 || nt < 1 || nt > 3000000 || nm < 1 || nm > 256 || nb < 0 || nb > 1024)
                throw new InvalidDataException("Invalid recovered mesh counts.");
            var go = new GameObject(Path.GetFileNameWithoutExtension(ctx.assetPath));
            var info = go.AddComponent<RecoveredModelInfo>();
            info.materialSlots = new string[nm];
            for (int i = 0; i < nm; i++) info.materialSlots[i] = ReadString(r);
            var bones = new Transform[nb]; info.boneNames = new string[nb];
            Transform skeleton = null;
            if (nb > 0) { skeleton = new GameObject("Skeleton").transform; skeleton.SetParent(go.transform, false); }
            for (int i = 0; i < nb; i++)
            {
                string name = ReadString(r); int parent = r.ReadInt32();
                if (parent < -1 || parent >= i) throw new InvalidDataException("Invalid bone parent.");
                bones[i] = new GameObject(name).transform; info.boneNames[i] = name;
                bones[i].SetParent(parent < 0 ? skeleton : bones[parent], false);
                bones[i].localPosition = ReadVector(r);
                bones[i].localRotation = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                bones[i].localScale = ReadVector(r);
            }
            var vertices = new Vector3[nv]; var normals = new Vector3[nv]; var uv = new Vector2[nv];
            for (int i = 0; i < nv; i++) vertices[i] = ReadVector(r);
            for (int i = 0; i < nv; i++) normals[i] = ReadVector(r);
            for (int i = 0; i < nv; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            var skin = nb > 0 ? new BoneWeight[nv] : null;
            if (skin != null)
            {
                for (int i = 0; i < nv; i++) skin[i] = new BoneWeight { boneIndex0 = r.ReadInt32(), boneIndex1 = r.ReadInt32(), boneIndex2 = r.ReadInt32(), boneIndex3 = r.ReadInt32() };
                for (int i = 0; i < nv; i++)
                { var w = skin[i]; w.weight0 = r.ReadSingle(); w.weight1 = r.ReadSingle(); w.weight2 = r.ReadSingle(); w.weight3 = r.ReadSingle(); skin[i] = w; }
            }
            var triangles = new List<int>[nm];
            for (int i = 0; i < nm; i++) triangles[i] = new List<int>();
            for (int i = 0; i < nt; i++)
            {
                int a = r.ReadInt32(), b = r.ReadInt32(), c = r.ReadInt32(), mat = r.ReadInt32();
                if (a < 0 || b < 0 || c < 0 || a >= nv || b >= nv || c >= nv || mat < 0 || mat >= nm)
                    throw new InvalidDataException("Invalid recovered triangle.");
                triangles[mat].Add(a); triangles[mat].Add(b); triangles[mat].Add(c);
            }
            if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("Unexpected mesh trailing data.");
            var mesh = new Mesh { name = go.name, indexFormat = IndexFormat.UInt32, vertices = vertices, normals = normals, uv = uv, subMeshCount = nm };
            for (int i = 0; i < nm; i++) mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            Renderer renderer;
            if (nb > 0)
            {
                var bind = new Matrix4x4[nb];
                for (int i = 0; i < nb; i++) bind[i] = bones[i].worldToLocalMatrix * go.transform.localToWorldMatrix;
                mesh.bindposes = bind; mesh.boneWeights = skin;
                var skinned = go.AddComponent<SkinnedMeshRenderer>();
                skinned.sharedMesh = mesh; skinned.bones = bones; skinned.rootBone = bones[0];
                skinned.localBounds = mesh.bounds; skinned.updateWhenOffscreen = true;
                renderer = skinned;
            }
            else
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = go.AddComponent<MeshRenderer>();
            }
            var materials = new Material[nm];
            for (int i = 0; i < nm; i++)
            {
                string path = "Assets/_Project/Recovered/Materials/" + info.materialSlots[i] + ".mat";
                if (File.Exists(path)) ctx.DependsOnSourceAsset(path);
                materials[i] = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (materials[i] == null)
                {
                    materials[i] = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = info.materialSlots[i] };
                    ctx.AddObjectToAsset("material_" + i, materials[i]);
                }
            }
            renderer.sharedMaterials = materials;
            ctx.AddObjectToAsset("mesh", mesh); ctx.AddObjectToAsset("model", go); ctx.SetMainObject(go);
        }
    }

    [ScriptedImporter(1, "phanim")]
    public sealed class RecoveredAnimationImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext ctx)
        {
            const string modelPath = "Assets/_Project/Recovered/Models/OriginalHunter.phmesh";
            ctx.DependsOnSourceAsset(modelPath);
            var paths = new Dictionary<string, string>();
            // Read hierarchy metadata directly, so first-time asset import order
            // does not require an already imported character prefab.
            using (var model = new BinaryReader(File.OpenRead(modelPath)))
            {
                model.ReadBytes(8); model.ReadInt32(); model.ReadInt32();
                int materialCount=model.ReadInt32(), boneCount=model.ReadInt32();
                for(int i=0;i<materialCount;i++) RecoveredModelImporter.ReadString(model);
                var bonePaths=new string[boneCount];
                for(int i=0;i<boneCount;i++)
                {
                    string name=RecoveredModelImporter.ReadString(model);int parent=model.ReadInt32();
                    bonePaths[i]=(parent<0?"Skeleton":bonePaths[parent])+"/"+name;paths[name]=bonePaths[i];
                    model.ReadBytes(40);
                }
            }
            using var r = new BinaryReader(File.OpenRead(ctx.assetPath));
            if (Encoding.ASCII.GetString(r.ReadBytes(8)) != "PHANIM01") throw new InvalidDataException("Invalid animation header.");
            int tracks = r.ReadInt32(), frames = r.ReadInt32(); float fps = r.ReadSingle();
            if (tracks < 1 || tracks > 1024 || frames < 1 || frames > 10000 || fps < 1 || fps > 240) throw new InvalidDataException("Invalid clip counts.");
            var clip = new AnimationClip { name = Path.GetFileNameWithoutExtension(ctx.assetPath), legacy = true, frameRate = fps, wrapMode = WrapMode.Loop };
            string[] properties = { "localPosition.x", "localPosition.y", "localPosition.z", "localRotation.x", "localRotation.y", "localRotation.z", "localRotation.w", "localScale.x", "localScale.y", "localScale.z" };
            for (int b = 0; b < tracks; b++)
            {
                string bone = RecoveredModelImporter.ReadString(r); var keys = new Keyframe[10][];
                for (int k = 0; k < 10; k++) keys[k] = new Keyframe[frames];
                for (int f = 0; f < frames; f++)
                    for (int k = 0; k < 10; k++) keys[k][f] = new Keyframe(f / fps, r.ReadSingle());
                if (!paths.TryGetValue(bone, out string path)) continue;
                for (int k = 0; k < 10; k++) clip.SetCurve(path, typeof(Transform), properties[k], new AnimationCurve(keys[k]));
            }
            clip.EnsureQuaternionContinuity();
            ctx.AddObjectToAsset("clip", clip); ctx.SetMainObject(clip);
        }
    }

    public sealed class RecoveredTextureImporter : AssetPostprocessor
    {
        public const string ArcadeTextures = "Assets/_Project/Recovered/Textures/RetroArcade/";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/_Project/Recovered/Textures/", StringComparison.Ordinal)) return;
            var importer = (TextureImporter)assetImporter;
            string stem = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            bool normal = stem.EndsWith("_n") || stem.EndsWith("_nrm") || stem.Contains("normal") || stem.Contains("nmap") || stem.Contains("nor_gl");
            // The mansion game room's arcade machines and tables are 1024: at 2048 they held ~330 MB, for props a couple
            // of metres tall.
            importer.maxTextureSize = assetPath.StartsWith(ArcadeTextures, StringComparison.Ordinal) ? 1024 : 2048;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.mipmapEnabled = true; importer.wrapMode = TextureWrapMode.Repeat;
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.flipGreenChannel = normal && !stem.Contains("nor_gl");
            importer.sRGBTexture = !normal && !(stem.Contains("rough") || stem.Contains("metal") || stem.Contains("_orm"));
        }
    }
}
#endif
