[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory, ParameterSetName='Export')][string]$Export,
    [Parameter(Mandatory, ParameterSetName='Check')][string]$Check
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Config.ps1')
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$managed = Join-Path (Get-KeeperGameRoot) 'Graveyard Keeper_Data/Managed'
$out = Join-Path $repo 'builds/language-tool'
New-Item $out -ItemType Directory -Force | Out-Null
$json = Join-Path $managed 'Newtonsoft.Json.dll'
$standard = Join-Path $managed 'netstandard.dll'
Copy-Item -LiteralPath $json,$standard -Destination $out -Force
$exe = Join-Path $out 'LanguageTool.exe'
$sources = (Get-ChildItem (Join-Path $repo 'src/Localization/*.cs')).FullName
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo "/out:$exe" "/reference:$json" "/reference:$standard" $sources (Join-Path $PSScriptRoot '../LanguageTool.cs')
if ($LASTEXITCODE) { throw 'Language tool compilation failed' }
if ($Export) { & $exe export $Export } else { & $exe check $Check }
if ($LASTEXITCODE) { throw 'Language pack validation failed' }
