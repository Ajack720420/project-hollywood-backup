using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Spawn creator characters in a game (2026-11-29). A character is the body prefab plus a <see cref="CharacterRecipe"/>
    /// (the JSON the creator saves): <c>SlopCharacters.Spawn(json, position, rotation)</c>. The result is a Humanoid
    /// (Animator with the body's avatar, facing +Z): give it your own AnimatorController. Clothing correctives (GarmentPose),
    /// lip sync (LipSyncPlayer) and the outfit all work on the spawned object as they do in the creator.
    /// </summary>
    public static class SlopCharacters
    {
        static CharacterDatabase _db;

        /// <summary>The database in Resources (null if the package was not set up: run Slop Creator > Setup This Project).</summary>
        public static CharacterDatabase Database
        {
            get
            {
                if (_db == null) _db = Resources.Load<CharacterDatabase>(CharacterDatabase.ResourceName);
                return _db;
            }
            set => _db = value;
        }

        public static GameObject Spawn(string recipeJson, Vector3 position, Quaternion rotation, Transform parent = null) =>
            Spawn(Parse(recipeJson).Find(r => r != null), position, rotation, parent);

        public static GameObject Spawn(CharacterRecipe recipe, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            var db = Database;
            if (recipe != null) Sanitize(recipe);
            if (recipe == null || db == null)
            {
                Debug.LogError("[SlopCharacters] " + (db == null ? "no SlopCharacterDatabase in Resources: run Slop Creator > Setup This Project"
                                                                  : "no recipe"));
                return null;
            }
            var prefab = db.PrefabFor(recipe.bodyType);
            if (prefab == null)
            {
                Debug.LogError($"[SlopCharacters] no {recipe.bodyType} prefab in the database");
                return null;
            }
            var go = Object.Instantiate(prefab, position, rotation, parent);
            go.name = string.IsNullOrEmpty(recipe.displayName) ? prefab.name : recipe.displayName;
            if (!go.TryGetComponent<CharacterBlendshapes>(out _)) go.AddComponent<CharacterBlendshapes>();
            CharacterRecipeApplier.Apply(go, recipe, db.hairLibrary);
            return go;
        }

        /// <summary>
        /// Starts reading the hair and clothing models these recipes wear in the background and returns at once (2026-12-04). Hairstyles
        /// and garments load when a character first wears them: spawn once the handle IsDone (or yield it in a coroutine) and Spawn has
        /// nothing left to load on the main thread. Keep the handle in a field until then; see <see cref="CharacterPreload"/>.
        /// <code>var preload = SlopCharacters.Preload(recipes); yield return preload; /* Spawn each */ preload.Release();</code>
        /// </summary>
        public static CharacterPreload Preload(IEnumerable<CharacterRecipe> recipes)
        {
            var preload = new CharacterPreload();
            var db = Database;
            if (db == null || recipes == null) return preload;
            foreach (var recipe in recipes)
            {
                if (recipe == null) continue;
                Sanitize(recipe);
                var prefab = db.PrefabFor(recipe.bodyType);
                var clothing = prefab != null && prefab.TryGetComponent<CharacterOutfit>(out var outfit) ? outfit.library : null;
                preload.Add(recipe, db.hairLibrary, clothing);
            }
            return preload;
        }

        public static CharacterPreload Preload(params CharacterRecipe[] recipes) => Preload((IEnumerable<CharacterRecipe>)recipes);

        /// <summary>
        /// Lets go of what characters that are gone left for the next one in the same look (2026-12-05): the shared fitted hair copies,
        /// strand ribbon meshes and garment copies no character wears (<see cref="HairClothPush.IdleFittedMeshes"/>,
        /// <see cref="HairStrandRenderer.IdleRibbons"/>, <see cref="GarmentCopies.IdleCopies"/>), the hair fit deltas no character uses,
        /// the hair meshes' strand data and the chain fits' stored answers (<see cref="NecklaceFit.AnswerBudgetBytes"/>). Call it on a scene
        /// change or when memory runs low (then Resources.UnloadUnusedAssets lets the hair and clothing models go too); the next character
        /// in that look makes them again.
        /// </summary>
        public static void ReleaseUnused()
        {
            HairClothPush.ReleaseUnused();
            HairStrandRenderer.ReleaseUnusedRibbons();
            HairStrandExtractor.ForgetMeshData();
            GarmentCopies.ReleaseUnused();
            NecklaceFit.ReleaseUnused();
            AnimeFace.ReleaseUnused();
        }

        /// <summary>Re-dress or re-shape a spawned character with another recipe of the same body type.</summary>
        public static void Apply(GameObject character, CharacterRecipe recipe)
        {
            if (character == null || recipe == null) return;
            Sanitize(recipe); // a hand-made recipe without shapes / hair / outfit lists threw in the applier
            CharacterRecipeApplier.Apply(character, recipe, Database != null ? Database.hairLibrary : null);
        }

        /// <summary>Every recipe in the database's preset files (single recipes and {"presets":[...]} lists).</summary>
        public static List<CharacterRecipe> Presets()
        {
            var list = new List<CharacterRecipe>();
            var db = Database;
            if (db == null) return list;
            foreach (var ta in db.presetFiles)
                if (ta != null) list.AddRange(Parse(ta.text));
            return list;
        }

        /// <summary>A preset by id (case-insensitive), or null.</summary>
        public static CharacterRecipe Preset(string id) =>
            Presets().Find(r => string.Equals(r.id, id, System.StringComparison.OrdinalIgnoreCase));

        // ------------------------------------------------------------------ the player's own character

        /// <summary>How many characters of their own a player can keep (the creator's SAVE AS CHARACTER 1 / 2).</summary>
        public const int PlayerSlots = 2;
        const string PlayerSlotKey = "slop.player_slot";

        /// <summary>Where the player's first character is kept (one recipe, this machine only).</summary>
        public static string PlayerCharacterPath => PlayerCharacterPathOf(0);

        public static string PlayerCharacterPathOf(int slot) => System.IO.Path.Combine(Application.persistentDataPath, "SlopCreator",
            slot <= 0 ? "player_character.json" : $"player_character_{slot + 1}.json");

        /// <summary>Raised when the player's character is set, switched or cleared.</summary>
        public static event System.Action PlayerCharacterChanged;

        /// <summary>The slot the player plays as (0 or 1), or -1 for none of their own.</summary>
        public static int PlayerSlot => Mathf.Clamp(PlayerPrefs.GetInt(PlayerSlotKey, 0), -1, PlayerSlots - 1);

        /// <summary>Play as the character in this slot (-1 = none of them; the saved characters stay).</summary>
        public static void SelectPlayerCharacter(int slot)
        {
            slot = Mathf.Clamp(slot, -1, PlayerSlots - 1);
            if (slot == PlayerSlot) return;
            StoreSlot(slot);
            PlayerCharacterChanged?.Invoke();
        }

        static void StoreSlot(int slot) { PlayerPrefs.SetInt(PlayerSlotKey, slot); PlayerPrefs.Save(); }

        /// <summary>Make this recipe the character the player plays as, in the slot they play now (or the first).</summary>
        public static void SetPlayerCharacter(CharacterRecipe recipe) => SetPlayerCharacter(recipe, Mathf.Max(0, PlayerSlot));

        /// <summary>Keep this recipe in a slot and play as it.</summary>
        public static void SetPlayerCharacter(CharacterRecipe recipe, int slot)
        {
            slot = Mathf.Clamp(slot, 0, PlayerSlots - 1);
            var path = PlayerCharacterPathOf(slot);
            if (recipe != null)
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                System.IO.File.WriteAllText(path, recipe.ToJson(true));
                StoreSlot(slot);
            }
            else
            {
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
                if (slot == PlayerSlot) StoreSlot(-1);
            }
            PlayerCharacterChanged?.Invoke();
        }

        /// <summary>The character the player plays as, or null when none was chosen.</summary>
        public static CharacterRecipe PlayerCharacter() => PlayerCharacter(PlayerSlot);

        /// <summary>The character kept in a slot, or null.</summary>
        public static CharacterRecipe PlayerCharacter(int slot)
        {
            if (slot < 0 || slot >= PlayerSlots) return null;
            var path = PlayerCharacterPathOf(slot);
            if (!System.IO.File.Exists(path)) return null;
            try { return Parse(System.IO.File.ReadAllText(path)).Find(r => r != null); }
            catch (System.Exception e) { Debug.LogWarning("[SlopCharacters] could not read " + path + ": " + e.Message); return null; }
        }

        /// <summary>Delete the character the player plays as.</summary>
        public static void ClearPlayerCharacter() { if (PlayerSlot >= 0) SetPlayerCharacter(null, PlayerSlot); }

        /// <summary>
        /// A recipe packed small enough to send to other players (gzip + base64, about 1-2 KB for a dressed character). The
        /// photo data (personal face, photo skin, photo beard) is left out: it is somebody's likeness and runs to 100+ KB.
        /// </summary>
        public static string Pack(CharacterRecipe recipe)
        {
            if (recipe == null) return "";
            var copy = CharacterRecipe.FromJson(recipe.ToJson(false));
            copy.personalFace = new PersonalFaceSetting();
            copy.photoSkin = new PhotoSkinSetting();
            copy.photoBeard = new PhotoBeardSetting();
            if (copy.beard != null && copy.beard.style == "photo") copy.beard.style = "";
            var raw = System.Text.Encoding.UTF8.GetBytes(copy.ToJson(false));
            using var ms = new System.IO.MemoryStream();
            using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Optimal, true)) gz.Write(raw, 0, raw.Length);
            return System.Convert.ToBase64String(ms.ToArray());
        }

        /// <summary>The recipe from <see cref="Pack"/>, or null.</summary>
        public static CharacterRecipe Unpack(string packed)
        {
            if (string.IsNullOrEmpty(packed)) return null;
            try
            {
                using var input = new System.IO.MemoryStream(System.Convert.FromBase64String(packed));
                using var gz = new System.IO.Compression.GZipStream(input, System.IO.Compression.CompressionMode.Decompress);
                using var reader = new System.IO.StreamReader(gz, System.Text.Encoding.UTF8);
                return Parse(reader.ReadToEnd()).Find(r => r != null);
            }
            catch (System.Exception e) { Debug.LogWarning("[SlopCharacters] bad packed recipe: " + e.Message); return null; }
        }

        /// <summary>One recipe or a {"presets":[...]} list, with missing parts filled in (same rules as the creator).</summary>
        public static List<CharacterRecipe> Parse(string json)
        {
            var list = new List<CharacterRecipe>();
            if (string.IsNullOrEmpty(json)) return list;
            var text = json.TrimStart((char)0xFEFF, ' ', (char)10, (char)13, (char)9);
            if (text.Contains("\"presets\""))
            {
                var many = JsonUtility.FromJson<CharacterRecipeList>(text);
                if (many?.presets != null) list.AddRange(many.presets);
            }
            else if (text.StartsWith("{")) list.Add(CharacterRecipe.FromJson(text));
            list.RemoveAll(r => r == null);
            foreach (var r in list) Sanitize(r);
            return list;
        }

        // the creator's CharacterCreatorController.Sanitize (older and hand-written recipes leave parts out)
        static void Sanitize(CharacterRecipe r)
        {
            // "female" written by hand is a woman too (the code everywhere compares with "Female")
            r.bodyType = string.Equals(r.bodyType?.Trim(), "Female", System.StringComparison.OrdinalIgnoreCase) ? "Female" : "Male";
            r.hair ??= new HairSettings();
            r.beard ??= new BeardSettings();
            r.shapes ??= new List<ShapeValue>();
            r.personalFace ??= new PersonalFaceSetting();
            r.photoSkin ??= new PhotoSkinSetting();
            r.photoBeard ??= new PhotoBeardSetting();
            r.decals ??= new List<DecalSetting>();
            r.outfit ??= new List<OutfitSetting>();
            r.outfitIdeas ??= new List<string>();
            r.accessories ??= new List<string>();
            r.build ??= "";
            if (r.heightScale <= 0f) r.heightScale = 1f;
            LiteEdition.Fit(r); // a lite project: what it left out -> what it has
        }
    }
}
