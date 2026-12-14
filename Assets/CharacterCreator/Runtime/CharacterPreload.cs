using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Hair and clothing models read in the background before characters are spawned (2026-12-04, work/clothing_memory/STATUS.md).
    /// The libraries hold paths, not models (<see cref="HairModel"/>, <see cref="ClothingModel"/>): a hairstyle or garment loads when a
    /// character first wears it, on the main thread, which is a stall when NPCs walk in mid-game wearing pieces nobody wears yet. Start a
    /// preload a little ahead of the spawn and spawn once it is done:
    /// <code>
    /// var preload = SlopCharacters.Preload(recipes);              // starts reading, returns at once
    /// yield return preload;                                        // in a coroutine (or check preload.IsDone each frame)
    /// foreach (var r in recipes) SlopCharacters.Spawn(r, pos, rot); // nothing left to load on the main thread
    /// preload.Release();                                           // the characters keep what they wear loaded themselves
    /// </code>
    /// The handle keeps what it read in memory until <see cref="Release"/>: keep it in a field while you wait, or
    /// Resources.UnloadUnusedAssets (a scene load calls it) may free models no character wears yet. Only the models' loading moves off the
    /// main thread; what a character measures on its first wear of a combination (tucks, layer trims, hair over the top) still runs at Spawn.
    /// </summary>
    public sealed class CharacterPreload : CustomYieldInstruction
    {
        readonly List<ResourceRequest> _requests = new List<ResourceRequest>();
        readonly List<string> _paths = new List<string>();
        readonly HashSet<string> _keys = new HashSet<string>();
        readonly List<Object> _loaded = new List<Object>(); // the HairModel / ClothingModel read: held until Release
        int _generation; // Release starts a new one: a read still in flight from before it must not be held again

        public override bool keepWaiting => !IsDone;

        /// <summary>Everything asked for has been read (at once when it was all in memory already).</summary>
        public bool IsDone
        {
            get
            {
                foreach (var r in _requests)
                    if (!r.isDone) return false;
                return true;
            }
        }

        /// <summary>0..1 over the models asked for (1 when there were none).</summary>
        public float Progress
        {
            get
            {
                if (_requests.Count == 0) return 1f;
                float sum = 0f;
                foreach (var r in _requests) sum += r.isDone ? 1f : r.progress;
                return sum / _requests.Count;
            }
        }

        /// <summary>The Resources paths asked for (each hair and garment model once).</summary>
        public IReadOnlyList<string> Paths => _paths;

        /// <summary>The models read so far.</summary>
        public List<GameObject> Models
        {
            get
            {
                var list = new List<GameObject>();
                foreach (var o in _loaded)
                {
                    var m = ModelOf(o);
                    if (m != null) list.Add(m);
                }
                return list;
            }
        }

        /// <summary>Reads what the recipe wears: its hairstyle in its drape, its beard model and every garment of its outfit in its cut.</summary>
        public void Add(CharacterRecipe recipe, HairLibrary hair, ClothingLibrary clothing)
        {
            if (recipe == null) return;
            string body = string.Equals(recipe.bodyType, "Female", System.StringComparison.OrdinalIgnoreCase) ? "Female" : "Male";
            if (hair != null)
            {
                Add(HairDrapes.Source(hair, recipe.hair?.style, body, recipe.hair?.drape)?.resource, typeof(HairModel));
                var beard = recipe.bodyType == body ? recipe : CharacterRecipe.FromJson(recipe.ToJson(false)); // the library's own body name
                if (beard != recipe) beard.bodyType = body;
                Add(CharacterRecipeApplier.BeardSource(hair, beard)?.resource, typeof(HairModel));
            }
            if (clothing != null && recipe.outfit != null)
                foreach (var set in recipe.outfit)
                {
                    var item = set != null ? clothing.Find(set.id) : null;
                    if (item != null && item.Fits(body)) Add(item.Resource(body, set.fit), typeof(ClothingModel));
                }
        }

        /// <summary>Reads one HairModel or ClothingModel (a Resources path; asked once however often it is added).</summary>
        public void Add(string path, System.Type type)
        {
            if (string.IsNullOrEmpty(path) || type == null || !_keys.Add(type.Name + ":" + path)) return;
            _paths.Add(path);
            var request = Resources.LoadAsync(path, type);
            _requests.Add(request);
            // hold what was read (completed runs at once when the request is already done)
            int generation = _generation;
            request.completed += op =>
            {
                if (generation != _generation) return; // released meanwhile
                if (op is ResourceRequest r && r.asset != null && !_loaded.Contains(r.asset)) _loaded.Add(r.asset);
            };
        }

        /// <summary>Finishes now what is still being read (a stall, like loading at Spawn): editor tools, tests, a loading screen's end.</summary>
        public void Finish()
        {
            foreach (var r in _requests)
            {
                var asset = r.asset; // reading asset before isDone completes the load on this thread
                if (asset != null && !_loaded.Contains(asset)) _loaded.Add(asset);
            }
        }

        /// <summary>Lets go of what was read: models no character wears go at the next Resources.UnloadUnusedAssets.</summary>
        public void Release()
        {
            _generation++;
            _requests.Clear();
            _paths.Clear();
            _keys.Clear();
            _loaded.Clear();
        }

        static GameObject ModelOf(Object o) => o is ClothingModel c ? c.model : o is HairModel h ? h.model : null;
    }
}
