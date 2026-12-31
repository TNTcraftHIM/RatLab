"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const page = path.join(__dirname, "pair.html");
const sourceArg = process.argv.indexOf("--source-root");
const root = sourceArg < 0 ? path.resolve(__dirname, "../../..") : path.resolve(process.argv[sourceArg + 1]);
const read = file => fs.readFileSync(path.resolve(root, file), "utf8").replaceAll("\r\n", "\n");
const guide = read("guide/app.js");
const source = read("src/RatLab.Advanced/Rules/JobDraw.cs");
const table = name => Object.fromEntries(read(`src/RatLab.Advanced/Text/${name}.tsv`).split("\n").map(s => s.split("\t")));
const labels = table("roles");
// 已有自己文件的职业，抽签用的几项写在登记表里。其余还列在 JobDraw。
const own = folder => {
  const dir = path.join(root, "src/RatLab.Advanced", folder);
  return (fs.existsSync(dir) ? fs.readdirSync(dir) : []).filter(file => file.endsWith(".cs"))
    .map(file => read(`src/RatLab.Advanced/${folder}/${file}`))
    .flatMap(code => [...code.matchAll(/\[BuiltInRole\]\s+internal static RoleInfo \w+ =>\s*new\("([a-z0-9-]+)"/g)]
      .map(m => ({id: m[1], code})));
};
const drawn = [
  ...[...source.matchAll(/new\(Job\.(\w+), RoleDuty\.(\w+)([^)]*)\)/g)].map(([, job, duty, rest]) => ({
    id: job.toLowerCase(), name: labels["job." + job.toLowerCase()], duty,
    repeat: rest.includes("repeatable: true"), rats: Number(rest.match(/minRats: (\d+)/)?.[1] ?? 1)})),
  ...own("Rats").filter(({code}) => !code.includes("Recruited = true")).map(({id, code}) => ({
    id, name: table(id)[id], duty: code.match(/\bDuty = RoleDuty\.(\w+)/)[1],
    repeat: code.includes("Repeatable = true"), rats: Number(code.match(/\bMinRats = (\d+)/)?.[1] ?? 1)}))
];
// 和手册同一个顺序，搬动文件不会打乱页面。
const places = JSON.parse(read("guide/data/abilities.json")).map(r => r.id);
const order = drawn.sort((a, b) => places.indexOf(a.id) - places.indexOf(b.id))
  .map(({name, duty}) => ({name, duty: labels["duty." + duty.toLowerCase()]}));
const repeat = drawn.filter(r => r.repeat).map(r => r.name);
assert.ok(drawn.every(r => r.rats <= 2), "Check minRats before computing single-rat eligibility");
const needs = drawn.filter(r => r.rats === 2).map(r => r.name);
assert.match(source, /bool EnabledByDefault\(Job job\)\s*=>\s*Cards\.ContainsKey\(job\);/);
assert.match(source, /bool EnabledByDefault\(ChefStyle style\)\s*=>\s*StyleRats\.ContainsKey\(style\);/);
const styles = [...source.matchAll(/\(ChefStyle\.(\w+), \d+\)/g)].map(m => m[1].toLowerCase()).concat(own("Chefs").map(r => r.id));
assert.equal(styles.length,8);
assert.equal(new Set(styles).size,8);
assert.equal(order.length,11);
assert.equal(new Set(order.map(r => r.name)).size,11);
const ideas = JSON.parse(read("guide/data/ideas.json")).filter(r => r.job)
  .map(({name, job: {group, position, repeatable, needsTeammate, enabledByDefault}}) =>
    ({name, job: {group, position, repeatable, needsTeammate, enabledByDefault}}));
