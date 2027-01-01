// Node 20+. Run the template with sample files, or pass the finished HTML and optionally its release ZIP.
import assert from 'node:assert/strict';
import { createHash, webcrypto } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { basename } from 'node:path';
import { runInNewContext } from 'node:vm';

const [source = new URL('match.js', import.meta.url), archive] = process.argv.slice(2);
const text = readFileSync(source, 'utf8');
const html = /\.html$/i.test(source);
assert(!archive || html, 'pass the finished HTML before its ZIP');

// Exercise the page's own event handlers without a browser, network, or installed files.
function node() {
  return {
    addEventListener(type, fn) { this[type] = fn; },
    append(...children) { this.children = children; },
    replaceChildren(...children) { this.children = children; },
    focus() {}
  };
}

const names = ['API', 'Config', 'QoL', 'Advanced', 'MapLoader', 'Rooms']
  .map(part => `RatLab.${part}.dll`);
// All mock DLLs have the same size so a size-only check cannot pass.
const dlls = names.map((name, i) => new File([`bytes-${i}`], name));
const zip = new File(['bundle'], 'bundle.zip');
const renamed = (file, name) => new File([file], name);
async function record(file) {
  const sha256 = createHash('sha256').update(new Uint8Array(await file.arrayBuffer())).digest('hex');
  return { name: file.name, size: file.size, sha256 };
}
const sample = { zip: await record(zip), dlls: await Promise.all(dlls.map(record)) };
const page = html ? text : readFileSync(new URL('check-files.html', import.meta.url), 'utf8')
  .replace('/* MANIFEST */', () => JSON.stringify({ version: '0.0.1', ...sample }))
  .replace('/* MATCH */', () => text);
const scripts = [...page.matchAll(/<script\b[^>]*>([\s\S]*?)<\/script>/gi)];
assert.equal(scripts.length, 1, 'expected a single inline script');
const ids = {};
for (const [, id] of page.matchAll(/\bid="([^"]+)"/g)) ids[id] = node();
const scope = { crypto: webcrypto, location: { hash: '' }, window: node(),
  document: { ...node(), documentElement: node(), createElement: node, getElementById: id => ids[id] } };
const { matchFiles, manifest } = runInNewContext(scripts[0][1] + '\n;({matchFiles, manifest})', scope);

async function check(files, ok = false) {
  const result = await matchFiles(files, sample);
  assert.equal(result.ok, ok, files.map(f => f.name).join(', ') || 'empty selection');
  return result;
}

assert.equal((await check([])).zip.status, 'unchecked');
const six = await check([...dlls].reverse(), true);
assert.deepEqual(Array.from(six.dlls, row => row.name), names);
assert(six.dlls.every(row => row.status === 'match'));
assert.equal(six.zip.status, 'unchecked');
const loader = dlls.find(f => f.name === 'RatLab.MapLoader.dll');
const five = dlls.filter(f => f !== loader);
const old = new File(['older-4'], loader.name);
const loaderStatus = result => result.dlls.find(row => row.name === loader.name).status;
assert.equal(loaderStatus(await check(five)), 'missing');
assert.equal(loaderStatus(await check([...five, old])), 'mismatch');
assert.equal(loaderStatus(await check([...dlls, old])), 'duplicate');
await check([...five, renamed(loader, loader.name.toUpperCase())], true);
assert.equal((await check([renamed(loader, 'Another.MapLoader.dll')])).extras[0].status, 'mismatch');
const onlyZip = await check([zip], true);
assert.equal(onlyZip.zip.status, 'match');
assert(onlyZip.dlls.every(row => row.status === 'unchecked'));
assert((await check([zip, ...dlls])).mixed);
assert.equal((await check([new File(['oldzip'], zip.name)])).zip.status, 'mismatch');
assert.equal((await check([new File(['older-0'], names[0]), ...dlls.slice(1)])).dlls[0].status, 'mismatch');
assert.equal((await check(dlls.slice(1))).dlls[0].status, 'missing');
const upper = renamed(dlls[0], names[0].toUpperCase());
const copy = renamed(dlls[0], '副本.dll');
const saved = renamed(zip, '下载 (1).ZIP');
await check([upper, ...dlls.slice(1)], true);
await check([saved], true);
assert.equal((await check([zip, saved])).zip.status, 'duplicate');
assert.equal((await check([...dlls, upper])).dlls[0].status, 'duplicate');
assert.equal((await check([...dlls, copy])).extras[0].status, 'duplicate');
assert.equal((await check([copy, ...dlls.slice(1)])).extras[0].status, 'mismatch');

