// Run with node guide/test_score.cjs. No packages, browser or game required.
const assert = require("node:assert/strict");
const { test } = require("node:test");
const fs = require("node:fs");
const path = require("node:path");
const output = process.argv[2] === "--out" ? path.resolve(process.argv[3]) : path.join(__dirname, "../.artifacts/guide");
const built = name => fs.readFileSync(path.join(output, "RatLab-" + name + ".html"), "utf8");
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
  const html = built("Balance");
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

test("the guide covers current jobs, tools, tasks and host options", () => {
  const html = built("Guide");
  assert.match(html, /<code>MoveEmptyCage<\/code> 厨师可搬空笼默认[开关]/);
  const version = fs.readFileSync(path.join(__dirname, "../Directory.Build.props"), "utf8").match(/<Version>([^<]+)<\/Version>/)[1];
  assert.ok(html.includes(version));
  assert.ok(html.includes("RatLab-v" + version.replace(/^0\.0\./, "") + ".zip"));
  assert.doesNotMatch(html, /-Update\.zip|四插件包|[六6]\s*个?\s*(?:Rat Lab\s*)?插件/);
  for (const role of roles) assert.ok(html.includes(role.name), role.id);
  assert.ok(built("Balance").includes("四种支援与八种流派共 32 组"));
  assert.ok(built("Balance").includes("放逐者局记离场时长"));
  assert.ok(built("Balance").includes("不能推算胜率"));
  assert.ok(built("Balance").includes("把「桌间隔断」设为「不加隔断」"));
  const trial = built("Balance").split("五鼠对照")[1].split('<select id="support">')[0];
  assert.match(trial, /开启「全员职业」.*只开这五个职业/);
  assert.doesNotMatch(trial, /名额设|关闭全员职业/);
  const text = html.replace(/<[^>]+>/g, "");
  // Check the printed instructions separately from the embedded player cards.
  const printed = html.split("<script", 1)[0];
  const install = printed.split("<summary>安装与核对版本</summary>")[1].split("</details>")[0].replace(/<[^>]+>/g, "");
  assert.match(install, /更新前.*退出游戏.*BepInEx\/plugins\/.*子目录.*RatLab\.MapLoader\.dll.*移到游戏目录外/);
  assert.match(install, /同一批五个插件.*各有一份/);
  assert.ok(install.includes("F8 → 玩家") && install.includes("版本都应为 " + version));
  assert.match(install, /已报项一致.*只.*上报/);
  assert.match(printed, /鼠的目标移速为 3\.0 米\/秒.*从中央长桌下钻过.*两侧的桶和箱子/);
  for (const phrase of [
    "384 套", "扩展任务池", "让两台微波炉同时运转", "堵住男女厕马桶", "各丢 4 个厕纸团",
    "默认选中 7/7 项", "在抽纸架上抽 20 张", "回头点灯", "叼打火机点回刚才熄灭的蜡烛", "偷走戒指和预订牌", "两件同时在窝里才算完成",
    "厨师可破坏进度", "破坏进度", "机关会响一声", "默认开启「全员职业」，每只鼠都有职业", "全员职业默认开",
    "幽影", "被动", "静步 16%", "走路 44%", "毒饵警报", "每份只报一次", "拿取处的固定标记",
    "快速下药（Quick poisoning）", "全员同版且开启后，按住左键 0.8 秒下药。其他情况沿用原版的 3 秒", "只开警报，下药仍需 3 秒",
    "只开快速下药不会触发毒饵警报", "叹号下会写「鼠夹响了」", "鼠和杂物触发时提示相同",
    "长按任何互动时，读条越久越显眼", "取消或完成后按速度渐变",
    "酒瓶在吧台、厨房、餐厅长桌各 128 套", "固定设备时，酒瓶留在吧台",
    "名额预告", "F8 → 地图 → 餐厅布局", "原版餐厅", "保持原图", "单间扩建 → 扩建房间", "手选地图 → 地图",
    "Maps → Restaurant layout", "6 种整厅重排，共 15 种布局", "2～16 人，含 1 名真人厨师",
    "「本局」页", "职业对抗", "任务异化", "Task variants", "More tasks", "随机任务点", "随机电话号码", "每局重抽十位号码", "号码纸同步更新",
    "原办公室", "原储藏室", "按 Tab",
    "六种扩建", "扩建房不再复制微波炉和电脑", "厨房一台固定", "全场仍只有两台", "有一半机会移入扩建房", "随机只抽备货间、值班室、分拣间、转向备货间、转向值班室", "传菜间需手选",
    "7「每晚都不一样」（Different Every Night）",
    "每局从十种摆法里抽一种，包括开放厨房和打烊搬家。不会连续抽到同一种。",
    "11「随机大改」（Random overhaul）从下面六张手选图中抽一张。先排除上一局的图，剩下的机会相同。", "照常抽任务",
    "17「失重厅」（Gravity Hall）", "18「血月烛海」（Blood Moon）", "20「盗梦镜厅」（Mirror Hall）",
    "21「沉船餐厅」（Sinking Bistro）", "23「没画完的餐厅」（Unfinished Diner）",
    "原 16「开放厨房」（Open Kitchen）", "原 22「打烊搬家」（Closing Time）",
    "同一台电脑", "还没测过跨电脑 Steam 联机",
    "重排时隐藏并停用桌间隔断，保留开洞设置", "职业和任务数按房主设置", "长桌横摆时只在吧台和厨房放酒瓶，全开共 256 套",
    "地图 → 桌间隔断", "不加隔断", "靠厨房开洞", "靠窗开洞", "老鼠钻洞，厨师从两侧绕行", "可单开，也能叠加",
    "任务锁定", "30 秒", "鼠夹与受伤", "厨师通用", "八种流派，默认全选", "十一种鼠职，默认全选",
    "塔罗师", "Tarot Reader", "空手按 F 自抽", "笼内也能抽牌", "老鼠、内鬼和幽灵都能看牌，厨师看不到", "厨师仍会收到现场警报", "太阳", "月亮", "命运之轮", "高塔", "恋人", "愚者",
    "倒吊人", "死神", "天使随机复活一名已死队友，无人可救时补抽", "恶魔", "世界", "魔术师", "星星", "教皇",
    "老鼠 → 塔罗师", "默认初抽概率", "全部恢复自动",
    "世界、教皇、死神和天使各 2%，愚者 4%，太阳和月亮各 6%，命运之轮正位 12%、逆位 10%，高塔和恶魔各 3%，倒吊人 8%，魔术师 16%，恋人和星星各 12%", "没有搭档时补抽",
    "教皇在笼内外都能开门", "补抽不出愚者", "没有有效牌时不出牌，不扣冷却", "未出笼就被重抓不会叠加倍率",
    "赌徒", "Gambler", "脚下亮起半径 6 米的圈", "圈留在原地，鼠能趁亮跑出去", "圈灭时从仍在圈内的合格鼠中随机抽一只", "只有你和鼠进厨房", "按 WASD 移动会带着碗动",
    "左、中、右按厨师视角标注", "6 秒内走近按 E 揭碗", "揭对后自动放下碗", "松开 E，对准鼠，2 秒内再按 E 抓鼠", "抓住才能抱回餐厅，揭错或超时各自回原处",
    "露在外面的身体沾到就算", "隔着墙和柜子瞄不到", "准星偏一点点也算打中", "剩余的决斗冷却减半，召回冷却不变",
    "三次失误判负或超时，只有原放逐者能看到回场点", "标记固定 3 秒，不跟踪鼠，也不造成眩晕", "本次剩余冷却减半", "通关时原放逐者只收到回场提示，取消不提示",
    "放逐者", "跳缝和方向挑战各半", "方向挑战分记单和跟按", "第三次回场", "每次失误扣 20% 饱食度",
    "低头俯冲", "抬头或后拉升高", "按一下 C 或 L3 进入静步", "速度减半，没有脚步声",
    "开始约 27%，一半约 58%，读完 100%",
    "枪手", "Gunslinger", "必须持枪，空枪也行", "按住左 Shift 或 RT 瞄准，松开锁定目标", "0.25 秒后双方一起进场", "瞄准不显圈，仍能发起决斗", "10 秒内最多 4 发",
    "原版装弹时，持枪对准子弹，看到装填提示再按使用键（默认 E）",
    "空手按左 Shift 或 RT 召回手枪", "保留枪内普通子弹", "成功后才开始独立冷却，默认 90 秒，不影响决斗冷却",
    "笼内饥饿加速", "每条命单独累计", "只有厨师真正把你送进笼子才计次",
    "第 1 次为 2 倍，第 2 次为 4 倍，第 3 次起为 6 倍", "被抱或在笼外时正常消耗", "单独传送，或开门后自由走出", "死后复活，送笼次数清零。归位或生前借尸不清零",
    "借尸还魂", "首次死亡后，靠近另一只鼠的尸体按 F 还魂", "不能借自己的尸体", "先用法阵复活就失去这次机会，被天使救回也一样", "第二次死亡不能还魂",
    "饱食度归零后仍有 30 秒宽限", "内鬼也按同一规则消耗", "离体后隔墙也能看见剪影。紫色是原身，青绿色是可借的鼠尸",
    "可以带走昏迷的队友，不会解除眩晕，也不会治伤", "空手时手里拿 1 发，另 1 发落在脚边", "两发都落在脚边",
    "带着替身钻鼠洞、躲进碗里", "在碗里按 F 会自动出碗并解除伪装",
    "同款假碗", "假碗不能拿，离开真碗就消失", "披物时不能互动", "再按 F 把原物放在脚边", "被抓时厨师拿走原物",
    "第一人称下假身也会直立", "真身被抱、晕倒或死亡时，剩余假身一起消失",
    "不消耗原枪的子弹", "双方都不能用职业技能", "最后一发命中也算赢", "命中赢得 2 发普通子弹", "子弹全空或超时，厨师回场后眩晕 1.5 秒", "原枪掉在脚边，已装的子弹保留",
    "普通挣扎按一下填半条，按两下填满", "中央进度条显示还要按几下", "进度条被占用时，看左下角的提示", "补纸无累计上限",
    "按住不算连按", "提示还差几次", "2 秒内当前水平推力提高 35%", "主动解除不加速",
    "每次至少扣 3 秒。归位后剩余至少 4 秒就能立即再开", "回充等待默认 0 秒，归位后立即开始回充，每 3 秒补 1 秒",
    "最后一次收起 6 秒后开始回充，每 6 秒补 1 秒", "耗尽后等 15 秒可再开", "侦察回充等待", "回充中",
    "两次摇晃至少间隔 0.2 秒", "魔术师能换位时优先换位",
    "双方叼着的东西留在各自原地", "队友叼着的东西留在原地", "内鬼不动，也不掉物",
    "默认同一次被抱按满 8 次（4 组）就能挣脱", "松手、换位或重抓后重新计数", "不能预存挣脱次数",
    "默认追猎 20 秒", "默认最多 45%", "左下角显示实际关押数和加耗原因",
    "放出 5 只假身", "分身和加速默认各 3 秒", "冲刺加速度提高 35%", "警觉", "厨师背对你、视线受阻或完全隐身时不亮",
    "分析脚印", "没选中可重试", "不能隔墙选印", "每次追猎只能分析一只鼠", "立即、3 秒后、6 秒后", "每个固定标记最多 1.5 秒",
    "锁定开始时收到通知", "任务交互行显示剩余时间",
    "飞鼠", "萨满", "食物不会触发鼠夹",
    "靠近可见脚印", "按交互键（默认 E / 手柄 X）", "原版交互优先",
    "循声者", "敲锅听声", "守望者", "机器厨师巡逻追鼠", "抓住鼠才报警", "瞄准被扣的鼠按 E 接手", "未报警时才会晃动", "拿物或抱鼠时仍在", "两边都有脚步声和近身音乐", "侦察只认真人",
    "仅限单人。按 H 选课，R 重练。", "练习首页「新玩法」有 8 项", "塔罗师按 T 选牌", "也可选「每次随机抽牌」",
    "躲避与放逐 → 放逐挑战 → 随机放逐", "按 R 重抽",
    "它看见鼠就追，追到伸手够得着才抓住。", "读条 0.8 秒",
    "再按左 Shift 或 RT 折返", "折返成功时，机器厨师若仍扣着鼠，你会直接抱住它，无需再按 E",
    "插件包", "抱住另一只清醒鼠", "按左 Shift 或手柄 RT 策反，仍抱着鼠。再按 E 松手", "前内鬼恢复原身份，旧报点失效", "新人继承报点剩余冷却", "原内鬼死亡或掉线后才能换人", "换人前复活仍是内鬼",
    "固定报点", "加速 25%",
    "照常会饿、会死，也能复活", "按 Y 拿三角奶酪",
    "张开的原版鼠夹", "半透明预览", "触发后鼠夹留在地上", "连续走动 0.4 秒会短促痛叫",
    "电击、摔倒、中夹等引发眩晕时会受伤", "自然醒后仍有伤", "每声至少间隔 2 秒，停下就安静",
    "醒后最多再卡 30 秒", "依次按对 4 个方向挣脱", "4 秒拆夹", "普通眩晕 1 秒叫醒",
    "按住 E 治疗 4 秒", "按住 Q 包扎 8 秒", "换人保留进度", "失误只让伤鼠痛叫一次",
    "全队共享 3 次，不随鼠数变化", "天使复活和通灵师还魂不扣法阵次数",
    "谁给谁抽牌和实际生效的对象姓名", "只有配对双方能看到饱食度变化的具体数字",
    "开笼、治疗和拆夹的读条到 40% 前约 350 毫秒", "只有当前操作者能听到提示音", "借用感叹号音效，不会向厨师报点", "舍入为 0 时只说两人一样饱",
    "开笼时机判定", "长按开笼到 40%", "0.3 秒（300 毫秒）", "报出笼子的位置，开笼进度保留",
    "拆夹和治疗各判一次", "0.4 秒绿区",
    "脚印分别留 4、7、7.5、8 秒", "冷却最多缩短 25%", "脚步和心跳静音",
    "开局鼠数", "1、7、15 只鼠分别锁定 27、30、34 秒",
    "预警 0.5 秒", "随后监听 2.5 秒", "首次在地面移动", "再停步也算命中", "听见脚步就能空手再敲一次", "提前再敲会结束监听", "监听结束后还有 6 秒", "第二声预警 0.4 秒", "定身 1.2 秒", "本轮冷却延长 5 秒",
    "最多三选一", "默认 3 秒内可隔墙看见内鬼", "按左 Shift 或 RT 传送到固定报点附近", "落地时面向报点",
    "持枪或拿普通物品也能传送，抱鼠时不能传送", "只有空手在地面朝固定报点前进才加速 25%",
    "先试离自己最近的报点，不能落脚就试下一个", "全部受阻可在原时限内重试", "每次报点只能成功传送一次",
    "标记时长取 3 秒、报点后传送时限和听声标记时长中的最大值",
    "共 8 个", "自动显示 11 秒，无需确认", "两声定位铃", "三声定位铃", "不额外震动", "仅完全隐身时隐藏脚步和心跳音乐", "1.5 秒渐隐", "1.5 秒显形", "完全显形后冷却 8 秒", "对准笼身或笼门，看到「搬空笼」提示后按住", "渐隐不减速，完全隐身时加速 30%", "显形中段降至原来的 35%", "完全显形后短冲 1 秒，峰值加速 50%",
    "厨师和队友能看到鼠身和帽子一起变淡。自己切到第三人称也能看到", "没有合格目标时，按 F 仍是原版挑衅"
  ]) assert.ok(text.includes(phrase), "missing " + phrase);
  for (const pattern of [
    /机器厨师巡逻追鼠[^。]*。[^。]*15 秒/, /抱鼠时[^。]*复位/
  ]) assert.ok(pattern.test(text), "missing " + pattern);
  const stale = html.match(/__(?:VERSION|PLUGIN_VERSION|SLOTS|HOST_MAP|ROOM_[A-Z_]+)__|追逐参数|侦察与支援参数|厨师参数|报警前等待|Time to alert/i);
  assert.ok(!stale, "stale text " + stale?.[0]);
  assert.doesNotMatch(text, /普通鼠会看到「连按两次 F 挣扎」|清醒的普通鼠会收到「连按两次 F 挣扎」|圈收紧 0\.25 秒|这一组只让厨师摇晃/);
  assert.doesNotMatch(text, /应用本版平衡|恢复本页默认|职业与任务 →|老鼠职业 → 塔罗师 → 抽牌|厨师流派 →|自选地图和进阶对抗互斥|自选地图不使用进阶职业|全员装地图扩展，关进阶对抗|去捷径里找|原餐厅、餐厅捷径|进阶首页|进阶对抗默认关闭/);
  assert.doesNotMatch(text, /审判|八种结果等概率|1\.4 秒内再按 E 抓鼠|推瓶时机判定|BottleCheck|累计走满 12 米恢复|一并治好|机器厨师巡逻追鼠，不能抓鼠|每档再加 5 个百分点/);
  assert.doesNotMatch(text, /离体冷却 10 秒|结束后冷却 10 秒，再每 3 秒回充|等 10 秒才开始回充|收起 12 秒后开始回充|1\.[28] 秒显形|只有厨师看到鼠身和帽子变淡|进出隐身移动倍率 20%|详情仅有说明|详情只有说明|固定 8 秒冷却|稻草人|机器厨师不能移动|机器厨师原地守望|对准一枚可见脚印再按一次|按 6 接手厨师/);
  assert.doesNotMatch(printed, /原版任务增强|原版地图增强|自定义地图挑战|随机整厅重排|地图与房间 → 对局类型|每张 1\/6|八张手选图|8 种整厅重排/);
  const pool = printed.indexOf("扩展任务池排在第一项");
  const sites = printed.indexOf("<b>随机任务点");
  assert.ok(pool >= 0 && sites > pool, "expansion pool first");
  assert.doesNotMatch(printed, /空手按左 Shift 或 RT 传送到固定报点附近/);
  const shown = printed.replace(/<[^>]+>/g, "");
  const luck = printed.split("<summary>被抱、挣扎和格斗家</summary>")[1].split("</details>")[0].replace(/<[^>]+>/g, "");
  assert.match(luck, /每次普通拉扯有 0\.1%.*只有.*正中.*厨师手滑了，快跑！.*落地就能再被抓/);
  assert.match(luck, /碰运气钻缝.*按住.*每满 5 秒.*0\.05%.*正在钻缝……（第 1 次）.*松手/);
  assert.match(luck, /正中.*钻出来了，快跑！.*其他鼠和幽灵.*右上角.*厨师.*收不到.*笼门不开/);
  assert.doesNotMatch(luck, /「尝试钻缝」|「手滑了！」/);
  for (const name of ["Guide", "Roles", "Balance"]) assert.ok(built(name).includes("开发版（未发布）"), name);
  assert.match(shown, /召回手枪.*幽灵手里的原枪.*活鼠叼着时不能召回/);
  assert.match(shown, /recall the pistol.*ghost.*living rat/);
  const tarot = shown.split("塔罗师 · Tarot Reader")[1].split("活鼠默认初抽概率")[0];
  assert.match(tarot, /两鼠中心相距不超过 0\.25 米.*对准.*鼠身.*离得更远就给自己抽.*按下后.*跑远.*不扣冷却/);
  const puppet = shown.split("傀儡师 · 披上物品")[1].split("脱身加速")[0];
  assert.match(puppet, /对准鼠和厨师都能拿的物品.*按 F/);
  assert.match(puppet, /贴近活队友或鼠尸.*对准无遮挡的鼠身.*按 F.*两鼠中心相距不超过 0\.25 米.*目标失效就取消.*不会改选别的鼠/);
  assert.match(tarot, /首次死亡后.*立即按 F.*天使.*房主.*默认 2%.*不扣法阵次数.*愚者.*抽牌冷却.*再按 F.*复活或结算.*第二次死亡/);
  assert.match(shown, /进食只恢复饱食度，不缩短报点冷却/);
  assert.match(shown, /饱食度至少 50%.*报点立即扣 50 个百分点饱食度.*报空也一样/);
  assert.match(shown, /报空.*自己当时的位置.*提示相同/);
  assert.match(shown, /报点后眼睛发红.*传送时限.*默认 3 秒.*其他鼠.*看不到标记/);
  assert.match(shown, /落地不再扣饱食度/);
  assert.match(shown, /7 只鼠时报点冷却（秒）.*默认 45 秒（5～120 秒）/);
  assert.doesNotMatch(text, /报空不进冷却|报点冷却清零|成功落地才扣内鬼|死亡立即清零|可直接换人/);
  assert.match(shown, /内鬼.*看不到任务清单、进度和任务高亮.*仍能看到公共消息和地图/);
  const gamble = shown.split("赌徒 · Gambler")[1].split("枪手和放逐者")[0];
  assert.match(gamble, /预览不进冷却.*空圈或放圈后被打断.*收圈后.*1\/6，默认 5 秒.*进厨房后按完整冷却计时，默认 30 秒/);
  assert.match(shown, /猜碗冷却默认 30 秒.*15 秒时等 2\.5 秒.*120 秒时等 20 秒/);
  assert.match(gamble, /只有圈内能被抽中的鼠.*「!」.*提示音.*出圈.*消失.*一圈只响一次/);
  const card = built("Roles").split('<article aria-labelledby="title-gambler">')[1].split("</article>")[0];
  assert.match(card, /放圈后没进场.*1\/6.*猜中后 2 秒内/);
  assert.match(card, /1\/6.*2s to grab the rat/);
  assert.match(card, /只有圈内能被抽中的鼠.*「!」.*出圈.*一圈只响一次/);
  assert.match(card, /Only eligible rats inside.*!.*once per ring/);
  assert.doesNotMatch(card + gamble, /空圈不扣冷却|收圈后(?:冷却|等) 2 秒|wait 2s after the ring closes|An empty ring costs no cooldown|No eligible rats, no cooldown/);
  assert.match(shown, /标题画面点「模组设置 \+」/);
  assert.match(shown, /药夹.*不能自己包扎.*倒计时.*猜碗、决斗或放逐.*暂停.*再中毒不重置/);
  assert.match(shown, /药夹.*队友.*治疗 4 秒.*解毒.*倒计时归零前/);
  assert.match(shown, /参与开局抽签的自带职业各有一个分组.*\[scout\] Enabled.*\[scout\] rest/);
  assert.doesNotMatch(shown, /中夹后默认 \d+ 秒内|每个自带职业都有自己的分组/);
  assert.match(shown, /固定牌率.*恢复自动/);
  assert.match(shown, /「开放厨房」或「打烊搬家」.*厨房中岛.*256 套/);
  assert.match(shown, /「失重厅」和「每晚都不一样」里的「打烊搬家」.*东餐厅和壁炉旁/);
  assert.match(shown, /doorstop_config\.ini/);
  assert.doesNotMatch(shown, /再全部替换|\[Rats\]|抽牌概率不跟着恢复|任务异化 → 随机任务点/);
  assert.doesNotMatch(text, /F8 显示基础摆位数|在「职业对抗」页末|在「任务异化」单独开关/);
  const mapText = shown.split("手选地图 → 地图")[1].split("单间扩建 → 扩建房间")[0];
  const [manualList, nightly] = mapText.split("「每晚都不一样」的十种摆法");
  const mapNumbers = section => [...section.matchAll(/(\d+)「[^」]+」（[^）]+）/g)].map(match => Number(match[1]));
  assert.deepEqual(mapNumbers(manualList), [17, 7, 18, 20, 21, 23], "manual map order");
  assert.deepEqual(mapNumbers(nightly), [16, 22], "former map numbers only appear under Different Every Night");
  assert.match(nightly, /旧配置里的 8～10、12～16、22 号都归到 7 号，不能用旧编号指定摆法/);
  assert.doesNotMatch(text, /先关职业对抗|关闭「职业对抗」和「任务异化」|想玩短局请把两项都关掉|只要其中一项仍开着/);
  assert.doesNotMatch(text, /扩展任务池[^。]*默认全开|扩展任务池的三项主线|[二两三四五六]项都关只抽原版|默认选中 (?!7\/7 项)\d+\/\d+ 项|\b0[–～]9\b|五种扩建/);
  assert.match(shown, /从抽纸架抽纸.*抽 20 张.*0\.5 秒.*一起抽.*任务揭晓后才计数.*厨师/);
  assert.match(shown, /取厕纸团.*勾选抽纸.*没抽到.*锁定时暂停.*同时最多有 4 个.*拿走仍占名额.*自动补.*不占名额.*上限后仍能抽够 20 张/);
  assert.match(shown, /回头点灯.*空手熄灭.*哪张餐桌都行.*3、4、5 支.*熄够时厨师会收到位置警报.*叼打火机.*刚才熄灭/);
  assert.match(shown, /割面粉袋.*叼刀.*不同的面粉袋.*简单、中等、困难分别割 2、3、4 袋.*可用袋数为上限.*附近的鼠变白.*15 秒.*水.*洗掉/);
  assert.match(shown, /烧厕纸团.*叼厕纸团.*点燃的.*蜡烛.*叼打火机.*餐桌上的厕纸团.*4、5、6 个厕纸团.*回头点灯/);
  assert.doesNotMatch(text, /长桌两支蜡烛|点回这两支|第二支熄灭|3、4、5 袋|2、3、4 个厕纸团|16、22 号图|17、22 号图/);
  assert.doesNotMatch(text, /厨房门留缝|两桌吹烛|别让这杯溢了|两边放水|电脑题型混排|咬线换位|酒瓶重量变化|保险箱缺位提示|任务内容|扩展任务优先|GoalPriority|任务回退|回退进度|Undo rat tasks|Undo progress/);
  assert.doesNotMatch(text, /牧羊人[^。]*与内鬼换位|内鬼叼着的东西留在原地|策反与换位|ShepherdSwap|内鬼换位时限/);
  assert.doesNotMatch(text, /饱食度始终全满|内鬼不受影响|复活为普通鼠|内鬼死亡且尚未复活|厨师和内鬼看不到牌/);
  assert.doesNotMatch(text, /[全空超时][^。]*晕 1\.25 秒/);
  const retiredMaps = /自制地?图|地图来源|原房重组|拼房地图|短局|手绘图|房主自带图|交错厨房|双闸回廊|折返廊|双廊餐厅|鼠道厨房|环线|Practice\.room|\[Match\] (?:Drawing|Layout)|Custom maps|Map source|Remix challenge|Room map/i;
  for (const page of ["Guide", "Roles", "Balance"])
    assert.doesNotMatch(built(page), retiredMaps, page);
  assert.ok(built("Balance").includes("在「地图 → 餐厅布局」选「保持原图」"));
  for (const phrase of ["两个开关分别保存", "扩建或加隔断不会搬动铃铛",
    "改用原版餐厅，职业和任务仍按房主设置", "有人没装、未启用或版本不同，本局整局沿用原版角色和任务", "对局不接受新玩家",
    "<code>Screen</code> 默认 0 不加隔断，1 随机、2 靠厨房开洞、3 靠窗开洞", "只在 <code>Mode</code> 为 0 或 1 且未选重排时生效",
    "<code>Room</code> 只在 <code>Mode</code> 为 1 时生效。0 随机（1～5）", "6 传菜间、7 每晚都不一样、11 随机大改（7、17、18、20、21、23）、17 失重厅、18 血月烛海、20 盗梦镜厅、21 沉船餐厅、23 没画完的餐厅。",
    "七项都关只抽原版",
    "<code>FillRoles</code> 全员职业默认开", "<code>TaskKick</code> 厨师可破坏进度默认开",
    "1 为随机大改、手选地图或单间扩建"]) assert.ok(html.includes(phrase), phrase);
  for (const key of ["Traps", "PoisonTraps", "PoisonSeconds", "ExpandedGoals", "RandomPhone", "CageCheck",
    "CageHunger", "GoalOvens", "GoalToilets", "GoalHeist", "GoalPaper", "GoalRelight", "GoalFlour", "GoalNapkins", "PoisonAlarm", "FastPoison"])
    assert.ok(html.includes("<code>" + key + "</code>"), key);
  for (const key of ["落败眩晕 1.5 秒（0.5～10）", "格斗家挣脱所需按键默认 8 次（2～30 次，只能选偶数）", "猜碗时限默认 6 秒（2～10）", "在「本局」页可开关「全员职业」", "本页恢复默认",
    "巡逻速度默认 1.6 米/秒（0.5～3）", "追鼠速度默认 2.8 米/秒（1～5）", "分身时长默认 3 秒（0.5～10）",
    "十一职各出场一次", "三个可重复职业中有一职 3 只，另两职各 2 只，其余八职各 1 只", "追猎时长 20 秒", "每只笼鼠加耗 15%",
    "快躲！机器厨师在追你", "视距 10 米", "垂直视角 75°", "16∶9"])
    assert.ok(html.includes(key), key);
});

