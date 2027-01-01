"""Find new content that was added in one place and forgotten in another, where the game reports no error."""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[1]
ADVANCED, ROOMS = "src/RatLab.Advanced/", "extensions/RatLab.Rooms/"
TASKS, SESSION, FRAME = ADVANCED + "ServiceTask.cs", ADVANCED + "Network/Session.cs", ADVANCED + "Rules/Frame.cs"
HUD, OPTIONS, PLUGIN = ADVANCED + "NativeHud.cs", ADVANCED + "Settings/HostOptions.cs", ADVANCED + "Plugin.cs"
TUNING, SPOTS = ADVANCED + "Rules/Tuning.cs", ADVANCED + "RestaurantMap.cs"
SLIDERS = ADVANCED + "Settings/SkillOptions.cs"
ROUTE, REORDER = ROOMS + "NativeShortcutRoute.cs", ROOMS + "NativeReorder.cs"

# What a player sees when a task is missing from each place.
TASK_PLACES = (
    (TASKS, "bool IsCustom(", "it is never drawn"),
    (TASKS, "int Status(", "its progress never moves"),
    (TASKS, "Component FindNearest(", "the scout gets no marker"),
    (ADVANCED + "ServiceGoals.cs", "bool Tick(", "it can never be completed"),
    (ADVANCED + "TaskBook.cs", "Messages =", "finishing it shows no message of its own"),
    (ADVANCED + "TaskBook.cs", "void Place(", "it shows the wrong room"),
    (ADVANCED + "TaskBook.cs", "string Caption(", "it shows the text of the door task"),
)


def sources():
    return {path.relative_to(ROOT).as_posix(): path.read_text(encoding="utf-8-sig")
            for folder in (ADVANCED, ROOMS) for path in (ROOT / folder).rglob("*.cs")}


def find(files, path, pattern):
    match = re.search(pattern, files[path], re.M | re.S)
    if not match:
        raise ValueError(f"{path}: {pattern} not found. If it was renamed, update eng/test_registration.py")
    return match


def member(files, path, signature):
    """One declaration, up to its semicolon or to the brace that closes it."""
    return find(files, path, rf"^( *)[^\n]*{re.escape(signature)}(?:[^;{{]*;|.*?^\1\}})")[0]


def enum(files, path, name):
    values, value = {}, -1
    body = find(files, path, rf"\benum {name}\b[^{{]*\{{([^}}]*)\}}")[1]
    for entry in body.split(","):
        key, _, number = entry.partition("=")
        value = int(number) if number else value + 1
        values[key.strip()] = value
    return values


def built_in_roles(files):
    """Roles with a class of their own, by name, with the code of the file that registers them."""
    return {name: code for path, code in files.items() if path.startswith((ADVANCED + "Rats/", ADVANCED + "Chefs/"))
            for name in re.findall(r'\[BuiltInRole\]\s+internal static RoleInfo \w+ =>\s*new\("([a-z0-9-]+)"', code)}


def problems(files):
    yield from layouts(files)
    yield from tasks(files)
    yield from roles(files)
    yield from messages(files)
    yield from settings(files)


def layouts(files):
    text = files[ROUTE]
    codes = dict(re.findall(r"(\w+Layout) = (\d+)", text))
    maps = [(int(room), codes.get(layout, layout), title) for room, layout, title in
            re.findall(r'\((\d+), \d+, (\w+), "([\w.-]+)"\)', member(files, ROUTE, "ManualMaps ="))]
    # The first furniture layout is in the menu. The others still move the actual task sites.
    furniture = [(int(room), codes.get(layout, layout), "rooms.furniture-layout") for room, layout in
                 re.findall(r"\((\d+), \d+, (\w+)\)", member(files, ROUTE, "ExtraFurniture ="))]

    # The open kitchen left a wine bottle in mid-air and the gravity hall put ritual circles under furniture.
    # Both layouts were merged before anyone added them to this file. Fixed in db8ca19 and 5659488.
    listed = set(re.findall(r"\d+", " ".join(
        re.findall(r"(?:\bLayout (?:is|==) |没有加点位限制的布局：)([\d、 or]+)", files[SPOTS]))))
    for _, layout, title in maps + furniture:
        if layout not in listed:
            yield (f"{SPOTS}: layout {layout} ({title}) is missing. Walk the task spots in docs/slot-review.md, "
                   "then add it to the conditions there or to the line that lists layouts without one")

    # BepInEx clamps a larger saved number to the limit, so the new map would open the previous last one.
    last, limit = max(maps)[0], find(files, ROUTE, r"\bLastRoom = (\d+)")[1]
    if last != int(limit):
        yield f"{ROUTE}: LastRoom is {limit}, but ManualMaps goes up to {last}"

    # The host file is a mode, not a seventh entry in the random restaurant pool.
    plugin, sync = ROOMS + "RoomsPlugin.cs", ROOMS + "RoomSync.cs"
    for path, required in (
        (plugin, "BepInDependency(Map.Id, Map.Version)"),
        (plugin, "HostDrawing => Variant.Host"),
        (plugin, "selected == Variant.Host ? HostDrawing : Restaurant"),
        (plugin, "IGoalOverride.Active => BranchRound.OwnsStations"),
        (sync, "RoomTemplates.TryHostMap("),
        (sync, "RoomTemplates.TryHostBytes("),
    ):
        if required not in files[path]:
            yield f"{path}: host drawing registration is missing {required}"

    # Without Draw the Tab map shows the original restaurant. Without Reset the changes stay for the next round.
    for path, code in files.items():
        if path.startswith(ROOMS + "Native") and re.search(r"\bconst int Layout =", code):
            name = Path(path).stem
            for step in re.findall(r"\bstatic void (Draw|Reset)\((?:NativeFloorPlan|\))", code):
                if f"{name}.{step}(" not in files[REORDER]:
                    yield f"{REORDER}: {name}.{step} is never called"


