# Rat Lab · Nexus Mods

**One chef, one last task and your teammates in a cage.** Pick the lock or race across the floating tables to finish the job.

**Everyone in the lobby needs the same version of all six Rat Lab plugins.** One host cannot install it for the group.

**Rat Lab v57 · Plugins 0.0.57 · `RatLab-v57-Nexus.zip`**

Rat Lab is an unofficial Versus mod for Rat Game on Steam. It targets Windows x64 and game build 27255890. The mod’s text is in English and Simplified Chinese and follows your game language.

## What it adds

- **11 rat roles and 8 chef styles.** The host picks which ones can be drawn.
- **5 extra tasks.** Run both microwaves at once, clog both toilets, steal the ring and the reserved sign, relight the long-table candles, or pull 20 paper towels. Task sites and the phone number change every round.
- **8 rearranged restaurants**, plus extra rooms and a dining divider for the original map. In **Different Every Night**, every round opens with a different restaurant—rearranged tables, swapped back rooms, or an extra room. The **Sinking Bistro** tilts like a ship, and the water rises with every finished task. A crack splits the **Unfinished Diner**, and rats run straight through the furniture on the blank half. In the **Blood Moon**, thunder puts out the lights and turns the moon red.
- **Poisoned traps and a movable cage.** The chef can coat a trap with poison, or move the empty cage somewhere else.
- **Two short challenges** for 2–4 players, each with two fixed tasks.

## Try a different kind of chase

- **Magician** can swap places with a teammate, even while held by the chef.
- **Gambler** gets one guess at three bowls, then 2s to grab the rat.
- **Shepherd** can teleport near the Mole’s ping while carrying an item. Put down any rat first.
- **Glider** can climb a wall, kick off and glide to the next ledge.

## Installation

**Manual install.** Close the game. In Steam, open Rat Game → Manage → Browse local files. If needed, install [BepInEx 5.4.23.5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) (`BepInEx_win_x64_5.4.23.5.zip`). Merge the Rat Lab ZIP’s `BepInEx/` folder into the folder containing `Rat Game.exe`. Check that `BepInEx/plugins/RatLab.API.dll` is present. Vortex installation remains untested. Use either a mod manager or a manual install.

Before a manual upgrade, back up your plugins and settings outside the game folder. Settings are in `BepInEx/config/ratlab.*.cfg`. Move duplicate Rat Lab DLLs and any old `RatLab.dll` or `RatLab.Multiplayer.dll` outside the game folder, including copies in subfolders. Replace matching files and keep one copy of each DLL below. If you used the old Multiplayer plugin, set your player limit again after upgrading.

```
RatLab.API.dll        RatLab.Config.dll
RatLab.QoL.dll        RatLab.Advanced.dll
RatLab.MapLoader.dll  RatLab.Rooms.dll
```

To uninstall, close the game and remove only those six files or uninstall Rat Lab from its manager profile. Keep the shared loader, other mods, settings and custom maps.

## Your first round

1. Give everyone the same six plugins from the same build. Host a private **Versus** match in the restaurant with one human chef.
2. **Versus roles** and **Task variants** start on unless the host previously turned them off. To change either setting, open **F8 → Match** in the lobby. Start when everyone has joined. Nobody has to confirm anything.
3. Check your opening tip. As a rat, hold **Tab** to see your tasks.

If the API or Advanced version check fails at the start, this round uses the original roles and tasks. The host sees which player to check and why. Guests can read the host’s rules with **F8**.

Default controls are **F** for rat abilities, **Left Shift** for chef abilities and **E** to interact. A controller uses other buttons, so follow the prompts on your screen. **F8** opens the rules only in the lobby.

To change the route, open **F8 → Maps** and set **Map source** to **Original restaurant**. Set **Restaurant layout** to **Random overhaul** for an equal chance of **Open Kitchen** or **Gravity Hall**, or to **Pick a map**. For the original map, set **Restaurant layout** to **Original layout** and **Dining divider** to **No divider**.

## Your own maps

The plugin package has no map editor. To play without a map file, open **F8 → Maps**, set **Map source** to **Custom maps**, then choose **Generated**, **Quayside**, **Twin Locks** or **Switchback** under **Room map**.

Already have a compatible `Practice.room`? Only the host needs it. Back up any previous file and put it in `RatLab/Layouts/` under your active BepInEx configuration folder. For a manual install, the full path is `BepInEx/config/RatLab/Layouts/Practice.room`. Select **Room map → Host drawing**.

## Known limits

- Steam sessions across different PCs, full lobbies and mod manager installs have not been tested.
- We tested **Sinking Bistro**, **Unfinished Diner**, **Blood Moon**, **Mirror Hall** and **Closing Time** with two copies of the game on one PC. Select these five by hand. **Random overhaul** never draws them.
- Map changes need 2–16 players, one human chef and the regular or holiday theme. The short challenges need 2–4 players.
- Rounds with a map change or a short challenge do not unlock achievements or hats.
- Nobody can join a modded round midway, and a player who disconnects cannot return to it. Wait for the host to return to the lobby.
- The default lobby limit is 16 players, including the chef. Higher limits are experimental.
- Compatibility with other mods has not been tested.

