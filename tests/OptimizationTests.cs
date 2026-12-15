using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Runtime;

public static class OptimizationTests
{
    static int assertions;
    static void Check(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
        assertions++;
    }
    static RecipeDefinition Recipe(string id, string output, string input, int count = 1)
    {
        return new RecipeDefinition { id = id, unlocked = true, stationPresent = true, output = new List<ItemAmount> { new ItemAmount { id = output, name = output, count = count } }, needs = new List<ItemAmount> { new ItemAmount { id = input, count = 2 } } };
    }
    static void Drain(SnapshotExporter exporter)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!exporter.Drained && DateTime.UtcNow < deadline)
            Thread.Sleep(10);
        Check(exporter.Drained, "export worker drains");
    }
    static void RejectMutation(Action change, string message)
    {
        try { change(); }
        catch (NotSupportedException) { Check(true, message); return; }
        throw new Exception(message);
    }
    static void CheckExporterShutdown(string root)
    {
        var errors = new List<string>();
        var old = new SnapshotExporter(root, errors.Add);
        var next = new SnapshotExporter(root, errors.Add);
        var settings = JsonConvert.DefaultSettings;
        int caller = Thread.CurrentThread.ManagedThreadId;
        using (var started = new ManualResetEvent(false))
        using (var release = new ManualResetEvent(false))
        {
            try
            {
                JsonConvert.DefaultSettings = () =>
                {
                    if (Thread.CurrentThread.ManagedThreadId != caller)
                    {
                        started.Set();
                        if (!release.WaitOne(5000)) throw new TimeoutException("Test did not release serializer.");
                    }
                    return settings == null ? null : settings();
                };
                old.Publish(new GameSnapshot { runtimeRevision = "old" }, new List<RecipeDefinition>(),
                    new List<BlueprintDefinition>(), true, 1, 1);
                Check(started.WaitOne(5000) && !old.Finish(0), "destroy with a worker still serializing bounds the shutdown wait");
                JsonConvert.DefaultSettings = settings;
                next.Publish(new GameSnapshot { runtimeRevision = "next" }, new List<RecipeDefinition> { Recipe("next", "paper", "skin") },
                    new List<BlueprintDefinition> { new BlueprintDefinition { id = "next" } }, true, 1, 1);
                Check(next.Finish(5000), "an accepted export completes on a normal shutdown");
            }
            finally
            {
                JsonConvert.DefaultSettings = settings;
                release.Set();
                Drain(old);
            }
        }
        old.Publish(new GameSnapshot(), null, null, false, 1, 1);
        Drain(old);
        Check(JToken.Parse(File.ReadAllText(Path.Combine(root, "state.json")))["runtimeRevision"].ToString() == "next" &&
            JToken.Parse(File.ReadAllText(Path.Combine(root, "recipes.json")))[0]["id"].ToString() == "next" &&
            JToken.Parse(File.ReadAllText(Path.Combine(root, "blueprints.json")))[0]["id"].ToString() == "next",
            "late and post-shutdown publications cannot overwrite any file from the replacement runtime");
        Check(errors.Count == 0 && Directory.GetFiles(root, "*.tmp").Length == 0, "retired exporter clears its private temporary file");
    }
    static void CheckReadOnly<T>(IList<T> values, string name)
    {
        var before = values.ToArray();
        RejectMutation(() => values.Clear(), name + " rejects clear through IList");
        RejectMutation(() => values.Add(default(T)), name + " rejects add through IList");
        if (values.Count > 0)
        {
            RejectMutation(() => values[0] = default(T), name + " rejects replacing an entry");
            RejectMutation(() => values.RemoveAt(0), name + " rejects removal");
        }
        Check(values.SequenceEqual(before), name + " retains cached contents after rejected writes");
    }
    // Independent reference implementation: the field-only copier before specialization.
    static object ReflectionCopy(object value, Dictionary<object, object> seen)
    {
        if (value == null) return null;
        var type = value.GetType();
        if (type.IsPrimitive || type.IsEnum || value is string || value is decimal) return value;
        object clone;
        if (seen.TryGetValue(value, out clone)) return clone;
        var array = value as Array;
        if (array != null)
        {
            var result = Array.CreateInstance(type.GetElementType(), array.Length);
            seen[value] = result;
            for (int i = 0; i < array.Length; i++) result.SetValue(ReflectionCopy(array.GetValue(i), seen), i);
            return result;
        }
        clone = Activator.CreateInstance(type);
        seen[value] = clone;
        var dictionary = value as IDictionary;
        if (dictionary != null)
            foreach (DictionaryEntry entry in dictionary)
                ((IDictionary)clone).Add(ReflectionCopy(entry.Key, seen), ReflectionCopy(entry.Value, seen));
        else if (value is IList)
            foreach (var item in (IList)value) ((IList)clone).Add(ReflectionCopy(item, seen));
        else
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (!Attribute.IsDefined(field, typeof(JsonIgnoreAttribute)))
                    field.SetValue(clone, ReflectionCopy(field.GetValue(value), seen));
        return clone;
    }
    static void CheckFields(Type type, string expected)
    {
        Check(type.GetFields(BindingFlags.Instance | BindingFlags.Public).Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal)
            .SequenceEqual(expected.Split(',').OrderBy(n => n, StringComparer.Ordinal)),
            type.Name + " fields changed: update typed copy and populated parity fixture");
        Check(type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Length == 0,
            type.Name + " remains a field-only export DTO");
    }
    public class ExtendedAmount : ItemAmount { public string extra; }
    public class ExtendedStore : Store { public string extra; }
    static void CheckTypedCopy()
    {
        CheckFields(typeof(Store), "id,objId,name,zone,zoneId,x,y,z,items,bagContents,inferredZone");
        CheckFields(typeof(ItemAmount), "id,name,icon,quantityRule,count,uncertain,acceptedItems");
        var qualities = new List<string> { "beer:1", "beer:2", null };
        var amount = new ItemAmount
        {
            id = "beer", name = "Пиво", icon = "beer_icon", quantityRule = "variable",
            count = 17, uncertain = true, acceptedItems = qualities
        };
        var items = new List<ItemAmount> { amount, null, amount, new ItemAmount { acceptedItems = qualities },
            new ExtendedAmount { id = "derived", extra = "amount field" } };
        var store = new Store
        {
            id = "42", objId = "chest", name = "Сундук", zone = "Двор", zoneId = "yard",
            x = 1.25f, y = -2.5f, z = 3.75f, items = items,
            inferredZone = true, bagContents = new Dictionary<string, long> { { "water", 2 } }
        };
        var source = new GameSnapshot
        {
            inventory = items, unlockedCrafts = qualities,
            stores = new List<Store> { store, store, new Store { items = items }, new Store { items = null },
                new Store(), new ExtendedStore { extra = "store field", items = items } }
        };
        var copy = new ExportCopy().Capture(source);
        var reference = (GameSnapshot)ReflectionCopy(source, new Dictionary<object, object>());
        Check(JsonConvert.SerializeObject(copy) == JsonConvert.SerializeObject(reference), "typed and old reflection copies produce identical JSON");
        Check(copy.stores[0].bagContents == null && reference.stores[0].bagContents == null &&
            !copy.stores[0].inferredZone && !reference.stores[0].inferredZone &&
            !JsonConvert.SerializeObject(source).Contains("bagContents") && !JsonConvert.SerializeObject(source).Contains("inferredZone"), "in-memory bag provenance stays out of exports and typed copies");
        foreach (var field in typeof(Store).GetFields(BindingFlags.Instance | BindingFlags.Public)
            .Where(f => !Attribute.IsDefined(f, typeof(JsonIgnoreAttribute))))
            Check(JToken.DeepEquals(JToken.FromObject(field.GetValue(copy.stores[0])), JToken.FromObject(field.GetValue(reference.stores[0]))),
                "Store field parity: " + field.Name);
        foreach (var field in typeof(ItemAmount).GetFields(BindingFlags.Instance | BindingFlags.Public))
            Check(JToken.DeepEquals(JToken.FromObject(field.GetValue(copy.inventory[0])), JToken.FromObject(field.GetValue(reference.inventory[0]))),
                "ItemAmount field parity: " + field.Name);
        Check(ReferenceEquals(copy.stores[0], copy.stores[1]) && !ReferenceEquals(copy.stores[0], store), "repeated stores retain detached identity");
        Check(ReferenceEquals(copy.inventory, copy.stores[0].items) && ReferenceEquals(copy.inventory, copy.stores[2].items), "store lists share the copy graph with inventory");
        Check(ReferenceEquals(copy.inventory[0], copy.inventory[2]) && copy.inventory[1] == null, "repeated and null amounts preserved");
        Check(ReferenceEquals(copy.inventory[0].acceptedItems, copy.inventory[3].acceptedItems)
            && ReferenceEquals(copy.inventory[0].acceptedItems, copy.unlockedCrafts), "acceptedItems share the copy graph with other DTO fields");
        Check(copy.stores[3].items == null && copy.stores[4].items.Count == 0 && copy.inventory[3].id == null,
            "null and empty fields keep their shape");
        Check(((ExtendedAmount)copy.inventory[4]).extra == "amount field" && ((ExtendedStore)copy.stores[5]).extra == "store field",
            "derived hot DTO types retain reflection fallback");
        string before = JsonConvert.SerializeObject(copy);
        store.name = "Changed"; store.x = 900; amount.count = 999; amount.name = "Changed";
        qualities[0] = "changed"; qualities.Add("new"); items.Clear(); source.stores.Clear();
        Check(JsonConvert.SerializeObject(copy) == before, "all hot DTOs and nested lists detached from later source mutations");
        copy.inventory[0].acceptedItems.Clear();
        Check(qualities.Count == 4, "mutating copied accepted items cannot affect original");
        Check(new ExportCopy().Capture<Store>(null) == null && new ExportCopy().Capture<ItemAmount>(null) == null, "null hot DTO roots preserved");
    }
    public static void Main(string[] args)
    {
        CheckTypedCopy();
        var recipes = new List<RecipeDefinition> { Recipe("b", "beer:1", "hops:1"), Recipe("a", "beer:2", "hops:2"), Recipe("hops", "hops:1", "raw") };
        var index = new RecipeIndex();
        index.Refresh(recipes, 1);
        var deferred = new RecipeIndex();
        deferred.Refresh(new List<RecipeDefinition>(), 10);
        deferred.Refresh(recipes, 10);
        Check(deferred.Options("beer").Count == 2, "deferred empty catalog recovers when data arrives");
        Check(index.Options("beer:1").SequenceEqual(KeeperRecipes.Options(recipes, "beer:1")), "indexed options preserve ordering and eligibility");
        var cached = index.Options("beer");
        index.Refresh(recipes, 1);
        Check(ReferenceEquals(cached, index.Options("beer:2")), "family options reused between draws and unchanged polls");
        Check(index.Exact("beer:1").Single() == recipes[0] && index.Item("hops:1") != null, "exact output and item indexes");
        var query = index.Search("beer", id => id);
        Check(ReferenceEquals(query, index.Search("beer", id => id)), "unchanged search reuses results");
        CheckReadOnly(index.Exact("beer:1"), "exact recipes");
        CheckReadOnly(cached, "family options");
        CheckReadOnly(index.Methods("beer"), "recipe methods");
        CheckReadOnly(index.QualityVariants(recipes[0], recipes[0].needs[0], "beer"), "quality variants");
        CheckReadOnly(query, "search results");
        CheckReadOnly(index.Exact("missing"), "empty exact recipes");
        Check(ReferenceEquals(index.Exact("missing"), index.Exact("another-missing")), "empty exact lookups reuse read-only view");
        recipes[1].unlocked = false;
        index.Refresh(recipes, 1);
        Check(index.Options("beer")[0] == recipes[0] && !ReferenceEquals(cached, index.Options("beer")), "unlock change invalidates sorted options");
        Check(index.Methods("beer").Count == 1 && index.QualityVariants(recipes[0], recipes[0].needs[0], "beer").Count == 2, "indexed method and quality groups");
        Check(index.MethodKey(recipes[1]) == index.MethodKey(index.Methods("beer")[0]),
            "selecting silver quality highlights the same method as its bronze representative");
        var oldHopMethod = index.MethodKey(recipes[2]);
        recipes[0].output[0].name = "Renamed";
        index.Refresh(recipes, 2);
        Check(index.Search("Renamed", id => index.Item(id).name).Single().id == "beer:1", "catalog generation invalidates label search");
        var page = new KeeperRecipes.Page { item = "beer:1", recipe = "b" };
        page.expanded.Add("root/0");
        var chain = new RecipeChain(index);
        var branches = chain.Get(page, recipes[0]);
        Check(branches[0].required == 2 && branches[0].batches == 2 && branches[0].children[0].required == 4, "indexed chain preserves batch rounding");
        Check(ReferenceEquals(branches, chain.Get(page, recipes[0])), "unchanged chain reuses result");
        CheckReadOnly(branches, "chain roots");
        CheckReadOnly(branches[0].children, "chain children");
        page.expanded.Clear();
        Check(!chain.Get(page, recipes[0])[0].open, "expansion invalidates chain cache");
        recipes[2].needs[0].id = "beer:1";
        index.Refresh(recipes, 3);
        Check(index.MethodKey(recipes[2]) != oldHopMethod && index.MethodKey(recipes[2]) == KeeperRecipes.Method(recipes[2]),
            "a new catalog generation replaces the cached formula for the same recipe ID");
        page.expanded.Add("root/0");
        page.expanded.Add("root/0/0");
        Check(chain.Get(page, recipes[0])[0].recipe == null && chain.Get(page, recipes[0])[0].children.Count == 0,
            "quality family cycle stops before rendering the repeated ancestor");
        var snapshot = new GameSnapshot
        {
            inventory = new List<ItemAmount> { new ItemAmount { id = "beer:1", count = 1 }, new ItemAmount { id = "beer:1", count = 2 } },
            stores = new List<Store> { new Store { id = "2", zone = "yard", name = "Chest", items = new List<ItemAmount> { new ItemAmount { id = "beer:1", count = 4 } } }, new Store { id = "1", zone = "yard", name = "Chest" } },
            assistantUI = new KeeperPlanState.Session(),
            plan = new KeeperPlanner.Result()
        };
        snapshot.goalsPlan = snapshot.plan;
        snapshot.inventoryIndex = new SnapshotInventory(snapshot);
        Check(snapshot.inventoryIndex.InBackpack("beer:1") == 3 && snapshot.inventoryIndex.WorldStock["beer:1"] == 7, "inventory aggregation uses actual qualities and duplicate stacks");
        Check(snapshot.inventoryIndex.Label(snapshot.stores[0]) == "yard · Chest 2" && snapshot.inventoryIndex.Label(snapshot.stores[1]) == "yard · Chest 1", "peer numbering stable by ordinal ID");
        Check(snapshot.inventoryIndex.Places("beer:1").Single() == snapshot.stores[0] && snapshot.inventoryIndex.InStore(snapshot.stores[0], "beer:1") == 4, "indexed places and store quantities");
        var quests = new QuestGuideService(id => id);
        quests.Prepare(snapshot);
        Check(ReferenceEquals(quests.GerryProgress(snapshot), quests.GerryProgress(snapshot)), "progress derived once per prepared snapshot");
        var copier = new ExportCopy();
        var frozen = copier.Capture(snapshot);
        Check(JToken.DeepEquals(JToken.FromObject(snapshot), JToken.FromObject(frozen)) && frozen.inventoryIndex == null, "detached export preserves complete JSON shape and excludes caches");
        var exported = JObject.FromObject(snapshot);
        Check(exported["Tasks"] == null && exported["InventoryIndex"] == null && exported["tasks"] != null,
            "explicit game view does not add public properties to export schema");
        Check(ReferenceEquals(frozen.plan, frozen.goalsPlan) && !ReferenceEquals(frozen.plan, snapshot.plan), "copy retains aliases without sharing mutable plans");
        snapshot.assistantUI.settings.scalePercent = 150;
        snapshot.inventory[0].count = 8;
        snapshot.stores[0].items[0].count = 9;
        Check(frozen.assistantUI.settings.scalePercent == 100 && frozen.inventory[0].count == 1 && frozen.stores[0].items[0].count == 4, "worker cannot observe later nested UI or inventory changes");
        var browser = new KeeperRecipes.Browser();
        browser.Open("beer:1", false);
        var legacy = new KeeperLegacyPlanning();
        var document = new KeeperPlanState.Document();
        var stock = new Dictionary<string, long>();
        legacy.Refresh(recipes, stock, document, browser, 3, true, true);
        int builds = legacy.ViewBuilds;
        recipes[0].output[0].count = 3;
        var changed = legacy.Refresh(recipes, stock, document, browser, 4, true, true);
        Check(legacy.ViewBuilds > builds && changed.viewPlan.nodes[0].requested == 3, "topology generation invalidates preview quantity");
        string root = Path.Combine(Path.GetTempPath(), "KeeperExportTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var errors = new List<string>();
        var exporter = new SnapshotExporter(root, message => errors.Add(message));
        var blueprints = new List<BlueprintDefinition> { new BlueprintDefinition { id = "fixture", needs = new List<ItemAmount>(), builders = new List<string> { "table" } } };
        exporter.Publish(frozen, recipes, blueprints, true, 4, index.AvailabilityVersion);
        recipes[0].name = "Later";
        blueprints[0].builders.Clear();
        Drain(exporter);
        Check(errors.Count == 0 && JToken.DeepEquals(JToken.Parse(File.ReadAllText(Path.Combine(root, "state.json"))), JToken.FromObject(frozen)), "async exporter serializes detached full state");
        Check(JToken.Parse(File.ReadAllText(Path.Combine(root, "recipes.json")))[0]["name"].ToString() != "Later" && JToken.Parse(File.ReadAllText(Path.Combine(root, "blueprints.json")))[0]["builders"].Count() == 1, "catalog and blueprints captured before mutations");
        File.Delete(Path.Combine(root, "state.json"));
        Directory.CreateDirectory(Path.Combine(root, "state.json"));
        exporter.Publish(frozen, recipes, blueprints, true, 5, index.AvailabilityVersion);
        Drain(exporter);
        Check(errors.Count == 1, "write failure reported by worker");
        Directory.Delete(Path.Combine(root, "state.json"));
        exporter.Publish(frozen, recipes, blueprints, true, 5, index.AvailabilityVersion);
        Drain(exporter);
        Check(JToken.Parse(File.ReadAllText(Path.Combine(root, "recipes.json")))[0]["name"].ToString() == "Later", "failed catalog generation retried");
        CheckExporterShutdown(root);
        if (args.Length > 0)
        {
            var catalog = JsonConvert.DeserializeObject<List<RecipeDefinition>>(File.ReadAllText(args[0]));
            Check(JsonConvert.SerializeObject(new ExportCopy().Capture(catalog))
                == JsonConvert.SerializeObject(ReflectionCopy(catalog, new Dictionary<object, object>())), "real catalog JSON matches old reflection copy");
            index.Refresh(catalog, 6);
            Check(catalog.All(r => index.MethodKey(r) == KeeperRecipes.Method(r)), "cached chooser keys match every extracted recipe");
            foreach (var item in catalog.SelectMany(r => r.output).Select(p => p.id).Distinct())
                Check(index.Options(item).SequenceEqual(KeeperRecipes.Options(catalog, item)), "real catalog options parity: " + item);
        }
        Console.WriteLine(assertions + " optimization assertions passed");
    }
}
