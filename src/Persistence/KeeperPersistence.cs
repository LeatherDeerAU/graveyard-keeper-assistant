using KeeperAssistantMod.Persistence;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Event-driven atomic writes. Never called by candidate Initialize.
public sealed class KeeperPersistence
{
    readonly string root;
    readonly Func<string> language;
    public readonly System.Collections.Generic.HashSet<string> BlockedAddresses = new System.Collections.Generic.HashSet<string>();
    string errorKey, errorDetail, backupDetail;
    public string ArchivedPlan;
    public string Error
    {
        get
        {
            if (errorKey == null) return null;
            return Text(errorKey) + (errorDetail == null ? "" : ": " + errorDetail)
                + (backupDetail == null ? "" : ". " + Text("persistence.archiveFailed") + ": " + backupDetail);
        }
    }
    public bool DocumentBlocked, SettingsBlocked;
    public bool NeedsInitialSave;
    public KeeperPersistence(string assistantRoot, Func<string> language = null)
    {
        root = Path.Combine(assistantRoot, "user-state");
        this.language = language ?? (() => null);
    }
    string Text(string key) { return KeeperAssistantMod.Localization.ModText.Get(key, language()); }
    void SetError(string key, string detail = null)
    {
        errorKey = key;
        errorDetail = detail;
        backupDetail = null;
    }
    void ClearError(string key)
    {
        if (errorKey == key) SetError(null);
    }
    public static string Address(string folder, string slot)
    {
        if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(slot) || slot.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Path.GetFileName(slot) != slot)
            throw new ArgumentException("Unknown save slot");
        string address = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + "/" + slot;
        if (Path.DirectorySeparatorChar == '\\')
            address = address.ToLowerInvariant();
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(address))).Replace("-", "").ToLowerInvariant();
    }
    public string PlanPath(string address)
    {
        if (string.IsNullOrEmpty(address) || address.Length != 64 || address.Any(c => !Uri.IsHexDigit(c)))
            throw new ArgumentException("Invalid plan address");
        return Path.Combine(Path.Combine(root, "plans"), address + ".json");
    }
    public static void Write(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            if (File.Exists(path))
                File.Replace(tmp, path, null);
            else
                File.Move(tmp, path);
        }
        finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
    }
    public static string Archive(string path, string kind)
    {
        string target = path + "." + kind + "-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff") + "-" + Guid.NewGuid().ToString("N");
        File.Copy(path, target, false);
        return target;
    }
    T Read<T>(string path, Action<T> validate, out bool blocked) where T : class
    {
        blocked = false;
        if (!File.Exists(path))
            return null;
        try
        {
            var raw = File.ReadAllText(path);
            var obj = JObject.Parse(raw);
            int schema = (int?)obj["schemaVersion"] ?? 0;
            if (schema > KeeperPlanState.Version || ((int?)obj.SelectToken("storageMeta.version") ?? 2) > 2)
            {
                blocked = true;
                SetError("persistence.futureFile");
                return null;
            }
            var value = obj.ToObject<T>();
            if (value == null)
                throw new InvalidDataException("Empty document");
            validate(value);
            return value;
        }
        catch (Exception ex)
        {
            SetError("persistence.readFailed", ex.Message);
            try
            {
                Archive(path, "corrupt");
            }
            catch (Exception backup) { blocked = true; backupDetail = backup.Message; }
            return null;
        }
    }
    public KeeperPlanState.Settings LoadSettings()
    {
        return Read<KeeperPlanState.Settings>(Path.Combine(root, "settings.json"), s =>
        {
            if (s.schemaVersion != KeeperPlanState.Version || s.activeTab < NotebookTab.Now || s.activeTab > NotebookTab.Inventory || s.recipePane < 0 || s.recipePane > 2 || float.IsNaN(s.x) || float.IsInfinity(s.x) || float.IsNaN(s.y) || float.IsInfinity(s.y))
                throw new InvalidDataException("Invalid settings");
            KeeperDisplay.Validate(s);
            if (s.goalHud == null) s.goalHud = new KeeperAssistantMod.Features.Goals.GoalHudSettings();
            s.goalHud.Normalize();
        }, out SettingsBlocked) ?? new KeeperPlanState.Settings();
    }
    public KeeperPlanState.Document Load(string address, string slot, int seed)
    {
        SetError(null);
        ArchivedPlan = null;
        DocumentBlocked = false;
        string path = PlanPath(address);
        var doc = Read<KeeperPlanState.Document>(path, d =>
        {
            KeeperPlanState.Validate(d);
            if (d.saveAddressHash != address || d.slotLabel != slot)
                throw new InvalidDataException("Plan belongs to another slot");
        }, out DocumentBlocked);
        if (DocumentBlocked)
            BlockedAddresses.Add(address);
        if (doc != null && doc.dungeonSeed != seed)
        {
            try
            {
                ArchivedPlan = Archive(path, "world");
                SetError("persistence.worldChanged");
            }
            catch (Exception ex) { DocumentBlocked = true; BlockedAddresses.Add(address); SetError("persistence.worldArchiveFailed", ex.Message); }
            doc = null;
        }
        NeedsInitialSave = doc == null && !DocumentBlocked;
        if (ArchivedPlan == null)
            FindArchive(address);
        return doc ?? new KeeperPlanState.Document { saveAddressHash = address, slotLabel = slot, dungeonSeed = seed };
    }
    public bool Save(KeeperPlanState.Document doc)
    {
        if (BlockedAddresses.Contains(doc.saveAddressHash))
            return false;
        try
        {
            KeeperPlanState.Validate(doc);
            Write(PlanPath(doc.saveAddressHash), JsonConvert.SerializeObject(doc, Formatting.Indented));
            ClearError("persistence.saveFailed");
            return true;
        }
        catch (Exception ex) { SetError("persistence.saveFailed", ex.Message); return false; }
    }
    public bool SaveSettings(KeeperPlanState.Settings settings)
    {
        if (SettingsBlocked)
            return false;
        try
        {
            Write(Path.Combine(root, "settings.json"), JsonConvert.SerializeObject(settings, Formatting.Indented));
            ClearError("persistence.settingsFailed");
            return true;
        }
        catch (Exception ex) { SetError("persistence.settingsFailed", ex.Message); return false; }
    }
    public bool RecoverLegacy(string payload)
    {
        try
        {
            Write(Path.Combine(root, "legacy-" + Guid.NewGuid().ToString("N") + ".json"), payload);
            ClearError("persistence.legacyFailed");
            return true;
        }
        catch (Exception ex) { SetError("persistence.legacyFailed", ex.Message); return false; }
    }
    public bool Reset(KeeperPlanState.Document active, out KeeperPlanState.Document fresh)
    {
        fresh = null;
        if (BlockedAddresses.Contains(active.saveAddressHash))
            return false;
        try
        {
            string path = PlanPath(active.saveAddressHash), working = JsonConvert.SerializeObject(active, Formatting.Indented);
            if (File.Exists(path))
            {
                string archived = Archive(path, "reset");
                // Preserve both the original bytes and any unsaved working changes.
                if (File.ReadAllText(path) != working)
                    Write(archived + ".working", working);
            }
            else
                Write(path + ".reset-" + Guid.NewGuid().ToString("N"), working);
            var next = new KeeperPlanState.Document { saveAddressHash = active.saveAddressHash, slotLabel = active.slotLabel, dungeonSeed = active.dungeonSeed, revision = active.revision + 1 };
            if (!Save(next))
                return false;
            fresh = next;
            ClearError("persistence.resetFailed");
            return true;
        }
        catch (Exception ex) { SetError("persistence.resetFailed", ex.Message); return false; }
    }
    public KeeperPlanState.Document ReadArchive()
    {
        if (string.IsNullOrEmpty(ArchivedPlan))
            return null;
        var doc = JsonConvert.DeserializeObject<KeeperPlanState.Document>(File.ReadAllText(ArchivedPlan));
        KeeperPlanState.Validate(doc);
        return doc;
    }
    public void FindArchive(string address)
    {
        string path = PlanPath(address), parent = Path.GetDirectoryName(path);
        if (Directory.Exists(parent))
            ArchivedPlan = Directory.GetFiles(parent, Path.GetFileName(path) + ".world-*").OrderByDescending(p => p, StringComparer.Ordinal).FirstOrDefault();
    }
    public KeeperPlanState.Document FindUnbound()
    {
        if (!Directory.Exists(root))
            return null;
        foreach (var path in Directory.GetFiles(root, "legacy-*.json").OrderByDescending(p => File.GetLastWriteTimeUtc(p)))
        {
            try
            {
                var session = KeeperPlanState.Decode(File.ReadAllText(path));
                if (session.saveDocument != null && session.saveDocument.saveAddressHash == null)
                    return session.saveDocument;
            }
            catch { }
        }
        return null;
    }
}
