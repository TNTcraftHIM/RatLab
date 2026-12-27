# Base API 扩展手册

## 生成一个能编译的模块

先执行 [本机依赖准备](maintenance.md)。从仓库根目录运行下列命令。

~~~powershell
./eng/new-module.ps1 -Name RoundNotes
dotnet build extensions/RatLab.RoundNotes -c Release
~~~

生成器只创建新目录，拒绝重复名称、保留名称和路径字符。样例在普通对抗开始时输出局号和厨师数。实验插件不会自动进入解决方案、打包目录或游戏目录。调试时将生成的 DLL 与 API 放在测试安装的 `BepInEx/plugins`，退出后移走样例即可。

## 可复用接口

| 接口 | 生命周期 | 用途 |
| --- | --- | --- |
| `Panel.Id` | 插件发现 | 在类上写 `[BepInDependency(Panel.Id)]` |
| `Panel.RoomOptions` | 主菜单和房主房间设置 | 绘制通用选项，`Hosting` 表明已经建房，`Present` 含房主 |
| `Panel.GameOptions` | 主菜单和房主对抗设置 | 用 `Note`、`Toggle`、`Step` 绘制玩法相关选项 |
| `Panel.Notify(message)` | 本机普通对抗 | 用游戏原版消息组件短暂提示，不向其他人广播 |
| `Round.Id` | 房主生成世界后递增 | 只供本地重置，不用作跨端协议编号 |
| `Round.Active` | 当前帧 | 只在房主普通对抗、结果尚未确定时为真 |
| `Round.Started` | 世界初始化后 | 清空上一局缓存，按实际到场玩家初始化技能 |
| `Round.Taunted` | 房主执行嘲讽后 | 每玩家每帧最多一次，仍须由使用者判定职业、状态和资源 |
| `Capture.GuardThisRound()` | 仅当局 | 启用双向持有者检查，防两名厨师同时拿走同一只鼠 |
| `Capture.TryEscape(rat, disarmSeconds, safeSeconds)` | 仅当局 | 成功解绑返回真。检查原版允许放下标识，失败不应扣资源 |
| `Capture.BlockSecondsLeft(chefId, extraSeconds = 0)` | 仅当局 | 当前厨师剩余禁抓秒数。可从同一时间点向后推算短期保护，不改变原禁抓时长 |

## 接入原则

- 在 `Awake` 订阅，成对退订。BepInEx 插件默认随进程运行。变更 DLL 后完整退出游戏再启动。
- 本地显示和联网效果分开。API 提示只在本机显示，不能当作客户端已经收到规则的凭据。
- `Round.Started` 发生时尚未完成所有客户端的开场展示。首次需要角色或门时检查对象是否存在且已生成。
- 房主扩展复用原版表达能力。若规则依赖客机上的输入、专用界面或移动变化，应放在全员模块，明确确认后再执行。
- 若只是新增一个调节项，优先放在已存在的对应模块。独立分发、独立开关或需要独立安装边界时再提取插件。
