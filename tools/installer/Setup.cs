// Offline installer. Build with build.py. Does not launch Unity or modify saves.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

[assembly: AssemblyTitle("Keeper Assistant Setup")]
[assembly: AssemblyVersion("0.5.0.0")]

static partial class Setup {
    const string Game = "Graveyard Keeper.exe";
    const string Core = "BepInEx/core/BepInEx.dll";
    const string Folder = "BepInEx/plugins/KeeperAssistant/";
    internal const string Plugin = Folder + "KeeperAssistant.dll";
    internal const string Legacy = Folder + "KeeperLoader.dll";
    internal const string Manifest = Legacy + ".manifest.json";
    const string Data = "BepInEx/KeeperAssistant/";
    const string Host = "winhttp.dll";
    const string Name = "Keeper Assistant " + Build.Label;
    static string T(string ru, string en) {
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? ru : en;
    }
    static string Hash(byte[] bytes) {
        using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    static bool Local(string path) {
        if (String.IsNullOrEmpty(path) || !Path.IsPathRooted(path)) return false;
        if (Path.DirectorySeparatorChar == '/') return path.StartsWith("/");
        return Regex.IsMatch(path, @"^[A-Za-z]:[\\/]") &&
            new DriveInfo(Path.GetPathRoot(path)).DriveType == DriveType.Fixed;
    }
    static string ReadLocal(string path) {
        try {
            var f = new FileInfo(path);
            if (f.Exists && f.Length < 1024*1024) return File.ReadAllText(path);
        } catch (IOException) {} catch (UnauthorizedAccessException) {}
        return "";
    }
    internal static string FindSteam(string steam) {
        if (!Local(steam)) return null;
        var roots = new List<string> {steam};
        string vdf = ReadLocal(Path.Combine(steam, "steamapps/libraryfolders.vdf"));
        foreach (Match m in Regex.Matches(vdf, "(?im)^[ \\t]*\"path\"[ \\t]+\"([^\"\\r\\n]+)\""))
            roots.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string library in roots) {
            if (!Local(library)) continue;
            var apps = Path.Combine(library, "steamapps");
            string manifest = ReadLocal(Path.Combine(apps, "appmanifest_599140.acf"));
            string dir = Regex.Match(manifest, "(?im)^[ \\t]*\"installdir\"[ \\t]+\"([^\"\\r\\n]+)\"").Groups[1].Value;
            if (dir == "" || dir == "." || dir == ".." || dir.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
            string root = Path.GetFullPath(Path.Combine(apps, "common", dir));
            if (File.Exists(Path.Combine(root, Game))) found.Add(root);
        }
        return found.Count == 1 ? found.Single() : null;
    }
    static bool X86(string file) {
        using (var r = new BinaryReader(File.OpenRead(file))) {
            if (r.BaseStream.Length < 88 || r.ReadUInt16() != 0x5a4d) return false;
            r.BaseStream.Position = 60;
            int pe = r.ReadInt32();
            if (pe < 64 || pe > r.BaseStream.Length - 26) return false;
            r.BaseStream.Position = pe;
            if (r.ReadUInt32() != 0x4550 || r.ReadUInt16() != 0x14c) return false;
            r.BaseStream.Position = pe + 24;
            return r.ReadUInt16() == 0x10b;
        }
    }
    internal static bool CheckGame(string root) {
        if (!Local(root) || !File.Exists(Path.Combine(root, Game)) ||
            !File.Exists(Path.Combine(root, "Graveyard Keeper_Data/Managed/Assembly-CSharp.dll")))
            throw new IOException(T("Выбери папку установленной игры на локальном диске.", "Select the installed game on a local disk."));
        if (!X86(Path.Combine(root, Game)))
            throw new IOException(T("Нужна 32-битная версия игры для Windows.", "This installer needs the 32-bit Windows game."));
        InspectPaths(root);
        if (new[]{"version.dll", "dobby.dll", "doorstop_libs", "QMods", "MelonLoader"}
            .Any(s => File.Exists(Path.Combine(root,s)) || Directory.Exists(Path.Combine(root,s))))
            throw new IOException(T("Обнаружен другой загрузчик. Проверь папку игры.", "Another loader may be present. Check your game folder."));
        if (!new[]{"BepInEx", Host, "doorstop_config.ini", ".doorstop_version"}
            .Any(s => File.Exists(Path.Combine(root,s)) || Directory.Exists(Path.Combine(root,s)))) return true;
        string config = ReadLocal(Path.Combine(root,"doorstop_config.ini"));
        if (File.Exists(Path.Combine(root,Core)) && File.Exists(Path.Combine(root,Host)) &&
            File.Exists(Path.Combine(root,"BepInEx/core/BepInEx.Preloader.dll")) &&
            File.Exists(Path.Combine(root,"BepInEx/core/0Harmony.dll")) && X86(Path.Combine(root,Host)) &&
            Regex.IsMatch(config, @"(?im)^\s*enabled\s*=\s*true\s*$") &&
            Regex.IsMatch(config, @"(?im)^\s*target_assembly\s*=\s*BepInEx[\\/]core[\\/]BepInEx\.Preloader\.dll\s*$")) {
            var v = AssemblyName.GetAssemblyName(Path.Combine(root,Core)).Version;
            if (v.Major == 5 && v >= new Version(5,4,23,3)) return false;
        }
        throw new IOException(T("Найден другой или неполный загрузчик. Проверь BepInEx 5 x86.", "Unrecognized or incomplete loader. Check BepInEx 5 x86."));
    }
    static byte[] Resource(string name) {
        using (var stream = typeof(Setup).Assembly.GetManifestResourceStream(name))
        using (var bytes = new MemoryStream()) {
            if (stream == null) throw new InvalidDataException(name);
            stream.CopyTo(bytes);
            byte[] data = bytes.ToArray();
            if (Hash(data) != Build.Hashes[name]) throw new InvalidDataException(name);
            return data;
        }
    }

    internal static string Notices() {
        return Text(Resource("Notices.txt")).Replace("\r\n","\n").Replace("\n","\r\n");
    }
}
