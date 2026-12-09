param(
  [Parameter(Mandatory=$true)][string]$Executable,
  [Parameter(Mandatory=$true)][string]$DataDirectory
)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path $Executable).Path
New-Item -ItemType Directory -Force -Path $DataDirectory | Out-Null
$dataPath = (Resolve-Path $DataDirectory).Path

$psi = [System.Diagnostics.ProcessStartInfo]::new()
$psi.FileName = $exe
$psi.WorkingDirectory = Split-Path $exe -Parent
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$psi.RedirectStandardInput = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $false
$psi.ArgumentList.Add('--auralith-bridge')
$psi.ArgumentList.Add('--data-dir')
$psi.ArgumentList.Add($dataPath)

$p = [System.Diagnostics.Process]::new()
$p.StartInfo = $psi
try {
  if (!$p.Start()) { throw 'OpenTune headless process did not start.' }

  function Wait-BridgeMessage([System.Diagnostics.Process]$Process, [string]$Expected, [int]$TimeoutSeconds) {
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([DateTime]::UtcNow -lt $deadline) {
      $remaining = [int][Math]::Max(1, ($deadline - [DateTime]::UtcNow).TotalMilliseconds)
      $read = $Process.StandardOutput.ReadLineAsync()
      if (!$read.Wait($remaining)) { throw "Timeout waiting for OpenTune $Expected." }
      $line = $read.GetAwaiter().GetResult()
      if ($null -eq $line) { throw "OpenTune stdout closed before $Expected." }
      try { $message = ConvertFrom-Json -InputObject $line -ErrorAction Stop } catch { continue }
      if ($message.type -eq $Expected) { return }
    }
    throw "Timeout waiting for OpenTune $Expected."
  }

  Wait-BridgeMessage -Process $p -Expected 'ready' -TimeoutSeconds 60
  $p.StandardInput.WriteLine('{"cmd":"ping"}')
  $p.StandardInput.Flush()
  Wait-BridgeMessage -Process $p -Expected 'pong' -TimeoutSeconds 15

  $p.StandardInput.WriteLine('{"cmd":"shutdown"}')
  $p.StandardInput.Flush()
  if (!$p.WaitForExit(10000)) { throw 'OpenTune did not shut down cleanly after the shutdown command.' }
  if ($p.ExitCode -ne 0) { throw "OpenTune exited with code $($p.ExitCode)." }
  Write-Host 'PASS OpenTune headless process start, ready handshake, JSON-lines ping/pong and clean shutdown.'
}
finally {
  if ($p -and !$p.HasExited) { $p.Kill($true); $p.WaitForExit(3000) }
  if ($p) { $p.Dispose() }
}
