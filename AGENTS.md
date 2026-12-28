# Rat Lab 协作入口

从本次目标和工作树出发。接手未完事项时，对照[项目状态](docs/status.md)、[待办](docs/todo.md)与相关改动。文档分工见[维护索引](docs/README.md)。

## 判断与边界

- 区分已决定的目标、当前实现和待验证的提案。事实冲突时核对版本、配置、调用路径与测试。新决定可以改变旧约定。只做调研或评审时，给出依据和建议。
- 让同一职责管理事实的写入与回收。先复用已有行为。新增状态、接口和恢复分支应能指出它解决的问题。外部输入在边界校验，内部错误保留最短复现。
- 按目标选择最小有效验证，保住仍有效的行为，报告实测环境与未覆盖项。并行时划分写入范围，由一人整合共享改动。详见[工程与交接](docs/engineering.md)。
- 图片和其他大附件尽量压缩后再使用，保留原件。

## 项目入口

- 玩法与平衡评审用 [$ratlab-balance](.agents/skills/ratlab-balance/SKILL.md) 和[设计白皮书](docs/whitepaper.md)。
- 模块评审、故障定位或实现用 [$ratlab-module](.agents/skills/ratlab-module/SKILL.md) 和[模块地图](docs/architecture.md)。
- 游戏更新适配、构建或验收安装包用 [$ratlab-release](.agents/skills/ratlab-release/SKILL.md) 和[维护手册](docs/maintenance.md)。

改动按[开发约定](CONTRIBUTING.md)选择检查。游戏实测用隔离副本、副屏、静音，保留用户进程、Steam 安装、设置与存档。构建、安装、推送、发行分别按授权处理。
