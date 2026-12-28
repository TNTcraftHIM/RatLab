// Node.js 20+，在本目录执行 node verify-rooms.cjs 或 node verify-rooms.cjs 130
const assert = require("node:assert/strict");
const source = require("node:fs").readFileSync(__dirname + "/room-lab.html", "utf8");
const scripts = [...source.matchAll(/<script id="(\w+)">([\s\S]*?)<\/script>/g)];
assert.deepEqual(scripts.map(m => m[1]), ["model", "view"]);
const run = (js, context) => require("node:vm").runInNewContext(js, context);
const {assemble, inspect, suggest, cellName, doorName, names} =
  run(scripts[0][2] + "\n({assemble,inspect,suggest,cellName,doorName,names})", {});
const examine = seed => inspect(assemble(seed));

// 独立核对走法。直接对相邻格反复松弛距离，不读页面的路径和遍历顺序。
function distances(g, start, held) {
  const dist = Array(24).fill(Infinity);
  dist[start] = 0;
  const edges = g.edges.filter(e => e !== held && (e.kind === "open" ||
    e.kind === "door" || (e.kind === "hole" && start === 6)));
  let changed = true;
  while (changed) {
    changed = false;
    for (const {a, b} of edges) {
      if (dist[b] > dist[a]+1) { dist[b] = dist[a]+1; changed = true; }
      if (dist[a] > dist[b]+1) { dist[a] = dist[b]+1; changed = true; }
    }
  }
  return dist;
}
function verify(seed) {
  const c = examine(seed), {g, rat, chef, trials} = c;
  assert.equal(JSON.stringify(g), JSON.stringify(assemble(seed)));
  assert.ok([4,5].includes(g.goals[0]) && [21,22].includes(g.goals[1]) && g.goals[2] === 17);
  const degree = Array(24).fill(0), shapes = new Set();
  assert.equal(new Set(g.edges.map(e => e.a*24 + e.b)).size, 38);
  for (const {a, b, kind} of g.edges) {
    assert.ok(a >= 0 && b < 24 && (b-a === 6 || (b-a === 1 && b%6 !== 0)));
    assert.equal(kind === "open", g.rooms[a] === g.rooms[b]);
    if (kind === "open") { degree[a]++; degree[b]++; }
  }
  for (let room = 0; room < 8; room++) {
    const cells = degree.map((_,i) => i).filter(i => g.rooms[i] === room);
    assert.deepEqual(cells.map(i => degree[i]).sort(), [1,1,2]);
    shapes.add([2,12].includes(cells[2]-cells[0]) ? "直" : "折");
  }
  assert.equal(shapes.size, 2);
  const fromCage = distances(g,17), fromNest = distances(g,6);
  for (const [view, expected] of [[rat,fromNest], [chef,fromCage]]) {
    assert.deepEqual(Array.from(view.paths, p => p ? p.length-1 : Infinity), expected);
    assert.equal(view.reached, expected.filter(Number.isFinite).length/3);
  }
  const doors = g.edges.filter(e => e.kind === "door" && fromCage[e.a] < Infinity);
  assert.deepEqual(trials.map(t => t.edge), doors);
  let cut = false;
  for (const trial of trials) {
    const dist = distances(g,6,trial.edge);
    assert.deepEqual(Array.from(trial.after.paths, p => p ? p.length-1 : Infinity), dist);
    const lost = g.goals.filter(i => fromNest[i] < Infinity && dist[i] === Infinity);
    assert.deepEqual(trial.lost, lost);
    if (lost.length >= 2) cut = true;
  }
  assert.equal(c.verdict, fromNest.includes(Infinity) ? "断路" : fromCage.includes(Infinity) ? "窄口" : cut ? "双守" : "通过");
  return c;
}

const demo = verify(130), [bell,valve] = demo.g.goals;
const held = suggest(demo, bell);
assert.equal(demo.verdict, "通过");
assert.deepEqual([held.edge.a,held.edge.b], [2,3]);
assert.deepEqual([demo.rat.paths[bell].length,held.after.paths[bell].length,held.after.paths[valve].length], [6,10,7]);
assert.equal(verify(4).rat.reached, 1);
assert.equal(verify(8).verdict, "窄口");
assert.equal(verify(21).verdict, "双守");
assert.equal(verify(21).cut.lost.length, 2);

// 保持种子和房间不变，逐步封死窝口。无路、仅鼠可走和单门全守必须能区分。
const altered = assemble(130);
const exits = altered.edges.filter(e => e.kind !== "open" &&
  (altered.rooms[e.a] === altered.rooms[6] || altered.rooms[e.b] === altered.rooms[6]));
const last = exits.find(e => e.kind === "door");
exits.forEach(e => e.kind = "wall");
assert.equal(inspect(altered).verdict, "断路");
last.kind = "hole";
assert.equal(inspect(altered).verdict, "窄口");
last.kind = "door";
assert.equal(inspect(altered).cut.lost.length, 3);

// 离线执行页面脚本，核对样例按钮、改换目标和守门选择。此处不模拟浏览器排版。
const nodes = Object.fromEntries([...source.matchAll(/\bid="([^"]+)"/g)].map(m =>
  [m[1], {children:[], setAttribute(k,v) { this[k] = v; }}]));
const buttons = [];
for (const [,key,value] of source.matchAll(/<button data-(mode|index|seed)="([^"]+)"/g)) {
  const b = {dataset:{[key]:value}, setAttribute(k,v) { this[k] = v; }};
  nodes[{mode:"layers",index:"targets",seed:"samples"}[key]].children.push(b);
  buttons.push(b);
}
const document = {getElementById: k => nodes[k], querySelectorAll: () => buttons};
run(scripts.map(m => m[2]).join("\n"), {document});
assert.equal(nodes.delta.textContent, "4 步");
assert.match(nodes.advice.textContent, /水阀只需 6 步/);
const selected = nodes.guard.value;
nodes.targets.children[1].onclick();
assert.equal(nodes.guard.value, selected);
assert.equal(nodes.after.textContent, "6 步");
nodes.guard.onchange({target:{value:"1"}});
assert.equal(nodes.guard.value, "1");
for (const [i,result] of ["通过","双守","窄口","断路"].entries()) {
  nodes.samples.children[i].onclick();
  assert.ok(nodes.flag.textContent.includes(result));
  for (const target of nodes.targets.children) for (const layer of nodes.layers.children) {
    target.onclick();
    layer.onclick();
    assert.doesNotMatch(nodes.map.innerHTML + nodes.advice.textContent, /NaN|undefined/);
  }
}

const seed = process.argv[2];
if (seed !== undefined) {
  assert.match(seed, /^\d{1,6}$/);
  const c = verify(Number(seed));
  console.log("种子", c.g.seed, c.verdict, "鼠、厨师可达房间", c.rat.reached, c.chef.reached);
  console.log("逐行房间编号", c.g.rooms.map(id => id+1).join("").match(/.{6}/g));
  const trial = c.cut || suggest(c, c.g.goals[0]) || c.trials[0];
  console.log("试守", trial ? doorName(trial.edge) : "无门可守");
  const length = path => path ? path.length-1+" 步" : "不通";
  for (const [i,cell] of c.g.goals.entries()) {
    console.log(names[i], cellName(cell), length(c.rat.paths[cell]), "→", trial ? length(trial.after.paths[cell]) : "—");
  }
} else {
  const counts = {};
  for (let i = 0; i < 1000; i++) {
    const result = verify(i).verdict;
    counts[result] = (counts[result] || 0)+1;
  }
  verify(999999);
  console.log("种子 0–999 检查通过", counts, "另验上限 999999 和三个封门反例。");
}
