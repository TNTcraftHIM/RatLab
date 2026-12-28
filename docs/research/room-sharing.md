# 第三档地图 · 让朋友画一张能改变追逐路线的分店

2026-12-28。下面比较公开资料和本地路线。当前能用的玩法见[地图说明](../../extensions/RatLab.Rooms/README.md)，未使用其他游戏资源。

**建议先让房主选一张朋友画的 `.room`，全房一起开局。** 玩家选图时最需要知道两件事，队友还要装什么，以及厨师守住常走的门后，老鼠还有哪条路。独立三维场景另行验证。

## 从两个社区学什么

| 页面能证明的事实 | 对 Rat Lab 的设计推断 |
| --- | --- |
| [MECCHA CHAMELEON 官方社区](https://steamcommunity.com/app/4704690)的 4.5.0 公告（2026-12-15）把浏览和安装移入游戏，指向 [mod.io](https://mod.io/g/meccha-chameleon)。原工坊地图需切回 `LegacyModVersion`。 | 把版本和可用状态放在选图处。旧图不兼容就解释原因，保留返回原餐厅的入口。 |
| [工坊近三个月高评区](https://steamcommunity.com/app/4704690/workshop/)收录 [Mecca Kids Club](https://steamcommunity.com/sharedfiles/filedetails/?id=3816130004)。作者 10 月更新的介绍直接指出玩具和画作两类藏身处。 | 用一句话说清地标能怎么用。例如“厨师守中门，沿南墙绕去水槽”。把躲藏游戏中能认出的掩体换成追逐时能报点的岔路，验证新手能否据此带路。 |
| [Lethal Company 分区](https://thunderstore.io/c/lethal-company/)分列室内、星球与库。[LethalLevelLoader](https://thunderstore.io/c/lethal-company/p/IAmBatby/LethalLevelLoader/) 会从插件目录及子目录识别专用内容包。[1.7.12 修复记录](https://thunderstore.io/c/lethal-company/p/IAmBatby/LethalLevelLoader/changelog)记载加载状态传递过晚会导致玩家提前启动而无法降落。 | 地图文件与执行加载的扩展各自更新。开局前要等全员确认能解析这张图，不能只确认文件存在。 |
| [StarlancerMoons 4.0.1](https://thunderstore.io/c/lethal-company/p/AudioKnight/StarlancerMoons/)用多出口和高低差介绍 Triskelion，用远路和稀少掩体介绍 Auralis。[Wesleys Moons 7.0.18](https://thunderstore.io/c/lethal-company/p/Magic_Wesley/Wesleys_Moons/) 获 197 个赞，页面列出 12 项依赖，作者在 11 月 1 日编辑的说明里提示一款管理器当时无法安装。 | 选图页先讲路线差别。提供单图文件、预览和明确的安装位置，给玩家一条可手动完成的路径。 |

高评区、点赞和版本均为查阅时页面快照。人气只用来筛选案例，平衡仍要靠双方试玩。以上平台未验证可直接用于 Rat Lab。

## 一扇门能改变什么

用 `extensions/RatLab.Rooms/Layouts/Quayside.room` 做对照。复制布局，只在副本的 `doors` 行去掉 `A3-A4`。从鼠窝 A2 走到水槽 D4，相邻格算一步，模拟守门时暂时删掉 C3–C4 这条边。逐格广度优先搜索得到以下最短路。

| 布局 | 中门畅通 | 厨师守中门 | 守门后的可行路线 |
| --- | ---: | ---: | --- |
| 原图 | 5 步 | 5 步 | A2 → A3 → A4 → B4 → C4 → D4 |
| 封掉侧门的副本 | 5 步 | 7 步 | A2 → B2 → C2 → C3 → B3 → B4 → C4 → D4，借 C3–B3 鼠洞 |

**可推翻的预测。** 保持同一组玩家、同一任务与厨师起守位置，交换两图先后。看鼠是否改钻洞，厨师是否提前去出口截人，旁观者能否说清转折。若厨师站在中门就能同时抓住洞口出来的鼠，或两图只增加了走路时间，就撤回这次封门。格数不含转弯、跳台、视线和抓取距离。

## 从现有代码到普通玩家

**已实现的部分。** [地图接口](../../extensions/RatLab.MapLoader/README.md)在原版初始化后提供房主只读快照。[Rooms](../../extensions/RatLab.Rooms/README.md)已支持练习房读单个手绘布局。联机使用房主选定的房型与生成编号，不接收手绘文件。

**建议的操作流程，供实现和验收。**

1. **作者画图。** 在 6×4 方格上划出八间直廊和折廊，点共边画门或鼠洞，选铃与水槽。预览分别显示鼠能否到达、厨师能否抱鼠送笼、守一门是否封死多个目标。把错误标回格子，合格后导出纯文本 `.room`。
2. **房主选图。** 全员装同版扩展。房主把文件放进扩展旁的 `Layouts`，从大厅选图并预览。给出地图名、适用人数和一句玩法提示。沿用现有拼房限制，餐厅普通对抗、2–4 人、真人单厨、关闭进阶。房主可随时在大厅切回随机拼房或原餐厅。
3. **朋友直接加入。** 对只用内置部件的布局，房主校验后发送本局最终格子、开口与机关位置。客机复核并确认，无须逐人复制同名文件。缺扩展或确认超时则全房沿用原图并说明原因。确认开局后若某端建图失败，整房返厅。
4. **独立场景另测。** 若含外部模型或场景，先比对内容版本、依赖和摘要，缺包时列出具体包名。可借鉴 [Thunderstore 包清单](https://wiki.thunderstore.io/mods/creating-a-package)记录版本和依赖。至少实测两端同门同墙、完成一次任务只计一次、连续换图再回原图无残留，才对外说明支持范围。
