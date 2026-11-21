#!/bin/bash
# The colour grade comparison footage (ColorGradeFootage, Editor/ColorGradeFootage.cs): one 30 s walk a map, filmed by four cameras
# at once, one per Color grade look. One fresh Unity process a map. Start it through start.ps1 so it outlives the Claude session:
#   powershell -File Tools/UnityJob/start.ps1 grade-chain.sh <label> [seconds] [map...]
# Default maps: FreakwoodHills DetroitNeighborhood WhiteParty CristalLake. Clips land in
# Recordings/ColorGrades_2026-11-18/footage/<label>/<map>_<look>.mp4; status in .../footage/<label>/status.txt, `done` at the end.
# D3D11 throughout (Unity's D3D12 crashes on exit on this PC). Refuses to start beside another Unity or with little disk or memory.
label="$1"; seconds="${2:-30}"; shift 2
maps=("$@"); [ ${#maps[@]} -eq 0 ] && maps=(FreakwoodHills DetroitNeighborhood WhiteParty CristalLake)
cd "$(dirname "$0")/../.." || exit 1
U="/c/Program Files/Unity/Hub/Editor/6000.5.3f1/Editor/Unity.exe"
P="$(pwd -W)"
O="$P/Recordings/ColorGrades_2026-11-18/footage/$label"
T="ProjectHollywood.Editor.Tests.ControllerMenuPlayTests"
mkdir -p "$O"; rm -f "$O/done"
note() { echo "$* $(date +%H:%M:%S)" >> "$O/status.txt"; }
finish() { note "chain finished"; echo "done" > "$O/done"; exit 0; }
note "chain start: $seconds s, ${maps[*]}"
if tasklist | grep -qi "^Unity.exe"; then note "REFUSED: another Unity is running"; finish; fi
for map in "${maps[@]}"; do
    disk="$(df -m /c | awk 'NR==2 {print $4}')"
    if [ "$disk" -lt 1500 ] 2>/dev/null; then note "REFUSED $map: under 1.5 GB free on C: ($disk MB)"; finish; fi
    note "start $map (disk $disk MB)"
    sleep 5
    GRADE_MAP="$map" GRADE_LABEL="$label" GRADE_SECONDS="$seconds" "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode \
        -testResults "$O/$map.xml" -testFilter "$T.ColorGradeFootage;$T.NoSuchTestPlaceholder" -logFile "$O/$map.log"
    note "$map exit $?"
done
finish
