# 职业接口设计稿

**状态：第二版设计稿，还没有写成代码。** 第一版经 AG 只看稿子试写三个职业、codex 评估后改过。类型名和写法在第 3 步动工前还会再定一次。定稿以后，对外的说明写进[扩展教程](modding.md)和[接口说明](api.md)，这一页只留决定和理由。

房主定的方向是[职业接口首发就开放，协议、接口、界面和设置一起统一](decisions.md)。

## 一句话

外部作者填一张表，写一段规则，想要特效再写一段画面。抽签、按键、冷却、联机、技能条、开局教学和设置页全由地基负责。Rat Lab 自己的职业走同一个入口。

## 放在哪

| 部分 | 位置 | 理由 |
| --- | --- | --- |
| 作者用到的公开类型 | `RatLab.API.dll` 的 `RatLab.API` 命名空间 | 类型所在的程序集发布后就不能随便换。放在最底层，里面的代码以后怎么拆都不影响作者 |
| 运行职业的代码 | 先留在 `RatLab.Advanced` | 它和对局同步、技能条连在一起，首发前整块搬家风险太大。以后要拆成单独的插件，作者不用重新编译 |

没装或停用「职业与任务」时，登记照样成功，只是没人来抽。

## 作者要写什么

一个完整的例子。胡椒鼠按嘲讽键，让 4 米内最近的厨师两秒抓不了鼠。它只用来说明写法，不是新职业提案，数字也没有做过平衡。

~~~csharp
[BepInPlugin(Id, "Pepper Rat", "1.0.0")]
[BepInDependency(Panel.Id, Panel.Version)]
public sealed class PepperPlugin : BaseUnityPlugin
{
    public const string Id = "example.pepperrat";
    internal static readonly RoleNumber Block = new("block", initial: 2, min: 1, max: 5);
    private IDisposable _role;

    private void Awake() => _role = Roles.Register(this,
        new RoleInfo("pepper", new TextTable(typeof(PepperPlugin), "pepper"))
        {
            Duty = RoleDuty.Support,
            Cooldown = new RoleNumber("cooldown", initial: 45, min: 15, max: 120, step: 5),
            Numbers = new[] { Block },
            Logic = () => new PepperLogic(),
            Received = signal => signal.Say("pepper.sneeze")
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
            float distance = Vector3.Distance(chef.CharacterController.transform.position,
                Rat.CharacterController.transform.position);
            if (distance < best)
                (near, best) = (chef, distance);
        }
        if (!near)
        {
            Say("pepper.nobody");
            return false; // 没放成，不进冷却
        }
        Capture.BlockGrabs(near, Number(PepperPlugin.Block));
        SignalTo(near, code: 1);
        return true;
    }
}
~~~

和别的 BepInEx 插件一样，项目要引用游戏、Unity 和 BepInEx 的程序集。Rat Lab 这边只加 `RatLab.API.dll` 一个，目标框架和语言版本照[茶歇示例](../examples/TeaBreak/README.md)。

**名字和资源**

