using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

// A disposable, non-activating player. The driver selects the page and fills text fields.
// All order transitions must come from enabled buttons inside the notebook viewport.
sealed class AgentOrderCapture
{
    readonly INotebookCapture driver;
    readonly CaptureCase scenario;
    readonly string prefix;
    readonly object client, panel;
    readonly Dictionary<string, int> initial = new Dictionary<string, int>();
    readonly Vector2 origin;
    readonly int wallet;
    readonly bool ru;
    readonly OrderChestSetup chest;
    static readonly WaitForEndOfFrame Frame = new WaitForEndOfFrame();

    public static void Install(int passes)
    {
        if (passes != 1 || Application.platform != RuntimePlatform.OSXPlayer ||
            Environment.GetEnvironmentVariable("KEEPER_CAPTURE_WATCH") != "0" ||
            !Chainloader.PluginInfos.ContainsKey("local.keeper.agent"))
            throw new InvalidOperationException("Agent orders require the macOS single-run sandbox");
    }

    static int Copper { get { return Mathf.RoundToInt(MainGame.me.player.data.money * 100f); } }
    static int Count(string item) { return MainGame.me.player.data.GetTotalCount(item, false); }
    static object Read(object target, string field) { return AccessTools.Field(target.GetType(), field).GetValue(target); }

    public AgentOrderCapture(INotebookCapture driver, CaptureCase scenario, string directory, OrderChestSetup chest)
    {
        this.chest = chest;
        this.driver = driver;
        this.scenario = scenario;
        prefix = Path.Combine(directory, scenario.id + "-");
        ru = scenario.language == "ru";
        client = Read(Read(driver, "context"), "AgentCraft");
        panel = Read(driver, "recipes");
        origin = MainGame.me.player.pos;
        wallet = Copper;
        initial[scenario.item] = Count(scenario.item);
        if (scenario.agentExpect != null)
            foreach (string item in scenario.agentExpect.Keys) initial[item] = Count(item);
    }

    JObject Status()
    {
        var status = AccessTools.Property(client.GetType(), "Status").GetValue(client, null);
        return status == null ? new JObject() : JObject.FromObject(status);
    }

