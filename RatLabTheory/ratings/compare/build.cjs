'use strict';
// node compare/build.cjs [成品目录]。只读附表与 v39 评分页、今晚选谁同目录。
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const dir = process.argv[2] || path.resolve(__dirname, '../.artifacts');
const roles = require('../v39.json').roles;
const previous = require('../v31.json').roles;
const abilities = require('../../../guide/data/abilities.json');
const model = require('../../../guide/data/effects.json');
const budget = require('../../../guide/score.js');
const anchor = fs.readFileSync(path.join(__dirname, '../ratings.html.in'), 'utf8');
const icon = anchor.match(/<svg viewBox="0 0 70 58"[\s\S]*?<\/svg>/)[0];

// v31 b56d379 和 v39 98eade6 的 guide/data/abilities.json、effects.json
// 用相同的 guide/score.js 复算。两版仅下列三项角色上限不同。
const priorPeaks = {puppeteer:8, scout:9, medium:8};
const axes = ['regular','clutch','fun','timing'];
const labels = ['平时贡献','关键一手','节目效果','时机难度'];
const short = ['平时','关键','节目','时机'];
const groups = [
  ['rat','先锋','鼠队 · 先锋','牵制厨师，给队友争取时间'],
  ['rat','游侠','鼠队 · 游侠','找路做任务，独自转点'],
  ['rat','支援','鼠队 · 支援','帮队友脱身、接力或换位'],
  ['chef','厨师','厨师方 · 厨师流派','七种流派，开局至多三选一'],
  ['mole','策反身份','厨师方 · 策反身份','由牧羊人策反产生，不占开局名额']
];
// v56 改过名的身份。v31 和 v39 的归档保留当时的名字。
const renamed = {wisp:'幽影', mole:'内鬼'};
// 岗位和短句供速查。展开后保留原票的动作、依据、规则、风险、举例与反证。
const brief = {
  trickster:['引开追兵','放出最多六只假身，交错折返','刚醒要等站稳才出假身'],
  fighter:['拖延押送','冲刺免耗体力，或留招挣脱'],
  puppeteer:['替身挡抓','披上活队友或鼠尸，替自己挡抓','能带昏迷队友，替身被抓后加速'],
  scout:['探路报信','隔墙认出真厨师，查看最近任务','收起后等 6 秒开始回充'],
  glider:['高处抄近路','空手爬墙蹬跳，滑翔越过桌沿'],
  wildcard:['临时补位','每 30 秒轮换一招，也可能抽空','离体中推迟换招，归位后可能轮换'],
  wisp:['隐蔽救援','放慢变淡，站稳耗体力隐身','救援进度到四分之一已至少半显'],
  shaman:['远程救人','落雷震掉厨师手中的鼠或物品'],
  medium:['异地接应','离体操作机关，归位或借尸','归位或借尸后立即回充'],
  magician:['转移风险','随机换位，被抱也能换人','反复送笼，能等换位的时间变短'],
  listen:['听声截路','敲锅听脚步，追加一声定住目标','首声预警更短，追加定身更久'],
  scarecrow:['分路警戒','派机器厨师巡逻，再折返抓鼠'],
  cloak:['岔路埋伏','隐身绕路，完全显形后抓鼠'],
  shepherd:['策反围堵','策反活鼠，空手传到报点附近','传到固定报点，不再和内鬼换位'],
  hunter:['循迹追捕','分析脚印，追踪留印者的位置','追猎加耗只算笼外鼠'],
  gunslinger:['决斗拦截','持枪邀战，空手召回无人拿的原枪','能召回原枪，决斗命中奖两发'],
  exile:['拆散接力','让一只鼠离场闯关，自己留守','失败或超时，标出回场点 3 秒'],
  mole:['协助围堵','向厨师报告原队友当时的位置','标记延至 3 秒，不用自己跑去换位']
};
const esc = value => String(value).replaceAll('&','&amp;').replaceAll('<','&lt;')
  .replaceAll('>','&gt;').replaceAll('"','&quot;');
