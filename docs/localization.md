# 文本与翻译

**在原版游戏设置里选语言。** Rat Lab 没有单独的语言开关。对局提示跟随每位玩家的游戏语言，客户端按收到的职业、物件、结果和时刻显示本机文字。翻译后的名称不作为协议、配置、存档或插件 ID。

**为什么 F8 里会同时出现两种语言？** [大厅只读页](design.md#大厅房规与模组状态)的页名、说明、选项名和已选地图名称使用房主发布的文字。客机用自己的语言显示“房主设置 · 只读”、开关状态、导航和模组状态。状态页里的模块名沿用插件 ID，玩家名从本机角色读取，过滤控制字符并截短过长的名字。

v24 [同机双端实测](verification.md#同包核对)中，[房主用简中，客机用英文](../tests/RatLab.LobbyPair/Probe.cs)。客机按 F8，首页同时列出 `Mod status`、`房间与救援`、`进阶对抗` 和 `地图玩法`。进阶页显示 `启用进阶对抗/On`，大力士详情的返回按钮写着 `Back to 老鼠职业`。其中 `Back to` 取自客机，后面的页名来自房主。浏览房规不会改写客机自己的设置。

## 本版覆盖

v24 带地图的六插件包共嵌入 **14 张词表、570 个键**。简体中文和英文两列均有内容，格式占位符逐项对应。按各表的键计数，同一句可以在多处出现。这个数字不衡量整款游戏或随附工具的翻译覆盖率。

[取词逻辑](../src/RatLab.API/TextTable.cs)读取原版 `SokLoc.instance.CurrentLanguage`，按原版语言名精确匹配表头。当前选择繁体中文时显示简体中文，尚无独立繁中译文。其他未覆盖语言、语言尚未初始化和新增语言列里的空白单元格均回退到英文。原版自带文字仍按原版规则显示。

| 模块 | 表数 | 键数 | 可编辑源 |
| --- | ---: | ---: | --- |
| API | 1 | 25 | [模组状态、玩家名单与导航](../src/RatLab.API/Text/api.tsv) |
| Config | 1 | 8 | [标题、只读入口、开关和大厅便签](../src/RatLab.Config/Text/config.tsv) |
| QoL | 1 | 12 | [人数与开笼规则](../src/RatLab.QoL/Text/qol.tsv) |
| Advanced | 10 | 458 | [名称与职责](../src/RatLab.Advanced/Text/roles.tsv)、[设置](../src/RatLab.Advanced/Text/settings.tsv)、[厨师选流派](../src/RatLab.Advanced/Text/choice.tsv)、[开局教学](../src/RatLab.Advanced/Text/intro.tsv)、[技能与提示](../src/RatLab.Advanced/Text/hud.tsv)、[地点和事件](../src/RatLab.Advanced/Text/events.tsv)、[搬笼](../src/RatLab.Advanced/Text/cage.tsv)、[鼠夹](../src/RatLab.Advanced/Text/traps.tsv)、[任务书与完成提示](../src/RatLab.Advanced/Text/tasks.tsv)、[扩展任务现场警报](../src/RatLab.Advanced/Text/service-alerts.tsv) |
| Rooms | 1 | 67 | [地图模式、布局、任务和加载提示](../extensions/RatLab.Rooms/Text/rooms.tsv) |
| MapLoader | 0 | 0 | [地图接口](../extensions/RatLab.MapLoader/README.md)，没有独立界面词表 |

### 练习、离线工具与说明书

- **单人练习**的[课程名和教学提示](../extensions/Practice/PracticeHud.cs)以中文为主。[两桌吹烛](../extensions/Practice/CandleLesson.cs)、[鼠药咖啡](../extensions/Practice/CoffeeReturnLesson.cs)和[吧台尾酒](../extensions/Practice/LastCallLesson.cs)有中英文操作提示。练习文字未计入上述 570 个键。
- **地图工坊（MapKit）**的[起始页](../extensions/RatLab.Rooms/Editor/Workshop/start.html.in)和[地图编辑器](../extensions/RatLab.Rooms/Editor/room-editor.html)是中文界面。[双闸回廊演示](../extensions/RatLab.Rooms/Editor/Workshop/twin.html.in)可手动切换简中和英文。随包的 [Tiled 说明](../extensions/RatLab.Rooms/Editor/Tiled/README.md)有中文教程和[英文快速入门](../extensions/RatLab.Rooms/Editor/Tiled/README.md#english-quick-start)，英文步骤保留编辑器里的中文按钮名。
- **完整包**的 `RatLab-Docs` 含[中文说明书](install.txt)和[英文上手指南](install.en.md)。[图鉴](../guide/template.html)、[速查卡](../guide/card.html)、[平衡工作台](../guide/balance.html)和维护资料以中文为主。更新包只替换 DLL，已有指南和编辑器会保留原版本。

配置文件注释在初始化时生成。已交给原版的短通知可能会按原语言显示到期。要看平台页面的语言与披露，参阅[分发准备](distribution.md)。

## v17 用语与显示位置

称呼人物用职业名，提示按键用动作名。守望者放置的物件叫稻草人，回声者使用的技能叫敲锅听声。中文名称更新后，`Job`、`ChefStyle` 枚举和既有职业配置键保持原样。

| 分组 | 中文和英文 |
| --- | --- |
| 先锋 | 欺诈师 Trickster、格斗家 Brawler、傀儡师 Puppeteer、大力士 Strongman |
| 游侠 | 侦察员 Scout、飞鼠 Glider、百变鼠 Wildcard |
| 支援 | 萨满 Shaman、通灵师 Medium、魔术师 Magician |
| 策反身份 | 内鬼鼠 Mole |
| 厨师流派 | 回声者 Echo、守望者 Warden、隐行者 Phantom、牧羊人 Shepherd、投掷手 Bowler、追猎者 Hunter |

### v24 的设置与提示

开局[职业教学](../src/RatLab.Advanced/RoleIntro.cs)使用[中英文词表](../src/RatLab.Advanced/Text/intro.tsv)，按当前键位显示 8 秒。改键、换输入设备、切语言或百变轮换时核对教学文字是否刷新，原 8 秒期限不延长。当前设备没有绑定操作时，显示“未绑定”。另查被策反者的提示、报点姓名与报空提示。

同一个功能在房规里写名称，在交互键旁写玩家现在能做的动作。练习中的辅助键只写进练习教程。其他语言先对照本机实际界面和[玩法手册](design.md)。

| 中文 | English | 用在哪里 |
| --- | --- | --- |
| 房主设置 · 只读 | Host rules (read-only) | 客机通过 F8 或模组设置便签打开的面板 |
| 模组状态、模块详情 | Mod status, Module details | 先看全员报告概况，再逐人核对已上报的版本 |
| 未检测到、缺少 | Not detected, Missing | 前者缺少可比较的报告，后者有报告但缺少房主清单中的模块 |
| 大力士、力量、冲锋 | Strongman, Power, Rush | 开局身份、本人资源、嘲讽键动作。力量按点数，体力用于冲刺，饱食度由进食恢复 |
| 击退厨师（米） | Chef knockback (m) | 默认 3.5 米。作用于被撞的厨师。大力士本人仍冲出最多 2 米 |
| 投掷击晕（秒） | Throw stun (s) | 默认 3.5 秒，活鼠、鼠尸、枪或食物命中时生效，药瓶只按中毒规则处理 |
| 报警前等待（秒） | Time to alert (s) | 稻草人连续看见同一只鼠的等待时间，默认 0.6 秒，独立于折返读条 |
| 任务暂停 | Goals paused | 开始时显示一次通知，左下角和被暂停目标的交互行显示剩余秒数 |
| 拉扯、拉扯耗能 | Tug, Tug cost | 大力士被抱时用 F 拉扯，每下默认 5 点力量。格斗家被抓后只需按一次 F |
| 挣脱所需拉扯（次） | Tugs to escape | 大力士在一次抓持中实际扣除力量的拉扯，默认 20 次。放下重抓清零 |
| 吃掉这只鼠、吃掉死鼠 | Eat rat, Eat dead rat | 按住交互键 1 秒，活鼠收到警告。先扶起或处理夹伤 |
| 敲锅预警（秒）、听声标记时长（秒） | Echo warning (s), Echo mark time (s) | 首声预警默认 1.8 秒，两声标记默认各 1.5 秒。内鬼报点沿用标记时长 |
| 第二声、定身 | Second strike, Root | 首声命中后提示追加期限。`listen.follow-rat` 是 0.4 秒预警，`listen.rooted` 是命中后 0.6 秒的定身提示。只在首声提示鼠停步 |
| 稻草人时长（秒） | Scarecrow duration (s) | 守望者详情与流派提示均读取本局时长，默认 10 秒。稻草人使用机器厨师外观 |
| 快躲开，稻草人要报警了！ | Hide! Scarecrow alarm in … | `sentry.watched` 只显示给正在被看见的鼠，带剩余秒数。`sentry.alert` 只提示守望者稻草人所在位置 |
| 牧羊人、内鬼鼠 | Shepherd, Mole | 房规提示 `chef.mole-food`、内鬼提示 `mole.meal` 按食物每 10% 饱食度减 1 秒。只减当前报点剩余时间。空手换位窗口从命中起算 3 秒，与减冷却分开提示 |
| 按住瞄准、松开投掷 | Hold to aim, Release to throw | 投掷手持有合格投掷物后显示第一句，保持瞄准时显示第二句 |
| 长按、搬空笼 | Hold, Move empty cage | 靠近并对准合格空笼时，`cage.hold` 插入本机实际使用键，`cage.move` 显示动作名 |
| 追猎者、追猎、循迹加速中 | Hunter, Hunt, On trail | 开局流派、按冲刺键发动的技能、正顺着脚印加速的状态。追猎默认持续 20 秒。人数显示实际关押数，超过 3 只时另提示只按 3 只计 |
| 房间与救援 | Room & Rescue | 首页入口，设置人数和对抗模式的开笼规则 |
| 进阶对抗 | Advanced Versus | 设置进阶开关、全员职业和技能鼠名额 |
| 老鼠职业、厨师流派 | Rat Roles, Chef Styles | 左侧名称打开详情，右侧开关决定是否入池。冲锋和拉扯看大力士，追猎看追猎者 |
| 厨师通用 | Chef Utilities | 按开局鼠数分档的冷却、抱鼠加速、屏息和搬空笼 |
| 应用本版平衡（8 项） | Apply balance (8 values) | 只恢复列出的 8 项，各详情页可单独恢复默认 |
| 强化鼠夹 | Enhanced traps | “地图与任务”中的开关。受伤鼠看恢复还需走的米数，队友和厨师看各自可用的交互 |
| 原地复位鼠夹 | Reset trap in place | 厨师对准触发过的原夹，用放置键。复位不影响夹伤 |
| 处理夹伤、扶起队友并处理夹伤 | Treat injury, Revive and treat injury | 队友按住使用键 1 秒。后一句只在受伤鼠尚未清醒时出现 |
| 电脑题型混排 | Mixed math puzzles | “地图与任务”中的开关。题面复用电脑原有字体和键盘，乘法写作 `x`，问号可以在等号左侧 |
| 地图玩法、地图模式、房间布局 | Maps, Map mode, Room layout | 地图扩展入口和命名选项。客机只看房主当前所选名称 |
| 拼房地图、房主自带图 | Room map, Host drawing | 拼房挑战的“拼房地图”设为 `Drawing = 4`。核对自带图缺失、无效时使用原餐厅的提示 |
| 餐厅捷径、捷径房间 | Restaurant shortcut, Shortcut room | 进阶开启时只新增通道，服务铃与地点提示由进阶控制 |
| 随机任务点 | Shuffle goal sites | 左侧名称打开范围，右侧开关控制整组。设备固定时不再单列保险箱开关 |
| 扩展任务池 | More tasks | 进阶对抗默认关闭，启用后扩展任务池默认开启。左侧名称打开三项候选开关，右侧控制整组。任务书和短清单只显示已揭晓的任务 |

[职业用词](../src/RatLab.Advanced/Words.cs)从枚举生成 `job.strongman` 与 `style.hunter`。房规、身份和技能提示共用这些名称。地点由[餐厅逻辑](../src/RatLab.Advanced/Restaurant.cs)返回原版房间标识或调用原版翻译。自定义题面与结果由房主生成，客机读同一道题。

## 添加或修正翻译

1. 按[游戏内中文写作指南](game-copy.md)确认谁在看、当前能做什么、行动结果。先检查新句子是否已经有合适的现成词条。单词相同而含义不同的操作可分别命名。
2. 编辑对应的 UTF-8 TSV。首列是稳定键，其他列用原版语言名称。用制表符分列，每句一行。新语言按列添加，不需要改网络字段。不要覆盖已有玩家安装里的设置。
3. 给译者完整句子。数字、名字和按键用 `{0}`、`{1}` 等参数，允许调换顺序。保留数字格式、百分号和单位。不要把“按”“才能”“秒”拆成代码拼接的几个词。用语义独立的句子绕开无法准确表达的单复数，不确定时请母语玩家复核。
4. 重新构建相应模块。词表作为程序集资源分发，玩家不需要单独复制一份文件。只改源码目录里的 TSV 不会改变已经安装的 DLL。

### 给扩展作者的最小例子

在自己的扩展项目下加 `Text/roomnotes.tsv`，本仓库的 [构建属性](../Directory.Build.props)会将它作为 `RatLab.roomnotes.tsv` 嵌入。独立仓库需在自己的项目里声明同样的 `EmbeddedResource` 及 `LogicalName`。下面的分隔符为制表符。

~~~text
key	Chinese (Simplified)	English
settings.title	对局记录	Round notes
round.begin	第 {0} 局开始	Round {0} started
~~~

~~~csharp
private static readonly TextTable Copy = new(typeof(Plugin), "roomnotes");

private System.IDisposable _options;
private void Awake() => _options = Panel.RegisterOptions("ratlab.roomnotes", Copy, "settings.title", DrawPage);
private void OnDestroy() => _options?.Dispose();
private void DrawPage(Panel panel) => panel.Note(Copy.Format("round.begin", Round.Id));
~~~

示例使用 [API](api.md) 的 `RatLab.API` 命名空间。注册入口时用插件 GUID 和词表键，避免把翻译后的标题用作路径。长期持有词表实例，在绘制或发出通知时再取值。缓存翻译后的字符串需要跟随语言和字体刷新。若只在开局时提示一次，不要为切语言再播一遍。

## 验收

- `python -B eng/verify.py --content-only` 检查键、列、占位与可抽身份。完整便携测试还会对照实际职业和计时。
- 在 [Windows 组合测试](maintenance.md#组合测试)中切换已打开的子页。按钮仍操作同一个配置，改语言前的旧点击不能落到另一项。取一次不存在的语言，核对回退。
- 大厅使用中文房主、英文客机，再交换。客机在只读页翻到子页，核对选项名跟随房主，开关状态跟随客机。打开“模块详情”，检查版本差异、上一页和下一页。关闭后应恢复普通暂停页。
- 在本机游戏副本确认模组入口、职业与流派详情、厨师通用、首次技能、临时观战、策反与结算。切换当前游戏语言、长按键名和分辨率，检查截断、方框、重复、右下角错误按键。房主和客机用不同语言，比较同一局号和同一事件的收件人。看见译文不等于理解正确。
- 分别看大力士空手、持物、力量不足和冷却，追猎者顺行、逆行和抱鼠，鼠方中夹并遇追猎，队友处理夹伤和厨师复位。核对力量点数、剩余米数、秒数和加耗百分比，换语言不应改动进度。另试双炉的 1/2 提示、男女厕各 0/4 至 4/4 的计数、同一对门连续留缝 8 秒的倒计时，以及三项任务的完成者姓名。确认英文指向还缺的一边。

[Microsoft 消息格式说明](https://learn.microsoft.com/en-us/globalization/internationalization/message-formatting)解释了把句子保留为可重排整体的理由。语言名、字体、不同帧之间的提示替换由本项目根据游戏行为决定。
