'use strict';
// node picks/check.cjs [成品目录]。取成品中的控件和脚本，在内存里逐组改选。
const assert = require('node:assert/strict');
const path = require('node:path');
const dir = process.argv[2] || path.resolve(__dirname, '../.artifacts');
const page = require('node:fs').readFileSync(path.join(dir, '今晚选谁.html'), 'utf8');
const roles = require('../v39.json').roles;
const seats = require('./seats.json');
assert.deepEqual(seats.map(s => s.id), roles.map(r => r.id));
assert.match(page, /v41[\s\S]*一厨七鼠[\s\S]*熟手开麦[\s\S]*30 秒任务锁/);
assert.deepEqual([...page.matchAll(/href="([^#"][^"]*)"/g)].map(m => m[1]),
  ['原评分对照.html', 'v39职业评分.html', 'RatLabTheory.html']);
assert.doesNotMatch(page, /localStorage|sessionStorage|indexedDB|fetch\(|XMLHttpRequest|<script [^>]*src=|https?:\/\//i);

function element() {
  return {
    textContent: '', focus() {}, scrollIntoView() {},
    setAttribute(k, v) { this[k] = v; },
    append(...nodes) { for (const n of nodes) this.textContent += n.textContent ?? n; },
    replaceChildren() { this.textContent = ''; }
  };
}
const controls = [...page.matchAll(/<(?:section|a|button|article)\b[^>]*\bdata-[^>]+>/g)].map(([tag]) => ({
  ...element(), tag, dataset: Object.fromEntries([...tag.matchAll(/data-(\w+)="([^"]+)"/g)].map(m => m.slice(1)))
}));
const all = key => controls.filter(c => key in c.dataset);
const get = (key, value) => all(key).find(c => c.dataset[key] === value);
const ids = Object.fromEntries([...page.matchAll(/\bid="([^"]+)"/g)].map(m => [m[1], element()]));
const document = {
  body: {dataset: {}}, getElementById: id => ids[id], createElement: element,
  querySelectorAll: selector => all(selector.slice(6, -1))
};
const order = [];
for (const role of roles) {
  const card = get('role', role.id);
  const seat = seats.find(s => s.id === role.id);
  assert.equal(card.dataset.seat, role.side === 'mole' ? '内鬼' : role.duty);
  for (const mode of ['win', 'play']) assert.equal(Number(card.dataset[mode]), seat[mode]);
  const text = page.split(card.tag)[1].split('</article>')[0];
  for (const [tag, field] of [['h3', role.name], ['p', seat.case], ['p class="why"', seat.why],
    ['p class="other"', seat.other], ['p', seat.change]]) {
    const escaped = field.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;')
      .replaceAll('"', '&quot;').replaceAll("'", '&#x27;');
    assert.ok(text.includes('<' + tag + '>' + escaped + '</'), role.id);
  }
  const nodes = {h3: {textContent: role.name}, '.why': {textContent: seat.why},
    '.other': {textContent: seat.other}, '.first': {}, '.mine': {}};
  card.querySelector = key => nodes[key];
  card.parentElement = {append(row) { order.push(row.dataset.role); }};
}
require('node:vm').runInNewContext(page.match(/<script>([\s\S]*?)<\/script>/)[1], {document}, {timeout: 1500});
assert.deepEqual(['role', 'pick', 'top'].map(k => all(k).length), [18, 17, 8]);
assert.equal(get('pick', 'mole'), undefined);
const pressed = button => button['aria-pressed'] === 'true';
let count = 0;
for (const mode of ['win', 'play']) {
  for (const group of ['先锋', '游侠', '支援', '厨师']) {
    const members = seats.filter(s => get('role', s.id).dataset.seat === group).sort((a, b) => a[mode] - b[mode]);
    const best = members[0];
    const link = all('top').find(c => c.dataset.top === best.id && c.dataset.goal === mode);
    assert.ok(link.tag.includes('href="#role-' + best.id + '"'));
    order.length = 0;
    link.onclick({preventDefault() {}});
    assert.deepEqual(order, members.map(s => s.id));
    assert.ok(pressed(get('mode', mode)) && pressed(get('group', group)));
    assert.deepEqual(all('zone').filter(z => !z.hidden).map(z => z.dataset.zone), [group]);
    assert.equal(ids.compare.textContent, '');
    for (const member of members) {
      const button = get('pick', member.id);
      assert.ok(!button.hidden);
      button.onclick();
      assert.deepEqual(all('pick').filter(b => !b.hidden && pressed(b)), [button]);
      for (const s of [member, best]) assert.ok(ids.compare.textContent.includes(mode === 'win' ? s.why : s.other));
      count++;
    }
  }
}
get('group', '内鬼').onclick();
assert.ok(ids.picker.hidden && all('pick').every(b => b.hidden));
get('group', '先锋').onclick();
ids.reset.onclick();
assert.ok(ids.reset.disabled && !ids.clear.disabled && !ids.compare.textContent);
get('mode', 'win').onclick();
assert.ok(ids.compare.textContent);
ids.clear.onclick();
assert.ok(ids.clear.disabled && ids.reset.disabled && !ids.compare.textContent);
assert.equal(count, 34);
console.log('今晚选谁 · 18 个身份、8 个首选入口、34 次改选及按组重选、清空通过。');
