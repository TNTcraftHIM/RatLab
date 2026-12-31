# 职业接口设计稿

**状态：设计稿，还没有写成代码。** 这里的类型名和写法在 codex 评估、AG 试写之后才定。定稿以后，对外的说明写进[扩展教程](modding.md)和[接口说明](api.md)，这一页只留决定和理由。

房主定的方向是[职业接口首发就开放，协议、接口、界面和设置一起统一](decisions.md)。

## 一句话

外部作者填一张表，写一到两个小类。抽签、按键、冷却、联机、技能条、开局教学和设置页全由地基负责。Rat Lab 自己的职业走同一个入口。

## 放在哪

| 部分 | 位置 | 理由 |
| --- | --- | --- |
| 作者用到的公开类型 | `RatLab.API.dll` 的 `RatLab.API` 命名空间 | 类型所在的程序集发布后就不能随便换。放在最底层，里面的代码以后怎么拆都不影响作者。作者也只需要引用一个 DLL |
| 运行职业的代码 | 先留在 `RatLab.Advanced` | 它和对局同步、技能条连在一起，首发前整块搬家风险太大。以后要拆成单独的插件，作者不用重新编译 |

没装或停用「职业与任务」时，登记照样成功，只是没人来抽。

## 作者要写什么

一个完整的例子。胡椒鼠按嘲讽键，让 4 米内最近的厨师两秒抓不了鼠。它只用来说明写法，不是新职业提案，数字也没有做过平衡。

~~~csharp
[BepInPlugin(Id, "Pepper Rat", Version)]
[BepInDependency(Panel.Id, Panel.Version)]
public sealed class PepperPlugin : BaseUnityPlugin
{
    public const string Id = "example.pepperrat", Version = "1.0.0";
    internal static readonly RoleNumber Block = new("block", initial: 2, min: 1, max: 5);
    private IDisposable _role;

    private void Awake() => _role = Roles.Register(this,
        new RoleInfo("pepper", new TextTable(typeof(PepperPlugin), "pepper"))
        {
            Duty = RoleDuty.Support,
            Cooldown = new RoleNumber("cooldown", initial: 45, min: 15, max: 120, step: 5),
            Numbers = new[] { Block },
            Logic = () => new PepperLogic(),
            View = () => new PepperView()
        });

    private void OnDestroy() => _role?.Dispose();
}

// 只在房主的电脑上运行
internal sealed class PepperLogic : RoleLogic
{
    protected override bool OnUse(in RoleUse use)
    {
        ChefController near = null;
        float best = 4f;
        foreach (var chef in GameManager.instance.ChefControllers)
        {
            float distance = Vector3.Distance(chef.transform.position, Player.transform.position);
            if (distance < best)
                (near, best) = (chef, distance);
        }
        if (!near)
            return false; // 没放成，不进冷却
        Capture.BlockGrabs(near, Number(PepperPlugin.Block));
        Signal(new RoleSignal(1, near.transform.position), near.OwnerClientId);
        return true;
    }
}

// 在收到通知的电脑上运行
internal sealed class PepperView : RoleView
{
    protected override void OnSignal(in RoleSignal signal) => Say("pepper.sneeze");
}
~~~

职业编号由地基拼成 `插件 GUID.名字`，这里是 `example.pepperrat.pepper`。不同插件的职业不会撞名，发布后别改。

词表 `pepper.tsv` 里有名字 `pepper`、动作说明 `pepper.use`、设置行 `pepper.cooldown` 和 `pepper.block`，再加自己用到的 `pepper.sneeze`。图标是同名的 `pepper.png`，和词表一样嵌进 DLL。

## 公开的类型

一共九个。只列作者会用到的成员，公开以后只加不改。

