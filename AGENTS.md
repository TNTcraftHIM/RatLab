# RatLab 工作约定

在本仓库内开发 Rat Game 的四个插件。先读 [模块地图](docs/architecture.md)，再按改动选择资料。游戏是第三方依赖，保留用户本机安装原状。读脚本和程序集只为核实交互，源码库只保存自写代码、接口事实、人工整理的机制说明和测试。

## 选择入口

| 任务 | 入口 |
| --- | --- |
| 补丁、新功能、权限归属 | [$ratlab-module](.agents/skills/ratlab-module/SKILL.md) |
| 职业、道具、反制、强度 | [$ratlab-balance](.agents/skills/ratlab-balance/SKILL.md) |
| 游戏更新、打包、排错 | [$ratlab-release](.agents/skills/ratlab-release/SKILL.md) |

## 不变量

- 先复用游戏本身的行为，再实现最小差异。不要为推测的异常增加状态、兜底或重试。遵循[开发约定](CONTRIBUTING.md)。
- 三个功能插件分别只依赖 `RatLab.API`。基础库独装时原版行为不变。房主插件不要求客机执行新增代码。
- 进阶玩法只在普通对抗、房主同意且本轮所有在场玩家确认后启用。缺人时不分配能力，不影响房主插件。断线重连、复活、回大厅分别考虑。
- 不在 `OnGUI` 或每帧回调重复消费效果。按玩家编号记录个人冷却，按当前网络对象验证临时效果。计分、成就和选角保持原版语义。
- 不在提交中携带游戏程序集、游戏反编译源、平台凭据、真实玩家标识或个人路径。不要把安装、推送、发版捆在构建脚本里。
- 职业主动技可以反复使用。设计前先核对同类官方机制和原版节奏，不设整局使用次数上限。

## 验收

有 .NET 10 和 Python 3.10+ 即可执行 `python eng/check.py`、`python guide/build.py`、`dotnet test tests/RatLab.Tests -c Release`。涉及游戏接入时设置 `RATLAB_GAME_DIR`，先运行 `pwsh ./eng/prepare.ps1`，再运行 `pwsh ./eng/build.ps1`。区分规则测试、协议模拟、程序集契约和 Steam 实机验证。不要将其中一层的成功表述为另一层的结论。

在最终答复中说明改动、未实测的边界以及如何停用。按用户实际要求决定是否联网发布。
