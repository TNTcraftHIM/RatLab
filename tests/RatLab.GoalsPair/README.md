# 任务异化与扩展任务双端验证 / Two-peer task checks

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

每局在原版大厅等两端上报同版 API 和 Advanced。房主预设只开任务，客机两个总开关均关。任务菜单比较开关状态和排列顺序，说明行可使用同版模块的本地化标签。

Both peers report matching API and Advanced versions before each round. The host enables tasks only. The guest disables both modes locally. Checks compare the state and order of task switches even when notes use compact localization tags.

**任务锁定。** `[Match] GoalLock` 默认开启，旧键 `GoalLockSeconds` 不再绑定。`Expanded` 和 `Relight` 的[测试预设](Fixture.ps1)都由房主开启锁定、客机本地关闭。两端在 F8 房规中都应看到房主已开启「任务锁定」。[大厅日志](Observe.cs)的 `lock=30` 是七鼠固定基准。每局一厨一鼠，[房主探针](Probe.cs)在开局时核对锁定时长为 30 × 54 / 60 = 27 秒。前两次扣星后，分别核对两端的锁定截止时间。更新探针后须重新准备副本，实机重跑两个场景。

**Task lock.** `[Match] GoalLock` defaults to on. The old `GoalLockSeconds` key is unbound. In both `Expanded` and `Relight`, the host enables the lock and the guest disables it locally. Both F8 snapshots must show the host’s switch on. The lobby log records the fixed seven-rat base as `lock=30`. At kickoff, the host checks that the lock lasts 27 seconds for one rat. Compare both peers’ deadlines after each of the first two scores. Prepare fresh copies and rerun both live scenarios with the updated probe.

~~~powershell
. './tests/RatLab.LocalPair/Release.ps1'
$version = Get-RatLabVersion
$package = Join-Path './.artifacts/dist' (Get-RatLabReleaseName $version)
$p = './tests/RatLab.GoalsPair'
$d = './.artifacts/goals-round'
& "$p/prepare.ps1" -Package $package -Destination $d
& "$p/run.ps1" -Destination $d -CheckOnly
& "$p/run.ps1" -Destination $d -Scenario Expanded -Run
& "$p/run.ps1" -Destination $d -Scenario Relight -Run
& "$p/run.ps1" -Destination $d -Scenario Kitchen -Run
& "$p/run.ps1" -Destination $d -Scenario Kick -Run
~~~

准备时读取同目录的 `SHA256SUMS.txt`，校验六插件完整包并取出四个基础插件，创建隔离的房主和客机副本并预检。只有带 `-Run` 的命令会启动游戏。各场景可分别运行，各用独立的运行代号。已有游戏运行时会退出。测试使用本机回环、副屏、隐藏窗口、静音和独立档案，禁用 Steam。中止时在 `$d` 创建 `<运行代号>-abort` 空文件。

Keep the six-plugin release ZIP with `SHA256SUMS.txt`. Preparation creates and checks both isolated copies. Only `-Run` starts the games. It refuses to run alongside an existing game. Both peers use loopback, hidden batch mode on monitor 2, silent audio and isolated profiles with Steam disabled. Create `$d/<token>-abort` to stop the run.

## 正式双端场景 / Expanded

需要对照警报时，给上面的 `-Scenario Expanded -Run` 加 `-Pictures`。在 `$d/<运行代号>/` 查看双炉的 `host-ovens.png`、`one-ovens.png` 和双厕的 `one-toilets.png`。探针只观察厨师收到的两个真实警报。日志中 `overlap=True` 表示两块屏幕区域相交，需看图判断是否遮挡。

To inspect the alerts, append `-Pictures` to the `Expanded` run. Open `host-ovens.png`, `one-ovens.png` and `one-toilets.png` under `$d/<token>/`. The probe observes both live alerts on the chef’s HUD. If the log shows `overlap=True`, check the picture for obscured markers.

