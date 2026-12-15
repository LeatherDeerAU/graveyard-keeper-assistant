function Test-KeeperAbsolutePath([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return $false }
    return ($Path -match '^[A-Za-z]:[\\/]' -or $Path -match '^(\\\\|//)[^\\/]+[\\/][^\\/]+')
}

function Find-KeeperSteamGameRoot([string]$SteamPath) {
    if (!(Test-KeeperAbsolutePath $SteamPath)) { return }
    $libraries = @($SteamPath)
    $foldersPath = Join-Path $SteamPath 'steamapps/libraryfolders.vdf'
    $folders = [string](Get-Content -LiteralPath $foldersPath -Raw -ErrorAction SilentlyContinue)
    foreach ($entry in [regex]::Matches($folders, '(?im)^[ \t]*"path"[ \t]+"([^"\r\n]+)"')) {
        $libraries += $entry.Groups[1].Value.Replace('\\', '\')
    }

    foreach ($library in $libraries) {
        if (!(Test-KeeperAbsolutePath $library)) { continue }
        $steamApps = Join-Path $library 'steamapps'
        $manifest = [string](Get-Content -LiteralPath (Join-Path $steamApps 'appmanifest_599140.acf') -Raw -ErrorAction SilentlyContinue)
        $installDir = [regex]::Match($manifest, '(?im)^[ \t]*"installdir"[ \t]+"([^"\r\n]+)"').Groups[1].Value
        if (!$installDir -or $installDir.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or $installDir -in @('.', '..')) { continue }
        $candidate = Join-Path $steamApps ('common/' + $installDir)
        if (Test-Path -LiteralPath (Join-Path $candidate 'Graveyard Keeper.exe') -PathType Leaf) {
            [IO.Path]::GetFullPath($candidate)
        }
    }
}

function Get-KeeperGameRoot {
    if ($env:KEEPER_GAME_ROOT) {
        $candidate = [System.IO.Path]::GetFullPath($env:KEEPER_GAME_ROOT)
        if (!(Test-Path -LiteralPath (Join-Path $candidate 'Graveyard Keeper.exe') -PathType Leaf)) {
            throw 'KEEPER_GAME_ROOT must point to the installed Graveyard Keeper directory.'
        }
        return $candidate
    }
    $steamPath = (Get-ItemProperty -LiteralPath 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    $candidates = @(Find-KeeperSteamGameRoot $steamPath | Sort-Object -Unique)
    if ($candidates.Count -eq 1) { return $candidates[0] }
    if ($candidates.Count -gt 1) {
        throw 'Multiple Graveyard Keeper installations found in Steam libraries. Set KEEPER_GAME_ROOT to the game directory you want to use.'
    }
    throw 'Graveyard Keeper was not found in Steam libraries. Set KEEPER_GAME_ROOT to the installed game directory before running this script.'
}

function Get-KeeperCompiler {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
        throw "The .NET Framework C# compiler was not found at '$compiler'."
    }
    return $compiler
}

function Get-KeeperManagedRoot([string]$GameRoot) {
    Join-Path $GameRoot 'Graveyard Keeper_Data/Managed'
}

function Assert-KeeperBuildFiles([string[]]$Paths, [string]$Hint) {
    $missing = @($Paths | Where-Object { !(Test-Path -LiteralPath $_ -PathType Leaf) })
    if ($missing.Count) {
        throw ("$Hint Missing files:" + [Environment]::NewLine + ($missing -join [Environment]::NewLine))
    }
}
