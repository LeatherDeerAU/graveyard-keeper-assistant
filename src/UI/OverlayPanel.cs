using System;
using UnityEngine;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Persistence;

namespace KeeperAssistantMod.UI
{
    // Only drawing helpers are shared; feature panels receive their own state interfaces.
    public abstract class OverlayPanel
    {
        protected readonly OverlayPresentation Presentation;
        protected OverlayPanel(OverlayPresentation presentation)
        {
            Presentation = presentation;
        }
        // Shared composition for the notebook tabs.
        protected NotebookLayout Notebook { get { return Presentation.Theme.Notebook.Layout; } }
        protected GUIStyle text
        {
            get
            {
                return Presentation.Theme.Text;
            }
        }
        protected GUIStyle heading
        {
            get
            {
                return Presentation.Theme.Heading;
            }
        }
        protected float displayScale
        {
            get
            {
                return Presentation.Theme.Scale;
            }
        }
        protected string HoverHint
        {
            get
            {
                return Presentation.HoverHint;
            }
            set
            {
                Presentation.HoverHint = value;
            }
        }
        protected Action DeferredUiChange
        {
            get
            {
                return Presentation.DeferredChange;
            }
            set
            {
                Presentation.DeferredChange = value;
            }
        }
        protected float Px(float value)
        {
            return Presentation.Theme.Px(value);
        }
        protected string T(string key, params object[] args)
        {
            return KeeperAssistantMod.Localization.ModText.Get(key, KeeperAssistantMod.Game.ItemLabels.Language, args);
        }
        protected string Name(string id)
        {
            return Presentation.Labels.Name(id);
        }
        protected string DisplayItemTitle(string id) { return KeeperRecipes.Title(Name(id)); }
        protected string GoalItemTitle(string id)
        {
            int quality = KeeperRecipes.Quality(id);
            return DisplayItemTitle(id) + (quality == 0 ? "" : " · " + T("quality." + quality));
        }
        protected string GoalBackLabel(IGoalsPanelState goals, bool toOverview = false)
        {
            var goal = goals == null ? null : goals.ActiveGoal;
            if (goal == null || goal.item == null) return T("goals.backGoal");
            if (!toOverview && goals.IsGoalStepOpen)
            {
                var step = goals.ViewedGoalRecipe;
                return T("goals.backNamedRecipe", GoalItemTitle(step.title), step.StepQuantity);
            }
            return T("goals.backNamedGoal", GoalItemTitle(goal.item), goal.quantity);
        }
        protected string GoalStatusText(KeeperAssistantMod.Features.Goals.GoalProgress progress)
        {
            // A variable recipe can prevent an ingredient estimate, but the target and
            // the number of finished products are both known for a production goal.
            if (progress.craftOnly && progress.status == "goals.uncertain" && progress.remaining > 0)
                return T("goals.outputRemainder", progress.remaining);
            if (progress.status == "goals.checkStationResource")
                return T("goals.outputRemainder", progress.remaining);
            return T(progress.status);
        }
        protected string QualityHint(KeeperAssistantMod.Core.ItemQualities qualities, bool group)
        {
            if (!qualities.Any) return null;
            var names = new System.Collections.Generic.List<string>();
            for (int quality = 1; quality <= 3; quality++)
                if (qualities.Contains(quality)) names.Add(T("quality." + quality));
            string title = string.Join(", ", names.ToArray());
            return group ? T("item.availableQualities", title) : title;
        }
        protected string NPCName(string id)
        {
            return ItemLabels.NPCName(id);
        }
        protected void DrawNpcPortrait(string id)
        {
            float size = Px(NotebookLayout.NpcPortraitSize);
            var rect = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
            var sprite = Presentation.Icons.NpcPortrait(id);
            if (sprite != null) DrawSprite(rect, sprite);
            GUILayout.Space(Px(6));
        }
        protected void DrawQuestIcon(Rect rect, string npc)
        {
            if (Event.current.type != EventType.Repaint) return;
            var portrait = Presentation.Icons.NpcPortrait(npc == "player" ? null : npc);
            if (portrait != null) DrawSprite(rect, portrait);
            else GUI.DrawTexture(rect, Presentation.Theme.NowGame.QuestIcon, ScaleMode.ScaleToFit);
        }
        protected static bool MatchesNpc(string name, string query)
        {
            return (name ?? "").IndexOf(query.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0;
        }
        protected string PhaseName(string id)
        {
            return ItemLabels.PhaseName(id);
        }
        protected string StationName(string id)
        {
            return ItemLabels.StationName(id);
        }
        protected void DeferUiChange(Action change)
        {
            Presentation.DeferredChange = change;
        }
        protected void DrawIcon(Rect rect, string id)
        {
            Presentation.Icons.DrawIcon(rect, id);
        }
        protected void DrawQualityIcon(Rect rect, int quality)
        {
            Presentation.Theme.Items.DrawQualityMark(rect, quality);
        }
        protected void DrawSprite(Rect rect, Sprite sprite)
        {
            Presentation.Icons.DrawSprite(rect, sprite);
        }
        internal void DrawCycleDayIcon(Rect rect, int weekday)
        {
            var sprite = Presentation.Icons.CycleDaySprite(weekday);
            if (sprite != null) DrawSprite(rect, sprite);
        }
        internal GUIStyle AvailabilityStyle(NpcAvailability availability)
        {
            var theme = Presentation.Theme.NowGame;
            return availability.AvailableNow ? theme.Available
                : availability.HasWarning ? theme.AvailabilityWarning : theme.Availability;
        }
        internal GUIStyle AvailabilityChipStyle(NpcAvailability availability)
        {
            var theme = Presentation.Theme.NowGame;
            return availability.AvailableNow ? theme.ChipAvailable
                : availability.HasWarning ? theme.ChipWarning : theme.ChipMuted;
        }
        internal Texture2D AvailabilityDot(NpcAvailability availability)
        {
            var theme = Presentation.Theme.NowGame;
            return availability.AvailableNow ? theme.DotAvailable
                : availability.HasWarning ? theme.DotWarning : theme.DotMuted;
        }
        internal float AvailabilityHeight(NpcAvailability availability)
        {
            return Mathf.Max(Px(22), Mathf.Ceil(AvailabilityStyle(availability).lineHeight) + Px(4));
        }
        internal float AvailabilityWidth(NpcAvailability availability, string caption, bool showIcon = true, bool quietPresent = false)
        {
            if (string.IsNullOrEmpty(caption)) return 0;
            if (quietPresent && availability.State == NpcAvailabilityState.Present)
                return Px(12) + Mathf.Ceil(Presentation.Theme.NowGame.PresentPlain.CalcSize(new GUIContent(caption)).x);
            float icon = showIcon && availability.VisitDay.HasValue ? Px(22) : 0;
            return Mathf.Ceil(AvailabilityStyle(availability).CalcSize(new GUIContent(caption)).x) + icon + Px(14);
        }
        internal void DrawAvailability(Rect rect, NpcAvailability availability, string caption, bool singleLine = false, bool showIcon = true, bool quietPresent = false)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(caption)) return;
            if (quietPresent && availability.State == NpcAvailabilityState.Present)
            {
                var plain = Presentation.Theme.NowGame.PresentPlain;
                float dot = Px(6);
                GUI.DrawTexture(new Rect(rect.x, rect.center.y - dot / 2, dot, dot), Presentation.Theme.NowGame.DotAvailable);
                var plainRect = new Rect(rect.x + dot + Px(6), rect.y, Mathf.Max(1f, rect.width - dot - Px(6)), rect.height);
                string fit = Notebook.FitSingleLine(caption, plain, plainRect.width);
                GUI.Label(plainRect, fit, plain);
                if (fit != caption && rect.Contains(Event.current.mousePosition)) HoverHint = caption;
                return;
            }
            var style = AvailabilityStyle(availability);
            float padX = Px(7);
            bool hasIcon = showIcon && availability.VisitDay.HasValue;
            float iconSize = Px(20);
            float iconSpace = hasIcon ? iconSize + Px(2) : 0;
            float chipH = Mathf.Min(rect.height, AvailabilityHeight(availability));
            float chipW = Mathf.Min(rect.width, AvailabilityWidth(availability, caption, showIcon));
            var chip = new Rect(rect.x, rect.center.y - chipH / 2, chipW, chipH);
            GUI.Box(chip, GUIContent.none, AvailabilityChipStyle(availability));
            if (hasIcon)
                DrawCycleDayIcon(new Rect(chip.x + Px(5), chip.center.y - iconSize / 2, iconSize, iconSize),
                    availability.VisitDay.Value);
            var textRect = new Rect(chip.x + padX + iconSpace, chip.y, Mathf.Max(1f, chip.width - padX * 2 - iconSpace), chip.height);
            string displayed = Notebook.FitSingleLine(caption, style, textRect.width);
            GUI.Label(textRect, displayed, style);
            if (displayed != caption && chip.Contains(Event.current.mousePosition)) HoverHint = caption;
        }
        protected Sprite ItemSprite(string id)
        {
            return Presentation.Icons.ItemSprite(id);
        }
        protected GUIStyle LinkButton
        {
            get
            {
                return Presentation.Theme.Button;
            }
        }
        protected void Label(string value)
        {
            GUILayout.Label(value, text);
        }
        protected void Header(string value)
        {
            GUILayout.Space(Px(8));
            GUILayout.Label(value, heading);
        }
        protected void Small(string value)
        {
            GUILayout.Label(value, Presentation.Theme.SmallText);
        }
        protected void Search(KeeperPlanState.ListView list, string hint, int portion)
        {
            GUILayout.BeginHorizontal();
            Small(hint);
            string next = GUILayout.TextField(list.query ?? "", 100);
            GUILayout.EndHorizontal();
            if (next != list.query)
            {
                list.query = next;
                list.limit = portion;
                list.x = list.y = 0;
            }
        }
        protected void NowIcon(string item)
        {
            // Use the game's item sprites; unavailable art falls back to the story scroll.
            if (string.IsNullOrEmpty(item) || ItemSprite(item) == null)
                item = "story:1";
            DrawIcon(GUILayoutUtility.GetRect(Px(34), Px(38), GUILayout.Width(Px(34))), item);
        }
        protected string AcquireHint(string id)
        {
            return KeeperAssistantMod.Features.Recipes.ItemKnowledge.Description(id, KeeperAssistantMod.Game.ItemLabels.Language)
                ?? T("item.unknownSource");
        }
        protected void ItemRow(string id, string label)
        {
            GUILayout.BeginHorizontal();
            var rect = GUILayoutUtility.GetRect(Px(30), Px(30), GUILayout.Width(Px(30)));
            DrawIcon(rect, id);
            GUILayout.Label(label, text, GUILayout.MinHeight(Px(30)));
            GUILayout.EndHorizontal();
        }
    }
}
