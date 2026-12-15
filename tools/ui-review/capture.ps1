# Pass capture.py arguments through without requiring a global Python installation.
$ErrorActionPreference = 'Stop'
$arguments = @($args | ForEach-Object { $_ -join ',' })
$candidates = @(
    (Join-Path $PSScriptRoot '../../.cache/capture-env/Scripts/python.exe')
    (Join-Path $PSScriptRoot '../../.cache/check-env/Scripts/python.exe')
    (Join-Path $env:USERPROFILE '.cache/codex-runtimes/codex-primary-runtime/dependencies/python/python.exe')
    foreach ($name in 'python.exe', 'py.exe') {
        $app = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue
        if ($app -and $app.Source -notlike '*\WindowsApps\*') { $app.Source }
    }
)
$fallback = $null
foreach ($exe in $candidates) {
    if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { continue }
    & $exe -c "import sys, importlib.util; sys.exit(2 if sys.version_info < (3,12) else int(not importlib.util.find_spec('PIL')))"
    if ($LASTEXITCODE -eq 1 -and !$fallback) { $fallback = $exe }
    if ($LASTEXITCODE -ne 0) { continue }
    & $exe (Join-Path $PSScriptRoot 'capture/capture.py') @arguments
    exit $LASTEXITCODE
}
if ($fallback) {
    & $fallback (Join-Path $PSScriptRoot 'capture/capture.py') @arguments
    exit $LASTEXITCODE
}
throw 'Install CPython 3.12+ and run py -3 scripts/keeper.py check.'
