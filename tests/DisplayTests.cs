using KeeperAssistantMod.Core;
using System;
using System.IO;
using Newtonsoft.Json;

public static class DisplayTests
{
    static int tests;
    static void Assert(bool condition, string name)
    {
        if (!condition)
            throw new Exception(name);
        tests++;
        Console.WriteLine("PASS " + name);
    }
    static bool Near(float a, float b)
    {
        return Math.Abs(a - b) < .001f;
    }
    public static int Main()
    {
        var settings = new KeeperPlanState.Settings();
        Assert(Near(KeeperDisplay.Scale(settings, 1920, 1080), 1), "Full HD defaults to 100 percent");
        Assert(Near(KeeperDisplay.Scale(settings, 2560, 1440), 1.25f), "1440p starts at nearest selectable preset");
        Assert(Near(KeeperDisplay.Scale(settings, 3840, 2160), 2), "4K auto doubles all dimensions");
        Assert(Near(KeeperDisplay.Scale(settings, 3440, 1440), 1.25f), "ultrawide starts at same preset as 1440p");
        Assert(Near(KeeperDisplay.Scale(settings, 1080, 1920), .75f), "portrait uses both dimensions and readable minimum");
        var initial = new KeeperPlanState.Settings();
        Assert(KeeperDisplay.InitializeScale(initial, 2560, 1440) && !initial.autoScale && initial.scalePercent == 125, "first launch picks one preset and leaves automatic mode");
        Assert(!KeeperDisplay.InitializeScale(initial, 3840, 2160) && Near(KeeperDisplay.Scale(initial, 3840, 2160), 1.25f), "resolution change keeps selected percent");
        var legacyAuto = new KeeperPlanState.Settings { viewportWidth = 2560, viewportHeight = 1440, panelScale = 4f / 3 };
        Assert(KeeperDisplay.InitializeScale(legacyAuto, 3840, 2160) && legacyAuto.scalePercent == 125, "legacy automatic mode migrates from last rendered scale");
        Assert(!KeeperDisplay.InitializeScale(legacyAuto, 1920, 1080) && legacyAuto.scalePercent == 125, "automatic migration runs only once");
        var legacyManual = new KeeperPlanState.Settings { autoScale = false, scalePercent = 150 };
        Assert(!KeeperDisplay.InitializeScale(legacyManual, 1920, 1080) && legacyManual.scalePercent == 150, "existing manual selection is preserved");
        for (int percent = KeeperDisplay.MinPercent; percent <= KeeperDisplay.MaxPercent; percent += KeeperDisplay.StepPercent)
        {
            var preset = new KeeperPlanState.Settings { autoScale = false, scalePercent = percent };
            Assert(Near(KeeperDisplay.Scale(preset, 3840, 2160), percent / 100f), "preset applies at 4K " + percent);
        }
        Assert(KeeperDisplay.NearestPercent(.1f) == 75 && KeeperDisplay.NearestPercent(9f) == 250, "preset selection is bounded");
        settings.autoScale = false;
        settings.scalePercent = 150;
        Assert(Near(KeeperDisplay.Scale(settings, 3840, 2160), 1.5f), "manual scale overrides 4K auto");
        settings.scalePercent = 250;
        float fit = KeeperDisplay.Scale(settings, 800, 600);
        Assert(fit * KeeperDisplay.PanelWidth <= 776 && fit * KeeperDisplay.PanelHeight <= 560.001f, "manual scale fits small window");
        Assert(Near(KeeperDisplay.Position(1300, 1920, 620, 3840, 1240), 2600), "right edge remains anchored after resolution change");
        Assert(Near(KeeperDisplay.Position(650, 1920, 620, 3840, 1240), 1300), "relative position survives resolution change");
        Assert(Near(KeeperDisplay.Position(9999, 0, 0, 1920, 620), 1300), "legacy offscreen position clamped");
        Assert(Near(KeeperDisplay.Position(-10, 1920, 620, 800, 620), 0), "negative position clamped");
        Assert(KeeperDisplay.VisibleMaxPercent(2560, 1440) == 237, "typed maximum agrees with rounded header percentage");
        Assert(KeeperDisplay.VisibleMaxPercent(800, 600) == 95, "800x600 has one partial last step");
        Assert(KeeperDisplay.Step(250, -1, 800, 600) == 75 && KeeperDisplay.Step(75, 1, 800, 600) == 95,
            "both controls navigate between visibly different sizes even from a clamped old setting");
        Assert(KeeperDisplay.Step(95, 1, 800, 600) == 95 && KeeperDisplay.Step(75, -1, 800, 600) == 75,
            "endpoints disable their corresponding controls");
        Assert(KeeperDisplay.Step(137, 1, 1920, 1080) == 150 && KeeperDisplay.Step(137, -1, 1920, 1080) == 125,
            "preset navigation works from a typed percentage");
        var old = KeeperPlanState.Decode("{\"schemaVersion\":1,\"settings\":{\"x\":101,\"y\":99,\"visible\":false}}");
        Assert(old.settings.autoScale && old.settings.scalePercent == 100 && !old.settings.visible && old.settings.x == 101, "old settings retain visibility and gain auto scale defaults");
        Assert(old.settings.notebookWidth == 620 && old.settings.notebookHeight == 590 && !old.settings.launcherPlaced,
            "old settings retain original notebook and launcher geometry");
        Assert(KeeperDisplay.ResizeExtent(300, 540, 700) == 540 && KeeperDisplay.ResizeExtent(900, 540, 700) == 700 &&
            KeeperDisplay.ResizeExtent(300, 540, 400) == 400, "corner resizing respects minimum and remaining screen space");
        settings.notebookWidth = 702;
        settings.notebookHeight = 386;
        settings.launcherPlaced = true;
        settings.launcherXRatio = .3f;
        settings.launcherYRatio = .7f;
        settings.visible = false;
        settings.viewportWidth = 3840;
        settings.viewportHeight = 2160;
        settings.panelScale = 2;
        var handoff = KeeperPlanState.Decode(JsonConvert.SerializeObject(new KeeperPlanState.Session { settings = settings, worldLabels = true }));
        Assert(!handoff.settings.visible && !handoff.settings.autoScale && handoff.settings.scalePercent == 250 && handoff.settings.panelScale == 2, "hot reload keeps hidden panel and display settings");
        Assert(handoff.worldLabels, "hot reload keeps the world label toggle");
        KeeperPlanState.ClearTransient(handoff);
        Assert(!handoff.worldLabels, "switching worlds clears the world label toggle");
        Assert(!handoff.settings.visible && handoff.settings.scalePercent == 250, "world switch keeps display preferences");
        string root = Path.Combine(Path.GetTempPath(), "KeeperDisplayTests-" + Guid.NewGuid().ToString("N"));
        var storage = new KeeperPersistence(root);
        Assert(storage.SaveSettings(settings), "display settings save");
        var restored = new KeeperPersistence(root).LoadSettings();
        Assert(!restored.visible && restored.scalePercent == 250 && restored.viewportWidth == 3840, "cold restart restores display settings");
        Assert(restored.notebookWidth == 702 && restored.notebookHeight == 386 && restored.launcherPlaced &&
            Near(restored.launcherXRatio, .3f) && Near(restored.launcherYRatio, .7f), "window geometry survives restart");
        Assert(storage.SaveSettings(legacyAuto), "migrated automatic settings save");
        restored = new KeeperPersistence(root).LoadSettings();
        Assert(!KeeperDisplay.InitializeScale(restored, 3840, 2160) && restored.scalePercent == 125, "cold restart retains migrated preset at another resolution");
        foreach (int invalid in new[] { 0, 74, 251 })
        {
            bool rejected = false;
            try
            {
                KeeperPlanState.Decode("{\"schemaVersion\":1,\"settings\":{\"scalePercent\":" + invalid + "}}");
            }
            catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "invalid manual scale rejected " + invalid);
        }
        Console.WriteLine(tests + " display assertions passed");
        return 0;
    }
}
