# Base API 扩展手册

## 生成一个能编译的模块

按[维护手册](maintenance.md)准备本地程序集和加载器。从仓库根目录用 PowerShell 7 运行。

~~~powershell
./eng/new-module.ps1 -Name RoundNotes
dotnet format whitespace extensions/RatLab.RoundNotes --folder --verify-no-changes
dotnet build extensions/RatLab.RoundNotes -c Release
~~~

[生成器](../eng/new-module.ps1)只在 `extensions/` 下新建项目，不改解决方案、安装目录或分发包。名称用 2～40 个英文字母或数字，首字母大写。`API`、`Config`、`QoL`、`Advanced`、`Practice` 和已有目录名不可用。

1. 退出测试副本，把 `src/RatLab.API/bin/Release/netstandard2.1/RatLab.API.dll` 和 `extensions/RatLab.RoundNotes/bin/Release/netstandard2.1/RatLab.RoundNotes.dll` 放入该副本的 `BepInEx/plugins/`。已有同版 API 时只放样例。
2. 作为房主开一局普通对抗。查看 `BepInEx/LogOutput.log`，开局有局号和厨师数，结束有同一局号和有效嘲讽总数。再开一局，计数从零开始。合作、派对和测试局不计数。
3. 退出后移走样例 DLL。若其他插件依赖 API，请保留 API。

样例用 `[BepInDependency(Panel.Id, Panel.Version)]` 声明编译所用 API 的最低版本。当前版本以 [Directory.Build.props](../Directory.Build.props) 为准，缺少依赖或版本过低时，BepInEx 跳过该插件并记录原因。联机模块仍须按[协议](protocol.md)使用同版。

## 房主对局事件

[Round](../src/RatLab.API/Round.cs) 只发布房主普通对抗的事件。用具名方法在 `Awake` 里订阅，在 `OnDestroy` 里逐一退订。插件自己安装的 Harmony 补丁按自己的插件 ID 移除，示例见 [QoL](../src/RatLab.QoL/Plugin.cs)。

| 接口 | 调用时机与用途 |
| --- | --- |
| `Round.Started` · `Action<GameManager>` | `InitializeWorld` 完成后，按实际角色初始化本局状态。此时厨师已选定，鼠笼引用可能还没就绪 |
| `Round.Id` | 每次有效开局先加一再通知。局号只在本机有意义，跨端同步另用会话标识 |
| `Round.Active` | 本局已开始，仍是原来的房主、游戏和网络实例，且普通对抗仍在进行。客机始终为 `false` |
| `Round.ControlledPlayer(clientId)` | 在进行中的对局里，房主可查询在线玩家本人拥有且正在控制的已生成角色。客机、离线玩家或没有匹配角色时返回 `null`。合作与派对也可查询，限定普通对抗的动作需另查 `Round.Active` |
| `Round.Taunted` · `Action<RatController>` | 房主在原版嘲讽计时归零后、执行 `TauntClientRpc` 前通知。只认在线玩家当前控制、未昏迷或死亡的鼠。被抱时仍可嘲讽。每名玩家每帧最多一次 |
| `Round.Ended` · `Action` | 每局结束一次。回调中 `Round.Active` 已为 `false`，`Round.Id` 仍是旧局号，嘲讽去重和抓取保护均已清空。游戏对象可能已销毁，在此释放插件自己的引用与订阅 |

结算、离场、断线、切换模式或替换实例后，API 在 `LateUpdate` 开头检查并结束旧局，加载中或没装 Config 也照常检查。停服、卸载 API 或直接重开会立即结束旧局。直接重开的顺序是 `Ended`、局号递增、`Started`。仅恢复游戏状态不会重新开局。事件同步调用，订阅者抛出的异常会传给调用方。

## 可翻译的界面

用 [TextTable](../src/RatLab.API/TextTable.cs) 读取自己模块的嵌入词表，`Panel.Page(table, key, draw)` 在子页打开期间也按当前语言显示标题。普通标题仍可用 `Page(title, draw)`。用法、表头和回退策略见[多语言说明](localization.md)。

## 场景扩展

选择与角色、房规无关的地图问题时，可在 API 之上依赖独立的 [Map Loader](../extensions/RatLab.MapLoader/README.md)。它在房主完成地图初始化后提供当前场景、地点、已揭晓主线和场景交互物的快照。[Map Notes 示例](../extensions/RatLab.MapLoader/Example/MapNotes.cs)演示订阅、取值和退出。此插件不参与普通四模块的加载，关卡生成和选图同步见[后续研究](research/map-loader.md)。

## 抓取与挣脱

[Capture](../src/RatLab.API/Capture.cs) 默认让原版处理抓取。需要保护的房主插件在 `Round.Started` 调用 `Capture.GuardThisRound()`。保护只持续到当局结束。

| 接口 | 行为 |
| --- | --- |
| `Capture.GuardThisRound()` | 抓取时核对目标和空手状态，放下或送笼时核对双方持有关系，拒绝迟到的请求 |
| `Capture.TryEscape(rat, disarmSeconds, safeSeconds)` | 核对双方后调用原版放下。双方均已解绑才返回 `true`，同时启用当局保护，按两个参数分别限制厨师再次抓取、保护刚挣脱的鼠。时间均为秒 |
| `Capture.BlockGrabs(chef, seconds)` | 开启保护后暂停该厨师的新抓取。不会放下已有目标，较短的请求也不会缩短禁抓时间 |
| `Capture.BlockSecondsLeft(chefId)` | 返回该厨师剩余禁抓秒数。保护未启用、已到期或对局失效时返回 0 |

