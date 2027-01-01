# 数值从哪来

2026-12-31 首次整理，对应源码 `98f5904`（v56 冻结版）。下表行数和数字盘点保留初次统计，后续变动补在各节。现行数值以[游戏手册](../design.md)和源码为准，这份只答一个问题，为什么是这个数。

**改数值时同一次提交里改这里。** 新增或改动玩家能感觉到的数，就加一行或改一行。找不到依据就写「没有依据」，再写试玩看什么、往哪边调。把数字复述一遍不算依据。[能力预算](../roles.md)是模型估分，也不算。

**还没有真人对局数据。** 「实测」只指在隔离副本里用脚本或单人跑过，说明走得通，说明不了好不好玩。

| 类别 | 行数 | 意思 |
| --- | ---: | --- |
| 没有依据 · 在范围内 | 19 | 仓库里没写理由。这次找到了说得通的参照，现值在参照范围里 |
| 没有依据 · 偏离 | 3 | 找到了参照或房主的要求，现值对不上 |
| 没有依据 · 只能试玩 | 65 | 没有能套的参照 |
| 推算 | 16 | 有算式，这次重算过 |
| 原版 | 5 | 等于原版的数 |
| 参考 | 3 | 等于另一款游戏的数，这次打开原页核过 |
| 房主 | 11 | 房主定的，附消息编号。治伤那行没查到编号 |
| 实测 | 4 | 在隔离副本里量过或跑过 |
| 合计 | 126 | 一组变体算一行 |

**没列的。** 五个源码目录共 13,110 个数字，5,222 个是 0、1、2、0.5。余下 7,888 个里，地图坐标 4,238 个，美术、网格和声音 1,302 个，界面排版 1,197 个，协议编号 58 个，练习房专用 25 个，玩家分不出快慢强弱，不列。剩 1,068 个看过一遍，玩家能感觉到的列在下面，其余是数组大小、下标和容差。`Tuning.cs` 的 67 个参数用脚本核过，一个没漏。别的文件靠人看，可能还有漏的，发现了就补一行。只在单人练习里用的数也不列，包括接酒、双水槽、门留缝三个旧试验任务。

**代码列怎么读。** 只写符号的都在 [Tuning.cs](../../src/RatLab.Advanced/Rules/Tuning.cs)，带 `Tenths` 的单位是十分之一。带文件名的，职业和房规从 [src/RatLab.Advanced](../../src/RatLab.Advanced) 算起，地图在 [extensions/RatLab.Rooms](../../extensions/RatLab.Rooms)。

**常用的原版量。** 厨师走路约 3.20 米/秒，鼠走路约 1.2、冲刺约 1.68，见[三秒能走多远][三秒]，是按原版参数估的。轻跳 0.49 米，满跳 1.16 米、滞空 0.79 秒，见 [DodgeWave.cs](../../src/RatLab.Advanced/Rules/DodgeWave.cs) 注释里的实测。6 人起满饱食撑 240 秒，每秒约掉 0.42%，见[原版规则][规则]。

## 互相矛盾的

- **追猎默认顶在滑杆尽头。** 默认 20 秒，上限也是 20 秒。13 只鼠起冷却 22 秒，只空出 2 秒，而 `CooldownReduction` 的注释想留 4 秒。
- **显形短冲读错了百分比。** 《黎明杀机》的 150% 以求生者 4.0 米/秒为 100%。幽灵冲到 6.0，只比自己平时的 4.6 快 30%，这里给了 50%。
- **写死的数不跟设置走。** 循迹加速设成 25%，笼里有鼠时实际是 40%，多出的 15% 没有滑杆。傀儡师脱身 +35% 不随欺诈师的滑杆变。内鬼标记至少 3 秒，传送时限调短也不变。
- **0.5 秒免抓在单厨局不起作用。** 同一刻开始的 1.25 秒禁抓把它盖住了。
- **盗梦镜厅的桌子不对称。** 注释写「对称十字」，东西各 2.68 米，南北是 3.50 和 3.10 米。
- **旧调研里的过期数。** [game-design](game-design.md) 的 1.8 秒预警，现在是 0.5。[duel](duel.md) 的 1.25 秒眩晕，现在是 1.5。[chef-study](chef-study.md) 和 [party-design](party-design.md) 的 10 次挣脱，现在是 8。[references](references.md) 的 2 秒短冲，现在是 3。

## 老鼠职业

