"""按 v39 名单和 v41 朋友局的两套选择，生成离线页「今晚选谁」。"""
import argparse
from html import escape
import json
from pathlib import Path
import re


ROOT = Path(__file__).resolve().parent
GROUPS = {
    "先锋": "谁能多拖住厨师一会儿？",
    "游侠": "谁能自己找路，把任务接下去？",
    "支援": "谁能让队友脱身，接着做事？",
    "厨师": "谁能守住一处，还顾得上另一处？",
    "内鬼": "只有牧羊人策反后才会出现，替换原职业，跟厨师一起输赢。",
}
MODES = {"win": "抢胜", "play": "整活"}
TEXT_FIELDS = ("case", "why", "other", "change")


def group_rows(seats, roster):
    # 身份由评分原表维护。两种目标的组内顺序独立给出，不由四项分数推算。
    roles = roster["roles"]
    if roster["version"] != "v39" or not isinstance(seats, list) or len(seats) != len(roles):
        raise ValueError("seats.json 须与 v39.json 名单逐项对应")
    grouped = {group: [] for group in GROUPS}
    seen_ids, seen_names = set(), set()
    for index, (row, role) in enumerate(zip(seats, roles), 1):
        key, name, duty = role["id"], role["name"], role["duty"]
        if not isinstance(row, dict) or row.get("id") != key:
            raise ValueError(f"seats.json 第 {index} 项须与 v39.json 的 {key} 对应")
        if not re.fullmatch(r"[A-Za-z0-9_-]+", key) or not name.strip() or key in seen_ids or name in seen_names:
            raise ValueError(f"v39.json 中无效或重复的身份 {key} / {name}")
        side = {"策反身份": "mole", "厨师": "chef"}.get(duty, "rat")
        group = "内鬼" if duty == "策反身份" else duty
        if duty == "内鬼" or group not in grouped or role["side"] != side:
            raise ValueError(f"请核对 v39.json 中 {key} 的阵营和职责")
        if row.keys() != {"id", *MODES, *TEXT_FIELDS}:
            raise ValueError(f"请核对 seats.json 中 {key} 的字段，显示名与职责取自 v39.json")
        if any(type(row[mode]) is not int for mode in MODES):
            raise ValueError(f"{key} 的次序须为整数")
        for field in TEXT_FIELDS:
            if not isinstance(row[field], str) or not row[field].strip():
                raise ValueError(f"{key} 缺少 {field}")
        seen_ids.add(key)
        seen_names.add(name)
        grouped[group].append(dict(row, name=name, group=group))
    for group, members in grouped.items():
        expected = [0] if group == "内鬼" else list(range(1, len(members) + 1))
        for mode in MODES:
            if not members or sorted(r[mode] for r in members) != expected:
                raise ValueError(f"{group} 的 {mode} 次序应为 {expected}")
        members.sort(key=lambda r: r["win"])
    return grouped


def headline(members, mode):
    r = min(members, key=lambda row: row[mode])
    name = escape(r["name"])
    return f'''<a data-top="{r['id']}" data-goal="{mode}" href="#role-{r['id']}"
        aria-label="{r['group']} · {MODES[mode]}首选 {name}，看同组比较">
      <strong>{name}</strong><span>{escape(r["case"])}</span>
    </a>'''


def card(r):
    key = r["id"]
    prompt = "下局还想换边吗？" if r["group"] == "内鬼" else "换个条件，我会改选谁？"
    return f'''<article id="role-{key}" data-role="{key}" data-seat="{r['group']}"
        data-win="{r['win']}" data-play="{r['play']}">
      <div class="card-head">
        <h3>{escape(r["name"])}</h3>
        <span class="badge first" hidden>纸面首选</span><span class="badge mine" hidden>你的首选</span>
        <p>{escape(r["case"])}</p>
      </div>
      <div class="angles">
        <div class="win"><h4>抢胜理由</h4><p class="why">{escape(r["why"])}</p></div>
        <div class="play"><h4>乐趣与代价</h4><p class="other">{escape(r["other"])}</p></div>
      </div>
      <details>
        <summary>{prompt}</summary>
        <p>{escape(r["change"])}</p>
      </details>
    </article>'''


