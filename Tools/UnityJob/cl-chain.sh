#!/bin/bash
# Cristal Lake Unity jobs (a copy of fh-chain.sh for the slasher-woods map), one fresh Unity process a step. Start it through start.ps1 so it outlives the Claude session.
#   cl-chain.sh <label> <step> [step...]
# Steps: android  windows  (crossplay dev builds, in this order)  build  occlusion  capture  playtest  survey  footage:<TestName>  footage-phone:<TestName> (windowed, phone tier emulated)  method:<Namespace.Class.Method>
#        tests:<name>=A,B,C (batch play tests: a bare method name is in ControllerMenuPlayTests, else Fixture.Method)
# Output: Recordings/CristalLake_2026-11-06/jobs/<label>/ with status.txt (one line a step, checked after a crash too),
# a log per step, and a file called done at the very end. Review shots go to shots_<label>, the survey to the usual survey.txt.
# D3D11 throughout: on this PC Unity's D3D12 crashes in D3D12Core.dll as it exits (exit 139, a 45 MB dump a time) and the
# survivor match once hung the device on it. A chain refuses to start next to another Unity, or with commit memory nearly gone.
label="$1"; shift
cd "$(dirname "$0")/../.." || exit 1
U="/c/Program Files/Unity/Hub/Editor/6000.5.3f1/Editor/Unity.exe"
P="$(pwd -W)"
O="$P/Recordings/CristalLake_2026-11-06/jobs/$label"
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
    if [ "$disk" -lt 400 ] 2>/dev/null; then note "REFUSED $step: under 400 MB free on C:"; finish; fi
    sleep 5   # a new editor right after the last one can exit at once
    case "$step" in
        build) "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod ProjectHollywood.Editor.CristalLake.CristalLakeBuilder.BuildAndVerify -logFile "$O/build.log" -quit ;;
        occlusion) "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod ProjectHollywood.Editor.OcclusionCullingBake.BakeCristalLake -logFile "$O/occlusion.log" -quit ;;
        capture) CL_SHOT_JPG=1 CL_SHOT_LABEL="shots_$label" "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod ProjectHollywood.Editor.CristalLake.CristalLakeValidation.Capture -logFile "$O/capture.log" -quit ;;
        playtest) "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/playtest.xml" -testFilter "$T.CristalLakePlaysAReceiptsMatch;$T.NoSuchTestPlaceholder" -logFile "$O/playtest.log" ;;
        survey) PH_EMULATE_PHONE=1 PHONE_SURVEY_MAP=CristalLake PHONE_COUNT_LABEL="$label" "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/survey.xml" -testFilter "$T.PhoneDrawSurvey;$T.NoSuchTestPlaceholder" -logFile "$O/survey.log" ;;
        bench) # balance matches on this map, all in one editor: BENCH_AI AI-Diddy runs and BENCH_PILOT piloted ones (env overrides), output Recordings/SurvivorAi_2026-10-20/bench_cl<label>*.txt
            BENCH_MAP=CristalLake BENCH_LABEL="cl$label" BENCH_AI="${BENCH_AI:-4}" BENCH_PILOT="${BENCH_PILOT:-3}" BENCH_SCALE="${BENCH_SCALE:-8}" "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/bench.xml" -testFilter "$T.SurvivorAiBalanceRun;$T.NoSuchTestPlaceholder" -logFile "$O/bench.log" ;;
        android) [ -d "$P/Library/Bee/Android/Prj/IL2CPP/Gradle" ] && cmd //c attrib -R "$(cygpath -w "$P/Library/Bee/Android/Prj/IL2CPP/Gradle")\*" //S //D > /dev/null 2>&1   # read-only dirs break Gradle's mergeDebugNativeLibs
            "$U" -batchmode -projectPath "$P" -executeMethod ProjectHollywood.Editor.CrossplayDevBuilds.BuildAndroid -logFile "$O/android.log" -quit ;;
        windows) "$U" -batchmode -projectPath "$P" -executeMethod ProjectHollywood.Editor.CrossplayDevBuilds.BuildWindows -logFile "$O/windows.log" -quit ;;
        tests:*) spec="${step#tests:}"; name="${spec%%=*}"; list="${spec#*=}"; filter=""
            # tests:<name>=A,B,C  (a bare method is in ControllerMenuPlayTests; Fixture.Method for another fixture)
            IFS=',' read -ra wanted <<< "$list"
            for w in "${wanted[@]}"; do case "$w" in *.*) filter="$filter;ProjectHollywood.Editor.Tests.$w" ;; *) filter="$filter;$T.$w" ;; esac; done
            "$U" -force-d3d11 -batchmode -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name.xml" -testFilter "${filter#;};$T.NoSuchTestPlaceholder" -logFile "$O/$name.log" ;;
        footage-phone:*) name="${step#footage-phone:}"; PH_EMULATE_PHONE=1 "$U" -force-d3d11 -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name-phone.xml" -testFilter "$T.$name;$T.NoSuchTestPlaceholder" -logFile "$O/$name-phone.log" ;;
        footage:*) name="${step#footage:}"; "$U" -force-d3d11 -projectPath "$P" -runTests -testPlatform EditMode -testResults "$O/$name.xml" -testFilter "$T.$name;$T.NoSuchTestPlaceholder" -logFile "$O/$name.log" ;;
        method:*) m="${step#method:}"; "$U" -force-d3d11 -batchmode -projectPath "$P" -executeMethod "$m" -logFile "$O/${m##*.}.log" -quit ;;   # any static editor method
        *) note "unknown step $step"; continue ;;
    esac
    code=$?
    note "$step exit $code"
    if [ "$step" = build ] && [ "$code" -ne 0 ]; then note "stopping: the build failed"; finish; fi
done
finish
