"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const page = path.join(__dirname, "pair.html");
const root = path.resolve(__dirname, "../../..");
const read = file => fs.readFileSync(path.resolve(root, file), "utf8").replaceAll("\r\n", "\n");
const guide = read("guide/app.js");
const source = read("src/RatLab.Advanced/Rules/JobDraw.cs");
const labels = Object.fromEntries(read("src/RatLab.Advanced/Text/roles.tsv").split("\n").map(s => s.split("\t")));
const names = text => [...text.matchAll(/Job\.(\w+)/g)].map(m => labels["job." + m[1].toLowerCase()]);
const repeat = names(source.match(/bool CanRepeat.+;/)[0]);
const solo = source.match(/bool FitsRatCount\([^)]*\)\s*=>\s*rats\s*>\s*1\s*\|\|\s*job is not \(([^;]+)\);/);
assert.ok(solo, "Check JobDraw.FitsRatCount before computing single-rat eligibility");
const needs = names(solo[1]);
const order = ["Vanguard", "Rangers", "Support"].flatMap(group => {
  const line = source.split("Job[] " + group + " = {")[1].split("}")[0];
  const duty = labels["duty." + (group === "Rangers" ? "ranger" : group.toLowerCase())];
  return names(line).map(name => ({name,duty}));
});
const off = names(source.match(/bool EnabledByDefault\(Job job\)\s*=>\s*job != Job\.\w+ && Roles\.Contains\(job\);/)[0]);
assert.deepEqual(off,["打包鼠"]);
assert.equal(order.length,12);
assert.equal(new Set(order.map(r => r.name)).size,12);
const ideas = JSON.parse(read("guide/data/ideas.json")).filter(r => r.job)
  .map(({name, job: {group, position, repeatable, needsTeammate, enabledByDefault}}) =>
    ({name, job: {group, position, repeatable, needsTeammate, enabledByDefault}}));
const data = order.map(({name, duty}) => {
  const item = ideas.find(r => r.name === name);
  assert.ok(item, "Missing guide job " + name);
  assert.equal(item.job.group,duty);
  assert.equal(item.job.enabledByDefault !== false,!off.includes(name),name);
  assert.equal(Boolean(item.job.repeatable),repeat.includes(name));
  assert.equal(Boolean(item.job.needsTeammate),needs.includes(name));
  return item;
});
assert.equal(ideas.length, data.length);
const catalog = [
  "// 来自 guide/data/ideas.json 与 guide/app.js，按 JobDraw 排序。用 node check.cjs --sync 更新。",
  "const ideas = [\n  " + data.map(r => JSON.stringify(r)).join(",\n  ") + "\n];",
  guide.match(/const jobs = ideas\.filter[\s\S]*?const wildcard = .*?;/)[0],
  guide.match(/function skillPool\([\s\S]*?\n\}/)[0]
].join("\n");
let html = read(page);
const script = id => html.split('<script id="' + id + '">\n')[1].split("\n</script>")[0];
if (process.argv.includes("--sync")) {
  html = html.replace(/<script id="guide">[\s\S]*?<\/script>/, '<script id="guide">\n' + catalog + '\n</script>');
  fs.writeFileSync(page, html);
}
assert.equal(script("guide"), catalog, "Recheck guide changes, then run node check.cjs --sync");
const {jobs, defaultJobs, duties, wildcard, deckUnit, skillPool, bags, odds} = Function(
  script("guide") + "\n" + script("math") + "\nreturn {jobs,defaultJobs,duties,wildcard,deckUnit,skillPool,bags,odds};"
)();
const find = name => jobs.find(r => r.name === name);
const medium = find("通灵师"), puppet = find("傀儡师"), scout = find("侦察员"), glider = find("飞鼠");
const rates = p => ["fixed","extra","total","ordered","orderedTotal","either","eitherTotal","wild","empty"]
  .map(key => p[key]?.join("/") ?? "n/a");
