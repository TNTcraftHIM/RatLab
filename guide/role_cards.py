"""Bilingual offline role cards using the game's draw, opening prompts and default controls."""
import csv
from html import escape
import re

from brand import reject_spare_art, role_art, role_mark, switch_defaults
from budget import ADVANCED, HERE, chef_styles, own_numbers, own_words, rat_duties, shared_rows


def number_keys(role, line):
    """The table of a role names its keys. The pages number them in the order of intro_actions."""
    def slot(token):
        keys = intro_actions(role)
        if token[1] != "key" and token[1] not in keys:
            raise ValueError(f"Add {token[0]} of {role} to intro_actions")
        return "{%d}" % (0 if token[1] == "key" else keys.index(token[1]))

    return re.sub(r"\{([A-Za-z][\w-]*)\}", slot, line)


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
        rows = {key: tuple(number_keys(key.removesuffix(".tip"), line) for line in pair) for key, pair in shared_rows(file).items()}
        if repeated := rows.keys() & result.keys():
            raise ValueError(f"Rows of roles with their own table are still in {file}: {sorted(repeated)}")
        result.update(rows)
    return result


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


def text(pair, *args):
    """Escape the copy before inserting bilingual keycaps or numeric values."""
    def render(i, line):
        def replace(token):
            value = args[int(token[1])]
            return value[i] if isinstance(value, tuple) else f"{value:g}"

        return re.sub(r"\{(\d+)(?::0\.#)?\}", replace, escape(line))

    zh, en = pair
    return f'<span lang="zh-CN" class="zh">{render(0, zh)}</span><span lang="en" class="en">{render(1, en)}</span>'


def source_value(file, pattern):
    match = re.search(pattern, (ADVANCED / file).read_text(encoding="utf-8"))
    if not match:
        raise ValueError(f"Missing role card source in {file}: {pattern}")
    return match[1]


def tuning_defaults():
    block = source_value("Rules/Tuning.cs", r"Tuning Defaults => new\(\)\s*\{([^}]+)\}")
    return {key: int(value) for key, value in re.findall(r"(\w+)\s*=\s*(\d+)", block)}


def chef_presets(values):
    source = (ADVANCED / "Rules/ChefCooldown.cs").read_text(encoding="utf-8")
    sizes = {key: int(n) for key, n in re.findall(r"\b(SmallRats|MidRats|LargeRats)\s*=\s*(\d+)", source)}
    return [(sizes["SmallRats"], values["ChefCd"]), (sizes["MidRats"], values["ChefMidCd"]),
            (sizes["LargeRats"], values["ChefLargeCd"])]


