// Run with node guide/test_score.cjs. No packages, browser or game required.
const assert = require("node:assert/strict");
const { test } = require("node:test");
const fs = require("node:fs");
const path = require("node:path");
const Budget = require("./score.js");
const model = require("./data/effects.json");
const roles = require("./data/abilities.json");
const actor = id => roles.find(role => role.id === id);
const find = id => roles.flatMap(role => role.moves).find(move => move.id === id);
const points = (id, rules = model) => {
  const move = find(id);
  return move.cases.map(branch => Budget.score(rules, move, branch).value);
};

test("the built offline page runs exactly the tested calculation and source data", () => {
  const html = fs.readFileSync(path.join(__dirname,"../.artifacts/guide/RatLab-Balance.html"), "utf8");
  const core = fs.readFileSync(path.join(__dirname, "score.js"), "utf8");
  const scripts = [...html.matchAll(/<script>([\s\S]*?)<\/script>/g)].map(m => m[1].trim());
  assert.equal(scripts.length, 2);
  assert.equal(scripts[0], core.trim());
  for (const js of scripts) new Function(js);
  for (const [name, data] of Object.entries({catalogue:roles, model})) {
    const assignment = scripts[1].split("\n").find(l=>l.startsWith("const "+name+" = "));
    assert.deepEqual(JSON.parse(assignment.slice(assignment.indexOf("=")+1,-1)),data);
  }
});

test("the offline planner draws nine jobs and respects solo bans, repeats and rotation", () => {
  const html = fs.readFileSync(path.join(__dirname, "../.artifacts/guide/RatLab-Guide.html"), "utf8");
  const {ideas, rows} = JSON.parse(html.match(/<script id="records"[^>]*>([\s\S]*?)<\/script>/)[1]);
  assert.ok(rows.some(r => r.group === "可拿物品" && r.id === "bowl"));
  assert.match(html, /id="slots"[^>]*min="0" max="9" value="3"/);
  // Run the packaged draw functions without a DOM. A fixed stream keeps the roster sample reproducible.
  const source = html.slice(html.indexOf("const jobs = ideas.filter"), html.indexOf("function previewRotation("));
  let state = 14;
  const random = () => (state = (Math.imul(1664525, state) + 1013904223) >>> 0) / 2 ** 32;
  const run = new Function("ideas", "Math", source +
    "\nreturn {jobs, drawJobs, skillPool, wildcard, repeatable, jobRange, stylePool, styleTiming};");
  const {jobs, drawJobs, skillPool, wildcard, repeatable, jobRange, stylePool, styleTiming} =
    run(ideas, Object.assign(Object.create(Math), {random}));
  const ally = ideas.find(idea => idea.chefAlly);
  assert.equal(ally.name, "内鬼鼠");
  assert.ok(!jobs.includes(ally) && !skillPool([wildcard], 2).includes(ally));
  const shepherd = stylePool(2).find(s => s.name === "牧羊人");
  const bowler = stylePool(2).find(s => s.name === "保龄球投手");
  assert.equal(stylePool(2).length, 7);
  assert.ok(!stylePool(2).includes(ally));
  assert.deepEqual(stylePool(1), stylePool(2).filter(s => s !== shepherd));
  for (const [n, seconds] of [[7,30], [8,26], [11,26], [12,22]]) {
    assert.equal(styleTiming(shepherd, n), "每局限策反 1 只，内鬼鼠报点冷却 " + seconds + " 秒");
    assert.equal(styleTiming(bowler, n), "默认个人冷却 " + seconds + " 秒");
  }
  const mask = jobs.find(r => r.name === "傀儡师");
  assert.equal(jobs.length, 9);
  assert.equal(mask.job.group, "先锋");
  assert.equal(drawJobs(2, 1, false, [mask])[0], mask);
  assert.deepEqual(drawJobs(1, 1, false, [mask]), []);
  assert.deepEqual(drawJobs(1, 0, true, [mask]), []);
  assert.deepEqual(drawJobs(12, 0, true, [mask]), [mask]);
  assert.deepEqual(drawJobs(9, 0, false), []);
  assert.ok(!skillPool([wildcard], 1).includes(mask));
  assert.ok(skillPool([wildcard], 2).includes(mask));
  assert.deepEqual(skillPool(jobs, 9), repeatable);
  const manual = fs.readFileSync(path.join(__dirname, "../docs/roles.md"), "utf8");
  for (const [all, label] of [[false, "按名额分配，名额充足"], [true, "全员职业"]]) {
    const line = manual.split(/\r?\n/).find(row => row.startsWith("| " + label + " |"));
    const counts = line.split("|").slice(2, -1).map(Number);
    assert.equal(counts.length, jobs.length);
    for (let rats = 1; rats <= jobs.length; rats++) {
      const seen = new Set();
      for (let i = 0; i < 2048; i++) {
        const roster = drawJobs(rats, all ? 0 : 9, all);
        assert.equal(new Set(roster).size, rats);
        if (rats === 1) assert.ok(!roster[0].job.needsTeammate);
        seen.add(roster.map(r => r.name).sort().join(","));
      }
      assert.equal(seen.size, counts[rats - 1], label + " " + rats);
    }
  }
  for (let rats = 9; rats <= 31; rats++) {
    const roster = drawJobs(rats, 0, true);
    assert.equal(roster.length, rats);
    for (const job of jobs) {
      const count = roster.filter(r => r === job).length;
      assert.ok(jobRange(job, 3, rats, rats, true).split("–").map(Number).includes(count));
      if (!job.job.repeatable) assert.equal(count, 1);
    }
  }
});

