using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;

public static class DiagnosticsTests
{
    static long now;
    static readonly List<string> warnings = new List<string>();
    const string Secret = "PRIVATE_76561198000000000";

    static void Check(bool ok, string why)
    {
        if (!ok) throw new Exception(why);
    }

    static KeeperDiagnostics Host(string root)
    {
        return new KeeperDiagnostics(root, "0.5.0", "1.407", "5.4.23.3", "WindowsPlayer", warnings.Add, () => now);
    }

    static void Idle(KeeperDiagnostics host)
    {
        Check(SpinWait.SpinUntil(() => !host.SavingError && host.Status != "writing", 5000), "worker stalled");
    }

    static JObject Read(string path, bool budget)
    {
        Check(new FileInfo(path).Length <= DiagnosticFiles.Limit, "size cap");
        using (var file = File.OpenRead(path))
        using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
        {
            Check(zip.Entries.Count == (budget ? 2 : 1) && (zip.GetEntry("budget.json") != null) == budget, "opt-in");
            using (var reader = new StreamReader(zip.GetEntry("report.json").Open()))
            {
                string text = reader.ReadToEnd();
                Check(!text.Contains(Secret) && !text.Contains("DiagnosticsTests.cs") && !text.Contains("Users/"), "leak");
                return JObject.Parse(text);
            }
        }
    }

    static Exception Fault()
    {
        try { throw new IOException("/Users/" + Secret + "/slot.dat"); }
        catch (IOException ex) { return ex; }
    }

    static void Events(string root)
    {
        var host = Host(root);
        host.Activated(Secret);
        Check(host.Signal("build", null, null) == "unknown", "arbitrary build labels stay private");
        host.Activated(new string('a', 64));
        host.Signal("reload", null, null);
        host.Signal("trace", null, null);
        host.Signal("scan", new[] { 1, 150, 1, 1902, 1, 17, 1, 0, 3, 0, 0, 2, 3, 1, 1, 1, 1, 1, 1 }, null);
        host.Signal(Secret, new[] { 3 }, null);
        var a = Fault();
        var b = new InvalidOperationException(Secret);
        var elapsed = Stopwatch.StartNew();
        for (int i = 0; i < 10000; i++) host.Signal("collector", null, a);
        for (int i = 0; i < 10000; i++) host.Signal("collector", null, i % 2 == 0 ? a : b);
        Check(warnings.Count == 2 && !warnings.Any(x => x.Contains(Secret)), "A and AB floods");
        Console.WriteLine("20,000 errors, two warnings in " + elapsed.ElapsedMilliseconds + " ms");
        Idle(host);
        host.Pump(true);
        Idle(host);
        string dir = Path.Combine(root, "reports");
        var errors = Directory.GetFiles(dir, "error-*.zip");
        Check(errors.Length <= 3 && errors.Any(path => Read(path, false)["faults"].Count() == 2), "last error checkpoint");
        for (int i = 0; i < 2000; i++) host.Signal("overlay", new[] { i }, null);
        Check(host.Count == 500, "bounded ring");
        now = 299999;
        Check(host.Tracing, "early trace expiry");
        now++;
        Check(!host.Tracing, "five minute cutoff");
        host.Signal("collector", new[] { 30 }, null);
        host.Signal("reload", null, null);
        host.Report(null);
        Idle(host);
        var report = Read(Directory.GetFiles(dir, "report-*.zip").Single(), false);
        Check((string)report["runtimeSha256"] == new string('a', 64) && (string)report["build"] == "aaaaaaaaaa", "active runtime identity");
        Check((int)report["scanAgeMs"] == 300000 && (int)report["scan"]["unopened"] == 3, "snapshot counters");
        Check((int)report["reloads"] == 2 && report["events"].Count() == 500 && !report["failed"].Any(), "recovery");
        Check(report["faults"].Sum(f => (int)f["count"]) == 20000, "lossless aggregate");
        Check(report["faults"].Any(f => ((string)f["frames"]).Contains("DiagnosticsTests.Fault")), "safe method names");
        host.Signal("trace", null, null);
        host.Signal("world", null, null);
        Check(host.Count == 1 && !host.Tracing, "forget world");
        host.Report(new[] { new[] { 1 }, new[] { 1, 0, 2, 1, 1, 1 } });
        Idle(host);
        Check(Directory.GetFiles(dir, "report-*.zip").Any(path =>
        {
            using (var file = File.OpenRead(path))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
                if (zip.GetEntry("budget.json") == null) return false;
            var reset = Read(path, true);
            return reset["scan"].Type == JTokenType.Null && !reset["faults"].Any();
        }), "reset clears the scan and faults");
        var restarted = Host(root);
        Check(errors.All(File.Exists) && restarted.Count == 0, "restart preserves crash archives separately");
    }

