using System;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using Xunit;

namespace RatLab.Tests;

[Collection("Roles")]
public class HuntRulesTests
{
    // 和 Hunter 登记的默认值一致：追猎 20 秒，循迹 +25%，每只笼鼠 +15%。
    private const float Seconds = 20f;
    private const int BaseSpeed = 25, PerRat = 15;

    [Fact]
    public void HuntDefaultsAndLimitsAreIndependent()
    {
        Assert.Equal(15, HuntRules.InjuryPressure);
        Assert.Equal(31, HuntRules.MaxRats);
        Assert.Equal(3, HuntRules.MaxTier);
    }

    [Theory]
    [InlineData(0, 25, 0, 4f, .8f)]
    [InlineData(1, 40, 15, 7f, .77f)]
    [InlineData(2, 40, 30, 7.5f, .74f)]
    [InlineData(3, 40, 45, 8f, .71f)]
    [InlineData(4, 40, 45, 8f, .71f)]
    [InlineData(31, 40, 45, 8f, .71f)]
    public void BonusesCapAtThreeWithoutChangingThePrisonerCount(int caged, int speed, int pressure, float seconds, float left)
    {
        Assert.Equal(speed, HuntRules.Speed(caged, BaseSpeed));
        Assert.Equal(pressure, HuntRules.Pressure(caged, PerRat));
        Assert.Equal(seconds, HuntRules.TrackSeconds(caged));
        Assert.True(seconds <= TrailRules.History);
        Assert.Equal(caged >= 3, HuntRules.Silent(caged));
        Assert.Equal(left, HuntRules.Spend(.8f, .2f, caged, PerRat), 5);
        Assert.Equal(left - .03f, HuntRules.Spend(.8f, .2f, caged, PerRat, injured: true), 5);
    }

    [Theory]
    [InlineData(0, 30, 30)]
    [InlineData(1, 30, 30)]
    [InlineData(2, 30, 24)]
    [InlineData(3, 26, 24)]
    [InlineData(31, 22, 22)]
    [InlineData(2, 24, 24)]
    [InlineData(2, 40, 30)]
    public void CooldownReductionNeverExtendsAnAlreadyShortCooldown(int tier, float duration, float expected)
    {
        Assert.Equal(expected, duration - HuntRules.CooldownReduction(duration, tier, Seconds));
    }

    [Fact]
    public void ShortHuntsAndCustomPressureLeaveInjuryIndependent()
    {
        Assert.Equal(7.5f, HuntRules.CooldownReduction(30, 2, duration: 10));
        Assert.Equal(20, HuntRules.Speed(1, baseSpeed: 5));
        Assert.Equal(20, HuntRules.Speed(31, baseSpeed: 5));
        Assert.Equal(.8f, HuntRules.Spend(.8f, .2f, 3, perRat: 0));
        Assert.Equal(.77f, HuntRules.Spend(.8f, .2f, 3, perRat: 0, injured: true), 5);
    }

    [Fact]
    public void ExtraSpendNeverAppliesToRecoveryOrCreatesDebt()
    {
        Assert.Equal(.6f, HuntRules.Spend(.6f, 0, 31, PerRat));
        Assert.Equal(.6f, HuntRules.Spend(.6f, -.2f, 31, PerRat));
        Assert.Equal(0f, HuntRules.Spend(.01f, .2f, 31, PerRat));
        Assert.Equal(.6f, HuntRules.Spend(.6f, 0, 3, PerRat, injured: true));
        Assert.Equal(.6f, HuntRules.Spend(.6f, -.2f, 3, PerRat, injured: true));
        Assert.Equal(0f, HuntRules.Spend(.01f, .2f, 0, PerRat, injured: true));
    }

    private sealed class SimulatedHunter : RoleLogic
    {
        internal int Tier { get; set; }
        internal RoleNumber Time { get; init; }

        protected override bool OnUse(in RoleUse use)
        {
            float reduction = HuntRules.CooldownReduction(Cooldown, Tier, Number(Time));
            if (reduction > 0f)
                Wait = Cooldown - reduction;
            return true;
        }
    }

