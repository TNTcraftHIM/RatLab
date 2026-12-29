# 公开的平衡方法能回答什么

**先定比较对象。** 评审角色时分别看单追与全局施压。评估实战收益时，先固定人数、房型、任务和其余阵容，只换一个名额，再交换操作者复测。分开记录入笼、救出、实际扣星和整局胜负。

截至 2026 年 12 月 29 日，查到 Behaviour 公开的击杀率统计、同类效果叠加规则和[玩家匹配分说明](https://support.deadbydaylight.com/hc/en-us/articles/4406580530964-Ranks-Grades-Skill-Rating-and-Skill-Based-Matchmaking)。未查到官方将侦察、控制和位移折算成统一职业强度分的完整算法。以下两个模型由社区独立提出。

## 《黎明杀机》社区的两种算法

[MacheteMan 公开表](https://docs.google.com/spreadsheets/d/1rzPqgSzLLYwVdbwhDzQ7lM2MvaczIdrE4Emfuk3T9ks/edit?usp=sharing)把六项各评 1～5，1 最好。按 `Definitions` 页权重相乘求和得 W。

| 项目 | 单追击倒 | 全图施压 | 技能依赖 | 附加品依赖 | 操作难度 | 判断难度 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 权重 | 1 | 0.8 | 0.1 | 0.1 | 0.2 | 0.2 |
| 护士 | 1 | 1 | 1 | 1 | 5 | 2 |

只用普攻的参照角色 W 为 10.4，全项最佳为 2.4。故 `分数 = 100 × (10.4 − W) / 8`。护士 W 为 3.4，得 **87.5 分**。复算 `Patch 5.0.0` 页 26 名角色均与 J 列一致。单追改善一级加 12.5 分，判断难度降低一级只加 2.5 分。这体现作者偏好，无法据此推算胜率。

[DBD-Toolbox](https://dbdtoolbox.wiki/guides/perk-tier-list-method/)按杀手击杀率或幸存者逃生率算技能分。携带样本数为 n，`分数 = (携带时比率 − 同阵营平均表现) × n / (n + 300)`，差值用百分点。少于 100 次不排，300 次保留一半差值。[NightLight 样本](https://docs.nightlight.gg/stats/community-stats)来自玩家自愿上传。收缩能减小小样本波动的影响，无法排除熟手偏好与配装影响。朋友局先列分子、分母，保留样本不足的判断。

假设相对同阵营基准高 6 个百分点。按该站公式，100 场算 +1.5 个百分点，300 场算 +3 个百分点。300 是该站的收缩参数。朋友局优先比较[同一局面的成对结果](decision-impact.md)，不能把一厨七鼠的一局当成七次独立胜负，也不能用某技能刚好赢过的两局来拟合参数。

## 结算、叠加和比赛各怎么算

| 公开口径 | 适用范围与限制 |
| --- | --- |
| [Behaviour 2024 年 2 月统计](https://store.steampowered.com/news/posts/?appids=381210&enddate=1710774052&feed=steam_community_announcements#:~:text=Deadliest%20Killers) | 剔除掉线局，以死亡人次除以面对该杀手的幸存者人次。总体 58.5%，目标约 60%。鼠数可变，入笼可救，厨师胜率须按局另算。 |
| [《黎明杀机》9.6.0](https://bugreport.deadbydaylight.com/projects/pr-5642738318/releases/3658) | 同类修正按绝对值降序，前四项依次保留 100%、50%、25%、12.5%，第五项起各保留 5%。附加品除外，行动减速与技能检验概率提升只在同阵营内递减。该规则处理重复效果，不能给不同职责统一打折。 |
| [《彩虹六号》胜率差](https://www.ubisoft.com/en-us/game/rainbow-six/siege/news-updates/3jtxNyAmozpWeQ3jp6UxWh/designers-notes-midseason) | 选用时胜率减未选用时胜率，[按炸弹点分别算再汇总](https://www.ubisoft.com/en-us/game/rainbow-six/siege/news-updates/2D4HsYOBEEg0wEW5dim34o/y9s13-designers-notes)。餐厅可按房型分组，抽签出现率受名额影响。 |
| [《第五人格》COA IV 第 11 节](https://www.identityvgame.com/m/coa4/rule/en/index.html) | 求生方逃出三人得 3 分，四人得 5 分。第四人逃出多得 2 分，反映赛事对全员逃出的奖励，无法据此估算餐厅最后一次救援的收益。 |

同样的 60% 击杀率，五局各杀 4、4、4、0、0 人，和各杀 3、3、2、2、2 人，都是 12/20。前者全灭三局，后者一局都没全灭。因此不要把这个目标迁成厨师应赢六成。

若借用胜率差，先问数据里有没有真正可比较的两组。全员职业、全开九职、1 厨 15 鼠时，按[抽签规则](../../src/RatLab.Advanced/Rules/JobDraw.cs)，九个职业每局都出现。没有缺席组就无法从当前记录算出某职业的出场收益。可以另开三名额局，固定另外两名职业与操作者，只换一个同职责名额。结论只适用于该名额和阵容。全员职业、九职全开时，15 鼠局的侦察员、欺诈师和飞鼠固定各 3 名。要比较多一只同职的效果，可另选 10 鼠局，比较同一名额分别分到这三职时的结果。
