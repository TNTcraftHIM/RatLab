# 原版任务增强与扩展任务双端验证 / Two-peer task checks

在 Windows 上用 PowerShell 7 从仓库根目录执行。需要 .NET 10 SDK、原版 Build 27255890 和仓库已准备的 BepInEx 依赖。通过 `RATLAB_GAME_DIR` 或 `-GameDir` 指定游戏目录。专项只编译测试 DLL，复用 LocalPair 的回环网络、启动器和 LocalTrio 的存档隔离。

Run from the repository root on Windows with PowerShell 7, .NET 10, stock game build 27255890 and the prepared BepInEx dependencies. Set `RATLAB_GAME_DIR` or pass `-GameDir`. The build uses the shared LocalPair project, launcher and LocalTrio profile guards.

## 离线编译 / Build only

~~~powershell
$p = './tests/RatLab.GoalsPair'
& "$p/prepare.ps1" -BuildOnly -Destination './.artifacts/goals-build'
~~~

只编译时无需 ZIP，不复制或启动游戏。直接编译仓库内的共享项目，产物写入目标旁的 `.goals` 目录。每次准备使用新路径。

No ZIP or game copies are needed for this build. Each preparation builds the shared project directly and places its output in a fresh sibling directory with the `.goals` suffix.

## 实机 / Live run

~~~powershell
$d = './.artifacts/goals-round'
& "$p/prepare.ps1" -Package './.artifacts/dist/RatLab-v27-Update.zip' -Destination $d
& "$p/run.ps1" -Destination $d -CheckOnly
& "$p/run.ps1" -Destination $d -Scenario All -Run
~~~

准备时读取同目录的 `SHA256SUMS.txt`，校验四插件包，创建隔离的房主和客机副本并预检。只有最后一条会启动游戏。已有游戏运行时会退出。测试使用本机回环、副屏、隐藏窗口、静音和独立档案，禁用 Steam。中止时在 `$d` 创建 `<运行代号>-abort` 空文件。

Keep the four-plugin ZIP with `SHA256SUMS.txt`. Preparation creates and checks both isolated copies. Only `-Run` starts the games. It refuses to run alongside an existing game. Both peers use loopback, hidden batch mode on monitor 2, silent audio and isolated profiles with Steam disabled. Create `$d/<token>-abort` to stop the run.

默认 `All` 先跑 `Native`，再在同一对副本中重新启动 `Expanded`。单跑时更换 `-Scenario`，每批有独立代号。两端均关职业，仅房主开原版任务增强、电脑混排、咬线换位、酒瓶重量、保险箱缺位和扩展任务池。原版任务点和法阵不移动。客机本机预设相反，靠房主下发的局次和任务开关生效。

`All` runs `Native` then `Expanded`, restarting the same two copies between batches. Each batch has a separate token. Both peers disable roles. Only the host enables task variants and the expanded pool. The original task sites and ritual stay put.

`Native` 和 `Expanded` 均核对「两桌吹烛」和「别让这杯溢了」关闭。`Expanded` 同时检查编号 1004 和 1005 已登记，只有开启的候选能被抽中。每批都核对四个插件为 0.0.27，对局频道为 `ratlab.advanced.v27`，状态消息为 300 字节。

Both scenarios verify that candles and pouring are off. Expanded also checks that goals 1004 and 1005 are registered while excluded from the draw. Each run checks the four 0.0.27 plugins, channel `ratlab.advanced.v27` and 300-byte state messages.

### 两边放水 / Sinks

用 `& "$p/run.ps1" -Destination $d -Scenario Sinks -Run` 单独运行。两局都只由房主开启「扩展任务优先」并只选「两边放水」。选用普通抽签会落空的种子，核对正式抽签把第二项换成两边放水，原版服务铃、酒瓶和备用电脑保留。

第一局客机鼠先开厨房，第二局房主鼠先开洗手间。单开时两边水位都应为零。双开后由厨师关掉先开的龙头，再由鼠重开。敲完铃的三秒锁内，厨师再尝试关水，水位和累计时间都应冻结。房主从原生处理器记录开关时刻，两端核对任务提示、恢复进度、累计八秒后的自动关阀与第二次锁定。最后推瓶，核对原生计分板和返厅清理。

探针在场景中寻找落脚点，把角色移到机关旁，检查距离后调用原版交互。只对酒瓶检查原生瞄准和按键提示。出生点寻路、龙头手动瞄准、声音效果和公网延迟需另验。

