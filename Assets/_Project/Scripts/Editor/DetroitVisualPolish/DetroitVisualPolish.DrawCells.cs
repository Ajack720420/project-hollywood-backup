#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        sealed class CellCut
        {
            public MeshRenderer renderer;
            public Mesh original;
            public Vector3[] worldVertices;
            public int[] triangles;
            public readonly HashSet<int> removed=new HashSet<int>();
        }
        static readonly Dictionary<MeshRenderer,CellCut> cuts=new Dictionary<MeshRenderer,CellCut>();
        static MeshRenderer[] drawCells;

        static void RestoreDrawCells()
        {
            if(!File.Exists(CutFile)) return;
            foreach(var line in File.ReadAllLines(CutFile))
            {
                var parts=line.Split('\t');if(parts.Length!=2) continue;
                var r=Resolve<MeshRenderer>(parts[0]);var mesh=Resolve<Mesh>(parts[1]);
                // A later full draw-merge may have superseded this cell. Do not recreate an obsolete cell.
                if(r && mesh) r.GetComponent<MeshFilter>().sharedMesh=mesh;
            }
        }

        static void BeginDrawCuts()
        {
            cuts.Clear();
            var merged=GameObject.Find(StaticDrawMerge.RootName);
            drawCells=merged?merged.GetComponentsInChildren<MeshRenderer>():Array.Empty<MeshRenderer>();
        }

        // Imported meshes retain their original metre coordinates; merged meshes use Low compression (sub-millimetre
        // at a draw cell's scale). Every removed triangle must match all three source vertices AND its material. There
        // are no bounding-box deletions, which could erase neighbouring trim or ground.
        static void CutSourceFromDrawCells(MeshRenderer source)
        {
            const float tolerance=.006f;
            var mesh=source.GetComponent<MeshFilter>().sharedMesh;var sourceVertices=mesh.vertices;
            var bound=source.bounds;bound.Expand(.04f);
            var lower=bound.min;var upper=bound.max;
            int total=0;
            for(int sub=0;sub<mesh.subMeshCount && sub<source.sharedMaterials.Length;sub++)
            {
                var indices=mesh.GetTriangles(sub);if(indices.Length==0) continue;
                var points=new Dictionary<Vector3Int,List<Vector3>>();
                Vector3Int Key(Vector3 p)=>new Vector3Int(Mathf.FloorToInt(p.x/tolerance),Mathf.FloorToInt(p.y/tolerance),Mathf.FloorToInt(p.z/tolerance));
                foreach(int index in indices.Distinct())
                {
                    var p=source.transform.TransformPoint(sourceVertices[index]);var k=Key(p);
                    if(!points.TryGetValue(k,out var bucket)) points[k]=bucket=new List<Vector3>(); bucket.Add(p);
                }
                bool Matches(Vector3 p)
                {
                    var k=Key(p);
                    for(int x=-1;x<=1;x++) for(int y=-1;y<=1;y++) for(int z=-1;z<=1;z++)
                        if(points.TryGetValue(k+new Vector3Int(x,y,z),out var pp))
                            foreach(var v in pp) if((p-v).sqrMagnitude<tolerance*tolerance) return true;
                    return false;
                }
                int matched=0;
                foreach(var r in drawCells.Where(r=>r.enabled && r.bounds.Intersects(bound) && r.sharedMaterial==source.sharedMaterials[sub]))
                {
                    if(!cuts.TryGetValue(r,out var cut))
                    {
                        var original=r.GetComponent<MeshFilter>().sharedMesh;
                        cut=new CellCut {renderer=r,original=original,triangles=original.triangles,
                            worldVertices=original.vertices.Select(v=>r.transform.TransformPoint(v)).ToArray()};
                        cuts[r]=cut;
                    }
                    for(int i=0;i<cut.triangles.Length;i+=3)
                    {
                        if(cut.removed.Contains(i/3)) continue;
                        // One cabinet trim must not perform 27-cell vertex searches for every
                        // unrelated triangle in a 24 m draw batch. This conservative early bound
                        // keeps the same exact vertex/material match and its complete-count check.
                        var point=cut.worldVertices[cut.triangles[i]];
                        if(point.x<lower.x||point.x>upper.x||point.y<lower.y||point.y>upper.y||point.z<lower.z||point.z>upper.z) continue;
                        if(Matches(cut.worldVertices[cut.triangles[i]]) && Matches(cut.worldVertices[cut.triangles[i+1]]) && Matches(cut.worldVertices[cut.triangles[i+2]]))
                        {cut.removed.Add(i/3);matched++;}
                    }
                }
                if(matched!=indices.Length/3) throw new InvalidOperationException($"Draw-cell replacement mismatch for {PathOf(source.transform)} submesh {sub}: {matched} of {indices.Length/3} triangles.");
                total+=matched;
            }
            report.Add($"Exact draw-cell removal: {source.name} at {source.transform.position:F2}: {total} source triangles.");
        }

        static void FinishDrawCuts()
        {
            var record=new List<string>(); int removed=0;
            foreach(var cut in cuts.Values.Where(c=>c.removed.Count>0))
            {
                var mesh=new Mesh {name=cut.original.name+" — obsolete props removed"};
                var vv=cut.original.vertices;var nn=cut.original.normals;var uv=cut.original.uv;var tt=cut.original.tangents;
                var vout=new List<Vector3>();var nout=new List<Vector3>();var uout=new List<Vector2>();var tout=new List<Vector4>();
                var triangles=new List<int>();var map=new Dictionary<int,int>();
                for(int i=0;i<cut.triangles.Length;i++)
                {
                    if(cut.removed.Contains(i/3)) continue;
                    int old=cut.triangles[i];
                    if(!map.TryGetValue(old,out var at))
                    {
                        at=vout.Count;map[old]=at;vout.Add(vv[old]);
                        nout.Add(nn.Length==vv.Length?nn[old]:Vector3.up);uout.Add(uv.Length==vv.Length?uv[old]:Vector2.zero);
                        tout.Add(tt.Length==vv.Length?tt[old]:new Vector4(1,0,0,1));
                    }
                    triangles.Add(at);
                }
                mesh.indexFormat=vout.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16;
                mesh.SetVertices(vout);mesh.SetNormals(nout);mesh.SetUVs(0,uout);mesh.SetTangents(tout);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();
                string id=GlobalObjectId.GetGlobalObjectIdSlow(cut.renderer).ToString();
                string hash;
                using(var sha=System.Security.Cryptography.SHA256.Create()) hash=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id))).Replace("-","").Substring(0,20);
                cut.renderer.GetComponent<MeshFilter>().sharedMesh=SaveMesh(mesh,"Cut_"+hash);
                record.Add(id+"\t"+GlobalObjectId.GetGlobalObjectIdSlow(cut.original));removed+=cut.removed.Count;
            }
            File.WriteAllLines(CutFile,record);
            report.Add($"Draw cells: removed {removed:N0} obsolete source triangles from {record.Count} existing material cells; other geometry preserved.");
        }
    }
}
#endif
