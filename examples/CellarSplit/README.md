# 地窖双廊 · Cellar Split

[Practice.room](Practice.room) · `RatLab.Rooms/1` · UTF-8 · 174 字节 / bytes · [离线编辑器 / Offline editor](../../extensions/RatLab.Rooms/Editor/room-editor.html) · [离线校验 / Offline check](check.cjs) · [导入插件示例 / Importer plugin](CellarSplitImporter.cs) · [双语词表 / Bilingual copy](Text/cellarsplit.tsv)

在 GitHub 打开 Practice.room 或编辑器的页面，点右上角的 Download raw file 下载。编辑器下载后用浏览器打开。

On GitHub, open the page for Practice.room or the editor and press “Download raw file” at the top right. Open the downloaded editor in a browser.

## 布局思路与核验路线 · Layout & verified routes

服务铃在东北角 **E1**（C 区），水槽在南侧中间 **D4**（H 区），鼠窝固定在 **A2**（D 区），鼠笼固定在 **F3**（F 区）。四间直走廊（`C`、`D`、`F`、`H`）围住外圈，四间拐角房（`A`、`B`、`E`、`G`）在中间分成上下两条通道，并配有 4 处鼠洞（`B2-C2`、`D2-D3`、`C3-D3`、`E1-E2`）。就算厨师堵住任意一扇门，老鼠依然能到达全部目标。

The bell sits northeast at **E1** (room C) and the sink valve sits south-center at **D4** (room H), with fixed anchors Nest **A2** (room D) and Cage **F3** (room F). Four straight hallways (`C`, `D`, `F`, `H`) frame four interlocking L-shaped rooms (`A`, `B`, `E`, `G`) split into upper and lower central passages with 4 rat holes (`B2-C2`, `D2-D3`, `C3-D3`, `E1-E2`). Guarding any single door still leaves all three objectives reachable.

```text
     A      B      C      D      E      F
  +------+------+------+------+------+------+
1 |  A   .  A   |  B   d  C   .  C*  .  C   |   C* = 服务铃 / Bell (E1)
  +--d---+      |      +------+--h---+--d---+
2 |  D@  d  A   h  B   .  B   |  E   d  F   |   D@ = 鼠窝 / Nest (A2)
  |      +--d---+--d---+--h---+      |      |
3 |  D   d  G   .  G   h  E   .  E   d  F#  |   F# = 鼠笼 / Cage (F3)
  |      |      +------+--d---+------+      |
4 |  D   d  G   d  H   .  H$  .  H   d  F   |   H$ = 水槽 / Valve (D4)
  +------+------+------+------+------+------+
  . 同房连通 / open   d 房门 / door (13)   h 鼠洞 / hole (4)   |/+-- 墙壁 / wall (5)
```

