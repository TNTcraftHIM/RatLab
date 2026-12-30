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

**保留可翻译的键。** `panel.Note(Text.Label("map.traps", SnareRules.Distance))` 用 [Caption](../src/RatLab.API/Caption.cs) 保留键和数字。页名、功能名和互斥项传词表与键。跨表名称随[入口登记](../src/RatLab.Advanced/Plugin.cs)。[客机核对](localization.md)失败时保留房主原文。

**房规太挤怎么办？** 个别说明过长，先删掉与标签重复的话，保留条件、结果和单位。小窗口里整页仍缩得难读时，把适合一起调整、单独恢复的一组参数和相关 `Note` 移到带词条键的 `Page`。房主在父页和子页各试一次「恢复本页默认」。每次先改两页，确认恢复后另一页保留手调值。同版房主和客机互换简中与英文，在同样大小的窗口里对照改动前后的最小字号和换行。页名和说明应随本机语言切换，两端仍能从原页逐级返回。客机只读房主的值，本机预设不变。

## 按键与冲突

**先看角色、持物和准星下的动作，再看按键。** 下表列原版餐厅的默认绑定。职业动作须开启相应玩法。手柄面键按 Xbox / PlayStation 排列。

| 动作 | 默认键鼠 | 手柄 | 谁优先 |
| --- | --- | --- | --- |
| 主交互 `Interact_Use` | E | X / □ | 鼠持物时，准星下能带物操作的目标优先。移开再放下。空手对准受伤队友[长按 1 秒治疗](design.md#队友救助与自行恢复) |
| 厨师用同一主交互 | E | X / □ | [先选原版目标](../src/RatLab.Advanced/CloakGuard.cs)，抓鼠、关鼠等优先。空手瞄准关好的空笼可[长按 0.8 秒搬笼](../src/RatLab.Advanced/CageMove.cs)。追猎时空手、无读条且没有其他使用键目标，看到提示后才能[点按分析脚印](../src/RatLab.Advanced/Hunt.cs) |
| 副交互 `Interact_Use_2` | Q | Y / △ | 鼠叼打火机，对准法阵未点亮的小蜡烛点火。与下一行共用手柄键 |
| 投掷、开火 `Interact_LMB` | 鼠标左键 | Y / △ | 拿着可投物时投出，厨师持枪时开火。检查两种动作是否可用，不能只看手柄键名 |
| 进食、放置 `Interact_RMB` | 鼠标右键 | B / ○ | 鼠持食物进食，厨师按提示放置物品或复位鼠夹。抱鼠复夹时，放鼠仍用主交互 |
| 鼠嘲讽 `Taunt`、厨师手电 `ToggleFlashlight` | F | 鼠按十字键右，厨师按上 | 鼠职按技能条件响应。被抱时魔术师能换位就先换位，该次[不计挣扎](design.md#被抱时怎么挣扎)。厨师只切手电 |
| 冲刺 `Sprint` | 左 Shift | RT / R2 | 鼠按住冲刺，幽影鼠站稳时隐去。厨师点按发动流派主技能 |
| 跳跃 `Jump` | 空格 | A / × | 飞鼠空手爬墙时点按蹬开，空手下落时按住滑翔 |
| 厨师姿势 `Crouch`、`Prone` | Ctrl、C | R3、L3 | 前者轮换站、蹲、趴，后者直接趴下或起身。满足[屏息条件](design.md#厨师通用工具)后按趴姿计时 |

**绑定与固定键。** Build 27255890 的原版设置页可调镜头灵敏度和反转，未见改键入口。读动作时用当前绑定，键帽用 [`HudArt.Binding`](../src/RatLab.Advanced/NativeHud.cs)。[自检改绑](../extensions/Practice/PracticeMenuChecks.cs)只在测试时临时覆盖。大厅 [F8](../src/RatLab.API/Panel.cs) 是固定键。

**仅练习房。** [H 开目录、R 重练](../extensions/Practice/PracticeFocus.cs)，[G、T、Y、V](../extensions/Practice/Room.cs) 随课程变化，均是固定键盘键。巡览按键盘 Y 去酒瓶旁。

**仅受伤练习。** 在「布夹与治伤」脱夹且清醒后，空手停稳，[按住 Q 或手柄 Y / △ 自愈 8 秒](../extensions/Practice/SelfCare.cs)。投出物品后必须松开再按。按住 E 或手柄 X / □ 叫醒 1 秒、拆夹 4 秒。救援后松开再按 4 秒才能治疗。v43 联机房沿用 1 秒救醒并治伤。

**练习中的单键判定。** [推瓶](../extensions/Practice/BottleCheck.cs)和[治疗](../extensions/Practice/CareCheck.cs)出题时继续按住原键，进绿区时点按提示键。按早或超时算失手。[按键选择](../extensions/Practice/TimingCheck.cs)优先借用空闲的 C / L3，冲突时改用 Ctrl / R3，都占用就跳过。救醒和拆夹不出题。失手保留进度，推瓶会报地点，治疗只让患者原地痛叫一声。

## 警报、位置与可见性

先确定收到消息的人此刻能做什么，再确定画面能断言什么。要检验玩家会不会把一次报点当成持续透视。用同一只鼠检验，先在吧台被发现，再走到墙后。固定标记应该留在吧台，授权透视才可以跟进墙后，警觉亮边只反映当前视线。

**现状。** Build 27255890 的 `GameScreen.AlertMessageElementPrefab` 是 70 × 70 的圆底和一层 TMP 叹号。原生黑底红叹号默认从最近一次通知起计 10 秒，出现 3 秒后镜头距地点水平不足 2 米可提前退场。相同非空编号仍在时重复通知只续时。模组的[金色路标](../src/RatLab.Advanced/NativeHud.cs)只改底色并加标签，保留了红叹号。黑黄两种背景没有统一的紧急等级。内鬼报点时，牧羊人得到静默黑底位置，内鬼本人看金底姓名回显。两端均为报点时的位置。练习推瓶失败会发原生报警请求，当前鼠看不到厨师的感叹号。一次报点也可以无声，所以不能用声音次数代替画面中出现的点数。

| 玩家需要知道什么 | 现行例子 | 建议的视觉约定，待验证 |
| --- | --- | --- |
| 现在折返还来得及吗 | 鼠夹、输错密码、推瓶失误（仅练习）、[双炉与双厕](../src/RatLab.Advanced/ServiceAlerts.cs) | 可打断的突发事件保留黑底红叹号。第一次响，重复时只更新原标记。仅结算的消息交给星数或任务书 |
| 刚才在哪里 | [追猎取样](../src/RatLab.Advanced/Hunt.cs)、敲锅、内鬼报点、放逐失败或超时后的回场点 | 空心琥珀菱形停在取样点。下一次合法取样才换位置。同一声敲锅即使命中多只，也只响一次 |
| 下一步往哪里走 | 最近未完成的任务、搬空笼后的笼位 | 金色路标配短名，去掉红叹号。笼体同步后可校正位置，任务标记只跟踪机关 |
| 隔墙还能看到谁 | [侦察员看厨师、通灵师看本体与可借鼠尸、牧羊人在成功报点的传送窗口看内鬼](../src/RatLab.Advanced/ScoutVision.cs) | 只有此刻仍有实时视野权限才画随实体运动的剪影。能力失效立即清除，不能把最后位置升级为持续透视 |
| 我能认出哪个东西 | 原版嗅觉的物品轮廓，牧羊人平时辨认视线内的内鬼 | 保留原版嗅觉。内鬼的日常描边只在直视时画，两者各自遵守原判定 |
| 危险从哪边来 | [侦察员警觉](../src/RatLab.Advanced/ScoutAlert.cs) | 屏幕只亮一侧。不给精确坐标、轮廓或距离。收到断视确认便熄灭 |

**依据和限度**

**练习中已接入的部分。** [练习图标](../extensions/Practice/MarkerArt.cs)只换绘制层。追猎、敲锅与内鬼报点用空心菱形，追猎采样静默，敲锅每声保留首次命中的反馈音。搬笼与侦察最近任务用金色路标。原版夹响等环境警报照旧。双厕收点仍是[推演](../RatLabTheory/paper.md#减少提示怎么反倒更吵了)，联机包没有改图标。

- [《守望先锋 2》的报点设计](https://overwatch.blizzard.com/en-us/news/23785337/an-inside-look-at-the-ping-system/)明确区分可见中的目标和最后发现处。[《彩虹六号：围攻》Ping 2.0](https://news.ubisoft.com/en-us/article/2r5hr884VuucgwjWXk0Nty/rainbow-six-siege-operation-shadow-legacy-operator-map-and-gameplay-update-guide)用目标类别补充位置。这里借用信息的含义，菱形和路标由本项目试选。
- [Xbox 无障碍指南 103](https://learn.microsoft.com/en-us/xbox/accessibility/xbox-accessibility-guidelines/103)建议组合图形、文字与声音。把两种叹号截图转成灰阶后仍应能区分事件与导航。治疗失手时操作者有文字反馈，仅在伤鼠处播放一次空间音效。若补视觉等价提示，应先匹配可听范围，避免额外暴露精确坐标。
- [《黎明杀机》的噪声通知](https://deadbydaylight.com/game/)展示了操作失败如何给追击方一条可行动的信息。这里分开处理，瓶身碰响报告固定地点，包扎失误只让伤鼠叫一次。没有额外扣进度，按对也不加速。
- [Bliss 等人的警报可靠性实验](https://pubmed.ncbi.nlm.nih.gov/7498189/)中，参与者会根据警报的可信度调整反应。[重复警示研究](https://www.frontiersin.org/journals/psychology/articles/10.3389/fpsyg.2020.528079/full)也观察到重复刺激下的反应减弱。两者研究情境都不同于餐厅，不能推导出“每几秒最多响几次”。应记录哪些是真报警却已经赶不及，哪些仅仅没有改变玩家决定。
- [游戏中预判与 HUD 位置的实验](https://pubmed.ncbi.nlm.nih.gov/21702329/)支持把相关信息放在关注区域附近，同时留出观察动作的空间。试把时机提示放在准星上方，保留原生读条。需核实点选、小屏和改键，避免关键互动被盖住。

**验收。** 同房规、同任务路线、同厨师，交替先看现行与候选。让鼠在报点后换路，连续向一侧厕所投纸，再由另一只鼠踩夹。记录厨师是否误以为菱形跟随、是否漏掉新夹响、抵达时能否干预，以及是否放弃了原来的追逐。另查静音与灰阶下的辨认、标记寿命和每次动作的发声次数。牧羊人沿报点加速仍读取[原标记坐标](../src/RatLab.Advanced/ChefMovement.cs)，只改显示时要证明赶路和落点判定都没变。

## 改完怎么查

参照 [Piik 的自查方法](https://github.com/TNTcraftHIM/Piik/blob/1aa2aa67dd06018a679922eb8b1dd256e7bc609b/docs/standards/engineering.md#ablation-and-review)，先确认操作命中了目标控件，再查画面和实际写入。[组合测试](maintenance.md#组合测试)使用[面板与 HUD 替身](../eng/smoke.ps1)。字体、遮挡和点击范围要看[隔离实机](maintenance.md#隔离实机与真人联机)。

| 改动 | 正常操作和反例 | 复核入口 |
| --- | --- | --- |
| 房规与回收 | 试上下限和本页重置。按下后切语言再松开，旧点击不能落到新行。卸载当前页回首页，卸载旁页仍留原处 | [数值](../tests/RatLab.Smoke/PanelSettingsScenarios.cs)、[语言](../tests/RatLab.Smoke/LanguageScenarios.cs)与[回收](../tests/RatLab.Smoke/LifecycleScenarios.cs) |
| 大厅与翻译 | 中文房主调格斗家挣脱次数 10 → 12 → 10，只写两次。英文客机同步显示，本机预设保持 6。缺模块时看房主原文。用 F8 和便签各进一次，关闭后检查普通暂停菜单 | [只读场景](../tests/RatLab.Smoke/LobbyScenarios.cs)与[双端大厅](../tests/RatLab.LobbyPair/README.md) |
| 交互与 HUD | 试改绑、手柄、未绑定和长键名。窄画面能看清动作、数值和单位。挣扎一次进度过半，放下重抓归零。检查暂停、换身和原版拿放 | [绑定显示](https://docs.unity3d.com/Packages/com.unity.inputsystem@1.11/manual/ActionBindings.html#displaying-bindings)、[挣扎练习](../extensions/Practice/StruggleChecks.cs)与[三端对照](../tests/RatLab.RushTrio/README.md) |
| 任务、地图或练习 | 揭晓前不泄题。双厕投纸后核对任务书和短清单里的两组进度。挑战返厅再开餐厅，核对地点。练习中换语言保进度，换课无旧图 | [任务双端](../tests/RatLab.GoalsPair/README.md)、[地图双端](../tests/RatLab.RoomsPair/README.md)与[练习复核](maintenance.md#隔离实机与真人联机) |
