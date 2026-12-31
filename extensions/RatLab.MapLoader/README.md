# Map Loader · 房主地图快照与 `.room` 导入接口

Map Loader 随[六插件完整包](../../docs/status.md)提供，单独接入只依赖同版 RatLab.API。没有 Advanced 也能使用。它包含两组职责清晰分离的公开接口：

- **房主对局观察（[Map](Map.cs) / [MapSnapshot](MapSnapshot.cs)）**：只在房主普通对抗中观察场景与任务快照，不执行摆放、生成、网络同步或胜负判断。
- **`.room` 校验与房主导入 SDK（[RoomFile](RoomFile.cs) / [RoomLayout](RoomLayout.cs)）**：纯托管 `netstandard2.1` 代码（零 Unity / BepInEx 依赖），用于解析、校验 `RatLab.Rooms/1` 拼房布局并原子写入房主 `BepInEx/config/RatLab/Layouts/Practice.room`。[Rooms](../RatLab.Rooms/README.md)另行管理房间生成、门口、同步和任务，不向只读快照接口注入地图规则。

## 构建与接入

按照[本地构建说明](../../docs/maintenance.md)准备程序集和加载器。在仓库根目录执行。

~~~powershell
dotnet build extensions/RatLab.MapLoader -c Release
dotnet build extensions/RatLab.MapLoader/Example -c Release
~~~

第一条生成 `RatLab.MapLoader.dll`。第二条另编译[日志示例](Example/MapNotes.cs)，生成 `RatLab.MapNotes.dll`。每个项目的成品在自身的 `bin/Release/netstandard2.1/` 下。退出隔离测试副本后，在其 `BepInEx/plugins/` 放入同版 API 和 Map Loader，按需添加示例。撤回时移走示例和 Map Loader，保留其他模组需要的 API。

消费者声明 `[BepInDependency(Map.Id, Map.Version)]`，在 Unity 主线程订阅 `Map.Changed`，再读一次 `Map.Current` 处理迟到加载，销毁时退订。只读观察用法见[示例项目](Example/RatLab.MapNotes.csproj)，外部插件导入 `.room` 的完整参考见[地窖双廊示例](../../examples/CellarSplit/README.md)。

> **Pre-v1.0 ABI 升级说明**：自 v56 起，`MapSnapshot.Goals`、`Landmarks` 与 `Interactables` 由裸 `ValueTuple` 升级为强类型只读结构体 `GoalSnapshot`、`LandmarkSnapshot` 与 `InteractableSnapshot`。这是一次**二进制不兼容（ABI-breaking）的 pre-v1.0 升级**：此前针对 v55 及更早 `RatLab.MapLoader.dll` 编译的试验插件需重新编译后方可在 v56 运行；若调用方代码中显式声明了 `ValueTuple` 集合类型（例如 `IReadOnlyList<(GameGoal, Location)>`、`IReadOnlyList<(int, string, Location, Vector3)>` 或 `IReadOnlyList<(int, string, Vector3)>`），也须将对应类型标注更新为 `GoalSnapshot`、`LandmarkSnapshot` 与 `InteractableSnapshot`。各结构体保留了同名属性（如 `.Goal`、`.Location`、`.Id`、`.Type`、`.Position`）与匹配原元组形态的 `Deconstruct` 方法，使用 `var` 配合属性访问或元组解构的既有源码通常无需修改即可直接重编。

## `.room` 校验与房主导入接口

