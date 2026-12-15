using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// Only files created by the mod participate. Never enumerate player data or BepInEx logs.
internal static class DiagnosticFiles
{
    internal const int Limit = 512 * 1024;
    internal const int Quota = 10 * 1024 * 1024;
    static readonly object gate = new object();
    static readonly Regex report = new Regex(@"^(report|error)-[0-9]{8}-[0-9]{9}-[0-9a-f]{8}\.zip(\.tmp)?$");
    static readonly Regex startup = new Regex(@"^[0-9]{8}-[0-9]{6}-[0-9]{3}\.jsonl$");

    static FileInfo[] Owned(string path, Regex pattern)
    {
        var directory = new DirectoryInfo(path);
        if (!directory.Exists) return new FileInfo[0];
        if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();
        return directory.GetFiles().Where(f => pattern.IsMatch(f.Name) &&
            (f.Attributes & FileAttributes.ReparsePoint) == 0).ToArray();
    }

    // Serialized with publication. Reserve one file for the optional active startup profile.
    internal static void Prune(string root, long reserve = 0, string published = null)
    {
        lock (gate)
        {
            var files = Owned(Path.Combine(root, "reports"), report)
                .Concat(Owned(Path.Combine(root, "startup"), startup))
                // Protect completed checkpoints even while reserving space for a pending ZIP.
                .OrderByDescending(f => f.Name.StartsWith("error-", StringComparison.Ordinal))
                .ThenByDescending(f => f.Name == published).ThenByDescending(f => f.LastWriteTimeUtc);
            int errors = 0;
            // Allow extra room for loader-status.json and its atomic replacement.
            long total = reserve + Limit + 65536;
            foreach (var f in files)
            {
                if (f.Name.EndsWith(".tmp") || f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-14) ||
                    f.Length > Limit || total + f.Length > Quota ||
                    (f.Name.StartsWith("error-", StringComparison.Ordinal) && ++errors > 5))
                {
                    f.Delete();
                    continue;
                }
                total += f.Length;
            }
        }
    }

    static void Add(ZipArchive zip, string name, byte[] bytes)
    {
        using (var stream = zip.CreateEntry(name, CompressionLevel.Fastest).Open())
            stream.Write(bytes, 0, bytes.Length);
    }

    internal static void Write(string root, string summary, string budget, bool error, Action<MemoryStream, Stream> copy = null)
    {
        var json = Encoding.UTF8.GetBytes(summary);
        var inputs = budget == null ? null : Encoding.UTF8.GetBytes(budget);
        if (json.Length > Limit - 65536 || inputs != null && inputs.Length > 65536) throw new InvalidDataException();
        using (var memory = new MemoryStream())
        {
            using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
            {
                Add(zip, "report.json", json);
                if (inputs != null) Add(zip, "budget.json", inputs);
            }
            if (memory.Length > Limit) throw new InvalidDataException();
            lock (gate)
            {
                var dir = Directory.CreateDirectory(Path.Combine(root, "reports"));
                Prune(root, memory.Length);
                string name = (error ? "error-" : "report-") +
                    DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff", System.Globalization.CultureInfo.InvariantCulture) +
                    "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zip";
                var path = Path.Combine(dir.FullName, name);
                var temp = path + ".tmp";
                try
                {
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                    {
                        if (copy == null) memory.WriteTo(stream);
                        else copy(memory, stream);
                    }
                    File.Move(temp, path);
                    // Publication succeeded. Leave a locked old file for periodic cleanup
                    // instead of retrying the same checkpoint and evicting another archive.
                    if (error)
                    {
                        try { Prune(root, 0, name); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }
    }
}
