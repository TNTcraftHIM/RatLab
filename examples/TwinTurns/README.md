# 双折 · Twin Turns

[Practice.room](Practice.room) · `RatLab.Rooms/1` · UTF-8 · 168 字节 / bytes · [English](#english)

供 2～4 人玩的小地图，含一名真人厨师。鼠队要连续敲响服务铃，并让水槽溢水，先做哪件都行。铃和水槽之间左右各有一个鼠洞，老鼠可以从一边去、从另一边回，厨师得猜它走哪边。

<img src="plan.zh-CN.svg" width="480" height="336" alt="双折的平面图。鼠窝在 A2，鼠笼在 F3，服务铃在 E1，水槽在 E4">

## 四条路线

| 谁走 | 路线 | 几步 |
| --- | --- | ---: |
| 鼠从窝去敲铃 | A2 → A1 → B1 → C1 → D1 → E1 | 5 |
| 鼠从窝去开水 | A2 → A3 → A4 → B4 → C4 → D4 → E4 | 6 |
| 鼠从水槽去敲铃，钻左洞 | E4 → D4 → D3 → D2 → D1 → E1 | 5 |
| 鼠敲完铃回水槽，钻右洞 | E1 → F1 → F2 → F3 → F4 → E4 | 5 |

- **两只鼠**可以在鼠窝分开走，一只敲铃，一只开水。
- **一只鼠**先开水，趁水槽蓄水时去敲铃。右洞要经过鼠笼，回去前先看厨师在哪儿。
- **厨师守在中间的 E2–E3 门**时，鼠从水槽往西多走一格，沿 C 列绕到铃，共七步，不用钻洞。
- **厨师**从鼠笼走 F3 → E3 → E2 → D2，可以守住左洞的出口。

步数只算跨格，跳台面、拧水龙头和抓鼠都另外花时间。[网页版路线图](index.html)能切换四种走法。在 GitHub 打开它的页面，点右上角的 Download raw file 下载，再用浏览器打开。

## 载入地图

在 GitHub 打开 [Practice.room](Practice.room) 的页面，点右上角的 Download raw file 下载。先备份同名旧图。练习和联机各读一份文件。

- **单人**　把图放到练习副本的 `Layouts/Practice.room`。双击 **进入练习房**，选 **拼房与自制 → 自制地图**。
- **联机**　全员装同一版的六个插件，选餐厅真人单厨对抗。只需房主把图放到游戏目录下的 `BepInEx/config/RatLab/Layouts/Practice.room`。大厅按 **F8 → 地图与房间**，将「地图来源」设为「自制地图」，「拼房地图」设为「房主自带图」。每局开局读取一次。

## English

A small map for 2–4 players, including one human chef. Ring the service bell repeatedly and overflow the sink, in either order. There is a rat hole on each side between the bell and the sink, so a rat can go up one side and come back down the other. The chef has to guess which.

<img src="plan.svg" width="480" height="336" alt="Floor plan of Twin Turns. Nest at A2, cage at F3, bell at E1, sink at E4">

| Who | Route | Moves |
| --- | --- | ---: |
| Rat, nest to bell | A2 → A1 → B1 → C1 → D1 → E1 | 5 |
| Rat, nest to sink | A2 → A3 → A4 → B4 → C4 → D4 → E4 | 6 |
| Rat, sink to bell through the left hole | E4 → D4 → D3 → D2 → D1 → E1 | 5 |
| Rat, bell to sink through the right hole | E1 → F1 → F2 → F3 → F4 → E4 | 5 |

- **Two rats** can split up at the nest. One rings the bell and the other turns on the tap.
- **A single rat** turns on the tap first and rings the bell while the sink fills. The right hole leads past the cage, so check where the chef is before going back.
- **If the chef watches the middle door at E2–E3**, go one cell farther west from the sink and take column C north to the bell. That takes seven moves and no rat holes.
- **The chef** can go F3 → E3 → E2 → D2 from the cage to guard the exit of the left hole.

Moves count cell crossings only. Jumping, using the tap and grabbing rats take extra time. The [web version of these routes](index.html) lets you switch between them. Open its page on GitHub, press “Download raw file” at the top right, then open the downloaded file in a browser.

### Load the map

Open the [Practice.room](Practice.room) page on GitHub and press “Download raw file” at the top right. Back up any existing file first. Solo practice and multiplayer use separate copies.

- **Solo.** Save the map as `Layouts/Practice.room` in the practice copy. Open **进入练习房** and choose **Custom maps → Your map**.
- **Multiplayer.** Everyone needs the same version of all six plugins. Choose Restaurant Versus with one human chef. Only the host needs the file at `BepInEx/config/RatLab/Layouts/Practice.room` under the game folder. In the lobby, open **F8 → Maps & Rooms**. Set **Map source** to **Custom maps** and **Room map** to **Host drawing**. The host reads the file at the start of each round.
