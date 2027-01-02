**Rat Lab v1.0.1** · Plugins 1.0.1 · Windows x64 · Rat Game Build 27255890

<details>
<summary>简体中文 · 1.0.1 改动和安装说明</summary>

![Rat Lab ★★★★★「餐厅更新，厨师更凶，任务更多，我们更贼。五星，下次还来。」—— 老鼠们](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/hero-zh.webp)

**Rat Game 大修模组，全新职业、技能、任务和地图。** 免费，非官方。和朋友开私人对抗房，选一位真人当厨师。

<img src="https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/role/trickster.webp" width="32%" alt="欺诈师放出五只假鼠"> <img src="https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/map/mirror.webp" width="32%" alt="盗梦镜厅的天花板映出整间餐厅"> <img src="https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/task/flour.webp" width="32%" alt="三只老鼠带着一把刀靠近面粉袋">

### 从 1.0.0 到 1.0.1

- **一只变六只。** 欺诈师在空地放出五只假鼠。你一转弯，三只往左，三只往右。躲进碗里，假碗也跟着转。
- **被抓了还能碰运气。** 开了「职业对抗」，被抱时每完成一组普通挣扎，厨师都有很小的机会手滑。笼门关好后，移开准星，看到「碰运气钻缝」就按住使用键（默认 **E**）。一直按住就能接着试。成功了也只有你出去，门还关着。两种自救成功时，厨师都收不到文字提示。
- **塔罗师能再抽。** 第一次死后按 **F** 翻牌自救。抽到天使就复活，翻成愚者就等冷却再试。复活后这次机会结束。替队友抽牌或用傀儡师选替身，都得贴近并瞄准，目标走开不会换成另一只。
- **看谁红了眼。** 内鬼每次报点花半条饱食度，眼睛短暂发红。没看见别的鼠就报自己的位置，牧羊人照样能传过去。内鬼死了或掉线后才能再策反，新人接着等剩下的冷却。
- **找粗白边。** 附近的任务目标、材料和线索都有粗白边，普通物品还是细白边。刀和面粉袋会一起亮，要割几袋看难度。左上角看目标、进度和目的地。需要去别处找东西时，按住 **Tab** 查起点。
- **抬头看盗梦镜厅。** 天花板映出整间餐厅，门、笼子和蜡烛的倒影也跟着变。修好了环廊餐厅、没画完的餐厅和沉船餐厅的几处鼠道。厨师正推开大房门或经过门口时，死亡幽灵暂时关不回去。

