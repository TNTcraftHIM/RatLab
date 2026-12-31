# 事件与状态

**事件通知刚发生的事，状态说明现在的情况。** 例如，鼠夹触发只说明夹口受压，纸团也能触发。要判定鼠是否受伤，房主还得看它有没有进入眩晕。等厨师要复位时，再查一次夹口是否已清空。

## 公共入口

[Base API](api.md#房主对局事件) 公开的三个 C# 事件都由 [Round](../src/RatLab.API/Round.cs) 在房主普通对抗局同步发出。客机、合作、派对和测试局收不到。晚订阅不会补发。

| 要做什么 | 从哪里接入 | 容易漏掉的条件 |
| --- | --- | --- |
| 读本局开关、登记角色 | `Round.Started` 传入 `GameManager` | 此时厨师已选出，鼠笼可能还没就绪。全员同版用 [Panel.AllClientsReportModule](api.md#查询开局模块) 查本次连接，目标是否被接管用 [Round.GoalsReplaced(false)](api.md#谁接管本局任务) |
| 响应一次有效嘲讽 | `Round.Taunted` 传入 `RatController` | 原版计时归零后，房主每帧对同一玩家只通知一次。被抱的清醒鼠也能嘲讽。技能能否发动还要另判 |
| 结束一局 | `Round.Ended` 无参数 | `Round.Active` 已为假，`Round.Id` 仍是旧局号。释放自己的引用，旧对象可能已销毁 |
| 看已揭晓目标、笼位和机关 | 可选 [MapLoader](../extensions/RatLab.MapLoader/Example/MapNotes.cs) 的 `Map.Changed` | 房主在 `InitLevel` 后合并采样。先订阅再读 `Map.Current`，收到 `null` 时丢弃快照 |
| 撤回依附餐厅原件的调整 | 各端订阅 [`IRestaurantLayout.Restoring`](architecture.md#跟随原餐厅的布局) | 客机的任务帧可能早于地图确认。即使当前布局为 0，摆位后也要订阅。收到通知先撤回调整并退订，等后续有效帧再按本端实际布局摆放 |

### 每局统计嘲讽过的玩家数

在插件文件顶部加 `using RatLab.API;`，以下是 `BaseUnityPlugin` 的成员。完整项目可用[模块生成器](api.md#生成一个能编译的模块)创建。同一玩家复活后再嘲讽，人数不增加。

~~~csharp
private readonly System.Collections.Generic.HashSet<ulong> _heard = new();

private void Awake()
{
    Round.Started += Begin;
    Round.Taunted += Record;
    Round.Ended += Clear;
}

private void Begin(GameManager _) => Clear();
private void Clear() => _heard.Clear();

private void Record(RatController rat)
{
    if (_heard.Add(rat.OwnerClientId))
        Logger.LogInfo($"本局嘲讽人数 {_heard.Count}");
}

private void OnDestroy()
{
    Round.Taunted -= Record;
    Round.Ended -= Clear;
    Round.Started -= Begin;
    Clear();
}
~~~

旧局的回调里可能同步重开，后面的旧通知会停止。因此开局也清一次。若调用原版动作后还要写状态，像 [Capture.TryEscape](../src/RatLab.API/Capture.cs) 一样，在调用前记下局号，返回后再查 `Round.Active`、局号和实际结果。重入与异常隔离见[分发规则](api.md#房主对局事件)。

## 状态归谁

| 作用域 | 写入与读取 | 何时失效 |
| --- | --- | --- |
| 大厅连接 | [LobbySync](../src/RatLab.API/LobbySync.cs) 按连接保留版本报告。房主在开局时锁定所需开关 | 返厅重报。重连即使复用玩家编号也不能沿用旧报告 |
| 对局 | 房主本机用 `Round.Id`。Advanced 的 [Session](../src/RatLab.Advanced/Network/Session.cs) 用 `Epoch` 识别跨端局次，客机从房主首个有效 `Frame` 取得阶段和开关 | 离局、换实例或直接重开要清旧局。同一连接刚换局时，前一局的迟帧不能成为新局首帧 |
| 本端餐厅布局 | [BranchRound](../extensions/RatLab.Rooms/BranchRound.cs) 按确认的网络房型提供 `ReorderLayout`。[RestaurantMap](../src/RatLab.Advanced/RestaurantMap.cs) 依此调整任务坐标。四桌换位的布局 8、9 中，只有 9 还要换算后场 | [SwapSlots](../extensions/RatLab.Rooms/SwapSlots.cs) 在客机重排前和各端复位时通知清理。单次撤回摆位不结束对局，也不重新抽牌 |
| 玩家与技能 | 房主按 `OwnerClientId` 查职业，[Cooldowns](../src/RatLab.Advanced/Rules/Cooldowns.cs) 按玩家和技能记冷却 | 复活仍用本局身份和剩余冷却。冲刺增益只给发动时的身体 |
| 当前身体 | 房主用 `Round.ControlledPlayer(sender)` 重查当前身体，再比对起手对象。各端用 [LocalView](../src/RatLab.Advanced/LocalView.cs) 核对 `Frame.Actor` 和本机正在控制的身体编号 | 换身后旧帧不能授权新身体。重生后不继承旧伤 |
| 一次抱持 | [Jobs.StruggleFor](../src/RatLab.Advanced/Jobs.cs) 订阅被抱鼠的 `HeldByVar.OnValueChanged` | 放下、断线、换身或结束时解除旧监听。同帧放下再抓也重新计数 |

**选时钟。** 跨端截止时间如 [GoalLock.Until](../src/RatLab.Advanced/GoalLock.cs) 与 [ServerTime.Time](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.4/manual/advanced-topics/networktime-ticks.html) 比较，晚收到不能从头计时。[抓取保护](../src/RatLab.API/Capture.cs) 中厨师禁抓用服务器时间，鼠短时免抓用房主的 `Time.time`。本机用 `Time.unscaledTime` 检查个人帧是否过期。同帧去重或暂存准星候选用 `Time.frameCount`。

## 模块内的事件

下表用于维护各自模块，第三方扩展请从[公共入口](#公共入口)接入。Advanced 用 [Frame](protocol.md#frame) 传职业局状态和两种对局的结束帧，用 [TaskFrame](protocol.md#taskframe) 传纯任务局状态。[Cast](protocol.md#cast) 只传职业局效果。重复帧不能再次结算，客机首帧之前的效果会被丢弃。需要补发的效果由各自模块处理。

| 从哪里观察 | 由谁确认 | 用什么反例自查 |
| --- | --- | --- |
| 数独完成 | QoL 的 [Jailbreak.Solved](../src/RatLab.QoL/Jailbreak.cs) 在原版完成通知后核对所有权与完成值，按局号记一次 | [笼门关回后重放通知](../tests/RatLab.Smoke/Scenarios.cs)，不能再次开门 |
| 鼠夹触发、原地复位 | [TrapSnare](../src/RatLab.Advanced/TrapSnare.cs) 分开处理夹口、原版眩晕和放置键复位。复位时房主重查操作者、距离、遮挡与压力 | [抱鼠复位](../tests/RatLab.Smoke/TrapScenarios.cs) 时有人踩入就拒绝。成功只复位原夹，手里的鼠保持被抱和原伤势 |
| 受伤、救醒和治疗 | 房主发现当前身体眩晕后订阅 `RatStateVar.OnValueChanged`。再次由清醒转为眩晕会取消旧治疗。[TrapView](../src/RatLab.Advanced/TrapView.cs) 按身体和受伤时刻辨认补发，本人剩余路程读 `Frame.TrapMeters` | [模拟眩晕](../tests/RatLab.Smoke/InjuryScenarios.cs) 可直接致伤，同一晕态不重复致伤，补发不重启痛叫。触电、跌落的原版触发另按 [T1b](playtest.md#职业与任务回归) 验 |
| 毒饵拿取 | [PoisonAlarm.PickedUp](../src/RatLab.Advanced/PoisonAlarm.cs) 在原版拾取后核对双向持物、所有权和毒性。按食物实例每局一次，只向真人厨师发拾取点 | [转手和重复拾取](../tests/RatLab.Smoke/PoisonScenarios.cs) 不再报警。拿起没有进食效果，鼠端收不到位置 |
| 机器厨师巡逻、报警与折返 | 房主驱动[巡逻](../src/RatLab.Advanced/Patrol.cs)，通过 `Patrol` 同步位置与朝向。`Alert` 只让守望者看到机器厨师当时的位置。空手折返时 `RecallStart` 同步停步位置、朝向与读条截止时间 | [各端](../src/RatLab.Advanced/FieldEffects.cs)按真人厨师身体和派出时刻核对巡逻与警报。拿物或抱鼠不会收回机器厨师。折返开始后，迟到的巡逻与警报不能移动落点或重播提示 |
| 任务进度和警报 | [ServiceTask](../src/RatLab.Advanced/ServiceTask.cs) 只推进已揭晓且未锁定的双炉和双厕，原版结算。[ServiceAlerts](../src/RatLab.Advanced/ServiceAlerts.cs) 把新警报与对应进度配对 | [重复进度帧](../tests/RatLab.Smoke/TaskScenarios.cs) 不重播微波炉提示。[两厕投纸](../src/RatLab.Advanced/ToiletPair.cs) 分别计数，同一团纸只计一次，已满的一侧不再收纸 |

**热键只表达本机意图。** 大厅 F8 由 [Panel.LateUpdate](../src/RatLab.API/Panel.cs) 处理，打开房规时和便签共用 `Panel.OpenSettings()`。客机只读。设置绘制可能用于采集房规，注册句柄在卸载时释放，见[控件库](controls.md)。

对局沿用原版动作绑定。[Plugin.Update](../src/RatLab.Advanced/Plugin.cs) 检查厨师是否按下冲刺键、离体的通灵师是否按下嘲讽键，`LateUpdate` 在镜头更新后处理朝向。客机欺诈师被抱时只走原版嘲讽，[迟到的朝向请求](../tests/RatLab.Smoke/TugScenarios.cs) 不能多算一次挣扎。

追猎者空手按一次冲刺键（默认左 Shift / RT）开启追猎。空手靠近可见脚印，看到提示后按交互键（默认 E / 手柄 X）主动[分析脚印](../src/RatLab.Advanced/Hunt.cs)。[正在进行的交互和原版使用键候选](../src/RatLab.Advanced/LocalView.cs)优先。走过脚印或再次按冲刺键都不会分析。厨师本机复核同一次追猎和同一留印者，成功才消耗机会。每次追猎只能分析一只鼠，在分析后第 0、3、6 秒分别取样，追猎到期即停。分析和报点不发送网络消息。

## 接入自查

1. **谁能触发，谁能收到？** 写清在原版动作前还是动作后判定。仅限普通对抗的房主操作要查 `Round.Active`，单查控制权也会放行合作与派对。换成旧身体再试，拒绝时不应计数、扣费或提示成功。
2. **重复或迟到会怎样？** 让同一输入走两条到达路径，再让客机错过首次通知。核对哪些状态能恢复、哪些声音或计分不应重放。对照[大厅连接](../tests/RatLab.Tests/Transport/LobbySyncTests.cs)和[对局传输](../tests/RatLab.Tests/Transport/SessionTests.cs)。
3. **重开后还剩什么？** 复活、断线、同一实例直接重开、卸载后各查一次旧订阅。跟踪原发布对象并用原委托退订。按[组合测试](maintenance.md#组合测试)复查[重入、异常和残余监听](../tests/RatLab.Smoke/LifecycleScenarios.cs)。真实网络延迟和显示另按[对局计划](playtest.md)分端观察。

多个模块确实需要同一时刻的同一事实时，再考虑扩展公共事件。这个取舍参考 [Fabric 事件指南](https://docs.fabricmc.net/develop/events/)。委托的持有与释放见 [.NET 订阅与退订](https://learn.microsoft.com/zh-cn/dotnet/csharp/programming-guide/events/how-to-subscribe-to-and-unsubscribe-from-events)，初始值和后续变化的区别见 [Unity NetworkVariable](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.4/manual/basics/networkvariable.html)。本项目的通知时序以对应源码和测试为准。