Run `-Scenario Sinks` separately. Only the host enables priority and selects the paired faucets. An ordinary miss must yield the second opening slot. The guest rat starts in the kitchen, then the host rat starts in the restroom. Both peers check the two water levels, a chef interruption, a restart, both three-second locks, eight cumulative seconds, automatic shutoff and native scores. The probe positions actors within reach and uses native interactions. It tests physical aiming only for the bottle. Routes, manual faucet aiming, sound and WAN delay remain untested.

### 别让这杯溢了 / Pour

用 `& "$p/run.ps1" -Destination $d -Scenario Pour -Run` 单独运行。沿用准备好的副本，仅房主开启这张扩展候选。探针固定原版候选顺序和抽签种子。第三张偷戒指应换成接酒，电脑仍在备用位。

两局各有一厨一鼠。推落酒瓶前看不到接酒提示。第一次锁定时不能开酒头，解锁后从接酒盘瞄准中间的把手，核对鼠方按键和任务书。接酒时敲铃触发第二次锁定，核对两端同一截止时间、杯量暂停和恢复。第一局客机鼠在 85～100 格内自己关阀。第二局房主鼠接到超量后喝一口，客机厨师在绿区关阀。两局第三分都应归开阀鼠，原版放空酒桶计时与备用电脑不变。

探针为角色摆位，再调用原生交互。按键提示和瞄准检查限鼠方开阀、关阀或喝酒前选中目标。厨师关阀检查距离和操作结果。断线归属用模拟检查，多头同时开、泄漏与溢出重接另有规则测试。真人走位、跨机延迟和断线重连需另验。

Run `-Scenario Pour` separately. The host enables only the pouring candidate. The probe stages a bottle, a bell, a third main goal and a spare computer. It checks both lock intervals and the replicated cup level. In round one the guest rat closes the tap in range. In round two the host rat drinks from an overfilled cup and the guest chef closes the tap. Both final points must go to the rat. The probe stages positions and invokes stock interactions. It checks rat aiming and prompts, plus chef reach and the outcome of closing. It does not measure travel, real disconnections or WAN timing.

### 两桌吹烛 / Candles

用 `& "$p/run.ps1" -Destination $d -Scenario Candles -Run` 单独运行。复用上述准备好的隔离副本。每局只有房主开启两桌吹烛，其他四个扩展候选关闭。第一局客机鼠从双人桌开始，第二局房主鼠从长桌开始。只在原版抽签阶段调整候选顺序和随机种子，生产代码须将第 3 项偷戒指替换为两桌吹烛，原版电脑留在第 4 个备用位。

先查未揭晓时没有交互，再推落酒瓶揭晓。两次主线锁定都要保住火焰和进度。第一支之后检查同一支和同桌型重发、任务书、短清单与侦察点，再敲铃触发第二次锁定。末支走原版扣星和计分，核对完成者、三分成绩、备用任务未用、普通吹烛计数和五支法阵茶蜡未变。探针为鼠定位桌面，检查瞄准和实际按键提示后调用原版交互，另送迟到和重复请求。验证不含出生点到桌面的走法、真人对抗或公网延迟。

Run `-Scenario Candles` separately. The guest rat starts at a table for two, then the host rat starts at the long table in the next round. The probe controls candidate order and the draw seed, checks both lock intervals, replays stale and duplicate requests, and compares stock flames, book text and scores on both peers. It positions the rat near each device and uses native interaction after checking aim. Travel and live opposition remain playtest questions.

### 原任务与复原 / Native

| 局次 | 操作鼠 | 核对 |
| --- | --- | --- |
| 1 | 客机 | 简单难度，推瓶 10 秒变 12.5 秒，红蓝绿紫所在原路径为 1230。两张纸都显示四格，同一位改成问号 |
| 2 | 房主 | 中等难度，推瓶 15 秒变 22.5 秒，红蓝绿紫所在原路径为 3012。每张纸只显示原有半段，缺位不能从另一张读到 |
| 3 | 客机 | 房主关闭任务总开关。保留子项配置，检查原题、酒瓶原时长与 16 个接线部件的原位，不计分即返厅 |

