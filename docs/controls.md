# 控件库与界面自查

**谁能改，影响谁，何时生效？** 借鉴 [Piik 的控件选型](https://github.com/TNTcraftHIM/Piik/blob/1aa2aa67dd06018a679922eb8b1dd256e7bc609b/docs/standards/visual-language.md#control-selection)，把浏览与修改分开。F8 里的「守望者」，两端点名称都能看详情。房主点右侧开关决定下局是否入池，客机右侧只有文字。

## 按需求选控件

接入房规只需 [RatLab.API](api.md#设置与规则的归属)。其余实现供模块内部复用。跨模块先查[已有事件](events.md)和公开接口。

| 玩家要做什么 | 先复用这里 | 谁写入，何时收回 |
| --- | --- | --- |
| 进子页、切开关 | [Panel.RegisterOptions](../src/RatLab.API/Panel.cs) 登记入口。`Page` 进子页，`Toggle` 切开关，两者共用一行时选 `Feature`。见 [HostOptions](../src/RatLab.Advanced/Settings/HostOptions.cs) | 玩法插件只在值变化或 `Button` 确认点击时写配置。卸载时释放注册句柄 |
| 调数值、选地图 | 数值用 `Step`，显示倍率与步长分开处理，见 [SkillOptions.Slider](../src/RatLab.Advanced/Settings/SkillOptions.cs)。互斥项用 `Choice` | [RoomsPlugin.Options](../extensions/RatLab.Rooms/RoomsPlugin.cs) 把下标换回配置值。「原房重组挑战」下标 1 对应 `Mode = 3` |
| 按 F8、用大厅便签 | 两处都走 `Panel.OpenSettings()`。[LobbyNote](../src/RatLab.Config/LobbyNote.cs) 读使用键，遇到原版交互时让路 | 关客机页恢复暂停菜单。便签离厅时清理，只销毁自建对象和独立材质 |
| 统一房规行的外观和点击 | [NativePanel](../src/RatLab.Config/NativePanel.cs) 的 `Next` 按行复用，`CreateRow` 组装原版 `CustomButton` 和文字，`End` 清掉点击 | [Config](../src/RatLab.Config/Plugin.cs) 用同一 [IPanelView](../src/RatLab.API/IPanelView.cs) 注册与注销。Panel 在绘制结束后释放被替换的视图 |
| 在原版介绍页勾选跳过 | [IntroReminder](../src/RatLab.QoL/IntroReminder.cs) 复用原版勾选行，只在建行时绑定监听 | 用 [SetIsOnWithoutNotify](https://docs.unity3d.com/Packages/com.unity.ugui@2.0/api/UnityEngine.UI.Toggle.html#UnityEngine_UI_Toggle_SetIsOnWithoutNotify_System_Boolean_) 回填。玩家改动才保存本机设置 |
| 看来向或固定位置 | [ScoutAlert](../src/RatLab.Advanced/ScoutAlert.cs)在原画布的屏幕边缘显示方向。[追猎分析](../src/RatLab.Advanced/Hunt.cs)用 `NativeHud.HuntMarker` 标出固定位置 | 亮边不拦截点击，收到断视通知立即熄灭，迟到的旧采样不能再次点亮。分析逐次取样，标记到期或追猎结束时清除 |
| 看结果、冷却或伤势 | 本机短消息用 `Panel.Notify`。持续状态由 [LocalView.Draw](../src/RatLab.Advanced/LocalView.cs) 交给 [NativeHud](../src/RatLab.Advanced/NativeHud.cs) 的 `Meter` 或 `StatusLine` | 原版收起消息。个人 HUD 只认本局当前身体。暂停、帧过期时 `Hide`，换身、换局时 `Reset` |
| 看教学纸条、选流派 | [RoleIntro](../src/RatLab.Advanced/RoleIntro.cs) 和 [ChefChoiceHud](../src/RatLab.Advanced/ChefChoiceHud.cs) 共用 `HudArt.Ribbon`、`Label` 和 `Binding` | 教学按当前设备显示键名或缺键提示，候选键避开原版绑定。[静态文字关闭射线检测](https://unity.com/how-to/unity-ui-optimization-tips) |
| 看动作名和挣扎进度 | `NativeHud.ActionPrompt` 按动作和 `GetActionDisplayString` 的键名匹配右下交互行。`DrawStruggleBar` 只借空闲救援条 | 退出时恢复原文字和底色。若原版已接手，保留它的新值 |
| 查任务和线索 | [TaskBook](../src/RatLab.Advanced/TaskBook.cs) 沿用原版任务卡和短清单。[RoomHints](../extensions/RatLab.Rooms/RoomHints.cs) 按同一套房名处理扩建和挑战 | 对照 [Tab 图层](../extensions/RatLab.Rooms/NativeFloorPlan.cs) 与门牌，核对原房和复制房。先确认[号码纸](../src/RatLab.Advanced/PhoneClue.cs)能显示十位数字，才换拨号目标。退厅还原材质与原号 |
| 看练习课程和小地图 | [PracticeHud](../extensions/Practice/PracticeHud.cs) 复用 `HudArt`。练习版 `Panel.Notify` 由 [LocalBindings](../extensions/Practice/LocalBindings.cs) 转给本机 | [Room](../extensions/Practice/Room.cs) 管显示。退出拼房时 [BranchMap.Clear](../extensions/Practice/BranchMap.cs) 删除地图，恢复原版任务书 |

**后台也会读取房规。** 房主没装 Config 时，[Listing.Capture](../src/RatLab.API/LobbyOptions.cs) 仍会遍历子页，`panel.Hosting` 也为真。绘制时别无条件重置、抽签或发消息。[API.Capture](../src/RatLab.API/Capture.cs) 管的是厨师抓取。

**保留可翻译的键。** `panel.Note(Text.Label("skill.hunt-note", HuntRules.MaxTier))` 用 [Caption](../src/RatLab.API/Caption.cs) 保留键和数字。页名、功能名和互斥项传词表与键。跨表名称随[入口登记](../src/RatLab.Advanced/Plugin.cs)。[客机核对](localization.md)失败时保留房主原文。

**平衡设置在首页顶部。** F8 打开「职业与任务」。12 项均为默认值时显示「已采用本版平衡（12 项）」。有改动时，房主可按「应用本版平衡（12 项）」恢复[列出的参数](design.md#技能参数)，客机只能查看。

**房规太挤怎么办？** 个别说明过长，先删掉与标签重复的话，保留条件、结果和单位。小窗口里整页仍缩得难读时，把适合一起调整、单独恢复的一组参数和相关 `Note` 移到带词条键的 `Page`。房主在父页和子页各试一次「恢复本页默认」。每次先改两页，确认恢复后另一页保留手调值。同版房主和客机互换简中与英文，在同样大小的窗口里对照改动前后的最小字号和换行。页名和说明应随本机语言切换，两端仍能从原页逐级返回。客机只读房主的值，本机预设不变。

## 对局里先看哪里

**v53按玩家下一步的动作安排提示。** 先问谁能据此行动、还能行动多久。把相关的数字放到动作旁边，颜色只作辅助。实测范围见[验证记录](verification.md)。

| 玩家此刻的问题 | 放在哪里 | 何时变化 |
| --- | --- | --- |
| 接下来做什么，何时继续 | 左上原生短清单。任务锁紧跟最后一行可见文字 | 按 Tab 打开任务书、厨师没有短清单时，倒计时独立放在左上。练习教学占位时接在教学下方 |
| 我还剩多少，为什么用不了 | 左下个人技能和状态 | 显示当前身体的冷却、储备、伤势或受阻原因。恢复、换身或失去资格后收起对应行 |
| 瞄准这里能按什么 | 右下原版交互行，长按进度沿用原生读条 | 键帽跟随当前绑定。只把被锁住的主线动作改成暂停提示，放下物品、开笼救援仍按各自条件判断 |
| 刚刚发生了什么 | 右上原生消息区 | 例如任务刚暂停时短报一次。相同局次和截止时间的重复帧不重播，持续倒计时留在左上 |
| 抽到哪张牌，谁受影响 | 上方居中的[塔罗牌](../src/RatLab.Advanced/TarotHud.cs) | 与职业介绍、流派选择、任务区或通知横向相交时向下避让。空间不足、打开任务书或出现紧急预警时暂时收起，原截止时间照走 |
| 现在要躲、停还是选 | 准星附近优先留给必须马上响应的提示 | 例如机器厨师即将能抓鼠、回声者正在监听。已有部分普通结果仍经 `NativeHud.Say` 借用中央横幅，新增普通结果优先用右上通知 |
| 在小厨房里该做什么 | 上方居中的[猜碗提示](../src/RatLab.Advanced/BowlHud.cs) | 准备时遮住入场过程。揭碗和追抓时，倒计时紧跟动作。只有入局鼠在揭碗前看见自己的碗号 |

[任务锁](../src/RatLab.Advanced/GoalLock.cs)默认关闭。开启后以房主的截止时间为准，最后一星结束对局，不再开新锁。[`HudArt.TaskBottom` 和 `DrawGoalLock`](../src/RatLab.Advanced/NativeHud.cs)按最后一行可见文字的下缘摆放倒计时。长任务换行时跟着下移，忽略末尾空行，保留原版的清单内容与任务划线。

[翻牌](../src/RatLab.Advanced/Tarot.cs)由房主一次结算。老鼠、内鬼和幽灵都能看牌，都能看见抽牌者、受牌鼠和相关搭档的名字。[恋人的变化量](game-copy.md#同一张牌给谁看)只给配对双方看，代抽的第三人看不到数字。内鬼活着时也可受牌或成为「恋人」搭档。厨师不收牌。抽到「高塔」时，厨师仍会收到受牌鼠所在处的原版警报，画面不揭示牌面。活鼠首抽「愚者」时第一面只显示牌名和图案。没有搭档的恋人等无效牌会补抽，只显示最终结果。四秒是本次展示期限，切语言、开关 Tab 或隐藏后恢复都不续时，也不重抽。猜碗、决斗和放逐中的参与者先看自己的操作界面。

摆放参考 [NN/g 的邻近原则](https://www.nngroup.com/articles/gestalt-proximity/)和 [Bungie 对增益与减益提示的取舍](https://www.bungie.net/7/en/News/Article/twid-04-11-2024)。把同一件事的提示放近，例如暂停秒数跟着任务走。多个状态同时出现，先保住决定眼前动作的那一项。具体位置和避让顺序是本项目的选择。

## 按键与冲突

**先看角色、持物和准星下的动作，再看按键。** 下表列原版餐厅的默认绑定。职业动作须开启相应玩法。手柄面键按 Xbox / PlayStation 排列。

| 动作 | 默认键鼠 | 手柄 | 谁优先 |
| --- | --- | --- | --- |
| 主交互 `Interact_Use` | E | X / □ | 傀儡师披物时不能互动，按嘲讽键放下。鼠正常叼物时，准星下能带物操作的目标优先。移开再放下。联机职业局开启「鼠夹与受伤」时，空手对准队友[拆夹、叫醒或治疗](#布夹与治伤) |
| 厨师用同一主交互 | E | X / □ | [先选原版目标](../src/RatLab.Advanced/CloakGuard.cs)，抓鼠、关鼠等优先。守望者空手走近可按 E [接手被扣的鼠](#守望者和追猎者)。赌徒进厨房后[先揭碗，再抓鼠](#进厨房猜碗)。瞄准披物的鼠时显示[原物拾取提示](../src/RatLab.Advanced/PropHint.cs)。职业局[默认允许搬空笼](../src/RatLab.Advanced/Settings/HostOptions.cs)。空手瞄准关好的空笼，[长按 0.8 秒搬笼](../src/RatLab.Advanced/CageMove.cs)。追猎时空手、无读条且没有其他使用键目标，看到提示后才能[点按分析脚印](../src/RatLab.Advanced/Hunt.cs) |
| 副交互 `Interact_Use_2` | Q | Y / △ | 空手站稳时长按可包扎。鼠叼打火机，对准法阵未点亮的小蜡烛点火。与下一行共用手柄键 |
| 投掷、开火 `Interact_LMB` | 鼠标左键 | Y / △ | 拿着可投物时投出，厨师持枪时开火。检查两种动作是否可用，不能只看手柄键名 |
| 进食、放置 `Interact_RMB` | 鼠标右键 | B / ○ | 鼠持食物进食，厨师按提示放置物品或复位鼠夹。抱鼠复夹时，放鼠仍用主交互 |
| 鼠嘲讽 `Taunt`、厨师手电 `ToggleFlashlight` | F | 鼠按十字键右，厨师按上 | [通灵师](#通灵师的按键)的离体、归位与还魂也用嘲讽键。[傀儡师和欺诈师](#披物与藏碗)随目标和藏身状态切换动作。塔罗师空手且未读条时可抽牌，笼内也可抽。内鬼在笼外自由行动时用同一嘲讽键报点。被抱时走挣扎，魔术师能换位就先换位，该次[不计挣扎](design.md#被抱时怎么挣扎)。厨师只切手电 |
| 冲刺 `Sprint` | 左 Shift | RT / R2 | 鼠按住冲刺，幽影鼠站稳时隐去。厨师点按发动流派主技能。回声者[听见脚步就能空手再敲](../src/RatLab.Advanced/Rules/Listen.cs)，默认到原定监听结束后 6 秒截止 |
| 跳跃 `Jump` | 空格 | A / × | 飞鼠空手爬墙时点按蹬开，空手下落时按住滑翔 |
| 厨师姿势 `Crouch`、`Prone` | Ctrl、C | R3、L3 | 前者轮换站、蹲、趴，后者直接趴下或起身。满足[屏息条件](design.md#厨师通用工具)后按趴姿计时 |

**牧羊人按冲刺键时看手里抱着谁。** 抱着清醒的鼠，首次显示“策反并放走”。现任内鬼还活着时，抱另一只合格的鼠可直接“换内鬼”。空手且本次报点仍可用时，同一键改为传送。换人后不能沿用旧报点传送。内鬼死亡时给厨师提示“内鬼已死，报点冷却已重置”。验收时把[换人、死亡和复活](protocol.md#重新策反)分开试。

**绑定与固定键。** Build 27255890 的原版设置页可调镜头灵敏度和反转，未见改键入口。读动作时用当前绑定，键帽用 [`HudArt.Binding`](../src/RatLab.Advanced/NativeHud.cs)。[自检改绑](../extensions/Practice/PracticeMenuChecks.cs)只在测试时临时覆盖。大厅 [F8](../src/RatLab.API/Panel.cs) 是固定键。

**仅练习房。** [H 开目录、R 重练](../extensions/Practice/PracticeFocus.cs)，[G、T、Y、V](../extensions/Practice/Room.cs) 随课程变化，均是固定键盘键。巡览按 Y 去酒瓶旁。塔罗师课按 T 选牌，倒吊人和教皇可按 Y 对照笼内外。六鼠分身课按 Y 躲碗，物品伪装课按 Y 换练习物品。联机躲碗用主交互。

### 通灵师的按键

[通灵师](../src/RatLab.Advanced/NativeHud.cs)沿用嘲讽键（默认 F，手柄十字键右）。活着时空手按键离体，靠近紫色原身再按归位，或靠近青绿色鼠尸借尸。两者都在伸手范围内且无遮挡时，优先回原身。

首次死亡且有还魂资格时，原版幽灵看到「借尸还魂」和「靠近另一只鼠的尸体」。靠近合格鼠尸至 0.75 米内、无遮挡时才提示「按 F 还魂」。在法阵上同时按主交互键时优先处理原版复活。还魂、法阵复活或天使复活成功后，本局就不能再次还魂。职业对抗可选[法阵次数随鼠数调整](architecture.md#法阵次数)，默认关。天使与还魂不扣法阵次数。

**塔罗师首次死亡后**，有资格的幽灵看见「最后一次翻牌」。按嘲讽键（默认 F，手柄十字键右）即可尝试自救，无需寻找鼠尸。先亮出的天使是牌面提示，等翻完再确认是否复活。结算为愚者就继续当幽灵，本局不能重抽。在可用法阵上同时按交互键，优先处理法阵。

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

[动作名](../src/RatLab.Advanced/NativeHud.cs)跟随当前的嘲讽键。以下用默认键 F 和 E。

| 当前状态 | 玩家看到的动作 | 按下之后 |
| --- | --- | --- |
| 傀儡师空手瞄准可用物品 | F「披上物品」 | 切到第三人称。可移动，收起交互和表情提示，保留语音和任务书 |
| 已披物 | F「放下物品」 | 原物落在脚边，恢复交互。当帧按 E 不会又捡起来 |
| 准星移开物品，靠近合格队友或鼠尸 | F「伪装」，成功后改为「解除伪装」 | 带着鼠替身仍能互动。用 E 躲进普通碗后按 F，会同时解除和出碗 |
| 欺诈师空手站稳 | F「放出分身」。用 E 躲进真碗后改为「放出假碗」 | 最多六只假鼠或同款假碗。假碗没有拾取或钻入提示，离开真碗后一起消失 |

厨师抓走鼠替身、拿走披物或揭开傀儡师藏身的普通碗时，傀儡师看到「成功脱身，快跑！」和 2 秒加速倒计时。自己出碗不触发。揭碗后若鼠替身还在，仍可再挡一次抓捕。

## 警报、位置与可见性

**先区分要赶去的地方、刚才的取样点和此刻仍能看见的目标。** 同一只鼠在吧台被报点后转到墙后，旧报点仍留在吧台。只有当前技能允许实时查看时，轮廓才跟着鼠走。

| 玩家要做什么 | 联机版 | 单人练习房 |
| --- | --- | --- |
| 赶往事发地点 | 开笼失手、鼠夹、机器厨师、「高塔」和[任务警报](../src/RatLab.Advanced/ServiceAlerts.cs)用原生叹号。机器厨师标自己所在处 | 环境警报沿用原版。推瓶失手会发出地点警报请求，当前鼠只看失手文字 |
| 搜刚才发现目标的地方 | [追猎取样](../src/RatLab.Advanced/Hunt.cs)、敲锅和牧羊人收到的报点沿用原版叹号。[内鬼本人](../src/RatLab.Advanced/MoleMarks.cs)另有带名字的回显 | 这几类固定报点改用空心菱形。追猎取样静默，敲锅每声保留首次命中的反馈音 |
| 找任务或新笼位 | [侦察目标与搬笼标记](../src/RatLab.Advanced/NativeHud.cs)给原生图标加底色和短名，仍有叹号。侦察只选最近的已揭晓、未完成目标。笼体坐标迟到时可校正 | 用路标图形配短名，位置和资格判定沿用原逻辑 |
| 追踪仍有权看见的身体 | [侦察员看厨师、通灵师离体看原身与可借鼠尸、还魂时只看可借鼠尸、牧羊人在传送窗口看内鬼](../src/RatLab.Advanced/ScoutVision.cs) | 同样按当前查看资格收回剪影。日常辨认内鬼仍需直视 |
| 判断危险方向 | [侦察员警觉](../src/RatLab.Advanced/ScoutAlert.cs)按厨师视线亮边，断视或采样过期后收起 | 用本机视线估计。亮边不提供精确地点或距离 |

[菱形和路标](../extensions/Practice/MarkerArt.cs)只随练习房编译。联机版没有统一换图标，也不能按叹号底色推断紧急程度。Build 27255890 的原生标记默认计时 10 秒。显示超过 3 秒且镜头距地点水平不足 2 米时，可提前退场。相同非空编号的标记仍在时，重复通知会重置计时，位置不会自动更新。模组有自己的过期时间，不能按响声次数推算画面上的点数。合并双厕连续报警仍是[推演](../RatLabTheory/paper.md#减少提示怎么反倒更吵了)。

[《黎明杀机》幸存者 HUD 的设计说明](https://forums.bhvr.com/dead-by-daylight/kb/articles/369-developer-update-january-2023)把当前动作放到队友头像旁，刻意省去精确位置，见[开发团队在 Steam 的说明](https://store.steampowered.com/news/posts/?appids=381210&enddate=1677165972&feed=steam_community_announcements#:~:text=Each%20Survivor%20will%20now%20display)。这里也要分开核对行动和位置。练习包扎失手时，操作者读到结果，伤鼠所在处播放痛叫。若给附近厨师增加视觉提示，先核实可听范围和遮挡，避免额外泄露坐标。

**对照试玩。** 固定房规、任务路线和厨师，轮换显示方案。让鼠在报点后换路，连续向一侧厕所投纸，再由另一只鼠踩夹。分别记出声次数、标记位置与寿命、厨师是否改道、能否赶上。再试静音和灰阶，核对玩家能否分清事件与导航。牧羊人沿报点加速仍读取[原标记坐标](../src/RatLab.Advanced/ChefMovement.cs)，换图标后也要复查加速和落点。

## 改完怎么查

参照 [Piik 的自查方法](https://github.com/TNTcraftHIM/Piik/blob/1aa2aa67dd06018a679922eb8b1dd256e7bc609b/docs/standards/engineering.md#ablation-and-review)，先确认操作命中了目标控件，再查画面和实际写入。[组合测试](maintenance.md#组合测试)使用[面板与 HUD 替身](../eng/smoke.ps1)。字体、遮挡和点击范围要看[隔离实机](maintenance.md#隔离实机与真人联机)。

| 改动 | 正常操作和反例 | 复核入口 |
| --- | --- | --- |
| 房规与回收 | 试上下限和本页重置。按下后切语言再松开，旧点击不能落到新行。卸载当前页回首页，卸载旁页仍留原处 | [数值](../tests/RatLab.Smoke/PanelSettingsScenarios.cs)、[语言](../tests/RatLab.Smoke/LanguageScenarios.cs)与[回收](../tests/RatLab.Smoke/LifecycleScenarios.cs) |
| 大厅与翻译 | 中文房主调格斗家挣脱次数 10 → 12 → 10，只写两次。英文客机同步显示，本机预设保持 6。缺模块时看房主原文。用 F8 和便签各进一次，关闭后检查普通暂停菜单 | [只读场景](../tests/RatLab.Smoke/LobbyScenarios.cs)与[双端大厅](../tests/RatLab.LobbyPair/README.md) |
| 交互与 HUD | 试改绑、手柄、未绑定和长键名。窄画面能看清动作、数值和单位。挣扎一次进度过半，放下重抓归零。检查暂停、换身和原版拿放 | [绑定显示](https://docs.unity3d.com/Packages/com.unity.inputsystem@1.11/manual/ActionBindings.html#displaying-bindings)、[挣扎练习](../extensions/Practice/StruggleChecks.cs)与[三端对照](../tests/RatLab.RushTrio/README.md) |
| 披物与藏碗 | 对照披物前后鼠与厨师的按键行。试贴墙转镜头、转身失去目标、自己出碗和厨师揭碗。查假碗消失时机 | [物品伪装](../extensions/Practice/PropChecks.cs)、[碗下分身](../extensions/Practice/BowlDecoyChecks.cs)和[三端脚本](../tests/RatLab.LocalTrio/README.md#披物和碗分身) |
| 通灵师 | 主动离体对照死后幽灵，检查原身优先、自己遗体不提示、法阵与还魂互斥。再死一次应无还魂提示 | [还魂练习检查](../extensions/Practice/AfterlifeChecks.cs) |
| 地夹和治疗 | 包扎中途松手、移动、按 T 换人。对照本人左下百分比、右下按键和接手后的原生治疗条，重练后都归零 | [交接检查](../extensions/Practice/CareChecks.cs) |
| 赌徒 | 查入场遮挡、鼠端碗号和移动、厨师两次交互与两段计时。分别试揭错、揭对但鼠逃掉、实际抓住 | [练习自检](../extensions/Practice/BowlRoundChecks.cs)与[三端操作](../tests/RatLab.LocalTrio/CardsPhysical.cs) |
| 任务锁与翻牌 | 把短清单换成两行长任务，按住再松开 Tab，换到厨师，检查倒计时紧跟文字或独立靠左。同帧翻牌、出职业介绍和警告，核对首帧遮挡、剩余时长和退场。对照天使无人可救、恋人无搭档时补抽，教皇从笼外救人和首抽愚者 | [任务锁检查](../extensions/Practice/GoalLockChecks.cs)与[塔罗检查](../extensions/Practice/TarotChecks.cs)。分别核对当事鼠、旁观鼠、内鬼和幽灵的姓名显示。恋人两人看增减，第三人只看配对。另查刚复活的鼠能否看到天使牌。厨师无牌，另查高塔警报 |
| 任务、地图或练习 | 揭晓前不泄题。双厕投纸后核对任务书和短清单里的两组进度。挑战返厅再开餐厅，核对地点。练习中换语言保进度，换课无旧图 | [任务双端](../tests/RatLab.GoalsPair/README.md)、[地图双端](../tests/RatLab.RoomsPair/README.md)与[练习复核](maintenance.md#隔离实机与真人联机) |
