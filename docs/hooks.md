# 本机游戏接口清单

Windows Steam App 3347910，Build 27255890。来自本机管理程序集、输入表、关卡及预制体的静态核对。仅保留自写摘要和接口名称，使用者需自己安装游戏。

## 插件接入的 23 次补丁注册

| 模块 | 类型与方法 | 时机 | 容易误判的点 |
| --- | --- | --- | --- |
| API | GameManager.InitializeWorld | 后 | 角色已生成，RatCage 引用在稍后的 InitLevel 设置 |
| API | RatController.TauntServerRpc | 后 | 房主自操作有两次经过的可能，原版执行后 TimeSinceTaunt 归零 |
| API | RatPickupInteractable.PickUpRatServerRpc | 前 | 核对目标对象、双方空手、保护窗口 |
| API | RatPickupInteractable.DropRatServerRpc | 前 | 仅允许实际持有者释放 |
| API | RatPickupInteractable.DropRatAndTeleportServerRpc | 前 | 同样验归属，防止迟到送笼 |
| Multiplayer | SteamNetworkManager.StartHost | 前 | 修改 uint 参数 maxMembers，原版调用点为 10 |
| Multiplayer | GameManager.GetChefStartClientIds | 后 | 只追加不重复玩家，保留原版首厨 |
| QoL | GameManager.GetChefStartClientIds | 后，Priority.Last | 厨师轮班按最终名额逐个调整随机人选。手动点名保留全部人选，等 Round.Started 再记录实际生成的厨师。停服或关闭开关时清空 |
| QoL | CageDoorInteractable.InteractionTime | 属性读取后 | 原版同帧读取两次，统计按帧复用 |
| QoL | SudokuObject.CompleteSudokuClientRpc | 后 | 房主确认完成后先记录局号。空笼或门开着也不保留第二次机会 |
| QoL | CageDoorInteractable.Update | 前 | 写回私有 openTimer，取消已开门的延迟读条 |
| Advanced | RatController.FixedUpdate | 前、后 | 只处理授权给当前拥有者的运动。前缀保存本帧体力，并给缓降或冲刺施加修正。后缀按规则结算体力 |
| Advanced | MusicPlayer.Update | 指令插入 | 屏息时忽略该厨师，稻草人期间用替身位置计算接近音乐。其他厨师照常计入 |
| Advanced | RatAnimation.LateUpdate | 指令替换 | 离体身体播放死亡姿势。被抱时沿用抱持动作，不写真实死亡状态 |
| Advanced | GoalExtensions.GetGoalLocation | 后 | 服务铃、电话、戒指和电脑的任务提示跟随落点。未换场时保留原值 |
| Advanced | GameManager.ShowAlertClientRpc | 前 | 雷幕只拦已知任务位置产生的新提示 |
| Advanced | GameManager.ShowAlertWithIdClientRpc | 前 | 同样检查已知的任务类型，保留捕鼠夹和听声 |
| Advanced | GameManager.TryPlayGoalAlert | 前 | 雷幕期间，厨师端跳过任务完成时另行生成的位置标记和定位音。任务结算、完成文字和提示音照常 |
| Advanced | Extensions.Play(EventReference, Vector3) | 前 | 厨师端只掩盖机关音效和发声位置都吻合的短音，含服务铃、电脑、电话、保险箱、警报器、咬线和开阀。按键取实时位置，敲锅、脚步和持续水声照常 |
| Advanced | Pentagram.CanBeInteractedBy | 后 | 身体尚在时不显示法阵复活。其他交互完全沿用原版 |
| Advanced | GameManager.CreateGhostRatServerRpc | 前 | 身体已交出控制权时忽略死后三秒的重复生成请求 |
| Advanced | GameManager.ReviveGhostRatServerRpc | 前 | 房主拒绝用临时幽灵创建第二个活鼠 |

## 核对权限与场景

- `CharacterController` 在物理子对象上。格斗者到笼子的距离、厨师听声、换位和假鼠起点都取 `CharacterController.transform.position`，根节点可能仍在出生点。
- `SprintAmountVar`、`IsSprintingVar`、`RatStateVar` 以及实际移动由拥有者控制。`HeldByVar` 和 `HeldRatVar` 的写入由房主执行。技能沿用 F 嘲讽，默认手柄为方向键右。被抱时能发出嘲讽，眩晕时不能。
- 原版 `TrapRatInteractable` 将送入笼、关门、提示与计分分开发送。拦截迟到送笼无法撤销已独立发出的其他消息。实测需对照角色位置和计分。
- 实图只有一个厨师出生点和一个结算替身展示位。厨师之间的身体层不互撞，起步时视觉可能重叠。枪仍只有一把。
- `RatCage/Sudoku` 是笼子的子对象，原版格子允许老鼠与幽灵操作。`ToggleCageServerRpc` 会分配救援分和奖励，数独分支只开门和播原版音效。
- 房间列表使用 Steam 大厅成员数。部分邀请走原版直连，连接数与大厅成员数可能不一致。容量设置没有额外的踢人功能。

## 不另打补丁的路径

- [换位](../src/RatLab.Advanced/Swap.cs)复用 `RatController.MoveToCageClientRpc`，由角色拥有者传送。方法名带 Cage，实际只处理位置和朝向。换位不调用送笼计分和关门流程。
- [侦察与追猎](../src/RatLab.Advanced/ScoutVision.cs)按真实角色骨骼网格单独绘制遮挡后的剪影。须对照实际画面，单看列表中有没有渲染器不足以证明看得见。
- [场景换位](../src/RatLab.Advanced/Restaurant.cs)移出旧房间遮挡组，保留其他网格的剔除。戒指盒与可拾取戒指分开处理。桌位编号由房主确定。
- [奶酪](../src/RatLab.Advanced/Bait.cs)监听真实持有者变化。报警、到期、厨师收回或换局都需清理订阅。[搬笼](../src/RatLab.Advanced/CageMove.cs)沿用 `NetworkTransform.Teleport` 和 `LocationVar`，保留原数独。

## 更新后复核

先运行 [本机验证](maintenance.md) 检查签名。再查接入点的调用顺序、RPC 执行端、写权限和相关场景是否仍然挂载。检查器能发现已知方法或字段缺失，无法判定权限或玩法语义是否改变。