let examples = 0;
function check(args, expected) {
  assert.deepEqual(rates(odds(...args)), expected.split(" "));
  examples++;
}
const tarot = find("塔罗师"), packer = find("打包鼠");
assert.deepEqual(defaultJobs,jobs.filter(r => r !== packer));
assert.equal(defaultJobs.length,11);
assert.equal(tarot.job.group,"支援");
assert.equal(packer.job.group,"先锋");
assert.equal(deckUnit,27720);
assert.deepEqual(duties,["先锋","游侠","支援"]);
assert.deepEqual(duties.map(d => jobs.filter(r => r.job.group === d).length),[4,4,4]);

// 同版单厨，职业已开启。人数参数只计老鼠。
check([7,3,false,defaultJobs,medium,puppet],"1/12 11/864 83/864 1/504 83/36288 1/252 83/18144 1/4 0/1");
check([2,3,false,defaultJobs,medium,puppet],"0/1 7/864 7/864 0/1 7/1728 0/1 7/864 1/4 0/1");
check([2,0,true,defaultJobs,medium,puppet],"1/55 2/495 1/45 1/110 1/90 1/55 1/45 2/11 0/1");
check([7,3,false,defaultJobs,tarot,packer],"0/1 0/1 0/1 0/1 0/1 0/1 0/1 1/4 0/1");
check([7,3,false,jobs,tarot,packer],"1/16 59/5760 419/5760 1/672 419/241920 1/336 419/120960 1/4 0/1");
check([2,3,false,jobs,tarot,packer],"0/1 1/160 1/160 0/1 1/320 0/1 1/160 1/4 0/1");
check([2,0,true,jobs,scout,glider],"1/66 1/363 13/726 1/132 13/1452 1/66 13/726 1/6 0/1");
check([31,0,true,jobs,scout,glider],"1/1 0/1 1/1 161/2790 17/270 161/1395 17/135 1/1 0/1");
check([1,3,false,jobs,tarot,packer],"0/1 0/1 0/1 n/a n/a n/a n/a 1/4 0/1");
check([1,0,true,jobs,tarot,packer],"0/1 0/1 0/1 n/a n/a n/a n/a 1/9 0/1");
const soloPool = jobs.filter(r => !["傀儡师","打包鼠","魔术师"].includes(r.name));
assert.deepEqual(bags(1,3,false,defaultJobs).groups.flat(2), jobs.filter(r => r.job.group === "游侠"));
assert.deepEqual(bags(1,0,true,jobs).groups.flat(2),soloPool);
assert.deepEqual(bags(1,3,false,[packer,tarot]).groups,[[[tarot]]]);
assert.deepEqual(bags(2,1,false,[packer,tarot]).groups,[[[packer],[tarot]]]);
assert.deepEqual(skillPool([wildcard],1,jobs),soloPool.filter(r => r !== wildcard));
assert.deepEqual(skillPool([wildcard],2),defaultJobs.filter(r => r !== wildcard));
assert.deepEqual(skillPool([wildcard,scout],2,jobs),jobs.filter(r => r !== wildcard));
assert.deepEqual(skillPool([wildcard,packer,tarot],3,[wildcard,packer,tarot]),[]);

// 旧十职基线，关掉塔罗师和打包鼠后仍能逐项复算。
const legacy = jobs.filter(r => r !== tarot && r !== packer);
check([7,3,false,legacy,medium,puppet],"1/9 31/2016 85/672 1/378 85/28224 1/189 85/14112 1/4 0/1");
check([2,3,false,legacy,medium,puppet],"0/1 1/96 1/96 0/1 1/192 0/1 1/96 1/4 0/1");
check([2,0,true,legacy,medium,puppet],"1/45 1/180 1/36 1/90 1/72 1/45 1/36 1/5 0/1");
check([1,3,false,legacy,medium,puppet],"0/1 0/1 0/1 n/a n/a n/a n/a 1/4 0/1");
check([1,0,true,legacy,medium,puppet],"0/1 0/1 0/1 n/a n/a n/a n/a 1/8 0/1");
check([3,3,false,legacy,scout,glider],"0/1 0/1 0/1 0/1 0/1 0/1 0/1 1/4 0/1");
check([11,0,true,legacy,scout,glider],"1/1 0/1 1/1 1/66 23/990 1/33 23/495 1/1 0/1");
check([12,9,true,legacy,scout,glider],"1/1 0/1 1/1 2/99 17/594 4/99 17/297 1/1 0/1");
check([31,9,true,legacy,scout,glider],"1/1 0/1 1/1 32/465 104/1395 64/465 208/1395 1/1 0/1");
const test = [medium,puppet,wildcard];
check([2,3,false,test,medium,puppet],"0/1 1/1 1/1 0/1 1/2 0/1 1/1 1/1 0/1");
check([3,3,false,test,medium,puppet],"1/1 0/1 1/1 1/6 1/6 1/3 1/3 1/1 1/1");
check([2,3,false,[medium,puppet],medium,puppet],"1/1 0/1 1/1 1/2 1/2 1/1 1/1 0/1 0/1");
const unbalanced = [scout,medium,puppet,find("格斗家"),find("欺诈师")];
assert.deepEqual(odds(2,2,false,unbalanced,scout,medium).fixed,[1,2]);
assert.deepEqual(odds(2,2,false,unbalanced,scout,puppet).fixed,[1,6]);
assert.deepEqual(skillPool([wildcard,scout,medium],3,test.concat([scout])),[puppet,scout]);
assert.equal(odds(2,3,false,[],medium,puppet).drawn,0);
assert.equal(odds(8,0,false,jobs,medium,puppet).drawn,0);

