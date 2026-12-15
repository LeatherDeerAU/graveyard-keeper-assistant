param(
    [string]$GameRoot = $env:KEEPER_GAME_ROOT,
    [string]$PythonPath = 'python',
    [string]$Packages,
    [string]$Output = '.cache/sales-audit'
)
$ErrorActionPreference = 'Stop'
if (!$GameRoot) { throw 'Pass -GameRoot or set KEEPER_GAME_ROOT.' }
$taskGame = [IO.Path]::GetFullPath($GameRoot)
$taskOutput = [IO.Path]::GetFullPath($Output)
if ($taskOutput.StartsWith($taskGame.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -or $taskOutput -eq $taskGame) {
    throw 'Reports must be written outside the game directory.'
}
New-Item -ItemType Directory -Path $taskOutput -Force | Out-Null
$taskSchema = Join-Path $taskOutput 'schema.json'
$taskStatus = Join-Path $taskOutput 'run-status.json'
@{status='extracting_metadata'; started_utc=[DateTime]::UtcNow.ToString('o')} | ConvertTo-Json | Set-Content -LiteralPath $taskStatus -Encoding utf8
try {
    & (Join-Path $PSScriptRoot 'Extract-Schema.ps1') -GameRoot $taskGame -Output $taskSchema
    $taskArguments = @('-B', (Join-Path $PSScriptRoot 'audit.py'), '--game-root', $taskGame, '--schema', $taskSchema, '--output', $taskOutput)
    if ($Packages) { $taskArguments += @('--packages', [IO.Path]::GetFullPath($Packages)) }
    & $PythonPath @taskArguments
    if ($LASTEXITCODE -ne 0) { throw 'Sales definition audit failed; no complete audit should be claimed.' }
} catch {
    $taskState = Get-Content -LiteralPath $taskStatus -Raw | ConvertFrom-Json
    if ($taskState.status -ne 'failed') {
        @{status='failed'; error=$_.Exception.Message} | ConvertTo-Json | Set-Content -LiteralPath $taskStatus -Encoding utf8
    }
    throw
}
