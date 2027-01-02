# Agent 工程依据与取舍

采纳后的规则写在[协作入口](../../AGENTS.md)、[任务说明](../prompts.md)和[开发约定](../../CONTRIBUTING.md)，这里只留依据。

核对日期为 2026-12-31。来源取最近三个月（10-01 至 12-31），或对应最新一代模型的。更早的会注明。下文月日均指 2026 年，滚动更新的文档只记查阅日。

## 为什么在入口写明技能何时用

项目统一从 [AGENTS.md](../../AGENTS.md) 进入，技能表直接链接到各份说明。工具没有自动加载时，先手动打开这份入口。

- **Codex**　从 [0.176.0（12-10）](https://github.com/openai/codex/releases/tag/rust-v0.176.0)起，默认只列技能的名称和位置，不列描述，见[技能文档](https://learn.chatgpt.com/docs/build-skills)。`default_prompt` 是界面里的起始提示，不能假定每次都带上。
- **Claude Code**　仓库或上级目录有 CLAUDE.md 时，只通过它的导入读 AGENTS.md，也不读 `.agents/`，见[记忆文档](https://code.claude.com/docs/en/memory#agents-md)。项目曾在根目录用一行导入。按[房主的决定](../decisions.md)，现在专用入口只留在使用者本机。
- **Antigravity**　读仓库里的 [AGENTS.md](https://antigravity.google/docs/rules) 和 [`.agents/skills/`](https://antigravity.google/docs/skills)（12-31 查阅）。
- [仓库指引](https://learn.chatgpt.com/docs/agent-configuration/agents-md)按项目根到工作目录加载。从仓库外层打开会话时，不能假设入口、技能或[钩子](https://learn.chatgpt.com/docs/hooks)已经加载。图片预览因此保留[直接调用方式](../../CONTRIBUTING.md#核对画面)。

技能只写照着现有文档做会漏掉的东西，例如一张新图要改哪些地方。每份写明先读什么、交什么、什么时候停。[技能写法](https://agentskills.io/skill-creation/best-practices)和 [OpenAI 的技能文档](https://learn.chatgpt.com/docs/build-skills)都这样建议（12-31 查阅）。格式检查通过不能证明代理会在对的时候用它，要看实际任务。

## 参考了哪两个项目

**Piik**　房主的另一个项目。读的是房主指定的 `work/3.3.0`，提交 [bef8fe2d](https://github.com/TNTcraftHIM/Piik/tree/bef8fe2dd67a2f451fb3c74009e47fcbf9b58a44)（12-30）。读了[指引](https://github.com/TNTcraftHIM/Piik/blob/bef8fe2dd67a2f451fb3c74009e47fcbf9b58a44/AGENTS.md)、[工程标准](https://github.com/TNTcraftHIM/Piik/blob/bef8fe2dd67a2f451fb3c74009e47fcbf9b58a44/docs/standards/engineering.md)、[文档标准](https://github.com/TNTcraftHIM/Piik/blob/bef8fe2dd67a2f451fb3c74009e47fcbf9b58a44/docs/standards/documentation.md)、[治理依据](https://github.com/TNTcraftHIM/Piik/blob/bef8fe2dd67a2f451fb3c74009e47fcbf9b58a44/docs/research/agent-context-governance.md)、[检查脚本](https://github.com/TNTcraftHIM/Piik/blob/bef8fe2dd67a2f451fb3c74009e47fcbf9b58a44/scripts/check-docs.mjs)，以及改动它们的提交说明。说明里的统计是作者自报，没有复算。

- [cf1e3826](https://github.com/TNTcraftHIM/Piik/commit/cf1e38265d98cfd56911d8dd8b7a1e283b3d502c)（11-25）和 [4af6c39a](https://github.com/TNTcraftHIM/Piik/commit/4af6c39a3ae1b4319979a9b8020f4f249bd5cecc)（12-01）两次清理规则。后一次数出 2,582 条规定，其中 402 条重复，115 条和代码对不上，54 条叫代理去加没人要的上限、检查或测试。
- [9aac6ffc](https://github.com/TNTcraftHIM/Piik/commit/9aac6ffcdc8bd96046a6515f698c6dc2f28f95e4)（11-25）抽查 105 次提交，十条反复返工的链都从新加状态、计时器或兜底开始。
- [9d7f91e8](https://github.com/TNTcraftHIM/Piik/commit/9d7f91e84ad296e7e3c53269cbf7a6a32fdb6907)（11-25）写明，房主的授权只记在某个代理自己的笔记里时，别的代理看不到。被要求找问题的复核者总会找出一些。

它自己的待办有 59 KB，验证状态有 81 KB，仍超出它写的「保持紧凑」。Rat Lab 用[检查脚本](../../eng/check.py)要求每条待办写明完成条件，旧版验证直接删掉，要查翻 Git 历史。

**OpenCode**　读的是默认分支提交 [736689f2](https://github.com/anomalyco/opencode/tree/736689f25066cf26e09cb91fa50cc3465b00b46f)（12-30），在 v2.7.0（12-29）之后。读了[基础提示](https://github.com/anomalyco/opencode/blob/736689f25066cf26e09cb91fa50cc3465b00b46f/packages/core/src/session/runner/prompt/system.txt)、[按模型分的提示](https://github.com/anomalyco/opencode/blob/736689f25066cf26e09cb91fa50cc3465b00b46f/packages/core/src/plugin/system-prompt)、[模型适配](https://github.com/anomalyco/opencode/blob/736689f25066cf26e09cb91fa50cc3465b00b46f/packages/core/src/plugin/optimize.ts)、[角色](https://github.com/anomalyco/opencode/blob/736689f25066cf26e09cb91fa50cc3465b00b46f/packages/core/src/plugin/agent.ts)、[压缩交接](https://github.com/anomalyco/opencode/blob/736689f25066cf26e09cb91fa50cc3465b00b46f/packages/core/src/session/compaction.ts)、[目标判定](https://github.com/anomalyco/opencode/blob/736689f25066cf26e09cb91fa50cc3465b00b46f/packages/core/src/plugin/goal/judge.txt)和[它自己的 AGENTS.md](https://github.com/anomalyco/opencode/blob/736689f25066cf26e09cb91fa50cc3465b00b46f/AGENTS.md)。

- 基础提示很短，按模型另加一份，而且经常增删。只对某个模型有用的写法不适合放进三家共用的 AGENTS.md。
- [#71301](https://github.com/anomalyco/opencode/pull/71301)（12-15）让代理多用提问工具，四天后被 [#73580](https://github.com/anomalyco/opencode/pull/73580) 撤回，因为小事也来问的次数明显变多。

## 采用了什么，没采用什么

先看本仓库真出过什么问题，再找做法。上文链接过的来源这里只写名字。

| 我们出过的问题 | 采用的做法 | 依据 |
| --- | --- | --- |
| 有代理爱加多余的防备代码和检查，房主 #14213 | 外来数据只在入口查一次。要加检查、重试或兜底，先说出它挡住的真实错误 | Piik 9aac6ffc，OpenCode 的 AGENTS.md |
| 编译和测试的许可变过两次（#13539、#14172、#14181），指引里一度还留着旧的请示步骤 | 问之前先查房主答过没有。派活时写明哪些事已经定了 | [gpt-astra-6.3 提示](https://github.com/anomalyco/opencode/blob/736689f25066cf26e09cb91fa50cc3465b00b46f/packages/core/src/plugin/system-prompt/gpt-astra-6.3.txt)，Piik 9d7f91e8 |
| 旧审计里几条最响亮的建议核对后并不该做 | 别的代理的建议先核对再用 | Anthropic 12-15、12-21 |
| 改一个职业参数，入口指向的 16 份文档合计约 490 KB | 长文档先搜标题，只读一节 | 12-31 按入口走查 |
| 旧技能是大段文字。加地图和准备发版时，走不到要看的文档 | 每份技能写明先读什么、交什么、什么时候停。另加餐厅布局技能 | OpenAI 技能文档 |
| 旧的 `prompts.md` 太抽象，在 `439a757` 删掉了 | 重写成可以直接复制的短稿，内容取自实际派过的活 | 12-31 的派活记录 |
| 开发约定只有「来回三轮就请房主定」，没说什么样的问题值得报 | 复核只报有后果的问题，改完只看改过的地方 | Piik 9d7f91e8，Anthropic 12-16 |

没有采用的：

- **每类任务固定套几份通用技能**（Piik）。内容多是现在的模型本来就会做的，还占上下文。
- **仓库里放代理之间的信箱**（Piik 5356e71a）。我们用房间和分支，Piik 自己也在 [1e71016f](https://github.com/TNTcraftHIM/Piik/commit/1e71016f587b02ca6dc262a1b2a2af692276bdbf) 删了。
- **规则分层，另写一套谁压过谁**（Piik cf1e3826）。房主的决定和文档分层已经说清。
- **全大写的强调和固定步骤**。Anthropic 12-08 的实验建议删掉。
- **没有要求就不派子代理，默认不写新测试**（OpenCode）。和房主 #14030、「修缺陷先复现」相反。
- **按模型各写一份提示**（OpenCode）。AGENTS.md 是几家共用的。

`docs/engineering.md` 也在 `439a757` 删过，这次没有恢复。内容已经在开发约定里，细则归 `docs/standards.md`。

## 官方做法与适用条件

| 一手资料 | 对本项目的影响 |
| --- | --- |
| OpenAI [10-14 软件维护案例](https://developers.openai.com/blog/maintaining-software-with-the-gpt-6-family)与较早的 [02-11 工程案例](https://openai.com/index/harness-engineering/) | 清理前确定要保留的行为，把能稳定判断的条件交给工具。沿用仓库现有检查，不移植整套基础设施 |
| Anthropic [12-08 流程实验](https://claude.dev/blog/unhobbling-agent-harnesses/) | 去掉强调语气、固定步骤和验证仪式，写明规则什么时候适用、为什么 |
| Anthropic [12-16 Claude Code 工程实践](https://claude.dev/blog/rethinking-claude-code-best-practices/) | 入口只写代码里看不出来的事。复核由没写这段代码的代理做，给出文件和行号，限制轮数。他们有一个改动一夜之间来回五十多轮 |
| Anthropic [12-21 Opus 5.6 案例](https://claude.dev/blog/getting-the-most-out-of-opus-5-6/) | 改哪里先跑哪里的检查，最后跑一次全套。要紧的规则写进入口，不靠别的代理转述。结果限于所测模型和任务 |
| Anthropic [12-15 多代理规模报告](https://www.anthropic.com/institute/scaling-agents) | 有一队代理给自己加了一套手续，一天里向另一个代理请示 61,435 次。多出来的审批不是谨慎 |
| OpenAI [12-17、12-23 Codex CLI 记录](https://learn.chatgpt.com/docs/changelog)与[长任务指南](https://learn.chatgpt.com/docs/long-running-work?surface=app) | 恢复线程与获得权限是两件事。写清结果、约束和验证办法，并行工作分开写入，整合后复查共同路径 |

## 任务账和认领

没查到与本项目相同的实测，即三个代理、不同电脑、一位房主。下面几条来自相近证据，取舍是推断。

| 出处 | 观察及限制 | Rat Lab 的做法 |
| --- | --- | --- |
| [工作汇报的可信度](https://arxiv.org/abs/2611.25760)，11-19 首发，11-20 修订 | 435 份编码代理的工作汇报中，37.24% 至少有一处不实 | 「做完了」要附命令和结果，由另一个代理或房主复核后才从账上删 |
| [共享代码库里的多代理协作](https://arxiv.org/abs/2611.00314)，10-30 | 并行代理在互相矛盾的任务上明显变差，摘要举例从 62% 降到 16%。加聊天渠道只挽回一小部分 | 会改到同一处的活排队做。聊天只用来说清谁改哪些文件 |
| [任务账冲突的脚本模拟](https://www.radial.build/blog/best-issue-tracker-for-coding-agents)，11-04 | 两个分支各关闭相邻的一条，或各加一条，10 次合并全冲突。相隔 8 行以上为 0 次。作者卖同类工具 | 任务账只在合入时由合入的人改。谁在做什么看已推送的分支 |

Beads 和 Backlog.md 一类工具暂不装。眼下的条目用一份文件管得过来，再加工具就多一样要三台电脑同步的东西。

## 社区技能值得借用的部分

安装量只说明流行，不说明好用，整套安装还会占掉每次会话的上下文，所以只摘做法。[11-25 的使用者讨论](https://www.reddit.com/r/ClaudeCode/comments/1y5domw/matt_pocock_skills_token_usage/)有人推荐架构评审来减少重复查找。[10-01 的单仓库对照](https://www.reddit.com/r/claudeskills/comments/1wv6eoq/matt_pocock_and_superpowers_are_overratedfor/)中，两套调试技能与普通提示各解决了 15 个问题中的 9 个，具体问题不同。两例均为个人报告。

- [Superpowers v7.1.0](https://github.com/obra/superpowers/releases/tag/v7.1.0) 于 12-12 发布。这一版的[调试方法](https://github.com/obra/superpowers/blob/v7.1.0/skills/systematic-debugging/SKILL.md)沿组件边界比对输入输出。跨端故障先看哪一端最早偏离，普通文案修改无需套用。
- Matt Pocock 在 [12-03 的维护答复](https://github.com/mattpocock/skills/issues/1484)中要求指出真实误判。[12-11 的 TDD 修订](https://github.com/mattpocock/skills/pull/1580)提醒用独立依据校对替身，[12-14 的架构技能修订](https://github.com/mattpocock/skills/commit/257dd28df846e3efef340922a6053963467a3d1f)避免假设宿主支持特定斜杠命令。[同版架构评审](https://github.com/mattpocock/skills/blob/257dd28df846e3efef340922a6053963467a3d1f/skills/engineering/improve-codebase-architecture/SKILL.md)还给出一个实用问题。拿掉这层后，哪些细节需要调用者自行处理？
- Cursor 插件库 [12-04 的 pstack 修订](https://github.com/cursor/plugins/pull/1422)引入文档审计并更新[评测手册](https://github.com/cursor/plugins/blob/aa9d1dfec8a1e0a24e6cd71fb4f85d8ce66e75cb/pstack/skills/poteto-mode/playbooks/eval.md)。用相似但不应触发的请求做负对照，优先检查可观察结果。按[插件清单](https://github.com/cursor/plugins/blob/aa9d1dfec8a1e0a24e6cd71fb4f85d8ce66e75cb/pstack/.cursor-plugin/plugin.json)归于 Lauren Tan，无法据此称为 Grok 官方规范。

## 模块划分和评审的依据

这四条是通用工程资料，不随模型换代。具体写法在[开发约定的设计取舍](../../CONTRIBUTING.md#设计取舍)。

- 按「哪些决定会变」划分模块，把它们藏在模块里，出自 [Parnas 1972 年的论文](https://doi.org/10.1145/361598.361623)。
- 接口要小，复杂的部分由模块自己承担，见 [Ousterhout 的模块设计课](https://web.stanford.edu/~ouster/cgi-bin/cs190-winter18/lecture.php%3Ftopic=modularDesign)。
- 评审时留意今天用不到的通用化，见 [Google 的代码评审指南](https://google.github.io/eng-practices/review/reviewer/looking-for.html)。
- 测试看行为，不绑定内部写法，以后才好重写，见 [Google 测试博客](https://testing.googleblog.com/2014/04/testing-on-toilet-test-behaviors-not.html)。

## 研究能支持到哪里

以下为作者报告的结果，未在 Rat Lab 复现。

| 论文与版本 | 观察及限制 |
| --- | --- |
| [技能效用](https://arxiv.org/abs/2610.08875v2)，10-06 首发，10-08 修订 | 87 项任务中 32 项的效果随模型或框架改变而反向。应在目标环境比较有无该技能的表现 |
| [过期指引](https://arxiv.org/abs/2610.30571)，10-22 | 40 个合成 Python 项目故意让说明与代码冲突。实验预设说明过期，实际项目仍需区分新目标和旧事实 |
| [FeatureArc](https://arxiv.org/abs/2610.37434)，10-27 | 73 项多阶段任务，首阶段与最终完整功能通过率为 62.7% 和 28.5%。两次验收范围不同，差值不能当作回归率 |
| [ARCBench](https://arxiv.org/abs/2611.03223)，11-02 | 17 个英文场景。所测框架中三次至少一次违规的比例从 9.6% 上升到压缩后的 37.8%。无法外推为本项目的交接失败率 |

窗口外的 [Evaluating AGENTS.md](https://arxiv.org/abs/2602.11988v3) 于 02-12 首发，09-29 修订。两组任务中，自动生成说明的平均成本增加约 20% 和 23%，通过率变化未见显著证据。这不足以设定通用字数上限。

具体技术判断还需核对工具与代码。[VSTest](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test-vstest#exit-codes) 默认允许零项测试返回成功，[便携入口](../../eng/verify.py)显式要求空筛选失败。[Fabric 事件](https://docs.fabricmc.net/develop/events/)可参考订阅方式，本项目的执行端、事件时机和生命周期由[本地 API](../api.md)定义。
