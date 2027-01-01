# Rat Lab · Thunderstore

![One chef, rats with jobs](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/hero.webp)

**One chef, a kitchen full of rats.** You grab one, and it swaps places with the teammate who came to save it. You chase it into the dining room, and the tables are floating.

Rat Lab is an unofficial mod for Rat Game on Steam. It gives Versus mode roles to play, new tasks and restaurants that won't stay the way you left them. English and Simplified Chinese, following your game language.

**Everyone in the lobby needs the same version.** One host can't install it for the group.

## Rats with tricks

![The chef marches off with a rat’s body while its ghost claws at his face](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/medium.webp)

**11 roles, and every rat gets one by default.** Burst into a crowd of fakes. Leave your body and roam as a ghost. Kick off a wall and glide over the tables. Get carried off, then swap places with a friend so the chef is holding them instead. [Role guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.md)

![The cage springs open and five rats scatter: a crowd of fakes, a faded one, a tomato with legs and a glider](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/cage-break.jpg)

## Chefs with worse ones

![A robot chef chases a rat across the dining room](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/role-robot.jpg)

**8 chef styles.** Pick from up to 3 at the start. Send a robot after the rats or recruit a mole. Only the Gunslinger sees the laser sight. Hold **Sprint** to aim and let go when a white ring marks a rat. As the Gambler, hold **Sprint** empty-handed to see a circle at your feet and let go to cast it. When it fades, it picks an eligible rat inside at random. Lift one of three bowls. Guess right? Grab the rat.

**The chef can sabotage your work.** Empty-handed, the chef can hold **E** at the bell, paper towel dispenser or computer. Shutting off a faucet or beer tap counts too. On the same task, each hit removes a smaller share of the current progress, first half, then a quarter, then an eighth.

## Six restaurants, one address

Six maps give you 15 restaurant layouts. Pick a map or choose **Random overhaul** to draw from all six, skipping the one you just played.

![Half the dining room turns blank white and the other half gets its color back](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/swap.webp)

- **Unfinished Diner.** Rats can run through the white furniture or jump on top. The chef has to go around.
- **Blood Moon.** A normal restaurant, until thunder puts out the lights and turns the moon red.
- **Sinking Bistro.** Your view tilts. Water floods the north end and spreads south as the rats finish tasks.
- **Mirror Hall.** A second dining room hangs overhead, with an upside-down chef in it.
- **Gravity Hall.** Up the ramp and across five floating platforms.
- **Different Every Night.** Draw one of 10 layouts, including **Open Kitchen** and **Closing Time**. Play it twice in a row and the layout changes. [Map guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.md)

![The restaurant lights go out and red moonlight pours through the windows](https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/thunder.webp)

## More ways to ruin dinner

- **7 extra tasks.** Cut open flour sacks with a knife and turn nearby rats white. Burn paper balls at a candle. Clog both toilets, run two microwaves at once, steal the ring and the reserved sign, blow out table candles and relight them, or pull 20 paper towels.
- **Poisoned traps and a cage that moves.** Get caught in a poisoned trap and only a teammate can save you.
- **Extra rooms and dividers.** Add a room between the office and storage, put a divider between tables, or do both.
- **One settings board.** The host presses **F8** in the lobby to switch roles, tasks and maps on and off.

## Install

**Rat Lab v57 · Plugins 0.0.57 · `RatLab-v57-Thunderstore.zip`** · Windows x64 · Rat Game build 27255890

**With a mod manager.** Rat Lab lists `BepInEx-BepInExPack-5.4.2305` as a dependency. Check that your profile contains both Rat Lab and the loader, then launch the game from the manager.

**Updating by hand?** Close the game and move the old Rat Lab plugins from `BepInEx/plugins/` and its subfolders to a backup outside the game folder. Include any `RatLab.MapLoader.dll`, `RatLab.dll` and `RatLab.Multiplayer.dll` files.

**By hand.** Close the game. Install [BepInEx 5.4.23.5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) next to `Rat Game.exe` if you don't have it yet. Copy the five DLLs from the ZIP's `plugins/` folder into `BepInEx/plugins/`.

In the lobby, open **F8 → Players**. Check that everyone reports the same versions of all five Rat Lab plugins (API, Config, QoL, Advanced and Rooms). Don't mix a manual install with a mod manager.

To uninstall, remove the five Rat Lab DLLs or uninstall Rat Lab in your mod manager. The [install guide](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.en.md) covers backups and fixes.

## Your first round

1. Everyone installs the same version. One player hosts a **Versus** lobby in the restaurant with a human chef. Wait for everyone before you start.
2. Check the top of the screen for your role and controls. Most rat skills use **F**. Hold **Tab** to see your tasks. The chef uses **Sprint** (default **Left Shift**).
3. To pick a map, the host opens **F8 → Maps → Restaurant layout** and selects **Pick a map**.

