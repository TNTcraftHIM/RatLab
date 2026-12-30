# 同机三端验收

用三个独立的 Windows x64 游戏副本进行普通对抗。默认场景中房主当厨师，两名客机分别控制傀儡师和普通鼠。可选的地图检查同时验证房主能看到已揭晓的任务，两名客机都收不到地图快照。

本项目只用于本机验收。解决方案、常规测试和发行包均不包含探针。只通过下列脚本运行，勿双击副本中的游戏程序，也不要把探针装到日常游戏中。

## 共用入口

[prepare.ps1](prepare.ps1) 和 [run.ps1](run.ps1) 共用同一个 `-Scenario` 参数，两次传入相同名称。默认场景为 `Local`。各专项目录的命令也会转到这两个脚本。请用同一份本版完整包和当前探针重新准备目标目录，复核时使用同一轮的三份日志。

| 场景 | 准备参数 | 运行时选项 | 验收内容 |
|---|---|---|---|
| Local | 可加 `-Maps` | 可加 `-Marks` 或 `-Marks -Miss` | 傀儡、内鬼报点和可选的地图快照 |
| [Cards](#塔罗与猜碗) | 单独准备三份副本 | 无 | 房主和客机轮流当赌徒，核对塔罗结算、私有通知与原生抓持 |
| [Cargo](#打包和门帘) | 单独准备三份副本 | 无 | 两局轮换厨师，核对原物换手和门帘碰撞 |
| [Rush](../RatLab.RushTrio/README.md) | 可加 `-GuestChef` | 自动选择厨师所在端的校验脚本 | 普通鼠和格斗家的拉扯、挣脱与追猎 |
| [Rooms](../RatLab.RoomsTrio/README.md) | 自动从完整包提取 MapLoader 和 Rooms | 无 | 原房重组、送笼和救援 |

仅检查编译时，给准备命令传入 `-BuildOnly` 并省略 `-Package`。此模式只写目标下的 `build`，不复制或启动游戏。实机准备从同一份六插件 ZIP 取出所需正式插件。

[项目文件](RatLab.LocalTrio.csproj) 按场景直接编译一套 `partial class TrioProbe`。共享部分包含进程隔离、回环连接、日志和退出。启用进阶玩法的场景再共用 [AdvancedRound.cs](AdvancedRound.cs)。新增同类场景时，在对应目录放入场景代码、房主配置和证据检查脚本，在项目文件及共用入口的可选场景列表登记名称。

## 塔罗与猜碗

按下文设置 `$package` 和游戏路径。用[房主配置](cards.ini.example)只开塔罗师和赌徒，两只鼠由真实抽签分配为塔罗师和普通鼠。第一局房主当厨师，第二局保留连接，改由客机 one 当厨师。两局的角色、身体与局号按[同一流程](TwoRounds.cs)复核。

~~~powershell
$cards = './.artifacts/trio-cards'
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Cards -Package $package -Destination $cards
./tests/RatLab.LocalTrio/run.ps1 -Scenario Cards -Destination $cards -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Cards -Destination $cards -Run
~~~

- [塔罗](CardsTarot.cs)让普通鼠先吃一块奶酪，再叼另一块。塔罗师对准队友按 F，房主照常抽牌。核对本次结算、两只鼠的私有翻牌窗口、厨师端无牌面、冷却内再按 F 不重抽。实际覆盖哪些牌以日志为准。
- [猜碗](CardsBowls.cs)时两只鼠各叼一件原物。厨师按冲刺键，三端依据实际松口的是谁识别对手。逐端核对[私信及按键](Cards.cs)、三只碗的提示、交互限制和场内原位置。只有入局鼠看到真碗。三个端都记录完盲选状态后，厨师探针才读该鼠记录下的碗号。第一局用数字键故意猜错，第二局用字母键猜中，并核对厨师实际抱住同一只鼠、原版松手以及恢复走动。
- [日志核对](Check-CardsEvidence.ps1)自动比对本轮三份记录。另用 [Test-CardsEvidence.ps1](Test-CardsEvidence.ps1) 跑合成正反例。探针提供输入信号并摆放起点，未验证实体按键、玩家猜测、最终像素或跨机延迟。

## 打包和门帘

在仓库根目录使用下节的 `$package` 和游戏路径设置。打包鼠和门童默认关闭。仅本专项的[房主配置](cargo.ini.example)显式开启两项，关闭其他职业和任务增强。客机沿用原有不同设置。

~~~powershell
$cargo = './.artifacts/trio-cargo'
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Cargo -Package $package -Destination $cargo
./tests/RatLab.LocalTrio/run.ps1 -Scenario Cargo -Destination $cargo -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Cargo -Destination $cargo -Run
~~~

[第一局](TwoRounds.cs)房主当厨师，第二局保持原连接，客机 one 当厨师。两只鼠由正式职业抽签决定谁是打包鼠。每局先查空手 F 被拒，再让两只鼠分别拾取[餐厅原物](CargoPack.cs)。打包期间核对厨师端的包裹模型、两端鼠眼里的原物、放下和转手之后的实际物权、碰撞体以及到期恢复。

[门帘](CargoCurtain.cs)先在厨房东门检查，再换北门。厨师本机触发冲刺键。鼠停在门槛再折返不应落帘，完整穿过才落帘。厨鼠各用自己的角色控制器从两侧撞帘，记录原生碰撞回调。第三端从门口发射线，三端比对门板编号与服务器截止时间。到期后让厨鼠分别穿过原门，并查返厅清理。

探针为拾取和过门设置起点，调用原生物品交互与开门请求，向原生输入方法提供 F 和冲刺键的按下信号。碰撞检查使用控制器小步移动。屏幕最终像素、实体按键、连续寻路和跨机延迟另验。运行结束自动调用[日志检查器](Check-CargoEvidence.ps1)。可独立运行 [Test-CargoEvidence.ps1](Test-CargoEvidence.ps1) 检查合成日志的正反例。

## 准备和运行

在仓库根目录使用 PowerShell 7、.NET 10 SDK 和原版 Build 27255890。先按[维护手册](../../docs/maintenance.md)准备加载器和本地游戏引用。把 `RATLAB_GAME_DIR` 指向游戏目录，或给准备命令加 `-GameDir`。完整包需与可信的 `SHA256SUMS.txt` 放在一起。

~~~powershell
. './tests/RatLab.LocalPair/Release.ps1'
$version = Get-RatLabVersion
$package = Join-Path './.artifacts/dist' (Get-RatLabReleaseName $version)
$target = "./.artifacts/trio-$version"
./tests/RatLab.LocalTrio/prepare.ps1 -Package $package -Destination $target -Maps
./tests/RatLab.LocalTrio/run.ps1 -Destination $target
./tests/RatLab.LocalTrio/run.ps1 -Destination $target -Run
~~~

**只有最后一条命令会启动游戏。** 默认行为与 `-CheckOnly` 相同。准备时另选一个尚不存在的目录，位于游戏目录外，且在仓库外或仓库的 `.artifacts` 下。预留三份原版游戏的空间。换包或更新探针后，使用新的目标目录。

- 准备脚本复用[双端准备与验标](../RatLab.LocalPair/README.md)，校验原版程序集、加载器、发行包摘要及四个插件。初次离线准备可加 `-LoaderArchive` 指定锁定版本的官方加载器原包。脚本只替换新副本中的双端探针，创建第三份副本，记录角色和关键文件摘要。正式插件仍从指定 ZIP 提取。
- `-Maps` 会额外从完整包中提取 [MapLoader](../../extensions/RatLab.MapLoader/)，并编译装入 MapNotes 测试扩展。省略该参数即可仅用四个正式插件和三端探针。
- 脚本若检测到已有游戏会退出。三端复用[回环传输](../RatLab.LocalPair/LoopbackTransport.cs)，只绑定 `127.0.0.1:27841`。隐藏批处理模式保留图形设备，使用低画质、低进程优先级、静音和 24 帧上限。
- [双端隔离](../RatLab.LocalPair/Isolation.cs)禁用 Steam 初始化、大厅、成就、帽子解锁和设置保存。[三端隔离](TrioIsolation.cs)让设置及存档的读取路径指向副本内不存在的目录。仅在进程内切换语言，保持语音广播关闭。
- 进程内限时 230 秒，外层看护 265 秒。中止时在目标目录创建空文件 `<运行代号>-abort`。脚本先通知正常退出，必要时只终止本次启动、路径仍匹配的进程。

## 判据

1. 房主显式设置 `[Match] Enabled = true` 和 `Tasks = true`，开启任务点和法阵换位，显式设置 `RandomPhone = false`。三端的局次、角色、身体归属、布局和模块编号必须一致。探针核对 `ratlab.advanced.v45` 频道、七种请求（操作、方向、报点、决斗、放逐报告、选碗、塔罗）及状态、事件和 29 字节视野消息的长度。本场状态包偏移 267 的 `Features` 为 0。房主关闭打包鼠和门童。检查两者的编号和五项参数，并核对含局次偏移 388、396、404 的 `PackUntil`、`CurtainUntil`、`CurtainDoor` 均为 0。房主关闭「鼠夹与受伤」（`[Match] Traps = false`），三端均须读到 `TrapMeters = −1`。本局无追猎者，追猎截止时间和档位为 0。角色由游戏和房主设置分配，客机次序可互换。探针只布置自己拥有的角色，模拟输入边沿。普通鼠端切换成英文，另两端保持简体中文。
2. 傀儡师按 F，三端从[协议 v45](../../docs/protocol.md)的 405 字节职业状态包恢复同一对身体。普通鼠不能独立移动、转向、冲刺或嘲讽，当前控制人和语音状态保持不变。傀儡师仍能移动和转向。
3. 傀儡师拥有端将本人视角转动 35°。以该端实际相机朝向为参照，在 0、0.2、0.5、1 秒附近记录真实采样时间、网络目标、原版插值和观战画面的角误差。普通鼠收到目标朝向后的下一帧画面误差须小于 1°，0.5 和 1 秒两次采样须小于 6°。房主仍保持厨师视角。
4. 只暂停普通鼠端接收进阶状态帧，保留原版网络。状态超过 1.6 秒后，本地控制和镜头应恢复。重新收包后应再次观战。房主直接对内层调用原版抓取 RPC，须只抓到外层。普通鼠恢复原生抱持第三人称视角，右下角 F 对应的动作应变为 `Struggle`。
5. 牧羊人策反并放走外层。内鬼鼠可见 `Ping for chef`，按 F 发送 32 字节视角请求，进入个人冷却后恢复原生 `Taunt` 提示。房主必须只标出另一只可见鼠。两个客机均不得收到厨师的 Echo。内鬼本人的专用回显可另加下方检查。检查 HUD 文字和溢出标记，返回大厅并断开后验证会话、身份和绑定都已清除。
6. 启用地图扩展时，对每名客机各运行一次 [Check-MapNotes.ps1](../../extensions/RatLab.MapLoader/Example/Check-MapNotes.ps1)，核对房主的地标、交互物、两项已揭晓任务，以及返回大厅时的撤回记录。

测试覆盖本机网络、实际组件和部分显示文字。丢帧由探针主动注入，抓取从原版 RPC 开始。Steam 邀请、跨机网络、真人瞄准、麦克风通话和最终显示像素仍需单独复核。

## 可选的内鬼报点回显

在运行命令上附加 `-Marks` 检查命中，再加 `-Miss` 可一并检查报空。两种运行都使用相同的回环隔离。

~~~powershell
./tests/RatLab.LocalTrio/run.ps1 -Destination $target -Run -Marks
./tests/RatLab.LocalTrio/run.ps1 -Destination $target -Run -Marks -Miss
~~~

内鬼按 F 报点后，房主核对发给厨师的 `Echo`（8 号）与发给内鬼的 `MoleMark`（17 号）。两者的目标、位置和截止时间必须相同，本场标记持续 3 秒。只有内鬼客机能收到 40 字节的 `MoleMark`，看到 `Marked` 和目标的原生昵称。目标鼠短暂前进后，两端标记仍在报点原位，目标鼠自身不能收到报点。

房主厨师在 3 秒窗口内空手按冲刺键。探针观察本机 `ShepherdJump`（16 号），核对落点在原报点周围的可用范围内、厨师面向原报点、成功后窗口关闭。三端分别检查厨师位移至少 45 厘米、内鬼位移不超过 8 厘米，两个鼠端都不能收到 16 号消息。随后等待图标与昵称自然消失。此场没有客机厨师，另外只对接收端校验函数检查边界，成功朝向须在 [0, 360) 度内，受阻响应要求朝向 −1 且三个坐标都为零。

第二种运行还会等待 30 秒自然冷却。内鬼将第一人称镜头转向目标背后，确认目标已离开视野再按一次 F。只允许内鬼看到 `No rats in sight`。这一份回显的身体编号必须属于内鬼，坐标为零，不能产生新的厨师标记或传送窗口。测试不注入技能状态、效果包、冷却时间或视野判定。

日志检查器会自动识别报点记录。单独复核时可向 [Check-TrioEvidence.ps1](Check-TrioEvidence.ps1) 传入同样的 `-Marks` 和 `-Miss` 参数，拒绝缺少对应记录的日志。跨端核验见 [Check-Marks.ps1](Check-Marks.ps1)。

## 复核已有日志

启动时会打印运行代号。三个日志和同步标记都在目标目录，和 `trio.json` 一起保留在本机。下列命令只读取指定轮次，第二条在临时副本中逐项改错，验证错误样本会被拒绝。

~~~powershell
$token = '<运行代号>'
./tests/RatLab.LocalTrio/Check-TrioEvidence.ps1 -Destination $target -Token $token
./tests/RatLab.LocalTrio/Test-TrioEvidence.ps1 -Destination $target -Token $token
~~~
