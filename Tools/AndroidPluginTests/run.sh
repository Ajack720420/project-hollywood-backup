#!/usr/bin/env bash
# Checks the Android Java plugins (Assets/Plugins/Android) without Unity or a phone:
#  1. runs HangoutTvSitesTest on a plain JVM (the TV pop-up blocker's same-site rule);
#  2. with ANDROID_JAR set to an android.jar (or Robolectric's android-all jar), compiles every plugin against it.
# Needs a JDK 17+ for step 1, and a JDK at least as new as the framework jar's class files for step 2 (Robolectric's
# android-all 16 is built for Java 21, so JDK 21+; CI: .github/workflows/android-plugins.yml).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
plugins="$here/../../Assets/Plugins/Android"
out="$(mktemp -d)"
trap 'rm -rf "$out"' EXIT
javac -d "$out" "$plugins/HangoutTvSites.java" "$here/HangoutTvSitesTest.java"
java -cp "$out" HangoutTvSitesTest
if [[ -n "${ANDROID_JAR:-}" ]]; then
  # An older javac can't read newer class files and would bury that under hundreds of "cannot find symbol" errors.
  class_major="$(unzip -p "$ANDROID_JAR" android/content/Context.class | od -An -tu1 -j7 -N1 | tr -d ' ')"
  javac_major="$(javac -version 2>&1 | sed -n 's/^javac \([0-9][0-9]*\).*/\1/p')"
  if [[ -n "$class_major" && -n "$javac_major" ]] && (( javac_major < class_major - 44 )); then
    echo "$(basename "$ANDROID_JAR") holds Java $((class_major - 44)) class files; this javac is Java $javac_major. Use JDK $((class_major - 44)) or newer."
    echo "Android plugins: FAILED"
    exit 1
  fi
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
