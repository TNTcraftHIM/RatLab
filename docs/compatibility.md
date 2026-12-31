# 兼容规则

哪些东西改了会影响别的版本，想改的时候怎么做。消息布局看[协议](protocol.md)，接口用法看[公共 API](api.md)。

模组玩法[要求全员同版](decisions.md#联机和规则)，所以多数格式只有同版会读，可以随便改。别的版本也会读到的只有下面几样，从首个公开版起要守住。首次公开前仍可以直接改。

现状写于 2026-12-31，对应 v56 源码。标「待合入」的改动已经安排，代码里还没有。

## 哪些会被别的版本读到

**会。改之前先看下面的规则。**

| 格式 | 谁会读到 | 版本不同时怎样 |
| --- | --- | --- |
| [大厅报告](protocol.md#大厅消息)，客机发给房主 | 任何版本的房主 | 房主靠它发现版本不同，说出是谁 |
| 大厅汇总，房主发给客机，含成员名单和房规页 | 任何上报过的客机 | 房规改发全文，客机照样能看 |
| [中途加入的断线原因](../src/RatLab.API/LateJoin.cs) | 任何装了模组的客机 | 客机逐字比较这句英文，对得上才换成本机语言的提示 |
| `.room` 地图文件 | 以后的所有版本 | 首行格式号不认识就整份拒绝 |
| 存下来的设置 `ratlab.*.cfg` | 升级后的新版，降级后的旧版 | 不认识的键原样保留。超出范围的数换成最近的值 |
| `RatLab.API` 和 `RatLab.MapLoader` 的公开成员 | 别人编译好的插件 | 成员对不上，插件运行时报错 |
| 六个插件的 GUID 和 DLL 文件名 | 别人编译好的插件 | 找不到依赖，插件不加载 |
| [`roles.tsv`](../src/RatLab.Advanced/Text/roles.tsv) 的键 | 复用角色名的扩展 | 取词时报错 |

**不会。随时可以重写。**

| 格式 | 为什么碰不上 |
| --- | --- |
| [地图频道](../extensions/RatLab.Rooms/RoomSync.cs) | 频道名里有完整版本号。名字不同就收不到，房主改用原版餐厅 |
| [对局频道](../src/RatLab.Advanced/Network/Session.cs) | 房主开局先核对版本，不同就不开职业和任务，也不发消息 |
| 房规里的翻译标签 | 双方同版才使用 |
| 其他四个 DLL 里的类，其他词表 | 只随同一个包使用 |

对局频道有一处例外。它现在叫 `ratlab.advanced.v53`，编号靠手工改。v53～v55 的房主开职业时不要求全员同版，会把对局消息发给 v56 客机，开局时也不提示。这是读代码得出的，没有实机试过。把完整版本号写进频道名就能隔开，**待合入**。

## 规则和理由

**平台**是游戏、BepInEx 或语言本身的限制，**规范**有公开出处，**实测**有记录，**自定**是我们自己选的。

| 编号 | 规则 | 理由 |
| --- | --- | --- |
| 1 | 只给同版读的频道，名字里写完整版本号，不留扩展字段 | 平台：NGO [直接丢弃没登记的消息名](https://github.com/Unity-Technologies/com.unity.netcode.gameobjects/blob/develop-2.0.0/com.unity.netcode.gameobjects/Runtime/Messaging/CustomMessageManager.cs)。自定：房主要求全员同版 |
| 2 | 大厅频道名 `ratlab.lobby.4`、5 字节消息头、报告和汇总的格式不再改 | 自定：要靠它发现版本不同。读不了就会显示成「未上报」，像没装模组 |
| 3 | 大厅要加东西，用新的消息类型或新的模块条目。不认识的类型忽略，不认识的条目照常显示，两者都不能当成允许开玩法 | 规范：[TLS 1.3 第 9.3 节](https://www.rfc-editor.org/rfc/rfc8446.html)要求服务器忽略不认识的扩展 |
| 4 | 各端必须一致的改动靠版本号表示，不另加「必须认识」的标记。版本不同就回退原版，说出是谁 | 规范：[PNG](https://www.w3.org/TR/png-3/) 遇到不认识的关键块必须报错。自定：我们整版比较，一个版本号就够 |
| 5 | 发出去过的版本号不再重新打包 | 自定：各端只比较版本文字，分不出同号的两份文件 |
| 6 | 断线原因那句英文不改 | 自定：已发布的客机逐字比较 |
| 7 | 设置的键名、地图编号和模式编号只增不改，退役后不再使用 | 规范：[protobuf](https://protobuf.dev/programming-guides/proto3/) 规定编号不能复用。平台：BepInEx [保留不认识的键](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx/Configuration/ConfigFile.cs) |
| 8 | `.room` 首行写格式号。`RatLab.Rooms/1` 一直能读，语法一改就用 `/2` | 自定：旧版看首行就能整份拒绝，不会读错一半 |
| 9 | 公开成员不改名、不删、不改签名。常量值、枚举值和参数默认值也不改 | 规范：[.NET 兼容规则](https://learn.microsoft.com/en-us/dotnet/core/compatibility/library-change-rules)。平台：[常量会编进对方的 DLL](https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/classes-and-structs/constants) |
| 10 | GUID 和 DLL 文件名不改 | 平台：BepInEx [按 GUID 找依赖](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx/Bootstrap/Chainloader.cs)，[按程序集名找 DLL](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx.Preloader/Entrypoint.cs) |
| 11 | `roles.tsv` 的键不改名、不删 | 自定：[多语言说明](localization.md#给扩展作者的最小例子)允许扩展复用角色名 |

**数字从哪来**

| 数字 | 理由 |
| --- | --- |
| 大厅消息头 5 字节 | 自定：1 字节类型区分报告和汇总，4 字节非零标识用来丢掉上次进厅的迟到消息 |
| 模块清单最多 512 字节 | 自定，**没找到选这个数的理由**。平台：NGO 不分片的消息[含头最多 1,296 字节](https://github.com/Unity-Technologies/com.unity.netcode.gameobjects/blob/develop-2.0.0/com.unity.netcode.gameobjects/Runtime/Messaging/NetworkMessageManager.cs) |
| 成员最多 32 人 | 自定：等于「总人数」设置的上限 |
| 成员编号最多 20 位 | 平台：NGO 的连接编号是 `ulong`，最大值正好 20 位 |
| 房规最多 16 KiB | 自定，**没找到选这个数的理由**。[实测](verification.md#v56-源码核对)：v55 的全文峰值 15,739 字节，离上限只差 645。版本不同时发的就是全文。同版省去部分原文，估算 8,832 字节 |
| 插件编号只用字母、数字、点、横线和下划线，版本只用数字和点 | 平台：不符合的插件 [BepInEx 不加载](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx/Bootstrap/Chainloader.cs) |
| 插件编号最长 64 个字符 | 自定，**没找到选这个数的理由** |
| `.room` 最多 1024 字节 | 自定，**没找到选这个数的理由**。仓库里现有的图是 162～174 字节 |
| 地图消息 6 字节，带图最多 1,030 字节 | 自定：操作和房型各 1 字节，编号 4 字节，带图再加 1024。这是交给 NGO 的正文大小，不保证装进一个网络包 |
| 对局消息的各个长度 | 自定：4 字节局次标识加字段总长。收件端靠长度分辨消息 |
| 大厅重试间隔 2～30 秒，建图最多等 15 秒 | 自定，**没找到选这些数的理由**。只在本机计时，可以改 |

NGO 的两条取自公开源码的 2.x 开发分支。游戏自带的版本号没有核对。

## 想改的时候怎么做

**给大厅加信息。**

1. 各端必须一致的，不用加，版本号已经管住了。
2. 只是多告诉对方一声的，用新的消息类型 3，或者上报一个新条目。对方不认识时，本机也要照常工作。
3. 别给房规页加新的行类型。旧客机遇到一行不认识，整页都不显示。能用现有的说明行就用说明行。

**改对局消息或地图消息。** 字段、长度和含义都可以改。同一方向的消息不能有两种一样长。改完同步[协议](protocol.md)和[布局断言](../tests/RatLab.Tests/RosterTests.cs)。对局频道现在还要手工把 `v53` 往上加，完整版本号合入后就不用了。开发中同一个版本号的两份包可能布局不同，不要混着联机。

**加设置。** 合入前把键名想好，公开后不能改。首次启动会把默认值写进玩家的文件，所以以后改默认值，老玩家不会跟着变。技能参数改了默认值，要在 [SkillOptions](../src/RatLab.Advanced/Settings/SkillOptions.cs) 里标 `rebalanced: true`，玩家才能用「应用本版平衡」一次换上。

**加地图或模式编号。** 从最大的号往后加，不填空位。`Room` 下一个是 23，`Drawing` 下一个是 5，4 永远留给房主自带图。新加的如果是扩建房，还要改 [RoomsPlugin](../extensions/RatLab.Rooms/RoomsPlugin.cs) 的 `ReorderSelected`，它现在把 7 以上都当成整厅重排。

**退役设置或编号。**

- 设置：不再绑定就行，旧值会留在玩家的文件里。这个键名以后不能再用。
- 编号：先让存着它的设置改到一个还能用的选项，再撤掉地图。只从 [`ManualMaps`](../extensions/RatLab.Rooms/NativeShortcutRoute.cs) 删一行会出错，因为存着旧编号的玩家查不到这张图时会抛异常。

**改 `.room` 语法。** 首行写成 `RatLab.Rooms/2`，另写一份读取。`/1` 的读取、样例和测试都留着。公开常量 `RoomLayout.FormatHeader` 和 `RoomLayout.MaxBytes` 的值不动，新格式另加常量。[编辑器](../extensions/RatLab.Rooms/Editor/room-editor.html)和[扩展入门](modding.md#4-做一张地图)一起更新。

**加公开成员。** 加新方法或新重载，不给旧方法追加可选参数。交给第三方实现的接口不加成员，另开一个接口。枚举只在末尾加。

**删公开成员。** 先标 `[Obsolete]` 并写明用什么代替，至少保留一个公开版再删。[SemVer](https://semver.org/) 也要求先弃用再删除，保留一个公开版是自定的。首次公开前可以直接改，但要写进[变更记录](../CHANGELOG.md)，并说明外部插件要重新编译。

**给枚举或字段改名。** `Job`、`ChefStyle`、`TarotCard` 的成员名和 `Tuning` 的字段名就是设置的键名，改名等于丢掉玩家存的设置。

- 只想换显示的名字，改词表。牧羊人的「报点后传送时限」至今仍存在 `[Skills] MoleSwapTenths` 里，就是这么做的。
- 一定要改代码里的名字，就在绑定设置的地方把旧键名写成固定文字。

## 由什么检查

根据测试源码整理，这次没有运行。

| 规则 | 已经有的检查 | 还缺的 |
| --- | --- | --- |
| 1 | [打包脚本](../eng/package.py)要求地图频道名由插件版本拼成。[生命周期场景](../tests/RatLab.Smoke/LifecycleScenarios.cs)核对版本不同时不开局 | 对局频道名带完整版本号，**待合入**。同方向消息长度不重复，**待合入** |
| 2 | [大厅测试](../tests/RatLab.Tests/Transport/LobbySyncTests.cs)核对频道名、消息头和两种正文。[契约检查](../tests/RatLab.ContractCheck/Program.cs)再查成品里的频道名 | 无 |
| 3 | [界面场景](../tests/RatLab.Smoke/LobbyScenarios.cs)核对多出来的模块显示为「额外上报」 | 未知模块的样本，**待合入**。未知消息类型的样本，还没安排 |
| 4 | 大厅测试和生命周期场景核对先查核心、再查玩法，提示写出是谁 | 无 |
| 5 | 无 | 只能发布时人工核对 |
| 6 | [组合场景](../tests/RatLab.Smoke/Scenarios.cs)核对客机会换成本机语言。它两头用同一份源码，改了英文也不会报错 | 固定这句英文，还没安排 |
| 7 | [手册测试](../guide/test_budget.py)核对每项设置都能在手册里查到，两个退役的键没有回来。[拼房检查](../extensions/RatLab.Rooms/tests/Program.cs)固定 `Drawing` 的 4 | 键名和地图编号的固定清单，还没安排。手册索引也从源码生成，改名不会报错 |
| 8 | [地图文件测试](../tests/RatLab.Tests/MapLoaderRoomFileTests.cs)读仓库里的 8 张 `/1` 图，并拒绝 `/2` | 无 |
| 9 | 契约检查只固定了一部分成员 | 公开成员清单，**待合入** |
| 10 | 契约检查固定四个核心插件的 GUID，打包脚本固定六个 DLL 文件名 | 两个地图插件的 GUID，还没安排 |
| 11 | 无 | 键的固定清单，还没安排 |

`IRestaurantLayout` 和 `IRestaurantRules` 现在是公开接口，改为内部**待合入**。合入后它们不在规则 9 的范围内。

## 考虑过，不做

再提之前，先给出新的理由。

- **给地图消息加扩展字段。** 不同版本收不到彼此的地图消息，加了没人读。
- **开局前协商各自支持什么。** 同版支持的东西一样，不同版本来就回退。
- **不同版本同局。** 房主定了全员同版。
- **把 `AssemblyVersion` 固定成 `1.0.0.0`。** 我们的 DLL 没有强名称签名。这种情况下 [Unity 的 Mono](https://github.com/Unity-Technologies/mono/blob/unity-6000.0-mbe/mono/metadata/appdomain.c) 和 [BepInEx](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx.Preloader/Entrypoint.cs) 都接受同名的其他版本，[微软文档](https://learn.microsoft.com/en-us/dotnet/standard/library-guidance/versioning)也这么写。这是读源码得出的，没有实机试过。
- **做一套设置迁移。** 键名和编号不改，就没有要迁移的东西。
- **降级后遇到不认识的地图编号，改回原版餐厅。** 首版不做。现在会变成编号最近的图，并覆盖存下的编号。[中文安装](install.txt)和[英文指南](install.en.md)已经写了降级前先备份设置。
