# 模块边界与决策

## 依赖图

箭头从使用者指向依赖。BepInEx 负责发现插件，HarmonyX 在内存中接入现有方法。游戏程序集只作本地编译引用。内部分发的一键包附带加载器。

~~~mermaid
flowchart BT
    C[Config · 可选图形设置] --> A[Base API]
    Q[QoL · 房主规则与本地检查] --> A
    X[Advanced · 全员] --> A
    L[MapLoader · 场景快照] --> A
    R[Rooms · 可选地图] --> L
    R --> A
    T[第三方模组] --> A
    A --> B[BepInEx 5 / HarmonyX]
~~~

| 模块 | 自己管理 | 刻意不接管 |
| --- | --- | --- |
| [API](../src/RatLab.API) | 大厅模块报告与房规快照、设置入口权限、绘制事件、图形接口、本地提示、当前角色查询、对抗生命周期与抓取校验 | 房间政策、控件外观、职业数值 |
| [Config](../src/RatLab.Config) | 原生画布、房主控件、客机只读页与大厅“模组设置”便签 | 房规、配置值、网络同步 |
| [QoL](../src/RatLab.QoL) | Steam 容量、开门读条、数独救援、[预订牌争抢和传送对齐检查](../src/RatLab.QoL/ReservedSignGuard.cs) | 职业技能、全员安装检测、踢人 |
| [Advanced](../src/RatLab.Advanced) | 对局同步、鼠职与厨师流派、策反身份与胜负归属、场景布局、主线锁定、电脑题型、扩展任务池、鼠夹和 HUD | 上限、厨师人选、原版任务数量与基础计分 |
| [MapLoader](../extensions/RatLab.MapLoader) | 初始化后采集房主场景快照，发布刷新事件 | 选图、读外部文件、移物件或广播坐标 |
| [Rooms](../extensions/RatLab.Rooms) | 捷径、重组、拼房、图纸读取、开局协商和场景回收 | 职业分配、进阶局的铃位、普通任务规则 |

**进阶联机统一安装。** 首次安装用完整包。已有兼容加载器时，按[安装说明](install.txt)覆盖四个核心插件或含地图的六件套。当前房主决定房规，客机的本地设置不会覆盖房主。轮流开房时退出原房间，由下一位房主新建，大家无需更换插件。

第三方模组用 `Panel.RegisterOptions` 注册自己的入口，接入范例见[茶歇示例](../examples/TeaBreak/README.md)。API 负责让同房的客机浏览已公布的设置。模组要在对局中改变什么、是否需要全员安装、如何同步实际效果，由各自的玩法决定。

