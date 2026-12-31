"""Validate the ability catalogue and embed it in the offline budget page."""
import csv
import json
import math
import re
from collections import Counter
from pathlib import Path

HERE = Path(__file__).resolve().parent
ADVANCED = HERE.parent / "src/RatLab.Advanced"
MECHANISMS = {"控制", "强制脱手", "信息与误导", "机动与位置", "交互与任务", "资源"}
ZERO = {"gate", "process", "pay", "risk", "tell", "rotation"}


def load_json(path):
    """Reject duplicate keys before a group, case or score can silently disappear."""
    def unique(pairs):
        record = {}
        for key, value in pairs:
            if key in record:
                raise ValueError(f"Duplicate key {key!r} in {path}")
            record[key] = value
        return record

    def finite(raw):
        value = float(raw)
        if not math.isfinite(value):
            raise ValueError(f"Non-finite number {raw} in {path}")
        return value

    return json.loads(Path(path).read_text(encoding="utf-8"), object_pairs_hook=unique,
                      parse_constant=finite, parse_float=finite)


def require_text(record, fields):
    if not isinstance(record, dict):
        raise ValueError(f"Expected a record with {fields}")
    for field in fields.split():
        if not isinstance(record.get(field), str) or not record[field].strip():
            raise ValueError(f"Missing {field} in {record}")


def names(values, field, *, empty=False):
    if (not isinstance(values, list) or (not values and not empty) or
            not all(isinstance(v, str) and v.strip() for v in values) or len(set(values)) != len(values)):
        raise ValueError(f"Expected distinct names in {field}")
    return set(values)


def check_effects(effects):
    if not isinstance(effects, dict) or set(effects) != {"reference", "extraLimit", "types"}:
        raise ValueError("Expected reference, extraLimit and types in effects.json")
    reference = effects["reference"]
    if (not isinstance(reference, dict) or set(reference) != {"rat", "style", "ally", "tool"} or
            any(type(n) is not int or n <= 0 for n in reference.values())):
        raise ValueError("Expected positive integer references for rat, style, ally and tool")
    limit = effects["extraLimit"]
    if type(limit) is not int or limit < 0:
        raise ValueError("Invalid secondary effect limit")
    types = effects["types"]
    if not isinstance(types, dict) or not ZERO <= types.keys():
        raise ValueError("Missing non-scoring effect types")
    for key, entry in types.items():
        if not isinstance(key, str) or not re.fullmatch(r"[a-z][a-zA-Z]*", key):
            raise ValueError(f"Invalid effect ID: {key}")
        require_text(entry, "name rule")
        points = entry.get("points")
        if type(points) is not int or points not in ((0,) if key in ZERO else range(1, 6)):
            raise ValueError(f"Invalid points for {key}")
        if key in ZERO:
            if "mechanism" in entry:
                raise ValueError(f"Non-scoring group with a mechanism: {key}")
        else:
            require_text(entry, "mechanism")
            if entry["mechanism"] not in MECHANISMS:
                raise ValueError(f"Unknown mechanism for {key}")
    return types


def check_atom(atom):
    require_text(atom, "op effect source")
    if not re.fullmatch(r"[a-z]+(?:_[a-z]+)*", atom["op"]):
        raise ValueError(f"Invalid operation: {atom['op']}")
    file, _, method = atom["source"].partition("#")
    if not re.fullmatch(r"src/RatLab\.(?:Advanced|API)/(?:(?:Rules|Rats|Chefs|Roles)/)?\w+(?:\.\w+)*\.cs", file) or not method.isidentifier():
        raise ValueError(f"Invalid source: {atom['source']}")
    path = HERE.parent / file
    if not path.is_file():
        raise ValueError(f"Missing C# file: {file}")
    text = path.read_text(encoding="utf-8")
    # The pull step returns a named tuple (sideways motion, turn, forward multiplier).
    result_type = r"(?:\w+|\(\w+ \w+(?:, \w+ \w+)+\))"
    if not re.search(rf"^\s*(?:private|protected|internal|public) (?:static |override )?{result_type} {method}\(", text, re.M):
        raise ValueError(f"Missing C# method: {atom['source']}")


