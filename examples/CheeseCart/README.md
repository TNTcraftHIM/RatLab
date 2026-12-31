# 奶酪车示例 · Cheese Cart 1.0.0

这个独立的外部 BepInEx 插件演示下游载具扩展如何依赖另一个外部基座插件（[VehicleBase](../VehicleBase/README.md)）：向 `Vehicles.Register` 注册 `"cheese-cart"`，并用 5 参数重载 `Panel.RegisterOptions(Id, Text, "title", DrawPage, VehicleBasePlugin.Id)` 把自己的 F8 设置页挂在 `example.vehiclebase` 页签下方。

## 构建顺序与安装

**先构建并安装 `VehicleBase`，再构建 `CheeseCart`。**

将 [VehicleBase](../VehicleBase/README.md) 和本目录（连同 `Text/`）复制到仓库外，使用 .NET SDK 10。项目只引用已发布的 `RatLab.API.dll` 与 `Example.VehicleBase.dll`（无 `<ProjectReference>`）。

```powershell
# 1. 先构建载具基座并放入测试目录的 BepInEx/plugins/
dotnet build ../VehicleBase/VehicleBase.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
Copy-Item ../VehicleBase/bin/Release/netstandard2.1/Example.VehicleBase.dll "D:\Games\RatLabTest\BepInEx\plugins\"

# 2. 再构建奶酪车扩展（默认从 $(GameDir)/BepInEx/plugins/Example.VehicleBase.dll 读取，也可用 -p:VehicleBaseDll=... 覆盖）
dotnet build ./CheeseCart.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
Copy-Item ./bin/Release/netstandard2.1/Example.CheeseCart.dll "D:\Games\RatLabTest\BepInEx\plugins\"
```

需要与带有 5 参数 `Panel.RegisterOptions(id, words, title, draw, under)` 重载的 `RatLab.API.dll` 配套编译与运行。若真实扩展会访问 Unity 物理组件（如 `CharacterController`、`Collider`），再在 `.csproj` 补充 `$(Managed)/UnityEngine.PhysicsModule.dll`。

## 验证要点

1. **F8 嵌套页签**：同时放入 `Example.VehicleBase.dll` 和 `Example.CheeseCart.dll` 后，进入对抗大厅按 **F8**。**载具基座** 会升为独立顶层页签，左侧列出 **奶酪车** 与 **载具基座**；点选 **奶酪车** 可调整独立保存于 `example.cheesecart.cfg` 的 `启用奶酪车`（默认开）与 `乘车时长（秒）`（默认 `6`，范围 `3..20`）。
2. **`Round.Occupy` 保护**：在普通对抗中保持基座的 `嘲讽上下车（测试）` 开启，让老鼠按嘲讽键乘上奶酪车。此时基座对这只老鼠调用 `Round.Occupy(rat)`，使其带上 `Situation.Away`：该鼠无法施放自身职业技能，其他职业（如放逐、决斗、塔罗等）也无法将其选为目标；再次嘲讽或到达乘车时长上限后自动释放句柄。
3. **双语词表与版本核对**：[CheeseCart.csproj](CheeseCart.csproj) 将 [Text/cheesecart.tsv](Text/cheesecart.tsv) 嵌入为 `RatLab.cheesecart.tsv`。标注 `[LobbyModule]` 后，可在 **F8 → 玩家** 核对 `example.cheesecart` 版本并在房主开局日志中看到 `Panel.MatchVersionIssue` 结果。

## Build order and try it

Cheese Cart is a standalone external add-on plugin that depends on [VehicleBase](../VehicleBase/README.md). It registers the `"cheese-cart"` spec with `Vehicles.Register` and nests its F8 settings page under `VehicleBasePlugin.Id` using the 5-parameter overload `Panel.RegisterOptions(Id, Text, "title", DrawPage, VehicleBasePlugin.Id)`.

**Build and install `VehicleBase` first, then `CheeseCart`.** Only published DLLs (`RatLab.API.dll`, `Example.VehicleBase.dll`, `BepInEx.dll`, and Game/Unity assemblies) are referenced — no `<ProjectReference>`. By default `CheeseCart.csproj` reads `$(GameDir)/BepInEx/plugins/Example.VehicleBase.dll` (override with `-p:VehicleBaseDll=...` if needed):

```powershell
# 1. Build VehicleBase and copy Example.VehicleBase.dll to BepInEx/plugins/
dotnet build ../VehicleBase/VehicleBase.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
Copy-Item ../VehicleBase/bin/Release/netstandard2.1/Example.VehicleBase.dll "D:\Games\RatLabTest\BepInEx\plugins\"

# 2. Build CheeseCart and copy Example.CheeseCart.dll to BepInEx/plugins/
dotnet build ./CheeseCart.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
Copy-Item ./bin/Release/netstandard2.1/Example.CheeseCart.dll "D:\Games\RatLabTest\BepInEx\plugins\"
```

Build and run against a `RatLab.API.dll` that exposes the 5-parameter `Panel.RegisterOptions(id, words, title, draw, under)` overload. If a real vehicle add-on accesses Unity physics types (`CharacterController`, `Collider`, etc.), also add `$(Managed)/UnityEngine.PhysicsModule.dll` to `.csproj`.

## Verification

1. **Nested F8 tab**: With both `Example.VehicleBase.dll` and `Example.CheeseCart.dll` installed, press **F8** in a Versus lobby. **Vehicle Base** becomes its own top-level tab listing **Cheese Cart** on the left, with its own `Enable Cheese Cart` toggle (default on) and `Ride duration (s)` step (`3..20`, default `6`) persisted via `Config.BindOptions`.
2. **`Round.Occupy` protection**: In a Versus round with Vehicle Base's `Taunt to board/dismount (test)` enabled, taunt as a rat to board the Cheese Cart. Vehicle Base calls `Round.Occupy(rat)` so the seated rat carries `Situation.Away`, blocking its own role skill and preventing other roles from targeting it until dismount or timer expiry.
3. **Bilingual table & version check**: [CheeseCart.csproj](CheeseCart.csproj) embeds [Text/cheesecart.tsv](Text/cheesecart.tsv) as `RatLab.cheesecart.tsv` (UTF-8, tab-separated `key`, `Chinese (Simplified)`, `English`), and `[LobbyModule]` reports `example.cheesecart` for `Panel.MatchVersionIssue`.
