#!/bin/bash
# Locomotion work's Unity jobs (LOCOMOTION_ANIMATION_PLAN_2026-11-16.md), one fresh Unity process a step. Start it through
# start.ps1 so it outlives the Claude session:
#   powershell -File Tools/UnityJob/start.ps1 loco-chain.sh <label> <step> [step...]
# Steps: gym                  the locomotion course (LocomotionGymCourse): numbers, strips and a clip in Recordings/Locomotion_2026-11/<label>/
#        gym-novideo          the same without the clip (quicker)
#        gym-phone            the course with the phone profile (PH_EMULATE_PHONE=1), folder <label>-phone
#        footage:<Test>       a windowed match clip (ControllerMenuPlayTests.<Test>), 90 s unless FOOTAGE_SECONDS is set
#        gym-only:a,b         only the segments whose name contains a or b (folder <label>-only)
#        gym-look-only:a,b    the same with PH_FACING=look, the body always facing the look (folder <label>-look)
#        gym-noair-only:a,b   the same with PH_AIR=off, the air, landings and vaults as before phase 5 (folder <label>-noair)
#        gym-weight-only:a,b  the same with the movement weight on (PH_WEIGHT, phase 6; folder <label>-weight); gym-weight: whole course, no clip
#        weight-raw:<name>=<filter>  tests with the movement weight on
#        tests:<name>=A,B,C   batch play tests (a bare method name is in ControllerMenuPlayTests, else Fixture.Method)
#        raw:<name>=<filter>  any NUnit filter as is (a whole fixture: ProjectHollywood.Editor.Tests.MotionPackTests)
#        method-gui:<Namespace.Class.Method>   the same in a windowed editor
#        method:<Namespace.Class.Method>   any static editor method
#        compile              open the project and quit, to import and compile (errors: grep "error CS" in compile.log)
# Output: Recordings/Locomotion_2026-11/jobs/<label>/ with status.txt (one line a step), a log per step, and a file called done.
# D3D11 throughout (Unity's D3D12 crashes on exit on this PC). Refuses to start beside another Unity or with commit memory nearly gone.
label="$1"; shift
cd "$(dirname "$0")/../.." || exit 1
U="/c/Program Files/Unity/Hub/Editor/6000.5.3f1/Editor/Unity.exe"
P="$(pwd -W)"
O="$P/Recordings/Locomotion_2026-11/jobs/$label"
T="ProjectHollywood.Editor.Tests.ControllerMenuPlayTests"
mkdir -p "$O"; rm -f "$O/done"
note() { echo "$* $(date +%H:%M:%S)" >> "$O/status.txt"; }
finish() { note "chain finished"; echo "done" > "$O/done"; exit 0; }
free_gb() { powershell -NoProfile -Command "\$o = Get-CimInstance Win32_OperatingSystem; '{0:N1} GB commit free, {1:N1} GB RAM free' -f (\$o.FreeVirtualMemory/1MB), (\$o.FreePhysicalMemory/1MB)" | tr -d '\r'; }
gym() { "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/gym-$LOCO_GYM_LABEL.xml" -testFilter "$T.LocomotionGymCourse;$T.NoSuchTestPlaceholder" -logFile "$O/gym-$LOCO_GYM_LABEL.log"; }

