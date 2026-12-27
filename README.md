# Rat Lab

[![Verify RatLab](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml/badge.svg)](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml)

Rat Game 的非官方 Windows / Steam 模组。当前为 **v9 开发预览**，面向 **Build 27255890**，普通对抗固定一位真人厨师。稳定版 v8 保留独立安装包，两版不能混装或混用进阶协议。真人 Steam 联机和大房压力仍待验证。

维护或接手开发，从[四层维护索引](docs/README.md)进入。这里可以分别查到[验证记录](docs/verification.md)、[当前状态](docs/status.md)、[待办](docs/todo.md)及[工程与交接](docs/engineering.md)。只看玩法可直接读[对抗手册](docs/design.md)。

## 怎么装

**全员使用同一个内部分发包 `RatLab-v9.zip`**，已含 BepInEx 5.4.23.5 Windows x64 和四个插件。退出游戏后，首次安装直接解压到 `Rat Game.exe` 所在目录。已有兼容的 BepInEx 时，只需从包内 `BepInEx/plugins/` 取四个 RatLab DLL，保留原有加载器、配置和其他插件。指南在 `RatLab-Docs/`。谁开房谁调规则。换人新建房间无需换包，不支持对局中途迁移。

| 想玩什么 | 房主 | 朋友 |
| --- | --- | --- |
| 调房间上限、厨师轮班、逆风开笼或数独救援 | 01 API + 02 Config + 03 QoL | 原版即可 |
| 全部玩法，朋友可轮流开房 | 四模块统一包 | 同一份四模块统一包 |

按[本地打包](docs/maintenance.md#本地打包)生成的 `RatLab.zip` 与内部分发包内容相同。四个独立模块包均不含加载器，使用前须已有兼容的 [BepInEx 5 Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)。只加入进阶局的技术最低依赖为同版 API 和 Advanced。Config 提供界面，QoL 和 Advanced 各自管理规则。单装 API 不改玩法，只装 API + Config 没有可调选项。

**从 v8 升级请先退出游戏，移出旧版 RatLab 插件，尤其是 `RatLab.Multiplayer.dll`。** 人数设置已并入 QoL，原 Multiplayer 的人数配置不会迁移。QoL 和 Advanced 沿用原插件 ID，BepInEx 可能读到同名配置中的旧值，首次开局请复核。进阶局全员使用同一套 v9 API 和 Advanced，频道为 `ratlab.advanced.v9`。详见[安装与回退](docs/install.txt)。

## 房主怎么改规则

标题页点 **RAT LAB · 房间规则** 按钮。**F8** 只在房主进入大厅等待时可用。房主也可走到两张原版便签旁，对准第三张 **模组设置** 按游戏的使用键。改动自动保存，开局后本局规则锁定。

打开 **进阶对抗** 后，可在“老鼠职业”“厨师流派”“地图与任务”逐项开关。房主还能在“追逐参数”“侦察与支援参数”“厨师参数”调整 [29 项技能参数](docs/design.md#技能参数)，开局后全员使用同一套数值。等全员确认后再开局。确认不齐时本局停用进阶，不踢人，QoL 仍独立生效。

## 第一局怎么玩

下列技能数值按默认设置说明。

[职业、主动操作和能力预算](docs/roles.md)列出每种玩法的团队职责及反制。打开 `RatLab-Docs/RatLab-Balance.html` 可自行调整估值、比较支援组合并导出 CSV。

- QoL 默认 **16 个席位**，普通对抗固定 **1 位厨师**。进阶对抗默认每局 **3 个技能鼠名额**。8 人局里，先锋、游侠、支援各 1 只，另外 4 只为普通鼠。
- 朋友想轮流当厨师，房主可在 QoL 开启“厨师轮班”。随机局优先安排本房间当厨次数较少的人。手动点名照常。
- 在 **老鼠职业** 页把名额调到 0～7，或打开默认关闭的 **全员职业**。开启后忽略名额，先分配各个已启用的职业，再从启用的侦察员、诈骗师、飞鼠中轮流补齐。没有可重复的职业时，其余玩家仍是普通鼠。复活保留职业和冷却。详见[分配规则](docs/design.md#怎么分队)。
- 技能鼠按 **F** 发动技能，飞鼠用空格。格斗者按 F 体力爆发，或被抓后连按 F 10 次挣脱。两招共用本人 45 秒冷却，挣脱成功也会自动获得 4 秒冲刺免耗。飞鼠停飞后从最后滑翔高度计算剩余落差，仍可能摔晕。侦察员能看见厨师轮廓。金色标记每帧按三维距离更新，只指向离自己最近的一项已揭晓且未完成的任务。跑动时仍会被敲锅标记。
- 厨师空手按 **左 Shift** 用主技能，按 **C** 趴下屏息。这些技能在笼边也能用。房主允许搬笼时，空手靠近关好的空笼按 **G** 换点，成功后显示原生地点标记和地点提示。
- 敲锅会向全图符合条件的老鼠发出 **1 秒预警**。及时停步可以躲过，仍在跑动的鼠会留下 **2.5 秒** 的固定位置标记。追猎连续瞄准 0.5 秒锁定，成功后可隔墙追踪 7 秒。锁定前跟丢可立即重试，锁定后目标躲藏或钻管会解除追踪，冷却照走。三种流派的主技能冷却按开局鼠数分档，7 只以内为 30 秒，8～11 只为 26 秒，12 只起为 22 秒。
- 开启进阶后，“随机任务点”和“随机复活法阵”默认开，“厨师可搬空笼”默认关。按任务书或 Tab 提示找开放台面上的服务铃、电话和戒指盒。戒指只出现在办公室台灯旁或餐厅靠窗双人桌。电脑始终在办公室。法阵可能在办公室茶几上，也可能在其他房间的地面上。详见[餐厅换场](docs/design.md#餐厅换场)。
- 在“地图与任务”打开默认关闭的 **额外任务**，就能玩[双炉齐鸣](docs/design.md#双炉齐鸣)。让厨房、储藏室的微波炉关好门同时运转，全员都能看到进度。每局只完成一次，不占主线名额，不改分数、成就或胜负。

[独立练习房](extensions/Practice/README.md)默认进入 **X 魔术师**，按 F 从笼里换到厨师手中，按 G 切换情境。按 **J** 练换位救援，按 **减号** 练萨满落雷，按 **6** 再按 **V** 轮换厨师流派。按 **=** 巡览换场。

在练习房按 **K** 练双炉齐鸣，按 **P** 对比鼠与厨师的视角。视角对照和备餐柜仅限练习房。联机队友可看[速查卡](guide/card.html)和[玩法设计](docs/design.md)。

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
