# 大力士与追猎者的三端回环验收

使用 Windows PowerShell 7、.NET 10 SDK、原版游戏 Build 27255890 和 v24 的完整包或更新包。先按[维护手册](../../docs/maintenance.md)准备锁定的 BepInEx 依赖。游戏目录由 RATLAB_GAME_DIR 或 -GameDir 指定。ZIP 旁边须有对应的 SHA256SUMS.txt。

## 准备与启动

在仓库根目录运行。默认准备房主厨师场景，加 `-GuestChef` 改为客机厨师。每次使用新的目录名。只检查两种探针的编译时运行下列两条命令。探针只写入目标目录下的 `build`，不会复制游戏。

~~~powershell
& './tests/RatLab.RushTrio/prepare.ps1' -BuildOnly -Destination './.artifacts/rush-build-host'
& './tests/RatLab.RushTrio/prepare.ps1' -BuildOnly -GuestChef -Destination './.artifacts/rush-build-guest'
~~~

实机验收需要另外准备隔离副本与预检文件，每组约 3.3 GB。

~~~powershell
$probe = './tests/RatLab.RushTrio'
$package = './.artifacts/dist/RatLab-v24-Update.zip'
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

本目录的两个命令调用[标准三端](../RatLab.LocalTrio/README.md)的 `-Scenario Rush` 入口。项目直接编译本目录的场景与[双端回环传输](../RatLab.LocalPair/LoopbackTransport.cs)。客机用 `one.ini.example`，房主用 `host.ini.example`。若另传 `-SourceRoot`，该仓库须包含新版共用入口及同版 Rush 场景。准备目录须位于仓库外或仓库的 `.artifacts` 下。

## 两组判据

三端须处于普通 Versus 同一局，使用相同的身体、控制人、布局、四插件版本与模块编号。厨师由玩家控制。两名鼠玩家自然抽取大力士和普通鼠。核对 `ratlab.advanced.v24` 频道、236 字节状态、40 字节事件以及 21 字节吃鼠请求的布局。吃鼠意图占 17 字节，局次占 4 字节。此处只吃原版奶酪，任意一端发出或收到吃鼠请求即失败。

房主配置不写两项费用，客机本地故意设置冲锋 33 点、拉扯 17 点。实收帧和本局设置都须采用正式插件的默认冲锋 35 点、拉扯 5 点、挣脱 20 次。房主生成原版奶酪，大力士本人拾取并吃完。检查读条中途、计分、物件消失和个人储备。奶酪不会赋予吃鼠强化。

### 房主厨师

- 第一顿吃满 100 点，推厨师后剩 65 点，抛队友后剩 30 点。比较大力士实际视角、客机的 8 字节请求、拥有端施放与停止包。房主给厨师的阶段 1 事件用 Y 传水平米数，三端实测默认击退约 3.5 米，队友仍抛约 2 米并核对弧顶高度。第二顿读条中仍有 30 点，吃完只补到 100 点。无障碍直道冲锋后剩 65 点，三端核对 2 米，拥有端按实际移动的物理步采集约 0.28 秒。
- 冲锋冷却中被抱，剩余 65 点用于 13 次拉扯。另测间隔小于 0.2 秒的连按和力量耗尽后再按，均不得扣费或触发动作。全程合计 18 次 F。房主厨师本地接收事件，两个客机都不得收到。第一击测约 0.38 米侧移、0.1 秒时约 5.37° 的转角和停按后保留的约 10° 偏角。通过原版手柄视角输入主动转回。第二击反向行走。第三击在转动中放下，检查立即停止侧移并保留当时的偏角，重新抓取后须剩 50 点力量。
- 大力士本人的挣脱条从 0/20 开始。第三次拉扯后放手重抓，前 3 次不再计入新抓持。最后力量为 0，界面和个人状态都须为 10/20。
- 后十击保持抱持。按房主每次发送的方向累加，全局左右次数差不得超过两次。重抱后的总转角按后十次方向计算。第四击与耗尽后的两段前进使用相同的六个物理步，逐步投影到厨师当前的正前方，核对拉扯时仍可前行且前进距离缩短。
- 厨师按原生胶囊的 skinWidth 设置离地高度。用 FixedUpdate 前后位置分别记录每个物理步，检查水平步长、垂直偏差和同一显示帧内的物理步数。相机偏角同时采集实际 Cam 方向。
- 追猎沿用房主默认设置，客机实际收到的时长、循迹加速和每只笼鼠加耗须分别为 20 秒、25% 和 15%。核对 Shift 触发时刻和三端的同一截止时间。原生入笼和救援使笼内人数从 0 变为 1 再回到 0，冲刺消耗倍率须依次为 1、1.15、1。房主另核对自由鼠与笼内鼠的饱食消耗比。厨师专属爪印、电脑题组、首题同步、已启用的电脑交互和可用的大门也在检查范围内。

### 客机厨师

- 房主只接收一次来自本局客机厨师的 5 字节就绪消息，操作码为 4。将它与大力士的 8 字节瞄准请求分别计数。第一次和第三次拉扯属于两次抓持，大力士的挣脱条两次均应为 1/20，力量分别为 95 和 85。

- 房主和另一客机分配两只鼠。房主当大力士时走原版嘲讽回调，客机当大力士时另核对 8 字节瞄准请求。三次有效拉扯分别核对房主指定的收件人、客机实际收到的 40 字节包、阶段 4、被抱鼠编号、左右方向、服务器时刻和事件分派。首尾两次检查正确持有时的真实横移和保留偏角，首次拉扯后由厨师主动修正视角。
- 第二次只在客机解码后暂缓一次 Tug.Apply，保留未经修改的原事件。厨师通过原生交互放下大力士，换抱普通鼠后将原事件交给同一路径。必须仍在 0.4 秒有效期内，且角色与控制权正确，才能据此判断旧乘客的事件未生效。核对应用时间戳未变化、脚下无漂移和相机稳定。普通鼠按 F 也不得拉扯。重新抱起大力士，第三次正常扣到 85 点。

脚本控制角色摆位和输入边沿。游戏提供原生交互与网络。结果不涵盖真人瞄准、Steam 邀请、物理麦克风、异地延迟或显示像素。客机厨师的第二次应用时序由测试主动改变，不能用它推断真实网络丢包率。

## 只读复核

运行完成会自动核验。以下命令可在保留的三份日志、trio.json 和许可标记上重查。最后一条会在临时副本中逐项改错并验证失败，适用于两组场景，不启动游戏。

~~~powershell
& "$probe/Check-TrioEvidence.ps1" -Destination $local -Token '<房主厨师运行代号>'
& "$probe/Check-GuestEvidence.ps1" -Destination $remote -Token '<客机厨师运行代号>'
& "$probe/Test-RushEvidence.ps1" -Destination $local -Token '<房主厨师运行代号>'
& "$probe/Test-RushEvidence.ps1" -Destination $remote -Token '<客机厨师运行代号>'
~~~
