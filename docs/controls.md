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

## 改完怎么查

参照 [Piik 的自查方法](https://github.com/TNTcraftHIM/Piik/blob/1aa2aa67dd06018a679922eb8b1dd256e7bc609b/docs/standards/engineering.md#ablation-and-review)，先确认操作命中了目标控件，再查画面和实际写入。[组合测试](maintenance.md#组合测试)使用[面板与 HUD 替身](../eng/smoke.ps1)。字体、遮挡和点击范围要看[隔离实机](maintenance.md#隔离实机与真人联机)。

| 改动 | 正常操作和反例 | 复核入口 |
| --- | --- | --- |
| 房规与回收 | 试上下限和本页重置。按下后切语言再松开，旧点击不能落到新行。卸载当前页回首页，卸载旁页仍留原处 | [数值](../tests/RatLab.Smoke/PanelSettingsScenarios.cs)、[语言](../tests/RatLab.Smoke/LanguageScenarios.cs)与[回收](../tests/RatLab.Smoke/LifecycleScenarios.cs) |
| 大厅与翻译 | 中文房主调格斗家挣脱次数 10 → 12 → 10，只写两次。英文客机同步显示，本机预设保持 6。缺模块时看房主原文。用 F8 和便签各进一次，关闭后检查普通暂停菜单 | [只读场景](../tests/RatLab.Smoke/LobbyScenarios.cs)与[双端大厅](../tests/RatLab.LobbyPair/README.md) |
| 交互与 HUD | 试改绑、手柄、未绑定和长键名。窄画面能看清动作、数值和单位。挣扎一次进度过半，放下重抓归零。检查暂停、换身和原版拿放 | [绑定显示](https://docs.unity3d.com/Packages/com.unity.inputsystem@1.11/manual/ActionBindings.html#displaying-bindings)、[挣扎练习](../extensions/Practice/StruggleChecks.cs)与[三端对照](../tests/RatLab.RushTrio/README.md) |
| 任务、地图或练习 | 揭晓前不泄题。双厕投纸后核对任务书和短清单里的两组进度。挑战返厅再开餐厅，核对地点。练习中换语言保进度，换课无旧图 | [任务双端](../tests/RatLab.GoalsPair/README.md)、[地图双端](../tests/RatLab.RoomsPair/README.md)与[练习复核](maintenance.md#隔离实机与真人联机) |
