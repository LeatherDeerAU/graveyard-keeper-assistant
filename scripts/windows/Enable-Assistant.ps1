$ErrorActionPreference = 'Stop'
if (Get-Process -Name 'Graveyard Keeper' -ErrorAction SilentlyContinue) { throw 'Close Graveyard Keeper first.' }
. (Join-Path $PSScriptRoot 'Config.ps1')
$dll = Join-Path (Get-KeeperGameRoot) 'BepInEx\plugins\KeeperAssistant\KeeperLoader.dll'
if (Test-Path -LiteralPath ($dll + '.disabled')) { Move-Item -LiteralPath ($dll + '.disabled') -Destination $dll }
Write-Output 'Assistant enabled.'
