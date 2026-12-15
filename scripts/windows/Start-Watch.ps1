$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'SourceGraph.ps1')
$watchScript = Join-Path $PSScriptRoot 'Watch.ps1'
$running = Get-CimInstance Win32_Process | Where-Object { $_.Name -eq 'pwsh.exe' -and $_.CommandLine -and $_.CommandLine.Contains($watchScript) }
if ($running) { Write-Output 'Watcher already running.'; return }
$workRoot = Join-Path $script:KeeperSourceRoot '.cache'
New-Item -ItemType Directory -Path $workRoot -Force | Out-Null
$watchProcess = Start-Process -FilePath (Get-Command pwsh).Source -ArgumentList @('-NoProfile','-File',('"' + $watchScript + '"')) -WindowStyle Hidden -RedirectStandardOutput (Join-Path $workRoot 'keeper-watch.log') -RedirectStandardError (Join-Path $workRoot 'keeper-watch-errors.log') -PassThru
Write-Output ('Watcher started, PID ' + $watchProcess.Id + '. Stop with Stop-Watch.ps1.')
