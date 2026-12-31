# RatLabTheory · 本作机制依据

## 0.2 版复核

本次按 Rat Game Build 27255890 和 Rat Lab v40 核对。下面的 v25 r9 表用于复原历史试验。当前房规以[玩法手册](../docs/design.md)为准，实测和假设分开标记。

| 章 | 可复算的例子 | 条件与边界 |
| --- | --- | --- |
| 13 | [在两扇门前抢先到位](../docs/research/room-sharing.md#绕远和抢先到门口) | 编辑器选 175 和 760，起点设为鼠窝。按格心和速度折算，未模拟玩家拦截 |
| 15 | [原版满条、开笼和持续空腹](labs/cage-review.html) | [送笼倍率](../docs/design.md#笼内饥饿加速)按同一人的真实送笼次数计，追猎只加快笼外活鼠的自然消耗。示例假定没有补给、复活和提前结束 |
| 16 | [职业同场](labs/draw/README.md)及[任务抽签](labs/tasks/README.md) | 只问抽到谁、揭晓什么。还需另看有没有机会用、谁先到和能否打断 |

## 0.1 版研究底本

底本为 Rat Lab `90cd5f7`，联机包 v25 r9（构建 `9432d05`），游戏 Build 27255890。r9 已有练习 B 的六鼠分身，随后加入固定镜面交错（`d9d2cd9`）。表内省略了 C# 路径前缀 `src/RatLab.Advanced/`。技能初值见 `Rules/Tuning.cs` 的 `Defaults`，报警等待另见 `Sentry.cs` 的 `DefaultWatchTenths`，实局取房主配置。同机记录按版本查 `docs/history/verification-to-v53.md`。

| 需要复核的机制 | 工程路径与关键符号 | 证据与局限 |
| --- | --- | --- |
| 末星先扣鼠胜，全灭或关门后全体活鼠在笼连续 2 秒厨胜 | `guide/data/goals.json` 的 `GameManager.CheckWinConditions`、`GameResult.RatsCaught` | 原版规则，手里的鼠算笼外，同帧先后另核 |
| 厨房同两扇门留缝 8 秒，中断换门重计 | `ServiceGoals.cs` 的 `ReadDoors`、`Rules/TaskProgress.cs` 的 `DoorSeconds` | v25 双端验过换门，绕行与送笼秒数属推演 |
| 常规抽初始星数加一项，最多同时揭晓两项，末星仍有两路 | `guide/data/goals.json` 的 `GameManager.GetCurrentGoals`、`ServiceTask.cs` 的 `Draw`、`Revealed` | 原版与扩展餐厅规则，不套用短局挑战 |
| 任务锁定默认关，开启初值 30 秒，整批扣星后锁一次，末星免锁 | `Settings/HostOptions.cs` 的 `DefaultGoalLockSeconds`、`Rules/GoalLockRules.cs` 的 `Settled` | v25 双端专项用 3 秒 |
| 单厨对 3、7、15 鼠分别推荐 4、5、5 星，开锁 2、5、5 秒 | `guide/data/goals.json` 的 `RecommendedGameRules`、`CageDoorInteractable.ToggleCageServerRpc` | 原版按含厨师总人数推荐，门开 5 秒可被送笼提前截断 |
| 总人数 1～5 人推荐满腹耗时 280 秒，6 人起 240 秒，连续空腹 30 秒死亡 | `guide/data/goals.json` 的 `RatController.Update`、`docs/research/hunter-pressure.md` 的 `StarveTime` | 原版笼内同样消耗，测试模式例外 |
| 九职全开、三名额发满时各组取一名，全员发齐后仅侦察员、欺诈师、飞鼠可重复 | `Rules/JobDraw.cs` 的 `Rats`、`CanRepeat` | 三鼠全员的 84 种阵容有 20 种无固定支援，属组合推算 |
| 开局鼠数 1～7、8～11、12 起，敲锅、稻草人、追猎及报点基础冷却 30、26、22 秒 | `Rules/ChefCooldown.cs` 的 `Duration`、`ChefSkills.cs` 与 `Shepherd.cs` 的 `Start` | 含普通鼠，减员不换档 |
| 开局鼠数 6、8、12 起，抱鼠加速度分别加 15%、25%、35% | `Rules/ChefCooldown.cs` 的 `CarryPercent`、`ChefMovement.cs` 的 `Before` | 只在抱鼠时生效，不能直接换算节省秒数 |
| 追猎从发动计 20 秒，空手顺迹加 25%，每只在笼再加 5 个百分点，最多三档 | `Hunt.cs` 的 `Begin`、`Draw`、`Rules/HuntRules.cs` 的 `Speed`、`TrackSeconds` | 脚印回看 4～5.5 秒，抱鼠不叠循迹加速 |
| 追猎期每只笼鼠使笼外自然饱食消耗和实际冲刺支出加 15%，最高 45% | `Hunt.cs` 的 `Count`、`Tick`、`SpendSprint`，`Rules/HuntRules.cs` 的 `Pressure` | v24 三端验过一只，四降三仍满档由规则推出 |
| 清醒被抱鼠每两次有效按键拉扯一次，两次拉扯至少隔 0.2 秒 | `Jobs.cs` 的 `TugFree`、`Rules/Struggle.cs` 的 `RecordPress`、`Rules/RushPull.cs` 的 `Interval` | v25 三端普通鼠按 11 次仍被抱，成功换位优先 |
| 格斗家就绪且厨师无免疫时同次抓持按满 10 次挣脱，与主动爆发共用 45 秒冷却 | `Jobs.cs` 的 `StruggleFor`、`Escape`，`Rules/Cooldowns.cs` 的 `TryUse` | v25 r9 三端验过重抓清零，真人按满率待测 |
| 格斗家挣脱后冲刺免耗 4 秒，厨师禁抓 1.25 秒、免疫再次挣脱 10 秒 | `Rules/Balance.cs` 的 `GrabLockSeconds`、`EscapeImmunitySeconds`，`Movement.cs` 的 `After` | 三段同时起算，免疫期仍能普通拉扯 |
| 萨满瞬间震落一次，空手也消耗 90 秒冷却 | `Powers.cs` 的 `TryThunder`、`DropHeld`，`Rules/Cooldowns.cs` 的 `Duration` | 落雷本身不禁抓，松手后能否脱险另计 |
| 魔术师成功换位付 15 个百分点饱食、冷却 20 秒，有替代人选才避开上次目标 | `Swap.cs` 的 `Candidate`、`Try`、`Exchange`，`Rules/SwapRules.cs` 的 `Draw` | 被套者排除，换到傀儡师先解除伪装，交换抓持不保证多一只自由鼠 |
| 傀儡师饱食须高于 5%，起手扣 5 个百分点，维持每秒另扣 1 个百分点 | `Puppet.cs` 的 `CanPay`、`TryStart`、`Tick`、`TryCatch` | v25 三端验过抓走被模仿者，未测队友接受度 |
| 通灵师储备 16 秒，剩余至少 4 秒才能发动，每次至少扣 3 秒，本体仍计关押 | `Rules/Reservoir.cs` 的 `Spirit`、`Projection.cs` 的 `Destination`、`Inhabit`、`End` | 先查能否归位再选尸体，超时杀死本体而保留幽灵 |
| 侦察储备 4 秒，每次至少扣 1.5 秒，收起等 12 秒后每 6 秒回 1 秒 | `Rules/Reservoir.cs` 的 `Scout`、`Wait`、`End`，`ScoutVision.cs` 的 `Show` | 余量够可立即再开，看见轮廓未必促成改道 |
| 欺诈师联机仅一个镜像，持续 2.2 秒，冲刺加成持续 2 秒，冷却 30 秒 | `FieldEffects.cs` 的 `TryDecoy`、`Rules/MirrorMotion.cs` 的 `Reflect`、`Rules/Cooldowns.cs` 的 `BoostUntil` | v25 镜像换身与六鼠分身仅供练习 |
| 守望者稻草人持续 10 秒，同一自由鼠在稻草人前方 10 米内连续可见 0.6 秒才报警，每次放置只报一次，空手折返读条 0.8 秒 | `Sentry.cs` 的 `Visible`、`Tick`，`Recall.cs` 的 `Begin`、`Windup` | 拿物或抱鼠会失去假人，报警不保证抓获 |
| 隐行者渐隐 1.2 秒、渐显 1.8 秒，完全显形才可抓，随后冷却 8 秒 | `Rules/CloakRules.cs` 的 `AtTime`、`Tick`，`CloakGuard.cs` 的 `Allowed` | v24 双端验过铃声事件，听觉辨向待真人验证 |
| 回声者首声预警 1.8 秒，命中后 6 秒内可追加，发出即加 5 秒冷却，预警 0.4 秒后定身 0.6 秒 | `Rules/Listen.cs` 的 `Audible`、`FollowUntil`，`Listening.cs` 的 `Begin`、`Resolve`、`ChefSkills.cs` 的 `Begin` | 首声只查起手时受预警、结算时仍可探测且水平速度超过 0.5 米/秒的鼠，追加查仍可探测的原目标，定身仍可交互 |

## 怎样使用记录

这里的路径以 Rat Lab 仓库为根，单独拿到白皮书时可用上表理解算例。记录只锚定这一版。普通双 F、魔术师优先、侦察回充、守望折返与镜像交错来自这份版本快照。题设中的路线用时、守路先验和到洞报点均为教学设定。

- 版本 0.1 的估分反例取自 docs/history/role-estimates/votes.csv。只重算旧方法的敏感性，没有重新打分。
- 第 12 章的练习 B 取自 docs/history/verification-to-v53.md 中的镜像交错验证，单人脚本测到了几何变化，未测真人识别。
- 第 21 章的四格取自 docs/research/cage-example.csv，10 对均为教学假设。正式配对表 docs/balance-trials.csv 仍为空表。
- 资料索引解释其他学科的证据能否迁移。本作的具体房规、数字与源码以对应提交为准。新版本需核对变化再复用结论。
