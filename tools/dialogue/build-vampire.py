"""Verify the vampire investigation branches and generate their RU/EN excerpts."""
import argparse
import hashlib
import json
import runpy
from pathlib import Path


HERE = Path(__file__).resolve().parent
OUTPUT = HERE.parents[1] / "src/Features/Quests/VampireDialogueData.cs"
ROSE = runpy.run_path(str(HERE / "build-rose.py"))
require, read_string, read_locale, port = (
    ROSE[name] for name in ("require", "read_string", "read_locale", "port")
)
CHAIN = "npc_mrs chain"
FARMER = "npc_farmers son"
HORADRIC = "npc_tavern owner"
CHAPTER = "refugee_ev_s6_main_part"

# label, graph/implicit owner, journal ID, menu choice, entry, setter, end boundary, speech keys
PROFILES = (
    ("Chain", CHAIN, "s_ev_6_chain_vampire", "@refugees_s7_1",
     "455", "461", "469", "refugees_s7_1", 3),
    ("Farmer", FARMER, "s_ev_6_fs_vampire", "@refugees_s7_2",
     "168", "174", "200", "refugees_s7_2", 12),
    ("Horadric", HORADRIC, "s_ev_5_find_the_vampire", "@refugees_s15_3",
     "779", "785", "815", "refugees_s15_3", 14),
    ("Apology", HORADRIC, "s_ev_7_1_say_sorry", "@refugees_s7_1_sorry",
     "751", "755", "773", "refugees_s7_1_sorry", 7),
    ("Explanations", CHAIN, "s_ev_7_1_explanations", "@refugees_s7_1_explanations",
     "475", "481", "501", "refugees_s7_1_explanations", 9),
)
EXPECTED_WRITERS = {
    "s_ev_6_chain_vampire": {(CHAIN, "461", None, "Complete"), (CHAPTER, "118", CHAIN, "Visible")},
    "s_ev_6_fs_vampire": {(FARMER, "174", None, "Complete"), (CHAPTER, "120", FARMER, "Visible")},
    "s_ev_5_find_the_vampire": {
        (HORADRIC, "785", None, "Complete"), (CHAPTER, "116", HORADRIC, "Visible"),
        ("refugee_ev_s5", "523", HORADRIC, "Visible"),
        ("refugee_ev_s5_for_trailer", None, HORADRIC, "Visible"),
    },
    "s_ev_7_1_say_sorry": {(HORADRIC, "755", None, "Complete"), (CHAIN, "469", HORADRIC, "Visible")},
    "s_ev_7_1_explanations": {(CHAIN, "481", None, "Complete"), (HORADRIC, "773", CHAIN, "Visible")},
    "s_ev_7_1_astrologer": {(CHAIN, "501", "npc_astrologer", "Visible"),
                            ("npc_astrologer", "1467", None, "Complete")},
    "s_ev_13_lie": {(HORADRIC, "815", None, "Complete"), ("npc_alarich", "1138", HORADRIC, "Visible")},
}
EXPECTED_UNLOCKS = {
    "@refugees_s7_1": {(CHAPTER, "130")},
    "@refugees_s7_2": {(CHAPTER, "132")},
    "@refugees_s15_3": {("npc_alarich", "1136")},
    "@refugees_s7_1_sorry": {(CHAIN, "471")},
    "@refugees_s7_1_explanations": {(HORADRIC, "775")},
}


def kind(node):
    return node["$type"].split(",")[0].rsplit(".", 1)[-1]


def load(source):
    import UnityPy

    graphs, locales = {}, {}
    writers = {task: set() for task in EXPECTED_WRITERS}
    unlocks = {topic: set() for topic in EXPECTED_UNLOCKS}
    needles = tuple(key.encode() for key in (*writers, *unlocks))
    for obj in UnityPy.load(str(source)).objects:
        asset = obj.type.name
        if asset not in ("MonoBehaviour", "TextAsset"):
            continue
        raw = obj.get_raw_data()
        locale = next((name for name in ("lng_ru", "lng_en")
                       if raw[28:38] == b"\x06\x00\x00\x00" + name.encode()), None)
        if locale:
            require(locale not in locales, f"Duplicate locale {locale}")
            locales[locale] = read_locale(raw, 40, locale)
            continue
        if not any(needle in raw for needle in needles):
            continue
        name, offset = read_string(raw, 28 if asset == "MonoBehaviour" else 0)
        if name.startswith("lng_"):
            continue
        encoded, _ = read_string(raw, offset)
        graph = json.loads(encoded, strict=False)
        require("nodes" in graph, f"Unexpected asset contains a quest reference: {name}")
        require(name not in graphs, f"Duplicate graph {name}")
        graphs[name] = (obj.path_id, graph)
        for node in graph["nodes"]:
            task, topic = port(node, "Task"), port(node, "Phrase")
            if kind(node) == "Flow_SetTaskState" and task in writers:
                writers[task].add((name, node.get("$id"), port(node, "NPC id"), port(node, "State")))
            if kind(node) == "Flow_UnlockPhrase" and topic in unlocks:
                unlocks[topic].add((name, node.get("$id")))
    require(set(locales) == {"lng_en", "lng_ru"}, "Missing original locale data")
    for task, entries in writers.items():
        require(entries == EXPECTED_WRITERS[task], f"Unexpected state writers for {task}: {entries}")
    for topic, entries in unlocks.items():
        require(entries == EXPECTED_UNLOCKS[topic], f"Unexpected unlocks for {topic}: {entries}")
    return graphs, locales


