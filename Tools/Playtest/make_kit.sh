#!/bin/bash
# Playtest kit: the friends' guide next to both builds, and a zip of the Windows build to send (debug symbols left out).
set -e
B="/c/Users/aubre/Downloads/ProjectHollywood (1)/ProjectHollywoodUnity/Builds/Crossplay_Dev"
SP="$(dirname "$0")"
id="$(tr -d '\r\n' < "$B/Windows/MultiplayerBuildId.txt")"
aid="$(tr -d '\r\n' < "$B/Android/MultiplayerBuildId.txt")"
[ "$id" = "$aid" ] || { echo "MISMATCH: windows $id android $aid"; exit 1; }
short="${id#content:}"; short="${short:0:8}"
label="$(grep -o 'reads v[^;]*' "$B/Windows/CROSSPLAY_DEV_BUILD.txt" | sed 's/^reads //')"
sed "s/{BUILD}/$label ($id)/" "$SP/PLAYTEST_README.txt" | sed 's/$/\r/' > "$B/PLAYTEST_README.txt"
cp "$B/PLAYTEST_README.txt" "$B/Windows/PLAYTEST_README.txt"
cp "$B/PLAYTEST_README.txt" "$B/Android/PLAYTEST_README.txt"
zip="FreakOff-Playtest-Windows-$short.zip"
rm -f "$B"/FreakOff-Playtest-Windows-*.zip
cd "$B"
# Windows' own tar writes zip files. The folder inside is named for the build: the build folder is renamed for the
# moment of zipping and always put back.
inner="FreakOff-Playtest-$short"
mv "$B/Windows" "$B/$inner"
trap 'mv "$B/$inner" "$B/Windows" 2>/dev/null || true' EXIT
/c/Windows/System32/tar.exe -a -c -f "$zip" --exclude "*_BurstDebugInformation_DoNotShip*" --options "zip:compression=deflate" "$inner"
mv "$B/$inner" "$B/Windows"; trap - EXIT
ls -la "$zip"
/c/Windows/System32/tar.exe -t -f "$zip" | head -5
/c/Windows/System32/tar.exe -t -f "$zip" | grep -c .
echo "kit ready: $B/$zip  label $label"
