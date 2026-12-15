using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;

// The host owns the history across runtime swaps. Inputs are codes and counters,
// never raw log lines, save identifiers, Unity objects or arbitrary exception text.
internal sealed class KeeperDiagnostics
{
    sealed class Entry
    {
        public long ms;
        public string component, kind, frames;
        public int value;
    }
    sealed class Fault
    {
        public string component, kind, frames;
        public int count;
        public long lastMs;
    }

    // 500 slots with fixed codes and 64 shared frame strings (4 x 60 ASCII
    // characters each). Even charging 2 KiB per slot and fault stays below 2 MiB.
    readonly Queue<Entry> events = new Queue<Entry>(500);
    readonly Dictionary<string, Fault> faults = new Dictionary<string, Fault>();
    readonly Dictionary<string, int> times = new Dictionary<string, int>();
    readonly HashSet<string> failed = new HashSet<string>();
    readonly string root;
    readonly object environment;
    readonly string version, sourceCommit, gameVersion, bepVersion, system;
    string runtimeHash;
    string build = "unknown";

    internal void Activated(string sha)
    {
        runtimeHash = sha != null && Regex.IsMatch(sha, @"\A[0-9a-f]{64}\z") ? sha : null;
        build = runtimeHash == null ? "unknown" : runtimeHash.Substring(0, 10);
    }
    readonly Func<long> clock;
    readonly Action<string> warning;
    readonly Action<MemoryStream, Stream> copy;
    long traceUntil, nextError, lastScan = -1;
    int reloads, exportFailure;
    long cleanupAt = 3600000;
    int language, scale, tab;
    bool visible, dirty;
    // A worker can finish after a world switch. Only retry failures from this context.
    object context = new object();
    volatile object retryContext;
    internal bool SavingError { get { return Interlocked.CompareExchange(ref automatic, 0, 0) != 0; } }
    internal void ExportFailure() { Interlocked.Exchange(ref exportFailure, 1); }
    internal void Pump(bool shutdown)
    {
        if (!shutdown && clock() >= cleanupAt)
        {
            cleanupAt = clock() + 3600000;
            Cleanup();
        }
        if (Interlocked.Exchange(ref exportFailure, 0) != 0) Error("export", new Exception());
        if (SavingError || (!dirty && retryContext != context) || (!shutdown && clock() < nextError)) return;
        try
        {
            nextError = clock() + 60000;
            Save(null, true);
            dirty = false;
        }
        catch { /* Diagnostics cannot interrupt Update or shutdown. */ }
    }
    object scan;
    volatile string status = "idle";
    int writing, automatic;
    static readonly string[] components = { "loader", "collector", "Storage title", "Storage highlight",
        "Storage pickup", "World labels", "Inspect item", "Craft output", "overlay", "budget", "export", "icons", "outline", "status" };

    internal KeeperDiagnostics(string root, string mod, string game, string bep, string platform,
        Action<string> warning, Func<long> time = null, Action<MemoryStream, Stream> copy = null, string commit = null)
    {
        this.root = root;
        this.copy = copy;
        this.warning = warning;
        var timer = Stopwatch.StartNew();
        clock = time ?? (() => timer.ElapsedMilliseconds);
        version = mod != null && Regex.IsMatch(mod, @"\A[0-9]+\.[0-9]+\.[0-9]+(?:-rc\.[0-9]+|-dev)?\z") && mod.Length <= 32
            ? mod : "unknown";
        sourceCommit = commit != null && Regex.IsMatch(commit, @"\A[0-9a-f]{40}\z") ? commit : null;
        gameVersion = Version(game);
        bepVersion = Version(bep);
        system = (platform == "OSXPlayer" ? "macOS" : platform == "WindowsPlayer" ? "Windows" : "Other")
            + " · " + (IntPtr.Size * 8) + "-bit";
        environment = new { mod = version, commit = sourceCommit, game = gameVersion, bepInEx = bepVersion,
            platform = platform == "OSXPlayer" || platform == "WindowsPlayer" ? platform : "other",
            processBits = IntPtr.Size * 8 };
        Cleanup();
    }

    void Cleanup()
    {
        try { ThreadPool.QueueUserWorkItem(delegate { try { DiagnosticFiles.Prune(root); } catch { } }); }
        catch { /* The next publication also enforces retention. */ }
    }

    static string Version(string text)
    {
        return text != null && Regex.IsMatch(text, @"^[0-9.]{1,24}$") ? text : "unknown";
    }
    internal bool Tracing { get { return clock() < traceUntil; } }
    internal string Status { get { return status; } }
    internal int Count { get { return events.Count; } }

    void Record(string component, string kind, int value, string frames = null)
    {
        if (events.Count == 500) events.Dequeue();
        events.Enqueue(new Entry { ms = clock(), component = component, kind = kind, value = value, frames = frames });
    }

    static string Frames(Exception ex)
    {
        var frames = new List<string>();
        foreach (var frame in new StackTrace(ex, false).GetFrames() ?? new StackFrame[0])
        {
            var method = frame.GetMethod();
            var owner = method == null ? null : method.DeclaringType;
            if (owner == null || !(owner.Assembly == typeof(KeeperDiagnostics).Assembly ||
                owner.Assembly.GetName().Name.StartsWith("KeeperRuntime_", StringComparison.Ordinal))) continue;
            var text = owner.Name + "." + method.Name;
            if (Regex.IsMatch(text, @"^[A-Za-z0-9_.]{1,60}$")) frames.Add(text);
            if (frames.Count >= 4) break;
        }
        return string.Join(" > ", frames);
    }

    internal bool Error(string component, Exception ex)
    {
        try { return CaptureError(component, ex); }
        catch { return false; }
    }

