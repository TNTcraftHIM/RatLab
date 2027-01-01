# 整厅选图的编号与最小改动

读码基线为主线 `6198c82` 和 `antigravity-foundry-v52` 的 `a2dc5fe`。以下是当时合并十张联机整厅图的方案。现行六个手选项、十种轮换摆法与十五套实际布局见[联机编号表](../protocol.md#消息与编号)。

## 同一张图的不同入口

[房主手选](../../extensions/RatLab.Rooms/RoomsPlugin.cs)保存 `Mode=1` 的 `Room`。[RoomSync](../../extensions/RatLab.Rooms/RoomSync.cs)发送抽定的一个字节，[BranchRound](../../extensions/RatLab.Rooms/BranchRound.cs)将它解成场景布局。下表仅手选列从零计，区间逐项对应。

| 主线手选索引 | 地图 | Room | 线号 | 布局 | 单练 `-ratlab-reorder` |
|---:|---|---:|---:|---:|---:|
| 0 | 开放厨房 | 16 | 25 | 13 | 16 |
| 1 | 失重厅 | 17 | 26 | 15 | 17 |
| 2 | 三门配货间 | 14 | 23 | 11 | 12 |
| 3 | 环廊餐厅 | 15 | 24 | 12 | 13 |
| 4–7 | 后场对调、长桌横摆、两者合并、长桌居中 | 7–10 | 17–20 | 1–4 | 1–4 |
| 8 | 四桌换位 | 12 | 21 | 8 | 8 |
| 9 | 两间房，四张桌 | 13 | 22 | 9 | 9 或 10 |

- 基线 `6198c82` 的 `Room=11` 只抽 16、17，没有专用线号。`ExpansionChoice=Room+1` 给关闭项留零位。[练习 11](../../extensions/Practice/ReorderLab.cs)却是双廊餐厅，布局 10。练习 9、10 同图，首题分别是电脑、戒指。
- [练习目录](../../extensions/Practice/PracticeCatalog.cs)用课程 ID 定位组、行和子项。开放厨房在整厅第 8 行，也在推荐页首位。菜单位置不能写入配置。
- Foundry 单练新增 18–25，对应布局 16–23。菜单与直达参数已接受，[建房脚本](../../extensions/Practice/New-PracticeRoom.ps1)仍拒绝这八项。联机上限仍为 Room 17、线号 26。旧随机池另含 7–10，合并时保留主线池。

## 最小提取与验收

1. 在现有 [ShortcutRoute](../../extensions/RatLab.Rooms/NativeShortcutRoute.cs) 内按手选顺序列十条 `(Room, Code, Layout, 标题键)`。让 `Encode`、`Room`、`ReorderLayout`、手选列表和开局名称共读。开放厨房与失重厅像配货间一样引用已有布局常量。单间、隔断、抽签资格和图纸编码保持独立。
2. 练习在 `ReorderLab` 用同一查询做参数校验和布局转换。保留每课的选题与计分。用静态检查比对脚本允许值，新增地图时单独核对试验号占用。
3. 保留[独立线号对照](../../extensions/RatLab.Rooms/tests/Program.cs)和[练习选课断言](../../extensions/Practice/PracticeMapChecks.cs)。逐项验证手选往返、随机只抽一次、隔断预设保留、浏览不写配置。主线练习仅接受 1–13、16、17，拒绝 14、15 和试验号。
