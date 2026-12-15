"""Read-only audit of installed Graveyard Keeper definition rows. No game is started."""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import re
import struct
import sys
from collections import Counter
from datetime import datetime, timezone
from pathlib import Path

sys.dont_write_bytecode = True

# Deliberately fail closed on other installs. Metadata schemas alone do not prove
# Unity's serialized field alignment or the selected GameBalance object boundary.
PROFILE = {
    "assembly_sha256": "e72e4270e4b88dd0a87ca23c9cf1750aec4c4a0fedb40b6d2dae7902fc9c7fd8",
    "raw_bytes": 4352660,
    "raw_sha256": "f57c0606222af41345c85f0529bba267ff66f3d32614f021845dc57c06aff97e",
    "vendors_offset": 1445108,
    "vendors_end": 1454188,
    "vendor_count": 31,
    "beer_offsets": {"cup_beer:1": 1193796, "cup_beer:2": 1194304, "cup_beer:3": 1194812},
}
RESOURCE_PROFILES = {
    "215c7981901a4b72d5db717666ba47ad3cc032527c95f58dc39d8af1293a69ca": 150254,
    # This installation contains the same extracted GameBalance asset and game assembly.
    "e576d1b0b4a55c06ed3b067836158d3d2b2a6dd698b56211e305809117108829": 150260,
}


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


class DecodeError(ValueError):
    pass


class Reader:
    def __init__(self, raw: bytes, schema: dict, offset: int = 0):
        self.raw, self.schema, self.pos = raw, schema, offset

    def align(self) -> None:
        self.pos = (self.pos + 3) & ~3

    def scalar(self, fmt: str):
        width = struct.calcsize("<" + fmt)
        if self.pos + width > len(self.raw):
            raise DecodeError(f"Read past object at {self.pos}")
        value = struct.unpack_from("<" + fmt, self.raw, self.pos)[0]
        self.pos += width
        return value

    def value(self, type_name: str, array_element: bool = False, depth: int = 0):
        if depth > 32:
            raise DecodeError(f"Excess nesting at {self.pos}")
        shape = self.schema[type_name]
        kind = shape["kind"]
        if kind == "string":
            count = self.scalar("i")
            if count < 0 or count > 1000000 or self.pos + count > len(self.raw):
                raise DecodeError(f"Invalid string size {count} at {self.pos - 4}")
            try:
                result = self.raw[self.pos:self.pos + count].decode("utf-8", errors="strict")
            except UnicodeDecodeError as exc:
                raise DecodeError(f"Invalid UTF-8 at {self.pos}") from exc
            self.pos += count
            self.align()
            return result
        if kind == "bool":
            value = self.scalar("B")
            if value not in (0, 1):
                raise DecodeError(f"Invalid boolean {value} at {self.pos - 1}")
            if not array_element:
                self.align()
            return bool(value)
        scalar_types = {"i1": "b", "u1": "B", "i2": "h", "u2": "H", "i4": "i", "u4": "I", "i8": "q", "u8": "Q", "f4": "f", "f8": "d"}
        if kind in scalar_types:
            value = self.scalar(scalar_types[kind])
            if isinstance(value, float) and not math.isfinite(value):
                raise DecodeError(f"Non-finite serialized value at {self.pos}")
            return value
        if kind == "enum":
            return self.value(shape["element"], array_element, depth + 1)
        if kind == "array":
            count = self.scalar("i")
            if count < 0 or count > 100000:
                raise DecodeError(f"Invalid array size {count} at {self.pos - 4}")
            result = [self.value(shape["element"], True, depth + 1) for _ in range(count)]
            self.align()
            return result
        if kind == "class":
            return {field["name"]: self.value(field["type"], False, depth + 1) for field in shape["fields"]}
        raise DecodeError(f"Unsupported schema node: {type_name} / {kind}")


