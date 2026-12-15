"""Check the proof rules independently of the installed game fixture."""
from pathlib import Path
import hashlib
import tempfile
import runpy
import unittest
from unittest.mock import patch


API = runpy.run_path(str(Path(__file__).with_name("build-quest-dialogue.py")))
Graph = API["Graph"]
LOCALES = {name: {key: key.strip("@") + " translation" for key in (
    "npc_demo", "@accept", "first_line", "last_line", "future_line", "task_demo"
)} for name in ("lng_en", "lng_ru")}


def node(key, kind, ports=None, **fields):
    return {"$id": key, "$type": "FlowCanvas.Nodes." + kind,
            "_inputPortValues": {name: {"$content": value} for name, value in (ports or {}).items()}, **fields}


def edge(start, end, output="Out", value=None):
    return {"$type": "FlowCanvas.BinderConnection" if value is None else "FlowCanvas.BinderConnection`1",
            "_sourceNode": {"$ref": start}, "_targetNode": {"$ref": end},
            "_sourcePortName": output, "_targetPortName": value}


def speech(key, text, player=False):
    return node(key, "Flow_Talk", {"Player talk": player, "Type": "Talk", "Text": text})


def state(key, state_name, owner=None):
    return node(key, "Flow_SetTaskState", {"NPC id": owner, "Task": "demo", "State": state_name})


def analyze(nodes, connections, legacy=(), bindings=None):
    graphs = [Graph("npc_demo", 1, dict(nodes=nodes, connections=connections))]
    strict, original, prices = API["analyze"](graphs, LOCALES)
    profiles, prices = API["expand_catalog"](graphs, LOCALES, strict, original, prices, legacy)
    if bindings is not None:
        added, prices = API["expand_catalog"](graphs, LOCALES, strict, original, prices, legacy, bindings)
        profiles.extend(added)
    return profiles, original["demo"], prices


