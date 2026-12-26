using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Recipes;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class AgentCraftClientTests
{
    static int checks;

    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        checks++;
    }

    public static void Main()
    {
        CheckOrders();
        CheckRecipeSupport();
        CheckUnavailableRecipe();
        CheckReceipt();
        CheckProductionReply();
        CheckErrands();
        CheckApproachAndGarden();
        CheckPreviewNavigation();
        CheckErrandPlaces();
        CheckErrandStock();
        Console.WriteLine("Passed " + checks + " Agent craft client checks.");
    }

    static void CheckProductionReply()
    {
        var old = JsonConvert.DeserializeObject<AgentCraftStatus>(
            "{'rows':[{'kind':'store'}],'receipts':[{'kind':'store'}]}");
        Check(!old.offerCraft.HasValue && !old.offerMine.HasValue && old.useContainer == null &&
            !old.rows[0].bagAfter.HasValue && !old.receipts[0].chest.HasValue &&
            !old.receipts[0].bagAfter.HasValue && !old.receipts[0].chestAfter.HasValue,
            "older responses leave missing counts and permissions unknown");
        var current = JsonConvert.DeserializeObject<AgentCraftStatus>(
            "{'offerCraft':true,'offerMine':false,'useContainer':'bucket'," +
            "'rows':[{'kind':'store','bagAfter':0}]," +
            "'receipts':[{'kind':'store','chest':3437,'bagAfter':0,'chestAfter':15}]}");
        Check(current.offerCraft == true && current.offerMine == false && current.useContainer == "bucket",
            "only relevant preparation options are offered");
        var receipt = current.receipts[0];
        Check(receipt.chest == 3437 && receipt.bagAfter == 0 && receipt.chestAfter == 15,
            "receipt retains chest identity and the observed zero in the bag");
        Check(!AgentCraftStep.SameRows(old.rows, current.rows), "a new count invalidates cached labels");
        old.rows[0].bagAfter = 0;
        Check(AgentCraftStep.SameRows(old.rows, current.rows), "an unchanged forecast preserves the rendered row");
    }

    static void CheckOrders()
    {
        var firstWorld = new object();
        object world = firstWorld;
        Func<object, string, string> endpoint = null;
        var operations = new List<string>();
        var state = new AgentCraftStatus { status = "idle" };
        bool badReply = false;
        var client = new AgentCraftClient(() => world, null, () => endpoint);
        client.Tick(1f);
        Check(!client.Available && client.Status == null, "Assistant shows no feature without the Agent endpoint");
        endpoint = (save, json) =>
        {
            Check(ReferenceEquals(save, world), "endpoint receives the current save identity");
            var input = JObject.Parse(json);
            string op = (string)input["op"];
            operations.Add(op);
            switch (op)
            {
                case "preview":
                    Check((string)input["recipe"] == "ink" && (string)input["item"] == "ink" &&
                        (int)input["amount"] == 12 && (bool)input["craftMore"] &&
                        (int)input["perBatch"] == 5 && (int)input["batches"] == 3 &&
                        (string)input["reserveItem"] == "flask" && (int)input["reserve"] == 2 &&
                        (string)input["language"] == "ru", "preview includes exact recipe, mode, quantity, batches and reserve");
                    state = new AgentCraftStatus { status = "ready", id = "quote1", recipe = "ink", item = "ink",
                        amount = 12, craftMore = true, reserveItem = "flask", reserve = 2,
                        canPrepare = true, planned = 15, rows = new[] {
                            new AgentCraftStep { kind = "withdraw", item = "flask", count = 3, place = "Chest" },
                            new AgentCraftStep { kind = "auto", item = "ink", count = 15, place = "Table",
                                materials = new[] { new AgentCraftPart { item = "flask", count = 3 },
                                    new AgentCraftPart { item = "stick", count = 5, fuel = true } } } } };
                    break;
                case "prepare":
                    Check((string)input["id"] == "quote1", "prepare sends the reviewed token");
                    state.status = "preparing";
                    state.canPrepare = false;
                    break;
                case "execute":
                    Check((string)input["id"] == "quote2", "execute sends the new reviewed token");
                    state.status = "running";
                    state.canExecute = false;
                    break;
                case "stop":
                    state.status = "stopped";
                    state.canResume = true;
                    break;
                case "resume":
                    state.status = "running";
                    state.canResume = false;
                    break;
            }
            return badReply ? "{" : JsonConvert.SerializeObject(state);
        };
        client.Tick(2f);
        var idle = client.Status;
        client.Tick(2.1f);
        Check(client.Available && idle != null && operations.Count == 1, "polling is rate limited");
        client.Tick(3f);
        Check(ReferenceEquals(idle, client.Status), "unchanged status preserves the cached DTO");
        var query = new AgentCraftRequest { recipe = "ink", item = "ink", amount = 12, craftMore = true,
            perBatch = 5, batches = 3, reserveItem = "flask", reserve = 2, language = "ru" };
        var preview = client.Preview(query);
        Check(preview.rows.Length == 2 && preview.rows[1].materials[1].fuel && preview.rows[1].materials[1].count == 5 &&
            preview.rows[0].place == "Chest" && preview.planned == 15 && query.Matches(preview) &&
            operations[operations.Count - 1] == "preview", "preview lists costs without starting the order");
        Check(!client.Command("execute", preview), "execute is gated separately from prepare");
        Check(client.Command("prepare", preview) && client.Status.status == "preparing", "prepare starts the allowed scope");
        Check(ReferenceEquals(client.Status.rows, preview.rows), "progress keeps the same localized order rows");
        state.rows[1].materials[1].count = 6;
        Check(!AgentCraftStep.SameRows(state.rows, preview.rows), "a change of fuel invalidates cached labels");
        Check(client.Preview(query) == null, "active orders cannot be silently replaced");
        state.status = "ready";
        state.id = "quote2";
        state.canExecute = true;
        client.Tick(4f);
        Check(!client.Command("execute", preview), "updated status invalidates the old preview token");
        var reviewed = client.Status;
        world = new object();
        Check(!client.Command("execute", reviewed), "commands cannot cross a world transition between polls");
        world = firstWorld;
        Check(client.Command("execute", reviewed) && client.Status.status == "running", "explicitly reviewed token can execute");
        var reloaded = new AgentCraftClient(() => world, null, () => endpoint);
        reloaded.Tick(1f);
        Check(reloaded.Status.id == "quote2" && reloaded.Status.IsActive && operations[operations.Count - 1] == "status",
            "new runtime attaches by status without replaying execute");
        Check(!reloaded.Status.BelongsTo("ink2", "ink") && !reloaded.Status.BelongsTo("ink", "ink2"),
            "an order is only attached to its exact recipe and output");
        Check(reloaded.Command("stop", reloaded.Status) && reloaded.Status.status == "stopped", "stop retains an explicitly resumable order");
        Check(reloaded.Command("resume", reloaded.Status) && reloaded.Status.status == "running", "resume is a separate command");
        badReply = true;
        reloaded.Tick(2f);
        Check(reloaded.Faulted && reloaded.Status == null, "a malformed reply clears stale control state");
        badReply = false;
        reloaded.Tick(3f);
        Check(!reloaded.Faulted && reloaded.Status.IsActive, "status recovers after a transport failure");
        endpoint = null;
        reloaded.Tick(4f);
        Check(!reloaded.Available && reloaded.Status == null, "disconnect clears the cached status");

        CheckCancelOrder();
    }

    static void CheckCancelOrder()
    {
        var world = new object();
        var state = new AgentCraftStatus { status = "running", id = "apple", recipe = "baked", item = "baked_apple" };
        int cancellations = 0;
        Func<object, string, string> endpoint = (save, json) =>
        {
            var input = JObject.Parse(json);
            if ((string)input["op"] == "cancel")
            {
                cancellations++;
                Check((string)input["id"] == "apple", "cancel sends the stopped order token");
                state.status = "cancelled";
                state.canResume = false;
            }
            return JsonConvert.SerializeObject(state);
        };
        var client = new AgentCraftClient(() => world, null, () => endpoint);
        client.Tick(1f);
        Check(!client.Command("cancel", client.Status) && cancellations == 0, "running orders must be stopped before cancellation");
        state.status = "stopped";
        state.canResume = true;
        client.Tick(2f);
        var stopped = client.Status;
        Check(client.Command("cancel", stopped) && cancellations == 1 && client.Status.status == "cancelled" &&
            client.Status.BelongsTo("baked", "baked_apple") && !client.Status.IsBusy,
            "cancellation releases the order and leaves the result on its recipe");
        Check(!client.Command("resume", stopped) && !client.Command("cancel", stopped) && cancellations == 1,
            "cancelled orders cannot be restarted or cancelled twice");
    }

    static void CheckReceipt()
    {
        var world = new object();
        var state = new AgentCraftStatus { status = "refused", id = "order", recipe = "baked", item = "baked_apple" };
        Func<object, string, string> endpoint = (save, json) => JsonConvert.SerializeObject(state);
        var client = new AgentCraftClient(() => world, null, () => endpoint);
        client.Tick(1f);
        Check(!client.HasResult && !client.TakeInventoryRefreshRequest(), "a preview refusal stays in the editable draft");
        state.requested = true;
        client.Tick(2f);
        Check(client.HasResult && client.TakeInventoryRefreshRequest(), "a refused start still has an order result");
        var refusal = client.Status;
        state.id = "second";
        state.status = "unverified";
        client.Tick(3f);
        client.DismissResult(refusal);
        Check(client.HasResult && !client.Status.IsBusy && !client.Command("resume", client.Status),
            "an older receipt cannot hide or resume an unverified order");
        client.DismissResult(client.Status);
        client.Tick(4f);
        Check(!client.HasResult, "the dismissed result stays closed through status refreshes");
        state.id = "third";
        state.status = "done";
        client.Tick(5f);
        Check(client.HasResult && client.TakeInventoryRefreshRequest(), "new order has its own receipt");
        client.Tick(6f);
        Check(client.HasResult && !client.TakeInventoryRefreshRequest(), "result survives navigation without refreshing every frame");
    }

    static void CheckRecipeSupport()
    {
        var output = new ItemAmount { id = "ink", count = 5 };
        var ingredient = new ItemAmount { id = "flask", count = 1 };
        var recipe = new RecipeDefinition { id = "ink", stationCostOnly = true, uncertain = true };
        recipe.output.Add(output);
        recipe.needs.Add(ingredient);
        Check(AgentCraftRequest.Supports(recipe, output), "station fuel is allowed with fixed ingredient and output amounts");
        output.uncertain = true;
        Check(!AgentCraftRequest.Supports(recipe, output), "variable output is refused even for station recipes");
        output.uncertain = false;
        recipe.stationCostOnly = false;
        Check(!AgentCraftRequest.Supports(recipe, output), "unknown total costs cannot become a preview request");
        recipe.uncertain = false;
        recipe.id = "use:flask";
        Check(!AgentCraftRequest.Supports(recipe, output), "synthetic catalog actions do not become native orders");
    }

    static void CheckUnavailableRecipe()
    {
        var world = new object();
        var client = new AgentCraftClient(() => world, null, () => (save, json) =>
            (string)JObject.Parse(json)["op"] == "status" ? "{\"status\":\"idle\"}" :
                "{\"status\":\"refused\",\"reason\":\"recipe_unavailable\",\"item\":\"nails\",\"recipe\":\"nails\",\"amount\":8}");
        client.Tick(1f);
        var reply = client.Preview(new AgentCraftRequest { recipe = "nails", item = "nails", amount = 8, perBatch = 8, batches = 1, language = "ru" });
        Check(reply != null && reply.RecipeUnavailable && !reply.canPrepare && !reply.canExecute,
            "a structured recipe refusal is available for localized guidance without permitting work");
        reply.reason = "not_enough_materials";
        Check(!reply.RecipeUnavailable, "a different refusal keeps the Agent's stated reason");
    }

    static void CheckErrands()
    {
        var world = new object();
        var status = new AgentCraftStatus { status = "idle" };
        int previews = 0, executions = 0;
        bool refuse = false;
        Func<object, string, string> endpoint = (save, json) =>
        {
            var input = JObject.Parse(json);
            switch ((string)input["op"])
            {
                case "errand":
                    previews++;
                    Check((long)input["source"] == 9000000001L && (long)input["destination"] == 0 &&
                        (string)input["language"] == "ru", "errand uses the exact long chest UID, bag and locale");
                    Check((bool?)input["allowCraft"] != true, "gathering consent never includes crafting");
                    status = new AgentCraftStatus { status = refuse ? "preparing" : "ready",
                        id = "errand", recipe = AgentErrandRequest.Recipe, item = "wine:2", errands = true, supportsProduction = true,
                        source = 9000000001L, destination = 0, lines = input["lines"].ToObject<ErrandLine[]>(),
                        allowMine = (bool?)input["allowMine"] == true, canExecute = !refuse,
                        rows = new[] { new AgentCraftStep { kind = "take", item = "wine:2", count = 2, chest = 9000000001L } } };
                    break;
                case "execute": executions++; status.status = "running"; status.canExecute = false; break;
                case "stop": status.status = "stopped"; status.canResume = true; break;
                case "resume": status.status = "running"; status.canResume = false; break;
                case "cancel": status.status = "cancelled"; status.canResume = false; break;
            }
            return JsonConvert.SerializeObject(status);
        };
        var client = new AgentCraftClient(() => world, null, () => endpoint);
        var request = new AgentErrandRequest { source = 9000000001L, destination = 0, language = "ru", lines = new[] {
            new ErrandLine { item = "wine:2", amount = 5, reserve = 1 }, new ErrandLine { item = "red_apple", amount = 10, reserve = 2 } } };
        client.Tick(1f);
        Check(client.Available && !client.SupportsErrands && client.PreviewErrand(request) == null && previews == 0,
            "a craft-only Agent never receives errands");
        status.errands = true;
        client.Tick(2f);
        Check(client.SupportsErrands && request.IsValid(), "errand capability enables exact item targets");
        request.allowMine = true;
        Check(client.PreviewErrand(request) == null && previews == 0, "an Agent without production support never receives its consent");
        request.allowMine = false;
        var preview = client.PreviewErrand(request);
        Check(preview.IsErrand && request.Matches(preview) && preview.lines.Length == 2 &&
            preview.rows[0].chest == request.source && previews == 1 && executions == 0 && !preview.allowMine,
            "preview retains the kit's targets and reserve without running or authorizing production");
        status.lines[0].reserve = 3;
        client.Tick(3f);
        Check(!request.Matches(client.Status) && !client.Command("execute", preview) && executions == 0,
            "a stale errand quote cannot run even when the response reuses its order ID");
        refuse = true;
        preview = client.PreviewErrand(request);
        Check(preview.IsPreviewingNotebookJob && !preview.OffersErrandProduction && !client.Command("execute", preview),
            "the pending preview offers no production option or execution before calculating stock");
        status.status = "refused";
        status.reason = "missing_item";
        client.Tick(4f);
        Check(request.Matches(client.Status) && client.Status.id == preview.id && client.Status.OffersErrandProduction &&
            !client.Status.allowMine && !client.Status.allowCraft && !client.HasResult && !client.Command("execute", client.Status),
            "a polled shortage can offer separate production consent without granting it or starting a job");
        refuse = false;
        request.allowMine = true;
        preview = client.PreviewErrand(request);
        Check(preview.allowMine && request.Matches(preview) && client.Command("execute", preview) && executions == 1 &&
            client.Status.IsActive, "explicit gathering consent requires its own preview and execute");
        Check(client.Command("stop", client.Status) && client.Command("resume", client.Status) &&
            client.Command("stop", client.Status) && client.Command("cancel", client.Status) && client.HasResult &&
            client.TakeInventoryRefreshRequest(), "errands share the order controls and refresh stock after cancellation");
        request.destination = request.source;
        Check(!request.IsValid(), "a chest cannot transfer inventory to itself");
        request.source = request.destination = 0;
        Check(!request.IsValid(), "the bag cannot transfer inventory to itself");
        request.destination = 17;
        request.lines[1].item = request.lines[0].item;
        Check(!request.IsValid(), "a kit rejects a duplicate exact item");
        request.lines[1].item = "wine:1";
        Check(request.IsValid(), "different item qualities can have their own targets");
        request.lines[1].amount = 1000;
        Check(!request.IsValid(), "an errand target cannot exceed 999");
    }

    static void CheckApproachAndGarden()
    {
        var world = new object();
        var status = new AgentCraftStatus { status = "idle", errands = true };
        int destinationQueries = 0, gardenPreviews = 0, executions = 0;
        Func<object, string, string> endpoint = (save, json) =>
        {
            var input = JObject.Parse(json);
            switch ((string)input["op"])
            {
                case "destinations":
                    destinationQueries++;
                    Check((string)input["language"] == "ru", "approach target names use the requested language");
                    return "{\"status\":\"destinations\",\"targets\":[{\"kind\":\"builder\",\"key\":\"workarea/table_5\",\"name\":\"Чертёжный стол\",\"place\":\"Двор\"}]}";
                case "errand":
                    Check((string)input["approachKind"] == "builder" && (string)input["approachKey"] == "workarea/table_5",
                        "a chosen builder is sent without rewriting its key");
                    status = new AgentCraftStatus { status = "ready", errands = true, supportsApproach = true, supportsGarden = true,
                        id = "approach", recipe = AgentErrandRequest.Recipe, item = "iron", source = 7, destination = 0,
                        lines = input["lines"].ToObject<ErrandLine[]>(), approachKind = (string)input["approachKind"],
                        approachKey = (string)input["approachKey"], canExecute = true };
                    break;
                case "garden":
                    gardenPreviews++;
                    Check((long)input["destination"] == 55 && (string)input["language"] == "ru" && input["source"] == null,
                        "garden preview contains a selected chest and locale");
                    status = new AgentCraftStatus { status = "ready", errands = true, supportsApproach = true, supportsGarden = true,
                        id = "garden", recipe = AgentGardenRequest.Recipe, item = AgentGardenRequest.Item, destination = 55,
                        lines = new ErrandLine[0], canExecute = true };
                    break;
                case "execute": executions++; status.status = "running"; status.canExecute = false; break;
            }
            return JsonConvert.SerializeObject(status);
        };
        var client = new AgentCraftClient(() => world, null, () => endpoint);
        var garden = new AgentGardenRequest { destination = 55, language = "ru" };
        client.Tick(1f);
        Check(client.Destinations("ru") == null && client.PreviewGarden(garden) == null &&
            destinationQueries == 0 && gardenPreviews == 0, "an older errand endpoint receives neither approach nor garden requests");
        status.supportsApproach = status.supportsGarden = true;
        client.Tick(2f);
        var idle = client.Status;
        var targets = client.Destinations("ru");
        Check(targets.Length == 1 && targets[0].key == "workarea/table_5" && targets[0].name == "Чертёжный стол" &&
            ReferenceEquals(client.Status, idle) && destinationQueries == 1,
            "loading possible destinations is read-only and preserves the current order");
        var errand = new AgentErrandRequest { source = 7, destination = 0, language = "ru", approachKind = targets[0].kind,
            approachKey = targets[0].key, lines = new[] { new ErrandLine { item = "iron", amount = 5, reserve = 1 } } };
        errand.destination = 55;
        Check(!errand.IsValid(), "the approach option belongs only to bag collection");
        errand.destination = 0;
        var quote = client.PreviewErrand(errand);
        Check(errand.Matches(quote) && quote.canExecute && executions == 0, "a scoped approach is part of the reviewed errand");
        status.approachKey = "another_table";
        client.Tick(3f);
        Check(!client.Command("execute", quote) && executions == 0, "a changed approach target invalidates the reviewed order");
        var gardenQuote = client.PreviewGarden(garden);
        Check(garden.Matches(gardenQuote) && gardenQuote.IsGarden && gardenPreviews == 1 && executions == 0,
            "garden preview does not require existing stock or start the action");
        status.destination = 56;
        client.Tick(4f);
        Check(!garden.Matches(client.Status) && !client.Command("execute", gardenQuote) && executions == 0,
            "garden action cannot go to a different chest after preview");
        gardenQuote = client.PreviewGarden(garden);
        Check(client.Command("execute", gardenQuote) && client.Status.IsActive && executions == 1 &&
            client.PreviewGarden(garden) == null, "garden uses the reviewed order token and shared execution gate");
    }

    static void CheckPreviewNavigation()
    {
        foreach (string recipe in new[] { AgentErrandRequest.Recipe, AgentGardenRequest.Recipe })
        {
            var status = new AgentCraftStatus { recipe = recipe, status = "preparing" };
            Check(status.IsPreviewingNotebookJob && status.IsBusy && !status.CanOpenNotebookOrder && !status.canExecute,
                "the pending preview belongs to its draft and has no separate order link");
            status.status = "ready";
            status.canExecute = true;
            Check(!status.IsPreviewingNotebookJob && !status.CanOpenNotebookOrder,
                "a reviewed plan awaits Execute in its draft instead of an active-order screen");
            status.status = "running";
            status.requested = true;
            status.canExecute = false;
            Check(status.CanOpenNotebookOrder, "running jobs can be reopened through the shared order link");
            status.status = "done";
            Check(status.CanOpenNotebookOrder, "the receipt remains reachable after the job ends");
        }
    }

    static void CheckErrandPlaces()
    {
        var choices = new[] { new ErrandPlaceChoice(0, "Сумка"),
            new ErrandPlaceChoice(17, "Ящик (Двор)"), new ErrandPlaceChoice(24, "Ящик (Огород)") };
        Check(ErrandPlaceChoice.Search(choices, true, 17, " сумка ").Single().Id == 0,
            "a matching bag is a full picker result even when no chest matches");
        Check(!ErrandPlaceChoice.Search(choices, false, 17, "Сумка").Any(), "a chest-only picker omits the bag");
        Check(ErrandPlaceChoice.Search(choices, true, 17, "Огород").Single().Id == 24,
            "a chest query hides the bag and matches the location");
        Check(ErrandPlaceChoice.Search(choices, true, 17, "").Select(choice => choice.Id).SequenceEqual(new long[] { 0, 24 }),
            "the picker never offers the endpoint already selected on the other side");
    }

    static void CheckErrandStock()
    {
        var first = new Store { id = "17", name = "Chest", zone = "Home", items = new List<ItemAmount> {
            new ItemAmount { id = "apple", count = 2 }, new ItemAmount { id = "apple", count = 5 },
            new ItemAmount { id = "nails", count = 3 } } };
        var second = new Store { id = "24", name = "Chest", zone = "Home", items = new List<ItemAmount> {
            new ItemAmount { id = "apple:2", count = 8 }, new ItemAmount { id = "nails", count = 1 } } };
        var snapshot = new GameSnapshot { stores = new List<Store> { first, second }, inventory = new List<ItemAmount> {
            new ItemAmount { id = "apple", count = 4 } } };
        var stock = new ErrandStockContext(new SnapshotInventory(snapshot), new Dictionary<long, Store> { { 17, first }, { 24, second } });
        Check(stock.Count(0, "apple") == 4 && stock.Count(17, "apple") == 7 && stock.Count(24, "apple") == 0,
            "use the exact bag or chest count, including duplicate stacks without substituting a quality variant");
        Check(stock.Count(null, "apple") == null && stock.Count(55, "apple") == null,
            "an unselected or missing endpoint never reports a false zero");
        var items = new[] { "apple", "nails" };
        Check(stock.MatchingPositions(17, items) == 2 && stock.MatchingPositions(24, items) == 1 && stock.MatchingPositions(0, items) == 1,
            "kit choices count stocked positions independently of item quantities");
        Check(ReferenceEquals(stock.Chest(17), first) && ReferenceEquals(stock.Chest(24), second),
            "two identically titled chests still keep their own stock and marker targets");
    }
}
