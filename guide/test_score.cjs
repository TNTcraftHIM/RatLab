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

test("zero effect is zero even if used, a paid miss is not a rejected cast", () => {
  assert.deepEqual(points("shaman.thunder"), [8, 5, 0]);
  assert.equal(find("shaman.thunder").cases[2].used, true);
  assert.deepEqual(points("bowl.slide"), [4, 0, 0]);
  assert.equal(find("bowl.slide").cases[1].used, true);
  assert.equal(find("bowl.slide").cases[2].used, false);
  assert.deepEqual(points("listen.ping"), [5, 0]);
  assert.deepEqual(points("scarecrow.double"), [7, 5, 4, 0]);
  assert.deepEqual(points("glider.glide"), [8, 6, 8, 6, 0]);
  assert.deepEqual(points("scout.scan"), [9, 7, 6, 0]);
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
    assert.equal(row[1],r.kind === "rat" ? r.duty : r.kind === "style" ? "厨师流派" : r.duty+"工具");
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
