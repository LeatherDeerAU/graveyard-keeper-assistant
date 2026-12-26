using System;
using KeeperAssistantMod.Core;
using UnityEngine;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel
    {
        string errandApproachKind, errandApproachKey;
        AgentApproachTarget[] errandApproachTargets;

        void SetErrandApproach(string kind, string key)
        {
            errandApproachKind = kind;
            errandApproachKey = key;
            if (key != null && AgentCraft.SupportsApproach && errandApproachTargets == null)
                errandApproachTargets = AgentCraft.Destinations(AgentLanguage(Game.ItemLabels.Language));
        }

        void DrawErrandApproach()
        {
            GUILayout.Space(Px(4));
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            string label = T("agent.errand.approach");
            string fullLabel = label;
            if (errandApproachKey != null)
            {
                var target = errandApproachTargets == null ? null : Array.Find(errandApproachTargets, value =>
                    value != null && value.kind == errandApproachKind && value.key == errandApproachKey);
                fullLabel = target == null ? T("agent.errand.approachUnavailable") : target.name;
                GUILayout.Label(T("agent.errand.afterCollecting"), RecipeStyle.OrderMeta, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26)));
                GUILayout.Space(Px(6));
                label = Notebook.FitSingleLine(fullLabel, RecipeStyle.RowButton, Px(Mathf.Max(80, Presentation.NotebookWidth - 240)));
            }
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && ShowApproach;
            if (Notebook.Button(label, RecipeStyle.RowButton, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26))))
                DeferUiChange(() =>
                {
                    errandApproachTargets = AgentCraft.Destinations(AgentLanguage(Game.ItemLabels.Language));
                    ChangeErrandPage(ErrandPage.Approach);
                });
            GUI.enabled = enabled;
            if (label != fullLabel && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)) HoverHint = fullLabel;
            if (errandApproachKey != null)
            {
                GUILayout.Space(Px(6));
                if (Notebook.Button("×", RecipeStyle.RowButton, GUILayout.Width(Px(32)), GUILayout.Height(Px(26))))
                    DeferUiChange(() => { SetErrandApproach(null, null); ClearErrandPlan(); });
                if (GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)) HoverHint = T("agent.errand.removeApproach");
            }
            GUILayout.EndHorizontal();
        }

        void DrawApproachPicker()
        {
            GUILayout.Label(T("agent.errand.approach"), Theme.Header);
            GUILayout.Space(Px(8));
            if (errandApproachTargets == null || errandApproachTargets.Length == 0)
            {
                GUILayout.Label(T("agent.errand.noApproaches"), RecipeStyle.OrderDetail);
                return;
            }
            DrawErrandSearch(T("agent.errand.searchApproach"));
            string search = KeeperText.SearchSpelling(errandSearch.Trim());
            int matches = 0;
            foreach (var target in errandApproachTargets)
            {
                if (target == null || !AgentApproachTarget.Valid(target.kind, target.key) || string.IsNullOrEmpty(target.name) ||
                    KeeperText.SearchSpelling(target.name + " " + target.place).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (matches++ >= errandLimit) continue;
                if (Notebook.NavigationRow(target.name, target.place, Presentation.Theme.Journal.TaskRow))
                    DeferUiChange(() =>
                    {
                        SetErrandApproach(target.kind, target.key);
                        ClearErrandPlan();
                        OpenErrandDraftFromPicker();
                    });
                GUILayout.Space(Px(4));
            }
            if (matches == 0) GUILayout.Label(T("common.empty"), RecipeStyle.OrderDetail);
            DrawErrandMore(matches);
        }
    }
}
