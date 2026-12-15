using System;
using System.IO;
using System.Linq;
using System.Reflection;

// Run under the Windows .NET Framework. Load only the synthetic installer
// just built by smoke.py, and keep the interactive WinForms entry point closed.
internal static class NativeSetupSmoke
{
    static int Main(string[] args)
    {
        if (Environment.Version.Major != 4)
            throw new InvalidOperationException("Expected Windows .NET Framework 4");
        string game = args[1];
        string plugin = Path.Combine(game, "BepInEx/plugins/KeeperAssistant/KeeperAssistant.dll");
        string state = Path.Combine(game, "BepInEx/KeeperAssistant/user-state/settings.json");
        string save = Path.Combine(game, "fixture-save.dat");
        File.WriteAllText(save, "preserve save");
        var setup = Assembly.LoadFile(args[0]).GetType("Setup", true);
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var inspect = setup.GetMethod("Inspect", flags);
        var apply = setup.GetMethod("Apply", flags);
        apply.Invoke(null, new object[] { game, inspect.Invoke(null, new object[] { game }), "install" });
        if (!File.ReadAllBytes(plugin).SequenceEqual(File.ReadAllBytes(args[2])))
            throw new InvalidDataException("Setup installed a different DLL");
        Directory.CreateDirectory(Path.GetDirectoryName(state));
        File.WriteAllText(state, "preserve settings");
        apply.Invoke(null, new object[] { game, inspect.Invoke(null, new object[] { game }), "remove" });
        if (File.Exists(plugin) || File.ReadAllText(state) != "preserve settings" || File.ReadAllText(save) != "preserve save")
            throw new InvalidDataException("Setup removal changed unexpected files");
        Console.WriteLine("PASS Windows .NET Framework: install and remove with the actual Setup assembly");
        return 0;
    }
}
