# 用 Tiled 改地窖双廊 · Edit Cellar Split in Tiled

1. 用浏览器打开[离线编辑器](../room-editor.html)，点「导出 Tiled .tmj」获取地窖双廊模板。在 GitHub 上请先点 **Download raw file** 下载编辑器。
2. 用 Tiled 打开 `Practice.tmj`。精细网格分 2 份，开启「视图 → 吸附 → 吸附到精细网格」。试着把 Stations 层的 Bell 从 E1 移到 F1 格心，另存为 .tmj。
3. 在离线编辑器点「导入地图」。核对服务铃已在 F1，点「试守」看路线。检查通过后导出 `Practice.room`，再重新导入确认。
4. 全员装同版完整包，选原版餐厅对抗，2～4 人含一名真人厨师。房主先备份旧图，把新图放到游戏目录下的 `BepInEx/config/RatLab/Layouts/Practice.room`，大厅选择 **F8 → 地图 → 餐厅布局 → 房主自带图**。客机无需复制文件。每局开局读一次图。

## 对象层约定

地图采用 Tiled 的有限正交网格，6 列、4 行。A1 在左上，F4 在右下。坐标从左向右、从上向下增加。对应游戏世界，向右增加 X，向下减小 Z。Tiled 的矩形位置取左上角，点位置取点自身，均以像素表示。[Tiled 图层及坐标](https://doc.mapeditor.org/en/stable/manual/layers/) · [Tiled 官方对象文档](https://github.com/mapeditor/tiled/blob/master/docs/manual/objects.rst)

| 图层 | 对象 | 位置和作用 |
| --- | --- | --- |
| A 到 H，每个字母一个图层 | 每层三个一格大的无名矩形 | 刚好覆盖全部 24 格。每区三个格子通过共边相连，整张图要同时有直廊和折廊 |
| Doors | 无名点 | 只能放在两个不同房区的共边中点。厨师和鼠都可以通过 |
| Holes | 无名点 | 同样放在共边中点，只有鼠能通过。至少保留一个 |
| Stations | 命名点 | Bell 在 E1 或 F1，Valve 在 D4 或 E4。Nest 固定 A2，Cage 固定 F3。后两个标记可以省略 |

同区相邻格自动敞开，跨区共边没有点就封墙。每条边最多一个点。分区字母与格子坐标含义不同，例如地窖双廊的 E1 属于 C 区。

默认每格 128 像素。地窖双廊的 E1 矩形左上角是 (512, 0)，铃在 (576, 64)，E1–E2 的洞在 (576, 128)。移到 F1 的铃在 (704, 64)。

## 文件范围

导入要求 UTF-8 编码、最多 64 KiB、1.x 字符串格式版本的 Tiled JSON 地图。每格是边长 2～4096 的偶数像素正方形。使用上述 11 个对象层，图层名和点名区分大小写。保留图层和对象可见，取消图层偏移、视差变化和对象旋转。对象与图层分别使用唯一正整数编号。建议从样例或编辑器导出的模板开始。[Tiled JSON 格式](https://doc.mapeditor.org/en/stable/reference/json-map-format/) · [官方格式源文档](https://github.com/mapeditor/tiled/blob/master/docs/reference/json-map-format.rst)

其他 Tiled 地图需要先整理为上述子集。转换器不加载图片、模板、瓦片集、脚本或外部文件。瓦片层、图像层、组、额外对象形状、自定义属性、类、编辑器导出目标和不认识的字段会触发错误。只在页面选择自己要读的文件即可。来自社区的地图可先在离线编辑器检查，再重新导出标准模板。

往返保留 24 格房号、38 条共边的通道类型和任务位置。重新导出时统一为 128 像素网格，颜色、图层顺序、对象编号、缩进和门洞列出顺序可能改变。生成的 .room 仍受原有 1024 字节限制。二维检查覆盖鼠厨全图连通、单门防守和任务位置，实际跳跃和碰撞要在游戏中确认。

## English quick start

Open the [offline editor](../room-editor.html) in a browser and choose **Export Tiled .tmj**. On GitHub, use **Download raw file** to get the editor. Open `Practice.tmj` in Tiled and snap to a fine grid with two divisions. Move Bell on Stations from E1 to the center of F1 and save a .tmj copy.

Choose **Import map** in the editor. Check the bell at F1, try **Guard test**, export `Practice.room` and reopen it to verify. Only the host backs up and replaces `BepInEx/config/RatLab/Layouts/Practice.room` under the game folder. Install the same full package on every PC, choose Restaurant Versus for 2–4 players including one human chef, then select **F8 → Maps → Restaurant layout → Host drawing**. The host reads the file at the start of each round.

Use a finite orthogonal 6 × 4 map with square tiles. Place three unnamed one-tile rectangles on each layer A through H. Put unnamed points at shared edge midpoints on Doors or Holes. Use the Stations layer for Bell, Valve and the optional fixed Nest and Cage markers. Tile A1 is at the top left. The vertical coordinate increases downwards. Tiled uses pixel positions for this orientation. A 128-pixel tile puts E1 at (576, 64) and the E1–E2 boundary at (576, 128).

Keep all eleven layers visible. Use no tilesets, templates, images, custom properties, scripts, rotations or offsets. Files must be UTF-8 and at most 64 KiB. Conversion preserves gameplay data, with a fresh 128-pixel grid, layer styling and object IDs on export. The game reads the converted .room file.