默认运行 `Expanded`。`All` 保留为它的同义参数。两端关闭职业，房主打开任务异化和扩展任务池，关闭随机任务点、复活法阵和随机电话号码。核对两端收到的 F8 快照，「本局」页展示「任务异化」总开关，「任务」页依次列出扩展任务池、随机任务点、随机复活法阵、随机电话号码和任务锁定。两端保留 `CageCheck = true` 的默认值。纯任务局不开启开笼时机判定，纯任务消息里的 `Features` 保持 0，不能带标志位 16。隔离副本的房主预设将八个已撤下的旧键全部设为真，客机预设全部设为假。检查原值仍在文件内、插件不绑定这些键、两端房规没有这些选项，原版任务进度同步不带旧变体。两端预设都显式关闭 `GoalRelight`，只在点灯专项内临时打开。

两端核对四个插件版本均与 [Directory.Build.props](../../Directory.Build.props) 一致，频道为 `ratlab.advanced.` 加插件完整版本号。`Expanded` 收 `Tasks`，其中 `Features` 为两字节。含消息头的 `Tasks` 为 35 字节，`State` 为 310 字节。结束时可以在本地清理。若收到 `State` 的 `Off` 帧，须属于本局，且不能残留功能标记、幽影、决斗、放逐、召回或笼内倍率。格式见[联机协议](../../docs/protocol.md#消息)，预期长度见 [Wire.ps1](../RatLab.LocalPair/Wire.ps1)。本场客机逐条核对种类、局次和长度，再对照还原的 `Frame` 检查任务进度、锁定和职业状态。收到开局数值 `Numbers` 判失败。塔罗师和赌徒默认勾选，房主预设另行取消勾选。两端都应使用默认的 `Tuning`，不加载职业参数表。`RoleDefault` 读取配置项的默认值，保留两端各自的预设。格斗家挣脱次数默认为 8，决斗落败眩晕为 1.5 秒。塔罗冷却为 30 秒，赌徒选人距离、猜碗时限和赌徒冷却依次为 6 米、6 秒和 30 秒。房主不应收到客机的进阶消息。

`Expanded` runs by default. `All` remains an alias for it. Both peers disable roles and random phone numbers. Both snapshots must show **Task variants** on the **Match** tab. The **Tasks** tab lists More tasks, Shuffle task sites, Shuffle revive circle, Random phone number and Task lock in that order. Both peers keep the default cage timing setting on. Task-only rounds must leave the cage flag (16) clear in every task message. The host keeps all eight retired settings on in the fixture, the guest keeps them off. The probe checks the original values on disk, the active bindings, both copies of the lobby rules and the release binaries. The channel appends the full plugin version to `ratlab.advanced.`. `Expanded` receives `Tasks` and can close locally. The two-byte `Features` field brings the full sizes of `Tasks` and `State` to 35 and 310 bytes. An optional `State` with phase `Off` must match the current round and clear feature flags, the Wisp, duel, exile, gun recall and cage hunger. The [protocol](../../docs/protocol.md#消息) describes the format, and [Wire.ps1](../RatLab.LocalPair/Wire.ps1) holds the expected sizes. The guest checks the kind, epoch and size of every message and rejects any `Numbers`. It then compares task progress, locks and role state with the restored `Frame`. The Tarot Reader and Gambler are enabled by default. The host preset disables both. Both peers use default `Tuning` and load no role sheets. `RoleDefault` reads each setting’s declared default and leaves local presets intact. The Fighter defaults to 8 presses to escape and the duel loss stun to 1.5 seconds. The tarot cooldown is 30 seconds. The Gambler has a 6-metre range, a 6-second choice window and a 30-second cooldown. The host should receive no Advanced messages from the guest.

| 局次 / Round | 老鼠 / Rat | 三次计分 / Three native scores | 备用 / Reserve |
| --- | --- | --- | --- |
| 1 | 客机 / Guest | 厨房先开双炉 → 敲铃 → 推瓶 / Kitchen oven first, bell, bottle | 原版男厕 / Stock men's toilet |
| 2 | 房主 / Host | 储藏室先开双炉 → 男厕、女厕各投四团纸 → 推瓶 / Storage oven first, four papers per toilet, bottle | 电脑 / Computer |

两局都开启双炉和双厕。第一局原版男厕在未揭晓的备用位，双厕须退出候选，也不应补纸。第二局抽中双炉和双厕，房主只补足纸团缺额。两端逐个核对八张纸的网络编号、交付、提示和归属。

Both goals are enabled at kickoff. The guest observes every lobby selection. In round one the stock restroom reserve excludes the toilet pair. In round two a regular draw selects both approved tasks. Both peers check the eight replicated paper balls and the native awards.

两局都操作原版厨房门，留缝超过八秒无扩展进度或得分。前两次扣星后用原版交互尝试敲铃或推瓶，核对两端的截止时刻、冻结进度与解锁。末项瞄准原版酒瓶并检查按键、十秒时长、原生计分板和返厅清理。探针固定原版候选顺序和抽签种子，预摆角色后调用游戏交互。不覆盖真人走位、公网延迟和自然抽签概率。

Stock doors must give no credit after eight seconds. During each lock, the rat tries the bell or bottle. Both peers check the deadline, frozen progress and unlock. The probe then checks the final stock bottle prompt, duration, scoreboard and lobby cleanup. Candidate order, seed and actor positions are staged. It does not test human navigation, WAN latency or natural odds.

## 回头点灯 / Relight

用 `-Scenario Relight -Run` 单独跑两局，先由客机当鼠，再由房主当鼠。每局房主只在大厅内存里选中「回头点灯」（`GoalRelight`，任务 1008，掩码 128）。旧实验键 `GoalCandles` 仍不绑定。测试固定抽签种子，保留推瓶、敲铃和备用电脑，第三项由正式抽签替换为回头点灯。

1. 推瓶前点灯任务不可用。推瓶揭晓点灯任务后，在锁定期间通过原版交互和延迟请求复查火焰没有变化。
2. 简单难度下，解锁后空手吹灭长桌的两支真烛和另一张餐桌的一支蜡烛。只在第三支灭时向厨师报告该烛位置。空手重亮、重复操作不改进度。
3. 瞄准场景里的原版打火机，拾取后两端确认同一物件、持有人和所有权。按吹灭的逆序点回同三支。两局互换起手的烛。原版吹烛计数、其他桌烛和五支法阵烛均须保持原样。本场只检查法阵烛没有被误改，不触发幽灵复活。
4. 点回第三支时只扣一星，点灯任务占第二次计分。客机须依次收到 `TaskProgress` 的 0、16、32、48、64、80、96，最低字节高四位对应 0～6，低四位双炉进度为 0。锁内试敲铃，解锁后才用铃完成第三星，再查原生计分板和换局清理。

见[场景探针](RelightRound.cs)和[专项读证](Check-RelightEvidence.ps1)。探针预摆角色，瞄准后检查原生候选、提示和按键名，调用 `StartInteract` 执行动作。直接发送的五次蜡烛请求只测拒绝路径。不覆盖真人寻路、实际按键输入和跨机延迟。

Use `-Scenario Relight -Run` for two separate rounds with the guest and host taking turns as the rat. Only the host enables `GoalRelight` in memory. The retired `GoalCandles` key stays unbound. The bottle reveals the task. On Easy, the rat extinguishes two candles on the long table and a third on another table empty-handed, picks up a real lighter, then relights them in reverse order. Only the third extinguished candle should alert the chef. The bell finishes the round after both peers confirm the second award, lock and progress. The probe stages positions and calls native interactions after checking aim and prompts. It does not test physical key presses or route finding.

## 厨房与破坏进度 / Kitchen and Kick

`Kitchen` 用普通和节日主题各跑一局简单难度。老鼠叼刀割开第一袋面粉，重发同一请求不增加进度，割开另一袋才扣星。前三团纸叼到点燃的桌烛旁烧掉，第四团放到餐桌上用打火机点燃。两端核对实物、六次使用键操作和两次扣星。客机当鼠时，房主收到六次操作加一次重发。

`Kitchen` runs on Easy in the regular and holiday restaurants. Cut one flour sack and replay the request to check that progress stays at one. Cutting a different sack earns the first award. Burn three held paper balls at lit table candles and use a lighter on a fourth paper ball resting on a table. Check six Use presses, two awards and, for the guest rat, seven requests including the replay.

`Kick` 共六局。第三、四局同时开启破坏进度和抽纸，`Features` 为 384，其余为 128。客机老鼠的抽纸请求含头 13 字节。已揭晓且计分的抽纸操作无需房主另发 5 字节的纯特效消息，收到即判失败。

`Kick` expects `Features` = 384 in rounds three and four with sabotage and paper enabled, and 128 in all other rounds. Guest rat paper requests are 13 bytes including the header. A scored pull already updates progress, so a separate five-byte paper effect from the host fails this check.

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
