using System.Reflection;

namespace KeeperAssistantMod.Game
{
    internal static class NativeQuestHud
    {
        static readonly FieldInfo CurrentAnswers = typeof(MultiAnswerGUI).GetField("_current", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo RelatedNpc = typeof(RelationGUI).GetField("_npc", BindingFlags.Instance | BindingFlags.NonPublic);

        public static bool HasActiveInteraction()
        {
            // The public multi_answer field is the prefab. The game creates
            // and clears _current around the actual choice window.
            var answers = CurrentAnswers == null ? null : CurrentAnswers.GetValue(null) as MultiAnswerGUI;
            if (answers != null && answers.isActiveAndEnabled) return true;
            var gui = GUIElements.me;
            return gui != null && (ShowsNpc(gui.relation) || ShowsNpc(gui.relation_additional));
        }

        static bool ShowsNpc(RelationGUI panel)
        {
            // The portrait and quest rows remain active after dialogue closes.
            return panel != null && panel.isActiveAndEnabled && RelatedNpc != null &&
                (RelatedNpc.GetValue(panel) as WorldGameObject) != null;
        }
    }
}
