# Rat Lab

**One chef, one last task and your teammates in a cage.** Pick the lock or race across the floating tables to finish the job.

**Source version 0.0.56 is in development. No v56 package has been built or published.** These instructions describe the planned Nexus Mods package. Local checks on the v55 candidate covered archive contents and manual installation in isolated folders. Cross-PC Steam play, full lobbies and mod manager installation remain unverified.

Rat Lab is an unofficial Versus mod for Rat Game on Steam. It targets Windows x64 and game build 27255890. The default lobby limit is 16 players, including the chef. Higher limits are experimental.

## Installation

**Manual install.** Close the game. In Steam, open Rat Game → Manage → Browse local files. Install [BepInEx 5.4.23.5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) first (`BepInEx_win_x64_5.4.23.5.zip`). Merge the ZIP’s `BepInEx/` folder into the folder containing `Rat Game.exe`. Check that `BepInEx/plugins/RatLab.API.dll` is present. Vortex installation remains untested.

Before upgrading, back up your plugins and settings outside the game folder. Replace matching files and move any duplicate Rat Lab DLLs, including backups in subfolders, outside the game directory. Keep one copy of each file below.

```
RatLab.API.dll        RatLab.Config.dll
RatLab.QoL.dll        RatLab.Advanced.dll
RatLab.MapLoader.dll  RatLab.Rooms.dll
```

To uninstall, close the game and remove only those six files or uninstall Rat Lab from its manager profile. Keep the shared loader, other mods, settings and custom maps.

## Your first round

1. Use the same six plugins from the same build on every PC. Host a private **Versus** match in the restaurant with one human chef.
2. Open **F8 → Mod status → Module details**. Check that everyone reports the same version for all six plugins before starting.
3. In **Roles & Tasks**, switch on **Task variants**. Select its name to choose objectives or shuffle locations. Guests can read the host’s rules. Close settings with **F8**. As a rat, hold **Tab** during the round to check your tasks.
4. To change the route, open **Maps & Rooms → Map source → Original restaurant**. Set **Restaurant layout** to **Random overhaul** for an equal chance of **Open kitchen** or **Gravity hall**. For the original map, set both **Restaurant layout** and **Dining divider** to **Original layout**.

**Versus Roles** and **Task variants** start off and can be enabled separately. With roles on, check your opening tip. Default controls are **F** for rat abilities, **Left Shift** for chef abilities and **E** to interact. Follow the on-screen prompts if you change the bindings.

## Try a different kind of chase

- **Magician** can swap places with a teammate, even while held by the chef.
- **Gambler** gets one guess at which bowl hides a rat. If the chef lifts the right bowl, the two-second catch window starts when the bowl goes back down.
- **Shepherd** can teleport near the Mole’s ping while carrying an item. Put down any rat first.
- **Glider** can climb a wall, kick off and glide to the next ledge.

## Multiplayer

Play with people who agree to the rules. Even with roles and task variants off, Rat Lab reports plugin IDs and versions to the host. Reporting players receive lobby network IDs, plugin lists and the host’s settings. The game connection carries round state, actions and any host-supplied map layout. If a plugin is missing or versions differ, stop and compare the six files before starting.

## 中文快速开始

**0.0.56 仍在开发，尚未打包或上架。** 下面是 Nexus Mods 插件包的安装与开房说明。手装先退出游戏并安装 BepInEx 5.4.23.5 Windows x64，再把包内 `BepInEx/` 合并到 `Rat Game.exe` 所在目录。检查 `BepInEx/plugins/` 下六个 Rat Lab DLL 各一份。

1. 全员使用同一批六插件。创建真人单厨的餐厅对抗房，在 **F8 → 模组状态 → 模块详情** 核对每个人的版本。
2. 首局可先开 **职业与任务 → 任务异化**。点名称细调，按 **F8** 收起设置。鼠队按住 **Tab** 看任务。想试技能再开「职业对抗」。
3. 在 **地图与房间 → 地图来源 → 原版餐厅** 下，选 **餐厅布局 → 随机大改**，开放厨房和失重厅各占一半。恢复原图时，餐厅布局选「保持原图」，桌间隔断选「保留原布局」。

## Credits

Rat Lab by **TNTcraft (@TNTcraftHIM)**. Rat Lab’s code and documentation use the MIT license. Rat Game and its assets belong to their respective owners. This independent mod uses the installed game’s resources and is unaffiliated with Sokpop Collective and Valve.

Generative AI contributed to the code, interface, translations, documentation and promotional design. OpenAI Codex helped write these instructions. The Rat Lab wordmark uses SVG paths drawn for this project.
