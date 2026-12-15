using System;

namespace KeeperAssistantMod.Features.Quests
{
    // Transient accordion and geometry rules; all coordinates use the same pixels.
    public sealed class DialogueReadingState
    {
        public string OpenKey { get; private set; }
        public float Padding { get; private set; }
        bool initialized;
        public void OpenSingle(string key)
        {
            if (initialized) return;
            initialized = true;
            OpenKey = key;
        }
        public void Reset() { OpenKey = null; Padding = 0; initialized = false; }
        public void ReleasePadding() { Padding = 0; }
        public void TrimPadding(float needed) { Padding = Math.Max(0, Math.Min(Padding, needed)); }
        public float Toggle(string key, float scroll, float headerY, float clickedY,
            float previousHeaderY, float previousBodyHeight)
        {
            bool closing = OpenKey == key;
            float removedAbove = OpenKey != null && !closing && previousHeaderY < headerY ? previousBodyHeight : 0;
            Padding = Math.Max(Padding, previousBodyHeight);
            OpenKey = closing ? null : key;
            return Math.Max(0, scroll + headerY - clickedY - removedAbove);
        }
        public static bool StickyVisible(float headerTop, float headerBottom, float bodyBottom, float viewportTop, float viewportBottom)
        { return headerTop < viewportTop && headerBottom <= viewportTop && bodyBottom > viewportTop && viewportBottom > viewportTop; }
    }
}
