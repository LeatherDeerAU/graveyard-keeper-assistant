"""Audit KnownNPC and QuestSystem objectives in the installed game resources."""
import argparse
from collections import defaultdict
import hashlib
import json
from pathlib import Path
import re
import runpy
import struct


HERE = Path(__file__).resolve().parent
OUTPUT = HERE.parents[1] / "src/Features/Quests/QuestScenarioData.cs"
# Pin the UTF-8 output of render_report without distributing the extracted catalog.
REPORT_SHA256 = "cd42f76dc75046e4ae54069ef819d8ceeab4866d30076626a553f7ca8cde7d84"
ROSE = runpy.run_path(str(HERE / "build-rose.py"))
VAMPIRE = runpy.run_path(str(HERE / "build-vampire.py"))
require, read_string, read_locale, port = (
    ROSE[name] for name in ("require", "read_string", "read_locale", "port")
)
kind = VAMPIRE["kind"]
MANUAL_TASKS = {profile[2] for profile in VAMPIRE["PROFILES"]} | {
    "dlc_souls_s1", "dlc_souls_s2", ROSE["TASK"],
}


class Graph:
    def __init__(self, name, asset, data):
        self.name, self.asset = name, asset
        self.nodes = {n["$id"]: n for n in data["nodes"] if "$id" in n}
        self.writers = [n for n in data["nodes"] if kind(n) == "Flow_SetTaskState"]
        self.incoming, self.outgoing, self.values = defaultdict(list), defaultdict(list), defaultdict(dict)
        for i, c in enumerate(data["connections"]):
            src, dst = c["_sourceNode"], c["_targetNode"]
            a = src.get("$ref", src.get("$id", f"unknown-src-{i}"))
            b = dst.get("$ref", dst.get("$id", f"unknown-dst-{i}"))
            if c["$type"].split(",")[0] == "FlowCanvas.BinderConnection":
                output = c["_sourcePortName"]
                self.incoming[b].append((a, output))
                self.outgoing[a, output].append(b)
            else:
                target = self.values[b].setdefault(c["_targetPortName"], [])
                target.append(a)

    def speech(self, node_id):
        n = self.nodes.get(node_id)
        if n is None or kind(n) != "Flow_Talk" or self.values.get(node_id):
            return None
        player, speech_type, key = port(n, "Player talk"), port(n, "Type"), port(n, "Text")
        if port(n, "WGO") is not None or not isinstance(player, bool) or speech_type not in ("Talk", "Think"):
            return None
        return node_id, key, "player" if player else self.name, "thought" if speech_type == "Think" else "speech"

    def menu_answer(self, node_id):
        n = self.nodes.get(node_id)
        if n is None or kind(n) != "CustomFunctionEvent" or self.incoming.get(node_id):
            return None
        identifier = n.get("identifier")
        if not identifier or not identifier.startswith("@"):
            return None
        callers = [i for i, node in self.nodes.items() if node.get("_sourceOutputUID") == n.get("_UID")]
        if len(callers) != 1 or len(self.incoming[callers[0]]) != 1:
            return None
        menu, output = self.incoming[callers[0]][0]
        selection = self.menu_output(menu, output)
        return selection if selection and selection[2] == identifier else None

    def menu_output(self, menu, output):
        node = self.nodes.get(menu)
        suffix = output.removeprefix("out_")
        if node is None or kind(node) != "Flow_MultiAnswer" or not output.startswith("out_") or not suffix.isdecimal():
            return None
        index, answers = int(suffix), node.get("answers", [])
        return (menu, index, answers[index]) if 0 <= index < len(answers) and answers[index] else None

    def topic(self, node_id):
        answer = self.menu_answer(node_id)
        return (node_id, answer[2], "player", "answer") if answer else None

    def item_price(self, node_id):
        return self.choice_price(self.menu_answer(node_id))

    def answer_data(self, menu, index):
        return self.values[menu].get(f"<color=#A08030>#{index}</color>", [])

    def choice_price(self, selection, coalesce=False):
        if selection is None:
            return None
        menu, index, topic = selection
        answers = self.answer_data(menu, index)
        if len(answers) != 1 or answers[0] not in self.nodes or kind(self.nodes[answers[0]]) != "Flow_Answer":
            return None
        prices = self.values[answers[0]].get("price", [])
        if coalesce:
            prices = list(dict.fromkeys(prices))
        if len(prices) != 1 or prices[0] not in self.nodes or self.values.get(prices[0]):
            return None
        price = self.nodes[prices[0]]
        if kind(price) != "Flow_SmartRes" or port(price, "res_type") != "Item":
            return None
        item, count = port(price, "id"), port(price, "v")
        if not isinstance(item, str) or not item or type(count) not in (int, float) or int(count) != count or count <= 0:
            return None
        return dict(choice=topic, asset=self.asset, menu=menu, price_node=prices[0], item=item, count=int(count))

    def previous(self, current):
        """Unique required prefix in reverse. Stop at joins, opaque calls or choice branches."""
        lines, seen, blacklist = [], set(), None
        while current not in seen and len(self.incoming[current]) == 1:
            seen.add(current)
            previous, output = self.incoming[current][0]
            node = self.nodes.get(previous)
            if node is None:
                break
            speech = self.speech(previous)
            if speech is not None and output == "On Finished":
                lines.append(speech)
            elif kind(node) == "Flow_AddPhraseToBlacklist" and output == "Out" and not self.values.get(previous):
                if blacklist is not None or port(node, "remove") is not False:
                    break
                blacklist = port(node, "Phrase ID")
            else:
                answer = self.topic(previous) if output == " " else None
                if answer is not None and (blacklist is None or blacklist == answer[1]):
                    lines.append(answer)
                break
            current = previous
        return list(reversed(lines))

    def following(self, setter, topic):
        """Deterministic speech after selection, terminating before any other behavior."""
        current, output = setter, "On Finished"
        lines, seen = [], {setter}
        while len(self.outgoing[current, output]) == 1:
            previous, previous_output = current, output
            current = self.outgoing[current, output][0]
            if current in seen or self.incoming[current] != [(previous, previous_output)]:
                break
            seen.add(current)
            speech = self.speech(current)
            if speech is not None:
                lines.append(speech)
                output = "On Finished"
            elif not lines and current in self.nodes and kind(self.nodes[current]) == "Flow_AddPhraseToBlacklist" and (
                not self.values.get(current) and port(self.nodes[current], "Phrase ID") == topic
                    and port(self.nodes[current], "remove") is False
            ):
                output = "Out"
            else:
                break
        return lines

    def writer_prefix(self, writer):
        """Read serial BinderConnection edges only. A merge does not identify its incoming branch."""
        current = writer.get("$id")
        if current is None:
            return [], "no_connected_writer"
        chain, seen = [], {current}
        while self.incoming[current]:
            parents = list(dict.fromkeys(self.incoming[current]))
            if len(parents) != 1:
                return chain, "multiple_control_inputs"
            source, output = parents[0]
            if source not in self.nodes:
                return chain, "unbound_control_input"
            if source in seen:
                return [], "cycle"
            seen.add(source)
            chain.append((source, output))
            current = source
        return chain, None

    def catalog_speech(self, node_id, actor):
        node = self.nodes[node_id]
        dynamic = self.values.get(node_id, {})
        if dynamic.keys() & {"WGO", "Player talk", "Type", "Text"} or port(node, "WGO") is not None:
            return None
        player, mode = port(node, "Player talk"), port(node, "Type")
        if type(player) is not bool or mode not in ("Talk", "Think") or not (player or actor):
            return None
        return node_id, port(node, "Text"), "player" if player else actor, "thought" if mode == "Think" else "speech"


