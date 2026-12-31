# 文档地图

一件事只由一份文档负责，别处写链接。改规则先找到负责它的那份，改完把别处的旧说法删掉。

## 四层

| 层 | 放什么 | 能不能当现行规则 |
| --- | --- | --- |
| 入口：仓库根目录 | 给玩家的介绍（[中文](../README.zh-CN.md)、[English](../README.md)）、[协作入口](../AGENTS.md)、[开发约定](../CONTRIBUTING.md)、[变更记录](../CHANGELOG.md) | 能 |
| 现行：`docs/` | 下面两张表 | 能 |
| 依据：[`docs/research/`](research/)、[RatLabTheory](../RatLabTheory/README.md) | 调研、试算、对照局面 | 不能。它解释为什么，采纳后的规则写进现行文档 |
| 旧档：[`docs/history/`](history/README.md) | 旧版本的验证、变更、状态和原型 | 不能。写的是当时的情况 |

## 规则和现状

| 想知道 | 看这份 | 只在这里写 |
| --- | --- | --- |
| 做到哪了，还差什么 | [项目状态](status.md) | 基线、待决定、待验证。全项目唯一的任务账 |
| 房主定过什么 | [房主的决定](decisions.md) | 长期有效的决定，附日期和消息编号 |
| 名字、数值、文案、界面、出错处理和提交怎么写才统一 | [统一写法](standards.md) | 每条规则、原因、依据和怎么查 |
| 一个改动值不值得做 | [设计白皮书](whitepaper.md) | 取舍原则 |
| 现在的玩法和数值 | [游戏手册](design.md) | 每个职业、任务和房规的操作、数值、限制 |
| 一个数值为什么是这么多 | [数值从哪来](research/numbers.md) | 每个数值的依据、没有依据的清单、互相矛盾的数。属于依据层，不当现行规则 |
| 技能怎么拆、怎么估 | [能力模型](ability-model.md)、[能力预算](roles.md)、[技能时序](ability-timing.md) | 术语、单次效果上限、前后摇与冷却 |
| 界面和提示怎么写 | [文案写法](game-copy.md)、[控件库](controls.md)、[多语言与词表](localization.md) | 措辞、可复用控件、双语规则 |
| 谁负责哪段代码 | [架构](architecture.md)、[事件与状态](events.md)、[公共 API](api.md) | 模块职责、订阅时机、对外接口 |
| 联机怎么同步 | [协议](protocol.md) | 消息布局、频道、谁裁决 |
| 改了会不会影响别的版本 | [兼容规则](compatibility.md) | 哪些格式要守住和理由，加字段、加编号、删接口怎么做 |
| 补丁接在原版哪里 | [接入清单](hooks.md)、[地图复核](slot-review.md) | 被改的原版方法、机关和门洞点位 |

## 验证和交付

| 想做什么 | 看这份 | 只在这里写 |
| --- | --- | --- |
| 派活、复核、交接 | [任务说明](prompts.md)。改代码、改地图、评玩法和打包看[技能](../AGENTS.md#技能) | 可以直接复制的短稿 |
| 装工具、跑检查、打包、排错 | [维护手册](maintenance.md) | 可照做的命令和步骤 |
| 安排一局对照 | [对局计划](playtest.md)、[试玩记录表](playtest.csv)、[平衡试验空表](balance-trials.csv) | 每个场景的操作和要记的东西 |
| 查哪些已经验证过 | [验证记录](verification.md) | 最近三版的环境、证据和缺口。更早的在[旧档](history/verification-to-v53.md) |
| 给玩家讲职业和地图 | [玩家手册](guide/README.zh-CN.md)、[English](guide/README.md) | 每个职业的按键、被抓后和怎么对付，每张地图一句话。[改法](localization.md#github-上的玩家手册) |
| 教朋友开一局 | [开房指南](first-night.md)、[中文安装](install.md)、[英文指南](install.en.md) | 给玩家的步骤 |
| 在本仓库加职业、任务、布局、物品或房规 | [加内容要改哪里](adding-content.md) | 每类内容的改动顺序、范例提交，和没有检查会发现的步骤 |
| 让外部作者写扩展、画地图 | [扩展入门](modding.md)、[English](modding.en.md) | 从零做到发布的步骤。接口细节仍归[公共 API](api.md) |
| 职业接口怎么设计、为什么 | [职业接口设计稿](role-api.md) | 地基和萨满已写成代码，其余内置职业照它搬。定稿后并入扩展入门和公共 API |
| 上架 | [公开分发准备](distribution.md) | 平台要求、素材来源、包的组成 |

单人练习、地图、编辑器和各套联机测试的说明在它们自己的目录里，见[练习房](../extensions/Practice/README.md)、[地图](../extensions/RatLab.Rooms/README.md)、[Map Loader](../extensions/RatLab.MapLoader/README.md)和[测试目录](../tests)。

## 怎么更新

1. 房主定了事，记进[房主的决定](decisions.md)，附消息编号。再改负责的文档和代码。
2. 新发现的问题和没做完的事，记进[项目状态](status.md)，写清做到什么算完。做完就删。
3. 调研写进 `docs/research/`，开头写日期、适用版本和结论归哪份文档。没采纳的提案也留在那里。
4. 出新版时，把[验证记录](verification.md)里最旧的一版移到旧档，保留最近三版。[变更记录](../CHANGELOG.md)只写公开过的版本。