test("zero effect is zero even if used, a paid miss is not a rejected cast", () => {
  assert.deepEqual(points("shaman.thunder"), [8, 5, 0]);
  assert.equal(find("shaman.thunder").cases[2].used, true);
  assert.deepEqual(points("dash.lunge"), [5, 0, 0]);
  assert.equal(find("dash.lunge").cases[1].used, true);
  assert.equal(find("dash.lunge").cases[2].used, false);
  assert.deepEqual(points("listen.ping"), [5, 0]);
  assert.deepEqual(points("scarecrow.double"), [7, 5, 4, 0]);
  assert.deepEqual(points("glider.glide"), [8, 6, 8, 6, 0]);
  assert.deepEqual(points("scout.scan"), [9, 7, 6, 0]);
});

test("a teammate takes the grab, only a corpse prevents a live capture", () => {
  const id = "puppeteer.mask", move = find(id), [live, dead, released, rejected] = move.cases;
  assert.deepEqual(points(id), [7, 8, 3, 0]);
  assert.equal(released.used, true);
  assert.equal(rejected.used, false);
  assert.equal(Budget.score(model, move, live, "redirect").value, 3);
  assert.equal(Budget.score(model, move, dead, "shield").value, 3);
  assert.deepEqual(Budget.score(model, move, released), {direct:1, primary:1, extra:0, value:3});
  for (const c of [live, dead, released]) {
    const groups = Budget.breakdown(model, move, c);
    for (const key of ["risk", "pay", "process"]) {
      const row = groups.find(g => g.key === key);
      assert.equal(row.points, 0);
      assert.equal(row.included, false);
    }
  }
  const rules = structuredClone(model);
  rules.types.free.points = 1;
  assert.deepEqual(points(id, rules), points(id));
  rules.types.shield.points = 1;
  assert.deepEqual(points(id, rules), [7, 4, 3, 0]);
});

test("recruitment, the mole's report and bowling use separate outcome branches", () => {
  assert.deepEqual(points("shepherd.recruit"), [8, 0]);
  assert.deepEqual(points("mole.report"), [5, 0, 0]);
  assert.deepEqual(find("mole.report").cases.map(c => c.used), [true, true, false]);
  assert.deepEqual(points("bowler.throw"), [6, 4, 5, 5, 0, 0]);
  assert.deepEqual(find("bowler.throw").cases.map(c => c.used), [true, true, true, true, true, false]);
  const rules = structuredClone(model);
  rules.types.point.points = 1;
  assert.deepEqual(points("mole.report", rules), [4, 0, 0]);
  assert.deepEqual(points("shepherd.recruit", rules), points("shepherd.recruit"));
  rules.types.poison.points = 2;
  assert.deepEqual(points("bowler.throw", rules), [6, 4, 3, 3, 0, 0]);
});

