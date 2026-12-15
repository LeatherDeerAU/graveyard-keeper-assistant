using System;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;

namespace KeeperAssistantMod.UI
{
    // Shared drawing facilities only: no session, saved document, catalog or snapshot.
    public sealed class OverlayPresentation
    {
        public readonly ItemLabels Labels;
        public readonly ItemIcons Icons;
        public readonly StorageWorldMarker WorldMarker;
        public readonly WorldPlaqueLayout Plaques = new WorldPlaqueLayout();
        public readonly OverlayTheme Theme = new OverlayTheme();
        public float NotebookWidth = KeeperDisplay.PanelWidth;
        public string HoverHint;
        public string HoveredWorldStorage;
        public Action DeferredChange;
        public Func<Store, float?> StorageScreenCenter;

        public OverlayPresentation(ItemLabels labels, ItemIcons icons)
        {
            Labels = labels;
            Icons = icons;
            WorldMarker = CreateStorageMarker();
        }

        public StorageWorldMarker CreateStorageMarker()
        {
            return new StorageWorldMarker(Icons, store => StorageScreenCenter == null ? null : StorageScreenCenter(store), Plaques);
        }
    }
}