前两局先推瓶，再开保险箱，最后按原色序咬断四根线。真实输入前预摆老鼠和镜头，要求原生准星、球形交互候选和屏幕提示选择同一件机关，然后调用 `StartInteract`。推瓶中途松手，同一只鼠再次续推，房主核对两段耗时。保险箱在第三张卡，未揭晓时不显示合计。揭晓后仅完整任务书和鼠方按键显示合计，短清单与侦察标签均不展示。两纸完成首次填字后由房主分开发送两次原题原掩码，核对再次填字后的显示。检查原生星数、归属、两端 300 字节协议和下一局复原。

三局均使用原版对抗模式，关闭游戏内测试模式。探针控制任务候选顺序和扩展抽签种子，保证每局都抽到酒瓶、配电箱、保险箱和备用电脑。前两局仅房主探针在建立会话前按上表筛选局号，保留随机的密码缺位。客机从正式协议取得同一局号。正式插件仍按局号选变体。

接线题纸、原密码和电脑的随机操作数由游戏生成。两端在不同帧核对电脑首题和接线题纸保持一致。房主检查增强局有乘法和整除，关闭增强后只有原版加法。电脑保留为备用任务，不提交答案。两端在换色前记录四条原路径，每次咬断时核对判题颜色、整线和断线材质、铜头、网格、碰撞与已断位置，结束时核对 16 个原件都已还原。

The first two rounds use Easy and Medium, alternating the rat owner. Each tests a partial bottle push and same-player resume, hidden and revealed safe clues, separate native note refills, four physical cable bites, and three native awards. The third round turns the host task switch off and checks original geometry, notes, math and bottle duration. Actors and aim are staged. Interaction candidates, mesh hits and native RPCs remain live.

All three rounds use Versus with the game's test mode off. The probe stages the candidate order and expanded draw seed to keep the same four goals. Before opening the first two sessions the host probe selects an epoch for a 1.25× then a 1.5× push and cable paths 1230 then 3012 in red, blue, green, purple order. The random note slot is preserved. The guest receives that epoch through the live protocol.

The game generates the wiring card, safe code and initial computer operands. Both peers check that the first computer question and wiring card stay unchanged across frames. The host checks for multiplication and exact division in both enhanced rounds and only addition in the control. The probe never submits an answer to the reserve computer. Both peers check the original geometry, wire colors, intact and broken materials, copper tips, cut paths and restoration of all 16 parts.

### 扩展任务 / Expanded

| 局次 / Round | 老鼠 / Rat | 原版三次计分 / Three native scores |
| --- | --- | --- |
| 1 | 客机 / Guest | 厨房先开，双炉同时运行 → 铃铛 → 两门留缝。禁用双厕，无补纸。Kitchen microwave first, both running → bell → doors. Toilets disabled, no extra paper. |
| 2 | 房主 / Host | 储藏室先开，双炉同时运行 → 男厕四团、女厕四团 → 换门重计。Storage microwave first, both running → four papers per toilet → new door pair. |

第一局仅房主打开「扩展任务优先」。所选种子按普通抽签会把双炉放在备用位、门缝放在第三位。两端都应看到双炉排第一、门缝仍排第三、电脑留作备用。第二局关闭优先，照常抽签。客机本地预设始终关闭。

Only the host enables priority in round one. With the selected seed, the ordinary draw puts the microwaves in reserve and the doors third. Both peers must see the microwaves first, the doors third and the computer back in reserve. Round two restores the ordinary draw. The guest's local preference stays off.

房主核对补纸数量，两端核对任务池开关、任务书、纸团网络编号、剩余星数和计分者。任务锁暂停计时 3 秒，换门后同一对门须重新计满 8 秒。测试固定候选顺序和抽签种子，摆位后调用原版交互。覆盖范围不含真人瞄准、抽签概率和公网延迟。

The host checks paper supply. Both peers compare the selected goals, task text, paper IDs, stars and credited player. A three-second lock pauses the timer. A changed pair of doors needs eight fresh seconds. The probe controls candidate order, draw seed and actor placement, then invokes native interactions. Human aiming, natural draw odds and WAN latency remain untested.

## 复核 / Replay evidence

保留两个日志、`pair.json`、`expanded.json` 和 `<运行代号>-permit`。第一条只读，第二条在临时副本中改错，逐项检查拒绝原因。均不启动游戏。

Keep both logs, `pair.json`, `expanded.json` and `<token>-permit` together. The first command reads the evidence. The second alters temporary copies and checks each rejection reason. Neither launches the game.

~~~powershell
$token = '<token>'
& "$p/Check-PairEvidence.ps1" -Destination $d -Token $token
& "$p/Test-GoalsEvidence.ps1" -Destination $d -Token $token
~~~