    [Fact]
    public void HunterRoleOptionsMatchDesignDefaultsAndRegisterWithHunterTable()
    {
        var time = new RoleNumber("time", initial: 20, min: 2, max: 20);
        var speed = new RoleNumber("speed", initial: 25, min: 5, max: 60);
        var pressure = new RoleNumber("pressure", initial: 15, min: 0, max: 20);
        var interval = new RoleNumber("interval", initial: 30, min: 10, max: 50, scale: 10);
        var marker = new RoleNumber("marker", initial: 15, min: 5, max: 30, scale: 10);
        var words = new TextTable(typeof(HuntRulesTests), "hunter");
        var info = new RoleInfo("hunter", words)
        {
            Side = RoleSide.Chef,
            Duration = time,
            Numbers = new[] { speed, pressure, interval, marker },
            Logic = () => new SimulatedHunter { Time = time }
        };

        using var table = new RoleTable(info, chefCooldown: 30);
        var role = table.Sheet.Role;
        Assert.Equal(RoleSide.Chef, role.Side);
        Assert.True(role.SharesCooldown);
        Assert.Equal(new[] { "time", "speed", "pressure", "interval", "marker" }, role.Numbers.Select(n => n.Key));
        Assert.Equal(20f, table.Sheet.Of(time));
        Assert.Equal(25f, table.Sheet.Of(speed));
        Assert.Equal(15f, table.Sheet.Of(pressure));
        Assert.Equal(3f, table.Sheet.Of(interval));
        Assert.Equal(1.5f, table.Sheet.Of(marker));
        Assert.Equal(30f, table.Sheet.Cooldown);
        Assert.Contains("20", table.Sheet.Fill(words["hunter.use"], input => input));
        Assert.Contains("20", table.Sheet.Fill(words["hunter.ready"], input => input));
        Assert.Contains("3", table.Sheet.Fill(words["hunter.tip"], input => input));
    }

    [Theory]
    [InlineData(7, 0, 20, 30f)]
    [InlineData(7, 1, 20, 30f)]
    [InlineData(7, 2, 20, 24f)]
    [InlineData(8, 4, 20, 24f)]
    [InlineData(10, 2, 20, 24f)]
    [InlineData(12, 2, 20, 23f)]
    [InlineData(13, 3, 20, 22f)]
    [InlineData(7, 2, 10, 22.5f)]
    public void HunterRoleClockReducesWaitForTwoOrMoreCagedRatsWithoutChangingBaseCooldown(
        int rats, int tier, int duration, float expectedWait)
    {
        var time = new RoleNumber("time", initial: 20, min: 2, max: 20);
        var speed = new RoleNumber("speed", initial: 25, min: 5, max: 60);
        var pressure = new RoleNumber("pressure", initial: 15, min: 0, max: 20);
        var interval = new RoleNumber("interval", initial: 30, min: 10, max: 50, scale: 10);
        var marker = new RoleNumber("marker", initial: 15, min: 5, max: 30, scale: 10);
        SimulatedHunter logic = null;
        var info = new RoleInfo("hunter", new TextTable(typeof(HuntRulesTests), "hunter"))
        {
            Side = RoleSide.Chef,
            Duration = time,
            Numbers = new[] { speed, pressure, interval, marker },
            Logic = () => logic = new SimulatedHunter { Time = time, Tier = tier }
        };
        int baseCooldown = (int)new ChefCooldown(rats).Duration;
        using var table = new RoleTable(info, chefCooldown: baseCooldown);
        var role = table.Sheet.Role;
        role.Settings[0].Value = duration;
        var customSheet = RoleSheet.FromSettings(role, baseCooldown);
        var clock = new RoleClock(customSheet, () => table.Now);
        var run = new RoleRun(RoleTable.Owner, customSheet, clock, table.Life, table, () => table.Current);
        run.Start();

        Assert.True(run.Press(default, table.Now, Situation.None));
        Assert.True(clock.Active);
        Assert.Equal(duration, clock.Left);
        Assert.Equal(baseCooldown, clock.Cooldown);
        Assert.Equal(expectedWait, clock.Wait);

        // 下一次发动时若已无 2 只笼鼠，恢复完整基础冷却。
        table.Now += Math.Max(duration, expectedWait);
        run.Tick(Situation.None, taken: false);
        Assert.False(clock.Active);
        logic.Tier = 0;
        Assert.True(run.Press(default, table.Now, Situation.None));
        Assert.Equal(baseCooldown, clock.Wait);
        run.End();
    }
}
