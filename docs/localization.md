# 文本与翻译

对局提示跟随每位玩家的游戏语言。客户端按收到的职业、物件、结果和时刻显示本机文字。翻译后的名称不作为协议、配置、存档或插件 ID。

[大厅只读页](design.md#大厅房规与模组状态)的设置页名和选项名使用房主发布的文字。客机用自己的语言显示“房主设置 · 只读”、开关状态、导航和模组状态。状态页里的模块名沿用插件 ID，玩家名从本机角色读取，过滤控制字符并截短过长的名字。

## 本版覆盖

四个正式插件各自携带词表，随 DLL 加载。已有简体中文与英文。读取原版 `SokLoc.instance.CurrentLanguage`。先匹配表头中的原版语言名，繁中在没有独立翻译时借用简中，其他未覆盖语言回退英文。额外语言中空白的单元格回退英文。这里没有承诺完整的繁体翻译。

| 文字归属 | 可编辑源 |
| --- | --- |
| API 与设置外壳 | [模组状态、模块详情和返回按钮](../src/RatLab.API/Text/api.tsv)、[标题、客机只读页和大厅便签](../src/RatLab.Config/Text/config.tsv) |
| 房主规则 | [QoL](../src/RatLab.QoL/Text/qol.tsv) |
| 职业和按钮 | [名称与职责](../src/RatLab.Advanced/Text/roles.tsv)、[设置选项](../src/RatLab.Advanced/Text/settings.tsv) |
| 对局 | [技能与提示](../src/RatLab.Advanced/Text/hud.tsv)、[地点和事件](../src/RatLab.Advanced/Text/events.tsv) |
| 交互和额外任务 | [搬笼长按提示](../src/RatLab.Advanced/Text/cage.tsv)、[鼠夹复位、处理夹伤与扶起](../src/RatLab.Advanced/Text/traps.tsv)、[两厕进度](../src/RatLab.Advanced/Text/bonus.tsv) |

[英文上手指南](install.en.md)随完整包提供。独立练习房的教学文字、中文图鉴、平衡工作台和维护资料仍以中文为主。配置文件注释在初始化时生成。已交给原版的短通知可能会按原语言显示到期。要看平台页面的语言与披露，参阅[分发准备](distribution.md)。

## v16 用语与显示位置

同一个功能在房规里写名称，在交互键旁写玩家现在能做的动作。练习中的辅助键只写进练习教程。其他语言先对照本机实际界面和[玩法手册](design.md)。

| 中文 | English | 用在哪里 |
| --- | --- | --- |
| 房主设置 · 只读 | Host rules (read-only) | 客机通过 F8 或模组设置便签打开的面板 |
| 模组状态、模块详情 | Mod status, Module details | 先看全员报告概况，再逐人核对已上报的版本 |
| 未检测到、缺少 | Not detected, Missing | 前者缺少可比较的报告，后者有报告但缺少房主清单中的模块 |
| 大力士、力量、冲锋 | Strongman, Power, Rush | 开局身份、本人资源、嘲讽键动作。力量按点数，体力用于冲刺，饱食度由进食恢复 |
| 敲锅预警、听声标记 | Echo warning, Echo mark time | 首声预警默认 1.8 秒，两声标记默认各 1.5 秒。内鬼报点沿用标记时长 |
| 第二声、定身 | Second strike, Root | 首声命中后提示追加期限。`listen.follow-rat` 是 0.4 秒预警，`listen.rooted` 是命中后 0.6 秒的定身提示。只在首声提示鼠停步 |
| 稻草人时长 | Scarecrow time | 厨师参数与流派提示均读取本局时长，默认 10 秒。假人使用机器厨师外观 |
| 牧羊人、内鬼鼠 | Shepherd, Mole | 房规提示 `chef.mole-food`、内鬼提示 `mole.meal` 共用每份食物最多减 3 秒的数值。只减当前报点剩余时间 |
| 按住瞄准、松开投掷 | Hold to aim, Release to throw | 投手持有合格投掷物后显示第一句，保持瞄准时显示第二句 |
| 长按、搬空笼 | Hold, Move empty cage | 靠近并对准合格空笼时，`cage.hold` 插入本机实际使用键，`cage.move` 显示动作名 |
| 追猎者、追猎、循迹加速中 | Hunter, Hunt, On trail | 开局流派、按冲刺键发动的技能、正顺着脚印加速的状态。追猎剩余秒数和脚印能保留多久是两个数 |
| 冲锋与追猎参数 | Rush & Hunt | 第四个技能参数页。两项冲锋、三项追猎。追猎的分档冷却仍在“厨师参数” |
| 强化鼠夹 | Enhanced traps | “地图与任务”中的开关。受伤鼠看恢复还需走的米数，队友和厨师看各自可用的交互 |
| 原地复位鼠夹 | Reset trap in place | 厨师对准触发过的原夹，用放置键。复位不影响夹伤 |
| 处理夹伤、扶起队友并处理夹伤 | Treat injury, Revive and treat injury | 队友按住使用键 1 秒。后一句只在受伤鼠尚未清醒时出现 |
| 电脑题型混排 | Mixed math puzzles | “地图与任务”中的开关。题面复用电脑原有字体和键盘，乘法写作 `x`，问号可以在等号左侧 |
| 额外任务 | Bonus goals | 房主启用，整局抽一项。两厕进度为 1/2 时提示尚缺的一侧。男厕已投，提示去女厕，英文用 `women's toilet` |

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

private void Draw(Panel panel) => panel.Page(Copy, "settings.title", DrawPage);
private void DrawPage(Panel panel) => panel.Note(Copy.Format("round.begin", Round.Id));
~~~

示例使用 [API](api.md) 的 `RatLab.API` 命名空间。长期持有词表实例，在绘制或发出通知时再取值。缓存翻译后的字符串需要跟随语言和字体刷新。若只在开局时提示一次，不要为切语言再播一遍。

## 验收

- `python -B eng/verify.py --content-only` 检查键、列、占位与可抽身份。完整便携测试还会对照实际职业和计时。
- 在 [Windows 组合测试](maintenance.md#组合测试)中切换已打开的子页。按钮仍操作同一个配置，改语言前的旧点击不能落到另一项。取一次不存在的语言，核对回退。
- 大厅使用中文房主、英文客机，再交换。客机在只读页翻到子页，核对选项名跟随房主，开关状态跟随客机。打开“模块详情”，检查版本差异、上一页和下一页。关闭后应恢复普通暂停页。
- 在本机游戏副本确认菜单、四个参数页、首次技能、临时观战、策反与结算。切换当前游戏语言、长按键名和分辨率，检查截断、方框、重复、右下角错误按键。房主和客机用不同语言，比较同一局号和同一事件的收件人。看见译文不等于理解正确。
- 分别看大力士空手、持物、力量不足和冷却，追猎者顺行、逆行和抱鼠，鼠方中夹并遇追猎，队友处理夹伤和厨师复位。核对力量点数、剩余米数、秒数和加耗百分比，换语言不应改动进度。另试男女厕两种 1/2 提示和缺纸回退，确认英文指向还没投过的一边。

[Microsoft 消息格式说明](https://learn.microsoft.com/en-us/globalization/internationalization/message-formatting)解释了把句子保留为可重排整体的理由。语言名、字体、不同帧之间的提示替换由本项目根据游戏行为决定。
