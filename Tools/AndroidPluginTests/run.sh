#!/usr/bin/env bash
# Checks the Android Java plugins (Assets/Plugins/Android) without Unity or a phone:
#  1. runs HangoutTvSitesTest on a plain JVM (the TV pop-up blocker's same-site rule);
#  2. with ANDROID_JAR set to an android.jar (or Robolectric's android-all jar), compiles every plugin against it.
# Needs a JDK 17+.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
plugins="$here/../../Assets/Plugins/Android"
out="$(mktemp -d)"
trap 'rm -rf "$out"' EXIT
javac -d "$out" "$plugins/HangoutTvSites.java" "$here/HangoutTvSitesTest.java"
java -cp "$out" HangoutTvSitesTest
if [[ -n "${ANDROID_JAR:-}" ]]; then
  # The framework jar's own annotation warnings are noise; any warning or error in our plugins fails the check.
  set +e
  javac -Xlint:all -Xmaxwarns 10000 -d "$out/android" -cp "$ANDROID_JAR" "$plugins"/*.java > "$out/javac.log" 2>&1
  status=$?
  set -e
  ours="$(grep -F "$plugins" "$out/javac.log" || true)"
  if [[ $status -ne 0 || -n "$ours" ]]; then
    echo "$ours"
    grep -v "android-all\|android.jar\|^[0-9]* warning\|JAVA_TOOL_OPTIONS" "$out/javac.log" | head -40
    echo "Android plugins: FAILED"
    exit 1
  fi
  echo "Android plugins compile cleanly against $(basename "$ANDROID_JAR")"
else
  echo "Set ANDROID_JAR to also compile the plugins against the Android framework."
fi
