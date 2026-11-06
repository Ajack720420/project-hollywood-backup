#!/usr/bin/env bash
# Adds the Google Mobile Ads Unity plugin to Packages/manifest.json, for a checkout that makes FREE (ad-supported) builds.
#
#   git worktree add ../hollywood-free HEAD        # a separate checkout of the same commit
#   ../hollywood-free/Tools/MobileAds/install-admob.sh
#   (open that checkout in Unity, let it resolve packages, then use ProjectHollywood > Builds > Free edition ...)
#
# Don't commit the result to the shared branch: once installed, the plugin's own build steps add its Android library and
# permissions to every Android build and refuse any Android or iOS build without an AdMob app id, so the paid / ad-free
# builds would change. The multiplayer build id hashes the game's .cs files, the Unity version, the game version and
# the protocol, not Packages/manifest.json, so free builds from this checkout still meet paid ones from the same commit.
# Version pinned to the one the adapter is type-checked against (Tools/CompileCheck/check.sh GMA_TAG); see MOBILE_ADS.md.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
TAG="${GMA_TAG:-v11.6.0}"
URL="https://github.com/googleads/googleads-mobile-unity.git?path=packages/com.google.ads.mobile#$TAG"
python3 - "$ROOT/Packages/manifest.json" "$URL" <<'PY'
import json, sys
path, url = sys.argv[1], sys.argv[2]
with open(path, encoding="utf-8") as f:
    manifest = json.load(f)
deps = manifest.setdefault("dependencies", {})
if deps.get("com.google.ads.mobile") == url:
    print("Google Mobile Ads already pinned to", url)
else:
    deps["com.google.ads.mobile"] = url
    with open(path, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2)
        f.write("\n")
    print("Added com.google.ads.mobile ->", url)
PY
echo "Next: open this checkout in Unity (it also resolves com.unity.external-dependency-manager from the Unity registry),"
echo "then build with ProjectHollywood > Builds > Free edition (ads). Development builds use Google's test ids only."
