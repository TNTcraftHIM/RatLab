# Rat Lab · Thunderstore

**One chef, one last task and your teammates in a cage.** Pick the lock or race across the floating tables to finish the job.

**Everyone in the lobby needs the same version of all six Rat Lab plugins.** One host cannot install it for the group.

**Rat Lab v57 · Plugins 0.0.57 · `RatLab-v57-Thunderstore.zip`**

Rat Lab is an unofficial Versus mod for Rat Game on Steam. It targets Windows x64 and game build 27255890. The mod’s text is in English and Simplified Chinese and follows your game language.

## What it adds

- **11 rat roles and 8 chef styles.** The host picks which ones can be drawn. Every chef also gets a permanent bottom-left **Move cage** bar above the style bar showing its key, ready or hands-full state, and cooldown refill.
- **5 extra tasks & task variants.** Shuffled task sites, a random phone number and five extra tasks: run both microwaves at once, clog both toilets, steal both the ring and the reserved sign, blow out and relight the long-table candles, or **pull 20 paper towels** from the restroom dispenser (several rats can help, and every pull reveals the spot to the chef).
- **15 rearranged restaurants**, plus extra rooms and a dining divider for the original map. Hand-picked highlights include:
  - **Sinking Bistro** — tilted dining hall where water rises southward as tasks finish; rats float, dive by looking down or jump onto tables (surface sprinting splashes; diving doesn't splash), while the chef wades without slowing down.
  - **Unfinished Diner** — a crack splits the hall, turning one half into raw grey-and-white untextured clay where rats run straight through furniture while the chef goes around, swapping halves every 24s.
  - **Blood Moon** — looks like the regular restaurant until thunder strikes at irregular intervals, plunging the lights out for everyone as red moonlight streams through the windows and floating candles appear overhead.
- **Hand-drawn Tab floor plan & compact alerts.** Moved tables, added rooms and new walls match the original hand-drawn Tab map style, and rat position marks appear as small silent `!` marks distinct from full alarms.
- **Two short challenges** for 2–4 players, each with two fixed tasks.

## Try a different kind of chase

- **Magician** can swap places with a teammate, even while held by the chef.
- **Gambler** gets one guess at three bowls, then 2s to grab the rat.
- **Shepherd** can teleport near the Mole’s ping while carrying an item. Put down any rat first.
- **Glider** can climb a wall, kick off and glide to the next ledge.

## Installation

The manifest lists `BepInEx-BepInExPack-5.4.2305` as a dependency. Use one installation method per PC. Keep manual installs separate from manager profiles.

**Manual install.** Close the game. Install [BepInEx 5.4.23.5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) first (`BepInEx_win_x64_5.4.23.5.zip`). Copy the six DLLs from the Rat Lab ZIP’s `plugins/` folder into `BepInEx/plugins/` under the folder containing `Rat Game.exe`.

Before upgrading, back up your plugins and settings outside the game folder. Settings are in `BepInEx/config/`, in files that start with `ratlab.`. Replace matching files and move any duplicate Rat Lab DLLs, including backups in subfolders, outside the game directory. Keep one copy of each file below.

```
RatLab.API.dll        RatLab.Config.dll
RatLab.QoL.dll        RatLab.Advanced.dll
RatLab.MapLoader.dll  RatLab.Rooms.dll
```

To uninstall, close the game and remove only those six files or uninstall Rat Lab from its manager profile. Keep the shared loader, other mods, settings and custom maps.

## Your first round

1. Give everyone the same six plugins from the same build. Host a private **Versus** match in the restaurant with one human chef.
2. New installs enable **Versus roles** and **Task variants** by default. Upgrades keep your settings. To turn both back on, the host presses **F8** in the lobby and uses the switches on the **Match** tab. Start when everyone has joined. Nobody has to confirm anything.
3. Check your opening tip. As a rat, hold **Tab** to see your tasks.

Rat Lab compares versions by itself at the start. If someone is missing the mod or has another version, this round uses the original roles and tasks. The host sees which player to check and why. To change the rules, press **F8** in the lobby. Guests can read the host’s rules.

Default controls are **F** for rat abilities, **Left Shift** for chef abilities and **E** to interact. A controller uses other buttons, so follow the prompts on your screen. **F8** opens the rules only in the lobby.

To change the route, open **F8 → Maps** and set **Map source** to **Original restaurant**. Set **Restaurant layout** to **Random overhaul** for an equal chance of **Open Kitchen** or **Gravity Hall**, or to **Pick a map**. For the original map, set **Restaurant layout** to **Original layout** and **Dining divider** to **No divider**.

## Your own maps

The plugin package has no map editor. To play without a map file, open **F8 → Maps**, set **Map source** to **Custom maps**, then choose **Generated**, **Quayside**, **Twin Locks** or **Switchback** under **Room map**.

Already have a compatible `Practice.room`? Only the host needs it. Back up any previous file and put it in `RatLab/Layouts/` under your active BepInEx configuration folder. For a manual install, the full path is `BepInEx/config/RatLab/Layouts/Practice.room`. Select **Room map → Host drawing**.

## Known limits

- Steam sessions across different PCs, full lobbies and mod manager installs have not been tested.
- We tested switching to **Blood Moon**, **Mirror Hall** and **Closing Time** with two copies of the game on one PC. **Sinking Bistro** and **Unfinished Diner** have only been tested in solo practice. Select these five by hand. **Random overhaul** never draws them.
- Map changes need 2–16 players, one human chef and the regular or holiday theme. The short challenges need 2–4 players.
- Rounds with a map change or a short challenge do not unlock achievements or hats.
- Nobody can join a modded round midway, and a player who disconnects cannot return to it. Wait for the host to return to the lobby.
- The default lobby limit is 16 players, including the chef. Higher limits are experimental.
- Compatibility with other mods has not been tested.

## Multiplayer

Play with people who agree to the rules. Even with roles and task variants off, Rat Lab reports plugin IDs and versions to the host. Reporting players receive lobby network IDs, plugin lists and the host’s settings. The game connection carries round state, actions and any host-supplied map layout. If the host sees **Original roles and tasks this round** with a player’s name, compare that player’s six files before the next round.

## 中文快速开始

**全员都要装同一版的六个插件，只有房主装不行。**

**Thunderstore 插件包 0.0.57**　手装先退出游戏并安装 BepInEx 5.4.23.5 Windows x64，再把包内 `plugins/` 下的六个 DLL 放进游戏目录的 `BepInEx/plugins/`。手装和管理器安装只选一种，别混着用。

**主要内容**

- **11 种老鼠职业、8 种厨师流派。** 房主可勾选抽签范围；厨师左下角流派条上方常驻「搬笼」状态条，显示按键、就绪或需要空手，以及冷却回充。
- **5 项额外任务与随机点位。** 含双微波炉、双马桶、偷戒指和预订牌、回头点灯，以及「去洗手间抽纸」（在抽纸架抽满 20 张纸，几只鼠可一起抽，每抽一张都会向厨师暴露位置）。
- **15 张餐厅重排图与手绘风 Tab 平面图。** 特色手选图包括**沉船餐厅**（倾斜大厅随任务完成逐级涨水，鼠可浮游、下潜或跳上餐桌，厨师蹚水不减速）、**没画完的餐厅**（裂缝劈开前厅，一半化为无贴图灰白白模，鼠穿家具、厨师绕行，每 24 秒两半对调）与**血月烛海**（平时如常，不定时打雷灯灭，红月照窗、头顶亮起浮烛）。Tab 平面图沿用原版手绘风格，老鼠暴露位置用小号原版「！」静默标记，与任务警报区分开。

1. 全员装好同一版的六个插件，开一间餐厅对抗房，由一位真人当厨师。新装时「职业对抗」和「任务异化」默认开启，升级保留原来的设置。想把两项重新打开，房主在大厅按 **F8**，在「本局」页打开开关。人齐就能开局，不用谁按确认。
2. 鼠队按住 **Tab** 看任务。开局核对版本时，如果有人没装或版本不同，本局沿用原版角色和任务，房主会看到玩家和原因。
3. 想换地图，在大厅按 **F8 → 地图**，「地图来源」选「原版餐厅」，把 **餐厅布局** 切到「随机大改」，开放厨房和失重厅各占一半。恢复原图时，餐厅布局选「保持原图」，桌间隔断选「不加隔断」。

**自制地图**　插件包不含编辑器。把「地图来源」设为「自制地图」，直接在「拼房地图」选随机生成、码头、双闸回廊或折返廊即可。已有兼容的 `Practice.room` 时，只需房主备份旧图，将新图放在当前 BepInEx 配置目录的 `RatLab/Layouts/` 下，再选「房主自带图」。

**已知限制。** 跨电脑 Steam 联机、满房和管理器安装都没测过。我们在一台电脑上同时开两份游戏，试过切换到血月烛海、盗梦镜厅和打烊搬家。沉船餐厅和没画完的餐厅只在单人练习房试过。这五张都只能手选。带地图改动的对局和短局不解锁成就和帽子。模组局不能中途加入，掉线的人本局回不来，等房主回到大厅再进。与其他模组的兼容性没测过。

## Feedback and credits

Report problems on [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues), or leave a comment on the page where you downloaded Rat Lab. Include the version, map, player count, whether you hosted and steps to reproduce the issue. If needed, share only the relevant lines from `BepInEx/LogOutput.log`. Remove names, account and lobby IDs, and local paths.

请在 [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues) 反馈，或在你下载的页面留言。说明版本、地图、人数、你是房主还是客机，以及复现步骤。需要日志时只附相关片段，先隐去昵称、账号、房间号和本机路径。

Rat Lab by **TNTcraft (@TNTcraftHIM)**. Rat Lab’s code and documentation use the MIT license. Rat Game and its assets belong to their respective owners. This independent mod uses the installed game’s resources and is unaffiliated with Sokpop Collective and Valve.

Generative AI contributed to the code, interface, translations, documentation and promotional design. OpenAI Codex and Claude helped write these instructions. Four restaurant layouts were adapted from prototypes developed with Antigravity. The Rat Lab wordmark uses SVG paths drawn for this project.