| 类型 | 是什么 | 成员 |
| --- | --- | --- |
| `Roles` | 登记入口 | `Register(BaseUnityPlugin plugin, RoleInfo role) → IDisposable` |
| `RoleInfo` | 一个职业的登记表 | 名字、词表、`Duty`、`MinRats`、`Repeatable`、`Cooldown`、`Duration`、`Stoppable`、`Numbers`、`BlockedBy`、`Logic`、`View` |
| `RoleDuty` | 抽签时归哪一组 | 先锋、游侠、支援 |
| `RoleNumber` | 房主能调的一个整数 | 键名、初始值、下限、上限、步长、显示倍率 |
| `Situation` | 鼠现在处于什么情形 | 见[什么时候不能放](#什么时候不能放) |
| `RoleLogic` | 房主那边的规则 | `Player`、`ClientId`、`Active`、`Number()`、`Signal()`，可重写 `OnStart`、`OnUse`、`OnTick`、`OnStop`、`OnEnd` |
| `RoleView` | 各台电脑上的画面和手感 | `Player`、`Mine`、`Active`、`Number()`、`Say()`，可重写 `OnStart`、`OnSignal`、`OnTick`、`OnEnd` |
| `RoleSignal` | `Logic` 发给 `View` 的通知 | 编号、位置和一个小数 |
| `RoleUse` | 一次按键 | 按键时的朝向 |

**为什么分成 Logic 和 View 两个类。** 房主自己玩时，规则和画面在同一台电脑上。写在一个类里，作者很容易让画面直接读规则的字段，自己开房一切正常，朋友加入就坏了。分成两个对象后，画面拿不到规则的字段。

**为什么每局新建对象。** 每个抽到职业的玩家，每局拿到一个新的 `Logic`。计数和状态写成普通字段，下一局自然清空，不用登记清理，也不会把上一局带进来。

**什么都不公开的部分。** 局次编号、连接收发、抽签过程、别人抽到了什么、技能条的坐标和颜色都不公开。作者想要的入口缺了，发 Issue 再加。加一个成员不会弄坏已有的插件，删一个会。

### 生命周期

| 时刻 | Logic（房主） | View |
| --- | --- | --- |
| 抽到职业，或百变鼠换到这一招 | `OnStart` | 本人的电脑上建好，`OnStart` |
| 按键，且没有被挡住、不在冷却 | `OnUse`，返回 `true` 才算放成 | |
| 有持续时间 | 每帧 `OnTick`，结束时 `OnStop` | 每帧 `OnTick`，读 `Active` 看是否在持续 |
| 收到 `Signal` | | `OnSignal`。这台电脑上还没有这名玩家的 View 时，先建一个并 `OnStart` |
| 对局结束、断线、被策反或百变鼠换走 | 先 `OnStop` 再 `OnEnd` | `OnEnd` |

- 冷却从技能结束时算起。瞬发技能没有持续时间，就从放成的那一刻算。
- 没有 `Logic` 的是被动职业，没有按键，只有画面和手感。想让所有人都看见的被动，在 `Logic.OnStart` 里给全员发一次 `Signal`。
- `Player` 每次现查。玩家死亡或换身体时可能是 `null`。

## 什么时候不能放

现在同一个问题有好几份答案。房主在 `Jobs` 和各技能里判一次，技能条在 `NativeHud.Blocked` 又判一次。两边对不上，就会出现技能条是满的、按了没反应。

改成一处：地基把鼠的情形收成一组标记，职业只声明哪些会挡住它。房主和技能条用同一个结果。

| `Situation` | 情形 | 不声明时 |
| --- | --- | --- |
| `Held` | 被厨师抱着 | 挡 |
| `Caged` | 在鼠笼里 | 挡 |
| `Trapped` | 被鼠夹夹住或被守望者扣住 | 挡 |
| `Tunnel` | 正在鼠洞口或穿洞 | 不挡 |
| `Covered` | 躲在碗下或容器里 | 不挡 |
| `Carrying` | 叼着东西 | 不挡 |
| `Airborne` | 离地 | 不挡 |
| `Busy` | 正在读条 | 不挡 |

昏迷、死亡、正在决斗或猜碗时谁都放不了，不用声明。技能持续期间出现挡住它的情形，地基会收招。

**新增一条限制要写理由。** 不挡是默认，要挡就得在声明旁边说明为什么。每种情形只有一句提示文案，所有职业共用。

自带职业照这张表重填，给房主过目一次：

| 职业 | 除默认三项外还挡什么 | 理由 |
| --- | --- | --- |
| 萨满 | 无 | 落雷不挪动自己。现在管口和碗下放不了，要放开 |
| 侦察员 | 无 | 只改自己的视野。同上 |
| 格斗家 | 无，被抱时改走挣脱 | 爆发不挪动自己。同上 |
| 塔罗师 | `Busy`。笼里能抽 | 叼着东西也能抽。读条时先把原来的动作做完 |
| 魔术师 | 无。被抱和在笼里都能放 | 队友在碗下、洞口也能选中。换位前先处理双方手里的东西 |
| 通灵师 | `Tunnel`、`Covered`、`Carrying`、`Busy`。笼里能放 | 离体会留下原身，手里的东西和占着的容器没人管 |
| 傀儡师 | `Tunnel`、`Covered`、`Carrying` | 披物和借身会改变东西归谁 |
| 欺诈师 | `Tunnel`、`Airborne`。`Carrying` 待核 | 分身要落地。空手这一条现在没写理由，codex 查不到就放开 |
| 飞鼠 | `Carrying` | 滑翔要空手 |

厨师的技能选目标是另一张表，躲进碗下能避开敲锅、追猎和报点，这是鼠的正经对策，保留。

## 联机

作者不碰网络。每件事由谁说了算：

| 事情 | 谁定 | 怎么传 |
| --- | --- | --- |
| 抽到什么 | 房主 | 只发给本人。帧里放职业编号的 32 位散列，不放序号，两边装的插件多少、加载先后都不影响 |
| 按键 | 本人请求，房主核对后执行 | 带朝向。目标由房主按朝向和位置自己找 |
| 冷却和持续时间 | 房主 | 沿用现有的 `Wait`、`Cooldown`、`BoostUntil` 三个字段 |
| 房主调过的数值 | 房主开局锁定 | 开局给全员各发一次，每个职业最多 8 个整数 |
| 效果通知 | `Logic` 调 `Signal` | 固定长度，可以发给本人、某个人或全员 |

**对局消息加一个种类字节。** 现在每条消息靠长度分辨种类，加字段时要避开别的消息的长度，加一种消息就要重算一遍。改成「局次编号、种类、正文」，种类写在一个枚举里，收发、方向和长度按同一张表核对。对局频道只认同版，这样改不影响任何人。

大厅握手 `ratlab.lobby.4` 不动，它要永远认得旧版本。

### 有人没装

开局时按插件核对。同房有人没装或版本不同，这个插件的职业本局不进抽签，其他照常。设置页在它的开关下写明缺在谁那里。登记过职业的插件自动参加大厅核对，不用再写 `[LobbyModule]`。

### 职业出错

外部职业抛出异常时，地基记下插件和职业编号，让这名玩家本局变成普通鼠，对局继续。只在调用外部代码的那一个入口接住，自己的代码不加这层。

## 画面

| 部件 | 谁画 | 作者能给什么 |
| --- | --- | --- |
| 技能条 | 地基 | 图标和名字。绿色能用，金色正在生效，灰色不能用并写出原因 |
| 开局教学 | 地基 | `.use` 和可选的 `.tip` 两行。`{0}` 是当前按键，`{1}` 起依次是冷却、持续和 `Numbers`，数字永远和设置一致 |
| 自己的结果提示 | 地基，左下 | `Say(词表键)` |
| 场景里的效果 | 作者在 `View` 里自己做 | 粒子、模型和声音随意 |

位置和颜色照[对局里的提醒](standards.md#界面)。技能条、教学和设置里的图标是同一张，64×64，透明底。没给图标就用爪印。

现有画面里还有几处重复要一起收掉：7 种常用颜色一共写了 18 遍，改用一张 `Palette` 表。技能条按职业写的分支，凡是只显示「能用、生效、冷却、被挡」的都走同一段代码。

## 设置

- 外部职业排在「职业与任务」的鼠方职业列表里，和自带的一样有开关、数值和恢复默认，下面标出来自哪个插件。
- 值存在**作者自己的配置文件**里，节名是职业编号。卸载插件不会在我们的文件里留下垃圾。
- 自带职业的滑条改用同一个 `RoleNumber`。
- 只有房主能改。客机看到的是房主发来的内容。

## 哪些职业装得下

| 装得下 | 装不下，继续留在内部 |
| --- | --- |
| 按一下生效：萨满 | 自己有小游戏或专用场景：枪手、放逐者、赌徒 |
| 按一下持续一阵：用示例职业验证 | 换身体或离体：通灵师、傀儡师、魔术师 |
| 全程被动：幽影、飞鼠 | 靠储备而不是冷却：侦察员 |
| 需要朝向：欺诈师 | 由别人指派或会换招：内鬼、百变鼠 |

装不下不影响首发。它们照样用上统一的情形表、技能条和设置，只是规则仍是内部代码。等外部作者真的要做同类职业，再加成员。

**首发先开鼠方职业。** 厨师流派有开局三选一、冷却随人数变化和多个小游戏，一起开要多测一倍。`RoleLogic.Player` 用的是双方共同的类型，以后开放厨师只加一个成员，已有插件不用改。

## 内部怎么接

`Job` 本来就是一个字节的编号。内部把它继续当编号用，登记的职业在本机从 32 起排号。冷却、抽签、设置和百变鼠的牌组都按编号查，不用改结构。联机时换成散列，收到后再换回本机编号。

真正要改的是按枚举下标取数组的几处：`Words` 的键名、`RoleIcons`、`JobDraw` 的三张分组表、`Cooldowns.Duration`、`HostOptions` 和 `SkillOptions` 的字典，还有 `Session.ValidRoles`。

## 步骤

每步单独提交，做完能单独测。

| 步 | 做什么 | 会不会改变玩法 | 怎么算完成 |
| ---: | --- | --- | --- |
| 1 | 情形表，合并房主和技能条的判断 | 会，只改上面那张表里放开的几条 | 单测列出「职业 × 情形」全表 |
| 2 | 对局消息加种类字节 | 不会 | 现有收发测试全过，双机一局 |
| 3 | 公开类型、登记和契约清单 | 不会 | 契约检查通过，每个公开成员有说明 |
| 4 | 抽签、设置、技能条、教学接上登记的职业，搬萨满 | 不会 | 萨满的数值、文案和联机表现与搬之前一致 |
| 5 | 一个外部示例，只引用发布的 DLL，在仓库外编译 | 不会 | 双机跑通：都装、只有房主装、只有客机装、运行中抛异常 |
| 6 | 整包多人重测 | 不会 | 按[验证](verification.md)走一遍 |

第 1、2 步不依赖接口定稿，可以先动。

## 发布后的承诺

- `RatLab.API` 和 `RatLab.MapLoader` 的公开成员只加不改。非改不可时，先标 `[Obsolete]` 留过一个公开版本，再删。
- [契约检查](maintenance.md#分层验证)逐条比对公开成员，改了会失败。
- 外部插件按老版本编译，能在新版 Rat Lab 上直接用。同房各人仍要装同一版。

**留给自己的余地。** 要加的东西一律用这几种不破坏旧插件的写法：

- `RoleInfo` 是类，字段都有默认值。加一项就多一个可选字段。
- `RoleLogic` 和 `RoleView` 是抽象类，新方法只加有空实现的，不加必须实现的。
- 已公开的方法不加参数，加可选参数也不行，旧 DLL 会找不到方法。要加就加一个重载。
- 新增的 `Situation` 默认不挡，旧职业不受影响。

## 别的模组踩过的坑

代码和更新记录在 2026-12-31 打开核对过。

| 他们做过什么 | 后来怎样 | 这里怎么做 |
| --- | --- | --- |
| Among Us 的职业库 MiraAPI 把人数上限、图标等写在职业接口上 | [0.1.9](https://github.com/All-Of-Us-Mods/MiraAPI/releases/tag/0.1.9) 改成单独的配置对象 | 一开始就用登记表 |
| 同一个库按加载顺序给职业[排号](https://github.com/All-Of-Us-Mods/MiraAPI/blob/0.6.3/MiraAPI/Roles/CustomRoleManager.cs)，从 100 起递增 | 两边加载顺序不同就可能认错，没查到真出过事 | 联机传编号的散列，不传序号 |
| 同一个库用 0 表示次数无限 | 后来补了一个[开关](https://github.com/All-Of-Us-Mods/MiraAPI/blob/0.6.3/MiraAPI/Hud/CustomActionButton.cs)说明 0 是不是无限 | 不用特殊数字。没有冷却就不填 |
| Among Us 的联机库 Reactor 默认要求人人都装 | [2.0.0](https://github.com/NuclearPowered/Reactor/releases/tag/2.0.0) 改成插件自己声明才要求 | 登记了职业才核对，缺了只是不抽，不拦人 |
| 致命公司的 LethalLib 在 0.12.0 改了公开方法的参数 | [0.12.1](https://github.com/EvaisaDev/LethalLib/blob/main/CHANGELOG.md) 为了兼容改回去，删掉的属性也补回来 | 契约检查挡住改动，只加重载 |

微软的[兼容规则](https://learn.microsoft.com/en-us/dotnet/standard/library-guidance/breaking-changes)同样建议对外用抽象类而不用接口，并提醒加参数会让已编译的程序报找不到方法。

## 这次不做

- 不开放自定义网络消息。`Signal` 不够用时，作者可以自己用游戏的消息接口。
- 不开放自定义技能条、提示位置和颜色。
- 不做厨师流派、整张餐厅布局和自定义任务的登记。
- 不做运行时卸载。对局中注销的职业用到本局结束。
- 不加专门的脚本语言或配置文件格式，C# 就够了。

## 要核对的

1. codex：情形表每一格与现有代码的差别，欺诈师空手的理由。
2. codex：开局数值包和首份个人帧谁先到。客机靠首帧认局，数值包不能抢在前面被丢掉。
3. codex：`Round.ControlledPlayer` 只有房主能查，`RoleView.Player` 在客机上怎么找身体。
4. AG：只看这一页，能不能写出一个瞬发、一个持续、一个被动职业。写不出来的地方就是接口缺的。
