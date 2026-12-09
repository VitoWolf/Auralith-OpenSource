#!/usr/bin/env bash
# Run every gate on the exact compiled APK; no ignored failure or fallback archive.
set -euo pipefail
trap 'rc=$?; if [ "$rc" -ne 0 ]; then echo "::error::Android validation failed ($rc)"; free -h || true; df -h "$HOME" || true; adb devices -l || true; timeout 12s adb logcat -b crash -d -t 80 || true; fi' EXIT
package=com.auralith.mobile.preview
runner="$package.test/androidx.test.runner.AndroidJUnitRunner"
adb install -r -t engine-qa/Auralith-Android-Integrated.apk
adb install -r -t engine-qa/instrumentation.apk
adb shell pm grant "$package" android.permission.POST_NOTIFICATIONS
# Small physical framebuffer, tablet logical dp. Reduces host SwiftShader memory pressure.
adb shell settings put system accelerometer_rotation 0
adb shell settings put system user_rotation 0
adb shell wm size 1000x640
adb shell wm density 120
adb shell wm size
adb shell wm density
adb shell input keyevent 82
sleep 3
run_suite(){
 local test="$1" report="$2" layout="$3" pattern="$4"
 timeout 240s adb shell am instrument -w -r -e class "$package.$test" -e auralithLayout "$layout" "$runner" | tee "engine-qa/$report"
 grep -Eq "$pattern" "engine-qa/$report"
 ! grep -Eq 'FAILURES!!!|INSTRUMENTATION_FAILED|Process crashed|shortMsg=' "engine-qa/$report"
 adb shell getprop sys.boot_completed | grep -Fx 1
}
run_suite PlaybackSmokeTest instrumentation.txt tablet '^OK \(9 tests\)'
run_suite NetworkPlaybackTest network-report.txt tablet '^OK \(3 tests\)'
adb shell am force-stop "$package"
adb shell wm size 360x800
adb shell wm density 160
sleep 3
run_suite 'PlaybackSmokeTest#signatureDesignUsesArtworkHueAndSquareResponsiveLayout' phone-layout.txt phone '^OK \(1 test\)'
