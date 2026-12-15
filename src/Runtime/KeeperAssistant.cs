using System;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Runtime;

// Global name and public signatures form the stable reflection contract with KeeperLoader.
public sealed class KeeperAssistant : IDisposable
{
    AssistantRuntime runtime;
    bool exportSnapshotJson;
    Func<string, int[], Exception, string> diagnostic;
    Func<int[][], string> report;
    public void ConfigureDiagnostics(Func<string, int[], Exception, string> signal, Func<int[][], string> save)
    {
        diagnostic = signal;
        report = save;
    }
    int toggleNotebook = (int)KeeperHotkeys.DefaultNotebook;
    int toggleWorldLabels = (int)KeeperHotkeys.DefaultWorldLabels;
    int inspectKey = (int)UnityEngine.KeyCode.F6;
    public void ConfigureInspectKey(int key)
    {
        inspectKey = key;
        if (runtime != null) runtime.ConfigureInspectKey(key);
    }
    public void ConfigureSnapshotExport(bool enabled)
    {
        exportSnapshotJson = enabled;
    }
    public void ConfigureHotkeys(int toggleNotebookKey, int worldLabelsKey)
    {
        toggleNotebook = toggleNotebookKey;
        toggleWorldLabels = worldLabelsKey;
        if (runtime != null) runtime.ConfigureHotkeys(toggleNotebook, toggleWorldLabels);
    }
    public void Initialize(string root, Action<string> logger, string uiState)
    {
        runtime = new AssistantRuntime(root, logger, uiState, exportSnapshotJson, toggleNotebook, toggleWorldLabels);
        runtime.ConfigureDiagnostics(diagnostic, report);
        runtime.ConfigureInspectKey(inspectKey);
    }
    public void Tick()
    {
        runtime.Tick();
    }
    public void Render()
    {
        runtime.Render();
    }
    public void ConfigureNavigationButton(int button)
    {
        if (runtime != null) runtime.ConfigureNavigationButton(button);
    }
    public string CaptureState()
    {
        return runtime.CaptureState();
    }
    public bool TryStop()
    {
        return runtime.TryStop();
    }
    public void Resume()
    {
        runtime.Resume();
    }
    public void Dispose()
    {
        var active = runtime;
        runtime = null;
        if (active != null) active.Shutdown();
    }
}
