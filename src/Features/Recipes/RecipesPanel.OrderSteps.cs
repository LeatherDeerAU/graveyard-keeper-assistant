using System;
using System.Collections.Generic;
using KeeperAssistantMod.Game;
using UnityEngine;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel
    {
        sealed class OrderRow
        {
            public string Item, Name, Place, Inputs, Fuel;
        }

        string orderRowsId, orderRowsLanguage;
        AgentCraftStep[] cachedOrderSteps;
        OrderRow[] orderRows;
        bool showAllSteps;

        void SampleOrderRows(AgentCraftStatus plan)
        {
            if (plan.rows == null || Event.current.type != EventType.Layout) return;
            if (orderRowsId != plan.id) showAllSteps = false;
            if (orderRowsId == plan.id && orderRowsLanguage == ItemLabels.Language && cachedOrderSteps == plan.rows) return;
            orderRowsId = plan.id;
            orderRowsLanguage = ItemLabels.Language;
            cachedOrderSteps = plan.rows;
            orderRows = new OrderRow[plan.rows.Length];
            for (int i = 0; i < orderRows.Length; ++i)
            {
                var step = plan.rows[i];
                var inputs = new List<string>();
                var fuel = new List<string>();
                if (step.materials != null)
                    foreach (var part in step.materials)
                    {
                        string partLabel = T("agent.craft.amount", GoalItemTitle(part.item), part.count);
                        (part.fuel ? fuel : inputs).Add(partLabel);
                    }
                string title = T(step.kind == "mine" ? "agent.craft.minimum" : "agent.craft.amount", GoalItemTitle(step.item), step.count);
                orderRows[i] = new OrderRow { Item = step.item, Name = title, Place = step.place,
                    Inputs = string.Join(", ", inputs.ToArray()), Fuel = string.Join(", ", fuel.ToArray()) };
            }
        }

        void DrawOrderIcon(string item, float size)
        {
            var icon = GUILayoutUtility.GetRect(Px(size), Px(size), GUILayout.Width(Px(size)), GUILayout.Height(Px(size)));
            Notebook.DrawItemIcon(icon, DrawIcon, item);
        }

        void DrawOrderSteps(AgentCraftStatus plan)
        {
            if (plan.rows == null || plan.rows.Length == 0) return;
            SampleOrderRows(plan);
            if (orderRows == null) return;
            bool active = plan.status == "running";
            int first = active ? plan.step : 0;
            int end = active ? first + 1 : showAllSteps ? orderRows.Length : Math.Min(3, orderRows.Length);
            bool narrow = Presentation.NotebookWidth < 555;
            for (int i = first; i < end && i < orderRows.Length; i++)
            {
                var row = orderRows[i];
                GUILayout.Space(Px(i == first ? 4 : 12));
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                DrawOrderIcon(row.Item, 34);
                GUILayout.Space(Px(10));
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
                GUILayout.Label(row.Name, RecipeStyle.OrderTitle);
                if (!string.IsNullOrEmpty(row.Inputs)) GUILayout.Label(row.Inputs, RecipeStyle.OrderDetail);
                if (!string.IsNullOrEmpty(row.Fuel))
                {
                    GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                    GUILayout.Label(T("agent.craft.fuel"), Theme.Meta, GUILayout.ExpandWidth(false));
                    GUILayout.Space(Px(6));
                    GUILayout.Label(row.Fuel, RecipeStyle.OrderDetail);
                    GUILayout.EndHorizontal();
                }
                if (narrow) GUILayout.Label(row.Place ?? "", Theme.Meta);
                GUILayout.EndVertical();
                if (!narrow)
                {
                    GUILayout.Space(Px(8));
                    GUILayout.Label(row.Place ?? "", RecipeStyle.OrderStation, GUILayout.Width(Px(154)), GUILayout.MinHeight(Px(30)));
                }
                GUILayout.EndHorizontal();
            }
            if (!active && orderRows.Length > 3)
            {
                GUILayout.Space(Px(6));
                if (Notebook.Button(T(showAllSteps ? "agent.craft.fewer" : "agent.craft.all", orderRows.Length),
                    RecipeStyle.InlineLink, GUILayout.Height(Px(26)), GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => showAllSteps = !showAllSteps);
            }
        }
    }
}
