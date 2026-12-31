// Verify Cellar Split against the shipping offline editor's parser and rule checks.
"use strict";
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const { createHash } = require("node:crypto");

const readUtf8 = file => fs.readFileSync(path.join(__dirname, file), "utf8").replaceAll("\r\n", "\n");
const editor = readUtf8("../../extensions/RatLab.Rooms/Editor/room-editor.html");
const model = editor.match(/<script id="model">([\s\S]*?)<\/script>/)[1];
const { readBytes, inspect, walk, cellName, doorName, exportRoom, examples } = vm.runInNewContext(
  model + "\n({readBytes,inspect,walk,cellName,doorName,exportRoom,examples})",
  { TextEncoder, TextDecoder }
);

const bytes = fs.readFileSync(path.join(__dirname, "Practice.room"));
assert.ok(bytes.length > 0 && bytes.length <= 1024, `Unexpected size: ${bytes.length}`);
assert.equal(bytes.includes(13), false, "Practice.room must use LF line endings only.");
assert.equal(bytes[bytes.length - 1], 10, "Practice.room must end with a single LF.");

const plan = readBytes(bytes);
const canonical = exportRoom(plan);
assert.equal(bytes.toString("utf8"), canonical, "Practice.room must match canonical editor export.");

const info = inspect(plan);
assert.equal(info.problem, "", `Rule violation: ${info.problem}`);
assert.ok(info.straight > 0 && info.corner > 0, "Both straight and corner rooms are required.");
assert.equal(info.rat.reached, 24, "Rat must reach all 24 cells from A2.");
assert.equal(info.chef.reached, 24, "Chef must reach all 24 cells from F3 without holes.");
assert.ok(info.holes >= 3, `Expected 3-4 strategic rat holes, got ${info.holes}.`);
assert.deepEqual(Array.from(plan.goals, cellName), ["E1", "D4", "F3"]);

// Verify Practice.room is topologically distinct from all existing layouts and editor samples.
const myTiling = canonical.split("\n").slice(1, 5).join("/");
const existing = [
  ["CageFork", readUtf8("../CageFork/Practice.room")],
  ["TwinTurns", readUtf8("../TwinTurns/Practice.room")],
  ...fs.readdirSync(path.join(__dirname, "../../extensions/RatLab.Rooms/Layouts"))
    .filter(name => name.endsWith(".room"))
    .sort()
    .map(name => [name, readUtf8(`../../extensions/RatLab.Rooms/Layouts/${name}`)]),
  ...Array.from(examples.entries(), ([name, entry]) => [name, entry.data])
];
for (const [name, text] of existing) {
  const other = readBytes(Buffer.from(text, "utf8"));
  const otherCanonical = exportRoom(other);
  const otherTiling = otherCanonical.split("\n").slice(1, 5).join("/");
  assert.notEqual(canonical, otherCanonical, `Practice.room duplicates ${name}.`);
  assert.notEqual(myTiling, otherTiling, `Practice.room shares room tiling with ${name}.`);
}

// Verify single-door guard immunity across every door on the map.
assert.equal(info.cuts.length, 0, "No single door may block multiple objectives.");
const doorEdges = plan.edges.filter(edge => edge.kind === "door");
assert.equal(doorEdges.length, 13);
for (const edge of doorEdges) {
  const after = walk(plan, false, edge);
  const reachableGoals = plan.goals.filter(goal => Boolean(after.paths[goal]));
  assert.ok(reachableGoals.length >= 2, `Guarding ${doorName(edge)} leaves too few objectives.`);
}

// Verify documented Rat and Chef routes step by step.
function verifyRoute(label, route, { chef = false, minHoles = 0 } = {}) {
  const cells = route.split(" ");
  let holesUsed = 0;
  for (let i = 1; i < cells.length; i++) {
    const a = cells[i - 1], b = cells[i];
    const edge = plan.edges.find(
      e => (cellName(e.a) === a && cellName(e.b) === b) || (cellName(e.b) === a && cellName(e.a) === b)
    );
    assert.ok(edge && edge.kind !== "wall", `${label}: blocked step ${a}-${b}`);
    if (chef) assert.notEqual(edge.kind, "hole", `${label}: chef route uses rat hole ${a}-${b}`);
    if (edge.kind === "hole") holesUsed++;
  }
  assert.ok(holesUsed >= minHoles, `${label}: expected >= ${minHoles} hole(s), got ${holesUsed}`);
  return cells;
}

