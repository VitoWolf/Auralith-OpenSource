#!/usr/bin/env bash
set -euo pipefail
trap 'rc=$?; if [ "$rc" -ne 0 ]; then adb devices -l || true; timeout 12s adb logcat -b crash -d -t 100 || true; fi' EXIT
pkg=com.auralith.vivi.debug
adb install -r -t vivi-qa/Auralith-ViVi.apk
adb shell pm grant "$pkg" android.permission.POST_NOTIFICATIONS
adb shell settings put system accelerometer_rotation 0
adb shell settings put system user_rotation 0
adb logcat -c
run_layout(){
 local label="$1" size="$2" density="$3"
 adb shell am force-stop "$pkg"
 adb shell wm size "$size"
 adb shell wm density "$density"
 sleep 3
 adb shell am start -W -n "$pkg/com.music.vivi.MainActivity" | tee "vivi-qa/$label-start.txt"
 grep -q 'Status: ok' "vivi-qa/$label-start.txt"
 sleep 12
 adb shell pidof "$pkg" | grep -Eq '[0-9]+'
 adb shell dumpsys activity activities | grep -E 'mResumedActivity|topResumedActivity' | grep -F "$pkg"
 adb exec-out screencap -p > "vivi-qa/$label.png"
 test "$(wc -c < "vivi-qa/$label.png")" -gt 4096
 echo "PASS $label launch" | tee -a vivi-qa/launch-report.txt
}
run_layout phone 360x800 160
run_layout tablet 1000x640 120
adb logcat -b crash -d > vivi-qa/crash.txt
if grep -F "Process: $pkg," vivi-qa/crash.txt; then exit 1; fi
(cd vivi-qa && sha256sum -c APK-SHA256.txt)
