"""Validate the ability catalogue and embed it in the offline budget page."""
import json
import re
from collections import Counter
from pathlib import Path

HERE = Path(__file__).resolve().parent
MECHANISMS = {"控制", "强制脱手", "信息与误导", "机动与位置", "交互与任务", "资源"}


def require_text(record, fields):
    if not isinstance(record, dict):
        raise ValueError(f"Expected a record with {fields}")
    for field in fields.split():
        if not isinstance(record.get(field), str) or not record[field].strip():
            raise ValueError(f"Missing {field} in {record}")


def check_atom(atom):
    require_text(atom, "op effect source")
    if not re.fullmatch(r"[a-z]+(?:_[a-z]+)*", atom["op"]):
        raise ValueError(f"Invalid operation: {atom['op']}")
    file, _, method = atom["source"].partition("#")
    if not re.fullmatch(r"src/RatLab\.(?:Advanced|API)/(?:Rules/)?\w+\.cs", file) or not method.isidentifier():
        raise ValueError(f"Invalid source: {atom['source']}")
    path = HERE.parent / file
    if not path.is_file():
        raise ValueError(f"Missing C# file: {file}")
    text = path.read_text(encoding="utf-8")
    if not re.search(rf"^\s*(?:private|internal|public) (?:static )?\w+ {method}\(", text, re.M):
        raise ValueError(f"Missing C# method: {atom['source']}")


def validate(roles, ideas):
    for role in roles:
        require_text(role, "id name kind duty")
    if Counter(r["kind"] for r in roles) != {"rat": 10, "style": 5, "tool": 2}:
        raise ValueError("Expected ten jobs, five chef styles and two tools")
    advanced = [i for i in ideas if i.get("status") == "进阶"]
    expected = Counter((i["name"], "rat", i["job"]["group"]) for i in advanced if "job" in i)
    expected.update((i["name"], "style", "主技") for i in advanced if i.get("chefStyle"))
    expected.update((i["name"], "tool", i["chefTool"]) for i in advanced if "chefTool" in i)
    if expected != Counter((r["name"], r["kind"], r["duty"]) for r in roles):
        raise ValueError("Ability roles and duties disagree with ideas.json")
    supports = {r["id"] for r in roles if r["duty"] == "支援"}
    if supports != {"shaman", "medium", "magician", "spring"}:
        raise ValueError("Unexpected support roles in the comparison")
    seen = set()
    frequency = {}
    for role in roles:
        key = role["id"]
        moves = role.get("moves")
        if key in seen or not isinstance(moves, list) or len(moves) != (2 if key == "fighter" else 1):
            raise ValueError(f"Duplicate role or wrong move count: {key}")
        seen.add(key)
        for move in moves:
            require_text(move, "id name intent trigger cost resourceKey counter metric main extra")
            name = move["id"]
            if name in seen or not re.fullmatch(r"[a-z]+\.[a-z]+", name) or not name.startswith(key + "."):
                raise ValueError(f"Duplicate or invalid action ID: {name}")
            seen.add(name)
            resource = {"glider": "self.stamina", "fighter": "self.fighter"}.get(key, f"self.{name}")
            if move["resourceKey"] != resource:
                raise ValueError(f"Expected personal resource {resource} for {name}")
            for field in ("mechanisms", "tags"):
                values = move.get(field)
                if (not isinstance(values, list) or not values or
                        not all(isinstance(v, str) and v.strip() for v in values) or len(set(values)) != len(values)):
                    raise ValueError(f"Invalid or duplicate {field}: {name}")
            atoms = move.get("atoms")
            if not isinstance(atoms, list) or not atoms or not set(move["mechanisms"]) <= MECHANISMS:
                raise ValueError(f"Missing effects or unknown mechanism: {name}")
            for atom in atoms:
                check_atom(atom)
            # One operation can apply at distinct sites, such as eating and finishing a meal.
            if len({(a["op"], a["source"]) for a in atoms}) != len(atoms):
                raise ValueError(f"Duplicate operation and source: {name}")
            budget = move.get("budget")
            if not isinstance(budget, dict) or set(budget) != set("PBAFRC") or any(
                    type(n) is not int or n not in (range(1, 6) if k == "P" else range(3))
                    for k, n in budget.items()):
                raise ValueError(f"Invalid budget: {name}")
            if frequency.setdefault(resource, budget["F"]) != budget["F"]:
                raise ValueError(f"Conflicting frequency for shared timer: {resource}")
    if "fighter" not in seen:
        raise ValueError("Missing fighter in the comparison")


def render_budget(roles, ideas):
    validate(roles, ideas)
    data = json.dumps(roles, ensure_ascii=False, allow_nan=False, separators=(",", ":")).replace("<", r"\u003c")
    template = (HERE / "balance.html").read_text(encoding="utf-8")
    if template.count("__ABILITIES__") != 1:
        raise ValueError("Expected one catalogue placeholder in balance.html")
    return template.replace("__ABILITIES__", data)


if __name__ == "__main__":
    abilities, ideas = (json.loads((HERE / "data" / f"{key}.json").read_text(encoding="utf-8"))
                        for key in ("abilities", "ideas"))
    render_budget(abilities, ideas)
    moves = [m for r in abilities for m in r["moves"]]
    print(f"Validated {len(abilities)} entries, {len(moves)} actions, {sum(len(m['atoms']) for m in moves)} effects.")
