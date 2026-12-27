# Rat Lab 协作入口

先说清玩家会看到什么变化，哪些已有行为必须保留，以及什么结果可以证明我们做错了。只读当前任务用得上的资料。

| 要做的事 | 入口 |
| --- | --- |
| 评审玩法 | [设计白皮书](docs/whitepaper.md) · [$ratlab-balance](.agents/skills/ratlab-balance/SKILL.md) · [现行规则](docs/design.md) |
| 开发或排错 | [模块边界](docs/architecture.md) · [$ratlab-module](.agents/skills/ratlab-module/SKILL.md) · [代码规范](CONTRIBUTING.md) |
| 构建或交付 | [维护手册](docs/maintenance.md) · [$ratlab-release](.agents/skills/ratlab-release/SKILL.md) |
| 分工或验收 | [任务模板](docs/prompts.md) · [实测方法](docs/playtest.md) · [独立练习房](extensions/Practice/README.md) |

## 做取舍

- 一句话教会操作。让意外来自玩家选择的组合。检查观众能否看懂转折，对手和受影响的队友是否还有选择。
- 先找已有行为和权威数据。把变化留在负责该规则的模块。多个调用方确实共享同一种语义时，再提到公共接口。
- 在输入边界验证权限与有效性。内部错误保留最短复现，优先消除原因。每条新状态和兼容分支都要有可验证的理由。
- 并行时明确写入范围，统一整合共享改动。具体玩法和参数以当前构建与对应手册为准，历史故障留给回归测试。

## 验证与交付

- 用最小实验区分预期和失败。按风险补充集成或实机验证，说明证据的适用范围。
- 图片和其他大附件尽量压缩后再使用，保留原件。
- 本机游戏测试使用隔离副本、副屏、静音。保护现有进程、Steam 安装、用户设置与存档。
- 只分发本项目可交付的内容。安装、推送或发布按本次授权范围执行。