def inventory(source, system_object=None):
    import UnityPy

    graphs, locales = [], {}
    system_data = None
    for obj in UnityPy.load(str(source)).objects:
        asset = obj.type.name
        if asset not in ("MonoBehaviour", "TextAsset"):
            continue
        raw = obj.get_raw_data()
        if obj.path_id == system_object:
            require(asset == "MonoBehaviour" and system_data is None, "Invalid QuestSystem balance object")
            system_data = raw
        locale = next((name for name in ("lng_ru", "lng_en")
                       if raw[28:38] == b"\x06\x00\x00\x00" + name.encode()), None)
        if locale:
            require(locale not in locales, f"Duplicate locale {locale}")
            locales[locale] = read_locale(raw, 40, locale)
        if b"Flow_SetTaskState" not in raw:
            continue
        name, offset = read_string(raw, 28 if asset == "MonoBehaviour" else 0)
        if name.startswith("lng_"):
            continue
        content, _ = read_string(raw, offset)
        graph = json.loads(content, strict=False)
        require("nodes" in graph, f"Unexpected task-writer asset: {name}")
        graphs.append(Graph(name, obj.path_id, graph))
    require(set(locales) == {"lng_en", "lng_ru"}, "Missing original locale data")
    return graphs, locales, system_data


def analyze(graphs, locales):
    by_task = defaultdict(list)
    for graph in graphs:
        for node in graph.writers:
            task = port(node, "Task")
            require(isinstance(task, str) and task and not any(
                value == "Task" for value in graph.values.get(node.get("$id"), [])),
                f"Dynamic task writer in {graph.name}")
            by_task[task].append((graph, node))
    audit, profiles, materials = {}, [], []
    known_npcs = set(locales["lng_en"]) & set(locales["lng_ru"])
    verified_graphs = {g.name for g in graphs if g.name.startswith("npc_") and g.name in known_npcs}
    for task, records in sorted(by_task.items()):
        audit[task] = {"writers": [
            dict(graph=g.name, asset=g.asset, node=n.get("$id"), owner=port(n, "NPC id"),
                 state=port(n, "State")) for g, n in records], "scenarios": []}
        if task in MANUAL_TASKS:
            audit[task]["specialized"] = True
            continue
        owners = {port(n, "NPC id") or g.name for g, n in records} & verified_graphs
        for owner in sorted(owners):
            groups = {}
            same_owner_issue = False
            for state in ("Visible", "Complete"):
                candidates = [(g, n) for g, n in records if (port(n, "NPC id") or g.name) == owner
                              and port(n, "State") == state]
                if len(candidates) != 1:
                    continue
                graph, writer = candidates[0]
                node_id = writer.get("$id")
                # A graph from another character may create the right journal task,
                # but a different speaker or bound object would need its own proof.
                if graph.name != owner or node_id is None or graph.values.get(node_id):
                    continue
                # Any null-owner writer in a non-NPC graph might run with a different
                # WGO context. It blocks our proof even if the known writer is unique.
                if any(port(n, "State") == state and port(n, "NPC id") is None and
                       g.name not in verified_graphs for g, n in records):
                    continue
                if state == "Visible":
                    same_owner_issue = True
                previous = graph.previous(node_id)
                topic = next((key for _, key, _, role in previous if role == "answer"), None)
                following = graph.following(node_id, topic) if state == "Complete" and topic else []
                all_lines = previous + following
                if not all_lines or not any(row[3] != "answer" for row in all_lines):
                    continue
                if any(not key or any(not locale.get(key) for locale in locales.values()) for _, key, _, _ in all_lines):
                    continue
                groups[state] = dict(graph=graph, marker=node_id, past=previous, script=following)
            if not groups:
                continue
            # A price prepares the current objective only when the same NPC
            # issues it and that exact menu selection is required to complete it.
            if same_owner_issue and "Complete" in groups:
                proof = groups["Complete"]
                selected = next((node for node, _, _, role in proof["past"] if role == "answer"), None)
                price = proof["graph"].item_price(selected) if selected else None
                if price:
                    materials.append(dict(owner=owner, task=task, **price))
            profiles.append((owner, task, groups))
            audit[task]["scenarios"].append(dict(owner=owner, **{
                state: dict(asset=proof["graph"].asset, writer=proof["marker"],
                            past=[entry[:2] for entry in proof["past"]], script=[entry[:2] for entry in proof["script"]])
                for state, proof in groups.items()
            }))
    return profiles, audit, materials


