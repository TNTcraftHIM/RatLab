'use strict';
// Node 20+，在本目录运行 node verify.cjs。只用内存合成样本，无需游戏或真实日志。
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const html = fs.readFileSync(path.join(__dirname, 'index.html'), 'utf8');
const source = html.match(/<script>([\s\S]*?)<\/script>/)[1];
const {readLog, fraction, decimal, beforeUse, maps} = vm.runInNewContext(
  source + '\n({readLog, fraction, decimal, beforeUse, maps})', {TextDecoder});

const meta = '[RatLab.Perf] v=0.0.40 host=False map=restaurant role=Scout s=10.00 n/avgMs/maxMs/ge33 ';
const first = '[Info   :Rat Lab Advanced] ' + meta + 'all=500/20.00/20.00/0 off=50/20.00/20.00/0 ' +
  'edge=50/20.00/20.00/0 scan=100/20.00/20.00/0 scan+edge=100/20.00/20.00/0 ' +
  'after=150/20.00/20.00/0 after+edge=50/20.00/20.00/0';
const next = meta + 'all=250/40.00/40.00/250 after=250/40.00/40.00/250';

async function verifyBeforeUse() {
  const pure = (role,key,values) => meta.replace('Scout',role) + 'all=' + values + ' ' + key + '=' + values;
  const mouse = pure('None','off','1000/10.00/10.00/0');
  const second = pure('None','off','500/20.00/60.00/2');
  const off = pure('Scout','off','800/12.50/45.00/1');
  const edge = pure('Scout','edge','500/20.00/20.00/0');
  const scan = pure('Scout','scan','500/20.00/90.00/1');
  const read = (...lines) => readLog(new Blob([lines.join('\n')]));
  const rows = (a,b) => beforeUse([{label:'A',data:a},{label:'B',data:b}], a.groups.values().next().value);
  const ordinary = await read(mouse,second);
  // 不相邻的整段也可计入。混合段中的 off 与 edge 帧只留在原阶段表。
  const scout = await read(off,first,scan,next,edge,pure('Scout','off','400/25.00/65.00/3'),edge);
  const group = scout.groups.values().next().value;
  assert.equal(group.bins.off.n,1250);
  assert.equal(group.bins.scan.maxMs,90);
  const [base,dark,lit] = rows(scout,ordinary);
  assert.equal(base.label,'B');
  assert.equal(base.bin.avgMs,20000/1500);
  assert.equal(dark.base,'B');
  assert.equal(dark.bin.windows,2);
  assert.equal(dark.bin.n,1200);
  assert.equal(dark.bin.maxMs,65);
  assert.equal(dark.bin.ge33,4);
  assert.equal(dark.delta,20000/1200 - 20000/1500);
  assert.equal(lit.bin.windows,2);
  assert.equal(lit.delta,20 - 20000/1500);
  const combined = await read(mouse,second,off,off,edge);
  assert.equal(rows(combined)[1].delta,12.5 - 20000/1500);
  assert.equal(rows(combined)[2].delta,null);
  assert.equal(rows(await read(mouse),scout)[1].delta,null);
  assert.equal(rows(ordinary,await read(first,next,scan))[1].bin,undefined);
  // 每份日志独立计数。即使两份都有普通鼠，也不拼两段凑够门槛。
  const both = rows(combined,await read(mouse,off,off));
  assert.equal(both[2].base,'A');
  assert.equal(both[4].base,'B');
  assert.equal(both[4].delta,null);
  for (const other of [off.replace('Scout','Wildcard/Scout'),off.replace('False','True'),
    off.replace('restaurant','annex'),off.replace('0.0.40','0.0.41')])
    assert.equal(rows(ordinary,await read(other,other)).length,0);
  assert.equal(rows(scout,await read(mouse.replace('None','Chef/None'))).length,0);
  assert.equal(beforeUse([],undefined).length,0);
}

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

  // PerfMeter 记录实际布局号。5～7 仅供练习，12、13 是联机菜单编号。
  const reorder = (version,id) => next.replace('0.0.40',version).replace('restaurant','reorder' + id);
  const layouts = await readLog(new Blob([[
    ...[1,2,3,4].map(id => reorder('0.0.42',id)),
    ...[4,5,6,7,8,9,10,12,13].map(id => reorder('0.0.43',id))
  ].join('\n')]));
  assert.deepEqual([...layouts.groups.keys()], [
    ...[1,2,3,4].map(id => '0.0.42|False|reorder' + id + '|Scout'),
    ...[4,8,9].map(id => '0.0.43|False|reorder' + id + '|Scout')
  ]);
  assert.equal(layouts.windows,7);
  assert.equal(layouts.invalid,6);
  assert.equal(maps.reorder8,'四桌换位');
  assert.equal(maps.reorder9,'两间房，四张桌');
  await verifyBeforeUse();
  console.log('合成样本复算通过。收起后未亮边共 400 帧，均值 32.50 ms，最慢 40.00 ms，≥33 ms 共 250 帧，占 62.50%。');
  console.log('开启前整段对照通过。已核对混合段、亮边、峰值、补采门槛和日志分组。');
}
verify().catch(error => { console.error(error); process.exitCode = 1; });
