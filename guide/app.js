const { rows, ideas, settings } = JSON.parse(document.querySelector("#records").textContent);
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
let group = all,
  size = 25;
function page(id) {
  document.querySelectorAll("main section").forEach((s) => (s.hidden = s.id !== id));
  document
    .querySelectorAll("nav button")
    .forEach((b) => b.classList.toggle("active", b.dataset.page === id));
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
  $("groups").innerHTML = names
    .map(
      (g, i) =>
        '<button class="' +
        (group === g ? "on" : "") +
        '" data-index="' +
        i +
        '">' +
        g +
        " <i>" +
        found.filter((r) => inside(r, g)).length +
        "</i></button>",
    )
    .join("");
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
        const caution = /调试|测试|备用|保留/.test(r.kind) || /未见挂载|默认隐藏/.test(r.detail);
        const cat = group === all ? r.group + " / " + r.kind : r.kind;
        return (
          '<article><div><span class="tag ' +
          (caution ? "caution" : "") +
          '">' +
          esc(cat) +
          '</span><h3 class="name">' +
          esc(r.name) +
          '</h3><span class="muted">' +
          esc(r.roles) +
          "</span></div><div><p>" +
          esc(r.detail) +
          "</p>" +
          (r.maps ? '<span class="muted">' + esc(r.maps) + "</span>" : "") +
          "<details><summary><code>" +
          esc(r.id) +
          "</code></summary><div>" +
          esc(r.source) +
          "</div></details></div></article>"
        );
      })
      .join("") ||
    "<article><h3>没找到匹配项</h3><p>试试更短的词，或切换左侧分类。联网预制体单独列出。</p></article>";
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
function recipes(mode) {
  const modes = ["全部玩法", "进阶", "QoL", "原版可试"];
  $("modes").innerHTML = modes
    .map((m) => '<button class="option ' + (mode === m ? "on" : "") + '">' + m + "</button>")
    .join("");
  $("modes")
    .querySelectorAll("button")
    .forEach((b) => (b.onclick = () => recipes(b.textContent)));
  $("cards").innerHTML = ideas
    .map(({ name, title = name, query: term, status: tag, play, counter, practice, source: code, job, chefAlly, chefStyle, chefTool, releaseToThrow }, i) => {
      if (mode !== modes[0] && mode !== tag) return "";
      const category = job ? job.group + " · " + job.position : chefAlly ? "策反身份" :
        chefStyle ? "厨师流派" : chefTool ? chefTool + "工具" : "";
      return (
        '<div class="idea"><div class="between"><span class="idx">' +
        String(i + 1).padStart(2, "0") +
        '</span><span class="tag">' +
        esc(category ? tag + " · " + category : tag) +
        "</span></div><h2>" +
        esc(title) +
        "</h2><p>" +
        esc(play) +
        "</p>" +
        (releaseToThrow ? $("throwGuide").innerHTML : "") +
        "<p>" +
        esc(counter) +
        "</p>" +
        (practice ? "<p>" + esc(practice) + "</p>" : "") +
        '<div class="foot"><button data-query="' +
        esc(term) +
        '">查原版「' +
        esc(term) +
        "」 ↗</button><details><summary>实现线索</summary><code>" +
        esc(code) +
        "</code></details></div></div>"
      );
    })
    .join("");
  $("cards")
    .querySelectorAll("button")
    .forEach((b) => (b.onclick = () => showQuery(b.dataset.query)));
}
$("tryTeams").onclick = () => page("teams");
function findSettings() {
  const query = $("settingQuery").value.trim().toLowerCase()
    .replace("逆风救援", "逆风开笼").replace("人数上限", "总人数")
    .replace(/(?:房主)?手绘图?/, "drawing").replaceAll("\\", "/");
  const terms = query.split(/\s+/);
  const matches = Object.entries(settings)
    .map(([key, path]) => path + "　·　" + key)
    .filter(line => terms.every(word => line.toLowerCase().includes(word)));
  $("settingPaths").textContent = query ? matches.join("\n") || "没有匹配项。试试职业名、设置名或配置键。" : "";
}
$("settingQuery").oninput = findSettings;
findSettings();
function updateTugEstimate() {
  const cost = $("pullCost"), count = $("strongTugs"), result = $("tugResult");
  if (!cost.validity.valid || !count.validity.valid) {
    result.textContent = "请按房主设置填写整数，耗能 " + cost.min + "–" + cost.max + " 点，次数 " + count.min + "–" + count.max + "。";
    return;
  }
  const cap = Number($("tugEstimate").dataset.cap);
  const needed = cost.valueAsNumber * count.valueAsNumber;
  result.textContent = "挣脱共需 " + needed + " 点力量。" + (needed > cap
    ? "超过上限 " + cap + " 点，只能拉扯，不能挣脱。满力量最多拉 " + Math.floor(cap / cost.valueAsNumber) + " 次。"
    : "同一次被抱时拉满即可挣脱，满力量起步还剩 " + (cap - needed) + " 点。");
}
$("tugEstimate").oninput = updateTugEstimate;
updateTugEstimate();
const jobs = ideas.filter((idea) => idea.job);
const duties = ["先锋", "游侠", "支援"];
const teams = duties.map((group) => jobs.filter((r) => r.job.group === group));
const wildcard = jobs.find((r) => r.name === "百变鼠");
const chefStyles = ideas.filter((idea) => idea.chefStyle);
const repeatable = jobs.filter((r) => r.job.repeatable);

