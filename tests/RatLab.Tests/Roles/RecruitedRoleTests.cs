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
    // 与 ShepherdRole.ReportCd 登记的报点基准一致。
    internal static readonly RoleNumber ReportCd = new("report-cd", initial: 45, min: 5, max: 120);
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
            Numbers = new[] { swap, boost, ReportCd },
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
    public void RecruitedRoleHasNoEnabledConfigAndKeepsTheSharedCooldownInItsSheet()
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
    public void MoleWaitFollowsTheReportClockAcrossDeathTransferAndRevival()
    {
        var report = new ChefCooldown(rats: 8, baseSeconds: ReportCd.Initial);
        Assert.Equal(43f, report.Duration);
        double now = 50.0;

        RoleTable SeatMole(out TableLogic logic)
        {
            TableLogic created = null;
            var info = MakeMole(() => created = new TableLogic(new List<string>())
            {
                Start = self => self.Wait = report.Remaining(now),
                Use = _ => false
            });
            // 8 鼠的通用冷却仍随职业表同步，报点另用牧羊人的计时。
            var table = new RoleTable(info, chefCooldown: 29) { Now = now };
            table.Begin();
            logic = created;
            return table;
        }

        using var first = SeatMole(out var firstMole);
        Assert.Equal(29f, first.Clock.Cooldown);
        Assert.Equal(0f, report.Remaining(now));
        Assert.Equal(0f, first.Clock.Wait);

        report.Spend(now);
        firstMole.Wait = report.Remaining(now);
        Assert.Equal(43f, first.Clock.Wait);
        first.Tick(15);
        Assert.Equal(28f, first.Clock.Wait);

        // 原内鬼死亡，换人时新内鬼 OnStart 接着倒数。
        first.Tick(1, taken: true, dead: true);
        Assert.Equal(27f, first.Clock.Wait);
        first.Run.End();
        now = first.Now + 3.0;
        using var second = SeatMole(out var secondMole);
        Assert.Equal(24f, second.Clock.Wait);
        Assert.Equal(29f, second.Clock.Cooldown);

        // 冷却走完再报点。死亡后本人复活也要等原来那一轮结束。
        second.Tick(23.75);
        Assert.Equal(0.25f, second.Clock.Wait);
        Assert.False(report.Ready(second.Now, true));
        second.Tick(0.25);
        now = second.Now;
        Assert.True(report.Ready(now, true));
        report.Spend(now);
        secondMole.Wait = report.Remaining(now);
        Assert.Equal(43f, second.Clock.Wait);
        second.Tick(1, taken: true, dead: true);
        Assert.Equal(42f, second.Clock.Wait);
        second.Tick(1);
        Assert.Equal(41f, second.Clock.Wait);
        Assert.Equal(report.Remaining(second.Now), second.Clock.Wait);
        second.Tick(41);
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
        Assert.Equal(3, shepherdRole.Settings.Length);
        shepherdRole.Settings[1].Value = 0; // 0% 追击加速不能悄悄回退到 25%。
        var sheet = RoleSheet.FromSettings(shepherdRole, chefCooldown: 30);
        Assert.Equal(3f, sheet.Of(swap));
        Assert.Equal(0f, sheet.Of(boost));
        Assert.Equal(45f, sheet.Of(ReportCd));
        Assert.Equal(5, RoleSheet.Normalize(ReportCd, 4));
        Assert.Equal(120, RoleSheet.Normalize(ReportCd, 121));
        Assert.Equal(new[] { 30, 0, 45, 30 }, sheet.Pack().Values);
        shepherdRole.Settings[2].Value = 60;
        var next = RoleSheet.FromSettings(shepherdRole, chefCooldown: 29);
        Assert.Equal(new[] { 30, 0, 60, 29 }, next.Pack().Values);
        Assert.Equal(45f, sheet.Of(ReportCd));
        Assert.Equal(57f, new ChefCooldown(8, (int)next.Of(ReportCd)).Duration);
        Assert.False(ShepherdWords.Contains("shepherd.food"));
        Assert.False(ShepherdWords.Contains("shepherd.jump"));
        Assert.False(ShepherdWords.Contains("shepherd.nearest"));
        Assert.False(MoleWords.Contains("mole.mark"));

        foreach (string language in new[] { "Chinese (Simplified)", "English" })
        {
            SokLoc.instance = new SokLoc { CurrentLanguage = language };
            foreach (string key in new[] { "shepherd.use", "shepherd.tip", "shepherd.release",
                "shepherd.ready", "shepherd.window" })
            {
                string filled = sheet.Fill(ShepherdWords[key], input => "[" + input + "]");
                Assert.DoesNotContain("{", filled);
                Assert.DoesNotContain("}", filled);
            }
            Assert.Equal(language == "Chinese (Simplified)" ? "报了 2 只" : "Pinged 2", MoleWords.Format("mole.reported", 2));
        }
    }
}
