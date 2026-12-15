param([switch]$Loader, [switch]$CheckOnly, [switch]$UiReview, [switch]$PassThru)
$ErrorActionPreference = 'Stop'
$buildMutex = [System.Threading.Mutex]::new($false, 'Local\KeeperAssistantBuild')
$hasLock = $false
try {
try { $hasLock = $buildMutex.WaitOne(30000) } catch [System.Threading.AbandonedMutexException] { $hasLock = $true }
if (!$hasLock) { throw 'Another Keeper Assistant build is still running.' }
$timer = [System.Diagnostics.Stopwatch]::StartNew()
. (Join-Path $PSScriptRoot 'Config.ps1')
. (Join-Path $PSScriptRoot 'SourceGraph.ps1')
$gameRoot = Get-KeeperGameRoot
$managedRoot = Get-KeeperManagedRoot $gameRoot
$gameFiles = @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.IMGUIModule.dll','UnityEngine.InputLegacyModule.dll','UnityEngine.TextRenderingModule.dll','Newtonsoft.Json.dll','netstandard.dll','System.IO.Compression.dll') | ForEach-Object { Join-Path $managedRoot $_ }
$bepinexFiles = @('BepInEx.dll', '0Harmony.dll') | ForEach-Object { Join-Path $gameRoot ('BepInEx/core/' + $_) }
Assert-KeeperBuildFiles $gameFiles 'Verify the Graveyard Keeper installation and KEEPER_GAME_ROOT.'
Assert-KeeperBuildFiles $bepinexFiles 'Install BepInEx 5 x86 in KEEPER_GAME_ROOT.'
$refs = ($gameFiles + $bepinexFiles) | ForEach-Object { '/reference:' + $_ }
$compiler = Get-KeeperCompiler
$plugin = Join-Path $gameRoot 'BepInEx/plugins/KeeperAssistant/KeeperLoader.dll'
if (!$CheckOnly) {
    $plugins = Join-Path $gameRoot 'BepInEx/plugins'
    if ((Test-Path -LiteralPath $plugins) -and (Get-ChildItem -LiteralPath $plugins -Recurse -Filter KeeperAssistant.dll -File)) {
        throw 'Move the release plugin out of plugins before installing a development build.'
    }
    if ($Loader) {
        if (Get-Process -Name 'Graveyard Keeper' -ErrorAction SilentlyContinue) { throw 'Close the game before installing KeeperLoader (-Loader).' }
    } else {
        try { $loaderManifest = Get-Content -LiteralPath ($plugin + '.manifest.json') -Raw | ConvertFrom-Json } catch { throw 'Close the game and run Build.ps1 -Loader to install the SHA-256 loader first.' }
        if ($loaderManifest.markerVersion -ne 1 -or !(Test-Path -LiteralPath $plugin) -or $loaderManifest.sha256 -ne (Get-FileHash -LiteralPath $plugin -Algorithm SHA256).Hash.ToLowerInvariant()) {
            throw 'Installed loader does not match its SHA-256 manifest. Close the game and run Build.ps1 -Loader.'
        }
    }
}
$revision = 'KeeperRuntime_' + [Guid]::NewGuid().ToString('N') + '.dll'
$buildRoot = Join-Path $script:KeeperSourceRoot 'builds'
New-Item -ItemType Directory -Path $buildRoot -Force | Out-Null
$runtimeBuild = Join-Path $buildRoot $revision
$snapshot = Get-KeeperBuildSnapshot -IncludeHost:$Loader -UiReview:$UiReview
$sources = $snapshot.Runtime
$sourceHash = $snapshot.Fingerprint
$runtimeSourceHash = (Get-KeeperBuildSnapshot -UiReview:$UiReview).Fingerprint
$defines = @()
if ($UiReview) { $defines += '/define:KEEPER_UI_REVIEW' }
& $compiler /nologo /target:library ('/out:' + $runtimeBuild) $defines $refs $sources
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
if ($Loader) {
    & $compiler /nologo /target:library ('/out:' + (Join-Path $buildRoot 'KeeperLoader.dll')) $refs $snapshot.Host
    if ($LASTEXITCODE -ne 0) { throw 'Loader compilation failed.' }
}
# A unique assembly identity prevents Mono from reusing an old loaded assembly.
# Copy first, publish the pointer last. Never modify an active DLL.
$latestHash = (Get-KeeperBuildSnapshot -IncludeHost:$Loader -UiReview:$UiReview).Fingerprint
if ($sourceHash -ne $latestHash) { throw 'Sources changed during compilation. Skipping stale build; watcher will rebuild.' }
$runtimeHash = (Get-FileHash -LiteralPath $runtimeBuild -Algorithm SHA256).Hash.ToLowerInvariant()
$artifact = [ordered]@{ path = $runtimeBuild; revision = $revision; sha256 = $runtimeHash; sourceSha256 = $runtimeSourceHash; uiReview = [bool]$UiReview }
if ($Loader) {
    $loaderBuild = Join-Path $buildRoot 'KeeperLoader.dll'
    $artifact.loaderPath = $loaderBuild
    $artifact.loaderSha256 = (Get-FileHash -LiteralPath $loaderBuild -Algorithm SHA256).Hash.ToLowerInvariant()
    $artifact.buildSourceSha256 = $sourceHash
}
$artifact | ConvertTo-Json | Set-Content -LiteralPath ($runtimeBuild + '.build.json') -Encoding utf8
if ($CheckOnly) {
    if ($PassThru) { [pscustomobject]$artifact } else { Write-Output ('Compiled without installing: ' + $runtimeBuild) }
    return
}
if ($Loader) {
    New-Item -ItemType Directory -Path (Split-Path $plugin) -Force | Out-Null
    Copy-Item -LiteralPath $loaderBuild -Destination $plugin
    [ordered]@{ markerVersion = 1; sha256 = (Get-FileHash -LiteralPath $plugin -Algorithm SHA256).Hash.ToLowerInvariant() } | ConvertTo-Json | Set-Content -LiteralPath ($plugin + '.manifest.json') -Encoding utf8
}
$assistantRoot = Join-Path $gameRoot 'BepInEx\KeeperAssistant'
$runtimeRoot = Join-Path $assistantRoot 'runtime'
New-Item -ItemType Directory -Path $runtimeRoot -Force | Out-Null
Copy-Item -LiteralPath $runtimeBuild -Destination (Join-Path $runtimeRoot $revision)
if ((Get-FileHash -LiteralPath (Join-Path $runtimeRoot $revision) -Algorithm SHA256).Hash.ToLowerInvariant() -ne $runtimeHash) { throw 'Installed runtime SHA-256 mismatch; current.txt was not changed.' }
$marker = Join-Path $assistantRoot 'current.txt'
$tempMarker = Join-Path $assistantRoot ('current.' + [Guid]::NewGuid().ToString('N') + '.tmp')
try {
    [System.IO.File]::WriteAllText($tempMarker, ($revision + ' ' + $runtimeHash), [System.Text.Encoding]::ASCII)
    & (Join-Path $PSScriptRoot 'Publish-RuntimeMarker.ps1') -PreparedPath $tempMarker -MarkerPath $marker
} finally {
    [System.IO.File]::Delete($tempMarker)
}
$timer.Stop()
$report = [ordered]@{ revision = $revision; sha256 = $runtimeHash; sourceSha256 = $runtimeSourceHash; uiReview = [bool]$UiReview; publishedUtc = [DateTime]::UtcNow.ToString('o'); buildMilliseconds = $timer.ElapsedMilliseconds; sources = $sources }
$report | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $buildRoot 'last-build.json') -Encoding utf8
Write-Output ('Published ' + $revision + ' in ' + $timer.ElapsedMilliseconds + 'ms. Active game reloads automatically within 0.5s.')
} finally {
    if ($hasLock) { $buildMutex.ReleaseMutex() }
    $buildMutex.Dispose()
}
