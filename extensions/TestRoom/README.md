# 本机测试房

双击副本里的 **进入测试房.lnk**。快捷方式调用 Windows 自带的 Windows PowerShell 5.1，在副屏静音启动游戏并打开测试菜单。按 **Alt + F4** 退出。再次进入用同一个快捷方式，无需重新编译。

用鼠标选项目，或按 **PgUp / PgDn** 换分类、方向键选择、**回车** 进入。按 **H** 打开或收起菜单，按 **R** 重来。菜单和提示跟随本次游戏语言。选简体或繁体中文时显示简体中文，其他语言显示英文。副本不保存设置。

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

在副本目录用 Windows PowerShell 5.1 或 PowerShell 7 运行。第一行只检查文件，第二行启动默认自检，第三行单独检查地图。

~~~powershell
./Start-TestRoom.ps1 -CheckOnly
./Start-TestRoom.ps1 -SelfTest
./Start-TestRoom.ps1 -SelfTest -Group Maps
~~~

每次 `-SelfTest` 只跑一组。省略 `-Group` 时运行 `Core`。要换组，替换示例中的 `Maps`。

| 分组 | 主要检查 |
| --- | --- |
| `Core` | 菜单切换、激光决斗、电脑、抽纸、面粉袋与餐巾的初始状态、换图和重来 |
| `Rats` | 萨满、侦察员、百变鼠 |
| `Chefs` | 放逐者、牧羊人、破坏任务进度、抓鼠与开笼 |
| `Tasks` | 双炉、双厕和原版保险箱、录像带、男厕任务 |
| `Maps` | 原图、随机大改、手选地图、扩建、隔断和短局 |

自检等待进程退出，最多 5 分钟。退出码须为 0，本次日志须依次出现所选组名（如 `TEST ROOM CHECK GROUP Maps`）和 `TEST ROOM CHECKS COMPLETE failures=0`。自检失败或超时时，按终端给出的路径查看 `test-room-check-<组名>-<批次>.log`，可搜索 `TEST ROOM FAIL`。若游戏尚未退出，先正常关闭再测下一组。

双击启动失败时，窗口会显示原因，按回车关闭。副本通过隔离检查后，启动脚本也会把最近一次普通启动失败的原因写进副本的 `start-error.log`。进入游戏后看 `test-room.log`。若检查提示文件已变，保留原副本，重新准备一个新目录。自制图放在副本的 `Layouts/Practice.room`，换图前先备份。

副本只加载 `RatLab.TestRoom.dll`。通过本地传输和空白档隔离游戏设置与存档。请用快捷方式启动，别直接双击 `Rat Game.exe`。这个插件不随联机包分发，也不要放进 Steam 安装目录或[练习房](../Practice/README.md)。
