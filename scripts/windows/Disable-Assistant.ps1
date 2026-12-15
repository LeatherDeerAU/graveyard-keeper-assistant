$ErrorActionPreference = 'Stop'
if (Get-Process -Name 'Graveyard Keeper' -ErrorAction SilentlyContinue) { throw 'Close Graveyard Keeper first.' }
. (Join-Path $PSScriptRoot 'Config.ps1')
$dll = Join-Path (Get-KeeperGameRoot) 'BepInEx\plugins\KeeperAssistant\KeeperLoader.dll'
if (Test-Path -LiteralPath $dll) { Move-Item -LiteralPath $dll -Destination ($dll + '.disabled') }
Write-Output 'Assistant disabled. Saves were not changed.'
