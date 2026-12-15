using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KeeperAssistantMod.Localization;
using KeeperAssistantMod.Features.Quests;

class LanguagePackTests
{
    static void Check(bool success, string scenario)
    {
        if (!success) throw new Exception(scenario);
    }

    static void Main()
    {
        Check(ModText.Get(null, "ru") == "" && ModText.Get("unknown.key", "en") == "unknown.key", "Missing keys are safe");
        Check(ModText.Get("now.day", "ru", 1) == "now.day" && ModText.Get("now.day", "en", (object[])null) != null,
            "Incomplete arguments do not break rendering");
        Check(ModText.Get("goals.title", "ru-" + new string('-', 20000)) == "Цели", "Malformed locale is bounded");
        var repo = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        while (repo != null && !File.Exists(Path.Combine(repo.FullName, "Sources.props"))) repo = repo.Parent;
        Check(repo != null, "Locate the repository template");
        var template = ModText.ReadPack(Path.Combine(repo.FullName, "translations", "en.template.json"), warning => { throw new Exception(warning); });
        var english = ModText.EnglishTemplate();
        Check(template.Count == english.Count && english.All(pair => template.ContainsKey(pair.Key) &&
            template[pair.Key] == pair.Value && ModText.Contains(pair.Key)), "Refresh translations/en.template.json after editing English strings");
        Console.WriteLine("Built-in EN and RU: {0} keys each", english.Count);
        foreach (var file in Directory.GetFiles(Path.Combine(repo.FullName, "translations"), "*.json"))
        {
            if (Path.GetFileName(file) == "en.template.json") continue;
            var pack = ModText.ReadPack(file, warning => { throw new Exception(warning); });
            int unchanged = pack.Count(pair => english[pair.Key] == pair.Value);
            Console.WriteLine("{0}: {1}/{2} supplied, {3} missing, {4} identical to EN",
                Path.GetFileName(file), pack.Count, english.Count, english.Count - pack.Count, unchanged);
        }
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "keeper-languages-" + Guid.NewGuid().ToString("N")));
        try
        {
            File.WriteAllText(Path.Combine(dir.FullName, "fr.json"),
                "{\"goals.title\":\"Objectifs\",\"goals.takeN\":\"Prendre {0}\",\"guide.player_main.1\":\"Rentrer\",\"dialogue.merchantClotho\":\"La sorcière\"}");
            File.WriteAllText(Path.Combine(dir.FullName, "fr-CA.json"), "{\"goals.title\":\"Buts\"}");
            File.WriteAllText(Path.Combine(dir.FullName, "de.json"), "{\"goals.takeN\":\"Nehmen {1}\"}");
            File.WriteAllText(Path.Combine(dir.FullName, "it.json"), "{\"unknown\":\"test\",\"goals.title\":\"Obiettivi\",\"item.anyQuality\":\"qualsiasi qualità\"}");
            File.WriteAllText(Path.Combine(dir.FullName, "es.json"), "{\"goals.title\":\"A\",\"goals.title\":\"B\"}");
            File.WriteAllText(Path.Combine(dir.FullName, "pt.json"), "{");
            var log = new List<string>();
            var silentPack = ModText.ReadPack(Path.Combine(dir.FullName, "it.json"), null);
            Check(!silentPack.ContainsKey("unknown") && silentPack["goals.title"] == "Obiettivi", "Skip obsolete keys without a warning callback");
            ModText.LoadPacks(dir.FullName, log.Add);
            Check(log.Count == 4 && log.Any(w => w.Contains("it.json") && w.Contains("unknown")), "Warn about the obsolete key");
            Check(ModText.Get("goals.title", "it") == "Obiettivi", "Keep recognized entries from the same file");
            Check(ModText.Get("obsolete.{key}", "it", 1) == "obsolete.{key}", "Missing key survives formatting");
            Check(KeeperRecipes.Title("Vino · qualsiasi qualità · ★") == "Vino", "Strip quality suffix from a custom language pack");
            Check(ModText.Get("goals.title","FR_ca") == "Buts", "Regional override");
            Check(ModText.Get("goals.takeN","fr-CA",3) == "Prendre 3", "Parent and placeholder");
            Check(ModText.Get("goals.title","fr-FR") == "Objectifs", "Base locale from game settings");
            Check(ModText.Get("npc.section","fr") == ModText.Get("npc.section","en"), "Missing English fallback");
            Check(!ModText.HasPack("de") && !ModText.HasPack("es") && !ModText.HasPack("pt"), "Reject invalid placeholders, duplicate keys and malformed JSON");
            Check(ModText.Get("goals.title","ru_RU") == ModText.Get("goals.title","ru"), "Russian regional fallback");
            var guides = new QuestGuideService(id => id);
            Check(guides.Reference("player_main","fr").title == "Rentrer", "Quest reference follows locale");
            var summary = new DialogueLine(null, "dialogue.merchantClotho", null, "summary").Resolve(null);
            Check(summary.DisplayText("fr") == "La sorcière", "Authored dialogue follows locale");
            var native = new DialogueLine("node","key",null,"line").Resolve(k => "Native line");
            Check(native.DisplayText("fr") == "Native line", "Native dialogue from game");
            Console.WriteLine("Language pack integration checks passed.");
        }
        finally { Directory.Delete(dir.FullName, true); }
    }
}
