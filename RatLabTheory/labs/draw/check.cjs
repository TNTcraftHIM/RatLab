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
assert.equal(order.length,10);
const ideas = JSON.parse(read("guide/data/ideas.json")).filter(r => r.job)
  .map(({name, job: {group, position, repeatable, needsTeammate, enabledByDefault}}) =>
    ({name, job: {group, position, repeatable, needsTeammate, enabledByDefault}}));
const data = order.map(({name, duty}) => {
  const item = ideas.find(r => r.name === name);
  assert.equal(item.job.group,duty);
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
const {jobs, defaultJobs, duties, wildcard, skillPool, bags, odds} = Function(
  script("guide") + "\n" + script("math") + "\nreturn {jobs,defaultJobs,duties,wildcard,skillPool,bags,odds};"
)();
const find = name => jobs.find(r => r.name === name);
const medium = find("通灵师"), puppet = find("傀儡师"), scout = find("侦察员"), glider = find("飞鼠");
const rates = p => ["fixed","extra","total","ordered","orderedTotal","either","eitherTotal","wild","empty"]
  .map(key => p[key]?.join("/") ?? "n/a");
const check = (args, expected) => assert.deepEqual(rates(odds(...args)), expected.split(" "));
assert.deepEqual(defaultJobs,jobs);
assert.deepEqual(duties,["先锋","游侠","支援"]);
check([7,3,false,jobs,medium,puppet],"1/9 31/2016 85/672 1/378 85/28224 1/189 85/14112 1/4 0/1");
check([2,3,false,jobs,medium,puppet],"0/1 1/96 1/96 0/1 1/192 0/1 1/96 1/4 0/1");
check([2,0,true,jobs,medium,puppet],"1/45 1/180 1/36 1/90 1/72 1/45 1/36 1/5 0/1");
check([1,3,false,jobs,medium,puppet],"0/1 0/1 0/1 n/a n/a n/a n/a 1/4 0/1");
check([1,0,true,jobs,medium,puppet],"0/1 0/1 0/1 n/a n/a n/a n/a 1/8 0/1");
check([3,3,false,jobs,scout,glider],"0/1 0/1 0/1 0/1 0/1 0/1 0/1 1/4 0/1");
check([11,0,true,jobs,scout,glider],"1/1 0/1 1/1 1/66 23/990 1/33 23/495 1/1 0/1");
check([12,9,true,jobs,scout,glider],"1/1 0/1 1/1 2/99 17/594 4/99 17/297 1/1 0/1");
check([31,9,true,jobs,scout,glider],"1/1 0/1 1/1 32/465 104/1395 64/465 208/1395 1/1 0/1");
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

let cases = 0;
for (let mask = 0; mask < 1024; mask++) {
  const enabled = jobs.filter((r,i) => (mask & 1 << i) !== 0);
  const canRepeat = enabled.some(r => r.job.repeatable);
  for (let rats = 1; rats <= 31; rats++) {
    const count = enabled.filter(r => rats > 1 || !r.job.needsTeammate).length;
    for (let slots = 0; slots <= 11; slots++) {
      const fill = slots === 11;
      const {groups} = bags(rats,fill ? 0 : slots,fill,enabled);
      const drawn = fill && canRepeat ? rats : Math.min(rats,count,fill ? rats : slots);
      assert(groups.length >= 1 && groups.length <= 3);
      for (const g of groups) {
        assert(g.length >= 1 && g.length <= 252);
        for (const roster of g) assert.equal(roster.length,drawn);
      }
      cases++;
    }
  }
}
console.log("Guide and C# metadata, 12 exact examples, unequal groups, deck and " + cases + " roster-size checks OK.");
