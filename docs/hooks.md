# 本机游戏接口清单

Windows Steam App 3347910，Build 27255890。来自本机管理程序集、输入表、关卡及预制体的静态核对。仅保留自写摘要和接口名称，使用者需自己安装游戏。

## 插件接入的 35 次补丁注册

v13.1 中 API 注册 5 次，Config 0 次，QoL 8 次，Advanced 22 次。共涉及 30 个游戏方法。`ChefController.FixedUpdate` 与 `RatController.FixedUpdate` 的前缀和后缀各计一次，笼门时间、抓鼠和拾取各有两个模块参与。

| 模块 | 类型与方法 | 时机 | 容易误判的点 |
| --- | --- | --- | --- |
| API | GameManager.InitializeWorld | 后 | 角色已生成，RatCage 引用在稍后的 InitLevel 设置 |
| API | RatController.TauntClientRpc | 前 | 房主在原版清零 `TimeSinceTaunt` 后，核对在线玩家当前控制对象再按帧去重。迟到的旧鼠不能抢占这一帧 |
| API | RatPickupInteractable.PickUpRatServerRpc | 前 | 核对目标对象、双方空手、保护窗口 |
| API | RatPickupInteractable.DropRatServerRpc | 前 | 仅允许实际持有者释放 |
| API | RatPickupInteractable.DropRatAndTeleportServerRpc | 前 | 同样验归属，防止迟到送笼 |
| QoL | PickUpInteractable.PickupServerRpc | 前 | 仅检查预订牌。房主要求牌无人持有，当前操控的鼠自由、空手且未钻进容器。被抱后到达的旧请求无效 |
| QoL | PickUpInteractable.DropServerRpc | 前 | 预订牌只接受双向一致的放手请求 |
| QoL | PickUpInteractable.HardSetPosition | 前 | 原版传送期间若预订牌仍在同步，跳过这次持物对齐，继续执行启用控制器的步骤 |
| QoL | SteamNetworkManager.StartHost | 前 | RoomSize 修改 uint 参数 maxMembers，原版调用点为 10 |
| QoL | GameManager.GetChefStartClientIds | 后 | 普通对抗固定单厨。开启轮班时只调整随机选出的唯一人选，保留手动点名。等 Round.Started 再记录实际生成的厨师。停服或关闭开关时清空 |
| QoL | CageDoorInteractable.InteractionTime | 属性读取后 | 原版同帧读取两次，统计按帧复用 |
| QoL | SudokuObject.CompleteSudokuClientRpc | 后 | 房主确认完成后先记录局号。空笼或门开着也不保留第二次机会 |
| QoL | CageDoorInteractable.Update | 前 | 写回私有 openTimer，取消已开门的延迟读条 |
| Advanced | CageDoorInteractable.CanBeInteractedBy | 后 | 只为能操作的本机厨师提供空笼交互，射线和遮挡由原版处理 |
| Advanced | CageDoorInteractable.GetText | 后 | 复用原版交互键与提示位置，只替换搬笼时的说明 |
| Advanced | CageDoorInteractable.InteractionTime | 属性读取后 | 厨师搬空笼使用 0.8 秒，保留老鼠救援时长 |
| Advanced | CageDoorInteractable.GetStatusBarText | 后 | 厨师读条期间显示“正在搬笼” |
| Advanced | CageDoorInteractable.CompleteStatusInteraction | 前 | 完成时按在线玩家当前控制的厨师复核，取消不计冷却，搬笼不触发开门、计分或成就 |
| Advanced | ChefController.FixedUpdate | 前、后 | 本机厨师在飞扑期间按起手方向移动，碰墙结束位移。抱鼠加速只在本次物理步调整原版加速度，结束后恢复 |
| Advanced | RatPickupInteractable.CanBeInteractedBy | 前 | 飞扑中不发起抓鼠，房主另用原有禁抓检查复核 |
| Advanced | RatController.FixedUpdate | 前、后 | 只处理授权给当前拥有者的运动。前缀保存本帧体力，并给缓降或冲刺施加修正。后缀按规则结算体力 |
| Advanced | PlayerController.PerformInteractions | 前 | 隐身厨师清空候选，保留原生取消流程 |
| Advanced | RatPickupInteractable.PickUpRatServerRpc | 前 | 房主拒收隐身厨师的抓鼠请求，显形后不代抓 |
| Advanced | PickUpInteractable.PickupServerRpc | 前 | 房主拒收隐身厨师拾取，老鼠拿放不受影响 |
| Advanced | Interactable.StartTimedInteractionServerRpc | 前 | 隐身期间不允许新读条，仍可取消先前读条 |
| Advanced | Interactable.PerformTapServerRpc | 前 | 隐身期间不推进连按交互 |
| Advanced | FootstepPlayer.PlaySound | 前 | 只拦当前隐身厨师的脚步以及同一回调中的镜头震动 |
| Advanced | MusicPlayer.Update | 指令插入 | 屏息时忽略厨师的接近距离，稻草人期间用替身位置计算接近音乐。隐身鬼保留接近音乐，仅滤除视野内的跳吓 |
| Advanced | RatAnimation.LateUpdate | 指令替换 | 离体身体播放死亡姿势。被抱时沿用抱持动作，不写真实死亡状态 |
| Advanced | GoalExtensions.GetGoalLocation | 后 | 服务铃、电话和戒指的地点提示只显示本局所在房间。电脑始终指向办公室。未换场时保留原值 |
| Advanced | Pentagram.CanBeInteractedBy | 后 | 身体尚在时不显示法阵复活。其他交互完全沿用原版 |
| Advanced | GameManager.CreateGhostRatServerRpc | 前 | 身体已交出控制权时忽略死后三秒的重复生成请求 |
| Advanced | GameManager.ReviveGhostRatServerRpc | 前 | 房主拒绝用临时幽灵创建第二个活鼠 |

