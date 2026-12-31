# Rat Lab

**One chef, one last task and your teammates in a cage.** Pick the lock or race across the floating tables to finish the job.

**Everyone in the lobby needs the same version of all six Rat Lab plugins.** One host cannot install it for the group.

**Source version 0.0.56 is in development. No v56 package has been built or published.** These instructions describe the planned Thunderstore package. Local checks on the v55 candidate covered archive contents and manual installation in isolated folders. Cross-PC Steam play, full lobbies and mod manager installation remain unverified.

Rat Lab is an unofficial Versus mod for Rat Game on Steam. It targets Windows x64 and game build 27255890. The mod’s text is in English and Simplified Chinese and follows your game language.

## What it adds

- **11 rat roles and 8 chef styles.** The host picks which ones can be drawn.
- **Task variants.** Shuffled task sites, a random phone number and four extra tasks. One asks you to steal both the ring and the reserved sign.
- **15 rearranged restaurants**, plus extra rooms and a dining divider for the original map.
- **Two short challenges** for 2–4 players, each with two fixed tasks.

## Try a different kind of chase

- **Magician** can swap places with a teammate, even while held by the chef.
- **Gambler** gets one guess at which bowl hides a rat. If the chef lifts the right bowl, the two-second catch window starts when the bowl goes back down.
- **Shepherd** can teleport near the Mole’s ping while carrying an item. Put down any rat first.
- **Glider** can climb a wall, kick off and glide to the next ledge.

## Installation

The planned manifest declares `BepInEx-BepInExPack-5.4.2305`. Choose one installation method per PC. Keep manual installs separate from manager profiles.

**Manual install.** Close the game. Install [BepInEx 5.4.23.5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) first (`BepInEx_win_x64_5.4.23.5.zip`). Copy the six DLLs from the ZIP’s `plugins/` folder into `BepInEx/plugins/` under the folder containing `Rat Game.exe`.

Before upgrading, back up your plugins and settings outside the game folder. Settings are in `BepInEx/config/`, in files that start with `ratlab.`. Replace matching files and move any duplicate Rat Lab DLLs, including backups in subfolders, outside the game directory. Keep one copy of each file below.

```
RatLab.API.dll        RatLab.Config.dll
RatLab.QoL.dll        RatLab.Advanced.dll
RatLab.MapLoader.dll  RatLab.Rooms.dll
```

To uninstall, close the game and remove only those six files or uninstall Rat Lab from its manager profile. Keep the shared loader, other mods, settings and custom maps.

## Your first round

1. Give everyone the same six plugins from the same build. Host a private **Versus** match in the restaurant with one human chef.
2. Press **F8** in the lobby. Under **Mod status → Module details**, check that everyone reports the same version of all six plugins.
3. In **Roles & Tasks**, switch on **Task variants**. Select its name to choose objectives or shuffle locations. Guests can read the host’s rules. Press **F8** again to close.
4. Start the round. As a rat, hold **Tab** to check your tasks.

**Versus Roles** and **Task variants** start off and can be enabled separately. With roles on, check your opening tip.

Default controls are **F** for rat abilities, **Left Shift** for chef abilities and **E** to interact. Follow the on-screen prompts if you change the bindings. **F8** opens the rules only in the lobby.

To change the route, open **Maps & Rooms → Map source → Original restaurant**. Set **Restaurant layout** to **Random overhaul** for an equal chance of **Open kitchen** or **Gravity hall**, or to **Pick a map**. For the original map, set both **Restaurant layout** and **Dining divider** to **Original layout**.

## Your own maps

The package does not include the map editor. To draw a map, download the raw [room-editor.html](https://github.com/TNTcraftHIM/RatLab/blob/main/extensions/RatLab.Rooms/Editor/room-editor.html) from the GitHub repository and open it in a browser. The editor is in Chinese. Select **导出 Practice.room** to export. Only the host needs the file, saved as `BepInEx/config/RatLab/Layouts/Practice.room`.

## Known limits

- Steam sessions across different PCs, full lobbies and mod manager installs have not been tested.
- The last five layouts (**Blood Moon**, **Giant Feast**, **Mirror Hall**, **Flooded Bistro** and **Closing Time**) have not been tested in multiplayer. Select them by hand. **Random overhaul** never draws them.
- Map changes need 2–16 players, one human chef and the regular or holiday theme. The short challenges need 2–4 players.
- Rounds with a map change or a short challenge do not unlock achievements or hats, and nobody can join them midway.
- The default lobby limit is 16 players, including the chef. Higher limits are experimental.
- Compatibility with other mods has not been tested.

## Multiplayer

Play with people who agree to the rules. Even with roles and task variants off, Rat Lab reports plugin IDs and versions to the host. Reporting players receive lobby network IDs, plugin lists and the host’s settings. The game connection carries round state, actions and any host-supplied map layout. If a plugin is missing or versions differ, stop and compare the six files before starting.

## 中文快速开始

**全员都要装同一版的六个插件，只有房主装不行。**

**0.0.56 仍在开发，尚未打包或上架。** 下面是 Thunderstore 插件包的安装与开房说明。手装先退出游戏并安装 BepInEx 5.4.23.5 Windows x64，再把包内 `plugins/` 下的六个 DLL 放进游戏目录的 `BepInEx/plugins/`。手装与管理器安装只选一种。

1. 全员使用同一批六插件。创建真人单厨的餐厅对抗房。在大厅按 **F8**，到 **模组状态 → 模块详情** 核对每个人的版本。
2. 首局可先开 **职业与任务 → 任务异化**。点名称细调，再按 **F8** 收起设置。鼠队按住 **Tab** 看任务。想试技能再开「职业对抗」。
3. 想换地图，到 **地图与房间 → 地图来源 → 原版餐厅**，把 **餐厅布局** 切到「随机大改」，开放厨房和失重厅各占一半。恢复原图时，餐厅布局选「保持原图」，桌间隔断选「保留原布局」。

想自己画图，到 GitHub 仓库下载 [room-editor.html](https://github.com/TNTcraftHIM/RatLab/blob/main/extensions/RatLab.Rooms/Editor/room-editor.html) 的原始文件，用浏览器打开，画好后点「导出 Practice.room」。插件包不含编辑器。只需房主把文件放到 `BepInEx/config/RatLab/Layouts/Practice.room`。

**已知限制。** 跨电脑 Steam 联机、满房和管理器安装都没测过。末尾五张图（血月烛海、巨人宴厅、盗梦镜厅、洪灾跳板厅、打烊搬家）没有联机测过，只能手选。带地图改动的对局和短局不解锁成就和帽子，也不能中途加入。与其他模组的兼容性没测过。

## Feedback and credits

Report problems on [GitHub](https://github.com/TNTcraftHIM/RatLab/issues). Include `BepInEx/LogOutput.log`, the map, who hosted and how many people played.

Rat Lab by **TNTcraft (@TNTcraftHIM)**. Rat Lab’s code and documentation use the MIT license. Rat Game and its assets belong to their respective owners. This independent mod uses the installed game’s resources and is unaffiliated with Sokpop Collective and Valve.

Generative AI contributed to the code, interface, translations, documentation and promotional design. OpenAI Codex and Claude helped write these instructions. The Rat Lab wordmark uses SVG paths drawn for this project.
