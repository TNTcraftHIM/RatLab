# 用 Tiled 画一张自定义挑战地图

在 Rat Lab 的**自制地图**中，你可以用 6 × 4 格重新安排八个房区。挑战供 2～4 人游玩，含一名真人厨师。两项任务是连续敲响服务铃和让厨房水槽溢水。

试着用一个鼠洞改变追逐路线。用 Tiled 打开[折返廊](Switchback.tmj)，在 Holes 层删除 B2 和 C2 之间的点 (192, 144)，另存副本。把原图和副本依次导入离线编辑器，点「试守」，目标选服务铃，守门选 D1–E1。无人守门时，两张图都只要 6 步。这个门被守住后，原图仍需 6 步，封洞的副本要走 8 步。

[离线编辑器](../room-editor.html)和下面的 `.tmj` 样例都要先下载。在 GitHub 打开它们的页面，点右上角的 Download raw file。编辑器下载后用浏览器打开。

## 从编辑到游戏

1. 用浏览器打开离线编辑器，点「导出 Tiled .tmj」，或直接用 Tiled 打开下面的样例。无需图集或项目文件。
2. 在 Tiled 设置里将精细网格设为每格 2 份，在「视图 → 吸附」中启用「吸附到精细网格」。点和矩形就能落在整格或半格位置。[Tiled 网格设置](https://doc.mapeditor.org/en/stable/manual/preferences/)
3. 用「选择对象」移动矩形或点，用「插入点」添加通道。右键菜单可以将选中的对象移到另一对象层。不要给矩形和通道起名字。[Tiled 对象操作](https://doc.mapeditor.org/en/stable/manual/objects/)
4. 保存为 .tmj，在离线编辑器中点「导入地图」。通行检查失败时，页面会保留此前的地图。更正提示中的格子或图层后重新导入。
5. 点「导出 Practice.room」。若浏览器加了 (1) 等后缀，改回 `Practice.room`。先备份原图，再按下表选择目录。Tiled 的 `.tmj` 需要先转换，游戏不直接读取。

| 用途 | 谁放文件 | 相对路径 |
| --- | --- | --- |
| 单人试图 | 在独立练习副本里放图，从该副本的 `Rat Game.exe` 所在目录算起 | `Layouts/Practice.room` |
| 组队带图 | 只有房主把本局要用的一张图放进联机游戏目录。目录不存在时可以新建 | `BepInEx/config/RatLab/Layouts/Practice.room` |

**单人试图**时，双击“进入练习房”，选“拼房与自制 → 自制地图”。替换图纸后，按 **H** 打开菜单，再选一次“自制地图”读图。按 **R** 重练已载入的地图，按 **G** 换随机图。

**组队**时，全员安装同一份完整包。房主选择原版餐厅对抗，在大厅按 **F8 → 模组状态**，逐人核对六个插件的版本。

1. 在大厅按 **F8 → 地图与房间 → 地图来源**，选“自制地图”。
2. 将“拼房地图”设为“房主自带图”。客机无需复制文件或重复选图。房主每局开始时读一次，替换文件在下一局生效。

进入挑战后，本局暂停“职业对抗”和“任务异化”，切回餐厅后沿用原设置。缺图、坏图或未收到全员确认时保留原版餐厅，按原预设开局。

也可以先导入已有 .room，再导出 .tmj 继续改。社区分享时可同时给出可编辑的 .tmj 和已经核对的 .room，玩家无需安装 Tiled。

## 五张样例

传菜窗和分席厅是外置手绘图。其余三张是内置图，可直接在插件菜单选原图。五张地图只要改过，都需使用“房主自带图”来玩修改版。

| 地图 | 服务铃 | 水阀 | 厨门 | 鼠洞 | 适合试的改动 |
| --- | --- | --- | ---: | ---: | --- |
| [传菜窗 ScreenedHatch](ScreenedHatch.tmj) | E1 | D4 | 14 | 1 | 在编辑器的样例里选「传菜窗」，点「试守样例」。从水槽去铃，守 D3–D4 后要从 4 步绕到 6 步 |
| [分席厅 SplitDining](SplitDining.tmj) | F1 | D4 | 15 | 2 | 在编辑器的样例里选「分席厅」，点「试守样例」。守 C2–D2 后，鼠从窝到铃从 6 步增加至 8 步，改选水槽仍为 5 步 |
| [双闸回廊 Twin Locks](TwinLocks.tmj) | E1 | E4 | 13 | 3 | 封住 E1–E2 的洞，试守 C1–D1。鼠到铃的最短路从 5 步增至 7 步 |
| [码头 Quayside](Quayside.tmj) | F1 | D4 | 12 | 3 | 改 B3–C3，观察中央通道 |
| [折返廊 Switchback](Switchback.tmj) | F1 | E4 | 13 | 4 | B2 向东、向南各有鼠洞。把向东的 B2–C2 改成厨门，厨师从 F3 到 A2 最短路从 8 步变成 6 步 |

## 对象层约定

地图采用 Tiled 的有限正交网格，6 列、4 行。A1 在左上，F4 在右下。坐标从左向右、从上向下增加。对应游戏世界，向右增加 X，向下减小 Z。Tiled 的矩形位置取左上角，点位置取点自身，均以像素表示。[Tiled 图层及坐标](https://doc.mapeditor.org/en/stable/manual/layers/) · [Tiled 官方对象文档](https://github.com/mapeditor/tiled/blob/master/docs/manual/objects.rst)

| 图层 | 对象 | 位置和作用 |
| --- | --- | --- |
| A 到 H，每个字母一个图层 | 每层三个一格大的无名矩形 | 刚好覆盖全部 24 格。每区三个格子通过共边相连，整张图要同时有直廊和折廊 |
| Doors | 无名点 | 只能放在两个不同房区的共边中点。厨师和鼠都可以通过 |
| Holes | 无名点 | 同样放在共边中点，只有鼠能通过。至少保留一个 |
| Stations | 命名点 | Bell 在 E1 或 F1，Valve 在 D4 或 E4。Nest 固定 A2，Cage 固定 F3。后两个标记可以省略 |

同区相邻格自动敞开，跨区共边没有点就封墙。每条边最多一个点。分区字母与格子坐标含义不同，例如双闸回廊的 E1 属于 C 区。

默认每格 128 像素。双闸回廊的 E1 矩形左上角是 (512, 0)，铃在 (576, 64)，E1–E2 的洞在 (576, 128)，B1–C1 的门在 (256, 64)。折返廊独立使用 96 像素网格，它的服务铃 F1 在 (528, 48)。不要把一种格宽的坐标直接套到另一张图。

## 文件范围

导入要求 UTF-8 编码、最多 64 KiB、1.x 字符串格式版本的 Tiled JSON 地图。每格是边长 2～4096 的偶数像素正方形。使用上述 11 个对象层，图层名和点名区分大小写。保留图层和对象可见，取消图层偏移、视差变化和对象旋转。对象与图层分别使用唯一正整数编号。建议从样例或编辑器导出的模板开始。[Tiled JSON 格式](https://doc.mapeditor.org/en/stable/reference/json-map-format/) · [官方格式源文档](https://github.com/mapeditor/tiled/blob/master/docs/reference/json-map-format.rst)

其他 Tiled 地图需要先整理为上述子集。转换器不加载图片、模板、瓦片集、脚本或外部文件。瓦片层、图像层、组、额外对象形状、自定义属性、类、编辑器导出目标和不认识的字段会触发错误。只在页面选择自己要读的文件即可。来自社区的地图可先在离线编辑器检查，再重新导出标准模板。

往返保留 24 格房号、38 条共边的通道类型和任务位置。重新导出时统一为 128 像素网格，颜色、图层顺序、对象编号、缩进和门洞列出顺序可能改变。生成的 .room 仍受原有 1024 字节限制。二维检查覆盖鼠厨全图连通、单门防守和任务位置，实际跳跃和碰撞要在练习场确认。

## English quick start

Open one of the five .tmj examples in Tiled. Set fine grid divisions to 2 and enable View → Snapping → Snap to Fine Grid. In Switchback, delete the point at (192, 144) on the Holes layer. Save a copy as .tmj. To get the [offline editor](../room-editor.html) or a sample, open its page on GitHub and press “Download raw file” at the top right. Open the editor in a browser, click **Import map**, then **Guard test**. The editor starts in your browser's language, with a switch at the top. With D1–E1 guarded, the shortest run to the bell now takes eight moves instead of six.

Click **Export Practice.room** to download the game file. Keep a backup of your current map. **Export Tiled .tmj** creates an editable template from any valid .room file.

**Solo practice.** Save the map as `Layouts/Practice.room` in the separate practice copy. Double-click the practice shortcut, **进入练习房**, and choose **Custom maps → Your map**. After replacing the file, press **H** and select **Your map** again. Press **R** to restart the loaded map or **G** for a random layout.

**Multiplayer.** Everyone installs the same full package. Only the host needs to save the file at `BepInEx/config/RatLab/Layouts/Practice.room` in the multiplayer game folder. Choose Restaurant Versus for 2–4 players, including one human chef. In the lobby, open **F8 → Mod status** and check all six plugin versions for each player. Under **Maps & Rooms**, set **Map source** to **Custom maps** and **Room map** to **Host drawing**. Replacing the file takes effect next round.

**Versus roles** and **Task variants** pause automatically during the challenge. Returning to the restaurant restores your settings. If the file is missing or invalid, or a player fails to confirm the map, the round uses the original restaurant and its saved settings.

Use a finite orthogonal 6 × 4 map with square tiles. Place three unnamed one-tile rectangles on each layer A through H. Put unnamed points at shared edge midpoints on Doors or Holes. Use the Stations layer for Bell, Valve and the optional fixed Nest and Cage markers. Tile A1 is at the top left. The vertical coordinate increases downwards. Tiled uses pixel positions for this orientation. A 128-pixel tile puts E1 at (576, 64) and the E1–E2 boundary at (576, 128).

This small Tiled JSON subset supports the examples above. Keep all eleven layers visible. Use no tilesets, templates, images, custom properties, scripts, rotations or offsets. Files must be UTF-8 and at most 64 KiB. Conversion preserves gameplay data, with a fresh 128-pixel grid, layer styling and object IDs on export. Both solo and multiplayer require the converted .room file.
