"use strict";
// Node.js 20+，无需安装依赖。可追加多个 .room 或 .tmj 路径，检查导出的地图。
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const html = fs.readFileSync(path.join(__dirname, "room-editor.html"), "utf8");
const scripts = [...html.matchAll(/<script id="(\w+)">([\s\S]*?)<\/script>/g)];
assert.deepEqual(scripts.map(m => m[1]), ["model","view"]);
const tabIcon = /<link rel="icon" href="data:image\/svg\+xml,[^"]*">/;
assert.match(html, tabIcon);
assert.doesNotMatch(html.replace(tabIcon,""), /<(?:script|link|img|iframe)\b[^>]*\b(?:src|href)=|https?:\/\//i);
const model = scripts[0][2], view = scripts[1][2];
const compare = process.argv[2] === "--tiled-output";
if (compare) assert.equal(process.argv.length,4,"需要一个包含五张 Tiled 导出样例的目录");
const {assemble, generate, inspect, makePlan, paintCell, sample, readBytes, exportRoom, parseRoom, doorName,readTmj,exportTmj} =
  vm.runInNewContext(model + "\n({assemble,generate,inspect,makePlan,paintCell,sample,readBytes,exportRoom,parseRoom,doorName,readTmj,exportTmj})",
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
  assert.deepEqual(readTmj(Buffer.from(exportTmj(g))),g);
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

// 不靠同一对转换函数的往返来推断坐标方向。按码头原图单独核对左上、右下和两向共边。
const reference = exportTmj(quay);
const mapOf = () => JSON.parse(reference);
const layer = (m,name) => m.layers.find(l=>l.name===name);
const points = (m,name) => layer(m,name).objects;
const testMap = m => readTmj(Buffer.from(JSON.stringify(m)));
const pointAt = (m,name,x,y) => points(m,name).find(o=>o.x===x && o.y===y);
const base = mapOf();
assert.equal(base.layers.length,11);
assert.deepEqual(base.tilesets,[]);
assert.equal(pointAt(base,"A",0,0).width,128);
assert.equal(pointAt(base,"G",640,384).height,128);
assert.equal(pointAt(base,"Doors",64,128).point,true); // A1-A2
assert.equal(pointAt(base,"Doors",384,64).point,true); // C1-D1
assert.equal(pointAt(base,"Holes",256,320).point,true); // B3-C3
assert.equal(pointAt(base,"Stations",704,64).name,"Bell");
assert.equal(pointAt(base,"Stations",448,448).name,"Valve");
assert.equal(pointAt(base,"Stations",64,192).name,"Nest");
assert.equal(pointAt(base,"Stations",704,320).name,"Cage");
assert.doesNotMatch(reference,/"(?:source|template|image|properties|gid)"\s*:/i);
assert.throws(()=>exportTmj(painted));
const changed = mapOf();
const hole = pointAt(changed,"Holes",256,320);
points(changed,"Holes").splice(points(changed,"Holes").indexOf(hole),1);
points(changed,"Doors").push(hole);
pointAt(changed,"Stations",704,64).x=576;
pointAt(changed,"Stations",448,448).x=576;
const edited = testMap(changed);
assert.deepEqual(Array.from(edited.goals),[4,22,17]);
assert.equal(edited.edges.find(e=>doorName(e)==="B3-C3").kind,"door");
assert.deepEqual(readBytes(Buffer.from(exportRoom(edited))),edited);
const saved = mapOf();
saved.tiledversion = "1.12.2";
saved.compressionlevel = -1;
saved.layers.reverse();
for (const l of saved.layers) {
  l.objects.reverse();
  l.locked = false;
  for (const o of l.objects) {
    delete o.type;
    o.class = ""; // Tiled 1.9
    o.opacity = 1;
  }
}
assert.deepEqual(testMap(saved),quay);
const limit = 64*1024;
for (const text of ["\uFEFF"+reference,reference.padEnd(limit," ")]) assert.deepEqual(readTmj(Buffer.from(text)),quay);
const invalidMaps = [
  m=>m.infinite=true, m=>m.orientation="isometric", m=>m.width=8, m=>m.height=5, m=>m.type="tileset",
  m=>m.tilewidth=127, m=>m.tileheight=0, m=>m.tilewidth=m.tileheight=95, m=>m.version="2.0",
  m=>m.compressionlevel=1e20,
  m=>m.tilesets.push({source:"external.tsx"}), m=>m.properties=[{type:"file",value:"path"}],
  m=>m.layers[0].objects[0].template="external.tx", m=>m.layers[0].image="image.png",
  m=>m.layers[0].type="tilelayer", m=>m.layers[0].type="group", m=>m.layers[0].offsetx=1,
  m=>m.layers[0].parallaxx=0, m=>m.layers[0].y=1, m=>m.layers[0].visible=false, m=>m.layers[0].opacity=0,
  m=>m.layers[0].id=m.layers[1].id, m=>m.layers[0].name="B", m=>m.layers[0].name="Extras",
  m=>m.layers[0].objects[0].gid=8, m=>m.layers[0].objects[0].rotation=90, m=>m.layers[0].objects[0].ellipse=true,
  m=>m.layers[0].objects[0].properties=[{type:"file",value:"tile"}], m=>m.layers[0].objects[0].type="Trigger",
  m=>m.layers[0].objects[0].x=-128, m=>m.layers[0].objects[0].x=64, m=>m.layers[0].objects[0].x=128,
  m=>m.layers[0].objects[0].width=64, m=>m.layers[0].objects.pop(), m=>m.layers.pop(),
  m=>m.nextobjectid=2, m=>m.nextlayerid=1, m=>m.layers[0].objects[0].id=m.layers[1].objects[0].id,
  m=>points(m,"Doors")[0].point=false, m=>points(m,"Doors")[0].x=0, m=>points(m,"Doors")[0].y=0,
  m=>points(m,"Doors")[0].x=0.001, m=>points(m,"Doors")[0].y=64, m=>points(m,"Doors")[0].x="64",
  m=>Object.assign(points(m,"Doors")[0],{x:128,y:64}), // A1-B1 同房
  m=>Object.assign(points(m,"Doors")[0],{x:256,y:320}), // 与 B3-C3 鼠洞冲突
  m=>points(m,"Holes").length=0, m=>points(m,"Doors").length=0,
  m=>points(m,"Stations")[0].name="Valve", m=>points(m,"Stations")[0].x=640, m=>points(m,"Stations")[0].x=64,
  m=>points(m,"Stations")[2].y=320, m=>points(m,"Stations")[3].x=576,
  m=>points(m,"Stations").shift(), m=>points(m,"Stations")[0].name="constructor"
];
for (const mutate of invalidMaps) {
  const m=mapOf();
  mutate(m);
  assert.throws(()=>testMap(m),e=>e.name==="Error" && /[\u4E00-\u9FFF]/.test(e.message),String(mutate));
}
const invalidBytes = ["{}", "null", "{", "[]", "<map/>", Buffer.from([0xff,0xc1]),reference.padEnd(limit+1," "),
  reference.replace('"type": "map"','"type":"other","type":"map"'),
  reference.replace('"layers": [','"lay\\u0065rs":[],"layers":['),
  reference.replace('"type": "map"','"__proto__":{},"type":"map"')];
for (const data of invalidBytes) assert.throws(()=>readTmj(Buffer.from(data)));

// 两张手绘图与三份内置资源分开放置。试守示例只更改预览，不更改导出的地图。
const examplesToCheck = [
  ["Quayside","码头",1,"F2-F3",5,7],
  ["TwinLocks","双闸回廊",3,"C1-D1",5,5],
  ["Switchback","折返廊",3,"D1-E1",6,6],
  ["ScreenedHatch","传菜窗",1,"D3-D4",4,6],
  ["SplitDining","分席厅",3,"C2-D2",6,8]
];
assert.match(html,/BepInEx\/config\/RatLab\/Layouts\/Practice\.room/);
// 菜单名从游戏词表读取，改名后这里会先报出过期的说明。第 1 列中文，第 2 列英文。
const labels = new Map(["../Text/rooms.tsv","../../../src/RatLab.Advanced/Text/settings.tsv"].flatMap(file =>
  fs.readFileSync(path.join(__dirname,file),"utf8").split(/\r?\n/).map(row => [row.split("\t")[0],row.split("\t")])));
const menu = (key, column=1) => { const row=labels.get(key); assert.ok(row?.[column],key); return row[column]; };
// 从大厅菜单起，依次找到地图来源、自制地图和拼房地图。
const followsMenu = (copy, column, file) => {
  let step = 0;
  for (const key of ["rooms.menu","rooms.select","rooms.title","rooms.drawing"]) {
    const next = copy.indexOf(menu(key,column),step);
    assert.ok(next>=0,file+" 选图步骤缺少 "+menu(key,column));
    step = next+menu(key,column).length;
  }
};
// 编辑器和工坊可以跨版本使用。只检查玩家指引，保留 Tiled 与 .room 的格式版本。
for (const file of ["room-editor.html","Tiled/README.md","Workshop/start.html.in","Workshop/start.txt",
                    "Workshop/tiled.txt","Workshop/twin.html.in"]) {
  const copy = file==="room-editor.html" ? html : fs.readFileSync(path.join(__dirname,file),"utf8");
  assert.doesNotMatch(copy,/Rat Lab\s+(?:\/\s*)?v\d+|v\d+(?:\.\d+)*\s*(?:六插件包|plugins|原餐厅对抗|Restaurant Versus)|ratlab\.rooms\.\d+/i,
    file+" 不应写死包版本或地图频道");
  assert.doesNotMatch(copy,/双击“自制地图”|按反斜杠键|press backslash/i,file+" 应从练习菜单选自制地图");
  if (file !== "Workshop/twin.html.in")
    assert.match(copy,/拼房与自制 → 自制地图/,file+" 应指明自制地图的分类");
  if (file === "Tiled/README.md")
    assert.match(copy,/Custom maps → Your map/);
}
for (const [file, ...columns] of [["room-editor.html",1],["Tiled/README.md",1,2],["Workshop/README.md",1],
    ["Workshop/start.html.in",1],["Workshop/start.txt",1],["Workshop/tiled.txt",1],["Workshop/twin.html.in",1,2],
    ["../../../examples/TwinTurns/index.html",1,2],["../../../examples/CageFork/README.md",1,2]]) {
  const copy = fs.readFileSync(path.join(__dirname,file),"utf8").replaceAll("&amp;","&");
  for (const column of columns) followsMenu(copy,column,file);
  assert.doesNotMatch(copy,/对局类型|自定义地图挑战|任务增强|原版地图增强|Match type|Custom map challenge|task enhancements/i,file+" 仍有旧菜单名");
}
assert.match(html,/同一份[^。<]*完整包/);
assert.match(html,/模组状态[^。<]*六个插件/);
for (const key of ["page.advanced","rooms.host-drawing"])
  assert.ok(html.includes(menu(key)),"房主带图说明缺少菜单项 "+menu(key));
assert.match(html,new RegExp(`进入挑战后[^。]*暂停[^。]*${menu("host.enabled")}[^。]*${menu("host.tasks")}`));
assert.doesNotMatch(html,/(?:关闭|关掉)[^。<]*职业对抗/,"挑战直接选图，保留餐厅预设");
assert.doesNotMatch(html,/仅供单人练习|快捷方式旁|[a-z]+:\/\/localhost/i);
const options = html.split('id="example"')[1].split("</select>")[0];
assert.deepEqual([...options.matchAll(/<option value="([a-zA-Z]+)">([^<]+)<\/option>/g)].map(m=>m.slice(1)),
  examplesToCheck.map(([key,title])=>[key,title]));

// 运行真实页面事件，替身只提供按钮、文本和下载接口，不判断浏览器排版。
function mount(hash = "") {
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
  vm.runInNewContext(model + "\n" + view, {document,URL,Blob,TextEncoder,TextDecoder,location:{hash},setTimeout:fn=>fn()});
  return {nodes,handlers,document,saved:()=>({download,blob})};
}

async function exerciseExamples() {
  for (const [key,name,start,door,normal,held] of examplesToCheck) {
    const custom = key==="ScreenedHatch" || key==="SplitDining";
    const folder = custom ? "Samples" : "../Layouts";
    const bytes = fs.readFileSync(path.join(__dirname,folder,key+".room"));
    const source = readBytes(bytes);
    const tmj = fs.readFileSync(path.join(__dirname,"Tiled",key+".tmj"));
    assert.deepEqual(readTmj(tmj),source);
    if (compare) {
      const saved = readTmj(fs.readFileSync(path.join(process.argv[3],key+".tmj")));
      assert.deepEqual(saved,source,key+" 经 Tiled 另存后改变了布局");
      assert.equal(exportRoom(saved),exportRoom(source),key+" 重新转换后布局不同");
      console.log("Tiled 外部导出核对通过",key,saved.rooms.length,"格",saved.edges.length,"条边");
    }
    assert.ok(checkPlan(source));
    const {nodes:n,saved} = mount("#"+key+"/guard");
    assert.equal(n.example.value,key);
    assert.ok(n.source.textContent.startsWith(name));
    assert.equal(n.hostInfo.hidden,!custom);
    assert.equal(n.soloInfo.hidden,custom);
    assert.equal(n.test["aria-pressed"],"true");
    assert.equal(n.origin.value,String(start));
    assert.equal(doorName(inspect(source).trials[+n.guard.value].edge),door);
    assert.ok(n.steps.textContent.includes("无人守 "+normal+" 步　守门后 "+held+" 步"),n.steps.textContent);
    assert.equal(n.data.value,exportRoom(source));
    if (custom) assert.equal(n.data.value,bytes.toString("utf8").replaceAll("\r\n","\n"));
    n.guard.value="-1";
    n.guard.onchange();
    assert.ok(!n.steps.textContent.includes("守门后"));
    assert.ok(n.arrival.hidden && n.arrivalNote.hidden && !n.arrival.textContent);
    n.edit.click();
    n.exampleTest.click();
    assert.ok(n.steps.textContent.includes("守门后 "+held+" 步"));
    for (const origin of ["0","1"]) {
      n.origin.value=origin;
      n.origin.onchange();
      assert.ok(n.arrival.hidden && n.arrivalNote.hidden && !n.arrival.textContent);
    }
    assert.ok(n.steps.textContent.startsWith("水槽 → 服务铃"));
    n.targets.children[1].click();
    assert.equal(n.origin.value,"3");
    assert.ok(n.steps.textContent.startsWith("鼠窝 → 水槽"));
    if (key==="SplitDining") assert.match(n.steps.textContent,/无人守 5 步.*守门后 5 步/);
    n.soloGuide.click();
    n.export.click();
    assert.match(n.notice.textContent,/练习副本/);
    n.hostGuide.click();
    n.export.click();
    assert.match(n.notice.textContent,/BepInEx\/config\/RatLab\/Layouts/);
    assert.equal(saved().download,"Practice.room");
    assert.equal(await saved().blob.text(),exportRoom(source));
    n.tiled.click();
    assert.equal(saved().download,"Practice.tmj");
    assert.deepEqual(readTmj(await saved().blob.arrayBuffer()),source);
    const direct = mount("#"+key).nodes;
    assert.equal(direct.test["aria-pressed"],"false");
    assert.equal(direct.data.value,n.data.value);
    const picker = mount().nodes;
    picker.example.value=key;
    picker.sample.click();
    assert.equal(picker.data.value,n.data.value);
    if (key==="Switchback") {
      const hole = source.edges.findIndex(e=>doorName(e)==="B2-C2");
      picker["e"+hole].click();
      picker.test.click();
      assert.match(picker.steps.textContent,/无人守 6 步.*守门后 8 步/);
    }
  }
  assert.equal(mount("#../other.room").nodes.source.textContent,"种子 130");
}

async function exerciseView() {
  const {nodes,handlers,document,saved}=mount();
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
  assert.match(nodes.arrival.textContent,/最短路.*避开/);
  nodes.edit.click();
  for (const kind of ["封墙","厨门","鼠洞"]) {
    nodes.e0.click();
    assert.ok(nodes.e0.title.includes("· "+kind));
  }
  nodes.palette.children[1].click();
  nodes.c0.click();
  assert.equal(nodes.export.disabled,true);
  assert.equal(nodes.tiled.disabled,true);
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
  assert.equal(saved().download,"Practice.room");
  assert.equal(await saved().blob.text(),exportRoom(quay));
  nodes.undo.click();
  assert.equal(nodes.data.value,before);
  await fileEvent({name:"large.tmj",size:limit+1,arrayBuffer(){throw new Error("不应读取超限文件");}});
  assert.match(nodes.notice.textContent,/64 KiB/);
  await fileEvent({name:"bad.tmj",size:2,arrayBuffer:async()=>Buffer.from("{}")});
  assert.match(nodes.notice.textContent,/当前地图已保留/);
  assert.equal(nodes.data.value,before);
  const bytes=Buffer.from(JSON.stringify(changed));
  await fileEvent({name:"我的可编辑地图.TMJ",size:bytes.length,arrayBuffer:async()=>bytes});
  assert.equal(nodes.data.value,exportRoom(edited));
  nodes.tiled.click();
  assert.equal(saved().download,"Practice.tmj");
  assert.deepEqual(readTmj(await saved().blob.arrayBuffer()),edited);
  nodes.export.click();
  assert.equal(saved().download,"Practice.room");
  assert.deepEqual(readBytes(await saved().blob.arrayBuffer()),edited);
  nodes.undo.click();
  assert.equal(nodes.data.value,before);
  nodes.redo.click();
  assert.equal(nodes.data.value,exportRoom(edited));
  assert.doesNotMatch(nodes.map.innerHTML,/NaN|undefined/);

  // 175 鼠跑 1.5 格，全程冲刺 5.4 / 1.68 秒。760 跑 4.5 格，耗时 5 + (16.2 - 8.4) / 1.2 秒。
  for (const [seed,door,times,edits,blocked] of [
    [175,"B2-C2",/厨师 F3 7\.31 秒.*鼠 A2 3\.21 秒.*鼠先到/,
      ["D2-D3"],/厨师 F3 不通.*鼠 A2 3\.21 秒/],
    [760,"C4-D4",/厨师 F3 6\.19 秒.*鼠 A2 11\.50 秒.*厨师先到/,
      ["A3-A4","A2-B2","A2-B2"],/厨师 F3 6\.19 秒.*鼠 A2 不通.*到不了目标/]
  ]) {
    const g = assemble(seed);
    const clickEdge = name => nodes["e"+g.edges.findIndex(e=>doorName(e)===name)].click();
    nodes.seed.value = String(seed);
    nodes.generate.onsubmit({preventDefault(){}});
    nodes.test.click();
    clickEdge(door);
    assert.ok(!nodes.arrival.hidden && !nodes.arrivalNote.hidden);
    assert.match(nodes.arrival.textContent,times);
    assert.doesNotMatch(nodes.arrival.textContent,/避开|不通/);
    nodes.export.click();
    assert.equal(await saved().blob.text(),exportRoom(g));
    nodes.edit.click();
    edits.forEach(clickEdge);
    nodes.test.click();
    clickEdge(door);
    assert.match(nodes.arrival.textContent,blocked);
    assert.doesNotMatch(nodes.arrival.textContent,/先到|同时到达|NaN|Infinity/);
    assert.ok(nodes.export.disabled && nodes.tiled.disabled);
  }
}

exerciseView().then(exerciseExamples).then(() => {
  console.log("5 张样例逐一核对 .room 与 Tiled 源图、菜单、试守起点与门、放置说明和两种下载。");
  console.log("通过 1,000 个种子，其中原始布局直接通过 "+accepted+" 个。回退、守门、绘制、撤销和 "+broken.length+" 个拒绝样例均通过。");
  console.log("Tiled 1,000 次往返、坐标、换层、任务、撤销、双格式下载和 "+(invalidMaps.length+invalidBytes.length)+" 个拒绝样例均通过。");
  for (const file of compare ? [] : process.argv.slice(2)) {
    const tiled = /\.tmj$/i.test(file);
    assert.ok(tiled || /\.room$/i.test(file),"只支持 .room 与 .tmj");
    assert.ok(fs.statSync(file).size <= (tiled ? limit : 1024),"文件超长");
    const g = (tiled ? readTmj : readBytes)(fs.readFileSync(file));
    assert.ok(checkPlan(g));
    assert.deepEqual(readTmj(Buffer.from(exportTmj(g))),g);
    assert.deepEqual(readBytes(Buffer.from(exportRoom(g))),g);
    console.log(path.basename(file)+" 通过校验。");
  }
}).catch(error => { console.error(error); process.exitCode = 1; });