test("one effect may have many operations, a duplicate contributes nothing", () => {
  const move = find("cloak.hide"), c = move.cases[0];
  const original = Budget.score(model, move, c);
  assert.deepEqual(original, {direct: 3, primary: 3, extra: 0, value: 6});
  assert.equal(move.groups.conceal.length, 6);
  assert.deepEqual(Budget.score(model, move, {...c, results:[...c.results, ...c.results]}), original);
  assert.equal(Budget.score(model, move, c, "conceal").value, 0);
});

test("shared prices affect all consumers and unrelated actions stay the same", () => {
  const rules = structuredClone(model);
  rules.types.free.points = 4;
  assert.deepEqual(points("shaman.thunder", rules),[7, 5, 0]);
  assert.deepEqual(points("fighter.escape", rules),[8,8,0]);
  assert.deepEqual(points("fighter.stamina", rules), points("fighter.stamina"));
  assert.deepEqual(points("magician.swap", rules), points("magician.swap"));
});

test("capped secondary effects are still visible, zero marginal change is possible", () => {
  const move = find("fighter.escape");
  const withSprint = Budget.score(model, move, move.cases[0]);
  const without = Budget.score(model, move, move.cases[1]);
  assert.deepEqual(withSprint, {direct:10,primary:5,extra:2,value:9});
  assert.equal(without.direct,7);
  assert.equal(withSprint.value,without.value);
  const group = Budget.breakdown(model, move, move.cases[0]);
  assert.equal(group.find(x=>x.key==="stamina").delta,0);
  assert.equal(group.find(x=>x.key==="disarm").ops.length,2);
  assert.equal(group.find(x=>x.key==="free").delta,2);
});

test("choosing one of several moves cannot add free power; a rotating seat has no fixed rating", () => {
  const ru = structuredClone(actor("fighter"));
  const [a,b] = ru.moves;
  assert.equal(Budget.peak(model,ru),9);
  assert.equal(Budget.peak(model,{moves:[a,a]}),7);
  assert.equal(Budget.peak(model,actor("wildcard")),null);
  assert.deepEqual(points("wildcard.rotate"),[0]);
  Budget.adjust(ru,a,"F",0);
  assert.equal(b.budget.F,0);
  assert.equal(Budget.peak(model,ru),8);
  Budget.adjust(ru,a,"A",1);
  assert.equal(b.budget.A,0);
  assert.throws(()=>Budget.adjust(ru,a,"P",1));
  assert.throws(()=>Budget.adjust(ru,a,"C",NaN));
});

test("the full price and condition grid agrees with a sorted reference, including each removal", t => {
  const rules = structuredClone(model);
  let inputs = 0, removals = 0;
  // Independent calculation: sort and cap the remainder, so tied maxima are handled explicitly.
  function reference(prices, offset) {
    const [primary = 0, ...rest] = [...prices].sort((x, y) => y - x);
    const other = rest.reduce((x, y) => x + y, 0);
    const extra = Math.min(model.extraLimit, other);
    const value = prices.length ? Math.max(0, primary + extra + offset) : 0;
    return {direct: primary + other, primary, extra, value};
  }

  for (const role of roles) for (const move of role.moves) {
    if (move.delegates) continue;
    for (const branch of move.cases) {
      const keys = branch.results;
      // Only vary prices that can affect this branch. No Cartesian product over unrelated jobs.
      for (let row = 0; row < 5 ** keys.length; row++) {
        const prices = keys.map((key, i) => 1 + Math.floor(row / 5 ** i) % 5);
        keys.forEach((key, i) => { rules.types[key].points = prices[i]; });
        for (let n = 0; n < 3 ** 4; n++) {
          const [A, F, R, C] = [1, 3, 9, 27].map(k => Math.floor(n / k) % 3);
          const action = {...move, budget: {A, F, R, C}};
          const offset = A + F + R - (branch.noRisk ? 0 : C);
          const score = Budget.score(rules, action, branch);
          assert.deepEqual(score, reference(prices, offset), move.id);
          inputs++;
          for (const [index, key] of keys.entries()) {
            const without = Budget.score(rules, action, branch, key);
            assert.deepEqual(without, reference(prices.filter((_, i) => i !== index), offset), move.id);
            assert.ok(without.value <= score.value && without.direct < score.direct);
            removals++;
          }
        }
      }
    }
  }
  assert.ok(inputs && removals);
  t.diagnostic(inputs + " inputs, " + removals + " single-result removals");
});

