# 同机三端验收

用三个独立的 Windows x64 游戏副本进行普通对抗。默认场景中房主当厨师，两名客机分别控制傀儡师和普通鼠。

本项目只用于本机验收。解决方案、常规测试和发行包均不包含探针。只通过下列脚本运行，勿双击副本中的游戏程序，也不要把探针装到日常游戏中。

## 共用入口

[prepare.ps1](prepare.ps1) 和 [run.ps1](run.ps1) 共用同一个 `-Scenario` 参数，两次传入相同名称。默认场景为 `Local`。各专项目录的命令也会转到这两个脚本。请用同一份本版完整包和当前探针重新准备目标目录，复核时使用同一轮的三份日志。

对局频道是 `ratlab.advanced.` 加插件完整版本号。消息格式见[联机协议](../../docs/protocol.md#消息)，预期长度见 [Wire.ps1](../RatLab.LocalPair/Wire.ps1)。旧批次的日志要用当时配套的探针和核对脚本复查。

| 场景 | 准备参数 | 运行时选项 | 验收内容 |
|---|---|---|---|
| Local | 无 | 可加 `-Marks` 或 `-Marks -Miss` | 傀儡、固定牧羊人后的内鬼报点 |
| [Cards](#塔罗与猜碗) | 单独准备三份副本 | 无 | 房主和客机轮流当赌徒，核对鼠方翻牌、三只真碗、走近揭碗与追抓 |
| [LastDraw](#塔罗师首死抽牌) | 单独准备三份副本 | 无 | 首死后按 F 翻牌自救，核对冷却后重试、直接复活、重发与二次死亡 |
| [Angel](#天使与复活) | 单独准备三份副本 | 无 | 无目标重抽太阳、真实幽灵复活、位置与控制权、法阵和分数 |
| [Care](#开笼与治疗) | 单独准备三份副本 | 无 | 开笼、拆夹、接力治疗的早按判定与隐私 |
| [Spirit](#通灵师还魂与送笼) | 单独准备三份副本 | 无 | 真人法阵复活、通灵师首死借尸、二死限制和两种复活后的送笼档位 |
| [Props](#披物和碗分身) | 单独准备三份副本 | 无 | 房主、客机轮流当厨师，核对披物、交接、碗分身和抓鼠 |
| [Sign](#预订牌争抢) | 单独准备三份副本 | 无 | 两鼠争牌、换位、旧放手和持牌回执到达前的第二次交互 |
| [Door](#幽灵关房门) | 单独准备三份副本 | 无 | 房主和客机轮流当厨师，空手和抱鼠过门，死亡幽灵反复关门 |
| [Duel](#枪手决斗) | 单独准备三份副本 | 无 | 主客轮换，检查命中、打空、超时和回场 |
| [Rush](../RatLab.RushTrio/README.md) | 可加 `-GuestChef` | 自动选择厨师所在端的校验脚本 | 普通鼠拉扯、格斗家同次被抱按满 8 次挣脱、追猎 |
| [LateJoin](#中途加入) | 从同一完整包提取五个插件 | `-JoinMode Roles`、`Tasks`、`Map` 或 `Stock` | 一厨一鼠开局，第三人尝试加入，返厅后三人齐聚 |

仅检查编译时，给准备命令传入 `-BuildOnly` 并省略 `-Package`。此模式只写目标下的 `build`，不复制或启动游戏。实机准备从同一份完整包取出四个基础插件，`LateJoin` 另取 `RatLab.Rooms`。

[项目文件](RatLab.LocalTrio.csproj) 按场景直接编译一套 `partial class TrioProbe`。共享部分包含进程隔离、回环连接、日志和退出。启用进阶玩法的场景再共用 [AdvancedRound.cs](AdvancedRound.cs)。新增同类场景时，在对应目录放入场景代码、房主配置和证据检查脚本，在项目文件及共用入口的可选场景列表登记名称。

## 枪手决斗

用[决斗预设](duel.ini.example)启动三端，房主和客机轮流当枪手。另一只鼠全程留在餐厅。

~~~powershell
$duel = './.artifacts/trio-duel'
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Duel -Package $package -Destination $duel
./tests/RatLab.LocalTrio/run.ps1 -Scenario Duel -Destination $duel -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Duel -Destination $duel -Run
~~~

四局依次检查房主命中、客机命中、打空全部决斗弹和不射击超时。探针读取角色登记的初始弹数，日志检查器另按[手册](../../docs/design.md#枪手)核对默认值。命中时再按一次开火键，核对没有多扣子弹。检查回场位置、原枪弹数和暂离状态。站位由脚本安排，瞄准手感与实际听感需另测。

## 幽灵关房门

用包含[房主 QoL 改动](../../docs/design.md#房主-qol)的开发包验收 T62。按[准备和运行](#准备和运行)设置 `$package`，两局共用三份副本。第一局房主当厨师，第二局第一名客机当厨师。[预设](door.ini.example)用魔术师和普通鼠区分两只鼠，全程不发动职业技能。

~~~powershell
$door = Join-Path .artifacts ("door-" + [guid]::NewGuid().ToString("N"))
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Door -Package $package -Destination $door
./tests/RatLab.LocalTrio/run.ps1 -Scenario Door -Destination $door -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Door -Destination $door -Run
~~~

[探针](Door.cs)让魔术师死亡，确认原玩家控制了幽灵，另一只鼠仍活着。每局在厨房西门依次走三趟。

1. **空手直走（`straight`）**。幽灵先开一条缝再关门。厨师用移动输入抵住门板，松开方向键，等位置同步后推门。幽灵在门扇转动中（`n=4`）、门开稳且厨师还没起步时（`n=10`）各试关一次。厨师退回后再沿直线走近，幽灵试关一次（`n=5`），在厨师停留门槛时再连关两次（`n=6、7`）。这五次房主都应拦住。
2. **不停步穿门（`swing`）**。厨师刚走过门槛、门扇仍能扫到他时，幽灵试关一次（`n=9`）。房主应拦住这次请求。按厨师半径和这扇门的宽度，房主收包时厨师中心越过门槛的距离应大于 0.40 米且不超过 1.20 米。[移动记录](DoorMoves.cs)另查厨师有没有停步、倒退或单步位移异常。
3. **抱鼠斜穿（`carry`）**。厨师抱住活鼠，从另一侧斜着走回来。幽灵开缝、关门再留缝，厨师把门从原版小开角度 35° 推至全开 90°。复核转门、接近和门槛上的四次关门（`n=4..7`），房主都应拦住，活鼠应始终在厨师手里。

每趟走完，三端都要确认厨师越过门槛的距离超过门宽加厨师半径（合计 1.60 米）。这时幽灵再关一次（`n=8`），应能关上。[日志检查](Check-DoorEvidence.ps1)对照发出的请求、房主处理结果和三端门扇的目标角度及实际误差。

单独运行 `./tests/RatLab.LocalTrio/Test-DoorEvidence.ps1` 检查合成日志。另传 `-Destination $door -Token <该轮代号>` 可复查实测日志。脚本安排起点和朝向，指定交互目标后调用原版 `StartInteract`。真人用键鼠或手柄瞄准、按键，多只幽灵轮流操作和跨电脑联机还需另测。

## 预订牌争抢

按[对局计划 Q5、Q5a](../../docs/playtest.md#可以推翻错误实现的场景)核对。两局用同一组进程。第一局房主当厨师，第二局第一名客机当厨师。鼠方是一名魔术师和一只普通鼠。

~~~powershell
$sign = Join-Path .artifacts ("sign-" + [guid]::NewGuid().ToString("N"))
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Sign -Package $package -Destination $sign
./tests/RatLab.LocalTrio/run.ps1 -Scenario Sign -Destination $sign -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Sign -Destination $sign -Run
~~~

[探针](Sign.cs)关闭任务异化，在原版抽题时把预订牌和戒指排在最前。先把鼠和无主物品摆在空地。两只鼠约好同时发送各自的原版拾取请求，由房主实际收到的顺序决定首个请求。另一只鼠尝试放牌。随后魔术师持牌按 F，检查两鼠交换落点，牌留在原地。普通鼠重新叼牌后，魔术师补发一次旧放手。

客机鼠还会在同一帧连续发起两次原版交互。先拿牌，未收到持牌确认时再拿地上的奶酪，另试碰队友叼着的戒指。放牌后应能再拿奶酪。[日志检查](Check-SignEvidence.ps1)对照房主收到的顺序、两只鼠的持物、三件原物的持有人和网络所有者。争牌、旧放手和两种连续交互后都让两鼠靠自己的移动输入走一段，三端分别量水平位移。

这组脚本指定交互目标和请求顺序。它不覆盖真人瞄准、自然延迟、被抱或失去控制权后才到达的请求、过管和跨电脑联机。单独运行 `./tests/RatLab.LocalTrio/Test-SignEvidence.ps1` 检查合成日志。复查实测时另传 `-Destination $sign -Token <该轮代号>`，只在副本上改坏记录。

## 中途加入

按下面的命令准备一次，依次启动四次。每次都用原生大厅、同机回环连接及本轮独立日志。`-JoinMode` 默认是 `Roles`。

~~~powershell
$target = "./.artifacts/late-join"
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario LateJoin -Package $package -Destination $target
foreach ($mode in "Roles","Tasks","Map","Stock") {
    ./tests/RatLab.LocalTrio/run.ps1 -Scenario LateJoin -JoinMode $mode -Destination $target -Run
}
~~~

房主当厨师，第一名客机当鼠。两端确认角色、开局名单和玩法一致后，第三名玩家才从标题画面发起连接。只开职业、只开任务、只手选失重厅（`Room = 17`，房型 26）时，检查房主拒绝和客机原生弹窗，返厅再连。全关且保持原图时，第三人应能以原版幽灵进入。四组都要在两端看到原厨师和原鼠各自行走至少 12 厘米，返厅后三人都能控制角色。

复查同一轮的三份日志用 `Check-LateJoinEvidence.ps1 -Destination $target -JoinMode $mode -Token <本轮代号>`。另测已获准但加载未完成的玩家，以及跨电脑 Steam 加入。

## 通灵师还魂与送笼

按下文设置 `$package` 和游戏路径。房主担任循声者，两个客机随机分到通灵师和普通鼠。[本场房规](spirit.ini.example)关闭 `CageCheck`，四次救援专门核对原生开门、计分和饥饿倍率。一局内轮流死亡，始终有另一只活鼠在笼外。

~~~powershell
$spirit = './.artifacts/trio-spirit'
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Spirit -Package $package -Destination $spirit
./tests/RatLab.LocalTrio/run.ps1 -Scenario Spirit -Destination $spirit -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Spirit -Destination $spirit -Run
~~~

- [原生法阵](SpiritRitual.cs)用现成打火机点亮五支蜡烛。普通鼠两次复活各留下一具原尸。通灵师第二次死亡时再用法阵，三端确认次数依次从 3 减到 0。
- [首死还魂](Spirit.cs)先让通灵师的原版幽灵靠近自己的尸体，再靠近普通鼠留下的尸体。本人按 F 后，房主应只收到一条通灵师的 `Press` 请求。三端核对原幽灵和借用的尸体退场、原主新鼠仍在、通灵师新身体归属及位置。准备好另一具队友尸体后，再次死亡的通灵师按 F 应保持普通幽灵状态，房主不能再收到请求。
- 厨师在普通鼠用法阵、通灵师借尸的前后各送笼一次。送笼计分对每人都从 1 增至 2，每条命首次入笼的饥饿倍率仍应为 2。核对个人帧、笼内提示、实际饱食度消耗和同伴开门计分。
- 探针只布置各端拥有的身体，调用原生拿取、送笼、开门、死亡和法阵交互，通过游戏输入查询提供 F。未测人工瞄准、自然死亡原因或跨机延迟。运行结束自动[核对三端证据](Check-SpiritEvidence.ps1)，另有[合成正反例](Test-SpiritEvidence.ps1)。

## 披物和碗分身

按下文设置 `$package` 和游戏路径。仅此场景使用[这份房规](props.ini.example)。房主只开傀儡师、欺诈师和循声者，两个鼠职按原抽签分配，保留相同的三条连接。第一局房主当厨师，第二局换客机 one 当厨师。两局各检查以下两段。

~~~powershell
$props = './.artifacts/trio-props'
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Props -Package $package -Destination $props
./tests/RatLab.LocalTrio/run.ps1 -Scenario Props -Destination $props -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Props -Destination $props -Run
~~~

- [披物与交接](Props.cs)将餐厅里的一块三角奶酪放在鼠眼前。队友在左侧 0.22 米处，准星对准奶酪。按 F 应披上奶酪。客机发动时房主应只收到一次傀儡师的 `Press` 请求。三端检查同一件物品、原生双向持有、网络所有者、配对帧、鼠身隐藏和移动跟随。先试穿戴者按 E，再由厨师瞄准按 E。厨师拿到原物，只有傀儡师获两秒加速。厨师放下后检查物权和碰撞恢复。
- [碗分身](PropsBowls.cs)用餐厅里原有的碗。欺诈师按 E 入碗、按两次 F。核对同一条分身事件、唯一占用关系和冷却。开发版（未发布）的 `BOWL_SIX` 指 1 只真碗和 5 只假碗（`meshes=5`）。检查 6 只碗是否排成正六边形、相邻位置是否交替镜像。厨师揭开真碗时，5 只假碗应立刻消失。放下碗后再抓走原鼠，核对双向抓持和返厅清理。
- 探针设置起点和视角，向原版输入查询提供按键和移动信号。角色、物品与分身均由正式玩法处理。检查模型与碰撞状态，未核对最终像素或跨机手感。运行结束自动调用[三端日志核对](Check-PropsEvidence.ps1)。合成正反例见 [Test-PropsEvidence.ps1](Test-PropsEvidence.ps1)。

## 塔罗与猜碗

按下文设置 `$package` 和游戏路径。用[房主配置](cards.ini.example)只开塔罗师和赌徒，两只鼠由真实抽签分配为塔罗师和普通鼠。第一局房主当厨师，第二局保留连接，改由客机 one 当厨师。房主保留新配置的搬空笼默认开关。两局的角色、身体与局号按[同一流程](TwoRounds.cs)复核。

~~~powershell
$cards = './.artifacts/trio-cards'
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Cards -Package $package -Destination $cards
./tests/RatLab.LocalTrio/run.ps1 -Scenario Cards -Destination $cards -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Cards -Destination $cards -Run
~~~

- [塔罗](CardsTarot.cs)让普通鼠先吃一块奶酪，再叼另一块。塔罗师贴近队友（两鼠中心相距 0.22 米，代抽上限 0.25 米），对准鼠身按 F。探针在两局都预先选择随机状态，随后由游戏抽牌、结算、发送和显示，结束后恢复随机状态。首局用 4～7 号票抽到愚者，假面从其余 14 张牌中选到死神。8、9 号票属于天使，不能用于这次抽牌。两只鼠必须先看到死神，再看到愚者。确认原鼠都活着、没有入笼，饱食度和手中物品保持不变。第二局用 57～68 号票抽到恋人。标题为“恋人 · 平分饱食度”，下面两行依次是受牌鼠和搭档，当事鼠自己那行写“你”，另一行写对方的名字。末行写是谁抽的。本场受牌鼠原先更饱，看到“平分后你少了 N 点”，塔罗师看到“平分后你多了 N 点”。N 为实际变化的绝对值，不带正负号或百分号。每局核对同一份结果、牌名、效果和牌面网格，冷却内再按 F 不重抽。
- 两局都要求厨师收不到塔罗消息，换边和返厅也不留下牌面。房主当厨师时核对本机收件回调，客机当厨师时另查实际入站数据。这两张牌都不应触发警报。两局均为一厨两只普通鼠方玩家，不能直接观察第三方鼠或幽灵。离线样本另核对三种文案边界。变化舍入为零时，当事人看到“你和对方现在一样饱”。旁观者只看见两只鼠的名字和“现在一样饱”，没有点数。愚者假翻恋人时仍显示普通牌名“恋人”，效果行留空。
- [赌徒预警](CardsRing.cs)在三端核对半径 6 米、持续半秒的地圈。只有当时可被抽中的本机鼠收到感叹号和一次圈心提示音。塔罗师跑出圈后图标隐藏。圈外鼠、管口内的鼠、藏在碗下的鼠和厨师都不收到警报。收圈未抽中时没有暂离牌。核对厨师从收圈起冷却本局猜碗冷却的六分之一（本预设 30 秒，空圈 5 秒），等冷却结束再放圈。探针检查原版标记和 FMOD 实例创建，静音运行不验证实际听感。
- [猜碗](CardsBowls.cs)从两只鼠各叼一件食物开始。厨师按冲刺键，两只鼠均收到预警，三端根据谁实际松口识别对手。厨师冷却 30 秒。只有厨师和入局鼠进入备餐间。两人各自报告入场完成，房主核对[远端确认](Cards.cs)的发件人和回合。仅入局鼠的准备通知带答案。核对鼠端按厨师视角显示左、中、右位置和碗号，碗下第三人称使用普通鼠静止时的第一人称视野角。旁观者继续在餐厅持物，不收猜碗通知。原版会同步真碗的占用与物权，验收分别检查游戏画面提示、专用消息和原生状态。
- 第一局在准备时保持向右输入，确认入碗后先提示松键，鼠和碗都静止。松键后应显示“你被赌徒选中了，别暴露你在哪个碗下”。第二局用无方向输入入碗作对照。三端都记录盲选状态后，厨师侧的测试代码才读取入局鼠记录的碗号，安排首局揭错、第二局揭对。[实物操作](CardsPhysical.cs)让鼠端通过游戏输入系统按 D，在三端核对其带动原碗且另外两碗静止。两端的准备时限仍为 5 秒，准备完成后才开始揭碗计时。厨师走近后用原生准星瞄准，在默认 6 秒内按 E 揭碗。第二局还须等厨师放下碗，再在 2 秒内按 E 抓住原鼠。逐端确认未被抓的人回到原位、抓持双方保持原版关系、三碗与布景回收、松手后玩家能走动。
- [日志核对](Check-CardsEvidence.ps1)自动比对本轮三份记录。另用 [Test-CardsEvidence.ps1](Test-CardsEvidence.ps1) 跑合成正反例。探针提供输入信号并摆放起点，未验证实体按键、玩家猜测、最终像素或跨机延迟。

## 天使与复活

按下文设好 `$package` 和游戏目录。本场使用 [Angel 探针](Angel.cs) 与[独立预设](angel.ini.example)，只加载完整包里的四个正式插件。房主先当循声者，保留连接后由客机 one 当厨师。每局另两人抽到一名塔罗师和一名普通鼠。

~~~powershell
$angel = './.artifacts/trio-angel'
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Angel -Package $package -Destination $angel
./tests/RatLab.LocalTrio/run.ps1 -Scenario Angel -Destination $angel -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Angel -Destination $angel -Run
~~~

- 每局塔罗师空手自抽。两局都先选中天使票号 8 或 9，第一局同时选定重抽的随机输入。每局只按一次 F，由正式插件抽牌、结算、发包和显示。抽牌后恢复随机状态。
- 第一局没有死亡队友。排除天使和愚者后，在剩余 94 票里重抽第 6～11 号票（从 0 起算），直接结算太阳。核对房主实际两次选票、被排除的牌和结算前后饱食度。塔罗师回满，队友不变。两鼠只看到一次太阳，不显示天使或愚者，也不生成新身体。第二局普通鼠经原生死亡流程生成幽灵。两端及房主观察原尸停控、幽灵由原主人控制并移动，停在与原尸、法阵相隔至少一米的地面上。
- 第二局核对原生复活调用一次，旧幽灵消失，旧尸仍在。新鼠在幽灵位置水平 30 厘米内出现，由原连接独自控制，三个端点都要看到它在本人输入下移动。独立核对三人的原版计分、餐厅星数和五盏未点亮的灯。原版法阵每局全队共享 3 次，天使复活后仍应剩 3 次。点亮法阵复活的对照见 [Spirit](#通灵师还魂与送笼)。
- [核验器](Check-AngelEvidence.ps1)区分房主发送、各端接收和实际显示。两鼠各收一份结果，厨师不收。第二局结果中的 `Partner` 须为实际复活的新鼠网络编号。两只鼠的 `angelCanvas` 都须显示实际复活者和抽牌的塔罗师，本人那行写“你”，`angelCard` 须记录 `view=rat`。只在旧幽灵上出现、没有显示或把旧尸编号写进结果均判失败。换局和断开后清理身份与牌面。另用 [Test-AngelEvidence.ps1](Test-AngelEvidence.ps1) 做离线反例检查。

## 塔罗师首死抽牌

使用当前版本完整包和新的副本目录。正式插件仍是包中的四个 DLL。[独立预设](lastdraw.ini.example)只开塔罗师和循声者。房主将 `[Tarot] Angel` 设为 5，`[tarot] cooldown` 设为 10 秒，方便等完一次冷却。沿用两局换厨流程，房主先当厨师，第二局由客机 one 当厨师，两个鼠席按原生抽签分配。

~~~powershell
$last = './.artifacts/trio-lastdraw'
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario LastDraw -Package $package -Destination $last
./tests/RatLab.LocalTrio/run.ps1 -Scenario LastDraw -Destination $last -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario LastDraw -Destination $last -Run
~~~

- [探针](LastDraw.cs)通过原生死亡流程生成塔罗师的幽灵，核对原身停控、幽灵所有权和「翻牌自救」提示。普通鼠先从自己的连接发一次无权请求，塔罗师的资格必须保留。
- 仅本场让 Unity 输入系统处理 F 键的按下和松开，检查游戏读取的按键、房主实际收到的请求和个人帧。塔罗师已迁至职业接口，首死抽牌、抢先请求和事后重发均走 `Press` 请求（`Session.Wire.Press`）。日志里的 `bytes` 是远端请求的长度，房主本人走本地分发，记为 0。
- 探针只预选随机状态。开局天使概率为 5%，票从 0 计。第一局取 5 号票，先看到天使假面，再翻成愚者。玩家继续控制原幽灵，冷却内重发无效。等「翻牌自救」再次出现，按 F 抽到 4 号票的天使。第二局第一次就抽到 4 号票。两局都由原生复活把本人变回活鼠。核对新鼠在幽灵位置水平 30 厘米内、没有卡进实体，并且三端看到本人移动。
- 两局都要求鼠方看见自己的实际牌面与塔罗师姓名，厨师不收牌。核对结果里的原幽灵编号、复活新身编号与实际控制对象。两局都在复活后重发自救请求，确认房主拒绝。再让新鼠真正死亡，第二次死亡的幽灵按 F 不能再发抽牌请求。分数、星数和原法阵的 3 次使用机会均应保留，换局和断开后检查清场。
- [核验器](Check-LastDrawEvidence.ps1)与[合成回归](Test-LastDrawEvidence.ps1)分别检查三端记录和错误样本。这个场景检查指定票号的边界，不估算随机分布，也不验证实体键盘或跨机延迟。

## 开笼与治疗

[Care 预设](care.ini.example)开启职业、鼠夹与开笼时机判定，关闭任务异化。只打一局，由房主当循声者，客机塔罗师作为伤鼠，普通鼠作为助手。

~~~powershell
$care = './.artifacts/trio-care'
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Care -Package $package -Destination $care
./tests/RatLab.LocalTrio/run.ps1 -Scenario Care -Destination $care -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Care -Destination $care -Run
~~~

- [开笼](Care.cs)先经原生抓持和送笼。笼内客机按住 E 填一格数独，移开准星时不会接着钻缝。松手重按，读到一半取消。房主应只收到本人的一次开始和一次取消。满条后的随机结果由[模拟场景](../RatLab.Smoke/CageSlipScenarios.cs)核对。接着助手按住 E 并提前按提示键，核对只有厨师收到笼门警报、进度继续、成功救援得一分。
- [拆夹与治疗](CareTraps.cs)让原版鼠夹碰撞触发眩晕。助手拆夹时早按。伤鼠长按 Q 自救到 40% 后松手，助手在一秒内按住 E 接力并早按。检查开笼上报、护理请求、两次痛叫事件及清场。
- [预警音](Care.cs)只统计 `TimingCheck.Step` 内调用 FMOD 的原生 `GameScreen.AlertSound`，核对音源与操作端的 `GameCamera` 同位。开笼、拆夹和自行包扎各在出题前 1～350 毫秒触发一次。接力不重响，厨师收到的笼门警报另计。静音下只检查调用，不验证真人听感。
- 实机日志交给 [Check-CareEvidence.ps1](Check-CareEvidence.ps1)，离线合成与反例见 [Test-CareEvidence.ps1](Test-CareEvidence.ps1)。两项新增场景的脚本检查均不能替代实际三端运行。

## 准备和运行

在仓库根目录使用 PowerShell 7、.NET 10 SDK 和原版 Build 27255890。先按[维护手册](../../docs/maintenance.md)准备加载器和本地游戏引用。把 `RATLAB_GAME_DIR` 指向游戏目录，或给准备命令加 `-GameDir`。完整包需与可信的 `SHA256SUMS.txt` 放在一起。

~~~powershell
. './tests/RatLab.LocalPair/Release.ps1'
$version = Get-RatLabVersion
$package = Join-Path './.artifacts/dist' (Get-RatLabReleaseName $version)
$target = "./.artifacts/trio-$version"
./tests/RatLab.LocalTrio/prepare.ps1 -Package $package -Destination $target
./tests/RatLab.LocalTrio/run.ps1 -Destination $target
./tests/RatLab.LocalTrio/run.ps1 -Destination $target -Run
~~~

**只有最后一条命令会启动游戏。** 默认行为与 `-CheckOnly` 相同。准备时另选一个尚不存在的目录，位于游戏目录外，且在仓库外或仓库的 `.artifacts` 下。预留三份原版游戏的空间。换包或更新探针后，使用新的目标目录。

- 准备脚本复用[双端准备与验标](../RatLab.LocalPair/README.md)，校验原版程序集、加载器、发行包摘要及四个插件。初次离线准备可加 `-LoaderArchive` 指定锁定版本的官方加载器原包。脚本只替换新副本中的双端探针，创建第三份副本，记录角色和关键文件摘要。正式插件仍从指定 ZIP 提取。
- 脚本若检测到已有游戏会退出。三端复用[回环传输](../RatLab.LocalPair/LoopbackTransport.cs)，只绑定 `127.0.0.1:27841`。隐藏批处理模式保留图形设备，使用低画质、低进程优先级、静音和 24 帧上限。
- [双端隔离](../RatLab.LocalPair/Isolation.cs)禁用 Steam 初始化、大厅、成就、帽子解锁和设置保存。[三端隔离](TrioIsolation.cs)让设置及存档的读取路径指向副本内不存在的目录。仅在进程内切换语言，保持语音广播关闭。
- 进程内限时 230 秒，外层看护 265 秒。中止时在目标目录创建空文件 `<运行代号>-abort`。脚本先通知正常退出，必要时只终止本次启动、路径仍匹配的进程。

## 判据

三端探针先核对 [踹机协议](../../docs/protocol.md#任务回退)和默认开关。所有场景的房主预设都显式关闭 `[Chef] TaskKick`，客机保留默认开启，用原有场景核对房主实际下发的功能位。三端检查功能位 `TaskKick = 128`，保留消息 `Kick = 22`、`KickCounts = 23`、`Kitchen = 24`，另核对 `SabotageSound = 25`（含包头 13 字节）。实际踹机另见[任务双端专项](../RatLab.GoalsPair/README.md)。

「全员职业」默认开启。Props 房主显式开启，其余场景的房主预设保留 `[Match] FillRoles = false`。客机的本地设置不影响房主分配。

**Local 的牧羊人是测试指定的。** 只勾牧羊人，以一厨两鼠开局。房主探针先检查正式抽签结果为普通厨师（`None`），再仅为本局指定牧羊人，等待正常的职业帧。`-Marks` 也走这一步。房主日志必须有一条同局的 `style-fixture` 记录，注明 `rats=2 enabled=Shepherd drawn=None fixed=Shepherd`，两名客机都不能出现这条记录。本场只检查已选牧羊人在还有两只鼠时的技能和同步。[入池规则](../RatLab.Tests/JobDrawTests.cs)另测。四人联机和玩家离开后的实机表现仍待验证。

1. 房主显式设置 `[Match] Enabled = true` 和 `Tasks = true`，开启任务点和法阵换位，显式设置 `RandomPhone = false`。三端的局次、角色、身体归属、布局和模块编号必须一致。开局前，房主等三端的 API 和 Advanced 版本核对通过。探针核对频道，并给每条消息核对种类、局次、长度和发送方向。本场用不到的种类一出现就判失败。客机收到首份个人状态和本局唯一一份开局数值后才进局。同版职业局默认启用 `CageCheck`。Local 开启任务，Cards 和 Props 关闭任务，这三种场景都要求个人状态里的 `Features` 在对局中为 16，关闭帧和返厅时清零。纯任务局不启用开笼判定。`CageMultiplier` 应为 0。房主关闭「鼠夹与受伤」（`[Match] Traps = false`），三端均须读到 `TrapMeters = −1`。本局无追猎者，追猎截止时间和档位为 0。两个鼠职由游戏和房主设置分配，客机次序可互换。探针只布置自己拥有的角色，模拟输入边沿。普通鼠端切换成英文，另两端保持简体中文。
2. 两鼠中心相距 0.22 米。傀儡师先看向侧面，预览不得选中身边的队友。转回准星对准队友的原版 `GunHitbox`，确认预览选中这只鼠后按 F。房主只收到一条 `Press`，目标是这只鼠。三端从[对局协议](../../docs/protocol.md)的个人状态恢复同一对身体。普通鼠不能独立移动、转向、冲刺或嘲讽，当前控制人和语音状态保持不变。傀儡师仍能移动和转向。
3. 傀儡师拥有端将本人视角转动 35°。以该端实际相机朝向为参照，在 0、0.2、0.5、1 秒附近记录真实采样时间、网络目标、原版插值和观战画面的角误差。普通鼠收到目标朝向后的下一帧画面误差须小于 1°，0.5 和 1 秒两次采样须小于 6°。房主仍保持厨师视角。
4. 只暂停普通鼠端接收进阶状态帧，保留原版网络。状态超过 1.6 秒后，本地控制和镜头应恢复。重新收包后应再次观战。房主直接对内层调用原版抓取 RPC，须只抓到外层。普通鼠恢复原生抱持第三人称视角，右下角 F 对应的动作应变为 `Struggle`。
5. 牧羊人按 Shift 策反后仍抱着同一只鼠。三端确认抓持关系与身体归属，厨师看到放手提示，内鬼仍可挣扎。厨师等原版允许放手后按 E，三端确认鼠已脱手且身份未变。此时内鬼可见 `Ping for chef` 和 `Costs 50% Fullness`，按 F 发送视角请求，进入[本局报点冷却](../../docs/design.md#牧羊人和内鬼)后恢复原生 `Taunt` 提示。房主必须只标出另一只可见鼠。两个客机均不得收到厨师的 Echo。内鬼本人的专用回显可另加下方检查。检查 HUD 文字和溢出标记，返回大厅并断开后验证会话、身份和绑定都已清除。

测试覆盖本机网络、实际组件和部分显示文字。丢帧由探针主动注入，抓取从原版 RPC 开始。Steam 邀请、跨机网络、真人瞄准、麦克风通话和最终显示像素仍需单独复核。

## 可选的内鬼报点回显

在运行命令上附加 `-Marks` 检查命中，再加 `-Miss` 可一并检查报空。两种运行都使用相同的回环隔离。

~~~powershell
./tests/RatLab.LocalTrio/run.ps1 -Destination $target -Run -Marks
./tests/RatLab.LocalTrio/run.ps1 -Destination $target -Run -Marks -Miss
~~~

首轮内鬼面向傀儡师按 F。房主核对收到视角请求时的饱食度与发出报点前的差值，须已扣掉满条的 50%，另一只鼠不扣。给牧羊人的 `Echo`（8 号）和给内鬼的 `MoleMark`（17 号）须指向同一只鼠、同一坐标、同一截止时间。只有内鬼客机收到 `MoleMark`，看到 `Pinged 1`。傀儡师短暂前进，两端标记留在原地。

加 `-Miss` 时，先等首轮[独立报点冷却](../../docs/design.md#主技能与报点冷却)自然走完。本场两鼠用 45 秒基准，厨师通用基准仍为 30 秒。内鬼饱食度不足时再按 F，只有它收到 `mole.hungry`，饱食度不扣，也没有标记、红眼、传送机会或新冷却。内鬼吃完一块场内即食奶酪，重新站位，转动第一人称镜头，确认另一只鼠在镜头后方时再按 F。报空也要扣费和进入冷却。内鬼看到 `Pinged your location.`，横移后两端标记仍在内鬼按键的位置。牧羊人看到的传送提示、叹号样式和提示音须与首轮一致。房主共收到三次请求，其中两次成功。

两次成功报点都按以下步骤检查。只加 `-Marks` 时只测首轮。

1. 三端核对内鬼红眼的 `Signal`，正文只有服务器截止时间。比较眼睛原材质与原版追击红眼材质，检查傀儡师端内鬼眼睛的渲染器已启用、物体处于活动状态且没有强制隐藏。内鬼本人的第一人称显隐仍由原版控制。
2. 三端都看到扣费后，房主厨师在 3 秒窗口内空手按冲刺键。此时内鬼饱食度已经不足 50%，厨师仍可传送。探针观察本机 `ShepherdJump`（16 号），核对落点在原报点周围的可用范围内、厨师面向原报点、成功后窗口关闭。厨师位移至少 45 厘米，内鬼在传送期间位移不超过 8 厘米，两个鼠端都不能收到 16 号消息。
3. 房主在落地动作和同步回执前后比较两只鼠的饱食度，不能再扣。两名客机各收到一条牧羊人的烟雾 `Signal`，起点和终点与厨师实际移动相符。三端检查烟雾与音效调用。厨师落地后红眼仍在，原时限到达才恢复此前的眼睛材质。等标记与个人提示消失，再进入下一步。

最后一次成功报点还在冷却时，内鬼吃完一块场内即食奶酪。三端确认饱食度恢复，房主与内鬼客机分别按服务器时间加剩余冷却，核对截止时间没有提前。取食由探针把内鬼放到奶酪旁边，再调用原版拾取和进食交互。吃完奶酪和传送会用到同一个烟雾音效。探针只在这块奶酪的 `SpawnSmokeClientRpc` 中单独计一次进食音效。探针不写饱食度、技能状态、效果包、冷却时间或视野判定。

本场没有客机厨师。接收端校验函数单独检查成功朝向在 [0, 360) 度内，受阻响应的朝向为 −1 且三个坐标均为零。静音运行只检查音效调用。材质和渲染器检查不能确认最终像素或玩家辨识度。活着时禁止换人、死亡或断线换人后的冷却继承另测。

日志检查器会自动识别报点记录。单独复核时可向 [Check-TrioEvidence.ps1](Check-TrioEvidence.ps1) 传入同样的 `-Marks` 和 `-Miss` 参数，拒绝缺少对应记录的日志。跨端核验见 [Check-Marks.ps1](Check-Marks.ps1)。

## 复核已有日志

启动时会打印运行代号。三个日志和同步标记都在目标目录，和 `trio.json` 一起保留在本机。下列命令只读取指定轮次，第二条在临时副本中逐项改错，验证错误样本会被拒绝。

~~~powershell
$token = '<运行代号>'
./tests/RatLab.LocalTrio/Check-TrioEvidence.ps1 -Destination $target -Token $token
./tests/RatLab.LocalTrio/Test-TrioEvidence.ps1 -Destination $target -Token $token
~~~
