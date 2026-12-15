using System;

namespace KeeperAssistantMod.UI
{
    // One focused row in the same order as the IMGUI controls. No Unity references or persisted selection.
    public sealed class NotebookCursor
    {
        public bool Active { get; private set; }
        public int Index { get; private set; }
        public int Count { get; private set; }
        public bool Submit { get; private set; }
        public void Start() { Active = true; Reset(); }
        public void Stop() { Active = false; Reset(); }
        public void Reset() { Index = 0; Submit = false; Count = 0; }
        public void Measure(int rows)
        {
            Count = Math.Max(0, rows);
            Index = Math.Max(0, Math.Min(Index, Count - 1));
            Submit = false;
        }
        public void Move(int delta)
        {
            if (Active && Count > 0) Index = Math.Max(0, Math.Min(Count - 1, Index + delta));
            Submit = false;
        }
        public void Select() { Submit = Active && Count > 0; }
        public static int Tab(int current, int delta) { return (current + delta + 4) % 4; }
    }
}
