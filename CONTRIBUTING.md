# 开发约定

怎么改、怎么查、怎么交。边界和授权见[协作入口](AGENTS.md)，要改的内容归哪份文档管见[文档地图](docs/README.md)。命令都在仓库根目录运行。

## 先选检查

需要 Python 3.10+、Node.js 20+。查 C# 另需 PowerShell 7.4+、.NET 10 SDK 和本机游戏程序集，准备办法见[维护手册](docs/maintenance.md#工具与本机输入)。

| 改动 | 检查 | 能发现什么 |
| --- | --- | --- |
| 文档、技能 | `python -B eng/check.py` | 坏链接和锚点、模块依赖、技能格式、任务账格式。文意要人读 |
| 词表、网页、数据、Python 脚本 | `python -B eng/verify.py --content-only` | 上一项，加 Python 测试、离线网页、公式、地图文件和菜单名。动了页面还要打开看一眼 |
| C# 类型、签名、跨项目调用 | `./eng/check-managed.ps1` | 六个正式插件和练习房能否通过类型检查。它在内存里查，不生成 DLL，也不运行游戏 |
| C# 行为 | `python -B eng/verify.py` | 全部内容检查，加 C# 空白格式、规则测试和地图测试 |
| 补丁接入点 | [本机契约检查](docs/maintenance.md#分层验证) | 核对原版方法和参数。给 `eng/build.ps1` 加 `-IncludeRooms` 时，还会检查 MapLoader 和 Rooms 的插件标识、版本及 MapLoader 的公开接口 |
| 联机、画面、手感 | [分层验证](docs/maintenance.md#分层验证) | 编译插件，用隔离副本实测。不用另问，留意电脑资源 |
| 安装包 | [只核对现有完整包](docs/maintenance.md#只核对现有完整包) | ZIP 内容、摘要、新装、升级和回退 |

界面、地图和练习房的 C# 不在规则测试里，改了它们一定要跑 `check-managed.ps1`。

- 修缺陷先写一个修复前会失败的检查。写不出来时，说明为什么，再给出最短的复现步骤。
- 测试要对应一种真会发生的错误。只重复实现细节的测试不用加。
- 计时、名额和重复操作要查边界，包括阈值两侧、复活后和换局后。
- 用模拟对象测试时，对照真实签名或真实记录，写明还差哪种环境才算数。
- 更新测试依赖时才用 `dotnet restore tests/RatLab.Tests --force-evaluate` 刷新锁文件，和项目文件一起提交。

## 从哪个分支开始

项目只长期保留 `main`。外部作者和项目代理需要分支时，按阶段从最新的 `origin/main` 开短期主题分支，PR 提到 `main`，合并后收回分支。查历史用 `git show <提交 SHA>`。代理另见[代理指引](AGENTS.md)。

## 改动落在哪

按[模块职责](docs/architecture.md)找到已经在负责这件事的代码，优先用[原版动作](docs/research/stock-coverage.md)。独立试验放 [extensions](extensions/)，脚手架见[公共 API](docs/api.md)，订阅示例见[事件与状态](docs/events.md)。

| 改了什么 | 同时核对 |
| --- | --- |
| 技能效果或时长 | [技能时序](docs/ability-timing.md)、[能力目录](guide/data/abilities.json)、[玩家条目](guide/data/ideas.json)、[职业速查](guide/role_cards.py)、[玩家手册](docs/localization.md#github-上的玩家手册)、[游戏手册](docs/design.md) |
| Harmony 补丁 | [接入清单](docs/hooks.md)和本机契约检查 |
| 联机消息布局 | [协议](docs/protocol.md)和频道代号，确认旧消息会被拒绝 |
| 菜单名、提示、词表 | [文案写法](docs/game-copy.md)和[双语词表](docs/localization.md) |
| 玩家能感觉到的变化 | [变更记录](CHANGELOG.md)，写给玩家看，不写内部编号 |

## 设计取舍

分层、数值和出错处理的规则见[统一写法](docs/standards.md)。动手前再想这几点。

- 几处调用都得按同一顺序做同样几步时，把这几步收回负责的模块。
- 加一层抽象前问一句，拿掉它，麻烦会落到谁头上。答不上来就不加。
- 只有能恢复、重复做也安全、次数有限时才重试。
- 哪端裁决、同步什么、消息何时失效，写在协议里。能从已有事实算出来的本地效果留在本机。

## C# 写法

- 照旁边代码的写法来。命名、`Rules/` 的分工、注释和 Unity 对象判空见[统一写法](docs/standards.md)。缩进与编码见 [.editorconfig](.editorconfig)，编译警告当错误处理。
- 分清房间、对局、玩家和当前身体各自的生命周期。换实例时退订旧事件，状态随归属一起结束。
- `OnGUI` 一帧会调用多次，只在有明确输入时写配置。`Update` 和 `FixedUpdate` 里少分配、少全场查找。
- 界面从[控件库](docs/controls.md)选现成的。

## 核对画面

用压缩预览看画面，保留原件。PowerShell 7 里传入图片路径，裁剪参数是原图上的左、上、宽、高，单位像素。

~~~powershell
./eng/image-preview.ps1 -Path $image
./eng/image-preview.ps1 -Path $image -Crop '40,80,480,200'
~~~

[预览脚本](eng/image-preview.ps1)把 JPEG 缓存到 `.artifacts/previews`。动画只取静帧，透明图垫白底。要核对透明度、颜色或逐像素差异时看原图。Windows 上的 Codex 会经[项目钩子](.codex/hooks.json)自动换成预览图，其他工具手动传脚本输出的路径。

## 打包

- 新装、升级和地图玩法用同一份完整包。只交付 `SHA256SUMS.txt` 里唯一列出的 ZIP。按[打包脚本](eng/package.py)核对 API、Config、QoL、Advanced、MapLoader 和 Rooms 各一份。升级验收时移出旧版插件和子目录里的重复副本，再整套换上这六个 DLL。别混入旧归档、配置、练习房或测试工具。
- 版本号取自 [Directory.Build.props](Directory.Build.props)。换版时核对各插件版本、协议频道、[中文安装说明](docs/install.md)和[英文指南](docs/install.en.md)。
- 验收直接用这份 ZIP，记下游戏 Build、源码提交、包的 SHA-256 和没测的范围。

## 提交、复核与交接

- 一次提交只做一件事，标题按[统一写法](docs/standards.md#改动与交付)写。本机路径、日志和缓存留在本机。
- 复核别人的改动时，从原始要求出发自己判断。每个问题写清文件和行号、什么输入会出错、后果是什么。同一处来回三轮还没谈拢，摆出分歧请房主定。
- 派活时写四样：要看到什么结果，能改哪些文件，不能碰什么，怎么算通过。
- 交接时写五样：提交号，做完了什么，跑过哪些命令和结果，试过不行的办法，下一步。接手的人先重跑一遍关键检查，别把交接说明当成证据。
