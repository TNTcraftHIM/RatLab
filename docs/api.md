# Rat Lab Core API 扩展手册

**v1.0.0 接口。** 当前实现以本仓库源码为准，旧版实测范围见[验证记录](verification.md)。

大厅翻译的是用途。扩展引用程序集时使用 DLL 文件名，声明 BepInEx 依赖时使用 GUID。第三方插件只需要引用自己调用的接口。

| 大厅用途 | BepInEx 名称 | 依赖标识 | 程序集 |
| --- | --- | --- | --- |
| 核心接口 | Rat Lab Core API | `ratlab.api` | `RatLab.API.dll` |
| 模组设置 | Rat Lab Settings | `ratlab.config` | `RatLab.Config.dll` |
| 房间与救援 | Rat Lab Room & Rescue | `ratlab.qol` | `RatLab.QoL.dll` |
| 职业与任务 | Rat Lab Roles & Tasks | `ratlab.advanced` | `RatLab.Advanced.dll` |
| 地图与房间 | Rat Lab Maps & Rooms | `ratlab.rooms` | `RatLab.Rooms.dll` |

独立练习用 `Rat Lab Solo Practice`，不随联机插件加载。只注册房规时使用 `Panel.RegisterOptions`；设置界面由随包的设置插件绘制，不对外开放替换。登记第三方老鼠职业或厨师流派见[职业接口](#职业接口)。登记单项餐厅任务见[单任务接口](#单任务接口)。

## 发布后如何维护扩展

- 插件名和说明可以翻译。[BepInEx 的 GUID](https://docs.bepinex.dev/articles/dev_guide/plugin_tutorial/2_plugin_start.html) 用于依赖解析，请保持原有大小写和拼写。安装包中的 DLL 文件名也应保持稳定。
- 发布前用上一公开版的样例 DLL 直接加载一次，再对着新引用重编一次。分别看原有二进制能否加载、旧源码能否编译、事件次序和清理能否照常完成。第一次公开前，只能用现有样例和候选版建立基线。
- 给第三方实现的接口添加必需成员会影响已有实现。优先考虑独立的可选能力。确需改变签名时，写明受影响的实现、替代成员和是否需要重编。参见 [.NET 接口兼容性规则](https://learn.microsoft.com/en-us/dotnet/core/compatibility/library-change-rules)和[微软库兼容指南](https://learn.microsoft.com/en-us/dotnet/standard/library-guidance/breaking-changes)。
- 本地引用、配置文件和[联机协议](protocol.md)分开核对。BepInEx 的依赖下限只决定能否加载，不代替对局版本核对。若旧端无法正确理解新消息，在独立频道上演进，其他频道仍按原契约运行。

构建时用实际 DLL 对照[核心接口](../tests/RatLab.ContractCheck/RatLab.API.txt)清单。现有成员被移除、改名、改变默认参数，或给已有接口增加必须实现的成员时，先查调用方。新增可选成员不影响既有签名。对照新版本时，编译时依赖仍使用常量 `Panel.Version`，运行时读取 `Panel.RuntimeVersion`。

~~~powershell
$check = 'tests/RatLab.ContractCheck/bin/Release/net10.0/RatLab.ContractCheck.dll'
dotnet $check --check-api $apiDll
dotnet $check --list-api $apiDll
~~~

把 `$apiDll` 设为待检的 `RatLab.API.dll` 路径。`--list-api` 只列出候选成员。评审确认后再更新清单并重编检查器。不能仅凭签名无变化认定旧插件在新游戏中能运行。

v57 首次公开前调整了四个成员。内测插件需在新版 API 上重新编译。`Present` 改为 `ConnectedClientCount`，指已连接的客户端数。`AllHave` 改为 `AllClientsReportModule`，核对已收到的版本报告。`Register` 和 `Unregister` 明确限定为视图注册与解除。以上改名不改变房规配置键或消息格式。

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

有补丁的模块可在 `Awake` 调用 [`PluginPatches.Install(this, id, register, unregister, dependency)`](../src/RatLab.API/PluginPatches.cs)。`id` 使用本插件 GUID，后三个参数可省略。安装时先核对 API 和可选依赖的有效实例，随包的五个插件还要和 API 同版，补丁全部装好后才运行 `register`。若安装失败，停用本插件并尝试撤回自身补丁。登记已开始时还会调用 `unregister`。正常卸载仍由插件退订和清理，注销方法应允许重复调用。

## 房主对局事件

[Round](../src/RatLab.API/Round.cs) 只发布房主普通对抗的事件。用具名方法在 `Awake` 里订阅，在 `OnDestroy` 里逐一退订。插件自己安装的 Harmony 补丁按自己的插件 ID 移除，示例见 [QoL](../src/RatLab.QoL/Plugin.cs)。

| 接口 | 调用时机与用途 |
| --- | --- |
| `Round.Started` · `Action<GameManager>` | `InitializeWorld` 完成后，按实际角色初始化本局状态。此时厨师已选定，笼子引用可能还没就绪 |
| `Round.Id` | 每次有效开局先加一再通知。局号只在本机有意义，跨端同步另用会话标识 |
| `Round.Active` | 本局已开始，仍是原来的房主、游戏和网络实例，且普通对抗仍在进行。客机始终为 `false` |
| `Round.ControlledPlayer(clientId)` | 在进行中的对局里，房主可查询在线玩家本人拥有且正在控制的已生成角色。客机、离线玩家或没有匹配角色时返回 `null`。合作与派对也可查询，限定普通对抗的动作需另查 `Round.Active` |
| `Round.Taunted` · `Action<RatController>` | 房主在原版嘲讽计时归零后、执行 `TauntClientRpc` 前通知。只认在线玩家当前控制、未昏迷或死亡的鼠。被抱时仍可嘲讽。每名玩家每帧最多一次。登记过的主动鼠职按下技能键改走 [`Press`](protocol.md#press)，被抱时未放开 `Held` 的职业及普通鼠仍通过此事件计入挣扎 |
| `Round.Ended` · `Action` | 清理旧局后开始通知。回调中 `Round.Active` 已为 `false`，`Round.Id` 仍是旧局号，嘲讽去重、抓取保护与 `Round.Occupy` 占用均已清空。游戏对象可能已销毁，在此释放插件自己的引用与订阅 |
| `Round.Occupy(PlayerController player)` · `IDisposable` | 房主在普通对抗（`Round.Active`）中把一具身体标记为「此刻不归他管」（`Situation.Away`，如老鼠乘上载具）。释放返回的 `IDisposable` 句柄前，它放不了职业技能，别的职业也选不中它；多处同时占着时，全部释放才还回去。传入 `null` 抛 `ArgumentNullException`；非房主、非对抗或身体已销毁时返回空句柄且什么都不做。忘了释放的会在 `Round.Ended` 前统一清空（迟到的 `Dispose()` 不影响下一局）。客机端的 `Situation.Away` 由 `RatLab.Advanced` 在「职业对抗」开启时同步，未装 `RatLab.Advanced` 或关闭职业对抗时只有房主看得到 `Away`；此外原版厨师抓取（`Capture.PickUp`）不检查 `Situation.Away`，身体留在场内可触及时需由插件自行挪开/关闭拾取碰撞体或在被抓时下车。见 [`Round.Roles.cs`](../src/RatLab.API/Round.Roles.cs) 与 [VehicleBase](../examples/VehicleBase/README.md) |
| `Round.SituationOf(PlayerController player)` · `Situation` | 查询身体此刻的情形（见 [`Situation`](#situation)）。房主和客机都能查；`player` 为 `null`、已销毁或未生成时返回 `Situation.None`。以后会加新的情形，只按位测试自己关心的标志位，不要把整个返回值直接与 `Situation.None` 比较 |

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

旧开发包的 Map Loader 和 Map Notes 示例已经移除。当前公开接口不提供场景快照、布局文件导入或联机地图注册。需要跟踪对局的插件可订阅[房主对局事件](#房主对局事件)，在结束时释放本局引用。

### 谁接管本局任务

替换整组对局目标的插件可在已加载的插件实例上实现 [`IGoalOverride`](../src/RatLab.API/IGoalOverride.cs)。[`Round.GoalsReplaced(bool preview)`](../src/RatLab.API/Round.cs) 只查询当前有效且已启用的实例，任一实现返回真即成立。两个只读属性分别回答以下问题。

| 查询 | 读取 | 使用时机 |
| --- | --- | --- |
| `Round.GoalsReplaced(preview: true)` | `Selected` | 设置页预览。若已选择由其他插件接管整组目标的玩法，提示本局将暂停职业对抗和任务异化，保留房主预设 |
| `Round.GoalsReplaced(preview: false)` | `Active` | 房主在 `Round.Started` 查询当前对局是否实际接管。随包的餐厅扩建、隔断和重排均保留原版目标 |

实际查询要求 `Round.Active`，因此客机和失效局返回假。需要让其他模块在开局时避让的扩展，应在 `Started` 前确定接管结果，离场时撤销。预览可在绘制与采集时多次调用，不能据此改写其他模块的配置。该接口本身不发送网络消息。

### 跟随原餐厅的布局

随包的 Rooms 如何把餐厅机关与摆位对齐，见[内部布局约定](architecture.md#跟随原餐厅的布局)。外部插件不能使用这些内部接口注册地图。

## 抓取与挣脱

[Capture](../src/RatLab.API/Capture.cs) 默认让原版处理抓取。需要保护的房主插件在 `Round.Started` 调用 `Capture.GuardThisRound()`。保护只持续到当局结束。

| 接口 | 行为 |
| --- | --- |
| `Capture.GuardThisRound()` | 抓取时核对目标和空手状态，放下或送笼时核对双方持有关系，拒绝迟到的请求 |
| `Capture.TryEscape(rat, disarmSeconds, safeSeconds)` | 核对双方后调用原版放下。双方均已解绑才返回 `true`，同时启用当局保护，按两个参数分别限制厨师再次抓取、保护刚挣脱的鼠。时间均为秒 |
| `Capture.BlockGrabs(chef, seconds)` | 开启保护后暂停该厨师的新抓取。不会放下已有目标，较短的请求也不会缩短禁抓时间 |
| `Capture.BlockSecondsLeft(chefId)` | 返回该厨师剩余禁抓秒数。保护未启用、已到期或对局失效时返回 0 |

原版 `CanDropVar` 控制厨师手动放下。[Advanced](../src/RatLab.Advanced/Jobs.cs) 通过 `Round.Taunted` 处理[被抱挣扎](protocol.md#被抱挣扎)。魔术师换位优先。其余情况每两次有效按键拉扯一次。格斗家同一次被抱达到本局按键门槛时，才调用 `Capture.TryEscape`。成功挣脱后启动挣脱自己的冷却、厨师眩晕和厨师免疫，爆发另有一份冷却。普通拉扯不触发放手。

**猜碗保留原版抓取。** [揭碗](../src/RatLab.Advanced/BowlProps.cs)走物品拾取。揭对并放下碗后，厨师须重新对准原鼠抓取，仍受 `Capture` 保护。房主确认 `HeldRat` 与 `HeldByVar` 后，厨师抱着鼠回场。角色的控制人不变。

**机器厨师扣住鼠时不会建立真人抓持。** [Sentry](../src/RatLab.Advanced/Sentry.Hold.cs) 只跟踪本轮被扣的身体。真人空手接手仍走原版抓取与 `Capture` 检查，双方持有一致后才撤回机器厨师。机器扣留和地夹扣留均不计送笼。

**送笼次数由 Advanced 维护。** [CageHunger](../src/RatLab.Advanced/CageHunger.cs) 在 `Capture` 核对双向持有关系后，跟踪真人厨师送笼和鼠身是否实际到达。仅关门、放手、交换位置或计分都不足以确认送笼。按玩家的本条命累计，内鬼也适用。法阵复活、天使复活或[借尸还魂](protocol.md#通灵师归位与还魂)成功后清除本人记录。主动归位、生前借尸、离笼和普通救醒均保留次数。倍率只影响本人的自然饱食消耗，见[状态帧](protocol.md#frame)。

通灵师死后控制原版幽灵。房主用 `Round.ControlledPlayer(clientId)` 查询当前身体。还魂由 Advanced 处理，幽灵按键不触发鼠身的 `Round.Taunted`，复活也不会重新触发 `Round.Started`。

**策反保留原版抱持。** [牧羊人](../src/RatLab.Advanced/Shepherd.cs) 在房主确认双方控制权、双向抱持和笼外对手后更新内鬼身份。成功后仍抱着这只鼠，由厨师按原版交互键放手。策反不调用 `Capture.TryEscape`。[职业恢复、报点冷却和死亡](protocol.md#重新策反)沿用现有状态帧。

**傀儡师的挡抓由 Advanced 处理。** [Puppet.TryCatch](../src/RatLab.Advanced/Puppet.cs) 在 `Capture` 等前缀放行后处理。厨师抓到鼠替身就抱走替身，抓到披物的鼠则由 [PropPickup](../src/RatLab.Advanced/PropPickup.cs) 把同一件原物交给厨师。转抓或交接失败都不改抓本体。躲在普通碗下时只能先拿碗。若带着鼠替身，揭碗后配对仍在，厨师须空手才能再抓。

以上三种动作成功后仅傀儡师获得脱身加速，均不调用 `Capture.TryEscape`。各端根据同一条 [`Effect` 事件（`Cast`）](protocol.md#cast)绘制欺诈师的[假碗](protocol.md#碗下分身)，不产生可交互的物品或新的 API 事件。

<a id="任务接口"></a>

## 单任务接口

给餐厅扩展任务池加一个候选，用 [`Tasks.Register(BaseUnityPlugin plugin, TaskInfo info)`](../src/RatLab.API/Tasks.cs)。在插件 `Awake` 登记，保存返回的 `IDisposable`，卸载时释放。登记时会复制 [`TaskInfo`](../src/RatLab.API/TaskInfo.cs)。可参考[叼打火机回窝](../examples/BringALight/BringALightPlugin.cs)。要接管整组目标，见 [`IGoalOverride`](#谁接管本局任务)。

| 登记内容 | 约定 |
| --- | --- |
| `name` | 插件内唯一，1～63 个小写英文字母、数字或连字符。发布后保持 GUID 和任务名稳定，两者共同决定[任务编号](protocol.md#外部任务编号) |
| `words` | `TextTable` 提供 `<name>` 短标题、`<name>.detail` 详情和 `<name>.complete` 完成提示。每个非空完成译文都要能用 `{0}` 填入玩家名 |
| `Logic` | 必填。房主只为最终抽中的任务创建本局的 [`TaskLogic`](../src/RatLab.API/TaskLogic.cs) |
| `CanOffer` | 可选。房主抽签前只读检查场景条件，返回 `false` 就跳过。省略时不另查场景 |
| `ExclusiveGroups` | 可选。声明不可与其他任务共用的资源。任一组名相同就不同时抽入，备用位也计算。组名区分大小写，字符和长度限制与插件 GUID 相同 |
| `Nearest`、`Location` | 可选。各端查找距离观察者最近的目标组件，找不到返回 `null`。侦察时可能每帧调用，避免反复扫描全场。地点默认为 `Location.None`，短清单省略地点，任务书按多地点显示 |

需要独占原版物品时，组名沿用它的 `ItemId`，例如 `lighter`。会耗尽火源的任务还应声明 `ratlab.fire`，避免和「回头点灯」「烧厕纸团」同局。打火机送到鼠窝后仍可取用，示例无需独占。框架不推断库存，也不会替作者决定物品是否能共用。

[房规页](../src/RatLab.Advanced/Settings/HostOptions.cs)为每项任务提供开关，保存在作者插件的 `[Task.<name>] Enabled`，默认开启。房主打开「任务异化」与「扩展任务池」后，勾选项还须通过[版本和任务集合核对](protocol.md#外部任务编号)才有机会入选。同版插件若登记的任务不同，只跳过这个插件的任务。

房主在抽中时构造规则，备用任务这时还未揭晓。若靠事件累计进度，在事件回调中先检查 `TaskLogic.CanProgress`，为假就忽略这次事件。若只需判断当前状态，直接实现 `TryComplete(GameManager game, out PlayerController completedBy)`。房主在 [`ServiceTask.Tick`](../src/RatLab.Advanced/ServiceTask.cs) 里轮询已揭晓且未锁定的任务。完成时返回 `true` 并给出完成者。原版检查胜负时读取缓存结果，负责扣星和记分。

[`Logic` 创建失败](../src/RatLab.Advanced/ServiceTask.External.cs)时，该位置保留加入外部候选前的结果。若 `TryComplete` 抛出异常，该槽仍是这项未完成的任务，房主就换回原槽的原版任务，不扣星、不记分。

原版确认完成后，房主在轮询时就调用 `TaskLogic.Dispose()`，包括塔罗师「世界」代为完成的情况。判定出错、任务被替换或退场时也会释放规则实例。在这里退订事件、收回临时物件。

## 职业接口

`RatLab.API` 命名空间公开了 11 个类型用于登记第三方老鼠职业与厨师流派，自带职业走同一入口。设计背景与兼容边界见[职业接口设计稿](role-api.md)；独立外部示例见 [PepperRat](../examples/PepperRat/README.md)（鼠方主动）、[BellChef](../examples/BellChef/README.md)（厨师流派）以及演示 `Round.Occupy` 与嵌套设置页的 [VehicleBase](../examples/VehicleBase/README.md) + [CheeseCart](../examples/CheeseCart/README.md)。

### `Roles` 与登记校验

[`Roles`](../src/RatLab.API/Roles.cs)（`public static class Roles`）是老鼠职业与厨师流派的统一登记入口。

- `public static IDisposable Register(BaseUnityPlugin plugin, RoleInfo role)`：在插件 `Awake` 中调用。`plugin` 传 `this`，其 `GUID` 与 `role` 名称拼成唯一标识 `<GUID>.<name>`；`role` 在登记时会复制一份，之后再修改原对象不生效。返回的 `IDisposable` 释放即注销（对局中注销的职业用到本局结束）。未安装「职业与任务」（`RatLab.Advanced`）时登记照样成功，只是无人抽签。
- **空值与异常**：`!plugin` 抛 `ArgumentNullException(nameof(plugin))`；`role == null` 抛 `ArgumentNullException(nameof(role))`。任何校验失败或同插件内重名都会一次性汇总全部问题并当场抛 `ArgumentException`，不留下半份注册或配置键。
- **自动大厅核对**：调用过 `Roles.Register` 的插件会自动加入大厅模块清单，无需再标注 `[LobbyModule]`。若房内有人未安装该插件或版本不一致，该插件的职业本局不进抽签，其余职业照常运行。
- **配置保存**：设置自动绑定在作者自己的 `plugin.Config` 中，节名为职业名，包含开关 `Enabled`（默认 `true`）及全部已登记 `RoleNumber` 的键（按 `Cooldown`、`Duration`、`Reserve.Seconds`、`Reserve.Rest`、`Reserve.Refill`、`Numbers` 顺序，存除以 `scale` 前的整数及范围约束）。卸载插件不在 Rat Lab 配置文件留残留。
- **登记校验规则（[`RoleCheck`](../src/RatLab.API/RoleCheck.cs)）**：
  - 插件 GUID 长度不超过 `64` 字符（大厅清单上限）。
  - 职业名和每个 `RoleNumber` 键名须非空，且只允许小写 `a-z`、`0-9` 和连字符 `-`。职业名最多 `63` 个字符，`MinRats` 至少为 `1`。
  - 数值键不能使用保留名 `key`、`target`、`distance`、`use`、`tip`、`note`、`card`，且在 `Cooldown`、`Duration`、`Reserve` 三项与 `Numbers` 之间不得重复；`Numbers` 中不得包含 `null`。`cooldown` 只能用作 `Cooldown` 那一项的键名，因为文案里的 `{cooldown}` 指冷却。
  - `!Passive`（主动职业）必须提供 `Logic`；`Passive` 为 `true` 时不可设置 `Cooldown`、`Duration`、`Reserve` 或 `OwnCooldown`；设置了 `Reserve` 时不可再设置 `Cooldown`、`Duration` 或开启 `OwnCooldown`。
  - 每个 `RoleNumber` 须满足 `min < max`、`min <= initial <= max`、`step >= 1`、`scale` 在 `1` 到 `1000` 之间，且 `initial - min` 与 `max - min` 均为 `step` 的整数倍。`Cooldown`、`Duration` 和 `Reserve.Rest` 的 `min` 不得小于 `0`。
  - 使用 `Reserve` 时，`seconds`、`rest`、`refill` 均不得为 `null`，`refill.Min >= 1`，`minStart > 0 && minStart * seconds.Scale <= seconds.Min`，且 `minSpend >= 0`。
  - `words` 不得为 `null`。词表（`RatLab.<表名>.tsv`）必须包含 `<name>`、主动职业的 `<name>.use` 和每个已登记数值的 `<name>.<键名>`。`<name>.tip` 和 `<name>.note` 可选。`note` 是设置页顶上的说明，不允许用占位符。
  - 登记时逐语言检查 `<name>` 与 `<name>.*` 行内的 `{[A-Za-z]...}` 占位符。可用 `{key}`、`{target}`、`{distance}`、已登记数值键、共享冷却厨师的 `{cooldown}` 以及游戏输入名 `{Sprint}`、`{Jump}`、`{Prone}`、`{Taunt}`、`{Interact_Use}`、`{Interact_Use_2}`、`{Interact_LMB}`、`{Interact_RMB}`。未知占位符会导致登记失败。`{target}` 和 `{distance}` 在 `RoleView.Hint()` 的提示中填入。

### `RoleSide` 与 `RoleDuty`

- `public enum RoleSide`（[`RoleSide.cs`](../src/RatLab.API/RoleSide.cs)）：职业所属阵营，仅含 `Rats`（鼠方）与 `Chef`（厨师方），以后不会新增第三阵营。
- `public enum RoleDuty`（[`RoleDuty.cs`](../src/RatLab.API/RoleDuty.cs)）：老鼠抽签时的配队定位（尽量每类各抽一名，厨师不看；以后可能加值）：
  - `Vanguard`：先锋，正面牵制厨师。
  - `Ranger`：游侠，靠机动和情报活下来。
  - `Support`：支援，帮队友或妨碍厨师。

### `RoleInfo`

[`RoleInfo`](../src/RatLab.API/RoleInfo.cs)（`public sealed class RoleInfo`）是交给 `Roles.Register` 的登记表；只有构造函数两项必填，主动职业还须提供 `Logic`。

- 构造函数：`public RoleInfo(string name, TextTable words)` — `name` 为 `a-z`/`0-9`/`-`，同插件不重复且兼作配置节名，发布后不要改名；`words` 须含必需词条键。

| 属性 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `Side` | `RoleSide` | `RoleSide.Rats` | 给老鼠还是给厨师 |
| `Duty` | `RoleDuty` | `RoleDuty.Support` | 老鼠配队定位，厨师不看 |
| `MinRats` | `int` | `1` | 开局至少几只鼠才抽（普通鼠也算，中途离开不重算） |
| `Repeatable` | `bool` | `false` | 同一局能否发给多只鼠，厨师不看 |
| `Passive` | `bool` | `false` | 无按键和冷却；仍可写 `Logic`，但 `RoleLogic.Active` 始终为 `false` |
| `Cooldown` | `RoleNumber` | `null` | 冷却（秒），从放成起算。主动且未用 `Reserve` 的厨师不填则用房主调的通用冷却，老鼠、被动职业或 `Reserve` 职业不填则无冷却 |
| `OwnCooldown` | `bool` | `false` | 冷却由规则自管：冷却中仍会调 `OnUse`，放成后不自动计时，须自行写 `Wait` |
| `Duration` | `RoleNumber` | `null` | 持续时间（秒），不填为瞬发 |
| `Reserve` | `RoleReserve` | `null` | 用储备代替 `Cooldown` 和 `Duration`；填了它就不能再填那两项或开启 `OwnCooldown` |
| `Numbers` | `IReadOnlyList<RoleNumber>` | `Array.Empty<RoleNumber>()` | 额外供房主调的数值，按顺序排在设置页；已用于冷却、持续或储备的无需重复写入 |
| `AllowWhile` | `Situation` | `Situation.None` | 从默认阻挡的情形里放开哪些位 |
| `BlockWhile` | `Situation` | `Situation.None` | 在默认阻挡之外额外挡哪些位 |
| `Logic` | `Func<RoleLogic>` | `null` | 为每名抽到的玩家每局新建一份规则，只在房主端调用；主动职业必填 |
| `View` | `Func<RoleView>` | `null` | 为抽到职业的本人每局新建一份画面，只在其本人电脑调用 |
| `Received` | `Action<RoleSignal>` | `null` | 收到 `RoleLogic` 发来的通知时，在接收端调用一次 |

### `RoleNumber` 与 `RoleReserve`

- **`public sealed class RoleNumber`**（[`RoleNumber.cs`](../src/RatLab.API/RoleNumber.cs)）：房主在设置页可调的一个整数，存在作者配置文件里；登记时核对范围，开局锁定且本局不变。通过 `RoleLogic.Number`、`RoleView.Number` 或 `RoleSignal.Number` 读出除以 `scale` 后的 `float` 值。
  - `public RoleNumber(string key, int initial, int min, int max, int step = 1, int scale = 1)`
    - `key`：配置键名及词表 `<职业名>.<键名>` 后半段（`a-z`/`0-9`/`-`，发布后别改）。
    - `initial`、`min`、`max`：默认值、最小值与最大值，均为除以 `scale` 之前的整数。
    - `step`（默认 `1`）：滑条每格步进。
    - `scale`（默认 `1`）：存储整数除以 `scale` 才是实际值（如 `10` 表示十分之一）。更改 `scale` 必须换键名，否则旧设置会读错。
- **`public sealed class RoleReserve`**（[`RoleReserve.cs`](../src/RatLab.API/RoleReserve.cs)）：边用边耗、停用后慢慢回充的储备机制，用于代替 `Cooldown` 和 `Duration`，开局满额。
  - `public RoleReserve(RoleNumber seconds, float minStart, float minSpend, RoleNumber rest, RoleNumber refill)`
    - `seconds`：装满能用几秒。
    - `minStart`：至少剩几秒才能发动。
    - `minSpend`：每次发动至少扣几秒，提前收招也照扣。
    - `rest`：收招后等几秒才开始回充。
    - `refill`：每补回 1 秒需要等几秒。

### `Situation`

[`Situation`](../src/RatLab.API/Situation.cs)（`[Flags] public enum Situation`）表示一具身体此刻的情形，可以同时包含多项。未来可能新增值，判断时只按位测试关心的位，不要把整个值直接与 `Situation.None` 比较。昏迷不在枚举中，昏迷时任何职业都无法发动。

| 标志 | 值 | 含义 | 老鼠默认 | 厨师默认 |
| --- | ---: | --- | --- | --- |
| `None` | `0` | 无特殊情形 | — | — |
| `Held` | `1` | 被厨师抱着 | 挡 | 不挡 |
| `Caged` | `2` | 在笼子里 | 挡 | 不挡 |
| `Trapped` | `4` | 被鼠夹夹住或被守望者扣住 | 挡 | 不挡 |
| `Busy` | `8` | 正在读条（免得误按打断手上的事） | 挡 | 不挡 |
| `Tunnel` | `16` | 在鼠洞口或正在穿洞 | 不挡 | 不挡 |
| `Covered` | `32` | 躲在碗下或容器里 | 不挡 | 不挡 |
| `Carrying` | `64` | 老鼠叼着东西，或厨师抱着鼠、拿着东西 | 不挡 | 挡 |
| `Airborne` | `128` | 离地 | 不挡 | 不挡 |
| `Ghost` | `256` | 死后变成幽灵。放开 `Ghost` 后，默认仅在首次死亡后能成功一次。开发版（未发布）的[内置塔罗师](role-api.md#什么时候不能放)另有独立冷却 | 挡 | 不挡 |
| `Away` | `512` | 身体此刻不归本人管（被 `Round.Occupy` 或 `RoleLogic.Occupy` 占用；仅在装有 `RatLab.Advanced` 且开启职业对抗时同步给客机，原版厨师抓取不检查此位） | 必挡 | 必挡 |

首次按下时的实际阻挡集合为 `((默认阻挡 & ~AllowWhile) | BlockWhile) | Situation.Away`（[`RoleGate`](../src/RatLab.Advanced/Roles/RoleGate.cs)）：`Away` 写进 `AllowWhile` 也不会放开；生效期间再按走 `OnAgain`，不再检查此表。生效期间若遇到眩晕、死亡、被其他职业/插件 `Occupy`，或命中 `(Held | Caged) & ~AllowWhile`，地基会自动收招；踩夹、进碗、读条与厨师抱起鼠不会自动收招。主动职业放开 `Held` 时，被抱按下先试技能，返回 `false` 才记为拉扯。

### `RoleLogic`

[`RoleLogic`](../src/RatLab.API/RoleLogic.cs)（`public abstract class RoleLogic`）承载职业规则，**只在房主电脑上运行**，每名抽到的玩家每局一份实例（状态写成普通字段即可，下局自然清空）。除 `SituationOf` 外的受保护辅助成员仅在 `OnStart` 到 `OnEnd` 期间已连接时可用，在构造函数或断连后调用抛 `InvalidOperationException`。此处抛出非 `OutOfMemoryException` 异常时，地基记录日志并立刻收尾（先 `OnStop`、再 `OnEnd` 并释放全部占用），该玩家本局变为无职业，对局与其余玩家继续。

| 成员 | 签名 | 说明 |
| --- | --- | --- |
| 公开属性 | `public PlayerController Player { get; }` | 此刻控制的身体，可能是幽灵；断线或尚未开始时为 `null` |
| 公开属性 | `public RatController Rat { get; }` | 活着的鼠身（非 `Dead`），否则为 `null`；复活后指向新身体 |
| 公开属性 | `public ChefController Chef { get; }` | 厨师身体，否则为 `null` |
| 公开属性 | `public bool Active { get; }` | 技能是否正在生效；被动职业始终为 `false` |
| 受保护属性 | `protected float Left { get; set; }` | 剩余持续秒数。可在 `OnUse` 中写入以覆盖默认 `Duration`，写 `float.PositiveInfinity` 表示持续至手动 `Stop()` 或被打断；`OnStop` 中读到停下时的剩余值（`0` 为耗尽，`> 0` 为提前停下），出 `OnStop` 后归零。被动或 `Reserve` 职业不可写（抛 `InvalidOperationException`），写 `NaN` 抛 `ArgumentException`，负数钳制为 `0` |
| 受保护属性 | `protected float Wait { get; set; }` | 冷却剩余秒数，可加减。写成 `float.PositiveInfinity` 表示本局不能再放，适合一局一次的技能。被动或 `Reserve` 职业不可写（抛 `InvalidOperationException`），写 `NaN` 抛 `ArgumentException`，负数钳制为 `0` |
| 受保护属性 | `protected float Cooldown { get; }` | 本局冷却值（秒）；主动且未用 `Reserve` 的厨师未填 `Cooldown` 时为按开局鼠数算好的通用冷却，其余未填时为 `0` |
| 受保护方法 | `protected float Number(RoleNumber number)` | 读取本局已除以 `scale` 的数值；只能读自己登记过的 `RoleNumber`，否则抛 `ArgumentException` |
| 受保护方法 | `protected Situation SituationOf(PlayerController player)` | 查询身体此刻的情形，同 `Round.SituationOf(player)` |
| 受保护方法 | `protected void Occupy(PlayerController player)` | 拉走并占用一具身体，在 `Release` 或 `OnEnd` 前别的职业选不中它，它也放不了技能；拉自己不会导致自己收招。`player is null` 抛 `ArgumentNullException` |
| 受保护方法 | `protected void Release(PlayerController player)` | 归还 `Occupy` 占用的身体；未占过或已不在场时无操作。`player is null` 抛 `ArgumentNullException` |
| 受保护方法 | `protected void Say(string key)` | 按本人语言在其左下角显示词表中的一行，`{key}`、游戏输入名（如 `{Jump}`）、`{<数值键>}` 与共享冷却厨师的 `{cooldown}` 自动换成本局值；词表缺键时在房主端抛 `ArgumentException` |
| 受保护方法 | `protected void Refuse(string key)` | 在 `OnUse` 里没放成时告诉本人为什么，写词表中的一行，技能条同时抖一下；写完照常返回 `false`。只给房主才知道的原因用，本人电脑上看得出来的写在 `Blocked`。词表缺键时在房主端抛 `ArgumentException` |
| 受保护方法 | `protected void Stop()` | 提前收招，当场同步调用 `OnStop()`；未生效时什么都不做 |
| 受保护方法 | `protected void SignalSelf(byte code)` / `SignalSelf<T>(byte code, in T data) where T : unmanaged` | 通知本人（先到 `RoleInfo.Received`，再到其 `RoleView.OnReceive`）；泛型重载最多附带 `256` 字节，超限抛 `ArgumentException` |
| 受保护方法 | `protected void SignalTo(PlayerController player, byte code)` / `SignalTo<T>(PlayerController player, byte code, in T data) where T : unmanaged` | 通知一名玩家。`player is null` 抛 `ArgumentNullException`；已不在场的玩家与无客户端的机器厨师直接丢弃不报错；泛型重载上限 `256` 字节，超限抛 `ArgumentException` |
| 受保护方法 | `protected void SignalAll(byte code)` / `SignalAll<T>(byte code, in T data) where T : unmanaged` | 通知房里每个人（含本人与厨师）；泛型重载上限 `256` 字节，超限抛 `ArgumentException` |
| 虚钩子 | `protected virtual void OnStart() { }` | 抽到职业后调一次（厨师在选定流派后）；此时全员已收到本局数值，可发通知。复活不再调 |
| 虚钩子 | `protected virtual bool OnUse(in RoleUse use) => true;` | 按下技能键且冷却就绪、情形允许时调用；返回 `false` 表示未放成，不进冷却 |
| 虚钩子 | `protected virtual void OnAgain(in RoleUse use) { }` | 生效期间再次按键时调用；默认无反应，提前收招请调 `Stop()` |
| 虚钩子 | `protected virtual void OnReceive(in RoleSignal signal) { }` | 收到本人 `RoleView.Send` 发来的操作；内容来自客机，须在房主端自行核对 |
| 虚钩子 | `protected virtual void OnTick() { }` | 从 `OnStart` 之后到 `OnEnd` 之前每帧调用一次，未生效时与被动职业也会调用 |
| 虚钩子 | `protected virtual void OnStop() { }` | 生效过之后停下时调用一次（耗尽、主动 `Stop()` 或被打断） |
| 虚钩子 | `protected virtual void OnEnd() { }` | 职业结束时调用且仅调用一次（对局结束、断线、被换走或出错）；仍在生效的先调 `OnStop()`，并自动归还全部 `Occupy` |

### `RoleView`

[`RoleView`](../src/RatLab.API/RoleView.cs)（`public abstract class RoleView`）负责本人电脑上的手感和画面，**只在抽到职业的本人电脑上运行**，每局一份。此处无法直接读取 `RoleLogic` 字段，状态同步须由 `RoleLogic` 发通知。除 `SituationOf` 外的受保护辅助成员仅在 `OnStart` 到 `OnEnd` 期间已连接时可用，在构造函数或断连后调用抛 `InvalidOperationException`。`RoleView` 或 `RoleInfo.Received` 抛出非 `OutOfMemoryException` 异常时，只停掉本机该职业的自定义画面（本局不再重试），技能条与房主端规则照常运行。

| 成员 | 签名 | 说明 |
| --- | --- | --- |
| 公开属性 | `public PlayerController Player { get; }` | 自己此刻控制的身体，可能是幽灵；尚未开始时为 `null` |
| 公开属性 | `public RatController Rat { get; }` | 自己活着的鼠身，否则为 `null` |
| 公开属性 | `public ChefController Chef { get; }` | 自己是厨师时的身体，否则为 `null` |
| 公开属性 | `public bool Active { get; }` | 技能正在生效，以房主状态为准 |
| 公开属性 | `public float Left { get; }` | 还能持续几秒（只读，与规则端同步） |
| 公开属性 | `public float Wait { get; }` | 冷却还剩几秒（只读，与规则端同步） |
| 公开属性 | `public Situation Situation { get; }` | 自己此刻的情形，同 `Round.SituationOf(Player)` |
| 公开属性 | `public float Boost { get; set; }` | 自己的水平推力加成（如 `0.35f` 表示 `+35%`）；换职业或结束时自动归零 |
| 受保护方法 | `protected Situation SituationOf(PlayerController player)` | 查询任意身体此刻的情形，同 `Round.SituationOf(player)` |
| 受保护方法 | `protected float Number(RoleNumber number)` | 读取本局已除以 `scale` 的数值（只能读自己登记过的） |
| 受保护方法 | `protected void Say(string key)` | 在本机左下角显示词表中的一行，自动替换 `{key}`、游戏输入名、`{<数值键>}` 与共享冷却厨师的 `{cooldown}`；词表缺键时抛 `KeyNotFoundException`（由地基拦截并停用本机画面） |
| 受保护方法 | `protected void Send(byte code)` / `Send<T>(byte code, in T data) where T : unmanaged` | 发给自己的 `RoleLogic.OnReceive`，用于技能键以外的操作；泛型重载上限 `256` 字节，超限抛 `ArgumentException` |
| 受保护方法 | `protected PlayerController Nearest(float degrees, float metres, Func<PlayerController, bool> fits)` | 准星周围 `degrees` 度以内、`metres` 米以内、无墙/门遮挡且满足 `fits` 的其他玩家中取夹角最小者，没有返回 `null`；跳过处于 `Situation.Away` 的玩家；夹角自镜头算，距离按双方 `CharacterController.transform.position` 算（与 `OnUse` 一致） |
| 虚钩子 | `protected virtual void OnStart() { }` | 抽到职业且本局数值到达后调用一次 |
| 虚钩子 | `protected virtual void OnReceive(in RoleSignal signal) { }` | 收到自己 `RoleLogic` 发来的通知，调用时机在 `RoleInfo.Received` 之后 |
| 虚钩子 | `protected virtual void OnTick() { }` | 每帧调用一次，未生效时也调用 |
| 虚钩子 | `protected virtual void OnEnd() { }` | 职业结束或切换时调用一次，用于收掉自定义画面与声音 |
| 虚钩子 | `protected virtual NetworkObject Target() => null;` | 返回此刻按键会选中的对象（每帧问一次用于亮轮廓，按下瞬间随 `RoleUse.Target` 发给房主） |
| 虚钩子 | `protected virtual bool OnAim(bool held) => false;` | 按住技能键瞄准、松开才放。按下和按着的每一帧以 `true` 调，在 `OnTick` 之后，预览画在这里；松开、作废或职业结束时以 `false` 再调一次，返回值不看。按下那一帧返回 `false` 就照常一按就放；返回 `true` 就等松开才调 `OnPress`，眼位和准星取松开那一刻的。按着时返回 `false`、情形或冷却不再允许、或抛异常，这一下作废，要重新按 |
| 虚钩子 | `protected virtual bool OnPress(ref NetworkObject target) => true;` | 自己按下技能键的那一刻，在发给房主之前调；画面和声音在这里放，规则仍由 `OnUse` 判断。只在这一下会发给房主时才调：情形不允许或还在冷却时不调，`OwnCooldown` 的职业冷却中也调，生效期间再按、放开 `Held` 的职业被抱着时按也调，`Blocked` 有原因时照样调。`target` 进来时是 `Target()` 选中的，可以换成别的或 `null`。返回 `false` 就不发，房主不知道按过，开局三选一也不会因此选定。抛异常时停用本机画面，这一下仍按原 `Target()` 照常发出（异常前对 `target` 的改写不生效） |
| 虚钩子 | `protected virtual string Blocked() => null;` | 自定义施放限制，返回原因的词表键，能放返回 `null`；只管本地显示，规则须在 `OnUse` 再判一次。原因写在技能条上面一行，右侧先写 `Status`，没有才写「不能用」。情形不允许、冷却中与生效期间排在它前面，`OwnCooldown` 的职业生效中照样问它 |
| 虚钩子 | `protected virtual string Hint() => null;` | 返回技能条上方提示的词表键。只写当前该按什么或别处看不到的情况。返回 `null` 时不会自动补 `<名字>.use`。提示会填入 `{key}`、游戏输入名、`{<数值键>}` 和共享冷却厨师的 `{cooldown}`。`{target}` 显示选中的玩家名或物品名。`{distance}` 显示本人到选中玩家的直线距离，按米保留一位小数，词表可写成 `{distance} 米`。选中物品或无法取得玩家距离时，含 `{distance}` 的整条提示会隐藏。`Reserve` 职业未生效且储备未满时，回充倒计时会覆盖提示。 |
| 虚钩子 | `protected virtual string Status() => null;` | 替换技能条右侧默认的文字，直接返回要显示的短文字，不换返回 `null`。冷却、生效和 `Blocked` 有原因时都先用它，情形不允许时只写那个情形（被动职业返回非 `null` 时始终保留自绘条与该文字，即使被抱、受困或命中阻挡情形也不覆盖）。用 `Reserve` 的职业右侧一直写还剩几秒，这里返回的动作名只写在原版那一行按键上，生效时也写 |
| 虚钩子 | `protected virtual float? Fill() => null;` | 技能条填多满，`0` 是空，`1` 是满，超出 `[0, 1]` 按最近端点钳制（注意：运行期不拦截 `float.NaN`，请勿返回 `NaN`）。返回 `null` 按默认画：生效为剩余时间、储备为当前占比、冷却为进度、情形受阻为 `0`、就绪或被动为 `1`。每帧问一次 |
| 虚钩子 | `protected virtual bool Glow() => Active;` | 技能条要不要亮成金色，默认跟着 `Active`。被动职业没有生效，靠它表示正在起作用。每帧问一次 |

### `RoleUse` 与 `RoleSignal`

- **`public readonly struct RoleUse`**（[`RoleUse.cs`](../src/RatLab.API/RoleUse.cs)）：一次技能按键数据；由按键端上报，房主仅核对格式，距离、视线与目标合法性由 `RoleLogic.OnUse` 自行判断。
  - `public Vector3 Eye { get; }`：按下时镜头位置。
  - `public Vector3 Aim { get; }`：按下时镜头朝向，长度为 `1`。
  - `public NetworkObject Target { get; }`：按下时 `RoleView.Target()` 选中的对象，`RoleView.OnPress` 换过就是换过的那个；未选中或已不在场时为 `null`。
  - `public int Presses { get; }`：被厨师抱着时本次被抱的第几下（从 `1` 起数）；未被抱着时为 `0`。
- **`public readonly struct RoleSignal`**（[`RoleSignal.cs`](../src/RatLab.API/RoleSignal.cs)）：收到的一次通知，只在当次回调里使用，需要保留的数据自行存成字段。附带的非托管载荷上限为 **`256` 字节**（[`RoleData`](../src/RatLab.API/RoleData.cs)）。
  - `public byte Code { get; }`：发送时写的编号，含义由作者自定。
  - `public ulong OwnerId { get; }`：发出通知的职业所属玩家的联机编号，整局不变（死亡后仍可识别）。
  - `public PlayerController Player { get; }`：该玩家此刻的身体，不在场时为 `null`。
  - `public T Read<T>() where T : unmanaged`：读出附带的非托管数据；类型字节长度须与发送时一致，否则抛 `InvalidOperationException`；未附带数据的通知不可调用 `Read<T>()`。
  - `public float Number(RoleNumber number)`：读取该职业本局已除以 `scale` 的数值。
  - `public void Say(string key)`：按本机语言在左下角显示该职业词表中的一行，`{key}`、游戏输入名、`{<数值键>}` 与共享冷却厨师的 `{cooldown}` 会自动替换（缺键抛 `KeyNotFoundException` 并由地基停用本机画面）。

### 调用顺序与运行边界

1. 开局抽签后，房主先发出各人首份状态与本局锁定数值，再调用 `RoleLogic.OnStart()`（厨师在开局三选一确定后调用）；客机等首份状态和数值都到达后才创建 `RoleView` 并调用 `RoleView.OnStart()`。
2. `OnUse` 返回 `true` 后，作者未在 `OnUse` 中改写过的 `Left` 与 `Wait` 才填入默认值（`OwnCooldown` 为 `true` 时不自动写入 `Wait`）；未填 `Duration` 但手动给了 `Left > 0` 也会进入生效态。
3. 每帧先检查持续时间耗尽或自动收招条件（触发 `OnStop()`），再调 `RoleLogic.OnTick()`；客户端每帧先调 `RoleView.OnTick()`，随后依次询问 `Target()`、`Blocked()`、`Hint()`、`Status()`、`Fill()`、`Glow()`。
4. `SignalSelf`、`SignalTo`、`SignalAll` 在接收端先调 `RoleInfo.Received`，若为本人职业且本人有有效 `RoleView` 则接着调 `RoleView.OnReceive`。反向 `RoleView.Send` 触发房主端 `RoleLogic.OnReceive`。
5. 复活沿用原职业，只更新 `Player`/`Rat`，不重新调 `OnStart()`。职业结束时（对局结束、断线、被换走或异常）仍在生效的先调 `OnStop()`，随后仅调一次 `OnEnd()` 并清空该职业所有 `Occupy`。

## 查询开局模块

`Panel.AllClientsReportModule(id, version)` 供房主在大厅、同一连接的加载阶段及 `Round.Started` 回调中使用。它核对房主仍在运行的插件实例，以及房主和每条当前连接在本次大厅上报的指定模块及版本。该项未上报、版本不符或重连接管旧编号均返回 `false`。其他模块缺报不影响这一项。报告是玩家自报，不能证明 DLL 内容。

例如 `Panel.AllClientsReportModule("ratlab.advanced", Panel.RuntimeVersion)` 核对大家上报的 Advanced 是否与当前核心同版。开局要同时核对核心时，用 `Panel.MatchVersionIssue("ratlab.advanced", Panel.RuntimeVersion)`。依赖特性仍写 `Panel.Version`，它是编译时常量。跨版本运行时查询用 `Panel.RuntimeVersion`，它从已加载的 API 读取。同版返回 `null`，否则给出首个未通过的玩家和原因。需要核对自己的扩展时，传入插件 GUID 和版本数字串。普通版本查询不比较任务摘要，任务入池时另查[可用任务集合](protocol.md#外部任务编号)。

**让其他玩家核对你的插件。** 在 BepInEx 插件类上标注 [`LobbyModule`](../src/RatLab.API/LobbyModuleAttribute.cs)，沿用自己的 GUID 和版本。需要核对全员版本的插件才应使用这项标记。它只负责上报，是否启用相关玩法仍由插件自己决定。设置页单独注册。只做本地功能的普通插件无需标注。有可用[职业](#职业接口)或[单项任务](#单任务接口)登记的插件自动参与大厅核对，无需另加 `[LobbyModule]`。

[茶歇示例](../examples/TeaBreak/README.md)在[入口类](../examples/TeaBreak/TeaBreak.cs)上标注 `[LobbyModule]`，用 `Panel.MatchVersionIssue(Id, Version)` 核对同伴。只装在房主端，客机也能读房规。房主在开局回调中核对版本，不满足时只停用需要全员配合的功能。缺项也可能是[清单已满](protocol.md#大厅消息)，不能据此判断对方卸载了插件。

`ratlab.` 前缀的模块仍会自动上报。外部作者请用自己的命名空间，直接在插件类上标注，子类不继承。清单在进厅时生成，更新插件后应重新进厅。

[大厅同步](../src/RatLab.API/LobbySync.cs)保留原连接的报告到开局通知结束。未收到本厅汇总的客机在离厅加载时补报一次。错过大厅帧的连接借用原生加载入口登记，已经登记过的连接不会再注册一次。房主只接受离厅时尚未上报的原连接，并且须在 `Round.Active` 生效前收到。`Round.Begin` 在 `finally` 中调用 `FinishLoading`，即使回调抛错也要清理。需要依据阵容作决定的扩展应在回调内保存结果。

例如 Advanced 的 [`Plugin.StartMatch`](../src/RatLab.Advanced/Plugin.cs) 先查[整组目标是否已接管](#谁接管本局任务)。餐厅局任一总开关启用时，房主核对自身和所有当前连接的 API 及 Advanced。未通过就向房主提示，本局不分配职业，也不改任务，保留预设。详见[对局生命周期](protocol.md#对局生命周期)。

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
| `Panel.RegisterOptions(id, words, titleKey, draw, under)` | 完整签名 `RegisterOptions(string id, TextTable words, string title, Action<Panel> draw, string under)`。把本模组的对抗专属页面（`versusOnly` 固定为 `true`）挂在另一个插件下面，`under` 填对方插件的 GUID。对方已安装时父插件自占一个页签并在左侧列出挂接的扩展，未安装时本页回退留在「更多」。`under` 为 `null` 抛 `ArgumentNullException`；`under == id` 或键名无效（空白、超 128 字符或含 `/`/`\t`/`\r`/`\n`）抛 `ArgumentException`（同样校验 `id`、`title`、`draw` 与重复注册）。配套示例见 [VehicleBase](../examples/VehicleBase/README.md) 与 [CheeseCart](../examples/CheeseCart/README.md) |
| `panel.Hosting`、`panel.ConnectedClientCount`、`panel.Versus` | 房主绘制或采集大厅房规时，`ConnectedClientCount` 是含房主本人的 NGO 连接数，Steam 大厅人数另查。标题页可预设，连接数为 0。通用页面可按对抗模式显示专属项 |
| `panel.Page(words, key, draw)` | 一组设置，支持继续嵌套，在板上画成带标题的一组。语言变化时按 key 重取标题 |
| `panel.Feature(words, key, value, detail)` | 同上，标题旁多一个开关，返回新的开关值。即使关着，也能预设参数。仅在返回值变化时写回 |
| `panel.Toggle(title, value)`、`panel.Step(title, value, min, max, scale)` | 布尔值和有界整数。时间、点数和百分比写清单位。`scale=10` 将 15 显示为 1.5 |
| `panel.Toggle(title, value, initial)`、`panel.Step(title, value, min, max, scale, step, initial)`、`panel.Choice(table, key, index, keys, initial)`、`panel.Feature(words, key, value, initial, detail)` | 带默认值的写法。改过的行在板子上钉图钉并写出默认值，房主能逐行、整页或全部恢复，客机也看得到哪些改过。`step` 是滑条每格走多少 |
| `panel.Choice(title, index, labels)` | 一组互斥选项，下标从 0 开始。随包视图在可编辑且至少有两个选项时显示双向循环箭头和从 1 开始的序号，客机只读当前选项名 |
| `panel.Note(text)`、`panel.Button(caption)` | 说明可同步。动作只在本机点击时触发，客机没有重置按钮。说明里不要放路径、密钥或其他私人信息 |
| `Panel.OpenSettings()`、`Panel.ReadOnly` | 在大厅请求进入当前身份的设置界面。客机借用本机暂停菜单，只读浏览，不会进入原生房主设置 |
| `Panel.Notify(message)` | 本机短提示。房主开局仍有加载遮罩时，保留首条和最近一条与首条不同的提示，撤下遮罩后各显示一次。通常只保留最后一条，待显示超过 4 秒即失效。换局或断线后清除。跨端事实由玩法插件同步 |

**命名和层级。** 一个 ID 是「更多」页名单上的一项，点它在右边看设置。挂在另一个模组下面时，跟着那个模组单开一页。跨职业共享的数值在公共页登记一次。标题和详情均可用 `TextTable`。同级键不能重名、含路径分隔符或制表符。固定标题重载直接以标题作为子页键，需要翻译时应使用词表重载。

**长列表。** [地图选择](../extensions/RatLab.Rooms/RoomsPlugin.cs)将 6 个手选项保留在同一条 `Choice` 中，再用 `Panel.Button` 提供每页最多 5 项（共 2 页）的浏览按钮。切页不写设置，选中时才将下标映射为配置号。按钮和页码不会发给客机。`Step` 仍按给定上下限增减。使用词表重载时传入稳定的键数组，`TextTable` 按需读取当前语言的选项。

[Config](../src/RatLab.Config/Plugin.cs) 保留同一个 [IPanelView](../src/RatLab.API/IPanelView.cs) 实例，在加载时调用 `Panel.RegisterView(view)`，销毁时调用 `Panel.UnregisterView(view)`。这个接口和两个方法都是内部的，只有随包的设置插件在用，所以以后还能加成员。普通模组只需 `RegisterOptions` 注册自己的设置页。迟到的旧实例注销不影响新界面。

从 v41 起，房主端的 [Panel.LateUpdate](../src/RatLab.API/Panel.cs) 在大厅先调用 [PublishOptions](../src/RatLab.API/LobbyOptions.cs)。需要采集房规时，它会执行已登记的回调，例如 [Advanced 的 HostOptions.Draw](../src/RatLab.Advanced/Settings/HostOptions.cs)。采集返回后才读取当前登记的视图。若回调首次注册或替换了视图，当帧使用新实例。若注销后没有接替者，当帧跳过绘制。已释放的旧实例不会再收到 `Begin` 或第二次 `Dispose`。

每帧 `Begin(visible, expand, lobbyNote)` 更新可见性、展开请求和大厅便签。可见帧的 `Begin` 成功后，即使绘制抛错也会调用一次 `End()`。Panel 负责在替换或注销时调用旧视图的 `Dispose()`。若在绘制回调中替换，旧视图会先完成本帧的 `End()`。

### 让扩展的房规出现在客机页面

[大厅采集](../src/RatLab.API/LobbyOptions.cs)复用各个模组和嵌套子页的绘制回调。即使房主没有展开面板或没有安装 Config，回调也可能运行。将配置写入放在值发生变化或按钮确实按下的分支中。不要在绘制回调里无条件执行重置、发送消息或开始游戏。

采集时 `Page`、`Feature` 按树遍历，`Toggle`、`Step`、`Choice` 返回传入值，`Button` 始终返回 `false`。快照只含公开标题、说明、状态和选择结果。单页路径以模组 ID 开头，分段键区分同名选项。仅当内容改变时广播。编码、8 级深度与 32 KiB 总量的边界见[大厅协议](protocol.md#大厅同步)。超出容量的模组整组略过并标明。

客机读取房主发布的文字和值，不调用本机玩法模块的设置回调。只有内置模块的 `panel.Note(Caption)` 对应的 `D` 行满足[同版与双语词条条件](protocol.md#房规翻译标签)时才可只发标签。其他行保留房主原文。带原文的行翻译失败就显示原文，省略原文的行无法还原则拒绝展示这份快照。导航、开关状态和版本对比使用本机词表。设置视图在 `Panel.ReadOnly` 为真时只显示只读值。

**恢复默认由板子统一做，模块不用自己写按钮。** 带默认值的 `Toggle`、`Step`、`Choice` 和 `Feature` 会被[房规板](../src/RatLab.API/Panel.Board.cs)记下。房主点「恢复默认」「本页恢复默认」或「全部恢复默认」时，板子再走一遍绘制回调，让范围内的控件返回默认值，由模块照常写回配置。下局采用新值。没传默认值的控件不受影响。客机没有这几个按钮。

职业对抗自带的[技能参数](design.md#技能参数)按本局使用的职业随开局的 [`Numbers`](protocol.md#numbers) 同步。其中 2 项厨师共享参数（`ChefCd`、`CageCd`）保存在 `[Skills]` 并作为 2 字节 `Tuning` 发送。其余数值由各职业经 `RoleInfo` / `RoleNumber` 登记在各自配置节（例如枪手的 `[gunslinger] recall-cooldown`、守望者的 `[scarecrow] recall-windup`），随 `RoleValues` 下发。枪手的[召回截止时刻](protocol.md#枪手召回)只发给枪手本人。`[Match] PoisonSeconds` 只由房主裁决，不随技能参数同步。

侦察员的 `[scout] rest` 默认 6 秒，通灵师的 `[medium] rest` 默认 0 秒，两项范围均为 0～60 秒，0 表示结束后立即开始补充；开局后的剩余等待见[对局帧](protocol.md#储备与回充)。`[Match] CageHunger` 在 **本局 → 笼子**，单独保存，不增加 `Tuning` 字段。

`[Match] CageCheck` 在 **本局 → 笼子**，默认开启，地夹与治疗由 `Traps` 控制。快速下药 `FastPoison` 和毒饵警报 `PoisonAlarm` 各自默认开启。旧键 `ScaleRitualUses` 不再绑定，[法阵次数](architecture.md#法阵次数)沿用原版全队 3 次。任务异化仍可调整法阵位置。

「厨师通用」是「厨师」页名单上的第一项，`panel.Page(Text, "page.cooldowns", _skills.Cooldowns)` 把「基础冷却」画成其中一组。点它的「恢复默认」会还原两个开关、搬笼冷却和 `ChefCd`。`[Match] MoveEmptyCage` 缺项时默认开启，升级保留已保存的关闭值。

[开局候选](../src/RatLab.Advanced/Rules/JobDraw.cs)默认勾选全部 11 个鼠职和 8 个厨师流派。所有自带职业的开关与数值都保存在各自配置节下，例如 `[tarot]` 保存 `Enabled` 与 `cooldown`，`[gambler]` 保存 `Enabled`、`cooldown`、`range` 和 `time`。`[gambler] time` 只调双方就绪后的揭碗时限，默认 6 秒。开场提示和鼠端松键都不延长时限。揭对放下碗后的追抓固定 2 秒。赌徒的冷却独立于基础冷却。房规快照只展示设置。

[抽牌概率](../src/RatLab.Advanced/Settings/TarotOptions.cs)由房主在塔罗师详情页设置，权重只供房主结算。活鼠按[本局牌率](ability-model.md#抽牌和猜碗)抽牌。首次死亡的塔罗师用原有幽灵操作，按本局天使概率尝试复活本人，不新增 API 事件。对局中，[翻牌结果](protocol.md#塔罗师抽牌)发给老鼠和幽灵，包括内鬼。内鬼也可受牌。所有收件人都看到抽牌者、受牌鼠和相关搭档的姓名。只有恋人配对双方看到两人的饱食度变化量。厨师不收牌，仍可收到「高塔」触发的原版地点警报。[猜碗阶段通知](protocol.md#赌徒猜碗)只送当事双方。原版仍同步三只碗、物权和占用关系。[放逐结算](protocol.md#cast)只通知原厨师，通关只提示回场，失败或有效超时才标回场点。这些通知由 Advanced 处理，API 不发布对应事件。天使牌使用原版幽灵复活流程。世界牌完成任务仍走[原版胜负检查](../src/RatLab.Advanced/TarotGoal.cs)。

**牧羊人参数与结算。** 牧羊人在 `[shepherd]` 下登记 `swap`（传送时限，单位为十分之一秒）与 `boost`（空手赶往报点加速，单位为百分比）。开发版（未发布）追加 `report-cd`（报点冷却基准，单位为秒）。[默认值和范围](design.md#厨师流派详情35-项)由职业声明，词条放在独立词表 `shepherd.tsv`。实际传送由 Advanced 按[本局报点](protocol.md#报点传送)结算，不调用放物或交换鼠身的接口。

### 模块报告与界面

[`LobbySync`](../src/RatLab.API/LobbySync.cs) 是 API 内部实现。插件作者请使用[开局模块查询](#查询开局模块)。更新插件版本时同步检查 BepInEx 元数据。五个联机插件的 `BepInPlugin` 版本均取自编译时的 `Panel.Version`。同批升级要一起替换，单独换 API 不会更新其他插件声明的版本。

[房规板](../src/RatLab.Config/Board.cs)在客机通过 F8 或墙贴打开时临时隐藏本机暂停页的原菜单布局。关闭时还原该布局。普通暂停操作不会自动切换到房规板。没有可调选项时，板上仍有「玩家」页签列出每人的[模组状态](design.md#大厅房规与模组状态)。页脚的差异摘要按房主清单逐项比较，单个玩家可能同时有缺项和错版。同版插件的可用任务集合不一致时，[大厅界面](../src/RatLab.API/LobbyOptions.cs)另标「任务清单不同」。看见摘要时先到「玩家」页签点那个人，再按[开局校验](#查询开局模块)判断具体玩法是否可用。

[HostOptions](../src/RatLab.Advanced/Settings/HostOptions.cs) 用 `Tab` 把内容分进「本局」「老鼠」「厨师」「任务」四个页签，路径见[房规快照](protocol.md#大厅消息)。`Tab` 只给随包模块用。`[Match] Enabled` 与 `Tasks` 是「本局」页的两个总开关，均默认开启。

任务页中的 `[Match] RandomPhone` 默认开启，受 `Tasks` 与开局同版报告约束，和任务点换位分别保存。`[Match] GoalRelight` 默认开启，属于扩展任务池的七个内置候选之一。是否抽到由房主判定，客机从原版任务清单读取编号，从[进度帧](protocol.md#扩展任务进度)区分吹烛与点灯。[RoomSize](../src/RatLab.QoL/RoomSize.cs) 示范了人数上限为何由 QoL 在大厅生效。

## 设置入口为什么这样分

[Mod Menu 的配置入口](https://github.com/TerraformersMC/ModMenu#mod-config-screens)允许模组自己提供配置页面。[BepInEx ConfigurationManager](https://github.com/BepInEx/BepInEx.ConfigurationManager)示范了按值类型复用绘制控件。[Cloth Config 的示例](https://github.com/shedaniel/cloth-config/blob/v8/common/src/main/java/me/shedaniel/clothconfig2/ClothConfigDemo.java)把条目放进对应类别，每项保留自己的值、默认值和保存动作。Rat Lab 取这三个共同点，模组声明自己的范围，界面复用有限控件，用配置键串起显示、测试与更新。

[NeoForge 的配置类型](https://docs.neoforged.net/docs/1.21.5/misc/config/)有助于区分本机与服务器配置。[Xbox XAG 114](https://learn.microsoft.com/en-in/gaming/accessibility/xbox-accessibility-guidelines/114)强调让玩家知道当前在哪一层、点按后会发生什么。这里的做法是让客机复用房主提供的已选值和父页名，保留自己的导航与开关状态语言。客机不能调房规，鼠在任务中也不必打开开发配置文件。

采集失败时只略过对应模组，其余房规继续更新。相同模组连续失败只记一次警告，采集成功后重新计。真正打开页面时，绘制异常仍在结束当前绘制后抛出，便于开发者定位。不要靠隐藏控件实现联机授权，玩法仍由房主检查合法操作。

### 验证一次新接入

1. 加载插件，进入大厅，按 F8 或使用「模组设置」便签，核对「更多」页的名单上只有一项。点它，右边应出现它的全部设置。
2. 改几项再点「恢复默认」。只有这个模组的配置变回默认，别的模组不变。
3. 用另一端查看同一条目。房主改值，客机应更新。尝试反向点击，检查配置没有写入，且无编辑消息。
4. 开局后核对真正使用的值。退出大厅再入房或卸载模组后，旧页面不应仍然可编辑。跨模块和分页范例见[生命周期测试](../tests/RatLab.Smoke/LifecycleScenarios.cs)。
