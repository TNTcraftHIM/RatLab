# 维护手册

先看[工程分层](README.md)和[历史验证边界](verification.md)。在仓库根目录运行 `python -B eng/verify.py` 可复现便携检查。`--content-only` 只用 Python 核对仓库、运行 Python 测试并生成图鉴。接着执行 `node guide/test_score.cjs` 可单独复核试算逻辑、导出与[手册表格](roles.md)。完整检查和打包都会执行这两步。已在本机缓存依赖且当前没有联网条件时，`--offline` 在锁定恢复时跳过 NuGet 在线审计，CI 仍按默认设置审计。本机补丁和打包另按下文执行。

## 工具与本机输入

| 依赖 | 用途 |
| --- | --- |
| Windows x64、Rat Game 本机 Steam 副本 | 游戏和 Unity 程序集，包括 `Rat Game_Data/Managed/Sirenix.Serialization.dll`。仅本地编译引用，不装入插件包 |
| .NET 10 SDK | 构建目标 netstandard2.1 的插件和 net10.0 测试 |
| PowerShell 7、Python 3.10+ | 构建编排、离线图鉴、归档和校验 |
| Node.js 20+ | 执行工作台计分与示例测试，使用内置模块，无需安装 npm 依赖 |
| BepInEx 5.4.23.5 Windows x64 | 加载器与 HarmonyX。准备脚本固定原始压缩包的 SHA-256 |

### 只核对现有更新包

只查朋友传来的 ZIP 时保留原件。Windows 自带命令可直接核对文件摘要和整个归档目录。把路径换成实际文件。

