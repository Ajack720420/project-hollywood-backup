#!/bin/bash
# Bot-match audits (SurvivorAiBalanceRun + BotBehaviourAudit), one fresh Unity process a map. Start it through start.ps1 so
# it outlives the Claude session:
#   powershell -File Tools/UnityJob/start.ps1 ai-bench.sh <label> <map>[:<ai>[:<pilot>[:<difficulty>[:<scale>]]]] ...
#   e.g. ai-bench.sh base FreakwoodHills:2:1 DetroitNeighborhood:2:1 WhiteParty:2:1 CristalLake:2:1
# <ai> matches are the AI Diddy against three bot guests, <pilot> ones a human-like Diddy against four (defaults 2 and 1),
# on Normal at 5x. Output: Recordings/AiAudit/<label>/ with status.txt (one line a step), a Unity log per map,
# bench_<fh|dt|wp|cl|ap><a|p><n>.txt per match, and a file called done at the very end.
# Summarise with: python Tools/UnityJob/ai-bench-summary.py <label> [<label> ...]
label="$1"; shift
cd "$(dirname "$0")/../.." || exit 1
U="/c/Program Files/Unity/Hub/Editor/6000.5.3f1/Editor/Unity.exe"
P="$(pwd -W)"
O="$P/Recordings/AiAudit/$label"
T="ProjectHollywood.Editor.Tests.ControllerMenuPlayTests"
mkdir -p "$O"; rm -f "$O/done"
note() { echo "$* $(date +%H:%M:%S)" >> "$O/status.txt"; }
finish() { note "chain finished"; echo "done" > "$O/done"; exit 0; }
free_gb() { powershell -NoProfile -Command "\$o = Get-CimInstance Win32_OperatingSystem; '{0:N1} GB commit free, {1:N1} GB RAM free' -f (\$o.FreeVirtualMemory/1MB), (\$o.FreePhysicalMemory/1MB)" | tr -d '\r'; }

note "chain start: $*"
if tasklist | grep -qi "^Unity.exe"; then note "REFUSED: another Unity is running"; finish; fi
for step in "$@"; do
    # tests:<name>=A,B,C  runs those tests in one fresh Unity (a bare method name is in ControllerMenuPlayTests, else
    # Fixture.Method or a whole Fixture under ProjectHollywood.Editor.Tests); results in <name>.xml / <name>.log.
    if [ "${step%%:*}" = tests ]; then
        spec="${step#tests:}"; name="${spec%%=*}"; list="${spec#*=}"; filter=""
        IFS=',' read -ra wanted <<< "$list"
        for w in "${wanted[@]}"; do case "$w" in *.*|*Tests) filter="$filter;ProjectHollywood.Editor.Tests.$w" ;; *) filter="$filter;$T.$w" ;; esac; done
        mem="$(free_gb)"; note "memory before $name: $mem"
        sleep 5
        "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name.xml" -testFilter "${filter#;};$T.NoSuchTestPlaceholder" -logFile "$O/$name.log"
        note "$name exit $?"
        continue
    fi
    IFS=':' read -r map ai pilot difficulty scale <<< "$step"
    case "$map" in
        FreakwoodHills) code=fh ;; DetroitNeighborhood) code=dt ;; WhiteParty) code=wp ;; CristalLake) code=cl ;; AfterParty) code=ap ;;
        *) note "unknown map $map"; continue ;;
    esac
    mem="$(free_gb)"; note "memory before $map: $mem"
    commit="${mem%% GB*}"
    if [ "${commit%%.*}" -lt 4 ] 2>/dev/null; then note "REFUSED $map: under 4 GB of commit left"; finish; fi
    disk="$(df -m /c | awk 'NR==2 {print $4}')"; note "disk free before $map: $disk MB"
    if [ "$disk" -lt 400 ] 2>/dev/null; then note "REFUSED $map: under 400 MB free on C:"; finish; fi
    sleep 5   # a new editor right after the last one can exit at once
    BENCH_DIR="Recordings/AiAudit/$label" BENCH_MAP="$map" BENCH_LABEL="$code" BENCH_AI="${ai:-2}" BENCH_PILOT="${pilot:-1}" \
        BENCH_DIFFICULTY="${difficulty:-Normal}" BENCH_SCALE="${scale:-5}" \
        "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$code.xml" \
        -testFilter "$T.SurvivorAiBalanceRun;$T.NoSuchTestPlaceholder" -logFile "$O/$code.log"
    note "$map exit $? ($(ls "$O" | grep -c "^bench_$code") bench files)"
done
finish
