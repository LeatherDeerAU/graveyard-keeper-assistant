using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

static partial class Setup {
    // All keys come from the pinned framework or a fixed set of mod paths.
    // Stage alongside the game, outside plugins, so even an interrupted move
    // cannot leave a second loadable copy in the BepInEx search path.
    static void Commit(string root, Dictionary<string,byte[]> files) {
        var owned = new[]{Plugin,Legacy,Manifest,Receipt,Backup};
        var paths = files.Keys.OrderBy(p => p == Host ? 3 : p == Plugin ? 2 : p == Legacy ? 0 : 1).ToArray();
        var staging = Path.Combine(root, ".keeper-setup-" + Guid.NewGuid().ToString("N"));
        var undo = new Stack<Action>();
        var cleanup = new List<string>();
        bool retain = false;
        Directory.CreateDirectory(staging);
        try {
            for (int i=0; i<paths.Length; i++) {
                string key = paths[i];
                byte[] content = files[key];
                if (content == null) continue;
                string file = Path.Combine(staging,i+".new");
                using (var stream = new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    cleanup.Add(file);
                    stream.Write(content,0,content.Length);
                    stream.Flush(true);
                }
                if (!File.ReadAllBytes(file).SequenceEqual(content)) throw new IOException(key);
            }
            for (int i=0; i<paths.Length; i++) {
                string key = paths[i], target = Path.Combine(root,key);
                string current = root;
                var parts = key.Split('/');
                foreach (var part in parts.Take(parts.Length-1)) {
                    current = Path.Combine(current,part);
                    CheckEntry(current);
                    if (!Directory.Exists(current) && files[key] != null) {
                        var created = Directory.CreateDirectory(current);
                        undo.Push(() => created.Delete(false));
                        CheckEntry(current);
                    }
                }
                CheckEntry(target);
                if (File.Exists(target)) {
                    if (!owned.Contains(key)) throw Conflict();
                    string old = Path.Combine(staging,i+".old");
                    File.Move(target,old);
                    cleanup.Add(old);
                    undo.Push(() => File.Move(old,target));
                }
                if (files[key] == null) continue;
                File.Move(Path.Combine(staging,i+".new"),target);
                undo.Push(() => File.Delete(target));
#if TEST
                if (key == FailOn) throw new IOException("injected write failure");
#endif
                if (!File.ReadAllBytes(target).SequenceEqual(files[key])) throw new IOException(key);
            }
        } catch {
            foreach (var rollback in undo) {
                try { rollback(); }
                catch { retain = true; }
            }
            if (retain) throw new IOException(T("Проверь файлы после неполного отката в ",
                                                "Incomplete rollback. Recovery files in ") + staging);
            throw;
        } finally {
            if (!retain) {
                foreach (var path in cleanup) File.Delete(path);
                Directory.Delete(staging,false);
            }
        }
    }
#if TEST
    internal static string FailOn;
#endif
}
