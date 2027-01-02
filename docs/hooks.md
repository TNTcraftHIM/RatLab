# 本机游戏接口清单

Windows Steam App 3347910，Build 27255890。来自本机管理程序集、输入表、关卡及预制体的静态核对。仅保留自写摘要和接口名称，使用者需自己安装游戏。

## 核心插件的补丁注册

按[维护手册](maintenance.md#分层验证)对同一提交的 Release 程序集运行 [ContractCheck](../tests/RatLab.ContractCheck/Program.cs)。它逐个核对四个核心插件的补丁注册、原版签名和外部成员引用，并输出本次构建的计数。表中「前、后」和「前、终结器」各算两次。同一原版签名即使接入多次，也只算一个目标。地图插件另见[地图扩展接入点](#地图扩展接入点)。

开发版（未发布）按 `ContractCheck` 预期共 175 次注册，API 9 次、Config 0 次、QoL 12 次、Advanced 154 次。

v53 为 157 次注册，其中 Advanced 143 次。v54 在已有的 `RatController.MoveToCageClientRpc` 上新增 [WarpFx.Arrival](../src/RatLab.Advanced/WarpFx.cs) 后缀，原版方法总数不变。决斗的即时反馈沿用已有开火前缀。v55 的大厅与停服回调隔离沿用原事件订阅，补丁数与 v54 相同。v54 和 v55 的四个核心插件共 158 次，Advanced 144 次。

[PoisonGuard](../src/RatLab.Advanced/PoisonGuard.cs) 有两个前缀和两个后缀，[TrapSource](../src/RatLab.Advanced/TrapPreview.cs) 有一次指令替换和一个前缀。中途加入的三处钩子由 API 登记，并在原版加载开始时检查是否错过大厅登记。Advanced 不再拦截法阵扣次，[联机项目](../src/RatLab.Advanced/RatLab.Advanced.csproj)排除电脑改题和推瓶重量的 4 处旧补丁，以及 [Trials 中的 13 处](#隔离试验的接入记录)。

**正式联机登记七项扩展任务。** v44 新增 `CandleInteractable.GetText` 后缀，让回头点灯可以显示原版点火提示。原版 18 项任务保留。下表只列正式项目编入的入口。共享入口仍可能包含隔离试验使用的分支，正式房规不会启用那些分支。

厨师和老鼠的 `FixedUpdate` 各有一对前后缀。`Interactable.StartTimedInteractionServerRpc` 的前缀限制交互，两个后缀分别处理队友续治和鼠夹复位。`GameManager.CheckWinConditions` 同时接入锁机的前后缀和内鬼胜负判定的指令改写。`GameCamera.LateUpdate` 有一次指令替换和两个后缀。抓鼠请求的前缀处理持有校验、隐身、套身和抓取前状态。后缀分别核对机器厨师交接和[整局抓取次数](#房主整局统计)。

| 模块 | 类型与方法 | 时机 | 容易误判的点 |
| --- | --- | --- | --- |
| API | GameManager.StartLoadLevelClientRpc | 前 | [LobbySync](../src/RatLab.API/LobbySync.cs) 为跳过大厅首帧的连接补登记。同一加载过程沿用已登记的连接 |
| API | GameManager.InitializeWorld | 后 | [Round](../src/RatLab.API/Round.cs) 在房主开局时登记本局的停服回调。角色已生成，`RatCage` 引用在稍后的 `InitLevel` 设置 |
| API | RatController.TauntClientRpc | 前 | 房主在原版清零 `TimeSinceTaunt` 后，核对在线玩家当前控制对象再按帧去重。迟到的旧鼠不能抢占这一帧 |
| API | RatPickupInteractable.PickUpRatServerRpc | 前 | 核对目标对象、双方空手、保护窗口 |
| API | RatPickupInteractable.DropRatServerRpc | 前 | 仅允许实际持有者释放 |
| API | RatPickupInteractable.DropRatAndTeleportServerRpc | 前 | 同样验归属，防止迟到送笼 |
| API | NetworkConnectionManager.HandleConnectionApproval | 前、后 | [LateJoin](../src/RatLab.API/LateJoin.cs) 只在当前房主有生效的名单锁时拒绝新连接。保留原版拒绝、房主自己和已经登记的连接。若本次拒绝连带清掉了房主已有的批准状态，后缀恢复该状态 |
| API | GameCanvas.ShowDisconnectedModal | 后 | 仅在断开原因匹配本次名单锁的固定提示时，显示本机语言的返厅后再加入说明 |
| QoL | GasLeakGoal.Awake | 后 | [GasMist](../src/RatLab.QoL/GasMist.cs) 将主雾粒子上限降至 25，每个旋钮每秒最多发射约 3.33 个。任务进度和开阀判定照旧 |
| QoL | IntroScreen.OnEnable | 后 | [IntroReminder](../src/RatLab.QoL/IntroReminder.cs) 仅在本机实际进入原版介绍页时，在翻页按钮下方加入或复用“下次不再提醒”勾选行。画布初始化时预先激活页面不触发添加 |
| QoL | PickUpInteractable.PickupServerRpc | 前 | 房主要求预订牌无人持有，当前操控的鼠自由、空手且未钻进容器。双方确认持牌后，忽略这只鼠迟到的其他拾取请求 |
| QoL | PickUpInteractable.DropServerRpc | 前 | 预订牌只接受双向一致的放手请求。已确认持牌的鼠收到其他物品的迟到放手请求时保留预订牌 |
| QoL | PickUpInteractable.HardSetPosition | 前 | 原版传送期间若预订牌仍在同步，跳过这次持物对齐，继续执行启用控制器的步骤 |
| QoL | SteamNetworkManager.StartHost | 前 | RoomSize 修改 uint 参数 maxMembers，原版调用点为 10 |
| QoL | BigRotatingDoorInteractable.__rpc_handler_1837078540 | 前 | [RoomDoor.Receive](../src/RatLab.QoL/RoomDoor.cs) 在房主端按发送者查受控幽灵及名下活鼠。仅对全开房门拦截死亡幽灵妨碍厨师通过的关门请求。留缝、活鼠、离体通灵师和其他门照常 |
| QoL | CageDoorInteractable.InteractionTime | 属性读取后 | 原版同帧读取两次，统计按帧复用 |
| QoL | SudokuObject.CompleteSudokuClientRpc | 后 | 房主确认完成后先记录局号。空笼或门开着也不保留第二次机会 |
| QoL | CageDoorInteractable.Update | 前 | 写回私有 openTimer，取消已开门的延迟读条 |
| QoL | ScoreScreen.EnterScreen | 前、后 | [ResultsFit](../src/RatLab.QoL/ResultsFit.cs) 填表前还原上一局的缩放和第二张表，立即清掉旧行。填完后最后执行，等 Advanced 放好内鬼的表再量整列高度 |
| Advanced | TrapRatInteractable.CanBeInteractedBy | 后 | 本机厨师瞄准笼身且原版不提供送鼠交互时，记录本帧命中的笼门对象。继续让原版寻找其他可用交互 |
| Advanced | GameScreen.GetTextForInteractionKey | 后 | 仅在搬空笼时用[长按提示](../src/RatLab.Advanced/Text/cage.tsv)标明当前使用键，保留改键与其他交互的显示 |
| Advanced | CageDoorInteractable.CanBeInteractedBy | 后 | 只为能操作的本机厨师提供空笼交互，射线和遮挡由原版处理 |
| Advanced | CageDoorInteractable.GetText | 后 | 复用原版交互键与提示位置，只替换搬笼时的说明 |
| Advanced | CageDoorInteractable.InteractionTime | 属性读取后 | 厨师搬空笼使用 0.8 秒，保留老鼠救援时长 |
| Advanced | CageDoorInteractable.GetStatusBarText | 后 | 厨师读条期间显示“正在搬笼” |
| Advanced | CageDoorInteractable.CompleteStatusInteraction | 前 | 完成时按在线玩家当前控制的厨师复核。筛完没有合格笼位时，仅向操作者发送 `NoCageSite`。取消和失败不计冷却，搬笼不触发开门、计分或成就 |
| Advanced | ChefController.FixedUpdate | 前、后 | 猜碗仅在准备阶段清除水平惯性，开场后恢复原版移动。[ChefMovement](../src/RatLab.Advanced/ChefMovement.cs) 与技能提示共用 [CloakRules.SpeedPercent](../src/RatLab.Advanced/Rules/CloakRules.cs) 和服务器时间。渐隐保留原加速度，完全隐身时加速，渐显时先减速再恢复，显形后有 1 秒短冲。隐行修正为零时再看抱鼠、报点或循迹。前缀调整行走和蹲走加速度并施加拉扯，后缀恢复原值并扣除本步临时侧移分量 |
| Advanced | RatController.FixedUpdate | 前、后 | 套身外层鼠跟随傀儡师。受困鼠保留重力与地面碰撞，被机器厨师扣住的鼠跟随其手部。猜碗准备、等方向回中或定身时清除水平惯性与缓存跳跃，保留重力与落地。决斗鼠在本人物理步加速。其余鼠按原规则处理缓降、攀墙和冲刺。后缀按实际冲刺消耗追加追猎与伤势的体力开销 |
| Advanced | RatController.Update | 后 | [Movement.AfterInput](../src/RatLab.Advanced/Movement.cs) 在猜碗准备阶段、被定身或遭扣留时清除 `inputJumpStart` 和 `inputJumpEnd`，避免解禁后自动起跳 |
| Advanced | RatController.Update | 后 | [QuietStep.Toggle](../src/RatLab.Advanced/QuietStep.cs) 在原版读完冲刺键后读 `Prone`，切换幽影的静步。起跑、失去控制或正在长按互动时不进入 |
| Advanced | RatController.Update | 指令插入 | [笼内饥饿](../src/RatLab.Advanced/CageHunger.cs)只乘原版自然消耗的减数，不改变写入次数、空腹宽限、进食恢复和技能扣费。原版算式不匹配时保留原消耗并记告警 |
| Advanced | RatController.Update | 指令替换 | [PuppetView](../src/RatLab.Advanced/PuppetView.cs) 在原版检查 `IsEmoting` 选择镜头时让披物者用第三人称，保留原版绕身和恢复朝向 |
| Advanced | RatPickupInteractable.DropRatAndTeleportServerRpc | 前、后 | API 验完双向持有后，房主核对真人厨师和送笼落点。新关押在放手后最多等 2 秒，确认鼠身入笼才计次。原地抓放沿用同一鼠身已确认的关押，无需重等落地 |
| Advanced | RatController.MoveToCageClientRpc | 前 | 房主的 [CageHunger.Moving](../src/RatLab.Advanced/CageHunger.cs) 清除该鼠身旧的等待或关押。原版送笼由外层抓放前后缀传递已计次标记。魔术师换位、倒吊人传入笼内都不增加送笼次数 |
| Advanced | RatController.MoveToCageClientRpc | 后 | [WarpFx.Arrival](../src/RatLab.Advanced/WarpFx.cs) 只在启用职业的客机为已生成的鼠播放落点烟声。缺少笼子或目标点时跳过。落点距 `RatTargetTransform` 不超过 0.1 米时也跳过，普通送笼与同点入笼的倒吊人都不播 |
| Advanced | GameCamera.LateUpdate | 后 | [视野确认](../src/RatLab.Advanced/Network/ScoutSight.cs)每秒至多采样 15 次，按真人厨师最终相机的视口、渲染层、实体遮挡和可见点判定。房主按当前身份转发，信号不含位置 |
| Advanced | PickUpInteractable.CompleteInstantInteraction | 前 | 记录本机厨师主动拾取的那把枪。房主自动配枪会直接调用 `PickupServerRpc`，不经过这里 |
| Advanced | GunInteractable.Update | 前 | [开局发枪和主动召回](../src/RatLab.Advanced/DuelSupply.cs)时对齐 `lastHeldBy`，避免自动装备触发原版拿枪成就和帽子。平时手动拾取照常 |
| Advanced | GunInteractable.GetText | 前 | 决斗用枪的射击行显示本场剩余弹数。普通枪沿用原版 `BulletCountVar` |
| Advanced | GunInteractable.CompleteInstantInteraction | 前 | [DuelGun.Shoot](../src/RatLab.Advanced/DuelGun.cs) 沿用原枪按键，`Active` 时改送枪编号、余弹、截止时刻和准星射线，普通弹数为零也可开火。`Hit` 时禁止再开枪。客机枪手发出请求后当帧调用 [DuelFlash.Play](../src/RatLab.Advanced/DuelFlash.cs)，命中与扣弹仍由房主裁决 |
| Advanced | GunInteractable.ShootServerRpc | 前 | 决斗中及失败短晕期间截住该枪的原版开火请求，防止扣普通弹药、击杀、解锁和记分 |
| Advanced | GunInteractable.GunEffectClientRpc | 前 | 决斗中该枪的回传效果只在对手鼠的客机播放，客机枪手不重复播放。结果帧先到时，仍拦截同一把枪落在决斗房内的迟到效果，餐厅射击照常。房主始终执行发送分支，未参赛时随后复原本机 `GameCamera.Screenshake` |
| Advanced | ReloadGunInteractable.LoadGunServerRpc | 前 | 拦住决斗中到达的原枪装弹请求，保留餐厅普通弹数 |
| Advanced | PickUpInteractable.PickupServerRpc | 前 | 决斗期间保护厨师手里的原枪。枪手局由房主核对原枪无人持有、物权、操作者和原版拾取条件，防止召回和手动拾取互相覆盖 |
| Advanced | PickUpInteractable.DropServerRpc | 前 | 猜碗用的三只碗只接受本轮授权的放下。目标鼠入场前仍走原版放物。决斗中拦截迟到的放下请求。枪手局放枪须核对当前操作者与枪的双向持有关系 |
| Advanced | PickUpInteractable.FixedUpdate | 前 | [决斗隔离](../src/RatLab.Advanced/DuelGuard.cs)拦截旧持有引用，避免物品随鼠进入决斗或猜碗场地或已掉落的枪在物理步被拉回手中 |
| Advanced | RatEnterable.LetRatEnterServerRpc | 前 | [DuelGuard](../src/RatLab.Advanced/DuelGuard.cs) 只允许房主把本轮指定鼠放进指定碗。普通碗拒绝挑战者和替身迟到的入碗请求，披着的物品也不能让其他鼠钻入 |
| Advanced | RatEnterable.LetRatLeaveServerRpc | 前 | [BowlProps](../src/RatLab.Advanced/BowlProps.cs) 只在原版揭碗或房主收场时允许退出本轮的碗 |
| Advanced | RatEnterable.OnNetworkSpawn | 后 | [BowlProps.Scene](../src/RatLab.Advanced/BowlProps.Scene.cs) 在客机固定小厨房内的碗，旁观者也要能解析原生占用和持有引用 |
| Advanced | RatEnterable.LateUpdate | 前 | 拥有端核对占用、物权和位置后让真碗按原版方式跟随鼠，避免把碗带回餐厅 |
| Advanced | GameCamera.DoThunder | 前 | 决斗双方不受餐厅落雷的闪光、音效和震屏影响 |
| Advanced | RatEatable.IncrementFoodEatenServerRpc | 前 | 即食与读条吃完后都走此处。房主在放手前核对持有人，按食物编号去重。内鬼的剩余报点冷却按食物本身的分量缩短，满腹也算，保留原版计分 |
| Advanced | Mousetrap.IsHittingAnything | 前 | 开启「鼠夹与受伤」且原夹已归房主管理时，用原版夹口和图层查询，写回命中结果与 `out RatController rc`。优先命中当前受控的鼠，忽略手持物和补饱食的食物。其它散落物能触发警报。关闭时走原版 |
| Advanced | Mousetrap.Update | 指令替换 | `TrapSource.Route` 只替换原有报警调用。开启鼠夹增强时用原版 `ShowAlertWithIdClientRpc` 携带来源，否则仍用 `ShowAlertClientRpc`。命中、眩晕和记分留给原版 |
| Advanced | AlertMessageElement.Start | 前 | `TrapSource.Decorate` 只认 `ratlab-trap-` 前缀，先清空临时 `Id`，再检查本机真人厨师、个人帧和警报父节点。原版随后登记同一个叹号 |
| Advanced | PickUpInteractable.CanBeInteractedBy | 后 | [CaughtTrap](../src/RatLab.Advanced/CaughtTrap.cs) 隐藏正在扣鼠的地夹拾取候选 |
| Advanced | PickUpInteractable.CompleteInstantInteraction | 前 | 实际拿取时再查一次，防止旧候选让原夹自动复位 |
| Advanced | PickUpInteractable.PickupServerRpc | 前 | 房主拒绝拿取仍在扣鼠的原夹，其他物品沿用原判定 |
| Advanced | RatReviveInteractable.CanBeInteractedBy | 后 | 房主和本端按空手、距离、遮挡、当前帮助者和目标状态核对救援 |
| Advanced | RatReviveInteractable.InteractionTime | 属性读取后 | 拆夹和治疗各 4 秒，未中夹的普通叫醒沿用原版 1 秒 |
| Advanced | RatReviveInteractable.GetText | 后 | 按目标是否受困和清醒分别提示解救、叫醒或治疗 |
| Advanced | RatReviveInteractable.GetStatusBarText | 后 | 读条文字随目标状态切换 |
| Advanced | RatReviveInteractable.CompleteStatusInteraction | 前 | 房主核对双方、距离、遮挡和实际读条。仍被夹时先拆夹，仍眩晕时交给原版叫醒。只有给清醒且脱夹的目标治疗才清除伤势 |
| Advanced | Placeable.CanBeInteractedBy | 后 | [TrapCoat.Offer](../src/RatLab.Advanced/TrapCoat.cs) 在开启[药夹](protocol.md#药夹)时，让拿着有药的瓶子、没抱鼠也没隐身的厨师对准地上没抹过药的鼠夹 |
| Advanced | Placeable.CanBeInteractedBy | 后 | [TrapSnare.OfferReset](../src/RatLab.Advanced/TrapSnare.cs) 允许空手厨师复位已触发且夹口无阻的原夹。抱鼠时只记下本帧准星扫到的第一只可复位鼠夹，让原版继续找交互目标 |
| Advanced | Placeable.GetText | 后 | `TrapCoat.Caption` 在可抹药时显示「给鼠夹抹药」 |
| Advanced | Placeable.GetText | 后 | `TrapSnare.ResetCaption` 在瞄准可复位的原夹时替换放置提示 |
| Advanced | Placeable.InteractionKey | 属性读取后 | 厨师拿着有药的瓶子对准地上的鼠夹时，把这次交互换成下药键。其余情况保持原版放置键 |
| Advanced | Interactable.InteractionType | 属性读取后 | 同一时机把鼠夹放置组件的交互改成长按读条，其余交互不变 |
| Advanced | Interactable.InteractionTime | 属性读取后 | 抹药读条取下药时长，原版 3 秒，快速下药生效时 0.8 秒 |
| Advanced | Interactable.GetStatusBarText | 后 | 抹药读条显示「正在抹药」 |
| Advanced | Interactable.CompleteStatusInteraction | 前 | 房主在读条满时复核真人厨师、药瓶剂量、夹子位置和距离，生成原版毒药贴花挂到鼠夹下并扣一剂。挂不上就收回贴花，不扣药 |
| Advanced | Mousetrap.Update | 后 | 各端发现鼠夹下挂着毒药贴花时把夹子染成粉色，贴花消失时还原 |
| Advanced | RatController.GetPoisonAmount | 后 | 被药夹夹中的鼠按已过时间比例套用原版中毒画面，取原值和它之间较大的一个 |
| Advanced | Placeable.CompleteInstantInteraction | 前 | 复位借用原版计时交互请求，跳过放手和传送。抱鼠时仍抱着原鼠，手持鼠夹时仍按原版放置 |
| Advanced | PlayerController.PerformInteractions | 前 | 猜碗期间从厨师原版候选中只保留本阶段可揭的碗或可抓的目标鼠。入局鼠、披物和被扣留的鼠清空候选，仍由原版收尾。决斗双方仅保留厨师的这把枪的射击交互。厨师隐身或短晕时清空候选，保留原生取消流程。瞄准笼身且无原版候选时，`CageMove.OfferBody` 尝试补入笼门。抱鼠时仅在无候选或只有本人放鼠时追加复位，送笼等操作优先。最后由 `Hunt.Interact` 读取交互键，已有交互或使用键候选时不分析脚印，不改候选 |
| Advanced | RatPickupInteractable.PickUpRatServerRpc | 前 | [CloakGuard](../src/RatLab.Advanced/CloakGuard.cs) 在追抓阶段只允许当事厨师按原版条件抓目标鼠，房主复核距离、朝向和遮挡。拒绝决斗中、短晕、未完全显形或读条中的受限抓取。守望者走近接手须瞄准。折返成功后仅本次自动交接免去手动瞄准 |
| Advanced | RatPickupInteractable.PickUpRatServerRpc | 后 | 近身接手时，[Sentry.Taken](../src/RatLab.Advanced/Sentry.Hold.cs) 确认真人厨师与原鼠已双向抓持才撤回机器。折返交接由 `Recall.Apply` 收尾 |
| Advanced | RatPickupInteractable.PickUpRatServerRpc | 前、后 | [RoundSummary](../src/RatLab.Advanced/RoundSummary.cs) 在房主端先记下未被抱的鼠。原方法执行后，厨师和鼠互相确认持有才计一次。同步重入不重复计数 |
| Advanced | RatPickupInteractable.CanBeInteractedBy | 后 | 躲碗期间两只鼠都不占用厨师的交互键，保留拿起碗的操作 |
| Advanced | RatPickupInteractable.PickUpRatServerRpc | 前 | 房主拦截隔碗抓取。命中傀儡师时按伪装类型转抓鼠替身或拿走原物。先通过禁抓与隐身检查，交接失败不抓本体 |
| Advanced | RatPickupInteractable.GetText | 后 | [PropHint](../src/RatLab.Advanced/PropHint.cs) 确认双向持有后，让厨师看到拿起原物的提示 |
| Advanced | RatPickupInteractable.PickupClientRpc | 后 | 同帧放下再抓时，客机可能看不到中间的放手。[LocalView](../src/RatLab.Advanced/LocalView.cs) 收到原版抓取通知后，只为本机当前控制的那只鼠清零本地挣扎进度，归还借用的读条。捡鼠尸和魔术师换位均不发这条通知 |
| Advanced | PickUpInteractable.PickupServerRpc | 前 | 本轮三只碗交给专门的拾取检查。房主拒绝猜碗双方、决斗者、短晕或隐身厨师和鼠替身迟到的普通拾取请求 |
| Advanced | PickUpInteractable.PickupServerRpc | 前、终结器 | `BowlProps.BeforeLift` 在房主检查阶段、厨师、距离和原物。`AfterLift` 复核真实退碗与双向持有，只记一次成功拾取，异常时也撤销退碗授权 |
| Advanced | RatPoison.GetInteractElement | 前 | 启用快速下药后，持空药瓶时返回空值，撤下原版在没有左键候选时补出的下药提示。瓶中仍有药则沿用原版 |
| Advanced | Poisonable.CanBeInteractedBy | 后 | 快速下药只收窄原版已允许的候选。须为已生成、无人拿着、未在食用且未下药的食物。客机不等药瓶反向引用和物权同步才显示候选 |
| Advanced | Poisonable.InteractionTime | 属性读取后 | [快速下药](protocol.md#快速下药)生效时读条从 3 秒缩短到 0.8 秒。独立练习仅在[下药专项](../extensions/Practice/PoisonDrill.cs)启用 |
| Advanced | Poisonable.PoisonFoodServerRpc | 前 | 快速下药生效时，房主在读条满且交互仍有效时复核真人厨师、药瓶引用、双方持有、剩余剂量和原食物归属。通过才由原版扣药、写毒性并生成贴花 |
| Advanced | PickUpInteractable.PickupServerRpc | 后 | [毒饵警报](../src/RatLab.Advanced/PoisonAlarm.cs)开启时，房主核对已下药的食物与笼外自由鼠的持有关系和所有权。每份只在首次有效拾取时向真人厨师单发拿取位置 |
| Advanced | PickUpInteractable.HardSetPosition | 前 | [Swap.AlignItem](../src/RatLab.Advanced/Swap.cs) 只检查职业局客机当前控制且归本机所有的鼠。若鼠仍指向这件物品，但物品已不归本机或 `HeldBy` 不再指向该鼠，跳过本次持物对齐 |
| Advanced | PickUpInteractable.PickupServerRpc | 前 | [PropInteraction](../src/RatLab.Advanced/PropInteraction.cs) 在披物和转交期间只放行本次合法拾取，拦下会覆盖持有关系的旧请求 |
| Advanced | PickUpInteractable.PickupServerRpc | 前、后 | [PropPickup](../src/RatLab.Advanced/PropPickup.cs) 只检查普通藏身碗。先记下原碗和占用鼠，再核对鼠已出碗且厨师确实拿到同一只碗。仅向合格的傀儡师发放一次加速 |
| Advanced | PickUpInteractable.DropServerRpc | 前 | 拦截披物期间的普通放下和换手后旧持有人的迟到请求 |
| Advanced | Throwable.ThrowObjectServerRpc | 前 | 阻止旧投掷请求给所披物品写入速度 |
| Advanced | ReloadGunInteractable.LoadGunServerRpc | 前 | 枪或子弹正在被披着时不装填 |
| Advanced | PickUpInteractable.HardSetPosition | 前 | 解除帧先到时暂缓旧持有者对齐，避免原物跳回嘴边 |
| Advanced | PickUpInteractable.FixedUpdate | 前 | 暂停披物和等待放手期间的持物弹簧，其他物品照常 |
| Advanced | PickUpInteractable.UpdateTargetPosAndRot | 前 | [PropLook](../src/RatLab.Advanced/PropLook.cs) 将物品底面贴到鼠脚下，保留选中时的朝向 |
| Advanced | RatController.LateUpdate | 后 | 用平滑后的鼠身位置更新原物，隐藏新换上的帽子及名牌 |
| Advanced | Interactable.StartTimedInteractionServerRpc | 前 | 猜碗双方、决斗者、短晕或隐身厨师、鼠替身和披物的鼠不能新开读条，仍可取消先前读条。本机厨师开始搬笼时撤下上次无空位提示 |
| Advanced | Interactable.StartTimedInteractionServerRpc | 后 | 房主结清鼠夹放置组件的复位请求，复核当前厨师、距离、遮挡和夹口。抱鼠时还要求双方持有引用一致。成功后清除 `HasTriggeredVar` 并同步复位动画 |
| Advanced | Interactable.StartTimedInteractionServerRpc | 后 | [TrapSnare.ResumeCare](../src/RatLab.Advanced/TrapSnare.cs) 在原版清空读条后，按伤鼠已治比例恢复 `interactionTimer` 和 `FillAmountVar`。叫醒与拆夹不继承 |
| Advanced | Interactable.LateUpdate | 后 | `TrapSnare.SaveCare` 核对实际帮助者，给同一伤鼠保存本次治疗进度 |
| Advanced | Interactable.PerformTapServerRpc | 前 | 猜碗双方、决斗者、短晕或隐身厨师、鼠替身和披物的鼠不能推进连按交互 |
| Advanced | FootstepPlayer.PlaySound | 前 | 隐行者完全隐身或追猎中笼内至少三只鼠时，拦截真人脚步和同一回调中的震动。渐隐、渐显保留正常脚步，另播两声、三声定位铃，不额外震动 |
| Advanced | RatController.PlayFootstepSound | 前 | [QuietStep.PlayFootstep](../src/RatLab.Advanced/QuietStep.cs) 在各端按同步速度跳过幽影静步的脚步声。落地和跳跃声照常 |
| Advanced | MusicPlayer.Update | 指令插入 | 守望者和机器厨师都能触发近身音乐，按两者中较近的一方计算距离。隐行者仅完全隐身时屏蔽心跳、接近音乐，开始显形即恢复。追猎三档也屏蔽心跳和接近音乐，正常进出静音状态时播放原版铃音 |
| Advanced | InteractElement.UpdateText | 前 | [NativeHud.KeepAction](../src/RatLab.Advanced/NativeHud.cs) 只在同一技能行的动作、按键、覆盖词及文字都没变时跳过原版回写。换语言、换设备或交互行改作他用时交回原版。临时观战收起嘲讽和表情。披物时收起交互和表情，保留嘲讽键放下物品。两者均可说话。开发版（未发布）给[内鬼](architecture.md#牧羊人和内鬼)的 `ShowTodo` 行换用 `label_floorplan`，原按键仍可开地图 |
| Advanced | RatAnimation.LateUpdate | 指令替换 | 离体身体播放死亡姿势。被抱时沿用抱持动作，不写真实死亡状态 |
| Advanced | GoalExtensions.GetGoalLocation | 后 | [Restaurant](../src/RatLab.Advanced/Restaurant.Hints.cs) 按已揭晓的摆位返回原版 `Location`。配货间铃位仍返回 `BackOffice`，本机房名由地点行另取 |
| Advanced | PlanElement.GetGoalText | 后 | 补充安眠药、录像带和便利贴的起点。跨房后去掉题名中写死的旧地点，带地点的铃铛题名查询 `AlternateStation` |
| Advanced | GameManager.GetAllGoals | 后 | 各端登记双炉 1001、双厕 1002、偷走戒指和预订牌 1007、回头点灯 1008、抽纸 1009、割面粉袋 1010、烧厕纸团 1011，供原版按编号查询。给纸架挂本机交互组件，房主另行抽签 |
| Advanced | GameManager.GetObjectForGoal | 前 | 扩展任务通常返回同一 `ServiceTask` 实例。世界牌结算时，原版登记任务完成后再查询该项，临时返回带受牌鼠署名的对象。1003～1006 仅供隔离试验 |
| Advanced | StealInteractable.CanBeInteractedBy | 指令替换 | [ServiceHeist](../src/RatLab.Advanced/ServiceHeist.cs) 只替换任务是否生效的检查。组合任务揭晓后允许拾取原版预订牌及使用该组件的戒指，沿用原版身体、空手和放下条件 |
| Advanced | RingInteractable.CanBeInteractedBy | 指令替换 | 使用独立戒指组件时复用同一任务检查。单独偷戒指仍由原版判断 |
| Advanced | GameManager.ShowAlertWithIdClientRpc | 后 | [ServiceAlerts](../src/RatLab.Advanced/ServiceAlerts.cs) 核对操作地点和进度。回头点灯在熄够本局要求的支数时报警，额外文字仅厨师看到。抽纸只在计数时报警，不弹文字。割袋、烧厕纸团另核对警报编号末尾的步数，完成时沿用原版结算提示 |
| Advanced | PickUpInteractable.CanBeInteractedBy | 后 | [KitchenInteract.Paper](../src/RatLab.Advanced/KitchenInteract.cs) 只为叼着打火机的本机鼠补入可点燃的桌面厕纸团候选 |
| Advanced | PlayerController.InteractWithHoldingObject | 前 | 原版筛完候选后、决定松口前，叼刀且使用键空闲时加入割袋。叼纸或打火机时只查使用键的首个候选，符合点火条件才替换 |
| Advanced | CandleInteractable.CanBeInteractedBy | 后 | [TableCandles.Offer](../src/RatLab.Advanced/TableCandles.cs) 按回头点灯阶段、持物和火焰确认目标。已熄灭的原烛可再次交互。锁内保留提示行 |
| Advanced | CandleInteractable.GetText | 后 | `TableCandles.Text` 仅在回头点灯选中、目标已灭且允许点燃时，返回原版 `interact_light` 的本地译文 |
| Advanced | CandleInteractable.__rpc_handler_1968221274 | 前 | 选中回头点灯时交给 [Relight.Receive](../src/RatLab.Advanced/Relight.cs) 复核，跳过原版吹烛计数。隔离试验的两桌吹烛复用同一入口，其余局沿用原版 |
| Advanced | MicrowaveTimerInteractable.__rpc_handler_2804497390 | 后 | [ServiceGoals.Turned](../src/RatLab.Advanced/ServiceGoals.cs) 在原版执行后核对操作者、两台炉门和计时器。双炉仍需此入口 |
| Advanced | GameScreen.InitializePlanElements | 指令改写 | 初始化时刷新短清单，先遮住新任务标题，避免提前揭晓 |
| Advanced | GameScreen.ShowGoalCompletedMessage | 指令改写 | 替换扩展任务的完成标题，沿用原版完成者、剩余数及音效 |
| Advanced | PlanElement.Update | 前 | 扩展任务进度变化时刷新任务卡和短清单。密码合计只在隔离试验中更新 |
| Advanced | GoalExtensions.GetGoalLocation | 后 | TaskBook 返回扩展主线对应的房间 |
| Advanced | PlanElement.GetGoalText | 前 | TaskBook 生成已揭晓任务的说明和地点提示，任务书和短清单用同一句 |
| Advanced | SmellovisionUpdater.Update | 后 | 原版每帧重填描边名单。[TaskOutline](../src/RatLab.Advanced/TaskOutline.cs) 在后面补上扩展任务[下一步](../src/RatLab.Advanced/TaskStep.cs)要碰的东西，内鬼、幽灵和厨师不补 |
| Advanced | Pentagram.CanBeInteractedBy | 后 | 主动离体且原身仍存活时不显示法阵复活。死后按原版条件使用法阵 |
| Advanced | GameManager.CreateGhostRatServerRpc | 前 | 在原版生成死亡幽灵前由 [RoleRuntime](../src/RatLab.Advanced/Roles/RoleRuntime.cs) 复核通灵师和塔罗师的首死资格。离体已有幽灵时阻止重复生成 |
| Advanced | GameManager.ReviveGhostRatServerRpc | 前、后 | [前缀](../src/RatLab.Advanced/Projection.cs)拒绝失效、已交出控制权或主动离体的幽灵，记录房主确认的死亡幽灵、玩家号与局号。[后缀](../src/RatLab.Advanced/Projection.Death.cs)确认旧幽灵退场且同一玩家已控制活鼠，清除首死资格和送笼次数。法阵扣次沿用原版 |
| Advanced | PlayerController.CanControlCharacter | 后 | `Movement.Control` 限制准备入场的猜碗双方、放逐中的鼠和套身观战者的角色操作。枪手决斗命中后双方停步，落败短晕只限制厨师。等入碗鼠松开方向时只在物理步拦移动，仍可转头。敲锅定身、地夹和机器扣留也在物理步拦截移动。读方向自救和转头另走本机输入 |
| Advanced | GameScreen.UpdateEmoteMenu | 前 | 表情轮盘单独读按键。鼠在猜碗准备阶段或临时观战时让本次调用走无角色分支，收起已开的轮盘 |
| Advanced | GameScreen.UpdateEmoteMenu | 前 | `PropInteraction` 在披物或穿脱当帧阻止表情轮盘打开 |
| Advanced | HatHolder.SetIndex | 前 | 只将傀儡师本次戴帽的编号换成外层鼠的编号，两人的帽子网络变量保持原值 |
| Advanced | RatController.InFirstPerson | 后 | 临时观战时两只鼠都按傀儡师的第一人称开关处理显隐。自由镜头、结算和装扮界面沿用原版 |
| Advanced | GameCamera.LateUpdate | 前、后 | [GlideCamera](../src/RatLab.Advanced/GlideCamera.cs) 只在本机滑翔时放宽 `Cam.fieldOfView`，并绕视线侧倾。原版第一人称从上一帧的视野角接着插值，前缀先换回没加过的值，免得逐帧叠大。原版按相机右方向算横移，所以 [Movement.Before](../src/RatLab.Advanced/Movement.cs) 在每个物理步前先摆正侧倾。不写 `RatFov` 等原版字段 |
| Advanced | GameCamera.LateUpdate | 指令替换 | 套身时改换跟随对象。屏蔽被套者与猜碗准备阶段双方的转向输入，保留本人的语音和菜单 |
| Advanced | GameCamera.LateUpdate | 后 | 观战、披物及交还镜头时，检查身体到最终镜位的障碍。遇阻时收回镜头并清零 `camVelo` |
| Advanced | GameManager.CheckWinConditions | 前、后 | 前缀标记结算中并按需记下餐厅星数，后缀撤下标记并比较原版结算结果。同一批完成两项只起一次锁，星数归零时不再上锁 |
| Advanced | GameManager.GoalIsCompleteNow | 前 | 锁内返回未完成。世界牌结算期间只让选中的已揭晓任务通过。原版仍检查存活、入笼等其他胜负条件 |
| Advanced | Interactable.StartInteract | 前 | 房主和客机按剩余锁定时间暂停已揭晓任务的新交互，含割袋、烧厕纸团和抽纸。桌烛的熄灭与点燃、酒龙头和水龙头开关单独匹配，仍可放下任务物或喝酒 |
| Advanced | Interactable.StartInteract | 前 | 披物或穿脱当帧禁止直接启动交互，仍允许原版停止旧交互 |
| Advanced | Interactable.LateUpdate | 前 | [交互计时](../src/RatLab.Advanced/InteractionTimer.cs)在各端记录已开始的鼠方长按读条，再由房主判断是否暂停主线任务装置。松开取消仍走原版 |
| Advanced | SinkOverflow.Update | 前 | 锁内暂停水槽蓄水及溢出判定 |
| Advanced | BeerTapGoal.Update | 前 | [GoalLock](../src/RatLab.Advanced/GoalLock.cs) 在任务锁定时暂停原版放空啤酒的进度。接酒只在隔离试验中启用 |
| Advanced | OpenFaucetInteractable.__rpc_handler_1907421309 | 前、后 | [ValveKick](../src/RatLab.Advanced/ValveKick.cs) 核对发送者、真人厨师引用和距离，恢复读取位置。原版确实关阀后才减 `FillAmountVar`，厨房、卫生间分别计次 |
| Advanced | BeerTapInteractable.__rpc_handler_3004362759 | 前、后 | 同样复核关阀。三个酒龙头共用 `BeerTapGoal.TimeOpenAmount` 和破坏次数。两种阀门都要复查局次、任务锁和完成状态 |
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
| Advanced | GameScreen.ShowGameEndMessage | 后 | 原版以鼠队全灭结束，内鬼仍活着时，[修正局末横幅](../src/RatLab.Advanced/MoleResult.cs)。客机可能先收到横幅，再切入结算 |
| Advanced | ScoreScreen.Update | 转译 | 记分榜每帧刷新副标题。只替换这一处结果取词，按进入记分榜时的内鬼状态显示与横幅一致的说明。胜负和加分仍走原有路径 |
| Advanced | ScoreScreen.EnterScreen | 后 | 原版已填完两张表、安排好各人胜负动作。把内鬼那一行挪进[单独的一张表](../src/RatLab.Advanced/MoleBoard.cs)，再修正它的结算替身，厨师胜则庆祝，鼠胜则落败。重进这一幕时，旧行到帧末才销毁，从末尾数才找得准 |

## 地图扩展接入点

按签名区分 `SoundOcclusionManager.GetOcclusionForPoint` 的两个重载，跨插件接入同一签名只算一个目标。中途加入统一由 API 的 `LateJoin` 处理，地图只通过 `IOpeningRoster.Locked` 提供本局是否锁定的状态。核心插件的补丁统计不包含 Rooms。地图另查[房型与建图回执](protocol.md#确认与回退)及[双端证据](../tests/RatLab.RoomsPair/README.md)。

| 源码 | 原版或 NGO 入口 | 核对内容 |
| --- | --- | --- |
| [RoomsPlugin](../extensions/RatLab.Rooms/RoomsPlugin.cs) | `GameManager.StartLoadLevelClientRpc` 后缀及转译、`GoToScoreScreenClientRpc` 转译 | 每次加载只选一次图。原班成员缺回执时可补发原提议。只包装开局和计分的过场，防止上一局回调重开遮罩 |
| 同上 | `SceneManager_HostLoadCompleted`、`LevelStartClientRpc` 各前缀和终结器，`InitializeWorld` 前缀 | 房主复核连接和回执，先执行 `Priority.First` 的地图决定，再进入原生抽签。识别确认前回退和生效后异常返厅 |
| 同上 | `FinishLoadLevelClientRpc`、`ReturnToLobby`、`ReturnToLobbyClientRpc` 各前缀 | 等齐建图回执后放行，返厅撤回当前加载遮罩和地图 |
| [BranchRound](../extensions/RatLab.Rooms/BranchRound.cs) | `GameManager.InitLevel`、`PlayerController.CanControlCharacter` 后缀 | 放置并回执，遮罩消失且获放行后恢复控制。环廊餐厅移动原 `ChefSpawn`，仍由原版查询出生点、生成角色和抽题 |
| 同上 | `UnlockSteamAchievement`、`UnlockHat` 前缀 | 地图生效期间暂停原版成就和帽子解锁，含结算页 |
| [RoomHints](../extensions/RatLab.Rooms/RoomHints.cs) | `PlanElement.GetGoalText`、`GameScreen.InitializePlanElements` 后缀，`PlanElement.Update` 前后缀 | 扩建时区分原房与新增房间。铃铛、割面粉袋与抽纸的地点行查 [`NativeDispatch.AlternateStation`](architecture.md#跟随原餐厅的布局)。若客机在初始化后才完成重排，刷新任务卡和短清单 |
| [NativeCurtains](../extensions/RatLab.Rooms/NativeCurtains.cs) | `GameManager.InitLevel` 前缀 | 在餐厅加载时从原遮挡表移出三扇窗的帘布，返厅或卸载场景时恢复 |
| [SwapSlots](../extensions/RatLab.Rooms/SwapSlots.cs) | `DirectionPostit.ResetText` 后缀 | 只在后场房间对调时重绘西侧和南侧两张固定路标，避免语言切换后仍保留旧文字 |
| [NativeAnnex](../extensions/RatLab.Rooms/NativeAnnex.cs) | `SoundOcclusionManager.GetOcclusionForPoint` 两个重载前缀 | 扩建房间、三门配货间与环廊餐厅内的声源或听者按实际隔墙检查遮挡。其他位置沿用原声学网格 |
| [NativeFloodSplash](../extensions/RatLab.Rooms/NativeFloodSplash.cs) | `RatController.PlayFootstepSound`、`FootstepPlayer.PlaySound` 后缀 | 只在沉船餐厅。各端按自己播的脚步出水花，不发消息。别的前缀拦下脚步声时读 `__runOriginal`，水花也不出 |
| [NativeFloodTilt](../extensions/RatLab.Rooms/NativeFloodTilt.cs) | `GameCamera.LateUpdate` 后缀，`RatController.FixedUpdate`、`GhostController.FixedUpdate` 各前后缀 | 只在沉船餐厅。侧倾本机镜头，走路那一步临时摆正，免得 A、D 走偏 |

**重排本身沿用既有开局入口。** [NativeReorder](../extensions/RatLab.Rooms/NativeReorder.cs) 在房主 `InitializeWorld` 前、客机收到地图确认时搬动原件。核对 `RespawnIfBelowMap.spawnPos`、`RemoveRoosterInteractable.startPos/startRot` 和 `NewAlarmInteractable.buttonStartPos`。移动前后保留预订牌的世界位姿，写入端才调用 `NetworkTransform.Teleport`。若物件能交互却不可见，检查涉及的 `PerfectCullingBakingBehaviour.bakeGroups` 是否在 `RoomStations.Reveal` 前初始化。回收时先通知 [Restoring](architecture.md#跟随原餐厅的布局)，再恢复静止点、局部位姿和可见性。已被拿起的物品与无本机写权的网络物件不能强行复位。

[三门配货间](../extensions/RatLab.Rooms/NativeDispatch.cs)用同一套入口。核对由 `Room = 7`「每晚都不一样」抽中时的网络房型 23、布局 11（旧配置 `Room = 14` 归一到 7）。分别试原铃位、随机抽到办公室和抽到其他铃位。只有第二种应把原铃搬到北货架，核对任务卡、短清单、铃声警报位置和返厅复位。地图只[提供落点和房名](architecture.md#跟随原餐厅的布局)。

[环廊餐厅](../extensions/RatLab.Rooms/NativeEastLoop.cs)由 `Room = 7`「每晚都不一样」抽中时发送房型 24、对应布局 12（旧配置 `Room = 15` 归一到 7）。核对 `ChefSpawn`、东侧货架和 `FoodSpawn (5)` 的迁移。`AlignOwnerSpawn` 仅在客机尚未放行且仍有加载遮罩时，复核本机受控厨师空手、身体仍在原场景，距旧出生点水平不超过 0.05 米、竖直不超过 0.45 米才调用 `TeleportTo`。搬动和复位卫生间水槽都要核对 `SinkOverflow.waterPlaneStart` 和 `WaterPlaneTarget`，保留实际水位。另查原版门、北廊、Tab 和节日摆件的复位。

[开放厨房](../extensions/RatLab.Rooms/NativeOpenKitchen.cs)和[失重厅](../extensions/RatLab.Rooms/NativeGravityAnomaly.cs)复用 `NativeReorder` 的开局和清理入口。前者由「每晚都不一样」抽取，核对房型 25、布局 13、中岛上的铃铛、屏风、两处拱门和南巷。后者核对倒悬模型、掩体、斜坡和五处跳台。三只木箱只翻转外观，敞口朝下，箱底与各自的碰撞顶面齐平。分别检查碰撞、Tab 图层和回原图后的复位。

[整厅异象](protocol.md#消息与编号)沿用上述入口。换图前后对照血月烛海的明暗与烛光、盗梦镜厅的倒悬布景和人影、沉船餐厅的[水面与鼠道](../extensions/RatLab.Rooms/NativeFloodedBistro.cs)、侧倾和吊灯、由 7 号抽出的打烊搬家（房型 31、布局 16）的装卸坡与双拱门、没画完的餐厅的裂缝和白模。检查旧根、碰撞、灯光与 Tab 图层是否清除。让 `Place` 在局部搭建后失败，复核本端 `Reset` 与整房返厅，避免下一局带入旧场景。

## 核对权限与场景

- [房门](../src/RatLab.QoL/RoomDoor.cs)的 `IsFullyOpen` 先随全开目标角改变。门扇与目标角仍差至少 1° 时，死亡幽灵不能关门。到位后，真人厨师占着门槛，或按 `SyncedVelocity` 前进会从两柱之间穿过、到门面交点的水平距离不超过 `MaxGrabDistance` 时，仍要让位。跨过门槛后还要看门轴与开门方向。厨师的身体离开门扇扫过的扇形，幽灵才能关门。厨师贴住门板开门后还没迈步时，把身体中心映射回闭门位置，按门板和把手的碰撞体、控制器皮肤宽度及最小步长核对接触。按门框两侧分别试直走、斜穿、停步和沿墙经过，见[关门检查](../tests/RatLab.Smoke/DoorScenarios.cs)。

- [赌徒](../src/RatLab.Advanced/Gamble.cs)用原身体和原版语音。房主与当事客机按同一[场地](../src/RatLab.Advanced/BowlStage.cs)定位。[三个碗](../src/RatLab.Advanced/BowlProps.Scene.cs)由房主从已登记的 `bowl` 网络预制体生成。复核揭对后先放下碗，再次按交互键才可抓鼠。只有 `HeldRat` 和 `HeldByVar` 一致才算抓住。

- [枪手](../src/RatLab.Advanced/Duel.cs)限同版上报齐全的真人单厨职业局。确定流派后，房主只尝试一次，把餐厅现有的无主枪交给空手厨师。原枪初始空膛，若已装弹则保留。用空枪和装弹枪分别复测。开发版（未发布）另查[主动召回](protocol.md#枪手召回)时的原版 `Drop` 和 `PickupServerRpc`。幽灵持枪可取回，活鼠持枪时不能夺走。手动拿起、放下及餐厅射击仍走原版。
- 客机枪手持有本场原枪、请求有效且未超时、射线起点在决斗房内时，本地播放枪口闪光、弹线、震屏和枪声。两份[决斗状态](../src/RatLab.Advanced/DuelView.cs)之间只播一次。即使房主拒绝这枪，下份状态余弹未变，仍可重试。核对连续点击、末枪回传晚于结果，以及回餐厅后的第一枪。
- [瞄准判定](../src/RatLab.Advanced/DuelAim.cs)读取实际视点和准星方向。`Select` 先用 `Hit` 查准星正中，没有鼠时才从沾到瞄准范围的 `GunHitbox` 里挑离中线最近的一只。每个备选再沿视线核对实际遮挡。房主用 `Resolve` 只复核原目标，失效时不改选。决斗弹和房主复核共用 `Reaches`，只换粗细，数值在 [BeamRules](../src/RatLab.Advanced/Rules/BeamRules.cs)。放逐者找落点另用 [ExileAim](../src/RatLab.Advanced/ExileAim.cs)，见[放逐者](design.md#放逐者)。
- [激光瞄准器](../src/RatLab.Advanced/DuelMark.cs)的线、红点和鼠身上的圈只在枪手按住技能键时在本机画和响，不发网络。线从原版枪的 `GunFront` 画起，材质复制自厨师手电的 `FlashlightLightOff`。选中和落空两声取原版电线谜题的 `event:/Interactions/CableZap/Success` 和 `event:/Interactions/CableZap/Fail`（待试听），落空的烟用 [WarpFx.Puff](../src/RatLab.Advanced/WarpFx.cs)。换局时由 [FieldEffects](../src/RatLab.Advanced/FieldEffects.cs) 拆掉。
- 房主锁定后，只有[目标鼠](../src/RatLab.Advanced/DuelWarning.cs)收到预警。[DuelWarningFlash](../src/RatLab.Advanced/DuelWarningFlash.cs) 在本机镜头处以 25% 音量播放一次接通声。`SharedGameSettings.Current.ThunderEnabled` 只控制屏幕红边。游戏更新后核对这项设置和 FMOD 事件，旁观者应无预警。
- [放逐结算](../src/RatLab.Advanced/Exile.cs)只在第三次失误正式结算或有效挑战超时时发出一次 `ExileFailed`。核对原厨师看到的三秒标记在出发点，鼠移开时不跟随。正常通关、取消、未入场和掉线不发提示，不额外击晕。
- [决斗弹](../src/RatLab.Advanced/Rules/DuelState.cs)默认 10 秒内 4 发。末发命中仍算赢。房主确认命中后，[DuelSupply.Reward](../src/RatLab.Advanced/DuelSupply.cs) 给原枪的 `BulletCountVar` 加两发普通子弹，装填声只响一次。装不下的部分才在餐厅出发点生成。剩余决斗冷却减半，召回冷却不变。双方留场 0.3 秒，检查移动、再开枪和普通装弹均无效。回场后胜利或取消提示保留 1.25 秒。核对原版击杀数、成就、帽子和餐厅胜负结算。
- 决斗弹全空或超时，双方立即回场。厨师在 `Lost` 期间按本局 `[gunslinger] stun` 眩晕，新预设默认 1.5 秒。房主先写结果和服务器截止时间，再用 [DuelGun.Disarm](../src/RatLab.Advanced/DuelGun.cs) 核对原枪。调用 `PickUpInteractable.Drop`，放手并收回物权后才把原枪同步到回场点附近。保留普通子弹。复核房主和客机厨师回场时的持有关系、落枪点、普通弹数、重新拾取与迟到请求。

- **原版介绍页。** `IntroScreen.OnEnable()` 先重置页码、刷新内容，后缀再核对 `GameCanvas.instance.CurrentScreen`。切换勾选时同步本机 `GameSettings.Current.SkipIntro` 和原版设置页的 `SkipIntro` 开关，调用 `SettingsScreen.SaveSettings()` 保存。勾选后本次仍可正常翻页，下次进局才跳过介绍。要恢复显示，在原版设置里取消跳过介绍，退出设置后再开一局。派对模式按原版规则始终跳过。此项不影响其他玩家或 Advanced 的职业教学。
- [房主开局](../src/RatLab.Advanced/Plugin.cs)在 `InitializeWorld` 之后、原版 `InitGoalsServer` 之前检查[本局目标](api.md#谁接管本局任务)。若其他插件接管整组目标，暂停职业和任务。餐厅局任一开关启用时，必须通过 [API 与 Advanced 同版检查](api.md#查询开局模块)。缺报、缺件或错版时，房主看到首个问题，整局不启用 Advanced。仅开职业时保留原版任务。
- [开局同版检查](architecture.md#职业与任务如何组合)通过后，房主按预设和场景条件[替换任务](../src/RatLab.Advanced/ServiceTask.cs)。录像带、安眠药、保险箱保留原位。回头点灯须有备用位且只能替换主线。原清单已有吹蜡烛、打火机不可用、可用桌烛少于[本局要求](protocol.md#扩展任务进度)或有可用桌烛开局已灭时都应跳过。
- [割面粉袋](../src/RatLab.Advanced/FlourTask.cs)要求有可用面粉袋和鼠能拿的刀，目标数见[各版本的任务量](protocol.md#扩展任务进度)，上限为场景可用袋数。按原物名认袋，复核瞄准袋口、隔墙、两鼠同割和重复请求。每端只按新割开的袋位[喷粉](../src/RatLab.Advanced/FlourDust.cs)。核对换局后割口和白色外观一并清除。
- [烧厕纸团](../src/RatLab.Advanced/NapkinTask.cs)要求有点亮的桌烛或打火机，且厕纸团够用或能补齐。与回头点灯整单互斥。叼纸靠亮烛时先松口，叼打火机时目标须是餐桌上由服务器持有物权、无人拿着的厕纸团。两种操作都要确认厕纸团已移除才计数。另查与原版堵厕、双厕同局时的厕纸团供给。
- [点灯请求](../src/RatLab.Advanced/Relight.cs)由房主核对发送连接、受控鼠、消息中的身体引用、目标、距离、持物、阶段和锁定。空手熄灭任意 3、4 或 5 支桌烛（按难度），再叼打火机点回这几支。复用 `IsOnVar` 和熄灭音效，最后点燃者署名。用[桌烛模拟](../tests/RatLab.Smoke/CandleScenarios.cs)核对重复请求、锁内操作、进度先到和物件晚到，再在游戏中查原版点火提示与计分。

- 换场或恢复原位时调用 `GameScreen.InitializePlanElements` 重建任务卡，再用 `UpdateTodo` 刷新简短提示。换局时应分别核对两处文字，确认同一任务未沿用上局房间名。
- `CharacterController` 在物理子对象上。厨师听声、换位和侦察任务测距取 `CharacterController.transform.position`。假鼠起点使用 `AllVisuals.position` 并按地面高度校正。[同组假鼠](../src/RatLab.Advanced/DecoyGroup.cs)共用真鼠姿态，各自检查地面与障碍，确认横移、转头和起跳时外观保持直立。
- [任务锁定](../src/RatLab.Advanced/GoalLock.cs)与[提示](../src/RatLab.Advanced/NativeHud.cs)共用服务器截止时间。起始通知按局次和截止时间去重，左上角显示倒计时。`GoalLock.Hint` 在原版重绘后替换受限目标的交互行。开发版（未发布）还为内鬼隐藏近身任务计数，暂停提示优先。独立开门、饮用、松开读条和放下手中物品不应被错误覆盖。
- [敲锅听声](../src/RatLab.Advanced/Listening.cs)首声起手记录身体编号，预警结束后默认监听 2.5 秒，按 `IsGroundedVar`、同步水平速度和能否探测逐鼠取第一次命中的位置。第二声沿用首声命中名单，重新检查能否探测。定身在[移动补丁](../src/RatLab.Advanced/Movement.cs)读取本人的 `Cue.Rooted` 和 `CueUntil`。游戏更新时，确认原版调用 `GetMove` 后仍检查控制权，并核对 `Update` 写入、`FixedUpdate` 读取的两个跳跃字段。
- `SprintAmountVar`、`IsSprintingVar`、`RatStateVar` 以及实际移动由拥有者控制。`HeldByVar` 和 `HeldRatVar` 的写入由房主执行。技能沿用 F 嘲讽，默认手柄为方向键右。被抱时能发出嘲讽，眩晕时不能。
- `RatEatable.FinishEating` 先用进食鼠的 `OwnerClientId` 报进食，再改变饱食度、放手并移除食物。满腹时实际增加的饱食度可能为零。[内鬼偷吃](../src/RatLab.Advanced/Shepherd.cs)按食物本身的分量缩短报点冷却。核对即食、读条完成、中途取消、满腹和房主本人进食，确认同一份只结算一次。
- [下药校验](../src/RatLab.Advanced/PoisonGuard.cs)仅在全员上报同版 API 和 Advanced、房主开启职业对抗并勾选「快速下药」时生效。开关默认开启，与拾取警报无关。复查未读满、药瓶脱手、食物被取走、重复请求和最后一剂。空瓶时分别检查食物候选和药瓶兜底提示。用未勾选、缺报和纯任务局分别对照原版时长和提示。
- [毒饵警报](../src/RatLab.Advanced/PoisonAlarm.cs)默认开启，只在职业局开局读取。原版拾取先写 `HeldBy` 和 `HeldObject`，再转移所有权并调用 `PickupClientRpc`。房主在后缀记录已触发的食物，放下再捡、转手和重新下药都不重复报警。厨师本人收到 `PoisonAlarm` 后，用本地 `GameScreen.ShowAlertMessage` 播放警报并标出固定位置。另查鼠端无收件、旧身体和迟到事件不显示。
- [被抱挣扎](../src/RatLab.Advanced/Tug.cs)沿用原版嘲讽。房主先判定换位，未换位时每两次有效按键才向当前厨师发一次拉扯。复核右下角 `Taunt` 行和中央 `GameScreen.StatusBar`。开发版（未发布）对照普通挣扎的两键进度和格斗家挣脱的累计进度。已有交互时不覆盖原生读条。
- [追猎](../src/RatLab.Advanced/Hunt.cs)的时段和关押数由房主裁定。发动前只在写追猎者的职业帧时取数预览，发动时重新核对。追猎中实时更新关押数，计算足迹、加速和加耗时最多算 3 只。房主按 `RatController.Update` 的 `deltaTime / HungerTimeVar` 追加笼外鼠的饱食消耗。鼠的拥有者按原生冲刺前后的体力差补扣。受伤再加原生冲刺支出的 15%。冷却减免只看起手时的关押数，静音用当前关押数，见[档位表](protocol.md#追猎加成)。追猎额外消耗排除内鬼。追猎者与牧羊人不会同局。
- [足迹](../src/RatLab.Advanced/TrailView.cs)由厨师本机按同步到的落地轨迹绘制。空手靠近可见脚印，优先选 2.6 米内准星附近的印，其次选 1.4 米内最近的印。出现提示后按原版交互键，`Hunt.Draw` 复核遮挡和[脚印所属身体](../src/RatLab.Advanced/HuntSource.cs)。实测对照原版交互优先、平视循迹、隔墙选印、两鼠交错、报点截止与队友出笼后的加速和消耗。
- [中夹](../src/RatLab.Advanced/TrapSnare.cs)与复位共用 `CheckCollider` 和 `CheckLayerMask`，触发查询会把范围扩到整块夹板。`RatEatable.FoodAmount > 0` 的食物不压夹，香烟的值为负，仍可骗夹。原版 `Mousetrap.Update` 继续处理命中标记、警报、眩晕和记分。复位只影响地上的原夹。
- [地夹来源](../src/RatLab.Advanced/TrapPreview.cs)随原版报警发送。两把夹子接连触发时应有各自的叹号。鼠与杂物触发均只写「鼠夹响了」，不透露是谁触发。核对每次只响一次，贴边时文字不出画面。其他警报的编号、位置与合并行为应保持原样。
- [地夹与伤势](architecture.md#鼠夹与受伤)分别确认。房主在原夹触发后等 `Stunned` 再确认扣留。自然醒来后按方向或等 30 秒脱夹，队友能跨自然醒继续拆夹。拆夹与治疗分别在进度达到 40% 时提示按键，失手只让伤鼠痛叫，不扣进度。普通叫醒不出题。普通叫醒、拆夹和走路都不治疗。清醒伤鼠用副交互键包扎，队友按主交互键可接手续治。
- [抱鼠复位](../src/RatLab.Advanced/CloakGuard.cs)依赖 `ChefController.UpdateNearestTrigger` 先查准星目标，再决定是否提供手中鼠的交互。原生放鼠沿用使用键，复位沿用放置键（鼠标右键）。刚抓住而 `CanDropVar` 仍为假时可单独提供复位。复核两键并存、送笼优先，确认复位不放鼠、不转移原夹、不清伤势和不再计分。
- [受伤后痛叫](../src/RatLab.Advanced/TrapView.cs)检查原版 `moveTimer`、着地状态与同步水平速度。持续走动满 0.4 秒且水平速度大于 0.5 时，在受伤鼠的控制器位置播放 `FallDamageSound`。两次至少间隔 2 秒。停步、被抱、入笼、眩晕或腾空时不触发。只播放短音，保留原版距离与遮挡处理，不调用伤害或嘲讽。治疗失手另按本次伤势起点核对一次短痛叫。
- [右下动作行](../src/RatLab.Advanced/NativeHud.cs)在 `GameScreen.UpdateInteractElements` 和 `InteractElement.Update` 都会刷新。`ControlDescriptionOverrideTerm` 非空时，原版每次都会翻译并写入。技能行保持不变时复用原标签。改键或物品行换回默认动作导致键名不符时，只清这一行的 `lastControlName`。切语言与切输入方案由原版清缓存。复核技能撤下后显示的新键名、当前语言和拿放提示。
- [假鼠姿态](../src/RatLab.Advanced/StandIn.cs)取自真鼠骨骼。第一人称会关闭真身渲染器。分身存在时在本机继续更新真鼠动画，最后一组离场时还原裁剪模式。检查自然醒与队友叫醒后立刻施放，同向和镜像两类的脚都应在头下方，跑步时都能迈步。只比较两次烘焙结果无法排除真身骨骼已经倒置。
- [碗下分身](../src/RatLab.Advanced/FieldEffects.cs)读取真碗的 `EnteredBy`、鼠的 `EnteredObject` 与物权。各路只挂 `MeshFilter` 和 `MeshRenderer`，不复制拾取、入碗或物理组件。分别试真碗被揭、主动离碗、换碗和部分路径受阻。
- [伪装提示](../src/RatLab.Advanced/Puppet.Prop.cs)先看原版拾取候选。第一人称从鼠眼按 `MaxInteractDistance` 和 `InteractRadius` 扫到可拾取物的最近命中面，房主本人第三人称沿用脚边检测。客机走[职业按键请求](protocol.md#披物请求)，目标失效就停止。没有物品候选时，按[贴身瞄准](architecture.md#交互距离)选择队友或鼠尸。对照隔墙、转身、物品被人拿走和队友靠近的时刻，确认没有误抓或重复扣费。
- [套身抓取](../src/RatLab.Advanced/Puppet.cs)在 `Priority.Last` 读取 `__runOriginal`，先前的前缀已拒绝时不再转抓。直接选中外层仍走原版。命中内层时，外层抓取失败也不能改抓内层。房主交叉核对鼠的 `HeldByVar` 和厨师的 `HeldRatVar` 后，才向傀儡师同步加速截止时间。[披物交接](../src/RatLab.Advanced/PropPickup.cs)另核对 `HeldObject`、`HeldBy` 和 `OwnerClientId`。复查同帧放手、主动解除、断线和换局时的提示、物权和移动效果。
- 同一位昏迷队友不能同时被扶起和带走。先开始救援时跳过该目标，先成为替身时挡住迟到的救援。原版眩晕计时不停，醒来后仍受替身控制限制。放下后仍可治疗。
- [通灵师选人](../src/RatLab.Advanced/Projection.Target.cs)在按键时重查鼠尸、距离、遮挡与控制权。离体时优先回原身。死后还魂只允许借另一玩家的尸体。[生成新身](../src/RatLab.Advanced/Projection.cs)前先释放仍由幽灵或目标尸体持有的物品，再复核局次、操作者和目标。尸体原主保留自己的幽灵。
- [还魂](../src/RatLab.Advanced/Projection.Death.cs)与法阵、天使复活共用 `CageHunger.Revived` 清除该玩家送笼记录。原版 `RatReviveInteractable` 叫醒昏迷鼠不会清零。
- [套身外观](../src/RatLab.Advanced/PuppetLook.cs)只借外层鼠的皮肤和帽子。傀儡师本体照常行动，保留自己的动作、表情和眼睛。外层鼠的模型和后到的帽子暂时隐藏，解除后恢复。原版 `PlayerController.Update` 每帧重新读取本人的 `HatIndexVar`。
- [临时观战](../src/RatLab.Advanced/PuppetView.cs)只借用镜头。原版第一人称眼位由 `ClientNetworkTransform` 同步，第三人称跟随角色，傀儡师的本地绕身角没有同步。按键说话由 `GameManager.Update` 读取，语音追踪仍看 `IsControlled` 和 `ControllingClientIdVar`。实测需分别核对两端视角、语音归属和脱离后的输入。
- 本版原生 `GameCamera.BlocksCamera` 恒为假。观战后缀按视场角、画幅和近裁面计算扫球半径。如果起点已和障碍重叠，本帧清空相机剔除遮罩，下一帧由原版重设。实测需分别核对贴墙、冲刺和解除套身后的首帧。
- [锁机](../src/RatLab.Advanced/GoalLock.cs)按当前已揭晓主线暂停结算与装置推进，各端按[同步截止时间](protocol.md#frame)拦截新交互。已发出的交付、按键等 RPC 仍可到达。不要在 `GoalIsCompleteNow` 的前缀中调用 `GoalIsActive`，后者会重填原版正在遍历的任务列表。
- [内鬼结算](../src/RatLab.Advanced/MoleResult.cs)需要跨过停局时刻。原版 `EndGame` 先写 `CurrentGameState`，再写 `CurrentGameResult`。保存内鬼玩家编号到记分榜结束，换场立即清理。复核时同时看内鬼的得分、单列的表与动作，以及其他玩家和下一局的正常奖励。
- 原版 `TrapRatInteractable` 将送入笼、关门、提示与计分分开发送。拦截迟到送笼无法撤销已独立发出的其他消息。实测需对照角色位置和计分。
- [笼内饥饿](../src/RatLab.Advanced/CageHunger.cs)按玩家本条命实际关押次数升到 ×2、×4、×6。抱起或鼠身暂在笼外时用普通消耗。门关着时，松手后短暂同步到笼外的旧手位仍属同一次关押。正常出笼须同时满足门已开、已松手、鼠身在笼外，再送回才升档。[回放检查](../tests/RatLab.Smoke/CageHungerScenarios.cs)同时核对实际饱食消耗和本人提示。
- 实图只有一个厨师出生点和一个结算替身展示位。QoL 只调整大厅容量，保留原版单厨名额。
- [搬笼](../src/RatLab.Advanced/CageMove.cs)复用 `NetworkTransform.Teleport` 与 `LocationVar`，成功后用原生位置标记提示所有人。[LocalView.Receive](../src/RatLab.Advanced/LocalView.cs) 处理后续状态时，若笼体坐标迟到，调用 `MinimapCamera.ScheduleMinimapUpdate` 补刷地图，不重复发地点提示。实际操作只认本帧目标，[不能搬的原因](../src/RatLab.Advanced/CageHint.cs)允许读取上一帧的瞄准结果，适应原版界面和准星检测顺序。`RatCage/Sudoku` 是笼子的子对象，原版格子允许老鼠与幽灵操作。`ToggleCageServerRpc` 会分配救援分和奖励，数独分支只开门和播原版音效。
- 房间列表使用 Steam 大厅成员数。部分邀请走原版直连，连接数与大厅成员数可能不一致。容量设置没有额外的踢人功能。

## 房主整局统计

[RoundSummary](../src/RatLab.Advanced/RoundSummary.cs) 随房主的 `Round.Started` 开始记录，独立于职业、任务和破坏进度开关。清理职业前取实际流派。`Round.Ended` 时，同一局的房主仍在且原版已给出胜负，才向本机日志写一行 `[RatLab.Round]`。不传给其他玩家，不记姓名、连接编号或个人战绩。

记录版本、开局鼠数、厨师流派、地图类别、胜方和对局秒数。`goals` 按原版清单逐项查 `GoalCompleted`，`grabs` 计上述成功抓取，`rescues` 合计原版鼠方 `RatsFreed`，量的是开门时笼内鼠数。缺失值写 `?`，鼠方成绩行数与开局不符时不报部分救援数。

## 不另打补丁的路径

- [塔罗师](../src/RatLab.Advanced/Tarot.cs)用 [`Press`](protocol.md#塔罗师抽牌) 发送按键时刻，生前附受牌鼠身体号。开发版（未发布）代抽须准星射线命中鼠身 `GunHitbox` 且满足[贴身距离](architecture.md#交互距离)。只擦到 `GrabSize` 或正在做表情时自抽。近处目标失效时取消。高塔确认放物成功后才用 `ShowAlertClientRpc` 报点，放物失败且抽牌双方仍有效时按剩余牌率补抽。死神先放物并复核身体，随后调用原版 `KillMeServerRpc`。
- [天使](../src/RatLab.Advanced/TarotAngel.cs)复用 `GameManager.ReviveGhostRatServerRpc`。核对物品松开、原幽灵退场、同一玩家在幽灵位置控制一只新鼠，法阵次数不变。普通抽牌无合格队友时补抽。首死翻牌的天使只复活该幽灵本人，不找队友，不补抽。
- [倒吊人和教皇](../src/RatLab.Advanced/TarotCage.cs)分别核对移动和开门。前者走 `MoveToCageClientRpc`，后者要求笼内有鼠且门关闭，受牌鼠可以在笼外。开门时结束旧读条、清除 `FillAmountVar`，设置 `openTimer`、`IsOpenVar` 并调用 `PlayCageOpenSoundClientRpc`，不发手动救援分。
- [世界牌](../src/RatLab.Advanced/TarotGoal.cs)只在没有待结算的自然完成项时调用一次原版 `CheckWinConditions`。检查扣星、署名、任务锁定和末星结束，随后常规机关查询应恢复。另查[恶魔和星星的落点](../src/RatLab.Advanced/TarotLanding.cs)受阻、两鼠都在笼内时换位不成立。
- [决斗房](../src/RatLab.Advanced/DuelStage.cs)由每端在本机构建，复用餐厅网格和材质。[暂离牌](../src/RatLab.Advanced/AwayModel.cs)只取餐厅地滑牌和厨师帽的网格与材质，不带碰撞体或网络身份。立牌和摇晃的磕碰声用原版事件 `event:/Interactions/ObjectBonk`，材质取瓷器。角色仍由本人控制。
- [双方传送](../src/RatLab.Advanced/DuelView.cs)由各自的拥有端调用原版 `TeleportTo`。厨师还要同步模型和双臂刚体，重设 `leftArmTarget`、`rightArmTarget`。鼠要重设 `startJumpY` 和两项跳跃缓存。另查相机的 `camVelo` 与 `camYaw`。连接关闭时只在本机收回仍存在的身体。核对结果帧、掉线、原局先结束及直接重开时的地点、持物与首帧视角。
- [传送烟声](../src/RatLab.Advanced/WarpFx.cs)随动作播放。鼠换位或塔罗移动成功后，房主在起点、终点各播放一次。开发版（未发布）的[报点传送](protocol.md#报点传送)由房主在确认落地后另发 `Signal`，厨师端不重播。个人传送由拥有端在角色实际到位后播放。猜碗房内不播传送效果，只在餐厅一端播放。起终点相同则跳过。同帧两点相距不足 1 米时保留两团烟，传送音效只响一次。

- [牧羊人](../src/RatLab.Advanced/Shepherd.cs)策反时检查双方持有关系，保留原版抱持和放手计时，厨师按使用键放下新内鬼。内鬼沿用本人的鼠身体和控制权。内鬼照常挨饿，送笼按实际次数加耗。内鬼存活时换人保留报点剩余冷却，确认死亡才重置报点冷却。换人和死亡都关闭旧传送机会，复活后核对玩家编号与新身体。
- [内鬼报点](../src/RatLab.Advanced/MoleVision.cs)按 F 提交[身体编号与镜头参数](protocol.md#moleview)。房主还原镜头，检查镜头路径、画幅、可见点与遮挡。套身中的鼠只按实际行动的本体判定。有效请求先计冷却，每个命中位置分别向牧羊人单发 `Echo`，向内鬼本人单发 `MoleMark`。报空仅给内鬼发提示。
- [报点传送](../src/RatLab.Advanced/ShepherdJump.cs)沿用 `BoostUntil` 发送截止时间。房主按请求到达时厨师的位置，依次尝试距离最近的快照，使用[落点检查](../src/RatLab.Advanced/ShepherdLanding.cs)排除障碍和无支撑地面。厨师可以持枪或拿着其他物品传送。用 `PropPickup.Held` 核对双向持有和物权，移动双臂后对仍持有的原物调用 `HardSetPosition`。抱鼠或交互读条期间不传送。复查跨端事件到达、原地换方向、全部受阻后重试与到期回收。
- [本地相机诊断](../src/RatLab.Config/ViewDiagnostics.cs) 在大厅或对局中每秒采样一次，持续六次异常才记一条 [RatLab.View]。恢复后再记一次。只记录场景、角色数、遮罩和相机距离，不改画面、输入或玩家位置。
- [机器厨师](../src/RatLab.Advanced/Patrol.cs)由房主驱动，巡逻、追鼠，扣住一只就停步。真人拿物或抱鼠时它仍在活动。[BreathAudio.UpdateWarden](../src/RatLab.Advanced/BreathAudio.cs)保留真人脚步，另在机器厨师脚下播放脚步声，不触发真人震动。侦察轮廓和警觉只认真人。
- [守望者](../src/RatLab.Advanced/Sentry.cs)与赌徒一样要求全员同版、真人单厨和至少一只鼠。机器厨师沿用 `ChefBot.BotFov`、`BotAspect` 和原版遮挡层。机器厨师从站立眼高向下俯视 14°，视野随它移动和转向。至少两个鼠身可见点通过视野、距离与遮挡检查就算看见，立即追最近的可见鼠。同一身体连续可见满 0.6 秒后，再核对 `ChefBot.InteractDistance`、手到身体的净空及抓取保护。只在实际扣鼠后亮[红眼](../src/RatLab.Advanced/StandIn.cs)，向守望者提示机器厨师所在位置。
- [空手折返](../src/RatLab.Advanced/Recall.cs)读条默认 0.8 秒，期间机器停步、停止警戒，真人不能手动抓取。复核 `RecallLand` 的厨师与截止时刻，解除读条锁，再由房主对仍被扣的同一只鼠执行原版 `PickUpRatServerRpc`。核对 `HeldRat` 与 `HeldByVar`，随后移除机器厨师，由拥有端传送。对照持有同步先于落地消息、扣留到期、落点受阻和萨满落雷中断。
- [破坏进度](protocol.md#破坏进度)由 [LocalView](../src/RatLab.Advanced/LocalView.cs) 调用 [KickPrompt](../src/RatLab.Advanced/KickPrompt.cs)。仅当任务已揭晓、有进度且仍可扣减、使用键空闲时，厨师的抓鼠提示改为「破坏进度」（Sabotage），读条显示「正在破坏」（Sabotaging）。本机对准同一机关按满 1 秒只提交一次。复查提前松手、换目标、原版交互抢占和换局时都不提交。[房主](../src/RatLab.Advanced/KickAction.cs)复核厨师状态、目标和此前成功次数，由 [CounterKick](../src/RatLab.Advanced/CounterKick.cs) 按铃铛、电脑或抽纸的实际进度处理；破坏成功时在机关处响一声。
- [开笼时机判定](../src/RatLab.Advanced/CageCheck.cs)读取 `CageDoorInteractable` 的 `InteractionTime`、`FillAmountVar`、`InteractingPlayer`，监听 `IsTimingVar` 区分每次长按。失误按原版 `ShowAlertClientRpc` 报出笼位，不写开门状态、进度或救援分。开笼、拆夹和治疗的预告音由 [TimingCheck](../src/RatLab.Advanced/TimingCheck.cs) 在操作端播放，复用 `AudioManager.ButtonHover`。
- [鼠夹预览](../src/RatLab.Advanced/TrapPreview.cs)调用原版私有实例方法 `Placeable.GetFreePlacePosition()`，其返回类型是 `Vector3?`。只在能放置时绘制原版鼠夹的半透明模型。预览不参与碰撞，实际放置仍由原版重新求点。鼠夹触发后厨师可见原地标记，警报音沿用原版。其他眩晕不加鼠夹标记。
- [LobbySync](../src/RatLab.API/LobbySync.cs) 由 `Panel.LateUpdate` 驱动。进入大厅时登记 NGO 命名消息、状态变化和断线回调，房主另订阅停服。离厅时清空界面快照。正常开局只给退出大厅时尚未上报的原连接保留补报机会，到 `Round.Active` 生效为止。`Round.Started` 回调结束后清理报告。断线、换网络实例或卸载时清理旧登记。详见[大厅协议](protocol.md#大厅同步)。
- [Config](../src/RatLab.Config/Plugin.cs) 注册原生界面。[Panel](../src/RatLab.API/Panel.cs) 在大厅等待画面为两端处理 F8。房主打开 `LobbySettingsScreen`，客机通过 `PauseScreen` 看同一张[只读的板](../src/RatLab.Config/Board.cs)。页面由 `Panel.RegisterOptions` 分模块注册。核对页签切换、名单选中项和右边详情对得上、任务异化的名称与开关各自响应，以及切换餐厅布局后旧行收起。关闭板子后普通暂停恢复。
- [大厅便签](../src/RatLab.Config/LobbyNote.cs) 复用邀请便签外观和原版使用键。房主和客机各自在本机显示。第一人称正面瞄准、够得着、无遮挡且没有其他使用键候选时才可打开。便签不创建网络对象或交互碰撞体。
- [两台微波炉](../src/RatLab.Advanced/ServiceGoals.cs)只在已揭晓、未锁定时判定。两台计时器同时运转且两扇炉门都关上才算完成。[扩建换位](../extensions/RatLab.Rooms/NativeOvenMove.cs)沿用储藏室原炉和炉门的网络身份，连同插头、插座一起移动。检查先到的进度能否等到房名更新，退厅时先复位再撤扩建。
- [扩建炉位](architecture.md#扩建房的微波炉)借 `AnnexReady` 补搬真机。核对房主回显基础方案时是否保留待搬请求，客机先收基础方案和先收炉位两种次序都要查。重复帧不能增加订阅，取消搬动、换局要撤销等待。核对保险箱及已叼走的戒指仍在原处。
- 电话随本局生效的 [PhoneDial](../src/RatLab.Advanced/PhoneDial.cs) 读取房主的局次和开关。只有原号码纸能显示本局十位数字时才改判题值。任务换位或搬回不重抽，退厅时恢复原材质和原号。隐藏号码仍按原版处理。
- [NativeFloorPlan](../extensions/RatLab.Rooms/NativeFloorPlan.cs) 复用原小地图相机、图层和字样。扩建时裁开底图门线，移开旧图例。重排和桌间隔断按本局实际摆放绘制。清理后再请求原相机刷新。
- [双厕任务](../src/RatLab.Advanced/ToiletPair.cs)先排除冲突任务，入池前检查两座马桶和厕纸团供给，房主按剩余交付量与全场厕纸团存量的差额补纸。沿用 `ClogCheckCollider` 和 `ClogCheckMask`，由鼠投进男厕和女厕各 4 团。
- [纸架取纸](protocol.md#抽纸与取纸)通过 `PaperDispenser` 接收原版即时交互，鼠端只报当前身体。核对未抽中、未揭晓、已结算时都能取纸但不加进度，任务锁定期间不能取纸。纸架补出的 4 团都在场时再抽，已揭晓任务仍计数，未计数时只播效果。另验新厕纸团能投进双厕或用于烧厕纸团。
- [偷走戒指和预订牌](../src/RatLab.Advanced/ServiceHeist.cs)要求两件原物各有一件可用，且原清单没有对应的单件任务。房主按两件物品的 `IsInNest()` 同时成立判定完成。核对分两趟搬、首件又出窝和锁定期间交付。七项扩展任务都走原版扣星和计分。
- [幽影](../src/RatLab.Advanced/Rats/Wisp.cs)在所有职业局玩家的个人帧中用 `WispActorPlusOne` 指定目标。按原生 `SyncedVelocity` 的模长计算不透明度，默认静止目标为 10%，停稳 1.5 秒后减半，达到冲刺速度时完全显形。完整渐显用时 0.15 秒，渐隐用时 0.4 秒。长按读条期间通过机关的 `IsTimingVar` 和 `InteractingPlayer` 确认本人，按 `FillAmountVar` 的进度逐渐显形，所有长按互动一视同仁。[静步](../src/RatLab.Advanced/QuietStep.cs)接 `RatController.Update` 后置，读 `Prone` 键切换。`RatController.PlayFootstepSound` 前置按同步速度跳过静步的脚步声。[各端外观](../src/RatLab.Advanced/WispVisual.cs)取鼠身骨骼网格和帽子，不改手中物。`NewRatShader` 的 `_MainTexture` 是分区遮罩，毛皮与裸肤分别读 `_FurColor` 和 `_SkinColor`。换装、被抱、入笼、断线和换局时复核材质与投影恢复，另查其他鼠所见的同一套可见度与本人的第一人称遮挡。
- [换位和套身](architecture.md#换位和伪装前的持物检查)由房主核对 `HeldObject`、`HeldBy` 和物品所有者，按原版 `PickUpInteractable.Drop` 放下，再检查双方解绑、物权回到服务器。若这只鼠正在吃刚放下的食物，调用该食物的 `StopInteract` 取消原读条。对照[持物与进食](playtest.md#可以推翻错误实现的场景)检查迟到的放下、重捡和结算。
- 客机可能先收到物权变更和传送，稍后才清除鼠的 `HeldObject`。原版首次传送和延后校正都可能把已经放下的物品拉到落点。`Swap.AlignItem` 只阻止用失效引用对齐物品，不写持有关系，也不取消传送。枪手回场时也要防止掉落的枪跟着旧手位移动。未触发这些保护时沿用原流程。
- [魔术师换位](../src/RatLab.Advanced/Swap.cs)复用 `RatController.MoveToCageClientRpc`，由角色拥有者传送。方法名带 Cage，实际只处理位置和朝向。换位不调用送笼计分和关门流程。离体中的活身体可被换走，幽灵的控制权和离体截止时间保持不变。
- [侦察与通灵](../src/RatLab.Advanced/ScoutVision.cs)按真实角色骨骼网格单独绘制遮挡后的剪影。[任务标记](../src/RatLab.Advanced/NativeHud.cs)每帧以侦察鼠的角色控制器位置为起点，按三维距离平方选择最近一项已揭晓且未完成的任务。只保留该项标记，侦察中的鼠即使在厨师隐身期间也能看见厨师剪影。[警觉](../src/RatLab.Advanced/ScoutAlert.cs)仅在收到有效的厨师视野确认后显示对应方向的亮边。练习房的陪练没有真人相机，只做本机估算。对照厨师实际视角、转身断视、完全隐身、主动剪影和任务落点。
- [场景换位](../src/RatLab.Advanced/Restaurant.cs)仅在餐厅按房主下发的[方案号和法阵点](protocol.md#frame)移动原版装置。移动的模型脱离旧房间遮挡组，其余网格保留剔除。铃铛警报和小地图随布局刷新。后场对调时电脑仍跟随办公室。横摆长桌排除 38 号酒瓶点，转动中岛排除 37 号点。东侧有装卸坡或斜坡时复核 [5、6 号法阵点的限制](protocol.md#餐厅摆位与微波炉)。任务帧先到的客机通过 [RestaurantMap](../src/RatLab.Advanced/RestaurantMap.cs) 撤回旧摆位，等后续帧再按本端布局应用。
- 警报器在 `NewAlarmInteractable.OnNetworkSpawn` 缓存按钮的世界坐标。移位和还原时都要同步更新 `buttonStartPos` 并清空 `buttonVelo`，否则下一帧按钮会弹回旧地点。接线盒要连同盒门和断线模型一起移动。
- 各端摆放戒指盒时更新 `RespawnIfBelowMap.spawnPos`。只有房主同步从未被拿过的戒指，玩家持有或拿过再放下的戒指保留当前位置。

## 隔离试验的接入记录

[正式 Advanced](../src/RatLab.Advanced/RatLab.Advanced.csproj) 排除 `Trials/**/*.cs` 和 `Text/pour.tsv`。下表四个分部类共 13 处注册。[单人练习](../extensions/Practice/RatLab.Practice.csproj)和[两种烟测](../eng/smoke.ps1)都定义 `RATLAB_TRIALS`，测试房不定义。[规则测试](../tests/RatLab.Tests/RatLab.Tests.csproj)只从该目录链接 `Trials/Rules/*.cs`。

| 试验分部 | 原生目标和时机 | 次数 |
| --- | --- | ---: |
| [SafeSumHooks](../src/RatLab.Advanced/Trials/SafeSumHooks.cs) | `PostIt.SetTextClientRpc` 与 `SafeButtonInteractable.GetText` 后缀，负责缺位显示和按键提示 | 2 |
| [ServiceGoalsHooks](../src/RatLab.Advanced/Trials/ServiceGoalsHooks.cs) | `BigRotatingDoorInteractable.__rpc_handler_1837078540` 后缀 `Pushed`，记录门缝和操作者 | 1 |
| [ServicePourHooks](../src/RatLab.Advanced/Trials/ServicePourHooks.cs) | `BeerTapInteractable.CanBeInteractedBy` 与 `__rpc_handler_3004362759` 前缀，`AlcoholInteractable.__rpc_handler_1264822390` 前后缀，酒龙头与酒流的 `GetText` 后缀 | 6 |
| [ServiceSinksHooks](../src/RatLab.Advanced/Trials/ServiceSinksHooks.cs) | `SinkOverflow.Update` 转译器，`OpenFaucetInteractable.CanBeInteractedBy` 前缀和 `__rpc_handler_1907421309` 前后缀 | 4 |

这 13 处注册共用 11 个原版目标。其中 `SinkOverflow.Update` 仍被正式任务锁使用，水龙头和酒龙头的两个 RPC 处理器仍被破坏进度使用。排除试验后，独立目标减少 8 个。`Computer.GeneratePuzzles`、`PushableBottle.InteractionTime`、`PushableBottle.GetText`、`PushableBottle.GetStatusBarText` 四处在项目中单独排除。

- 门缝、两桌吹烛、接酒、两边放水的编号 1003～1006 留给旧试验。仅在 `RATLAB_TRIALS` 下可通过 [ServiceTask.DrawExperimental](../src/RatLab.Advanced/Trials/ServiceTask.Trials.cs) 进入。正式任务不登记这些编号。
- [厨房门](../src/RatLab.Advanced/Trials/ServiceGoalsHooks.cs)按同两扇门的小开角度和持续时长判定。[两桌吹烛](../src/RatLab.Advanced/Trials/TableCandles.Trials.cs)用 [TablePair](../src/RatLab.Advanced/Trials/Rules/TablePair.cs) 分桌型计数。
- [保险箱合计](../src/RatLab.Advanced/Trials/SafeSum.cs)仍提供状态。缺位试验依赖上表中的纸条 RPC 后缀与有效对局帧。核对纸张、题面字形以及换局清理。
- [酒瓶重量变化](../src/RatLab.Advanced/BottleWeight.cs)在每次读取提示和时长时按同一局号取档。实机需让两只鼠先后接手，核对读条时长、松手保留、锁定暂停和最终计分。
- [两边放水](../src/RatLab.Advanced/Trials/ServiceSinks.cs)使用编号 1006。房主在 `ToggleOpenFaucetServerRpc` 对应的请求处理前核对身体引用并恢复读取位置。开水沿用原版警报。只有两边同开时[累计时间](../src/RatLab.Advanced/Trials/Rules/FaucetHold.cs)，每满一秒同步两个水槽的 `FillAmountVar`，累计满 8 秒关水。若「世界」提前结算，返回受牌鼠署名前复用同一关阀操作，失效或无写权的那侧跳过。见[收尾审计](research/task-extension-audit.md)。未抽中时沿用原版水槽逻辑。
- [别让这杯溢了](../src/RatLab.Advanced/Trials/ServicePour.cs)使用编号 1005，与原版放空啤酒互斥。入池前要求一座可用吧台、三个关着的酒龙头和各自独立的酒流组件。同一网络对象可能挂有多个组件，按组件引用区分。原版 `ToggleOpenServerRpc` 会写 `BeerTapGoal.CompletedBy`，接酒改由房主记录最后关阀的鼠，若由厨师关完则记该阀的开阀鼠。扣星和计分仍由原版处理。
- [接酒计量](../src/RatLab.Advanced/Trials/Rules/MeteredPour.cs)先结清原来开着的酒龙头，再处理本次开关或喝酒。酒量超过 100 格但未溢出时，原版 `DrinkServerRpc` 每口加 0.2 醉意。只计算到满醉为止的增量，每口最多扣 15 格，喝酒本身不能交杯。复核角色引用、醉意、原版帽子解锁和音效，再看任务书与短清单是否一起刷新。
- [电脑题型](../src/RatLab.Advanced/ComputerVariants.cs)写入 `ComputerPuzzle` 的题面缓存 `txt`、操作数 `InputA` 和 `InputB` 以及答案 `Result`。原版 `Computer.Update` 用 `GetText()` 将题面写到 `PuzzleTextVar`，`SubmitAnswerServerRpc` 按 `Result` 核对输入。私有缓存不可用时整组保留原题。实测时在客机核对题面与整除斜杠，在房主核对答题进度和锁机期间的暂停。
- [咬线换位](../src/RatLab.Advanced/Trials/WireShuffle.cs)核对四个已生成的 `CutCableInteractable`。四种 `Cable` 颜色必须齐全且不重复。每条整线和断线应共用该色的 `MeshRenderer.sharedMaterial`，四种材质各不相同。按开局快照重排 `Cable` 和这两处材质引用。原生提示和判题读取相同的 `Cable`。整线、断线和铜头的局部姿态、网格、碰撞与联网编号不变，铜头材质不改，显隐仍由原版控制。
- [房主会话](../src/RatLab.Advanced/Network/Session.cs)在首帧前只调用一次 [LocalView.ApplyWires](../src/RatLab.Advanced/LocalView.cs)。失败时清除本局咬线位并提示房主。客机首帧早于原件时，随同局后续帧补齐。另测先收到断线事件、再补齐配色。复位时只还原仍存在的原件颜色和整线、断线材质，不能复活已断的线或清空完成者。

## 更新后复核

先运行[本机验证](maintenance.md)。[契约检查器](../tests/RatLab.ContractCheck/Program.cs)核对补丁参数、转译目标、调用顺序和部分分支。另查 `AlternateStation` 的签名与摆位、地点行调用，桌烛三个接入点、火焰写入与完成者记录，以及[状态帧](protocol.md#frame)的偏移和参数读取。

双端任务用[记录核对脚本](../tests/RatLab.GoalsPair/Check-PairEvidence.ps1)按场景检查。[消息长度表](../tests/RatLab.LocalPair/Wire.ps1)包含局次和种类。下面是脚本要求，实测结果另见[验证记录](verification.md)。

- [破坏进度](../tests/RatLab.GoalsPair/Check-KickEvidence.ps1)（`Kick`）六局轮换厨师，核对关阀、长按提交、取消、零扣量和已完成任务。对照 `KICK_USE` 和 `KICK_SAMPLE`，按满一次只提交一次，破坏前后的次数与进度相符。
- [Kitchen](../tests/RatLab.GoalsPair/Check-KitchenEvidence.ps1) 两局换边和换主题。开发版（未发布）简单档应割开两袋面粉、烧掉四个厕纸团。客机当鼠时房主应收到六次操作和一次重放，房主当鼠时本机直调。1.0.0 的对应预期为三袋、四团和七次操作加一次重放。核对交互提示、按下与松开、重复割袋、两次扣星和返厅清理。[探针](../tests/RatLab.GoalsPair/KitchenRound.cs)可临时添加 Unity 输入设备，实体键鼠手感另测。

`CheckActionMessages`、`CheckCardActions`、`CheckTarotDraw`、`CheckPrivateBowls` 与 `CheckBowlRoom` 核对[消息布局](../src/RatLab.Advanced/Rules/CardMessages.cs)、抽牌、猜碗收件人及原版进出碗和抓取入口。另查[塔罗收发](../tests/RatLab.Tests/Transport/CardSessionTests.cs)、[猜碗收发](../tests/RatLab.Tests/Transport/GambleSessionTests.cs)和[阶段边界](../tests/RatLab.Tests/GambleRulesTests.cs)。实际时序和操作见[三端检查](maintenance.md#三端检查)。

核对嘲讽清零顺序、接近音乐的距离来源和离体动画的倒地判断。`CheckRevival` 另查幽灵归位与还魂操作、法阵复活前后缀及送笼记录清理。套身另查抓取关系、换肤与戴帽、相机取景和遮挡、语音输入的调用位置。`CheckPropRequest`、`CheckPropTransfer`、`CheckBowlDecoys` 分别核对披物起手、原物交接和假碗生成。锁机另查扣星分支、交互读条与各装置写入完成状态的位置。

牧羊人另查报点取景与收件人、关笼判定和结算顺序。另查内鬼进食、追猎自然饱食消耗、被抱时的嘲讽以及厨鼠各自的物理步。用 `CheckWardenHold`、`CheckHuntPressure` 和 `CheckTrapCare` 核对机器扣留、追猎加耗与治疗交接。鼠夹与受伤另查命中返回值、原版眩晕状态、治疗读条、短痛叫、抱鼠时两键与复位时机。毒饵复核所有权转移和本地警报。放置预览和警报按钮依赖按名称访问的私有成员。隔离回归另查接酒的两条原生请求、醉意写入和电脑题面。

枪手另查冲刺按键边沿、准星射线、枪械交互与原版致死请求、自动装备、普通装弹、败退放枪和物权、决斗帧和传送。静态检查只能确认这些调用仍在预期位置。再到游戏中核对 RPC 执行端、场景遮挡、碰撞轨迹和记分榜显示。