test("the offline menu finder resolves role, option and key without an external lookup", () => {
  const html = built("Guide");
  const {settings, searchNames} = JSON.parse(html.match(/<script id="records"[^>]*>([\s\S]*?)<\/script>/)[1]);
  const source = html.slice(html.indexOf("function findSettings()"), html.indexOf("function updateTugEstimate()"));
  const fields = {settingQuery:{value:""}, settingPaths:{}};
  for (const id of Object.keys(fields)) assert.ok(html.includes('id="' + id + '"'));
  new Function("$", "settings", "searchNames", source)(id => fields[id], settings, searchNames);
  const search = term => {
    fields.settingQuery.value = term;
    fields.settingQuery.oninput();
    return fields.settingPaths.textContent;
  };
  assert.equal(search("格斗家").split("\n").length, 5);
  assert.match(search("强度不存在"), /没有匹配项/);
  assert.match(search("  poisonalarm "), /受伤和下药 → 毒饵警报/);
  // A role moves to its own config section when it is ported, so look its rows up by the words on the board.
  assert.match(search("格斗家 挣脱所需"), /模组设置 → 老鼠 → 格斗家 → 挣脱所需按键（次）/);
  assert.match(search("[trickster] decoy"), /老鼠 → 欺诈师 → 分身时长（秒）/);
  assert.equal(search("守望者").split("\n").length, 5);
  assert.match(search("折返读条"), /厨师 → 守望者 → 折返读条（秒）/);
  assert.match(search("报警前等待"), /没有匹配项/);
  assert.match(search("侦察员 侦察回充"), /老鼠 → 侦察员 → 侦察回充等待（秒）/);
  assert.match(search("通灵师 离体回充"), /老鼠 → 通灵师 → 离体回充等待（秒）/);
  assert.match(search("欺诈师 分身时长"), /老鼠 → 欺诈师 → 分身时长（秒）/);
  assert.match(search("欺诈师 冲刺加速时长"), /老鼠 → 欺诈师 → 冲刺加速时长（秒）/);
  assert.match(search("追猎者 时长"), /厨师 → 追猎者 → 追猎时长（秒）/);
  assert.match(search("牧羊人 传送时限"), /厨师 → 牧羊人 → 报点后传送时限（秒）/);
  assert.match(search("report-cd"), /厨师 → 牧羊人 → 7 只鼠时报点冷却（秒）.*\[shepherd\] report-cd/);
  assert.equal(search("Ping cooldown at 7 rats (s)"), search("report-cd"));
  assert.match(search("隐行者 渐显"), /隐行者 → 渐显时长/);
  assert.match(search("循声者 再次敲锅时限"), /厨师 → 循声者 → 再次敲锅时限（秒）/);
  assert.match(search("放逐者 每次失误"), /放逐者 → 每次失误扣饱食度/);
  assert.match(search("枪手 决斗弹数"), /枪手 → 决斗弹数/);
  // Fifteen cards, and the switch and cooldown of the Tarot Reader.
  assert.equal(search("抽牌概率").split("\n").length, 17);
  assert.equal(search("[Tarot]"), search("抽牌概率"));
  for (const [group, field, title] of [
    ["大奖、风险与愚者", "World", "世界"],
    ["饱食变化", "WheelUp", "命运之轮 · 正位"],
    ["换位与暴露", "Star", "星星"]
  ]) {
    const prefix = "模组设置 → 老鼠 → 塔罗师 → " + group;
    assert.equal(search("抽牌概率 " + group).split("\n").length, 5);
    const path = prefix + " → " + title + "　·　[Tarot] " + field;
    assert.equal(search("[Tarot] " + field), path);
    assert.equal(search("抽牌概率 " + title), path);
  }
  assert.match(search("塔罗师 抽牌冷却"), /老鼠 → 塔罗师 → 抽牌冷却（秒）/);
  assert.match(search("赌徒 选鼠范围"), /厨师 → 赌徒 → 选鼠范围（米）/);
  assert.match(search("赌徒 猜碗时限"), /厨师 → 赌徒 → 猜碗时限（秒）/);
  assert.match(search("赌徒 猜碗冷却"), /厨师 → 赌徒 → 猜碗冷却（秒）/);
  assert.match(search("召回冷却"), /^模组设置 → 厨师 → 枪手 → 召回冷却（秒）[^\n]*$/);
  assert.match(search("幽影 站定"), /幽影 → 站定可见度/);
  assert.match(search("枪手"), /厨师 → 枪手（名单上的开关）/);
  // Both languages find the same rows, whichever word table a role keeps its names in.
  for (const [zh, en] of [["枪手", "Gunslinger"], ["隐行者", "Phantom"], ["傀儡师", "Puppeteer"], ["光圈停留（秒）", "Ring linger (s)"], ["离体储备（秒）", "Spirit reserve (s)"]]) {
    assert.doesNotMatch(search(zh), /没有匹配项/);
    assert.equal(search(en), search(zh));
  }
  assert.match(search("幽影"), /老鼠 → 幽影（名单上的开关）.*\[wisp\] Enabled/);
  assert.match(search("毒饵警报"), /受伤和下药 → 毒饵警报.*\[Match\] PoisonAlarm/);
  assert.equal(search("Poisoned bait alert"), search("毒饵警报"));
  for (const key of ["快速下药", "Quick poisoning", "FastPoison"]) {
    assert.equal(search(key), "模组设置 → 本局 → 受伤和下药 → 快速下药　·　[Match] FastPoison");
  }
  assert.equal(search("PoisonTraps"), "模组设置 → 本局 → 受伤和下药 → 鼠夹抹药　·　[Match] PoisonTraps");
  assert.match(search("PoisonSeconds"), /^模组设置 → 本局 → 受伤和下药 → 药夹毒发（秒）.*\[Match\] PoisonSeconds$/);
  assert.equal(search("poison"),
    [search("PoisonTraps"), search("毒饵警报"), search("快速下药"), search("PoisonSeconds")].join("\n"));
  assert.match(search("受伤"), /受伤和下药 → 鼠夹与受伤.*\[Match\] Traps/);
  assert.match(search("CageHunger"), /本局 → 笼子 → 笼内饥饿加速.*\[Match\] CageHunger/);
  assert.match(search("MoveEmptyCage"), /厨师 → 厨师通用 → 厨师可搬空笼.*\[Match\] MoveEmptyCage/);
  for (const term of ["TaskKick", "厨师可破坏进度", "Chef sabotage"])
    assert.equal(search(term), "模组设置 → 厨师 → 厨师通用 → 厨师可破坏进度　·　[Chef] TaskKick");
  assert.deepEqual(search("基础冷却").split("\n"), [
    "模组设置 → 厨师 → 厨师通用 → 基础冷却 → 7 只鼠时技能冷却（秒）　·　[Skills] ChefCd"
  ]);
  assert.equal(search("Skill cooldown at 7 rats (s)"), search("ChefCd"));
  for (const retired of ["ChefMidCd", "ChefLargeCd", "BreathSeconds", "BreathCd", "GoalLockSeconds", "SkillSlots", "技能鼠上限", "7 只鼠锁定（秒）", "法阵次数", "ScaleRitualUses", "GoalPriority", "扩展任务优先", "Prioritize extra tasks", "任务回退", "Undo rat tasks"])
    assert.match(search(retired), /没有匹配项/, retired);
  for (const term of ["开笼时机判定", "CageCheck"])
    assert.equal(search(term), "模组设置 → 本局 → 笼子 → 开笼时机判定　·　[Match] CageCheck");
  for (const term of ["随机电话号码", "RandomPhone", "Random phone number"])
    assert.equal(search(term), "模组设置 → 任务 → 随机电话号码　·　[Match] RandomPhone");
  for (const [term, title, key] of [
    ["人数", "总人数", "[Room] Players"],
    ["逆风救援", "笼子 → 逆风开笼", "[Cage] Rescue"],
    ["数独", "笼子 → 数独开笼", "[Cage] Sudoku"]
  ]) {
    const path = "模组设置 → 本局 → " + title + "　·　" + key;
    for (const word of [term, title, key]) assert.equal(search(word), path);
  }
  for (const [group, keys] of [
    ["随机任务点", {ShuffleWalls:"警报器和接线盒", ShuffleEquipment:"咖啡机、电视、酒瓶和微波炉", ShuffleSafe:"保险箱和便利贴"}],
    ["扩展任务池", {GoalOvens:"两台微波炉同时运转", GoalToilets:"堵住男女厕马桶", GoalHeist:"偷走戒指和预订牌", GoalPaper:"从抽纸架抽纸", GoalRelight:"回头点灯", GoalFlour:"割面粉袋", GoalNapkins:"烧厕纸团"}]
  ]) {
    for (const [key, label] of Object.entries(keys)) {
      const expected = "模组设置 → 任务 → " + group + " → " + label + "　·　[Match] " + key;
      assert.equal(search(key), expected);
      assert.equal(search(label), expected);
    }
  }
  const sourcePath = "模组设置 → 地图 → ";
  const restaurant = sourcePath + "餐厅布局 → ";
  assert.equal(search("[Match] Mode"), restaurant + "保持原图　·　[Match] Mode");
  const maps = "失重厅 · 每晚都不一样 · 血月烛海 · 盗梦镜厅 · 沉船餐厅 · 没画完的餐厅　·　[Match] Room";
  const random = restaurant + "随机大改 · " + maps;
  const manual = restaurant + "手选地图 → 地图 · " + maps;
  const annex = restaurant + "单间扩建 → 扩建房间 · 随机 · 备货间 · 值班室 · 分拣间 · 转向备货间 · 转向值班室 · 传菜间　·　[Match] Room";
  for (const term of ["随机大改", "Random overhaul", "随机整厅重排"]) assert.equal(search(term), random, term);
  for (const term of ["捷径房间","单间扩建","Add a room","Extra room","扩建","备货间","值班室","分拣间","转向备货间","转向值班室","传菜间"])
    assert.equal(search(term), annex, term);
  for (const term of ["手选地图","Pick a map","重排","餐厅重排","地图重排"])
    assert.equal(search(term), manual, term);
  for (const term of ["失重厅","Gravity Hall","每晚都不一样","Different Every Night","血月烛海","Blood Moon",
    "盗梦镜厅","Mirror Hall","沉船餐厅","Sinking Bistro","没画完的餐厅","Unfinished Diner"])
    assert.equal(search(term), random + "\n" + manual, term);
  const nightly = search("每晚都不一样");
  for (const term of ["办公室与储藏室对调", "开放厨房", "Open Kitchen", "打烊搬家", "Closing Time"])
    assert.equal(search(term), nightly, term);
  for (const number of [7, 8, 9, 10, 12, 13, 14, 15, 16, 22]) {
    for (const term of [`Room = ${number}`, `[Match] Room=${number}`, `${number} 号图`])
      assert.equal(search(term), nightly, term);
  }
  for (const term of ["桌间隔断","不加隔断","靠厨房开洞","靠窗开洞","screen"])
    assert.equal(search(term), sourcePath + "桌间隔断 · 0 不加隔断 · 1 随机 · 2 靠厨房开洞 · 3 靠窗开洞　·　[Match] Screen");
  for (const [key, menu] of Object.entries(settings))
    for (const line of menu.split("\n")) assert.ok(search(key).split("\n").includes(line + "　·　" + key), key);
  for (const [en, zh] of [["Restaurant layout", "餐厅布局"], ["Original layout", "保持原图"],
    ["Dining divider", "桌间隔断"], ["No divider", "不加隔断"], ["Kitchen side", "靠厨房开洞"], ["Window side", "靠窗开洞"],
    ["Task variants","任务异化"], ["More tasks","扩展任务池"], ["Shuffle task sites","随机任务点"],
    ["Cut flour sacks","割面粉袋"], ["Burn paper balls","烧厕纸团"],
    ["Shuffle revive circle","随机复活法阵"], ["Task lock","任务锁定"],
    ["Player limit","总人数"], ["Faster rescue","逆风开笼"], ["Sudoku rescue","数独开笼"],
    ["The World","世界"], ["The Hanged Man","倒吊人"]]) {
    assert.equal(search(en), search(zh), en);
    assert.doesNotMatch(search(en), /没有匹配项/, en);
  }
  for (const key of ["任务内容", "Puzzles", "ShuffleCables", "BottleWeight", "SafeSum", "GoalDoors", "GoalCandles", "GoalPour", "GoalSinks"])
    assert.match(search(key), /没有匹配项/, key);
  // The Python tests compare these paths with every bound key. Here each tab and group finds all of its own rows.
  const paths = Object.values(settings).flatMap(value => value.split("\n"));
  const rows = term => search(term).split("\n").map(row => row.split("　·　")[0]);
  for (const menu of ["本局", "老鼠", "厨师", "任务", "地图", "笼子", "受伤和下药", "厨师通用", "职业对抗", "扩展任务池"]) {
    const expected = paths.filter(value => value.split(" → ").includes(menu));
    assert.ok(expected.length > 0);
    assert.deepEqual(rows(menu).filter(row => row.split(" → ").includes(menu)), expected, menu);
  }
  for (const [en, zh] of [["Match", "本局"], ["Rats", "老鼠"], ["Chef", "厨师"], ["Tasks", "任务"], ["Maps", "地图"], ["Injuries & poison", "受伤和下药"]])
    assert.equal(search(en), search(zh), en);
  // Menu names from before the board still lead somewhere useful.
  for (const [old, now] of [["职业与任务", "职业对抗"], ["进阶对抗", "职业对抗"], ["老鼠职业", "老鼠"], ["厨师流派", "厨师"], ["地图与房间", "地图"], ["房间与救援", "本局"]])
    assert.equal(search(old), search(now), old);
  assert.ok(html.includes("搜 " + Object.keys(settings).length + " 条房规"));
  assert.equal(search("任务异化"), "模组设置 → 本局 → 任务异化　·　[Match] Tasks");
  for (const term of ["地图来源", "Map source", "短局", "拼房挑战", "原房重组挑战", "鼠道厨房", "房间布局", "Remix challenge",
    "Custom maps", "自制地图", "拼房地图", "码头", "双闸回廊", "折返廊", "[Match] Layout", "drawing", "房主自带图",
    "手绘图", "Practice.room", "RatLab\\Layouts\\Practice.room"])
    assert.match(search(term), /没有匹配项/, term);
  assert.equal(search("  "), "");
});

