# 统一写法

命名、分层、数值、文案、界面、出错处理和提交，都按这一页写。每条规则写明原因、依据和怎么查。「人看」指还没有脚本能可靠判断，评审时由人核对。

代码里已经占多数的写法，只要说得通就沿用。要改规则，先改这一页，再改代码。外部资料都在 2026-12-31 打开核对过，后面的日期是原文标的更新日或版本。「房主」指项目作者 TNTcraft，后面的 `#编号` 是内部讨论的消息号，见[房主的决定](decisions.md)。

## 分层与职责

每个模块管什么见[架构](architecture.md)。下面是划分时的规则。

| 规则 | 为什么 | 依据 | 怎么查 |
| --- | --- | --- | --- |
| 一件事只由一个模块决定和写入，别处只读结果 | 两处都能写，迟早互相冲突 | [模块划分的依据](research/agent-engineering.md#模块划分和评审的依据) | 人看 |
| 功能插件只依赖 API，彼此不引用，也不编译对方的源码 | 少装一个插件，其余的还能用 | [依赖图](architecture.md#依赖图) | `eng/check.py` 的 `check_graph` |
| API 里不放具体玩法 | API 一改，所有插件都要跟着改 | [R2API 贡献指南](https://github.com/risk-of-thunder/R2API/blob/HEAD/CONTRIBUTING.md)，2022-12-18 | 人看 |
| 纯判断和计时放进模块的 `Rules/`，时间、随机数和场上事实由调用方传入。补丁只核对执行端和模式、读取对象、调用规则、执行效果 | 不开游戏也能测规则 | 现有写法 | `check_graph` 不许 `Rules/` 引用 Unity、联网和补丁库 |

## 命名

### 代码

| 规则 | 为什么 | 依据 | 怎么查 |
| --- | --- | --- | --- |
| 类型、公开成员和常量用 `PascalCase`，参数和局部变量用 `camelCase`，私有字段用 `_camelCase`。私有静态字段也用 `_camelCase`，不加 `s_`。只读的静态表用 `PascalCase` | 全仓已经这样写，再加一种前缀只会混用 | [C# 命名](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/identifier-names)，2026-12-04。它建议 `s_`，也允许项目自定 | 人看 |
| 类型用名词，方法用动词，布尔值用肯定说法，事件用动词，过去时表示已经发生 | 不看实现也能猜对用法 | [.NET 成员命名](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/names-of-type-members)，2023-10-03 | 人看 |
| 公开接口不用缩写，也不用一个词指两样东西。`RatLab.API` 是已有的程序集名，保留 | 外部作者没有我们的上下文，发布后也很难改 | [.NET 通用命名](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/general-naming-conventions)，2023-10-03 | 人看 |
| 一个文件一个主要类型，文件名就是类型名。拆开的类型写成 `类型.部分.cs` | 按名字就能找到文件 | 现有写法 | 人看 |
| Harmony 要求的参数名和原方法的参数名照抄 | 写错就注入不进去 | 现有写法 | [本机契约检查](maintenance.md#分层验证) |

### 发布后很难改的名字

改了这些，别人的插件、旧设置或联机就会断开。公开发布前要逐个看过。

| 规则 | 为什么 | 依据 | 怎么查 |
| --- | --- | --- | --- |
| 正式插件的 GUID 写 `ratlab.模块名`，全小写，发布后不改。`ratlab.` 只留给本仓库的正式插件，示例用 `example.` 开头 | 依赖和大厅核对都按 GUID 认插件，大厅还把 `ratlab.` 开头的当成自己的模块 | [BepInEx 插件入门](https://docs.bepinex.dev/articles/dev_guide/plugin_tutorial/2_plugin_start.html)，无日期。它建议反写域名，但不强制 | 人看 |
| 设置的节名和键名用英文 `PascalCase`。新键的时长以单位结尾，整秒用 `Seconds`，十分之一秒用 `Tenths`，冷却用 `Cd`。其他单位写进这项设置的说明。早先没写单位的键照旧，不为统一去改名。职业接口里作者起的数值键用小写，见[字段怎么分层](role-api.md#字段怎么分层) | 有人直接改配置文件，键名要看得出填几 | [BepInEx 配置教程](https://docs.bepinex.dev/articles/dev_guide/plugin_tutorial/4_configuration.html)，无日期。`Cd` 是现有多数写法 | 人看 |
| `Job`、`ChefStyle`、`TarotCard` 的成员名和 `Tuning` 的字段名就是设置键，改名等于改键 | 改了名，玩家存的旧设置就读不到了 | [发布后如何维护扩展](api.md#发布后如何维护扩展) | 人看。代码和测试都用 `nameof`，一起改名时测试照样通过 |
| 词表键写成 `分组.用连字符的名字`，全小写。`ratlab.` 开头的键同时是联机警报的编号，不能单独改 | 同组的词排在一起，也不会撞名 | 现有写法 | `eng/test_localization.py` 查字符和重复，分组由人看 |

### 玩家看到的名字

| 规则 | 为什么 | 依据 | 怎么查 |
| --- | --- | --- | --- |
| 一样东西在一种语言里只有一个名字，名词对照见[词汇表](localization.md#职业用语与显示位置) | 玩家要靠名字喊话和查手册 | 房主 #13433，[Apple 写作指南](https://developer.apple.com/design/human-interface-guidelines/writing)，2025-12-16 | 人看 |
| 新职业先定英文名，要是真的职业、职位、幻想游戏里的职业，或者一个现成的单词，例如 Medium、Warden、Shaman、Wisp。再倒推中文名，一眼能懂就好，不为整齐硬加后缀 | 现成的词自带人物感，也不会各叫各的 | 房主 #14268、#14269、#14272 | 人看 |
| 同一个菜单里的选项，中文和英文都不能重名。词表里两行完全相同时，说明为什么要两行 | 重名的选项分不出差别 | 同上 | 人看 |
| 代码里的名字可以和显示名不同，例如 `Fighter` 显示为「格斗家」。界面上不出现代码名、错误码和设置键。要玩家自己放的文件名和目录可以写 | 玩家看不懂，也没法照着做 | [Windows 应用文案](https://learn.microsoft.com/en-us/windows/apps/design/style/writing-style)，2026-06-27 | 人看 |

## 协议与兼容

哪些格式会被别的版本读到、改动时怎么做，见[兼容规则](compatibility.md)。消息布局见[协议](protocol.md)。

## 数值与常量

| 规则 | 为什么 | 依据 | 怎么查 |
| --- | --- | --- | --- |
| 有含义的数要起名字，旁边写单位和来源。0、1 和取一半这类一眼能懂的不用 | 后来的人才知道能不能改 | 房主 #13070 | 人看 |
| 来源从五种里选：原版实测、推算、平台限制、房主决定、待试玩。凭手感先填的数写「待试玩」 | 没验证过的数不能看着像验证过 | 房主 #13070 | 人看 |
| 同一个量只写一处，别处引用它 | 改了一处漏一处，两边就对不上 | [模块划分的依据](research/agent-engineering.md#模块划分和评审的依据) | 人看 |
| 改数值时，沿一次操作核对单位、计时起点和收发两端 | 单位差十倍、计时起点不同，只看一处看不出来 | 现有写法 | `tests/RatLab.Tests` 和 `guide/test_budget.py` 核对默认值 |

玩家能感觉到的数，来源都登记在[数值从哪来](research/numbers.md)。改数时同一次提交改那一行。

**交互距离按动作分。** 写清哪端判定、从哪量到哪、沿什么方向。原版交互读取当前角色或物件的参数。瞄准物品时优先取射线或球形投射最先命中的可用碰撞面，并检查遮挡。指定目标由房主复核，失效就取消，不能改选旁边的目标。贴身、自动找人和房主复核各按[自己的量法](research/numbers.md#交互距离)命名，数值相同也要先核对含义再共用。给某个动作放宽判定时，注明放宽哪个方向、为什么、怎么测。不要把估算的网络往返时间换成所有动作的通用余量。

## 文案

怎样措辞见[文案写法](game-copy.md)，怎样加翻译见[多语言与词表](localization.md)。这里只管格式。

| 规则 | 为什么 | 依据 | 怎么查 |
| --- | --- | --- | --- |
| 只写玩家现在能做什么、结果是什么，不解释原理 | 对局里没时间读 | 房主 #13139，[微软十条要点](https://learn.microsoft.com/en-us/style-guide/top-10-tips-style-voice)，2026-10-15 | 人看 |
| 中文用全角标点。中文和英文、数字、按键之间空一格。填人名、职业名或地名的参数两边不空 | 混排时看得清，名字读起来又是一句话 | [W3C 中文排版需求](https://www.w3.org/TR/clreq/)，2026-11-04 草案 | 词表由 `eng/test_localization.py` 查。全角标点，以及不带数字格式的参数该不该空格，由人看 |
| 对局里的字只写现在用得着的：为什么按不了、现在该按什么、别处看不到的情况。技能怎么用写在开局介绍和设置页 | 正打着没空读说明书，读过一遍的人也不用再看 | 房主 #15403、#15412 | 冒烟逐个职业查就绪时那一行是空的，其余人看 |
| 对局提示的中文句末不加句号。设置说明写成完整句子，加句号 | 提示一闪而过，少一个符号就少读一点 | [Netflix 简中字幕规范](https://partnerhelp.netflixstudios.com/hc/en-us/articles/215986007)，2025-07-04 | 人看 |
| 英文的完整句子加句点，标签和按钮不加 | 有没有句点能区分说明和标签 | [Windows 应用文案](https://learn.microsoft.com/en-us/windows/apps/design/style/writing-style)，2026-06-27 | 人看 |
| 英文只大写第一个词。职业、牌、模块和地图的名字算专名，可以每个词大写，同一张列表里只用一种 | 全站只认一种写法，玩家扫得快 | [微软大小写规则](https://learn.microsoft.com/en-us/style-guide/capitalization)，2026-10-15 | 人看 |
| 用阿拉伯数字。数字范围中文用 `～`，英文用 `–`。负数用 `−`，倍数用 `×` | 减号、连字符和范围号长得像，容易读错 | [微软数字规则](https://learn.microsoft.com/en-us/style-guide/numbers)，2026-10-15。[微软简中指南](https://aka.ms/chinese-simplified-styleguide)，2024 | 词表由 `eng/test_localization.py` 查，网页和文档由人看 |
| 秒数中文写「3 秒」，英文写 `3s`。对局里一行只说一件事，不用 ` · ` 把两件粘在一起。设置页和清单里并列的两段才用它，两边各一个空格 | 同一种信息每次长得一样 | 现有写法 | 词表由 `eng/test_localization.py` 查，网页和文档由人看 |

## 界面

用什么控件、放在哪里、谁给谁让位，见[控件库](controls.md)。

| 规则 | 为什么 | 依据 | 怎么查 |
| --- | --- | --- | --- |
| 1080p 下正文不小于 18 像素，其他分辨率按比例算。自动缩小只留给长名字和长键名，写不下先删字 | 坐得远或视力差的人也要看得见 | [XAG 101](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-101-text-display)，存档页 2026-12-02 | 对局里的字照原版的 26 号写，1080p 下约 22 像素，长句最多缩到 21 号。用 `-ratlab-hud-check` 的图廊量 |
| 文字与底色的对比度至少 4.5:1，禁用的控件至少 3:1。直接压在场景上的字在后面垫一层黑影，不描边，描边会把笔画吃细 | 场景有亮有暗，要按最差的底色算 | [WCAG 2.2](https://www.w3.org/TR/WCAG22/) 1.4.3，2024-12-12。[XAG 102](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-102-contrast)，无日期 | 网页由 `guide/test_brand.py` 查，游戏内由人算 |
| 图标和标记与周围的对比度至少 3:1，按最亮的地面算。达不到就自带深色底 | 手电照着的浅色地板上，金色和蓝色都看不清 | WCAG 2.2 的 [1.4.11](https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html)，2026-11-16 | 人从实拍里取色算 |
| 颜色只作辅助，去掉颜色也要能从文字、图标或位置看懂 | 有人分不清颜色 | [XAG 103](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-103-additional-cues)，无日期。WCAG 2.2 的 1.4.1 | 人看灰阶截图 |
| 提示的停留时间按字数算，中文每秒最多 9 个字，英文每秒最多 20 个字符，再短也不少于六分之五秒。跟着倒计时结束的提示除外 | 这是看字幕的速度上限，边操作边看只会更慢 | Netflix [简中](https://partnerhelp.netflixstudios.com/hc/en-us/articles/215986007)、[英文](https://partnerhelp.netflixstudios.com/hc/en-us/articles/217350977)和[通用](https://partnerhelp.netflixstudios.com/hc/en-us/articles/215758617)字幕规范，2025 | 能用脚本查，还没加 |
| 灯光和画面一秒内闪动不超过 3 次。亮度来回变化一成以上就算闪一次 | 快速闪光可能诱发癫痫 | [WCAG 2.3.1](https://www.w3.org/WAI/WCAG22/Understanding/three-flashes-or-below-threshold.html)，2025-09-17。[XAG 118](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-118-photosensitivity)，存档页 2026-12-02 | 人看录屏。几条波形相乘时，只看代码里的频率会算错 |
| 要瞄地方的技能，按住键看预览，松开才放，快点一下也照样放。只有施放的人看得到预览，不按时画面上什么都不留。不用瞄地方的技能一按就放 | 先看清落点再放，平时不挡视野 | 房主 #16015、#16017。[《英雄联盟》的带指示器快速施法](https://wiki.leagueoflegends.com/en-us/Settings)，无日期。快点也能放，所以不强迫长按，见 [XAG 107](https://learn.microsoft.com/en-us/xbox/accessibility/xbox-accessibility-guidelines/107) | 人看 |
| 准星、目标区、按键和剩余进度不能被遮住。间距和避让用 `HudArt` 现有的方法 | 遮住了就没法操作 | [对局里先看哪里](controls.md#对局里先看哪里) | 人看，步骤见[改完怎么查](controls.md#改完怎么查) |

### 对局里的提醒

加进来的东西要像原版自己画的，这是[房主定的](decisions.md#文案和界面)。先量原版的字号、颜色和位置，再照着写。

**大叹号是警报，小叹号是鼠刚才在这儿，黑牌写是什么、在哪。**

| 场景里 | 用在哪 | 声音 |
| --- | --- | --- |
| 原版叹号，大小和样子不改 | 真的出事了：鼠夹响、毒饵被拿、开笼失手、微波炉和马桶等任务警报、机器厨师抓到鼠、放逐者的圈 | 原版警报 |
| 同一个叹号，六成大小 | 鼠刚才在这儿，可能已经走了：敲锅、追猎分析、内鬼报点、放逐失败回场。不跳动，越旧越淡，同一只鼠只留一个，新的位置顶掉旧的 | 不响 |
| 原版键帽那种黑圆角牌 | 侦察到的任务、笼子的新位置、中毒的队友，还有叹号下的「毒饵被拿」和「鼠夹响了」 | 不响 |

不画别的符号，原版也没有鼠或爪印的图标。叹号下只有在会改变厨师怎么做时才挂牌子，二到四个字。「高塔」不挂，写了就泄底。标记和牌子都不压住评分框、技能条和按键行，也不盖准星。准星只有原版的白点。

| 位置 | 只放什么 |
| --- | --- |
| 正中 | 现在就得躲、停、跑或按键，或者自己突然变了，例如被定住、被换走、伪装掉了。40 号，同时只有一条，危险的优先 |
| 左下 | 我自己：技能为什么用不了、还剩多久、刚才成没成。26 号，紧贴技能条往上排，最多三行。技能就绪又没别的事就空着，不介绍技能，也不报设置里的数字 |
| 左上 | 全队任务：做什么、去哪、做到几分之几。任务暂停的倒计时跟在清单下面，离开清单就看不出它在说什么 |
| 上方正中 | 只有开局介绍、选流派、塔罗牌和小游戏 |
| 右上 | 别处发生的事，不用立刻反应 |
| 右下 | 准星对着的东西能按什么 |

要立刻反应的字不能只放在角落，那里[离视线太远](https://gameaccessibilityguidelines.com/avoid-placing-essential-temporary-information-outside-the-players-eye-line/)（无日期）。同一件事只在一处说，新提醒先对着这两张表选位置，都不合适就先问要不要加。

同一件事用文字说一次就够，技能条右侧写了，上面就不再写。

压在场景上的字都是白的，只有危险用原版饥饿条的红橙。不按职业加颜色。技能条的底色另有意思，职业靠图标认。网页的颜色只从 `guide/brand.css` 取。

| 技能条的颜色 | 表示 |
| --- | --- |
| 绿 | 现在能用 |
| 金 | 正在进行 |
| 灰 | 冷却、暂时用不了 |
| 红橙 | 离体快撑不住 |

屏幕上的描边和烟雾是技能本身，不算提醒：侦察看到的厨师是蓝的，灵体和魔法是紫的。

## 出错处理

学 Erlang 的做法，来自房主 #14213。干活的代码遇到不该发生的情况就直接失败，由外面一层统一收拾。Erlang 的[外层进程](https://www.erlang.org/doc/system/sup_princ.html)（OTP 29.2.1）会重启出错的部分。我们跑在别人的游戏里，外层只能停用出错的部分，或退回原版规则。

| 规则 | 为什么 | 依据 | 怎么查 |
| --- | --- | --- | --- |
| 数据只在进来时查一次。入口有四处：联机消息、玩家的文件、配置、第三方插件的回调和参数。之后内部代码相信调用者 | 层层都查，读的人分不清哪一道才管用 | [Armstrong 论文](https://erlang.org/download/armstrong_thesis_2003.pdf)附录 B 3.13，2003-12 | 人看 |
| 内部错误要冒出来。不吞异常，不重复判空，不用默认值盖住 | 带着错误状态跑下去，比当场失败更难查 | 同上 4.4 节，[.NET 异常实践](https://learn.microsoft.com/en-us/dotnet/standard/exceptions/best-practices-for-exceptions)，2026-03-30 | 空的 `catch` 能用脚本数，其余人看 |
| 只有下表的外层接住所有异常。别处只接说得出名字、也知道怎么办的那一种。要先还原现场时，还原后用 `throw;` 原样抛出 | 接得太宽，会把没想到的错误也藏起来 | [.NET 标准异常](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/using-standard-exception-types)，2023-10-03。[CA1031](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1031)，2026-12-04 | 脚本能列出新增的宽 `catch`，是否合理人看 |
| 新加一道检查，要在注释或提交说明里写出它挡住的错误，这个错误要真发生过或能复现。写不出来就不加 | 说不出理由的检查没人敢删 | 房主 #14213 | 人看 |
| 日志写明模块和出错的地方，保留完整异常。修之前先写出最短的复现步骤 | 玩家发来的往往只有日志 | [先选检查](../CONTRIBUTING.md#先选检查) | 人看 |

**Unity 里有几种检查是该写的。** 对象会被销毁，换场景时会消失，玩家随时可能掉线。这些是正常情况，不算多余的防备。已销毁的对象与 `null` 比较时算相等，但 `?.` 和 `??` 认不出来，所以用 `== null` 或 `if (obj)`。依据是 [Unity 6000.0 手册](https://docs.unity.com/en-us/engine/6000.0/manual/scripting/get-started/fundamental-unity-types/class-object)。

现在真正接住异常的地方有这些。

| 哪里 | 接住以后 |
| --- | --- |
| 插件启动，`PluginPatches` | 撤掉已打的补丁，只停用这个插件，日志写出 GUID。随包插件比 API 旧时，还写出两边的版本 |
| `Round` 事件的订阅者 | 日志写出是哪个方法，其他订阅者照常收到 |
| 后台采集房规 | 跳过出错的模块，连续出错只记一次 |
| 开局搭地图，`RoomsPlugin` | 地图确认前出错，本局用原版餐厅。确认后出错，全员返回大厅 |
| 决斗、放逐和猜碗的场地 | 拆掉场地，取消这次技能，本局继续 |
| 收尾，`Cleanup` | 每一项都试着归还，最后把异常照原样抛出 |

职业和任务的开局也有这一层。`Plugin.StartMatch` 中途出错时收掉本局的职业和任务，提示房主这一局用原版规则，日志留下完整异常。

## 文档

文档分几层、每件事归谁写，见[文档地图](README.md)。

| 规则 | 为什么 | 依据 | 怎么查 |
| --- | --- | --- | --- |
| 一件事只写一处，别处放链接 | 两份说法迟早不一样 | [文档地图](README.md) | 链接由 `eng/check.py` 查，重复人看 |
| `RatLab.API` 的公开类型和成员写 `///`，说明何时能调用、返回什么 | 外部作者只看得到接口 | [Jötunn 贡献指南](https://github.com/Valheim-Modding/Jotunn/blob/dev/CONTRIBUTING.md)，2023-08-23 | 能用脚本数，还没加 |
| 注释写为什么，不复述代码 | 代码已经写了做什么 | [Google 代码评审指南](https://google.github.io/eng-practices/review/reviewer/looking-for.html)，无日期 | 人看 |
| 示例按正式插件的标准写：中英词表齐全，不把错误码给玩家看，默认不覆盖玩家的文件 | 别人会整段照抄 | 房主 #14078 | 人看 |

## 改动与交付

| 规则 | 为什么 | 依据 | 怎么查 |
| --- | --- | --- | --- |
| 提交标题写 `类型(范围): 结果`，用英文。类型用 `feat`、`fix`、`docs`、`test`、`refactor`、`perf`、`build`、`chore`。末尾加 `[skip ci]` | 扫一眼就知道动了什么 | [约定式提交 1.0.0](https://www.conventionalcommits.org/en/v1.0.0/) | 能用脚本查，还没加 |
| 正文写为什么改。旧插件或旧设置不能再用时，标题的冒号前加 `!` | 标题说不清原因，不兼容又必须看得见 | 同上，[Google 改动说明](https://google.github.io/eng-practices/review/developer/cl-descriptions.html)，无日期 | 人看 |
| 说做完时，附上跑过的命令、结果和没测的部分 | 只说「做完了」没法复核 | [提交、复核与交接](../CONTRIBUTING.md#提交复核与交接) | 人看 |
| [变更记录](../CHANGELOG.md)写给玩家，按版本分节，公开版写上发布日期。不兼容和删掉的东西写在最前 | 玩家升级前先看会不会坏 | [Keep a Changelog 1.1.0](https://keepachangelog.com/en/1.1.0/) | 人看 |
| 版本号用三段数字，五个插件相同。发布过的号码不再换内容 | 联机要靠版本号认出同一批文件 | [语义化版本 2.0.0](https://semver.org/) | `eng/test_package.py` |
