# 组合任务接入审计

核对 `ship55` 的 `a7b9c2d` 和 Rat Game Build 27255890 本机程序集。本页保留当时四项正式任务与 `pressure55` 关阀修正的审计。**双水槽 1006 仍是隔离试验。** 当前入口见 [ServiceTask.Trials](../../src/RatLab.Advanced/Trials/ServiceTask.Trials.cs)，[正式任务池](../protocol.md#任务内容与生效顺序)共七项。v26 双端记录早于「世界」牌，不能证明这两条路径能一起工作。

## 世界牌提前结算时关阀

**旧路径**。两边放水尚未满 8 秒，另一项也没有自然完成。此时「世界」选中 1006，结算后仍有星。预期只扣一星，受牌鼠得分，两边停水。

1. [自然完成](../../src/RatLab.Advanced/Trials/ServiceSinks.cs)把两次 `IsOpenVar = false` 放在 `Tick` 的 `_hold.Done` 分支。原版 `SinkOverflow.Update` 从开关变量驱动水流和循环声。
2. [世界牌](../../src/RatLab.Advanced/TarotGoal.cs)通过 [GoalLock.CheckGoal](../../src/RatLab.Advanced/GoalLock.cs)让指定任务通过原版判定。原版先扣星、登记完成，再查完成者。[ServiceTask.GetObjectForGoal](../../src/RatLab.Advanced/ServiceTask.cs)此时优先交回受牌鼠的署名，无须经过水槽计时完成分支。
3. 下一次轮询中 `Revealed` 已排除完成项，`Tick` 不再推进它。任务仍在 `ChosenGoals`，`Offer` 又只允许操作已揭晓任务。按这条路径，任务可已划掉而水流仍开，玩家也无法再关。

**修正**。自然满时由 `Tick` 立即调用 `ServiceSinks.StopWater`。世界牌代结算时，在原版已登记 1006 完成、返回受牌鼠署名之前调用同一个方法。只在本局已绑定且选中该任务时逐侧关阀。水槽、把手与碰撞体须仍有效，编号须匹配，房主仍有写权且阀门开启。失效的一侧跳过，不妨碍另一侧停水。收尾不改水位、署名或星数，不重查会改写共享列表的 `GetCurrentGoals` 或 `GoalIsActive`。

**验证边界**。对照 `46a32e6` 和修改后的关阀条件，内存模型中自然满均各关一次，世界牌从两侧零写入变为各一次。重复查询不再写，非本卡和未绑定均不写，单侧缺失或失去物权只关另一侧。[新增用例](../../tests/RatLab.Smoke/SinkScenarios.cs)还检查结算中重复查对象、受牌鼠得分与原水位。正式源码和模拟场景通过 Roslyn 语义检查，未生成程序集，未运行 Harmony 场景或实际客户端。

## 接入成本与职责

| 层次 | 当时的实现与最小处理 |
| --- | --- |
| 登记和选择 | [HostOptions](../../src/RatLab.Advanced/Settings/HostOptions.cs)生成房主允许项。[ServiceTask](../../src/RatLab.Advanced/ServiceTask.cs)另有 `GoalPool.All`、`Trial`、`IsCustom` 和按 1001 起连续编号索引的 `Cards`。只加开关会被正式掩码过滤，只改掩码又可能被 `IsCustom` 拒绝。用现有卡片表同时记录对应池位和正式资格，登记与过滤共读。先用测试核对编号唯一、掩码和菜单分母一致，保留旧编号，不再新增注册层。 |
| 入池和互斥 | 原版先抽星数加一张。保留录像带、安眠药、保险箱和备用位数量。双水槽只替换主线。整副牌含备用位排除两项单水槽、男女厕、安眠药和双厕。若有燃气，笼位未知或在厨房也排除。双厕还可能只在临时手牌里，不能仅查 `ChosenGoals`。保留双厕补纸失败且启用优先时的递补逻辑。 |
| 原生交互 | [ServiceSinks](../../src/RatLab.Advanced/Trials/ServiceSinks.cs)要求厨房、洗手间各一个原生槽和可用把手。房主校验发送者、身体、把手身份和距离，恢复读取位置后交原版切阀。鼠可开关，厨师只关。保留原水面、动画、警报和音效，只替换房主单槽蓄水。 |
| 进度、计分与文字 | [FaucetHold](../../src/RatLab.Advanced/Trials/Rules/FaucetHold.cs)保留零头，房主将累计整秒折算成两槽水位。客机从原版水位和两阀开关还原状态，不占用新的 `TaskProgress` 位。自然完成归最后一次使两阀同时开启的鼠，[ServiceGoals.Current](../../src/RatLab.Advanced/ServiceGoals.cs)复核原身体。短清单、任务书和侦察共读同一状态，[TaskBook](../../src/RatLab.Advanced/Trials/TaskBook.Trials.cs)使用 [sinks 词条](../../src/RatLab.Advanced/Text/tasks.tsv)与同一秒数常量，地图无需再写任务文案。 |

**已有清单的例外。** `DrawCore` 发现任一扩展编号便走恢复分支，其中调用 `ServiceSinks.TryPrepare` 却没有处理失败。若隔离用例预置 1006 同时缺一只阀，任务仍在清单中，`_hold` 却未建立。不要把手塞任务号当作抽签通过。该分支至少要在验收中明确报告清单与机关不一致，正常抽签继续在写入前检查资格。

**地图只提供机关事实。** 现有 [环廊餐厅](../../extensions/RatLab.Rooms/NativeEastLoop.cs)移动原槽并校正水面，任务端可以直接读原对象。未来若同一房间出现多槽，再由布局指出本局选用的槽、所属房间和对应把手。分别读取两个组件的网络编号、实时把手碰撞体与位置，允许同一网络根。移动和复位仍由布局负责，沿用 [Restoring](../../src/RatLab.API/IRestaurantLayout.cs) 时机撤销依附状态。房主抽签早于 `InitLevel`，若尚不能确认这对机关就跳过候选。当前无须增加公开接口、地图包字段或逐帧坐标。

## 验收顺序

- **初始目标**。在隔离试验中固定可重复的原版候选和抽签输入，仍走房主真实抽取。对照 [GoalsPair](../../tests/RatLab.GoalsPair/README.md) 检查主客原始清单、最终顺序、星数、备用位、前两张明牌，以及个人帧与清单两种到达顺序。未揭晓时无交互、警报、文字泄露或侦察点。正式模式另跑 [旧编号拒绝](../../tests/RatLab.Smoke/TaskScenarios.cs)，不把试验开关带入发布包。
- **锁定和交接**。扩充 [SinkScenarios](../../tests/RatLab.Smoke/SinkScenarios.cs) 与 [计时测试](../../tests/RatLab.Tests/FaucetHoldTests.cs)。交换先开的房间与主客，关一阀后重开，另一项扣星触发锁。锁内迟到开关无效，锁时不累计。有效双开 7.875 秒未完成，再过 0.125 秒只结算一次。分别核对自然完成和上述世界牌反例。
- **掉线和换身**。一厨两鼠，最后开阀者在完成前断开或换身，另一只鼠保持存活。确认累计时间保留、团队照常扣星，个人分不转给新身或同号连接。若第三人重新形成双开，改查该操作者。结算后查两阀、提示、目标和计分板，返厅重开原生单槽，确认原版蓄水和署名恢复。
