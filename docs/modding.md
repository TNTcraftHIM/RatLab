# 给 Rat Lab 写扩展

[English](modding.en.md)

Rat Lab 是 Rat Game 的非官方 BepInEx 模组。这页写给会一点 C#、装过 BepInEx 模组、第一次碰这个项目的人。从上往下做，先跑通一个样例，再改成自己的。

- **现在能做的。** 写一个插件，在开局、嘲讽、结束时做点事，再加一页房规。画一张给 2～4 人玩的小地图，不用写代码。
- **现在还不能做的。** 新职业、整张餐厅、改职业抽签。原因和替代办法在[第 5 节](#5-现在还做不到的)。

本页按 0.0.56 的源码写。两个示例插件都对着真实的 Rat Lab、BepInEx 和游戏文件编译过。页面里的短代码只做过类型检查。不同电脑之间都还没试过。

## 1. 搭好环境

需要四样东西：Windows x64 版 Rat Game，BepInEx 5.4.23.5，Rat Lab 的六个 DLL，[.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)。前三样按[安装说明](install.txt)装好，先确认游戏能正常开。

编译时要引用的 DLL 在这些地方。「游戏目录」是 `Rat Game.exe` 所在的文件夹，「配置档」是模组管理器里当前 profile 的文件夹，在 r2modman 的设置页可以打开。管理器那一列按 r2modman 的安装规则写，Rat Lab 的包还没用管理器实测过，以你电脑上的实际位置为准。

| DLL | 手动安装 | 用模组管理器安装 |
| --- | --- | --- |
| `BepInEx.dll` | 游戏目录 `BepInEx\core\` | 配置档 `BepInEx\core\` |
| `RatLab.API.dll` | 游戏目录 `BepInEx\plugins\` | 配置档 `BepInEx\plugins\<团队名>-RatLab\` |
| `Assembly-CSharp.dll`、`Unity.Netcode.Runtime.dll`、`UnityEngine.dll`、`UnityEngine.CoreModule.dll` | 游戏目录 `Rat Game_Data\Managed\` | 同左，仍在游戏目录 |

**先编译茶歇样例。** 把 [examples/TeaBreak](../examples/TeaBreak) 整个复制到仓库外，比如 `D:\Mods\TeaBreak`。留在仓库里会套上仓库自己的编译设置。然后打开 PowerShell。

~~~powershell
cd D:\Mods\TeaBreak
# 手动安装
dotnet build ./TeaBreak.csproj -c Release "-p:GameDir=D:\SteamLibrary\steamapps\common\rat game"

# 用模组管理器安装。三个路径都换成你自己的
$game = 'D:\SteamLibrary\steamapps\common\rat game'
$mods = 'D:\r2modman\RatGame\profiles\Default'
dotnet build ./TeaBreak.csproj -c Release "-p:GameDir=$game" "-p:BepCore=$mods\BepInEx\core" "-p:ApiDll=$mods\BepInEx\plugins\<团队名>-RatLab\RatLab.API.dll"
~~~

**再看它有没有加载。**

1. 退出游戏，把 `bin\Release\netstandard2.1\Example.TeaBreak.dll` 复制到上表的 `BepInEx\plugins\`。
2. 启动游戏，打开同一个 `BepInEx` 文件夹里的 `LogOutput.log`，搜 `Loading [Tea Break 1.1.0]`。有这一行就是加载了。没有就搜 `Could not load [Tea Break`，那一行写着缺哪个 GUID、至少要哪一版。
3. 开一间普通对抗大厅，按 **F8**，列表里有「茶歇示例」。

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
- Rat Lab 自己的职业也用嘲讽键。单独试你的插件时，先在 **F8 → 职业与任务** 关掉「职业对抗」。

其他控件、子页和中英文词表见[设置接口](api.md#设置与规则的归属)和[多语言示例](localization.md#给扩展作者的最小例子)。事件的先后和重开时的处理见[房主对局事件](api.md#房主对局事件)。想知道本局任务、鼠笼和机关在哪，引用 `RatLab.MapLoader.dll`，用法见 [Map Loader](../extensions/RatLab.MapLoader/README.md)。

## 3. 多人联机

全员要装同一版的 Rat Lab 六个插件。你的插件不一样，**有人没装也不会被拦下来**，游戏照常开。

| 谁装了你的插件 | 会怎样 |
| --- | --- |
| 只有房主 | 事件和设置页都正常。游戏自己会同步的动作，比如上面的放手，大家都看得到。你自己做的画面、声音和界面只有房主有 |
| 只有某个客机 | `Round` 事件不会触发，等于没装 |
| 全员 | 客机上多了你的代码，但它不知道房主那边发生了什么，要靠你发消息 |

**`[LobbyModule]` 做什么。** 写在插件类上面，装了你插件的人进大厅时，会把它的 GUID 和版本报给房主，大家能在 **F8 → 模组状态 → 模块详情** 里看到。它不会帮别人安装，也不会拦人。只在房主端生效、只有设置页、只改自己画面的插件都不用写。每人的清单最多 512 字节，所有模组共用，放不下的会被略去，略去就算没装。

**怎么核对版本。** 全员都要装才玩得了时，给类加上 `[LobbyModule]`，在 `OnStarted` 里查一次，把结果存下来。

~~~csharp
string issue = Panel.MatchVersionIssue(Id, Version);
_everyoneReady = issue == null; // 自己加的 bool 字段，整局都看它
if (issue != null)
    Panel.Notify("本局没开滑溜溜 · " + issue);
~~~

返回 `null` 表示每个人报的 Rat Lab 核心接口和你的插件都是同一版。否则返回第一个有问题的玩家和原因。只有房主能查，`Round.Started` 结束后报告就清掉了，之后再查一定不通过。版本是各台电脑自己报的，不能证明 DLL 内容相同。

**让客机看到效果。** Rat Lab 没有代发消息的接口，要用游戏自带的 Netcode for GameObjects [自定义消息](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.4/manual/advanced-topics/message-system/custom-messages.html)。频道名用自己的 GUID 开头，改了内容就换个编号，比如 `yourname.slipperyrats.2`。客机没有开局事件，什么时候开始、什么时候结束也要靠你的消息告诉它。收到后先核对是不是房主发的、长度对不对。Rat Lab 的写法可以看 [LobbySync](../src/RatLab.API/LobbySync.cs)，那是内部代码，照着学，别引用。玩法不能接受中途加入时，在插件类上实现 [`IOpeningRoster`](api.md#锁定开局名单)。

## 4. 做一张地图

不用写代码。地图是一个很小的文本文件，用离线编辑器画。

1. 在 GitHub 打开 [room-editor.html](../extensions/RatLab.Rooms/Editor/room-editor.html)，点右上角的 Download raw file 下载，再用浏览器打开下载好的文件。只要这一个文件，不联网也能用。平台上的插件包里没有它。
2. 点「打开样例」，在样例上改。选房号再点格子涂房间，点房间之间的边切换封墙、厨门和鼠洞，右侧选服务铃和水槽的位置。「试守」能看厨师守住一扇门后老鼠怎么绕。
3. 右侧显示「可以导出」后，点「导出 Practice.room」。文件名必须正好是 `Practice.room`，浏览器加了「(1)」就去掉。
4. **房主**把它放到 `BepInEx\config\RatLab\Layouts\Practice.room`。没有这两层文件夹就新建。手动安装在游戏目录下，用管理器时在配置档下。
5. 房主在大厅按 **F8 → 地图与房间**，「地图来源」选「自制地图」，「拼房地图」选「房主自带图」。每局开局读一次，换文件后下一局生效。

**限制和谁需要文件**

- 网格固定 6×4，从左上 A1 到右下 F4。八个房间各占三格，直的和拐弯的都要有。鼠窝固定 A2，鼠笼固定 F3，服务铃在 E1 或 F1，水槽在 D4 或 E4。
- 老鼠和厨师都要能走到每一格，至少留一个鼠洞。厨师守住任意一扇门，最多只能断掉老鼠去铃、水槽、鼠笼中的一处。
- 2～4 人，餐厅关卡的对抗局，一名真人厨师。任务固定两项，敲响服务铃和让水槽溢水。这一局不分职业，也没有任务异化，不解锁成就和帽子。
- 文件最多 1024 字节，一次只能放一张。
- **只有房主需要这个文件。** 客机开局时自动收到，但全员仍要装同一版的六个插件。文件有错或有人没确认，这一局用原版餐厅，房主会看到提示。

可以照着看的图有[笼边岔路](../examples/CageFork/README.md)、[双折](../examples/TwinTurns)和[码头](../extensions/RatLab.Rooms/Layouts/Quayside.room)。想用 Tiled 画，见[拼房模板](../extensions/RatLab.Rooms/Editor/Tiled/README.md)。想先一个人走一遍，要自己从源码做一份[练习房](../extensions/Practice/README.md#本机重建)。

### 用插件带图

插件可以帮房主把一张 `.room` 图装好。引用 `RatLab.MapLoader.dll`，加上 `[BepInDependency(Map.Id, Map.Version)]`，在房主点按钮时调用。

~~~csharp
bool ok = RoomFile.TryImportHostMapBytes(bytes, "MyMap", Paths.ConfigPath, out var result, out var error, overwrite: false);
~~~

它先检查整张图，没问题才写进房主的 `Practice.room`，下一局生效。图有错，或已有别的图而 `overwrite` 是 `false`，就不动文件，`error` 里有错误码、行号和原因。别在启动时自动导入，那会盖掉玩家自己画的图。仍然一次只能用一张。

照着抄的例子是[地窖双廊](../examples/CellarSplit/README.md)，里面有图、检查脚本和带按钮的插件。

## 5. 现在还做不到的

| 想做的 | 为什么不行 | 现在能怎么做 |
| --- | --- | --- |
| 注册一个新职业 | 职业列表写死在 `RatLab.Advanced` 里，没有对外的入口 | 用 `Round.Taunted` 给老鼠加能力，第 2 节就是例子。它对所有老鼠生效，插件查不到谁抽到了什么职业 |
| 加一张整个餐厅的布局 | 十五张重排图都是写在 `RatLab.Rooms` 里的代码，没有文件格式，也不能注册。首发没有对外的接口 | 做第 4 节的 6×4 小图 |
| 改职业怎么抽 | 抽签是内部代码 | 房主在 **F8 → 职业与任务** 选哪些职业进抽签，用「技能鼠上限」定名额 |
| 换掉整局的任务 | 没有添加任务的接口 | 你的插件自己接管整局目标时，实现 [`IGoalOverride`](api.md#谁接管本局任务)，Rat Lab 的职业和任务异化会让开 |

缺哪个入口，到 [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues) 告诉我们，写清想做什么效果。

## 6. 发布你的插件

**起一个自己的 GUID。** 用 `作者名.模组名`，只用英文字母、数字、点、连字符和下划线，最长 64 个字符。发布后别再改，配置文件名和别人的依赖都跟着它。不要用 `ratlab.` 开头，那是 Rat Lab 自己的模块，会被自动写进大厅清单。仓库里的 `eng/new-module.ps1` 生成的就是这种名字，只给本仓库用。

**写明依赖。** 代码里保留 `[BepInDependency(Panel.Id, Panel.Version)]`。`Panel.Version` 在编译时写进你的 DLL，也就是你编译所用的那一版。玩家的 Rat Lab 更旧，BepInEx 就不加载你的插件，日志写 `ratlab.api (v0.0.56 or newer)`。玩家的更新，插件照样加载，但接口可能已经变了。所以**编译和开房要用同一版**，Rat Lab 每出一版就重新编译、试一局、再发更新。

Thunderstore 的 `manifest.json` 里这样写依赖。**Rat Lab 的团队名还没定，`TEAM_NOT_DECIDED` 是占位**，上架后换成包页面上显示的依赖字符串。

~~~json
"dependencies": ["BepInEx-BepInExPack-5.4.2305", "TEAM_NOT_DECIDED-RatLab-0.0.56"]
~~~

其他字段和图标要求见 [Thunderstore 的打包说明](https://wiki.thunderstore.io/mods/creating-a-package)。你的 DLL 放进 ZIP 的 `plugins/`，不要把 Rat Lab、BepInEx 或游戏的 DLL 打进去。说明里写清要不要全员安装，以及试过的 Rat Lab 版本。

**哪些能用，哪些别碰**

- 可以用 `RatLab.API.dll` 里 `RatLab.API` 命名空间的公开类型，`RatLab.MapLoader.dll` 里的公开类型，以及地图文件格式 `RatLab.Rooms/1`。这些是对外的部分，但**项目还没有承诺版本之间保持兼容**。
- 别依赖任何 `internal` 的东西，用反射去拿也一样。别引用 Config、QoL、Advanced、Rooms 四个 DLL 里的类，别收发名字以 `ratlab.` 开头的网络频道，别读写 `ratlab.*.cfg`。
- 样例和本仓库一样用 [MIT 许可](../LICENSE)，可以拿去改，记得保留许可声明。
