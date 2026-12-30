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
. './tests/RatLab.LocalPair/Release.ps1'
$version = Get-RatLabVersion
$package = Join-Path './.artifacts/dist' (Get-RatLabReleaseName $version)
$p = './tests/RatLab.GoalsPair'
$d = './.artifacts/goals-round'
& "$p/prepare.ps1" -Package $package -Destination $d
& "$p/run.ps1" -Destination $d -CheckOnly
& "$p/run.ps1" -Destination $d -Scenario Expanded -Run
~~~

准备时读取同目录的 `SHA256SUMS.txt`，校验六插件完整包并取出四个基础插件，创建隔离的房主和客机副本并预检。只有最后一条会启动游戏。已有游戏运行时会退出。测试使用本机回环、副屏、隐藏窗口、静音和独立档案，禁用 Steam。中止时在 `$d` 创建 `<运行代号>-abort` 空文件。

Keep the six-plugin release ZIP with `SHA256SUMS.txt`. Preparation creates and checks both isolated copies. Only `-Run` starts the games. It refuses to run alongside an existing game. Both peers use loopback, hidden batch mode on monitor 2, silent audio and isolated profiles with Steam disabled. Create `$d/<token>-abort` to stop the run.

## 正式双端场景 / Expanded

本版只运行 `Expanded`。`All` 保留为同义参数。两端关闭职业，房主打开原版任务增强和扩展任务池，关闭随机任务点、复活法阵和随机电话号码，状态帧 `Features` 保持 0。隔离副本的房主预设将八个已撤下的旧键全部设为真，客机预设全部设为假。检查原值仍在文件内、插件不绑定这些键、两端房规没有这些选项，原版任务进度同步不带旧变体。

两端核对四个插件版本均与 [Directory.Build.props](../../Directory.Build.props) 一致，频道为 `ratlab.advanced.v42`。纯任务包为 33 字节（4 字节局次与 29 字节 `TaskFrame`）。职业局和 `Off` 沿用 379 字节完整包（4 字节局次与 375 字节 `Frame`）。本场客机逐包检查纯任务布局，再对照还原的 `Frame` 检查任务进度、锁定和职业默认值。房主不应收到客机的进阶消息。

Only `Expanded` runs in this build. `All` is an alias. Both peers disable roles and random phone numbers. The host keeps all eight retired settings on in the fixture, the guest keeps them off. The probe checks the original values on disk, the active bindings, both copies of the lobby rules and the release binaries. On `ratlab.advanced.v42`, task-only packets use 33 bytes. Role matches and `Off` retain the full 379-byte packet. Both sizes include the four-byte epoch. The guest compares task progress, locks and role defaults with the restored `Frame`. The host should receive no Advanced messages from the guest.

| 局次 / Round | 老鼠 / Rat | 三次计分 / Three native scores | 备用 / Reserve |
| --- | --- | --- | --- |
| 1 | 客机 / Guest | 厨房先开双炉 → 敲铃 → 推瓶 / Kitchen oven first, bell, bottle | 原版男厕 / Stock men's toilet |
| 2 | 房主 / Host | 储藏室先开双炉 → 男厕、女厕各投四团纸 → 推瓶 / Storage oven first, four papers per toilet, bottle | 电脑 / Computer |

两局开启双炉和双厕。第一局房主依次试选双炉与双厕、单选双炉、全关、单选双厕、单选偷窃、三项全开，最后恢复双炉与双厕，打开扩展任务优先。原版男厕在未揭晓的备用位，双厕仍须退出候选，不应补纸。普通抽签会让双炉落在备用位，正式优先规则须把双炉移至第一位并恢复备用男厕。第二局关闭优先，按普通抽签选中双炉和双厕，房主只补足纸团缺额，两端逐个核对八张纸的网络编号、交付、提示和归属。

Both goals are enabled at kickoff. The guest observes every lobby selection. In round one the stock restroom reserve excludes the toilet pair. Priority moves the ovens from reserve to the first slot and restores the original reserve. In round two a regular draw selects both approved tasks. Both peers check the eight replicated paper balls and the native awards.

两局都操作原版厨房门，留缝超过八秒无扩展进度或得分。前两次扣星后用原版交互尝试敲铃或推瓶，核对两端三秒锁的截止时刻、冻结进度与解锁。末项瞄准原版酒瓶并检查按键、十秒时长、原生计分板和返厅清理。探针固定原版候选顺序和抽签种子，预摆角色后调用游戏交互。不覆盖真人走位、公网延迟和自然抽签概率。

Stock doors must give no credit after eight seconds. The probe exercises two three-second locks per round, then checks the final stock bottle prompt, duration, scoreboard and lobby cleanup. Candidate order, seed and actor positions are staged. It does not test human navigation, WAN latency or natural odds.

旧 `Native`、`Candles`、`Pour`、`Sinks` 保留研究代码。只可给下面的离线复核命令显式追加 `-Archive` 复查对应的旧实验日志，不计入正式验收。

The old variant scenarios are archived. Only the offline replay commands below accept `-Archive` for these historical logs. They cannot launch or qualify a release run.

## 复核 / Replay evidence

保留两个日志、`pair.json`、`expanded.json` 和 `<运行代号>-permit`。第一条只读，第二条在临时副本中改错，逐项检查拒绝原因。均不启动游戏。

Keep both logs, `pair.json`, `expanded.json` and `<token>-permit` together. The first command reads the evidence. The second alters temporary copies and checks each rejection reason. Neither launches the game.

~~~powershell
$token = '<token>'
& "$p/Check-PairEvidence.ps1" -Destination $d -Token $token
& "$p/Test-GoalsEvidence.ps1" -Destination $d -Token $token
~~~
