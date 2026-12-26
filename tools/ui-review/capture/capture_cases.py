"""Validate optional QA-only state and expand named checkpoints before opening Unity."""
import re


def require(ok, message):
    if not ok:
        raise ValueError(message)


def text(value):
    return isinstance(value, str) and bool(value.strip())


def fields(value, allowed, label):
    require(isinstance(value, dict) and value, f"Expected a non-empty object for {label}")
    unknown = value.keys() - set(allowed.split())
    require(not unknown, f"Unknown {label} fields: {sorted(unknown)}")


def one_target(entry, names):
    targets = entry.keys() & set(names.split())
    require(len(targets) == 1, f"Choose exactly one of {names}")
    return next(iter(targets))


def fixtures(case, with_goal):
    f = case["fixture"]
    fields(f, "inventory storageNames openedStorages markedNpc hudVisible hideGoal crafted", "fixture")
    if "crafted" in f:
        n = f["crafted"]
        limit = case.get("quantity", 10)
        require(with_goal and case["screen"] != "quest-card" and not case.get("questId")
                and case.get("goalMode", "craftMore") == "craftMore" and type(limit) is int
                and type(n) is int and 0 <= n <= limit, "crafted requires a batch and a count within its target")
    if "markedNpc" in f:
        require(text(f["markedNpc"]), "Invalid markedNpc")
    for key in ("hudVisible", "hideGoal"):
        if key in f:
            require(with_goal and isinstance(f[key], bool), f"{key} requires a pinned goal and boolean")
    for key in ("inventory", "storageNames", "openedStorages"):
        if key in f:
            require(isinstance(f[key], list) and f[key], f"{key} must be a non-empty array")
    opened = f.get("openedStorages", [])
    require(all(text(s) and re.fullmatch(r"[1-9][0-9]*", s) for s in opened) and len(set(opened)) == len(opened),
            "openedStorages requires distinct positive ID strings")
    for entry in f.get("inventory", []):
        fields(entry, "item ingredientIndex output count", "inventory")
        target = one_target(entry, "item ingredientIndex output")
        if target != "item":
            require(case["screen"] in ("recipe-craft", "goal-page", "goal-hud") and not case.get("questId"),
                    "ingredientIndex and output require a recipe")
        value = entry[target]
        valid = (target == "item" and text(value) or target == "output" and value is True
                 or target == "ingredientIndex" and type(value) is int and 0 <= value < 2147483647)
        require(valid, f"Invalid {target}")
        require(type(entry.get("count")) is int and 0 <= entry["count"] <= 2147483647, "Invalid inventory count")
    for entry in f.get("storageNames", []):
        fields(entry, "id contains empty name", "storageNames")
        target = one_target(entry, "id contains empty")
        require(entry[target] is True if target == "empty" else text(entry[target]), f"Invalid {target}")
        require(text(entry.get("name")) and len(entry["name"]) <= 48, "Storage name must be 1–48 characters")


def step_valid(step):
    fields(step, "action query npc expect", "step")
    if "expect" in step:
        require(len(step) == 1, "Use a separate step for expect")
        fields(step["expect"], "marked markedNpc query resultNpc", "expect")
        for key, value in step["expect"].items():
            valid = isinstance(value, bool) if key == "marked" else isinstance(value, str) if key == "query" else text(value)
            require(valid, f"Invalid expectation {key}")
        return
    action = step.get("action")
    args = {"clearMark": None, "markNpc": "npc", "inspectNpc": "npc", "searchNpc": "query"}
    require(isinstance(action, str) and action in args, f"Unknown action {action}")
    arg = args[action]
    require(set(step) == ({"action", arg} if arg else {"action"}), f"Invalid fields for {action}")
    if arg:
        require(isinstance(step[arg], str) if arg == "query" else text(step[arg]), f"Invalid {arg}")


