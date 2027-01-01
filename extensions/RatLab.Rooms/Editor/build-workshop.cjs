"use strict";
// Node.js 20+。只创建指定的新目录。示例、Tiled 输入和模板都相对本文件定位。
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const read = file => fs.readFileSync(path.join(__dirname, file));
const template = file => read("Workshop/" + file).toString("utf8").replace(/\r\n/g, "\n");
const editor = read("room-editor.html");
const model = editor.toString("utf8").match(/<script id="model">([\s\S]*?)<\/script>/)[1];
const {W,H,nest,copy,examples,readBytes,readTmj,parseRoom,inspect,walk,doorName,cellName} =
  vm.runInNewContext(model+"\n({W,H,nest,copy,examples,readBytes,readTmj,parseRoom,inspect,walk,doorName,cellName})",
    {TextDecoder,TextEncoder});

// 起始页的两种语言写在一起。[[中文 || English]] 展开成两段，由页头的单选钮决定显示哪一段，和职业速查页相同。
// 缺一半、写反或漏在外面的中文都会让生成失败。练习房快捷方式的文件名是中文，英文说明照写。
const han = /[\u4e00-\u9fff]/, shortcut = "进入练习房";
const pairs = /\[\[([\s\S]*?)\]\]/g;
function bilingual(page) {
  // 标题和读屏标签放不下标签，直接写成「中文 / English」。链接里的中文是文件名。
  const loose = page.replace(pairs,"").replace(/<style>[\s\S]*?<\/style>|<!--[\s\S]*?-->|^\/\/.*$/gm,"").replace(">中文</label>","")
    .replace(/class="zh"[^>]*>[^<]*/g,"").split(/[<>"]/).filter(part => han.test(part) && !/ \/ .*[A-Za-z]{3}/.test(part));
  assert.deepEqual(loose,[],"起始页有只写了中文的地方");
  return page.replace(pairs,(_,body) => {
    const [zh,en,...rest] = body.split("||").map(half => half.trim());
    assert.ok(zh && en && !rest.length && han.test(zh) && !han.test(en.replaceAll(shortcut,"")),"起始页这句要写全中英两半 "+body.trim());
    return `<span class="zh" lang="zh-CN">${zh}</span><span class="en" lang="en">${en}</span>`;
  });
}

// 两页共用一个小图。坐标、房区和通道来自编辑器已校验的模型。
const colors = ["#d3e9d7","#ffe4c7","#e0e7fa","#f8e8b8","#eadff5","#c8e7ef","#f9d7d8","#e0e8be"];
const ink = "#173e3b", paper = "#fffef9";
const shape = {
  open:'<path d="M-27 0H27" stroke="#85958d" stroke-width=".8" stroke-dasharray="2 3"/>',
  wall:'<path d="M-28 0H28"/>',
  door:'<path d="M-28 0H-13M13 0H28M-13 -4V4M13 -4V4"/>',
  hole:'<path d="M-28 0H-7M7 0H28"/>'
};
const xy = i => [49+54*(i%W),49+54*Math.floor(i/W)];
const text = (x,y,name,attributes="") => `<text x="${x}" y="${y}" text-anchor="middle" ${attributes}>${name}</text>`;
const circle = (x,y,r,color) => `<circle cx="${x}" cy="${y}" r="${r}" fill="${color}" stroke="${paper}" stroke-width="1.5"/>`;
function track(route, color, dashed=false) {
  const points = route.map(i => xy(i).join(",")).join(" ");
  return [paper,color].map((stroke,i) => `<polyline fill="none" points="${points}" stroke="${stroke}" stroke-width="${i?4:7}" ${dashed?'stroke-dasharray="6 5"':""}/>`).join("");
}
function board(g, tracks, guard=null) {
  const card = !guard;
  const cells = [], walls = [], marks = [];
  g.rooms.forEach((room,i) => {
    const [x,y] = xy(i);
    cells.push(`<rect x="${x-27}" y="${y-27}" width="54" height="54" fill="${colors[room]}"/>`);
    if (i<W) cells.push(text(x,15,cellName(i)[0]));
    if (i%W===0) cells.push(text(9,y+5,cellName(i)[1]));
    if (card && [1,14,10,19].includes(i))
      marks.push(`<path d="M${x+15} ${y-21}l5 5-5 5-5-5z" fill="#f9cf62" stroke="#6d5416"/>`);
  });
  for (const edge of g.edges) {
    const {a,b,kind} = edge;
    const [x,y] = xy(a), vertical = b===a+1;
    const at = `translate(${vertical?x+27:x} ${vertical?y:y+27}) rotate(${vertical?90:0})`;
    walls.push(`<g transform="${at}">${shape[kind]}</g>`);
    if (kind==="hole") marks.push(`<circle transform="${at}" r="6" fill="#bdffcc" stroke="#007462" stroke-width="3"/>`);
    if (edge===guard) marks.push(`<g class="after" transform="${at}">${circle(0,0,10.5,"#b93923")}<path d="M-4 -4L4 4M4 -4L-4 4" stroke="white" stroke-width="3"/></g>`);
  }
  [nest,...g.goals].forEach((i,j) => {
    const [x,y] = xy(i);
    if (card) {
      marks.push(`<rect x="${x-21}" y="${y-14}" width="42" height="28" rx="5" fill="${ink}"/>`,
        text(x,y-3,cellName(i),'font-size="8" fill="#d4d9bd"'),
        text(x,y+8,"",`id="station${j}" font-size="9" fill="white"`));
    } else marks.push(circle(x,y,15,ink),text(x,y+5,"窝铃水笼"[j],'class="zh" fill="white"'),
      text(x,y+4,["Nest","Bell","Sink","Cage"][j],'class="en" font-size="10.5" fill="white"'));
  });
  return `<g fill="${ink}" font-size="13">${cells.join("")}</g>
    <g fill="none" stroke="${ink}" stroke-width="4.5">${walls.join("")}<rect x="22" y="22" width="${W*54}" height="${H*54}"/></g>
    ${tracks}${marks.join("")}`;
}

function preview(key,blurb,g,external) {
  const {from,door} = examples.get(key), [zh,en] = copy["map."+key];
  const info = inspect(g);
  const edge = info.trials.find(t => doorName(t.edge)===door)?.edge;
  assert.ok(edge, key+" 的试守门不存在");
  const source = from===3 ? nest : g.goals[from], target = g.goals[0];
  const routes = [null,edge].map(held => walk(g,false,held,source).paths[target]);
  const paths = routes.map((p,i) => `<g class="${i?"after":"before"}">${track(p,"#146448")}</g>`).join("");
  const desc = routes.map(p => p.map(cellName).join(" "));
  const step = p => `[[${p.length-1} 步 || ${p.length-1} moves]]`;
  const count = info.holes+" rat hole"+(info.holes===1?"":"s");
  return `<article id="${key}">
    <div class="summary"><div><h3>[[${zh} || ${en}]]</h3><small>${key}</small></div>
      <span class="tag">[[${external?"外置":"内置"} · ${info.trials.length} 门 · ${info.holes} 洞 || ${external?"Host drawing":"Built in"} · ${info.trials.length} doors · ${count}]]</span></div>
    <p>${blurb}</p>
    <label class="switch"><input type="checkbox" aria-label="守住 / Guard ${door}"><span>[[守住 || Guard]] ${door.replace("-","–")}</span>
      <b>${cellName(source)} → ${cellName(target)}　<span class="before">${step(routes[0])}</span><span class="after">${step(routes[1])}</span></b></label>
    <div class="board"><svg role="img" viewBox="0 0 354 246" xmlns="http://www.w3.org/2000/svg">
      <title>${zh} / ${en} · 无人守门 / No guard ${desc[0]} · 守住 / Guard ${door} ${desc[1]}</title>${board(g,paths,edge)}</svg></div>
    <div class="links"><a class="btn" href="room-editor.html#${key}/guard">[[试守这张图 || Test this map]]</a>
      <a href="room-editor.html#${key}">[[编辑 || Edit]]</a><a href="Layouts/${key}.room" download>[[原图 || Original]]</a><a href="Tiled/${key}.tmj" download>Tiled</a></div>
  </article>`;
}

// 双闸路线卡讲解每组特定走法。用原模型逐步验证所有标注和最短路，包括厨师不能穿洞的绕行。
function twinCard(g) {
  const routes = [
    ["A2 B2 C2 D2 E2 E1","A2 A1 B1 C1 D1 E1"],
    ["A2 B2 C2 C3 D3 E3 E4","A2 A3 A4 B4 C4 D4 E4"],
    ["E1 E2 E3 E4","E1 F1 F2 F3 F4 E4"],
    ["A2 B2 C2 D2 E2 F2 F3","A2 A3 B3 C3 D3 E3 F3"]
  ].map(pair => pair.map(p => p.split(" ")));
  const [bell,valve,cage] = g.goals;
  const labels = g.rooms.map((_,i) => cellName(i));
  const groups = routes.map((pair,i) => {
    const lines = pair.map((names,j) => {
      const cells = names.map(n => labels.indexOf(n));
      const start = i===2 ? bell : nest, end = [bell,valve,valve,cage][i], chef = i===2 && j===1;
      assert.ok(cells[0]===start && cells.at(-1)===end && walk(g,chef,null,start).paths[end].length===cells.length);
      cells.slice(1).forEach((b,k) => {
        const a = cells[k], edge = g.edges.find(e => e.a===Math.min(a,b) && e.b===Math.max(a,b));
        assert.ok(edge && edge.kind!=="wall" && !(chef && edge.kind==="hole"), "双闸路线与地图不符");
      });
      return track(cells,j?"#245995":"#af381d",j===1);
    });
    return `<g id="pair${i}">${lines.join("")}</g>`;
  });
  const svg = `<svg id="board" role="img" viewBox="0 0 354 246" xmlns="http://www.w3.org/2000/svg">${board(g,groups.join(""))}</svg>`;
  const page = template("twin.html.in");
  assert.ok(page.includes("<!-- board -->") && page.includes("/* paths */"), "双闸模板缺少插图或路线标记");
  return page.replace("<!-- board -->",svg).replace("/* paths */",JSON.stringify(routes));
}

const entrance = "00-从这里开始 Start here.html";
function build(destination) {
  const files = new Map([["room-editor.html",editor],["Tiled/README.md",read("Tiled/README.md")]]);
  for (const [file,src] of [["开始与试图.txt","start.txt"],["Start here.txt","start.en.txt"],
      ["Tiled/编辑说明.txt","tiled.txt"],["Tiled/Editing guide.txt","tiled.en.txt"]])
    files.set(file,"\uFEFF"+template(src).replaceAll("\n","\r\n"));
  const seen = new Set();
  const start = template("start.html.in").replace(/<!-- preview (\w+) \| (.+?) -->/g, (_,key,note) => {
    assert.ok(examples.has(key) && !seen.has(key), "未知或重复样例 "+key);
    seen.add(key);
    const external = fs.existsSync(path.join(__dirname,"Samples",key+".room"));
    assert.notEqual(external,fs.existsSync(path.join(__dirname,"../Layouts",key+".room")),key+" 需要且只允许一份源图");
    const room = read((external?"Samples/":"../Layouts/")+key+".room");
    const tmj = read("Tiled/"+key+".tmj");
    const g = readBytes(room);
    assert.deepEqual(g,readTmj(tmj),key+" 的 Tiled 原图与 .room 不一致");
    assert.deepEqual(g,parseRoom(examples.get(key).data),key+" 的内嵌样例与 .room 不一致");
    files.set("Layouts/"+key+".room",room);
    files.set("Tiled/"+key+".tmj",tmj);
    if (key==="TwinLocks") files.set("TwinLocks.html",twinCard(g));
    return preview(key,note,g,external);
  });
  files.set(entrance,bilingual(start));
  assert.equal(seen.size,examples.size);
  assert.equal(files.size,18);
  // 先完成所有读取和验证。目标目录必须由本次调用新建，遇到已有路径或同名文件就停止。
  fs.mkdirSync(path.dirname(destination),{recursive:true});
  fs.mkdirSync(destination);
  for (const dir of ["Layouts","Tiled"]) fs.mkdirSync(path.join(destination,dir));
  for (const [file,data] of files) fs.writeFileSync(path.join(destination,file),data,{flag:"wx"});
  console.log("已生成 "+files.size+" 个文件。入口为 "+path.join(destination,entrance));
}

try {
  const arg = process.argv[2];
  if (process.argv.length!==3 || !arg?.trim() || arg.startsWith("-"))
    throw new Error("用法为 node build-workshop.cjs <新的输出目录>");
  build(path.resolve(arg));
} catch (error) {
  console.error(error.code==="EEXIST" ? "目标已存在，请指定新目录。已有内容未覆盖。" : error.message);
  process.exitCode = 1;
}