    static void Rotation(string root)
    {
        var startup = Directory.CreateDirectory(Path.Combine(root, "startup"));
        var dir = Directory.CreateDirectory(Path.Combine(root, "reports"));
        var stale = Path.Combine(dir.FullName, "report-20200101-123456789-abcdef01.zip");
        File.WriteAllText(stale, "old");
        File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddDays(-15));
        File.WriteAllText(stale + ".tmp", "partial");
        File.WriteAllText(Path.Combine(dir.FullName, "LogOutput.log"), "foreign");
        for (int i = 0; i < 25; i++)
            using (var f = File.Create(Path.Combine(startup.FullName, "20261214-123456-" + i.ToString("000") + ".jsonl")))
                f.SetLength(DiagnosticFiles.Limit);
        for (int i = 0; i < 8; i++) DiagnosticFiles.Write(root, "{}", null, true);
        Check(!File.Exists(stale) && !File.Exists(stale + ".tmp") && dir.GetFiles("*.log").Length == 1, "age, tmp and ownership");
        Check(dir.GetFiles("error-*.zip").Length == 5, "five error reports");
        Check(startup.GetFiles().Concat(dir.GetFiles()).Sum(f => f.Length) <= DiagnosticFiles.Quota, "total quota");
        try { DiagnosticFiles.Write(root, new string('x', DiagnosticFiles.Limit + 1), null, false); throw new Exception("oversize"); }
        catch (InvalidDataException) { }
    }

    static void Unwritable(string root)
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "reports");
        File.WriteAllText(path, "blocked");
        var host = Host(root);
        host.Report(null);
        Idle(host);
        Check(host.Status == "failed" && File.ReadAllText(path) == "blocked", "failed write stays local");
        File.Delete(path);
        host.Report(null);
        Idle(host);
        Check(host.Status == "saved", "recover without a restart");
    }

    static void FailedCheckpoint(string root)
    {
        var dir = Path.Combine(root, "reports");
        for (int i = 0; i < 5; i++) DiagnosticFiles.Write(root, "{}", null, true);
        var original = Directory.GetFiles(dir);
        int attempts = 0;
        long time = 0;
        var host = new KeeperDiagnostics(root, "0.5.0", "1.407", "5.4.23.3", "OSXPlayer", warnings.Add, () => time,
            (archive, output) =>
            {
                if (++attempts != 2) throw new IOException("No space left on device");
                archive.WriteTo(output);
            });
        host.Error("collector", Fault());
        Idle(host);
        Check(original.All(File.Exists) && Directory.GetFiles(dir).Length == 5, "failure preserves all five good archives");
        time = 59999;
        host.Pump(false);
        Idle(host);
        Check(attempts == 1, "avoid retrying every frame");
        time++;
        host.Pump(false);
        Idle(host);
        var files = Directory.GetFiles(dir);
        Check(attempts == 2 && files.Length == 5 && Read(files.Except(original).Single(), false)["faults"].Count() == 1,
            "automatic retry after disk recovery publishes before rotating");
        time += 60000;
        host.Pump(false);
        Idle(host);
        Check(attempts == 2, "successful retry clears the request");
        host.Error("collector", Fault());
        Idle(host);
        Check(attempts == 3, "second failure in the original world");
        host.Signal("world", null, null);
        host.Pump(true);
        Idle(host);
        Check(attempts == 3, "a different world must not retry the old checkpoint");
    }

    static void SlowFullDisk(string root)
    {
        using (var started = new ManualResetEvent(false))
        using (var release = new ManualResetEvent(false))
        {
            bool full = true;
            var host = new KeeperDiagnostics(root, "0.5.0", "1.407", "5.4.23.3", "OSXPlayer", warnings.Add, null,
                (archive, output) =>
                {
                    if (!full) { archive.WriteTo(output); return; }
                    output.WriteByte(80);
                    started.Set();
                    release.WaitOne(5000);
                    throw new IOException("No space left on device");
                });
            Check(host.Report(null) == "writing" && started.WaitOne(5000), "worker blocked in mid-write");
            for (int i = 0; i < 1000; i++) host.Signal("tab", new[] { i % 4 }, null);
            Check(host.Count == 500 && host.Report(null) == "writing", "game continues, second worker refused");
            release.Set();
            Idle(host);
            Check(host.Status == "failed" && Directory.GetFiles(Path.Combine(root, "reports")).Length == 0,
                "partial ZIP removed after simulated disk full");
            full = false;
            host.Report(null);
            Idle(host);
            Check(host.Status == "saved", "write works after space is available");
        }
    }

    public static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "keeper-" + Guid.NewGuid().ToString("N"));
        try
        {
            Events(Path.Combine(root, "session"));
            Rotation(Path.Combine(root, "rotation"));
            Unwritable(Path.Combine(root, "retry"));
            FailedCheckpoint(Path.Combine(root, "checkpoint"));
            SlowFullDisk(Path.Combine(root, "disk"));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        Console.WriteLine("Diagnostics checks passed");
    }
}
