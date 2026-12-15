param([Parameter(Mandatory=$true)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Config.ps1')
. (Join-Path $PSScriptRoot 'SourceGraph.ps1')

# Stage a checked development runtime for local game validation.
$buildOutput = @(& (Join-Path $PSScriptRoot 'Build.ps1') -CheckOnly -Loader -PassThru)
$build = $buildOutput[-1]
if ($buildOutput.Count -gt 1) { $buildOutput[0..($buildOutput.Count - 2)] | Write-Output }
& (Join-Path $PSScriptRoot 'Test-Planner.ps1') -RuntimePath $build.path -RequireCatalog

if ($build.buildSourceSha256 -ne (Get-KeeperBuildSnapshot -IncludeHost).Fingerprint) {
    throw 'Runtime or loader sources changed during release checks. Run packaging again.'
}
if ((Get-FileHash -LiteralPath $build.path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $build.sha256) {
    throw 'Runtime changed during checks.'
}
Copy-Item -LiteralPath $build.path -Destination (Join-Path $OutputDirectory $build.revision)
Set-Content -LiteralPath (Join-Path $OutputDirectory 'game.txt') -Value (Get-KeeperGameRoot) -Encoding UTF8
