# Rat Lab

[![Verify RatLab](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml/badge.svg)](https://github.com/TNTcraftHIM/RatLab/actions/workflows/verify.yml)

Rat Game 的非官方 Windows x64 / Steam 模组。**v25 内部候选，插件 0.0.25**，目标为 **Build 27255890**。在原版餐厅可以分别开职业、换任务、改路线。2～4 人还可以重排原版房间，或自己画一张挑战图。

[第一局怎么开](docs/first-night.md) · [中文对抗手册](docs/design.md) · [地图手册](extensions/RatLab.Rooms/README.md) · [English quick start](docs/install.en.md) · [翻译与词表](docs/localization.md)

想评职业或设计下一张地图，先看独立研究项目 [RatLabTheory](RatLabTheory/README.md) 和[项目取舍原则](docs/whitepaper.md)。

实测范围见 [v25 r9 重抓与单人练习](docs/verification.md#v25-r9-重抓与单人练习)、[v25 首轮联机对照](docs/verification.md#v25-首轮联机与练习对照)和 [v24 历史记录](docs/verification.md#v24-加载中断与单人任务)。v25 已测同机隔离副本，跨电脑 Steam 联机和大房平衡仍待验证。

## 怎么装

先退出游戏。房主和客机选同一份 v25 包，解压到 `Rat Game.exe` 所在目录，同名文件选「全部替换」。更新包只覆盖插件，保留配置和原有指南。

| 玩法 | 首次安装，含 BepInEx | 已有 BepInEx 5 Windows x64 |
| --- | --- | --- |
| 四插件，含职业、任务、人数与救援 | `RatLab-v25.zip` | `RatLab-v25-Update.zip` |
| 六插件，另含扩建、桌间隔断和两种地图挑战 | `RatLab-v25-WithMaps.zip` | `RatLab-v25-WithMaps-Update.zip` |

只用人数和救援时，房主保留 API、Config 和 QoL 即可，朋友可用原版。六插件改回四插件时，先移出旧的 MapLoader 和 Rooms。旧插件、备份与回退见[安装说明](docs/install.txt)。

## 先选这一局怎么玩

房主选餐厅、真人单厨对抗。大厅按 **F8 → 模组状态** 核对成员和版本，也可用第一人称对准墙上的「模组设置」便签按使用键。**人数含厨师**。「房间与救援 → 总人数」默认 16，可调 2～32。地图按开局实到人数判断。

**朋友可以用自己的语言看房规。** 房主修改，客机只读。同版插件的房规名称、说明和选项跟随本机游戏语言，缺插件、版本不同或缺少词条时显示房主原文。数值、开关和选图始终以房主为准。

**2～4 人想玩短局**，直接在「地图与房间 → 对局类型」选「原房重组挑战」或「自定义地图挑战」。只有进入挑战的这一局会暂停职业对抗和原版任务增强，切回餐厅就按原预设玩。

玩职业或任务前，等全员上报同版 Advanced。「未检测到」表示还没收到可比对的报告。缺报不会拦住开局，但会影响[任务和地图](docs/first-night.md#为什么进场后没变)。

**职业、任务和地图可以独立组合，新配置默认都关。** 在「职业与任务」点名称看详情，点右侧开关启用。地图在「地图与房间 → 对局类型 → 原版餐厅」下设置，可单开扩建、单开隔断或两者同开。详见[开局组合表](docs/first-night.md#原版餐厅的八种组合)。

| 想玩什么 | 从 F8 进入 | 本局变化 |
| --- | --- | --- |
| 职业对抗 | 职业与任务 → 职业对抗 | 九种开局鼠职，默认最多 3 只技能鼠。五种厨师流派，开局最多三选一。厨师通用能力和强化鼠夹也在这里设 |
| L1 原版任务增强 | 职业与任务 → 原版任务增强 | 改机关位置、线索、谜题和任务池，保留原来的房间。只开这一项，双方都用原版角色 |
| L2 原版地图增强 | 地图与房间 → 对局类型 → 原版餐厅 | 2～16 人，普通或节日主题。用「原版地图增强」选扩建房型，用「桌间隔断」选鼠洞位置 |

**从 v24 升级后先看两个开关。** 旧「进阶对抗」的值保留给「职业对抗」。旧配置缺少 `[Match] Tasks` 时，「原版任务增强」首次沿用同一个值，之后分别保存。「职业与任务」首页恢复默认只关闭这两项。原「餐厅捷径」改在「原版地图增强」选，旧房型保留，随机范围扩为五种。

## 职业局被厨师抱住了怎么办

清醒的活鼠看右下角的「挣扎」提示，按 **F** 或手柄方向键右。每两次有效按键拉扯一次，厨师会随机向左或向右偏移，视角也会跟着偏转。普通鼠可以干扰押送，无法靠拉扯挣脱。魔术师能换位时优先换位。

**格斗家**在技能就绪、厨师没有挣脱免疫时，默认同一次被抱累计 10 次有效按键（5 组）就能挣脱，接着 4 秒冲刺免耗。爆发和挣脱共用 45 秒冷却，冷却中仍能普通拉扯。进度条和按键提示见[第一局指南](docs/first-night.md#被抱时看哪里)。

## L1 在原餐厅换任务

- **换位置**　「随机任务点」和「随机复活法阵」默认开启。全部点位放开时，同一间餐厅有 **384 套任务摆位**。电脑固定在办公室，酒瓶可在吧台、厨房或餐厅长桌东侧。按 **Tab** 查已揭晓任务。
- **换做法**　「任务内容」默认开启电脑题型混排，包含整除题。咬线换位、酒瓶重量变化、保险箱缺位提示默认关闭，分别改变线色分布、推瓶用时和密码线索。
- **换目标**　「扩展任务池」默认选中 **3/4** 项。让两台微波炉同时运转、男女厕各投 4 团纸、同两扇厨房门连续留缝 8 秒。第四项「两桌吹烛」默认关，开启并抽中后，在餐厅双人桌和长桌各吹灭一支。扩展任务替换原任务，总数不变。「任务锁定」默认关，开启后默认锁 30 秒。

## L2 改餐厅路线或重排原版房间

**保留餐厅主线**，选「原版餐厅」，再分别看下面两行。两项都能搭配职业和任务，服务铃是否换位由 L1 决定。

- **原版地图增强**　默认「关闭」。随机或指定备货间、值班室、分拣间、转向备货间、转向值班室，在办公室和储藏室之间加一间房。双方都能走这条近路。
- **桌间隔断**　默认「保留原布局」。选「靠厨房开洞」「靠窗开洞」或「随机」，在餐厅两排桌之间加一道隔断。老鼠能钻底部的洞，厨师从两端绕行。只想加隔断时，「原版地图增强」保持「关闭」。

**想重排原版房间**，选 **地图与房间 → 对局类型 → 原房重组挑战 → 房间布局**。2～4 人，普通或节日主题。四个原版房间重新连成环线。鼠队要连续敲响服务铃，并在计时器显示指定数字时按警报器。随机抽 A 交错厨房、B 并排厨房、C 双厨换向、D 交错库房或 E 双环厨房。F 鼠道厨房只可手选，中洞仅老鼠能过。

## L3 自己重做整张挑战图

**2～4 人**。房主选 **F8 → 地图与房间 → 对局类型 → 自定义地图挑战 → 拼房地图**。可随机生成、选码头、双闸回廊、折返廊，或选「房主自带图」。两项目标固定为连续敲响服务铃、让水槽溢水。

用[离线编辑器](extensions/RatLab.Rooms/Editor/room-editor.html)在 6×4 格里重画八间房、门和鼠洞，选服务铃与水槽的位置。导出 `Practice.room`，放到**房主游戏目录**下的 `BepInEx/config/RatLab/Layouts/Practice.room`。只读 UTF-8 拼房布局，最多 1024 字节。开局读取一次，客机只在内存接收。详见[自制图步骤](docs/first-night.md#用自己的地图开局)。

人数或主题不符、开局前未收齐同版地图确认或自带图无效时，保留原版餐厅，职业与任务仍按餐厅规则和预设生效。地图确认后建图失败会返厅。扩建、隔断或挑战生效后不能中途加入，也不解锁成就或帽子。

## 练习与速查

- [玩法手册](docs/design.md)整理九种开局鼠职、内鬼、五种厨师流派和全部[技能参数](docs/design.md#技能参数)。侦察员可以分段用储备，每次至少用 1.5 秒，收起后还剩 1.5 秒就能马上再开。
- [单人练习房](extensions/Practice/README.md)按 **O** 练被抱挣扎，按 **1** 进入欺诈师，再按 **G** 轮换原镜像、A 镜像换身和 B 六鼠分身。A、B 仅供单人练习，联机保持原镜像。练习插件不放进 Steam。
- [地图编辑器](extensions/RatLab.Rooms/Editor/room-editor.html)可以画门和鼠洞、试守、检查可达性。也可打开 [Tiled 样例](extensions/RatLab.Rooms/Editor/Tiled/README.md)。单机试跑时将 `Practice.room` 放入练习副本的 `Layouts` 目录，按反斜杠键加载。这个目录和房主联机目录相互独立。
- 完整包内的 `RatLab-Docs/` 有速查卡、图鉴和强度试算。图鉴可按名称或配置键查找 85 条房规，含选装地图插件的设置。若出现黑屏或操作失灵，请在重启前[保存日志](docs/maintenance.md)。

## 开发入口

参阅[职业取舍与大房对照](docs/research/party-v25/README.md)和[关卡对照](docs/research/routes-v23.md)。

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