def load_inputs(game: Path, schema_path: Path, packages: Path | None):
    resources = game / "Graveyard Keeper_Data" / "resources.assets"
    assembly = game / "Graveyard Keeper_Data" / "Managed" / "Assembly-CSharp.dll"
    actual_hashes = {"resources_sha256": sha256(resources), "assembly_sha256": sha256(assembly)}
    for key, accepted in (("resources_sha256", RESOURCE_PROFILES), ("assembly_sha256", {PROFILE["assembly_sha256"]})):
        actual = actual_hashes[key]
        if actual not in accepted:
            raise ValueError(f"Unsupported install: {key}={actual}; no offset-based audit was attempted")
    metadata = json.loads(schema_path.read_text(encoding="utf-8-sig"))
    if metadata["assemblySha256"] != actual_hashes["assembly_sha256"]:
        raise ValueError("Cecil schema was not extracted from this assembly")
    if packages:
        sys.path.insert(0, str(packages.resolve()))
    import UnityPy  # type: ignore
    environment = UnityPy.load(str(resources))
    matches = [obj for obj in environment.objects if obj.path_id == RESOURCE_PROFILES[actual_hashes["resources_sha256"]]]
    if len(matches) != 1 or matches[0].type.name != "MonoBehaviour":
        raise ValueError("Expected exactly one profiled GameBalance MonoBehaviour")
    raw = matches[0].get_raw_data()
    if len(raw) != PROFILE["raw_bytes"]:
        raise ValueError(f"Unexpected GameBalance size: {len(raw)}")
    if hashlib.sha256(raw).hexdigest() != PROFILE["raw_sha256"]:
        raise ValueError("Unexpected GameBalance object hash")
    return raw, metadata, actual_hashes


def minimum_size(type_name: str, schema: dict) -> int:
    shape = schema[type_name]
    kind = shape["kind"]
    if kind in ("string", "array", "bool", "i4", "u4", "f4"):
        return 4
    if kind in ("i8", "u8", "f8"):
        return 8
    if kind in ("i2", "u2"):
        return 2
    if kind in ("i1", "u1"):
        return 1
    if kind == "enum":
        return minimum_size(shape["element"], schema)
    if kind == "class":
        return sum(minimum_size(field["type"], schema) for field in shape["fields"])
    raise DecodeError(f"Unknown minimum size for {type_name}")


def find_items(raw: bytes, schema: dict):
    """Discover the unique serialized array ending exactly at the vendor array.

    The anchors must be actual record starts, not just matching ID strings. The
    whole declared array is decoded, including every irrelevant ItemDefinition
    field, so dropping fields or jumping between handpicked items cannot pass.
    """
    end = PROFILE["vendors_offset"]
    anchors = {offset: item_id for item_id, offset in PROFILE["beer_offsets"].items()}
    minimum = minimum_size("ItemDefinition", schema)
    matches = []
    for offset in range(44, min(anchors) - 4, 4):
        count, name_length = struct.unpack_from("<ii", raw, offset)
        if not (3 <= count <= 10000 and 1 <= name_length <= 96 and count * minimum <= end - offset - 4):
            continue
        initial_id = raw[offset + 8:offset + 8 + name_length]
        if not re.fullmatch(rb"[A-Za-z0-9_@: .:/+\-]+", initial_id):
            continue
        reader = Reader(raw, schema, offset + 4)
        entries, starts, found = [], [], set()
        try:
            for _ in range(count):
                start = reader.pos
                item = reader.value("ItemDefinition")
                if reader.pos > end or not item["id"] or len(item["id"]) > 256 or any(ord(c) < 32 for c in item["id"]):
                    raise DecodeError("Invalid item ID or boundary")
                if start in anchors:
                    if item["id"] != anchors[start]:
                        raise DecodeError("An anchor is not an actual item record")
                    found.add(start)
                starts.append(start)
                entries.append(item)
        except (DecodeError, KeyError, UnicodeError, struct.error):
            continue
        if reader.pos == end and found == set(anchors):
            matches.append((offset, entries, starts))
    if len(matches) != 1:
        raise DecodeError(f"Expected one complete anchored items_data array, found {len(matches)}")
    offset, items, starts = matches[0]
    if len({item["id"] for item in items}) != len(items):
        raise DecodeError("Duplicate item IDs require a separate GameBalance cache-priority audit")
    return items, {"offset": offset, "count": len(items), "records_end": end, "record_offsets": starts}


def expression_truth(expression: dict) -> bool | None:
    # SmartExpression.EvaluateBoolean: empty => true; simplified => float > 0.
    # Nonempty unsimplified expressions are NOT evaluated by this tool.
    if not expression["_expression"]:
        return True
    if expression["_simplified"]:
        return expression["_simpified_float"] > 0
    return None