| 路段 / Leg | 格子 / Cells | 步数 / Steps | 说明 / Notes |
| --- | --- | ---: | --- |
| 鼠窝 → 水槽（南侧外圈） / Nest → Valve (South outer) | A2 → A3 → A4 → B4 → C4 → D4 | 5 | 全程走房门，不经过鼠洞 / Doors only, no rat holes |
| 鼠窝 → 水槽（中路穿洞） / Nest → Valve (Center holes) | A2 → B2 → C2 → D2 → D3 → D4 | 5 | 经 `B2-C2`、`D2-D3` 两处鼠洞，中途与南线不重合 / Uses 2 rat holes; shares no mid-route cells with south |
| 鼠窝 → 服务铃（北侧近路） / Nest → Bell (North shortcut) | A2 → B2 → C2 → C1 → D1 → E1 | 5 | 经 `B2-C2` 少走 2 步；厨师守住 `C1-D1` 时改走中间通道 / Saves 2 steps; detour through center if `C1-D1` is guarded |
| 鼠窝 → 服务铃（中路绕行） / Nest → Bell (Center bypass) | A2 → B2 → C2 → D2 → D3 → E3 → E2 → E1 | 7 | 连穿 `B2-C2`、`D2-D3`、`E1-E2`，绕开北侧房门 `C1-D1` / Uses 3 rat holes to bypass a guarded `C1-D1` |
| 鼠窝 → 服务铃（偏南绕行） / Nest → Bell (Lower-mid bypass) | A2 → A3 → B3 → C3 → D3 → E3 → E2 → E1 | 7 | 经 `C3-D3`、`E1-E2`，中途与北线不重合 / Uses 2 rat holes; shares no mid-route cells with north |
| 水槽 → 服务铃（中路近道） / Valve → Bell (Center shortcut) | D4 → D3 → E3 → E2 → E1 | 4 | 经 `E1-E2` 少走 2 步；厨师守住 `D3-D4` 会迫使老鼠多绕 2 步 / Uses 1 rat hole; guarding `D3-D4` adds 2 steps |
| 服务铃 → 水槽（东侧贴笼） / Bell → Valve (East cage-side) | E1 → F1 → F2 → F3 → F4 → E4 → D4 | 6 | 贴近鼠笼的短回程，中途与中路、西路不重合 / Shorter, riskier return past the cage; disjoint from center and west |
| 服务铃 → 水槽（西侧绕远） / Bell → Valve (West outer) | E1 → D1 → C1 → C2 → C3 → B3 → B4 → C4 → D4 | 8 | 远离鼠笼、全程走房门的稳妥回程，与另两条路不重合 / Safer door-only west return away from the cage; disjoint |
| 厨师巡逻与送笼（服务铃 / 水槽） / Chef Cage → Bell / Valve | F3 → F2 → F1 → E1 / F3 → E3 → D3 → D4 | 3 | 全程走房门，不经过鼠洞 / Doors only, no rat holes |
| 厨师巡逻与送笼（鼠窝南线） / Chef Cage → Nest (South) | F3 → F4 → E4 → D4 → C4 → B4 → A4 → A3 → A2 | 8 | 全图 24 格都能只靠房门到达 / All 24 cells reachable through doors |

在仓库根目录执行 `node examples/CellarSplit/check.cjs` 可调用[离线编辑器](../../extensions/RatLab.Rooms/Editor/room-editor.html)内置解析器复核全部规则、路线与守门结果。

Run `node examples/CellarSplit/check.cjs` from the repository root to verify every rule, route, and single-door guard check against the shipping offline editor parser.

## 选图与游玩 · How to select & play

先备份已有的同名 `Practice.room`。单人练习与联机各读一份独立文件。

Back up any existing `Practice.room` first. Solo practice and multiplayer read separate copies.

- **单人练习 / Solo practice** — 把 [Practice.room](Practice.room) 放到练习副本的 `Layouts/Practice.room`。打开 **进入练习房**，选择 **拼房与自制 → 自制地图**（English: **Custom maps → Your map**）。已在练习房内时，按 **H** 打开菜单重选「自制地图」即可重新读图。
- **2～4 人联机 / Multiplayer** — 全员安装同版六插件完整包，选原版餐厅真人单厨对抗。仅需房主将文件放到游戏目录下的 `BepInEx/config/RatLab/Layouts/Practice.room`。在大厅按 **F8 → 地图**，将「地图来源」设为「自制地图」，「拼房地图」设为「房主自带图」（English: **F8 → Maps → Map source: Custom maps → Room map: Host drawing**）。每局开局只读取一次，客机无需复制文件。

## 第三方模组编程导入 · Programmatic import SDK sample

[CellarSplitImporter.cs](CellarSplitImporter.cs) 与 [CellarSplitImporter.csproj](CellarSplitImporter.csproj) 演示外部 BepInEx 插件如何仅依赖 `RatLab.API` 与包含 `RoomFile` 的新版 `RatLab.MapLoader.dll`（v56 及以上，**不兼容**不含 `RoomFile` 的 v55 及更早 DLL；详见 [Map Loader 说明](../../extensions/RatLab.MapLoader/README.md)）：

