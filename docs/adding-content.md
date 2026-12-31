# 加内容要改哪里

这页给改本仓库的人和代理看。每节按动手顺序列出要改的文件、一个可以照抄的范例，以及漏了哪步会被谁发现。在仓库外写插件、画地图，看[扩展入门](modding.md)。

动手前先查房主（项目作者 TNTcraft）的[决定](decisions.md#发布和权限)。新地图、任务、职业和物品排在前三层做好之后，新职业还要房主先认可。

## 怎么看标记

箭头后面写的是漏了这步谁会报错。**没人查**表示下面四样都不会报错，要自己读代码，再进游戏试。漏了会怎样是按源码推断的，没有逐条进游戏试过。

| 名称 | 怎么跑 | 查不到什么 |
| --- | --- | --- |
| 内容检查 | `python -B eng/verify.py --content-only` | 只读文字和源码，不运行规则 |
| 规则测试 | `python -B eng/verify.py`，要 .NET 10 SDK | 不含界面、场景和技能的实际效果 |
| 模拟局 | `./eng/smoke.ps1`，[环境要求](maintenance.md#组合测试) | 不在 `verify.py` 里，要单独跑。没编入 `NativeHud`、`RoleIntro`、`FieldEffects`、`RestaurantMap`，技能条和开场介绍错了它不知道 |
| 成品核对 | [ContractCheck](../tests/RatLab.ContractCheck/Program.cs)，要编好的 DLL 和游戏 | 不看 Rooms 和 MapLoader |

改了 C# 还要跑 `./eng/check-managed.ps1`。它只管能不能编译，漏写一个分支照样通过。

内容检查里的[登记检查](../eng/test_registration.py)专找「一处加了，别处忘了写」。它只看名字和编号在不在该在的地方，看不出写得对不对。点位能不能用、按键对不对、技能有没有效果、掉线和局末收没收干净，它都不知道。

## 每种内容都要做

1. **改了对局消息就更新[协议](protocol.md)。** 全员版本必须完全一致，所以不用写兼容旧版的代码。对局频道名带完整版本号，换版本时自己会变，不用手工改。
2. **新消息先在 [Message](../src/RatLab.Advanced/Network/Message.cs) 里占一个种类。** 收发两端都写在 [Session.cs](../src/RatLab.Advanced/Network/Session.cs)，正文读写的顺序要一致。登记的职业用不着加，直接用 `Send` 和 `Signal`。[成品检查](../tests/RatLab.ContractCheck/Program.cs)会查，要有游戏文件才能跑。
3. 玩法和数值写进[游戏手册](design.md)，改动写进[变更记录](../CHANGELOG.md)。数值写明来源。

## 老鼠职业

范例是塔罗师，提交 `add896b`。同一次提交还有赌徒和环廊餐厅，别整份照抄。只想看一个职业牵动哪些文件，看 `f856b01`（在 `origin/feat/roles-orderup-sapper-v52`，没有合并，职业本身也没定）。

1. [Roster.cs](../src/RatLab.Advanced/Rules/Roster.cs)：`Job` 末尾加一个编号，不改旧编号。→ 规则测试、内容检查
2. [JobDraw.cs](../src/RatLab.Advanced/Rules/JobDraw.cs)：放进 `Vanguard`、`Rangers`、`Support` 之一，可重复的加进 `CanRepeat`。→ 规则测试、内容检查。没有队友就用不了的，加进 `FitsRatCount`，**没人查**。
3. [Session.cs](../src/RatLab.Advanced/Network/Session.cs)：`ValidRoles` 放行新编号。漏了客机会丢掉这个职业的每一帧。→ 规则测试
4. [Jobs.cs](../src/RatLab.Advanced/Jobs.cs)：`TryUse` 里调用技能，要瞄准的另改 `aimed` 和 [LocalView.cs](../src/RatLab.Advanced/LocalView.cs)。`End` 里收尾。百变鼠换走这个技能时也要收尾的，写进 `Rotate`。**没人查**。
5. [LocalView.cs](../src/RatLab.Advanced/LocalView.cs)：客机上留下的画面和状态，加进 `Phase.Off` 那串 `cleanup.Run`。**没人查**。
6. [Cooldowns.cs](../src/RatLab.Advanced/Rules/Cooldowns.cs)：`Duration` 写冷却。[SkillRules.cs](../src/RatLab.Advanced/Rules/SkillRules.cs)：笼里能用的加进 `CanUseInCage`。→ 规则测试，前提是第 12 步的图鉴写对了
7. 有新特效或提示音时，在 [Frame.cs](../src/RatLab.Advanced/Rules/Frame.cs) 加 `EffectKind`（→ 规则测试），在 `Session.cs` 的 `ValidCast` 放行（→ 内容检查），再在 [FieldEffects.cs](../src/RatLab.Advanced/FieldEffects.cs) 的 `Play`、`Clear` 里播放和收回，**没人查**。
8. [NativeHud.cs](../src/RatLab.Advanced/NativeHud.cs)：技能条颜色、按键旁的动作、`Blocked` 里不能用的原因、状态文字，共四处。→ 整个文件都没提到新职业时，内容检查会报错。只漏其中一两处，**没人查**，漏了动作或状态文字，那里就是空白。
9. [RoleIntro.cs](../src/RatLab.Advanced/RoleIntro.cs)：开场介绍显示哪个键，默认是嘲讽键。[role_cards.py](../guide/role_cards.py) 里有另一份，要一起改。**没人查**。
10. [SkillOptions.cs](../src/RatLab.Advanced/Settings/SkillOptions.cs)：写 `_rats[Job.X]`，没有可调项也要写空数组，否则房主点开这一页会报错。→ 只有模拟局。可调项见[技能数值](#技能数值)。
11. 文字写进 [roles.tsv](../src/RatLab.Advanced/Text/roles.tsv)、[intro.tsv](../src/RatLab.Advanced/Text/intro.tsv)（含 `.tip`）、[settings.tsv](../src/RatLab.Advanced/Text/settings.tsv) 和 [hud.tsv](../src/RatLab.Advanced/Text/hud.tsv)。→ 前三份有内容检查
12. 图鉴写进 [abilities.json](../guide/data/abilities.json) 和 [ideas.json](../guide/data/ideas.json)。→ 内容检查、规则测试
13. 需要一名真人厨师才成立的，加进 [Plugin.cs](../src/RatLab.Advanced/Plugin.cs) 的 `AllowsRat`。**没人查**。
14. 练习课加在 [PracticeCatalog.cs](../extensions/Practice/PracticeCatalog.cs)。不加也**没人查**。

F8 里的职业开关会按 `JobDraw` 自动出现，不用加。

**和范例比。** 按名字搜，`add896b` 里 `src/` 有 20 个文件提到塔罗师，现在有 32 个。多出的 12 个是后来加的笼内使用、抽牌概率、首次死亡抽牌和各张牌的效果。图鉴、手册和练习课都不在那次提交里，别因此漏掉第 12、14 步。塔罗师用默认键，所以它的提交里也看不到第 9 步。

## 厨师流派

范例是赌徒，提交 `add896b`。

1. [Roster.cs](../src/RatLab.Advanced/Rules/Roster.cs) 的 `ChefStyle` 末尾加编号，[JobDraw.cs](../src/RatLab.Advanced/Rules/JobDraw.cs) 的 `Styles` 加一行，有人数要求的改 `ChefPool`。→ 规则测试、内容检查
2. 两处编号上限都改成新的最后一个。[ChefOffer.cs](../src/RatLab.Advanced/Rules/ChefOffer.cs) 的 `Read`，漏了选流派的页面不出来。[Session.cs](../src/RatLab.Advanced/Network/Session.cs) 的 `ValidRoles`，漏了客机会丢掉这名厨师的每一帧。→ 内容检查
3. [ChefSkills.cs](../src/RatLab.Advanced/ChefSkills.cs)：`Begin` 里发动，要瞄准的加进 `RequiresAim`，`Tick`、`End` 里推进和收尾，`Write` 里发给客机。**没人查**。
4. 单独的冷却写进 [ChefCooldown.cs](../src/RatLab.Advanced/Rules/ChefCooldown.cs) 的 `DurationFor`。→ 规则测试，前提是图鉴写对了
5. [NativeHud.cs](../src/RatLab.Advanced/NativeHud.cs) 的动作和状态文字，查法同老鼠职业第 8 步。[LocalView.cs](../src/RatLab.Advanced/LocalView.cs) 里现在能不能发动，[RoleIntro.cs](../src/RatLab.Advanced/RoleIntro.cs) 的按键（默认只有冲刺键），**没人查**。
6. [Plugin.cs](../src/RatLab.Advanced/Plugin.cs) 的 `Allows`：需要一名真人厨师才成立的加进去。**没人查**。
7. [SkillOptions.cs](../src/RatLab.Advanced/Settings/SkillOptions.cs)：写 `_chefs[ChefStyle.X]`（→ 只有模拟局），再在 `Chef` 里显示说明（**没人查**）。
8. 文字写进 `roles.tsv`、`intro.tsv`、`settings.tsv` 的 `chef.x`，还有 [choice.tsv](../src/RatLab.Advanced/Text/choice.tsv) 的 `style.x`，也就是开局选流派时的那句说明。→ 内容检查。`choice.tsv` 从 `432f104` 起才查，更早分出去的分支合进来前先补。
9. 图鉴和练习课同老鼠职业的第 12、14 步。

## 物品

**最稳的做法是借一个游戏已经登记过的联网物件，外观在每台电脑上各自做。** 范例是决斗后补的子弹，[DuelSupply.cs](../src/RatLab.Advanced/DuelSupply.cs)，提交 `5bde93d`。

1. 先看需不需要联网物件。只要画面和一个由房主判断的位置，就不用。鼠夹的放置预览 [TrapModel.cs](../src/RatLab.Advanced/TrapModel.cs) 只在本机复制原版网格和材质，不带碰撞和交互。
2. 要能捡、能拿，就从[联网表](../guide/data/network.json)的 66 个登记项和[可拿物品](../guide/data/items.json)里挑。
3. 只由房主 `Instantiate`，再 `Spawn(destroyWithScene: true)`。找不到预制体或没有空位就不生成，已经生成一半的要收回，照 [ToiletSupply.cs](../src/RatLab.Advanced/ToiletSupply.cs) 的 `Rollback`。
4. 客机要认出「这件是我们的」，由房主把 `NetworkObjectId` 发过去，照三只碗的 [BowlProps.Scene.cs](../src/RatLab.Advanced/BowlProps.Scene.cs) 里的 `Sync`，提交 `ef9073e`。别按名字找，餐厅里有同名的原物。
5. 外观只改本机副本，不改原版共用的网格和材质。
6. 谁生成谁收回。技能中断、有人掉线、对局结束三种情况都要收。**没人查**。

模拟局和成品核对只写了现有几件物品的检查。新物品没有自己的测试，就全都**没人查**。

**为什么不登记全新的联网物件。** 游戏联机用的 Netcode for GameObjects 默认要求双方的预制体登记表完全一样（`ForceSamePrefabs`），不一样就在连接时拒绝。房主多登记一件，没装模组的朋友可能连大厅都进不来，而[现在的约定](decisions.md#联机和规则)是有人没装就按原版玩。

**这个游戏有没有保留这项检查，还没有验证。** 有游戏的人一个人就能查。把下面这行放进[扩展入门样例](modding.md#2-响应对局加一页设置)的 `OnStarted`，自己当房主开一局，再看 `BepInEx/LogOutput.log`。

~~~csharp
Logger.LogInfo("ForceSamePrefabs = " + Unity.Netcode.NetworkManager.Singleton.NetworkConfig.ForceSamePrefabs);
~~~

是 `True`，就别登记新物件。是 `False` 也不能直接放行。没装模组的电脑仍然不认识这件东西，会怎样要再用两台电脑试。

## 模型、贴图和声音

**现在放不进自己的文件。** 能用的只有原版素材和代码画出来的图。

| 想要 | 照着写 |
| --- | --- |
| 模型 | [TrapModel.cs](../src/RatLab.Advanced/TrapModel.cs)，提交 `b136566`，复制原版网格和材质 |
| 贴图 | [RoomsGeometry.cs](../extensions/RatLab.Rooms/RoomsGeometry.cs)，用代码填一张 `Texture2D` |
| 声音 | [WarpFx.cs](../src/RatLab.Advanced/WarpFx.cs)，用 `PathToEventReference` 播放原版声音 |

1. 在[原版素材清单](research/stock-coverage.md)里找能用的。增强原版地图只能用原版素材，这是[房主定的](decisions.md)。
2. 在每台电脑上各自生成，不带 `NetworkObject`。
3. 自己新建的网格、材质和贴图，用完要销毁。**没人查**。

## 餐厅任务

范例是回头点灯，提交 `0f0ce82`。那次改的 12 个 `src/` 文件，和今天提到它的 12 个完全相同，可以放心照着找。同一次提交还有配货间和一对后来删掉的职业。

1. 新建任务自己的文件，照 [Relight.cs](../src/RatLab.Advanced/Relight.cs)，写清能不能开、进度、最近的目标和收尾。
2. [ServiceTask.cs](../src/RatLab.Advanced/ServiceTask.cs)
   - `GoalPool` 加一位并进 `All`，任务编号接着 1008 往后，`Cards` 按编号顺序加。→ 内容检查查 `All`
   - `Offer` 加一行。→ 内容检查
   - `IsCustom`、`Status`、`FindNearest`。→ 内容检查。漏了 `IsCustom`，这项任务永远抽不到。
   - 用 `TryPrepare` 准备物件的，`GetAllGoals`、`DrawCore`、`Receive`、`Reset` 四处都要收回。→ 内容检查
   - 任务已经在名单里时，`DrawCore` 开头也要 `TryPrepare`。**没人查**。
3. [ServiceGoals.cs](../src/RatLab.Advanced/ServiceGoals.cs) 的 `Tick` 判断完成，漏了永远做不完。→ 内容检查
4. 进度要让客机看到时改 [TaskProgress.cs](../src/RatLab.Advanced/Rules/TaskProgress.cs) 和 `ServiceTask.Tick`。→ 规则测试。四个字节已经分完，先看[整理提案](#整理提案)的第 3 条。各台电脑能自己算出进度的，不用发，照 [ServiceHeist.cs](../src/RatLab.Advanced/ServiceHeist.cs)。
5. 任务锁定时要拦下的交互加进 [GoalLock.cs](../src/RatLab.Advanced/GoalLock.cs) 的 `Paused`。**没人查**。
6. 要提醒厨师时改 [ServiceAlerts.cs](../src/RatLab.Advanced/ServiceAlerts.cs) 和 [service-alerts.tsv](../src/RatLab.Advanced/Text/service-alerts.tsv)。
7. [TaskBook.cs](../src/RatLab.Advanced/TaskBook.cs)：`Messages`、`Place`、`Caption`。→ 内容检查。漏了 `Caption` 会显示成旧的厨房门任务的文字。`Describe` 里完成后的状态，**没人查**。
8. [HostOptions.cs](../src/RatLab.Advanced/Settings/HostOptions.cs)：开关、`AllowedGoals`、`GoalChoices`。→ 内容检查。`GoalSummary` 的计数，**没人查**。
9. 文字写进 [tasks.tsv](../src/RatLab.Advanced/Text/tasks.tsv) 和 `settings.tsv` 的 `pool.x`、`pool.x-note`、`map.goals`，图鉴写进 `ideas.json`。→ 内容检查
10. 在十五张整厅图和单间扩建里各走一遍，看目标够不够得着。**没人查**。

## 整张餐厅布局

范例是失重厅，提交 `24dc138`。同一次提交还有开放厨房。每张图有三个号：`Room` 是配置里存的，房型是联机时发的，布局是代码里用的，对照表在[十五张图](../extensions/RatLab.Rooms/README.md#十五张餐厅重排图)。

1. 新建 `Native*.cs`，照 [NativeGravityAnomaly.cs](../extensions/RatLab.Rooms/NativeGravityAnomaly.cs) 写布局号和 `Select`、`Build`、`Draw`、`Reset`。
2. [NativeShortcutRoute.cs](../extensions/RatLab.Rooms/NativeShortcutRoute.cs)：`ManualMaps` 加一行，菜单会自动出现。→ 内容检查、规则测试。`LastRoom` 改成最大的 `Room`，漏了的话，新图的号会被压回旧的上限，开出来是另一张图。→ 内容检查
3. [NativeReorder.cs](../extensions/RatLab.Rooms/NativeReorder.cs)：加 `With*`，再改 `Supports`、`Begin`、`Build`。只加布景、不挪原物的，还要改 `Commit`。**没人查**，漏了图开不出来，自己开一次就能发现。`Draw` 和 `Reset` 漏了不容易看出来，前者是 Tab 图不对，后者是改动留到下一局。→ 内容检查
4. [rooms.tsv](../extensions/RatLab.Rooms/Text/rooms.tsv)：图名、`-note` 和 `rooms.variants` 里的编号说明，中英文都写。→ 内容检查
5. **[RestaurantMap.cs](../src/RatLab.Advanced/RestaurantMap.cs)，在 Advanced 里，最容易忘。** 按[点位复核](slot-review.md#点位与实测)逐个走任务点和法阵点，被挡住或悬空的，加进 `BackRoomsSwapped`、`LongTableMoved`、`IslandMoved`、`EastRamp`。四种都不合适，就改 [Seating.cs](../src/RatLab.Advanced/Rules/Seating.cs) 并补规则测试。都没问题，就把布局号写进那里的「没有加点位限制的布局」一行。两边都没写，→ 内容检查。写得对不对，**没人查**。
6. 练习版改 [ReorderLab.cs](../extensions/Practice/ReorderLab.cs)、`PracticeCatalog.cs` 和 [catalog.tsv](../extensions/Practice/Text/catalog.tsv)。→ 内容检查，那里写死了张数和名字，要一起改
7. 更新测试里的对照表：[Rooms 测试](../extensions/RatLab.Rooms/tests/Program.cs)的 `CheckShortcuts`，和联机探针 [Reorder.cs](../tests/RatLab.RoomsPair/Reorder.cs)。后一份是手抄的，要两台客户端才跑，忘了改**没人查**。
8. 编号说明更新在 [Rooms 说明](../extensions/RatLab.Rooms/README.md)、[公共 API](api.md) 和[协议](protocol.md#消息与编号)。

**和范例比。** `24dc138` 改了 7 个文件，全在 `extensions/RatLab.Rooms`。现在 `RoomsPlugin.cs` 不用改了，编号也从四五处并成 `ManualMaps` 一行。那次漏了第 5 步。开放厨房挡住的酒瓶点当天在 `db8ca19` 补上，失重厅压住的两个法阵点到 `5659488` 才补。这个文件只写布局号，按图名搜不到它。内容检查现在会拦下这种漏改。

## 小地图

**自己画一张不用改代码**，步骤在[画一张地图](modding.md#4-做一张地图)。下面只说把图收进安装包。范例是双闸回廊和折返廊，提交 `7625fcc`。

**第四张不能直接往后加。** 存档里的 `Drawing = 4` 已经是「房主自带图」。先把 [RoomCatalog.cs](../extensions/RatLab.Rooms/RoomCatalog.cs) 改成内置图可以跳过 4，再加。硬加会被规则测试拦下。

1. 图放进 [Layouts](../extensions/RatLab.Rooms/Layouts)，在 [RatLab.Rooms.csproj](../extensions/RatLab.Rooms/RatLab.Rooms.csproj) 里嵌进 DLL。**没人查**，Rooms 测试用的是自己的项目文件。漏了的话，选这张图会读不到。
2. `RoomCatalog.cs` 的 `Count`、`Names`，[RoomsPlugin.cs](../extensions/RatLab.Rooms/RoomsPlugin.cs) 的 `Drawings`，`rooms.tsv` 的图名和 `rooms.drawings`。→ 规则测试、内容检查
3. 测试加在 Rooms 测试的 `CheckCatalog`、[RoomPlanChecks.csproj](../extensions/RatLab.Rooms/tests/RoomPlanChecks.csproj) 和 [verify.py](../eng/verify.py) 的 `builtin`。
4. [地图编辑器](../extensions/RatLab.Rooms/Editor/room-editor.html)的样例、Tiled 文件和练习房各加一份。

## 房规开关

范例是快速下药，提交 `b96cf03`，客机需要知道。只由房主判断的，照毒饵警报，提交 `2da0520`。

1. [HostOptions.cs](../src/RatLab.Advanced/Settings/HostOptions.cs)：加 `Option`、一个带 `Requested` 的属性，并在页面里画出来。键名[公开后不能改](compatibility.md#想改的时候怎么做)。文字写进 [settings.tsv](../src/RatLab.Advanced/Text/settings.tsv) 的 `host.x`、`map.x`。→ 内容检查，绑了没画会报错
2. [Plugin.cs](../src/RatLab.Advanced/Plugin.cs) 的 `StartMatch` 把它读出来，漏了开关能点，进局没效果。→ 内容检查
3. 房主端存了值的，在 `Plugin.cs` 的 `Exit` 清掉。**没人查**，漏了可能带进下一局。
4. 客机要知道时，[Frame.cs](../src/RatLab.Advanced/Rules/Frame.cs) 的 `TaskFeatures` 加一位，只剩 64 和 128。同时加进 `All`，漏了的话，开着它的那一局整局按原版玩，也没有提示，→ 内容检查。只在职业局有效的，再加进 [Session.cs](../src/RatLab.Advanced/Network/Session.cs) 的 `RoleOnly`，**没人查**。
5. [安装说明](install.md)、[英文说明](install.en.md)和[对局计划](playtest.md)里的配置项总数一起改。**没人查**。

## 技能数值

范例是枪手召回冷却 `GunRecallCd`，提交 `b76e7ed`。那是一次大版本提交，只搜这个名字看。

1. [Tuning.cs](../src/RatLab.Advanced/Rules/Tuning.cs)：末尾加一个字节，写默认值、`SkillRanges` 的范围和 `Valid`。→ 规则测试查字段顺序和总长。`Valid` 要给 [TuningSessionTests.cs](../tests/RatLab.Tests/Transport/TuningSessionTests.cs) 加一行才查得到。
2. [SkillOptions.cs](../src/RatLab.Advanced/Settings/SkillOptions.cs)：在对应职业那页 `Bind`，文字写进 `settings.tsv` 的 `skill.x`。→ 内容检查
3. 技能里改读 `Tuning.Current.X`，漏了滑块能拖，效果不变。→ 内容检查，只看有没有人读。要查是哪个技能读的，在[成品核对](../tests/RatLab.ContractCheck/Program.cs)的 `added` 表里加一行，要有 DLL 和游戏才能跑。
4. 更新[协议里的参数表](protocol.md#身份与技能参数)。频道号见[每种内容都要做](#每种内容都要做)第 1 条。

## 现在做不到的

| 想做的 | 卡在哪 | 先要什么 |
| --- | --- | --- |
| 自己的模型、贴图、声音 | 没有读取外部素材的代码。这个游戏能不能加载外部素材包和声音库，没验证过 | 房主定素材能用在哪，[目前](decisions.md)只有自制地图可以。再写一个只在本机显示的加载器，并[登记来源和许可](distribution.md) |
| 外部插件注册职业 | 职业是 Advanced 里的枚举，分支散在上面十几处 | 先做下面整理提案的第 2 条，再由房主定对外接口和联机编号怎么分 |
| 外部插件注册整张餐厅 | 布局是 Rooms 里的代码，没有文件格式 | 先做下面整理提案的第 1 条，再定布局接口、同步和同版核对 |

`IRestaurantLayout` 和 `IRestaurantRules` 是内部接口，只供自家模块互相通信，外部插件用不到。给外部作者的替代办法见[扩展入门](modding.md#5-现在还做不到的)。

## 整理提案

做完这三件，以后加内容要改的地方会少很多。它们各自独立，不做也能照上面的步骤加内容。

1. **一张图只写一处。** 已在 `feat/rooms-single-source-postv1` 写好，首发后合并。[NativeReorder.cs](../extensions/RatLab.Rooms/NativeReorder.cs) 的几串分支改成查表，每张图在自己的 `Native*.cs` 里写明搬了什么、挡住哪些点。[RestaurantMap.cs](../src/RatLab.Advanced/RestaurantMap.cs) 读这份说明，不再写布局号。[RoomsPlugin.cs](../extensions/RatLab.Rooms/RoomsPlugin.cs)、[IRestaurantLayout.cs](../src/RatLab.API/IRestaurantLayout.cs) 和探针 [Reorder.cs](../tests/RatLab.RoomsPair/Reorder.cs) 跟着改。`CloneVisualOnly` 在 [NativeColossalBanquet.cs](../extensions/RatLab.Rooms/NativeColossalBanquet.cs)、[NativeGravityAnomaly.cs](../extensions/RatLab.Rooms/NativeGravityAnomaly.cs)、[NativeFloodedBistro.cs](../extensions/RatLab.Rooms/NativeFloodedBistro.cs) 里各有一份，并成一份。
2. **职业的基本信息收进一张表。** 编号、分组、能否重复、最少几只鼠、冷却写在一起，供 [JobDraw.cs](../src/RatLab.Advanced/Rules/JobDraw.cs)、[Cooldowns.cs](../src/RatLab.Advanced/Rules/Cooldowns.cs)、[ChefCooldown.cs](../src/RatLab.Advanced/Rules/ChefCooldown.cs)、[ChefOffer.cs](../src/RatLab.Advanced/Rules/ChefOffer.cs)、[Session.cs](../src/RatLab.Advanced/Network/Session.cs)、[Plugin.cs](../src/RatLab.Advanced/Plugin.cs) 和 [SkillOptions.cs](../src/RatLab.Advanced/Settings/SkillOptions.cs) 读取。
3. **把正式局抽不到的旧试验移出 Advanced。** 有 [SafeSum.cs](../src/RatLab.Advanced/SafeSum.cs)、[WireShuffle.cs](../src/RatLab.Advanced/WireShuffle.cs)、[ServicePour.cs](../src/RatLab.Advanced/ServicePour.cs)、[ServiceSinks.cs](../src/RatLab.Advanced/ServiceSinks.cs)、[MeteredPour.cs](../src/RatLab.Advanced/Rules/MeteredPour.cs)、[FaucetHold.cs](../src/RatLab.Advanced/Rules/FaucetHold.cs) 六个文件，以及 `ServiceTask`、`ServiceGoals`、`TaskBook`、`GoalLock`、`LocalView`、`Restaurant.Hints` 里对应的分支。移走后，任务进度能空出两个字节。模拟局有不少场景在用它们，要一起搬。
