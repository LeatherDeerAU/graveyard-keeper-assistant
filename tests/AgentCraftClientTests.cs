using System;
using System.Collections.Generic;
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
        Console.WriteLine("Passed " + checks + " Agent craft client checks.");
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
}
