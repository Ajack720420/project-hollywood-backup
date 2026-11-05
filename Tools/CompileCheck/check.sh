#!/usr/bin/env bash
# Offline C# type-check of the whole Unity project (runtime, editor and tests) without Unity.
#
#   Tools/CompileCheck/check.sh            # build stubs on first run, then type-check
#   Tools/CompileCheck/check.sh --rebuild  # regenerate the API stubs (after a Unity/package upgrade)
#   Tools/CompileCheck/check.sh --android  # also check what an Android player build compiles (after --rebuild if both)
#   Tools/CompileCheck/check.sh --ios      # also check what an iOS player build compiles (combine: --android --ios)
#   Tools/CompileCheck/check.sh --ads      # also the free (ad-supported) Android and iOS editions, without and with the
#                                          # Google Mobile Ads plugin (its shipped DLLs, pinned below)
#
# Needs: .NET SDK 8+, git, network access to github.com and api.nuget.org (first run only).
# Stubs are API-only assemblies generated from Unity's published C# source, pinned to the
# editor version in ProjectSettings/ProjectVersion.txt and package versions in Packages/manifest.json.
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
CACHE="${COMPILE_CHECK_CACHE:-$HERE/.cache}"
SRC="$CACHE/src"; STUBS="$CACHE/stubs"; TOOL="$CACHE/refizer/Refizer.dll"
mkdir -p "$SRC" "$STUBS"