## Multiplayer

Play with people who agree to the rules. Even with roles and task variants off, Rat Lab reports plugin IDs and versions to the host. Reporting players receive lobby network IDs, plugin lists and the host’s settings. The game connection carries round state, actions and any host-supplied map layout. If the host sees **Original roles and tasks this round** with a player’s name, compare that player’s six files before the next round.

## 中文快速开始

**全员都要装同一版的六个插件，只有房主装不行。**

**Nexus Mods 插件包 0.0.57**　手装先退出游戏，确认已安装 BepInEx 5.4.23.5 Windows x64，再把包内 `BepInEx/` 合并到 `Rat Game.exe` 所在目录。检查 `BepInEx/plugins/` 下六个 Rat Lab DLL 各一份。手装和管理器安装只选一种，别混着用。

手动升级前，把插件和 `BepInEx/config/ratlab.*.cfg` 备份到游戏目录外，再把旧版 `RatLab.dll`、`RatLab.Multiplayer.dll` 和重复的 Rat Lab 插件也移出去。别漏了子目录里的备份。用过旧版独立人数插件的，升级后记得重新设置人数上限。

**主要内容**

- **11 种老鼠职业、8 种厨师流派。** 房主可以勾选哪些能抽到。
- **5 项额外任务。** 同时开两台微波炉、堵上男女厕的马桶、偷走戒指和预订牌、吹灭长桌蜡烛再点回来，或者抽 20 张纸。任务地点和电话号码每局都会变。
- **8 张重排餐厅。** **每晚都不一样**让每局开门，餐厅都和上次不一样。桌椅换了位置，房间对调，或者多出一间房。**沉船餐厅**像船一样斜着下沉，每做完一项任务，水就涨一截。**没画完的餐厅**被一道裂缝劈成两半，白的那半，老鼠能直接穿过家具。**血月烛海**一打雷就灭灯，月光变成血红色。
- **药夹和搬笼。** 厨师可以给鼠夹抹药，也可以把空笼子搬到别处。

1. 全员装好同一版的六个插件，开一间餐厅对抗房，由一位真人当厨师。「职业对抗」和「任务异化」默认开启，房主关过的仍然关闭。在大厅按 **F8 → 本局** 可以分别调整。人齐即可开局，无需逐个确认。
2. 鼠队按住 **Tab** 看任务。开局时 API 或 Advanced 版本核对未通过，本局沿用原版角色和任务，房主会看到玩家和原因。
3. 想换地图，在大厅按 **F8 → 地图**，「地图来源」选「原版餐厅」，把 **餐厅布局** 切到「随机大改」，开放厨房和失重厅各占一半。恢复原图时，餐厅布局选「保持原图」，桌间隔断选「不加隔断」。

**自制地图**　插件包不含编辑器。把「地图来源」设为「自制地图」，直接在「拼房地图」选随机生成、码头、双闸回廊或折返廊即可。已有兼容的 `Practice.room` 时，只需房主备份旧图，将新图放在当前 BepInEx 配置目录的 `RatLab/Layouts/` 下，再选「房主自带图」。

**已知限制。** 跨电脑 Steam 联机、满房和管理器安装都没测过。我们在一台电脑上同时开两份游戏，试过沉船餐厅、没画完的餐厅、血月烛海、盗梦镜厅和打烊搬家。这五张都只能手选。带地图改动的对局和短局不解锁成就和帽子。模组局不能中途加入，掉线的人本局回不来，等房主回到大厅再进。与其他模组的兼容性没测过。

## Feedback and credits

Report problems on [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues), or leave a comment on the page where you downloaded Rat Lab. Include the version, map, player count, whether you hosted and steps to reproduce the issue. If needed, share only the relevant lines from `BepInEx/LogOutput.log`. Remove names, account and lobby IDs, and local paths.

请在 [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues) 反馈，或在你下载的页面留言。说明版本、地图、人数、你是房主还是客机，以及复现步骤。需要日志时只附相关片段，先隐去昵称、账号、房间号和本机路径。

Rat Lab by **TNTcraft (@TNTcraftHIM)**. Rat Lab’s code and documentation use the MIT license. Rat Game and its assets belong to their respective owners. This independent mod uses the installed game’s resources and is unaffiliated with Sokpop Collective and Valve.

Generative AI contributed to the code, interface, translations, documentation and promotional design. OpenAI Codex and Claude helped write these instructions. Four restaurant layouts were adapted from prototypes developed with Antigravity. The Rat Lab wordmark uses SVG paths drawn for this project.