def chef_times(presets):
    times = []
    for (start, first), (end, last) in zip(presets, presets[1:]):
        width = end - start
        if width <= 0:
            raise ValueError("Expected increasing starting rat counts")
        times.extend((first * (width - i) + last * i + width // 2) // width for i in range(width))
    return times + [presets[-1][1]]


def intro_actions(role):
    """RoleIntro.UpdateText uses slots 0 and 1 for these bindings and 2 and 3 for the numbers below."""
    return {
        "job.none": ("ShowTodo", "Interact_Use"),
        "job.glider": ("Jump", "Sprint"),
        "job.wisp": ("Prone",),
        "job.trickster": ("Taunt", "Sprint"),
        "style.hunter": ("Sprint", "Interact_Use"),
        "style.scarecrow": ("Sprint", "Interact_Use"),
        "style.cloak": ("Sprint", "Interact_Use"),
        "style.gunslinger": ("Sprint", "Interact_LMB"),
        "style.gambler": ("Sprint", "Interact_Use"),
    }.get(role, ("Sprint" if role.startswith("style.") else "Taunt",))


def intro_numbers(values):
    reward = int(source_value("DuelSupply.cs", r"RewardRounds\s*=\s*(\d+);"))
    chase = float(source_value("Rules/GambleRules.cs", r"\bChaseSeconds\s*=\s*([.\d]+)"))
    rotation = int(source_value("Rats/Wildcard.cs", r'new\("rotation",\s*initial:\s*(\d+)'))
    interval = values["HuntIntervalTenths"] / 10
    return {
        "job.wisp": (values["WispOpacity"],),
        "style.gambler": (values["GambleRange"],),
        "style.gambler.tip": (values["GambleSeconds"], chase),
        "job.wildcard": (rotation,),
        "style.listen.tip": (values["ListenFollow"],),
        "style.shepherd.tip": (values["MoleSwapTenths"] / 10,),
        "style.hunter": (values["HuntSeconds"],),
        "style.hunter.tip": (interval, 2 * interval),
        "style.gunslinger": (values["DuelSeconds"], values["DuelShots"]),
        "style.gunslinger.tip": (values["DuelStunTenths"] / 10, reward),
        "style.exile": (values["ExileSeconds"],),
        "style.exile.tip": (values["ExileMissCost"],),
    }


def row(heading, value):
    return f"<dt>{text(heading)}</dt><dd>{value}</dd>" if value else ""


def render_basics(inputs, keys):
    """Rules every rat or chef meets, whatever their role. The game's own notes supply most of the copy."""
    rules, hud = translations("settings.tsv"), translations("hud.tsv")
    values, defaults = tuning_defaults(), switch_defaults()
    windup = float(source_value("Rules/Breath.cs", r"\bWindup\s*=\s*([.\d]+)"))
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
        row(("被抱时", "Held"), text(hud["struggle.tug"], keys["Taunt"]) + text(
            ("，干扰厨师走路。格斗家还能挣脱，魔术师优先换位。",
             ". This pulls the chef off course. Brawlers can also break free. Magicians swap first if they can."))),
        option("Traps", ("鼠夹", "Traps"), text(rules["map.traps"]) + text(
            ("空手按住 {0} 帮队友拆夹。拆完仍要治伤。",
             " With empty hands, hold {0} to free a teammate. They still need treatment."), use)),
        option("Traps", ("受伤", "Injuries"), text(rules["map.heal"]) + text(
            ("先放下物品。站稳按住 {0} 自疗，对准伤鼠按住 {1} 治疗。拆夹和治疗时，进绿区点按提示键。失误只会让伤鼠痛叫。",
             " Put items down first. Stand still and hold {0} to heal yourself, or aim at an injured rat and hold {1}. "
             "When freeing or healing a rat, tap the prompted key in the green zone. A miss only makes the injured rat squeak."),
            second, use)),
        option("CageCheck", ("开笼", "Cage door"), text(rules["map.cage-check"])),
        option("CageHunger", ("进笼后", "Caged"), text(rules["chef.cage-hunger"])),
        row(("法阵复活", "Revive circle"), text(
            ("叼打火机按 {0} 点亮 {1} 支蜡烛，幽灵到法阵按 {2} 复活。全队共享 {3} 次。",
             "Carry the lighter and press {0} to light all {1} candles. A ghost then presses {2} at the circle to revive. "
             "The team shares {3} uses."), second, candles, use, revivals)),
    )
    chefs = (
        row(("主技能冷却", "Skill cooldown"), text(
            ("开局 {0}～{1} 只鼠时，依次为 {2} 秒。更少按 {0} 只算，更多按 {1} 只算。隐行者和赌徒另算。牧羊人策反无冷却，内鬼报点按开局鼠数计时。",
             "For {0}–{1} starting rats, the cooldowns are {2} seconds, respectively. Use the first value below {0} and the last above {1}. "
             "Phantom and Gambler have separate cooldowns. "
             "For Shepherd, these times apply to Mole pings. Recruiting has no cooldown."),
            presets[0][0], presets[-1][0], ("、".join(times), ", ".join(times)))),
        option("QuickCarry", ("抱鼠", "Carrying"), text(rules["chef.carry"])),
        option("Traps", ("放夹", "Placing traps"), text(
            ("拿着鼠夹按 {0} 放置。对准触发过的空夹按 {0} 复位，抱着鼠也行。",
             "Press {0} to place a trap. Aim at a sprung, empty trap and press {0} to reset it, even while carrying a rat."), place)),
        option("Breath", rules["host.breath"], text(rules["chef.breath"], windup) + text(
            ("按 {0} 趴下，每次 {1} 秒，冷却 {2} 秒。冷却结束要重新趴下。隐身中或机器厨师在场时不能屏息。",
             " Press {0} to go prone. Lasts {1}s with a {2}s cooldown. Go prone again once ready. "
             "You must be fully visible and have no robot deployed."),
            keys["Prone"], values["BreathSeconds"], values["BreathCd"])),
        option("MoveEmptyCage", ("搬空笼", rules["host.cage"][1]), text(
            ("空手对准关好的空笼，长按 {0}。冷却 {1} 秒。", "Aim empty-handed at a closed, empty cage and hold {0}. Cooldown lasts {1}s."),
            use, values["CageCd"])),
        option("PoisonAlarm", rules["host.poison-alarm"], text(rules["map.poison-alarm"])),
        row(("下毒", "Poisoning"), text(
            ("拿着鼠药对准食物，长按 {0}。", "Aim rat poison at food and hold {0}. "), keys["Interact_LMB"]) +
            text(rules["host.fast-poison"]) + text((" · ", " · ")) + text(rules["map.fast-poison"])),
    )
    return "".join(f'''
<div class="{side}" role="group" aria-labelledby="basics-{side}">
 <h2 id="basics-{side}">{text(title)}</h2>
 <dl>{"".join(rows)}</dl>
</div>''' for side, title, rows in (("rats", ("老鼠", "Rats"), rats), ("chefs", ("厨师", "Chefs"), chefs)))


def render_roles(inputs, roster):
    duties, styles, names = roster
    intro, hud = translations("intro.tsv"), translations("hud.tsv")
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
    values = tuning_defaults()
    reach = float(source_value("RatStatus.cs", r"const float Reach\s*=\s*([.\d]+)f;"))
    if not (values["GlideSprint"] and values["WispOpacity"] and values["MoleBoost"]):
        raise ValueError("Default actions changed. Check the alternate prompts in RoleIntro.UpdateText")

    keys = keycaps(inputs)
    taunt = keys["Taunt"]
    sprint = keys["Sprint"]
    use = keys["Interact_Use"]
    params = intro_numbers(values)

    def one(role, duty, first):
        chef = role.startswith("style.")
        group, short = role.split(".")
        b1, b2 = (*(keys[action] for action in intro_actions(role)), None)[:2]

        def line(key):
            return text(intro[key], b1, b2, *params.get(key, ()))

        title = text(names[role])
        action = line(role)
        tip = line(role + ".tip") if role != "job.wildcard" else action
        label = ("笼边", "Near cages") if chef else ("进笼后", "Caged")
        held = ""
        if chef:
            inside = text(("可以用主技能，起手条件照旧。", "You can use your skill here under the usual conditions."))
            if role == "style.shepherd":
                inside = text(hud["shepherd.ally"]) + text(("。开局至少 3 只鼠才抽得到牧羊人。换人后旧报点失效，前内鬼恢复原身份。报点冷却由新人继承，内鬼死亡清零。",
                                                            " Shepherd requires at least 3 starting rats. Replacing your Mole clears old pings and restores their role. The new Mole inherits the ping cooldown. Death clears it."))
                label = ("策反时", "Recruiting")
            elif role == "style.gunslinger":
                action = text(("持枪按 {0} 射出激光，沾到能自由行动的真人鼠就决斗。空枪也行，{1} 秒内有 {2} 发决斗弹。",
                               "Hold your gun and tap {0} to fire a laser. Touch a free rat player to duel. Even an empty gun gets {2} duel shots in {1}s."),
                              sprint, *params[role])
                inside = text(("空手按 {0}。", "Tap {0} empty-handed. "), sprint) + text(hud["duel.recall"], values["GunRecallCd"])
                label = ("召回时", "Recall")
                tip = text(("用准星正中瞄准鼠身。", "Center the crosshair on the rat. ")) + tip
            elif role == "style.scarecrow":
                label = ("接手时", "Taking over")
                inside = text(("走近接手时瞄准被扣的鼠。折返成功时，只有仍被扣留的鼠会直接交到你手里。",
                               "Aim at the rat to take over up close. A successful return puts the rat in your arms only if the robot still holds it."))
            elif role == "style.hunter":
                inside = text(("空手靠近并瞄准脚印，等「分析脚印」出现。抓鼠和拾取优先。",
                               "Aim at a nearby track empty-handed. Wait for “Analyze track”. Grabs and pickups take priority."))
                label = ("分析前", "Tracks")
            elif role == "style.exile":
                label = ("回场时", "On return")
                inside = text(("鼠通关时，只有你收到回场提示。取消不提示。",
                               "If the rat wins, only you get a return notice. A cancelled trial gives no notice."))
            elif role == "style.gambler":
                label = ("猜碗", "Three Bowls")
                action += text(("。双方都没在读条时才能发动。找笼外清醒、没躲藏的鼠，隔墙不算。",
                                " Neither player can be mid-interaction. Look for an awake rat in the open, outside the cage."))
                inside = text(("鼠的视野更宽，左、中、右按厨师视角标注。可用语音骗厨师，移动会带动碗。",
                               "The rat gets a wider view. Left, middle and right are shown from the chef's perspective. Rats can bluff, but moving shifts the bowl."))
                tip += text(("。再抓前先松开交互键，对准鼠。抓住才能抱回餐厅。冷却 {0} 秒。",
                             " The bowl drops automatically. Release Use and aim at the rat. "
                             "Catch it to carry it back. Cooldown lasts {0}s."), values["GambleCooldown"])
            elif role == "style.cloak":
                inside = text(("显形不会自动抓鼠。完全显形后再按 {0} 抓。", "Once fully visible, press {0} again to grab."), use)
                label = ("抓鼠时", "Grab")
        else:
            inside = text(("技能停用，喊队友来开笼。", "Skills are off. Call a teammate to open the cage."))
            held = text(hud["struggle.tug"], taunt)
            if role == "job.magician":
                cost = f"{own_numbers('magician')['cost']:g}"
                inside = text([line.replace("{cost}", cost) for line in own_words("magician")["magician.caged"]])
                held = text(("能换位时按 {0} 换位，否则连按两次挣扎。",
                             "Press {0} to swap if possible. Otherwise tap twice to struggle."), taunt)
                tip = text(("双方叼的东西都会留在各自出发点。", "Both rats drop their items where they started."))
            elif role == "job.medium":
                inside = text(("能离体。", "You can leave your body. ")) + text(hud["spirit.caged"])
                held += text(("，不能离体。", ". You can't leave your body."))
                tip = text(("靠近青绿色鼠尸按 {0} 借尸。归位和借尸都须在 {1} 米内且无遮挡。借尸或超时，原身死亡。",
                            "Press {0} near a teal corpse to possess it. Return or possess within {1} m with a clear path. "
                            "Possession or timeout kills your original body."), taunt, reach)
            elif role == "job.fighter":
                numbers = own_numbers("fighter")
                presses = int(numbers["escape"])
                held = text(("连按 {0}，每两次拉扯一次。挣脱就绪且厨师不免疫时，同一次被抱累计 {1} 次有效按键（{2} 组）就能挣脱，厨师短暂眩晕。",
                             "Tap {0} twice per tug. {1} taps ({2} pairs) in one grab break you free and briefly stun the chef. Taps only count when Escape is ready and the chef isn't immune."),
                            taunt, presses, presses // 2)
                cooldown = f"{numbers['cooldown']:g}"
                tip = text([line.replace("{cooldown}", cooldown) for line in own_words("fighter")["fighter.shared"]])
            elif role == "job.wildcard":
                action = text(("点当前抽到的鼠职查按法。抽空时先做任务或救队友。",
                               "Pick the role you've drawn to see its controls. Blank draw? Do tasks or free a teammate."))
                allowed = [tuple(map(escape, names["job." + k.lower()])) for k in cage]
                inside = text(("当前抽到{0}、{1}或{2}时才可用技能。",
                               "Only if your current draw is {0}, {1} or {2}."), *allowed)
                held = text(("按当前鼠职的提示换位或挣扎。", "Follow your current skill's prompt to swap or struggle."))
            elif role == "job.none":
                inside = text(("喊队友来开笼。", "Call a teammate to open the cage."))
                held += text(("，能干扰厨师走路，但不能挣脱。", ". You can pull the chef off course but can't escape."))
                tip = ""
            elif role == "job.mole":
                inside = text(("出笼恢复自由行动后才能报点。", "Get out of the cage and move freely before pinging."))
                tip = text(("报空也会冷却，吃完食物能缩短冷却。你照常会饿，死亡会清空报点冷却。换人前复活仍是内鬼。塔罗、换位和替身都对你生效。",
                            "Even a miss starts cooldown. Eating cuts it. You still get hungry. Death clears the cooldown. Revive before replacement to stay the Mole. Cards, swaps and stand-ins still affect you."))
            elif role == "job.puppeteer":
                tip += text(("。饱食度须高于 {0}%。用队友或鼠尸伪装时仍能互动。披物时再按技能键，原物落在脚边。被抓时原物交给厨师。",
                             " Start with over {0}% Fullness. You can still interact when mimicking a rat. "
                             "Press again to drop the item at your feet. If grabbed, the chef gets that item."), values["PuppetCost"])
            elif role == "job.tarot":
                inside = text(("空手时仍可抽牌。先松开交互键，移开准星就能给自己抽。",
                               "You can still draw empty-handed. Release Use and look away from allies to draw for yourself."))
                tip = text(("高塔会暴露位置并掉落持物。对准 {0} 米内无遮挡的队友，等提示再抽。活鼠抽牌冷却 {1} 秒。",
                             "The Tower reveals the rat and drops held items. Aim at a visible ally within {0} m and wait for the prompt. "
                             "Draw from 15 cards. Cooldown lasts {1}s."), reach, values["TarotCooldown"])
            elif role == "job.wisp":
                tip = text(("落地站稳才能完全隐身，仍会被抓。", "Full invisibility requires standing still on the ground. You can still be grabbed. ")) + tip
            elif role == "job.shaman":
                tip += text(("。机器厨师也会松手。决斗中的厨师不受影响。", " The robot lets go too. Lightning doesn't affect a chef in a duel."))

        note = f'<p class="tip">{tip}</p>' if tip else ""
        if role == "job.medium":
            afterlife = text(("首次死亡后，靠近另一只鼠的尸体，按 {0} 还魂。不能借自己的尸体。先用法阵复活就失去这次机会，被天使救回也一样。第二次死亡不能还魂。",
                              "After your first death, press {0} near another rat's corpse to revive. You can't use your own. "
                              "A circle revival or a revival by The Angel spends this chance. You can't do this after a second death."), taunt)
            count = text(("死后复活，送笼次数清零。归位或生前借尸不清零。",
                          "Reviving after death resets your cage count. Returning or possessing while alive keeps it."))
            note += f'<p class="tip"><strong>{text(hud["meter.afterlife"])}</strong> {afterlife} {count}</p>'
        if role == "job.tarot":
            deck = translations("tarot.tsv")
            def face(key, title):
                # In-game effects take player names. Use role descriptions in the static examples.
                target = ("被复活的队友", "The teammate") if key == "angel.name" else ("受牌鼠", "The recipient")
                partner = ("另一只鼠", "another rat")
                effect = text(deck[key.removesuffix(".name") + ".effect"], target, partner)
                return f"<li><strong>{text(title)}</strong> · {effect}</li>"

            cards = "".join(face(key, title) for key, title in deck.items() if key.endswith(".name"))
            audience = text(("老鼠、内鬼和幽灵都能看到谁给谁抽牌和实际效果中的名字，厨师看不到。只有配对双方看到恋人的饱食度变化数字。",
                             "Rats, the Mole and ghosts see who drew for whom and the names in the actual effect. "
                             "The chef sees no card. Only the paired rats see the Fullness changes for The Lovers."))
            example = ("小麦", "Pip")
            split = text(("恋人只显示你收到或分出的点数。舍入为 0 时只显示平分结果。",
                          "You see only the amount you gained or gave. A rounded zero shows only that both rats are equally full."))
            examples = " / ".join(text(deck["lovers." + key], example, 10) for key in ("gain", "give", "equal"))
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
            ghost = text(("首次死亡后，仍有复活资格时，操控幽灵按 {0} 可另抽一次。天使让自己复活，概率随房主设置，默认 2%，不扣法阵次数。其余都是愚者，不能再抽。",
                          "After your first death, press {0} as a ghost for one draw if still eligible to revive. "
                          "The Angel revives you without using up a circle revival. Its chance follows the host setting (2% by default). "
                          "All other results are The Fool. No second draw."), taunt)
            note += f'<p class="tip">{ghost}</p>'
            note += f'<details><summary>{text(("活鼠 15 张牌与幽灵抽一次", "15 cards and one ghost draw"))}</summary>'
            note += f'<p>{audience}</p><p>{split}</p><p>{examples}</p><p>{odds}</p><p>{settings}</p><p>{fallback}</p><ul>{cards}</ul></details>'
        return f"""
<input type="radio" name="{group}" id="{short}"{' checked' if first else ''}>
<label for="{short}">{role_mark(role)}{title}</label>
<article aria-labelledby="title-{short}">
 <h2 id="title-{short}">{role_mark(role)}{title}<small>{text(duty)}</small></h2>
 <p class="action">{action}</p>
 <dl>{row(label, inside)}{row(("被抱时", "Held"), held)}</dl>
 {note}
</article>"""

    def menu(roles):
        return "".join(one(role, duty, i == 0) for i, (role, duty) in enumerate(roles.items()))

    template = (HERE / "role-cards.html.in").read_text(encoding="utf-8")
    for token, body in (("__ROLE_ART__", role_art([*rats, *chefs])),
                        ("__RATS__", menu(rats)), ("__CHEFS__", menu(chefs)), ("__BASICS__", render_basics(inputs, keys))):
        template = template.replace(token, body)
    return template
