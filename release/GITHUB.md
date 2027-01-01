**v1.0.0** · Plugins 1.0.0 · Windows x64 · Rat Game Build 27255890

中文说明在后半部分。

> 早期开发版曾在同一台电脑上使用最多三份隔离副本联机。本批尚未在不同电脑上通过 Steam 完成整局。
>
> Earlier development builds were tested with up to three isolated instances on one PC. A full Steam match across separate PCs has not been verified on this build.

## English

![Rat Lab. Five stars: “Everyone’s got tricks. New chaos every night. 10/10, would raid again.” The rats](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/hero.webp)

Rat Lab is a free, unofficial mod for [Rat Game](https://store.steampowered.com/app/3347910/Rat_Game/) on Steam, and this is its first public release.

**Normally it’s a pack of identical rats against one chef. Here every rat brings a trick, the chef brings one too, and the restaurant won’t hold still.** 11 rat roles, 8 chef styles, 6 maps and 7 new tasks.

<img src="https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/role/puppeteer.webp" width="32%" alt="The chef chases a tomato across the floor">
<img src="https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/map/sinking.webp" width="32%" alt="Two rats watch the sea while a big hand reaches in">
<img src="https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/task/paper.webp" width="32%" alt="A rat goes wild with the paper towels">

### Install

Everyone in the lobby needs the same version. Download `RatLab-v1.0.0-WithMaps.zip` below and follow the [install guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.en.md). The mod loader is included. The two "Source code" archives don't contain the plugins. In the lobby, open **F8 → Players**. Check that everyone reports the same versions of all six Rat Lab plugins (API, Config, QoL, Advanced, MapLoader and Rooms).

If you use a mod manager, update through it and skip the manual install. Before a manual upgrade, close the game and back up your settings. Move the old Rat Lab plugins from `BepInEx/plugins/` and its subfolders to a backup outside the game folder, including any `RatLab.dll` or `RatLab.Multiplayer.dll`. Install all six DLLs from the same package, one copy of each. If you used the old Multiplayer plugin, set your player limit again after upgrading.

Already installed BepInEx 5.4.23.5 for Windows x64 manually? Copy just the six DLLs from `BepInEx/plugins/` into the matching folder. If you replace the loader, back up any custom `doorstop_config.ini` first.

### What it adds

- **11 rat roles and 8 chef styles.** Every rat gets a role by default. Burst into a crowd of fakes, leave your body as a ghost, or swap with a friend while you're being carried. The chef picks from up to 3 styles at the start. As the Gunslinger, hold **Sprint** to aim and let go when a white ring marks a rat. The Gambler holds the same key to see a circle at their feet and lets go to cast it. When it fades, it picks an eligible rat inside at random. Lift one of three bowls. Guess right? Grab the rat. [All roles](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.md)
- **6 maps, 15 restaurant layouts.** Pick a map or let **Random overhaul** draw one of the six, skipping the last one you played. **Different Every Night** has 10 layouts, including **Open Kitchen** and **Closing Time**. [All layouts](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.md)
- **7 extra tasks.** Cut open flour sacks with a knife and turn nearby rats white. Burn paper balls at a candle, clog both toilets, run two microwaves at once, steal the ring and the reserved sign, blow out table candles and relight them, or pull 20 paper towels.
- **The chef can sabotage your work.** Empty-handed, the chef can hold **E** at the bell, paper towel dispenser or computer. Shutting off a faucet or beer tap counts too. On the same task, each hit removes a smaller share of the current progress, first half, then a quarter, then an eighth.
- **Poisoned traps and a cage that moves.** Get caught in a poisoned trap and only a teammate can save you. By default you have 45 seconds.
- **Extra rooms and dividers.** Add a room between the office and storage, put a divider between tables, or do both.
- **[Host drawing](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.en.md#host-drawing).** Bring your own map for 2–4 players with one human chef. Only the host needs the `.room` file. Roles and task variants pause for the round. The rats must ring the bell repeatedly and overflow the sink.
- **One settings board.** The host presses **F8** in the lobby to switch roles, tasks and maps on and off.
- **Write your own roles.** Other mods can add rat roles and chef styles. [Modding guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/modding.en.md)

### Not tested yet

- A full lobby of 16 players
- Voice chat
- Poisoned traps across different PCs (only tested on one PC so far)
- **Sinking Bistro**, **Unfinished Diner**, **Blood Moon**, **Mirror Hall** and **Closing Time** across different PCs. Earlier tests ran two copies of the game on one PC, when **Closing Time** was still a separate map.
- Whether the current numbers are fair with real players
- Installing through a mod manager
- Other mods running alongside Rat Lab

### Good to know

- If the API or Advanced version check fails at the start, that round uses the original roles and tasks.
- While roles, new tasks or map changes are on, nobody can join midway. A player who disconnects can't return to that round.
- Rounds in a modified restaurant or on a host drawing don't unlock achievements or hats.

### Files

| File | What it is |
| --- | --- |
| `RatLab-v1.0.0-WithMaps.zip` | The mod. Six plugins and the mod loader |
| `SHA256SUMS.txt` | SHA-256 checksum of the full ZIP |

### Feedback and credits

Report problems on [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues). Include the version, the map, the number of players, whether you hosted and how to reproduce it. Remove names, account IDs, lobby IDs and local paths from any log you paste.

Made by **TNTcraft (@TNTcraftHIM)**. Rat Lab's own plugins and documentation are under the [MIT License](https://github.com/TNTcraftHIM/RatLab/blob/main/LICENSE). `RatLab-v1.0.0-WithMaps.zip` also bundles **BepInEx 5.4.23.5 (MIT)** and **UnityDoorstop 4.5.0 (LGPL 2.1)** under their own licenses, with full third-party notices and the Doorstop source archive in `RatLab-Docs/`. This is a fan-made mod with no connection to Sokpop Collective or Valve. Generative AI helped with the code, writing, translations and art.

## 中文

Rat Lab 是 Steam 游戏 [Rat Game](https://store.steampowered.com/app/3347910/Rat_Game/) 的免费模组，非官方。这是第一个公开版本。

**原版是一群一样的老鼠，躲一个厨师。装上以后，每只老鼠都有一招，厨师也有一招，餐厅自己还会变。** 11 种老鼠、8 种厨师流派、6 张地图、7 项新任务。

### 怎么装

房间里每个人都要装，而且要装同一个版本。在下面下载 `RatLab-v1.0.0-WithMaps.zip`，照[安装说明](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.md)装好。加载器已经在里面。两个「Source code」压缩包里没有插件。进大厅按 **F8 → 玩家**，逐个点名字，确认每个人都上报了六个 Rat Lab 插件（API、Config、QoL、Advanced、MapLoader、Rooms），版本一致。

用管理器的就在管理器里更新，别再手装。手动升级前先退出游戏，备份设置，把 `BepInEx/plugins/` 和子目录里的旧版 Rat Lab 插件移到游戏目录外，包括 `RatLab.dll` 和 `RatLab.Multiplayer.dll`。再换上同一份包里的六个 DLL，每个只留一份。用过旧版独立人数插件的，升级后记得重新设置人数上限。

已经手装 BepInEx 5.4.23.5 Windows x64 的，只需把包内 `BepInEx/plugins/` 下的六个 DLL 复制到游戏的同名目录。要覆盖加载器时，先备份改过的 `doorstop_config.ini`。

### 有什么

- **11 种老鼠职业，8 种厨师流派。** 默认每只老鼠都有职业。老鼠能炸成一群假身、灵魂出窍、被抱着走时和队友换位。厨师开局最多三选一。枪手持枪按住冲刺键瞄准，白圈套住老鼠就松开决斗。赌徒空手按住看圈，松开放下，圈灭时从圈内符合条件的老鼠中随机抽一只。三只碗只能揭一只，猜对了还得亲手抓。[全部职业](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.zh-CN.md)
- **6 张地图，15 种餐厅布局。** 可以手选地图，也可以选「随机大改」，从六张图里抽，跳过上一局玩过的那张。「每晚都不一样」有 10 种摆法，包括「开放厨房」和「打烊搬家」。[全部布局](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.zh-CN.md)
- **7 项新任务。** 叼刀割破面粉袋，附近的老鼠会变白。把纸团凑到蜡烛上烧掉，堵上男女厕，同时开两台微波炉，偷走戒指和预订牌，把餐桌蜡烛吹灭再点回来，或者抽 20 张纸。
- **厨师会搞破坏。** 空手对准服务铃、抽纸架或电脑，长按 **E**。关掉水龙头或酒头也算。同一项任务每次都按当时的进度算，先扣一半，再扣四分之一、八分之一……
- **药夹和会搬家的笼子。** 踩中药夹，只有队友救得了你，默认 45 秒。
- **单间扩建和桌间隔断。** 可以在办公室和储藏室之间加一间房，也可以在餐桌之间加一道隔断，两样能一起用。
- **[房主自带图](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.md#房主自带图)。** 2～4 人、真人单厨时可以用自己的地图。只有房主需要 `.room` 图纸。这局暂停职业和任务异化，鼠队要连续敲响服务铃、让水槽溢水。
- **设置都在一张板上。** 房主在大厅按 **F8**，职业、任务和地图可以分别开关。
- **可以写自己的职业。** 别的模组能加老鼠职业和厨师流派。[模组作者指南](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/modding.md)

### 还没测过

- 16 人满房
- 语音
- 药夹跨电脑联机（目前只在单台电脑上测过）
- 「沉船餐厅」「没画完的餐厅」「血月烛海」「盗梦镜厅」「打烊搬家」的跨电脑联机。此前在一台电脑上开两份游戏试过，当时「打烊搬家」还能单独选。
- 现在的数值对真人玩家公不公平
- 用模组管理器安装
- 和其他模组一起用

### 先知道这些

- 开局时 API 或 Advanced 版本核对未通过，这一局就用原版的角色和任务。
- 开了职业、新任务或地图变化，就不能中途加入。掉线的人这一局回不来。
- 用了改过的餐厅或房主自带图，这一局不解锁成就和帽子。

### 附件

| 文件 | 是什么 |
| --- | --- |
| `RatLab-v1.0.0-WithMaps.zip` | 模组本体，六个插件和加载器 |
| `SHA256SUMS.txt` | 完整 ZIP 的 SHA-256 校验值 |

### 反馈和署名

遇到问题到 [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues) 反馈。写明版本、地图、人数、你是不是房主，还有怎么重现。贴日志前先去掉昵称、账号、房间号和本机路径。

作者 **TNTcraft (@TNTcraftHIM)**。Rat Lab 自己的插件和文档采用 [MIT 许可证](https://github.com/TNTcraftHIM/RatLab/blob/main/LICENSE)。`RatLab-v1.0.0-WithMaps.zip` 还随包附带按各自许可分发的 **BepInEx 5.4.23.5（MIT）** 和 **UnityDoorstop 4.5.0（LGPL 2.1）**，完整的第三方声明与 Doorstop 源码归档放在 `RatLab-Docs/` 中。这是玩家自己做的模组，和 Sokpop Collective、Valve 都没有关系。代码、文案、翻译和美术都有生成式 AI 参与。
