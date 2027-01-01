# 离线地图工坊

[编辑器](../room-editor.html)可以独立使用。浏览器打开后默认显示[地窖双廊](../../../../examples/CellarSplit/README.md)。点击「试守样例」了解绕路，点击「绘制」修改。自己的改动用「试守」检查。导出并重新导入 `Practice.room` 核对。

2～4 人使用同版完整包，开原版餐厅对抗，含一名真人厨师。房主备份旧图，再放入 `BepInEx/config/RatLab/Layouts/Practice.room`。大厅选择 **F8 → 地图 → 餐厅布局 → 房主自带图**。客机不用装图。

## 离线验证与生成

使用 Node.js 20 或更新版本，在仓库根目录执行。最后一个参数指定尚不存在的新目录。

~~~sh
node extensions/RatLab.Rooms/Editor/verify-room-editor.cjs examples/CellarSplit/Practice.room
node examples/CellarSplit/check.cjs
node extensions/RatLab.Rooms/Editor/build-workshop.cjs "./.artifacts/地图工坊"
~~~

打开生成目录的 `00-从这里开始 Start here.html`。起始页、编辑器和路线卡可切换中英。工坊从同一份图纸生成可编辑的 Tiled 文件，随附双语纯文字说明。

需要 ZIP 时，从仓库根目录运行 `python -B eng/workshop.py .artifacts/workshop`。[打包脚本](../../../../eng/workshop.py)生成独立的地图工坊 ZIP。其中的房主 ZIP 只有 `BepInEx/config/RatLab/Layouts/Practice.room`。先备份旧图，只解压房主 ZIP 到游戏根目录。
