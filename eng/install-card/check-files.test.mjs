// Node 20+. Run alone for match.js, or pass the finished HTML and optionally its release ZIP.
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
const ids = {};
const scope = { crypto: webcrypto };
let script = text;
if (html) {
  const scripts = [...text.matchAll(/<script\b[^>]*>([\s\S]*?)<\/script>/gi)];
  assert.equal(scripts.length, 1, 'expected a single inline script');
  script = scripts[0][1];
  for (const [, id] of text.matchAll(/\bid="([^"]+)"/g)) ids[id] = node();
  scope.location = { hash: '' };
  scope.window = node();
  scope.document = { ...node(), documentElement: node(), createElement: node, getElementById: id => ids[id] };
}
const api = html ? '({matchFiles, manifest})' : '({matchFiles})';
const { matchFiles, manifest } = runInNewContext(script + '\n;' + api, scope);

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

if (html) {
  assert.match(manifest.version, /^\d+\.\d+\.\d+$/);
  assert.deepEqual(Array.from(manifest.dlls, row => row.name), names);
  for (const row of [manifest.zip, ...manifest.dlls]) {
    assert(Number.isSafeInteger(row.size) && row.size > 0);
    assert.match(row.sha256, /^[0-9a-f]{64}$/);
  }
  assert.equal(ids.version.textContent, manifest.version);
  assert.equal(ids.archive.textContent, manifest.zip.name);
  assert.equal(ids.list.children.length, 7);
  const initial = ids.verdict.textContent;
  function choose(file) {
    ids.files.files = [file];
    return ids.files.change();
  }
  const release = archive && new File([readFileSync(archive)], basename(archive));
  if (release) {
    assert.deepEqual(await record(release), structuredClone(manifest.zip));
    await choose(release);
    assert.equal(ids.result.className, 'match');
    assert.equal(ids.files.value, '');
    console.log('PASS: selected release ZIP matches the embedded manifest');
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
  const finishOld = startSlowRead(release);
  await scope.document.drop({ preventDefault() {}, dataTransfer: { files: [new File([], 'bad.zip')] } });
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
  console.log('PASS: page manifest, file input, drop, stale reads, clear and language');
}
