# Rat Lab 协作入口

从本次目标和工作树出发。接手未完事项时，先看 [项目状态](docs/status.md) 和相关改动。文档分工见[维护索引](docs/README.md)。

## 判断与边界

- 区分本次已决定的目标、当前实现和待验证的提案。事实冲突时核对版本、配置、调用路径与测试。明确的新目标可以改变旧约定。调研或评审本身不扩大实施范围。
- 让一个地方负责写入事实和结束它的生命周期。先复用已有行为。新增状态、接口和恢复分支应能指出它解决的问题。外部输入在边界校验，内部错误保留最短复现。
- 按目标选择最小有效验证，同时保住未改变的行为。报告结果时标出实际环境和证据边界。并行时划分写入范围，由一人整合共享改动。详见[工程与交接](docs/engineering.md)。
- 图片和其他大附件尽量压缩后再使用，保留原件。

## 项目入口

- 玩法评审用 [$ratlab-balance](.agents/skills/ratlab-balance/SKILL.md) 和[设计白皮书](docs/whitepaper.md)。
- 功能开发、故障定位或契约变更用 [$ratlab-module](.agents/skills/ratlab-module/SKILL.md) 和[模块地图](docs/architecture.md)。
- 更新、构建与验收用 [$ratlab-release](.agents/skills/ratlab-release/SKILL.md) 和[维护手册](docs/maintenance.md)。

改动按[开发约定](CONTRIBUTING.md)检查。只读有关章节。游戏实测用隔离副本、副屏、静音，保留用户进程、Steam 安装、设置与存档。构建与安装、推送、发行分别按授权处理。
