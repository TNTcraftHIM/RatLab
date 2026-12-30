# Rat Lab 公开分发前检查清单

**两个平台都有 Rat Game 分区。现有朋友局完整包不宜直接上架。** Nexus Mods 还要确认联机审核与加载器再分发，Thunderstore 另缺包根目录文件和管理器实测。当前仍只交付[维护手册](maintenance.md#只核对现有完整包)指定的那一份完整包。下文的公开包方案供作者决定。

核对日为 **2026-12-29**。平台链接未标日期时以查阅日为准。游戏为 [Sokpop Collective 的 Rat Game](https://store.steampowered.com/app/3347910/Rat_Game/)（Steam 3347910），目标为 Windows x64、Build 27255890。未登录或提交文件，未核验账号、投稿表单和私有社区规则。实际发布前重查平台和游戏版本。

| 去向 | 已查到的入口 | 还差什么 |
| --- | --- | --- |
| Nexus Mods | 站内索引可见 [Rat Game](https://www.nexusmods.com/games/ratgame) 和[同游戏模组](https://www.nexusmods.com/ratgame/mods/9?tab=description) | 核对分类、联网审阅、AI 披露、权限和扫描结果。尚未验证 Vortex 安装 |
| Thunderstore | [社区目录](https://thunderstore.io/communities/)已列 [Rat Game](https://thunderstore.io/c/rat-game/)，查阅时两项计数均为 0。此前项目记录将[该游戏配置](https://github.com/thunderstore-io/ecosystem-schema/blob/master/games/data/rat-game.yml)对应到 Steam 3347910 | 本次未能直接读到该配置或分区依赖页，须复查可选类别、分区依赖和管理器支持 |

## 只读预检

给玩家的[离线核对页](maintenance.md#只核对现有完整包)只对照本批归档或选中的插件。下面的维护者预检还会核对加载器、文件清单和第三方声明。两种检查都不能确认来源可信、平台审核结果或实际加载状态。

在仓库根目录运行[预检工具](../eng/release_preflight.py)，需要 Python 3.10+。使用当前版本的原包和已缓存的官方加载器 ZIP。无需构建、解压到磁盘或启动游戏。

~~~powershell
python -B eng/release_preflight.py
~~~

默认读取 `.artifacts/dist/` 内[项目版本](../Directory.Build.props)对应的唯一完整包及同目录 `SHA256SUMS.txt`，另读 `.deps/` 内固定版本的 BepInEx 原包。有独立保存的文件时，可指定现有路径。

~~~powershell
python -B eng/release_preflight.py $package --manifest $manifest --loader $loader
~~~

`$package` 为保留原名的完整 ZIP，`$manifest` 为可信的单行清单，`$loader` 为官方 Windows x64 加载器 ZIP。已从可信渠道得到本批摘要时，可用 `--sha256 $digest` 替代 `--manifest $manifest`。如果包和清单来自同一未经核实的来源，比对成功也无法确认出处。

- 返回 0 表示本地文件检查通过。工具只向终端报告结果，同时列出许可文件、Thunderstore 根文件和平台人工复核事项。不会登录、下载、打包、安装或提交文件。
- 返回 1 时按首个错误核对输入，保留原件。返回 2 表示命令参数有误。工具只识别当前朋友包，要求路径、时间戳、普通文件属性和压缩方式符合[现有打包脚本](../eng/package.py)。本地读取上限为每个 ZIP 64 MiB，朋友包展开总量同限。
- 逐字节比对已锁定的加载器。v40 起另从完整包内读取 UnityDoorstop 源码归档并核对随附声明，无需外部源码缓存。对自有文件检查常见本机路径、插件标记和中英安装说明的版本。只能识别部分误装与隐私风险，仍需检查素材权利、真实程序集、联机行为和平台规则。

## 已查的朋友局文件

已交付的内部测试包 `RatLab-v41-WithMaps.zip`，六插件 0.0.41，1,326,930 字节。[v41 构建记录](verification.md#v41-内部候选)列出本批摘要与验收范围。上一份 [v40](verification.md#v40-朋友局候选) 仍单独存档，1,323,967 字节。各批的 38 项包括加载器的 22 个文件、六个插件、八份文档、第三方声明和固定版本 UnityDoorstop 源码包。两种公开渠道仍需各自复核，具体见下文。

### v39 旧样本

`RatLab-v39-WithMaps.zip`，六插件 0.0.39，1,206,552 字节。SHA-256 与[该批验证记录](verification.md#v39-关笼压力和真实镜头警觉)及本地清单一致。

- [x] ZIP 的 36 项路径唯一、CRC 通过。22 项与锁定的 BepInEx Windows x64 原包逐字节相同，其中 `changelog.txt` 改放 `RatLab-Docs/BepInEx-changelog.txt`。另有六个 Rat Lab DLL 和八份资料。未见额外游戏文件、练习房、探针、配置、玩家地图或内嵌压缩包。
- [ ] v39 原包未附独立的第三方许可文件。样本内也未检出常见编码的 MIT 授权原文或 LGPL 标题。Thunderstore 要求的根级 `README.md`、`manifest.json`、`icon.png` 均缺。包内中英文指南按含加载器的完整包编写，不能直接用于管理器或外置依赖版。
- [ ] 把最终提交、未提交差异或源码快照、各平台包 SHA-256 和版本逐一对上，补齐[变更记录](../CHANGELOG.md)与[验证记录](verification.md)。构建时按[打包入口](../eng/package.ps1)运行 `./eng/package.ps1`，默认含地图。朋友局旧包保留原样。

## 先由作者决定

- [ ] 确定公开署名、维护人、平台账号与反馈入口。`RatLab contributors` 只是程序集署名。核对贡献者对代码、地图、文字、译文、图标和演示素材的授权。仓库未列明项目许可证，需决定允许的使用、转载、修改、分叉和源码公开范围，单独确认是否接受平台审阅源码。不要把加载器的 MIT 许可套给 Rat Lab。
- [ ] 复核游戏适用条款和 [Steam 订户协议第 2.G、4.B 节](https://store.steampowered.com/subscriber_agreement/?l=english)（2026-09-10 修订）对改动、分发、执行过程和多人公平性的限制。本次未查到 Sokpop 对 Rat Lab 联机改动及宣传素材的明确公开授权。其他作者上架过同类模组不能代替本项目的授权依据。
- [ ] 标明“Rat Lab 是适用于 Rat Game 的非官方模组，与 Sokpop Collective 及 Valve 无隶属或背书关系”。以自制标识为主，游戏名仅用于说明兼容性。对照 [Steam 品牌规范](https://partner.steamgames.com/doc/marketing/branding?l=english&language=english)，未经许可不挪用游戏封面、角色图、官方标识和宣传图。实机截图先核实用途和授权，再遮挡昵称、房间号及其他身份信息。
- [ ] 对照[提交规则](https://help.nexusmods.com/article/28-file-submission-guidelines)和 [Thunderstore 全站规则](https://wiki.thunderstore.io/moderation/global-rules)，只装入有权分发的内容。排除游戏程序、`Rat Game_Data/`、`Assembly-CSharp.dll`、Unity 或游戏依赖程序集、解包素材、反编译源码、备份、玩家配置、日志和测试工具。地图只交付自有逻辑与布局，由玩家本机加载原版资源。
- [ ] 决定是否另做面向平台的六插件包。**建议玩家或管理器从上游安装 BepInEx**，两个平台各自声明依赖，六个 DLL 沿用同一批。若继续随包交付加载器，先完成下节复核。加载器再分发条件也适用于分享给朋友的副本。

## 随包交付加载器时

**v40 起，仍只打一个朋友局完整包。** [打包脚本](../eng/package.py)在 `RatLab-Docs/` 内增加下列两项。v39 原包保持原样。声明只涉及列出的加载器组件，项目本身的许可和公开分享范围仍待作者确认。

| 随附文件 | 来源与验证 |
| --- | --- |
| `THIRD-PARTY-NOTICES.txt` | 按[来源清单](../notices/sources.json)核对组件版本、对应 DLL、原始链接与每份原文的 SHA-256，逐份保留原文并汇总一次。2026-12-30 复核了六份文本 |
| `UnityDoorstop-4.5.0-source.zip` | [官方标签源码](https://codeload.github.com/NeighTools/UnityDoorstop/zip/refs/tags/v4.5.0)，SHA-256 为 `7f0c963104aa08bf5fefef8ff85e7fecd8306838f5af3101487d9db4e9188d63`。核对加载器标记、归档提交、唯一根目录 `UnityDoorstop-4.5.0/`、构建脚本与内部 `LICENSE`。归档保持原样，游玩无需解压或运行 |

按[离线或联网准备步骤](maintenance.md#本地打包)获取以上输入。源码归档的版本和内容核对不包含从源码复现 `winhttp.dll`，也不构成法律或平台审核结论。Nexus Mods [拒收嵌套归档](https://help.nexusmods.com/article/117-file-scan-statuses)，不要把这一完整包直接作为公开包提交。公开版若改用外置加载器，需单独复查依赖和安装说明。

1. [BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) 本体采用 [MIT](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/LICENSE)。允许再分发，须保留版权和许可声明。随包收录完整原文，包括 `Copyright (c) 2018 Bepis`。变更记录和哈希不能替代许可。
2. 按[固定版本依赖](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx/BepInEx.csproj)和[子模块](https://github.com/BepInEx/BepInEx/tree/v5.4.23.5/submodules)逐件核对二进制与内含代码。分别收录 [BepInEx.Harmony 与互操作库](https://github.com/BepInEx/BepInEx.Harmony/blob/d4cdcb4cdeac14a0b77012165f5f5a9f5032a9fa/LICENSE)、[HarmonyX 2.9.0](https://raw.githubusercontent.com/BepInEx/HarmonyX/v2.9.0/LICENSE)、[Mono.Cecil 0.10.4](https://raw.githubusercontent.com/jbevain/cecil/0.10.4/LICENSE.txt) 和 [MonoMod 22.1.29.1](https://raw.githubusercontent.com/MonoMod/MonoMod/v22.01.29.01/LICENSE) 的版权和许可声明。重新打包后更新归档校验与安装清单。
3. 样本的 `.doorstop_version` 为 4.5.0。[上游构建脚本](https://raw.githubusercontent.com/BepInEx/BepInEx/v5.4.23.5/build.cake)将该版 UnityDoorstop 的 `winhttp.dll` 放在游戏根目录。按 [LGPL 2.1 第 1、2、4 条](https://raw.githubusercontent.com/NeighTools/UnityDoorstop/v4.5.0/LICENSE)保留许可与声明，提供该库完整、对应、机器可读的源码及所需构建脚本。若在线提供二进制，可在同一分发位置提供等效的源码获取方式。不能只凭外站首页链接判定已满足。改库或链接进其他程序时再核对第 5、6 条。这里涉及的是该库，不能据此推断要公开全部 Rat Lab 源码。

## Nexus Mods

- [ ] 作者和上传者分别核实，代发留存授权。参考[作者授权核验](https://help.nexusmods.com/article/104-how-can-i-add-a-new-game-to-nexus-mods)（2026-12-22 更新）。由权利人确认接受[服务条款第 22、24 节](https://help.nexusmods.com/article/18-terms-of-service)（2026-05-12 更新）。上传内容按非保密处理，平台及合作方获得永久、可转让的使用权，相关授权无法事后撤回，站方无义务应要求删除。
- [ ] [文件提交规则](https://help.nexusmods.com/article/28-file-submission-guidelines)（2026-11-22 更新）禁止干扰持续性多人环境和非必要的互联网收发，自动更新不算必要。依赖收发信息的工具或应用，站方要求联系工作人员、说明用途并提供源码。Rat Lab 使用游戏内联机通道，需确认该条适用范围和审阅方式。获准联系后可向 `support@nexusmods.com` 说明下方数据流。未经许可不发源码。站方可在疑虑未消除时拒绝托管。
- [ ] 按 [AI 披露与授权政策](https://help.nexusmods.com/article/180-ai-policy-changes-2026)（2026-11-29 更新），**新上传立即填完披露、AI 使用与训练、分叉权限**。2027-01-02 是过渡期结束日。逐项核对代码、界面、翻译和素材。主体由 AI 生成选 `AI-Generated Content`，页面文案或宣传图使用生成式 AI 另标 `AI Media`。仅人工主导且有限辅助时选 `AI Assisted`，在主页列工具、保留的产出和人工开发证据。正文列衍生素材完整作者链和来源链接。更新时复核变化。
- [ ] 选择 Rat Game 分区和真实类别，写清适配版本、依赖、安装方式、已知问题和更新说明。若采用外置依赖，主 ZIP 保留 `BepInEx/plugins/` 六个 DLL 和适配过的说明，在依赖栏与正文给出上游 Windows x64 文件名和链接。仅在通过实测后标明支持管理器。
- [ ] 只上架可公开使用的有效文件，禁止占位或私发。采用普通 ZIP，无密码、无嵌套归档。待[扫描放行](https://help.nexusmods.com/article/117-file-scan-statuses)（2026-10-19 更新）后再公告。后续按[作者指南](https://help.nexusmods.com/article/136-best-practices-for-mod-authors)维护原页面和最新文件。

## Thunderstore

- [ ] 按[首次投稿指南](https://wiki.thunderstore.io/mods/your-first-upload)确定账号、Team、维护成员和长期包名。个人作者也要选 Team，团队名不可改。选 Rat Game 分区，复核 `Mods` 类别及社区附加规则。若有 AI 生成代码或素材且当地提供 `AI Generated`，按[全站规则](https://wiki.thunderstore.io/moderation/global-rules)勾选。仅说明或图标通常不强制。每版核对内容分级。避免混淆代码、远程执行下载代码和自行更新。
- [ ] 依[包格式](https://wiki.thunderstore.io/mods/creating-a-package)和 [BepInEx 目录规则](https://wiki.thunderstore.io/mods/packaging-your-mods)准备单层 ZIP，文件名区分大小写，不要外包一层目录。根级放 256×256 的 `icon.png`、UTF-8 的 `README.md` 和 `manifest.json`，可附 `CHANGELOG.md` 与许可文件。六个 DLL 放 `BepInEx/plugins/`。不要塞入朋友局 ZIP、加载器、预置配置和试验工具。管理器可能改变自建目录位置，说明页须能独立阅读，不依赖仓库相对链接。
- [ ] 清单包含 `name`（可选名 `RatLab`，限英文字母、数字、下划线，最长 128 字符）、`version_number`（三段数字，无 v 或后缀）、`description`（最多 250 字符）、`website_url`（可填空字符串）和 `dependencies`（字符串数组）。作者身份由 Team 指定。
- [ ] 候选依赖为 `BepInEx-BepInExPack-5.4.2305`。[上游团队的通用包页](https://thunderstore.io/c/lethal-company/p/BepInEx/BepInExPack/)说明该版本对应 Windows x64 5.4.23.5，另有控制台和日志预设。该页属于其他游戏。先在 [Rat Game 分区的依赖页](https://thunderstore.io/c/rat-game/p/BepInEx/BepInExPack/)核实可用性，再以实际安装版本验收。未核实前不承诺自动安装。
- [ ] 获准分享页面材料后，选定 Team 做[清单校验](https://thunderstore.io/tools/manifest-v1-validator/)和[页面预览](https://thunderstore.io/tools/markdown-preview/)。在空白配置档用 `Import local mod` 导入最终 ZIP，确认启动、文件落点和配置生效。另验正常安装时的依赖解析。未测试或无法工作的 AI 模组禁止发布。
- [ ] [更新](https://wiki.thunderstore.io/mods/updating-a-package)沿用 Team 与包名，递增版本。页面 README 和变更记录可编辑，已发 ZIP 不能原位替换。即使[弃用](https://wiki.thunderstore.io/moderation/removing-a-package)，仍可能被当作依赖下载。

## 玩家页与验收

1. **首屏**　中英文写明非官方试验版、支持的系统、游戏 Build、插件与加载器版本、联机限制和反馈渠道。推荐全员知情同意的好友房，全部使用同批 API、Config、QoL、Advanced、MapLoader、Rooms。大厅按 F8 核对各端，再由房主启用玩法。新配置的职业与任务均关闭。[语言说明](localization.md)列出回退行为。
2. **联机说明**　即使职业与任务关闭，[大厅](protocol.md#大厅同步)仍通过游戏连接上报 Rat Lab 模块 ID 和版本。房主向已上报成员同步网络编号、清单与房规。[QoL](../src/RatLab.QoL/RoomSize.cs)可调 Steam 大厅容量。按[玩法](protocol.md)同步角色、操作、进度、瞄准射线、决斗与放逐状态。侦察警觉传身体编号、时间和可见标记，不传屏幕图像。选择房主自带图时同步经校验的布局字节，客机在内存接收。
3. **手动安装与升级**　全员退出，先备份 Rat Lab 插件和配置到游戏目录外，移出重复 DLL 和旧版独立人数插件。朋友局完整包按[中文说明](install.txt)或[英文说明](install.en.md)安装。若另发外置依赖版，先按[上游安装指南](https://docs.bepinex.dev/v5.4.21/articles/user_guide/installation/index.html)核对或安装指定的 BepInEx 5 Windows x64，将插件包的 `BepInEx/` 合并到 `Rat Game.exe` 同层。保护其他插件与已配置的加载器，避免同时手装与管理器安装。
4. **停用与回退**　手装时退出游戏，移走六个 DLL，按需移出 Rat Lab 专用资料。管理器安装时在对应配置档停用或卸载整包，核对没有遗留手装副本。保留共享加载器、其他模组、配置和自制图。房主地图位置按[当前 BepInEx 配置根目录](../extensions/RatLab.Rooms/RoomSync.cs)下的 `RatLab/Layouts/Practice.room` 查找。回退时整套恢复旧版和需要的配置。移除 Rat Lab 不会撤销其他独立人数补丁。
5. **复验与反馈**　获准实测后，按[分层验证](maintenance.md#分层验证)分别记录新装、升级、停用、回退和中英文主客互换。核对全员六个 DLL 各一份及实际摘要。用[待办](todo.md)跟踪未覆盖项，同机验证没有覆盖跨电脑 Steam 和满房稳定性。反馈收集 Build、模组版本、语言、主客身份、复现步骤与脱敏日志片段，避免公开完整日志、玩家编号和本机路径。

若还要在 [Sokpop Discord](https://discord.com/invite/Ye3HrWW)分享，先读[社区准则](https://discord.com/guidelines)和服务器置顶，核对频道、AI、外链与附件要求。平台发布、联系站方、提供源码和社群公告分别确认授权，记录实际发布日期、链接和对应文件摘要。