def literal_writer_owner(graph, writer, actors):
    values = graph.values.get(writer.get("$id"), {})
    if "NPC id" in values:
        return None
    return port(writer, "NPC id") or actors.get(graph.name)


def locale_keys(locales, key):
    return [language.removeprefix("lng_") for language in sorted(locales)
            if key and isinstance(locales[language].get(key), str) and locales[language][key].strip()]


def location_reference(graph, node_id, output):
    node = graph.nodes[node_id]
    values = graph.values.get(node_id, {})
    if kind(node) == "Flow_TeleportWGOToGDPoint" and not values and port(node, "GD Point Tag"):
        return dict(node=node_id, edge=output, targetTag=port(node, "GD Point Tag"))
    if kind(node) != "Flow_GoTo" or output != "Came to dest":
        return None
    targets = list(dict.fromkeys(values.get("target", [])))
    if len(targets) != 1 or targets[0] not in graph.nodes or graph.values.get(targets[0]):
        return None
    target = graph.nodes[targets[0]]
    if kind(target) == "Flow_FindGDPoint" and port(target, "GD tag"):
        return dict(node=node_id, edge=output, targetNode=targets[0], targetTag=port(target, "GD tag"))
    return None


def merchant_curse_conversation(graph, tail, locales):
    """Both answers about knowing a witch lead to the same request about Clotho."""
    require(tail and tail[0][0] == "386", "Unexpected merchant request")
    require(set(graph.incoming["386"]) == {("384", "On Finished"), ("407", "On Finished")} and
            graph.incoming["405"] == [("402", "out_0")] and graph.incoming["407"] == [("405", "On Finished")] and
            set(graph.incoming["378"]) == {("376", "== 0"), ("402", "out_1")} and
            graph.incoming["402"] == [("376", ">= 1")], "Unexpected witch conversation branches")
    for previous, current in (("378", "380"), ("380", "382"), ("382", "384")):
        require(graph.incoming[current] == [(previous, "On Finished")], "Unexpected witch conversation path")
    chain, _ = graph.writer_prefix(graph.nodes["376"])
    prefix = []
    for node, output in chain:
        selection = graph.menu_output(node, output)
        if selection:
            require(selection[2] == "@merchant_favore_done", "Unexpected herb hand-in topic")
            prefix.append((node, selection[2], "player", "selection"))
            break
        line = graph.speech(node)
        if line and output == "On Finished":
            prefix.append(line)
    require(len(prefix) == 12 and prefix[-1][3] == "selection" and
            all(len(locale_keys(locales, row[1])) == 2 for row in prefix), "Missing merchant introduction")
    # The save cannot identify the player's answer. Summarize only the shared subject.
    return list(reversed(prefix)) + [(None, "dialogue.merchantClotho", None, "summary")] + tail


