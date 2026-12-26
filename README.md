# Rat Lab

[![Verify RatLab](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml/badge.svg)](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml)

Rat Game 的非官方 Windows / Steam 模组。一个公共 API，三个彼此独立的插件。开发预览，基于 **Build 27255890** 做过本地编译与接口核对。真人联机和大房间压力测试待完成。

## 我该装哪几个？

| 目的 | 房主 | 朋友 | 怎么用 |
| --- | --- | --- | --- |
| 只扩容或多厨 | API + Multiplayer | 原版 | 左上角 RAT LAB 调人数，默认 16 人、1 厨师 |
| 只开轻度救援规则 | API + QoL | 原版 | 在房间设置分别开启逆风开笼、数独开笼 |
| 玩职业对抗 | API + Advanced | 每人 API + Advanced | 开启进阶对抗，大厅按 F6 选职业，等全部确认 |
| 以上全部 | 四个都装 | 每人 API + Advanced | 先定人数，再定本局规则 |

“朋友使用原版”是房主插件的设计目标。Advanced 只在普通对抗且所有在场玩家确认后运行。缺少确认会关闭该局进阶玩法，不会踢人。其余两个插件继续工作。

首次安装需要 [BepInEx 5 Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)。把选中模块目录里的 `BepInEx` 合并到游戏根目录。只安装 API 时没有面板或规则变化。所有模块均可在退出游戏后单独移出。见 [安装与停用](docs/install.txt)。

## 先试哪一局？

建议从 6 人单厨开始。每人选一个老鼠职业，原版依然决定谁当厨师。诈骗师用嘲讽声换短冲和假警报，格斗者能在远离笼子时挣脱，侦察员在至少两只活鼠被抓后报守卫人数。厨师可以牺牲追击时间回退一道电脑题。[速查卡源码](guide/card.html)可直接在浏览器打开。[玩法设计](docs/design.md)记录了持续时间、次数与反制。

## 三种开发入口

| 需要做什么 | 第一步 |
| --- | --- |
| 没有安装游戏，先跑规则与会话模拟 | `dotnet test tests/RatLab.Tests -c Release` |
| Windows 上验证八种插件组合 | 先运行 `./eng/prepare.ps1`，再运行 `./eng/smoke.ps1`，不需要游戏 |
| 在本机编译和打包 | [维护手册](docs/maintenance.md) |
| 做新的独立插件 | [API 手册与脚手架](docs/api.md) |

~~~powershell
# 从仓库根目录执行，使用 PowerShell 7、.NET 10 SDK 和 Python 3.10+
$env:RATLAB_GAME_DIR = 'D:\SteamLibrary\steamapps\common\rat game'
./eng/prepare.ps1
./eng/package.ps1
~~~

用自己的游戏安装路径替换示例值。产物位于 `.artifacts/dist/`。脚本不写入 Steam 目录，不上传任何文件。离线图鉴由 `python guide/build.py` 生成，收录 302 条原版记录、66 个联网预制体和 17 条玩法或提案。

## 从这里继续

- [架构与设计决策](docs/architecture.md) · [游戏接口与权限](docs/hooks.md) · [进阶联机协议](docs/protocol.md)
- [代码规范](CONTRIBUTING.md) · [维护、排查与发布](docs/maintenance.md) · [变更记录](CHANGELOG.md)
- [实测方案](docs/playtest.md) · [研究资料与取舍](docs/references.md)
- [协作入口](AGENTS.md) · [任务提示词](docs/prompts.md) · [项目技能](.agents/skills)

仓库不包含游戏文件、反编译源码或用户配置。游戏及其商标归原权利人。项目尚未对外发布，也未选择对外授权许可。
