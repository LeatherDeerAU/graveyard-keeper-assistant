using System;
using System.Collections.Generic;
using System.Linq;
using KeeperAssistantMod.Core;
using KeeperAssistantMod.Game;
using KeeperAssistantMod.Localization;
using KeeperAssistantMod.Features.Quests;
using KeeperAssistantMod.Features.Now;
using KeeperAssistantMod.Features.Recipes;
using KeeperAssistantMod.Persistence;
using KeeperAssistantMod.UI;
using UnityEngine;

namespace KeeperAssistantMod.Features.Quests
{
    public sealed class QuestPanel : OverlayPanel
    {
        internal Func<bool> CanCollectQuest { get; set; }
        internal Action<ItemAmount[]> OpenQuestErrand { get; set; }
        IGameSnapshotView questErrandSnapshot;
        string questErrandKey;
        ItemAmount[] questErrandTargets;
        bool showQuestErrand;
        readonly IQuestPanelState state;
        readonly QuestGuideService quests;
        readonly IRecipeLookup recipeIndex;
        readonly Action<string> openTechnology;
        readonly Action<string> openCharacter;
        readonly Action<string, string, string> openQuestMap;
        readonly Func<bool> canOpenQuestMap;
        readonly Func<string, bool> canOpenCharacter;
        readonly NpcFinderCard finder;
        readonly DialogueReadingState reading = new DialogueReadingState();
        readonly Dictionary<string, Rect> dialogueHeaders = new Dictionary<string, Rect>();
        readonly HashSet<string> collapsedActiveOwners = new HashSet<string>();
        readonly HashSet<string> collapsedCompletedOwners = new HashSet<string>();
        readonly Dictionary<TaskInfo, QuestHelp> journalHelp = new Dictionary<TaskInfo, QuestHelp>();
        IGameSnapshotView journalSnapshot;
        ILookup<string, TaskInfo> journalGroups;
        bool availableNowOnly;
        string readingTask, measuredKey, expandedFinder;
        DialogueBlock measuredBlock;
        Rect measuredHeader, measuredBody, stickyScreen;
        Rect stickyViewport;
        float pageBottom;
        bool stickyVisible, stickyPressed;
        NotebookTheme owner;
        GUIStyle track, tracked, row, rowText, rowDetail, countText, routeSummary, routeCurrent, routeOther;
        Texture2D timelineRule;
        QuestJournalTheme Style { get { return Presentation.Theme.Journal; } }
        void Prepare()
        {
            if (owner == Presentation.Theme.Notebook) return;
            owner = Presentation.Theme.Notebook;
            stickyVisible = false; dialogueHeaders.Clear(); reading.ReleasePadding();
            track = Style.Track; tracked = Style.Tracked; row = Style.ItemHit;
            rowText = Style.ItemTitle; rowDetail = Style.ItemDetail; countText = Style.ItemCount;
            routeSummary = Style.RouteSummary;
            routeCurrent = Style.RouteCurrent; routeOther = Style.RouteOther;
            timelineRule = Style.TimelineRule;
        }
        public QuestPanel(OverlayPresentation p, IQuestPanelState state, QuestGuideService quests, Action<string> openTechnology,
            Action<string> openCharacter = null, Func<string, bool> canOpenCharacter = null,
            Action<string, string, string> openQuestMap = null, Func<bool> canOpenQuestMap = null, NpcNavigation navigation = null, IRecipeLookup recipeIndex = null)
            : base(p)
        {
            this.recipeIndex = recipeIndex;
            this.state = state; this.quests = quests;
            this.openTechnology = openTechnology;
            this.openCharacter = openCharacter; this.canOpenCharacter = canOpenCharacter;
            this.openQuestMap = openQuestMap; this.canOpenQuestMap = canOpenQuestMap;
            finder = new NpcFinderCard(p, navigation);
        }
        public void Render(IGameSnapshotView snapshot)
        { Render(snapshot, KeeperDisplay.PanelWidth * displayScale - Presentation.Theme.Shell.Window.padding.horizontal); }
        internal void Render(IGameSnapshotView snapshot, float viewportWidth)
        {
            Prepare();
            if (Event.current.type == EventType.Layout && readingTask != state.ExpandedTask)
            { reading.Reset(); readingTask = state.ExpandedTask; stickyVisible = false; expandedFinder = null; }
            if (Event.current.type == EventType.Repaint)
            { dialogueHeaders.Clear(); measuredBlock = null; measuredKey = null; }
            Notebook.BeginBlock(Style.Page);
            if (state.HasFeedback("tasks"))
            {
                GUILayout.Label(state.Feedback, Style.Meta);
                GUILayout.Space(Px(10));
            }
            if (state.ExpandedTask == null) DrawList(snapshot, viewportWidth);
            else DrawCard(snapshot, viewportWidth);
            Notebook.EndBlock();
            if (Event.current.type == EventType.Repaint) pageBottom = ScreenRect(GUILayoutUtility.GetLastRect()).yMax;
            GUILayout.Space(reading.Padding);
        }
        void DrawList(IGameSnapshotView snapshot, float viewportWidth)
        {
            string character = state.QuestCharacter;
            if (character != null)
            {
                DrawCharacterList(character, snapshot);
                return;
            }
            string query = Notebook.SearchField("questJournalSearch", state.List.query, T("quests.search"));
            string search = (state.List.query ?? "").Trim();
            if (!ReferenceEquals(snapshot, journalSnapshot))
            {
                journalSnapshot = snapshot;
                journalHelp.Clear();
            }
            int current = state.CompletedTasks ? 3 : state.OnlyFavorites ? 2 : availableNowOnly ? 1 : 0;
            if (Event.current.type == EventType.Layout || journalGroups == null)
                journalGroups = quests.JournalTasks(snapshot).Where(t =>
                    quests.IsComplete(t, snapshot) == state.CompletedTasks &&
                    (!state.OnlyFavorites || state.QuestOnHud(QuestGuideService.CardKey(t))) &&
                    (search.Length == 0 || (JournalTitle(t, snapshot) + " " + OwnerName(t, snapshot.Language))
                        .IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (t.text != null && t.text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)) &&
                    (current != 1 || StepAvailable(t, snapshot)))
                    .OrderBy(t => QuestGuideService.Character(t) == null ? 0 : 1).ThenBy(t => OwnerName(t, snapshot.Language))
                    .ThenBy(t => t.id, StringComparer.Ordinal).ToLookup(t => QuestGuideService.Character(t) ?? "player");
            bool showMatches = search.Length != 0 || state.OnlyFavorites;
            var collapsed = state.CompletedTasks ? collapsedCompletedOwners : collapsedActiveOwners;
            float width = Mathf.Max(1f, viewportWidth - GUI.skin.verticalScrollbar.fixedWidth -
                GUI.skin.verticalScrollbar.margin.left - Style.Page.padding.horizontal);
            GUILayout.Space(Px(13));
            int filter = DrawJournalFilters(journalGroups, collapsed, showMatches, current, width);
            if (query != state.List.query || filter != current)
                DeferUiChange(() =>
                {
                    state.List.query = query;
                    state.List.limit = 16;
                    state.List.x = state.List.y = 0;
                    availableNowOnly = filter == 1;
                    state.OnlyFavorites = filter == 2;
                    state.CompletedTasks = filter == 3;
                });
            GUILayout.Space(Px(8));
            foreach (var group in journalGroups) DrawJournalGroup(group, snapshot, collapsed, showMatches, width);
            if (journalGroups.Count == 0)
            {
                Notebook.BeginBlock(Style.SubtleBlock);
                GUILayout.Label(T("quests.empty"), Style.Body);
                Notebook.EndBlock();
            }
        }
        static readonly string[] journalFilters = { "ui.active", "npc.availableNow", "ui.onHud", "quests.completedFilter" };
        int DrawJournalFilters(ILookup<string, TaskInfo> groups, HashSet<string> collapsed, bool showMatches, int current, float width)
        {
            var owners = showMatches ? Array.Empty<string>() : groups.Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            bool anyOpen = owners.Any(owner => !collapsed.Contains(owner));
            var collapseLabel = new GUIContent(T(anyOpen ? "quests.collapseAll" : "quests.expandAll"));
            int filter = current;
            float used = 0;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < journalFilters.Length; i++)
            {
                var label = new GUIContent(T(journalFilters[i]));
                var style = i == 1
                    ? (i == current ? Style.FilterAvailable : Style.FilterAvailableIdle)
                    : (i == current ? Style.FilterActive : Style.Filter);
                float chipWidth = Mathf.Min(width, Mathf.Ceil(style.CalcSize(label).x));
                if (used != 0 && used + Px(5) + chipWidth > width)
                {
                    GUILayout.EndHorizontal();
                    GUILayout.Space(Px(5));
                    GUILayout.BeginHorizontal();
                    used = 0;
                }
                if (used != 0) GUILayout.Space(Px(5));
                if (Notebook.Button(label, style, GUILayout.Width(chipWidth), GUILayout.Height(Px(26)))) filter = i;
                if (i == 1 && Event.current.type == EventType.Repaint)
                {
                    var btn = GUILayoutUtility.GetLastRect();
                    float dot = Px(6);
                    var prev = GUI.color;
                    if (current != 1) GUI.color = new Color(1f, 1f, 1f, .72f);
                    GUI.DrawTexture(new Rect(btn.x + Px(8), btn.center.y - dot / 2, dot, dot), Presentation.Theme.NowGame.DotAvailable);
                    GUI.color = prev;
                }
                used += chipWidth + (used == 0 ? 0 : Px(5));
            }
            if (owners.Length != 0)
            {
                float collapseWidth = Mathf.Min(width, Mathf.Ceil(Style.Secondary.CalcSize(collapseLabel).x));
                if (used + Px(5) + collapseWidth > width)
                {
                    GUILayout.EndHorizontal();
                    GUILayout.Space(Px(5));
                    GUILayout.BeginHorizontal();
                }
                GUILayout.FlexibleSpace();
                if (Notebook.Button(collapseLabel, Style.Secondary, GUILayout.Width(collapseWidth)))
                    DeferUiChange(() => { if (anyOpen) collapsed.UnionWith(owners); else collapsed.ExceptWith(owners); });
            }
            GUILayout.EndHorizontal();
            return filter;
        }
        QuestHelp JournalHelp(TaskInfo task, IGameSnapshotView snapshot)
        {
            QuestHelp help;
            if (!journalHelp.TryGetValue(task, out help))
                journalHelp.Add(task, help = quests.Describe(task, snapshot));
            return help;
        }
        string JournalTitle(TaskInfo task, IGameSnapshotView snapshot)
        {
            return task.state == "Visible" && DialogueKnowledge.Find(task) != null
                ? JournalHelp(task, snapshot).Goal : quests.CurrentTaskTitle(task, snapshot);
        }
        string StepRecipient(TaskInfo task, IGameSnapshotView snapshot)
        {
            return NpcAvailability.StepRecipient(
                QuestGuideService.FinderCharacter(task, null), JournalHelp(task, snapshot).FinderCharacter);
        }
        bool StepAvailable(TaskInfo task, IGameSnapshotView snapshot)
        {
            string id = StepRecipient(task, snapshot);
            return id == null || NpcPresence.Read(id, snapshot.Weekday).AvailableNow;
        }
        void DrawJournalGroup(IGrouping<string, TaskInfo> group, IGameSnapshotView snapshot, HashSet<string> collapsed, bool showMatches, float width)
        {
            var first = group.First();
            string ownerName = OwnerName(first, snapshot.Language);
            int count = group.Count();
            string owner = QuestGuideService.Character(first);
            var availability = NpcPresence.Read(owner, snapshot.Weekday);
            bool showBadge = !state.CompletedTasks && QuestGuideService.IsFinderCharacter(owner) &&
                (availability.VisitDay.HasValue || !availability.AvailableNow);
            string badge = showBadge ? availability.Summary(snapshot.Language) : null;
            if (count == 1)
            {
                string key = QuestGuideService.CardKey(first);
                string status = JournalStatus(state.IsFavorite(key));
                string caption = status == null ? ownerName : ownerName + " · " + status;
                NpcAvailability stepAvail;
                string step = JournalStepCaption(first, owner, snapshot, out stepAvail);
                bool dim = !state.CompletedTasks && !StepAvailable(first, snapshot);
                if (DrawJournalHeader(group.Key, caption, badge, availability, JournalTitle(first, snapshot), step,
                    stepAvail, dim, "›", true, width))
                    DeferUiChange(() => state.ToggleTask(key));
                Notebook.Rule();
                return;
            }

            bool open = showMatches || !collapsed.Contains(group.Key);
            string indicator = count + (showMatches ? "" : "  " + NotebookLayout.DisclosureMark(open));
            if (DrawJournalHeader(group.Key, ownerName, badge, availability, null, null, default(NpcAvailability), false, indicator, !showMatches, width))
                DeferUiChange(() => { if (open) collapsed.Add(group.Key); else collapsed.Remove(group.Key); });
            var visible = open ? group : group.Where(task => state.IsFavorite(QuestGuideService.CardKey(task)));
            if (visible.Any()) DrawJournalChildren(visible, owner, snapshot);
            Notebook.Rule();
        }
        bool DrawJournalHeader(string id, string name, string badge, NpcAvailability availability, string title,
            string step, NpcAvailability stepAvailability, bool dim, string indicator, bool interactive, float width)
        {
            var nameStyle = title == null ? Style.GroupTitle : Style.Owner;
            var titleStyle = dim ? Style.UnavailableTitle : Presentation.Theme.Notebook.Title;
            float nameWidth = Mathf.Ceil(nameStyle.CalcSize(new GUIContent(name)).x);
            float badgeWidth = badge == null ? 0 : AvailabilityWidth(availability, badge);
            float endWidth = Mathf.Max(Px(24), Style.JournalGroupCount.CalcSize(new GUIContent(indicator)).x);
            float inner = Mathf.Max(1f, width - Px(61) - endWidth);
            bool inline = badge != null && nameWidth + Px(8) + badgeWidth <= inner;
            float nameHeight = nameStyle.CalcHeight(new GUIContent(name), inner);
            float badgeHeight = badge == null ? 0 : AvailabilityHeight(availability);
            float headingHeight = inline ? Mathf.Max(nameHeight, badgeHeight) : nameHeight + (badge == null ? 0 : Px(4) + badgeHeight);
            float titleHeight = title == null ? 0 : titleStyle.CalcHeight(new GUIContent(title), inner);
            float stepHeight = step == null ? 0 : AvailabilityHeight(stepAvailability);
            float body = headingHeight + (title == null ? 0 : Px(3) + titleHeight) + (step == null ? 0 : Px(4) + stepHeight);
            var row = GUILayoutUtility.GetRect(0, Mathf.Max(Px(46), body + Px(12)), GUILayout.ExpandWidth(true));
            bool clicked = interactive && Notebook.Focus(row, GUI.Button(row, GUIContent.none, Style.JournalGroup));
            if (Event.current.type != EventType.Repaint) return clicked;

            DrawQuestIcon(new Rect(row.x + Px(9), row.center.y - Px(16), Px(32), Px(32)), id);
            float x = row.x + Px(49);
            float y = row.center.y - body / 2;
            GUI.Label(new Rect(x, y + (inline ? Mathf.Max(0, (headingHeight - nameHeight) / 2) : 0), inline ? nameWidth : inner, nameHeight), name, nameStyle);
            if (badge != null)
            {
                var rect = inline
                    ? new Rect(x + nameWidth + Px(8), y + Mathf.Max(0, (headingHeight - badgeHeight) / 2), Mathf.Min(badgeWidth, inner - nameWidth - Px(8)), badgeHeight)
                    : new Rect(x, y + nameHeight + Px(4), inner, badgeHeight);
                DrawAvailability(rect, availability, badge);
            }
            y += headingHeight + Px(3);
            if (title != null) GUI.Label(new Rect(x, y, inner, titleHeight), title, titleStyle);
            if (step != null) DrawAvailability(new Rect(x, y + titleHeight + Px(4), inner, stepHeight), stepAvailability, step);
            GUI.Label(new Rect(row.xMax - endWidth - Px(6), row.y, endWidth, row.height), indicator, Style.JournalGroupCount);
            return clicked;
        }
        string JournalStepCaption(TaskInfo task, string owner, IGameSnapshotView snapshot, out NpcAvailability stepAvailability)
        {
            stepAvailability = default(NpcAvailability);
            if (state.CompletedTasks) return null;
            string recipient = StepRecipient(task, snapshot);
            if (recipient == null || NpcLocations.CanonicalId(recipient) == NpcLocations.CanonicalId(owner)) return null;
            stepAvailability = NpcPresence.Read(recipient, snapshot.Weekday);
            return NpcAvailability.WithPlace(T("npc.taskRecipient", CharacterName(recipient, snapshot.Language)),
                stepAvailability.Summary(snapshot.Language, includePlace: false));
        }
        void DrawJournalChildren(IEnumerable<TaskInfo> tasks, string owner, IGameSnapshotView snapshot)
        {
            GUILayout.Space(Px(4));
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false));
            GUILayout.Space(Px(51));
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            foreach (var task in tasks)
            {
                string key = QuestGuideService.CardKey(task);
                NpcAvailability stepAvail;
                string stepCaption = JournalStepCaption(task, owner, snapshot, out stepAvail);
                string caption = JournalStatus(state.IsFavorite(key));
                var titleStyle = !state.CompletedTasks && !StepAvailable(task, snapshot) ? Style.UnavailableTitle : null;
                Action<Rect> drawStepBadge = null;
                float stepBadgeH = 0;
                if (stepCaption != null)
                {
                    var capturedAvail = stepAvail;
                    string capturedCaption = stepCaption;
                    drawStepBadge = r => DrawAvailability(r, capturedAvail, capturedCaption);
                    stepBadgeH = AvailabilityHeight(capturedAvail);
                }
                if (Notebook.NavigationRow(JournalTitle(task, snapshot), caption, state.IsFavorite(key) ? Style.TrackedTaskRow : Style.TaskRow,
                    titleStyle: titleStyle, drawBadge: drawStepBadge, badgeHeight: stepBadgeH))
                    DeferUiChange(() => state.ToggleTask(key));
                GUILayout.Space(Px(4));
            }
            GUILayout.EndVertical();
            var listRect = GUILayoutUtility.GetLastRect();
            if (Event.current.type == EventType.Repaint && listRect.height > Px(6))
                GUI.DrawTexture(new Rect(listRect.x - Px(7), listRect.y + Px(2), Px(1), listRect.height - Px(6)), timelineRule);
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(4));
        }
        string JournalStatus(bool pinned)
        {
            if (!state.CompletedTasks) return pinned ? T("quests.tracked") : null;
            return pinned ? T("help.complete") + " · " + T("quests.tracked") : T("help.complete");
        }
        void DrawCharacterList(string character, IGameSnapshotView snapshot)
        {
            GUILayout.BeginHorizontal();
            if (openCharacter != null && canOpenCharacter != null && canOpenCharacter(character) &&
                Notebook.SecondaryLink(T("quests.characterBack")))
                DeferUiChange(() => openCharacter(character));
            GUILayout.FlexibleSpace();
            if (Notebook.SecondaryLink(T("quests.allJournal"))) DeferUiChange(state.ClearQuestCharacter);
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(10));
            GUILayout.BeginHorizontal();
            var portrait = Presentation.Icons.NpcPortrait(character);
            if (portrait != null)
            {
                float size = Px(NotebookLayout.NpcPortraitSize);
                DrawSprite(GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size)), portrait);
                GUILayout.Space(Px(10));
            }
            GUILayout.Label(CharacterName(character, snapshot.Language), Style.CharacterHeading,
                GUILayout.MinHeight(portrait == null ? 0 : Px(NotebookLayout.NpcPortraitSize)));
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(12));

            var tasks = quests.CharacterTasks(character, snapshot);
            if (tasks.Count == 0) { GUILayout.Label(T("quests.characterEmpty"), Style.Meta); return; }
            int finished = tasks.Count(t => quests.IsComplete(t, snapshot)), active = tasks.Count - finished;
            bool showFinished = active == 0 || finished > 0 && state.CompletedTasks;
            var list = state.List;
            string query = list.query ?? "";
            string activeLabel = T("quests.activeCount", active), finishedLabel = T("quests.finishedCount", finished);
            if (active > 0 && finished > 0)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Toggle(!showFinished, activeLabel, Style.Filter, GUILayout.MinHeight(Px(32))) && showFinished)
                    DeferUiChange(() => { state.CompletedTasks = false; list.query = ""; list.x = list.y = 0; });
                GUILayout.Space(Px(8));
                if (GUILayout.Toggle(showFinished, finishedLabel, Style.Filter, GUILayout.MinHeight(Px(32))) && !showFinished)
                    DeferUiChange(() => { state.CompletedTasks = true; list.query = ""; list.x = list.y = 0; });
                GUILayout.EndHorizontal();
            }
            else GUILayout.Label(showFinished ? finishedLabel : activeLabel, Style.Section);
            GUILayout.Space(Px(8));
            int groupSize = showFinished ? finished : active;
            if (groupSize > 5 || query.Length > 0)
            {
                string input = Notebook.SearchField("characterQuestSearch", query, T("quests.characterSearch"));
                if (input != query) DeferUiChange(() => { list.query = input; list.x = list.y = 0; });
                GUILayout.Space(Px(8));
            }
            bool found = false;
            foreach (var task in tasks.Where(t => quests.IsComplete(t, snapshot) == showFinished))
            {
                var card = quests.Describe(task, snapshot);
                if (!quests.MatchesSearch(task, snapshot, null, query) &&
                    card.Goal.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                found = true;
                string key = QuestGuideService.CardKey(task);
                string caption = state.IsFavorite(key) ? T("quests.tracked") : null;
                if (Notebook.NavigationRow(card.Goal.TrimEnd(' ', '.'), caption, Style.TaskRow, Style.Meta))
                    DeferUiChange(() => state.ToggleTask(key));
                GUILayout.Space(Px(8));
            }
            if (!found) GUILayout.Label(T("quests.empty"), Style.Meta);
        }
        string CharacterName(string id, string language)
        { return DialogueKnowledge.SpeakerName(id, language, NPCName); }
        string OwnerName(TaskInfo task, string language)
        {
            string character = QuestGuideService.Character(task);
            return character == null ? NPCName(task.npc) : CharacterName(character, language);
        }
        void DrawCard(IGameSnapshotView snapshot, float viewportWidth)
        {
            string key = state.ExpandedTask;
            var task = quests.CardTask(key, snapshot);
            string backLabel = state.QuestCharacter == null ? "quests.backList" : "quests.returnToCharacterList";
            if (Notebook.Button(T(backLabel), Style.Back, GUILayout.ExpandWidth(false)))
                DeferUiChange(() => state.ToggleTask(key));
            if (task == null) { GUILayout.Label(T("quests.inactive"), Style.Body); return; }
            var help = quests.Describe(task, snapshot, state.QuestMethod(key));
            if (expandedFinder != help.FinderCharacter) expandedFinder = null;
            GUILayout.Space(Px(8));
            Notebook.BeginBlock(Style.Goal);
            var scrollbar = GUI.skin.verticalScrollbar;
            float cardWidth = Mathf.Max(1, viewportWidth - scrollbar.fixedWidth - scrollbar.margin.left -
                Style.Page.padding.horizontal - Style.Goal.padding.horizontal);
            DrawGoalHeading(task, snapshot.Language, help, cardWidth);
            bool finderAtStep = help.FinderCharacter != null && help.CardAction != null &&
                help.Dialogue != null && help.Dialogue.DirectsStep;
            if (help.FinderCharacter != null && !finderAtStep) DrawFinder(help, snapshot, cardWidth);
            if (string.IsNullOrEmpty(help.CardAction)) DrawActionPlace(help);
            if (!string.IsNullOrEmpty(help.Description))
            {
                GUILayout.Space(Px(12));
                GUILayout.Label(help.Description, Style.Body);
            }
            if (!string.IsNullOrEmpty(help.Progress))
            {
                GUILayout.Space(Px(8));
                GUILayout.Label(help.Progress, Style.Meta);
            }
            Notebook.EndBlock();

            DrawCurrentStep(help, key, finderAtStep, snapshot, cardWidth);
            if (help.ShowPreparation) DrawPreparation(help, key);
            if (help.Dialogue != null && help.Dialogue.Conversations.Count > 0) DrawDialogues(help.Dialogue, snapshot);
            if (help.ShowRoute)
            {
                GUILayout.Space(Px(22));
                Notebook.SectionHeading(T("quests.steps"), null, Style.ItemCount, Style.PreparationRow);
                bool routeOpen = state.TaskSpoilers == key;
                string disclosure = (routeOpen ? "▾  " : "▸  ") + help.RouteSummary;
                if (Notebook.Button(disclosure, routeSummary, GUILayout.Height(Px(32)), GUILayout.ExpandWidth(true)))
                    DeferUiChange(() => state.ToggleTaskSpoilers(key));
                if (routeOpen)
                {
                    GUILayout.Space(Px(8));
                    GUILayout.BeginVertical(GUILayout.ExpandHeight(false));
                    DrawTimeline(help.RouteSteps, !help.IndependentRouteSteps);
                    GUILayout.EndVertical();
                }
            }
        }
        void DrawActionPlace(QuestHelp help)
        {
            if (string.IsNullOrEmpty(help.Place) ||
                (help.MapCharacter != null && help.MapCharacter == help.FinderCharacter)) return;
            GUILayout.Space(Px(6));
            GUILayout.Label(T("quests.findAt", help.Place), Style.Body);
        }
        void DrawFinder(QuestHelp help, IGameSnapshotView snapshot, float width)
        {
            string character = help.FinderCharacter;
            GUILayout.Space(Px(6));
            bool open = expandedFinder == character;
            string caption = T("npc.finderTitle", CharacterName(character, snapshot.Language));
            var availability = NpcPresence.Read(character, snapshot.Weekday);
            if (finder.DrawDisclosure(caption, open, availability, width))
                DeferUiChange(() => expandedFinder = open ? null : character);
            if (!open) return;
            GUILayout.Space(Px(2));
            bool meeting = character == help.MapCharacter;
            string landmark = meeting ? help.MapLandmark : null;
            string place = meeting ? help.Place : null;
            finder.DrawQuest(character, landmark, place,
                openQuestMap != null && canOpenQuestMap != null && canOpenQuestMap(),
                () => openQuestMap(character, landmark, place), width, availability);
        }
        void DrawGoalHeading(TaskInfo task, string language, QuestHelp help, float width)
        {
            string key = QuestGuideService.CardKey(task);
            bool pinned = state.IsFavorite(key);
            bool canTrack = pinned || !help.Completed;
            bool onHud = state.QuestOnHud(key);
            var goalsState = state as IGoalsPanelState;
            bool overlayOff = onHud && goalsState != null && !goalsState.GoalHud.visible;
            var button = new GUIContent(T(overlayOff ? "goals.selectedOff" : onHud ? "ui.onHud" : "ui.toHud") + (onHud ? " ›" : ""),
                T(onHud ? "goals.viewQuestGoal" : "quests.trackHint"));
            var buttonStyle = onHud ? tracked : track;
            float buttonWidth = Mathf.Min(width, Mathf.Ceil(buttonStyle.CalcSize(button).x));
            string character = QuestGuideService.Character(task);
            var portrait = character == null ? null : Presentation.Icons.NpcPortrait(character);
            string ownerName = OwnerName(task, language);
            var ownerLabel = new GUIContent(ownerName);
            float portraitSpace = portrait == null ? 0 : Px(24) + Px(6);
            float ownerWidth = Mathf.Min(width, Mathf.Ceil(Style.Owner.CalcSize(ownerLabel).x) + portraitSpace);
            string goal = help.Goal.TrimEnd(' ', '.');
            string status = help.Completed ? "✓ " + T("goals.complete") : null;
            bool inline = canTrack && ownerWidth + Px(12) + buttonWidth <= width;
            GUILayout.BeginHorizontal();
            float nameWidth = Mathf.Max(1f, ownerWidth - portraitSpace);
            float nameHeight = Style.Owner.CalcHeight(ownerLabel, nameWidth);
            float rowHeight = Mathf.Max(Px(24), nameHeight);
            var ownerRect = GUILayoutUtility.GetRect(ownerWidth, rowHeight, GUILayout.Width(ownerWidth), GUILayout.Height(rowHeight));
            if (Event.current.type == EventType.Repaint)
            {
                if (portrait != null)
                    DrawSprite(new Rect(ownerRect.x, ownerRect.center.y - Px(24) / 2, Px(24), Px(24)), portrait);
                var nameRect = new Rect(ownerRect.x + portraitSpace, ownerRect.center.y - nameHeight / 2, nameWidth, nameHeight);
                Style.Owner.Draw(nameRect, ownerLabel, false, false, false, false);
            }
            GUILayout.FlexibleSpace();
            if (inline)
            {
                GUILayout.Space(Px(12));
                DrawTrackingControl(key, button, buttonStyle, GUILayout.Width(buttonWidth), GUILayout.Height(Px(28)));
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(Px(4));
            bool statusInline = status != null &&
                Style.Header.CalcSize(new GUIContent(goal)).x + Px(12) +
                Style.CompletedStatus.CalcSize(new GUIContent(status)).x <= width;
            if (statusInline)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(goal, Style.Header, GUILayout.ExpandWidth(false));
                GUILayout.Space(Px(12));
                GUILayout.Label(status, Style.CompletedStatus, GUILayout.ExpandWidth(false));
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.Label(goal, Style.Header);
                if (status != null)
                {
                    GUILayout.Space(Px(4));
                    GUILayout.Label(status, Style.CompletedStatus);
                }
            }
            if (canTrack && !inline)
            {
                GUILayout.Space(Px(4));
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                DrawTrackingControl(key, button, buttonStyle, GUILayout.Width(Mathf.Min(width, buttonWidth)),
                    GUILayout.MinHeight(Px(28)));
                GUILayout.EndHorizontal();
            }
        }
        void DrawTrackingControl(string taskId, GUIContent button, GUIStyle style, params GUILayoutOption[] layout)
        {
            if (Notebook.Button(button, style, layout))
                DeferUiChange(() => { if (state.QuestOnHud(taskId)) state.OpenTrackedQuestGoal(taskId); else state.ShowQuestOnHud(taskId); });
            if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                HoverHint = button.tooltip;
        }
        void DrawCurrentStep(QuestHelp help, string key, bool finderAtStep, IGameSnapshotView snapshot, float width)
        {
            SampleQuestErrand(key, snapshot);
            string itemFact = help.Dialogue == null ? null : help.Dialogue.ItemFact;
            if (string.IsNullOrEmpty(help.CardAction) && string.IsNullOrEmpty(itemFact) && help.MaterialsSummary == null && !showQuestErrand) return;
            GUILayout.Space(Px(16));
            Notebook.SectionHeading(T("goals.currentStepHeading"), null, Style.ItemCount, Style.PreparationRow);
            Notebook.BeginBlock(Style.Step);
            if (!string.IsNullOrEmpty(help.CardAction))
            {
                string display = help.Dialogue == null ? null : help.Dialogue.DisplayAction;
                GUILayout.Label(display ?? help.CardAction, display == null ? Style.Body : Style.DialogueBody);
                if (finderAtStep) DrawFinder(help, snapshot, width);
                DrawActionPlace(help);
            }
            if (!string.IsNullOrEmpty(itemFact)) GUILayout.Label(itemFact, Style.Meta);
            var actionLink = help.Dialogue == null ? null : help.Dialogue.CurrentActionLink;
            if (actionLink != null && Notebook.Button(actionLink.Label, Style.Link, GUILayout.ExpandWidth(false)))
                OpenLink(key, actionLink);
            if (help.MaterialsSummary != null)
            {
                bool open = state.TaskHistory == key;
                if (Notebook.Button((open ? "▾  " : "▸  ") + help.MaterialsSummary, routeSummary,
                    GUILayout.MinHeight(Px(32)), GUILayout.ExpandWidth(true)))
                    DeferUiChange(() => state.ToggleTaskHistory(key));
                if (open)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Space(Px(16));
                    GUILayout.BeginVertical();
                    foreach (var kit in help.MaterialSets)
                    {
                        GUILayout.Label(kit.Title, kit.CanAct ? routeCurrent : Style.Body);
                        GUILayout.Label(kit.Contents, routeOther);
                        GUILayout.Space(Px(6));
                    }
                    if (help.AssemblyHint != null) GUILayout.Label(help.AssemblyHint, routeOther);
                    GUILayout.EndVertical();
                    GUILayout.EndHorizontal();
                }
            }
            if (showQuestErrand)
            {
                GUILayout.Space(Px(8));
                if (Notebook.Button(T("agent.errand.collectQuest"), Style.Link, GUILayout.ExpandWidth(false), GUILayout.Height(Px(26))))
                {
                    var targets = questErrandTargets;
                    DeferUiChange(() => OpenQuestErrand(targets));
                }
            }
            Notebook.EndBlock();
        }

        void SampleQuestErrand(string key, IGameSnapshotView snapshot)
        {
            if (Event.current.type != EventType.Layout) return;
            showQuestErrand = false;
            if (CanCollectQuest == null || !CanCollectQuest() || snapshot.InventoryIndex == null) return;
            if (questErrandSnapshot != snapshot || questErrandKey != key)
            {
                questErrandSnapshot = snapshot;
                questErrandKey = key;
                questErrandTargets = quests.ActiveMaterialTargets(key, snapshot);
            }
            showQuestErrand = questErrandTargets.Length > 0 && questErrandTargets.Length <= AgentErrandRequest.MaxLines &&
                questErrandTargets.All(item => item.count <= AgentErrandRequest.MaxAmount) &&
                questErrandTargets.Any(item => snapshot.InventoryIndex.InBackpack(item.id) < item.count);
        }
        void DrawPreparation(QuestHelp help, string taskId)
        {
            GUILayout.Space(Px(16));
            Notebook.SectionHeading(help.Section, help.PreparationCount, Style.ItemCount, Style.PreparationRow);
            foreach (var item in help.JournalItems)
                DrawHelpItem(item, taskId);
            foreach (var choice in help.Choices)
                if (Notebook.SecondaryLink(choice.Label))
                    DeferUiChange(() => state.ChooseQuestMethod(taskId, choice.Id));
        }
        void DrawDialogues(QuestDialogueJournal journal, IGameSnapshotView snapshot)
        {
            GUILayout.Space(Px(22));
            Notebook.SectionHeading(T("dialogue.past"), null, Style.ItemCount, Style.PreparationRow);
            reading.OpenSingle(journal.Conversations.Count == 1 ? state.ExpandedTask + "/" + journal.Conversations[0].Id : null);
            DrawDialogueBlocks(journal.Conversations, snapshot.Language);
        }
        void DrawDialogueBlocks(IEnumerable<DialogueBlock> blocks, string language)
        {
            foreach (var block in blocks)
            {
                string key = state.ExpandedTask + "/" + block.Id;
                bool open = reading.OpenKey == key;
                if (Notebook.Button((open ? "▾  " : "▸  ") + block.Title, Style.DialogueHeader))
                {
                    Rect header;
                    if (dialogueHeaders.TryGetValue(key, out header)) DeferDialogueToggle(key, header, header.y);
                }
                if (Event.current.type == EventType.Repaint)
                    dialogueHeaders[key] = ScreenRect(GUILayoutUtility.GetLastRect());
                if (!open) continue;
                bool portraitColumn = block.Groups.Any(group => Presentation.Icons.NpcPortrait(group.Speaker) != null);
                Notebook.BeginBlock(Style.Block);
                if (block.IncludesScript)
                {
                    GUILayout.Label(T("dialogue.script"), Style.Meta);
                    GUILayout.Space(Px(6));
                }
                foreach (var group in block.Groups)
                {
                    DrawDialogueGroup(group, language, portraitColumn);
                    if (group != block.Groups[block.Groups.Count - 1]) GUILayout.Space(Px(6));
                }
                Notebook.EndBlock();
                if (Event.current.type == EventType.Repaint)
                { measuredBlock = block; measuredKey = key; measuredHeader = dialogueHeaders[key];
                    measuredBody = ScreenRect(GUILayoutUtility.GetLastRect()); }
            }
        }
        void DrawDialogueGroup(DialogueGroup group, string language, bool portraitColumn)
        {
            if (group.Kind == "summary")
            {
                foreach (var line in group.Lines) GUILayout.Label(line.DisplayText(language), Style.Meta);
                return;
            }
            bool answer = group.Kind == "answer", thought = group.Kind == "thought", player = group.Speaker == "player";
            string speaker = DialogueKnowledge.SpeakerName(group.Speaker, language, NPCName);
            Notebook.BeginBlock(answer ? Style.ChoiceBlock : thought ? Style.ThoughtBlock : player ? Style.KeeperBlock : Style.NpcBlock);
            GUILayout.BeginHorizontal();
            if (portraitColumn)
            {
                float size = Px(28), gap = Px(8);
                var portrait = Presentation.Icons.NpcPortrait(group.Speaker);
                if (portrait != null)
                {
                    var rect = GUILayoutUtility.GetRect(size, size, GUILayout.Width(size), GUILayout.Height(size));
                    DrawSprite(rect, portrait);
                    GUILayout.Space(gap);
                }
                else GUILayout.Space(size + gap);
            }
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(false));
            if (answer)
            {
                foreach (var line in group.Lines)
                    GUILayout.Label(speaker + " · " + line.DisplayText(language), Style.ChoiceText);
            }
            else
            {
                GUILayout.Label(thought ? T("dialogue.thought", speaker) : speaker,
                    thought ? Style.Meta : player ? Style.KeeperRole : Style.NpcRole);
                foreach (var line in group.Lines)
                {
                    GUILayout.Space(Px(5));
                    GUILayout.Label(line.DisplayText(language), thought ? Style.ThoughtText : Style.DialogueBody);
                }
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            Notebook.EndBlock();
        }
        static Rect ScreenRect(Rect rect)
        { return new Rect(GUIUtility.GUIToScreenPoint(rect.position), rect.size); }
        void DeferDialogueToggle(string key, Rect header, float clickedY)
        {
            float oldY = measuredHeader.y, oldHeight = measuredBlock == null ? 0 : measuredBody.height;
            DeferUiChange(() =>
            {
                state.CardScroll.y = reading.Toggle(key, state.CardScroll.y, header.y, clickedY, oldY, oldHeight);
                stickyVisible = stickyPressed = false;
            });
        }
        // Called BEFORE the scroll's controls so the sticky bar never clicks through.
        public void HandleStickyInput()
        {
            if (readingTask != state.ExpandedTask) { stickyVisible = stickyPressed = false; return; }
            var e = Event.current;
            if (e.type == EventType.ScrollWheel && reading.Padding > 0) DeferUiChange(reading.ReleasePadding);
            if (!stickyVisible || !GUI.enabled) return;
            bool inside = stickyScreen.Contains(GUIUtility.GUIToScreenPoint(e.mousePosition));
            if (e.type == EventType.MouseDown && e.button == 0 && inside)
            { stickyPressed = true; e.Use(); }
            else if (e.type == EventType.MouseUp && e.button == 0 && stickyPressed)
            {
                stickyPressed = false;
                if (inside) DeferDialogueToggle(measuredKey, measuredHeader, stickyScreen.y);
                e.Use();
            }
        }
        // Called outside BeginScrollView, in the window's coordinate space.
        public void DrawSticky(Rect viewport)
        {
            if (Event.current.type == EventType.Repaint)
            {
                stickyViewport = viewport;
                Rect screen = ScreenRect(viewport);
                stickyVisible = measuredBlock != null && reading.OpenKey == measuredKey &&
                    DialogueReadingState.StickyVisible(measuredHeader.y, measuredHeader.yMax, measuredBody.yMax, screen.y, screen.yMax);
                stickyScreen = new Rect(measuredHeader.x, Mathf.Min(screen.y, measuredBody.yMax - Px(34)), measuredHeader.width, Px(34));
                // Keep only the space required to prevent Unity clamping the anchor.
                float needed = Mathf.Max(0, screen.yMax - pageBottom + Px(2));
                if (reading.Padding > needed + 1 && DeferredUiChange == null) DeferUiChange(() => TrimReadingPadding(needed));
            }
            viewport = stickyViewport;
            if (!stickyVisible || measuredBlock == null) return;
            var local = new Rect(GUIUtility.ScreenToGUIPoint(stickyScreen.position), stickyScreen.size);
            GUI.BeginGroup(viewport);
            local.position -= viewport.position;
            if (GUI.Button(local, GUIContent.none, Style.StickyHeader)) DeferDialogueToggle(measuredKey, measuredHeader, stickyScreen.y);
            var title = new Rect(local.x + Px(10), local.y + Px(7), local.width - Px(122), Px(22));
            GUI.Label(title, "▾  " + measuredBlock.Title, Style.StickyTitle);
            GUI.Label(new Rect(local.xMax - Px(105), local.y, Px(95), local.height), T("dialogue.collapse"), Style.StickyAction);
            GUI.EndGroup();
        }
        void TrimReadingPadding(float padding) { reading.TrimPadding(padding); }
        void DrawHelpItem(HelpItem item, string task)
        {
            bool stored = item.State == ItemState.Stored && item.Action != null && item.Action.Kind == HelpLinkKind.Storage;
            string detail = item.CompactCount == null ? item.Count ?? item.Detail : item.Detail;
            if (stored && detail == null) detail = T("quests.inStock");
            ItemRow(item.Id, item.CompactCount, task,
                detail,
                item.Page == null ? null : item.Page.Recipe, item.Available, item.Required);
            if (item.CompactCount == null && item.Count != null && item.Detail != null)
                GUILayout.Label(item.Detail, Style.Meta);
            if (stored && detail != T("quests.inStock"))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(Px(64));
                GUILayout.Label(T("quests.inStock"), Style.Meta);
                GUILayout.EndHorizontal();
            }
            if (!stored && item.Action != null && Notebook.Button(item.Action.Label, Style.Link, GUILayout.ExpandWidth(false)))
                OpenLink(task, item.Action);
        }
        void OpenLink(string task, HelpLink link)
        {
            switch (link.Kind)
            {
                case HelpLinkKind.Technology: DeferUiChange(() => openTechnology(link.Target)); break;
                case HelpLinkKind.Storage: DeferUiChange(() => state.OpenStock(link.Target, task)); break;
                default: DeferUiChange(() => state.SelectItem(link.Target, task, link.Recipe)); break;
            }
        }
        void DrawTimeline(IList<HelpRouteStep> steps, bool connectSteps)
        {
            if (steps.Count == 0) return;
            bool repaint = Event.current.type == EventType.Repaint;
            Rect[] markers = repaint ? new Rect[steps.Count] : null;
            for (int i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                var markerStyle = step.Current ? Style.RouteCurrentMark : Style.RouteOtherMark;
                GUILayout.BeginHorizontal(GUILayout.MinHeight(Px(28)));
                GUILayout.Space(Px(18));
                var marker = GUILayoutUtility.GetRect(new GUIContent(step.Mark), markerStyle, GUILayout.Width(Px(20)));
                GUILayout.Label(step.Text, step.Current ? routeCurrent : routeOther, GUILayout.ExpandWidth(true));
                GUILayout.EndHorizontal();
                if (repaint) markers[i] = marker;
                foreach (var detail in step.Details)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Space(Px(38));
                    GUILayout.Label(detail, routeOther, GUILayout.ExpandWidth(true));
                    GUILayout.EndHorizontal();
                }
                if (step.Details.Length > 0) GUILayout.Space(Px(5));
            }
            if (!repaint) return;
            if (connectSteps && markers.Length > 1)
            {
                var first = markers[0].center;
                var last = markers[markers.Length - 1].center;
                GUI.DrawTexture(new Rect(first.x - Px(1) * .5f, first.y, Px(1), last.y - first.y), timelineRule);
            }
            for (int i = 0; i < steps.Count; i++)
                GUI.Label(markers[i], steps[i].Mark, steps[i].Current ? Style.RouteCurrentMark : Style.RouteOtherMark);
        }
        void ItemRow(string item, string count, string task, string detail = null, string recipe = null, long available = 0, long required = 0)
        {
            // Layout first, then one button beneath labels and the real game sprite.
            float height = Px(detail == null ? 44 : 58);
            GUILayout.BeginHorizontal(GUILayout.MinHeight(height));
            var columns = Style.PreparationRow;
            GUILayout.Space(Px(10));
            Rect icon = GUILayoutUtility.GetRect(Px(44), height, GUILayout.Width(Px(44)));
            GUILayout.Space(Px(10));
            var title = new GUIContent(KeeperRecipes.Title(Name(item)));
            Rect label = GUILayoutUtility.GetRect(title, rowText, GUILayout.ExpandWidth(true), GUILayout.MinHeight(height));
            GUILayout.Space(Px(8));
            Rect amount = GUILayoutUtility.GetRect(new GUIContent(count ?? ""), countText,
                GUILayout.Width(Px(columns.CountWidth)), GUILayout.MinHeight(height));
            GUILayout.Space(Px(columns.CountGap));
            bool hasRecipe = recipe != null || (recipeIndex != null && recipeIndex.Options(item).Count > 0);
            string actionLabel = hasRecipe ? T("ui.recipe") : "›";
            float actionWidth = Mathf.Max(Px(columns.IndicatorWidth), rowText.CalcSize(new GUIContent(actionLabel)).x);
            Rect arrow = GUILayoutUtility.GetRect(actionWidth, height, GUILayout.Width(actionWidth));
            GUILayout.Space(Px(columns.TrailingInset));
            GUILayout.EndHorizontal();
            Rect whole = GUILayoutUtility.GetLastRect();
            if (Notebook.Focus(whole, GUI.Button(whole, GUIContent.none, row))) DeferUiChange(() => state.SelectItem(item, task, recipe));
            if (detail == null) GUI.Label(label, title, rowText);
            else
            {
                GUI.Label(new Rect(label.x, label.y + Px(7), label.width, Px(24)), title, rowText);
                GUI.Label(new Rect(label.x, label.y + Px(32),
                    Mathf.Min(Px(320), whole.xMax - label.x - Px(8)), Px(18)), detail, rowDetail);
            }
            GUI.Label(detail == null ? amount : new Rect(amount.x, amount.y + Px(7), amount.width, Px(24)), count ?? "", Presentation.Theme.Notebook.ProgressCount(available, required));
            GUI.Label(detail == null ? arrow : new Rect(arrow.x, arrow.y + Px(7), arrow.width, Px(24)), actionLabel, rowText);
            var slot = new Rect(icon.x, whole.center.y - Px(22), Px(44), Px(44));
            Notebook.DrawItemSlot(slot, Presentation.Theme.Items, DrawIcon, DrawQualityIcon, item,
                ItemQualities.ForItem(item), whole.Contains(Event.current.mousePosition));
            if (Event.current.type == EventType.Repaint && whole.Contains(Event.current.mousePosition))
                HoverHint = T("quests.openItemHint");
            GUILayout.Space(Px(4));
        }
    }
}