def render(grouped):
    lines, tabs, choices, sections = [], [], [], []
    for group, members in grouped.items():
        if group != "内鬼":
            lines.append(f'''<div class="pair">{headline(members, "win")}
              <b>{group}</b>{headline(members, "play")}</div>''')
            choices.extend(f'<button data-pick="{r["id"]}">{escape(r["name"])}</button>'
                           for r in members)
        tabs.append(f'<button data-group="{group}">{group}</button>')
        title = "内鬼鼠不占开局名额" if group == "内鬼" else group
        body = "\n".join(card(r) for r in members)
        sections.append(f'''<section data-zone="{group}" aria-label="{group}">
          <div class="group-title"><h2>{title}</h2><p>{GROUPS[group]}</p></div>
          <div class="cards">{body}</div>
        </section>''')
    parts = {"PAIRS": lines, "TABS": tabs, "PICKS": choices, "SECTIONS": sections}
    if sorted(re.findall(r"<!--([A-Z]+)-->", PAGE)) != sorted(parts):
        raise ValueError("请核对选角页的模板插入点")
    return re.sub(r"<!--([A-Z]+)-->", lambda m: "\n".join(parts[m[1]]), PAGE)


PAGE = r'''<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; base-uri 'none'; form-action 'none'">
<title>今晚选谁？ · Rat Lab v41</title>
<style>
:root {
  --paper:#f6f4e9; --white:#fffef8; --ink:#153b32; --green:#19614b; --soft:#50685e;
  --line:#d5dacd; --leaf:#e4efe5; --gold:#ffce61; --cream:#fff1cf; --amber:#874509;
}
*{box-sizing:border-box}
[hidden]{display:none!important}
body{margin:0;background:var(--paper);color:var(--ink);font:15px/1.6 "Microsoft YaHei UI","PingFang SC",system-ui,sans-serif}
h1,h2,h3,h4,p{margin:0}
button,summary{cursor:pointer}
button{background:transparent;border:0;font:inherit;color:inherit;border-radius:8px;padding:8px 14px;min-height:44px;font-weight:700}
button:disabled{cursor:default;color:#77857f}
button:not(:disabled):hover{box-shadow:inset 0 0 0 2px currentColor}
:focus-visible{outline:3px solid #ad5300;outline-offset:2px}
a{color:var(--green);text-underline-offset:4px}
.wrap{width:min(1080px,94%);margin-inline:auto}
header{background:var(--ink);color:var(--white)}
header .wrap,nav,.brand,.heading,.tools,.switch,.groups,.quick,.picks,.group-title,.card-head,footer{
  display:flex;align-items:center;flex-wrap:wrap
}
header .wrap,footer{justify-content:space-between;gap:8px}
header .wrap{min-height:60px}
.brand{gap:8px;font:900 23px Arial,sans-serif;letter-spacing:-.6px}
.brand svg{width:48px}
.brand small{color:var(--gold);font:700 15px Consolas,monospace;letter-spacing:0}
nav{gap:22px}
nav a{padding:10px 0;color:inherit;font-size:14px;text-decoration:none}
nav a:focus-visible{outline-color:var(--gold)}
nav a:hover{color:var(--gold);text-decoration:underline}
.heading{gap:6px 16px;margin:22px 0 14px}
h1{font-size:clamp(30px,3.2vw,40px);line-height:1.25;letter-spacing:-1.5px}
.setting{color:var(--soft)}
.paper{margin-left:auto;color:var(--green);font-size:14px;font-weight:700}
#overview,.picker,article{border:1px solid var(--line);border-radius:14px;background:var(--white)}
#overview{overflow:hidden;scroll-margin:12px;box-shadow:0 3px 0 #173c3010}
.pair{display:grid;grid-template-columns:minmax(0,1fr) 76px minmax(0,1fr);align-items:stretch}
.pair+.pair{border-top:1px solid var(--line)}
.pair b,.pair h2,.pair a{display:flex;align-items:center;justify-content:center;min-height:46px}
.pair b{font-size:14px;background:#edf0e8;color:var(--soft)}
.pair h2{gap:9px;font-size:18px}
.pair h2:first-child{background:var(--green);color:white}
.pair h2:last-child{background:var(--gold);color:#55340d}
.pair svg{width:22px;height:22px;stroke:currentColor;fill:none;stroke-width:1.9;stroke-linejoin:round;stroke-linecap:round}
.pair a{justify-content:flex-start;gap:10px;padding:6px clamp(10px,1.8vw,24px);text-decoration:none;color:var(--green)}
.pair a:last-child{color:var(--amber)}
.pair strong{font-size:18px;min-width:3.35em}
.pair span{font-size:14px;color:var(--soft)}
.pair a:hover{background:var(--leaf)}
.pair a:last-child:hover{background:var(--cream)}
.pair a:focus-visible{outline-offset:-3px}
.pair a:hover strong,.pair a:focus-visible strong{text-decoration:underline}
.note{font-size:14px;color:var(--soft);margin:11px 0 24px}
.note strong{color:var(--ink)}
#roster{scroll-margin-top:12px}
#roster:focus{outline:none}
.tools{gap:10px 26px;border-bottom:1px solid var(--line);padding-bottom:12px}
.switch{background:#e4e6db;border-radius:10px;padding:3px}
.switch button{min-width:86px}
button[aria-pressed=true]{background:var(--ink);color:var(--white)}
[data-mode=play][aria-pressed=true]{background:var(--gold);color:#513412}
.groups{gap:4px}
.groups button[aria-pressed=true]{color:var(--green);background:var(--leaf);box-shadow:inset 0 0 0 2px var(--green)}
.groups button[data-group=内鬼]{color:var(--soft)}
.tools a{margin-left:auto;font-size:14px}
.picker{margin:14px 0;padding:12px 18px}
.quick{gap:6px 12px}
.quick h2{font-size:16px}
.picks{gap:7px}
.picks button{padding:6px 14px;border:1px solid #b8c6b9}
.picks button[aria-pressed=true]{border-color:var(--ink)}
.reset{margin-left:auto}
.reset button{font-size:14px;font-weight:500;padding:6px 8px;text-decoration:underline;text-underline-offset:4px}
.reset button:disabled{text-decoration:none}
#prompt{margin-top:6px;color:var(--soft);font-size:14px}
#compare:not(:empty){margin-top:12px;padding-top:12px;border-top:1px dashed var(--line)}
#compare h3{font-size:17px;line-height:1.5}
#compare p{margin-top:6px}
#compare strong{display:inline-block;min-width:4.4em;color:var(--green)}
.group-title{margin:20px 0 10px;gap:4px 14px}
.group-title h2{font-size:22px}
.group-title p{font-size:15px;color:var(--soft)}
.cards{display:grid;gap:14px}
article{overflow:hidden;scroll-margin:12px}
.card-head{padding:14px 20px 12px;gap:6px 10px}
.card-head h3{font-size:22px;line-height:1.4}
.card-head p{font-size:17px;font-weight:700}
.badge{font-size:13px;font-weight:700;border-radius:5px;line-height:1.8;padding:0 8px}
.first{color:#fff;background:var(--green)}
body[data-view=play] .first{background:var(--gold);color:#513412}
.mine{box-shadow:inset 0 0 0 1px currentColor}
.angles{display:grid;grid-template-columns:1fr 1fr}
.angles>div{padding:12px 20px 14px}
.angles .win{background:#eff5ed}
.angles .play{background:#fff7e6}
h4{font-size:14px;margin-bottom:4px;color:var(--green)}
.play h4{color:var(--amber)}
body[data-view=win] .win h4::before,body[data-view=play] .play h4::before{content:"";display:inline-block;width:7px;height:7px;border-radius:50%;background:currentColor;margin-right:7px;vertical-align:2px}
summary{color:var(--green);padding:11px 20px;font-weight:700;font-size:14px}
summary:focus-visible{outline-offset:-3px}
summary:hover{text-decoration:underline}
details p{padding:0 20px 16px}
footer{padding:20px 0 36px;color:var(--soft);font-size:14px}
@media(max-width:990px){
  .pair span{display:none}
  .pair a{justify-content:center}
  .pair strong{min-width:0}
  .heading{gap:6px 10px}
  .setting{width:100%;order:2}
  .tools{gap:8px 14px}
  .tools a{display:none}
  .quick{gap:6px 10px}
  .picks{width:100%;order:2}
  .picker{padding:6px 14px 14px}
  .card-head p{width:100%}
}
@media(max-width:650px){
  body{font-size:15px}
  header .wrap{min-height:50px}
  .brand{font-size:18px;gap:4px}
  .brand svg{width:34px}
  .brand small{font-size:13px}
  nav{gap:13px}
  nav a{font-size:13px}
  .heading{margin:16px 0 12px;gap:6px}
  .paper{font-size:13px}
  .setting,.note{font-size:13px}
  .pair{grid-template-columns:minmax(0,1fr) 54px minmax(0,1fr)}
  .pair b,.pair h2,.pair a{min-height:44px}
  .pair h2,.pair strong{font-size:17px}
  .pair h2{gap:5px}
  .pair svg{width:18px;height:18px}
  .note{margin:10px 0 16px}
  .tools{gap:8px;border:0;padding:0}
  .groups,.switch{width:100%;flex-wrap:nowrap}
  .groups button,.switch button{flex:1;padding:6px 0}
  .picker{padding:6px 12px 12px;margin:10px 0}
  .picks{display:grid;grid-template-columns:repeat(auto-fit,minmax(63px,1fr));gap:6px}
  .picks button{padding:6px 3px;font-size:14px}
  .quick{gap:4px}
  .reset button{font-size:13px;padding:6px 4px}
  .group-title{gap:3px 10px;margin:16px 0 8px}
  .group-title h2,.card-head h3{font-size:20px}
  .group-title p{font-size:14px}
  .card-head,.angles>div{padding:12px 14px}
  .card-head p{font-size:16px}
  .angles{grid-template-columns:1fr}
  body[data-view=play] .angles .play{order:-1}
  summary{padding:11px 14px}
  details p{padding:0 14px 14px}
}
@media(max-width:370px){
  .brand svg{display:none}
  nav{gap:10px}
  .pair h2{font-size:16px}
  .paper{font-size:12px}
  .picks{grid-template-columns:repeat(auto-fit,minmax(59px,1fr))}
}
</style>
</head>
<body>
<header>
  <div class="wrap">
    <div class="brand">
      <svg viewBox="0 0 70 58" aria-hidden="true">
        <g stroke="#143a32" stroke-width="2.4" stroke-linejoin="round">
          <path d="M13 27C-1 9 23 2 28 18C36 5 60 3 60 17C60 29 52 28 52 30C51 46 36 53 24 46L8 38Z" fill="#f9f6e9"/>
          <circle cx="46" cy="17" r="7" fill="#edaf9c"/><circle cx="19" cy="30" r="2.5" fill="#143a32"/>
          <path d="M2 35l9-2 1 8-7 1z" fill="#edaf9c"/><path d="M26 39l26-10 13 8v15H26z" fill="#ffd065"/>
          <path d="M26 39l39-2" fill="none"/>
          <g fill="#ce8832" stroke="none"><circle cx="40" cy="46" r="3"/><circle cx="56" cy="42" r="2.4"/><circle cx="51" cy="50" r="2"/></g>
        </g>
      </svg>
      Rat Lab <small>v41</small>
    </div>
    <nav aria-label="相关读物">
      <a href="原评分对照.html">评分明细</a>
      <a href="v39职业评分.html">个人打分</a>
      <a href="RatLabTheory.html">玩法原理</a>
    </nav>
  </div>
</header>
<main class="wrap">
  <div class="heading">
    <h1>今晚选谁？</h1>
    <p class="setting">原版餐厅 · 一厨七鼠 · 熟手开麦 · 另开 30 秒任务锁</p>
    <p class="paper">纸面比较 · 暂无真人胜率</p>
  </div>
  <section id="overview" aria-label="抢胜与整活的同组首选">
    <div class="pair">
      <h2><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 21V4c5-4 9 3 15 0v10c-6 3-10-4-15 0"/></svg>抢胜首选</h2>
      <b>职责</b>
      <h2><svg viewBox="0 0 24 24" aria-hidden="true"><path d="m10 3 2.1 6.9L19 12l-6.9 2.1L10 21l-2.1-6.9L1 12l6.9-2.1Z M19 2v6m-3-3h6m-2 11v4m-2-2h4"/></svg>整活首选</h2>
    </div>
    <!--PAIRS-->
  </section>
  <p class="note">本页按先锋、游侠、支援各一席比较。游戏里鼠职靠抽签，厨师最多三选一。你的选择只留在这一页。</p>
  <div id="roster" tabindex="-1">
    <div class="tools" id="tools" hidden>
      <div class="switch" role="group" aria-label="比较目标">
        <button data-mode="win">抢胜</button><button data-mode="play">整活</button>
      </div>
      <div class="groups" role="group" aria-label="按职责比较"><!--TABS--></div>
      <a href="#overview">回看两套首选 ↑</a>
    </div>
    <div class="picker" id="picker" hidden>
      <div class="quick">
        <h2 id="pick-title">你的首选</h2>
        <div class="picks" id="picks" role="group" aria-labelledby="pick-title"><!--PICKS--></div>
        <div class="reset"><button id="reset">清除本组首选</button><button id="clear">清除两套首选</button></div>
      </div>
      <p id="prompt"></p>
      <div id="compare" role="status" aria-live="polite" aria-atomic="true"></div>
    </div>
    <noscript>下方按抢胜次序列出同组人选。开启脚本可以换排序、标记你的首选并比较。</noscript>
    <!--SECTIONS-->
  </div>
  <footer>
    <p>改动设想还需试玩验证。本页不会上传你的选择。</p>
    <a href="#overview">回看两套首选 ↑</a>
  </footer>
</main>
<script>
'use strict';
const byId = id => document.getElementById(id);
const all = selector => [...document.querySelectorAll(selector)];
const rows = all('[data-role]');
const zones = all('[data-zone]');
const modes = all('[data-mode]');
const tabs = all('[data-group]');
const picks = new Map(all('[data-pick]').map(button => [button.dataset.pick, button]));
const choices = new Map();
let mode = 'win', group = '先锋';
const slot = () => mode + '/' + group;
const nameOf = row => row.querySelector('h3').textContent;
const reasonOf = row => row.querySelector(mode === 'win' ? '.why' : '.other').textContent;
const press = (button, active) => button.setAttribute('aria-pressed', String(active));

function compare(best, mine) {
  const result = byId('compare');
  result.replaceChildren();
  if (!mine) return;
  const title = document.createElement('h3');
  const goal = mode === 'win' ? '抢胜' : '整活';
  title.textContent = goal + ' · ' + group + '　' + (mine === best
    ? '选到一起了，都选' + nameOf(best)
    : '你选' + nameOf(mine) + '，纸面首选' + nameOf(best));
  result.append(title);
  for (const row of mine === best ? [mine] : [mine, best]) {
    const p = document.createElement('p');
    const name = document.createElement('strong');
    name.textContent = nameOf(row);
    p.append(name, reasonOf(row));
    result.append(p);
  }
}

function refresh(reorder = false) {
  document.body.dataset.view = mode;
  const single = group === '内鬼';
  const list = rows.filter(row => row.dataset.seat === group)
    .sort((a, b) => a.dataset[mode] - b.dataset[mode]);
  const mine = list.find(row => row.dataset.role === choices.get(slot()));
  for (const tab of tabs) press(tab, tab.dataset.group === group);
  for (const button of modes) press(button, button.dataset.mode === mode);
  for (const zone of zones) zone.hidden = zone.dataset.zone !== group;
  byId('picker').hidden = single;
  if (reorder) {
    for (const button of picks.values()) button.hidden = true;
    for (const row of list) {
      row.parentElement.append(row);
      if (single) continue;
      const button = picks.get(row.dataset.role);
      button.hidden = false;
      byId('picks').append(button);
    }
  }
  if (single) return;
  for (const row of list) {
    row.querySelector('.first').hidden = row !== list[0];
    row.querySelector('.mine').hidden = row !== mine;
    press(picks.get(row.dataset.role), row === mine);
  }
  byId('reset').disabled = !mine;
  byId('clear').disabled = !choices.size;
  byId('pick-title').textContent = (mode === 'win' ? '抢胜' : '整活') + ' · 你的' + group + '首选';
  byId('prompt').textContent = (mode === 'win'
    ? '按抢胜顺序排，没能出手的整局也算。'
    : '你想再玩一次吗？被整的人呢？') + '抢胜和整活分开选，刷新页面会清空。';
  compare(list[0], mine);
}

for (const link of all('[data-top]')) link.onclick = event => {
  event.preventDefault();
  mode = link.dataset.goal;
  group = rows.find(row => row.dataset.role === link.dataset.top).dataset.seat;
  refresh(true);
  byId('roster').focus({preventScroll:true});
  byId('roster').scrollIntoView({block:'start'});
};
for (const button of modes) button.onclick = () => { mode = button.dataset.mode; refresh(true); };
for (const tab of tabs) tab.onclick = () => { group = tab.dataset.group; refresh(true); };
for (const [id, button] of picks) button.onclick = () => {
  choices.set(slot(), id);
  refresh();
};
byId('reset').onclick = () => { choices.delete(slot()); refresh(); };
byId('clear').onclick = () => { choices.clear(); refresh(); };
refresh(true);
byId('tools').hidden = false;
</script>
</body>
</html>
'''


def build():
    seats = json.loads((ROOT / "seats.json").read_text(encoding="utf-8"))
    roster = json.loads((ROOT.parent / "v39.json").read_text(encoding="utf-8"))
    return {"今晚选谁.html": render(group_rows(seats, roster)).encode("utf-8")}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=ROOT.parent / ".artifacts", help="成品目录")
    parser.add_argument("--check", action="store_true", help="只核对成品，不写文件")
    args = parser.parse_args()
    for name, content in build().items():
        target = args.out / name
        if not target.is_file() or target.read_bytes() != content:
            if args.check:
                raise SystemExit(f"{target} 缺失或与当前名单、选择和模板不符")
            args.out.mkdir(parents=True, exist_ok=True)
            target.write_bytes(content)
        print(target)