def expand_cases(cases):
    """Checkpoints are self-contained replays, including all preceding expectations."""
    require(isinstance(cases, list), "Expected an array of cases")
    for case in cases:
        require(isinstance(case, dict) and all(k in case for k in ("id", "screen", "language", "percent")),
                "Missing case id, screen, language or percent")
        require(isinstance(case["id"], str) and re.fullmatch("[a-z0-9][a-z0-9-]*", case["id"]), "Invalid case id")
        require(text(case["screen"]), "Invalid screen")
        if "steps" not in case:
            yield case
            continue
        if case["screen"] == "recipe-craft":
            require(text(case.get("item")) and not (case.get("hideWindow") or case.get("scroll")),
                    "Mark a source on a visible recipe from the top of the list")
            steps = case["steps"]
            require(isinstance(steps, list) and len(steps) == 1, "Use a separate capture for each source")
            step = steps[0]
            fields(step, "action ingredientIndex sourceIndex", "source button")
            require(step.get("action") == "markSource" and all(type(step.get(k)) is int and 0 <= step[k] < 2147483647
                    for k in ("ingredientIndex", "sourceIndex")), "Invalid material or source index")
            yield case
            continue
        calendar = case["screen"] == "calendar"
        require(calendar or case["screen"] == "npc-search", "steps require npc-search, calendar or recipe-craft")
        if calendar:
            require(not (case.get("hideWindow") or case.get("showHud") or case.get("pinGoal")),
                    "Calendar button steps need a visible empty goals list")
        in_catalog = False
        require(isinstance(case["steps"], list) and case["steps"], "Expected a non-empty steps array")
        actions = []
        for step in case["steps"]:
            if isinstance(step, dict) and "capture" in step:
                require(len(step) == 1 and text(step["capture"]), "Invalid checkpoint")
                checkpoint = dict(case, id=step["capture"], steps=list(actions))
                if not actions:
                    del checkpoint["steps"]
                yield checkpoint
            else:
                if calendar:
                    valid = ("backToNow",) if in_catalog else ("chooseRecipe", "openQuests")
                    require(isinstance(step, dict) and set(step) == {"action"} and step["action"] in valid,
                            "Invalid calendar button sequence")
                    in_catalog = not in_catalog
                else:
                    step_valid(step)
                actions.append(step)
        if "capture" not in case["steps"][-1]:
            yield dict(case, steps=actions)


def validate_errand(case):
    errand = case["agentErrand"]
    fields(errand, "source destination lines outcome reason repeat save bag chests allowCraft allowMine approach interrupt", "agentErrand")
    require(case["screen"] in ("recipe-craft", "stock-items") and
            not (set(case) & {"agentOrder", "agentRecipe", "agentReserve", "agentExpect", "agentStopAfter", "agentStoreBefore",
                              "fixture", "steps", "pinDraft", "pinGoal", "location", "weekday", "phase",
                              "experiment", "buildZone", "hideWindow", "markStation", "scroll", "markStorage"}),
            "Use an unmodified recipe or stock card for the errand")
    source, destination = errand.get("source"), errand.get("destination")
    require(all(type(uid) is int and 0 <= uid <= 9223372036854775807 for uid in (source, destination)) and
            source != destination, "Use distinct source and destination UIDs (0 is the bag)")
    lines = errand.get("lines")
    require(isinstance(lines, list) and 1 <= len(lines) <= 12, "Use 1 to 12 errand lines")
    items = set()
    for line in lines:
        fields(line, "item amount reserve", "errand line")
        item = line.get("item")
        require(text(item) and item not in items, "Use a unique item ID per errand line")
        require(type(line.get("amount")) is int and 1 <= line["amount"] <= 999 and
                type(line.get("reserve")) is int and 0 <= line["reserve"] <= 999, "Invalid errand target or reserve")
        items.add(item)
    require(case.get("item") == lines[0]["item"], "Open the card for the first errand line")
    outcome = errand.get("outcome")
    require(outcome in ("done", "refused", "cancelled") and (outcome != "refused" or text(errand.get("reason"))),
            "Set an errand outcome and give the reason for a refusal")
    require("reason" not in errand or outcome == "refused", "A completed errand has no refusal reason")
    approach = errand.get("approach")
    if approach is not None:
        fields(approach, "kind key uid", "errand approach")
        require(destination == 0 and outcome == "done" and approach.get("kind") in ("npc", "builder") and
                text(approach.get("key")) and type(approach.get("uid")) is int and 0 < approach["uid"] <= 9223372036854775807,
                "A follow-up approach needs a known target key and world UID after collecting")
    require("repeat" not in errand or type(errand["repeat"]) is bool and outcome == "done" and
            (not errand["repeat"] or approach is None), "A zero-movement repeat requires a completed transfer without a follow-up")
    require("save" not in errand or text(errand["save"]) and len(errand["save"]) <= 48,
            "Use a kit name from 1 to 48 characters")
    allow_craft = errand.get("allowCraft", False)
    allow_mine = errand.get("allowMine", False)
    interrupt = errand.get("interrupt")
    require(interrupt in (None, "resume", "cancel") and (outcome == "cancelled") == (interrupt == "cancel") and
            (interrupt is None or outcome in ("done", "cancelled") and destination > 0 and not allow_craft and not allow_mine),
            "Pause and then resume or cancel a delivery before its first transfer")
    require(type(allow_craft) is bool and (not allow_craft or outcome == "done"), "Craft permission requires a completion case")
    require(type(allow_mine) is bool and (not allow_mine or outcome == "done" and not allow_craft),
            "Mining permission requires a completion case with its own audited yield")
    chests = errand.get("chests")
    require(isinstance(chests, dict) and set(chests) == {str(uid) for uid in (source, destination) if uid},
            "Give expected changes for each selected chest UID")
    bag = errand.get("bag")
    require(isinstance(bag, dict) and items <= set(bag) and (allow_craft or items == set(bag)) and
            all(isinstance(balance, dict) and set(balance) == items for balance in chests.values()),
            "Give a signed change for every item and location, including zero")
    balances = [bag, *chests.values()]
    require(all(all(text(key) and type(delta) is int and abs(delta) <= 999 for key, delta in balance.items())
                for balance in balances), "Errand changes must be signed integer counts")
    net = {item: sum(balance[item] for balance in balances) for item in items}
    if allow_craft or allow_mine:
        target = bag if destination == 0 else chests[str(destination)]
        require(any(net.values()) and all(delta >= 0 for delta in net.values()) and any(target[item] > 0 for item in items) and
                all(target[item] >= 0 for item in items) and all(bag[key] < 0 for key in bag.keys() - items),
                "A production errand gives expected products and spent bag inputs")
    else:
        require(not any(net.values()), "A transfer must conserve each item across the bag and selected chests")
    if outcome in ("refused", "cancelled"):
        require(not any(delta for balance in balances for delta in balance.values()),
                "A refusal or cancellation before transfer cannot move stock")
    elif not (allow_craft or allow_mine):
        target = bag if destination == 0 else chests[str(destination)]
        origin = bag if source == 0 else chests[str(source)]
        require((any(target.values()) or approach is not None) and
                all(delta >= 0 and origin[item] == -delta for item, delta in target.items()),
                "A completed errand moves stock from source to destination")


