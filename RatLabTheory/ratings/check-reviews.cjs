// Node.js 20+。在内存里给构建出的 v39 页送入虚构文件，不读取个人记录。
"use strict";
const assert = require("node:assert/strict");
const path = require("node:path");
const dir = process.argv[2] || path.join(__dirname,".artifacts");
const page = require("node:fs").readFileSync(path.join(dir,"v39职业评分.html"),"utf8");
const script = page.split("<script>")[1].split("</script>")[0];
assert.match(page, /<input [^>]*id="reviewFiles"[^>]*multiple/);

// 只给页面提供读写本次对照所需的控件，表格按实际行列核对。
const nodes = {};
function element() {
  return {
    textContent:"", value:"", children:[], classList:{toggle(){}},
    addEventListener(){}, setAttribute(){}, focus(){}, querySelector:get,
    append(child) { this.children.push(child); this.lastChild = child; },
    replaceChildren(...children) { this.children = children; }
  };
}
function get(id) { return nodes[id] ??= element(); }
const document = {getElementById:get,createElement:element,querySelectorAll:() => []};
const record = (entry,extra={}) => JSON.stringify({
  schema:"ratlab-feelings/1",version:"v39",room:"1v7",ratings:{puppeteer:entry},...extra
});
const initial = record({regular:1,timing:5,note:"本机旧稿"});
const writes = [];
const storage = {getItem:() => initial, setItem:(key,value) => writes.push(value), removeItem:() => writes.push(null)};
let confirmImport = false;
const serialize = Function("document","localStorage","confirm",script + "\nreturn serialize")(
  document, storage, () => confirmImport
);
const secret = "不应展示的文字";
const file = text => new File([text],secret + ".json");
const sample = (entry,extra) => file(record(entry,extra));
async function choose(...files) {
  nodes.reviewFiles.files = files;
  await nodes.reviewFiles.onchange();
  assert.equal(nodes.reviewFiles.value,"");
  assert.doesNotMatch([nodes.reviewSummary.textContent,nodes.reviewError.textContent].join(" "),/不应展示/);
}
const table = () => nodes.tbody.children.map(tr => tr.children.map(td => String(td.textContent)));

require("node:test")("v39 多份对照隔离个人存档，逐项核对分数，坏文件整批拒绝", async () => {
  const first = {regular:3,fun:1,timing:4,clutch:4,skills:{"披上活队友":{fun:5}},note:secret};
  const a = file("\uFEFF" + record(first));
  const b = sample({fun:1,timing:4,regular:4,skills:{"披上活队友":{fun:2},"披上鼠尸":{clutch:1}}});
  const note = sample({note:secret});
  await choose(a,b,note);
  const expected = [
    ["傀儡师 · 披上活队友 · 节目效果","4","5","2","—","2","相差 3 档"],
    ["傀儡师 · 平时贡献","3","3","4","—","2","相差 1 档"],
    ["傀儡师 · 节目效果","4","1","1","—","2","同分，异于估分"],
    ["傀儡师 · 时机难度","4","4","4","—","2","同估分"]
  ];
  assert.deepEqual(table(),expected);
  assert.match(nodes.reviewSummary.textContent,/1 份只有评语/);
  assert.doesNotMatch(nodes.reviewSummary.textContent,/同一人/);
  for (const bad of [
    sample(first,{version:"v31"}),sample(first,{room:"1v3"}),sample(first,{schema:"ratlab-feelings/2"}),
    sample(first,{extra:1}),sample({regular:null}),sample({regular:0}),sample({clutch:3.5}),
    sample({fun:"4"}),sample({timing:6}),sample({skills:{"不存在":{fun:3}}}),
    sample({note:"a".repeat(101)}),file(secret),file(record(first).padEnd(65537)),
    {size:0,text:async () => { throw Error(secret); }}
  ]) {
    await choose(a,a,bad);
    assert.match(nodes.reviewError.textContent,/第 3 份.*整批未采用.*仍显示/);
    assert.deepEqual(table(),expected);
  }
  await choose(a,sample({skills:first.skills,...first,note:"另一场"}));
  assert.match(nodes.reviewSummary.textContent,/无法判断是否来自同一人/);
  assert.equal(table().length,5);
  assert.ok(table().every(row => row[2] === row[3] && row[4] === "2"));
  await choose(note,note);
  assert.match(nodes.reviewSummary.textContent,/2 份只有评语/);
  assert.equal(nodes.reviewTable.hidden,true);
  assert.deepEqual(table(),[]);
  await choose(a,b);
  nodes.clearReviews.onclick();
  assert.deepEqual(table(),[]);
  assert.equal(nodes.reviewSummary.textContent,"");
  assert.equal(nodes.keep.checked,true);
  assert.deepEqual(JSON.parse(serialize()),JSON.parse(initial));
  assert.deepEqual(writes,[]);
  nodes.importFile.files = [a];
  await nodes.importFile.onchange();
  assert.deepEqual(writes,[]);
  confirmImport = true;
  await nodes.importFile.onchange();
  assert.deepEqual(JSON.parse(serialize()),JSON.parse(record(first)));
  assert.deepEqual(writes,[serialize()]);
});
