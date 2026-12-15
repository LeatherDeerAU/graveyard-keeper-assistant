$ErrorActionPreference = 'Stop'
$publish = Join-Path (Split-Path $PSScriptRoot) 'scripts/windows/Publish-RuntimeMarker.ps1'
$testRoot = [System.IO.Directory]::CreateDirectory((Join-Path ([System.IO.Path]::GetTempPath()) ('KeeperMarker-' + [guid]::NewGuid())))
$marker = Join-Path $testRoot.FullName 'current.txt'
$prepared = Join-Path $testRoot.FullName 'current.tmp'
$old = 'old.dll ' + ('a' * 64)
$new = 'new.dll ' + ('b' * 64)
try {
    [System.IO.File]::WriteAllText($prepared, $old)
    & $publish $prepared $marker
    if ([System.IO.File]::ReadAllText($marker) -cne $old) { throw 'First publication failed.' }

    [System.IO.File]::WriteAllText($prepared, $new)
    $locked = [System.IO.File]::Open($prepared, 'Open', 'Read', 'None')
    try {
        $failed = $false
        try { & $publish $prepared $marker } catch [System.IO.IOException] { $failed = $true }
        if (!$failed -or [System.IO.File]::ReadAllText($marker) -cne $old) {
            throw 'An interrupted replacement must preserve the complete active marker.'
        }
    } finally { $locked.Dispose() }

    $reader = [System.IO.File]::Open($marker, 'Open', 'Read', 'Read, Delete')
    try {
        & $publish $prepared $marker
        $oldReader = [System.IO.StreamReader]::new($reader)
        try {
            if ($oldReader.ReadToEnd() -cne $old) { throw 'An active reader lost its original marker.' }
        } finally { $oldReader.Dispose() }
        if ([System.IO.File]::ReadAllText($marker) -cne $new -or [System.IO.File]::Exists($prepared)) {
            throw 'Replacement did not publish the complete new marker.'
        }
    } finally { $reader.Dispose() }
    Write-Output 'Runtime marker publication passed (create, interrupted replace, retry, concurrent reader).'
} finally {
    [System.IO.File]::Delete($prepared)
    [System.IO.File]::Delete($marker)
    $testRoot.Delete()
}
