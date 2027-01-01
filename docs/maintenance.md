# 维护手册

**开发线以 `0.0.57` 为示例。** 从 v58 起，交给玩家的每批新内测包都在单独的打包分支升号并更新说明，原包转发沿用原号。批次见[内测交付记录](verification.md#首发前的内测交付)。[房主同意首发](decisions.md#发布和权限)后，首发线才切到 `1.0.0`，按[发布清单](distribution.md#公开那天一次做完)重新打包验收。

先看[文档地图](README.md)和[验证记录](verification.md)。在仓库根目录运行 `python -B eng/verify.py` 可复现便携检查。`--content-only` 只跳过需要 .NET SDK 的 C# 检查，其余 Python 测试、图鉴生成和离线页面核对照常执行。缺少 Node.js 或 .NET SDK 时，脚本在开头就会指出。能找到 PowerShell 7 时，测试还会用临时样本检查离线准备脚本。`node guide/test_score.cjs` 可单独复核试算逻辑、导出与[手册表格](roles.md)。打包会先执行同一套内容检查。已在本机缓存依赖且当前没有联网条件时，`--offline` 在锁定恢复时跳过 NuGet 在线审计，CI 仍按默认设置审计。本机补丁和打包另按下文执行。

## 工具与本机输入

| 依赖 | 用途 |
| --- | --- |
| Windows x64、Rat Game 本机 Steam 副本 | 游戏和 Unity 程序集，包括 `Rat Game_Data/Managed/Sirenix.Serialization.dll`。仅本地编译引用，不装入插件包 |
| .NET 10 SDK | 构建目标 netstandard2.1 的插件和 net10.0 测试 |
| PowerShell 7、Python 3.10+ | 构建编排、离线图鉴、归档和校验 |
| Node.js 20+ | 执行工作台计分与示例测试，使用内置模块，无需安装 npm 依赖 |
| BepInEx 5.4.23.5 Windows x64 | 加载器与 HarmonyX。准备脚本固定原始压缩包的 SHA-256 |
| UnityDoorstop 4.5.0 的原始源码 ZIP | v40 起随朋友局完整包提供。随附的[六份上游声明](../notices/sources.json)和归档都按 SHA-256 核对。源码不参与模组编译 |

### 日常改动只查源码

只查文档、链接和代码边界时用第一行。需要核对 C# 类型和跨项目调用时用第二行或第三行。先准备好本机游戏程序集与 `.deps`，从 PowerShell 7.4 或更高版本进入仓库根目录。

~~~powershell
python -B eng/check.py
./eng/check-managed.ps1
./eng/check-managed.ps1 -Project src/RatLab.Advanced/RatLab.Advanced.csproj
~~~

[源码检查](../eng/check-managed.ps1)只向 MSBuild 查询求值后的文件、引用和条件符号。它用 Roslyn 在内存中检查引用关系，默认覆盖六个正式插件和独立练习。不执行构建目标，不生成 DLL、归档或游戏副本。指定项目时连同它依赖的项目一起检查。这个入口需要 .NET SDK 的 .NET Standard 2.1 引用包。它不运行分析器、织入补丁或测试游戏行为。更新框架、语言版本和版本生成目标后，须重新核对该入口。

### 只核对现有完整包

保留原件。只查文件时无需编译、解压、启动游戏或重新打包。在仓库根目录用 PowerShell 7 读取[项目版本](../Directory.Build.props)，按[探针共用的包名函数](../tests/RatLab.LocalPair/Release.ps1)定位本次 ZIP。若归档在别处，只改目录。手头只有原包时，可直接将 `$package` 设为其实际路径，运行最后两行。

~~~powershell
. ./tests/RatLab.LocalPair/Release.ps1
$version = Get-RatLabVersion
$package = Join-Path './.artifacts/dist' (Get-RatLabReleaseName $version)
(Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash
tar -tf $package
~~~

先与分发方单独给出的可信摘要或[对应批次的记录](verification.md)比对。打包目录的 `SHA256SUMS.txt` 应只有一行，对应这个完整包。同号候选也可能内容不同。若 ZIP 和清单来自同一未经核实的来源，可以核对传输是否完整，来源仍需确认。

**朋友拿到的文件对不对？** 可以把同批生成的核对页单独发给朋友。浏览器离线打开，选完整 ZIP 核对归档，或另选 `BepInEx/plugins` 中的六个 Rat Lab DLL 核对插件。覆盖安装时也要查看子目录中是否有旧副本。网页只对照手选文件。进大厅按 **F8 → 玩家** 查看各端上报。菜单打不开时先查 `BepInEx/LogOutput.log`。

[打包入口](../eng/package.ps1)在写完完整包和清单后，调用[生成器](../eng/install_card.py)将核对页写入 `.artifacts/guide/`。例如 v40 的文件名是 `RatLab-v40-Check.html`。它单独放在包外，避免归档包含自己的摘要。仅补生成时在仓库根执行 `python -B eng/install_card.py`。生成器复用[只读预检](distribution.md#只读预检)，从同一批已核对的字节取 ZIP 和插件的 SHA-256，无需启动游戏。核对页生成失败时保留已写出的归档。修好后重新生成，先用同批包复核再分享。

| 位置 | 对照[打包清单](../eng/package.py)核对 |
| --- | --- |
| 游戏根目录及 `BepInEx/core/` | 与[指定版本](../Directory.Build.props)的 BepInEx Windows x64 原包对照。根目录有 `.doorstop_version`、`doorstop_config.ini`、`winhttp.dll`，原包的 `changelog.txt` 改放在 `RatLab-Docs/BepInEx-changelog.txt` |
| `BepInEx/plugins/` | 恰好六个文件，各一份。应为 `RatLab.API.dll`、`RatLab.Config.dll`、`RatLab.QoL.dll`、`RatLab.Advanced.dll`、`RatLab.MapLoader.dll` 和 `RatLab.Rooms.dll` |
| `RatLab-Docs/` | 保留上述 `BepInEx-changelog.txt`，另有项目许可 `LICENSE.txt`、第三方声明 `THIRD-PARTY-NOTICES.txt` 和随附源码 `UnityDoorstop-4.5.0-source.zip`。源码无需解压 |

整包共 31 项。加载器 22 项，已含它自己的变更记录，加六插件和上述三项附件。

[打包脚本](../eng/package.py)单独校验三份指南的标题、版本与包名。指南和离线网页都在归档外，可单独交付。离线页面根元素标明用途和版本。图鉴与职业速查随插件版本，地图编辑器按图纸格式校验。职业速查只靠 CSS 工作。

报告重复、缺失或多余的路径。完整包不含游戏程序集、练习房、探针、配置或房主的 `Practice.room`。文件名无法证实版本或来源。排查已安装的副本时，再逐件比较六个 DLL 与可信完整包内同路径文件的 SHA-256。探针按场景提取插件，不能代替逐项核对归档。

### 本地打包

给玩家打新内测包时，先在打包分支按[版本变更与回退](#版本变更与回退)同步六插件版本、打包时间和说明。提交后在该分支的仓库根目录运行。交付目录和[验证记录](verification.md#首发前的内测交付)都写明源码提交短号。

~~~powershell
$env:RATLAB_GAME_DIR = 'D:\SteamLibrary\steamapps\common\rat game'
./eng/prepare.ps1 -ForPackage
./eng/package.ps1
python -B eng/release_preflight.py
~~~

只有[准备脚本](../eng/prepare.ps1)会下载缺少的上游 ZIP。只编译或跑模拟时直接运行 `./eng/prepare.ps1` 即可。加 `-ForPackage` 会一并准备[指定版本的源码](https://codeload.github.com/NeighTools/UnityDoorstop/zip/refs/tags/v4.5.0)。校验通过后仅把源码 ZIP 存入 `.deps/`，不展开或执行。两个 ZIP 都不进入 Git。

已有原始归档时可完全离线准备。把下方路径换成本机文件，两个归档都已缓存时省略 `-Archive` 和 `-DoorstopArchive`。

~~~powershell
./eng/prepare.ps1 -ForPackage -Offline -Archive 'D:\Downloads\BepInEx_win_x64_5.4.23.5.zip' -DoorstopArchive 'D:\Downloads\UnityDoorstop-4.5.0-source.zip'
./eng/package.ps1 -Offline
python -B eng/release_preflight.py
~~~

准备时 `-Offline` 禁止下载，缺档或哈希错误会停止。构建及打包时 `-Offline` 关闭 NuGet 网络审计和 SDK 工作负载清单更新，还原只使用已有 NuGet 缓存和本地 `.deps/` 源。依赖不全先备齐，打包不会代为下载两个上游 ZIP。此开关与便携检查脚本的 `--offline` 分开。相对游戏路径按调用目录解析。

[构建入口](../eng/build.ps1)单独运行时检查主解决方案、便携测试、空白与核心插件契约。[打包入口](../eng/package.ps1)会先执行 `--content-only` 的全部内容检查，再构建 [Rooms](../extensions/RatLab.Rooms/README.md) 及其依赖 [MapLoader](../extensions/RatLab.MapLoader/README.md)。打包只从已验证摘要的本地原包取加载器。脚本对照版本和协议检查[中文安装说明](install.md)，逐文件读回 ZIP，检查通过后再替换本地成品。打包不会修改游戏安装、推送或上架。

**朋友局只交付 `.artifacts/dist/` 内本次清单列出的完整包。** [安装说明](install.md)列出本版文件名。脚本在 `dist/` 内最后写入 `SHA256SUMS.txt`，供维护者核对和留档。不要分发目录中遗留的其他归档或个人文件。替换出错时脚本逆序回滚。若中断留下 `.artifacts/.dist-publishing`，先排除仍在运行的打包进程，再比对上次清单并保留可恢复的原件。

**从朋友局玩家角度复核。** 在 Steam 安装外准备隔离副本，按[安装与回退](install.md)分别试全新安装和覆盖旧版。先备份插件与配置到副本外，移出重复插件。两种情况都把同一份完整包解压到 `Rat Game.exe` 同层，替换同名文件。核对六个插件各一份、加载器和三项附件齐全，已有配置、自带图和其他模组保留。覆盖不会清掉旧资料。把 `RatLab-Docs/` 中遗留的旧指南和网页另行归档，以同版单独提供的资料为准。回退时移出六个插件，整套恢复目标版本及需要的配置备份。启动检查按[隔离实机要求](#隔离实机与真人联机)执行。

[中文说明](install.md)、[英文上手指南](install.en.md)和[地图编辑器](../extensions/RatLab.Rooms/Editor/room-editor.html)可独立交付。[内置词表](localization.md)随各插件构建，不依赖外部语言文件。平台候选另按[分发核对](distribution.md)检查。`python -B eng/platform_packages.py --check` 从已核验的朋友包比对 `.artifacts/platform-packages/` 中现有的两个候选包。下文的双端、三端探针都使用含加载器的朋友包。

### 地图复核

[地图扩展](../extensions/RatLab.Rooms/README.md)从 **F8 → 地图 → 地图来源** 进入。按 [RoomSync.Channel](../extensions/RatLab.Rooms/RoomSync.cs) 和 [RoomsPlugin.Version](../extensions/RatLab.Rooms/RoomsPlugin.cs) 核对当批地图频道，例如 `ratlab.rooms.7.0.0.57`。全员使用同一份完整包，客机跟随房主预设。保留一份指定的职业和任务预设，按[对局计划](playtest.md#扩建与独立挑战)对照短局、回餐厅和选图失败。

| 模式 | 核对条件与故障定位 |
| --- | --- |
| 餐厅 → 餐厅布局 → 单间扩建 | 真人单厨 2～16 人，普通或节日主题。六间房保留原任务，扩建本身不移动服务铃。「扩建房间」选随机只抽前五间，传菜间需手选。开启职业或任务任一项时，核对全员同版 API 和 Advanced 报告。两项都关时可独立测试扩建 |
| 餐厅 → 餐厅布局 → 随机大改或手选地图 | 人数、主题和同版条件与扩建相同。`Mode = 1` 时，按[配置与网络房型](protocol.md#消息与编号)核对六个手选项。「随机大改」（`Room = 11`）从中等概率抽取，排除上次重排所属的选项。「每晚都不一样」（`Room = 7`）从十种摆法中抽取，连续手选时排除上次的实际房型。旧配置 16、22 应归到 7，抽到开放厨房和打烊搬家时仍发送 25、31。两种选择都隐藏桌间隔断，切回单间扩建后原开洞方向应恢复。核对两端实际房型、原版任务数及职业和任务预设 |
| 手选地图 → 展开地图列表 | 「地图」箭头双向循环，失重厅向左应到没画完的餐厅，没画完的餐厅向右应回失重厅。展开后从当前图所在页开始，第一页 5 项，第二页 1 项。「下一页」从第 2 页回第 1 页。展开时按箭头，列表应跟到新选项所在页。点选地图后自动收起，重选当前图也收起但不写配置 |
| 餐厅 → 保持原图或单间扩建 → 桌间隔断 | 人数、主题和同版条件与扩建相同。`Screen` 取 0～3，依次为不加隔断、随机、靠厨房开洞、靠窗开洞。可单开或叠加任一扩建。核对[房型 9～14、16 与种子](protocol.md#消息与编号)及[两种洞口](slot-review.md#桌间隔断的现场复核) |
| 自制地图 → 拼房地图 | 原餐厅、2～4 人、真人单厨。随机生成、三张内置图和房主自带图均检查服务铃与水槽。自带图要选 `Mode = 2`、`Drawing = 4`。缺失、不可读、超限或格式不符时，本局应保留原餐厅和相应职业、任务设置 |
| 餐厅 → 餐厅布局 → 原房重组挑战 | 原餐厅、2～4 人、真人单厨，普通或节日主题。随机只抽前五套，鼠道厨房须手选。检查服务铃和警报器两项任务 |

房主在[开局回调](api.md#谁接管本局任务)按实际目标决定是否暂停职业与任务。两项预设都开时，进短局应无 Advanced 会话。切回餐厅时职业和任务预设、隔断开洞方向应保留。切换地图来源回到餐厅时，餐厅布局为「保持原图」。若地图确认前回退，也应按原预设与版本报告开局。若已发送启动消息后建图失败，整房返厅，核对同进程重开和旧遮罩清理。

**选择记忆。** 本次运行中，选一张非首项的地图，改为随机大改或单间扩建，再切回手选地图。核对选中上次手选项，列表已收起。另试切到自制地图再回来，先确认「保持原图」，再手动切回「手选地图」查记忆。只保存当前房规，单独的浏览页码和上次手选记忆不写配置。重启后检查现存 `Mode` 与 `Room`，不要把临时记忆当成独立存档。

**重排后的任务摆位。** 大厅显示基础表规模。按[任务方案与法阵点](protocol.md#餐厅摆位与微波炉)分别查原位、只开法阵、只开随机任务点和两项全开。失重厅与打烊搬家要拒绝 5、6 号法阵，关闭任务点也一样。储藏室放笼时再排除 3 号。开放厨房与打烊搬家排除 37 号酒瓶点，横摆长桌排除 38 号。对照[范围测试](../tests/RatLab.Tests/SeatingTests.cs)和两端实际位置，记录首帧与建图回执的先后。回原图时复核这些限制已撤销。

[离线编辑器](../extensions/RatLab.Rooms/Editor/room-editor.html)可导入符合模板的 Tiled `.tmj`。点“导出 Practice.room”，确认是 1～1024 字节的有效 UTF-8 布局，文件名没有下载序号或多余扩展名。检查两个目录时分开处理。

- **联机**用房主游戏目录下的 `BepInEx/config/RatLab/Layouts/Practice.room`。按需创建普通目录，不用目录联接或符号链接。每局开局读取一次。客机只在内存中接收和校验。重启一局后再核对更换的文件。
- **单机**用练习副本根目录下的 `Layouts/Practice.room`。按 H 选「拼房与自制 → 自制地图」读取。修改后重选「自制地图」才会重读，按 R 仍使用已载入的布局。修改单机图不会改动联机目录。

v23 的[双端记录](../tests/RatLab.RoomsPair/README.md)覆盖三张内置图和原房重组 A0～F1 共 12 种布局与铃位组合的双任务。[同机三端](../tests/RatLab.RoomsTrio/README.md)另验了交错库房的抓鼠、送笼、救援、出笼及返厅。同包另验了两张房主自带图、捷径与进阶规则组合、交错库房四人进入和退出。[验证记录](history/verification-to-v53.md)区分定位、步行、计分与只验证握手的部分。v24 同包验证见[历史报告](history/verification-to-v53.md#v24-加载中断与单人任务)。加载回厅回归优先复跑 [Interrupt](../tests/RatLab.RoomsPair/README.md)。跨机 Steam、其他地图三四人时的实际寻路仍需另验。

**提前返厅后仍被加载画面挡住。** 房主自带图无效时，正常加载会保留原餐厅。另有一种情况是原生加载遮罩刚出现，房间便被强制送回大厅。v24 修复了客机已在大厅却仍被本次遮罩挡住的问题。复核时区分正常回退、提前中断和下一局重新加载。尚未确认此前的全员黑屏与此问题同源。若再次发生，请按下方说明在重启前保留各端日志。

## 分层验证

先在 PowerShell 7 运行 `./eng/check-evidence.ps1`，用合成记录检查角色、大厅和地图的验收脚本能否拒绝不一致的结果。它不启动游戏。吞食、任务和其他需要真实记录的反例按各测试目录说明在实测后运行。

| 层次 | 能说明什么 | 不能说明什么 |
| --- | --- | --- |
| xUnit 纯规则 | 分队、职业名额、边界、个人计时、换位候选 | Unity 生命周期 |
| 模拟会话 | 使用实际 `Round`、`LobbySync` 和 `Session` 源码配合模拟 NGO，验证消息种类、来源、局次、收件人和跨局回调 | 网络传输、实际延迟 |
| Windows 组合测试 | 真实 HarmonyX 加载 8 种插件组合，模拟动作、HUD 文本、抓取、名额和冷却 | Unity 渲染、BepInEx 实际启动或 Steam 通信 |
| 本机契约 | 按[接入清单](hooks.md)核对补丁注册、原生方法、DLL 依赖、参数和外部成员。实际以本次构建的检查结果为准 | 补丁一定被游戏实际执行 |
| 完整包检查 | 核对 ZIP 内容、摘要与隔离副本上的安装、升级和回退 | 插件已由游戏实际加载 |
| 单人练习 | 独立练习插件的菜单、场景、操作和画面 | 正式六插件的加载、跨端消息或 Steam 时序 |
| 同机双端或三端 | 多个隔离进程运行 NGO 与 UnityTransport。按场景核对收件人、角色归属、场景状态和重连 | Steam 邀请、跨机时延、真人语音和主观手感 |
| 真人跨机 | 在所测环境下观察 Steam 连房、HUD、抓取、过图、计分和返场 | 未覆盖地图和人数的稳定性 |

更换游戏版本时，先在隔离副本核对原版大厅和主菜单 Build。确认测试进程已退出后，用新的本地程序集执行构建。若游戏路径不同，请重新设置环境变量。无需将新旧 DLL 复制到仓库。

### 对比掉帧

需要定位卡顿时，在这一台机器的启动选项中临时加入 `-ratlab-perf`。结束后移除。默认不启动统计。只在游戏处于前台、已经入局并且画面稳定显示时，才会每约 10 秒向 BepInEx 本地日志写一行 `[RatLab.Perf]`。记录不含玩家名、账号或实时坐标。

每组依次是采样帧数、平均帧间隔、最慢一帧的间隔、耗时至少 33 毫秒的帧数。时间单位为毫秒。比较相同人数、地图、角色和路线，先站定，再让厨师反复看向同一处，最后做一次开关侦察。切走窗口和换角色会重新开始本段。

打开[帧间隔对照页](performance/index.html)，选择一到两份日志。页面仅在本机分块读取，按版本、主客机、地图和职业汇总。均值按帧数加权，慢帧次数取记录里的计数。锁定 30 帧时每帧约 33.33 毫秒，不能只凭慢帧占比判断卡顿。两份文件要来自独立采样，避免同一次运行重复计算。

排查「抽到侦察员就卡」时，先保持相同的设备、地图、站位和厨师朝向，不按技能键。用普通鼠、侦察员、侦察员、普通鼠的顺序各录一轮。新版对照页单列开启前未亮边和亮边的完整采样，每种对照双方至少两段才计算差值。普通鼠不会记录厨师朝向。该表不能分辨开局未收到身份的普通鼠、自动化探针开销或首次按键的单帧尖峰。

查[后场重排](history/verification-to-v53.md#v40-前厅画面对照)时，先关闭职业和随机任务点，固定主题、西门角度、镜头、分辨率与画质。按 8、9、9、8 的顺序进图，每次在同一位置朝西和朝东各留两段完整采样。帧间隔与绘制量分开记。若只有朝西的 9 号重复变慢，再验证哪些物件在遮挡后仍有成本。

| 分组 | 观察时刻 |
| --- | --- |
| `all` | 当前时段的所有帧 |
| `off`、`edge` | 首次侦察前，警觉未亮、已亮 |
| `scan`、`scan+edge` | 主动剪影显示时，警觉未亮、已亮 |
| `after`、`after+edge` | 收起剪影后，警觉未亮、已亮 |

各组样本数可能不同，比较慢帧占比时要除以各自帧数。帧间隔只说明卡顿与某阶段是否同时出现，不能归因到某一行代码。

### 组合测试

在 Windows x64 上运行 `./eng/prepare.ps1` 和 `./eng/smoke.ps1`。使用 .NET 10 的编译器、系统 .NET Framework 4.8 和经过校验的 HarmonyX。驱动程序将相同的四份插件源码分别绑定到模拟类型，在八个新进程中测试 API 单独运行以及其余三个核心模块的所有组合。掩码中 1 表示 Config，2 表示 QoL，4 表示 Advanced。失败时可在 `.artifacts/smoke` 里运行 `./Run.exe 7` 复现四个核心插件同时启用的组合。两个地图插件、真实加载器启动和完整包安装另验。

先用[对局回归](../tests/RatLab.Tests/Transport/RoundLifecycleTests.cs)和[大厅回归](../tests/RatLab.Tests/Transport/LobbySyncTests.cs)复现同步重开，确认旧停服通知不会结束新局，旧状态、断线与停服通知不会移除新大厅的同号连接报告。再用[生命周期场景](../tests/RatLab.Smoke/LifecycleScenarios.cs)核对同帧嘲讽去重、直接重开、事件内嵌套开局和订阅者异常隔离。验收时核对同一游戏及网络实例重开后，旧通知不会进入新局，旧局清理和新局开场的订阅者同时报错时，日志按顺序保留事件名、订阅方法和原异常，其他有效订阅者仍会收到通知。真实游戏签名由 [ContractCheck](../tests/RatLab.ContractCheck/Program.cs) 另行核对，包含连接审批、原版咬线判色和保险箱输入。旧的电脑改题与推瓶重量仅在隔离回归中核对。模拟产物不得混入游戏或正式安装包。

### 隔离实机与真人联机

实测使用游戏安装目录以外的新副本，副屏、静音。保留用户进程、Steam 安装、设置和存档。使用脚本生成的隔离标记与启动参数，确认本次测试写入的位置。只操作本次启动的测试进程。本机测试房、单人练习与多端探针分开建副本，均不得放进玩家安装目录。

**本机测试房。** 按[独立启动说明](../extensions/TestRoom/README.md)准备副本，双击「进入测试房」。只装 `RatLab.TestRoom.dll`，不进联机包。在副本目录运行 `./Start-TestRoom.ps1 -CheckOnly` 只查文件。所有游戏进程退出后，用 `./Start-TestRoom.ps1 -SelfTest` 启动自检。

**开发版单人练习。** 按[本机重建](../extensions/Practice/README.md#本机重建)准备带 `.ratlab-solo` 标记的副本。插件目录只放 `RatLab.Practice.dll`，另装联机插件会重复打补丁。双击默认的「进入练习房」，等菜单自动打开。按 H 打开 8 类、54 行、85 项的菜单并定位当前练习，Esc 逐级返回，R 重练。

| 菜单 | 现场复核 |
| --- | --- |
| 厨师技能 | 枪手试射。守望者等机器贴身扣鼠报警，分别试走近按 E 接手、空手按 Shift 折返自动抱鼠。追猎者分析脚印，对照即时、3 秒和 6 秒的标记。牧羊人试抱另一只清醒鼠直接换人，再试内鬼吃食物和叼着奶酪报点。传送后只有厨师移动，奶酪仍在内鬼嘴里。翻页选[赌徒](../extensions/Practice/README.md#赌徒)，空手按 Shift 进厨房。按 T 切鼠，用 D 推碗。切回厨师，走近按 E 揭碗，放下后再按 E 抓鼠 |
| 老鼠职业 | 欺诈师试六鼠分身的三对转向、跑跳和撞墙，按 Y 躲碗，再按 F 放出假碗。按 G 切换两个镜像试验。傀儡师对比队友、鼠尸和[物品伪装](../extensions/Practice/README.md#物品伪装)的视角与互动。[通灵师](../extensions/Practice/README.md#死后借尸)清醒空手、没有读条时按 G 练死亡，成为幽灵后按 Y 准备鼠尸，靠近按 F 还魂。翻页试飞鼠和幽影。塔罗师按 F 代抽或自抽，按 T 选牌。用倒吊人和教皇对照笼内与笼外 |
| 抓捕与救援 | 在「押送与挣扎」选被抱挣扎，按 G 换普通鼠和格斗家、Y 抱起或放下、V 换厨鼠。新预设下，格斗家同次被抱时应累计 8 次有效 F、发力 4 次。对照普通鼠的拉扯、反向修正和放手恢复。「鼠夹与救援」分别试[布夹与治伤](controls.md#布夹与治伤)、[笼门装夹](playtest.md#笼门装夹)，离开后查鼠夹和笼门复原 |
| 躲避与放逐 | 从鼠视角试静步和隐行者观摩。「放逐挑战」选随机放逐，按 R 重抽。再分别指定跳绳、记单与跟按，跳绳时按 Y 练跳缝。联机另查房主裁决、回场与结算 |
| 餐厅任务 | 试电脑加法、双炉、双厕、报尾号和[叼戒指回窝](playtest.md#叼戒指回窝)。用任务点巡览对照[点位复核单](slot-review.md)查模型、按键和渲染 |
| 整张餐厅 | 「前厅摆位」选四桌换位，查桌椅和 Tab 轮廓。「两间房，四张桌」对照[电脑](playtest.md#两间房四张桌)和[戒指](playtest.md#叼戒指还是咬电线)开局。[双廊餐厅](playtest.md#双廊餐厅)从出生点完成三项。「三门配货间」先钻架底，再按 V 换厨师绕架，按 R 重开。翻页选「环廊餐厅」，试洗手间水槽。再查开放厨房的中岛和南巷、失重厅的斜坡和跳台，再从「整厅异象」逐张进入新增五图，回普通图查复原 |
| 房间改造 | 展开「餐厅通道」试传菜回环的厨房鼠洞、书柜北廊的开闭、厨房南门的门洞和藏身箱。再切换扩建房间和原房重组，检查旧碰撞和小地图是否清理 |
| 拼房与自制 | 依次选随机拼房、拼房样例和自制地图，核对服务铃、水槽与地图。试改图后重练和重读 |

**练习自检。** 详见[专项参数与完成标记](../extensions/Practice/README.md#练习自检)。保留 `-ratlab-practice -ratlab-verify -noaudio` 与副屏设置。四组菜单检查分进程运行，各自要求日志中出现 `HUB CHECKS COMPLETE failures=0`，且无异常或 `CHECK FAIL`。

- `-ratlab-hub-check -ratlab-hub-featured` 逐一打开「新玩法」的八个入口，检查 R 重练和 H 返回时的分类定位。两项新任务用 `-ratlab-hub-drunk-run`、`-ratlab-hub-vault-snack` 分别检查，完整参数见[练习自检](../extensions/Practice/README.md)。普通与节日两次都要比对原场景装饰的实际开启状态。
- `-ratlab-hub-check -ratlab-hub-tour` 用中英文浏览 8 类、54 行、85 个场景选项。核对 40 行直达、14 行展开、逐级返回、菜单定位、随机放逐以及 [63 项常规练习](../extensions/Practice/PracticeTourChecks.cs)的鼠标和键盘重练。其余 20 项另查餐厅布局和开局任务，叼戒指回窝和密室偷吃单独检查。
- `-ratlab-hub-check -ratlab-hub-lock-trap` 检查[笼门装夹](../extensions/Practice/PracticeLockTrapChecks.cs)。核对预览与安装位置、按 T 换人、提前松手、拆夹后开锁和直接开锁。进度到 25% 时只晕一次，醒来再试仍能开门。两条路线都应放出三只鼠，换课后笼门、读条和鼠夹数量复原。
- `-ratlab-hub-check -ratlab-hub-maps` 检查[整张餐厅 17 项和餐厅通道 3 项](../extensions/Practice/PracticeMapChecks.cs)，共 19 种布局。核对换图、菜单定位、换角色和重开。电脑开局查答题扣星与桌烛揭晓，戒指开局查重练后首卡。双廊餐厅查两条通道和三张任务卡，切回四桌换位查恢复抽签。从配货间、后廊、开放厨房、失重厅和整厅异象五图分别回原图，查货架、通道、服务铃、水槽和桌椅复原。
- `-ratlab-hub-check -ratlab-hub-ring` 检查[叼戒指回窝](../extensions/Practice/PracticeRingChecks.cs)。对照两处盒位、任务地点、窝外松口后的拾回提示、R 重练、G 换点、穿管送达、个人完成数和扣星，再切回报尾号与任务点巡览。自检分段从柜面和当局管口起步，另按[对局计划](playtest.md#叼戒指回窝)手动从地面跳上柜、找管并走完全程。

整厅专项另开进程，去掉 `-ratlab-hub-check`，分别核对 `REORDER CHECKS COMPLETE failures=0`。普通和节日主题分开记录。

- 「两间房，四张桌」用 `-ratlab-reorder 9` 查场景，暂停计分。用 `-ratlab-reorder 10` 分段[检查戒指送达](../extensions/Practice/DeliveryChecks.cs)。入窝扣一星、个人完成数加一，桌烛揭晓，预订牌仍隐藏。松口不重复计分。
- 「双廊餐厅」用 `-ratlab-reorder 11` 检查[通路与地图](../extensions/Practice/CircuitMapChecks.cs)。再加 `-ratlab-circuit-goals` 检查[三项任务与结算](../extensions/Practice/CircuitGoalChecks.cs)。
- 「三门配货间」用 `-ratlab-reorder 12` 查[三门通路与复原](../extensions/Practice/DispatchChecks.cs)。单人启动参数 12 和联机由 `Room = 7`「每晚都不一样」抽中时（旧配置 `Room = 14` 归一到 7）都对应布局 11。
- 「环廊餐厅」用 `-ratlab-reorder 13` 查[厨师起点、过门与水槽](../extensions/Practice/EastLoopChecks.cs)。联机由 `Room = 7`「每晚都不一样」抽中（旧配置 `Room = 15` 归一到 7），两者都用布局 12。
- 「开放厨房」用 `-ratlab-reorder 16` 查[拱门、中岛、服务铃与南巷](../extensions/Practice/OpenKitchenChecks.cs)，对应布局 13。联机从 7 号抽取，实际房型为 25。加 `-ratlab-preview` 留下靠近、后退和转头三张画面，按[门口复核](slot-review.md#新门外能否看见室内)检查原位货架。
- 「失重厅」用 `-ratlab-reorder 17` 查[倒悬桌椅、掩体、斜坡与跳台](../extensions/Practice/GravityAnomalyChecks.cs)，对应布局 15。
- 单人练习的「整厅异象」保留 18、20～23 号。分别传 `-ratlab-reorder` 加 18、20、21、22 或 23，依次核对血月烛海、盗梦镜厅、沉船餐厅、[打烊搬家](../extensions/Practice/ClosingChecks.cs)和没画完的餐厅。打烊搬家在[联机](protocol.md#消息与编号)时从 7 号抽取，实际房型 31、布局 16。23 号对应布局 24。

**通灵师、地夹和下药分开检查。** 在静音隔离练习副本保留 `-ratlab-practice -ratlab-verify`，去掉 `-ratlab-hub-check`，每次只加一项。下表是预期结果，实测记录见[验证记录](history/verification-to-v53.md)。

| 专项参数 | 重点检查 | 结束标记 |
| --- | --- | --- |
| `-ratlab-afterlife-check` | [还魂与法阵](../extensions/Practice/AfterlifeChecks.cs)分两轮。确认前两次送笼为 2、4 倍，其中一轮在两次送笼间主动借尸换身。首次死亡拒绝自己遗体和迟到的归位操作。分别借尸还魂及点亮五烛用法阵复活，再送笼回到 2 倍。主动归位保留倍率，第二次死亡不能再还魂 | `AFTERLIFE CHECKS COMPLETE failures=0` |
| `-ratlab-hud-check` | [界面图廊](../extensions/Practice/HudGallery.cs)把对局里的提示逐个摆出来，加 `-ratlab-preview` 存成 `hud-g-*.png`，再加 `-ratlab-english` 拍英文。字写不下被截断时会报红。位置、按键行和血条是游戏自己画的，只有本人的状态帧由课程填。日志里的 `MEASURE` 行是原版各处文字的字号和颜色 | `HUD CHECKS COMPLETE failures=0`，另看图 |
| `-ratlab-traps-check` | [地夹](../extensions/Practice/TrapChecks.cs)核对鼠触发与杂物误触都只有一次原版警报，叹号下都写「鼠夹响了」，另查醒后方向自救、队友拆夹和包扎提示。[交接](../extensions/Practice/CareChecks.cs)分别试自己包扎一半交队友、队友治疗一半交本人。查再次眩晕保留进度、重练清理 | `TRAPS CHECKS COMPLETE failures=0` |
| `-ratlab-poison-check` | [下药专项](../extensions/Practice/PoisonChecks.cs)对照普通课程 3 秒和专项 0.8 秒。中断后重新计时，读满消耗一剂，重按和重复请求不再扣药。空瓶可放下。重练和退课后原有食物、瓶子与贴花应保持原状 | `POISON CHECKS COMPLETE failures=0` |

普通练习课不开笼内饥饿加速，只有还魂自检专门开启。单机借用无人陪练的遗体。联机另查另一玩家的幽灵和法阵机会是否保留。用[传输测试](../tests/RatLab.Tests/Transport/SessionTests.cs)对照操作 0 与 5，用[模拟送笼](../tests/RatLab.Smoke/CageHungerScenarios.cs)对照主动换身和死后复活。跨机时序、实体手柄和实际痛叫听感另验。

**法阵复核。** 更换鼠数、单开任务或单开职业，确认原版法阵开局余量均为 3，实际使用按原版扣次。复核天使与通灵师还魂不占法阵余量。旧配置即使保留 `ScaleRitualUses` 也不应绑定或显示。另查法阵换位和新局复位。

**联机对照。** 分别核对[包扎、拆夹与治疗请求](../tests/RatLab.Tests/Transport/CareSessionTests.cs)、[地夹与机器厨师事件](../tests/RatLab.Tests/Transport/TrapAndWardenSessionTests.cs)、[开笼判定上报](../tests/RatLab.Tests/Transport/CageCheckSessionTests.cs)。用[计时测试](../tests/RatLab.Tests/TimingWindowTests.cs)查预告边界。游戏中另试两鼠交接治疗，对照开笼、拆夹和治疗到 40% 前 350 毫秒内是否只有操作人听到一次提示。守望者轮换主客机，对照近身接手、折返直接抱鼠、机器未抓到鼠就折返和折返时萨满救人。换手期间记录双方进度与房主时刻，不用单机切角色代替跨端验证。

**快速下药与毒饵警报分开验。** [下药模拟](../tests/RatLab.Smoke/PoisonScenarios.cs)对照职业局、纯任务局、缺报和开关组合。联机时分别让房主和客机持瓶，交叉开关「快速下药」和「毒饵警报」。仅当房主勾选快速下药、开启职业对抗且全员上报同版 API 和 Advanced 时，两端才有[职业帧标志 32](protocol.md#快速下药)，读满 0.8 秒扣一剂，空瓶无下药提示。未启用时保持原版 3 秒和提示。缺报时还应确认本局没有职业和任务异化。另查补药、食物失效、物权变化与重复请求。报警只跟随毒饵警报开关。切回大厅更改预设，下一局重查。

[塔罗师自检](../extensions/Practice/README.md#赌徒和塔罗师自检)用 `-ratlab-tarot-check`。核对 `TAROT CHECKS COMPLETE failures=0` 和逐项日志。另加 `-ratlab-tarot-deck-only` 时，[专项](../extensions/Practice/TarotDeckChecks.cs)集中核对新增牌的效果。分开记录随机抽取和[练习指定牌](../extensions/Practice/CardsDrills.cs)，指定牌不用于估算概率。随机抽牌查无人可救的天使和落单恋人会补抽，指定无效牌则直接失败。另查首抽愚者和教皇从笼外救人。复活另一名玩家另验。

另开进程用 `-ratlab-bowls-check` 查[赌徒](../extensions/Practice/BowlRoundChecks.cs)，核对 `BOWLS CHECKS COMPLETE failures=0`。两项均去掉 `-ratlab-hub-check`。自检分别核对揭碗超时、揭错、揭对后逃脱和实际抓住。查回场后恢复控制、三只碗和小厨房已清理。准备超时另做联机复核。

[披物与挡抓](../extensions/Practice/README.md#傀儡师自检)用 `-ratlab-prop-check`，加查队友与鼠尸用 `-ratlab-puppet-check`。另跑 `-ratlab-bowl-decoy-check` 核对[碗下分身](../extensions/Practice/BowlDecoyChecks.cs)。三项分别运行，去掉 `-ratlab-hub-check`。单机可查视角和物件状态，客机上行和物权交接另做三端检查。

课内专项另开进程，每次只选一项。单机备纸、辅助定位和试验课不能证明联机入池、真人寻路或完整计分。锁定自检使用单独指定的时长。没有副屏时，无窗口自检加 `-batchmode --no-intro -noaudio -ratlab-silent`，实际显示与鼠标手感留待有副屏时验证。

**语言和画面。** [练习词表](../extensions/Practice/Text/)随插件构建，改词后须重新构建。在同一课内从简中切到英文再切回，核对菜单、按键、陪练名字、小地图与进度。再试手柄与改绑。加 `-ratlab-struggle-check -ratlab-preview` 对比 `hud-struggle-first.png` 与 `hud-struggle-second.png`，另跑 `-ratlab-tug-check` 查厨师侧移、镜头和放手复原。自动截图使用单独的 HDRP 渲染请求。核对右下挣扎提示、中下半条与满条、左下格斗家次数和书柜后剪影方向。离屏字体曾出现实心方块，需与实际画面对照。

**真人验证。** 按[对局计划](playtest.md)交换主客，全员使用同一份完整包，六个插件的版本都应与[本次构建](../Directory.Build.props)一致。先查[大厅](playtest.md#大厅只读与版本报告)的逐人版本、只读权限和重启后预设，再查[原版任务](playtest.md#原版任务内容)与[职业和任务回归](playtest.md#职业与任务回归)。另验随机电话的号码、便签和实际拨号，再验[牧羊人报点传送](protocol.md#报点传送)、放逐选人、枪手的瞄准线和圈、幽影显形、飞鼠俯冲、戒指与预订牌交付、六个手选项与随机大改。记录首次分歧、房主裁决、客机画面和返厅重开的表现。静音测试不能证明听感，同机回环不能证明跨机 Steam 联机。

### 用已生成的 ZIP 核对两个实际客户端

在 Windows 上从仓库根目录运行。切到与待验包对应的源码提交，给所有探针传入同一份完整包，旁边放同批可信 `SHA256SUMS.txt`。以开发线 `0.0.57` 为例，大厅频道为 `ratlab.lobby.4`，对局频道为 `ratlab.advanced.0.0.57`，地图频道为 `ratlab.rooms.7.0.0.57`。核对插件与探针目标版本，单独记录探针修订。按[本地打包](#本地打包)设置 `RATLAB_GAME_DIR` 和准备加载器即可，验收现有成品时保留原包，不重新打包。下面的命令按版本和时间生成新的副本路径。探针共用回环端口，逐项运行。

**预检。** `LocalPair` 和 `RoomsPair` 的 `prepare.ps1 -CheckPackage` 都以只读方式核对包名、摘要、六个插件路径与必要加载器文件，见[归档检查](../tests/RatLab.LocalPair/Release.ps1)。后续准备命令会编译探针并创建隔离副本，`-CheckOnly` 校验已建副本。这些操作都不启动游戏。

~~~powershell
. ./tests/RatLab.LocalPair/Release.ps1
$version = Get-RatLabVersion
$package = Join-Path './.artifacts/dist' (Get-RatLabReleaseName $version)
$batch = "./.artifacts/v$version-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
$pair = "$batch-pair"
$goals = "$batch-goals"
$maps = "$batch-maps"
$lobby = "$batch-lobby"
./tests/RatLab.LocalPair/prepare.ps1 -Package $package -CheckPackage
./tests/RatLab.LobbyPair/prepare.ps1 -Package $package -Destination $lobby -Maps
./tests/RatLab.LobbyPair/run.ps1 -Destination $lobby -Scenario All -CheckOnly
./tests/RatLab.LocalPair/prepare.ps1 -Package $package -Destination $pair
./tests/RatLab.LocalPair/run.ps1 -Destination $pair -CheckOnly
./tests/RatLab.GoalsPair/prepare.ps1 -Package $package -Destination $goals
./tests/RatLab.GoalsPair/run.ps1 -Destination $goals -Scenario Expanded -CheckOnly
./tests/RatLab.GoalsPair/run.ps1 -Destination $goals -Scenario Relight -CheckOnly
./tests/RatLab.GoalsPair/run.ps1 -Destination $goals -Scenario Kick -CheckOnly
./tests/RatLab.GoalsPair/run.ps1 -Destination $goals -Scenario Kitchen -CheckOnly
./tests/RatLab.RoomsPair/prepare.ps1 -Package $package -Destination $maps
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Terrain -CheckOnly
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario ReorderAll -CheckOnly
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario ReorderTasks -CheckOnly
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder12 -CheckOnly
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder13 -CheckOnly
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder14 -CheckOnly
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder15 -CheckOnly
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder16 -CheckOnly
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder17 -CheckOnly
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario ReorderNew -CheckOnly
foreach ($room in 18,20,21,22) {
    ./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario "Reorder$room" -CheckOnly
}
~~~

**实机运行。** 通过预检并确认没有其他游戏进程后再按需运行。保留已有窗口与用户进程。普通 `LocalPair` 去掉 `-CheckOnly` 就会启动两个隔离客户端。大厅、任务和地图入口须显式传入 `-Run`，部分场景会依次启动多轮。

~~~powershell
./tests/RatLab.LobbyPair/run.ps1 -Destination $lobby -Scenario All -Pictures -Run
./tests/RatLab.LocalPair/run.ps1 -Destination $pair
./tests/RatLab.GoalsPair/run.ps1 -Destination $goals -Scenario Expanded -Run
./tests/RatLab.GoalsPair/run.ps1 -Destination $goals -Scenario Relight -Run
./tests/RatLab.GoalsPair/run.ps1 -Destination $goals -Scenario Kick -Run
./tests/RatLab.GoalsPair/run.ps1 -Destination $goals -Scenario Kitchen -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Terrain -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario ReorderAll -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario ReorderTasks -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder12 -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder13 -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder14 -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder15 -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder16 -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Reorder17 -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario ReorderNew -Run
foreach ($room in 18,20,21,22) {
    ./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario "Reorder$room" -Run
}
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario Mix -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario ScreenMatrix -Run
./tests/RatLab.RoomsPair/run.ps1 -Destination $maps -Scenario MissingScreen -Run
~~~

**大厅快照对照。** 按 [LobbyPair 预设](../tests/RatLab.LobbyPair/README.md)和[检查器](../tests/RatLab.LobbyPair/Check-LobbyEvidence.ps1)核对。Advanced 绑定 127 个配置键，QoL 3 个，Rooms 5 个。开启鼠夹抹药时快照有 82 条数值行 `N`，关闭后隐藏毒发时间，剩 81 条。下表是脚本预期，三组客机均应零写入。

| 场景 | 房主 / 客机配置键 | 快照对数 | 房主写入次数 |
| --- | --- | ---: | ---: |
| `Both` 四插件 | 131 / 131 | 60 | 93 |
| `Missing` 客机缺 Advanced 和 QoL | 131 / 0 | 60 | 93 |
| `Maps` 六插件 | 136 / 136 | 206 | 236 |

`Maps` 多出 [146 步选图操作](../tests/RatLab.LobbyPair/MapOptions.cs)，仅任务、全关、仅职业、全开依次为 6、38、6、96 步。12 步只浏览或重选，134 步改动设置。一次同时改动 `Room` 和 `Mode` 时按此顺序各记一次，共 143 次地图写入。两项总开关全关时恢复「本局」默认，应同时打开两项并保留其他页预设。

**快照与版本回退分开验。** 先比较两端原始 UTF-8 快照、摘要和 32 KiB 下发余量，再按词表还原显示。`Both` 与 `Maps` 中满足[同版和双语条件](protocol.md#房规翻译标签)的 `D` 行可只带标签。检查任务异化页的扩展任务池、已选数与中英文说明，`B`、`F` 行仍须保留原文和开关值。`Missing` 客机缺少 Advanced 和 QoL，两模块的说明均须带房主原文。错版清单样本只验证分类和回退判据，实机混版开局另按[本局模式](#先辨认本局模式)验证。

| 入口 | 判定依据 |
| --- | --- |
| [大厅双端](../tests/RatLab.LobbyPair/README.md) | 准备时用 `-Maps`，`All` 包含核心插件同装、客机缺件与六件同装的地图组。查职业和任务独立、旧试验开关失效、任务池七项、破坏进度、房规中英文、客机只读及切换页签。恢复「老鼠」和「厨师」两页的默认后核对鼠职 11/11、流派 8/8，再查塔罗师与赌徒的四项参数。另查「改动」便签和三种恢复默认，「本局」页的开笼判定、毒饵警报和快速下药开关。核对「随机大改」与「手选地图」分开显示。按[地图复核](#地图复核)检查 6 个选项首尾循环、两页列表与选择记忆。客机仅见当前地图及说明，无页码、箭头或选图按钮。主客切换中英文后，标题和当前值要对应同一房型。核对重排时隐藏隔断、切回单间扩建时恢复开洞预设 |
| [职业双端](../tests/RatLab.LocalPair/README.md) | 只提取四个核心插件，查侦察员与隐行者换边、断开重连。按[首帧检查](../tests/RatLab.LocalPair/Observation.cs)核对首份 `State` 为 `Phase.Match`，决斗、放逐状态为空。[房主预设](../tests/RatLab.LocalPair/host.ini.example)只开 `Phone` 和 `CageCheck` 两个标志，`Features` 应为 24。比对两端电话目标和便签的十位数字。开笼部分只核对开关及协议。客机按 [`Numbers`](protocol.md#numbers) 中的房主参数运行，侦察员的回充等待为 6 秒，[客机预设](../tests/RatLab.LocalPair/one.ini.example)仍为 12 秒。格斗家、塔罗师和赌徒未启用，只核对各端预设。三局均不应出现抽牌或猜碗消息。对照角色归属、铃声触发、隐身阶段与冷却 |
| [任务双端](../tests/RatLab.GoalsPair/README.md) | 同样只提取四个核心插件。跑 `Expanded`，[测试配置](../tests/RatLab.GoalsPair/Fixture.ps1)中房主单开任务，旧八键全开，`GoalHeist`、`GoalPaper`、`GoalRelight`、`GoalFlour`、`GoalNapkins`、`RandomPhone` 和 `[Chef] TaskKick` 均关闭。纯任务局禁用开笼判定和快速下药，核对客机收到的[任务帧](protocol.md#taskframe)为 `Phase.Tasks`、`Features = 0`，再比对房主本地状态与客机还原结果。对照双炉、双厕、敲铃、推瓶和星数，单列实际抽中的任务。房主开启 `[Match] GoalLock`，两端大厅都应显示「任务锁定」已开启。按[开局鼠数](#核对生效值)核对前两次扣星的截止时间，一厨一鼠每次锁 27 秒。这组不覆盖偷窃任务，需另验戒指与预订牌的交付、丢失和归属 |
| [回头点灯](../tests/RatLab.GoalsPair/RelightRound.cs) | 单跑 `Relight`，`All` 只跑 `Expanded`。两局互换厨鼠。推瓶后核对 27 秒锁定。简单档空手吹灭长桌两支和另一桌一支，叼打火机逆序点回。核对仅吹够第三支时报警、三支都点回才扣一星、敲铃收尾与计分板。另验中等和困难档的 4 支、5 支以及真人寻路 |
| [破坏进度](../tests/RatLab.GoalsPair/Check-KickEvidence.ps1) | 单跑 `Kick`，六局轮换厨师。查水槽、啤酒、抽纸、服务铃和电脑的破坏量、次数及无效操作 |
| [割面粉袋与烧餐巾](../tests/RatLab.GoalsPair/Check-KitchenEvidence.ps1) | 单跑 `Kitchen`，普通和节日各一局，轮换鼠方。简单档割 3 袋、烧 4 团。查重复割袋不加分、桌烛和打火机点纸、返厅清理。与 `Kick` 一样不加 `-Pictures`。另按 [E12～E15](playtest.md#原版任务内容) 验证取纸、换房线索和其他难度 |
| [地图双端](../tests/RatLab.RoomsPair/README.md) | 默认从同一 ZIP 提取六个正式插件，缺件对照由探针另行准备。`Terrain` 检查六间扩建房的普通、节日主题与回原图。`Mix` 核对单开职业或任务、进短局与恢复。`AdvancedConflict` 核对双开预设与坏图回退。`MissingChallenge` 查地图回执不齐。`NativeBell` 查扩建时原位敲铃。`All` 不覆盖所有场景。`Interrupt`、`PlayerMaps`、`Matrix` 等需另选 |
| [重排双端](../tests/RatLab.RoomsPair/Reorder.cs) | `Reorder` 三局为后场互换两次、恢复原图。`ReorderAll` 四局依次为后场、节日前后场、前厅、恢复原图。职业和任务异化都关。两端核对 6 字节提议、主题、建图回执、原生出生和笼位、4 星、5 张任务卡与 2 张明牌。 [穿门](../tests/RatLab.RoomsPair/ReorderWalk.cs)从门边定位后送入移动轴。第二局自然抽题，其余局调整候选顺序，定位并操作原生电脑或服务铃，计一分后主动返厅。另验真人寻路、完整胜负、重排叠加职业及各扩展任务和跨机延迟 |
| [重排叠加任务](../tests/RatLab.RoomsPair/ReorderEvidence.ps1) | `ReorderTasks` 计划跑六局。前四局用 `Room = 7`，由探针控制抽签，依次得到网络房型 17～20。第五局选 `Room = 11`「随机大改」，应排除上一局所属的 7 号。两端都须匹配实际提议的房型 26、27、29、30 或 32。前五局开随机任务点和复活法阵，保留自然抽题。第六局恢复原图并关闭任务异化，查摆位与返厅清理。全程关闭职业、随机电话和扩展任务池。核对服务铃、接线盒、录像机、酒瓶、法阵、戒指盒和预订牌位置。机关操作和任务结算另验 |
| [四桌布局（归入 7 号池）](../tests/RatLab.RoomsPair/Reorder.cs) | `Reorder12` 首局指定 12 号布局（归入 7 号池）普通主题，`Reorder13` 首局指定 13 号布局节日主题。两组各跑两局，首局开随机任务点和法阵，第二局厨鼠互换并关闭地图与任务异化，检查原图复位。两端核对桌位、物品投放点支撑、Tab 轮廓与西侧管道、东侧 5 号法阵点的通路和任务摆位。另用真人按 Tab 读图、走完全程 |
| [三门配货间](../tests/RatLab.RoomsPair/Dispatch.cs) | `Reorder14` 依次全关、仅任务（节日）、仅职业、两者全开，第五局全关回原图。查房型 23、布局 11、三处门洞与双面门牌、货架和刷物点、地图网格、退场复原。真人按 Tab 和走门另验 |
| [环廊餐厅](../tests/RatLab.RoomsPair/EastLoop.cs) | `Reorder15` 首局普通主题全关，第二局节日只开任务异化，第三局全关回原图。核对房型 24、布局 12、厨师出生点、门牌和地图。前两局定向揭晓洗手间水槽，开关龙头，水位上升但未溢出，仍为四星零分。连续走跳和完整结算另验 |
| [开放厨房与失重厅](../tests/RatLab.RoomsPair/README.md) | `Reorder16`、`Reorder17` 各跑三局。首局普通主题关闭任务异化，第二局换客机厨师、改节日并开启任务异化，第三局关地图和任务异化回原图。失重厅前两局均指定揭晓灭烛。开放厨房用 7 号受控抽签核对房型 25，失重厅手选 17 号核对房型 26 |
| [四张新图换图](../tests/RatLab.RoomsPair/Combo.cs) | `ReorderNew` 同一双端依次手选 18、20、21 号，再用 7 号受控抽取打烊搬家，最后回原图。逐局比对房主提议、双方 `Built`、实际布局和原生任务。返厅检查上一图根节点、碰撞与小地图清理。第二局才开任务异化，不能据此认定四张图都覆盖了任务摆位 |
| [四张新图逐图复核](../tests/RatLab.RoomsPair/Reorder.cs) | `Reorder18`、`Reorder20`、`Reorder21`、`Reorder22` 分别跑三局，普通主题关闭任务异化、节日开启任务异化、恢复普通原图。`Reorder22` 通过 7 号定向抽取房型 31。逐图对照两端的厨师身份、出生点、法阵与酒瓶落点、星数和退场状态。真人另验走跳、视野、声音、读条和完整结算。 |
| [没画完的餐厅](../tests/RatLab.RoomsPair/SplitDiner.cs) | `Reorder23` 先在普通、节日主题各观察两次自然换边。两端对照时钟、白桌面支撑和侧穿吧台，第三局回原图核对碰撞与材质恢复。预警的响度和辨识度要另做有声试玩。见 [v59 双端记录](verification.md#首发前的内测交付)。 |
| [桌间隔断双端](../tests/RatLab.RoomsPair/Dining.cs) | `Screen` 四局依次测仅厨房侧洞、窗侧洞配分拣间、仅随机洞、全部关闭。`ScreenMatrix` 将第二局的房型换成 1～6 各跑一组，已含 `Screen` 的组合。`MissingScreen` 和 `MissingScreen6` 另测缺件回退。核对原生抽牌、两端种子、建图回执、鼠过洞、厨师胶囊阻挡和退场清理。厨师绕行、多人会车和职业叠加另验 |

**离线验证日志检查器。** 在已有临时目录中运行 `./tests/RatLab.RoomsPair/Test-ReorderEvidence.ps1 -Destination ./.artifacts`。核对 `ReorderTasks` 第五局是否拒绝连续抽中 7 号。前一局来自 7 号时，即使双端记录和任务摆位一致，也应拒绝房型 17～25、31。其他反例包括环廊餐厅缺门牌、四桌复原后仍有地图轮廓。开放厨房和失重厅的合成日志另用 [Test-OpenKitchenEvidence](../tests/RatLab.RoomsPair/Test-OpenKitchenEvidence.ps1) 和 [Test-GravityAnomalyEvidence](../tests/RatLab.RoomsPair/Test-GravityAnomalyEvidence.ps1) 检查。

合成日志和 `-CheckOnly` 均不启动游戏。上述场景是复测步骤，不能据此登记实机通过。实机执行 `-Run` 后另存当批主客日志和许可标记，用 [Check-RoomsEvidence.ps1](../tests/RatLab.RoomsPair/Check-RoomsEvidence.ps1) 复查，只记录实际抽中的布局。

**日志验收。** 保留每批代号、角色日志、清单及许可标记。任务探针的 `expanded.json` 中 `scope` 必须与[启动脚本](../tests/RatLab.LocalPair/run.ps1)写入的许可一致，代号以 `pair17_` 开头。只用与本批版本匹配的校验器核对记录，历史结果按当时版本保留。核对同一批主客记录和预期状态，不能只看进程退出码。用实际任务批次代号替换下面的占位符。第一条只读回放，第二条在临时日志副本上检查反例，均不启动游戏。`./tests/RatLab.LocalPair/Test-PairEvidence.ps1` 另用合成日志检查职业双端的错局、错人、长度不对和缺失记录。

~~~powershell
$token = '<该批次的 pair17_ 代号>'
./tests/RatLab.GoalsPair/Check-PairEvidence.ps1 -Destination $goals -Token $token
./tests/RatLab.GoalsPair/Test-GoalsEvidence.ps1 -Destination $goals -Token $token
~~~

### 三端检查

先准备单独的三端副本，预检后按需运行。`-Marks -Miss` 在同一批检查内鬼报点命中和报空。

~~~powershell
. ./tests/RatLab.LocalPair/Release.ps1
$version = Get-RatLabVersion
$package = Join-Path './.artifacts/dist' (Get-RatLabReleaseName $version)
$trio = "./.artifacts/v$version-$(Get-Date -Format 'yyyyMMdd-HHmmss')-trio"
./tests/RatLab.LocalTrio/prepare.ps1 -Package $package -Destination $trio
./tests/RatLab.LocalTrio/run.ps1 -Destination $trio -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Destination $trio -Marks -Miss -Run
~~~

[同机三端](../tests/RatLab.LocalTrio/README.md)默认用四个核心插件，观察操作者、被带走的队友和厨师。显式传 `-Run` 才启动。准备时加 `-Maps` 从完整包取 MapLoader，配合本地构建的 MapNotes 示例，核对只有房主能读到已揭晓的目标快照。要验六个正式插件一起建图，用[地图三端](../tests/RatLab.RoomsTrio/README.md)。两端、三端使用同一回环端口，依次运行。完整包不包含探针或示例插件。

**[枪手决斗三端](../tests/RatLab.LocalTrio/Duel.cs)**　在新目录准备和运行时都传 `-Scenario Duel`。房主和客机轮换枪手，第三人旁观。前两局命中，后两局分别打空、超时。对照目标鼠预警、闪光开关、命中留场和回场时的持枪与弹数。[日志检查器](../tests/RatLab.LocalTrio/Check-DuelEvidence.ps1)核对服务器截止时刻和各端实际观察时间。静音运行只能验证音效事件启动，听感与跨机延迟另验。

**[披物和碗分身三端](../tests/RatLab.LocalTrio/README.md#披物和碗分身)**　用同一份包另建三份副本。第一局房主当厨师，第二局换客机 one，鼠职按实际抽签记录。

~~~powershell
$props = "${trio}-props"
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Props -Package $package -Destination $props
./tests/RatLab.LocalTrio/run.ps1 -Scenario Props -Destination $props -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Props -Destination $props -Run
~~~

- [披物](../tests/RatLab.LocalTrio/Props.cs)时让队友站在奶酪旁。仅客机瞄准原物按 F 才上行一次[按键请求](protocol.md#press)。三端核对同一件奶酪、双向持有和物权。披物的鼠按 E 不能互动，厨师按 E 应拿到原物，鼠获得 2 秒加速。放下后核对碰撞和物权。
- [碗下分身](../tests/RatLab.LocalTrio/PropsBowls.cs)时用 E 躲进真碗，连按两次 F。检查一次 `Bowl` 事件、开阔处六只假碗和唯一占用的真碗。厨师揭碗后检查假碗消失，再放碗抓鼠。脚本预摆起点和视角，实际画面与跨机追逃另验。

**[塔罗师与赌徒三端](../tests/RatLab.LocalTrio/README.md#塔罗与猜碗)**　另建三份副本。第一局房主当赌徒，第二局改由客机 one 当赌徒，保留连接。

~~~powershell
$cards = "${trio}-cards"
./tests/RatLab.LocalTrio/prepare.ps1 -Scenario Cards -Package $package -Destination $cards
./tests/RatLab.LocalTrio/run.ps1 -Scenario Cards -Destination $cards -CheckOnly
./tests/RatLab.LocalTrio/run.ps1 -Scenario Cards -Destination $cards -Run
~~~

[翻牌](../tests/RatLab.LocalTrio/CardsTarot.cs)先核对受牌鼠和收件人。两只鼠应见结果，厨师不收牌。分开记录自然抽牌和探针指定随机状态的结果。抽到高塔时检查厨师只收到原版地点警报。赌徒局不覆盖牧羊人，另开牧羊人局核对内鬼看牌、受牌和死亡后以幽灵看牌。

**首死自救。** [CheckTarotLastDraw](../tests/RatLab.Smoke/SpiritVesselScenarios.cs) 模拟天使概率边界、首次死亡的幽灵身份、法阵先复活和百变鼠轮换。联机另核对同一玩家的操作 5、牌面、身体和法阵余量。首面是天使不代表复活，必须等结算。再次死亡或换人控制的幽灵没有机会。

**复活后漏显。** [模拟场景](../tests/RatLab.Smoke/CardScenarios.cs)的 `CheckAngelGuest` 和 `CheckAngelDelivery` 分别模拟客机和房主已控制新鼠、个人职业帧仍是幽灵的情况。客机还拒收过期、错人或换成其他牌的通知。实机需另录复活者的画面与身体号，核对当次天使及名字按原时限显示。[恋人数字](game-copy.md#同一张牌给谁看)还需至少三名鼠玩家对照，代抽者不能是配对的一员。

[猜碗](../tests/RatLab.LocalTrio/CardsBowls.cs)前两鼠各叼一件食物。核对入局鼠松口、旁观鼠留在餐厅且仍持物。逐端区分原版占用同步和[定向通知](protocol.md#赌徒猜碗)。只有入局鼠看到自己的碗号。另用键盘和手柄对照入场时已松开、按住后回中、再次主动移动。等松键时能转头和说话，揭碗计时照常。三端都记录完各自画面状态后，探针才读取鼠端答案来安排两种结果。

[实物操作](../tests/RatLab.LocalTrio/CardsPhysical.cs)让鼠按 D 带动真碗，另外两碗应静止。厨师首局揭错，第二局揭对，放下碗后在 2 秒内再按 E 抓鼠。查原身体回场、双向抓持、放手和物件回收。探针预摆起点、提供输入，原版语音、真人判断与跨机延迟按[试玩方案](playtest.md#塔罗师和赌徒)另验。

[挣扎和押送](../tests/RatLab.RushTrio/README.md)另开两组。默认由房主操作厨师，准备时加 `-GuestChef` 改用客机厨师。两组各用新目录。按[探针检查](../tests/RatLab.RushTrio/Exercise.cs)核对 `[fighter] escape`。房主用默认的 8 次，客机本地保留 6 次。格斗家同次被抱应在第 8 次有效输入、第 4 次发力后挣脱。枪手未启用，`[gunslinger] stun` 只核对房主预设 15、客机预设 30。另查普通鼠拉扯后仍被抱、冷却中普通挣扎、放手后旧拉扯停止。房主厨师还测送笼和救援时的追猎加耗。客机厨师另测换抱后延迟到达的旧消息。两组判据和回放命令见专项说明，不能代替跨电脑真人对照。

## 定位异常

### 先辨认本局模式

先在 **F8 → 地图 → 地图来源** 核对房主选择，再确认实际进入哪张图。原房重组挑战或自制地图接管目标后，本局暂停职业对抗和任务异化，不改变两项配置。

在 **F8 → 本局** 看 **职业对抗** 与 **任务异化** 的开关，细节在「老鼠」「厨师」「任务」三页。在 `BepInEx/config/ratlab.advanced.cfg` 的 `[Match]` 中，`Enabled` 管职业，`Tasks` 管任务。升级保留已存值。新装或缺项时相应总开关默认开启。「本页恢复默认」会把两项都打开，「本局」页的其他选项也一起还原。

只开职业、只开任务和两项同开都要核对全员自动上报的同版 API 与 Advanced。先用完整安装建立对照，再分别试缺少整份报告、缺少 Advanced、API 错版和 Advanced 错版。四种异常都应让职业与任务异化一并回退，房主可见首个问题。不能保留上局身份或任务参数。返厅补齐再开时预设仍在。另试仅缺 Config 或 QoL 的客机，核心 API 与 Advanced 报告齐全同版时，两项玩法仍可生效。

另查[锁定开局名单](api.md#锁定开局名单)，对照生效的职业局、纯任务局、单独改图和未改图的原版局。已批准但仍在加载的玩家应能入场，名单锁只拦截新连接。确认房主仍获批准，返厅后新玩家可加入。

### 核对生效值

**先看房主预设。** 打开 **F8 → 老鼠** 或 **F8 → 厨师**，点职业名看当前值，再对照[技能参数的默认值、范围与单位](design.md#技能参数)。名单上的开关只决定能否参加抽签。职业局开局后按房主下发的 [`Numbers`](protocol.md#numbers) 核对本局生效值，客机自己的预设应保持不变。

**再看配置文件。** 在 `BepInEx/config/ratlab.advanced.cfg` 中，`[Skills]` 只保存[厨师基础冷却](../src/RatLab.Advanced/Rules/Tuning.cs) `ChefCd` 和搬笼冷却 `CageCd`。自带职业按[职业名分节](../src/RatLab.API/Role.cs)，抽签开关用 `Enabled`，数值按各职业登记的键保存。例如[循声者](../src/RatLab.Advanced/Chefs/EchoChef.cs)的监听时长保存在 `[listen] scan`，配置值 25 在界面上显示为 2.5 秒。

**升级时核对节名和键名。** 同一节里已有的有效值继续使用，缺项用默认值。旧版 `[Skills]` 中的职业专属参数和旧版 `[Rats]`、`[Chef]` 中的职业开关不会自动迁到新节。只在旧键里调过的值，房主要在对应职业页重新设置。要还原某个职业的参数，在该职业的详情里点「恢复默认」。

**开局计时。** 以[房主开局时](../src/RatLab.Advanced/Plugin.cs)实际由玩家控制的鼠数 N 计算，包含普通鼠，不计厨师。死亡、复活和掉线不重算。大厅显示房主保存的基准值，局内看实际剩余时间。各人数的预期时长见 [T44 对照表](playtest.md#按开局鼠数核对计时)。

- **基础冷却**　在「厨师 → 厨师通用 → 基础冷却」核对 `[Skills]` 的 `ChefCd`（默认 30 秒）。7～13 鼠按 `基础 × (1 − (鼠数 − 7) × 2 / 45)` 缩放并四舍五入到整秒，两侧沿用端点（默认 7、10、13 鼠对应 30、26、22 秒）。[抱鼠加速](../src/RatLab.Advanced/Rules/ChefCooldown.cs)只提高抱鼠时走路和蹲走的加速度。开局 3 鼠及以下不加，6、8、12 鼠分别加 15%、25%、35%。中间按人数线性插值，四舍五入到整个百分点，12 鼠以上仍加 35%。空手或持物不受影响。
- **任务锁定**　「任务」下的 `[Match] GoalLock` 默认开。7 鼠基准固定 30 秒，纯任务局和双开局都按 `30 × (53 + N) / 60` 计算，整段四舍五入，半秒向上，限 1～60 秒。关闭任务异化或锁定时不暂停。核对[房主截止时间](../src/RatLab.Advanced/Rules/GoalLockRules.cs)，不要按客机收到通知的时刻再加一遍时长。

**核对开关。** 在「老鼠」和「厨师」两页分别点「全开」，确认 11 个鼠职和 8 个流派都已勾选，包括 `[tarot] Enabled` 和 `[gambler] Enabled`。核对职业参数没有随开关改变。新装时 `[Match]` 的 `Traps`、`PoisonTraps`、`CageCheck`、`PoisonAlarm` 和 `FastPoison` 默认开启。

`[Match] ExpandedGoals` 随任务总开关，任务池及 `GoalOvens`、`GoalToilets`、`GoalHeist`、`GoalPaper`、`GoalRelight`、`GoalFlour`、`GoalNapkins` 默认开。在 **F8 → 任务 → 扩展任务池**，检查这七行开关。`GoalDoors`、`GoalCandles`、`GoalPour`、`GoalSinks`、`Puzzles`、`ShuffleCables`、`BottleWeight`、`SafeSum` 即使在旧配置中为真也不生效，无需删除或改写。

| 现象 | 先看什么 | 下一步 |
| --- | --- | --- |
| 没有 RAT LAB 面板 | `winhttp.dll` 是否与游戏同层，`BepInEx/LogOutput.log` 是否加载 API 和 Config | 核对六个插件是否各有一份并来自同一批完整包。标题页还需有提供设置的功能模块。记录最早的加载失败信息 |
| 大厅里便签没反应 | 核对是否已进入大厅等待画面、是否在加载或转场、准星下是否有其他使用提示 | 用第一人称靠近并对准“模组设置”便签，按提示的使用键。房主和客机都可用 F8。房主编辑，客机只读。普通暂停页不会自动打开房规 |
| 客机一直在等设置 | 核对主客两端 API 的[大厅频道](../src/RatLab.API/LobbySync.cs)是否一致，房主能否看到该成员的报告 | 查看[大厅消息](protocol.md#大厅消息)。首次未收到会自动重试。“房主没有开启其他房规”表示已收到页面，只是当前无其他选项 |
| 页脚提示版本差异 | 页脚写着第一处差异。打开 **F8 → 玩家**，点有警示的人，看他每个插件的版本 | 同一人可能同时缺少模块又有另一项错版。未检测到报告不能推断安装情况。单独核对 API 与 Advanced，任一缺报、缺件或错版，本局职业和任务异化一起回退 |
| 客机设置名和按钮语言不同 | 核对对应模块的版本、词表和[翻译标签](protocol.md#房规翻译标签) | 同版且词条可核对时，标题和说明跟随客机语言。有原文但无法翻译时保留房主原文。无正文的 `D` 行若不能还原，核对版本和词条，这份快照不能继续展示。开关状态、导航和模块对比始终跟随客机。切换语言不会改房主数值或本机预设 |
| 两个面板、重复动作 | `plugins` 下是否还有旧单文件 `RatLab.dll`、旧人数插件 `RatLab.Multiplayer.dll` 或重复副本 | 退出后将旧版和重复插件移到游戏目录外，保留同代模块各一份 |
| 预订牌争抢或传送后卡住 | 记录谁先拾取、谁放下、是否换位，保存两端日志 | [预订牌检查](../src/RatLab.QoL/ReservedSignGuard.cs)限制重复拾取与错误放下。持有关系尚未同步时跳过本次对齐。现场卡死仍待复现 |
| 启动或转场黑屏 | 记下卡在哪一步、是否仍有声音，重启前保留 `BepInEx/LogOutput.log` 和 `Player.log` | 在已退出的隔离副本中移出六个 Rat Lab 插件，用原有加载器复测。对照同一场景的首条异常和模块版本，原因待查 |
| 房间人数显示不一致 | 分别记录 Steam 成员数与实际连接数 | 让好友从游戏内列表加入，单独复现直接邀请 |
| 同一人连续当厨师 | 查原版随机选人或点名设置 | 由原版选人，不根据上局结果调整 |
| 看不到职业 | 先查是否进入两项目标的挑战，再核对普通对抗模式、房主的“职业对抗”开关与本机 API、Advanced 版本 | 短局不分职业。餐厅启用职业时，客机要在[对局频道](../src/RatLab.Advanced/Network/Session.cs)收齐首份 `State` 和 [`Numbers`](protocol.md#numbers) 才进局，缺一样就一直没有职业。收到的若是 `Tasks`，本局只有任务，不显示职业教学或技能。版本核对失败时两种会话都不会建立 |
| 大厅没显示鼠职或厨师流派 | 等确定厨师后查看本局身份 | 启用职业的餐厅局开局自动分配鼠职，厨师最多 8 秒内从至多三个候选中选一个，超时保留第一项。选定后职业说明显示 11 秒。想练指定角色，进[独立练习房](../extensions/Practice/README.md)按 H 打开「厨师技能」或「老鼠职业」，再选要练的角色 |
| 抽到普通鼠或厨师没有主技能 | 核对开局鼠数、“全员职业”和各职业开关，见[分配规则](design.md#怎么分队) | 「全员职业」默认开，给每只鼠分配职业，但只允许启用的侦察员、欺诈师和飞鼠重复；关闭时按开局鼠数 40% 自动决定技能鼠人数（至少 1 只）。流派全关时无主技能。单鼠局排除魔术师和傀儡师，不足 3 只鼠排除牧羊人。缺报时整局回退。枪手、放逐者、守望者、塔罗师和赌徒另要求真人单厨且至少一只鼠 |
| 枪手没出现在候选中 | 先核对全员上报同版 API 和 Advanced、餐厅真人单厨对抗和 `[gunslinger] Enabled`，缺项时默认勾选 | 开局最多三个候选。排查时单开枪手。选定后只尝试发放一次餐厅现有的枪，先看枪是否已被拿走、厨师手里是否有物，见[配枪与奖励](../src/RatLab.Advanced/DuelSupply.cs) |
| 枪手空手按 Shift 没拿到枪 | 先核对技能条显示召回、双手空闲、没有读条、已结束短晕和决斗。场上应有唯一一把已生成且无人持有的原枪 | 若提示枪在别人手里，等对方放下再试。提示不拦截请求，核对房主的[拾取确认](../src/RatLab.Advanced/DuelSupply.cs)和本人帧的 `GunRecallUntil`。成功后按 `[gunslinger] recall-cooldown` 计时，默认 90 秒。换局清零。枪的编号和弹数应保持不变 |
| 准星对着鼠却没有圈，或圈套在旁边的鼠身上 | 瞄准的范围有[宽度](design.md#枪手和放逐者怎么选人)，准星正中没有鼠时会选旁边的 | 预览会隐去难以看清的幽影和披着物品的傀儡师身上的圈。再看正中是否有不合格的鼠、鼠身是否被遮挡，核对[瞄准判定](../src/RatLab.Advanced/DuelAim.cs)的 `Select` |
| 按 Shift 未进入决斗 | 确认已选枪手、本人手持餐厅枪、技能就绪。空枪也能用。圈收紧时再按没有反应。没瞄到会冒一小团烟，提示「没瞄到鼠，可再试」 | 没有线和圈时先查[准星与视点](../src/RatLab.Advanced/DuelAim.cs)。圈收紧了却没进场，就查房主的 `Resolve` 和[进入条件](../src/RatLab.Advanced/DuelGuard.cs)。鼠挪得太远、被挡住，或圈收完之前被抱走、钻进管道、枪脱手，都会取消。客机发出[按键请求](protocol.md#press)后由房主复核。拒绝和取消都不消耗技能 |
| 决斗中途结束或回场异常 | 比对两端[决斗状态](protocol.md#枪手决斗)、双方身体编号、枪的持有者和服务器截止时间 | `Hit` 当场奖励两发普通子弹，剩余决斗冷却减半，0.3 秒后才回场。打空或超时回场时掉落原枪，核对枪编号与实弹数保持不变。厨师眩晕秒数为 `[gunslinger] stun` 的配置值除以 10，默认 1.5 秒。胜负未定时失去控制权或持枪条件，检查取消分支。胜利和取消的结果提示保留 1.25 秒。见[回场和清理](../src/RatLab.Advanced/DuelView.cs) |
| 按冲刺键没有放逐 | 核对同版报告、流派、冷却与空手状态。准星靠近无遮挡、能自由行动的真人鼠 | 检查[房主复核](../src/RatLab.Advanced/ExileGuard.cs)与[回场结算](../src/RatLab.Advanced/Exile.cs)。厨师留在餐厅。逐端记录目标、挑战类型、失误、超时、回场位置和饱食度 |
| 唯一一只技能鼠没有抽到游侠 | 区分开局只有一只鼠和多人只有一个名额 | 关闭“全员职业”按名额分配时，单鼠有名额就优先抽启用的游侠，排除魔术师和傀儡师。多鼠单名额时从所有启用职业中等概率抽取。开启“全员职业”且人数少于可选职业数时，也按可选职业等概率抽取。中途减员不换职 |
| 被抱时按 F 没反应 | 检查职业对抗已开，真人厨师抱着本人控制的清醒活鼠。右下显示“换位”时优先试换位 | 看原版嘲讽绑定。第一键显示半条，第二个有效键才施力，距上次施力至少 0.2 秒。已有交互时不覆盖原版读条 |
| 厨师押送时方向突变 | 观察是否正抱着会挣扎的活鼠，分别试前进与横向修正 | 查 `Tug` 是否只发给正在抱鼠的厨师。消息里的鼠要与手中一致，过期、重复或已经放手的不再生效。拉扯不改垂直视角，仍可操作送笼 |
| 机器厨师没报警 | 确认目标在前方 10 米内，同一只鼠连续可见满 0.6 秒，每次检查至少两处身体可见点无遮挡 | 看见就追，实际抓到才报警。核对距离、手部遮挡、禁抓和目标状态。红眼时机器已停止并扣住鼠，真人可空手走近按 E 接手，或按冲刺键折返接手 |
| 折返后没有抱住鼠 | 先查守望者是否空手、折返落点是否安全，再查落地时机器是否仍扣着原鼠 | [折返成功](../src/RatLab.Advanced/Recall.cs)且仍扣着鼠时自动接手，不需再按 E。房主核对[原版双向持有](../src/RatLab.Advanced/Sentry.Hold.cs)。机器到期不会续时。读条中拿物、落点受阻或萨满救出这只鼠会取消折返 |
| 追猎看见脚印却没加速 | 核对追猎还在持续，厨师空手，脚印在视野内且地面连通 | 顺着爪尖跑，再反向对照。检查本机循迹提示和房主档位。抱鼠加速独立，不能拿抱鼠速度推断循迹 |
| 分析脚印没有报点 | 追猎期间空手，靠近可见脚印，出现“分析脚印”后点按原版交互键（默认 E）。有其他原版交互时先移开准星。未命中可重试，命中后这轮不能换人 | 只在厨师本机取留印者当时的位置，3 秒和 6 秒后再报点。每次最多显示 1.5 秒。临时躲藏会跳过该次，追猎结束也停止报点。见[分析条件](protocol.md#frame) |
| 追猎加成与预期不同 | 先按开局鼠数算基础冷却 C。[起手已关至少两只](protocol.md#追猎加成)时，减免为 `min(C × 25%, max(0, C − 追猎时长 − 4 秒))`。只在起手计算一次，减免不再取整 | 追猎 20 秒，8 鼠基础 29 秒，预览少 5 秒，起手后实际 24 秒。12 鼠基础 23 秒，不减也不延长。三只起静音，降至两只时恢复声音。笼外鼠冲刺加耗与伤势相加，默认两只笼鼠时健康鼠多耗 30%，受伤鼠多耗 45%，免耗时不追加 |
| 受伤后看不到包扎 | 确认开启「鼠夹与受伤」。先脱夹、醒来、放下物品并停稳，结束其他交互 | 右下动作行已满时原版优先。检查 `Interact_Use_2` 绑定，松开再按。队友救醒或拆夹后也须松开再按，才能接着治疗 |
| 醒来仍然受伤 | 自然醒、叫醒、拆夹都保留伤势。走路不会治伤 | 空手站稳按住 Q 包扎 8 秒，或由空手队友按住 E 治疗 4 秒。进度随伤鼠保留。`TrapMeters = 12` 是状态值，已治比例看[伤势事件](protocol.md#鼠夹与其他事件) |
| 醒后无法挣脱 | 查房主是否确认原夹命中和实际眩晕。只有中夹的清醒鼠收到方向提示 | 先松开全部方向或回中，再按当前提示。按错可重试。等满 30 秒、答对四次或请队友按住 E 拆夹 4 秒。联机核对本人、题号、截止时间及清题事件 |
| 追猎前就有静音或加耗 | 界面读取最近一次追猎者职业帧的 `HuntTier` | 未发动时不应有静音、铃声或加耗。发动时房主重新核对关押数，追猎中进出笼会改变加成，冷却减免只看起手 |
| 拆夹失手后还要判一次 | 拆夹和治疗分别核对，各自最多一次。普通叫醒没有判定 | 确认两段进度各到 40%，失手只让伤鼠痛叫。拆夹不贡献治疗进度，松开再按才开始治疗 |
| 受伤后没听到痛叫 | 确认受伤鼠已清醒，在笼外落地并连续走动 0.4 秒，距上一声至少 2 秒 | 停步后不再触发。对照 `moveTimer` 和原版 `FallDamageSound`，再查声源距离、遮挡和静音设置。静音练习只验证触发，不能判断听感 |
| 地夹报警只有叹号 | 核对「鼠夹与受伤」、本机真人厨师、有效个人帧和当前游戏画面 | 查原版报警是否带 `ratlab-trap-` 前缀，`AlertMessageElement.Start` 登记前应已清空临时编号。分别试鼠触发、杂物误触和连续两次报警。两类触发都显示相同来源，每次只响一次。橙圈另查 `Trap` 事件 |
| 空瓶仍提示下药 | 在「本局」核对「快速下药」、同版报告和本局 `Features` 是否含 32，再查 `UsesLeftVar` | 快速下药默认开启，生效时应同时撤下食物候选和空瓶兜底提示。放下仍走原版交互。「毒饵警报」只管鼠拿取毒饵时的报警 |
| 厨师无法复位 | 确认原夹已触发且没人拿着，夹口没有鼠或能触发鼠夹的散落物。能补饱食的食物不影响复位 | 空手或抱鼠时近距离瞄准原夹，按放置键。隐身时先完全显形。核对原夹归属、视线和放置提示 |
| 电脑输入后没换题 | 第一次数字键只唤醒。按键盘上的回车键提交 | 核对任务锁定、实际题面、`PuzzleTextVar` 和 `Result`。本批沿用原版加法，旧 `Puzzles` 键不生效 |
| 关了扩建仍有隔断 | 核对「地图来源 → 餐厅」下的「餐厅布局」和「桌间隔断」 | `Mode = 0` 只表示不加房间和重排。要保留原路，把「桌间隔断」也调回「不加隔断」。重排时自动停用隔断且原值保留。若一端没有隔断，比较房型、种子的次低位和双方建图回执 |
| 选了重排却回到旧餐厅 | 核对手选 `Room` 17、7、18、20、21、23 或随机 `Room = 11`、双方插件来源、主题、加载完成名单和 `Ready` | 核对两端实际收到的房型 17～27、29～32。开放厨房和打烊搬家属于 7 号，分别发 25、31。确认前缺回执则用原图，发出 `Start` 后建图失败则查整房返厅与双方 `Built`，见[确认与回退](protocol.md#确认与回退) |
| 开笼没有提示或没报警 | 确认职业局全员同版、房主开启 `[Match] CageCheck`，本局 `Features` 含 16。核对实际开锁时长，快速救援可能让判定来不及出现 | 从 40% 进度起计时。命中和跳过都不报警。失误查[结果上报](protocol.md#开笼时机判定)及原版笼位警报，进度不应减少。推瓶仅在练习房有判定 |
| 随机电话没变或便签错号 | 核对房主开启「任务异化」与 `[Match] RandomPhone`，开局时全员上报同版 API 和 Advanced | 对照[随机电话号码](protocol.md#随机电话号码)看首帧的 `Phone` 标记、局次、两端十位号码及便签。房主应用失败会保留原号。客机先收到首帧时等电话生成再核对。不同局可以抽到相同号码 |
| 任务看得见却做不了 | 核对「F8 → 任务 → 任务锁定」、开局鼠数和上一项扣星时刻。7 鼠基准固定为 30 秒，1、7、15 鼠分别锁 27、30、34 秒 | 新揭晓的任务和原有任务一起暂停，期满恢复。检查开始通知、左上角倒计时和瞄准目标后对应交互行的剩余秒数。若救援或复活法阵也被挡，记录任务组合、锁定截止时间和两端动作 |
| 牧羊人无法策反或换人 | 抱住清醒活鼠按冲刺键，不能对现任内鬼重复策反。确认另有可自由行动的笼外鼠，能归队的原内鬼也算 | 现任内鬼可以还活着。查[换人条件](protocol.md#重新策反)，确认策反成功后仍抱着原鼠，出现放手提示后按使用键（默认 E）放下。断线、身体暂缺和离体都不能当作死亡 |
| 换人后技能或冷却不对 | 先在报点冷却中换人，先手动放下新内鬼，再核对报点仍需等剩余时间，旧报点不能传送。前内鬼恢复原职业和剩余冷却 | 再试内鬼死亡。厨师应收到提示，报点冷却立即清零。没有换人就先复活，仍是内鬼。若先换人，复活后恢复原职业 |
| 内鬼被关后掉饱食度 | 内鬼照常挨饿，能被送笼和饿死。核对本局笼内饥饿设置与本人帧的 `CageMultiplier` | 开启加速时，实际送笼后按 2、4、6 倍增加自然消耗。主动入笼或换位不升档。[胜负判定](../src/RatLab.Advanced/MoleResult.cs)仍按厨师一方处理内鬼 |
| 牧羊人无法传送 | 报点至少命中一只自由鼠后，默认 3 秒内按主技能键（左 Shift 或 RT）。空手或正常持物都能传送，抱鼠只尝试策反，读条时不能传送。核对本人帧的 `BoostUntil`、厨师和内鬼的原身体及控制权 | [房主](../src/RatLab.Advanced/ShepherdJump.cs)按厨师当前位置从近到远检查原报点，选第一个有[安全落点](../src/RatLab.Advanced/ShepherdLanding.cs)的点。落地后核对厨师朝向及原物是否仍贴合握点。内鬼和叼着的物品不受影响。全部受阻可在原截止前重试，成功一次后机会结束 |
| 内鬼吃完后报点冷却没变 | 确认报点还在冷却、确实吃完且同一份未结算过。吃前已满腹也算 | 核对房主的进食回调、食物编号和内鬼本人的 `Wait`。减多少见[偷吃](design.md#牧羊人和内鬼)。`Cooldown` 仍是开局档位，不能预存 |
| 内鬼报点后厨师没收到标记 | 核对内鬼能自由行动，厨师仍在场，目标在镜头内且无遮挡 | 报空只提示内鬼，不进冷却。对准正前方的自由鼠即可重试，对照 [MoleView](protocol.md#moleview)、报点时刻和厨师端的 `Echo`。固定标记持续时间取 3 秒、传送时限与听声标记时长的最大值。标记仍在时，传送机会可能已结束 |
| 无法伪装 | 确认空手、清醒、没有读条、饱食度高于发动消耗且冷却结束 | 对准双方都能拿的空闲物品，等「披上物品」再按 F。选鼠替身时移开准星，等「伪装」再按。内鬼和昏迷队友也可入选。活队友可叼物，成功时原地放下。鼠尸须空手 |
| 披物后不能吃、投掷或开笼 | 披物时普通互动暂停，仍能移动、转镜头、说话和看任务书 | 用 F 放下，再用 E 正常拾取。若仍不能用，查[原物持有与物权](../src/RatLab.Advanced/PropPickup.cs)、配对帧和穿脱当帧的交互限制 |
| 碗下没有六只假碗 | 确认欺诈师空手站稳，用 E 进入真碗，看到「放出假碗」再按 F | 共用普通分身的冷却。受阻路线单独消失。查真碗编号、占用者、物权和[事件 23](protocol.md#碗下分身)。离碗、被揭碗或到期都会收回整组 |
| 解除伪装后无法立即重用 | 冷却从成功伪装开始，默认 20 秒 | 伪装 5 秒后按 F 解除，还须等约 15 秒。满 20 秒仍能继续维持伪装。重复按键不重置计时 |
| 脱身后没加速 | 核对房主已确认厨师抓走鼠替身、拿到所披原物或揭开藏着傀儡师的普通碗。自己脱下或出碗不触发 | 对照本人身体编号、`BoostUntil` 和「成功脱身，快跑！」提示。2 秒内自由行动时[水平推力](../src/RatLab.Advanced/Movement.cs)提高 35%。揭碗后鼠替身仍在，再抓走替身应重新计时。迟到的帧不延长加速 |
| 队友暂时不能操作 | 被模仿的活队友只能跟随镜头观战和说话。确认是否已解除伪装 | 若解除后仍无法控制，记录双方当前身体、抓持、换招和断线时点，对照 [Frame 两个身体编号](protocol.md#frame) |
| 扩展任务没有出现 | 核对任务异化、扩展任务池和[七个候选项](design.md#扩展任务池)的开关，再查开局前全员的 API 与 Advanced 报告 | 版本未通过时不启用职业或任务异化。扩展任务只替换非受保护槽位，录像带、安眠药和保险箱保留原位。再查本局实物和任务冲突，例如回头点灯不能与烧餐巾或原版吹烛并存。七项全开也可能一项没抽到 |
| 有纸架但取不到纸，或拿到纸却没计数 | 核对房主的 `Tasks`、`ExpandedGoals`、`GoalPaper` 和本局任务锁。再看右下角是「抽纸」还是带次数的提示 | 三项开启时，没抽中这张牌也可取纸。只有任务揭晓后才计数和报点。纸架额外掉出的纸团同时最多 4 团，拿走仍占名额。出口堵住时找洗手间里的空位。满额仍可计数，飘纸效果不能捡。见[抽纸规则](design.md#去洗手间抽纸) |
| 任务地点与记忆中的房间不同 | 按 Tab 看已揭晓的任务，再看本局地图。工具起点不会追踪持有人 | 三门配货间的厨房货架和面粉袋一起搬。环廊餐厅的纸架在洗杯后廊，开放厨房和打烊搬家在南巷。两端分别核对实物、任务书和短清单，换回原图再查一次 |
| 戒指与预订牌送回却没计分 | 核对任务已揭晓、已解锁，两件物品需同时在窝内 | 对照[入窝检查](../src/RatLab.Advanced/ServiceHeist.cs)、两端的 0/2、1/2、2/2 和最后送达者。分两趟可以完成。房主同帧看到两件到达时按预订牌归属 |
| 向两个马桶投纸后进度没变 | 任务已揭晓且未锁定，纸团须由鼠放手落进未满的一侧 | 两厕各 4 团，共 8 团。检查原版任务冲突、马桶与纸团供给，房主只补剩余交付量与全场存量之间的差额，累计补发不设上限。手持纸仍算存量 |
| 储藏室找不到微波炉 | 1、3、4、6 号扩建开启随机任务点且允许设备换位时，储藏室真机有一半机会搬到扩建房的箱堆上。厨房那台不动 | 对照两端的[炉位标志](protocol.md#餐厅摆位与微波炉)和实物。核对任务提示与警报指向实际房间，返厅后检查复位 |
| 两台微波炉同时运转后进度不动 | 核对双炉任务已揭晓、未锁定，两台真机都关门并同时运转 | 看 1/2 提示还缺哪台。若揭晓时两台已经运转，先停一台再重启 |
| 进阶动作有按键无效果 | 先看开局锁定的开关，再检查体力、手上物品、是否在笼内、该技能的个人冷却和角色所有权 | 搬笼有独立开关。记录主客身份、时序和最近一次复活。区分“未触发”和“触发后未同步” |
| 侦察或离体收回后不能再开 | 核对[剩余储备和等待时间](../src/RatLab.Advanced/Rules/Reservoir.cs)。侦察收回后剩至少 1.5 秒，或离体归位、借尸后剩至少 4 秒，`Wait` 就应为 0，可立即再开 | 离体每次至少扣 3 秒。默认归位或借尸后立即开始回充，每 3 秒补 1 秒。侦察收回等 6 秒，每 6 秒补 1 秒。两项等待均可设为 0～60 秒。在 **F8 → 老鼠** 点名字修改 |
| 通灵师不能归位 | 主动离体未到期，原身存活、未被抱。距原身不超过 0.75 米且无遮挡 | 靠近原身按 F。超时不会自动传回。初次死亡时须等房主确认原身死亡才有还魂提示 |
| 死后不能还魂 | 核对第一次真正死亡时是否为通灵师、是否先由法阵或天使复活，当前是否仍控制当次幽灵 | 看本人[职业帧和操作值](protocol.md#通灵师归位与还魂)。靠近 0.75 米内另一只鼠的遗体，避开被抱、被套身、容器、管道和危险区的目标。失败可重试 |
| 复活后送笼倍率不符 | 分清死后复活、普通叫醒和生前换身 | 法阵复活、天使复活或还魂后，再送笼从 2 倍开始。叫醒和生前换身保留次数。离笼时只恢复原速，核对下一次实际送笼，不能只看离笼时的 0 |
| 百变鼠没有新技能 | 检查职业开关、开局已分配的限量职业和当前离体状态 | 无合格技能时保持空档。正常轮换从第二次起有空档，离体期间延后，轮换不会清空个人冷却 |
| 飞鼠无法连续蹬墙 | 确认体力至少有 25%，按方向贴墙自动爬升，再按一次跳跃 | 蹬开后须先离开墙面。持续按住滑翔不会自动反复蹬墙 |
| 格斗家被抱后无法挣脱 | 看左下累计次数，检查本人冷却和本次厨师的 10 秒免疫。免疫或冷却期间仍可普通拉扯 | 默认同次被抱累计 8 次有效按键、4 次拉扯。两次发力至少间隔 0.2 秒，过早的第二键不计，保留首键。按房主的 `[fighter] escape` 核对门槛。放手重抓、换位或换招清零。跨过就绪时刻的半组只作普通拉扯。挣脱与爆发分别计时，冷却都取 `[fighter] cooldown`，默认 45 秒。成功后厨师眩晕时长由 `[fighter] stun` 决定，默认 1 秒，不附送冲刺免耗 |
| 魔术师换位无效 | 饱食度是否达到设定值（默认 15%）、本人是否还在冷却、双方是否同笼、持有者和物品归属是否一致 | 被抱或叼物都能换位，成功时双方各自在原地放物。在练习房按 H 选「老鼠职业 → 魔术师」，再按 G 对照笼里和厨师手中两种起点。默认只扣发起者 15 个百分点饱食度，个人冷却 20 秒 |
| 落雷后厨师又抱着鼠 | 核对施法瞬间是否脱手，对照萨满与厨师的提示 | 萨满在笼外落雷，全图只震落一次。真人厨师松手后默认眩晕 1 秒，结束后才能重抓或重捡。空手时厨师不晕，萨满仍进入默认 90 秒的个人冷却 |
| 侦察时只看到一个任务标记 | 核对任务是否已揭晓、尚未完成，以及目标与本人的高度差 | 每帧按三维距离只标最近一项，其他任务不标记。任务筛选不影响厨师轮廓。侦察期间，隐行者在过渡及隐身时也显示轮廓 |
| 警觉亮边与厨师视角不符 | 对照同一时刻的两端画面，分别试正对、背对、隔墙和完全隐身。记录镜头方向、画幅和延迟 | [联机判定](../src/RatLab.Advanced/Network/ScoutSight.cs)取真人厨师的最终镜头。确认厨师也装了同版，鼠身至少两处在画内并且无遮挡。消息超过 0.35 秒失效，练习房仍按陪练眼位估算。亮边提示厨师所在方向，不表示距离。主动侦察仍可看穿隐身 |
| 飞鼠落地仍摔晕 | 核对本次下落是否实际进入过滑翔 | 持物、没按跳跃或没能滑翔时沿用原版摔晕判定。只有实际滑翔时重置下落计距。松键或耗尽后从最后滑翔高度算起，剩余落差过高仍会摔晕 |
| 隐身时移动速度与预期不符 | 站立行走、蹲走分开对照。默认渐隐和渐显各 1.5 秒，分别响两声、三声定位铃。渐隐保持原加速度，完全隐身为 130%，渐显最低 35%，完全显形后首秒加成峰值 +50% | 按[隐行者的阶段与加速](protocol.md#隐行者的阶段与加速)核对房主参数、`CloakActor`、`CloakAt` 和服务器阶段。倍率作用于原生加速度，不能直接按单帧位移推算 |
| 隐身时交互无反应 | 两声渐隐，三声显形。未恢复实体时不能抓鼠、捡物或操作机关 | 完全隐身时按 Shift、RT 或使用键触发显形。显形后再按一次交互。冷却从完全显形起算，默认 8 秒，核对 `[cloak] cooldown` |
| 空笼没有搬动 | 职业局默认可搬，升级保留已有开关。看左下「搬笼」状态条确认冷却结束且空手，笼门关好、笼内无活鼠（含内鬼）、无人开锁 | 空手、显形、距笼子不超过 2.5，瞄准笼门或笼身。若有原版交互，先移开准星避开它。右下角显示“搬空笼”后按住使用键（默认 E）0.8 秒。瞄准时左下小提示行只报「笼里有鼠」「等笼门关好」「有人在开笼」「再靠近一点」，不再重复冷却或空手。松开或移开准星会取消，重新瞄准后须松开再按。读满仍未搬动时检查候选笼位周围 1.8 米是否有角色或遗体。法阵在 3 号点时不能搬去储藏室 |
| 换场后部分机关留在上局地点 | 按[布局编码](protocol.md#餐厅摆位与微波炉)拆出任务方案和法阵点，再核对 [ReorderLayout](architecture.md#跟随原餐厅的布局) | 电脑始终在办公室，随办公室对调。连续两套方案可能共用个别位置。检查 9、23、34 号点随矮柜偏移，35 号保险箱让开新仓库的地板洞 |
| 换场后看到按钮却没有机身 | 记录布局编号、地点、任务名、视角以及主客端 | 对照 [NativeReorder](../extensions/RatLab.Rooms/NativeReorder.cs) 的 `early culling groups` 与 `ready` 日志，检查遮挡组初始化、家具表面和原版物品刷新点。先关闭对应开关，再用独立副本复现 |
| 解题后不能再次开门 | 检查本局是否已完成过盘面，包括空笼时解完 | 已完成盘面不重开。换新局重新解题，手动开锁始终可用 |
| 入碗后按方向不动 | 揭开遮挡时是否还按住方向或推动摇杆 | 松开方向或让摇杆回中，再移动会带动真碗。开场提示只给入局双方，不报告厨师距离 |
| 揭对碗却没抓住 | 检查是否已进入 `Chasing`，厨师是否空手、在交互距离内且瞄准原鼠 | 松开揭碗键，等自动放下后再按一次。追抓时限从放下时起算，固定 2 秒。`[gambler] time` 只调揭碗时间，默认 6 秒。已有预设先查房主保存值。分别查[两次交互](hooks.md#核心插件的补丁注册)与双方持有关系 |
| 看见教皇却没开笼 | 核对门是否关闭、笼内是否有鼠。笼外也能救人 | 先看结算牌。愚者可借教皇作假面。无效的教皇会补抽，余下没有可用牌则不扣冷却 |
| 主技能冷却与预期不符 | 核对敲锅、机器厨师、追猎、决斗、放逐和内鬼报点的[开局计时](#核对生效值)。默认 7～13 鼠依次为 30、29、27、26、25、23、22 秒。追猎者的 `Cooldown` 是基础值，`Wait` 才是减免后的剩余时间 | 抽牌和猜碗默认各 30 秒，召枪 90 秒，隐行者完全显形后冷却 8 秒，均独立计时。第二声敲锅延长 5 秒，内鬼每吃完相当于 10% 饱食度的食物，报点等待缩短 1 秒 |
| 敲锅首声没有预警 | 须抽到循声者、空手且主技能已就绪。检查起手时老鼠是否能自由行动 | 点按左 Shift 或手柄 RT。F 只切换手电。笼边也可发动，默认全图预警 0.5 秒，未命中也会冷却 |
| 敲锅首声有预警却没标记 | 预警期可以移动。核对预警名单中的鼠在随后的监听期内（默认 2.5 秒）是否自由、着地并移动，房主收到的水平速度须大于 0.05 米/秒 | 每只首次触发时单发一条 [Echo 事件](protocol.md#cast)，留一个固定位置，默认 1.5 秒。停步不撤回，再走不重复 |
| 敲锅无法追加 | 首次听见脚步就能空手再按左 Shift 或 RT | 默认到原定监听结束后 6 秒截止。标记消失后仍可追加。发出第二声后不能再追加，敲空也延长 5 秒冷却 |
| 第二声后没定身或持续时间不符 | 对照[听声两次判定](protocol.md#敲锅的两次判定)核查同一身体、可探测状态和服务器时间 | 默认第二声预警 0.4 秒，停步无效。结算后鼠方 `Rooted` 持续 1.2 秒，厨师看到的固定位置标记持续 1.5 秒。转头、重力、非移动交互保留 |
| 游戏更新后校验失败 | 报错中的类、方法名、原签名或字段 | 对照 [接入点](hooks.md) 复查执行端和写权限，先停用受影响的模块 |

## 版本变更与回退

1. 固定触发条件，留下可重复的最小测试。不要附上玩家编号、完整日志、私有路径或游戏文件。
2. 更新对应模块。调整公共接口前先列出所有使用者。对局消息的种类、布局或字段语义变化时，同步改[协议](protocol.md#更新与排查)和布局断言。频道名随插件版本走，不用手改。
   在 [Directory.Build.props](../Directory.Build.props) 更新三段数字版本和打包时间。[编译目标](../Directory.Build.targets)为基础插件、独立练习房和探针生成版本常量。旧系列 `0.0.N` 沿用 `RatLab-vN-WithMaps.zip`，其他版本保留三段，例如 `RatLab-v0.1.0-WithMaps.zip`。同步核对安装说明。验收脚本要求插件版本与项目完全相同，报文布局单独验证。分别按 [LobbySync](../src/RatLab.API/LobbySync.cs)、[Session](../src/RatLab.Advanced/Network/Session.cs) 和 [RoomSync](../extensions/RatLab.Rooms/RoomSync.cs) 核对实际频道。每次发布使用新的偶数秒时间戳。BepInEx 5 会按路径和修改时间复用类型缓存。v9 和 v10 最早一批包共用旧时间戳时，启动日志可能沿用旧元数据。先比对 DLL 内容，不要为此重装或清空配置。
3. 检查锁文件、测试、契约、打包结果和安装说明。标识游戏 Build、Git 提交、完整包摘要与未验证事项。按场景记录实际加载的插件，将模拟、单人练习、同机多端和跨机结果分开。
4. 在独立测试安装上按 [实测表](playtest.md) 走一轮。对外发布前更新 [变更记录](../CHANGELOG.md) 并确定项目许可。六个插件的版本以 `Directory.Build.props` 为准，复测以 Git 提交和包摘要区分构建。
5. 若只想恢复某页设置，在该子页恢复默认值。跨版本回退时完全退出游戏，将现有 RatLab 模块移到游戏目录外，再按目标版本的安装说明恢复同一套插件。联机不混装版本。从 v8 升级先移出旧插件和独立的 `RatLab.Multiplayer.dll`，旧 Multiplayer 的人数设置不会迁移。QoL 和 Advanced 沿用相同插件 ID，可能读到旧配置值，换版后先复核。保留原有加载器、配置和其他插件，不删除 BepInEx 目录或覆盖游戏程序集。
   v50 退回 v49 前先备份 `ratlab.rooms.cfg`。v49 的 `Room` 上限是 15，不能保留 16 和 17 两项选择。
   v45 退回 v44 前先备份 `ratlab.rooms.cfg`。v44 的 `Room` 上限是 14，不能保存 15「环廊餐厅」。
   从 v44 回退前先单独备份 `ratlab.rooms.cfg`。v43 的 `[Match] Room` 上限为 13，无法保留 14「三门配货间」。
   从 v43 退回 v41 或 v42 前，将 `BepInEx/config/ratlab.rooms.cfg` 移到游戏目录外，按版本分别保存。无论 `Mode` 取何值，旧版启动时都会把 `[Match] Room` 的 12、13 改存为 11（随机整厅重排）。启动旧版前放回对应备份（如有），再次启动 v43 前换回 v43 的备份。

## 维护例程

- 只运行测试时可用 `dotnet test tests/RatLab.Tests -c Release`。
- 更新图鉴数据后用 `python guide/build.py`，检查 `.artifacts/guide` 里的文件可在离线浏览器中使用。
- 改了职业名、地图名、默认键或默认数值后，运行 `python -B guide/handbook.py` 更新首页和[玩家手册](guide/README.zh-CN.md)，见[改法](localization.md#github-上的玩家手册)。它们只放在 GitHub 上，不进安装包。
- 调整职业、默认键或开场介绍后，另打开同目录的 `RatLab-Roles.html`，检查中英文、键鼠和手柄下的操作条件。图鉴、职业速查和[地图编辑器](../extensions/RatLab.Rooms/Editor/room-editor.html)均可单独复制，均不写入 整包。平衡工作台和路线对比页留在仓库。颜色、字体和字标统一由[品牌样式](../guide/brand.css)提供，改动后同步地图编辑器里的同一段并运行 `python -B guide/test_brand.py`。
- 升级加载器时核对官方发布资产、哈希、依赖、目标运行时和启动日志。对照新包的 `.doorstop_version`、源码根目录、提交和许可，更新 `Directory.Build.props` 的加载器版本和摘要及[第三方来源记录](../notices/sources.json)与上游许可原文，再从空依赖目录重建。来源摘要变化要复核原因，勿直接重填哈希。
- 每次修改 GitHub Actions 固定版本时，核对提交确实属于官方仓库，并在 PR 记录升级依据。CI 不需要游戏副本、Steam 账号或额外凭据。

### 只核对现有更新包

此入口供[历史验证记录](history/verification-to-v53.md)回查。保留旧归档原件，使用当时版本的清单和摘要核对。当前版本的新装和升级均见[完整包检查](#只核对现有完整包)。
