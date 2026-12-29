// Use the shipping editor's parser. Keep the printable route data and the host download in sync.
"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const { createHash } = require("node:crypto");
const read = file => fs.readFileSync(path.join(__dirname, file), "utf8").replaceAll("\r\n", "\n");
const editor = read("../../extensions/RatLab.Rooms/Editor/room-editor.html");
const model = editor.match(/<script id="model">([\s\S]*?)<\/script>/)[1];
const { readBytes, cellName } = vm.runInNewContext(model + "\n({readBytes,cellName})", {TextEncoder, TextDecoder});
const bytes = fs.readFileSync(path.join(__dirname, "Practice.room"));
const page = read("index.html");
assert.equal(page.match(/id="room">([\s\S]*?)<\/script>/)[1], bytes.toString());
assert.equal(page.match(/fingerprint="([a-f0-9]+)"/)[1], createHash("sha256").update(bytes).digest("hex"));
assert.doesNotMatch(page, /<(?:link|img|iframe|script)\b[^>]*(?:src|href)=|https?:\/\//i);

const plan = readBytes(bytes);
const paths = JSON.parse(page.match(/id="trails">([\s\S]*?)<\/script>/)[1]);
const endpoints = [["A2 E1","A2 E4"],["E4 E1","E1 E4"],["E4 E1","F3 D2"],["E4 E1","F3 E2"]];
assert.deepEqual(Array.from(plan.goals, cellName), ["E1", "E4", "F3"]);
assert.equal(paths.length, endpoints.length);
for (const [i, pair] of paths.entries()) {
  assert.equal(pair.length, 2);
  for (const [j, route] of pair.entries()) {
    const cells = route.split(" ");
    assert.equal(cells[0] + " " + cells.at(-1), endpoints[i][j]);
    for (let k = 1; k < cells.length; ++k) {
      const [from, to] = [cells[k - 1], cells[k]].sort();
      const edge = plan.edges.find(e => cellName(e.a) === from && cellName(e.b) === to);
      assert.ok(edge && edge.kind !== "wall", route);
      if (cells[0] === "F3") assert.notEqual(edge.kind, "hole", route);
    }
  }
}
const [out, back] = paths[1].map(route => route.split(" ").slice(1, -1));
assert.equal(out.length, back.length);
assert.equal(out.filter(cell => back.includes(cell)).length, 0);
console.log("Twin Turns: host drawing, eight paths and disjoint return route checked.");