| 东西 | 规则 |
| --- | --- |
| 职业名 `pepper` | 小写字母、数字和连字符。地基拼成 `插件 GUID.名字` 作为编号，不同插件不会撞名。发布后别改 |
| 词表 | 嵌入资源名 `RatLab.pepper.tsv`。要有 `pepper`（名字）、`pepper.use`（动作说明）和每个数值的 `pepper.键名`。`pepper.tip` 可以不写。写法见[多语言示例](localization.md#给扩展作者的最小例子) |
| 文案里的数字 | 写 `{key}`、`{cooldown}`、`{block}` 这样的名字，地基填当前按键和本局数值。不用序号，少一项也不会错位 |
| 图标 | 嵌入资源名 `RatLab.pepper.png`，64×64，透明底。没有就用爪印 |

## 公开的类型

一共九个，都在 `RatLab.API` 命名空间。公开以后只加不改。`Panel`、`TextTable`、`Capture` 是已有的公开类型。

~~~csharp
public static class Roles
{
    public static IDisposable Register(BaseUnityPlugin plugin, RoleInfo role);
}

public sealed class RoleInfo
{
    public RoleInfo(string name, TextTable words);
    public RoleDuty Duty { get; set; }              // 默认 Support
    public int MinRats { get; set; }                // 开局至少几只鼠才抽，默认 1
    public bool Repeatable { get; set; }            // 同一局能不能发给几只鼠
    public bool Passive { get; set; }               // 没有按键、冷却和持续时间
    public RoleNumber Cooldown { get; set; }        // 秒，不填就没有冷却
    public RoleNumber Duration { get; set; }        // 秒，不填就是瞬发
    public bool Stoppable { get; set; }             // 生效期间再按一次提前结束
    public IReadOnlyList<RoleNumber> Numbers { get; set; }
    public Situation AllowWhile { get; set; }       // 从默认里放开
    public Situation BlockWhile { get; set; }       // 在默认上再挡
    public Func<RoleLogic> Logic { get; set; }
    public Func<RoleView> View { get; set; }
    public Action<RoleSignal> Received { get; set; }
}

public enum RoleDuty { Vanguard, Ranger, Support }  // 先锋、游侠、支援

public sealed class RoleNumber                      // 房主能调的一个整数
{
    public RoleNumber(string key, int initial, int min, int max, int step = 1, int scale = 1);
}

[Flags] public enum Situation { None = 0, Held = 1, Caged = 2, Trapped = 4, Busy = 8,
    Tunnel = 16, Covered = 32, Carrying = 64, Airborne = 128 }

public abstract class RoleLogic                     // 房主那边的规则
{
    public RatController Rat { get; }               // 活着的身体。死亡或离体时是 null
    public bool Active { get; }                     // 正在持续
    protected float Number(RoleNumber number);      // 本局数值，已除以 scale
    protected Situation SituationOf(RatController rat);
    protected void Say(string key);                 // 告诉本人，左下角
    protected void Stop();                          // 提前收招
    protected void SignalSelf(byte code, Vector3 position = default, float value = 0);
    protected void SignalTo(PlayerController player, byte code, Vector3 position = default, float value = 0);
    protected void SignalAll(byte code, Vector3 position = default, float value = 0);
    protected virtual void OnStart() { }
    protected virtual bool OnUse(in RoleUse use) => true;
    protected virtual void OnTick() { }
    protected virtual void OnStop() { }
    protected virtual void OnEnd() { }
}

public abstract class RoleView                      // 本人电脑上的手感和画面
{
    public RatController Rat { get; }
    public bool Active { get; }
    public float Boost { get; set; }                // 水平推力加成，0.35 是 +35%
    protected float Number(RoleNumber number);
    protected void Say(string key);
    protected virtual void OnStart() { }
    protected virtual void OnTick() { }
    protected virtual void OnEnd() { }
}

public readonly struct RoleUse
{
    public Vector3 Aim { get; }                     // 按键那一刻镜头朝哪
}

public readonly struct RoleSignal                   // 收到的一次通知
{
    public byte Code { get; }
    public Vector3 Position { get; }
    public float Value { get; }
    public RatController Rat { get; }               // 发出它的职业是谁的
    public float Number(RoleNumber number);
    public void Say(string key);
}
~~~

**三段代码各在一处跑。** `Logic` 只在房主那边，`View` 只在抽到职业的本人那边，`Received` 在收到通知的电脑上跑一次。

- 房主自己玩时，规则和画面在同一台电脑上。写在一个类里，作者很容易让画面直接读规则的字段，自己开房一切正常，朋友加入就坏了。分开后拿不到对方的字段。
- `Received` 是一次性的回调，不为每个旁观者留一个对象。这样没有谁来清理的问题，也不会把本人的画面带到厨师的电脑上。
- 每名玩家每局拿到新的 `Logic` 和 `View`。状态写成普通字段，下一局自然清空。

**不公开的部分。** 局次编号、连接收发、抽签过程、别人抽到了什么、技能条的坐标和颜色都不公开。缺入口就发 Issue。以后加一个成员不会弄坏已有的插件，删一个会。

### 先后顺序

1. 开局时房主先抽签，发出每人的首份状态，再把数值发给全员，然后才调 `Logic.OnStart`。所以在 `OnStart` 里发通知、挡抓取都有效。
2. 客机等首份状态和数值都到了，才建 `View`、放开局教学。数字不会先显示默认值。
3. `OnTick` 每帧一次，从 `OnStart` 之后到 `OnEnd` 之前都在跑，瞬发和被动职业也一样。只想在持续期间做事，先看 `Active`。
4. `OnStop` 只在真的生效过之后调一次，然后开始冷却。没有持续时间的技能不调它，放成的那一刻就开始冷却。
5. 对局结束、断线、被策反、百变鼠换走或出错，还在生效的先 `OnStop`，再 `OnEnd`。

被动职业设 `Passive = true`。它照样可以有 `Logic`。想让所有人都看见，在 `OnStart` 里 `SignalAll`，在 `OnEnd` 里再发一次收掉。

## 什么时候不能放

现在同一个问题有好几份答案。房主在 `Jobs` 和各技能里判一次，技能条在 `NativeHud.Blocked` 又判一次。两边对不上，就会出现技能条是满的、按了没反应。

改成一处：地基把鼠的情形收成一组标记，职业声明放开哪些、多挡哪些。房主和技能条用同一个结果，挡住的原因直接变成提示文案。

| `Situation` | 情形 | 默认 |
| --- | --- | --- |
| `Held` | 被厨师抱着 | 挡 |
| `Caged` | 在鼠笼里 | 挡 |
| `Trapped` | 被鼠夹夹住或被守望者扣住 | 挡 |
| `Busy` | 正在读条 | 挡，免得误按打断手上的事 |
| `Tunnel` | 正在鼠洞口或穿洞 | 不挡 |
| `Covered` | 躲在碗下或容器里 | 不挡 |
| `Carrying` | 叼着东西 | 不挡 |
| `Airborne` | 离地 | 不挡 |

昏迷、死亡、正在决斗或猜碗时谁都放不了，不用声明。放开和多挡分成两个字段，写其中一个不会把默认的冲掉。

**这张表只管按下去的那一刻。** 持续期间，被抱起或关进笼里会自动收招，除非声明了放开。读条、进碗、叼东西都不会打断已经生效的技能。

**多挡一条要写理由。** 自带职业照下表重填，给房主过目一次。加粗的是要改的，其余和现在一样。

| 职业 | 被抱 | 笼里 | 被夹 | 读条 | 洞口 | 碗下 | 叼东西 | 说明 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 萨满 | 否 | 否 | 否 | 能 | **能** | **能** | 能 | 落雷不挪动自己 |
| 侦察员 | 否 | 否 | 否 | 能 | **能** | **能** | 能 | 只改自己的视野 |
| 格斗家 | 改走挣脱 | 否 | 否 | 能 | **能** | **能** | 能 | 爆发不挪动自己 |
| 塔罗师 | 否 | 能 | 否 | 否 | 否 | 否 | **能** | 有几张牌要挪动身体。在碗下抽，这些牌会被剔掉，等于挑牌 |
| 魔术师 | 能 | 能 | 否 | 能 | 否 | 否 | 能 | 自己在碗下不能放。**队友在碗下或洞口可以选中**，换位时先让双方离开容器 |
| 通灵师 | 否 | 能 | 否 | 否 | 否 | 否 | 否 | 离体会留下原身，手里的东西和占着的容器没人管 |
| 傀儡师 | 否 | 否 | 否 | 否 | 否 | 否 | 否 | 披物和借身会改变东西归谁。已经披上的不受影响 |
| 欺诈师 | 否 | 否 | 否 | 能 | 否 | 能 | 否 | 还要站在地上。假鼠手里是空的，叼着东西一眼就能认出真身 |
| 飞鼠 | 否 | 否 | 否 | 否 | 否 | 否 | 否 | 滑翔和爬墙要空手 |

魔术师那一条要先改 `Swap.Exchange`。它现在不会让碗和洞口松开，直接放行会把容器卡死。

厨师的技能选目标是另一张表。躲进碗下能避开敲锅、追猎和报点，这是鼠的正经对策，保留。

## 联机

作者不碰网络。每件事由谁说了算：

| 事情 | 谁定 | 怎么传 |
| --- | --- | --- |
| 抽到什么 | 房主 | 只发给本人。帧里放职业编号的 64 位散列（FNV-1a），不放序号，插件多少和加载先后都不影响 |
| 按键 | 本人请求，房主核对后执行 | 带镜头朝向。目标由房主按朝向和位置自己找 |
| 冷却和持续时间 | 房主 | 沿用现有的 `Wait`、`Cooldown`、`BoostUntil` 三个字段 |
| 房主调过的数值 | 房主开局锁定 | 开局给全员发一次。冷却、持续和 `Numbers` 合计最多 8 个 |
| 通知 | `Logic` 调 `Signal` | 谁的职业、哪个职业、编号、位置和一个小数。机器厨师没有电脑，发给它的直接丢掉 |

**对局消息加一个种类字节。** 现在每条消息靠长度分辨种类，这次新增的数值消息长度不固定，再靠长度就分不清了。改成「局次编号、种类、正文」，种类写在一个枚举里。

种类字节就够，不另加版本号、序号和长度。对局频道的名字里带着插件版本，只有同版才收得到。顺序、重复和丢包由游戏的可靠有序通道负责，过期的由局次编号挡掉。

### 大厅

- 登记过职业的插件自动参加大厅核对，不用再写 `[LobbyModule]`。
- 同房有人没装或版本不同，这个插件的职业本局不进抽签，其他照常。设置页写明缺在谁那里。
- **首发前要改的一处：** 每人的模块清单上限是 512 字节，放不下的会被略去，等于没装。开放职业以后，装十来个扩展就会碰到。大厅格式发布后永久不变，要在首发前放宽到 2 KB。

### 职业出错

外部代码抛出异常时，地基记下插件和职业编号，按上面第 5 条收尾，让这名玩家本局变成普通鼠，对局继续。`View` 和 `Received` 出错只停那台电脑上这个职业的画面，本局不再重试。只在调用外部代码的那一个入口接住，自己的代码不加这层。

登记时查一次：名字格式、重名、词表缺不缺必需的键、数值范围、合计是否超过 8 个、主动职业有没有 `Logic`。不对就在启动时报错，不留到开局。

## 画面

| 部件 | 谁画 | 作者能给什么 |
| --- | --- | --- |
| 技能条 | 地基 | 图标和名字。绿色能用，金色正在生效并倒数，灰色不能用并写出原因 |
| 开局教学 | 地基 | `.use` 和可选的 `.tip` 两行 |
| 自己的结果提示 | 地基，左下 | `Say(词表键)`，按收到的人的语言显示 |
| 场景里的效果 | 作者自己做 | 粒子、模型和声音随意 |

位置和颜色照[对局里的提醒](standards.md#界面)。被动职业也有技能条，常亮，不写按键。

现有画面里还有几处重复要一起收掉。7 种常用颜色一共写了 18 遍，改用一张 `Palette` 表。技能条按职业写的分支，凡是只显示「能用、生效、冷却、被挡」的都走同一段代码。

## 设置

- 每个外部插件在 F8 里自动有**自己的一页**，列出它登记的职业、开关、数值和恢复默认。「鼠方职业」页末尾写一行，告诉房主还有哪些职业来自其他模组。
- 不塞进「职业与任务」页，有两个原因。那一页超过大小上限时会整页从客机消失，外来的词表也没法在客机按对方的语言显示。
- 值存在**作者自己的配置文件**里，节名是职业名。卸载插件不会在我们的文件里留下垃圾。
- 自带职业的滑条改用同一个 `RoleNumber`。只有房主能改，客机看到的是房主发来的内容。

## 哪些职业装得下

| 装得下 | 装不下，继续留在内部 |
| --- | --- |
| 按一下生效：萨满 | 自己有小游戏或专用场景：枪手、放逐者、赌徒 |
| 按一下持续一阵：用示例职业验证 | 换身体或离体：通灵师、傀儡师、魔术师 |
| 全程被动：幽影 | 靠储备而不是冷却：侦察员 |
| 需要朝向：欺诈师 | 由别人指派或会换招：内鬼、百变鼠。改写整套移动：飞鼠 |

装不下不影响首发。它们照样用上统一的情形表、技能条和设置，只是规则仍是内部代码。等外部作者真的要做同类职业，再加成员。

**首发先开鼠方职业。** 厨师流派有开局三选一、冷却随人数变化和多个小游戏，一起开要多测一倍。以后开放厨师时，给 `RoleInfo` 加一个阵营、给几个类加一个 `Chef` 属性，已有插件不用改。

## 内部怎么接

内部继续把 `Job` 当编号用，登记的职业在本机从 32 起排号。冷却、抽签和百变鼠的牌组都按编号查，不用改结构。联机时换成散列，收到后再换回本机编号。

要改的是把编号当下标或写死名单的地方，AG 逐处列过一份，共 13 处，主要在 `Words`、`RoleIcons`、`JobDraw`、`Cooldowns`、`HostOptions`、`SkillOptions` 和 `Session.ValidRoles`。`HostOptions` 在启动时建的字典不能再假定名单已经齐了，外部插件可能更晚才登记。

## 步骤

每步单独提交，做完能单独测。

| 步 | 做什么 | 会不会改变玩法 | 怎么算完成 |
| ---: | --- | --- | --- |
| 1 | 情形表，合并房主和技能条的判断 | 会，只改上表加粗的几格 | 单测列出「职业 × 情形」全表 |
| 2 | 对局消息加种类字节，大厅清单放宽到 2 KB | 不会 | 现有收发测试全过，双机一局 |
| 3 | 公开类型和登记。契约检查补上受保护的成员，现在它只看 `public`，看不见可重写的方法 | 不会 | 改一个 `protected` 方法能让契约检查失败。每个公开成员有说明 |
| 4 | 抽签、设置、技能条、教学接上登记的职业，搬萨满 | 不会 | 萨满的数值、文案和联机表现与搬之前一致 |
| 5 | 一个外部示例，在仓库外编译，Rat Lab 只引用发布的 `RatLab.API.dll` | 不会 | 双机跑通：都装、只有房主装、只有客机装、运行中抛异常 |
| 6 | 整包多人重测 | 不会 | 按[验证](verification.md)走一遍 |

第 1、2 步不依赖接口定稿，可以先动。

## 发布后的承诺

- `RatLab.API` 和 `RatLab.MapLoader` 的公开成员只加不改。非改不可时，先标 `[Obsolete]` 留过一个公开版本，再删。
- [契约检查](maintenance.md#分层验证)逐条比对公开成员，改了会失败。
- 外部插件按老版本编译，能在新版 Rat Lab 上直接用。同房各人仍要装同一版。

**留给自己的余地。** 要加的东西一律用这几种不破坏旧插件的写法：

- `RoleInfo` 是类，字段都有默认值。加一项就多一个可选字段。
- `RoleLogic` 和 `RoleView` 是抽象类，新方法只加有空实现的，不加必须实现的。
- `RoleInfo` 登记时复制一份，之后再改不生效。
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

- 不把游戏对象再包一层。作者本来就要直接用 `RatController`、`GameManager` 这些类型，现有的 `Round` 和 `Capture` 也是这样公开的。包一层等于把整个游戏抄成接口，公开面会大几十倍，游戏更新时照样要改。
- 不给 `OnTick` 设时间预算。任何 BepInEx 插件本来就能每帧跑代码，这里限制了也挡不住。
- 不开放自定义网络消息。`Signal` 不够用时，作者可以自己用游戏的消息接口。
- 不开放自定义技能条、提示位置和颜色。
- 不做厨师流派、整张餐厅布局和自定义任务的登记。
- 不做运行时卸载。对局中注销的职业用到本局结束。
- 不加专门的脚本语言或配置文件格式，C# 就够了。

## 要核对的

1. codex：情形表里「和现在一样」的格子有没有写错。
2. codex：`RoleView.Boost` 能不能接在 `Movement.Accelerate` 上，和自带的加成同时出现时怎么算。AG 试写的三个职业里有两个要改移动，没有它就得自己打补丁。
3. codex：大厅清单放宽到 2 KB 时，名单总长和分片要不要一起改。
4. AG：按这一版重写原来的三个职业，看还有没有要猜的地方。
