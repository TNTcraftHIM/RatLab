// Run with node guide/test_score.cjs. No packages, browser or game required.
const assert = require("node:assert/strict");
const { test } = require("node:test");
const fs = require("node:fs");
const path = require("node:path");
const Budget = require("./score.js");
const model = require("./data/effects.json");
const roles = require("./data/abilities.json");
const actor = id => roles.find(role => role.id === id);
const find = id => roles.flatMap(role => role.moves).find(move => move.id === id);
const points = (id, rules = model) => {
  const move = find(id);
  return move.cases.map(branch => Budget.score(rules, move, branch).value);
};

test("the built offline page runs exactly the tested calculation and source data", () => {
  const html = fs.readFileSync(path.join(__dirname,"../.artifacts/guide/RatLab-Balance.html"), "utf8");
  const core = fs.readFileSync(path.join(__dirname, "score.js"), "utf8");
  const scripts = [...html.matchAll(/<script>([\s\S]*?)<\/script>/g)].map(m => m[1].trim());
  assert.equal(scripts.length, 2);
  assert.equal(scripts[0], core.trim());
  for (const js of scripts) new Function(js);
  for (const [name, data] of Object.entries({catalogue:roles, model})) {
    const assignment = scripts[1].split("\n").find(l=>l.startsWith("const "+name+" = "));
    assert.deepEqual(JSON.parse(assignment.slice(assignment.indexOf("=")+1,-1)),data);
  }
});

