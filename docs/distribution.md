# Rat Lab 公开分发前检查清单

按[房主的决定](decisions.md#发布和权限)，从 v58 起，交给玩家的每批新内测包都在单独的打包分支升号并更新说明，原包转发沿用原号。已交付批次见[验证记录](verification.md#首发前的内测交付)。首发线获准后才改为 `1.0.0`，按[发布步骤](#公开那天一次做完)重新打包和验收。目标为 [Sokpop Collective 的 Rat Game](https://store.steampowered.com/app/3347910/Rat_Game/)（Steam 3347910）Windows x64，游戏基线为 Build 27255890。

**旧版记录见 [v55 候选一](verification.md#v55-发布候选检查)。** 2026-12-31 的源码修订 `a7b9c2d` 对应三份本地归档。朋友包 39 项、Nexus 8 项、Thunderstore 10 项。六插件与 MIT 许可一致，平台包已做文件夹级新装、覆盖、卸载、回退和重装模拟。跨电脑 Steam、管理器配置档和平台审核仍待核对。未登录或上传。

2026-12-31 复核两站的公开规则。游戏分区与加载器查询记录见下文。正式提交前再次检查版本、规则、材料及授权。

| 发布去向 | 包名和结构示例（开发线 `0.0.57`） | 发布前还缺什么 |
| --- | --- | --- |
| [Nexus Mods · Rat Game](https://www.nexusmods.com/games/ratgame) | `RatLab-v57-Nexus.zip`，根目录 `README.md`、`LICENSE` 和 `BepInEx/plugins/` 下五个 DLL，共 7 项 | 确认发布权、联网审核适用范围、AI 披露与权限，验证独立安装和升级。Vortex 未实测 |
| [Thunderstore · Rat Game](https://thunderstore.io/c/rat-game/) | `RatLab-v57-Thunderstore.zip`，根目录 `README.md`、`LICENSE`、`manifest.json`、`icon.png` 和 `plugins/` 下五个 DLL，共 9 项 | 确认发布权和 Team，核对分类、图标和清单。须在干净配置档实测候选 ZIP 与依赖安装 |
| GitHub Releases | 只上传 `RatLab-v57-WithMaps.zip` 和单行校验清单 `SHA256SUMS.txt`。ZIP 内共 30 项，包括加载器 22 项、五插件、项目许可、第三方声明和 UnityDoorstop 源码 ZIP | 核对[随包交付的加载器](#随包交付加载器时)。只放 GitHub，嵌套源码 ZIP 会被 Nexus 拒收，根目录也不符合 Thunderstore 格式 |

玩家在仓库查阅[中英文指南](localization.md)。地图开发资料、编辑器和示例图纸留在源码仓库，不列入玩家下载附件。离线核对页随本地打包生成，留在 `.artifacts/guide/`。覆盖升级可能保留旧版资料，交付时请提供同版说明并提醒玩家另行归档旧文件。

两份平台包计划使用 **BepInEx 5.4.23.5 Windows x64** 作为外部依赖。文件名只说明用途，不能证明已经过平台审核。不要把朋友包、练习插件、[测试房](../extensions/TestRoom/README.md)、测试工具、配置、日志、游戏程序集或提取的原版素材追加进去。地图由玩家本机加载游戏资源。

## 先由作者决定

- [x] 项目署名为 **TNTcraft (@TNTcraftHIM)**。项目自有代码与随附文档采用 [MIT](../LICENSE)，打包脚本将完整声明放入平台包根目录 `LICENSE` 和朋友包 `RatLab-Docs/LICENSE.txt`。许可条款可对照 [Open Source Initiative](https://opensource.org/license/mit)。
- [ ] 确认两个平台的上传账号、维护权限和反馈渠道。分别记录发布授权和可供审核的源码范围。玩家说明已经链接 GitHub 的 Releases 和 Issues，仓库公开前这些链接打不开。日志只收脱敏片段。
- [ ] 核对代码、文字、译文、地图、图标与演示素材的作者和授权记录，确认允许使用、转载、修改和分叉的范围。项目许可不改变原游戏、加载器或其他上游组件的权利。若使用他人作品，保留许可、作者链和来源链接。
- [ ] 按 [Steam 订户协议第 2.G、4.B 节](https://store.steampowered.com/subscriber_agreement/?l=english)和游戏适用条款核对修改、分发及多人公平性。未找到 Sokpop 明确许可本模组的公开声明。必要时经授权通过 [Sokpop 联系入口](https://sokpop.co/faq/)询问。其他模组的页面不能证明 Rat Lab 获准发布。
- [ ] 玩家页写明非官方、与 Sokpop Collective 和 Valve 无隶属或背书关系。宣传优先用自有图标。复核截图、商标和[平台标识的使用范围](https://partner.steamgames.com/doc/marketing/branding?l=english&language=english)，遮挡昵称、房间号和账号信息。

**AI 与素材来源。** 生成式 AI 参与了代码、界面、翻译、文档和宣传设计。两份平台说明由 OpenAI Codex 和 Claude 协助编写。四张餐厅布局改编自 Antigravity 参与制作的原型。发布前可对照提交 `5659488` 核对布局来源、`edb0e19` 核对说明修改。字标、图标和 21 个[职业图标](../guide/roles)由项目用矢量路径绘制，字形自绘，配色与描边参照原作标题。原稿是 [SVG 字标](../release/wordmark.svg)和 [SVG 图标](../release/icon.svg)，未引用游戏截图、外部图片或字体。Thunderstore 计划使用 [256×256 图标](../release/icon.png)。美术草图用 OpenAI 的图像生成功能探索了光束构图、老鼠抱奶酪的动作和餐厅背景。成图沿用 Claude 协助绘制的矢量原稿与字标，由 Codex 调整造型、构图和三个版式。图像生成阶段的位图未嵌入 SVG。提交时按实际使用的素材和页面文字披露 AI 参与。

### 宣传图

四张图使用同一只手电烧瓶。封面与社交分享预览图使用[双行字标](../release/wordmark-stack.svg)，横幅和竖版使用[单行字标](../release/wordmark-line.svg)；社交分享预览图四周保留 ≥ 40 px 安全边距以适配 GitHub Social Preview。插画里已有一只完整烧瓶，标题保留普通的 A。平台包沿用独立的小图标，不附带以下宣传图。

| 用途 | 发布图 | 可缩放原稿 |
| --- | --- | --- |
| 仓库首页与横向封面 | [1600 × 900](../release/cover.jpg) | [封面 SVG](../release/cover.svg) |
| 2∶1 社交分享预览 | [1280 × 640](../release/social.jpg) | [社交预览 SVG](../release/social.svg) |
| 3∶1 横幅 | [1920 × 640](../release/banner.jpg) | [横幅 SVG](../release/banner.svg) |
| 2∶3 竖版海报 | [1200 × 1800](../release/poster.jpg) | [海报 SVG](../release/poster.svg) |

调整构图时编辑[排版脚本](../eng/draw-promos.cjs)，在仓库根目录运行 `node eng/draw-promos.cjs`。只核对 SVG 时追加 `--check`。重新导出同尺寸 JPEG 后，在桌面和缩略图两种尺寸看一遍文字、鼠尾与烧瓶底边。平台若要裁切，先在上传页核对实际安全区。

## 本地候选包

[平台打包脚本](../eng/platform_packages.py)读取 `.artifacts/dist/` 里对应源码版本的朋友包。它先核验归档，再取出五个 DLL。[Nexus 说明](../release/NEXUS.md)与 [Thunderstore 说明](../release/README.md)分别用作各自 ZIP 根目录的 `README.md`。两份说明直接面向拿到文件的玩家。[GitHub Release 正文](../release/GITHUB.md)不进任何包。准备候选时核对平台标题、ZIP 名、插件和加载器版本、手动安装目录。构建和验证状态另记在[验证记录](verification.md)。

备好同批完整包和加载器缓存。从验收记录取得完整包的 SHA-256，生成和复核都用这一份摘要。只做本地库存核对时可省略 `--sha256`，此时读取同目录的单行清单。

~~~powershell
$verified = Read-Host '输入本批完整包的 SHA-256'
python -B eng/platform_packages.py --sha256 $verified
if ($LASTEXITCODE) { throw '生成平台包失败。' }
python -B eng/platform_packages.py --check --sha256 $verified
if ($LASTEXITCODE) { throw '平台包或清单不符。' }
~~~

- [ ] 核对 `.artifacts/platform-packages/` 中的两个 ZIP 及该目录自己的 `SHA256SUMS.txt`。该清单只列两份候选，不能拿朋友包的摘要核对平台包。没有当前输入时先按[本地打包](maintenance.md#本地打包)准备，保留旧版归档。
- [ ] 核对两份 ZIP 根目录和文件名大小写。打开后应直接看到说明和插件目录。五个 `RatLab.*.dll` 分别为 API、Config、QoL、Advanced、Rooms，内容须与来源包逐一相同。说明写清依赖和各自的安装路径。离线核对页能核对同批五个 DLL，其整包选项只识别朋友包。
- [ ] 用上版副本演练升级。退出游戏，检查 `BepInEx/plugins/` 和子目录。把旧版 Rat Lab 插件（包括 `RatLab.MapLoader.dll`）移到游戏目录外备份，再装本版五个插件。覆盖解压不会移走旧文件。用离线核对页选中旧 DLL 时应有中英文清理提示，重新选齐五件后再检查启动日志。
- [ ] 将源码修订、未提交差异、三份归档各自的 SHA-256、实测环境和未覆盖项写入[验证记录](verification.md)，补齐[变更记录](../CHANGELOG.md)。即使本地预检全过，两站仍须分别完成实测和人工确认。

## Nexus Mods

[Rat Game Public Matchmaking](https://www.nexusmods.com/ratgame/mods/5?tab=description)介绍了联机房间和单独安装 BepInEx 5.4.23.5 的做法。[Rat Game Overhaul](https://www.nexusmods.com/ratgame/mods/9?tab=description)要求主客机都装。这些页面可作说明参考。与两者同时加载的兼容性和本项目的审核结果仍未确认。

1. **先核对联网规则。** [文件提交规则](https://help.nexusmods.com/article/28-file-submission-guidelines)禁止干扰持续性多人环境的文件，也限制非必要的互联网收发。对依赖收发数据或文件的工具和应用，规则要求联系站方、说明必要性并提供源码。Rat Lab 走游戏连接，尚未确认站方对此类联机插件的具体审核要求。获准联系站方后，向 `support@nexusmods.com` 说明[联机数据流](#玩家页与验收)，询问是否需要源码和交付方式。未取得相应授权前不发送源码。
2. **核对授权范围。** [服务条款第 22、24 节](https://help.nexusmods.com/article/18-terms-of-service)将上传内容视为非保密。上传者保有原有权利，同时向平台及合作方授予永久、可转让的使用权。平台授权无法事后撤回，也不保证按作者要求删除内容。权利人应在上传前确认接受条款。
3. **新上传立即披露。** [AI 政策第 1、2、4、5 节](https://help.nexusmods.com/article/180-ai-policy-changes-2026)明确，2027-01-02 是过渡期结束日，新上传不能等到那天再补填。核对生成式工具参与的代码、界面、译文、素材和页面文字。填写 AI 使用与训练、分叉和并行版本权限。按实际权利选择，`Ask Me` 要求事先书面同意。衍生作品在主描述列出作者链和直接来源。更新时复查变化。

| 内容 | 发布页核对 |
| --- | --- |
| 核心代码、界面、翻译或其他主要内容由 AI 生成 | 标明 `AI-Generated Content`。按成品和开发记录判断，不能仅凭有人审阅就降为辅助 |
| 生成或增强的宣传图、缩略图、视频或页面文案 | 核对 `AI Media`。若将 AI 生成的介绍贴到页面，也要披露 |
| 人工主导，仅有限辅助 | 使用 `AI Assisted` 时在主描述列工具、保留了哪些输出、人工设计和版本历史证据，准备解释实现 |

- [ ] 在 Rat Game 分区按实际功能选类别与标签。正文和依赖栏链接 [BepInEx 官方发布页](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)，指定 `BepInEx_win_x64_5.4.23.5.zip`。不要承诺未测的管理器支持、跨机稳定性或提帧幅度。
- [ ] 按[文件扫描规则](https://help.nexusmods.com/article/117-file-scan-statuses)检查 ZIP 无密码、无嵌套归档。只提交可公开使用的有效文件，不用占位页或受限私发。获准上传后确认扫描和页面状态，再公告下载链接。若文件被隔离，保留原件和页面链接，经授权向站方申请复核。更新按[作者指南](https://help.nexusmods.com/article/136-best-practices-for-mod-authors)维护原页面。

### 联机审核询问草稿

以下英文草稿供作者复核，尚未发送。回复需要源码时先确认可提交的范围，排除游戏源码、第三方未获授权的文件和本机数据。

> We are preparing Rat Lab, an unofficial BepInEx mod for Rat Game intended for private sessions where everyone agrees to use the same build. It adjusts the Steam lobby capacity and uses the game connection to exchange plugin versions, lobby settings, player actions and the selected restaurant layout and seed. Even with custom roles and tasks off, the lobby still exchanges version and settings data. Does this use of in-game networking require a source review under your File Submission Guidelines? If so, which files and submission method should we use?

## Thunderstore

**社区标识为 `rat-game`。** [官方游戏配置](https://raw.githubusercontent.com/thunderstore-io/ecosystem-schema/master/games/data/rat-game.yml)记录了 Steam 3347910、`Rat Game.exe`、BepInEx 和默认安装目录 `BepInEx/plugins`，并将 `BepInEx-BepInExPack` 列为自动收录包。配置中的 `RatGame` 是管理器内部标识。选择社区时用 [Rat Game 分区](https://thunderstore.io/c/rat-game/)。

**本区依赖记录。** 2026-12-30，[分区包列表](https://thunderstore.io/c/rat-game/api/v1/package/)列出 `BepInEx-BepInExPack-5.4.2305`，版本启用、包未弃用。[分区依赖页](https://thunderstore.io/c/rat-game/p/BepInEx/BepInExPack/)标明它基于 `BepInEx_win_x64_5.4.23.5.zip`，另带控制台与日志预设。发布前重查 `is_active` 为 `true` 且 `is_deprecated` 为 `false`，再验证实际安装。

- [ ] 按[首次投稿指南](https://wiki.thunderstore.io/mods/your-first-upload)确认 Team、维护成员和长期包名。个人作者也需要 Team，团队名不可改。尚未核验任何账号或 Team 的权限。
- [ ] 核对[包格式](https://wiki.thunderstore.io/mods/creating-a-package)。根目录为 256×256 PNG 的 `icon.png`、UTF-8 `README.md`、UTF-8 `manifest.json`。五个 DLL 在 `plugins/`。[BepInEx 打包规则](https://wiki.thunderstore.io/mods/packaging-your-mods)允许省略 `BepInEx/` 前缀，该游戏按配置将插件跟踪到子目录。手装时同样只将五个 DLL 放到 `BepInEx/plugins/` 下。
- [ ] 清单的 `version_number` 须与[项目版本](../Directory.Build.props)一致，首发为 `1.0.0`。核对 `name` = `RatLab`、`website_url` = 空字符串、`dependencies` = `["BepInEx-BepInExPack-5.4.2305"]`。核对 `description` 与实物一致，最多 250 字符。名称限英文字母、数字和下划线，最多 128 字符。版本只填三段数字。获准向站点提交材料后，用[清单校验器](https://thunderstore.io/tools/manifest-v1-validator/)和[说明预览](https://thunderstore.io/tools/markdown-preview/)复核。
- [ ] 选 `Mods`。按前述 AI 使用记录核对 `AI Generated` 分类。含 AI 生成代码或资源时按[全站规则](https://wiki.thunderstore.io/moderation/global-rules)加选。仅 README 或图标通常不强制，仍应核对最终包所含代码和其他素材。未测试或不能工作的 AI 模组禁止上传。排除混淆代码、下载执行外部代码、自更新、暗中收集用户信息和开发用文件。每版核对内容分级及[投稿页](https://thunderstore.io/package/create/)显示的社区附加规则。
- [ ] 在干净配置档用 **Import local mod** 导入最终 ZIP，核对插件位置、加载器、启动日志、F8 和实际房规。区分本地导入、手装依赖、从平台按清单自动装依赖三种结果。若只有手工装依赖才能运行，记录限制，不能声称自动安装已通过。
- [ ] [更新](https://wiki.thunderstore.io/mods/updating-a-package)沿用 Team 和包名，版本号递增。已发版本除 README 与变更记录外不能原位替换。即使[弃用](https://wiki.thunderstore.io/moderation/removing-a-package)，仍可能作为依赖下载。

## 公开那天一次做完

房主点头后再开始，按顺序做。先在主仓库根目录核对 **PowerShell 7** 和 GitHub CLI，确认 `gh` 支持 `assets[].digest` 并已用 `TNTcraftHIM` 登录。离线准备归档时，按[本地打包](maintenance.md#本地打包)运行 `./eng/prepare.ps1 -ForPackage -Offline`。`-Archive` 和 `-DoorstopArchive` 只传给准备脚本，打包用 `./eng/package.ps1 -Offline`。

~~~powershell
pwsh --version; gh --version; gh auth status
~~~

先用 `gh repo view TNTcraftHIM/RatLab --json visibility` 确认仓库仍为私有。第 1～6 步在私有仓库完成。**第 7 步把仓库公开，之后被人下载走的东西收不回来。**

1. [ ] **切换首发版本并填好最后的文字。**
   - 获准后按[版本变更与回退](maintenance.md#版本变更与回退)把 `Directory.Build.props` 的 `Version` 改为 `1.0.0`，并更新 `PackageTimestamp`。同步两版首页、中英文安装指南、地图指南、三份发布说明、变更记录和测试里的包名、插件版本与[联机频道](protocol.md)。首发时大厅仍用 `ratlab.lobby.4`，进阶对局用 `ratlab.advanced.1.0.0`，地图用 `ratlab.rooms.7.1.0.0`。首发完整包名为 `RatLab-v1.0.0-WithMaps.zip`。状态页先记为待发布，公开后再补实际日期和链接。
   - 把 [Release 正文](../release/GITHUB.md)开头的「待填」换成与实际记录相符的中英文说明，实测过的场次注明构建与人数。若只测过开发包，保留它的版本，首发包另记「未验证」。再对照本批记录核对其他页面，保留旧版实测原文。

     | 结果 | 填什么 |
     | --- | --- |
     | 本批没有跨电脑完整局记录 | 「**尚未验证本批次在不同电脑之间经 Steam 打完一局。**」和 "**A full Steam round on separate PCs has not yet been verified for this build.**" |
     | 本批打完过一局 | 「**已在不同电脑之间经 Steam 打完过一局**，N 人。」和 "**One full round has been played between different PCs over Steam**, with N players." N 填实际人数 |

     ~~~powershell
     git grep -nE "待填|TO FILL IN" -- release
     git grep -nE "跨电脑|不同电脑|两台电脑|跨机|异地|different PCs|two-PC|two PCs" -- CHANGELOG.md README.md README.zh-CN.md release docs/install.md docs/install.en.md docs/first-night.md docs/modding.md docs/modding.en.md docs/status.md docs/verification.md docs/guide extensions/RatLab.Rooms/README.md
     git grep -nE "v[0-9]{2,}|0[.]0[.][0-9]+|尚未公开|等项目公开|repository is public|内测|朋友局|发布候选|朋友局候选|下一版|首发前|Pre-release builds" -- CHANGELOG.md README.md README.zh-CN.md release docs/status.md docs/install.md docs/install.en.md docs/first-night.md docs/guide docs/maintenance.md docs/compatibility.md docs/design.md docs/localization.md docs/modding.md docs/modding.en.md docs/api.md docs/architecture.md docs/hooks.md docs/playtest.md docs/protocol.md extensions examples guide tests
     ~~~

     将[首发集成分支](status.md)合进 `review/next`，提交第 1 步的改动，再进入第 2 步。保留内测打包分支的独立版本记录。
   - 第一条应无输出。逐条核对其余结果，只更新首发要用的内容，保留历史批次的版本、摘要和回查链接。确认第 1 步的改动已提交，工作树干净。
   - 撤回：能，改回来就行。
2. [ ] **打包并提交记录。** 平台说明会装进两个平台包，所以排在第 1 步后面。
   - 按[本地打包](maintenance.md#本地打包)出完整包并实测一局，记录提交号和 SHA-256。按[本地候选包](#本地候选包)生成并复核两站包。若 D7 改了 Thunderstore 包名，先同步清单、说明和示例依赖。改动包内文件后，重新生成受影响的包并复核。
   - 确认 `python -B eng/release_preflight.py --sha256 $verified` 通过。把三份归档摘要写入[验证记录](verification.md)，补齐[变更记录](../CHANGELOG.md)，将第 1～2 步提交推送到 `origin/review/next`。
   - 撤回：能，重新打一份并更新提交。
3. [ ] **合进 `main`。** GitHub 首页显示 `main`，不合的话别人看到的是旧说明。
   - 做：先确认 `origin/review/next` 已包含第 1～2 步的提交并通过 `python -B eng/verify.py`，再快进推送到 `main`。

     ~~~powershell
     git fetch origin
     git log -n 3 --oneline origin/review/next
     git merge-base --is-ancestor origin/main origin/review/next
     if ($LASTEXITCODE -ne 0) { throw '无法快进 main，先核对两条分支。' }
     git push origin origin/review/next:refs/heads/main
     ~~~
   - 确认：`origin/review/next` 包含第 1～2 步提交、`python -B eng/verify.py` 通过且祖先检查返回 0 才推。推完 `git rev-parse origin/main origin/review/next` 的两行相同。
   - 撤回：能，用 `git revert` 再推一次，不强推。
4. [ ] **查一遍要公开的历史并清理开发分支。** 公开后，所有分支、标签、提交说明和 Actions 日志谁都能看。
   - 做：先扫描差异、提交说明、作者邮箱、远程分支/标签和 Actions 记录；确认不需要公开的开发/代理分支在公开前删掉（已合进 `main` 的直接删，仍要留底的先确认没有私人信息）。

     ~~~powershell
     git fetch --prune origin
     git log --remotes -i --oneline -G 'gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|BEGIN [A-Z ]*PRIVATE KEY|[A-Za-z]:[\\/]Users[\\/][A-Za-z0-9]|192\.168\.[0-9]+\.[0-9]+'
     git log --remotes -i -E --oneline --grep 'gh[pousr]_|github_pat_|PRIVATE KEY|[A-Za-z]:[\\/]Users[\\/]|192\.168\.'
     git log --remotes --format='%an <%ae>%n%cn <%ce>' | Sort-Object -Unique
     git ls-remote --heads --tags origin
     gh run list -R TNTcraftHIM/RatLab -L 20
     # 逐条清理不打算公开的开发分支（不要删 main 或仍需保留的分支）：
     # git push origin --delete <分支名>
     ~~~
   - 确认：第二、三条没有输出。第四条只有 `users.noreply.github.com` 的地址。第五条里没有不想公开的分支或标签；第六条里没有含本机路径/密钥的公开日志。
   - 撤回：清理分支前只看不改；查到东西就停，先处理再公开。
5. [ ] **写好仓库的介绍。**
   - 做：运行下面的命令。再到 Settings → General → Social preview 上传[社交分享预览图](../release/social.jpg)（1280 × 640，2∶1，不会裁掉标题），别人贴链接时会显示这张图。

     ~~~powershell
     gh repo edit TNTcraftHIM/RatLab --description "Unofficial Rat Game mod. Roles for rats and chefs, new tasks and changed restaurants. Rat Game 非官方模组" --add-topic rat-game --add-topic bepinex --add-topic mod
     ~~~
   - 确认：仓库首页右上角的 About 显示新介绍和三个话题。
   - 撤回：能，随时改。
6. [ ] **建 Release。** 先存草稿，看过再发布。这时仓库还没公开，只有自己人看得到。
   - 只取第 2 步验收过的完整包和原始单行清单。平台包各自上传到对应站点。

     ~~~powershell
     . ./tests/RatLab.LocalPair/Release.ps1
     $version = Get-RatLabVersion
     if ($version -cne '1.0.0') { throw '首发须先切换到 1.0.0 并重新打包验收。' }
     $tag = "v$version"
     $name = Get-RatLabReleaseName $version
     $out = ".artifacts/github-release-$tag"
     New-Item -Path $out -ItemType Directory -ErrorAction Stop | Out-Null
     Copy-Item -LiteralPath ".artifacts/dist/$name", '.artifacts/dist/SHA256SUMS.txt' -Destination $out -ErrorAction Stop
     $bundle = Join-Path $out $name
     $manifest = Join-Path $out 'SHA256SUMS.txt'
     $verified = Read-Host '输入第 2 步验收记录里的完整包 SHA-256'
     python -B eng/release_preflight.py $bundle --sha256 $verified
     if ($LASTEXITCODE) { throw '完整包和验收记录不符。' }
     python -B eng/release_preflight.py $bundle --manifest $manifest
     if ($LASTEXITCODE) { throw '单行清单和完整包不符。' }
     Get-FileHash -LiteralPath $bundle,$manifest -Algorithm SHA256 -ErrorAction Stop | Format-List Path,Hash
     gh release create $tag $bundle $manifest -R TNTcraftHIM/RatLab --target main --title "Rat Lab $tag" --notes-file release/GITHUB.md --draft
     if ($LASTEXITCODE) { throw '未能创建发布草稿。' }
     gh release view $tag -R TNTcraftHIM/RatLab --json isDraft,assets --jq '.isDraft, (.assets[] | .digest, .name)'
     ~~~

     确认 `isDraft` 为 `true`，`assets` 只有完整 ZIP 和 `SHA256SUMS.txt` 两项。去掉 GitHub 返回的 `.digest` 中的 `sha256:` 前缀，分别与两份本地文件的摘要比较。完整包的摘要还须与第 2 步相同。确认无误后在同一 PowerShell 会话发布。别勾 Pre-release，勾了首页的下载链接会打不开。

     ~~~powershell
     gh release edit $tag -R TNTcraftHIM/RatLab --draft=false --latest
     ~~~
   - 发布后核对 `git ls-remote origin "refs/tags/$tag" refs/heads/main` 的两行指向同一提交。
   - 仓库公开前可以用 `gh release delete $tag -R TNTcraftHIM/RatLab --cleanup-tag --yes` 撤回，保留上次附件目录后另建空目录重试。公开后下载的副本收不回，修正须发新版本。
7. [ ] **把仓库改为公开。** 做之前再问房主一次。
   - 做：Settings → General → 最下面的 Danger Zone → Change visibility → Make public。或者运行下面的命令。

     ~~~powershell
     gh repo edit TNTcraftHIM/RatLab --visibility public --accept-visibility-change-consequences
     ~~~
   - 确认：`gh repo view TNTcraftHIM/RatLab --json visibility` 显示 `PUBLIC`。
   - 撤回：能改回私有，但已经被下载、复制（fork）的收不回，star 和关注会清空，见 [GitHub 的说明](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/managing-repository-settings/setting-repository-visibility)。
8. [ ] **用没登录的浏览器从首页点一遍。**
   - 做：开无痕窗口，打开 `https://github.com/TNTcraftHIM/RatLab`，中英文首页各看一遍。
   - 确认图能显示。安装说明、职业手册、地图手册和 Issues 能打开。下载完整包与单行清单，按[只读预检](#只读预检)核对。
   - 撤回：这一步只看不改。发现错字直接改 `main`，包有问题就按第 6 步的撤回处理。
9. [ ] **上架 Nexus Mods。** 先做完 [Nexus Mods](#nexus-mods)一节。联网规则要不要先问站方，由房主定。
   - 两站分别上传前，用 `Get-FileHash` 核对所选 ZIP 和第 2 步记录的对应站点摘要。
   - 在 [Rat Game 分区](https://www.nexusmods.com/games/ratgame)登录后新建模组页，上传第 2 步核验过的 `RatLab-v1.0.0-Nexus.zip`，写上 BepInEx 依赖，按实际情况披露 AI。
   - 确认：文件扫描通过，没登录的浏览器能打开页面。
   - 撤回：给平台的使用权收不回，站方也不保证按要求删除内容，见[服务条款第 22、24 节](https://help.nexusmods.com/article/18-terms-of-service)。
10. [ ] **上架 Thunderstore。** 先定 Team 名，见[项目状态](status.md#等房主决定)的 D7，并做完 [Thunderstore](#thunderstore)一节。
    - 在[投稿页](https://thunderstore.io/package/create/)登录，选 Team 和 Rat Game，分类选 `Mods` 和 `AI Generated`，上传第 2 步核验过的 `RatLab-v1.0.0-Thunderstore.zip`。在中英文模组作者指南中把 `TEAM_NOT_DECIDED` 与 `<团队名>` / `<team>` 换成实际 Team 名，按平台页面核对依赖字符串，并结清[项目状态](status.md#等房主决定)里的 D7。
    - 没登录的浏览器能打开页面，依赖里有 BepInExPack。`git grep -n "TEAM_NOT_DECIDED" -- docs/modding.md docs/modding.en.md` 应无输出。用管理器装一次，F8 里五个插件都是 `1.0.0`。
    - 撤回：基本不能。同一版本不能换文件，只能标为弃用。Team 名改不了。
11. [ ] **首页补上平台链接。** 哪个平台上架了就写哪个，没上架的不写。
    - 做：在两版 README 的安装步骤下面各加一句，把「页面地址」换成实际的，再合进 `main`。

      ~~~markdown
      也可以从 [Nexus Mods](页面地址) 或 [Thunderstore](页面地址) 下载。这两个包不含加载器，装法见[安装说明](docs/install.md)。
      Also on [Nexus Mods](页面地址) and [Thunderstore](页面地址). Those packages don't include the mod loader. See the [install guide](docs/install.en.md).
      ~~~
    - 确认：没登录的浏览器点得开。
    - 撤回：能，改回来就行。
12. [ ] **记下来。**
    - 做：把日期、三处页面地址、提交号、包的 SHA-256 和审核结果写进[验证记录](verification.md)，更新[项目状态](status.md)。
    - 确认：`python -B eng/check.py` 通过，已推送。
    - 撤回：能。要到 Sokpop 的 Discord 或别处发公告，另外问房主。

## 玩家页与验收

向工作人员或玩家说明以下内容。仅在获准后对外发送。

1. **联机范围。** 面向知情同意、全员使用同批五插件的好友房。「职业对抗」和「任务异化」默认都开，更新沿用已保存的开关。开局自动核对版本。即使这两项都关闭，[大厅协议](protocol.md#大厅同步)也会上报 Rat Lab 模块 ID 和版本，房主向已上报成员同步网络编号、模块清单和房规。[房间设置](../src/RatLab.QoL/RoomSize.cs)可以改变 Steam 大厅容量。
2. **对局传输。** [玩法协议](protocol.md)同步角色、操作、进度、瞄准射线、决斗及放逐状态。警觉传身体编号、时间和可见标记，不传屏幕图像。房主通过游戏连接同步餐厅房型与种子。发布前复核实际构建的通信内容、用途和接收方。
3. **验收版本。** 用最终平台包分别试新装、升级、停用和回退，记录 Windows、游戏 Build、加载器、语言、主客身份、房规和包摘要。F8 核对五插件均与本批[构建版本](../Directory.Build.props)一致，另查加载日志、中文和英文、客机只读、切换房主、地图加载、返厅与重开。按[分层验证](maintenance.md#分层验证)分开记录同机、异机 Steam 与真人体验，不用旧版成绩代替本版。
4. **安装与撤回。** Nexus 手装先按[上游指南](https://docs.bepinex.dev/v5.4.21/articles/user_guide/installation/index.html)核对加载器，再把 `BepInEx/` 合并到 `Rat Game.exe` 同层。Thunderstore 手装把包内 `plugins/` 合并到实际 `BepInEx/plugins/`。升级前退出并备份 Rat Lab 插件与配置，移走重复副本和旧独立人数插件。手装与管理器只用一种。停用时移走五个 DLL 或停用对应配置档中的包，保留共享加载器、其他模组、配置和旧版个人文件。回退时整套换回旧版。
5. **发布记录。** 获得明确发布授权后，记录日期、平台、账号或 Team、链接、版本、SHA-256、审核结果和回退方案。反馈只收复现所需的脱敏日志片段。若另在 [Sokpop Discord](https://discord.com/invite/Ye3HrWW)分享，先核对频道置顶和[社区准则](https://discord.com/guidelines)，单独确认公告授权。

## 只读预检

本节只查与当前源码版本对应的 `WithMaps` 朋友包。v55 候选一的摘要以[对应记录](verification.md#v55-发布候选检查)为准。两个平台的插件包用[本地候选包](#本地候选包)步骤核对。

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

GitHub 附件中的 `SHA256SUMS.txt` 只有一行，列出完整包的 SHA-256 和文件名。把清单与保留原名的 ZIP 放在同一目录，运行 `python -B eng/release_preflight.py $package` 即可核对。包含多个文件的清单会被拒绝。

- 返回 0 表示本地文件检查通过。工具只向终端报告结果，同时列出许可文件、Thunderstore 根文件和平台人工复核事项。不会登录、下载、打包、安装或提交文件。
- 返回 1 时按首个错误核对输入，保留原件。返回 2 表示命令参数有误。工具只识别当前朋友包，要求路径、时间戳、普通文件属性和压缩方式符合[现有打包脚本](../eng/package.py)。本地读取上限为每个 ZIP 64 MiB，朋友包展开总量同限。
- 逐字节比对已锁定的加载器。v40 起另从完整包内读取 UnityDoorstop 源码归档并核对随附声明，无需外部源码缓存。对自有文件检查常见本机路径和插件标记。中英指南由[打包脚本](../eng/package.py)另行校验。只能识别部分误装与隐私风险，仍需检查素材权利、真实程序集、联机行为和平台规则。

## 随包交付加载器时

**本节只适用于随附加载器的完整包，也就是 GitHub Releases 上的那一份。** 从 v40 开始，[打包脚本](../eng/package.py)在 `RatLab-Docs/` 内增加下列两项。v39 原包保持原样。这两项说明第三方加载器的来源与许可。从 v55 起另附项目自己的 MIT 声明。

| 随附文件 | 来源与验证 |
| --- | --- |
| `THIRD-PARTY-NOTICES.txt` | 按[来源清单](../notices/sources.json)核对组件版本、对应 DLL、原始链接与每份原文的 SHA-256，逐份保留原文并汇总一次。2026-12-30 复核了六份文本 |
| `UnityDoorstop-4.5.0-source.zip` | [官方标签源码](https://codeload.github.com/NeighTools/UnityDoorstop/zip/refs/tags/v4.5.0)，SHA-256 为 `7f0c963104aa08bf5fefef8ff85e7fecd8306838f5af3101487d9db4e9188d63`。核对加载器标记、归档提交、唯一根目录 `UnityDoorstop-4.5.0/`、构建脚本与内部 `LICENSE`。归档保持原样，游玩无需解压或运行 |

按[离线或联网准备步骤](maintenance.md#本地打包)获取以上输入。源码归档的版本和内容核对不包含从源码复现 `winhttp.dll`，也不构成法律或平台审核结论。Nexus Mods [拒收嵌套归档](https://help.nexusmods.com/article/117-file-scan-statuses)，不要把这一完整包直接作为公开包提交。两份平台包都把加载器列为外部依赖。

1. [BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) 本体采用 [MIT](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/LICENSE)。允许再分发，须保留版权和许可声明。随包收录完整原文，包括 `Copyright (c) 2018 Bepis`。变更记录和哈希不能替代许可。
2. 按[固定版本依赖](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx/BepInEx.csproj)和[子模块](https://github.com/BepInEx/BepInEx/tree/v5.4.23.5/submodules)逐件核对二进制与内含代码。分别收录 [BepInEx.Harmony 与互操作库](https://github.com/BepInEx/BepInEx.Harmony/blob/d4cdcb4cdeac14a0b77012165f5f5a9f5032a9fa/LICENSE)、[HarmonyX 2.9.0](https://raw.githubusercontent.com/BepInEx/HarmonyX/v2.9.0/LICENSE)、[Mono.Cecil 0.10.4](https://raw.githubusercontent.com/jbevain/cecil/0.10.4/LICENSE.txt) 和 [MonoMod 22.1.29.1](https://raw.githubusercontent.com/MonoMod/MonoMod/v22.01.29.01/LICENSE) 的版权和许可声明。重新打包后更新归档校验与安装清单。
3. 样本的 `.doorstop_version` 为 4.5.0。[上游构建脚本](https://raw.githubusercontent.com/BepInEx/BepInEx/v5.4.23.5/build.cake)将该版 UnityDoorstop 的 `winhttp.dll` 放在游戏根目录。按 [LGPL 2.1 第 1、2、4 条](https://raw.githubusercontent.com/NeighTools/UnityDoorstop/v4.5.0/LICENSE)保留许可与声明，提供该库完整、对应、机器可读的源码及所需构建脚本。若在线提供二进制，可在同一分发位置提供等效的源码获取方式。不能只凭外站首页链接判定已满足。改库或链接进其他程序时再核对第 5、6 条。这里涉及的是该库，不能据此推断要公开全部 Rat Lab 源码。

## 已查的朋友局文件

以下是保留的旧版样本。[v54 朋友局整包](verification.md#v54-开放厨房和即时反馈)的 38 项已通过预检。v55 候选一另见[对应批次记录](verification.md#v55-发布候选检查)。

已交付的内部测试包 `RatLab-v41-WithMaps.zip`，六插件 0.0.41，1,326,930 字节。[v41 构建记录](history/verification-to-v53.md#v41-内部候选)列出本批摘要与验收范围。上一份 [v40](history/verification-to-v53.md#v40-朋友局候选) 仍单独存档，1,323,967 字节。各批的 38 项包括加载器的 22 个文件、六个插件、八份文档、第三方声明和固定版本 UnityDoorstop 源码包。

### v39 旧样本

`RatLab-v39-WithMaps.zip`，五插件 0.0.39，1,206,552 字节。SHA-256 与[该批验证记录](history/verification-to-v53.md#v39-关笼压力和真实镜头警觉)及本地清单一致。

- [x] ZIP 的 36 项路径唯一、CRC 通过。22 项与锁定的 BepInEx Windows x64 原包逐字节相同，其中 `changelog.txt` 改放 `RatLab-Docs/BepInEx-changelog.txt`。另有六个 Rat Lab DLL 和八份资料。未见额外游戏文件、练习房、探针、配置、玩家地图或内嵌压缩包。
- v39 原包未附独立的第三方许可文件。样本内也未检出常见编码的 MIT 授权原文或 LGPL 标题。Thunderstore 要求的根级 `README.md`、`manifest.json`、`icon.png` 均缺。包内中英文指南按含加载器的完整包编写，不能直接用于管理器或外置依赖版。