- **启动不改旧图 / Never auto-writes `Practice.room`**：BepInEx 启动插件时会按惯例自动生成本插件自己的配置文件 `example.cellarsplit.cfg`（保存开关与可选路径），但 `Awake` / `OnEnable` 绝不会写入或覆盖 `BepInEx/config/RatLab/Layouts/Practice.room`。只有在房主进入大厅按 **F8 → 更多 → 地窖双廊示例**（English: **F8 → More → Cellar Split sample**）明确点击导入按钮后，才会调用导入接口；「允许覆盖已有 Practice.room」开关也默认关闭，且两个导入接口本身都默认 `overwrite = false`。
- **两种导入路径 / Both import APIs**：
  - `RoomFile.TryImportHostMapBytes(bytes, name, bepInExConfigRoot, out result, out error, overwrite = false)`：将内嵌资源 `CellarSplit.Practice.room` 校验并写入 `Paths.ConfigPath` 对应的房主目录；默认 `overwrite = false`，已有 `Practice.room` 时不覆盖，除非显式传入 `overwrite: true`。
  - `RoomFile.TryImportHostMap(sourcePath, bepInExConfigRoot, out result, out error, overwrite = false)`：导入用户在 `example.cellarsplit.cfg` 中手动指定的本地 `.room` 文件（`[Import] SourceRoomFile`），同样默认 `overwrite = false`。
- **双语词表接入 / Bilingual `TextTable`**：插件使用 `new TextTable(typeof(CellarSplitImporter), "cellarsplit")` 并通过 `Panel.RegisterOptions(Id, Copy, "menu.title", DrawOptions, versusOnly: false)` 注册页面。因为 `TextTable` 按固定资源名 `RatLab.<name>.tsv` 查找嵌入式词表，所以 [CellarSplitImporter.csproj](CellarSplitImporter.csproj) 中声明了 `<EmbeddedResource Include="Text/cellarsplit.tsv" LogicalName="RatLab.cellarsplit.tsv" />`（复制出仓库单独编译时仍可自包含打包，详见 [双语词表](Text/cellarsplit.tsv) 与 [文本与翻译](../../docs/localization.md#给扩展作者的最小例子)）。
- **结构化反馈与快照订阅 / Structured feedback & snapshots**：`RoomImportResult` 返回 `Layout`、`SourcePath`、`DestinationPath` 与 `OverwroteExisting`，插件直接调用 `result.Layout.FindShortestRoute(RoomLayout.NestCell, result.Layout.ValveCell)` 与 `result.Layout.FindShortestRoute(result.Layout.ValveCell, result.Layout.BellCell)` 计算路线格数；失败时，会同步给客机的面板说明仅显示按 `RoomImportError.Code` 映射出的本地化原因（及有行号时的行号），不会把裸枚举名、私有路径或 `error.Message` 发进同步面板，完整的 `error.Code`、`error.Message` 与落盘信息仅保留在房主本地日志中。同时演示订阅 `Map.Changed` 读取 `GoalSnapshot`、`LandmarkSnapshot`、`InteractableSnapshot` 及在 `OnDestroy()` 中退订。

将本目录单独复制到仓库外，指向已装好包含 `RoomFile` 的新版 `RatLab.MapLoader.dll` 与 `RatLab.API.dll` 的测试副本即可编译（请勿在运行游戏时直接改动正式目录）：

```powershell
dotnet build ./CellarSplitImporter.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
```

## 分发范围 · Distribution scope

`examples/CellarSplit/` 仅作为仓库内的独立样例地图与 Map Loader SDK 参考保留，**不会**随核心六插件发布包自动安装或写入游戏配置目录，因此绝不会覆盖房主已有的 `Practice.room`。

`examples/CellarSplit/` ships in the repository solely as a standalone sample map and Map Loader SDK reference. It is **not** auto-installed into the core six-plugin package and will never overwrite a host's existing `Practice.room`.
