import com.projecthollywood.hangout.HangoutTvSites;

/** Plain-JVM checks for the hangout TV pop-up blocker's same-site rule (run.sh). Exits 1 on the first failure. */
public final class HangoutTvSitesTest {
    private static int checks;

    private static void same(String expected, String actual, String what) {
        checks++;
        if (!expected.equals(actual)) fail(what + ": expected '" + expected + "' but was '" + actual + "'");
    }

    private static void is(boolean expected, boolean actual, String what) {
        checks++;
        if (expected != actual) fail(what + ": expected " + expected);
    }

    private static void fail(String message) {
        System.err.println("FAIL " + message);
        System.exit(1);
    }

    public static void main(String[] args) {
        same("youtube.com", HangoutTvSites.site("m.youtube.com"), "mobile subdomain");
        same("youtube.com", HangoutTvSites.site("WWW.YouTube.com."), "case and trailing dot");
        same("youtube.com", HangoutTvSites.site("youtube.com"), "bare site");
        same("bbc.co.uk", HangoutTvSites.site("news.bbc.co.uk"), "country second level");
        same("abc.net.au", HangoutTvSites.site("www.abc.net.au"), "au second level");
        same("ads.io", HangoutTvSites.site("pop.cdn.ads.io"), "two-letter TLD without a shared second level");
        same("192.168.1.5", HangoutTvSites.site("192.168.1.5"), "an address is its own site");
        same("", HangoutTvSites.site(null), "no host");
        same("", HangoutTvSites.site("  "), "blank host");

        // The room's address, checked once more by each phone before it loads (HangoutTv.loadUrl).
        is(true, HangoutTvSites.roomAddress("https://m.youtube.com/watch?v=abc"), "a public https page");
        is(true, HangoutTvSites.roomAddress("https://m.youtube.com/results?search_query=late%20show"), "a search");
        is(true, HangoutTvSites.roomAddress("http://example.com/"), "http, which is upgraded");
        is(true, HangoutTvSites.roomAddress("https://example.com:8443/live"), "a port");
        is(true, HangoutTvSites.roomAddress("https://[2606:4700::1]/"), "a public IPv6 address");
        is(false, HangoutTvSites.roomAddress("javascript:alert(1)"), "script");
        is(false, HangoutTvSites.roomAddress("intent://scan#Intent;scheme=zxing;end"), "intent");
        is(false, HangoutTvSites.roomAddress("file:///sdcard/x.html"), "file");
        is(false, HangoutTvSites.roomAddress("data:text/html,hi"), "data");
        is(false, HangoutTvSites.roomAddress("https://192.168.1.1/admin"), "the home router");
        is(false, HangoutTvSites.roomAddress("https://localhost:8080/"), "this phone");
        is(false, HangoutTvSites.roomAddress("https://[::1]/"), "IPv6 loopback");
        is(false, HangoutTvSites.roomAddress("https://[fe80::1]/"), "IPv6 link local");
        is(false, HangoutTvSites.roomAddress("https://user:pass@example.com/"), "a password in the address");
        is(false, HangoutTvSites.roomAddress("https://example.com@192.168.1.1/"), "a name before @ hiding the router");
        is(false, HangoutTvSites.roomAddress("https://192.168.1.1\\.example.com/"), "a backslash hiding the router");
        is(false, HangoutTvSites.roomAddress("https://exa mple.com/"), "whitespace");
        is(false, HangoutTvSites.roomAddress("https:///path"), "no host");
        is(false, HangoutTvSites.roomAddress(""), "empty");
        is(false, HangoutTvSites.roomAddress(null), "nothing");

        is(true, HangoutTvSites.sameSite("www.twitch.tv", "m.twitch.tv"), "same site, other subdomain");
        is(true, HangoutTvSites.sameSite("m.youtube.com", "consent.youtube.com"), "consent page stays");
        is(false, HangoutTvSites.sameSite("m.youtube.com", "youtube.com.evil.example"), "lookalike suffix is another site");
        is(false, HangoutTvSites.sameSite("streams.example.com", "popads.example.net"), "ad network is another site");
        is(false, HangoutTvSites.sameSite("a.co.uk", "b.co.uk"), "different sites under co.uk");
        is(false, HangoutTvSites.sameSite(null, null), "no site is never the same site");
        is(false, HangoutTvSites.sameSite("10.0.0.1", "10.0.0.2"), "different addresses");

        is(true, HangoutTvSites.webScheme("https"), "https");
        is(true, HangoutTvSites.webScheme("HTTP"), "http");
        for (String scheme : new String[] { "intent", "market", "javascript", "file", "tel", "mailto", "data", null })
            is(false, HangoutTvSites.webScheme(scheme), "scheme " + scheme);

        for (String host : new String[] { "www.youtube.com", "m.twitch.tv", "bbc.co.uk", "example.com.", "8.8.8.8", "172.32.0.1", "100.128.0.1", "[2607:f8b0::1]" })
            is(true, HangoutTvSites.publicHost(host), "public host " + host);
        for (String host : new String[] { null, "", "  ", "localhost", "LOCALHOST.", "router.local", "foo.localhost", "svc.internal", "router",
            "10.0.0.1", "127.0.0.1", "0.0.0.0", "169.254.1.1", "172.16.0.1", "172.31.255.255", "192.168.1.1", "100.64.0.1", "224.0.0.1", "255.255.255.255", "999.1.1.1",
            "[::1]", "::1", "[::]", "[::ffff:192.168.1.1]", "[fe80::1]", "[fc00::1]", "[fd12::1]", "[fec0::1]", "[ff02::1]", "[zzzz::1]" })
            is(false, HangoutTvSites.publicHost(host), "local host " + host);

        same("https://example.com/a", HangoutTvSites.upgraded("http://example.com/a"), "http is upgraded");
        same("https://example.com/a", HangoutTvSites.upgraded("HTTP://example.com/a"), "whatever its case");
        same("https://example.com/a", HangoutTvSites.upgraded("https://example.com/a"), "https stays");
        same("about:blank", HangoutTvSites.upgraded("about:blank"), "other schemes stay");

        System.out.println("HangoutTvSitesTest: " + checks + " checks passed");
    }
}
