using System;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Features.World;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.UI;
using UnityEngine;

namespace KeeperAssistantMod.Runtime
{
    public sealed class AssistantRuntime
    {
        readonly Action<string> log;
        readonly AssistantSession session;
        readonly RecipeCatalogReader catalog;
        readonly WorldInventoryReader world = new WorldInventoryReader();
        readonly GameSnapshotReader reader = new GameSnapshotReader();
        readonly KeeperLegacyPlanning legacy = new KeeperLegacyPlanning();
        readonly ItemIcons icons;
        readonly QuestGuideService quests;
        readonly OverlayContext context;
        readonly OverlayWindow overlay;
        readonly SnapshotExporter exporter;
        readonly NativeItemShortcut shortcut;
        readonly RuntimeComponent shortcutComponent;
        readonly StorageTitleEditor storageTitles;
        readonly StorageItemHighlight storageHighlight;
        readonly StorageMarkerPickup storagePickup;
        readonly CraftOutputObserver craftOutput;
        readonly WorldObjectInspector worldInspector;
        readonly RuntimeComponent titleComponent, highlightComponent, pickupComponent, craftComponent, worldComponent;
        object boundWorld;
        string boundSlot;
        int boundSeed;
        object publishedNotebookKey, publishedNotebookWorld, publishedNotebookOpen;
        float nextPoll;
        object salesWorld;
        float nextQuantityQuote;
        bool stopping;
        Func<string, int[], Exception, string> diagnostic;
        int previousTab = -1, previousVisibility = -1;
        float nextRenderSample;
        bool inWorld, identityFailed;

        internal void ConfigureDiagnostics(Func<string, int[], Exception, string> signal, Func<int[][], string> report)
        {
            overlay.Diagnostic = diagnostic = signal;
            overlay.SaveReport = report;
            foreach (var component in new[] { titleComponent, highlightComponent, pickupComponent,
                craftComponent, worldComponent, shortcutComponent }) component.Diagnostic = signal;
        }

        void ResetDiagnostics()
        {
            previousTab = previousVisibility = -1;
            overlay.ResetReport();
            if (diagnostic != null) diagnostic("world", null, null);
        }

        void RecordScan(GameSnapshot snapshot)
        {
            var data = new int[19];
            var language = ItemLabels.Language;
            data[0] = language == "ru" ? 1 : language == "en" ? 2 : 0;
            data[1] = (int)Math.Round(snapshot.display.scale * 100);
            data[2] = catalog.Ready ? 1 : 0;
            data[3] = catalog.Recipes.Count;
            Array.Copy(world.Counts, 0, data, 4, world.Counts.Length);
            data[13] = (int)session.ActiveTab;
            data[14] = session.Visible ? 1 : 0;
            var progress = session.GoalProgress;
            if (progress != null)
                foreach (var row in progress.rows)
                {
                    if (row.pickup) continue;
                    if (!row.stationConfirmed || row.uncertain) data[15]++;
                    else if (row.station >= row.required) data[16]++;
                    else data[17]++;
                    if (row.HasRemoteStock) data[18]++;
                }
            diagnostic("scan", data, null);
        }

