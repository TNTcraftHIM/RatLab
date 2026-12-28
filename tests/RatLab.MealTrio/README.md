# 大力士吞食与复活的三端验证

本目录的两个命令调用[标准三端](../RatLab.LocalTrio/README.md)的 `-Scenario Meal` 入口，共用连接、存档隔离、退出和插件核验。项目直接编译本目录的场景源码。

## 编译

在仓库根目录使用 PowerShell 7。需要本机原版 Build 27255890、.NET 10 和仓库的 BepInEx 依赖。用 `RATLAB_GAME_DIR` 或 `-GameDir` 指定游戏目录。只编译时不复制或启动游戏。

~~~powershell
$p = './tests/RatLab.MealTrio'
& "$p/prepare.ps1" -BuildOnly -Destination './.artifacts/meal-build'
~~~

若另传 `-SourceRoot`，该仓库须包含新版共用入口及同版 Meal 场景。

## 实机

先关闭其他测试和游戏进程。准备三个新的隔离副本时使用同一个四插件包，校验文件须和 ZIP 放在一起。仅最后一条会启动游戏。

~~~powershell
$d = './.artifacts/meal-round'
& "$p/prepare.ps1" -Package './.artifacts/dist/RatLab-v24-Update.zip' -Destination $d
& "$p/run.ps1" -Destination $d -CheckOnly
& "$p/run.ps1" -Destination $d -Run
~~~

房主为厨师，两名客机随机分配大力士和普通鼠，使用真实 NGO 回环连接。通用启动器保留无 Steam、静音和独立档案保护，检测到其他游戏进程便停止。退出前各端须回到大厅、断开连接并确认对局编号、角色状态和网络订阅已清理，随后再次核对存档和设置隔离。中止测试时在 `$d` 中创建名为 `<运行代号>-abort` 的空文件。

## 判据

三端先核对插件版本 `0.0.24`、进阶频道 `ratlab.advanced.v24`、236 字节状态帧和 21 字节进食请求。

1. 大力士连续三帧获得准星候选和可见按键提示，实体射线命中受害鼠。两次按下使用键都必须通过原版 `PerformInteractions`，显示「正在吃鼠」进度条。第一次松开取消，第二次读满 1 秒。房主只收到两份 21 字节的活鼠请求。
2. 仅目标客机两次看到「你要被吃了，快跑！」，记录实际字号、可见性和溢出。取消后警告消失，目标存活，大力士力量不变。
3. 吞食完成后，原版处理死亡与转鬼。检查旧身体退场、三端幽灵编号一致。幽灵通过法阵准星提示和使用键复活，消耗一次法阵次数，新鼠控制权归原玩家。
4. 大力士独享 35 点力量和 15 秒强化。对比强化内外各至少 12 个冲刺物理步，核对一次强化冲锋击退约 3.5 米、厨师眩晕约 1 秒及恢复。

测试摆位并提供按键边沿，使用原版点灯请求预先点燃蜡烛。吞食、取消和复活没有直接调用交互方法的备选路径。验证范围不含真人操作、寻找打火机、渲染像素、Steam 或外网延迟。

## 复核

保留三份原始日志、`trio.json` 与同一运行代号的许可标记。第一条只读，第二条在临时副本内逐项改错再验证拒绝，完成后清除这批副本。两者都不启动游戏。

~~~powershell
& "$p/Check-TrioEvidence.ps1" -Destination $d -Token '<运行代号>'
& "$p/Test-MealEvidence.ps1" -Destination $d -Token '<运行代号>'
~~~
