# Rat Lab 公开分发准备

2026-12-28 查阅，目标为 Sokpop 的 [Rat Game（Steam 3347910）](https://store.steampowered.com/app/3347910/Rat_Game/)。[Thunderstore 社区目录](https://thunderstore.io/communities/)已列出 [Rat Game](https://thunderstore.io/c/rat-game/)。[Nexus Mods 分区](https://www.nexusmods.com/games/ratgame)及[已有模组](https://www.nexusmods.com/ratgame/mods/9?tab=description)可见于官方站点的搜索摘要。两个分区详情页均未能直接读取。投稿前复核分区规则、可用类别和加载器。本次未登录、占名或上传。

## 选包

| 用途 | 内容与依赖 |
| --- | --- |
| 朋友联机，现有[打包脚本](../eng/package.py) | 首装整包带加载器和离线指南。核心更新包含四个 DLL，带地图的更新包共六个，另有四个独立模块包。按[安装说明](install.txt)选一种 |
| Nexus Mods，建议先做手动安装 | 一个模组页，主文件沿用四插件更新包。Requirements 链接 [BepInEx 5.4.23.5 Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)。另供房主用的三插件包时标明二选一。[作者建议](https://help.nexusmods.com/article/136-best-practices-for-mod-authors) |
| Thunderstore，待核实管理器 | 首选一个四插件包，依赖该游戏可用的加载器包。若需分别更新，按[真实依赖](architecture.md#依赖图)先发 API，依赖加载器。Config、QoL、Advanced 各依赖同版 API。每个 DLL 只由一个包提供 |

确认项目许可、贡献者授权、署名和第三方条款后再决定是否公开。平台包仅放可分发的自有插件、文档、图像及必要许可说明。排除游戏文件、反编译材料、配置、日志、测试工具、练习房和 MapLoader。选用确有权使用的实机画面，隐去玩家信息。

## 平台检查

**Nexus Mods**

- 选现有游戏，上传可公开使用的有效文件。不用作好友私发，不发布占位页，不给 ZIP 设密码或嵌套其他压缩包。等扫描完成再公告。[文件提交规则](https://help.nexusmods.com/article/28-file-submission-guidelines) · [归档检查](https://help.nexusmods.com/article/117-file-scan-statuses)
- 建议只在全员同意的好友房使用。按[协议](protocol.md)说明主客机交换的数据和用途。平台禁止干扰持续性多人环境，限制联网收发，自动更新不属必要用途。对需联网的工具，站方要求联系工作人员、说明必要性并提供源码。投稿前核实游戏内同步的适用范围和源码分享权限。
- [AI 政策，2026-11-29 修订](https://help.nexusmods.com/article/180-ai-policy-changes-2026)要求新上传立即填披露和 AI 使用、训练及分叉权限。旧内容过渡期到 2027-01-02。逐项核对代码、翻译、界面和页面文案。主体由 AI 生成选 `AI-Generated Content`，页面文案或宣传图由 AI 生成标 `AI Media`。仅人工主导且有限辅助时用 `AI Assisted`，在主页列工具、保留的产出及开发证据。更新时同步修订。

**Thunderstore**

- 按[包格式](https://wiki.thunderstore.io/mods/creating-a-package)在 ZIP 根放 `icon.png`（256×256）、UTF-8 的 `README.md` 和 `manifest.json`，大小写须一致。DLL 按 [BepInEx 路径](https://wiki.thunderstore.io/mods/packaging-your-mods)放在 `BepInEx/plugins/`，再核对管理器实际落点。
- 清单填 `name`（英文字母、数字、下划线，最多 128 字符）、`description`（最多 250 字符）、`version_number`（如 `0.0.17`）、`website_url`（可填空字符串）、`dependencies`（从实际包页复制 `Team-Package-Version` 字符串组成数组）。本次未确认该分区的加载器依赖串，勿拿上游四段版本拼接。选定团队后用[校验器](https://thunderstore.io/tools/manifest-v1-validator/)检查。[更新二进制](https://wiki.thunderstore.io/mods/updating-a-package)沿用团队和包名，递增三段版本。
- [全站规则](https://wiki.thunderstore.io/moderation/global-rules)将未经测试或不可用的 AI 生成模组列为垃圾内容。代码或素材有 AI 生成时，分区若提供 `AI Generated` 类别就应勾选。仅 README 或图标通常不强制。按[首次提交指南](https://wiki.thunderstore.io/mods/your-first-upload)用干净配置实测 ZIP。

## 玩家页与验收

建议中英文同页，先给安装范围。下列例文用于四插件包，采用时计入页面 AI 披露。

> 开启职业对抗或原版任务增强时，请全员安装同版四插件。只用房主端 QoL 时，房主装 API、Config、QoL，朋友可用原版。
>
> For Versus Roles or Vanilla Task Enhancements, everyone needs the same release of all four plugins. For host-only QoL, the host installs API, Config and QoL. Friends can join without mods.

1. 首屏写明非官方、Windows Steam、游戏 Build、[插件版本](../Directory.Build.props)、加载器、新配置的职业和任务增强默认关闭和已知限制。页面、游戏内模组和离线指南分别标注语言。上传表单只选实测支持的语言，按[词表回退规则](../src/RatLab.API/TextTable.cs)说明缺译时显示哪种文字。
2. 手装先退出游戏，备份旧插件到游戏外，移出旧版和重复副本。已有兼容加载器时，四插件包解压到 `Rat Game.exe` 同层，选全部替换。回退先移出本版四个 DLL，再恢复同一旧版全套，保留加载器、设置及其他模组。管理器安装与手装分开测试，验证前不承诺一键安装。
3. 按[分层验证](maintenance.md#分层验证)核对新装、升级、回退及中英主客机互换。记录提交、各包 SHA-256、实测人数和[未覆盖项](verification.md)。若两站都发，同步版本与变更。反馈请附游戏 Build、插件版、语言、房主或客机身份、最短复现和脱敏日志片段。
