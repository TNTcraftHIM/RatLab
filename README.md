# Rat Lab

[![Verify RatLab](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml/badge.svg)](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml)

Rat Game 的非官方 Windows / Steam 模组。一个公共 API，三个彼此独立的插件。开发预览，基于 **Build 27255890** 做过本地编译与接口核对。单人练习已验证。真人联机和大房间压力测试待完成。

## 我该装哪几个？

| 目的 | 房主 | 朋友 | 怎么用 |
| --- | --- | --- | --- |
| 只扩容或多厨 | API + Multiplayer | 原版 | 左上角 RAT LAB 调人数，默认 16 人、1 厨师 |
| 只开轻度救援规则 | API + QoL | 原版 | 在房间设置分别开启逆风开笼、数独开笼 |
| 玩六职业对抗 | API + Advanced | 每人 API + Advanced | 默认按 F6 自选，房主也可开启“随机均分职业” |
| 以上全部 | 四个都装 | 每人 API + Advanced | 先定人数，再定本局规则 |

Multiplayer 和 QoL 按仅房主安装设计。Advanced 只在普通对抗且所有在场玩家确认后运行。若有人未确认，本局不启用进阶玩法，不会踢人，房主插件照常工作。

**升级进阶版时，全员都要换成本次的 API 和 Advanced。** 本版使用 `ratlab.advanced.v4` 协议，旧版无法参与确认。

首次安装需要 [BepInEx 5 Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)。把选中模块目录里的 `BepInEx` 合并到游戏根目录。只安装 API 时没有面板或规则变化。所有模块均可在退出游戏后单独移出。见 [安装与停用](docs/install.txt)。

## 先试哪一局？

想一次试齐六种职业，建议 7 人单厨，打开“随机均分职业”。选定厨师后，6 只鼠各得一个不同的职业。人数更少时随机抽取不重复的职业，更多时各职业人数最多相差一只。默认自选允许多人选择同一职业。

老鼠按 F 使用职业技能，飞鼠在下落时按住空格滑翔。侦察员和通灵师可再按 F 提前收招，通灵师要先飞回身体旁边。厨师空手且离笼超过 3 个游戏单位时，按左 Shift 或手柄 RT **敲锅听声**，或按 C 趴下蓄力 **屏息**。F 仍控制手电。

所有进阶技能都能重复使用，短冲和挣脱各算自己的冷却，呼雷、敲锅和屏息按团队冷却。把[速查卡](guide/card.html)发给队友。想核对技能冷却、能量恢复和反制条件，请看[玩法设计](docs/design.md)。

## 开发入口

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

用自己的游戏安装路径替换示例值。产物位于 `.artifacts/dist/`。脚本不写入 Steam 目录，不上传任何文件。离线图鉴由 `python guide/build.py` 生成，收录 302 条原版记录、66 个联网预制体和 21 条玩法或提案。

## 从这里继续

- [单人练习与键位](extensions/Practice/README.md) · [为什么用听声替代电脑回退](docs/chef-study.md)

- [架构与设计决策](docs/architecture.md) · [游戏接口与权限](docs/hooks.md) · [进阶联机协议](docs/protocol.md)
- [代码规范](CONTRIBUTING.md) · [维护、排查与发布](docs/maintenance.md) · [变更记录](CHANGELOG.md)
- [实测方案](docs/playtest.md) · [研究资料与取舍](docs/references.md)
- [协作入口](AGENTS.md) · [任务提示词](docs/prompts.md) · [项目技能](.agents/skills)

仓库不包含游戏文件、反编译源码或用户配置。游戏及其商标归原权利人。项目尚未对外发布，也未选择对外授权许可。
