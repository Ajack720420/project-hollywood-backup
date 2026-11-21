#!/bin/bash
# Hangout open world Unity jobs (HANGOUT_OPEN_WORLD_PLAN_2026-11-16.md; a copy of cl-chain.sh), one fresh Unity process a step.
# Start it through start.ps1 so it outlives the Claude session:
#   powershell -File Tools/UnityJob/start.ps1 hw-chain.sh <label> <step> [step...]
# Steps:
#   survey:<Map>    phase 0 facts for one map scene (HangoutWorldSurvey, read-only) -> survey_<Map>.txt
#   memory:<Map>    host a hangout on one map alone and record memory against the menu (HangoutWorldMemoryProbe) -> memory_<Map>.txt
#   hub             build the hub scene, fix its network ids, validate it (HangoutWorldBuilder.BuildAndVerify)
#   validate        HangoutWorldValidation.Run on the saved hub
#   capture         review shots of the hub (HangoutWorldValidation.Capture) -> shots_<label>/
#   playtest        HangoutWorldOpensWithCarsAtTheSquare
#   tests:<name>=A,B,C   batch play tests (a bare method name is in ControllerMenuPlayTests, else Fixture.Method); give each
#                   play test its own step: a failed one poisons the ones after it in the same process
#   method:<Namespace.Class.Method>   any static editor method
# (kit and derive:<Map> arrive with phases 2 and 3.)
# Output: Recordings/HangoutWorld_2026-11-16/jobs/<label>/ with status.txt (one line a step; it APPENDS, so read its last line),
# a log per step, and a file called done at the very end. Survey and memory files go to Recordings/HangoutWorld_2026-11-16/.
# D3D11 throughout (D3D12 crashes in D3D12Core.dll as Unity exits on this PC). A chain refuses to start next to another Unity,
# or with commit memory or disk nearly gone.
label="$1"; shift
cd "$(dirname "$0")/../.." || exit 1
U="/c/Program Files/Unity/Hub/Editor/6000.5.3f1/Editor/Unity.exe"
P="$(pwd -W)"
O="$P/Recordings/HangoutWorld_2026-11-16/jobs/$label"
T="ProjectHollywood.Editor.Tests.ControllerMenuPlayTests"
mkdir -p "$O"; rm -f "$O/done"
note() { echo "$* $(date +%H:%M:%S)" >> "$O/status.txt"; }
finish() { note "chain finished"; echo "done" > "$O/done"; exit 0; }
free_gb() { powershell -NoProfile -Command "\$o = Get-CimInstance Win32_OperatingSystem; '{0:N1} GB commit free, {1:N1} GB RAM free' -f (\$o.FreeVirtualMemory/1MB), (\$o.FreePhysicalMemory/1MB)" | tr -d '\r'; }

note "chain start: $*"
if tasklist | grep -qi "^Unity.exe"; then note "REFUSED: another Unity is running"; finish; fi
for step in "$@"; do
    mem="$(free_gb)"; note "memory before $step: $mem"
    commit="${mem%% GB*}"
    if [ "${commit%%.*}" -lt 4 ] 2>/dev/null; then note "REFUSED $step: under 4 GB of commit left"; finish; fi
    # A nearly full C: also stops the page file growing, so it takes commit memory down with it.
    disk="$(df -m /c | awk 'NR==2 {print $4}')"; note "disk free before $step: $disk MB"
    if [ "$disk" -lt 1500 ] 2>/dev/null; then note "REFUSED $step: under 1.5 GB free on C:"; finish; fi
    if tasklist | grep -qi "^Unity.exe"; then note "REFUSED $step: another Unity started meanwhile"; finish; fi
    sleep 5   # a new editor right after the last one can exit at once
    case "$step" in
        survey:*) map="${step#survey:}"; HW_SURVEY_MAP="$map" "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod ProjectHollywood.Editor.HangoutWorld.HangoutWorldSurvey.Run -logFile "$O/survey_$map.log" -quit ;;
        memory:*) map="${step#memory:}"; HW_MEMORY_MAP="$map" "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/memory_$map.xml" -testFilter "$T.HangoutWorldMemoryProbe;$T.NoSuchTestPlaceholder" -logFile "$O/memory_$map.log" ;;
        hub) "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod ProjectHollywood.Editor.HangoutWorld.HangoutWorldBuilder.BuildAndVerify -logFile "$O/hub.log" -quit ;;
        validate) "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod ProjectHollywood.Editor.HangoutWorld.HangoutWorldValidation.Run -logFile "$O/validate.log" -quit ;;
        capture) HW_SHOT_JPG=1 HW_SHOT_LABEL="shots_$label" "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod ProjectHollywood.Editor.HangoutWorld.HangoutWorldValidation.Capture -logFile "$O/capture.log" -quit ;;
        playtest) "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/playtest.xml" -testFilter "$T.HangoutWorldOpensWithCarsAtTheSquare;$T.NoSuchTestPlaceholder" -logFile "$O/playtest.log" ;;
        tests:*) spec="${step#tests:}"; name="${spec%%=*}"; list="${spec#*=}"; filter=""
            IFS=',' read -ra wanted <<< "$list"
            for w in "${wanted[@]}"; do case "$w" in *.*) filter="$filter;ProjectHollywood.Editor.Tests.$w" ;; *) filter="$filter;$T.$w" ;; esac; done
            "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name.xml" -testFilter "${filter#;};$T.NoSuchTestPlaceholder" -logFile "$O/$name.log" ;;
        method:*) m="${step#method:}"; "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod "$m" -logFile "$O/${m##*.}.log" -quit ;;
        *) note "unknown step $step"; continue ;;
    esac
    code=$?
    note "$step exit $code"
    if [ "$step" = hub ] && [ "$code" -ne 0 ]; then note "stopping: the hub build failed"; finish; fi
done
finish
