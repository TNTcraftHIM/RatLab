# Rat Lab Core API 扩展手册

**v56 源码约定，尚未构建或实测。** 当前实现以本仓库源码为准，旧版实测范围见[验证记录](verification.md)。

大厅翻译的是用途。扩展引用程序集时使用 DLL 文件名，声明 BepInEx 依赖时使用 GUID。第三方插件只需要引用自己调用的接口。

| 大厅用途 | BepInEx 名称 | 依赖标识 | 程序集 |
| --- | --- | --- | --- |
| 核心接口 | Rat Lab Core API | `ratlab.api` | `RatLab.API.dll` |
| 模组设置 | Rat Lab Settings | `ratlab.config` | `RatLab.Config.dll` |
| 房间与救援 | Rat Lab Room & Rescue | `ratlab.qol` | `RatLab.QoL.dll` |
| 职业与任务 | Rat Lab Roles & Tasks | `ratlab.advanced` | `RatLab.Advanced.dll` |
| 地图接口 | Rat Lab Map API | `ratlab.maploader` | `RatLab.MapLoader.dll` |
| 地图与房间 | Rat Lab Maps & Rooms | `ratlab.rooms` | `RatLab.Rooms.dll` |

独立练习用 `Rat Lab Solo Practice`，不随联机插件加载。只注册房规时使用 `Panel.RegisterOptions`。替换设置界面才用 `RegisterView` 和 `UnregisterView`。读取房主场景用 [地图快照](../extensions/RatLab.MapLoader/README.md)，它不会替你的模块生成关卡。现有接口不提供第三方职业注册。

## 发布后如何维护扩展

