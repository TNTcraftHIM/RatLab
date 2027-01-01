# 兼容规则

哪些东西改了会影响别的版本，想改的时候怎么做。消息布局看[协议](protocol.md)，接口用法看[公共 API](api.md)。

模组玩法[要求全员同版](decisions.md#联机和规则)。下列跨版本兼容规则从[首个公开版](decisions.md#发布和权限)起生效。v1.0.0 的公开接口以本次首发包为准。已测范围见[验证记录](verification.md)，待测项见[项目状态](status.md)。

## 哪些会被别的版本读到

**会。改之前先看下面的规则。**

| 格式 | 谁会读到 | 版本不同时怎样 |
| --- | --- | --- |
| [大厅报告](protocol.md#大厅消息)，客机发给房主 | 使用同一大厅频道的房主 | 核对已收到的版本，向房主指出差异 |
| 大厅汇总，房主发给客机，含成员名单和房规页 | 同频道且上报成功的客机 | 缺少同版翻译时保留房主原文 |
| [中途加入的断线原因](../src/RatLab.API/LateJoin.cs) | 任何装了模组的客机 | 客机逐字比较这句英文，对得上才换成本机语言的提示 |
| 存下来的设置 `ratlab.*.cfg` | 升级后的新版，降级后的旧版 | 不认识的键原样保留。数值越界时取范围边界，`Room` 不在可选列表内时取首项 |
| [`.room` 地图文件](modding.md#5-做一张地图) | MapLoader 读取本地文件或联机图纸 | 首行格式号不认识就整份拒绝 |
| `RatLab.API` 和 `RatLab.MapLoader` 的公开成员 | 别人编译好的插件 | 成员对不上，插件运行时报错 |
| 六个插件的 GUID 和 DLL 文件名 | 别人编译好的插件 | 找不到依赖，插件不加载 |

**不会。随时可以重写。**

| 格式 | 为什么碰不上 |
| --- | --- |
| [地图频道](../extensions/RatLab.Rooms/RoomSync.cs) | 频道名里有完整版本号。名字不同就收不到，房主改用原版餐厅 |
| [对局频道](../src/RatLab.Advanced/Network/Session.cs) | 房主开局先核对版本，不同就不开职业和任务，也不发消息 |
| 房规里的翻译标签 | 双方同版才使用 |
| 其他四个 DLL 里的类和词表 | 只随同一个包使用。只换了一部分文件时，[启动检查](../src/RatLab.API/PluginPatches.cs)停用旧的那个。四个插件类都是 `internal`，BepInEx 加载时[不看是否公开](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx/Bootstrap/Chainloader.cs) |

进阶对局使用完整版本号组成频道名。旧房主可能没有新版的版本核对，即使客机没有上报也会发送对局消息。新版客机不再注册旧频道。模拟测试把相同内容分别送入旧频道、不同补丁频道和当前频道，只有最后一种可以建立本次对局。跨版本的 Steam 对局仍未实测。

## 规则和理由

**平台**是游戏、BepInEx 或语言本身的限制，**规范**有公开出处，**实测**有记录，**自定**是我们自己选的。

| 编号 | 规则 | 理由 |
| --- | --- | --- |
| 1 | 只给同版读的频道，名字里写完整版本号，不留扩展字段 | 平台：NGO [直接丢弃没登记的消息名](https://github.com/Unity-Technologies/com.unity.netcode.gameobjects/blob/develop-2.0.0/com.unity.netcode.gameobjects/Runtime/Messaging/CustomMessageManager.cs)。自定：房主要求全员同版 |
| 2 | 大厅频道名 `ratlab.lobby.4`、5 字节消息头、报告和汇总的格式不再改 | 自定：要靠它发现版本不同。读不了就会显示成「未上报」，像没装模组 |
| 3 | 大厅要加东西，用新的消息类型或新的模块条目。不认识的类型忽略，不认识的条目照常显示，两者都不能当成允许开玩法 | 规范：[TLS 1.3 第 9.3 节](https://www.rfc-editor.org/rfc/rfc8446.html)要求服务器忽略不认识的扩展 |
| 4 | 各端必须一致的改动靠版本号表示，不另加「必须认识」的标记。版本不同就回退原版，说出是谁 | 规范：[PNG](https://www.w3.org/TR/png-3/) 遇到不认识的关键块必须报错。自定：我们整版比较，一个版本号就够 |
| 5 | 公开发布后，重新打包要用新版本号 | 各端只比较版本文字，分不出同号的两份文件（自定） |
| 6 | 断线原因那句英文不改 | 自定：已发布的客机逐字比较 |
| 7 | 设置的键名、地图编号和模式编号只增不改，退役后不再使用 | 规范：[protobuf](https://protobuf.dev/programming-guides/proto3/) 规定编号不能复用。平台：BepInEx [保留不认识的键](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx/Configuration/ConfigFile.cs) |
| 8 | `.room` 首行固定格式号 `RatLab.Rooms/1`，改语法时另开版本，保留旧格式读取 | 旧版可在首行拒绝未知格式，避免误读 |
| 9 | 公开成员不改名、不删、不改签名。[`Panel.Version`](../tests/RatLab.ContractCheck/PublicApi.cs) 随版本更新，其他常量值、枚举值和参数默认值不改 | [.NET 兼容规则](https://learn.microsoft.com/en-us/dotnet/core/compatibility/library-change-rules)说明了改动的影响。[常量会编进对方的 DLL](https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/classes-and-structs/constants)，运行时查已加载的核心版本用 [`Panel.RuntimeVersion`](api.md#查询开局模块) |
| 10 | GUID 和 DLL 文件名不改 | 平台：BepInEx [按 GUID 找依赖](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx/Bootstrap/Chainloader.cs)，[按程序集名找 DLL](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx.Preloader/Entrypoint.cs) |

**数字从哪来**

| 数字 | 理由 |
| --- | --- |
| 大厅消息头 5 字节 | 自定：1 字节类型区分报告和汇总，4 字节非零标识用来丢掉上次进厅的迟到消息 |
| 每人的模块清单，收发都是 2 KiB（自定） | `1.0.0` 的六个内置模块合计 117 字节，含 5 个分隔符。相同版本号、GUID 长 64 个字符的扩展每个再占 71 字节，原来的 512 字节能加 5 个，2 KiB 能加 27 个。测试覆盖 2,048 和 2,049 字节 |
| 成员最多 32 人 | 自定：等于「总人数」设置的上限 |
| 成员编号最多 20 位 | 平台：NGO 的连接编号是 `ulong`，最大值正好 20 位 |
| 房规正文收 64 KiB，发 32 KiB | 自定：v55 全文峰值 15,739 字节，已经贴着原来的 16 KiB，外部插件的页会最先被丢掉。发的一方先翻一倍，收的一方再留一倍给以后的版本 |
| 插件编号只用字母、数字、点、横线和下划线，版本只用数字和点 | 平台：不符合的插件 [BepInEx 不加载](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx/Bootstrap/Chainloader.cs) |
| 插件编号最长 64 个字符 | 自定，**没找到选这个数的理由** |
| [地图消息](protocol.md#消息与编号)共用 6 字节头 | 操作和网络房型各 1 字节，种子或局次编号 4 字节。只有房型 0 的 `Offer` 追加 1～1024 字节图纸，超限、缺图或其他消息带尾部均拒收 |
| 对局消息头 5 字节 | 自定：4 字节局次用来丢掉上一局的迟到消息，1 字节[种类](protocol.md#消息)决定正文怎么读。频道名已经隔开版本，可靠通道管顺序和重复，所以没有版本号、序号和长度字段 |
| 职业附加数据最多 256 字节 | 自定，来源见[联机](role-api.md#联机)。超了在发送那台电脑上当场抛错 |
| 大厅重试间隔 2～30 秒，建图最多等 15 秒 | 自定，**没找到选这些数的理由**。只在本机计时，可以改 |

**收的上限发布后不再改，发多少以后哪一版都能调。** 收的一方按自己那一版的上限拒收，第一版会一直按上表的数拒收。

**传输层装得下。** 大厅汇总按收件人分别发送，连消息头、成员行、空行和房规在内，最多收 `5 + 32 × (20 + 1 + 2048 + 1) + 1 + 65536 = 131782` 字节，本版最多发 `5 + 32 × (20 + 1 + 2048 + 1) + 1 + 32768 = 99014` 字节。

- NGO 的非分片消息[连头最多 1,296 字节](https://github.com/Unity-Technologies/com.unity.netcode.gameobjects/blob/develop-2.0.0/com.unity.netcode.gameobjects/Runtime/Messaging/NetworkMessageManager.cs)，超了发送时就报错。所以清单和汇总都走 `ReliableFragmentedSequenced`，它在 NGO 里不设上限。
- 游戏自带的 Facepunch 传输层把这一整包原样交给 Steam，自己不拆包，收包缓冲按实际长度扩大。
- Steam 单条消息的收发上限和待发缓冲[默认都是 512 KiB](https://github.com/ValveSoftware/GameNetworkingSockets/blob/master/include/steam/steamnetworkingtypes.h)，由它拆包和重组。
- 前两条查的是游戏 Build 27255890 的程序集，读代码得出。满额清单和 32 KiB 房规还没有在真实 Steam 连接上发过。

## 想改的时候怎么做

**给大厅加信息。**

1. 各端必须一致的，不用加，版本号已经管住了。
2. 只是多告诉对方一声的，用新的消息类型 3，或者上报一个新条目。对方不认识时，本机也要照常工作。
3. 房规页可以加新的行和新的列。读不懂的行，客机跳过并在那一页写明有几行没显示；行尾多出来的列按开头认，不认识的不管。管层级的 `P`、`F`、`E` 三种行不能加：旧版跳过一个陌生的开头，会在它的收尾处退错一层，整份房规都读不出来。规则见[字段怎么分层](role-api.md#字段怎么分层)。

**改对局消息或地图消息。** 频道名从完整版本生成。新增对局消息时，在 [`Message`](../src/RatLab.Advanced/Network/Message.cs) 里登记种类，按方向约定正文。变更同步更新[协议](protocol.md#消息)、[布局断言](../tests/RatLab.Tests/RosterTests.cs)和[探针长度表](../tests/RatLab.LocalPair/Wire.ps1)。开发中的同号包仍可能内容不同，验收以同一份归档摘要为准。

`TaskFeatures` 从 `byte` 扩为 `ushort` 后，含 5 字节头的 `State` 和 `Tasks` 分别为 310、35 字节。旧的 309、34 字节帧不能混用。消息 20 按方向验长，客机到房主是 13 字节的抽纸请求，反向是 5 字节的[飘纸通知](protocol.md#抽纸与取纸)。`PaperEffect` 是探针区分方向的名称，线上两者都用 `Paper`。复核旧包时用该批的长度表和检查器。

**加设置。** 合入前把键名想好，公开后不能改。首次启动会把默认值写进玩家的文件，所以以后改默认值，老玩家不会跟着变。以后哪一版改了默认值，老玩家存的旧值在房规板上会钉上「改过」的图钉，旁边写着新的默认值，逐行、整页或全部恢复都行。

**加地图或模式编号。** 从最大的号往后加，不填空位。`Room` 从 [`ShortcutRoute.LastRoom`](../extensions/RatLab.Rooms/NativeShortcutRoute.cs) 往后加，23 已分给「没画完的餐厅」。新增扩建房时还要改 [RoomsPlugin](../extensions/RatLab.Rooms/RoomsPlugin.cs) 的 `ReorderSelected`，它现在把 7 以上都当成整厅重排。

**退役设置或编号。**

- 设置：不再绑定就行，旧值会留在玩家的文件里。这个键名以后不能再用。
- [RoomsPlugin](../extensions/RatLab.Rooms/RoomsPlugin.cs) 只绑定 `[Match] Mode`、`Room`、`Screen`。旧的 `Layout`、`Drawing` 即使留在配置文件中也不生效。`Mode = 2` 只读房主自带图，旧 `Mode = 3` 回到 0。
- [地图配置](../extensions/RatLab.Rooms/NativeShortcutRoute.cs)先用 `NormalizeRoom` 归并旧号，再按 `ConfigRooms()` 校验。旧 `Room = 8～10、12～16、22` 归到 7「每晚都不一样」，实际房型和布局号保留。无效编号回到首项 0，在单间扩建时表示随机。

**从旧开发版升级。** 整套更换同批六个插件，检查 `RatLab.MapLoader.dll` 是否重复，保留个人图纸和配置。退回五插件版本时先移出 MapLoader 及依赖它的示例，再整套恢复目标版本。

**改 `.room` 语法。** 新格式另加常量和读取入口。保留 `RoomLayout.FormatHeader`、`RoomLayout.MaxBytes`、`/1` 解析器及样例，同步更新[编辑器](../extensions/RatLab.Rooms/Editor/room-editor.html)和[作者指南](modding.md#5-做一张地图)。

**加公开成员。** 加新方法或新重载，不给旧方法追加可选参数。交给第三方实现的接口不加成员，另开一个接口。枚举只在末尾加。

**删公开成员。** 先标 `[Obsolete]` 并写明用什么代替，至少保留一个公开版再删。[SemVer](https://semver.org/) 也要求先弃用再删除，保留一个公开版是自定的。改动写进[变更记录](../CHANGELOG.md)，并说明外部插件要不要重新编译。

**给设置改名。** 只改显示名时改词表。改代码时保留原配置节名和键名，否则旧值不会生效。[职业参数](../src/RatLab.API/Role.cs)用 `RoleInfo.Name` 作节名、`RoleNumber.Key` 作键名，例如牧羊人的「报点后传送时限」是 `[shepherd] swap`。牌率用 [`TarotCard` 成员名](../src/RatLab.Advanced/Settings/TarotOptions.cs)，通用冷却用 [`Tuning` 字段名](../src/RatLab.Advanced/Settings/SkillOptions.cs)。

## 由什么检查

下表列出检查入口。是否已经在目标批次运行，以[验证记录](verification.md)为准。

| 规则 | 已经有的检查 | 还缺的 |
| --- | --- | --- |
| 1 | [打包脚本](../eng/package.py)核对两个版本化频道。[布局断言](../tests/RatLab.Tests/RosterTests.cs)核对每种正文的字段紧挨着排，中间没有空隙。旧频道和不同补丁另有[会话测试](../tests/RatLab.Tests/Transport/SessionTests.cs) | 跨机实测 |
| 2 | [大厅测试](../tests/RatLab.Tests/Transport/LobbySyncTests.cs)核对频道名、消息头和两种正文。[契约检查](../tests/RatLab.ContractCheck/Program.cs)再查成品里的频道名 | 无 |
| 3 | [大厅测试](../tests/RatLab.Tests/Transport/LobbySyncTests.cs)包含未来模块、未知消息类型和不同版本。另核对清单超限和连接编号复用 | 以后新增可跳过的项目时补拒收和跳过对照 |
| 4 | 大厅测试和生命周期场景核对先查核心、再查玩法，提示写出是谁 | 无 |
| 5 | 无 | 只能发布时人工核对 |
| 6 | 成品检查固定断线英文和收发两端的比较。[三端探针](../tests/RatLab.LocalTrio/README.md#中途加入)核对弹窗和返厅再入 | 同批跨电脑复核 |
| 7 | 按[设置清单](../tests/RatLab.LobbyPair/ReleaseConfigKeys.txt)核对随包六个插件的 133 个键，Rooms 只绑定 `Mode`、`Room`、`Screen`。[房型检查](../extensions/RatLab.Rooms/tests/Program.cs)核对配置、房型和布局的映射 | 用旧配置复核升级和重载 |
| 8 | [图纸测试](../tests/RatLab.Tests/MapLoaderRoomFileTests.cs)核对 `/1` 样例、通行、导入与错误码，拒绝未知格式 | 核对房主导入与客机接收同一图纸 |
| 9 | [公开接口检查](../tests/RatLab.ContractCheck/PublicApi.cs)对比 `RatLab.API` 和 `RatLab.MapLoader` 的真实成员，包含枚举值、可选参数和给已发布接口新增的必需成员。成品检查另查其余四个插件类没有公开 | 发布后保留上一版第三方 DLL 实测 |
| 10 | 成品检查固定六个插件的 GUID，打包脚本固定 DLL 文件名 | 无 |

`IRestaurantLayout` 和 `IRestaurantRules` 只协调[内置餐厅布局](architecture.md#跟随原餐厅的布局)，不在规则 9 的公开接口内。

## 考虑过，不做

再提之前，先给出新的理由。

- **给地图消息加扩展字段。** 不同版本收不到彼此的地图消息，加了没人读。
- **开局前协商各自支持什么。** 同版支持的东西一样，不同版本来就回退。
- **不同版本同局。** 房主定了全员同版。
- **把 `AssemblyVersion` 固定成 `1.0.0.0`。** 我们的 DLL 没有强名称签名。这种情况下 [Unity 的 Mono](https://github.com/Unity-Technologies/mono/blob/unity-6000.0-mbe/mono/metadata/appdomain.c) 和 [BepInEx](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx.Preloader/Entrypoint.cs) 都接受同名的其他版本，[微软文档](https://learn.microsoft.com/en-us/dotnet/standard/library-guidance/versioning)也这么写。这是读源码得出的，没有实机试过。
- **做一套设置迁移。** 键名和编号不改，就没有要迁移的东西。
- **降级时自动改回原版餐厅。** 旧版会按自己的可选值处理不认识的地图编号，可能覆盖存下的编号。降级前先按[中文安装说明](install.md)或[英文指南](install.en.md)备份设置。