const fields = row => axes.map(k => row[k]);
const byId = (list,id) => list.find(r=>r.id === id);
const byName = (list,name) => list.find(s=>s.name === name);
const count = (rows,f) => rows.filter(f).length;
const changed = (r,old) => !!old && axes.some(k=>r[k]!==old[k]);
const skills = roles.flatMap(r=>r.skills);
assert.equal(roles.length,18);
assert.equal(skills.length,56);
assert.equal(previous.flatMap(r=>r.skills).length,53);
assert.equal(count(roles,r=>r.change),13);
assert.ok([...roles,...skills].flatMap(fields).every(n=>Number.isInteger(n)&&n>=1&&n<=5));

function metric(key,title,now,then=null) {
  const move = then!==null && now!==then ? (now>then?'up':'down') : '';
  const glyph = move==='up'?'↑':'↓';
  const small = key==='cap'?'预算上限':short[axes.indexOf(key)];
  const value = now===null ? '随招' : now;
  const description = move ? `v31 为 ${then}，v39 ${move==='up'?'升':'降'}至 ${now}` : value;
  const prefix = move ? `<span class="former">${then}</span><span class="arr">${glyph}</span>` : '';
  return `<span class="num ${key}${move?' '+move:''}" data-current="${value}"${move?' data-before="'+then+'"':''}>
    <span class="sr">${title}，${description}</span><span class="mini" aria-hidden="true">${small}</span>
    <span class="value" aria-hidden="true">${prefix}<b>${value}</b></span></span>`;
}
const metrics = (r,old) => axes.map((k,i)=>metric(k,labels[i],r[k],old?.[k]??null)).join('');
const headers = labels.map((label,i)=>`<span class="${axes[i]}">${label}</span>`).join('');
const fact = (title,body) => `<div><dt>${title}</dt><dd>${esc(body)}</dd></div>`;

