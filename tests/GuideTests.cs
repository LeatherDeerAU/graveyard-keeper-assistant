using KeeperAssistantMod.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Localization;
using KeeperAssistantMod.Features.Recipes;

public static class GuideTests
{
    static int tests;
    static void Assert(bool condition, string name)
    {
        if (!condition)
            throw new Exception(name);
        tests++;
        Console.WriteLine("PASS " + name);
    }
    public static int Main()
    {
        var assistant = new KeeperAssistantMod.Features.Quests.QuestGuideService(id => KeeperText.Quality(id, id));
        Assert(assistant.Guides.Count == 22, "all 22 guides retained");
        foreach (var language in new[] { "ru", "en" })
        {
            var needs = GuideKnowledge.Create(language)["inquisitor_tent"].needs;
            Assert(needs.Count == 3 && needs.ContainsKey("wooden_plank") && needs["wooden_plank"] == 15
                && needs["rope_hemp"] == 5 && needs["nails"] == 20, "place_tent_and_stall ingredients " + language);
        }
        var tent = new TaskInfo { id = "inquisitor_tent", npc = "npc_inquisitor", state = "Visible" };
        var materials = new GameSnapshot();
        materials.tasks.Add(tent);
        materials.inventory.Add(new ItemAmount { id = "rope_hemp", count = 5 });
        materials.inventory.Add(new ItemAmount { id = "wooden_plank", count = 15 });
        materials.inventory.Add(new ItemAmount { id = "nails", count = 20 });
        Assert(assistant.Assess(tent, materials).materialsReady, "tent recognises the planks in the bag");
        foreach (var entry in assistant.Guides)
        {
            var g = entry.Value;
            Assert(g.steps.Length >= 1 && g.steps.Length <= 5 && g.steps.All(line => !line.Contains("не подходят") && !line.Contains("не заменяют") && !line.Contains("Альтернатива") && !line.Contains("поручени")), "action-only steps " + entry.Key);
        }
        Assert(assistant.Guides["s_ev_6_rose_vampire"].steps.Length == 1 && assistant.Guides["s_ev_6_fs_vampire"].steps.Length == 1 && assistant.Guides["s_ev_6_chain_vampire"].steps.Length == 1, "witness routes one conversation");
        Assert(assistant.Guides["snake_blood"].conditions.Any(line => line.Contains("немытыми")) && assistant.Guides["merchant_curse"].conditions.Any(line => line.Contains("Клото")), "handoff constraints retained");
        Assert(assistant.Guides["astrologer_acid"].variants.Length == 1 && assistant.Guides["inquisitor_tent"].notes.Length == 2, "alternatives and warnings separate");
        var s = new GameSnapshot();
        var gerry = new TaskInfo { id = "dlc_souls_s1", state = "Visible", npc = "player" };
        s.tasks.Add(gerry);
        s.tasks.Add(new TaskInfo { id = "dlc_souls_s1", npc = "player", state = "Complete" });
        Assert(assistant.Assess(gerry, s).completed && !assistant.IsActive(gerry, s), "GK08 completed yet visible excluded from active advice");
        // Every game poll publishes a fresh completed snapshot.
        s = new GameSnapshot();
        s.tasks.Add(gerry);
        s.inventory.Add(new ItemAmount { id = "cup_beer:1", count = 1 });
        s.inventory.Add(new ItemAmount { id = "sand_river", count = 1 });
        Assert(assistant.Assess(gerry, s).materialsReady && !assistant.Assess(gerry, s).completed && assistant.GerryProgress(s).currentStep == 3, "prepared Gerry items do not claim completion");
        var curse = new TaskInfo { id = "merchant_curse", state = "Visible" };
        s.inventory.Add(new ItemAmount { id = "taste_booster:alchemy_1_spice", count = 1 });
        Assert(assistant.NextAction(assistant.Guides[curse.id], s).StartsWith("◇") && assistant.Guides[curse.id].conditions.Length > 0, "ready materials retain conditional source");
        Assert(KeeperText.Quality("beer:1", "Пиво") == "Пиво · ★" && KeeperText.Quality("beer:2", "Пиво") == "Пиво · ★★" && KeeperText.Quality("beer:3", "Пиво") == "Пиво · ★★★", "one quality notation");
        Assert(KeeperText.NPCName("unknown", id => id) == "Неизвестный персонаж", "unknown NPC fallback");
        Assert(KeeperText.NPCName("npc_bishop", id => id) == "Епископ", "known fallback when localization missing");
        Assert(KeeperText.NPCName("npc_bishop", id => "Bishop") == "Bishop" && KeeperText.NPCName("npc_bishop", id => "Епископ") == "Епископ", "locale changes do not retain old label");
        Assert(KeeperText.NPCName(null, id => { throw new Exception("must not call"); }) == "Неизвестный персонаж", "null NPC no localization call");
        var fresh = new GameSnapshot();
        var request = new TaskInfo { id = "dlc_souls_s1", state = "Visible", text = "Journal objective" };
        Assert(assistant.CurrentTaskNeeds(request, fresh).Keys.SequenceEqual(new[] { "cup_beer:1" }), "first Gerry step hides future sand");
        fresh.inventory.Add(new ItemAmount { id = "cup_beer:1", count = 1 });
        Assert(assistant.CurrentTaskNeeds(request, fresh).Keys.SequenceEqual(new[] { "sand_river" }), "second Gerry step only shows sand");
        Assert(assistant.GerryProgress(fresh).steps.All(step => step.status != "complete"), "prepared beer is not completed history");
        fresh.inventory.Add(new ItemAmount { id = "sand_river", count = 1 });
        Assert(assistant.CurrentTaskNeeds(request, fresh).Count == 2, "handoff retains both required items");
        foreach (var id in new[] { "merchant_curse", "horadric_stampedmeat", "player_main" })
        {
            var untracked = new TaskInfo { id = id, text = "Current journal objective" };
            Assert(assistant.CurrentTaskTitle(untracked, fresh) == untracked.text && assistant.CurrentTaskNeeds(untracked, fresh).Count == 0, "untracked route hides future requirements " + id);
        }
        Assert(assistant.CurrentTaskNeeds(new TaskInfo { id = "astrologer_acid" }, fresh).ContainsKey("acid"), "direct request retains material shortcut");
        Assert(KeeperText.Journal("Достичь 5(wskull) на Кладбище.") == "Достичь 5 ед. качества на Кладбище.", "journal graveyard rating token");
        Assert(KeeperText.Journal("Встретиться в (d2) на Ведьминой Горе.") == "Встретиться в день Гнева на Ведьминой Горе.", "journal inquisitor weekday token");
        Assert(KeeperText.Journal("Поговорить с Торговцем в (d4).") == "Поговорить с Торговцем в день Чревоугодия.", "journal merchant weekday token");
        Assert(KeeperText.Journal("5 (wskull), (wskull), (other), (2)") == "5 ед. качества, качество, (other), (2)", "journal preserves unknown tokens and ordinary parentheses");
        Assert(KeeperText.Journal(null) == "" && KeeperText.Journal("Принести вино") == "Принести вино", "journal null and plain text");
        Console.WriteLine(tests + " guide assertions passed");
        return 0;
    }
}
