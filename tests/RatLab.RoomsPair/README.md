# v24 地图与进阶捷径双端探针

仅用于 Windows x64 上的独立游戏副本。两端检查地图频道 `ratlab.rooms.7.0.0.24` 和进阶频道 `ratlab.advanced.v24`。房主自带图的提议在 6 字节头后附布局内容，其余提议仍为 6 字节。房主配置 `Match` 下的 `Mode`、`Room`、`Layout`、`Drawing`。通常客机保持这四项为 0，进阶捷径的对照局故意让客机选原房重组，验证房主的设置生效。缺少 Rooms 的客机另用 missing 副本。探针仅在隔离副本内准备测试文件，不操作正式游戏、存档或成就。

## 准备与复跑

以下命令在仓库根目录运行。使用 PowerShell 7、.NET SDK 10、原版 Build 27255890。将 `RatLab-v24-Update.zip`、`RatLab-v24-WithMaps-Update.zip` 和同批次的 `SHA256SUMS.txt` 放在同一目录。首次离线准备需要锁定版 BepInEx 压缩包，游戏路径可用 `RATLAB_GAME_DIR` 指定。

~~~powershell
$target = './.artifacts/rooms-pair'
$pair = './tests/RatLab.RoomsPair'
$package = './.artifacts/dist/RatLab-v24-Update.zip'
& "$pair/prepare.ps1" -Package $package -CheckPackage
& "$pair/prepare.ps1" -Package $package -Destination $target
& "$pair/run.ps1" -Destination $target -Scenario Interrupt -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Interrupt -Run
& "$pair/run.ps1" -Destination $target -Scenario PlayerMaps -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario PlayerMaps -Run
& "$pair/run.ps1" -Destination $target -Scenario GuestMap -Run
& "$pair/run.ps1" -Destination $target -Scenario MissingGuestMap -Run
& "$pair/run.ps1" -Destination $target -Scenario Drawings -Run
& "$pair/run.ps1" -Destination $target -Scenario MissingDrawing -Run
& "$pair/run.ps1" -Destination $target -Scenario Combo -Run
& "$pair/run.ps1" -Destination $target -Scenario ComboMissing -Run
& "$pair/run.ps1" -Destination $target -Scenario E1 -Run
& "$pair/run.ps1" -Destination $target -Scenario CaptureD -Run
~~~

准备目录必须是新目录，位于仓库外或仓库的 `.artifacts` 下，需保留三份独立副本的空间。`-CheckPackage` 仅验证两包摘要、六插件清单及四个共有插件的字节是否相同，无需游戏。准备副本时复用 LocalPair 的游戏与加载器检查，从六件包直接取 Rooms 和 MapLoader，仅在本地编译测试探针。主机 host 和客机 one 都装六个正式插件，缺件客机 missing 少装 Rooms。更换插件或探针后重新准备。运行前校验清单和副本文件，只有显式传入 `-Run` 时才会启动两个隔离进程。

