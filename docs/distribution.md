# Rat Lab 公开分发准备

平台资料核对日期为 2026-12-29。**当前 [v28](../Directory.Build.props) 仍是本地候选**，目标为 [Rat Game（Steam 3347910）](https://store.steampowered.com/app/3347910/Rat_Game/) Windows x64、Build 27255890。建议先向 Sokpop 确认分享范围，并行准备四插件手装版。未登录、占名、发帖或上传。

## 选包

| 去向 | 选什么 |
| --- | --- |
| 朋友局 | 按[安装说明](install.txt)全员用六插件 `WithMaps` 包。完整包另带加载器和离线指南 |
| Nexus Mods | 建议一个模组页。主文件用 [`RatLab-v28-Update.zip`](../eng/package.py)，Requirements 注明先装 [BepInEx 5.4.23.5 Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) |
| Thunderstore | 同批四个 DLL 加平台必需文件，依赖 [`BepInEx-BepInExPack-5.4.2305`](https://thunderstore.io/c/rat-game/p/BepInEx/BepInExPack/)。[分区接口](https://thunderstore.io/c/rat-game/api/v1/package/)列为有效版本，包页注明对应上游 `5.4.23.5` |

建议首发前[核对原包清单](maintenance.md#只核对现有更新包)，只取 `BepInEx/plugins/` 下同批的 `RatLab.API.dll`、`RatLab.Config.dll`、`RatLab.QoL.dll` 和 `RatLab.Advanced.dll`。按平台和许可要求附说明、署名与自有图像。排除加载器、MapLoader、Rooms、练习房、配置、日志、测试工具、游戏文件和反编译材料。传菜间等地图内容只在六件套页面介绍。

## 先确认分享范围

- 仓库尚未列出项目许可。发布者需确认贡献者授权、允许的再分发和源码分享范围、第三方素材条款及署名。对照[Steam 协议第 2.G、4.B 节](https://store.steampowered.com/subscriber_agreement/?l=english)和游戏适用条款核实联机改动。未查到 Sokpop 对本模组的公开授权。
- Steam 商店的 Discord 按钮通往 [Sokpop 服务器](https://discord.com/invite/Ye3HrWW)。未核实服务器内的频道、AI、外链及附件规则。先读置顶，必要时只问能否公开插件、使用实机截图和在哪个频道分享。获准后再按要求贴链接，隐去玩家资料，遵守 [Discord 社区准则](https://discord.com/guidelines)。
- 建议仅在全员同意的好友房使用。即使职业和任务都关，[客机](protocol.md#大厅同步)仍通过游戏连接上报 Rat Lab 模块 ID 和版本。房主向已上报的客机发送网络编号、清单与房规。[QoL](../src/RatLab.QoL/RoomSize.cs)可调整 Steam 大厅容量，[进阶对局](protocol.md#进阶对局)按模式同步职业、操作与任务进度。启用[枪手](protocol.md#枪手决斗)后，向房主传递瞄准射线，向本局各端同步决斗双方的身体编号、出发位置、时限和余弹。向玩家说明这些行为。

## 平台检查

### Nexus Mods

- [Rat Game 分区](https://www.nexusmods.com/games/ratgame)和[已有模组](https://www.nexusmods.com/ratgame/mods/9?tab=description)可见于站点搜索摘要，上传表单和类别未核实。[服务条款第 22、24 节](https://help.nexusmods.com/article/18-terms-of-service)涉及向站方及合作方授予永久、不可撤销的使用权，站方无义务按请求删除。上传前由权利人确认接受。
- [提交规则](https://help.nexusmods.com/article/28-file-submission-guidelines)禁止干扰持续性多人环境和非必要联网，自动更新不算必要。站方要求依赖联网的工具作者说明理由并提供源码。建议先向 `support@nexusmods.com` 确认游戏内同步是否适用及审阅范围，未经授权不外发源码。
- [AI 与署名政策](https://help.nexusmods.com/article/180-ai-policy-changes-2026)要求新上传立即填写披露、AI 使用与训练、分叉权限。核对代码、界面、翻译等，主体由 AI 生成选 `AI-Generated Content`。使用 AI 页面文案或宣传图另标 `AI Media`。仅人工主导、有限辅助时选 `AI Assisted`，主页列工具、保留产出与开发证据。衍生内容在正文列完整作者链和原始链接，另留授权凭据。
- 只上传可公开使用的有效文件，不能用作私发或占位。ZIP 不嵌套、不加密，等[扫描放行](https://help.nexusmods.com/article/117-file-scan-statuses)再公告。[更新原页](https://help.nexusmods.com/article/136-best-practices-for-mod-authors)时标清最新文件、依赖、改动和变化的 AI 用途。

### Thunderstore

- [Rat Game 分区](https://thunderstore.io/c/rat-game/)的[官方配置](https://github.com/thunderstore-io/ecosystem-schema/blob/master/games/data/rat-game.yml)对应 Steam 3347910，DLL 放 `BepInEx/plugins/`，类别选 `Mods`。代码或素材含 AI 生成内容时加选已有的 `AI Generated`。仅 README 或图标通常不强制。[全站规则](https://wiki.thunderstore.io/moderation/global-rules)禁止未经测试或不可用的 AI 模组、未经许可的搬运和秘密收集个人信息，更新交给管理器。
- [ZIP 根目录](https://wiki.thunderstore.io/mods/creating-a-package)放 256×256 的 `icon.png`、UTF-8 的 `README.md` 和 `manifest.json`，大小写一致。清单填 `name`（建议 `RatLab`）、`version_number`（`0.0.28`）、`description`（最多 250 字符）、`website_url`（可填空字符串）和 `dependencies`（`["BepInEx-BepInExPack-5.4.2305"]`）。
- 按[首次提交指南](https://wiki.thunderstore.io/mods/your-first-upload)选定团队，[校验清单](https://thunderstore.io/tools/manifest-v1-validator/)，在全新管理器配置用 `Import local mod` 导入最终 ZIP，实测依赖、启动、F8、对局、升级和停用。[更新](https://wiki.thunderstore.io/mods/updating-a-package)沿用团队和包名，递增无后缀的三段版本。页面 README 和更新日志可另改，已发 ZIP 不能原位替换。[弃用](https://wiki.thunderstore.io/moderation/removing-a-package)后仍可能作为依赖下载。

## 玩家页与验收

1. 中英文首屏写明非官方试验版、平台、Build、插件与加载器版本。职业或任务局全员同版四件套，大厅按 F8 核对，房主启用玩法，新配置两项都关。仅房主用 QoL 时可装 API、Config、QoL，朋友可用原版。[局内文字](localization.md)随游戏设置，两种中文显示简中，其他语言回退英文，无法匹配的房规保留房主原文。
2. 手装先退出游戏，备份到游戏外并移出旧插件、重复件和两件地图扩展。已装加载器后把四插件 ZIP 解压到 `Rat Game.exe` 同层。回退移出四件，恢复同一旧版全套，保留加载器、设置及其他模组。手装与管理器分开测试。
3. 按[分层验证](maintenance.md#分层验证)复核最终包的新装、升级、回退及中英主客互换。记录源码修订、各包 SHA-256、人数和[实测范围](verification.md)。跨电脑 Steam 联机、大房稳定性和管理器安装仍待验证。反馈附 Build、版本、语言、主客身份、复现步骤及脱敏日志片段。
