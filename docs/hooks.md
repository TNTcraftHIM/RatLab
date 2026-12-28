# 本机游戏接口清单

Windows Steam App 3347910，Build 27255890。来自本机管理程序集、输入表、关卡及预制体的静态核对。仅保留自写摘要和接口名称，使用者需自己安装游戏。

## 插件接入的 62 次补丁注册

v15 中 API 注册 5 次，Config 0 次，QoL 8 次，Advanced 49 次，共涉及 53 个游戏方法。厨师和老鼠的 `FixedUpdate` 各有一对前后缀。`GameManager.CheckWinConditions` 同时接入锁机的前后缀和内鬼胜负判定的指令改写。`GameCamera.LateUpdate` 有一次指令替换和一个后缀。笼门时间和拾取各有两个模块参与。抓鼠共有三个前缀，分别处理持有校验、隐身和套身。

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
| Advanced | RatController.FixedUpdate | 前、后 | 套身外层鼠跟随傀儡师，被投出的鼠由拥有者按物理步移动。这两种情况跳过自身运动。其余鼠按拥有者处理缓降、攀墙和冲刺，后缀按规则结算体力 |
| Advanced | PlayerController.PerformInteractions | 前 | 隐身厨师清空候选，保留原生取消流程 |
| Advanced | RatPickupInteractable.PickUpRatServerRpc | 前 | 房主拒收隐身厨师的抓鼠请求，显形后不代抓 |
| Advanced | RatPickupInteractable.PickUpRatServerRpc | 前 | 命中套身中的傀儡师时，房主改用外层鼠自己的原版抓取入口，仍受禁抓与隐身限制 |
| Advanced | PickUpInteractable.PickupServerRpc | 前 | 房主拒绝隐身厨师和套身外层鼠迟到的拾取请求 |
| Advanced | Interactable.StartTimedInteractionServerRpc | 前 | 隐身厨师和套身外层鼠不能新开读条，仍可取消先前读条 |
| Advanced | Interactable.PerformTapServerRpc | 前 | 隐身厨师和套身外层鼠不能推进连按交互 |
| Advanced | FootstepPlayer.PlaySound | 前 | 只拦当前隐身厨师的脚步以及同一回调中的镜头震动 |
| Advanced | MusicPlayer.Update | 指令插入 | 屏息时忽略厨师的接近距离，稻草人期间用替身位置计算接近音乐。隐身鬼保留接近音乐，仅滤除视野内的跳吓 |
| Advanced | InteractElement.UpdateText | 后 | 在原版刷新按键文字后，保留当前技能的动作名。临时观战时收起挑衅和表情，保留语音按钮 |
| Advanced | RatAnimation.LateUpdate | 指令替换 | 离体身体播放死亡姿势。被抱时沿用抱持动作，不写真实死亡状态 |
| Advanced | GoalExtensions.GetGoalLocation | 后 | 服务铃、电话和戒指的地点提示只显示本局所在房间。电脑始终指向办公室。未换场时保留原值 |
| Advanced | Pentagram.CanBeInteractedBy | 后 | 身体尚在时不显示法阵复活。其他交互完全沿用原版 |
| Advanced | GameManager.CreateGhostRatServerRpc | 前 | 身体已交出控制权时忽略死后三秒的重复生成请求 |
| Advanced | GameManager.ReviveGhostRatServerRpc | 前 | 房主拒绝用临时幽灵创建第二个活鼠 |
| Advanced | PlayerController.CanControlCharacter | 后 | 仅被套活鼠的本机暂停角色输入，保留控制人身份 |
| Advanced | GameScreen.UpdateEmoteMenu | 前 | 表情轮盘单独读按键。临时观战时让本次调用走无角色分支，收起已开的轮盘 |
| Advanced | HatHolder.SetIndex | 前 | 只将傀儡师本次戴帽的编号换成外层鼠的编号，两人的帽子网络变量保持原值 |
| Advanced | RatController.InFirstPerson | 后 | 临时观战时两只鼠都按傀儡师的第一人称开关处理显隐。自由镜头、结算和装扮界面沿用原版 |
| Advanced | GameCamera.LateUpdate | 指令替换 | 只在本次相机更新中改换跟随对象、屏蔽被套者的转向输入 |
| Advanced | GameCamera.LateUpdate | 后 | 观战期间及交还镜头首帧，检查身体到最终镜位的障碍。遇阻时收回镜头并清零 `camVelo` |
| Advanced | GameManager.CheckWinConditions | 前、后 | 前缀记下餐厅星数，后缀比较原版结算结果。同一批完成两项只起一次锁，星数归零时不再上锁 |
| Advanced | GameManager.GoalIsCompleteNow | 前 | 锁内返回未完成，跳过任务扣星。原版仍检查存活、入笼等其他胜负条件 |
| Advanced | Interactable.StartInteract | 前 | 锁内暂停已揭晓任务的新交互，允许玩家放下本人持有的任务物。吹蜡烛单独匹配任务 |
| Advanced | Interactable.LateUpdate | 前 | 房主暂停正在计时的主线任务装置，松开取消仍走原版 |
| Advanced | SinkOverflow.Update | 前 | 锁内暂停水槽蓄水及溢出判定 |
| Advanced | BeerTapGoal.Update | 前 | 暂停累计啤酒龙头开启时长 |
| Advanced | GasLeakGoal.Update | 前 | 暂停根据已开阀门比例判定漏气任务完成 |
| Advanced | Computer.Update | 前 | 暂停按当前题号判定电脑任务完成 |
| Advanced | SafeInteractable.Update | 前 | 暂停保险箱密码核对和输码超时 |
| Advanced | PhoneInteractable.Update | 前 | 暂停电话号码核对和输码超时 |
| Advanced | ClogToiletInteractable.Update | 前 | 暂停检测投入物，避免锁内消耗物品并增加堵塞进度 |
| Advanced | GameManager.CheckWinConditions | 指令改写 | 策反后只在存活与全员入笼判定中排除内鬼和离线鼠。保留原版扣星、计分和关门两秒的判定 |
| Advanced | GameScreen.UpdateRatStats | 后 | 厨师视察后才从 `LatestRatReport` 的对应分类减去内鬼。空笼检查仍读取真实身体 |
| Advanced | GameManager.UnlockSteamAchievement | 前 | 静态方法。内鬼在鼠队获胜时不能领取击败厨师或机器人的鼠胜成就 |
| Advanced | GameManager.UnlockHat | 前 | 同一场景只拦截鼠胜帽子 `bow`，不代发厨师奖励 |
| Advanced | ScoreScreen.GetScore | 前 | 只把内鬼的胜利加分切换到厨师阵营，沿用本人的任务、进食与救援等统计 |
| Advanced | GameManager.GetNameForScoreData | 后 | 记分榜上只给内鬼本人的鼠队行加 `[内鬼]` 前缀 |
| Advanced | ScoreScreen.EnterScreen | 后 | 原版已安排各人胜负动作。只修正内鬼的结算替身，厨师胜则庆祝，鼠胜则落败 |