| 场景 | 内容 |
| --- | --- |
| E1、E0 | 双环厨房。每个场景一局，便于失败后单独复跑。 |
| A0、A1 至 F0、F1 | 任一布局和铃位的一局。A 交错厨房、B 并排厨房、C 双厨换向、D 交错库房、E 双环厨房、F 鼠道厨房。1 是货架铃位、普通主题，0 是茶几铃位、节日主题。F 只手选。 |
| Remix | 同一组主客连续 E1 和 E0，换边并更换任务完成顺序。 |
| Matrix | 每局重新启动两个进程。先 E1 和 E0，然后 A、B、C、D、F 各两个铃位。失败后可指定单一场次复跑。 |
| Reconnect | E1 进入对局、核对初始食物后，房主从进行中断开。双方回到主菜单并检查状态清理。同一批进程重开房，确认消息管理器已替换，再完整完成 E0。 |
| Bad / BadDrop | 房主选择自带图并放入一份无效的 `Practice.room`。双方都没有地图提议。加载中分别请求返厅或断开重连。 |
| Return / Drop | 房主指定码头。两端都看到 1000001 的提议后，在建图前分别请求返厅或断开重连。 |
| Interrupt | 依次独立运行 Bad、BadDrop、Return、Drop。每项都要在同一组进程再开一局普通餐厅。 |
| CaptureD / CaptureE / CaptureF | 分别跑 D1 货架下、E0 和 F1 警报旁。厨师从出生点步行拦截、瞄准抓鼠、抱鼠过门、投笼，验证原版鼠全被捕终局。E 由客机当厨师。每种用例会交换角色再开一局普通餐厅，核验原机关、出生点及计分回收。 |
| Capture | 依次独立执行 CaptureD、CaptureE、CaptureF。 |
| CaptureOpen | D1 的鼠先走到空笼门口，按原生交互键等待开锁和自动回关，再走到货架下进行完整抓捕。 |
| CaptureDrop | E0 的厨师在抓鼠后先主动松手，待鼠重新落地走回警报器，再次瞄准、抓鼠并完成送笼。 |
| MissingRemix | 房主请求 E1，客机缺少 Rooms。须回退普通四星餐厅、原位机关和五张候选卡。 |
| AdvancedConflict | 房主同时选 E1 和进阶，禁止地图提议，要求双方进入同一有效进阶局，地图扩展不生效。 |
| Combo | 同组主客连续四局。进阶开启时先走备货间，再两次走值班室，最后关闭进阶和捷径复核普通餐厅。检验鼠厨角色、两门通行、电视与纸签换位、服务铃位置及一次原生计分。 |
| ComboMissing | 客机没有 Rooms。捷径提议回退，进阶玩法继续生效。第二局回普通餐厅。 |
| Drawings | 同一组主客依次进入码头、双闸回廊和折返廊。房主依次选 `Drawing` 1、2、3。客机保持 0。第二局交换鼠厨，先开水再按铃，第三局换回。 |
| GuestMap | 连续四局。第一局缺文件回原餐厅。第二局加载 168 字节的手绘图，第三局加载另一张恰好 1024 字节的图。两局都在发出提议后立即替换房主文件。第四局拒绝 1025 字节文件，全员回原餐厅。 |
| MissingGuestMap | 房主有有效文件，客机缺少 Rooms。确认没有收到同版回执时，全员保留原餐厅。 |
| PlayerMaps | 两局均加载玩家地图。第一局房主用 ScreenedHatch，客机留着 SplitDining。第二局交换两份文件和鼠厨身份。核对客机实际解码的原文字节、自己的文件、门洞、两项原生计分和返厅恢复。 |
| MissingDrawing | 房主选码头，客机缺少 Rooms。两端都应保留原餐厅、四星、五张候选卡和原位机关。 |
| Trial | 顺序执行 Remix、MissingRemix、AdvancedConflict 和 Reconnect。 |
| Both、Missing、All | 保留旧的拼房、餐厅捷径、普通餐厅恢复和缺件回退检查。Both 五局，Missing 两局，默认 All 只顺跑这两组。 |

所有进程用副屏、静音、隐藏批处理、低优先级、24 帧上限以及 `127.0.0.1:27841`。沿用 LocalPair 和 TrioIsolation 的平台、语音、存档、输入与奖励隔离。若发现已打开的游戏则停止。单组内部限时 420 秒，外部看护 455 秒。中断时可在副本父目录放置空文件 `<运行代号>-abort`。仅对本次创建且路径仍匹配的进程执行超时清理。

## 证据含义

[加载中断](Interrupt.cs)使用原版加载画面。两端都要在原大厅观察到画布上的遮罩实际启用，且地图尚未开始建造。房主收到两份原生就绪回执后，趁一秒额外等待还未结束，直接调用原生 `ReturnToLobbyServerRpc` 或 `DisconnectAndRestart(false)`。探针不改加载标记、不延长倒计时。返厅调用用来检查中断路径，不代表加载界面有返厅按钮。

返厅场次检查大厅场景已重新载入、连接未更换。断线场次检查已进入标题画面，再重连验证消息管理器已更换。两端等待超过原定加载窗口之后复查遮罩、等待名单和地图对象是否已清理。随后交换角色，进入关闭地图和进阶的普通四星餐厅，检查双方本地角色均可操作。错过窗口、残留遮罩或第二局无法操作都会失败。

