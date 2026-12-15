using System;
using System.IO;
using System.Text;
using KeeperAssistantMod.Localization;
using Newtonsoft.Json;

class LanguageTool
{
    static int Main(string[] args)
    {
        try
        {
            var template = ModText.EnglishTemplate();
            if (args[0] == "export")
                File.WriteAllText(args[1], JsonConvert.SerializeObject(template, Formatting.Indented) + "\n", new UTF8Encoding(false));
            else
            {
                var pack = ModText.ReadPack(args[1], Console.Error.WriteLine);
                Console.WriteLine("{0}/{1} keys supplied, {2} use fallback.", pack.Count, template.Count, template.Count - pack.Count);
            }
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}
