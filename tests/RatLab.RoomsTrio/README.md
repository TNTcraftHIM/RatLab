# 原房重组 D 的三端送笼与救援

房主控制厨师。两名客机按网络编号排序，第一只鼠被抓，第二只鼠开笼救援。房主在大厅选择原房重组 D 和普通主题，两名客机保留原始地图设置。进阶玩法关闭。铃位由正式地图模块抽取。

## 准备和运行

使用 PowerShell 7、.NET 10 SDK、原版游戏 Build 27255890 和已准备好的仓库依赖。在当前仓库根目录运行，设置 `RATLAB_GAME_DIR` 或传入 `-GameDir`。只编译以下测试探针和地图模块不会复制或启动游戏。

~~~powershell
$p = './tests/RatLab.RoomsTrio'
& "$p/prepare.ps1" -BuildOnly -Destination './.artifacts/rooms-trio-build'
~~~

实机需要同版本的六插件完整包及同目录的 `SHA256SUMS.txt`。本目录的两个命令调用[标准三端](../RatLab.LocalTrio/README.md)的 `-Scenario Rooms` 入口，编译本目录的探针，从完整包提取 MapLoader 和 Rooms。每次准备使用新目录。只有最后一条启动游戏。

~~~powershell
. './tests/RatLab.LocalPair/Release.ps1'
$version = Get-RatLabVersion
$package = Join-Path './.artifacts/dist' (Get-RatLabReleaseName $version)
$p = './tests/RatLab.RoomsTrio'
$d = './.artifacts/rooms-trio-round'
& "$p/prepare.ps1" -Package $package -Destination $d
& "$p/run.ps1" -Destination $d -CheckOnly
& "$p/run.ps1" -Destination $d -Run
~~~

三端共用原三端启动器的回环传输、静音、设置和存档隔离及退出保护。其他游戏进程仍在运行时，启动器会退出。若需停止，在目标目录建立 `<运行代号>-abort` 空文件。

## 核验边界

三端启动时分别调用已加载的[房型选择逻辑](../../extensions/RatLab.Rooms/NativeShortcutRoute.cs)，核对 6 个手选项的顺序和 15 种实际布局。手选顺序为 17、7、18、20、21、23。每种布局支持 2～16 人，拒绝 1 人和 17 人。网络房型 28 仍不可用。

- 「每晚都不一样」保存为 `Room = 7`。旧配置 8～10、12～16 和 22 归到 7。十种摆法使用房型 17～25 和 31，依次对应布局 1、2、3、4、8、9、11、12、13、16。逐个指定抽签索引，再轮流把每种房型作为上局结果，检查下一局只抽其余九种。
- 「随机大改」保存为 `Room = 11`。按手选顺序逐一验证六张图，抽到 7 号再遍历十种摆法。上一局是任意一种摆法时，下一局排除整张 7 号图。随机扩建仍只抽 1～5。
- 遍历全部 256 个房型编号，确认「每晚都不一样」只接受 17～25 和 31，「随机大改」只接受 17～27 和 29～32。

上述检查只验证选择逻辑。实机送笼仍使用原房重组 D，一厨两鼠。

- 按[踹机协议](../../docs/protocol.md#任务回退)核对消息编号与默认开关。房主预设显式关闭 `[Chef] TaskKick`，客机保留默认开启。原房重组不启动进阶对局，功能位仍为 0。
- 职业和任务默认开启。本场用[房主预设](host.ini.example)和[客机预设](../RatLab.LocalPair/one.ini.example)在三端显式关闭（`[Match] Enabled = false`、`Tasks = false`）。三端核对 11 种鼠职和 8 种厨师流派均默认勾选，包括塔罗师和赌徒。房主保留这些默认值，客机沿用自己的隐行者预设。从已加载的 Advanced 程序集核对进阶频道 `ratlab.advanced.` 加上 `$version`，算出每种[对局消息](../../docs/protocol.md#消息)的长度，与 [Wire.ps1](../RatLab.LocalPair/Wire.ps1) 对照。局号保持 0。开笼时机判定默认勾选，职业关闭时不生效。本场固定原房重组第 4 套，核对地图频道 `ratlab.rooms.7.` 加上 `$version`，读取 6 字节地图消息的副本。客机先收到提议再收到启动，房主收到两位客机各自的准备与建图确认。三端比较地图种子、铃位、主题、任务顺序、身体和控制人、铃、报警器、笼子及六个模块编号。
- 确认原版出生点后，测试把三人分别摆到笼门附近。关笼计分完成后将厨师移开并把救援者放到助跑起点，开门计分后让救援者离开门口。被抓鼠只在抓捕前定位一次。
- 鼠接近、厨师持鼠步行、救援鼠接近和出笼都走原版移动输入。使用键须由原版准星选中正确的鼠或笼子并通过 `PerformInteractions`。检查抓获、入笼、救出各计一次，开门能观察到读条，关门后两鼠都在笼外，星数仍为 2。
- 回厅应恢复 4 星并移除房间同步、地图、出生锚点和加载遮罩。断开后检查网络绑定和隔离状态。本项不覆盖从出生点到笼门的全程寻路、通关或公网延迟。

保留三份日志、许可标记和 `trio.json`。以下两条不会启动游戏。第一条只读，第二条逐项修改临时副本验证错误样本会被拒绝，结束时清理副本。

~~~powershell
& "$p/Check-TrioEvidence.ps1" -Destination $d -Token '<运行代号>'
& "$p/Test-RoomsTrioEvidence.ps1" -Destination $d -Token '<运行代号>'
~~~