def writer_evidence(graph, writer, actors, locales, extended=False):
    chain, reason = graph.writer_prefix(writer)
    topic, speech, requirements, unlocks = None, [], [], []
    places, crafts = [], []
    collecting_speech = True
    for node_id, output in chain:
        node = graph.nodes[node_id]
        node_kind = kind(node)
        if node_kind == "Flow_Talk":
            line = graph.catalog_speech(node_id, actors.get(graph.name))
            if output != "On Finished" or not line or len(locale_keys(locales, line[1])) != 2:
                if not extended:
                    collecting_speech = False
            elif collecting_speech:
                speech.append(line)
        if topic is None:
            topic = graph.menu_output(node_id, output) or (graph.menu_answer(node_id) if output == " " else None)
            if topic:
                topic_node = node_id
        if node_kind == "Flow_UnlockPhrase" and not graph.values.get(node_id) and output == "Out":
            key = port(node, "Phrase")
            if key:
                unlocks.append((node_id, key))
        if extended and node_kind == "Flow_UnlockCraft" and not graph.values.get(node_id) and output == "Out":
            craft = port(node, "Craft id")
            if craft:
                crafts.append((node_id, craft))
        if node_kind in ("Flow_ParamFlag", "Flow_PlayerFlag", "Flow_HasItemInInventory", "Flow_CheckKeyQuest"):
            fields = {key: port(node, key) for key in ("param", "Item ID", "Quest Key") if port(node, key)}
            requirements.append(dict(node=node_id, type=node_kind, edge=output, literal=fields,
                                     bound=sorted(graph.values.get(node_id, {}))))
        place = location_reference(graph, node_id, output)
        if place:
            places.append(place)
    if topic and collecting_speech and len(locale_keys(locales, topic[2])) == 2:
        if speech:
            speech.append((topic_node, topic[2], "player", "answer"))
        elif extended:
            speech.append((topic_node, topic[2], "player", "selection"))
    speech.reverse()
    if graph.name == "npc_merchant" and writer.get("$id") == "394" and port(writer, "Task") == "merchant_curse":
        speech = merchant_curse_conversation(graph, speech, locales)
    last = graph.nodes[chain[-1][0]] if chain else None
    if topic:
        action = "item_menu" if graph.choice_price(topic) else "menu_selection"
    elif last is not None and kind(last) in ("StartEvent", "CustomEvent", "CustomFunctionEvent", "MacroInputNode"):
        action = {"StartEvent": "script_start", "CustomEvent": "event", "CustomFunctionEvent": "function",
                  "MacroInputNode": "macro"}[kind(last)]
    else:
        action = "unresolved"
    return dict(graph=graph, node=writer.get("$id"), state=port(writer, "State"),
                owner=literal_writer_owner(graph, writer, actors), reason=reason, action=action,
                topic=topic, speech=speech, requirements=requirements, unlocks=unlocks,
                places=places, crafts=crafts, entry=chain[-1][0] if chain else None, direct=chain[0] if chain else None,
                event=last.get("eventName", {}).get("_value") if last and kind(last) == "CustomEvent" else None)


def all_writers_agree(records, value):
    if not records:
        return None
    first = value(records[0])
    return first if all(value(record) == first for record in records[1:]) else None


def immediate_unlock(row, key):
    """Follow a single unbranched serial writer output to the matching unlock."""
    graph, writer = row["graph"], row["node"]
    outputs = [(output, target) for (node, output), targets in graph.outgoing.items()
               if node == writer for target in targets]
    if len(outputs) != 1:
        return None
    output, target = outputs[0]
    node = graph.nodes.get(target)
    if (output in ("Out", "On Finished") and graph.incoming[target] == [(writer, output)] and
            node is not None and kind(node) == "Flow_UnlockPhrase" and not graph.values.get(target) and
            port(node, "Phrase") == key):
        return target
    return None


def serial_unlocks(row):
    graph, writer = row["graph"], row["node"]
    unlocks, seen = {}, {writer}
    for output in ("Out", "On Finished"):
        previous = writer
        while len(graph.outgoing[previous, output]) == 1:
            target = graph.outgoing[previous, output][0]
            node = graph.nodes.get(target)
            if target in seen or graph.incoming[target] != [(previous, output)] or (
                    node is None or kind(node) != "Flow_UnlockPhrase" or graph.values.get(target)):
                break
            seen.add(target)
            unlocks[port(node, "Phrase")] = target
            previous, output = target, "Out"
    return unlocks


