param(
    [Parameter(Mandatory)][string]$PreparedPath,
    [Parameter(Mandatory)][string]$MarkerPath
)
$ErrorActionPreference = 'Stop'
if (![System.IO.File]::Exists($MarkerPath)) {
    [System.IO.File]::Move($PreparedPath, $MarkerPath)
    return
}
# Older loaders can hold a short read handle without delete sharing.
for ($attempt = 0; ; $attempt++) {
    try {
        [System.IO.File]::Replace($PreparedPath, $MarkerPath, [System.Management.Automation.Language.NullString]::Value)
        return
    } catch [System.IO.IOException] {
        $win32Error = $_.Exception.GetBaseException().HResult -band 0xffff
        if ($attempt -ge 4 -or $win32Error -notin 32,33) { throw }
        Start-Sleep -Milliseconds 25
    }
}
