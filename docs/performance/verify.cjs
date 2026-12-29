'use strict';
// Node 20+，在本目录运行 node verify.cjs。只用内存合成样本，无需游戏或真实日志。
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const html = fs.readFileSync(path.join(__dirname, 'index.html'), 'utf8');
const source = html.match(/<script>([\s\S]*?)<\/script>/)[1];
const {readLog, fraction, decimal} = vm.runInNewContext(source + '\n({readLog, fraction, decimal})', {TextDecoder});

const meta = '[RatLab.Perf] v=0.0.40 host=False map=restaurant role=Scout s=10.00 n/avgMs/maxMs/ge33 ';
const first = '[Info   :Rat Lab Advanced] ' + meta + 'all=500/20.00/20.00/0 off=50/20.00/20.00/0 ' +
  'edge=50/20.00/20.00/0 scan=100/20.00/20.00/0 scan+edge=100/20.00/20.00/0 ' +
  'after=150/20.00/20.00/0 after+edge=50/20.00/20.00/0';
const next = meta + 'all=250/40.00/40.00/250 after=250/40.00/40.00/250';

async function verify() {
  const empty = await readLog(new Blob());
  assert.equal(empty.windows, 0);
  const a = await readLog(new Blob(['\uFEFF', first, '\r\n', next]));
  assert.equal(a.windows, 2);
  assert.equal(a.groups.size, 1);
  const {bins} = [...a.groups.values()][0];
  assert.equal(Object.keys(bins).length, 7);
  assert.equal(bins.all.n, 750);
  assert.equal(decimal.format(bins.all.avgMs), '26.67');
  assert.equal(fraction(bins.all.ge33, bins.all.n), '33.33%');
  // 合成收起后未亮边组共有 150 帧 × 20 ms 与 250 帧 × 40 ms。
  const after = bins.after;
  assert.equal(after.n, 400);
  assert.equal(after.avgMs, (150*20 + 250*40) / 400);
  assert.equal(after.maxMs, 40);
  assert.equal(after.ge33, 250);
  assert.equal(fraction(after.ge33, after.n), '62.50%');
  assert.equal(fraction(1, 100000), '<0.01%');
  assert.equal(fraction(99999, 100000), '>99.99%');

  const b = await readLog(new Blob([[
    '普通消息 ' + first, next, next.replace('Scout','Wildcard/Scout'),
    next.replace('False','True'), next.replace('restaurant','annex'), next.replace('0.0.40','0.0.41'),
    next.replace('Scout','UnknownUser'), next.replace('after=250','after=249'), next.slice(0,-3),
    next.replaceAll('/250 ','/1 ').replace(/\/250$/, '/1')
  ].join('\n')]));
  assert.equal(b.windows, 5);
  assert.equal(b.groups.size, 5);
  assert.equal(b.invalid, 4);
  assert.equal([...b.groups.values()][0].bins.off, undefined);
  assert.equal([...b.groups.values()][0].bins.after.n, 250);
  assert.equal(after.n, 400);
  console.log('合成样本复算通过。收起后未亮边共 400 帧，均值 32.50 ms，最慢 40.00 ms，≥33 ms 共 250 帧，占 62.50%。');
}
verify().catch(error => { console.error(error); process.exitCode = 1; });
