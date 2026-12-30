// Node.js 20+, no install. Exercise the local page without a browser.
"use strict";
const assert = require("node:assert/strict");
const path = require("node:path");
const html = require("node:fs").readFileSync(path.join(__dirname,"tasks.html"),"utf8");

// Read the real controls and defaults before running both page scripts.
const nodes = Object.create(null), labels = [];
for (const [, tag, text] of html.split("<script")[0].matchAll(/(<\w+[^>]*>)([^<]*)/g)) {
  const id = tag.match(/\sid="([^"]+)"/)?.[1];
  const en = tag.match(/\sdata-en="([^"]+)"/)?.[1];
  const node = {id, textContent:text, dataset:{en}, checked:/\schecked\b/.test(tag),
    setAttribute(key,value) { this[key] = value; }};
  if (id) {
    assert(!nodes[id], "duplicate id " + id);
    nodes[id] = node;
  }
  if (en) labels.push(node);
}
function select(id, values) {
  const options = html.split('id="' + id + '"')[1].split("</select>")[0];
  const list = [...options.matchAll(/<option\b[^>]*\bvalue="([^"]+)"[^>]*>/g)];
  assert.deepEqual(list.map(m => m[1]), values);
  nodes[id].value = (list.find(m => /\sselected\b/.test(m[0])) || list[0])[1];
}
const stars = ["3","4","5","6"], cages = ["all","main","kitchen","storage"];
select("stars", stars);
select("cage", cages);
const document = {
  documentElement:{lang:html.match(/<html lang="([^"]+)"/)[1]},
  getElementById:id => nodes[id],
  querySelectorAll:selector => { assert.equal(selector,"[data-en]"); return labels; }
};
const scripts = [...html.matchAll(/<script[^>]*>([\s\S]*?)<\/script>/g)].map(m => m[1]);
assert.equal(scripts.length, 2);
const chinese = labels.map(n => n.textContent);
const launch = new Function("document", "location", scripts.join("\n") + "\nreturn DATA;");
const data = launch(document, {hash:""});

// The v40 three-task preset must still give its old results with Relight off.
assert.deepEqual(data[4].all[7], [
  [0.1272231,0.3582969,0.0732163,0.2199590,0.0239868,0.0735868,0.0318894,0.0981048,0,0],
  [0.9685585,0.9785006,0.6220534,0.6800995,0.1461311,0.1770769,0.2022434,0.2424387,0,0]
]);
assert.deepEqual(data[3].main[7][0].slice(0,2), [0.1448975,0.3139831]);
assert.deepEqual(data[5].kitchen[7][0].slice(0,2), [0.1127188,0.3914666]);
assert.deepEqual(data[6].storage[7][0].slice(0,2), [0.0980457,0.4323615]);
assert.deepEqual(data[4].all[4][1], [0.4481101,0.4514613,0,0,0,0,0.4481101,0.4514613,0,0]);
assert.deepEqual(data[4].all[15], [
  [0.1683117,0.4315488,0.0707152,0.2140342,0.0232436,0.0717915,0.0309088,0.0957250,0.0475277,0.1121603],
  [0.9685585,0.9803058,0.4361116,0.5217781,0.1165934,0.1511495,0.1611509,0.2064152,0.2587862,0.3020683]
]);
assert.deepEqual(data[4].all[8][1], [0.6703468,0.6732553,0,0,0,0,0,0,0.6703468,0.6732553]);

const pool = [nodes.oven,nodes.paper,nodes.ring,nodes.relight];
const visited = new Set();
function check() {
  const s = nodes.stars.value, c = nodes.cage.value, p = +nodes.priority.checked;
  const mask = pool.reduce((m,node,i) => m | node.checked << i, 0);
  const key = [s,c,mask,p].join("/");
  visited.add(key);
  assert.equal(nodes.count.textContent, pool.filter(n => n.checked).length + "/4", key);
  const modes = document.documentElement.lang === "en" ? ["Off","On"] : ["关","开"];
  assert.equal(nodes.switch.textContent, modes[p]);
  assert(nodes.whole.textContent.includes(String(Number(s)+1)));
  for (let i = 0; i < pool.length; i++) {
    assert.equal(nodes["mode"+i].textContent, modes[p]);
    assert.equal(nodes["alt"+i].textContent, modes[1-p]);
  }
  for (const [name, index] of [["odds",p],["other",1-p]]) {
    const row = data[s][c][mask][index];
    assert.equal(row.length, 10);
    row.forEach((x,i) => {
      assert(x >= 0 && x <= 1, key);
      if (i % 2 === 0) assert(x <= row[i+1], key);
      if (!(mask & [15,1,2,4,8][Math.floor(i/2)])) assert.equal(x, 0, key);
      assert(x <= row[i % 2], key);
      assert(data[s][c][mask][0][i] <= data[s][c][mask][1][i], key);
      if (c === "all") {
        const sum = cages.slice(1).reduce((n,k) => n + data[s][k][mask][index][i], 0);
        assert(Math.abs(sum/3 - x) < 1e-7, key);
      }
      assert.equal(nodes[name+i].textContent, (x*100).toFixed(2)+"%", key+" "+name+i);
    });
  }
  for (const i of [0,1]) {
    assert.equal(nodes["bar"+i].width, data[s][c][mask][p][i]*100);
    for (const x of ["x1","x2"]) assert.equal(nodes["mark"+i][x], data[s][c][mask][1-p][i]*100);
  }
  return key;
}
function change(node, field, value) {
  if (node[field] === value) return;
  node[field] = value;
  node.onchange();
  check();
}
function exercise() {
  visited.clear();
  for (const s of stars) for (const c of cages) {
    change(nodes.stars, "value", s);
    change(nodes.cage, "value", c);
    for (let mask = 0; mask < 16; mask++) {
      pool.forEach((node,i) => change(node, "checked", Boolean(mask & 1 << i)));
      for (const p of [false,true]) change(nodes.priority, "checked", p);
    }
  }
  assert.equal(visited.size, 512);
  for (const bit of [1,2,4,8]) {
    change(nodes.priority, "checked", false);
    const button = nodes["solo"+bit];
    assert(button["aria-label"].includes(nodes["name"+bit].textContent));
    button.onclick();
    assert.equal(check(), "6/storage/"+bit+"/1");
  }
}
assert.equal(check(), "4/all/15/0");
exercise();
assert.match(nodes.tip.textContent, /原版.*吹蜡烛.*备用/);
assert(labels.length > 0);
nodes.language.onclick();
assert.equal(document.documentElement.lang, "en");
assert.deepEqual(labels.map(n => n.textContent), labels.map(n => n.dataset.en));
assert.doesNotMatch(nodes.tip.textContent + document.title, /\p{Script=Han}/u);
assert.equal(check(), "6/storage/8/1");
assert.match(nodes.tip.textContent, /candle.*reserve/);
exercise();
nodes.language.onclick();
assert.equal(document.documentElement.lang, "zh-CN");
assert.deepEqual(labels.map(n => n.textContent), chinese);
assert.match(nodes.tip.textContent, /\p{Script=Han}/u);
assert.equal(check(), "6/storage/8/1");
nodes.reset.onclick();
assert.equal(check(), "4/all/15/0");
launch(document, {hash:"#en"});
assert.equal(document.documentElement.lang, "en");
assert.equal(nodes.language.textContent, "中文");
assert.equal(check(), "4/all/15/0");
console.log("5,120 probabilities, 512 settings per language, presets and reset OK.");
