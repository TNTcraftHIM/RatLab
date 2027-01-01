# 被抱拉扯、格斗家挣脱与追猎的三端回环验收

在 Windows 上使用 PowerShell 7、.NET 10 SDK、原版游戏 Build 27255890 和当前五插件完整包。先按[维护手册](../../docs/maintenance.md)准备锁定的 BepInEx 依赖。游戏目录由 RATLAB_GAME_DIR 或 -GameDir 指定。ZIP 旁边须有对应的 SHA256SUMS.txt。

## 准备与启动

房主、客机当厨师的两组都先进入原版大厅。房主等三端的 API 和 Advanced 版本核对通过后才开局。若上报不齐，探针停在大厅并报告超时。

在仓库根目录运行。默认准备房主厨师场景，加 `-GuestChef` 改为客机厨师。每次使用新的目录名。只检查两种探针的编译时运行下列两条命令。探针只写入目标目录下的 `build`，不会复制游戏。

~~~powershell
& './tests/RatLab.RushTrio/prepare.ps1' -BuildOnly -Destination './.artifacts/rush-build-host'
& './tests/RatLab.RushTrio/prepare.ps1' -BuildOnly -GuestChef -Destination './.artifacts/rush-build-guest'
~~~

实机验收需要另外准备隔离副本与预检文件，每组约 3.3 GB。

~~~powershell
$probe = './tests/RatLab.RushTrio'
. './tests/RatLab.LocalPair/Release.ps1'
$version = Get-RatLabVersion
$package = Join-Path './.artifacts/dist' (Get-RatLabReleaseName $version)
$local = './.artifacts/rush-host'
$remote = './.artifacts/rush-guest'
& "$probe/prepare.ps1" -Package $package -Destination $local
& "$probe/prepare.ps1" -Package $package -Destination $remote -GuestChef
& "$probe/run.ps1" -Destination $local -CheckOnly
& "$probe/run.ps1" -Destination $remote -CheckOnly
~~~

只有显式指定 -Run 会启动游戏。两个场景和其他本机游戏测试均须串行。若存在其他游戏进程，启动器会退出。需要中止时，在对应的游戏副本父目录下创建名为 <运行代号>-abort 的空文件。

~~~powershell
& "$probe/run.ps1" -Destination $local -Run
& "$probe/run.ps1" -Destination $remote -Run
~~~

本目录的两个命令调用[标准三端](../RatLab.LocalTrio/README.md)的 `-Scenario Rush` 入口。项目直接编译本目录的场景与[双端回环传输](../RatLab.LocalPair/LoopbackTransport.cs)。客机用 `one.ini.example`，房主用 `host.ini.example`。若另传 `-SourceRoot`，该仓库须包含共用入口及同版场景。准备目录须位于仓库外或仓库的 `.artifacts` 下。

## 两组共用判据

房主同时启用职业和任务（`[Match] Enabled = true`、`Tasks = true`），保留任务点与法阵换位，保留 `FillRoles = false`，显式关闭扩展任务池、随机电话、开笼时机判定、快速下药、鼠夹抹药和任务回退，个人状态里的 16 位 `Features` 为 0。此场景不应收到纸任务请求或反向提示。三端使用同一份完整包，校对局次、身体、控制人、布局和四个插件的模块编号。游戏分配一名追猎者、一只格斗家和一只普通鼠。普通鼠端临时改用英文，另两端使用简体中文。

两组都由房主关闭「鼠夹与受伤」（`[Match] Traps = false`）。客机本地保留鼠夹和开笼判定的开启预设，收到的对局状态帧仍须为 `TrapMeters = −1`。拉扯必须来自厨师和鼠双方确认的抱持。地夹、脱夹提示、机器厨师扣留和结束事件都视为异常。下文的救援指开笼，队友治疗另测。

