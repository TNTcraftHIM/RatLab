using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using Xunit;

namespace RatLab.Tests;

[Collection("Roles")]
public sealed class RecruitedRoleTests : IDisposable
{
    private static readonly TextTable ShepherdWords = new(typeof(RecruitedRoleTests), "shepherd");
    private static readonly TextTable MoleWords = new(typeof(RecruitedRoleTests), "mole");
    private readonly List<IDisposable> _registered = new();

    private static RoleInfo MakeShepherd(Func<RoleLogic> logic, out RoleNumber swap, out RoleNumber boost)
    {
        swap = new("swap", initial: 30, min: 10, max: 100, scale: 10);
        boost = new("boost", initial: 25, min: 0, max: 80);
        return new("shepherd", ShepherdWords)
        {
            Side = RoleSide.Chef,
            MinRats = 3,
            OwnCooldown = true,
            Numbers = new[] { swap, boost },
            AllowWhile = Situation.Carrying,
            Logic = logic
        };
    }

    private static RoleInfo MakeMole(Func<RoleLogic> logic) => new("mole", MoleWords)
    {
        Side = RoleSide.Rats,
        Recruited = true,
        OwnCooldown = true,
        AllowWhile = Situation.Busy,
        BlockWhile = Situation.Tunnel | Situation.Covered,
        Logic = logic
    };

    public void Dispose()
    {
        _registered.ForEach(item => item.Dispose());
        SokLoc.instance = null;
    }

    [Fact]
    public void RecruitedRoleHasNoEnabledConfigAndSharesChefCooldown()
    {
        var plugin = RoleRegistrationTests.Plugin("example.mole");
        var info = MakeMole(() => new RoleRegistrationTests.Logic());
        _registered.Add(Roles.Register(plugin, info));
        var role = Roles.All[^1];

        Assert.True(role.Recruited);
        Assert.Null(role.Enabled);
        Assert.Empty(plugin.Config.Items);
        Assert.True(role.SharesCooldown);

        var sheet = RoleSheet.FromSettings(role, chefCooldown: 29);
        Assert.Equal(29f, sheet.Cooldown);
        Assert.Equal(new[] { 29 }, sheet.Pack().Values);
    }

    [Fact]
    public void RecruitedMoleIsExcludedFromJobDrawAndWildcardWhileShepherdRequiresThreeRats()
    {
        Assert.DoesNotContain(Job.Mole, JobDraw.Roles);
        Assert.False(JobDraw.EnabledByDefault(Job.Mole));
        Assert.Contains(ChefStyle.Shepherd, JobDraw.Styles);
        Assert.True(JobDraw.EnabledByDefault(ChefStyle.Shepherd));

        // 1~2 只鼠时牧羊人不入池，3 只鼠起入池。
        Assert.DoesNotContain(ChefStyle.Shepherd, JobDraw.ChefPool(1, null));
        Assert.DoesNotContain(ChefStyle.Shepherd, JobDraw.ChefPool(2, null));
        Assert.Contains(ChefStyle.Shepherd, JobDraw.ChefPool(3, null));

        // 无论开局抽签还是百变轮换，都不抽到内鬼。
        ulong[] ids = Enumerable.Range(1, 12).Select(i => (ulong)i).ToArray();
        Assert.DoesNotContain(Job.Mole, JobDraw.Rats(ids, _ => 0, fill: true).Values);
        var deck = new RotationDeck(Array.Empty<Job>(), _ => true, _ => 0);
        for (int i = 0; i < 40; i++)
            Assert.NotEqual(Job.Mole, deck.Next());

        // JobDraw.Register 保留 Add 语义，重复登记牧羊人立即报错。
        Assert.Throws<ArgumentException>(() =>
            JobDraw.Register(Array.Empty<RoleCard>(), new[] { (ChefStyle.Shepherd, 3), (ChefStyle.Shepherd, 3) }));
        PortedRoles.Register();
    }

    [Fact]
    public void ShepherdOwnCooldownRecruitNeverTriggersSharedCooldownAndJumpUntilHasZeroDrift()
    {
        TableLogic logic = null;
        bool jumpLands = false;
        var info = MakeShepherd(() => logic = new TableLogic(new List<string>())
        {
            Use = _ => true,
            Again = self =>
            {
                if (jumpLands)
                    self.Stop();
            }
        }, out _, out _);

        using var table = new RoleTable(info, chefCooldown: 30);
        table.Now = 100.1;
        table.Begin();

        // 策反不进冷却，不阻挡随后的报点传送窗口。
        Assert.True(table.Press(Situation.Carrying));
        Assert.Equal(0f, table.Clock.Wait);
        Assert.False(table.Clock.Active);
        Assert.Equal(0d, table.Clock.Until);

        // 内鬼报点开启 3 秒传送窗口；后续非二进制整分数帧里 Clock.Until 保持比特级不变，不漂移。
        double expectedUntil = table.Now + 3f;
        logic.Left = 3f;
        Assert.True(table.Clock.Active);
        Assert.Equal(expectedUntil, table.Clock.Until);
        foreach (double dt in new[] { 0.2, 0.7, 1.3 })
        {
            table.Tick(dt);
            Assert.True(table.Clock.Active);
            Assert.Equal(expectedUntil, table.Clock.Until);
        }

        // 落点被挡时 OnAgain 保留窗口，可继续重试。
        Assert.True(table.Press());
        Assert.True(table.Clock.Active);
        Assert.Equal(expectedUntil, table.Clock.Until);

        // 落点成功时收招，不触发厨师冷却。
        jumpLands = true;
        Assert.True(table.Press());
        Assert.False(table.Clock.Active);
        Assert.Equal(0d, table.Clock.Until);
        Assert.Equal(0f, table.Clock.Wait);
    }

