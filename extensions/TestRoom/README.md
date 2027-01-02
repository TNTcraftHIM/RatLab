# 本机测试房

双击已有副本里的 **进入测试房.lnk**。快捷方式用 Windows PowerShell 5.1 在副屏静音启动游戏，打开菜单并暂停在「老鼠职业 → 欺诈师」。按 **Alt + F4** 退出。副本的实际版本见 `test-room.json`。

测试房每次启动都使用当前版本的职业默认值。不会继承上一版测试房的调参，也不会写回联机设置。只有更换测试插件才会更新玩法。

## 选课和重来

用鼠标点选，或按 **PgUp / PgDn** 换分类、方向键选择、**回车** 进入。手柄用 **LB / RB** 换分类，方向键或左摇杆选择，**A** 进入，**B** 返回。**H** 打开或收起菜单，**R** 重练当前项目。菜单和提示跟随本次游戏语言，简体或繁体中文显示简体中文，其他语言显示英文。副本不保存设置。

[菜单](TestCatalog.cs)分 **7 类，共 83 项**。选中一项，右侧会显示练习目标和操作。

| 分类 | 项数 | 可以试什么 |
| --- | ---: | --- |
| 老鼠职业 | 11 | 萨满救人、侦察员隔墙侦察、飞鼠滑翔等 |
| 厨师流派 | 8 | 枪手决斗、放逐者落圈、赌徒猜碗等。选中流派后，右侧显示当前设备的按键 |
| 扩展任务 | 7 | 双炉、双厕、戒指和预订牌、抽纸、回头点灯、割面粉袋、烧厕纸团 |
| 原版任务 | 18 | 按餐厅实际可抽取的任务选，包含破解电脑、打开保险箱和播放录像带 |
| 餐厅地图 | 8 | 原图自由走、六张手选图、随机大改 |
| 摆法与扩建 | 18 | 逐一选「每晚都不一样」的十种摆法，包括开放厨房和打烊搬家。另有六间扩建房和两种隔断 |
| 专项练习 | 13 | 抓鼠与开笼、押送、挣扎、鼠夹、数独、破坏进度、两种傀儡师替身、躲避监听、观察隐行者、鼠视角跳缝和方向挑战、任务点巡览 |

### 塔罗师 · Tarot Reader

贴近并对准陪练，看到「替队友抽牌」后按 **F**。想试「翻牌自救」，按 **T** 选死神，移开准星按 **F** 给自己抽。第一次死后，等能控制幽灵就再按 **F**。翻出愚者，等抽牌冷却结束再按 **F**。复活后再死就不能自救了。

Get close and aim at the other rat. Press **F** when you see **Draw for ally**. To try **Draw to revive**, press **T**, choose Death, look away and press **F** to draw for yourself. Press **F** as soon as you control your ghost. If you get The Fool, wait for the draw cooldown and press **F** again. You can only do this after your first death.

### 牧羊人 · Shepherd

靠近清醒的鼠按 **E** 抓住它，按 **左 Shift** 策反，再按 **E** 放下。切到内鬼后，面向其他鼠按 **F** 报点。切回厨师后，**3 秒内**按 **左 Shift** 传送。按 **R** 重练，试着朝没鼠的地方报出自己的位置。两次都在报点时消耗内鬼 50 点饱食度。按 **G** 切回内鬼，空手按 **Y** 拿奶酪。

Press **E** to grab an awake rat, **Left Shift** to recruit it and **E** to let go. As the Mole, face the other rats and press **F** to ping them. Back as chef, press **Left Shift** within **3 seconds** to teleport. Press **R** to retry with no rats in sight and ping your own position. Either ping costs 50% Fullness when sent. Press **G** to play as the Mole again and **Y** for cheese with an empty mouth.

### 按住预览，松开发动 · Hold to aim, release to cast

这三招都用原版冲刺键，默认 **左 Shift / RT**。改过键就看屏幕提示。轻点也能发动。

Use **Sprint** (default **Left Shift / RT**). The prompt follows your bindings. A quick tap also works.