def tasks(files):
    for task in re.findall(r"\w+", find(files, TASKS, r"\bAll = ([\w |]+),")[1]):
        for path, place, result in TASK_PLACES:
            if not re.search(rf"\b{task}\b", member(files, path, place)):
                yield f"{path}: {place.strip(' (=')} does not handle ServiceTask.{task}, so {result}"

    # Scene setup, the guest's final frame and the host's teardown share the same cleanup.
    for place in ("void GetAllGoals(", "void Receive(", "void Reset("):
        if "ResetStations();" not in member(files, TASKS, place):
            yield f"{TASKS}: {place.strip('(')} does not call ResetStations"
    # A station that loses the draw also needs to release anything it already prepared.
    for owner in sorted(set(re.findall(r"(\w+)\.(?:TryPrepare|Attach)\(", files[TASKS]))):
        for place in ("void DrawCore(", "void ResetStations("):
            if f"{owner}.Reset()" not in member(files, TASKS, place):
                yield f"{TASKS}: {place.strip('(')} does not call {owner}.Reset"


def roles(files):
    roster = ADVANCED + "Rules/Roster.cs"
    own = built_in_roles(files)
    # An unknown role falls through to empty text on the skill bar. A role with its own class writes its own.
    for kind in ("Job", "ChefStyle"):
        for name in enum(files, roster, kind):
            if name.lower() not in own and not re.search(rf"\b{kind}\.{name}\b", files[HUD]):
                yield f"{HUD}: {kind}.{name} is never mentioned, so its skill bar has no text"

    # Glider's movement remains in the shared physics hook, but its tunables and HUD
    # ownership must come from the registered passive role rather than the legacy sliders.
    glider = own.get("glider")
    if glider:
        for marker in ("Passive = true", "GlideCost", "GlideDescent", "GlideSpeed", "GlideSprint", "WallCost"):
            if marker not in glider:
                yield f"RatLab.Advanced/Rats/Glider.cs: missing {marker} in the registered role"
        if re.search(r"new\(Job\.Glider\s*,", files[ADVANCED + "Rules/JobDraw.cs"]):
            yield f"{ADVANCED}Rules/JobDraw.cs: Glider is still in the legacy Unported list"
        if re.search(r"_rats\[Job\.Glider\]", files[SLIDERS]):
            yield f"{SLIDERS}: Glider still has a duplicate legacy settings page"


def messages(files):
    # With a flag outside All, Session refuses to start the round and every frame. Nobody is told why.
    flags = find(files, FRAME, r"\benum TaskFeatures\b[^}]*")[0]
    known = set(re.findall(r"\w+", flags.partition("All =")[2]))
    for name in re.findall(r"(\w+) = [1-9]", flags):
        if name not in known:
            yield f"{FRAME}: TaskFeatures.All does not include {name}"

    # Clients drop an effect that ValidCast does not accept.
    kinds = enum(files, FRAME, "EffectKind")
    accepted = member(files, SESSION, "bool ValidCast(")
    for name in kinds:
        if not re.search(rf"\bEffectKind\.{name}\b", accepted):
            yield f"{SESSION}: ValidCast does not accept EffectKind.{name}"


