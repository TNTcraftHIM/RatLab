# 数值从哪来

2026-12-31 首次整理，对应源码 `98f5904`（v56 冻结版）。表内按 1.0.1 候选版记录默认值和出处，另标旧版对照。现行规则见[游戏手册](../design.md)。

**改数值时同一次提交里改这里。** 新增或改动玩家能感觉到的数，就加一行或改一行。找不到依据就写「没有依据」，再写试玩看什么、往哪边调。把数字复述一遍不算依据。[能力预算](../roles.md)是模型估分，也不算。

**还没有真人对局数据。** 「实测」只指在隔离副本里用脚本或单人跑过，说明走得通，说明不了好不好玩。

| 类别 | 意思 |
| --- | --- |
| 没有依据 · 在范围内 | 有参照，现值在参照范围里，没查到当初为什么这样定 |
| 没有依据 · 偏离 | 有参照，现值对不上 |
| 没有依据 · 只能试玩 | 没有能套的参照 |
| 推算 | 从已有的量按公式算出 |
| 原版 | 取自原版 |
| 参考 | 沿用另一款游戏的数 |
| 房主 | 房主定过，见[房主的决定](../decisions.md)或表内消息编号 |
| 实测 | 在隔离副本里量过或跑过 |

**范围。** 只记影响玩法或玩家感受的量，省略排版坐标、数组下标和协议编号。练习房的旧拼房数据仅作对照。脚本查的是表中写明的文件和符号。数值、单位、算式和有没有漏项，仍需对照源码和手册。

**代码列怎么读。** 文件名后列出对应的字段或方法。职业、交互和房规的路径从 [src/RatLab.Advanced](../../src/RatLab.Advanced) 算起，地图从 [extensions/RatLab.Rooms](../../extensions/RatLab.Rooms) 算起。职业参数在各自的 `Rats/` 和 `Chefs/` 文件中，界面用的默认值按 [RoleSheet](../../src/RatLab.Advanced/Roles/RoleSheet.cs) 换算，`initial` 除以 `scale`，未指定倍率时按 1 算。

**常用的原版量。** 厨师走路约 3.20 米/秒，鼠走路约 1.2、冲刺约 1.68，见[三秒能走多远][三秒]，是按原版参数估的。轻跳 0.49 米，满跳 1.16 米、滞空 0.79 秒，见 [DodgeWave.cs](../../src/RatLab.Advanced/Rules/DodgeWave.cs) 注释里的实测。按原版推荐设置，总人数 1～5 人时满饱食撑 280 秒，6 人起撑 240 秒。下文换算自然饥饿用 240 秒，每秒约掉 0.42 个百分点，见[原版规则][规则]。

## 互相矛盾的

- **大房间的追猎空档不足 4 秒。** 追猎默认 20 秒，已到滑杆上限。开局有 13 只鼠时，默认冷却 22 秒，只空出 2 秒。`Rules/HuntRules.cs CooldownReduction` 只限制减免幅度，原本就短的冷却不会补长。
- **显形短冲读错了百分比。** 《黎明杀机》的 150% 以求生者 4.0 米/秒为 100%。幽灵冲到 6.0，只比自己平时的 4.6 快 30%，这里给了 50%。
- **写死的数不跟设置走。** 循迹加速设成 25%，笼里有鼠时实际是 40%，多出的 15 个百分点 没有滑杆。傀儡师脱身 +35% 不随欺诈师的滑杆变。内鬼标记至少 3 秒，传送时限调到 3 秒以下也不会更短。
- **0.5 秒免抓在单厨局不起作用。** 同一刻开始的 1.25 秒禁抓把它盖住了。
- **盗梦镜厅的桌子不对称。** 注释写「对称十字」，东西各 2.68 米，南北是 3.50 和 3.10 米。
- **旧调研里的过期数。** [game-design](game-design.md) 的 1.8 秒预警，现在是 0.5。[duel](duel.md) 的 1.25 秒眩晕，现在是 1.5。[chef-study](chef-study.md) 和 [party-design](party-design.md) 的 10 次挣脱，现在是 8。[references](references.md) 的 2 秒短冲，现在是 3。

## 老鼠职业

