# Rat Lab

[![Verify RatLab](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml/badge.svg)](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml)

Rat Game 的非官方 Windows / Steam 模组。**v24 朋友局测试版**面向 **Build 27255890**，核心四插件和可选地图两插件的版本均为 **0.0.24**。普通对抗固定一名真人厨师。v23 的本机联测记录保留为基线，v24 单独复验。异地 Steam 联机与大房平衡仍待验证。

[English quick start](docs/install.en.md) · [中文对抗手册](docs/design.md) · [翻译与词表](docs/localization.md)

**提前返厅修复。** 房主自带图无效，且加载画面刚出现就被强制送回大厅时，客机可能已经回到大厅，却仍被加载画面挡住。v24 会清除本次中断留下的遮罩。尚未确认这与此前全员黑屏有关。

## 怎么装

先退出游戏。将一份包解压到 `Rat Game.exe` 所在目录，同名文件全部替换。常规升级保留配置和其他插件。进阶与地图玩法请全员使用同一版，房主和客机共用一个包。

| 玩法 | 首次安装，含 BepInEx | 已有 BepInEx 5 Windows x64 |
| --- | --- | --- |
| 进阶对抗、房规和人数 | `RatLab-v24.zip` | `RatLab-v24-Update.zip` |
| 以上内容和可选地图 | `RatLab-v24-WithMaps.zip` | `RatLab-v24-WithMaps-Update.zip` |

只用人数和救援时，房主保留 API、Config 和 QoL 即可，朋友可用原版。旧的单文件插件、同名副本和回退操作见[安装说明](docs/install.txt)。仓库不含原版文件。运行时只使用本机的游戏资源。

## 大厅里怎么看房规和版本

按 **F8**，或用第一人称对准墙上的「模组设置」便签按使用键。房主可以修改，客机可以逐页查看。打开「模组状态」核对已连接成员、缺少的模块和版本差异。未检测到表示还没有收到可比对的报告，不会拦住开局。

## 房主怎么改规则

标题页可以预设。房间人数在大厅调整，玩法设置在下一局生效。先点模块，再选功能。带箭头的行，点名称进详情，点右侧开关决定是否启用。

| 要改什么 | 从首页开始 |
| --- | --- |
| 人数、逆风开笼、数独开笼 | 房间与救援 |
| 开启职业、全员抽取、技能名额 | 进阶对抗 |
| 某只鼠的技能、某个厨师流派 | 进阶对抗 → 老鼠职业或厨师流派 → 点击名称 |
| 屏息、搬空笼、抱鼠加速、人数分档冷却 | 进阶对抗 → 厨师通用 |
| 换位范围、扩展任务、锁定时长、电脑题型、鼠夹 | 进阶对抗 → 地图与任务 |
| 自选地图和房型 | 地图玩法，需要地图扩展 |

[设置说明](docs/design.md#房主怎么设置)列出各项生效条件。职业列表的重置只改开关。个人详情的重置只改该职业参数。旧房主配置会保留，想试新版默认值时先看本页重置范围。完整包内的离线图鉴支持按名字和配置键查找 86 个房规条目。

## 第一局怎么玩

**先试原餐厅。** 开启进阶对抗后，默认抽 3 只技能鼠。房主可以开启全员职业，或调整名额和职业池。开局按屏幕提示操作，厨师从最多 3 个流派中选 1 个。按键随本机绑定变化。任务书会跟随换位和进度刷新。

- 关掉「随机任务点」即可固定全部任务。点名称还能分别固定墙面机关、设备组和保险箱。号码纸和密码纸跟着对应机关走。复活法阵另有开关。
- 「扩展任务池」提供三个独立开关。两台微波炉同时运转、男女厕各投 4 团纸、同两扇厨房门留缝 8 秒，抽中后按普通任务计分。
- 「任务锁定」默认关闭，开启后默认 30 秒。暂停时可以看见新目标，倒计时在左下角。最后一星直接结算。

**再试地图。** 全员安装同一份 v24 六插件包。地图频道为 `ratlab.rooms.7.0.0.24`。请房主和客机一起更新，不要混用旧包。房主选原餐厅、真人单厨对抗，在大厅按 **F8 → 地图玩法 → 地图模式**。升级后重新选一次。客机自动跟随。

| 模式 | 人数含厨师 | 进阶对抗 | 玩法 |
| --- | --- | --- | --- |
| 原餐厅 | 按房间设置 | 可开 | 原地图，可在进阶里组合任务、职业与换位 |
| 餐厅捷径 | 2～16 | 可开 | 办公室与储藏室间增加近路。普通局抽到服务铃时去捷径找。进阶局只加通道，铃位、任务提示与法阵仍按进阶设置 |
| 拼房挑战 | 2～4 | 关闭 | 选随机生成、码头、双闸回廊、折返廊或房主自带图。连续敲响服务铃，让厨房水槽溢水 |
| 原房重组 | 2～4 | 关闭 | 连续敲响服务铃，按提示数字触发警报器。随机只抽 A～E，鼠道厨房 F 需手选 |

进阶捷径和原房重组限普通或节日主题。进阶捷径还要求全员已加载并上报同版 Advanced。在 **模组状态** 中核对成员。设置冲突、回执不齐或自带图无效时，保留原餐厅。

**分享自己的拼房图。** 用[离线编辑器](extensions/RatLab.Rooms/Editor/room-editor.html)绘图或导入符合模板的 Tiled `.tmj`。点“导出 Practice.room”，将文件放到**房主游戏目录**下的 `BepInEx/config/RatLab/Layouts/Practice.room`。选“拼房挑战 → 拼房地图 → 房主自带图”。文件须为有效的 UTF-8 拼房布局，最多 1024 字节。开局读取一次，客机只在内存中接收。详见[地图手册](extensions/RatLab.Rooms/README.md#画自己的布局)。

## 练习与速查

- [玩法手册](docs/design.md)整理十种开局鼠职、内鬼、六个厨师流派和全部[技能参数](docs/design.md#技能参数)。
- [单人练习房](extensions/Practice/README.md)从自己的游戏副本建立。可对照双环厨房和鼠道厨房、尝试两桌吹烛、鼠药咖啡和吧台尾酒，或载入自己的布局。练习插件不放进 Steam。
- [地图编辑器](extensions/RatLab.Rooms/Editor/room-editor.html)可以画门和鼠洞、试守、检查可达性。也可打开 [Tiled 样例](extensions/RatLab.Rooms/Editor/Tiled/README.md)。单机试跑时将 `Practice.room` 放入练习副本的 `Layouts` 目录，按反斜杠键加载。这个目录和房主联机目录相互独立。
- 完整包内的 `RatLab-Docs/` 有速查卡、图鉴和强度试算。若出现黑屏或操作失灵，请在重启前[保存日志](docs/maintenance.md)。

## 开发入口

参阅[职业取舍与大房对照](docs/research/party-v23/README.md)和[关卡对照](docs/research/routes-v23.md)。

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
./eng/package.ps1 -Maps
~~~

使用自己的游戏目录。产物位于 `.artifacts/dist/`。脚本不写入 Steam 目录，不上传任何文件。仓库不含原版游戏文件、反编译源码或用户配置。游戏与商标归原权利人。公开分发前还须核对项目许可与[平台要求](docs/distribution.md)。本页的包名指本地打包产物。