function skillRow(s,old) {
  const badge = old?'':'<span class="new">新增</span>';
  return `<li class="skill" data-skill="${esc(s.name)}"${old?'':' data-added'}>
    <strong>${esc(s.name)}${badge}</strong>${metrics(s,old)}
    <p>${esc(s.note)}</p></li>`;
}
function revision(r,deltas) {
  if (!r.change) return '<span class="revision blank" aria-label="无改动说明">—</span>';
  return `<span class="revision">${esc(brief[r.id][2])}${deltas.map(d=>'<b>'+d+'</b>').join('')}</span>`;
}
function card(r){
  const old = byId(previous,r.id);
  const a = byId(abilities,r.id), peak = budget.peak(model,a);
  const then = priorPeaks[r.id] ?? peak;
  assert.equal(a.name,renamed[r.id] ?? r.name);
  assert.equal(r.name,old.name);
  assert.equal(r.duty,old.duty);
  assert.equal(!!r.change,!!brief[r.id][2]);
  // 新旧招只在同一身份下按名对照。不同用途的招式各列增停，不画改分箭头。
  const actions = [
    ...r.skills.filter(s=>!byName(old.skills,s.name)).map(s=>'新增「'+s.name+'」'),
    ...old.skills.filter(s=>!byName(r.skills,s.name)).map(s=>'停用「'+s.name+'」')
  ];
  const deltas = r.skills.map(s=>{
    const before = byName(old.skills,s.name);
    if (!changed(s,before)) return '';
    return esc(s.name) + ' · ' + axes.map((k,i) =>
      before[k]===s[k]?'':short[i]+before[k]+(s[k]>before[k]?'↑':'↓')+s[k]
    ).filter(Boolean).join(' ');
  }).filter(Boolean);
  const rescored = changed(r,old) || deltas.length > 0;
  const change = r.change + (actions.length ? '　'+actions.join('，')+'。' : '');
  const [post,act] = brief[r.id];
  const explanation = peak===null ? '随本轮借到的动作和剩余资源判断。空档为 0，换招不刷新冷却或储备。'
    : a.moves.map(m=>m.name+' '+Math.max(...m.cases.map(c=>budget.score(model,m,c).value))).join('、')
      + (a.moves.length>1?'。取最高一招 '+peak+'。':'。');
  const version = change ? `<p class="version"><b>v31 → v39</b>${esc(change)}</p>` : '';
  const v41 = r.id==='medium'?`<p class="version"><b>v41 补充反例</b>灵体能送奶酪，却拿不动戒指和预订牌。六种任务物品里只能拿保险箱便利贴，开麦报号也许就够了。再试放空啤酒，若已有死亡幽灵能及时重开酒头，第二趟离体未必多扣一星。这个判断还待真人对照。</p>`:'';
  return `<details class="role" id="${r.id}"${r.change?' data-revised':''}${rescored?' data-rescored':''}>
    <summary class="row">
      <span class="identity"><strong>${esc(r.name)}</strong><span class="post">${esc(post)}</span></span>
      <span class="action">${esc(act)}</span>${metrics(r,old)}${metric('cap','单次预算上限',peak,then)}
      ${revision(r,deltas)}
    </summary>
    <div class="inside">
      ${version}${v41}
      <p class="operation"><b>${esc(r.name)} · ${esc(r.duty)}</b>${esc(r.action)}</p>
      <div class="skill key" aria-hidden="true"><span>技能与被动 · ${r.skills.length}</span>${headers}<span>用法与限制</span></div>
      <ul>${r.skills.map(s=>skillRow(s,byName(old.skills,s.name))).join('\n')}</ul>
      <dl class="facts">
        ${fact('举例',r.why)}${fact('失手风险',r.risk)}
        ${fact('怎么对照',r.signal)}${fact('什么结果会推翻估分',r.adjust)}
        ${fact('默认条件',r.setting)}${fact('单次预算上限',explanation)}
      </dl>
      <p class="basis">${esc(r.basis)}</p>
    </div>
  </details>`;
}
function section([side,duty,name,role]){
  const members = roles.filter(r=>r.side===side && r.duty===duty);
  return `<section class="group ${side}" aria-label="${name}">
    <h2>${name}<span>${role}</span></h2>
    ${members.map(card).join('\n')}
  </section>`;
}
function distribution(rows,title){
  const stats = (name,numbers)=>{
    const totals=[1,2,3,4,5].map(v=>count(numbers,x=>x===v));
    return `<tr><th scope="row">${name}</th>${totals.map(t=>'<td>'+t+'</td>').join('')}<td>${totals[2]+totals[3]} / ${numbers.length}</td></tr>`;
  };
  return `<table><caption>${title}</caption>
    <thead><tr><th scope="col">分项</th><th>1</th><th>2</th><th>3</th><th>4</th><th>5</th><th>3 或 4 分</th></tr></thead>
    <tbody>${axes.map((k,i)=>stats(labels[i],rows.map(r=>r[k]))).join('')}</tbody>
    <tfoot>${stats('格数',rows.flatMap(fields))}</tfoot></table>`;
}
const middle = rows => count(rows.flatMap(fields),n=>n===3||n===4);
assert.equal(middle(previous),62);
assert.equal(middle(roles),65);
assert.equal(middle(skills),141);
const markup = groups.map(section).join('\n');
const page = fs.readFileSync(path.join(__dirname,'page.html.in'),'utf8')
  .replace('<!--ICON-->',icon)
  .replace('<!--FREQUENCIES-->',distribution(roles,'18 个身份 · 职业分')+distribution(skills,'56 招 · 技能与被动分'))
  .replace('<!--HEADERS-->',headers)
  .replace('<!--ROSTER-->',markup)
  .replace('<!--OPTIONS-->',roles.map(r=>`<option value="${r.id}">${esc(r.name)}</option>`).join(''));
fs.mkdirSync(dir,{recursive:true});
const target = path.join(dir,'原评分对照.html');
fs.writeFileSync(target,page,'utf8');
console.log(target);
