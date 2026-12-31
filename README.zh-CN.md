<p align="center"><a href="README.md">English</a> · 简体中文</p>

<p align="center"><img src="release/cover.jpg" width="1600" height="900" alt="手电筒的光照出一只烧瓶，老鼠抱着奶酪被逮个正着，暗处还有几双眼睛"></p>

# Rat Lab

**一名厨师，一窝老鼠。** 你刚把鼠抓起来，它就和赶来救人的队友换了位置。再追到餐厅，发现桌子全飘到了半空。

Rat Lab 是 Steam 游戏 [Rat Game](https://store.steampowered.com/app/3347910/Rat_Game/) 的非官方模组，给厨师抓老鼠的对抗模式加上职业、新任务和会变样的餐厅。大家装同一份，谁都能开房。

[怎么开始](#怎么开始) · [职业手册](docs/guide/roles.zh-CN.md) · [地图手册](docs/guide/maps.zh-CN.md) · [全部说明](docs/guide/README.zh-CN.md) · [更新记录](CHANGELOG.md)

> **还没有公开发布。** 早期版本和朋友联机玩过。现在这版只在同一台电脑上开多个游戏测过，不同电脑之间的 Steam 联机还没测。详见[项目状态](docs/status.md)。

## 职业

<!-- overview:start 由 guide/handbook.py 生成，要改文字去词表 -->

<table>
<tr><th align="right">老鼠<br>每局最多 3 只有职业</th><th align="left">厨师<br>开局从 3 种流派里选</th></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#trickster"><img src="guide/roles/job.trickster.svg" width="44" height="44" alt="欺诈师的图标" align="right"><b>欺诈师</b></a><br>变出一圈假鼠，真身混在里面</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#listen"><img src="guide/roles/style.listen.svg" width="44" height="44" alt="回声者的图标" align="left"><b>回声者</b></a><br>敲锅听脚步，谁走动谁暴露</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#fighter"><img src="guide/roles/job.fighter.svg" width="44" height="44" alt="格斗家的图标" align="right"><b>格斗家</b></a><br>冲刺不耗体力，被抱着也能挣脱</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#scarecrow"><img src="guide/roles/style.scarecrow.svg" width="44" height="44" alt="守望者的图标" align="left"><b>守望者</b></a><br>派机器厨师抓鼠，自己去接手</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#puppeteer"><img src="guide/roles/job.puppeteer.svg" width="44" height="44" alt="傀儡师的图标" align="right"><b>傀儡师</b></a><br>披着东西溜走，或拿队友当替身</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#cloak"><img src="guide/roles/style.cloak.svg" width="44" height="44" alt="隐行者的图标" align="left"><b>隐行者</b></a><br>隐身靠近，显形后动手</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#scout"><img src="guide/roles/job.scout.svg" width="44" height="44" alt="侦察员的图标" align="right"><b>侦察员</b></a><br>隔墙看见厨师和最近的任务</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#shepherd"><img src="guide/roles/style.shepherd.svg" width="44" height="44" alt="牧羊人的图标" align="left"><b>牧羊人</b></a><br>策反一只老鼠，传送到它报的点</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#glider"><img src="guide/roles/job.glider.svg" width="44" height="44" alt="飞鼠的图标" align="right"><b>飞鼠</b></a><br>爬墙，蹬开，滑翔到对面</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#hunter"><img src="guide/roles/style.hunter.svg" width="44" height="44" alt="追猎者的图标" align="left"><b>追猎者</b></a><br>顺着脚印追，笼里有鼠时更快</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#wildcard"><img src="guide/roles/job.wildcard.svg" width="44" height="44" alt="百变鼠的图标" align="right"><b>百变鼠</b></a><br>隔一阵换一种技能，偶尔轮空</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#gunslinger"><img src="guide/roles/style.gunslinger.svg" width="44" height="44" alt="枪手的图标" align="left"><b>枪手</b></a><br>把一只老鼠拉进决斗，打中赢子弹</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#wisp"><img src="guide/roles/job.wisp.svg" width="44" height="44" alt="幽影的图标" align="right"><b>幽影</b></a><br>越慢越透明，站住再按住冲刺键就完全隐身</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#exile"><img src="guide/roles/style.exile.svg" width="44" height="44" alt="放逐者的图标" align="left"><b>放逐者</b></a><br>把一只老鼠送去闯关</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#medium"><img src="guide/roles/job.medium.svg" width="44" height="44" alt="通灵师的图标" align="right"><b>通灵师</b></a><br>离开身体，变成幽灵去探路</td><td width="50%" align="left"><a href="docs/guide/roles.zh-CN.md#gambler"><img src="guide/roles/style.gambler.svg" width="44" height="44" alt="赌徒的图标" align="left"><b>赌徒</b></a><br>三只碗里猜一只，猜中再抓</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#shaman"><img src="guide/roles/job.shaman.svg" width="44" height="44" alt="萨满的图标" align="right"><b>萨满</b></a><br>一道落雷，让厨师松手</td><td width="50%" align="left" rowspan="3"><a href="docs/guide/roles.zh-CN.md#mole"><img src="guide/roles/job.mole.svg" width="56" height="56" alt="内鬼的图标" align="left"><b>内鬼</b></a><br>被牧羊人策反的老鼠，替厨师报点，和厨师一起赢</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#magician"><img src="guide/roles/job.magician.svg" width="44" height="44" alt="魔术师的图标" align="right"><b>魔术师</b></a><br>和随机队友换位，被抱着也行</td></tr>
<tr><td width="50%" align="right"><a href="docs/guide/roles.zh-CN.md#tarot"><img src="guide/roles/job.tarot.svg" width="44" height="44" alt="塔罗师的图标" align="right"><b>塔罗师</b></a><br>抽一张牌，好坏看运气</td></tr>
</table>

<!-- overview:end -->

点名字看按键、被抓后怎么办，还有对面怎么对付。

## 还会变什么

- **任务。** 同时开两台微波炉，把男女厕的马桶都堵上，或者把戒指和预订牌一起偷回窝里。原来的任务也会换地方，电话号码每局重抽。
- **餐厅。** 厨房多出两道拱门，长桌横了过来，整个前厅倒挂在头顶。[看全部布局](docs/guide/maps.zh-CN.md#餐厅布局)
- **小地图。** 2～4 个人也能玩的短局，只有两项任务。还能[自己画一张](docs/guide/maps.zh-CN.md#画一张自己的图)，只要房主放好文件就行。

这些由房主分别开关。都关掉，规则就和原版一样。

## 怎么开始

所有人都要装，而且要装同一个版本。先退出游戏，按拿到的包选一种装法，每台电脑只用一种。

| 拿到的包 | 怎么装 |
| --- | --- |
| 朋友给的完整包 | 解压到 `Rat Game.exe` 旁边，选「全部替换」。加载器已经在里面 |
| Nexus 包 | 先装 [BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)（Windows x64），再把包里的 `BepInEx` 文件夹合并到 `Rat Game.exe` 旁边 |
| Thunderstore 包 | 先装同一个 BepInEx，再把包里 `plugins` 下的六个 DLL 放进 `BepInEx/plugins/` |

1. 一个人开 **Versus** 餐厅房，选一位真人当厨师，等大家到齐。
2. 新装时职业和新任务都开着，可以直接开局。升级会保留你关掉的选项。想改规则，房主在大厅按 **F8**。
3. 开局后，屏幕上方会告诉你这局的职业和按键。老鼠按住 **Tab** 看任务。

这局用了职业、新任务或地图变化，就不能中途加入，晚到的朋友等大家回到大厅再进。升级、卸载和排错见[安装说明](docs/install.txt)。

## 版本和限制

**v57** · Windows x64 · Rat Game Build 27255890

- 开局时模组会自动核对版本。有人没装或版本不同，这一局就按原版的职业和任务玩，房主会看到是谁。
- 大厅默认最多 16 人，含厨师。
- 用了改过的餐厅或小地图，这一局不解锁成就和帽子。
- 跨电脑的 Steam 联机、满房、用模组管理器安装，以及和其他模组一起用，都还没测过。
- 和知情的朋友一起玩。大厅会互相核对插件和房规，房主自己画的地图也会发给这一局的人。[具体发了什么](docs/protocol.md)

## 参与开发

欢迎反馈问题、改翻译、写扩展。

| 方向 | 从这里开始 |
| --- | --- |
| 写扩展、画地图 | [模组作者指南](docs/modding.md) · [公共 API](docs/api.md) · [地图加载](extensions/RatLab.MapLoader/README.md) · [地图制作](extensions/RatLab.Rooms/README.md) |
| 看懂代码 | [架构与职责](docs/architecture.md) · [原版接入点](docs/hooks.md) · [联机协议](docs/protocol.md) · [文档地图](docs/README.md) |
| 设计职业和关卡 | [玩法与平衡手册](docs/design.md) · [设计白皮书](docs/whitepaper.md) · [职业对照](docs/roles.md) · [RatLabTheory](RatLabTheory/README.md) |
| 改完交回来 | [开发约定](CONTRIBUTING.md) · [构建与验证](docs/maintenance.md) · [双语词表](docs/localization.md) · [发布准备](docs/distribution.md) |

## 作者和许可

作者 **TNTcraft (@TNTcraftHIM)**，代码和文档用 [MIT 许可证](LICENSE)。欢迎原作团队和其他开发者参考、修改和复用。

这是玩家自己做的模组，和 Sokpop Collective、Valve 都没有关系。Rat Game 和它的素材归原权利人所有，第三方组件保留各自的许可。

代码、文案、翻译和美术都有生成式 AI 参与。
