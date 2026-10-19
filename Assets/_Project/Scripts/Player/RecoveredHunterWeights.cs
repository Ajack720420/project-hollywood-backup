using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Player
{
    // A companion for this one source mesh; PHMESH01 and its importer stay unchanged.
    // The cache owns managed source data only. Each enabled renderer owns its clone.
    [DisallowMultipleComponent]
    public sealed class RecoveredHunterWeights : MonoBehaviour
    {
        const string ResourceName="OriginalHunterFullWeights";
        const string CompressedHash="77a9a45ced74035bb5b028039aaeff13bdeb534d1df334e5b3f09c881fc04c1f";
        const string MeshHash="a600bd4f0dffb66d65a37f4ff4e2f80f75c680aed093fcf1743ba74e2e532375";
        const int VertexCount=187293,PointCount=32402,BoneCount=111,InfluenceCount=69010;
        static SourceData _source;
        SkinnedMeshRenderer _renderer;
        Mesh _original,_owned;
        SkinQuality _previousQuality;

        public bool Applied=>_owned!=null && _renderer!=null && _renderer.sharedMesh==_owned;
        public static void Ensure(GameObject target)
        {
            var renderer=target.GetComponent<SkinnedMeshRenderer>();
            var info=target.GetComponent<RecoveredModelInfo>();
            if(renderer==null || info==null || info.boneNames==null || info.boneNames.Length!=BoneCount)return;
            var existing=target.GetComponent<RecoveredHunterWeights>();
            if(existing!=null) { if(existing.enabled)existing.ApplyOrThrow();return; }
            if(renderer.sharedMesh!=null && renderer.sharedMesh.name=="OriginalHunter")target.AddComponent<RecoveredHunterWeights>();
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetManagedCache()=>_source=null;
        void OnEnable()
        {
            try { ApplyOrThrow(); }
            catch(Exception error) { Debug.LogError("[SourceHunterWeights] Retained original mesh: "+error.Message,this); }
        }
        // Public for explicit later verification; failures occur before renderer mutation.
        public void ApplyOrThrow()
        {
            if(Applied)return;
            if(_owned!=null)Release();
            _renderer=GetComponent<SkinnedMeshRenderer>();
            if(_renderer==null || _renderer.sharedMesh==null)throw new InvalidDataException("Missing hunter renderer/mesh");
            var source=Load();source.Validate(_renderer.sharedMesh,_renderer.bones);
            Mesh candidate=null;
            try
            {
                candidate=CreateGeometryClone(_renderer.sharedMesh);candidate.name="OriginalHunter_FullSourceWeights";candidate.hideFlags=HideFlags.DontSave;
                source.SetWeights(candidate);candidate.bounds=_renderer.sharedMesh.bounds;
                ValidateGeometryCopy(_renderer.sharedMesh,candidate);
                _original=_renderer.sharedMesh;_previousQuality=_renderer.quality;
                _owned=candidate;_renderer.sharedMesh=_owned;_renderer.quality=SkinQuality.Auto;
                // Global quality is deliberately unchanged. Lower levels remain user choices.
            }
            catch
            {
                if(_renderer!=null && candidate!=null && _renderer.sharedMesh==candidate)
                { _renderer.sharedMesh=_original;_renderer.quality=_previousQuality; }
                _owned=null;_original=null;DestroyOwned(candidate);throw;
            }
        }
        void OnDisable()=>Release();
        void OnDestroy()=>Release();
        void Release()
        {
            if(_owned==null)return;
            if(_renderer!=null && _renderer.sharedMesh==_owned)
            { _renderer.sharedMesh=_original;if(_renderer.quality==SkinQuality.Auto)_renderer.quality=_previousQuality; }
            DestroyOwned(_owned);_owned=null;_original=null;
        }
        static void DestroyOwned(Mesh mesh)
        { if(mesh!=null) { if(Application.isPlaying)Destroy(mesh);else DestroyImmediate(mesh); } }
        static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
        static SourceData Load()
        {
            if(_source!=null)return _source;
            var asset=Resources.Load<TextAsset>(ResourceName);
            if(asset==null)throw new FileNotFoundException("Missing source hunter weight companion");
            try
            {
                byte[] bytes=asset.bytes;
                using(var sha=SHA256.Create())if(Hex(sha.ComputeHash(bytes))!=CompressedHash)throw new InvalidDataException("Companion hash mismatch");
                using var stream=new GZipStream(new MemoryStream(bytes,false),CompressionMode.Decompress);
                using var reader=new BinaryReader(stream,Encoding.UTF8);
                _source=new SourceData(reader);return _source;
            }
            finally { Resources.UnloadAsset(asset); }
        }
        sealed class SourceData
        {
            readonly string[] _names=new string[BoneCount];
            readonly int[] _parents=new int[BoneCount],_map=new int[VertexCount],_offsets=new int[PointCount+1];
            readonly Matrix4x4[] _bind=new Matrix4x4[BoneCount];
            readonly byte[] _counts;
            readonly ushort[] _indices=new ushort[InfluenceCount],_weights=new ushort[InfluenceCount];
            readonly string _fingerprint;
            public SourceData(BinaryReader r)
            {
                if(Encoding.ASCII.GetString(r.ReadBytes(8))!="PHWG0001" || r.ReadInt32()!=VertexCount || r.ReadInt32()!=PointCount || r.ReadInt32()!=BoneCount || r.ReadInt32()!=InfluenceCount)throw new InvalidDataException("Companion schema/count mismatch");
                r.ReadBytes(64);_fingerprint=Hex(r.ReadBytes(32));if(_fingerprint!=MeshHash)throw new InvalidDataException("Unexpected mesh identity");
                var world=new Matrix4x4[BoneCount];
                for(int i=0;i<BoneCount;i++)
                {
                    int size=r.ReadInt32();if(size<1 || size>1024)throw new InvalidDataException("Invalid bone name");
                    _names[i]=Encoding.UTF8.GetString(r.ReadBytes(size));_parents[i]=r.ReadInt32();
                    if(_parents[i]<-1 || _parents[i]>=i)throw new InvalidDataException("Invalid bone parent");
                    var p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    var q=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()).normalized;
                    var s=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    var local=Matrix4x4.TRS(p,q,s);world[i]=_parents[i]<0?local:world[_parents[i]]*local;_bind[i]=world[i].inverse;
                }
                _counts=r.ReadBytes(PointCount);if(_counts.Length!=PointCount)throw new EndOfStreamException();
                for(int i=0;i<PointCount;i++) { if(_counts[i]<1 || _counts[i]>8)throw new InvalidDataException("Invalid influence count");_offsets[i+1]=_offsets[i]+_counts[i]; }
                if(_offsets[PointCount]!=InfluenceCount)throw new InvalidDataException("Influence total mismatch");
                for(int i=0;i<InfluenceCount;i++) { _indices[i]=r.ReadUInt16();_weights[i]=r.ReadUInt16();if(_indices[i]>=BoneCount || _weights[i]==0)throw new InvalidDataException("Invalid source influence"); }
                for(int p=0;p<PointCount;p++)
                {
                    int sum=0,previous=65536;
                    for(int i=_offsets[p];i<_offsets[p+1];i++) { if(_weights[i]>previous)throw new InvalidDataException("Unsorted source weights");previous=_weights[i];sum+=_weights[i]; }
                    if(sum!=65535)throw new InvalidDataException("Source weights not normalized");
                }
                for(int i=0;i<VertexCount;i++) { _map[i]=r.ReadInt32();if(_map[i]<0 || _map[i]>=PointCount)throw new InvalidDataException("Invalid vertex mapping"); }
                if(r.BaseStream.ReadByte()!=-1)throw new InvalidDataException("Trailing source data");
            }
            public void Validate(Mesh mesh,Transform[] bones)
            {
                if(!mesh.isReadable || mesh.vertexCount!=VertexCount || bones.Length!=BoneCount)throw new InvalidDataException("Hunter vertex/bone count mismatch");
                var bind=mesh.bindposes;if(bind.Length!=BoneCount)throw new InvalidDataException("Bind-pose count mismatch");
                for(int i=0;i<BoneCount;i++)
                {
                    if(bones[i]==null || bones[i].name!=_names[i] || (_parents[i]>=0 && bones[i].parent!=bones[_parents[i]]))throw new InvalidDataException("Hunter bone order/hierarchy mismatch");
                    for(int j=0;j<16;j++)if(Mathf.Abs(bind[i][j]-_bind[i][j])>.0002f)throw new InvalidDataException("Hunter bind pose mismatch");
                }
                if(Fingerprint(mesh)!=_fingerprint)throw new InvalidDataException("Hunter vertex/UV/normal/section ordering mismatch");
            }
            public void SetWeights(Mesh mesh)
            {
                int total=0;for(int i=0;i<VertexCount;i++)total+=_counts[_map[i]];
                var counts=new NativeArray<byte>(VertexCount,Allocator.Temp);
                var weights=default(NativeArray<BoneWeight1>);
                try
                {
                    weights=new NativeArray<BoneWeight1>(total,Allocator.Temp);int cursor=0;
                    for(int v=0;v<VertexCount;v++)
                    {
                        int point=_map[v];counts[v]=_counts[point];
                        for(int i=_offsets[point];i<_offsets[point+1];i++)weights[cursor++]=new BoneWeight1 { boneIndex=_indices[i],weight=_weights[i]/65535f };
                    }
                    mesh.SetBoneWeights(counts,weights);
                }
                finally { if(weights.IsCreated)weights.Dispose();counts.Dispose(); }
            }
        }
        // The imported PHMESH uses legacy Float32x4 blend channels. A native
        // Instantiate keeps that layout and SetBoneWeights then attempts an
        // unsupported Float32->UNorm16 conversion. Copy exact geometry into a
        // fresh mesh without either legacy skin channel before adding weights.
        static Mesh CreateGeometryClone(Mesh source)
        {
            if(source.blendShapeCount!=0)throw new InvalidDataException("Unsupported hunter blend shapes; refusing lossy clone");
            bool position=false,normal=false,tangent=false,uv=false;
            foreach(var attribute in source.GetVertexAttributes())
            {
                if(attribute.attribute==VertexAttribute.BlendWeight || attribute.attribute==VertexAttribute.BlendIndices)continue;
                int expected;
                switch(attribute.attribute)
                {
                    case VertexAttribute.Position:position=true;expected=3;break;
                    case VertexAttribute.Normal:normal=true;expected=3;break;
                    case VertexAttribute.Tangent:tangent=true;expected=4;break;
                    case VertexAttribute.TexCoord0:uv=true;expected=2;break;
                    default:throw new InvalidDataException("Unsupported extra hunter attribute: "+attribute.attribute);
                }
                if(attribute.format!=VertexAttributeFormat.Float32 || attribute.dimension!=expected)throw new InvalidDataException("Unsupported hunter attribute format: "+attribute);
            }
            if(!position || !normal || !tangent || !uv)throw new InvalidDataException("Incomplete source hunter geometry layout");
            var clone=new Mesh { indexFormat=source.indexFormat };
            try
            {
                clone.vertices=source.vertices;clone.normals=source.normals;clone.uv=source.uv;clone.tangents=source.tangents;
                clone.subMeshCount=source.subMeshCount;
                for(int i=0;i<source.subMeshCount;i++)
                {
                    var descriptor=source.GetSubMesh(i);
                    if(descriptor.topology!=MeshTopology.Triangles)throw new InvalidDataException("Unsupported hunter topology");
                    clone.SetIndices(source.GetIndices(i,false),descriptor.topology,i,false,descriptor.baseVertex);
                }
                for(int i=0;i<source.subMeshCount;i++)
                {
                    var descriptor=source.GetSubMesh(i);var copied=clone.GetSubMesh(i);
                    if(copied.indexStart!=descriptor.indexStart || copied.indexCount!=descriptor.indexCount)throw new InvalidDataException("Noncompact hunter index layout requires exact raw-buffer copy");
                    clone.SetSubMesh(i,descriptor,MeshUpdateFlags.DontRecalculateBounds);
                }
                clone.bindposes=source.bindposes;clone.bounds=source.bounds;
                if(clone.HasVertexAttribute(VertexAttribute.BlendWeight) || clone.HasVertexAttribute(VertexAttribute.BlendIndices))throw new InvalidDataException("Legacy skin channels unexpectedly copied");
                return clone;
            }
            catch { DestroyOwned(clone);throw; }
        }
        static void ValidateGeometryCopy(Mesh source,Mesh clone)
        {
            if(clone.indexFormat!=source.indexFormat || Fingerprint(clone)!=MeshHash || !clone.bounds.Equals(source.bounds))throw new InvalidDataException("Geometry/indices/bounds changed during fresh-mesh weight update");
            var a=source.tangents;var b=clone.tangents;
            if(a.Length!=b.Length)throw new InvalidDataException("Tangent count changed");
            for(int i=0;i<a.Length;i++)if(!a[i].Equals(b[i]))throw new InvalidDataException("Tangent data changed");
            var sourceBind=source.bindposes;var copiedBind=clone.bindposes;
            if(sourceBind.Length!=copiedBind.Length)throw new InvalidDataException("Bind-pose count changed");
            for(int i=0;i<sourceBind.Length;i++)if(!sourceBind[i].Equals(copiedBind[i]))throw new InvalidDataException("Bind-pose data changed");
            for(int i=0;i<source.subMeshCount;i++)if(!source.GetSubMesh(i).Equals(clone.GetSubMesh(i)))throw new InvalidDataException("Submesh descriptor changed");
        }
        public static string Fingerprint(Mesh mesh)
        {
            using var sha=SHA256.Create();using var crypto=new CryptoStream(Stream.Null,sha,CryptoStreamMode.Write);
            using(var writer=new BinaryWriter(crypto,Encoding.UTF8,true))
            {
                writer.Write(mesh.vertexCount);writer.Write(mesh.subMeshCount);
                foreach(var p in mesh.vertices) { writer.Write(p.x);writer.Write(p.y);writer.Write(p.z); }
                foreach(var n in mesh.normals) { writer.Write(n.x);writer.Write(n.y);writer.Write(n.z); }
                foreach(var uv in mesh.uv) { writer.Write(uv.x);writer.Write(uv.y); }
                for(int i=0;i<mesh.subMeshCount;i++) { var indices=mesh.GetTriangles(i);writer.Write(indices.Length);foreach(int index in indices)writer.Write(index); }
            }
            crypto.FlushFinalBlock();return Hex(sha.Hash);
        }
    }
}
