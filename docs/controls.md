# 控件库与界面自查

**谁能改，影响谁，何时生效？** 借鉴 [Piik 的控件选型](https://github.com/TNTcraftHIM/Piik/blob/1aa2aa67dd06018a679922eb8b1dd256e7bc609b/docs/standards/visual-language.md#control-selection)，把浏览与修改分开。F8 里的「守望者」，两端点名字都能看详情。房主用名单上的开关决定下局是否入池，客机看到的只是文字。

## 按需求选控件

接入房规只需 [RatLab.API](api.md#设置与规则的归属)。其余实现供模块内部复用。跨模块先查[已有事件](events.md)和公开接口。

| 玩家要做什么 | 先复用这里 | 谁写入，何时收回 |
| --- | --- | --- |
| 进子页、切开关 | [Panel.RegisterOptions](../src/RatLab.API/Panel.cs) 登记入口。`Page` 进子页，`Toggle` 切开关，两者共用一行时选 `Feature`。见 [HostOptions](../src/RatLab.Advanced/Settings/HostOptions.cs) | 玩法插件只在值变化或 `Button` 确认点击时写配置。卸载时释放注册句柄 |
| 调数值、选地图 | 数值用 `Step`，显示倍率与步长分开处理，见 [SkillOptions.Slider](../src/RatLab.Advanced/Settings/SkillOptions.cs)。互斥项用 `Choice` | [RoomsPlugin.Options](../extensions/RatLab.Rooms/RoomsPlugin.cs) 把下标换回配置值。「随机大改」下标 1 对应 `Mode = 1` 和 `Room = 11` |
| 按 F8、用大厅便签 | 两处都走 `Panel.OpenSettings()`。[LobbyNote](../src/RatLab.Config/LobbyNote.cs) 读使用键，遇到原版交互时让路 | 关客机页恢复暂停菜单。便签离厅时清理，只销毁自建对象和独立材质 |
| 统一房规行的外观和点击 | [Board](../src/RatLab.Config/Board.Rows.cs) 的 `Next` 按行复用，`CreateRow` 组装原版 `CustomButton`、引擎自带的 `Slider` 和文字，`End` 清掉点击 | [Config](../src/RatLab.Config/Plugin.cs) 用同一 [IPanelView](../src/RatLab.API/IPanelView.cs) 注册与注销。Panel 在绘制结束后释放被替换的视图 |
| 在原版介绍页勾选跳过 | [IntroReminder](../src/RatLab.QoL/IntroReminder.cs) 复用原版勾选行，只在建行时绑定监听 | 用 [SetIsOnWithoutNotify](https://docs.unity3d.com/Packages/com.unity.ugui@2.0/api/UnityEngine.UI.Toggle.html#UnityEngine_UI_Toggle_SetIsOnWithoutNotify_System_Boolean_) 回填。玩家改动才保存本机设置 |
| 看来向或固定位置 | [ScoutAlert](../src/RatLab.Advanced/ScoutAlert.cs)在原画布的屏幕边缘显示方向。[追猎分析](../src/RatLab.Advanced/Hunt.cs)用 `NativeHud.HuntMarker` 标出固定位置 | 亮边不拦截点击，收到断视通知立即熄灭，迟到的旧采样不能再次点亮。分析逐次取样，标记到期或追猎结束时清除 |
| 看结果、冷却或伤势 | [NativeHud](../src/RatLab.Advanced/NativeHud.cs) 的 `Say` 在左下短报本人结果，`Meter` 和 `StatusLine` 显示持续状态，条上方合计最多三行。新的一行用 [HudArt.Row](../src/RatLab.Advanced/HudArt.cs)，字号和粗细跟原版右下按键行一样。远处事件用 [Notify](../src/RatLab.Advanced/HudFeedback.cs) 送到右上原生消息区 | 个人 HUD 只认本局当前身体。暂停、帧过期时收起，换身、换局时重置。过场不补播远处事件 |
| 看教学纸条、选流派 | [RoleIntro](../src/RatLab.Advanced/RoleIntro.cs) 和 [ChefChoiceHud](../src/RatLab.Advanced/ChefChoiceHud.cs) 共用 [HudArt](../src/RatLab.Advanced/HudArt.cs) 的 `Ribbon`、`Label` 和 `Binding` | 教学按当前设备显示键名或缺键提示，候选键避开原版绑定。[静态文字关闭射线检测](https://unity.com/how-to/unity-ui-optimization-tips) |
| 看动作名和挣扎进度 | `NativeHud.ActionPrompt` 按动作和 `GetActionDisplayString` 的键名匹配右下交互行。1.0.1 的 `DrawStruggleBar` 借用空闲的原版中央读条显示剩余次数，原版占用时在左下补提示 | 退出时恢复原文字和底色。若原版已接手，保留它的新值 |
| 1.0.1 联机自救 | [CageSlipView](../src/RatLab.Advanced/CageSlipView.cs) 在右下提示长按，中央读条显示第几次。[EscapeNotice](../src/RatLab.Advanced/EscapeNotice.cs) 按[快查表](cheatsheet.md#先定要不要说)区分本人和旁人 | 数独等原版交互优先，松手重按才重新计次。刚脱身又被抓回时收起「快跑」 |
| 查[任务和线索](design.md#任务提示) | [TaskBook](../src/RatLab.Advanced/TaskBook.cs) 沿用原版任务卡和短清单。材料和线索的起点只在 Tab 任务卡上补一行。[RoomHints](../extensions/RatLab.Rooms/RoomHints.cs) 按同一套房名处理扩建和挑战 | 对照 [Tab 图层](../extensions/RatLab.Rooms/NativeFloorPlan.cs) 与门牌，核对原房和复制房。先确认[号码纸](../src/RatLab.Advanced/PhoneClue.cs)能显示十位数字，才换拨号目标。退厅还原材质与原号 |
| 找[任务物件](design.md#任务描边) | [TaskOutline](../src/RatLab.Advanced/TaskOutline.cs) 收集任务目标、所需材料和线索，跳过文字和粒子。[TaskOutlinePass](../src/RatLab.Advanced/TaskOutlinePass.cs) 在原版细白边画完后给这些实物加粗白边 | 本机按当前视角显示。切到自由镜头、失去查看资格或离局时撤下额外描边，保留原版鼠身和帽子的轮廓 |
| 看练习课程和小地图 | [PracticeHud](../extensions/Practice/PracticeHud.cs) 复用 [HudArt](../src/RatLab.Advanced/HudArt.cs)。练习版 `Panel.Notify` 由 [LocalBindings](../extensions/Practice/LocalBindings.cs) 转给本机 | [Room](../extensions/Practice/Room.cs) 管显示。退出拼房时 [BranchMap.Clear](../extensions/Practice/BranchMap.cs) 删除地图，恢复原版任务书 |

**后台也会读取房规。** 房主没装 Config 时，[Listing.Capture](../src/RatLab.API/LobbyOptions.cs) 仍会遍历子页，`panel.Hosting` 也为真。绘制时别无条件重置、抽签或发消息。[API.Capture](../src/RatLab.API/Capture.cs) 管的是厨师抓取。

**保留可翻译的键。** `panel.Note(Text.Label("skill.hunt-note", HuntRules.MaxTier))` 用 [Caption](../src/RatLab.API/Caption.cs) 保留键和数字。页名、功能名和互斥项传词表与键。跨表名称随[入口登记](../src/RatLab.Advanced/Plugin.cs)。[客机核对](localization.md)失败时保留房主原文。

**恢复默认由板子做。** 每个 `Toggle`、`Feature`、`Step` 和 `Choice` 都传默认值，板子据此画图钉、列出改动，并提供「恢复默认」「本页恢复默认」和「全部恢复默认」。模块不用自己写恢复按钮。不传默认值的行不会被还原。

**写不下时先删重复说明。** 保留生效条件、后果和单位。小窗口整页仍难读时，把适合一起调整和恢复的参数与 `Note` 移到有独立词条键的 `Page`。按[前台自查](#改完怎么查)核对返回路径、点击范围和保存值。

## 各处提示由谁画、什么时候变

哪种提示放哪、给谁看、什么颜色，看[快查表](cheatsheet.md)。这里写代码现在怎么做，实测范围见[验证记录](verification.md)。技能状态跟着当前身体，位置标记指向场景中的点。

| 位置 | 画什么 | 何时变化 |
| --- | --- | --- |
| 左上 | 原版短清单只写目标、进度和目的地。任务锁紧跟最后一行可见文字 | 按 Tab 打开任务书、厨师没有短清单时，倒计时独立放在左上。练习教学占位时接在教学下方 |
| 左下 | 个人技能和状态 | 命中、落空、被听见等结果短暂显示。冷却、储备、伤势和受阻原因另占状态行，条件消失就收起。最多三行，从下往上依次是技能提示、伤势和危险、其他状态，刚才的结果总留一行 |
| 右下 | 原版交互行，长按进度沿用原生读条 | 键帽跟随当前绑定。只把被锁住的主线动作改成暂停提示，放下物品、开笼救援仍按各自条件判断 |
| 右上 | 原生消息区 | 机器厨师报警、放逐对象回场、笼位变化等短报一次，被放逐的鼠进场时也在这里看到是谁送来的。任务暂停的重复帧不重播，持续倒计时留在左上 |
| 上方正中 | [塔罗牌](../src/RatLab.Advanced/TarotHud.cs) | 与职业介绍、流派选择、任务区或通知横向相交时向下避让。空间不足、打开任务书或出现紧急预警时暂时收起，原截止时间照走 |
| 正中 | 准星附近的[预警](../src/RatLab.Advanced/HudFeedback.cs)和短时输入 | 鼠看机器厨师的注视，循声者的敲锅、监听预警，以及自己被定住、被换走。厨师在技能条看施放进度。[牧羊人](../src/RatLab.Advanced/ShepherdHud.cs)有可用落点且能传送时才在中央提示按键和时限 |
| 上方正中，只在小厨房 | [猜碗提示](../src/RatLab.Advanced/BowlHud.cs) | 准备时遮住入场过程。揭碗和追抓时，倒计时紧跟动作。只有入局鼠在揭碗前看见自己的碗号 |

**技能条看底色和文字，读数看单位。** 条长分别表示冷却进度、剩余储备、可见度等，读数为零时仍保留状态底色。例如飞鼠看体力，幽影看可见度，通灵师离体剩余不足 3 秒时用橙色提醒。开启「厨师可搬空笼」时，厨师流派条上方常驻一条「搬笼」状态条，键帽跟随主交互键（默认 E），就绪时亮绿并写「长按空笼」，冷却或持物时变灰并写「冷却 X 秒」或「需要空手」，关闭该项时隐藏；瞄准笼子时的上方提示行不再重复「搬笼冷却」或「空手才能搬笼」，只显示笼里有鼠、等笼门关好、有人在开笼或再靠近一点。最终结果以房主判定为准。

**角色图标。** 开局教学、厨师流派选择和左下主技能条共用[角色图集](../src/RatLab.Advanced/RoleIcons.cs)。21 格包括 11 个可选鼠职、普通鼠、内鬼和 8 个厨师流派。百变鼠的轮换条显示自己的图标，主条显示借来的职业。空档只留轮换条，厨师的搬笼条不带职业图标。联机和练习都按角色键取图，缺图时保留文字。修改 `guide/roles/` 下的原图后，用[图集脚本](../eng/role-icons.cjs)核对键名和图片。

[任务锁](../src/RatLab.Advanced/GoalLock.cs)默认开启。以房主的截止时间为准，最后一星结束对局，不再开新锁。[`HudArt.TaskBottom`](../src/RatLab.Advanced/HudArt.cs) 和 [`DrawGoalLock`](../src/RatLab.Advanced/NativeHud.cs)按最后一行可见文字的下缘摆放倒计时。长任务换行时跟着下移，忽略末尾空行，保留原版的清单内容与任务划线。

[翻牌](../src/RatLab.Advanced/Tarot.cs)由房主结算一次，展示期 4 秒。切语言、开关 Tab 或恢复显示都不续时。猜碗、决斗、放逐的当事人先看自己的操作界面，被拉进决斗的鼠在那里看到是枪手拉来的。恋人配对双方按本人视角看分给谁或收到多少点，其他收件人只见姓名和结果。示例见[同一张牌给谁看](game-copy.md#同一张牌给谁看)。

**怎样突出关键区别。** 把能改变下一步的短语放在动作或物件旁。例如守望者折返时，先看落地会不会自动抱鼠。能接手才写「落地自动抱住鼠」。一般的放置完成或取消，留在原位置短报即可。避免用同样醒目的大字、闪烁和音效重复报告同一件事。

**给读条留出位置。** [时机判定](../src/RatLab.Advanced/TimingCheckView.cs)在准星上方，键帽、目标区和指针放在一起。下方保留原生进度和长按提示。按住开笼键时，玩家要能同时看清原键仍需按住、何时点按哪个提示键。失手反馈沿用判定区，读条照常走。新增卡片、说明和普通通知遇到冲突应让位，不能遮住准星、目标区、按键或剩余进度。

摆放参考 [NN/g 的邻近原则](https://www.nngroup.com/articles/gestalt-proximity/)和 [Bungie 对增益与减益提示的取舍](https://www.bungie.net/7/en/News/Article/twid-04-11-2024)。把同一件事的提示放近，例如暂停秒数跟着任务走。多个状态同时出现，先保住决定眼前动作的那一项。具体位置和避让顺序是本项目的选择。

## 按键与冲突

**先看角色、持物和准星下的动作，再看按键。** 下表列原版餐厅的默认绑定。职业动作须开启相应玩法。手柄面键按 Xbox / PlayStation 排列。

| 动作 | 默认键鼠 | 手柄 | 谁优先 |
| --- | --- | --- | --- |
| 主交互 `Interact_Use` | E | X / □ | 傀儡师披物时不能互动，按挑衅键放下。鼠正常叼物时，准星下能带物操作的目标优先。移开再放下。1.0.1 联机职业局在闭笼内可[长按钻缝](design.md#笼内怎么钻缝)。联机职业局开启「鼠夹与受伤」时，空手对准队友[拆夹、叫醒或治疗](#布夹与治伤) |
| 厨师用同一主交互 | E | X / □ | [先选原版目标](../src/RatLab.Advanced/CloakGuard.cs)，抓鼠、关鼠等优先。守望者空手走近可按 E [接手被扣的鼠](#守望者和追猎者)。赌徒进厨房后[先揭碗，再抓鼠](#进厨房猜碗)。瞄准披物的鼠时显示[原物拾取提示](../src/RatLab.Advanced/PropHint.cs)。职业局[默认允许搬空笼](../src/RatLab.Advanced/Settings/HostOptions.cs)。空手瞄准关好的空笼，[长按 0.8 秒搬笼](../src/RatLab.Advanced/CageMove.cs)。追猎时空手、无读条且没有其他使用键目标，看到提示后才能[点按分析脚印](../src/RatLab.Advanced/Hunt.cs) |
| 副交互 `Interact_Use_2` | Q | Y / △ | 空手站稳时长按可包扎。鼠叼打火机，对准法阵未点亮的小蜡烛点火。与下一行共用手柄键 |
| 投掷、开火 `Interact_LMB` | 鼠标左键 | Y / △ | 拿着可投物时投出，厨师持枪时开火。检查两种动作是否可用，不能只看手柄键名 |
| 进食、放置 `Interact_RMB` | 鼠标右键 | B / ○ | 鼠持食物进食，厨师按提示放置物品或复位鼠夹。抱鼠复夹时，放鼠仍用主交互 |
| 鼠挑衅 `Taunt`、厨师手电 `ToggleFlashlight` | F | 鼠按十字键右，厨师按上 | [通灵师](#通灵师的按键)的离体、归位与还魂也用挑衅键。[傀儡师和欺诈师](#披物与藏碗)随目标和藏身状态切换动作。塔罗师空手且未读条时可抽牌，笼内也可抽。内鬼在笼外自由行动时用同一挑衅键报点。被抱时走挣扎，魔术师能换位就先换位，该次[不计挣扎](design.md#被抱时怎么挣扎)。厨师只切手电 |
| 冲刺 `Sprint` | 左 Shift | RT / R2 | 鼠按住冲刺。厨师点按发动流派主技能。循声者[听见脚步就能空手再敲](../src/RatLab.Advanced/Rules/Listen.cs)，默认到原定监听结束后 6 秒截止 |
| 跳跃 `Jump` | 空格 | A / × | 飞鼠空手爬墙时点按蹬开，空手下落时按住滑翔 |
| 厨师姿势 `Crouch`、`Prone` | Ctrl、C | R3、L3 | 前者轮换站、蹲、趴，后者直接趴下或起身。[幽影](design.md#幽影)点按 `Prone` 切换静步。1.0.1 借右下空行提示当前按键和动作，包扎和时机判定优先 |

**牧羊人按冲刺键时看手里抱着谁。** 抱住合格的清醒鼠可「策反」，成功后另按主交互键放手。1.0.0 还可直接「换内鬼」。1.0.1 等内鬼死亡或掉线后才能再策反。报点仍有效时，没抱鼠、没读条且未眩晕的牧羊人可空手或带物[传送](protocol.md#报点传送)。内鬼报出自己位置时，牧羊人看到的标记、按键和倒计时与普通报点相同。报点可用时内鬼的技能条提示消耗。报出自己位置或饱食度不足的提示也只给本人。旁人能看见内鬼[短暂亮红的眼睛](architecture.md#牧羊人和内鬼)。

**内鬼看得到什么（1.0.1）。** 策反后隐藏任务清单、进度和任务高亮，保留地图与公共消息。换人时，前内鬼归队后恢复显示。

**绑定与固定键。** Build 27255890 的原版设置页可调镜头灵敏度和反转，未见改键入口。读动作时用当前绑定，键帽用 [`HudArt.Binding`](../src/RatLab.Advanced/HudArt.cs)。[自检改绑](../extensions/Practice/PracticeMenuChecks.cs)只在测试时临时覆盖。大厅 [F8](../src/RatLab.API/Panel.cs) 是固定键。

**仅练习房。** [H 开目录、R 重练](../extensions/Practice/PracticeFocus.cs)，[G、T、Y、V](../extensions/Practice/Room.cs) 随课程变化，均是固定键盘键。巡览按 Y 去酒瓶旁。塔罗师课按 T 选牌，倒吊人和教皇可按 Y 对照笼内外。六鼠分身课按 Y 躲碗，物品伪装课按 Y 换练习物品。联机躲碗用主交互。

### 通灵师的按键

[通灵师](../src/RatLab.Advanced/NativeHud.cs)沿用挑衅键（默认 F，手柄十字键右）。活着时空手按键离体，靠近紫色原身再按归位，或靠近青绿色鼠尸借尸。两者都在伸手范围内且无遮挡时，优先回原身。

首次死亡且有还魂资格时，原版幽灵看到「借尸还魂」和「靠近另一只鼠的尸体」。靠近合格鼠尸至 0.75 米内、无遮挡时才提示「按 F 还魂」。在法阵上同时按主交互键时优先处理原版复活。还魂、法阵复活或天使复活成功后，本局就不能再次还魂。[法阵](architecture.md#法阵次数)全队共享 3 次。天使与还魂不扣法阵次数。

**塔罗师抽牌。** 1.0.1 [贴近且瞄准鼠身](protocol.md#塔罗师抽牌)时显示「替队友抽牌」和目标姓名。首次真正死亡后，有资格的幽灵可立即按挑衅键（默认 F，手柄十字键右）「翻牌自救」。先亮出的天使要等翻完才能确认结果。愚者后技能条倒数，冷却结束重新提示自救。同时启动可用法阵时优先处理法阵。复活后资格结束。1.0.0 的「最后一次翻牌」只可用一次。

### 布夹与治伤

联机需房主开启「职业对抗 → 鼠夹与受伤」。单人练习选「抓捕与救援 → 鼠夹与救援 → 布夹与治伤」。

- 伤鼠自然醒来后，地夹还会夹住它 30 秒。按[逐个显示的四个方向](../src/RatLab.Advanced/BreakFree.cs)提前挣脱。每次先松开或回中，按错可重试。队友按住 E 或手柄 X / □ 拆夹需 4 秒，普通救醒需 1 秒。拆夹和救醒都会留下伤势，松开再按才能继续治疗。
- 脱夹、清醒、空手且站稳时，右下角的[原版交互空行](../src/RatLab.Advanced/CareHint.cs)显示「长按 Q　包扎」。跟随 `Interact_Use_2` 绑定，手柄默认 Y / △。投出物品后先松开再按。持物、移动或交互中，左下伤势栏提示先做什么。没有空行时保留原版操作。
- [自己包扎](../src/RatLab.Advanced/SelfCare.cs)从零开始需 8 秒，队友按住 E 治疗需 4 秒。长按时看原版进度条，松手后看左下角已包扎百分比。队友可以接着治，单人练习按 T 换人。例如自己包扎到 50%，队友再治 2 秒即可。走路不会治伤。伤鼠冲刺额外多耗 15% 体力，笼外走动会痛叫。

**开笼、拆夹与治疗的时机判定。** 联机职业局全员同版，且房主在「职业对抗」开启「开笼时机判定」时，[长按开笼](../src/RatLab.Advanced/CageCheck.cs)到 40% 后会提示按键。实际开锁太快、来不及走完整个绿区时跳过。[拆地夹和治疗](../src/RatLab.Advanced/CareCheck.cs)各自在 40% 进度时出题，普通叫醒不出题。开笼绿区持续 0.3 秒，拆夹与治疗为 0.4 秒。

读条到 40% 前的 350 毫秒内，有可用提示键时操作人会听到一次提示音。继续按住原键，等指针进入绿区再点按提示键。[按键选择](../src/RatLab.Advanced/TimingCheck.cs)先用空闲的 C / L3，冲突时改用 Ctrl / R3。没有空闲键或接手、改键后剩余时间不足就跳过。失手保留读条进度，开笼在笼位报警，拆夹和治疗让伤鼠痛叫。推瓶只在单人练习出题。

### 守望者和追猎者

机器厨师看见鼠时，鼠本人收到预警。持续可见并追到身边，机器才扣住鼠、停步亮红眼，向守望者报出地点。守望者空手时有两种接手方式。

- **走近接手。** 对准机器扣着的鼠，按主交互键（默认 E，手柄 X / □）。
- **折返接手。** 再按冲刺键（默认左 Shift，手柄 RT / R2）。读条默认 0.8 秒。成功落地时机器仍扣着鼠，就会自动抱住它，无需再按 E。没有扣住鼠时折返只移动厨师。

[追猎](protocol.md#追猎加成)发动前按房主最近发来的关押数预览。发动时重新核对，追猎中实时更新。此时关押三只及以上，真人厨师的脚步、心跳和近身音乐静音。进出静音状态有铃声提示，仍能看见厨师、手电和侦察轮廓。

### 进厨房猜碗

**厨师**空手点按冲刺键（默认左 Shift）。入场时看到「准备猜碗」，双方就绪后默认有 6 秒。走近三只倒扣的碗，对准一只按主交互键（默认 E，手柄 X / □）。揭对后松开按键。等碗自动放下，对准露出的鼠，**在 2 秒内再按一次主交互键**。两次提示都读 `Interact_Use` 的当前绑定。

**入局鼠**先看到「你被赌徒选中了」。只有它能看见自己的碗号，左右以厨师入场朝向为准。若进场时还在移动，先松开方向键或让摇杆回中。已经松开就能直接移动。再次移动会带动真碗，厨师能看见。等松键时仍能转头说话，计时继续。不能主动出碗，被揭开后可以逃跑。双方沿用原版语音。开任务书会暂时收起提示，倒计时继续。

仅在[单人练习](../extensions/Practice/BowlRound.cs)中按 T 切换厨鼠，原有时限不变。联机时旁观者没有切换入口。

### 披物与藏碗

[动作名](../src/RatLab.Advanced/NativeHud.cs)跟随当前的挑衅键。以下用默认键 F 和 E。

| 当前状态 | 玩家看到的动作 | 按下之后 |
| --- | --- | --- |
| 傀儡师空手瞄准可用物品 | F「披上物品」 | 切到第三人称。可移动，收起交互和表情提示，保留语音和任务书 |
| 已披物 | F「放下物品」 | 原物落在脚边，恢复交互。当帧按 E 不会又捡起来 |
| 1.0.0 靠近合格队友或鼠尸，避开可披物品。1.0.1 须[贴近并对准鼠身](design.md#队友或鼠尸作替身) | F「伪装」，成功后改为「解除伪装」 | 带着鼠替身仍能互动。用 E 躲进普通碗后按 F，会同时解除和出碗 |
| [欺诈师](design.md#欺诈师)空手站稳 | F「放出分身」。用 E 躲进真碗后改为「放出假碗」 | 放出假鼠或同款假碗。假碗没有拾取或钻入提示，离开真碗后一起消失 |

厨师抓走鼠替身、拿走披物或揭开傀儡师藏身的普通碗时，傀儡师看到「成功脱身，快跑！」和 2 秒加速倒计时。自己出碗不触发。揭碗后若鼠替身还在，仍可再挡一次抓捕。

## 警报、位置与可见性

**先区分要赶去的地方、刚才的取样点和此刻仍能看见的目标。** 同一只鼠在吧台被报点后转到墙后，旧报点仍留在吧台。只有当前技能允许实时查看时，轮廓才跟着鼠走。

| 玩家要做什么 | 联机版 | 单人练习房 |
| --- | --- | --- |
| 赶往事发地点 | 开笼失手、鼠夹、机器厨师、「高塔」和[任务警报](../src/RatLab.Advanced/ServiceAlerts.cs)保留原生叹号。任务警报由右上消息说清是哪台机关，鼠夹和毒饵在叹号下挂四个字的牌子 | 环境警报沿用原版。鼠夹的字只在布夹与治伤课启用。练习推瓶失手时，当前鼠只看失手文字 |
| 搜刚才发现目标的地方 | [追猎取样](../src/RatLab.Advanced/Hunt.cs)、敲锅命中、[内鬼报点](../src/RatLab.Advanced/MoleMarks.cs)和放逐失败回场都画六成大小的原版叹号，不响，越旧越淡，位置固定，同一只鼠只留一个 | 同样用小叹号 |
| 找任务、新笼位或中毒的队友 | 在那个位置[挂一块黑牌](../src/RatLab.Advanced/HudMarkers.cs)，样子照原版键帽：侦察时写最近的已揭晓、未完成任务，搬笼后写「笼子」，队友中毒写剩余秒数。画面外时贴边显示，不压住评分框、技能条和按键行。任务进度改变会更新短名，笼体坐标迟到时可校正 | 对应课程沿用相同牌子与目标判定 |
| 追踪仍有权看见的身体 | [侦察员看厨师、守望者看自己的机器厨师、通灵师离体看原身与可借鼠尸、还魂时只看可借鼠尸、牧羊人在传送窗口看内鬼](../src/RatLab.Advanced/ScoutVision.cs) | 同样按当前查看资格收回剪影。日常辨认内鬼仍需直视 |
| 判断危险方向 | [侦察员警觉](../src/RatLab.Advanced/ScoutAlert.cs)按厨师视线亮边，断视或采样过期后收起 | 用本机视线估计。亮边不提供精确地点或距离 |

**1.0.1 的目标描边。** [ScoutVision](../src/RatLab.Advanced/ScoutVision.cs) 先记下准星目标或直视中的内鬼，等 `TailIk` 和 `LookAtIK` 更新骨骼后，再由 `RimDriver.LateUpdate` 烘焙本帧轮廓。过期或已撤销的目标不补画。

**叹号下只有两种牌子，都只给真人厨师看。** 毒饵写「毒饵被拿」，标的是首次拿起的地点。鼠或杂物压响同一只夹子，都写「鼠夹响了」。其他叹号下不挂牌子，机器厨师、微波炉、厕所和蜡烛由右上的消息说明。

联机和练习共用[同一套标记](../src/RatLab.Advanced/HudMarkers.cs)，沿用原版投影、贴边与回收。Build 27255890 的原生标记默认计时 10 秒。显示超过 3 秒且镜头距地点水平不足 2 米时，可提前退场。相同非空编号的标记仍在时，重复通知会重置计时，位置不会自动更新。模组有自己的过期时间，不能按响声次数推算画面上的点数。合并双厕连续报警只在纸面上推演过。

[《黎明杀机》幸存者 HUD 的设计说明](https://forums.bhvr.com/dead-by-daylight/kb/articles/369-developer-update-january-2023)把当前动作放到队友头像旁，刻意省去精确位置，见[开发团队在 Steam 的说明](https://store.steampowered.com/news/posts/?appids=381210&enddate=1677165972&feed=steam_community_announcements#:~:text=Each%20Survivor%20will%20now%20display)。这里也要分开核对行动和位置。练习包扎失手时，操作者读到结果，伤鼠所在处播放痛叫。若给附近厨师增加视觉提示，先核实可听范围和遮挡，避免额外泄露坐标。

**对照试玩。** 固定房规、任务路线和厨师，轮换显示方案。让鼠在报点后换路，连续向一侧厕所投纸，再由另一只鼠踩夹。分别记出声次数、标记位置与寿命、厨师是否改道、能否赶上。再试静音和灰阶，核对玩家能否分清事件与导航。牧羊人沿报点加速仍读取[原标记坐标](../src/RatLab.Advanced/ChefMovement.cs)，换图标后也要复查加速和落点。

## 改完怎么查

参照 [Piik 的自查方法](https://github.com/TNTcraftHIM/Piik/blob/1aa2aa67dd06018a679922eb8b1dd256e7bc609b/docs/standards/engineering.md#ablation-and-review)，先在前台走一遍玩家的操作。[组合测试](maintenance.md#组合测试)使用[面板与 HUD 替身](../eng/smoke.ps1)，字体、遮挡、点击范围和按下到松开之间的变化还需看[隔离实机](maintenance.md#隔离实机与真人联机)。

1. **点的是哪一项？** 分别点名称、开关、加减和返回。看焦点落在哪里，哪些控件可按，禁用项是否说明原因。按住时切页再松开，不能误点下一行。客机能查看房规，不能写入房主设置。
2. **数值是否一致？** 试最小值、加减一步、上限和本页恢复。对照画面、保存值和实际生效局次。例如守望者的折返读条显示 0.8 秒，按一次加号应到 0.9 秒，配置值从 8 到 9。核对单位、增减方向、零值和取整，分清百分比、百分点与实际转移量。
3. **换人、换语言还能认出对象吗？** 在窄窗口里切换简中和英文，试两个长名、同名、缺字和姓名晚到。[翻牌面板](../src/RatLab.Advanced/TarotHud.cs)按身体编号判断本人。缺字先查后备字库，再按完整文字元素略过无法显示的部分。无可用字形时回退到「一只鼠」等称呼。名字各占一行，太长就缩小字号，不截断。检查动词、双方关系、数字和单位是否完整。同名时互换身份再看一次，本人那行写「你」，不能把少了写成多了。
4. **几件事一起发生时还能操作吗？** 让长任务换行、读条出判定、收到通知或翻牌。查准星、目标区、按键和进度是否可见。再试松手、目标离开、换身和退厅，旧字、旧键帽和点击都要收回。静音和灰阶下分别看一次。

| 改动 | 正常操作和反例 | 复核入口 |
| --- | --- | --- |
| 房规与回收 | 两页各改一个值，只恢复其中一页，另一页保留。卸载正在看的模组后回到有效的页，卸载别的模组仍留原处 | [数值](../tests/RatLab.Smoke/PanelSettingsScenarios.cs)、[语言](../tests/RatLab.Smoke/LanguageScenarios.cs)与[回收](../tests/RatLab.Smoke/LifecycleScenarios.cs) |
| 大厅与翻译 | 中文房主调格斗家挣脱次数 10 → 12 → 10，只写两次。英文客机同步显示，本机预设保持 6。缺模块时看房主原文。用 F8 和便签各进一次，关闭后检查普通暂停菜单 | [只读场景](../tests/RatLab.Smoke/LobbyScenarios.cs)与[双端大厅](../tests/RatLab.LobbyPair/README.md) |
| 交互与 HUD | 试改绑、手柄、未绑定和长键名。窄画面能看清动作、数值和单位。普通挣扎按一下到一半。格斗家能挣脱时按本局总次数累计，放下重抓归零。检查暂停、换身和原版拿放 | [绑定显示](https://docs.unity3d.com/Packages/com.unity.inputsystem@1.11/manual/ActionBindings.html#displaying-bindings)、[挣扎练习](../extensions/Practice/StruggleChecks.cs)与[三端对照](../tests/RatLab.RushTrio/README.md) |
| 披物与藏碗 | 对照披物前后鼠与厨师的按键行。试贴墙转镜头、转身失去目标、自己出碗和厨师揭碗。查假碗消失时机 | [物品伪装](../extensions/Practice/PropChecks.cs)、[碗下分身](../extensions/Practice/BowlDecoyChecks.cs)和[三端脚本](../tests/RatLab.LocalTrio/README.md#披物和碗分身) |
| 通灵师 | 主动离体对照死后幽灵，检查原身优先、自己遗体不提示、法阵与还魂互斥。再死一次应无还魂提示 | [还魂练习检查](../extensions/Practice/AfterlifeChecks.cs) |
| 地夹和治疗 | 包扎中途松手、移动、按 T 换人。对照本人左下百分比、右下按键和接手后的原生治疗条，重练后都归零 | [交接检查](../extensions/Practice/CareChecks.cs) |
| 赌徒 | 入场时按住方向再回中，核对只给鼠看碗号，倒计时照常。厨师先揭再抓，区分揭错、揭对但鼠逃掉和实际抓住 | [练习自检](../extensions/Practice/BowlRoundChecks.cs)与[三端操作](../tests/RatLab.LocalTrio/CardsPhysical.cs) |
| 任务锁与翻牌 | 核对短清单换行和 Tab 下的倒计时。分别看恋人双方和代抽者，旁观者无增减值。愚者假面没有效果行。厨师无牌，高塔警报另查 | [任务锁检查](../extensions/Practice/GoalLockChecks.cs)和[塔罗检查](../extensions/Practice/TarotChecks.cs)。实机另查多人同名、首死翻牌和复活后显示 |
| 任务、地图或练习 | 揭晓前不泄题。双厕投纸后核对任务书和短清单里的两组进度。挑战返厅再开餐厅，核对地点。练习中换语言保进度，换课无旧图 | [任务双端](../tests/RatLab.GoalsPair/README.md)、[地图双端](../tests/RatLab.RoomsPair/README.md)与[练习复核](maintenance.md#隔离实机与真人联机) |
