"""Check the saved colony campaign for unreachable guards and premature exits (Python 3.9+)."""

from collections import Counter, defaultdict, deque
import json
from pathlib import Path
import re
import sys


SCENES = ("SubjectHabitat", "ResearchArchive", "StaffQuarters", "SecurityHub", "LogisticsPlant", "FactoryExterior")
# These are gameplay requirements. The runtime integration test also picks the actual dropped cards.
CARRIERS = {("ResearchArchive", "R06-R08"): 2, ("LogisticsPlant", "P02-P04"): 3}
HEADER = re.compile(r"^--- !u!(\d+) &(\d+)(?: stripped)?\s*$", re.M)


def field(record, key, default=""):
    match = re.search(r"^  " + re.escape(key) + r":[ \t]*([^\n]*)", record, re.M)
    return match[1].strip() if match else default


def reference(record, key):
    match = re.search(r"\{fileID: (-?\d+)", field(record, key))
    return int(match[1]) if match else 0


def scan_scene(path):
    text = path.read_text(encoding="utf-8-sig")
    headers = list(HEADER.finditer(text))
    records = {}
    transforms = {}
    scripts = []
    for i, h in enumerate(headers):
        kind, uid = int(h[1]), int(h[2])
        if kind not in (1, 4, 114, 1001):
            continue
        body = text[h.end():headers[i+1].start() if i+1 < len(headers) else len(text)]
        records[uid] = body
        if kind == 4:
            transforms[reference(body, "m_GameObject")] = uid
        if kind == 114:
            name = field(body, "m_EditorClassIdentifier").split("::")[-1]
            if name in ("ColonyWatchBinding", "HabitatPatrolBinding", "ColonySecurityDoor", "ColonyKeycard", "H06OpeningDirector", "ColonyPortal", "ColonySurfaceExit") and field(body, "m_Enabled") == "1":
                scripts.append((name, body))

    def hierarchy(go):
        ancestry = []
        seen = set()
        while go:
            if go in seen:
                raise ValueError(f"{path.name}: cyclic transform hierarchy at {go}")
            seen.add(go)
            node = records[go]
            if field(node, "m_IsActive") == "0":
                return []
            prefab = reference(node, "m_PrefabInstance")
            if prefab:
                overrides = records[prefab]
                source_id = reference(node, "m_CorrespondingSourceObject")
                if re.search(rf"target: \{{fileID: {source_id},[^\n]*\n\s+propertyPath: m_IsActive\s+value: 0\s", overrides):
                    return []
                parent = int(re.search(r"^    m_TransformParent: \{fileID: (\d+)\}", overrides, re.M)[1])
            else:
                ancestry.append(field(node, "m_Name"))
                parent = reference(records[transforms[go]], "m_Father")
            go = reference(records[parent], "m_GameObject") if parent else 0
        return ancestry

    result = {"doors": {}, "guards": [], "starters": [], "openings": [], "portals": [], "exits": []}
    for name, body in scripts:
        chain = hierarchy(reference(body, "m_GameObject"))
        if not chain:
            continue
        room = chain[chain.index("Rooms") - 1].split()[0] if "Rooms" in chain else None
        passage = chain[chain.index("Passages") - 1] if "Passages" in chain else None
        if name == "ColonySecurityDoor":
            station = field(body, "station")
            if station in result["doors"] or station.split("-")[0] != room:
                raise ValueError(f"{path.name}: duplicate/wrong room for door {station} under {chain}")
            result["doors"][station] = int(field(body, "clearance", "0"))
        elif name in ("ColonyWatchBinding", "HabitatPatrolBinding"):
            if not passage:
                raise ValueError(f"{path.name}: actual guard binding outside any passage: {chain}")
            result["guards"].append(passage)
        elif name == "ColonyKeycard" and field(body, "starter") == "1":
            result["starters"].append((room, int(field(body, "level"))))
        elif name == "H06OpeningDirector":
            opening = records.get(reference(body, "opening"), "")
            required = ("insideFeet", "hatch", "corridorPost", "mealGuard", "tray")
            if (field(opening, "m_EditorClassIdentifier").split("::")[-1] != "B5MealOpening"
                    or field(opening, "m_Enabled") != "1"
                    or reference(opening, "m_GameObject") != reference(body, "m_GameObject")
                    or any(reference(opening, key) not in records for key in required)):
                raise ValueError(f"{path.name}: incomplete first-swap opening under {chain}")
            result["openings"].append(room)
        elif name == "ColonyPortal":
            result["portals"].append((passage, field(body, "destination")))
        elif name == "ColonySurfaceExit":
            result["exits"].append(room)
    return result


