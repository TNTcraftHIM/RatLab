const { rows, ideas, settings, searchNames, timing } = JSON.parse(document.querySelector("#records").textContent);
const $ = (s) => document.getElementById(s),
  unique = (a) => [...new Set(a)];
const esc = (s) =>
  String(s ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;");
const all = "全部原版",
  net = "联网预制体",
  names = [all, ...unique(rows.map((x) => x.group))];
// Redrawing a row of buttons keeps the keyboard focus on the same button.
function redraw(id, html) {
  const at = [...$(id).children].indexOf(document.activeElement);
  $(id).innerHTML = html;
  $(id).children[at]?.focus();
}
let group = all,
  size = 25;
function page(id) {
  document.querySelectorAll("main section").forEach((s) => (s.hidden = s.id !== id));
  document
    .querySelectorAll("nav button")
    .forEach((b) => (b.dataset.page === id ? b.setAttribute("aria-current", "page") : b.removeAttribute("aria-current")));
  window.scrollTo(0, 0);
  history.replaceState(null, "", "#" + id);
}
document.querySelectorAll("nav button").forEach((b) => (b.onclick = () => page(b.dataset.page)));
function inside(x, g) {
  return g === all ? x.group !== net : x.group === g;
}
function setGroup(g) {
  group = g;
  size = 25;
  $("kind").replaceChildren(
    new Option("所有分类", ""),
    ...unique(rows.filter((r) => inside(r, g)).map((r) => r.kind)).map((k) => new Option(k, k)),
  );
  if (g === net) $("role").value = "";
  $("role").hidden = g === net;
  draw();
}
function showQuery(q) {
  $("query").value = q;
  $("role").value = "";
  setGroup(all);
  page("index");
}
function draw() {
  const q = $("query").value.toLowerCase().trim().split(/\s+/),
    role = $("role").value,
    kind = $("kind").value;
  const found = rows.filter(
    (r) =>
      q.every((w) => Object.values(r).join(" ").toLowerCase().includes(w)) &&
      (!role ||
        r.roles.includes(role) ||
        /所有玩家|全员|房间内玩家|游戏内玩家|大厅玩家|参与对局的玩家/.test(r.roles)),
  );
  redraw("groups", names
    .map(
      (g, i) =>
        '<button aria-pressed="' +
        (group === g) +
        '" data-index="' +
        i +
        '">' +
        g +
        " <i>" +
        found.filter((r) => inside(r, g)).length +
        "</i></button>",
    )
    .join(""));
  $("groups")
    .querySelectorAll("button")
    .forEach((b) => (b.onclick = () => setGroup(names[+b.dataset.index])));
  const results = found.filter((r) => inside(r, group) && (!kind || r.kind === kind));
  $("count").textContent = group + " · " + results.length + " 条";
  $("special").hidden = !(group === net || group === "可拿物品");
  $("special").textContent =
    group === net
      ? "列出联网注册表中的对象和所挂脚本，注册不保证本局生成。"
      : "角色一栏表示谁可以拿起。使用条件可能不同，例如幽灵能拿枪，但不能开枪。";
  $("list").innerHTML =
    results
      .slice(0, size)
      .map((r) => {
        const cat = group === all ? r.group + " / " + r.kind : r.kind;
        return (
          '<article><div><span class="tag">' +
          esc(cat) +
          "</span><h3>" +
          esc(r.name) +
          '</h3><span class="muted">' +
          esc(r.roles) +
          "</span></div><div><p>" +
          esc(r.detail) +
          "</p>" +
          (r.maps ? '<span class="muted">' + esc(r.maps) + "</span>" : "") +
          "<details><summary>源码出处</summary><div><code>" +
          esc(r.id) +
          "</code><br>" +
          esc(r.source) +
          "</div></details></div></article>"
        );
      })
      .join("") ||
    "<article><h3>没找到匹配项</h3><p>试试更短的词，或换个分类。联网预制体单独列出。</p></article>";
  $("more").hidden = results.length <= size;
  $("more").textContent = "再看 " + Math.max(0, Math.min(25, results.length - size)) + " 条";
}
$("more").onclick = () => {
  size += 25;
  draw();
};
$("query").oninput =
  $("role").onchange =
  $("kind").onchange =
    () => {
      size = 25;
      draw();
    };
$("reset").onclick = () => showQuery("");
document.querySelectorAll(".search button").forEach((b) => (b.onclick = () => showQuery(b.textContent)));
function ideaGroup(idea) {
  if (idea.status !== "进阶") return idea.status;
  return idea.job || idea.chefStyle || idea.chefTool || idea.chefAlly || idea.roleRule ? "职业对抗" : "任务异化";
}
function recipes(mode) {
  const modes = ["全部玩法", "职业对抗", "任务异化", "QoL", "原版可试"];
  redraw("modes", modes
    .map((m) => '<button class="option" aria-pressed="' + (mode === m) + '">' + m + "</button>")
    .join(""));
  $("modes")
    .querySelectorAll("button")
    .forEach((b) => (b.onclick = () => recipes(b.textContent)));
  $("cards").innerHTML = ideas
    .map((idea) => {
      const tag = ideaGroup(idea);
      if (mode !== modes[0] && mode !== tag) return "";
      const { name, title = name, query: term, play, counter, practice, source: code, job, chefAlly, chefStyle, chefTool, icon = "" } = idea;
      const category = job ? job.group + " · " + job.position : chefAlly ? "策反身份" :
        chefStyle ? "厨师流派" : chefTool ? chefTool + "工具" : "";
      return (
        '<div class="idea"><span class="tag">' +
        esc(category ? tag + " · " + category : tag) +
        "</span><h2>" +
        icon +
        esc(title) +
        "</h2><p>" +
        esc(play) +
        "</p><details><summary>应对和细节</summary><p>" +
        esc(counter) +
        "</p>" +
        (practice ? "<p>" + esc(practice) + "</p>" : "") +
        "</details><details><summary>源码出处</summary><code>" +
        esc(code) +
        '</code></details><button data-query="' +
        esc(term) +
        '">查原版「' +
        esc(term) +
        "」</button></div>"
      );
    })
    .join("");
  $("cards")
    .querySelectorAll("button")
    .forEach((b) => (b.onclick = () => showQuery(b.dataset.query)));
}
function findSettings() {
  const input = $("settingQuery").value.trim().toLowerCase();
  const query = (Object.hasOwn(searchNames, input) ? searchNames[input] : input)
    .replace("逆风救援", "逆风开笼").replace("人数上限", "总人数")
    .replace(/进阶对抗|职业与任务/, "职业对抗").replace("老鼠职业", "老鼠").replace("厨师流派", "厨师").replace("抽牌概率", "[tarot]")
    .replace(/地图与任务|(?:原版)?任务增强/, "任务异化")
    .replace(/餐厅捷径|捷径房间/, "单间扩建").replace("随机整厅重排", "随机大改")
    .replace(/洗杯后廊|后廊/, "每晚都不一样")
    .replace(/(?:原版餐厅|餐厅|地图|整厅)?重排/, "手选地图").replace("原版地图增强", "餐厅布局")
    .replace(/地图玩法|地图与房间/, "地图").replace("房间与救援", "本局")
    .replace(/地图模式|原版餐厅/, "餐厅布局").toLowerCase();
  const terms = query.split(/\s+/);
  const matches = Object.entries(settings)
    .flatMap(([key, paths]) => paths.split("\n").map(path => path + "　·　" + key))
    .filter(line => terms.every(word => line.toLowerCase().includes(word)));
  $("settingPaths").textContent = query ? matches.join("\n") || "没有匹配项。试试职业名、设置名或配置键。" : "";
}
$("settingQuery").oninput = findSettings;
findSettings();
function updateTugEstimate() {
  const count = $("fighterTugs");
  $("tugResult").textContent = count.validity.valid
    ? "同一次被抱需完成 " + count.valueAsNumber / 2 + " 组，每组 2 次有效按键。"
    : "请输入 " + count.min + "～" + count.max + " 之间的偶数。";
}
$("tugEstimate").oninput = updateTugEstimate;
updateTugEstimate();
const jobs = ideas.filter((idea) => idea.job);
const defaultJobs = jobs.filter((r) => r.job.enabledByDefault !== false);
const duties = ["先锋", "游侠", "支援"];
const teams = duties.map((group) => jobs.filter((r) => r.job.group === group));
const wildcard = jobs.find((r) => r.name === "百变鼠");
const chefStyles = ideas.filter((idea) => idea.chefStyle);
const defaultStyles = chefStyles.filter((style) => style.enabledByDefault !== false);
const repeatable = jobs.filter((r) => r.job.repeatable);

function stylePool(rats, enabled = defaultStyles) {
  return enabled.filter((style) => rats >= (style.minRats ?? 1));
}

function styleOffer(rats, enabled) {
  return shuffle(stylePool(rats, enabled)).slice(0, 3);
}

function chefCooldown(rats, base = timing.chef[0][1]) {
  const extra = Math.max(0, Math.min(timing.chef[1][0], rats) - timing.chef[0][0]);
  return Math.round(base * (45 - extra * 2) / 45);
}

function autoSlots(rats) {
  return rats <= 0 ? 0 : Math.max(1, Math.round(rats * 0.4));
}

function goalLockSeconds(rats, configured = timing.lock) {
  if (configured <= 0) return 0;
  if (rats <= 0) return configured;
  return Math.min(60, Math.max(1, Math.round(configured * (60 + rats - 7) / 60)));
}

function styleTiming(chef, rats) {
  if (chef.gambleCooldown) {
    const miss = chef.gambleCooldown / timing.gambleMissDivisor;
    return "只预览不进冷却。空圈或放圈后被打断，收圈后等本局猜碗冷却的 1/" + timing.gambleMissDivisor +
      "（" + miss + " 秒）。进厨房后开始完整冷却（" + chef.gambleCooldown + " 秒）";
  }
  const seconds = chefCooldown(rats);
  if (chef.revealCooldown) return "渐隐不减速，隐身加速 30%，显形中段降至 35%，短冲 1 秒峰值加速 50%，完全显形后冷却 " + chef.revealCooldown + " 秒";
  if (chef.recruitsMole) return "同一时间限 1 只内鬼。报点基础冷却 " + seconds + " 秒，换人不重置，死亡清零。吃完食物后，剩余报点冷却按「食物补充的饱食度比例 × " +
    timing.moleFoodPercent + "%」缩短。命中后默认 3 秒内可传送一次。内鬼饱食度至少 " + timing.moleJumpCost + "% 才能传送，成功落地才扣 " + timing.moleJumpCost + " 个百分点";
  if (chef.recallCooldown) return "召回手枪冷却 " + chef.recallCooldown + " 秒，决斗冷却 " + seconds + " 秒，两招各自计时";
  if (chef.huntSeconds) {
    const reduced = Math.min(seconds, Math.max(seconds * .75, chef.huntSeconds + 4));
    return "基础冷却 " + seconds + " 秒，发动时已关至少 2 只鼠则为 " + reduced + " 秒";
  }
  if (chef.followCost) return "首声冷却 " + seconds + " 秒，敲出第二声后共 " + (seconds + chef.followCost) + " 秒";
  return "默认个人冷却 " + seconds + " 秒";
}

function pick(items) {
  return items[Math.floor(Math.random() * items.length)];
}

function shuffle(items) {
  const copy = items.slice();
  for (let i = copy.length - 1; i > 0; i--) {
    const j = Math.floor(Math.random() * (i + 1));
    [copy[i], copy[j]] = [copy[j], copy[i]];
  }
  return copy;
}

function drawJobs(rats, slots, allJobs, enabled = defaultJobs) {
  const available = enabled.filter((r) => rats > 1 || !r.job.needsTeammate);
  const requested = allJobs ? rats : Math.min(rats, slots);
  const count = Math.min(requested, available.length);
  if (!count) return [];
  if (allJobs && rats < available.length) return shuffle(available).slice(0, rats);

  const bags = duties.map((duty) => shuffle(available.filter((r) => r.job.group === duty)));
  const [vanguard, rangers, support] = bags;
  if (rats === 1) {
    // JobDraw prefers a ranger, then draws a duty before a job if no ranger is enabled.
    const group = rangers.length ? rangers : pick(bags.filter((bag) => bag.length));
    return [group.pop()];
  }

  const picked = [];
  if (count === 1) {
    picked.push(pick(available));
  } else if (count === 2 && rangers.length && (vanguard.length || support.length)) {
    const partnerGroup = pick([vanguard, support].filter((bag) => bag.length));
    picked.push(rangers.pop(), partnerGroup.pop());
  } else {
    while (picked.length < count) {
      for (const bag of shuffle(bags)) {
        if (bag.length) picked.push(bag.pop());
        if (picked.length === count) break;
      }
    }
  }

  if (allJobs && picked.length < rats) {
    const extras = available.filter((r) => r.job.repeatable);
    if (extras.length) {
      while (picked.length < rats) picked.push(...shuffle(extras).slice(0, rats - picked.length));
    }
  }
  return picked;
}

function jobRange(item, rats, count, allJobs, enabled = defaultJobs) {
  const { job } = item;
  if (!enabled.includes(item)) return "已关";
  if (rats === 1 && job.needsTeammate) return "0";
  if (allJobs && rats < enabled.length) return "0～1";
  if (count === 0 || (rats === 1 && job.group !== "游侠")) return "0";
  if (count < enabled.length) {
    const teamSize = enabled.filter((r) => r.job.group === job.group).length;
    return Math.floor(count / teams.length) >= teamSize ? "1" : "0～1";
  }
  if (!job.repeatable) return "1";
  const extra = (count - enabled.length) / repeatable.length;
  const min = 1 + Math.floor(extra);
  return Number.isInteger(extra) ? String(min) : min + "～" + (min + 1);
}

// Skill rotation never changes the player's roster slot.
function skillPool(roster, rats, enabled = defaultJobs) {
  return enabled.filter((r) => r !== wildcard && (rats > 1 || !r.job.needsTeammate) &&
    (r.job.repeatable || !roster.includes(r)));
}

function nextSkill(pool, current) {
  if (!pool.length) return null;
  if (current === undefined) return pick(pool);
  return pick([...pool, null].filter((r) => r !== current));
}

function previewRotation(roster, rats, enabled) {
  const panel = $("rotation");
  panel.hidden = !roster.includes(wildcard);
  if (panel.hidden) return;
  const pool = skillPool(roster, rats, enabled);
  let current;
  function advance() {
    current = nextSkill(pool, current);
    $("borrowed").textContent = current ? current.name : "空档";
    $("borrowedAction").textContent = current
      ? current.job.action + "。当前技能" + (current.job.inCage ? "可在笼内使用。" : "仅限笼外使用。")
      : "本轮没有职业技能。";
  }
  $("nextSkill").onclick = advance;
  advance();
}

function explainSplit(rats, count, allJobs, enabled) {
  if (allJobs && rats < enabled.length) return rats === 1
    ? "单鼠排除魔术师和傀儡师，其余 " + enabled.filter(r => !r.job.needsTeammate).length + " 职等概率抽取。"
    : "从 " + enabled.length + " 职中等概率抽出 " + rats + " 职，不重复，不限定分组。";
  if (count === 0) return "职业名额为 0，全员都是普通鼠。";
  if (rats === 1) {
    const rangers = enabled.filter(r => r.job.group === "游侠").map(r => r.name);
    return "场上只有 1 只鼠，优先游侠。本例从" + rangers.join("、") + "中抽一职。";
  }
  if (count === 1) return "多只鼠只发 1 个职业，" + enabled.length + " 职等概率抽取。";
  if (count === 2) return "先抽一名游侠，再从先锋或支援中抽一职。";
  if (count < enabled.length) {
    const full = Math.floor(count / teams.length), left = count % teams.length;
    const available = duties.filter(duty => enabled.filter(r => r.job.group === duty).length > full);
    return duties.join("、") + "各 " + full + " 只" +
      (left ? "，再从" + available.join("、") + "中随机选 " + left + " 组各补一职。" : "。");
  }
  const split = duties.map(duty => duty + " " + enabled.filter(r => r.job.group === duty).length + " 只").join("、");
  return enabled.length + " 职到齐，" + split + "。" + (count === enabled.length ? "" :
    "剩余 " + (count - enabled.length) + " 个名额在" + repeatable.map(r => r.name).join("、") + "中逐轮分配。");
}

function simulate() {
  const seats = +$("capacity").value;
  $("joined").max = seats;
  const n = +$("joined").value,
    rats = n - 1,
    allJobs = $("allJobs").checked,
    enabled = jobs.filter((r) => (r.name !== "幽影" || $("wisp").checked) &&
      (r.name !== "塔罗师" || $("tarot").checked)),
    slots = autoSlots(rats);
  $("capacityN").textContent = seats;
  $("joinedN").textContent = n;
  $("roundTimes").textContent = "开局 " + rats + " 只鼠 · " + (allJobs ? "全员职业 " + rats : "自动名额 " + slots) +
    " 个 · 默认基础冷却 " + chefCooldown(rats) + " 秒 · 任务锁定默认开，锁定 " + goalLockSeconds(rats) + " 秒。";
  $("ratN").textContent = rats;
  $("freeN").textContent = seats - n;

  const roster = drawJobs(rats, slots, allJobs, enabled);
  const ordinary = rats - roster.length;
  const lineup = shuffle([...roster, ...Array(ordinary).fill(null)]);
  const offer = styleOffer(rats, chefStyles.filter((style) =>
    (style.name !== "枪手" || $("gunslinger").checked) && (style.name !== "放逐者" || $("exile").checked) &&
    (style.name !== "赌徒" || $("gambler").checked)));
  const chef = offer[0];
  $("chart").innerHTML =
    '<span class="cook">' + esc(chef.name) + "</span>" +
    lineup.map((r) => r
      ? '<span data-duty="' + esc(r.job.group) + '">' + esc(r.name) + "</span>"
      : '<span class="plain-rat">普通鼠</span>').join("") +
    '<span class="vacant">·</span>'.repeat(seats - n);
  $("outcome").innerHTML = duties.map((duty) =>
    '<span data-duty="' + esc(duty) + '">' + esc(duty) + " " + roster.filter((r) => r.job.group === duty).length + "</span>"
  ).join("") + '<span class="plain-rat">普通鼠 ' + ordinary + '</span>';
  $("jobs").innerHTML = teams.flatMap((team) => team.map((item) => {
    const { name, job, icon } = item;
    const count = roster.filter((r) => r === item).length;
    return (
      '<tr><th scope="row">' + icon + esc(name) + '</th><td><span data-duty="' + esc(job.group) + '">' +
      esc(job.group) + "</span> " + esc(job.position) + "</td>" +
      '<td class="range">' + jobRange(item, rats, roster.length, allJobs, enabled) + '</td><td class="example">' + count + "</td>" +
      '<td class="action">' + esc(job.action) + '</td><td class="effect">' + esc(job.effect) + "</td></tr>"
    );
  })).join("");
  $("split").textContent = explainSplit(rats, roster.length, allJobs, enabled) +
    (ordinary && roster.length ? "另有 " + ordinary + " 只普通鼠。" : "");
  previewRotation(roster, rats, enabled);
  function previewChef(selected) {
    $("chart").querySelector(".cook").textContent = selected.name;
    $("cooldown").textContent = "本局厨师 · " + selected.name + " · " + styleTiming(selected, rats);
    redraw("chefOptions", offer.map((style, index) => '<button class="option" aria-pressed="' +
      (style === selected) + '">' + esc(style.name) + (index === 0 ? "（默认）" : "") + "</button>").join(""));
    $("chefOptions").querySelectorAll("button").forEach((b, i) => (b.onclick = () => previewChef(offer[i])));
  }
  previewChef(chef);
  const hints = [];
  if (!allJobs && slots > rats) hints.push("到场鼠数少于名额，实际发出 " + roster.length + " 个职业。");
  if (!allJobs && Math.min(slots, rats) > enabled.length)
    hints.push("按已启用的职业，最多发出 " + enabled.length + " 个职业。");
  if (n > 16) hints.push("超过 16 人属于实验范围，未做联机压力测试。");
  $("warning").textContent = hints.join("");
  document.querySelectorAll("#presets button").forEach((b) => {
    b.setAttribute("aria-pressed", String(+b.dataset.n === n));
  });
}
$("another").onclick = simulate;
document.querySelectorAll(".config input").forEach((el) => (el.oninput = simulate));
document.querySelectorAll("#presets button").forEach((b) => {
  b.onclick = () => {
    const n = +b.dataset.n;
    $("capacity").value = Math.max(n, +$("capacity").value);
    $("joined").max = $("capacity").value;
    $("joined").value = n;
    simulate();
  };
});
setGroup(all);
recipes("全部玩法");
simulate();

if (["ideas", "teams"].includes(location.hash.slice(1))) page(location.hash.slice(1));