function stylePool(rats) {
  return chefStyles.filter((style) => rats >= (style.minRats ?? 1));
}

function styleOffer(rats) {
  return shuffle(stylePool(rats)).slice(0, 3);
}

function styleTiming(chef, rats) {
  const seconds = rats <= 7 ? 30 : rats <= 11 ? 26 : 22;
  if (chef.revealCooldown) return "进出隐身移动倍率 20%，完全隐身 130%，完全显形后冷却 " + chef.revealCooldown + " 秒";
  if (chef.recruitsMole) return "同一时间限 1 只内鬼鼠，报点基础冷却 " + seconds + " 秒，换人不重置，吃完食物每 10% 饱食度减 1 秒";
  if (chef.followCost) return "首声冷却 " + seconds + " 秒，敲出第二声后共 " + (seconds + chef.followCost) + " 秒";
  if (chef.releaseToThrow) return "按住瞄准，松开投出，投掷无冷却，上一投结束后可再投";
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

function drawJobs(rats, slots, allJobs, enabled = jobs) {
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

function jobRange(item, teamSize, rats, count, allJobs) {
  const { job } = item;
  if (rats === 1 && job.needsTeammate) return "0";
  if (allJobs && rats < jobs.length) return "0–1";
  if (count === 0 || (rats === 1 && job.group !== "游侠")) return "0";
  if (count < jobs.length) return Math.floor(count / teams.length) >= teamSize ? "1" : "0–1";
  if (!job.repeatable) return "1";
  const extra = (count - jobs.length) / repeatable.length;
  const min = 1 + Math.floor(extra);
  return Number.isInteger(extra) ? String(min) : min + "–" + (min + 1);
}

// Skill rotation never changes the player's roster slot.
function skillPool(roster, rats, enabled = jobs) {
  return enabled.filter((r) => r !== wildcard && (rats > 1 || !r.job.needsTeammate) &&
    (r.job.repeatable || !roster.includes(r)));
}

function nextSkill(pool, current) {
  if (!pool.length) return null;
  if (current === undefined) return pick(pool);
  return pick([...pool, null].filter((r) => r !== current));
}

function previewRotation(roster, rats) {
  const panel = $("rotation");
  panel.hidden = !roster.includes(wildcard);
  if (panel.hidden) return;
  const pool = skillPool(roster, rats);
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

function explainSplit(rats, count, allJobs) {
  if (allJobs && rats < jobs.length) return rats === 1
    ? "单鼠排除魔术师和傀儡师，其余 " + jobs.filter(r => !r.job.needsTeammate).length + " 职等概率抽取。"
    : "从 " + jobs.length + " 职中等概率抽出 " + rats + " 职，不重复，不限定分组。";
  if (count === 0) return "职业名额为 0，全员都是普通鼠。";
  if (rats === 1) return "场上只有 1 只鼠，优先游侠。本例从侦察员、飞鼠和百变鼠中抽一职。";
  if (count === 1) return "多只鼠只发 1 个职业，" + jobs.length + " 职等概率抽取。";
  if (count === 2) return "先抽一名游侠，再从先锋或支援中抽一职。";
  if (count < jobs.length) {
    const full = Math.floor(count / teams.length), left = count % teams.length;
    return duties.join("、") + "各 " + full + " 只" +
      (left ? "，再随机选 " + left + " 组各补一职。" : "。");
  }
  const split = teams.map((team, i) => duties[i] + " " + team.length + " 只").join("、");
  return jobs.length + " 职到齐，" + split + "。" + (count === jobs.length ? "" :
    "剩余 " + (count - jobs.length) + " 个名额在" + repeatable.map(r => r.name).join("、") + "中逐轮分配。");
}

function simulate() {
  const seats = +$("capacity").value;
  $("joined").max = seats;
  const n = +$("joined").value,
    rats = n - 1,
    allJobs = $("allJobs").checked,
    slots = +$("slots").value;
  $("slots").disabled = allJobs;
  $("slotsN").textContent = allJobs ? "已忽略" : slots;
  $("capacityN").textContent = seats;
  $("joinedN").textContent = n;
  $("ratN").textContent = rats;
  $("freeN").textContent = seats - n;

  const roster = drawJobs(rats, slots, allJobs);
  const ordinary = rats - roster.length;
  const lineup = shuffle([...roster, ...Array(ordinary).fill(null)]);
  const offer = styleOffer(rats);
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
    const { name, job } = item;
    const count = roster.filter((r) => r === item).length;
    return (
      '<tr><th scope="row">' + esc(name) + '</th><td><span data-duty="' + esc(job.group) + '">' +
      esc(job.group) + "</span> " + esc(job.position) + "</td>" +
      '<td class="range">' + jobRange(item, team.length, rats, roster.length, allJobs) + '</td><td class="example">' + count + "</td>" +
      '<td class="action">' + esc(job.action) + '</td><td class="effect">' + esc(job.effect) + "</td></tr>"
    );
  })).join("");
  $("split").textContent = explainSplit(rats, roster.length, allJobs) +
    (ordinary && roster.length ? "另有 " + ordinary + " 只普通鼠。" : "");
  previewRotation(roster, rats);
  function previewChef(selected) {
    $("chart").querySelector(".cook").textContent = selected.name;
    $("cooldown").textContent = "本局厨师 · " + selected.name + " · " + styleTiming(selected, rats);
    $("chefOptions").replaceChildren(...offer.map((style, index) => {
      const button = document.createElement("button");
      button.className = "option" + (style === selected ? " on" : "");
      button.setAttribute("aria-pressed", String(style === selected));
      button.textContent = style.name + (index === 0 ? "（默认）" : "");
      button.onclick = () => previewChef(style);
      return button;
    }));
  }
  previewChef(chef);
  const hints = [];
  if (!allJobs && slots > rats) hints.push("到场鼠数少于名额，实际发出 " + roster.length + " 个职业。");
  if (n > 16) hints.push("超过 16 人属于实验范围，未做联机压力测试。");
  $("warning").textContent = hints.join("");
  document.querySelectorAll("#presets button").forEach((b) => {
    b.classList.toggle("on", +b.dataset.n === n);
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