class QuestDialogueProofTests(unittest.TestCase):
    def test_completed_choice_and_finished_speech_survive_an_immediate_talk_exit(self):
        menu = node("menu", "Flow_MultiAnswer", answers=["@accept"])
        issue = state("issue", "Visible", "npc_alias")
        unlock = node("unlock", "Flow_UnlockPhrase", {"Phrase": "@accept"})
        nodes = [menu, issue, unlock, speech("said", "first_line"), speech("still_speaking", "last_line"),
                 state("done", "Complete"), speech("future", "future_line")]
        edges = [edge("issue", "unlock", "On Finished"), edge("menu", "said", "out_0"),
                 edge("said", "still_speaking", "On Finished"), edge("still_speaking", "done"),
                 edge("done", "future", "On Finished")]
        bindings = {"npc_demo": {"owner": "npc_alias", "offset": 1}}
        profiles, audit, _ = analyze(nodes, edges, bindings=bindings)
        owner, _, groups, topic = profiles[0]
        self.assertEqual((owner, topic), ("npc_alias", "@accept"))
        self.assertEqual(groups["Complete"]["past"], [("menu", "@accept", "player", "answer"),
                                                       ("said", "first_line", "npc_alias", "speech")])
        self.assertEqual(audit["scenarios"][0]["topicUnlocks"], [{"asset": 1, "writer": "issue", "nodes": ["unlock"]}])
        other_input = node("other", "StartEvent")
        profiles, _, _ = analyze(nodes + [other_input], edges + [edge("other", "unlock")], bindings=bindings)
        self.assertIsNone(profiles[0][3])
        profiles, _, _ = analyze(nodes, [edge for edge in edges if edge["_targetNode"]["$ref"] not in (
            "said", "still_speaking", "done")] + [edge("menu", "done", "out_0")], bindings=bindings)
        self.assertEqual(profiles[0][2]["Complete"]["past"], [("menu", "@accept", "player", "selection")])

    def test_objective_review_partitions_the_previous_cohort(self):
        audit = {
            "already_known": {"scenarios": [{"Complete": True}]},
            "two_items": {"objectiveOnlyBefore": True, "scenarios": [], "multipartDelivery": [{"item": "wood"}, {"item": "ink"}]},
            "choice": {"objectiveOnlyBefore": True, "scenarios": [{"topic": "@accept"}]},
            "single_item": {"objectiveOnlyBefore": True, "scenarios": [{"topic": "@accept"}]},
            "unknown": {"objectiveOnlyBefore": True, "scenarios": [], "limits": [], "transitions": []},
        }
        groups = API["objective_review"](audit, [{"task": "single_item"}])
        self.assertEqual(groups, {"separate_item_hand_ins": ["two_items"], "unlocked_menu_choice": ["choice"],
                                  "item_hand_in": ["single_item"], "unresolved_script_path": ["unknown"]})

    def test_generation_only_writes_a_report_on_request_and_check_detects_drift(self):
        save = API["save_outputs"]
        report = '{"name":"тест"}\n'
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "scenarios.cs"
            save(path, "example", report, check=False)
            self.assertEqual(list(path.parent.iterdir()), [path])
            with patch.dict(save.__globals__, REPORT_SHA256=hashlib.sha256(report.encode()).hexdigest()):
                save(path, "example", report, check=True)
                self.assertEqual(list(path.parent.iterdir()), [path])
                with self.assertRaisesRegex(ValueError, "audit changed"):
                    save(path, "example", "{}", check=True)
                with self.assertRaisesRegex(ValueError, "differ from C#"):
                    save(path, "changed", report, check=True)
                with self.assertRaisesRegex(ValueError, "separate file"):
                    save(path, "example", report, check=True, report_path=path)
                target = path.parent / "review" / "audit.json"
                save(path, "example", report, check=True, report_path=target)
                self.assertEqual(target.read_bytes(), report.encode())
                self.assertEqual(path.read_text(), "example")

    def test_cross_owner_history_excludes_after_writer_and_talk_out(self):
        nodes = [speech("1", "first_line"), speech("2", "last_line", player=True),
                 state("3", "Visible", "player"), speech("4", "future_line")]
        edges = [edge("1", "2", "Out"), edge("2", "3", "On Finished"), edge("3", "4", "On Finished")]
        profiles, _, _ = analyze(nodes, edges)
        owner, _, groups, topic = profiles[0]
        self.assertEqual(owner, "player")
        self.assertEqual(groups["Visible"]["past"], [("2", "last_line", "player", "speech")])
        self.assertIsNone(topic)

    def test_merge_preserves_only_the_proven_tail(self):
        nodes = [speech("1", "first_line"), node("2", "StartEvent"), speech("3", "last_line"), state("4", "Complete")]
        edges = [edge("1", "3", "On Finished"), edge("2", "3", "Once"), edge("3", "4", "On Finished")]
        profiles, record, _ = analyze(nodes, edges)
        self.assertEqual(profiles[0][2]["Complete"]["past"], [("3", "last_line", "npc_demo", "speech")])
        self.assertEqual(record["transitions"][0]["boundary"], "multiple_control_inputs")

    def test_menu_requires_stage_unlock_and_exact_literal_item_price(self):
        menu = node("menu", "Flow_MultiAnswer", answers=["@accept"])
        unlock = node("unlock", "Flow_UnlockPhrase", {"Phrase": "@accept"})
        answer = node("answer", "Flow_Answer")
        price = node("price", "Flow_SmartRes", {"id": "demo_item", "v": 2, "res_type": "Item"})
        nodes = [menu, unlock, answer, price, state("issue", "Visible"), state("done", "Complete")]
        edges = [edge("menu", "done", "out_0"), edge("answer", "menu", value="<color=#A08030>#0</color>"),
                 edge("price", "answer", value="price"), edge("unlock", "issue")]
        profiles, _, prices = analyze(nodes, edges)
        self.assertEqual(profiles[0][3], "@accept")
        self.assertEqual((prices[0]["item"], prices[0]["count"]), ("demo_item", 2))
        self.assertEqual(analyze(nodes, edges[:-1])[0], [])
        for dynamic in (edge("price", "answer", value="lock"), edge("menu", "price", value="v")):
            with self.subTest(dynamic=dynamic):
                profiles, _, prices = analyze(nodes, edges + [dynamic])
                self.assertEqual(profiles, [])
                self.assertEqual(prices, [])

    def test_alternative_writer_and_native_fix_do_not_prove_story(self):
        nodes = [speech("1", "first_line"), state("2", "Visible")]
        edges = [edge("1", "2", "On Finished")]
        self.assertEqual(len(analyze(nodes, edges)[0]), 1)
        profiles, record, _ = analyze(nodes + [state("3", "Visible")], edges)
        self.assertEqual(profiles, [])
        self.assertIn("alternative_state_writers", record["limits"])
        profiles, record, _ = analyze(nodes, edges, [dict(task="demo", owner="npc_demo", state="Visible", offset="IL_0123")])
        self.assertEqual(profiles, [])
        self.assertIn("native_legacy_writer", record["limits"])


if __name__ == "__main__":
    unittest.main()
