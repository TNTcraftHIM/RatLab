# 茶歇示例

这个 BepInEx 插件演示第三方模组如何把开关、两层详情页、数字和文字选项放进 Rat Lab 的大厅设置。示例只保存房规，不会实际计时或播放声音。

## 构建

将本目录放在独立项目中，使用 .NET SDK 10。把下面的路径替换为装有 BepInEx 和 Rat Lab v23 的游戏副本目录。

```powershell
dotnet build ./TeaBreak.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
```

只需把生成的 `bin/Release/netstandard2.1/Example.TeaBreak.dll` 放入房主测试副本的 `BepInEx/plugins`。两端都要有同版 RatLab.API 和 RatLab.Config。普通对抗大厅按 F8，选择「茶歇示例」，点击「茶歇提醒」左侧名称进入下一页。右侧开关独立操作。「提醒参数」可调整间隔与位置。客机能查看房主发布的当前值，无需安装本例。

## 接入自己的模组

- 将 `example.teabreak` 换成自己的唯一 GUID。入口 ID 无须以 `ratlab.` 开头。
- 在 `OnEnable` 调用 `Panel.RegisterOptions`，在 `OnDisable` 释放注册句柄。默认入口只在对抗模式下展示。通用选项可传 `versusOnly: false`。
- 大厅同步也会调用绘制函数。只在控件返回值变化时写配置，避免在绘制时直接执行玩法逻辑。标题和子页键请保持稳定，同一父页内的键必须唯一。
- 第三方设置页可以随大厅快照同步。插件的代码、游戏资源与局内效果仍由插件作者负责分发和同步。