[MapLoader](../extensions/RatLab.MapLoader/README.md) 为依赖同版 API 的独立原型，向其他模组提供房主本局的只读地图快照。[Rooms](../extensions/RatLab.Rooms/README.md) 提供独立地图玩法。两项扩展都包含在可选的六插件地图包里。房主通过“地图玩法 → 地图模式”选餐厅捷径、拼房挑战或原房重组。客机自动跟随，详见[地图协商与放行](protocol.md#地图扩展联机)。仅用四插件时，进阶对抗只移动既有机关和法阵。安装六插件后，进阶可与餐厅捷径一起开启。

[捷径](../extensions/RatLab.Rooms/NativeShortcutRoute.cs)区分普通和进阶两种情况。普通捷径接管服务铃位置和提示。进阶捷径只建通道，保留进阶的铃位、任务提示和法阵。进阶捷径限普通或节日主题，房主核对全员同版 Advanced 报告，客机核对同版 Advanced 插件确实已加载，本地的房主开关不影响加入。

拼房挑战和原房重组须关闭进阶。前者的[房主自带图](../extensions/RatLab.Rooms/RoomTemplates.cs)每局开局读取一次 `BepInEx/config/RatLab/Layouts/Practice.room`，房主把当次已验证的布局发给客机。客机在内存中解析，不访问单机练习库。

**技术边界。** Config、QoL、Advanced 各有一条项目引用和一条 BepInEx 硬依赖，均指向 API。构建后由 [契约检查器](../tests/RatLab.ContractCheck/Program.cs) 读取成品核对。进阶客机最小依赖为同版 API + Advanced。只玩房主 QoL 时朋友可用原版。单装 API 不增加房规，但进入大厅后会自动上报已加载的 Rat Lab 模块和版本。API + Config 缺少功能插件时仍能从大厅看模组状态。

**控制权在哪里核对。** 房主处理延迟到达的输入或结束读条时，通过 [Round.ControlledPlayer](api.md#房主对局事件) 查询当前在线玩家控制的角色。涉及具体实体的动作还要与起手对象核对。API 不推断玩家能否用技能。预订牌在 QoL 判断是否仍能拾取，进阶动作在 Advanced 判断是否过冷却、能否入笼使用。练习房直接编译玩法源码，用本地控制对象替代房主查询，不同时加载正式插件。

## 关键时序

1. 标题页点“房间规则”按钮，Config 通过 [Panel](api.md#设置与规则的归属) 展示已安装功能模块的设置。建房时 QoL 的 [RoomSize](../src/RatLab.QoL/RoomSize.cs) 替换传给 Steam 的大厅容量。缩容下限取实际连接数和大厅成员数的较大值。
2. 在大厅等待时，装有 API 和 Config 的房主和客机都能按 F8 或使用“模组设置”便签。[大厅同步](protocol.md#大厅同步)将成员自报的模块和版本与房主设置一起下发。房主进入原版设置页编辑，客机只能查看。缺少报告或版本不同均不阻止开局。
3. 厨师人选沿用原版随机或手动点名。QoL 不再干预选人。原版生成角色和计分项。
4. `InitializeWorld` 返回时，API 先结束上一局。房主进入有效普通对抗才更新局号并发布 `Round.Started`。结算、重开、停服或切换房间都会使上一局失效，API 清空抓取保护后发布 `Round.Ended`。切换模式或主客身份时，上一局的普通对抗开关不会继续作用于新场景。此时 `GameManager.RatCage` 可能尚未赋值，笼子相关逻辑等实际交互再取。
5. 厨师确定后，启用进阶的房主在开局时生成 `Session.Epoch` 并锁定进阶规则。房主按技能鼠上限或全员职业模式[分配鼠职和流派](design.md#怎么分队)，普通身份一起洗牌。[十职](../src/RatLab.Advanced/Rules/JobDraw.cs)按先锋 4 职、游侠和支援各 3 职入池，单鼠排除傀儡师与魔术师。全员职业只允许启用的侦察员、欺诈师、飞鼠重复上场。[厨师选择](../src/RatLab.Advanced/ChefChoice.cs)在可用流派中提供至多三项，单鼠局排除牧羊人。真人厨师最多有 8 秒选一项，超时沿用第一项。内鬼鼠仅由局内策反产生。开局总鼠数决定[敲锅、稻草人、追猎和内鬼报点的冷却](../src/RatLab.Advanced/Rules/ChefCooldown.cs)，复活不重抽职业或刷新冷却。房主分别抽取任务方案和法阵点，储藏笼只排除 3 号法阵。客机从本局首个有效 Match 帧取得局次标识。后来加入的玩家不会触发整局停用。百变鼠的轮换池由[开局阵容和职业开关](../src/RatLab.Advanced/Rules/RotationDeck.cs)决定，轮换只换当前技能，身份仍归本人。
6. 开局[职业教学](../src/RatLab.Advanced/RoleIntro.cs)读取本人状态帧和当前按键，自动显示 8 秒，不需确认。厨师选择结束后再显示。内鬼被策反时另显示一次。多数鼠职沿用原版嘲讽输入，飞鼠使用跳跃。内鬼鼠按嘲讽键时发送 32 字节的报点请求。大力士选中吃鼠时发送 21 字节的 [MealIntent](protocol.md#mealintent)。厨师主技能和幽灵归位发送操作码 0。[搬笼](../src/RatLab.Advanced/CageMove.cs)沿用原生笼门交互，厨师空手瞄准关好的空笼，按住使用键 0.8 秒。准星在笼身上且本帧没有其他原版候选时，才补入真实笼门交互。房主在读条结束时复核条件，搬笼不会开门或结算救援分。远端欺诈师和大力士共用 8 字节的 `RequestAimed` 请求，传入施法瞬间的相机水平朝向供房主校验。移动仍由角色拥有者执行。网络对象替换时旧冲刺失效。
7. 扩展任务池默认开启。只有房主确认每条连接都报告了同版 Advanced，才会让 [ServiceTask](../src/RatLab.Advanced/ServiceTask.cs) 抽换可用主线。抽中后按原版流程扣星、计分和推进胜负，进度写入 `Frame.TaskProgress`。
8. [协议 v24](protocol.md) 使用 `ratlab.advanced.v24`。含 4 字节局次标识，Frame 为 236 字节，Cast 为 40 字节。Frame 同步厨师隐身阶段与时间、房主锁定的 41 项同步技能参数、个人冷却、本人的屏息状态、扩展任务池进度、伪装双方的身体编号、任务锁定截止时间、内鬼鼠的玩家编号、追猎时限与实际关押数及本人夹伤恢复所需的剩余路程。Cast 广播假鼠、稻草人、折返、屏息与鼠夹事件。投鼠、冲锋和受撞位移只发给相应角色的拥有端。拉扯仅发给抱鼠厨师。稻草人报警广播用于同步红眼，只有守望者收到位置提示。[敲锅](protocol.md#敲锅的两次判定)首声对全图自由鼠预警，第二声只查首声命中的原身体。每声首个命中位置随厨师 Frame 发送，其他位置用 Echo 单发给厨师。换位和落雷脱手提示只发给当事人。原生幽灵、物品归属、传送和鼠笼位置继续沿用游戏本身的机制。

### 大厅里的模块报告和房规

[`LobbySync`](../src/RatLab.API/LobbySync.cs) 在大厅用 `ratlab.lobby.2` 交换已加载的 Rat Lab 模块清单。房主根据实际连接登记报告，只向有报告的在线成员发送汇总。开局时房主为 `Round.Started` 回调保留报告，供 `Panel.AllHave` 核对连接和版本。回调结束后清理，返厅重新上报。独立的进阶对局频道负责技能和开局参数。

[`LobbyOptions`](../src/RatLab.API/LobbyOptions.cs)在房主端按 `Panel.RegisterOptions` 注册的模组入口采集各层页面。`Page` 进入普通子页，`Feature` 把左侧详情和右侧开关放在同一行。`Choice` 用于地图模式、捷径房间、拼房地图和房间布局。快照保留路径、标题、说明、开关、当前选项名和数值，不执行按钮动作。客机从快照绘制[只读页](api.md#让扩展的房规出现在客机页面)，不调用本机房规回调。标题、说明与选项名来自房主。开关状态和导航文字用本机语言。首页每页 8 个模组入口，按路径逐级返回。

[`NativePanel`](../src/RatLab.Config/NativePanel.cs)在客机主动请求查看时借用本机暂停页。原菜单布局临时隐藏，关闭后还原。常规暂停入口保持原样。模组状态把已生成角色与报告合并，房主还会补上尚未生成身体的连接。姓名取自本机已有角色。没有可比较的报告时显示“未检测到”。

### 大力士的力量、冲锋和拉扯

[Strongman](../src/RatLab.Advanced/Strongman.cs) 在房主端接原版进食完成路径。核对当前职业、玩家控制的身体与物品双向持有关系，同一食物网络编号在本局只记一次。大力士每吃完一份获得 `FoodAmount × 100` 点力量，上限 100，饱食度已满也给。按玩家编号保存，复活和轮换后保留，结束对局清空。大力士的 `Frame.Energy` 表示力量，侦察和离体仍用秒。

[吃鼠](../src/RatLab.Advanced/Devour.cs)借用原版救援读条。`Devour.Choose` 在交互起手时区分操作，普通救援始终走原版，只有明确选中吃鼠才发送请求。房主核对起手与结束时的目标、遮挡、距离及死活状态。读条 1 秒，活鼠收到警告。[StrongMeal](../src/RatLab.Advanced/StrongMeal.cs)按身体去重，已消费的身体不再接受抓取、伪装或借尸。活鼠沿用原版死亡和转幽灵路径，原玩家仍可复活。待原主接管幽灵或复活后的新鼠，房主才移除已停放的旧身体。吃鼠增加一次冲锋所需力量，封顶 100，保留原冷却。强化只跟随当前身体，15 秒内冲刺免耗，冲锋可撞晕厨师。

[Jobs](../src/RatLab.Advanced/Jobs.cs) 先区分是否被抱。被抱时由 `Strongman.Pull` 和 [Tug](../src/RatLab.Advanced/Tug.cs) 核对力量和拉扯资格，默认扣 5 点，两次有效拉扯至少间隔 0.2 秒。房主只向当前持有者发送 `Rush` 阶段 4。厨师本人端按[拉扯规则](../src/RatLab.Advanced/Rules/RushPull.cs)逐步施加侧向力与水平偏转，同时短暂压低前后惯性。达标前保留反向控制、纵向视角、交互和原有抓持。[Struggle](../src/RatLab.Advanced/Rules/Struggle.cs) 累计同一次被抓期间扣过力量的拉扯，中途停按不清零。达到 `StrongTugs`（默认 20）并成功放手后，用 `Rush` 阶段 6 使厨师眩晕 1 秒，放下再抓重新累计。

自由时先查冲锋冷却，再由 [StrongRush](../src/RatLab.Advanced/StrongRush.cs) 核对空手、身体和朝向。接受后默认扣 35 点力量并开始 5 秒冷却。冲锋最长 0.28 秒、最远 2 米。厨师被撞后的水平击退距离默认 3.5 米，取自房主 `ShoveTenths`，通过 `Rush` 阶段 1 或 5 的 `Y` 发送。普通冲锋只击退，吃鼠强化期间命中改用阶段 5，同时击晕厨师 1 秒。房主沿实际同步到的路段找第一次无墙阻挡的接触，推厨师或抛一只自由队友。被撞者在自己的物理步处理位移，不再触发连锁命中。换位时先中断旧路径。[距离和时长](../src/RatLab.Advanced/Rules/RushRules.cs)只管位移，撞击不强制松手。[ChefStun](../src/RatLab.Advanced/ChefStun.cs)另按服务器命中时间限制移动、抓鼠和主技能，提前撞墙不会缩短眩晕。位移和眩晕分开校验，迟到的旧眩晕不能覆盖新眩晕。

### 追猎者的计时与循迹

[Hunt](../src/RatLab.Advanced/Hunt.cs) 在房主端保存本次追猎的厨师身体和服务器截止时间，默认追猎 20 秒。`HuntTier` 同步实际关押的活鼠数。左下角显示实数，计算各项加成最多计 3 只。默认每只加耗 15%，最高 45%。房主按自然饱食消耗追加费用。[Movement](../src/RatLab.Advanced/Movement.cs) 在鼠的拥有端按本步实际冲刺扣费追加体力消耗，跳过免耗和独立的技能费用。加耗只在追猎期间作用于笼外鼠，排除内鬼鼠。换人、离场、到期或结束对局后清理。

[TrailView](../src/RatLab.Advanced/TrailView.cs) 从追猎者本机已有的鼠身体同步记录连续地面脚印，只有追猎期间才绘制。检查相机视野、墙体、地面连续性和速度方向，厨师空手顺着可见脚印跑时，[ChefMovement](../src/RatLab.Advanced/ChefMovement.cs)才按[循迹加成](../src/RatLab.Advanced/Rules/HuntRules.cs)提高加速度。抱鼠加速另走原有分支。协议只传 `HuntUntil` 与 `HuntTier`，不发送脚印列表或锁定目标。

### 强化鼠夹

[TrapSnare](../src/RatLab.Advanced/TrapSnare.cs) 在强化局按原版夹口查询触发与复位。手持物和能补饱食的食物不压夹。鼠和散落杂物同时压住时，优先命中能受伤的鼠。原件留在触发处。房主按当前鼠身体和网络编号记录[连续水平路程](../src/RatLab.Advanced/Rules/SnareRules.cs)。醒后累计走够 12 米、队友处理夹伤、死亡或身体失效时结束。再次中夹会取消上次的处理读条，重记 12 米。队友沿用原生扶起交互，房主在读满时复核距离、遮挡和双方身份。厨师空手复位要有原夹、视线且夹口未被占，成功只恢复原机关。

[TrapPreview](../src/RatLab.Advanced/TrapPreview.cs) 在原版可放位置绘制半透明鼠夹模型，触发后标出原位。预览没有碰撞体，鼠身上不挂模型。[TrapView](../src/RatLab.Advanced/TrapView.cs) 在各端跟踪同一具受伤鼠身体。清醒且在地面连续走动 0.4 秒后，于鼠当前位置播放原版 `FallDamageSound` 短痛叫。间隔至少 2 秒，停步后不再触发。房主用同一时间戳补发中夹事件，只续期，不重置叫声间隔。本人剩余路程见 `Frame.TrapMeters`，−1 表示关闭强化，0 表示开启且本人没有夹伤。

### 电脑题型与扩展任务池

[ComputerVariants](../src/RatLab.Advanced/ComputerVariants.cs) 在房主生成原题后，用[独立随机序列](../src/RatLab.Advanced/Rules/ComputerQuestions.cs)更新题面缓存、操作数和答案 `Result`。原版仍决定题数、键盘输入、题面同步与结算。找不到预期缓存字段时整组沿用原题。

[扩展任务池](../src/RatLab.Advanced/ServiceTask.cs)保留原版已抽中的录像带、安眠药和保险箱槽位。其余槽位只接纳房主在“扩展任务池”中开启且符合场景条件的新候选。三个子项分别控制微波炉、双厕、厨房门。只替换，不增加任务总数。可能未抽到，也可能抽到多项。原版每次揭晓前两项未完成任务。只有已经揭晓且未锁定的任务参与结算。

[ServiceGoals](../src/RatLab.Advanced/ServiceGoals.cs)核对厨房、储藏室微波炉同时关门运转，或厨房东、北、西三门中同两扇连续留小缝满 8 秒。[ToiletPair](../src/RatLab.Advanced/ToiletPair.cs)核对男厕和女厕各有 4 团由鼠松手的有效纸团。[ToiletSupply](../src/RatLab.Advanced/ToiletSupply.cs)在餐厅由房主补足初始缺口，揭晓后按未交付数减全场存量补足差额，不累计本局损失。拿走或暂时隐藏的联网纸仍算存量。落点不足时稍后重试，已有纸团仍可交付。任务书、原版短清单、地点和完成提示由 [TaskBook](../src/RatLab.Advanced/TaskBook.cs)适配，左下角不另设任务进度条。

### 牧羊人和内鬼鼠

[Shepherd](../src/RatLab.Advanced/Shepherd.cs) 复核持有关系和笼外队友。成功放走活鼠后，[Jobs](../src/RatLab.Advanced/Jobs.cs) 将其原身份替换为内鬼鼠，结束百变轮换并清除侦察和离体储备。同一时间一名。房主确认原身体死亡且仍未复活时，才允许替换。新策反成功后旧玩家改为普通鼠，新玩家继承报点剩余冷却。换局清空。通知只给厨师和新旧内鬼本人，身份编号随 Frame 同步。

[MoleVision](../src/RatLab.Advanced/MoleVision.cs) 结合玩家上报的[相机参数](protocol.md#moleview)及房主同步到的身体位置，逐鼠核对视野和遮挡。报点生效即开始冷却。每只可见的自由鼠各产生一条给厨师的 `Echo` 和一条给内鬼的 [MoleMark](../src/RatLab.Advanced/MoleMarks.cs)，坐标和截止时间相同。内鬼本人可见姓名，报空仅给本人提示。[ShepherdSwap](../src/RatLab.Advanced/ShepherdSwap.cs) 只在命中目标后启用，借用厨师个人帧的 `BoostUntil`。牧羊人平时能看见视野内的内鬼描边，报点命中后最多 3 秒内能隔墙看见内鬼，空手按主技能键可与其换位一次。房主检查双方实时位置和落点。[ChefMovement](../src/RatLab.Advanced/ChefMovement.cs) 从本人的现有标记读取位置和截止时间。牧羊人空手朝任一有效位置前进时，水平加速度提升 25%。不更新鼠的坐标，不叠加多个方向的收益。

内鬼偷吃与大力士共用[进食完成检查](../src/RatLab.Advanced/Strongman.cs)。房主认定内鬼吃完一份食物后，`Shepherd.FinishMeal` 调用 [`ChefCooldown.Reduce`](../src/RatLab.Advanced/Rules/ChefCooldown.cs) 按食物原本能补的饱食度缩短本人的报点冷却，每 10% 减 1 秒，满腹也算。就绪时不预存，不给力量，不改厨师冷却。

[MoleResult](../src/RatLab.Advanced/MoleResult.cs) 在全灭、全员入笼和厨师视察统计中排除内鬼鼠。原生身体和鼠笼仍然存在，搬空笼仍须检查全部活鼠。结算画面保留内鬼标识，胜负加成跟随厨师，回到大厅清理。

### 投掷手

[Bowling](../src/RatLab.Advanced/Bowling.cs) 在投掷手本机随准星更新预计弧线和第一处接触点。按住时不发消息，松开才请求房主按当时视角、手位、持有关系、读条和空间复核。投掷没有技能冷却，上次飞行结束后才能再投。放下、换物或被震落会取消瞄准。鼠由身体拥有端移动，房主按同步到的实际轨迹判定首个命中和遮挡。活鼠投掷命中时两只活鼠都晕，投鼠尸、枪和能补饱食的食物只晕目标。房主按 `ThrowStunTenths` 结算，默认 3.5 秒。药瓶不受影响。

[BowlingPoison](../src/RatLab.Advanced/BowlingPoison.cs) 等枪、食物或药瓶放下并归还物权后驱动原版刚体。枪和食物保留原状态。药瓶直接命中或落地溅射最多使一只鼠中毒，只在命中后扣一次药量。[投掷规则](../src/RatLab.Advanced/Rules/BowlingRules.cs) 维护瞄准范围、飞行时间和碰撞阈值。

### 傀儡师的控制与显示

房主通过 [Puppet](../src/RatLab.Advanced/Puppet.cs) 选择最近的合格目标，排除内鬼鼠。[RatStatus](../src/RatLab.Advanced/RatStatus.cs) 核对距离、遮挡及读条。`PuppetActor` 和 `PuppetShell` 分别标识傀儡师和伪装目标，两项都为 0 表示没有伪装。单个 0 可以是有效对象编号。厨师抓走被模仿的队友或鼠尸，伪装随之解除。

[Jobs](../src/RatLab.Advanced/Jobs.cs) 先处理主动解除伪装，再由 [Cooldowns](../src/RatLab.Advanced/Rules/Cooldowns.cs) 判断能否再次发动。成功伪装时开始个人冷却，默认 20 秒，可调 5～120 秒。解除伪装不改变冷却，冷却归零也不强制解除。

[PuppetLook](../src/RatLab.Advanced/PuppetLook.cs) 隐藏目标模型，让傀儡师使用对方的皮肤和帽子，动作和表情由原版处理。伪装成鼠尸时，显示的鼠仍会跑跳，鼠尸本身保持死亡。

[PuppetView](../src/RatLab.Advanced/PuppetView.cs) 在被模仿的活队友本机切换镜头并限制角色输入，保留语音。第三人称跟随身体，原版未同步绕身观察的转角。结束后恢复各自视角与显示。

### 主线任务锁定

[GoalLock](../src/RatLab.Advanced/GoalLock.cs) 在原版 `CheckWinConditions` 前后比较餐厅星数。房主在整批结算后按[时钟规则](../src/RatLab.Advanced/Rules/GoalLockRules.cs)决定是否开始一次暂停，完成最后一项时不再计时。`GoalLockUntil` 是服务器截止时间，0 表示未锁定。开关和时长来自[地图与任务设置](../src/RatLab.Advanced/Settings/HostOptions.cs)，独立于 41 项技能参数。各端按局次和截止时间去重起始通知，左下角显示倒计时。只有瞄准被暂停的任务交互时，才在对应交互行显示剩余秒数。

锁定期间保留已揭晓的任务信息和锁前交付，暂缓当前主线交互、自动进度与再次扣星。三项新增主线同样受锁定影响。救援、职业技能和复活法阵仍按各自规则。

### 厨师主技能的归属

[ChefSkills](../src/RatLab.Advanced/ChefSkills.cs) 保存本局流派，统一处理起手、主技能扣费和对外状态。隐行者按阶段决定交互和移动倍率，完全显形后固定冷却 8 秒。牧羊人只能在没有内鬼或内鬼已死亡而未复活时策反。投掷不设技能冷却。其余三种流派按开局总鼠数确定冷却。守望者放下稻草人即扣费，默认 10 秒内可折返。敲锅首声起手即开始冷却。发出第二声才将原冷却截止时间推迟 5 秒。大房抱鼠加速按开局鼠数确定，仅由本机厨师在抱鼠时应用。搬笼和屏息各有独立的个人冷却。

[ChefMovement](../src/RatLab.Advanced/ChefMovement.cs) 在厨师拥有端核对身体编号，用 [`CloakRules.AtTime`](../src/RatLab.Advanced/Rules/CloakRules.cs) 和服务器时间确定阶段。渐隐 1.2 秒与渐显 1.8 秒期间，`Acceleration` 和 `CrouchAcceleration` 乘 0.2。两段分别在厨师位置响两声和三声铃，不额外震动。只在完全隐身时屏蔽常规脚步、心跳和近身音乐。侦察员仍能看见厨师轮廓。完全隐身期间乘 1.3。每个物理步后恢复字段原值，不叠加抱鼠或循迹加速，也不修改趴下动作。

[Sentry](../src/RatLab.Advanced/Sentry.cs) 在房主端固定放置时的站立眼位和方向，沿用原版 `ChefBot` 的 75° 垂直视角和 16∶9 画幅。每 0.05 秒检查前方 10 米内的自由鼠，至少两个身体可见点在视野内且无遮挡才开始该鼠的 0.6 秒计时。断视、换身体或采样间隔超过 0.2 秒会重算。`Cue.Watched` 只写入对应鼠的帧。首次满足条件后各端通过 `Alert` 点亮红眼，厨师得到稻草人所在地的提示。一次放置只报一次。

[Recall](../src/RatLab.Advanced/Recall.cs) 发起折返就停止警戒。读条默认 0.8 秒，只有读条期间禁止抓取。稻草人晃动，没有额外音效。完成后可立即手动抓鼠，提前按下不排队。

[Listening](../src/RatLab.Advanced/Listening.cs) 在房主端按身体编号保留首声命中名单。[Listen](../src/RatLab.Advanced/Rules/Listen.cs) 分开计算预警、标记、追加和定身期限。首声默认预警 1.8 秒，判定时仍在跑动才命中。命中后 6 秒内可空手再敲一次。第二声预警 0.4 秒，判定时原身体仍可探测就定身 0.6 秒，再标一次当前位置。两声的固定位置默认各显示 1.5 秒。

[Movement](../src/RatLab.Advanced/Movement.cs) 在鼠的拥有端用 `Cue.Rooted`、`CueUntil` 和当前身体状态决定是否阻止移动。清除水平惯性与缓存跳跃，保留转头、重力、落地和非移动交互。既有投掷与冲锋位移优先处理。

[目标条件](../src/RatLab.Advanced/RatStatus.cs) 区分鼠能否自由行动和厨师能否定位它。关笼后不能被敲锅标记，只有通灵师与魔术师可以使用职业技能。百变鼠依当前能力判断。抓持中的换位、拉扯与挣脱各自检查条件。只有 Advanced 需要判断这些关系，暂不扩展 API。

## 已采纳的决策

**D01 · 基础接口和功能分开。** 人数与救援都由房主决定，合并在 QoL。Config 只提供界面，由 API 调度，功能模块各自保存配置。移出 Config 后没有面板或便签，房主的已有配置、API 大厅上报与进阶对局仍可工作。

**D02 · 由房主决定进阶开局。** 进阶联机请统一安装同版。报告不限制开局，但全员同版 Advanced 是抽取扩展任务的条件。缺少 Advanced 时无法处理进阶对局消息，版本不同可能导致玩法或显示不一致。

**D03 · 两层构建。** GitHub 不持有游戏文件。CI 链接真实规则、会话源码并模拟传输。本机使用实际程序集构建，再检查引用、补丁参数和插件依赖。两层都不能证明真实延迟、地图碰撞或显示位置正确，仍需 [真人验证](playtest.md)。

**D04 · 用现有家具摆放任务。** [Seating](../src/RatLab.Advanced/Rules/Seating.cs) 组合 8 套桌面、4 套墙面与 12 组配套摆位，最多 384 套。[六种换位范围](design.md#餐厅换场)通过筛选整套方案实现。固定设备时也固定保险箱。连续抽取避开上次桌面，配套组有多个候选时也避开上次配套组，墙面可以重复。房主通过 `Frame.Layout` 下发方案号和独立法阵点。[Restaurant](../src/RatLab.Advanced/Restaurant.cs) 在各端移动原版装置。号码纸跟随电话。电脑仍在办公室。用[摆位复核单](slot-review.md)核对任务提示、遮挡和恢复。

**D05 · 共用动作，隔离规则。** API 提供抓取保护和限时禁抓。Advanced 按使用者计时，格斗家被抱时按一次即请求挣脱，成功自动爆发。两招共用本人 45 秒冷却，同一厨师受到的短期保护仍单独检查。数独首次完成后去重留在 QoL。独立练习房只负责场景布置、假玩家和测试输入，正式插件不引用它。

设计调整记录背景、代价和验收证据。研究来源见[资料与取舍](references.md)和[白皮书](whitepaper.md)。
