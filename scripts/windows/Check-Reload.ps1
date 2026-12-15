param([int]$TimeoutSeconds = 5)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Config.ps1')
$gameRoot = Get-KeeperGameRoot
$root = Join-Path $gameRoot 'BepInEx\KeeperAssistant'
$timer = [Diagnostics.Stopwatch]::StartNew()
do {
    $parts = (Get-Content -LiteralPath (Join-Path $root 'current.txt') -Raw).Trim() -split '\s+'
    if ($parts.Count -gt 2 -or $parts[0] -notmatch '^[^/\\:]+\.dll$' -or ($parts.Count -eq 2 -and $parts[1] -notmatch '^[a-fA-F0-9]{64}$')) { throw 'Invalid current.txt marker.' }
    $expected = $parts[0]
    $expectedHash = if ($parts.Count -eq 2) { $parts[1].ToLowerInvariant() } else { $null }
    if ($expectedHash -and (Get-FileHash -LiteralPath (Join-Path $root ('runtime/' + $expected)) -Algorithm SHA256).Hash.ToLowerInvariant() -ne $expectedHash) { throw 'Published runtime SHA-256 mismatch.' }
    $status = $null
    $state = $null
    try { $status = Get-Content -LiteralPath (Join-Path $root 'loader-status.json') -Raw | ConvertFrom-Json } catch {}
    # Legacy loaders always export state. Current loaders report the effective setting.
    $expectSnapshot = $null -eq $status -or $status.snapshotExportEnabled -ne $false
    if ($expectSnapshot) {
        try { $state = Get-Content -LiteralPath (Join-Path $root 'state.json') -Raw | ConvertFrom-Json } catch {}
    }
    $gameProcess = $null
    if ($status) { $gameProcess = Get-Process -Id $status.pid -ErrorAction SilentlyContinue }
    $live = $gameProcess -and $gameProcess.Path -eq (Join-Path $gameRoot 'Graveyard Keeper.exe')
    $fresh = $false
    if ($state -and $state.updatedUtc) {
        $updated = if ($state.updatedUtc -is [DateTime]) { $state.updatedUtc.ToUniversalTime() } else { [DateTimeOffset]::Parse($state.updatedUtc).UtcDateTime }
        $age = ([DateTime]::UtcNow - $updated).TotalSeconds
        $fresh = $age -ge -1 -and $age -le 3
    }
    $accepted = $fresh -and $state.runtimeRevision -eq $expected
    if ($live -and !$expectSnapshot -and $status.updatedUtc) {
        # Reject a stale status file if Windows has reused the game process ID.
        $activated = if ($status.updatedUtc -is [DateTime]) { $status.updatedUtc.ToUniversalTime() } else { [DateTimeOffset]::Parse($status.updatedUtc).UtcDateTime }
        $accepted = $activated -ge $gameProcess.StartTime.ToUniversalTime()
    }
    if ($live -and $accepted -and $status.revision -eq $expected -and !$status.error -and (!$expectedHash -or $status.runtimeSha256 -eq $expectedHash)) {
        [pscustomobject]@{ result = 'active'; pid = $status.pid; revision = $expected; reloadCount = $status.reloadCount; stateUpdatedUtc = $state.updatedUtc; verifiedMilliseconds = $timer.ElapsedMilliseconds }
        return
    }
    Start-Sleep -Milliseconds 100
} while ($timer.Elapsed.TotalSeconds -lt $TimeoutSeconds)
if (!$live) { Write-Output 'Game is not running. Published version will load on the next launch.'; exit 2 }
if ($status -and $status.error) { throw ('Runtime error: ' + $status.error) }
Write-Output ('Published but not yet verified: ' + $expected + '. If the game is minimized, return to it so Unity can process frames, then run Check-Reload.ps1 again.')
exit 2