## 核对权限与场景

- 换场或恢复原位时调用 `GameScreen.InitializePlanElements` 重建任务卡，再用 `UpdateTodo` 刷新简短提示。换局时应分别核对两处文字，确认同一任务未沿用上局房间名。
- `CharacterController` 在物理子对象上。厨师听声、换位和侦察任务测距取 `CharacterController.transform.position`。假鼠起点使用 `AllVisuals.position` 并按地面高度校正。
- `SprintAmountVar`、`IsSprintingVar`、`RatStateVar` 以及实际移动由拥有者控制。`HeldByVar` 和 `HeldRatVar` 的写入由房主执行。技能沿用 F 嘲讽，默认手柄为方向键右。被抱时能发出嘲讽，眩晕时不能。
- 原版 `TrapRatInteractable` 将送入笼、关门、提示与计分分开发送。拦截迟到送笼无法撤销已独立发出的其他消息。实测需对照角色位置和计分。
- 实图只有一个厨师出生点和一个结算替身展示位。QoL 只调整大厅容量，保留原版单厨名额。
- [搬笼](../src/RatLab.Advanced/CageMove.cs)复用 `NetworkTransform.Teleport` 与 `LocationVar`，成功后用原生位置标记提示所有人。`RatCage/Sudoku` 是笼子的子对象，原版格子允许老鼠与幽灵操作。`ToggleCageServerRpc` 会分配救援分和奖励，数独分支只开门和播原版音效。
- 房间列表使用 Steam 大厅成员数。部分邀请走原版直连，连接数与大厅成员数可能不一致。容量设置没有额外的踢人功能。

## 不另打补丁的路径

- [本地相机诊断](../src/RatLab.Config/ViewDiagnostics.cs) 在大厅或对局中每秒采样一次，持续六次异常才记一条 [RatLab.View]。恢复后再记一次。只记录场景、角色数、遮罩和相机距离，不改画面、输入或玩家位置。
- [稻草人折返](../src/RatLab.Advanced/Recall.cs) 复用假人坐标与原版角色拥有者传送。房主检查落脚点、计时与禁抓，其他人只播放预告。

- [Config](../src/RatLab.Config/Plugin.cs) 注册原生界面，通过 [Panel](../src/RatLab.API/Panel.cs) 的帧更新处理 F8。[大厅便签](../src/RatLab.Config/LobbyNote.cs) 使用原版使用键与本地瞄准检测，其他可交互物优先。便签不创建网络对象。
- [双炉齐鸣](../src/RatLab.Advanced/BonusOvens.cs) 只读餐厅两台 `MicrowaveTimerInteractable` 的 `IsOnVar` 与对应炉门的 `IsOpenVar`。两台炉和门均已生成才显示进度。开门时即便计时器仍为开，也按停机处理。

- [换位](../src/RatLab.Advanced/Swap.cs)复用 `RatController.MoveToCageClientRpc`，由角色拥有者传送。方法名带 Cage，实际只处理位置和朝向。换位不调用送笼计分和关门流程。离体中的活身体可被换走，幽灵的控制权和离体截止时间保持不变。
- [侦察与通灵](../src/RatLab.Advanced/ScoutVision.cs)按真实角色骨骼网格单独绘制遮挡后的剪影。[任务标记](../src/RatLab.Advanced/NativeHud.cs)每帧以侦察鼠的角色控制器位置为起点，按三维距离平方选择最近一项已揭晓且未完成的任务。只保留该项标记，隐身中的厨师不画剪影。实测需对照厨师的位置、遮挡后的剪影和任务实际落点。
- [场景换位](../src/RatLab.Advanced/Restaurant.cs)仅在餐厅按房主下发的[方案号和法阵点](protocol.md#frame)移动原版装置。移动的模型脱离旧房间遮挡组，其余网格保留剔除。服务铃警报和小地图随布局刷新，家具和办公室电脑保持原位。
- 各端摆放戒指盒时更新 `RespawnIfBelowMap.spawnPos`。只有房主同步从未被拿过的戒指，玩家持有或拿过再放下的戒指保留当前位置。

## 更新后复核

先运行[本机验证](maintenance.md)。[契约检查器](../tests/RatLab.ContractCheck/Program.cs)核对补丁参数和转译目标签名，检查嘲讽计时清零顺序、接近音乐的距离来源和离体动画的倒地判断。再到游戏中复核 RPC 执行端、写权限与场景挂载。
