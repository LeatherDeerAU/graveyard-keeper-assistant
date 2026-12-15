# Shared source/test graph. Paths are relative to this repository, never to the caller.
$script:KeeperSourceRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
function Get-KeeperGraph {
    [xml](Get-Content -LiteralPath (Join-Path $script:KeeperSourceRoot 'Sources.props') -Raw)
}
function Get-KeeperSources([ValidateSet('Core','Runtime','Host','UiReview')] [string]$Kind, [xml]$Graph = (Get-KeeperGraph)) {
    $tags = if ($Kind -eq 'Runtime') { @('CoreSource','RuntimeSource') } else { @($Kind + 'Source') }
    foreach ($tag in $tags) {
        foreach ($node in $graph.SelectNodes('/Project/ItemGroup/' + $tag)) {
            Join-Path $script:KeeperSourceRoot $node.Include
        }
    }
}
function Get-KeeperRelativePath([string]$BasePath, [string]$TargetPath) {
    $base = [System.IO.Path]::GetFullPath($BasePath).TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    $target = [System.IO.Path]::GetFullPath($TargetPath)
    if ($target.StartsWith($base, [System.StringComparison]::OrdinalIgnoreCase)) {
        return $target.Substring($base.Length).Replace('\', '/')
    }
    $baseUri = New-Object System.Uri($base)
    $targetUri = New-Object System.Uri($target)
    return [System.Uri]::UnescapeDataString($baseUri.MakeRelativeUri($targetUri).ToString()).Replace('\', '/')
}
function Get-KeeperBuildSnapshot([switch]$IncludeHost, [switch]$UiReview) {
    # Parse the exact manifest bytes included in the fingerprint: no second manifest read.
    $manifest = [System.IO.File]::ReadAllText((Join-Path $script:KeeperSourceRoot 'Sources.props'))
    [xml]$graph = $manifest
    $runtime = @(Get-KeeperSources Runtime $graph)
    if ($UiReview) { $runtime += @(Get-KeeperSources UiReview $graph) }
    $hostSources = @(Get-KeeperSources Host $graph)
    $checkedSources = $runtime
    if ($IncludeHost) { $checkedSources += $hostSources }
    $fingerprintText = $manifest + '|' + (($checkedSources | ForEach-Object {
        $relative = Get-KeeperRelativePath $script:KeeperSourceRoot $_
        $relative + ':' + (Get-FileHash -LiteralPath $_).Hash
    }) -join '|')
    $hasher = [System.Security.Cryptography.SHA256]::Create()
    try { $fingerprint = [BitConverter]::ToString($hasher.ComputeHash([Text.Encoding]::UTF8.GetBytes($fingerprintText))).Replace('-', '').ToLowerInvariant() }
    finally { $hasher.Dispose() }
    [pscustomobject]@{ Graph = $graph; Runtime = $runtime; Host = $hostSources; Fingerprint = $fingerprint }
}
function Test-KeeperRuntimeArtifact([string]$Path) {
    $artifact = Get-Content -LiteralPath ($Path + '.build.json') -Raw | ConvertFrom-Json
    $current = Get-KeeperBuildSnapshot -UiReview:([bool]$artifact.uiReview)
    if ($artifact.sourceSha256 -ne $current.Fingerprint) { throw 'Runtime sources changed; run a new check build.' }
    if ($artifact.sha256 -ne (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()) { throw 'Runtime DLL SHA-256 mismatch; run a new check build.' }
    return $artifact
}
function Get-KeeperFingerprint {
    (Get-KeeperBuildSnapshot).Fingerprint
}
