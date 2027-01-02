# 文本与翻译

**在原版游戏设置里选语言。** Rat Lab 没有单独的语言开关。对局提示跟随每位玩家的游戏语言，客户端按收到的职业、物件、结果和时刻显示本机文字。翻译后的名称不作为协议、配置、存档或插件 ID。

## 菜单或技能条里出现方框

先在 `Player.log` 查 `The character with Unicode value`，记下码位、字体和控件名。对照词表确认缺的是标签本身的字，还是填入的玩家名。原版简中菜单、技能条和世界文字共用一份动态字体。源字体有字、当前纹理页还有位置、游戏已生成这个字形是三件不同的事。

[词表补字](../src/RatLab.API/TextTable.Font.cs)在首次读取简中列且游戏字体就绪后执行。只为该表未生成的字符临时打开多页图集，完成后恢复原设置。同一张表遇到新字体对象才会重新准备。不会读系统字体，也不会把任意玩家名送去批量生成。看到 `[RatLab]` 的补字警告时，先核对词表名、缺字和游戏版本。字体文件本身不支持的字符仍需改用有字形的等义文案。

发布前运行[字形回归测试](../tests/RatLab.Tests/Transport/FontTests.cs)。实机先看房型再看技能条，重开后调换顺序。先观察自然打开时的控件，再加载全量词表，避免预先生成的字形掩盖问题。检查用到第二页图集的「就绪」和「伪装」时，连同字底阴影一起看。测试时保留有其他字符的昵称，区分 `Label`、`Time` 和 `FriendName` 的警告。