## 核对权限与场景

- 换场或恢复原位时调用 `GameScreen.InitializePlanElements` 重建任务卡，再用 `UpdateTodo` 刷新简短提示。换局时应分别核对两处文字，确认同一任务未沿用上局房间名。
- `CharacterController` 在物理子对象上。厨师听声、换位和侦察任务测距取 `CharacterController.transform.position`。假鼠起点使用 `AllVisuals.position` 并按地面高度校正。
- `SprintAmountVar`、`IsSprintingVar`、`RatStateVar` 以及实际移动由拥有者控制。`HeldByVar` 和 `HeldRatVar` 的写入由房主执行。技能沿用 F 嘲讽，默认手柄为方向键右。被抱时能发出嘲讽，眩晕时不能。
- [套身抓取](../src/RatLab.Advanced/Puppet.cs)在 `Priority.Last` 读取 `__runOriginal`，先前的前缀已拒绝时不再转抓。直接选中外层仍走原版。命中内层时，外层抓取失败也不能改抓内层。验证时同时检查鼠的 `HeldByVar` 和厨师的 `HeldRatVar`。
- [套身外观](../src/RatLab.Advanced/PuppetLook.cs)只借外层鼠的皮肤和帽子。傀儡师本体照常行动，保留自己的动作、表情和眼睛。外层鼠的模型和后到的帽子暂时隐藏，解除后恢复。原版 `PlayerController.Update` 每帧重新读取本人的 `HatIndexVar`。
- [临时观战](../src/RatLab.Advanced/PuppetView.cs)只借用镜头。原版第一人称眼位由 `ClientNetworkTransform` 同步，第三人称跟随角色，傀儡师的本地绕身角没有同步。按键说话由 `GameManager.Update` 读取，语音追踪仍看 `IsControlled` 和 `ControllingClientIdVar`。实测需分别核对两端视角、语音归属和脱离后的输入。
- 本版原生 `GameCamera.BlocksCamera` 恒为假。观战后缀按视场角、画幅和近裁面计算扫球半径。如果起点已和障碍重叠，本帧清空相机剔除遮罩，下一帧由原版重设。实测需分别核对贴墙、冲刺和解除套身后的首帧。
- [锁机](../src/RatLab.Advanced/GoalLock.cs)只管原版当前主线。房主暂停结算与装置推进，各端按[同步截止时间](protocol.md#frame)拦截新交互。已发出的交付、按键等 RPC 仍可到达，解锁后由原版复判。不要在 `GoalIsCompleteNow` 的前缀中调用 `GoalIsActive`，后者会重填原版正在遍历的任务列表。
- [内鬼结算](../src/RatLab.Advanced/MoleResult.cs)需要跨过停局时刻。原版 `EndGame` 先写 `CurrentGameState`，再写 `CurrentGameResult`。保存内鬼玩家编号到记分榜结束，换场立即清理。复核时同时看内鬼的得分、名字与动作，以及其他玩家和下一局的正常奖励。
- 原版 `TrapRatInteractable` 将送入笼、关门、提示与计分分开发送。拦截迟到送笼无法撤销已独立发出的其他消息。实测需对照角色位置和计分。
- 实图只有一个厨师出生点和一个结算替身展示位。QoL 只调整大厅容量，保留原版单厨名额。
- [搬笼](../src/RatLab.Advanced/CageMove.cs)复用 `NetworkTransform.Teleport` 与 `LocationVar`，成功后用原生位置标记提示所有人。`RatCage/Sudoku` 是笼子的子对象，原版格子允许老鼠与幽灵操作。`ToggleCageServerRpc` 会分配救援分和奖励，数独分支只开门和播原版音效。
- 房间列表使用 Steam 大厅成员数。部分邀请走原版直连，连接数与大厅成员数可能不一致。容量设置没有额外的踢人功能。

## 不另打补丁的路径

- [牧羊人](../src/RatLab.Advanced/Shepherd.cs)策反时检查双方持有关系，复用 `Capture.TryEscape` 放手。内鬼沿用本人的鼠身体和控制权。房主根据玩家编号维持活鼠饱食度，复活后核对新身体。
- [内鬼报点](../src/RatLab.Advanced/MoleVision.cs)按 F 提交[身体编号与镜头参数](protocol.md#moleview)。房主从第一人称眼位或第三人称模型位置还原镜头，检查镜头路径、画幅、原版可见点与遮挡。套身中的鼠只按实际行动的本体判定。有效请求先计冷却，每个命中位置只向牧羊人单发 `Echo`。实测时对照内鬼实际画面、厨师标记和其他人的收件记录。
- [保龄球投手](../src/RatLab.Advanced/Bowling.cs)预警后复核原来抱住的鼠或拿着的药瓶。投鼠走 `DropRatServerRpc`，拥有者在实际脱手后移动，房主按同步轨迹判定命中。活鼠相撞复用 `StunClientRpc`。[投药瓶](../src/RatLab.Advanced/BowlingPoison.cs)先走 `PickUpInteractable.Drop`，等原版清零速度、收回物权后再给原刚体初速度。命中扣一次药量，目标拥有者通过 `PoisonMeClientRpc` 中毒。
- [本地相机诊断](../src/RatLab.Config/ViewDiagnostics.cs) 在大厅或对局中每秒采样一次，持续六次异常才记一条 [RatLab.View]。恢复后再记一次。只记录场景、角色数、遮罩和相机距离，不改画面、输入或玩家位置。
- [稻草人折返](../src/RatLab.Advanced/Recall.cs) 复用假人坐标与原版角色拥有者传送。房主检查落脚点、计时与禁抓，其他人只播放预告。

- [Config](../src/RatLab.Config/Plugin.cs) 注册原生界面，通过 [Panel](../src/RatLab.API/Panel.cs) 的帧更新处理 F8。[大厅便签](../src/RatLab.Config/LobbyNote.cs) 使用原版使用键与本地瞄准检测，其他可交互物优先。便签不创建网络对象。
- [双炉齐鸣](../src/RatLab.Advanced/BonusOvens.cs) 只读餐厅两台 `MicrowaveTimerInteractable` 的 `IsOnVar` 与对应炉门的 `IsOpenVar`。两台炉和门均已生成才显示进度。开门时即便计时器仍为开，也按停机处理。

- [换位](../src/RatLab.Advanced/Swap.cs)复用 `RatController.MoveToCageClientRpc`，由角色拥有者传送。方法名带 Cage，实际只处理位置和朝向。换位不调用送笼计分和关门流程。离体中的活身体可被换走，幽灵的控制权和离体截止时间保持不变。
- [侦察与通灵](../src/RatLab.Advanced/ScoutVision.cs)按真实角色骨骼网格单独绘制遮挡后的剪影。[任务标记](../src/RatLab.Advanced/NativeHud.cs)每帧以侦察鼠的角色控制器位置为起点，按三维距离平方选择最近一项已揭晓且未完成的任务。只保留该项标记，隐身中的厨师不画剪影。实测需对照厨师的位置、遮挡后的剪影和任务实际落点。
- [场景换位](../src/RatLab.Advanced/Restaurant.cs)仅在餐厅按房主下发的[方案号和法阵点](protocol.md#frame)移动原版装置。移动的模型脱离旧房间遮挡组，其余网格保留剔除。服务铃警报和小地图随布局刷新，家具和办公室电脑保持原位。
- 各端摆放戒指盒时更新 `RespawnIfBelowMap.spawnPos`。只有房主同步从未被拿过的戒指，玩家持有或拿过再放下的戒指保留当前位置。

## 更新后复核

先运行[本机验证](maintenance.md)。[契约检查器](../tests/RatLab.ContractCheck/Program.cs)核对补丁参数和转译目标签名，检查嘲讽清零顺序、接近音乐的距离来源和离体动画的倒地判断。套身另查抓取关系、换肤与戴帽、相机取景和遮挡、语音输入的调用位置。锁机另查扣星分支、交互读条与各装置写入完成状态的位置。

牧羊人另查报点取景与收件人、关笼判定和结算顺序。投手另查药瓶脱手、速度和中毒入口。静态检查只能确认这些调用仍在预期位置。再到游戏中核对 RPC 执行端、场景遮挡、碰撞轨迹和记分榜显示。
