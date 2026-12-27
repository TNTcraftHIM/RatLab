# Rat Lab

[![Verify RatLab](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml/badge.svg)](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml)

Rat Game 的非官方 Windows / Steam 模组。当前是面向 **Build 27255890** 的开发预览。默认按一位真人厨师设计。多人流程已有模拟测试，真人 Steam 联机和大房压力仍待验证。

## 怎么装

| 想玩什么 | 房主 | 朋友 |
| --- | --- | --- |
| 调人数上限或厨师人数 | API + Multiplayer | 原版即可 |
| 厨师轮班、逆风开笼或数独救援 | API + QoL | 原版即可 |
| 七种鼠职、三种厨师流派、任务换位和随机法阵 | API + Advanced | 每人 API + Advanced |
| 全部玩法 | 四个模块 | 每人 API + Advanced |

第一次使用请先安装 [BepInEx 5 Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)，再把选中模块目录里的 `BepInEx` 合并到游戏根目录。API 单装不改变玩法。退出游戏后移出对应插件即可停用。详见[安装与回退](docs/install.txt)。

**进阶联机请全员更新 API 和 Advanced。** 此版使用 `ratlab.advanced.v7`。房主打开“进阶对抗”，等所有人确认再开局。未确认齐全时本局不开进阶，不踢人。房主的 Multiplayer 和 QoL 仍可独立使用。

## 第一局怎么玩

[职业、主动操作和能力预算](docs/roles.md)列出每种玩法的团队职责及反制。合并包内打开 `RatLab-Balance.html` 可自行调整估值、比较支援组合并导出 CSV。

- Multiplayer 默认 **16 个席位、1 位厨师**。约 8 人开单厨局，就能让七种鼠职各上场一只。
- 朋友想轮流当厨师，房主可在 QoL 开启“厨师轮班”。随机局优先安排本房间当厨次数较少的人。手动点名照常。
- **鼠职和厨师流派每局自动抽取。** 开局只有 1 只鼠时，抽到的是游侠（侦察员或飞鼠）。2 只鼠时，游侠搭配一名先锋或支援。3 只鼠时，先锋、游侠、支援各 1 只。打到只剩 1 只鼠也保留原职业。厨师每 3 人抽一轮，同轮流派不重复。详见[分配规则](docs/design.md#怎么分队)。
- 老鼠按 **F** 发动技能，飞鼠用空格。厨师空手远离笼子，按 **左 Shift** 用主技能，按 **C** 趴下屏息。手持奶酪按 **G** 放诱饵。房主允许搬笼时，空手靠近关好的空笼按 **G** 换点。
- 开启进阶后，“随机任务点”和“随机复活法阵”默认开，“厨师可搬空笼”默认关。任务装置与法阵只在预选桌位间分配。水槽、燃气管等固定设施留在原处。

想自己试，先看[独立练习房](extensions/Practice/README.md)。默认进入 **X 魔术师**，按 F 从笼里换到厨师手中，按 G 切换情境。按 **J** 练习换位后回头开门救队友。按 **减号** 练萨满落雷，试着震落厨师手里的鼠或奶酪。想练厨师，按 **6** 进入练习，再按 **V** 轮换流派。联机队友可看[速查卡](guide/card.html)和[玩法设计](docs/design.md)。

## 开发入口

| 任务 | 入口 |
| --- | --- |
| 设计与评审 | [白皮书](docs/whitepaper.md) · [单厨对抗研究](docs/party-design.md) · [候选点验收](docs/slot-review.md) |
| 模组开发 | [架构](docs/architecture.md) · [API 与脚手架](docs/api.md) · [接入点](docs/hooks.md) · [协议](docs/protocol.md) |
| 验证与交付 | [实测计划](docs/playtest.md) · [维护手册](docs/maintenance.md) · [变更记录](CHANGELOG.md) |
| 日常协作 | [代码规范](CONTRIBUTING.md) · [仓库入口](AGENTS.md) · [提示词](docs/prompts.md) · [项目技能](.agents/skills) |
| 调研 | [参考来源](docs/references.md) · [厨师反制与冷却](docs/chef-study.md) |

有 .NET 10 SDK 时，运行 `dotnet test tests/RatLab.Tests -c Release` 即可测试纯规则与模拟会话。离线图鉴用 `python guide/build.py` 生成。实际打包另需 Windows x64、PowerShell 7、Python 3.10+ 和本机游戏副本。

~~~powershell
$env:RATLAB_GAME_DIR = 'D:\SteamLibrary\steamapps\common\rat game'
./eng/prepare.ps1
./eng/smoke.ps1
./eng/package.ps1
~~~

使用自己的游戏目录。产物位于 `.artifacts/dist/`。脚本不写入 Steam 目录，不上传任何文件。仓库不含原版游戏文件、反编译源码或用户配置。游戏与商标归原权利人。项目尚未对外发布或选定对外授权许可。