const ratRoutes = {
  nestToValveSouth: verifyRoute("Nest->Valve (South)", "A2 A3 A4 B4 C4 D4"),
  nestToValveCenter: verifyRoute("Nest->Valve (Center)", "A2 B2 C2 D2 D3 D4", { minHoles: 2 }),
  nestToBellNorth: verifyRoute("Nest->Bell (North)", "A2 B2 C2 C1 D1 E1", { minHoles: 1 }),
  nestToBellCenter: verifyRoute("Nest->Bell (Center bypass)", "A2 B2 C2 D2 D3 E3 E2 E1", { minHoles: 3 }),
  nestToBellSouthMid: verifyRoute("Nest->Bell (South-Mid bypass)", "A2 A3 B3 C3 D3 E3 E2 E1", { minHoles: 2 }),
  valveToBellVault: verifyRoute("Valve->Bell (Vault express)", "D4 D3 E3 E2 E1", { minHoles: 1 }),
  bellToValveEast: verifyRoute("Bell->Valve (East cage dash)", "E1 F1 F2 F3 F4 E4 D4"),
  bellToValveWest: verifyRoute("Bell->Valve (West cellar loop)", "E1 D1 C1 C2 C3 B3 B4 C4 D4")
};

verifyRoute("Chef F3->E1", "F3 F2 F1 E1", { chef: true });
verifyRoute("Chef F3->D4 (Vault)", "F3 E3 D3 D4", { chef: true });
verifyRoute("Chef F3->D4 (South)", "F3 F4 E4 D4", { chef: true });
verifyRoute("Chef F3->A2 (South)", "F3 F4 E4 D4 C4 B4 A4 A3 A2", { chef: true });
verifyRoute("Chef F3->A2 (North)", "F3 F2 F1 E1 D1 C1 C2 C3 B3 B2 A2", { chef: true });

// Verify disjoint internal cells for alternate rat routes.
const inner = cells => cells.slice(1, -1);
const disjoint = (a, b) => inner(a).filter(cell => inner(b).includes(cell)).length === 0;
assert.equal(ratRoutes.nestToValveSouth.length, ratRoutes.nestToValveCenter.length);
assert.ok(disjoint(ratRoutes.nestToValveSouth, ratRoutes.nestToValveCenter), "Nest->Valve routes must be disjoint.");
assert.ok(disjoint(ratRoutes.nestToBellNorth, ratRoutes.nestToBellSouthMid), "Nest->Bell routes must be disjoint.");
assert.ok(disjoint(ratRoutes.valveToBellVault, ratRoutes.bellToValveEast), "Vault and East routes must be disjoint.");
assert.ok(disjoint(ratRoutes.valveToBellVault, ratRoutes.bellToValveWest), "Vault and West routes must be disjoint.");
assert.ok(disjoint(ratRoutes.bellToValveEast, ratRoutes.bellToValveWest), "East and West routes must be disjoint.");

// Verify Chef-first tactical detours at C1-D1 and D3-D4.
const edgeNamed = label => plan.edges.find(edge => doorName(edge) === label);
const c1d1 = edgeNamed("C1-D1");
const d3d4 = edgeNamed("D3-D4");
assert.equal(info.rat.paths[4].length - 1, 5);
assert.equal(walk(plan, false, c1d1).paths[4].length - 1, 7, "Guarding C1-D1 should add 2 steps to Nest->Bell.");
assert.equal(walk(plan, false, null, 21).paths[4].length - 1, 4);
assert.equal(walk(plan, false, d3d4, 21).paths[4].length - 1, 6, "Guarding D3-D4 should add 2 steps to Valve->Bell.");

const sha256 = createHash("sha256").update(bytes).digest("hex");
console.log(
  `Cellar Split OK: ${bytes.length} bytes, sha256=${sha256.slice(0, 12)}, ` +
  `${info.straight} straight / ${info.corner} corner, ${doorEdges.length} doors, ` +
  `${info.holes} holes, 0 guard cuts, all documented rat & chef routes verified.`
);
