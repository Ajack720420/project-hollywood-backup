using System.Collections.Generic;
using System.Linq;
using SlopCreator.Characters;
using UnityEngine;

namespace SlopCreator.CharacterCreator
{
    /// <summary>
    /// Random people for a game's streets (2026-12-01): the creator's RANDOMIZE (face, body, skin, hair: <see cref="CreatorRandomizer"/>)
    /// plus an outfit from <see cref="OutfitGenerator"/> that suits one season and one look in colors that go together. Uses the database
    /// in Resources (<see cref="SlopCharacters.Database"/>), so it works in any project set up for characters.
    /// <code>var npc = SlopNpcs.Spawn(pos, rot, season: OutfitSeason.Cold);</code>
    /// Mid-game, read a new person's hair and clothes in the background first (they load on first wear; 2026-12-04):
    /// <code>var r = SlopNpcs.Random(); var p = SlopCharacters.Preload(r); yield return p; SlopCharacters.Spawn(r, pos, rot); p.Release();</code>
    /// </summary>
    public static class SlopNpcs
    {
        /// <summary>A random person as a recipe. <paramref name="body"/> "Male" / "Female" (null = either); the same seed gives the
        /// same person.</summary>
        public static CharacterRecipe Random(string body = null, int? seed = null, OutfitSeason season = OutfitSeason.Any,
            OutfitVibe vibe = OutfitVibe.Any, string style = "")
        {
            var rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random();
            body = body == "Female" || body == "Male" ? body : rng.NextDouble() < 0.5 ? "Male" : "Female";
            var db = SlopCharacters.Database;
            var prefab = db != null ? db.PrefabFor(body) : null;
            var r = CharacterCreatorController.DefaultRecipe(body);
            r.style = style ?? "";
            int id = seed ?? rng.Next();
            r.id = "npc_" + (uint)id;
            r.displayName = "NPC " + ((uint)id % 100000);

            var meshStyles = new HashSet<string>(db != null && db.hairLibrary != null
                ? db.hairLibrary.entries.Where(e => e.bodyType == body && e.HasModel).Select(e => e.style)
                : Enumerable.Empty<string>());
            var eyes = new HashSet<string>();
            if (prefab != null && prefab.TryGetComponent<CharacterAppearance>(out var look) && look.eyeTextures != null)
                foreach (var t in look.eyeTextures)
                    if (t != null) eyes.Add(t.name.StartsWith("EyeColor_") ? t.name.Substring("EyeColor_".Length) : t.name);
            CreatorRandomizer.Fill(r, meshStyles, eyes, rng);

            var lib = prefab != null && prefab.TryGetComponent<CharacterOutfit>(out var outfit) ? outfit.library : null;
            if (lib != null)
                r.outfit = OutfitGenerator.Generate(lib, new OutfitGenerator.Request
                {
                    body = body,
                    season = season,
                    vibe = vibe,
                    hairStyle = r.hair.style,
                    hairIsMesh = meshStyles.Contains(r.hair.style),
                    available = item => item.HasModel(body), // nothing loaded: only the pieces worn load, at Spawn
                }, rng);
            return r;
        }

        /// <summary>Spawn a random person (see <see cref="Random"/>). Null if the project has no character database.</summary>
        public static GameObject Spawn(Vector3 position, Quaternion rotation, string body = null, int? seed = null,
            OutfitSeason season = OutfitSeason.Any, OutfitVibe vibe = OutfitVibe.Any, Transform parent = null) =>
            SlopCharacters.Spawn(Random(body, seed, season, vibe), position, rotation, parent);
    }
}