~~~powershell
$file = (Get-Item -LiteralPath './RatLab-v28-Update.zip').FullName
(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
tar -tf $file
~~~

用[对应构建的记录](verification.md)或分发方单独提供的可信摘要比对整个文件。再确认**恰好四行**，分别是 `BepInEx/plugins/` 下的 `RatLab.API.dll`、`RatLab.Config.dll`、`RatLab.QoL.dll`、`RatLab.Advanced.dll`。重复条目、其他路径和额外文件都应指出。只有文件名相符时，插件身份、版本和来源仍未证实。完整包还有加载器与指南，不能用更新包的清单判断。

到这里没有解压、加载、执行或替换任何插件。查包无需执行打包入口或双端准备。后者会编译探针并新建两个副本，只提取指定的插件路径，不能代替完整的归档清单检查。

**带地图的更新包**名为 `RatLab-v28-WithMaps-Update.zip`，共六个条目。除了四个核心 DLL，同目录还必须有 `RatLab.MapLoader.dll` 和 `RatLab.Rooms.dll`。完整包在 `RatLab-Docs/` 附带编辑器和路线图。更新包及完整包都不写入房主的 `Practice.room`。

**同号候选包要核对来源。** 大厅显示的插件版本仍为 `0.0.28`，地图频道沿用 `ratlab.rooms.7.0.0.28`。旧候选可能同号却缺少布局接口或地图编号。按同一批次的 `SHA256SUMS.txt` 比对 ZIP。若核对已安装插件，用 `Get-FileHash -LiteralPath <DLL路径> -Algorithm SHA256` 对比同一批包内的对应文件。重排局全员装同批六插件。普通局若统一选四插件，先移出旧地图插件。

### 本地打包

在检出目录的根部运行。路径只在当前终端有效。

~~~powershell
$env:RATLAB_GAME_DIR = 'D:\SteamLibrary\steamapps\common\rat game'
./eng/prepare.ps1
./eng/package.ps1
~~~

加 `-Maps` 另打包地图扩展、六插件完整包和六插件更新包。需要[地图工坊](../extensions/RatLab.Rooms/Editor/Workshop/README.md)及两份房主覆盖包时，指定新目录运行 `python -B eng/workshop.py .artifacts/workshop`。两个房主覆盖包共用同一目标文件，一次只安装一张。

已有官方原包可改用 `./eng/prepare.ps1 -Archive 'D:\Downloads\BepInEx_win_x64_5.4.23.5.zip'`。要只构建和核对，运行 `./eng/build.ps1`。依赖已缓存、网络不可用时可加 `-Offline` 关闭 NuGet 在线审计。首次恢复仍需有效的 NuGet 源或已填充的缓存。传给构建或打包入口的相对游戏路径按调用目录解析。

`.artifacts/dist` 中按 `SHA256SUMS.txt` 核对归档。首次安装用 `RatLab-v28.zip`，内含 BepInEx 5.4.23.5 Windows x64、`BepInEx/plugins/` 下的四个插件和 `RatLab-Docs/` 中的指南。四个独立模块包各自只含一个插件。另有可选的 `RatLab-v28-WithMaps.zip` 和 `RatLab-v28-WithMaps-Update.zip`，在四插件基础上加入 [MapLoader](../extensions/RatLab.MapLoader/README.md) 和 [Rooms](../extensions/RatLab.Rooms/README.md)。同版四件套可只加 `RatLab-Maps.zip`。地图包全员同装。在原餐厅大厅由房主按 F8 进入“地图与房间 → 对局类型”选图。两种挑战都能直接选，成功进入后自动暂停本局职业对抗和原版任务增强。客机同版自动跟随。整包和升级包共用同一组 DLL，打包只从本地验证过的原始加载器取文件。脚本逐文件读回核对 ZIP 数据，不会写入游戏或推送到 GitHub。

`RatLab-Docs/README.en.md` 是[英文上手指南](install.en.md)。[内置词表](localization.md)由各个插件单独打包，不依赖外部语言文件。准备公开上架见[分发核对](distribution.md)。

已有兼容的加载器时，退出后将 `RatLab-v28-Update.zip` 解压到游戏根目录，选择“全部替换”。复核更新包只含四个插件，内容与完整包中相同路径的文件一致。确认 `BepInEx/config/`、原有加载器和其他模组都保留。已装旧版地图模块时，继续玩地图就用六插件更新包。退回四插件时先移出旧版 MapLoader 和 Rooms。

分发以这一次生成的 `SHA256SUMS.txt` 为准。本次生成的单模块包、完整包、更新包及可选地图包全部验证通过后才替换，清单最后写入。其他旧包和个人文件可能仍留在目录中，不要整目录分发。脚本在替换异常时按逆序回滚。若断电留下 `.artifacts/.dist-publishing`，先排除正在打包的进程，再比对上次清单并保留可恢复的原件。详见[玩家安装与回退](install.txt)。

### 地图复核

[地图扩展](../extensions/RatLab.Rooms/README.md)从“地图与房间 → 对局类型”进入。地图频道 `ratlab.rooms.7.0.0.28`。使用同版地图扩展，客机跟随房主预设。在“职业与任务”保留一份指定预设，按[对局计划](playtest.md#扩建与独立挑战)对照短局、回餐厅和选图失败。

| 模式 | 核对条件与故障定位 |
| --- | --- |
| 原版餐厅 → 原版地图增强 → 扩建 | 真人单厨 2～16 人，普通或节日主题。六间房保留原任务，扩建本身不移动服务铃。随机只抽前五间，传菜间需手选。开启职业或任务任一项时，核对全员同版 Advanced 报告。两项都关时可独立测试扩建 |
| 原版餐厅 → 原版地图增强 → 手选重排 | 人数、主题和同版条件与扩建相同。选「办公室与仓库对调」「前厅长桌横摆」「长桌横摆与后场对调」。`Mode = 1`，`Room = 7、8、9` 分别对应[房型 17、18、19](protocol.md#消息与编号)。保留原版任务数和职业、任务预设。桌间隔断暂时隐藏，退回传菜间后原开洞方向应恢复 |
| 原版餐厅 → 桌间隔断 | 人数、主题和同版条件与扩建相同。`Screen` 取 0～3，依次为保留原布局、随机、靠厨房开洞、靠窗开洞。可单开或叠加任一扩建。核对[房型 9～14、16 与种子](protocol.md#消息与编号)及[两种洞口](slot-review.md#桌间隔断的现场复核) |
| 自定义地图挑战 | 原餐厅、2～4 人、真人单厨。随机生成、三张内置图和房主自带图均检查服务铃与水槽。自带图要选 `Mode = 2`、`Drawing = 4`。缺失、不可读、超限或格式不符时，本局应保留原餐厅和相应职业、任务设置 |
| 原房重组挑战 | 原餐厅、2～4 人、真人单厨，普通或节日主题。随机只抽前五套，鼠道厨房须手选。检查服务铃和警报器两项任务 |

房主在[开局回调](api.md#谁接管本局任务)按实际目标决定是否暂停职业与任务。两项预设都开时，进短局应无 Advanced 会话。切回原餐厅后恢复原预设，隔断保留，扩建或重排需重新选。若地图确认前回退，也应按原预设与版本报告开局。若已发送启动消息后建图失败，整房返厅，核对同进程重开和旧遮罩清理。

**重排后的任务摆位。** 大厅报告的是基础范围。范围全开时有 384 套。横摆长桌的两种布局会在开局抽签时排除 38 号酒瓶点，剩余 256 套，再按上局记录避重复。后场互换时按西门通仓库、南门通办公室查路牌、地图和机关。桌面、电器和法阵在搬动后的原件上另做换位。单独核对不换位、只开法阵、只开随机任务点和两项全开。遇到局中错位，记录房型、`Frame.Layout`、首个任务帧和建图确认的先后。复测返厅后切回原图的恢复顺序，见[布局接口](api.md#跟随原餐厅的布局)。

[离线编辑器](../extensions/RatLab.Rooms/Editor/room-editor.html)可导入符合模板的 Tiled `.tmj`。点“导出 Practice.room”，确认是 1～1024 字节的有效 UTF-8 布局，文件名没有下载序号或多余扩展名。检查两个目录时分开处理。

- **联机**用房主游戏目录下的 `BepInEx/config/RatLab/Layouts/Practice.room`。按需创建普通目录，不用目录联接或符号链接。每局开局读取一次。客机只在内存中接收和校验。重启一局后再核对更换的文件。
- **单机**用练习副本根目录下的 `Layouts/Practice.room`。按反斜杠键读取。`-Candles` 练双人桌和长桌各吹灭一支蜡烛，`-CoffeeReturn` 练咖啡机鼠药和空瓶压夹。`-LastCall` 练放酒到八成后喝酒加速。以上三课均只供练习。

v23 的[双端记录](../tests/RatLab.RoomsPair/README.md)覆盖三张内置图和原房重组 A0～F1 共 12 种布局与铃位组合的双任务。[同机三端](../tests/RatLab.RoomsTrio/README.md)另验了交错库房的抓鼠、送笼、救援、出笼及返厅。同包另验了两张房主自带图、捷径与进阶规则组合、交错库房四人进入和退出。[验证记录](verification.md)区分定位、步行、计分与只验证握手的部分。v24 同包验证见[历史报告](verification.md#v24-加载中断与单人任务)。加载回厅回归优先复跑 [Interrupt](../tests/RatLab.RoomsPair/README.md)。跨机 Steam、其他地图三四人时的实际寻路仍需另验。

**提前返厅后仍被加载画面挡住。** 房主自带图无效时，正常加载会保留原餐厅。另有一种情况是原生加载遮罩刚出现，房间便被强制送回大厅。v24 修复了客机已在大厅却仍被本次遮罩挡住的问题。复核时区分正常回退、提前中断和下一局重新加载。尚未确认此前的全员黑屏与此问题同源。若再次发生，请按下方说明在重启前保留各端日志。

## 分层验证

先在 PowerShell 7 运行 `./eng/check-evidence.ps1`，用合成记录检查角色、大厅和地图的验收脚本能否拒绝不一致的结果。它不启动游戏。吞食、任务和其他需要真实记录的反例按各测试目录说明在实测后运行。

| 层次 | 能说明什么 | 不能说明什么 |
| --- | --- | --- |
| xUnit 纯规则 | 分队、职业名额、边界、个人计时、换位候选 | Unity 生命周期 |
| 模拟会话 | 使用真实 Session 源码和模拟 Steam/NGO 接收器，验证长度、来源、标识、断线 | 网络传输、实际延迟 |
| Windows 组合测试 | 真实 HarmonyX 加载 8 种插件组合，模拟动作、HUD 文本、抓取、名额和冷却 | Unity 渲染、BepInEx 实际启动或 Steam 通信 |
| 本机契约 | 按[接入清单](hooks.md)核对补丁注册、原生方法、DLL 依赖、参数和外部成员。实际以本次构建的检查结果为准 | 补丁一定被游戏实际执行 |
| 同机双端 | 一主一客运行真实角色、NGO 与 UnityTransport。可对照收件人、角色归属、场景状态和重连 | Steam 邀请、跨机时延、真人语音和主观手感 |
| 游戏内测试 | HUD、连房、抓取、过图、计分和返场 | 未覆盖地图和人数的稳定性 |

更换游戏版本时先加载原版确认能正常进大厅，记下主菜单 Build。关闭游戏后用新的本地程序集执行构建。若游戏路径不同，请重新设置环境变量。无需将新旧 DLL 复制到仓库。

### 组合测试

在 Windows x64 上运行 `./eng/prepare.ps1` 和 `./eng/smoke.ps1`。使用 .NET 10 的编译器、系统 .NET Framework 4.8 和经过校验的 HarmonyX。驱动程序将相同的四份插件源码分别绑定到模拟类型，在八个新进程中测试 API 独装以及三种可选模块的所有组合。掩码中 1 表示 Config，2 表示 QoL，4 表示 Advanced。失败时可在 `.artifacts/smoke` 里运行 `./Run.exe 7` 复现全装组合。

[生命周期场景](../tests/RatLab.Smoke/LifecycleScenarios.cs)覆盖同帧嘲讽去重、直接重开、事件内嵌套开局和异常传播。验收时核对同一游戏及网络实例重开后，旧通知不会进入新局，旧局清理和新局开场同时出错时，异常按顺序保留。真实游戏签名由 [ContractCheck](../tests/RatLab.ContractCheck/Program.cs) 另行核对，包含原版咬线判色、推瓶读条和保险箱输入。模拟产物不得混入游戏或正式安装包。

### 隔离实机与真人联机

自动验收截图使用单独的 HDRP 渲染请求，游戏正常显示仍用原版叠加画布。第三人称被抱场景曾出现离屏字体呈实心方块的问题。核对预览时检查右下挣扎提示、中下半条与满条、左下格斗家挣脱次数和书柜后剪影的朝向，只有状态值正确还不足以证明画面可读。

按[练习房说明](../extensions/Practice/README.md)创建独立副本，在副屏静音测试。不要关闭正在使用的窗口。独立副本只放 `RatLab.Practice.dll`，它已包含玩法源码。再装联机插件会重复打补丁，可能导致搬笼失败和重复扣体力。自检保留 `-ratlab-practice -ratlab-verify -noaudio`，每次选一项。核对对应完成行和日志中的异常。下表只用于单机自检。包含机关变体、电脑混排、门缝与吹烛的试验课不能作为联机功能或联机验证结果。

**练习语言复核。** [练习独有的两张词表](localization.md#练习离线工具与说明书)随 `RatLab.Practice.dll` 打包，改词后须重建练习插件。按 **H** 查看课程菜单，按 **O** 试被抱挣扎，按 **/** 试拼房小地图。分别在同一课中将简中切到英文再切回，核对标题、提示、按键、陪练名字和小地图。另试手柄和改绑。记录旧字、方框、截断或进度重置。词表校验不能替代实机切换。

| 复核内容 | 追加参数 | 应有的完成行 |
| --- | --- | --- |
| 综合练习检查（保留旧参数名，摆位仅抽 1、9、17、25、32 号） | `-ratlab-v17-check` | `V17 CHECKS COMPLETE failures=0` |
| 被抱挣扎 | `-ratlab-struggle-check` | `STRUGGLE CHECKS COMPLETE failures=0` |
| 正式分身的六条路线、时长和碰撞 | `-ratlab-mirror-check` | `MIRROR CHECKS COMPLETE failures=0` |
| A 镜像换身 | `-ratlab-mirror-swap-check` | `MIRROR-SWAP CHECKS COMPLETE failures=0` |
| B 六鼠分身 | `-ratlab-decoy-burst-check` | `DECOY-BURST CHECKS COMPLETE failures=0` |
| 正式分身与练习 A、B 切换和暂停 | `-ratlab-tricks-check` | `TRICKS CHECKS COMPLETE failures=0` |
| 追猎者、脚印分析与关押档位 | `-ratlab-hunter-check` | `HUNTER CHECKS COMPLETE failures=0` |
| 布夹、中夹、治疗与复位 | `-ratlab-traps-check` | `TRAPS CHECKS COMPLETE failures=0` |
| 电脑出题、输入和结算 | `-ratlab-computer-check` | `COMPUTER CHECKS COMPLETE failures=0` |
| 保险箱、咬线和酒瓶切换、重练与恢复 | `-ratlab-variants-check` | `VARIANTS CHECKS COMPLETE failures=0` |
| 接线盒 24 种配色、原碰撞和断线 | `-ratlab-wiring-check -ratlab-wire-shuffle` | `WIRING CHECKS COMPLETE failures=0` |
| 第 38 号点的酒瓶重量、续推和落地 | `-ratlab-wine-check -ratlab-wine-dining -ratlab-bottle-weight` | `WINE CHECKS COMPLETE failures=0` |
| 原位与换位保险箱缺位提示 | `-ratlab-safe-check -ratlab-safe-sum` | `SAFE CHECKS COMPLETE failures=0` |
| 两厕投纸与星数 | `-ratlab-toilets-check` | `TOILETS CHECKS COMPLETE failures=0` |
| 双炉、双厕和门缝三项主线 | `-ratlab-service-check` | `SERVICE CHECKS COMPLETE failures=0` |
| 单机两桌吹烛，两种桌型分别先吹 | `-ratlab-candles-check`，另加 `-ratlab-long-first` 换顺序 | `CANDLES Small CHECKS COMPLETE failures=0` 或 `CANDLES Long CHECKS COMPLETE failures=0` |
| 让两扇厨房门留缝 8 秒 | `-ratlab-doors-check` | `DOORS CHECKS COMPLETE failures=0` |
| 稻草人警戒 | `-ratlab-sentry-check` | `SENTRY CHECKS COMPLETE failures=0` |
| 拉扯与押送 | `-ratlab-tug-check` | `TUG CHECKS COMPLETE failures=0` |
| 厨师押送 | `-ratlab-escort-check` | `ESCORT CHECKS COMPLETE failures=0` |
| 原房重组 | `-ratlab-remix-check` | `REMIX CHECKS COMPLETE failures=0` |
| 五种扩建轮换、前两间往返与练习搬铃 | `-ratlab-annex-check` | `ANNEX CHECKS COMPLETE failures=0` |
| 分拣间架下、侧路和换道 | `-ratlab-sorting-check` | `SORTING CHECKS COMPLETE failures=0` |
| 转向备货间双向通行 | `-ratlab-storage-turn-check` | `STORAGE-TURN CHECKS COMPLETE failures=0` |
| 转向值班室双向通行 | `-ratlab-office-turn-check` | `OFFICE-TURN CHECKS COMPLETE failures=0` |
| 逐一摆放 384 套任务组合，巡览按物件与点位去重 | `-ratlab-layout-check` | `LAYOUT CHECKS COMPLETE failures=0` |
| 五种流派切换、牧羊人策反、内鬼报点与偷吃 | `-ratlab-hunters-check` | `HUNTERS CHECKS COMPLETE failures=0` |
| 伪装成活队友或鼠尸后的抓取 | `-ratlab-puppet-check` | `PUPPET CHECKS COMPLETE failures=0` |
| 主线锁定、恢复与结算 | `-ratlab-goal-lock-check` | `GOAL LOCK CHECKS COMPLETE failures=0` |
| 隐身、飞鼠和笼内限制 | `-ratlab-v13-check` | `V13 CHECKS COMPLETE failures=0` |
| 抱鼠加速与放手恢复 | `-ratlab-skills-check` | `KITCHEN SKILLS COMPLETE failures=0` |

按字母 O 练被抱挣扎。G 切换格斗家与普通鼠，Y 抱起或放下，V 切到厨师押送。每两次有效 F 拉扯一次。加 `-ratlab-struggle-check -ratlab-preview` 后，对比 `hud-struggle-first.png` 与 `hud-struggle-second.png`。用 `-ratlab-tug-check` 复核厨师侧移、镜头偏转与放手后复原。

按 1 练欺诈师，先试第一人称的正式分身。空手站稳按 F，在空地观察三对假身跟着跑跳，默认持续 3 秒。再靠墙试每只单独退场。G 依次切到 A 镜像换身、B 六鼠分身，再回正式分身。A、B 是第三人称的 4 秒练习对照，只供单人练习。R 重练当前项。

按英文分号练厨房门留缝，单引号练押送，反引号练原房重组，G 换布局。建练习副本时用 `-Remix` 进入原房重组，也可用 `-DoubleLoop` 或 `-MousePassage` 直达双环厨房或鼠道厨房。这些参数只决定单机练习入口。联机原房重组挑战在“地图与房间”选择。按 M 进入鼠夹课，看半透明的原版鼠夹预览，对准地面按右键放夹。G 让陪练踩夹，T 依次接手中夹鼠、救援队友和厨师。核对鼠夹留在触发处，受伤鼠醒后累计走满 12 米可恢复。再查队友按住使用键 1 秒叫醒并治疗、自然醒后治疗、原夹复位和换课清场。

按 6 后用 V 切换厨师流派。守望者按左 Shift 放置和折返，G 切换陪练跑动，Y 进入或退出诱饵演示。追猎者空手按左 Shift 开始追猎，G 循环切换 0～3 只笼鼠，顺向和逆向各跑一次。再对准一枚可见脚印按左 Shift，对照即时、3 秒、6 秒三次报点。换一轮先瞄空，再试正常命中。单人练习中陪练不自然掉饱食度，消耗需另测。牧羊人策反后按 F 试报点，切回厨师后，可在报点命中 3 秒内空手按左 Shift 试换位。另试空手按 Y 模拟内鬼死亡并抱起候选鼠，按左 Shift 再次策反。内鬼视角下，空手按 Y 拿三角奶酪，按住右键吃完。两课都能用 T 重摆目标。专项参数中 `hunter` 检查追猎者，`hunters` 检查牧羊人和内鬼鼠。

英文逗号练电脑题，核对唤醒、退格、整除、答错、正确答案与计分。英文句号练两厕，G 取纸、再按 G 松手，T 换另一侧。练习时备纸和调整主线只用来布置场景。正式局另用真实纸团数量、主线和游戏难度复核[入池和投纸条件](design.md#往男女厕马桶各丢-4-团纸)。

核对画面时，在 U、I 两课按 T 切换原生第一、第三人称，按 R 重练并返回第一人称。检查伪装前后、贴墙转身与解除伪装时的画面。第一人称不能被帽子或第二个身体挡住，第三人称只显示一只借用皮肤和帽子的鼠。被模仿队友的镜头也要检查墙面穿模。

锁定自检使用单独指定的时长，核对水槽进度、延迟提交与最后一项结算。正式房间默认关闭，启用后默认 30 秒。

自动测试无窗口模式使用 `-batchmode --no-intro -noaudio -ratlab-silent`，跳过需要实体键盘的原版片头。需要图像证据时附加 `-ratlab-preview`。轮廓要检查遮挡物、剪影像素和方向。用等号巡览换场，按[复核单](slot-review.md)检查模型、按键与渲染。K 和 P会用到练习柜，切回等号后检查柜体和碰撞均已移除。

真人验证另按[对局计划](playtest.md)核对两端。房主和朋友使用同一批 v28 插件（0.0.28）。先按[大厅检查](playtest.md#大厅只读与版本报告)验证设置入口、逐人版本、只读权限和重启后预设。按[原版任务内容](playtest.md#原版任务内容)核对电脑、咬线、推瓶和保险箱保持原生判定。再按[职业与任务回归](playtest.md#职业与任务回归)检查双炉同步、双厕入池和补纸、两项进度与换局重置，复测被抱挣扎、格斗家按键次数、拉扯时的反向控制与持有关系、追猎加耗、眩晕后的治疗与痛叫。按 A14～A14e 核对稻草人视线、一次警报与折返抓取。按 A5b～A5g 核对首声、追加、定身及冷却，按 S1～S6 核对策反、报点、结算和偷吃。按 P1～P7 验证伪装、冷却、镜头、抓持及解除，按 L1～L3 核对主线锁定、锁前交付和末项结算。再查交换位置时的物品归属、首帧同步与返场、隐身进出时序、空笼移位、侦察任务定位和接近音乐。静音副本不能证明听感，单人副本的本地传输不包含 Steam 时序。

### 用已生成的 ZIP 核对两个实际客户端

以下命令从仓库根目录运行，使用已打包的正式插件。Windows 下先设置 `RATLAB_GAME_DIR` 并准备加载器。把目标 ZIP 与同一次打包的可信 `SHA256SUMS.txt` 放在一起。每种探针使用新的独立目录，不要互换副本。各项实机检查使用同一回环端口，依次运行。

**预检，不启动游戏。** `LocalPair/prepare.ps1 -CheckPackage` 只核对四插件包和同目录摘要。其余准备命令会编译探针并建立隔离副本，`-CheckOnly` 校验已建副本。地图检查传入四插件更新包，同时要求同目录有 `RatLab-v28-WithMaps-Update.zip`，据此核对共享的四个 DLL 和两件地图扩展。

~~~powershell
$package = './.artifacts/dist/RatLab-v28-Update.zip'
$pair = './.artifacts/v28-pair'
$goals = './.artifacts/v28-goals'
$maps = './.artifacts/v28-maps'
$lobby = './.artifacts/v28-lobby'
./tests/RatLab.LocalPair/prepare.ps1 -Package $package -CheckPackage
./tests/RatLab.LobbyPair/prepare.ps1 -Package $package -Destination $lobby -Maps
./tests/RatLab.LobbyPair/run.ps1 -Destination $lobby -Scenario All -CheckOnly
./tests/RatLab.LocalPair/prepare.ps1 -Package $package -Destination $pair
./tests/RatLab.LocalPair/run.ps1 -Destination $pair -CheckOnly
./tests/RatLab.GoalsPair/prepare.ps1 -Package $package -Destination $goals
./tests/RatLab.GoalsPair/run.ps1 -Destination $goals -Scenario Expanded -CheckOnly
./tests/RatLab.RoomsPair/prepare.ps1 -Package $package -Destination $maps
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Terrain -CheckOnly
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario ReorderAll -CheckOnly
~~~

**实机运行。** 下面每条命令都会启动两个隔离游戏进程。普通 `LocalPair` 去掉 `-CheckOnly` 即运行。大厅、任务和地图入口需要显式 `-Run`。

~~~powershell
./tests/RatLab.LobbyPair/run.ps1 -Destination $lobby -Scenario All -Pictures -Run
./tests/RatLab.LocalPair/run.ps1 -Destination $pair
./tests/RatLab.GoalsPair/run.ps1 -Destination $goals -Scenario Expanded -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Terrain -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario ReorderAll -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Mix -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario ScreenMatrix -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario MissingScreen -Run
~~~

| 入口 | 判定依据 |
| --- | --- |
| [大厅双端](../tests/RatLab.LobbyPair/README.md) | 使用 `-Maps` 准备后，`All` 包含同包、客机缺件与地图三组。四插件 78 个配置键，六插件 83 个。Advanced 75 个、QoL 3 个、Rooms 5 个。检查旧八键未绑定且原值保留，职业、任务独立，任务池默认选中 2/2，优先开关不影响计数。核对枪手败方掉枪、保留余弹和 3 秒眩晕的中英文说明。六插件组还查三种重排、桌间隔断隐藏和恢复、短局提示、逐级返回和客机只读。应有 109 对快照、房主 108 次写入，含 86 次地图选择 |
| [职业双端](../tests/RatLab.LocalPair/README.md) | 侦察员与隐行者换边、断开重连共三局。房主两项总开关均开，保留任务点和法阵换位。检查 `Phase.Match`、300 字节状态包和 38 项参数。本场第 234 字节 `Features = 0`，其后 66 字节决斗状态全为 0。核对 `FighterTugs` 为房主指定的 12，客机本地为 6。对照角色归属、铃声、隐身与 8 秒冷却。静音不能证明听感 |
| [任务双端](../tests/RatLab.GoalsPair/README.md) | 本批只运行 `Expanded`。房主单开任务，旧八键全开，核对 `Phase.Tasks` 和 `Features = 0`。两局各三颗星。首局开启优先，原版男厕占备用位，查双炉、敲铃、推瓶。次局正常抽签，查双炉、双厕各四团纸和推瓶。测试锁定设为 3 秒，正式默认关闭、时长 30 秒。`Native`、`Candles`、`Pour`、`Sinks` 仅留作历史回放 |
| [地图双端](../tests/RatLab.RoomsPair/README.md) | `Terrain` 检查六间扩建房的普通、节日主题与回原图。`Mix` 核对单开职业或任务、进短局与恢复。`AdvancedConflict` 核对双开预设与坏图回退。`MissingChallenge` 查地图回执不齐。`NativeBell` 查扩建时原位敲铃。`All` 不覆盖所有场景。`Interrupt`、`PlayerMaps`、`Matrix` 等需另选 |
| [重排双端](../tests/RatLab.RoomsPair/Reorder.cs) | `Reorder` 三局为后场互换两次、恢复原图。`ReorderAll` 四局依次为后场、节日前后场、前厅、恢复原图。职业和任务增强都关。两端核对 6 字节提议、主题、建图回执、原生出生和笼位、4 星、5 张任务卡与 2 张明牌。 [穿门](../tests/RatLab.RoomsPair/ReorderWalk.cs)从门边定位后送入移动轴。第二局自然抽题，其余局调整候选顺序，定位并操作原生电脑或服务铃，计一分后主动返厅。另验真人寻路、完整胜负、重排叠加职业及双炉双厕和跨机延迟 |
| [桌间隔断双端](../tests/RatLab.RoomsPair/Dining.cs) | `Screen` 四局依次测仅厨房侧洞、窗侧洞配分拣间、仅随机洞、全部关闭。`ScreenMatrix` 将第二局的房型换成 1～6 各跑一组，已含 `Screen` 的组合。`MissingScreen` 和 `MissingScreen6` 另测缺件回退。核对原生抽牌、两端种子、建图回执、鼠过洞、厨师胶囊阻挡和退场清理。厨师绕行、多人会车和职业叠加另验 |

用 `./tests/RatLab.RoomsPair/Test-ReorderEvidence.ps1 -Destination ./.artifacts` 在已有临时目录内检查三局与四局的合成记录和反例。此脚本不启动游戏。实机另存主客端日志和许可标记，通过 [Check-RoomsEvidence.ps1](../tests/RatLab.RoomsPair/Check-RoomsEvidence.ps1) 复查。合成记录只验证检查器。

**日志验收。** 保留每批代号、角色日志、清单及许可标记。任务探针的清单作用域和许可均为 `Expanded28`，代号仍以 `pair17_` 开头。只用匹配的 v28 校验器核对本批记录，历史结果按当时版本保留。核对同一批主客记录和预期状态，不能只看进程退出码。用实际任务批次代号替换下面的占位符。第一条只读回放，第二条在临时日志副本上检查反例，均不启动游戏。`./tests/RatLab.LocalPair/Test-PairEvidence.ps1` 另用合成日志检查职业双端的错局、错人、旧版长度和缺失记录。

~~~powershell
$token = '<该批次的 pair17_ 代号>'
./tests/RatLab.GoalsPair/Check-PairEvidence.ps1 -Destination $goals -Token $token
./tests/RatLab.GoalsPair/Test-GoalsEvidence.ps1 -Destination $goals -Token $token
~~~

### 三端检查

在新目录准备，预检后再决定是否执行最后一行。`-Marks -Miss` 在同一批检查内鬼报点命中和报空。

~~~powershell
$trio = './.artifacts/v28-trio'
./tests/RatLab.LocalTrio/prepare.ps1 -Package ./.artifacts/dist/RatLab-v28-Update.zip -Destination $trio
./tests/RatLab.LocalTrio/run.ps1 -Destination $trio -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Destination $trio -Marks -Miss -Run
~~~

需要核对操作者、被带走的队友、厨师三方的真实联机表现时，使用[同机三端工具](../tests/RatLab.LocalTrio/README.md)。在三端入口显式选择 `-Run` 才启动。准备时加 `-Maps` 可额外编入观察扩展，核对房主能读到已揭晓的目标、两名客机收不到房主快照。这一步不验证外部房间改造。两端和三端使用相同回环端口，依次运行。玩家完整包与更新包均不包含这些探针。

[挣扎和押送](../tests/RatLab.RushTrio/README.md)另开两组。默认由房主操作厨师，准备时加 `-GuestChef` 改用客机厨师。两组各用新目录。这里核对房主的默认 10 次，另查格斗家第 10 键挣脱、普通鼠拉扯后仍被抱、冷却中普通挣扎、放手后旧拉扯停止。房主厨师还测送笼和救援时的追猎加耗。客机厨师另测换抱后延迟到达的旧消息。两组判据和回放命令见专项说明，不能代替跨电脑真人对照。

## 定位异常

### 先辨认本局模式

先在 **F8 → 地图与房间 → 对局类型** 核对房主选择，再确认实际进入哪张图。原房重组或自定义地图接管目标后，本局暂停职业与任务增强，不改变两项配置。

从 **职业与任务** 分别查看 **职业对抗** 与 **原版任务增强**，名称进详情，右侧开关设置餐厅预设。在 `BepInEx/config/ratlab.advanced.cfg` 的 `[Match]` 中，`Enabled` 管职业，`Tasks` 管任务。两项新建都关。旧配置缺少 `Tasks` 时，首次绑定采用当时的 `Enabled`，之后不再联动。首页恢复默认时两项均关，子项的预设保留。

在原版餐厅（包括扩建、桌间隔断和重排）中，只开任务须先确认所有在线成员上报同版 Advanced。只开职业时 `Frame.Layout = 0`，已确认的地图仍生效。两项都开而版本报告不齐，地图回退到原版餐厅后保留枪手以外的职业和原有的换位、法阵、锁定，跳过扩展任务。详见[组合表](architecture.md#职业与任务如何组合)。

### 核对生效值

技能数值请先对照房主开局锁定的 38 项参数。下表使用默认值。`BepInEx/config/ratlab.advanced.cfg` 的 `[Skills]` 采用整数，`Tenths` 后缀表示 0.1 个单位。傀儡师的 `PuppetCost=5` 和 `PuppetDrainTenths=10` 分别表示起手扣 5 个百分点和每秒另扣 1 个百分点。`PuppetCd=20` 表示成功伪装后个人冷却 20 秒，可调 5～120 秒。任务锁定另在 `[Match]` 中设置，`GoalLock` 默认关，`GoalLockSeconds` 为 1～60 秒，默认 30 秒。升级保留旧值，可在“职业与任务 → 原版任务增强”页开启任务锁定，再调到 30 秒。

**升级后先看已有配置。** 欺诈师在 `[Skills]` 下用 `SixDecoyTenths=30` 和 `SixDecoyBoostSeconds=3`，分别表示假身与冲刺加速各持续 3 秒。首次绑定时按项核对旧键。旧默认 `DecoyTenths=22` 和 `Boost=2` 各自改用新默认，其他手调值在原范围内保留。已有新键以新键为准。升级后在「老鼠职业 → 欺诈师」改值、重启，再恢复本页默认，确认初值、保存和重置都正确。

旧档中的追猎时长和每只加耗可能仍为 8 秒、10%。要只采用这两项新默认值，把 `HuntSeconds` 调到 20，`HuntPressure` 调到 15。“应用本版平衡（8 项）”保留这两项。在“厨师流派 → 追猎者”恢复本页默认会重置追猎时长、循迹加速和每只笼鼠加耗。

守望者的报警等待单独使用 `[Match]`，不占 `Tuning` 的 38 个同步值。每步调整 0.1 单位，下一局生效。

- 守望者的“报警前等待（秒）”在“厨师流派 → 守望者”。`WatchTenths=6` 表示 0.6 秒，范围为 0.2～2 秒。按同一只鼠连续可见时间判定。恢复本页默认同时复位稻草人时长和折返读条，流派列表只复位六个抽签开关。

`[Skills]` 的 `Scarecrow=10` 表示守望者的稻草人默认存在 10 秒，`WarningTenths=18` 仍表示敲锅预警 1.8 秒。升级保留旧配置。只调整稻草人时长可单独改这一项，点击“应用本版平衡（8 项）”会同时恢复[指定的 8 项](design.md#技能参数)。

在“职业对抗 → 老鼠职业 → 格斗家”可调“挣脱所需按键（次）”，对应 `[Skills]` 的 `FighterTugs=10`。每两次有效输入拉扯一次。界面只选 2～30 内的偶数，手写配置先限制范围再向下取偶数。追猎改在“职业对抗 → 厨师流派 → 追猎者”，对应 `HuntSeconds=20`、`HuntSpeed=25`、`HuntPressure=15`。[范围与单位](design.md#技能参数)按界面显示。“应用本版平衡（8 项）”保留这些值。职业对抗的 `[Match] Traps` 默认开，`[Match] PoisonAlarm` 和 `[Rats] Wisp` 默认关。

`[Match] ExpandedGoals` 随任务总开关，任务池及 `GoalOvens`、`GoalToilets` 默认开，`GoalPriority` 默认关。F8 展开“原版任务增强 → 扩展任务池”，只应看见优先、双炉、双厕三行开关。`GoalDoors`、`GoalCandles`、`GoalPour`、`GoalSinks`、`Puzzles`、`ShuffleCables`、`BottleWeight`、`SafeSum` 即使在旧配置中为真也不生效，无需删除或改写。

| 现象 | 先看什么 | 下一步 |
| --- | --- | --- |
| 没有 RAT LAB 面板 | `winhttp.dll` 是否与游戏同层，`BepInEx/LogOutput.log` 是否加载 API 和 Config | 标题页还需有提供设置的功能模块。只装 API 和 Config 仍可在大厅按 F8 查看模组状态。只装 API 会上报版本，没有面板 |
| 大厅里便签没反应 | 核对是否已进入大厅等待画面、是否在加载或转场、准星下是否有其他使用提示 | 用第一人称靠近并对准“模组设置”便签，按提示的使用键。房主和客机都可用 F8。房主编辑，客机只读。普通暂停页不会自动打开房规 |
| 客机一直在等设置 | 核对房主和客机是否加载支持 `ratlab.lobby.3` 的 API，房主能否看到该成员的报告 | 查看[大厅消息](protocol.md#大厅消息)。首次未收到会自动重试。“房主没有开启其他房规”表示已收到页面，只是当前无其他选项 |
| 模组状态显示未检测到 | 先看房主和本机版本、已上报人数，再翻到“模块详情”检查具体成员 | 缺少可比较的报告时无法推断安装情况。版本由各端自报，缺报和差异均不阻止开局。核对本人启动日志中实际加载的模块 |
| 客机设置名和按钮语言不同 | 核对对应模块的版本、词表和[翻译标签](protocol.md#房规翻译标签) | 同版且词条可核对时，标题和说明跟随客机语言。其他行保留房主原文。开关状态、导航和模块对比始终跟随客机。切换语言不会改房主数值或本机预设 |
| 两个面板、重复动作 | `plugins` 下是否还有旧单文件 `RatLab.dll`、旧人数插件 `RatLab.Multiplayer.dll` 或重复副本 | 退出后将旧版和重复插件移到游戏目录外，保留同代模块各一份 |
| 预订牌争抢或传送后卡住 | 记录谁先拾取、谁放下、是否换位，保存两端日志 | [预订牌检查](../src/RatLab.QoL/ReservedSignGuard.cs)限制重复拾取与错误放下。持有关系尚未同步时跳过本次对齐。现场卡死仍待复现 |
| 启动或转场黑屏 | 记下卡在哪一步、是否仍有声音，重启前保留 `BepInEx/LogOutput.log` 和 `Player.log` | 退出后移出四个 RatLab 插件，用原有加载器复测。对照同一场景的首条异常和模块版本，原因待查 |
| 房间人数显示不一致 | 分别记录 Steam 成员数与实际连接数 | 让好友从游戏内列表加入，单独复现直接邀请 |
| 同一人连续当厨师 | 查原版随机选人或点名设置 | 由原版选人，不根据上局结果调整 |
| 看不到职业 | 先查是否进入两项目标的挑战，再核对普通对抗模式、房主的“职业对抗”开关与本机 API、Advanced 版本 | 短局不分职业。餐厅启用职业时，`ratlab.advanced.v28` 首帧应为 `Phase.Match`。若为 `Phase.Tasks`，本局只有任务，不显示职业教学或技能。未安装 Advanced 的客机不会显示其界面 |
| 大厅没显示鼠职或厨师流派 | 等确定厨师后查看本局身份 | 启用职业的餐厅局开局自动分配鼠职，厨师最多 8 秒内从至多三个候选中选一个，超时保留第一项。想练指定角色，进[独立练习房](../extensions/Practice/README.md)选项目，在第 6 项可按 V 换流派 |
| 抽到普通鼠或厨师没有主技能 | 核对开局鼠数、技能鼠上限、“全员职业”和各职业开关，见[分配规则](design.md#怎么分队) | 默认 3 个名额。全员职业忽略上限，但只允许启用的侦察员、欺诈师和飞鼠重复。六种厨师流派都关闭时无主技能。单鼠局只开牧羊人时也没有主技能 |
| 枪手没出现在候选中 | 先核对全员上报同版 Advanced、餐厅真人单厨对抗和 `[Chef] Gunslinger`，新配置默认关闭 | 开局最多三个候选。排查时单开枪手。选定后只尝试发放一次餐厅现有的枪，先看枪是否已被拿走、厨师手里是否有物，见[配枪与奖励](../src/RatLab.Advanced/DuelSupply.cs) |
| 按 Shift 未进入决斗 | 确认已选枪手、本人手持餐厅枪、技能就绪，准星正对没有遮挡的真人活鼠。空枪也能挑战 | 先对照[准星与视点](../src/RatLab.Advanced/DuelAim.cs)，再查[进入条件](../src/RatLab.Advanced/DuelGuard.cs)。客机发出 45 字节请求后由房主复核。拒绝时不消耗技能 |
| 决斗中途结束或回场异常 | 比对两端[决斗状态](protocol.md#枪手决斗)、双方身体编号、枪的持有者和服务器截止时间 | 末发命中算胜，奖励一枚普通子弹。打空或超时回场时掉落原枪，核对枪编号与实弹数保持不变，厨师眩晕 3 秒。失去控制权或持枪条件时检查取消分支。胜利和取消的结果提示保留 1.25 秒。见[回场和清理](../src/RatLab.Advanced/DuelView.cs) |
| 唯一一只技能鼠没有抽到游侠 | 区分开局只有一只鼠和多人只有一个名额 | 按名额分配时，单鼠有名额就优先抽启用的游侠，排除魔术师和傀儡师。多鼠单名额时从所有启用职业中等概率抽取。中途减员不换职 |
| 被抱时按 F 没反应 | 检查职业对抗已开，真人厨师抱着本人控制的清醒活鼠。右下显示“换位”时优先试换位 | 看原版嘲讽绑定。第一键显示半条，第二个有效键才施力，距上次施力至少 0.2 秒。已有交互时不覆盖原版读条 |
| 厨师押送时方向突变 | 观察是否正抱着会挣扎的活鼠，分别试前进与横向修正 | 查 `Tug` 是否只发给正在抱鼠的厨师。消息里的鼠要与手中一致，过期、重复或已经放手的不再生效。拉扯不改垂直视角，仍可操作送笼 |
| 稻草人没报警 | 确认同一只自由鼠在前方 10 米内且连续可见，核对房主本局“报警前等待”（默认 0.6 秒） | 朝向按放置时锁定。短暂离开视线后重新计时。红眼说明已经报过一次。开始折返就停止警戒 |
| 折返后没有抓到鼠 | 检查是否实际传送成功、当前准星和抓取距离 | 读条期间不能抓鼠。落地后另按使用键，提前按下不会自动抓取 |
| 追猎看见脚印却没加速 | 核对追猎还在持续，厨师空手，脚印在视野内且地面连通 | 顺着爪尖跑，再反向对照。检查本机循迹提示和房主档位。抱鼠加速独立，不能拿抱鼠速度推断循迹 |
| 分析脚印没有报点 | 追猎期间空手，准星压住一枚可见脚印，再点左 Shift 或 RT。未命中可重试，命中后这轮不能换人 | 只在厨师本机取留印者当时的位置，3 秒和 6 秒后再报点。每次最多显示 1.5 秒。临时躲藏会跳过该次，追猎结束也停止报点。见[分析条件](protocol.md#frame) |
| 追猎耗体与预期不同 | 先看当前笼内活鼠数，再对照房主每只加耗比例 | 默认每只增加 15%，最多算 3 只。笼中 2 只时冲刺每秒耗体 26%，冲刺滑翔共 44%。格斗家免耗期不追加。显示 4 只时仍按 3 只计，应加耗 45% |
| 眩晕后未受伤 | 核对房主开了职业对抗与「鼠夹与受伤」，确认房主看到了鼠进入原版眩晕 | 队友按住使用键 1 秒叫醒会同时治好。对照自然醒来和队友救助。回声者定身、油炸锅和微波炉扣血不会留下伤势 |
| 受伤后剩余距离没变 | 核对本人已经清醒并在走动 | 只累计有效水平路程。被抱、腾空、传送或换位不累计。走满 12 米可恢复，再次受伤从头算。也可让空手队友靠近，按住使用键 1 秒治疗 |
| 受伤后没听到痛叫 | 确认受伤鼠已清醒，在笼外落地并连续走动 0.4 秒，距上一声至少 2 秒 | 停步后不再触发。对照 `moveTimer` 和原版 `FallDamageSound`，再查声源距离、遮挡和静音设置。静音练习只验证触发，不能判断听感 |
| 厨师无法复位 | 确认原夹已触发且没人拿着，夹口没有鼠或能触发鼠夹的散落物。能补饱食的食物不影响复位 | 空手或抱鼠时近距离瞄准原夹，按放置键。隐身时先完全显形。核对原夹归属、视线和放置提示 |
| 电脑输入后没换题 | 第一次数字键只唤醒。按键盘上的回车键提交 | 核对任务锁定、实际题面、`PuzzleTextVar` 和 `Result`。本批沿用原版加法，旧 `Puzzles` 键不生效 |
| 关了扩建仍有隔断 | 核对「对局类型 → 原版餐厅」下两行的实际值 | `Mode = 0` 只表示不加房间和重排。要保留原路，把「桌间隔断」也调回「保留原布局」。重排时自动停用隔断且原值保留。若一端没有隔断，比较房型、种子的次低位和双方建图回执 |
| 选了重排却回到旧餐厅 | 核对实际手选的 `Room = 7～9`、双方插件来源、主题、加载完成名单和 `Ready` | 同号早期候选可能不认识房型 17～19。确认前缺回执则用原图，发出 `Start` 后建图失败则查整房返厅与双方 `Built`，见[确认与回退](protocol.md#确认与回退) |
| 咬线、推瓶或保险箱题纸仍有变体 | 逐端核对插件来源和 DLL 摘要，确认使用同一批文件 | 正式房主首帧和后续帧均应为 `Features = 0`。记录实际线色、推瓶时长和原版题纸，见[生效顺序](protocol.md#任务内容与生效顺序) |
| 任务看得见却做不了 | 核对房主“原版任务增强”里的“任务锁定”和上一项完成时间。默认关闭，开启后默认 30 秒 | 新揭晓的任务和原有任务一起暂停，期满恢复。检查开始通知、左下角倒计时和瞄准目标后对应交互行的剩余秒数。若救援或复活法阵也被挡，记录任务组合、锁定截止时间和两端动作 |
| 牧羊人无法策反 | 核对手里是未眩晕的活鼠，另有在线、清醒、能控制自己身体的笼外鼠。现任内鬼还活着吗 | 只剩被抱的一只、其余鼠都在笼内或无法自主控制时，不能策反。死亡后若尚未复活就可以替换。断线、短暂失去身体都不代表死亡 |
| 牧羊人无法换位 | 确认报点至少命中一只自由鼠。牧羊人空手在命中后 3 秒内按主技能键。核对两人是否能行动、有无读条和落点阻挡 | 内鬼可叼物，换位成功时原地放下。仅看见描边不能换位。命中才可透视内鬼并换位一次。房主看 `BoostUntil`，敌鼠固定标记看 `Echo`，内鬼本人的姓名和报空提示看 `MoleMark` |
| 内鬼吃完后报点冷却没变 | 确认报点还在冷却、确实吃完且同一份未结算过。满饱食可以吃 | 核对房主的进食回调、食物编号和内鬼本人的 `Wait`。食物每能补 10% 饱食度就减少 1 秒，最低到 0。`Cooldown` 仍是开局档位，不能预存 |
| 内鬼报点后厨师没收到标记 | 核对内鬼能自由行动，厨师仍在场，目标在镜头内且无遮挡 | 没看到目标也会进入冷却。改用正前方的自由鼠重试，对照 [MoleView](protocol.md#moleview)、报点时刻和厨师端的 Echo |
| 无法伪装 | 核对傀儡师本人是否空手、有合格目标、饱食度高于发动消耗，百变鼠是否正好换招 | 活队友可叼物，伪装成功时原地放下。鼠尸须空手，内鬼鼠不能成为目标。练习房按 U 或 I 对照活队友和鼠尸。伪装成队友时厨师抓走队友，伪装成鼠尸时厨师只抓走鼠尸 |
| 解除伪装后无法立即重用 | 冷却从成功伪装开始，默认 20 秒 | 伪装 5 秒后按 F 解除，还须等约 15 秒。满 20 秒仍能继续维持伪装。重复按键不重置计时 |
| 队友暂时不能操作 | 被模仿的活队友只能跟随镜头观战和说话。确认是否已解除伪装 | 若解除后仍无法控制，记录双方当前身体、抓持、换招和断线时点，对照 [Frame 两个身体编号](protocol.md#frame) |
| 扩展任务没有出现 | 核对“原版任务增强”、扩展任务池、双炉和双厕各自的开关，以及开局前全员同版 Advanced 报告 | 纯任务局缺报告时沿用原版。职业局缺报告时仍可见职业。扩展任务还要满足入池条件，2/2 只表示两个候选均已选中 |
| 开了扩展任务优先仍没抽到 | 按 Tab 查开局两项，若都在录像带、安眠药和保险箱之中便没有可替换的主线 | 检查两台微波炉是否可用、原版洗手间任务是否已在主线或备用位、双厕纸团能否补齐。见[扩展任务池](design.md#扩展任务池) |
| 向两个马桶投纸后进度没变 | 任务已揭晓且未锁定，纸团须由鼠放手落进未满的一侧 | 两厕各 4 团，共 8 团。检查原版任务冲突、马桶与纸团供给，房主只补剩余交付量与全场存量之间的差额，累计补发不设上限。手持纸仍算存量 |
| 两台微波炉同时运转后进度不动 | 核对微波炉任务已揭晓、任务未锁定。厨房与储藏室微波炉要关门并同时运转 | 看 1/2 提示还缺哪台。若揭晓时两台已经运转，先停一台再重启 |
| 进阶动作有按键无效果 | 先看开局锁定的开关，再检查体力、手上物品、是否在笼内、该技能的个人冷却和角色所有权 | 屏息与搬笼各自开关。记录主客身份、时序和最近一次复活。区分“未触发”和“触发后未同步” |
| 侦察或离体收回后不能再开 | 核对储备和 `Wait`。侦察至少 1.5 秒，离体至少 4 秒 | 侦察剩余达标即可再开。默认 12 秒只限回充，之后每 6 秒补 1 秒储备。离体有 10 秒冷却，之后每 3 秒补 1 秒储备 |
| 通灵师不能归位 | 身体仍存活、未被抱，距离不超过 0.75，路径无墙 | 靠近身体再按 F。储备用尽会成为普通死亡幽灵，不会自动传回身体 |
| 通灵师借尸失败 | 确认原身尚活、离体未超时，距目标不超过 0.75 | 目标须是已死亡且无人控制的其他队友身体。成功后原身死亡，队友保留复活机会 |
| 百变鼠没有新技能 | 检查职业开关、开局已分配的限量职业和当前离体状态 | 无合格技能时保持空档。正常轮换从第二次起有空档，离体期间延后，轮换不会清空个人冷却 |
| 飞鼠无法连续蹬墙 | 确认体力至少有 25%，按方向贴墙自动爬升，再按一次跳跃 | 蹬开后须先离开墙面。持续按住滑翔不会自动反复蹬墙 |
| 屏息未触发或提前结束 | 空手按 C 趴满 0.6 秒，确认稻草人已结束 | 离开趴姿、拿物、发动主技能会打断。靠近笼子不影响屏息。结束后等 20 秒并重新趴下 |
| 格斗家被抱后无法挣脱 | 看左下累计次数，检查本人冷却和本次厨师的 10 秒免疫。免疫或冷却期间仍可普通拉扯 | 同次被抱默认累计 10 次有效按键，放手重抓、换位或换招清零。跨过就绪时刻的半组只作普通拉扯。挣脱与爆发共用本人 45 秒冷却，成功后自动获得 4 秒冲刺免耗 |
| 魔术师换位无效 | 饱食度是否达到设定值（默认 15%）、本人是否还在冷却、双方是否同笼、持有者和物品归属是否一致 | 被抱或叼物都能换位，成功时双方各自在原地放物。在练习房按 X，再按 G 对照笼里和厨师手中两种起点。默认只扣发起者 15 个百分点饱食度，个人冷却 20 秒 |
| 落雷后厨师又抱着鼠 | 核对施法瞬间是否脱手，对照萨满与厨师的提示 | 从笼外全图震落一次，笼内不能发动。厨师能立即重抓、重捡。即使厨师空手，萨满也会进入 90 秒个人冷却 |
| 侦察时只看到一个任务标记 | 核对任务是否已揭晓、尚未完成，以及目标与本人的高度差 | 每帧按三维距离只标最近一项，其他任务不标记。任务筛选不影响厨师轮廓。侦察期间，隐行者在过渡及隐身时也显示轮廓 |
| 警觉亮边与厨师视角不符 | 对照同一时刻的两端画面，分别试正对、背对、隔墙和完全隐身。记录镜头方向、画幅和延迟 | [本机判定](../src/RatLab.Advanced/ScoutAlert.cs)只能用同步眼位和参考画幅估算视野边缘。亮边提示厨师所在方向，不表示距离。主动侦察仍可看穿隐身 |
| 飞鼠落地仍摔晕 | 核对本次下落是否实际进入过滑翔 | 持物、没按跳跃或没能滑翔时沿用原版摔晕判定。只有实际滑翔时重置下落计距。松键或耗尽后从最后滑翔高度算起，剩余落差过高仍会摔晕 |
| 隐身时移动速度与预期不符 | 站立行走、蹲走分开对照，按两声、三声定位铃核对渐隐 1.2 秒、渐显 1.8 秒。两段加速度 20%，完全隐身 130%，恢复显形 100% | 核对 `CloakActor` 和服务器阶段，查看 [ChefMovement](../src/RatLab.Advanced/ChefMovement.cs) 前缀与后缀。倍率作用于原生加速度，不能直接按单帧位移推算。趴下动作不变 |
| 隐身时交互无反应 | 两声渐隐，三声显形。未恢复实体时不能抓鼠、捡物或操作机关 | 完全隐身时按 Shift、RT 或使用键触发显形。显形后再按一次交互。完全显形后要再等 8 秒才能隐身 |
| 空笼没有搬动 | 确认房主已开启搬笼、冷却结束，笼门关好、笼内无活鼠、无人开锁 | 空手、显形、距笼子不超过 2.5，瞄准笼门或笼身。若有原版交互，先移开准星避开它。右下角显示“搬空笼”后按住使用键（默认 E）0.8 秒。松开或移开准星会取消。检查候选笼位是否有人。法阵在 3 号点时不能搬去储藏室 |
| 换场后部分机关留在上局地点 | 按[协议](protocol.md#frame)拆出任务方案和法阵点，再核对 [ReorderLayout](api.md#跟随原餐厅的布局) | 电脑始终在办公室，随办公室对调。连续两套方案可能共用个别位置。检查 9、23、34 号点随矮柜偏移，35 号保险箱让开新仓库的地板洞 |
| 换场后看到按钮却没有机身 | 记录布局编号、地点、任务名、视角以及主客端 | 对照 [NativeReorder](../extensions/RatLab.Rooms/NativeReorder.cs) 的 `early culling groups` 与 `ready` 日志，检查遮挡组初始化、家具表面和原版物品刷新点。先关闭对应开关，再用独立副本复现 |
| 解题后不能再次开门 | 检查本局是否已完成过盘面，包括空笼时解完 | 已完成盘面不重开。换新局重新解题，手动开锁始终可用 |
| 主技能冷却与预期不符 | 隐行者完全显形后固定冷却 8 秒，同一时间只有一名内鬼。敲锅、稻草人、追猎和内鬼报点按开局总鼠数核对，包含普通鼠 | 1～7 只为 30 秒，8～11 只为 26 秒，12 只起为 22 秒。中途阵亡、离开、复活不换档。发出第二声敲锅时延长 5 秒，内鬼吃完食物按每 10% 饱食度缩短 1 秒报点等待 |
| 敲锅首声没有预警 | 须抽到回声者、空手且主技能已就绪。检查起手时老鼠是否能自由行动 | 点按左 Shift 或手柄 RT。F 只切换手电。笼边也可发动，全图预警 1.8 秒，未命中也会冷却 |
| 敲锅首声有预警却没标记 | 预警期可以移动。核对预警名单中的鼠在接下来的 1.5 秒监听期内是否自由、着地并移动，房主收到的水平速度须大于 0.05 米/秒 | 每只首次触发时单发一条 [Echo 事件](protocol.md#cast)，留一个固定位置，默认 1.5 秒。停步不撤回，再走不重复 |
| 敲锅无法追加 | 首声至少听见一只，监听结束后 6 秒内，原厨师空手再按左 Shift 或 RT | 期限从监听结束算。标记消失后仍可追加。发出第二声后不能再追加，敲空也延长 5 秒冷却 |
| 第二声后没定身或持续时间不符 | 对照[听声两次判定](protocol.md#敲锅的两次判定)核查同一身体、可探测状态和服务器时间 | 第二声预警 0.4 秒，停步无效。鼠方 `Rooted` 持续 0.6 秒，厨师方同一编号对应标记时限。转头、重力、非移动交互保留 |
| 游戏更新后校验失败 | 报错中的类、方法名、原签名或字段 | 对照 [接入点](hooks.md) 复查执行端和写权限，先停用受影响的模块 |

## 版本变更与回退

1. 固定触发条件，留下可重复的最小测试。不要附上玩家编号、完整日志、私有路径或游戏文件。
2. 更新对应模块。调整公共接口前先列出所有使用者。消息字段语义变化时更新进阶协议代号。
   在 [Directory.Build.props](../Directory.Build.props) 同步更新版本和打包时间，同步更新 [基础插件](../src/RatLab.API/Panel.cs)与[练习房标识](../extensions/Practice/Room.cs)。开局频道和包名分别从 [Session](../src/RatLab.Advanced/Network/Session.cs) 与项目版本核对。每次发布使用新的偶数秒时间戳。BepInEx 5 会按路径和修改时间复用类型缓存。v9 和 v10 最早一批包共用旧时间戳时，启动日志可能沿用旧元数据。先比对 DLL 内容，不要为此重装或清空配置。
3. 检查锁文件、测试、契约、打包结果和安装说明。标识游戏 Build、Git 提交、包摘要及未验证事项。四插件和独立地图试验分别记证据，记录本机包不等于已上架。
4. 在独立测试安装上按 [实测表](playtest.md) 走一轮。对外发布前更新 [变更记录](../CHANGELOG.md) 并确定项目许可。四插件元数据以 `Directory.Build.props` 为准，复测以 Git 提交和包摘要区分构建。
5. 若只想恢复某页设置，在该子页恢复默认值。跨版本回退时完全退出游戏，将现有 RatLab 模块移到游戏目录外，再按目标版本的安装说明恢复同一套插件。联机不混装版本。从 v8 升级先移出旧插件和独立的 `RatLab.Multiplayer.dll`，旧 Multiplayer 的人数设置不会迁移。QoL 和 Advanced 沿用相同插件 ID，可能读到旧配置值，换版后先复核。保留原有加载器、配置和其他插件，不删除 BepInEx 目录或覆盖游戏程序集。

## 维护例程

- 只运行测试时可用 `dotnet test tests/RatLab.Tests -c Release`。
- 更新图鉴数据后用 `python guide/build.py`，检查 `.artifacts/guide` 里的文件可在离线浏览器中使用。
- 升级加载器时核对官方发布资产、哈希、依赖、目标运行时和启动日志。先替换 `Directory.Build.props` 的加载器版本和摘要，再从空依赖目录重建。
- 每次修改 GitHub Actions 固定版本时，核对提交确实属于官方仓库，并在 PR 记录升级依据。CI 不需要游戏副本、Steam 账号或额外凭据。