def eligibility(item: dict, vendor: dict, tier: int) -> tuple[str, str, list[str]]:
    products = set(item["product_types"])
    if not products:
        return "rejected", "item_has_no_product_types", []
    if item["product_tier"] > tier:
        return "rejected", "fails_product_tier_check", []
    # Exclusion is conclusive even if an additional category could otherwise match.
    if any(mod["item_name"] == item["id"] and (mod["tier"] < 1 or mod["tier"] == tier) for mod in vendor["not_buying"]):
        return "rejected", "not_buying_exclusion", []
    if products.intersection(vendor["product_types"]):
        return "eligible", "base_product_type_match", []
    unknown = []
    for extra in vendor["additional_types"]:
        if extra["name"] not in products:
            continue
        truth = expression_truth(extra["expression"])
        if truth is True:
            return "eligible", "constant_additional_type_match", []
        if truth is None:
            unknown.append(extra["expression"]["_expression"])
    if unknown:
        return "conditional", "additional_type_requires_live_expression", sorted(set(unknown))
    return "rejected", "no_product_type_match", []


def tavern_drinks(metadata: dict) -> list[str]:
    methods = metadata["methods"]["PlayersTavernEngine..ctor"]
    if isinstance(methods, dict):
        methods = [methods]
    if len(methods) != 1:
        raise ValueError("Expected one PlayersTavernEngine constructor")
    strings = []
    for instruction in methods[0]["il"]:
        match = re.search(r'ldstr "(.*)"$', instruction)
        if match:
            strings.append(match.group(1))
        if "stfld" in instruction:
            if "::ITEMS_SELLING_IN_TAVERN" in instruction:
                if len(strings) != 10 or len(set(strings)) != 10:
                    raise ValueError("Tavern constructor array validation failed")
                return strings
            strings.clear()
    raise ValueError("No validated ITEMS_SELLING_IN_TAVERN constructor array")


def vendor_kind(vendor_id: str) -> str:
    if vendor_id == "body_spawn":
        return "profiled_test_definition"
    if vendor_id.startswith("vendor_refugee_"):
        return "separate_definition_requires_binding_audit"
    return "named_definition_live_binding_not_exercised"


def inquisitor_definitions(raw: bytes, schema: dict) -> dict:
    reader = Reader(raw, schema, PROFILE["vendors_end"])
    count = reader.scalar("i")
    if not 1 <= count <= 10000:
        raise ValueError("Invalid craft array following vendors")
    expected = {"beer_barrels_place": ("cup_beer:3", 10, "beer_active"), "burgers_place": ("meal:burger:3", 5, "burgers_active")}
    result = []
    for _ in range(count):
        start = reader.pos
        craft = reader.value("CraftDefinition")
        if craft["id"] not in expected:
            continue
        item_id, quantity, flag = expected[craft["id"]]
        needs = [{"id": item["id"], "count": item["value"]} for item in craft["needs"]]
        flags = dict(zip(craft["output_set_res_wgo"]["_res_type"], craft["output_set_res_wgo"]["_res_v"]))
        if needs != [{"id": item_id, "count": quantity}] or "vendor_stall" not in craft["craft_in"] or flags.get(flag) != 1:
            raise ValueError(f"Unexpected inquisitor supply craft: {craft['id']}")
        result.append({"craft_id": craft["id"], "record_offset": start, "craft_in": craft["craft_in"],
                       "required_items": needs, "sets_flags": flags, "condition_not_evaluated": craft["condition"]["_expression"]})
    if {craft["craft_id"] for craft in result} != set(expected) or len(result) != 2:
        raise ValueError("Inquisitor supply recipe coverage failed")
    return {"source": "GameBalance.craft_data", "craft_array_rows_decoded": count, "craft_array_end": reader.pos,
            "recipes": result, "live_availability": "not_evaluated"}


def write_json(path: Path, value) -> None:
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False) + "\n", encoding="utf-8")


