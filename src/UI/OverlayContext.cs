using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Features.Recipes;

namespace KeeperAssistantMod.UI
{
    public sealed class OverlayContext
    {
        public readonly AssistantSession Session;
        public readonly RecipeCatalogReader Catalog;
        public readonly QuestGuideService Quests;
        public readonly OverlayPresentation Presentation;
        public GameSnapshot Snapshot;
        public string Error;
        internal AgentCraftClient AgentCraft;
        public OverlayContext(AssistantSession session, RecipeCatalogReader catalog, ItemLabels labels, ItemIcons icons, QuestGuideService quests)
        {
            Session = session;
            Catalog = catalog;
            Quests = quests;
            Presentation = new OverlayPresentation(labels, icons);
        }

    }
}
