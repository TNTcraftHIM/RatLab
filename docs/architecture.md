# 模块边界与决策

## 依赖图

箭头从使用者指向依赖。BepInEx 负责发现插件，HarmonyX 在内存中接入现有方法。游戏程序集只作本地编译引用。内部分发的一键包附带加载器。

~~~mermaid
flowchart BT
    C[Config · 可选图形设置] --> A[Base API]
    Q[QoL · 房主规则与本地检查] --> A
    X[Advanced · 全员] --> A
    A --> B[BepInEx 5 / HarmonyX]
~~~

| 模块 | 自己管理 | 刻意不接管 |
| --- | --- | --- |
| [API](../src/RatLab.API) | 设置入口权限、绘制事件、图形接口、本地提示、当前角色查询、对抗生命周期与抓取校验 | 房间政策、控件外观、职业数值 |
| [Config](../src/RatLab.Config) | 原生画布、控件与大厅“模组设置”便签 | 房规、配置值、网络同步 |
| [QoL](../src/RatLab.QoL) | Steam 容量、厨师轮班、开门读条、数独救援、[预订牌争抢和传送对齐检查](../src/RatLab.QoL/ReservedSignGuard.cs) | 职业技能、全员安装检测、踢人 |
| [Advanced](../src/RatLab.Advanced) | 对局同步、鼠职与厨师流派、策反身份与胜负归属、场景布局、主线锁定、额外任务、道具和 HUD | 上限、厨师人选、原版任务数量与基础计分 |

**进阶联机统一安装。** 首次安装用完整包。已装兼容加载器的用户按[安装说明](install.txt)覆盖四个插件。当前房主决定房规，客机的本地设置不会覆盖房主。轮流开房时退出原房间，由下一位房主新建，大家无需更换插件。

[MapLoader](../extensions/RatLab.MapLoader/README.md) 为依赖同版 API 的独立原型，向其他模组提供房主本局的只读地图快照。正式四插件不依赖它，安装包也不含它。

**技术边界。** Config、QoL、Advanced 各有一条项目引用和一条 BepInEx 硬依赖，均指向 API。构建后由 [契约检查器](../tests/RatLab.ContractCheck/Program.cs) 读取成品核对。进阶客机最小依赖为同版 API + Advanced。只玩房主 QoL 时朋友可用原版。单装 API 不增加房规，API + Config 缺少功能插件时没有可调选项。

