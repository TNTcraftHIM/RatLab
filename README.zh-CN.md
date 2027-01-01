<p align="center"><a href="README.md">English</a> · 简体中文</p>

<p align="center"><img src="release/shots/hero.zh-CN.webp" width="960" height="480" alt="一名厨师，一窝有职业的老鼠。分身、闪电、画了一半的餐厅、滑翔的老鼠和血月的快剪"></p>

# Rat Lab

**一名厨师，一窝老鼠。** 你刚把鼠抓起来，它就和赶来救人的队友换了位置。再追到餐厅，发现桌子全飘到了半空。

Rat Lab 是 Steam 游戏 [Rat Game](https://store.steampowered.com/app/3347910/Rat_Game/) 的非官方模组，给厨师抓老鼠的对抗模式加上职业、新任务和会变样的餐厅。

**[下载](https://github.com/TNTcraftHIM/RatLab/releases/latest)** · [怎么开始](#怎么开始) · [职业手册](docs/guide/roles.zh-CN.md) · [地图手册](docs/guide/maps.zh-CN.md) · [全部说明](docs/guide/README.zh-CN.md) · [更新记录](CHANGELOG.md)

<table>
<tr><td width="50%" valign="top"><img src="release/shots/medium.webp" width="640" height="360" alt="厨师拎着老鼠的身体往外走，魂在后面抓他的脸"><br><b>你的身体被带走了，魂还在。</b> 快去追。</td><td width="50%" valign="top"><img src="release/shots/decoys.webp" width="640" height="360" alt="一只老鼠在厨师身边炸成一群一模一样的老鼠"><br><b>随便抓一只。</b> 有六只是假的。</td></tr>
<tr><td width="50%" valign="top"><img src="release/shots/swap.webp" width="640" height="360" alt="餐厅一半褪成白模，另一半变回彩色"><br><b>餐厅只画完一半。</b> 白的那半，老鼠直接穿过去，厨师得绕。</td><td width="50%" valign="top"><img src="release/shots/thunder.webp" width="640" height="360" alt="餐厅灭了灯，红色的月光从窗户照进来"><br><b>打雷了。</b> 灯全灭，月亮变红。</td></tr>
</table>

## 挑一个身份

<!-- overview:start 由 guide/handbook.py 生成，要改文字去词表 -->

<table>
<tr><th align="right">老鼠<br>每只老鼠都有职业</th><th align="left">厨师<br>开局最多从 3 种流派里选</th></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#trickster"><img src="guide/roles/job.trickster.svg" width="44" height="44" alt="欺诈师的图标" align="right"><b>欺诈师</b></a><br>变出一圈假鼠，真身混在里面</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#listen"><img src="guide/roles/style.listen.svg" width="44" height="44" alt="循声者的图标" align="left"><b>循声者</b></a><br>敲锅听脚步，谁走动谁暴露</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#fighter"><img src="guide/roles/job.fighter.svg" width="44" height="44" alt="格斗家的图标" align="right"><b>格斗家</b></a><br>冲刺不耗体力，被抱着也能挣脱</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#scarecrow"><img src="guide/roles/style.scarecrow.svg" width="44" height="44" alt="守望者的图标" align="left"><b>守望者</b></a><br>派机器厨师抓鼠，自己去接手</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#puppeteer"><img src="guide/roles/job.puppeteer.svg" width="44" height="44" alt="傀儡师的图标" align="right"><b>傀儡师</b></a><br>披着东西溜走，或拿队友当替身</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#cloak"><img src="guide/roles/style.cloak.svg" width="44" height="44" alt="隐行者的图标" align="left"><b>隐行者</b></a><br>隐身靠近，显形后动手</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#scout"><img src="guide/roles/job.scout.svg" width="44" height="44" alt="侦察员的图标" align="right"><b>侦察员</b></a><br>隔墙看见厨师和最近的任务</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#shepherd"><img src="guide/roles/style.shepherd.svg" width="44" height="44" alt="牧羊人的图标" align="left"><b>牧羊人</b></a><br>策反一只老鼠，传送到它报的点</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#glider"><img src="guide/roles/job.glider.svg" width="44" height="44" alt="飞鼠的图标" align="right"><b>飞鼠</b></a><br>爬墙，蹬开，滑翔到对面</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#hunter"><img src="guide/roles/style.hunter.svg" width="44" height="44" alt="追猎者的图标" align="left"><b>追猎者</b></a><br>顺着脚印追，笼里有鼠时更快</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#wildcard"><img src="guide/roles/job.wildcard.svg" width="44" height="44" alt="百变鼠的图标" align="right"><b>百变鼠</b></a><br>隔一阵换一种技能，偶尔轮空</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#gunslinger"><img src="guide/roles/style.gunslinger.svg" width="44" height="44" alt="枪手的图标" align="left"><b>枪手</b></a><br>把一只老鼠拉进决斗，打中赢子弹</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#wisp"><img src="guide/roles/job.wisp.svg" width="44" height="44" alt="幽影的图标" align="right"><b>幽影</b></a><br>越慢越透明，静步时没有脚步声</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#exile"><img src="guide/roles/style.exile.svg" width="44" height="44" alt="放逐者的图标" align="left"><b>放逐者</b></a><br>把一只老鼠送去闯关</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#medium"><img src="guide/roles/job.medium.svg" width="44" height="44" alt="通灵师的图标" align="right"><b>通灵师</b></a><br>离开身体，变成幽灵去探路</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#gambler"><img src="guide/roles/style.gambler.svg" width="44" height="44" alt="赌徒的图标" align="left"><b>赌徒</b></a><br>三只碗里猜一只，猜中再抓</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#shaman"><img src="guide/roles/job.shaman.svg" width="44" height="44" alt="萨满的图标" align="right"><b>萨满</b></a><br>一道落雷，让厨师松手</td><td width="50%" align="left" rowspan="3"><a href="docs/guide/roles.zh-CN.md#mole"><img src="guide/roles/job.mole.svg" width="56" height="56" alt="内鬼的图标" align="left"><b>内鬼</b></a><br>被牧羊人策反，替厨师报点并一起赢</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#magician"><img src="guide/roles/job.magician.svg" width="44" height="44" alt="魔术师的图标" align="right"><b>魔术师</b></a><br>和随机队友换位，被抱着也行</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#tarot"><img src="guide/roles/job.tarot.svg" width="44" height="44" alt="塔罗师的图标" align="right"><b>塔罗师</b></a><br>抽一张牌，好坏看运气</td></tr>
</table>

<!-- overview:end -->

默认每只老鼠都有职业。点名字看按键、被抓后怎么办，还有对面怎么对付。

<table>
<tr><td width="50%" valign="top"><img src="release/shots/role-laser.jpg" width="1600" height="900" alt="红色瞄准线末端的白圈套住了桌上的老鼠"><br><b>按住冲刺键瞄准，套住老鼠就松开决斗。</b> 只有你能看到红线和白圈。</td><td width="50%" valign="top"><img src="release/shots/role-robot.jpg" width="1600" height="900" alt="机器厨师在餐厅里追一只老鼠"><br><b>机器负责跑，厨师负责捡。</b> 被机器人逮住，就等着吧。</td></tr>
<tr><td width="50%" valign="top"><img src="release/shots/role-lightning.jpg" width="1600" height="900" alt="一道闪电落下，厨师松开了手里的老鼠"><br><b>一道雷下来，厨师就得松手。</b> 多远都一样。</td><td width="50%" valign="top"><img src="release/shots/role-glider.jpg" width="1600" height="900" alt="一只老鼠从餐桌上空滑翔而过"><br><b>爬上墙，蹬出去，</b> 从桌子上空飞走。</td></tr>
</table>

## 六张餐厅，同一个地址

六张地图共有 15 种餐厅布局。可以手选地图，也可以选「随机大改」，从六张图里抽，跳过上一局玩过的那张。

<table>
<tr><td width="50%" valign="top"><img src="release/shots/map-gravity.jpg" width="1600" height="900" alt="老鼠在餐厅上空的浮台之间跳"><br><b>失重厅。</b> 从斜坡跳上五块浮台，一路到北窗。</td><td width="50%" valign="top"><img src="release/shots/map-every-night.jpg" width="1600" height="900" alt="长桌横在餐厅中间"><br><b>每晚都不一样。</b> 每局从 10 种摆法里抽一种。连玩两局，摆法也会变。</td></tr>
<tr><td width="50%" valign="top"><img src="release/shots/map-blood-moon.jpg" width="1600" height="900" alt="厨师站在红色月光里，身边漂着蜡烛"><br><b>血月烛海。</b> 平时就是普通餐厅，直到打雷。</td><td width="50%" valign="top"><img src="release/shots/map-mirror.jpg" width="1600" height="900" alt="厨师抬头，看见天花板上倒挂着的自己"><br><b>盗梦镜厅。</b> 头顶倒挂着另一间餐厅。抬头就知道吧台后面有没有人。</td></tr>
<tr><td width="50%" valign="top"><img src="release/shots/map-sinking.jpg" width="1600" height="900" alt="厨师蹚着青色的水追一只老鼠"><br><b>沉船餐厅。</b> 地板斜了，北边进水，每做完一项任务水就涨一截。</td><td width="50%" valign="top"><img src="release/shots/map-unfinished.jpg" width="1600" height="900" alt="一只老鼠从白色桌子的侧面穿出来"><br><b>没画完的餐厅。</b> 白家具侧面能穿，上面能站。</td></tr>
</table>

<details>
<summary>看看「每晚都不一样」里的两种摆法</summary>

<table>
<tr><td width="50%" valign="top"><img src="release/shots/map-open-kitchen.jpg" width="1600" height="900" alt="厨师抱着老鼠穿过厨房新开的拱门"><br><b>开放厨房。</b> 多了两道拱门，备餐岛底下能钻。</td><td width="50%" valign="top"><img src="release/shots/map-closing.jpg" width="1600" height="900" alt="老鼠顺着装卸坡冲上长桌"><br><b>打烊搬家。</b> 顺着装卸坡冲上长桌。</td></tr>
</table>
</details>

[看餐厅布局](docs/guide/maps.zh-CN.md#餐厅布局)。也可以保留原图，只加一间房、只在桌子之间加一道隔断，或两样一起加。

## 砸场子的新办法

<p align="center"><img src="release/shots/sabotage.zh-CN.jpg" width="1600" height="900" alt="厨师长按使用键，正在破坏做到一半的任务"></p>

- **七项新任务。** 叼刀割破面粉袋，旁边的老鼠全变白。把纸团凑到蜡烛上烧掉。堵上男女厕，同时开两台微波炉，偷走戒指和预订牌，把餐桌蜡烛吹灭再点回来，或者抽 20 张纸。
- **厨师会搞破坏。** 对准做到一半的服务铃、纸架或电脑长按 **E**，进度就少一截。关掉水龙头和酒头也算。同一项任务每多破坏一次，效果减半。
- **药夹和会搬家的笼子。** 踩中药夹，只有队友救得了你。
- **什么都不在老地方。** 任务点会换，电话号码每局重抽。

职业、任务和地图，房主可以分别开关。

## 怎么开始

**所有人都要装，而且要装同一个版本。**

已经装过模组或加载器的，先看[更新说明](docs/install.md#排查停用与回退)。手动升级前先退出游戏，把 `BepInEx/plugins/` 和子目录里的旧版 Rat Lab 插件移到游戏目录外备份，包括 `RatLab.MapLoader.dll`。

1. 退出游戏。从[最新的 Release](https://github.com/TNTcraftHIM/RatLab/releases/latest) 下载 `RatLab-v57-WithMaps.zip`，整包解压到 `Rat Game.exe` 旁边。加载器已经在里面。
2. 一个人开 **Versus** 餐厅房，选一位真人当厨师。等大家到齐再开，中途进不来。进大厅按 **F8 → 玩家**，逐个点名字，确认每个人都上报了五个 Rat Lab 插件（API、Config、QoL、Advanced、Rooms），版本一致。
3. 开局。屏幕上方会告诉你这局的职业和按键，老鼠按住 **Tab** 看任务。想改规则，房主在大厅按 **F8**。

更新、卸载和排错都在[安装说明](docs/install.md)里。

## 先知道这些

**v57** · Windows x64 · Rat Game Build 27255890

- 我们在同一台电脑上最多开三份游戏测试过联机，还没在两台电脑上通过 Steam 打完一局。
- 满房、用模组管理器安装，以及和其他模组一起用，都还没测过。
- 大厅默认最多 16 人，含厨师。
- 有人版本对不上，这一局就用原版的角色和任务，房主会看到是谁。
- 用了改过的餐厅，这一局不解锁成就和帽子。
- 和知情的朋友一起玩。大厅会互相核对插件和房规。[具体发了什么](docs/protocol.md)

## 参与开发

欢迎改翻译、写扩展。遇到问题到 [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues) 反馈。

| 方向 | 从这里开始 |
| --- | --- |
| 写扩展 | [模组作者指南](docs/modding.md) · [公共 API](docs/api.md) · [餐厅布局](extensions/RatLab.Rooms/README.md) |
| 看懂代码 | [架构与职责](docs/architecture.md) · [原版接入点](docs/hooks.md) · [联机协议](docs/protocol.md) · [文档地图](docs/README.md) |
| 设计职业和关卡 | [玩法与平衡手册](docs/design.md) · [设计白皮书](docs/whitepaper.md) · [职业对照](docs/roles.md) · [RatLabTheory](RatLabTheory/README.md) |
| 改完交回来 | [开发约定](CONTRIBUTING.md) · [构建与验证](docs/maintenance.md) · [双语词表](docs/localization.md) · [发布准备](docs/distribution.md) |

## 作者和许可

作者 **TNTcraft (@TNTcraftHIM)**，代码和文档用 [MIT 许可证](LICENSE)。欢迎原作团队和其他开发者参考、修改和复用。

这是玩家自己做的模组，和 Sokpop Collective、Valve 都没有关系。Rat Game 和它的素材归原权利人所有，第三方组件保留各自的许可。

代码、文案、翻译和美术都有生成式 AI 参与。