探针按完整版本号核对频道，读取[对局消息](../../docs/protocol.md#消息)的副本，逐条核对种类、局次、长度和发送方向。预期长度见 [Wire.ps1](../RatLab.LocalPair/Wire.ps1)。每台客机每局只应收到一次开局数值 `Numbers`。客机厨师可向房主上报视野，本场两只鼠都不是侦察员，不能收到视野消息。

旧频道的日志用当批检查脚本复核。即使插件号相同，切换频道后也要用新包重测。

保留[房主](host.ini.example)和[客机](one.ini.example)预设间的差异。[探针](Exercise.cs)用 `PresetNumber` 分别核对配置项的默认值和本机预设，用 `LiveNumber` 额外核对本局生效值。

- 格斗家和追猎者在本局出场。房主省略 `[fighter] escape`，沿用默认的 8 次，客机本地设为 6 次。三端用 `LiveNumber` 核对本局均为 8 次，客机另查 `Numbers` 中的值。追猎者的 `time`、`speed`、`pressure` 也按这两处核对。
- 枪手、塔罗师和赌徒未出场，以下数值只查 `PresetNumber`。房主省略 `[gunslinger] stun`，默认值 15 表示决斗落败眩晕 1.5 秒，客机本地设为 30。塔罗师和赌徒默认勾选，三端预设均取消勾选。塔罗冷却、赌徒选人距离、猜碗时限和赌徒冷却在房主端依次为 30 秒、6 米、6 秒、30 秒，客机本地依次为 19 秒、3 米、2 秒、17 秒。

格斗家的爆发与挣脱分别冷却 45 秒。主动爆发才会获得 4 秒冲刺免耗。客机厨师就绪时发送一次操作码 4。两只鼠只使用原生 F 嘲讽，检查发送者、实际抓持和每次进度。

- [抓持探针](Grips.cs)在每帧 HUD 绘制后读取原生中央进度条、剩余次数和右下角的实际按键。普通鼠右下显示 `Struggle`，格斗家显示「挣扎」。普通鼠中央从 `Struggle · 2 more taps` 开始，按一次变成 `Struggle · 1 more tap` 和半条，再按一次短暂满条并归零。冷却中的格斗家同样每两次满条，左下保留冷却秒数。
- 格斗家能挣脱时，中央按房主配置的总次数累计。这里每次增加 1/8，第二次拉扯时保持 4/8，第七次显示「挣脱 · 再按 1 下」和 7/8。左下只写「被抱住」，不重复进度或连按提示。
- 每两次有效 F 产生一条 `Tug`（12 号），发力至少间隔 0.2 秒。核对乘客身体、方向、服务器时间和收件人。X 只能为 −1 或 1，Y、Z、Yaw 均为 0。累计左右次数之差不得超过两次。只有厨师本人处理事件，房主厨师在本机处理，客机厨师才接收网络包。两只鼠均不得收到事件。
- 第一次拉扯让厨师侧移约 0.38 米，0.1 秒时转动约 5.38°，最终身体、头部和第一人称镜头都保留约 10° 偏角。核对每个物理步的位移、垂直位置和俯仰，再用原版手柄视角输入转回。
- 换抱普通鼠后，连续 10 次有效 F 产生 5 次摇晃，仍然被抱。第 11 次只积半条，主动放下后进度清零。重新抓格斗家时检查从零开始，此前被抱时的进度也已清空。
- 重新抓住技能就绪的格斗家后，前 7 次有效 F 均未挣脱。第 8 次发出这次抓持的第 4 条事件，原生放手并撤下中央进度条。放手会中止摇晃，最后一次只核对拉扯消息的发送与接收分派。只有格斗家本人收到挣脱冷却，客机走一次 `Signal`，房主走本机回调。爆发仍就绪，厨师左下显示免疫倒计时。禁抓结束后再抓格斗家。冷却期间两次 F 仍能摇晃一次，进度回到 0，原冷却继续倒计时。

## 房主厨师

1. 先抓格斗家，第二次摇晃时反向行走，第三次转动中主动放下。确认侧移停止、保留当时偏角且能够操作。随后换抱普通鼠，对比相同六个物理步的前进距离，检查拉扯压低前进惯性，保留行走和交互。全程共 13 条拉扯事件，依次为开场 3 条、普通鼠 5 条、格斗家挣脱 4 条和冷却中 1 条。
2. 等格斗家的冲刺免耗结束，追猎者按 Shift 发动 20 秒追猎。只有厨师应显示前进方向的脚印。把普通鼠关进已打开的笼子，核对笼门立即关闭、关笼得分与关押数升至 1。格斗家开门救援得分后，普通鼠离笼，关押数回到 0，追猎截止时间不变。
3. 房主开启 `[Match] CageHunger`，客机本地关闭。首次送笼后，仅普通鼠的个人状态带 `CageMultiplier = 2`，英文提示显示 `Caged #1` 和 `Hunger drain ×2`。笼外格斗家的追猎消耗为 1.15 倍，笼内普通鼠自然消耗为 2 倍，两者比值约为 0.575。身体出笼后，三端倍率均为 0，提示消失。格斗家在关押前、关押中和救援后各记录至少 12 个原生冲刺物理步，体力消耗倍率依次为 1、1.15、1。
4. 三端核对电脑题面，房主逐题复算，确认含乘法和整除。若本局有电脑任务，普通鼠用原版键盘逐题提交。另检查已解锁的大门能否正常开合。

本场只查首次送笼和离笼后的即时倍率。普通开锁、主动离体后的归位或换身都保留本条命的累计次数。死亡后真正复活才重置次数，需在复活后再次送笼核对。这里没有通灵师，客机厨师就绪仍须使用动作码 4，收到死后借尸的动作码 5 应判为异常。

## 客机厨师

第二次摇晃时，探针在厨师端完成解码后暂缓一次 `Tug.Apply`。厨师主动放下格斗家并换抱普通鼠，在 0.4 秒有效期内重新提交原事件。旧乘客的拉扯必须被忽略，应用时间戳不变，位置漂移小于 0.012 米，镜头偏航变化小于 0.45°。普通鼠自己的第二次 F 则应产生正常位移。全程共 12 条拉扯事件，依次为开场 2 条、普通鼠 5 条、格斗家挣脱 4 条和冷却中 1 条。

探针在隔离副本内摆位并模拟按键，抓放和送笼调用原版交互，延迟检查只推迟一次已经收到的效果。日志回放只验证检查器的判定。真人操作、Steam 邀请、外网延迟和显示像素另验。

## 只读复核

运行完成会自动核验。以下命令可在保留的三份日志、trio.json 和许可标记上重查。最后两条会在临时副本中逐项改错并验证失败，适用于两组场景，不启动游戏。

~~~powershell
& "$probe/Check-TrioEvidence.ps1" -Destination $local -Token '<房主厨师运行代号>'
& "$probe/Check-GuestEvidence.ps1" -Destination $remote -Token '<客机厨师运行代号>'
& "$probe/Test-RushEvidence.ps1" -Destination $local -Token '<房主厨师运行代号>'
& "$probe/Test-RushEvidence.ps1" -Destination $remote -Token '<客机厨师运行代号>'
~~~
