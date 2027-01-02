"""Bilingual offline role cards using the game's draw, opening prompts and default controls."""
import csv
from html import escape
import re

from brand import reject_spare_art, role_art, role_mark, switch_defaults
from budget import ADVANCED, HERE, chef_styles, own_lines, own_numbers, rat_duties, shared_rows


def translations(file, project=ADVANCED):
    result = {}
    with (project / "Text" / file).open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream, delimiter="\t"):
            key = row["key"]
            pair = row["Chinese (Simplified)"], row["English"]
            if not key or key in result or not all(pair):
                raise ValueError(f"Missing or duplicate translation in {file}: {key}")
            result[key] = pair
    if project == ADVANCED:
        rows = shared_rows(file)
        if repeated := rows.keys() & result.keys():
            raise ValueError(f"Rows of roles with their own table are still in {file}: {sorted(repeated)}")
        result.update(rows)
    return result


def skill_key(role):
    """The input behind {key}, as in RoleSheet.InputOf."""
    return "Sprint" if role.startswith("style.") else "Taunt"


def prompts():
    """The opening lines of every role, with each key as the name of its input. RoleIntro fills the rows left in intro.tsv by position."""
    inputs = {"job.none": ("ShowTodo", "Interact_Use"), "job.none.tip": ("Taunt",), "style.none": ("Interact_Use",)}

    def named(key, line):
        order = inputs.get(key, (skill_key(key),))
        return re.sub(r"\{(\d)\}", lambda slot: "{%s}" % order[int(slot[1])], line).replace("{key}", "{%s}" % skill_key(key))

    return {key: tuple(named(key, line) for line in pair) for key, pair in translations("intro.tsv").items()}


def load_roster():
    """The settings index and the role cards follow the same draw order."""
    draw = (ADVANCED / "Rules/JobDraw.cs").read_text(encoding="utf-8")
    return rat_duties(draw), chef_styles(draw), translations("roles.tsv")


def bindings(entries):
    """The first sentence in the input catalog gives both default bindings, as (keyboard, gamepad) in each language."""
    inputs = {row["id"]: row["detail"] for row in entries}
    en = {"空格": "Space", "左 Shift": "Left Shift", "鼠标左键": "Left click", "鼠标右键": "Right click",
          "方向键右": "D-pad Right"}
    controls = {}
    for action in ("Sprint", "Jump", "Prone", "Taunt", "ShowTodo",
                   "Interact_Use", "Interact_Use_2", "Interact_LMB", "Interact_RMB"):
        first = inputs[action].split("。", 1)[0]
        match = re.match(r"(?:对局中)?(?:按住)?\s*(.+?)\s*或(?:手柄(?:右扳机)?|按下左摇杆)\s*(\S+)", first)
        if not match:
            raise ValueError(f"Missing default bindings for {action}: {first}")
        kb, pad = match[1], match[2].replace("／", " / ")
        controls[action] = tuple((mapping.get(kb, kb), mapping.get(pad, pad)) for mapping in ({}, en))
    return controls


def keycaps(entries):
    """Both devices in one key. The page shows the half the reader picked."""
    return {action: tuple(f'<kbd><span class="key">{escape(kb)}</span><span class="pad">{escape(pad)}</span></kbd>'
                          for kb, pad in pair) for action, pair in bindings(entries).items()}


def text(pair, *args, **names):
    """Escape the copy before inserting bilingual keycaps or numeric values, by position or by name."""
    def render(i, line):
        def replace(token):
            value = args[int(token[1])] if token[1].isdigit() else names[token[1]]
            return value[i] if isinstance(value, tuple) else f"{value:g}"

        return re.sub(r"\{([\w-]+)(?::0\.#)?\}", replace, escape(line))

    zh, en = pair
    return f'<span lang="zh-CN" class="zh">{render(0, zh)}</span><span lang="en" class="en">{render(1, en)}</span>'


def source_value(file, pattern):
    match = re.search(pattern, (ADVANCED / file).read_text(encoding="utf-8"))
    if not match:
        raise ValueError(f"Missing role card source in {file}: {pattern}")
    return match[1]


def trap_poison_seconds():
    return int(source_value("Rules/TrapPoison.cs", r"\bDefaultSeconds\s*=\s*(\d+)"))


