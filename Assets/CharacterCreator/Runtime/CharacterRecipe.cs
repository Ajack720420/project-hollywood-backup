using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// A saved character: everything the creator needs to rebuild it. Plain JSON (JsonUtility), same
    /// schema as prompts/gemini-tasks.md so AI-written preset lists load directly.
    /// </summary>
    [Serializable]
    public class CharacterRecipe
    {
        public string id = "new_character";
        public string displayName = "New Character";
        public string bodyType = "Male"; // "Male" | "Female"
        // optional: the art style (ArtStyles: "realistic" | "anime"). The same character in another look: same sliders, hair and clothes,
        // drawn cel shaded with outlines and an anime face offset on top. Empty = realistic (older recipes leave it out).
        public string style = "";
        public int age = 24;
        public string neighborhood = "";
        public string archetype = "";
        public string bio = "";
        public float heightScale = 1f;
        // optional: the body build (CreatorCatalog.BodyTypes: skinny | average | muscular | heavy), kept in step with the body sliders,
        // which hold the actual shape. Empty = older recipes (read from the sliders: CreatorCatalog.ClassifyBuild)
        public string build = "";

        public float skinTone = 0.75f;   // 0 very fair .. 1 very deep
        public float undertone = 0.2f;   // -1 cool .. +1 warm
        public float redness = 0.25f;    // cheek/nose flush
        public float lipTint = 0f;       // -1 lighter/pinker .. +1 darker
        public float oiliness = 0.5f;    // 0 matte .. 1 shiny
        public float roughness = 0f;     // -1 smoother / dewy .. +1 rougher / matte (0 = as tuned; optional, older recipes leave it out)
        public string eyeColor = "DarkBrown";

        public HairSettings hair = new HairSettings();
        public BeardSettings beard = new BeardSettings();
        public List<ShapeValue> shapes = new List<ShapeValue>();
        // optional: a person's own face shape on top of the sliders, from Photo Match (PersonalFace)
        public PersonalFaceSetting personalFace = new PersonalFaceSetting();
        // optional (men): the person's own skin details, brow hair and lip color, from Photo Match (CharacterDecals)
        public PhotoSkinSetting photoSkin = new PhotoSkinSetting();
        // optional (men): the facial hair in the photo (PhotoBeard), worn when beard.style is "photo"
        public PhotoBeardSetting photoBeard = new PhotoBeardSetting();
        // optional: tattoos, freckles, beauty marks, scars, wrinkles on the skin (SkinDecalLibrary)
        public List<DecalSetting> decals = new List<DecalSetting>();
        // optional: clothing (ClothingLibrary). Items without a model yet are kept but not shown
        public List<OutfitSetting> outfit = new List<OutfitSetting>();
        public List<string> outfitIdeas = new List<string>();
        public List<string> accessories = new List<string>();

        public static CharacterRecipe FromJson(string json) => JsonUtility.FromJson<CharacterRecipe>(json);
        public string ToJson(bool pretty = true) => JsonUtility.ToJson(this, pretty);
    }

    [Serializable]
    public class HairSettings
    {
        public string style = "bald";   // a HairLibrary style (braids, locs, afros...) adds a hair mesh; others are painted only
        public float density = 0f;      // short hair painted on the scalp: 0 bald .. 1 full (under a mesh style it is scaled by the style)
        public float fadeHeight = 0.35f;
        public float fadeMin = 0f;      // 0 skin fade .. 0.6 taper
        // optional (men's hair pass): per-azimuth fade profile ("even" | "drop" | "burst" | "temple"). Empty = "even"
        public string fadeShape = "";
        // optional: razor hard part cut into the fade / scalp ("none" | "left" | "right"). Empty = "none"
        public string hardPart = "";
        // optional: shaved side fade design ("none" | "one_line" | "two_lines" | "lightning" | "swoosh"). Empty = "none"
        public string design = "";
        public float waves = 0f;        // 360 / 720 waves
        public float lineUp = 0.6f;     // 0 natural hairline .. 1 fresh barbershop line-up (sharp edge + squared temple corner)
        // optional: hairline height, -1 low .. +1 high / receding (about +-1.1 cm around the default; 0 = default, older
        // recipes leave it out). Moves the painted hairline; mesh styles follow via HairlineUp / HairlineDown
        public float hairline = 0f;
        // optional: hairline shape ("natural" | "straight" | "rounded" | "widows_peak" | "receding"). Empty = "natural"
        public string hairlineShape = "";
        public string color = "#0d0b0a";
        // optional: dyed tips on strands/twists/locs/curly tops (sRGB hex; empty = off) and tip length (0..0.85)
        public string tipColor = "";
        public float tipLength = 0f;
        // optional (hair fit pass, 2026-12-02): how long hanging hair is worn (HairDrapes: "back" swept behind the shoulders, "front" over
        // both shoulders, "left" / "right" over one shoulder). Empty = the style's own default. Styles without drape variants ignore it
        public string drape = "";
        // optional (revertable strand hair system, 2026-12-02): "" = global default (HairStrandSystem.GlobalMode), "strands" = individual
        // GPU strands + per-strand XPBD physics, "hybrid" = legacy core + strands/flyaways/edges, "legacy" = original cards/tubes + 15-node HairSway
        public string strandMode = "";
        // optional: individual-strand hairline baby hairs & laid edges ("" / "auto" | "laid" | "natural" | "none")
        public string edges = "";
        // optional: 3D backlit flyaway strand intensity (0..1; negative = automatic default)
        public float flyaways = -1f;
    }

    [Serializable]
    public class BeardSettings
    {
        // optional: none | stubble | goatee | full | chinstrap (BeardStyles). Picks the volumetric beard model
        // (Hair/beard_<style>.fbx) when one is imported; empty = guessed from the zones below (older recipes)
        public string style = "";
        public float mustache;
        public float chin;
        public float jaw;
        public float density;           // 0 clean, 0.3 stubble, 1 full short beard
        public string color = "#0d0b0a";
        // optional: 5 o'clock shaving shadow over the shaved beard area, 0 none .. 1 heavy. Negative (or left out by
        // older recipes) = automatic: men 0.4, women 0
        public float shadow = -1f;

        public const float AutoShadowMale = 0.6f; // 0.4 hardly showed on deep skin (male realism pass, 2026-11-24)

        /// <summary>The shaving shadow to show for a body type (resolves the automatic value).</summary>
        public float ResolveShadow(string bodyType) => shadow >= 0f ? Mathf.Clamp01(shadow) : bodyType == "Female" ? 0f : AutoShadowMale;
    }

    /// <summary>One decal on the skin.</summary>
    [Serializable]
    public class DecalSetting
    {
        public string id;               // SkinDecalLibrary
        public string placement = "";   // DecalPlacements id; empty = the decal's own default spot
        public float x, y;              // moved along the skin, cm (right / up in the art)
        public float rotation;          // degrees, counterclockwise
        public float scale = 1f;
        public float opacity = 1f;

        public DecalSetting Clone() => (DecalSetting)MemberwiseClone();
    }

    /// <summary>One piece of clothing.</summary>
    [Serializable]
    public class OutfitSetting
    {
        public string id;               // ClothingLibrary
        public string colorway = "";    // empty = the item's first
        public string fit = "";        // empty = the garment's original cut
        public string sock = "";       // sock colour (sRGB hex) on shoes that come with socks; empty = the white crew sock
        public string sockStyle = "";  // "" = plain crew, "striped" = two stripes at the top, "noshow" = no sock seen (CreatorCatalog.SockStyles)
        public string sockStripe = ""; // stripe colour (sRGB hex) for "striped"; empty = CreatorCatalog.DefaultSockStripe
    }

    /// <summary>A personal face (tools/photo_match/personal_field.py writes it, Runtime/PersonalFace.cs shows it).</summary>
    [Serializable]
    public class PersonalFaceSetting
    {
        public int version = 1;
        public string head = "";        // id of the control points it was made with: another head ignores it
        public float strength = 1f;     // 0 = sliders only .. 1 = the photo's face
        public string coefs = "";       // base64, empty = none
        public string body = "";        // the body it was made for; empty = Male (recipes from before women had one)

        public bool Has => !string.IsNullOrEmpty(coefs);

        /// <summary>The recipe's personal face when it belongs on its body, else null.</summary>
        public static PersonalFaceSetting Of(CharacterRecipe r)
        {
            if (r?.personalFace == null || !r.personalFace.Has) return null;
            return (r.personalFace.body == "Female") == (r.bodyType == "Female") ? r.personalFace : null;
        }
        public PersonalFaceSetting Clone() => (PersonalFaceSetting)MemberwiseClone();
    }

    /// <summary>A person's own skin (tools/photo_match/photo_skin.py writes it): a color-multiplier map over the face's part of the
    /// body texture, drawn under the decals, and the lips' average color against the game's own lips.</summary>
    [Serializable]
    public class PhotoSkinSetting
    {
        public int version = 1;
        public float strength = 1f;             // 0 = off .. 1 = as in the photo
        public Vector4 rect;                    // where the map sits in the body's UVs: lower left, size (JsonUtility can't read a Rect)
        public Vector3 lips = Vector3.one;      // linear multiplier of the lip color
        public float brows;                     // 0..1: the map holds the person's own brows, the game's brow strands step back for them
        public string jpg = "";                 // base64 JPEG, RGB = multiplier x0.5; empty = none
        public string body = "";                // the head it was made for; empty = Male (recipes from before women had one)

        public bool Has => !string.IsNullOrEmpty(jpg);

        /// <summary>The recipe's photo skin when it belongs on its body (the two heads' lids, lips and brows sit elsewhere), else null.</summary>
        public static PhotoSkinSetting Of(CharacterRecipe r)
        {
            if (r?.photoSkin == null || !r.photoSkin.Has) return null;
            bool female = r.photoSkin.body == "Female";
            return female == (r.bodyType == "Female") ? r.photoSkin : null;
        }
        public PhotoSkinSetting Clone() => (PhotoSkinSetting)MemberwiseClone();
    }

    /// <summary>The facial hair in a person's photo (tools/photo_match/photo_beard.py writes it, PhotoBeard wears it): a map over the face's
    /// part of the body texture. R = the hair's paint (skin multiplier), G = coverage, B = length / maxLength.</summary>
    [Serializable]
    public class PhotoBeardSetting
    {
        public int version = 1;
        public float strength = 1f;             // 0 = shaved .. 1 = as in the photo
        public float length = 1f;               // 0 = trimmed to the skin .. 1 = as in the photo .. 2
        public Vector4 rect;                    // where the map sits in the body's UVs: lower left, size
        public float maxLength = 0.032f;        // meters
        public string jpg = "";                 // base64 JPEG, empty = none

        public bool Has => !string.IsNullOrEmpty(jpg) && rect.z > 0f && rect.w > 0f;
        public PhotoBeardSetting Clone() => (PhotoBeardSetting)MemberwiseClone();
    }

    [Serializable]
    public class ShapeValue
    {
        public string name;
        public float value;
    }

    [Serializable]
    public class CharacterRecipeList
    {
        public List<CharacterRecipe> presets = new List<CharacterRecipe>();
    }
}
