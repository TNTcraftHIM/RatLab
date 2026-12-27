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
    .map(({ name: title, query: term, status: tag, play, counter, source: code }, i) => {
      if (mode !== modes[0] && mode !== tag) return "";
      return (
        '<div class="idea"><div class="between"><span class="idx">' +
        String(i + 1).padStart(2, "0") +
        '</span><span class="tag ' +
        (tag === "设计草案" ? "caution" : "") +
        '">' +
        esc(tag) +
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
function simulate() {
  const seats = +$("capacity").value;
  $("joined").max = seats;
  $("chefs").max = seats - 1;
  const n = +$("joined").value,
    wanted = +$("chefs").value,
    c = Math.min(wanted, n - 1);
  for (const key of ["capacity", "joined", "chefs"]) $(key + "N").textContent = $(key).value;
  $("cookN").textContent = c;
  $("ratN").textContent = n - c;
  $("freeN").textContent = seats - n;
  $("chart").innerHTML = Array.from({ length: seats }, (_, i) =>
    i < c ? '<span class="cook">厨</span>' : i < n ? "<span>鼠</span>" : '<span class="vacant">·</span>',
  ).join("");
  const rats = n - c;
  const base = Math.floor(rats / 7);
  const extra = rats % 7;
  const split = base === 0
    ? "随机抽出 " + rats + " 种职业，各 1 只"
    : "七种职业各 " + base + " 只" + (extra ? "，另有 " + extra + " 种各加 1 只" : "");
  $("cooldowns").textContent =
    "若随机均分，" + split + "。短冲和截击个人冷却 30 秒，挣脱 60 秒，换位 20 秒。" +
    "厨师用 F7 选一种主技能，团队冷却 30 秒。";
  $("warning").textContent =
    c < wanted
      ? "实际人数不足，厨师自动减少到 " + c + " 人，保证至少一只老鼠。"
      : n > 16
        ? "超过 16 人属于实验范围，未做联机压力测试。"
        : rats === 1
          ? "只有一只鼠，换位师没有队友可换。自选时建议换个职业。"
          : c === 1 && rats === 7
            ? "开启随机均分后，七种鼠职正好各一只。"
            : "默认一名厨师。只有实际到场的玩家会获得角色。";
}
document.querySelectorAll(".config input").forEach((el) => (el.oninput = simulate));
document.querySelectorAll("#presets button").forEach(
  (b) =>
    (b.onclick = () => {
      let [cap, c] = b.dataset.n.split(",");
      $("capacity").value = cap;
      simulate();
      $("joined").value = cap;
      $("chefs").value = c;
      simulate();
    }),
);
setGroup(all);
recipes("全部玩法");
simulate();

if (["ideas", "teams"].includes(location.hash.slice(1))) page(location.hash.slice(1));
