# 本机测试房

双击已有副本里的 **进入测试房.lnk**。快捷方式用 Windows PowerShell 5.1 在副屏静音启动游戏，打开菜单并暂停在「老鼠职业 → 欺诈师」。按 **Alt + F4** 退出。副本的实际版本见 `test-room.json`。

下文按当前开发树说明。已有副本不会自动更新。要试按住预览和新的地图分类，可[另建一个副本](#准备一次)。

## 选课和重来

用鼠标点选，或按 **PgUp / PgDn** 换分类、方向键选择、**回车** 进入。手柄用 **LB / RB** 换分类，方向键或左摇杆选择，**A** 进入，**B** 返回。**H** 打开或收起菜单，**R** 重练当前项目。菜单和提示跟随本次游戏语言，简体或繁体中文显示简体中文，其他语言显示英文。副本不保存设置。

[菜单](TestCatalog.cs)分 **8 类，共 94 项**。选中一项，右侧会显示练习目标和操作。

| 分类 | 项数 | 可以试什么 |
| --- | ---: | --- |
| 老鼠职业 | 11 | 萨满救人、侦察员隔墙侦察、飞鼠滑翔等 |
| 厨师流派 | 8 | 枪手决斗、放逐者落圈、赌徒猜碗等。选中流派后，右侧显示当前设备的按键 |
| 扩展任务 | 7 | 双炉、双厕、戒指和预订牌、抽纸、回头点灯、割面粉袋、烧餐巾 |
| 原版任务 | 18 | 按餐厅实际可抽取的任务选，包含破解电脑、打开保险箱和播放录像带 |
| 餐厅地图 | 8 | 原图自由走、六张手选图、随机大改 |
| 摆法与扩建 | 18 | 逐一选「每晚都不一样」的十种摆法，包括开放厨房和打烊搬家。另有六间扩建房和两种隔断 |
| 双任务小图 | 11 | 每张图有两个目标，先做哪项都行。六张图练按铃和触发警报，五张图练按铃和让水槽溢水 |
| 专项练习 | 13 | 抓鼠与开笼、挣扎、鼠夹、数独、破坏进度和鼠视角闯关等 |

### 按住预览，松开发动 · Hold to aim, release to cast

这三招都用原版冲刺键，默认 **左 Shift / RT**。改过键就看屏幕提示。轻点也能发动。

Use **Sprint** (default **Left Shift / RT**). The prompt follows your bindings. A quick tap also works.

| 厨师 | 怎么试 | How to play |
| --- | --- | --- |
| 枪手 · Gunslinger | 持枪按住冲刺键，沿红线瞄准。白圈套住陪练鼠时松开决斗。空手召回枪仍是点按 | Hold Sprint to aim along the red line. Release when a white ring surrounds the rat. Tap empty-handed to recall the gun. |
| 放逐者 · Exiler | 空手按住冲刺键，瞄准地面。松开留下光圈，鼠踩进来就换到鼠视角闯关 | With empty hands, hold Sprint to aim at the floor. Release to drop the ring. Play the trial as the rat that steps in. |
| 赌徒 · Gambler | 空手按住冲刺键，范围圈跟着你走。松开把圈留在原地。圈灭时随机抽一只合格的鼠，空圈不扣冷却 | With empty hands, hold Sprint to preview the ring. Release to place it. It picks a rat when it fades. No eligible rat means no cooldown. |

### 抽图与重开 · Draw or retry

**随机大改**从失重厅、每晚都不一样、血月烛海、盗梦镜厅、沉船餐厅和没画完的餐厅中等概率抽一张，跳过上次进入的重排图。抽到「每晚都不一样」时再从十种摆法中抽一种。按 **R** 重开当前布局。想重抽，按 **H** 再选一次「随机大改」。

**Random overhaul** draws from six maps and skips the last overhaul you played. Each remaining map has the same chance. **Different Every Night** adds a second draw from ten layouts. Press **R** to retry the same layout, or **H** and choose **Random overhaul** to draw again.

- **餐厅地图**　菜单里按主键盘 **1 / 2 / 3** 直达沉船餐厅、没画完的餐厅、血月烛海。进图后 **V** 切换老鼠和厨师，空手站稳按 **T** 到前厅。这三张图分别用 **G** 切换水位、对调白模、切换血月明暗。
- **每晚都不一样**　连续选这张图会避开上次的摆法。想单练开放厨房、打烊搬家或其他摆法，去「摆法与扩建」直接选。
- **Layouts & rooms** lets you pick any of the ten layouts directly, including **Open Kitchen** and **Closing Time**. Picking **Different Every Night** again skips the previous layout.

### 双任务小图 · Two-goal maps

每张小图都要连续按响服务铃。另一项任务看你选的图，**两项顺序不限**。两项都完成后会出现提示，单人练习不计胜负。

- **前六张**把餐厅里的房间重新排布。看计时器，出现指定数字时按响警报器。
- **后五张**包括随机拼房、码头、双闸回廊、折返廊和自制地图。打开水龙头，等水槽溢水。
- **自制地图**　先备份副本的 `Layouts/Practice.room`，再用自己的图替换。按 **H** 选「双任务小图 → 自制地图」重新读图，**R** 沿用已载入的图。

Complete both goals in either order. Ring the service bell repeatedly on every map. On the first six maps, trigger the alarm when the timer shows the target digit. On the other five, open the tap and let the sink overflow. Both goals count as practice, with no win or loss.

测试房已打开时，用 **Alt + Tab** 切回。若正在玩 Steam 版或无法确认现有游戏的来源，请先正常退出。普通启动允许本项目带 `.probe` 标记的隔离联机测试继续运行。自检要等所有 Rat Game 进程退出。

## 准备一次

需要 Windows x64、Rat Game Build 27255890、.NET 10 SDK 和 PowerShell 7。在仓库根目录运行。把示例路径换成含 `Rat Game.exe` 的原版游戏目录。

~~~powershell
$game = 'D:\SteamLibrary\steamapps\common\rat game'
./eng/prepare.ps1 -Offline
./extensions/TestRoom/New-TestRoom.ps1 -GameDir $game -Offline
~~~

第一条脚本复用 `.deps/` 中的 BepInEx 原包。还没有缓存时，按[维护手册](../../docs/maintenance.md#本地打包)准备加载器，测试房无需打包。第二条脚本按当前工作树的[版本号](../../Directory.Build.props)重建测试插件并准备新副本，完成后显示快捷方式的完整路径，不启动游戏。

默认目录为项目的 `.ratlab-local/TestRoom`。位于 `.ratlab-local/work/` 的开发工作树共用外层本机目录。要试新构建，请用 `-Destination` 指定该本机目录下的新路径。已有副本不会被覆盖。

## 验证与排查

在副本目录用 Windows PowerShell 5.1 或 PowerShell 7 运行。第一行只检查文件。其余命令各启动一组自检，分别是默认路线、地图和剩余入口。

~~~powershell
./Start-TestRoom.ps1 -CheckOnly
./Start-TestRoom.ps1 -SelfTest
./Start-TestRoom.ps1 -SelfTest -Group Maps
./Start-TestRoom.ps1 -SelfTest -Group Sweep
~~~

自检前请先退出所有 Rat Game 进程。每次 `-SelfTest` 只跑一组。省略 `-Group` 时运行 `Core`。要换组，替换示例中的 `Maps`。已有副本可选的分组以副本里的 `Start-TestRoom.ps1` 为准。

当前开发树的[六组自检路线](TestRoomChecks.cs)共 **123 步，覆盖 94 个不同入口**。选课和按 **R** 重来各算一步，每组最后都回到欺诈师。前五组共 75 步，去重后进入 47 项。`Core` 还会在暂停时检查全部 94 项的标题显示。

| 分组 | 步数 | 脚本检查的操作和结果 |
| --- | ---: | --- |
| `Core` | 19 | 格斗家、枪手、追猎者、电脑。枪手按住预览，先瞄空，再瞄到白圈松开入场，等超时后检查回场、掉枪和眩晕。抽一张纸再重来。割面粉袋和烧餐巾只查目标实物、初始进度和重置。「每晚都不一样」重练保留摆法。指定办公室与储藏室对调后再抽，检查跳过这套摆法，最后切到血月重练。 |
| `Rats` | 15 | 逐一进入 11 个鼠职。格斗家挣脱、欺诈师分身、傀儡师披上队友再放开、幽影静步和站定、通灵师离体归位、魔术师隔笼换位、塔罗师随机抽牌、萨满落雷救人、侦察员隔书柜侦察、飞鼠滑翔与空中换课、百变鼠抽到格斗家后的被抱提示。 |
| `Chefs` | 14 | 放逐者和赌徒按住预览、松开放圈。放逐者试命中与空圈，赌徒入场后等到选碗超时。循声者、守望者、隐行者、追猎者发动技能，牧羊人抓鼠、策反和放手。破坏进度只测服务铃短按取消和长按一次回退。送鼠进笼后换边，先中断开锁，再等开笼时机判定超时，核对结果上报、原版读条完成和队友出笼。 |
| `Tasks` | 8 | 双炉、双厕检查实际进度、扣星、计分和重来。原版保险箱、录像带和男厕只查开局任务与实物。 |
| `Maps` | 19 | 单练开放厨房后选随机大改，检查这次跳过「每晚都不一样」。另查打烊搬家、原图、失重厅、盗梦镜厅、沉船、白模和血月。沉船餐厅步行穿过水线，检查入水、回岸和换图后的水下效果。再查备货间、传菜间和两种隔断。在交错厨房和码头按铃，检查另一个机关能否交互。 |
| `Sweep` | 48 | 按菜单顺序进入前五组没选过的 47 项，检查标题、目标、操作提示、场景切换、当前选项和单机隔离。其中 14 项原版任务另查开局抽签、机关和初始状态。最后回到欺诈师。 |

`Sweep` 可独立运行。它按路线清单找遗漏项，不读取前五组的日志。检查「双任务小图 → 自制地图」时会读取副本里的 `Layouts/Practice.room`，新副本已放入一份码头地图。当前路线结束时应出现 `TEST ROOM SWEEP entries=47 catalog=94`。

自检会模拟部分按键，也会定位角色、调用原版交互。进入场景只说明该项能打开。完整通关、真人手柄操作、听感和多人联机仍需另验。运行结果以对应版本的日志为准。

自检等待进程退出，最多 5 分钟。退出码须为 0，本次日志须依次出现所选组名（如 `TEST ROOM CHECK GROUP Maps`）和 `TEST ROOM CHECKS COMPLETE failures=0`。自检失败或超时时，按终端给出的路径查看 `test-room-check-<组名>-<批次>.log`，可搜索 `TEST ROOM FAIL`。若游戏尚未退出，先正常关闭再测下一组。

**0.0.61 本机记录（2027-01-01）**　六组分批运行，六次启动器退出码均为 0。各日志的首个自检标记均与所选组名一致，结束时均为 `failures=0`。合计 123 步，按入口去重后共 94 项。最后一批 `Sweep` 跑了 49 步，补查 48 项，所用插件的 SHA-256 前缀为 `2B01107D`。其余五组使用较早的构建。

**0.0.61 后续副本**　`e97ae70d`（插件 SHA-256 前缀 `9ED40AD9`）同步了「快躲！」的本机判断、管口判定和赌徒与放逐者共用的圈边线，只完成编译、Windows PowerShell 5.1 快捷方式核对和文件校验，未重新启动游戏。以上记录均早于按住预览和本次地图分类调整。

双击启动失败时，窗口会显示原因，按回车关闭。副本通过隔离检查后，启动脚本也会把最近一次普通启动失败的原因写进副本的 `start-error.log`。进入游戏后看 `test-room.log`。若检查提示文件已变，保留原副本，重新准备一个新目录。

副本只加载 `RatLab.TestRoom.dll`。通过本地传输和空白档隔离游戏设置与存档。请用快捷方式启动，别直接双击 `Rat Game.exe`。这个插件不随联机包分发，也不要放进 Steam 安装目录或[练习房](../Practice/README.md)。
