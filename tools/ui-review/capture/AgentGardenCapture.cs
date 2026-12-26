using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

public sealed class AgentGardenCase
{
    public long destination;
    public string outcome, reason;
}

sealed partial class AgentErrandCapture
{
    sealed class GardenBed
    {
        public long uid;
        public string id;
        public float quality;
    }

    static GardenBed[] GardenBeds()
    {
        var position = MainGame.me.player.pos;
        return WorldMap.objs.Where(plot => plot != null && plot.obj_def != null &&
                plot.unique_id > 0 && plot.obj_id.StartsWith("garden_", StringComparison.Ordinal) && !plot.is_removed &&
                !plot.is_dead && !plot.IsDisabled() && plot.GetParamInt("is_disabled") == 0 &&
                WorldZone.GetZoneOfObject(plot) != null && WorldZone.GetZoneOfObject(plot).id == "garden")
            .OrderBy(plot => (plot.pos - position).sqrMagnitude).ThenBy(plot => plot.unique_id)
            .Select(plot => new GardenBed { uid = plot.unique_id, id = plot.obj_id, quality = plot.GetParam("seed_qual") }).ToArray();
    }

    static bool Ripe(GardenBed bed) { return bed.id.EndsWith("_ready", StringComparison.Ordinal); }

    static string CropFamily(string item)
    {
        int grade = item.LastIndexOf(':');
        return grade >= 0 && grade == item.Length - 2 && item[grade + 1] >= '1' && item[grade + 1] <= '3'
            ? item.Substring(0, grade) : item;
    }

    static void CheckBedsUnchanged(IEnumerable<GardenBed> expected)
    {
        var current = GardenBeds().ToDictionary(bed => bed.uid);
        foreach (var bed in expected)
        {
            GardenBed plot;
            if (!current.TryGetValue(bed.uid, out plot) || bed.id != plot.id || !Mathf.Approximately(bed.quality, plot.quality))
                throw new InvalidOperationException("Unexpected change to garden bed UID " + bed.uid);
        }
    }

    static bool Replanted(GardenBed old, GardenBed current, string seed)
    {
        if (Ripe(current) || !Mathf.Approximately(old.quality, current.quality)) return false;
        return GameBalance.me.craft_data.Any(recipe =>
        {
            if (recipe == null || string.IsNullOrEmpty(recipe.id) || !recipe.id.Contains("_planting_") ||
                recipe.change_wgo != current.id || recipe.needs.Count != 1 || recipe.needs[0].id != seed ||
                string.IsNullOrEmpty(recipe.craft_after_finish)) return false;
            var growth = GameBalance.me.GetDataOrNull<CraftDefinition>(recipe.craft_after_finish);
            return growth != null && growth.change_wgo == old.id && growth.craft_in.Contains(current.id);
        });
    }

    IEnumerator SelectGardenChest(long uid)
    {
        var button = Button(T("Выбрать ящик", "Choose chest"));
        while (button.MoveNext()) yield return button.Current;
        string title = (string)AccessTools.Method(panel.GetType(), "ErrandPlace").Invoke(panel, new object[] { uid });
        if (string.IsNullOrEmpty(title)) throw new InvalidOperationException("Garden delivery chest is absent from the picker: " + uid);
        Write(panel, "errandSearch", title);
        yield return Frame;
        Record("garden-chest", true, new { uid, title });
        button = Button(title);
        while (button.MoveNext()) yield return button.Current;
        if ((long?)Read(panel, "gardenDestination") != uid)
            throw new InvalidOperationException("Wrong delivery chest selected for the garden");
    }

