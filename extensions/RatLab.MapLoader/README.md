# Map Loader · 房主地图快照

Map Loader 随[六插件完整包](../../docs/status.md)提供，单独接入只依赖同版 RatLab.API。没有 Advanced 也能使用。它不执行摆放、生成、网络同步或胜负判断，不读取外部插件或地图资源。[Rooms](../RatLab.Rooms/README.md)另行管理房间生成、门口和任务，不向只读接口注入地图规则。

## 构建与接入

按照[本地构建说明](../../docs/maintenance.md)准备程序集和加载器。在仓库根目录执行。

~~~powershell
dotnet build extensions/RatLab.MapLoader -c Release
dotnet build extensions/RatLab.MapLoader/Example -c Release
~~~

第一条生成 `RatLab.MapLoader.dll`。第二条另编译[日志示例](Example/MapNotes.cs)，生成 `RatLab.MapNotes.dll`。每个项目的成品在自身的 `bin/Release/netstandard2.1/` 下。退出隔离测试副本后，在其 `BepInEx/plugins/` 放入同版 API 和 Map Loader，按需添加示例。撤回时移走示例和 Map Loader，保留其他模组需要的 API。

消费者声明 `[BepInDependency(Map.Id, Map.Version)]`，在 Unity 主线程订阅 `Map.Changed`，再读一次 `Map.Current` 处理迟到加载，销毁时退订。完整用法见[示例项目](Example/RatLab.MapNotes.csproj)。

## 快照时机与内容

- 只观察房主普通对抗。沿用 [Round](../../src/RatLab.API/Round.cs) 开局和结束事件。唯一的补丁是 `GameManager.InitLevel()` 后缀。此时原版已初始化任务、鼠笼引用和场景主题，随后在 `LateUpdate` 采样。开局尚未就绪、客机和无效对局读到 `null`。
- `MapSnapshot` 包含本机局号、关卡、当前场景名和鼠笼地点。`Goals` 按原版顺序只给最多两项已揭晓且未完成的任务，地点沿用游戏当前提示。完成后移出，未揭晓清单不会发布。
- `Landmarks` 来自场景中标注地点的笼位、已生成的非鼠窝管道、水槽和应急装置。每个地点可有多个标记，未标注的区域可能没有记录。这些点无法表示房间边界。`Interactables` 收录当前场景中启用且已生成的交互组件。组件 ID 只供本机当局比较，位置是采样时的世界坐标，实际可否交互仍由游戏判断。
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
