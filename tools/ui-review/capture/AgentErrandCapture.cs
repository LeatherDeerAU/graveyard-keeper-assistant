using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

public sealed class AgentErrandLineCase
{
    public string item;
    public int amount, reserve;
}

public sealed class AgentErrandApproachCase
{
    public string kind, key;
    public long uid;
}

public sealed class AgentErrandCase
{
    public long source, destination;
    public AgentErrandLineCase[] lines;
    public string outcome, reason, save, interrupt;
    public bool repeat, allowCraft, allowMine;
    public AgentErrandApproachCase approach;
    public Dictionary<string, int> bag;
    public Dictionary<long, Dictionary<string, int>> chests;
}

// Set only the text fields and scroll position. Every order transition uses
// the enabled control drawn by the production Assistant inside the viewport.
sealed partial class AgentErrandCapture
{
    static readonly WaitForEndOfFrame Frame = new WaitForEndOfFrame();
    readonly INotebookCapture driver;
    readonly CaptureCase scenario;
    readonly AgentErrandCase errand;
    readonly object client, panel, session;
    readonly string prefix;
    readonly Dictionary<long, WorldGameObject> boxes = new Dictionary<long, WorldGameObject>();

    public AgentErrandCapture(INotebookCapture driver, CaptureCase scenario, string directory)
    {
        this.driver = driver;
        this.scenario = scenario;
        errand = scenario.agentErrand;
        prefix = Path.Combine(directory, scenario.id + "-");
        var context = Read(driver, "context");
        client = Read(context, "AgentCraft");
        session = Read(context, "Session");
        panel = Read(driver, "recipes");
        ButtonProbe.InstallNotebookRows(panel.GetType().Assembly);
        var uids = scenario.agentGarden == null ? errand.chests.Keys.ToArray() : new[] { scenario.agentGarden.destination };
        foreach (long uid in uids)
        {
            var matches = WorldMap.objs.Where(box => box != null && !box.is_removed && box.unique_id == uid &&
                box.obj_def != null && box.obj_def.interaction_type == ObjectDefinition.InteractionType.Chest).Take(2).ToArray();
            if (matches.Length != 1) throw new InvalidOperationException("Expected one live chest for UID " + uid);
            boxes.Add(uid, matches[0]);
        }
    }

    string T(string ru, string en) { return scenario.language == "ru" ? ru : en; }
    static FieldInfo Field(object value, string name) { return AccessTools.Field(value.GetType(), name); }
    static object Read(object value, string name) { return Field(value, name).GetValue(value); }
    static void Write(object value, string name, object next) { Field(value, name).SetValue(value, next); }
    static object Property(object value, string name) { return AccessTools.Property(value.GetType(), name).GetValue(value, null); }
    static int Copper { get { return Mathf.RoundToInt(MainGame.me.player.data.money * 100f); } }

    JObject Status()
    {
        object status = Property(client, "Status");
        return status == null ? new JObject() : JObject.FromObject(status);
    }

    static Dictionary<string, int> Count(WorldGameObject obj)
    {
        if (obj == null || obj.is_removed || obj.data == null || obj.data.inventory == null)
            throw new InvalidOperationException("Errand inventory is no longer available");
        return obj.data.inventory.Where(item => item != null && !item.is_bag && item.value > 0)
            .GroupBy(item => item.id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Sum(item => item.value));
    }

    Dictionary<long, Dictionary<string, int>> Stock()
    {
        var stock = boxes.ToDictionary(pair => pair.Key, pair => Count(pair.Value));
        stock.Add(0, Count(MainGame.me.player));
        return stock;
    }

    static int Balance(Dictionary<string, int> counts, string item)
    {
        int count;
        return counts.TryGetValue(item, out count) ? count : 0;
    }