| 厨师 | 怎么试 | How to play |
| --- | --- | --- |
| 枪手 · Gunslinger | 持枪按住冲刺键，沿红线瞄准。白圈套住陪练鼠时松开决斗。空手召回枪仍是点按 | Hold Sprint to aim along the red line. Release when a white ring surrounds the rat. Tap empty-handed to recall the gun. |
| 放逐者 · Exiler | 空手按住冲刺键，瞄准地面。松开留下光圈，鼠踩进来就换到鼠视角闯关 | With empty hands, hold Sprint to aim at the floor. Release to drop the ring. Play the trial as the rat that steps in. |
| 赌徒 · Gambler | 空手按住冲刺键预览，不扣冷却。松开放圈，0.5 秒后随机抽一只合格鼠。只有圈内能被抽中的鼠会看到感叹号、听到提示音。进入准备阶段冷却 30 秒。放空或落圈后中断，从收圈起等 5 秒 | Hold Sprint empty-handed to preview without starting a cooldown. Release to place the ring. After 0.5s it picks a random eligible rat. Only eligible rats inside see the exclamation mark and hear the warning. Setup starts a 30s cooldown. On a miss or interruption after placement, wait 5s from when the ring closes. |

### 抽图与重开 · Draw or retry

**随机大改**从失重厅、每晚都不一样、血月烛海、盗梦镜厅、沉船餐厅和没画完的餐厅中等概率抽一张，跳过上次进入的重排图。抽到「每晚都不一样」时再从十种摆法中抽一种。按 **R** 重开当前布局。想重抽，按 **H** 再选一次「随机大改」。

**Random overhaul** draws from six maps and skips the last overhaul you played. Each remaining map has the same chance. **Different Every Night** adds a second draw from ten layouts. Press **R** to retry the same layout, or **H** and choose **Random overhaul** to draw again.

- **餐厅地图**　菜单里按主键盘 **1 / 2 / 3** 直达沉船餐厅、没画完的餐厅、血月烛海。进图后 **V** 切换老鼠和厨师，空手站稳按 **T** 到前厅。这三张图分别用 **G** 切换水位、对调白模、切换血月明暗。
- **每晚都不一样**　连续选这张图会避开上次的摆法。想单练开放厨房、打烊搬家或其他摆法，去「摆法与扩建」直接选。
- **Layouts & rooms** lets you pick any of the ten layouts directly, including **Open Kitchen** and **Closing Time**. Picking **Different Every Night** again skips the previous layout.

### 扩展任务 · Extra tasks

任务书按本局难度显示目标数量。下表按简单、中等、困难排列。

| 任务 | 怎么做 | How to play |
| --- | --- | --- |
| 抽纸 · Paper towels | 抽满 20 张。掉出的厕纸团可以捡，最多同时在场 4 团。达到上限后继续抽仍计数 | Pull 20 towels. Up to four loose paper balls can be out at once. Further pulls still count. |
| 回头点灯 · Relight | 任选 3、4 或 5 支餐桌蜡烛，空手全部熄灭，再叼打火机点回同一批 | Blow out any 3, 4 or 5 table candles with empty hands. Use a lighter to relight those same candles. |
| 割面粉袋 · Flour sacks | 叼刀割开 2、3 或 4 个不同的面粉袋。原版推荐档按总人数（含厨师）分为 1～3 人、4～5 人、6 人及以上。袋子不足时割完现有的就够 | Carry a knife and cut 2, 3 or 4 different sacks. The game recommends these targets for 1–3, 4–5 or 6+ players, including the chef. If there are fewer sacks, cut them all. |
| 烧厕纸团 · Napkins | 烧掉 4、5 或 6 个厕纸团。叼纸靠近亮着的桌烛，也可以用打火机点燃餐桌上的厕纸团 | Burn 4, 5 or 6 paper balls. Hold each one to a lit candle or light it on a dining table with a lighter. |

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

当前开发树的[六组自检路线](TestRoomChecks.cs)共 **111 步，覆盖 83 个不同入口**。选课和按 **R** 重来各算一步，每组最后都回到欺诈师。前五组共 72 步，去重后进入 45 项。`Core` 还会在暂停时检查全部 83 项的标题显示。

