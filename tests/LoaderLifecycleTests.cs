using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using UnityEngine;

// Compile the real host against boundary doubles; keep an exporter busy over
// several Update/OnGUI calls, rather than relying on source-text assertions.
public static class LazyConsts { public static float VERSION = 1.407f; }
public static class LoaderLifecycleTests
{
    static int assertions;
    static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        assertions++;
    }
    static object Get(object owner, string name) { return owner.GetType().GetField(name, Private | BindingFlags.Public).GetValue(owner); }
    static void Set(object owner, string name, object value) { owner.GetType().GetField(name, Private).SetValue(owner, value); }
    static void Call(object owner, string name) { owner.GetType().GetMethod(name, Private).Invoke(owner, null); }
    static object Instance(object runtime) { return runtime.GetType().GetField("instance").GetValue(runtime); }
    static KeeperLoader Create(string root, out KeeperAssistant old)
    {
        var host = new KeeperLoader();
        BepInEx.Paths.BepInExRootPath = Path.GetDirectoryName(root);
        Call(host, "Awake");
        var runtimeType = typeof(KeeperLoader).GetNestedType("Runtime", BindingFlags.NonPublic);
        var runtime = Activator.CreateInstance(runtimeType, new object[] { Assembly.GetExecutingAssembly(), "old.dll", "hash" });
        old = (KeeperAssistant)Instance(runtime);
        Set(host, "current", runtime);
        return host;
    }
    public static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "KeeperLoaderTests-" + Guid.NewGuid().ToString("N"), "KeeperAssistant");
        Directory.CreateDirectory(Path.Combine(root, "runtime"));
        File.Copy(Assembly.GetExecutingAssembly().Location, Path.Combine(root, "runtime", "candidate.dll"));
        File.WriteAllText(Path.Combine(root, "current.txt"), "candidate.dll");
        KeeperAssistant old;
        var host = Create(root, out old);
        Time.realtimeSinceStartup = 0;
        Call(host, "CheckRevision");
        Assert(Get(host, "pending") != null && old.stopping && old.stops == 1, "busy exporter holds a frozen old runtime");
        object abandoned = Instance(Get(host, "pending"));
        Assert((int)Get(abandoned, "navigationButton") == 8, "candidate uses configured controller entry");
        for (int frame = 1; frame <= 4; frame++)
        {
            Time.realtimeSinceStartup = frame;
            Call(host, "Update");
            Call(host, "OnGUI");
        }
        Assert(old.renders == 0 && old.ticks == 0, "no old Render or Tick while a candidate waits for export");
        Time.realtimeSinceStartup = 5.1f;
        Call(host, "Update");
        Assert(Get(host, "pending") == null && !old.stopping && old.resumes == 1, "timeout resumes the old runtime");
        Assert((int)Get(abandoned, "disposals") == 1 && old.disposals == 0, "only the rejected candidate is released on rollback");
        Call(host, "OnGUI");
        Call(host, "Update");
        Assert(old.renders == 1 && old.ticks == 1, "old input and updates work again after timeout");

        host = Create(root, out old);
        File.WriteAllText(Path.Combine(root, "reject"), "");
        try { Call(host, "CheckRevision"); throw new Exception("expected candidate rejection"); }
        catch (TargetInvocationException) { }
        Assert(Get(host, "pending") == null && !old.stopping && old.resumes == 1, "failed Initialize resumes even before pending was assigned");
        File.Delete(Path.Combine(root, "reject"));

        host = Create(root, out old);
        var history = (KeeperDiagnostics)Get(host, "diagnostics");
        history.Signal("trace", null, null);
        Set(host, "exportSnapshotJson", true);
        Time.realtimeSinceStartup = 10;
        Call(host, "CheckRevision");
        object candidate = Get(host, "pending");
        Assert(ReferenceEquals(Get(Instance(candidate), "attached"), history), "candidate attached to host history");
        Assert((bool)Get(Instance(candidate), "exportRequested"), "host passes enabled export to the candidate");
        Assert((string)Get(Instance(candidate), "handoff") == "captured", "candidate receives the captured state");
        old.drained = true;
        Time.realtimeSinceStartup = 11;
        Call(host, "Update");
        Call(host, "OnGUI");
        Assert(history.Tracing && history.Count >= 2, "reload preserves the trace and records activation");
        Assert(ReferenceEquals(Get(host, "current"), candidate) && Get(host, "pending") == null, "drained exporter allows the swap");
        Assert((int)Get(Instance(candidate), "ticks") == 1 && (int)Get(Instance(candidate), "renders") == 1 && old.renders == 0, "only accepted candidate activates and renders");

        foreach (bool delayed in new[] { false, true })
        {
            host = Create(root, out old);
            Time.realtimeSinceStartup = 20;
            if (delayed) Call(host, "CheckRevision");
            old.throwStop = true;
            Call(host, "Update");
            Assert(Get(host, "pending") == null && !old.stopping && old.resumes == 1,
                "TryStop exception aborts the swap and resumes old runtime; delayed=" + delayed);
            Assert((string)Get(Get(host, "current"), "revision") == "old.dll", "failed stop never activates the candidate");
            int stops = old.stops;
            Call(host, "OnGUI"); Call(host, "Update");
            Assert(old.renders == 1 && old.ticks == 1 && old.stops == stops,
                "Tick/Render recover without retrying the failed stop");
        }
        host = Create(root, out old);
        old.throwStop = old.throwResume = true;
        Time.realtimeSinceStartup = 30;
        Call(host, "Update");
        Assert(Get(host, "pending") == null, "even a failed Resume cannot leave the candidate pending");
        string failure = (string)Get(host, "failure");
        Assert(failure.Contains("stop failed") && failure.Contains("resume failed"), "diagnostics retain both shutdown and recovery errors");

        host = Create(root, out old);
        var startup = new StartupDiagnostics(null, root, null);
        Set(host, "startup", startup);
        Call(host, "CheckRevision");
        object waiting = Instance(Get(host, "pending"));
        waiting.GetType().GetField("throwDispose").SetValue(waiting, true);
        Assert(!old.drained && old.stopping, "destroy during an in-flight export and pending swap");
        Call(host, "OnDestroy");
        Call(host, "OnDestroy");
        Assert(old.disposals == 1 && (int)Get(waiting, "disposals") == 1 && startup.disposals == 1,
            "destroy releases both runtimes and diagnostics once even if one release throws");
        Assert(Get(host, "current") == null && Get(host, "pending") == null && old.resumes == 0,
            "destroy detaches both runtimes without reactivating the old one");
        host = Create(root, out old);
        object legacyRuntime = Get(host, "current");
        var legacy = new LegacyRuntime();
        legacyRuntime.GetType().GetField("instance").SetValue(legacyRuntime, legacy);
        legacyRuntime.GetType().GetField("stop").SetValue(legacyRuntime, typeof(LegacyRuntime).GetMethod("TryStop"));
        Call(host, "OnDestroy");
        Assert(legacy.stops == 2, "an older runtime can finish an already queued export via TryStop");
        VerifyHotkeys(root);
        host = Create(root, out old);
        Set(host, "current", null);
        GUI.pressed = true;
        Call(host, "OnGUI");
        GUI.pressed = false;
        var fallback = (KeeperDiagnostics)Get(host, "diagnostics");
        Assert(System.Threading.SpinWait.SpinUntil(() => fallback.Status == "saved", 5000) &&
            Directory.GetFiles(Path.Combine(root, "reports"), "report-*.zip").Length == 1,
            "fallback button publishes without an active runtime");
        Console.WriteLine(assertions + " loader lifecycle assertions passed");
        return 0;
    }

    static void VerifyHotkeys(string root)
    {
        KeeperAssistant old;
        var host = Create(root, out old);
        var notebook = host.Config.Get<KeyCode>("Hotkeys", "ToggleNotebook");
        var world = host.Config.Get<KeyCode>("Hotkeys", "ToggleWorldLabels");
        Assert(host.Config.Get<KeyCode>("Hotkeys", "InspectItem").Value == KeyCode.F6, "inspect defaults to F6");
        var reload = host.Config.Get<KeyCode>("Hotkeys", "ReloadRuntime");
        Assert(notebook.Value == KeyCode.F8 && world.Value == KeyCode.F7 && reload.Value == KeyCode.F9, "first launch binds F8, F7 and F9");
        Assert(host.Logger.LastInfo.Contains("notebook F8, world labels F7, reinitialize F9, inspect F6"), "startup log records all configured keys");
        Assert(Press(host, KeyCode.F9), "default F9 requests a reload");
        AppDomain.CurrentDomain.SetData("local.keeper.agent.craft.v1", (Func<object, string, string>)((save, request) => ""));
        try
        {
            Assert(!Press(host, KeyCode.F9), "an Agent endpoint gets F9 without a forced reload");
            reload.Value = KeyCode.R;
            Assert(Press(host, KeyCode.R), "a custom reload key still works while Agent owns F9");
            reload.Value = KeyCode.F9;
        }
        finally { AppDomain.CurrentDomain.SetData("local.keeper.agent.craft.v1", null); }
        Assert(Press(host, KeyCode.F9), "unregistering Agent restores the default reload key");
        reload.Value = KeyCode.None;
        Assert(!Press(host, KeyCode.F9) && !Press(host, KeyCode.None), "None disables the reload shortcut");
        host.Config.Get<int>("Hotkeys", "NavigateNotebook").Value = -1;
        reload.Value = KeyCode.R;
        Assert(!Press(host, KeyCode.F9) && Press(host, KeyCode.R), "reload immediately follows the configured key");

        Time.realtimeSinceStartup = 40;
        Set(host, "nextCheck", 41f);
        host.Config.Get<KeyCode>("Hotkeys", "InspectItem").Value = KeyCode.K;
        notebook.Value = KeyCode.K;
        world.Value = KeyCode.None;
        Call(host, "Update");
        Assert(old.inspectKey == (int)KeyCode.None && host.Logger.LastWarning.Contains("InspectItem"),
            "conflicting inspect key is disabled and logged");
        Assert(old.notebookKey == (int)KeyCode.K && old.worldKey == (int)KeyCode.None && old.hotkeyUpdates == 1,
            "SettingChanged refreshes the active runtime without replacing it");

        Call(host, "CheckRevision");
        object waiting = Instance(Get(host, "pending"));
        Assert((int)Get(waiting, "notebookKeyAtInit") == (int)KeyCode.K && (int)Get(waiting, "worldKeyAtInit") == (int)KeyCode.None,
            "CheckRevision passes the configured shortcuts before Initialize");
        Assert(old.navigationButton == -1 && (int)Get(waiting, "navigationButton") == -1, "controller entry disabled for active and candidate");
        world.Value = KeyCode.L;
        Call(host, "Update");
        Assert(old.hotkeyUpdates == 1 && (int)Get(waiting, "hotkeyUpdates") == 1, "key changes wait for a pending swap to settle");
        old.drained = true;
        Call(host, "Update");
        Assert((int)Get(waiting, "worldKey") == (int)KeyCode.L && (int)Get(waiting, "hotkeyUpdates") == 2,
            "the accepted runtime receives keys changed while the old exporter drained");
        foreach (int reserved in new[] { 0, 1, 4, 5 })
        {
            host.Config.Get<int>("Hotkeys", "NavigateNotebook").Value = reserved;
            Call(host, "Update");
            Assert((int)Get(waiting, "navigationButton") == -1 && host.Logger.LastWarning.Contains("NavigateNotebook"),
                "host rejects a navigation conflict before handing it to a legacy runtime");
        }
        host.Config.Get<int>("Hotkeys", "NavigateNotebook").Value = 8;
        Call(host, "Update");
        Assert((int)Get(waiting, "navigationButton") == 8, "default controller entry can be restored");
        Call(host, "OnDestroy");
        world.Value = KeyCode.F7;
        Assert((int)Get(host, "hotkeysChanged") == 0, "destroy unsubscribes from the hotkey settings");

        host = Create(root, out old);
        Set(host, "nextCheck", 41f);
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("LegacyKeeperRuntime"), AssemblyBuilderAccess.Run);
        assembly.DefineDynamicModule("Legacy").DefineType("KeeperAssistant", TypeAttributes.Public, typeof(LegacyRuntime)).CreateType();
        var runtimeType = typeof(KeeperLoader).GetNestedType("Runtime", BindingFlags.NonPublic);
        object legacy = Activator.CreateInstance(runtimeType, new object[] { assembly, "legacy.dll", "hash" });
        Assert(Get(legacy, "configureHotkeys") == null, "older runtime resolves without the optional method");
        Set(host, "current", legacy);
        host.Config.Get<KeyCode>("Hotkeys", "ToggleNotebook").Value = KeyCode.K;
        Call(host, "Update");
        Assert(((LegacyRuntime)Instance(legacy)).ticks == 1 && Get(host, "failure") == null, "live rebind leaves a legacy runtime working");
        Call(host, "OnDestroy");
    }

    static bool Press(KeeperLoader host, KeyCode key)
    {
        Set(host, "force", false);
        Event.current = new Event { type = EventType.KeyDown, keyCode = key };
        Call(host, "OnGUI");
        bool forced = (bool)Get(host, "force");
        Assert(Event.current.used == forced, "only the reload shortcut consumes the event");
        Set(host, "force", false);
        Event.current = new Event();
        return forced;
    }
}

