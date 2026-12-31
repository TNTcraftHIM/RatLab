# 调研记录与适用范围

初次整理于 2026-12-27。资料用于理解平台接口、选择工程方法和提出可测试的假设。本机游戏 Build 27255890 的实际签名、角色权限和场景参数另见 [接入点](../hooks.md)。

## 加载器与实际工程

| 资料 | 对 RatLab 的影响 |
| --- | --- |
| [BepInEx 插件教程](https://docs.bepinex.dev/v5.4.21/articles/dev_guide/plugin_tutorial/2_plugin_start.html) · [官方模板](https://github.com/BepInEx/BepInEx.Templates) | 每个插件有唯一 GUID，使用 SDK 风格工程。轻量模板复用仓库已有编译引用 |
| [配置绑定](https://docs.bepinex.dev/v5.4.21/articles/dev_guide/plugin_tutorial/4_configuration.html) · [运行时补丁](https://docs.bepinex.dev/articles/dev_guide/runtime_patching.html) | 用 ConfigEntry 保存设置，HarmonyX 做窄范围接入，避免在磁盘改写游戏 DLL |
| [HarmonyX 前置补丁差异](https://github.com/BepInEx/HarmonyX/wiki/Prefix-changes) | 前置跳过原函数时仍可能有其他补丁执行。不能将前置调用等同于某项效果成功 |
| [R2API 实际分模块案例](https://github.com/risk-of-thunder/R2API/blob/master/README.md) | 只声明真正依赖的模块。三个功能插件只引用基础库，互不拉入 |
| [Jötunn 的网络一致性和配置同步](https://github.com/Valheim-Modding/Jotunn) | 每个插件单独决定安装范围。进阶由房主直接启用。有人没装或版本不同时，这一局不开职业、任务异化和地图变化，并告诉房主是谁 |
| [BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) | 目标为官方 Windows x64 资产。准备脚本核对 SHA-256，一键包包含加载器，四个独立模块包只发本项目 DLL |

## 网络、输入和状态

- [Steam 大厅接口](https://partner.steamgames.com/doc/api/ISteamMatchmaking) 和 [Facepunch Lobby](https://wiki.facepunch.com/steamworks/Data.Lobby) 用于大厅容量和成员数核对。成员数和实际游戏连接数分开展示。
- [Unity Netcode 自定义消息](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.4/manual/advanced-topics/message-system/custom-messages.html) 与 [参考实现](https://github.com/Unity-Technologies/com.unity.netcode.gameobjects/blob/develop/com.unity.netcode.gameobjects/Runtime/Messaging/CustomMessageManager.cs) 用于核对注册、回调、单播和注销。真正的读取偏移按本机 DLL 复核。
- [NetworkVariable](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.4/manual/basics/networkvariable.html) 和 [网络时钟](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.4/manual/advanced-topics/networktime-ticks.html) 帮助区分拥有者、服务器和本地显示。文档版本是参考范围，不能据此认定游戏内包的小版本。
- [CharacterController.Move](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/CharacterController.Move.html) 用于理解位移与碰撞。强化冲刺沿用原版控制器，只改变当次水平加速度。

## 玩法参考

- [Dead by Daylight 的反守点设计说明](https://deadbydaylight.com/news/anniversary-gameplay-updates/) 讨论了距离、救援者到场和可解释的触发条件。Rat Lab 按受困比例调整救援读条，侦察员能短时看到厨师轮廓，厨师仍可在笼边使用技能。
- [第五人格 2026 年 7 月 2 日调整记录](https://www.identityvgame.com/en/news/announcement/20260702/35288_1306387.html) 展示了怎样改变冷却的归属与作用范围。Rat Lab 的技能各自按人计时，萨满的落雷影响全场，冷却只属于施法者。另见[技能冷却的对照与计算](chef-study.md#技能为什么可以反复使用)。
- 上述案例没有提供 Rat Game 的平衡证据。2 秒短冲、1.25 秒禁抓、被抱时两次拉扯至少间隔 0.2 秒等都是本项目的试验值，应通过 [对照局](../playtest.md) 再定。

## 工程与代理协作

- [Microsoft C# 约定](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions) · [.NET Runtime 代码风格](https://github.com/dotnet/runtime/blob/main/docs/coding-guidelines/coding-style.md) · [dotnet format](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-format)。选用一致的格式、短方法与明确边界，Harmony 特殊参数名保留。
- [.NET 单元测试实践](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-best-practices) · [NuGet 依赖锁定](https://learn.microsoft.com/en-us/nuget/consume-packages/package-references-in-project-files)。纯规则注入时间与随机源，测试拒绝路径，CI 用锁定还原。
- [GitHub Actions 安全使用](https://docs.github.com/en/actions/reference/security/secure-use) · [.NET CI](https://docs.github.com/en/actions/tutorials/build-and-test-code/net)。使用只读权限、官方提交固定版本和不含游戏资产的测试。
- [架构决策记录](https://adr.github.io/) · [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/) · [语义化版本](https://semver.org/lang/zh-CN/)。决策记录原因、代价与状态。稳定 API 之前按开发快照管理。
- [Agent Skills 规范](https://agentskills.io/specification) · [Codex AGENTS.md](https://developers.openai.com/codex/guides/agents-md/) · [技能指南](https://developers.openai.com/codex/skills/)。仓库入口只放跨任务约定。技能按需链接操作手册，不重复维护长篇说明。
