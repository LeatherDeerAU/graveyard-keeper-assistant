param(
    [Parameter(Mandatory=$true)][string]$Path,
    [Parameter(Mandatory=$true)][string]$CmsPath
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security
$signature = Get-AuthenticodeSignature -LiteralPath $Path
if ($signature.Status -ne 'Valid' -or $signature.SignatureType -ne 'Authenticode' -or
    -not $signature.SignerCertificate -or -not $signature.TimeStamperCertificate) {
    throw 'Expected a valid embedded Authenticode signature with a trusted timestamp'
}

$cms = New-Object System.Security.Cryptography.Pkcs.SignedCms
$cms.Decode([IO.File]::ReadAllBytes($CmsPath))
if ($cms.SignerInfos.Count -ne 1 -or $cms.SignerInfos[0].DigestAlgorithm.Value -ne '2.16.840.1.101.3.4.2.1') {
    throw 'Expected one SHA-256 Authenticode signer'
}
if (-not $cms.SignerInfos[0].Certificate.Equals($signature.SignerCertificate)) {
    throw 'Windows selected a different signer than the embedded Authenticode signer'
}
$rfc3161 = $cms.SignerInfos[0].UnsignedAttributes | Where-Object { $_.Oid.Value -eq '1.3.6.1.4.1.311.3.3.1' }
if (-not $rfc3161) {
    throw 'Expected an RFC 3161 timestamp'
}

function Get-CertificateHash([System.Security.Cryptography.X509Certificates.X509Certificate2]$Certificate) {
    $sha256 = [System.Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha256.ComputeHash($Certificate.RawData)).Replace('-', '').ToLowerInvariant() }
    finally { $sha256.Dispose() }
}

@{
    signerCertificateSha256 = Get-CertificateHash $signature.SignerCertificate
    timestampCertificateSha256 = Get-CertificateHash $signature.TimeStamperCertificate
} | ConvertTo-Json -Compress
