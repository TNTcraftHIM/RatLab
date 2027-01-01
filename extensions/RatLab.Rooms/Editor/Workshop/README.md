# 离线地图工坊

离线原型。当前五插件版不支持自制地图。工坊保留五张样例，供研究 6 × 4 房区、门洞、守门路线与文件转换。导出的 .room 只用于离线校验，无需放进游戏目录。

需要 Node.js 20 或更新版本。无需安装依赖或启动游戏。从仓库根目录执行，最后一个参数改成要创建的新目录。

~~~sh
node extensions/RatLab.Rooms/Editor/verify-room-editor.cjs
node extensions/RatLab.Rooms/Editor/build-workshop.cjs "./.artifacts/地图工坊"
~~~

目标路径已存在时会停止，包括空目录。输出共 18 个文件，打开 `00-从这里开始 Start here.html` 即可使用。

起始页、编辑器和双闸路线卡都从浏览器语言起步，除中文以外用英文，页头可以切换。两份纯文字说明各有中英一份。起始页模板里每句写成 `[[中文 || English]]`，少写一半时生成会失败。两份 `.txt` 和对应的 `.en.txt` 要一起改，[核对脚本](../verify-room-editor.cjs)会比对坐标和菜单名。生成脚本只组装目录，不制作压缩包。

入口模板的五个 `preview` 标记指定样例和说明。地图数据来自 [Layouts](../../Layouts)、[Samples](../Samples) 和 [Tiled](../Tiled)。[生成器](../build-workshop.cjs) 调用[编辑器](../room-editor.html)的模型验证并计算路线，同一绘图函数生成起始页和路线卡的插图。维护时编辑模板或地图原文，再生成新目录。
