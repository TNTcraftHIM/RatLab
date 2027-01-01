# 地窖双廊 · Cellar Split

[下载图纸 / Drawing](Practice.room) · [离线编辑器 / Offline editor](../../extensions/RatLab.Rooms/Editor/room-editor.html) · [导入示例 / Importer](CellarSplitImporter.cs) · [Map Loader API](../../extensions/RatLab.MapLoader/README.md)

## 画图、验图、开局

1. **制图**。打开上方「离线编辑器」链接，点 **Download raw file** 下载 `room-editor.html`。用浏览器打开这个文件，默认就是地窖双廊。想直接试玩就用原图。要改图，点格心涂房区，点两区间的共边切换厨门、鼠洞或墙。
2. **验证**。点「试守样例」，看守住 C1–D1 后，鼠从 A2 到 E1 的路线由 5 步变成 7 步。编辑自己的图时用「试守」保留改动。布局检查通过后点「导出 Practice.room」，再用「导入地图」读回核对。
3. **导入**。仅房主需要文件。先备份旧图，再把下载的图放到游戏目录下的 `BepInEx/config/RatLab/Layouts/Practice.room`。缺目录就新建，去掉浏览器添加的 (1) 或 .txt 后缀。
4. **试玩**。全员安装同版完整包，选原版餐厅对抗，2～4 人含一名真人厨师。房主在大厅选 **F8 → 地图 → 餐厅布局 → 房主自带图**。本局不分职业。鼠要连续敲响服务铃、让水槽溢水，顺序不限。换图在下一局生效。

## Draw, check and play

1. **Draw.** Follow the **Offline editor** link above and click **Download raw file**. Open the downloaded `room-editor.html` in a browser. Cellar Split opens by default. Play it as drawn or paint a zone by clicking a cell. Click a shared border to cycle through a door, rat hole and wall.
2. **Check.** Click **Test sample**. Guarding C1–D1 changes the run from A2 to E1 from five moves to seven. Use **Guard test** for your own edits. Once the checks pass, click **Export Practice.room** and reopen the download with **Import map**.
3. **Import.** Only the host needs the file. Back up the old drawing and save the new one as `BepInEx/config/RatLab/Layouts/Practice.room` under the game folder. Create missing folders and remove extra suffixes such as (1) or .txt.
4. **Play.** Install the same full package on every PC. Choose Restaurant Versus with 2–4 players including one human chef. In the lobby the host selects **F8 → Maps → Restaurant layout → Host drawing**. There are no roles this round. Ring the bell repeatedly and overflow the sink in either order. File changes apply next round.

| 试走路线 / Route to try | 格子 / Cells |
| --- | --- |
| 鼠窝到服务铃 / Nest to bell | A2 → B2 → C2 → C1 → D1 → E1 |
| 绕过 C1–D1 / Detour | A2 → B2 → C2 → D2 → D3 → E3 → E2 → E1 |
| 鼠窝到水槽 / Nest to sink | A2 → A3 → A4 → B4 → C4 → D4 |
| 厨师送笼 / Chef carrying a rat | D4 → D3 → E3 → F3 |

在仓库根目录运行 `node examples/CellarSplit/check.cjs`，核对图纸、双角色通行与守门路线。跳跃、碰撞和联机同步需在游戏里试。

From the repository root run `node examples/CellarSplit/check.cjs` to verify the drawing, both sides’ routes and guarded doors. Test jumps, collisions and synchronization in game.

## 可选的导入插件 · Optional importer plugin

普通试玩只需图纸。开发者可将本目录复制到仓库外，在该目录中指定已安装完整包的测试副本，编译[示例项目](CellarSplitImporter.csproj)。

The drawing alone is enough to play. To build the optional plugin, copy this directory outside the repository. From that copy, point the project at a test installation with the full package.

~~~powershell
dotnet build ./CellarSplitImporter.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
~~~

关闭测试副本，将 `bin/Release/netstandard2.1/Example.CellarSplit.dll` 复制到其 `BepInEx/plugins/`。启动后由房主在 **F8 → 更多 → 地窖双廊示例** 点「导入内置样例」。也可在 `BepInEx/config/example.cellarsplit.cfg` 的 `[Import]` 下填写 `SourceRoomFile`，再点「导入指定的 .room 文件」。启动不写图，覆盖默认关闭。导入后仍需按上面的步骤选图。

Close the test copy and put `bin/Release/netstandard2.1/Example.CellarSplit.dll` in its `BepInEx/plugins/`. The host opens **F8 → More → Cellar Split sample** and clicks **Import bundled sample**. To import another file, set `SourceRoomFile` under `[Import]` in `BepInEx/config/example.cellarsplit.cfg` and click **Import selected .room file**. Startup leaves drawings untouched. Overwrite is off by default. Select the map separately as described above.
