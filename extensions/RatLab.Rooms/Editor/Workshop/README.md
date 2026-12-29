# 离线地图工坊

工坊用于“自定义地图挑战”，可编辑 6 × 4 的整张地图。全员安装同一份完整包，房主开原版餐厅真人单厨对抗，2–4 人含厨师。在大厅按 **F8 → 地图与房间 → 对局类型**，选“自定义地图挑战”，再从“拼房地图”选择内置图或“房主自带图”。进入挑战后，本局暂停职业对抗和原版任务增强。切回餐厅或选图未通过时，沿用餐厅预设。

需要 Node.js 20 或更新版本。无需安装依赖或启动游戏。从仓库根目录执行，最后一个参数改成要创建的新目录。

~~~sh
node extensions/RatLab.Rooms/Editor/verify-room-editor.cjs
node extensions/RatLab.Rooms/Editor/build-workshop.cjs "./.artifacts/地图工坊"
~~~

目标路径已存在时会停止，包括空目录。输出共 16 个文件，打开 `00-从这里开始.html` 即可使用。脚本只组装目录，不制作压缩包和房主覆盖文件。

需要连同两个房主覆盖包一起分发时，从仓库根目录运行 `python -B eng/workshop.py .artifacts/workshop`。[打包入口](../../../../eng/workshop.py)调用同一生成器，另生成一份地图工坊 ZIP。房主覆盖包都只含 `BepInEx/config/RatLab/Layouts/Practice.room`，不要把整份工坊解压进游戏目录。

入口模板的五个 `preview` 标记指定样例和说明。地图数据来自 [Layouts](../../Layouts)、[Samples](../Samples) 和 [Tiled](../Tiled)。[生成器](../build-workshop.cjs) 调用[编辑器](../room-editor.html)的模型验证并计算路线，同一绘图函数生成起始页和中英文路线卡的插图。维护时编辑模板或地图原文，再生成新目录。
