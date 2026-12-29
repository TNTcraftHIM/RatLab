# 餐厅捷径、拼房挑战与原房重组

按[安装说明](安装说明.txt)给所有人安装同一份 v24 六插件包。房主与客机都要更新，不能混用旧版。当前[地图频道](../../docs/protocol.md#地图扩展联机)为 `ratlab.rooms.7.0.0.24`。

1. 房主选择原餐厅、真人单厨对抗。进大厅按 **F8 → 模组状态**，检查六个插件和成员报告。
2. 先在“进阶对抗”选择是否启用。**餐厅捷径可以和进阶对抗同开**。拼房挑战与原房重组需关闭进阶对抗。
3. 返回首页，打开 **地图玩法 → 地图模式**。用左右箭头选模式，再选下方的房间或布局。升级后请房主重新选择一次。客机自动跟随房主，不必改本机预设。

| 地图模式 | 人数含厨师 | 玩法与目标 |
| --- | --- | --- |
| 原餐厅 | 按原大厅设置 | 默认选项。启用进阶后，可从[地图与任务](../../docs/design.md#餐厅换场)调整任务与法阵 |
| 餐厅捷径 | 2～16 | 在“捷径房间”选随机、备货间或值班室。办公室和储藏室之间多一条路，原厨房路线保留 |
| 拼房挑战 | 2～4 | 在“拼房地图”选随机生成、三张内置图之一或房主自带图。连续敲响服务铃，让厨房水槽溢水 |
| 原房重组 | 2～4 | 普通或节日主题。四间原版房间组成环线。连续敲响服务铃，在计时器显示指定数字时按警报器 |

超过 8 人需要人数插件。人数或玩法不符、开局前地图回执不齐，保留原餐厅。开局后不能中途加入。确定启用后建图失败会请求整房返厅。地图局不授予 Steam 成就和帽子。

## 捷径和进阶对抗

- **关闭进阶**时沿用原版任务抽取。抽到服务铃就去捷径房间找，任务书会提示房间。
- **开启进阶**时选普通或节日主题。全员须加载同版 Advanced 和地图扩展，房主还须收到全员的同版 Advanced 报告。此时只加通道，服务铃、任务书、位置提示和复活法阵仍按进阶设置。若本局没有这条通道，先在大厅核对“模组状态”。

**加载中断。** 若房主的 `Practice.room` 无效，正常加载仍回退到原餐厅。若原生加载画面刚出现就强制返厅，v24 会清除这次过场留在客机大厅上的遮罩。尚未确认这能解释此前全员黑屏的情况。

## 拼房地图怎么选

房主选“拼房挑战”后，在“拼房地图”选择一项。客机自动跟随，自己的预设只在自己开房时生效。两项任务顺序任选。可以先开水阀，趁蓄水时去敲铃。

| 拼房地图 | 服务铃 | 水槽 | 路线提示 |
| --- | --- | --- | --- |
| 随机生成 | E1 或 F1 | D4 或 E4 | 每局重新拼出八个房区。按任务书的分区字母找机关 |
| [码头](Layouts/Quayside.room) | F1 | D4 | 铃在东北角。鼠可以经 B3–C3 的洞切到中路 |
| [双闸回廊](Layouts/TwinLocks.room) | E1 | E4 | 鼠沿 E 列连穿两洞，从铃到水槽只需跨三格。厨师可以从鼠笼一侧包抄 |
| [折返廊](Layouts/Switchback.room) | F1 | E4 | 从鼠窝向东走一格，向东和向南各有一个鼠洞。观察厨师位置再选路 |
| [房主自带图](#画自己的布局) | 按布局 | 按布局 | 只需房主放好文件，客机自动接收 |

坐标从左上角 A1 到右下角 F4。鼠窝固定在 A2，鼠笼固定在 F3。三张指定图的铃都在 C 区、水槽都在 H 区。任务书写的是分区字母，表中坐标便于在编辑器上对照。

三张指定图随 `RatLab.Rooms.dll` 一起提供。房主发送编号，各端读取插件内置布局。选择 **房主自带图** 时，房主在每局开局读取一次固定路径，向客机发送同一份已校验的布局内容。文件名、目录、外部模型和脚本都不随消息传输。

## 原房重组怎么选

房主在“房间布局”选随机或指定一套。**随机只抽 A～E，想玩 F 须手选“鼠道厨房”。** 铃位由房主抽取，所有人看同一张图。

| 布局 | 名称 | 路线 |
| --- | --- | --- |
| A | 交错厨房 | 绕办公室或备货间都能回程 |
| B | 并排厨房 | 两间厨房相邻，穿过旁边的房间绕回 |
| C | 双厨换向 | 两间厨房朝向相反，留意回程出口 |
| D | 交错库房 | 办公室与备货间交错，外环较短 |
| E | 双环厨房 | 双方都能走厨房之间的中门 |
| F | 鼠道厨房 | 只有鼠能钻中洞，厨师可从两边拦截 |

**v23 验证基线。** 同一台电脑上运行房主和客机两个游戏进程，A0、A1 至 F0、F1 共 12 种组合都完成了服务铃和警报器两项任务。数字 0、1 代表两个铃位。在交错库房用[同机三端](../../tests/RatLab.RoomsTrio/README.md)验证了抓鼠、关笼、队友开门、被关鼠自行走出和回厅。同一布局四端另验了建图、控制和返厅。两端跑通了进阶捷径、普通捷径、三张内置图和两张房主自带图。详见[验证记录](../../docs/verification.md)。部分机关从附近开始操作，跨机 Steam 仍待验证。v24 的复验另记。

[RemixPlan](RemixPlan.cs)决定布局、铃位和主题。[RemixStage](RemixStage.cs)布置出生点、铃、警报器、鼠笼与食物。地图消息和进阶任务点分别见[地图协议](../../docs/protocol.md#地图扩展联机)和[任务点范围](../../docs/design.md#餐厅换场)。

## 为什么只有这些位置

**捷径。** 原图西侧有一块 8×10 米空地。将通风管两端替换为原生门框，复用同尺寸原房间、地面、灯和固定家具。备货间沿货架走，值班室绕过桌角。两门间实走路线各约 12 米。原办公室经厨房到储藏室至少要走约 18 米。少一段绕路也让厨师能截人。玩家要面对的是路口选择和视线变化。关闭后原墙、通风管和网罩复位。

| 房间 | 服务铃候选桌面 | 实测条件 |
| --- | --- | --- |
| 备货间 | 中央低架、东墙低架、西墙酒桶旁低架 | 从架子侧面轻点跳跃，上到最底层 |
| 值班室 | 茶几、台灯柜、书桌 | 书桌最高，需要留出助跑距离 |

坐标与面向统一在 [NativeAnnex](NativeAnnex.cs)。普通捷径按房主选定的房型和本局编号确定铃位。进阶捷径不改变服务铃和提示。实物、计数和提示仍用原版服务铃。复制的柜子和电器只提供静态外观与碰撞。新增区域的声音用实际场景遮挡。房间自身没有新的地图图块或 AI 导航网格。

**拼房。** [RoomPlan](RoomPlan.cs)把 6×4 格拼成八间三格房，包含折角和直廊。鼠能钻小洞，厨师必须有能抱鼠走的完整门路。普通门宽 1.8 米，鼠洞宽 0.65 米、高 0.42 米。抽图后分别从鼠窝和笼子检查 24 格连通，再逐一假设有一扇门被守住，排除让鼠同时失去两处关键地点的图。最多找 16 个候选，失败则回到已验证的保底布局。这个检查只验证拓扑。跳台、架子净空与视线另测。

## 画自己的布局

1. 双击 [room-editor.html](Editor/room-editor.html)。选择样例或种子，在格心画房区，在房间之间选门、墙或鼠洞。也可点“导入地图”打开符合[拼房模板](Editor/Tiled/README.md)的 Tiled `.tmj`，用“导出 Tiled .tmj”继续编辑。
2. 检查 6×4 拼房布局中的鼠路、送笼路线和机关位置，点“导出 Practice.room”。文件名必须是 `Practice.room`，如有下载序号请去掉。已有同名图时先备份。
3. 按下表选择保存位置。联机和练习各读自己的文件。要把已试跑的图交给朋友局使用，把同一份文件放到房主的联机目录。

| 用途 | 文件路径 | 怎么载入 |
| --- | --- | --- |
| 联机 | 房主游戏根目录下的 `BepInEx/config/RatLab/Layouts/Practice.room` | 缺少目录时先创建。关闭进阶，选择“拼房挑战 → 拼房地图 → 房主自带图”（`Mode = 2`、`Drawing = 4`）。每局开局只读一次，客机只在内存接收和校验，无需复制文件 |
| 单人试跑 | 练习副本根目录下的 `Layouts/Practice.room` | 按反斜杠键读取。按住 Tab 放大，R 重练，G 回随机拼房。用 `-ratlab-library "目录"` 指定其他练习根目录时，读取该目录下的 `Layouts/Practice.room` |

[布局读取器](RoomTemplates.cs)只接受 1～1024 字节的 UTF-8 普通文件。`.tmj` 要先经编辑器转换。路径、编码、大小或通行检查失败时，联机保留原餐厅，单机保留当前图。开局后替换联机文件会在下一局生效。

[单人练习](../Practice/README.md)另有两桌吹烛和鼠药咖啡。两项都不进入联机任务池。制图可参考[码头样例](Layouts/Quayside.room)和[路线对照](../../docs/research/room-sharing.md)。

## 构建与复核

[离线工坊](Editor/Workshop/README.md)可以从仓库里的五张源图重新生成，不用启动游戏。运行 `python -B eng/workshop.py .artifacts/workshop` 创建新的输出目录。两份房主覆盖包都只写一个同名文件，每次选一张图，已有自己的文件请先备份。

先按[维护手册](../../docs/maintenance.md)准备本机程序集与 BepInEx。在仓库根目录运行。

~~~powershell
./eng/package.ps1 -Offline -Maps
dotnet run --project extensions/RatLab.Rooms/tests -c Release
node extensions/RatLab.Rooms/Editor/verify-room-editor.cjs extensions/RatLab.Rooms/Layouts/Quayside.room
~~~

基础四件套保持原样，另出 `RatLab-v24-WithMaps.zip`（含加载器和六个插件）、`RatLab-v24-WithMaps-Update.zip`（六个插件）与 `RatLab-Maps.zip`（仅两个地图插件）。更新包只覆盖对应 DLL。退出游戏后移出 `RatLab.Rooms.dll` 和 `RatLab.MapLoader.dll` 就能撤回地图扩展。不要把练习 DLL 放入联机目录。

[RoomsPair](../../tests/RatLab.RoomsPair/README.md)在原版进程中核对两端同图、原生计分、地点标注和返厅复位。[练习自检](../Practice/README.md)另从实际控制器测试整条路线、鼠洞、跳跃和操作。物理判据和联机证据要分别保留。

### 另验 Tiled 的文件往返

对照门洞时按格子换算。[折返廊原图](Editor/Tiled/Switchback.tmj)每格 96 像素，B2 和 C2 共边中心是 `(192, 144)`。工坊重新导出的文件每格 128 像素，同一点是 `(256, 192)`。换算后才比较房区、开口与机关位置。

常规检查使用仓库内的读写器，不需要安装 Tiled。若要独立验证，可用 [Tiled 的 `--export-map` 选项](https://discourse.mapeditor.org/t/export-all-maps-in-a-directory/4755)将五张原图各导出为 TMX，再导回同名 TMJ。请在新目录做。以下示例要求 `tiled` 已在命令路径上，只检查项目支持的对象层。

~~~powershell
$editor = (Resolve-Path './extensions/RatLab.Rooms/Editor').Path
$ErrorActionPreference = 'Stop'
$target = New-Item -ItemType Directory -Path './.artifacts/tiled-roundtrip'
foreach ($source in Get-ChildItem -LiteralPath "$editor/Tiled" -Filter '*.tmj') {
    $tmx = Join-Path $target.FullName ($source.BaseName + '.tmx')
    $tmj = Join-Path $target.FullName $source.Name
    tiled --export-map $source.FullName $tmx | Out-Null
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $tmx)) { throw $source.Name }
    tiled --export-map $tmx $tmj | Out-Null
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $tmj)) { throw $source.Name }
}
node "$editor/verify-room-editor.cjs" --tiled-output $target.FullName
~~~

比较时先读取游戏会用到的几何和任务，再按统一顺序导出。门的列举顺序不影响连通关系。