def audit(items: list[dict], vendors: list[dict], metadata: dict, output: Path, provenance: dict, inquisitor: dict) -> dict:
    drinks = tavern_drinks(metadata)
    by_id = {item["id"]: item for item in items}
    if not set(drinks).issubset(by_id):
        raise ValueError("Tavern list refers to an item missing from the complete item array")
    event_types = metadata["tavernEventTypes"]
    if sorted(event_types.values()) != [0, 1, 2, 3]:
        raise ValueError("Unexpected buffet event-type indexes")
    inquisitor_ids = {item["id"] for craft in inquisitor["recipes"] for item in craft["required_items"]}
    states, reasons, per_item, per_vendor = Counter(), Counter(), [], []
    for vendor in vendors:
        per_vendor.append({"id": vendor["id"], "kind": vendor_kind(vendor["id"]), "live_binding": "not_exercised", "tiers": {}})
    with (output / "merchant-matrix.jsonl").open("w", encoding="utf-8") as matrix:
        for item in items:
            eligible, conditional = [], []
            for vendor_index, vendor in enumerate(vendors):
                levels, conditional_levels = [], []
                for tier in (1, 2, 3):
                    state, reason, conditions = eligibility(item, vendor, tier)
                    states[state] += 1
                    reasons[reason] += 1
                    counters = per_vendor[vendor_index]["tiers"].setdefault(str(tier), {"eligible": 0, "rejected": 0, "conditional": 0})
                    counters[state] += 1
                    row = {"item": item["id"], "vendor_definition": vendor["id"], "tier": tier, "state": state, "reason": reason}
                    if conditions:
                        row["unknown_expressions"] = conditions
                    matrix.write(json.dumps(row, ensure_ascii=False, separators=(",", ":")) + "\n")
                    if state == "eligible":
                        levels.append(tier)
                    elif state == "conditional":
                        conditional_levels.append(tier)
                if levels:
                    eligible.append({"vendor_definition": vendor["id"], "tiers": levels})
                if conditional_levels:
                    conditional.append({"vendor_definition": vendor["id"], "tiers": conditional_levels})
            event_candidate = bool(item["can_insert_into_barmen"])
            if event_candidate and len(item["tavern_event_coeffs"]) != 4:
                raise ValueError(f"Tavern event candidate lacks four coefficients: {item['id']}")
            per_item.append({
                "id": item["id"], "product_types": item["product_types"], "product_tier": item["product_tier"],
                "not_used_definition_flag": item["not_used"], "base_price_definition_not_current_quote": item["base_price"],
                "eligible_definitions": eligible, "conditional_definitions": conditional,
                "tavern_drink_list": item["id"] in drinks, "tavern_event_candidate": event_candidate,
                "inquisitor_buffet_candidate": item["id"] in inquisitor_ids,
                "event_coefficients": {name: item["tavern_event_coeffs"][index] for name, index in event_types.items()} if event_candidate else {},
            })
    total = len(items) * len(vendors) * 3
    if sum(states.values()) != total:
        raise ValueError("Incomplete Cartesian matrix")
    dynamic_rules = [{"vendor_definition": vendor["id"], "product_type": extra["name"], "expression": extra["expression"]["_expression"],
                      "offline_truth": expression_truth(extra["expression"])} for vendor in vendors for extra in vendor["additional_types"]]
    summary = {
        "audit_kind": "offline_definition_rules_not_live_scenarios", "generated_utc": datetime.now(timezone.utc).isoformat(),
        "provenance": provenance,
        "coverage": {"item_definition_rows": len(items), "unique_item_ids": len(by_id), "vendor_definition_rows": len(vendors),
                     "vendor_definition_kinds": dict(Counter(row["kind"] for row in per_vendor)),
                     "levels": [1, 2, 3], "matrix_cells": total, "states": dict(states), "reasons": dict(reasons),
                     "items_with_eligible_definition": sum(bool(item["eligible_definitions"]) for item in per_item),
                     "items_conditional_only": sum(not item["eligible_definitions"] and bool(item["conditional_definitions"]) for item in per_item),
                     "items_rejected_by_all_definition_rows": sum(not item["eligible_definitions"] and not item["conditional_definitions"] for item in per_item)},
        "additional_type_rules": dynamic_rules,
        "special_routes": {"tavern_constructor_drinks": drinks, "tavern_event_candidates": sum(item["tavern_event_candidate"] for item in per_item),
                           "inquisitor_buffet_candidates": sorted(inquisitor_ids), "inquisitor_craft_evidence": inquisitor,
                           "prerequisites_capacity_sales_time_and_current_income": "not_evaluated"},
        "vendor_definition_coverage": per_vendor,
        "beer_cross_check": [item for item in per_item if item["id"] in PROFILE["beer_offsets"]],
        "limits": [
            "1157 serialized definitions include unused/internal rows; they are not 1157 demonstrated playable UI scenarios.",
            "31 vendor definition rows are not 31 known NPCs or 31 demonstrated live shops; separate DLC definitions require a binding audit.",
            "Levels 1..3 are predicate probes; reachability of every level for every definition is not established.",
            "Nonempty unsimplified additional-type expressions are conditional/unknown; no save flags or expressions are executed.",
            "No current cash, inventory, availability, party payout or UI presentation is verified by this offline matrix.",
            "Tavern drink/event data and inquisitor supply crafts show definition-level routes, not current unlocks, stock capacity, event selection or guaranteed batch proceeds.",
            "The profile supports exactly the recorded resource and assembly hashes; another version must be re-profiled and independently validated.",
        ],
    }
    write_json(output / "audit-summary.json", summary)
    write_json(output / "item-routes.json", per_item)
    write_json(output / "vendor-definitions.json", vendors)
    write_json(output / "il-evidence.json", {"assembly_sha256": provenance["assembly_sha256"], "methods": metadata["methods"], "tavern_event_types": event_types})
    return summary


