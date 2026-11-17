#!/bin/bash
# Exterior finish Unity jobs (house exterior AO + weathering bake), one fresh Unity process a step. Start it through
# start.ps1 so it outlives the Claude session.
#   ef-chain.sh <label> <step> [step...]
# Steps: method:<Namespace.Class.Method>   (any static editor method, batch mode)
#        window:<Namespace.Class.Method>   (the same with a window, for GPU timings: batch mode reports none)
#        tests:<name>=A,B,C (batch play tests: a bare method name is in ControllerMenuPlayTests, else Fixture.Method)
#        wtests:<name>=A,B,C (the same with a window: GPU timings, which batch mode does not report)
#        KEY=VALUE                          (sets an environment variable for the steps after it, e.g. EF_MAPS=WhiteParty)
# Output: Recordings/ExteriorFinish_2026-11-16/jobs/<label>/ with status.txt (one line a step, checked after a crash too),
# a log per step, and a file called done at the very end.
# D3D11 throughout (Unity's D3D12 crashes on exit on this PC). A chain refuses to start next to another Unity, or with
# commit memory nearly gone.
label="$1"; shift
cd "$(dirname "$0")/../.." || exit 1
U="/c/Program Files/Unity/Hub/Editor/6000.5.3f1/Editor/Unity.exe"
P="$(pwd -W)"
O="$P/Recordings/ExteriorFinish_2026-11-16/jobs/$label"
T="ProjectHollywood.Editor.Tests.ControllerMenuPlayTests"
mkdir -p "$O"; rm -f "$O/done"
note() { echo "$* $(date +%H:%M:%S)" >> "$O/status.txt"; }
finish() { note "chain finished"; echo "done" > "$O/done"; exit 0; }
free_gb() { powershell -NoProfile -Command "\$o = Get-CimInstance Win32_OperatingSystem; '{0:N1} GB commit free, {1:N1} GB RAM free' -f (\$o.FreeVirtualMemory/1MB), (\$o.FreePhysicalMemory/1MB)" | tr -d '\r'; }

note "chain start: $*"
if tasklist | grep -qi "^Unity.exe"; then note "REFUSED: another Unity is running"; finish; fi
n=0
for step in "$@"; do
    case "$step" in
        method:*|window:*|tests:*|wtests:*) ;;
        *=*) export "$step"; note "set $step"; continue ;;
    esac
    mem="$(free_gb)"; note "memory before $step: $mem"
    commit="${mem%% GB*}"
    if [ "${commit%%.*}" -lt 4 ] 2>/dev/null; then note "REFUSED $step: under 4 GB of commit left"; finish; fi
    disk="$(df -m /c | awk 'NR==2 {print $4}')"; note "disk free before $step: $disk MB"
    if [ "$disk" -lt 1500 ] 2>/dev/null; then note "REFUSED $step: under 1.5 GB free on C:"; finish; fi
    sleep 5   # a new editor right after the last one can exit at once
    n=$((n + 1))
    case "$step" in
        method:*) m="${step#method:}"; "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod "$m" -logFile "$O/$n-${m##*.}.log" -quit ;;
        window:*) m="${step#window:}"; "$U" -force-d3d11 -projectPath "$P" -executeMethod "$m" -logFile "$O/$n-${m##*.}.log" -quit ;;
        tests:*) spec="${step#tests:}"; name="${spec%%=*}"; list="${spec#*=}"; filter=""
            IFS=',' read -ra wanted <<< "$list"
            for w in "${wanted[@]}"; do case "$w" in *.*) filter="$filter;ProjectHollywood.Editor.Tests.$w" ;; *) filter="$filter;$T.$w" ;; esac; done
            "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name.xml" -testFilter "${filter#;};$T.NoSuchTestPlaceholder" -logFile "$O/$n-$name.log" ;;
        wtests:*) spec="${step#wtests:}"; name="${spec%%=*}"; list="${spec#*=}"; filter=""
            IFS=',' read -ra wanted <<< "$list"
            for w in "${wanted[@]}"; do case "$w" in *.*) filter="$filter;ProjectHollywood.Editor.Tests.$w" ;; *) filter="$filter;$T.$w" ;; esac; done
            "$U" -force-d3d11 -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name.xml" -testFilter "${filter#;};$T.NoSuchTestPlaceholder" -logFile "$O/$n-$name.log" ;;
    esac
    code=$?
    note "$step exit $code"
    if [ "$code" -ne 0 ]; then note "stopping: $step failed"; finish; fi
done
finish