test("every branch exports its own operation, score, cost state and actor cap", () => {
  const [head,...table]=Budget.table(model,roles);
  const at=(row,key)=>row[head.indexOf(key)];
  let cursor=0;
  for(const r of roles)for(const m of r.moves)for(const c of m.cases){
    const row=table[cursor++];
    assert.equal(row.length,head.length);
    assert.equal(at(row,"局面分"),Budget.score(model,m,c).value);
    assert.equal(at(row,"动作 ID"),m.id);
    assert.equal(at(row,"发动"),c.used?"是":"否");
    assert.equal(at(row,"局面"),c.name);
    for(const op of m.atoms)assert.ok(at(row,"源码定位").includes(op.source));
  }
  assert.equal(cursor,table.length);
  const sample=structuredClone(actor("scout"));
  sample.name='逗号,引号"侦察';
  assert.ok(Budget.csv(Budget.table(model,[sample])).includes('"逗号,引号""侦察"'));
});

test("the atom ledger lists each source operation once and prices each group only once", () => {
  const [head,...table] = Budget.atomTable(model,roles);
  const at = (row,key) => row[head.indexOf(key)];
  const seen = new Set();
  let total = 0;
  for (const r of roles) for (const m of r.moves) {
    total += m.atoms.length;
    for (const [key,ops] of Object.entries(m.groups)) {
      const group = table.filter(row => at(row,"动作 ID") === m.id && at(row,"类型 ID") === key);
      assert.deepEqual(group.map(row => at(row,"操作")),ops);
      const prices = group.map(row => at(row,"组内基准点（仅首行）")).filter(v => v !== "");
      assert.deepEqual(prices,[model.types[key].points]);
      for (const row of group) {
        assert.equal(row.length,head.length);
        const atom = m.atoms.find(a => a.op === at(row,"操作"));
        assert.equal(at(row,"源码定位"),atom.source);
        assert.equal(at(row,"效果"),atom.effect);
        assert.equal(at(row,"计入的局面"),m.cases.filter(c=>c.results.includes(key)).map(c=>c.name).join(" / "));
        seen.add(m.id + "/" + atom.op);
      }
    }
  }
  assert.equal(seen.size,total);
  assert.equal(seen.size,table.length);
});

test("published action ceilings and worked examples use the current catalogue", () => {
  const guide = fs.readFileSync(path.join(__dirname,"../docs/roles.md"),"utf8");
  const rows = guide.split(/\r?\n/).filter(s => s.startsWith("| "))
    .map(s => s.split("|").slice(1,-1).map(cell => cell.trim()));
  const actions = rows.filter(row => /^`[a-z]+\.[a-z]+`$/.test(row[0]));
  assert.equal(actions.length, roles.flatMap(r => r.moves).length);
  assert.equal(new Set(actions.map(row => row[0])).size,actions.length);
  const samples = new Map();
  for (const r of roles) for (const m of r.moves) {
    const row = actions.find(row => row[0] === "`"+m.id+"`");
    assert.ok(row && row[2].split(" · ")[0] === r.name, m.id);
    assert.equal(row[1],r.kind === "style" ? "厨师流派" : r.kind === "tool" ? r.duty+"工具" : r.duty);
    assert.equal(row[3],String(Budget.peak(model,{moves:[m]}) ?? "随本轮"),m.id);
    for (const c of m.cases) {
      const {direct,primary,extra,value} = Budget.score(model,m,c);
      const {A,F,R,C} = Budget.profile(m,c);
      if (direct) samples.set(r.name+" · "+c.name,[String(direct),
        [primary,extra,A,F,R].join(" + ")+" − "+C+" = "+value]);
    }
  }
  const examples = rows.filter(row => row[0].includes(" · ") && row.length === 4);
  assert.ok(examples.length > 0);
  for (const row of examples) assert.deepEqual(row.slice(1,3),samples.get(row[0]),row[0]);
});
