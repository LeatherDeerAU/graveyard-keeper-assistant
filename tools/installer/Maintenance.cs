using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

static partial class Setup {
    const string State = Data + "setup/";
    internal const string Receipt = State + "installed.txt";
    internal const string Backup = State + "previous.bin";
    const string VersionPattern = @"[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}(?:-rc\.[0-9]{1,6})?";
    const int Limit = 32 * 1024 * 1024;

    static IOException Conflict() {
        return new IOException(T("Неизвестные или повреждённые файлы. Проверь установку и резервную копию.",
                                 "Unknown or inconsistent files. Check the installation and backup."));
    }
    static void CheckEntry(string path) {
        FileAttributes flags;
        try { flags = File.GetAttributes(path); }
        catch (FileNotFoundException) { return; }
        catch (DirectoryNotFoundException) { return; }
        if ((flags & FileAttributes.ReparsePoint) != 0)
            throw new IOException(T("Найдена ссылка. Установка остановлена.", "Linked file or directory. Setup stopped."));
        string name = Path.GetFileName(path);
        if (name.StartsWith("vortex.deployment", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("__folder_managed_by_vortex", StringComparison.OrdinalIgnoreCase))
            throw new IOException(T("Управляй этой установкой через Vortex.", "Manage this installation with Vortex."));
    }
    static void InspectPaths(string root) {
        foreach (var relative in new[]{"", "BepInEx", "BepInEx/core", "BepInEx/plugins", Data.TrimEnd('/'),
                                       Data+"runtime", State.TrimEnd('/'), Data+"current.txt", Receipt, Backup,
                                       Core, Host, "doorstop_config.ini", Game, "Graveyard Keeper_Data",
                                       "Graveyard Keeper_Data/Managed", "Graveyard Keeper_Data/Managed/Assembly-CSharp.dll"}) {
            string path = Path.Combine(root,relative);
            CheckEntry(path);
            if (Directory.Exists(path) && (relative == "" || relative == "BepInEx"))
                foreach (string entry in Directory.EnumerateFileSystemEntries(path))
                    if (Path.GetFileName(entry).IndexOf("vortex",StringComparison.OrdinalIgnoreCase)>=0) CheckEntry(entry);
        }
        var pending = new Stack<string>();
        var plugins = Path.Combine(root,"BepInEx/plugins");
        if (Directory.Exists(plugins)) pending.Push(plugins);
        while (pending.Count > 0) {
            foreach (var entry in Directory.EnumerateFileSystemEntries(pending.Pop())) {
                CheckEntry(entry);
                if (Directory.Exists(entry)) pending.Push(entry);
                else if (Regex.IsMatch(Path.GetFileName(entry), @"^Keeper(Assistant|Loader)\.dll$", RegexOptions.IgnoreCase)
                      && !new[]{Plugin,Legacy}.Any(p => String.Equals(Path.GetFullPath(Path.Combine(root,p)),Path.GetFullPath(entry),StringComparison.OrdinalIgnoreCase)))
                    throw new IOException(T("Найдена другая копия мода в plugins.", "Another copy exists under plugins."));
            }
        }
    }

    static byte[] Read(string root, string relative) {
        string path = Path.Combine(root,relative);
        CheckEntry(path);
        if (Directory.Exists(path)) throw Conflict();
        var file = new FileInfo(path);
        if (!file.Exists) return null;
        if (file.Length > Limit) throw Conflict();
        return File.ReadAllBytes(path);
    }
    static string Text(byte[] data) {
        return Encoding.UTF8.GetString(data ?? new byte[0]).TrimStart('\uFEFF').Trim();
    }
    static byte[] Bytes(string value) { return Encoding.UTF8.GetBytes(value); }

    // Only read metadata. Never load or execute another plugin in the installer.
    internal static string VersionOf(byte[] image) {
        if (image == null || image.Length < 2 || image[0] != 'M' || image[1] != 'Z') return null;
        var header = Regex.Match(Encoding.ASCII.GetString(image), "KA-BUNDLE-1 (" + VersionPattern +
            @") KeeperRuntime_[a-f0-9]{32}\.dll ([a-f0-9]{64}) ([0-9]{1,8})\n");
        if (!header.Success) return null;
        int offset = header.Index + header.Length, size = Int32.Parse(header.Groups[3].Value);
        if (size < 2 || size > image.Length-offset || image[offset]!='M' || image[offset+1]!='Z') return null;
        var binary = new byte[size];
        Buffer.BlockCopy(image,offset,binary,0,size);
        return Hash(binary) == header.Groups[2].Value ? header.Groups[1].Value : null;
    }
    static Version Ordered(string label) {
        var parts = label.Split('-');
        return new Version(parts[0] + "." + (parts.Length == 1 ? "2147483647" : parts[1].Substring(3)));
    }
    static string ValidateLegacy(string root, byte[] loader, byte[] manifest) {
        string json = Regex.Replace(Text(manifest), @"\s", "");
        if (loader == null || json != "{\"markerVersion\":1,\"sha256\":\""+Hash(loader)+"\"}") throw Conflict();
        string marker = Text(Read(root,Data+"current.txt"));
        var m = Regex.Match(marker, @"^(KeeperRuntime_[0-9a-f]{32}\.dll) ([0-9a-f]{64})$");
        if (!m.Success) throw Conflict();
        var runtime = Read(root,Data+"runtime/"+m.Groups[1].Value);
        if (runtime == null || Hash(runtime) != m.Groups[2].Value) throw Conflict();
        return marker;
    }
    internal class Plan {
        public bool CoreNeeded;
        public string Current, Primary, Previous, Fingerprint;
        public byte[] Active, OldHost, OldManifest, Saved;
        public bool CanRemove { get { return Active != null && VersionOf(Active) != null; } }
    }
    static byte[] Snapshot(string root, Plan plan) {
        if (plan.Active != null) return plan.Active;
        var marker = ValidateLegacy(root,plan.OldHost,plan.OldManifest);
        return Bytes("split\n"+marker+"\n"+Convert.ToBase64String(plan.OldHost)+"\n"+Convert.ToBase64String(plan.OldManifest));
    }
    static string Restore(string root, byte[] saved, Dictionary<string,byte[]> files) {
        string previous = VersionOf(saved);
        if (previous != null) {
            files[Plugin] = saved;
            files[Receipt] = Bytes(previous+" "+Hash(saved)+" -");
            return previous;
        }
        string[] fields = Text(saved).Split('\n');
        if (fields.Length != 4 || fields[0] != "split") throw Conflict();
        files[Legacy] = Convert.FromBase64String(fields[2]);
        files[Manifest] = Convert.FromBase64String(fields[3]);
        if (ValidateLegacy(root,files[Legacy],files[Manifest]) != fields[1]) throw Conflict();
        files[Plugin] = files[Receipt] = null;
        return T("старая сборка", "split build");
    }

    internal static Plan Inspect(string root) {
        var p = new Plan { CoreNeeded=CheckGame(root), Active=Read(root,Plugin), OldHost=Read(root,Legacy),
                           OldManifest=Read(root,Manifest), Saved=Read(root,Backup) };
        byte[] receipt = Read(root,Receipt);
        var record = Regex.Match(Text(receipt), "^("+VersionPattern+") ([0-9a-f]{64}) (-|[0-9a-f]{64})$");
        if (receipt != null && !record.Success) throw Conflict();
        if ((p.Saved == null ? "-" : Hash(p.Saved)) != (record.Success ? record.Groups[3].Value : "-")) throw Conflict();
        if (p.Saved != null) p.Previous = Restore(root,p.Saved,new Dictionary<string,byte[]>());
        string version = VersionOf(p.Active);
        if (p.OldHost != null || p.OldManifest != null) {
            if (receipt != null || p.Active != null) throw Conflict();
            ValidateLegacy(root,p.OldHost,p.OldManifest);
            p.Current = T("старая сборка", "split build");
            p.Primary = "migrate";
        } else if (version != null) {
            if (record.Success && (version != record.Groups[1].Value || Hash(p.Active) != record.Groups[2].Value))
                throw Conflict();
            p.Current = version;
            int order = Ordered(version).CompareTo(Ordered(Build.Label));
            p.Primary = order < 0 ? "update" : order == 0 ? "repair" : null;
        } else if (record.Success) {
            // A missing file can be restored. Do not silently overwrite an unrecognized DLL.
            if (p.Active != null) throw Conflict();
            p.Current = record.Groups[1].Value;
            p.Primary = p.Current == Build.Label ? "repair" : null;
        } else {
            if (p.Active != null) throw Conflict();
            p.Primary = "install";
        }
        p.Fingerprint = String.Join("|",new[]{p.Active,p.OldHost,p.OldManifest,p.Saved,receipt,Read(root,Data+"current.txt")}
            .Select(b=>b==null?"-":Hash(b))) + p.CoreNeeded;
        return p;
    }

    internal static void Apply(string root, Plan expected, string action) {
        var plan = Inspect(root);
        if (plan.Fingerprint != expected.Fingerprint || String.IsNullOrEmpty(action)) throw Conflict();
        var changes = new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        if (action == "remove" && plan.CanRemove) {
            changes[Plugin] = changes[Receipt] = changes[Backup] = null;
        } else if (action == "rollback" && plan.Previous != null) {
            Restore(root,plan.Saved,changes);
            changes[Backup] = null;
        } else if (action == plan.Primary) {
            if (plan.CoreNeeded)
                foreach (string path in Build.Framework) changes.Add(path, Resource(path));
            changes.Add(Plugin, Resource(Plugin));
            if (VersionOf(changes[Plugin]) != Build.Label) throw Conflict();
            byte[] saved = plan.Saved;
            if (action == "migrate" || action == "update" ||
                (action == "repair" && plan.Active != null && !plan.Active.SequenceEqual(changes[Plugin]))) {
                saved = Snapshot(root,plan);
                changes[Backup] = saved;
            }
            if (action == "migrate") changes[Legacy] = changes[Manifest] = null;
            changes[Receipt] = Bytes(Build.Label+" "+Hash(changes[Plugin])+" "+(saved==null?"-":Hash(saved)));
        } else throw Conflict();
        Commit(root,changes);
    }
}