内置拼房、房主自带图、原房重组和进阶捷径都要等待建图回执。两端必须在原生加载遮罩仍显示、建图已放行时，观察到本地角色仍无法控制。遮罩消失后，同一端必须恢复原生控制。随机拼房、普通捷径和未启用地图的回退局沿用原版流程。

[进阶捷径](Combo.cs) 固定侦察鼠和听声厨师，关闭扩充任务池。第一局沿用进阶自然抽签，第二、三局让房主分别选择现有主表的第 68 行和第 5 行，保留原法阵编号。检查电视移走或留在办公室时的通路、线索、任务卡、角色归属和网络同步。服务铃归进阶模块管理。为了每局看见任务卡，探针把铃放进首批明牌。鼠会在门前定位一次，之后沿通道[连续走过两道门](ComboWalk.cs)。第二局另行定位到铃旁验证原生计分，不能由此推断从通道出口到铃的全程寻路。第四局回普通餐厅。

抓捕分支见 [Capture.cs](Capture.cs)、[Carry.cs](Carry.cs) 和 [CaptureEvidence.ps1](CaptureEvidence.ps1)。只以手柄视角、走路轴和 Use 按键驱动本机拥有的角色。交互候选由原游戏的镜头检测产生。双端记录持有双方、送笼行走、穿过的门数与鼠跟手情况，并要求原生笼状态、厨师抓捕数和鼠被关次数均正确。D 选择货架下方的接近位，无跳架验证。E 走三门，F 让鼠走中间鼠道，厨师抱鼠绕外围四门。单鼠关笼满两秒会触发厨胜，因此开空笼和松手用例不能代替有同伴救援的三人实测。

单独运行 `Test-DrawingsEvidence.ps1`、`Test-ComboEvidence.ps1`、`Test-RoomsEvidence.ps1`、`Test-RemixEvidence.ps1`，向各脚本传入 `-Destination ./.artifacts` 可离线检验日志检查器。抓捕组另加 `-CaptureOnly` 调用 `Test-RemixEvidence.ps1`。合成记录与实机证据分开保存。

1. [场景控制](Scenarios.cs)只在有指定铃位的测试中对房主的 `RemixPlan.Select` 返回值施加测试选择，保留实际布局、主题和正式协商。房主检查 6 字节协议的配置和实际提议。两端各自核对种子、布局、主题、铃位、建图回执、加载遮罩与活动状态。房主应收到 2 份建图确认，客机应看到本地 1 份。
2. [地图与计分](Remix.cs)逐端核对原版身体、笼、铃、警报器的网络编号、预期位置、卡片、短清单、玩家名和任务完成通知。第一局由客机当鼠，先按铃再按警报。第二局由房主当鼠，反过来完成。两任务各 1 分，原版计分屏确认鼠胜。
3. [中间通道](Middle.cs)对 E 和 F 注入原版移动轴输入，从出生点走到西厨，再向东越过中心 (48, 1, 48)，最后到东厨。控制端采样逐物理帧移动、脚下高度和交点，另一端独立记录远端位置。E 中门允许 0.22 米横向误差，F 鼠道要求不超过 0.067 米。
4. [食物](Meals.cs)检查场上 1–4 件原生食物、各自网络编号、服务器初始所有权、门边位置和跨端偏差。只使用现有可供鼠食用的食物。拾取后双方确认所有权移交，等原版计时与销毁，鼠的进食计数加 1，任务分和星数不变。
5. 完成中间通道后，探针把鼠定位到食物和机关旁，核实站位和交互条件，再调用原版 `StartInteract`。警报器需要题面数字、屏幕显示和当前原版时钟一致。测试不写入任务完成标志、食物分数或星数。旧版捷径测试为保证抽到铃，仅在房主的两轮捷径局调整候选顺序。
6. 这些检查不能证明真人能独立寻路、从中门走到每个目标、厨师能否通过鼠道、Steam 跨机延迟或真实成就写入行为。F 这里只测鼠通过。

## 房主自带图的检查范围

