using System;
using System.Collections.Generic;
using KeeperAssistantMod.Game;
using UnityEngine;

namespace KeeperAssistantMod.Features.Recipes
{
    public sealed partial class RecipesPanel
    {
        sealed class ReceiptRow
        {
            public string Item, Label, Action, Place, Kept, ReserveHint;
        }

        AgentReceipt[] receiptSource;
        string receiptLanguage, receiptOrder;
        readonly List<ReceiptRow> receiptRows = new List<ReceiptRow>();
        bool showAllReceipts;

        static string ReceiptKey(string kind)
        {
            switch (kind)
            {
                case "fuel": return "agent.craft.fuel";
                case "made": case "mine": case "gather": case "paid": case "prepared": case "reserve":
                case "store": case "take": case "used": return "agent.receipt." + kind;
                default: return null;
            }
        }

        void SampleReceipts(AgentCraftStatus plan)
        {
            if (Event.current.type != EventType.Layout || (receiptSource == plan.receipts &&
                receiptLanguage == ItemLabels.Language && receiptOrder == plan.id)) return;
            if (receiptOrder != plan.id) showAllReceipts = false;
            receiptOrder = plan.id;
            receiptLanguage = ItemLabels.Language;
            receiptSource = plan.receipts;
            receiptRows.Clear();
            foreach (var row in plan.receipts)
            {
                if (row == null || string.IsNullOrEmpty(row.item) || row.count < 0) continue;
                string key = ReceiptKey(row.kind);
                if (key == null) continue;
                if (row.kind == "reserve" && row.minimum > 0 && string.IsNullOrEmpty(row.place))
                {
                    var used = receiptRows.Find(r => r.Item == row.item && r.Kept == null && string.IsNullOrEmpty(r.Place));
                    if (used != null)
                    {
                        used.Kept = T("agent.receipt.left", row.count);
                        used.ReserveHint = T("agent.receipt.reserved", row.minimum);
                        continue;
                    }
                }
                string balance = null;
                if (row.bagAfter.HasValue) balance = T("agent.receipt.bag", row.bagAfter.Value);
                else if (row.chestAfter.HasValue && row.chestAfter.Value != row.count)
                    balance = T("agent.receipt.chest", row.chestAfter.Value);
                receiptRows.Add(new ReceiptRow
                {
                    Item = row.item,
                    Label = T("agent.craft.amount", GoalItemTitle(row.item), row.count),
                    Action = T(key),
                    ReserveHint = row.kind == "reserve" && row.minimum > 0 ? T("agent.receipt.reserved", row.minimum) : null,
                    Kept = balance,
                    Place = row.chest.HasValue ? ErrandPlace(row.chest.Value) ?? row.place : row.place
                });
            }
        }

        void DrawReceipts(AgentCraftStatus plan)
        {
            SampleReceipts(plan);
            bool narrow = Presentation.NotebookWidth < 500;
            int visible = showAllReceipts ? receiptRows.Count : Math.Min(4, receiptRows.Count);
            for (int i = 0; i < visible; i++)
            {
                var row = receiptRows[i];
                GUILayout.Space(Px(i == 0 ? 8 : 6));
                GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
                if (!narrow)
                {
                    GUILayout.Label(row.Action, RecipeStyle.OrderMeta, GUILayout.Width(Px(116)), GUILayout.Height(Px(28)));
                    GUILayout.Space(Px(6));
                }
                DrawOrderIcon(row.Item, 28);
                GUILayout.Space(Px(10));
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
                if (narrow) GUILayout.Label(row.Action, Theme.Meta);
                GUILayout.Label(row.Label, RecipeStyle.OrderTitle, GUILayout.MinHeight(Px(24)));
                if (!string.IsNullOrEmpty(row.Place)) GUILayout.Label(row.Place, RecipeStyle.OrderDetail);
                if (narrow && row.Kept != null) GUILayout.Label(row.Kept, RecipeStyle.OrderDetail);
                GUILayout.EndVertical();
                if (!narrow && row.Kept != null)
                {
                    GUILayout.Space(Px(8));
                    GUILayout.Label(row.Kept, RecipeStyle.OrderStation, GUILayout.Width(Px(116)), GUILayout.MinHeight(Px(28)));
                }
                GUILayout.EndHorizontal();
                if (row.ReserveHint != null && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                    HoverHint = row.ReserveHint;
            }
            if (receiptRows.Count > 4)
            {
                GUILayout.Space(Px(6));
                if (Notebook.Button(T(showAllReceipts ? "agent.craft.fewer" : "agent.receipt.all", receiptRows.Count),
                    RecipeStyle.InlineLink, GUILayout.Height(Px(26)), GUILayout.ExpandWidth(false)))
                    DeferUiChange(() => showAllReceipts = !showAllReceipts);
            }
            if (visible > 0 && !string.IsNullOrEmpty(plan.advice)) GUILayout.Space(Px(12));
        }
    }
}