const data = order.map(({name, duty}) => {
  const item = ideas.find(r => r.name === name);
  assert.ok(item, "Missing guide job " + name);
  assert.equal(item.job.group,duty);
  assert.notEqual(item.job.enabledByDefault,false,name);
  assert.equal(Boolean(item.job.repeatable),repeat.includes(name));
  assert.equal(Boolean(item.job.needsTeammate),needs.includes(name));
  return item;
});
assert.equal(ideas.length, data.length);
const catalog = [
  "// 来自 guide/data/ideas.json 与 guide/app.js，按手册的职业顺序排。用 node check.cjs --sync 更新。",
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
const tarot = find("塔罗师");
assert.deepEqual(defaultJobs,jobs);
assert.equal(jobs.length,11);
assert.equal(tarot.job.group,"支援");
assert.equal(deckUnit,2520);
assert.deepEqual(duties,["先锋","游侠","支援"]);
assert.deepEqual(duties.map(d => jobs.filter(r => r.job.group === d).length),[3,4,4]);

// 同版单厨，职业已开启。人数参数只计老鼠。
check([7,3,false,defaultJobs,medium,puppet],"1/12 11/864 83/864 1/504 83/36288 1/252 83/18144 1/4 0/1");
check([2,3,false,defaultJobs,medium,puppet],"0/1 7/864 7/864 0/1 7/1728 0/1 7/864 1/4 0/1");
check([2,0,true,defaultJobs,medium,puppet],"1/55 2/495 1/45 1/110 1/90 1/55 1/45 2/11 0/1");
check([7,3,false,jobs,tarot,puppet],"1/12 11/864 83/864 1/504 83/36288 1/252 83/18144 1/4 0/1");
check([2,0,true,jobs,scout,glider],"1/55 1/275 6/275 1/110 3/275 1/55 6/275 2/11 0/1");
check([12,11,true,jobs,scout,glider],"1/1 0/1 1/1 5/396 23/1188 5/198 23/594 1/1 0/1");
check([31,11,false,jobs,scout,glider],"1/1 0/1 1/1 1/930 1/558 1/465 1/279 1/1 0/1");
check([31,0,true,jobs,scout,glider],"1/1 0/1 1/1 88/1395 287/4185 176/1395 574/4185 1/1 0/1");
check([1,3,false,jobs,tarot,puppet],"0/1 0/1 0/1 n/a n/a n/a n/a 1/4 0/1");
check([1,0,true,jobs,tarot,puppet],"0/1 0/1 0/1 n/a n/a n/a n/a 1/9 0/1");
const soloPool = jobs.filter(r => !["傀儡师","魔术师"].includes(r.name));
assert.deepEqual(bags(1,3,false,defaultJobs).groups.flat(2), jobs.filter(r => r.job.group === "游侠"));
assert.deepEqual(bags(1,0,true,jobs).groups.flat(2),soloPool);
assert.deepEqual(bags(1,3,false,[puppet,tarot]).groups,[[[tarot]]]);
assert.deepEqual(bags(2,1,false,[puppet,tarot]).groups,[[[puppet],[tarot]]]);
assert.deepEqual(skillPool([wildcard],1,jobs),soloPool.filter(r => r !== wildcard));
assert.deepEqual(skillPool([wildcard],2),jobs.filter(r => r !== wildcard));
assert.deepEqual(skillPool([wildcard,scout],2,jobs),jobs.filter(r => r !== wildcard));
assert.deepEqual(skillPool([wildcard,puppet,tarot],3,[wildcard,puppet,tarot]),[]);

// 历史十职基线，在当前池里取消塔罗师即可复算。
const legacy = jobs.filter(r => r !== tarot);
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
assert.deepEqual(fields.slots.options.map(o => o.value),Array.from({length:12},(_,i) => String(i)));
assert.deepEqual(buttons.filter(b => b.dataset.pool).map(b => b.dataset.pool),["all","test","pair"]);
assert.equal(fields.enabled.textContent,"已选 11/11");
assert.equal(button("room","8")["aria-pressed"],"true");
assert.equal(fields.totalQ.textContent,"83/864");
assert.match(fields.why.textContent,/1\/4 × 1\/3/);
fields.joined.value = "32";
fields.slots.value = "11";
fields.slots.onchange();
assert.match(fields.lineup.textContent,/抽到职业 11 只，普通鼠 20 只/);
fields.fill.checked = true;
fields.fill.onchange();
assert.equal(fields.slots.disabled,true);
assert.match(fields.lineup.textContent,/抽到职业 31 只，普通鼠 0 只/);
button("room","3").onclick();
assert.equal(fields.slots.disabled,false);
assert.equal(fields.totalQ.textContent,"7/864");
button("pool","test").onclick();
assert.equal(fields.enabled.textContent,"已选 3/11");
assert.equal(fields.fixed.textContent,"0%");
assert.equal(fields.total.textContent,"100%");
button("pool","pair").onclick();
assert.equal(fields.fixed.textContent,"100%");
fields.a.value = "塔罗师";
fields.a.onchange();
assert.equal(fields.enabled.textContent,"已选 2/11");
assert.equal(fields.fixed.textContent,"100%");
button("pool","all").onclick();
assert.equal(button("room","3")["aria-pressed"],"true");
assert.equal(fields.enabled.textContent,"已选 11/11");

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
        assert(g.length >= 1 && g.length <= (groups.length === 1 ? 462 : 108));
        largest = Math.max(largest,g.length);
        for (const roster of g) assert.equal(roster.length,drawn);
      }
      cases++;
    }
  }
}
assert.equal(largest,462);
assert.equal(cases,825344);
console.log("Guide and C# metadata, presets, " + examples + " exact examples, unequal groups, deck and " + cases + " roster-size checks OK.");
