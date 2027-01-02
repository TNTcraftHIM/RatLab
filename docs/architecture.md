# 模块边界与决策

**先找决定规则的模块。** 通用对局事实和扩展入口归 API。餐厅布局与隔断归 Rooms。界面由 Config 呈现，房主能改什么由各玩法模块决定。

| 这次要改什么 | 从这里开始 |
| --- | --- |
| 房间人数、普通开笼 | [QoL](../src/RatLab.QoL) 持有房规。其他模块读取人数，只用来预览或判断本局条件 |
| 死亡幽灵关房门（1.0.1） | [QoL 的 RoomDoor](../src/RatLab.QoL/RoomDoor.cs) 只在房主端处理。厨师开门、趋近或穿门时，死亡幽灵要[让出通道](hooks.md#核对权限与场景)。活鼠和离体通灵师照常 |
| 加职业、任务、布局、物品或房规 | 按[加内容要改哪里](adding-content.md)的顺序改，没有检查会发现的步骤在那里标了出来 |
| 职业能否入池 | [JobDraw](../src/RatLab.Advanced/Rules/JobDraw.cs) 统一判定。大厅预览、正式分配和百变鼠候选都按老鼠总数判断是否有队友 |
| 新插件展示自己的设置 | 接入 [Panel](api.md#设置与规则的归属)，用[茶歇示例](../examples/TeaBreak/README.md)验证。房规可读不代表插件已安装 |
| 餐厅布局如何同步 | [Rooms](../extensions/RatLab.Rooms/README.md) 的布局选项、[网络房型和加载回执](protocol.md#地图扩展联机) |

自带进阶职业与第三方职业共用[职业接口](api.md#职业接口)（`Roles.Register`）登记，自带职业在 Advanced 启动时由 [BuiltInRoles](../src/RatLab.Advanced/Roles/BuiltInRoles.cs) 批量注册；第三方职业扩展示例见 [PepperRat](../examples/PepperRat/README.md) 与 [BellChef](../examples/BellChef/README.md)。练习入口只编入单人副本，不列入联机模块。[旧任务试验的补丁](hooks.md#隔离试验的接入记录)另由练习项目和离线回归按需编入。

[依赖检查](../eng/check.py)核对项目引用、跨插件链接的源文件和显式程序集引用。也检查 `HintPath` 给出的文件名，无法展开任意 MSBuild 表达式。运行时仍要用实际加载的程序集验证。

## 依赖图

箭头从使用者指向依赖。BepInEx 负责发现插件，HarmonyX 在内存中接入现有方法。游戏程序集只作本地编译引用。内部分发的一键包附带加载器。

~~~mermaid
flowchart BT
    C[Config · 房规界面] --> A[Base API]
    Q[QoL · 房主规则与本地检查] --> A
    X[Advanced · 全员] --> A
    R[Rooms · 餐厅布局] --> A
    T[接入房规的第三方模组] --> A
    A --> B[BepInEx 5 / HarmonyX]
~~~

| 模块 | 负责 | 留给其他模块 |
| --- | --- | --- |
| [API](../src/RatLab.API) | 大厅模块报告与房规快照、设置入口权限、绘制事件、图形接口、本地提示、当前角色查询、对抗生命周期与抓取校验 | 房间政策、控件外观、职业数值 |
| [Config](../src/RatLab.Config) | 原生画布、房主控件、客机只读页与大厅“模组设置”便签 | 房规、配置值、网络同步 |
| [QoL](../src/RatLab.QoL) | Steam 容量、开门读条、数独救援、[预订牌争抢和传送对齐检查](../src/RatLab.QoL/ReservedSignGuard.cs)、[结算表按人数排版](../src/RatLab.QoL/ResultsFit.cs) | 职业技能、全员安装检测、踢人 |
| [Advanced](../src/RatLab.Advanced) | 对局同步、鼠职与厨师流派、[抽牌与猜碗](#抽牌与猜碗)、[枪手决斗](#枪手决斗)、策反身份与胜负归属、餐厅任务摆位、主线锁定、扩展任务池、鼠夹与受伤、毒饵警报和 HUD | 上限、厨师人选、原版任务数量与基础计分 |
| [Rooms](../extensions/RatLab.Rooms) | 单间扩建、餐厅重排、桌间隔断、开局协商、本机替代点与房名、场景回收 | 职业分配、餐厅任务抽签、移铃与计分、其他模块的配置 |

**联机各端按[安装说明](install.md)使用同一批五个插件。** 单人练习房独立运行。房规由本局房主决定。换房主时退出原房间，由下一位房主新建。当前版本见[项目状态](status.md)，各批实测见[验证记录](verification.md)。

第三方模组用 `Panel.RegisterOptions` 注册自己的入口，接入范例见[茶歇示例](../examples/TeaBreak/README.md)。API 负责让同房的客机浏览已公布的设置。模组要在对局中改变什么、是否需要全员安装、如何同步实际效果，由各自的玩法决定。

[Rooms](../extensions/RatLab.Rooms/README.md)处理 **F8 → 地图 → 餐厅布局**，只绑定 `[Match]` 下的 `Mode`、`Room`、`Screen`。地图扩展随完整包安装。房主确认餐厅地形前，通过 [`IRestaurantRules`](../src/RatLab.API/IRestaurantRules.cs) 查询 Advanced，由后者核对自己的预设与同版报告。游戏内的设置入口、同版条件与加载回执见[地图协议](protocol.md#地图扩展联机)。

- 餐厅在「餐厅布局」行选择保持原图、随机大改、手选地图或单间扩建。[六种扩建](../extensions/RatLab.Rooms/NativeShortcutRoute.cs)与[隔断](../extensions/RatLab.Rooms/NativeDiningScreen.cs)可同时生效。两项都保留铃铛和原餐厅任务。单间扩建的随机项只抽前五种，传菜间须指定。扩建时按实际房型区分原房和新增房间的名称。普通或节日主题、真人单厨、2～16 人可用。若房主开启职业或任务任一项，还要确认全员上报同版 API 和 Advanced。
- [餐厅重排](protocol.md#消息与编号)沿用扩建的人数、主题和同版要求。选中后隐藏隔断设置，本局按无隔断处理，保留原始 `Screen` 值。「随机大改」（`Room = 11`）和「手选地图」共用六个选项。随机时先排除上次重排所属的选项，等概率抽取。选中「每晚都不一样」（`Room = 7`）后，房主再从十种摆法中抽一种，避开上次重排的实际房型。建图成功并放行后才记录本次结果。

  选图时，[RoomsPlugin](../extensions/RatLab.Rooms/RoomsPlugin.cs) 只把实际选中的编号写到 `[Match] Room`。本次运行内切到其他布局后再回「手选地图」，默认选回上次手选项。没有记录时从失重厅开始。展开面板的页号只存在本机，选择不同的地图才改 `Room`。切换餐厅布局会收起列表。
- [单人练习](../extensions/Practice/README.md#整张餐厅)的 H 菜单共 8 类、54 行、85 项，40 行直达、14 行展开。「整张餐厅」17 项和「餐厅通道」3 项共用 19 种布局。[练习选项](../extensions/Practice/ReorderLab.cs) `Choice = 12、13` 分别对应三门配货间和环廊餐厅。开放厨房和打烊搬家仍可用 `Choice = 16、22` 单练。这四种布局在联机时都由 `Room = 7` 抽取。练习中的 18、20～23 号在「整厅异象」中选择。编号和实际布局见[地图协议](protocol.md#消息与编号)。
[餐厅地形](protocol.md#消息与编号)按实际房型与种子同步。`BranchRound.Begin` 在房主生成场景杂物前放好隔断，各端用相同方向的原生鼠洞墙和木板构成五件可见网格与对应碰撞。只加隔断时不动西侧通风口。扩建另在 `InitLevel` 布置房间。两种改动共用一次建图确认，离场时分别回收。

传菜间须手选 `Room = 6`，单开和叠加隔断的房型编号为 15、16。随机仍只抽前五间。[NativeRoomComposer](../extensions/RatLab.Rooms/NativeRoomComposer.cs) 在备货间副本里让出东北角，[NativePantry](../extensions/RatLab.Rooms/NativePantry.cs) 把东墙鼠洞对准原厨房 12 号货架底部。厨师仍从办公室或储藏室进出。[NativeDoorways](../extensions/RatLab.Rooms/NativeDoorways.cs) 保存原墙的显示与碰撞，离场时还原。

**餐厅重排的时序。** [房主选定房型](protocol.md#消息与编号)后，[BranchRound](../extensions/RatLab.Rooms/BranchRound.cs) 在原场景调用 [NativeReorder.Begin](../extensions/RatLab.Rooms/NativeReorder.cs)，保留餐厅主线、笼子、出生与角色的原版生成流程。[SwapContents](../extensions/RatLab.Rooms/SwapContents.cs) 和 [SwapWalls](../extensions/RatLab.Rooms/SwapWalls.cs) 调整后场房间及门洞，[SwapDining](../extensions/RatLab.Rooms/SwapDining.cs) 调整前厅桌椅、桌烛和投放点。前后场共用一次布置和复位。`Place` 在初始化后刷新路标、物理位置和小地图。

**四桌与长桌分别判断。** 布局 8、9 的 `WithFourTables` 为真，保留长桌、壁炉两侧座椅和 38 号酒瓶点。Tab 图按真实桌面绘制长桌、一张四人桌和三张圆桌。布局 9 叠加布局 1 的后场对调，厨房西门通向储藏室，南门通向办公室，图上补画移位后的通风管。联机的 `BackRoomsSwapped` 只含 1、3、4、9，`LongTableMoved` 只含 2、3、4。

**三门配货间。** 由「每晚都不一样」（`Room = 7`）抽中时发送房型 23（旧配置 `Room = 14` 归一到 7）。[NativeDispatch.Select](../extensions/RatLab.Rooms/NativeDispatch.cs) 在原版生成物品前选定要迁移的货架和刷物点。`Place` 阶段由 [NativeAnnex.BuildReorderedRoom](../extensions/RatLab.Rooms/NativeAnnex.cs) 搭好西侧房间，三扇门分别通办公室、厨房和储藏室。原房保留原名，长桌和 38 号酒瓶点不动。

**环廊餐厅。** 由「每晚都不一样」（`Room = 7`）抽中时发送房型 24（旧配置 `Room = 15` 归一到 7）。[NativeEastLoop.Select](../extensions/RatLab.Rooms/NativeEastLoop.cs) 把厨师出生点移到厨房东门内，迁移货架、刷物点、水槽与纸巾架。`NativeReorder.Place` 搭好[书柜北廊](../extensions/RatLab.Rooms/NativeNorth.cs)和东侧通路，储藏室东门通卫生间前室，西侧通风管保留。地图由 `NativeNorthMap` 与 [NativeEastMap](../extensions/RatLab.Rooms/NativeEastMap.cs) 合绘。若客机厨师已在旧点生成，只有拥有端在加载遮罩内、获放行前才可[对齐出生点](hooks.md#地图扩展接入点)。

**开放厨房与失重厅。** 「每晚都不一样」抽中开放厨房时发送房型 25、布局 13。[开放厨房](../extensions/RatLab.Rooms/NativeOpenKitchen.cs)打开北、东拱门，移动中岛和铃铛，增加屏风与南巷。`RoomStations.RevealOpenings` 让从拱门和南巷望得见的几间原房脱离旧墙的遮挡表，保留碰撞与主题开关。`Room = 17` 对应房型 26、布局 15。[失重厅](../extensions/RatLab.Rooms/NativeGravityAnomaly.cs)增加倒悬餐桌、翻桌掩体、斜坡和五处跳台，沿用原版重力。浮桌和浮箱之后，`SkyDecks` 按落脚顺序保存北窗三处跳台的边界，供 Tab 绘制轮廓、连线和方向箭头。进出两图时由 `NativeReorder` 调用各自的 `Select`、`Build`、`Draw` 与 `Reset`。单人练习仍分别用 `Choice = 16` 和 `17`。

**整厅异象。** 血月烛海、沉船餐厅和[没画完的餐厅](../extensions/RatLab.Rooms/NativeUnfinishedDiner.cs)允许没有原件移位的布置。盗梦镜厅按自己的方案布置前厅。「每晚都不一样」抽中[打烊搬家](../extensions/RatLab.Rooms/NativeClosingTime.cs)时发送房型 31、布局 16。它共用开放厨房的中岛与拱门，以及失重厅的原桌椅和刷物点迁移，只提交一次移位计划。`Place` 中途失败时先由 `NativeReorder.Reset` 撤销本端布局，再由外层处理返厅。联机编号见[同一份映射表](protocol.md#消息与编号)。

**沉船餐厅的鼠道（1.0.1）。** [FloodedTunnel](../extensions/RatLab.Rooms/NativeFloodedBistro.cs) 只把与积水连通且在当前水线内的地道算作入水。鼠身据此判断能否洗掉面粉，[镜头](../extensions/RatLab.Rooms/NativeFloodUnder.cs)还按所在位置的实际波面调整水下效果。

**单人固定任务。** [ReorderLab](../extensions/Practice/ReorderLab.cs) 把练习选项 `Choice` 映射到布局。`Room` 是联机选图编号，见[地图协议](protocol.md#消息与编号)。进出整厅场景或重练时，[Room.ChangeMap](../extensions/Practice/Room.cs) 重新加载餐厅。[菜单检查](../extensions/Practice/PracticeMapChecks.cs)核对选项、实物、任务书和换图复原。

- 「两间房，四张桌」的两个开局（`Choice` 为 9 或 10）共用布局 9。`NativeReorder.Place` 成功后，[PracticeGoals.Replace](../extensions/Practice/PracticeGoals.cs) 把首卡设为电脑或戒指，后接电线、桌烛和预订牌。先揭晓两项，四项做完三项就赢。戒指、预订牌分别计分。
- [双廊餐厅](../extensions/Practice/README.md#双廊餐厅)（`Choice = 11`）在布局 10 同时打开传菜间鼠洞和书柜北廊。角色与实物就绪后，`BeginCircuit` 关闭本局原版测试模式，交给 [ServiceTask](../src/RatLab.Advanced/ServiceTask.cs) 处理双炉、双厕和两件同窝。三项都要完成。离场时 `Reset` 先清理任务再复原场景。

其他整厅练习按原版抽牌。联机重排沿用房主星数和任务设置。

[IRestaurantLayout](architecture.md#跟随原餐厅的布局) 提供本端重排编号、房名、替代点、扩建摆位回调和复位通知。[RestaurantMap](../src/RatLab.Advanced/RestaurantMap.cs) 用它换算后场坐标和矮柜偏移。客机先收到任务帧时，[SwapSlots](../extensions/RatLab.Rooms/SwapSlots.cs) 在换房前通知 Advanced 撤销静态摆位，后续帧按新坐标重做。返厅时也先撤销任务摆位，再还原房间、墙体和路标。拾取物仍由房主同步。

### Tab 地图与房名

[NativeFloorPlan](../extensions/RatLab.Rooms/NativeFloorPlan.cs) 在原版 `Minimap` 层绘制本局通路。任务书和鼠窝沿用原版相机。门洞留白，鼠洞用相向尖角标出。各房型分别持有本次图层，离场时撤下并还原被移动或隐藏的原件。绘制失败只清理该图层，不改变已建通路或建图确认。

- [NativeAnnex](../extensions/RatLab.Rooms/NativeAnnex.cs) 按房间边界和门框画扩建，传菜间另画通向厨房的鼠洞。[DiningScreen](../extensions/RatLab.Rooms/NativeDiningScreen.cs) 读取实际隔断和拱孔的位置，可与扩建同场。
- [NativeReorder](../extensions/RatLab.Rooms/NativeReorder.cs) 按搬动后的管口、弯头和桌面绘制后场通风管与前厅桌位，不采集桌上的物品或任务点。
- 搬笼后，[LocalView.Receive](../src/RatLab.Advanced/LocalView.cs) 分开记住地点提示是否已发和上次请求刷新地图时的笼体位置。位置晚到时按后续状态补刷小地图，同一笼位不重复提示。换局、结束或 `CageSite` 改变时清除两项记录。
- [AnnexNames](../extensions/RatLab.Rooms/NativeAnnexNames.cs) 用 `NativeAnnex.Room` 为门牌、地图和任务提供本机房名。2、5 号房区分原办公室与值班室，1、3、4、6 号房区分原储藏室与备货间、分拣间或传菜间。[门牌](../extensions/RatLab.Rooms/NativeAnnexSigns.cs) 按过门方向标出目的地。[RoomHints](../extensions/RatLab.Rooms/RoomHints.cs) 更新任务地点行与短清单。若客机先完成原版初始化再收到地图确认，布置完成后重建对应卡片，仍由原版判断何时揭晓和划线。

**地图与对局目标。** 随包的 Rooms 只改变餐厅布局。其他插件若接管整组目标，可通过 [`IGoalOverride`](api.md#谁接管本局任务) 分开报告设置预览和本局生效状态。Advanced 通过 API 查询，无需引用 Rooms。

**技术边界。** Config、QoL、Advanced、Rooms 各有一条项目引用和一条 BepInEx 硬依赖，均指向 API。构建后由 [契约检查器](../tests/RatLab.ContractCheck/Program.cs) 读取成品核对。进阶客机最小依赖为同版 API + Advanced。只玩房主 QoL 时朋友可用原版。单装 API 不增加房规，但进入大厅后会自动上报已加载的 Rat Lab 模块和版本。API + Config 缺少功能插件时仍能在「玩家」页看每人的版本。

**控制权在哪里核对。** 房主处理延迟到达的输入或结束读条时，通过 [Round.ControlledPlayer](api.md#房主对局事件) 查询当前在线玩家控制的角色。涉及具体实体的动作还要与起手对象核对。API 不推断玩家能否用技能。[QoL](../src/RatLab.QoL/ReservedSignGuard.cs)核对预订牌能否拾取。鼠的 `HeldObject` 指向牌且牌的 `HeldBy` 指回该鼠时，房主拒绝这只鼠对其他物品的拾取或放下请求。仅剩单向引用时，这项保护不生效。Advanced 判断进阶动作是否过冷却、能否入笼使用。练习房直接编译玩法源码，用本地控制对象替代房主查询，不同时加载正式插件。

### 跟随原餐厅的布局

[RoomsPlugin](../extensions/RatLab.Rooms/RoomsPlugin.cs) 显式实现 [`IRestaurantLayout`](../src/RatLab.API/IRestaurantLayout.cs)。它提供本端布局、摆位回调和复位通知。无需由任务模块引用 Rooms 程序集或读取房主的地图配置。餐厅重排仍走完整对局。

| `ReorderLayout` | 当前端生效的布局 | 对应 [Rooms 网络房型](protocol.md#消息与编号) |
| ---: | --- | --- |
| 0 | 未重排。包括未安装 Rooms、等待确认、保留原图、扩建和隔断 | 无重排编号 |
| 1 | 办公室与储藏室对调 | 17 |
| 2 | 前厅长桌横摆 | 18 |
| 3 | 长桌横摆与后场对调 | 19 |
| 4 | 长桌居中与后场对调 | 20 |
| 8 | 四桌换位，长桌和后场保留原位 | 21 |
| 9 | 两间房，四张桌，长桌不动，后场对调 | 22 |
| 11 | 三门配货间，保留长桌和原版任务抽签 | 23 |
| 12 | 环廊餐厅，储藏室东门通卫生间前室，另开书柜北廊 | 24 |
| 13 | [开放厨房](../extensions/RatLab.Rooms/NativeOpenKitchen.cs)，北、东拱门和南巷 | 25 |
| 15 | [失重厅](../extensions/RatLab.Rooms/NativeGravityAnomaly.cs)，翻桌掩体、斜坡和跳台 | 26 |
| 16 | 打烊搬家，中岛转向、桌椅收边和装卸坡 | 31 |
| 17 | 血月烛海 | 27 |
| 22 | 盗梦镜厅 | 29 |
| 23 | 沉船餐厅 | 30 |
| 24 | [没画完的餐厅](design.md#没画完的餐厅)，前厅分成有颜色和白模两半，定时对调，不挪家具 | 32 |

联机保留 15 套重排布局（网络房型 17～27、29～32）。五项可直接指定布局。「每晚都不一样」覆盖布局 1～4、8、9、11～13、16，对应房型 17～25、31。[菜单顺序与配置号](protocol.md#消息与编号)由 [ManualMaps](../extensions/RatLab.Rooms/NativeShortcutRoute.cs) 映射。不要按菜单下标推算布局。[单人练习](../extensions/Practice/README.md#整张餐厅)独有的布局 5～7、10 不占用联机房型。

后场对调匹配布局 1、3、4、9，横摆长桌匹配 2、3、4，转动中岛匹配 13、16。失重厅与打烊搬家共用东坡限制，避开 5、6 号法阵点。[任务摆位筛选](protocol.md#餐厅摆位与微波炉)由任务模块按实际布局处理。

**这是 Rooms 和 Advanced 之间的内部约定。** `IRestaurantLayout.Active` 表示本端是否接管餐厅布局。插件加载后先返回 `false`，只在负责本端本局的餐厅布局时返回 `true`。单间扩建或隔断也可以生效，所以不能用 `ReorderLayout != 0` 代替这个判断。客机已回执本局餐厅提议时，可先接收还原和炉位就绪的订阅，地图确认前仍返回原图的地点与坐标。回退或换局时撤销。

[RestaurantMap](../src/RatLab.Advanced/RestaurantMap.cs)按 `ratlab.rooms` 查询具体实例，仅在它启用且负责本局时使用该布局。第三方地图不应实现这个随场景变化的内部接口。

[性能日志](../src/RatLab.Advanced/PerfMeter.cs)与任务摆位共用布局查询。没有布局时编号按 0 处理。该值来自本端的 `BranchRound`，与大厅预设 `Room`和[进阶状态帧的 `Layout`](protocol.md#餐厅摆位与微波炉) 分别使用。布置任务时读取当前值，不能用它判断是否已收到所有 `Built` 回执。

**v44 新增 `string AlternateStation(GameGoal goal, Location room, out Vector3 point)`。** 调用方传入任务与本局抽到的候选房间。提供替代点时，返回该地点的本机显示名，把世界坐标写到 `point`。无替代点时写 `point = default` 并返回 `null`，调用方沿用原坐标和房名。查询可能随摆位和文字刷新重复执行，请勿在查询中抽签、移动原件或发消息。

[三门配货间](../extensions/RatLab.Rooms/NativeDispatch.cs)在布局 11 下处理两项查询。`RingBell` 配 `Location.BackOffice` 返回北货架落点。只有随机任务点抽到办公室铃位时，[任务摆位](../src/RatLab.Advanced/Restaurant.cs)才按原候选朝向移动铃铛，保存原姿态并负责复位。电话和戒指仍按原候选摆放。割面粉袋（1010）配 `Location.Kitchen` 时，检查原厨房两袋的实际位置。货架上的袋子已在配货间内才返回「配货间」和袋子坐标。哪袋还能割由 [FlourTask](../src/RatLab.Advanced/FlourTask.cs) 判断。

抽纸（1009）配 `Location.RestRoom` 时，先核对纸架是否在后廊区域内。布局 12 返回「洗杯后廊」，布局 13、16 返回「南巷」，坐标取纸架当前位置。若客机在原版初始化后才收到地图确认，[BranchRound](../extensions/RatLab.Rooms/BranchRound.cs) 补放机关后调用 [RoomHints.RefreshLocations](../extensions/RatLab.Rooms/RoomHints.cs)，按本局布局刷新已画出的任务卡和短清单。厨师出生点和原水槽仍由 Rooms 移动。

v32 为该接口增加 `string RoomName(Location location)`。实现接口的插件须提供这个方法。它只在本端已建好的扩建房间与原房相似时返回原房的本机名称，其他地点返回 `null`，由调用方沿用原版译名。扩建时 `ReorderLayout` 仍为 0，任务点也可以不换位。查房名无需先判断这两项。

| 本局扩建 | 传入的原版地点 | 简中返回值 | 新房门牌与地图 |
| --- | --- | --- | --- |
| 2 值班室、5 转向值班室 | `Location.BackOffice` | 原办公室 | 值班室 |
| 1 备货间、4 转向备货间 | `Location.StorageRoom` | 原储藏室 | 备货间 |
| 3 分拣间、6 传菜间 | `Location.StorageRoom` | 原储藏室 | 分拣间或传菜间 |

[AnnexNames](../extensions/RatLab.Rooms/NativeAnnexNames.cs) 使用实际建好的 `NativeAnnex.Room` 选词。显示已揭晓任务的线索时，[Restaurant.RoomLabel](../src/RatLab.Advanced/Restaurant.Hints.cs) 按 `RestaurantMap.RoomName(room) ?? room.TranslateEnum()` 取本机文字。不要把显示名当作地点编号或跨局缓存。门牌、Tab、任务书和[搬笼地点提示](../src/RatLab.Advanced/CageMove.cs)使用同一套房名，`RoomName` 不移动任务对象，也不发网络消息。

v33 为 `IRestaurantLayout` 增加三个成员，供餐厅扩建与随机任务点共用。已有实现须一起更新。没有相应扩建的实现可返回 `null`、不触发事件并让搬运方法返回 `false`。

| 成员 | 调用约定 |
| --- | --- |
| `string AnnexOvenRoomName { get; }` | 从本局确认的实际扩建房型取本机名称，供房主在建房前判断能否抽签。只有 1、3、4、6 号房可返回非空值。房名本身不能证明微波炉已搬入 |
| `event Action AnnexReady` | 本机搭好可放炉的扩建房与箱堆后触发一次。可能早于或晚于任务帧。先尝试搬动，尚未就绪时再订阅，清场时从原实例退订 |
| `bool MoveAnnexOven(GameGoal goal, Action<Transform, Vector3, Quaternion> move)` | 核实箱堆和原件后，依次为储藏室炉体根、插头、插座调用 `move`。参数依次为原件根、目标世界坐标和相对旋转。校验失败返回 `false`，不调用回调。用 `goal` 区分双炉任务的地点行 |

[Rooms](../extensions/RatLab.Rooms/NativeOvenMove.cs) 负责确定落点和验证原件，[Advanced](../src/RatLab.Advanced/Restaurant.cs) 通过自己的移动回调保存原姿态、搬动和复位。仅搬运成功后才设置[布局标志 `0x1000`](protocol.md#餐厅摆位与微波炉)。`RoomName(Location.StorageRoom)` 仍指原储藏室，其他任务的地点不会随微波炉改变。

`Restoring` 是本机无参数事件。客机准备重排原件前，以及各端复位重排或撤下储藏室扩建时，[SwapSlots](../extensions/RatLab.Rooms/SwapSlots.cs) 通知订阅者先撤回依附于这些原件的调整。地图确认和进阶首帧可能先后互换。即使布局仍为 0，Advanced 成功应用非零任务方案或法阵后也会订阅。收到通知后调用 `Restaurant.Apply(0)`，从原实例退订，清空本次换位和缓存。若任务帧先到，后续有效帧可再按重排后的实际家具摆放。通知只负责清理，不能用它重抽目标或修改其他插件的预设。

餐厅扩建、桌间隔断和重排由 [Rooms](../extensions/RatLab.Rooms/RoomsPlugin.cs) 在房主正式确认地图前查询，让已在加载的原连接有时间补报。房主未安装 Advanced 时可独立改图。若已登记 `ratlab.advanced`，须有同版有效实例并实现 [`IRestaurantRules`](../src/RatLab.API/IRestaurantRules.cs)，否则保留原图。Advanced 通过 `AllowsLayoutChanges` 读取自己的预设，两项都关时无需客机上报，任一项开启时要求全员上报同版 API 和 Advanced。客机无权批准改图。

## 关键时序

1. 标题页点“模组设置”按钮，Config 通过 [Panel](api.md#设置与规则的归属) 展示已安装功能模块的设置。建房时 QoL 的 [RoomSize](../src/RatLab.QoL/RoomSize.cs) 替换传给 Steam 的大厅容量。缩容下限取实际连接数和大厅成员数的较大值。
2. 在大厅等待时，装有 API 和 Config 的房主和客机都能按 F8 或使用“模组设置”便签。[大厅同步](protocol.md#大厅同步)将成员自报的模块和版本与房主设置一起下发。房主端的 API [采集房规后才选取当帧视图](api.md#设置与规则的归属)。房主进入原版设置页编辑，客机只能查看。报告不齐不阻止原版开局，但会影响本局能否启用职业与任务。
3. 厨师人选沿用原版随机或手动点名。`InitializeWorld` 前缀中，房主的 `RoomsPlugin.Decide` 通过 [`RoomSync.Commit`](../extensions/RatLab.Rooms/RoomSync.cs) 复核成员与地图，`BranchRound.Begin` 成功后才发送地图启动消息。条件不符或确认不齐时沿用餐厅预设。原版生成角色和计分项。
4. `InitializeWorld` 返回时，[Round](../src/RatLab.API/Round.cs)先结束旧局。清除当前游戏、主机、嘲讽去重和抓取保护后，按订阅顺序同步通知 `Ended`。只有原实例仍有效、回调未重开或卸载且房主仍处于普通对抗时，才递增 `Round.Id` 并通知 `Started`。同一实例嵌套重开也会中止旧通知。停服回调检查登记时的 `_revision`，防止较早的监听器已经重开、旧回调又结束新局。普通订阅异常按监听者分别记录，其他有效回调继续执行，[事件规则](api.md#房主对局事件)说明重入与异常处理。此时笼子可能尚未就绪，实际交互时再取引用。
5. [Advanced 的开局回调](../src/RatLab.Advanced/Plugin.cs)先调用 `Round.GoalsReplaced(preview: false)`。若其他插件已接管整组目标，Advanced 结束旧会话，本局暂停职业对抗和任务异化。否则先读两个开关，有任一开启就核对全员的 API 和 Advanced。通过后才分配 `Session.Epoch`。职业局按[分配规则](design.md#怎么分队)抽鼠职与流派，普通身份一起洗牌。单鼠局排除傀儡师和魔术师，不足 3 只鼠排除牧羊人。全员职业只允许侦察员、欺诈师、飞鼠重复。百变鼠的轮换池取决于[开局阵容与职业开关](../src/RatLab.Advanced/Rules/RotationDeck.cs)。开局总鼠数决定[分档冷却](../src/RatLab.Advanced/Rules/ChefCooldown.cs)，复活不重抽或刷新冷却。

6. 职业局的[开局教学](../src/RatLab.Advanced/RoleIntro.cs)读取本人状态帧和当前按键，自动显示 11 秒，不需确认。厨师选择结束后再显示。内鬼被策反时另显示一次。所有登记过的主动鼠职与厨师流派（含通灵师离体归位与还魂、塔罗师抽牌与首死自救、枪手挑战与空手召回、放逐者落圈等）均经 `LocalView.SendAimed` 与 `RoleRuntime.Press` 共用[按键请求 `Press`](protocol.md#press)。画面的 `OnAim` 返回真的职业先瞄准、松开才发，由 [RoleStage.Fires](../src/RatLab.Advanced/Roles/RoleStage.cs) 判断这一帧放不放，途中放不了就作废。被动职业中飞鼠使用跳跃、幽影用趴下键静步，不发 `Press`。自由行动的内鬼在 `MoleRoleView.OnPress` 里改发[报点请求 `Report`](protocol.md#moleview)。追猎中靠近可见脚印，按原版交互键由本机处理分析，原版交互优先。枪手在决斗里开枪、隐行者按使用键显形和[牧羊人落地回执](protocol.md#报点传送)走 [`Send`](protocol.md#职业通知和操作)。开局流派三选一走 [`Choice`](protocol.md#厨师选择)（1～4）。被放逐的鼠用 [`Exile` 消息](protocol.md#exilestate)报告进度。[搬笼](../src/RatLab.Advanced/CageMove.cs)在职业局默认开启，保留已有配置，沿用原生笼门交互，厨师空手瞄准关好的空笼，按住使用键 0.8 秒。准星在笼身上且本帧没有其他原版候选时，才补入真实笼门交互。[CageHint](../src/RatLab.Advanced/CageHint.cs) 读取本帧或上一帧瞄准结果，在左下角提示受阻原因。上一帧的提示不提供交互资格。房主在读条结束时复核条件，搬笼不会开门或结算救援分。其余条件通过但无合格笼位时，只向厨师本人发送 [NoCageSite](protocol.md#cast)，不计冷却。未被抱的第一人称远端欺诈师在 `Press` 里带上施法瞬间的相机朝向，供房主校验。移动仍由角色拥有者执行。网络对象替换时旧冲刺失效。
7. 两种开关的组合见下表。任务启用时才抽任务点和复活法阵，储藏笼排除 3 号法阵。两种有效阶段共用任务初始化。满足同版条件才按房主设置加入扩展任务。职业局随后提供[厨师选择](../src/RatLab.Advanced/ChefChoice.cs)，真人厨师最多有 8 秒从至多三项中选一项。
8. [1.0.1 进阶对局](protocol.md#进阶对局)使用 `ratlab.advanced.1.0.1`。职业局的客机收齐首份 `State` 和[开局数值 `Numbers`](protocol.md#numbers) 才进局，纯任务局收到首份 `Tasks` 就进局，由此确定局次、阶段和任务标志。加载中收到的消息先存着，加载完按原来的顺序处理。中途改阶段或变更标志的帧被拒绝。游戏离开 `InGame`、房主结束对局或网络实例更换时，撤销旧会话，恢复原件并清理本地显示。同一连接重开时，上一局的迟帧不能抢先建立新局。

**退场与卸载。** 先清本轮身份和配置，再用 [Cleanup](../src/RatLab.Advanced/Cleanup.cs) 逐项释放可能触发原生回调的资源。回调已重开时，旧清理停止。单个异常保留原栈，多个异常按顺序汇总。插件卸载还要清理记分订阅和自建字底阴影材质。原版记分画面仍在用的内鬼身份需保留到记分结束。

**按键与伤势。** 原生动作行由游戏缓存按键名。单键提示按当前输入路径和设备取显示文字，重绑时清除，缩略键名不参与联机。自疗的组件引用跟随每次伤势，解绑后不在全局按物件编号保留。

### 职业与任务如何组合

[HostOptions](../src/RatLab.Advanced/Settings/HostOptions.cs) 分别用 `[Match] Enabled` 和 `Tasks` 保存职业对抗与任务异化。新配置及缺项默认开启，保留已有的明确选择。「本页恢复默认」把这两个总开关打开，并还原「本局」页的其他选项。职业和任务的细项在各自的页，不受影响。

下表适用于原版餐厅、扩建、重排、桌间隔断和地图确认前回退的餐厅。只要有一项开启，房主就用 [`Panel.MatchVersionIssue`](api.md#查询开局模块) 核对自身和每条当前连接的同版 API、Advanced 报告。缺报、缺件、插件停用或版本不符时结束旧会话，房主看到首个问题，本局职业和任务一并回退原版。预设不改，下一局重新判断。下表的启用结果以核对通过为前提。

| 职业 | 任务 | 房主开局决策 |
| --- | --- | --- |
| 关 | 关 | 退出旧会话，保持 `Phase.Off = 0`，不建立新会话 |
| 开 | 关 | `Phase.Match = 1`，保留职业和职业工具。`Layout = 0`，无任务锁定或扩展任务抽取 |
| 关 | 开 | `Phase.Tasks = 2`，只处理任务，原版控制与嘲讽照常 |
| 开 | 开 | `Phase.Match = 1`，按各自设置启用职业、任务换位、法阵位置、锁定与扩展任务抽取 |

[JobDraw](../src/RatLab.Advanced/Rules/JobDraw.cs) 管理 11 种开局鼠职和 8 种厨师流派，默认全部勾选。「全员职业」默认开启，给每只鼠分配职业；关闭时按开局鼠数 40% 自动决定技能鼠数量（至少 1 只）。两种职业局共用[开局条件](../src/RatLab.Advanced/Plugin.cs)。枪手、放逐者、守望者、赌徒和塔罗师另要求恰有一名真人厨师且至少有一只鼠。厨师初抽与备选、鼠职初抽与百变轮换均按这些条件筛选。已有固定塔罗师时，百变鼠不能再借用抽牌技能。

职业局和结束帧用 `State` 消息，正文是[职业编号](protocol.md#职业编号)加 [Frame](protocol.md#frame)。`Jobs.State` 汇集个人状态和全员共享状态，房主本人直接应用，客机按受控身体分别收取。`Features` 是两字节的 `TaskFeatures`。1、2、4 保留给旧试验。正式局可用 8 [随机电话号码](protocol.md#随机电话号码)、128 [破坏进度](protocol.md#破坏进度)和 256 [纸架取纸](protocol.md#抽纸与取纸)。职业局还可用 16 [开笼时机判定](protocol.md#开笼时机判定)、32 [快速下药](protocol.md#快速下药)、64 [鼠夹抹药](protocol.md#药夹)。结束帧标志为 0。仅凭标志为 0 不能断定任务异化已关闭。

仅 `Phase.Tasks` 使用 `Tasks` 消息，正文是 [TaskFrame](protocol.md#taskframe)。房主向客机发送阶段、当前身体、任务方案、进度、锁定截止时间和任务标志。两端本地视图使用无职业默认值。仅 `Phase.Match` 处理职业请求、[抽牌与猜碗通知](protocol.md#抽牌与猜碗)、`ScoutSignal` 和 `Cast` 事件。纯任务局拒收开笼判定位 16、快速下药位 32 和鼠夹抹药位 64，不启用职业抽签、厨师选择、抓取保护或技能输入。[Session](../src/RatLab.Advanced/Network/Session.cs) 按局次和[消息种类](protocol.md#消息)分派。抽纸请求带鼠身编号，反向的飘纸通知没有正文。`Emit` 先检查事件和收件人，只有[共享事件](protocol.md#cast)允许广播。

[SkillOptions](../src/RatLab.Advanced/Settings/SkillOptions.cs) 维护 2 项厨师共享参数（`[Skills]`）、仅房主使用的 `[Match] PoisonSeconds` 与塔罗牌概率。全部自带与第三方职业的开关及数值由 [RoleOptions](../src/RatLab.Advanced/Settings/RoleOptions.cs) 按各自配置节绘制和保存。新装和缺项使用默认值，升级保留已保存的有效值。[房规板](../src/RatLab.API/Panel.Board.cs)按所选职业、页签或全部设置逐行恢复默认，下局生效。

[TarotOptions](../src/RatLab.Advanced/Settings/TarotOptions.cs) 调用 `Panel.Step` 时，自动牌以当前概率为默认值，固定牌以原始牌率为默认值。重置塔罗师、「老鼠」页或全部设置时，只有偏离默认值的固定牌恢复自动。牌率总和有误时不绘制牌率行，按默认概率抽牌，保留原配置。「全部恢复自动」直接把所有固定值改为 `-1`，与缺项相同。

职业局房主从 `Snapshot()` 取得 2 字节厨师共享 `Tuning`，连同 `RoleRuntime` 打包的各登记职业数值，随 [`Numbers`](protocol.md#numbers) 每局发一次。厨师共享逻辑读 `Tuning.Current`，设置面板和[收到时的核对](protocol.md#身份与技能参数)共用 [SkillRanges](../src/RatLab.Advanced/Rules/Tuning.cs) 定义的取值范围。`[Match] PoisonSeconds` 仅房主读取，任务锁定另行处理。

### 大厅里的模块报告和房规

[`LobbySync`](../src/RatLab.API/LobbySync.cs) 在大厅用 `ratlab.lobby.4` 交换已启用的 Rat Lab 模块和[主动上报的扩展](api.md#查询开局模块)的版本。房主根据实际连接登记报告，只向有报告的在线成员发送汇总。开局时房主为 `Round.Started` 回调保留报告，供 `Panel.MatchVersionIssue` 核对连接和版本。仅未上报的原连接可在 `Round.Active` 生效前补交首份有效报告。即使同步回调抛错，开局流程也在 `finally` 中执行 `LobbySync.FinishLoading`。每次进入大厅都创建独立的 `Registration`，让已在分发的旧状态、断线、停服或消息回调失效。返厅重新上报。模块清单限 2 KiB，设置快照发 32 KiB、收 64 KiB。超限时优先保留随包模块，输出仍按原顺序。独立的进阶对局频道负责技能和开局参数。

[`LobbyOptions`](../src/RatLab.API/LobbyOptions.cs)在房主端按 `Panel.RegisterOptions` 注册的模组入口采集各层页面。`Tab` 把内容放进固定页签，`Page` 和 `Feature` 在名单页是一项，在平铺的页签里是一组，`Feature` 多一个开关。`Choice` 用于餐厅布局、手选地图、扩建房间和桌间隔断。快照保留路径、标题、说明、开关、当前选项名和数值，不执行按钮动作。客机从快照绘制[只读页](api.md#让扩展的房规出现在客机页面)，不调用本机房规回调。只有内置模块的 `D` 说明行满足全员同版与词条可完整还原时，才允许[省略原文](protocol.md#房规翻译标签)。其他内容保留房主原文和实际值。开关状态和导航文字用本机语言。没有放进固定页签的模组列在「更多」页。

[`Board`](../src/RatLab.Config/Board.cs) 是居中的一张板，按屏幕等比缩放，内容多了就滚动，字号不变。可编辑的多选一控件首尾循环，数值用滑条和加减号，停在上下限。房主可用箭头或[展开列表](maintenance.md#地图复核)选图。客机主动查看房规时，板子借用本机暂停页并隐藏原菜单，关闭后还原。客机只读当前选项，看不到房主的页码、候选按钮或箭头。

**玩家页。** 以房主清单为准，名单上逐人标出和房主一致还是不同，点名字看他每个模块的版本。页脚写到场和已上报人数，有差异时写出来。只有客机额外上报的模块不构成缺项。这里比较房主清单中的所有模块，[对局启用条件](#职业与任务如何组合)单独检查 API 和 Advanced。

### 侦察和离体的储备

[RoleRuntime](../src/RatLab.Advanced/Roles/RoleRuntime.cs) 经 [RoleClock](../src/RatLab.Advanced/Roles/RoleClock.cs) 按玩家与职业分别保存 [Reservoir](../src/RatLab.Advanced/Rules/Reservoir.cs)。结束时结清本次消耗并重算回充起点。侦察每次至少扣 1.5 秒、起手需 1.5 秒。离体每次至少扣 3 秒、起手需 4 秒。达到起手门槛时 `Wait = 0`，可直接使用旧储备。侦察默认收回后等 6 秒，每 6 秒补 1 秒。离体默认在归位或借尸后立即开始回充，每 3 秒补 1 秒。两项回充等待均可调 0～60 秒。[Medium](../src/RatLab.Advanced/Rats/Medium.cs) 记录归位帧，避免鼠身在同一帧把归位或借尸按键再当成离体。起手与收回边界见[储备测试](../tests/RatLab.Tests/ReservoirTests.cs)。

`RoleRuntime.Write` 给未激活的储备技能写入[两个等待时间](protocol.md#储备与回充)。`Cooldown` 表示多久后开始补，`Wait` 表示多久后储备足够再开。[NativeHud](../src/RatLab.Advanced/NativeHud.cs) 按帧龄扣除已过时间，按本机语言区分「现在可用」「回充中」和等待提示。侦察到期但收回帧未到时，先按截止时刻和本局参数推算耗尽状态。实际再开仍等房主确认。

**显示空间。** [HudArt](../src/RatLab.Advanced/HudArt.cs) 按可用宽度调整开局教学、候选流派和技能栏。鼠状态栏较高、上下空间不足时，技能栏移到状态栏右侧靠近底边。复核大房间、任务锁和中英文长提示同时出现时的可读性。

[警觉](../src/RatLab.Advanced/ScoutAlert.cs)由 [NativeHud](../src/RatLab.Advanced/NativeHud.cs) 按当前鼠职绘制，不读写侦察储备。职业局由真人厨师端 [ScoutSight](../src/RatLab.Advanced/Network/ScoutSight.cs) 在 `GameCamera.LateUpdate` 后采样实际相机。检查视口、近远裁面、渲染层、鼠身网格和藏身状态，至少两个身体可见点无遮挡才报可见。房主按 [ScoutSignal](protocol.md#scoutsignal) 核对身体与职业，只转发给对应侦察员。接收端用本机已同步的位置与镜头方向画亮边，断视、过期或失去资格即收起。仅练习房保留本地估计。遮挡边缘、采样频率与网络延迟仍可能影响结果。

### 交互距离

1.0.1 用 [InteractionReach](../src/RatLab.Advanced/InteractionReach.cs) 区分贴身、查找身体和复核救援。塔罗师代抽和傀儡师套鼠替身共用 `AimedBody`。本机从鼠眼沿准星直射，射程取 `MaxInteractDistance`，只认首先命中的其他鼠的 `GunHitbox`。本机和房主都按两只鼠当前的水平半径核对中心间距，房主不改选目标。通灵师归位或借尸则量两个控制器原点之间的距离，再查通路。队友救援先由原版交互选中目标，[房主](../src/RatLab.Advanced/TrapSnare.cs)另查施救距离和遮挡。任务机关各自指定[复核点](../src/RatLab.Advanced/ServiceGoals.cs)。各项[数值与出处](research/numbers.md#交互距离)分开记录。

### 通灵师的两种借尸

**生前离体。** [Projection](../src/RatLab.Advanced/Projection.cs) 让原身留在场内，玩家控制幽灵。[ScoutVision](../src/RatLab.Advanced/ScoutVision.cs) 每 0.2 秒查找可借鼠尸，绘制前重新核对资格。紫色原身与青绿色鼠尸重叠时优先标出原身。原身在 0.75 米内、未被抱且无遮挡时优先归位。改借别的鼠尸时原身死亡，新身体沿用原饱食度。这次换身保留送笼次数，也不占用首次死亡后的还魂机会。

**首次死亡。** [RoleLife](../src/RatLab.Advanced/Roles/RoleLife.cs) 按玩家第一次真正死亡时的能力登记。通灵师可借尸还魂，塔罗师可[翻牌自救](#抽牌与猜碗)。百变鼠按死亡时借用的能力判断，内鬼没有这两种机会。房主在轮换前检查死亡，原版生成幽灵后，把资格绑定到本次连接和受控幽灵。离体超时或离体中原身死亡，房主确认死亡后沿用原幽灵。换连接、换幽灵均不继承资格。

**选取与复活。** [目标判定](../src/RatLab.Advanced/Projection.Target.cs)排除自己的遗体、仍受控或被抱的鼠尸、鼠替身、容器内、管道内和危险区内的目标。房主取 0.75 米内无遮挡的最近一具，等距取网络编号较小者。还魂时在遗体处生成归本人控制的新鼠，使用原版初始饱食度，不改变原主的幽灵。还魂不消耗离体储备，也不占法阵次数。先由法阵或天使复活也会用掉这次机会。原版胜负判定照常。

### 法阵次数

[复活法阵](protocol.md#通灵师归位与还魂)沿用原版全队 3 次。旧配置 `ScaleRitualUses` 不再绑定，人数、切换职业或任务都不改变次数。任务异化的 `ShuffleRitual` 只决定地点。法阵余量与扣次均由原版处理，天使与通灵师还魂不占次数。

[复活后缀](../src/RatLab.Advanced/Projection.Death.cs)在同局核对旧幽灵已退场、原玩家已控制新鼠，再清除首死资格和本条命的送笼记录。

### 欺诈师的分身

[房主](../src/RatLab.Advanced/FieldEffects.cs)核对空手、落脚点和可用路线。至少一路可用才发动。普通分身发一次 `EffectKind.Rat`。躲在真碗里的欺诈师改发一次 [`EffectKind.Bowl`](protocol.md#碗下分身)，用真碗的网络编号查找占用者。两种分身共用冷却、冲刺加速和[队形算法](../src/RatLab.Advanced/Rules/DecoyFormation.cs)。

1.0.0 的 6 只假身与真身平分一圈，中间两只按房主起手时间决定哪只镜像。1.0.1 从真身右邻开始给 5 只假身编号，依次为镜像、同向、镜像、同向、镜像。两侧邻位都与真身反向转。各端按起点、起手朝向和[对应半径](research/numbers.md#老鼠职业)还原队形，按房主时钟判断到期。

[DecoyGroup](../src/RatLab.Advanced/DecoyGroup.cs) 逐路探地、扫墙。假鼠跟随真鼠的[动作表情](../src/RatLab.Advanced/StandIn.cs)。假碗只复制真碗的可见网格和材质，不能拾取、钻入或挡路。[真碗与鼠的双向占用](../src/RatLab.Advanced/RatStatus.cs)解除、换碗或物权不符就撤回整组。单路碰壁或断路只撤该路。眩晕、死亡、失去身体、到期或换局时清理整组。

`StandIn.Mirrors` 在假鼠存在期间让真鼠的 `Animator` 持续更新骨骼，避免第一人称或镜头外的真鼠停留在上一次倒地姿势。同一只鼠的多组分身共享计数，最后一组结束时还原原有裁剪模式。施放时若头部仍低于任一前脚或与其等高，暂时隐藏假身网格，等头部高于两只前脚再显示。移动和到期时间照常推进。

[欺诈师的画面](../src/RatLab.Advanced/Rats/Trickster.cs)在加速期间仅为空手、有体力且正在冲刺的欺诈师追加推力。躲在有效的真碗里也能用这次加速。力竭后持续按键不重置体力恢复等待。

房规写在 `[trickster]` 的 `decoy` 与 `boost`，默认 30 和 3，分别表示假身持续 3 秒、冲刺加速 3 秒。不从 `[Skills]` 的旧键读取或迁移。

### 飞鼠的试飞课

在 `RATLAB_PRACTICE` 构建中，「爬墙与滑翔」和[俯冲拉升](../extensions/Practice/README.md#俯冲拉升)都属于 `Course.Flight`，滑翔和联机共用 [Movement](../src/RatLab.Advanced/Movement.cs) 里的同一条路径，练习房只多一个重置入口 `ResetWing`。

### 抽牌与猜碗

[塔罗师](../src/RatLab.Advanced/Rats/TarotReader.cs)活着时由 `TarotView.Target` 调用 [`Tarot.Aim` 选人](protocol.md#塔罗师抽牌)，笼内也可空手抽牌。自抽时显式指定本人身体号。房主按发送连接核对施法者，经 `RoleRuntime` 检查冷却、职业、身体和行动资格后进入 `TarotReader.OnUse` 与 [Tarot.Draw](../src/RatLab.Advanced/Tarot.cs)。普通嘲讽不会再抽一张，被抱时仍可挣扎。

**活鼠抽取和翻面。** 房主按[抽牌概率](../src/RatLab.Advanced/Settings/TarotOptions.cs)首抽。牌效无法执行时，本次剔除该牌，从剩余非愚者牌中按原权重补抽。没有搭档的恋人也补抽。无可用牌则不展示、不扣冷却。只有首抽愚者才从其余 14 张中等概率借一张假面。详见[牌率](ability-model.md#抽牌和猜碗)。

**首死翻牌。** 1.0.0 只可翻一次。1.0.1 的 `TarotReader` 实现内部接口 `IGhostCooldown`，[RoleRun](../src/RatLab.Advanced/Roles/RoleRun.cs) 为幽灵单独计时。首次真正死亡后可立即翻牌。`Tarot.LastDraw` 每次按本局天使概率尝试复活本人，未复活就结算为愚者，等本局抽牌冷却结束后可再按。复活即结束资格，第二次死亡不再开放。生前的冷却照常计时。其他职业仍在首死技能成功后由 `RoleLife.Spend` 收回资格。

- **倒吊人、教皇。** [TarotCage](../src/RatLab.Advanced/TarotCage.cs) 用原版入笼点或笼门外可站位置移动受牌鼠，倒吊人不走厨师送笼计分。教皇要求门关闭且笼内有鼠，笼外受牌鼠也能开门救人，沿用原门和开门声，不给手动救援分。
- **死神、恶魔、魔术师、星星。** 房主先核对身体和放物条件。死神调用原版死亡流程。恶魔和星星由 [TarotLanding](../src/RatLab.Advanced/TarotLanding.cs) 在真人厨师或笼外队友旁找安全落点。魔术师走 [Swap.Exchange](../src/RatLab.Advanced/Swap.cs) 交换两只合格鼠的位置。
- **活鼠抽到天使。** [TarotAngel](../src/RatLab.Advanced/TarotAngel.cs) 从开局鼠队中随机救一名仍在线的队友。本人须在控制死亡幽灵，名下已没有活鼠。遗体被借走仍能复活，临时离体和旁观者不入选。没有合格目标时补抽。
- **天使复活。** 救队友和首死自救都在幽灵所在处调用原版复活。幽灵带着东西时先放下，再核对局次、控制权和存活状态。原版生成新鼠后才移除幽灵，这段时间已有活鼠的玩家不能再次复活。
- **世界。** [TarotGoal](../src/RatLab.Advanced/TarotGoal.cs) 从已揭晓的任务中选一项，交给原版 `CheckWinConditions` 扣星并记给受牌鼠。锁定中、结算中或已有任务等候自然结算时跳过。只在本次结算中提供完成状态和署名，结束后清除临时引用。

**收件人。** 房主结算后把[翻牌结果](protocol.md#塔罗师抽牌)发给当前控制老鼠或幽灵的玩家。内鬼也收牌和受牌。厨师不收牌，仍能收到高塔触发的原版地点警报。若结算已结束对局，不再发牌面。

所有收件人拿到同一份[结果](protocol.md#塔罗师抽牌)。`Partner` 标出搭档或复活后的新鼠。天使复活时，房主优先按新鼠投递。若本机名单仍指向已退场的幽灵，`Tarot.Viewer` 只为这张天使牌查找同一玩家控制、身体号与 `Partner` 一致的新鼠。

**显示与回收。** [TarotHud](../src/RatLab.Advanced/TarotHud.cs) 按身体号查姓名，缺名每 0.2 秒重查。首死翻牌成功后可用新鼠补回本人姓名。恋人双方只看自己分给谁或收到多少点，离体通灵师按原身识别。[旁观者只看姓名和结果](game-copy.md#同一张牌给谁看)。任务书、技能预警和挑战可暂时遮住牌面，4 秒期限照走。切语言重建文字，牌面到期、身体失效或新结果到来时清理缓存。

**赌徒进厨房。** [Gambler.OnUse](../src/RatLab.Advanced/Chefs/Gambler.cs) 在松键放圈时记录厨师位置。圈灭时 `OnTick` 调用 [Gamble.Start](../src/RatLab.Advanced/Gamble.cs)，按原圆心复核距离、遮挡、读条和持物，从仍在圈内的合格鼠中等概率抽一只。[BowlStage](../src/RatLab.Advanced/BowlStage.cs) 搭建带碰撞的小厨房，[BowlProps.Build](../src/RatLab.Advanced/BowlProps.Scene.cs) 用原版联网预制体生成三只独立的碗。备妥后让目标鼠在餐厅松口，再核对双方身体。进入准备阶段时开始完整冷却，默认 30 秒。

**1.0.1 的预览和中断。** 仅预览不计冷却。落圈后未能进入准备阶段或被打断，`Gambler.Miss` 在收圈时将 `Wait` 设为 `Cooldown / MissDivisor`。圈还亮着时拿起物品或抓鼠，即使同帧放下也算中断。[AimFx](../src/RatLab.Advanced/AimFx.cs) 保留各端地圈，按 `Gamble.CanDraw` 和本机读条状态检查当前受控鼠。仅有可能入选的鼠显示感叹号并触发警示音。出圈或失去资格时隐藏图标，同一圈再进入时复用图标，不重播声音。

**入场与操作。** [GambleView](../src/RatLab.Advanced/GambleView.cs) 只接收本人的[阶段通知](protocol.md#赌徒猜碗)。双方各自在拥有端记下返回位置和视角，移动自己的原身体。房主确认鼠已到位，再让它进入指定碗。双方就绪后才开始揭碗倒计时，默认 6 秒。厨师走近揭碗。若揭开遮挡时鼠还按着方向，`GambleView` 会等原版 `GetMove()` 回到零再放行移动。等待期间可转头说话，计时照常。已经松开的鼠可以直接移动，厨师会看见碗动。双方保留原版语音，期间不能用职业技能。旁观者继续在餐厅活动。

**揭碗和抓鼠分别判定。** [GambleRules](../src/RatLab.Advanced/Rules/GambleRules.cs) 管理时限和阶段。[BowlProps](../src/RatLab.Advanced/BowlProps.cs) 核实厨师实际拾取的碗。揭对后自动放下。从放下时起，厨师有 2 秒再按交互键抓鼠。房主确认双向抓持才算抓住。收场时撤去临时碗和厨房，厨师带着已抓住的鼠回场，未被抓的鼠回到自己的出发点。

翻牌和猜碗通知均不随周期帧补发。[LocalView.ResetCards](../src/RatLab.Advanced/LocalView.cs) 在离局、替换旧局或本局个人帧失效时清理本地显示和入场记录。退出会话时 [Session.EndMatch](../src/RatLab.Advanced/Network/Session.cs) 先撤销旧局身份，再做本地复位。房主在 `Gambler.OnTick` 推进猜碗或处理取消，`Gambler.OnEnd` 收尾。单人练习用 [BowlRound](../extensions/Practice/BowlRound.cs) 管理两个本地视角，沿用正式的入碗、判定和回场流程。

### 传送的烟和声音

[WarpFx](../src/RatLab.Advanced/WarpFx.cs) 复用原版烟雾和 `SmokePuff` 空间音效。换位或塔罗移动成功后，房主在起点和落点各放一团烟。客机只按 `MoveToCageClientRpc` 收到的落点播放。普通送笼和倒吊人入笼用同一落点，客机无法区分，距笼心不超过 0.1 米时一律略过。

本人进出小房间时，烟由传送在本人的电脑上播放。旁人那里没有这次传送，由[暂离牌](../src/RatLab.Advanced/AwaySign.cs)立起和收走时各补一团，放大到约一人大小。

守望者折返、牧羊人报点传送和挑战进出由身体拥有端确认到达后在本机播放。1.0.1 的[报点传送](protocol.md#报点传送)还由房主确认落地后通知其他人播放。猜碗只在餐厅一侧播放，厨房内不出烟、不发声。起终点重合时不播。按原音效的最小衰减距离，同一帧相距不足 1 米的两个不同位置保留两团烟，只响一声。

### 枪手决斗

- **开局配枪。** 流派锁定、身份帧下发后，[Gunslinger.OnStart](../src/RatLab.Advanced/Chefs/Gunslinger.cs) 只尝试一次。仅取无人持有的原枪，不占召回冷却。沿用餐厅原枪和原版拾取，保留已装弹。餐厅内持枪对准散落子弹按使用键装弹，走原版交互。
- **瞄准选人。** [DuelAim](../src/RatLab.Advanced/DuelAim.cs) 判定准星够得着谁，粗细、时长和排序集中在 [BeamRules](../src/RatLab.Advanced/Rules/BeamRules.cs)。先查准星正中，正中没有鼠才从[沾到瞄准范围的鼠](design.md#枪手和放逐者怎么选人)里挑一只，每只都再过一次实际射线遮挡检查。房主复核和决斗弹用同一套几何，只是粗细不同，也只认原来那一只。[DuelMark](../src/RatLab.Advanced/DuelMark.cs) 管枪口的瞄准线、鼠身上的圈和声音，只在枪手本机播放，不联网。按住预览和松开都走 `TrySelect`，预览再用 `ExileAim.Seen` 判断是否显示圈。线和圈在镜头、枪口就位后绘制。
- **命中与遮挡。** `DuelAim` 和 `RatStatus.ClearPath` 用 [HitQuery.Cast](../src/RatLab.Advanced/HitQuery.cs) 查询。命中数组满时扩容重查，避免漏掉目标或近处的墙。选人和复核遮挡各用一份数组。
- **空手召回。** [Gunslinger.RecallGun](../src/RatLab.Advanced/Chefs/Gunslinger.cs) 单独检查召回条件，复用 [DuelSupply.Grant](../src/RatLab.Advanced/DuelSupply.cs) 取回唯一的原枪。1.0.0 只能召回无主枪。1.0.1 主动召回时还可让持枪的幽灵先松手。活鼠持枪时本机提示等对方放下，仍交房主复核。确认原版拾取成功且局次未变后，通知全员在枪的原位和厨师手边放烟，记录 `Gunslinger.RecallUntil`。只有枪手本人收到非零 [GunRecallUntil](protocol.md#枪手召回)。[GunslingerView](../src/RatLab.Advanced/Chefs/Gunslinger.cs) 按当前持物切换到对应冷却。原有决斗冷却不变。
- **开场与隔离。** [Duel](../src/RatLab.Advanced/Duel.cs) 核对手持原枪和[双方状态](../src/RatLab.Advanced/DuelGuard.cs)后，锁定双方，仅向目标鼠发送[预警](protocol.md#cast)。0.25 秒后再核对一次。这时场地可用、鼠在出发点松了口，才进入 `Active`、开始主技能冷却。房主给所有人写同一份[对决状态](protocol.md#枪手决斗)。[各端](../src/RatLab.Advanced/DuelView.cs)搭建[场地](../src/RatLab.Advanced/DuelStage.cs)、在两人原位立起不带交互和碰撞的[暂离牌](../src/RatLab.Advanced/AwaySign.cs)，各自只移动本人控制的原身体。[DuelStageRoom](../src/RatLab.Advanced/DuelStageRoom.cs) 在中央放置原版备餐长桌，桌底留出 35 厘米供鼠穿行。两侧各有一个木桶和一组叠箱。[Movement.RunDuel](../src/RatLab.Advanced/Movement.cs) 在鼠的操控端保持每秒 3.0 米的水平目标速度，仍用原版跳跃、重力与碰撞。两名参与者暂时不能用职业技能或参与换位，餐厅继续判定胜负。
- **射击与回程。** [DuelGun](../src/RatLab.Advanced/DuelGun.cs) 沿用原枪按键。客机枪手[按下即有声光反馈](protocol.md#duelrequest)，不预扣子弹。房主复核枪编号、该场截止时间和开火前弹量，先判命中再判空膛。命中就进 [`Hit`](protocol.md#duelstate)，只发一次奖励并将剩余决斗冷却减半。`Movement.Paused` 让双方停步，原枪继续受保护。0.3 秒后转 `Won`，双方回场。打空、超时或取消直接回场，只有打空或超时才掉枪、眩晕。结果迟到、断线或对局结束时，拥有端也能清场，不移动复活或换局后的新身体。

### 放逐者的单鼠挑战

[Exile](../src/RatLab.Advanced/Exile.cs) 复用枪手的视点和射线校验。房主核对厨师空手，按 [ExileAim](../src/RatLab.Advanced/ExileAim.cs) 算出光圈的落点，圈亮着时每个物理帧找沾到圈的合格真人鼠。被带走的鼠完成原地放物后，记录身体、起点、种子和截止时间。光圈的灯、描边和感叹号在 [AimFx](../src/RatLab.Advanced/AimFx.cs)。只由被放逐的鼠在本机操作挑战，餐厅内由[暂离牌](../src/RatLab.Advanced/AwaySign.cs)标出原位。方向挑战用 [OrdersInput](../src/RatLab.Advanced/OrdersInput.cs) 读原版 `Move`，设备、语言或有效绑定变更时一起刷新方向判定和键名。房主按[放逐报告](protocol.md#exilestate)核对控制权、挑战时间和累计失误。默认限时 30 秒，每次失误扣 20 个百分点饱食度，最多按三次结算。方向挑战超时再计一次，跳缝只按实际碰绳次数计算。

放逐结算后，房主复核局号、原厨师和原鼠的控制权，再向原厨师单发一次 [Cast](protocol.md#cast)。确认通关发 `ExileReturned`，只提示回场。失败或已确认入场的有效挑战超时发 `ExileFailed`，另标出起手时记录的回场点。此时 [Exiler.HalveWait](../src/RatLab.Advanced/Chefs/Exiler.cs) 只将原场剩余冷却减半，原始总时长不变。取消和失去控制权均不发。两种结果都由 [FieldEffects.Play](../src/RatLab.Advanced/FieldEffects.cs) 交给 [NativeHud.ExileReturned](../src/RatLab.Advanced/DuelHud.cs)，按局次、身体和结算时刻去重，最多显示 3 秒。标记不跟踪鼠，回场不额外眩晕。

### 幽影的可见度

游侠组的幽影默认开启，启用后单鼠可抽、每局最多一只。开局无人抽到幽影时，[百变鼠](../src/RatLab.Advanced/Rules/RotationDeck.cs)才可借用已启用的幽影。

[Jobs](../src/RatLab.Advanced/Jobs.cs) 在职业局全员帧里填入 `WispActorPlusOne`，数值为当前身体编号加一，0 表示无人。[Wisp](../src/RatLab.Advanced/Rats/Wisp.cs) 只算一个显形程度，再由 [WispRules](../src/RatLab.Advanced/Rules/WispRules.cs) 换成可见度。显形程度取两者中较大的：`(同步的三维速度 ÷ 冲刺速度)²`，以及长按互动的 `0.3 + 0.7 × 进度`。可见度是 `(√站定 + (1 − √站定) × 显形程度)²`，站定可见度默认 10%，停稳 1.5 秒后减半。走路和冲刺速度都由原版的推力和阻力算出，不另写数值。

[QuietStep](../src/RatLab.Advanced/QuietStep.cs) 在原版读完冲刺键后读厨师的 `Prone` 键，切换静步。[Movement](../src/RatLab.Advanced/Movement.cs) 随后扣掉一半走路推力。脚步声由各端自己播放，所以各端按同步的速度判断是否静音，不另发消息。

本人提示、第三人称、队友和厨师都用同一套判定。[WispVisual](../src/RatLab.Advanced/WispVisual.cs) 只处理鼠身与帽子，完全隐去时停止绘制。第一人称沿用原版隐藏，保留本人可见度提示。叼物、碰撞、机关和探测照旧。被抱、入笼、眩晕、死亡、被套身、进入容器、管道、决斗或放逐时暂停淡化。切换视角、换身体、身份失效或离场时还原显示。

### 换位和伪装前的持物检查

[魔术师换位](../src/RatLab.Advanced/Swap.cs)和[傀儡师用鼠替身](../src/RatLab.Advanced/Puppet.cs)共用 [RatStatus](../src/RatLab.Advanced/RatStatus.cs) 的持物检查。挑选候选时只读。确定目标并通过各自的起手检查后，房主用 `DropForMove` 核对所有要移动的鼠，再调用原版放下物品。魔术师检查双方，傀儡师空手发动，只对被选中的队友放物。两种技能都可以选中符合条件的内鬼。若要放下的是披在身上的物品，先由 `Puppet.Uncover` 解除伪装，再核对原物已松开、物权已交还房主。

物品留在出发点，落点不再检查物品握点。正常走路、主动钻洞和[牧羊人报点传送](#牧羊人和内鬼)都不经过放物流程。

### 被抱时的挣扎与挣脱

[Jobs.TugFree](../src/RatLab.Advanced/Jobs.cs)在职业局处理被抱鼠的原生嘲讽。普通鼠和内鬼也能挣扎。先核对真实持有关系、在线玩家、当前身体和清醒状态。魔术师登记了 `AllowWhile = Held`，按键先试换位，成功时同一按键不再计入挣扎。百变鼠按当前招式处理。没换成时才进入[本次抓持的计数](../src/RatLab.Advanced/Rules/Struggle.cs)。

- 两次有效按键发力一次。第二键须通过 [Tug.Try](../src/RatLab.Advanced/Tug.cs) 的 0.2 秒间隔检查。太早就保留首键。房主随机决定方向，只给当前厨师发 [Tug 事件](protocol.md#被抱挣扎)。厨师在原版物理步受到弹性侧拽与水平转向，能自行修正。松手后解除绑定。
- 格斗家技能就绪且厨师没有挣脱免疫时，才跨组累计。新预设默认同次抱持中按 8 次有效嘲讽键（键盘默认 F），共拉扯 4 次。未通过发力间隔的第二键不计数。末次发力后尝试 [Capture.TryEscape](api.md#抓取与挣脱)。确认已脱手才让厨师眩晕、给鼠保护，并开始挣脱的冷却。爆发另有一份冷却。冷却或免疫中仍有普通拉扯。重抓、换人、换招、换身份、断线或换局都不能继承旧进度。
- [NativeHud](../src/RatLab.Advanced/NativeHud.cs) 在原版嘲讽行显示可用动作，换位优先。1.0.1 用空闲的中央 `GameScreen.StatusBar` 显示进度和剩余按键数。普通挣扎按两次一组，格斗家能挣脱时按本局总次数累计，原版读条占用时改看左下提示。冷却或免疫期按下的第一键只补普通拉扯，不计入挣脱。

### 送笼与饥饿

[房主](../src/RatLab.Advanced/CageHunger.cs) 按玩家累计本条命的送笼次数，当前关押绑定身体。`DropRatAndTeleportServerRpc` 核对抓持、笼位和松手后，新一次送笼最多等 2 秒确认入笼，依次升至 2、4、6 倍。已计次的鼠被抱起时暂按原速消耗。关门时反复抓放、手部旧坐标短暂落在门外或回笼同步延迟，都不重复计次。正常逃脱须门开、已松手且鼠在笼外。换位等其他传送另行撤销当前关押或待确认状态。

`RatController.Update` 只在原版自然扣减处乘倍率。找不到唯一扣减点时保留原速。内鬼照常加耗，通灵师离体时检查原身。离笼、救醒、主动归位和生前借尸保留次数。法阵复活、天使复活或借尸还魂成功后清除本人记录，下次送笼从 2 倍算。换局清空。本人帧的 `CageMultiplier` 驱动左下提示。

### 追猎者的计时与循迹

[Hunt](../src/RatLab.Advanced/Hunt.cs) 在房主端保存追猎的厨师身体和截止时间，默认持续 20 秒。发动前只在写追猎者职业帧时填入 `HuntTier` 供预览，界面不再逐帧查笼。发动时房主重新点数，追猎中实时更新，最多按 3 只计算。只有起手已关押至少两只才缩短本次冷却，最多减 25%。看印时长、循迹加速度、静音和加耗随关押数变化，详见[档位与公式](protocol.md#追猎加成)。

房主按自然饱食消耗给笼外鼠追加费用。[Movement](../src/RatLab.Advanced/Movement.cs) 在鼠的拥有端按本步实际冲刺支出补扣体力。追猎默认每只笼鼠加 15%，伤势另加 15%，两项相加。免耗、回复和技能固定费用不追加。三只及以上时[追猎静音](../src/RatLab.Advanced/HuntSound.cs)，可见性不变。

[TrailView](../src/RatLab.Advanced/TrailView.cs)在厨师本机根据同步到的鼠身体记录地面脚印。只在追猎期间画出近处、无遮挡的脚印。空手沿脚印跑，满足方向、距离、遮挡和地面连续性检查后，[ChefMovement](../src/RatLab.Advanced/ChefMovement.cs)按[关押档位](../src/RatLab.Advanced/Rules/HuntRules.cs)提高加速度。平视时滑出画面下沿的近印仍可循迹。抱鼠加速另算。

[TrailView](../src/RatLab.Advanced/TrailView.cs)只从本帧实际画出的脚印里选分析目标。厨师须空手落地，视野无遮挡，脚下到印迹之间地面连续。[AnalysisScore](../src/RatLab.Advanced/Rules/TrailRules.cs)优先选 2.6 米内离准星落点不超过 0.4 米的脚印，其次选 1.4 米内最近的印。同分保留较新的印。

[LocalView.CanInspectTrail](../src/RatLab.Advanced/LocalView.cs)遇到正在进行的交互或 `Use` 候选时让原版先处理。[CloakGuard](../src/RatLab.Advanced/CloakGuard.cs)在 `PerformInteractions` 前缀中先补搬笼和鼠夹交互，再由 `Hunt.Interact` 读取原版交互键。只接受此前已经显示的分析提示。`Hunt.Draw` 在本帧或下一帧复核同一次追猎、同一[留印身体和控制者](../src/RatLab.Advanced/HuntSource.cs)，成功才消费机会，不把按键转给另一只鼠。按[本局报点间隔，默认第 0、3、6 秒](../src/RatLab.Advanced/Rules/TrailRules.cs)各取一次当时的位置，标记时长单独设置，默认 1.5 秒。临时不可探测跳过当次，换身、失控、被抱、入笼或过期停止。追猎仍只同步 `HuntUntil` 和 `HuntTier`，不外发脚印、候选或报点。

### 鼠夹与受伤

职业局开启 `[Match] Traps` 后，[TrapSnare](../src/RatLab.Advanced/TrapSnare.cs) 用原版夹口查询触发与复位。手持物和能补饱食的食物不压夹。鼠和散落杂物同时压住时，优先命中当前受控的鼠。原件留在触发处。[触发标记与伤势](protocol.md#鼠夹与其他事件)分别发送，误触有标记，其他眩晕不加鼠夹标记。

[TrapSnare](../src/RatLab.Advanced/TrapSnare.cs) 按当前鼠身和实际眩晕记录伤势。离体原身和鼠替身不登记新伤。电击、跌落等眩晕也会致伤，只有原地夹实际夹到清醒鼠才登记扣留。房主在 2 秒内确认原夹已触发和身体已眩晕。[CaughtTrap](../src/RatLab.Advanced/CaughtTrap.cs) 将这只鼠与这把夹子配对，期间不能拾取或复位原夹。

**自然醒后仍夹住。** 首次醒来计时 30 秒。本人按[四个方向提示](../src/RatLab.Advanced/BreakFree.cs)依次答对可提前挣脱。再次眩晕不延时。队友可在昏迷或醒后按住主交互键 4 秒拆夹，跨自然醒继续读条。未被夹的昏迷鼠沿用 1 秒叫醒。厨师抱走鼠也会解除扣留。这些操作均保留伤势。队友拆夹读条到 40% 时有一次独立的时机判定。失手让伤鼠痛叫，保留拆夹进度。

**治疗进度跟随伤鼠。** 脱夹清醒后，[空手站稳自行包扎](../src/RatLab.Advanced/SelfCare.cs)需 8 秒，空手队友治疗需 4 秒。房主存已治比例，松手、改由他人接手或再次眩晕均不清零。达到 40% 后，[治疗判定](../src/RatLab.Advanced/CareCheck.cs)按有效治疗时间推进，失手只让伤鼠痛叫一次。拆夹的判定和进度不带到治疗。普通叫醒不出题。治好、死亡、原身体失效或换局时清理。走路无法治伤。

厨师空手或抱鼠都能按放置键复位。抱鼠时，原版射线扫到已触发的空夹先记下当帧目标，等原版选完操作后，[交互前缀](../src/RatLab.Advanced/CloakGuard.cs) 才补入原夹的 `Placeable`。放鼠仍用使用键，送笼等操作优先。房主复核当前厨师、持物与抱持关系、显形、距离、视线和夹口占用。成功只让原夹重新上弦，不放鼠、不移动机关、不消除伤势。

[TrapPreview](../src/RatLab.Advanced/TrapPreview.cs) 在原版可放位置绘制半透明鼠夹模型，触发后标出原位。预览没有碰撞体，鼠身上不挂模型。[TrapView](../src/RatLab.Advanced/TrapView.cs) 在各端跟踪同一具受伤鼠身体。清醒且在笼外地面连续走动 0.4 秒后，于鼠当前位置播放原版 `FallDamageSound` 短痛叫。间隔至少 2 秒，停步后不再触发。房主用同一时间戳补发伤势事件，只续期，不重置叫声间隔。`Frame.TrapMeters` 仅区分关闭（−1）、无伤（0）和受伤（12）。治疗进度和扣留由 `Cast` 更新。

**地夹来源**。[TrapSource](../src/RatLab.Advanced/TrapPreview.cs) 把地夹原有的一次报警改用带临时编号的原版 RPC。叹号启动时清除该编号，只在本机真人厨师的原版叹号下写「鼠夹响了」。鼠和杂物触发的提示相同。橙圈仍由原有夹口事件生成，两种显示各自生效。

**联机开笼。** `[Match] CageCheck` 在 **本局 → 笼子**，默认开启。职业局全员上报同版 API 和 Advanced 时按预设启用，独立于任务异化和鼠夹开关。[CageCheck](../src/RatLab.Advanced/CageCheck.cs) 读取原生笼门读条，失手按笼位报警，不改开锁进度或救援分。开笼和拆夹、治疗共用[按键选择](../src/RatLab.Advanced/TimingCheck.cs)与[计时规则](../src/RatLab.Advanced/Rules/TimingWindow.cs)。出题前 350 毫秒内，操作端在本机镜头位置播放一次原版感叹号提示音 `AlertSound`，无需网络消息。

**练习与联机共用地夹和治疗。** `Course.Traps` 以 [T 键换人](../extensions/Practice/TrapDrills.cs)对照厨师、受伤鼠和队友。联机按实际拥有者分派[自救题与治疗请求](protocol.md#鼠夹与其他事件)。

**单人练习的[笼门装夹](../extensions/Practice/README.md#笼门装夹)。** 仅 `RATLAB_PRACTICE` 下的 `Course.LockTrap` 使用 [LockTrapAnchor](../extensions/Practice/LockTrapAnchor.cs) 计算门锁上方的安装位置。预览与放置共用准星射线，3 米内须命中门且没有墙或笼身遮挡。厨师手持本课的原版鼠夹、笼门关好且无人开锁时才能装夹。[LockTrap](../extensions/Practice/LockTrap.cs)在放手后关闭这只夹子的地面检测和拾取。鼠可以操作门时，读条前还能用放置键拆夹。

拆夹和直接开锁共用原夹的触发逻辑。拆夹时没有中夹目标，门仍关闭。开锁进度达到 `TripPoint`（25%）时，夹子击晕开锁鼠，读条清零。除在 `LateUpdate` 后检查，还在原版开门结算前复核，防止一帧内读满跳过触发。按 T 换人或离课时，[TrapDrills](../extensions/Practice/TrapDrills.cs)先停止这只鼠的开锁交互。离课时恢复原夹组件，归还借用的夹子或移除临时生成的夹子。联机房规和协议不变。

### 毒饵警报

**下药与拿取分开。** 「本局」中的「快速下药」与「毒饵警报」相邻，两个开关独立，默认都开。仅当房主启用职业对抗、勾选 `[Match] FastPoison` 且全员上报同版 API 和 Advanced 时，开局才写入 [标志 32](protocol.md#快速下药)。`Plugin.FastPoison` 从当前职业会话的 `Session.Features` 读取该位。

启用后，[PoisonGuard](../src/RatLab.Advanced/PoisonGuard.cs) 沿用原版左键长按，读条缩短为 0.8 秒。空瓶撤下下药提示，房主在计时完成后复核原瓶、厨师及食物。每次有效操作只由原版消耗一剂。关闭、缺报或纯任务局均沿用原版 3 秒和原提示。练习房仅在下药专项启用短读条。

[毒饵警报](../src/RatLab.Advanced/PoisonAlarm.cs)由房主按 `[Match] PoisonAlarm` 单独启用。原版拾取完成后，房主核对食物已下药、当前鼠能自由行动、双方持物关系和物品归属一致，再按这份食物去重。每份每局只报一次。仅真人厨师收到 `PoisonAlarm`，在本机显示拾取点并播放原版警报。提示不跟随鼠移动，拿取不会替代进食或提前触发中毒。

### 任务异化与扩展任务池

[HostOptions](../src/RatLab.Advanced/Settings/HostOptions.cs)只绑定联机房规。「任务」先列扩展任务池，再列随机任务点、随机复活法阵、随机电话号码和任务锁定。原 `Tasks` 配置和[快照路径](protocol.md#大厅同步)保留。八项旧试验设置不参与开局，无须删除原配置。原版 18 项任务沿用游戏的操作和判定，电话可按本局号码判定。

**正式项目与试验的边界。** [联机 Advanced](../src/RatLab.Advanced/RatLab.Advanced.csproj) 排除 `Trials/**/*.cs`、`Text/pour.tsv`、电脑改题及题库、推瓶重量。[单人练习](../extensions/Practice/RatLab.Practice.csproj)和[离线组合测试](../eng/smoke.ps1)定义 `RATLAB_TRIALS`，包含[隔离试验](hooks.md#隔离试验的接入记录)。[测试房](../extensions/TestRoom/RatLab.TestRoom.csproj)与单人练习共用 `RATLAB_PRACTICE`，不启用旧试验。正式任务保留双炉、回头点灯和任务锁对原版机关的处理。

**推瓶只在单人练习出题。** [练习推瓶](../extensions/Practice/BottleCheck.cs)保留自己的判定。联机沿用原版推瓶，不发送判定消息。

**电话与号码纸。** `[Match] RandomPhone` 默认开。房主只在任务异化开启、全员上报同版 API 和 Advanced、餐厅目标仍生效时尝试启用。[PhoneDial](../src/RatLab.Advanced/PhoneDial.cs) 管理局次、原号和本局号码。[PhoneNumber](../src/RatLab.Advanced/Rules/PhoneNumber.cs) 用 `Session.Epoch` 重排原号数字，[PhoneClue](../src/RatLab.Advanced/PhoneClue.cs) 在原便签上替换印刷面，核对十个字形能完整显示在一行后才改电话的 `WantedNumber`。房主准备失败会在首帧前清除电话标志。客机可在后续帧补齐。摆位的撤销和重做只改变电话、纸张的位置，离局才复原号码和纸面。详见[协议](protocol.md#随机电话号码)。

**[地点与线索](design.md#任务提示)。** [Restaurant.Hints](../src/RatLab.Advanced/Restaurant.Hints.cs) 按已揭晓的原版任务和本局摆位取目的地。安眠药、录像带或便利贴需要绕路找时，只在 Tab 补起点。[TaskBook](../src/RatLab.Advanced/TaskBook.cs) 按双炉和两件同窝的进度提示下一间房，按烧纸的纸源和点灯的阶段补材料起点。只有储藏室真炉搬入扩建后，双炉任务和[警报](../src/RatLab.Advanced/ServiceAlerts.cs)才用新房名。

**[任务描边](design.md#任务描边)（1.0.1）。** [TaskOutline](../src/RatLab.Advanced/TaskOutline.cs) 在本机抄下 `GetCurrentGoals()` 的已揭晓清单。[TaskMaterials](../src/RatLab.Advanced/TaskMaterials.cs) 给原版机关补齐线索和所需物件，[TaskStep](../src/RatLab.Advanced/TaskStep.cs) 为扩展任务收集所有仍可操作的物件。侦察员另选最近的一处。绘制前再核对当前身体和镜头，不改任务进度，也不发联机消息。

**重排后的任务地点。** [任务摆位](../src/RatLab.Advanced/Restaurant.cs)和 [RoomHints](../extensions/RatLab.Rooms/RoomHints.cs) 共用 [`AlternateStation`](#跟随原餐厅的布局)。铃铛按抽到的候选点决定是否搬动，割袋和抽纸按原件实际位置显示房名。

**单人练习的戒指。** 在 `RATLAB_PRACTICE` 构建中，只有[叼戒指回窝](../extensions/Practice/README.md#叼戒指回窝)会换到两个新点。[TrainingRules.RingSite](../extensions/Practice/TrainingRules.cs)同时为戒指盒和任务地点指定吧台 10 号或厨房 7 号。普通巡览与联机仍查 [Seating](../src/RatLab.Advanced/Rules/Seating.cs) 的原表。拿过的戒指不再跟盒子移动，因此[进出课程、重练和换点](../extensions/Practice/Room.cs)都重新加载餐厅。[RingRun](../extensions/Practice/RingRun.cs)通过 [PracticeGoals](../extensions/Practice/PracticeGoals.cs) 只放入原版 `StealRing` 一张任务卡，保留初始星数和原版管道抽签。[练习隔离](../extensions/Practice/Isolation.cs)在本课就绪且任务未完成时放行原版 `CheckWinConditions`，由游戏扣星、计分和划掉任务卡。

[ServiceTask](../src/RatLab.Advanced/ServiceTask.cs) 在各端登记双炉（1001）、双厕（1002）、[偷走戒指和预订牌](../src/RatLab.Advanced/ServiceHeist.cs)（1007）、回头点灯（1008）、[抽纸](../src/RatLab.Advanced/PaperTask.cs)（1009）、[割面粉袋](../src/RatLab.Advanced/FlourTask.cs)（1010）和[烧厕纸团](../src/RatLab.Advanced/NapkinTask.cs)（1011）。七项默认勾选。房主在原版抽签后保留录像带、安眠药和保险箱槽位，再用可用候选替换其余任务，不增加星数或备用位。原版每次揭晓前两项未完成任务，只有已揭晓且未锁定的任务参与结算。

**任务量与桌烛。** [TaskAmounts](../src/RatLab.Advanced/Rules/TaskAmounts.cs)按本局堵厕难度推算割袋、烧纸和点灯的目标，见[进度编码](protocol.md#扩展任务进度)。回头点灯只换主线，须留备用位，与原版熄灭蜡烛和烧厕纸团互斥。[Relight.TryPrepare](../src/RatLab.Advanced/Relight.cs) 要求有鼠可用的打火机，且可用桌烛足数、开局全亮。鼠空手熄灭任意够数的桌烛，再叼打火机点回这几支。房主记录最后点燃者，若结算时已离场或换身，保留团队结果，不把个人分转给新身体。原版同步火焰，客机等亮灭状态与进度一致才开放操作和侦察点。

**割面粉袋（1.0.1）。** [FlourTask.Required](../src/RatLab.Advanced/FlourTask.cs) 取实际难度的堵厕数量与可用袋数中的较小值。[TaskBook](../src/RatLab.Advanced/TaskBook.cs) 按未割袋子所在房间更新短清单和任务书。两边都有就列出两间，只剩一边就指向那间房，货架搬走后用新房名。

[ServiceGoals](../src/RatLab.Advanced/ServiceGoals.cs)核对两台原版微波炉同时关门运转。[OvenPair](../src/RatLab.Advanced/BonusOvens.cs) 以原件根名 `Microwave` 和 `Microwave (1)` 区分厨房和储藏室的炉子，搬房后仍可识别各自身份。[ToiletPair](../src/RatLab.Advanced/ToiletPair.cs)核对男厕和女厕各有 4 团由鼠松手的有效厕纸团。[ToiletSupply](../src/RatLab.Advanced/ToiletSupply.cs)在餐厅由房主补足初始缺口，揭晓后按未交付数减全场存量补足差额，不累计本局损失。拿走或暂时隐藏的联网纸仍算存量。落点不足时稍后重试，已有厕纸团仍可交付。任务书、原版短清单、地点和完成提示由 [TaskBook](../src/RatLab.Advanced/TaskBook.cs)适配，左下角不另设任务进度条。

**抽纸与补给。** [PaperTask](../src/RatLab.Advanced/PaperTask.cs)按房主同步的开关允许取纸。未抽到任务也能取纸，只有已揭晓且未完成时才计数、报警并提供侦察点和破坏目标。`ToiletSupply.Dispense` 优先在纸架出口生成原版厕纸团，出口被挡时尝试卫生间内的备用位置。额外出纸最多同时在场 4 团，可叼走堵厕或烧厕纸团。`ToiletSupply.Reset` 在原场景重开时只撤回自己生成、房主持有物权且无人拿着的厕纸团。换场由原版清理。

### 扩建房的微波炉

[NativeRoomComposer](../extensions/RatLab.Rooms/NativeRoomComposer.cs) 按 [SkipAnnexCopy](../extensions/RatLab.Rooms/NativeShortcutRoute.cs) 跳过微波炉、电脑及相关部件的副本，保留承重箱和书桌。厨房真机不动。房主抽取[基础摆位](../src/RatLab.Advanced/Rules/Seating.cs)后，若随机任务点、设备换位均开启且实际扩建为 1、3、4、6 号，再单独抽签决定是否把储藏室真机移到新增房的箱堆上。两处各占一半，不要求抽到双炉任务。

房主抽签可能早于箱堆就绪。[Restaurant](../src/RatLab.Advanced/Restaurant.cs) 先应用基础方案。只有 [NativeOvenMove](../extensions/RatLab.Rooms/NativeOvenMove.cs) 核对承重面和原件，交由 Advanced 搬好炉体、插头和插座后，才在 `Layout` 置 [`0x1000`](protocol.md#餐厅摆位与微波炉)。后续只补炉位，不重摆保险箱，也不移动已拿起的戒指。

[RestaurantMap.Bind](../src/RatLab.Advanced/RestaurantMap.cs) 在原布局实例上订阅 `Restoring`，只有等箱堆时才额外订阅 `AnnexReady`。客机先收到带搬炉标志的方案，或收到基础方案后才补到这个标志，都能登记等待。重复帧不增加订阅。房主只在开局应用自己的摆位，不用本机回显的基础方案撤销等待。搬动成功或客机收到取消搬炉的新方案时撤下 `AnnexReady`，撤销摆位时 `Clear` 释放余下订阅。两种到达顺序见[练习检查](../extensions/Practice/OvenOrderChecks.cs)。

### 牧羊人和内鬼

**同一时间一名内鬼。** [Shepherd](../src/RatLab.Advanced/Shepherd.cs) 复核双方控制权、双向抱持关系和其他能自由行动的笼外鼠。1.0.1 另查当前内鬼是否已死亡或掉线。首次策反或换人成功都保留原版抱持关系，厨师按使用键放下新内鬼后，鼠才能自由报点。策反和换人都不补饱食度。

**保留原职业。** [Jobs.Assigned](../src/RatLab.Advanced/Jobs.cs) 优先返回现任内鬼身份，原分配保留。被策反时收起已开启的储备技能，保留剩余储备和各技能的冷却记录。换人后前内鬼恢复原职业，普通鼠仍是普通鼠。百变鼠保留牌组和原换招时刻，担任内鬼期间不换招。若归队时已到期，下次更新再换招。

**内鬼的任务界面（1.0.1）。** [LocalView.IsMole](../src/RatLab.Advanced/LocalView.cs) 按本局内鬼的玩家编号判断，死亡换成幽灵或个人帧暂时中断时仍生效。[DrawMoleMap](../src/RatLab.Advanced/MoleMap.cs) 收起短清单、任务卡和星数，近身操作行也隐藏任务计数。[MoleHighlights](../src/RatLab.Advanced/MoleHighlights.cs) 从本机嗅觉列表移除任务物件，保留鼠身与帽子的描边。地图、公共消息和任务交互保留。换人时前任恢复显示。

**死亡与复活（1.0.1）。** 房主确认内鬼死亡或掉线后，旧传送机会关闭，牧羊人可再策反。报点冷却随内鬼席位继续倒数。联机时按连接名单判定掉线。暂时没有身体、离体或只看到幽灵均不放行。先复活仍是内鬼，先换人再复活则按原职业归队。具体字段见[重新策反](protocol.md#重新策反)。

[MoleVision](../src/RatLab.Advanced/MoleVision.cs) 结合玩家上报的[相机参数](protocol.md#moleview)及房主同步到的身体位置，逐鼠核对视野和遮挡。1.0.1 没有可见的自由鼠时取内鬼此刻的位置。房主每次报点只启动一次冷却、扣一次饱食度。每个位置各产生一条给厨师的 `Echo` 和一条给内鬼的 [MoleMark](../src/RatLab.Advanced/MoleMarks.cs)，坐标和截止时间相同。只有内鬼端区分报出了自己还是其他鼠。

[ShepherdJump](../src/RatLab.Advanced/ShepherdJump.cs) 保存本轮报出的身体编号与当时坐标，用牧羊人个人帧的 `BoostUntil` 表示传送截止时间。平时内鬼在视野内才有描边，机会有效时还可隔墙显示未藏身的内鬼。每次请求按厨师当下位置与各报点的三维距离排序，等距按身体编号。目标鼠后来移动或换身都不改点。已报点的内鬼可以移动、持物或进食。

[ShepherdLanding](../src/RatLab.Advanced/ShepherdLanding.cs) 以厨师脚下的地面高度为准，在报点周围分两圈各试 12 个位置。首圈半径为 2.25 米和抓取距离加 0.25 米中的较大值，第二圈再加 0.5 米。核对地面支撑、站立净空及落点到报点的遮挡，避开其他玩家、传送管和危险区。此处不合适就继续查下一处报点。全部受阻时保留原截止时间。传送成功后厨师面向报点。持枪或拿着其他物品时，先同步厨师身体和双臂，再用 `HardSetPosition` 把仍在手中的原物对齐到新握点。内鬼和它叼着的物品不动。1.0.1 落地回执只用于同步烟雾和音效，见[报点传送](protocol.md#报点传送)。

[ChefMovement](../src/RatLab.Advanced/ChefMovement.cs) 从本人的现有标记读取位置和截止时间。牧羊人空手朝任一有效位置前进时，水平加速度默认提升 25%。不更新鼠的坐标，不叠加多个方向的收益。

内鬼照常消耗饱食度，能被抓、送笼和饿死。1.0.1 进食沿用原版，不改报点计时。报点生效时由 [MoleRole](../src/RatLab.Advanced/Rats/MoleRole.cs) 向全员发送[红眼熄灭时刻](protocol.md#moleview)，不广播标记坐标。

[MoleEyes](../src/RatLab.Advanced/MoleEyes.cs) 只在本机把内鬼眼睛的材质临时换成原版机器厨师追击时的红眼。眨眼和第一人称显隐仍由原版处理。提前传送不缩短亮红时间。到期、死亡、换人或退场时恢复原材质。

[MoleResult](../src/RatLab.Advanced/MoleResult.cs) 在全灭、全员入笼和厨师视察统计中排除内鬼。原生身体和笼子仍然存在，搬空笼仍须检查全部活鼠。结算画面由 [MoleBoard](../src/RatLab.Advanced/MoleBoard.cs) 给内鬼单列一张表，胜负加成跟随厨师，回到大厅清理。

### 傀儡师的控制与显示

**先看瞄准的物品。** 正式联机与练习共用 [Puppet.TryStart](../src/RatLab.Advanced/Puppet.cs)。[原版拾取候选](../src/RatLab.Advanced/Puppet.Prop.cs)优先，准星选中的物品失效时不改选队友。[傀儡师画面](../src/RatLab.Advanced/Rats/Puppeteer.cs)在起手与解除时均经 `Press` 上报[请求](protocol.md#披物请求)，披物附带[按键时的镜头位置和朝向](../src/RatLab.Advanced/Roles/RoleAim.cs)与原物目标。没有物品候选时，须[贴近并瞄准](#交互距离)队友或鼠尸。房主只复核选中的身体，失效时不改选。内鬼和昏迷队友也可入选，扶起读条中的目标除外。已有伤势与自然醒来时间保留，套身期间拒绝新的扶起请求。

**披的是同一件原物。** [PropPickup](../src/RatLab.Advanced/PropPickup.cs) 要求物品带刚体、无人持有、物权在房主且厨鼠都能拿。戒指、预订牌、有人藏身的碗和正在进食读条的食物都不能披。通过原版拾取建立双向持有与物权。全员沿用 `PuppetActor`、`PuppetShell` 读取本体和鼠替身或物品的网络编号。客机可先收到配对，再等原版引用与物权一致，[PropLook](../src/RatLab.Advanced/PropLook.cs) 才隐藏鼠身、帽子和名牌，把原物对齐脚底。鼠身继续碰撞，物品自身碰撞暂时关闭。解除时先恢复显示、碰撞和刚体，再处理放下或换手。

**披物时仍能移动。** [PropInteraction](../src/RatLab.Advanced/PropInteraction.cs) 拦下交互、投掷和装填，嘲讽键保留给放下。主动解除时把原物放回脚边。空手厨师抓到披物的鼠时，房主把原物交给厨师。交接失败也不改抓本体。断线清理只处理本次持有，不动新持有人的物品。

**带鼠替身躲碗。** `Puppet.Available` 要求起手时双方都在管道和碗外。出管以 `GetCurrentTeleport()` 为准，忽略本机画面的渐显进度。配对后允许双方的进出管时刻不同，替身由 `Follow` 跟随本体。碗只登记傀儡师本人。[DuelGuard](../src/RatLab.Advanced/DuelGuard.cs) 在房主收到入碗请求时调用 `Puppet.CanEnter`，拦下替身迟到的请求及重复占碗。碗下两具身体均不提供抓取交互，房主也拒绝直接抓取。厨师拿碗后保留配对，空手再抓时仍转给替身。披着物品时不能入碗。碗下解除伪装时，房主核对占用者后调用一次原版退碗。

[Puppeteer](../src/RatLab.Advanced/Rats/Puppeteer.cs) 在生效期间再按且不带目标时由 `OnAgain` 主动解除伪装，冷却由 [RoleClock](../src/RatLab.Advanced/Roles/RoleClock.cs) 计时。披物与鼠替身共用发动消耗、持续消耗和个人冷却，成功才扣费，冷却默认 20 秒，可调 5～120 秒。解除伪装不改变冷却，冷却归零也不强制解除。

**三种脱身。** 房主确认厨师抓走鼠替身、拿到所披的原物或揭开傀儡师藏身的普通碗时，向本人写入 `BoostUntil`。抓鼠检查 `HeldByVar` 和厨师的 `HeldRat`，同帧松手也查前一次持有关系。拿物和揭碗都检查厨师实际持有的原物。没有鼠替身也能靠揭碗加速。主动解除、自己出碗或饱食耗尽都不触发。揭碗后主动脱下鼠替身保留剩余加速，再被抓走替身则重新计时。[NativeHud](../src/RatLab.Advanced/NativeHud.cs) 按局次、身体和截止时刻去重「成功脱身，快跑！」。

[Movement](../src/RatLab.Advanced/Movement.cs) 在拥有端按本步的冲刺、地面或空中水平推力补 35%，持续 2 秒。叼物时先乘原版持物系数，无输入不施加额外推力。加成不自动开启冲刺、不免耗，也不修改共享运动参数。时长和比例见 [Balance](../src/RatLab.Advanced/Rules/Balance.cs)。

[PuppetLook](../src/RatLab.Advanced/PuppetLook.cs) 隐藏目标模型，让傀儡师使用对方的皮肤和帽子，动作和表情由原版处理。伪装成鼠尸时，显示的鼠仍会跑跳，鼠尸本身保持死亡。

[PuppetView](../src/RatLab.Advanced/PuppetView.cs) 在被模仿的活队友本机切换镜头并限制角色输入，保留语音。第三人称跟随身体，原版未同步绕身观察的转角。藏碗时两端保留原版碗外镜头。披物时本人使用第三人称，沿用原版绕身操作。两种视角都核对近裁面与墙壁，结束后恢复各自视角。

### 主线任务锁定

[GoalLock](../src/RatLab.Advanced/GoalLock.cs) 在原版 `CheckWinConditions` 前后比较餐厅星数。房主在整批结算后按[时钟规则](../src/RatLab.Advanced/Rules/GoalLockRules.cs)决定是否开始一次暂停，完成最后一项时不再计时。`GoalLockUntil` 是服务器截止时间，0 表示未锁定。开关来自[任务异化设置](../src/RatLab.Advanced/Settings/HostOptions.cs)，7 鼠基准时长固定 30 秒并按开局鼠数换算，独立于技能参数。各端按局次和截止时间去重起始通知，倒计时显示在左上角，紧随可见的原版短清单。打开任务书或没有短清单时独立靠左。只有瞄准被暂停的任务交互时，才在对应交互行显示剩余秒数。

锁定期间保留已揭晓的任务信息和锁前交付，暂缓当前主线交互、自动进度与再次扣星。五种扩展任务同样受锁定影响。救援、职业技能和复活法阵仍按各自规则。

### 厨师主技能的归属

[ChefSkills](../src/RatLab.Advanced/ChefSkills.cs) 保存本局流派、开局三选一与大房抱鼠加速，各流派的起手、计时与状态写入分别由对应 [RoleLogic](../src/RatLab.Advanced/Chefs/) 实现并经 `RoleRuntime` 统一驱动。隐行者按阶段决定交互和移动倍率，完全显形后开始冷却，默认 8 秒。牧羊人抱着合格的鼠时尝试[策反](#牧羊人和内鬼)，未抱鼠且未读条时可空手或持物尝试报点传送。循声者、守望者、追猎者、枪手和放逐者按开局总鼠数确定冷却。赌徒的猜碗冷却独立于人数缩放。守望者派出机器厨师即扣费，默认 15 秒内可空手折返。敲锅首声起手即开始冷却。发出第二声才将原冷却截止时间推迟，默认追加 5 秒。大房抱鼠加速按开局鼠数确定，仅由本机厨师在抱鼠时应用。搬笼有独立的个人冷却。

[ChefMovement](../src/RatLab.Advanced/ChefMovement.cs) 在拥有端核对身体和流派，与 HUD 共用 [CloakRules.SpeedPercent](../src/RatLab.Advanced/Rules/CloakRules.cs)。渐隐不减速，完全隐身默认 +30%。渐显前 30% 从隐身倍率平滑降到原值的 35%，保持到 90%，最后 10% 回到原值。完全显形后的 1 秒内，前 30% 平滑升到 +50%，保持到 85%，余下时间回落。各段插值用 `t²(3−2t)`。倍率仅临时乘到原版 `Acceleration` 与 `CrouchAcceleration`，物理步结束即恢复。隐身倍率不与抱鼠或循迹加成相叠，不强制位移。渐隐两声、渐显三声铃，隐行者完全隐身时屏蔽脚步、心跳和近身音乐。主动侦察仍能看见轮廓。

**数值参照。** [The Wraith’s Movement Speeds](https://deadbydaylight.wiki.gg/wiki/Movement_Speeds/The_Wraith) 列出的《黎明杀机》动作时长为渐隐 1.5 秒、渐显 3 秒。相对常速每秒 4.6 米，完全隐身、渐显低点和显形后 1 秒内的峰值分别为每秒 6、1.596、6.9 米，对应约 130%、35%、150%。Rat Lab 按本版需求把渐显也设为 1.5 秒，用上述比例平滑调整行走和蹲走加速度，实走距离仍受原版控制器、输入和碰撞影响。

[FieldEffects](../src/RatLab.Advanced/FieldEffects.cs) 只在房主端用 [Patrol](../src/RatLab.Advanced/Patrol.cs) 驱动机器厨师，检查地面和障碍，优先追向最近的可见自由鼠。巡逻和追鼠速度分别读取守望者的 `patrol-speed` 和 `patrol-chase` 参数（`[scarecrow]`），默认每秒 1.6 米和 2.8 米。真人拿物、抱鼠不撤回它。房主至多每秒发 8 次变化后的[位置和朝向](protocol.md#cast)，客机在相邻姿态间插值。

[Sentry](../src/RatLab.Advanced/Sentry.cs) 在房主端按机器厨师当下的位置和朝向，从站立眼高向下俯视 14°，沿用原版 `ChefBot` 的 75° 垂直视角和 16∶9 画幅。每 0.05 秒检查前方 10 米内的自由鼠，至少两个身体可见点在视野内且无遮挡就算看见。最近的可见鼠立即成为 `Target`。房主对每只可见鼠分别计时，把 `Cue.Watched` 和 `CueUntil` 写入该鼠的帧。断视、换身体或采样间隔超过 0.2 秒会重算。

同一只鼠连续可见满 0.6 秒（`Sentry.Seconds`）且伸手可及才尝试[抓取](../src/RatLab.Advanced/Sentry.Hold.cs)。房主复核抓取保护、距离、手部净空和遮挡，先让目标松口再固定到手部。抓住后才发出警报。各端按 `Alert` 停步、亮红眼，收到 `WardenHold` 后绑定被扣鼠。守望者收到地点提示。机器厨师不能送笼。守望者空手走近并瞄准被扣鼠，按交互键即可接手。部署到期、目标失效或萨满落雷会放开。

[BreathAudio](../src/RatLab.Advanced/BreathAudio.cs) 保留真人脚步，按[机器厨师的步伐](../src/RatLab.Advanced/Rules/WardenSteps.cs)在它脚下另播脚步声。活鼠的近身音乐取原版厨师距离与机器厨师距离中的较小值。警觉和主动侦察的厨师轮廓只跟真人。

[空手折返](../src/RatLab.Advanced/Recall.cs)是另一种接手方式。默认读条 0.8 秒，期间机器停步、停止搜鼠，真人不能手动抓取。折返不延长扣留。房主复核持物与落点。成功时若机器仍扣着鼠，先由 [Sentry.TakeOnReturn](../src/RatLab.Advanced/Sentry.Hold.cs) 调用原版抓取，按双方持有关系确认交接。折返收场时撤回机器。客机只核对同一对身体，不重复请求抓取。机器没有扣鼠时只传送守望者。

[Listening](../src/RatLab.Advanced/Listening.cs) 在房主端按身体编号分别保存预警名单和已听中名单。[Listen](../src/RatLab.Advanced/Rules/Listen.cs) 默认预警 0.5 秒，随后监听 2.5 秒。原候选仍可探测、着地且水平速度大于 0.05 米/秒时，房主在首次听中该鼠时向厨师单发 `Echo`。听中第一只就可追加，不追加则继续听其余鼠。追加期限仍为原定监听结束后 6 秒。第二声一发出即停止收集，默认 0.4 秒后只复核当时已听中的身体，仍可探测就再次标记并定身 1.2 秒。各标记自本次命中起默认显示 1.5 秒，详见[两次判定](protocol.md#敲锅的两次判定)。

[Movement](../src/RatLab.Advanced/Movement.cs) 在鼠的拥有端用 `Cue.Rooted`、`CueUntil` 和当前身体状态决定是否阻止移动。清除水平惯性与缓存跳跃，保留转头、重力、落地和非移动交互。

[目标条件](../src/RatLab.Advanced/RatStatus.cs) 区分鼠能否自由行动和厨师能否定位它。关笼后不能被敲锅标记，[通灵师、魔术师和塔罗师](../src/RatLab.Advanced/Rules/SkillRules.cs)仍可使用职业技能。百变鼠依当前能力判断。抓持中的换位、拉扯与挣脱各自检查条件。只有 Advanced 需要判断这些关系，暂不扩展 API。

## 已采纳的决策

**D01 · 基础接口和功能分开。** 人数与救援都由房主决定，合并在 QoL。Config 只提供界面，由 API 调度，功能模块各自保存配置。移出 Config 后没有面板或便签，房主的已有配置、API 大厅上报与进阶对局仍可工作。无补丁的 Config 也要通过 `PluginPatches.Register` 核对 API 依赖，失效时不挂载界面。 [PluginPatches.Install](../src/RatLab.API/PluginPatches.cs) 先装补丁再登记入口。失败时禁用当前插件，撤回自己的补丁和已开始的登记。大厅只上报有效且已启用的实例。

**D02 · 先核对版本，再启用房规。** 进入大厅自动上报。缺报不阻止原版开局。职业对抗和任务异化都受[同一开局检查](#职业与任务如何组合)约束。Advanced 会话或地图实际生效时，通过 [IOpeningRoster](api.md#锁定开局名单) 拒绝中途新增连接。登记在册但仍在加载的玩家可以继续入场。

**D03 · 两层构建。** GitHub 不持有游戏文件。CI 链接真实规则、会话源码并模拟传输。本机使用实际程序集构建，再检查引用、补丁参数和插件依赖。两层都不能证明真实延迟、地图碰撞或显示位置正确，仍需 [真人验证](playtest.md)。

**D04 · 用现有家具摆放任务。** [Seating](../src/RatLab.Advanced/Rules/Seating.cs) 组合 8 套桌面、4 套墙面与 12 组配套摆位，最多 384 套。[六种换位范围](design.md#餐厅换场)通过筛选整套方案实现。固定设备时也固定保险箱。[实际布局](protocol.md#餐厅摆位与微波炉)决定酒瓶与法阵的可用位置。横摆长桌排除 38 号酒瓶点，转动中岛排除 37 号点。失重厅和打烊搬家排除 5、6 号法阵点。基础方案编号与法阵编码保持不变，扩建炉位另占一位。连续抽取避开上次桌面，配套组有多个候选时也避开上次配套组，墙面可以重复。房主通过[状态帧的 `Layout`](protocol.md#餐厅摆位与微波炉)下发方案号和独立法阵点。[Restaurant](../src/RatLab.Advanced/Restaurant.cs) 在各端移动原版装置。号码纸跟随电话。电脑仍在办公室。用[摆位复核单](slot-review.md)核对任务提示、遮挡和恢复。

**D05 · 共用动作，隔离规则。** API 提供抓取保护和限时禁抓。Advanced 按使用者计时，格斗家同一次被抱默认累计 8 次有效按键、发力 4 次，挣脱成功后厨师眩晕 1 秒。爆发和挣脱各有一份 45 秒冷却，同一厨师受到的短期保护仍单独检查。数独首次完成后去重留在 QoL。独立练习房只负责场景布置、假玩家和测试输入，正式插件不引用它。

设计调整记录背景、代价和验收证据。研究来源见[资料与取舍](research/references.md)和[白皮书](whitepaper.md)。