def check_groups(move, types):
    name = move["id"]
    atoms = move.get("atoms")
    groups = move.get("groups")
    if not isinstance(atoms, list) or not atoms or not isinstance(groups, dict) or not groups:
        raise ValueError(f"Missing operations or groups: {name}")
    for atom in atoms:
        check_atom(atom)
    ops = names([a["op"] for a in atoms], f"{name} operations")
    assigned = Counter()
    for key, members in groups.items():
        if key not in types:
            raise ValueError(f"Unknown effect {key} in {name}")
        if key not in ZERO and types[key]["mechanism"] not in move["mechanisms"]:
            raise ValueError(f"Missing mechanism for {key} in {name}")
        assigned.update(names(members, f"{name} group {key}"))
    if assigned != Counter(ops):
        raise ValueError(f"Each operation must belong to one group in {name}: "
                         f"missing {ops - assigned.keys()}, extra or repeated {assigned - Counter(ops)}")
    return groups.keys() - ZERO


def check_cases(move, positive):
    name = move["id"]
    cases = move.get("cases")
    if not isinstance(cases, list) or not cases:
        raise ValueError(f"Missing cases: {name}")
    covered, labels = set(), set()
    for case in cases:
        require_text(case, "name")
        label = case["name"].strip()
        if case.get("noRisk", False) is not False:
            # A missed first strike consumes the base timer but never enables the extra cost.
            missed_ping = name == "listen.ping" and case.get("used") is True
            if (case["noRisk"] is not True or "risk" not in move["groups"] or
                    not (case.get("results") or missed_ping)):
                raise ValueError(f"Invalid exemption from commitment: {name} / {label}")
        if label in labels or set(case) - {"noRisk"} != {"name", "used", "results"}:
            raise ValueError(f"Duplicate or invalid case {label} in {name}")
        labels.add(label)
        results = names(case["results"], f"{name} / {label}", empty=True)
        if type(case["used"]) is not bool or (not case["used"] and results):
            raise ValueError(f"Invalid use or results before activation: {name} / {label}")
        if not results <= positive:
            raise ValueError(f"Unknown or non-scoring results {results - positive} in {name} / {label}")
        # One grab has one outcome, just as one movement step uses one locomotion mode.
        if name == "tarot.draw" and len(results) > 1:
            raise ValueError(f"One draw can resolve only one card: {label}")
        if (len(results & {"free", "drop", "redirect", "shield", "recruit"}) > 1 or
                len(results & {"glide", "climb", "kick"}) > 1):
            raise ValueError(f"Mutually exclusive results in {name} / {label}")
        if name == "puppeteer.mask" and "push" in results and not results & {"redirect", "shield"}:
            raise ValueError(f"Escape boost requires a grabbed stand-in: {name} / {label}")
        if name == "hunter.hunt" and results & {"push", "point"} and "trail" not in results:
            raise ValueError(f"Following and analysis require a trail: {name} / {label}")
        if name == "cloak.hide" and "push" in results and "conceal" not in results:
            raise ValueError(f"Faster movement requires full concealment: {name} / {label}")
        if "root" in results and ("point" not in results or case.get("noRisk")):
            raise ValueError(f"Rooting requires a first hit and a paid second strike: {name} / {label}")
        if name == "scarecrow.double" and results and (
                "decoy" not in results or ("return" in results and case.get("noRisk"))):
            raise ValueError(f"An alarm needs a sentry and a return requires a windup: {name} / {label}")
        if "fall" in results and not results & {"glide", "climb"}:
            raise ValueError(f"Fall-distance reset requires gliding or climbing in {name} / {label}")
        covered.update(results)
    if covered != positive:
        raise ValueError(f"Uncovered results in {name}: {positive - covered}")


def own_roles():
    """Roles with a class of their own, by ID, as the folder and the code. JobDraw lists only the others."""
    return {name: (folder, code) for folder in ("Rats", "Chefs") for path in sorted((ADVANCED / folder).glob("*.cs"))
            for code in (path.read_text(encoding="utf-8"),)
            for name in re.findall(r'\[BuiltInRole\]\s+internal static RoleInfo \w+ =>\s*new\("([a-z0-9-]+)"', code)}


def drawn_roles():
    """The ones dealt at the start. The Mole joins only when the Shepherd recruits a rat, and has no switch."""
    return {name: role for name, role in own_roles().items() if "Recruited = true" not in role[1]}


# Two roles still keep their numbers in Tuning.cs. The keys are the ones their own classes use, so copy that
# names a number reads the same before and after they move.
UNPORTED = {
    "puppeteer": {"cooldown": "PuppetCd", "cost": "PuppetCost", "drain": "PuppetDrainTenths"},
    "medium": {"reserve": "Spirit", "rest": "SpiritRest", "refill": "SpiritRecharge"},
}


