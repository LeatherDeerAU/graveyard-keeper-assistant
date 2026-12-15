. (Join-Path $PSScriptRoot 'SourceGraph.ps1')
$ErrorActionPreference = 'Stop'
$last = ''
$observed = ''
$changedAt = [DateTime]::UtcNow
$attempts = 0
$retryAt = [DateTime]::MinValue
Write-Output 'Watching runtime .cs files. Save to build and hot reload; Ctrl+C stops watching.'
while ($true) {
    # Wait for a quiet interval so editor writes or multi-file saves produce one build.
    try {
        $hash = Get-KeeperFingerprint
        if (!$hash) { throw 'No runtime sources found.' }
    } catch {
        # Editors can briefly rename or exclusively lock a file while saving.
        Start-Sleep -Milliseconds 100
        continue
    }
    if ($hash -ne $observed) { $observed = $hash; $changedAt = [DateTime]::UtcNow; $attempts = 0 }
    if ($hash -ne $last -and $attempts -lt 3 -and [DateTime]::UtcNow -ge $retryAt -and ([DateTime]::UtcNow - $changedAt).TotalMilliseconds -ge 300) {
        try {
            & (Join-Path $PSScriptRoot 'Build.ps1')
            $last = $hash
        } catch {
            $attempts++
            $retryAt = [DateTime]::UtcNow.AddSeconds(2)
            Write-Warning $_
            Write-Warning 'Previous build remains active. Retrying up to 3 times; fix and save for further retries.'
        }
    }
    Start-Sleep -Milliseconds 100
}