    void CheckStock(Dictionary<long, Dictionary<string, int>> before, int wallet, bool shouldMove,
        Dictionary<string, long> mined = null)
    {
        if (Copper != wallet) throw new InvalidOperationException("Errand changed the wallet");
        var after = Stock();
        foreach (var location in before)
        {
            var expected = !shouldMove ? new Dictionary<string, int>() : location.Key == 0 ? errand.bag : errand.chests[location.Key];
            foreach (string item in location.Value.Keys.Union(after[location.Key].Keys).Union(expected.Keys))
            {
                int change = Balance(after[location.Key], item) - Balance(location.Value, item);
                long wanted = shouldMove ? Balance(expected, item) : 0;
                long gathered;
                if (shouldMove && location.Key == 0 && mined != null && mined.TryGetValue(item, out gathered))
                    wanted += gathered - NetChange(item);
                if (change != wanted)
                    throw new InvalidOperationException("Unexpected change at UID " + location.Key + " for " + item + ": " + change);
            }
        }
        if (shouldMove && errand.lines.Any(line => Balance(after[errand.source], line.item) < line.reserve ||
            Balance(after[errand.destination], line.item) < line.amount))
            throw new InvalidOperationException("The final inventories did not meet the agreed target and reserve");
    }

    void Record(string phase, bool png, object evidence = null)
    {
        var pos = MainGame.me.player.pos;
        var row = new { phase, frame = Time.frameCount, seconds = Time.realtimeSinceStartup, pos.x, pos.y,
            copper = Copper, energy = MainGame.me.player.energy, stock = Stock(), order = Status(), focus = Application.isFocused,
            screen = Read(panel, "errandPage").ToString(), source = Read(panel, "errandSource"),
            destination = Read(panel, "errandDestination"), evidence };
        File.AppendAllText(prefix + "order.jsonl", JsonConvert.SerializeObject(row) + "\n");
        if (!png) return;
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(prefix + phase + ".png", image.EncodeToPNG()); }
        finally { UnityEngine.Object.Destroy(image); }
    }

    IEnumerator Button(string label, bool findOnly = false, string controlScope = null)
    {
        // Respect the actual IMGUI clip. Search overlapping viewports for long drafts.
        var list = Property(session, "CurrentList");
        float original = (float)Read(list, "y");
        for (int attempt = 0; attempt < 8; attempt++)
        {
            if (attempt > 0)
            {
                Write(list, "y", (attempt - 1) * driver.Bounds.height * .6f);
                yield return Frame;
            }
            ButtonProbe.Begin(label, driver.Bounds, clipped: true, findOnly: findOnly, controlScope: controlScope);
            yield return Frame;
            if (!ButtonProbe.Finish()) continue;
            if (findOnly)
                throw new InvalidOperationException("Unexpected enabled button in view: " + label);
            yield return Frame;
            yield return Frame;
            Record("button " + label, false);
            yield break;
        }
        Write(list, "y", original);
        yield return Frame;
        if (findOnly) yield break;
        Record("missed", true, new { label });
        throw new InvalidOperationException("No enabled button in view: " + label);
    }

    IEnumerator ChooseChest(long uid, bool source)
    {
        var button = Button(source && errand.destination > 0
            ? T("Выбрать источник", "Choose source") : T("Выбрать ящик", "Choose chest"));
        while (button.MoveNext()) yield return button.Current;
        string label = (string)AccessTools.Method(panel.GetType(), "ErrandPlace").Invoke(panel, new object[] { uid });
        if (string.IsNullOrEmpty(label)) throw new InvalidOperationException("Chest UID is absent from the picker: " + uid);
        Write(panel, "errandSearch", label);
        if (uid == 0) TextAudit.Begin(driver.Bounds, driver.Bounds.height);
        yield return Frame;
        bool emptyWithBag = false;
        if (uid == 0)
        {
            TextAudit.Finish();
            emptyWithBag = TextAudit.HasLabel(T("Ничего не найдено", "Nothing found"));
        }
        Record(source ? "source" : "destination", true, new { uid, label, emptyWithBag });
        if (emptyWithBag) throw new InvalidOperationException("The bag picker reports an empty result while the exact bag filter is active");
        button = Button(label);
        while (button.MoveNext()) yield return button.Current;
        if ((long?)Read(panel, source ? "errandSource" : "errandDestination") != uid)
            throw new InvalidOperationException("Wrong chest UID selected for " + label);
    }

    IEnumerator FillDraft()
    {
        IEnumerator button;
        if (errand.destination != 0)
        {
            button = Button(T("Пополнить ящик", "Restock a chest"));
            while (button.MoveNext()) yield return button.Current;
        }
        var choose = ChooseChest(errand.source, true);
        while (choose.MoveNext()) yield return choose.Current;
        if (errand.destination != 0)
        {
            choose = ChooseChest(errand.destination, false);
            while (choose.MoveNext()) yield return choose.Current;
        }
        if (errand.approach != null)
        {
            var approach = ChooseApproach();
            while (approach.MoveNext()) yield return approach.Current;
        }
        for (int i = 1; i < errand.lines.Length; i++)
        {
            button = Button(T("Добавить предмет", "Add item"));
            while (button.MoveNext()) yield return button.Current;
            string title = (string)AccessTools.Method(panel.GetType(), "ItemTitle").Invoke(panel, new object[] { errand.lines[i].item });
            Write(panel, "errandSearch", title);
            yield return Frame;
            Record("pick-item-" + i, true, new { title, errand.lines[i].item });
            button = Button(title);
            while (button.MoveNext()) yield return button.Current;
        }
        var fields = (IList)Read(panel, "errandLines");
        if (fields.Count != errand.lines.Length) throw new InvalidOperationException("Unexpected errand line count");
        for (int i = 0; i < fields.Count; i++)
        {
            var line = errand.lines[i];
            if ((string)Read(fields[i], "Item") != line.item) throw new InvalidOperationException("Wrong errand item at line " + i);
            Write(fields[i], "Amount", line.amount.ToString(CultureInfo.InvariantCulture));
            Write(fields[i], "Reserve", line.reserve.ToString(CultureInfo.InvariantCulture));
        }
        Write(panel, "errandInputRequest", null);
        var dirty = Field(panel, "errandInputDirty");
        if (dirty != null) dirty.SetValue(panel, true);
        yield return Frame;
        yield return Frame;
    }

    IEnumerator ChooseApproach()
    {
        var target = errand.approach;
        var button = Button(T("Подойти после сбора", "Approach after collecting"));
        while (button.MoveNext()) yield return button.Current;
        var targets = Read(panel, "errandApproachTargets") as Array;
        var selected = targets == null ? null : targets.Cast<object>().SingleOrDefault(value => value != null &&
            (string)Property(value, "kind") == target.kind && (string)Property(value, "key") == target.key);
        if (selected == null)
        {
            Record("approach-unavailable", true, targets);
            throw new InvalidOperationException("The selected target is absent from the known approach list: " + target.key);
        }
        string title = (string)Property(selected, "name");
        string place = (string)Property(selected, "place");
        Write(panel, "errandSearch", (title + " " + place).Trim());
        yield return Frame;
        Record("approach-picker", true, new { target.uid, target.kind, target.key, title, place });
        button = Button(title);
        while (button.MoveNext()) yield return button.Current;
        if ((string)Read(panel, "errandApproachKind") != target.kind || (string)Read(panel, "errandApproachKey") != target.key)
            throw new InvalidOperationException("The approach chooser selected a different target");
    }

    IEnumerator SaveKit()
    {
        var button = Button(T("Сохранить комплект", "Save kit"));
        while (button.MoveNext()) yield return button.Current;
        Write(panel, "errandKitName", errand.save);
        yield return Frame;
        button = Button(T("Сохранить", "Save"));
        while (button.MoveNext()) yield return button.Current;
        string id = (string)Read(panel, "errandKitId");
        if (!(bool)Read(panel, "errandSaved") || string.IsNullOrEmpty(id))
            throw new InvalidOperationException("Errand kit was not saved");
        Record("kit-saved", true, new { id, name = errand.save });
        button = Button(T("Комплекты", "Kits"));
        while (button.MoveNext()) yield return button.Current;
        button = Button(errand.save);
        while (button.MoveNext()) yield return button.Current;
        if ((string)Read(panel, "errandKitId") != id) throw new InvalidOperationException("A different errand kit was loaded");
        Record("kit-loaded", true, new { id, name = errand.save });
    }

    int Planned
    {
        get
        {
            var target = errand.destination == 0 ? errand.bag : errand.chests[errand.destination];
            return errand.lines.Sum(line => target[line.item]);
        }
    }

    int Needed(Dictionary<string, int> target, string item)
    {
        return Math.Max(0, errand.lines.Single(line => line.item == item).amount - Balance(target, item));
    }

    void CheckPlan(JObject plan, string previous, string reason, bool allowCraft, bool allowMine,
        Dictionary<string, int> destinationBefore)
    {
        string id = (string)plan["id"];
        var lines = plan["lines"] as JArray;
        if (string.IsNullOrEmpty(id) || id == previous || (string)plan["recipe"] != "@errand" ||
            (long?)plan["source"] != errand.source || (long?)plan["destination"] != errand.destination ||
            lines == null || lines.Count != errand.lines.Length || ((bool?)plan["allowMine"] == true) != allowMine ||
            ((bool?)plan["allowCraft"] == true) != allowCraft)
            throw new InvalidOperationException("Unexpected errand plan: " + plan);
        if ((string)plan["approachKind"] != (errand.approach == null ? null : errand.approach.kind) ||
            (string)plan["approachKey"] != (errand.approach == null ? null : errand.approach.key))
            throw new InvalidOperationException("Unexpected follow-up approach: " + plan);
        for (int i = 0; i < lines.Count; i++)
        {
            var expected = errand.lines[i];
            if ((string)lines[i]["item"] != expected.item || (int?)lines[i]["amount"] != expected.amount ||
                (int?)lines[i]["reserve"] != expected.reserve)
                throw new InvalidOperationException("The plan changed errand line " + i + ": " + plan);
        }
        var amount = errand.outcome == "cancelled" ? errand.lines.Sum(line => Needed(destinationBefore, line.item)) : Planned;
        if ((string)plan["status"] != (reason == null ? "ready" : "refused") ||
            (string)plan["reason"] != reason || (bool?)plan["canExecute"] != (reason == null) ||
            (long?)plan["planned"] != (reason == null ? amount : 0))
            throw new InvalidOperationException("Unexpected errand review outcome: " + plan);
        if (reason != null) return;
        var rows = plan["rows"] as JArray;
        if (rows == null || rows.Count == 0 || rows.Any(row => !ValidPlanRow(row, allowCraft, allowMine)))
            throw new InvalidOperationException("Unexpected errand plan steps or chest UIDs: " + plan);
        if (errand.approach != null && ((string)rows.Last["kind"] != "approach" ||
            rows.Count(row => (string)row["kind"] == "approach") != 1))
            throw new InvalidOperationException("Expected exactly one approach after collecting: " + plan);
        CheckMovements(rows, errand.outcome == "cancelled" ? destinationBefore : null);
        if (allowCraft) CheckProduction(rows, receipt: false);
        if (allowMine) CheckMining(rows);
    }

    bool ValidPlanRow(JToken row, bool allowCraft, bool allowMine)
    {
        string kind = (string)row["kind"];
        if (kind == "approach") return errand.approach != null && (string)row["item"] == null && (int?)row["count"] == 0 &&
            !string.IsNullOrEmpty((string)row["place"]);
        if (!errand.lines.Any(line => line.item == (string)row["item"]) || ((int?)row["count"] ?? 0) <= 0) return false;
        if (kind == "take") return errand.source > 0 && (long?)row["chest"] == errand.source;
        if (kind == "store") return errand.destination > 0 && (long?)row["chest"] == errand.destination;
        if (kind == "mine" || kind == "gather") return allowMine && ((long?)row["chest"] ?? 0L) == 0L;
        return allowCraft && (kind == "auto" || kind == "manual" || kind == "unpack");
    }

    long NetChange(string item)
    {
        return errand.bag[item] + errand.chests.Values.Sum(balance => (long)balance[item]);
    }

    Dictionary<string, long> CheckMining(JArray rows)
    {
        if (rows == null) throw new InvalidOperationException("Missing mining records");
        var mined = rows.Where(row => (string)row["kind"] == "mine" || (string)row["kind"] == "gather")
            .GroupBy(row => (string)row["item"])
            .ToDictionary(group => group.Key, group => group.Sum(row => (long)row["count"]));
        var minimum = errand.lines.Where(line => NetChange(line.item) > 0).ToDictionary(line => line.item, line => NetChange(line.item));
        if (mined.Count != minimum.Count || minimum.Any(pair => !mined.ContainsKey(pair.Key) || mined[pair.Key] < pair.Value))
            throw new InvalidOperationException("The mining record did not show the agreed minimum yield: " + rows);
        return mined;
    }

    void CheckProduction(JArray rows, bool receipt)
    {
        var produced = new Dictionary<string, long>();
        foreach (var line in errand.lines)
            produced[line.item] = NetChange(line.item);
        var outcomes = rows.Where(row => (string)row["kind"] == "made" && receipt ||
            ((string)row["kind"] == "auto" || (string)row["kind"] == "manual" || (string)row["kind"] == "unpack") && !receipt);
        var actual = outcomes.GroupBy(row => (string)row["item"]).ToDictionary(g => g.Key, g => g.Sum(row => (long)row["count"]));
        var actualCosts = receipt ? rows.Where(row => (string)row["kind"] == "used" || (string)row["kind"] == "fuel") :
            outcomes.SelectMany(row => (JArray)row["materials"]);
        var spent = actualCosts.GroupBy(cost => (string)cost["item"]).ToDictionary(g => g.Key, g => g.Sum(cost => (long)cost["count"]));
        var expectedCosts = errand.bag.Where(pair => !produced.ContainsKey(pair.Key)).ToDictionary(pair => pair.Key, pair => -(long)pair.Value);
        if (!SameCounts(produced.Where(pair => pair.Value > 0), actual) || !SameCounts(expectedCosts, spent))
            throw new InvalidOperationException("Unexpected crafted items or material costs: " + rows);
    }

    static bool SameCounts(IEnumerable<KeyValuePair<string, long>> expected, Dictionary<string, long> actual)
    {
        return expected.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .SequenceEqual(actual.OrderBy(pair => pair.Key, StringComparer.Ordinal));
    }

    void CheckMovements(JArray rows, Dictionary<string, int> plannedDestination = null)
    {
        if (rows == null) throw new InvalidOperationException("Missing errand movement records");
        foreach (var location in boxes.Keys)
        {
            string kind = location == errand.source ? "take" : "store";
            foreach (var target in errand.chests[location])
            {
                long moved = rows.Where(row => (string)row["kind"] == kind && (string)row["item"] == target.Key)
                    .Sum(row => (long)row["count"]);
                int expected = plannedDestination == null ? Math.Abs(target.Value) : Needed(plannedDestination, target.Key);
                if (moved != expected)
                    throw new InvalidOperationException("Unexpected planned or confirmed movement at UID " + location + " for " + target.Key);
            }
        }
    }

    void CheckReceiptBalances(JArray receipts, string phase)
    {
        if (receipts == null) return;
        var evidence = ErrandStockAudit.CheckReceipts(receipts, Stock(), errand.lines.Select(line => line.item),
            errand.source, errand.destination);
        if (evidence.Length > 0) Record(phase + "-receipt-balances", false, evidence);
    }

    void CheckCompletedPlanBalances(JArray rows)
    {
        var evidence = ErrandStockAudit.CheckCompletedPlan(rows, Stock()[0], errand.allowMine);
        if (evidence.Length > 0) Record("plan-bag-balances", false, evidence);
    }

    void CheckApproach()
    {
        long uid = errand.approach.uid;
        var player = MainGame.me.player;
        var focused = player.components.interaction.nearest;
        bool blockingUI = GUIElements.me.IsAnyMassiveWindowOpened() || MainGame.me.build_mode_logics.IsBuilding() ||
            GUIElements.me.dialog != null && GUIElements.me.dialog.is_shown_and_top;
        long focusedUid = focused == null ? 0 : focused.unique_id;
        Record("approached", true, new { uid, focusedUid, blockingUI, obj = focused == null ? null : focused.obj_id });
        if (focusedUid != uid || blockingUI)
            throw new InvalidOperationException("Expected interaction focus for UID " + uid + " without opening native UI");
    }

    IEnumerator Preview(string previous, Dictionary<long, Dictionary<string, int>> before, int wallet, string reason, string phase,
        bool allowCraft = false, bool allowMine = false)
    {
        Vector2 position = MainGame.me.player.pos;
        var button = Button(T("Посмотреть план", "Preview plan"));
        while (button.MoveNext()) yield return button.Current;
        float limit = Time.realtimeSinceStartup + 15f;
        while (Time.realtimeSinceStartup < limit)
        {
            var status = Status();
            if ((string)status["id"] != previous && (string)status["status"] != "preparing") break;
            yield return Frame;
        }
        Time.timeScale = 1f;
        yield return new WaitForSecondsRealtime(.6f);
        Time.timeScale = 0f;
        yield return Frame;
        Record(phase, true);
        CheckPlan(Status(), previous, reason, allowCraft, allowMine, before[errand.destination]);
        CheckStock(before, wallet, false);
        if (Vector2.Distance(position, MainGame.me.player.pos) > .1f)
            throw new InvalidOperationException("Errand preview moved the player");
        if (reason == null) yield break;
        button = Button(T("Выполнить поручение", "Run errand"), findOnly: true);
        while (button.MoveNext()) yield return button.Current;
    }

    IEnumerator PauseOnDelivery(string id, Vector2 origin, Dictionary<long, Dictionary<string, int>> before, int wallet)
    {
        float deadline = Time.realtimeSinceStartup + 30f;
        while ((string)Status()["status"] == "running" && Vector2.Distance(origin, MainGame.me.player.pos) < 52f &&
            Time.realtimeSinceStartup < deadline) yield return Frame;
        var moving = Status();
        if ((string)moving["id"] != id || (string)moving["status"] != "running" ||
            Vector2.Distance(origin, MainGame.me.player.pos) < 52f)
            throw new InvalidOperationException("Delivery did not reach a moving state before the test stop: " + moving);
        CheckStock(before, wallet, false);
        Record("delivery-before-stop", true);
        var button = Button(T("Стоп", "Stop"));
        while (button.MoveNext()) yield return button.Current;
        var stopped = Status();
        if ((string)stopped["id"] != id || (string)stopped["status"] != "stopped" || (bool?)stopped["canResume"] != true)
            throw new InvalidOperationException("The delivery stop did not remain resumable: " + stopped);
        Vector2 stoppedAt = MainGame.me.player.pos;
        yield return new WaitForSecondsRealtime(.65f);
        yield return Frame;
        if (Vector2.Distance(stoppedAt, MainGame.me.player.pos) > 4f || (string)Status()["status"] != "stopped")
            throw new InvalidOperationException("The stopped delivery continued moving");
        CheckStock(before, wallet, false);
        Record("delivery-stopped", true);
        CheckReceiptBalances(stopped["receipts"] as JArray, "stopped");
        if (errand.interrupt == "cancel")
        {
            button = Button(T("Отменить поручение", "Cancel errand"));
            while (button.MoveNext()) yield return button.Current;
            if ((string)Status()["status"] != "stopped")
                throw new InvalidOperationException("The delivery was cancelled before confirmation");
            Record("delivery-confirm-cancel", true);
            button = Button(T("Подтвердить отмену", "Confirm cancellation"));
        }
        else button = Button(T("Продолжить", "Resume"));
        while (button.MoveNext()) yield return button.Current;
        Record(errand.interrupt == "cancel" ? "delivery-cancelled" : "delivery-resumed", true);
    }

    public IEnumerator Run()
    {
        float until = Time.realtimeSinceStartup + 8f;
        while ((bool?)Status()["errands"] != true && Time.realtimeSinceStartup < until) yield return Frame;
        if ((bool?)Status()["errands"] != true) throw new InvalidOperationException("Agent does not advertise errands");
        var before = Stock();
        int wallet = Copper;
        string previous = (string)Status()["id"];
        Record("entry", true);
        try
        {
            var button = Button(T("Доставить", "Deliver"));
            while (button.MoveNext()) yield return button.Current;
            var fill = FillDraft();
            while (fill.MoveNext()) yield return fill.Current;
            Record("draft", true);
            if (errand.save != null)
            {
                var save = SaveKit();
                while (save.MoveNext()) yield return save.Current;
            }
            if (errand.allowCraft || errand.allowMine)
            {
                string kind = errand.allowCraft ? "craft" : "mine";
                var permission = Preview(previous, before, wallet, "missing_item", kind + "-permission-required");
                while (permission.MoveNext()) yield return permission.Current;
                previous = (string)Status()["id"];
                button = Button(T("Выкл", "Off"), controlScope: errand.allowCraft ? "agent.errand.allowCraft" : "agent.errand.allowMine");
                while (button.MoveNext()) yield return button.Current;
                if ((bool)Read(panel, "errandAllowCraft") != errand.allowCraft || (bool)Read(panel, "errandAllowMine") != errand.allowMine)
                    throw new InvalidOperationException("Only the requested production permission should be enabled");
                Record(kind + "-permission", true);
            }
            var review = Preview(previous, before, wallet, errand.reason, errand.reason == null ? "plan" : "refused",
                errand.allowCraft, errand.allowMine);
            while (review.MoveNext()) yield return review.Current;
            if (errand.outcome != "refused")
            {
                var plan = Status();
                var id = (string)plan["id"];
                Vector2 origin = MainGame.me.player.pos;
                Time.timeScale = 1f;
                button = Button(T("Выполнить поручение", "Run errand"));
                while (button.MoveNext()) yield return button.Current;
                Record("running", true);
                if (errand.interrupt != null)
                {
                    var pause = PauseOnDelivery(id, origin, before, wallet);
                    while (pause.MoveNext()) yield return pause.Current;
                }
                until = Time.realtimeSinceStartup + 165f;
                string last = null;
                while (Time.realtimeSinceStartup < until)
                {
                    if (errand.approach != null && Planned == 0 && GUIElements.me.chest.is_shown_and_top)
                        throw new InvalidOperationException("A fully stocked approach opened a chest");
                    var status = Status();
                    if ((string)status["status"] != "running") break;
                    string message = (string)status["message"];
                    if (message != last)
                    {
                        Record("progress", false);
                        last = message;
                    }
                    yield return Frame;
                }
                yield return new WaitForSecondsRealtime(.65f);
                Time.timeScale = 0f;
                yield return Frame;
                var result = Status();
                Record("result", true);
                if ((string)result["status"] != errand.outcome || (string)result["id"] != id || (long?)result["produced"] != Planned ||
                    errand.interrupt == "cancel" && (bool?)result["canResume"] != false)
                    throw new InvalidOperationException("Errand failed to deliver the preview: " + result);
                var receipts = result["receipts"] as JArray;
                CheckMovements(receipts);
                CheckReceiptBalances(receipts, "result");
                if (errand.allowCraft) CheckProduction(receipts, receipt: true);
                CheckStock(before, wallet, errand.outcome == "done", errand.allowMine ? CheckMining(receipts) : null);
                if (errand.outcome == "done") CheckCompletedPlanBalances((JArray)plan["rows"]);
                if (errand.approach != null) CheckApproach();
                if (errand.repeat)
                {
                    float repeatEnergy = MainGame.me.player.energy;
                    button = Button(T("Изменить поручение", "Edit errand"));
                    while (button.MoveNext()) yield return button.Current;
                    var repeat = Preview(id, Stock(), wallet, "already_have", "repeat-zero");
                    while (repeat.MoveNext()) yield return repeat.Current;
                    if (errand.allowMine && Mathf.Abs(MainGame.me.player.energy - repeatEnergy) > .01f)
                        throw new InvalidOperationException("A fully stocked repeat changed the player's energy");
                }
            }
            button = scenario.screen == "stock-items" ? Button(T("‹  К запасам", "‹  Back to stock")) :
                Button(T("‹  К предмету", "‹  Back to item"));
            while (button.MoveNext()) yield return button.Current;
            Record("closed", true);
        }
        finally { Time.timeScale = 0f; ButtonProbe.Finish(); }
    }
}