    void Record(string phase, bool png)
    {
        var pos = MainGame.me.player.pos;
        var bag = new Dictionary<string, int>();
        foreach (var item in initial.Keys) bag[item] = Count(item);
        var row = new { phase, frame = Time.frameCount, seconds = Time.realtimeSinceStartup,
            pos.x, pos.y, copper = Copper, bag, order = Status(), focus = Application.isFocused };
        File.AppendAllText(prefix + "order.jsonl", JsonConvert.SerializeObject(row) + "\n");
        if (!png) return;
        var tex = ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(prefix + phase + ".png", tex.EncodeToPNG()); }
        finally { UnityEngine.Object.Destroy(tex); }
    }

    IEnumerator Press(string russian, string english)
    {
        string label = ru ? russian : english;
        ButtonProbe.Begin(label, driver.Bounds);
        yield return Frame;
        if (!ButtonProbe.Finish())
        {
            Record("missed", true);
            throw new InvalidOperationException("No enabled button in view: " + label);
        }
        yield return Frame;
        yield return Frame;
        Record("button " + label, false);
    }

    static bool PastHalfway(string message)
    {
        int end = message == null ? -1 : message.IndexOf('%');
        if (end < 1) return false;
        int start = end;
        while (start > 0 && char.IsDigit(message[start - 1])) start--;
        int percent;
        return int.TryParse(message.Substring(start, end - start), out percent) && percent >= 50 && percent < 100;
    }

    void CheckPreview()
    {
        if (Vector2.Distance(origin, MainGame.me.player.pos) > .1f || Copper != wallet)
            throw new InvalidOperationException("Preview moved or spent money");
        foreach (var item in initial)
            if (Count(item.Key) != item.Value) throw new InvalidOperationException("Preview changed " + item.Key);
    }

    static bool HasDebit(JObject result, string item, int count)
    {
        var records = result["receipts"] as JArray;
        if (records == null) return false;
        long total = 0;
        foreach (var row in records)
        {
            string kind = (string)row["kind"];
            if ((kind == "fuel" || kind == "used" || kind == "paid") && (string)row["item"] == item)
                total += (long)row["count"];
        }
        return total == count;
    }

    public IEnumerator Run(bool fastWaits = false)
    {
        var start = Time.realtimeSinceStartup;
        while (Status()["status"] == null && Time.realtimeSinceStartup - start < 5f) yield return Frame;
        Record("entry", true);
        IEnumerator button = Press("Заказать", "Order");
        while (button.MoveNext()) yield return button.Current;
        if (!((bool)Read(panel, "agentDraft"))) throw new InvalidOperationException("No order draft");
        if (scenario.goalMode != "have")
        {
            button = Press("Изготовить ещё", "Craft more");
            while (button.MoveNext()) yield return button.Current;
        }
        AccessTools.Field(panel.GetType(), "pinDraftQuantity").SetValue(panel, scenario.quantity.ToString());
        if (scenario.agentReserve > 0)
        {
            button = Press("Оставить в запасе", "Keep in reserve");
            while (button.MoveNext()) yield return button.Current;
            AccessTools.Field(panel.GetType(), "agentReserveText").SetValue(panel, scenario.agentReserve.ToString());
        }
        yield return Frame;
        yield return Frame;
        Record("draft", true);
        button = Press("Посмотреть план", "Preview plan");
        while (button.MoveNext()) yield return button.Current;
        start = Time.realtimeSinceStartup;
        while ((string)Status()["status"] == "preparing" && Time.realtimeSinceStartup - start < 10) yield return Frame;
        yield return Frame;
        yield return Frame;
        // Check a live preview too, so a stopped clock cannot conceal movement.
        Time.timeScale = 1;
        yield return new WaitForSecondsRealtime(.6f);
        yield return Frame;
        Time.timeScale = 0;
        Record("plan", true);
        CheckPreview();
        var plan = Status();
        if ((string)plan["recipe"] != scenario.agentRecipe || (string)plan["item"] != scenario.item ||
            (int)plan["amount"] != scenario.quantity || (int)plan["reserve"] != scenario.agentReserve ||
            (bool)plan["craftMore"] != (scenario.goalMode != "have") ||
            (string)plan["status"] != (scenario.agentOrder == "refuse" ? "refused" : "ready"))
            throw new InvalidOperationException("Unexpected order preview: " + plan);
        if (scenario.agentOrder == "preview" || scenario.agentOrder == "refuse") yield break;
        try
        {
            Time.timeScale = 1;
            button = scenario.agentOrder == "prepare" ? Press("Только подготовить", "Prepare only")
                                                      : Press("Выполнить заказ", "Run order");
            while (button.MoveNext()) yield return button.Current;
            Record("running", true);
            bool cancel = scenario.agentOrder == "cancel";
            bool returnFromSearch = scenario.agentOrder == "reopen";
            if (returnFromSearch)
            {
                button = Press("‹  К поиску рецептов", "‹  Back to recipe search");
                while (button.MoveNext()) yield return button.Current;
                Record("search", true);
            }
            if (scenario.agentOrder == "resume" || cancel)
            {
                if (scenario.agentStopAfter != null)
                {
                    // Interrupt after the agreed input was taken, before the finished item appears.
                    string expense = scenario.agentStopAfter;
                    start = Time.realtimeSinceStartup;
                    while (Count(expense) == initial[expense] && Time.realtimeSinceStartup - start < 25f) yield return Frame;
                    if (Count(expense) == initial[expense]) throw new InvalidOperationException("No input submitted");
                    yield return new WaitForSecondsRealtime(.25f);
                    yield return Frame;
                    Record("debited", true);
                }
                button = Press("Стоп", "Stop");
                while (button.MoveNext()) yield return button.Current;
                Record("stopped", true);
                if ((string)Status()["status"] != "stopped" || !(bool)Status()["canResume"])
                    throw new InvalidOperationException("Expected a resumable stop");
                if (cancel)
                {
                    button = Press("Отменить заказ", "Cancel order");
                    while (button.MoveNext()) yield return button.Current;
                    if ((string)Status()["status"] != "stopped") throw new InvalidOperationException("Cancelled without confirmation");
                    Record("confirm", true);
                    button = Press("Подтвердить отмену", "Confirm cancellation");
                }
                else button = Press("Продолжить", "Resume");
                while (button.MoveNext()) yield return button.Current;
            }
            start = Time.realtimeSinceStartup;
            string last = null;
            bool working = false, cooking = false, preparing = false;
            float next = start;
            using (var speed = new OrderReplaySpeed(fastWaits, prefix + "timing.json"))
            {
                while (Time.realtimeSinceStartup - start < 165f)
                {
                    speed.BeforeFrame(last, scenario.agentRecipe, preparing, cooking);
                    yield return Frame;
                    speed.AfterFrame();
                    var state = Status();
                    string message = (string)state["message"];
                    if (chest != null && chest.ObserveWithdrawal()) Record("withdrawn", true);
                    if (!working && Vector2.Distance(MainGame.me.player.pos, origin) > 120)
                    {
                        working = true;
                        Record("approach", true);
                    }
                    if (!preparing && message != null && message.Contains("Работаю у станка"))
                    {
                        preparing = true;
                        Record("preparation", true);
                    }
                    if (!cooking && PastHalfway(message))
                    {
                        cooking = true;
                        Record("processing", true);
                    }
                    if (message != last || Time.realtimeSinceStartup >= next)
                    {
                        Record("progress", false);
                        last = message;
                        next = Time.realtimeSinceStartup + 2;
                    }
                    if ((string)state["status"] != "running") break;
                }
            }
            yield return new WaitForSecondsRealtime(.65f);
            yield return Frame;
            if (returnFromSearch)
            {
                Record("receipt", true);
                button = Press("К заказу ›", "Open order ›");
                while (button.MoveNext()) yield return button.Current;
            }
            Record("result", true);
            if (chest != null) chest.VerifyConsumed();
            var result = Status();
            if ((string)result["status"] != (cancel ? "cancelled" : "done") ||
                (string)result["id"] != (string)plan["id"] || Copper != wallet)
                throw new InvalidOperationException("Order did not finish as agreed: " + result);
            if (cancel && (((string)result["detail"] ?? "").Contains("Продолжить") ||
                ((string)result["detail"] ?? "").IndexOf("resume", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (bool)result["canResume"]))
                throw new InvalidOperationException("Cancelled order still offers resume");
            if (cancel && scenario.agentStopAfter != null && !HasDebit(result, scenario.agentStopAfter,
                    -scenario.agentExpect[scenario.agentStopAfter]))
                throw new InvalidOperationException("Cancelled order omitted the confirmed debit");
            foreach (var change in scenario.agentExpect)
                if (Count(change.Key) - initial[change.Key] != change.Value)
                    throw new InvalidOperationException("Unexpected change for " + change.Key);
            button = Press("Новый заказ", "New order");
            while (button.MoveNext()) yield return button.Current;
            if (!(bool)Read(panel, "agentDraft") || (bool)Read(panel, "agentCardOutcome") ||
                (string)Status()["id"] != (string)result["id"])
                throw new InvalidOperationException("New order must only open a draft");
            button = Press("К рецепту", "Back to recipe");
            while (button.MoveNext()) yield return button.Current;
            if ((bool)Read(panel, "agentDraft") || (bool)Read(panel, "agentCardOutcome"))
                throw new InvalidOperationException("Closing a draft restored the previous receipt");
            Record("closed", true);
        }
        finally { Time.timeScale = 0; }
    }
}
