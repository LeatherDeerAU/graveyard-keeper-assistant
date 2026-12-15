$ErrorActionPreference = 'Stop'
if (Get-Process -Name 'Graveyard Keeper' -ErrorAction SilentlyContinue) { throw 'Close Graveyard Keeper first.' }
. (Join-Path $PSScriptRoot 'Config.ps1')
$dll = Join-Path (Get-KeeperGameRoot) 'winhttp.dll'
if (Test-Path -LiteralPath $dll) { Move-Item -LiteralPath $dll -Destination ($dll + '.disabled') }
Write-Output 'BepInEx loader disabled. To restore, rename winhttp.dll.disabled to winhttp.dll with the game closed.'