| 分组 | 步数 | 脚本检查的操作和结果 |
| --- | ---: | --- |
| `Core` | 19 | 格斗家、枪手、追猎者、电脑。枪手按住预览，先瞄空，再瞄到白圈松开入场，等超时后检查回场、掉枪和眩晕。抽一张纸，检查生成可捡的厕纸团，重开后检查旧厕纸团已回收。割面粉袋和烧厕纸团只查目标实物、初始进度和重置。「每晚都不一样」重练保留摆法。指定办公室与储藏室对调后再抽，检查跳过这套摆法，最后切到血月重练。 |
| `Rats` | 15 | 逐一进入 11 个鼠职。格斗家挣脱、欺诈师分身、傀儡师披上队友再放开、幽影静步和站定、通灵师离体归位、魔术师隔笼换位、塔罗师贴身瞄准陪练随机代抽、萨满落雷救人、侦察员隔书柜侦察、飞鼠滑翔与空中换课、百变鼠抽到格斗家后的被抱提示。 |
| `Chefs` | 14 | 放逐者和赌徒按住预览、松开放圈。放逐者试命中与空圈，赌徒先让陪练出圈，核对[收圈后的冷却](../../docs/design.md#赌徒)。再抽中陪练，查厨师端没有感叹号、命中用完整冷却，等到选碗超时。循声者、守望者、隐行者、追猎者发动技能。牧羊人抓鼠、策反和放手，再核对报点扣费、切回厨师和传送。破坏进度只测铃铛短按取消和长按一次回退。送鼠进笼后换边，先中断开锁，再等开笼时机判定超时，核对结果上报、原版读条完成和队友出笼。 |
| `Tasks` | 8 | 双炉、双厕检查实际进度、扣星、计分和重来。原版保险箱、录像带和男厕只查开局任务与实物。 |
| `Maps` | 16 | 单练开放厨房后选随机大改，检查这次跳过「每晚都不一样」。另查打烊搬家、原图、失重厅、盗梦镜厅、沉船、白模和血月。沉船餐厅步行穿过水线，检查入水、回岸和换图后的水下效果。再查备货间、传菜间和两种隔断。 |
| `Sweep` | 39 | 按菜单顺序进入前五组没选过的 38 项，检查标题、目标、操作提示、场景切换、当前选项和单机隔离。其中 14 项原版任务另查开局抽签、机关和初始状态。回头点灯只查开局有可操作的亮烛和本局所需支数。最后回到欺诈师。 |

`Sweep` 可独立运行。它按路线清单找遗漏项，不读取前五组的日志。当前路线结束时应出现 `TEST ROOM SWEEP entries=38 catalog=83`。

自检会模拟部分按键，也会定位角色、调用原版交互。进入场景只说明该项能打开。完整通关、真人手柄操作、听感和多人联机仍需另验。运行结果以对应版本的日志为准。

自检等待进程退出，最多 5 分钟。退出码须为 0，本次日志须依次出现所选组名（如 `TEST ROOM CHECK GROUP Maps`）和 `TEST ROOM CHECKS COMPLETE failures=0`。自检失败或超时时，按终端给出的路径查看 `test-room-check-<组名>-<批次>.log`，可搜索 `TEST ROOM FAIL`。若游戏尚未退出，先正常关闭再测下一组。

**0.0.63 本机抽查**　分两批在单机隔离副本运行，均以 `failures=0` 结束。以下记录没有覆盖所有关卡的完整通关流程。

- `Core`（`931B191C`）浏览了 83 个入口，通过 19 步检查。枪手用餐厅的空枪进入决斗，获得 4 发临时弹，射空一次只扣临时弹。超时回场后能拾起原来的空枪。抽纸任务生成了能拾取的厕纸团。
- `Maps`（`8B6917C6`）通过 16 步检查。老鼠沿斜坡步行入水，镜头没入水面第一帧滤镜开始生效。走回岸上强度归零，重开沉船或切到其他地图后旧滤镜已销毁。

双击启动失败时，窗口会显示原因，按回车关闭。副本通过隔离检查后，启动脚本也会把最近一次普通启动失败的原因写进副本的 `start-error.log`。进入游戏后看 `test-room.log`。若检查提示文件已变，保留原副本，重新准备一个新目录。

副本只加载 `RatLab.TestRoom.dll`。通过本地传输和空白档隔离游戏设置与存档。请用快捷方式启动，别直接双击 `Rat Game.exe`。这个插件不随联机包分发，也不要放进 Steam 安装目录或[练习房](../Practice/README.md)。
