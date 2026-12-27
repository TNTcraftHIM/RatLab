const { rows, ideas } = JSON.parse(document.querySelector("#records").textContent);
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
  const modes = ["全部玩法", "进阶", "QoL", "原版可试", "设计草案"];
  $("modes").innerHTML = modes
    .map((m) => '<button class="option ' + (mode === m ? "on" : "") + '">' + m + "</button>")
    .join("");
  $("modes")
    .querySelectorAll("button")
    .forEach((b) => (b.onclick = () => recipes(b.textContent)));
  $("cards").innerHTML = ideas
    .map(({ name, title = name, query: term, status: tag, play, counter, source: code, job }, i) => {
      if (mode !== modes[0] && mode !== tag) return "";
      return (
        '<div class="idea"><div class="between"><span class="idx">' +
        String(i + 1).padStart(2, "0") +
        '</span><span class="tag ' +
        (tag === "设计草案" ? "caution" : "") +
        '">' +
        esc(job ? tag + " · " + job.group + " · " + job.position : tag) +
        "</span></div><h2>" +
        esc(title) +
        "</h2><p>" +
        esc(play) +
        "</p><p>" +
        esc(counter) +
        '</p><div class="foot"><button data-query="' +
        esc(term) +
        '">查「' +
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
const jobs = ideas.filter((idea) => idea.job);
const duties = ["先锋", "游侠", "支援"];
const teams = duties.map((group) => jobs.filter((r) => r.job.group === group));
const [vanguard, rangers, support] = teams;
const repeatable = [...vanguard, ...rangers];
const chefStyles = ideas.filter((idea) => idea.chefStyle);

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

function drawBatches(pool, count) {
  const draws = [];
  for (let i = 0; i < count; i += pool.length) draws.push(...shuffle(pool));
  return draws.slice(0, count);
}

function drawJobs(rats) {
  if (rats === 1) return [pick(rangers)];
  if (rats === 2) {
    const partnerGroup = pick([vanguard, support]);
    return shuffle([pick(rangers), pick(partnerGroup)]);
  }
  if (rats >= jobs.length) return shuffle([...jobs, ...drawBatches(repeatable, rats - jobs.length)]);

  const bags = teams.map(shuffle);
  const picked = [];
  while (picked.length < rats) {
    for (const bag of shuffle(bags)) {
      if (bag.length) picked.push(bag.pop());
      if (picked.length === rats) break;
    }
  }
  return shuffle(picked);
}

function jobRange(job, teamSize, rats) {
  if (rats === 1 && job.group !== "游侠") return "0";
  if (rats < jobs.length) return Math.floor(rats / teams.length) >= teamSize ? "1" : "0–1";
  if (job.group === "支援") return "1";
  const extra = (rats - jobs.length) / repeatable.length;
  return Number.isInteger(extra) ? String(1 + extra) : (1 + Math.floor(extra)) + "–" + (1 + Math.ceil(extra));
}

function explainSplit(rats) {
  if (rats === 1) return "单鼠必为游侠，从侦察员、飞鼠中随机抽一职。";
  if (rats === 2) return "一只必为游侠。另一只先随机抽到先锋或支援，再从该组抽一职。";
  if (rats === 3) return "先锋、游侠、支援各 1 只，三组都到齐。";
  if (rats < 6) return "三组先各抽一职，再随机选 " + (rats - 3) + " 组各补一职。所有职业都不重复。";
  if (rats === 6) return "每组 2 只。先锋、游侠四职全部到齐，支援三职随机抽两职。";
  if (rats === jobs.length) return "七职到齐，每职刚好 1 只。";
  const extra = rats - jobs.length;
  const base = 1 + Math.floor(extra / repeatable.length);
  const rest = extra % repeatable.length;
  return "支援三职各 1 只。先锋、游侠四职各 " + base + " 只" +
    (rest ? "，其中 " + rest + " 职再各加 1 只。" : "。");
}

function simulate() {
  const seats = +$("capacity").value;
  $("joined").max = seats;
  $("chefs").max = seats - 1;
  const n = +$("joined").value,
    wanted = +$("chefs").value,
    c = Math.min(wanted, n - 1),
    rats = n - c;
  for (const key of ["capacity", "joined", "chefs"]) $(key + "N").textContent = $(key).value;
  $("cookN").textContent = c;
  $("ratN").textContent = rats;
  $("freeN").textContent = seats - n;

  const roster = drawJobs(rats);
  const chefs = drawBatches(chefStyles, c);
  $("chart").innerHTML =
    chefs.map((r) => '<span class="cook">' + esc(r.name) + "</span>").join("") +
    roster.map((r) => '<span data-duty="' + esc(r.job.group) + '">' + esc(r.name) + "</span>").join("") +
    '<span class="vacant">·</span>'.repeat(seats - n);
  $("outcome").innerHTML = duties.map((duty) =>
    '<span data-duty="' + esc(duty) + '">' + esc(duty) + " " + roster.filter((r) => r.job.group === duty).length + "</span>"
  ).join("");
  $("jobs").innerHTML = teams.flatMap((team) => team.map((item) => {
    const { name, job } = item;
    const count = roster.filter((r) => r === item).length;
    return (
      '<tr><th scope="row">' + esc(name) + '</th><td><span data-duty="' + esc(job.group) + '">' +
      esc(job.group) + "</span> " + esc(job.position) + "</td>" +
      '<td class="range">' + jobRange(job, team.length, rats) + '</td><td class="example">' + count + "</td>" +
      '<td class="action">' + esc(job.action) + '</td><td class="effect">' + esc(job.effect) + "</td></tr>"
    );
  })).join("");
  $("split").textContent = explainSplit(rats);
  const hints = [];
  if (c < wanted) hints.push("实际人数不足，厨师自动减少到 " + c + " 人。");
  if (n > 16) hints.push("超过 16 人属于实验范围，未做联机压力测试。");
  $("warning").textContent = hints.join("");
  document.querySelectorAll("#presets button").forEach((b) => {
    b.classList.toggle("on", seats === n && b.dataset.n === n + "," + wanted);
  });
}
$("another").onclick = simulate;
document.querySelectorAll(".config input").forEach((el) => (el.oninput = simulate));
document.querySelectorAll("#presets button").forEach(
  (b) =>
    (b.onclick = () => {
      const [cap, c] = b.dataset.n.split(",");
      $("capacity").value = cap;
      $("joined").max = cap;
      $("joined").value = cap;
      $("chefs").max = cap - 1;
      $("chefs").value = c;
      simulate();
    }),
);
setGroup(all);
recipes("全部玩法");
simulate();

if (["ideas", "teams"].includes(location.hash.slice(1))) page(location.hash.slice(1));