def validate(plan, saved):
    rooms = {r["id"]: r for r in plan["rooms"]}
    doors = {}
    guards = set()
    starts = []
    for scene, data in saved.items():
        for station, tier in data["doors"].items():
            if station in doors:
                raise ValueError(f"Duplicate built door {station}")
            doors[station] = tier
        for passage in data["guards"]:
            guards.add((scene, passage))
        starts.extend(data["starters"])

    graph = defaultdict(list)
    expected = set()
    portals = defaultdict(list)
    for edge in plan["links"]:
        a, b = edge["a"], edge["b"]
        passage = f"{a}-{b}"
        for src, dst in ((a, b), (b, a)):
            door = f"{src}-{dst}"
            # The only surface-side endpoint, F, is an open section of the factory. Its exit has one underground leaf.
            tier = 0 if src == "F" else doors[door]
            if src != "F":
                expected.add(door)
            graph[src].append((passage, tier))
            graph[passage].append((src, tier))
            if rooms[src]["sector"] != rooms[dst]["sector"]:
                portals[SCENES[rooms[src]["sector"]]].append((passage, SCENES[rooms[dst]["sector"]]))
    errors = []
    if set(doors) != expected:
        errors.append(f"Unexpected saved doors {sorted(set(doors) - expected)}")
    openings = [(scene, room) for scene, data in saved.items() for room in data["openings"]]
    if openings != [("SubjectHabitat", "H06")] or starts:
        errors.append(f"Expected the H06 guard exchange as the only starter: openings={openings}, loose cards={starts}")
    if saved["FactoryExterior"]["exits"] != ["F"]:
        errors.append("FactoryExterior requires one active physical surface exit under F")
    for s in SCENES:
        if Counter(portals[s]) != Counter(saved[s]["portals"]):
            errors.append(f"{s}: physical transfer endpoints do not match level.json")
    invalid = [d for d in doors if not 1 <= doors[d] <= 3]
    if invalid:
        errors.append(f"Unbaked or invalid clearance on {len(invalid)} leaves, including {invalid[:3]}")
    if doors.get("C02-F") != 3:
        errors.append("Final C02-F door must require L3")
    for edge in plan["links"]:
        a, b = edge["a"], edge["b"]
        if "F" not in (a,b) and doors[f"{a}-{b}"] != doors[f"{b}-{a}"]:
            errors.append(f"Asymmetric pair {a}-{b} ({doors[f'{a}-{b}']}/{doors[f'{b}-{a}']})")
    reached = []
    for held in range(4):
        seen = {"H06"}
        todo = deque(seen)
        while todo:
            for neighbor, required in graph[todo.popleft()]:
                if required <= held and neighbor not in seen:
                    seen.add(neighbor)
                    todo.append(neighbor)
        reached.append(seen)
    if reached[0] != {"H06"}:
        errors.append("L0 escapes H06 before taking the opening guard's card")
    for carrier, reward in CARRIERS.items():
        scene, passage = carrier
        if carrier not in guards:
            errors.append(f"MISSING GUARD: no active watch binding under {scene}/Passages/{passage}")
        if passage not in reached[reward-1]:
            a, b = passage.split("-")
            errors.append(f"SELF-LOCK L{reward}: {passage} guard unreachable with L{reward-1}; leaves {a}-{b}=L{doors[f'{a}-{b}']}, {b}-{a}=L{doors[f'{b}-{a}']}")
        if passage in reached[reward-2]:
            errors.append(f"SKIPPED TIER: L{reward} guard in {passage} reachable with L{reward-2}")
    if "C01" in reached[1] or "C02" in reached[2] or "F" in reached[2]:
        errors.append("Premature access to the L2 lobby, L3 command exit, or factory")
    if not {"C01", "W08"} <= reached[2]:
        errors.append("L2 is missing its lobby/staff route")
    if not set(rooms) <= reached[3]:
        errors.append("L3 cannot reach " + ", ".join(sorted(set(rooms)-reached[3])))
    return errors, Counter(doors.values()), [len(set(rooms) & nodes) for nodes in reached], sorted(guards)


def main():
    root = Path(__file__).resolve().parents[3]
    stages = list((root / "Unity").glob("*/Assets/Afrer_Seconds/01.Scenes/Stage"))
    if len(stages) != 1:
        raise ValueError(f"Expected one Colony Stage folder, found {len(stages)}")
    plan = json.loads((Path(__file__).resolve().parents[1] / "level.json").read_text(encoding="utf-8-sig"))
    saved = {scene: scan_scene(stages[0] / f"{scene}.unity") for scene in SCENES}
    errors, counts, room_counts, guards = validate(plan, saved)
    print(f"Saved leaves {dict(sorted(counts.items()))}. Reachable rooms at L0-L3 {room_counts}.")
    print("Active passage guards: " + ", ".join(f"{scene}/{route}" for scene,route in guards))
    for error in errors:
        print("FAIL:", error)
    if errors:
        return 1
    print("PASS: H06 first-swap setup, previous-tier access to both guard passages and L3 access to C02-F.")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (KeyError, ValueError, OSError) as error:
        print(f"FAIL: incomplete or malformed scene/plan: {error}", file=sys.stderr)
        sys.exit(1)