def multipart_delivery(visible, completed, owner, actors, locales):
    """Two priced choices write complementary flags and check the other before completion."""
    if len(visible) != 1 or len(completed) != 1 or visible[0]["graph"] is not completed[0]["graph"]:
        return []
    done = completed[0]
    graph, writer = done["graph"], done["node"]
    if not writer or actors.get(graph.name) != owner or len(graph.incoming[writer]) != 2:
        return []
    unlocks = serial_unlocks(visible[0])
    branches = []
    for check, output in graph.incoming[writer]:
        condition = graph.nodes.get(check)
        if condition is None or kind(condition) != "Flow_ParamFlag" or output != ">= 1" or (
                port(condition, "WGO") is not None or graph.values.get(check)):
            return []
        chain, boundary = graph.writer_prefix(condition)
        entry = chain[-1][0] if chain else None
        selection = graph.menu_answer(entry)
        if boundary or not selection:
            return []
        menu, index, topic = selection
        if not unlocks.get(topic) or len(locale_keys(locales, topic)) != 2:
            return []
        if "Talker" in graph.values.get(menu, {}) or port(graph.nodes[menu], "Talker") is not None:
            return []
        answers = graph.answer_data(menu, index)
        price = graph.choice_price(selection, coalesce=True)
        if price is None or "lock" in graph.values.get(answers[0], {}):
            return []
        lock = graph.nodes[answers[0]].get("_inputPortValues", {}).get("lock") or {}
        if lock not in ({}, {"$type": "SmartRes"}, {
                "$type": "SmartRes", "item": {"min_value": {}, "max_value": {}, "self_chance": {},
                "common_chance": {}, "multiquality_items": [],
                "_params": {"_res_type": [], "_res_v": [], "_durability": 1.0}}}):
            return []
        flags = [node for node, edge in chain if kind(graph.nodes[node]) == "Flow_SetWGOParam" and edge == "Out"]
        blacklists = [node for node, edge in chain if kind(graph.nodes[node]) == "Flow_AddPhraseToBlacklist" and edge == "Out"]
        if len(flags) != 1 or len(blacklists) != 1:
            return []
        setter, blacklist = flags[0], blacklists[0]
        flag_node, blacklist_node = graph.nodes[setter], graph.nodes[blacklist]
        flag, required = port(flag_node, "Param name"), port(condition, "param")
        if (not flag or not required or flag == required or graph.values.get(setter) or graph.values.get(blacklist) or
                port(flag_node, "WGO") is not None or port(flag_node, "Value") != 1 or
                port(blacklist_node, "Phrase ID") != topic or port(blacklist_node, "remove") is not False):
            return []
        branches.append((flag, required, dict(owner=owner, **price, gated=True, writer=writer,
                                             unlock=unlocks[topic], flagWriter=setter, otherFlagCheck=check,
                                             blacklist=blacklist)))
    first, second = branches
    if first[:2] != second[:2][::-1] or first[2]["choice"] == second[2]["choice"] or (
            first[2]["item"] == second[2]["item"]):
        return []
    return [first[2], second[2]]


def proven_offer(visible, completed, owner, locales, actors, extended=False):
    """Require the stage's own issue path to unlock the same literal completion choice."""
    selected = all_writers_agree(completed, lambda row: (row["graph"], row["topic"]))
    if not visible or not selected or not selected[1] or (not extended and any(row["reason"] for row in completed)):
        return None
    graph, selection = selected
    menu, index, key = selection
    if actors.get(graph.name) != owner or not key.startswith("@") or len(locale_keys(locales, key)) != 2:
        return None
    menu_ports = graph.values.get(menu, {})
    if "Talker" in menu_ports or port(graph.nodes[menu], "Talker") is not None:
        return None
    answers = graph.answer_data(menu, index)
    if answers:
        if len(answers) != 1 or answers[0] not in graph.nodes or kind(graph.nodes[answers[0]]) != "Flow_Answer":
            return None
        answer = graph.nodes[answers[0]]
        inputs = graph.values.get(answers[0], {})
        if "lock" in inputs or ("price" in inputs and graph.choice_price(selection) is None) or any(
            port(answer, field) not in (None, {"$type": "SmartRes"}) for field in ("lock", "price")
        ):
            return None
    if any(not (any(unlock == key for _, unlock in row["unlocks"]) or
                (extended and immediate_unlock(row, key))) for row in visible):
        return None
    return graph, selection


