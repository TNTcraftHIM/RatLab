# Rat Lab 仓库入口

本项目为 Windows Steam 版 Rat Game 开发四个插件和独立练习房。工作前读与任务直接相关的条目。

| 任务 | 从这里开始 |
| --- | --- |
| 玩法、直播可读性、反制、地图 | [白皮书](docs/whitepaper.md) · [$ratlab-balance](.agents/skills/ratlab-balance/SKILL.md) · [当前规则](docs/design.md) |
| 功能归属、代码、联机 | [模块边界](docs/architecture.md) · [$ratlab-module](.agents/skills/ratlab-module/SKILL.md) · [API](docs/api.md) · [协议](docs/protocol.md) |
| 游戏更新、打包、回退 | [$ratlab-release](.agents/skills/ratlab-release/SKILL.md) · [维护手册](docs/maintenance.md) |
| 分工和独立验收 | [任务提示词](docs/prompts.md) · [实测表](docs/playtest.md) · [练习房](extensions/Practice/README.md) |

## 设计与实现

- 一位真人厨师是平衡基准。先核对原版和可比案例，再设计能一句话说清、能被熟手反复利用、对手有选择的动作。看[白皮书](docs/whitepaper.md)里的四个问题。
- 职业技能通过冷却、体力、储备或饱食恢复。单次场景事件只结算一次。地点只在经过走位、交互和视线检查的候选位之间抽取。
- 先调用原版行为，只实现玩法差异。不要为猜测的异常增加状态、兜底、兼容层或重试。按[代码规范](CONTRIBUTING.md)保留失败证据。
- 三个功能插件各自只依赖 RatLab.API。基础库独装时不改变玩法。房主专用功能不要求客机运行新增代码。模块自有规则留在模块里。
- Advanced 只在房主开启、普通对抗、当局全员确认时生效。按发送者与当前对象验证请求。玩家冷却跨复活保留，对象效果不继承，回大厅重置。UI 不得重复消费效果。
- 多人协作时先划分设计调研、实现、验收的文件归属。整合者负责共享协议、最终构建和实机。小任务不扩成流水线。

## 验证与交付

- 常规检查用 `python eng/check.py`、`python guide/build.py` 和 `dotnet test tests/RatLab.Tests -c Release`。涉及接入时按维护手册执行本机构建、契约与 `./eng/smoke.ps1`。
- 本机测试用独立练习副本，副屏静音。不要关闭用户的游戏或改动 Steam 安装、存档与系统音量。区分纯规则、模拟联机、本机实测、真人联机。
- 不提交游戏程序集、反编译代码、平台凭据、玩家身份或个人路径。构建不捆绑安装、推送或发版。交付说明改动、实测边界和停用方式。
