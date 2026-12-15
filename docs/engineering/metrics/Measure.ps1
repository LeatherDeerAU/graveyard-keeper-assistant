#requires -Version 7.2
param(
    [string]$Baseline = 'HEAD',
    [string]$Output = $PSScriptRoot,
    [switch]$Details
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$sha = git -C $root rev-parse --verify ($Baseline + '^{commit}')
if ($LASTEXITCODE -ne 0) { throw "Unknown baseline $Baseline" }
$tempDir = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))

try {
    $archive = Join-Path $tempDir 'sources.zip'
    git -C $root archive --format=zip "--output=$archive" $sha -- src Sources.props
    if ($LASTEXITCODE -ne 0) { throw 'git archive failed' }
    $before = Join-Path $tempDir 'before'
    [IO.Compression.ZipFile]::ExtractToDirectory($archive, $before)
    $roslyn = @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') |
        ForEach-Object { Join-Path $PSHOME $_ }
    foreach ($dll in $roslyn) { Add-Type -Path $dll }
    $ref = (Get-ChildItem (Join-Path $PSHOME 'ref/*.dll')).FullName
    if (-not ('KeeperSourceMetrics' -as [type])) {
        Add-Type -TypeDefinition (Get-Content (Join-Path $PSScriptRoot 'Analyzer.csx') -Raw) -ReferencedAssemblies ($ref + $roslyn) -CompilerOptions /nowarn:1701
    }
    $null = New-Item -ItemType Directory -Force $Output
    $history = @()
    $frequency = @{}
    $log = git -C $root log --first-parent --diff-merges=first-parent --no-renames -30 --name-only '--format=!%h %cs' $sha
    if ($LASTEXITCODE -ne 0) { throw 'git log failed' }
    foreach ($entry in $log) {
        if ($entry.StartsWith('!')) {
            $commitId, $date = $entry.Substring(1).Split(' ')
            $history += [pscustomobject]@{Commit=$commitId;Date=$date;Files=@();Modules=@()}
        } elseif ($entry -match '^src/(.+)/[^/]+\.cs$') {
            $history[-1].Files += $entry
            if ($Matches[1] -notin $history[-1].Modules) { $history[-1].Modules += $Matches[1] }
            $frequency[$entry]++
        }
    }
    foreach ($stage in 'baseline','working') {
        $source = if ($stage -eq 'baseline') { $before } else { $root }
        [xml]$manifest = Get-Content -LiteralPath (Join-Path $source 'Sources.props') -Raw
        $paths = [string[]]@($manifest.SelectNodes('/Project/ItemGroup/CoreSource|/Project/ItemGroup/RuntimeSource|/Project/ItemGroup/HostSource').Include | Sort-Object -Unique)
        $report = [ordered]@{
            Baseline = $sha
            Snapshot = $stage
            SourceDigest = $null
            Metrics = [KeeperSourceMetrics]::Analyze($source, $paths, $ref, $Details.IsPresent)
        }
        $digest = [Security.Cryptography.IncrementalHash]::CreateHash('SHA256')
        try {
            foreach ($path in $paths) {
                $content = [IO.File]::ReadAllText((Join-Path $source $path)).Replace("`r`n", "`n")
                $digest.AppendData([Text.Encoding]::UTF8.GetBytes($path + [char]0 + $content + [char]0))
            }
            $report.SourceDigest = [Convert]::ToHexString($digest.GetHashAndReset()).ToLowerInvariant()
        } finally { $digest.Dispose() }
        $report.HistoryWindow = [ordered]@{
            Commits = $history.Count
            First = $history[-1].Commit
            Last = $history[0].Commit
            Locality = @($history | ForEach-Object {
                [ordered]@{ Commit=$_.Commit; Date=$_.Date; Files=$_.Files.Count; Modules=$_.Modules.Count }
            })
            Hotspots = @($report.Metrics.FileComplexity.Keys | ForEach-Object {
                $touches = [int]$frequency[$_]
                $cc = $report.Metrics.FileComplexity[$_]
                [pscustomobject]@{File=$_; Touches=$touches; PeakCC=$cc; Score=$touches*$cc}
            } | Sort-Object @{Expression='Score';Descending=$true},File | Select-Object -First 10)
        }
        $report | ConvertTo-Json -Depth 10 | Set-Content -Encoding utf8 (Join-Path $Output "$stage.json")
    }
    $old = (Get-Content (Join-Path $Output 'baseline.json') -Raw | ConvertFrom-Json).Metrics
    $new = (Get-Content (Join-Path $Output 'working.json') -Raw | ConvertFrom-Json).Metrics
    $measures = 'Files','PhysicalLines','Types','Methods','CCAbove10','CognitiveAbove15','MethodsAbove50Lines',
        'MaxCC','MaxCognitive','MaxNesting','Modules','ModuleEdges','CohesionTypes','SharedFieldPairs','EligiblePairs'
    $measures | ForEach-Object {
        [pscustomobject]@{Metric=$_; Baseline=$old.$_; Working=$new.$_; Delta=$new.$_ - $old.$_}
    } | Export-Csv (Join-Path $Output 'comparison.csv') -NoTypeInformation -Encoding utf8
} finally {
    # Delete only the unique directory allocated for this invocation.
    $resolvedTemp = [IO.Path]::GetFullPath($tempDir.FullName)
    if ([IO.Path]::GetDirectoryName($resolvedTemp) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())) {
        Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
    }
}
