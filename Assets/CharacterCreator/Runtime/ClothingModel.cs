using System;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// One garment model (one body, one cut), kept in a Resources folder (<c>Characters/Resources/SlopClothing/&lt;Body&gt;/&lt;file&gt;.asset</c>,
    /// written by ArtLibraries.BuildClothing through ClothingModels.Index) so it can be loaded on its own. The <see cref="ClothingLibrary"/>
    /// names it by that path instead of holding the model: loading the library, the body prefabs and the character database loads no
    /// garment, a character's clothes are loaded when they are worn (<see cref="ClothingLibrary.Item.Model"/>), and
    /// Resources.UnloadUnusedAssets lets them go again once nobody wears them. (2026-12-04, work/clothing_memory/STATUS.md: with the
    /// models referenced directly, every body prefab brought all 289 garment models in, 2.7 GB.) The hair models work the same way
    /// (<see cref="HairModel"/>).
    /// Heavy pieces (shoes, jewelry: tens of thousands of vertices) also carry their lower levels of detail (2026-12-06,
    /// work/lod/STATUS.md): smaller meshes made from the model's own by Editor/ClothLods.cs, stored as sub-assets of this asset and
    /// switched by <see cref="ClothLod"/> by how big the character is on screen.
    /// </summary>
    public class ClothingModel : ScriptableObject
    {
        public GameObject model;

        /// <summary>A lower level of detail for one renderer of the model.</summary>
        [Serializable]
        public class Lod
        {
            [Tooltip("The model's SkinnedMeshRenderer this belongs to (its name in the FBX)")]
            public string renderer;
            [Tooltip("Vertices of the model's own mesh: the LODs are only used on a renderer that still wears that mesh")]
            public int fullVertices;
            [Tooltip("Lower levels, most detailed first: same bones, same blend shapes in the same order, fewer vertices and triangles")]
            public Mesh[] meshes = Array.Empty<Mesh>();
            [Tooltip("Triangles of each level (the model's own mesh first), for reports")]
            public int[] triangles = Array.Empty<int>();
        }

        public Lod[] lods = Array.Empty<Lod>();

        [Tooltip("What the lods were made from (Editor/ClothLods.cs): the model file's hash and the builder's version")]
        public string lodStamp = "";

        [Tooltip("Far levels as index lists into the model's own meshes (Editor/HairFarLodBuilder.cs; ClothLod builds the meshes at run time)")]
        public TextAsset farLods;
        [Tooltip("What farLods were made from")]
        public string farStamp = "";
    }
}