// 直接运行页面控件，防止预设、名额和选中目标与算法使用不同的职业池。
const control = () => ({
  options: [], add(o) { this.options.push(o); }, append() {}, replaceChildren() {},
  setAttribute(k,v) { this[k] = String(v); }
});
const fields = Object.fromEntries([...html.matchAll(/ id="(\w+)"/g)].map(m => [m[1], control()]));
const buttons = [...html.matchAll(/data-(room|pool)="(\w+)"/g)].map(m =>
  ({...control(), dataset: {[m[1]]: m[2]}}));
const button = (key,value) => buttons.find(b => b.dataset[key] === value);
Function("document", "Option", ["guide","math","ui"].map(script).join("\n"))({
  getElementById: id => fields[id], createElement: control,
  querySelectorAll: key => buttons.filter(b => key === "[data-" + Object.keys(b.dataset)[0] + "]"),
  querySelector: () => buttons.find(b => b.dataset.pool && b["aria-pressed"] === "true")
}, function Option(text, value) { this.value = String(value); });
assert.equal(fields.slots.options.at(-1).value,"12");
assert.equal(fields.enabled.textContent,"已选 11/12");
assert.equal(fields.totalQ.textContent,"83/864");
assert.match(fields.why.textContent,/1\/4 × 1\/3/);
fields.a.value = "打包鼠";
fields.a.onchange();
assert.match(fields.why.textContent,/打包鼠没勾选/);
button("pool","all").onclick();
assert.equal(fields.enabled.textContent,"已选 12/12");
button("room","3").onclick();
assert.equal(button("pool","default")["aria-pressed"],"true");
assert.equal(fields.enabled.textContent,"已选 11/12");
button("pool","pair").onclick();
assert.equal(fields.fixed.textContent,"100%");

let cases = 0, largest = 0;
for (let mask = 0; mask < 2 ** jobs.length; mask++) {
  const enabled = jobs.filter((r,i) => (mask & 1 << i) !== 0);
  const canRepeat = enabled.some(r => r.job.repeatable);
  for (let rats = 1; rats <= 31; rats++) {
    const count = enabled.filter(r => rats > 1 || !r.job.needsTeammate).length;
    for (let slots = 0; slots <= jobs.length + 1; slots++) {
      const fill = slots === jobs.length + 1;
      const {groups} = bags(rats,fill ? 0 : slots,fill,enabled);
      const drawn = fill && canRepeat ? rats : Math.min(rats,count,fill ? rats : slots);
      assert(groups.length >= 1 && groups.length <= 3);
      for (const g of groups) {
        assert(g.length >= 1 && g.length <= (groups.length === 1 ? 924 : 216));
        largest = Math.max(largest,g.length);
        for (const roster of g) assert.equal(roster.length,drawn);
      }
      cases++;
    }
  }
}
assert.equal(largest,924);
assert.equal(cases,1777664);
console.log("Guide and C# metadata, presets, " + examples + " exact examples, unequal groups, deck and " + cases + " roster-size checks OK.");