| 名称和数值 | 代码 | 依据类别 | 依据 | 怎么核对 |
| --- | --- | --- | --- | --- |
| 欺诈师冷却 30 秒 | `TricksterCd` | 没有依据 · 只能试玩 | v9 起就是 30，提交没写原因。假身只在场 3 秒，占一成时间 | 记厨师追错假身几次。骗不到就缩短，次次骗到就加长 |
| 最多 6 只假身，离真鼠圆心 0.30 米 | `Rules/DecoyFormation.cs Count` `Rules/DecoyFormation.cs Radius` | 没有依据 · 只能试玩 | 连真身 7 只，乱抓抓中真身是 1/7。鼠身宽约 0.20 米，相邻两只不重叠 | 看厨师第一下抓的是谁 |
| 欺诈师冲刺加速度 +35% | `Acceleration` | 没有依据 · 只能试玩 | [Sprint Burst][冲刺爆发] 是 +50%。但那边杀手只比求生者快 15%，这边厨师比冲刺鼠快 90%，不能照搬 | 从同一距离起跑，看多拐几个弯才被追上 |
| 格斗家冲刺免耗 4 秒 | `Stamina` | 没有依据 · 只能试玩 | 原版满体力冲 5 秒，等于多冲八成，约 6.7 米 | 看能不能跑进下一扇门 |
| 格斗家按 8 次挣脱 | `FighterTugs` | 没有依据 · 只能试玩 | 从 20 改到 10 再到 8，都没写原因。8 次合 4 次拉扯，最快 0.6 秒 | 用[现成的对照卡](pressure-playtest.md#四局一组)比 10 和 8。送笼路上总能挣脱就加次数 |
| 挣脱后厨师 1.25 秒不能抓 | `Rules/Balance.cs GrabLockSeconds` | 没有依据 · 只能试玩 | [旧记录](references.md#玩法参考)写明是试验值。鼠先跑 2.1 米，厨师约 1.4 秒追平 | 多数很快又被抓就加长，追不上就缩短 |
| 傀儡师起手扣 5%，每秒再扣 1%，冷却 20 秒 | `PuppetCost` `PuppetDrainTenths` `PuppetCd` | 没有依据 · 只能试玩 | 起手等于 12 秒自然挨饿。伪装时掉饱食是平时的 3.4 倍 | 看玩家装多久。几乎没人敢装就降每秒那项 |
| 侦察储备 4 秒，停 6 秒后每 6 秒补 1 秒，门槛 1.5 秒 | `Scout` `ScoutRest` `ScoutRecharge` `Rules/Reservoir.cs ScoutMinimum` | 没有依据 · 只能试玩 | 用满到回满 34 秒，约 12% 的时间能看。房主说先不加强（#13122） | 数报点后队友改没改路 |
| 通灵师储备 16 秒，每 3 秒补 1 秒，停用后等 0 秒 | `Spirit` `SpiritRecharge` `SpiritRest` | 没有依据 · 只能试玩 | 用满到回满 64 秒，四分之一时间在外面 | 看离体一次做成几件事 |
| 通灵师门槛 4 秒，每次至少扣 3 秒，离体 0.3 秒后能归位 | `Rules/Reservoir.cs Spirit()` `Jobs.cs _recallAfter` | 没有依据 · 只能试玩 | 0.3 秒略长于平均反应 [0.231 秒][反应]，能挡住连按误归位 | 试快速连按两次 |
| 换位冷却 20 秒，扣 15% | `SwapCd` `SwapCost` | 没有依据 · 只能试玩 | 15% 等于 36 秒自然挨饿 | 记被换走的人停工几秒 |
| 百变鼠每 30 秒换招 | `wildcard.rotation` | 没有依据 · 只能试玩 | v11 加入后没变过，没写原因 | 看有没有还没用就换掉的招 |
| 幽影站定 5%～10%，静步 16%，走路 44%，开始互动 27%，冲刺 100% | `Rats/Wisp.cs Resting` `Rules/WispRules.cs SpeedPower` `Rules/WispRules.cs ActionStart` `Rules/WispRules.cs SettleSeconds` | 房主看录像定下 #14743 | 在 2、5、10 米和画面边缘各拍一段，按「正面看得清，远处和余光不显眼」选定 | 暗处和亮处各站一次，问厨师看没看见 |
| 幽影显形 0.15 秒，变淡 0.4 秒 | `Rules/WispRules.cs RevealSeconds` `Rules/WispRules.cs FadeSeconds` | 没有依据 · 只能试玩 | 显形比平均反应快，来得及露馅 | 起跑时问厨师有没有觉得突然冒出来 |
| 塔罗师活鼠抽牌默认冷却 30 秒 | [TarotReader](../../src/RatLab.Advanced/Rats/TarotReader.cs) `cooldown` | 没有依据 · 只能试玩 | 四张大奖合计 8%。单抽合计 8%，符合房主要的「低」（#13278）。按 10 分钟抽满 20 次算，一局里至少出一张的机会是 81% | 记一局抽几次、出几张大奖。每局都出就加长冷却 |
| 其余 11 种牌合计 92%，命运之轮 ±25% | `Rules/TarotRules.cs WheelUp` | 没有依据 · 只能试玩 | 合计 100% 重算过，每张多少没写原因 | 记哪张牌让人想再抽、哪张没人在意 |
| 蹬墙的水平和向上速度是起跳力的 0.8 和 0.85 倍 | `Movement.cs JumpStrength` | 没有依据 · 只能试玩 | 没有记录 | 看能不能稳定蹬到对面 |
| 假身和冲刺加速各 3 秒 | `SixDecoyTenths` `SixDecoyBoostSeconds` | 没有依据 · 在范围内 | [Sprint Burst][冲刺爆发] 旧版 3 秒，10.1.0 起 2 秒。3 秒比平时多跑约 1.8 米 | 看假身散开时真鼠走没走出视线 |
| 格斗家冷却 45 秒 | `FighterCd` | 没有依据 · 在范围内 | [Sprint Burst][冲刺爆发] 用完要疲劳 40、50、60 秒 | 记一局用几次、几次改变了结果 |
| 挣脱的鼠 0.5 秒免抓 | `Rules/Balance.cs ProtectionSeconds` | 没有依据 · 在范围内 | 等于原版[抓起 0.5 秒后才能放下][动作]。单厨局被 1.25 秒禁抓盖住 | 双厨局才看得出来 |
| 傀儡师脱身加速 2 秒、+35% | `Rules/Balance.cs PuppetBoostSeconds` `Rules/Balance.cs PuppetBoostPercent` | 没有依据 · 在范围内 | 2 秒等于现行 [Sprint Burst][冲刺爆发]。35% 跟欺诈师的默认一样，没有别的理由 | 和欺诈师一起核 |
| 落雷冷却 90 秒 | `ThunderCd` | 没有依据 · 在范围内 | 原版[每 30～200 秒随机打雷][规则] | 记震落后几秒又被抓 |
| 幽影静步速度是走路的一半 | `Rules/WispRules.cs QuietPace` | 有出处 | 《黎明杀机》蹲走 1.13 米/秒，走路 2.26 米/秒，正好一半 | 走路 1.2 米/秒，静步 0.6 米/秒 |
| 爬墙 1.2 米/秒 | `Rules/Flight.cs ClimbStep` | 没有依据 · 在范围内 | 等于鼠的走路速度 | 量从墙根到柜顶几秒 |
| 翻牌画面 4 秒 | `Tarot.cs RevealSeconds` | 没有依据 · 在范围内 | 最长牌面中文 16 字、英文 37 字符，按[字幕][字幕中]上限不到 2 秒，另有翻牌动画 | 数模板字数再除 9 和 20 |
| 挣脱后厨师 10 秒内不会再被挣脱 | `Rules/Balance.cs EscapeImmunitySeconds` | 参考 | [《德州电锯杀人狂》][电锯]受控者眩晕后免疫 10 秒。原文从眩晕结束算，这里从挣脱那刻算，禁抓完只剩 8.75 秒 | 打开原页查 10 second stun immunity |
| 滑翔每秒耗体 18%、下降 0.6 米，推力 +25%、冲刺再 +45%，蹬墙 25% | `GlideCost` `GlideDescentTenths` `GlideSpeed` `GlideSprint` `WallCost` | 房主 | 默认值沿用（#13231）。只认可整体，没逐个定数。平飞速度由推力换算，见[飞鼠](../design.md#飞鼠的滑翔与蹬墙) | 改之前先问房主 |
| 飞鼠低头 45 度，半秒内从每秒 4.29 米到 6 米。抬头先升约 0.35 米，再每秒下沉约 0.7 米。转弯最多 2.2 倍自重 | `Rules/GliderAero.cs Course` `Rules/GliderAero.cs MaxLift` `Rules/GliderAero.cs TurnLift` `Rules/GliderAero.cs SlowDrag` | 没有依据 · 只能试玩 | 房主要更像翼装，低头加速再快一点（#13231、#15232），没定数。常数按离线轨迹挑，同样条件下旧联机那套每秒 8.6 米，旧练习那套 5.0 米 | 从柜顶低头冲、改平、再拉起，看冲得够不够快，拉起来能不能接上 |
| 滑翔镜头：第三人称视野最多 +10 度，第一人称 +6 度，侧倾最多 5 度，0.15 秒跟上，0.2 秒复原 | `Rules/GlideLens.cs ThirdPersonFov` `Rules/GlideLens.cs FirstPersonFov` `Rules/GlideLens.cs MaxTilt` `Rules/GlideLens.cs Smooth` `Rules/GlideLens.cs Release` | 没有依据 · 只能试玩 | 凭观感先填。原版第一人称冲刺也多 10 度，这里取得更小 | 俯冲时觉得快不快，连续转弯晕不晕 |
| 教皇、死神、天使、世界各 2%，首死自救每次用本局天使概率 | `Rules/TarotRules.cs Hierophant` `Rules/TarotRules.cs Death` `Rules/TarotRules.cs Angel` `Rules/TarotRules.cs World` | 房主 | 大奖要稀有（#13278、#13305、#13306、#13313、#14055）。2% 这个数没有单独的消息 | 1.0.0 只试一次。开发版（未发布）首抽立即可用，此后按本局抽牌冷却再试。分开记每次结果和一局自救总次数 |
| 教皇开门最多 5 秒 | `TarotCage.cs openTimer` | 原版 | 跟[原版开笼][动作]一样，门开 5 秒 | 查原版数据 |
| 离地 0.2 秒内仍算在地上 | `Rules/Flight.cs GroundGrace` | 原版 | 原版[离地约 0.2 秒内还能起跳][输入] | 查原版数据 |
| 假碗离圆心约 0.50 米 | `Rules/DecoyFormation.cs BowlRadius` | 推算 | 碗宽 0.215 米，相邻碗心隔两个碗宽，0.215 ÷ sin(π/7) = 0.496 | 重算 |

## 交互距离

1.0.0（`6050f304`）用 `RatStatus.Reach` 的 0.75 米判断多种动作，包括代抽和自动找鼠替身。开发版（未发布）按动作分开。[原版鼠第一人称探测][输入]的 0.3 米从鼠眼量到命中面。下表的身体距离、复核上限和额外余量都由模组决定。

| 动作 | 从哪量到哪 | 依据 | 怎么核对 |
| --- | --- | --- | --- |
| [代抽](../../src/RatLab.Advanced/Tarot.cs)和[套鼠替身](../../src/RatLab.Advanced/Puppet.cs) | 两个控制器包围盒中心的三维距离，最多为两者水平半径之和加 0.05 米 | [ContactDistance](../../src/RatLab.Advanced/InteractionReach.cs) 取双方 `bounds.extents.x`。原版鼠各 0.10 米，中心距上限 0.25 米。间隙待试玩 | [改变任一鼠半径](../../tests/RatLab.Smoke/CardScenarios.cs)，分别试临界点和再远 1 毫米。另试准星只擦到抓取范围 |
| [通灵师归位或借尸](../../src/RatLab.Advanced/Projection.Target.cs) | 两个角色控制器原点之间，`BodySearch` 为 0.75 米 | 沿用 1.0.0，待试玩 | 试隔墙、等距和多个候选 |
| [叫醒、拆夹、治疗](../../src/RatLab.Advanced/TrapSnare.cs) | 房主复核两个控制器原点间距，取 `AssistLimit` 0.75 米和施救者 `MaxInteractDistance + InteractRadius` 中较大者 | 沿用 1.0.0，待试玩 | 分开核对本机出现交互提示和房主接受读条的位置 |
| [鼠操作任务机关](../../src/RatLab.Advanced/ServiceGoals.cs) | 控制器原点到各任务指定的交互点，`RatTaskLimit` 为 0.75 米 | 沿用 1.0.0，待试玩 | 对照纸架近侧和桌烛的位置 |
| [厨师复位、抹药](../../src/RatLab.Advanced/TrapSnare.cs)或操作任务机关 | 镜头到夹口中心或指定交互点，`MaxGrabDistance` 加 `ChefUseSlack` 0.2 米 | 原版抓取距离另加 1.0.0 的复核余量，待试玩 | 比较静止与移动中起手，记录房主拒绝的位置 |
| [练习房电话](../../extensions/Practice/PhoneRelay.cs) | 鼠眼到便签上的字，`ClueDistance` 为 0.75 米 | 沿用 1.0.0，待试玩 | 靠近和离开时试切难度 |

## 厨师流派和通用工具

| 名称和数值 | 代码 | 依据类别 | 依据 | 怎么核对 |
| --- | --- | --- | --- | --- |
| 开局 3 只鼠及以内抱鼠不加速，6、8、12 只加 15%、25%、35%，中间逐只过渡 | `Rules/ChefCooldown.cs CarryPercent` | 没有依据 · 只能试玩 | 房主要求平滑（#12973、#13076），v56 已按人数匀开，每多一只最多加 5 个百分点。15%、25%、35% 是旧档位留下来的，当初没写原因 | 分开记抓住和送笼的用时。送笼路上几乎没人能救就调低 |
| 敲锅预警 0.5 秒 | `WarningTenths` | 没有依据 · 偏离 | 1.0、1.8、0.5 都用过，没写原因。《彩虹六号》Lion 同样先警告再扫移动的人，[Y11S3][Lion26] 是 1.4 秒。平均反应要 [0.231 秒][反应]，只剩约 0.27 秒停下 | 让鼠听到第一声就松手，看停不停得住。停不住就往 1.4 秒加 |
| 隐行者显形 1.5 秒 | `CloakExitTenths` | 没有依据 · 偏离 | 参考的[幽灵][幽灵]显形共 3 秒，1.5 秒后才响钟。这里只有一半 | 问鼠听到铃后有没有来得及换路。来不及就加长 |
| 显形后 1 秒 +50% | `Rules/CloakRules.cs BurstSeconds` `Rules/CloakRules.cs BurstSpeed` | 没有依据 · 偏离 | 1 秒对得上[幽灵][幽灵]，幅度对不上。6.0 ÷ 4.6 = 1.30，按自己的速度算应是 +30% | 看是不是一显形就抓到 |
| 基础冷却 30、26、22 秒 | `ChefCd` `ChefMidCd` `ChefLargeCd` | 没有依据 · 只能试玩 | v9 起的初值。房主只要求随人数平滑 | 记好了没用和想用没好各几次 |
| 追猎 20 秒 | `HuntSeconds` | 没有依据 · 只能试玩 | v19 从 8 改到 20，没写原因。冷却 22 秒时 91% 的时间在追猎。按代码自己想留的 4 秒空档，应是 22 − 4 = 18 | 看鼠有没有等到空档才救人 |
| 循迹加速 +25%，笼里有鼠再 +15% | `HuntSpeed` `Rules/HuntRules.cs Speed` | 没有依据 · 只能试玩 | 房主定了按笼里鼠数变强（#13037），没定幅度。15 写死 | 看甩掉追兵要拐几个弯 |
| 每只笼鼠加耗 15%，最多算 3 只，受伤再加 15% | `HuntPressure` `Rules/HuntRules.cs MaxTier` `Rules/HuntRules.cs InjuryPressure` | 没有依据 · 只能试玩 | 三只时加耗 45%。[试算](hunter-pressure.md)标明尚未实测 | 用[三只在笼的对照](party-design.md#三只在笼加耗会让人提前救援吗)比 15 和 0 |
| 脚印留 4 秒，笼里有 1、2、3 只时留 7、7.5、8 秒 | `Rules/HuntRules.cs TrackSeconds` | 没有依据 · 只能试玩 | 没有记录 | 看脚印断在哪里 |
| 关两只起追猎冷却减 25%，尽量留 4 秒空档 | `Rules/HuntRules.cs CooldownReduction` | 没有依据 · 只能试玩 | 重算得 30→24、26→24、22→22 | 和追猎时长一起看 |
| 听声标记和追猎标记各 1.5 秒 | `EchoTenths` `HuntMarkerTenths` | 没有依据 · 只能试玩 | 厨师这段时间走 4.8 米 | 问厨师看清是哪间房没有 |
| 第二声时限 6 秒、预警 0.4 秒、定身 1.2 秒、加冷却 5 秒 | `ListenFollow` `ListenCastTenths` `ListenRootTenths` `ListenExtraCd` | 没有依据 · 只能试玩 | 定身时厨师走 3.8 米，鼠要是在这个距离外就抓不到 | 记定身后抓到几次。几乎必抓就缩短 |
| 机器厨师在场 15 秒，看 10 米远 | `Scarecrow` `Sentry.cs Range` | 没有依据 · 只能试玩 | 在场占冷却的 33%～45% | 记派出一次发现几只鼠 |
| 折返、搬笼、快速下药都读条 0.8 秒 | `RecallWindupTenths` `CageMove.cs __result` `PoisonGuard.cs Seconds` | 没有依据 · 只能试玩 | 三个不相干的动作用同一个数，只有折返能调。厨师停 0.8 秒让出 2.56 米。原版[下药 3 秒][动作] | 看读条途中有没有鼠跑掉 |
| 搬笼冷却 60 秒，伸手 2.5 米，新位离旧位 2 米、离人 1.8 米以上 | `CageCd` `Rules/Balance.cs CageMoveReach` `CageMove.cs Distance` | 没有依据 · 只能试玩 | 没有记录 | 记搬走后救援多走几秒 |
| 隐身冷却 8 秒 | `CloakCd` | 没有依据 · 只能试玩 | 没有记录 | 看厨师是不是一直隐身 |
| 决斗 10 秒、4 发，鼠每秒跑 3 米 | `[gunslinger] time`、`shots` `Rules/DuelState.cs RatSpeed` | 没有依据 · 只能试玩 | 鼠速是平时冲刺的 1.8 倍，从 3.8 降到 3，没写原因 | 记命中率，太悬殊就先调鼠速 |
| 决斗落败眩晕 1.5 秒 | `[gunslinger] stun` | 没有依据 · 只能试玩 | 用过 1.25、3、1.5。原版眩晕都在 5 秒以上，但眩的是鼠 | [对照卡](pressure-playtest.md#四局一组)比 3 和 1.5 |
| 决斗赢 2 发普通子弹，召枪冷却 90 秒 | `DuelSupply.cs RewardRounds` `[gunslinger] recall-cooldown` | 没有依据 · 只能试玩 | 没有记录 | 看枪手是不是总有子弹 |
| 枪手瞄准的范围宽 3 个身位，半径 0.3 米 | `Rules/BeamRules.cs Bodies` | 没有依据 · 只能试玩 | 待试玩。[房主](../decisions.md)没给数。放逐者的圈画两个身位、沾边就算，合起来也是 3 个，照着取 | 记按几次拉进几次。随手一按都中就收窄，总差一点就放宽 |
| 锁定到入场 0.25 秒，命中后停留 0.3 秒 | `Rules/BeamRules.cs Seconds`、`Rules/DuelState.cs HitSeconds` | 没有依据 · 只能试玩 | 锁定期间冲刺的鼠能跑 0.42 米。命中后留场是为了让双方看清最后一枪 | 轮换主客，分别问鼠是否收到预警、双方是否看清命中。记入场前取消和回场太慢的次数 |
| 决斗弹比原版粗 0.08 米 | `Rules/BeamRules.cs BulletRadius` | 没有依据 · 只能试玩 | 待试玩。房主只说「宽一点点」（#14636） | 和决斗 10 秒、4 发一起记命中率 |
| 枪手锁定时房主复核瞄准半径放宽 0.5 米 | `Rules/BeamRules.cs HostSlack` | 没有依据 · 只能试玩 | 待试玩。冲刺的鼠 0.3 秒跑 0.5 米，0.3 秒是估的网络延迟，没实测 | 跨电脑记「套住了却没进场」的次数。常见就放宽 |
| 赢了决斗，剩余冷却减半 | `Chefs/Gunslinger.cs Won` | 没有依据 · 只能试玩 | 待试玩。[房主的决定](../decisions.md)里没有记录。比例和下面放逐失败的减半一样 | 看枪手能不能接着打第二场，鼠会不会连着被拉走 |
| 放逐每次失误扣 20% | `ExileMissCost` | 没有依据 · 只能试玩 | 三次共 60%，等于 144 秒自然挨饿 | 看回场的鼠是先救人还是先找吃的 |
| 方向挑战每组展示 2 秒、末组 2.35 秒，跟按每步 1.25、0.9、0.65 秒 | `Rules/OrdersRound.cs PreviewSeconds` `Rules/OrdersRound.cs FinalPreviewSeconds` `Rules/OrdersRound.cs Phase.Answer` | 没有依据 · 只能试玩 | 最快一档是平均反应的 2.8 倍，四选一会更慢，没找到对应的数 | 记通关率，和绳关比 |
| 内鬼报点后 3 秒内能传送，标记至少 3 秒 | `MoleSwapTenths` `ShepherdJump.cs MarkerSeconds` | 没有依据 · 只能试玩 | 3 秒里冲刺鼠最远跑 5 米，落地多半要再追 | 记落地后抓到几次 |
| 进食按食物饱食值缩短剩余报点冷却，1.0.0 取 50%，开发版（未发布）取 75%。厨师朝标记跑 +25% | [Shepherd.MealShare](../../src/RatLab.Advanced/Shepherd.cs) `shepherd.boost` | [房主决定进食比例](../decisions.md#职业)，加速幅度待试玩 | 1.0.0 见 #15376、#15380。还剩 20 秒时吃完能补 40% 饱食度的面包，1.0.0 剩 16 秒，开发版剩 14 秒 | 记录内鬼吃完几份、实际省下几秒和两次报点的间隔 |
| 开发版（未发布）牧羊人传送要求内鬼至少有 75% 饱食度，落地扣 75 个百分点 | [Shepherd.JumpCost](../../src/RatLab.Advanced/Shepherd.cs) | [房主](../decisions.md#职业) | 1.0.0 传送免费。开发版从整条饱食度扣，报点仍免费，进食对报点冷却的影响另算 | 核对刚到门槛、低于门槛、落点受阻和重复回执，记录因饱食不足错过的传送 |
| 赌徒默认半径 6 米，个人冷却 30 秒。开发版（未发布）放空或中断按本局冷却的 1/6 计 | [Gambler.cs](../../src/RatLab.Advanced/Chefs/Gambler.cs) `Range`、`CooldownOption`、`MissDivisor` | [房主决定比例](../decisions.md#职业)，半径和完整冷却待试玩 | 限制连续放圈探路。等多久随房主的猜碗冷却设置变化。1.0.0 放空后可立即重试 | 用 [B1a、B1b](../playtest.md#赌徒实物三碗)核对各档的等待时间，记录连续放空次数和鼠能否转过拐角 |
| 监听 2.5 秒 | `ListenScanTenths` | 没有依据 · 在范围内 | Lion 的扫描 [2019 年 2 秒][Lion19]，[Y10S4.2][Lion25] 起 3 秒 | 打开原页核对 |
| 机器厨师巡逻 1.6、追鼠 2.8 米/秒 | `PatrolSpeedTenths` `PatrolChaseTenths` | 没有依据 · 在范围内 | 巡逻是厨师走路的一半。追鼠比冲刺鼠快，比真人厨师慢 | 重算 1.6 ÷ 3.2 和 2.8 ÷ 3.2 |
| 守望者看机器厨师的轮廓，挡住和露出之间切换前要连续保持 0.15 秒 | `Rules/HudCueRules.cs WardenOutlineHold` | 没有依据 · 只能试玩 | 30 帧每秒时约 5 帧，够滤掉走过柱子和桌腿的一两帧 | 绕着柱子看机器厨师，轮廓闪不闪、出来得慢不慢 |
| 机器厨师连续看见 0.6 秒才算发现 | `Sentry.cs DefaultWatchTenths` | 没有依据 · 在范围内 | 原版 AI [交互等待][规则]三档为 1.2、0.8、0.6 秒，等于最难一档 | 看探头又缩回会不会被发现 |
| 放逐限时 30 秒 | `ExileSeconds` | 没有依据 · 在范围内 | 绳关最后一根最早 21.78 秒到，余 8 秒。滑杆最低 25 秒也够 | 按 `RopeRound` 重算到达时刻 |
| 渐隐 1.5 秒，隐身 +30%，显形最低减速 65% | `CloakEnterTenths` `CloakSpeed` `CloakSlow` | 参考 | [幽灵][幽灵]渐隐 1.5 秒，隐身 6.0、平时 4.6、显形中最低 1.6 米/秒。6.0 ÷ 4.6 = 1.30，1 − 1.6 ÷ 4.6 = 65% | 打开原页重算 |
| 冷却在 7、10、13 只鼠之间匀开 | `Rules/ChefCooldown.cs SmallRats` `Rules/ChefCooldown.cs MidRats` `Rules/ChefCooldown.cs LargeRats` | 房主 | 要平滑（#12973、#13076）。8、9、11、12 只为 29、27、25、23 秒，重算一致 | 重算 |
| 笼里 3 只时追猎静音 | `Rules/HuntRules.cs Silent` | 房主 | #13037、#13040 | 查[房主的决定](../decisions.md) |
| 猜碗 6 秒，揭对后 2 秒抓鼠 | `Chefs/Gambler.cs Time` `Rules/GambleRules.cs ChaseSeconds` | 房主 | #13005、#13142、#13297 | 同上 |
| 鼠闯关失败，放逐冷却减半 | `ChefSkills.cs HalveExileCooldown` | 房主 | #13052 | 同上 |
| 分析脚印报 3 次，隔 3 秒 | `Rules/TrailRules.cs ReportCount` `HuntIntervalTenths` | 推算 | 两排货架隔 2.40 米，鼠从静止走 2 秒到 2.30 米，3 秒到 3.51 米，刚好来得及[换一排][三秒]。3 次没写原因 | 重走两排货架 |
| 猜碗准备 5 秒 | `Rules/GambleRules.cs PrepareSeconds` | 推算 | 三段同步各等约 1.6 秒，3 × 1.6 = 4.8 | 重算 |
| 割开面粉袋喷 320 团白粉，直径 0.08 到 0.6 米，1.2 到 1.6 秒散完，自发光 0.1 | `FlourDust.cs Lumps` `FlourDust.cs Big` `FlourDust.cs Long` `FlourDust.cs Glow` | 没有依据 · 只能试玩 | 练习副本里量过，半秒时九成粉团在 1.3 米以内、最远 1.5 米，1.3 秒时平均沉了约 0.7 米。厨房和储藏室暗处都看得出是白的 | 问割袋的鼠眼前白一秒碍不碍事 |
| 绳关 15 根，漏 3 次出局，绳速和间隔 | `Rules/DodgeWave.cs Count` `Rules/DodgeWave.cs RopePace.Fast` | 推算 | 正式局用加速档，两根最短隔 1.03 秒，比满跳滞空 0.79 秒长。绳高都在轻跳和满跳之间 | 重算到达时刻 |

## 房规、救援和提示

| 名称和数值 | 代码 | 依据类别 | 依据 | 怎么核对 |
| --- | --- | --- | --- | --- |
| 开发版（未发布）房门到位误差小于 1° | [RoomDoor](../../src/RatLab.QoL/RoomDoor.cs) | 推算 · 待试玩 | 沿用[押送检查](../../tests/RatLab.RushTrio/Exercise.cs)的角度误差。趋近距离取厨师的 `MaxGrabDistance`，门宽按门轴与门框中心的位置推算 | [对照](../../tests/RatLab.Smoke/DoorScenarios.cs)穿门、停在门外、沿墙走过和转身离开 |
| 职业说明停 11 秒 | `RoleIntro.cs _until` | 推算 | 最长一条英文 220 字符，按字幕上限[每秒 20 字符][字幕英]要 11 秒。最长的中文 88 字，按[每秒 9 字][字幕中]要 9.8 秒 | 说明变长就重算 |
| 决斗胜利或取消，回场后提示 1.25 秒 | `Rules/DuelState.cs ResultSeconds` | 推算 | 按同一条字幕上限，中文最长一句 11 个字要 1.22 秒，英文 25 个字符正好 1.25 秒。时长还管着回合锁，文案加长就不够读 | 每句不超过 11 个汉字或 25 个英文字符 |
| 搬笼没空位的提示停 2 秒 | `CageHint.cs NoticeSeconds` | 推算 | 英文 36 字符，按同一条上限要 1.8 秒，取整 | 说明变长就重算 |
| 送笼第 1、2、3 次起饿得快 2、4、6 倍 | `CageHunger.cs stay.Rate` | 没有依据 · 只能试玩 | 6 人起，满饱食分别撑 120、60、40 秒，再加原版 30 秒。开锁要 5 秒 | 记第三次被关的人有没有人去救 |
| 逆风开笼快 25%，最短 1 秒 | `../RatLab.QoL/Rules/Rescue.cs Duration` | 没有依据 · 只能试玩 | 默认关。5 秒变 3.75 秒，厨师少走 4 米 | 开关各一局比救出数 |
| 鼠夹最多夹 30 秒，按对 4 个方向自救 | `CaughtTrap.cs Duration` `BreakFree.cs Count` | 没有依据 · 只能试玩 | [《黎明杀机》捕兽夹][捕兽夹]每试一次 1.8 秒，最多 6 次。规则不同，只能看量级 | 记自救用几秒、等到队友几次 |
| 判定在读条 40% 处出现 | `Rules/TimingWindow.cs Trigger` | 没有依据 · 只能试玩 | 太晚会放不下判定，短于 1.92 秒的读条不出判定 | 看玩家是不是一直盯着读条 |
| 任务锁基准 30 秒，最多 60 秒 | `Settings/HostOptions.cs DefaultGoalLockSeconds` `Rules/GoalLockRules.cs MaxSeconds` | 没有依据 · 只能试玩 | 默认关 | 看锁定时鼠去救人还是干等 |
| 选流派 8 秒，等客户端准备好最多 20 秒 | `ChefChoice.cs Window` `ChefChoice.cs Opening` | 没有依据 · 只能试玩 | 没有记录 | 记几次没选就用了抽到的那个 |
| 房间默认 16 人，最多 32 人 | `../RatLab.QoL/Rules/Teams.cs DefaultSeats` `../RatLab.QoL/Rules/Teams.cs MaxSeats` | 没有依据 · 只能试玩 | [手册](../design.md#怎么分队)写明没有满员实测 | 看满员时的帧率和掉线 |
| 每按两下拉扯一次，至少隔 0.2 秒，一次约 0.38 米 | `Rules/Struggle.cs NeedsPull` `Rules/RushPull.cs Interval` `Rules/RushPull.cs Distance` | 没有依据 · 只能试玩 | [旧记录](references.md#玩法参考)写明是试验值。0.475 × 0.8 = 0.38 | 看厨师会不会被拉离路线 |
| 同一处 3 秒内只报一次，文字至少隔 4 秒 | `ServiceAlerts.cs QuietUntil` `ServiceAlerts.cs _nextNotice` | 没有依据 · 只能试玩 | 没有记录 | 问厨师漏看了几次 |
| 微波炉搬与不搬各一半 | `Rules/Seating.cs moveOven` | 没有依据 · 只能试玩 | 没有记录。只在有扩建房时才抽 | 记玩家白跑储藏室几次 |
| 三种酒瓶推倒时间为 1、1.25、1.5 倍 | `BottleWeight.cs grade` | 没有依据 · 只能试玩 | 困难原版 20 秒，最重 30 秒 | 看厨师赶来打断几次 |
| 开笼绿区 0.3 秒，治疗绿区 0.4 秒 | `Rules/TimingWindow.cs CageOpen` `Rules/TimingWindow.cs healing` | 没有依据 · 在范围内 | [《黎明杀机》][检定]修机 1.1 秒 × 13% = 0.14，治疗 1.2 秒 × 15% = 0.18。这里宽一倍多 | 记第一次玩的人命中几次 |
| 判定前 0.35 秒先响一声 | `Rules/TimingWindow.cs WarningLead` | 没有依据 · 在范围内 | 房主只定要先响（#13333）。0.35 秒是平均反应的 1.5 倍，到绿区还有 1.2 秒 | 重算 0.35 ÷ 0.231 |
| 满 3 只鼠才有牧羊人 | `Rules/JobDraw.cs ChefPool` | 没有依据 · 在范围内 | 2 只鼠策反一只，就只剩一只对手 | 用 2、3 只鼠核对选项 |
| 自己治伤 8 秒，队友治伤 4 秒，拆夹 4 秒 | `TrapSnare.cs SelfSeconds` `TrapSnare.cs TreatSeconds` `TrapSnare.cs HelpSeconds` | 房主 | 当时的记录写「玩家指定」，没有消息编号 | 请房主补一个编号 |
| 药夹 45 秒毒发，可调 20～90 秒 | `Rules/TrapPoison.cs DefaultSeconds` `Rules/TrapPoison.cs Range` | 房主 | 房主定的初值（#14640、#14648、#14653），见[房主的决定](../decisions.md)。可调范围是自己定的，没有参照。待试玩 | 记中毒的鼠等到队友几次、死了几次 |
| 给鼠夹抹药 3 秒，快速下药时 0.8 秒 | `TrapCoat.cs Seconds` | 原版 | 和给食物下药用同一个读条。原版 3 秒，[快速下药](../design.md#快速下药)开启时 0.8 秒 | 对照 `PoisonGuard.cs Seconds` |
| 开局给厨师 3 个流派选 | `ChefChoice.cs _offer` | 房主 | 保留三选一（#12973、#12978） | 查[房主的决定](../decisions.md) |
| 任务锁每多一只鼠加 1/60 | `Rules/GoalLockRules.cs steps` | 推算 | 7 到 15 只共加 4 秒，4 ÷ 8 ÷ 30 = 1/60。8 只 31 秒、15 只 34 秒 | 重算 |
| 技能鼠 3 个名额 | `Settings/HostOptions.cs DefaultSlots` | 推算 | 先锋、游侠、支援每组一只 | 看抽签结果 |
| 开发版（未发布）割面粉袋 2、3、4 袋，烧餐巾 4、5、6 团，回头点灯 3、4、5 支 | [TaskAmounts](../../src/RatLab.Advanced/Rules/TaskAmounts.cs) · `Sacks`、`MoreNapkins`、`MoreCandles` | 没有依据 · 只能试玩 | 1.0.0 按 #16026 增量，四袋齐时割 3、4、4 袋。开发版取消割袋额外加 1，沿用原版单厕目标。推荐难度按总人数 1～3、4～5、6 人及以上分档，手调取实际难度，以可用袋数为限。点灯仍加 1，烧纸仍加 2 | 分难度记录找到工具、最后一袋和跨桌点回的耗时。实物不足时核对任务书的分母 |
| 任务补纸单次最多需要 10 团 | `Rules/PaperSupply.cs Target` | 推算 | 困难烧餐巾最多 6 团，加原版单厕 4 团。双厕单独按 8 团的剩余缺额检查 | 同局先烧纸再堵厕，换顺序再试。叼走的纸仍算存量 |
| 抽纸 20 张，各档难度一样 | `Rules/PaperTaskRules.cs Pulls` | 房主 | 见[房主的决定](../decisions.md#地图和任务)（#15362） | 看多数局几分钟抽满 |
| 每只鼠抽一张隔 0.5 秒 | `Rules/PaperTaskRules.cs Interval` | 原版 | 原版服务铃两次之间也是 0.5 秒 | 反编译 `BellInteractable.CanBeInteractedBy` |
| 抽纸请求早到 0.1 秒以内也收 | `Rules/PaperTaskRules.cs Early` | 没有依据 · 只能试玩 | 客机自己隔满 0.5 秒才能再按，这里只抵消网络忽快忽慢 | 两台电脑上连按，看有没有白按的 |
| 飘纸画面持续 0.9 秒 | `PaperSheet.cs Seconds` | 没有依据 · 只能试玩 | 练习房看过四帧，落到桶上方前收走。可拾取的纸团另计 | 看会不会挡视线 |
| 纸架额外掉出的纸团同时最多 4 团 | `Rules/PaperSupply.cs DispenserLimit` | 没有依据 · 只能试玩 | 需要限制多人连抽时同时留在场上的物件数。4 团暂定，原有纸团和任务补给另计 | 两只鼠轮流抽、叼走和消耗，记录满额时还有没有鼠找不到纸 |
| 双厕每边堵 4 件 | `Rules/TaskProgress.cs PerToilet` | 原版 | 原版困难档[堵一间要 4 件][规则] | 查原版数据 |

## 地图

| 名称和数值 | 代码 | 依据类别 | 依据 | 怎么核对 |
| --- | --- | --- | --- | --- |
| 血月变暗前灯光每秒闪 1.5 次 | `NativeStormCycle.cs ApplyWarningWave` | 没有依据 · 在范围内 | [网页无障碍标准][闪烁]要求每秒不超过 3 次。这只管预警灯，整个画面没评估过 | 玩家说晃眼就再放慢 |
| 血月每 50 秒打一次雷，落在第 12 到 34 秒之间，预警 1.5 秒，暗 10～18 秒 | `StormClock.cs Slot` `StormClock.cs Earliest` `StormClock.cs Latest` `StormClock.cs Warning` `StormClock.cs ShortestDark` `StormClock.cs LongestDark` | 没有依据 · 只能试玩 | 两次变暗之间亮 10～62 秒，暗的时间平均占 28%。平均暗 14 秒，鼠能走 17 米 | 看鼠是否等天黑才动，厨师是否只能干等，间隔猜不猜得到 |
| 血月暗场压暗 0.25 档，月光是原版那盏的 58 倍，另加 12 盏补光 | `NativeStormCycle.cs DarkExposure` `NativeStormCycle.cs MoonStrength` `NativeStormCycle.cs BloodMoonLightSpecs` | 实测 | 练习房 12 个固定机位，画面平均亮度（0～255）。房主要求打雷后哪间屋子都不比开灯时亮，逐个机位比。普通主题开灯 25.6，打雷后 15.6，节日主题 26.2 和 16.1，十二个机位都没超过开灯时。最接近的是大厅，鼠视角开灯 9.6，打雷后 8.9，也是最暗的一处。正对窗户的机位不受此限 | 问玩家暗的时候认不认得路，红得刺不刺眼 |
| 红月的阴影画到 45 米，分 4 级 | `NativeStormCycle.cs MoonShadowDistance` `NativeStormCycle.cs MoonShadowCascades` | 实测 | 再近的话，餐厅另一头的月光会穿过屋顶。练习房里每帧多花约 0.3 毫秒，分 2 级不更快 | 低配电脑上看变暗时掉不掉帧 |
| 餐厅改图最多 16 人 | `RoomsPlugin.cs IneligibleReason` | 没有依据 · 只能试玩 | [手册](../design.md#怎么分队)写明，有意限制。为什么是 16 没写 | 满 16 人时看出生点和帧率 |
| 等所有人建好图 15 秒 | `RoomSync.cs BuildTimeout` | 没有依据 · 只能试玩 | 没有低配电脑的加载记录 | 记最慢的一台用几秒 |
| 旧版拼房每格 3.6 米，墙高 2.9 米 | `RoomPlan.cs Step` `RoomPlan.cs WallHeight` | 没有依据 · 只能试玩 | 墙比厨师高 0.54 米。格距没有记录 | 量厨师和鼠过一格各几秒 |
| 旧版拼房门宽 1.8 米，鼠洞 0.65 × 0.42 米 | `RoomPlan.cs DoorWidth` `RoomPlan.cs HoleWidth` `RoomPlan.cs HoleHeight` | 没有依据 · 只能试玩 | 门是原版 1.20 的 1.5 倍，洞是原版 0.235 的 2.8 倍 | 看门口守不守得住 |
| 旧版重组图鼠洞宽 0.34 米 | `NativeRemix.cs HoleWidth` | 没有依据 · 只能试玩 | 约是原版 0.235 的 1.4 倍，没写原因 | 看鼠冲刺时会不会卡在洞边 |
| 旧版拼房隔墙 43% 开门、13% 开洞 | `RoomPlan.cs roll` | 没有依据 · 只能试玩 | 没有记录 | 数抽出来的图有几条路 |
| 旧版挑战图最多 4 人 | `RoomsPlugin.cs FullGame` | 没有依据 · 在范围内 | 鼠的出生点只错开三个位置，正好一厨三鼠 | 仅作旧版对照 |
| 宴厅两级跳台 0.68 和 1.36 米 | `NativeColossalBanquet.cs CatwalkTier1TopY` `NativeColossalBanquet.cs CatwalkTier2TopY` | 没有依据 · 在范围内 | 每级 0.68 米，在轻跳 0.49 和满跳 1.16 之间 | 还没实跳，要连跳两级 |
| 沉船餐厅开局水边 z = 2、北墙水深 0.35 米，沉到底 z = −2.8、0.74 米，倾角 3 度到 3.7 度 | `NativeFloodedBistro.cs StartShore` `NativeFloodedBistro.cs StartDepth` `NativeFloodedBistro.cs EndShore` `NativeFloodedBistro.cs EndDepth` | 推算 | 壁炉处水深 0.17 米，低于木柴 0.231 米，火不会泡在水里。水深和倾角没有依据，只能试玩 | 重跑沉船检查，再问几个人晕不晕 |
| 沉船餐厅从开局沉到底共 20 秒，四星局每项任务约 7 秒 | `NativeFloodedBistro.cs SinkSeconds` | 没有依据 · 只能试玩 | 没有记录 | 看涨水时站在水边的人反应得过来吗 |
| 沉船餐厅镜头在水下时整屏乘 (0.85, 0.97, 1.0)，变形强度 0.2，中心每 6 秒绕一圈，0.2 秒淡入淡出 | `NativeFloodUnder.cs Tint` `NativeFloodUnder.cs Bend` `NativeFloodUnder.cs SwayPeriod` `NativeFloodUnder.cs Fade` | 没有依据 · 只能试玩 | 练习副本里隔 1 秒拍两张比对，屏宽 1280 时画面边缘挪约 6 个像素，准星附近约 1 个 | 问几个人在深水里待一分钟晕不晕 |
| 沉船餐厅水面折射率 1.1、厚 1.2 米，波纹强度 1.2，水底染色 (0.4, 1, 1)，水色不透明度 0.05 到 0.10，自发光 1.4 | `NativeFloodSurface.cs Index` `NativeFloodSurface.cs Thick` `NativeFloodSurface.cs Ripple` `NativeFloodSurface.cs Stain` `NativeFloodSurface.cs WaterGlow` | 没有依据 · 只能试玩 | 真水是 1.33，调低后斜看 45 度时水底偏约 10 厘米，这是算的，没实际抓过。站着的厨师看月光里的鼠，和地板的亮度差没水时是 31%，这一档 17%，最早盖得浓的水 10%。暗处的鼠没水时也只差 1～2 级亮度（满分 255），有没有水都难认 | 厨师在深水区抓一只不动的鼠，看抓不抓偏，再和干地比找到它的用时 |
| 打烊搬家坡高 0.99、宽 1.16 米 | `NativeClosingTime.cs RampHeight` `NativeClosingTime.cs RampWidth` | 没有依据 · 在范围内 | 低于原版 2 米摔晕高度。坡约 20°，跟失重厅的 19° 接近 | 厨师抱鼠走一遍 |
| 没画完的餐厅两半隔 18～32 秒对调，平均 25 秒，提前 2 秒预告 | `NativeUnfinishedDiner.cs MinHalf` `NativeUnfinishedDiner.cs MaxHalf` `NativeUnfinishedDiner.cs Warning` | 没有依据 · 只能试玩 | 18 秒厨师能走 58 米，鼠冲刺 30 米。32 秒厨师能走 102 米，鼠冲刺 54 米 | 看鼠是否只待在白的那半，厨师是否觉得被牵着走 |
| 没画完的餐厅阶梯凳 0.60、1.20、1.78 米，瞭望椅座面 1.80 米 | `NativeUnfinishedDiner.cs Stretch` | 推算 | 每级不超过[走跳复核](../slot-review.md#15-与-16-号点的走跳)实跳过的 0.706 米，最高处低于[摔晕高度 2 米][规则]。两个主题自检量过高度，没实跳 | 老鼠连跳三级，再从桌面上椅子 |
| 没画完的餐厅白模底色 (0.74, 0.74, 0.72)，暗处垫光 0.06 | `NativeUnfinishedDiner.cs Clay` `NativeUnfinishedDiner.cs ClayLift` | 没有依据 · 只能试玩 | 练习副本截图里，灯照不到的白模地板亮度从约 15/255 垫到约 90/255，地板缝和家具轮廓还看得清。垫光 0.10 时约 130/255，更白更平，老鼠也更显眼 | 房主看两档截图挑 |
| 没画完的餐厅里整个高过 1.9 米的零件不变白 | `NativeUnfinishedDiner.cs ShelfY` | 推算 | 把吧台顶上的高架留成实的。会变白的落脚处最高是高脚桌 1.54 米，跳下来不晕 | 重跑自检 |
| 失重厅坡顶 1.00 米，浮桌 1.48 米，浮箱 1.35 米，北窗三台依次为 1.73、1.90、1.83 米 | `NativeGravityAnomaly.cs RampHeight` `NativeGravityAnomaly.cs Float1TopY` `NativeGravityAnomaly.cs Float2TopY` `NativeGravityAnomaly.cs SkyDecks` | 推算 | 浮箱从 1.10 米垫高到 1.35 米，跳到北窗第一台只需上升 0.38 米，原来要升 0.63 米。全程最大上升是坡顶到浮桌的 0.48 米，最高台低于[摔晕高度 2 米][规则]。v50 通过的 73 项单人检查只覆盖旧路线 | 普通和节日主题各试五连跳、向南落地与厨师拦截 |
| 头顶净空失重厅 2.90，旧版拼房门高 2.55 米 | `NativeGravityAnomaly.cs MinHeadroomY` `RoomPlan.cs DoorHeight` | 推算 | 都高过厨师的 2.36 米。两处留的余量不一样，没写原因 | 重算 |
| 镜厅倒过来那间的五盏冷灯，强度是办公室点光的 2.5 倍。四盏照 8.5 米，吧台那盏照 3.2 米 | `NativeMirrorHall.cs CoolStrength` `NativeMirrorHall.cs CoolRange` `NativeMirrorHall.cs BarRange` | 没有依据 · 只能试玩 | 四盏的高度和范围与楼下三盏暖灯对称。吧台那盏下面 3.2 米是原版鼠道，再远就会把鼠道照亮。强度在练习副本里试过 1 倍和 2.5 倍，1 倍时看不清地板上的鼠 | 抬头找一只躲在吧台后的鼠，看要不要费劲 |
| 沉船餐厅和镜厅的月光是原版那盏的 16 倍和 60 倍，窗边的补光 | `NativeFloodLight.cs MoonStrength` `NativeMirrorHall.cs MoonStrength` | 没有依据 · 只能试玩 | 练习副本里同一机位拍照比过。平均亮度（满分 255）大厅机位是原版 12、沉船 15、镜厅 20，往北窗看是 26、35、48，沉船北窗前贴近水面的机位是 45 | 房主看对比图，再问站在窗前的人刺不刺眼 |
| 沉船餐厅水里跑过 1.44 米/秒才有水声和水花 | `NativeFloodSplash.cs Running` | 推算 | 原版推力和阻力算出走 1.20、冲刺 1.68 米/秒，取正中间。叼东西时一起乘 0.7。厨师没有冲刺，站着走 3.2 米/秒算跑，蹲走 1.6 米/秒不算 | 重跑沉船检查 |
| 水花每步鼠 16 滴、厨师 40 滴，鼠的水声放大一倍 | `NativeFloodSplash.cs RatDrops` `NativeFloodSplash.cs ChefDrops` `NativeFloodSplash.cs RatVolume` | 没有依据 · 只能试玩 | 鼠的湿脚步在 5 米外只比底噪高 8 分贝 | 厨师隔 5 米和 10 米听一遍，看能不能判断方向 |
| 宴厅两桌间过道 1.45 米 | `NativeColossalBanquet.cs TableEastCenter` `NativeColossalBanquet.cs TableWestCenter` | 推算 | 桌边相距 2.33 米，减去内侧椅子 0.88，比原版门宽 1.20 | 重算 |
| 旧版拼房守住一扇门不能同时断掉铃、水槽、笼子中的两处 | 旧版 `RoomFile.cs` 的 `lost` 判断 | 推算 | 逐扇拿掉门重走一遍 | 仅作旧版对照 |
| 后廊门宽 1.32 米 | `NativeEastLoop.cs Width` | 实测 | 抱鼠直走时鼠心偏右 0.54 米，加鼠身 0.10，半宽要 0.64。原版 1.20 不够 | 厨师抱鼠直走穿门 |
| 桌间隔断长 3.50、高 2.88 米，只留一个鼠洞 | `NativeDiningScreen.cs Add` | 实测 | 双端跑过，鼠能穿，厨师要绕 | 重跑 RoomsPair |
| 扩建房每间 3 个铃位 | `NativeAnnex.cs Slots` | 实测 | 备货间和值班室的点都[实际跳上去按响过](../slot-review.md#早期两种房间的测量) | 重跑 AnnexJump |
| 北廊、南门和重组图门宽 1.20 米 | `NativeNorth.cs OfficeWidth` `NativeSouth.cs Width` `NativeRemix.cs DoorWidth` | 原版 | 等于原版木门净宽。北廊前门做成 1.18 | 量原版门套 |
| 随机大改从 6 个手选项中抽，「每晚都不一样」再从 10 种摆法中抽 | `NativeShortcutRoute.cs ManualMaps` `NativeShortcutRoute.cs FurnitureCodes` | 房主 | 按选项等概率抽，避免 7 号因摆法多而更常出现。无上次重排记录时每项 1/6，7 号下每种摆法各 1/60。以后排除上次重排所属的选项 | 对照[抽签与排重规则](../protocol.md#消息与编号)检查 7 号连选和随机大改 |

## 引用核对

全部在 2026-12-31 打开。wiki.gg 是《黎明杀机》官方维基，它写的是那边的现行数值。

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
| [WCAG 2.1 的 2.3.1][闪烁] | 一秒内不超过 3 次闪烁，或低于亮度和面积门槛 | 按次数算超了，亮度和面积没量 |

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
