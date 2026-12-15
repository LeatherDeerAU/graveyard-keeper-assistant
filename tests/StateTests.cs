using KeeperAssistantMod.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using G = KeeperPlanner.Goal;
using R = KeeperAssistantMod.Core.RecipeDefinition;
using P = KeeperAssistantMod.Core.ItemAmount;

public static class StateTests
{
    static int tests;
    static void Assert(bool condition, string name)
    {
        if (!condition)
            throw new Exception(name);
        tests++;
        Console.WriteLine("PASS " + name);
    }
    static G Goal(string item, int n = 1, string recipe = null)
    {
        return new G { item = item, quantity = n, recipe = recipe };
    }
    static KeeperPlanState.Document Doc(string address = null, int seed = 0)
    {
        return new KeeperPlanState.Document { saveAddressHash = address, slotLabel = "2", dungeonSeed = seed };
    }
    static R Recipe(string id, string item, string need)
    {
        return new R { id = id, name = id, unlocked = true, stationPresent = true, output = new List<P> { new P { id = item, name = item, count = 1 } }, needs = new List<P> { new P { id = need, name = need, count = 1 } } };
    }
    static void CheckUpgrade(string root)
    {
        var repo = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        while (repo != null && !File.Exists(Path.Combine(repo.FullName, "Sources.props"))) repo = repo.Parent;
        var fixtures = Path.Combine(repo.FullName, "tests", "fixtures");
        var snapshot = JsonConvert.DeserializeObject<GameSnapshot>(File.ReadAllText(Path.Combine(fixtures, "stock.json")));
        var inventory = new SnapshotInventory(snapshot);
        var storage = new KeeperPersistence(root);
        string address = new string('a', 64);
        KeeperPersistence.Write(storage.PlanPath(address), File.ReadAllText(Path.Combine(fixtures, "plan-0.4.json")));
        KeeperPersistence.Write(Path.Combine(root, "user-state", "settings.json"),
            File.ReadAllText(Path.Combine(fixtures, "settings-0.4.json")));
        var plan = storage.Load(address, "2", 42);
        var settings = storage.LoadSettings();
        Assert(storage.Error == null && plan.craftCounts.Count == 0 && !plan.storageMeta.byUniqueId["a"].opened,
            "0.4 defaults before the first edit");
        Assert(plan.goals.Single().quantity - inventory.WorldStock["wooden_plank"] == 4 &&
            inventory.Backpack["wooden_plank"] == 2, "one backpack and two occupied stores");
        plan.craftCounts["sample"] = 3;
        Assert(storage.Save(plan) && storage.SaveSettings(settings), "write upgraded plan and settings");
        var cold = new KeeperPersistence(root);
        var restored = cold.Load(address, "2", 42);
        var prefs = cold.LoadSettings();
        Assert(restored.goals.Single().item == "wooden_plank" && restored.favorites.Single() == "honey" &&
            restored.storageMeta.byUniqueId["a"].customName == "Planks" && restored.craftCounts["sample"] == 3 &&
            !prefs.worldStock && prefs.scalePercent == 150 && prefs.activeTab == 2, "0.4 data survives upgrade and restart");
    }
    public static int Main()
    {
        int n;
        foreach (string invalid in new[] { "1k", "", "0", "-1", "10000", "999999999999999", " 1", "1.0" })
            Assert(!KeeperPlanState.Quantity(invalid, out n), "reject quantity " + invalid);
        Assert(KeeperPlanState.Quantity("0010", out n) && n == 10, "quantity leading zeros");
        var imported = JObject.FromObject(Doc());
        imported["notes"] = JArray.Parse(@"[{""text"":""Клото""}]");
        imported["alchemyTrials"] = JArray.Parse(@"[{""day"":42,""results"":[""goo""]}]");
        var edited = KeeperPlanState.Copy(imported.ToObject<KeeperPlanState.Document>());
        edited.favorites.Add("bread");
        var saved = JObject.FromObject(edited);
        Assert(JToken.DeepEquals(saved["notes"], imported["notes"]) &&
            JToken.DeepEquals(saved["alchemyTrials"], imported["alchemyTrials"]) &&
            (string)saved["favorites"][0] == "bread", "edits preserve data from experimental builds");
        Assert(JObject.FromObject(Doc())["notes"] == null && JObject.FromObject(Doc())["alchemyTrials"] == null,
            "fresh documents omit experimental fields");
        var doc = Doc();
        string message;
        for (int i = 0; i < 12; i++)
            Assert(KeeperPlanState.Add(doc, new[] { Goal("item" + i) }, out message), "add through goal 12 " + i);
        string unchanged = JsonConvert.SerializeObject(doc);
        Assert(!KeeperPlanState.Add(doc, new[] { Goal("13") }, out message) && JsonConvert.SerializeObject(doc) == unchanged, "goal 13 atomic refusal");
        string id = doc.goals[0].id;
        Assert(KeeperPlanState.Add(doc, new[] { Goal("item0", 4) }, out message) && doc.goals.Count == 12 && doc.goals[0].quantity == 5 && doc.goals[0].id == id, "merge at capacity preserves id");
        unchanged = JsonConvert.SerializeObject(doc);
        Assert(!KeeperPlanState.Add(doc, new[] { Goal("item0", 5), Goal("overflow") }, out message) && JsonConvert.SerializeObject(doc) == unchanged, "batch over capacity changes nothing");
        doc = Doc();
        KeeperPlanState.Add(doc, new[] { Goal("x", 9999) }, out message);
        unchanged = JsonConvert.SerializeObject(doc);
        Assert(!KeeperPlanState.Add(doc, new[] { Goal("y"), Goal("x") }, out message) && JsonConvert.SerializeObject(doc) == unchanged, "overflow refuses entire batch");
        doc = Doc();
        KeeperPlanState.Add(doc, new[] { Goal("x"), Goal("x", 1, "r1") }, out message);
        Assert(doc.goals.Count == 2, "Auto differs from fixed recipe");
        var scoped = Goal("x");
        scoped.componentRecipes["middle"] = "r2";
        KeeperPlanState.Add(doc, new[] { scoped }, out message);
        Assert(doc.goals.Count == 3, "component choices separate goals");
        var other = Goal("x");
        other.componentRecipes["middle"] = "r2";
        other.componentRecipes["empty"] = null;
        Assert(KeeperPlanState.Signature(scoped) == KeeperPlanState.Signature(other), "signature normalizes empty override");
        string fingerprint = KeeperPlanState.AddFingerprint("A", new[] { scoped });
        doc.revision++;
        Assert(fingerprint == KeeperPlanState.AddFingerprint("A", new[] { scoped }), "add identity independent of revision");
        Assert(fingerprint != KeeperPlanState.AddFingerprint("B", new[] { scoped }) && fingerprint != KeeperPlanState.AddFingerprint("A", new[] { Goal("x", 2) }), "add identity includes world and amount");
        var view = new KeeperPlanState.View { item = "x", recipe = "r3", originGoalId = doc.goals[0].id };
        int quantity = doc.goals[0].quantity;
        Assert(KeeperPlanState.Apply(doc, view, out message) && doc.goals[0].recipe == "r3" && doc.goals[0].quantity == quantity && doc.goals[1].recipe == "r1", "apply root only to origin");
        view.item = "middle";
        view.isComponent = true;
        view.recipe = "r9";
        Assert(KeeperPlanState.Apply(doc, view, out message) && doc.goals[0].componentRecipes["middle"] == "r9" && !doc.goals[1].componentRecipes.ContainsKey("middle"), "apply component scoped");
        view.recipe = null;
        Assert(KeeperPlanState.Apply(doc, view, out message) && !doc.goals[0].componentRecipes.ContainsKey("middle"), "component Auto removes override");
        view.originGoalId = "deleted";
        unchanged = JsonConvert.SerializeObject(doc);
        Assert(!KeeperPlanState.Apply(doc, view, out message) && JsonConvert.SerializeObject(doc) == unchanged, "missing origin refuses apply");
        foreach (string raw in new[] { "1k", "", "0", "-1", "10000", "999999999999999" })
        {
            var payload = new
            {
                quantity = raw,
                selection = "x",
                goals = new[] { new { item = "x", quantity = 1 } },
                alternatives = new Dictionary<string, string> { { "middle", "r2" } }
            };
            var migrated = KeeperPlanState.Decode(JsonConvert.SerializeObject(payload));
            Assert(migrated.recipeView.committedQuantity == null && migrated.recipeView.quantityText == raw && migrated.saveDocument.goals[0].quantity == 1, "invalid v0 preview retained " + raw);
        }
        var legacy = KeeperPlanState.Decode("{\"quantity\":\"0010\",\"selection\":\"x\",\"recipePane\":0,\"tab\":2,\"query\":\"abc\",\"goals\":[{\"item\":\"x\",\"quantity\":2},{\"item\":\"y\",\"quantity\":\"bad\"}],\"alternatives\":{\"middle\":\"r2\"}}");
        Assert(legacy.recipeView.committedQuantity == 10 && legacy.recipeView.quantityText == "10" && legacy.settings.recipePane == 0, "legacy quantity normalization and pane retention");
        Assert(legacy.craft.query == "abc" && legacy.stock.query == "" && legacy.saveDocument.migrationIssues.Count == 1, "legacy query scoped and invalid goal retained");
        legacy.recipeView.componentRecipes["middle"] = "changed";
        Assert(legacy.saveDocument.goals[0].componentRecipes["middle"] == "r2", "migration dictionaries independent");
        var roundtrip = KeeperPlanState.Decode(JsonConvert.SerializeObject(legacy));
        Assert(roundtrip.recipeView.componentRecipes["middle"] == "changed" && roundtrip.saveDocument.migrationIssues.Count == 1, "hot state roundtrip");
        KeeperPlanState.ClearTransient(roundtrip);
        Assert(roundtrip.craft.query == "" && roundtrip.recipeView.item == null && roundtrip.settings.recipePane == 0 && roundtrip.saveDocument.goals.Count == 1, "world switch clears transient only");
        var recipes = new List<R> { Recipe("root", "x", "middle"), Recipe("m1", "middle", "a"), Recipe("m2", "middle", "b") };
        var first = Goal("x");
        first.id = "first";
        first.componentRecipes["middle"] = "m1";
        var second = Goal("x");
        second.id = "second";
        second.componentRecipes["middle"] = "m2";
        var plan = new KeeperPlanner(recipes, new Dictionary<string, long>(), null).Build(new[] { first, second });
        Assert(plan.nodes.Any(p => p.goalId == "first" && p.recipe == "m1") && plan.nodes.Any(p => p.goalId == "second" && p.recipe == "m2"), "recursive choices per goal");
        plan = new KeeperPlanner(recipes, new Dictionary<string, long> { { "middle", 1 } }, null).Build(new[] { first, second });
        Assert(plan.allocations.Where(a => a.itemId == "middle").Sum(a => a.count) == 1 && plan.missing.ContainsKey("b"), "shared stock only once across scoped goals");
        var quality = new R { id = "q", unlocked = true, stationPresent = true, output = new List<P> { new P { id = "out", count = 1 } }, needs = new List<P> { new P { id = "generic", count = 1, acceptedItems = new List<string> { "silver" } } } };
        plan = new KeeperPlanner(new List<R> { quality }, new Dictionary<string, long> { { "silver", 1 } }, null).Build(new[] { Goal("out") });
        Assert(plan.allocations.Single().itemId == "silver", "allocation records actual quality id");
        var honey = Recipe("honeyCraft", "honey", "flower");
        var honeyPlan = new KeeperPlanner(new List<R> { honey }, new Dictionary<string, long>(), null).Build(new[] { Goal("honey", 1, "honeyCraft") });
        Assert(honeyPlan.nodes[0].recipe == "honeyCraft" && honeyPlan.missing.ContainsKey("flower"), "explicit honey craft overrides gathering default");
        var preview = new KeeperPlanner(recipes, new Dictionary<string, long>(), null).Build(new[] { Goal("middle") });
        Assert(preview.nodes[0].item == "middle" && plan.nodes[0].item == "out", "independent planner results");
        string root = Path.Combine(Path.GetTempPath(), "KeeperStateTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var storage = new KeeperPersistence(root);
        CheckUpgrade(Path.Combine(root, "upgrade"));
        string address = KeeperPersistence.Address(root, "2");
        doc = storage.Load(address, "2", 42);
        KeeperPlanState.Add(doc, new[] { Goal("x", 5, "root") }, out message);
        doc.favorites.Add("task");
        doc.expanded.Add("task");
        doc.focusedTask = "task";
        doc.markedContainer = new KeeperPlanState.Marker { id = "123", objId = "chest" };
        Assert(storage.Save(doc), "atomic save succeeds");
        var cold = new KeeperPersistence(root);
        var restored = cold.Load(address, "2", 42);
        Assert(restored.goals[0].quantity == 5 && restored.favorites.Single() == "task" && restored.expanded.Single() == "task" && restored.markedContainer.id == "123", "cold plan restores fields");
        var changed = cold.Load(address, "2", 43);
        Assert(changed.goals.Count == 0 && cold.ArchivedPlan != null && cold.ReadArchive().dungeonSeed == 42, "same slot changed seed archived without transfer");
        Assert(cold.Save(changed) && new KeeperPersistence(root).Load(address, "2", 43).goals.Count == 0, "new world stays empty on next load");
        KeeperPlanState.Add(changed, new[] { Goal("new", 3) }, out message);
        cold.Save(changed);
        KeeperPlanState.Document fresh;
        Assert(cold.Reset(changed, out fresh) && fresh.goals.Count == 0 && new KeeperPersistence(root).Load(address, "2", 43).goals.Count == 0, "manual reset persisted no resurrection");
        Assert(Directory.GetFiles(Path.GetDirectoryName(cold.PlanPath(address)), address + ".json.reset-*").Any(p => JsonConvert.DeserializeObject<KeeperPlanState.Document>(File.ReadAllText(p)).goals.Any(g => g.item == "new")), "reset archives prior populated document");
        string secondAddress = KeeperPersistence.Address(root, "3");
        Assert(secondAddress != address && cold.Load(secondAddress, "3", 43).goals.Count == 0, "different slots separated");
        Assert(cold.Load(address, "2", 43).dungeonSeed == 43, "same slot same seed remains same world");
        string path = cold.PlanPath(address);
        File.WriteAllText(path, "{ broken");
        var recovered = cold.Load(address, "2", 43);
        Assert(recovered.goals.Count == 0 && Directory.GetFiles(Path.GetDirectoryName(path), Path.GetFileName(path) + ".corrupt-*").Length == 1, "corrupt bytes archived");
        Assert(cold.Save(recovered), "write after successful corrupt backup");
        string future = "{\"schemaVersion\":99}";
        File.WriteAllText(path, future);
        recovered = cold.Load(address, "2", 43);
        Assert(cold.DocumentBlocked && !cold.Save(recovered) && File.ReadAllText(path) == future, "future document never overwritten");
        var blocked = new KeeperPersistence(Path.Combine(root, "blocked"));
        Directory.CreateDirectory(Path.Combine(root, "blocked"));
        File.WriteAllText(Path.Combine(root, "blocked", "user-state"), "obstruction");
        var dirty = Doc(KeeperPersistence.Address(root, "8"), 5);
        Assert(!blocked.Save(dirty) && dirty.dungeonSeed == 5, "write failure leaves working document intact");
        Assert(!blocked.Reset(dirty, out fresh) && fresh == null, "failed archive refuses reset");
        var settings = new KeeperPlanState.Settings { worldStock = false, recipePane = 2, activeTab = 3, x = 101, y = 99 };
        Assert(storage.SaveSettings(settings), "settings save");
        var readSettings = new KeeperPersistence(root).LoadSettings();
        Assert(!readSettings.worldStock && readSettings.recipePane == 2 && readSettings.x == 101, "global settings roundtrip");
        string settingsPath = Path.Combine(Path.Combine(root, "user-state"), "settings.json");
        File.WriteAllText(settingsPath, future);
        var futureSettings = new KeeperPersistence(root);
        futureSettings.LoadSettings();
        Assert(!futureSettings.SaveSettings(settings) && File.ReadAllText(settingsPath) == future, "future settings protected");
        string locale = "en";
        var translated = new KeeperPersistence(root, () => locale);
        translated.LoadSettings();
        Assert(translated.Error == "The assistant file is from a newer version; overwriting is disabled.", "persistence error starts in English");
        locale = "ru";
        Assert(translated.Error == "Файл помощника из более новой версии; перезапись отключена.", "existing persistence error follows language without repeating IO");
        locale = "de";
        Assert(translated.Error == "The assistant file is from a newer version; overwriting is disabled.", "persistence unsupported locale falls back to English");
        var translatedFailure = new KeeperPersistence(Path.Combine(root, "blocked"), () => locale);
        Assert(!translatedFailure.Save(dirty), "localized save failure fixture");
        string detail = translatedFailure.Error.Substring("The plan was not saved: ".Length);
        locale = "ru";
        Assert(translatedFailure.Error == "План не сохранён: " + detail && detail.Length > 0, "save error translates while retaining exception detail");
        using (var locked = new FileStream(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            translated.LoadSettings();
            Assert(translated.SettingsBlocked && translated.Error.StartsWith("Не удалось прочитать пользовательский файл: ") && translated.Error.Contains(". Копия не создана; перезапись отключена: "), "read and backup failures preserve both error parts");
            locale = "en";
            Assert(translated.Error.StartsWith("Could not read the assistant file: ") && translated.Error.Contains(". No backup copy was made; overwriting is disabled: "), "both error parts follow locale without repeating IO");
        }
        var retrySettings = new KeeperPersistence(root, () => locale);
        if (Path.DirectorySeparatorChar == '\\')
        {
            using (var locked = new FileStream(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert(!retrySettings.SaveSettings(settings) && retrySettings.Error.StartsWith("Settings were not saved: "), "locked settings write reports an error");
        }
        else
        {
            // POSIX rename can replace a locked file. A directory cannot be replaced by a file.
            File.Delete(settingsPath);
            Directory.CreateDirectory(settingsPath);
            Assert(!retrySettings.SaveSettings(settings) && retrySettings.Error.StartsWith("Settings were not saved: "), "blocked settings write reports an error");
            Directory.Delete(settingsPath);
        }
        Assert(retrySettings.SaveSettings(settings) && retrySettings.Error == null, "successful settings retry clears its error");
        var retainedWarning = new KeeperPersistence(root, () => locale);
        File.WriteAllText(settingsPath, future);
        retainedWarning.LoadSettings();
        string protectedWarning = retainedWarning.Error;
        Assert(retainedWarning.Save(doc) && retainedWarning.Error == protectedWarning, "saving a plan does not hide a protected settings warning");
        Console.WriteLine(tests + " state assertions passed; fixtures: " + root);
        return 0;
    }
}
