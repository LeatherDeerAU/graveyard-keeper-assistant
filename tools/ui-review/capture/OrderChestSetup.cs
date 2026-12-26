using System;
using System.Collections;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

// Only the single-order macOS sandbox calls this, after verifying the save root.
// Move the existing item through ChestGUI. Never manufacture stock or approve a chest for Agent.
sealed class OrderChestSetup
{
    readonly string item, directory;
    WorldGameObject chest;
    bool withdrawn;

    public OrderChestSetup(CaptureCase scenario, string directory)
    {
        if (scenario.agentOrder != "execute" || string.IsNullOrEmpty(scenario.agentStoreBefore))
            throw new InvalidOperationException("Chest setup needs an explicit execution case");
        item = scenario.agentStoreBefore;
        this.directory = directory;
    }

    int Carried { get { return MainGame.me.player.data.GetTotalCount(item, false); } }
    int Stored { get { return chest.data.GetTotalCount(item, false); } }

    void Check(string phase, int carried, int stored)
    {
        var entry = new { phase, frame = Time.frameCount, uid = chest.unique_id, item, bag = Carried, store = Stored };
        File.AppendAllText(Path.Combine(directory, "chest.jsonl"), JsonConvert.SerializeObject(entry) + "\n");
        if (entry.bag != carried || entry.store != stored)
            throw new InvalidOperationException("Unexpected chest transfer at " + phase + ": " + entry);
    }

    public IEnumerator Store()
    {
        var player = MainGame.me.player;
        chest = WorldMap.objs.Where(o => o != null && !o.is_removed && o.isActiveAndEnabled && o.obj_def != null &&
            o.obj_def.interaction_type == ObjectDefinition.InteractionType.Chest && o.obj_def.open_in_multiinventory &&
            o.data != null && Vector2.Distance(o.pos, player.pos) <= 160 &&
            o.data.GetTotalCount(item, false) == 0 && o.data.CanAddCount(item, true, false) >= 1)
            .OrderBy(o => Vector2.Distance(o.pos, player.pos)).ThenBy(o => o.unique_id).FirstOrDefault();
        if (chest == null) throw new InvalidOperationException("No nearby chest for " + item);
        Check("before", 1, 0);
        var gui = GUIElements.me.chest;
        gui.Open(chest);
        float start = Time.realtimeSinceStartup;
        while (!gui.is_shown_and_top)
        {
            if (Time.realtimeSinceStartup - start > 5) throw new TimeoutException("Chest did not open");
            yield return null;
        }
        yield return new WaitForSecondsRealtime(1);
        var stack = player.data.inventory.First(i => i != null && i.id == item && i.value == 1 && !i.is_bag);
        if (!gui.is_shown_and_top || !gui.player_panel.multi_inventory.MoveItemTo(
            gui.chest_panel.multi_inventory, stack, 1, use_only_first_from_inventory: true, allow_bag: false))
            throw new InvalidOperationException("Native chest rejected " + item);
        gui.player_panel.Redraw();
        gui.chest_panel.Redraw();
        yield return new WaitForSecondsRealtime(1);
        Check("stored", 0, 1);
        yield return new WaitForEndOfFrame();
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(Path.Combine(directory, "chest-before-order.png"), image.EncodeToPNG()); }
        finally { UnityEngine.Object.Destroy(image); }
        gui.OnClosePressed();
        yield return new WaitForSecondsRealtime(.8f);
        Time.timeScale = 0;
    }

    public bool ObserveWithdrawal()
    {
        if (withdrawn || Carried != 1 || Stored != 0) return false;
        Check("withdrawn", 1, 0);
        withdrawn = true;
        return true;
    }

    public void VerifyConsumed()
    {
        if (!withdrawn) throw new InvalidOperationException("No confirmed withdrawal of " + item);
        Check("consumed", 0, 0);
    }
}
