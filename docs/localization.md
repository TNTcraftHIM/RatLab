# 文本与翻译

每个玩家用自己的游戏语言读提示。同一个房间里，厨师可以读中文，客机可以读英文。房主只决定玩法和数值。客户端按收到的职业、物件、结果和时刻显示当地文字。玩家名保留原样，不拿翻译后的名称当协议、配置、存档或插件 ID。

## 本版覆盖

四个正式插件各自携带词表，随 DLL 加载。已有简体中文与英文。读取原版 `SokLoc.instance.CurrentLanguage`。先匹配表头中的原版语言名，繁中在没有独立翻译时借用简中，其他未覆盖语言回退英文。额外语言中空白的单元格回退英文。这里没有承诺完整的繁体翻译。

| 文字归属 | 可编辑源 |
| --- | --- |
| API 与设置外壳 | [返回按钮](../src/RatLab.API/Text/api.tsv)、[标题和大厅便签](../src/RatLab.Config/Text/config.tsv) |
| 房主规则 | [QoL](../src/RatLab.QoL/Text/qol.tsv) |
| 职业和按钮 | [名称与职责](../src/RatLab.Advanced/Text/roles.tsv)、[设置选项](../src/RatLab.Advanced/Text/settings.tsv) |
| 对局 | [技能与提示](../src/RatLab.Advanced/Text/hud.tsv)、[地点和事件](../src/RatLab.Advanced/Text/events.tsv) |

[英文上手指南](install.en.md)随完整包提供。独立练习房的教学文字、中文图鉴、平衡工作台和维护资料仍以中文为主。配置文件注释在初始化时生成。已交给原版的短通知可能会按原语言显示到期。要看平台页面的语言与披露，参阅[分发准备](distribution.md)。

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
- 在本机游戏副本确认菜单、设置、首次技能、临时观战、策反与结算。切换当前游戏语言、长按键名和分辨率，检查截断、方框、重复、右下角错误按键。房主和客机用不同语言，比较同一局号和同一事件的收件人。看见译文不等于理解正确。

[Microsoft 消息格式说明](https://learn.microsoft.com/en-us/globalization/internationalization/message-formatting)解释了把句子保留为可重排整体的理由。语言名、字体、不同帧之间的提示替换由本项目根据游戏行为决定。