def expand_catalog(graphs, locales, strict_profiles, audit, prices, legacy_writers, bindings=None):
    extended = bindings is not None
    targets = {task for task, row in audit.items() if row.get("after") == "objective"} if extended else set(audit)
    actors = {graph.name for graph in graphs if graph.name.startswith("npc_") and len(locale_keys(locales, graph.name)) == 2}
    # These WGO IDs also occur as explicit NPC ids in this resource. This keeps
    # a blank NPC id in a scene/script from becoming an invented journal owner.
    explicit = {port(writer, "NPC id") for graph in graphs for writer in graph.writers}
    actors.update(graph.name for graph in graphs if graph.name != "player" and graph.name in explicit and
                  len(locale_keys(locales, graph.name)) == 2)
    actors = {actor: actor for actor in actors}
    if extended:
        actors = {graph: row["owner"] for graph, row in bindings.items()}
    records = defaultdict(list)
    for graph in graphs:
        for writer in graph.writers:
            require(not {"Task", "State"} & graph.values.get(writer.get("$id"), {}).keys(),
                    f"Dynamic task id/state in {graph.name}/{writer.get('$id')}")
            task = port(writer, "Task")
            if task in targets:
                records[task].append(writer_evidence(graph, writer, actors, locales, extended))
    existing = {(owner, task): groups for owner, task, groups in strict_profiles}
    material_by_pair = {(row["owner"], row["task"]): row for row in prices}
    legacy = {(row["owner"], row["task"], row["state"]) for row in legacy_writers}
    profiles, multipart_materials = [], []
    for task, rows in sorted(records.items()):
        entry = audit[task]
        if not extended:
            entry["before"] = "specialized" if entry.get("specialized") else "history" if entry["scenarios"] else "objective"
        else:
            entry.pop("limits", None)
            entry["objectiveOnlyBefore"] = True
            entry["actorBindings"] = {name: bindings[name] for name in sorted({row["graph"].name for row in rows})
                                      if name in bindings}
        entry["objectives"] = locale_keys(locales, "task_" + task)
        saved_writers = [dict(method="GameSave.LateSaveFixer", **row) for row in legacy_writers if row["task"] == task]
        if saved_writers:
            entry["nativeWriters"] = saved_writers
        entry["transitions"] = [{key: value for key, value in dict(
            graph=row["graph"].name, asset=row["graph"].asset, writer=row["node"], owner=row["owner"],
            state=row["state"], action=row["action"], entry=row["entry"], direct=row["direct"], event=row["event"],
            selection=row["topic"], issueUnlocks=row["unlocks"], conditions=row["requirements"],
            pointReferences=row["places"], craftUnlocks=row["crafts"],
            boundary=row["reason"]).items() if value is not None and value != []}
            for row in rows]
        entry["scenarios"] = []
        owners = sorted({row["owner"] for row in rows if row["owner"]})
        unknown = {row["state"] for row in rows if row["owner"] is None}
        if entry.get("specialized"):
            entry["after"] = "specialized"
            continue
        for owner in owners:
            stages = {state: [row for row in rows if row["owner"] == owner and row["state"] == state]
                      if state not in unknown and (owner, task, state) not in legacy else []
                      for state in ("Visible", "Complete")}
            old = existing.get((owner, task), {})
            groups = {}
            for state, candidates in stages.items():
                result = all_writers_agree(candidates, lambda row: (row["graph"], row["speech"]))
                if result and result[1]:
                    graph, lines = result
                    groups[state] = dict(graph=graph, markers=[row["node"] for row in candidates], past=lines)
                # Preserve the stricter, previous local proof when the new
                # actor inference or literal-locale test is more conservative.
                if candidates and state in old and (state not in groups or len(old[state]["past"]) > len(groups[state]["past"])):
                    proof = old[state]
                    if proof["past"]:
                        groups[state] = dict(graph=proof["graph"], markers=[proof["marker"]], past=proof["past"])
            offer = proven_offer(stages["Visible"], stages["Complete"], owner, locales, actors, extended)
            if offer:
                graph, selection = offer
                price = graph.choice_price(selection)
                if price:
                    material_by_pair[owner, task] = dict(owner=owner, task=task, **price)
            if extended and not offer:
                parts = multipart_delivery(stages["Visible"], stages["Complete"], owner, actors, locales)
                if parts:
                    entry["multipartDelivery"] = [dict(task=task, **part) for part in parts]
                    multipart_materials.extend(entry["multipartDelivery"])
            if groups or offer:
                topic = offer[1][2] if offer else None
                profiles.append((owner, task, groups, topic))
                entry["scenarios"].append(dict(owner=owner, topic=topic, **{
                    state: dict(asset=proof["graph"].asset, writer=proof["markers"][0], writers=proof["markers"],
                                past=[line[:2] for line in proof["past"]]) for state, proof in groups.items()
                }))
                if extended and offer:
                    entry["scenarios"][-1]["topicUnlocks"] = [
                        dict(asset=row["graph"].asset, writer=row["node"], nodes=(
                            [node for node, key in row["unlocks"] if key == topic] or [immediate_unlock(row, topic)]))
                        for row in stages["Visible"]
                    ]
        entry["after"] = "history_or_action" if entry["scenarios"] or entry.get("multipartDelivery") else "objective"
        if entry["after"] == "objective":
            limits = {row["reason"] for row in rows if row["reason"]}
            if unknown:
                limits.add("unresolved_writer_owner")
            if saved_writers:
                limits.add("native_legacy_writer")
            if any(sum(row["owner"] == owner and row["state"] == state for row in rows) > 1
                   for owner in owners for state in ("Visible", "Complete")):
                limits.add("alternative_state_writers")
            if not any(row["speech"] for row in rows):
                limits.add("no_proven_localized_speech")
            if not any(row["state"] == "Complete" for row in rows):
                limits.add("no_graph_completion_writer")
            if not any(row["topic"] for row in rows):
                limits.add("no_verified_completion_topic")
            else:
                limits.add("topic_not_proven_available_at_issue")
            entry["limits"] = sorted(limits)
    return profiles, list(material_by_pair.values()) + multipart_materials