[完整改动](https://github.com/TNTcraftHIM/RatLab/blob/main/CHANGELOG.md) · [职业手册](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.zh-CN.md) · [地图手册](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.zh-CN.md)

### 安装与升级

**全员一起更新，五个插件一起换。** 三站的插件包都不含加载器，任选一份。用管理器安装的，在原配置档里更新，跳过手动安装。

1. 退出游戏。从 1.0.0 手动升级时，备份 `BepInEx/config/` 下的 `ratlab.*.cfg`，原文件留在原处。把 `BepInEx/plugins/` 及子目录里的旧 Rat Lab DLL 移到游戏目录外备份。试玩包留下的 `RatLab.dll`、`RatLab.Multiplayer.dll` 和 `RatLab.MapLoader.dll` 也要移走。保留加载器和其他模组。
2. 还没装 [BepInEx 5.4.23.5 Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) 的，先把 `BepInEx_win_x64_5.4.23.5.zip` 解压到 `Rat Game.exe` 所在目录。
3. 用 GitHub 版时，把 `RatLab-v1.0.1.zip` 解压到同一目录，合并 `BepInEx/` 文件夹。五个 DLL 各留一份。「Source code」压缩包里没有插件。
4. 开 **Versus** 餐厅房。在大厅按 **F8 → 玩家**，逐个点名字，确认每个人的 API、Config、QoL、Advanced 和 Rooms 都是 **1.0.1**。[安装与排错](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.md)

### 联机前须知

- 大厅通过游戏连接同步插件版本和房规。API 或 Advanced 版本核对失败时，本局沿用原版角色和任务，房主会看到原因。
- 模组局中途不能加入，掉线后要等大家回大厅。改过餐厅布局的对局不解锁成就和帽子。
- 在一台电脑上用两份游戏副本核对了五个插件的大厅设置，用三份副本测试了牧羊人报点和傀儡师的替身。**尚未验证本批次在不同电脑之间经 Steam 打完一局。** 满房、语音、真人平衡、管理器安装及与其他模组混用仍待验证。

### 附件

| 文件 | 内容 |
| --- | --- |
| `RatLab-v1.0.1.zip` | `BepInEx/plugins/` 下的五个 DLL 和根目录的 `LICENSE` |
| `SHA256SUMS.txt` | `RatLab-v1.0.1.zip` 的 SHA-256 校验值 |

### 反馈和署名

到 [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues) 反馈时，请写明版本、地图、人数、是否为房主和复现步骤。贴日志前先去掉昵称、账号、房间号和本机路径。

作者 **TNTcraft (@TNTcraftHIM)**。模组代码和文档采用 [MIT 许可证](https://github.com/TNTcraftHIM/RatLab/blob/main/LICENSE)。模组与 Sokpop Collective、Valve 无隶属关系。代码、文案、翻译和美术都有生成式 AI 参与。

</details>

![Rat Lab ★★★★★ “The place got remodeled. The chef got meaner. We got new tricks. 10/10, would raid again.” — THE RATS](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/hero.webp)

**A full overhaul of Rat Game. New roles, skills, tasks and maps.** A free, unofficial mod for [Rat Game on Steam](https://store.steampowered.com/app/3347910/Rat_Game/). Play in a private Versus lobby with one human chef.

<img src="https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/role/trickster.webp" width="32%" alt="The Trickster and five decoys"> <img src="https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/map/mirror.webp" width="32%" alt="The restaurant reflected in the ceiling of Mirror Hall"> <img src="https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/task/flour.webp" width="32%" alt="Three rats approach a flour sack with a knife">

### Changes since 1.0.0

- **Table for six.** In open space the Trickster spawns five decoys. Make a turn and three rats go left while three go right. Hide under a bowl and the fake bowls do it too.
- **Two lucky escapes.** With Versus roles on, each ordinary struggle has a tiny chance of making the chef drop you. In a closed cage, look away from other objects and hold Use (default **E**) when prompted to squeeze out. Keep holding to try again. Only you slip through, and the door stays shut. The chef gets no on-screen message for either escape.
- **Another draw.** After your first death as the Tarot Reader, press **F** to draw. The Angel revives you. Draw The Fool and you can try again after the cooldown. Once you're back, that chance is gone. To draw for a friend or pick a stand-in as the Puppeteer, aim up close. If your target moves away, the skill cancels.
- **Watch for red eyes.** Each Mole ping costs half a bar of Fullness and briefly turns the Mole’s eyes red. No other rats in sight? You ping your own position and the Shepherd can still teleport there. The Shepherd can replace a Mole who dies or leaves, but the ping cooldown carries over.
- **Look for thick white outlines.** They mark nearby task objects, supplies and clues. Other items keep their thin white outlines. The knife and flour sack light up together. Difficulty sets how many sacks to cut. Check the top left for your goal, progress and destination. If you need something from another room, hold **Tab** to see which room to search.
- **Look up in Mirror Hall.** The ceiling reflects the restaurant, right down to the doors, cage and candles. We also fixed rat tunnels in Ring Corridor, Unfinished Diner and Sinking Bistro. Ghosts of dead rats can’t slam a room door shut while the chef is pushing it open or walking through.

[Full changelog in Chinese](https://github.com/TNTcraftHIM/RatLab/blob/main/CHANGELOG.md) · [Roles](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.md) · [Maps](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.md)

### Install or update

**Everyone updates together, all five plugins at once.** Choose one Rat Lab package. All three sites distribute the plugins without the loader. If you use a mod manager, update in the same profile and skip the manual install.

1. Close the game. Upgrading from 1.0.0 by hand? Back up `ratlab.*.cfg` in `BepInEx/config/` and leave the originals in place. Move the old Rat Lab DLLs from `BepInEx/plugins/` and its subfolders to a backup outside the game folder. Include any `RatLab.dll`, `RatLab.Multiplayer.dll` or `RatLab.MapLoader.dll` left by test builds. Keep the loader and other mods.
2. If you don’t have [BepInEx 5.4.23.5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5), extract `BepInEx_win_x64_5.4.23.5.zip` next to `Rat Game.exe`.
3. For the GitHub package, extract `RatLab-v1.0.1.zip` into that same folder. Merge the `BepInEx/` folders. Keep one copy of each DLL. The “Source code” archives don’t contain the plugins.
4. Host a **Versus** lobby in the restaurant. Open **F8 → Players** and select each name. Check that API, Config, QoL, Advanced and Rooms all show **1.0.1** for everyone. [Install guide and troubleshooting](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.en.md)

### Before you play

- The lobby shares plugin versions and rules over the game connection. If the API or Advanced version check fails, the host sees why and the round uses the original roles and tasks.
- Nobody can join a modded round midway. Disconnected players can rejoin in the lobby. Rounds in a modified restaurant don’t unlock achievements or hats.
- On one PC, we checked lobby settings for all five plugins with two clients and tested Shepherd pings and the Puppeteer’s disguise with three clients. **A full Steam round on separate PCs has not yet been verified for this build.** Full lobbies, voice chat, balance with real players, mod managers and other mods remain untested.

### Files

| File | Contents |
| --- | --- |
| `RatLab-v1.0.1.zip` | Five DLLs in `BepInEx/plugins/` and `LICENSE` at the ZIP root |
| `SHA256SUMS.txt` | SHA-256 checksum of `RatLab-v1.0.1.zip` |

### Feedback and credits

Report problems on [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues). Include the version, map, player count, whether you hosted and steps to reproduce. Remove names, account IDs, lobby IDs and local paths from any log you paste.

Made by **TNTcraft (@TNTcraftHIM)**. Rat Lab’s own plugins and documentation are under the [MIT License](https://github.com/TNTcraftHIM/RatLab/blob/main/LICENSE). This is a fan-made mod with no connection to Sokpop Collective or Valve. Generative AI helped with code, writing, translations and art.
