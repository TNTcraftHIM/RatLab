"""Bilingual offline role cards using the game's draw, opening prompts and default controls."""
import csv
from html import escape
import re

from budget import HERE, chef_styles, rat_duties

ADVANCED = HERE.parent / "src/RatLab.Advanced"


def translations(file, project=ADVANCED):
    result = {}
    with (project / "Text" / file).open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream, delimiter="\t"):
            key = row["key"]
            pair = row["Chinese (Simplified)"], row["English"]
            if not key or key in result or not all(pair):
                raise ValueError(f"Missing or duplicate translation in {file}: {key}")
            result[key] = pair
    return result


def load_roster():
    """The settings index and the role cards follow the same draw order."""
    draw = (ADVANCED / "Rules/JobDraw.cs").read_text(encoding="utf-8")
    return rat_duties(draw), chef_styles(draw), translations("roles.tsv")


def keycaps(entries):
    """The first sentence in the input catalog gives both default bindings."""
    inputs = {row["id"]: row["detail"] for row in entries}
    en = {"空格": "Space", "左 Shift": "Left Shift", "鼠标左键": "Left click", "方向键右": "D-pad Right"}
    controls = {}
    for action in ("Sprint", "Jump", "Taunt", "ShowTodo", "Interact_Use", "Interact_LMB"):
        first = inputs[action].split("。", 1)[0]
        match = re.match(r"(?:对局中)?(?:按住)?\s*(.+?)\s*或手柄(?:右扳机)?\s*(\S+)", first)
        if not match:
            raise ValueError(f"Missing default bindings for {action}: {first}")
        kb, pad = match[1], match[2].replace("／", " / ")
        controls[action] = tuple(
            f'<kbd><span class="key">{escape(mapping.get(kb, kb))}</span>'
            f'<span class="pad">{escape(mapping.get(pad, pad))}</span></kbd>' for mapping in ({}, en)
        )
    return controls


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