test("role and task cards follow the independent switches and keep their stock references", () => {
  const html = built("Guide");
  const {ideas, rows} = JSON.parse(html.match(/<script id="records"[^>]*>([\s\S]*?)<\/script>/)[1]);
  const source = html.slice(html.indexOf("function ideaGroup("), html.indexOf("function recipes("));
  const classify = new Function(source + "\nreturn ideaGroup;")();
  const task = name => {
    const card = ideas.find(row => row.name === name);
    assert.equal(classify(card), "任务异化");
    assert.ok(rows.some(row => row.name === card.query), card.query);
    return card;
  };
  const practice = ideas.map(card => card.practice).join("\n");
  for (const path of ["老鼠职业 → 萨满", "老鼠职业 → 魔术师", "抓捕与救援 → 魔术师救援",
    "抓捕与救援 → 押送与挣扎 → 被抱挣扎", "抓捕与救援 → 鼠夹与救援 → 布夹与治伤",
    "厨师技能 → 循声者", "躲避与放逐 → 静步躲开循声者", "房间改造 → 摆柜绕路实验"])
    assert.ok(practice.includes("「" + path + "」"), path);
  const gunslinger = ideas.find(row => row.name === "枪手");
  assert.equal(classify(gunslinger), "职业对抗");
  assert.ok(rows.some(r => r.group === "可拿物品" && r.name === gunslinger.query && r.name === "子弹"));
  assert.match(rows.find(r => r.id === "BulletInteractable").detail, /持枪对准.*子弹.*使用键.*装入一发/);
  assert.match(rows.find(r => r.id === "ReloadGunInteractable").detail, /手持子弹对枪.*弹量加 1/);
  assert.match(gunslinger.play, /空手按左 Shift 或手柄 RT.*无人持有.*幽灵手里.*活鼠叼着时不能召回.*普通子弹.*独立冷却.*90 秒.*不影响决斗冷却/);
  assert.match(gunslinger.counter, /3\.0 米\/秒.*从中央长桌下钻过.*两侧的桶和箱子/);
  assert.match(gunslinger.practice, /长桌下.*探头/);
  const medium = ideas.find(row => row.name === "通灵师");
  assert.match(ideas.find(row => row.name === "萨满").play, /松手后默认晕 1 秒.*空手时不会晕/);
  assert.match(ideas.find(row => row.name === "内鬼").play, /报空.*自己当时的位置.*立即扣 50 个百分点饱食度.*冷却/);
  const cage = ideas.find(row => row.name === "搬空笼");
  assert.match(cage.play, /职业对抗中默认可搬空笼/);
  assert.doesNotMatch(cage.counter, /默认关闭/);
  assert.match(medium.play, /隔墙.*紫色是原身.*青绿色是可借的鼠尸.*0\.75 米内无遮挡.*优先回未被抱的原身.*被厨师抱住或正被傀儡师模仿/);
  assert.match(medium.play, /首次死亡后.*另一只鼠的尸体.*不能借自己的尸体.*法阵复活.*第二次死亡不能还魂/);
  assert.match(medium.counter, /归位或生前借尸不重置送笼次数.*死后还魂或在法阵复活，送笼次数清零/);
  const puppet = ideas.find(row => row.name === "傀儡师");
  assert.match(puppet.job.action, /对准物品.*贴近并对准活队友或鼠尸/);
  assert.match(puppet.play, /贴近活队友或鼠尸.*对准无遮挡的鼠身.*不会改选别的鼠/);
  assert.match(puppet.play, /本人须清醒.*带走昏迷的队友.*不会解除眩晕.*不会治伤/);
  assert.match(puppet.play, /伪装成功后.*钻鼠洞.*躲进碗里.*揭碗后伪装仍在/);
  assert.match(puppet.counter, /碗里按 F.*自动出碗.*解除伪装/);
  const exiler = ideas.find(row => row.name === "放逐者");
  assert.match(gunslinger.play, /细红线.*露在外面的身体.*白圈.*准星正中的鼠优先.*隔着墙.*只有你自己看得见.*圈收紧.*没瞄到.*不扣冷却/);
  assert.match(exiler.play, /12 米内的一处.*光圈.*当场带走.*留 0\.5 秒.*隔着墙的不算.*光圈一落下就进冷却，放空时剩余冷却减半/);
  assert.match(exiler.counter, /三次失误判负或超时.*只有原放逐者.*固定 3 秒.*不跟踪.*不造成眩晕.*本次剩余冷却减半.*通关时原放逐者只收到回场提示，取消不提示/);
  assert.match(gunslinger.play, /默认开启.*餐厅原枪.*必须持枪，空枪也行.*真人.*才开始冷却.*10 秒内最多 4 发.*偏一点点也算打中/);
  assert.match(gunslinger.counter, /活着回各自原地.*命中赢得 2 发普通子弹.*优先装进枪里.*空手.*脚边.*子弹全空或超时无奖励.*眩晕 1\.5 秒.*原枪掉在脚边.*已装的子弹保留.*不计击杀或成就/);
  const english = html.match(/<details lang="en">([\s\S]*?)<\/details>/)[1];
  assert.match(english, /Versus roles on the Match tab.*Gunslinger.*on the Chef tab/);
  assert.ok(english.includes("All eight chef styles are enabled by default."));
  assert.match(english, /must hold the pistol.*empty[\s\S]*10 seconds and 4 shots.*last shot.*miss every shot or run out of time.*stunned for 1\.5 seconds.*drop the pistol.*loaded rounds stay/);
  assert.match(english, /3\.0 m\/s.*under the long table.*barrels and crates on either side/);
  assert.match(english, /return alive to their starting spots.*two regular bullets.*one in hand.*both land at your feet/);
  const trickster = ideas.find(row => row.name === "欺诈师");
  assert.match(trickster.play, /放出 5 只假身.*连同真身共 6 只.*3 只左转.*3 只右转.*交替.*最多放出 5 只同款假碗/);
  assert.match(trickster.source, /DecoyFormation\.IsMirror/);
  const printedTrickster = html.match(/欺诈师 · 分身<\/b>(.*?)<\/p>/)[1];
  assert.match(printedTrickster, /放出 5 只假身.*连同真身共 6 只.*交替.*最多放出 5 只同款假碗/);
  const englishTrickster = html.match(/Trickster<\/b>(.*?)<\/p>/)[1];
  assert.match(englishTrickster, /you and 5 decoys.*3 rats turn left.*3 turn right.*up to 5 matching decoy bowls/i);
  assert.match(englishTrickster, /first person.*grabbed, stunned or killed.*3 seconds.*35%/);
  assert.match(html, /Scout<\/b>.*Vigilance.*direction only.*fully invisible/);
  assert.match(html, /Hunter<\/b>.*visible footprint.*3 and 6 seconds.*1\.5 seconds/);
  assert.match(html, /Echo<\/b>.*0\.5-second warning.*2\.5 seconds.*marker for 1\.5 seconds.*6 seconds after listening ends.*rooted for 1\.2 seconds/);
  const trap = ideas.find(row => row.name === "鼠夹与受伤");
  assert.equal(classify(trap), "职业对抗");
  assert.match(trap.counter, /粉色药夹.*不能自己包扎.*队友/);
  assert.match(trap.counter, /队友空手.*默认 E.*4 秒拆夹.*1 秒叫醒.*4 秒.*8 秒.*中断保留进度/);
  assert.match(trap.counter, /走路不会治伤.*冲刺多耗 15%/);
  for (const id of ["RatController.RatState.Stunned", "Mousetrap.IsHittingAnything", "RatController.FallDamageHeight", "Electrocuter.Update"]) {
    const stock = rows.find(row => row.id === id);
    assert.ok((stock.name + stock.detail).includes(trap.query), id);
  }
  const poison = ideas.find(row => row.name === "毒饵警报");
  assert.equal(classify(poison), "职业对抗");
  assert.match(poison.play, /本局 → 受伤和下药/);
  assert.match(poison.play, /两项默认开.*只开警报，下药仍需 3 秒.*全员同版且开启快速下药后，按住左键 0\.8 秒下药.*只开快速下药不会触发毒饵警报/);
  assert.match(trap.play, /叹号下会写「鼠夹响了」.*鼠和杂物触发时提示相同/);
  for (const id of ["Poisonable", "Poisonable.PoisonFoodServerRpc", "Interact_LMB"])
    assert.match(rows.find(row => row.id === id).detail, /原版.*3 秒/, id);
  assert.match(rows.find(row => row.id === "Throwable").detail, /未见挂载.*左键/);
  assert.match(rows.find(row => row.id === "Interact_LMB").detail, /左键.*开枪.*下毒/);
  const taskNames = ideas.filter(card => classify(card) === "任务异化").map(card => card.name);
  assert.deepEqual(taskNames, ["让两台微波炉同时运转", "用厕纸团堵住男女厕马桶", "偷走戒指和预订牌并带回鼠窝", "从抽纸架抽纸", "回头点灯", "用刀割开面粉袋", "用火烧掉厕纸团", "随机任务点", "随机复活法阵", "随机电话号码", "任务锁定"]);
  const paper = task("从抽纸架抽纸");
  assert.match(paper.play, /揭晓后.*抽 20 张.*0\.5 秒.*一起抽.*同时最多有 4 个.*满了仍能抽够 20 张/);
  assert.match(paper.counter, /没抽到.*能取厕纸团.*锁定时暂停.*揭晓后.*报警.*拿走仍占名额.*自动补.*不占/);
  const relight = task("回头点灯");
  assert.equal(relight.query, "熄灭餐桌蜡烛");
  assert.match(relight.play, /空手熄灭.*餐桌.*3、4、5 支.*哪张餐桌都行.*熄够时厨师.*叼打火机.*刚才熄灭/);
  assert.match(relight.counter, /原版熄灭蜡烛任务.*不会抽到/);
  const flour = task("用刀割开面粉袋");
  assert.match(flour.play, /用刀割开面粉袋.*Tab.*房间.*按.*E.*2、3、4 袋.*可用袋数为上限.*同一袋/);
  assert.match(flour.counter, /1\.5 米内的活鼠都会变白.*15 秒.*水.*洗掉/);
  const napkins = task("用火烧掉厕纸团");
  assert.equal(napkins.title, "烧厕纸团 · 扩展任务池");
  assert.match(napkins.play, /叼厕纸团.*点燃的.*蜡烛.*E.*叼打火机.*餐桌上的厕纸团.*E.*4、5、6 个厕纸团/);
  assert.match(napkins.counter, /回头点灯/);
  assert.match(ideas.find(row => row.name === "随机复活法阵").counter, /五支蜡烛.*只改变位置，全队仍共享 3 次/);
  assert.doesNotMatch(html, /法阵次数随鼠数|ScaleRitualUses|每满 2 只鼠/);
  const cageCheck = ideas.find(row => row.name === "开笼时机判定");
  assert.equal(classify(cageCheck), "职业对抗");
  assert.match(cageCheck.play, /本局 → 笼子/);
  assert.equal(cageCheck.query, "开笼和再关笼");
  assert.match(cageCheck.play, /单独开关.*40%.*进绿区.*300 毫秒.*笼子的位置.*进度保留/);
  assert.match(cageCheck.counter, /不依赖.*鼠夹与受伤.*任务异化/);
  const phone = task("随机电话号码");
  for (const name of ["随机任务点", "随机复活法阵", "随机电话号码", "任务锁定"])
    assert.match(ideas.find(row => row.name === name).play, /「任务(?:」| → )/, name);
  assert.equal(phone.query, "拨打恶作剧电话");
  assert.match(phone.play, /单独开关.*同版 Advanced.*每局重抽十位号码.*号码纸同步更新.*开头的 0/);
  assert.match(phone.counter, /关闭「随机任务点」仍可换号/);
  const heist = task("偷走戒指和预订牌并带回鼠窝");
  assert.equal(heist.query, "戒指");
  assert.match(heist.play, /戒指和预订牌.*鼠窝.*两件同时在窝里才算完成/);
  const ovens = task("让两台微波炉同时运转");
  assert.equal(ovens.query, "微波炉");
  assert.match(ovens.play, /厨房一台固定.*储藏室.*备货间、分拣间、转向备货间或传菜间.*一半机会.*第一台还在转.*启动另一台.*先关掉一台再开/);
  assert.match(ovens.counter, /两台都关门且同时运转才完成.*扣星、计分/);
  const toilets = task("用厕纸团堵住男女厕马桶");
  assert.equal(toilets.query, "厕纸");
  assert.match(toilets.play, /男厕和女厕各丢 4 个厕纸团，共 8 个.*两侧分别计数/);
  assert.match(toilets.counter, /按缺口补纸.*补纸无累计上限.*堵男厕、堵女厕或卫生间水池漫水.*不入池/);
  const stock = rows.filter(row => row.id.startsWith("GameGoal.") && row.kind === "任务");
  assert.equal(new Set(stock.map(row => row.id)).size, 18);
  for (const [name, detail] of [
    ["破解电脑", /3、4、6 道加法题/], ["咬断电线", /便签上的颜色顺序/],
    ["打开保险箱", /简单模式两张便签都有完整密码/], ["推倒瓶子", /10、15、20 秒.*队友可以接力/],
    ["熄灭餐桌蜡烛", /3、5、8 支/], ["放空啤酒", /30、45、60 秒/],
    ["让厨房水槽溢出", /10、15、20 秒/], ["让卫生间水槽溢出", /10、15、20 秒/]
  ]) assert.match(stock.find(row => row.name === name).detail, detail);
  for (const name of ["推大门", "开关水龙头", "微波炉定时器"])
    assert.ok(rows.some(row => row.group === "场景交互" && row.name === name), name);
});

