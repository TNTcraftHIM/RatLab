# 摇铃手示例 · Bell Chef 1.0.0

这个独立 BepInEx 插件演示如何只引用已发布的 `RatLab.API.dll` 登记一个有状态的外部厨师流派（`RoleSide.Chef`），涵盖以下接口能力：

- `Cooldown = null` 继承房主配置的厨师通用冷却（按开局鼠数自动换算，规则内可通过 `RoleLogic.Cooldown` 读取）；
- `Duration` 持续生效、`AllowWhile = Situation.Carrying` 允许在搬运鼠或物品时发动；
- `OnAgain` 手动提前收招并在 `OnStop` 中依据 `_manualCancel && Left > 0f` 通过 `Wait` 返还部分冷却（目标躲藏、昏迷或对局结束触发的自动收招不返还）；
- 通过 `[StructLayout(LayoutKind.Sequential)]` 非托管结构 `BellMark` 携带 `NetworkObjectReference` 进行 `SignalAll` 广播，被选中的老鼠在 `Received` 中用 `obj.IsOwner` 收到本地化警告；
- `RoleView` 的 `Target`、`Blocked`、`Hint`、`Status`、`Boost` 与 `OnReceive` 协同工作。

## 构建与试用

将本目录连同 `Text/` 复制到仓库外，使用 .NET SDK 10 构建。把 `GameDir` 指向已安装 BepInEx 和 Rat Lab 的游戏测试目录；如果 `RatLab.API.dll` 放在别处，可额外传入 `ApiDll`。项目只引用游戏、Unity（含 `UnityEngine.PhysicsModule.dll`）、BepInEx 与 `RatLab.API.dll`，不引用仓库源码。

```powershell
dotnet build ./BellChef.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
```

```powershell
dotnet build ./BellChef.csproj -c Release "-p:GameDir=D:\Games\RatLabTest" "-p:ApiDll=D:\Tools\RatLab.API.dll"
```

房主和客机先装好同版核心包（含 `RatLab.API`、`RatLab.Config`、`RatLab.Advanced`），再将 `bin/Release/netstandard2.1/Example.BellChef.dll` 放入测试目录的 `BepInEx/plugins/`。

1. **仅房主安装 / 仅客机安装。** 通过 `Roles.Register` 登记的厨师流派会自动参与大厅核对，无需标注 `[LobbyModule]`。若房内有人未装或版本不一致，摇铃手不会进入开局厨师候选，其余流派照常运行。
2. **全员安装同版后重启。** 在普通对抗大厅按 **F8 → 厨师** 可找到摇铃手并调整 `duration`、`range`、`boost`、`refund`（保存在 `example.bellchef.cfg` 中）。进入对局选中摇铃手后，瞄准可见且未躲藏的老鼠按冲刺键即可摇铃加速；生效期间再按可提前收铃并返还冷却，被点名的老鼠会收到 `bell.marked` 提示。

## 双语词表

[BellChef.csproj](BellChef.csproj) 先移除仓库级通配条目，再将 [Text/bellchef.tsv](Text/bellchef.tsv) 嵌入程序集，资源名为 `RatLab.bellchef.tsv`（注意表名与 `new TextTable(typeof(BellPlugin), "bellchef")` 一致，可与职业名 `"bell"` 不同）。

表格使用 UTF-8 编码和制表符分隔，包含 `key`、`Chinese (Simplified)` 和 `English` 列，提供 `bell`、`bell.use`、`bell.tip`、各已登记数值键 `bell.<键名>` 以及提示文案。由于本流派设置 `Cooldown = null` 继承通用冷却，无需在词表中提供 `bell.cooldown` 设置项名称，但在文案里仍可使用 `{cooldown}`（由地基填入本局通用冷却），以及 `{key}`、`{duration}`、`{range}`、`{boost}`、`{refund}`。

## Build and try it

This standalone BepInEx plugin demonstrates a stateful external Chef style (`RoleSide.Chef`) referencing only the published `RatLab.API.dll`, BepInEx, and Game/Unity DLLs (including `UnityEngine.PhysicsModule.dll` for `CharacterController`):

- `Cooldown = null` inherits the host's universal chef cooldown (scaled by starting rat count and readable via `RoleLogic.Cooldown`);
- `Duration` drives an active window while `AllowWhile = Situation.Carrying` allows casting while holding a rat or item;
- `OnAgain` cancels manually and `OnStop` checks `_manualCancel && Left > 0f` to refund part of `Wait` (automatic breaks from cover, stuns, or round end do not refund);
- `BellMark` (`[StructLayout(LayoutKind.Sequential)]` wrapping `NetworkObjectReference`) is broadcast via `SignalAll`, allowing the marked rat's PC to detect `obj.IsOwner` in `Received` and display `bell.marked`;
- `RoleView` exercises `Target`, `Blocked`, `Hint`, `Status`, `Boost`, and `OnReceive`.

Copy this folder, including `Text/`, outside the repository and build with .NET SDK 10 using the commands above (pass `-p:ApiDll=...` if `RatLab.API.dll` is outside `GameDir/BepInEx/plugins/`). Copy `bin/Release/netstandard2.1/Example.BellChef.dll` into `BepInEx/plugins/` alongside matching Rat Lab plugins.

1. **Host-only or guest-only install.** Chef styles registered via `Roles.Register` join lobby version checks automatically without `[LobbyModule]`. If any player lacks the plugin or runs a different version, Dinner Bell is omitted from the round's chef choices while everything else proceeds normally.
2. **Matching install on every PC.** Open **F8 → Chef** in a Versus lobby to toggle Dinner Bell and tune `duration`, `range`, `boost`, and `refund` (stored in `example.bellchef.cfg`). During a round, aim at a visible, uncovered rat and press Sprint to ring the bell for a speed boost; press again to cancel early and refund cooldown.

## Translations

[BellChef.csproj](BellChef.csproj) removes any repository-inherited `.tsv` item and embeds [Text/bellchef.tsv](Text/bellchef.tsv) as `RatLab.bellchef.tsv`, matching `new TextTable(typeof(BellPlugin), "bellchef")` (the table name does not have to match the role name `"bell"`).

Use UTF-8, tab separators, and the `key` and `English` columns, supplying `bell`, `bell.use`, and `bell.<number-key>` for every registered `RoleNumber`. Because `Cooldown = null` inherits the universal chef cooldown rather than registering a `cooldown` `RoleNumber`, no `bell.cooldown` setting label is needed, while `{cooldown}` still expands to the round's universal chef cooldown alongside `{key}`, `{duration}`, `{range}`, `{boost}`, and `{refund}`.
