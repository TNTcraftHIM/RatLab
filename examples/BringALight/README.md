# 叼打火机回窝 · Bring a Light Home

[示例插件](BringALightPlugin.cs)用 `Tasks.Register` 给餐厅增加一个候选任务。任务揭晓后，叼着打火机回窝，**看到完成提示再松口**。打火机还能拿去点灯。若在窝里捡到了打火机，要先带出去再带回来。

## 构建与试用

把整个目录连同 [Text/](Text/) 复制到仓库外。用 .NET 10 SDK 构建，把 `GameDir` 换成已安装 BepInEx 和含任务接口的 Rat Lab 的隔离测试目录。若接口 DLL 在别处，用 `-p:ApiDll=路径` 指定。

```powershell
dotnet build ./BringALight.csproj -c Release "-p:GameDir=D:\Games\RatLabTest"
```

1. 全员将同一份 `bin/Release/netstandard2.1/Example.BringALight.dll` 放进各自的 `BepInEx/plugins/`，重启游戏。若有人缺报、版本不同或同版登记的任务名集合不同，房主会跳过这个插件的任务。
2. 房主开餐厅对抗，启用「任务异化」和「扩展任务池」，在 **F8 → 更多 → 职业与任务** 确认「叼打火机回窝」已勾选。场上有老鼠能拿的空闲打火机时才有机会抽到。
3. 任务揭晓后，先试空手回窝和叼别的东西回窝，都不应完成。再让客机老鼠从窝外叼着打火机回窝，等到完成提示再松口。检查两端提示、餐厅扣一颗星和送达者得分。重开一局，上一局的交付记录应清空。

`Location.Multiple` 让任务书显示多个地点。用侦察员试 `Nearest` 时，靠近一个空闲打火机，让队友拿走再放下。这个任务只向侦察提供最近的可拾取打火机，全部被拿走就返回空。若另一项任务更近，侦察会标那一项。各端按需查找打火机，每秒最多一次。每次查询都复核持有者和当前位置，卸载场景时清空缓存。

房主在原版结算循环之外轮询，先在窝外、再在窝里确认同一只鼠叼着同一个打火机。游戏负责扣星和记分。示例在 `Dispose()` 中清空交付记录，调用时机见[单任务作者指南](../../docs/modding.md#加一项餐厅任务)。

## How it works

Copy this directory, including [Text/](Text/), and use the build command above with a test copy of the game that has BepInEx and a Rat Lab build with the task API. Put the same `Example.BringALight.dll` in each player’s `BepInEx/plugins/` folder and restart. If a player’s report is missing, the plugin version differs or the same version registers a different set of task names, the host skips that plugin’s tasks.

Host a restaurant Versus round. Enable **Task variants** and **More tasks**, then check **F8 → More → Roles & Tasks → Bring a Light Home**. The task can enter the draw only if an unheld lighter is available for a rat to pick up.

Once the task appears, try returning empty-handed or carrying another item. Neither should count. Then have a guest carry a lighter home. **Hold on until the completion message appears.** If you found the lighter inside the nest, take it outside and bring it back. You can still use it afterward.

`Location.Multiple` tells the task book there are several possible locations. As a Scout, try `Nearest` near a loose lighter while a teammate picks it up and puts it back. This task returns the closest available lighter, or `null` if none is free. The Scout may mark another task if it is closer. Each PC scans on demand at most once per second, rechecks the holder and position on each query and clears its cache when the scene unloads.

The host polls outside the game’s scoring loop and must see the same rat carrying the same lighter outside the nest and then inside. Check that both players see the same finisher, the restaurant loses one star and the guest gets credit. Start another round to check that `Dispose()` cleared the delivery record. See the [task author guide](../../docs/modding.en.md#add-a-restaurant-task) for cleanup timing.