def generate(profiles, materials, digest):
    output = [
        "// Generated by tools/dialogue/build-quest-dialogue.py from the installed game.",
        f"// resources.assets SHA-256: {digest}",
        "namespace KeeperAssistantMod.Features.Quests",
        "{",
        "    internal static class QuestScenarioData",
        "    {",
        "        internal static readonly DialogueDefinition[] Definitions =",
        "        {",
    ]
    output += [f"            Entry{i}()," for i in range(len(profiles))]
    output += ["        };", ""]
    output += ["        internal static readonly QuestDeliveryRequirement[] Deliveries =", "        {"]
    for price in materials:
        args = ", ".join(json.dumps(price[key]) for key in ("owner", "task", "item", "count"))
        if price.get("gated"):
            args += ", requiredTopic: " + json.dumps(price["choice"])
        output.append(f"            new QuestDeliveryRequirement({args}),")
    output += ["        };", ""]
    for i, (owner, task, groups, topic) in enumerate(profiles):
        output += [
            f"        static DialogueDefinition Entry{i}()",
            "        {",
            f"            return DialogueDefinition.GameScenario({json.dumps(owner)}, {json.dumps(task)},",
        ]
        for state, label in (("Complete", "history"), ("Visible", "issued")):
            proof = groups.get(state)
            lines = proof["past"] if proof else []
            if not lines:
                output.append(f"                {label}: null,")
                continue
            output += [
                f"                // {state} writer(s) {', '.join(proof['markers'])} in asset {proof['graph'].asset}.",
                f"                {label}: new[]",
                "                {",
            ]
            for row in lines:
                node, key, speaker, role = row
                args = ", ".join(json.dumps(value, ensure_ascii=False)
                                 for value in (node, key, speaker, "answer" if role == "selection" else role))
                if role == "answer":
                    args += ", isMenuTopic: true"
                output.append(f"                    new DialogueLine({args}),")
            output.append("                },")
        output.append(f"                topic: {json.dumps(topic)});")
        output += ["        }", ""]
    return "\n".join(output[:-1] + ["    }", "}", ""])


def balance_rows(raw, profile, row_type):
    reader_type = runpy.run_path(str(HERE.parent / "sales-audit/audit.py"))["Reader"]
    require(raw is not None and 4 <= profile["rows_start"] < profile["end"] <= len(raw), f"Missing {row_type} list")
    count, = struct.unpack_from("<i", raw, profile["rows_start"] - 4)
    require(count == profile["count"], f"Unexpected {row_type} count")
    reader = reader_type(raw, profile["schema"], profile["rows_start"])
    rows = [(reader.pos, reader.value(row_type)) for _ in range(count)]
    require(reader.pos == profile["end"] and len({row["id"] for _, row in rows}) == count,
            f"{row_type} list size or distinct IDs differ from the schema")
    return rows


def actor_bindings(raw, profile):
    attached = defaultdict(list)
    for offset, row in balance_rows(raw, profile, "ObjectDefinition"):
        if row["attached_script"]:
            attached[row["attached_script"]].append((row, offset))
    return {graph: dict(owner=rows[0][0]["id"], offset=rows[0][1])
            for graph, rows in attached.items() if len(rows) == 1 and rows[0][0]["npc_in_list"]}


def quest_system_catalog(raw, profile, locales):
    """Decode the QuestDefinition list with the checked Unity serialization schema."""
    quests = []
    for offset, row in balance_rows(raw, profile, "QuestDefinition"):
        key = row["id"]
        quests.append(dict(id=key, owner="player", offset=offset, visible=row["quest_visible"],
                           objectives=locale_keys(locales, "qt_" + key),
                           conditions={field: row[field]["_expression"] for field in ("start_trigger", "success_trigger", "fail_trigger")},
                           scripts={field: row[field] for field in ("start_key", "start_script", "success_script")},
                           targets={field: row[field] for field in ("arrow_wgo_custom_tag", "arrow_wgo_obj_id") if row[field]}))
    return quests


def objective_review(audit, materials):
    """Partition the previous objective-only cohort by its strongest proof or limiting evidence."""
    deliveries = {row["task"] for row in materials}
    groups = defaultdict(list)
    for task, row in audit.items():
        if not row.get("objectiveOnlyBefore"):
            continue
        scenarios = row["scenarios"]
        if row.get("multipartDelivery"):
            group = "separate_item_hand_ins"
        elif scenarios:
            if task in deliveries:
                group = "item_hand_in"
            elif any(scenario["topic"] for scenario in scenarios):
                group = "unlocked_menu_choice"
            else:
                visible = any("Visible" in scenario for scenario in scenarios)
                completed = any("Complete" in scenario for scenario in scenarios)
                group = "issue_and_completion_history" if visible and completed else (
                    "issue_history_only" if visible else "completion_history_only")
        else:
            transitions = row["transitions"]
            limits = row["limits"]
            if "no_graph_completion_writer" in limits:
                group = "unused_or_isolated_writer"
            elif row.get("nativeWriters"):
                group = "native_migration_alternative"
            elif any(edge["graph"] == "check_contraband_box" for edge in transitions):
                group = "courier_box_event"
            elif any(edge["graph"].startswith(("on_event_d5_", "fix_", "on_fix_")) for edge in transitions) or (
                    task == "s_ev_22_make_amulet"):
                group = "world_action_or_submission_event"
            elif "alternative_state_writers" in limits:
                group = "alternative_writers_without_common_detail"
            else:
                group = "unresolved_script_path"
        groups[group].append(task)
    return dict(sorted(groups.items()))


