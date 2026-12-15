using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Newtonsoft.Json;
using KeeperAssistantMod.Core;

namespace KeeperAssistantMod.Runtime
{
    public sealed class SnapshotExporter
    {
        readonly string directory;
        readonly Action<string> log;
        readonly ExportCopy copy = new ExportCopy();
        readonly object publication = new object();
        readonly string tempSuffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
        volatile bool writing;
        bool closed, discard;
        int publishedGeneration = -1, publishedAvailability = -1;
        public SnapshotExporter(string directory, Action<string> log)
        {
            this.directory = directory;
            this.log = log;
        }
        public bool Drained
        {
            get
            {
                return !writing;
            }
        }
        public bool Finish(int timeoutMilliseconds)
        {
            lock (publication)
            {
                closed = true;
                if (writing) Monitor.Wait(publication, timeoutMilliseconds);
                // A late worker can finish its private file, but cannot replace the next runtime's files.
                if (writing) discard = true;
                return !writing;
            }
        }
        void Complete()
        {
            lock (publication)
            {
                writing = false;
                Monitor.PulseAll(publication);
            }
        }
        public void Publish(GameSnapshot snapshot, List<RecipeDefinition> recipes, List<BlueprintDefinition> blueprints,
            bool ready, int generation, int availability)
        {
            // Normal Unity polling must not wait on a worker that is committing a file.
            if (writing) return;
            lock (publication)
            {
                if (closed || writing) return;
                writing = true;
            }
            GameSnapshot frozen;
            List<RecipeDefinition> frozenRecipes;
            List<BlueprintDefinition> frozenBlueprints;
            try
            {
                frozen = copy.Capture(snapshot);
                bool catalogChanged = ready && generation != Interlocked.CompareExchange(ref publishedGeneration, 0, 0);
                bool availabilityChanged = availability != Interlocked.CompareExchange(ref publishedAvailability, 0, 0);
                frozenRecipes = ready && (catalogChanged || availabilityChanged) ? copy.Capture(recipes) : null;
                frozenBlueprints = catalogChanged ? copy.Capture(blueprints) : null;
                bool queued = ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        if (!AtomicWrite("state.json", frozen)) return;
                        if (frozenRecipes != null && !AtomicWrite("recipes.json", frozenRecipes)) return;
                        if (frozenBlueprints != null && !AtomicWrite("blueprints.json", frozenBlueprints)) return;
                        // A failed write remains dirty; the next poll retries this publication.
                        if (ready)
                        {
                            Interlocked.Exchange(ref publishedGeneration, generation);
                            Interlocked.Exchange(ref publishedAvailability, availability);
                        }
                    }
                    catch (Exception ex) { log("Export: " + ex.Message); }
                    finally { Complete(); }
                });
                if (!queued)
                    throw new InvalidOperationException("Exporter worker could not be queued.");
            }
            catch { Complete(); throw; }
        }
        bool AtomicWrite(string filename, object value)
        {
            string path = Path.Combine(directory, filename), tmp = path + tempSuffix;
            bool committed = false;
            try
            {
                File.WriteAllText(tmp, JsonConvert.SerializeObject(value, Formatting.Indented), new System.Text.UTF8Encoding(false));
                lock (publication)
                {
                    if (discard) return false;
                    if (File.Exists(path)) File.Replace(tmp, path, null);
                    else File.Move(tmp, path);
                    committed = true;
                    return true;
                }
            }
            finally { try { if (!committed && File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }
    }
}
