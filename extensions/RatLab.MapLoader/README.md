# Map Loader · 地图导入与房主快照

## 先用一张图跑通 · First map

1. 用浏览器打开 [room-editor.html](../RatLab.Rooms/Editor/room-editor.html)，默认图是[地窖双廊](../../examples/CellarSplit/README.md)。点「试守样例」查看绕路。自己改图时用「试守」，检查通过后导出 `Practice.room`，再导入核对。
2. 仅房主备份旧图，把新图放在游戏目录下的 `BepInEx/config/RatLab/Layouts/Practice.room`。全员安装同版完整包，2～4 人选原版餐厅对抗，含一名真人厨师。
3. 房主在大厅选 **F8 → 地图 → 餐厅布局 → 房主自带图**。开局后核对服务铃在 E1、水槽在 D4。缺图或校验失败时回到原版餐厅。换图请在下一局开始前替换文件。

Open the [offline editor](../RatLab.Rooms/Editor/room-editor.html) in a browser. It starts on [Cellar Split](../../examples/CellarSplit/README.md). Check an edited layout with **Guard test**, export `Practice.room` and import the download to confirm. Only the host needs to back up and replace `BepInEx/config/RatLab/Layouts/Practice.room` under the game folder. Install the same full package on every PC. Choose Restaurant Versus for 2–4 players with one human chef. The host selects **F8 → Maps → Restaurant layout → Host drawing** in the lobby. On the sample map, check the bell at E1 and sink at D4. Missing or invalid files leave the original restaurant in place. Replace the file before the next round to switch maps.

## 作者接口

完整包提供 `RatLab.API.dll` 和 `RatLab.MapLoader.dll`。插件引用这两个同版程序集，声明 `[BepInDependency(Panel.Id, Panel.Version)]` 和 `[BepInDependency(Map.Id, Map.Version)]`。[Rooms](../RatLab.Rooms/README.md) 负责读图、建场和联机确认。导入只保存图纸，房主仍需选图。

### 校验与导入

[RoomFile](RoomFile.cs) 和 [RoomLayout](RoomLayout.cs) 可离线使用。以下调用见[完整示例](../../examples/CellarSplit/CellarSplitImporter.cs)。`Paths.ConfigPath` 指向 BepInEx 的 config 目录。

~~~csharp
if (RoomFile.TryImportHostMap(sourcePath, Paths.ConfigPath, out var result, out var error))
{
    var map = result.Layout;
    var route = map.FindShortestRoute(RoomLayout.NestCell, map.ValveCell);
    Debug.Log($"Nest to sink in {route.Count - 1} moves");
}
else
{
    Debug.LogWarning($"{error.Code} at line {error.Line} — {error.Message}");
}
~~~

- 只验图可调用 `TryLoadFile(path, out layout, out error)`、`TryParse(text, name, out layout, out error)` 或 `TryParseBytes(bytes, name, out layout, out error)`。文件使用 `RatLab.Rooms/1` 格式，UTF-8，最多 1024 字节。名称为 1～48 位 ASCII 字母、数字、下划线或短横线，避开 Windows 设备名。
- 内嵌图纸用 `TryImportHostMapBytes(bytes, name, Paths.ConfigPath, out result, out error)`。两个导入方法都先校验，默认拒绝覆盖。房主明确同意后才传 `overwrite: true`。成功时可查 `DestinationPath` 和 `OverwroteExisting`，失败时用 `Code`、`Line`、`Field` 定位。不要把本机路径发到联机面板。
- 生成器可用 `TryValidateLayout` 校验 24 格和 38 条共边。鼠从 A2、厨师从 F3 都要能到达每一格。至少留一个鼠洞。任一厨门被守住时，鼠在铃、水槽和笼子中至少还能到达两处。`FindShortestRoute` 返回包含起终点的格子，传 `chefOnly: true` 可排除鼠洞。

### 快照与日志

[Map](Map.cs) 只在房主普通对抗中观察场景。在 Unity 主线程订阅 `Map.Changed` 后读一次 `Map.Current`，销毁时退订。客机、场景未就绪或无效对局读到 `null`。收到清空事件时丢弃旧局缓存。

[MapSnapshot](MapSnapshot.cs) 包含本机局号、关卡、场景和笼位。`Goals` 列出最多两项已揭晓且未完成的任务。`Landmarks` 和 `Interactables` 是采样时的地点与交互物。任务、星级和笼位变化在帧末合并，移动机关后可请求 `Map.RequestRefresh()`。返回 `true` 代表请求已受理。

按[构建说明](../../docs/maintenance.md)准备依赖，从仓库根目录编译[日志示例](Example/MapNotes.cs)。

~~~powershell
dotnet build extensions/RatLab.MapLoader/Example -c Release
~~~

关闭测试副本后，将该项目 `bin/Release/netstandard2.1/RatLab.MapNotes.dll` 放到 `BepInEx/plugins/`。只撤下示例时移走 `RatLab.MapNotes.dll`，保留完整包依赖。两端安装示例后，可用[日志检查脚本](Example/Check-MapNotes.ps1)核对房主快照、回大厅清空和客机仅有加载行。[生命周期测试](../../tests/RatLab.Tests/Transport/MapLifecycleTests.cs)覆盖重开与退订，实物位置仍需对照游戏。