test("printed roles and guide settings cover current jobs, tools, tasks and host options", () => {
  const built = name => fs.readFileSync(path.join(__dirname, "../.artifacts/guide/RatLab-" + name + ".html"), "utf8");
  const card = built("Card"), html = built("Guide");
  assert.match(card, /@page\s*\{\s*size:\s*A4/);
  for (const role of roles) assert.ok(card.includes(role.name), role.id);
  const chefs = card.split('<section class="chefs">')[1].split('<h2 class="common">')[0];
  const names = [...chefs.matchAll(/<h3>([^<]+)<\/h3>/g)].map(m => m[1]);
  assert.deepEqual(names.sort(), roles.filter(r => r.kind === "style").map(r => r.name).sort());
  for (const [name, page] of Object.entries({Guide:html, Card:card})) {
    const text = page.replace(/<[^>]+>/g, "");
    for (const phrase of [
      "384 套", "扩展任务池", "让两台微波炉同时运转", "堵住男女厕马桶", "各丢 4 团纸", "让两扇厨房门留缝 8 秒",
      "名额预告", "地图玩法", "原餐厅", "餐厅捷径", "拼房挑战", "原房重组", "四选一", "2–4 人", "随机只抽 A–E，F 需手选",
      "拼房地图", "随机生成", "码头", "双闸回廊", "折返廊", "房主自带图", "BepInEx/config/RatLab/Layouts/Practice.room",
      "客机无需复制地图", "需关闭进阶对抗", "只加通路，服务铃",
      "任务锁定", "30 秒", "强化鼠夹", "41 项技能参数", "共 44 项参数", "厨师通用", "地图与任务",
      "技能鼠上限", "同一具身体只能吃一次", "补纸无累计上限",
      "房主另有 3 项设置", "击退厨师最多 3.5 米", "撞墙即停", "两只都晕 3.5 秒",
      "被抱时按一次 F 挣脱", "按住 E 1 秒", "15 秒冲刺免耗", "拉扯满 20 次", "击晕厨师 1 秒", "药瓶只让鼠中毒，不会击晕", "默认追猎 20 秒", "默认最多 45%", "左下角显示实际关押数和加耗原因",
      "锁定开始时收到通知", "任务交互行显示剩余时间",
      "飞鼠", "萨满", "35 点", "前后移动短暂变慢", "不会自动回正", "食物不会触发鼠夹",
      "实点表示预计接触点", "细圈表示判定范围", "撞墙不溅射",
      "回声者", "敲锅听声", "守望者", "稻草人", "被抱时连按 F 拉扯厨师", "每次花 5 点",
      "至少间隔 0.2 秒", "0.28 秒内冲出最多 2 米", "1.05 米", "连续看见同一只自由鼠 0.6 秒", "报警前等待", "读条 0.8 秒",
      "落地后可立即手动抓鼠，提前按无效",
      "体验版", "内鬼死亡且尚未复活", "先复活就保留身份", "复活为普通鼠", "新人继承报点剩余冷却",
      "固定报点", "加速 25%",
      "每 10% 饱食度缩短 1 秒报点冷却", "满腹也算，不预存", "目标名字和固定标记", "报空有提示", "饱食度始终全满", "按 Y 拿三角奶酪",
      "张开的原版鼠夹", "半透明预览", "触发后鼠夹留在地上", "连续走动 0.4 秒会短促痛叫",
      "每声至少间隔 2 秒，停下就安静", "走满 12 米", "1 秒处理夹伤",
      "预警 1.8 秒", "首声命中后 6 秒内", "第二声预警 0.4 秒", "定身 0.6 秒", "本轮冷却延长 5 秒",
      "投掷无冷却", "枪和食物", "最多三选一", "空手按左 Shift 或 RT 与内鬼换位一次", "隔墙看见内鬼 3 秒",
      "共 8 团", "换门重计", "自动显示 8 秒，无需确认", "两声定位铃", "三声定位铃", "不额外震动", "仅完全隐身时隐藏脚步和心跳音乐", "1.2 秒渐隐", "1.8 秒显形", "完全显形后冷却 8 秒", "对准笼身或笼门，看到「搬空笼」提示后按住", "渐隐和渐显时移动倍率为 20%，完全隐身时为 130%"
    ]) assert.ok(text.includes(phrase), name + " missing " + phrase);
    for (const pattern of [
      /应用本版平衡」只重置(?:指定)? 8 项/, /机器人厨师[^。]*。[^。]*10 秒/,
      /按住左 Shift 或(?:手柄)? RT 瞄准，松开投出/
    ]) assert.ok(pattern.test(text), name + " missing " + pattern);
    const stale = page.match(/__(?:VERSION|SLOTS|HOST_MAP)__|弧线预警|看到弧线就横移|预警后中断或投空|追逐参数|侦察与支援参数|厨师参数|冲锋与追猎参数/);
    assert.ok(!stale, name + " stale text " + stale?.[0]);
    assert.doesNotMatch(text, /自选地图和进阶对抗互斥|自选地图不使用进阶职业|全员装地图扩展，关进阶对抗/);
  }
  assert.ok(html.includes("<code>BepInEx/config/RatLab/Layouts/Practice.room</code>"));
  assert.ok(html.includes("拼房挑战和原房重组需关闭进阶对抗"));
  assert.ok(html.includes("捷径只加通路，服务铃、任务和法阵按进阶设置"));
  assert.ok(html.includes("进阶对抗搭配餐厅捷径时照常分配职业"));
  for (const key of ["Scarecrow", "WatchTenths", "ThrowStunTenths", "ShoveTenths", "StrongCd", "StrongCost", "StrongTugs", "PullCost", "HuntSeconds", "HuntSpeed", "HuntPressure", "Traps", "Puzzles", "ExpandedGoals"])
    assert.ok(html.includes("<code>" + key + "</code>"), key);
  for (const key of ["冲锋耗能 35 点（10–100）", "拉扯耗能 5 点（1–20）", "模组 → 玩法 → 职业", "恢复本页默认",
    "「厨师流派 → 守望者」调整「报警前等待」", "默认 0.6 秒，可调 0.2–2 秒，每次调整 0.1 秒",
    "报警前等待 0.6 秒（0.2–2 秒），默认填 6（2–20）", "投掷击晕 3.5 秒（1–6 秒），默认填 35（10–60）",
    "击退厨师 3.5 米（0.5–5 米），默认填 35（5–50）", "追猎时长 20 秒", "每只笼鼠加耗 15%",
    "快躲开，稻草人要报警了！", "视距 10 米", "垂直视角 75°", "16∶9"])
    assert.ok(html.includes(key), key);
});

test("the offline menu finder resolves role, option and key without an external lookup", () => {
  const html = fs.readFileSync(path.join(__dirname, "../.artifacts/guide/RatLab-Guide.html"), "utf8");
  const {settings} = JSON.parse(html.match(/<script id="records"[^>]*>([\s\S]*?)<\/script>/)[1]);
  const source = html.slice(html.indexOf("function findSettings()"), html.indexOf("function updateTugEstimate()"));
  const fields = {settingQuery:{value:""}, settingPaths:{}};
  for (const id of Object.keys(fields)) assert.ok(html.includes('id="' + id + '"'));
  new Function("$", "settings", source)(id => fields[id], settings);
  const search = term => {
    fields.settingQuery.value = term;
    fields.settingQuery.oninput();
    return fields.settingPaths.textContent;
  };
  assert.equal(search("大力士").split("\n").length, 6);
  assert.match(search("强度不存在"), /没有匹配项/);
  assert.match(search("  strongtugs "), /房间规则 → 进阶对抗 → 老鼠职业 → 大力士 → 挣脱所需拉扯（次）/);
  assert.match(search("报警前等待"), /厨师流派 → 守望者 → 报警前等待（秒）.*WatchTenths/);
  assert.match(search("投掷手 击晕"), /厨师流派 → 投掷手 → 投掷击晕（秒）.*ThrowStunTenths/);
  assert.match(search("牧羊人"), /详情仅有说明/);
  assert.match(search("技能鼠上限"), /关闭全员职业后显示/);
  for (const [term, title, key] of [
    ["人数", "总人数", "[Room] Players"],
    ["逆风救援", "逆风开笼", "[Cage] Rescue"],
    ["数独", "数独开笼", "[Cage] Sudoku"]
  ]) {
    const path = "房间规则 → 房间与救援 → " + title + "　·　" + key;
    for (const word of [term, title, key]) assert.equal(search(word), path);
  }
  assert.equal(search("房间与救援").split("\n").length, 3);
  for (const [group, keys] of [
    ["随机任务点", {ShuffleWalls:"警报器和接线盒", ShuffleEquipment:"咖啡机、电视和酒瓶", ShuffleSafe:"保险箱和密码纸"}],
    ["扩展任务池", {GoalOvens:"两台微波炉同时运转", GoalToilets:"堵住男女厕马桶", GoalDoors:"厨房门留缝"}]
  ]) {
    for (const [key, label] of Object.entries(keys)) {
      const expected = "房间规则 → 进阶对抗 → 地图与任务 → " + group + " → " + label + "　·　[Match] " + key;
      assert.equal(search(key), expected);
      assert.equal(search(label), expected);
    }
  }
  assert.match(search("鼠道厨房"), /地图玩法 → 地图模式 → 原房重组 → 房间布局.*6 鼠道厨房.*Layout/);
  assert.match(search("捷径房间"), /地图玩法 → 地图模式 → 餐厅捷径 → 捷径房间.*Room/);
  for (const term of ["拼房地图", "码头", "双闸回廊", "折返廊", "drawing", "房主自带图", "手绘图",
    "Practice.room", "RatLab\\Layouts\\Practice.room"]) {
    assert.equal(search(term), "房间规则 → 地图玩法 → 地图模式 → 拼房挑战 → 拼房地图 · 0 随机生成 · 1 码头 · 2 双闸回廊 · 3 折返廊 · 4 房主自带图 · BepInEx/config/RatLab/Layouts/Practice.room　·　[Match] Drawing");
  }
  assert.equal(search("  "), "");
});

test("the offline tug estimate checks the full host range and allows exactly the power cap", () => {
  const html = fs.readFileSync(path.join(__dirname, "../.artifacts/guide/RatLab-Guide.html"), "utf8");
  const source = html.slice(html.indexOf("function updateTugEstimate()"), html.indexOf("const jobs = ideas.filter"));
  const cap = Number(html.match(/id="tugEstimate" data-cap="(\d+)"/)[1]);
  const fields = {tugResult:{}, tugEstimate:{dataset:{cap}}};
  for (const id of ["pullCost", "strongTugs"]) {
    const tag = html.match(new RegExp('<input id="' + id + '"[^>]*>'))[0];
    const [min, max, valueAsNumber] = ["min", "max", "value"].map(key =>
      Number(tag.match(new RegExp(key + '="(\\d+)"'))[1]));
    fields[id] = {min, max, valueAsNumber, validity:{valid:true}};
  }
  const {pullCost, strongTugs, tugEstimate, tugResult} = fields;
  assert.deepEqual([cap,pullCost.min,pullCost.max,strongTugs.min,strongTugs.max], [100,1,20,1,30]);
  new Function("$", source)(id => fields[id]);
  assert.match(tugResult.textContent, /共需 100 点力量.*还剩 0 点/);
  for (let cost=pullCost.min; cost<=pullCost.max; cost++)
    for (let count=strongTugs.min; count<=strongTugs.max; count++) {
      pullCost.valueAsNumber=cost;
      strongTugs.valueAsNumber=count;
      tugEstimate.oninput();
      const msg = tugResult.textContent;
      assert.ok(msg.includes("共需 " + cost*count + " 点力量"));
      assert.equal(msg.includes("只能拉扯，不能挣脱"), count > Math.floor(cap/cost));
      if (cost*count>cap) assert.ok(msg.includes("最多拉 " + Math.floor(cap/cost) + " 次"));
      else assert.ok(msg.includes("还剩 " + (cap-cost*count) + " 点"));
    }
  pullCost.validity.valid=false;
  tugEstimate.oninput();
  assert.match(tugResult.textContent, /填写整数/);
});

test("the offline planner matches the full roster, solo bans, repeats and rotation", () => {
  const html = fs.readFileSync(path.join(__dirname, "../.artifacts/guide/RatLab-Guide.html"), "utf8");
  const {ideas, rows} = JSON.parse(html.match(/<script id="records"[^>]*>([\s\S]*?)<\/script>/)[1]);
  assert.ok(rows.some(r => r.group === "可拿物品" && r.id === "bowl"));
  const jobCount = ideas.filter(i => i.job).length;
  assert.match(html, new RegExp('id="slots"[^>]*min="0" max="' + jobCount + '" value="3"'));
  // Run the packaged draw functions without a DOM. A fixed stream keeps the roster sample reproducible.
  const source = html.slice(html.indexOf("const jobs = ideas.filter"), html.indexOf("function previewRotation("));
  let state = 14;
  const random = () => (state = (Math.imul(1664525, state) + 1013904223) >>> 0) / 2 ** 32;
  const run = new Function("ideas", "Math", source +
    "\nreturn {jobs, teams, drawJobs, skillPool, wildcard, repeatable, jobRange, stylePool, styleOffer, styleTiming};");
  const {jobs, teams, drawJobs, skillPool, wildcard, repeatable, jobRange, stylePool, styleOffer, styleTiming} =
    run(ideas, Object.assign(Object.create(Math), {random}));
  const ally = ideas.find(idea => idea.chefAlly);
  assert.equal(ally.name, "内鬼鼠");
  assert.ok(!jobs.includes(ally) && !skillPool([wildcard], 2).includes(ally));
  const shepherd = stylePool(2).find(s => s.name === "牧羊人");
  const bowler = stylePool(2).find(s => s.name === "投掷手");
  const listener = stylePool(2).find(s => s.name === "回声者");
  const cloak = stylePool(2).find(s => s.name === "隐行者");
  const hunter = stylePool(1).find(s => s.name === "追猎者");
  assert.equal(stylePool(2).length, 6);
  assert.deepEqual(stylePool(2).map(s => s.name).sort(), roles.filter(r => r.kind === "style").map(r => r.name).sort());
  assert.ok(hunter);
  for (const n of [1, 2, 10]) {
    const offer = styleOffer(n);
    assert.equal(offer.length, 3);
    assert.equal(new Set(offer).size, offer.length);
    assert.ok(offer.every(style => stylePool(n).includes(style)));
  }
  assert.ok(!stylePool(2).includes(ally));
  assert.deepEqual(stylePool(1), stylePool(2).filter(s => s !== shepherd));
  for (const [n, seconds] of [[7,30], [8,26], [11,26], [12,22]]) {
    assert.equal(styleTiming(shepherd, n), "同一时间限 1 只内鬼鼠，报点基础冷却 " + seconds + " 秒，换人不重置，吃完食物每 10% 饱食度减 1 秒");
    assert.match(styleTiming(bowler, n), /投掷无冷却/);
    assert.equal(styleTiming(listener, n), "首声冷却 " + seconds + " 秒，敲出第二声后共 " + (seconds+5) + " 秒");
    assert.match(styleTiming(cloak, n), /20%.*130%.*完全显形后冷却 8 秒/);
    assert.equal(styleTiming(hunter, n), "默认个人冷却 " + seconds + " 秒");
  }
  const mask = jobs.find(r => r.name === "傀儡师");
  assert.equal(jobs.length, 10);
  assert.deepEqual(teams.map(team => team.length), [4, 3, 3]);
  const strong = jobs.find(r => r.name === "大力士");
  assert.equal(strong.job.group, "先锋");
  assert.deepEqual(drawJobs(1, 1, false, [strong]), [strong]);
  assert.deepEqual(drawJobs(12, 0, true, [strong]), [strong]);
  assert.ok(skillPool([wildcard], 1).includes(strong));
  assert.ok(!skillPool([wildcard, strong], 2).includes(strong));
  assert.equal(mask.job.group, "先锋");
  assert.equal(drawJobs(2, 1, false, [mask])[0], mask);
  assert.deepEqual(drawJobs(1, 1, false, [mask]), []);
  assert.deepEqual(drawJobs(1, 0, true, [mask]), []);
  assert.deepEqual(drawJobs(12, 0, true, [mask]), [mask]);
  assert.deepEqual(drawJobs(jobCount, 0, false), []);
  assert.ok(!skillPool([wildcard], 1).includes(mask));
  assert.ok(skillPool([wildcard], 2).includes(mask));
  assert.deepEqual(skillPool(jobs, jobCount), repeatable);
  const manual = fs.readFileSync(path.join(__dirname, "../docs/roles.md"), "utf8");
  for (const [all, label] of [[false, "按名额分配，名额充足"], [true, "全员职业"]]) {
    const line = manual.split(/\r?\n/).find(row => row.startsWith("| " + label + " |"));
    const counts = line.split("|").slice(2, -1).map(Number);
    assert.equal(counts.length, jobs.length);
    for (let rats = 1; rats <= jobs.length; rats++) {
      const seen = new Set();
      for (let i = 0; i < 8192; i++) {
        const roster = drawJobs(rats, all ? 0 : jobCount, all);
        assert.equal(new Set(roster).size, rats);
        if (rats === 1) assert.ok(!roster[0].job.needsTeammate);
        seen.add(roster.map(r => r.name).sort().join(","));
      }
      assert.equal(seen.size, counts[rats - 1], label + " " + rats);
      for (const team of teams) for (const job of team) {
        const present = Array.from(seen, names => names.split(",").includes(job.name));
        const range = present.every(Boolean) ? "1" : present.some(Boolean) ? "0–1" : "0";
        assert.equal(jobRange(job, team.length, rats, rats, all), range, job.name + " " + rats);
      }
    }
  }
  for (let rats = jobCount; rats <= 31; rats++) {
    const roster = drawJobs(rats, 0, true);
    assert.equal(roster.length, rats);
    for (const team of teams) for (const job of team) {
      const count = roster.filter(r => r === job).length;
      assert.ok(jobRange(job, team.length, rats, rats, true).split("–").map(Number).includes(count));
      if (!job.job.repeatable) assert.equal(count, 1);
    }
  }
});

test("zero effect is zero even if used, a paid miss is not a rejected cast", () => {
  assert.deepEqual(points("shaman.thunder"), [8, 5, 0]);
  assert.equal(find("shaman.thunder").cases[2].used, true);
  assert.deepEqual(points("strongman.rush").slice(-2), [0, 0]);
  assert.deepEqual(find("strongman.rush").cases.slice(-2).map(c => c.used), [true, false]);
  assert.deepEqual(points("glider.glide"), [8, 6, 8, 6, 0]);
  assert.deepEqual(points("scout.scan"), [9, 7, 6, 0]);
});

test("the sentry's alarm is local and its return is optional, with a capped second result", () => {
  const id = "scarecrow.double", m = find(id);
  assert.deepEqual(points(id), [7, 7, 6, 5, 5, 4, 0]);
  assert.deepEqual(m.cases.map(c => Budget.profile(m, c).C), [1, 1, 0, 0, 1, 1, 1]);
  assert.deepEqual(Budget.score(model, m, m.cases[0]), {direct:8, primary:4, extra:2, value:7});
  const without = Budget.score(model, m, m.cases[0], "alarm");
  assert.equal(without.direct, 7);
  assert.equal(without.value, 7);
  const modified = structuredClone(model);
  modified.types.alarm.points = 2;
  assert.deepEqual(points(id, modified), [7, 7, 7, 5, 6, 4, 0]);
  assert.deepEqual(points("listen.ping", modified), points("listen.ping"));
});

test("a tug uses strength without sharing the charge timer or awarding an escape", () => {
  const r = structuredClone(actor("strongman")), [rush, tug] = r.moves;
  assert.deepEqual(points("strongman.tug"), [4, 0, 0]);
  assert.deepEqual(tug.cases.map(c => c.used), [true, true, false]);
  assert.equal(Budget.peak(model, r), 7);
  const changed = structuredClone(model);
  changed.types.free.points = 1;
  changed.types.shove.points = 1;
  assert.deepEqual(points("strongman.tug", changed), [4, 0, 0]);
  Budget.adjust(r, tug, "F", 0);
  assert.equal(rush.budget.F, 2);
  assert.equal(Budget.peak(model, r), 7);
  const [head, ...rows] = Budget.table(model, [r]);
  const forTug = rows.filter(row => row[head.indexOf("动作 ID")] === tug.id);
  assert.deepEqual(forTug.map(row => row[head.indexOf("局面分")]), [2, 0, 0]);
  assert.deepEqual(forTug.map(row => row[head.indexOf("角色上限")]), [7, 7, 7]);
  assert.deepEqual(forTug.map(row => row[head.indexOf("发动")]), ["是", "是", "否"]);
});

test("a second strike extends the initial timer even on a miss and both marks count once", () => {
  const id = "listen.ping", move = find(id);
  assert.deepEqual(points(id), [6, 5, 4, 0]);
  assert.deepEqual(move.cases.map(c => Budget.profile(move, c).C), [1, 0, 1, 0]);
  assert.deepEqual(Budget.score(model, move, move.cases[0]), {direct:4, primary:2, extra:2, value:6});
  const changed = structuredClone(model);
  changed.types.root.points = 1;
  assert.deepEqual(points(id, changed), [5, 5, 4, 0]);
  const [head, ...branches] = Budget.table(model, [actor("listen")]);
  assert.deepEqual(branches.map(row => row[head.indexOf("自身风险")]), [1, 0, 1, 0]);
  assert.deepEqual(branches.map(row => row[head.indexOf("发动")]), ["是", "是", "是", "是"]);
});

test("rush, active hunt and trap estimates and CSV use the edited prices", () => {
  for (const id of ["strongman.rush", "bowler.throw", "hunter.hunt"])
    assert.match(find(id).reason, /沿用原设计估值，实际影响待实测/);
  assert.deepEqual(points("strongman.rush"), [7, 7, 5, 4, 5, 0, 0]);
  assert.deepEqual(points("hunter.hunt"), [8, 8, 8, 8, 8, 8, 8, 6, 8, 6, 6, 0, 0]);
  assert.deepEqual(points("trap.set"), [7, 5, 5, 0, 0, 0]);
  const changed = structuredClone(model);
  changed.types.shove.points = 1;
  changed.types.trail.points = 4;
  changed.types.rearm.points = 5;
  assert.deepEqual(points("strongman.rush", changed), [6, 7, 5, 3, 5, 0, 0]);
  assert.deepEqual(points("hunter.hunt", changed), [10, 10, 10, 10, 10, 10, 10, 8, 8, 6, 6, 0, 0]);
  assert.deepEqual(points("trap.set", changed), [10, 8, 5, 0, 0, 0]);
  const sample = structuredClone(actor("strongman"));
  Budget.adjust(sample, sample.moves[0], "F", 0);
  const [keys, first] = Budget.table(changed, [sample]);
  assert.equal(first[keys.indexOf("局面分")], 4);
  assert.equal(first[keys.indexOf("角色上限")], 5);
  const [head, ...atoms] = Budget.atomTable(changed, [sample]);
  assert.equal(atoms.find(row => row[head.indexOf("类型 ID")] === "shove")[head.indexOf("组内基准点（仅首行）")], 1);
});

test("a teammate takes the grab, only a corpse prevents a live capture", () => {
  const id = "puppeteer.mask", move = find(id), [live, dead, released, rejected] = move.cases;
  assert.deepEqual(points(id), [7, 8, 3, 0]);
  assert.equal(released.used, true);
  assert.equal(rejected.used, false);
  assert.equal(Budget.score(model, move, live, "redirect").value, 3);
  assert.equal(Budget.score(model, move, dead, "shield").value, 3);
  assert.deepEqual(Budget.score(model, move, released), {direct:1, primary:1, extra:0, value:3});
  for (const c of [live, dead, released]) {
    const groups = Budget.breakdown(model, move, c);
    for (const key of ["risk", "pay", "process"]) {
      const row = groups.find(g => g.key === key);
      assert.equal(row.points, 0);
      assert.equal(row.included, false);
    }
  }
  const rules = structuredClone(model);
  rules.types.free.points = 1;
  assert.deepEqual(points(id, rules), points(id));
  rules.types.shield.points = 1;
  assert.deepEqual(points(id, rules), [7, 4, 3, 0]);
});

test("recruitment, the mole's report and bowling use separate outcome branches", () => {
  assert.deepEqual(points("shepherd.recruit"), [8, 0]);
  assert.deepEqual(points("mole.report"), [5, 0, 0]);
  assert.deepEqual(find("mole.report").cases.map(c => c.used), [true, true, false]);
  assert.deepEqual(points("bowler.throw"), [7, 5, 6, 6, 0, 0, 0]);
  assert.deepEqual(find("bowler.throw").cases.map(c => c.used), [true, true, true, true, true, false, false]);
  const rules = structuredClone(model);
  rules.types.point.points = 1;
  assert.deepEqual(points("mole.report", rules), [4, 0, 0]);
  assert.deepEqual(points("shepherd.recruit", rules), points("shepherd.recruit"));
  rules.types.poison.points = 2;
  assert.deepEqual(points("bowler.throw", rules), [7, 5, 4, 4, 0, 0, 0]);
});

test("a hidden chef gains movement only while moving, multiple concealed cues count once", () => {
  const move = find("cloak.hide"), [moving, c] = move.cases;
  assert.deepEqual(points("cloak.hide"), [8, 6, 0]);
  assert.deepEqual(Budget.score(model, move, moving), {direct:5, primary:3, extra:2, value:8});
  const original = Budget.score(model, move, c);
  assert.deepEqual(Budget.score(model, move, moving, "push"), original);
  assert.deepEqual(original, {direct: 3, primary: 3, extra: 0, value: 6});
  assert.equal(move.groups.conceal.length, 5);
  assert.ok(move.groups.tell.includes("scout_counter"));
  assert.ok(move.groups.pay.includes("start_cooldown"));
  assert.deepEqual(Budget.score(model, move, {...c, results:[...c.results, ...c.results]}), original);
  assert.equal(Budget.score(model, move, c, "conceal").value, 0);
});

test("shared prices affect all consumers and unrelated actions stay the same", () => {
  const rules = structuredClone(model);
  rules.types.free.points = 4;
  assert.deepEqual(points("shaman.thunder", rules),[7, 5, 0]);
  assert.deepEqual(points("fighter.escape", rules),[8,8,0]);
  assert.deepEqual(points("fighter.stamina", rules), points("fighter.stamina"));
  assert.deepEqual(points("magician.swap", rules), points("magician.swap"));
});

test("capped secondary effects are still visible, zero marginal change is possible", () => {
  const move = find("fighter.escape");
  const withSprint = Budget.score(model, move, move.cases[0]);
  const without = Budget.score(model, move, move.cases[1]);
  assert.deepEqual(withSprint, {direct:10,primary:5,extra:2,value:9});
  assert.equal(without.direct,7);
  assert.equal(withSprint.value,without.value);
  const group = Budget.breakdown(model, move, move.cases[0]);
  assert.equal(group.find(x=>x.key==="stamina").delta,0);
  assert.equal(group.find(x=>x.key==="disarm").ops.length,2);
  assert.equal(group.find(x=>x.key==="free").delta,2);
});

test("choosing one of several moves cannot add free power; a rotating seat has no fixed rating", () => {
  const ru = structuredClone(actor("fighter"));
  const [a,b] = ru.moves;
  assert.equal(Budget.peak(model,ru),9);
  assert.equal(Budget.peak(model,{moves:[a,a]}),7);
  assert.equal(Budget.peak(model,actor("wildcard")),null);
  assert.deepEqual(points("wildcard.rotate"),[0]);
  Budget.adjust(ru,a,"F",0);
  assert.equal(b.budget.F,0);
  assert.equal(Budget.peak(model,ru),8);
  Budget.adjust(ru,a,"A",1);
  assert.equal(b.budget.A,0);
  assert.throws(()=>Budget.adjust(ru,a,"P",1));
  assert.throws(()=>Budget.adjust(ru,a,"C",NaN));
});

test("the full price and condition grid agrees with a sorted reference, including each removal", t => {
  const rules = structuredClone(model);
  let inputs = 0, removals = 0;
  // Independent calculation: sort and cap the remainder, so tied maxima are handled explicitly.
  function reference(prices, offset) {
    const [primary = 0, ...rest] = [...prices].sort((x, y) => y - x);
    const other = rest.reduce((x, y) => x + y, 0);
    const extra = Math.min(model.extraLimit, other);
    const value = prices.length ? Math.max(0, primary + extra + offset) : 0;
    return {direct: primary + other, primary, extra, value};
  }

  for (const role of roles) for (const move of role.moves) {
    if (move.delegates) continue;
    for (const branch of move.cases) {
      const keys = branch.results;
      // Only vary prices that can affect this branch. No Cartesian product over unrelated jobs.
      for (let row = 0; row < 5 ** keys.length; row++) {
        const prices = keys.map((key, i) => 1 + Math.floor(row / 5 ** i) % 5);
        keys.forEach((key, i) => { rules.types[key].points = prices[i]; });
        for (let n = 0; n < 3 ** 4; n++) {
          const [A, F, R, C] = [1, 3, 9, 27].map(k => Math.floor(n / k) % 3);
          const action = {...move, budget: {A, F, R, C}};
          const offset = A + F + R - (branch.noRisk ? 0 : C);
          const score = Budget.score(rules, action, branch);
          assert.deepEqual(score, reference(prices, offset), move.id);
          inputs++;
          for (const [index, key] of keys.entries()) {
            const without = Budget.score(rules, action, branch, key);
            assert.deepEqual(without, reference(prices.filter((_, i) => i !== index), offset), move.id);
            assert.ok(without.value <= score.value && without.direct < score.direct);
            removals++;
          }
        }
      }
    }
  }
  assert.ok(inputs && removals);
  t.diagnostic(inputs + " inputs, " + removals + " single-result removals");
});

test("every branch exports its own operation, score, cost state and actor cap", () => {
  const [head,...table]=Budget.table(model,roles);
  const at=(row,key)=>row[head.indexOf(key)];
  let cursor=0;
  for(const r of roles)for(const m of r.moves)for(const c of m.cases){
    const row=table[cursor++];
    assert.equal(row.length,head.length);
    assert.equal(at(row,"局面分"),Budget.score(model,m,c).value);
    assert.equal(at(row,"动作 ID"),m.id);
    assert.equal(at(row,"发动"),c.used?"是":"否");
    assert.equal(at(row,"局面"),c.name);
    for(const op of m.atoms)assert.ok(at(row,"源码定位").includes(op.source));
  }
  assert.equal(cursor,table.length);
  const sample=structuredClone(actor("scout"));
  sample.name='逗号,引号"侦察';
  assert.ok(Budget.csv(Budget.table(model,[sample])).includes('"逗号,引号""侦察"'));
});

test("the atom ledger lists each source operation once and prices each group only once", () => {
  const [head,...table] = Budget.atomTable(model,roles);
  const at = (row,key) => row[head.indexOf(key)];
  const seen = new Set();
  let total = 0;
  for (const r of roles) for (const m of r.moves) {
    total += m.atoms.length;
    for (const [key,ops] of Object.entries(m.groups)) {
      const group = table.filter(row => at(row,"动作 ID") === m.id && at(row,"类型 ID") === key);
      assert.deepEqual(group.map(row => at(row,"操作")),ops);
      const prices = group.map(row => at(row,"组内基准点（仅首行）")).filter(v => v !== "");
      assert.deepEqual(prices,[model.types[key].points]);
      for (const row of group) {
        assert.equal(row.length,head.length);
        const atom = m.atoms.find(a => a.op === at(row,"操作"));
        assert.equal(at(row,"源码定位"),atom.source);
        assert.equal(at(row,"效果"),atom.effect);
        assert.equal(at(row,"计入的局面"),m.cases.filter(c=>c.results.includes(key)).map(c=>c.name).join(" / "));
        seen.add(m.id + "/" + atom.op);
      }
    }
  }
  assert.equal(seen.size,total);
  assert.equal(seen.size,table.length);
});

test("published action ceilings and worked examples use the current catalogue", () => {
  const guide = fs.readFileSync(path.join(__dirname,"../docs/roles.md"),"utf8");
  const rows = guide.split(/\r?\n/).filter(s => s.startsWith("| "))
    .map(s => s.split("|").slice(1,-1).map(cell => cell.trim()));
  const actions = rows.filter(row => /^`[a-z]+\.[a-z]+`$/.test(row[0]));
  assert.equal(actions.length, roles.flatMap(r => r.moves).length);
  assert.equal(new Set(actions.map(row => row[0])).size,actions.length);
  const samples = new Map();
  for (const r of roles) for (const m of r.moves) {
    const row = actions.find(row => row[0] === "`"+m.id+"`");
    assert.ok(row && row[2].split(" · ")[0] === r.name, m.id);
    assert.equal(row[1],r.kind === "style" ? "厨师流派" : r.kind === "tool" ? r.duty+"工具" : r.duty);
    assert.equal(row[3],String(Budget.peak(model,{moves:[m]}) ?? "随本轮"),m.id);
    for (const c of m.cases) {
      const {direct,primary,extra,value} = Budget.score(model,m,c);
      const {A,F,R,C} = Budget.profile(m,c);
      if (direct) samples.set(r.name+" · "+c.name,[String(direct),
        [primary,extra,A,F,R].join(" + ")+" − "+C+" = "+value]);
    }
  }
  const examples = rows.filter(row => row[0].includes(" · ") && row.length === 4);
  assert.ok(examples.length > 0);
  for (const row of examples) assert.deepEqual(row.slice(1,3),samples.get(row[0]),row[0]);
});
