# 扩展任务双端验证 / Expanded goals on two peers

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
& "$p/prepare.ps1" -Package './.artifacts/dist/RatLab-v23-Update.zip' -Destination $d
& "$p/run.ps1" -Destination $d -CheckOnly
& "$p/run.ps1" -Destination $d -Run
~~~

准备时读取同目录的 `SHA256SUMS.txt`，校验四插件包，创建隔离的房主和客机副本并预检。只有最后一条会启动游戏。已有游戏运行时会退出。测试使用本机回环、副屏、隐藏窗口、静音和独立档案，禁用 Steam。中止时在 `$d` 创建 `<运行代号>-abort` 空文件。

Keep the four-plugin ZIP with `SHA256SUMS.txt`. Preparation creates and checks both isolated copies. Only `-Run` starts the games. It refuses to run alongside an existing game. Both peers use loopback, hidden batch mode on monitor 2, silent audio and isolated profiles with Steam disabled. Create `$d/<token>-abort` to stop the run.

| 局次 / Round | 老鼠 / Rat | 原版三次计分 / Three native scores |
| --- | --- | --- |
| 1 | 客机 / Guest | 厨房先开，双炉同时运行 → 铃铛 → 两门留缝。禁用双厕，无补纸。Kitchen microwave first, both running → bell → doors. Toilets disabled, no extra paper. |
| 2 | 房主 / Host | 储藏室先开，双炉同时运行 → 男厕四团、女厕四团 → 换门重计。Storage microwave first, both running → four papers per toilet → new door pair. |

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