def settings(files):
    # A setting that nobody reads can still be changed on the host's page and does nothing.
    for names in re.findall(r"private readonly Option ([^;]+);", files[OPTIONS]):
        for name in names.split(", "):
            if f"{name}.Enabled" not in files[OPTIONS]:
                yield f"{OPTIONS}: {name} is never read"
    for name in re.findall(r"^    public [\w<>.]+ (\w+) =>", files[OPTIONS], re.M):
        if not re.search(rf"_settings\.{name}\b", files[PLUGIN]):
            yield f"{PLUGIN}: HostOptions.{name} is never read"
    read = {name for path, code in files.items() if path not in (TUNING, SLIDERS)
            for name in re.findall(r"\.(\w+)", code)}
    # The fields of a role with its own class stay in the frame until the last role has moved.
    for name in re.findall(r"nameof\(Tuning\.(\w+)\)", files[SLIDERS]):
        if name not in read:
            yield f"{SLIDERS}: {name} has a slider, but no skill reads it"


class Registration(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.files = sources()

    def test_current_content_is_registered_everywhere(self):
        self.assertEqual([], list(problems(self.files)))

    def test_task_cleanup_at_each_exit_and_after_the_draw(self):
        for place, call in (
            ("GetAllGoals", "ResetStations"), ("Receive", "ResetStations"), ("Reset", "ResetStations"),
            ("ResetStations", "RelightTask.Reset"), ("ResetStations", "PaperTask.Reset"),
            ("ResetStations", "FlourTask.Reset"), ("ResetStations", "NapkinTask.Reset"),
            ("DrawCore", "FlourTask.Reset"), ("DrawCore", "NapkinTask.Reset"),
        ):
            with self.subTest(place=place, call=call):
                body = member(self.files, TASKS, f"void {place}(")
                self.assertEqual(1, body.count(call + "();"))
                changed = self.files[TASKS].replace(body, body.replace(call + "();", ""))
                self.assertEqual([f"{TASKS}: void {place} does not call {call}"],
                                 list(tasks({**self.files, TASKS: changed})))

    def test_each_forgotten_step_names_the_file_and_what_is_missing(self):
        book = ADVANCED + "TaskBook.cs"
        for path, old, new, named, missing in (
            (SPOTS, "LongTableMoved => Layout is 2 or 3", "LongTableMoved => Layout is 3", SPOTS, "layout 2"),
            (ROUTE, "DispatchLayout = 11", "DispatchLayout = 111", SPOTS, "layout 111"),
            (ROUTE, "EastLayout = 12", "EastLayout = 112", SPOTS, "layout 112"),
            (SPOTS, "IslandMoved => Layout is 13 or 16", "IslandMoved => Layout is 16", SPOTS, "layout 13"),
            (SPOTS, "EastRamp => Layout is 15 or 16", "EastRamp => Layout is 16", SPOTS, "layout 15"),
            (ROUTE, '(23, 32, 24, "rooms.unfinished-layout")', '(24, 32, 24, "rooms.unfinished-layout")', ROUTE, "LastRoom"),
            (REORDER, "NativeMirrorHall.Reset();", "", REORDER, "NativeMirrorHall.Reset"),
            (ROOMS + "RoomsPlugin.cs", "HostDrawing => Variant.Host", "HostDrawing => Variant.Manual",
             ROOMS + "RoomsPlugin.cs", "host drawing"),
            (ROOMS + "RoomSync.cs", "RoomTemplates.TryHostBytes(", "RoomTemplates.TryHostMap(",
             ROOMS + "RoomSync.cs", "TryHostBytes"),
            (TASKS, "Toilets or Heist or Relight or Paper ||", "Toilets or Heist or Paper ||", TASKS, "ServiceTask.Relight"),
            (book, "Ovens or ServiceTask.Heist => NextRoom", "Ovens => NextRoom", book, "Place"),
            (ADVANCED + "Rules/Roster.cs", "Tarot = 14", "Tarot = 14, Baker = 15", HUD, "Job.Baker"),
            (FRAME, " | FastPoison", "", FRAME, "FastPoison"),
            (FRAME, " | TaskKick", "", FRAME, "TaskKick"),
            (FRAME, " | Paper", "", FRAME, "Paper"),
            (FRAME, "GambleRing = 32\n", "GambleRing = 32, Bell\n", SESSION, "EffectKind.Bell"),
            (SESSION, "EffectKind.WardenHold or EffectKind.FighterStun", "EffectKind.WardenHold", SESSION, "EffectKind.FighterStun"),
            (OPTIONS, "Requested && _traps.Enabled", "Requested", OPTIONS, "_traps"),
            (PLUGIN, "_settings.TrapsEnabled", "true", PLUGIN, "HostOptions.TrapsEnabled"),
            (SLIDERS, "Bind(nameof(Tuning.ChefCd)", "Bind(nameof(Tuning.Unread)", SLIDERS, "Unread"),
        ):
            with self.subTest(file=named, missing=missing):
                self.assertEqual(1, self.files[path].count(old), "the sample no longer matches the source")
                message, = problems({**self.files, path: self.files[path].replace(old, new)})
                self.assertIn(missing, message)
                self.assertTrue(message.startswith(named + ": "), message)


if __name__ == "__main__":
    unittest.main()