| 名称和数值 | 代码 | 依据类别 | 依据 | 怎么核对 |
| --- | --- | --- | --- | --- |
| 欺诈师冷却 30 秒 | `Rats/Trickster.cs Cooldown` | 没有依据 · 只能试玩 | v9 起就是 30，提交没写原因。假身只在场 3 秒，占一成时间 | 记厨师追错假身几次。骗不到就缩短，次次骗到就加长 |
| [欺诈师](../design.md#欺诈师)最多放出 5 只假鼠或假碗 | `Rules/DecoyFormation.cs Count Turn IsMirror` | 房主 | #16969、#16972、#16982。含真身共 6 只，间隔 60°，相邻两只转向相反。全部出现时 3 只同向（含真身）、3 只镜像。1.0.0 为 1 真 6 假 | 分别向左、向右横移，看真身和两侧邻位能否交错穿过 |
| 真假鼠起手时离圆心 0.30 米 | `Rules/DecoyFormation.cs Radius` | 没有依据 · 只能试玩 | 沿用原半径，待试玩。相邻中心距为 2 × 0.30 × sin(π/6) = 0.30 米，大于鼠身宽约 0.20 米 | 记厨师第一次追向谁，能否听脚步认出真鼠 |
| 欺诈师冲刺加速度 +35% | `Rats/Trickster.cs Acceleration` | 没有依据 · 只能试玩 | [Sprint Burst][冲刺爆发] 是 +50%。但那边杀手只比求生者快 15%，这边厨师比冲刺鼠快 90%，不能照搬 | 从同一距离起跑，看多拐几个弯才被追上 |
| 格斗家冲刺免耗 4 秒 | `Rats/Fighter.cs Stamina` | 没有依据 · 只能试玩 | 原版满体力冲 5 秒，等于多冲八成，约 6.7 米 | 看能不能跑进下一扇门 |
| 格斗家按 8 次挣脱 | `Rats/Fighter.cs Escape` | 没有依据 · 只能试玩 | 从 20 改到 10 再到 8，都没写原因。8 次合 4 次拉扯，最快 0.6 秒 | 用[现成的对照卡](pressure-playtest.md#四局一组)比 10 和 8。送笼路上总能挣脱就加次数 |
| 格斗家挣脱或萨满震落厨师手里的鼠或物件后，厨师默认晕 1 秒 | `Rats/Fighter.cs Stun` `Rats/Shaman.cs Stun` | 房主 | 格斗家要求 0.5～1 秒（#14525、#14533、#14636）。萨满只定了短暂眩晕（#15375、#15379），具体时长待试玩 | 分开记松手到再次抓到鼠的时间 |
| 格斗家挣脱后，厨师 1.25 秒不能抓 | `Rules/Balance.cs GrabLockSeconds` | 没有依据 · 只能试玩 | [旧记录](references.md#玩法参考)写明是试验值。按默认眩晕 1 秒算，厨师醒来后还有 0.25 秒不能抓，但已经能走动 | 多数很快又被抓就加长，追不上就缩短 |
| 傀儡师伪装起手扣 5 个百分点饱食度，每秒再扣 1 个百分点，冷却 20 秒 | `Rats/Puppeteer.cs Cost Drain Cooldown` | 没有依据 · 只能试玩 | 起手等于 12 秒自然挨饿。伪装时掉饱食是平时的 3.4 倍 | 看玩家装多久。几乎没人敢装就降每秒那项 |
| 侦察储备 4 秒，停 6 秒后每 6 秒补 1 秒，启动门槛和最低消耗各 1.5 秒 | `Rats/Scout.cs Reserve Minimum` | 没有依据 · 只能试玩 | 从开启算到补满共 34 秒。用 4 秒，等 6 秒，回充 24 秒。约 12% 的时间能看。房主说先不加强（#13122） | 数报点后队友改没改路 |
| 通灵师储备 16 秒，每 3 秒补 1 秒，停用后等 0 秒 | `Rats/Medium.cs Reserve` | 没有依据 · 只能试玩 | 从离体算到补满共 64 秒。用 16 秒后立即开始回充，48 秒补满。四分之一时间在外面 | 看离体一次做成几件事 |
| 通灵师门槛 4 秒，每次至少扣 3 秒，离体 0.3 秒后能归位 | `Rats/Medium.cs Reserve RecallDelay` | 没有依据 · 只能试玩 | 0.3 秒略长于平均反应 [0.231 秒][反应]，能挡住连按误归位 | 试快速连按两次 |
| 换位冷却 20 秒，扣 15 个百分点饱食度 | `Rats/Magician.cs Cooldown Cost` | 没有依据 · 只能试玩 | 相当于 36 秒自然挨饿 | 记被换走的人停工几秒 |
| 百变鼠每 30 秒换招 | `Rats/Wildcard.cs Rotation` | 没有依据 · 只能试玩 | v11 加入后没变过，没写原因 | 看有没有还没用就换掉的招 |
| 幽影站定 5%～10%，静步 16%，走路 44%，开始互动 27%，冲刺 100% | `Rats/Wisp.cs Resting` `Rules/WispRules.cs SpeedPower ActionStart SettleSeconds Opacity` | 房主看录像定下 #14743 | 在 2、5、10 米和画面边缘各拍一段，按「正面看得清，远处和余光不显眼」选定 | 暗处和亮处各站一次，问厨师看没看见 |
| 幽影显形 0.15 秒，变淡 0.4 秒 | `Rules/WispRules.cs RevealSeconds FadeSeconds` | 没有依据 · 只能试玩 | 显形比平均反应快，来得及露馅 | 起跑时问厨师有没有觉得突然冒出来 |
| 塔罗师活鼠抽牌默认冷却 30 秒 | `Rats/TarotReader.cs Cooldown` | 没有依据 · 只能试玩 | 按默认牌率，活鼠每次初抽有 8% 的机会抽到四种大奖之一。10 分钟按 20 抽算，初抽至少命中一次的概率为 1 − 0.92²⁰ ≈ 81%。实际生效还要看目标和补抽 | 记一局抽几次、出几张大奖。每局都出就加长冷却 |
| 其余 11 种牌的默认初抽概率合计 92%，命运之轮加减 25 个百分点饱食度 | `Rules/TarotRules.cs CardAt Fullness` | 没有依据 · 只能试玩 | 100 张初抽票中，四种大奖各占 2 张。其余各牌的分配理由未记录 | 记哪张牌让人想再抽、哪张没人在意 |
| 蹬墙的水平和向上速度是起跳力的 0.8 和 0.85 倍 | `Movement.cs JumpStrength` | 没有依据 · 只能试玩 | 没有记录 | 看能不能稳定蹬到对面 |
| 假身和冲刺加速各 3 秒 | `Rats/Trickster.cs Decoy Duration` | 没有依据 · 在范围内 | [Sprint Burst][冲刺爆发] 旧版 3 秒，10.1.0 起 2 秒。3 秒比平时多跑约 1.8 米 | 看假身散开时真鼠走没走出视线 |
| 格斗家爆发与挣脱各自冷却 45 秒 | `Rats/Fighter.cs CooldownNumber` | 没有依据 · 在范围内 | [Sprint Burst][冲刺爆发] 用完要疲劳 40、50、60 秒 | 记一局用几次、几次改变了结果 |
| 格斗家挣脱后有 0.5 秒免抓 | `Rules/Balance.cs ProtectionSeconds` | 没有依据 · 在范围内 | 等于原版[抓起 0.5 秒后才能放下][动作]。单厨局被 1.25 秒禁抓盖住 | 双厨局才看得出来 |
| 傀儡师脱身加速 2 秒、+35% | `Rules/Balance.cs PuppetBoostSeconds PuppetBoostPercent` | 没有依据 · 在范围内 | 2 秒等于现行 [Sprint Burst][冲刺爆发]。35% 跟欺诈师的默认一样，没有别的理由 | 和欺诈师一起核 |
| 落雷冷却 90 秒 | `Rats/Shaman.cs Cooldown` | 房主 | 保留 90 秒（#14634）。原版[每 30～200 秒随机尝试打雷][规则]只作对照 | 记震落后几秒又被抓 |
| 幽影静步速度是走路的一半 | `Rules/WispRules.cs QuietPace` | 参考 | 《黎明杀机》蹲走 1.13 米/秒，走路 2.26 米/秒，正好一半 | 走路 1.2 米/秒，静步 0.6 米/秒 |
| 爬墙 1.2 米/秒 | `Rules/Flight.cs ClimbStep` | 没有依据 · 在范围内 | 等于鼠的走路速度 | 量从墙根到柜顶几秒 |
| 翻牌画面 4 秒 | `Tarot.cs RevealSeconds` | 没有依据 · 在范围内 | 最长牌面中文 16 字、英文 37 字符，按[字幕][字幕中]上限不到 2 秒，另有翻牌动画 | 数模板字数再除 9 和 20 |
| 格斗家挣脱后，厨师对格斗家再次挣脱免疫 10 秒 | `Rules/Balance.cs EscapeImmunitySeconds` `Jobs.cs Escape TugFree` | 参考 | [《德州电锯杀人狂》][电锯]从眩晕结束算。这里从格斗家挣脱那刻算，禁抓结束后还剩 8.75 秒。普通拉扯的随机松手不受限制 | 打开原页查 10 second stun immunity |
| 滑翔每秒耗体 18%，平飞每秒下降 0.6 米，推力 +25%，冲刺再 +45%，蹬墙耗体 25% | `Rats/Glider.cs GlideCost GlideDescent GlideSpeed GlideSprint WallCost` | 没有依据 · 只能试玩 | 沿用早期默认值。房主后来要求改为翼装滑翔（#15232、#15237），没有逐个定数。见[平飞和俯冲](../design.md#飞鼠的滑翔与蹬墙) | 对照不冲刺和冲刺，分别记录续航和落点 |
| 飞鼠从平飞改为低头 45 度，半秒后速度约每秒 6 米。抬头先升约 0.35 米，再每秒下沉约 0.7 米。转弯侧向力最大为自重的 2.2 倍 | `Rules/GliderAero.cs Course MaxLift TurnLift SlowDrag` | 没有依据 · 只能试玩 | 房主要更像翼装，低头加速再快一点（#15232、#15237），没定数。按离线轨迹挑选参数。平飞时每秒前进 4.25 米、下降 0.6 米，合速度约每秒 4.29 米 | 从柜顶低头冲、改平、再拉起，看冲得够不够快，拉起来能不能接上 |
| 滑翔时第三人称视野最多 +10 度，第一人称 +6 度，侧倾最多 5 度，平滑时间常数 0.15 秒，最多 0.2 秒复原 | `Rules/GlideLens.cs ThirdPersonFov FirstPersonFov MaxTilt Smooth Release` | 没有依据 · 只能试玩 | 凭观感先填。原版第一人称冲刺也多 10 度，这里取得更小 | 俯冲时觉得快不快，连续转弯晕不晕 |
| 教皇、死神、天使、世界默认初抽各 2%，首死自救每次用本局天使概率 | `Rules/TarotRules.cs CardAt LastDraw` `Rules/TarotOdds.cs Default` | 房主 | 房主要求大奖稀有（#13278、#13305、#13306），没有单定 2%。[首死自救](../decisions.md#职业)沿用本局天使牌率，取代 #14055 的一次限制 | 1.0.0 只试一次。1.0.1 首抽立即可用，此后按本局抽牌冷却再试。分开记每次结果和一局自救总次数 |
| 教皇开门最多 5 秒 | `TarotCage.cs openTimer` | 原版 | 跟[原版开笼][动作]一样，门开 5 秒 | 查原版数据 |
| 离地超过 0.2 秒才可展翼 | `Rules/Flight.cs GroundGrace` | 原版 | 原版[离地约 0.2 秒内还能起跳][输入] | 查原版数据 |
| 真假碗起手时离圆心约 0.430 米 | `Rules/DecoyFormation.cs BowlRadius` | 推算 | 原版碗外径 0.21511815 米。相邻碗心隔 2 个碗径，半径为 0.21511815 ÷ sin(π/6) ≈ 0.430 米。1.0.0 七等分时约 0.496 米 | 核对相邻两碗之间留有 1 个碗宽 |

## 交互距离

1.0.0（`6050f304`）用 `RatStatus.Reach` 的 0.75 米判断多种动作，包括代抽和自动找鼠替身。1.0.1 按动作分开。[原版鼠第一人称探测][输入]的 0.3 米从鼠眼量到命中面。下表的身体距离、复核上限和额外余量都由模组决定。

| 动作 | 从哪量到哪 | 依据 | 怎么核对 |
| --- | --- | --- | --- |
| [代抽](../../src/RatLab.Advanced/Tarot.cs)和[套鼠替身](../../src/RatLab.Advanced/Puppet.cs) | 本机从鼠眼瞄准鼠身。房主复核指定目标，两个控制器包围盒中心的三维距离不能超过双方水平半径之和加 0.05 米 | `InteractionReach.cs AimedBody ContactDistance ContactGap` 按实际体型算。原版鼠半径各 0.10 米，中心距上限 0.25 米。间隙待试玩 | [改变任一鼠半径](../../tests/RatLab.Smoke/CardScenarios.cs)，分别试临界点和再远 1 毫米。另试准星只擦到抓取范围 |
| [傀儡师披物](../../src/RatLab.Advanced/Puppet.Prop.cs) | 第一人称从鼠眼沿视线做球形投射，距离和半径取原版 `MaxInteractDistance`、`InteractRadius`。房主本人在第三人称用原版脚边检测 | `Puppet.Prop.cs StillInReach PickupInSight ResolveProp` 沿用[原版拾取距离](../decisions.md#职业)，只复核按下时选中的物品 | 试挡在物品前的墙、并排两件物品和房主第三人称 |
| [通灵师归位或借尸](../../src/RatLab.Advanced/Projection.Target.cs) | 幽灵到本体或遗体，量两个控制器原点的三维距离，上限 0.75 米。优先回本体，再选最近的合格遗体 | `InteractionReach.cs BodySearch` 沿用 1.0.0，待试玩 | 试隔墙、等距和多个候选 |
| [叫醒、拆夹、治疗](../../src/RatLab.Advanced/TrapSnare.cs) | 房主复核两个控制器原点间距，取 0.75 米和施救者 `MaxInteractDistance + InteractRadius` 中较大者 | `InteractionReach.cs CanAssist AssistLimit` 沿用 1.0.0，待试玩 | 分开核对本机出现交互提示和房主接受读条的位置 |
| [鼠操作任务机关](../../src/RatLab.Advanced/ServiceGoals.cs) | 房主从鼠控制器原点量到各任务指定的交互点，上限 0.75 米 | `ServiceGoals.cs InReach RatTaskLimit` 沿用 1.0.0，待试玩 | 对照纸架近侧和桌烛的位置 |
| [厨师复位、抹药](../../src/RatLab.Advanced/TrapSnare.cs)或[关水、关酒破坏进度](../../src/RatLab.Advanced/ValveKick.cs) | 房主从厨师镜头量到夹口碰撞盒中心或阀门交互点，上限为 `MaxGrabDistance` 加 0.2 米 | `InteractionReach.cs ChefUseSlack` 在原版抓取距离上加 1.0.0 的复核余量，待试玩 | 比较静止与移动中起手，记录房主拒绝的位置 |
| 厨师破坏铃铛、电脑或抽纸架进度 | 房主从同步的镜头位置沿上报方向投射，最远取原版 `MaxGrabDistance` | `CounterKick.cs Aim` `KickAction.cs Receive` 复查最近命中的机关和遮挡，只认原目标 | 对准两件相邻机关，读条中转头或移开 |
| 猜碗房揭碗、抓鼠，或手动从机器厨师手里接鼠 | 房主从厨师镜头量到目标包围盒中心。上限为原版抓取距离加包围盒半对角线，再加 0.2 米 | `CloakGuard.cs InReach` 的 0.2 米给移动和插值，待试玩。`Sentry.Hold.cs CanTake` 在折返自动交接时跳过这次瞄准复核 | 比较静止、移动和中间有遮挡时能否接手 |
| [练习房电话](../../extensions/Practice/PhoneRelay.cs) | 鼠眼到便签上的字，上限 0.75 米 | `../../extensions/Practice/PhoneRelay.cs ClueDistance` 沿用 1.0.0，待试玩 | 靠近和离开时试切难度 |

## 厨师流派和通用工具

| 名称和数值 | 代码 | 依据类别 | 依据 | 怎么核对 |
| --- | --- | --- | --- | --- |
| 开局 3 只鼠及以内抱鼠不加速，6、8、12 只加 15%、25%、35%，中间逐只过渡 | `Rules/ChefCooldown.cs CarryPercent` | 没有依据 · 只能试玩 | 房主要求平滑（#12973、#13076），v56 已按人数匀开，每多一只最多加 5 个百分点。15%、25%、35% 是旧档位留下来的，当初没写原因 | 分开记抓住和送笼的用时。送笼路上几乎没人能救就调低 |
| 敲锅预警 0.5 秒 | `Chefs/EchoChef.cs Warning` | 没有依据 · 偏离 | 1.0、1.8、0.5 都用过，没写原因。《彩虹六号》Lion 同样先警告再扫移动的人，[Y11S3][Lion26] 是 1.4 秒。平均反应要 [0.231 秒][反应]，只剩约 0.27 秒停下 | 让鼠听到第一声就松手，看停不停得住。停不住就往 1.4 秒加 |
| 隐行者显形 1.5 秒 | `Chefs/Phantom.cs Exit` | 没有依据 · 偏离 | 参考的[幽灵][幽灵]显形共 3 秒，1.5 秒后才响钟。这里只有一半 | 问鼠听到铃后有没有来得及换路。来不及就加长 |
| 显形后短冲 1 秒，加速最高 +50% | `Rules/CloakRules.cs BurstSeconds BurstSpeed` | 没有依据 · 偏离 | 1 秒对得上[幽灵][幽灵]，幅度对不上。6.0 ÷ 4.6 = 1.30，按自己的速度算应是 +30% | 看是不是一显形就抓到 |
| 厨师基础冷却基准 30 秒。开局 7、10、13 只鼠时分别为 30、26、22 秒 | `Rules/Tuning.cs ChefCd` `Rules/ChefCooldown.cs Scale` | 没有依据 · 只能试玩 | 房主只调基准。其余按开局鼠数逐只换算并四舍五入，见[主技能与报点冷却](../design.md#主技能与报点冷却)。30 秒初值没有记录 | 记好了没用和想用没好各几次 |
| 追猎 20 秒 | `Chefs/Hunter.cs Time` | 没有依据 · 只能试玩 | v19 从 8 改到 20，没写原因。默认冷却最短 22 秒，连续使用时最多约 91% 的时间在追猎 | 看鼠有没有等到空档才救人 |
| 循迹加速 +25%，笼里有鼠再 +15% | `Chefs/Hunter.cs Speed` `Rules/HuntRules.cs Speed` | 没有依据 · 只能试玩 | 房主定了按笼里鼠数变强（#13037），没定幅度。15 写死 | 看甩掉追兵要拐几个弯 |
| 每只笼鼠加耗 15%，最多算 3 只，受伤再加 15% | `Chefs/Hunter.cs Pressure` `Rules/HuntRules.cs MaxTier InjuryPressure` | 没有依据 · 只能试玩 | 三只时加耗 45%。[试算](hunter-pressure.md)标明尚未实测 | 用[三只在笼的对照](party-design.md#三只在笼加耗会让人提前救援吗)比 15 和 0 |
| 脚印留 4 秒，笼里有 1、2、3 只时留 7、7.5、8 秒 | `Rules/HuntRules.cs TrackSeconds` | 没有依据 · 只能试玩 | 没有记录 | 看脚印断在哪里 |
| 分析脚印时，瞄准可选 2.6 米内的脚印，没瞄准时取 1.4 米内最近的可见脚印 | `Rules/TrailRules.cs AnalysisScore` `TrailView.cs AimSquared` | 没有依据 · 只能试玩 | 厨师脚下到脚印的三维距离，高差最多 0.12 米。准星投到脚印所在平面，偏离中心不超过 0.4 米算瞄准 | 两路脚印交错时，记录选错和隔墙误选的次数 |
| 起手已关至少两只，追猎冷却最多减 25%，尽量留 4 秒空档 | `Rules/HuntRules.cs CooldownReduction` | 没有依据 · 只能试玩 | 重算得 30→24、26→24、22→22 | 和追猎时长一起看 |
| 听声标记和追猎标记各 1.5 秒 | `Chefs/EchoChef.cs Marker` `Chefs/Hunter.cs Marker` | 没有依据 · 只能试玩 | 厨师这段时间走 4.8 米 | 问厨师看清是哪间房没有 |
| 首声监听结束后再留 6 秒给第二声。追加预警 0.4 秒、定身 1.2 秒、加冷却 5 秒 | `Chefs/EchoChef.cs Follow Cast Root ExtraCooldown` | 没有依据 · 只能试玩 | 听见就能追加。默认截止点从首声起算，0.5 + 2.5 + 6 = 9 秒。定身期间按走速估计厨师能走约 3.8 米 | 记定身后抓到几次。几乎必抓就缩短 |
| 机器厨师在场 15 秒，看 10 米远 | `Chefs/Warden.cs PatrolDuration` `Sentry.cs Range` | 房主定时长，视距待试玩 | 10 秒偏短，改为 15 秒（#14528、#14533）。冷却从派出算，不提前折返时占默认冷却的 15/30～15/22，约 50%～68% | 记派出一次发现几只鼠 |
| 折返、搬笼、快速下药都读条 0.8 秒 | `Chefs/Warden.cs RecallWindup` `CageMove.cs Duration` `PoisonGuard.cs Seconds` | 没有依据 · 只能试玩 | 三个不相干的动作用同一个数，只有折返能调。厨师停 0.8 秒让出 2.56 米。原版[下药 3 秒][动作] | 看读条途中有没有鼠跑掉 |
| 搬笼冷却 60 秒，厨师到笼子最多 2.5 米。新位距旧位须大于 2 米，距人和放逐回场点至少 1.8 米 | `Rules/Tuning.cs CageCd` `Rules/Balance.cs CageMoveReach` `CageMove.cs Distance TryMove` `Rules/CageMoveRules.cs ExileReturnClearance` | 没有依据 · 只能试玩 | 按厨师控制器原点和笼子原点量距离。新位避开在场的非幽灵玩家和仍生效的放逐回场点，间距待试玩 | 记搬走后救援多走几秒 |
| 隐行者完全显形后开始 8 秒冷却 | `Chefs/Phantom.cs CooldownTime OnStop` | 没有依据 · 只能试玩 | 没有记录 | 看厨师是不是一直隐身 |
| 决斗 10 秒、4 发，鼠每秒跑 3 米 | `Chefs/Gunslinger.cs Time Shots` `Rules/DuelState.cs RatSpeed` | 没有依据 · 只能试玩 | 鼠速是平时冲刺的 1.8 倍，从 3.8 降到 3，没写原因 | 记命中率，太悬殊就先调鼠速 |
| 决斗落败眩晕 1.5 秒 | `Chefs/Gunslinger.cs Stun` | 没有依据 · 只能试玩 | 用过 1.25、3、1.5。原版眩晕都在 5 秒以上，但眩的是鼠 | [对照卡](pressure-playtest.md#四局一组)比 3 和 1.5 |
| 决斗赢 2 发普通子弹，召枪冷却 90 秒 | `DuelSupply.cs RewardRounds` `Chefs/Gunslinger.cs RecallCooldown` | 没有依据 · 只能试玩 | 没有记录 | 看枪手是不是总有子弹 |
| 枪手瞄准半径取鼠身半径的 3 倍，原版体型下约 0.30 米 | `Rules/BeamRules.cs Bodies Radius` `ExileAim.cs BodyRadius` | 没有依据 · 只能试玩 | 用场上第一只带控制器的鼠换算身位。参照放逐者光圈，默认画两个身位，算上沾边共 3 个。房主没单独定数 | 记按几次拉进几次。随手一按都中就收窄，总差一点就放宽 |
| 锁定到入场 0.25 秒，命中后停留 0.3 秒 | `Rules/BeamRules.cs Seconds`、`Rules/DuelState.cs HitSeconds` | 没有依据 · 只能试玩 | 锁定期间冲刺的鼠能跑 0.42 米。命中后留场是为了让双方看清最后一枪 | 轮换主客，分别问鼠是否收到预警、双方是否看清命中。记入场前取消和回场太慢的次数 |
| 决斗弹判定半径 0.08 米 | `Rules/BeamRules.cs BulletRadius` | 没有依据 · 只能试玩 | 待试玩。房主只说「宽一点点」（#14636） | 和决斗 10 秒、4 发一起记命中率 |
| 枪手锁定时房主复核瞄准半径放宽 0.5 米 | `Rules/BeamRules.cs HostSlack` `DuelAim.cs Resolve` | 没有依据 · 只能试玩 | 只对原目标放宽横向半径，仍要无遮挡。冲刺的鼠 0.3 秒跑 0.5 米，0.3 秒是估的网络延迟，未实测 | 跨电脑记「套住了却没进场」的次数。常见就放宽 |
| 赢了决斗，剩余冷却减半 | `Chefs/Gunslinger.cs Won` | 没有依据 · 只能试玩 | 待试玩。[房主的决定](../decisions.md)里没有记录。比例和下面放逐失败的减半一样 | 看枪手能不能接着打第二场，鼠会不会连着被拉走 |
| 放逐者沿准星找 12 米内的落点，光圈上下各管 1.5 米 | `Rules/AimRules.cs SpotRange SpotReach` `ExileAim.cs Spot Pick` | 房主定射程，高差待试玩 | 射程见源码注释。圈心到鼠脚的高差容许桌上、桌下互相命中 | 对照桌面、洞口和隔墙后的鼠 |
| 放逐圈默认直径 2 个身位，空圈留 0.5 秒 | `Chefs/Exiler.cs Ring Stay` `Rules/AimRules.cs RingRadius Touches` | 房主 | #14658、#14659、#15963、#15971、#15974。原版鼠半径 0.10 米，圈半径 0.20 米，加上被选鼠半径，鼠心到圈心水平距离最多 0.30 米 | 核对擦边、当场命中和半秒内入圈 |
| 放逐每次失误扣 20 个百分点饱食度 | `Chefs/Exiler.cs Cost` `Rules/ExileState.cs Cost` | 没有依据 · 只能试玩 | 最多按三次结算，扣 60 个百分点，相当于 144 秒自然挨饿。方向挑战超时加计一次，跳缝只计实际碰撞 | 看回场的鼠是先救人还是先找吃的 |
| 记单前两组各展示 2 秒、末组 2.35 秒。跟按三组每步限时依次为 1.25、0.9、0.65 秒 | `Rules/OrdersRound.cs PreviewSeconds FinalPreviewSeconds Window` | 没有依据 · 只能试玩 | 最快一档是平均反应的 2.8 倍，四选一会更慢，没找到对应的数 | 记通关率，和绳关比 |
| 内鬼报点后 3 秒内能传送，标记至少 3 秒 | `Chefs/ShepherdRole.cs Swap` `ShepherdJump.cs MarkerSeconds` | 没有依据 · 只能试玩 | 标记取 3 秒、传送时限和本局循声者标记时长中的最大值。3 秒内普通鼠全速冲刺约 5 米 | 记落地后抓到几次 |
| 1.0.1 [内鬼报点](../design.md#主技能与报点冷却)独立基准 45 秒，可调 5～120 秒 | `Chefs/ShepherdRole.cs ReportCd` `Rules/ChefCooldown.cs Scale` | [试用方案](../decisions.md#职业) #17079、#17090，范围沿用通用基础冷却，待试玩 | 1.0.0 跟随厨师通用设置。1.0.1 开局 7～13 鼠每多一只缩短 2 秒（45 × 2/45），13 鼠起 33 秒。进食只补饱食度，不再缩短冷却 | 分开改通用和报点的基准，核对主客机显示、死亡和换人后的实际等待 |
| 1.0.1 报点后眼睛立即亮红，默认 3 秒 | `Chefs/ShepherdRole.cs Swap` `Rats/MoleRole.cs ReportEyes` | [房主](../decisions.md#职业) #17070 | 沿用传送时限，标记仍在时眼睛也可能已经熄灭 | 分开记报对手和报自己时，旁人能否发现内鬼 |
| 牧羊人空手朝标记跑时加速度 +25% | `Chefs/ShepherdRole.cs Boost` `ChefMovement.cs ReportBoost` | 待试玩 | 只在空手朝有效报点前进时生效 | 空手分 0% 和默认值两次试，再带物对照。记赶到报点的时间 |
| 1.0.1 内鬼至少有 50% 饱食度才能报点，发出就扣 50 个百分点 | `Shepherd.cs ReportCost` | [试用方案](../decisions.md#职业) #17090，待试玩 | 1.0.0 报点免费。1.0.1 报出多个目标或自己的位置也只扣一次，传送不额外扣费 | 对照门槛上下、一次报多只和只报自己。记录因饱食度不足错过的报点，核对落点受阻、重复回执不会改变费用 |
| 赌徒在起手位置亮圈 0.5 秒，水平半径 6 米，个人冷却 30 秒。1.0.1 放空或进入准备阶段前中断按本局冷却的 1/6 计 | `Chefs/Gambler.cs Range RingSeconds CooldownOption MissDivisor` `Rules/GambleRules.cs InRange` | [房主决定比例](../decisions.md#职业)，预警时长、半径和完整冷却待试玩 | 房主收圈时按起手位置与鼠当前的水平距离抽人。进准备阶段后用完整冷却。默认放空要等 5 秒，1.0.0 可立即重试 | 用 [B1a、B1b](../playtest.md#赌徒实物三碗)核对各档的等待时间，记录连续放空次数和鼠能否转过拐角 |
| 监听 2.5 秒 | `Chefs/EchoChef.cs Scan` | 没有依据 · 在范围内 | Lion 的扫描 [2019 年 2 秒][Lion19]，[Y10S4.2][Lion25] 起 3 秒 | 打开原页核对 |
| 机器厨师巡逻 1.6、追鼠 2.8 米/秒 | `Chefs/Warden.cs PatrolSpeed PatrolChase` | 没有依据 · 在范围内 | 巡逻是厨师走路的一半。追鼠比冲刺鼠快，比真人厨师慢 | 重算 1.6 ÷ 3.2 和 2.8 ÷ 3.2 |
| 守望者看机器厨师的轮廓，挡住和露出之间切换前要连续保持 0.15 秒 | `Rules/HudCueRules.cs WardenOutlineHold` | 没有依据 · 只能试玩 | 30 帧每秒时约 5 帧，够滤掉走过柱子和桌腿的一两帧 | 绕着柱子看机器厨师，轮廓闪不闪、出来得慢不慢 |
| 机器厨师看见就追，连续看见同一只鼠 0.6 秒且伸手够得到才可抓 | `Sentry.cs Seconds Tick` `Sentry.Hold.cs InReach` | 没有依据 · 在范围内 | 沿用原默认值。原版 AI [交互等待](stock-coverage.md#控制与合作模式)三档为 1.2、0.8、0.6 秒，等于最难一档。水平距离与手到鼠的高差各用原版机器厨师的交互距离 | 分别试探头马上缩回、持续看见但够不着、走到手边 |
| 放逐限时 30 秒 | `Chefs/Exiler.cs Time` | 没有依据 · 在范围内 | 默认跳缝最后一组最早在第 21.78 秒到达，约余 8 秒。时限调到最低 25 秒时约余 3 秒，未扣进场耗时 | 按 `RopeRound` 重算到达时刻 |
| 渐隐 1.5 秒，完全隐身时加速 30%，显形时最多减速 65% | `Chefs/Phantom.cs Enter Speed Slow` | 参考 | [幽灵][幽灵]渐隐 1.5 秒，隐身 6.0、平时 4.6、显形中最低 1.6 米/秒。6.0 ÷ 4.6 = 1.30，1 − 1.6 ÷ 4.6 = 65% | 打开原页重算 |
| 厨师基础冷却从 7 只鼠起，每多一只缩短基准的 2/45，13 只封顶 | `Rules/ChefCooldown.cs SmallRats LargeRats ScaleStep ScaleDenominator` | 房主定方向，比例按旧值推算 | 房主要平滑（#12973、#13076）。保留 7～13 鼠默认 30 到 22 秒，(30 − 22) ÷ 6 ÷ 30 = 2/45 | 默认 8、9、11、12 鼠应为 29、27、25、23 秒 |
| 笼里 3 只时追猎静音 | `Rules/HuntRules.cs Silent` | 房主 | #13037、#13040 | 查[房主的决定](../decisions.md) |
| 猜碗 6 秒，揭对后 2 秒抓鼠 | `Chefs/Gambler.cs Time` `Rules/GambleRules.cs ChaseSeconds` | 房主 | #13005、#13142、#13297 | 同上 |
| 放逐放空、鼠失误满三次或超时时，剩余冷却减半 | `Chefs/Exiler.cs HalveWait` `Exile.cs Finish` | 房主定闯关失败时的比例 | #13052。放空时从收圈算，闯关失败时从回场算。已经就绪就保持就绪 | 用还剩 12 秒和已就绪两种情况核对 |
| 鼠闯关失败时，回场点标记 3 秒 | `DuelHud.cs ExileReturned` | 没有依据 · 只能试玩 | 按房主发出回场消息的时刻计算。房主要求有提示（#13052），没定时长 | 轮换房主和客机，记录提示到达时还剩几秒 |
| 分析脚印时立即报一次，之后每隔 3 秒报一次，最多共 3 次，追猎结束即停 | `Rules/TrailRules.cs ReportCount TryReport` `Chefs/Hunter.cs Interval` | 推算 | 两排货架隔 2.40 米，鼠从静止走 2 秒到 2.30 米，3 秒到 3.51 米，刚好来得及[换一排][三秒]。3 次没写原因 | 重走两排货架 |
| 猜碗准备 5 秒 | `Rules/GambleRules.cs PrepareSeconds` | 推算 | 三段同步各等约 1.6 秒，3 × 1.6 = 4.8 | 重算 |
| 割开面粉袋喷 320 团白粉，直径 0.08 到 0.6 米，1.2 到 1.6 秒散完，自发光 0.1 | `FlourDust.cs Lumps Small Big Short Long Glow` | 没有依据 · 只能试玩 | 练习副本里量过，半秒时九成粉团在 1.3 米以内、最远 1.5 米，1.3 秒时平均沉了约 0.7 米。厨房和储藏室暗处都看得出是白的 | 问割袋的鼠眼前白一秒碍不碍事 |
| 跳缝共 15 组，碰绳 3 次出局 | `Rules/DodgeWave.cs Count Limit RopePace.Fast` `ExileCourse.cs Rope` | 推算 | 正式局用加速档。无失误时相邻两组到达间隔最短约 1.03 秒，比满跳滞空 0.79 秒长。脚底目标高度从 0.48 到 1.14 米分段抽取 | 重算到达时刻 |

## 房规、救援和提示

| 名称和数值 | 代码 | 依据类别 | 依据 | 怎么核对 |
| --- | --- | --- | --- | --- |
| 开发版任务描边，范围 3 米，外沿宽度参数 6.5、颜色 RGB (1, 0.92, 0.3)、遮挡系数 0.55 | `TaskOutlinePass.cs Attach` | 原版距离，样式待试玩 | 直接沿用原物品材质的相机到表面距离。原版细边宽度参数 3.4，白色物品很难分清任务状态。试用接近两倍宽的黄边，参照同机位的刀、预订牌、厕纸和蜡烛。隔墙系数从原版 0.226 提到试值，未改变可见范围。色彩和粗细同时提示，参考 [Xbox 103](https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/103) | 比较有任务和没任务的同一件物品，检查暗处、强光和隔墙亮度。若隔墙太容易找到，先回调遮挡系数 |
| 1.0.1 死亡幽灵想关回已全开的房门时，门扇与全开角度误差须小于 1° | `../RatLab.QoL/RoomDoor.cs Receive InDoorway InSwing TouchesClosedDoor` | 推算 · 待试玩 | 沿用[押送检查](../../tests/RatLab.RushTrio/Exercise.cs)的角度误差。趋近距离取厨师的 `MaxGrabDistance`，门宽是门轴到门框中心的横向距离的两倍。扇形外弧再算上厨师碰撞体的水平半径，避免关门把刚过门槛的厨师推走。贴住门板或把手时按实际碰撞体加上角色皮肤宽度和最小步长核对 | [对照](../../tests/RatLab.Smoke/DoorScenarios.cs)穿门、停在门外、沿墙走过和转身离开 |
| 职业说明停 11 秒 | `RoleIntro.cs _until` | 推算 | 初次整理时，最长一条英文 220 字符，按字幕上限[每秒 20 字符][字幕英]要 11 秒。最长的中文 88 字，按[每秒 9 字][字幕中]要 9.8 秒 | 说明变长就重算 |
| 决斗胜利或取消，回场后提示 1.25 秒 | `Rules/DuelState.cs ResultSeconds` | 推算 | 按同一条字幕上限，中文最长一句 11 个字要 1.22 秒，英文 25 个字符正好 1.25 秒。时长还管着回合锁，文案加长就不够读 | 每句不超过 11 个汉字或 25 个英文字符 |
| 搬笼没空位的提示停 2 秒 | `CageHint.cs NoticeSeconds` | 推算 | 初次整理时，英文 36 字符，按同一条上限要 1.8 秒，取整 | 说明变长就重算 |
| 送笼第 1、2、3 次起饿得快 2、4、6 倍 | `CageHunger.cs stay.Rate` | 没有依据 · 只能试玩 | 6 人起，满饱食分别撑 120、60、40 秒，再加原版 30 秒。开锁要 5 秒 | 记第三次被关的人有没有人去救 |
| 逆风开笼读条缩短 25%，缩短后至少 1 秒 | `../RatLab.QoL/Plugin.cs _rescue` `../RatLab.QoL/Rules/Rescue.cs Duration` | 没有依据 · 只能试玩 | 默认开。至少两只活鼠被关，占活鼠半数或更多，且仍有活鼠在外时，5 秒变 3.75 秒，厨师少走 4 米。原时长不超过 1 秒时不变 | 开关各一局比救出数 |
| 首次醒来后最多再夹 30 秒，按对 4 个方向自救 | `CaughtTrap.cs Duration Awakened` `BreakFree.cs Count` | 没有依据 · 只能试玩 | [《黎明杀机》捕兽夹][捕兽夹]每试一次 1.8 秒，最多 6 次。规则不同，只能看量级 | 记自救用几秒、等到队友几次 |
| 开笼、拆夹和治疗在读条 40% 处出判定 | `Rules/TimingWindow.cs Trigger Fits` | 没有依据 · 只能试玩 | 剩余读条必须够走完绿区。开笼绿区结束于提示后 1.15 秒，按 1.15 ÷ 0.6 算，读条需超过约 1.92 秒 | 看玩家是不是一直盯着读条 |
| 任务锁以 7 鼠 30 秒为基准，单厨 31 鼠时 42 秒 | `Settings/HostOptions.cs GoalLockSeconds` `Rules/GoalLockRules.cs BaseSeconds MaxSeconds` | 没有依据 · 只能试玩 | 默认开启，只留开关（#15436）。60 秒是公式中的上限。单厨房间最多 31 只鼠，按现行基准达不到这个上限 | 看锁定时鼠去救人还是干等 |
| 厨师就绪后最多选 8 秒，从生成备选算起总计最多 20 秒 | `ChefChoice.cs Window Opening` | 没有依据 · 只能试玩 | 取两个截止时刻中较早者。若第 15 秒才就绪，就只剩 5 秒。两个时长的选取理由未记录 | 记几次没选就用了抽到的那个 |
| 房间默认 16 人，最多 32 人 | `../RatLab.QoL/Rules/Teams.cs DefaultSeats MaxSeats` | 没有依据 · 只能试玩 | [手册](../design.md#怎么分队)写明没有满员实测 | 看满员时的帧率和掉线 |
| 每按两下拉扯一次，至少隔 0.2 秒，一次约 0.38 米 | `Rules/Struggle.cs NeedsPull` `Rules/RushPull.cs Interval Distance` | 没有依据 · 只能试玩 | [旧记录](references.md#玩法参考)写明是试验值。0.475 × 0.8 = 0.38 | 看厨师会不会被拉离路线 |
| 1.0.1 联机职业局普通拉扯每完成一组有 0.1% 机会松手 | `Rules/EscapeLuck.cs HandTickets Hand` `Jobs.cs TugFree` | 房主 | [普通挣扎](../design.md#被抱时怎么挣扎)每两次有效按键完成一组，松手机会为 1/1000。不会触发眩晕或免抓 | 分开检查普通拉扯和格斗家有效的挣脱进度 |
| 1.0.1 联机职业局笼内按住交互键每满 5 秒尝试一次钻缝，单次概率 0.05% | `CageSlip.cs Seconds` `Rules/EscapeLuck.cs CageTickets Cage` | 房主 | [连续尝试](../design.md#笼内怎么钻缝)单次机会为 1/2000。连试 12 次至少中一次的概率为 1 − (1 − 1/2000)¹² ≈ 0.60% | 先试连续长按，再试中途松手、开门和操作数独，核对判定次数 |
| 扩展任务同一处 3 秒内只报一次，地点文字至少隔 4 秒。抽纸每次计数都报位置，不弹文字 | `ServiceAlerts.cs QuietUntil _nextNotice` | 没有依据 · 只能试玩 | 割袋和烧厕纸团按具体地点区分，同一动作换位置可以再报。间隔待试玩 | 问厨师漏看了几次 |
| 随机任务点开启、有可用扩建炉位且未固定设备时，微波炉搬与不搬各一半 | `Rules/Seating.cs moveOven` | 没有依据 · 只能试玩 | 符合搬动条件才二选一。没有记录为什么取一半 | 记玩家白跑储藏室几次 |
| 三种酒瓶推倒时间为 1、1.25、1.5 倍 | `BottleWeight.cs Grade Duration` | 没有依据 · 只能试玩 | 困难原版 20 秒，最重 30 秒 | 看厨师赶来打断几次 |
| 开笼绿区 0.3 秒，拆夹和治疗绿区 0.4 秒 | `Rules/TimingWindow.cs CageOpen CageClose healing` | 没有依据 · 在范围内 | [《黎明杀机》][检定]修机 1.1 秒 × 13% = 0.14，治疗 1.2 秒 × 15% = 0.18。这里宽一倍多 | 记第一次玩的人命中几次 |
| 判定前最多提前 0.35 秒响一声 | `Rules/TimingWindow.cs WarningLead` | 没有依据 · 在范围内 | 房主只定要先响（#13333）。0.35 秒是平均反应的 1.5 倍。按最早提示算，开笼到绿区还有 1.20 秒，治疗还有 1.15 秒 | 重算 0.35 ÷ 0.231 |
| 满 3 只鼠才有牧羊人 | `Chefs/ShepherdRole.cs MinRats` `Rules/JobDraw.cs ChefPool` | 没有依据 · 在范围内 | 2 只鼠策反一只，就只剩一只对手 | 用 2、3 只鼠核对选项 |
| 自己治伤 8 秒，队友治伤 4 秒，拆夹 4 秒 | `TrapSnare.cs SelfSeconds TreatSeconds HelpSeconds` | 房主 | 当时的记录写「玩家指定」，没有消息编号 | 请房主补一个编号 |
| 药夹默认 45 秒毒发，进挑战房停表。可调 20～90 秒，每档 5 秒 | `Rules/TrapPoison.cs DefaultSeconds Range Hold` | 房主 | [房主的决定](../decisions.md#时机判定治疗和鼠夹)明确 45 秒（#14640、#14648、#14653）。可调范围和步长待试玩 | 记中毒的鼠等到队友几次、死了几次 |
| 给鼠夹抹药 3 秒，快速下药时 0.8 秒 | `TrapCoat.cs Seconds VanillaSeconds` `PoisonGuard.cs Seconds` | 原版 | 和给食物下药用同一个读条。原版 3 秒，[快速下药](../design.md#快速下药)开启时 0.8 秒 | 对照 `PoisonGuard.cs Seconds` |
| 开局给厨师至多 3 个流派选，只有一种时直接选定 | `Rules/ChefOffer.cs Draw Count` | 房主 | 保留三选一（#12973、#12978） | 查[房主的决定](../decisions.md) |
| 任务锁每增减一只鼠，时长增减基准的 1/60，半秒向上取整 | `Rules/GoalLockRules.cs ScaleSeconds steps` | 推算 | 7 到 15 只共加 4 秒，4 ÷ 8 ÷ 30 = 1/60。1、8、15 只鼠分别是 27、31、34 秒 | 重算 |
| 关掉「全员职业」后，技能鼠名额按开局鼠数的 40% 四舍五入，有鼠时至少 1 个 | `Rules/JobDraw.cs SlotPercent AutoSlots` | 没有依据 · 只能试玩 | 7 只鼠有 3 个名额，三组都可抽时各出一只。可用职业不足时按职业数发，例如 31 鼠有 12 个名额，默认 11 职最多发 11 个 | 比较名额预估和实际抽到的技能鼠数 |
| 1.0.1 割面粉袋 2、3、4 袋，烧厕纸团 4、5、6 团，回头点灯 3、4、5 支 | `Rules/TaskAmounts.cs Sacks MoreNapkins MoreCandles` | 房主定割袋方向，增量待试玩 | 1.0.0 按 #16026 增量，四袋齐时割 3、4、4 袋。1.0.1 按[房主决定](../decisions.md#地图和任务)回到[原版单厕目标][规则]，以可用袋数为限。推荐难度按总人数 1～3、4～5、6 人起分档，手调取实际难度。点灯仍加 1，烧纸仍加 2 | 分难度记录找到工具、最后一袋和跨桌点回的耗时。实物不足时核对任务书的分母 |
| 面粉袋周围 1.5 米内的活鼠变白，最多持续 15 秒 | `FlourDust.cs Radius Seconds Burst` | 实测范围，时长待试玩 | 按袋子碰撞盒中心到鼠身中心的三维距离判定。练习副本中粉团最远飞到 1.5 米。再沾到粉会重新计时 | 分别试洗掉、自然消退和连续割两袋 |
| 任务补纸单次最多需要 10 团 | `Rules/PaperSupply.cs Target` | 推算 | 困难烧厕纸团最多 6 团，加原版单厕 4 团。双厕单独按 8 团的剩余缺额检查 | 同局先烧纸再堵厕，换顺序再试。叼走的纸仍算存量 |
| 抽纸 20 张，各档难度一样 | `Rules/PaperTaskRules.cs Pulls` | 房主 | 见[房主的决定](../decisions.md#地图和任务)（#15362） | 看多数局几分钟抽满 |
| 本机每只鼠两次抽纸至少隔 0.5 秒 | `Rules/PaperTaskRules.cs Interval` | 原版 | 参考[原版服务铃][规则]的 0.5 秒间隔，抽纸按每只鼠独立计时 | 同一只鼠连按，再让两只鼠同时按 |
| 房主复核抽纸时允许请求早到 0.1 秒 | `Rules/PaperTaskRules.cs Early` `PaperTask.cs Receive` | 没有依据 · 只能试玩 | 两次到达的间隔至少为 0.5 − 0.1 = 0.4 秒，给网络波动留余量。本机间隔不变 | 两台电脑上连按，看有没有白按的 |
| 飘纸画面持续 0.9 秒 | `PaperSheet.cs Seconds` | 没有依据 · 只能试玩 | 练习房看过四帧，落到桶上方前收走。可拾取的纸团另计 | 看会不会挡视线 |
| 纸架额外掉出的纸团同时最多 4 团 | `Rules/PaperSupply.cs DispenserLimit` | 没有依据 · 只能试玩 | 需要限制多人连抽时同时留在场上的物件数。4 团暂定，原有纸团和任务补给另计 | 两只鼠轮流抽、叼走和消耗，记录满额时还有没有鼠找不到纸 |
| 双厕每边堵 4 件 | `Rules/TaskProgress.cs PerToilet` | 原版 | 原版困难档[堵一间要 4 件][规则] | 查原版数据 |
| 厨师破坏铃铛、电脑、抽纸架的进度需按住 1 秒。每项任务首次扣当前进度的 1/2，之后每次比例减半 | `KickAction.cs Duration` `Rules/TaskKickRules.cs Amount Loss` | [递减见 #15720](task-kick.md#每次回退多少)，读条待试玩 | 关水、关酒也按次数递减。计件任务向下取整，19 张纸连扣两次，先扣 9 张再扣 2 张 | 对照[破坏进度](../design.md#破坏进度)，另试扣不到 1 张时是否保留次数 |

## 地图

| 名称和数值 | 代码 | 依据类别 | 依据 | 怎么核对 |
| --- | --- | --- | --- | --- |
| 血月变暗前灯光每秒闪 1.5 次 | `NativeStormCycle.cs ApplyWarningWave` | 没有依据 · 在范围内 | [网页无障碍标准][闪烁]要求每秒不超过 3 次。这只管预警灯，整个画面没评估过 | 玩家说晃眼就再放慢 |
| 血月每个 50 秒时段的第 12～34 秒之间变暗一次，提前 1.5 秒预警，暗 10～18 秒 | `StormClock.cs Slot Earliest Latest Warning ShortestDark LongestDark` `NativeStormCycle.cs TriggerTransitionCue` | 没有依据 · 只能试玩 | 变暗、恢复时都有雷电提示（#16039）。两次暗场之间亮 10～62 秒，平均暗 14 秒，占 28%。关闭雷电时用短暂压暗提示 | 看鼠是否等天黑才动，厨师是否只能干等，间隔猜不猜得到 |
| 血月暗场压暗 0.25 档，月光是原版那盏的 58 倍，另加 12 盏补光 | `NativeStormCycle.cs DarkExposure MoonStrength BloodMoonLightSpecs` | 实测 | 练习房 12 个固定机位，画面平均亮度（0～255）。房主要求打雷后哪间屋子都不比开灯时亮，逐个机位比。普通主题开灯 25.6，打雷后 15.6，节日主题 26.2 和 16.1，十二个机位都没超过开灯时。最接近的是大厅，鼠视角开灯 9.6，打雷后 8.9，也是最暗的一处。正对窗户的机位不受此限 | 问玩家暗的时候认不认得路，红得刺不刺眼 |
| 血月、沉船和镜厅的月光阴影画到 45 米，分 4 级 | `NativeMoonlight.cs ShadowDistance ShadowCascades` | 实测 | 再近的话，餐厅另一头的月光会穿过屋顶。练习房里每帧多花约 0.3 毫秒，分 2 级不更快 | 低配电脑上看变暗时掉不掉帧 |
| 联机餐厅改图限 2～16 人 | `RoomsPlugin.cs IneligibleReason` | 没有依据 · 只能试玩 | [手册](../design.md#怎么分队)写明，有意限制。为什么是 16 没写 | 满 16 人时看出生点和帧率 |
| 等所有人建好图 15 秒 | `RoomSync.cs BuildTimeout` | 没有依据 · 只能试玩 | 没有低配电脑的加载记录 | 记最慢的一台用几秒 |
| 旧版拼房每格 3.6 米，墙高 2.9 米 | `../Practice/RoomPlan.cs Step WallHeight` | 没有依据 · 只能试玩 | 墙比厨师高 0.54 米。格距没有记录 | 量厨师和鼠过一格各几秒 |
| 旧版拼房门宽 1.8 米，鼠洞 0.65 × 0.42 米 | `../Practice/RoomPlan.cs DoorWidth HoleWidth HoleHeight` | 没有依据 · 只能试玩 | 门是原版 1.20 的 1.5 倍，洞是原版 0.235 的 2.8 倍 | 看门口守不守得住 |
| 旧版重组图鼠洞宽 0.34 米 | `NativeRemix.cs HoleWidth` | 没有依据 · 只能试玩 | 约是原版 0.235 的 1.4 倍，没写原因 | 看鼠冲刺时会不会卡在洞边 |
| 旧版随机拼房，跨房隔墙初抽时 43% 开门、13% 开洞 | `../Practice/RoomPlan.cs roll` | 没有依据 · 只能试玩 | 0～99 中，0～42 开门，43～55 开洞。生成后还要筛选布局，保留的图不一定符合这个比例 | 数抽出来的图有几条路 |
| 沉船餐厅开局水边 z = 2、北墙水深 0.35 米，沉到底 z = −2.8、0.74 米，倾角 3 度到 3.7 度 | `NativeFloodedBistro.cs StartShore StartDepth EndShore EndDepth` | 推算 | 壁炉处水深 0.17 米，低于木柴 0.231 米，火不会泡在水里。水深和倾角没有依据，只能试玩 | 重跑沉船检查，再问几个人晕不晕 |
| 沉船按扣星数分段涨水，全部涨完累计需 20 秒。四星局前三颗星各约 6.7 秒 | `NativeFloodedBistro.cs Target SinkSeconds` | 没有依据 · 只能试玩 | 目标进度为已扣星数 ÷（初始星数 − 1），最高到 100%。不扣星就不涨，四星局扣完第三颗后，水位才会升到终点。20 秒的选择没有记录 | 分开记完成任务的时刻和水位停止上涨的时刻 |
| 沉船水下滤色最深到 (0.70, 1, 1)，变形强度 0.1，横向周期 6 秒，纵向约 8.6 秒，淡入淡出最多 0.2 秒 | `NativeFloodUnder.cs Tint Bend SwayPeriod Fade Tick` | 没有依据 · 只能试玩 | 随镜头入水深度渐变。纵向频率是横向的 0.7 倍，周期为 6 ÷ 0.7 秒。旧版的像素位移测量不适用于当前强度 | 以相同分辨率重拍准星和画面边缘，记录深水停留一分钟是否晕 |
| 沉船餐厅水面折射率 1.1、厚 1.2 米，波纹强度 1.2，水底染色 (0.4, 1, 1)，水色不透明度 0.05 到 0.10，自发光 1.4 | `NativeFloodSurface.cs Index Thick Ripple Stain shallow deep WaterGlow` | 没有依据 · 只能试玩 | 真水是 1.33，调低后斜看 45 度时水底偏约 10 厘米，这是算的，没实际抓过。站着的厨师看月光里的鼠，和地板的亮度差没水时是 31%，这一档 17%，最早盖得浓的水 10%。暗处的鼠没水时也只差 1～2 级亮度（满分 255），有没有水都难认 | 厨师在深水区抓一只不动的鼠，看抓不抓偏，再和干地比找到它的用时 |
| 打烊搬家坡高 0.99、宽 1.16 米 | `NativeClosingTime.cs RampHeight RampWidth` | 没有依据 · 在范围内 | 低于原版 2 米摔晕高度。坡约 20°，跟失重厅的 19° 接近 | 厨师抱鼠走一遍 |
| 没画完的餐厅两半隔 18～32 秒对调，平均 25 秒，提前 2 秒预告 | `NativeUnfinishedDiner.cs MinHalf MaxHalf Warning` | 没有依据 · 只能试玩 | 18 秒厨师能走 58 米，鼠冲刺 30 米。32 秒厨师能走 102 米，鼠冲刺 54 米 | 看鼠是否只待在白的那半，厨师是否觉得被牵着走 |
| 没画完的餐厅阶梯凳 0.60、1.20、1.78 米，瞭望椅座面 1.80 米 | `NativeUnfinishedDiner.cs Stretch` | 推算 | 每级不超过[走跳复核](../slot-review.md#15-与-16-号点的走跳)实跳过的 0.706 米，最高处低于[摔晕高度 2 米][规则]。两个主题自检量过高度，没实跳 | 老鼠连跳三级，再从桌面上椅子 |
| 没画完的餐厅白模底色 (0.74, 0.74, 0.72)，暗处垫光 0.06 | `NativeUnfinishedDiner.cs Clay ClayLift` | 没有依据 · 只能试玩 | 练习副本截图里，灯照不到的白模地板亮度从约 15/255 垫到约 90/255，地板缝和家具轮廓还看得清。垫光 0.10 时约 130/255，更白更平，老鼠也更显眼 | 房主看两档截图挑 |
| 没画完的餐厅里，家具零件包围盒底边高于 1.9 米时不变白 | `NativeUnfinishedDiner.cs ShelfY` | 推算 | 把吧台顶上的高架留成实的。1.9 米是筛选零件用的高度，站上去能到多高还要看座面或桌面 | 重跑自检，核对高架、阶梯凳和瞭望椅 |
| 失重厅坡顶 1.00 米，浮桌 1.48 米，浮箱 1.35 米，北窗三台依次为 1.73、1.90、1.83 米 | `NativeGravityAnomaly.cs RampHeight Float1TopY Float2TopY SkyDecks` | 推算 | 浮箱从 1.10 米垫高到 1.35 米，跳到北窗第一台只需上升 0.38 米，原来要升 0.63 米。全程最大上升是坡顶到浮桌的 0.48 米，最高台低于[摔晕高度 2 米][规则]。v50 通过的 73 项单人检查只覆盖旧路线 | 普通和节日主题各试五连跳、向南落地与厨师拦截 |
| 头顶净空失重厅 2.90，旧版拼房门高 2.55 米 | `NativeGravityAnomaly.cs MinHeadroomY` `../Practice/RoomPlan.cs DoorHeight` | 推算 | 都高过厨师的 2.36 米。两处留的余量不一样，没写原因 | 重算 |
| 镜厅上层五盏冷灯，强度是办公室点光的 2.5 倍。四盏照 8.5 米，吧台那盏照 3.2 米 | `NativeMirrorHall.cs CoolLightPositions CoolStrength CoolRange BarRange` | 没有依据 · 只能试玩 | 四盏冷灯与楼下三盏暖灯的照明范围相同。吧台灯单独缩短范围，避免照亮下方鼠道。强度在练习副本里试过 1 倍和 2.5 倍，1 倍时看不清地板上的鼠 | 抬头找一只躲在吧台后的鼠，看要不要费劲 |
| 沉船餐厅和镜厅的月光分别是原版的 16 倍和 60 倍 | `NativeFloodLight.cs MoonStrength` `NativeMirrorHall.cs MoonStrength` | 没有依据 · 只能试玩 | 练习副本里同一机位拍照比过。平均亮度（满分 255）大厅机位是原版 12、沉船 15、镜厅 20，往北窗看是 26、35、48，沉船北窗前贴近水面的机位是 45 | 房主看对比图，再问站在窗前的人刺不刺眼 |
| 沉船餐厅里，空嘴鼠涉水速度超过每秒 1.44 米时有水声，头也没入水中时只出声不溅水 | `NativeFloodSplash.cs Running Wading RatStep ChefStep` | 推算 | 取原版走速 1.20 和冲刺 1.68 米/秒的平均值。叼物时门槛跟随原版推力倍率。厨师按步态判定，站立走有水花，蹲走没有 | 对照空嘴、叼物、完全没入水下和脚步静音 |
| 溅水时每步鼠 16 滴、厨师 40 滴，鼠的水声音量乘 2 | `NativeFloodSplash.cs RatDrops ChefDrops RatVolume` | 没有依据 · 只能试玩 | 鼠的湿脚步在 5 米外只比底噪高 8 分贝 | 厨师隔 5 米和 10 米听一遍，看能不能判断方向 |
| 旧版拼房守住一扇门不能同时断掉铃、水槽、笼子中的两处 | `../Practice/RoomPlan.cs lost` | 推算 | 逐扇拿掉门重走一遍 | 仅作旧版对照 |
| 后廊门宽 1.32 米 | `NativeEastLoop.cs Width` | 实测 | 抱鼠直走时鼠心偏右 0.54 米，加鼠身 0.10，半宽要 0.64。原版 1.20 不够 | 厨师抱鼠直走穿门 |
| 桌间隔断的墙身长 3.50 米、高 2.88 米，另有封顶木板，只留一个鼠洞 | `NativeDiningScreen.cs Add` | 实测 | 双端跑过，鼠能穿，厨师要绕 | 重跑 RoomsPair |
| 扩建房每间 3 个铃位 | `NativeAnnex.cs Slots` | 实测 | 备货间和值班室的点都[实际跳上去按响过](../slot-review.md#早期两种房间的测量) | 重跑 AnnexJump |
| 北廊、南门和重组图门宽 1.20 米 | `NativeNorth.cs OfficeWidth FrontWidth` `NativeSouth.cs Width` `NativeRemix.cs DoorWidth` | 原版 | 等于原版木门净宽。北廊前门做成 1.18 | 量原版门套 |
| 随机大改从 6 个手选项中抽，「每晚都不一样」再从 10 种摆法中抽 | `NativeShortcutRoute.cs ManualMaps FurnitureCodes` | 房主 | 按选项等概率抽，避免 7 号因摆法多而更常出现。无上次重排记录时每项 1/6，抽到 7 号并选中某一种指定摆法的概率为 1/60。以后排除上次重排所属的选项 | 对照[抽签与排重规则](../protocol.md#消息与编号)检查 7 号连选和随机大改 |

## 引用核对

以下是 2026-12-31 查阅时的记录。游戏更新后，原网页上的数值可能已变。

| 网页 | 原文里的数 | 对得上吗 |
| --- | --- | --- |
| [幽灵][幽灵]、[移动速度][移速] | 隐身 6 m/s，平时 4.6，显形最低 1.6。渐隐 1.5 秒，显形 3 秒。短冲一处写 1 秒，另一处写 1.1 秒。100% 指 4.0 m/s | 隐身三项对得上。短冲幅度和显形时长对不上 |
| [Sprint Burst][冲刺爆发] | +50%，10.1.0 从 3 秒减到 2 秒，疲劳 60/50/40 秒 | 仓库没引用过，这次补的参照 |
| [技能检定][检定] | 修机 1.1 秒、成功区 13%。治疗 1.2 秒、15% | 同上。提示音提前多久，页面没写 |
| [捕兽夹][捕兽夹] | 每试一次 1.8 秒，16.67%，最多 6 次 | 同上 |
| [《德州电锯杀人狂》2023-09-26 补丁][电锯] | 眩晕结束后免疫 10 秒 | 数对，起算点不同 |
| Lion [Y4S1.3][Lion19]、[Y10S4.2][Lion25]、[Y11S3][Lion26] | 警告 3 → 1.5 → 1.4 秒，扫描 4 → 2 → 3 秒 | 监听接近，预警短很多 |
| [Jackal Y10S2][Jackal] | 每次扫描从 2～5 个点减到 1 个 | [track-design](track-design.md) 引得对 |
| [反应时间，Woods 等 2015][反应] | 1,469 人平均 231 毫秒，扣掉设备延迟 213 | 看到信号就按键的简单反应，局中会更慢 |
| 网飞字幕指南[中文][字幕中]、[英文][字幕英] | 成人节目每秒 9 字、20 字符 | 看视频的上限，边玩边看会更慢 |
| [WCAG 2.1 的 2.3.1][闪烁] | 一秒内不超过 3 次闪烁，或低于亮度和面积门槛 | 血月预警灯按 1.5 Hz 脉动。没有测量整幅画面中的闪烁、亮度和面积，不能据此判断是否符合标准 |

**没核成的。** [chef-study](chef-study.md) 引的《黎明杀机》2021 年 3 月开发者说明打不开，它给的官方角色页上一个数字也没有，所以改用官方维基。《SCP 秘密实验室》官方维基和《守望先锋》的爱好者维基拒绝访问，这两款没有可引用的数。

[三秒]: track-design.md#餐厅里三秒能走多远
[规则]: ../../guide/data/goals.json
[动作]: ../../guide/data/actions.json
[输入]: ../../guide/data/inputs.json
[幽灵]: https://deadbydaylight.wiki.gg/wiki/Philip_Ojomo
[移速]: https://deadbydaylight.wiki.gg/wiki/Movement_Speed
[冲刺爆发]: https://deadbydaylight.wiki.gg/wiki/Sprint_Burst
[检定]: https://deadbydaylight.wiki.gg/wiki/Skill_Checks
[捕兽夹]: https://deadbydaylight.wiki.gg/wiki/Evan_MacMillan
[电锯]: https://www.txchainsawgame.com/hub/patch-notes-sept-26
[Lion19]: https://www.ubisoft.com/en-us/game/rainbow-six/siege/news-updates/2cjUMC0cRyQTI0Huqt35xH/y4s13-designers-notes
[Lion25]: https://www.ubisoft.com/en-us/game/rainbow-six/siege/news-updates/3HSeMj81P0CL3m0N8FS5tK/y10s42-patch-notes
[Lion26]: https://www.ubisoft.com/en-us/game/rainbow-six/siege/news-updates/PONCuRt8LaCr3O31NkBQb/y11s3-designers-notes
[Jackal]: https://www.ubisoft.com/en-us/game/rainbow-six/siege/news-updates/8dJbwMqIt5Y8lZgwJRjWZ/y10s2-designers-notes
[反应]: https://www.frontiersin.org/articles/10.3389/fnhum.2015.00131/full
[字幕中]: https://partnerhelp.netflixstudios.com/hc/en-us/articles/215986007-Chinese-Simplified-Timed-Text-Style-Guide
[字幕英]: https://partnerhelp.netflixstudios.com/hc/en-us/articles/217350977-English-USA-Timed-Text-Style-Guide
[闪烁]: https://www.w3.org/WAI/WCAG21/Understanding/three-flashes-or-below-threshold.html
