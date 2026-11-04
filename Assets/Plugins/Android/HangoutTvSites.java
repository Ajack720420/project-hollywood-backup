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