- 插件名和说明可以翻译。[BepInEx 的 GUID](https://docs.bepinex.dev/articles/dev_guide/plugin_tutorial/2_plugin_start.html) 用于依赖解析，请保持原有大小写和拼写。安装包中的 DLL 文件名也应保持稳定。
- 发布前用上一公开版的样例 DLL 直接加载一次，再对着新引用重编一次。分别看原有二进制能否加载、旧源码能否编译、事件次序和清理能否照常完成。第一次公开前，只能用现有样例和候选版建立基线。
- 给第三方实现的接口添加必需成员会影响已有实现。优先考虑独立的可选能力。确需改变签名时，写明受影响的实现、替代成员和是否需要重编。参见 [.NET 接口兼容性规则](https://learn.microsoft.com/en-us/dotnet/core/compatibility/library-change-rules)。
- 本地引用、配置文件和[联机协议](protocol.md)分开核对。BepInEx 的依赖下限只决定能否加载，不代替对局版本核对。若旧端无法正确理解新消息，在独立频道上演进，其他频道仍按原契约运行。

v55 首次公开前调整了四个成员。内测插件需在新版 API 上重新编译。`Present` 改为 `ConnectedClientCount`，指已连接的客户端数。`AllHave` 改为 `AllClientsReportModule`，核对已收到的版本报告。`Register` 和 `Unregister` 明确限定为视图注册与解除。以上改名不改变房规配置键或消息格式。

命名约定参考 [BepInEx 插件身份](https://docs.bepinex.dev/articles/dev_guide/plugin_tutorial/2_plugin_start.html)、[.NET 程序集命名](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/names-of-assemblies-and-dlls)和 [SkyUI 的设置注册](https://github.com/schlangster/skyui/wiki/MCM-Quickstart)。[SKSE](https://skse.silverlock.org/) 与 [F4SE](https://f4se.silverlock.org/) 将工具名称和支持的运行时分别列出。[LethalLib](https://github.com/EvaisaDev/LethalLib) 与 [LethalConfig](https://github.com/AinaVT/LethalConfig) 分开提供模组工具和设置界面。Rat Lab 据此将稳定标识、可读名称和界面职责分开。

给现有模块加房规，按[玩家要做的操作](controls.md#按需求选控件)选控件。响应对局动作，查[事件与状态](events.md)中的公开订阅示例和模块内部处理路径。

## 生成一个能编译的模块

按[维护手册](maintenance.md)准备本地程序集和加载器。从仓库根目录用 PowerShell 7 运行。

~~~powershell
./eng/new-module.ps1 -Name RoundNotes
dotnet format whitespace extensions/RatLab.RoundNotes --folder --verify-no-changes
dotnet build extensions/RatLab.RoundNotes -c Release
~~~

[生成器](../eng/new-module.ps1)只在 `extensions/` 下新建项目，不改解决方案、安装目录或分发包。名称用 2～40 个英文字母或数字，首字母大写。`API`、`Config`、`QoL`、`Advanced`、`Practice` 和已有目录名不可用。

1. 退出测试副本，把 `src/RatLab.API/bin/Release/netstandard2.1/RatLab.API.dll` 和 `extensions/RatLab.RoundNotes/bin/Release/netstandard2.1/RatLab.RoundNotes.dll` 放入该副本的 `BepInEx/plugins/`。已有同版 API 时只放样例。
2. 默认启用模组的记录开关。装有 Config 时，可在「RoundNotes」页切换 Record taunts。作为房主开一局普通对抗。查看 `BepInEx/LogOutput.log`，开局有局号和厨师数，结束有同一局号和有效嘲讽总数。再开一局，计数从零开始。合作、派对和测试局不计数。
3. 退出后移走样例 DLL。若其他插件依赖 API，请保留 API。

样例用 `[BepInDependency(Panel.Id, Panel.Version)]` 声明编译所用 API 的最低版本。当前版本以 [Directory.Build.props](../Directory.Build.props) 为准，缺少依赖或版本过低时，BepInEx 跳过该插件并记录原因。联机模块仍须按[协议](protocol.md)使用同版。

有补丁的模块可在 `Awake` 调用 [`PluginPatches.Install(this, id, register, unregister, dependency)`](../src/RatLab.API/PluginPatches.cs)。`id` 使用本插件 GUID，后三个参数可省略。安装时先核对 API 和可选依赖的有效实例，补丁全部装好后才运行 `register`。若安装失败，停用本插件并尝试撤回自身补丁。登记已开始时还会调用 `unregister`。正常卸载仍由插件退订和清理，注销方法应允许重复调用。

## 房主对局事件

[Round](../src/RatLab.API/Round.cs) 只发布房主普通对抗的事件。用具名方法在 `Awake` 里订阅，在 `OnDestroy` 里逐一退订。插件自己安装的 Harmony 补丁按自己的插件 ID 移除，示例见 [QoL](../src/RatLab.QoL/Plugin.cs)。

| 接口 | 调用时机与用途 |
| --- | --- |
| `Round.Started` · `Action<GameManager>` | `InitializeWorld` 完成后，按实际角色初始化本局状态。此时厨师已选定，鼠笼引用可能还没就绪 |
| `Round.Id` | 每次有效开局先加一再通知。局号只在本机有意义，跨端同步另用会话标识 |
| `Round.Active` | 本局已开始，仍是原来的房主、游戏和网络实例，且普通对抗仍在进行。客机始终为 `false` |
| `Round.ControlledPlayer(clientId)` | 在进行中的对局里，房主可查询在线玩家本人拥有且正在控制的已生成角色。客机、离线玩家或没有匹配角色时返回 `null`。合作与派对也可查询，限定普通对抗的动作需另查 `Round.Active` |
| `Round.Taunted` · `Action<RatController>` | 房主在原版嘲讽计时归零后、执行 `TauntClientRpc` 前通知。只认在线玩家当前控制、未昏迷或死亡的鼠。被抱时仍可嘲讽。每名玩家每帧最多一次。客机[披物起手](protocol.md#披物请求)不触发此事件 |
| `Round.Ended` · `Action` | 清理旧局后开始通知。回调中 `Round.Active` 已为 `false`，`Round.Id` 仍是旧局号，嘲讽去重和抓取保护均已清空。游戏对象可能已销毁，在此释放插件自己的引用与订阅 |

结算、离场、断线、切换模式或替换实例时，`Panel.LateUpdate` 在绘制前调用 `Round.Poll`，即使没有安装 Config 也会检查。停服、卸载 API 或直接重开会立即结清旧局。仅恢复游戏状态不会触发开局。

**同步通知与重入。** 分发开始时取得订阅者列表，按订阅顺序逐一调用。正常重开依次执行 `Ended`、局号递增、`Started`。有三个边界需要扩展作者处理。

- `Started` 或 `Taunted` 的回调若使本局失效，后续订阅者不再收到旧事件。即使用同一对游戏与网络实例重开，也会切断旧通知。新局同一帧可以再次接受该玩家的嘲讽。
- `Ended` 开始时旧局已清空。若回调同步开启下一局，后续旧局清理回调停止，外层开局不会再次增加局号。卸载也会使未返回的旧通知失效。跨局引用应在初始化新局时再次核对。
- `Started`、`Taunted` 或 `Ended` 的同步订阅者抛出普通异常时，核心记录事件名、订阅方法和原异常，继续调用仍适用的订阅者。异常不会再从事件入口抛回游戏。需要取消自身玩法的扩展应自行撤回。内存不足异常仍会抛出，异步工作由扩展自己处理。

复核见[生命周期用例](../tests/RatLab.Smoke/LifecycleScenarios.cs)，执行方式见[组合测试](maintenance.md#组合测试)。以同一实例内嵌套重开、开局与清理同时出错、停服后无残留订阅为重点。

## 可翻译的界面

用 [TextTable](../src/RatLab.API/TextTable.cs) 读取自己模块的嵌入词表，`panel.Page(table, key, draw)` 在子页打开期间也按当前语言显示标题。普通标题仍可用 `Page(title, draw)`。用法、表头和回退策略见[多语言说明](localization.md)。

为让同版客机按自己的语言读房规，使用 [`TextTable.Label`](../src/RatLab.API/Caption.cs) 保留词条键。可直接把返回的 `Caption` 传给 `Note`、`Toggle` 和 `Step`。`Page` 与 `Feature` 使用带词表的重载。`panel.Choice(table, key, index, keys)` 同时保留标签与当前选项的键。固定字符串仍按房主原文显示。

跨词表引用时，在 `Panel.RegisterOptions(id, words, title, draw, extraTables, versusOnly)` 的 `extraTables` 传入附表数组。主词表用 `words`，附表各用唯一表名。例见 [Advanced 注册](../src/RatLab.Advanced/Plugin.cs)的设置主表和职业名称附表。[名额预告](../src/RatLab.Advanced/Settings/HostOptions.cs)用数字和无参数的职业名词条组成一句可翻译说明。标签的参数与长度限制见[大厅协议](protocol.md#房规翻译标签)。

## 场景扩展

选择与角色、房规无关的地图问题时，可在 API 之上依赖独立的 [Map Loader](../extensions/RatLab.MapLoader/README.md)。它在房主完成地图初始化后提供当前场景、地点、已揭晓主线和场景交互物的快照。[Map Notes 示例](../extensions/RatLab.MapLoader/Example/MapNotes.cs)演示订阅、取值和退出。六插件包随附此扩展，四个核心模块可独立加载。关卡生成和选图同步见[后续研究](research/map-loader.md)。

[Map.Current](../extensions/RatLab.MapLoader/Map.cs) 只返回当前 `Round.Id` 的有效快照。`Started` 和 `Ended` 都先撤销旧任务、星级与鼠笼订阅，已有快照失效时发出 `Changed(null)`。即使前一位订阅者同步重开、跳过后续 `Ended` 回调，复用同一场景也会重新绑定。分发中若当前快照失效，其余订阅者不会再收到该旧快照。

### 谁接管本局任务

替换整组对局目标的插件可在已加载的插件实例上实现 [`IGoalOverride`](../src/RatLab.API/IGoalOverride.cs)。[`Round.GoalsReplaced(bool preview)`](../src/RatLab.API/Round.cs) 只查询当前有效且已启用的实例，任一实现返回真即成立。两个只读属性分别回答以下问题。

| 查询 | 读取 | [Rooms](../extensions/RatLab.Rooms/RoomsPlugin.cs) 的例子 |
| --- | --- | --- |
| `Round.GoalsReplaced(preview: true)` | `Selected` | 房主已选原房重组或自制地图。设置页提示短局暂停职业对抗和任务异化，保留开关、子页和客机只读快照 |
| `Round.GoalsReplaced(preview: false)` | `Active` | 房主在 `Round.Started` 查询 [`BranchRound.OwnsStations`](../extensions/RatLab.Rooms/BranchRound.cs) 表示的实际接管状态。普通餐厅、餐厅扩建、桌间隔断、餐厅重排和确认前回退均为假 |

实际查询要求 `Round.Active`，因此客机和失效局返回假。需要让其他模块在开局时避让的扩展，应在 `Started` 前确定接管结果，离场时撤销。预览可在绘制与采集时多次调用，不能据此改写其他模块的配置。[开局与回退](protocol.md#确认与回退)仍由地图模块负责，接口本身不发送网络消息。

### 跟随原餐厅的布局

[RoomsPlugin](../extensions/RatLab.Rooms/RoomsPlugin.cs) 显式实现 [`IRestaurantLayout`](../src/RatLab.API/IRestaurantLayout.cs)。它提供本端布局、摆位回调和复位通知。无需由任务模块引用 Rooms 程序集或读取房主的地图配置。餐厅重排仍走完整对局，`IGoalOverride` 的两项查询在这些布局下都为假。

| `ReorderLayout` | 当前端生效的布局 | 对应 [Rooms 网络房型](protocol.md#消息与编号) |
| ---: | --- | --- |
| 0 | 未重排。包括未安装 Rooms、等待确认、保留原图、扩建、隔断及挑战 | 无重排编号 |
| 1 | 办公室与储藏室对调 | 17 |
| 2 | 前厅长桌横摆 | 18 |
| 3 | 长桌横摆与后场对调 | 19 |
| 4 | 长桌居中与后场对调 | 20 |
| 8 | 四桌换位，长桌和后场保留原位 | 21 |
| 9 | 两间房，四张桌，长桌不动，后场对调 | 22 |
| 11 | 三门配货间，保留长桌和原版任务抽签 | 23 |
| 12 | 洗杯后廊，储藏室东门通洗手间前室，另开书柜北廊 | 24 |
| 13 | [开放厨房](../extensions/RatLab.Rooms/NativeOpenKitchen.cs)，北、东拱门和南巷 | 25 |
| 15 | [失重厅](../extensions/RatLab.Rooms/NativeGravityAnomaly.cs)，翻桌掩体、斜坡和跳台 | 26 |
| 16 | 打烊搬家，中岛转向、桌椅收边和装卸坡 | 31 |
| 17 | 血月烛海 | 27 |
| 21 | 巨人宴厅 | 28 |
| 22 | 盗梦镜厅 | 29 |
| 23 | 洪灾跳板厅 | 30 |

联机可手选 15 张重排图。`Room = 11`「随机大改」只在开放厨房和失重厅中等概率抽取，分别返回布局 13 或 15。其余重排只支持手选。[菜单顺序与配置号](protocol.md#消息与编号)由 [ManualMaps](../extensions/RatLab.Rooms/NativeShortcutRoute.cs) 映射。不要按菜单下标推算布局。[单人练习](../extensions/Practice/README.md#整张餐厅)独有的布局 5～7、10 不占用联机房型。

后场对调匹配布局 1、3、4、9，横摆长桌匹配 2、3、4，转动中岛匹配 13、16。失重厅与打烊搬家共用东坡限制，避开 5、6 号法阵点。[任务摆位筛选](protocol.md#餐厅摆位与微波炉)由任务模块按实际布局处理。

**v56 的布局提供者须实现只读属性 `bool Active` 并重新编译。** 插件加载后先返回 `false`，只在负责本端本局的餐厅布局时返回 `true`。单间扩建或隔断也可以生效，所以不能用 `ReorderLayout != 0` 代替这个判断。客机已回执本局餐厅提议时，可先接收还原和炉位就绪的订阅，地图确认前仍返回原图的地点与坐标。回退或换局时撤销。替换整局目标的独立挑战用 `IGoalOverride.Active` 表示。

[RestaurantMap](../src/RatLab.Advanced/RestaurantMap.cs)只从已启用且负责本局的插件读取布局。建议一次只启用一个布局提供者。若多家同时声明接管，优先采用随包的 `ratlab.rooms`，否则按 GUID 的序数升序选第一家。所有查询和订阅来自同一实例。该顺序只用于读取，不会协调两套地图对同一场景的修改。

[性能日志](../src/RatLab.Advanced/PerfMeter.cs)与任务摆位共用布局查询，独立挑战另查实际目标接管者。没有布局时编号按 0 处理。该值来自本端的 `BranchRound`，与大厅预设 `Room`、重组挑战的 `Layout` 和[进阶状态帧的 `Layout`](protocol.md#餐厅摆位与微波炉) 分别使用。布置任务时读取当前值，不能用它判断是否已收到所有 `Built` 回执。

**v44 新增 `string AlternateStation(GameGoal goal, Location room, out Vector3 point)`。** 实现 `IRestaurantLayout` 的扩展需按本版 API 更新并重新编译。调用方传入任务与本局抽到的候选房间。提供替代点时，返回该地点的本机显示名，把世界坐标写到 `point`。无替代点时写 `point = default` 并返回 `null`，调用方沿用原坐标和房名。查询可能随摆位和文字刷新重复执行，请勿在查询中抽签、移动原件或发消息。

[三门配货间](../extensions/RatLab.Rooms/NativeDispatch.cs)只为 `GameGoal.RingBell` 与 `Location.BackOffice` 的组合提供北货架落点和「配货间」房名。抽到其他铃位或未开随机任务点时，布局 11 不会把铃搬上货架。[任务摆位](../src/RatLab.Advanced/Restaurant.cs)按原候选朝向移动服务铃、保存原姿态并负责复位。[任务文字](../src/RatLab.Advanced/Restaurant.Hints.cs)用同一查询取显示名。电话和戒指也能抽到办公室，此时仍按原候选摆放。其他任务若要接入，应同时核对实际摆放和地点行。

[洗杯后廊](../extensions/RatLab.Rooms/NativeEastLoop.cs)使用已有接口，`ReorderLayout` 返回 12。该布局不替换任务落点，`AlternateStation` 返回 `null`。厨师出生点和原水槽的位移由 Rooms 处理，无需让依赖 API 的扩展自行补搬。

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

## 抓取与挣脱

[Capture](../src/RatLab.API/Capture.cs) 默认让原版处理抓取。需要保护的房主插件在 `Round.Started` 调用 `Capture.GuardThisRound()`。保护只持续到当局结束。

| 接口 | 行为 |
| --- | --- |
| `Capture.GuardThisRound()` | 抓取时核对目标和空手状态，放下或送笼时核对双方持有关系，拒绝迟到的请求 |
| `Capture.TryEscape(rat, disarmSeconds, safeSeconds)` | 核对双方后调用原版放下。双方均已解绑才返回 `true`，同时启用当局保护，按两个参数分别限制厨师再次抓取、保护刚挣脱的鼠。时间均为秒 |
| `Capture.BlockGrabs(chef, seconds)` | 开启保护后暂停该厨师的新抓取。不会放下已有目标，较短的请求也不会缩短禁抓时间 |
| `Capture.BlockSecondsLeft(chefId)` | 返回该厨师剩余禁抓秒数。保护未启用、已到期或对局失效时返回 0 |

原版 `CanDropVar` 控制厨师手动放下。[Advanced](../src/RatLab.Advanced/Jobs.cs) 通过 `Round.Taunted` 处理[被抱挣扎](protocol.md#被抱挣扎)。魔术师换位优先。其余情况每两次有效按键拉扯一次。格斗家同一次被抱达到本局按键门槛时，才调用 `Capture.TryEscape`。成功挣脱后启动共用冷却、冲刺免耗和厨师免疫。普通拉扯不触发放手。

**猜碗保留原版抓取。** [揭碗](../src/RatLab.Advanced/BowlProps.cs)走物品拾取。揭对并放下碗后，厨师须重新对准原鼠抓取，仍受 `Capture` 保护。房主确认 `HeldRat` 与 `HeldByVar` 后，厨师抱着鼠回场。角色的控制人不变。

**机器厨师扣住鼠时不会建立真人抓持。** [Sentry](../src/RatLab.Advanced/Sentry.Hold.cs) 只跟踪本轮被扣的身体。真人空手接手仍走原版抓取与 `Capture` 检查，双方持有一致后才撤回机器厨师。机器扣留和地夹扣留均不计送笼。

**送笼次数由 Advanced 维护。** [CageHunger](../src/RatLab.Advanced/CageHunger.cs) 在 `Capture` 核对双向持有关系后，跟踪真人厨师送笼和鼠身是否实际到达。仅关门、放手、交换位置或计分都不足以确认送笼。按玩家的本条命累计，内鬼也适用。法阵复活、天使复活或[借尸还魂](protocol.md#通灵师归位与还魂)成功后清除本人记录。主动归位、生前借尸、离笼和普通救醒均保留次数。倍率只影响本人的自然饱食消耗，见[状态帧](protocol.md#frame)。

通灵师死后控制原版幽灵。房主用 `Round.ControlledPlayer(clientId)` 查询当前身体。还魂由 Advanced 处理，幽灵按键不触发鼠身的 `Round.Taunted`，复活也不会重新触发 `Round.Started`。

**策反保留原版抱持。** [牧羊人](../src/RatLab.Advanced/Shepherd.cs) 在房主确认双方控制权、双向抱持和笼外对手后更新内鬼身份。成功后仍抱着这只鼠，由厨师按原版交互键放手。策反不调用 `Capture.TryEscape`。[职业恢复、报点冷却和死亡](protocol.md#重新策反)沿用现有状态帧。

**傀儡师的挡抓由 Advanced 处理。** [Puppet.TryCatch](../src/RatLab.Advanced/Puppet.cs) 在 `Capture` 等前缀放行后处理。厨师抓到鼠替身就抱走替身，抓到披物的鼠则由 [PropPickup](../src/RatLab.Advanced/PropPickup.cs) 把同一件原物交给厨师。转抓或交接失败都不改抓本体。躲在普通碗下时只能先拿碗。若带着鼠替身，揭碗后配对仍在，厨师须空手才能再抓。

以上三种动作成功后仅傀儡师获得脱身加速，均不调用 `Capture.TryEscape`。各端根据同一条 40 字节事件绘制欺诈师的[假碗](protocol.md#碗下分身)，不产生可交互的物品或新的 API 事件。

## 查询开局模块

`Panel.AllClientsReportModule(id, version)` 供房主在大厅、同一连接的加载阶段及 `Round.Started` 回调中使用。它核对房主仍在运行的插件实例，以及房主和每条当前连接在本次大厅上报的指定模块及版本。该项未上报、版本不符或重连接管旧编号均返回 `false`。其他模块缺报不影响这一项。报告是玩家自报，不能证明 DLL 内容。

例如 `Panel.AllClientsReportModule("ratlab.advanced", Panel.Version)` 只检查指定模块。开局要同时检查核心时，用 `Panel.MatchVersionIssue("ratlab.advanced", Panel.Version)`。同版返回 `null`，否则给出首个未通过的玩家和原因。需要核对自己的扩展时，请传入对应 GUID 和版本字符串。

**让其他玩家核对你的插件。** 在 BepInEx 插件类上标注 [`LobbyModule`](../src/RatLab.API/LobbyModuleAttribute.cs)，沿用自己的 GUID 和版本。需要核对全员版本的插件才应使用这项标记。它只负责上报，是否启用相关玩法仍由插件自己决定。设置页单独注册。只做本地功能的普通插件无需标注。

[茶歇示例](../examples/TeaBreak/README.md)在[入口类](../examples/TeaBreak/TeaBreak.cs)上标注 `[LobbyModule]`，用 `Panel.MatchVersionIssue(Id, Version)` 核对同伴。只装在房主端，客机也能读房规。房主在开局回调中核对版本，不满足时只停用需要全员配合的功能。缺项也可能是[清单已满](protocol.md#大厅消息)，不能据此判断对方卸载了插件。

`ratlab.` 前缀的模块仍会自动上报。外部作者请用自己的命名空间，直接在插件类上标注，子类不继承。清单在进厅时生成，更新插件后应重新进厅。

[大厅同步](../src/RatLab.API/LobbySync.cs)保留原连接的报告到开局通知结束。未收到本厅汇总的客机在离厅加载时补报一次。错过大厅帧的连接借用原生加载入口登记，已经登记过的连接不会再注册一次。房主只接受离厅时尚未上报的原连接，并且须在 `Round.Active` 生效前收到。`Round.Begin` 在 `finally` 中调用 `FinishLoading`，即使回调抛错也要清理。需要依据阵容作决定的扩展应在回调内保存结果。

例如 Advanced 的 [`Plugin.StartMatch`](../src/RatLab.Advanced/Plugin.cs) 先查[整组目标是否已接管](#谁接管本局任务)。餐厅局任一总开关启用时，房主核对自身和所有当前连接的 API 及 Advanced。未通过就向房主提示，本局不分配职业，也不改任务，保留预设。详见[对局生命周期](protocol.md#对局生命周期)。

餐厅扩建、桌间隔断和重排由 [Rooms](../extensions/RatLab.Rooms/RoomsPlugin.cs) 在房主正式确认地图前查询，让已在加载的原连接有时间补报。房主未安装 Advanced 时可独立改图。若已登记 `ratlab.advanced`，须有同版有效实例并实现 [`IRestaurantRules`](../src/RatLab.API/IRestaurantRules.cs)，否则保留原图。Advanced 通过 `AllowsLayoutChanges` 读取自己的预设，两项都关时无需客机上报，任一项开启时要求全员上报同版 API 和 Advanced。客机无权批准改图。两种独立挑战跳过此检查，仍按地图协议确认。

### 锁定开局名单

需要固定开局阵容的插件在已加载实例上实现 [`IOpeningRoster`](../src/RatLab.API/LateJoin.cs) 的只读属性 `bool Locked { get; }`。返回值只反映当前生效的玩法。Advanced 在 `Session.Epoch != 0` 时锁定，Rooms 要求 `BranchRound.Enabled` 且同步对象仍属于本次游戏。只有预设、正在协商或已回退的模块不应持锁。

任一有效且启用的实现返回真时，API 拦截已通过原版审批但尚未登记的新连接。房主、已登记但还在加载的连接和原版拒绝原因都保留。被拒的玩家须等房主返厅后再加入。不要在查询属性时改预设或主动断开现有玩家。

## 设置与规则的归属

玩法插件保存自己的 BepInEx 配置，自己决定何时读取。API 负责登记、导航和大厅只读快照。Config 只负责绘制。其他模组引用 RatLab.API 即可获得入口，无须引用 Config 或 Advanced。

要绑定多个设置，可在 `Awake` 调用 [Config.BindOptions](../src/RatLab.API/ConfigBinding.cs)。它把同一份配置的同步绑定合到一次保存里，返回或抛错时都恢复原来的 `SaveOnConfigSet`。只有回调成功、新增了键且原来开启自动保存时，才调用 `Save()`。异常会传回调用者，已经在内存中绑定的键仍在。编辑已有值时直接使用 `ConfigEntry<T>.Value`。见 [QoL](../src/RatLab.QoL/Plugin.cs)。

[茶歇示例](../examples/TeaBreak/README.md)可以复制到仓库外，直接引用已安装的 API DLL。它在初始化时批量绑定配置，有自己的插件 ID、总开关、详情页、数值和互斥选项。只在房主端安装时，客机可以读到房主的标题和说明。同版本的两端都注册词表后，客机可用自己的语言查看。要在仓库里新建模块，可先用[生成器](../eng/new-module.ps1)。

```csharp
private System.IDisposable _page;

private static readonly TextTable Text = new(typeof(TeaBreak), "teabreak");

private void OnEnable() => _page = Panel.RegisterOptions(Id, Text, "title", MainPage);

private void OnDisable()
{
    _page?.Dispose();
    _page = null;
}
```

[完整代码](../examples/TeaBreak/TeaBreak.cs)还在开局时核对版本并记录结果。绘制回调可能在大厅采集时再次执行，返回值变化后才写配置。真实玩法在开局事件取值，避免各端在同一局先后读自己的配置。

| 接口 | 使用方式 |
| --- | --- |
| `Panel.RegisterOptions(id, words, titleKey, draw, versusOnly)` | 每个模组用自己的稳定 ID 注册一次，返回的句柄只注销这一份入口。默认只用于对抗。传 `versusOnly: false` 可用于合作大厅。省略词表时使用固定标题 |
| `panel.Hosting`、`panel.ConnectedClientCount`、`panel.Versus` | 房主绘制或采集大厅房规时，`ConnectedClientCount` 是含房主本人的 NGO 连接数，Steam 大厅人数另查。标题页可预设，连接数为 0。通用页面可按对抗模式显示专属项 |
| `panel.Page(words, key, draw)` | 普通子页，支持继续嵌套。返回按钮由 API 画，逐级返回。语言变化时按 key 重取标题 |
| `panel.Feature(words, key, value, detail)` | 同一行左侧名称进入详情，右侧返回新的开关值。即使关着，也能预设参数。仅在返回值变化时写回 |
| `panel.Toggle(title, value)`、`panel.Step(title, value, min, max, scale)` | 布尔值和有界整数。时间、点数和百分比写清单位。`scale=10` 将 15 显示为 1.5 |
| `panel.Choice(title, index, labels)` | 一组互斥选项，下标从 0 开始。随包视图在可编辑且至少有两个选项时显示双向循环箭头和从 1 开始的序号，客机只读当前选项名 |
| `panel.Note(text)`、`panel.Button(caption)` | 说明可同步。动作只在本机点击时触发，客机没有重置按钮。说明里不要放路径、密钥或其他私人信息 |
| `Panel.OpenSettings()`、`Panel.ReadOnly` | 在大厅请求进入当前身份的设置界面。客机借用本机暂停菜单，只读浏览，不会进入原生房主设置 |
| `Panel.Notify(message)` | 本机短提示。房主开局仍有加载遮罩时，保留首条和最近一条与首条不同的提示，撤下遮罩后各显示一次。通常只保留最后一条，待显示超过 4 秒即失效。换局或断线后清除。跨端事实由玩法插件同步 |

**命名和层级。** 一个 ID 对应一个首页入口。第一层选模组，第二层选玩法，具体参数跟随功能详情。跨职业共享的数值在公共页登记一次。标题和详情均可用 `TextTable`。同级键不能重名、含路径分隔符或制表符。固定标题重载直接以标题作为子页键，需要翻译时应使用词表重载。根页每次显示 8 个模块。

**长列表。** [地图选择](../extensions/RatLab.Rooms/RoomsPlugin.cs)将 15 张图保留在同一条 `Choice` 中，再用 `Panel.Button` 提供每页 5 张的浏览按钮。切页不写设置，选中时才将下标映射为配置号。按钮和页码不会发给客机。`Step` 仍按给定上下限增减。使用词表重载时传入稳定的键数组，`TextTable` 按需读取当前语言的选项。

[Config](../src/RatLab.Config/Plugin.cs) 保留同一个 [IPanelView](../src/RatLab.API/IPanelView.cs) 实例，在加载时调用 `Panel.RegisterView(view)`，销毁时调用 `Panel.UnregisterView(view)`。注册视图时拒绝 `null`。普通模组只需 `RegisterOptions` 注册自己的设置页。迟到的旧实例注销不影响新界面。

从 v41 起，房主端的 [Panel.LateUpdate](../src/RatLab.API/Panel.cs) 在大厅先调用 [PublishOptions](../src/RatLab.API/LobbyOptions.cs)。需要采集房规时，它会执行已登记的回调，例如 [Advanced 的 HostOptions.Draw](../src/RatLab.Advanced/Settings/HostOptions.cs)。采集返回后才读取当前登记的视图。若回调首次注册或替换了视图，当帧使用新实例。若注销后没有接替者，当帧跳过绘制。已释放的旧实例不会再收到 `Begin` 或第二次 `Dispose`。

每帧 `Begin(visible, expand, lobbyNote)` 更新可见性、展开请求和大厅便签。可见帧的 `Begin` 成功后，即使绘制抛错也会调用一次 `End()`。Panel 负责在替换或注销时调用旧视图的 `Dispose()`。若在绘制回调中替换，旧视图会先完成本帧的 `End()`。

### 让扩展的房规出现在客机页面

[大厅采集](../src/RatLab.API/LobbyOptions.cs)复用各个模组和嵌套子页的绘制回调。即使房主没有展开面板或没有安装 Config，回调也可能运行。将配置写入放在值发生变化或按钮确实按下的分支中。不要在绘制回调里无条件执行重置、发送消息或开始游戏。

采集时 `Page`、`Feature` 按树遍历，`Toggle`、`Step`、`Choice` 返回传入值，`Button` 始终返回 `false`。快照只含公开标题、说明、状态和选择结果。单页路径以模组 ID 开头，分段键区分同名选项。仅当内容改变时广播。编码、8 级深度与 16 KiB 总量的边界见[大厅协议](protocol.md#大厅同步)。超出容量的模组整组略过并标明。

客机读取房主发布的文字和值，不调用本机玩法模块的设置回调。只有内置模块的 `panel.Note(Caption)` 对应的 `D` 行满足[同版与双语词条条件](protocol.md#房规翻译标签)时才可只发标签。其他行保留房主原文。带原文的行翻译失败就显示原文，省略原文的行无法还原则拒绝展示这份快照。导航、开关状态和版本对比使用本机词表。自定义 `IPanelView` 在 `Panel.ReadOnly` 为真时应显示只读值。

以[应用本版平衡（14 项）](design.md#技能参数)为例，房规面板在 [HostOptions.Draw](../src/RatLab.Advanced/Settings/HostOptions.cs) 开头调用 [SkillOptions.BalanceUpdate](../src/RatLab.Advanced/Settings/SkillOptions.cs)，入口位于「职业与任务」首页顶部。14 项均为默认值时，`panel.Note` 显示「已采用本版平衡（14 项）」。其中任一项有改动才绘制按钮。大厅采集只记录说明，客机没有可点击的按钮。仅在房主点击后调用 `Restore()`，下局采用新值。

14 项中包括格斗家挣脱次数、枪手落败眩晕和赌徒的猜碗时限 `[Skills] GambleSeconds`，默认 6 秒。其余 53 项同步参数与房主单独设置的 `WatchTenths` 均保持原值。`[Skills] GunRecallCd` 仍随 [67 项参数](protocol.md#身份与技能参数)同步，[召回截止时刻](protocol.md#枪手召回)只发给枪手本人。

v37 加入的 `ScoutRest` 默认 6 秒，`SpiritRest` 默认 0 秒。两项范围均为 0～60 秒，0 表示结束后立即开始补充。开局后的剩余等待见[对局帧](protocol.md#储备与回充)。v39 的 `[Match] CageHunger` 在「厨师通用」单独保存，不增加 `Tuning` 字段。

`[Match] CageCheck` 在「职业对抗」页，默认开启，地夹与治疗由 `Traps` 控制。快速下药 `FastPoison` 和毒饵警报 `PoisonAlarm` 各自默认关闭。旧键 `ScaleRitualUses` 不再绑定，[法阵次数](architecture.md#法阵次数)沿用原版全队 3 次。任务异化仍可调整法阵位置。

「厨师通用」仍在「职业对抗」详情中，`panel.Page(Text, "page.cooldowns", _skills.Cooldowns)` 打开「基础冷却」。[父页](../src/RatLab.Advanced/Settings/HostOptions.cs)的重置只作用于四个开关和屏息时长、屏息冷却、搬笼冷却。`[Match] MoveEmptyCage` 缺项时默认开启，升级保留已保存的关闭值。[子页](../src/RatLab.Advanced/Settings/SkillOptions.cs)单独重置 `ChefCd`、`ChefMidCd`、`ChefLargeCd`。

[开局候选](../src/RatLab.Advanced/Rules/JobDraw.cs)默认勾选全部 11 个鼠职和 8 个厨师流派。`[Rats] Tarot` 和 `[Chef] Gambler` 的详情页分别读写 `[Skills] TarotCooldown` 及 `GambleRange`、`GambleSeconds`、`GambleCooldown`。`GambleSeconds` 只调双方就绪后的揭碗时限，默认 6 秒。开场提示和鼠端松键都不延长时限。揭对放下碗后的追抓固定 2 秒。赌徒的冷却独立于三档基础冷却。房规快照只展示设置。

[抽牌概率](../src/RatLab.Advanced/Settings/TarotOptions.cs)由房主在塔罗师详情页设置，权重只供房主结算。活鼠按[本局牌率](ability-model.md#抽牌和猜碗)抽牌。首次死亡的塔罗师用原有幽灵操作，按本局天使概率尝试复活本人，不新增 API 事件。对局中，[翻牌结果](protocol.md#塔罗师抽牌)发给老鼠和幽灵，包括内鬼。内鬼也可受牌。所有收件人都看到抽牌者、受牌鼠和相关搭档的姓名。只有恋人配对双方看到两人的饱食度变化量。厨师不收牌，仍可收到「高塔」触发的原版地点警报。[猜碗阶段通知](protocol.md#赌徒猜碗)只送当事双方。原版仍同步三只碗、物权和占用关系。[放逐结算](protocol.md#cast)只通知原厨师，通关只提示回场，失败或有效超时才标回场点。这些通知由 Advanced 处理，API 不发布对应事件。天使牌使用原版幽灵复活流程。世界牌完成任务仍走[原版胜负检查](../src/RatLab.Advanced/TarotGoal.cs)。

**设置键与显示名分开维护。** v38 牧羊人的「报点后传送时限（秒）」继续读写 `[Skills] MoleSwapTenths`，原预设按十分之一秒保留，默认 30（3 秒）。[房间设置](../src/RatLab.Advanced/Settings/SkillOptions.cs) 仍用原词条键 `skill.mole-swap`。实际传送由 Advanced 按[本局报点](protocol.md#报点传送)结算，不调用放物或交换鼠身的接口。

### 模块报告与界面

[`LobbySync`](../src/RatLab.API/LobbySync.cs) 是 API 内部实现。插件作者请使用[开局模块查询](#查询开局模块)。更新插件版本时同步检查 BepInEx 元数据。六个联机插件的 `BepInPlugin` 版本均取自编译时的 `Panel.Version`。同批升级要一起替换，单独换 API 不会更新其他插件声明的版本。

[NativePanel](../src/RatLab.Config/NativePanel.cs)在客机通过 F8 或墙贴打开时临时隐藏本机暂停页的原菜单布局。关闭时还原该布局。普通暂停操作不会自动切换到房规页。没有可调选项时，API 和 Config 仍可提供大厅[模组状态](design.md#大厅房规与模组状态)。 首页差异摘要按房主清单逐项比较，单个玩家可能同时有缺项和错版。看见摘要时先查「模块详情」，再按[开局校验](#查询开局模块)判断具体玩法是否可用。

[HostOptions](../src/RatLab.Advanced/Settings/HostOptions.cs)在「职业与任务」首页依次提供「职业对抗」「老鼠职业」「厨师流派」「任务异化」。两个职业列表用 `Page` 直接打开，路径见[房规快照](protocol.md#大厅消息)。总开关和详情仍用 `Feature`。`[Match] Enabled` 与 `Tasks` 均默认开启，首页恢复默认只开启这两项，子页设置保留。

任务页中的 `[Match] RandomPhone` 默认开启，受 `Tasks` 与开局同版报告约束，和任务点换位分别保存。`[Match] GoalRelight` 默认开启，属于扩展任务池的四个候选之一。是否抽到由房主判定，客机从原版任务清单读取编号，从[进度帧](protocol.md#扩展任务进度)区分吹烛与点灯。[RoomSize](../src/RatLab.QoL/RoomSize.cs) 示范了人数上限为何由 QoL 在大厅生效。

## 设置入口为什么这样分

[Mod Menu 的配置入口](https://github.com/TerraformersMC/ModMenu#mod-config-screens)允许模组自己提供配置页面。[BepInEx ConfigurationManager](https://github.com/BepInEx/BepInEx.ConfigurationManager)示范了按值类型复用绘制控件。[Cloth Config 的示例](https://github.com/shedaniel/cloth-config/blob/v8/common/src/main/java/me/shedaniel/clothconfig2/ClothConfigDemo.java)把条目放进对应类别，每项保留自己的值、默认值和保存动作。Rat Lab 取这三个共同点，模组声明自己的范围，界面复用有限控件，用配置键串起显示、测试与更新。

[NeoForge 的配置类型](https://docs.neoforged.net/docs/1.21.5/misc/config/)有助于区分本机与服务器配置。[Xbox XAG 114](https://learn.microsoft.com/en-in/gaming/accessibility/xbox-accessibility-guidelines/114)强调让玩家知道当前在哪一层、点按后会发生什么。这里的做法是让客机复用房主提供的已选值和父页名，保留自己的导航与开关状态语言。客机不能调房规，鼠在任务中也不必打开开发配置文件。

采集失败时只略过对应模组，其余房规继续更新。相同模组连续失败只记一次警告，采集成功后重新计。真正打开页面时，绘制异常仍在结束当前绘制后抛出，便于开发者定位。不要靠隐藏控件实现联机授权，玩法仍由房主检查合法操作。

### 验证一次新接入

1. 加载插件，进入大厅，按 F8 或使用「模组设置」便签，核对该模组只有一个入口。转到子页，再按返回，应回到直接父页。
2. 分别点功能名和右侧开关。打开详情不改变开关。重置某个角色时，相邻角色和上一级的配置均不变。
3. 用另一端查看同一条目。房主改值，客机应更新。尝试反向点击，检查配置没有写入，且无编辑消息。
4. 开局后核对真正使用的值。退出大厅再入房或卸载模组后，旧页面不应仍然可编辑。跨模块和分页范例见[生命周期测试](../tests/RatLab.Smoke/LifecycleScenarios.cs)。