def render_roles(card, inputs, roster):
    duties, styles, names = roster
    intro, hud = translations("intro.tsv"), translations("hud.tsv")
    duty_names = {pair[0]: pair for key, pair in names.items() if key.startswith("duty.")}
    rats = {"job." + job.lower(): duty_names[duty] for job, duty in duties.items()}
    rats["job.none"] = names["duty.rat"]
    zh, en = names["style.shepherd"]
    rats["job.mole"] = (f"{zh}策反后", f"Recruited by {en}")
    chefs = {"style." + style.lower(): names["job.chef"] for style in styles}

    rules = source_value("Rules/SkillRules.cs", r"CanUseInCage\([^)]*\)\s*=>\s*([^;]+);")
    cage = re.findall(r"Job\.(\w+)", rules)
    if set(cage) != {"Medium", "Magician"}:
        raise ValueError("Update the caged role instructions to match CanUseInCage")
    defaults = source_value("Rules/Tuning.cs", r"Tuning Defaults => new\(\)\s*\{([^}]+)\}")
    values = {key: int(value) for key, value in re.findall(r"(\w+)\s*=\s*(\d+)", defaults)}
    reward = int(source_value("DuelSupply.cs", r"RewardRounds\s*=\s*(\d+);"))
    reach = float(source_value("RatStatus.cs", r"const float Reach\s*=\s*([.\d]+)f;"))
    if not (values["GlideSprint"] and values["WispOpacity"] and values["MoleBoost"]):
        raise ValueError("Default actions changed. Check the alternate prompts in RoleIntro.UpdateText")

    # RoleIntro.UpdateText uses slots 0 and 1 for bindings and 2 and 3 for numbers.
    keys = keycaps(inputs)
    taunt = keys["Taunt"]
    sprint = keys["Sprint"]
    use = keys["Interact_Use"]
    interval = values["HuntIntervalTenths"] / 10
    params = {
        "job.fighter": (values["Stamina"],),
        "job.fighter.tip": (values["FighterTugs"],),
        "job.magician": (values["SwapCost"],),
        "job.wisp": (values["WispOpacity"],),
        "job.packer.tip": (values["PackSeconds"],),
        "style.doorman.tip": (values["CurtainWindow"], values["CurtainSeconds"]),
        "style.gambler": (values["GambleRange"],),
        "style.gambler.tip": (values["GambleSeconds"],),
        "job.wildcard": (values["RotationSeconds"],),
        "style.listen.tip": (values["ListenFollow"],),
        "style.shepherd.tip": (values["MoleSwapTenths"] / 10,),
        "style.hunter": (values["HuntSeconds"],),
        "style.hunter.tip": (interval, 2 * interval),
        "style.gunslinger": (values["DuelSeconds"], values["DuelShots"]),
        "style.gunslinger.tip": (values["DuelStunTenths"] / 10, reward),
        "style.exile": (values["ExileSeconds"],),
        "style.exile.tip": (values["ExileMissCost"],),
    }

    def one(role, duty, first):
        chef = role.startswith("style.")
        group, short = role.split(".")
        b1, b2 = {
            "job.none": (keys["ShowTodo"], use),
            "job.glider": (keys["Jump"], sprint),
            "job.wisp": (sprint, None),
            "job.trickster": (taunt, sprint),
            "style.hunter": (sprint, use),
            "style.cloak": (sprint, use),
            "style.gunslinger": (sprint, keys["Interact_LMB"]),
        }.get(role, (sprint if chef else taunt, None))

        def line(key):
            return text(intro[key], b1, b2, *params.get(key, ()))

        title = text(names[role])
        action = line(role)
        tip = line(role + ".tip") if role != "job.wildcard" else action
        if role in ("job.packer", "style.doorman"):
            action = text(("默认关闭，房主可单独开启。", "Off by default. The host can enable it. ")) + action
        label = ("笼边", "Near cages") if chef else ("进笼后", "Caged")
        held = ""
        if chef:
            inside = text(("可以用主技能，起手条件照旧。", "You can use your skill here under the usual conditions."))
            if role == "style.shepherd":
                inside = text(hud["shepherd.ally"]) + text(("。同时只能有一名内鬼。", " Only one Mole at a time."))
                label = ("策反时", "Recruiting")
            elif role == "style.gunslinger":
                action = text(("持枪瞄准能自由行动的真人鼠，按 {0} 决斗。空枪也行，{1} 秒内有 {2} 发决斗弹。",
                               "Hold your gun, aim near a free rat player and tap {0} to duel. Even an empty gun gets {2} duel shots in {1}s."),
                              sprint, *params[role])
                inside = text(("空手按 {0}。", "Tap {0} empty-handed. "), sprint) + text(hud["duel.recall"], values["GunRecallCd"])
                label = ("召回时", "Recall")
                tip = text(("用准星正中瞄准鼠身。", "Center the crosshair on the rat. ")) + tip
            elif role == "style.hunter":
                inside = text(("空手靠近并瞄准脚印，等「分析脚印」出现。抓鼠和拾取优先。",
                               "Aim at a nearby track empty-handed. Wait for “Analyze track”. Grabs and pickups take priority."))
                label = ("分析前", "Tracks")
            elif role == "style.gambler":
                label = ("选碗", "Three Bowls")
                inside = text(("用键盘按 1、2、3 或 A、S、D 选左、中、右。鼠可以用语音骗你。超时空手回场。冷却 {0} 秒。",
                               "Use keyboard keys 1, 2, 3 or A, S, D for left, middle or right. The rat can bluff in voice chat. "
                               "Time out and you return empty-handed. Cooldown lasts {0}s."), values["GambleCooldown"])
            elif role == "style.doorman":
                label = ("挂帘后", "Curtain")
                inside = text(("你也能触发。门中有人就收帘，挂上即冷却 {0} 秒。",
                               "You can trigger it too. An occupied doorway cancels the seal. Hanging starts a {0}s cooldown."),
                              values["CurtainCooldown"])
            elif role == "style.cloak":
                inside = text(("显形不会自动抓鼠。完全显形后再按 {0} 抓。", "Once fully visible, press {0} again to grab."), use)
                label = ("抓鼠时", "Grab")
        else:
            inside = text(("技能停用，喊队友来开笼。", "Skills are off. Call a teammate to open the cage."))
            held = text(hud["struggle.tug"], taunt)
            if role == "job.magician":
                inside = text(hud["swap.caged"], values["SwapCost"])
                held = text(("能换位时按 {0} 换位，否则连按两次挣扎。",
                             "Press {0} to swap if possible. Otherwise tap twice to struggle."), taunt)
                tip = text(("双方叼的东西都会留在各自出发点。", "Both rats drop their items where they started."))
            elif role == "job.medium":
                inside = text(("能离体。", "You can leave your body. ")) + text(hud["spirit.caged"])
                held += text(("，不能离体。", ". You can’t leave your body."))
                tip += text(("。归位和借尸都须在 {0} 米内且无遮挡。", " Get within {0} m with a clear path to return or possess."), reach)
            elif role == "job.fighter":
                held = text(("爆发就绪且厨师不免疫时，连按 {0}。同一次被抱累计 {1} 次有效按键就能挣脱并爆发。",
                             "Tap {0} {1} times in one grab to escape and trigger Burst. Taps only count when Burst is ready and the chef isn’t immune."),
                            taunt, *params[role + ".tip"])
                tip = text(hud["fighter.shared"], values["FighterCd"])
            elif role == "job.wildcard":
                action = text(("点当前抽到的鼠职查按法。抽空时先做任务或救队友。",
                               "Pick the role you’ve drawn to see its controls. Blank draw? Do tasks or free a teammate."))
                allowed = [tuple(map(escape, names["job." + k.lower()])) for k in cage]
                inside = text(("当前抽到{0}或{1}时才可用技能。", "Only if your current draw is {0} or {1}."), *allowed)
                held = text(("按当前鼠职的提示换位或挣扎。", "Follow your current skill’s prompt to swap or struggle."))
            elif role == "job.none":
                inside = text(("喊队友来开笼。", "Call a teammate to open the cage."))
                held += text(("，只能拉偏厨师，不能挣脱。", ". You can pull the chef off course but can’t escape."))
                tip = ""
            elif role == "job.mole":
                inside = text(("出笼恢复自由行动后才能报点。", "Get out of the cage and move freely before pinging."))
                tip = text(("只标记自由鼠当时的位置。报空也会冷却，吃完食物能缩短冷却。",
                            "Pings show where free rats were. A miss still starts cooldown. Finish a meal to ping sooner."))
            elif role == "job.scout":
                tip += text(("。厨师完全隐身时不会亮。", " No glow when the chef is fully cloaked."))
            elif role == "job.puppeteer":
                tip = text(("发动时饱食度须高于 {0}%。队友或鼠尸能替你挡一次抓捕。没有伪装提示时，按键只会挑衅。",
                            "You need over {0}% Fullness to start. An ally or corpse can block a grab. Without the disguise prompt, you’ll just taunt."),
                           values["PuppetCost"])
            elif role == "job.tarot":
                tip += text(("。对准 {0} 米内无遮挡的队友，等提示再抽。八种结果等概率，冷却 {1} 秒。",
                             " Aim at an ally within {0} m with a clear path and wait for the prompt. "
                             "All eight outcomes are equally likely. Cooldown lasts {1}s."), reach, values["TarotCooldown"])
            elif role == "job.packer":
                tip += text(("。至少两只鼠才入池。进食时先松手。放下就露出原物，毒效不变。冷却 {0} 秒。",
                             " Requires at least two rats. Stop eating before packing. Dropped items look normal. Poison still works. Cooldown lasts {0}s."),
                            values["PackCooldown"])
            elif role == "job.wisp":
                tip = text(("落地站稳才能完全隐身，仍会被抓。", "Full invisibility requires standing still on the ground. You can still be grabbed. ")) + tip
            elif role == "job.shaman":
                tip += text(("。决斗中的厨师不受影响。", " Lightning doesn’t affect a chef in a duel."))

        def row(heading, value):
            return f"<dt>{text(heading)}</dt><dd>{value}</dd>" if value else ""

        note = f'<p class="tip">{tip}</p>' if tip else ""
        if role == "job.tarot":
            deck = translations("tarot.tsv")
            cards = "".join(f"<li><strong>{text(title)}</strong> · {text(deck[key.removesuffix('.name') + '.effect'])}</li>"
                            for key, title in deck.items() if key.endswith(".name"))
            note += f'<details><summary>{text(("八种牌面", "Eight outcomes"))}</summary><ul>{cards}</ul></details>'
        return f"""
<input type="radio" name="{group}" id="{short}"{' checked' if first else ''}>
<label for="{short}">{title}</label>
<article aria-labelledby="title-{short}">
 <h2 id="title-{short}">{title}<small>{text(duty)}</small></h2>
 <p class="action">{action}</p>
 <dl>{row(label, inside)}{row(("被抱时", "Held"), held)}</dl>
 {note}
</article>"""

    def menu(roles):
        return "".join(one(role, duty, i == 0) for i, (role, duty) in enumerate(roles.items()))

    logo = re.search(r"<svg\b[^>]*>.*?</svg>", card, re.S)
    if not logo:
        raise ValueError("Missing role card logo in card.html")
    template = (HERE / "role-cards.html.in").read_text(encoding="utf-8")
    return template.replace("__LOGO__", logo[0]).replace("__RATS__", menu(rats)).replace("__CHEFS__", menu(chefs))
