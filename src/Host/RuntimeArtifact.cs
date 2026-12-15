using System;
using System.IO;
using System.Security.Cryptography;

// Shared by the host and contract tests; no Unity or game dependencies.
public sealed class RuntimeArtifact
{
    public readonly string Filename, ExpectedSha256;
    public RuntimeArtifact(string marker)
    {
        var parts = (marker ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 1 || parts.Length > 2)
            throw new InvalidDataException("Invalid runtime marker");
        Filename = parts[0];
        // Check both separators on every platform, including Windows names on macOS.
        if (Path.GetFileName(Filename) != Filename || Filename.IndexOfAny(new[] { '/', '\\', ':' }) >= 0
            || !Filename.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid runtime filename");
        if (parts.Length == 2)
        {
            if (parts[1].Length != 64)
                throw new InvalidDataException("Invalid runtime SHA-256");
            foreach (char c in parts[1])
                if (!Uri.IsHexDigit(c)) throw new InvalidDataException("Invalid runtime SHA-256");
            ExpectedSha256 = parts[1].ToLowerInvariant();
        }
    }
    public static string Sha256(byte[] bytes)
    {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    public string Verify(byte[] bytes)
    {
        string actual = Sha256(bytes);
        if (ExpectedSha256 != null && actual != ExpectedSha256)
            throw new InvalidDataException("Runtime SHA-256 mismatch: " + Filename);
        return actual;
    }
}