[RoomFile](RoomFile.cs) 与 [RoomLayout](RoomLayout.cs) 不引用游戏或加载器程序集，可由 BepInEx 扩展、离线制图工具和单元测试直接调用，规则与[拼房自制图](../RatLab.Rooms/README.md#画自己的布局)保持一致：

- **解析与离线校验**：
  - `RoomFile.IsValidName(name)`：核对 1～48 位 ASCII `[A-Za-z0-9_-]` 名称并拒绝 Windows 保留设备名。
  - `RoomFile.TryParse(text, name, out layout, out error)` / `RoomFile.TryParseBytes(bytes, name, out layout, out error)`：校验 1～1024 字节严格 UTF-8（允许可选 BOM）、`RatLab.Rooms/1` 头行、6×4 `A`–`H` 房区格、铃位（`E1`/`F1`）、水槽（`D4`/`E4`）、门/鼠洞边、无尾随数据，以及八间三格房型、直/折廊并存、鼠窝（`A2`）与厨师送笼（`F3`）全图连通、单门封堵检测与至少一处鼠洞。
  - `RoomFile.TryLoadFile(path, out layout, out error, name = null)`：先校验常规文件与父目录非符号链接/联结/目录，再按最多 `1025` 字节上限读取，避免超大文件耗尽内存。
  - `RoomFile.TryValidateLayout(rooms, bell, valve, edgeKinds, out error)`：直接校验原始 24 格房区与规范序 38 条边，供运行时或生成器复用同一套裁决规则。
- **原子写入房主自带图**：
  - `RoomFile.TryImportHostMap(sourcePath, bepInExConfigRoot, out result, out error, overwrite = false)`：默认 `overwrite = false`，绝不覆盖已有 `Practice.room`，除非调用方显式传入 `overwrite: true`。先通过 `TryLoadFile` 全量校验源文件，再校验目标目录链（`configRoot`、`RatLab`、`RatLab/Layouts` 及 `Practice.room` 均非符号链接/联结/目录），最后经同目录临时文件落盘并原子替换到 `BepInEx/config/RatLab/Layouts/Practice.room`。校验失败或 `overwrite = false` 且目标已存在时绝不改动磁盘上的旧图。
  - `RoomFile.TryImportHostMapBytes(bytes, name, bepInExConfigRoot, out result, out error, overwrite = false)`：默认同样为 `overwrite = false`（仅在显式传入 `overwrite: true` 时覆写旧图），支持外部插件直接从内嵌字节数组导入，无需先写临时源文件。
- **模型与诊断**：
  - `RoomLayout` 提供 `Rooms`、`Boundaries`（规范序 38 条内部边）、`Doors`、`Holes`、`Sha256`、`ByteLength`、`ToBytes()`、`ToEdgeKinds()`、`FormatCell`、`TryParseCell` 及 `FindShortestRoute(fromCell, toCell, chefOnly)`。
  - `RoomImportResult` 返回已校验的 `Layout`、`SourcePath`、`DestinationPath` 与 `OverwroteExisting`（是否覆写旧图）；需要查询最短路线时可直接调用 `result.Layout.FindShortestRoute(fromCell, toCell, chefOnly)`。
  - `RoomImportError` 提供机器可读的 `RoomImportErrorCode`、`Line`（语法错误为 1 基行号，文件级与连通性错误为 `0`）、`Field` 与可操作英文提示 `Message`；所有错误信息均不回显本机绝对路径，可安全写入房主日志或面板提示。

## 快照时机与内容

- 只观察房主普通对抗。沿用 [Round](../../src/RatLab.API/Round.cs) 开局和结束事件。唯一的补丁是 `GameManager.InitLevel()` 后缀。此时原版已初始化任务、鼠笼引用和场景主题，随后在 `LateUpdate` 采样。开局尚未就绪、客机和无效对局读到 `null`。
- `MapSnapshot` 包含本机局号、关卡、当前场景名和鼠笼地点。`Goals`（`GoalSnapshot`）按原版顺序只给最多两项已揭晓且未完成的任务，地点沿用游戏当前提示。完成后移出，未揭晓清单不会发布。
- `Landmarks`（`LandmarkSnapshot`）来自场景中标注地点的笼位、已生成的非鼠窝管道、水槽和应急装置。每个地点可有多个标记，未标注的区域可能没有记录。这些点无法表示房间边界。`Interactables`（`InteractableSnapshot`）收录当前场景中启用且已生成的交互组件。组件 ID 只供本机当局比较，位置是采样时的世界坐标，实际可否交互仍由游戏判断。
- 任务列表、剩余星数或鼠笼地点变化时，合并到帧末读取。其他模组移动机关或变更场景内容后可调用 `Map.RequestRefresh()`。手动请求合并到距上次采样至少一秒的帧，返回 `true` 只表示已受理。空闲帧不遍历场景。相同快照不重发。
- 重开、结束、切场景或卸载时，Map Loader 会退订原版事件并清空自身快照。若已发布过快照，`Changed` 会收到一次 `null`。消费者应同时丢弃旧局缓存。
- 若另一个扩展在 [`Round.Ended` 回调中直接重开](../../docs/api.md#房主对局事件)，即使沿用同一场景和游戏实例，新局首次采样前 `Map.Current` 也返回 `null`。若某个 `Changed` 回调使对局失效，后面的订阅者不会收到已失效的快照。

## 验证

[生命周期测试](../../tests/RatLab.Tests/Transport/MapLifecycleTests.cs)直接调用 `Round` 和 `Map` 的开局、初始化和帧末入口，模拟旧局结束与快照清空期间再次开局，核对任务、星级和笼位的退订与重新绑定。测试使用固定场景和简化快照，场景采样与实际补丁时序需在游戏中核对。

两端都加载示例时，Unity 日志均应出现 `[MapNotes] listening`。房主开普通对抗，核对 `snapshot` 中的场景、笼位、地点数、交互物数和当前任务。完成一项非最后的主线，核对下一条记录与任务书一致。回大厅后应见同一局号的 `cleared` 和 `empty=True`。再开一局核对局号递增。客机全程只有加载行。

[日志检查](Example/Check-MapNotes.ps1)只读两份独立进程日志，默认核对三局，局数可通过 `-Rounds` 指定。它校验房主的事件顺序、快照基本内容和客机无事件，任务与实物位置仍需对照游戏。正式双端验收固定插件清单，额外模组应在独立试验副本验证。

~~~powershell
./extensions/RatLab.MapLoader/Example/Check-MapNotes.ps1 -HostLog $hostLog -GuestLog $guestLog
~~~
