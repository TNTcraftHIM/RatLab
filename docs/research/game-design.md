# 从游戏机制到平衡证据

核验于 2026-12-27。此处采用经典理论和可复核的开发实践。引用的例子负责说明方法，Rat Lab 的分档与数值由本项目提出。

## 想让玩家做出什么选择

[Hunicke、LeBlanc、Zubek 的 MDA 论文](https://users.cs.northwestern.edu/~hunicke/pubs/MDA.pdf)收录于 [AAAI 2004 工作坊](https://aaaipress.org/Library/Workshops/ws04-04.php)。机制、运行中的互动与玩家的体验需要分别观察。落雷令持有关系解除是一项技术事实。被救者是否跑掉属于对局结果。朋友愿不愿再玩，观众能否叙述反转，又是另一种证据。

[Daniel Cook 的 2007 年设计原子演讲](https://lostgarden.com/2007/11/17/project-horseshoe-2007-slides-smashing-the-game-design-atom/)从学习与反馈入手。我们沿用提问方式，检查玩家能否理解动作和结果。这里的原子操作特指可单独指认的底层行为，例如交换持有者。它和学习过程里的原子处于不同层次。

设计随机变化时，先用 [Valve 的合作游戏关卡设计](https://cdn.fastly.steamstatic.com/apps/valve/2009/GDC2009_ReplayableCooperativeGameDesign_Left4Dead.pdf#page=65)检查可走距离和可见性，再参考 [Behaviour 的追逐路线调整](https://deadbydaylight.com/news/the-nightmare-rework/)比较绕行。Innersloth 在[任务改动记录](https://www.innersloth.com/balance-tweaks-in-among-us-2018-10-29/)讨论了站点数量与重复感。多一个目标点要带来决策差异，单纯延长脚程不一定增加可玩性。

## 先问谁克制谁

[Hernandez 等关于多人游戏自动平衡的研究](https://arxiv.org/abs/2006.04419)先表达预期对阵关系，再检查实际对阵。 [Lin 等关于阵容克制的研究](https://arxiv.org/abs/2408.17180)区分整体实力与对阵关系。这里采用分组看结果的思路。研究中的模拟器、零和设定、样本量与本项目差异很大，不采用其训练算法或阈值。

**建议的最小对照**　用一厨五鼠局，关闭全员职业，技能鼠上限设为 5。固定两先锋、侦察员和飞鼠，轮换一名支援。只启用待测的五职与一种厨师流派。把三名支援与三种厨师流派交叉成九格，比较每格中实际脱险次数、追击中断、首任务时间和双方意愿。轮换人员并保存地图、队伍沟通方式和对手熟练度。某职业只怕某一种流派时，先看对阵，不能直接按整体均分加强。

**不要从三行数据反推六个权重。** 三名支援相互对比最多提供两条独立差异。增加同类对局能改善对这三种对照的估计，却识别不了全部因素。相同总分也可能产生不同的反制。例如，敲锅听声和追猎的当前估值都是 7 分。前者给全图自由鼠 1.8 秒预警，停步或躲藏能避开。后者默认瞄准即锁定，目标可以躲进容器或钻管脱离追踪。

## 单独验证联动

[NIST 的全因子试验](https://www.itl.nist.gov/div898/handbook/pri/section3/pri333.htm)及[建模说明](https://www.itl.nist.gov/div898/handbook/pri/section4/pri43.htm)给出检验交互效应的基础方法。例如，固定侦察员、敲锅厨师和一条路线，交叉“判定时停步或跑动”和“侦察开启或关闭”两项条件。四组都记录是否被标记。无论是否侦察，持续跑动时都会留下位置，及时停步则能避开。再单独比较厨师是否追对路线。未被标记和最终脱险是两个不同结果。

[《第五人格》2026-07-02 更新](https://www.identityvgame.com/en/news/announcement/20260702/35288_1306387.html)对同伴在场时的控制和救援进度分别调整。[Riot 反制设计](https://www.leagueoflegends.com/en-us/news/dev/quick-gameplay-thoughts-may-14/)区分预先布局和当下操作。我们先看对手失去何种选择、多久、能否回应，再考虑调频率或作用条件。限制距离仅在空间本身构成风险或学习门槛时采用，见[设计模型](../ability-model.md)。

落地时看[预算与原始数据](../roles.md)及[对局计划](../playtest.md)。本页中的九格与四条件都没有真人观测结果。
