# Agent 工程依据与取舍

核验于 2026-12-27。近期窗口取 2026-09-29 至 2026-12-27，共 90 个自然日。以 OpenAI [GPT‑6.3 Astra 发布公告](https://learn.chatgpt.com/docs/whats-new/gpt-63-astra)的 2026-12-11 为第二条分界。下文的“发布”指公开资料或版本的发布时间。没有署期的滚动文档只记查阅日。研究与外部模板提供证据，采用什么由本仓库的目的决定。

## 先核对真实项目

**Piik，2026-12-26 的 [f293842](https://github.com/TNTcraftHIM/Piik/commit/f293842155cc4c52eb24cdb7c1b8c96304ea0bb6)**。已从公开 Git 对象核对同一版本下的[仓库指引](https://github.com/TNTcraftHIM/Piik/blob/f293842155cc4c52eb24cdb7c1b8c96304ea0bb6/AGENTS.md)、[长期原则](https://github.com/TNTcraftHIM/Piik/blob/f293842155cc4c52eb24cdb7c1b8c96304ea0bb6/docs/canon.md)、[文档归属表](https://github.com/TNTcraftHIM/Piik/blob/f293842155cc4c52eb24cdb7c1b8c96304ea0bb6/docs/standards/documentation.md#owners)、[上下文治理研究](https://github.com/TNTcraftHIM/Piik/blob/f293842155cc4c52eb24cdb7c1b8c96304ea0bb6/docs/research/agent-context-governance.md)及[文档检查程序](https://github.com/TNTcraftHIM/Piik/blob/f293842155cc4c52eb24cdb7c1b8c96304ea0bb6/scripts/check-docs.mjs)。同一个默认分支的网页和 raw 缓存可能对应不同修订，评审应固定提交。

Rat Lab 借用了三个判断。换掉技术栈后仍成立的设计取舍放进白皮书。每条事实只有一个维护位置。现状、未决事项和验证证据要能分开查找。这里已有设计手册和公共 API，不另外建一套同义目录，也没有继承 Piik 的媒体、部署、版本承诺或维护权限。

**OpenCode [v2.6.7](https://github.com/anomalyco/opencode/releases/tag/v2.6.7)，2026-12-22**。对照[基础提示](https://github.com/anomalyco/opencode/blob/v2.6.7/packages/core/src/session/runner/prompt/system.txt)、[模型适配](https://github.com/anomalyco/opencode/blob/v2.6.7/packages/core/src/plugin/optimize.ts)、[角色](https://github.com/anomalyco/opencode/blob/v2.6.7/packages/core/src/plugin/agent.ts)与[压缩交接](https://github.com/anomalyco/opencode/blob/v2.6.7/packages/core/src/session/compaction.ts)。模型、角色和项目上下文一起决定一次请求收到的内容。借用最小入口、探索与执行分工、交接保留决策和证据。上游工具名和专用提示只在其运行环境内成立。没有找到能证明某个系统提示对所有模型普遍最优的对照研究。

## 近期官方建议

| 日期与一手资料 | 采纳及边界 |
| --- | --- |
| 2026-12-16　[Anthropic 重新审视 Claude Code 工程实践](https://claude.dev/blog/rethinking-claude-code-best-practices/) | 删除能轻易从树中恢复的目录说明。入口保留关键边界和理由，专项方法按需展开。能验证的约束交给工具 |
| 2026-12-21　[Anthropic 的 Opus 5.6 使用建议](https://claude.dev/blog/getting-the-most-out-of-opus-5-6/) | 提供成败判据，需求变化后保留旧行为中仍有效的验收项。模型效果需在本地重新验证 |
| 2026-12-17 与 12-23　[OpenAI Codex 版本记录](https://learn.chatgpt.com/docs/changelog) | 权限与工具能力属于实际执行环境。交接要保留进度和边界，恢复时检查环境，不能假定工具或审批已继承 |
| 仅查阅　[OpenAI 长周期任务](https://learn.chatgpt.com/docs/long-running-work?surface=app)、[仓库指引](https://developers.openai.com/codex/guides/agents-md/)、[Skills](https://developers.openai.com/codex/skills/) 与 [Hooks](https://developers.openai.com/codex/hooks/) | 让具体任务决定加载哪些流程。并行工作分开写入，共用部分由整合者复核。钩子是否生效要看实际信任与工具路径 |

较早的 [OpenAI 工程案例](https://openai.com/index/harness-engineering/)说明仓库可以承载持久上下文，机械检查可以防止文档与代码分离。这里选择已有 Python 校验、C# 规则测试和本机实测。项目规模不要求复制案例的全部基础设施。

## 社区 Skill 怎样取样

以实际文件的修订和验证方式筛选。关注度用于找到候选，星标不能证明单个 Skill 的质量。只读了源码，没有安装外部指令、脚本或插件。

- 2026-12-12 的 [Superpowers v7.1.0](https://github.com/obra/superpowers/releases/tag/v7.1.0) 及[调试 Skill](https://github.com/obra/superpowers/blob/v7.1.0/skills/systematic-debugging/SKILL.md)强调先定位偏差。对跨端故障先看哪一端最早产生错误事实。无需每个修文案的任务都进入调试流程。
- 2026-12-11 的 [Matt Pocock TDD](https://github.com/mattpocock/skills/blob/5bcbabacf49c8158152a05ce361e0b5b846dd888/skills/engineering/tdd/SKILL.md)提醒模拟依赖可能偏离真实接口。用程序集契约核对签名，再用进程间测试核对时序。
- 2026-12-04 的 [Cursor pstack 评测手册](https://github.com/cursor/plugins/blob/aa9d1dfec8a1e0a24e6cd71fb4f85d8ce66e75cb/pstack/skills/poteto-mode/playbooks/eval.md)用于规划对照和负例。[作者清单](https://github.com/cursor/plugins/blob/aa9d1dfec8a1e0a24e6cd71fb4f85d8ce66e75cb/pstack/.cursor-plugin/plugin.json)署名 Lauren Tan。材料归于作者与项目，不能称为 Grok 官方规范。

## 近三个月的研究证据

以下是论文作者的结果，均未在本项目复现。arXiv 版本按首次公开或明确修订日期标注。不同框架、语言和任务之间不能直接移用百分比。

| 来源 | 实验与限制 | 我们如何验证采用价值 |
| --- | --- | --- |
| ETH Zurich 与 LogicStar.ai　[Evaluating AGENTS.md](https://arxiv.org/abs/2602.11988v3)，2 月首发，9 月 29 日修订 | 两批 Python 任务中自动生成说明的平均成本上升约 20% 和 23%，通过率变化没有显著证据。单次采样不能定义通用长度上限 | 只保留难以从代码推断的约定，比较一次干净交接的正确性和阅读量 |
| Georgia Tech 与 CU Boulder　[过期说明实验](https://arxiv.org/abs/2610.30571)，10 月 22 日 | 40 个合成项目刻意写入过期说明。代理即使发现冲突也可能照旧执行。实验预设代码较新 | 旧行为先查实际版本与证据。新迁移要求依然是目标，发现冲突时标明哪一边需要更新 |
| 腾讯混元与香港中文大学　[FeatureArc](https://arxiv.org/abs/2610.37434)，10 月 27 日 | 73 项连续开发任务，首阶段通过率 62.7%，最终全功能通过率 28.5%。二者验收范围不同，不能相减当回归率 | 修改公开行为后重跑依然有效的前序场景，在整合版本验收 |
| 阿姆斯特丹自由大学　[ARCBench](https://arxiv.org/abs/2611.03223)，11 月 2 日 | 17 个英文场景，在所测框架下三次中至少一次违规的比例从 9.6% 上升到压缩后的 37.8%。环境是模拟的 | 关键约定保留在仓库，交接后先看主入口和本次实际改动 |
| 浙江大学、江西师大、CSIRO Data61　[Skill 下游效用](https://arxiv.org/abs/2610.08875v2)，10 月 8 日修订 | 87 个任务中 32 个任务在不同配置下出现相反效果。执行时还有额外使用提示 | 同测正例与误触发。只靠通过格式校验无法判断路由质量 |

## 从案例落回仓库

[OpenAI 的软件维护案例](https://developers.openai.com/blog/maintaining-software-with-the-gpt-6-family)把清理代码与明确的验证条件配合使用。[Anthropic 的流程实验](https://claude.dev/blog/unhobbling-agent-harnesses/)提醒在能力变化后重新测试旧约束是否仍有帮助。在本次审计中，发布技能的默认提示会把“只查已有包”引到重新构建。默认提示已改为按目标核对，具体构建步骤留在维护手册。没有从外部实验的成本数据推断本仓库的收益。

新增的自动检查对应具体失败。删除文件但尚未暂存时，链接检查要报告仍在引用它的文档。测试筛选为空时，[VSTest](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test-vstest#exit-codes) 入口要求非零退出。打包时先校对程序集、安装说明和频道，再生成整套候选文件。保留故障注入测试，避免把这些局部条件写进每次任务的提示。

[Fabric 的事件接口](https://docs.fabricmc.net/develop/events/)展示把已有事实提供给多方订阅的办法。本仓库只把房主对抗的开始、结束与有效嘲讽放进基础层。隐身、场景和抓取后的特定收益留在功能模块，具体触发时序由[本地 API 契约](../api.md)定义。

## 何时重审

出现模型或产品更新、同类交接失误、工具路径变化、重复误触发时，查对应发布页和实测。保留支持具体决定的最小证据。若一种做法增加工作而不能提高可复核性，移除做法并保留失败原因。