public class LegacyRuntime
{
    public int stops, ticks;
    public void Initialize(string root, Action<string> log, string state) { }
    public string CaptureState() { return ""; }
    public bool TryStop() { return ++stops == 2; }
    public void Resume() { }
    public void Tick() { ticks++; }
    public void Render() { }
}

public sealed class KeeperAssistant : IDisposable
{
    public int navigationButton;
    public object attached;
    public void ConfigureDiagnostics(Func<string, int[], Exception, string> signal, Func<int[][], string> report)
    {
        attached = signal.Target;
    }
    public void ConfigureNavigationButton(int button) { navigationButton = button; }
    public bool stopping, drained, throwStop, throwResume;
    public int renders, ticks, resumes, stops;
    public bool throwDispose;
    public int disposals;
    public string handoff;
    public bool exportRequested;
    public int notebookKey, worldKey, notebookKeyAtInit, worldKeyAtInit, hotkeyUpdates;
    public void ConfigureSnapshotExport(bool enabled) { exportRequested = enabled; }
    public int inspectKey;
    public void ConfigureInspectKey(int key) { inspectKey = key; }
    public void ConfigureHotkeys(int notebook, int world)
    {
        notebookKey = notebook; worldKey = world; hotkeyUpdates++;
    }
    public void Initialize(string root, Action<string> log, string state)
    {
        if (File.Exists(Path.Combine(root, "reject"))) throw new InvalidOperationException("rejected candidate");
        handoff = state;
        notebookKeyAtInit = notebookKey; worldKeyAtInit = worldKey;
    }
    public string CaptureState() { stopping = true; return "captured"; }
    public bool TryStop() { stopping = true; stops++; if (throwStop) throw new InvalidOperationException("stop failed"); return drained; }
    public void Resume() { resumes++; if (throwResume) throw new InvalidOperationException("resume failed"); stopping = false; }
    public void Tick() { ticks++; }
    public void Dispose() { disposals++; if (throwDispose) throw new InvalidOperationException("dispose failed"); }
    public void Render() { renders++; }
}

