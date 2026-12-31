# 茶歇示例 · Tea Break 1.1.0

这个 BepInEx 插件演示如何分享大厅设置并在开局时核对版本。它只保存房规并写一条检查日志，不会计时或播放声音。

## 构建与试用

将本目录连同 `Text/` 复制到仓库外，使用 .NET SDK 10。把 `GameDir` 换成已装好 BepInEx 和 Rat Lab 的游戏测试目录。项目只引用已安装的 DLL。需要带有 `LobbyModule` 的 RatLab.API，编译和开房用同一版。

```powershell
dotnet build ./TeaBreak.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
```

房主和客机先装好同版 RatLab.API 和 RatLab.Config。将 `bin/Release/netstandard2.1/Example.TeaBreak.dll` 放入测试目录的 `BepInEx/plugins/`。

1. **先只给房主装示例。** 在普通对抗大厅按 **F8 → 更多 → 茶歇示例**。「茶歇提醒」旁的开关管启停，下面的「提醒参数」调间隔和位置。客机只读查看房主原文。开局后查看房主的 `BepInEx/LogOutput.log`，会记录首个未通过版本核对的玩家和原因。
2. **再让全员装同版示例并重启。** 在 **F8 → 玩家** 查找 `example.teabreak`。让客机切换语言，核对页面和选中项随本机语言显示，数值仍由房主决定。版本核对通过时，房主的开局日志会列出 API 和示例版本。核对结果不影响开局。

## 双语词表

[TeaBreak.csproj](TeaBreak.csproj) 将 [Text/teabreak.tsv](Text/teabreak.tsv) 嵌入示例 DLL，资源名为 `RatLab.teabreak.tsv`。仓库已自动收录词表，所以项目先移除该条目，再按独立项目的方式收录一次。部署时只复制 DLL。

`new TextTable(typeof(TeaBreak), "teabreak")` 从插件自己的程序集中按 `RatLab.<表名>.tsv` 取表。改名时同步修改 `LogicalName` 和构造参数，注意大小写。表格使用 UTF-8 和制表符，保留 `key` 和 `English` 列。繁中沿用简中，其他未覆盖语言显示英文。

启动时只绑定配置键、默认值和范围。页面和选项传词条键，绘制时用 `Label`，写日志时用 `Format`。这样换语言后仍能读到当前译文。客机缺少同版词表或翻译标签时显示房主原文。

## 接入自己的模组

- 将 `example.teabreak` 换成自己的唯一 GUID。插件类上的 `[LobbyModule]` 主动把 BepInEx 声明的 GUID 和版本加入大厅清单，供房主和上报清单的玩家查看。只分享设置页时可省略这个标记和版本检查。
- 房主在普通对抗的 `Round.Started` 中调用一次 `Panel.MatchVersionIssue(Id, Version)`，沿用 `BepInPlugin` 的两个常量。返回 `null` 表示版本自报一致，不能证明 DLL 内容相同。清单过长也可能漏报。
- 用 `Config.BindOptions` 一起绑定同一份配置的初始值。自动保存开启时，新增多个键只在绑定成功后保存一次。日常编辑继续写对应的 `ConfigEntry.Value`。
- 在 `OnEnable` 调用 `Panel.RegisterOptions`，在 `OnDisable` 释放注册句柄。默认可在标题页预设，在对抗大厅调整。传入 `versusOnly: false` 后，合作大厅也显示。
- 大厅同步也会调用绘制函数。只在控件返回值变化时写配置，避免在绘制时直接执行玩法逻辑。标题和子页键请保持稳定，同一父页内的键必须唯一。

## Build and try it

Tea Break saves lobby settings and logs one version check per Versus round. It does not run a timer or play sounds.

Copy this folder, including `Text/`, outside the repository. Run the command above with .NET SDK 10 and point `GameDir` at your test installation. Only installed DLLs are needed. Build and play with the same RatLab.API version that exposes `LobbyModule`. All players need matching RatLab.API and RatLab.Config.

1. **Install the example on the host only.** Copy `bin/Release/netstandard2.1/Example.TeaBreak.dll` to `BepInEx/plugins/`. Open **F8 → More → Tea Break** in a Versus lobby. The switch beside **Break reminder** turns it on, and **Reminder settings** below it sets the interval and position. Guests see the host’s original wording and cannot edit settings. At round start, the host’s `BepInEx/LogOutput.log` identifies the first player whose versions could not be confirmed and explains why.
2. **Install the same example on every PC and restart.** Find `example.teabreak` under **F8 → Players**. Switch languages on a guest PC. Labels and the selected position should follow that language while the values stay with the host. When all reports match, the host logs both versions. The check never blocks the round.

## Translations

[TeaBreak.csproj](TeaBreak.csproj) embeds [Text/teabreak.tsv](Text/teabreak.tsv) as `RatLab.teabreak.tsv`. It first removes any entry inherited from the repository so the DLL contains one copy in either build. Distribute just the DLL.

`new TextTable(typeof(TeaBreak), "teabreak")` looks up `RatLab.<name>.tsv` in the plugin assembly. Keep the name and case in sync with `LogicalName`. Use UTF-8, tabs and the required `key` and `English` columns. Traditional Chinese uses Simplified Chinese here. Other unsupported languages use English.

Bind only configuration keys, defaults and ranges at startup. Pass keys for pages and choices, call `Label` when drawing and `Format` when logging. Guests without a matching table or translation tag see the host’s wording.

## Adapt the example

- Use your own unique GUID. Adding `[LobbyModule]` to the plugin class opts its BepInEx GUID and version into the lobby list shared with the host and other reporting players. For settings alone, omit the attribute and the version check.
- The host calls `Panel.MatchVersionIssue(Id, Version)` once in `Round.Started` using the same constants as `BepInPlugin`. A `null` result means everyone reported matching API and plugin versions. It does not verify DLL contents. Long reports can omit a plugin.
- Bind settings with `Config.BindOptions`. Register the page and subscribe in `OnEnable`, then dispose and unsubscribe in `OnDisable`. Lobby snapshots also call the drawing code, so save only changed values and keep gameplay out of those callbacks.
