"""Read installed resources only. Requires UnityPy; writes local authoring inputs."""
import argparse
import hashlib
import json
from pathlib import Path
import UnityPy

parser = argparse.ArgumentParser()
parser.add_argument("game_root", type=Path)
parser.add_argument("output", type=Path)
args = parser.parse_args()
source = args.game_root / "Graveyard Keeper_Data/resources.assets"
env = UnityPy.load(str(source))
args.output.mkdir(parents=True, exist_ok=True)
writers = []
graph_asset = None
locales = set()
for obj in env.objects:
    if obj.type.name != "MonoBehaviour":
        continue
    raw = obj.get_raw_data()
    name_length = int.from_bytes(raw[28:32], "little")
    name = raw[32:32 + name_length]
    if name in (b"lng_ru", b"lng_en"):
        if name in locales:
            raise ValueError(f"Duplicate language resource: {name!r}")
        locales.add(name)
        (args.output / (name.decode("ascii") + ".bin")).write_bytes(raw)
    if b"dlc_souls_s1" not in raw and b"dlc_souls_s2" not in raw:
        continue
    start = raw.find(b'{"')
    if start < 0:
        continue
    graph, _ = json.JSONDecoder(strict=False).raw_decode(raw[start:].decode("utf8"))
    if "nodes" not in graph:
        continue
    if name == b"crafting_skull_3":
        if graph_asset is not None:
            raise ValueError("Duplicate Gerry graph")
        graph_asset = obj.path_id
        (args.output / "crafting_skull_3.json").write_text(json.dumps(graph, ensure_ascii=False, indent=2), encoding="utf8")
    for node in graph["nodes"]:
        if not node.get("$type", "").endswith(".Flow_SetTaskState"):
            continue
        values = {key: val.get("$content") if isinstance(val, dict) else val
                  for key, val in node.get("_inputPortValues", {}).items()}
        if values.get("Task") in ("dlc_souls_s1", "dlc_souls_s2"):
            writers.append(dict(asset=obj.path_id, node=node["$id"], **values))
if graph_asset is None or locales != {b"lng_ru", b"lng_en"}:
    raise ValueError("Missing Gerry graph or language resources")
manifest = dict(graphAsset=graph_asset, resourcesSha256=hashlib.file_digest(source.open("rb"), "sha256").hexdigest(), writers=writers)
(args.output / "audit.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf8")
print(json.dumps(manifest, ensure_ascii=False, indent=2))
