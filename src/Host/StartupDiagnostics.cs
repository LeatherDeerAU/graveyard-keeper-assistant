using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.SceneManagement;

// Lives in the stable host: runtime hot reload starts too late to observe the logo scene.
// Only the initial boot is affected; save loading and story cutscenes stay unchanged.
internal sealed class StartupDiagnostics : IDisposable
{
    static StartupDiagnostics active;
    readonly Action<string> log;
    readonly Harmony harmony;
    readonly bool skipLogos, fasterLoading, profiling;
    readonly string tracePath;
    int traceBytes;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly double processAge;
    readonly UnityEngine.ThreadPriority originalPriority;
    readonly FieldInfo loadingField;
    bool boosted, finished, queuedSkip, disposed, unpatched;
    float nextSample;
    int lastQueue = -1, lastLoading = -1;

    public StartupDiagnostics(ConfigFile config, string root, Action<string> logger)
    {
        log = logger;
        skipLogos = config.Bind("Startup", "SkipPublisherLogos", false,
            "Skip only publisher logo animations on initial boot. Requires a game restart.").Value;
        fasterLoading = config.Bind("Startup", "BoostInitialLoading", false,
            "Use Unity High background loading priority until the initial loading screen closes, then restore it. Requires restart.").Value;
        profiling = config.Bind("Startup", "ProfileInitialLoading", false,
            "Write timings for initial boot to KeeperAssistant/startup/*.jsonl. Does not profile save loading.").Value;
        if (!skipLogos && !fasterLoading && !profiling) return;
        harmony = new Harmony("local.keeper.startup");
        originalPriority = Application.backgroundLoadingPriority;
        try { using (var process = Process.GetCurrentProcess()) processAge = (DateTime.UtcNow - process.StartTime.ToUniversalTime()).TotalMilliseconds; }
        catch { processAge = 0; }
        if (profiling)
        {
            loadingField = AccessTools.Field(typeof(SmartResourceHelper), "loading");
            string directory = Path.Combine(root, "startup");
            Directory.CreateDirectory(directory);
            DiagnosticFiles.Prune(root);
            tracePath = Path.Combine(directory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",
                System.Globalization.CultureInfo.InvariantCulture) + ".jsonl");
            using (new FileStream(tracePath, FileMode.CreateNew, FileAccess.Write)) { }
        }
        active = this;
        Record("host.awake", new { skipLogos, fasterLoading, priority = originalPriority.ToString(), scene = SceneManager.GetActiveScene().name });
        try
        {
            Patch("LogoScene", "Awake", "LogoPrefix", "EndMethod");
            Patch("Preloader", "Hide", "BeginMethod", "LoadingHidden");
            if (profiling)
            {
                SceneManager.sceneLoaded += SceneLoaded;
                Patch("Preloader", "Awake", "BeginMethod", "EndMethod");
                Patch("MainGame", "StartGameLoading", "BeginMethod", "EndMethod");
                Patch("MainGame", "GeneralInit", "BeginMethod", "EndMethod");
                Patch("GUIElements", "Init", "BeginMethod", "EndMethod");
                Patch("GUIElements", "InitAtGameStart", "BeginMethod", "EndMethod");
                Patch("GameBalance", "LoadGameBalance", "BeginMethod", "EndMethod");
                Patch("ChunkManager", "RescanAllObjects", "BeginMethod", "EndMethod");
                Patch("RoundAndSortComponent", "DisableComponentOnStaticObjects", "BeginMethod", "EndMethod");
                Patch("Sounds", "Init", "BeginMethod", "EndMethod");
                Patch("FogObject", "InitFog", "BeginMethod", "EndMethod");
                Patch("MainGame", "PreloadResources", "BeginMethod", "EndMethod");
                Patch("GameLoader", "CommonLoadPart", "BeginMethod", "EndMethod");
                Patch("GameLoader", "StartLoadingScene", "BeginMethod", "EndMethod");
                Patch("GameLoader", "OnSceneLoaded", "BeginMethod", "EndMethod");
                Patch("GameLoader", "OnBothMainScenesLoaded", "BeginMethod", "EndMethod");
                Patch("MainMenuGUI", "Open", "BeginMethod", "MenuOpened");
                Patch("MainMenuGUI", "ShowDLCIcons", "BeginMethod", "EndMethod");
                Patch("BaseMenuGUI", "Open", "BeginMethod", "EndMethod");
                Patch("UtilityStuff", "ProcessVersionLabel", "BeginMethod", "EndMethod");
                Patch("TitleScreen", "Show", "BeginMethod", "EndMethod");
                Patch("PlatformSpecific", "SetGameStatus", "BeginMethod", "EndMethod");
                Patch("GUIElements", "CloseAllInGameWindows", "BeginMethod", "EndMethod");
                Patch("GameSettings", "ApplyVolume", "BeginMethod", "EndMethod");
                Patch("DarkTonic.MasterAudio.MasterAudio", "TriggerPlaylistClip", "BeginMethod", "EndMethod");
                harmony.Patch(AccessTools.DeclaredMethod(typeof(MainMenuGUI), "Open", new[] { typeof(bool) }),
                    transpiler: new HarmonyMethod(typeof(StartupDiagnostics), "TraceMenuActivation"));
            }
            Boost();
        }
        catch { Dispose(); throw; }
    }

    void Patch(string typeName, string methodName, string prefix, string postfix)
    {
        try
        {
            var targetType = AccessTools.TypeByName(typeName);
            // Prefer a method declared on this type: MainMenuGUI.Open(bool) also has
            // an inherited Open(), and patching that inherited stub is misleading.
            bool found = false;
            if (targetType != null)
                foreach (var method in targetType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    if (method.Name == methodName && !method.IsAbstract && !method.ContainsGenericParameters)
                    {
                        found = true;
                        harmony.Patch(method, new HarmonyMethod(typeof(StartupDiagnostics), prefix), new HarmonyMethod(typeof(StartupDiagnostics), postfix));
                    }
            if (!found) Record("hook.missing", typeName + "." + methodName);
        }
        catch (Exception ex) { Record("hook.error", typeName + "." + methodName + ": " + ex.Message); }
    }

    void Boost()
    {
        if (!fasterLoading || boosted || finished) return;
        boosted = true;
        Application.backgroundLoadingPriority = UnityEngine.ThreadPriority.High;
        Record("loading.priority", "High");
    }

    static bool LogoPrefix(MethodBase __originalMethod, out long __state)
    {
        BeginMethod(__originalMethod, out __state);
        if (active == null || active.finished || !active.skipLogos) return true;
        active.queuedSkip = true;
        active.Record("logos.skip.queued", null);
        return false;
    }

    static void BeginMethod(MethodBase __originalMethod, out long __state)
    {
        __state = Stopwatch.GetTimestamp();
        if (active == null || active.finished) return;
        active.Record("begin:" + Name(__originalMethod), null);
    }

    static void EndMethod(MethodBase __originalMethod, long __state)
    {
        if (active == null || active.finished) return;
        active.Record("end:" + Name(__originalMethod), new { milliseconds = (Stopwatch.GetTimestamp() - __state) * 1000.0 / Stopwatch.Frequency });
    }

    static void LoadingHidden(MethodBase __originalMethod, long __state)
    {
        EndMethod(__originalMethod, __state);
        if (active != null) active.Finish("preloader.hidden");
    }

    static void MenuOpened(MethodBase __originalMethod, long __state)
    {
        EndMethod(__originalMethod, __state);
        if (active != null) active.Record("menu.open", null);
    }

    static string Name(MethodBase method) { return method.DeclaringType.Name + "." + method.Name; }

    static IEnumerable<CodeInstruction> TraceMenuActivation(IEnumerable<CodeInstruction> instructions)
    {
        var original = AccessTools.Method(typeof(GameObject), "SetActive");
        var replacement = AccessTools.Method(typeof(StartupDiagnostics), "SetMenuObjectActive");
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(original))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
            }
            yield return instruction;
        }
    }

    static void SetMenuObjectActive(GameObject obj, bool enabled)
    {
        if (active == null || active.finished) { obj.SetActive(enabled); return; }
        long start = Stopwatch.GetTimestamp();
        string objectName = obj.name;
        obj.SetActive(enabled);
        active.Record("menu.setActive", new { name = objectName, enabled,
            milliseconds = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency });
    }

    void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!finished) Record("scene.loaded", new { scene = scene.name, mode = mode.ToString() });
    }

    public void Update()
    {
        if (disposed || harmony == null) return;
        if (finished)
        {
            if (!unpatched)
            {
                harmony.UnpatchSelf();
                SceneManager.sceneLoaded -= SceneLoaded;
                unpatched = true;
            }
            return;
        }
        // Deferred to Update, so changing scenes does not destroy LogoScene during its Awake.
        if (queuedSkip)
        {
            queuedSkip = false;
            Record("logos.skip", null);
            SceneManager.LoadScene("preloader"); // Same destination as the game's LogoScene.OnFinished.
        }
        if (clock.Elapsed.TotalSeconds > 120) { Finish("timeout"); return; }
        if (!profiling || Time.realtimeSinceStartup < nextSample || MainGame.me == null) return;
        nextSample = Time.realtimeSinceStartup + 0.5f;
        try
        {
            var helper = SmartResourceHelper.me;
            int queue = helper.queue.Count;
            var loading = loadingField == null ? null : loadingField.GetValue(helper) as IDictionary;
            int count = loading == null ? -1 : loading.Count;
            if (queue == lastQueue && count == lastLoading) return;
            lastQueue = queue; lastLoading = count;
            Record("resources.queue", new { pending = queue, loading = count, parallel = helper.max_simultaneous_loading_files });
        }
        catch (Exception ex) { Record("sample.error", ex.Message); }
    }

    void Finish(string reason)
    {
        if (finished) return;
        RestorePriority();
        Record("boot.finished", new { reason, processMilliseconds = processAge + clock.Elapsed.TotalMilliseconds });
        finished = true;
        log("Startup " + reason + ": " + (processAge + clock.Elapsed.TotalMilliseconds).ToString("F0") + " ms since process start; logos=" + skipLogos + ", boost=" + fasterLoading);
    }

    void RestorePriority()
    {
        if (!boosted) return;
        Application.backgroundLoadingPriority = originalPriority;
        boosted = false;
        Record("loading.priority.restored", originalPriority.ToString());
    }

    void Record(string stage, object detail)
    {
        if (!profiling || tracePath == null || traceBytes == DiagnosticFiles.Limit) return;
        try
        {
            var line = JsonConvert.SerializeObject(new { stage, milliseconds = clock.Elapsed.TotalMilliseconds,
                processMilliseconds = processAge + clock.Elapsed.TotalMilliseconds, utc = DateTime.UtcNow.ToString("o"), detail }) + Environment.NewLine;
            int size = System.Text.Encoding.UTF8.GetByteCount(line);
            if (size > DiagnosticFiles.Limit - traceBytes) return;
            traceBytes += size;
            File.AppendAllText(tracePath, line);
        }
        catch (Exception) { traceBytes = DiagnosticFiles.Limit; log("Startup trace disabled after a write failure."); }
    }

    public void Dispose()
    {
        if (disposed || harmony == null) return;
        RestorePriority();
        disposed = true;
        SceneManager.sceneLoaded -= SceneLoaded;
        harmony.UnpatchSelf();
        if (active == this) active = null;
    }
}
