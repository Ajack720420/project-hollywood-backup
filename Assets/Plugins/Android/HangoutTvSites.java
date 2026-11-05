package com.projecthollywood.hangout;

import java.util.Locale;

/**
 * The hangout TV's pop-up blocker decides "same site or another site?" with this (no Android types, so
 * Tools/AndroidPluginTests can run it on a plain JVM). A site is the host's registrable name: m.youtube.com and
 * www.youtube.com are both youtube.com; news.bbc.co.uk is bbc.co.uk.
 */
public final class HangoutTvSites {
    private HangoutTvSites() { }

    // Second-level labels that sit under a two-letter country code, so the site keeps one more label (bbc.co.uk).
    private static final String[] SHARED_SECOND_LEVEL = { "co", "com", "net", "org", "gov", "edu", "ac", "or", "ne", "go", "gob", "nic" };

    /** The site for a host, or "" for none. */
    public static String site(String host) {
        if (host == null) return "";
        String h = host.trim().toLowerCase(Locale.ROOT);
        while (h.endsWith(".")) h = h.substring(0, h.length() - 1);
        if (h.isEmpty()) return "";
        if (h.startsWith("[") || isIpv4(h)) return h;   // an address is its own site
        String[] labels = h.split("\\.");
        int n = labels.length;
        if (n <= 2) return h;
        boolean shared = labels[n - 1].length() == 2;
        if (shared) {
            shared = false;
            for (String second : SHARED_SECOND_LEVEL) if (second.equals(labels[n - 2])) { shared = true; break; }
        }
        int keep = shared ? 3 : 2;
        StringBuilder out = new StringBuilder();
        for (int i = n - keep; i < n; i++) {
            if (out.length() > 0) out.append('.');
            out.append(labels[i]);
        }
        return out.toString();
    }

    /** True when both hosts are the same site (and there is one). */
    public static boolean sameSite(String a, String b) {
        String siteA = site(a);
        return !siteA.isEmpty() && siteA.equals(site(b));
    }

    /** Only web pages: no javascript:, intent:, market:, file:, tel: or other schemes. */
    public static boolean webScheme(String scheme) {
        return "https".equalsIgnoreCase(scheme) || "http".equalsIgnoreCase(scheme);
    }

    /**
     * A name on the internet: not localhost, a .local name, or a private, loopback or link-local address, so no page can reach the
     * phone's own network (a home router, say). The same rule as HangoutTvRules.PublicHost, here for what a page asks for by itself.
     * It looks only at the text of the host and never does a DNS lookup.
     */
    public static boolean publicHost(String host) {
        if (host == null) return false;
        String h = host.trim().toLowerCase(Locale.ROOT);
        if (h.startsWith("[") && h.endsWith("]")) h = h.substring(1, h.length() - 1);
        while (h.endsWith(".")) h = h.substring(0, h.length() - 1);
        if (h.isEmpty()) return false;
        if (h.equals("localhost") || h.endsWith(".localhost") || h.endsWith(".local") || h.endsWith(".internal")) return false;
        if (h.indexOf(':') >= 0) return publicIpv6(h);
        if (isIpv4(h)) return publicIpv4(h);
        return h.indexOf('.') > 0;
    }

    /**
     * An address the room may load on this phone: a web page (https, or http to upgrade) on a public host, with no username or
     * password in it. The remote and the host already check this (HangoutTvRules.CleanUrl); this is the phone's own last word,
     * because the address arrives from the host, who is just another player. Parsed by hand like a browser reads the start
     * of a URL, so a backslash or an "@" can't hide the real host.
     */
    public static boolean roomAddress(String url) {
        if (url == null || url.isEmpty() || url.length() > 2048) return false;
        for (int i = 0; i < url.length(); i++) if (url.charAt(i) <= ' ') return false;
        int sep = url.indexOf("://");
        if (sep <= 0 || !webScheme(url.substring(0, sep))) return false;
        int start = sep + 3, end = start;
        while (end < url.length() && "/?#".indexOf(url.charAt(end)) < 0) end++;
        String authority = url.substring(start, end);
        if (authority.isEmpty() || authority.indexOf('@') >= 0 || authority.indexOf('\\') >= 0) return false;
        String host = authority;
        if (host.startsWith("[")) {
            int close = host.indexOf(']');
            if (close < 0) return false;
            host = host.substring(0, close + 1);
        } else {
            int colon = host.lastIndexOf(':');
            if (colon >= 0) host = host.substring(0, colon);
        }
        return publicHost(host);
    }

    /** The same address over HTTPS: whole pages never load in the clear. Anything else comes back unchanged. */
    public static String upgraded(String url) {
        if (url != null && url.regionMatches(true, 0, "http://", 0, 7)) return "https://" + url.substring(7);
        return url;
    }

    private static boolean publicIpv4(String h) {
        String[] parts = h.split("\\.");
        int a = Integer.parseInt(parts[0]), b = Integer.parseInt(parts[1]);
        for (String part : parts) if (Integer.parseInt(part) > 255) return false;
        return !(a == 0 || a == 10 || a == 127 || (a == 100 && b >= 64 && b <= 127) || (a == 169 && b == 254) ||
            (a == 172 && b >= 16 && b <= 31) || (a == 192 && b == 168) || a >= 224);
    }

    private static boolean publicIpv6(String h) {
        if (h.startsWith("::")) return false;   // loopback, unspecified and the v4-mapped addresses
        int colon = h.indexOf(':');
        try {
            // fc00::/7 unique local, fe80::/10 link local, fec0::/10 site local and ff00::/8 multicast are all 0xfc00 and up.
            return Integer.parseInt(h.substring(0, colon), 16) < 0xfc00;
        } catch (NumberFormatException e) {
            return false;
        }
    }

    private static boolean isIpv4(String h) {
        String[] parts = h.split("\\.");
        if (parts.length != 4) return false;
        for (String part : parts) {
            if (part.isEmpty() || part.length() > 3) return false;
            for (int i = 0; i < part.length(); i++) if (!Character.isDigit(part.charAt(i))) return false;
        }
        return true;
    }
}
