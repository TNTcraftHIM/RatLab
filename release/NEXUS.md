# Rat Lab · Nexus Mods

![A hand reaches for a tomato. The tomato slides away.](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/tomato.webp)

**That tomato wasn’t there a second ago.**

Rat Lab is a free, unofficial mod for [Rat Game on Steam](https://store.steampowered.com/app/3347910/Rat_Game/). It adds 11 rat roles, 8 chef styles and a restaurant that changes six different ways. English and Simplified Chinese, following your game language.

**Play in a private lobby with friends who agree to the rules.** Everyone needs the same version. One host can’t install it for the group.

## Eleven rats. None of them behave.

Every rat gets a role by default.

![Trickster](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/role/trickster.webp)

**Trickster.** Six are fake. Take your time.

![Magician](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/role/magician.webp)

**Magician.** Got one. Hang on.

![Wisp](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/role/wisp.webp)

**Wisp.** You can barely see the rat. You can see the cheese.

- **Brawler.** Don’t hold it too long.
- **Glider.** Rats can’t fly. Nobody told this one.
- **Medium.** Your body is leaving without you.
- **Puppeteer.** That tomato again.
- **Shaman.** One bolt from across the room. He lets go.
- **Tarot Reader.** Read a friend’s fortune. Sorry, friend.
- **Scout.** Wall? What wall?
- **Wildcard.** A new trick every 30 seconds. Not this time.

## The chef has had enough

Pick from up to three styles at the start of the round. Only one available? It’s yours.

![Warden](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/role/scarecrow.webp)

**Warden.** The chef doesn’t run. He has a robot.

![Phantom](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/role/cloak.webp)

**Phantom.** Good cheese? Don’t turn around.

![Gambler](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/role/gambler.webp)

**Gambler.** Three bowls. One guess.

- **Gunslinger.** This restaurant ain’t big enough for the both of us.
- **Exiler.** Don’t step in the light.
- **Echo.** Bong. Nobody move.
- **Hunter.** You left footprints.
- **Shepherd.** He was on your side a second ago.

The rat the Shepherd turns becomes **the Mole**. From then on, it wins with the chef. [Role guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.md)

## Now showing

Same restaurant, six ways to ruin it.

![Sinking Bistro](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/map/sinking.webp)

**Ratanic** · Sinking Bistro. Every finished task lets in more water. They’re enjoying the view.

![Unfinished Diner](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/map/unfinished.webp)

**The Ratrix** · Unfinished Diner. Rats slip right through the white furniture. The chef goes around.

![Blood Moon](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/map/blood-moon.webp)

**NosfeRATu** · Blood Moon. Thunder kills the lights. It takes another strike to get them back.

![Mirror Hall](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/map/mirror.webp)

**Ratception** · Mirror Hall. Say hi to the guy upstairs.

![Gravity Hall](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/map/gravity.webp)

**2001: A Rat Odyssey** · Gravity Hall. Dinner is on the ceiling.

![Different Every Night](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/map/every-night.webp)

**Groundhog Night** · Different Every Night. The tables moved again. So did the ramp.

## More ways to ruin dinner

![Flour bursts over three rats](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/task/flour.webp)

**Seven extra tasks.** Cut a flour sack: three colors go in, one comes out. Pull twenty paper towels, one at a time. Run two microwaves at once, clog both toilets, steal the ring and the reserved sign, blow out the candles only to light them again, and set fire to the napkins.

**The chef can sabotage your work.** You open the faucet. He shuts it.

The host switches everything on and off from one board, under **F8** in the lobby.

## Install

**Rat Lab v1.0.0 · Plugins 1.0.0 · `RatLab-v1.0.0-Nexus.zip`** · Windows x64 · Rat Game build 27255890

**Updating by hand?** Close the game. Back up your settings, then move the old Rat Lab DLLs out of `BepInEx/plugins/` and its subfolders. Keep the backup outside the game folder. Extracting the new ZIP won’t remove older files like `RatLab.MapLoader.dll`, `RatLab.dll` or `RatLab.Multiplayer.dll`.

1. Close the game. This ZIP requires [BepInEx 5.4.23.5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5). If you need the loader, extract `BepInEx_win_x64_5.4.23.5.zip` next to `Rat Game.exe` first.
2. Open the Rat Lab ZIP and merge its `BepInEx/` folder into the game folder. You should now have five Rat Lab DLLs in `BepInEx/plugins/`.
3. Start the game. In the lobby, open **F8 → Players**. Check that everyone reports the same versions of all five Rat Lab plugins (API, Config, QoL, Advanced and Rooms).

Vortex hasn't been tested. Don't mix a manual install with a mod manager.

To uninstall, remove the five Rat Lab DLLs or uninstall Rat Lab in your mod manager. The [install guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.en.md) covers backups and fixes.

## Your first round

1. Everyone installs the same version. One player hosts a **Versus** lobby in the restaurant with a human chef. Wait for everyone before you start.
2. Check the top of the screen for your role and controls. Most rat skills use **F**. Hold **Tab** to see your tasks. The chef uses **Sprint** (default **Left Shift**).
3. To pick a map, the host opens **F8 → Maps → Restaurant layout** and selects **Pick a map**.

## Good to know

- Earlier builds ran with up to three isolated game instances on one PC. We haven’t verified a full Steam round on separate PCs with this build. Full lobbies, mod manager installs and compatibility with other mods remain untested.
- Nobody can join a modded round midway, and a player who disconnects can't come back until the lobby.
- If the API or Advanced version check fails, that round uses the original roles and tasks. The host sees who to check.
- Rounds in a modified restaurant don't unlock achievements or hats.
- The host can adjust the Steam lobby limit. It defaults to 16 players, including the chef.
- Rat Lab uses the game connection to share plugin IDs, versions, lobby network IDs and the host’s rules, then syncs roles, tasks and maps during play. The host’s log keeps a round summary without player names or IDs.

## 中文

**那颗番茄刚才不在这儿。**

Rat Lab 是 Rat Game 的免费模组，非官方。**和朋友先说好规则，再开私人房。** 一起玩的人都要装同一版，只有房主装不行。

- **11 种老鼠，没一只老实的。** 魔术师「抓到了。等等。」、欺诈师「六只是假的。慢慢挑。」、飞鼠「老鼠不会飞。没人通知它。」，另外八种在上面。
- **厨师受够了，有 8 种流派。** 开局最多三选一，只有一种就直接上场。守望者「厨师不用跑。他有机器人。」、隐行者「好吃吗？别回头。」、赌徒「三只碗，猜一次。」
- **今晚放映，六种放法：** 《泰坦尼鼠》（沉船餐厅）、《骇客鼠国》（没画完的餐厅）、《诺斯费拉鼠》（血月烛海）、《盗梦鼠间》（盗梦镜厅）、《2001 太空漫鼠》（失重厅）、《土拨鼠之夜》（每晚都不一样）。
- **7 项新任务。** 割面粉袋，进去三种颜色，出来一种。抽纸，二十张，一张一张抽。还有同时开两台微波炉，堵上男女厕，偷走戒指和预订牌，吹灭蜡烛再点回来，把纸团凑到蜡烛上烧掉。厨师能破坏进度。

按键和对付办法见[职业手册](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.zh-CN.md)。

**手动更新**　退出游戏，备份配置，把 `BepInEx/plugins/` 及其子目录里的旧 Rat Lab 插件移到游戏目录外。直接覆盖会留下旧的 `RatLab.MapLoader.dll`、`RatLab.dll` 或 `RatLab.Multiplayer.dll`。

**安装**　插件包 1.0.0。退出游戏，先单独安装 [BepInEx 5.4.23.5 Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)，再把模组包里的 `BepInEx/` 合并到 `Rat Game.exe` 所在的文件夹。进大厅按 **F8 → 玩家**，逐个点名字，确认每个人都上报了五个 Rat Lab 插件（API、Config、QoL、Advanced、Rooms），版本一致。更新和卸载见[安装说明](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.md)。

**开局**　一个人开 Versus 餐厅房，选真人当厨师，等大家到齐再开。屏幕上方会告诉你职业和按键，老鼠按住 **Tab** 看任务。想改规则或换地图，房主在大厅按 **F8**。

**先知道这些**　早期版本在同一台电脑上用过最多三份隔离副本联机。本版还没在不同电脑上通过 Steam 验证完整一局。满房、管理器安装和与其他模组的兼容性也还没测过。中途不能加入，掉线的人要等回到大厅。带地图改动的对局不解锁成就和帽子。

**联机数据**　房主能调 Steam 房间人数，默认含厨师共 16 人。模组通过游戏连接同步插件标识、版本、大厅网络编号、房规和局内玩法。房主日志里的单局汇总不含玩家姓名或编号。

## Feedback and credits

Report problems on [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues) or in the comments here. Say which version, which map, how many players and whether you hosted. Remove names, account and lobby IDs, and local paths from any log you paste. 有问题在 [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues) 或这里留言，贴日志前先去掉昵称、账号、房间号和本机路径。

Made by **TNTcraft (@TNTcraftHIM)**. Rat Lab’s [source code and documentation](https://github.com/TNTcraftHIM/RatLab) are under the MIT License. Rat Game and its assets belong to their owners. This is a fan-made mod with no connection to Sokpop Collective or Valve.

**AI use.** Rat Lab includes AI-generated code, interface elements, translations and documentation. OpenAI Codex and Anthropic Claude helped develop the mod and write this page. Generative AI also contributed to the promotional design. Four restaurant layouts grew out of prototypes made with Google Antigravity.

**AI 使用说明**　模组包含生成式 AI 参与制作的代码、界面、翻译和文档。OpenAI Codex 和 Anthropic Claude 参与开发及本页撰写，宣传设计也使用了生成式 AI。四种餐厅布局改编自用 Google Antigravity 制作的原型。