**F8 里的设置跟谁走？** 房主决定可见的页面、开关、数字和地图。客机在[大厅只读页](design.md#大厅房规与模组状态)用自己的游戏语言查看同版模块的标题、说明和选项。缺少对应模块、模块未注册或版本不同时，整个模块保留房主原文。同版模块中，缺少[翻译标签](protocol.md#房规翻译标签)或核对失败的行保留房主原文，选择项的标题和当前值一起回退。开关状态、页签和「玩家」页仍用客机语言。「玩家」页的模块名沿用插件 ID，玩家名取自本机已有角色，过滤控制字符并截短过长的名字。

以简中房主、英文客机为例。按[只读页用例](../tests/RatLab.Smoke/LobbyScenarios.cs)，两端 Advanced 同版时，客机在「本局」页看到 *Versus roles*。客机只有 API 与 Config 时，这一行显示房主的原文「职业对抗」。切换语言后，正在看的页签、选中的那一项和数值都应保留。浏览和切换语言都不会写入客机预设。

## 本版覆盖

联机词表提供简体中文和英文。按模块的 `Text/*.tsv` 统计，每张表单独计键。例如 `roles.tsv` 的 `job.wisp` 是职业名，`settings.tsv` 的同名键是技能说明。用[词表检查](#验收)核对当前源码，另在实机检查字形和排版。联机房规以[实际设置](../src/RatLab.Advanced/Settings/HostOptions.cs)为准。

[搬空笼](playtest.md#侦察帧率和搬空笼提示)读条结束却没有合格笼位时，[21 号事件](protocol.md#cast)只给厨师本人，不带译文或地点。厨师端按本机语言读取 `hud.tsv` 的 `cage.no-site`。英文显示 “No open spot. Release and try again.”，简中显示「没有空位，松开再试」。

[取词逻辑](../src/RatLab.API/TextTable.cs)读取原版 `SokLoc.instance.CurrentLanguage`，按原版语言名精确匹配表头。当前各表都没有独立繁中列，选择繁体中文时显示简体中文。其他未覆盖语言、语言尚未初始化或已匹配列里的空白单元格均回退到英文。原版自带文字仍按原版规则显示。

| 模块 | 可编辑源 |
| --- | --- |
| API | [页签、玩家名单与恢复默认](../src/RatLab.API/Text/api.tsv) |
| Config | [标题、只读入口、开关和大厅便签](../src/RatLab.Config/Text/config.tsv) |
| QoL | [开场介绍、人数与开笼规则](../src/RatLab.QoL/Text/qol.tsv) |
| Advanced | [名称与职责](../src/RatLab.Advanced/Text/roles.tsv)、[职业与任务设置](../src/RatLab.Advanced/Text/settings.tsv)、[厨师选流派](../src/RatLab.Advanced/Text/choice.tsv)、[开局教学](../src/RatLab.Advanced/Text/intro.tsv)、[技能与提示](../src/RatLab.Advanced/Text/hud.tsv)、[塔罗牌](../src/RatLab.Advanced/Text/tarot.tsv)、[猜碗](../src/RatLab.Advanced/Text/gamble.tsv)、[时机判定](../src/RatLab.Advanced/Text/timing.tsv)、[地点和事件](../src/RatLab.Advanced/Text/events.tsv)、[搬笼](../src/RatLab.Advanced/Text/cage.tsv)、[鼠夹与救助](../src/RatLab.Advanced/Text/traps.tsv)、[任务书与完成提示](../src/RatLab.Advanced/Text/tasks.tsv)、[旧试验保留的酒龙头与饮酒词条](../src/RatLab.Advanced/Text/pour.tsv)、[扩展任务现场警报](../src/RatLab.Advanced/Text/service-alerts.tsv) |
| Rooms | [餐厅布局、手选地图、扩建房间、桌间隔断和加载提示](../extensions/RatLab.Rooms/Text/rooms.tsv) |

### 练习、离线工具与说明书

- **单人练习**的[专用词表](../extensions/Practice/Text)，提供简体中文和英文。[目录](../extensions/Practice/Text/catalog.tsv)维护分组、可展开行和场景说明，[菜单](../extensions/Practice/Text/menu.tsv)维护导航与返回。部分选项名取自[课程](../extensions/Practice/Text/practice.tsv)、[房间](../extensions/Practice/Text/lessons.tsv)和厨师流派名。[练习项目](../extensions/Practice/RatLab.Practice.csproj)复用 Advanced、QoL 和 Rooms 的词表，排除大厅设置用的 `settings.tsv`。
- **抓捕与救援 → 鼠夹与救援 → 笼门装夹**（Catch & rescue → Traps & rescue → Trap the cage lock）。「在锁上装夹」（Trap the lock）和「解除鼠夹」（Disarm trap）均取 `Interact_RMB`，开锁取 `Interact_Use`。按 T 换人。读条中[课内提示](../extensions/Practice/PracticeHud.cs)先告诉鼠松开哪个键，再给拆夹键，同时提醒切换会中断开锁。`locktrap.risk` 的 `{1:0%}` 显示实际触发进度。
- [练习手册](../extensions/Practice/README.md)附英文快速入门。游戏内换语言不会重命名「进入练习房」快捷方式。
- 旧版地图编辑器和 Tiled 模板只供离线研究及复核旧版，当前联机包不包含这些工具或地图文件导入入口。
- **完整包**共 30 项。`RatLab-Docs/` 只放 BepInEx 原厂变更记录、项目许可、第三方声明和附带源码。[中文说明书](install.md)、[英文上手指南](install.en.md)、[地图指南](../extensions/RatLab.Rooms/安装说明.txt)和中文[图鉴](../guide/template.html)都不随包发，玩家到 GitHub 看。[平衡工作台](../guide/balance.html)与维护资料留在仓库，以中文为主。
- **中英职业速查**是可单独转给朋友的离线网页。运行 `python -B guide/build.py`，打开 `.artifacts/guide/RatLab-Roles.html`。按语言和设备选择默认键位，包含普通鼠、内鬼和可选职业。[生成器](../guide/role_cards.py)共用职业顺序、名称、开场提示和默认值，不读玩家配置。改键与房主调参以游戏内为准。此页不进安装包，玩家看 GitHub 上的[职业手册](guide/roles.zh-CN.md)。

### GitHub 上的玩家手册

首页的职业表、[职业手册](guide/roles.zh-CN.md)和[地图手册](guide/maps.zh-CN.md)里，标着 `<!-- 名字:start` 的部分由[生成器](../guide/handbook.py)从词表和源码默认值填写，两种语言一起出。标记外的文字直接改页面。

- 职业名、开场提示和地图说明改[正式词表](../src/RatLab.Advanced/Text)和[地图词表](../extensions/RatLab.Rooms/Text/rooms.tsv)。
- 一句话介绍、被抓后和怎么对付改[手册词表](../guide/Text/handbook.tsv)。职业名、按键和数值写成 `{job.scout}`、`{both.Taunt}`、`{FighterCd}`，不要手打。
- 改完运行 `python -B guide/handbook.py`，把页面一起提交。忘了重新生成，[测试](../guide/test_handbook.py)会失败。

配置文件注释在初始化时生成。已交给原版的短通知可能会按原语言显示到期。要看平台页面的语言与披露，参阅[分发准备](distribution.md)。

## 职业用语与显示位置

称呼人物用职业名，提示按键用动作名。下表列出[职业词表](../src/RatLab.Advanced/Text/roles.tsv)中的11 种开局鼠职、策反身份和 8 种厨师流派。身份与流派编号见[对局协议](protocol.md#消息)。

| 分组 | 中文和英文 |
| --- | --- |
| 先锋 | 欺诈师 Trickster、格斗家 Brawler、傀儡师 Puppeteer |
| 游侠 | 侦察员 Scout、飞鼠 Glider、百变鼠 Wildcard、幽影 Wisp |
| 支援 | 萨满 Shaman、通灵师 Medium、魔术师 Magician、塔罗师 Tarot Reader |
| 策反身份 | 内鬼 Mole |
| 厨师流派 | 循声者 Echo、守望者 Warden、隐行者 Phantom、牧羊人 Shepherd、追猎者 Hunter、枪手 Gunslinger、放逐者 Exiler、赌徒 Gambler |

## 和原版共用的名字

左边是原版 Build 27255890 显示的字。同一样东西用同一个名字，玩家从任务一路看到按键，才知道说的是一件事。取新名字前先查这张表，表里没有的再去游戏里看原版怎么叫。

| 原版中文 | 原版英文 | 别写成 |
| --- | --- | --- |
| 卫生间 | Toilet | 洗手间、restroom |
| 餐厅、壁炉、储藏室 | Restaurant, Hearth, Storage | 大厅、壁炉旁、库房，Dining room, Fireplace |
| 厕纸 | Paper | 纸团、餐巾。要说清是团起来的，写「厕纸团」（paper ball） |
| 铃铛 | bell | 服务铃、service bell |
| 酒龙头 | tap | 酒头 |
| 便利贴 | Sticky note | 密码纸、code note |
| 灵异录像带 | Haunted tape | 录像带、诡异录像带 |
| 笼子 | cage | 鼠笼 |
| 熄灭、点燃 | Extinguish, Light | 吹灭、blow out |
| 打开、关闭（水龙头、酒龙头） | Open, Close | 开、拧开 |
| 挑衅 | Taunt | 嘲讽 |

**故意不同。** 改这几个之前先看理由。

| 我们写 | 原版写 | 为什么 |
| --- | --- | --- |
| 鼠夹 | 陷阱 | 夹子有自己的一套规则，「陷阱」太宽 |
| 机器厨师 | 机械厨师 | 守望者的技能名，已经用在职业介绍和商店图里 |
| 饱食度 | 饥饿 | 要写增减。「饥饿 +25%」意思正好相反 |
| 鼠 | 老鼠 | 只在职业介绍和技能状态里用，那里字数紧。按键和播报写「老鼠」 |

## 设置与提示

开局[职业教学](../src/RatLab.Advanced/RoleIntro.cs)使用[中英文词表](../src/RatLab.Advanced/Text/intro.tsv)，按当前键位显示 11 秒。改键、换输入设备、切语言或百变轮换时更新内容，不会延长显示时间。当前设备没有绑定操作时，键帽显示“未绑定”，教学会说明“当前设备还没绑定这个操作”。只开「任务异化」时不显示职业教学。

同一个功能在房规里写名称，在交互键旁写玩家现在能做的动作。练习中的辅助键只写进练习教程。其他语言先对照本机实际界面和[玩法手册](design.md)。

| 中文 | English | 用在哪里 |
| --- | --- | --- |
| 房主设置 · 只读 | Host rules · read-only | 客机通过 F8 或模组设置便签打开的面板 |
| 本局、老鼠、厨师、任务、地图、玩家、更多 | Match, Rats, Chef, Tasks, Maps, Players, More | 房规板的页签。「更多」只在装了没放进固定页签的模组时出现 |
| 恢复默认、本页恢复默认、全部恢复默认 | Reset, Reset this tab, Reset everything | 分别还原一个职业、一整页和所有页 |
| 未检测到、未上报 | Not detected, Not reported | 前者没有可比较的报告，后者的报告中没有该模块 |
| 任务暂停 | Tasks paused | 开始时通知一次。倒计时紧随左上角的短任务清单，打开任务书或没有短清单时独立显示在左上角。瞄准被暂停的目标时，右下交互行也显示剩余秒数 |
| 放出分身 | Send decoys | [欺诈师](design.md#欺诈师)藏在碗下时改为「放出假碗」（Send decoy bowls）。分身时长与冲刺加速时长分开调整 |
| 警觉 | Vigilance | 侦察员的开局提示与房规说明。技能生效时仅显示厨师来向的亮边，主动技能键仍是「侦察」 |
| 挣扎 | Struggle | 右下角原版嘲讽键。被抱时每两次有效按键拉扯一次。能换位时优先显示换位 |
| 挣扎（再按 {0} 下）、挣脱（再按 {0} 下） | Struggle ({0} more taps), Break free ({0} more taps) | 写在原版救援条上。挣扎两下一组，挣脱写到成功还差几下 |
| 挣脱所需按键（次） | Presses to escape | 格斗家在同次被抱中累计的有效按键，默认 8 次，合 4 次拉扯。冷却或厨师免疫时只作普通拉扯 |
| 敲锅预警（秒）、听声标记时长（秒） | Echo warning (s), Echo mark time (s) | 首声预警默认 0.5 秒，两声标记默认各 1.5 秒。内鬼的固定报点取 3 秒、传送时限与听声标记时长中的最大值 |
| 敲锅预警、正在监听、被听见了 | Pot warning, Listening for footsteps, Heard | 先提示厨师要听了，再提示别动。首次听见时仅该鼠切换为暴露提示，厨师此时即可再敲。追加期限包含余下监听时间和设定的追加时限 |
| 又敲了！马上被定住 | Second strike! You're about to be rooted! | `listen.follow-rat` 提示第二声预警，默认 0.4 秒。命中后显示 `listen.rooted`，默认定身 1.2 秒。只在首声提示鼠停步 |
| 机器厨师时长（秒） | Robot chef duration (s) | `scarecrow.duration` 是守望者的房规，默认 15 秒 |
| 它看见鼠就追，追到伸手够得着才抓住。 | It chases rats on sight and can only grab one within reach. | `scarecrow.note` 里说明追鼠和抓鼠的条件。`scarecrow.use` 提醒守望者抓到鼠才报警 |
| 快躲！机器厨师在追你 | Hide! The robot chef is after you! | `sentry.chasing` 只给被看见的鼠显示，看不见时撤下。机器厨师要追到手边才抓得住 |
| 快躲！ | Hide! | `gambler.hide` 在赌徒的圈亮着的半秒里，只给此刻会被抽到的鼠显示。跑出圈、躲到遮挡后面或圈灭了就撤下 |
| 机器厨师抓到鼠了！ | Robot chef caught a rat! | `sentry.alert` 给守望者，被扣的鼠看到 `sentry.held`。守望者走近后可按 `sentry.take` 显示的交互键接手 |
| 空手按 {0} 折返，落地自动抱住鼠 | Press {0} empty-handed to return and grab the rat. | 机器仍扣着鼠时，`chef.recall-held` 显示当前冲刺键。读条时改用 `chef.recalling-held`。未扣鼠时沿用普通折返提示 |
| 幽影、可见度 {0}% | Wisp, Visibility {0}% | [幽影](design.md#幽影)默认入池。站定可见度默认 10%。叼着的物品始终可见 |
| 静步 | tread quietly | 幽影按趴下键切换，速度减半，没有脚步声。`wisp.walk` 提示进入，`wisp.quiet` 提示退出 |
| 读条越久越显眼 | The longer you hold, the clearer you look. | 幽影长按任何互动时显示 `wisp.reading` |
| 牧羊人、内鬼 | Shepherd, Mole | [策反](design.md#牧羊人和内鬼)时要抱住清醒的鼠，且另有鼠能在笼外自由行动。传送时内鬼不移动，叼物不掉 |
| 可再策反，报点冷却不重置 | You can recruit another Mole. The ping cooldown carries over. | 开发版（未发布）的 `shepherd.down` 在内鬼死亡或掉线时只提示牧羊人 |
| 7 只鼠时报点冷却（秒） | Ping cooldown at 7 rats (s) | 开发版的 `shepherd.report-cd` 在牧羊人页单独调[报点冷却](design.md#主技能与报点冷却) |
| 消耗 50% 饱食度 | Costs 50% Fullness | 开发版的 `mole.cost` 在报点可用时给内鬼显示 |
| 饱食度不足 50%，无法报点 | You need 50% Fullness to ping. | 开发版的 `mole.hungry` 只提示内鬼 |
| 已报出你的位置 | Pinged your location. | 开发版的 `mole.empty` 只提示内鬼，牧羊人看到普通报点 |
| 借尸还魂 | Second life | 首次死亡时为通灵师的玩家控制幽灵后，`meter.afterlife` 显示还魂资格。靠近合格鼠尸后才按 `spirit.rise` 显示实际按键 |
| 报点后传送时限（秒） | Teleport window after ping (s) | 房规词条 `shepherd.swap`。报点后默认 3 秒内，牧羊人可按主技能键传送一次。空手、持枪或拿着普通物品都行，抱鼠时先放下 |
| 按 {0} 传送 | Press {0} to teleport | `shepherd.callout-ready` 在正中提示实际按键。自动选择离牧羊人最近、有安全站位的原报点，落地面向该点 |
| 暂无落点，限时内可重试 | No safe spot. Try again. | `shepherd.blocked` 只提示牧羊人。保留原倒计时，受阻不消耗机会。成功后显示 `shepherd.jumped` |
| 搬笼子、长按空笼 | Move cage, Hold on empty cage | 开启「厨师可搬空笼」时，厨师左下流派条上方常驻的状态条标题与就绪文案，键帽跟随主交互键（默认 E）；冷却时写「冷却 X 秒」，持物时写「需要空手」，关闭时隐藏 |
| 长按、搬空笼子 | Hold, Move empty cage | 靠近并对准合格空笼时，`cage.hold` 插入本机实际使用键，`cage.move` 显示动作名 |
| 分析脚印、本次已分析 | Analyze track, Already analyzed | 追猎中空手靠近脚印，出现提示后按交互键（`Interact_Use`）。每次追猎只能分析一只鼠 |
| 追猎者、追猎、循迹加速中 | Hunter, Hunt, On trail | 开局流派、按冲刺键发动的技能、正顺着脚印加速的状态。追猎默认持续 20 秒。鼠看 `hunt.warning` 的剩余秒数。追猎中关押至少 3 只时，鼠看 `hunt.silent`，厨师看 `hunt.silent-chef` |
| 枪手、激光瞄准器、发起决斗、召回枪 | Gunslinger, Laser sight, Duel, Recall gun | [枪手](design.md#枪手)持枪瞄准一只鼠，按冲刺键就发起决斗，空弹也能用。操作说明用 `gunslinger.use`，落空用 `duel.miss`。空手时按召回条件显示「召回枪」 |
| 放逐者、放逐 | Exiler, Banish | 怎么选人见[放逐者](design.md#放逐者)。 |
| {0:F1} 秒，剩 {1} 发 | {0:F1}s, {1} shots left | [决斗提示](../src/RatLab.Advanced/DuelHud.cs)只给双方显示。时间和余弹用 `gunslinger.active`，开火键取当前设备的 `Interact_LMB` 绑定。鼠看到躲避提示 |
| 打中了！得 {0} 发子弹 | Hit! You get {0} bullets. | 枪手看 `gunslinger.win`，奖励数取自 [DuelSupply](../src/RatLab.Advanced/DuelSupply.cs)。命中后 0.3 秒显示「挑战结束，等待回场」（`orders.card-return`），回场后改为「已回到原地」（`gunslinger.back`），保留 1.25 秒 |
| 中枪了！厨师得 {0} 发子弹 | Hit! Chef gets {0} bullets. | 鼠方的 `gunslinger.hit`，和上一行同时显示 |
| 子弹打光，晕 {0:0.##} 秒 | Out of shots. Stunned for {0:0.##}s. | 打空用 `gunslinger.empty`，超时用 `gunslinger.timeout`，鼠方用 `gunslinger.escape`。双方都显示厨师的剩余眩晕时间。取消用 `gunslinger.cancelled` |
| 为自己抽牌、替队友抽牌 | Draw for self, Draw for ally | `tarot.action`、`tarot.ally-action` 跟随准星，代抽时 `tarot.ally` 显示目标名。鼠、内鬼和幽灵能看牌，厨师不收牌。所有收件人都能看见抽牌者、受牌鼠和相关搭档的名字 |
| 翻牌自救 | Draw to revive | `tarot.last-action` 跟随嘲讽键。首次死亡后，`tarot.last` 提醒塔罗师抽到天使即可复活。翻成愚者后显示抽牌倒计时 |
| 倒吊人、教皇 | The Hanged Man, The Hierophant | `hangedman` 表示受牌鼠进笼或出笼。`hierophant` 要求闭笼中有鼠，笼外也能救人 |
| 天使 | The Angel | `angel.effect` 显示复活者的名字，按新鼠身体号查找。活鼠抽牌没有合格目标时补抽。幽灵翻牌只救自己 |
| 死神、恶魔、世界 | Death, The Devil, The World | 分别对应死亡、移到厨师身边和完成一项已揭晓任务。核对 [tarot.tsv](../src/RatLab.Advanced/Text/tarot.tsv) 的 `.name` 和 `.effect` |
| 魔术师、星星 | The Magician, The Star | 牌面用 `magician.name`，职业名用 `job.magician`。魔术师牌交换位置，星星只移动受牌鼠 |
| 愚者、恋人 | The Fool, The Lovers | 愚者的假面只露出牌名和图案，效果行留空。恋人无搭档时补抽 |
| 恋人 · 平分饱食度 | The Lovers · Split Fullness | `lovers.split` 用于实际配对。本人收到用 `lovers.gain`，分出用 `lovers.give`。取整为零和其他收件人都用 `lovers.effect`，不显示点数 |
| 进厨房猜碗 | Play Three Bowls | `action.gamble` 提示起手。厨师看 `bowl.choose` 和 `bowl.chase`。只有鼠能看到自己的碗号。默认揭碗 6 秒，追抓 2 秒 |
| 你被赌徒选中了、准备猜碗 | The Gambler picked you, Get ready to guess | 入场鼠看到 `bowl.warn-rat` 和 `bowl.secret`，厨师看到 `bowl.warn-chef` |
| 松开方向键，别让碗动 | Release the movement keys to keep the bowl still. | 入碗鼠仍有移动输入时，键盘用 `bowl.release-keys`，手柄用 `bowl.release-stick`。回中后换成 `bowl.move`，不加时 |
| 房间与救援、职业与任务 | Room & Rescue, Roles & Tasks | 插件的名字，在「玩家」页的版本清单里出现。设置不再按插件分页 |
| 职业对抗 | Versus roles | 「本局」页的总开关，下面是全员职业（默认开）和当前人数下的职业名额预览 |
| 笼子、受伤和下药 | Cage, Injuries & poison | 「本局」页的两组。前者有开笼时机判定、笼内饥饿加速、逆风开笼和数独开笼，后者有鼠夹与受伤、鼠夹抹药、毒饵警报和快速下药 |
| 任务异化 | Task variants | 「本局」页的总开关。扩展任务池、随机任务点、随机复活法阵、随机电话号码和任务锁定在「任务」页 |
| 老鼠职业、厨师流派 | Rat roles, Chef styles | 文档和手册里的统称。设置在「老鼠」和「厨师」两页，名单上的开关决定是否入池 |
| 厨师通用 | Chef utilities | 「厨师」页的第一项。大房抱鼠加速、厨师可搬空笼和基础冷却 |
| 基础冷却 | Base cooldowns | 「厨师通用」里的一组，按开局鼠数分三档 |
| 笼内饥饿加速 | Cage hunger multiplier | 厨师送鼠入笼后，`cage.hunger` 显示该玩家当前的饥饿倍率，第 3 次起为 6。死后复活清零，生前换身保留次数 |
| 鼠夹与受伤 | Traps & injuries | `[Match] Traps` 默认开启。鼠被击晕后受伤。醒后仍被地夹扣住时先按方向挣脱，或等待自动松开。走动不会治伤 |
| 原地复位鼠夹 | Reset trap in place | 厨师空手或抱鼠时，对准触发过的空夹按放置键。复位不影响伤势 |
| 鼠夹响了 | Trap sprung | 叹号下写 `trap.source`「鼠夹响了」。真鼠和杂物触发都一样，不附命中结论 |
| 解救队友（{0} 秒）、叫醒队友 | Free teammate ({0}s), Wake teammate | 夹住时按住交互键 4 秒拆夹，未中夹的普通叫醒需 1 秒。两者都留下伤势 |
| 正在拆夹……、正在叫醒队友…… | Disarming trap..., Waking teammate... | `trap.unclipping` 与 `trap.waking` 区分两种操作。拆夹可以跨过自然醒，松开再按才能开始治疗 |
| 正在包扎……、正在治疗队友…… | Bandaging..., Treating injury... | 伤鼠自己包扎需 8 秒，队友治疗需 4 秒。两人共用伤鼠的治疗进度。伤鼠在左下角看已治百分比，队友接手后按剩余进度读条 |
| 开笼时机判定 | Cage timing check | 「本局」页的 `host.cage-check`。全员同版时按预设生效。开笼失手用 `cage.miss`，拆地夹或治疗失手用 `heal.miss` |
| 毒饵警报 | Poisoned bait alert | [毒饵警报](design.md#毒饵警报)默认开启。叹号下写 `poison.source`「毒饵被拿」，标的是拿起的位置 |
| 快速下药 | Quick poisoning | `host.fast-poison` 与 `map.fast-poison`。默认开，全员同版的职业局为 0.8 秒，关掉是原版 3 秒，与毒饵警报独立 |
| 地图、餐厅布局 | Maps, Restaurant layout | 保持原图、随机大改、手选地图、单间扩建 |
| 单间扩建、扩建房间 | Add a room, Extra room | 单间随机只抽 1～5，6「传菜间」需手选 |
| 随机大改 | Random overhaul | `rooms.random-reorder` 对应 11，从 6 个手选项中等概率抽，避开上次重排所属的选项 |
| 手选地图、地图 | Pick a map, Map | [中英文名称和顺序](../extensions/RatLab.Rooms/README.md#六张餐厅重排图)取自 `ManualMaps` 和 [rooms.tsv](../extensions/RatLab.Rooms/Text/rooms.tsv)。共 6 项，第 2 项「每晚都不一样」/ Different Every Night 包含 10 种摆法 |
| 桌间隔断 | Dining divider | 保持原图和单间扩建时可选。餐厅重排时隐藏 |
| 不加隔断、随机、靠厨房开洞、靠窗开洞 | No divider, Random, Kitchen side, Window side | 依次对应 `Screen = 0、1、2、3`。随机只决定洞口方向，开局按本次实际方向提示 |
| 随机任务点 | Shuffle task sites | 左侧名称打开范围，右侧开关控制整组。设备固定时不再单列保险箱开关 |
| 随机电话号码 | Random phone number | `host.random-phone` 独立于随机任务点。`map.random-phone` 提醒每局重抽号码，照电话旁的便签拨号 |
| 扩展任务池 | More tasks | 点名称查看七项候选，右侧开关控制整组。默认选中 7/7，勾选后仍需抽中。关闭任务异化时预设可改，界面不报生效数量 |
| 两台微波炉同时运转 | Run both microwaves | `pool.ovens` 对应房规。任务揭晓后按炉门和运行状态提示待开哪台，已同时运行则提示重开一台 |
| 堵住男女厕马桶 | Clog both toilets | `pool.toilets` 对应房规。任务书列男、女厕各 4 个厕纸团的进度。短清单提示还要去哪一侧 |
| 偷走戒指和预订牌 | Steal the ring and reserved sign | `pool.heist` 对应房规。送回一件后，`heist.ring` 或 `heist.sign` 提示还缺哪一件。两件同时在鼠窝才算完成 |
| 从抽纸架抽纸 | Pull paper from the dispenser | `pool.paper` 对应房规，和任务书、短清单同一句。瞄准抽纸架时右下角写「抽纸（3/20）」 |
| 回头点灯 | Relight the long table | `pool.relight` 对应房规。先空手熄灭两支长桌蜡烛，后拿打火机点回原来的两支。两段各自显示进度 |

[职业用词](../src/RatLab.Advanced/Words.cs)从枚举生成 `job.fighter` 与 `style.hunter`，房规、身份和技能提示共用这些名称。[房主设置](../src/RatLab.Advanced/Settings/HostOptions.cs)的两个总开关独立保存，新配置默认都开。餐厅局启用职业或任务时，自动核对全员的 API 和 Advanced。核验失败，房主看到 `match.incompatible`（本局沿用原版角色和任务 / Original roles and tasks this round）及首位未通过者和原因。

### 原版文字与换位提示

- [餐厅换位](../src/RatLab.Advanced/Restaurant.cs)沿用原版房间名。铃铛、酒瓶、保险箱移出原房时，任务标题去掉旧地点。安眠药、录像带与便利贴仅在需要绕路时由任务书提示起点，详见[任务提示](design.md#任务提示)。侦察标记不附起点。
- [餐厅重排](../extensions/RatLab.Rooms/SwapSlots.cs)沿用原版位置名，后场对调时厨房西门和南门的门牌互换，小地图办公室、储藏室交换文字位置。切语言时核对标识和房间内容一致，换回原图后再核对一次。
- [完成通知](../src/RatLab.Advanced/TaskBook.cs)保留原版姓名、音效与剩余任务数。移位的铃和酒瓶使用中性标题。德语保险箱移出吧台时，只将原版完成模板里的 `Bartresor` 换为 `Tresor`，再填玩家名。其他原版语言仍可能与回退英文并列。
- [RoomHints](../extensions/RatLab.Rooms/RoomHints.cs)按实际扩建或重排布局改写地点行，沿用原版任务。[中途加入](../src/RatLab.API/LateJoin.cs)被拒时，API 根据固定英文原因识别断开事件，客机弹窗取本机 `match.late`。配置文件里的编号说明与菜单排列顺序不同，不能按菜单下标推算配置值。

## 添加或修正翻译

1. 按[游戏内写作指南](game-copy.md)确认谁在看、当前能做什么、动作有什么结果。用键名查调用处，例如 `rg -n -F 'ovens.start-storage' src`。身份、流派和课程也有[按编号生成的键](../src/RatLab.Advanced/Words.cs)，搜不到完整键名时先核对生成规则。
2. 编辑所属模块的 UTF-8 TSV。首列为稳定键，其他列用原版语言名称，每行用制表符分隔。新增功能或含义有变时同步写好简中和英文。只修一处错字可只改该语言。其他语言另加列，暂缺或已过时的译文留空，由英文接替。保留配置键、命令和文件名的原拼写。
3. 给译者完整句子，说明数字、名字和按键各指什么。允许重排 `{0}`、`{1}`，保留每个参数出现的次数、数字格式、百分号和单位。例句 `正在监听脚步 · 剩 {0:F1} 秒` 中，`F1` 保留最后十分之一秒。不要把“按”“才能”“秒”拆成代码拼接的几个词。
4. 保留成对富文本标签和它们标记的值。若原文用 `<color=#8EEA92>` 和 `</color>` 突出一个数字，译文也要突出同一个参数。玩家分不清颜色时，仍要能从文字判断该怎么做。房规板按纯文本显示，参见[控件实现](../src/RatLab.Config/Board.Kit.cs)。
5. 控件改名要同步对应的上手指南和用例。确认没有调用者再删除过期行。重新构建使用这些表的模块，含复用该表的练习插件。词表随 DLL 分发，玩家无需单独复制。

只想建议一句译文时，提供语言、所在页面、角色、当前操作、原文、建议和理由即可。附截图前遮住昵称和房间信息。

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

示例中的说明行通过 `Copy.Label` 传入带键的 [Caption](../src/RatLab.API/Caption.cs)。直接传已经格式化的字符串只会同步原文。跨词表引用见[接口与参数](api.md#可翻译的界面)。数字仍取房主给出的值，客机无需执行插件的房规回调。

## 验收

- `python -B eng/test_localization.py` 单独跑[词表检查](../eng/test_localization.py)。它检查表头、键、简中与英文必填、占位符、百分号、成对富文本标签和高亮值，还核对同文件内直接写出的词表键、职业介绍与流派选项、练习课名。跨文件引用、其他动态键和语义要沿调用处另查。
- 同一个脚本还查[文案格式](standards.md#文案)：范围号、负号、倍数、连着的两个空格、` · ` 两边的空格、中文与英文数字之间的空格、英文秒数的写法。同一张词表里两行中英文都相同，或地图菜单里两个选项同名，也会报错。确实要例外时，在脚本的 `FORMAT_EXCEPTIONS` 或 `SAME_TEXT` 里登记并写明理由。理由不再成立时，检查会要求删掉。
- `python -B eng/verify.py --content-only` 包含上述检查。完整便携测试还会验证[房规翻译、语言切换和原文回退](../tests/RatLab.Tests/Transport/CaptionTests.cs)。
- 在 [Windows 组合测试](maintenance.md#组合测试)中切换已打开的子页。按钮仍操作同一个配置，改语言前的旧点击不能落到另一项。取一次不存在的语言，核对回退。
- 离线词表和字体检查只能发现静态缺项。简中字体需要运行时补入部分字形，仍要在游戏中检查方框、截断和切换语言后的残留。手柄键名、玩家昵称和原版自带译文另测。
- 大厅使用中文房主、英文客机，再交换。对照同版、缺模块、版本不一致和固定字符串。核对页签、恢复默认的按钮和「改动」便签能随本机语言切换，确认数字、是否启用、选中房型和任务数均取房主值。让同版客机选中守望者后切换中英文，核对页签、选中的那一项和机器厨师时长。进场后对照机器扣鼠前后的折返提示，并检查近身接手和折返使用各自的按键。打开「玩家」页，点名字检查版本差异。关闭后应恢复普通暂停页。
- 在「餐厅布局」比较「单间扩建 → 随机」和「随机大改」。按「手选地图」顺序检查两端 6 个图名和说明，首项应为失重厅，第 2 项为「每晚都不一样」（Different Every Night）。单人 H 菜单另查「整张餐厅 → 整厅异象」（Restaurant variants）。开放厨房和打烊搬家在单人练习仍可指定，联机时都归入「每晚都不一样」。重排时隐藏隔断，切回传菜间后恢复预设。
- 开启「任务异化」和「扩展任务池」，只取消「偷走戒指和预订牌」后核对只有这一行变化，其余任务开关都不变。关闭「随机任务点」，开启「随机电话号码」，核对两端房规说明。开局后对照两端电话旁便签上的十位号码。
- 在[独立练习副本](maintenance.md#隔离实机与真人联机)切换简中和英文，核对[菜单](../extensions/Practice/PracticeMenu.cs)的分组、展开、返回和当前练习。选「餐厅任务 → 叼戒指回窝」（Tasks → Bring the ring home），核对吧台、厨房的任务地点以及叼起、窝外松口和送达时的提示。
- 展开「整张餐厅 → 两间房，四张桌」（Full restaurant → Two Rooms, Four Tables），选「整局 · 先偷戒指或咬线」（Full run · Ring or wires first?）。开局只揭晓戒指和电线，没有单项练习的拾回提示。再选「双廊餐厅」（Twin Passages），核对双炉、双厕及揭晓后的组合偷取。切换语言后还要检查[陪练名字](../extensions/Practice/Exercises.cs)与[拼房小地图](../extensions/Practice/BranchMap.cs)的字体、文字和进度。
- 在[笼门装夹](playtest.md#笼门装夹)分别改绑放置键与使用键。换成救援鼠后检查拆夹和开锁提示能同时辨认，核对两种语言的 25% 显示、中夹后重新开锁的提示，以及按 T 切回厨师后的角色名。
- 在本机游戏副本确认模组入口、职业与流派详情、厨师通用、首次技能、临时观战、策反与结算。切换当前游戏语言、长按键名和分辨率，检查截断、方框、重复、右下角错误按键。房主和客机用不同语言，比较同一局号和同一事件的收件人。看见译文不等于理解正确。
- 给欺诈师的分身与冲刺加速设不同秒数。核对追猎的起手、未瞄准、已分析和持物提示。侦察员分别试警觉与主动侦察。敲锅要从两端区分预警时能走、监听时停稳、已暴露和第二声定身。
- 分别看普通鼠和格斗家被抱、魔术师优先换位、厨师免疫和冷却。试追猎时顺行、逆行和抱鼠，检查关押数变化、静音和伤势加耗。再试地夹自救、队友拆夹、普通叫醒、自行包扎和接力治疗，核对方向、按键次数、倒计时与已治百分比。切换语言不应改变进度。
- 在同版职业局切换「快速下药」，用有药和空瓶各试一次。下药沿用原版操作名。开启后空瓶不补默认下药提示，手动放下仍可用。关闭后沿用原版提示。另查[练习课的放下空瓶提示](../extensions/Practice/Text/practice.tsv)。
- 双炉核对 1/2 时的房间提示，男女厕分别核对 0/4 到 4/4 的进度。「偷走戒指和预订牌」分别先送回戒指或预订牌，核对 1/2 时剩余物品的名称和起点。「回头点灯」分别检查熄灭和点回阶段。「从抽纸架抽纸」核对任务书、短清单和右下角的次数一致。五项都核对任务书、短清单和完成者姓名。用英文判断下一步，再对照实际目标。
- 从[翻牌界面](../src/RatLab.Advanced/TarotHud.cs)检查 15 个牌名和效果。对照幽灵翻牌成功与失败、活鼠直接抽中愚者、不满足条件时补抽、没有可用牌时不展示。换位、传送和复活时核对搭档姓名。互换配对双方，核对[恋人提示](game-copy.md#同一张牌给谁看)的姓名、增减方向和零点措辞。代抽的第三人看不到点数。语言切换前后不得改动结算牌或重新计时。
- 分别以厨师和鼠身份确认枪手命中、打空、超时、取消的结果文字与实际掉枪、普通弹量和眩晕一致。

[Microsoft 消息格式说明](https://learn.microsoft.com/en-us/globalization/internationalization/message-formatting)解释了把句子保留为可重排整体的理由。语言名、字体、不同帧之间的提示替换由本项目根据游戏行为决定。