def execute(args, output: Path, game: Path) -> dict:
    raw, metadata, hashes = load_inputs(game, args.schema, args.packages)
    schema = metadata["schema"]
    probes = {}
    for expected, offset in PROFILE["beer_offsets"].items():
        reader = Reader(raw, schema, offset)
        item = reader.value("ItemDefinition")
        if item["id"] != expected:
            raise ValueError(f"Wrong item boundary: {expected} at {offset}")
        probes[expected] = {"start": offset, "end": reader.pos, "product_types": item["product_types"], "product_tier": item["product_tier"]}
    reader = Reader(raw, schema, PROFILE["vendors_offset"])
    vendors = reader.value("System.Collections.Generic.List`1<VendorDefinition>") if "System.Collections.Generic.List`1<VendorDefinition>" in schema else None
    if vendors is None:
        count = reader.scalar("i")
        vendors = [reader.value("VendorDefinition") for _ in range(count)]
    if len(vendors) != PROFILE["vendor_count"] or reader.pos != PROFILE["vendors_end"]:
        raise ValueError(f"Vendor boundary validation failed: {len(vendors)} rows, end {reader.pos}")
    items, item_bounds = find_items(raw, schema)
    resource_hash = hashes["resources_sha256"]
    profile = {**PROFILE, "resources_sha256": resource_hash, "path_id": RESOURCE_PROFILES[resource_hash]}
    provenance = {**hashes, "gamebalance_raw_sha256": hashlib.sha256(raw).hexdigest(), "profile": profile,
                  "items_array": item_bounds, "beer_boundary_probes": probes}
    inquisitor = inquisitor_definitions(raw, schema)
    summary = audit(items, vendors, metadata, output, provenance, inquisitor)
    return summary


def main() -> int:
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game-root", type=Path, required=True)
    parser.add_argument("--schema", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--packages", type=Path)
    args = parser.parse_args()
    output, game = args.output.resolve(), args.game_root.resolve()
    if output.is_relative_to(game):
        parser.error("Output must be outside the installed game")
    output.mkdir(parents=True, exist_ok=True)
    started = datetime.now(timezone.utc).isoformat()
    write_json(output / "run-status.json", {"status": "running", "started_utc": started})
    try:
        summary = execute(args, output, game)
    except Exception as exc:
        write_json(output / "run-status.json", {"status": "failed", "started_utc": started, "error": str(exc)})
        print(f"Audit failed: {exc}", file=sys.stderr)
        return 1
    write_json(output / "run-status.json", {"status": "complete", "started_utc": started,
               "summary_sha256": sha256(output / "audit-summary.json"), "matrix_sha256": sha256(output / "merchant-matrix.jsonl")})
    print(json.dumps({"coverage": summary["coverage"], "additional_type_rules": summary["additional_type_rules"],
                      "tavern_drinks": len(summary["special_routes"]["tavern_constructor_drinks"]),
                      "tavern_event_candidates": summary["special_routes"]["tavern_event_candidates"],
                      "inquisitor_buffet_candidates": summary["special_routes"]["inquisitor_buffet_candidates"], "output": str(output)}, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
