using System;
using System.IO;
using System.Reflection;
using System.Linq;

class Tests {
    static string Root;
    const string Game="Graveyard Keeper.exe";
    static string Create(string library) {
        string apps=Path.Combine(Root,library,"steamapps");
        string dir=Path.Combine(apps,"common","Graveyard Keeper");
        Directory.CreateDirectory(Path.Combine(dir,"Graveyard Keeper_Data/Managed"));
        File.WriteAllText(Path.Combine(dir,"Graveyard Keeper_Data/Managed/Assembly-CSharp.dll"),"fixture");
        File.WriteAllText(Path.Combine(apps,"appmanifest_599140.acf"),"\"installdir\" \"Graveyard Keeper\"");
        File.Copy(Path.Combine(Root,"test-bep.dll"),Path.Combine(dir,Game));
        return dir;
    }
    static void Check(bool ok,string s) {if(!ok) throw new Exception(s);Console.WriteLine("OK "+s);}
    static void Reject(string path,string reason) {
        try { Setup.Inspect(path); } catch (IOException) {Console.WriteLine("OK blocked "+reason); return;}
        throw new Exception(reason);
    }
    static void Main(string[] args) {
        var resources = SetupResources.Hashes(args[1]);
        Check(resources.Count == Build.Hashes.Count && Build.Hashes.All(entry =>
            resources.ContainsKey(entry.Key) && resources[entry.Key] == entry.Value),
            "WinForms EXE resources match tested payload");
        Root=args[0];
        string notices = Setup.Notices();
        Check(notices.Contains("GNU LESSER GENERAL PUBLIC LICENSE") && notices.Contains("UnityDoorstop")
              && notices.Contains("Copyright (c) 2018 Bepis"), "offline licenses");
        Check(Assembly.GetExecutingAssembly().GetManifestResourceNames().OrderBy(x=>x)
              .SequenceEqual(Build.Hashes.Keys.OrderBy(x=>x)), "only declared resources");
        string steam=Path.Combine(Root,"Steam");
        Directory.CreateDirectory(Path.Combine(steam,"steamapps"));
        string clean=Create("Библиотека игр");
        string libraryPath=Path.Combine(Root,"Библиотека игр").Replace(@"\", @"\\");
        File.WriteAllText(Path.Combine(steam,"steamapps/libraryfolders.vdf"),"\"path\" \""+libraryPath+"\"");
        string found=Setup.FindSteam(steam);
        string expected=Path.GetFullPath(clean);
        Check(found==expected,"Steam second library, spaces and Cyrillic. Expected: "+expected+"; found: "+found);
        string other=Create("Steam");
        Check(Setup.FindSteam(steam)==null,"multiple copies require manual choice");
        Check(Setup.CheckGame(clean),"fresh");
        foreach (string key in new[]{"winhttp.dll",Setup.Plugin}) {
            string saved = Build.Hashes[key];
            try {
                Build.Hashes[key] = "incorrect";
                Apply(clean,"install");
                throw new Exception("accepted corrupted resource");
            } catch (InvalidDataException) {
                Check(!Directory.Exists(Path.Combine(clean,"BepInEx")) && !File.Exists(Path.Combine(clean,"winhttp.dll")),
                      "corrupt payload stops before writes "+key);
            } finally { Build.Hashes[key] = saved; }
        }
        Apply(clean, "install");
        string old=Create("Existing");
        foreach (var f in Directory.GetFiles(clean,"*",SearchOption.AllDirectories)) {
            string rel=Path.GetRelativePath(clean,f);
            if(rel.Contains("KeeperAssistant")|| File.Exists(Path.Combine(old,rel)))continue;
            string dest=Path.Combine(old,rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)); File.Copy(f,dest);
        }
        var bep=AssemblyName.GetAssemblyName(Path.Combine(old,"BepInEx/core/BepInEx.dll"));
        Console.WriteLine(bep.FullName);
        Check(!Setup.CheckGame(old),"existing BepInEx x86");
        Directory.CreateDirectory(Path.Combine(old,"BepInEx/plugins"));
        Directory.CreateDirectory(Path.Combine(old,"BepInEx/config"));
        File.WriteAllText(Path.Combine(old,"BepInEx/config/BepInEx.cfg"), "custom");
        File.WriteAllText(Path.Combine(old,"BepInEx/plugins/Other.dll"), "preserve");
        File.WriteAllText(Path.Combine(old,"changelog.txt"), "preserve");
        string duplicate=Path.Combine(old,"BepInEx/plugins/KeeperLoader.dll");
        File.WriteAllText(duplicate, "other");
        try { Setup.Inspect(old); throw new Exception("installed over existing plugin"); }
        catch(IOException){ Check(File.ReadAllText(duplicate)=="other","blocked existing loose plugin"); }
        File.Delete(duplicate);
        Apply(old, "install");
        Check(File.ReadAllText(Path.Combine(old,"BepInEx/config/BepInEx.cfg"))=="custom","custom config preserved");
        File.WriteAllText(Path.Combine(other,"winhttp.dll"), "other");
        Reject(other,"unrecognized loader");
        Check(File.ReadAllText(Path.Combine(other,"winhttp.dll"))=="other","untouched");
        string foreign=Create("WrongArch");
        var exe=File.ReadAllBytes(Path.Combine(foreign,Game));
        int offset=BitConverter.ToInt32(exe,60)+4;
        exe[offset]=0x64;exe[offset+1]=0x86; File.WriteAllBytes(Path.Combine(foreign,Game),exe);
        Reject(foreign,"x64");
        string blocked=Create("LateIOFailure");
        Setup.FailOn="winhttp.dll";
        try {Apply(blocked, "install");throw new Exception("injection missed");}
        catch(IOException){ Check(!Directory.Exists(Path.Combine(blocked,"BepInEx")) && !File.Exists(Path.Combine(blocked,"doorstop_config.ini")) && !File.Exists(Path.Combine(blocked,".doorstop_version")),"rollback after late failure"); }
        Setup.FailOn=null;
        if (!OperatingSystem.IsWindows()) {
        string linked=Create("Linked");
        Directory.CreateSymbolicLink(Path.Combine(linked,"BepInEx"),old);
        Reject(linked,"linked directory");
        }
        Reject(steam,"missing game");
        string plugin=Path.Combine(old,Setup.Plugin), backup=Path.Combine(old,Setup.Backup);
        string data=Path.Combine(old,"BepInEx/KeeperAssistant");
        string state=Path.Combine(data,"user-state/settings.json");
        string language=Path.Combine(data,"languages/test.json");
        foreach (string path in new[]{state,language}) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,"preserve");
        }
        var original=File.ReadAllBytes(plugin);
        Check(Setup.VersionOf(original)==Build.Label,"package version");
        File.Delete(plugin);
        Apply(old,"repair");
        Check(File.ReadAllBytes(plugin).SequenceEqual(original),"missing DLL repaired");
        Apply(old,"repair");
        Check(!File.Exists(backup),"idempotent repair");
        string vortex=Path.Combine(old,"BepInEx/plugins/__folder_managed_by_vortex");
        File.WriteAllText(vortex,"");
        Reject(old,"Vortex");
        File.Delete(vortex);
        var pending=Setup.Inspect(old);
        File.WriteAllText(plugin,"foreign");
        Reject(old,"foreign file");
        try { Setup.Apply(old,pending,"remove"); throw new Exception(); }
        catch (IOException) { Check(File.ReadAllText(plugin)=="foreign","unrecognized DLL preserved"); }
        File.WriteAllBytes(plugin,original);
        Apply(old,"remove");
        Check(!File.Exists(plugin) && File.Exists(Path.Combine(old,"winhttp.dll")),"leave shared loader");
        var previous=WithVersion(original,"0.1.0");
        File.WriteAllBytes(plugin,WithVersion(original,"999.0.0"));
        Check(Setup.Inspect(old).Primary==null,"no downgrade");
        File.WriteAllBytes(plugin,previous);
        var stale=Setup.Inspect(old);
        File.WriteAllBytes(plugin,WithVersion(original,"0.1.1"));
        try { Setup.Apply(old,stale,"update"); throw new Exception(); }
        catch (IOException) { Check(Setup.VersionOf(File.ReadAllBytes(plugin))=="0.1.1","changed after confirmation"); }
        File.WriteAllBytes(plugin,previous);
        Apply(old,"update");
        Check(File.ReadAllBytes(backup).SequenceEqual(previous),"one backup");
        File.WriteAllText(backup,"damaged");
        Reject(old,"corrupt backup");
        File.WriteAllBytes(backup,previous);
        Apply(old,"rollback");
        Check(File.ReadAllBytes(plugin).SequenceEqual(previous) && !File.Exists(backup),"version rollback");
        Apply(old,"remove");
        var legacy=Path.Combine(old,Setup.Legacy);
        var manifest=Path.Combine(old,Setup.Manifest);
        var runtime="KeeperRuntime_"+new string('a',32)+".dll";
        Directory.CreateDirectory(Path.Combine(data,"runtime"));
        File.WriteAllBytes(Path.Combine(data,"runtime",runtime),original);
        File.WriteAllText(Path.Combine(data,"current.txt"),runtime+" "+Digest(original));
        File.WriteAllBytes(legacy,original);
        File.WriteAllText(manifest,"{}");
        Reject(old,"legacy mismatch");
        File.WriteAllText(manifest,"{\"markerVersion\": 1, \"sha256\": \""+Digest(original)+"\"}");
        Setup.FailOn=Setup.Plugin;
        try { Apply(old,"migrate"); throw new Exception(); }
        catch (IOException) { Check(File.Exists(legacy) && File.Exists(manifest) && !File.Exists(plugin)
            && !File.Exists(backup),"migration failure restores old files"); }
        Setup.FailOn=null;
        Apply(old,"migrate");
        Check(!File.Exists(legacy) && !File.Exists(manifest) && File.Exists(plugin),"no duplicate plugin");
        Apply(old,"rollback");
        Check(!File.Exists(plugin) && File.Exists(legacy) && File.Exists(manifest),"split rollback");
        Apply(old,"migrate");
        Apply(old,"remove");
        Check(!File.Exists(backup) && File.ReadAllText(state)=="preserve" &&
              File.ReadAllText(language)=="preserve","uninstall keeps user data");
        string prior=Path.Combine(Root,"previous");
        if (Directory.Exists(prior)) {
            foreach (var file in Directory.GetFiles(prior,"*",SearchOption.AllDirectories)) {
                string dest=Path.Combine(old,Path.GetRelativePath(prior,file));
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(file,dest,true);
            }
            Apply(old,"migrate");
            Apply(old,"rollback");
            foreach (var file in Directory.GetFiles(prior,"*",SearchOption.AllDirectories)) {
                string dest=Path.Combine(old,Path.GetRelativePath(prior,file));
                Check(File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(dest)),"legacy round trip "+Path.GetFileName(dest));
            }
            Apply(old,"migrate");
        } else Apply(old,"install");
    }
    static string Digest(byte[] bytes) {
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
    }
    static byte[] WithVersion(byte[] image,string version) {
        var encoding=System.Text.Encoding.Latin1;
        return encoding.GetBytes(encoding.GetString(image).Replace("KA-BUNDLE-1 "+Build.Label+" ","KA-BUNDLE-1 "+version+" "));
    }
    static void Apply(string root,string action) {
        Setup.Apply(root,Setup.Inspect(root),action);
    }
}