public sealed class RuntimeArtifact
{
    public string Filename, ExpectedSha256 = "test";
    public RuntimeArtifact(string marker) { Filename = marker; }
    public string Verify(byte[] bytes) { return "test"; }
}
public sealed class StartupDiagnostics : IDisposable
{
    public int disposals;
    public StartupDiagnostics(object config, string root, Action<string> log) { }
    public void Update() { }
    public void Dispose() { disposals++; }
}
namespace BepInEx
{
    public sealed class BepInPlugin : Attribute { public BepInPlugin(string id, string name, string version) { } }
    public class BaseUnityPlugin { public TestLogger Logger = new TestLogger(); public TestConfig Config = new TestConfig(); }
    public class TestConfig
    {
        readonly Dictionary<string, object> entries = new Dictionary<string, object>();
        public ConfigEntry<T> Bind<T>(string section, string name, T value, string description)
        {
            var entry = new ConfigEntry<T> { Value = value };
            entries.Add(section + "." + name, entry);
            return entry;
        }
        public ConfigEntry<T> Get<T>(string section, string name) { return (ConfigEntry<T>)entries[section + "." + name]; }
    }
    public class TestLogger { public string LastInfo, LastWarning; public void LogInfo(string message) { LastInfo = message; } public void LogWarning(string message) { LastWarning = message; } }
    public static class Paths { public static string BepInExRootPath; }
}
namespace BepInEx.Configuration
{
    public sealed class ConfigEntry<T>
    {
        T value;
        public event EventHandler SettingChanged;
        public T Value
        {
            get { return value; }
            set
            {
                if (EqualityComparer<T>.Default.Equals(this.value, value)) return;
                this.value = value;
                if (SettingChanged != null) SettingChanged(this, EventArgs.Empty);
            }
        }
    }
}
namespace UnityEngine
{
    public static class Application { public static string version = "1.407", platform = "OSXPlayer"; }
    public static class Time { public static float realtimeSinceStartup; }
    public enum EventType { Repaint, KeyDown }
    public enum KeyCode { None, F6, F7, F8, F9, K, L, R }
    public class Event
    {
        public static Event current = new Event();
        public EventType type;
        public KeyCode keyCode;
        public bool used;
        public void Use() { used = true; }
    }
    public struct Rect { public Rect(float x, float y, float width, float height) { } }
    public static class GUI { public static bool pressed; public static bool Button(Rect rect, string text) { return pressed; } public static void Box(Rect rect, string text) { } }
}
