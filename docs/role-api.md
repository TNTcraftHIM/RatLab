# 职业接口设计稿

**状态：第四版，步骤 1～4 的地基已经写成代码，还没进过游戏。** 老鼠和厨师一起开，自带的 20 个职业全部搬上来。萨满已经搬完，其余照[搬一个内置职业](#搬一个内置职业)做。前三版由 AG 只看稿子试写七个职业、codex 评估、另一名代理独立审过全部源码，三方的意见都收在这一版里。定稿以后，对外的说明写进[扩展教程](modding.md)和[接口说明](api.md)，这一页只留决定和理由。

房主定的方向是[职业接口首发就开放，协议、接口、界面和设置一起统一](decisions.md)。

## 一句话

外部作者填一张表，写一段规则，想要特效再写一段画面。抽签、按键、冷却、联机、技能条、开局教学和设置页全由地基负责。Rat Lab 自己的职业走同一个入口，没有后门。

## 放在哪

| 部分 | 位置 | 理由 |
| --- | --- | --- |
| 作者用到的公开类型 | `RatLab.API.dll` 的 `RatLab.API` 命名空间 | 作者只引用一个文件。以后真要拆成单独的程序集，可以在原处留[类型转发](https://learn.microsoft.com/en-us/dotnet/standard/assembly/type-forwarding)，旧插件不用重新编译 |
| 运行职业的代码 | `RatLab.Advanced` 里单独一个目录 | 里面不出现任何职业的名字，由检查脚本把关。以后要拆成单独的插件，只是挪目录，作者不用重新编译 |
| 自带的职业 | 一个职业一个文件 | 登记表、规则和画面放在一起。加职业只加文件，几个人能同时写 |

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
| 职业名 `pepper`、数值键 `block` | 小写字母、数字和连字符，数值不能叫 `key`、`target`、`distance`、`use`、`tip`、`note`、`card`。地基把职业名拼成 `插件 GUID.名字` 作为编号，不同插件不会撞名。发布后别改，原因见[字段怎么分层](#字段怎么分层) |
| 词表 | 嵌入资源名 `RatLab.pepper.tsv`。要有 `pepper`（名字）、`pepper.use`（动作说明）和每个数值的 `pepper.键名`。`pepper.tip`（开局教学的第二行）和 `pepper.note`（设置页顶上的一句，不能写 `{名字}`）可以不写。写法见[多语言示例](localization.md#给扩展作者的最小例子) |
| 文案里的数字 | 写 `{key}`、`{cooldown}`、`{block}` 这样的名字，地基填当前按键和本局数值，`Say` 的文字也会填。`{key}` 是技能键，`{target}` 是 `Target` 选中的玩家或物品，`{distance}` 是自己离他几米，留一位小数，这两个只在 `Hint` 里填。别的键写游戏的输入名：`{Sprint}`、`{Jump}`、`{Prone}`、`{Taunt}`、`{Interact_Use}`、`{Interact_Use_2}`、`{Interact_LMB}`、`{Interact_RMB}`。`职业名` 和 `职业名.` 开头的行登记时逐行查，写了填不出来的名字就报错。不用序号，少一项也不会错位。设置页和文案显示的都是除以 `scale` 之后的数。百分比写成 `+{boost}%`，代码里自己除以 100 |
| 图标 | 嵌入资源名 `RatLab.pepper.png`，正方形，建议 128×128，透明底。没有或读不出来就用爪印，日志写一行 |

## 公开的类型

一共十一个，都在 `RatLab.API` 命名空间。公开以后只加不改。`Panel`、`TextTable`、`Capture` 和 `Round` 是已有的公开类型。

**什么该公开，看自己用了几次。** 自带职业里有两个以上要用的成员才公开。只有一个职业要用的先留在内部，等外部作者也要了再放出来。

~~~csharp
public static class Roles
{
    public static IDisposable Register(BaseUnityPlugin plugin, RoleInfo role);
}

public static class Round                           // 已有的类型，只加这两个
{
    public static IDisposable Occupy(PlayerController player);  // 房主那边调，释放句柄就还回去
    public static Situation SituationOf(PlayerController player);
}

public enum RoleSide { Rats, Chef }
public enum RoleDuty { Vanguard, Ranger, Support }  // 先锋、游侠、支援，只管老鼠怎么配队

public sealed class RoleInfo
{
    public RoleInfo(string name, TextTable words);
    public RoleSide Side { get; set; }              // 默认 Rats
    public RoleDuty Duty { get; set; }              // 默认 Support
    public int MinRats { get; set; }                // 开局至少几只鼠才抽，默认 1
    public bool Repeatable { get; set; }            // 同一局能不能发给几只鼠
    public bool Passive { get; set; }               // 没有按键和冷却
    public RoleNumber Cooldown { get; set; }        // 秒，从放成那一刻算。老鼠不填就没有冷却，厨师不填用通用冷却
    public bool OwnCooldown { get; set; }           // 冷却自己管：冷却中也能按，放成后不自动计时
    public RoleNumber Duration { get; set; }        // 秒，不填就是瞬发
    public RoleReserve Reserve { get; set; }        // 用储备代替冷却和持续时间
    public IReadOnlyList<RoleNumber> Numbers { get; set; }
    public Situation AllowWhile { get; set; }       // 从默认里放开
    public Situation BlockWhile { get; set; }       // 在默认上再挡
    public Func<RoleLogic> Logic { get; set; }
    public Func<RoleView> View { get; set; }
    public Action<RoleSignal> Received { get; set; }
}

public sealed class RoleNumber                      // 房主能调的一个整数
{
    public RoleNumber(string key, int initial, int min, int max, int step = 1, int scale = 1);
}

public sealed class RoleReserve                     // 边用边耗，停了慢慢回
{
    // 装满几秒、至少剩几秒才能开、每次至少扣几秒、停用后等几秒才开始回、每补回 1 秒要几秒
    public RoleReserve(RoleNumber seconds, float minStart, float minSpend, RoleNumber rest, RoleNumber refill);
}

[Flags] public enum Situation { None = 0, Held = 1, Caged = 2, Trapped = 4, Busy = 8,
    Tunnel = 16, Covered = 32, Carrying = 64, Airborne = 128, Ghost = 256, Away = 512 }

public abstract class RoleLogic                     // 房主那边的规则
{
    public PlayerController Player { get; }         // 此刻控制的身体，可能是幽灵
    public RatController Rat { get; }               // 活着的鼠身，否则是 null
    public ChefController Chef { get; }             // 厨师，否则是 null
    public bool Active { get; }                     // 正在生效
    protected float Left { get; set; }              // 还能持续几秒。写成无穷大就一直到自己收
    protected float Wait { get; set; }              // 冷却还剩几秒，可以加减
    protected float Cooldown { get; }               // 本局的冷却值。厨师不填时是按鼠数算好的通用冷却
    protected float Number(RoleNumber number);      // 本局数值，已除以 scale
    protected Situation SituationOf(PlayerController player);
    protected void Occupy(PlayerController player);  // 拉他去别处，直到 Release 或 OnEnd
    protected void Release(PlayerController player);
    protected void Say(string key);                 // 告诉本人，左下角
    protected void Refuse(string key);              // 没放成时告诉本人为什么，技能条抖一下
    protected void Stop();                          // 提前收招
    protected void SignalSelf(byte code);
    protected void SignalSelf<T>(byte code, in T data) where T : unmanaged;
    protected void SignalTo(PlayerController player, byte code);
    protected void SignalTo<T>(PlayerController player, byte code, in T data) where T : unmanaged;
    protected void SignalAll(byte code);
    protected void SignalAll<T>(byte code, in T data) where T : unmanaged;
    protected virtual void OnStart() { }
    protected virtual bool OnUse(in RoleUse use) => true;
    protected virtual void OnAgain(in RoleUse use) { }  // 生效期间又按了一次
    protected virtual void OnReceive(in RoleSignal signal) { }  // View.Send 发来的
    protected virtual void OnTick() { }
    protected virtual void OnStop() { }
    protected virtual void OnEnd() { }
}

public abstract class RoleView                      // 本人电脑上的手感和画面
{
    public PlayerController Player { get; }
    public RatController Rat { get; }
    public ChefController Chef { get; }
    public bool Active { get; }
    public float Left { get; }                      // 和规则那边同一份，只能看
    public float Wait { get; }
    public Situation Situation { get; }             // 自己此刻的情形
    public float Boost { get; set; }                // 水平推力加成，0.35 是 +35%。换职业或结束时自动归零
    protected Situation SituationOf(PlayerController player);
    protected float Number(RoleNumber number);
    protected void Say(string key);
    protected void Send(byte code);                 // 发给自己的 Logic
    protected void Send<T>(byte code, in T data) where T : unmanaged;
    protected PlayerController Nearest(float degrees, float metres, Func<PlayerController, bool> fits);
    protected virtual void OnStart() { }
    protected virtual void OnReceive(in RoleSignal signal) { }  // 自己的 Logic 发来的
    protected virtual void OnTick() { }
    protected virtual void OnEnd() { }
    protected virtual NetworkObject Target() => null;   // 现在按下去会选中谁，他身上会亮轮廓
    protected virtual bool OnAim(bool held) => false;  // 按住瞄准、松开才放就返回 true，预览画在这里
    protected virtual bool OnPress(ref NetworkObject target) => true;  // 自己按下的那一刻，在发给房主之前。返回 false 就不发
    protected virtual string Blocked() => null;         // 自己的限制，返回原因的词表键
    protected virtual string Hint() => null;            // 技能条上面那行，没话说就返回 null
    protected virtual string Status() => null;          // 换掉右侧默认的文字，直接写。冷却和 Blocked 有原因时也先用它
    protected virtual float? Fill() => null;            // 技能条填多满，0 到 1，超出按最近的一头算。null 就按默认画
    protected virtual bool Glow() => Active;            // 技能条要不要亮成金色
}

public readonly struct RoleUse                      // 一次按键
{
    public Vector3 Eye { get; }                     // 镜头在哪
    public Vector3 Aim { get; }                     // 朝哪看，长度是 1
    public NetworkObject Target { get; }            // View.Target 选中的，已经不在场就是 null
    public int Presses { get; }                     // 被抱着时这是第几下，没被抱是 0
}

public readonly struct RoleSignal                   // 收到的一次通知
{
    public byte Code { get; }
    public ulong OwnerId { get; }                   // 谁的职业发的。整局不变，死了也认得出
    public PlayerController Player { get; }         // 他此刻的身体，不在场就是 null
    public T Read<T>() where T : unmanaged;
    public float Number(RoleNumber number);
    public void Say(string key);
}
~~~

**三段代码各在一处跑。** `Logic` 只在房主那边，`View` 只在抽到职业的本人那边，`Received` 在收到通知的电脑上跑一次。

- 房主自己玩时，规则和画面在同一台电脑上。写在一个类里，作者很容易让画面直接读规则的字段，自己开房一切正常，朋友加入就坏了。分开后拿不到对方的字段。
- `Received` 是一次性的回调，不为每个旁观者留一个对象。这样没有谁来清理的问题，也不会把本人的画面带到别人的电脑上。
- 通知都先到 `Received`。如果是自己的职业发的，再交给本人的 `View.OnReceive`。画面要一直显示的东西在这里存成字段，比如追猎者的层数、枪手剩几发子弹。
- 通知里要提到别人，就把游戏自带的 `NetworkObjectReference` 放进数据。`OwnerId` 只表示谁的职业发的。
- 每名玩家每局拿到新的 `Logic` 和 `View`。状态写成普通字段，下一局自然清空。构造函数里还读不到 `Player` 和数值，准备工作写在 `OnStart`。
- `Target` 由本人选，因为只有本人的画面知道准星下是谁。地基每帧问一次，用来亮轮廓和写名字，按下那一刻把它发给房主。房主只核对这一个还合不合格，不重新选，规则写在 `OnUse` 里。`NetworkObject` 是 Unity 联机库 `Unity.Netcode` 里的类型。
- `OnAim` 给「按住瞄准、松开才放」的技能用，默认返回 `false`，一按就放。按下和按着的每一帧以 `held: true` 调，返回 `true` 就等松开，预览也画在这里。松开、作废或职业结束时以 `held: false` 再调一次，把预览收掉。按着时返回 `false`，或者情形、冷却变了，这一下就作废，要重新按。点一下就松开也照样放。是否瞄准每一下单独问，枪手持枪时返回 `true`，空手召回枪时返回 `false`。例如：

  ~~~csharp
  protected override bool OnAim(bool held)
  {
      _ring.SetActive(held);
      return held;
  }
  ~~~
- `OnPress` 在自己按下的那一刻调，`OnAim` 等松开的是松开的那一刻。用来当场放画面和声音，比如枪手松开时收紧的圈。只在这一下会发给房主时才调，情形不允许或还在冷却就不调，`OwnCooldown` 的职业冷却中也调。`Blocked` 有原因时照样调。它可以换掉 `Target`，比如不想提前亮轮廓的就在这里才选。返回 `false` 就不发，开局三选一也不会因此选定。它出错时这一下照常发出去。
- 技能条先看情形，再看冷却，最后看 `Blocked`。`Wait` 大于 0 就是灰色加倒计时，`OwnCooldown` 的职业也一样。`Blocked` 有原因时，原因写在上面一行，右侧先写 `Status`，没有才写「不能用」。生效中不看 `Blocked`，只写还剩多久，`OwnCooldown` 的职业除外，它们生效中还能再按。
- `Nearest` 找准星周围几度以内、几米以内、看得见又合格的玩家，取夹角最小的那个，跳过 `Away` 的人。夹角从镜头量，距离从自己的身体量。1.0.1 的[塔罗师代抽](protocol.md#塔罗师抽牌)直接检查鼠身命中，不用 `Nearest`。
- `Send` 给按键以外的操作用，比如枪手开枪、内鬼报点时的镜头。内容由作者在 `OnReceive` 里核对。

**不公开的部分。** 局次编号、连接收发、抽签过程、别人抽到了什么、技能条的坐标和颜色都不公开。缺入口就发 Issue。以后加一个成员不会弄坏已有的插件，删一个会。

### 先后顺序

1. 开局时房主先抽签，发出每人的首份状态，再把数值发给全员，然后才调 `Logic.OnStart`。所以在 `OnStart` 里发通知、挡抓取都有效。
2. 客机等首份状态和数值都到了，才建 `View`、放开局教学。数字不会先显示默认值。
3. `OnTick` 每帧一次，从 `OnStart` 之后到 `OnEnd` 之前都在跑，瞬发和被动职业也一样。只想在生效期间做事，先看 `Active`。
4. 冷却从放成那一刻算，和现在一致。要从收招算起，就在 `OnStop` 里把 `Wait` 设回冷却值。
5. `OnUse` 返回 `true` 以后，作者没动过的 `Left` 和 `Wait` 才填默认值。没写 `Duration` 但自己给了 `Left`，也算正在生效。
6. `OnStop` 只在真的生效过之后调一次，没有生效过的技能不调。`Stop()` 当场就调它。不管怎么停的，里面都能读到剩下多少 `Left`，出来以后归零。0 是时间用完了，大于 0 是提前停的。通灵师、放逐者和枪手要分清这两种。
7. 生效期间再按一次走 `OnAgain`，也会重新选一次 `Target`。什么都不写就是没反应。想让它提前收招，写一句 `Stop()`。
8. 对局结束、断线、被策反、百变鼠换走或出错，还在生效的先 `OnStop`，再 `OnEnd`。`OnEnd` 只调一次。

**厨师多三条。** 触发键是冲刺键，原版厨师不冲刺，不会冲突。不填 `Cooldown` 就用房主调的厨师通用冷却，它随开局鼠数变，用 `Cooldown` 读得到。开局三选一由地基负责，外部流派一样进候选，卡片上写名字和 `.use`，选定以后才调 `OnStart`。还没选定就按技能键，会先拿眼前这一个试放，放成了才算选定。没放成就收掉，接着挑，所以这时 `OnStart` 和 `OnEnd` 会多走一遍。

**什么时候自动收招。** 生效期间眩晕、死亡、被别人的职业用 `Occupy` 拉走，或者被抱起、关进笼里而没有声明放开，地基会收招。踩中鼠夹、进碗、读条和厨师抱起鼠都不会。复活后还是原来的职业，不重新 `OnStart`，只是 `Player` 和 `Rat` 换成新身体。

**留在别人画面里的特效**，挂在 `signal.Player` 的身体下面，断线、换图时跟着身体一起消失。要按人收掉，用 `OwnerId` 认人。

被动职业设 `Passive = true`。它照样可以有 `Logic`，但没有生效和收招，`Active` 一直是 `false`，也不调 `OnStop`。想让所有人都看见，在 `OnStart` 里 `SignalAll`，在 `OnEnd` 里再发一次收掉。

## 什么时候不能放

现在同一个问题有好几份答案。房主在 `Jobs` 和各技能里判一次，技能条在 `NativeHud.Blocked` 又判一次。两边对不上，就会出现技能条是满的、按了没反应。

改成一处：地基把鼠的情形收成一组标记，职业声明放开哪些、多挡哪些。房主和技能条用同一个结果，挡住的原因直接变成提示文案。

| `Situation` | 情形 | 老鼠默认 | 厨师默认 |
| --- | --- | --- | --- |
| `Held` | 被厨师抱着 | 挡 | |
| `Caged` | 在笼子里 | 挡 | |
| `Trapped` | 被鼠夹夹住或被守望者扣住 | 挡 | |
| `Ghost` | 死后变成幽灵。放开后只认首次真正死亡时的职业，默认能成功一次，不检查也不重置生前冷却 | 挡 | |
| `Busy` | 正在读条 | 挡，免得误按打断手上的事 | 不挡 |
| `Tunnel` | 正在鼠洞口或穿洞 | 不挡 | |
| `Covered` | 躲在碗下或容器里 | 不挡 | |
| `Carrying` | 叼着东西，或厨师抱着鼠、拿着东西 | 不挡 | 挡 |
| `Airborne` | 离地 | 不挡 | 不挡 |

**1.0.1 的首死翻牌。** 内置[塔罗师](../src/RatLab.Advanced/Rats/TarotReader.cs)实现内部接口 `IGhostCooldown`，由 [RoleRun](../src/RatLab.Advanced/Roles/RoleRun.cs) 为首死幽灵单独计时。只有它能在冷却后重试。外部职业和通灵师仍用上表的默认规则。

昏迷和 `Away` 时谁都放不了，不用声明。放开和多挡分成两个字段，写其中一个不会把默认的冲掉。

**`Away` 是身体此刻不归他管**，比如在决斗、放逐、猜碗，灵魂离了体，或者正被傀儡师披着。现在各职业互相问这件事，代码里有 99 处，每加一个小游戏就要改一遍，外部的小游戏谁也看不见。改成谁拉人谁调 `Occupy`，别的职业只看 `SituationOf`。有五个自带职业要用。

**不是职业的模组也用同一个标记。** 比如有人做了载具，老鼠上车时在房主那边调 `Round.Occupy`，下车时释放句柄。只有两种选择：调了，这只老鼠就归载具管，自己放不了技能，别的职业也选不中它；不调，它就还是一只普通老鼠，坐在车里照样会被放逐。忘了释放的，对局结束时地基一起清掉。

**这张表只管第一次按下去的那一刻。** 生效以后[什么时候会收招](#先后顺序)是另一回事，再按一次也不看这张表。

职业自己的限制写在 `View.Blocked`，比如饱食度不够、附近没有目标。技能条显示它返回的原因，房主在 `OnUse` 里再判一次。

**多挡一条要写理由。** 自带职业照下表重填，给房主过目一次。加粗的是要改的，其余和现在一样。

| 职业 | 被抱 | 笼里 | 被夹 | 读条 | 洞口 | 碗下 | 叼东西 | 说明 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 萨满 | 否 | 否 | 否 | 能 | **能** | **能** | 能 | 落雷不挪动自己 |
| 侦察员 | 否 | 否 | 否 | 能 | **能** | **能** | 能 | 只改自己的视野 |
| 格斗家 | 改走挣脱 | 否 | 否 | 能 | **能** | **能** | 能 | 爆发不挪动自己 |
| 塔罗师 | 否 | 能 | 否 | 否 | 否 | 否 | 否 | 有几张牌要挪动身体。在碗下抽，这些牌会被剔掉，等于挑牌 |
| 魔术师 | 能 | 能 | 否 | 能 | 否 | 否 | 能 | 自己在碗下不能放。**队友在碗下或洞口可以选中**，换位后由魔术师接手那只碗 |
| 通灵师 | 否 | 能 | 否 | 否 | 否 | 否 | 否 | 离体会留下原身，手里的东西和占着的容器没人管 |
| 傀儡师 | 否 | 否 | 否 | 否 | 否 | 否 | 否 | 披物和借身会改变东西归谁。已经披上的不受影响 |
| 欺诈师 | 否 | 否 | 否 | 能 | 否 | 能 | 否 | 还要站在地上。假鼠手里是空的，叼着东西一眼就能认出真身 |
| 飞鼠 | 否 | 否 | 否 | 否 | 否 | 否 | 否 | 滑翔和爬墙要空手 |
| 幽影 | 否 | 否 | 否 | 能 | 否 | 否 | 能 | 被动，「否」是整个显形。读条时越久越显眼，叼着的东西一直看得见 |

魔术师换到碗下的队友时，`Swap.Exchange` 先让队友按原版出碗，再让魔术师钻进去。碗只认一个主人，少了哪一步都会卡死。洞口没有占用关系，只要让落地的鼠沿用队友的朝向，免得马上被送进洞。

厨师流派里，枪手和牧羊人放开 `Carrying`，因为一个拿着枪，一个抱着鼠，其余照默认。厨师选目标是另一回事，写在各自的规则里。躲进碗下能避开敲锅、追猎和报点，这是鼠的正经对策，保留。

## 联机

作者不碰网络。每件事由谁说了算：

| 事情 | 谁定 | 怎么传 |
| --- | --- | --- |
| 抽到什么 | 房主 | 只发给本人。帧里放职业编号的 64 位散列（FNV-1a），不放序号，插件多少和加载先后都不影响 |
| 按键 | 本人请求，房主核对后执行 | **所有职业同一条请求**：哪个职业、按键时刻、镜头位置和朝向、选中的目标。现在的瞄准、抽牌、披物、决斗四条请求并成这一条 |
| 冷却和持续时间 | 房主 | 沿用现有的 `Wait`、`Cooldown`、`BoostUntil` 三个字段 |
| 房主调过的数值 | 房主开局锁定 | 开局给全员发一次，只发本局能抽到的职业，别的职业可能有人没装。现在每人每 0.4 秒重复发的 67 个参数改由它来填，从状态里拿掉 |
| 通知 | `Logic` 调 `Signal` | 谁的职业、哪个职业、编号，再加作者自己定的一小块数据，上限 256 字节，超了在发送那台电脑上报错。机器厨师没有电脑，发给它的直接丢掉 |
| 其他操作 | 本人调 `View.Send`，房主核对 | 和通知同一种格式，方向相反 |

**对局消息加一个种类字节。** 现在每条消息靠长度分辨种类，这次新增的数值消息长度不固定，再靠长度就分不清了。改成「局次编号、种类、正文」，种类写在一个枚举里。

种类字节就够，不另加版本号、序号和长度。对局频道的名字里带着 Rat Lab 的版本，只有同版才收得到。外部插件不同版就[不进抽签](#大厅)。所以 `Read<T>` 两端的结构相同，读错就是写错了代码，直接报错，不另给 `TryRead`。大厅只比版本号，作者改了数据结构就要升版本号。顺序、重复和丢包由游戏的可靠有序通道负责，过期的由局次编号挡掉。

**没有「持续同步的状态」这种东西。** 通道可靠有序，对局又不让中途加入，变的时候 `SignalAll` 一次，效果和每帧同步一样。

**客机遇到不认识的职业编号，当作没有职业**，技能条留空。现在编号超出名单会让这名玩家的整份状态作废。

### 大厅

- 登记过职业的插件自动参加大厅核对，不用再写 `[LobbyModule]`。
- 同房有人没装或版本不同，这个插件的职业本局不进抽签，其他照常。设置页写明缺在谁那里。
- 大厅的哪些部分定死、要加东西往哪加，见[字段怎么分层](#字段怎么分层)。几处上限要在首发前放宽，见[首发前必须定下来的](#首发前必须定下来的)。

### 职业出错

外部代码抛出异常时，地基记下插件和职业编号，按上面第 8 条收尾，让这名玩家本局变成没有职业的鼠或厨师，对局继续。`View` 和 `Received` 出错只停那台电脑上这个职业的画面，本局不再重试。只在调用外部代码的那一个入口接住，自己的代码不加这层。挡的是真会出的事：现在房主每帧先跑职业再发状态，哪个职业在这里抛错，后面的发送就停了，一秒多以后**所有人**的技能条都会消失。

登记时查一次：职业名和数值键的格式、重名、词表缺不缺必需的键、文案里的 `{名字}` 填不填得出来、数值范围、主动职业有没有 `Logic`，还有插件 GUID 有没有超过 64 个字符。大厅清单不收更长的 GUID，超了它的职业永远抽不到。全部查完才登记，不对就在启动时报错，不会留下半页设置，也不拖到开局。登记时复制一份，之后再改 `RoleInfo` 不生效。

### 首发前必须定下来的

这些由收的那一方检查，第一版放出去以后，旧版本会一直按旧规矩拒收，再也改不了。

| 改什么 | 现在 | 改成 | 不改会怎样 |
| --- | --- | --- | --- |
| 模块清单，每人 | 最多 512 字节 | 收 2 KB | 装十来个扩展就放不下，被略去的等于没装，它的职业悄悄不进抽签 |
| 房规正文 | 最多 16 KB | 收 64 KB，发的那一方先限 32 KB | v55 实测已经用到 15,739 字节，外部插件的页最先被丢，客机看不到 |
| 房规里读不懂的行 | 全部房规都不显示 | 跳过这一行，页上写明有几行看不到。管层级的三种行除外，见[字段怎么分层](#字段怎么分层) | 以后设置页一种新控件都加不了 |
| 房规每行后面多出来的列 | 全部房规都不显示 | 按开头的字符认，现在只有 `@`，是翻译标签，其余的不管。不能按位置认，翻译标签放不下时会省掉，后面的列会错位 | 以后一列都加不了 |
| 房规里三种新列的开头 | 没有 | `t=` 写放在哪个页签或挂在哪个插件下面，`d=` 写默认值，`m=1` 表示选项改过。不写或不认识就按没有处理 | 第一版的客机看不到哪些数被房主改过，外部模组也归不了类 |
| `IPanelView` 和注册它的两个方法 | 公开 | 改成内部 | 公开的接口永远不能加成员。只有我们自己在用 |
| 四个插件类 | `public` | `internal` | 没进契约检查，别人却能引用 |
| 五个 DLL 版本不齐 | 不查 | 启动时比一次版本，不同就停用并写明哪个旧 | 玩家只更新了一半文件时，会在对局中间才出错。以后最旧的那一半就是第一版 |

「收得下」和「发多少」分开定。收的上限永久不变，发的上限以后哪一版都能调。

## 画面

| 部件 | 谁画 | 作者能给什么 |
| --- | --- | --- |
| 技能条 | 地基 | 图标和名字。绿色能用，金色正在生效并倒数，灰色不能用并写出原因。条不表示时间时用 `Fill` 写填多满，用 `Glow` 写何时变金色 |
| 开局教学 | 地基 | `.use` 和可选的 `.tip` 两行 |
| 自己的结果提示 | 地基，左下 | `Say(词表键)`，按收到的人的语言显示 |
| 技能条上的文字 | 地基 | `Blocked` 写不能用的原因，`Hint` 换按键说明，`Status` 写右侧的短数字 |
| 场景里的效果 | 作者自己做 | 粒子、模型和声音随意 |

位置和颜色照[快查表](cheatsheet.md#选一个位置)。

用储备的职业，右侧一直写还剩几秒，`Status` 只写在原版那一行按键上，生效时也写，比如「结束侦察」。储备没满时，下面那行由地基写几秒后回充、还要多久能再放，盖过 `Hint`。

被动职业也有技能条，不写按键，挡住它的情形照样让条变灰。它写了 `Status` 就一直用自己的文字，被抱住和不能行动时也留着，没写才由地基写原因。

现有画面里还有几处重复要一起收掉。7 种常用颜色一共写了 18 遍，改用一张 `Palette` 表。技能条里按职业写的分支全部拿掉，每个职业在自己的 `View` 里说要显示什么，位置和颜色仍由地基定。

## 设置

- F8 是一张板，页签是本局、老鼠、厨师、任务、地图和玩家，最多两层。外部职业排在「老鼠」或「厨师」名单的最后，点它就在右边调数值。12-31 #14676
- 名单只是画在一起。发给客机时仍是**一个插件一页**，用插件自己的词表，超过大小上限也只丢它自己那页。
- 模组的其他设置在「更多」页签里占一行，用 `Panel.RegisterOptions` 登记。
- 登记时可以写明**挂在哪个模组下面**，填对方的插件 GUID。有别的模组挂着的，自己占一个页签，左边列出挂着的模组。比如载具基座下面列着皮卡和滑板。对方没装就留在「更多」。
- 值存在**作者自己的配置文件**里，节名是职业名，键名是数值键，开关叫 `Enabled`。卸载插件不会在我们的文件里留下垃圾。
- 自带职业的滑条改用同一个 `RoleNumber`。只有房主能改，客机看到的是房主发来的内容。

## 字段怎么分层

[CloudEvents](https://github.com/cloudevents/spec/blob/main/cloudevents/spec.md#context-attributes) 把字段分成必填、可选和扩展三层，这里照用。**固定的**一直都有，发布后不改。**能加的**可以不写，不写就按默认值。**作者自己的**由作者起名，地基不管内容是什么意思。

| 数据 | 会碰上别的版本吗 | 固定的 | 能加的 | 作者自己的 | 读到不认识的 |
| --- | --- | --- | --- | --- | --- |
| 登记表 `RoleInfo` | 会，插件可能按旧版编译 | 职业名和词表。主动职业还要有 `Logic` | 其余每一项 | 数值、文案、三段代码 | 拒绝。插件比 Rat Lab 新时，BepInEx [不加载它](modding.md#6-发布你的插件) |
| 大厅消息 | 会 | [消息头和成员清单](compatibility.md#规则和理由) | 新的消息种类，房规页的新行和新列 | 插件的 GUID、版本和它那一页房规 | 跳过，其余照常 |
| 对局消息 | 不会，见[联机](#联机) | 没有，各端一起换版，格式随时能改 | 不留 | 通知的编号和数据 | 职业编号当作没有职业，其余算写错了代码 |
| 设置文件 | 会，玩家会升级和降级 | 节名、键名和单位 | 新键，文件里没有就用默认值 | 数值键 | [原样留着](compatibility.md#哪些会被别的版本读到)，存盘时写回去 |

**必填的不再增加。** 旧插件不会写新字段，所以新字段的默认值必须等于没有它时的做法。`RoleNumber` 和 `RoleReserve` 也只加可选属性，不动构造函数。Protobuf 劝人[永远别加必填字段](https://protobuf.dev/best-practices/dos-donts/#add-required)，Kubernetes 要求[没用到新东西的旧调用，结果和以前一样](https://github.com/kubernetes/community/blob/master/contributors/devel/sig-architecture/api_changes.md#on-compatibility)。

**地基的名字和作者的名字分开。** 作者起的名字只用小写。`key`、`target`、`distance`、`use`、`tip`、`note`、`card` 已经给文案用了，数值不能叫这七个名字，这份名单发布后不再加长。以后地基要新名字，一律大写开头，和 `Enabled` 一样。不分开的话，哪天地基加一个 `weight` 设置，而作者早就有一个叫 `weight` 的数值，BepInEx 会把[同一项设置](https://github.com/BepInEx/BepInEx/blob/v5.4.23.5/BepInEx/Configuration/ConfigFile.cs)交给两边，互相改值。Kubernetes 的标签也这样分，[不带前缀的归用户，自己的都带前缀](https://kubernetes.io/docs/concepts/overview/working-with-objects/labels/#syntax-and-character-set)。

**换了意思就换名字，旧名字不再用。** 设置文件里存的是除以 `scale` 之前的整数。`scale` 从 1 改成 10 还沿用旧键，房主存的 45 秒就变成 4.5 秒。职业改名等于换了一个新职业，房主调过的值不会跟过去。Protobuf 同样规定[编号不复用，类型不乱改](https://protobuf.dev/best-practices/dos-donts/#reuse-number)。

**只有不影响玩法的才能跳过。** 房规页只是给客机看的，读不懂的行可以跳过，但要写明有几行看不到，免得客机以为规则就这些。影响玩法的一律比版本号，见[大厅](#大厅)。[Piik 的接口规则](https://github.com/TNTcraftHIM/Piik/blob/bef8fe2dd67a2f451fb3c74009e47fcbf9b58a44/docs/standards/versioning.md#extending-interfaces)也这样分，并要求第一版就定好遇到陌生值怎么办。RimWorld 是反例，旧版读到新标签会报错，作者每用一个新标签都要[另外标一句「没有就忽略」](https://rimworldwiki.com/wiki/Modding_Tutorials/About.xml)。

**故意关死的，以后也不加：**

- `RoleSide` 只有两边，原版就只有鼠和厨师。
- 房规里管层级的行只有 `P`、`F` 和 `E`，前两种打开子页，`E` 收尾。旧版跳过一个陌生的开头，会在它的收尾处退错一层。

**以后可能加值的**是 `Situation` 和 `RoleDuty`。新的 `Situation` 默认不挡，旧职业不受影响。作者读 `SituationOf` 时只查自己要的那几位，别拿整个值和 `None` 比，不然多一种情形，旧插件的判断就变了。[.NET 设计规范](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/enum#adding-value-to-enums)提醒的就是这种情况。

**不加的：**

- 什么都能塞的附加数据表。Fabric 的模组清单有一个 [`custom`](https://wiki.fabricmc.net/documentation:fabric_mod_json_spec#custom_fields)，因为清单是一份静态文件。这里的登记表就是代码，作者要存什么，写成自己的字段就行。
- 预留的空字段和枚举值。[同一份 .NET 规范](https://learn.microsoft.com/en-us/dotnet/standard/design-guidelines/enum)说预留值只会让人用错，要用时直接加。
- 开局前协商各自支持什么，理由见[兼容规则](compatibility.md#考虑过不做)。

## 自带的 20 个职业怎么搬

搬的是谁来管。抽签、按键、冷却、技能条、教学和设置归地基，技能本身的代码原样留着，从新文件里调用。

| 职业 | 用到接口的哪些部分 | 还留在内部的 |
| --- | --- | --- |
| 萨满 | `OnUse` | 无 |
| 幽影 | 被动、`Fill`、`Glow`、`Hint` | 身体编号仍在状态帧里，半透明材质，静步 |
| 格斗家 | `Duration`、放开 `Held`、`Presses` | 免费冲刺 |
| 欺诈师 | `Aim`、`Duration`、`Boost` | 假鼠和假碗 |
| 侦察员 | `Reserve`、`OnAgain` 收招 | 剪影，厨师看见你时的预警和它的转发 |
| 飞鼠 | 被动 | 滑翔、爬墙和蹬墙 |
| 魔术师 | 放开 `Held` 和 `Caged`、`Blocked` | 换位落点 |
| 傀儡师 | `Target`、`Left` 不限时、`OnAgain` 揭开、`Occupy` 替身 | 披物和替身 |
| 塔罗师 | `Target`、放开 `Caged` 和 `Ghost`、`SignalTo` 发牌 | 牌效 |
| 通灵师 | `Reserve`、放开 `Caged` 和 `Ghost`、`OnAgain` 归位、`Occupy` 原身 | 离体和借尸 |
| 百变鼠 | 被动 | 轮换别人的职业，入口先不公开 |
| 内鬼 | `OnUse` 报点、`Send` 镜头 | 中途指派，入口先不公开 |
| 循声者 | `Left` 作追加窗口、`OnAgain`、`Wait` 加时 | 听声判定 |
| 守望者 | `Duration`、`OnAgain` 召回 | 稻草人和机器厨师 |
| 隐行者 | `OnAgain` 现身、`OwnCooldown` | 隐身材质和静音 |
| 牧羊人 | 放开 `Carrying`、`MinRats = 3`、`OwnCooldown`、`Blocked` | 策反和报点标记 |
| 追猎者 | `Left`、`Wait` 减时、`Hint`、`View.OnReceive` 收层数 | 分析和层数 |
| 枪手 | `Target`、`OwnCooldown`、放开 `Carrying`、`Occupy`、`Send` 开枪、`View.OnReceive` 收弹数 | 决斗场和枪 |
| 放逐者 | `Target`、`Wait` 减半、`Occupy` | 闯关场 |
| 赌徒 | `Blocked`、自己的 `Cooldown`、`Occupy` | 猜碗场 |

决斗、闯关和猜碗里对手的操作仍走我们自己的消息。外部作者做这类小游戏时，同样可以用游戏自带的消息接口。

**玩法不变。** 数值、文案和手感照旧，只有「什么时候不能放」那张表里加粗的几格会变。

### 搬一个内置职业

照[萨满](../src/RatLab.Advanced/Rats/Shaman.cs)抄。需要分支时，按迁移阶段从 `origin/main` 开短期主题分支，合入 `main` 后收回。并之前先取最新的，第 2～4 步大家都会碰同几个文件。

1. **新建一个文件**，老鼠放 `src/RatLab.Advanced/Rats/`，厨师放 `Chefs/`。命名空间仍是 `RatLab.Advanced`，目录会自动编译，练习房也是。
   - `RoleLogic` 上写一个带 `[BuiltInRole]` 的 `static RoleInfo Info`。厨师要写 `Side = RoleSide.Chef`。
   - 登记名是枚举成员的小写，`Job.Shaman` 写 `"shaman"`。写错了就对不上旧编号，别处的 `Job.Shaman` 全部失灵。
   - `Duty`、`MinRats`、`Repeatable`、按键、情形和默认值照抄原来的。`AllowWhile` 按[上面那张表](#什么时候不能放)填。
   - 有自己的提示、目标或加速才写 `RoleView`。
2. **词表** `Text/<名>.tsv`。从 `roles`、`choice`、`intro`、`settings`、`hud` 把它的行剪过来，只给它用的才剪。
   - 键名是 `<名>`、`<名>.use`、`<名>.tip` 和每个数值的 `<名>.<键名>`。`settings.tsv` 里那句说明叫 `<名>.note`，去掉里面的数字。其余写成 `<名>.xxx`。
   - `{0}` 换成名字：技能键 `{key}`，选中的玩家 `{target}`，别的键 `{Sprint}` 这类[输入名](#作者要写什么)，数值 `{键名}`，厨师通用冷却 `{cooldown}`。
3. **抽签**。删掉 `Rules/JobDraw.cs` 里 `Unported` 或 `UnportedStyles` 的那一行，在 `tests/RatLab.Tests/Roles/PortedRoles.cs` 加一行。两边都写着，启动时会报重复。
4. **删旧分支**。搜 `Job.<名>` 或 `ChefStyle.<名>`，把地基已经接管的删掉：
   - 触发和冷却：`Jobs.TryUse`、`Jobs.Energy`、`ChefSkills.Begin`、`ChefSkills.RequiresAim`、`Cooldowns`
   - 按键和瞄准：`LocalView`，还有 `Network/Session.Roles.cs` 的 `OnPress`、`OnSend` 里它的那一支。那里会先把旧编号转给旧入口，不删 `OnUse` 就收不到按键。欺诈师、塔罗师、傀儡师、枪手和放逐者连 `RequestAimed`、`RequestTarot`、`RequestPuppet`、`RequestDuel` 里对应的一起删
   - 技能条、教学、三选一：`NativeHud`、`RoleIntro`、`ChefChoiceHud`
   - 设置：`SkillOptions` 里的滑条
   - 别的职业问到它的地方先留着，枚举成员也先留着，全部搬完再一起删。
5. **技能本体不重写**，在 `OnUse` 里调原来的函数，返回有没有放成。只改这几处：
   - 滑条搬走后，`Tuning.Current.X` 永远是默认值。原函数读到它的，改成从参数收 `Number(...)`。`Tuning` 和 `SkillRanges` 里的字段先留着，删了会改联机格式。
   - 原函数里开始冷却的代码删掉，放成后地基自己计时。要加时、减时就改 `Wait`，要提前收招调 `Stop()`。
   - 收尾写在 `OnStop` 和 `OnEnd`，断线、换职业和对局结束都会走到。
   - 已有的特效广播（`EffectKind`）照旧，不用改成 `SignalAll`。
6. **把人拉走的职业**，也就是通灵师、傀儡师、枪手、放逐者和赌徒，在 `RoleLogic` 里对每个被拉走的身体调 `Occupy`，还回去时调 `Release`。不要在里面用 `Round.Occupy`，那是给别的模组的，地基会当成别人拉走了你，当场收招。调好后从 `RatStatus.PulledAway` 删掉对应的一项，那里现在替决斗、放逐、猜碗、替身和离体兜着。不删的话，自己拉走自己也会被当成别人拉的。`Duel.Contains` 连放逐一起算，枪手和放逐者先搬完的那个把它换成另一个自己的判断。
7. **设置键**。`tests/RatLab.LobbyPair/ReleaseConfigKeys.txt` 删掉 `Rats` 或 `Chef` 和 `Skills` 下的旧行，加上 `<名>` 下的 `Enabled` 和每个数值键，按字节序排。旧设置不迁移，首次公开前可以这样。

容易错的两处：

- `ChefStyle.None` 是 5，0 是循声者。别拿 0 或 `default` 当「没有流派」。
- 被抱着时，允许 `Held` 的职业按一下先试技能，没放成才当作拉扯。所以 `OnUse` 没放成一定要返回 `false`。

**要查什么。** 先跑 `./eng/check-managed.ps1`、`python -B eng/check.py` 和 `dotnet test tests/RatLab.Tests`，合入前跑全。自己的判定能写成不碰 Unity 的函数，就在 `tests/RatLab.Tests` 加一条。搬之前和搬之后各对一遍：默认值和范围、冷却从哪一刻算、每种情形能不能放、没放成进不进冷却、提前收招剩多少冷却、技能条和教学的原文。进游戏看过的和只读过代码的分开写。

## 内部怎么接

- 内部继续把 `Job` 当编号用，登记的职业在本机从 32 起排号。联机时换成散列，收到后再换回来。一个职业搬完，它在 `Job` 或 `ChefStyle` 里的旧成员就删掉。
- 要改的是把编号当下标或写死名单的地方，AG 逐处列过，共 13 处，主要在 `Words`、`RoleIcons`、`JobDraw`、`Cooldowns`、`HostOptions`、`SkillOptions` 和 `Session.ValidRoles`。全部搬完后这些名单都不存在了。
- 每人的状态帧里还有隐身阶段、追猎层数、警觉提示这些专用字段，先不动。它们只在同版之间传，以后随时能改。
- 首次公开前可以不兼容旧设置，自带职业和外部职业用同一套节名和键名，不留旧名字的特例。每搬一个职业，配置键的对照清单跟着改一行。
- `HostOptions` 在启动时建的字典不能再假定名单已经齐了，外部插件可能更晚才登记。

## 步骤

每步单独提交，做完能单独测。平时只编译和跑单测，整包在第 5 步后打一次、最后打一次。

| 步 | 做什么 | 会不会改变玩法 | 怎么算完成 |
| ---: | --- | --- | --- |
| 0 | [首发前必须定下来的](#首发前必须定下来的)八处 | 不会 | 两台电脑进大厅，清单和房规各试一次超过旧上限的。大厅测试喂一行陌生的房规和一列陌生的标记，其余内容照常显示 |
| 1 | 情形表，合并房主和技能条的判断，99 处互相询问换成 `Away` | 会，只改上表加粗的几格 | 单测列出「职业 × 情形」全表 |
| 2 | 对局消息加种类字节，职业编号换成散列 | 不会 | 现有收发测试全过。两台电脑打完整一局，这也是现有协议第一次跨电脑跑完 |
| 3 | 公开类型和登记。契约检查补上受保护的成员，现在它只看 `public`，看不见可重写的方法 | 不会 | 改一个 `protected` 方法能让契约检查失败。每个公开成员有说明 |
| 4 | 地基接上抽签、设置、技能条、教学和统一请求，搬第一批：萨满、幽影、格斗家、欺诈师、侦察员 | 不会 | 五个职业的数值、文案和单测与搬之前一致。同机双端一局 |
| 5 | 两组同时搬。鼠组：飞鼠、魔术师、傀儡师、塔罗师、通灵师、百变鼠。厨师组：先循声者、守望者、隐行者、追猎者，再牧羊人和内鬼、枪手、放逐者、赌徒 | 不会 | 同上，每搬一个单独提交 |
| 6 | 删掉旧名单和旧请求。检查脚本加一条：地基目录里出现职业名就失败 | 不会 | 加一个职业只需要加一个文件和词表 |
| 7 | 外部示例，在仓库外编译，只引用发布的 `RatLab.API.dll`：一鼠一厨，再加一个载具基座和一辆引用它的车 | 不会 | 双机跑通：都装、只有房主装、只有客机装、运行中抛异常。车和基座的设置在同一个页签里，坐在车里的老鼠别的职业选不中 |
| 8 | 整包多人重测 | 不会 | 按[验证](verification.md)走一遍 |

第 0、1、2 步不依赖接口定稿，可以先动。第 4 步做完，新职业就能按新接口写了。契约基线等第 6 步做完再写，二十个职业都搬完，接口才算试过。

## 发布后的承诺

- `RatLab.API` 的公开成员只加不改。非改不可时，先标 `[Obsolete]` 留过一个公开版本，再删。
- [契约检查](maintenance.md#分层验证)逐条比对公开成员，改了会失败。
- 外部插件按老版本编译，能在新版 Rat Lab 上直接用。同房各人仍要装同一版。

**留给自己的余地。** 加字段和加枚举值见[字段怎么分层](#字段怎么分层)。加方法只用两种不破坏旧插件的写法：

- `RoleLogic` 和 `RoleView` 是抽象类，新方法只加有空实现的，不加必须实现的。
- 已公开的方法不加参数，加可选参数也不行，旧 DLL 会找不到方法。要加就加一个重载。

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
- 不开放原始的网络通道。`Signal` 和 `Send` 不够用时，作者可以自己用游戏的消息接口。
- 不开放「中途换别人的职业」。百变鼠和牧羊人都用得到，但换阵营会牵动胜负判定，规矩没想清楚之前先留在内部。以后加上不会弄坏旧插件。
- 不把画技能条、标记和轮廓的工具公开。先看外部作者真要什么。
- 不开放自定义技能条、提示位置和颜色。
- 整张餐厅布局和自定义任务也要能登记，另出设计稿，不写在这一页。
- 不做运行时卸载。对局中注销的职业用到本局结束。
- 不加专门的脚本语言或配置文件格式，C# 就够了。

## 要核对的

1. codex：情形表里「和现在一样」的格子有没有写错。
2. codex：`RoleView.Boost` 能不能接在 `Movement.Accelerate` 上，和自带的加成同时出现时怎么算。
3. codex：Steam 传输一次能发多大。64 KB 的房规加 32 人的清单，最坏约 132 KB。
4. codex：插件类改成 `internal` 以后，BepInEx 能不能照常加载。
5. codex：「自带的 20 个职业怎么搬」里，哪个职业用列出的成员搬不动。
