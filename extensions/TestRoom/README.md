# 本机测试房

双击副本里的 **进入测试房.lnk**，游戏会在副屏静音启动，自动进入测试房并打开菜单。按 **Alt + F4** 退出。再次进入直接用同一个快捷方式，无需重新编译。

测试房已打开时，用 **Alt + Tab** 切回。若正在玩 Steam 版或无法确认现有游戏的来源，请先正常退出。普通启动允许本项目带 `.probe` 标记的隔离联机测试继续运行。自检要等所有 Rat Game 进程退出。

## 准备一次

需要 Windows x64、Rat Game Build 27255890、.NET 10 SDK 和 PowerShell 7。在仓库根目录运行。把示例路径换成含 `Rat Game.exe` 的原版游戏目录。

~~~powershell
$game = 'D:\SteamLibrary\steamapps\common\rat game'
./eng/prepare.ps1 -Offline
./extensions/TestRoom/New-TestRoom.ps1 -GameDir $game -Offline
~~~

第一条脚本复用 `.deps/` 中的 BepInEx 原包。还没有缓存时，按[维护手册](../../docs/maintenance.md#本地打包)准备加载器，测试房无需打包。第二条脚本单独重建测试插件并准备新副本，完成后显示快捷方式的完整路径，不启动游戏。

默认目录为项目的 `.ratlab-local/TestRoom`。位于 `.ratlab-local/work/` 的开发工作树共用外层本机目录。要试新构建，请用 `-Destination` 指定该本机目录下的新路径。已有副本不会被覆盖。

## 验证与排查

在副本目录运行以下命令。第一行只检查文件。第二行会单独启动一次自检，结束后核对退出码和本次日志。

~~~powershell
./Start-TestRoom.ps1 -CheckOnly
./Start-TestRoom.ps1 -SelfTest
~~~

启动失败时，窗口会显示原因，按回车关闭。副本通过隔离检查后，启动脚本也会把最近一次失败原因写进副本的 `start-error.log`。进游戏后看 `test-room.log`，自检看 `test-room-check-*.log`。若检查提示内容已变，保留原副本，重新准备一个新目录。自制图放在副本的 `Layouts/Practice.room`，换图前先备份。

副本只加载 `RatLab.TestRoom.dll`。通过本地传输和空白档隔离游戏设置与存档。请用快捷方式启动，别直接双击 `Rat Game.exe`。这个插件不随联机包分发，也不要放进 Steam 安装目录或[练习房](../Practice/README.md)。