## Good to know

- We tested multiplayer with up to three isolated copies of the game on one PC. We haven't played a full round over Steam on two separate PCs yet. Full lobbies, mod manager installs and compatibility with other mods remain untested.
- Nobody can join a modded round midway, and a player who disconnects can't come back until the lobby.
- If the API or Advanced version check fails, that round uses the original roles and tasks. The host sees who to check.
- Rounds in a modified restaurant don't unlock achievements or hats.
- The lobby limit is 16 players by default, including the chef.
- Rat Lab shares plugin names, versions, lobby network IDs and the host's rules with the people in your lobby. It doesn't contact any other server.

## 中文

**一名厨师，一窝老鼠。** 你刚把鼠抓起来，它就和赶来救人的队友换了位置。再追到餐厅，发现桌子全飘到了半空。

**所有人都要装，而且要装同一个版本。** 只有房主装不行。

- **11 种老鼠职业，默认每只都有。** 炸成一群假身，灵魂出窍，蹬墙滑翔，被抱着走的时候和队友换位。[职业手册](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/roles.zh-CN.md)
- **8 种厨师流派，开局最多三选一。** 派机器厨师去追，或策反一只鼠当内鬼。枪手按住冲刺键瞄准，白圈套住老鼠就松开决斗。激光和白圈只有枪手看得见。赌徒空手按住冲刺键看圈，松开放在原地。圈灭时，从圈内符合条件的老鼠中随机抽一只。三只碗只能揭一只，猜对了还得亲手抓。
- **厨师会搞破坏。** 空手对准服务铃、抽纸架或电脑，长按 **E**。关掉水龙头或酒头也算。同一项任务每次都按当时的进度算，先扣一半，再扣四分之一、八分之一……
- **6 张地图，15 种餐厅布局。** 「随机大改」从六张图里抽，不会连着两局抽中同一张。「每晚都不一样」有 10 种摆法，包括「开放厨房」和「打烊搬家」。也可以单独扩建一间房、加桌间隔断，或两样一起用。[地图手册](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/guide/maps.zh-CN.md)
- **7 项新任务。** 割破面粉袋，旁边的老鼠全变白。把纸团凑到蜡烛上烧掉。还有堵男女厕、同时开两台微波炉、偷戒指和预订牌、吹灭蜡烛再点回来、抽 20 张纸。
- **药夹和会搬家的笼子。** 踩中药夹，只有队友救得了你。

**手动升级前**　先退出游戏，把 `BepInEx/plugins/` 和子目录里的旧版 Rat Lab 插件移到游戏目录外备份，包括 `RatLab.MapLoader.dll`、`RatLab.dll` 和 `RatLab.Multiplayer.dll`。

**安装**　插件包 0.0.57。用管理器安装时，先确认当前配置档里有 Rat Lab 和依赖项 `BepInEx-BepInExPack-5.4.2305`，再从管理器启动游戏。手装先退出游戏，装好 BepInEx 5.4.23.5 Windows x64，再把压缩包里 `plugins/` 下的五个 DLL 放进游戏的 `BepInEx/plugins/`。进大厅按 **F8 → 玩家**，逐个点名字，确认每个人都上报了五个 Rat Lab 插件（API、Config、QoL、Advanced、Rooms），版本一致。更新和卸载见[安装说明](https://github.com/TNTcraftHIM/RatLab/blob/main/docs/install.md)。

**开局**　一个人开 Versus 餐厅房，选真人当厨师，等大家到齐再开。屏幕上方会告诉你职业和按键，老鼠按住 **Tab** 看任务。想改规则或换地图，房主在大厅按 **F8**。

**先知道这些**　我们在同一台电脑上最多开三份游戏测试过联机，还没在两台电脑上通过 Steam 打完一局。满房、管理器安装和与其他模组的兼容性也还没测过。中途不能加入，掉线的人要等回到大厅。带地图改动的对局不解锁成就和帽子。

## Feedback and credits

Report problems on [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues) or in the comments here. Say which version, which map, how many players and whether you hosted. Remove names, account and lobby IDs, and local paths from any log you paste. 有问题在 [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues) 或这里留言，贴日志前先去掉昵称、账号、房间号和本机路径。

Made by **TNTcraft (@TNTcraftHIM)**. Rat Lab's code and documentation are under the MIT License. Rat Game and its assets belong to their owners. This is a fan-made mod with no connection to Sokpop Collective or Valve.

Generative AI contributed to the code, interface, translations, documentation and promotional design. OpenAI Codex and Claude helped write this page. Four restaurant layouts were adapted from prototypes developed with Antigravity.
