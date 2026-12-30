'use strict';
// node compare/check.cjs [成品目录]。核对可见分数、增停、相邻入口及离线交互。
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const assert = require('node:assert/strict');
const dir = process.argv[2] || path.resolve(__dirname,'../.artifacts');
const html = fs.readFileSync(path.join(dir,'原评分对照.html'),'utf8');
const current = require('../v39.json').roles, old = require('../v31.json').roles;
// 锁定旧表的预算上限。日后图鉴改值时，避免悄悄覆盖历史解释。
const caps = {trickster:7, fighter:9, puppeteer:9, scout:10, glider:8, wildcard:'随招',
  wisp:6, shaman:8, medium:9, magician:6, listen:6, scarecrow:7, cloak:8,
  shepherd:8, hunter:8, gunslinger:6, exile:9, mole:5};
const totals = {role:0, skill:0, budget:0, roleChange:0, skillChange:0, budgetChange:0};
const keys = ['regular','clutch','fun','timing'];
const scores = row=>keys.map(k=>row[k]);
const sample = (markup,kind,after,before) => {
  const nums = [...markup.matchAll(/<span class="num (\w+)( up| down)?" data-current="([^"]+)"(?: data-before="(\d+)")?>([\s\S]*?)<\/b><\/span><\/span>/g)];
  assert.equal(nums.length,after.length);
  nums.forEach(([,k,direction,shown,prior,visible],i)=>{
    const group = k==='cap'?'budget':kind;
    totals[group]++;
    assert.equal(k,keys[i]||'cap');
    assert.equal(shown,String(after[i]));
    assert.ok(visible.endsWith('<b>'+shown));
    if (before && before[i]!==after[i]) {
      totals[group+'Change']++;
      const up = after[i]>before[i];
      assert.equal(prior,String(before[i]));
      assert.equal(direction,up?' up':' down');
      assert.ok(visible.includes('<span class="former">'+prior+'</span>'));
      assert.ok(visible.includes('<span class="arr">'+(up?'↑':'↓')+'</span>'));
    } else {
      assert.equal(prior,undefined);
      assert.equal(direction,undefined);
    }
  });
};
const cards=[], groups=[];
for(const [,part] of html.matchAll(/<section class="group [^"]+"[^>]*>([\s\S]*?)<\/section>/g)){
  groups.push({contains:c=>part.includes('id="'+c.id+'"')});
  for(const [,id,attrs,summary,details] of part.matchAll(/<details class="role" id="([^"]+)"([^>]*)>\s*<summary class="row">([\s\S]*?)<\/summary>([\s\S]*?)<\/details>/g)){
    const r=current.find(item=>item.id===id), pre=old.find(item=>item.id===id);
    assert.ok(summary.includes('<strong>'+r.name+'</strong>'));
    assert.ok(details.includes(r.duty));
    for (const key of ['action','risk','why','adjust','setting','signal','basis','change']) assert.ok(details.includes(r[key]),id+' '+key);
    sample(summary,'role',[...scores(r),caps[id]],[...scores(pre),({puppeteer:8,scout:9,medium:8})[id]??caps[id]]);
    const skills=[...details.matchAll(/<li class="skill" data-skill="([^"]+)"( data-added)?>([\s\S]*?)<\/li>/g)];
    assert.deepEqual(skills.map(([_,n])=>n),r.skills.map(s=>s.name));
    for(const [,name,added,m] of skills){
      const s=r.skills.find(a=>a.name===name), prior=pre.skills.find(a=>a.name===name);
      assert.ok(m.includes(s.note));
      assert.equal(!prior,!!added);
      assert.equal(!prior,m.includes('新增</span>'));
      if (!prior) assert.ok(details.includes('新增「'+name+'」'));
      sample(m,'skill',scores(s),prior&&scores(prior));
    }
    if (id==='shepherd') assert.ok(details.includes('停用「与内鬼换位」'));
    if (id==='medium') assert.ok(details.includes('v41 补充反例'));
    const dataset=Object.fromEntries([...attrs.matchAll(/data-(\w+)/g)].map(m=>[m[1],'']));
    assert.equal('revised' in dataset,!!r.change);
    cards.push({id,dataset,open:false,addEventListener(name,fn){this[name]=fn;},
      querySelector(){return {focus:()=>{this.focus=true;}};},scrollIntoView(){this.scrolled=true;}});
  }
}
assert.deepEqual(totals,{role:72,skill:224,budget:18,roleChange:5,skillChange:6,budgetChange:3});
assert.deepEqual(cards.map(c=>c.id),current.map(r=>r.id));
assert.deepEqual(groups.map(g=>cards.filter(c=>g.contains(c)).length),[3,4,3,7,1]);
assert.equal((html.match(/ data-added/g)||[]).length,4);
assert.ok(html.includes('65 / 72</td>') && html.includes('141 / 224</td>'));
assert.ok(html.includes('预算上限高不代表胜率高'));
for (const name of ['今晚选谁.html','v39职业评分.html']) {
  assert.ok(html.includes('href="'+name+'"'));
  assert.ok(fs.statSync(path.join(dir,name)).isFile());
}
assert.doesNotMatch(html,/localStorage|sessionStorage|indexedDB|fetch\(|XMLHttpRequest|<script [^>]*src=|https?:\/\//i);
const buttons = [...html.matchAll(/<button [^>]*data-filter="(\w+)"/g)].map(([,filter])=>({
  dataset:{filter},setAttribute(k,v){this[k]=v;}
}));
const els = {state:{},jump:{},expand:{},controls:{hidden:true}};
const document={
  getElementById:id=>els[id],
  querySelectorAll:selector=>({'.group':groups,'details.role':cards,'[data-filter]':buttons})[selector]
};
const window={addEventListener(n,f){this[n]=f;}},location={hash:''};
vm.runInNewContext(html.match(/<script>([\s\S]*?)<\/script>/)[1],{window,location,document});
const visible=()=>cards.filter(c=>!c.hidden);
const select=(i,n)=>{
  buttons[i].onclick();
  assert.equal(visible().length,n);
  assert.equal(buttons[i]['aria-pressed'],'true');
  assert.equal(buttons.filter(b=>b['aria-pressed']==='true').length,1);
  assert.ok(els.state.textContent.startsWith(n+' 个身份'));
};
assert.equal(els.controls.hidden,false);
assert.equal(visible().length,18);
select(1,13);
select(2,7);
assert.deepEqual(visible().map(c=>c.id),['puppeteer','scout','medium','listen','shepherd','gunslinger','mole']);
els.expand.onclick();
assert.equal(cards.filter(c=>c.open).length,7);
assert.equal(els.expand.textContent,'全部收起');
els.expand.onclick();
assert.equal(cards.filter(c=>c.open).length,0);
const jump={value:'fighter'};
els.jump.onchange({target:jump});
assert.equal(jump.value,'');
assert.equal(visible().length,18);
assert.ok(cards[1].open && cards[1].focus && cards[1].scrolled);
select(2,7);
location.hash='#wildcard';
window.hashchange();
assert.ok(cards[5].open && cards[5].focus && cards[5].scrolled);
select(0,18);
els.expand.onclick();
assert.equal(cards.filter(c=>c.open).length,18);
cards[0].open=false;
cards[0].toggle();
assert.equal(els.expand.textContent,'全部展开');
console.log('OK',totals,'filters 18/13/7 · 4 added · 1 retired · jump, hash, expand, collapse');