def validate_garden(case):
    garden = case["agentGarden"]
    fields(garden, "destination outcome reason", "agentGarden")
    require(case["screen"] == "recipes-catalog" and not (set(case) & {
        "agentErrand", "agentOrder", "agentRecipe", "agentReserve", "agentExpect", "agentStopAfter", "agentStoreBefore",
        "fixture", "steps", "pinDraft", "pinGoal", "location", "dayOffset", "weekday", "phase", "experiment",
        "buildZone", "hideWindow", "markStation", "scroll", "markStorage"}), "Open the garden from the unmodified recipe catalogue")
    require(type(garden.get("destination")) is int and 0 < garden["destination"] <= 9223372036854775807,
            "Select the garden delivery chest by UID")
    require((garden.get("outcome"), garden.get("reason")) in
            (("done", None), ("refused", "no_ripe_plots"), ("stopped", "missing_seed")), "Unexpected garden outcome or reason")


def validate_state(case):
    fields(case, "id screen language percent title dayOffset weekday quantity location phase item filter questId "
           "storage expandItem npc query expandFinder expandDialogue showHud hideWindow worldLabels pinDraft "
           "markStorage scroll windowWidth windowHeight pinGoal opaqueHud compare goalMode fixture steps buildZone markStation experiment "
           "agentOrder agentRecipe agentReserve agentExpect agentStopAfter agentStoreBefore agentErrand agentGarden", "case")
    screen = case["screen"]
    if "agentGarden" in case:
        validate_garden(case)
    elif "agentErrand" in case:
        validate_errand(case)
    elif any(key.startswith("agent") for key in case):
        require(screen == "recipe-craft" and text(case.get("item")) and text(case.get("agentRecipe"))
                and case.get("agentOrder") in ("preview", "refuse", "prepare", "execute", "resume", "cancel", "reopen")
                and not (set(case) & {"fixture", "steps", "pinDraft", "pinGoal", "location", "weekday", "phase",
                                      "experiment", "buildZone", "hideWindow", "markStation", "scroll"}),
                "Use one unmodified recipe-craft case with a visible Agent order")
        require(type(case.get("agentReserve", 0)) is int and 0 <= case.get("agentReserve", 0) <= 9999,
                "Invalid agentReserve")
        expected = case.get("agentExpect", {})
        require(isinstance(expected, dict) and all(text(k) and type(v) is int and abs(v) <= 2147483647
                for k, v in expected.items()), "agentExpect must map item IDs to signed changes in your bag")
        require(bool(expected) or case["agentOrder"] in ("preview", "refuse"), "Give expected inventory changes")
        if "agentStoreBefore" in case:
            item = case["agentStoreBefore"]
            require(case["agentOrder"] == "execute" and text(item) and item != case["item"]
                    and expected.get(item) == 0 and expected.get(case["item"], 0) > 0,
                    "A chest order must consume the stored input and deliver the requested output")
        if "agentStopAfter" in case:
            require(case["agentOrder"] in ("resume", "cancel") and text(case["agentStopAfter"])
                    and expected.get(case["agentStopAfter"], 0) < 0, "Stop only after an expected input expense")
    if "buildZone" in case:
        require(screen == "recipe-craft" and text(case.get("item")) and text(case["buildZone"])
                and not (case.get("pinDraft") or case.get("markStation")), "Select a building and a zone")
    if case.get("markStation"):
        require(screen == "recipe-craft" and text(case.get("item")), "markStation needs a recipe")
    if "experiment" in case:
        modes = {"launcher": "calendar", "inspect": "native-chest", "pack": "calendar", "workbench": "calendar",
                 "budget-stock": "calendar", "budget-remote": "calendar", "budget-return": "calendar",
                 "budget": "calendar", "budget-ready": "calendar", "budget-hidden": "calendar", "budget-closed": "calendar",
                 "craft-closed": "recipe-uses", "craft-reopen": "recipe-uses",
                 "peat-buildings": "recipe-uses", "peat-history": "recipe-uses",
                 "focus-day": "calendar", "focus-map": "calendar",
                 "focus-catalog": "recipes-catalog",
                 "focus-pin": "recipes-catalog", "focus-release": "recipes-catalog",
                 "focus": "recipes-catalog", "focus-pad": "recipes-catalog", "select": "recipes-catalog",
                 "return-list": "recipes-catalog", "focus-menu": "calendar",
                 "return": "recipes-catalog", "pack-sale": "calendar", "trade": "calendar", "retarget": "calendar", "scale": "calendar", "report": "calendar", "about": "calendar"}
        name = case["experiment"]
        require(text(name) and modes.get(name) == screen and "steps" not in case, "Invalid experiment or screen")
        if name in ("inspect", "pack", "pack-sale", "retarget"):
            require(text(case.get("item")), "Native stack requires an item")
        if name == "workbench":
            require(text(case.get("storage")), "Workbench requires a station")
    for field in ("pinGoal", "opaqueHud", "markStation"):
        if field in case:
            require(isinstance(case[field], bool), f"Expected boolean for {field}")
    if case.get("pinGoal"):
        require(screen in ("calendar", "npc-search", "quest-card"), "pinGoal requires calendar, npc-search or quest-card")
    goal = (screen in ("goal-page", "goal-hud") or case.get("pinGoal")
            or case.get("showHud") and screen in ("calendar", "npc-search"))
    if case.get("pinDraft") and "quantity" in case:
        require(type(case["quantity"]) is int and 1 <= case["quantity"] <= 9999, "Draft quantity must be 1–9999")
    if "phase" in case:
        require(text(case["phase"]), "Expected a phase name")
    if "goalMode" in case:
        require((case.get("pinDraft") or case.get("agentOrder") or goal) and not case.get("questId") and screen != "quest-card"
                and case["goalMode"] in ("have", "craftMore"), "Invalid goalMode or missing recipe goal")
    if "fixture" in case:
        fixtures(case, goal)
    if "compare" in case:
        require(case["compare"] in ("window", "hud", "screen", "launcher", "tooltip"), "Invalid compare area")
        if case["compare"] in ("launcher", "tooltip"):
            mode = "launcher" if case["compare"] == "launcher" else "pack-sale"
            require(case.get("hideWindow") and case.get("experiment") == mode, "Shortcut capture needs a hidden notebook and matching experiment")
    hidden = case.get("hideWindow") or screen in ("goal-hud", "native-map", "native-chest", "world-crop", "world-f7")
    require(not (hidden and case.get("compare") == "window"), "Requested a hidden notebook")
    if case.get("opaqueHud") or case.get("compare") == "hud" or screen == "goal-hud":
        f = case.get("fixture", {})
        require(goal and f.get("hudVisible", case.get("showHud") or screen == "goal-hud")
                and not f.get("hideGoal"), "HUD capture requires a visible goal")
    for key in ("scroll", "windowWidth", "windowHeight"):
        if key in case:
            n = case[key]
            require(type(n) in (float, int) and 0 <= n < 1e9 and (key == "scroll" or n > 0),
                    f"Invalid {key}")
