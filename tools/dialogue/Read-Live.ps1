param([string]$Baseline)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../scripts/windows/Config.ps1')
$path = Join-Path (Get-KeeperGameRoot) 'BepInEx/KeeperAssistant/state.json'
function Read-GerryState($snapshot) {
    $tasks = @($snapshot.tasks | Where-Object {
        ($_.npc -eq 'player' -and $_.id -eq 'dlc_souls_s1') -or
        ($_.npc -eq 'crafting_skull_3' -and $_.id -eq 'dlc_souls_s2') -or
        ($_.npc -eq 'npc_euric' -and $_.id -eq 'dlc_souls_s2_1')
    })
    $stage = 'gerry.unknown'
    if ($tasks | Where-Object { $_.id -eq 'dlc_souls_s1' -and $_.state -eq 'Complete' }) { $stage = 'gerry.finished' }
    elseif ($tasks | Where-Object { $_.id -eq 'dlc_souls_s2' -and $_.state -eq 'Complete' }) { $stage = 'gerry.handInStarted' }
    elseif ($tasks | Where-Object { $_.id -eq 'dlc_souls_s2' -and $_.state -eq 'Visible' }) { $stage = 'gerry.materials' }
    elseif ($tasks | Where-Object { $_.id -eq 'dlc_souls_s1' -and $_.state -eq 'Visible' }) { $stage = 'gerry.beforeTalk' }
    [ordered]@{ updatedUtc = $snapshot.updatedUtc; gameStarted = $snapshot.gameStarted; stage = $stage;
        tasks = $tasks; inventory = @($snapshot.inventory | Where-Object { $_.id -in @('cup_beer:1','sand_river','souls_zone_key') } |
            Select-Object id,count) }
}
# Read-only one-shot diagnosis, not a runtime history or polling recorder.
$result = [ordered]@{ current = Read-GerryState (Get-Content -LiteralPath $path -Raw | ConvertFrom-Json) }
if ($Baseline) { $result.before = Read-GerryState (Get-Content -LiteralPath $Baseline -Raw | ConvertFrom-Json) }
$result | ConvertTo-Json -Depth 8