def graph_index(graph):
    nodes = {node["$id"]: node for node in graph["nodes"] if "$id" in node}
    edges = []
    for c in graph["connections"]:
        a, b = c["_sourceNode"].get("$ref"), c["_targetNode"].get("$ref")
        if a in nodes and b in nodes:
            control = c["$type"].split(",")[0] == "FlowCanvas.BinderConnection"
            edges.append((a, c["_sourcePortName"], b, c["_targetPortName"], control))
    return nodes, edges


def verify_profile(profile, graph):
    label, owner, task, topic, entry, setter, end, prefix, count = profile
    nodes, edges = graph_index(graph)

    def follow(a, output, terminal=False):
        targets = [(b, inp) for x, out, b, inp, control in edges if x == a and out == output and control]
        require(len(targets) == 1, f"{owner}/{task}: expected one '{output}' edge on {a}: {targets}")
        b, inp = targets[0]
        require(terminal or [edge for edge in edges if edge[2] == b and edge[-1]] == [
            (a, output, b, inp, True)], f"{owner}/{task}: alternate route to {b}")
        return b

    require(nodes[entry].get("identifier") == topic, f"Unexpected menu branch for {owner}/{task}")
    callers = [node_id for node_id, n in nodes.items() if n.get("_sourceOutputUID") == nodes[entry]["_UID"]]
    require(len(callers) == 1, f"{topic} has more than one caller")
    links = [(a, out) for a, out, b, _, control in edges if b == callers[0] and control]
    require(len(links) == 1, f"{topic} has ambiguous menu links")
    menu, output = links[0]
    require(kind(nodes[menu]) == "Flow_MultiAnswer" and nodes[menu]["answers"][int(output[4:])] == topic,
            f"{topic} isn't reached from its own menu option")
    first = follow(entry, " ")
    writer_first = first == setter
    if not writer_first:
        require(kind(nodes[first]) == "Flow_AddPhraseToBlacklist" and port(nodes[first], "Phrase ID") == topic,
                f"{topic} doesn't blacklist the selected phrase")
        require(follow(first, "Out") == setter, f"The selected topic bypasses the {task} writer")
    else:
        first = follow(setter, "On Finished")
        require(kind(nodes[first]) == "Flow_AddPhraseToBlacklist" and port(nodes[first], "Phrase ID") == topic,
                f"{topic} doesn't blacklist the selected phrase")
    node = nodes[setter]
    require(kind(node) == "Flow_SetTaskState" and port(node, "NPC id") is None and
            port(node, "Task") == task and port(node, "State") == "Complete", f"Incorrect setter for {task}")
    require(not any(b == setter and not control for _, _, b, _, control in edges), f"Dynamic setter for {task}")

    lines = []
    current, output = (first, "Out") if writer_first else (setter, "On Finished")
    visited = set()
    while current != end:
        current = follow(current, output)
        if current == end:
            break
        require(current not in visited, f"Speech loop in {topic}")
        visited.add(current)
        node = nodes[current]
        require(kind(node) == "Flow_Talk" and not any(b == current and not control for _, _, b, _, control in edges),
                f"Unexpected node or dynamic speech at {owner}/{current}")
        player, speech_type = port(node, "Player talk"), port(node, "Type")
        require(isinstance(player, bool) and port(node, "WGO") is None and speech_type in ("Talk", "Think"),
                f"Unexpected speaker at {owner}/{current}")
        lines.append((current, port(node, "Text"), "player" if player else owner,
                      "thought" if speech_type == "Think" else "speech"))
        output = "On Finished"
    require([line[1] for line in lines] == [f"{prefix}_{i}" for i in range(1, count + 1)],
            f"Unexpected line sequence at {owner}/{task}")
    return [(entry, topic, "player", "answer")], lines


def generate(source, graphs, locales):
    with source.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    output = [
        "// Generated by tools/dialogue/build-vampire.py from the installed game.",
        f"// resources.assets SHA-256: {digest}",
        "namespace KeeperAssistantMod.Features.Quests",
        "{",
        "    internal static class VampireDialogueData",
        "    {",
    ]
    for profile in PROFILES:
        label, owner, task = profile[:3]
        asset, graph = graphs[owner]
        answer, speech = verify_profile(profile, graph)
        output.append(f"        // {owner}/{task}. resources.assets graph {asset}.")
        for suffix, lines in (("Answer", answer), ("Speech", speech)):
            output += [f"        internal static readonly DialogueLine[] {label}{suffix} = new[]", "        {"]
            for node, key, speaker, role in lines:
                require(all(locale.get(key) for locale in locales.values()), f"Missing original localization for {key}")
                row = (node, key, speaker, role)
                args = ", ".join(json.dumps(value, ensure_ascii=False) for value in row)
                if role == "answer":
                    args += ", isMenuTopic: true"
                output.append(f"            new DialogueLine({args}),")
            output += ["        };", ""]
        print(f"{owner}/{task} asset {asset}: menu {profile[4]}, Complete {profile[5]}, "
              f"{len(speech)} RU/EN speech nodes before {profile[6]}")
    return "\n".join(output[:-1] + ["    }", "}", ""])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game_root", type=Path)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = args.game_root / "Graveyard Keeper_Data/resources.assets"
    generated = generate(source, *load(source))
    if args.check:
        require(OUTPUT.read_text(encoding="utf8") == generated, "Generated vampire dialogue differs from C#")
    else:
        OUTPUT.write_text(generated, encoding="utf8", newline="\n")


if __name__ == "__main__":
    main()
