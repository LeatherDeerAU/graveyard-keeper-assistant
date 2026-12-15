"""Bind a signed Setup to the exact reproducible Windows executable."""
import json
import os
from pathlib import Path
import re
import struct
import subprocess
import tempfile

import release

SHA256 = re.compile(r"[0-9a-f]{64}")


def pe_signature_fields(image):
    if len(image) < 64 or image[:2] != b"MZ":
        raise ValueError("Expected a Windows PE image")
    pe = struct.unpack_from("<I", image, 60)[0]
    optional = pe + 24
    if pe < 64 or optional + 2 > len(image) or image[pe:pe + 4] != b"PE\0\0":
        raise ValueError("Invalid Setup PE header")
    size = struct.unpack_from("<H", image, pe + 20)[0]
    magic = struct.unpack_from("<H", image, optional)[0]
    directories = {0x10b: 96, 0x20b: 112}.get(magic)
    if directories is None or size < directories + 40 or optional + size > len(image):
        raise ValueError("Missing PE certificate directory")
    if struct.unpack_from("<I", image, optional + directories - 4)[0] < 5:
        raise ValueError("Missing PE certificate directory")
    return optional + 64, optional + directories + 32


def signing_certificate(original, signed):
    fields = pe_signature_fields(original)
    if fields != pe_signature_fields(signed):
        raise ValueError("Signed Setup has different PE headers")
    checksum, security = fields
    if original[security:security + 8] != bytes(8):
        raise ValueError("Expected the reproducible unsigned Setup as the input")
    start, size = struct.unpack_from("<II", signed, security)
    # Authenticode appends a WIN_CERTIFICATE at an eight-byte boundary. SignTool
    # may also update the PE checksum and the certificate directory entry.
    if start != ((len(original) + 7) & ~7) or size < 8 or start + size != len(signed):
        raise ValueError("Expected a single appended Setup certificate table")
    if any(signed[len(original):start]):
        raise ValueError("Unexpected data before the Setup certificate")
    length, revision, kind = struct.unpack_from("<IHH", signed, start)
    if (length <= 8 or ((length + 7) & ~7) != size or revision != 0x0200 or kind != 2
            or any(signed[start + length:])):
        raise ValueError("Invalid embedded Authenticode certificate")
    body = bytearray(signed[:len(original)])
    for offset, count in ((checksum, 4), (security, 8)):
        body[offset:offset + count] = original[offset:offset + count]
    if body != original:
        raise ValueError("Signed Setup differs from the verified unsigned build")
    return signed[start + 8:start + length]


def cms_content(record):
    # WIN_CERTIFICATE may include up to seven zero padding bytes after its DER sequence.
    if len(record) < 2 or record[0] != 0x30:
        raise ValueError("Invalid Authenticode CMS sequence")
    length = record[1]
    start = 2
    if length & 128:
        octets = length & 127
        if not 1 <= octets <= 4 or start + octets > len(record):
            raise ValueError("Invalid Authenticode CMS length")
        start += octets
        length = int.from_bytes(record[2:start], "big")
    end = start + length
    if not length or end > len(record) or len(record) - end > 7 or any(record[end:]):
        raise ValueError("Invalid Authenticode CMS padding")
    return record[:end]


def verify(unsigned, signed, expected_signer, signtool="signtool.exe"):
    if os.name != "nt":
        raise ValueError("Signed Setup verification requires a Windows coordinator with SignTool")
    expected = expected_signer.strip().lower()
    if not SHA256.fullmatch(expected):
        raise ValueError("Provide the SHA-256 fingerprint of the authorized signer certificate")
    before, after = unsigned.read_bytes(), signed.read_bytes()
    certificate = cms_content(signing_certificate(before, after))
    # Run both verifiers on a private copy of the exact bytes returned to the handoff.
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        executable = folder / "Setup.exe"
        executable.write_bytes(after)
        cms = folder / "signature.p7b"
        cms.write_bytes(certificate)
        subprocess.run([signtool, "verify", "/pa", "/all", "/tw", str(executable)], check=True)
        helper = release.ROOT / "scripts/windows/Get-SetupSignature.ps1"
        result = subprocess.check_output(["powershell.exe", "-NoProfile", "-NonInteractive", "-File", str(helper),
                                          str(executable), str(cms)], text=True)
    identity = json.loads(result)
    if identity.get("signerCertificateSha256", "").lower() != expected:
        raise ValueError("Setup was signed by a different publisher certificate")
    if not SHA256.fullmatch(identity.get("timestampCertificateSha256", "")):
        raise ValueError("Setup lacks a verified timestamp certificate")
    return after, {"unsignedSha256": release.sha(before), "signedSha256": release.sha(after),
                   "signerCertificateSha256": expected,
                   "timestampCertificateSha256": identity["timestampCertificateSha256"]}
