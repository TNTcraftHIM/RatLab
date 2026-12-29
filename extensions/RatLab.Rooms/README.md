# 原版餐厅扩建与两种地图挑战

全员按[安装说明](安装说明.txt)使用同一份 v25 六插件包。大厅按 **F8 → 模组状态** 核对六个插件和成员报告。当前版本为 `0.0.25`，[地图频道](../../docs/protocol.md#地图扩展联机)为 `ratlab.rooms.7.0.0.25`。房主与客机一起更新。游戏版本相同也不能混用不同的地图插件包。

房主选原餐厅、真人单厨对抗。在大厅按 **F8 → 地图与房间 → 对局类型**，再用下方的选项挑房间或地图。人数包含厨师。客机跟随房主，自己的预设仅在自己开房时生效。

| 对局类型 | 选项 | 人数与主题 | 本局玩法 |
| --- | --- | --- | --- |
| 原版餐厅 | 原版地图增强 → 关闭 | 按原大厅设置 | 保留原有房间。职业和任务可以分别设置 |
| 原版餐厅 | 原版地图增强 → 随机或指定房间 | 2～16 人，普通或节日 | 办公室和储藏室之间多一条近路，原厨房路线仍可走 |
| 原房重组挑战 | 房间布局 | 2～4 人，普通或节日 | 四个原版房间连成环线。敲响服务铃，在计时器显示指定数字时按警报器 |
| 自定义地图挑战 | 拼房地图 | 2～4 人 | 八个房区重新组合。敲响服务铃，让厨房水槽溢水 |

**玩短局，直接选挑战。** 进入原房重组或自定义地图后，本局只做表中的两项任务，暂停“职业对抗”和“原版任务增强”。房主和客机仍能在大厅看到餐厅预设。切回“原版餐厅”后沿用这些设置，想再加房间就重选“原版地图增强”。

## 原版地图增强

只想多一条通道时，两个开关都可以关。也可以只开职业、只开任务或两项同开。任一项开启时，房主还须收到所有成员的同版 Advanced 报告。**扩建本身只加房间和通路，不搬服务铃，不改任务抽取、任务书或复活法阵。** 机关是否换位由“原版任务增强”决定。

| 扩建选项 | `Room` | 房间变化 |
| --- | ---: | --- |
| 随机 | 0 | 房主每局从下列五间中选一间，全员看到同一间 |
| 备货间 | 1 | 两处新门之间布置原生货架和杂物 |
| 值班室 | 2 | 由办公室家具组成，通路经过桌角 |
| 分拣间 | 3 | 鼠能直穿两排货架下方，厨师可以从两侧绕行或在架间换道拦截 |
| 转向备货间 | 4 | 备货间转半圈，两个出入口仍接原处 |
| 转向值班室 | 5 | 值班室转半圈，两个出入口仍接原处 |

[NativeAnnex](NativeAnnex.cs) 使用原餐厅西侧的 8×10 米空间。[房间拼装](NativeRoomComposer.cs) 复用当前主题的墙体、门洞、家具、碰撞和灯光。复制的家具不新增任务。离开地图局后清理新增房间，恢复原墙、通风管和网罩。练习房的备货间和值班室保留跳上家具按铃的练习。联机时，五种扩建都沿用本局的任务摆位。走法与复原检查见[点位复核单](../../docs/slot-review.md#原生门洞与通行)。

## 升级与回退

- `ratlab.rooms.cfg` 继续使用 `[Match]` 下的配置。`Mode = 0` 是原版餐厅且关闭扩建，`1` 是原版餐厅且扩建，`2` 是自定义地图挑战，`3` 是原房重组挑战。菜单中的三项顺序与配置编号不同。由挑战切回原版餐厅时，扩建默认关闭。
- 从 v24 升级时，原捷径的 `Room = 1、2` 仍选备货间、值班室，`Room = 0` 改为从五间中随机选。无论开不开职业或任务，旧配置都不会开启联机搬铃。
- `ratlab.advanced.cfg` 的 `[Match] Enabled` 控制职业对抗，`Tasks` 控制原版任务增强。旧配置没有 `Tasks` 时，[首次绑定](../../src/RatLab.Advanced/Settings/HostOptions.cs)继承 `Enabled` 的值。以后独立保存。升级后请分别核对这两个开关。
- 人数或主题不符、过场未载齐或地图确认不齐时保留原版餐厅。职业和任务仍按餐厅预设与[同版报告](../../docs/design.md#大厅房规与模组状态)执行。地图已确定后建图失败，或等待建图确认期间换人、超时，会请求整房返厅。地图局中途不能加入，不授予 Steam 成就或帽子。
- 若房主自带图无效，正常加载会保留原餐厅。在此期间强制返厅时，插件会检查并清理本局加载画面。这项处理只涵盖当前这次过场。

## 拼房地图怎么选

房主选“自定义地图挑战”后，在“拼房地图”选择一项。客机自动跟随，自己的预设只在自己开房时生效。两项任务顺序任选。可以先开水阀，趁蓄水时去敲铃。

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

房主选“原房重组挑战”，再在“房间布局”选随机或指定一套。**随机只抽 A～E，想玩 F 须手选“鼠道厨房”。** 铃位由房主抽取，所有人看同一张图。

| 布局 | 名称 | 路线 |
| --- | --- | --- |
| A | 交错厨房 | 绕办公室或备货间都能回程 |
| B | 并排厨房 | 两间厨房相邻，穿过旁边的房间绕回 |
| C | 双厨换向 | 两间厨房朝向相反，留意回程出口 |
| D | 交错库房 | 办公室与备货间交错，外环较短 |
| E | 双环厨房 | 双方都能走厨房之间的中门 |
| F | 鼠道厨房 | 只有鼠能钻中洞，厨师可从两边拦截 |

[RemixPlan](RemixPlan.cs) 决定布局、铃位和主题。[RemixStage](RemixStage.cs) 布置出生点、服务铃、警报器、鼠笼和食物。短局使用两项固定任务，计分和胜负仍由游戏处理。

## 拼房检查范围

[RoomPlan](RoomPlan.cs) 把 6×4 格拼成八间三格房，包含折角和直廊。普通门宽 1.8 米，双方能走。鼠洞宽 0.65 米、高 0.42 米，只供鼠通过。检查器分别从鼠窝和笼子确认 24 格连通，再逐一模拟有一扇门被守住，排除使鼠同时失去两处关键地点的图。随机生成最多尝试 16 个候选，必要时采用保底布局。手绘图不做随机替换。格子连通性不能代替实际跳跃、交互、视线和抱鼠通行检查。

## 画自己的布局

1. 双击 [room-editor.html](Editor/room-editor.html)。选择样例或种子，在格心画房区，在房间之间选门、墙或鼠洞。也可点“导入地图”打开符合[拼房模板](Editor/Tiled/README.md)的 Tiled `.tmj`，用“导出 Tiled .tmj”继续编辑。
2. 检查 6×4 拼房布局中的鼠路、送笼路线和机关位置，点“导出 Practice.room”。文件名必须是 `Practice.room`，如有下载序号请去掉。已有同名图时先备份。
3. 按下表选择保存位置。联机和练习各读自己的文件。要把已试跑的图交给朋友局使用，把同一份文件放到房主的联机目录。

| 用途 | 文件路径 | 怎么载入 |
| --- | --- | --- |
| 联机 | 房主游戏根目录下的 `BepInEx/config/RatLab/Layouts/Practice.room` | 缺少目录时先创建。在“地图与房间”把“对局类型”设为“自定义地图挑战”，“拼房地图”选“房主自带图”（`Mode = 2`、`Drawing = 4`）。每局开局只读一次，客机只在内存接收和校验，无需复制文件 |
| 单人试跑 | 练习副本根目录下的 `Layouts/Practice.room` | 按反斜杠键读取。按住 Tab 放大，R 重练，G 回随机拼房。用 `-ratlab-library "目录"` 指定其他练习根目录时，读取该目录下的 `Layouts/Practice.room` |

[布局读取器](RoomTemplates.cs)只接受 1～1024 字节的 UTF-8 普通文件。`.tmj` 要先经编辑器转换。路径、编码、大小或通行检查失败时，联机保留原餐厅，单机保留当前图。开局后替换联机文件会在下一局生效。

[两桌吹烛](../../docs/design.md#两桌吹烛)可在原版餐厅的扩展任务池单独开启，也能在[单人练习](../Practice/README.md)试跑。鼠药咖啡与吧台尾酒仅供练习。自定义地图挑战始终使用服务铃与水槽。制图可参考[码头样例](Layouts/Quayside.room)和[路线对照](../../docs/research/room-sharing.md)。

## 构建与复核

[离线工坊](Editor/Workshop/README.md)可以从仓库里的五张源图重新生成，不用启动游戏。运行 `python -B eng/workshop.py .artifacts/workshop` 创建新的输出目录。两份房主覆盖包都只写一个同名文件，每次选一张图，已有自己的文件请先备份。

先按[维护手册](../../docs/maintenance.md)准备本机程序集与 BepInEx。在仓库根目录运行。

~~~powershell
./eng/package.ps1 -Offline -Maps
dotnet run --project extensions/RatLab.Rooms/tests -c Release
node extensions/RatLab.Rooms/Editor/verify-room-editor.cjs extensions/RatLab.Rooms/Layouts/Quayside.room
~~~

`-Maps` 另出 `RatLab-v25-WithMaps.zip`（含加载器和六个插件）、`RatLab-v25-WithMaps-Update.zip`（六个插件）与 `RatLab-Maps.zip`（仅两个地图插件）。更新包只覆盖对应 DLL。退出游戏后移出 `RatLab.Rooms.dll` 和 `RatLab.MapLoader.dll` 就能撤回地图扩展。不要把练习 DLL 放入联机目录。

[RoomsPair](../../tests/RatLab.RoomsPair/README.md) 用于核对两端是否同图、任务计分、地点标注和返厅复位。[练习自检](../Practice/README.md) 另查路线、鼠洞、跳跃和交互。v24 及更早版本的结果不能替代 v25 五种扩建、两种主题及四种职业与任务组合的实机验收。同机双端测试也不能证明跨电脑 Steam 对局或多人房表现。具体覆盖以[验证记录](../../docs/verification.md)为准。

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
