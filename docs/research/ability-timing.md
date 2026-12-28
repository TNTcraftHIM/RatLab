# 技能时序调研

2026-12-28 核对。补丁按当时版本解读，未标发布日期的角色页和引擎文档以查阅日为准。下列中英文方便对照原文，各作品的用词并不统一。只借鉴能复核的机制差异，不移植时长、费用或强度结论。

## 「充能」到底在增加什么

| 说法 | 看什么变化 | 官方案例 |
| --- | --- | --- |
| 充能次数（charges） | 还能完整用几次。补回一层与加快回充（recharge）会给出不同的连用机会 | [《守望先锋》2025-10-14](https://overwatch.blizzard.com/en-us/news/patch-notes/live/2025/10/) 把猎空 Flashback 在回溯后立即补闪现次数改为短时加快恢复，目的就是让连续闪现之间出现空隙 |
| 蓄力（charge-up） | 延后释放会怎样改变这一次出手 | [《无畏契约》猎枭](https://playvalorant.com/en-us/agents/sova/) 按住射击增加箭的射程。箭离弦后还要等碰撞才触发效果 |
| 引导（channel） | 动作需要维持多久，哪些行为会使它中止 | [《风暴英雄》阿拉纳克](https://heroes-site-production-eks-prod-euw1-01.heroesofthestorm.blizzard.com/en-us/heroes/alarak/) 的 Deadly Charge 引导越久冲得越远，兼有蓄力。移动指令可无代价取消，受伤也会打断，页面只明确了前者的费用 |
| 资源槽（resource meter） | 剩余量能支撑多久，停用后何时回满 | [《守望先锋》2023-11-14](https://overwatch.blizzard.com/en-us/news/patch-notes/live/2023/11/) 的路霸呼吸器按住消耗、停用回复，另有每次使用的短冷却。冷却转好与槽回满是两个时刻 |

**条件积攒要看谁能改变进度。** 《黎明杀机》的[鬼武者](https://deadbydaylight.com/game/characters/the-oni/)可吸收受伤逃生者留下的血球，蓄满后选择何时开启血怒。[2024-03-05 官方指南](https://deadbydaylight.com/news/beginners-guide-all-things-wicked/)中，Undone 由逃生者检定失败积累层数，下次破坏发电机时一并消耗。前者区分攒满与发动，后者说明多层（tokens）也可能只兑现一次。比较不同人数的对局时，还要看产生了多少合格事件。

## 从起手到能再次行动

[Riot《2XKO》1.1.3（2026-03-10）](https://2xko.riotgames.com/en-us/news/game-updates/2xko-patch-notes-1-1-3-mar-10-2026/)校正了前摇（startup）、有效段（active）与后摇（recovery）的归属，连击的两击之间也可能仍处在有效段。借用这些词时，标明何时开始判定，何时恢复移动、抓取或下一次攻击。远程攻击还需区分发射与命中。

[《英雄联盟》14.5（2024-03-05）](https://www.leagueoflegends.com/en-us/news/game-updates/patch-14-5-notes/)缩短了雷克塞的普攻前摇（windup），同时恢复了强化攻击途中不可取消的规则。前摇长短和能否取消可以分别改。[Riot 的反制说明（2021-05-14）](https://www.leagueoflegends.com/en-us/news/dev/quick-gameplay-thoughts-may-14/)把利用前摇准备防守、打断引导列为两种即时应对。检验预警时，从对手首次察觉算到最后一次还能成功应对，单看起手动画的长度可能高估机会。

## 冷却从哪一刻开始

同一游戏的两次修改方向相反，原因也不同。

- [《守望先锋》2023-09-07](https://overwatch.blizzard.com/en-us/news/patch-notes/live/2023/09/) 将奥丽莎 Fortify 的冷却从结束起算改为发动起算，同时延长标称冷却。开发者希望保留原有覆盖率，消除提前收招就能提早转好的动机。
- [《守望先锋》2023-03-07](https://overwatch.blizzard.com/en-us/news/patch-notes/live/2023/3/) 将路霸链钩从发动起算改为结束起算，同时缩短冷却。原先玩家看到倒计时时已经过去一段，显示的剩余时间容易被误当成完整冷却。

比较时固定其他条件，分别试提前结束和自然结束，记录两次发动之间的间隔、效果结束后的空档、首次显示的剩余秒数。两份补丁都同时改动了时长，不能据此单独估计起算点对胜负的影响。

## 中止、支付与返还

[Epic 的 Gameplay Ability 文档（UE 4.27）](https://dev.epicgames.com/documentation/en-us/unreal-engine/gameplay-ability?application_version=4.27)区分资格检查、激活、提交和结束。调用 `CommitAbility` 可扣除费用（cost）并应用冷却（cooldown）。取消（cancel）请求可以被拒绝。即使允许取消，也需另查已扣资源如何处理。对手打断（interrupt）和目标消失同样要查具体规则。

| 发生了什么 | 明确可查的结算 |
| --- | --- |
| 发动后被阻止 | [《守望先锋》2017-10-10](https://overwatch.blizzard.com/en-us/news/patch-notes/live/2017/10/) 改为发动终极技能时立即耗尽能量，之后被打断仍算已花费 |
| 引导途中被打断 | [《风暴英雄》2018-07-25](https://news.blizzard.com/en-gb/article/21971413/heroes-of-the-storm-patch-notes-july-25-2018) 修复了 Life Binder 此时未进入完整冷却的问题 |
| 发射后目标先死亡 | [《英雄联盟》25.S1.1（2025-01-07）](https://www.leagueoflegends.com/en-us/news/game-updates/patch-25-s1-1-notes/) 让安妮 Q 在此情形也返还全部法力和一半冷却。费用和冷却各有返还比例 |

回到[现行玩法](../design.md)，格斗者没按够次数与萨满对空手厨师落雷都可能无人脱手，只有后者已用掉冷却。复盘时按[能力模型](../ability-model.md)分别核对发动、支付和结果，才能解释下一次机会为何不同。