test("the fighter estimate pairs effective presses over the full even host range", () => {
  const html = built("Guide");
  const source = html.slice(html.indexOf("function updateTugEstimate()"), html.indexOf("const jobs = ideas.filter"));
  const tag = html.match(/<input id="fighterTugs"[^>]*>/)[0];
  assert.match(tag, /type="number".*required/);
  const [min,max,step,valueAsNumber] = ["min","max","step","value"].map(key =>
    Number(tag.match(new RegExp(key + '="(\\d+)"'))[1]));
  assert.deepEqual([min,max,step,valueAsNumber],[2,30,2,8]);
  const fighterTugs = {min,max,valueAsNumber,validity:{valid:true}};
  const fields = {fighterTugs,tugEstimate:{},tugResult:{}};
  new Function("$", source)(id => fields[id]);
  assert.match(fields.tugResult.textContent, /同一次被抱需完成 4 组/);
  for (let count=0; count<=32; count++) {
    fighterTugs.valueAsNumber=count;
    fighterTugs.validity.valid=count>=min && count<=max && (count-min)%step===0;
    fields.tugEstimate.oninput();
    if (fighterTugs.validity.valid) assert.ok(fields.tugResult.textContent.includes("完成 " + count/2 + " 组"));
    else assert.match(fields.tugResult.textContent, /2～30 之间的偶数/);
  }
});

