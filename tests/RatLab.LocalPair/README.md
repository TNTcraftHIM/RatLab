# 同机双端验收

Windows x64 专用。两份独立的 Rat Game 运行实际发布包中的四个插件，使用原版 NGO 和 UnityTransport。辅助项目不加入解决方案、常规测试或发行包。

## 从成品复跑

使用 PowerShell 7、.NET 10 SDK 和原版 Build 27255890。把 `RATLAB_GAME_DIR` 指向本机游戏目录，预留两份副本的空间。在仓库根目录操作。成品 ZIP 与可信的 `SHA256SUMS.txt` 放在一起。加载器已按[维护手册](../../docs/maintenance.md)准备时可直接执行以下两条命令。

~~~powershell
./tests/RatLab.LocalPair/prepare.ps1 -Package ./.artifacts/dist/RatLab-v13.1-Update.zip -Destination ./.artifacts/pair
./tests/RatLab.LocalPair/run.ps1 -Destination ./.artifacts/pair
~~~

- 初次离线准备可在第一条命令加 `-LoaderArchive <官方 BepInEx 原包路径>`，调用 [eng/prepare.ps1](../../eng/prepare.ps1) 核对并填充开发缓存。也可用 `-GameDir` 指定游戏路径。完整包和升级包均可，准备时核对 ZIP 摘要，只提取固定路径的四个插件。加载器沿用仓库锁定的官方原包。
- 目标目录必须不存在且位于原游戏目录外。准备脚本核对四个插件与探针的程序集版本，创建 `host` 和 `one` 两份副本及各自的 `.probe`，最后将版本和摘要写入 `pair.json`。第二条命令可以重复执行。加 `-CheckOnly` 只检查版本、角色标记、插件清单和关键文件摘要。更换待测包或遇到旧版副本时，请另选新目录重新准备。
- 只通过脚本启动。它保留图形设备，以隐藏批处理、静音、低优先级运行，绑定 `127.0.0.1:27841`。若游戏已在运行则退出。探针禁用 Steam 初始化、大厅、测试分支查询、设置保存、成就和帽子解锁。进程内限时 240 秒，外层看护 276 秒。中断时先通知退出，必要时仅终止本次脚本启动且路径匹配的进程。

## 判据

四个插件和探针须与 [Directory.Build.props](../../Directory.Build.props) 的 `Version` 一致。探针在运行时读取四个插件的 BepInEx 元数据，独立核对[协议 v13](../../docs/protocol.md) 的频道 `ratlab.advanced.v13` 和 185 字节状态包。即使频道相同，也不能混用不同版本。

房主只开放侦察员与隐身鬼，客机本地关闭进阶。第一局客机当厨师，第二局同连接交换身份，第三局断开重建房间后换回。仅给本人控制的角色布置近距位置、模拟单帧按键。开局、控制、会话、动作请求和返回大厅均走原有路径。

两端核对局次、角色归属、地图、参数、控制权限和解绑。鼠端检查厨师材质、阴影及手电的渐隐与恢复。每局按两声进入、三声离开、立即再按两声进入，核对铃声事件来源与任务铃计数。第一局保持隐身约 12 秒。静音下观察 FMOD 创建请求和距离判断，无法据此评价实际听感。材质采样不覆盖最终像素、Steam 邀请、跨机延迟或大房表现。

运行脚本检查退出码并调用 [Check-PairEvidence.ps1](Check-PairEvidence.ps1)。每局以各端唯一的 `match` 为准，核对角色、对象归属和布局。三局的 `epoch` 必须非零且互异，同一局的两端记录、客机首帧和双方 `ROUND END` 必须使用同一局号。完成行须无失败，日志中也不能出现原生异常。

可用 `-HostLog`、`-GuestLog`、`-Token` 指定同一轮的两份 Unity 日志与启动代号单独复核。运行脚本会另传 `-PluginVersion` 核对目标版本，单独复核时省略此参数只检查两端记录的一致性。运行 `./tests/RatLab.LocalPair/Test-PairEvidence.ps1` 可用临时样本[回归检查脚本](Test-PairEvidence.ps1)，无需游戏。中止实机测试时可在副本父目录建立空文件 `<代号>-abort`。日志与副本只留在本机。
