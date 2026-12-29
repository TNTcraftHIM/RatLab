// 检查交付的单文件地图对照，坐标来自游戏内连续行走检查。
const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");
const html = fs.readFileSync(__dirname + "/remix-paths.html", "utf8");
// 玩家从大厅按顺序寻找这四个入口。跟随游戏词表核对，防止路线图沿用旧菜单。
const labels = new Map(fs.readFileSync(__dirname + "/../../extensions/RatLab.Rooms/Text/rooms.tsv", "utf8")
  .split(/\r?\n/).map(row => row.split("\t")));
let step = html.indexOf("F8");
assert.ok(step >= 0);
for (const key of ["rooms.menu", "rooms.select", "rooms.remix", "rooms.remix-layout"]) {
  const label = labels.get(key);
  assert.ok(label);
  const next = html.indexOf(label, step);
  assert.ok(next >= step, key);
  step = next + label.length;
}
const code = [...html.matchAll(/<script id="(\w+)">([\s\S]*?)<\/script>/g)];
assert.deepEqual(code.map(m => m[1]), ["routes", "board"]);
const {lines, choices, distance} = vm.runInNewContext(code[0][2] + "\n({lines, choices, distance})");
const native = fs.readFileSync(__dirname + "/../../extensions/Practice/RemixRouteChecks.cs", "utf8");
const circuit = native.slice(native.indexOf("Vector3[] ShortLoops()"), native.indexOf("Vector3[] route, detour;"));
const points = [...circuit.matchAll(/P\(([\d.]+)f?, ([\d.]+)f?\)/g)].map(m => [Number(m[1]), Number(m[2])]);
assert.deepEqual([...lines.north.slice(1), lines.mid[0], ...lines.south.slice(1), lines.mid[0]].map(p => [...p]), points);
assert.deepEqual([distance(lines.north), distance(lines.mid), distance(lines.south)], [22, 10, 22]);
for (const plan of ["A","E","F"]) {
  for (const player of ["rat","chef"]) {
    for (const route of ["mid","north","south"]) {
      for (const bell of ["0","1"]) {
        const c = choices({plan,player,route,bell});
        const canPass = plan === "E" || plan === "F" && player === "rat";
        assert.equal(c.open, canPass);
        assert.equal(c.station[1] > 13, bell === "1");
        assert.equal(c.selected, !canPass && route === "mid" ? "north" : route);
        assert.equal(c.length, canPass && route === "mid" ? 10 : 22);
      }
    }
  }
}
const element = () => ({
  style: {},
  classList: { toggle(name, flag) { this[name] = flag; } },
  setAttribute(name, value) { this[name] = String(value); }
});
const nodes = new Map([...html.matchAll(/ id="([^"]+)"/g)].map(m => [m[1],element()]));
for (const [,id,content] of html.matchAll(/class="options" id="(\w+)"[^>]*>([\s\S]*?)<\/div>/g)) {
  const buttons = [...content.matchAll(/data-value="(\w+)"/g)].map(m => ({
    ...element(), dataset: {value:m[1]},
    addEventListener(type, action) { this[type]=action; }
  }));
  nodes.get(id).querySelectorAll = type => { assert.equal(type, "button"); return buttons; };
}
const get = id => nodes.get(id);
const context = {document:{body:element(),getElementById:get}};
vm.runInNewContext(code.map(m => m[2]).join("\n"), context);
function click(key, value) {
  const button = get(key).querySelectorAll("button").find(b => b.dataset.value === value);
  assert.ok(!button.disabled);
  button.click();
  for (const k of ["plan","player","route","bell"])
    assert.equal(get(k).querySelectorAll("button").filter(b => b["aria-pressed"] === "true" && !b.disabled).length, 1);
}
assert.equal(get("distance").textContent, "10 米");
click("player","chef");
assert.equal(get("distance").textContent, "22 米");
assert.equal(get("mid").style.display, "none");
click("route","south");
assert.equal(get("south").classList.active, true);
click("plan","E");
assert.equal(get("mid").classList.active, true);
assert.equal(get("mid").style.display, "");
click("plan","A");
click("player","rat");
assert.equal(get("mid").style.display,"none");
const previous = get("station").transform;
click("bell","0");
assert.notEqual(previous, get("station").transform);
console.log("Three original-room routes, both sides, 36 choices and live controls agree.");
