using System;
using System.IO;
using System.Reflection;
using System.Threading;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using Newtonsoft.Json;

[assembly: AssemblyInformationalVersion(KeeperLoader.InformationalVersion)]

[BepInPlugin("local.keeper.loader", "Keeper Assistant Loader", KeeperLoader.ReleaseVersion)]
public sealed class KeeperLoader : BaseUnityPlugin
{
    internal const string ReleaseVersion = "0.5.0";

#if KEEPER_RELEASE
    internal const string DisplayVersion = BundleInfo.Label;
    internal const string SourceCommit = BundleInfo.Commit;
    internal const string InformationalVersion = DisplayVersion + "+" + SourceCommit;
    bool attempted;
#else
    internal const string DisplayVersion = ReleaseVersion + "-dev";
    internal const string SourceCommit = null;
    internal const string InformationalVersion = DisplayVersion;
#endif

    sealed class Runtime
    {
        public object instance;
        public MethodInfo initialize, capture, stop, resume, configureSnapshotExport, configureHotkeys, configureInspect;
        public Action tick, render;
        public string revision, sha256;
        public Runtime(Assembly assembly, string version, string hash)
        {
            Type type = assembly.GetType("KeeperAssistant", true);
            instance = Activator.CreateInstance(type);
            configureNavigation = type.GetMethod("ConfigureNavigationButton", new[] { typeof(int) });
            initialize = Require(type, "Initialize", typeof(void), typeof(string), typeof(Action<string>), typeof(string));
            tick = (Action)Delegate.CreateDelegate(typeof(Action), instance, Require(type, "Tick", typeof(void)));
            render = (Action)Delegate.CreateDelegate(typeof(Action), instance, Require(type, "Render", typeof(void)));
            configureSnapshotExport = type.GetMethod("ConfigureSnapshotExport", new[] { typeof(bool) });
            configureHotkeys = type.GetMethod("ConfigureHotkeys", new[] { typeof(int), typeof(int) });
            configureInspect = type.GetMethod("ConfigureInspectKey", new[] { typeof(int) });
            capture = Require(type, "CaptureState", typeof(string));
            stop = Require(type, "TryStop", typeof(bool));
            resume = Require(type, "Resume", typeof(void));
            revision = version;
            sha256 = hash;
        }
        public MethodInfo configureNavigation;
        static MethodInfo Require(Type type, string name, Type result, params Type[] args)
        {
            MethodInfo method = type.GetMethod(name, args);
            if (method == null || method.ReturnType != result)
                throw new InvalidDataException("Invalid runtime contract: " + name);
            return method;
        }
    }
    Runtime current, pending;
    string root, failure;
    bool exportSnapshotJson;
    ConfigEntry<KeyCode> toggleNotebook, toggleWorldLabels, inspect;
    ConfigEntry<KeyCode> reloadRuntime = null;
#if !KEEPER_RELEASE
    string lastRequest;
    float nextCheck;
    bool force;
#endif
    int hotkeysChanged;
    int reloadCount;
    float stopStarted;
    StartupDiagnostics startup;
    KeeperDiagnostics diagnostics;
    ConfigEntry<int> navigationButton;
    void Awake()
    {
        root = Path.Combine(Paths.BepInExRootPath, "KeeperAssistant");
#if KEEPER_RELEASE
        Directory.CreateDirectory(root);
#else
        Directory.CreateDirectory(Path.Combine(root, "runtime"));
#endif
        diagnostics = new KeeperDiagnostics(root, DisplayVersion, LazyConsts.VERSION.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            typeof(BaseUnityPlugin).Assembly.GetName().Version.ToString(), Application.platform.ToString(),
            message => Logger.LogWarning(message), commit: SourceCommit);
        navigationButton = Config.Bind("Hotkeys", "NavigateNotebook", 8,
            "Controller button (2, 3 or 6-19) to enter or release notebook focus. -1 disables controller activation.");
        navigationButton.SettingChanged += OnHotkeysChanged;
        exportSnapshotJson = Config.Bind("Diagnostics", "ExportSnapshotJson", false,
            "Write state.json, recipes.json and blueprints.json for diagnostics. Requires restart.").Value;
        toggleNotebook = Config.Bind("Hotkeys", "ToggleNotebook", KeyCode.F8,
            "Open or hide the notebook. Use None to disable this shortcut.");
        toggleWorldLabels = Config.Bind("Hotkeys", "ToggleWorldLabels", KeyCode.F7,
            "Show or hide world object labels. Use None to disable this shortcut.");
#if !KEEPER_RELEASE
        reloadRuntime = Config.Bind("Hotkeys", "ReloadRuntime", KeyCode.F9,
            "Force runtime reinitialization. Use None to disable this shortcut.");
#endif
        inspect = Config.Bind("Hotkeys", "InspectItem", KeyCode.F6,
            "Inspect a backpack, chest or trading item (Shift for uses), or a workbench recipe. None disables.");
        if (reloadRuntime != null) reloadRuntime.SettingChanged += OnHotkeysChanged;
        inspect.SettingChanged += OnHotkeysChanged;
        toggleNotebook.SettingChanged += OnHotkeysChanged;
        toggleWorldLabels.SettingChanged += OnHotkeysChanged;
        try { startup = new StartupDiagnostics(Config, root, message => Logger.LogInfo(message)); }
        catch (Exception ex) { Logger.LogWarning("Startup diagnostics disabled: " + ex); }
        Logger.LogInfo("Keeper Assistant " + InformationalVersion + " ready. Hotkeys: notebook " + toggleNotebook.Value
            + ", world labels " + toggleWorldLabels.Value + (reloadRuntime == null ? "" : ", reinitialize " + reloadRuntime.Value) + ", inspect " + inspect.Value + ".");
    }
    void OnHotkeysChanged(object sender, EventArgs args)
    {
        // Apply settings on the Unity thread, including changes made during a swap.
        Interlocked.Exchange(ref hotkeysChanged, 1);
    }
    void ApplyHotkeys(Runtime runtime)
    {
        if (runtime.configureInspect != null)
        {
            var key = inspect.Value;
            if (key != KeyCode.None && (key == toggleNotebook.Value || key == toggleWorldLabels.Value || (reloadRuntime != null && key == reloadRuntime.Value)))
            {
                Logger.LogWarning("Hotkeys.InspectItem conflicts with another shortcut (" + key + "). Inspection disabled.");
                key = KeyCode.None;
            }
            runtime.configureInspect.Invoke(runtime.instance, new object[] { (int)key });
        }
        if (runtime.configureHotkeys != null)
            runtime.configureHotkeys.Invoke(runtime.instance, new object[] { (int)toggleNotebook.Value, (int)toggleWorldLabels.Value });
    }
    void ApplyNavigation(Runtime runtime)
    {
        if (runtime.configureNavigation == null) return;
        int button = navigationButton.Value;
        if (button < -1 || button > 19 || button == 0 || button == 1 || button == 4 || button == 5)
        {
            Logger.LogWarning("Hotkeys.NavigateNotebook must be -1, 2, 3 or 6-19. Controller shortcut disabled.");
            button = -1;
        }
        runtime.configureNavigation.Invoke(runtime.instance, new object[] { button });
    }
    void Update()
    {
        diagnostics.Pump(false);
        if (startup != null) startup.Update();
        try
        {
            if (pending != null)
                CompleteSwap();
#if KEEPER_RELEASE
            if (!attempted)
            {
                attempted = true;
                CheckRevision();
            }
#else
            if (pending == null && (force || Time.realtimeSinceStartup >= nextCheck))
            {
                nextCheck = Time.realtimeSinceStartup + 0.5f;
                CheckRevision();
            }
#endif
            if (current != null && pending == null)
            {
                if (Interlocked.Exchange(ref hotkeysChanged, 0) != 0)
                {
                    ApplyHotkeys(current);
                    ApplyNavigation(current);
                }
                current.tick();
            }
        }
        catch (Exception ex) { Fail(ex); }
    }
    void OnDestroy()
    {
        if (inspect != null) inspect.SettingChanged -= OnHotkeysChanged;
        if (reloadRuntime != null) reloadRuntime.SettingChanged -= OnHotkeysChanged;
        if (toggleNotebook != null) toggleNotebook.SettingChanged -= OnHotkeysChanged;
        if (toggleWorldLabels != null) toggleWorldLabels.SettingChanged -= OnHotkeysChanged;
        var waiting = pending;
        var active = current;
        pending = current = null;
        if (navigationButton != null) navigationButton.SettingChanged -= OnHotkeysChanged;
        ReleaseRuntime(waiting);
        ReleaseRuntime(active);
        if (diagnostics != null) diagnostics.Pump(true);
        if (startup != null)
        {
            var diagnostics = startup;
            startup = null;
            diagnostics.Dispose();
        }
    }
    void ReleaseRuntime(Runtime runtime)
    {
        if (runtime == null) return;
        try
        {
            var lifetime = runtime.instance as IDisposable;
            if (lifetime != null) lifetime.Dispose();
            else
            {
                // Older runtimes can only detach and report their pending export via TryStop.
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                while (!(bool)runtime.stop.Invoke(runtime.instance, null))
                {
                    if (elapsed.ElapsedMilliseconds >= 5000)
                        throw new TimeoutException("Legacy runtime exporter did not drain before shutdown.");
                    System.Threading.Thread.Sleep(10);
                }
            }
        }
        catch (Exception ex) { Logger.LogWarning("Releasing " + runtime.revision + ": " + ex); }
    }
    void CheckRevision()
    {
#if KEEPER_RELEASE
        // Never consult development files, even if an old current.txt survived migration.
        var artifact = new RuntimeArtifact(BundleInfo.Marker);
        byte[] bytes = new byte[BundleInfo.Size];
        using (var stream = typeof(KeeperLoader).Assembly.GetManifestResourceStream("KeeperAssistant.runtime"))
        {
            if (stream == null || stream.Length != BundleInfo.HeaderSize + bytes.Length)
                throw new InvalidDataException("Invalid embedded runtime size");
            stream.Position = BundleInfo.HeaderSize;
            int offset = 0;
            while (offset < bytes.Length)
            {
                int count = stream.Read(bytes, offset, bytes.Length - offset);
                if (count == 0) throw new EndOfStreamException();
                offset += count;
            }
        }
        string hash = artifact.Verify(bytes);
#else
        string marker = Path.Combine(root, "current.txt");
        if (!File.Exists(marker))
            return;
        string version;
        using (var reader = new StreamReader(new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)))
            version = reader.ReadToEnd().Trim();
        if (!force && version == lastRequest)
            return;
        force = false;
        RuntimeArtifact artifact;
        byte[] bytes;
        string hash;
        try
        {
            artifact = new RuntimeArtifact(version);
            bytes = File.ReadAllBytes(Path.Combine(root, "runtime", artifact.Filename));
            // Verify exactly the bytes loaded below and retry failed copies automatically.
            hash = artifact.Verify(bytes);
        }
        catch
        {
            // Restoring the previous marker must also clear the failure through a successful swap.
            lastRequest = null;
            throw;
        }
        lastRequest = version;
        if (artifact.ExpectedSha256 == null)
            Logger.LogWarning("Legacy current.txt has no SHA-256; publish a new build to enable integrity checking.");
#endif
        var candidate = new Runtime(Assembly.Load(bytes), artifact.Filename, hash);
        // Validate and initialize first; a broken candidate leaves the current runtime running.
        try
        {
            string ui = current == null ? null : (string)current.capture.Invoke(current.instance, null);
            if (candidate.configureSnapshotExport != null)
                candidate.configureSnapshotExport.Invoke(candidate.instance, new object[] { exportSnapshotJson });
            var attach = candidate.instance.GetType().GetMethod("ConfigureDiagnostics", new[] {
                typeof(Func<string, int[], Exception, string>), typeof(Func<int[][], string>) });
            if (attach != null)
                attach.Invoke(candidate.instance, new object[] {
                    new Func<string, int[], Exception, string>(diagnostics.Signal),
                    new Func<int[][], string>(diagnostics.Report) });
            ApplyHotkeys(candidate);
            candidate.initialize.Invoke(candidate.instance, new object[] { root, new Action<string>(Log), ui });
            ApplyNavigation(candidate);
        }
        catch (Exception ex)
        {
            // Capture freezes the old runtime, including native callbacks. A rejected
            // candidate must restore it even when initialization fails before pending is set.
            ReleaseRuntime(candidate);
            AbortSwap(ex);
            throw;
        }
        pending = candidate;
        stopStarted = Time.realtimeSinceStartup;
        CompleteSwap();
    }
    void CompleteSwap()
    {
        bool drained;
        try { drained = current == null || (bool)current.stop.Invoke(current.instance, null); }
        catch (Exception ex)
        {
            AbortSwap(ex);
            throw;
        }
        if (!drained)
        {
            if (Time.realtimeSinceStartup - stopStarted > 5f)
            {
                var error = new TimeoutException("Previous exporter did not drain; reload cancelled.");
                AbortSwap(error);
                throw error;
            }
            return;
        }
        current = pending;
        pending = null;
        failure = null;
        reloadCount++;
        diagnostics.Activated(current.sha256);
        diagnostics.Signal("reload", null, null);
        Logger.LogInfo("Activated " + current.revision + "; generation " + reloadCount);
        Status();
    }
    void AbortSwap(Exception error)
    {
        // Clear the transaction even if recovery itself fails. Preserve both errors
        // for diagnostics instead of endlessly retrying the same pending candidate.
        var rejected = pending;
        pending = null;
        ReleaseRuntime(rejected);
        try
        {
            if (current != null) current.resume.Invoke(current.instance, null);
        }
        catch (Exception resumeError)
        {
            throw new AggregateException("Reload cancelled; previous runtime could not resume.", error, resumeError);
        }
    }
    void OnGUI()
    {
#if !KEEPER_RELEASE
        KeyCode reloadKey = reloadRuntime.Value;
        if (reloadKey != KeyCode.None && Event.current.type == EventType.KeyDown && Event.current.keyCode == reloadKey &&
            (reloadKey != KeyCode.F9 || !(AppDomain.CurrentDomain.GetData("local.keeper.agent.craft.v1") is Func<object, string, string>)))
        {
            force = true;
            Event.current.Use();
        }
#endif
        if (current != null && pending == null)
            try
            {
                current.render();
            }
            catch (Exception ex) { Fail(ex); }
        if (current == null || failure != null)
        {
            if (GUI.Button(new Rect(24, 100, 540, 36), "Create local ZIP / Создать ZIP · KeeperAssistant/reports · " + diagnostics.Status))
                diagnostics.Report(null);
            GUI.Box(new Rect(24, 40, 540, 55), failure == null ? "Keeper Assistant: waiting for a build." :
                current == null ? "Keeper Assistant could not start. See loader-status.json." :
                "Keeper Assistant error. See loader-status.json.");
        }
    }
    void Log(string message)
    {
        // The snapshot exporter can report from a worker. Route only a code to Update.
        if (message.StartsWith("Export:", StringComparison.Ordinal)) { diagnostics.ExportFailure(); return; }
        if (message.StartsWith("Item icon ", StringComparison.Ordinal)) { diagnostics.Error("icons", new Exception()); return; }
        if (message.StartsWith("World outline ", StringComparison.Ordinal)) { diagnostics.Error("outline", new Exception()); return; }
        Logger.LogInfo(message);
    }
    void Fail(Exception ex)
    {
        var cause = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
        if (!diagnostics.Error("loader", cause) && failure != null) return;
        failure = cause.ToString();
        Status();
    }
    void Status()
    {
        try
        {
            string path = Path.Combine(root, "loader-status.json");
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(new
            {
                version = DisplayVersion,
                commit = SourceCommit,
                pid = System.Diagnostics.Process.GetCurrentProcess().Id,
                revision = current == null ? null : current.revision,
                runtimeSha256 = current == null ? null : current.sha256,
                reloadCount = reloadCount,
                snapshotExportEnabled = current != null && (current.configureSnapshotExport == null || exportSnapshotJson),
                updatedUtc = DateTime.UtcNow.ToString("o"),
                error = failure == null || failure.Length <= 2048 ? failure : failure.Substring(0, 2048)
            }, Formatting.Indented));
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
        }
        catch (Exception ex) { diagnostics.Error("status", ex); }
    }
}
