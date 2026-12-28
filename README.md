# Rat Lab

[![Verify RatLab](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml/badge.svg)](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml)

Rat Game 的非官方 Windows / Steam 模组。**v13.1 开发预览**面向 **Build 27255890**，四个插件的版本均为 **0.0.13.1**。普通对抗固定一名真人厨师。Steam 跨机联机与大房压力仍待验证。

## 怎么装

**进阶联机请全员更新到同一套 v13.1 四插件。** 先退出游戏，把对应压缩包解压到 `Rat Game.exe` 所在目录。进阶频道为 `ratlab.advanced.v13`，进同一房间请使用同版插件。

| 当前安装情况 | 操作 |
| --- | --- |
| 首次安装 | 解压 `RatLab-v13.1.zip`。包内含 BepInEx 5.4.23.5 Windows x64、四个插件和 `RatLab-Docs/` 指南 |
| 已有兼容的 [BepInEx 5 Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) | 解压 `RatLab-v13.1-Update.zip`，同名文件选**全部替换**。只覆盖四个插件，保留加载器、配置和其他模组 |
| 有旧版单文件或重复副本 | 先把旧副本移出游戏目录，尤其是 `RatLab.Multiplayer.dll` 和 `RatLab.dll`，再按上面两种情况选包 |

进阶局使用 API、Config、QoL 和 Advanced 四个模块。若只想调人数、轮班或救援，房主可只装 API、Config 和 QoL，朋友可用原版。独立模块包均不含加载器。检查版本、更新离线指南和回退步骤见[安装说明](docs/install.txt)。

## 房主怎么改规则

标题页点 **RAT LAB · 房间规则** 预设选项。房主在大厅等待时可按 **F8**，或对准第三张 **模组设置** 便签按使用键。打开默认关闭的 **进阶对抗**，再选择鼠职、流派、地图和任务。改动自动保存，开局锁定。换人开房时退出旧房间，由新房主另建即可。对局中途不迁移房主。