原版 `CanDropVar` 控制厨师手动放下。[Advanced](../src/RatLab.Advanced/Jobs.cs) 在格斗家被抱时接受一次按键，成功挣脱才启动共用冷却和厨师对格斗家挣脱的免疫。大力士另在同一次抓持中累计实际扣费的拉扯，达到次数才调用 `Capture.TryEscape`，成功后另行击晕厨师 1 秒。

## 查询开局模块

`Panel.AllHave(id, version)` 供房主在大厅或进入对局的 `Round.Started` 回调中检查当前每条连接的模块报告。模块 ID 和版本必须完全匹配。房主按连接实例核对，不能拿复用玩家编号的旧报告代替新报告。缺报时返回 `false`。报告来自各端自报，无法证明安装文件内容。

[Advanced](../src/RatLab.Advanced/Plugin.cs) 用它决定是否加入扩展任务候选。不符合时保留原版任务清单，仍可开局。快照在开局回调结束后释放，不能用它判断中途加入者的能力。

## 设置与规则的归属

[Panel](../src/RatLab.API/Panel.cs) 调度界面和本机提示。玩法插件保存自己的配置，在开局时读取规则。没有 Config 时仍能使用配置、本机提示和[大厅同步](protocol.md#大厅同步)。

| 接口 | 调用时机与用途 |
| --- | --- |
| `Panel.RoomOptions`、`Panel.GameOptions` | 首页按此顺序调用 `Action<Panel>`。标题页和房主对抗大厅显示两组，其他模式的房主大厅只显示通用选项。房主采集只读房规时也会调用这些订阅 |
| `panel.Hosting`、`panel.Present` | 房主在大厅绘制设置和采集快照时，分别为 `true` 和实际连接人数（含房主）。标题页分别为 `false`、0 |
| `Panel.ReadOnly` | 公共静态属性。客机查看独立房规页时为 `true`。界面实现据此只显示值，保留导航与关闭按钮 |
| `panel.Page(title, draw)` | 在对应分组可见的首页放置入口。`RoomOptions` 的页面在合作大厅也可用。点击后下一帧只调用该页的 `Action<Panel>`。收起、离页或退订提供入口的回调后清除子页 |
| `panel.Button(caption)`、`panel.Note(text)` | 按钮仅在点击当帧返回 `true`。说明文字不接收输入 |
| `panel.Toggle(title, value)`、`panel.Step(title, value, min, max, scale = 1)` | 返回布尔值或整数，值变化时再写回配置。Config 用 `scale` 换算显示，例如整数 15 配合 10 显示 1.5 |
| `Panel.OpenSettings()` | 已注册视图、在大厅 `GameScreen` 且没有加载或转场时，房主进入 `LobbySettingsScreen`，客机进入独立只读的 `PauseScreen`。不要求存在可调房规。成功发起返回 `true` |
| `Panel.Notify(message)` | 在本机普通对抗中显示原版消息。需要同步时由联网插件传递事实，客机收到后自行调用 |

[Config](../src/RatLab.Config/Plugin.cs) 保留同一个 [IPanelView](../src/RatLab.API/IPanelView.cs) 实例，在加载时调用 `Panel.Register(view)`，销毁时调用 `Panel.Unregister(view)`。注册拒绝 `null`。迟到的旧实例注销不影响新界面。

每帧 `Begin(visible, expand, lobbyNote)` 更新可见性、展开请求和大厅便签。可见帧的 `Begin` 成功后，即使绘制抛错也会调用一次 `End()`。Panel 负责在替换或注销时调用旧视图的 `Dispose()`。若在绘制回调中替换，旧视图会先完成本帧的 `End()`。

### 让扩展的房规出现在客机页面

[大厅采集](../src/RatLab.API/LobbyOptions.cs)复用首页和各个一级子页的绘制回调。即使房主没有展开面板或没有安装 Config，回调也可能运行。将配置写入放在值发生变化或按钮确实按下的分支中。不要在绘制回调里无条件执行重置、发送消息或开始游戏。

采集时 `Page` 登记标题和绘制函数。`Toggle` 与 `Step` 记录显示值并返回传入值。`Button` 始终返回 `false`，`Note` 不进入快照。只有公开给大厅成员查看的选项才适合放到这些行。普通按钮和说明不进入快照。API 不读取配置文件或插件私有字段。

客机读取房主发布的文字和值，不调用本机玩法模块的设置回调。页名和选项标签保留房主语言。导航、开关状态和版本对比使用本机词表。自定义 `IPanelView` 要在 `Panel.ReadOnly` 为真时把开关和数值画成纯文本。浏览不产生编辑请求。

### 模块报告与界面

[`LobbySync`](../src/RatLab.API/LobbySync.cs) 是 API 内部实现。进入大厅时，API 自动收集符合[清单格式](protocol.md#大厅消息)的已加载 `ratlab.` 插件及其版本。扩展无需另发报告。报告不包含其他前缀的插件。更新插件版本时同步检查 BepInEx 元数据。

[NativePanel](../src/RatLab.Config/NativePanel.cs)在客机通过 F8 或墙贴打开时临时隐藏本机暂停页的原菜单布局。关闭时还原该布局。普通暂停操作不会自动切换到房规页。没有可调选项时，API 和 Config 仍可提供大厅[模组状态](design.md#大厅房规与模组状态)。

[HostOptions](../src/RatLab.Advanced/Settings/HostOptions.cs) 示范了子页和恢复本页默认值。[RoomSize](../src/RatLab.QoL/RoomSize.cs) 示范了常驻房间选项。
