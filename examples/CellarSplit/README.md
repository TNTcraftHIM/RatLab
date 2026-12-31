# 地窖双廊 · Cellar Split

[Practice.room](Practice.room) · `RatLab.Rooms/1` · UTF-8 · 174 字节 / bytes · [离线编辑器 / Offline editor](../../extensions/RatLab.Rooms/Editor/room-editor.html) · [离线校验 / Offline check](check.cjs) · [导入插件示例 / Importer plugin](CellarSplitImporter.cs)

## 布局思路与核验路线 · Layout & verified routes

服务铃在东北 **E1**（C 区），水槽在南中 **D4**（H 区），鼠窝固定 **A2**（D 区），鼠笼固定 **F3**（F 区）。四间直廊（`C`、`D`、`F`、`H`）包住外框，四间折廊（`A`、`B`、`E`、`G`）在中央切出上下两条分流地窖廊与 4 处鼠洞（`B2-C2`、`D2-D3`、`C3-D3`、`E1-E2`）。厨师守任一扇门时，三处关键目标依然全部可达。

The bell sits northeast at **E1** (room C) and the sink valve sits south-center at **D4** (room H), with fixed anchors Nest **A2** (room D) and Cage **F3** (room F). Four straight galleries (`C`, `D`, `F`, `H`) frame four interlocking corner vaults (`A`, `B`, `E`, `G`) linked by 4 rat holes (`B2-C2`, `D2-D3`, `C3-D3`, `E1-E2`). Guarding any single door still leaves all three objectives reachable.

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
  . 同房连通 / open   d 厨门 / door (13)   h 鼠洞 / hole (4)   |/+-- 封墙 / wall (5)