“追逐参数”“侦察与支援参数”“厨师参数”分别有 13、11、11 项，共 [35 项技能参数](docs/design.md#技能参数)。**应用本版平衡**仅恢复敲锅预警与标记、离体储备与冷却及回充、滑翔下降速度与耗体这 7 项。全为默认值时按钮隐藏。新增的两项滑翔推力加成可在“追逐参数”单独调整。

## 第一局怎么玩

默认房间上限 16 人，进阶局默认最多 3 只技能鼠。8 人局里，厨师 1 名，先锋、游侠、支援各 1 只，另有 4 只普通鼠。多数鼠职按 **F** 或手柄方向键右，飞鼠用移动和跳跃键，百变鼠按当前技能操作。以下均为默认值。

### 隐身鬼

1. 厨师空手按 **左 Shift / RT**。两声钟响，身体在 **0.7 秒**内渐隐。隐身不限时，走动和观察照常。
2. 完全隐身后再按 **左 Shift / RT** 或原版使用键（默认 **E**）。三声钟响，身体在 **1.05 秒**内渐显。过渡中不能切换。
3. **完全显形后再按一次使用键抓鼠。** 用来显形的那次按键只负责显形。隐身鬼无冷却，完全显形后空手可立即再次隐身。

从起手到完全显形，厨师不能抓鼠、拿物、操作机关、搬笼或屏息。鼠队仍能听到随距离变化的配乐，听到显形的第一声钟就可以转弯躲开。厨师的脚步声、接近震动、近身跳吓画面和手电光消失。侦察员看不到厨师轮廓，任务标记照常。其他鼠的脚步和交互不受影响。

### 鼠队

- **飞鼠**　空手朝墙走就能爬，按跳跃蹬开耗体 25%。下落时按住跳跃并控制方向，水平推力比原版空中移动高 25%，每秒耗体 18%。再按住左 Shift 或 RT 冲刺，追加 45 个百分点，合计比原版冲刺推力高 70%。原版冲刺每秒另耗 20%，共耗 38%。滑翔每秒最多下降 0.6 个单位。松键或耗尽体力后，剩余落差过大仍会摔晕。
- **被关进笼**　只有魔术师能换位、通灵师能离体，百变鼠按当前技能判定。入笼会中断侦察、滑翔和跳板，保留冷却与剩余储备。被厨师抱着时，格斗者仍可连按 F 10 次挣脱，魔术师仍可换位。
- **分配职业**　名额可调 0～10。打开“全员职业”后忽略名额，发齐可用职业后仅侦察员、诈骗师、飞鼠可重复。单鼠局排除魔术师和跳板鼠。百变鼠默认每 30 秒换招。复活保留职业和冷却。详见[分配规则](docs/design.md#怎么分队)与[十种鼠职](docs/design.md#鼠队)。

### 其他流派和房间规则

- **厨师**　空手按左 Shift 或 RT 发动主技能，笼边也能用。敲锅听声、稻草人、飞扑和小票封条按开局鼠数冷却。1～7 只为 30 秒，8～11 只为 26 秒，12 只起为 22 秒。按 C 或手柄 L3 趴下屏息。[搬空笼](docs/design.md#厨师通用工具)默认关闭。
- **大房抱鼠加速**　默认开启。开局 6、8、12 只鼠起，抱鼠时分别快 15%、25%、35%。空手追逐和拿物不变。想轮流当厨师，房主可在 [QoL](docs/design.md#房主-qol) 开启“厨师轮班”。
- **餐厅**　[随机任务点和随机复活法阵](docs/design.md#餐厅换场)默认开启。按 Tab 查看任务所在房间。额外任务默认关闭。开启[双炉齐鸣](docs/design.md#双炉齐鸣)后，让厨房和储藏室的微波炉同时关门运转即可达成，主线、分数和胜负不变。

## 练习与速查

打开[独立练习房](extensions/Practice/README.md)后，默认练 **X 魔术师**。按 **N** 从侦察员视角看隐身鬼，**G** 切换隐身与显形，**F** 试侦察。按 **6** 操作厨师，**V** 换流派。按 **9** 练飞鼠，**T** 到墙脚，**G** 到空中。**H** 打开练习选单，**R** 重练。

完整包内的 `RatLab-Docs/` 提供速查卡、图鉴和预算试算。预算工作台可逐个查看动作、切换局面、调整共享点值，再导出操作与评分两张表。试算只影响当前页面。仓库内可查[对抗手册](docs/design.md)、[职业与能力预算](docs/roles.md)和[项目状态](docs/status.md)。若持预订牌后卡住或黑屏，请在重启前[保存日志](docs/maintenance.md)。

## 开发入口

从[维护索引](docs/README.md)进入，先核对[验证记录](docs/verification.md)、[待办](docs/todo.md)与[工程交接](docs/engineering.md)。

| 任务 | 入口 |
| --- | --- |
| 设计与评审 | [白皮书](docs/whitepaper.md) · [能力模型](docs/ability-model.md) · [点值和示例](docs/roles.md) · [单厨对抗研究](docs/party-design.md) · [候选点验收](docs/slot-review.md) |
| 模组开发 | [架构](docs/architecture.md) · [API 与脚手架](docs/api.md) · [接入点](docs/hooks.md) · [协议](docs/protocol.md) |
| 验证与交付 | [实测计划](docs/playtest.md) · [维护手册](docs/maintenance.md) · [变更记录](CHANGELOG.md) |
| 日常协作 | [代码规范](CONTRIBUTING.md) · [仓库入口](AGENTS.md) · [提示词](docs/prompts.md) · [项目技能](.agents/skills) |
| 调研 | [参考来源](docs/references.md) · [厨师反制与冷却](docs/chef-study.md) |

有 .NET 10 SDK 时，运行 `dotnet test tests/RatLab.Tests -c Release` 即可测试纯规则与模拟会话。离线图鉴用 `python guide/build.py` 生成。完整仓库检查用 `python -B eng/verify.py`，需 Python 3.10+、Node.js 20+ 与 .NET 10 SDK，无需安装 npm 包。实际打包另需 Windows x64、PowerShell 7 和本机游戏副本。

~~~powershell
$env:RATLAB_GAME_DIR = 'D:\SteamLibrary\steamapps\common\rat game'
./eng/prepare.ps1
./eng/smoke.ps1
./eng/package.ps1
~~~

使用自己的游戏目录。产物位于 `.artifacts/dist/`。脚本不写入 Steam 目录，不上传任何文件。仓库不含原版游戏文件、反编译源码或用户配置。游戏与商标归原权利人。项目尚未对外发布或选定对外授权许可。