**控制权在哪里核对。** 房主处理延迟到达的输入或结束读条时，通过 [Round.ControlledPlayer](api.md#房主对局事件) 查询当前在线玩家控制的角色。涉及具体实体的动作还要与起手对象核对。API 不推断玩家能否用技能。预订牌在 QoL 判断是否仍能拾取，进阶动作在 Advanced 判断是否过冷却、能否入笼使用。练习房直接编译玩法源码，用本地控制对象替代房主查询，不同时加载正式插件。

## 关键时序

1. 标题页点“房间规则”按钮，Config 通过 [Panel](api.md#设置与规则的归属) 展示已安装功能模块的设置。建房时 QoL 的 [RoomSize](../src/RatLab.QoL/RoomSize.cs) 替换传给 Steam 的大厅容量。F8 和便签入口只在房主进入大厅等待时可用。缩容下限取实际连接数和大厅成员数的较大值。
2. 房主开启进阶对抗即可开局。大厅不发布进阶标识，也不收集玩家回执。
3. 游戏调用 `GetChefStartClientIds`，普通对抗沿用单厨。开启轮班后，QoL 只调整随机选出的唯一人选，手动点名结果保持不变。原版生成角色和计分项。
4. `InitializeWorld` 返回时，API 先结束上一局。房主进入有效普通对抗才更新局号并发布 `Round.Started`。结算、重开、停服或切换房间都会使上一局失效，API 清空抓取保护后发布 `Round.Ended`。QoL 只记录实际生成的厨师。切换模式或主客身份时，上一局的普通对抗开关不会继续作用于新场景。轮班记录在关服或关闭开关时清空。此时 `GameManager.RatCage` 可能尚未赋值，笼子相关逻辑等实际交互再取。
5. 厨师确定后，启用进阶的房主在开局时生成 `Session.Epoch` 并锁定进阶规则。房主按技能鼠上限或全员职业模式[分配鼠职和流派](design.md#怎么分队)，普通身份一起洗牌。[九职](../src/RatLab.Advanced/Rules/JobDraw.cs)按先锋、游侠、支援各三职入池，单鼠排除傀儡师与魔术师。全员职业只允许启用的侦察员、诈骗师、飞鼠重复上场。七种厨师流派中，单鼠局排除牧羊人。内鬼鼠仅由局内策反产生。开局总鼠数决定[五种主技能和内鬼报点的冷却](../src/RatLab.Advanced/Rules/ChefCooldown.cs)，复活不重抽职业或刷新冷却。房主分别抽取任务方案和法阵点，储藏笼只排除 3 号法阵。客机从本局首个有效 Match 帧取得局次标识。后来加入的玩家不会触发整局停用。百变鼠的轮换池由[开局阵容和职业开关](../src/RatLab.Advanced/Rules/RotationDeck.cs)决定，轮换只换当前技能，身份仍归本人。
6. 多数鼠职沿用原版嘲讽输入，飞鼠使用跳跃。内鬼鼠按嘲讽键时发送 32 字节的报点请求。厨师主技能和幽灵归位发送操作码 0。[搬笼](../src/RatLab.Advanced/CageMove.cs)沿用原生笼门交互，厨师空手瞄准关好的空笼门后，按住使用键 0.8 秒。房主在读条结束时复核条件，搬笼不会开门或结算救援分。远端诈骗师另发 8 字节请求，传入施法瞬间的相机水平朝向供房主校验。移动仍由角色拥有者执行。网络对象替换时旧冲刺失效。
7. “任务锁定”与“额外任务”是两个独立开关。开启额外任务时，房主的 [BonusOvens](../src/RatLab.Advanced/BonusOvens.cs) 读取两台原版微波炉及炉门的网络状态。[OvenGoal](../src/RatLab.Advanced/Rules/OvenGoal.cs) 记录本局首次同时运转的结果，下一局重置。原版主线、分数、成就和胜负逻辑照常。
8. [协议 v15](protocol.md) 使用 `ratlab.advanced.v15`。含 4 字节局次标识，Frame 为 218 字节，Cast 为 40 字节。Frame 同步厨师隐身阶段与时间、房主锁定的 36 项技能参数、个人冷却、本人的屏息状态、双炉进度、伪装双方的身体编号、任务锁定截止时间和内鬼鼠的玩家编号。Cast 广播投掷预警、飞扑、小票、假鼠、稻草人、折返和屏息。敲锅对全图自由鼠预警，侦察员同样按跑动状态判定。首个命中位置随厨师 Frame 发送，其他位置用 Echo 单发给厨师。换位和落雷脱手提示只发给当事人。原生幽灵、物品归属、传送和鼠笼位置继续沿用游戏本身的机制。

### 牧羊人和内鬼鼠

[Shepherd](../src/RatLab.Advanced/Shepherd.cs) 复核持有关系和笼外队友。成功放走活鼠后，[Jobs](../src/RatLab.Advanced/Jobs.cs) 将其原身份替换为内鬼鼠，结束百变轮换并清除旧职业储备。每局最多一名，复活保留阵营、免饿与报点冷却。换局清空。策反提示仅发给两名当事人，身份编号随全员 Frame 同步。

[MoleVision](../src/RatLab.Advanced/MoleVision.cs) 结合玩家上报的[相机参数](protocol.md#moleview)及房主同步到的身体位置，逐鼠核对视野和遮挡。报点生效即开始冷却。每只可见的自由鼠产生一条仅发给厨师的 Echo，使用同一截止时间。没有目标时不发位置。

[MoleResult](../src/RatLab.Advanced/MoleResult.cs) 在全灭、全员入笼和厨师视察统计中排除内鬼鼠。原生身体和鼠笼仍然存在，搬空笼仍须检查全部活鼠。结算画面保留内鬼标识，胜负加成跟随厨师，回到大厅清理。

### 保龄球投手

[Bowling](../src/RatLab.Advanced/Bowling.cs) 锁定按键时的瞄准点，发出预警后开始冷却。0.3 秒后复核原持有关系、手边空间和起投位置。放下、换物或被震落会取消投掷。鼠由身体拥有端移动，房主按同步到的实际轨迹判定首个命中和遮挡。投掷物为活鼠时，命中后两只活鼠都晕 2 秒。鼠尸只晕目标。

[BowlingPoison](../src/RatLab.Advanced/BowlingPoison.cs) 等药瓶放下并归还物权后驱动原版刚体。直接命中或落地溅射最多使一只鼠中毒，只在命中后扣一次药量。[投掷规则](../src/RatLab.Advanced/Rules/BowlingRules.cs) 维护瞄准范围、飞行时间和碰撞阈值。

### 傀儡师的控制与显示

房主通过 [Puppet](../src/RatLab.Advanced/Puppet.cs) 选择最近的合格目标，排除内鬼鼠。[RatStatus](../src/RatLab.Advanced/RatStatus.cs) 核对距离、遮挡及读条。`PuppetActor` 和 `PuppetShell` 分别标识傀儡师和伪装目标，两项都为 0 表示没有伪装。单个 0 可以是有效对象编号。厨师抓走被模仿的队友或鼠尸，伪装随之解除。

[Jobs](../src/RatLab.Advanced/Jobs.cs) 先处理主动解除伪装，再由 [Cooldowns](../src/RatLab.Advanced/Rules/Cooldowns.cs) 判断能否再次发动。成功伪装时开始个人冷却，默认 20 秒，可调 5～120 秒。解除伪装不改变冷却，冷却归零也不强制解除。

[PuppetLook](../src/RatLab.Advanced/PuppetLook.cs) 隐藏目标模型，让傀儡师使用对方的皮肤和帽子，动作和表情由原版处理。伪装成鼠尸时，显示的鼠仍会跑跳，鼠尸本身保持死亡。

[PuppetView](../src/RatLab.Advanced/PuppetView.cs) 在被模仿的活队友本机切换镜头并限制角色输入，保留语音。第三人称跟随身体，原版未同步绕身观察的转角。结束后恢复各自视角与显示。

### 主线任务锁定

[GoalLock](../src/RatLab.Advanced/GoalLock.cs) 在原版 `CheckWinConditions` 前后比较餐厅星数。房主在整批结算后按[时钟规则](../src/RatLab.Advanced/Rules/GoalLockRules.cs)决定是否开始一次暂停，完成最后一项时不再计时。`GoalLockUntil` 是服务器截止时间，0 表示未锁定。开关和时长来自[地图与任务设置](../src/RatLab.Advanced/Settings/HostOptions.cs)，独立于 36 项技能参数。

锁定期间保留已揭晓的任务信息和锁前交付，暂缓当前主线交互、自动进度与再次扣星。救援、职业技能、双炉和复活法阵各走原有规则。

### 厨师主技能的归属

[ChefSkills](../src/RatLab.Advanced/ChefSkills.cs) 保存本局流派，统一处理起手、主技能扣费和对外状态。隐身鬼只检查进出阶段，没有冷却。牧羊人每局只可成功策反一次。其余五种流派按开局总鼠数确定冷却。稻草人放下即扣费，折返只消费已有的假人。敲锅起手扣费，[Listening](../src/RatLab.Advanced/Listening.cs) 单独维护预警名单和标记，服从同一个服务器截止时间。飞扑和小票封条在房主确认有可用地面后扣费。大房抱鼠加速按开局鼠数确定，仅由本机厨师在抱鼠时应用。搬笼和屏息各有独立的个人冷却。

[目标条件](../src/RatLab.Advanced/RatStatus.cs) 区分鼠能否自由行动和厨师能否定位它。关笼后不能被敲锅标记，只有通灵师与魔术师可以使用职业技能。百变鼠依当前能力判断。抓持中的换位与挣脱仍各自检查条件。只有 Advanced 需要判断这些关系，暂不扩展 API。

## 已采纳的决策

**D01 · 基础接口和功能分开。** 人数与救援都由房主决定，合并在 QoL。Config 只提供界面，由 API 调度，功能模块各自保存配置。这样进阶客机无需安装房主界面，单独移出 Config 也不影响原有房规。

**D02 · 由房主决定进阶开局。** 推荐全员安装同版。未安装或版本不匹配不会阻止房主启用进阶，这些玩家看不到同步地图、技能界面和场景效果。

**D03 · 两层构建。** GitHub 不持有游戏文件。CI 链接真实规则、会话源码并模拟传输。本机使用实际程序集构建，再检查引用、补丁参数和插件依赖。两层都不能证明真实延迟、地图碰撞或显示位置正确，仍需 [真人验证](playtest.md)。

**D04 · 用现有家具摆放任务。** [Seating](../src/RatLab.Advanced/Rules/Seating.cs) 将服务铃、电话和戒指盒编成 8 套方案，避免各自抽点后互相遮挡。房主通过 `Frame.Layout` 下发方案号和独立法阵点。[Restaurant](../src/RatLab.Advanced/Restaurant.cs) 在各端移动原版装置。任务书和 Tab 仅显示已揭晓任务所在的房间名。11、13 号柜内点已禁用，戒指仅用 9、12 号。电脑留在办公室，不生成新桌。场景更新后复核[点位与笼位组合](slot-review.md)。

**D05 · 共用动作，隔离规则。** API 提供抓取保护和限时禁抓。Advanced 按使用者计时，格斗者的体力爆发和挣脱共用本人 45 秒冷却，同一厨师受到的短期保护仍单独检查。数独首次完成后去重留在 QoL。独立练习房只负责场景布置、假玩家和测试输入，正式插件不引用它。

设计调整记录背景、代价和验收证据。研究来源见[资料与取舍](references.md)和[白皮书](whitepaper.md)。
