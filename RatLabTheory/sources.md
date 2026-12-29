# RatLabTheory 原始资料索引

按用途分组，首列对应正文的章号。41 个链接指向 40 份资料，英国多准则分析手册有两处页码。点标题可查原文或出版方的题录。期刊论文按卷期年份列出。页码按 PDF 阅读器计，另注明的期刊页码除外。

## 设计目标与职业估分

| 章 | 作者、机构与出处 | 可核对的判断 | 适用边界 |
| --- | --- | --- | --- |
| 02 | Hunicke、LeBlanc、Zubek（2004），[MDA: A Formal Approach to Game Design and Game Research](https://users.cs.northwestern.edu/~hunicke/pubs/MDA.pdf#page=2) | 第 2 页区分规则、互动过程与玩家体验。 | 三者的联系需要观察。体验的优先顺序由本项目决定。 |
| 02 | 英国社区与地方政府部（2009），[Multi-criteria analysis: a manual](https://assets.publishing.service.gov.uk/media/5a790545e5274a2acd18b975/1132618.pdf#page=42) | §5.5.2.1 说明支配关系。甲各项均不差且至少一项更好时，可以优先选甲。 | 某项体验还没问过，不能当作两边相同。 |
| 03 | Fluffatron 于 2022 年在《黎明杀机》社区分享的 [The MacheteMan Scale 配套表](https://docs.google.com/spreadsheets/d/1rzPqgSzLLYwVdbwhDzQ7lM2MvaczIdrE4Emfuk3T9ks/edit?usp=sharing) | 查 `Definitions` 的六项权重，再对 `Patch 5.0.0` 的杀手得分。 | 本次仅核对分享帖与既有复算记录，未直接读到表格。鼠职沿用了权重，改写了各项含义。 |
| 03 | OECD、欧盟委员会联合研究中心（2008），[Handbook on Constructing Composite Indicators: Methodology and User Guide](https://www.oecd.org/content/dam/oecd/en/publications/reports/2008/08/handbook-on-constructing-composite-indicators-methodology-and-user-guide_g1gh9301/9789264043466-en.pdf#page=34) | §1.6，PDF 第 34–35 页。线性加权允许一项收益按固定比率抵消另一项损失。 | 模型允许抵消，玩家未必接受这种交换。 |
| 03 | 英国社区与地方政府部（2009），[Multi-criteria analysis: a manual](https://assets.publishing.service.gov.uk/media/5a790545e5274a2acd18b975/1132618.pdf#page=70) | §6.2.14 示范换一组偏好再看排名是否改变。 | 名次翻转能说明权重的重要性，无法判定哪组权重正确。 |

## 运动分析、操作与学习

| 章 | 作者、机构与出处 | 可核对的判断 | 适用边界 |
| --- | --- | --- | --- |
| 05 | Tom M. Tango（2006），[Crucial Situations](https://tht.fangraphs.com/crucial-situations/) | 棒球的杠杆指数描述出手前各种结果可能改变多少胜算。 | 局面关键，仍要另查这一棒打得怎样。餐厅没有相应的胜率数据。 |
| 05 | Fernandez、Bornn（2018），[Wide Open Spaces: A statistical technique for measuring space creation in professional soccer](https://www.lukebornn.com/papers/fernandez_ssac_2018.pdf) | 用球员轨迹分析谁带走防守人、谁因此获得空间。 | 队友还得利用空当。只看到厨师改道，难以把一次得分归给萨满。 |
| 06 | David Sirlin（2014），[Street Fighter HD Remix Design Overview](https://www.sirlin.net/sf-hdr/street-fighter-hd-remix-design-overview) | 投技案例把输入指令与创造贴身机会分开。 | 连按本身占用押送时间，减少按键可能改变可挣脱的路线。 |
| 06 | Riot Games，召唤师峡谷团队（2020），[/dev: Balancing New Champions](https://www.leagueoflegends.com/en-us/news/dev/dev-balancing-new-champions/) | 团队用妮蔻上线后的胜率回落说明，对手也在学应对。 | 开发者给出的解释无法确定本作的熟练局数。 |
| 06 | Soderstrom、Bjork（2015），[Learning Versus Performance: An Integrative Review](https://pubmed.ncbi.nlm.nih.gov/25910388/) | 综述区分当场表现、延后保持与换情境后的迁移。 | 同一路段刚练会一次，长期掌握情况仍未知。 |

## 信息价值、博弈与随机性

| 章 | 作者、机构与出处 | 可核对的判断 | 适用边界 |
| --- | --- | --- | --- |
| 07 | Poole、Mackworth（第 1 版，2010），[Artificial Intelligence: Foundations of Computational Agents · §9.4 The Value of Information and Control](https://www.cs.ubc.ca/~poole/aibook/html1e/ArtInt_223.html) | 比较获得消息前后各自最优方案的期望收益。 | 等待会改变还来得及走的路。侦察的耗时要另外计入。 |
| 08 | Ben Polak，耶鲁大学 ECON 159，[Lecture 5 – Nash Equilibrium: Bad Fashion and Bank Runs](https://oyc.yale.edu/economics/econ-159/lecture-5) | 最佳反应针对对手的一种打法，判断支配关系要逐一比较对手的各种打法。 | 警报后若能再等一条线索，原来的同时选路表就要重画。 |
| 09 | C. E. Shannon（1948，勘误重印本），[A Mathematical Theory of Communication](https://people.math.harvard.edu/~ctm/home/text/others/shannon/entropy/entropy.pdf#page=10) | §6 用概率分布度量不确定性。左右等概率时，路线熵为 1 比特。 | 单看选路频率，分不清按线索行动和独立掷币。 |
| 09 | Tsachy Weissman，斯坦福大学（2016），[EE 376A: Information Theory – Lecture Notes](https://web.stanford.edu/class/ee376a/files/lecture_notes.pdf#page=14) | 第 14 页定义互信息。它衡量已知线索平均减少了多少不确定性。 | 两种策略可以有相同互信息，却有不同通过率。 |
| 09 | Ben Polak，耶鲁大学（2007），[Handout on Mixed Strategies](https://oyc.yale.edu/sites/default/files/mixed_strategies_handout_0_0.pdf) | 若混合策略是最佳反应，每个以正概率使用的纯策略也须是最佳反应。 | 双方同时暗选时还要核对各自收益，不能凭左右各半认定均衡。 |

## 笑声、玩笑与合作

| 章 | 作者、机构与出处 | 可核对的判断 | 适用边界 |
| --- | --- | --- | --- |
| 10 | Devereux、Ginsburg（2001），[Sociality Effects on the Production of Laughter](https://pubmed.ncbi.nlm.nih.gov/11506051/) | 结伴观看喜剧改变了部分笑声指标，自报愉悦未见显著组间差异。 | 无法由笑声推断当事人下局愿意再被换走。 |
| 10 | Andrews、Dawes（2024），[Using retrospective reports to develop profiles of harmful versus playful teasing experiences](https://onlinelibrary.wiley.com/doi/10.1002/jad.12359) | 回顾访谈提示，可以追问被打趣者怎样回应、要求停下后同伴怎么做。 | 校园回忆无法给出朋友局可接受的失控时长。 |
| 10 | Kim、Palomares（2022），[The Role of a Bystander in Targets’ Perceptions of Teasing Among Friends: Are You Really Teasing Me?](https://ijoc.org/index.php/ijoc/article/view/17868) | 表 2 分列无旁人、旁人不笑、旁人笑时，挑衅感与好笑程度的关系。 | 实验里的旁观者是陌生人，不能替一桌熟人解释笑因。 |
| 11 | Ryan、Rigby、Przybylski（2006），[The Motivational Pull of Video Games: A Self-Determination Theory Approach](https://www.rochester.edu/warner/lida/wp-content/uploads/2022/11/02bfe513dd59366750000000.pdf#page=14) | 研究四表 9 分开报告自主感、胜任感、关系感与乐趣和继续游玩计划的关联。 | 问卷未追踪实际留存。能说话也不足以确认自愿。 |
| 11 | Clark、Wilkes-Gibbs（1986），[Referring as a collaborative process](https://web.stanford.edu/~clark/1980s/Clark.Wilkes-Gibbs.86.pdf#page=12) | 第 12 页记录搭档反复排图时，指挥者描述同一幅图所需的词变少。 | 真实追逐中简称能省几秒，需要重新计时。 |
| 11 | Thomas、DeScioli、Haque、Pinker（2014），[The Psychology of Coordination and Common Knowledge](https://pdescioli.com/papers/thomas.etal.common.knowledge.jpsp14.pdf) | 实验一比较公开广播与分别传话的情境，前者更常促成尝试合作。 | 参与者读的是情境描述。开麦后谁听清、谁接手仍要核对。 |

## 辨认、观赛与解说

| 章 | 作者、机构与出处 | 可核对的判断 | 适用边界 |
| --- | --- | --- | --- |
| 12 | David Heeger，纽约大学（2006），[Signal Detection Theory](https://www.cns.nyu.edu/~david/courses/perception/lecturenotes/sdt/sdt.html) | 把命中率和误报率放一起看，分清是辨认更准，还是更常回答“真身”。 | 看见厨师往哪追，仍不知道他当时认定哪只是真身。 |
| 12 | Cheung、Huang（CHI 2011），[Starcraft from the Stands: Understanding the Game Spectator](https://jeffhuang.com/papers/StarcraftSpectator_CHI11.pdf#page=9) | 第 8–9 页讨论观众与选手何时得到信息，揭晓时机怎样影响悬念。 | 观赛材料没有用同一段镜头随机比较两种剪法。 |
| 12 | Kempe-Cook、Sher、Su（CHI 2019），[Behind the Voices: The Practice and Challenges of Esports Casters](https://aux.engineering.ucsc.edu/publications/KempeCook_Sher_Su-EsportsCasters-CHI19.pdf#page=8) | 第 6–8 页区分解说烘托气氛和解释战术的工作。 | 访谈与观察没有测量某句解说让多少观众看懂或发笑。 |

## 路线、人数、反馈与抽签

| 章 | 作者、机构与出处 | 可核对的判断 | 适用边界 |
| --- | --- | --- | --- |
| 13 | De Nittis、Gatti（2018，arXiv v1），[Facing Multiple Attacks in Adversarial Patrolling Games with Alarmed Targets](https://arxiv.org/pdf/1806.07111#page=16) | 命题 2、图 3 展示多次告警时，走最短路可能漏守另一处。 | 该模型没有测过餐厅的门距、折返与抓取时间。 |
| 14 | Riot Games，召唤师峡谷团队（2020），[/dev: Balance Framework Update](https://www.leagueoflegends.com/en-us/news/dev/dev-balance-framework-update/) | 按玩家水平分别检查英雄表现，防止合并后漏掉一组的问题。 | 正文按房间人数分组，无法照搬英雄强弱的判定阈值。 |
| 14 | Bettencourt、Somers（2009），[Effects of target enhancement and distractor suppression on multiple object tracking capacity](https://pubmed.ncbi.nlm.nih.gov/19761324/) | 干扰物、目标大小、运动速度与画面密度都会影响多目标追踪。 | 实验无法给出单厨能对付的鼠数上限。 |
| 15 | George P. Richardson（1986），[Problems with causal-loop diagrams](https://static.clexchange.org/ftp/documents/system-dynamics/SD1993-01ProblemsWithCLDs.pdf) | 期刊第 161、169 页提醒读者对照改变条件与维持原状的结果，谨慎解释反馈回路的方向。 | 回路的正负无法单独预测有限时间内的关押数和终局。 |
| 16 | 宾夕法尼亚州立大学，STAT 414，[Introduction to Probability Theory · 10 The Binomial Distribution](https://online.stat.psu.edu/stat414/Lesson10) | §10.1 列出固定次数、二元结果、试验独立及成功概率相同等前提。 | 有其他合格人选时，换位会避开上次目标。连续两次抽签未必独立。 |

## 跨游戏的设计记录

| 章 | 作者、机构与出处 | 可核对的判断 | 适用边界 |
| --- | --- | --- | --- |
| 17 | Ubisoft，《彩虹六号：围攻》（2019），[Y4S1.3 Designer’s Notes](https://www.ubisoft.com/en-ca/game/rainbow-six/siege/news-updates/2cjUMC0cRyQTI0Huqt35xH/y4s13-designers-notes) | Lion 对移动目标的扫描由轮廓改为间隔报点。 | 预警时长与可用次数也有调整，难以单独归因。 |
| 17 | Ubisoft，《彩虹六号：围攻》（2025），[Y10S2 Designer’s Notes](https://www.ubisoft.com/en-us/game/rainbow-six/siege/news-updates/8dJbwMqIt5Y8lZgwJRjWZ/y10s2-designers-notes) | Jackal 每次扫描只报一个位置，并清除该目标的旧脚印。 | 旧印的留存时间也有调整，一次报点无法概括全部追踪能力。 |
| 17 | Blizzard Entertainment 署名，《守望先锋 2》设计师 Andre Abrahamian 自述，[Director’s Take – A Designer’s Journey into Sombra’s Rework](https://news.blizzard.com/en-us/article/24009616/directors-take-a-designers-journey-into-sombras-rework) | 被放弃的原型中，极短且无法打破的隐身让黑影嫌绕后时间不够，对手仍觉难以反制。 | 开发团队的试验反馈无法确定餐厅需要几秒预警。 |
| 17 | EA，《Apex 英雄》（2024），[New Updates Coming with Apex Legends™: Upheaval](https://www.ea.com/games/apex-legends/apex-legends/news/upheaval-game-updates?setLocale=en-us) | Alter 的 Void Nexus 返程后会留下其他人也能跟进的入口。 | 说明当时入口如何工作，未比较通灵师留在原地的躯体风险。 |
| 18 | Behaviour Interactive，《黎明杀机》，[The Judgment · Lore, Power, & Perks](https://deadbydaylight.com/game/characters/the-judgment/) | 角色页说明放逐期间的危险，以及外场幸存者如何用神龛解救同伴。 | 角色页会随版本更新。它没有检验餐厅谜室的同步结算。 |
| 18 | Behaviour Interactive，《黎明杀机》，[Release 10.1.2](https://bugreport.deadbydaylight.com/projects/pr-5642738318/releases/5614) | The Judgment 条目解释获救者返场时容易立刻再遭追击，补丁调整了返场距离和技能免疫。 | 该版本的距离与时长不能直接移到餐厅。 |
| 18 | 《第五人格》台湾官网（2018-11-01），[入圍GP年度最受歡迎遊戲，攝影師新釋出！](https://www.identityvgame.com/tw/news/official/20210623/35359_955618.html) | 摄影师介绍说明现实中的求生者能进入相中世界干预或救人。 | 这是发布时的规则说明。两处空间如何同步、谁能胜出仍取决于本作规则。 |

## 取样、配对与因果解释

| 章 | 作者、机构与出处 | 可核对的判断 | 适用边界 |
| --- | --- | --- | --- |
| 20 | Riot Games，召唤师峡谷团队（2020），[/dev: Updated Approach to Item Balancing](https://www.leagueoflegends.com/en-us/news/dev/dev-updated-approach-to-item-balancing/) | 杀人书常在领先时购入，买家的高胜率混入了原有优势。 | 同理，先查落雷前有多危险。该案例无法判断落雷实际多救了几只鼠。 |
| 20 | Montgomery、Nyhan、Torres（2018），[How Conditioning on Post-Treatment Variables Can Ruin Your Experiment and What to Do About It](https://jacobmontgomery.com/publications/montgomery2018b/) | 按干预后才出现的结果筛选样本，可能破坏原分组的可比性。 | 只看震落成功的局，会漏掉留招、按空和错过时机。 |
| 21 | Fay、Lumbard（2021），[Confidence intervals for difference in proportions for matched pairs compatible with exact McNemar’s or sign tests](https://pubmed.ncbi.nlm.nih.gov/33263202/) | 用只在 B 成功的比例减去只在 A 成功的比例。结果相同的完整配对也进入分母。 | 正文只算描述性差值，未据此做显著性检验或估计置信区间。 |
| 21 | Hudgens、Halloran（2008），[Toward Causal Inference With Interference](https://www.tandfonline.com/doi/abs/10.1198/016214508000000292) | §2.1 讨论一人的处理如何影响同组其他人的结果。 | 同一局的多名玩家共享胜负，不能算作多场独立对局。 |
| 21 | NIST、SEMATECH，[e-Handbook of Statistical Methods · 5.3.3.2 Randomized block designs](https://www.itl.nist.gov/div898/handbook/pri/section3/pri332.htm) | 将背景条件相似的试验归为一个区组，在组内随机分配试验条件。 | 固定同一批玩家仍须记录局序，学习和疲劳都可能影响下一局。 |
