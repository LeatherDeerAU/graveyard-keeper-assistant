"""Audit the installed Rose dialogue and generate the key-only C# data."""
import argparse
import hashlib
import json
from pathlib import Path
from struct import unpack_from


OWNER = "npc_shepherds_wife"
TASK = "s_ev_6_rose_vampire"
ANSWER = "@refugees_s7_3"
OUTPUT = Path(__file__).resolve().parents[2] / "src/Features/Quests/RoseDialogueData.cs"

# Pin the audited graph JSON, including branches, control ports and value bindings.
# Locale objects are discovered by name because Unity path IDs can move.
GRAPHS = {
    OWNER: "e079a1b641c39e02b2e18d6d3534aab5aa40e704000879e589ec39041af03b85",
    "refugee_ev_s6_main_part": "98acfaccc670af8bd6144c1fdb38b313f9067d9f01a3d42f07a742fd319223f5",
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read_string(raw, offset):
    size = unpack_from("<i", raw, offset)[0]
    start = offset + 4
    end = start + size
    require(0 <= size <= len(raw) - start, "Invalid Unity string size")
    return raw[start:end].decode("utf8"), (end + 3) & ~3


def read_locale(raw, offset, locale):
    code, offset = read_string(raw, offset)
    require(locale == f"lng_{code}", f"Wrong language in {locale}")

    def read_array(offset):
        count = unpack_from("<i", raw, offset)[0]
        offset += 4
        require(0 <= count <= (len(raw) - offset) // 4, "Invalid locale array size")
        strings = []
        for _ in range(count):
            value, offset = read_string(raw, offset)
            strings.append(value)
        return strings, offset

    keys, offset = read_array(offset)
    values, _ = read_array(offset)
    require(len(keys) == len(values), f"Mismatched locale arrays in {locale}")
    return dict(zip(keys, values))


def port(node, name):
    return (node.get("_inputPortValues", {}).get(name) or {}).get("$content")


def node_type(node):
    return node["$type"].rsplit(".", 1)[-1]


def load_resources(source):
    import UnityPy

    locales, graphs, writers, unlocks = {}, {}, [], []
    needles = (TASK.encode(), ANSWER.encode())
    for obj in UnityPy.load(str(source)).objects:
        if obj.type.name not in ("MonoBehaviour", "TextAsset"):
            continue
        raw = obj.get_raw_data()
        # Match serialized m_Name at offset 28, before interpreting unrelated objects.
        locale = next((name for name in ("lng_ru", "lng_en")
                       if raw[28:38] == b"\x06\x00\x00\x00" + name.encode()), None)
        if locale:
            require(locale not in locales, f"Duplicate locale {locale}")
            locales[locale] = read_locale(raw, 40, locale)
            continue
        if not any(needle in raw for needle in needles):
            continue
        name, offset = read_string(raw, 28)
        if name.startswith("lng_"):
            continue
        require(name in GRAPHS and name not in graphs, f"Unexpected Rose reference in {name}")
        encoded, _ = read_string(raw, offset)
        digest = hashlib.sha256(encoded.encode()).hexdigest()
        require(digest == GRAPHS[name], f"Graph changed in {name}. Audit before regenerating.")
        graph = json.loads(encoded, strict=False)
        graphs[name] = (obj.path_id, graph)
        for node in graph["nodes"]:
            if node_type(node) == "Flow_SetTaskState" and port(node, "Task") == TASK:
                writers.append((name, node["$id"], port(node, "NPC id"), port(node, "State")))
            if node_type(node) == "Flow_UnlockPhrase" and port(node, "Phrase") == ANSWER:
                unlocks.append((name, node["$id"]))
    require(set(GRAPHS) == set(graphs), "Missing audited graphs")
    require(set(locales) == {"lng_ru", "lng_en"}, "Missing RU/EN locales")
    require(sorted(writers) == [
        (OWNER, "113", None, "Complete"),
        ("refugee_ev_s6_main_part", "122", OWNER, "Visible"),
    ], f"Unexpected state writers: {writers}")
    require(unlocks == [("refugee_ev_s6_main_part", "134")], f"Unexpected phrase unlocks: {unlocks}")
    return locales, graphs, writers


def links(graph):
    return {
        (c["_sourceNode"]["$ref"], c["_sourcePortName"], c["_targetNode"]["$ref"], c["_targetPortName"])
        for c in graph["connections"]
    }


def audit_dialogue(graphs):
    rose = graphs[OWNER][1]
    intro = graphs["refugee_ev_s6_main_part"][1]
    nodes = {node["$id"]: node for node in rose["nodes"]}
    intro_edges = links(intro)
    unlock_path = [("122", "On Finished", "124"), ("124", "Middle", "126"),
                   ("126", "Out", "128"), ("128", "Out", "130"),
                   ("130", "Out", "132"), ("132", "Out", "134")]
    for step in unlock_path:
        require({edge for edge in intro_edges if edge[2:] == (step[2], "In")}
                == {(*step, "In")}, f"Unexpected input on unlock path: {step[2]}")

    edges = links(rose)
    require(nodes["13"]["answers"][0] == ANSWER and nodes["107"]["identifier"] == ANSWER,
            "Unexpected Rose dialogue choice")
    require(nodes["16"]["_sourceOutputUID"] == nodes["107"]["_UID"], "Wrong answer function")
    require(("13", "out_0", "16", " ") in edges,
            "Answer menu no longer calls the Rose branch")
    require(port(nodes["111"], "Phrase ID") == ANSWER and port(nodes["111"], "remove") is False,
            "Rose answer is no longer blacklisted on selection")
    require({edge for edge in edges if edge[2] in ("111", "113")}
            == {("107", " ", "111", "In"), ("111", "Out", "113", "In")},
            "Complete is reachable outside the audited Rose choice")

    conversation = []
    current, output = "113", "On Finished"
    visited = set()
    while current != "146":
        require(current not in visited, "Cycle in the Rose dialogue")
        visited.add(current)
        destinations = [b for a, out, b, _ in edges if a == current and out == output]
        require(len(destinations) == 1, f"Unresolved dialogue continuation at {current}")
        current = destinations[0]
        node = nodes[current]
        if node_type(node) == "Flow_Talk":
            require({edge for edge in edges if edge[2] == current} ==
                    {edge for edge in edges if edge[2] == current and edge[3] == "In"},
                    f"Dynamic speech input at {current}")
            player = port(node, "Player talk")
            require(isinstance(player, bool) and port(node, "WGO") is None
                    and port(node, "Type") == "Talk", f"Unresolved talker at {current}")
            conversation.append((current, port(node, "Text"), "player" if player else OWNER, "speech"))
            output = "On Finished"
        elif node_type(node) == "Flow_TriggerAnimation":
            output = "Out"
        elif "SimplexNodeWrapper" in node["$type"] and "FlowCanvas.Nodes.Wait," in node["$type"]:
            output = "Done"
        else:
            require(current == "146", f"Unexpected dialogue node {current}")
    require([row[1] for row in conversation] == [f"refugees_s7_3_{i}" for i in range(1, 14)],
            "Unexpected sequence of localized lines")
    return [("107", ANSWER, "player", "answer")], conversation


def generate(resource_digest, locales, answer, conversation):
    output = [
        "// Generated by tools/dialogue/build-rose.py from the installed game.",
        f"// resources.assets SHA-256: {resource_digest}",
        f"// Rose graph SHA-256: {GRAPHS[OWNER]}",
        "namespace KeeperAssistantMod.Features.Quests",
        "{",
        "    internal static class RoseDialogueData",
        "    {",
    ]
    for name, rows in (("Answer", answer), ("Conversation", conversation)):
        output += [f"        internal static readonly DialogueLine[] {name} = new[]", "        {"]
        for node, key, speaker, kind in rows:
            require(all(locale.get(key) for locale in locales.values()), f"Missing localized line {key}")
            fields = (node, key, speaker, kind)
            arguments = ", ".join(json.dumps(field, ensure_ascii=False) for field in fields)
            if name == "Answer":
                arguments += ", isMenuTopic: true"
            output.append(f"            new DialogueLine({arguments}),")
        output += ["        };", ""]
    output[-1:] = ["    }", "}", ""]
    return "\n".join(output)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game_root", type=Path)
    parser.add_argument("--check", action="store_true", help="Compare generated data without changing C#")
    args = parser.parse_args()
    source = args.game_root / "Graveyard Keeper_Data/resources.assets"
    locales, graphs, writers = load_resources(source)
    answer, conversation = audit_dialogue(graphs)
    with source.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    generated = generate(digest, locales, answer, conversation)
    if args.check:
        require(OUTPUT.read_text(encoding="utf8") == generated, "Generated Rose data differ from C#")
    else:
        OUTPUT.write_text(generated, encoding="utf8", newline="\n")
    for graph, node, owner, state in writers:
        print(f"{owner or graph}/{TASK} {state}: {graph} ({graphs[graph][0]}) / {node}")
    print(f"Verified {len(answer)} answer and {len(conversation)} RU/EN dialogue lines.")


if __name__ == "__main__":
    main()
