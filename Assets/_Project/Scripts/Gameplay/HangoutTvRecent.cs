using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>Something the hangout TV showed: its address and, once the page said, its title.</summary>
    [Serializable]
    public sealed class HangoutTvRecentItem
    {
        public string url = "", title = "";
    }

    /// <summary>The saved RECENT list. Public fields only, so JsonUtility can store it.</summary>
    [Serializable]
    public sealed class HangoutTvRecentData
    {
        public List<HangoutTvRecentItem> items = new List<HangoutTvRecentItem>();
    }

    /// <summary>
    /// This phone's RECENT list on the hangout TV remote: the last few things the room watched, newest first, so one tap
    /// puts one back on for everyone. Kept on this device only. Sign-in and checkout pages and addresses with a secret in
    /// them are never kept, and a recent address goes through the same checks as a typed one when it is put back on.
    /// </summary>
    public static class HangoutTvRecent
    {
        public const string PrefKey = "ph.hangoutTv.recent";
        public const int Max = 8, MaxTitleChars = 70;

        private static List<HangoutTvRecentItem> _items;
        private static List<HangoutTvRecentItem> Items => _items ??= Load();

        /// <summary>Newest first.</summary>
        public static IReadOnlyList<HangoutTvRecentItem> List => Items;

        // Statics survive entering play mode when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() => _items = null;

        /// <summary>The room's TV is showing this (and, once known, the page's title). Saved only when the list changes.</summary>
        public static void Watched(string url, string title)
        {
            if (Remember(Items, url, title)) Save();
        }

        public static void Clear()
        {
            Items.Clear();
            Save();
        }

        /// <summary>
        /// Puts the page at the top of the list (moving it up if it's already there, keeping its title until a new one is
        /// known) and drops the oldest past <see cref="Max"/>. Returns false, changing nothing, for an address the TV
        /// wouldn't open, a private page, or the page already on top with nothing new to say.
        /// </summary>
        public static bool Remember(List<HangoutTvRecentItem> items, string url, string title)
        {
            if (items == null || !HangoutTvRules.CleanUrl(url, out string clean) || HangoutTvRules.PrivatePage(clean)) return false;
            string name = CleanTitle(title);
            int at = -1;
            for (int i = 0; i < items.Count; i++)
                if (items[i] != null && HangoutTvRules.SamePage(items[i].url, clean)) { at = i; break; }
            if (at == 0 && (name.Length == 0 || items[0].title == name)) return false;
            string kept = at >= 0 ? items[at].title : "";
            if (at >= 0) items.RemoveAt(at);
            items.Insert(0, new HangoutTvRecentItem { url = clean, title = name.Length > 0 ? name : kept });
            if (items.Count > Max) items.RemoveRange(Max, items.Count - Max);
            return true;
        }

        /// <summary>A saved list rebuilt through <see cref="Remember"/>: bad, private and repeated entries go, newest kept.</summary>
        public static List<HangoutTvRecentItem> Sanitize(IList<HangoutTvRecentItem> saved)
        {
            var clean = new List<HangoutTvRecentItem>();
            if (saved != null)
                for (int i = saved.Count - 1; i >= 0; i--)
                    if (saved[i] != null) Remember(clean, saved[i].url, saved[i].title);
            return clean;
        }

        /// <summary>
        /// A page's title as the remote shows it: one line, no control characters, at most <see cref="MaxTitleChars"/>.
        /// Pages choose their own titles, so the remote shows them as plain text, never as rich text.
        /// </summary>
        public static string CleanTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "";
            var text = new StringBuilder(Math.Min(title.Length, MaxTitleChars + 1));
            bool space = false;
            foreach (char c in title)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c)) { space = text.Length > 0; continue; }
                if (char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) continue;   // invisible marks
                if (space) { text.Append(' '); space = false; }
                text.Append(c);
                if (text.Length > MaxTitleChars) break;
            }
            if (text.Length <= MaxTitleChars) return text.ToString();
            // Never cut a surrogate pair in half.
            int cut = MaxTitleChars - 1;
            if (char.IsHighSurrogate(text[cut - 1])) cut--;
            return text.ToString(0, cut).TrimEnd() + "…";
        }

        /// <summary>
        /// One row on the RECENT page: "YOUTUBE.COM · Title", or the search words for a YouTube search without a title,
        /// or just the site.
        /// </summary>
        public static string Label(HangoutTvRecentItem item)
        {
            if (item == null) return "";
            string site = HangoutTvRules.SiteName(item.url).ToUpperInvariant();
            if (!string.IsNullOrEmpty(item.title)) return $"{site} · {item.title}";
            string search = SearchWords(item.url);
            return search.Length > 0 ? $"{site} · SEARCH: {search}" : site;
        }

        /// <summary>What a YouTube search from the remote searched for, or "".</summary>
        public static string SearchWords(string url)
        {
            if (url == null || !url.StartsWith(HangoutTvRules.SearchPrefix, StringComparison.Ordinal)) return "";
            string query = url.Substring(HangoutTvRules.SearchPrefix.Length);
            int amp = query.IndexOf('&');
            if (amp >= 0) query = query.Substring(0, amp);
            try { return CleanTitle(Uri.UnescapeDataString(query.Replace('+', ' '))); }
            catch (UriFormatException) { return ""; }
        }

        private static List<HangoutTvRecentItem> Load()
        {
            try
            {
                string json = PlayerPrefs.GetString(PrefKey, "");
                var data = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<HangoutTvRecentData>(json);
                return Sanitize(data?.items);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[HangoutTv] The recent list was unreadable; starting fresh: " + ex.Message);
                return new List<HangoutTvRecentItem>();
            }
        }

        private static void Save()
        {
            PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(new HangoutTvRecentData { items = new List<HangoutTvRecentItem>(Items) }));
            PlayerPrefs.Save();
        }
    }
}