def render_report(graphs, audit, baseline, profiles, materials, locales, system, digest):
    locale_ids = {key[5:] for locale in locales.values() for key in locale if key.startswith("task_")}
    strict, prices = baseline
    before = sum(entry["before"] != "objective" for entry in audit.values())
    after = sum(entry["after"] != "objective" for entry in audit.values())
    local_refs = (OUTPUT.parent / "GuideKnowledge.cs").read_text(encoding="utf8")
    guide_ids = set(re.findall(r'd\["([^"\r\n]+)"\]\s*=', local_refs))
    system_ids = {quest["id"] for quest in system}
    complete_actions = defaultdict(set)
    for task, entry in audit.items():
        for transition in entry["transitions"]:
            if transition["state"] == "Complete":
                complete_actions[transition["action"]].add(task)
    summary = dict(resourceSha256=digest, taskWriterGraphs=len(graphs), ids=len(audit),
                   scenarioPairs=len(profiles), issued=sum("Visible" in groups for _, _, groups, _ in profiles),
                   resolved=sum("Complete" in groups for _, _, groups, _ in profiles),
                   coverage=dict(before=dict(npcEvidenceIds=before, npcObjectiveOnly=len(audit) - before,
                                             ownerTaskPairs=len(strict), itemPrices=len(prices)),
                                 after=dict(npcEvidenceIds=after, npcObjectiveOnly=len(audit) - after,
                                            ownerTaskPairs=len(profiles), itemPrices=len(materials),
                                            provenActiveTopics=sum(topic is not None for _, _, _, topic in profiles))),
                   localeOnly=[dict(id=key, objectives=locale_keys(locales, "task_" + key), limit="no_graph_writer")
                               for key in sorted(locale_ids - audit.keys())], questSystem=system,
                   referenceOnlyIds=sorted(guide_ids - audit.keys() - locale_ids - system_ids),
                   completionActionCounts={action: len(tasks) for action, tasks in sorted(complete_actions.items())},
                   objectiveOnlyIds=[key for key, entry in audit.items() if entry["after"] == "objective"],
                   objectiveOnlyReview=objective_review(audit, materials),
                   materials=materials)
    compact = lambda value: json.dumps(value, ensure_ascii=False, separators=(",", ":"))
    body = json.dumps(summary, indent=2, ensure_ascii=False).removesuffix("\n}")
    entries = [f"    {compact(key)}: {compact(value)}" for key, value in audit.items()]
    return body + ',\n  "catalog": {\n' + ",\n".join(entries) + "\n  }\n}\n"


def save_outputs(output, generated, report, *, check, report_path=None):
    if report_path is not None:
        require(report_path.resolve() != output.resolve(), "Use a separate file for the audit")
        report_path.parent.mkdir(parents=True, exist_ok=True)
        report_path.write_text(report, encoding="utf8", newline="\n")
    if check:
        require(output.read_text(encoding="utf8") == generated, "Generated quest scenarios differ from C#")
        digest = hashlib.sha256(report.encode("utf8")).hexdigest()
        require(digest == REPORT_SHA256,
                f"Quest audit changed (SHA-256 {digest}). Review the JSON with --report before updating REPORT_SHA256.")
    else:
        output.write_text(generated, encoding="utf8", newline="\n")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game_root", type=Path)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--report", type=Path, help="Optionally write a local audit JSON, e.g. review/quest-catalog-audit.json")
    args = parser.parse_args()
    path = args.game_root / "Graveyard Keeper_Data/resources.assets"
    profile = json.loads((HERE / "quest-system-schema.json").read_text(encoding="utf8"))
    with path.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    with (path.parent / "Managed/Assembly-CSharp.dll").open("rb") as stream:
        assembly_digest = hashlib.file_digest(stream, "sha256").hexdigest()
    require(digest == profile["resource_sha256"] and assembly_digest == profile["assembly_sha256"],
            "This QuestSystem schema is verified only for the profiled resources and game assembly")
    graphs, locales, raw = inventory(path, profile["balance_object"])
    strict, audit, strict_prices = analyze(graphs, locales)
    profiles, materials = expand_catalog(graphs, locales, strict, audit, strict_prices, profile["legacy_writers"])
    added, materials = expand_catalog(graphs, locales, strict, audit, materials, profile["legacy_writers"],
                                      actor_bindings(raw, profile["objects"]))
    profiles.extend(added)
    system = quest_system_catalog(raw, profile, locales)
    generated = generate(profiles, materials, digest)
    report = render_report(graphs, audit, (strict, strict_prices), profiles, materials, locales, system, digest)
    save_outputs(OUTPUT, generated, report, check=args.check, report_path=args.report)
    print(f"{len(audit)} KnownNPC and {len(system)} QuestSystem IDs. {len(profiles)} audited owner/task pairs. "
          f"{sum(topic is not None for _, _, _, topic in profiles)} active topics, {len(materials)} exact item prices.")


if __name__ == "__main__":
    main()