def escape_luck():
    """One winning draw per completed ordinary tug or full hold in the cage."""
    def chance(name):
        return 100 / int(source_value("Rules/EscapeLuck.cs", rf"\b{name}Tickets\s*=\s*(\d+);"))

    return {"tugChance": chance("Hand"), "slipChance": chance("Cage"),
            "slipSeconds": float(source_value("CageSlip.cs", r"\bSeconds\s*=\s*([\d.]+)f;"))}


def escape_prompts():
    hud, events = translations("hud.tsv"), translations("events.tsv")
    return {"cage.slip": hud["cage.slip"], "cage.slipping": tuple(line.format(1) for line in hud["cage.slipping"]),
            "escape.self": events["escape.self"], "slip.self": events["slip.self"]}


def gambler_miss_divisor():
    return int(source_value("Chefs/Gambler.cs", r"\bMissDivisor\s*=\s*(\d+);"))


def mole_report_cost():
    return float(source_value("Shepherd.cs", r"\bReportCost\s*=\s*([.\d]+)f;")) * 100


def rat_contact_distance():
    # InteractionReach.ContactDistance uses both live bounds. The guide shows two stock rats.
    stock_radius = .10  # Build 27255890, measured in metres. See AimRulesTests.Body.
    gap = float(source_value("InteractionReach.cs", r"\bContactGap\s*=\s*([.\d]+)f"))
    return 2 * stock_radius + gap


def tuning_defaults():
    """The numbers every chef shares. Every role's own numbers come from own_numbers."""
    block = source_value("Rules/Tuning.cs", r"Tuning Defaults => new\(\)\s*\{([^}]+)\}")
    return {key: int(value) for key, value in re.findall(r"(\w+)\s*=\s*(\d+)", block)}


