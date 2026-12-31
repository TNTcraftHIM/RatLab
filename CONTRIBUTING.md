# 如何提交改动

从[维护索引](docs/README.md)找到要改的事实和实际使用者。通用取舍见[工程与交接](docs/engineering.md)。下列命令均在仓库根目录运行。

## 选能发现错误的检查

| 改动 | 检查入口 | 能回答的问题 |
| --- | --- | --- |
| 说明或项目技能 | `python -B eng/check.py` | 仓库内链接、模块依赖和技能元数据是否符合约定。外部来源、文意和技能是否选对需另核 |
| 数据、词表、离线网页或 Python 脚本 | `python -B eng/verify.py --content-only` | 在上项基础上执行 Python 测试，生成离线图鉴，并用 Node.js 20+ 核对各离线页面、公式、地图文件和页面里的菜单名。无需 .NET SDK 和 npm 依赖。涉及显示时再检查实际页面 |
| 试算与导出 | 生成图鉴后执行 `node guide/test_score.cjs` | 只复核打包页面、公式、手册示例与两张表。上项已包含，改公式时可单独反复跑 |
| C# 源码与引用 | `./eng/check-managed.ps1` | [在内存中查类型和签名](docs/maintenance.md#日常改动只查源码)。不生成插件，也不执行补丁或验证游戏效果 |
| 运行行为 | `python -B eng/verify.py` | 含内容检查，另用 .NET 10 SDK 查 C# 空白、锁定依赖还原、真实计时与目录档位和便携测试。与 [Ubuntu CI](.github/workflows/verify.yml) 共用入口，无需安装游戏 |
| 接入或联机 | [维护手册](docs/maintenance.md#分层验证) | 按影响补做 Windows 插件组合、本机契约、隔离实机和跨机验证。用[验证记录](docs/verification.md)区分各层证据 |
| 交付 | [本地打包](docs/maintenance.md#本地打包)与[完整包检查](docs/maintenance.md#只核对现有完整包) | 核对唯一完整包和 SHA-256。在隔离副本上分别验证新装、保留配置升级与回退 |

行为改变时，用能识别旧行为或等价反例的测试固定预期。检查拒绝或重复操作是否产生额外效果。计时逻辑注意阈值、复活和换局。更新测试依赖时才用 `dotnet restore tests/RatLab.Tests --force-evaluate` 刷新锁文件，检查差异后与项目文件一同提交。

## 改动落在哪里

按[模块职责](docs/architecture.md)找到已有的写入者。优先复用原版动作，核对计分、成就和回收时机。独立试验可从 [extensions](extensions/) 开始，脚手架见[公共 API](docs/api.md)，订阅示例见[事件与状态](docs/events.md)。

- 调整能力时按[技能时序](docs/ability-timing.md)确定支付与恢复节点，核对[能力目录](guide/data/abilities.json)、[玩家条目](guide/data/ideas.json)、[职业速查](guide/role_cards.py)与[对抗手册](docs/design.md)中受影响的内容。交付变动记入[变更记录](CHANGELOG.md)。
- 改补丁时同步[接入清单](docs/hooks.md)和本机契约检查。改传输布局时更新[协议](docs/protocol.md)与频道代号，验证旧消息失效。

## C# 约定

- 一个文件围绕一个主要类型。类型和公开成员用 PascalCase，参数与局部变量用 camelCase，私有字段用 `_camelCase`。保留 Harmony 注入名与原方法参数名。缩进与编码见 [.editorconfig](.editorconfig)，编译警告视为错误。
- 纯决策与计时放进模块的 `Rules/`，由调用方传入时间、随机选择和必要事实。补丁检查执行端与模式，读取真实对象，调用规则并执行效果。按动作约定结算资源，例如[落雷](src/RatLab.Advanced/Powers.cs)已发动时，厨师空手也算施放。
- 分清房间、对局、玩家和当前身体的生命周期。实例替换时退订旧事件，状态跟随自己的归属结束。跨端输入要核对来源、时机与控制权。
- `OnGUI` 每帧可能调用多次，只响应明确输入写入配置。减少 `Update` 和 `FixedUpdate` 中的分配与全场查找。用实际物理子对象测距离。
- 界面从[控件库](docs/controls.md)选已有实现，按[中文写作指南](docs/game-copy.md)核对参与者、当前动作、实际按键和反馈。注释解释取舍、时序或原版约束。

## 核对画面

保留原件，用压缩预览检查画面。Windows 上用 PowerShell 7 传入本机图片路径。裁剪参数是原图上的左边距、上边距、宽和高，单位为像素。

~~~powershell
./eng/image-preview.ps1 -Path $image
./eng/image-preview.ps1 -Path $image -Crop '40,80,480,200'
~~~

[预览脚本](eng/image-preview.ps1)将 JPEG 缓存到 `.artifacts/previews`，最长边 1024 像素，单张不超过 160 KiB。动画只取静帧，透明图用白底。核对透明度、颜色或像素差异时在原图上测量。

在受信任的项目中，[项目钩子](.codex/hooks.json)可通过 [Codex Hooks](https://learn.chatgpt.com/docs/hooks) 在 Windows 上替换 `view_image` 的输入路径。CLI 用 `/hooks` 查看加载情况。未生效时手动将脚本输出的路径交给看图工具。浏览器直接返回的截图与用户上传的附件不经过此路径。

## 发包约定

- 新装、升级和地图玩法共用同一份完整包。只交付本次 `SHA256SUMS.txt` 唯一列出的 ZIP，维护者留存清单。按[打包脚本](eng/package.py)核对加载器、六个正式插件和离线资料，勿把旧归档、配置、练习房或测试工具一起分发。
- 用 [Directory.Build.props](Directory.Build.props) 的 `Version` 和[包名函数](tests/RatLab.LocalPair/Release.ps1)确定本次 ZIP，命令见[完整包检查](docs/maintenance.md#只核对现有完整包)。换版时按各模块源码核对插件版本和协议频道，再校对[安装说明](docs/install.txt)和[英文指南](docs/install.en.md)。检验成品时直接读这份 ZIP。测试按场景提取部分插件或模拟缺件，另记具体组合。
- [游戏实测](docs/maintenance.md#隔离实机与真人联机)用独立副本、副屏和静音，保留用户进程、Steam 安装、设置与存档。交接写明游戏 Build、源码修订、完整包摘要和未测范围。构建、安装、推送和发行分别按授权执行。

## 提交与交接

一次提交围绕一个目标。推荐 `feat:`、`fix:`、`test:`、`docs:`、`build:`。PR 说明影响谁、如何观察、怎么撤回。复现信息脱敏，本机路径、构建缓存、符号、日志、反编译代码和第三方游戏文件留在本机。