let reads = 0;
function unreadable(name, size) {
  return { name, size, async arrayBuffer() { reads++; throw new Error('read failed'); } };
}
const broken = unreadable(names[0], dlls[0].size);
const skipped = await check([unreadable(names[0], 0), unreadable('notes.txt', zip.size),
  unreadable('../private.dll', dlls[0].size), unreadable('huge.zip', 2 ** 32)]);
assert.equal(skipped.dlls[0].status, 'mismatch');
assert.deepEqual(Array.from(skipped.extras, row => row.name), ['notes.txt', '']);
assert(skipped.extras.every(row => row.status === 'unchecked'));
await check([...dlls, unreadable('extra.txt', dlls[0].size)]);
await check([{ ...broken, webkitRelativePath: 'folder/file.dll' }, { ...broken, isDirectory: true }]);
assert((await check(Array(33).fill(broken))).tooMany);
scope.crypto = undefined;
assert((await check([broken])).unsupported);
scope.crypto = webcrypto;
assert.equal(reads, 0, 'invalid or unsupported inputs must not be read');
const error = await check([broken, ...dlls.slice(1)]);
assert(error.readError);
assert.equal(error.dlls[0].status, 'unchecked');
assert.equal(reads, 1);
console.log('PASS: synthetic ZIP and DLL selections, errors and read limits');

async function checkPage(release) {
  assert.match(manifest.version, /^\d+\.\d+\.\d+$/);
  assert.deepEqual(Array.from(manifest.dlls, row => row.name), names);
  for (const row of [manifest.zip, ...manifest.dlls]) {
    assert(Number.isSafeInteger(row.size) && row.size > 0);
    assert.match(row.sha256, /^[0-9a-f]{64}$/);
  }
  assert.equal(ids.version.textContent, manifest.version);
  assert.equal(ids.archive.textContent, manifest.zip.name);
  assert.equal(ids.list.children.length, names.length + 1);
  const initial = ids.verdict.textContent;
  function choose(...files) {
    ids.files.files = files;
    return ids.files.change();
  }
  function drop(...files) {
    return scope.document.drop({ preventDefault() {}, dataTransfer: { files } });
  }
  if (!html) {
    await choose(...five);
    assert.equal(ids.result.className, 'warn');
    assert.match(ids.advice.textContent, /RatLab\.MapLoader\.dll.*六个插件/);
    ids.language.click();
    assert.match(ids.advice.textContent, /RatLab\.MapLoader\.dll.*all six/);
    ids.language.click();
    await choose(...five, old);
    assert.equal(ids.result.className, 'warn');
    assert.match(ids.verdict.textContent, /与原包不同/);
    await choose(...dlls);
    assert.equal(ids.result.className, 'match');
    ids.clear.click();
    assert.equal(ids.verdict.textContent, initial);
  }
  if (release) {
    assert.deepEqual(await record(release), structuredClone(manifest.zip));
    await choose(release);
    assert.equal(ids.result.className, 'match');
    assert.equal(ids.files.value, '');
    await choose();
    assert.equal(ids.result.className, 'match', 'canceling the picker discarded a valid result');
    await drop();
    assert.equal(ids.verdict.textContent, initial, 'empty drop kept the previous match');
    assert(!ids.list.children.some(row => row.className === 'match'));
  }
  // Keep one read outstanding until a newer selection or Clear has completed.
  function startSlowRead(file) {
    let resume;
    const gate = new Promise(resolve => { resume = resolve; });
    const pending = choose({ ...manifest.zip, async arrayBuffer() {
      await gate;
      if (!file) throw new Error('late read error');
      return file.arrayBuffer();
    } });
    return async () => { resume(); await pending; };
  }
  const finishDropped = startSlowRead(release);
  await drop();
  assert.equal(ids.clear.disabled, true, 'empty drop did not clear the pending read');
  await finishDropped();
  assert.equal(ids.verdict.textContent, initial, 'late result replaced the empty drop');
  const finishOld = startSlowRead(release);
  await drop(new File([], 'bad.zip'));
  assert.equal(ids.result.className, 'warn');
  const latest = ids.verdict.textContent;
  await finishOld();
  assert.equal(ids.verdict.textContent, latest, 'late result replaced newer selection');
  const finishCleared = startSlowRead();
  ids.clear.click();
  await finishCleared();
  assert.equal(ids.verdict.textContent, initial, 'late result replaced cleared state');
  await choose(unreadable(manifest.zip.name, manifest.zip.size));
  assert.equal(ids.result.className, 'warn');
  assert.notEqual(ids.verdict.textContent, latest);
  const beforeSwitch = reads;
  ids.language.click();
  assert.equal(scope.document.documentElement.lang, 'en');
  assert.equal(reads, beforeSwitch, 'changing language must not read files again');
  console.log('PASS: page manifest, file input, cancel, drop, stale reads, clear and language');
}
await checkPage(archive ? new File([readFileSync(archive)], basename(archive)) : html ? null : zip);
