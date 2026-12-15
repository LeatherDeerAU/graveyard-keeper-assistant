$ErrorActionPreference = 'Stop'
$watchScript = Join-Path $PSScriptRoot 'Watch.ps1'
$running = Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'pwsh.exe' -and $_.CommandLine -and $_.CommandLine.Contains($watchScript) }
foreach ($watchProcess in $running) { Stop-Process -Id $watchProcess.ProcessId }
Write-Output 'Source watcher stopped. The game and installed assistant remain running.'