    static JArray VerifyGardenPlan(JObject plan, GardenBed[] ripe, AgentGardenCase garden, string previous)
    {
        var id = (string)plan["id"];
        bool ready = garden.outcome != "refused";
        if (string.IsNullOrEmpty(id) || id == previous || (string)plan["recipe"] != "@garden" ||
            (long?)plan["destination"] != garden.destination || (bool?)plan["canExecute"] != ready ||
            (string)plan["status"] != (ready ? "ready" : "refused") ||
            (string)plan["reason"] != (ready ? null : garden.reason) || (int?)plan["planned"] != ripe.Length)
            throw new InvalidOperationException("Unexpected garden preview: " + plan);
        var rows = plan["rows"] as JArray;
        if (!ready)
        {
            if (ripe.Length != 0 || rows != null && rows.Count != 0)
                throw new InvalidOperationException("The no-ripe-plots fixture contains ripe beds or planned work");
            return rows;
        }
        if (ripe.Length == 0 || rows == null || rows.Count != ripe.Length * 2 + 1 ||
            (string)rows.Last["kind"] != "gardenStore" || (long?)rows.Last["chest"] != garden.destination)
            throw new InvalidOperationException("The garden plan does not cover the observed beds and selected chest: " + plan);
        for (int i = 0; i < ripe.Length; i++)
        {
            var harvest = rows[2 * i];
            var sow = rows[2 * i + 1];
            if ((string)harvest["kind"] != "harvest" || (int?)harvest["count"] != 1 || string.IsNullOrEmpty((string)harvest["item"]) ||
                (string)sow["kind"] != "sow" || ((int?)sow["count"] ?? 0) <= 0 || string.IsNullOrEmpty((string)sow["item"]))
                throw new InvalidOperationException("Unexpected garden work for bed UID " + ripe[i].uid);
        }
        return rows;
    }

    void VerifyGardenResult(JObject result, JArray plan, GardenBed[] ripe, Dictionary<long, Dictionary<string, int>> before,
        int wallet, string id)
    {
        var garden = scenario.agentGarden;
        var planted = (int?)result["produced"] ?? -1;
        if (Copper != wallet || (string)result["id"] != id || (string)result["status"] != garden.outcome ||
            (string)result["reason"] != garden.reason || planted < 0 || planted > ripe.Length)
            throw new InvalidOperationException("Unexpected garden outcome or wallet change: " + result);
        var receipts = result["receipts"] as JArray;
        if (receipts == null) throw new InvalidOperationException("The garden result has no receipt");
        var beds = GardenBeds().ToDictionary(bed => bed.uid);
        for (int i = 0; i < planted; i++)
        {
            GardenBed bed;
            if (!beds.TryGetValue(ripe[i].uid, out bed) || !Replanted(ripe[i], bed, (string)plan[2 * i + 1]["item"]))
                throw new InvalidOperationException("The same crop was not replanted in UID " + ripe[i].uid);
        }
        var seedUse = Enumerable.Range(0, planted).Select(i => plan[2 * i + 1]).GroupBy(row => (string)row["item"])
            .ToDictionary(group => group.Key, group => group.Sum(row => (long)row["count"]));
        var used = receipts.Where(row => (string)row["kind"] == "used").GroupBy(row => (string)row["item"])
            .ToDictionary(group => group.Key, group => group.Sum(row => (long)row["count"]));
        if (!SameCounts(seedUse, used)) throw new InvalidOperationException("Garden sowing did not match the reviewed seed quantities");

        var after = Stock();
        var delivered = receipts.Where(row => (string)row["kind"] == "store").GroupBy(row => (string)row["item"])
            .ToDictionary(group => group.Key, group => group.Sum(row => (long)row["count"]));
        var chestBefore = before[garden.destination];
        var chestAfter = after[garden.destination];
        foreach (string item in chestBefore.Keys.Union(chestAfter.Keys).Union(delivered.Keys))
        {
            long count;
            delivered.TryGetValue(item, out count);
            if (Balance(chestAfter, item) - Balance(chestBefore, item) != count)
                throw new InvalidOperationException("The delivery receipt disagrees with chest UID " + garden.destination + " for " + item);
        }
        if (garden.outcome == "done")
        {
            var families = new HashSet<string>(Enumerable.Range(0, ripe.Length).Select(i => CropFamily((string)plan[2 * i]["item"])));
            if (planted != ripe.Length || delivered.Count == 0 || delivered.Any(pair => pair.Value <= 0 ||
                    !families.Contains(CropFamily(pair.Key)) || Balance(after[0], pair.Key) != Balance(before[0], pair.Key)))
                throw new InvalidOperationException("The observed harvest was not fully replanted and delivered");
            return;
        }
        if (planted == ripe.Length || delivered.Count != 0 || (bool?)result["canResume"] != true)
            throw new InvalidOperationException("Missing seeds must stop the garden before delivery");
        GardenBed waiting;
        if (!beds.TryGetValue(ripe[planted].uid, out waiting) || !(waiting.id == "garden_empty" || waiting.id == "garden_empty_stick"))
            throw new InvalidOperationException("Expected the harvested bed to wait for seeds");
        CheckBedsUnchanged(ripe.Skip(planted + 1));
        var needed = plan[2 * planted + 1];
        if (Balance(after[0], (string)needed["item"]) >= (int)needed["count"])
            throw new InvalidOperationException("The bag does not have the reported seed shortfall");
        string family = CropFamily((string)plan[2 * planted]["item"]);
        if (!after[0].Any(pair => CropFamily(pair.Key) == family && pair.Value > Balance(before[0], pair.Key)))
            throw new InvalidOperationException("The harvested crop was not retained while sowing was paused");
    }

