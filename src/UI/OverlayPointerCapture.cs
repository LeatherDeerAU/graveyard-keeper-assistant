namespace KeeperAssistantMod.UI
{
    // A press belongs to the surface where it started, through its release frame.
    // Independent of Unity so drag/release and same-frame transitions can be tested.
    public sealed class OverlayPointerCapture
    {
        enum Owner { None, Overlay, Game }
        Owner owner;
        int frame = -1;
        bool blocked;

        public bool Blocks(int currentFrame, bool overOverlay, bool pressed, bool held)
        {
            if (currentFrame == frame) return blocked;
            frame = currentFrame;
            if (owner == Owner.None)
            {
                if (pressed) owner = overOverlay ? Owner.Overlay : Owner.Game;
                // A runtime loaded during a game drag must not steal its release.
                else if (held) owner = Owner.Game;
            }
            blocked = owner == Owner.Overlay || owner == Owner.None && overOverlay;
            if (!held) owner = Owner.None;
            return blocked;
        }
    }
}
