# 第三档地图 · 让朋友画一张能改变追逐路线的分店

2026-12-28 初稿，2026-12-29 加入实测结论。下面比较公开资料和本地路线。当前能用的玩法见[地图说明](../../extensions/RatLab.Rooms/README.md)，未使用其他游戏资源。

**v23 支持房主带一张朋友画的 `.room` 开局。** 玩家选图时最需要知道两件事，队友还要装什么，以及厨师守住常走的门后，老鼠还有哪条路。独立三维场景另行验证。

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

**已实现的部分。** [地图接口](../../extensions/RatLab.MapLoader/README.md)在原版初始化后提供房主只读快照。[Rooms](../../extensions/RatLab.Rooms/README.md)保留练习副本读图，联机还可以选择「房主自带图」。其中只传房间、门、鼠洞和任务点定义，没有美术资源或可执行代码。

**作者和朋友各做一步。**

1. **作者画图。** 在 6×4 方格上划出八间直廊和折廊，点共边画门或鼠洞，选铃与水槽。预览分别显示鼠能否到达、厨师能否抱鼠送笼、守一门是否封死多个目标。把错误标回格子，合格后导出纯文本 `.room`。
2. **房主选图。** 全员装同版六插件。房主把一张图保存为 `BepInEx/config/RatLab/Layouts/Practice.room`，选择原餐厅普通对抗、2–4 人、真人单厨。v25 在大厅按 F8 进入「地图与房间 → 对局类型」，选「自定义地图挑战」，再把「拼房地图」设为「房主自带图」。进入挑战后，本局自动暂停职业对抗和原版任务增强，餐厅预设保留。预览与试守在[离线编辑器](../../extensions/RatLab.Rooms/Editor/room-editor.html)完成。
3. **朋友直接加入。** 每局只读取一次。房主校验通过后才发最长 1024 字节的原始布局。客机复核并确认，无须逐人复制同名文件。缺扩展或确认超时则全房沿用原图并说明原因。确认开局后若某端建图失败，整房返厅。
4. **后续研究独立场景。** 若含外部模型或场景，先比对内容版本、依赖和摘要，缺包时列出具体包名。可借鉴 [Thunderstore 包清单](https://wiki.thunderstore.io/mods/creating-a-package)记录版本和依赖。至少实测两端同门同墙、完成一次任务只计一次、连续换图再回原图无残留，才对外说明支持范围。


## 两张外置图的首轮试验

两个游戏进程都装同一套 v23，客机故意保留另一张图。第一局房主选[传菜窗](../../extensions/RatLab.Rooms/Editor/Samples/ScreenedHatch.room)，第二局换成[分席厅](../../extensions/RatLab.Rooms/Editor/Samples/SplitDining.room)。两局逐一比对 24 格、38 条共边、任务位置与扣星。客机的同名文件没有变化。传菜窗的实走路径从 A2 到 E1，脚本用原版输入走了 957 个物理步，约 18.75 米，跳上桌面后准星选中了服务铃。其余机关使用定位，不能由此推断所有人都能自然找到路。

**下一次只换一个条件。** 传菜窗一局先放任鼠走中洞，下一局厨师守住 D3–D4。分席厅先去北洞，看到厨师守 C2–D2 再改去水槽。记录对方是改了目标、改了路线，还是只能多走两格。前两种结果更值得保留。
