using System;
using System.Globalization;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Features.Quests;
using UnityEngine;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel
    {
        internal QuestGuideService Quests { get; set; }
        QuestReserveOption[] agentQuestOptions;
        QuestReserveOption agentQuestReserve;
        IGameSnapshotView agentQuestSnapshot;
        RecipeDefinition agentQuestRecipe;
        bool agentQuestPicking;
        int agentQuestLimit;

        void ClearQuestReserve()
        {
            agentQuestSnapshot = null;
            agentQuestRecipe = null;
            agentQuestOptions = null;
            agentQuestReserve = null;
            agentQuestPicking = false;
        }

        void SampleQuestReserve(IGameSnapshotView snapshot)
        {
            if (Quests == null || Event.current.type != EventType.Layout ||
                agentQuestSnapshot == snapshot && agentQuestRecipe == pinDraftRecipe) return;
            agentQuestSnapshot = snapshot;
            agentQuestRecipe = pinDraftRecipe;
            agentQuestOptions = Quests.CraftReserveOptions(agentQuestRecipe, snapshot)
                .Where(option => option.Amount <= 999).OrderBy(option => option.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
            if (agentQuestReserve != null)
            {
                var previous = agentQuestReserve;
                agentQuestReserve = agentQuestOptions.FirstOrDefault(option => option.Item == previous.Item &&
                    option.TaskKey == previous.TaskKey && option.Amount == previous.Amount);
            }
        }

        void DrawQuestReserveButton(bool gap = false)
        {
            if (agentQuestOptions == null || agentQuestOptions.Length == 0) return;
            if (gap) GUILayout.Space(Px(6));
            if (Notebook.Button(T("agent.craft.questReserve"), agentQuestPicking ? RecipeStyle.RowButtonActive : RecipeStyle.RowButton,
                GUILayout.Height(Px(26)), GUILayout.ExpandWidth(false)))
                DeferUiChange(() => { agentQuestPicking = !agentQuestPicking; agentQuestLimit = 4; });
        }

        void DrawQuestReserveChoices()
        {
            if (!agentQuestPicking || agentQuestOptions == null || agentQuestOptions.Length == 0) return;
            GUILayout.Space(Px(6));
            for (int i = 0; i < Math.Min(agentQuestOptions.Length, agentQuestLimit); i++)
            {
                var option = agentQuestOptions[i];
                string amount = T("agent.craft.amount", GoalItemTitle(option.Item), option.Amount);
                if (Notebook.NavigationRow(option.Title, amount, Presentation.Theme.Journal.TaskRow))
                    DeferUiChange(() =>
                    {
                        agentQuestReserve = option;
                        agentReserveIndex = option.Ingredient;
                        agentReserveText = option.Amount.ToString(CultureInfo.InvariantCulture);
                        agentQuestPicking = false;
                    });
                GUILayout.Space(Px(4));
            }
            if (agentQuestOptions.Length > agentQuestLimit && Notebook.Button(T("common.more"), RecipeStyle.InlineLink, GUILayout.Height(Px(26))))
                DeferUiChange(() => agentQuestLimit += 4);
        }
    }
}