    public IEnumerator RunGarden()
    {
        var garden = scenario.agentGarden;
        float until = Time.realtimeSinceStartup + 8f;
        while ((bool?)Status()["supportsGarden"] != true && Time.realtimeSinceStartup < until) yield return Frame;
        if ((bool?)Status()["supportsGarden"] != true) throw new InvalidOperationException("Agent does not advertise garden jobs");
        var before = Stock();
        var beds = GardenBeds();
        var ripe = beds.Where(Ripe).ToArray();
        int wallet = Copper;
        string previous = (string)Status()["id"];
        Vector2 position = MainGame.me.player.pos;
        Record("garden-entry", true, beds);
        try
        {
            var button = Button(T("Огород", "Garden"));
            while (button.MoveNext()) yield return button.Current;
            var chest = SelectGardenChest(garden.destination);
            while (chest.MoveNext()) yield return chest.Current;
            button = Button(T("Посмотреть план", "Preview plan"));
            while (button.MoveNext()) yield return button.Current;
            until = Time.realtimeSinceStartup + 15f;
            while (Time.realtimeSinceStartup < until)
            {
                var status = Status();
                if ((string)status["id"] != previous && (string)status["status"] != "preparing") break;
                yield return Frame;
            }
            Time.timeScale = 1f;
            yield return new WaitForSecondsRealtime(.6f);
            Time.timeScale = 0f;
            yield return Frame;
            var preview = Status();
            Record("garden-plan", true, ripe);
            var plan = VerifyGardenPlan(preview, ripe, garden, previous);
            CheckStock(before, wallet, false);
            CheckBedsUnchanged(beds);
            if (Vector2.Distance(position, MainGame.me.player.pos) > .1f)
                throw new InvalidOperationException("Garden preview moved the player");
            if (garden.outcome == "refused")
            {
                button = Button(T("Собрать и пересеять", "Harvest and resow"), findOnly: true);
                while (button.MoveNext()) yield return button.Current;
            }
            else
            {
                Time.timeScale = 1f;
                button = Button(T("Собрать и пересеять", "Harvest and resow"));
                while (button.MoveNext()) yield return button.Current;
                Record("garden-running", true);
                until = Time.realtimeSinceStartup + 165f;
                string last = null;
                while (Time.realtimeSinceStartup < until)
                {
                    var state = Status();
                    if ((string)state["status"] != "running") break;
                    string message = (string)state["message"];
                    if (message != last) { Record("garden-progress", false, GardenBeds()); last = message; }
                    yield return Frame;
                }
                yield return new WaitForSecondsRealtime(.65f);
                Time.timeScale = 0f;
                yield return Frame;
                Record(garden.outcome == "stopped" ? "garden-missing-seed" : "garden-result", true, GardenBeds());
                VerifyGardenResult(Status(), plan, ripe, before, wallet, (string)preview["id"]);
                if (garden.outcome == "stopped") yield break;
            }
            button = Button(T("‹  К поиску рецептов", "‹  Back to recipe search"));
            while (button.MoveNext()) yield return button.Current;
            Record("garden-closed", true);
        }
        finally { Time.timeScale = 0f; ButtonProbe.Finish(); }
    }
}
