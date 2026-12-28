"use strict";
// Node.js 20+，无需安装依赖。可追加一个 .room 路径，检查导出的地图。
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const html = fs.readFileSync(path.join(__dirname, "room-editor.html"), "utf8");
const scripts = [...html.matchAll(/<script id="(\w+)">([\s\S]*?)<\/script>/g)];
assert.deepEqual(scripts.map(m => m[1]), ["model","view"]);
assert.doesNotMatch(html, /<(?:script|link|img|iframe)\b[^>]*\b(?:src|href)=|https?:\/\//i);
const model = scripts[0][2], view = scripts[1][2];
const {assemble, generate, inspect, makePlan, paintCell, sample, readBytes, exportRoom, parseRoom, doorName} =
  vm.runInNewContext(model + "\n({assemble,generate,inspect,makePlan,paintCell,sample,readBytes,exportRoom,parseRoom,doorName})",
    {TextEncoder, TextDecoder});

// 独立计算最短路。按格反复松弛距离，绕开页面用的邻接表和队列。
function distances(g, start, held) {
  const dist = Array(24).fill(Infinity);
  dist[start] = 0;
  for (let pass = 0; pass < 23; pass++) {
    let changed = false;
    for (const e of g.edges) {
      if (e === held || e.kind === "wall" || (start === 17 && e.kind === "hole")) continue;
      const {a,b} = e;
      if (dist[a] > dist[b]+1) { dist[a] = dist[b]+1; changed = true; }
      if (dist[b] > dist[a]+1) { dist[b] = dist[a]+1; changed = true; }
    }
    if (!changed) break;
  }
  return dist;
}

function checkPlan(g) {
  const c = inspect(g);
  assert.equal(g.rooms.length,24);
  assert.equal(g.edges.length,38);
  assert.equal(new Set(g.edges.map(doorName)).size,38);
  assert.ok([4,5].includes(g.goals[0]) && [21,22].includes(g.goals[1]) && g.goals[2]===17);
  const degree = Array(24).fill(0);
  for (const {a,b,kind} of g.edges) {
    assert.ok(a >= 0 && b < 24 && (b === a+6 || (b === a+1 && b%6 !== 0)));
    assert.equal(kind === "open", g.rooms[a] === g.rooms[b]);
    if (kind === "open") { degree[a]++; degree[b]++; }
  }
  let straight = 0;
  for (let id = 0; id < 8; id++) {
    const cells = degree.map((_,i) => i).filter(i => g.rooms[i] === id);
    assert.deepEqual(cells.map(i => degree[i]).sort(),[1,1,2]);
    if ([2,12].includes(cells[2]-cells[0])) straight++;
  }
  assert.ok(straight > 0 && straight < 8);
  assert.equal(c.straight,straight);
  const rat = distances(g,6), chef = distances(g,17);
  const lengths = route => Array.from(route.paths, p => p ? p.length-1 : Infinity);
  assert.deepEqual(lengths(c.rat),rat);
  assert.deepEqual(lengths(c.chef),chef);
  assert.equal(c.trials.length,g.edges.filter(e => e.kind === "door").length);
  let double = false;
  for (const trial of c.trials) {
    const after = distances(g,6,trial.edge);
    assert.deepEqual(lengths(trial.after),after);
    const lost = Array.from(g.goals).filter(i => Number.isFinite(rat[i]) && after[i] === Infinity);
    assert.deepEqual(Array.from(trial.lost),lost);
    if (lost.length >= 2) double = true;
  }
  const valid = !rat.includes(Infinity) && !chef.includes(Infinity) && !double && g.edges.some(e => e.kind === "hole");
  assert.equal(!c.problem,valid);
  if (valid) {
    const data = exportRoom(g);
    assert.ok(Buffer.byteLength(data) <= 1024);
    assert.deepEqual(parseRoom(data),g);
  } else assert.throws(() => exportRoom(g));
  return valid;
}

let accepted = 0;
for (let i = 0; i < 1000; i++) {
  if (checkPlan(assemble(i))) accepted++;
  const {g,seed} = generate(i);
  assert.equal(inspect(g).problem,"");
  assert.deepEqual(g,assemble(seed));
  assert.equal(generate(seed).seed,seed);
}
assert.equal(accepted,336);
for (const [input,expected] of [[0,1],[4,5],[8,9],[21,22],[2072,7],[2073,130],[4843,12],[2147483647,-2147483648]])
  assert.equal(generate(input).seed,expected);
for (const seed of [-2147483648,-1,999999]) assert.ok(checkPlan(generate(seed).g));
for (const seed of [NaN,1.5,-2147483649,2147483648]) assert.throws(() => generate(seed));

const demo = inspect(assemble(130));
const held = demo.trials.find(t => doorName(t.edge) === "C1-D1");
assert.deepEqual([demo.rat.paths[4].length,held.after.paths[4].length,held.after.paths[22].length],[6,10,7]);
assert.match(inspect(assemble(4)).problem,/鼠从/);
assert.match(inspect(assemble(8)).problem,/厨师从/);
assert.equal(inspect(assemble(21)).cuts[0].lost.length,2);
assert.match(inspect(assemble(21)).problem,/守住/);
const allDoors = assemble(130);
for (const e of allDoors.edges) if (e.kind === "hole") e.kind = "door";
assert.match(inspect(allDoors).problem,/鼠洞/);
const allStraight = makePlan(Array.from({length:24},(_,i) => Math.floor(i/3)),4,22);
assert.match(inspect(allStraight).problem,/直廊/);
const painted = assemble(130);
paintCell(painted,0,1);
assert.equal(painted.edges[0].kind,"open");
assert.equal(painted.edges[1].kind,"wall");
assert.equal(inspect(painted).bad.length,2);
assert.throws(() => exportRoom(painted));

// 覆盖 RoomTemplates 的物理文件限制、行格式、开口冲突和拓扑拒绝。
const quay = parseRoom(sample);
assert.ok(checkPlan(quay));
assert.deepEqual(Array.from(quay.goals),[5,21,17]);
const exact = sample.replace("doors ", "doors " + " ".repeat(1024 - Buffer.byteLength(sample)));
for (const data of [sample, exact, "\uFEFF"+sample, sample.trimEnd(), sample.replaceAll("\n","\r\n"),
  sample.replaceAll("\n","\r"),sample.replace("A1-A2","A2-A1")])
  assert.deepEqual(readBytes(Buffer.from(data)),quay);
const isolated = sample.replace("A1-A2 ", "").replace(" A3-A4 B2-C2", "");
const broken = [
  sample.replace("/1","/2"),sample.replace("AAABBC","AABBC"),sample.replace("AAABBC","IAABBC"),
  sample.replace("AAABBC","BAABBC"),sample.replace("bell F1","bell D1"),sample.replace("valve D4","valve E1"),
  sample.replace("A1-A2","F1-A2"),sample.replace("A1-A2","A1-B1"),sample.replace("A1-A2","A1-B2"),
  sample.replace("A1-A2","A1-A2 A2-A1"),sample.replace("holes ","holes A1-A2 "),sample+"\nscript",
  isolated, isolated.replace("holes ","holes A1-A2 "), isolated.replace("doors ","doors A1-A2 "),
  sample+"\n",sample.replace("bell ","bell  "),sample.replace(/^holes .*$/m,"holes"),
  sample.replace("A1-A2","A1-A0"), "\uFEFF\uFEFF"+sample,exact+" ","\uFEFF"+exact,
  Buffer.concat([Buffer.from(sample),Buffer.from([0xc0,0xff])])
];
for (const [i,data] of broken.entries()) assert.throws(() => readBytes(Buffer.from(data)), "拒绝样例 "+i);

// 运行真实页面事件，替身只提供按钮、文本和下载接口，不判断浏览器排版。
async function exerciseView() {
  const nodes = {}, handlers = {};
  let download, blob;
  const make = tag => ({
    tagName:tag.toUpperCase(), children:[], style:{setProperty(){}},
    setAttribute(k,v) { this[k] = v; },
    appendChild(child) { this.children.push(child); if (child.id) nodes[child.id] = child; },
    click() {
      if (tag === "a") download = this.download;
      if (!this.disabled && this.onclick) this.onclick();
    },
    remove() {}
  });
  for (const [,tag,id] of html.matchAll(/<(\w+)[^>]*\bid="([^"]+)"/g)) nodes[id] = make(tag);
  for (const id of ["bell","sink","targets"]) {
    const group = html.split('id="'+id+'"')[1].split("</div>")[0];
    for (const token of group.matchAll(/<button>/g)) nodes[id].appendChild(make("button"));
  }
  const document = {getElementById:id => nodes[id], createElement:make, body:make("body"),
    addEventListener:(name, handler) => { handlers[name] = handler; }};
  const URL = {createObjectURL(value) { blob = value; return "blob:test"; }, revokeObjectURL(){}};
  vm.runInNewContext(model + "\n" + view, {document,URL,Blob,TextEncoder,TextDecoder,setTimeout:fn=>fn()});
  const initial = nodes.data.value;
  assert.equal(nodes.source.textContent,"种子 130");
  assert.equal(nodes.export.disabled,false);
  assert.equal(nodes.hits.children.length,62);
  nodes.test.click();
  assert.match(nodes.steps.textContent,/5 步.*9 步/);
  const guard = nodes.guard.value;
  nodes.targets.children[1].click();
  assert.equal(nodes.guard.value,guard);
  assert.match(nodes.steps.textContent,/守门后 6 步/);
  nodes.edit.click();
  for (const kind of ["封墙","厨门","鼠洞"]) {
    nodes.e0.click();
    assert.ok(nodes.e0.title.includes("· "+kind));
  }
  nodes.palette.children[1].click();
  nodes.c0.click();
  assert.equal(nodes.export.disabled,true);
  handlers.keydown({key:"z",ctrlKey:true,preventDefault(){},target:document.body});
  assert.equal(nodes.data.value,initial);
  nodes.redo.click();
  assert.equal(nodes.export.disabled,true);
  nodes.sample.click();
  assert.equal(nodes.export.disabled,false);
  nodes.bell.children[0].click();
  nodes.sink.children[1].click();
  assert.match(nodes.data.value,/bell E1\nvalve E4/);
  nodes.seed.value = "2072";
  nodes.generate.onsubmit({preventDefault(){}});
  assert.equal(nodes.source.textContent,"种子 7");
  assert.match(nodes.notice.textContent,/备用种子/);
  const before = nodes.data.value;
  const fileEvent = file => nodes.file.onchange({target:{files:[file]}});
  await fileEvent({name:"bad.room",size:1025,arrayBuffer() { throw new Error("不应读取超限文件"); }});
  assert.match(nodes.notice.textContent,/超过 1024/);
  assert.equal(nodes.data.value,before);
  await fileEvent({name:"bad.room",size:2,arrayBuffer:async()=>Buffer.from([0xf1,0xc1])});
  assert.match(nodes.notice.textContent,/UTF-8/);
  assert.equal(nodes.data.value,before);
  await fileEvent({name:"Practice.room",size:sample.length,arrayBuffer:async()=>Buffer.from(sample)});
  assert.equal(nodes.data.value,exportRoom(quay));
  nodes.export.click();
  assert.equal(download,"Practice.room");
  assert.equal(await blob.text(),exportRoom(quay));
  nodes.undo.click();
  assert.equal(nodes.data.value,before);
  assert.doesNotMatch(nodes.map.innerHTML,/NaN|undefined/);
}

exerciseView().then(() => {
  console.log("通过 1,000 个种子，其中原始布局直接通过 "+accepted+" 个。回退、守门、绘制、撤销和 "+broken.length+" 个拒绝样例均通过。");
  if (process.argv[2]) {
    const file = process.argv[2];
    assert.ok(fs.statSync(file).size <= 1024,".room 文件不得超过 1024 字节");
    const g = readBytes(fs.readFileSync(file));
    assert.ok(checkPlan(g));
    console.log(path.basename(file)+" 通过校验。");
  }
}).catch(error => { console.error(error); process.exitCode = 1; });
