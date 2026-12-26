using System;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

public sealed class InventoryCount
{
    public string item;
    public int? ingredientIndex;
    public bool output;
    public int count;
}

public sealed class StorageName
{
    public string id, contains, name;
    public bool empty;
}

public sealed class CaptureFixture
{
    public InventoryCount[] inventory;
    public StorageName[] storageNames;
    public string[] openedStorages;
    public string markedNpc;
    public bool? hudVisible;
    public int? crafted;
    public bool hideGoal;
}

public sealed class CaptureExpectation
{
    public string markedNpc, query, resultNpc;
    public bool? marked;
}

public sealed class CaptureStep
{
    public string action, npc, query;
    public int ingredientIndex, sourceIndex;
    public CaptureExpectation expect;
}

public sealed class CaptureCase
{
    public string id, screen, language;
    public int percent, dayOffset, weekday = -1, quantity = 10;
    public string location, phase, item, filter, questId, storage, expandItem, npc;
    public string query = "";
    public bool expandFinder, expandDialogue, showHud, hideWindow, worldLabels, pinDraft, markStorage;
    public float scroll, windowWidth = 740, windowHeight = 620;
    public string goalMode, compare, buildZone, experiment;
    public string agentOrder, agentRecipe, agentStopAfter, agentStoreBefore;
    public int agentReserve;
    public Dictionary<string, int> agentExpect;
    public bool markStation;
    public bool pinGoal, opaqueHud;
    public CaptureFixture fixture;
    public CaptureStep[] steps;
}

public interface INotebookCapture
{
    void Refresh();
    bool Ready(string language);
    void Open(CaptureCase scenario);
    bool Painted(CaptureCase scenario);
    bool HoverCrop(string item);
    Rect Bounds { get; }
    string Scope { get; }
    object ViewState();
    object[] Checks();
    bool Advance(bool baseline);
    void Step(CaptureStep step);
    void VerifyButton(string action, bool clicked);
    void Restore();
}

[BepInPlugin("local.keeper.capture", "Keeper Assistant capture runner", "1.0")]
public sealed class CapturePlugin : BaseUnityPlugin
{
    sealed class Pass
    {
        public string name { get; set; }
        public string revision { get; set; }
        public string sha256 { get; set; }
        public string driver { get; set; }
    }
    sealed class Job
    {
        public bool embedded { get; set; }
        public int width { get; set; }
        public int height { get; set; }
        public int probes { get; set; }
        public bool scan { get; set; }
        public string output { get; set; }
        public Pass[] passes { get; set; }
        public CaptureCase[] cases { get; set; }
    }
    static int width, height;
    OrderChestSetup orderChest;
    static string fixture;
    readonly Dictionary<string, Assembly> drivers = new Dictionary<string, Assembly>();
    Job job;
    string phase;
    Vector2 slotOrigin;
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    void Awake()
    {
        string path = Environment.GetEnvironmentVariable("KEEPER_CAPTURE_JOB");
        if (string.IsNullOrEmpty(path) || !string.Equals(Path.GetFullPath(path), Path.Combine(Paths.GameRootPath, "capture-job.json"), StringComparison.OrdinalIgnoreCase)) return;
        job = JsonConvert.DeserializeObject<Job>(File.ReadAllText(path));
        width = job.width;
        height = job.height;
        fixture = Path.Combine(Paths.GameRootPath, "fixture") + Path.DirectorySeparatorChar;
        if (!File.Exists(Path.Combine(fixture, "25.dat"))) throw new FileNotFoundException("Missing QA save");
        // Mute the QA player only. Keep the audio timeline running for game callbacks.
        AudioListener.volume = 0f;
        Logger.LogInfo("QA audio listener volume: " + AudioListener.volume);
        var harmony = new Harmony("local.keeper.capture");
        harmony.Patch(AccessTools.Method(typeof(GameSettings), "ApplyScreenMode"),
            prefix: new HarmonyMethod(typeof(CapturePlugin), "UseWindow"));
        harmony.Patch(AccessTools.Method(typeof(PlatformSpecific), "GetSaveFolder"),
            prefix: new HarmonyMethod(typeof(CapturePlugin), "UseFixture"));
        TextAudit.Install(harmony);
        ButtonProbe.Install(harmony);
        // Hidden windows have no physical cursor. Supply a real native cell only
        // while a hover scenario runs, without changing focus in the user's game.
        harmony.Patch(AccessTools.PropertyGetter(typeof(UICamera), "hoveredObject"),
            postfix: new HarmonyMethod(typeof(CapturePlugin), "ReadHover"));
        Application.runInBackground = true;
        StartCoroutine(Supervise());
    }

