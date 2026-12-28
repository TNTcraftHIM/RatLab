# 大厅双端验收

Windows x64 专用。在同一台机器上打开一主一客两个隔离副本，检查大厅模组名单、房主设置同步和客机只读界面。可选项目不加入解决方案、常规测试或发行包。

## 准备与运行

使用 PowerShell 7、.NET 10 SDK、原版 Build 27255890 和经核验的整包或升级包。把 RATLAB_GAME_DIR 指向本机游戏目录，也可在准备时传 -GameDir。归档和可信的 SHA256SUMS.txt 放在一起。首次离线准备可附加 -LoaderArchive 指定 BepInEx 原包。

在仓库根目录运行以下命令。前两条只准备和预检。最后一条才会启动进程。

~~~powershell
./tests/RatLab.LobbyPair/prepare.ps1 -Package ./.artifacts/dist/RatLab-v19-Update.zip -Destination ./.artifacts/lobby
./tests/RatLab.LobbyPair/run.ps1 -Destination ./.artifacts/lobby -Scenario All -CheckOnly
./tests/RatLab.LobbyPair/run.ps1 -Destination ./.artifacts/lobby -Scenario All -Pictures -Run
~~~

- 每次准备使用空闲的新目录，预留三份游戏副本的空间。沿用[双端验收](../RatLab.LocalPair/README.md)的归档、加载器和原版文件校验。四个功能模块直接取自指定归档，探针单独编译。准备完成后可重复运行。若测试恰在房主切换开关期间中止，预检会拒绝错误的初始配置，此时换新目录重建。
- 默认 Both，两端都装 API、Config、QoL、Advanced。Missing 使用只有 API 和 Config 的另一份客机。All 依次验证两组，每次只启动房主和一个客机。可选 -Pictures 为两端各保存首页、名单、模块详情和厨师流派的离屏 JPEG。
- 探针链接[平台隔离](../RatLab.LocalPair/Isolation.cs)、[本机传输](../RatLab.LocalPair/LoopbackTransport.cs)与[临时存档路径](../RatLab.LocalTrio/TrioIsolation.cs)。启动时检查插件、关键文件摘要及角色标记。游戏已在运行时拒绝启动。进程使用隐藏批处理、低优先级、副屏参数及静音，保留图形设备。只允许连接 127.0.0.1 的 27841 端口，禁用 Steam、语音广播、设置保存和奖励。
- 探针限时 200 秒，外层看护 230 秒。若要中止，在副本父目录创建名为「本轮代号-abort」的空文件。看护先请求正常退出，超时仅处理由本次脚本启动且路径匹配的进程。

## 检查内容

房主临时切为简体中文，客机临时切为英文。检查原生用户名 host 与 one、两端实际加载的插件、网络编号及双方的上报清单。两端都能在大厅看到本地化的模组设置便签。打开面板前已有房主的设置快照。

探针通过原生输入查询提供单帧 F8。房主进入 LobbySettingsScreen，客机进入 PauseScreen 并隐藏原生的开始游戏菜单。用原生按钮的鼠标进入、按下、松开及离开事件翻页。检查名单的姓名、自己标记、版本、匹配或缺少信息。在模块详情中切换两名玩家，核对每项版本。缺件时需分别显示 advanced 和 qol 缺失。

房主开启进阶对抗、容量 12 人、魔术师与强化鼠夹关闭、稻草人 13 秒、隐行者关闭。客机本地值故意不同。客机依次查看对应子页，值行不得有按钮，也不能出现可编辑开关、步进或重置控件。保持双方均在厨师流派页，由房主点击启用隐行者再关闭。两次点击前均留出 0.75 秒稳定时间。记录从房主点击到客机显示新值的时间，两次各不超过 500 毫秒。检查原始设置快照的摘要、字节数和关键值，恢复后需与初始快照一致。

再次按 F8 返回大厅，客机普通暂停菜单须恢复。随后只在面板读取输入期间把本机鼠的第一人称视点放在便签前，并提供一次使用键输入。实际走插件的射线、距离、遮挡、交互优先级、按键提示和打开逻辑。客机通过 × 关闭并恢复原生布局。断开后清除名单和快照。

BepInEx 首次绑定时会补全配置。以绑定完成后的主菜单为起点，监听客机配置变更并比对初始及断开后的内存值、文件修改时间和内容摘要。缺件客机不应生成缺失模块的配置。

## 复查证据

两个进程正常退出后自动执行[证据检查](Check-LobbyEvidence.ps1)。保留同一轮代号下的 Unity 日志、设置快照、配置指纹、标记和预览。跨端文件只用于协调步骤、记录时间及比对结果，实际设置与成员信息由 NGO 传送。单独复核时传入副本目录和本轮代号。若仅复制了证据文件，另传 -PluginVersion 0.0.19。

~~~powershell
./tests/RatLab.LobbyPair/Check-LobbyEvidence.ps1 -Destination ./.artifacts/lobby -Token <本轮代号>
./tests/RatLab.LobbyPair/Test-LobbyEvidence.ps1
~~~

[检查器回归测试](Test-LobbyEvidence.ps1)只生成独立的模拟日志正反例，不启动游戏。真实双端也不覆盖异地 Steam、跨版本混联、完全没有 API 的客机、真人瞄准手感或持续快速切换。截图来自 HDRP 离屏渲染，供复核文字和布局。
