// Node.js 20+, no install. Run the exact scripts in the local page.
"use strict";
const {test} = require("node:test");
const assert = require("node:assert/strict");
const html = require("node:fs").readFileSync(require("node:path").join(__dirname,"cage-review.html"),"utf8");
const scripts = [...html.matchAll(/<script[^>]*>([\s\S]*?)<\/script>/g)].map(m=>m[1]);
assert.equal(scripts.length,2);
assert.doesNotMatch(html,/(?:src|href)\s*=|\b(?:fetch|WebSocket|localStorage)\b/);
const {rates, compare} = new Function(scripts[0] + "\nreturn {rates,compare}")();
const initial = {full:240, food:20, elapsed:0, walk:34, unlock:5, leave:1, hunt:false, start:0, others:1};
const run = (rate, overrides={}) => compare({...initial, ...overrides}, rate);
const near = (a,b) => assert.ok(Math.abs(a-b)<1e-8, a+" != "+b);

test("20% / 240 s. Natural drain changes, the grace period does not", () => {
  assert.deepEqual(rates, [1,2,4,6]);
  const rows = rates.map(rate=>run(rate));
  assert.deepEqual(rows.map(r=>r.zero),[48,24,12,8]);
  assert.deepEqual(rows.map(r=>r.death),[78,54,42,38]);
  assert.deepEqual(rows.map(r=>r.limit),[72,48,36,32]);
  assert.deepEqual(rows.map(r=>r.status),["out","out","out","dead"]);
  assert.deepEqual(rows.map(r=>r.outsideDeath),[78,54,42,undefined]);
  assert.equal(run(2,{food:100,full:280}).zero,140);
});

test("The magician can pay at exactly 15 points", () => {
  assert.deepEqual(rates.map(m=>run(m).swap),[12,6,3,2]);
  assert.equal(run(6,{food:15}).swap,0);
  assert.equal(run(1,{food:14.9}).swap,null);
});

test("The rat must leave before both deadlines, not just see the door open", () => {
  assert.equal(run(6,{walk:32.25}).status,"dead");
  assert.equal(run(6,{walk:32}).status,"edge");
  assert.equal(run(6,{walk:31.75}).status,"out");
  assert.equal(run(1,{leave:5}).status,"edge");
  assert.equal(run(1,{leave:5.25}).status,"closed");
  assert.equal(run(1,{leave:4.75}).status,"out");
  // Opens at 7, leaves at 8. Spend 8 * 2 full-rate seconds before exiting.
  const early = run(2,{walk:2});
  near(early.left,100*32/240);
  assert.equal(early.outsideZero,40);
  assert.equal(early.outsideDeath,70);
  assert.equal(run(6,{walk:2}).outsideDeath,38);
});

test("An empty arrival carries its timer; a positive arrival has a fresh grace period", () => {
  for (const rate of rates) {
    assert.equal(run(rate,{food:0,elapsed:21,walk:2,hunt:true}).outsideDeath,9);
    assert.equal(run(rate,{food:0,elapsed:22,walk:2}).status,"edge");
    assert.equal(run(rate,{food:0,elapsed:23,walk:2}).status,"dead");
    assert.equal(run(rate,{elapsed:21}).death,run(rate).death);
  }
});

test("One hunt only affects time spent outside with positive food; 3 others saturate", () => {
  const hunt = (others, start=0) => run(2,{walk:2,hunt:true,others,start});
  near(hunt(1).outsideDeath,70-12*.15);
  near(hunt(1,-5).outsideDeath,70-7*.15);
  near(hunt(1,-12).outsideDeath,70);
  near(hunt(0).outsideDeath,70);
  near(hunt(3).outsideDeath,70-12*.45);
  near(hunt(4).outsideDeath,hunt(3).outsideDeath);
  near(hunt(1,10).outsideDeath,70-20*.15);
  near(hunt(1,38).outsideDeath,38+2/1.15+30);
  near(hunt(1,50).outsideDeath,70);
  near(run(6,{walk:2,hunt:true}).outsideDeath,38);
  assert.equal(run(6,{hunt:true}).death,38);
});

// Verify that control IDs, presets, event handlers and rendering agree without a browser.
test("Page wiring, presets, room selection, radio buttons and blank inputs", () => {
  const nodes = Object.create(null);
  let input;
  function create(id) {
    assert.ok(!(id in nodes), "duplicate id " + id);
    nodes[id] = {style:{setProperty(){}},classList:{toggle(){}},validity:{valid:true},
      parentElement:{textContent:""}, get valueAsNumber(){return Number(this.value);}};
  }
  function collect(source) {
    for (const m of source.matchAll(/\sid="(\w+)"/g)) create(m[1]);
  }
  collect(html.slice(0,html.indexOf("<script")));
  nodes.rows.appendChild = row => collect(row.innerHTML);
  const document = {getElementById:id=>nodes[id],createElement:()=>({}),addEventListener:(key,fn)=>{input=fn}};
  new Function("document", scripts.join("\n"))(document);
  assert.match(nodes.headline.textContent,/×4.*2 秒/);
  nodes.rate2.checked = false;
  nodes.rate3.checked = true;
  input({target:{id:"rate3"}});
  assert.match(nodes.headline.textContent,/×6.*晚了 2 秒/);
  nodes.walk.value = 32;
  nodes.ready.value = 2;
  for (const [food, death, price] of [[19.99,"37.996","1.996"], [20.01,"38.004","2.004"]]) {
    nodes.food.value = food;
    input({target:{id:"food"}});
    assert.equal(nodes.death3.textContent,death);
    assert.ok(nodes.swap.innerHTML.includes(price));
    assert.match(nodes.headline.textContent,/0\.004 秒/);
    assert.match(nodes.deadline.textContent,/压线复核/);
  }
  nodes.food.value = 20.00025;
  nodes.ready.value = 2.0002;
  input({target:{id:"ready"}});
  assert.match(nodes.swap.innerHTML,/≈2 秒<b>等不起/);
  nodes.rate3.checked = false;
  nodes.early.onclick();
  assert.match(nodes.pressure.textContent,/1\.8 秒/);
  nodes.rate1.checked = false;
  nodes.empty.onclick();
  assert.equal(nodes.elapsedLine.hidden,false);
  assert.match(nodes.headline.textContent,/1 秒/);
  nodes.rate3.checked = false;
  nodes.reset.onclick();
  input({target:{id:"room",value:"five"}});
  assert.equal(nodes.full.value,280);
  assert.equal(nodes.unlock.value,4);
  input({target:{id:"foodBar",value:15}});
  assert.equal(nodes.food.value,15);
  nodes.ready.value = 0;
  input({target:{id:"ready"}});
  assert.match(nodes.swap.innerHTML,/刚好够/);
  nodes.food.validity.valid = false;
  input({target:{id:"food"}});
  assert.equal(nodes.results.hidden,true);
  assert.equal(nodes.error.hidden,false);
});