test("the offline planner matches the full roster, solo bans, repeats and rotation", () => {
  const html = built("Guide");
  const {ideas, rows, timing} = JSON.parse(html.match(/<script id="records"[^>]*>([\s\S]*?)<\/script>/)[1]);
  assert.ok(rows.some(r => r.group === "可拿物品" && r.id === "bowl"));
  const jobCount = ideas.filter(i => i.job).length;
  assert.match(html, /<input id="wisp" type="checkbox" role="switch" checked \/>/);
  assert.match(html, /<input id="tarot" type="checkbox" role="switch" checked \/>/);
  assert.match(html, /<input id="gambler" type="checkbox" role="switch" checked \/>/);
  assert.match(html, /<input id="gunslinger" type="checkbox" role="switch" checked \/>/);
  assert.match(html, /<input id="exile" type="checkbox" role="switch" checked \/>/);
  assert.match(html, /<input id="allJobs" type="checkbox" role="switch" checked \/>/);
  assert.doesNotMatch(html, /id="slots"/);
  const presets = [...html.matchAll(/data-n="(\d+)"/g)].map(match => Number(match[1]));
  assert.equal(new Set(presets).size, presets.length);
  assert.ok(presets.includes(jobCount + 1));
  // Run the packaged draw functions without a DOM. A fixed stream keeps the roster sample reproducible.
  const source = html.slice(html.indexOf("const jobs = ideas.filter"), html.indexOf("function previewRotation("));
  let state = 14;
  const random = () => (state = (Math.imul(1664525, state) + 1013904223) >>> 0) / 2 ** 32;
  const run = new Function("ideas", "Math", "timing", source +
    "\nreturn {jobs, defaultJobs, teams, drawJobs, skillPool, wildcard, repeatable, jobRange, stylePool, styleOffer, styleTiming, chefCooldown, autoSlots, goalLockSeconds};");
  const {jobs, defaultJobs, teams, drawJobs, skillPool, wildcard, repeatable, jobRange, stylePool, styleOffer, styleTiming, chefCooldown, autoSlots, goalLockSeconds} =
    run(ideas, Object.assign(Object.create(Math), {random}), timing);
  assert.deepEqual(timing, {chef:[[7,30],[13,22]], lock:30, gambleMissDivisor:6, moleReportCost:50, moleReportCd:45});
  assert.ok(html.includes('id="roundTimes"'));
  const base = [30,29,27,26,25,23,22];
  const hunt = [24,24,24,24,24,23,22];
  const report = [45,43,41,39,37,35,33];
  const summary = [...html.matchAll(/<tr><th scope="row">(\d+) 只[^<]*<\/th><td>(\d+)<\/td><td>(\d+)<\/td><td>(\d+)<\/td><\/tr>/g)];
  assert.deepEqual(summary.map(m => m.slice(1).map(Number)), base.map((s, i) => [7+i, s, hunt[i], report[i]]));
  assert.deepEqual([1,7,8,9,10,11,12,13,31].map(n => chefCooldown(n, 45)),
    [45,45,43,41,39,37,35,33,33]);
  assert.deepEqual([0,1,2,3,4,5,6,7,8,9,10,15].map(n => autoSlots(n)),
    [0,1,1,1,2,2,2,3,3,4,4,6]);
  assert.deepEqual([0,1,7,8,15,31].map(n => goalLockSeconds(n)), [30,27,30,31,34,42]);
  assert.ok(html.includes("31 只鼠时锁定 " + goalLockSeconds(31) + " 秒"));
  for (let rats = 0; rats <= 31; rats++) {
    for (let configured = 0; configured <= 60; configured++) {
      const expected = !configured || !rats ? configured :
        Math.min(60, Math.max(1, Math.floor((configured * (53 + rats) + 30) / 60)));
      assert.equal(goalLockSeconds(rats, configured), expected);
    }
  }
  const ally = ideas.find(idea => idea.chefAlly);
  assert.equal(ally.name, "内鬼");
  assert.match(ally.play, /照常会饿、会死，也能复活.*魔术师能换到你.*傀儡师能拿你当替身/);
  assert.match(ally.counter, /死亡、复活和换人都不重置报点冷却/);
  assert.match(ally.counter, /进食只恢复饱食度，不缩短报点冷却/);
  assert.ok(!jobs.includes(ally) && !skillPool([wildcard], 2).includes(ally));
  const shepherd = stylePool(3).find(s => s.name === "牧羊人");
  const sentry = stylePool(2).find(s => s.name === "守望者");
  const listener = stylePool(2).find(s => s.name === "循声者");
  const cloak = stylePool(2).find(s => s.name === "隐行者");
  const hunter = stylePool(1).find(s => s.name === "追猎者");
  const allStyles = ideas.filter(idea => idea.chefStyle);
  const gunslinger = allStyles.find(s => s.name === "枪手");
  assert.equal(gunslinger.enabledByDefault, true);
  const exile = allStyles.find(s => s.name === "放逐者");
  assert.deepEqual(styleOffer(1, [exile]), [exile]);
  assert.equal(allStyles.length, 8);
  assert.deepEqual(stylePool(3), allStyles);
  assert.deepEqual(stylePool(3, allStyles).map(s => s.name).sort(), roles.filter(r => r.kind === "style").map(r => r.name).sort());
  for (const rats of [1, 2]) {
    assert.deepEqual(stylePool(rats), allStyles.filter(s => s !== shepherd));
    assert.deepEqual(styleOffer(rats, [shepherd]), []);
    assert.deepEqual(styleOffer(rats, [shepherd, exile]), [exile]);
  }
  assert.deepEqual(styleOffer(3, [shepherd]), [shepherd]);
  assert.match(html, /鼠数不足且只勾牧羊人时，厨师没有流派。开局后有人离队不重抽/);
  assert.deepEqual(styleOffer(1, [gunslinger]), [gunslinger]);
  assert.match(sentry.play, /它看见鼠就追，追到伸手够得着才抓住。.*抓住鼠才报警.*瞄准被扣的鼠.*默认 E/);
  assert.doesNotMatch(sentry.play + sentry.counter, /倒计时|看见[^。]*0\.6 秒/);
  assert.match(sentry.counter, /折返成功时.*仍扣着鼠.*直接抱住它/);
  assert.ok(hunter);
  const gambler = allStyles.find(s => s.name === "赌徒");
  assert.equal(gambler.enabledByDefault, true);
  assert.match(gambler.play, /预览不进冷却.*空圈或放圈后被打断.*收圈后.*1\/6，默认 5 秒.*进厨房后按完整冷却计时，默认 30 秒/);
  for (const [full, miss] of [[15, 2.5], [120, 20]]) {
    const timingText = styleTiming({...gambler, gambleCooldown: full}, 7);
    assert.ok(timingText.includes("1/6（" + miss + " 秒）") && timingText.includes("完整冷却（" + full + " 秒）"));
  }
  assert.match(gambler.counter, /只有圈内能被抽中的鼠.*「!」.*出圈.*一圈只响一次/);
  assert.match(gambler.play, /三只倒扣的碗.*按 E 揭碗.*自动放下碗.*2 秒内再按 E 抓鼠/);
  assert.doesNotMatch(gambler.play, /A、S、D|1、2、3|猜中就抓/);
  assert.match(gambler.counter, /WASD.*碗.*动/);
  assert.ok(stylePool(1).includes(gambler));
  assert.deepEqual(styleOffer(1, [gambler]), [gambler]);
  for (const n of [1, 2, 3, 10]) {
    for (const enabled of [undefined, allStyles]) {
      const offer = styleOffer(n, enabled);
      assert.equal(offer.length, 3);
      assert.equal(new Set(offer).size, offer.length);
      assert.ok(offer.every(style => stylePool(n, enabled).includes(style)));
    }
  }
  assert.ok(!stylePool(3).includes(ally));
  for (let n = 1; n <= 31; n++) {
    const index = Math.max(0, Math.min(6, n - 7));
    const seconds = base[index];
    assert.equal(chefCooldown(n), seconds);
    assert.equal(styleTiming(shepherd, n), "内鬼死亡或掉线后才能换人。报点基础冷却 " + report[index] + " 秒，换人接着倒数。每次报点消耗 50% 饱食度，报空就标记自己。进食不缩短冷却。报点后默认 3 秒内可传送一次");
    assert.equal(styleTiming(sentry, n), "默认个人冷却 " + seconds + " 秒");
    assert.equal(styleTiming(listener, n), "首声冷却 " + seconds + " 秒，敲出第二声后共 " + (seconds+5) + " 秒");
    assert.match(styleTiming(cloak, n), /渐隐不减速.*30%.*35%.*短冲 1 秒.*50%.*完全显形后冷却 8 秒/);
    assert.equal(styleTiming(hunter, n), "基础冷却 " + seconds + " 秒，发动时已关至少 2 只鼠则为 " + hunt[index] + " 秒");
    assert.equal(styleTiming(gunslinger, n), "召回手枪冷却 90 秒，决斗冷却 " + seconds + " 秒，两招各自计时");
    assert.equal(styleTiming(gambler, n), "只预览不进冷却。空圈或放圈后被打断，收圈后等本局猜碗冷却的 1/6（5 秒）。进厨房后开始完整冷却（30 秒）");
  }
  const mask = jobs.find(r => r.name === "傀儡师");
  assert.equal(jobs.length, 11);
  assert.deepEqual(teams.map(team => team.length), [3, 4, 4]);
  const wisp = jobs.find(r => r.name === "幽影");
  assert.equal(wisp.job.group, "游侠");
  assert.equal(wisp.job.enabledByDefault, true);
  const withoutWisp = jobs.filter(r => r !== wisp);
  const tarot = jobs.find(r => r.name === "塔罗师");
  const original = defaultJobs.filter(r => r !== tarot);
  const nine = original.filter(r => r !== wisp);
  assert.equal(tarot.job.group, "支援");
  assert.match(tarot.job.action, /0\.25 米.*鼠身/);
  assert.match(tarot.job.effect, /首次死亡后.*愚者.*冷却.*再试/);
  assert.match(tarot.play, /老鼠、内鬼和幽灵都能看牌。内鬼也会受到牌的影响。厨师看不到牌/);
  assert.match(tarot.counter, /活鼠默认初抽概率.*愚者 4%/);
  assert.match(tarot.play, /两鼠中心相距不超过 0\.25 米.*鼠身.*离得更远就给自己抽/);
  assert.match(tarot.play, /首次死亡后.*立即按 F.*默认 2%.*愚者.*抽牌冷却.*再按 F.*复活或结算.*第二次死亡/);
  assert.match(built("Guide"), /主观分类，正面 24%、负面 24%、看局势 48%、空牌 4%/);
  assert.match(tarot.practice, /房主在「老鼠 → 塔罗师」调整.*0%.*100%/);
  assert.match(tarot.counter, /高塔.*厨师仍会收到现场警报/);
  assert.match(tarot.play, /替队友抽牌.*目标 · 玩家名/);
  assert.match(tarot.play, /谁给谁抽牌.*实际生效的对象姓名.*只有配对双方.*正数.*舍入为 0/);
  assert.match(html, /平分后你多了 10 点.*平分后你少了 10 点.*现在一样饱/);
  assert.doesNotMatch(html, /__LOVERS_|平分后你[多少]了 [+-]/);
  const reveal = find("tarot.draw").atoms.find(atom => atom.op === "reveal_card");
  assert.match(reveal.effect, /鼠队、内鬼和普通幽灵都能看牌.*厨师看不到.*谁给谁抽.*只有配对双方/);
  assert.match(tarot.counter, /没有搭档时补抽.*教皇在笼内外都能开门.*没有有效牌时不出牌，不扣冷却.*14 张中等概率/);
  assert.match(tarot.practice, /按 T 选牌.*每次随机抽牌/);
  assert.equal(tarot.job.enabledByDefault, true);
  assert.ok(!tarot.job.repeatable);
  assert.deepEqual(drawJobs(1, 1, false, [tarot]), [tarot]);
  assert.deepEqual(drawJobs(12, 0, true, [tarot]), [tarot]);
  assert.ok(skillPool([wildcard], 1).includes(tarot));
  assert.ok(!skillPool([wildcard, tarot], 2).includes(tarot));
  assert.ok(!skillPool([wildcard], 2, original).includes(tarot));
  assert.deepEqual(defaultJobs, jobs);
  assert.equal(defaultJobs.length, 11);
  assert.equal(drawJobs(12, jobCount, false).length, 11);
  assert.equal(drawJobs(12, jobCount, false, nine).length, 9);
  assert.equal(drawJobs(12, jobCount, false, withoutWisp).length, 10);
  assert.deepEqual(drawJobs(1, 1, false, [wisp]), [wisp]);
  assert.deepEqual(drawJobs(12, 0, true, [wisp]), [wisp]);
  assert.equal(jobRange(wisp, 10, 9, false, withoutWisp), "已关");
  assert.ok(!skillPool([wildcard], 1, withoutWisp).includes(wisp));
  assert.ok(skillPool([wildcard], 1, jobs).includes(wisp));
  assert.ok(!skillPool([wildcard, wisp], 2, jobs).includes(wisp));
  const fighter = jobs.find(r => r.name === "格斗家");
  assert.equal(fighter.job.group, "先锋");
  assert.deepEqual(drawJobs(1, 1, false, [fighter]), [fighter]);
  assert.deepEqual(drawJobs(12, 0, true, [fighter]), [fighter]);
  assert.ok(skillPool([wildcard], 1).includes(fighter));
  assert.ok(!skillPool([wildcard, fighter], 2).includes(fighter));
  const full = drawJobs(15, 0, true, nine);
  assert.ok(!full.includes(wisp));
  for (const job of nine)
    assert.equal(full.filter(r => r === job).length, job.job.repeatable ? 3 : 1);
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
  for (const [enabled, prefix] of [
    [nine, ""], [original, "含幽影，"], [withoutWisp, "仅含塔罗师，"], [jobs, "默认十一职，"]
  ]) {
    for (const [all, label] of [[false, "按名额分配，名额充足"], [true, "全员职业"]]) {
      const title = prefix + label;
      const line = manual.split(/\r?\n/).find(row => row.startsWith("| " + title + " |"));
      const counts = line.split("|").slice(2, -1).map(Number);
      assert.equal(counts.length, enabled.length);
      for (let rats = 1; rats <= enabled.length; rats++) {
        const seen = new Set();
        for (let i = 0; i < 16384; i++) {
          const roster = drawJobs(rats, all ? 0 : jobCount, all, enabled);
          assert.equal(new Set(roster).size, rats);
          if (rats === 1) assert.ok(!roster[0].job.needsTeammate);
          seen.add(roster.map(r => r.name).sort().join(","));
        }
        assert.equal(seen.size, counts[rats - 1], title + " " + rats);
        for (const job of enabled) {
          const present = Array.from(seen, names => names.split(",").includes(job.name));
          const range = present.every(Boolean) ? "1" : present.some(Boolean) ? "0～1" : "0";
          assert.equal(jobRange(job, rats, rats, all, enabled), range, job.name + " " + rats);
        }
      }
    }
    for (let rats = enabled.length; rats <= 31; rats++) {
      const roster = drawJobs(rats, 0, true, enabled);
      assert.equal(roster.length, rats);
      for (const job of enabled) {
        const count = roster.filter(r => r === job).length;
        assert.ok(jobRange(job, rats, rats, true, enabled).split("～").map(Number).includes(count));
        if (!job.job.repeatable) assert.equal(count, 1);
      }
    }
  }
});

