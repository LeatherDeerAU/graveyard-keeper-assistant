param([string]$RuntimePath, [switch]$RequireCatalog)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Config.ps1')
. (Join-Path $PSScriptRoot 'SourceGraph.ps1')
$gameRoot = Get-KeeperGameRoot
$managedRoot = Get-KeeperManagedRoot $gameRoot
$json = Join-Path $managedRoot 'Newtonsoft.Json.dll'
$standard = Join-Path $managedRoot 'netstandard.dll'
Assert-KeeperBuildFiles @($json, $standard) 'Verify the Graveyard Keeper installation and KEEPER_GAME_ROOT.'
$compiler = Get-KeeperCompiler
$catalog = Join-Path $gameRoot 'BepInEx/KeeperAssistant/recipes.json'
$hasCatalog = Test-Path -LiteralPath $catalog -PathType Leaf
if ($RequireCatalog -and !$hasCatalog) {
    throw "Recipe catalog not found at '$catalog'. Enable [Diagnostics] ExportSnapshotJson in local.keeper.loader.cfg, restart the game and load a save to generate it."
}
& (Join-Path $script:KeeperSourceRoot 'tests/RuntimeMarker.Tests.ps1')
$testRoot = Join-Path $script:KeeperSourceRoot 'builds/tests'
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
Copy-Item -LiteralPath $json,$standard -Destination $testRoot
$core = @(Get-KeeperSources Core)
if (!$RuntimePath) { $RuntimePath = (& (Join-Path $PSScriptRoot 'Build.ps1') -CheckOnly -PassThru).path }
$null = Test-KeeperRuntimeArtifact $RuntimePath
foreach ($suite in (Get-KeeperGraph).SelectNodes('/Project/ItemGroup/KeeperTest')) {
    $name = $suite.Include
    $sources = $core + (Join-Path $script:KeeperSourceRoot ('tests/' + $name + '.cs'))
    foreach ($extra in ([string]$suite.ExtraSource -split ';')) {
        if ($extra.Trim()) { $sources += Join-Path $script:KeeperSourceRoot $extra.Trim() }
    }
    $exe = Join-Path $testRoot ($name + '.exe')
    & $compiler /nologo /target:exe /reference:System.IO.Compression.dll ('/main:' + $suite.EntryPoint) ('/out:' + $exe) ('/reference:' + $json) ('/reference:' + $standard) $sources
    if ($LASTEXITCODE -ne 0) { throw ($name + ' compilation failed.') }
    $arguments = @()
    if ($suite.UsesCatalog -eq 'true' -and $hasCatalog) { $arguments += $catalog }
    if ($suite.NeedsRuntime -eq 'true') {
        $null = Test-KeeperRuntimeArtifact $RuntimePath
        $arguments += $RuntimePath
    }
    & $exe @arguments | Tee-Object -FilePath (Join-Path $testRoot ($name + '-results.txt'))
    if ($LASTEXITCODE -ne 0) { throw ($name + ' failed.') }
}
$null = Test-KeeperRuntimeArtifact $RuntimePath
