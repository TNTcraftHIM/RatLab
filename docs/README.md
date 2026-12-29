# 维护索引

先看问题属于哪一层。每个事实选一个维护位置，其他地方用链接、生成或测试复用。提案变成已采纳规则时更新规则的归属页，使用过的研究可以留作依据。

| 层次 | 要回答的问题 | 由谁维护 |
| --- | --- | --- |
| 1　工程与协作 | 为什么改、能改到哪里、如何验证和交接 | [协作入口](../AGENTS.md)只放跨任务边界。[工程原则](engineering.md)解释取舍。[贡献指南](../CONTRIBUTING.md)管理本仓库命令与代码约定。[提示词](prompts.md)提供分派和交接模板 |
| 2　项目设计 | 哪种玩家体验值得保留，什么会推翻这个设计 | [白皮书](whitepaper.md)定方向。[设计模型](ability-model.md)定义职责、意图、操作和代价。[能力预算](roles.md)估计单次效果上限。[技能时序](ability-timing.md)说明前后摇、资源与冷却。[游戏文案](game-copy.md)说明玩家何时需要哪句话 |
| 3　实现与证据 | 谁能写入状态，规则在哪执行，怎样复现 | [架构与决策](architecture.md)、[公共 API](api.md)、[大厅同步](protocol.md#大厅同步)、[进阶对局消息](protocol.md#进阶对局)、[补丁清单](hooks.md)、[地图复核](slot-review.md)与[测试目录](../tests) |
| 4　玩家交付 | 这个版本能玩什么，怎么装和撤回 | [开房指南](first-night.md)、[游戏手册](design.md)、[练习房](../extensions/Practice/README.md)、[安装说明](install.txt)、[变更记录](../CHANGELOG.md)和[发行验证](maintenance.md) |

## 当前工作的归属

- [RatLabTheory](../RatLabTheory/README.md) 维护跨学科白皮书、纸上实验和试玩卡。判断一个设计想改善什么，用[项目原则](whitepaper.md)。查玩家今天能用的规则，用[对抗手册](design.md)。

- 评职业或单招，用[四项评分](../RatLabTheory/ratings/README.md)分别看平时贡献、关键一手、节目效果和时机难度。v39 的 18 个身份、56 项技能与被动可与 v31 对照，保留 v28 和 v25 r9 的表格。用[三人对照](research/trial-preferences.md)和[离线记录页](research/trial-preferences.html)分开记实际结果与当事人偏好。[四个职业的对照局面](research/role-trials.md)保留 v27 试验背景。[历史估分](research/role-estimates/README.md)保留 3、7、15 鼠的加权算法和盲评页。估分未经同版真人整局校准，不能与单次预算互换。

- [四个新职业的纸面试验](research/role-candidates.md)用门童、掌柜、打包鼠和钳工鼠比较厨师反被堵、放人换单、真假货与开锁接力。四项均未实装。

- 做房规、交互提示或 HUD，用[控件库](controls.md)找现成实现和自查方法。要知道能订阅什么、何时读当前值、换局后谁清理，看[事件与状态](events.md)。

- [原版玩法核对清单](research/stock-coverage.md)整理模式、任务、交互、物品、场景、输入与合作 AI 的静态证据。隔离实测和待检验的变体见[餐厅研究](research/restaurant.md)与[离线交互图](research/restaurant-lab.html)。

- [战局影响](research/decision-impact.md)与[公开模型](research/public-balance.md)用于判断是否值得改变规则。[追猎与笼中饥饿](research/hunter-pressure.md)、[脚印分析](research/track-design.md)和[放逐](research/banishment.md)保留早期设计对照。联机规则见[追猎者](design.md#追猎者)和[放逐者](design.md#放逐者)，核对时机见[技能时序](ability-timing.md#持续时间里哪些值会变)。

- [职业与大房复盘](research/party-v25/README.md)附可重算的组队上界及单变量对照。[关卡路线](research/routes-v23.md)说明两种中门、模板图和任务池为何要分开验。[吧台尾酒](research/last-call.md)记录在原任务中增加另一种做法的代价和反例。独立三维几何的试验在[后续关卡研究](research/routes-v23.md#外部几何的下一步)中说明。

- [项目状态](status.md)索引当前里程碑和证据。源码里的运行规则回答程序此刻会做什么。[待办](todo.md)只记录尚需决定或完成的事情。旧对话可以补充动机。
- [能力目录](../guide/data/abilities.json)记录意图、原子操作、源码定位、结果分支和动作条件。[结果类型表](../guide/data/effects.json)记录共享点值与判据。[计分函数](../guide/score.js)供工作台、导出和测试共用。[玩家条目](../guide/data/ideas.json)负责解释动作和反制。自动分配的实际约束由 [JobDraw](../src/RatLab.Advanced/Rules/JobDraw.cs)执行。
- [验证记录](verification.md)给出环境、证据与缺口。[对局计划](playtest.md)和[平衡试验空表](balance-trials.csv)描述如何收集下一批证据。[教学例表](research/cage-example.csv)只用于演算，全部是假设数据。
- [Agent 工程依据](research/agent-engineering.md)和[玩法方法依据](research/game-design.md)保留原始文献、时效和适用范围。[动作时序案例](research/ability-timing.md)和[中文提示研究](research/game-copy.md)记录引用边界。游戏接口与工具的官方链接见[参考资料](references.md)。
- 用实际 ZIP 复测[双端重连](../tests/RatLab.LocalPair/README.md)、[三端伪装与策反](../tests/RatLab.LocalTrio/README.md)和[三端挣扎与押送](../tests/RatLab.RushTrio/README.md)。
- [地图玩法、编辑与选点](../extensions/RatLab.Rooms/README.md)说明原版餐厅扩建、桌间隔断、两种独立挑战、房主自带图和单机试跑的路径。[点位复核](slot-review.md)记录机关、门洞和绕行路线的检查方法。联机交换与回退见[地图协议](protocol.md#地图扩展联机)。[地图分享研究](research/room-sharing.md)记录早期方案与两张外置图的实测。
- [地图研究](research/map-loader.md)与[Map Loader 观察接口](../extensions/RatLab.MapLoader/README.md)供扩展作者使用，四个常规模块无需该插件。
- [咬线跳闸](research/tripwire.md)用原版四根线与微波炉推演任务并行时的取舍。目前保留原版咬线，跨房间查号码可先试[单人练习的报尾号](../extensions/Practice/README.md#报尾号)。
- [多语言与词表](localization.md)说明玩家看到的文本如何随本机语言变化，平台要求与已知缺口见[公开分发准备](distribution.md)。

## 变更如何流动

讨论中只产生设想时，保留意图和反例即可。作出设计决定时找受影响的规则、接口和实际使用者。改实现时同步能发现差异的测试。界面和说明只承诺本次交付中已启用的行为。留在练习房的实验单列，前一个已验证版本保留自己的证据。

例如“雷声能让厨师松手”是一项团队救援意图。[动作记录](../guide/data/abilities.json)指向持有关系和声音处理，[房主实现](../src/RatLab.Advanced/Powers.cs)结算一次。角色体验要从厨师及被抱者两端验证。是否提升逃脱率仍需真人对照局。
