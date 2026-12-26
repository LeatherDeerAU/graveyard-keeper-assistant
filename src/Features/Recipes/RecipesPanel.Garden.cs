using UnityEngine;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel
    {
        long? gardenDestination;
        AgentGardenRequest gardenRequest;
        AgentCraftStatus gardenReply, gardenPlan;
        bool gardenCanPreview, gardenReviewed, gardenShowingReply, gardenCommandFailed;

        void DrawNotebookJobs()
        {
            bool kits = ShowErrandEntry && ErrandKits != null && ErrandKits.Count > 0;
            bool garden = agentAvailable && agentStatus != null && agentStatus.supportsGarden && !agentStatus.IsBusy;
            if (!kits && !garden) return;
            GUILayout.Space(Px(6));
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            if (kits) DrawErrandKitEntry(false);
            if (garden)
            {
                if (kits) GUILayout.Space(Px(6));
                if (Notebook.Button(T("agent.garden.open"), RecipeStyle.RowButton, GUILayout.Height(Px(26)), GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => { gardenDestination = null; ClearGardenPlan(); BeginErrand(ErrandPage.Garden); });
            }
            GUILayout.EndHorizontal();
        }

        void ClearGardenPlan()
        {
            gardenRequest = null;
            gardenReply = gardenPlan = null;
            gardenCommandFailed = false;
            agentCommandFailed = false;
        }

        void ChooseGardenChest(long id)
        {
            gardenDestination = id;
            ClearGardenPlan();
            ChangeErrandPage(ErrandPage.Garden);
        }

        void DrawGarden(string language)
        {
            if (Event.current.type == EventType.Layout)
            {
                gardenCanPreview = AgentCraft.SupportsGarden && !AgentCraft.Status.IsBusy && gardenDestination > 0 &&
                    ErrandPlace(gardenDestination.Value) != null;
                gardenPlan = agentStatus != null && gardenReply != null && agentStatus.id == gardenReply.id ? agentStatus : gardenReply;
                gardenShowingReply = gardenRequest != null && gardenRequest.language == AgentLanguage(language) &&
                    gardenRequest.Matches(gardenPlan) && (gardenCanPreview || gardenPlan.IsPreviewingNotebookJob);
                gardenReviewed = gardenCanPreview && gardenShowingReply && !string.IsNullOrEmpty(gardenPlan.id) &&
                    agentStatus != null && agentStatus.id == gardenPlan.id;
            }
            GUILayout.Label(T("agent.garden.open"), Theme.Header);
            GUILayout.Space(Px(8));
            GUILayout.Label(T("agent.garden.scope"), RecipeStyle.OrderDetail);
            GUILayout.Space(Px(12));
            DrawErrandEndpoint(false, true);
            bool ready = gardenReviewed && gardenPlan.canExecute;
            if (gardenShowingReply)
            {
                GUILayout.Space(Px(12));
                if (ready) DrawOrderSteps(gardenPlan);
                else DrawAgentResponse(gardenPlan);
            }
            if (gardenCommandFailed || agentCommandFailed || agentFaulted)
                GUILayout.Label(T("agent.craft.unavailable"), RecipeStyle.OrderDetail);
            GUILayout.Space(Px(12));
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.FlexibleSpace();
            if (ready) DrawAgentCommand("execute", "agent.garden.run", gardenPlan, RecipeStyle.RowActionButton, OpenErrandOrder);
            else
            {
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && gardenCanPreview;
                if (Notebook.Button(T(gardenReviewed ? "agent.craft.recheck" : "agent.craft.preview"), RecipeStyle.RowActionButton,
                    GUILayout.ExpandWidth(false), GUILayout.Height(Px(28))))
                    DeferUiChange(() => ReviewGarden(language));
                GUI.enabled = enabled;
            }
            GUILayout.EndHorizontal();
        }

        void ReviewGarden(string language)
        {
            if (!gardenDestination.HasValue) return;
            gardenRequest = new AgentGardenRequest { destination = gardenDestination.Value, language = AgentLanguage(language) };
            gardenReply = AgentCraft.PreviewGarden(gardenRequest);
            gardenCommandFailed = !gardenRequest.Matches(gardenReply);
            if (Event.current != null) GUIUtility.keyboardControl = 0;
        }
    }
}
