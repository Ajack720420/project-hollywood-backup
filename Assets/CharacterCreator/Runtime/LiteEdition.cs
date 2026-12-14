using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// The LITE edition of the creator (2026-12-09, for Project Hollywood): fewer hairstyles, beards and clothes, no anime. A project
    /// is lite when it has Resources/SlopLite.json (a copy of Editor/Lite/lite_plan.json, put there by tools/lite/lite_install.py or
    /// the lite package); the Slop Creator project has none and nothing here does anything. The hair and clothing libraries of a lite
    /// project only list what it has (Editor/LiteBuild.Prune); this class covers the rest: characters made in the full creator (presets,
    /// share codes, other players, photo matches) wear the nearest thing the lite edition has instead of going bald or undressed.
    /// </summary>
    public static class LiteEdition
    {
        public const string ResourceName = "SlopLite";

        [Serializable]
        public class Swap
        {
            public string kind = "";   // hair | beard | clothing
            public string from = "", to = "";
            public string body = "";   // Male | Female | empty = both
        }

        [Serializable]
        public class Plan
        {
            public List<string> hair_cut = new List<string>(), male_hair_cut = new List<string>(), anime_cut = new List<string>();
            public List<string> beard_cut = new List<string>(), clothing_cut = new List<string>(), fit_keep = new List<string>();
            public List<string> folders_cut = new List<string>();
            public bool anime, drapes;
            public List<Swap> swaps = new List<Swap>();

            public bool CutsHair(string style, string body) =>
                hair_cut.Contains(style) || anime_cut.Contains(style) || (body == "Male" && male_hair_cut.Contains(style));
        }

        static Plan _plan;
        static bool _read;

        /// <summary>The plan of this project, or null (the full creator). Settable for tests; null reads the project's own again.</summary>
        public static Plan Current
        {
            get
            {
                if (!_read)
                {
                    _read = true;
                    var text = Resources.Load<TextAsset>(ResourceName);
                    _plan = text != null ? JsonUtility.FromJson<Plan>(text.text) : null;
                }
                return _plan;
            }
            set { _plan = value; _read = value != null; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() { _plan = null; _read = false; } // play mode without a domain reload

        public static bool Active => Current != null;
        public static bool HasAnime => Current == null || Current.anime;
        public static bool HasBeard(string style) => Current == null || !Current.beard_cut.Contains(style);

        /// <summary>Swaps what the lite edition left out for what it has, in place. Nothing in the full creator.</summary>
        public static void Fit(CharacterRecipe r)
        {
            var plan = Current;
            if (plan == null || r == null) return;
            if (!plan.anime) r.style = "";
            if (r.hair != null)
            {
                if (plan.CutsHair(r.hair.style, r.bodyType)) r.hair.style = To(plan, "hair", r.hair.style, r.bodyType) ?? r.hair.style;
                if (!plan.drapes) r.hair.drape = "";
            }
            if (r.beard != null && plan.beard_cut.Contains(r.beard.style)) r.beard.style = To(plan, "beard", r.beard.style, r.bodyType) ?? "";
            if (r.outfit == null || !r.outfit.Any(o => o != null && plan.clothing_cut.Contains(o.id))) return;
            foreach (var o in r.outfit)
            {
                if (o == null || !plan.clothing_cut.Contains(o.id)) continue;
                o.id = To(plan, "clothing", o.id, r.bodyType);
                o.colorway = ""; // the other piece's colorways have other names
            }
            var seen = new HashSet<string>();
            r.outfit.RemoveAll(o => o == null || string.IsNullOrEmpty(o.id) || !seen.Add(o.id));
        }

        static string To(Plan plan, string kind, string from, string body) =>
            (plan.swaps.Find(s => s.kind == kind && s.from == from && s.body == body)
             ?? plan.swaps.Find(s => s.kind == kind && s.from == from && string.IsNullOrEmpty(s.body)))?.to;
    }
}
