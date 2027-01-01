# 餐厅重排、扩建、桌间隔断与短局双端探针

仅用于 Windows x64 上的独立游戏副本。完整副本两端检查[地图和职业与任务频道](../../docs/protocol.md)。房主自带图的提议在 6 字节头后附布局内容，其余提议仍为 6 字节。房主配置 `Match` 下的 `Mode`、`Room`、`Layout`、`Drawing` 和 `Screen`。通常客机保持这五项为 0，扩建、重排和隔断对照局故意让客机预设不同，验证房主的设置生效。缺少 Rooms 的客机另用 missing 副本。探针仅在隔离副本内准备测试文件，不操作正式游戏、存档或成就。

**装有 Advanced 的场景**在开局时由 [Probe.cs](Probe.cs) 核对职业池、配置和消息类型。本局用到的技能参数随 [`Numbers`](../../docs/protocol.md#numbers) 发一次。验收时按当版协议区分开局参数和个人状态。

## 准备与复跑

以下命令在仓库根目录运行。使用 PowerShell 7、.NET SDK 10、原版 Build 27255890。将本版六插件完整包和同批次的 `SHA256SUMS.txt` 放在同一目录。首次离线准备需要锁定版 BepInEx 压缩包，游戏路径可用 `RATLAB_GAME_DIR` 指定。

~~~powershell
$target = './.artifacts/rooms-pair'
$pair = './tests/RatLab.RoomsPair'
. "$pair/../RatLab.LocalPair/Release.ps1"
$version = Get-RatLabVersion
$package = Join-Path './.artifacts/dist' (Get-RatLabReleaseName $version)
& "$pair/prepare.ps1" -Package $package -CheckPackage
& "$pair/prepare.ps1" -Package $package -Destination $target
& "$pair/run.ps1" -Destination $target -Scenario Terrain6 -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Terrain6 -Run
& "$pair/run.ps1" -Destination $target -Scenario Screen6 -Run
& "$pair/run.ps1" -Destination $target -Scenario ReorderAll -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario ReorderAll -Run
& "$pair/run.ps1" -Destination $target -Scenario ReorderTasks -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario ReorderTasks -Run
& "$pair/run.ps1" -Destination $target -Scenario Reorder12 -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Reorder12 -Run
& "$pair/run.ps1" -Destination $target -Scenario Reorder13 -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Reorder13 -Run
& "$pair/run.ps1" -Destination $target -Scenario Reorder14 -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Reorder14 -Run
& "$pair/run.ps1" -Destination $target -Scenario Reorder15 -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Reorder15 -Run
& "$pair/run.ps1" -Destination $target -Scenario Reorder16 -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Reorder16 -Run
& "$pair/run.ps1" -Destination $target -Scenario Reorder17 -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Reorder17 -Run
& "$pair/run.ps1" -Destination $target -Scenario Reorder21 -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Reorder21 -Run
& "$pair/run.ps1" -Destination $target -Scenario Reorder23 -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Reorder23 -Run
& "$pair/run.ps1" -Destination $target -Scenario ReorderNew -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario ReorderNew -Run
& "$pair/run.ps1" -Destination $target -Scenario MissingScreen6 -Run
& "$pair/run.ps1" -Destination $target -Scenario Terrain -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Terrain -Run
& "$pair/run.ps1" -Destination $target -Scenario Screen -CheckOnly
& "$pair/run.ps1" -Destination $target -Scenario Screen -Run
& "$pair/run.ps1" -Destination $target -Scenario MissingScreen -Run
& "$pair/run.ps1" -Destination $target -Scenario ScreenMatrix -Run
& "$pair/run.ps1" -Destination $target -Scenario Mix -Run
& "$pair/run.ps1" -Destination $target -Scenario AdvancedConflict -Run
& "$pair/run.ps1" -Destination $target -Scenario MissingChallenge -Run
& "$pair/run.ps1" -Destination $target -Scenario NativeBell -Run
& "$pair/run.ps1" -Destination $target -Scenario All -Run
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

准备目录必须是新目录，位于仓库外或仓库的 `.artifacts` 下，默认需保留三份独立副本的空间。`-CheckPackage` 校验完整包摘要、六插件清单和加载器文件，无需游戏。准备副本时复用 LocalPair 的游戏与加载器检查，从同一完整包取 Rooms 和 MapLoader，仅在本地编译测试探针。主机 host 和客机 one 都装六个正式插件，缺件客机 missing 少装 Rooms。更换插件或探针后重新准备。运行前校验清单和副本文件，只有显式传入 `-Run` 时才会启动两个隔离进程。

只验餐厅重排时（含 `Reorder21`、`Reorder23` 和 `ReorderNew`），可在 `prepare.ps1 -Package $package -Destination $target` 后加 `-SkipMissing`，只准备 host 和 one。沿用这两份副本，按上面对应的命令分别执行 `-CheckOnly` 和 `-Run`。默认 All 和缺件用例仍需 missing 副本。

**对照两版的灯光与便签。** 两个包各准备一组隔离副本，用同一份探针。分别在 `Reorder`、`Reorder16`、`Reorder22` 的 `-Run` 命令后加 `-InspectFixtures`。该开关只记录首局的[现场数据](FixtureInspection.cs)，旧包有缺陷也能保留对照图。原有 `PASS` 只覆盖原场景判据。

**验收修复包。** 对三个场景各执行一次下列只读检查，`$target` 指向修复包副本，`$token` 取当次输出的 `Rooms pair token=` 后面的运行代号。三个场景都出现 `PASS fixtures` 才算通过。

~~~powershell
& "$pair/Check-FixtureEvidence.ps1" -Destination $target -Token $token
~~~

[检查脚本](Check-FixtureEvidence.ps1)先复核原场景，再要求房主和客机各有一条相同的首局记录，双方均报 `peerMatch=True`。

- 7 号图调用正式建房和清理逻辑。普通主题下两盏光源须启用且位于决斗间内，四件灯具网格均在房内。另核对光源位置、朝向和房主固定机位的 `<运行代号>-host-duel.png` 文件大小。
- 16、22 号图沿用原抽签。检查保险柜点位 34 第一张便签随中岛转向，落点下方和读纸脚位的五个采样点均由中岛支撑。该检查使用正式落点计算，实际决斗、拾取与读码另测。

另建五插件对照时，使用一个新目录。准备脚本核对六件包后，将两端的 Advanced.dll 留在各自的插件目录之外。该目录只允许跑 MapsOnly。通常只准备完整副本即可。

~~~powershell
$lean = './.artifacts/rooms-pair-no-advanced'
& "$pair/prepare.ps1" -Package $package -Destination $lean -WithoutAdvanced
& "$pair/run.ps1" -Destination $lean -Scenario MapsOnly -CheckOnly
& "$pair/run.ps1" -Destination $lean -Scenario MapsOnly -Run
~~~

| 场景 | 内容 |
| --- | --- |
| E1、E0 | 双环厨房。每个场景一局，便于失败后单独复跑。 |
| A0、A1 至 F0、F1 | 任一布局和铃位的一局。A 交错厨房、B 并排厨房、C 双厨换向、D 交错库房、E 双环厨房、F 鼠道厨房。1 是货架铃位、普通主题，0 是茶几铃位、节日主题。F 只手选。 |
| Remix | 同一组主客连续 E1 和 E0，换边并更换任务完成顺序。 |
| Matrix | 每局重新启动两个进程。先 E1 和 E0，然后 A、B、C、D、F 各两个铃位。失败后可指定单一场次复跑。 |
| Reconnect | E1 进入对局、核对初始食物后，房主从进行中断开。双方回到主菜单并检查状态清理。同一批进程重开房，确认消息管理器已替换，再完整完成 E0。 |
| Bad / BadDrop | 房主选择自带图并放入一份无效的 `Practice.room`。双方都没有地图提议。加载中分别请求返厅或断开重连。 |
| Return / Drop | 房主指定码头。两端都看到 1000001 的提议后，在建图前分别请求返厅或断开重连。 |
| TerrainReturn / TerrainDrop | 指定 5 号扩建，确认双方收到房型 8 和相同主题的提议，再分别测试建图前返厅与断开重连。 |
| Interrupt | 依次独立运行 Bad、BadDrop、Return、Drop、TerrainReturn 和 TerrainDrop。每项都要在同一组进程再开一局原版餐厅。 |
| CaptureD / CaptureE / CaptureF | 分别跑 D1 货架下、E0 和 F1 警报旁。厨师从出生点步行拦截、瞄准抓鼠、抱鼠过门、投笼，验证原版鼠全被捕终局。E 由客机当厨师。每种用例会交换角色再开一局原版餐厅，核验原机关、出生点及计分回收。 |
| Capture | 依次独立执行 CaptureD、CaptureE、CaptureF。 |
| CaptureOpen | D1 的鼠先走到空笼门口，按原生交互键等待开锁和自动回关，再走到货架下进行完整抓捕。 |
| CaptureDrop | E0 的厨师在抓鼠后先主动松手，待鼠重新落地走回警报器，再次瞄准、抓鼠并完成送笼。 |
| MissingRemix | 房主请求 E1，客机缺少 Rooms。须回退普通四星餐厅、原位机关和五张候选卡。 |
| AdvancedConflict | 房主首局开启「职业对抗」和「任务异化」，后续各局保留设置。依次进入原餐厅、E1 双环厨房短局、2 号扩建、无效的房主自带图和原餐厅。短局暂停两项，回扩建或原餐厅自动恢复。无效文件不发提议，当前局也须保持双开。 |
| MissingChallenge | 客机缺少 Rooms。房主双开并指定码头，发出提议但未收齐回执。双端都应保留原餐厅的职业和任务，第二局回原餐厅复核预设。 |
| Terrain1 至 Terrain6 | 两端安装六个正式模块，职业和任务均关闭。按房型选择备货间、值班室、分拣间、转向备货间、转向值班室或传菜间。每组依次开普通主题、节日主题和关闭扩建的原版餐厅。 |
| Terrain | 依次执行上述六组。每组三局，组间重新启动两个隔离进程。 |
| Screen | 连续四局。普通主题单开「靠厨房开洞」，节日主题「靠窗开洞」搭配分拣间，普通主题单开「随机」，最后将「桌间隔断」切回「不加隔断」并关闭扩建。每局换边，核验控制、碰撞、任务和鼠的过洞路线。 |
| Screen6 | 沿用 Screen 四局，第二局将分拣间换成传菜间。同时检查传菜间通向厨房的鼠洞和餐厅靠窗的隔断洞。 |
| Reorder | 办公室和储藏室互换两局，再关地图打一局。第一局普通主题完成电脑，第二局节日主题自然抽题，第三局在原版厨房按铃。每局厨鼠交换。 |
| ReorderAll | 第一局后场互换，第二局节日主题前后场同时重排，第三局只改前厅，第四局恢复原图（均归入 `Room = 7`「每晚都不一样」的固定布局对照）。后两局都按铃计分。 |
| ReorderTasks | 依次指定 7、8、9、10 号布局，第五局选 11「随机大改」，第六局恢复原图。前五局开启随机任务点和随机复活法阵。 |
| Reorder12 | 第一局普通主题指定 12「四桌换位」（归入 7 号池），西办公室、南储藏室。第二局交换厨鼠，关地图和任务异化，复查原图。 |
| Reorder13 | 第一局节日主题指定 13「两间房，四张桌」（归入 7 号池），西储藏室、南办公室。第二局同样交换厨鼠，复查普通主题原图。 |
| Reorder14 | 指定 14「三门配货间」（归入 7 号池），依次全关、只开任务异化（节日）、只开职业、两项全开。第五局回普通主题原图，关闭两项。 |
| Reorder15 | 指定 15「环廊餐厅」（归入 7 号池）。首局普通主题关任务异化，第二局改节日、换客机厨师、开任务异化。第三局关闭地图与任务异化，复查普通主题原图。 |
| ShuffledFurniture | 连续五局测 `Room = 7`「每晚都不一样」自然抽签：第 1、2、4 局选 7 号，核对落入八种布局（房型 17～24）且不连抽；第 3 局穿插 16「开放厨房」，第 5 局恢复原图。 |
| Reorder16 | 手选 16「开放厨房」。首局普通主题关任务异化，第二局改节日、换客机厨师、开任务异化。第三局关闭地图与任务异化，复查普通主题原图。 |
| Reorder17 | 手选 17「失重厅」。首局普通主题关任务异化，第二局改节日、换客机厨师、开任务异化，两局均揭晓灭烛。第三局关闭地图与任务异化，复查普通主题原图。 |
| Reorder18、Reorder20、Reorder21、Reorder22 | 每个入口单独测试一张[手选图](#五张手选图)。首局普通主题，第二局节日主题、交换厨鼠并开任务异化。第三局关闭地图和任务异化，核对原图。 |
| Reorder23 | 单独测试「没画完的餐厅」。普通、节日主题各一局，第二局交换厨鼠。每局观察两次换边，第三局回原图。三局都关闭职业和任务异化。 |
| ReorderNew | 同一连接连续手选 18、20、21、22，第五局回原图。每局交换厨鼠，仅第二局用节日主题和任务异化。 |
| ScreenMatrix | 将 Screen 第二局的扩建依次设为 1 到 6 号。每种独立启动两个进程，共六组二十四局。已包含 Screen 和 Screen6。另一个入口 Matrix 只测原房重组。 |
| MissingScreen、MissingScreen6 | 客机缺少 Rooms，依次请求仅隔断、隔断加指定扩建，最后关闭两项。两组第二局分别选分拣间和传菜间。三局都应保留原版餐厅、原厨房墙、原通风墙、原刷物点和通畅的桌间主路。 |
| MapsOnly | 两端实际只装 API、Config、QoL、MapLoader 和 Rooms，分拣间两种主题各一局，再回原版餐厅。 |
| Mix | 第一局只开职业搭配 4 号扩建，第二局只开任务搭配 5 号扩建。保留这个预设，第三局进码头短局暂停任务异化，第四局回原餐厅自动恢复任务异化。第五局全关。 |
| NativeBell | 三局均只开职业。普通、节日主题的 3 号扩建各走一次，厨鼠交换。两局都指定原版服务铃进入首批明牌，在原厨房位置敲铃计分。第三局关闭扩建，保留职业。 |
| Combo | 同组主客连续四局。职业和任务同时开启时先走备货间，再两次走值班室，最后关闭三项复核原版餐厅。检验鼠厨角色、两门通行、电视与纸签换位、服务铃位置及一次原生计分。 |
| ComboMissing | 客机没有 Rooms。扩建提议未通过，职业对抗和任务异化继续生效。第二局回原版餐厅。 |
| Drawings | 同一组主客依次进入码头、双闸回廊和折返廊。房主依次选 `Drawing` 1、2、3。客机保持 0。第二局交换鼠厨，先开水再按铃，第三局换回。 |
| GuestMap | 连续四局。第一局缺文件回原餐厅。第二局加载 168 字节的手绘图，第三局加载另一张恰好 1024 字节的图。两局都在发出提议后立即替换房主文件。第四局拒绝 1025 字节文件，全员回原餐厅。 |
| MissingGuestMap | 房主有有效文件，客机缺少 Rooms。确认没有收到同版回执时，全员保留原餐厅。 |
| PlayerMaps | 两局均加载玩家地图。第一局房主用 ScreenedHatch，客机留着 SplitDining。第二局交换两份文件和鼠厨身份。核对客机实际解码的原文字节、自己的文件、门洞、两项原生计分和返厅恢复。 |
| MissingDrawing | 房主选码头，客机缺少 Rooms。两端都应保留原餐厅、四星、五张候选卡和原位机关。 |
| Trial | 顺序执行 Remix、MissingRemix、AdvancedConflict 和 Reconnect。 |
| Both、Missing、All | Both 的两局原拼房之后，1、2 号扩建各一次。在厨房原位敲铃计分，最后回到原版餐厅。Missing 两局，客机缺少地图组件时验证回退。默认 All 只顺跑这两组。 |

所有进程用副屏、静音、隐藏批处理、低优先级、24 帧上限以及 `127.0.0.1:27841`。沿用 LocalPair 和 TrioIsolation 的平台、语音、存档、输入与奖励隔离。若发现已打开的游戏则停止。单组内部限时 420 秒，外部看护 455 秒。中断时可在副本父目录放置空文件 `<运行代号>-abort`。仅对本次创建且路径仍匹配的进程执行超时清理。

## 证据含义

**餐厅重排。** [Reorder 与 ReorderAll](Reorder.cs)使用六插件，关闭职业对抗和任务异化。房主选 `Mode=1`、`Room=7/8/9`，分别对应网络码 17、18、19。客机保留不同预设。检查握手、真人厨师控制位、原版出生、笼位、厨房门牌、电脑与接线盒、录像机、两张餐桌、服务铃和水槽。两端核对 4 星、5 张原生任务卡、两张明牌、网络编号与返厅回收。

[穿门检查](ReorderWalk.cs)中每个角色分别在西门和南门厨房侧定位一次。厨师用原生视角和交互键推开西门。每段只注入移动轴，西门走 2.65 米，南门走 2.70 米。两端分别观察两人的起终点，控制端逐物理步检查过门、步长和脚底高度。鼠切到南门后将厨师移开让路。没有测试从出生点自行寻路到任务台。

第二局完全保留原生抽题。其余局只调整原生候选顺序，让电脑或铃进入首两张明牌。电脑和铃另行定位，调用原版 `StartInteract`。鼠端按屏幕上的加法题输入，双端对照题面、键入数字、提交次数、完成消息、得分和下一张揭晓的牌。得 1 分后核对比赛仍在继续，再主动返厅。没有测打满四星或 Steam 跨机网络。用 [Test-ReorderEvidence.ps1](Test-ReorderEvidence.ps1) 离线复核日志检查器的正反例。

**重排叠加任务。** ReorderTasks 保留自然抽题和摆位，关闭职业、扩展任务池和随机电话号码。第五局选 `Room = 11`「随机大改」，只在 16「开放厨房」和 17「失重厅」中等概率抽一次。房主提议的网络码须为 25 或 26。当前联机手选列表共 8 项（16、17、7「每晚都不一样」、18、20、21、22、23 号），后六项不得进入 11「随机大改」池；7 号从 17～24 号八种布局中无连抽抽取（旧配置号 8～10、12～15 归入 7 号）。[合成验证](Test-ReorderEvidence.ps1)覆盖两种有效结果。即使双端记录一致，第五局抽出旧池的 7～10 号也须拒绝。[v40 双端记录](../../docs/history/verification-to-v53.md#v40-整厅重排与随机任务)和 [v51 六图候选池](../../docs/history/verification-to-v53.md#v51-塔罗与随机整厅)仅反映当时的规则。

[日志检查器](ReorderEvidence.ps1)独立解码任务方案，核对服务铃、接线盒、录像机、酒瓶、复活法阵、戒指盒和两处预订牌出生点。另查戒指实物与盒子的距离、储藏室鼠笼避开 3 号法阵、横桌避开 38 号酒瓶、开放厨房和打烊搬家的岛台避开 37 号酒瓶，失重厅和打烊搬家的东侧斜坡避开 5、6 号法阵。抽到失重厅时按移位后的桌面和预订牌位置核对。第六局关闭地图和任务异化，复核原版位置与回收。此场景只查开局和返厅，不操作机关或结算扩展任务。

**指定四桌（归入 7 号池）。** Reorder12 和 Reorder13 各自保留自然抽题与随机摆位。12 号图应在两端收到房型 21、落在布局 8，13 号图应收到房型 22、落在布局 9。首局预设靠厨房开洞，场上应无隔断，传菜间对应的两块厨房墙仍封闭。对照长桌、窗边桌和三张圆桌的实际位置，向下测食物、预订牌和两个吧台拾取点是否落在对应桌面。长桌保留 38 号酒瓶点，合成回放覆盖两图都抽到此点的情况。另查东厅 5 号法阵处地面，东西向两米通路两端各留 11 厘米，南北各测 85 厘米，覆盖接近五支蜡烛时的站位。此项只查障碍，逐支点亮另验。

Tab 检查读取小地图网格，分开核对房名、原图材质和各子网格的颜色。四桌换位只补画搬动的一张方桌和三张圆桌，长桌保留原图。后场对调时管线须连到两个实际管口和弯头。两端分别检查桌面形状和填色，再比对顶点数。恢复原图后复查桌位、投点、厨房墙与图层回收。这两组没有模拟按 Tab、检查渲染画面或让角色沿全程走动。

**指定三门配货间（归入 7 号池）。** [Reorder14](Dispatch.cs) 在两端核对网络码 23、布局 11、办公室与厨房和储藏室三处门洞、双面路牌、货架下净空、季节货箱和刷物点。按 Tab 牌面网格检查三个墙线缺口、房名和两排货架的实心图形，回原图复核墙、管道、网罩、货架、告示与图层。此项只检查场景结构和开局，未模拟按 Tab、连续走门或敲铃计分。

第二、四局沿用实际抽取的法阵，在探针内分别指定主表 68、5。第二局 9 号点放电话，仍在办公室。第四局让服务铃进入首批明牌，9 号点的铃应在配货间北货架。任务卡和短清单显示「配货间」，原版地点枚举保留 `BackOffice`。这两局用于验证指定摆位，抽取概率另验。其余局沿用原生抽题，职业开启时复核厨师与侦察员本人帧和房主名单。

**指定环廊餐厅（归入 7 号池）。** [Reorder15](EastLoop.cs) 在房主端核对内部选项值 `ExpansionChoice` 为 8（旧号 15 归入 7），两端应收到房型 24、布局 12。检查厨房东门内的厨师出生点、北廊两处开口和活动书柜、后廊两端门洞与路牌、货架和季节货物、原西管和东管的启停。Tab 核对门洞留白、原墙保留、东南角接缝、货架填色、储藏室与后廊标签。第三局原图应恢复出生点、墙面、东管、柜子、货架、水槽、圆凳和地图图层。

前两局由探针让「洗手间水槽溢水」进入首批明牌。鼠端定位到移动后的原水槽边，准星选中原龙头后按使用键，双端核对水位变化和关水后未得分。第二局沿用自然抽取的任务摆位和法阵。此项未测全程步行、跳凳或水槽溢出计分。

**手选开放厨房。** [Reorder16](OpenKitchen.cs) 在房主端核对内部选项值 `ExpansionChoice` 为 17，两端应收到房型 25、布局 13。保留自然抽题。检查静态根无网络对象、原门扇与东侧管道网罩的启停、电话/厨房水槽/燃气与开关位置、`bathroom_sink_2` 南北位移与水位锚点、北/东拱门与实墩、台面 L 形屏风视线（吧台与北拱阻断、西侧放行）、鼠胶囊穿备餐岛底与货架底、`EastGate` 与 `doorway (11)` 门套及瓷砖踢脚线修补、可选节日礼物件数双端一致。Tab 核对四处开口、原墙保留、东南角接缝、岛台和货架填色。新增房名只标「南巷」，两端图层顶点数须一致。前两局由鼠端用移动轴实走穿过 `EastGate`。若自然抽到洗手间水槽溢水则顺带验证原龙头交互。第三局原图复核全量复原。

**手选失重厅。** [Reorder17](GravityAnomaly.cs) 在房主端核对内部选项值 `ExpansionChoice` 为 18，两端应收到房型 26、布局 15。检查静态根无网络对象、顶棚倒悬宴会无碰撞且净高 >= 2.85 米、餐厅 1.25–2.85 米净空网格、双色无阴影点光、纯原版材质、`floor_hole (3)` 完好、移位五桌与 `FoodSpawn (24)`/全餐厅食物点及刷物点/菜单/调味瓶无埋入或碰柱、腾空旧桌面、`BigWindow (9)` 东椅与节日礼 `gift1 (4)` `max.x <= 15.78`、桌面不重叠与四向通道 >= 1.60 米。

五处浮台各有一个 `BoxCollider`。核对台面高度、朝向、边缘间距和厨师到浮桌的视线。Tab 保留原底图，另查五张移位桌的形状与填色、两处掩体、斜坡与上行箭头、五块浮台和跳跃连线。北窗三台用浅色虚线和箭头标出，末台箭头朝南。图层不加文字，两端顶点数须一致。

首局普通主题、第二局节日主题，各查以下动作。

1. 鼠从坡顶（1.00 米）连跳到浮桌（1.48 米）、倒扣的木箱（1.35 米），再依次踩上北窗的木箱、圆凳、木箱（1.73、1.90、1.83 米），最后向南落到过道。只在开始前定位到坡脚，途中禁止传送。两端用 `GRAVITY_AIR` 和 `GRAVITY_PARKOUR` 核对每跳的腾空与落地。
2. [厨师站位检查](GravityReach.cs)取五台的中心和四角共 25 个点，逐点寻找厨师能看见并够到鼠的地面站位。实际抓放只在末台验证。鼠重新从坡脚连跳到末台停住，厨师从坡旁沿地面绕行，用原版按键抓住鼠再放下，双方核对抓放状态和零分。
3. 确认 `ExtinguishCandleCount >= 2` 后，用原版镜头与使用键熄灭移位后的 `GameObject (4)/Candle (1)`。双端确认 `!IsOnVar.Value` 且零分。原版蜡烛无打火机与 `Relight` 时仅能熄灭。

第三局切回原图，复核蜡烛与礼物回到原位、浮台碰撞和 Tab 图层已清除、厨师未抓着鼠。

**桌间隔断。** 在 **F8 → 地图**，「地图来源」选「原版餐厅」，「餐厅布局」选择「保持原图」或「单间扩建」，「桌间隔断」独立选择洞口。[探针](Dining.cs)读取 `[Match] Screen`，0 不加隔断、1 随机、2 靠厨房开洞、3 靠窗开洞。仅开隔断使用 Mode=0，叠加扩建使用 Mode=1。线上房型 4～8 表示单开前五间扩建，9 为仅隔断，10～14 为隔断加 1～5 号扩建。15 为单开传菜间，16 为传菜间加隔断。种子最低位表示节日，次低位在有隔断时表示靠窗。双端核对同一提议和建图回执，先禁用控制，撤罩后恢复。关闭两项时房主应不发提议，客机保留不同预设也不能开出隔断。

隔断场景全程关闭「职业对抗」和「任务异化」，保留原生自然抽牌。房主记录原生抽签结束时的五张牌，进场核对未被替换。两端核对牌序、任务书、首批两张明牌、四星、零分和厨房原位的服务铃与水槽。仅开隔断时还要保留两堵原通风墙和 15 号刷物点。叠加扩建时改查两道门与新的刷物点，返厅均要释放隔断与扩建对象。

两端各在 X=7.70 和 9.80、Z=2.39 处按四个高度双向检测，共 16 条射线。只在本局开孔一侧的 0.14 米和 0.26 米高度放行，关闭时全部放行。另查五件静态网格和碰撞、顶盖及厨师胶囊的双向阻挡。每次过洞由鼠端在洞前定位一次，然后只输入原生移动轴，要求实际交点在洞心 7.5 厘米内，另一端也须看到出口。扩建局还有独立的两门通行。两段路线之间会重新定位，未检验厨师主动绕行、救援、大房拥挤或跨机延迟。日志要求见[隔断证据](DiningEvidence.ps1)。

首次启动时，职业和任务默认开启。[准备脚本](prepare.ps1)在装有 Advanced 的测试副本中显式写入 `Enabled = false`、`Tasks = false`。[启动检查](Probe.cs)核对这两个开关的默认值与实际值。只有指定场景会在大厅按局次开启。除 ReorderNew 第二局的补报检查外，房主准备启用任一项时，[组合检查](Combo.cs)等待当前两条连接的 API 和 Advanced 均通过正式开局同版核对。它使用回环传输和原生大厅，不注入上报内容。法阵换位只改变位置，复活次数另测。

装有 Advanced 的两端均从实际加载的程序集读取开局池和协议布局。[启动检查](Probe.cs)核对 11 种鼠职和 8 种厨师流派均已登记、默认开启，塔罗师编号为 14，赌徒编号为 8。新配置默认开启「全员职业」、搬空笼和开笼时机判定。进阶频道为 `ratlab.advanced.` 加插件完整版本号。

[对局消息](../../docs/protocol.md#消息)的长度和同步参数的项数从已加载的程序集算出，与 [Wire.ps1](../RatLab.LocalPair/Wire.ps1) 对照。假碗事件编号为 23，通灵师首次死亡后借尸的操作码为 5。

[组合检查](Combo.cs)关闭随机电话和扩展任务池，保留开笼时机判定默认开启。核对默认设置后，显式关闭快速下药、鼠夹抹药和 [踹机](../../docs/protocol.md#任务回退)。全员同版且开职业时，两端状态帧和会话中的 `TaskFeatures.CageCheck` 均为 16。本场不启用快速下药位 32、鼠夹抹药位 64 和踹机位 128，纯任务局特性值为 0。普通五张候选卡中只能有原版任务。开笼与治疗的实际操作另由联机专项检查。

[加载中断](Interrupt.cs)使用原版加载画面。两端都要在原大厅观察到画布上的遮罩实际启用，且地图尚未开始建造。房主收到两份原生就绪回执后，趁一秒额外等待还未结束，直接调用原生 `ReturnToLobbyServerRpc` 或 `DisconnectAndRestart(false)`。探针不改加载标记、不延长倒计时。返厅调用用来检查中断路径，不代表加载界面有返厅按钮。

返厅场次检查大厅场景已重新载入、连接未更换。断线场次检查已进入标题画面，再重连验证消息管理器已更换。两端等待超过原定加载窗口之后复查遮罩、等待名单和地图对象是否已清理。随后交换角色，进入关闭地图增强、职业对抗和任务异化的原版四星餐厅，检查双方本地角色均可操作。错过窗口、残留遮罩或第二局无法操作都会失败。

内置拼房、房主自带图、原房重组、餐厅扩建和桌间隔断都要等待建图回执。两端必须在原生加载遮罩仍显示、建图已放行时，观察到本地角色仍无法控制。遮罩消失后，同一端必须恢复原生控制。随机拼房和未启用地图的回退局沿用原版流程。

[单开扩建](Combo.cs)使用 Mode=1、Screen=0，Room 1 到 5 分别对应线上房型 4 到 8。扩建只改变通路。两端比较静态模型、碰撞与固定灯的世界变换摘要，检查两门、鼠笼存在、15 号物件出生点、原任务卡和返厅回收。鼠笼与角色的原始出生位置另由 Both 核对。客机日志中的 request 指场景要求的房型。扩建对照中，装有 Rooms 的客机本机预设为 Mode=3、Room=0。缺件客机跳过地图配置。Terrain、MapsOnly 与 Mix 第一局不指定明牌。房主保留原生抽题后的五张牌，双端在游戏内核对牌序和服务铃厨房原位。Both 的两局扩建会让服务铃提前揭晓以测试原生交互、提示与单次计分。

每次验证扩建通行时会在办公室门前定位一次，之后鼠端仅输入移动轴并按物理步记录轨迹、离地高度和两次穿门。对端独立观察储藏室出口。分拣间还要求两端各自向上检测两处底板，鼠端记录穿过两架的位置。路线覆盖两门之间的路径，出生点到起点以及出口到其他机关另行验证。

**传菜间只可手选。** `Room=6` 时，单开扩建使用编号 15，随机仍只选前五间。[双端检查](Pantry.cs)核对原厨房 38、39 号墙、地下挡板、12 号货架和新墙的十对网格与碰撞。厨房墙两侧各发五条射线，只有洞心 Z=−9.60 米的 0.14、0.26 米高度应能通过。厨师胶囊两侧都应被墙挡住。其他房型、关闭和缺件局都要看到两片原墙和十条被阻断的射线。

鼠走完两门后，厨师在办公室门前定位，沿同一路线步行，穿过储藏室门后停在鼠前。然后鼠在传菜间定位一次，从 X=−8.55 米沿洞心穿过原厨房架底到 X=−3.75 米，等对端看到出口后原路返回。两端分别确认厨师和鼠的终点，控制端逐物理步记录过门、过洞、步长和脚底高度。叠加隔断时另在餐厅洞前定位。见[通行和复原记录](PantryEvidence.ps1)。覆盖空手厨师和单鼠，未测抱鼠、多人会车或从出生点自行找路。

[跨局预设](ChallengeSettings.cs)覆盖 Mix、AdvancedConflict、MissingChallenge、NativeBell。只在首局和 Mix 明确切换开关时设置职业与任务。两端分别在大厅、进场、完成操作和返厅后读取本地预设，进场核对受控身体、控制权、遮罩和实际生效的对局。客机本地预设关闭，实际规则以房主为准。两种短局都必须收到本次提议、完成建图并实际显示两张任务卡。双端看到原生铃得 1 分、剩余 1 星，码头留下水槽，双环厨房留下警报器，随后主动返厅。完整胜负另用 Drawings 和 E1 复测。

**抽牌范围。** Terrain、MapsOnly、全部隔断场景和 Mix 第一局使用原生自然抽牌。NativeBell、Both 的两局扩建和检查任务提示的扩建局会提前揭晓原生铃。探针仅调整候选顺序，原版抽牌、铃交互、星数和得分照常结算。NativeBell 两局会分别把客机鼠和房主鼠定位到原厨房铃旁。对比自然抽牌请使用 Terrain3。AdvancedConflict 第四局仅在专用副本内写入无效图，房主读取后立即移至本轮留证目录，已有文件时拒绝启动。复查新开关行为需要重新准备同版探针与包含暂停逻辑的游戏插件。

Combo 固定侦察员和循声者，关闭扩展任务池。第一局沿用任务点自然抽签，第二、三局让房主分别选择现有主表的第 68 行和第 5 行，保留原法阵编号。检查电视移走或留在办公室时的通路、线索、任务卡、角色归属和网络同步。服务铃由任务异化管理。为了每局看见任务卡，探针把铃放进首批明牌。鼠会在门前定位一次，之后沿通道[连续走过两道门](ComboWalk.cs)。第二局另行定位到铃旁验证原生计分，不能由此推断从通道出口到铃的全程寻路。第四局回原版餐厅。

抓捕分支见 [Capture.cs](Capture.cs)、[Carry.cs](Carry.cs) 和 [CaptureEvidence.ps1](CaptureEvidence.ps1)。只以手柄视角、走路轴和 Use 按键驱动本机拥有的角色。交互候选由原游戏的镜头检测产生。双端记录持有双方、送笼行走、穿过的门数与鼠跟手情况，并要求原生笼状态、厨师抓捕数和鼠被关次数均正确。D 选择货架下方的接近位，无跳架验证。E 走三门，F 让鼠走中间鼠道，厨师抱鼠绕外围四门。单鼠关笼满两秒会触发厨胜，因此开空笼和松手用例不能代替有同伴救援的三人实测。

单独运行 `Test-DrawingsEvidence.ps1`、`Test-ComboEvidence.ps1`、`Test-RoomsEvidence.ps1`、`Test-RemixEvidence.ps1`，向各脚本传入 `-Destination ./.artifacts` 可离线检验日志检查器。抓捕组另加 `-CaptureOnly` 调用 `Test-RemixEvidence.ps1`。合成记录与实机证据分开保存。

1. [场景控制](Scenarios.cs)只在有指定铃位的测试中对房主的 `RemixPlan.Select` 返回值施加测试选择，保留实际布局、主题和正式协商。房主检查 6 字节协议的配置和实际提议。两端各自核对种子、布局、主题、铃位、建图回执、加载遮罩与活动状态。房主应收到 2 份建图确认，客机应看到本地 1 份。
2. [地图与计分](Remix.cs)逐端核对原版身体、笼、铃、警报器的网络编号、预期位置、卡片、短清单、玩家名和任务完成通知。第一局由客机当鼠，先按铃再按警报。第二局由房主当鼠，反过来完成。两任务各 1 分，原版计分屏确认鼠胜。
3. [中间通道](Middle.cs)对 E 和 F 注入原版移动轴输入，从出生点走到西厨，再向东越过中心 (48, 1, 48)，最后到东厨。控制端采样逐物理帧移动、脚下高度和交点，另一端独立记录远端位置。E 中门允许 0.22 米横向误差，F 鼠道要求不超过 0.067 米。
4. [食物](Meals.cs)检查场上 1–4 件原生食物、各自网络编号、服务器初始所有权、门边位置和跨端偏差。只使用现有可供鼠食用的食物。拾取后双方确认所有权移交，等原版计时与销毁，鼠的进食计数加 1，任务分和星数不变。
5. 完成中间通道后，探针把鼠定位到食物和机关旁，核实站位和交互条件，再调用原版 `StartInteract`。警报器需要题面数字、屏幕显示和当前原版时钟一致。测试不写入任务完成标志、食物分数或星数。Both 场景只有两轮扩建会由房主调整候选顺序，保证服务铃进入首批明牌。
6. 这些检查不能证明真人能独立寻路、从中门走到每个目标、厨师能否通过鼠道、Steam 跨机延迟或真实成就写入行为。F 这里只测鼠通过。

## 五张手选图

[双端探针](ManualMaps.cs)使用房主的实际设置，客机保留不同的预设。两端检查六字节地图提议对应的线上房型、实际布局、地图根节点、Tab 图层、原生任务与对象身份。每次回厅要求移除所有新增场景，末局还要确认原图没有额外图层。手选列表共 8 项，前三项依次为 16 开放厨房、17 失重厅、7 每晚都不一样，其余五项见下表。

| 单图入口 | 手选下标 | Room | 线上房型 | 布局 | 场景检查 |
| --- | ---: | ---: | ---: | ---: | --- |
| Reorder18 | 3 | 18 | 27 | 17 | 血月烛海的悬烛和补光，只在变暗时出现。Tab 图和原版一样 |
| Reorder20 | 4 | 20 | 29 | 22 | 盗梦镜厅的倒悬陈设、碰撞与餐桌移位 |
| Reorder21 | 5 | 21 | 30 | 23 | 沉船餐厅的水面和泡沫均可见，新增水景根节点下没有碰撞体 |
| Reorder22 | 6 | 22 | 31 | 16 | 打烊搬家的开放厨房场景、叠桌、椅堆及装卸坡 |
| Reorder23 | 7 | 23 | 32 | 24 | 「没画完的餐厅」的地面裂缝与 Tab 裂缝线、家具换边、白桌面支撑和从侧面穿过白色吧台 |

**没画完的餐厅。** 单独运行 `Reorder23`。[探针](SplitDiner.cs)等待实际换边，记录第一次换边前的预警状态，核对东西两侧的材质和碰撞。东侧变白时把鼠放到桌面上方，检查落稳后是否下沉。西侧变白时把鼠放到吧台旁，用移动输入从侧面穿过。[日志检查器](SplitEvidence.ps1)核对相邻两次换边间隔在 18～32 秒内，并比对主客机的换边时刻。第三局检查原版碰撞恢复、预警和音效状态清除。玩家是否听得到预警声仍需另测。

**连换地图。** `ReorderNew` 依次跑 18、20、21、22 号图和原图。只在第三局检查普通主题的沉船餐厅。要另测节日主题和任务异化，运行 `Reorder21`。两种入口都检查水景的渲染器和碰撞体。水位变化与水下操作另验。连换地图和白模餐厅的同机双端结果见 [v59 试玩整包验证记录](../../docs/verification.md#首发前的内测交付)。

**加载期补报。** ReorderNew 第一局结束后，探针暂缓客机在第二局大厅中的版本上报。房主发起开局前仍应缺少客机报告。客机离厅时，由正式逻辑补报一次。房主照常提议 20 号「盗梦镜厅」，双方仍须核对建图回执的实体和任务帧。探针不写入版本清单，也不替房主确认。地图提交的截止点是房主进入原版 `InitializeWorld` 之前的检查，此时缺报、版本不合或连接已更换都不能启用餐厅重排。该项只测及时补报成功，未测跨机延迟。

**地图提议补发。** ReorderNew 第三局手选 21「沉船餐厅」。测试只跳过客机首次地图消息登记，保留原生过场和地图消息。客机在加载遮罩回调中重试登记。房主发出首次提议，待原生等待名单清空后只补发一次同一提议。两次发送的房型均须为 30，种子须与最后建图一致。两端分别核对房主发送两次提议、客机尝试登记两次且发出一次地图就绪回执，仍须通过正常建图和放行检查。此处只模拟漏登记，未重现三人同时加入的加载时序。

各场保留自然抽题。单图入口检查普通和节日两种主题。上述检查未覆盖整场胜负、每条路线实走、跨机延迟或满员表现。2～16 人资格由[三端规则检查](../RatLab.RoomsTrio/RoomCheck.cs)枚举。合成样本只用于验收[日志检查器](Test-ReorderEvidence.ps1)，实机结论须另有本版日志。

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

成功退出后[统一检查入口](Check-RoomsEvidence.ps1)按运行许可标记选择对应的日志检查器，包含[中断检查](Check-InterruptEvidence.ps1)、[扩建、隔断与预设检查](Check-ComboEvidence.ps1)和[重组、重连与回退检查](Check-RemixEvidence.ps1)。复查时使用同一代号的两端日志和许可文件。单独验证日志检查器时指定已有的临时目录，生成的记录含 SYNTHETIC 标记，不能作为实机结果。

~~~powershell
./tests/RatLab.RoomsPair/Check-RoomsEvidence.ps1 -Destination $target -Token <运行代号>
./tests/RatLab.RoomsPair/Test-RoomsEvidence.ps1 -Destination <临时目录>
./tests/RatLab.RoomsPair/Test-InterruptEvidence.ps1 -Destination <临时目录>
./tests/RatLab.RoomsPair/Test-ComboEvidence.ps1 -Destination <临时目录>
./tests/RatLab.RoomsPair/Test-ReorderEvidence.ps1 -Destination <临时目录>
./tests/RatLab.RoomsPair/Test-OpenKitchenEvidence.ps1 -Destination <临时目录>
./tests/RatLab.RoomsPair/Test-GravityAnomalyEvidence.ps1 -Destination <临时目录>
./tests/RatLab.RoomsPair/Test-DrawingsEvidence.ps1 -Destination <临时目录>
./tests/RatLab.RoomsPair/Test-RemixEvidence.ps1 -Destination <临时目录>
~~~
