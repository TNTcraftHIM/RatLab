![手电筒的光照出一只烧瓶，老鼠抱着奶酪被逮个正着，暗处还有几双眼睛](release/cover.jpg)

# Rat Lab

**一名厨师，一窝老鼠。** 你刚把鼠抓起来，它就和赶来救人的队友换了位置。再追到餐厅，发现桌子全飘到了半空。

Rat Lab 是 Steam 版 Rat Game 的非官方对抗模组。房主可以独立选择职业、任务和地图变化。默认上限 16 人，含厨师。所有玩家装同一份即可轮流开房。

[English quick start](release/README.md) · [中文安装](docs/install.txt) · [玩法与按键](docs/first-night.md) · [English manual](docs/install.en.md) · [更新记录](CHANGELOG.md)

## 第一次开房

**v56 开发中** · Windows x64 · Rat Game Build 27255890。尚未构建或公开上架。下文描述本分支，现有 [v55 候选包](docs/verification.md#v55-发布候选检查)仍使用旧菜单和旧规则。

拿到同一版本的包后，全员退出游戏，各选一种装法。

| 拿到的包 | 怎么装 |
| --- | --- |
| 朋友局完整包 | 把含加载器的完整包解压到 `Rat Game.exe` 旁。升级前将原来的插件和配置备份到游戏目录外。旧插件副本先移出游戏目录 |
| [Nexus 手动安装包](release/NEXUS.md) | 先装 [BepInEx 5.4.23.5 Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)，再把包内 `BepInEx` 合并到游戏根目录 |
| [Thunderstore 包](release/README.md) | 包清单声明加载器依赖。手装时先安装同一版本加载器，再把包内 `plugins/` 下的六个 DLL 放入 `BepInEx/plugins/`。不要与管理器安装混用 |

1. 一人开 **Versus** 餐厅房，选择一位真人厨师。进大厅按 **F8 → 模组状态**，等上报人数与到场人数一致。确认每人六项版本一致，玩家无需按确认。
2. 新配置默认开启「职业对抗」和「任务异化」。房主在 **职业与任务** 点名称细调，右侧开关整组启用。老房主保留保存的设置。队友可以查看。
3. 按 **F8** 收起设置，照常开局。鼠队按 **Tab** 查任务与位置。模组对局进行中，晚到的朋友要等回到大厅再加入。

## 今晚换个玩法

| 想试什么 | 在哪里调 | 进局后看什么 |
| --- | --- | --- |
| [任务异化](docs/design.md#扩展任务池) | 职业与任务 → 任务异化 | 同时开两台微波炉、分别堵住两间厕所，或把熟悉的任务换个房间。新增任务、随机位置和号码可分别调 |
| [原图变化](docs/first-night.md#十五张餐厅重排图) | 地图与房间 → 地图来源 → 原版餐厅 → 餐厅布局 | 「随机大改」各有一半机会抽到开放厨房或失重厅。「手选地图」可选十五张重排图，也可以单独扩建一间房 |
| [职业对抗](docs/design.md#怎么分队) | 职业与任务 → 职业对抗 | 鼠职自动分配，开局显示职业与操作。默认鼠按 **F**，厨师按 **左 Shift**，实际以绑定提示为准 |
| [独立短局](docs/first-night.md#两种独立挑战) | 原版餐厅 → 原房重组挑战，或地图来源 → 自制地图 | 2～4 人完成两个固定目标。短局暂停职业和餐厅任务变化 |

[鼠队技能](docs/design.md#鼠队) · [厨师流派](docs/design.md#厨师) · [受伤和救援](docs/design.md#鼠夹与受伤) · [法阵复活](docs/first-night.md#法阵能复活几次) · [单人练习](extensions/Practice/README.md)

## 联机与版本

请在知情同意的朋友局使用。大厅通过游戏连接核对插件版本、房间成员及房规。房主自带布局会发送给当局玩家。详见[同步范围](docs/protocol.md)与[验收记录](docs/verification.md)。同机测试不能代替跨电脑 Steam 联机或管理器安装验证。单人练习房单独构建。

## 开发与贡献

| 方向 | 从这里开始 |
| --- | --- |
| 插件与接口 | [架构与职责](docs/architecture.md) · [公共 API](docs/api.md) · [原版接入点](docs/hooks.md) · [地图加载](extensions/RatLab.MapLoader/README.md) |
| 职业与关卡 | [设计白皮书](docs/whitepaper.md) · [RatLabTheory](RatLabTheory/README.md) · [职业对照](docs/roles.md) · [地图制作](extensions/RatLab.Rooms/README.md) · [门口复核](docs/slot-review.md#新门外能否看见室内) |
| 维护与交付 | [项目状态](docs/status.md) · [开发约定](CONTRIBUTING.md) · [构建与验证](docs/maintenance.md) · [双语词表](docs/localization.md) · [发布准备](docs/distribution.md) · [文档地图](docs/README.md) |

**TNTcraft (@TNTcraftHIM)** · [MIT License](LICENSE)。欢迎原作团队和其他开发者参考、修改及复用项目代码。原游戏及第三方组件保留各自的权利和许可。项目使用生成式 AI 参与代码、文案、翻译和美术制作。