        public AssistantRuntime(string root, Action<string> logger, string handoff, bool exportSnapshotJson = false,
            int notebookKey = (int)KeeperHotkeys.DefaultNotebook, int worldLabelsKey = (int)KeeperHotkeys.DefaultWorldLabels)
        {
            log = logger;
            KeeperAssistantMod.Localization.ModText.LoadPacks(System.IO.Path.Combine(root, "languages"), log);
            catalog = new RecipeCatalogReader(log);
            var labels = new ItemLabels(catalog.Index);
            icons = new ItemIcons(catalog.Index, log);
            quests = new QuestGuideService(labels.Name, catalog.Index, ItemLabels.StationName, ItemLabels.DialogueText);
            session = new AssistantSession(root, handoff, MainGame.game_started && !MainGame.game_starting,
                () => KeeperAssistantMod.Game.ItemLabels.Language, quests);
            context = new OverlayContext(session, catalog, labels, icons, quests);
            context.AgentCraft = new AgentCraftClient(AgentWorld, log);
            overlay = new OverlayWindow(context);
            overlay.RestoreReview(handoff);
            if (exportSnapshotJson) exporter = new SnapshotExporter(root, log);
            storageTitles = new StorageTitleEditor(session, log);
            storageTitles.OnOpened = obj =>
            {
                if (WorldInventoryReader.VillagePlace(obj) == null) return;
                var game = MainGame.me;
                if (game == null || game.save == null || game.save_slot == null) return;
                EnsureWorldBound(game);
                if (session.RecordStorageOpen(obj.unique_id.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                    nextPoll = 0f;
            };
            shortcut = new NativeItemShortcut(context, storageTitles, overlay);
            shortcutComponent = new RuntimeComponent("Inspect item", shortcut.Tick, shortcut.Render, shortcut.Clear, log);
            storageHighlight = new StorageItemHighlight(session);
            storagePickup = new StorageMarkerPickup(session);
            craftOutput = new CraftOutputObserver(RecordCraftOutput);
            worldInspector = new WorldObjectInspector(session, catalog, overlay, context.Presentation, log);
            ConfigureHotkeys(notebookKey, worldLabelsKey);
            context.Presentation.StorageScreenCenter = worldInspector.StorageScreenCenter;
            titleComponent = new RuntimeComponent("Storage title", storageTitles.Tick, null, storageTitles.Dispose, log);
            highlightComponent = new RuntimeComponent("Storage highlight", storageHighlight.Tick, null, storageHighlight.Dispose, log);
            pickupComponent = new RuntimeComponent("Storage pickup", storagePickup.Tick, null, storagePickup.Dispose, log);
            craftComponent = new RuntimeComponent("Craft output", craftOutput.Tick, null, craftOutput.Dispose, log);
            worldComponent = new RuntimeComponent("World labels", worldInspector.Tick,
                () => worldInspector.Render(context.Snapshot == null ? null : context.Snapshot.inventoryIndex), worldInspector.Dispose, log);
            storageTitles.OnError = titleComponent.Fail;
            storagePickup.OnError = pickupComponent.Fail;
            craftOutput.OnError = craftComponent.Fail;
            log("Assistant initialized.");
        }

        internal void ConfigureInspectKey(int key)
        {
            shortcut.Key = KeeperHotkeys.GetOrDefault(key, KeyCode.F6);
        }

        internal void ConfigureHotkeys(int notebookKey, int worldLabelsKey)
        {
            overlay.ToggleNotebookKey = KeeperHotkeys.GetOrDefault(notebookKey, KeeperHotkeys.DefaultNotebook);
            worldInspector.ToggleWorldLabelsKey = KeeperHotkeys.GetOrDefault(worldLabelsKey, KeeperHotkeys.DefaultWorldLabels);
        }

        public string CaptureState()
        {
            Suspend();
            overlay.CapturePosition();
            return overlay.CaptureReview(session.Capture());
        }

        public bool TryStop()
        {
            Suspend();
            session.FlushUserState();
            if (exporter != null && !exporter.Drained)
                return false;
            ClearComponents();
            overlay.Dispose();
            icons.Clear();
            return true;
        }

        // Unlike a hot swap, destruction has no owner left to resume or retry on the next frame.
        public void Shutdown()
        {
            Release("suspend", Suspend);
            Release("user state", session.FlushUserState);
            Release("components", ClearComponents);
            Release("window", overlay.Dispose);
            Release("icons", icons.Clear);
            if (exporter != null && !exporter.Finish(1000))
                log("Export: shutdown timed out; unpublished snapshot files were discarded.");
        }
        void Release(string part, Action action)
        {
            try { action(); }
            catch (Exception ex) { log("Shutdown " + part + ": " + ex); }
        }

        public void Resume()
        {
            overlay.Resume();
            stopping = false;
        }
        void Suspend()
        {
            if (stopping) return;
            stopping = true;
            try
            {
                overlay.Suspend();
                storageTitles.PrepareHandoff();
            }
            finally
            {
                context.AgentCraft.Clear();
                ClearPublication(AgentCraftClient.NotebookKey, publishedNotebookKey);
                ClearPublication(AgentCraftClient.NotebookOpen, publishedNotebookOpen);
                publishedNotebookKey = publishedNotebookWorld = publishedNotebookOpen = null;
                // Native NGUI and Harmony callbacks run independently of Tick/Render.
                ClearComponents();
            }
        }
        void ClearComponents()
        {
            bool cleared = titleComponent.Clear();
            cleared &= shortcutComponent.Clear();
            cleared &= highlightComponent.Clear();
            cleared &= pickupComponent.Clear();
            cleared &= craftComponent.Clear();
            cleared &= worldComponent.Clear();
            if (!cleared)
                throw new InvalidOperationException("Runtime component cleanup incomplete; reload cancelled. See component diagnostics.");
        }
        internal void ConfigureNavigationButton(int button)
        {
            // Also validate here for older hosts that allow the whole 0–19 range.
            if (button == 0 || button == 1 || button == 4 || button == 5)
            {
                log("Hotkeys.NavigateNotebook conflicts with a navigation action. Controller shortcut disabled.");
                button = -1;
            }
            overlay.NavigationButton = button >= 0 && button <= 19 ? button : -1;
        }

        public void Render()
        {
            if (stopping) return;
            worldComponent.Render();
            bool sample = diagnostic != null && Time.realtimeSinceStartup >= nextRenderSample;
            long start = sample ? Stopwatch.GetTimestamp() : 0;
            try { overlay.Render(); }
            catch (Exception ex)
            {
                if (diagnostic != null) diagnostic("overlay", null, ex);
                throw;
            }
            if (sample)
            {
                nextRenderSample = Time.realtimeSinceStartup + 1;
                diagnostic("overlay", RuntimeComponent.Elapsed(start), null);
            }
            shortcutComponent.Render();
            if (publishedNotebookKey != null) PublishNotebookVisibility();
        }

        public void Tick()
        {
            if (stopping) return;
            if (diagnostic != null)
            {
                var game = MainGame.me;
                bool playing = MainGame.game_started && !MainGame.game_starting && game != null
                    && game.save != null && game.save_slot != null;
                if (inWorld && (!playing || !identityFailed && (!ReferenceEquals(boundWorld, game.save) ||
                    boundSlot != game.save_slot.filename_no_extension || boundSeed != game.save.dungeon_seed)))
                {
                    ResetDiagnostics();
                    session.ClearGoalSnapshot();
                    nextPoll = 0;
                }
                inWorld = playing;
                int tab = (int)session.ActiveTab, visible = session.Visible ? 1 : 0;
                if (previousTab != tab) diagnostic("tab", new[] { previousTab = tab }, null);
                if (previousVisibility != visible) diagnostic("visibility", new[] { previousVisibility = visible }, null);
            }
            ItemLabels.PrepareWorld();
            overlay.Activate();
            icons.PreparePending();
            titleComponent.Tick();
            shortcutComponent.Tick();
            highlightComponent.Tick();
            pickupComponent.Tick();
            craftComponent.Tick();
            worldComponent.Tick();
            try
            {
                float now = Time.realtimeSinceStartup;
                TickAgent(now);
                if (now < nextPoll)
                {
                    RefreshSales(context.Snapshot, now, false);
                    return;
                }
                nextPoll = now + 1f;
                long start = diagnostic == null ? 0 : Stopwatch.GetTimestamp();
                BindCurrentWorld();
                var snapshot = ReadCompletedSnapshot();
                ApplyLegacyPlans(snapshot);
                PopulateQuestActions(snapshot);
                snapshot.assistantUI = session.State;
                context.Snapshot = snapshot;
                session.RefreshGoals(snapshot, catalog.Index);
                context.Error = null;
                TickAgent(now);
                if (diagnostic != null)
                {
                    diagnostic("collector", RuntimeComponent.Elapsed(start), null);
                    RecordScan(snapshot);
                }
                if (exporter != null)
                    exporter.Publish(snapshot, catalog.Recipes, catalog.Blueprints,
                        catalog.Ready, catalog.Generation, catalog.Index.AvailabilityVersion);
            }
            catch (Exception ex)
            {
                session.ClearGoalSnapshot();
                context.Error = ex.GetType().Name + ": " + ex.Message;
                if (diagnostic != null) diagnostic("collector", null, ex);
                else log("Collector: " + context.Error);
            }
        }

        object AgentWorld()
        {
            var game = MainGame.me;
            if (!MainGame.game_started || MainGame.game_starting || game == null || game.save == null || game.save_slot == null ||
                session.IdentityError != null || context.Error != null || context.Snapshot == null ||
                !context.Snapshot.gameStarted || context.Snapshot.saveKey != session.State.activeSaveKey ||
                !ReferenceEquals(boundWorld, game.save) ||
                boundSlot != game.save_slot.filename_no_extension || boundSeed != game.save.dungeon_seed)
                return null;
            return boundWorld;
        }

        void TickAgent(float now)
        {
            context.AgentCraft.Tick(now);
            if (context.AgentCraft.TakeInventoryRefreshRequest())
                nextPoll = 0f;
            var world = context.AgentCraft.World;
            int key = (int)overlay.ToggleNotebookKey;
            if (!ReferenceEquals(world, publishedNotebookWorld) || publishedNotebookKey == null || (int)publishedNotebookKey != key)
            {
                publishedNotebookKey = key;
                publishedNotebookWorld = world;
                AppDomain.CurrentDomain.SetData(AgentCraftClient.NotebookKey, publishedNotebookKey);
            }
            PublishNotebookVisibility();
        }

        void PublishNotebookVisibility()
        {
            bool visible = session.Visible;
            if (publishedNotebookOpen != null && (bool)publishedNotebookOpen == visible) return;
            publishedNotebookOpen = visible;
            AppDomain.CurrentDomain.SetData(AgentCraftClient.NotebookOpen, publishedNotebookOpen);
        }

        static void ClearPublication(string key, object published)
        {
            if (published != null && ReferenceEquals(AppDomain.CurrentDomain.GetData(key), published))
                AppDomain.CurrentDomain.SetData(key, null);
        }

        void BindCurrentWorld()
        {
            // A failed identity read must not leave an interactive snapshot of another world.
            var previousSnapshot = context.Snapshot;
            context.Snapshot = null;
            string previousKey = session.State.activeSaveKey;
            var game = MainGame.me;
            bool started = MainGame.game_started && !MainGame.game_starting;
            var save = game == null ? null : game.save;
            string slot = game == null || game.save_slot == null ? null : game.save_slot.filename_no_extension;
            int seed = save == null ? 0 : save.dungeon_seed;
            try { session.BindWorld(started, PlatformSpecific.GetSaveFolder(), slot, seed); }
            catch
            {
                if (!identityFailed) ResetDiagnostics();
                identityFailed = true;
                throw;
            }
            if (!identityFailed && session.IdentityError != null || previousKey != null && previousKey != session.State.activeSaveKey)
                ResetDiagnostics();
            identityFailed = session.IdentityError != null;
            boundWorld = started ? save : null;
            boundSlot = slot;
            boundSeed = seed;
            if (previousKey != session.State.activeSaveKey)
                legacy.Reset();
            else if (started && session.IdentityError == null)
                context.Snapshot = previousSnapshot;
        }

        void RecordCraftOutput(object world, IReadOnlyDictionary<string, long> items, string recipeId)
        {
            var game = MainGame.me;
            if (!MainGame.game_started || MainGame.game_starting || game == null || game.save_slot == null ||
                game.save == null || !ReferenceEquals(game.save, world)) return;
            EnsureWorldBound(game);
            session.RecordCraftOutput(items, recipeId);
        }

        void EnsureWorldBound(MainGame game)
        {
            if (!ReferenceEquals(boundWorld, game.save) || boundSlot != game.save_slot.filename_no_extension
                || boundSeed != game.save.dungeon_seed)
                BindCurrentWorld();
        }

        GameSnapshot ReadCompletedSnapshot()
        {
            var snapshot = reader.Read();
            snapshot.runtimeRevision = GetType().Assembly.GetName().Name + ".dll";
            snapshot.updatedUtc = DateTime.UtcNow.ToString("o");
            var settings = session.State.settings;
            snapshot.display = new DisplayInfo
            {
                width = Screen.width,
                height = Screen.height,
                autoScale = settings.autoScale,
                scale = KeeperDisplay.Scale(settings, Screen.width, Screen.height),
                visible = settings.visible
            };
            if (catalog.Refresh(snapshot))
            {
                icons.Clear();
                overlay.ResetWorldMarker();
            }
            reader.ReadInventory(snapshot);
            var game = MainGame.me;
            if (snapshot.gameStarted && game != null && game.save != null && game.player != null)
                world.Read(snapshot, catalog.Recipes, catalog.Generation, session);
            else Array.Clear(world.Counts, 0, world.Counts.Length);
            catalog.Index.Refresh(catalog.Recipes, catalog.Generation);
            snapshot.inventoryIndex = new SnapshotInventory(snapshot);
            var save = game == null ? null : game.save;
            if (!ReferenceEquals(salesWorld, save))
                salesWorld = save;
            else if (context.Snapshot != null)
                snapshot.sales = context.Snapshot.sales;
            RefreshSales(snapshot, Time.realtimeSinceStartup, true);
            quests.Prepare(snapshot);
            return snapshot;
        }

        void RefreshSales(GameSnapshot snapshot, float now, bool poll)
        {
            var game = MainGame.me;
            var page = session.State.browser.page;
            if (snapshot == null || !snapshot.gameStarted || !MainGame.game_started || MainGame.game_starting
                || game == null || game.save == null || !ReferenceEquals(salesWorld, game.save)
                || session.ActiveTab != NotebookTab.Recipes || page.item == null || session.IdentityError != null)
            {
                if (snapshot != null) snapshot.sales = null;
                return;
            }
            string item = ItemSales.Item(page);
            int quantity = ItemSales.Quantity(page, snapshot.inventoryIndex);
            var previous = snapshot.sales;
            if (!poll && previous != null && previous.item == item)
            {
                // Bound repeated work while moving the slider. An item or quality change
                // gets its first quote on this update, and input cannot extend the cooldown.
                if (previous.quantity == quantity || now < nextQuantityQuote) return;
            }
            reader.ReadSales(snapshot, page);
            nextQuantityQuote = now + 0.15f;
        }

        void ApplyLegacyPlans(GameSnapshot snapshot)
        {
            if (!snapshot.gameStarted || session.IdentityError != null || catalog.Recipes.Count == 0)
            {
                legacy.Reset();
                return;
            }
            bool worldStock = session.State.settings.worldStock;
            var stock = worldStock ? snapshot.inventoryIndex.WorldStock : snapshot.inventoryIndex.Backpack;
            var plans = legacy.Refresh(catalog.Recipes, stock, session.Document, session.State.browser,
                catalog.Generation, worldStock, session.ActiveTab == NotebookTab.Recipes, catalog.Index);
            snapshot.goalsPlan = plans.goalsPlan;
            snapshot.viewPlan = plans.viewPlan;
            snapshot.plan = plans.plan;
            snapshot.goalsPlanStatus = plans.goalsPlanStatus;
            snapshot.viewPlanStatus = plans.viewPlanStatus;
            snapshot.activeCraftContext = plans.activeCraftContext;
            snapshot.goalBuilds = plans.goalBuilds;
            snapshot.viewBuilds = plans.viewBuilds;
            snapshot.saveKey = session.State.activeSaveKey;
        }

        void PopulateQuestActions(GameSnapshot snapshot)
        {
            foreach (var task in snapshot.tasks.Where(t => quests.IsActive(t, snapshot)))
            {
                var action = quests.Export(task, snapshot, session.QuestMethod(QuestGuideService.CardKey(task)));
                if (action == null) snapshot.guidesMissing.Add(task.id);
                else snapshot.actions.Add(action);
            }
        }
    }

    // Optional adapters recover independently. Native callbacks and IMGUI use the
    // same failure path as Tick, so none of them can starve snapshot collection.
    public sealed class RuntimeComponent
    {
        readonly string name;
        readonly Action tick, render, clear;
        readonly Action<string> log;
        bool failed, cleanupPending;
        internal Func<string, int[], Exception, string> Diagnostic;
        float nextSample;
        internal static int[] Elapsed(long start)
        {
            return new[] { (int)Math.Min(int.MaxValue, (Stopwatch.GetTimestamp() - start) * 1000000L / Stopwatch.Frequency) };
        }
        float retryAt, retryDelay = 2f;
        string lastFailure, lastCleanupFailure;

        public RuntimeComponent(string name, Action tick, Action render, Action clear, Action<string> log)
        {
            this.name = name; this.tick = tick; this.render = render; this.clear = clear; this.log = log;
        }
        public void Tick()
        {
            if (failed && Time.realtimeSinceStartup < retryAt) return;
            if (cleanupPending && !Clear()) return;
            try
            {
                bool sample = Diagnostic != null && (failed || Time.realtimeSinceStartup >= nextSample);
                long start = sample ? Stopwatch.GetTimestamp() : 0;
                tick();
                if (sample)
                {
                    nextSample = Time.realtimeSinceStartup + 1;
                    Diagnostic(name, Elapsed(start), null);
                }
                failed = false;
                retryDelay = 2f;
                lastFailure = lastCleanupFailure = null;
            }
            catch (Exception ex) { Fail(ex); }
        }
        public void Render()
        {
            if (failed || render == null) return;
            try { render(); }
            catch (Exception ex) { Fail(ex); }
        }
        public void Fail(Exception ex)
        {
            LogFailure(ex, ref lastFailure, ": ");
            ScheduleRetry();
            Clear();
        }
        void ScheduleRetry()
        {
            failed = true;
            retryAt = Time.realtimeSinceStartup + retryDelay;
            retryDelay = Math.Min(60f, retryDelay * 2f);
        }
        void LogFailure(Exception error, ref string previous, string prefix)
        {
            if (Diagnostic != null) { Diagnostic(name, null, error); return; }
            string message = error.ToString();
            if (message == previous) return;
            previous = message;
            log(name + prefix + message);
        }
        public bool Clear()
        {
            cleanupPending = true;
            try { clear(); cleanupPending = false; return true; }
            catch (Exception ex)
            {
                LogFailure(ex, ref lastCleanupFailure, " cleanup: ");
                if (!failed || Time.realtimeSinceStartup >= retryAt) ScheduleRetry();
                return false;
            }
        }
    }
}
