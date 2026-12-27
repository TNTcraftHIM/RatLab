# 本机游戏接口清单

Windows Steam App 3347910，Build 27255890。来自本机管理程序集、输入表、关卡及预制体的静态核对。仅保留自写摘要和接口名称，使用者需自己安装游戏。

## 插件接入的 18 次补丁注册

| 模块 | 类型与方法 | 时机 | 容易误判的点 |
| --- | --- | --- | --- |
| API | GameManager.InitializeWorld | 后 | 角色已生成，RatCage 引用在稍后的 InitLevel 设置 |
| API | RatController.TauntServerRpc | 后 | 房主自操作有两次经过的可能，原版执行后 TimeSinceTaunt 归零 |
| API | RatPickupInteractable.PickUpRatServerRpc | 前 | 核对目标对象、双方空手、保护窗口 |
| API | RatPickupInteractable.DropRatServerRpc | 前 | 仅允许实际持有者释放 |
| API | RatPickupInteractable.DropRatAndTeleportServerRpc | 前 | 同样验归属，防止迟到送笼 |
| Multiplayer | SteamNetworkManager.StartHost | 前 | 修改 uint 参数 maxMembers，原版调用点为 10 |
| Multiplayer | GameManager.GetChefStartClientIds | 后 | 只追加不重复玩家，保留原版首厨 |
| QoL | CageDoorInteractable.InteractionTime | 属性读取后 | 原版同帧读取两次，统计按帧复用 |
| QoL | SudokuObject.CompleteSudokuClientRpc | 后 | 只在房主确认完成时执行，每局首次有效 |
| QoL | CageDoorInteractable.Update | 前 | 写回私有 openTimer，取消已开门的延迟读条 |
| Advanced | RatController.FixedUpdate | 前、后 | 只处理授权给当前拥有者的运动。前缀保存本帧体力，并给缓降或冲刺施加修正。后缀按规则结算体力 |
| Advanced | MusicPlayer.Update | 指令插入 | 只过滤输入老鼠音乐的 ChefDistance，保留对其他厨师的感知 |
| Advanced | GameManager.ShowAlertClientRpc | 前 | 雷幕只拦已知任务位置产生的新提示 |
| Advanced | GameManager.ShowAlertWithIdClientRpc | 前 | 同样检查已知的任务类型，保留捕鼠夹和听声 |
| Advanced | Pentagram.CanBeInteractedBy | 后 | 身体尚在时不显示法阵复活。其他交互完全沿用原版 |
| Advanced | GameManager.CreateGhostRatServerRpc | 前 | 身体已交出控制权时忽略死后三秒的重复生成请求 |
| Advanced | GameManager.ReviveGhostRatServerRpc | 前 | 房主拒绝用临时幽灵创建第二个活鼠 |

## 核对权限与场景

- `CharacterController` 在物理子对象上。格斗者到笼子、厨师听声、侦察和假警报避让都取 `CharacterController.transform.position`，根节点可能仍在出生点。
- `SprintAmountVar`、`IsSprintingVar`、`RatStateVar` 以及实际移动由拥有者控制。`HeldByVar` 和 `HeldRatVar` 的写入由房主执行。技能沿用 F 嘲讽，默认手柄为方向键右。被抱时能发出嘲讽，眩晕时不能。
- 原版 `TrapRatInteractable` 将送入笼、关门、提示与计分分开发送。拦截迟到送笼无法撤销已独立发出的其他消息。实测需对照角色位置和计分。
- 实图只有一个厨师出生点和一个结算替身展示位。厨师之间的身体层不互撞，起步时视觉可能重叠。枪仍只有一把。
- `RatCage/Sudoku` 是笼子的子对象，原版格子允许老鼠与幽灵操作。`ToggleCageServerRpc` 会分配救援分和奖励，数独分支只开门和播原版音效。
- 房间列表使用 Steam 大厅成员数。部分邀请走原版直连，连接数与大厅成员数可能不一致。容量设置没有额外的踢人功能。

## 更新后复核

先运行 [本机验证](maintenance.md) 检查签名。再查接入点的调用顺序、RPC 执行端、写权限和相关场景是否仍然挂载。检查器能发现已知方法或字段缺失，无法判定权限或玩法语义是否改变。