    void LateUpdate()
    {
        if (job != null && AudioListener.volume != 0f) AudioListener.volume = 0f;
    }

    public static GameObject HoverTarget;
    static void ReadHover(ref GameObject __result)
    {
        if (HoverTarget != null) __result = HoverTarget;
    }

    static void UseWindow(GameSettings __instance)
    {
        __instance.screen_mode = (int)GameSettings.ScreenMode.Windowed;
        // The software sprite follows the desktop pointer even in hidden players.
        // Mode zero asks the game for the system pointer, excluded from GPU readback.
        __instance.cursor_mode = 0;
        // The game's startup list on Retina excludes taller custom modes. Resize
        // the offscreen Unity surface only after loading the isolated slot.
        bool retina = Application.platform == RuntimePlatform.OSXPlayer && height > 1200;
        __instance.res_x = retina ? 1920 : width;
        __instance.res_y = retina ? 1200 : height;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WindowBounds { public int left, top, right, bottom; }
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out WindowBounds bounds);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out WindowBounds bounds);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    delegate bool WindowVisitor(IntPtr window, IntPtr argument);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread, WindowVisitor visit, IntPtr argument);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int capacity);

    static void FitClient()
    {
        // A hidden Unity window has no Process.MainWindowHandle.
        EnumThreadWindows(GetCurrentThreadId(), delegate(IntPtr handle, IntPtr unused)
        {
            var name = new System.Text.StringBuilder(80);
            GetClassName(handle, name, name.Capacity);
            if (name.ToString() != "UnityWndClass") return true;
            WindowBounds client, outer;
            if (!GetClientRect(handle, out client) || !GetWindowRect(handle, out outer)) return true;
            SetWindowPos(handle, IntPtr.Zero, 0, 0, width + outer.right - outer.left - client.right,
                height + outer.bottom - outer.top - client.bottom, 0x0016);
            return false;
        }, IntPtr.Zero);
    }

    static bool UseFixture(ref string __result) { __result = fixture; return false; }

    IEnumerator Supervise()
    {
        var run = Run();
        while (true)
        {
            object wait;
            try
            {
                if (!run.MoveNext()) break;
                wait = run.Current;
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(job.output, "failure.txt"), phase + Environment.NewLine + ex);
                break;
            }
            yield return wait;
        }
        Application.Quit();
    }

    void Begin(string name)
    {
        phase = name;
        Logger.LogInfo(name);
    }

    static void CheckDeadline(float start, float seconds = 45f)
    {
        if (Time.realtimeSinceStartup - start > seconds) throw new TimeoutException("Timed out waiting for game state");
    }

    IEnumerator Run()
    {
        // A cold Rosetta launch and loading the world have independent deadlines.
        float timeout = Application.platform == RuntimePlatform.OSXPlayer ? 100f : 45f;
        Begin("Wait for main menu");
        float start = Time.realtimeSinceStartup;
        while (GUIElements.me == null || GUIElements.me.main_menu == null || !GUIElements.me.main_menu.is_shown || Preloader.is_shown)
        { CheckDeadline(start, timeout); yield return null; }
        if (!Path.GetFullPath(PlatformSpecific.GetSaveFolder()).Equals(fixture, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Save folder was not isolated");
        Begin("Open QA slot 25");
        start = Time.realtimeSinceStartup;
        GUIElements.me.main_menu.OnPressedContinue();
        var slot = SaveSlotData.FromJSON(File.ReadAllText(Path.Combine(fixture, "25.info")));
        slot.filename_no_extension = "25";
        GUIElements.me.saves.OnSelectSlotPressed(slot);
        while (!MainGame.game_started || MainGame.game_starting || MainGame.me.player == null || LoadingGUI.is_shown)
        { CheckDeadline(start, timeout); yield return null; }
        if (MainGame.me.save_slot.filename_no_extension != "25") throw new InvalidOperationException("Unexpected save slot");
        if (job.cases.Length == 1 && job.cases[0].agentOrder != null)
            AgentOrderCapture.Install(job.passes.Length);
        // Freeze the world while Update, OnGUI and the real-time collector continue.
        Screen.SetResolution(width, height, false);
        Begin("Size capture window " + Screen.width + "x" + Screen.height + " -> " + width + "x" + height);
        float resizeStarted = Time.realtimeSinceStartup;
        while (Screen.width != width || Screen.height != height)
        {
            CheckDeadline(resizeStarted);
            if (Application.platform == RuntimePlatform.WindowsPlayer) FitClient();
            yield return null;
        }
        Time.timeScale = 0;
        if (job.cases.Length == 1 && job.cases[0].agentStoreBefore != null)
        {
            AgentOrderCapture.Install(job.passes.Length);
            orderChest = new OrderChestSetup(job.cases[0], job.output);
            var move = orderChest.Store();
            while (move.MoveNext()) yield return move.Current;
        }
        slotOrigin = MainGame.me.player.pos;
        var loader = Chainloader.PluginInfos["local.keeper.loader"].Instance;
        string root = Path.Combine(Paths.BepInExRootPath, "KeeperAssistant");
        while (true)
        {
            var batch = CaptureBatch(loader, root);
            while (batch.MoveNext()) yield return batch.Current;
            File.WriteAllText(Path.Combine(job.output, "complete.txt"), "OK");
            if (Environment.GetEnvironmentVariable("KEEPER_CAPTURE_WATCH") != "1") yield break;
            string request = Path.Combine(Paths.GameRootPath, "next-job.json");
            while (!File.Exists(request))
            {
                if (File.Exists(Path.Combine(Paths.GameRootPath, "stop"))) yield break;
                yield return new WaitForSecondsRealtime(.1f);
            }
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    job = JsonConvert.DeserializeObject<Job>(File.ReadAllText(request));
                    File.Delete(request);
                    break;
                }
                catch (IOException) { if (attempt >= 5) throw; }
                yield return new WaitForSecondsRealtime(.05f);
            }
        }
    }

    IEnumerator CaptureBatch(BaseUnityPlugin loader, string root)
    {
        // Compare every pass before moving again. TeleportWithFade briefly unpauses the
        // world. An NPC may leave between repeats even within the same day and phase.
        var elapsed = new Dictionary<string, float>();
        for (int first = 0; first < job.cases.Length; )
        {
            int end = first + 1;
            while (end < job.cases.Length && job.cases[end].weekday == job.cases[first].weekday &&
                job.cases[end].phase == job.cases[first].phase &&
                (job.passes.Length == 1 || job.cases[end].location == null ||
                    job.cases[end].location == job.cases[first].location)) end++;
            var stage = CaptureStage(loader, root, first, end, elapsed);
            while (stage.MoveNext()) yield return stage.Current;
            first = end;
        }
    }

    IEnumerator CaptureStage(BaseUnityPlugin loader, string root, int first, int end, Dictionary<string, float> elapsed)
    {
        Vector2 origin = first == 0 ? slotOrigin : MainGame.me.player.pos;
        Vector2? arrival = null;
        foreach (var pass in job.passes)
        {
            Begin("Activate " + pass.name);
            string marker = Path.Combine(root, "current.txt");
            if (job.embedded)
            {
                if (File.Exists(marker) || Directory.Exists(Path.Combine(root, "runtime")))
                    throw new InvalidOperationException("Development files present in release test");
            }
            else
            {
                File.WriteAllText(marker + ".next", pass.revision + " " + pass.sha256);
                File.Replace(marker + ".next", marker, null);
            }
            object entry;
            float start = Time.realtimeSinceStartup;
            while (true)
            {
                var current = loader.GetType().GetField("current", Fields).GetValue(loader);
                if (current != null && (string)current.GetType().GetField("sha256").GetValue(current) == pass.sha256)
                {
                    entry = current.GetType().GetField("instance").GetValue(current);
                    break;
                }
                CheckDeadline(start);
                yield return null;
            }
            if (job.scan)
            {
                Begin("Scan NPC schedule");
                var scan = WorldClock.Run(job.output, entry.GetType().Assembly, -1, null);
                while (scan.MoveNext()) yield return scan.Current;
                yield break;
            }
            Assembly assembly;
            if (!drivers.TryGetValue(pass.driver, out assembly))
                drivers.Add(pass.driver, assembly = Assembly.Load(File.ReadAllBytes(Path.Combine(root, pass.driver))));
            var driver = (INotebookCapture)Activator.CreateInstance(assembly.GetType("NotebookCapture", true), entry);
            var trace = entry.GetType().Assembly.GetType("KeeperQaTrace");
            var hits = trace == null ? null : trace.GetField("Hits");
            var directory = Directory.CreateDirectory(Path.Combine(job.output, pass.name)).FullName;
            string journal = Path.Combine(directory, "frames.jsonl");
            if (first == 0)
            {
                File.WriteAllText(journal, "");
                elapsed[pass.name] = 0f;
            }
            for (int i = first; i < end; i++)
            {
                var scenario = job.cases[i];
                Begin(pass.name + "/" + scenario.id);
                var close = WorldLocation.Move(null);
                while (close.MoveNext()) yield return close.Current;
                if (i == first && pass == job.passes[0] && (scenario.weekday >= 0 || !string.IsNullOrEmpty(scenario.phase)))
                {
                    var clock = WorldClock.Run(directory, null, scenario.weekday, scenario.phase);
                    while (clock.MoveNext()) yield return clock.Current;
                }
                // The previous pass (or watch iteration) may have ended in a different zone.
                bool restorePosition = i == first && scenario.location == null &&
                    Vector2.Distance(MainGame.me.player.pos, origin) >= 4f;
                if (scenario.location != null || restorePosition)
                {
                    // Collision can push the player away from the requested point (e.g. at the garden).
                    // Reuse the actual arrival for this location in all comparison passes.
                    var destination = restorePosition ? (Vector2?)origin : arrival;
                    var move = WorldLocation.Move(scenario.location, destination);
                    while (move.MoveNext()) yield return move.Current;
                    if (job.passes.Length > 1 && scenario.location != null && !arrival.HasValue)
                        arrival = MainGame.me.player.pos;
                }
                float since = Time.realtimeSinceStartup;
                bool languageChanged = GameSettings.GetCurrentLanguage() != scenario.language;
                if (languageChanged)
                {
                    GameSettings.me.language = scenario.language;
                    GameSettings.me.ApplyLanguageChange();
                    MainGame.me.player_component.UpdateZone();
                }
                if (languageChanged || restorePosition || scenario.location != null || scenario.weekday >= 0 || scenario.phase != null)
                {
                    driver.Refresh();
                    yield return null;
                }
                while (!driver.Ready(scenario.language)) { CheckDeadline(since); yield return null; }
                // Only collect the Unity thread during this scenario's actions and drawing.
                // Exclude loading the world, language switch, teleport and driver cleanup.
                bool[] seen = hits == null ? null : new bool[job.probes];
                if (seen != null) hits.SetValue(null, seen);
                driver.Open(scenario);
                if (scenario.screen == "native-map" || scenario.screen == "native-chest")
                {
                    var native = WorldLocation.Open(entry, scenario.screen, scenario.item, scenario.npc);
                    while (native.MoveNext()) yield return native.Current;
                }
                // Some sprites queue atlas readback on their first IMGUI pass.
                object textAudit = null;
                int settled = 0, step = 0;
                while (settled < 2)
                {
                    if (scenario.screen == "world-crop")
                    {
                        // Select a real projected bed after the inspector's Update and before OnGUI.
                        yield return null;
                        CheckDeadline(since);
                        if (!driver.HoverCrop(scenario.item)) { settled = 0; continue; }
                    }
                    if (settled == 1 && driver.Scope != "screen")
                        TextAudit.Begin(driver.Bounds, driver.Scope == "window" && scenario.experiment != "about" && scenario.experiment != "report"
                            ? scenario.percent * .48f : driver.Bounds.height);
                    yield return new WaitForEndOfFrame();
                    textAudit = TextAudit.Finish();
                    CheckDeadline(since);
                    settled = driver.Painted(scenario) ? settled + 1 : 0;
                    if (settled >= 2 && scenario.experiment != null && driver.Advance(pass.name == "before"))
                    {
                        settled = 0;
                        continue;
                    }
                    if (settled >= 2 && scenario.steps != null && step < scenario.steps.Length)
                    {
                        var action = scenario.steps[step++];
                        driver.Step(action);
                        if (ButtonProbe.Pending)
                        {
                            // Activate the control and allow a frame for the deferred command.
                            yield return new WaitForEndOfFrame();
                            bool clicked = ButtonProbe.Finish();
                            yield return new WaitForEndOfFrame();
                            driver.VerifyButton(action.action, clicked);
                        }
                        settled = 0;
                    }
                }
                if (seen != null)
                {
                    hits.SetValue(null, null);
                    var methods = new List<int>();
                    for (int j = 0; j < seen.Length; j++) if (seen[j]) methods.Add(j);
                    File.AppendAllText(Path.Combine(directory, "coverage.jsonl"),
                        JsonConvert.SerializeObject(new { scenario.id, methods }) + "\n");
                }
                var rect = driver.Bounds;
                var texture = ScreenCapture.CaptureScreenshotAsTexture();
                try
                {
                    if (texture.width != width || texture.height != height)
                        throw new InvalidDataException("Unexpected render size " + texture.width + "x" + texture.height);
                    string png = Path.Combine(directory, scenario.id + ".png");
                    File.WriteAllBytes(png + ".tmp", texture.EncodeToPNG());
                    if (File.Exists(png)) File.Replace(png + ".tmp", png, null);
                    else File.Move(png + ".tmp", png);
                    var record = new { scenario.id, scenario.screen, scenario.percent, scenario.language, pass.revision, pass.sha256,
                        x = Mathf.RoundToInt(rect.x), y = Mathf.RoundToInt(rect.y), width = Mathf.RoundToInt(rect.width),
                        height = Mathf.RoundToInt(rect.height), day = MainGame.me.save.day, weekday = MainGame.me.save.day_of_week,
                        phase = TimeOfDay.me.time_of_day_enum.ToString(), zone = MainGame.me.player.GetMyWorldZoneId(),
                        scope = driver.Scope, view = driver.ViewState(), checks = driver.Checks(), textAudit,
                        k = TimeOfDay.me.GetTimeK(), elapsed = elapsed[pass.name] + Time.realtimeSinceStartup - start };
                    File.AppendAllText(journal, JsonConvert.SerializeObject(record) + "\n");
                }
                finally { Destroy(texture); }
                try
                {
                    if (scenario.agentOrder != null)
                    {
                        Begin("Exercise Assistant order " + scenario.id);
                        var order = new AgentOrderCapture(driver, scenario, directory, orderChest).Run();
                        while (order.MoveNext()) yield return order.Current;
                    }
                }
                finally { driver.Restore(); }
            }
            elapsed[pass.name] += Time.realtimeSinceStartup - start;
            var cleanup = WorldLocation.Move(null);
            while (cleanup.MoveNext()) yield return cleanup.Current;
        }
    }
}