ANDROID=0; IOS=0; ADS=0
# The Google Mobile Ads Unity plugin the AdMob adapter is written against (MOBILE_ADS.md). Only its precompiled runtime
# DLLs are used, to type-check Assets/_Project/Scripts/Ads/AdMobBackend.cs; the project itself doesn't install it.
GMA_TAG="v11.6.0"
while [[ $# -gt 0 ]]; do
    case "$1" in
        --rebuild) rm -rf "$STUBS"/*.dll; shift ;;
        --android) ANDROID=1; shift ;;
        --ios) IOS=1; shift ;;
        --ads) ADS=1; shift ;;
        *) break ;;
    esac
done

editor_version="$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt" | tr -d '\r')"
pkg_version() { sed -n "s/.*\"$1\": \"\([^\"]*\)\".*/\1/p" "$ROOT/Packages/manifest.json" | sed 's/.*#//' | head -1; }

# clone <dir> <repo> <ref> [sparse paths...]
clone() {
    local dir="$SRC/$1" repo="$2" ref="$3"; shift 3
    [[ -d "$dir" ]] && return
    echo "fetching $repo@$ref"
    if [[ $# -gt 0 ]]; then
        git -c advice.detachedHead=false clone -q --depth 1 --filter=blob:none --sparse --branch "$ref" "https://github.com/$repo" "$dir"
        git -C "$dir" sparse-checkout set "$@"
    else
        git -c advice.detachedHead=false clone -q --depth 1 --branch "$ref" "https://github.com/$repo" "$dir"
    fi
}

if [[ ! -f "$TOOL" ]]; then
    dotnet build "$HERE/Refizer/Refizer.csproj" -nologo -v q -c Release -o "$CACHE/refizer" >/dev/null
fi

DOTNET_ROOT_DIR="$(dotnet --list-sdks | tail -1 | sed 's/.*\[\(.*\)\]/\1/')/.."
NS="$(ls -d "$DOTNET_ROOT_DIR"/packs/NETStandard.Library.Ref/*/ref/netstandard2.1 | tail -1)"
NUNIT="$CACHE/nunit/lib/netstandard2.0/nunit.framework.dll"
if [[ ! -f "$NUNIT" ]]; then
    mkdir -p "$CACHE/nunit"
    curl -sSL -o "$CACHE/nunit.nupkg" https://api.nuget.org/v3-flatcontainer/nunit/3.14.0/nunit.3.14.0.nupkg
    (cd "$CACHE/nunit" && unzip -q -o ../nunit.nupkg)
fi

R() { dotnet "$TOOL" "$@" | tail -1; }
# The editor check adds the editor and Windows standalone defines; the Android player check adds the Android ones.
COMMON_DEFINES="ENABLE_INPUT_SYSTEM;ENABLE_LEGACY_INPUT_MANAGER;UNITY_2019_4_OR_NEWER;UNITY_2020_1_OR_NEWER;UNITY_2020_2_OR_NEWER;UNITY_2020_3_OR_NEWER;UNITY_2021_1_OR_NEWER;UNITY_2021_2_OR_NEWER;UNITY_2021_3_OR_NEWER;UNITY_2022_1_OR_NEWER;UNITY_2022_2_OR_NEWER;UNITY_2022_3_OR_NEWER;UNITY_2023_1_OR_NEWER;UNITY_2023_2_OR_NEWER;UNITY_2023_3_OR_NEWER;UNITY_6000_0_OR_NEWER;UNITY_6000_1_OR_NEWER;UNITY_6000_2_OR_NEWER;UNITY_6000_3_OR_NEWER;UNITY_6000_4_OR_NEWER;UNITY_6000_5_OR_NEWER;COM_UNITY_MODULES_ANIMATION;COM_UNITY_MODULES_PHYSICS;COM_UNITY_MODULES_PHYSICS2D;HOSTNAME_RESOLUTION_AVAILABLE;UNITY_6000_3_0A6_OR_HIGHER;SCENE_MANAGEMENT_SCENE_HANDLE_AVAILABLE;NGO_FINDOBJECTS_NOSORTING;UNITY_INPUT_SYSTEM_ENABLE_UI"
DEFINES="UNITY_EDITOR;UNITY_EDITOR_WIN;UNITY_STANDALONE;UNITY_STANDALONE_WIN;$COMMON_DEFINES"

if [[ ! -f "$STUBS/Steamworks.dll" ]]; then
    clone ucs Unity-Technologies/UnityCsReference "$editor_version"
    clone ngo Unity-Technologies/com.unity.netcode.gameobjects "v$(pkg_version com.unity.netcode.gameobjects)"
    clone inputsystem Unity-Technologies/InputSystem "$(pkg_version com.unity.inputsystem)"
    clone ugui Unity-Technologies/uGUI main
    clone graphics Unity-Technologies/Graphics master Packages/com.unity.render-pipelines.core/Runtime Packages/com.unity.render-pipelines.universal/Runtime
    clone steamworks rlabrecque/Steamworks.NET "$(pkg_version com.rlabrecque.steamworks.net)"
    echo "generating API stubs (about 2 minutes)"
    R --name UnityEngine --out "$STUBS/UnityEngine.dll" --src "$SRC/ucs/Runtime" --src "$SRC/ucs/Modules" --src "$SRC/ucs/Editor" \
        --src "$SRC/ucs/artifacts" --src "$SRC/ucs/External/ScriptingCore" --ref "$NS"
    R --name Shims --out "$STUBS/Shims.dll" --src "$HERE/Shims" --ref "$NS" --ref "$STUBS/UnityEngine.dll" --ref "$NUNIT"
    common=(--define "$DEFINES" --ref "$NS" --ref "$STUBS/UnityEngine.dll" --ref "$STUBS/Shims.dll")
    R --name Unity.Netcode.Runtime --out "$STUBS/Unity.Netcode.Runtime.dll" --src "$SRC/ngo/com.unity.netcode.gameobjects/Runtime" "${common[@]}"
    R --name UnityEngine.UI --out "$STUBS/UnityEngine.UI.dll" --src "$SRC/ugui/com.unity.ugui" --exclude /Tests/ "${common[@]}"
    R --name Unity.InputSystem --out "$STUBS/Unity.InputSystem.dll" --src "$SRC/inputsystem/Packages/com.unity.inputsystem/InputSystem" "${common[@]}" --ref "$STUBS/UnityEngine.UI.dll"
    R --name Unity.RenderPipelines --out "$STUBS/Unity.RenderPipelines.dll" --src "$SRC/graphics/Packages/com.unity.render-pipelines.core/Runtime" \
        --src "$SRC/graphics/Packages/com.unity.render-pipelines.universal/Runtime" "${common[@]}"
    R --name Steamworks --out "$STUBS/Steamworks.dll" --src "$SRC/steamworks/com.rlabrecque.steamworks.net/Runtime" "${common[@]}"
fi

# Everything Unity compiles for this project: Assets plus the embedded house builder package.
dotnet "$TOOL" --check --src "$ROOT/Assets" --src "$ROOT/Packages/com.detroit.housebuilder" \
    --define "$DEFINES" --ref "$NS" --ref "$STUBS" --ref "$NUNIT" "$@" | sed "s|$ROOT/||"

# --android: the scripts an Android player compiles, once as a release build and once as a development build (the review
# probes exist only in the latter). A player gets the Android platform defines instead of UNITY_EDITOR and the standalone
# ones, leaves out every Editor folder, and has neither NUnit nor Steamworks.NET, which only builds for desktop targets.
# Both slash styles are excluded so the check also works from Git Bash on Windows.
# --ios: the same two passes with Unity's iOS player defines (UNITY_IOS, its older alias UNITY_IPHONE, PLATFORM_IOS), so
# every `#if UNITY_IOS && !UNITY_EDITOR` branch is type-checked. Native code (none yet) and the Xcode build are out of reach.
extra_refs=()
player_check() {
    local name="$1" platform_defines="$2"; shift 2
    local player_refs=()
    for dll in "$STUBS"/*.dll; do [[ "$(basename "$dll")" == Steamworks.dll ]] || player_refs+=(--ref "$dll"); done
    player_refs+=("${extra_refs[@]}")
    for build in release development; do
        local defines="$platform_defines;$COMMON_DEFINES"
        [[ "$build" == development ]] && defines="DEVELOPMENT_BUILD;$defines"
        echo "$name player, $build build:" >&2
        dotnet "$TOOL" --check --src "$ROOT/Assets" --src "$ROOT/Packages/com.detroit.housebuilder" \
            --exclude /Editor/ --exclude '\Editor\' --define "$defines" --ref "$NS" "${player_refs[@]}" "$@" | sed "s|$ROOT/||"
    done
}
if (( ANDROID )); then player_check android "UNITY_ANDROID;PLATFORM_ANDROID" "$@"; fi
if (( IOS )); then player_check ios "UNITY_IOS;UNITY_IPHONE;PLATFORM_IOS" "$@"; fi
# --ads: the free edition (PH_FREE_ADS) on both phones, first as built without the plugin (no ad adapter: the FreeAds
# build shows no ads), then with it (PH_ADMOB) against the plugin's real DLLs, so the adapter's every call is checked.
if (( ADS )); then
    clone gma googleads/googleads-mobile-unity "$GMA_TAG" packages/com.google.ads.mobile/GoogleMobileAds
    player_check "android free edition, no ads plugin," "PH_FREE_ADS;UNITY_ANDROID;PLATFORM_ANDROID" "$@"
    player_check "ios free edition, no ads plugin," "PH_FREE_ADS;UNITY_IOS;UNITY_IPHONE;PLATFORM_IOS" "$@"
    for dll in "$SRC/gma/packages/com.google.ads.mobile/GoogleMobileAds"/*.dll; do extra_refs+=(--ref "$dll"); done
    player_check "android free edition, AdMob $GMA_TAG," "PH_FREE_ADS;PH_ADMOB;UNITY_ANDROID;PLATFORM_ANDROID" "$@"
    player_check "ios free edition, AdMob $GMA_TAG," "PH_FREE_ADS;PH_ADMOB;UNITY_IOS;UNITY_IPHONE;PLATFORM_IOS" "$@"
    extra_refs=()
fi
