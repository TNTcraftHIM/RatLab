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
const {W,H,nest,copy,sample,readBytes,readTmj,exportTmj,exportRoom,inspect,walk,doorName,cellName} =
  vm.runInNewContext(model+"\n({W,H,nest,copy,sample,readBytes,readTmj,exportTmj,exportRoom,inspect,walk,doorName,cellName})",
    {TextDecoder,TextEncoder});

// 起始页的两种语言写在一起。[[中文 || English]] 展开成两段，由页头的单选钮决定显示哪一段，和职业速查页相同。
// 缺一半、写反或漏在外面的中文都会让生成失败。
const han = /[\u4e00-\u9fff]/;
const pairs = /\[\[([\s\S]*?)\]\]/g;
function bilingual(page) {
  // 标题和读屏标签放不下标签，直接写成「中文 / English」。链接里的中文是文件名。
  const loose = page.replace(pairs,"").replace(/<style>[\s\S]*?<\/style>|<!--[\s\S]*?-->|^\/\/.*$/gm,"").replace(">中文</label>","")
    .replace(/class="zh"[^>]*>[^<]*/g,"").split(/[<>"]/).filter(part => han.test(part) && !/ \/ .*[A-Za-z]{3}/.test(part));
  assert.deepEqual(loose,[],"起始页有只写了中文的地方");
  return page.replace(pairs,(_,body) => {
    const [zh,en,...rest] = body.split("||").map(half => half.trim());
    assert.ok(zh && en && !rest.length && han.test(zh) && !han.test(en),"起始页这句要写全中英两半 "+body.trim());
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

function preview(key,blurb,g) {
  const door = "C1-D1", [zh,en] = copy["map."+key];
  const info = inspect(g);
  const edge = info.trials.find(t => doorName(t.edge)===door)?.edge;
  assert.ok(edge, key+" 的试守门不存在");
  const source = nest, target = g.goals[0];
  const routes = [null,edge].map(held => walk(g,false,held,source).paths[target]);
  const paths = routes.map((p,i) => `<g class="${i?"after":"before"}">${track(p,"#146448")}</g>`).join("");
  const desc = routes.map(p => p.map(cellName).join(" "));
  const step = p => `[[${p.length-1} 步 || ${p.length-1} moves]]`;
  const count = info.holes+" rat hole"+(info.holes===1?"":"s");
  return `<article id="${key}">
    <div class="summary"><div><h3>[[${zh} || ${en}]]</h3><small>${key}</small></div>
      <span class="tag">[[房主自带图 · ${info.trials.length} 门 · ${info.holes} 洞 || Host drawing · ${info.trials.length} doors · ${count}]]</span></div>
    <p>${blurb}</p>
    <label class="switch"><input type="checkbox" aria-label="守住 / Guard ${door}"><span>[[守住 || Guard]] ${door.replace("-","–")}</span>
      <b>${cellName(source)} → ${cellName(target)}　<span class="before">${step(routes[0])}</span><span class="after">${step(routes[1])}</span></b></label>
    <div class="board"><svg role="img" viewBox="0 0 354 246" xmlns="http://www.w3.org/2000/svg">
      <title>${zh} / ${en} · 无人守门 / No guard ${desc[0]} · 守住 / Guard ${door} ${desc[1]}</title>${board(g,paths,edge)}</svg></div>
    <div class="links"><a class="btn" href="room-editor.html#${key}/guard">[[试守这张图 || Test this map]]</a>
      <a href="room-editor.html#${key}">[[编辑 || Edit]]</a><a href="Layouts/Practice.room" download>[[原图 || Original]]</a><a href="Tiled/${key}.tmj" download>Tiled</a></div>
  </article>`;
}

// 路线卡从编辑器的寻路结果生成。厨师不能穿洞。
function routeCard(g) {
  const [bell,valve,cage] = g.goals;
  const guard = g.edges.find(edge => doorName(edge) === "C1-D1");
  const route = (from,to,chef = false,held = null) => walk(g,chef,held,from).paths[to];
  const pairs = [
    [route(nest,bell),route(nest,bell,false,guard)],
    [route(nest,valve),route(nest,valve,true)],
    [route(bell,valve),route(bell,valve,true)],
    [route(valve,cage,true),route(bell,cage,true)]
  ];
  assert.deepEqual(pairs.map(pair => pair.map(p => p.length - 1)), [[5,7],[5,5],[4,6],[3,3]]);
  const groups = pairs.map(([a,b],i) =>
    `<g id="pair${i}">${track(a,"#af381d")}${track(b,"#245995",true)}</g>`).join("");
  const svg = `<svg id="board" role="img" viewBox="0 0 354 246" xmlns="http://www.w3.org/2000/svg">${board(g,groups)}</svg>`;
  const page = template("cellar.html.in");
  assert.ok(page.includes("<!-- board -->") && page.includes("/* paths */"), "路线卡缺少插图或路线标记");
  const routes = pairs.map(pair => pair.map(p => p.map(cellName)));
  return page.replace("<!-- board -->",svg).replace("/* paths */",JSON.stringify(routes));
}

const entrance = "00-从这里开始 Start here.html";
function build(destination) {
  const files = new Map([["room-editor.html",editor],["Tiled/README.md",read("Tiled/README.md")]]);
  for (const [file,src] of [["开始与试图.txt","start.txt"],["Start here.txt","start.en.txt"],
      ["Tiled/编辑说明.txt","tiled.txt"],["Tiled/Editing guide.txt","tiled.en.txt"]])
    files.set(file,"\uFEFF"+template(src).replaceAll("\n","\r\n"));
  const room = read("../../../examples/CellarSplit/Practice.room");
  const g = readBytes(room);
  assert.equal(room.toString("utf8"),sample,"地窖双廊与编辑器中的原图不同");
  assert.equal(exportRoom(g),sample);
  const tmj = Buffer.from(exportTmj(g));
  assert.deepEqual(readTmj(tmj),g,"Tiled 往返改变了布局");
  files.set("Layouts/Practice.room",room);
  files.set("Tiled/CellarSplit.tmj",tmj);
  files.set("CellarSplit.html",routeCard(g));
  const start = template("start.html.in").replace(/<!-- preview CellarSplit \| (.+?) -->/, (_,note) =>
    preview("CellarSplit",note,g));
  assert.ok(start.includes('href="room-editor.html#CellarSplit/guard"'),"缺少地窖双廊预览");
  files.set(entrance,bilingual(start));
  assert.equal(files.size,10);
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
