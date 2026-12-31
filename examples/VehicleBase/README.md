# 载具基座示例 · Vehicle Base 1.0.0

这个独立的外部 BepInEx 插件不是职业，而是给其他扩展提供登记入口的最小载具基座：通过 `Panel.RegisterOptions` 提供 F8 设置页，对外暴露 `Vehicles` 与 `VehicleSpec`，并在房主端通过 `Round.Occupy` 将乘车中的老鼠标记为 `Situation.Away`。配套的下游载具扩展见 [CheeseCart](../CheeseCart/README.md)。

## 构建与安装

将本目录连同 `Text/` 复制到仓库外，使用 .NET SDK 10。把 `GameDir` 换成已安装 BepInEx 和同版 Rat Lab 的游戏测试目录。项目只引用已发布的 DLL（不引用仓库源码项目）。

```powershell
dotnet build ./VehicleBase.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
```

将 `bin/Release/netstandard2.1/Example.VehicleBase.dll` 复制到测试目录的 `BepInEx/plugins/`。随后再按 [CheeseCart 说明](../CheeseCart/README.md) 编译并放入 `Example.CheeseCart.dll`。

> 本示例只做状态占用与测试开关，不创建物理模型或刚体；如果真实载具插件需要访问 `CharacterController`、`Collider` 或 `Physics` 等 Unity 物理类型，请在 `.csproj` 中额外添加 `$(Managed)/UnityEngine.PhysicsModule.dll`（`Private="false"`）。

## 行为与验证

- **F8 设置页**：单独安装 `Example.VehicleBase.dll` 时，设置页位于 **更多** 页签，包含 `启用载具`（默认开）、`单次乘车上限（秒）`（默认 `8`，范围 `3..20`）和 `嘲讽上下车（测试）`（默认开）。再安装将自己挂在 `example.vehiclebase` 下的 [CheeseCart](../CheeseCart/README.md) 后，**载具基座** 会升为独立页签，左侧列出载具基座与挂接的扩展。
- **开局版本核对**：插件标注 `[LobbyModule]`，房主在普通对抗 `Round.Started` 中调用 `Panel.MatchVersionIssue(Id, Version)` 并将结果写入 `BepInEx/LogOutput.log`。
- **乘车占用（`Round.Occupy`）**：`Vehicles.TryBoard(rat, vehicleId, seconds)` 仅在房主普通对抗生效；若老鼠已上车或带有 `Away | Held | Caged | Trapped | Ghost` 情形则拒绝，否则调用 `Round.Occupy(rat)` 并记录到期时间。乘车期间该鼠带有 `Situation.Away`，自身无法施放职业技能，其他职业也无法选中它。
- **上下车。** 开启「嘲讽上下车（测试）」后，老鼠按嘲讽键乘上第一辆已启用的载具，再按一次下车。`Update()` 每帧检查乘客。乘车时间一到，或老鼠离场、昏迷、死亡、被抓或入笼时，基座就会调用 `Vehicles.Dismount(rat)` 让它下车。
- **换局与停用。** `Round.Ended` 时，`Vehicles.DismountAll()` 让所有乘客下车，释放全部 `Round.Occupy` 句柄。基座保留事件订阅，下一局继续响应嘲讽。停用或销毁插件时，`Cleanup()` 会让乘客下车并退订事件。

## 双语词表

[VehicleBase.csproj](VehicleBase.csproj) 将 [Text/vehiclebase.tsv](Text/vehiclebase.tsv) 嵌入程序集，资源名为 `RatLab.vehiclebase.tsv`。表格使用 UTF-8 与制表符，包含 `key`、`Chinese (Simplified)` 与 `English` 列。

## Build and try it

Vehicle Base is a standalone external BepInEx base framework plugin (not a role). It exposes `Vehicles` and `VehicleSpec` for downstream add-ons such as [CheeseCart](../CheeseCart/README.md), registers an F8 settings page via `Panel.RegisterOptions`, and marks seated rats as `Situation.Away` on the host with `Round.Occupy`.

Copy this folder, including `Text/`, outside the repository and build with .NET SDK 10 against a test game directory containing BepInEx and matching Rat Lab DLLs (only published DLLs are referenced — no `<ProjectReference>`):

```powershell
dotnet build ./VehicleBase.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
```

Copy `bin/Release/netstandard2.1/Example.VehicleBase.dll` into `BepInEx/plugins/`, then build and install [CheeseCart](../CheeseCart/README.md).

> This minimal sample only manages occupancy and test toggles without physics bodies. Real vehicle mods that touch `CharacterController`, `Collider`, or `Physics` should also reference `$(Managed)/UnityEngine.PhysicsModule.dll` (`Private="false"`) in their `.csproj`.

## Verification

- **F8 settings**: With only `Example.VehicleBase.dll` installed, the page lives under **More** (`Enable vehicles`, `Max ride duration (s)` `3..20` default `8`, `Taunt to board/dismount (test)` default on). Once [CheeseCart](../CheeseCart/README.md) registers under `example.vehiclebase`, **Vehicle Base** becomes its own top-level F8 tab listing the base and its add-ons on the left.
- **Version check**: Annotated with `[LobbyModule]`; the host logs `Panel.MatchVersionIssue(Id, Version)` on `Round.Started`.
- **Occupancy (`Round.Occupy`).** Only the host can call `Vehicles.TryBoard` successfully during a Versus round. It rejects seated rats and those with `Away | Held | Caged | Trapped | Ghost`. A seated rat has `Situation.Away` and can neither use role skills nor be targeted by them.
- **Boarding and dismounting.** With **Taunt to board/dismount (test)** on, press **Taunt** to board the first enabled vehicle. Press it again to dismount. `Update()` checks each frame and dismounts the rat if it despawns, gets stunned, dies, gets caught or caged, or runs out of ride time.
- **Round end and shutdown.** At `Round.Ended`, `Vehicles.DismountAll()` dismounts all passengers and releases every `Round.Occupy` handle. The plugin keeps its event subscriptions for the next round. Disabling or destroying the plugin calls `Cleanup()` to dismount all passengers and unsubscribe.
- **Bilingual table**: [VehicleBase.csproj](VehicleBase.csproj) embeds [Text/vehiclebase.tsv](Text/vehiclebase.tsv) as `RatLab.vehiclebase.tsv` (UTF-8, tab-separated `key`, `Chinese (Simplified)`, `English`).