    bool CaptureError(string component, Exception ex)
    {
        if (!components.Contains(component)) return false;
        // Third-party exception names can contain arbitrary strings.
        string kind = ex.GetType().Assembly == typeof(Exception).Assembly &&
            Regex.IsMatch(ex.GetType().Name, @"^[A-Za-z]{1,40}Exception$") ? ex.GetType().Name : "Exception";
        failed.Add(component);
        string key = component + "/" + kind;
        Fault fault;
        if (!faults.TryGetValue(key, out fault))
        {
            if (faults.Count >= 64) return false;
            fault = new Fault { component = component, kind = kind, frames = Frames(ex) };
            faults.Add(key, fault);
            Record(component, kind, 1, fault.frames);
        }
        fault.lastMs = clock();
        if (fault.count < int.MaxValue) fault.count++;
        if (fault.count == 1 && warning != null) warning(component + ": " + kind + " " + fault.frames);
        dirty = true;
        if (fault.count == 1) nextError = 0;
        if (clock() >= nextError && !SavingError) Pump(false);
        return fault.count == 1;
    }

    internal string Signal(string code, int[] values, Exception error)
    {
        try
        {
            if (error != null) { Error(code, error); return status; }
            switch (code)
            {
                case "version": return version;
                case "build": return build;
                case "sourceCommit": return sourceCommit;
                case "gameVersion": return gameVersion;
                case "bepVersion": return bepVersion;
                case "platform": return system;
                case "trace":
                    traceUntil = Tracing ? 0 : clock() + 300000;
                    Record("trace", Tracing ? "started" : "stopped", 0);
                    break;
                case "tracing": return Tracing ? "on" : "off";
                case "world":
                    events.Clear(); faults.Clear(); failed.Clear(); times.Clear();
                    traceUntil = 0; lastScan = -1; scan = null;
                    context = new object();
                    dirty = false; language = scale = tab = 0; visible = false;
                    Interlocked.Exchange(ref exportFailure, 0);
                    Record("world", "changed", 0);
                    break;
                case "reload":
                    reloads++;
                    failed.Remove("loader");
                    Record("loader", "activated", reloads);
                    break;
                case "display":
                    language = values[0]; scale = values[1]; tab = values[2]; visible = values[3] == 1;
                    break;
                case "scan":
                    language = values[0]; scale = values[1]; tab = values[13]; visible = values[14] == 1;
                    scan = new {
                        catalogReady = values[2] == 1, recipes = values[3],
                        worldAvailable = values[4] == 1, indexed = values[5], empty = values[6],
                        unknownZone = values[7], unopened = values[8], duplicates = values[9],
                        missingInventory = values[10], inferredZone = values[11], noStationZone = values[12],
                        activeGoal = new { unknown = values[15], availableAtStation = values[16],
                            insufficientAtStation = values[17], withRemoteStock = values[18] } };
                    lastScan = clock();
                    if (Tracing) Record("storage", "indexed", values[5]);
                    break;
                case "tab": tab = values[0]; Record("notebook", "tab", values[0]); break;
                case "visibility": visible = values[0] == 1; Record("notebook", "visible", values[0]); break;
                default:
                    if (components.Contains(code))
                    {
                        if (failed.Remove(code)) Record(code, "recovered", 0);
                        if (values != null)
                        {
                            times[code] = values[0];
                            if (Tracing) Record(code, "microseconds", values[0]);
                        }
                    }
                    break;
            }
            return status;
        }
        catch { return "failed"; }
    }

    internal string Report(int[][] budget)
    {
        try { return Save(budget, false); }
        catch { return status = "failed"; }
    }

    string Save(int[][] budget, bool error)
    {
        if (error)
        {
            if (Interlocked.CompareExchange(ref automatic, 1, 0) != 0) return status;
        }
        else
        {
            if (Interlocked.CompareExchange(ref writing, 1, 0) != 0) return "writing";
            status = "writing";
        }
        object requestContext = context;
        bool queued = false;
        try
        {
            // Detach all mutable data before leaving the Unity thread.
            var componentsState = components.ToDictionary(c => c, c => failed.Contains(c) ? "failed" :
                times.ContainsKey(c) || c == "loader" && reloads > 0 ? "ok" : "unobserved");
            var report = new {
                schema = 1, environment, build, runtimeSha256 = runtimeHash, reloads, tracing = Tracing, scan,
                display = new { language = language == 1 ? "ru" : language == 2 ? "en" : "other",
                    scalePercent = scale, tab, visible },
                scanAgeMs = lastScan < 0 ? (long?)null : clock() - lastScan,
                components = componentsState, failed = failed.ToArray(), lastMicroseconds = new Dictionary<string, int>(times),
                faults = faults.Values.Select(f => new { f.component, f.kind, f.frames, f.count, f.lastMs }).ToArray(),
                events = events.ToArray()
            };
            queued = ThreadPool.QueueUserWorkItem(delegate
            {
                bool success = false;
                try
                {
                    DiagnosticFiles.Write(root, JsonConvert.SerializeObject(report, Formatting.Indented),
                        budget == null ? null : JsonConvert.SerializeObject(budget), error, copy);
                    success = true;
                }
                catch { /* No recursive logging if storage fails. */ }
                finally { Finished(error, success, requestContext); }
            });
        }
        finally { if (!queued) Finished(error, false, requestContext); }
        return status;
    }
    void Finished(bool error, bool success, object requestContext)
    {
        if (error)
        {
            retryContext = success ? null : requestContext;
            Interlocked.Exchange(ref automatic, 0);
        }
        else
        {
            status = success ? "saved" : "failed";
            Interlocked.Exchange(ref writing, 0);
        }
    }
}
