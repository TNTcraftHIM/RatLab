# Rat Lab

**One chef. Up to fifteen rats by default. Who’s rescuing whom?**

Distract the chef, pick the cage lock or finish a task. Turn on map changes and you might have to find a route across floating tables.

Rat Lab is an unofficial mod for **Versus** in the Steam edition of Rat Game on Windows x64. Created by **TNTcraft (@TNTcraftHIM)**. Release candidate **0.0.55**, built against game build 27255890. Use the same six plugins from the same build on every PC in your private lobby. Anyone with that set can host. The default limit is 16 players including the chef. Higher limits are experimental. Full lobbies, Steam sessions across PCs and mod manager installation still need verification.

## Installation

**Required** · Install [BepInEx 5.4.23.5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) first. This download contains the six plugins only.

**Manual install** · In Steam, choose Rat Game → Manage → Browse local files. Extract the archive’s `BepInEx` folder beside `Rat Game.exe`. Merge folders. Check that `BepInEx/plugins/RatLab.API.dll` exists and each plugin below appears only once.

For an upgrade, exit the game, back up your settings and remove any duplicate Rat Lab plugins, including old copies inside subfolders. Keep other mods and any custom maps. If an older bundle left a `RatLab-Docs` folder, use this README for your installed version. To uninstall, exit the game and remove these six files through the same method you used to install them.

```
RatLab.API.dll        RatLab.Config.dll
RatLab.QoL.dll        RatLab.Advanced.dll
RatLab.MapLoader.dll  RatLab.Rooms.dll
```

## Your first round

1. Host **Versus** in the restaurant with one human chef. Invite your friends.
2. In the lobby, press **F8 → Mod status**. Check that everyone reports six matching plugins in **Module details**. Guests can read the host’s settings.
3. Start familiar. In **Roles & Tasks**, switch on **Task variants**. Select its name to choose new objectives, combinations or shuffled task locations. Press **Tab** in the round to check your current tasks.
4. When you know the exits, open **Maps & Rooms**. Set **Map source** to **Original restaurant**, then choose **Restaurant layout → Random overhaul**. You may get two new kitchen arches or a dining room full of floating tables. For task changes alone, set both **Restaurant layout** and **Dining divider** to **Original layout**. Press **F8** to close settings before starting.

Turn on **Versus Roles** independently for abilities. Roles and task variants start off. The opening card shows your role and controls. With default keys, rats use **F**, the chef uses **Left Shift**, and **E** interacts. Use the key shown on screen if you have rebound an action.

## Try a different kind of chase

- **Magician** swaps places with a random rat. Sometimes you rescue a friend. Sometimes you take its place in the chef’s hand.
- **Gambler** brings one rat into a room with three bowls. The rat knows where it is. The chef has one guess.
- **Shepherd** recruits a mole. A good ping lets the chef teleport near it, including while carrying a gun.
- **Glider** can turn a high ledge into an escape route. Save enough stamina to reach the next one.


## Multiplayer

Use a private lobby where everyone agrees to the rules. Rat Lab reports its plugin IDs and versions to the host even when both gameplay switches are off. Reporting players see lobby network IDs, plugin lists and host rules. In a round, the mod uses the game connection for actions and round state. A host-supplied layout sends level data to that lobby. It does not send a new plugin to guests. If someone is missing a plugin, leave the round and compare the six files before trying again.

## 中文快速开始

所有玩家使用同一版六插件。先退出游戏，按上面的方式安装。进入真人单厨对抗大厅，按 **F8 → 模组状态** 核对每人六项版本，再由房主调房规。

- **职业与任务 → 任务异化** 可换任务、换地点。点名称细调，右侧开关启用整组。
- **地图与房间 → 地图来源 → 原版餐厅** 下，把「餐厅布局」改为「随机大改」，随机体验开放厨房或失重厅。也可以手选。只改任务时，餐厅布局选「保持原图」，桌间隔断选「保留原布局」。
- **职业对抗** 单独开启。开局会显示职业和按键，局内按 **Tab** 看任务与位置。

## Credits

Rat Lab by TNTcraft (@TNTcraftHIM). MIT license included. Rat Game and its assets belong to their respective owners. Rat Lab is independent of Sokpop Collective and Valve. This package uses the installed game’s resources and does not include the game or a copy of its levels.

Generative AI was used to create parts of the code, interface, translations, documentation and promotional artwork. The project was directed and playtested by people.
