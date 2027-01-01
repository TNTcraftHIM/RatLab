---
name: ratlab-map
description: 加、改或复核原版餐厅的布局变化时使用，包括手选地图、随机大改、扩建房和桌间隔断。画自制拼房图用地图编辑器，不用这个技能。
---

## 先确认

- 新地图排在[最后一层](../../../docs/decisions.md#发布和权限)，前三层没做完时，房主点名要才加。修现有的图不受限。
- [地图的决定](../../../docs/decisions.md#地图和任务)：只用原版素材，一张图一个一眼看得出的变化，留出捷径，先放练习房。

## 先读

- [地图表](../../../extensions/RatLab.Rooms/README.md#十五张餐厅重排图)：现有的 8 张手选图和编号
- [消息与编号](../../../docs/protocol.md#消息与编号)、[确认与回退](../../../docs/protocol.md#确认与回退)
- [现场复核](../../../docs/slot-review.md#餐厅重排的现场复核)：每张图怎么走，门外看不见室内怎么查

一张图有三个编号：配置里的 `Room`、联机用的房型、场景用的布局号。三者不能互换，对照只写在 [`ShortcutRoute.ManualMaps`](../../../extensions/RatLab.Rooms/NativeShortcutRoute.cs)。已有的编号不改也不挪用。

## 一张新图要改哪些地方

先搜最近一张图出现在哪些文件，再决定新图改哪些。眼下最新的是没画完的餐厅：

~~~sh
git grep -l -E '没画完的餐厅|Unfinished Diner|rooms\.unfinished|reorder-unfinished|NativeUnfinishedDiner' -- ':!docs/history'
~~~

下面这些每次都要看一遍，按 `5659488` 和 `a2dc5fe` 两次提交整理。

| 内容 | 位置 |
| --- | --- |
| 场景 | 新建 `extensions/RatLab.Rooms/Native*.cs`，在 [NativeReorder](../../../extensions/RatLab.Rooms/NativeReorder.cs) 接上 `Supports`、搭建、Tab 图和还原 |
| 编号 | `NativeShortcutRoute.cs` 的 `LastRoom` 和 `ManualMaps` |
| 名字和一句路线 | [rooms.tsv](../../../extensions/RatLab.Rooms/Text/rooms.tsv) 的 `rooms.variants`、地图名和 `-note` 行 |
| 任务和法阵 | [RestaurantMap](../../../src/RatLab.Advanced/RestaurantMap.cs) 里写着哪些布局动了长桌、备餐岛和东侧。动了其中一样，就把布局号加进去 |
| 测试 | `extensions/RatLab.Rooms/tests/Program.cs`、`tests/RatLab.Tests/SeatingTests.cs`、`guide/test_budget.py`，以及 `tests` 下的 `RatLab.RoomsPair`、`RatLab.LobbyPair`、`RatLab.Smoke`。有几处写死了图的总数 |
| 练习房 | `extensions/Practice` 的 `ReorderLab.cs`、`PracticeCatalog.cs`、`Text/catalog.tsv`，加一份这张图的检查 |
| 说明 | 上面三份资料、[练习房](../../../extensions/Practice/README.md#整厅异象)、[中文](../../../docs/install.md)和[英文](../../../docs/install.en.md)安装说明、`extensions/RatLab.Rooms/安装说明.txt`、[变更记录](../../../CHANGELOG.md) |

## 交什么

- 普通和节日主题各走一遍：鼠从出生点到任务，厨师空手和抱鼠各一次。写明是练习房、同机双端还是跨电脑。
- 换回原图后，门、家具、灯光、Tab 图和任务点都恢复。
- 走法和原图差在哪，附图。没试的部分单独列。

## 什么时候停

- 要新素材才做得出来：改做自制地图，或者不做。
- 走不通，或看不出变化：不进随机池，交接时写明原因，由合入的人记进[项目状态](../../../docs/status.md)。
- 新图先只能手选。进随机池要有实测，还要房主同意。