def own_numbers(name):
    """The sliders of a role in menu order, by config key, with their defaults in the unit players read."""
    return {key: initial for key, (initial, _, _) in own_ranges(name).items()}


def own_ranges(name):
    """Default, minimum and maximum of each slider, by config key, in the unit players read."""
    roles = own_roles()
    return slider_ranges(name, roles[name][1]) if name in roles else {
        key: tuning_range(field) for key, field in UNPORTED[name].items()}


def slider_ranges(name, code):
    ranges = {}
    for key, args in re.findall(r'\bnew(?: RoleNumber)?\("([a-z0-9-]+)",\s*([^)]*)\)', code):
        # The first argument of RoleInfo is the name of the role itself.
        if key == name:
            continue
        # A limit shared with another rule is a constant of that class, such as DuelState.MaxShots.
        named = {field: int(value if value.isdigit() else source_constant(value))
                 for field, value in re.findall(r"\b(initial|min|max|scale):\s*(\d+|\w+\.\w+)", args)}
        ranges[key] = tuple(named[field] / named.get("scale", 1) for field in ("initial", "min", "max"))
    return ranges


def tuning_range(field):
    """The same three values of a slider that is still a field of Tuning."""
    code = (ADVANCED / "Rules/Tuning.cs").read_text(encoding="utf-8")
    initial = re.search(rf"^\s*{field} = (\d+)", code, re.M)[1]
    limits = re.search(rf"\b{field} = new\((\d+), (\d+)", code).groups()
    return tuple(int(value) / (10 if field.endswith("Tenths") else 1) for value in (initial, *limits))


def source_constant(path):
    """The value of an integer constant written as Class.Name."""
    owner, name = path.split(".")
    code = next(file for file in ADVANCED.rglob(owner + ".cs")).read_text(encoding="utf-8")
    return re.search(rf"\bconst \w+ {name} = (\d+);", code)[1]


def own_words(name):
    """The table of such a role, by key, in Chinese and English."""
    with (ADVANCED / f"Text/{name}.tsv").open(encoding="utf-8-sig", newline="") as stream:
        return {row["key"]: (row["Chinese (Simplified)"], row["English"]) for row in csv.DictReader(stream, delimiter="\t")}


def own_lines(name, code=None):
    """The same table with the default numbers filled in. Keys such as {key} and {Prone} stay."""
    ranges = slider_ranges(name, code or own_roles()[name][1])
    numbers = {key: f"{initial:g}" for key, (initial, _, _) in ranges.items()}
    return {row: tuple(re.sub(r"\{([a-z][a-z0-9-]*)\}", lambda slot: numbers.get(slot[1], slot[0]), line) for line in pair)
            for row, pair in own_words(name).items()}


# What each shared table calls the lines that a role with its own class keeps in its own table.
SHARED = {"roles.tsv": {"": ""}, "intro.tsv": {".use": "", ".tip": ".tip"}, "settings.tsv": {".note": ""}}


def shared_rows(table):
    """The rows the other roles keep in a shared table. A role may do without a tip or a note, see docs/role-api.md."""
    rows = {}
    for name, (folder, code) in own_roles().items():
        words, prefix = own_lines(name, code), ("job." if folder == "Rats" else "style.") + name
        rows.update((prefix + shared, words[name + own]) for own, shared in SHARED.get(table, {}).items() if name + own in words)
    return rows


# The order of abilities.json, so that a role keeps its place on every page when it gets its own class.
ORDER = [role["id"] for role in load_json(HERE / "data/abilities.json")]


def page_order(roles):
    return sorted(roles, key=lambda role: ORDER.index(role.lower()) if role.lower() in ORDER else len(ORDER))


def chef_styles(draw):
    """The draw and the lobby menu use the same list, including styles without sliders."""
    members = re.search(r"\bUnportedStyles\s*=\s*\{([^}]*)\}", draw)
    return page_order((re.findall(r"\bChefStyle\.(\w+)", members[1]) if members else []) +
                      [name.capitalize() for name, (folder, _) in drawn_roles().items() if folder == "Chefs"])