    [Fact]
    public void MoleOwnCooldownSyncsWithSharedReportClockAcrossStartReportEatTransferAndDeath()
    {
        var report = new ChefCooldown(rats: 8);
        Assert.Equal(29f, report.Duration);
        double now = 50.0;

        RoleTable SeatMole(out TableLogic logic)
        {
            TableLogic created = null;
            var info = MakeMole(() => created = new TableLogic(new List<string>())
            {
                Start = self => self.Wait = report.Remaining(now),
                Use = _ => false
            });
            var table = new RoleTable(info, chefCooldown: (int)report.Duration) { Now = now };
            table.Begin();
            logic = created;
            return table;
        }

        using var first = SeatMole(out var firstMole);
        Assert.Equal(29f, first.Clock.Cooldown);
        Assert.Equal(0f, first.Clock.Wait);

        // 报空不消耗报点冷却，仍可立刻再报。
        Assert.Equal(0f, report.Remaining(now));
        Assert.Equal(0f, first.Clock.Wait);

        // 报点后同步 Wait；1 秒后剩 28 秒，吃完 50% 饱食度食物减半至 14 秒。
        report.Spend(now);
        firstMole.Wait = report.Remaining(now);
        Assert.Equal(29f, first.Clock.Wait);

        now += 1.0;
        first.Now = now;
        Assert.True(report.ReduceByFraction(now, 0.5f));
        firstMole.Wait = report.Remaining(now);
        Assert.Equal(14f, first.Clock.Wait);

        // 活换内鬼后，新内鬼 OnStart 直接继承剩余报点冷却。
        now += 4.0;
        using var second = SeatMole(out var secondMole);
        Assert.Equal(10f, second.Clock.Wait);
        Assert.Equal(29f, second.Clock.Cooldown);

        // 吃满一份 100% 饱食度食物直接把剩余冷却清零，不会变负。
        Assert.True(report.ReduceByFraction(now, 1f));
        secondMole.Wait = report.Remaining(now);
        Assert.Equal(0f, second.Clock.Wait);

        // 再次报点后确认死亡，冷却立即清零。
        report.Spend(now);
        secondMole.Wait = report.Remaining(now);
        Assert.Equal(29f, second.Clock.Wait);
        Assert.True(report.Reduce(now, float.MaxValue));
        secondMole.Wait = report.Remaining(now);
        Assert.Equal(0f, second.Clock.Wait);
    }

    [Fact]
    public void ShepherdAndMoleTablesValidateAndKeepZeroBoostWithoutFallback()
    {
        var shepherdInfo = MakeShepherd(() => new RoleRegistrationTests.Logic(), out var swap, out var boost);
        var moleInfo = MakeMole(() => new RoleRegistrationTests.Logic());

        Assert.Empty(RoleCheck.Problems("ratlab.advanced", shepherdInfo));
        Assert.Empty(RoleCheck.Problems("ratlab.advanced", moleInfo));

        var plugin = RoleRegistrationTests.Plugin("example.shepherd-check");
        _registered.Add(Roles.Register(plugin, shepherdInfo));
        var shepherdRole = Roles.All[^1];
        Assert.Equal(2, shepherdRole.Settings.Length);
        shepherdRole.Settings[1].Value = 0; // 0% 追击加速不能悄悄回退到 25%。
        var sheet = RoleSheet.FromSettings(shepherdRole, chefCooldown: 30);
        Assert.Equal(3f, sheet.Of(swap));
        Assert.Equal(0f, sheet.Of(boost));
        Assert.False(ShepherdWords.Contains("shepherd.food"));
        Assert.False(ShepherdWords.Contains("shepherd.jump"));
        Assert.False(ShepherdWords.Contains("shepherd.nearest"));
        Assert.False(MoleWords.Contains("mole.mark"));

        foreach (string language in new[] { "Chinese (Simplified)", "English" })
        {
            SokLoc.instance = new SokLoc { CurrentLanguage = language };
            foreach (string key in new[] { "shepherd.use", "shepherd.tip", "shepherd.replace", "shepherd.release",
                "shepherd.ready", "shepherd.pace", "shepherd.window" })
            {
                string filled = sheet.Fill(ShepherdWords[key], input => "[" + input + "]");
                Assert.DoesNotContain("{", filled);
                Assert.DoesNotContain("}", filled);
            }
            Assert.Equal(language == "Chinese (Simplified)" ? "报了 2 只" : "Pinged 2", MoleWords.Format("mole.reported", 2));
            Assert.Equal(language == "Chinese (Simplified)"
                ? "吃东西能更快再报，补得越多减得越多"
                : "Eat to ping sooner. Bigger meals cut more.", MoleWords["mole.meal"]);
        }
    }
}