test("zero effect is zero even if used, a paid miss is not a rejected cast", () => {
  assert.deepEqual(points("shaman.thunder"), [8, 5, 0]);
  assert.equal(find("shaman.thunder").cases[2].used, true);
  assert.deepEqual(points("mole.report").slice(-2), [0, 0]);
  assert.deepEqual(find("mole.report").cases.slice(-2).map(c => c.used), [true, false]);
  assert.deepEqual(points("glider.glide"), [8, 6, 8, 6, 0]);
  assert.deepEqual(points("scout.scan"), [10, 8, 7, 0]);
  const draw = find("tarot.draw");
  assert.match(draw.trigger, /默认初抽概率.*愚者 4%/);
  assert.match(draw.atoms.find(a => a.op === "draw_card").effect, /「老鼠 → 塔罗师」设定初抽分布.*0% 只禁直抽.*100%.*条件不满足/);
  assert.deepEqual(points("tarot.draw"), [6, 0, 6, 0, 0, 0, 6, 0, 0]);
  assert.deepEqual(find("tarot.draw").cases.map(c => c.used), [...Array(8).fill(true), false]);
  assert.deepEqual(points("gambler.guess"), [9, 7, 4, 0, 0, 0]);
  const guess = find("gambler.guess");
  assert.deepEqual(guess.cases.map(c => c.used), [true, true, true, true, true, false]);
  assert.match(guess.cases[4].name, /空圈.*打断/);
  assert.match(guess.cases[5].name, /预览/);
  assert.deepEqual(points("medium.project"), [9, 9, 9, 9, 0]);
});

