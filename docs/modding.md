# 给 Rat Lab 写扩展

[English](modding.en.md)

Rat Lab 是 Rat Game 的非官方 BepInEx 模组。这页写给会一点 C#、装过 BepInEx 模组、第一次碰这个项目的人。从上往下做，先跑通一个样例，再改成自己的。

- **现在能做的。** 写一个插件，在开局、嘲讽、结束时做点事，加一页房规，或者把它挂在别的模组页签下。也可以注册新的老鼠职业和厨师流派。也能[画一张房主自带图](#5-做一张地图)，无需写插件。
- **目前没有公开接口的功能。** 向联机菜单注册地图、改职业抽签算法、添加新任务。详见[第 6 节](#6-现在还做不到的)。

本页按 1.0.0 本地候选源码写。仓库提供 TeaBreak、CellarSplit、PepperRat、BellChef、VehicleBase 和 CheeseCart 六个示例插件。示例尚未做跨电脑联机验收。

## 1. 搭好环境

需要四样东西：Windows x64 版 Rat Game，BepInEx 5.4.23.5，Rat Lab 的六个 DLL，[.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)。前三样按[安装说明](install.md)装好，先确认游戏能正常开。

编译时要引用的 DLL 在这些地方。「游戏目录」是 `Rat Game.exe` 所在的文件夹，「配置档」是模组管理器里当前 profile 的文件夹，在 r2modman 的设置页可以打开。管理器那一列按 r2modman 的安装规则写，Rat Lab 的包还没用管理器实测过，以你电脑上的实际位置为准。

| DLL | 手动安装 | 用模组管理器安装 |
| --- | --- | --- |
| `BepInEx.dll` | 游戏目录 `BepInEx\core\` | 配置档 `BepInEx\core\` |
| `RatLab.API.dll`，地图插件另用 `RatLab.MapLoader.dll` | 游戏目录 `BepInEx\plugins\` | 配置档 `BepInEx\plugins\TNTcraftHIM-RatLab\` |
| `Assembly-CSharp.dll`、`Unity.Netcode.Runtime.dll`、`UnityEngine.dll`、`UnityEngine.CoreModule.dll`；代码碰到 `CharacterController`、碰撞体或射线时（如 PepperRat、BellChef）另加 `UnityEngine.PhysicsModule.dll` | 游戏目录 `Rat Game_Data\Managed\` | 同左，仍在游戏目录 |

**先编译茶歇样例。** 把 [examples/TeaBreak](../examples/TeaBreak) 整个复制到仓库外，比如 `D:\Mods\TeaBreak`。留在仓库里会套上仓库自己的编译设置。然后打开 PowerShell。

~~~powershell
cd D:\Mods\TeaBreak
# 手动安装
dotnet build ./TeaBreak.csproj -c Release "-p:GameDir=D:\SteamLibrary\steamapps\common\rat game"

# 用模组管理器安装。三个路径都换成你自己的
$game = 'D:\SteamLibrary\steamapps\common\rat game'
$mods = 'D:\r2modman\RatGame\profiles\Default'
dotnet build ./TeaBreak.csproj -c Release "-p:GameDir=$game" "-p:BepCore=$mods\BepInEx\core" "-p:ApiDll=$mods\BepInEx\plugins\TNTcraftHIM-RatLab\RatLab.API.dll"
~~~

**再看它有没有加载。**

1. 退出游戏，把 `bin\Release\netstandard2.1\Example.TeaBreak.dll` 复制到上表的 `BepInEx\plugins\`。
2. 启动游戏，打开同一个 `BepInEx` 文件夹里的 `LogOutput.log`，搜 `Loading [Tea Break 1.1.0]`。有这一行就是加载了。没有就搜 `Could not load [Tea Break`，那一行写着缺哪个 GUID、至少要哪一版。
3. 开一间普通对抗大厅，按 **F8 → 更多**，列表里有「茶歇示例」。

## 2. 响应对局，加一页设置

下面是一个完整插件。被厨师抱住的老鼠每按一次嘲讽（默认 **F**），有 1/N 的机会挣脱，N 在设置页里调。N 设成 1 就是一按就松，方便试。复制一份 TeaBreak 文件夹，删掉 `TeaBreak.cs`，新建 `SlipperyRats.cs`。再把 `.csproj` 里的 `AssemblyName` 改成 `YourName.SlipperyRats`，`Version` 改成 `1.0.0`，编译命令不变。编译器报 CS0012，说某个类型所在的程序集没有引用时，把它点名的 DLL 从 `Rat Game_Data\Managed\` 照样加进 `.csproj`。

~~~csharp
using System;
using BepInEx;
using BepInEx.Configuration;
using RatLab.API;

namespace YourName;

[BepInPlugin(Id, "Slippery Rats", Version)]
[BepInDependency(Panel.Id, Panel.Version)]
public sealed class SlipperyRats : BaseUnityPlugin
{
    public const string Id = "yourname.slipperyrats", Version = "1.0.0";
    private ConfigEntry<int> _setting;
    private IDisposable _page;
    private int _odds;

    private void Awake()
    {
        _setting = Config.Bind("Rules", "Odds", 5, "被抱住的老鼠平均嘲讽几次能挣脱，0 为关");
        _page = Panel.RegisterOptions(Id, "滑溜溜", Draw);
        Round.Started += OnStarted;
        Round.Taunted += OnTaunted;
    }

    private void OnDestroy()
    {
        Round.Taunted -= OnTaunted;
        Round.Started -= OnStarted;
        _page?.Dispose();
    }

    private void Draw(Panel panel)
    {
        int odds = panel.Step("平均几次挣脱（0 为关）", _setting.Value, 0, 20);
        if (odds != _setting.Value)
            _setting.Value = odds;
    }

    private void OnStarted(GameManager game)
    {
        _odds = _setting.Value;
        Logger.LogInfo($"Round {Round.Id} started, odds 1 in {_odds}");
    }

    private void OnTaunted(RatController rat)
    {
        if (_odds > 0 && rat.IsHeldByChef && UnityEngine.Random.Range(0, _odds) == 0)
            Capture.TryEscape(rat, 1.25f, 0.5f);
    }
}
~~~

**哪些代码在谁的电脑上跑**

- `Round.Started`、`Round.Taunted`、`Round.Ended` **只在房主的电脑上触发**，而且只限普通对抗局。客机（加入房间的人）、合作、派对和测试局都收不到。客机上 `Round.Active` 永远是 `false`。
- 设置页也由房主调。客机按 F8 看到的是房主发来的文字，不会执行你的 `Draw`，也不用装你的插件。
- 大厅里 `Draw` 每秒会被调用好几次，页面没打开也一样。只在值变了时写配置，别在里面做别的事。开局时把设置记下来，整局都用这份。
- `Capture.TryEscape` 走游戏自己的放手动作。两个数字的意思是厨师 1.25 秒内不能再抓，这只鼠 0.5 秒内不会被抓。双方真的松开了才返回 `true`。
- Rat Lab 自己的职业也用嘲讽键。单独试你的插件时，先在 **F8 → 本局** 关掉「职业对抗」。

其他控件、子页和中英文词表见[设置接口](api.md#设置与规则的归属)和[多语言示例](localization.md#给扩展作者的最小例子)。事件的先后和重开时的处理见[房主对局事件](api.md#房主对局事件)。

## 3. 多人联机

全员要装同一版的 Rat Lab 六个插件。你的插件不一样，**有人没装也不会被拦下来**，游戏照常开。

| 谁装了你的插件 | 会怎样 |
| --- | --- |
| 只有房主 | 事件和设置页都正常。游戏自己会同步的动作，比如上面的放手，大家都看得到。你自己做的画面、声音和界面只有房主有 |
| 只有某个客机 | `Round` 事件不会触发，等于没装 |
| 全员 | 客机上多了你的代码，但它不知道房主那边发生了什么，要靠你发消息 |

**`[LobbyModule]` 做什么。** 写在插件类上面，装了你插件的人进大厅时，会把它的 GUID 和版本报给房主，大家能在 **F8 → 玩家** 里看到。它不会帮别人安装，也不会拦人。只在房主端生效、只有设置页、只改自己画面的插件都不用写。每人的清单最多 2 KiB，所有模组共用，放不下的会被略去，略去就算没装。

**怎么核对版本。** 全员都要装才玩得了时，给类加上 `[LobbyModule]`，在 `OnStarted` 里查一次，把结果存下来。

~~~csharp
string issue = Panel.MatchVersionIssue(Id, Version);
_everyoneReady = issue == null; // 自己加的 bool 字段，整局都看它
if (issue != null)
    Panel.Notify("本局没开滑溜溜 · " + issue);
~~~

返回 `null` 表示每个人报的 Rat Lab 核心接口和你的插件都是同一版。否则返回第一个有问题的玩家和原因。只有房主能查，`Round.Started` 结束后报告就清掉了，之后再查一定不通过。版本是各台电脑自己报的，不能证明 DLL 内容相同。

**让客机看到效果。** 非职业插件没有代发消息的接口，要用游戏自带的 Netcode for GameObjects [自定义消息](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.4/manual/advanced-topics/message-system/custom-messages.html)。频道名用自己的 GUID 开头，改了内容就换个编号，比如 `yourname.slipperyrats.2`。客机没有开局事件，什么时候开始、什么时候结束也要靠你的消息告诉它。收到后先核对是不是房主发的、长度对不对。Rat Lab 的写法可以看 [LobbySync](../src/RatLab.API/LobbySync.cs)，那是内部代码，照着学，别引用。玩法不能接受中途加入时，在插件类上实现 [`IOpeningRoster`](api.md#锁定开局名单)。（写职业看[第 4 节](#4-加一个职业)，它自带大厅版本核对和信号收发，不用自己标 `[LobbyModule]` 或走 NGO 自定义消息。）

## 4. 加一个职业

先跑通仓库里的胡椒鼠样例 [examples/PepperRat](../examples/PepperRat)（[说明](../examples/PepperRat/README.md)、[PepperPlugin.cs](../examples/PepperRat/PepperPlugin.cs)、[PepperRat.csproj](../examples/PepperRat/PepperRat.csproj)、[Text/pepper.tsv](../examples/PepperRat/Text/pepper.tsv)）。它是一个鼠方主动职业：按技能键对准星选中的厨师（否则距离内最近的厨师）撒出胡椒，在一段时间内禁止对方抓鼠并向厨师发一条本地化提示。

**1. 复制到仓库外并编译**

把整个 `examples/PepperRat`（连同 `Text/`）复制到仓库外，比如 `D:\Mods\PepperRat`，然后构建：

~~~powershell
cd D:\Mods\PepperRat
dotnet build ./PepperRat.csproj -c Release "-p:GameDir=D:\SteamLibrary\steamapps\common\rat game"
~~~

用模组管理器时和第 1 节一样补上 `-p:BepCore=...` 和 `-p:ApiDll=...`。把 `bin\Release\netstandard2.1\Example.PepperRat.dll` 复制到每台电脑的 `BepInEx\plugins\`（旁边放同版 Rat Lab 核心包）。开一间普通对抗大厅，按 **F8 → 老鼠**，就能看到「胡椒鼠」和 `cooldown`、`range`、`block` 三条数值。

**2. 拆开看结构**

一个外部职业由一份 `RoleInfo` 登记表和三段回调组成。在 `Awake` 里调 `Roles.Register(this, ...)`，在 `OnDestroy` 里释放句柄：

~~~csharp
private void Awake() => _role = Roles.Register(this,
    new RoleInfo("pepper", new TextTable(typeof(PepperPlugin), "pepper"))
    {
        Side = RoleSide.Rats,
        Duty = RoleDuty.Support,
        Cooldown = new RoleNumber("cooldown", initial: 45, min: 15, max: 120, step: 5),
        Numbers = new[] { Range, Block },
        Logic = () => new PepperLogic(),
        View = () => new PepperView(),
        Received = OnReceived
    });

private void OnDestroy()
{
    _role?.Dispose();
    _role = null;
}
~~~

- **`RoleLogic`（只在房主运行）。** 每名抽到该职业的玩家每局各建一份实例，状态直接放字段里，下局重新创建。玩家按技能键且冷却和情形都通过时触发 `OnUse(in RoleUse use)`，返回 `false` 就不进冷却。房主才知道的原因先调 `Refuse(词条键)` 再返回 `false`，不然玩家会觉得按键坏了。`PepperLogic` 先验 `use.Target`，没有就找 `range` 内最近的厨师，调 `Capture.GuardThisRound()` 和 `Capture.BlockGrabs(near, Number(PepperPlugin.Block))`，再通过 `SignalTo(near, PepperPlugin.CodeSneeze)` 通知厨师、`Say("pepper.hit")` 提示本人。
- **`RoleView`（只在本人电脑运行）。** 读不到 `RoleLogic` 的字段，要靠信号同步。`Target()` 用 `Nearest(60f, range, ...)` 决定准星高亮并随按键发给房主；`Blocked()` 返回 `"pepper.nobody"` 这类词条键提示不可发动（只管显示，房主在 `OnUse` 里仍要重判）。
- **`Received`（在收件方电脑运行）。** 收到 `SignalSelf`、`SignalTo` 或 `SignalAll` 时先调静态回调 `Received(RoleSignal)`（收件人是本人时，随后再调 `RoleView.OnReceive`）。进去先核对 `signal.Code`，再决定读数据或调 `signal.Say("pepper.sneeze")`。
- **双语词表。** `Text/pepper.tsv` 用 UTF-8 与制表符，包含 `key`、`Chinese (Simplified)`、`English` 列，写清职业名 `pepper`、动作说明 `pepper.use`、可选提示 `pepper.tip`、各数值键 `pepper.<键名>` 和对局提示。文案中的 `{key}`、`{cooldown}`、`{range}`、`{block}` 会由底子自动按本局除以 `scale` 后的值填充。

**3. 写样例时踩过的坑**

- **碰到 `CharacterController` 要引 `UnityEngine.PhysicsModule.dll`。** `rat.CharacterController`、`chef.CharacterController`、碰撞体或射线都在这个程序集里，漏掉就会报 `CS0012`。
- **`.csproj` 必须先删通配 `.tsv` 再用 `LogicalName` 嵌入。** 写法如下：
  ~~~xml
  <EmbeddedResource Remove="Text/*.tsv" />
  <EmbeddedResource Include="Text/pepper.tsv" LogicalName="RatLab.pepper.tsv" />
  ~~~
  `LogicalName` 必须是 `RatLab.<表名>.tsv`（区分大小写），和 `new TextTable(typeof(PepperPlugin), "pepper")` 的 `<表名>` 一致；表名不必和职业名相同。
- **登记失败时先看 `Awake` 的异常。** `Roles.Register` 会把 `RoleCheck` 查出的问题列在同一个 `ArgumentException` 里。
  - 插件 GUID 最长 64 个字符，职业名最长 63 个字符。职业名和数值键只能用小写 `a-z`、`0-9` 和 `-`。
  - 数值键不能用 `key`、`target`、`distance`、`use`、`tip`、`note` 或 `card`。只有 `Cooldown` 这一项能用 `cooldown` 作键名。
  - 每个 `RoleNumber` 的初始值和最大值都要能从最小值起按整步调到，即 `(Initial - Min) % Step == 0` 且 `(Max - Min) % Step == 0`。
  - 词表要有职业名 `<role>` 和每个数值的 `<role>.<number>`。主动职业还要有 `<role>.use`。
- **禁抓先开保护，解包 `NetworkObjectReference` 先查 `SpawnManager`。** 用 `Capture.BlockGrabs(...)` 前，当局要先调过 `Capture.GuardThisRound()`（可在 `OnUse` 里调，像胡椒鼠那样）。在 `Received` 里调用 `NetworkObjectReference.TryGet(...)` 前，先检查 `NetworkManager.Singleton && NetworkManager.Singleton.SpawnManager != null`，防断线或切场景竞态。
- **挑目标要过滤 `Situation.Away`，`View.OnReceive` 里别按 `Active` 分支。** 筛目标用 `(SituationOf(target) & Situation.Away) == 0`（只查需要的位，别拿整个枚举和 `Situation.None` 比）。另外，当房主自己恰好抽到该职业时，`OnUse` 里发出的 `SignalSelf`/`SignalAll` 会在 `OnUse` 返回、把 `Active` 翻成 `true` 之前同步送到 `View.OnReceive`；所以 `View.OnReceive` 里只记录收到的状态，把 `Active` 判断留在 `OnTick`、`Status` 或 `Hint` 里。
- **自动参与大厅核对，设置写在自己的 `.cfg`。** 调过 `Roles.Register` 的插件自动进大厅版本清单，无需再加 `[LobbyModule]`。房内只要有人没装或版本不一致，只会跳过这个插件的职业，其余职业照常开局。职业开关和 `RoleNumber` 存在插件自己的 `BepInEx\config\<guid>.cfg`（如 `example.pepperrat.cfg`），卸载不留残留键。

完整接口成员、情形位、储备技能和回调时序不在这里重复，直接查[职业接口](api.md#职业接口)。

### 厨师流派

需要写厨师流派时，照看[摇铃手示例](../examples/BellChef/README.md)（[BellPlugin.cs](../examples/BellChef/BellPlugin.cs)）。它把 `Side` 设为 `RoleSide.Chef`，展示几项鼠职样例里没用到的做法：

- **`Cooldown = null` 继承厨师通用冷却。** 按开局鼠数自动换算（规则里读 `Cooldown` 属性），词表不用写 `bell.cooldown`，但文案里的 `{cooldown}` 仍会自动填入本局通用冷却。
- **持续窗口与搬运放行。** 填 `Duration` 开启持续生效，`AllowWhile = Situation.Carrying` 允许抱着鼠或拿着物品时照常发动。
- **区分手动收招与自动打断。** 生效期间再按技能键会进 `OnAgain`，记下 `_manualCancel = true` 后调 `Stop()`；在 `OnStop()` 里只对 `manualCancel && Left > 0f` 扣减 `Wait` 返还冷却，这样目标躲藏、昏迷或对局结束触发的自动收招不会错返冷却。
- **带 `NetworkObjectReference` 的广播与完整 `RoleView`。** 把 `NetworkObjectReference` 放进 `[StructLayout(LayoutKind.Sequential)]` 非托管结构体，用 `SignalAll<T>` 广播给全员；收件端在 `Received` 中先验 `NetworkManager.Singleton && NetworkManager.Singleton.SpawnManager != null`，再用 `TryGet` 与 `obj.IsOwner` 只提醒被点名的那只鼠。`BellView` 同时演示 `Target`、`Blocked`、`Hint`、`Status` 与 `Boost`（换职业或结束时 `Boost` 自动归零）。

### 基座插件与扩展嵌套

不是职业的玩法也可以拆成「基座插件 + 下游扩展」，参考[载具基座](../examples/VehicleBase/README.md)与[奶酪车](../examples/CheeseCart/README.md)：

- **需要核对全员版本时**，给非职业插件标上 `[LobbyModule]`，由房主在 `Round.Started` 里调用 `Panel.MatchVersionIssue(Id, Version)`。这两个示例只把核对结果写进日志。
- **用 `Round.Occupy` 占用身体。** 房主在普通对抗进行中，先用 `Round.SituationOf(rat)` 排除 `Away | Held | Caged | Trapped | Ghost` 并确认 `rat && rat.IsSpawned`（不要传 `null`，否则抛 `ArgumentNullException`），再调 `Round.Occupy(rat)` 保存返回的句柄。句柄释放前该鼠带有 `Situation.Away`，自身放不了职业技能、别的职业也选不中它；下车、到时、昏迷/死亡/被抓、`Round.Ended` 或卸载插件时记得 `Dispose()`。注意两件事：
  1. `Round.Occupy` 通过 `RatLab.Advanced` 在「职业对抗」开启时把 `Situation.Away` 同步给客机；未安装 `RatLab.Advanced` 或关掉「职业对抗」时，客机不会收到 `Away`（只有房主看得到）。
  2. 原版厨师抓取（`Capture.PickUp`）不会自动避开带有 `Situation.Away` 的身体；载具或小游戏插件若把鼠身留在场内，需要自行挪开或关闭其拾取碰撞体，或者在被抓时自动下车（像 `VehicleBase` 在 `Update()` 里做的那样）。
- **把扩展设置页挂到基座页签下。** 先编译并把基座 DLL 放进 `BepInEx\plugins\`，再编译引用它的下游扩展；扩展用 `Panel.RegisterOptions(Id, Text, "title", DrawPage, BasePlugin.Id)`（奶酪车传 `VehicleBasePlugin.Id`）挂在基座下面。只要有扩展挂接，基座就会升成独立的 F8 顶层页签，左侧列出基座和挂接的扩展，各自仍用自己的 `.cfg` 保存设置。

<a id="4-做一张地图"></a>
<a id="5-做一张地图"></a>

## 5. 画一张房主自带图

1. 在浏览器里打开源码中的[离线编辑器](../extensions/RatLab.Rooms/Editor/room-editor.html)，从样例开始，或导入[地窖双廊](../examples/CellarSplit/Practice.room)。也可以从 [Tiled 模板](../extensions/RatLab.Rooms/Editor/Tiled/README.md)开始。编辑器和示例都在源码里，玩家包不含这些文件。
2. 画好房间、门和鼠洞，选好服务铃与水槽的位置。试守后导出 `Practice.room`。文件用 UTF-8，首行为 `RatLab.Rooms/1`，最多 1024 字节。
3. **只需房主放一张图**，路径为当前游戏或管理器配置档下的 `BepInEx/config/RatLab/Layouts/Practice.room`。全员装同批六个插件。房主在大厅选 **F8 → 地图 → 餐厅布局 → 房主自带图**。每局开局读一次，[客机在内存中接收](protocol.md#消息与编号)。文件无效或确认不齐时保留原版餐厅。

**画图规则。** 6×4 格，左上 A1、右下 F4。八个房区各占相邻三格，直形与 L 形都要有。鼠窝 A2、鼠笼 F3 固定，服务铃在 E1 或 F1，水槽在 D4 或 E4。至少一个鼠洞，厨鼠都能到达每一格。厨师守住任意一扇门时，老鼠从鼠窝出发仍能到达铃、水槽、鼠笼中的至少两处。

**玩法。** 餐厅对抗，2～4 人，一名真人厨师。敲响服务铃，让厨房水槽溢水。自带图接管目标后，本局暂停职业和任务异化，保留房主预设。

### 用插件带图

插件引用 `RatLab.MapLoader.dll`，在核心依赖之外声明 `[BepInDependency(Map.Id, Map.Version)]`。引入 `RatLab.MapLoader` 和 `BepInEx` 后，在房主点击导入时传入图纸字节。

~~~csharp
bool ok = RoomFile.TryImportHostMapBytes(bytes, "MyMap", Paths.ConfigPath,
    out var result, out var error, overwrite: false);
~~~

文件路径用 [`RoomFile.TryImportHostMap`](../extensions/RatLab.MapLoader/RoomFile.cs)。两种入口都先校验，默认不覆盖已有图纸。失败时查看 `error`。导入只写文件，房主仍要在菜单选图。参见[示例插件](../examples/CellarSplit/CellarSplitImporter.cs)和[房主场景快照](api.md#场景扩展)。

<a id="5-现在还做不到的"></a>

## 6. 现在还做不到的

| 想做的 | 为什么不行 | 现在能怎么做 |
| --- | --- | --- |
| 在联机菜单注册独立地图选项 | `RatLab.Rooms` 没有公开的地图注册接口 | 用[房主自带图](#5-做一张地图)，或[贡献内置布局](adding-content.md) |
| 改职业怎么抽 | 抽签是内部代码 | 房主在 **F8 → 老鼠** 和 **厨师** 勾选候选职业，在 **本局 → 职业对抗** 切换「全员职业」 |
| 换掉整局的任务 | 没有添加任务的接口 | 你的插件自己接管整局目标时，实现 [`IGoalOverride`](api.md#谁接管本局任务)，Rat Lab 的职业和任务异化会让开 |

缺哪个入口，等项目公开后到 GitHub Issues 告诉我们，写清想做什么效果。

<a id="6-发布你的插件"></a>

## 7. 发布你的插件

**起一个自己的 GUID。** 用 `作者名.模组名`，只用英文字母、数字、点、连字符和下划线，最长 64 个字符。发布后别再改，配置文件名和别人的依赖都跟着它。不要用 `ratlab.` 开头，那是 Rat Lab 自己的模块，会被自动写进大厅清单。仓库里的 `eng/new-module.ps1` 生成的就是这种名字，只给本仓库用。

**写明依赖。** 代码里保留 `[BepInDependency(Panel.Id, Panel.Version)]`。`Panel.Version` 在编译时写进你的 DLL，也就是你编译所用的那一版。玩家的 Rat Lab 更旧，BepInEx 就不加载你的插件，日志写 `ratlab.api (v1.0.0 or newer)`。从首次公开发布起，`RatLab.API` 和 `RatLab.MapLoader` 的公开成员只加不改，按旧公开版编译的插件能直接在新版 Rat Lab 上运行；不过首发前的开发版仍可能改动，且**同一房间内所有玩家仍须使用同版 Rat Lab 与同版插件**。

**Rat Lab 尚未在 Thunderstore 上架。** 团队名定为 `TNTcraftHIM`，包名为 `RatLab`。下面是首发 `1.0.0` 对应的 `manifest.json` 依赖示例。请等 Rat Lab 上架后，对照包页面核实依赖字符串，再发布你的插件。

~~~json
"dependencies": ["BepInEx-BepInExPack-5.4.2305", "TNTcraftHIM-RatLab-1.0.0"]
~~~

其他字段和图标要求见 [Thunderstore 的打包说明](https://wiki.thunderstore.io/mods/creating-a-package)。你的 DLL 放进 ZIP 的 `plugins/`，不要把 Rat Lab、BepInEx 或游戏的 DLL 打进去。说明里写清要不要全员安装，以及试过的 Rat Lab 版本。

**哪些能用，哪些别碰**

- 可用 `RatLab.API.dll` 与 `RatLab.MapLoader.dll` 的公开类型，以及 `RatLab.Rooms/1` 图纸格式。首次公开发布前的开发版仍可能调整签名。发布后的接口维护方式见[兼容规则](compatibility.md)。
- 别依赖任何 `internal` 的东西，用反射去拿也一样。别引用 Config、QoL、Advanced、Rooms 四个 DLL 里的类，别收发名字以 `ratlab.` 开头的网络频道，别读写 `ratlab.*.cfg`。
- 样例和本仓库一样用 [MIT 许可](../LICENSE)，可以拿去改，记得保留许可声明。
