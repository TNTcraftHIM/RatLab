# Base API 扩展手册

## 生成一个能编译的模块

先执行 [本机依赖准备](maintenance.md)。从仓库根目录运行下列命令。

~~~powershell
./eng/new-module.ps1 -Name RoundNotes
dotnet build extensions/RatLab.RoundNotes -c Release
~~~

生成器只创建新目录，拒绝重复名称、保留名称和路径字符。样例在普通对抗开始时输出局号和厨师数。实验插件不会自动进入解决方案、打包目录或游戏目录。调试时将生成的 DLL 与 API 放在测试安装的 `BepInEx/plugins`，退出后移走样例即可。

## 可复用接口

| 接口 | 生命周期 | 用途 |
| --- | --- | --- |
| `Panel.Id` | 插件发现 | 在类上写 `[BepInDependency(Panel.Id)]` |
| `Panel.Register(IPanelView view)` | Config 加载或销毁 | 安装图形界面。替换时先隐藏旧界面，传 `null` 注销。一般玩法插件只订阅绘制事件 |
| `Panel.OpenSettings()` | 房主大厅等待画面 | 有界面、可用选项、无加载和转场时请求切到原版大厅设置并展开规则。成功发起返回 `true`，其他情况返回 `false` |
| `Panel.RoomOptions` | 标题页和房主房间设置的首页 | 绘制通用选项。`Hosting` 表示当前在房主大厅设置页，`Present` 为实际连接人数，含房主。标题页为 0 |
| `Panel.GameOptions` | 标题页和房主对抗设置的首页 | 在通用选项后绘制对抗规则。合作与派对大厅不显示这部分 |
| `panel.Page(title, draw)` | 标题或对抗设置首页展开时 | 放置一个入口。点开后，下一帧只调用该页的 `Action<Panel>` 绘制内容，面板提供“返回房间规则” |
| `panel.Button(caption)` | 首页或子页绘制时 | 仅按下当帧返回 `true`。例如由功能插件实现恢复当前页默认值 |
| `panel.Note(text)`、`panel.Toggle(title, value)`、`panel.Step(title, value, min, max)` | 首页或子页绘制时 | 显示说明、切换布尔值或步进调整整数。后两者返回控件当前值，由功能插件在值变化时写回自己的配置 |
| `Panel.Notify(message)` | 本机普通对抗 | 使用原版消息组件提示。功能插件负责同步事实，客机收到后自行调用这个本地接口 |
| `Round.Id` | 房主生成世界后递增 | 只供本地重置，不用作跨端协议编号 |
| `Round.Active` | 当前帧 | 只在房主普通对抗、结果尚未确定时为真 |
| `Round.Started` | 世界初始化后 | 清空上一局缓存，按实际到场玩家初始化技能 |
| `Round.Taunted` | 房主在原版嘲讽计时清零后、发送 `TauntClientRpc` 前 | 每玩家每帧最多一次。使用者判定职业、状态和资源。侦察员只在本人端标记最近一项已揭晓且未完成的任务 |
| `Capture.GuardThisRound()` | 仅当局 | 启用双向持有者检查，避免迟到的抓持或送笼请求作用于错误的鼠 |
| `Capture.TryEscape(rat, disarmSeconds, safeSeconds)` | 仅当局 | 成功解绑返回真。检查原版允许放下标识，失败不应扣资源 |
| `Capture.BlockGrabs(chef, seconds)` | 房主已启用抓取保护的当局 | 暂停该厨师的抓取，不强行放下已有目标。较短的请求不会缩短已有禁抓 |
| `Capture.BlockSecondsLeft(chefId, extraSeconds = 0)` | 仅当局 | 当前厨师剩余禁抓秒数。可从同一时间点向后推算短期保护，不改变原禁抓时长 |

## 设置与规则的归属

[Panel](../src/RatLab.API/Panel.cs) 判定可见性、输入时机和子页生命周期。[Config](../src/RatLab.Config/Plugin.cs) 注册 [IPanelView](../src/RatLab.API/IPanelView.cs) 的实现，复用游戏画布与按钮，并绘制房主本地的大厅便签。每帧 `Begin(visible, expand, lobbyNote)` 同步可见性、展开请求与便签。仅在面板可见时调用 `End()`。收起、离开页面或切到非对抗大厅时，清除旧子页。

配置值由对应功能插件绑定并保存。以 [HostOptions](../src/RatLab.Advanced/Settings/HostOptions.cs) 为例，`Panel.Page` 在首页显示子页入口，子页内只画本页内容。`Panel.Button` 收到“恢复本页默认”的点击后，功能插件只重置本页条目。35 项技能参数以整数保存在 `[Skills]`，字段顺序与默认值见 [Tuning](../src/RatLab.Advanced/Rules/Tuning.cs)。开局由[房主插件](../src/RatLab.Advanced/Plugin.cs)锁定规则。没有 Config 时，房主模块仍可使用自身配置，客机照常接收进阶状态，`Panel.Notify` 仍可显示提示。

## 接入原则

- 在 `Awake` 订阅，成对退订。BepInEx 插件默认随进程运行。变更 DLL 后完整退出游戏再启动。
- 本地显示和联网效果分开。API 提示只在本机显示，不能当作客户端已经收到规则的凭据。
- `Round.Started` 发生时尚未完成所有客户端的开场展示。首次需要角色或门时检查对象是否存在且已生成。
- 房主扩展复用原版表达能力。若规则依赖客机上的输入、专用界面或移动变化，应由对应客户端模块处理。房主开局无需等待客户端确认。
- 若只是新增一个调节项，优先放在已存在的对应模块。独立分发、独立开关或需要独立安装边界时再提取插件。

### 用格斗者判断接口归属

抓取与挣脱都要对同一持有关系作判断，[Capture](../src/RatLab.API/Capture.cs) 统一负责抓取保护与原版解绑。10 次按键的有效间隔、抓持变化后是否重置进度、体力爆发和挣脱共用的个人冷却，只在 [Advanced](../src/RatLab.Advanced/Jobs.cs) 中处理。调用方用 `BlockSecondsLeft` 的额外秒数查询同一厨师的保护期，不额外持有另一份计时。

数独每盘只认第一次完成，由 [QoL](../src/RatLab.QoL/Jailbreak.cs) 使用 `Round.Id` 去重。同一插件内，[RoomSize](../src/RatLab.QoL/RoomSize.cs) 负责 Steam 大厅容量。[厨师轮班](../src/RatLab.QoL/ChefRotation.cs) 只在随机选人时调整唯一厨师的人选，保留手动点名，等 `Round.Started` 后记录实际厨师。

换位候选、任务布局和追猎对象归 Advanced。公开新事件之前先说明哪些模块会共用它、哪个执行端触发、何时清理及如何验证 API 单独加载时行为不变。更多取舍见[白皮书](whitepaper.md)。
