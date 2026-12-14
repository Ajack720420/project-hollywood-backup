#!/bin/bash
# Road network Unity jobs (Detroit streets, DetroitRoadNetwork), one fresh Unity process a step. Start it through start.ps1
# so it outlives the Claude session.
#   rn-chain.sh <label> <step> [step...]
# Steps: method:<Namespace.Class.Method>   (any static editor method, batch mode)
#        tests:<name>=A,B,C                 (batch play tests: a bare method name is in ControllerMenuPlayTests, else Fixture.Method)
#        KEY=VALUE                          (sets an environment variable for the steps after it, e.g. ROAD_LABEL=after)
# Output: Recordings/RoadNetwork_2026-12-12/jobs/<label>/ with status.txt, a log per step, and a file called done at the end.
# Unlike the older chains it waits its turn: another project's Unity on this PC (14 GB RAM) leaves too little memory, so each
# step waits up to WAIT_MIN minutes (default 90) for every Unity to be gone and 6 GB of commit to be free.
label="$1"; shift
cd "$(dirname "$0")/../.." || exit 1
U="/c/Program Files/Unity/Hub/Editor/6000.5.3f1/Editor/Unity.exe"
P="$(pwd -W)"
O="$P/Recordings/RoadNetwork_2026-12-12/jobs/$label"
T="ProjectHollywood.Editor.Tests.ControllerMenuPlayTests"
mkdir -p "$O"; rm -f "$O/done"
note() { echo "$* $(date +%H:%M:%S)" >> "$O/status.txt"; }
finish() { note "chain finished"; echo "done" > "$O/done"; exit 0; }
free_gb() { powershell -NoProfile -Command "\$o = Get-CimInstance Win32_OperatingSystem; '{0:N1}' -f (\$o.FreeVirtualMemory/1MB)" | tr -d '\r'; }

note "chain start: $*"
n=0
for step in "$@"; do
    case "$step" in method:*|tests:*) ;; *=*) export "$step"; note "set $step"; continue ;; esac
    waited=0
    while :; do
        mem="$(free_gb)"
        if ! tasklist | grep -qi "^Unity.exe" && [ "${mem%%.*}" -ge "${NEED_GB:-6}" ] 2>/dev/null; then
            sleep 8   # another project's chain starts its next Unity within seconds: look twice before taking the slot
            tasklist | grep -qi "^Unity.exe" || break
        fi
        if [ "$waited" -ge $(( ${WAIT_MIN:-90} * 60 )) ]; then note "REFUSED $step: still no free slot ($mem GB commit free)"; finish; fi
        sleep 12; waited=$((waited + 12))
    done
    disk="$(df -m /c | awk 'NR==2 {print $4}')"; note "starting $step: $mem GB commit, $disk MB disk free, waited ${waited}s"
    if [ "$disk" -lt 2000 ] 2>/dev/null; then note "REFUSED $step: under 2 GB free on C:"; finish; fi
    n=$((n + 1))
    case "$step" in
        method:*) m="${step#method:}"; "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod "$m" -logFile "$O/$n-${m##*.}.log" -quit ;;
        tests:*) spec="${step#tests:}"; name="${spec%%=*}"; list="${spec#*=}"; filter=""
            IFS=',' read -ra wanted <<< "$list"
            for w in "${wanted[@]}"; do case "$w" in *.*) filter="$filter;ProjectHollywood.Editor.Tests.$w" ;; *) filter="$filter;$T.$w" ;; esac; done
            "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name.xml" -testFilter "${filter#;};$T.NoSuchTestPlaceholder" -logFile "$O/$n-$name.log" ;;
    esac
    code=$?
    note "$step exit $code"
    case "$step" in method:*) if [ "$code" -ne 0 ]; then note "stopping: $step failed"; finish; fi ;; esac
done
finish
