# 地图接入与随机房间

2026-12-28 · Rat Game Build 27255890 · v15 原型与开发提案

**当前实装**见[地图手册](../../extensions/RatLab.Rooms/README.md)与[现行路线试验](../history/routes-v23.md)。下文保留 v15 的八组摆位和旧生成器数字，不能用于估算本版种子通过率。

**先看厨师会不会改道。** 固定笼位和其他任务，轮流把警报器放在入口和餐厅西侧书柜，记录厨师从笼边先去哪个房间。若反复对照都走同一路线，就重新选点。等多个调用方确有相同需求时再共享选图和回收逻辑。

## 现有边界

原版负责选图、载入和初始化。[RatLab.MapLoader](../../extensions/RatLab.MapLoader/Map.cs) 首版只让房主观察普通对抗。[Round.Started](../../src/RatLab.API/Round.cs) 触发时[鼠笼可能还没赋值](../hooks.md)，因此等 `InitLevel` 返回后再采集[场景、已揭晓任务、地标与交互物](../../extensions/RatLab.MapLoader/MapSnapshot.cs)。组件编号仅用于本机当局比较。试摆警报器后可调用 `Map.RequestRefresh()`，对照位置与任务提示是否一起更新。

餐厅换场由 Advanced 管理。开启两项随机时，[Seating](../../src/RatLab.Advanced/Rules/Seating.cs) 从八套已审核的任务组合中抽一套，另抽法阵点。[Restaurant](../../src/RatLab.Advanced/Restaurant.cs) 按房主发来的编号找齐所需原件再移动，退出时恢复。电脑留在办公室，戒指的网络位置由房主处理。[现有协议](../protocol.md) 的 `Layout` 只表达这张表，无法描述房间连接。

## 离线验证原型

打开[守门与绕行](room-lab.html)。可以切换种子、守住一扇门、改走鼠洞，或改看厨师抱鼠回程。八间直廊和折廊只在共边开门。响铃与水阀各有两处候选，鼠窝和鼠笼固定。

在仓库根部运行 `node docs/research/verify-rooms.cjs`。脚本用另一种寻路方式核对每个起点和封门结果。种子 0–999 中 356 组通过、182 组断路、314 组有厨师走不过去的窄口、148 组可以守住同一扇门封死两个以上关键目标。这些数量只说明这个生成器和这组约束的关系，不代表真实餐厅的概率。

用 `node docs/research/verify-rooms.cjs 130` 看一个可复查的反转。守 C1 与 D1 间的门后，走到响铃从 5 步增加到 9 步，去水阀只要 6 步。这里能提出“队伍会换目标”的预测，不能证明真人真的改道。Unity 中还要验证身高、转弯净空、视线、遮挡、导航和出生点。离线图没有接入游戏。

## 三种试验怎么选

| 想改变什么 | 最小试验 | 哪种结果推翻方案 |
| --- | --- | --- |
| 原图新增任务插槽 | [警报器候选点](../slot-review.md)只验证过近端接近与一次计数。用原件试摆，普通鼠从出生点分两路往返，厨师从笼边拦截 | 只能靠传送接近，提示或声源留在入口，按一次计数异常，或厨师原地能守住两处 |
| 同一入口后的路线 | 固定走廊两端，房主在原创的直通间和折角间中抽一间。先测静态几何，随后绑定一个任务 | 鼠能通过但厨师抱鼠转不过弯，门后穿墙，任务无法往返，或换局后还有旧碰撞 |
| 独立原创关卡 | 用最小场景包验证选图、出生、完成一项主线、结算和返回大厅。逐步核对原生关卡标识与联网对象登记 | 本机能进场，客机却缺机关、无法结算，或回大厅再开原图时重复生成角色 |

[LethalLevelLoader 1.2.0](https://github.com/IAmBatby/LethalLevelLoader/blob/main/CHANGELOG.md) 把同一关卡的加权场景变体与室内生成规则分开。这里也可独立验证选图和拼房。[Edgar 的二维示例](https://github.com/OndrejNepozitek/Edgar-DotNet)先指定房间连通关系，再选模板。

三维门洞可参考 [DunGen 的连接规则](https://dungen-docs.aegongames.com/2.19/core-concepts/doorways/)。每个口标出局部中心、朝外方向、净宽高和通行对象。只接类型匹配、位置重合、朝向相反的口，封住闲置口，再检查房间重叠、导航、声音遮挡和跨门可见性。鼠洞能连通两房，仍要单独查厨师送笼路线。

## 多人怎样判定成功

**原创房间建议同步最终布局。** 房主发送局次、内容版本与摘要、房间实例及其模板、位置朝向、相连门口和任务绑定。种子留作复现。客机按清单摆放，中途加入时补收同一份布局和当前机关状态。

双端测试时故意打乱客机模板顺序。重连后两端应能穿过同一扇门、被同一面墙挡住，操作一次只增加一次进度。换局重放旧清单应无效果。另测客机缺包，预期在进入自定义地图前就能指出缺项，双方仍可选原图。

**待查。** Unity 的 [AssetBundle](https://docs.unity3d.com/6000.0/Documentation/Manual/AssetBundlesIntro.html) 按目标平台构建。场景包可以[列出场景路径](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AssetBundle.GetAllScenePaths.html)，用[完整路径在本机异步加载](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/SceneManagement.SceneManager.LoadSceneAsync.html)。[Netcode for GameObjects 2.4 的集成场景管理](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.4/manual/basics/scenemanagement/using-networkscenemanager.html)要求场景列入构建清单，另有网络加载与加入同步完成事件。本机游戏使用的包版本、场景管理方式和外部关卡注册入口仍需核实。首版观察工具不提供外部关卡加载或上述联机协商。
