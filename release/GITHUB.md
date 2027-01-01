**v57** · Plugins 0.0.57 · Windows x64 · Rat Game Build 27255890

中文说明在后半部分。

> **【待填 · TO FILL IN】不同电脑经 Steam 完整打一局的结果，中英各一句。The result of a full Steam round between different PCs, one sentence in each language.**

## English

**One chef, a kitchen full of rats.** Rat Lab is an unofficial mod for [Rat Game](https://store.steampowered.com/app/3347910/Rat_Game/) on Steam. It adds roles for both sides, new tasks and changed restaurants to Versus mode. This is the first public release.

### Install

Everyone in the lobby needs the mod, and everyone needs the same version. Download `RatLab-v57-WithMaps.zip` below, then follow the [install guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.en.md). The mod loader is included. The two "Source code" archives don't contain the plugins.

If you use a mod manager, update through it and skip the manual install. For a manual upgrade, close the game and back up your plugins and settings outside the game folder. Move duplicate Rat Lab DLLs and any old `RatLab.dll` or `RatLab.Multiplayer.dll` there too. If you used the old Multiplayer plugin, set your player limit again after upgrading.

Already installed BepInEx 5.4.23.5 for Windows x64 manually? Copy just the six DLLs from `BepInEx/plugins/` into the matching folder. If you replace the loader, back up any custom `doorstop_config.ini` first.

### What it adds

- **11 rat roles and 8 chef styles.** The Magician swaps places with a teammate, even while held. The Gambler guesses which of three bowls hides a rat. The Shepherd recruits a rat that wins with the chef. [All roles](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.md)
- **Skills you have to aim.** The Gunslinger fires a laser only the chef can see, and the rat it touches is pulled into a duel. The Exiler drops a ring of light on the floor, and a rat inside it is sent to a trial.
- **Away signs.** While someone is away for a duel, the bowls or a trial, a yellow wet-floor sign stands where they were.
- **Poisoned traps and a movable cage.** The chef can coat a trap with poison. A caught rat can't treat itself, and by default it dies after 45 seconds unless a teammate helps. The chef can also move the empty cage somewhere else.
- **5 extra tasks.** Run both microwaves at once, clog both toilets, steal the ring and the reserved sign, relight the long-table candles, or pull 20 paper towels. The regular task sites move around too, and the phone number is new every round.
- **8 rearranged restaurants.** In **Different Every Night**, every round opens with a different restaurant—rearranged tables, swapped back rooms, or an extra room. The **Sinking Bistro** tilts like a ship, and the water rises with every finished task. A crack splits the **Unfinished Diner**, and rats run straight through the furniture on the blank half. In the **Blood Moon**, thunder puts out the lights and turns the moon red. [All layouts](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.md)
- **Short games for 2–4 players.** Small maps with two tasks. You can draw your own, and only the host needs the file.
- **One settings board.** The host presses **F8** in the lobby. The six tabs are Match, Rats, Chef, Tasks, Maps and Players. The player limit and cage rescue rules have separate controls.
- **Write your own roles.** Other mods can add rat roles and chef styles. [Modding guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/modding.en.md)

### Not tested yet

- A full lobby of 16 players
- Voice chat
- Poisoned traps across different PCs (only tested on one PC so far)
- **Sinking Bistro**, **Unfinished Diner**, **Blood Moon**, **Mirror Hall** and **Closing Time** across different PCs (tested with two copies of the game on one PC)
- Whether the current numbers are fair with real players
- Installing through a mod manager
- Other mods running alongside Rat Lab

### Good to know

- If the API or Advanced version check fails at the start, that round uses the original roles and tasks.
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

用管理器的就在管理器里更新，别再手装。手动升级前先退出游戏，把插件和设置备份到游戏目录外，再把重复的 Rat Lab 插件和旧版 `RatLab.dll`、`RatLab.Multiplayer.dll` 也移出去。用过旧版独立人数插件的，升级后记得重新设置人数上限。

已经手装 BepInEx 5.4.23.5 Windows x64 的，只需把包内 `BepInEx/plugins/` 下的六个 DLL 复制到游戏的同名目录。要覆盖加载器时，先备份改过的 `doorstop_config.ini`。

### 有什么

- **11 种老鼠职业，8 种厨师流派。** 魔术师和队友换位，被抱着也行。赌徒在三只碗里猜哪只藏着老鼠。牧羊人策反一只老鼠，让它和厨师一起赢。[全部职业](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.zh-CN.md)
- **要瞄准的技能。** 枪手射出一道只有厨师看得见的激光，碰到的老鼠被拉进决斗。放逐者在地上放一个光圈，圈里的老鼠被送去闯关。
- **暂离牌。** 有人去决斗、猜碗或闯关时，原地立着一块黄色地滑牌。
- **药夹和搬笼。** 厨师可以给鼠夹抹药。被夹中的老鼠自己治不了，默认 45 秒内没有队友来治就会死。厨师还能把空笼子搬到别处。
- **5 项额外任务。** 同时开两台微波炉、堵上男女厕的马桶、偷走戒指和预订牌、吹灭长桌蜡烛再点回来，或者抽 20 张纸。原版任务也会换地方，电话号码每局重抽。
- **8 张重排餐厅。** **每晚都不一样**让每局开门，餐厅都和上次不一样。桌椅换了位置，房间对调，或者多出一间房。**沉船餐厅**像船一样斜着下沉，每做完一项任务，水就涨一截。**没画完的餐厅**被一道裂缝劈成两半，白的那半，老鼠能直接穿过家具。**血月烛海**一打雷就灭灯，月光变成血红色。[全部布局](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.zh-CN.md)
- **2～4 个人的短局。** 小地图，只有两项任务。还能自己画一张，只要房主有文件就行。
- **设置都在一张板上。** 房主在大厅按 **F8**，六个页签是本局、老鼠、厨师、任务、地图和玩家。人数上限和开笼规则可以单独调。
- **可以写自己的职业。** 别的模组能加老鼠职业和厨师流派。[模组作者指南](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/modding.md)

### 还没测过

- 16 人满房
- 语音
- 药夹跨电脑联机（目前只在单台电脑上测过）
- 「沉船餐厅」「没画完的餐厅」「血月烛海」「盗梦镜厅」「打烊搬家」的跨电脑联机（在一台电脑上开两份游戏试过）
- 现在的数值对真人玩家公不公平
- 用模组管理器安装
- 和其他模组一起用

### 先知道这些

- 开局时 API 或 Advanced 版本核对未通过，这一局就用原版的角色和任务。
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