note "chain start: $*"
if tasklist | grep -qi "^Unity.exe"; then note "REFUSED: another Unity is running"; finish; fi
for step in "$@"; do
    mem="$(free_gb)"; note "memory before $step: $mem"
    commit="${mem%% GB*}"
    if [ "${commit%%.*}" -lt 4 ] 2>/dev/null; then note "REFUSED $step: under 4 GB of commit left"; finish; fi
    disk="$(df -m /c | awk 'NR==2 {print $4}')"; note "disk free before $step: $disk MB"
    if [ "$disk" -lt 1000 ] 2>/dev/null; then note "REFUSED $step: under 1 GB free on C:"; finish; fi
    sleep 5   # a new editor right after the last one can exit at once
    case "$step" in
        gym) LOCO_GYM_LABEL="$label" gym ;;
        gym-novideo) LOCO_GYM_LABEL="$label" LOCO_GYM_VIDEO=0 gym ;;
        gym-phone) PH_EMULATE_PHONE=1 LOCO_GYM_LABEL="$label-phone" LOCO_GYM_VIDEO=0 gym ;;   # the phone profile's level of detail and costs
        footage:*) name="${step#footage:}"; FOOTAGE_SECONDS="${FOOTAGE_SECONDS:-90}" "$U" -force-d3d11 -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name.xml" -testFilter "$T.$name;$T.NoSuchTestPlaceholder" -logFile "$O/$name.log" ;;   # windowed match clip, 90 s unless FOOTAGE_SECONDS
        gym-only:*) LOCO_GYM_LABEL="$label-only" LOCO_GYM_ONLY="${step#gym-only:}" gym ;;
        gym-noground-only:*) PH_GROUNDING=off LOCO_GYM_LABEL="$label-noground" LOCO_GYM_ONLY="${step#gym-noground-only:}" gym ;;   # feet on the ground off (before phase 3)
        gym-noground) PH_GROUNDING=off LOCO_GYM_LABEL="$label-noground" LOCO_GYM_VIDEO=0 gym ;;
        gym-sweep:*) spec="${step#gym-sweep:}"; LOCO_GYM_LABEL="$label-sweep" LOCO_GYM_VIDEO=0 LOCO_GYM_ONLY="${spec%%|*}" LOCO_GYM_VARIANTS="${spec#*|}" gym ;;   # gym-sweep:<segments>|<A:settings;B:settings> one run, several feet-pass variants
        gym-look-only:*) PH_FACING=look LOCO_GYM_LABEL="$label-look" LOCO_GYM_ONLY="${step#gym-look-only:}" gym ;;   # the body always faces the look (before phase 2), for before/after
        gym-noair-only:*) PH_AIR=off LOCO_GYM_LABEL="$label-noair" LOCO_GYM_ONLY="${step#gym-noair-only:}" gym ;;   # jumps, landings and vaults as before phase 5
        gym-weight-only:*) PH_WEIGHT="${LOCO_WEIGHT:-0.15,0.12}" LOCO_GYM_LABEL="$label-weight" LOCO_GYM_ONLY="${step#gym-weight-only:}" gym ;;   # movement weight on (phase 6; LOCO_WEIGHT=accel,brake seconds)
        gym-weight) PH_WEIGHT="${LOCO_WEIGHT:-0.15,0.12}" LOCO_GYM_LABEL="$label-weight" LOCO_GYM_VIDEO=0 gym ;;
        weight-raw:*) spec="${step#weight-raw:}"; name="${spec%%=*}"; filter="${spec#*=}"   # raw tests with the movement weight on
            PH_WEIGHT="${LOCO_WEIGHT:-0.15,0.12}" "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name.xml" -testFilter "$filter;$T.NoSuchTestPlaceholder" -logFile "$O/$name.log" ;;
        tests:*) spec="${step#tests:}"; name="${spec%%=*}"; list="${spec#*=}"; filter=""
            IFS=',' read -ra wanted <<< "$list"
            for w in "${wanted[@]}"; do case "$w" in *.*) filter="$filter;ProjectHollywood.Editor.Tests.$w" ;; *) filter="$filter;$T.$w" ;; esac; done
            "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name.xml" -testFilter "${filter#;};$T.NoSuchTestPlaceholder" -logFile "$O/$name.log" ;;
        raw:*) spec="${step#raw:}"; name="${spec%%=*}"; filter="${spec#*=}"   # raw:<name>=<full NUnit filter, e.g. ProjectHollywood.Editor.Tests.MotionPackTests;...>
            "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name.xml" -testFilter "$filter;$T.NoSuchTestPlaceholder" -logFile "$O/$name.log" ;;
        method-gui:*) m="${step#method-gui:}"; "$U" -force-d3d11 -projectPath "$P" -executeMethod "$m" -logFile "$O/${m##*.}-gui.log" -quit ;;   # windowed: some recovered models load only outside batch mode
        method:*) m="${step#method:}"; "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod "$m" -logFile "$O/${m##*.}.log" -quit ;;
        compile) "$U" -force-d3d11 -batchmode -projectPath "$P" -logFile "$O/compile.log" -quit ;;
        *) note "unknown step $step"; continue ;;
    esac
    code=$?
    note "$step exit $code"
done
finish