def draw_rules(draw):
    """The fewest rats each role is drawn for and whether several rats can hold it, by ID."""
    rules = {job.lower(): (int(re.search(r"minRats: (\d+)|$", rest)[1] or 1), "repeatable: true" in rest)
             for job, rest in re.findall(r"\bnew\(Job\.(\w+)([^)]*)\)", draw)}
    rules.update((style.lower(), (int(rats), False)) for style, rats in re.findall(r"\(ChefStyle\.(\w+), (\d+)\)", draw))
    rules.update((name, (int(re.search(r"\bMinRats = (\d+)|$", code)[1] or 1), "Repeatable = true" in code))
                 for name, (_, code) in drawn_roles().items())
    return rules


def rat_duties(draw):
    """Keep the menu and budget tied to the draw, including jobs without sliders."""
    jobs = re.findall(r"\bnew\(Job\.(\w+), RoleDuty\.(\w+)", draw)
    jobs += [(name.capitalize(), re.search(r"\bDuty = RoleDuty\.(\w+)", code)[1])
             for name, (folder, code) in drawn_roles().items() if folder == "Rats"]
    duties = dict(jobs)
    if len(duties) != len(jobs) or set(duties.values()) != {"Vanguard", "Ranger", "Support"}:
        raise ValueError("Missing or duplicate rat roles")
    names = {"Vanguard": "先锋", "Ranger": "游侠", "Support": "支援"}
    return {job: names[duties[job]] for job in page_order(duties)}


def validate(roles, ideas, effects=None):
    if effects is None:
        effects = load_json(HERE / "data" / "effects.json")
    types = check_effects(effects)
    if not isinstance(roles, list) or not isinstance(ideas, list):
        raise ValueError("Expected lists of roles and ideas")
    for role in roles:
        require_text(role, "id name kind duty")
    if {r["id"] for r in roles if r["kind"] == "tool"} != {"breath", "cage", "trap", "poison"}:
        raise ValueError("Expected breath, cage, trap and poison as independent chef tools")
    if [(r["id"], r["name"]) for r in roles if r["kind"] == "ally"] != [("mole", "内鬼")]:
        raise ValueError("The recruited mole must be separate from drawable jobs and chef styles")
    expected = Counter()
    for idea in ideas:
        require_text(idea, "status")
        if idea["status"] != "进阶":
            continue
        require_text(idea, "name")
        if "job" in idea:
            require_text(idea["job"], "group")
            if type(idea["job"].get("enabledByDefault", True)) is not bool:
                raise ValueError(f"Invalid job default for {idea['name']}")
            expected[idea["name"], "rat", idea["job"]["group"]] += 1
        if type(idea.get("chefStyle", False)) is not bool:
            raise ValueError(f"Invalid chefStyle for {idea['name']}")
        if idea.get("chefStyle"):
            if type(idea.get("enabledByDefault", True)) is not bool:
                raise ValueError(f"Invalid style default for {idea['name']}")
            expected[idea["name"], "style", "主技"] += 1
        if "chefAlly" in idea:
            if idea["chefAlly"] is not True or any(k in idea for k in ("job", "chefStyle", "chefTool")):
                raise ValueError(f"Invalid recruited identity: {idea['name']}")
            expected[idea["name"], "ally", "策反身份"] += 1
        if "chefTool" in idea:
            require_text(idea, "chefTool")
            expected[idea["name"], "tool", idea["chefTool"]] += 1
    if expected != Counter((r["name"], r["kind"], r["duty"]) for r in roles):
        raise ValueError("Ability roles and duties disagree with ideas.json")
    # Match names to actual IDs. Comparing the two name sets alone misses a swap within a duty.
    draw = (ADVANCED / "Rules/JobDraw.cs").read_text(encoding="utf-8")
    with (ADVANCED / "Text/roles.tsv").open(encoding="utf-8") as stream:
        titles = {r["key"]: r["Chinese (Simplified)"] for r in csv.DictReader(stream, delimiter="\t")}
    titles.update((key, zh) for key, (zh, _) in shared_rows("roles.tsv").items())
    # PanelSettingsScenarios exercises the actual controls. Read their shared roster here.
    duties = {job.lower(): duty for job, duty in rat_duties(draw).items()}
    if duties != {r["id"]: r["duty"] for r in roles if r["kind"] == "rat"}:
        raise ValueError("Rat duties disagree with JobDraw")
    styles = chef_styles(draw)
    if not styles or Counter(s.lower() for s in styles) != Counter(r["id"] for r in roles if r["kind"] == "style"):
        raise ValueError("Missing or duplicate chef styles in JobDraw")
    labels = {key: titles.get("job." + key) for key in duties}
    labels.update((name.lower(), titles.get("style." + name.lower())) for name in styles)
    if titles.get("job.mole") != next((r["name"] for r in roles if r["id"] == "mole"), None):
        raise ValueError("The recruited mole label disagrees with the in-game roster")
    if labels != {r["id"]: r["name"] for r in roles if r["kind"] in {"rat", "style"}}:
        raise ValueError("A roster ID does not match its game label in JobDraw")
    supports = {r["id"] for r in roles if r["duty"] == "支援"}
    if supports != {"shaman", "medium", "magician", "tarot"}:
        raise ValueError("Unexpected support roles in the comparison")
    seen = set()
    referenced = set()
    frequency = {}
    for role in roles:
        key = role["id"]
        moves = role.get("moves")
        expected_moves = 2 if key in {"fighter", "scout", "gunslinger", "shepherd"} else 1
        if key in seen or not isinstance(moves, list) or len(moves) != expected_moves:
            raise ValueError(f"Duplicate role or wrong move count: {key}")
        seen.add(key)
        for move in moves:
            require_text(move, "id name intent trigger cost resourceKey counter metric purpose baseline reason")
            name = move["id"]
            if name in seen or not re.fullmatch(r"[a-z]+\.[a-z]+", name) or not name.startswith(key + "."):
                raise ValueError(f"Duplicate or invalid action ID: {name}")
            seen.add(name)
            resource = "self.stamina" if key == "glider" else f"self.{name}"
            if move["resourceKey"] != resource:
                raise ValueError(f"Expected personal resource {resource} for {name}")
            names(move.get("tags"), f"{name} tags")
            if not names(move.get("mechanisms"), f"{name} mechanisms") <= MECHANISMS:
                raise ValueError(f"Unknown mechanism: {name}")
            positive = check_groups(move, types)
            check_cases(move, positive)
            referenced.update(move["groups"])
            if key == "wildcard":
                if (move.get("delegates") is not True or "budget" in move or positive or
                        "rotation" not in move["groups"] or any(case["used"] for case in move["cases"])):
                    raise ValueError("Wildcard must delegate without a fixed score")
                continue
            if "delegates" in move or "rotation" in move["groups"] or not positive:
                raise ValueError(f"Expected a direct result, not a rotation: {name}")
            budget = move.get("budget")
            if not isinstance(budget, dict) or set(budget) != set("AFRC") or any(
                    type(n) is not int or n not in range(3) for n in budget.values()):
                raise ValueError(f"Invalid budget: {name}")
            if frequency.setdefault(resource, budget["F"]) != budget["F"]:
                raise ValueError(f"Conflicting frequency for shared timer: {resource}")
    if not {"fighter.stamina", "fighter.escape", "scout.scan", "scout.alert",
            "gunslinger.duel", "gunslinger.recall", "shepherd.recruit", "shepherd.jump", "wildcard"} <= seen:
        raise ValueError("Missing a fighter, scout, gunslinger or shepherd action or wildcard in the comparison")
    if types.keys() != referenced:
        raise ValueError(f"Unreferenced effect types: {types.keys() - referenced}")


