"use strict";
// Node.js 20+。让编辑器照平常那样画出五张样例和双折，存成手册和示例页里的平面图。加 --check 只核对，不写文件。
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const html = fs.readFileSync(path.join(__dirname, "room-editor.html"), "utf8");
const [model, view] = [...html.matchAll(/<script id="\w+">([\s\S]*?)<\/script>/g)].map(m => m[1]);
const out = path.join(__dirname, "../../../docs/guide/maps");
// 这些图用于旧路线的离线回归，独立于公开编辑器的地窖双廊。
const twin = path.join(__dirname, "../../../examples/TwinTurns");
const fixtures = {
  Quayside:["码头","Quayside","../Layouts/Quayside.room"],
  TwinLocks:["双闸回廊","Twin Locks","../Layouts/TwinLocks.room"],
  Switchback:["折返廊","Switchback","../Layouts/Switchback.room"],
  ScreenedHatch:["传菜窗","Serving Hatch","Samples/ScreenedHatch.room"],
  SplitDining:["分席厅","Split Dining Room","Samples/SplitDining.room"],
  TwinTurns:["双折","Twin Turns",path.join(twin, "Practice.room")]
};
// 边距放得下编辑器画在框外的行列号。
const box = {left:40, top:42, right:18, bottom:18, width:600, height:400};

function mount(key, language) {
  const nodes = {};
  // 只取 #map 的内容，别的控件给一个什么都不做的替身。
  const node = () => ({children:[], style:{setProperty(){}}, setAttribute(){}, getAttribute(){}, click(){}, remove(){},
    appendChild(child) { this.children.push(child); }});
  const document = {getElementById:id => nodes[id] ??= node(), createElement:node, body:node(), documentElement:node(),
    querySelectorAll:() => [], addEventListener(){}};
  for (const id of ["bell","sink","targets"]) nodes[id] = Object.assign(node(), {children:[node(),node(),node()]});
  const file = fixtures[key][2];
  const room = fs.readFileSync(path.resolve(__dirname,file),"utf8");
  return vm.runInNewContext(model+"\n"+view+'\nload(parseRoom(room),["source.import"]); el("map").innerHTML',
    {document,room,TextEncoder,TextDecoder,navigator:{language},setTimeout(){}});
}

// 图片单独打开时读不到网页的颜色变量和图标，一起写进文件。
function standalone(map, name) {
  const color = Object.fromEntries([...html.matchAll(/^\s*--(\w+): (#[0-9a-f]{6});/gm)].map(m => [m[1],m[2]]));
  const icons = [...new Set([...map.matchAll(/href="#(\w+Icon)"/g)].map(m => m[1]))]
    .map(id => html.match(new RegExp(`<symbol id="${id}".*?</symbol>`))[0]).join("");
  const width = box.left + box.width + box.right, height = box.top + box.height + box.bottom;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="${-box.left} ${-box.top} ${width} ${height}" font-family="system-ui, sans-serif" font-weight="700" text-anchor="middle" dominant-baseline="central">
<title>${name}</title>
<rect x="${-box.left}" y="${-box.top}" width="${width}" height="${height}" rx="22" fill="var(--paper)"/>
<defs>${icons}</defs>${map}
</svg>
`.replace(/var\(--(\w+)\)/g, (_, key) => color[key]).replace(/^\s+/gm, "").replace(/\n{2,}/g, "\n");
}

const stale = [];
if (process.argv[2] !== "--check") fs.mkdirSync(out, {recursive:true});
for (const key of Object.keys(fixtures))
  for (const [language, suffix] of [["en",""],["zh-CN",".zh-CN"]]) {
    const file = key === "TwinTurns" ? path.join(twin, "plan" + suffix + ".svg") : path.join(out, key + suffix + ".svg");
    const svg = standalone(mount(key, language),fixtures[key][suffix ? 0 : 1]);
    if (process.argv[2] !== "--check") fs.writeFileSync(file, svg);
    else if (!fs.existsSync(file) || fs.readFileSync(file, "utf8") !== svg) stale.push(path.basename(file));
  }
if (stale.length) {
  console.error("平面图和编辑器对不上：" + stale.join("、") + "。运行 node extensions/RatLab.Rooms/Editor/draw-plans.cjs 重画。");
  process.exitCode = 1;
} else console.log("六张自制地图的平面图与编辑器一致。");
