# Local Windows build. No GitHub Actions, payment, administrator or upload required.
[CmdletBinding()]
param([string]$SdkRoot = "$env:LOCALAPPDATA\Android\Sdk", [string]$WorkRoot = "$env:LOCALAPPDATA\AuralithBuild")
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
function Run([string]$exe, [string[]]$argv) {
    & $exe @argv
    if ($LASTEXITCODE -ne 0) { throw "$exe failed (exit $LASTEXITCODE)" }
}
$git = (Get-Command git.exe -ErrorAction Stop).Source
$python = (Get-Command py.exe -ErrorAction SilentlyContinue)
if ($python) { $pythonExe = $python.Source; $pythonArgs = @('-3') }
else { $pythonExe = (Get-Command python.exe -ErrorAction Stop).Source; $pythonArgs = @() }
$javaCandidates = @()
if ($env:JAVA_HOME) { $javaCandidates += $env:JAVA_HOME }
$adoptium = Join-Path $env:ProgramFiles 'Eclipse Adoptium'
if (Test-Path $adoptium) { $javaCandidates += @(Get-ChildItem $adoptium -Directory -Filter 'jdk-21*' | Sort-Object Name -Descending | Select-Object -ExpandProperty FullName) }
$javaCandidates += (Join-Path $env:ProgramFiles 'Android\Android Studio\jbr')
$javaHome = $null
foreach ($candidate in $javaCandidates) {
    if (!(Test-Path (Join-Path $candidate 'bin\javac.exe'))) { continue }
    $version = & (Join-Path $candidate 'bin\javac.exe') -version
    if ("$version" -match '^javac 21(?:\.|$)') { $javaHome = $candidate; break }
}
if (!$javaHome) { throw 'Install JDK 21 (Eclipse Adoptium Temurin 21 JDK) and reopen PowerShell.' }
$env:JAVA_HOME = $javaHome
$env:PATH = "$javaHome\bin;$env:PATH"
$env:ANDROID_HOME = $SdkRoot
$env:ANDROID_SDK_ROOT = $SdkRoot
New-Item -ItemType Directory -Force $WorkRoot,$SdkRoot | Out-Null
$log = Join-Path $WorkRoot ('build-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.log')
Start-Transcript -Path $log
try {
    $sdk = Join-Path $SdkRoot 'cmdline-tools\latest\bin\sdkmanager.bat'
    if (!(Test-Path $sdk)) {
        $zip = Join-Path $WorkRoot 'android-cli-15859902.zip'
        $expected = '90ae805d20434428bffcb699c290860f19bb5f66a67e6b330067e3de801fb04a'
        if (!(Test-Path $zip) -or (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant() -ne $expected) {
            Invoke-WebRequest -UseBasicParsing -Uri 'https://dl.google.com/android/repository/commandlinetools-win-15859902_latest.zip' -OutFile $zip
        }
        if ((Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant() -ne $expected) { throw 'Android SDK download checksum mismatch.' }
        $tmp = Join-Path $WorkRoot ([Guid]::NewGuid().ToString())
        Expand-Archive -LiteralPath $zip -DestinationPath $tmp
        $tools = Join-Path $SdkRoot 'cmdline-tools'
        New-Item -ItemType Directory -Force $tools | Out-Null
        $latest = Join-Path $tools 'latest'
        if (Test-Path $latest) { throw "SDK tools directory exists but sdkmanager is missing: $latest. Repair it manually." }
        Move-Item -LiteralPath (Join-Path $tmp 'cmdline-tools') -Destination $latest
    }
    Write-Host 'Accept the Android SDK licenses when prompted.'
    Run $sdk @("--sdk_root=$SdkRoot",'--licenses')
    $listing = & $sdk "--sdk_root=$SdkRoot" --list
    if ($LASTEXITCODE -ne 0) { throw 'Cannot list Android SDK packages.' }
    $platform = $null
    foreach ($candidate in @('platforms;android-37','platforms;android-37.0')) {
        if ($listing | Where-Object { $_ -match ('^\s*'+[regex]::Escape($candidate)+'\s*\|') }) { $platform=$candidate; break }
    }
    if (!$platform) { throw 'Android SDK 37 not listed. Check SDK Manager or send this log; do not silently lower compileSdk.' }
    Run $sdk @("--sdk_root=$SdkRoot",'--install','platform-tools',$platform,'build-tools;36.0.0','ndk;27.0.12077973')
    $pin = Get-Content (Join-Path $PSScriptRoot 'upstream.json') -Raw | ConvertFrom-Json
    $sha = (& $git -C $root rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or $sha -notmatch '^[a-f0-9]{40}$') { throw 'Use a Git checkout of Auralith.' }
    $vivi = Join-Path $WorkRoot ('vivi-' + $sha.Substring(0,12))
    $marker = Join-Path $vivi 'AURALITH-MODIFICATIONS.md'
    if (!(Test-Path $vivi)) {
        Run $git @('init',$vivi)
        Run $git @('-C',$vivi,'remote','add','origin',$pin.repository)
        Run $git @('-C',$vivi,'fetch','--depth','1','origin',$pin.commit)
        Run $git @('-C',$vivi,'checkout','--detach','FETCH_HEAD')
        Run $pythonExe ($pythonArgs + @('-X','utf8',(Join-Path $PSScriptRoot 'prepare.py'),$vivi))
    } elseif (!(Test-Path $marker)) {
        throw "An incomplete source checkout exists at $vivi. Rename that directory before retrying."
    }
    Push-Location $vivi
    try {
        Run (Join-Path $vivi 'gradlew.bat') @('assembleUniversalFossDebug','--no-configuration-cache','--console=plain','--warning-mode','summary','--max-workers=2')
    } finally { Pop-Location }
    $apks = @(Get-ChildItem (Join-Path $vivi 'app\build\outputs\apk') -Recurse -Filter '*.apk' -File)
    if ($apks.Count -ne 1) { throw "Expected one APK; found $($apks.Count)." }
    $out = Join-Path $WorkRoot ('output-' + $sha.Substring(0,12))
    New-Item -ItemType Directory -Force $out | Out-Null
    $apk = Join-Path $out 'Auralith-ViVi.apk'
    Copy-Item -LiteralPath $apks[0].FullName -Destination $apk -Force
    $hash = (Get-FileHash $apk -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  Auralith-ViVi.apk" | Set-Content -Encoding ascii (Join-Path $out 'APK-SHA256.txt')
    $sha | Set-Content -Encoding ascii (Join-Path $out 'COMMIT.txt')
    Write-Host "APK: $apk" -ForegroundColor Green
    Write-Host "SHA256: $hash"
    Write-Host 'Compilation only: physical playback, UI and Island still need validation.'
    Invoke-Item $out
} finally {
    Stop-Transcript
    Write-Host "Log: $log"
}
