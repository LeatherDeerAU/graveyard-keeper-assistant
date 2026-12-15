using System;

// Display math is independent of Unity, game state and save documents.
public static class KeeperDisplay
{
    public const float PanelWidth = 620, PanelHeight = 590;
    public const int MinPercent = 75, MaxPercent = 250, StepPercent = 25;
    public static int NearestPercent(float scale)
    {
        int percent = (int)(Math.Floor(scale * 100 / StepPercent + .5) * StepPercent);
        return Math.Max(MinPercent, Math.Min(MaxPercent, percent));
    }
    // autoScale is retained only to recognize old automatic settings and first launch.
    public static bool InitializeScale(KeeperPlanState.Settings settings, int width, int height)
    {
        if (!settings.autoScale)
            return false;
        float previous = settings.viewportWidth > 0 && settings.viewportHeight > 0 ? settings.panelScale : Scale(settings, width, height);
        settings.scalePercent = NearestPercent(previous);
        settings.autoScale = false;
        return true;
    }
    public static float Scale(KeeperPlanState.Settings settings, int width, int height)
    {
        float requested = settings.autoScale ? NearestPercent(Math.Min(width / 1920f, height / 1080f)) / 100f : settings.scalePercent / 100f;
        requested = Math.Max(MinPercent / 100f, Math.Min(MaxPercent / 100f, requested));
        float fit = Math.Min(Math.Max(1, width - 24) / PanelWidth, Math.Max(1, height - 40) / PanelHeight);
        return Math.Min(requested, fit);
    }
    // The last selectable value must match the rounded percentage printed in the header.
    public static int VisibleMaxPercent(int width, int height)
    {
        float fit = Math.Min(Math.Max(1, width - 24) / PanelWidth, Math.Max(1, height - 40) / PanelHeight);
        return Math.Max(MinPercent, Math.Min(MaxPercent, (int)Math.Round(fit * 100)));
    }
    public static int Step(int current, int direction, int width, int height)
    {
        int max = VisibleMaxPercent(width, height);
        int visible = Math.Min(current, max);
        int next = direction > 0 ? (visible / StepPercent + 1) * StepPercent : ((visible - 1) / StepPercent) * StepPercent;
        return Math.Max(MinPercent, Math.Min(max, next));
    }
    public static float Position(float position, float previousScreen, float previousPanel, float screen, float panel)
    {
        float available = Math.Max(0, screen - panel);
        if (previousScreen > 0)
            position = position / Math.Max(1, previousScreen - previousPanel) * available;
        return Math.Max(0, Math.Min(available, position));
    }
    // Keep the opposite corner anchored even if there is less than the usual minimum available.
    public static float ResizeExtent(float requested, float minimum, float available)
    {
        return Math.Max(1, Math.Min(Math.Max(minimum, requested), available));
    }
    static bool ValidSize(float value)
    {
        return value > 0 && !float.IsInfinity(value);
    }
    public static void Validate(KeeperPlanState.Settings settings)
    {
        if (settings.scalePercent < MinPercent || settings.scalePercent > MaxPercent ||
            float.IsNaN(settings.x) || float.IsInfinity(settings.x) || float.IsNaN(settings.y) || float.IsInfinity(settings.y) ||
            !ValidSize(settings.notebookWidth) || !ValidSize(settings.notebookHeight) ||
            !(settings.launcherXRatio >= 0 && settings.launcherXRatio <= 1) ||
            !(settings.launcherYRatio >= 0 && settings.launcherYRatio <= 1) ||
            settings.viewportWidth < 0 || settings.viewportHeight < 0 ||
            float.IsNaN(settings.panelScale) || float.IsInfinity(settings.panelScale) || settings.panelScale <= 0 || settings.panelScale > 2.5f)
            throw new InvalidOperationException("Invalid interface settings.");
    }
}