test("fading changes appearance once and a bait alert is a single fixed point", () => {
  assert.deepEqual(points("wisp.fade"), [6, 6, 0, 0, 0]);
  assert.deepEqual(points("poison.alert"), [5, 0, 0]);
  assert.deepEqual(find("poison.alert").cases.map(c => c.used), [true, true, false]);
  const changed = structuredClone(model);
  changed.types.pose.points = 2;
  changed.types.point.points = 3;
  assert.deepEqual(points("wisp.fade", changed), [7, 7, 0, 0, 0]);
  assert.deepEqual(points("poison.alert", changed), [6, 0, 0]);
  for (const [id, result] of [["wisp.fade", "pose"], ["poison.alert", "point"]]) {
    const move = find(id);
    assert.equal(Budget.score(model, move, move.cases[0], result).value, 0);
  }
});

test("the sentry's alarm is local and its return is optional, with a capped second result", () => {
  const id = "scarecrow.double", m = find(id);
  assert.match(m.trigger, /走近瞄准被扣的鼠，按交互键接手/);
  assert.match(m.atoms.find(atom => atom.op === "return_to_double").effect,
    /成功落地时直接抱住仍被扣留的鼠.*未扣住鼠时只移动守望者/);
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

test("a partial struggle earns no escape points and each move has its own cooldown", () => {
  const r = structuredClone(actor("fighter")), [burst,escape] = r.moves;
  assert.deepEqual(points("fighter.escape"), [9, 0, 0]);
  assert.deepEqual(escape.cases.map(c => c.used), [true, false, false]);
  assert.deepEqual(escape.groups.process, ["shake", "reset_progress"]);
  assert.equal(Budget.peak(model, r), 9);
  Budget.adjust(r, escape, "F", 0);
  assert.equal(burst.budget.F, 1);
  assert.equal(Budget.peak(model, r), 8);
  const [head,...rows] = Budget.table(model, [r]);
  const attempts = rows.filter(row => row[head.indexOf("动作 ID")] === escape.id);
  assert.deepEqual(attempts.map(row => row[head.indexOf("局面分")]), [8, 0, 0]);
  assert.deepEqual(attempts.map(row => row[head.indexOf("角色上限")]), [8, 8, 8]);
  assert.deepEqual(attempts.map(row => row[head.indexOf("发动")]), ["是", "否", "否"]);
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

test("bait alert exports keep the optional poison speed separate", () => {
  const [header, ...cases] = Budget.table(model, [actor("poison")]);
  assert.ok(cases.length > 0);
  for (const row of cases) {
    assert.match(row[header.indexOf("触发")], /毒饵警报和快速下药默认开启，可分别关闭/);
    assert.match(row[header.indexOf("代价")], /原版下药需 3 秒.*全员同版且开启「快速下药」后，按住左键 0\.8 秒下药/);
  }
  assert.doesNotMatch(Budget.csv([header, ...cases]), /职业局关闭毒饵警报时，下药仍需 0\.8 秒/);
});

test("active hunt and trap estimates and CSV use the edited prices", () => {
  assert.match(find("hunter.hunt").reason, /沿用原设计估值，实际影响待实测/);
  const hunt = find("hunter.hunt");
  const reports = hunt.cases.filter(c => c.results.includes("point"));
  assert.equal(reports.length, 8);
  assert.deepEqual(points("hunter.hunt"), [...Array(15).fill(8), 6, 8, 6, 6, 0, 0]);
  assert.deepEqual(Budget.score(model, hunt, reports[0]), {direct:10, primary:2, extra:2, value:8});
  assert.equal(Budget.score(model, hunt, reports.at(-1), "point").value, 6);
  assert.deepEqual(points("trap.set"), [7, 5, 5, 5, 0, 0, 0, 0]);
  const changed = structuredClone(model);
  changed.types.trail.points = 4;
  changed.types.rearm.points = 5;
  assert.deepEqual(points("hunter.hunt", changed), [...Array(15).fill(10), 8, 8, 6, 6, 0, 0]);
  assert.deepEqual(points("trap.set", changed), [10, 8, 8, 5, 0, 0, 0, 0]);
  const sample = actor("trap");
  const [keys, first] = Budget.table(changed, [sample]);
  assert.equal(first[keys.indexOf("局面分")], 10);
  assert.equal(first[keys.indexOf("角色上限")], 10);
  const [head, ...atoms] = Budget.atomTable(changed, [sample]);
  assert.equal(atoms.find(row => row[head.indexOf("类型 ID")] === "rearm")[head.indexOf("组内基准点（仅首行）")], 5);
});

test("five decoys count once and scout vigilance is independent of active scan", () => {
  assert.deepEqual(points("trickster.decoy"), [7, 5, 5, 0]);
  const decoy = find("trickster.decoy");
  assert.match(decoy.trigger, /放出 5 只假身.*连同真身共 6 只.*最多放出 5 只同款假碗/);
  assert.ok(decoy.groups.decoy.includes("copy_bowl"));
  assert.deepEqual(decoy.cases[2].results, ["decoy"]);
  assert.deepEqual(Budget.score(model, decoy, decoy.cases[0]), {direct:5, primary:3, extra:2, value:7});
  const scout = structuredClone(actor("scout"));
  const [scan, alert] = scout.moves;
  assert.deepEqual(points("scout.alert"), [4, 0, 0]);
  assert.equal(Budget.peak(model, scout), 10);
  Budget.adjust(scout, alert, "F", 0);
  assert.equal(scan.budget.F, 2);
  assert.equal(Budget.peak(model, scout), 10);
});

test("a teammate takes the grab while a corpse or a real item prevents a live capture", () => {
  const id = "puppeteer.mask", move = find(id);
  const [liveRun, deadRun, live, dead, itemRun, item, released, rejected] = move.cases;
  assert.deepEqual(points(id), [8, 9, 7, 8, 9, 8, 3, 0]);
  assert.ok(move.groups.shield.includes("transfer_prop"));
  assert.ok(move.groups.push.includes("lift_bowl") && !move.groups.shield.includes("lift_bowl"));
  assert.equal(Budget.peak(model, actor("puppeteer")), 9);
  for (const [run, still] of [[liveRun, live], [deadRun, dead], [itemRun, item]]) {
    assert.deepEqual(Budget.score(model, move, run, "push"), Budget.score(model, move, still));
    assert.equal(Budget.score(model, move, run).extra, 2);
  }
  assert.equal(released.used, true);
  assert.equal(rejected.used, false);
  assert.equal(Budget.score(model, move, live, "redirect").value, 3);
  assert.equal(Budget.score(model, move, dead, "shield").value, 3);
  assert.deepEqual(Budget.score(model, move, released), {direct:1, primary:1, extra:0, value:3});
  for (const c of [liveRun, deadRun, live, dead, itemRun, item, released]) {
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
  assert.deepEqual(points(id, rules), [8, 6, 7, 4, 6, 4, 3, 0]);
});

test("recall is independent from duels and does not create ammunition", () => {
  const gun = structuredClone(actor("gunslinger"));
  const [duel, recall] = gun.moves;
  assert.deepEqual(points("gunslinger.recall"), [5, 0]);
  assert.equal(Budget.peak(model, gun), 6);
  assert.deepEqual(recall.cases[0].results, ["retrieve"]);
  assert.equal(Budget.score(model, recall, recall.cases[0], "retrieve").value, 0);
  Budget.adjust(gun, recall, "F", 2);
  assert.equal(duel.budget.F, 1);
  assert.equal(Budget.peak(model, gun), 7);
  const changed = structuredClone(model);
  changed.types.ammo.points = 5;
  assert.deepEqual(points(recall.id, changed), points(recall.id));
});

test("only a duel win adds ammunition, a dropped item counts even if the chef loses", () => {
  const id = "gunslinger.duel", move = find(id);
  assert.deepEqual(points(id), [6, 4, 4, 0, 0]);
  assert.deepEqual(move.cases.map(c => c.used), [true, true, true, true, false]);
  const [lastHit, hit, miss] = move.cases;
  assert.deepEqual(Budget.score(model, move, lastHit, "ammo"), Budget.score(model, move, miss));
  assert.deepEqual(Budget.score(model, move, lastHit, "drop"), Budget.score(model, move, hit));
  const changed = structuredClone(model);
  changed.types.ammo.points = 1;
  assert.deepEqual(points(id, changed), [5, 3, 4, 0, 0]);
  assert.deepEqual(points("shaman.thunder", changed), points("shaman.thunder"));
});

test("recruitment, jumping to a fixed point and the mole's report are scored separately", () => {
  assert.deepEqual(points("shepherd.recruit"), [8, 0]);
  assert.deepEqual(points("shepherd.jump"), [6, 0, 0]);
  assert.deepEqual(find("shepherd.jump").cases.map(c => c.used), [true, false, false]);
  assert.equal(Budget.peak(model, actor("shepherd")), 8);
  assert.deepEqual(points("mole.report"), [4, 0, 0]);
  assert.deepEqual(find("mole.report").cases.map(c => c.used), [true, true, false]);
  const rules = structuredClone(model);
  rules.types.point.points = 1;
  assert.deepEqual(points("mole.report", rules), [3, 0, 0]);
  assert.deepEqual(points("shepherd.recruit", rules), points("shepherd.recruit"));
  assert.deepEqual(points("shepherd.jump", rules), points("shepherd.jump"));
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
  assert.deepEqual(points("fighter.escape", rules),[8,0,0]);
  assert.deepEqual(points("fighter.stamina", rules), points("fighter.stamina"));
  assert.deepEqual(points("magician.swap", rules), points("magician.swap"));
});

test("capped secondary effects are still visible, zero marginal change is possible", () => {
  const move = find("hunter.hunt");
  const [full] = move.cases.filter(c => c.results.length === 5);
  const score = Budget.score(model, move, full);
  assert.deepEqual(score, {direct:10,primary:2,extra:2,value:8});
  const group = Budget.breakdown(model, move, full);
  for (const key of full.results) {
    assert.equal(Budget.score(model, move, {...full, results: full.results.filter(x => x !== key)}).value, score.value, key);
    assert.equal(group.find(x=>x.key===key).delta,0);
  }
  // The stun, the ban on grabbing and the rat's own protection start together and count as one result.
  const escape = find("fighter.escape");
  assert.deepEqual(Budget.score(model, escape, escape.cases[0]), {direct:7,primary:5,extra:2,value:9});
  assert.equal(Budget.breakdown(model, escape, escape.cases[0]).find(x=>x.key==="disarm").ops.length,3);
});

test("choosing one of several moves cannot add free power; a rotating seat has no fixed rating", () => {
  const ru = structuredClone(actor("fighter"));
  const [a,b] = ru.moves;
  assert.equal(Budget.peak(model,ru),9);
  assert.equal(Budget.peak(model,{moves:[a,a]}),7);
  assert.equal(Budget.peak(model,actor("wildcard")),null);
  assert.deepEqual(points("wildcard.rotate"),[0]);
  Budget.adjust(ru,b,"F",0);
  assert.equal(a.budget.F,1);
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

test("both reserve actions export the current waiting times, budgets and ceilings", () => {
  const [head, ...rows] = Budget.table(model, [actor("scout"), actor("medium")]);
  const csv = Budget.csv([head, ...rows]);
  for (const [action, peak, reason, cost] of [
    ["scout.scan", 10, "6 + 1.5 × 6 = 15 秒", "收起 6 秒后开始回充"],
    ["medium.project", 9, "0 + 4 × 3 = 12 秒", "回充等待默认 0 秒"]
  ]) {
    const scenarios = rows.filter(row => row[head.indexOf("动作 ID")] === action);
    assert.equal(scenarios.length, find(action).cases.length);
    for (const row of scenarios) {
      assert.equal(row[head.indexOf("使用机会")], 2);
      assert.equal(row[head.indexOf("角色上限")], peak);
      assert.ok(row[head.indexOf("归并理由")].includes(reason));
      assert.ok(row[head.indexOf("代价")].includes(cost));
    }
    assert.ok(csv.includes(reason) && csv.includes(cost));
  }
  const ledger = Budget.csv(Budget.atomTable(model, [actor("scout"), actor("medium")]));
  assert.ok(ledger.includes("每 6 秒补 1 秒") && ledger.includes("回充等待默认 0 秒"));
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