[GuestMap](GuestMap.cs) 只在已确认的隔离测试房主下写入 `BepInEx/config/RatLab/Layouts/Practice.room`。两份非内置布局使用 [First](Maps/First.room) 和 [Second](Maps/Second.room)。正式运行前核对准备阶段复制的样例，已有同名文件时停止。每次更换前先比对内容，把探针自己的上一份输入移到会话根目录的 `<代号>-host-input-<局次>.room` 留证。此前跑过 PlayerMaps 的客机可保留空目录，开始和结束时都不应存在地图文件。若中断后遗留文件，换一个新的隔离目录重新准备。

日志中核对 `GUEST OFFER` 和 `GUEST LIVE` 的局次编号与消息总长 174、1030。两个有效局都核对房号、门洞、任务位置、实际碰撞、计分、建图回执和返厅清理。客机每局必须出现 `GUEST NOFILE`。缺图、超长图与缺件客机要求 `GUEST ORIGINAL stars=4`。合成记录只验证日志检查器。实际走跳与跨机网络仍需独立检查。

## 玩家地图对照

[PlayerMaps](PlayerMaps.cs) 复用房主带图流程。每局开始前，隔离探针在两端各准备一份不同的 `Practice.room`。房主发出提议后立即移走自己的文件。客机记录实际解码的字节摘要，并在返厅后核对原有本地文件没有变化。检查器独立对照 [ScreenedHatch](Maps/ScreenedHatch.room) 的 162 字节和 [SplitDining](Maps/SplitDining.room) 的 174 字节、两端地图编号、24 格房号、38 边与两处原生机关。该场次不会覆盖测试开始之前已有的地图文件。

第一局由客机当鼠。它从 A2 出生点直接走到 E2，穿 B2–C2 的门，再向北穿过 E2–E1，跳上服务铃桌。两端检查连续位移和两个门口，鼠端另查物理步长、落地高度和原版交互选中。到首次敲铃前不调用传送或脱困。第一局水槽和第二局两处任务仍用就近定位，计分与胜负走原版流程。只有第一局到铃桌的路径可作为真实走跳证据。

## 内置拼房的检查范围

`Mode = 2` 时，`Drawing = 0` 使用随机生成，`Both` 的前两局覆盖这一项。三个指定选择通过编号 1000001～1000003 在 [RoomCatalog](../../extensions/RatLab.Rooms/RoomCatalog.cs) 查表，各自读取程序集内的固定资源。测试无需准备额外的地图目录。客机不接收文件或路径。

[Drawings](Drawings.cs)核对提议长度、房主和客机的不同本地预设、建图回执、过场遮罩和原生任务落点。每端独立检查 24 格地板，对 38 条共边做三层射线和鼠厨胶囊扫描。日志检查器还将每张图的 24 格房号与 38 条边逐一对照预期值，防止两端一致地进入另一张图。随后探针调用原生交互，逐项核对计分、胜负与返厅恢复。胶囊扫描只检验净空。探针会将鼠定位到机关附近，不能用来证明真人从出生点走跳可达，也不能推断胜率。

## 日志与离线检查

成功退出后[统一检查入口](Check-RoomsEvidence.ps1)按运行许可标记选择对应的日志检查器，包含[中断检查](Check-InterruptEvidence.ps1)、[进阶捷径检查](Check-ComboEvidence.ps1)和[重组、重连与回退检查](Check-RemixEvidence.ps1)。复查时使用同一代号的两端日志和许可文件。单独验证日志检查器时指定已有的临时目录，生成的记录含 SYNTHETIC 标记，不能作为实机结果。

~~~powershell
./tests/RatLab.RoomsPair/Check-RoomsEvidence.ps1 -Destination $target -Token <运行代号>
./tests/RatLab.RoomsPair/Test-RoomsEvidence.ps1 -Destination <临时目录>
./tests/RatLab.RoomsPair/Test-InterruptEvidence.ps1 -Destination <临时目录>
./tests/RatLab.RoomsPair/Test-ComboEvidence.ps1 -Destination <临时目录>
./tests/RatLab.RoomsPair/Test-DrawingsEvidence.ps1 -Destination <临时目录>
./tests/RatLab.RoomsPair/Test-RemixEvidence.ps1 -Destination <临时目录>
~~~