def chef_presets(values):
    source = (ADVANCED / "Rules/ChefCooldown.cs").read_text(encoding="utf-8")
    constants = {key: int(n) for key, n in re.findall(
        r"\b(SmallRats|LargeRats|ScaleStep|ScaleDenominator)\s*=\s*(\d+)", source)}
    small, large = constants["SmallRats"], constants["LargeRats"]
    step, denominator = constants["ScaleStep"], constants["ScaleDenominator"]
    base = values["ChefCd"]
    floor = (base * (denominator - (large - small) * step) + denominator // 2) // denominator
    return [(small, base), (large, floor)]


def chef_times(presets, base=None):
    (start, shared), (end, _) = presets[0], presets[-1]
    if base is None:
        base = shared
    if end <= start:
        raise ValueError("Expected increasing starting rat counts")
    source = (ADVANCED / "Rules/ChefCooldown.cs").read_text(encoding="utf-8")
    constants = {key: int(n) for key, n in re.findall(
        r"\b(ScaleStep|ScaleDenominator)\s*=\s*(\d+)", source)}
    step, denominator = constants["ScaleStep"], constants["ScaleDenominator"]
    return [(base * (denominator - i * step) + denominator // 2) // denominator for i in range(end - start + 1)]


def row(heading, value):
    return f"<dt>{text(heading)}</dt><dd>{value}</dd>" if value else ""


ORDINARY_TUG = ("两下算一次拉扯，能把厨师拽偏。联机开「职业对抗」时，每次普通拉扯有 {tugChance}% 的机会让厨师手滑。落地就能再被抓。",
                "Each pair of taps tugs the chef off course. In online matches with roles enabled, each ordinary tug has a {tugChance}% chance "
                "to free you. The chef can grab you again immediately.")
CAGE_SLIP = ("联机开「职业对抗」时，等笼门关好，移开准星，按住 {Interact_Use}，每满 {slipSeconds} 秒试一次，每次成功率 {slipChance}%。"
             "中央读条显示第几次，松手后重按从头算。只有你能出去，笼门不开。",
             "In online matches with roles enabled, wait for the cage to shut, look away from other interactions and hold {Interact_Use} "
             "for a {slipChance}% chance every {slipSeconds}s. The progress bar shows the attempt number. Releasing the button resets it. "
             "Only you get out. The door stays shut.")


def render_basics(inputs, keys):
    """Rules every rat or chef meets, whatever their role. The game's own notes supply most of the copy."""
    rules, hud = translations("settings.tsv"), translations("hud.tsv")
    luck = escape_luck()
    values, defaults = tuning_defaults(), switch_defaults()
    defaults["PoisonTraps"] = defaults["Traps"] and defaults["PoisonTraps"]
    treatment = float(source_value("TrapSnare.cs", r"\bTreatSeconds\s*=\s*([\d.]+)f"))
    presets = chef_presets(values)
    times = list(map(str, chef_times(presets)))
    circle = next(entry["detail"] for entry in inputs if entry["id"] == "ReviveGhostRatServerRpc")
    candles, revivals = (int(re.search(pattern, circle)[1]) for pattern in (r"(\d+) 支蜡烛", r"初始可用 (\d+) 次"))
    use, second, place = keys["Interact_Use"], keys["Interact_Use_2"], keys["Interact_RMB"]

    def option(key, title, body):
        """A rule that starts off says so. The default comes from the option list."""
        note = "" if defaults[key] else text(("房主开启后生效。", "Only when the host turns it on. "))
        return row(title, note + body)

    rats = (
        row(("被抱时", "Held"), text(joined(hud["struggle.tug"], ORDINARY_TUG,
            ("格斗家能用技能挣脱，魔术师优先换位。", "Brawlers can use Escape. Magicians swap first if they can.")), keys["Taunt"], **luck)),
        option("Traps", ("鼠夹", "Traps"), text(rules["map.traps"]) + text(
            ("空手按住 {0} 帮队友拆夹。拆完仍要治伤。",
             " With empty hands, hold {0} to free a teammate. They still need treatment."), use)),
        option("Traps", ("受伤", "Injuries"), text(rules["map.heal"]) + text(
            ("先放下物品。普通伤可站稳按住 {0} 自疗。给队友治伤时对准它按住 {1}。拆夹和治疗时，进绿区点按提示键。失误只会让伤鼠痛叫。",
             " Put items down first. For ordinary injuries, stand still and hold {0} to heal yourself. To treat a teammate, aim at them and hold {1}. "
             "When freeing or healing a rat, tap the prompted key in the green zone. A miss only makes the injured rat squeak."),
            second, use)),
        option("PoisonTraps", ("药夹中毒", "Trap poison"), text(
            ("踩中粉色药夹后不能自己包扎。中夹时开始倒计时，默认 {2} 秒。被带去猜碗、决斗或放逐时暂停，再中毒不重置。"
             "脱夹后让队友空手按住 {0} 治疗 {1} 秒。倒计时归零前没治好就会死。",
             "A pink trap starts a {2}s timer when it catches you. It pauses during Three Bowls, duels and exile trials. Another trap won't reset it. "
             "You can't heal yourself. Once you're free, an empty-handed teammate must hold {0} for {1}s. "
             "If the timer hits zero before you're cured, you die."),
            use, treatment, trap_poison_seconds())),
        option("CageCheck", ("开笼", "Cage door"), text(rules["map.cage-check"])),
        option("CageHunger", ("进笼后", "Caged"), text(rules["chef.cage-hunger"])),
        row(hud["cage.slip"], text(CAGE_SLIP, Interact_Use=use, **luck)),
        row(("法阵复活", "Revive circle"), text(
            ("叼打火机按 {0} 点亮 {1} 支蜡烛，幽灵到法阵按 {2} 复活。全队共享 {3} 次。",
             "Carry the lighter and press {0} to light all {1} candles. A ghost then presses {2} at the circle to revive. "
             "The team shares {3} uses."), second, candles, use, revivals)),
    )
    chefs = (
        row(("主技能冷却", "Skill cooldown"), text(
            ("开局 {0}～{1} 只鼠时，依次为 {2} 秒。更少按 {0} 只算，更多按 {1} 只算。隐行者、赌徒和内鬼另算。牧羊人策反无冷却。",
             "For {0}–{1} starting rats, the cooldowns are {2} seconds, respectively. Use the first value below {0} and the last above {1}. "
             "Phantom and Gambler have their own cooldowns. Mole pings use a separate timer. Recruiting has no cooldown."),
            presets[0][0], presets[-1][0], ("、".join(times), ", ".join(times)))),
        option("QuickCarry", ("抱鼠", "Carrying"), text(rules["chef.carry"])),
        option("Traps", ("放夹", "Placing traps"), text(
            ("拿着鼠夹按 {0} 放置。对准触发过的空夹按 {0} 复位，抱着鼠也行。",
             "Press {0} to place a trap. Aim at a sprung, empty trap and press {0} to reset it, even while carrying a rat."), place)),
        option("MoveEmptyCage", ("搬空笼", rules["host.cage"][1]), text(
            ("空手对准关好的空笼，长按 {0}。冷却 {1} 秒。", "Aim empty-handed at a closed, empty cage and hold {0}. Cooldown lasts {1}s."),
            use, values["CageCd"])),
        option("PoisonAlarm", rules["host.poison-alarm"], text(rules["map.poison-alarm"])),
        row(("下毒", "Poisoning"), text(
            ("拿着鼠药对准食物，长按 {0}。", "Aim rat poison at food and hold {0}. "), keys["Interact_LMB"]) +
            text(rules["host.fast-poison"]) + text((" · ", " · ")) + text(rules["map.fast-poison"])),
        option("PoisonTraps", rules["host.poison-traps"], text(
            ("拿着鼠药对准地上的夹子，长按 {0} 抹药。夹子变成粉色，下次触发就会耗掉这剂药。",
             "Aim the poison bottle at a trap on the ground and hold {0}. The trap turns pink. The next trigger uses up the dose."),
            keys["Interact_LMB"])),
    )
    return "".join(f'''
<div class="{side}" role="group" aria-labelledby="basics-{side}">
 <h2 id="basics-{side}">{text(title)}</h2>
 <dl>{"".join(rows)}</dl>
</div>''' for side, title, rows in (("rats", ("老鼠", "Rats"), rats), ("chefs", ("厨师", "Chefs"), chefs)))


def joined(*pairs):
    """Prompts may end without a full stop. Add it where another sentence follows."""
    def follow(lines, stop, space):
        return space.join([*(line.removesuffix(stop) + stop for line in lines[:-1]), lines[-1]])

    zh, en = zip(*pairs)
    return follow(zh, "。", ""), follow(en, ".", " ")


def rat_facts(roles):
    """What each rat can do while caged and while held, then what its own lines leave out."""
    tug = tuple(line.replace("{0}", "{Taunt}") for line in translations("hud.tsv")["struggle.tug"])
    magician = own_lines("magician")
    caged = {
        "job.none": joined(("喊队友来开笼。", "Call a teammate to open the cage."), CAGE_SLIP),
        "job.wildcard": ("当前抽到{Medium}、{Magician}或{Tarot}时才可用技能。", "Only if your current draw is {Medium}, {Magician} or {Tarot}."),
        "job.medium": ("能离体，归位后还在笼里。", "You can leave your body, but you return inside the cage."),
        "job.magician": magician["magician.caged"],
        "job.tarot": ("仍可抽牌。先松开交互键，移开准星就能给自己抽。",
                      "You can still draw. Release Use and look away from allies to draw for yourself."),
        "job.mole": ("出笼恢复自由行动后才能报点。", "Get out of the cage and move freely before pinging."),
    }
    held = {
        "job.none": (tug, ORDINARY_TUG),
        "job.fighter": (tug, ("挣脱冷却中，或厨师还在 {immune} 秒免疫期内，按键算普通拉扯，不累计挣脱次数。",
                              "During Escape’s cooldown or the chef’s {immune}s immunity, ordinary tugs don’t count toward Escape.")),
        "job.wildcard": (("按当前鼠职的提示换位或挣扎。", "Follow your current skill's prompt to swap or struggle."),),
        "job.medium": (tug, ("不能离体。", "You can't leave your body.")),
        "job.magician": (magician["magician.held"], ("换不了时，连按两次挣扎。", "If you can't swap, tap twice to struggle.")),
    }
    more = {
        "job.trickster": ("在空地上试着左转。算上你，圈里 3 只左转、3 只右转，左右交替。假碗也一样。",
                          "Try turning left in the open. Including you, 3 rats turn left and 3 turn right, alternating around the ring. "
                          "Bowls follow the same pattern."),
        "job.puppeteer": ("饱食度须高于 {cost}%。披物时再按技能键，原物落在脚边。"
                          "贴近活队友或鼠尸，对准无遮挡的鼠身。两鼠中心相距不超过 {reach} 米。目标失效就取消，不会改选别的鼠。",
                          "Start with over {cost}% Fullness. Press again to drop the item at your feet. "
                          "For a stand-in, aim directly at a teammate or rat corpse in clear sight. Your centers must be no more than {reach} m apart. "
                          "If the target becomes invalid, the disguise fails without picking another rat."),
        "job.wildcard": ("点当前抽到的鼠职查按法。抽空时先做任务或救队友。",
                         "Pick the role you've drawn to see its controls. Blank draw? Do tasks or free a teammate."),
        "job.medium": ("先用法阵或被天使复活过，就不能再借尸还魂。", "A revival at the circle or by The Angel uses up this second life."),
        "job.shaman": ("落雷不治伤、不解毒。决斗中的厨师不受影响。",
                       "Lightning doesn't heal injuries, cure poison or affect a chef in a duel."),
        "job.magician": ("双方叼的东西都会留在各自出发点。", "Both rats drop their items where they started."),
        "job.tarot": ("两鼠中心相距不超过 {reach} 米时，对准无遮挡的队友鼠身，确认名字再替他抽。离得更远就给自己抽。",
                      "Aim at a teammate’s body in plain sight and check their name. Your centers must be no more than {reach} m apart. "
                      "If they’re farther away, you draw for yourself."),
        "job.mole": ("饱食度至少 {reportCost}% 才能报点。每次立即扣 {reportCost} 个百分点，报空也一样。报点冷却默认 {reportCd} 秒，按开局鼠数缩短。"
                     "红眼持续时间和传送时限相同，默认 {eyeTime} 秒。其他鼠能看见红眼，看不到标记。"
                     "进食只恢复饱食度，不缩短报点冷却。死亡和复活都不重置冷却。换人前复活仍是内鬼。"
                     "你看不到任务清单、进度和任务高亮，仍能看到公共消息和地图。"
                     "你照常会饿。塔罗、换位和替身都对你生效。",
                     "You need at least {reportCost}% Fullness. Each ping immediately costs {reportCost} percentage points, even if you only mark yourself. "
                     "Your eyes stay red for the full teleport window, {eyeTime}s by default. Other rats can see your eyes but not the marks. "
                     "Ping cooldown starts at {reportCd}s and scales with the starting rat count. Eating restores Fullness without shortening the cooldown. "
                     "Death and revival keep the timer running. Revive before replacement to stay the Mole. "
                     "The task list, progress and highlights are hidden. You can still see public messages and the map. "
                     "You still get hungry. Cards, swaps and stand-ins still affect you."),
    }
    skills_off = "技能停用，喊队友来开笼。", "Skills are off. Call a teammate to open the cage."
    return {role: ([(("进笼后", "Caged"), caged.get(role, skills_off)), (("被抱时", "Held"), *held.get(role, (tug,)))],
                   [more[role]] if role in more else []) for role in roles}


def chef_facts():
    """The hints a chef sees during the round, and what no line of that style says."""
    def hint(key):
        return own_lines(key.split(".")[0])[key]

    return {
        "style.listen": [(("再敲时", "Second strike"), hint("listen.follow"))],
        "style.scarecrow": [(("折返时", "Returning"), (
            "只有仍被扣留的鼠会直接交到你手里。", "The rat ends up in your arms only if the robot still holds it."))],
        "style.cloak": [(("抓鼠时", "Grab"), hint("cloak.exit-hint"))],
        "style.shepherd": [
            (("策反时", "Recruiting"), hint("shepherd.ally"), (
                "换人后旧报点失效。", "Replacing your Mole clears old pings.")),
            (("传送时", "Teleport"), hint("shepherd.window"), (
                "内鬼没看到鼠时会报自己的位置。两种报点的提示相同，落地不再扣饱食度。",
                "If your Mole sees no rats, they ping their own position. Both pings give the same prompt. Landing costs no extra Fullness."))],
        "style.hunter": [(("分析时", "Tracks"), hint("hunter.free"), (
            "抓鼠和拾取优先。第一次立即报，之后每 {interval} 秒报一次。",
            "Grabs and pickups take priority. The first ping is instant, then one follows every {interval}s."))],
        "style.gunslinger": [
            (("决斗时", "In the duel"), ("{time} 秒内有 {shots} 发决斗弹，落败眩晕 {stun} 秒。",
                                      "You get {shots} duel shots in {time}s. Losing stuns you for {stun}s.")),
            (("召回时", "Recall"), hint("gunslinger.recall"))],
        "style.exile": [
            (("闯关时", "In the trial"), ("限时 {time} 秒，鼠每次失误扣 {cost}% 饱食度。",
                                      "The rat has {time}s and loses {cost}% Fullness per mistake.")),
            (("回场时", "On return"), ("鼠通关时，只有你收到回场提示。取消不提示。",
                                   "If the rat wins, only you get a return notice. A cancelled trial gives no notice."))],
        "style.gambler": [
            (("选鼠时", "Selection"), ("圈留在原地。双方都没在读条，鼠在笼外、清醒且无遮挡才可能被选中。只预览不进冷却，进厨房才开始完整冷却。",
                                     "The ring stays where you cast it. Neither player can be mid-interaction. Only awake rats in the open outside the cage qualify. "
                                     "Previewing is free. The full cooldown starts when you enter the kitchen.")),
            (("圈内提示", "Warning"), ("只有圈内能被抽中的鼠会看到「!」并听到提示音。出圈后「!」消失，一圈只响一次。",
                                     "Only eligible rats inside the ring see “!” and hear a warning. The “!” disappears when they leave. The sound plays once per ring.")),
            (("猜碗时", "Three Bowls"), (
                "鼠的视野更宽，左、中、右按厨师视角标注。可用语音骗厨师，移动会带动碗。",
                "The rat gets a wider view. Left, middle and right are shown from the chef's perspective. Rats can bluff, but moving shifts the bowl."))],
    }


def render_roles(inputs, roster):
    duties, styles, names = roster
    lines, notes = prompts(), translations("settings.tsv")
    duty_names = {pair[0]: pair for key, pair in names.items() if key.startswith("duty.")}
    rats = {"job." + job.lower(): duty_names[duty] for job, duty in duties.items()}
    rats["job.none"] = names["duty.rat"]
    zh, en = names["style.shepherd"]
    rats["job.mole"] = (f"{zh}策反后", f"Recruited by {en}")
    chefs = {"style." + style.lower(): names["job.chef"] for style in styles}
    reject_spare_art([*rats, *chefs])

    rules = source_value("Rules/SkillRules.cs", r"CanUseInCage\([^)]*\)\s*=>\s*([^;]+);")
    cage = re.findall(r"Job\.(\w+)", rules)
    if set(cage) != {"Medium", "Magician", "Tarot"}:
        raise ValueError("Update the caged role instructions to match CanUseInCage")
    keys = keycaps(inputs)
    shepherd = own_numbers("shepherd")
    facts = {**keys, **escape_luck(), **{job: tuple(map(escape, names["job." + job.lower()])) for job in cage},
             "reportCost": mole_report_cost(), "reportCd": shepherd["report-cd"], "eyeTime": shepherd["swap"],
             "reach": rat_contact_distance(),
             "immune": float(source_value("Rules/Balance.cs", r"EscapeImmunitySeconds\s*=\s*([.\d]+)f;"))}

    by_rat, by_style = rat_facts(rats), chef_facts()

    def one(role, duty, first):
        group, short = role.split(".")
        numbers = {} if role == "job.none" else own_numbers(short)
        slots = {**facts, **numbers, "key": keys[skill_key(role)]}
        rows, more = by_rat[role] if group == "job" else (by_style[role], [])
        if "cooldown" in numbers:
            rows.append((("冷却", "Cooldown"), ("{cooldown} 秒", "{cooldown}s")))
        # A role may do without a tip or a note. The tip of an ordinary rat repeats the rows.
        remarks = [table[key] for table, key in ((lines, role + ".tip"), (notes, role)) if key in table and key != "job.none.tip"]
        note = "".join(f'<p class="tip">{text(line, **slots)}</p>' for line in (*remarks, *more))
        # Chefs pick from three styles by this line.
        card = f'\n <p>{text(own_lines(short)[short + ".card"])}</p>' if group == "style" else ""
        title = text(names[role])
        if role == "job.tarot":
            deck = translations("tarot.tsv")
            def face(key, title):
                # In the game each player has a line of their own. Join the lines and use role descriptions here.
                card = key.removesuffix(".name")
                parts = [deck[card + ".effect"]]
                if card not in ("wheelup", "wheeldown", "fool"):
                    link = {"lovers": "partner.and", "magician": "partner.and", "star": "partner.beside"}.get(card)
                    if link:
                        partner = ("另一只鼠", "another rat")
                        parts.insert(0, tuple(line.format(name) for line, name in zip(deck[link], partner)))
                    parts.insert(0, ("被复活的队友", "The teammate") if card == "angel" else ("受牌鼠", "The recipient"))
                chinese, english = zip(*parts)
                effect = text(("".join(chinese).replace(" ", ""), " ".join(english)))
                return f"<li><strong>{text(title)}</strong> · {effect}</li>"

            cards = "".join(face(key, title) for key, title in deck.items() if key.endswith(".name"))
            audience = text(("老鼠、内鬼和幽灵都能看到谁受影响、是谁抽的，厨师看不到。只有配对双方看到恋人的饱食度变化数字。",
                             "Rats, the Mole and ghosts see who the card affected and who drew it. "
                             "The chef sees no card. Only the paired rats see the Fullness changes for The Lovers."))
            split = text(("恋人只显示你收到或分出的点数。舍入为 0 时只显示平分结果。",
                          "You see only the amount you gained or gave. A rounded zero shows only that both rats are equally full."))
            examples = " / ".join(text(deck["lovers." + key], 10) for key in ("gain", "give", "effect"))
            odds = text(("活鼠默认初抽概率为世界、教皇、死神和天使各 2%，愚者 4%，太阳和月亮各 6%，命运之轮正位 12%、逆位 10%，高塔和恶魔各 3%，倒吊人 8%，魔术师 16%，恋人和星星各 12%。教皇在笼内外都能开门，只需笼里关着活鼠。",
                         "Default living-rat odds are 2% each for The World, The Hierophant, Death and The Angel, 4% for The Fool, 6% each for The Sun and The Moon, "
                         "12% for Wheel of Fortune upright and 10% reversed, 3% each for The Tower and The Devil, 8% for The Hanged Man, 16% for The Magician and 12% each for The Lovers and The Star. "
                         "The Hierophant opens a cage holding a live rat, even if the recipient is outside."))
            settings = text(("抽牌概率以房主在「老鼠 → 塔罗师」的设置为准。改过的牌固定，余量按自动牌的默认权重分配。0% 只禁直抽，100% 只抽该牌。没有有效牌时不出牌，不扣冷却。",
                             "The host sets draw chances in Rats → Tarot Reader. "
                             "Edited chances stay fixed. Automatic cards split the rest by their default weights. At 0% a card cannot be drawn directly. At 100% it is the only draw. If no card is valid, there is no draw or cooldown."))
            fallback = text(("天使无人可救或恋人无搭档时补抽。按剩余牌权重补抽，排除愚者和无效牌。只有首抽的真愚者才从其余 14 张中等概率借一张假面。",
                             "Redraw by remaining weight if a card has no valid target, including unpaired Lovers. Redraws exclude The Fool and failed cards. "
                             "Only The Fool on the first draw borrows one of the other 14 faces with equal odds."))
            ghost = text(("首次死亡后，能控制幽灵就可立即按 {key} 翻牌。每次抽到天使的概率由房主设定，默认 2%。天使复活自己，不扣法阵次数。"
                          "抽到愚者，等抽牌冷却结束再按 {key}，可重试到复活或结算。第二次死亡后不能自救。",
                          "After your first death, press {key} immediately once you control your ghost. "
                          "The Angel revives you without using up a circle revival. Each draw uses the host’s Angel chance (2% by default). "
                          "All other results are The Fool. Wait for the normal draw cooldown and press {key} again. "
                          "Keep trying until you revive or the round ends. You can’t do this after your second death."), **slots)
            note += f'<p class="tip">{ghost}</p>'
            note += f'<details><summary>{text(("活鼠的 15 张牌", "15 cards for living rats"))}</summary>'
            note += f'<p>{audience}</p><p>{split}</p><p>{examples}</p><p>{odds}</p><p>{settings}</p><p>{fallback}</p><ul>{cards}</ul></details>'
        return f"""
<input type="radio" name="{group}" id="{short}"{' checked' if first else ''}>
<label for="{short}">{role_mark(role)}{title}</label>
<article aria-labelledby="title-{short}">
 <h2 id="title-{short}">{role_mark(role)}{title}<small>{text(duty)}</small></h2>{card}
 <p class="action">{text(lines[role], **slots)}</p>
 <dl>{"".join(row(heading, text(joined(*body), **slots)) for heading, *body in rows)}</dl>
 {note}
</article>"""

    def menu(roles):
        return "".join(one(role, duty, i == 0) for i, (role, duty) in enumerate(roles.items()))

    template = (HERE / "role-cards.html.in").read_text(encoding="utf-8")
    for token, body in (("__ROLE_ART__", role_art([*rats, *chefs])),
                        ("__RATS__", menu(rats)), ("__CHEFS__", menu(chefs)), ("__BASICS__", render_basics(inputs, keys))):
        template = template.replace(token, body)
    return template
