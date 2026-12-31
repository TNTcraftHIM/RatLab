# Agent 工程依据与取舍

采纳后的规则写在[协作入口](../../AGENTS.md)和[开发约定](../../CONTRIBUTING.md)，这里只留依据。

核对日期为 2026-12-28，「任务账和认领」一节为 12-31。近 90 个自然日取 09-30 至 12-28，另看 [GPT‑6.3 Astra 公告](https://learn.chatgpt.com/docs/whats-new/gpt-63-astra)（12-11）之后的变化。下文月日均指 2026 年。滚动文档只记查阅日，项目发布日与单个文件修订日分开。

## 为什么在入口写明技能何时用

[OpenAI 的技能文档](https://learn.chatgpt.com/docs/build-skills)说明，Codex CLI 从 [0.176.0（12-10 发布）](https://github.com/openai/codex/releases/tag/rust-v0.176.0)起，默认只在初始技能清单中提供名称和位置。描述仍是 [Agent Skills 规范](https://agentskills.io/specification)要求的元数据。`default_prompt` 是界面可用的起始提示，不能假定每次调用都带上它。因此[项目入口](../../AGENTS.md)用一张表写明什么时候用哪个技能，正文说明怎么做。

[仓库指引](https://learn.chatgpt.com/docs/agent-configuration/agents-md)按项目根到工作目录的路径加载，技能从工作目录向上查找。从仓库外层打开会话时，不能假设子目录中的入口、技能或[钩子](https://learn.chatgpt.com/docs/hooks)已经加载。钩子还取决于项目是否受信任和实际工具调用。图片预览保留[直接调用方式](../../CONTRIBUTING.md#核对画面)。

以“只定位故障”和“修复并验证”为对照。两者都需要追到首次偏差，只有后者需要写入。原来的模块起始提示预设要开发新玩法，容易让两类任务混在一起。另一组对照是“只查成品”和“重新打包”。[发布技能](../../.agents/skills/ratlab-release/SKILL.md)先明确待测对象，避免用新包替换原证据。检验这类修改要看实际选择和操作，文件格式通过不能证明触发正确。

## 成熟项目怎样分工

**Piik**　[12-26 合入的 f293842](https://github.com/TNTcraftHIM/Piik/pull/624)用于固定取样。核对同一提交的[指引](https://github.com/TNTcraftHIM/Piik/blob/f293842155cc4c52eb24cdb7c1b8c96304ea0bb6/AGENTS.md)、[长期设计](https://github.com/TNTcraftHIM/Piik/blob/f293842155cc4c52eb24cdb7c1b8c96304ea0bb6/docs/canon.md)、[文档归属](https://github.com/TNTcraftHIM/Piik/blob/f293842155cc4c52eb24cdb7c1b8c96304ea0bb6/docs/standards/documentation.md#owners)、[治理依据](https://github.com/TNTcraftHIM/Piik/blob/f293842155cc4c52eb24cdb7c1b8c96304ea0bb6/docs/research/agent-context-governance.md)和[链接检查](https://github.com/TNTcraftHIM/Piik/blob/f293842155cc4c52eb24cdb7c1b8c96304ea0bb6/scripts/check-docs.mjs)。Rat Lab 沿用三点。每件事只有一份负责文档，见[文档地图](../README.md)。全项目只有一本任务账，见[项目状态](../status.md)。房主定过的事单独记录，见[房主的决定](../decisions.md)。

两点没有照搬。12-31 查看时，Piik 的待办为 62 KB，验证状态为 77 KB，已超出它自己写的「保持紧凑」。不少条目是整段叙述，没写怎样算做完。Rat Lab 因此让[检查脚本](../../eng/check.py)要求每条待办写明完成条件，并把旧版验证移到[旧档](../history/README.md)。Piik 的部署权限与兼容承诺只适用于原项目。

**OpenCode**　[12-22 发布的 v2.6.7](https://github.com/anomalyco/opencode/releases/tag/v2.6.7)把[基础提示](https://github.com/anomalyco/opencode/blob/v2.6.7/packages/core/src/session/runner/prompt/system.txt)、[模型适配](https://github.com/anomalyco/opencode/blob/v2.6.7/packages/core/src/plugin/optimize.ts)和[角色](https://github.com/anomalyco/opencode/blob/v2.6.7/packages/core/src/plugin/agent.ts)分开。[压缩交接](https://github.com/anomalyco/opencode/blob/v2.6.7/packages/core/src/session/compaction.ts#L163-L205)保留决定、工作状态和阻塞，省略由宿主重新加载的项目说明。Rat Lab 交接保留差异，接手时重新核对实际工作树。上游专属工具和模型模板没有跨环境最优的证据。

## 官方做法与适用条件

| 一手资料 | 对本项目的影响 |
| --- | --- |
| OpenAI [10-14 软件维护案例](https://developers.openai.com/blog/maintaining-software-with-the-gpt-6-family)与较早的 [02-11 工程案例](https://openai.com/index/harness-engineering/) | 清理前确定要保留的行为，把能稳定判断的条件交给工具。沿用仓库现有检查，不移植整套基础设施 |
| Anthropic [12-08 流程实验](https://claude.dev/blog/unhobbling-agent-harnesses/)和 [12-16 Claude Code 工程实践](https://claude.dev/blog/rethinking-claude-code-best-practices/) | 去掉可从代码直接读出的重复说明。模型和工具变化后，重查旧流程能否阻止具体错误 |
| Anthropic [12-21 Opus 5.6 案例](https://claude.dev/blog/getting-the-most-out-of-opus-5-6/) | 需求改变时重跑仍有效的验收项，按影响控制检查范围。演示结果限于所测模型和任务 |
| OpenAI [12-17、12-23 Codex CLI 记录](https://learn.chatgpt.com/docs/changelog)与[长任务指南](https://learn.chatgpt.com/docs/long-running-work?surface=app) | 恢复线程与获得权限是两件事。并行工作分开写入，整合后复查共同路径。具体审批由当前环境决定 |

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
