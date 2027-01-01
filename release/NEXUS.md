# Rat Lab · Nexus Mods

![Rat Lab. One of these tomatoes is a rat.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/hero.webp)

**11 rat roles. 8 chef styles. One restaurant, six ways to ruin it.**

A free, unofficial mod for [Rat Game on Steam](https://store.steampowered.com/app/3347910/Rat_Game/). Play it in a private lobby with friends who agree to the rules.

**Everyone in the lobby needs the same version** · Windows x64 · Needs [BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) · English and 简体中文

![Eleven rats. None behave.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/h-rats.png)
![Trickster: Six are fake. Take your time.; Wisp: You can barely see the rat. You can see the cheese.; Puppeteer: That tomato wasn’t there a second ago.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/rats-1.webp)
![Brawler: Don’t hold it too long.; Glider: Rats can’t fly. Nobody told this one.; Medium: Your body is leaving without you.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/rats-2.webp)
![Shaman: One bolt from across the room. He lets go.; Scout: Wall? What wall?; Tarot Reader: Read a friend’s fortune. Sorry, friend.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/rats-3.webp)
![Magician: Got one. Hang on.; Wildcard: A new trick every 30 seconds. Not this time.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/rats-4.webp)

Every rat gets a role by default. [What each one does, and how to beat it](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.md)

![The chef has had enough](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/h-chefs.png)
![Warden: The chef doesn’t run. He has a robot.; Phantom: Good cheese? Don’t turn around.; Gambler: Three bowls. One guess.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/chefs-1.webp)
![Gunslinger: This restaurant ain’t big enough for the both of us.; Exiler: Don’t step in the light.; Echo: Bong. Nobody move.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/chefs-2.webp)
![Hunter: You left footprints.; Shepherd: He was on your side a second ago.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/chefs-3.webp)

The chef picks from up to three styles when the round starts. The rat a Shepherd turns becomes **the Mole**, and from then on it wins with the chef.

![Now showing](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/h-maps.png)
![Ratanic, Sinking Bistro: Every finished task lets in more water. They’re enjoying the view.; The Ratrix, Unfinished Diner: Rats slip right through the white furniture. The chef goes around.; NosfeRATu, Blood Moon: Thunder kills the lights. It takes another strike to get them back.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/maps-1.webp)
![Ratception, Mirror Hall: Say hi to the guy upstairs.; 2001: A Rat Odyssey, Gravity Hall: Dinner is on the ceiling.; Groundhog Night, Different Every Night: The tables moved again. So did the ramp.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/maps-2.webp)

The host picks one, or lets the game draw and never repeat the last one.

**Want to make your own rooms?** Draw a map in the map editor, and the host loads it under **F8 → Maps → Restaurant layout**. 2 to 4 players, one chef, two tasks. It uses the game’s own furniture. Only the host needs the `.room` file, and everyone still needs the same Rat Lab version. [Start from this example](https://github.com/TNTcraftHIM/RatLab/blob/main/examples/CellarSplit/README.md)

![More ways to ruin dinner](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/h-tasks.png)
![Cut a flour sack: Three colors go in. One comes out.; Pull paper towels: Twenty sheets. One at a time.; Sabotage: You open it. He shuts it.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/tasks.webp)

Five more: run two microwaves at once, clog both toilets, steal the ring and the reserved sign, blow out the candles only to light them again, and set fire to the napkins. The host turns any of it on or off from one board, under **F8** in the lobby.

![Let them in](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/h-install.png)

**Rat Lab v1.0.0 · Plugins 1.0.0 · `RatLab-v1.0.0-Nexus.zip`** · Windows x64 · Rat Game build 27255890

1. Close the game. No mod loader yet? Extract [BepInEx 5.4.23.5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) next to `Rat Game.exe`.
2. Open the Rat Lab ZIP and merge its `BepInEx/` folder into the game folder. Every Rat Lab DLL belongs in `BepInEx/plugins/`.
3. Start the game. In the lobby, open **F8 → Players** and check that everyone reports the same version.

**Updating from an older build?** Move the old Rat Lab DLLs out first. Details below.

<details>
<summary>Your first round</summary>

1. One player hosts a **Versus** lobby in the restaurant with a human chef. Wait for everyone before you start.
2. The top of the screen shows your role and its keys. Most rat skills use **Taunt** (default **F**), the chef uses **Sprint** (default **Left Shift**). Rats hold **Tab** to see their tasks.
3. To pick a map, the host opens **F8 → Maps → Restaurant layout** and selects **Pick a map**.

</details>

<details>
<summary>Updating and uninstalling</summary>

Close the game and back up your settings. Move every old Rat Lab DLL out of `BepInEx/plugins/` and its subfolders, including `RatLab.dll` and `RatLab.Multiplayer.dll` from early builds. Keep the backup outside the game folder. Extracting a new ZIP on top doesn’t remove old files.

To uninstall, remove the Rat Lab DLLs from `BepInEx/plugins/`. Vortex hasn’t been tested. Don’t mix a manual install with a mod manager. The [install guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.en.md) covers backups and fixes.

</details>

<details>
<summary>Good to know</summary>

- We tested earlier builds with up to three copies of the game on one PC. A full Steam round on separate PCs, a full lobby, mod manager installs and other mods running alongside are still untested.
- Nobody can join a modded round midway, and a player who disconnects can’t come back until the lobby.
- If the API or Advanced version check fails, that round uses the original roles and tasks. The host sees who to check.
- Rounds in a modified restaurant don’t unlock achievements or hats.
- The host can change the Steam lobby limit. It starts at 16 players, including the chef.
- Rat Lab uses the game connection to share plugin IDs, versions, lobby network IDs and the host’s rules, then syncs roles, tasks and maps during play. The host’s log keeps a round summary without player names or IDs.

</details>

<details>
<summary>All 19 roles in words</summary>

- **Trickster.** Six are fake. Take your time.
- **Wisp.** You can barely see the rat. You can see the cheese.
- **Puppeteer.** That tomato wasn’t there a second ago.
- **Brawler.** Don’t hold it too long.
- **Glider.** Rats can’t fly. Nobody told this one.
- **Medium.** Your body is leaving without you.
- **Shaman.** One bolt from across the room. He lets go.
- **Scout.** Wall? What wall?
- **Tarot Reader.** Read a friend’s fortune. Sorry, friend.
- **Magician.** Got one. Hang on.
- **Wildcard.** A new trick every 30 seconds. Not this time.
- **Warden.** The chef doesn’t run. He has a robot.
- **Phantom.** Good cheese? Don’t turn around.
- **Gambler.** Three bowls. One guess.
- **Gunslinger.** This restaurant ain’t big enough for the both of us.
- **Exiler.** Don’t step in the light.
- **Echo.** Bong. Nobody move.
- **Hunter.** You left footprints.
- **Shepherd.** He was on your side a second ago.

</details>

<details>
<summary>中文说明</summary>

**这排番茄里，有一颗是老鼠。**

11 种老鼠、8 种厨师流派，同一家餐厅有 6 种毁法。Rat Lab 是 Rat Game 的免费模组，非官方。**一起玩的人都要装同一版，只有房主装不行。** 和朋友先说好规则，再开私人房。

- **老鼠没一只老实的。** 欺诈师「六只是假的。慢慢挑。」、幽影「你看不清它。奶酪看得清。」、傀儡师「那颗番茄刚才不在这儿。」，另外八种在上面。
- **厨师受够了。** 守望者「厨师不用跑。他有机器人。」、隐行者「好吃吗？别回头。」、赌徒「三只碗，猜一次。」，另外五种在上面。开局最多三选一。
- **今晚放映：** 《泰坦尼鼠》（沉船餐厅）、《骇客鼠国》（没画完的餐厅）、《诺斯费拉鼠》（血月烛海）、《盗梦鼠间》（盗梦镜厅）、《2001 太空漫鼠》（失重厅）、《土拨鼠之夜》（每晚都不一样）。
- **想做自己的房间？** 用地图编辑器画好一张图，房主在 **F8 → 地图 → 餐厅布局** 里载入。2～4 人，一名厨师，两项任务。家具都用原版的。只有房主需要 `.room` 图纸，所有人都要装同版 Rat Lab。[从这份示例开始](https://github.com/TNTcraftHIM/RatLab/blob/main/examples/CellarSplit/README.md)
- **7 项新任务。** 割面粉袋、抽二十张纸、同时开两台微波炉、堵上男女厕、偷走戒指和预订牌、吹灭蜡烛再点回来、把纸团凑到蜡烛上烧掉。厨师能破坏进度。

**安装**　插件包 1.0.0。退出游戏，先装 [BepInEx 5.4.23.5 Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)，再把压缩包里的 `BepInEx/` 合并到 `Rat Game.exe` 所在的文件夹。进大厅按 **F8 → 玩家**，确认每个人版本一致。

**更新**　退出游戏，备份配置，先把 `BepInEx/plugins/` 及其子目录里的旧 Rat Lab 插件移到游戏目录外。直接覆盖不会删掉旧文件。卸载见[安装说明](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.md)。

**开局**　一个人开 Versus 餐厅房，选真人当厨师，等大家到齐再开。屏幕上方会告诉你职业和按键，老鼠按住 **Tab** 看任务。想改规则或换地图，房主在大厅按 **F8**。

**先知道这些**　早期版本在同一台电脑上开三份游戏测过联机。跨电脑的 Steam 完整对局、满房、管理器安装、和其他模组一起用，都还没测过。中途不能加入，掉线的人要等回到大厅。带地图改动的对局不解锁成就和帽子。

**AI 使用说明**　模组包含生成式 AI 参与制作的代码、界面、翻译和文档。OpenAI Codex 和 Anthropic Claude 参与开发及本页撰写，宣传设计也使用了生成式 AI。四种餐厅布局改编自用 Google Antigravity 制作的原型。

</details>

Made by **TNTcraft (@TNTcraftHIM)**. [Source code and documentation](https://github.com/TNTcraftHIM/RatLab) are under the MIT License. Rat Game and its assets belong to their owners. This is a fan-made mod with no connection to Sokpop Collective or Valve.

Found a bug? [Tell us on GitHub](https://github.com/TNTcraftHIM/RatLab/issues) with the version, the map, how many players and whether you hosted. Remove names, account and lobby IDs, and local paths from any log you paste.

**AI use.** Rat Lab includes AI-generated code, interface elements, translations and documentation. OpenAI Codex and Anthropic Claude helped develop the mod and write this page. Generative AI also contributed to the promotional design. Four restaurant layouts grew out of prototypes made with Google Antigravity.