```

| 路段 / Leg | 格子 / Cells | 步数 / Steps | 说明 / Notes |
| --- | --- | ---: | --- |
| 鼠窝→水槽（南廊绕行） / Nest → Valve (South) | A2 → A3 → A4 → B4 → C4 → D4 | 5 | 零鼠洞安全南线 / Hole-free south perimeter |
| 鼠窝→水槽（中洞直切） / Nest → Valve (Center) | A2 → B2 → C2 → D2 → D3 → D4 | 5 | 经 `B2-C2`、`D2-D3` 两洞，与南线完全不重格 / 2 holes, vertex-disjoint from south |
| 鼠窝→铃（北洞近路） / Nest → Bell (North) | A2 → B2 → C2 → C1 → D1 → E1 | 5 | 经 `B2-C2` 省两步；若厨师抢守 `C1-D1` 需改绕中窖 / Saves 2 steps; `C1-D1` guard forces detour |
| 鼠窝→铃（中窖绕行） / Nest → Bell (Center bypass) | A2 → B2 → C2 → D2 → D3 → E3 → E2 → E1 | 7 | 连穿 `B2-C2`、`D2-D3`、`E1-E2` 避开北门 `C1-D1` / 3 holes bypassing guarded `C1-D1` |
| 鼠窝→铃（南中绕行） / Nest → Bell (South-Mid) | A2 → A3 → B3 → C3 → D3 → E3 → E2 → E1 | 7 | 经 `C3-D3`、`E1-E2`，与北线完全不重格 / 2 holes, vertex-disjoint from north |
| 水槽→铃（中窖速达） / Valve → Bell (Vault) | D4 → D3 → E3 → E2 → E1 | 4 | 经 `E1-E2` 省两步；厨师抢守 `D3-D4` 可逼鼠改道 / 1 hole; guarding `D3-D4` adds +2 steps |
| 铃→水槽（东笼贴行） / Bell → Valve (East) | E1 → F1 → F2 → F3 → F4 → E4 → D4 | 6 | 贴笼高速绕回，与中窖、西廊均不重格 / Fast risky cage-side return, disjoint |
| 铃→水槽（西廊稳绕） / Bell → Valve (West) | E1 → D1 → C1 → C2 → C3 → B3 → B4 → C4 → D4 | 8 | 远离鼠笼的纯门安全回程 / Safe door-only west return, disjoint |
| 厨师送笼（铃 / 水槽） / Chef Cage → Bell / Valve | F3 → F2 → F1 → E1 / F3 → E3 → D3 → D4 | 3 | 全程厨门，零鼠洞依赖 / Door-only patrol and carry |
| 厨师送笼（鼠窝南线） / Chef Cage → Nest (South) | F3 → F4 → E4 → D4 → C4 → B4 → A4 → A3 → A2 | 8 | 全图 24 格均无鼠洞依赖 / All 24 cells door-reachable |

在仓库根目录执行 `node examples/CellarSplit/check.cjs` 可调用[离线编辑器](../../extensions/RatLab.Rooms/Editor/room-editor.html)内置解析器复核全部规则、路线与守门结果。

Run `node examples/CellarSplit/check.cjs` from the repository root to verify every rule, route, and single-door guard check against the shipping offline editor parser.

## 选图与游玩 · How to select & play

先备份已有的同名 `Practice.room`。单人练习与联机各读一份独立文件。

Back up any existing `Practice.room` first. Solo practice and multiplayer read separate copies.

- **单人练习 / Solo practice** — 把 [Practice.room](Practice.room) 放到练习副本的 `Layouts/Practice.room`。打开 **进入练习房**，选择 **拼房与自制 → 自制地图**（English: **Custom maps → Your map**）。已在练习房内时，按 **H** 打开菜单重选「自制地图」即可重新读图。
- **2～4 人联机 / Multiplayer** — 全员安装同版六插件完整包，选原版餐厅真人单厨对抗。仅需房主将文件放到游戏目录下的 `BepInEx/config/RatLab/Layouts/Practice.room`。在大厅按 **F8 → 地图与房间**，将「地图来源」设为「自制地图」，「拼房地图」设为「房主自带图」（English: **F8 → Maps & Rooms → Map source: Custom maps → Room map: Host drawing**）。每局开局只读取一次，客机无需复制文件。

## 第三方模组编程导入 · Programmatic import SDK sample

[CellarSplitImporter.cs](CellarSplitImporter.cs) 与 [CellarSplitImporter.csproj](CellarSplitImporter.csproj) 演示外部 BepInEx 插件如何仅依赖 `RatLab.API` 与 `RatLab.MapLoader` 公开接口（详见 [Map Loader 说明](../../extensions/RatLab.MapLoader/README.md)）：

- **绝不自动覆盖旧图 / Never auto-imports**：`Awake` / `OnEnable` 不执行任何写入。只有在房主进入大厅按 **F8 → 地窖双廊示例** 明确点击导入按钮后，才会调用导入接口；「允许覆盖已有 Practice.room」开关默认关闭，已有地图不会被误覆盖。
- **两种导入路径 / Both import APIs**：
  - `RoomFile.TryImportHostMapBytes(...)`：将内嵌资源 `CellarSplit.Practice.room` 校验并写入 `Paths.ConfigPath` 对应的房主目录。
  - `RoomFile.TryImportHostMap(sourcePath, ...)`：导入用户在 `example.cellarsplit.cfg` 中手动指定的本地 `.room` 文件（`[Import] SourceRoomFile`）。
- **结构化反馈与快照订阅 / Structured feedback & snapshots**：面板和日志显示 `RoomImportResult`（SHA-256 前缀与路线长度；完整落地路径仅记本地日志，不同步给客机）或 `RoomImportError`（`Code`、`Line`、`Field`、`Message`），并演示订阅 `Map.Changed` 读取 `GoalSnapshot`、`LandmarkSnapshot`、`InteractableSnapshot` 及在 `OnDestroy()` 中退订。

将本目录单独复制到仓库外，指向已装好完整包的测试副本即可编译（请勿在运行游戏时直接改动正式目录）：

```powershell
dotnet build ./CellarSplitImporter.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
```

## 分发范围 · Distribution scope

`examples/CellarSplit/` 仅作为仓库内的独立样例地图与 Map Loader SDK 参考保留，**不会**随核心六插件发布包自动安装或写入游戏配置目录，因此绝不会覆盖房主已有的 `Practice.room`。

`examples/CellarSplit/` ships in the repository solely as a standalone sample map and Map Loader SDK reference. It is **not** auto-installed into the core six-plugin package and will never overwrite a host's existing `Practice.room`.