def script_json(value):
    data = json.dumps(value, ensure_ascii=False, allow_nan=False, separators=(",", ":"))
    # build.py fills in the version after this template has been rendered.
    return data.replace("<", r"\u003c").replace("__VERSION__", r"\u005f_VERSION__")


def render_budget(roles, ideas):
    effects = load_json(HERE / "data" / "effects.json")
    validate(roles, ideas, effects)
    slots = {
        "__ABILITIES__": script_json(roles),
        "__EFFECTS__": script_json(effects),
        "__SCORE_CODE__": (HERE / "score.js").read_text(encoding="utf-8"),
    }
    template = (HERE / "balance.html").read_text(encoding="utf-8")
    for token in slots:
        if template.count(token) != 1:
            raise ValueError(f"Expected one {token} in balance.html")
    # Match the original template only. A token in a catalogue string is literal text.
    return re.sub("|".join(slots), lambda match: slots[match[0]], template)


if __name__ == "__main__":
    abilities, ideas = (load_json(HERE / "data" / f"{key}.json") for key in ("abilities", "ideas"))
    render_budget(abilities, ideas)
    moves = [m for r in abilities for m in r["moves"]]
    print(f"Validated {len(abilities)} entries, {len(moves)} actions, "
          f"{sum(len(m['atoms']) for m in moves)} operations, {sum(len(m['cases']) for m in moves)} cases.")
