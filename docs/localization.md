# 文本与翻译

**在原版游戏设置里选语言。** Rat Lab 没有单独的语言开关。对局提示跟随每位玩家的游戏语言，客户端按收到的职业、物件、结果和时刻显示本机文字。翻译后的名称不作为协议、配置、存档或插件 ID。

**F8 里的设置跟谁走？** 房主决定可见的页面、开关、数字和地图。客机在[大厅只读页](design.md#大厅房规与模组状态)用自己的游戏语言查看同版模块的标题、说明和选项。缺少对应模块、版本不同或某一行无法核对词条时，该行保留房主原文。即使某项没翻译，开关状态、通用导航和模组状态仍使用客机语言。状态页的模块名沿用插件 ID，玩家名取自本机已有角色，过滤控制字符并截短过长的名字。

以简中房主、英文客机为例。按[只读页用例](../tests/RatLab.Smoke/LobbyScenarios.cs)，两端 Advanced 同版时，客机进入 *Versus Roles* 后看到 `Back to Roles & Tasks`。客机只有 API 与 Config 时，这里会显示 `Back to 职业与任务`。切换语言后原先查看的子页和数值应保留。浏览和切换语言都不会写入客机预设。

## 本版覆盖

v25 六个联机模块的源码共 **14 张词表、565 个键**。按表计数，同一句可以在多处出现。按每张 TSV 去掉表头、校验键唯一，分别核对中英文占位符。这个数字不能用来推算整款游戏或随附工具的翻译覆盖率，也不能证明实机排版。

[取词逻辑](../src/RatLab.API/TextTable.cs)读取原版 `SokLoc.instance.CurrentLanguage`，按原版语言名精确匹配表头。当前选择繁体中文时显示简体中文，尚无独立繁中译文。其他未覆盖语言、语言尚未初始化和新增语言列里的空白单元格均回退到英文。原版自带文字仍按原版规则显示。

| 模块 | 表数 | 键数 | 可编辑源 |
| --- | ---: | ---: | --- |
| API | 1 | 25 | [模组状态、玩家名单与导航](../src/RatLab.API/Text/api.tsv) |
| Config | 1 | 8 | [标题、只读入口、开关和大厅便签](../src/RatLab.Config/Text/config.tsv) |
| QoL | 1 | 13 | [开场介绍、人数与开笼规则](../src/RatLab.QoL/Text/qol.tsv) |
| Advanced | 10 | 443 | [名称与职责](../src/RatLab.Advanced/Text/roles.tsv)、[职业与任务设置](../src/RatLab.Advanced/Text/settings.tsv)、[厨师选流派](../src/RatLab.Advanced/Text/choice.tsv)、[开局教学](../src/RatLab.Advanced/Text/intro.tsv)、[技能与提示](../src/RatLab.Advanced/Text/hud.tsv)、[地点和事件](../src/RatLab.Advanced/Text/events.tsv)、[搬笼](../src/RatLab.Advanced/Text/cage.tsv)、[鼠夹](../src/RatLab.Advanced/Text/traps.tsv)、[任务书与完成提示](../src/RatLab.Advanced/Text/tasks.tsv)、[扩展任务现场警报](../src/RatLab.Advanced/Text/service-alerts.tsv) |
| Rooms | 1 | 76 | [对局类型、扩建房间、桌间隔断、挑战布局、任务和加载提示](../extensions/RatLab.Rooms/Text/rooms.tsv) |
| MapLoader | 0 | 0 | [地图接口](../extensions/RatLab.MapLoader/README.md)，没有独立界面词表 |

### 练习、离线工具与说明书

- **单人练习的局内提示**提供简体中文和英文。练习自有 **2 张词表、469 个键**，不计入上述 14 张联机词表。[practice.tsv](../extensions/Practice/Text/practice.tsv) 的 172 个键用于课程名、目标和按键提示，[lessons.tsv](../extensions/Practice/Text/lessons.tsv) 的 297 个键用于各课情境、陪练名字、路线和小地图等。[练习项目](../extensions/Practice/RatLab.Practice.csproj)复用联机的职业与救援词表，重复打包的键不计为练习新增。未提供独立译文的语言按上文规则回退。
- **[练习手册](../extensions/Practice/README.md)和课程快捷方式文件名**仍以中文为主。游戏内换语言不会重命名本地文件。
- **地图工坊（MapKit）**的[起始页](../extensions/RatLab.Rooms/Editor/Workshop/start.html.in)和[地图编辑器](../extensions/RatLab.Rooms/Editor/room-editor.html)是中文界面。[双闸回廊演示](../extensions/RatLab.Rooms/Editor/Workshop/twin.html.in)可手动切换简中和英文。随包的 [Tiled 说明](../extensions/RatLab.Rooms/Editor/Tiled/README.md)有中文教程和[英文快速入门](../extensions/RatLab.Rooms/Editor/Tiled/README.md#english-quick-start)，英文步骤保留编辑器里的中文按钮名。
- **完整包**的 `RatLab-Docs` 含[中文说明书](install.txt)和[英文上手指南](install.en.md)。[图鉴](../guide/template.html)、[速查卡](../guide/card.html)、[平衡工作台](../guide/balance.html)和维护资料以中文为主。更新包只替换 DLL，已有指南和编辑器会保留原版本。

配置文件注释在初始化时生成。已交给原版的短通知可能会按原语言显示到期。要看平台页面的语言与披露，参阅[分发准备](distribution.md)。

## 职业用语与显示位置

v17 起称呼人物用职业名，提示按键用动作名。守望者放置的物件叫稻草人，回声者使用的技能叫敲锅听声。下表列出 v25 的九种开局鼠职、策反身份和五种厨师流派。身份与流派编号见[对局协议](protocol.md#消息)。

| 分组 | 中文和英文 |
| --- | --- |
| 先锋 | 欺诈师 Trickster、格斗家 Brawler、傀儡师 Puppeteer |
| 游侠 | 侦察员 Scout、飞鼠 Glider、百变鼠 Wildcard |
| 支援 | 萨满 Shaman、通灵师 Medium、魔术师 Magician |
| 策反身份 | 内鬼鼠 Mole |
| 厨师流派 | 回声者 Echo、守望者 Warden、隐行者 Phantom、牧羊人 Shepherd、追猎者 Hunter |

## v25 的设置与提示

开局[职业教学](../src/RatLab.Advanced/RoleIntro.cs)使用[中英文词表](../src/RatLab.Advanced/Text/intro.tsv)，按当前键位显示 8 秒。改键、换输入设备、切语言或百变轮换时更新内容，原 8 秒期限不延长。当前设备没有绑定操作时，键帽显示“未绑定”，教学会说明“当前设备还没绑定这个操作”。仅启用任务增强时不显示职业教学。

同一个功能在房规里写名称，在交互键旁写玩家现在能做的动作。练习中的辅助键只写进练习教程。其他语言先对照本机实际界面和[玩法手册](design.md)。

| 中文 | English | 用在哪里 |
| --- | --- | --- |
| 房主设置 · 只读 | Host rules (read-only) | 客机通过 F8 或模组设置便签打开的面板 |
| 模组状态、模块详情 | Mod status, Module details | 先看全员报告概况，再逐人核对已上报的版本 |
| 未检测到、缺少 | Not detected, Missing | 前者缺少可比较的报告，后者有报告但缺少房主清单中的模块 |
| 报警前等待（秒） | Time to alert (s) | 稻草人连续看见同一只鼠的等待时间，默认 0.6 秒，独立于折返读条 |
| 任务暂停 | Goals paused | 开始时显示一次通知，左下角和被暂停目标的交互行显示剩余秒数 |
| 挣扎 | Struggle | 右下角原版嘲讽键。被抱时每两次有效按键拉扯一次。能换位时优先显示换位 |
| 挣脱 {0}/{1} | Escape {0}/{1} | 格斗家左下技能栏的累计按键次数。下方原版救援条提示本组第一键和第二键 |
| 挣脱所需按键（次） | Presses to escape | 格斗家在同次被抱中累计的有效按键，默认 10 次。冷却或厨师免疫时只作普通拉扯 |
| 敲锅预警（秒）、听声标记时长（秒） | Echo warning (s), Echo mark time (s) | 首声预警默认 1.8 秒，两声标记默认各 1.5 秒。内鬼报点沿用标记时长 |
| 第二声、定身 | Second strike, Root | 首声命中后提示追加期限。`listen.follow-rat` 是 0.4 秒预警，`listen.rooted` 是命中后 0.6 秒的定身提示。只在首声提示鼠停步 |
| 稻草人时长（秒） | Scarecrow duration (s) | 守望者详情与流派提示均读取本局时长，默认 10 秒。稻草人使用机器厨师外观 |
| 快躲开，稻草人要报警了！ | Hide! Scarecrow alarm in … | `sentry.watched` 只显示给正在被看见的鼠，带剩余秒数。`sentry.alert` 只提示守望者稻草人所在位置 |
| 牧羊人、内鬼鼠 | Shepherd, Mole | 房规提示 `chef.mole-food`、内鬼提示 `mole.meal` 按食物每 10% 饱食度减 1 秒。只减当前报点剩余时间。空手换位窗口从命中起算 3 秒，与减冷却分开提示 |
| 长按、搬空笼 | Hold, Move empty cage | 靠近并对准合格空笼时，`cage.hold` 插入本机实际使用键，`cage.move` 显示动作名 |
| 追猎者、追猎、循迹加速中 | Hunter, Hunt, On trail | 开局流派、按冲刺键发动的技能、正顺着脚印加速的状态。追猎默认持续 20 秒。人数显示实际关押数，超过 3 只时另提示只按 3 只计 |
| 房间与救援 | Room & Rescue | 首页入口，设置人数和对抗模式的开笼规则 |
| 职业与任务 | Roles & Tasks | 首页入口。点名称看详情，右侧分别开关“职业对抗”和“原版任务增强” |
| 职业对抗 | Versus Roles | 全员职业、技能鼠上限、老鼠职业、厨师流派、厨师通用和强化鼠夹 |
| 原版任务增强 | Vanilla Task Enhancements | 随机任务点、随机复活法阵、扩展任务池、任务锁定及任务内容。只开任务时，全员同版才生效 |
| 老鼠职业、厨师流派 | Rat Roles, Chef Styles | 左侧名称打开详情，右侧开关决定是否入池。挣脱所需按键看格斗家，追猎看追猎者 |
| 厨师通用 | Chef Utilities | 按开局鼠数分档的冷却、抱鼠加速、屏息和搬空笼 |
| 应用本版平衡（8 项） | Apply balance (8 values) | 只恢复列出的 8 项，各详情页可单独恢复默认 |
| 强化鼠夹 | Enhanced traps | 在“职业对抗”下设置。受伤鼠看恢复还需走的米数，队友和厨师看各自可用的交互 |
| 原地复位鼠夹 | Reset trap in place | 厨师对准触发过的原夹，用放置键。复位不影响夹伤 |
| 处理夹伤、扶起队友并处理夹伤 | Treat injury, Revive and treat injury | 队友按住使用键 1 秒。后一句只在受伤鼠尚未清醒时出现 |
| 任务内容、电脑题型混排 | Task Variants, Mixed math puzzles | 进“原版任务增强”后点“任务内容”。题面复用原版字体和键盘，乘除写作 `x`、`/`，除法整除，缺项可在等号左侧 |
| 咬线换位、酒瓶重量变化、保险箱缺位提示 | Shuffle cable positions, Vary bottle weight, Missing safe digit | 同在“任务内容”，这三项需全员同版。酒瓶进度条提示能接力，保险箱用四位数字的总和提示缺位 |
| 地图与房间、对局类型 | Maps & Rooms, Match type | 地图扩展入口。可选原版餐厅、原房重组挑战、自定义地图挑战 |
| 原版餐厅、原版地图增强 | Original restaurant, Restaurant expansion | 关闭、随机或指定扩建房间。只加路，任务地点仍由原版或任务增强决定 |
| 桌间隔断 | Dining divider | 原版餐厅中独立于扩建的下一行。单开或叠加扩建时都显示。选挑战时隐藏 |
| 保留原布局、随机、靠厨房开洞、靠窗开洞 | Original layout, Random, Kitchen side, Window side | 依次对应 `Screen = 0、1、2、3`。随机只决定洞口方向，开局按本次实际方向提示 |
| 原房重组挑战、房间布局 | Remix challenge, Room layout | 随机只抽前五套，“鼠道厨房”需手选 |
| 自定义地图挑战、拼房地图、房主自带图 | Custom map challenge, Room map, Host drawing | 房主自带图对应 `Drawing = 4`。文件缺失或无效时核对回退原版餐厅的提示 |
| 随机任务点 | Shuffle goal sites | 左侧名称打开范围，右侧开关控制整组。设备固定时不再单列保险箱开关 |
| 扩展任务池 | More tasks | 左侧名称打开四项候选，右侧控制整组。默认选中 3/4，勾选后仍需抽中。关闭任务增强时预设可改，界面不报生效数量 |
| 两桌吹烛 | Candles at two tables | 默认关闭。双人桌和长桌各一次。`candles.long` 指还要去长桌，`ratlab.candle.long` 报告刚吹灭的是长桌蜡烛 |

[职业用词](../src/RatLab.Advanced/Words.cs)从枚举生成 `job.fighter` 与 `style.hunter`，房规、身份和技能提示共用这些名称。[房主设置](../src/RatLab.Advanced/Settings/HostOptions.cs)首次创建时两个总开关都关。旧配置缺少 `Match.Tasks` 时，首次读取沿用原 `Match.Enabled` 的值，之后分别保存。选挑战时，地图页和职业与任务页都会提醒短局暂停职业与任务增强。切回餐厅沿用原预设。

### 原版文字与换位提示

- [餐厅换位](../src/RatLab.Advanced/Restaurant.cs)沿用原版房间名。服务铃、酒瓶、保险箱移出原房时，任务标题去掉旧地点。安眠药、录像带与密码纸标明起点，拿走后不跟踪持有者。侦察标记不附起点。[保险箱数字之和](../src/RatLab.Advanced/SafeSum.cs)只加在已揭晓任务的长说明和鼠方按键提示中。
- [完成通知](../src/RatLab.Advanced/TaskBook.cs)保留原版姓名、音效与剩余任务数。移位的铃和酒瓶使用中性标题。德语保险箱移出吧台时，只将原版完成模板里的 `Bartresor` 换为 `Tresor`，再填玩家名。其他原版语言仍可能与回退英文并列。
- [两种地图挑战](../extensions/RatLab.Rooms/RoomHints.cs)按当局区域、家具或墙面重写任务提示。扩建与桌间隔断都不接管这些文字。[中途加入](../extensions/RatLab.Rooms/RoomsPlugin.cs)用固定英文原因识别断开事件，安装了对应模块的客机弹窗另取本机 `rooms.late`。配置文件里的编号说明与菜单排列顺序不同，不能按菜单下标推算配置值。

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
private void DrawPage(Panel panel) => panel.Note(Copy.Label("round.begin", Round.Id));
~~~

示例使用 [API](api.md) 的 `RatLab.API` 命名空间。注册入口时用插件 GUID 和词表键，避免把翻译后的标题用作路径。长期持有词表实例，在绘制或发出通知时再取值。缓存翻译后的字符串需要跟随语言和字体刷新。若只在开局时提示一次，不要为切语言再播一遍。

示例中的说明行通过 `Copy.Label` 传入带键的 [Caption](../src/RatLab.API/Caption.cs)。直接传已经格式化的字符串只会同步原文。可复用其他注册词表中的角色名，见[接口与参数](api.md#可翻译的界面)。数字仍取房主给出的值，客机无需执行插件的房规回调。

## 验收

- `python -B eng/verify.py --content-only` 检查键、列、占位与可抽身份。完整便携测试还会对照实际职业和计时。
- 在 [Windows 组合测试](maintenance.md#组合测试)中切换已打开的子页。按钮仍操作同一个配置，改语言前的旧点击不能落到另一项。取一次不存在的语言，核对回退。
- 离线词表和字体检查只能发现静态缺项。简中字体需要运行时补入部分字形，仍要在游戏中检查方框、截断和切换语言后的残留。手柄键名、玩家昵称和原版自带译文另测。
- 大厅使用中文房主、英文客机，再交换。对照同版、缺模块、版本不一致和固定字符串。核对数字、是否启用、选中房型和任务数均取房主值。让同版客机停在守望者详情页切换中英文，核对当前页、父页名和稻草人时长。打开“模块详情”，检查版本差异和翻页。关闭后应恢复普通暂停页。
- [单人练习](maintenance.md#隔离实机与真人联机)另测简中和英文。切换语言后查看[课程菜单](../extensions/Practice/PracticeHud.cs)、[陪练名字](../extensions/Practice/Exercises.cs)与[拼房小地图](../extensions/Practice/BranchMap.cs)的字体和文字，核对当前课程与进度没有重置。
- 在本机游戏副本确认模组入口、职业与流派详情、厨师通用、首次技能、临时观战、策反与结算。切换当前游戏语言、长按键名和分辨率，检查截断、方框、重复、右下角错误按键。房主和客机用不同语言，比较同一局号和同一事件的收件人。看见译文不等于理解正确。
- 分别看普通鼠和格斗家被抱、魔术师优先换位、厨师免疫和冷却，追猎者顺行、逆行和抱鼠，鼠方中夹并遇追猎，队友处理夹伤和厨师复位。核对挣脱次数、剩余米数、秒数和加耗百分比，换语言不应改动进度。另试双炉的 1/2 提示、男女厕各 0/4 至 4/4 的计数、同一对门连续留缝 8 秒的倒计时，两桌吹烛剩余桌型，以及四项任务的完成者姓名。确认英文指向还缺的一边。

[Microsoft 消息格式说明](https://learn.microsoft.com/en-us/globalization/internationalization/message-formatting)解释了把句子保留为可重排整体的理由。语言名、字体、不同帧之间的提示替换由本项目根据游戏行为决定。
