# 胡椒鼠示例 · Pepper Rat 1.0.0

这个独立 BepInEx 插件演示如何只引用已发布的 `RatLab.API.dll` 登记一个鼠方主动职业（`RoleSide.Rats`、`RoleDuty.Support`）。按下技能键后，优先对准星选中的厨师、否则对距离内最近的厨师撒出胡椒，使其在一段时间内无法抓鼠并收到提示。

## 构建与试用

将本目录连同 `Text/` 复制到仓库外，使用 .NET SDK 10 构建。把 `GameDir` 指向已安装 BepInEx 和 Rat Lab 的游戏测试目录；如果 `RatLab.API.dll` 放在别处，可额外传入 `ApiDll`。项目只引用游戏、Unity（含提供 `CharacterController` 的 `UnityEngine.PhysicsModule.dll`）、BepInEx 与 `RatLab.API.dll`，不引用仓库源码。

```powershell
dotnet build ./PepperRat.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
```

```powershell
dotnet build ./PepperRat.csproj -c Release "-p:GameDir=D:\Games\RatLabTest" "-p:ApiDll=D:\Tools\RatLab.API.dll"
```

房主和客机先装好同版核心包（含 `RatLab.API`、`RatLab.Config`、`RatLab.Advanced`），再将 `bin/Release/netstandard2.1/Example.PepperRat.dll` 放入测试目录的 `BepInEx/plugins/`。

1. **仅房主安装 / 仅客机安装。** 通过 `Roles.Register` 登记职业的插件会自动参与大厅核对，无需另外标注 `[LobbyModule]`。同房有任何玩家未安装或版本不一致时，胡椒鼠不会进入本局抽签，其他职业照常游玩，对局不会被拦截。
2. **全员安装同版后重启。** 房主在普通对抗大厅打开 **F8 → 老鼠 → 胡椒鼠**，可调整 `cooldown`、`range`、`block`。设置保存在 `example.pepperrat.cfg`，卸载后不会在 Rat Lab 配置文件里残留键。抽到胡椒鼠后，靠近厨师，按 **嘲讽键**（默认 **F**）撒胡椒。优先命中瞄准的厨师，没选中就命中范围内最近的一位。中招的厨师暂时抓不了鼠，左下角会用本机语言显示 `pepper.sneeze`。

## 双语词表

[PepperRat.csproj](PepperRat.csproj) 先移除仓库级通配条目，再将 [Text/pepper.tsv](Text/pepper.tsv) 嵌入程序集，资源名为 `RatLab.pepper.tsv`，复制出仓库独立构建时也只包含一份资源。

`new TextTable(typeof(PepperPlugin), "pepper")` 会按 `RatLab.<表名>.tsv` 查找嵌入词表。表格使用 UTF-8 编码和制表符分隔，必须包含 `key` 和 `English` 列，并至少提供职业名 `pepper`、动作说明 `pepper.use` 与每个已登记 `RoleNumber` 对应的 `pepper.<键名>`（本例为 `pepper.cooldown`、`pepper.range`、`pepper.block`）。文案中的 `{key}`、`{cooldown}`、`{range}`、`{block}` 会由运行底子按本局数值与按键自动填充，且数值均已除以 `scale`。

## Build and try it

This standalone BepInEx plugin shows how to register a Rat active role (`RoleSide.Rats`, `RoleDuty.Support`) referencing only the published `RatLab.API.dll`, BepInEx, and Game/Unity DLLs (including `UnityEngine.PhysicsModule.dll` for `CharacterController`). Pressing the skill key tosses pepper at the aimed chef — or the nearest chef within range — blocking grabs via `Capture.BlockGrabs` and notifying that chef via `SignalTo`.

Copy this folder, including `Text/`, outside the repository and build with .NET SDK 10 using the commands above (pass `-p:ApiDll=...` if `RatLab.API.dll` is outside `GameDir/BepInEx/plugins/`). Copy `bin/Release/netstandard2.1/Example.PepperRat.dll` into `BepInEx/plugins/` alongside matching Rat Lab plugins.

1. **Host-only or guest-only install.** Plugins that call `Roles.Register` participate in lobby version checks automatically without `[LobbyModule]`. If any player in the lobby is missing the plugin or has a different version, Pepper Rat is skipped from the round's draw while all other roles work normally.
2. **Matching install on every PC.** After restarting, the host can open **F8 → Rats → Pepper Rat** in a Versus lobby to toggle the role and tune `cooldown`, `range`, and `block` (saved in `example.pepperrat.cfg`). As Pepper Rat, get within range and press **Taunt** (default **F**) to throw pepper. You hit the chef you aim at or, if none is selected, the nearest chef in range. That chef temporarily can’t grab rats and sees `pepper.sneeze` in their own language.

## Translations

[PepperRat.csproj](PepperRat.csproj) removes any repository-inherited `.tsv` item and embeds [Text/pepper.tsv](Text/pepper.tsv) as `RatLab.pepper.tsv`, ensuring a single copy in both in-repo and out-of-repo builds.

`new TextTable(typeof(PepperPlugin), "pepper")` loads `RatLab.<name>.tsv` from the plugin assembly. Keep UTF-8 encoding, tab separators, and the required `key` and `English` columns, along with `pepper`, `pepper.use`, and `pepper.<number-key>` for every registered `RoleNumber`. Placeholders `{key}`, `{cooldown}`, `{range}`, and `{block}` are filled automatically using the round's scaled values.
