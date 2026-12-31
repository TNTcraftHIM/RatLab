**v57** · Plugins 0.0.57 · Windows x64 · Rat Game Build 27255890

中文说明在后半部分。

> **【待填 · TO FILL IN】不同电脑经 Steam 完整打一局的结果，中英各一句。The result of a full Steam round between different PCs, one sentence in each language.**

## English

**One chef, a kitchen full of rats.** Rat Lab is an unofficial mod for [Rat Game](https://store.steampowered.com/app/3347910/Rat_Game/) on Steam. It adds roles for both sides, new tasks and changed restaurants to Versus mode. This is the first public release.

### Install

Everyone in the lobby needs the mod, and everyone needs the same version. Download `RatLab-v57-WithMaps.zip` below, then follow the [install guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.en.md). The mod loader is included. The two "Source code" archives don't contain the plugins.

### What it adds

- **11 rat roles and 8 chef styles.** The Magician swaps places with a teammate, even while held. The Gambler guesses which of three bowls hides a rat. The Shepherd recruits a rat that wins with the chef. [All roles](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.md)
- **Skills you have to aim.** The Gunslinger fires a laser only the chef can see, and the rat it touches is pulled into a duel. The Exiler drops a ring of light on the floor, and a rat inside it is sent to a trial.
- **Away signs.** While someone is away for a duel, the bowls or a trial, a yellow wet-floor sign stands where they were.
- **Poisoned traps & Move cage bar.** The chef can coat a trap with poison—a caught rat can't treat itself, and by default dies unless a teammate treats it within 45s. A permanent bottom-left **Move cage** bar above the chef's style bar shows its key, ready or hands-full state, and cooldown refill.
- **5 extra tasks & shuffled sites.** Run both microwaves at once, clog both toilets, steal both the ring and the reserved sign, blow out and relight the long-table candles, or **pull 20 paper towels** from the restroom dispenser (several rats can help, and every pull reveals the spot to the chef). Regular task sites move around too, and the phone number is new every round.
- **15 rearranged restaurants.** Play layouts like Open Kitchen and Gravity Hall, or hand-pick twist maps: **Sinking Bistro** (a tilted dining hall where water rises southward as tasks finish—rats float, dive underwater or jump onto tables while the chef wades without slowing down), **Unfinished Diner** (a crack splits the hall, turning one half into raw grey-and-white untextured clay where rats run straight through furniture while the chef goes around, swapping halves every 24s), and **Blood Moon** (looks like the regular restaurant until thunder plunges the lights out as red moonlight streams through the windows and floating candles appear overhead). [All layouts](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.md)
- **Vanilla-style Tab floor plan & cleaner HUD alerts.** Rearranged tables, added rooms and new walls match the original hand-drawn Tab map style, and rat location marks appear as quieter compact native `!` alerts distinct from full alarms.
- **Short games for 2–4 players.** Small maps with two tasks. You can draw your own, and only the host needs the file.
- **One settings board.** The host presses **F8** in the lobby. The six tabs are Match, Rats, Chef, Tasks, Maps and Players. With everything off, you get the original rules.
- **Write your own roles.** Other mods can add rat roles and chef styles. [Modding guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/modding.en.md)

### Not tested yet

- A full lobby of 16 players
- Voice chat
- Poisoned traps across different PCs (only tested on one PC so far)
- **Sinking Bistro** and **Unfinished Diner** in multiplayer (only tried in solo practice so far), and **Blood Moon**, **Mirror Hall** and **Closing Time** across different PCs
- Whether the current numbers are fair with real players
- Installing through a mod manager
- Other mods running alongside Rat Lab

### Good to know

- Rat Lab compares versions when a round starts. If someone is missing the mod or has another version, that round uses the original roles and tasks.
- While roles, new tasks or map changes are on, nobody can join midway. A player who disconnects can't return to that round.
- Rounds on a changed restaurant or a small map don't unlock achievements or hats.

### Files

| File | What it is |
| --- | --- |
| `RatLab-v57-WithMaps.zip` | The mod. Six plugins and the mod loader |
| `room-editor.html` | Map editor. Download it and open it in a browser |
| `ScreenedHatch.room`, `SplitDining.room` | Two sample maps. The [map guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.md#draw-your-own) says how to play them |
| `SHA256SUMS.txt` | SHA-256 of the four files above |

### Feedback and credits

Report problems on [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues). Include the version, the map, the number of players, whether you hosted and how to reproduce it. Remove names, account IDs, lobby IDs and local paths from any log you paste.

Made by **TNTcraft (@TNTcraftHIM)**. Rat Lab's own plugins and documentation are under the [MIT License](https://github.com/TNTcraftHIM/RatLab/blob/main/LICENSE). `RatLab-v57-WithMaps.zip` also bundles **BepInEx 5.4.23.5 (MIT)** and **UnityDoorstop 4.5.0 (LGPL 2.1)** under their own licenses, with full third-party notices and the Doorstop source archive in `RatLab-Docs/`. This is a fan-made mod with no connection to Sokpop Collective or Valve. Generative AI helped with the code, writing, translations and art.

## 中文

**一名厨师，一窝老鼠。** Rat Lab 是 Steam 游戏 [Rat Game](https://store.steampowered.com/app/3347910/Rat_Game/) 的非官方模组，给对抗模式加上双方的职业、新任务和会变样的餐厅。这是第一个公开版本。

### 怎么装

房间里每个人都要装，而且要装同一个版本。在下面下载 `RatLab-v57-WithMaps.zip`，照[安装说明](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.md)装好。加载器已经在里面。两个「Source code」压缩包里没有插件。

### 有什么

- **11 种老鼠职业，8 种厨师流派。** 魔术师和队友换位，被抱着也行。赌徒在三只碗里猜哪只藏着老鼠。牧羊人策反一只老鼠，让它和厨师一起赢。[全部职业](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.zh-CN.md)
- **要瞄准的技能。** 枪手射出一道只有厨师看得见的激光，碰到的老鼠被拉进决斗。放逐者在地上放一个光圈，圈里的老鼠被送去闯关。
- **暂离牌。** 有人去决斗、猜碗或闯关时，原地立着一块黄色地滑牌。
- **药夹与搬笼条。** 厨师可以给鼠夹抹药，被夹中的老鼠自己治不了，默认 45 秒内没有队友来治就会死。厨师左下角流派条上方常驻「搬笼」状态条，随时显示按键、就绪或需要空手，以及冷却回充进度。
- **5 项额外任务与随机点位。** 同时开两台微波炉、把男女厕马桶都堵上、把戒指和预订牌一起偷回窝里、吹灭长桌蜡烛再点回来，或者**去洗手间抽纸**（在抽纸架抽满 20 张纸，几只鼠可以一起抽，每抽一张都会向厨师暴露位置）。原版任务也会换地方，电话号码每局重抽。
- **15 张餐厅重排图。** 除了开放厨房、失重厅等布局，还可以手选特色主题图：**沉船餐厅**（餐厅向北倾斜，每完成一项任务水位往南漫涨，老鼠能浮游、下潜或跳上餐桌，厨师蹚水不减速）、**没画完的餐厅**（裂缝把前厅劈成两半，一半变成无贴图的灰白白模，老鼠能直接穿过家具而厨师得绕行，每 24 秒两半对调）和**血月烛海**（平时如常，打雷时全厅灯灭，红月照进窗户、头顶亮起浮烛）。[全部布局](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.zh-CN.md)
- **手绘风 Tab 平面图与清爽局内提示。** 重排后的桌椅、新增墙面和扩建房间在 Tab 平面图上沿用原版手绘风格；老鼠暴露位置改为更轻巧的原版「！」小标记，不再和任务警报混淆，状态文字也更精简。
- **2～4 个人的短局。** 小地图，只有两项任务。还能自己画一张，只要房主有文件就行。
- **设置都在一张板上。** 房主在大厅按 **F8**，六个页签是本局、老鼠、厨师、任务、地图和玩家。全部关掉，规则就和原版一样。
- **可以写自己的职业。** 别的模组能加老鼠职业和厨师流派。[模组作者指南](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/modding.md)

### 还没测过

- 16 人满房
- 语音
- 药夹跨电脑联机（目前只在单台电脑上测过）
- 「沉船餐厅」和「没画完的餐厅」联机（目前只在单人练习里试过），以及「血月烛海」「盗梦镜厅」「打烊搬家」的跨电脑联机
- 现在的数值对真人玩家公不公平
- 用模组管理器安装
- 和其他模组一起用

### 先知道这些

- 开局时模组会核对版本。有人没装或版本不同，这一局就用原版的角色和任务。
- 开了职业、新任务或地图变化，就不能中途加入。掉线的人这一局回不来。
- 用了改过的餐厅或小地图，这一局不解锁成就和帽子。

### 附件

| 文件 | 是什么 |
| --- | --- |
| `RatLab-v57-WithMaps.zip` | 模组本体，六个插件和加载器 |
| `room-editor.html` | 地图编辑器，下载后用浏览器打开 |
| `ScreenedHatch.room`、`SplitDining.room` | 两张示例地图，玩法见[地图手册](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.zh-CN.md#画一张自己的图) |
| `SHA256SUMS.txt` | 上面四个文件的 SHA-256 |

### 反馈和署名

遇到问题到 [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues) 反馈。写明版本、地图、人数、你是不是房主，还有怎么重现。贴日志前先去掉昵称、账号、房间号和本机路径。

作者 **TNTcraft (@TNTcraftHIM)**。Rat Lab 自己的插件和文档采用 [MIT 许可证](https://github.com/TNTcraftHIM/RatLab/blob/main/LICENSE)。`RatLab-v57-WithMaps.zip` 还随包附带按各自许可分发的 **BepInEx 5.4.23.5（MIT）** 和 **UnityDoorstop 4.5.0（LGPL 2.1）**，完整的第三方声明与 Doorstop 源码归档放在 `RatLab-Docs/` 中。这是玩家自己做的模组，和 Sokpop Collective、Valve 都没有关系。代码、文案、翻译和美术都有生成式 AI 参与。
