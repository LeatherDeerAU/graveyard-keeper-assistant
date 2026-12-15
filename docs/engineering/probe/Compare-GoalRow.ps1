param([string]$Baseline = 'HEAD')
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
. (Join-Path $repo 'scripts/windows/Config.ps1')
$managed = Join-Path (Get-KeeperGameRoot) 'Graveyard Keeper_Data/Managed'
$build = Join-Path $repo '.cache/goal-row-probe'
$archive = Join-Path $build 'baseline.zip'
$before = Join-Path $build 'baseline'
New-Item -ItemType Directory -Force -Path $build | Out-Null
$revision = git -C $repo rev-parse --verify --end-of-options "$Baseline^{commit}"
if ($LASTEXITCODE -ne 0) { throw "Unknown baseline $Baseline" }
& git -C $repo archive --format=zip -o $archive $revision -- Sources.props src scripts/windows/SourceGraph.ps1
if ($LASTEXITCODE) { throw 'git archive failed.' }
Expand-Archive -LiteralPath $archive -DestinationPath $before -Force
Copy-Item -LiteralPath (Join-Path $managed 'Newtonsoft.Json.dll'),(Join-Path $managed 'netstandard.dll') -Destination $build -Force
$compiler = 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$json = Join-Path $build 'Newtonsoft.Json.dll'
$standard = Join-Path $build 'netstandard.dll'
$probe = Join-Path $PSScriptRoot 'GoalRowProbe.cs'

function Invoke-GoalRowProbe([string]$sourceRoot, [string]$name) {
    . (Join-Path $sourceRoot 'scripts/windows/SourceGraph.ps1')
    $sources = @(Get-KeeperSources Core)
    $exe = Join-Path $build ($name + '.exe')
    & $compiler /nologo /target:exe /main:GoalRowProbe ('/out:' + $exe) ('/reference:' + $json) ('/reference:' + $standard) $sources $probe
    if ($LASTEXITCODE) { throw "$name compilation failed." }
    Write-Output $name
    & $exe
    if ($LASTEXITCODE) { throw "$name run failed." }
}

Invoke-GoalRowProbe $before $revision
Invoke-GoalRowProbe $repo 'working-copy'
