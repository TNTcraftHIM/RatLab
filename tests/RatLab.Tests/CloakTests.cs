using System;
using RatLab.Advanced;
using RatLab.API;
using Xunit;

namespace RatLab.Tests;

public class CloakTests
{
    private const double DefaultEnter = 1.5, DefaultExit = 1.5;
    private const float DefaultSlow = 65f, DefaultSpeed = 30f;

    [Theory]
    [InlineData(1, 1.4999, 1)]
    [InlineData(1, 1.5, 2)]
    [InlineData(1, 1.5001, 2)]
    [InlineData(2, 3600, 2)]
    [InlineData(3, 1.4999, 3)]
    [InlineData(3, 1.5, 0)]
    [InlineData(3, 1.5001, 0)]
    public void TheLastPacketRemainsUsableAcrossTheTransition(int phase, double age, int expected) =>
        Assert.Equal((CloakPhase)expected, CloakRules.AtTime((CloakPhase)phase, age, DefaultEnter, DefaultExit));

    [Fact]
    public void AZeroTimeStartIsValidAndTransitionsCannotBeRestarted()
    {
        var cloak = new CloakRules();
        Assert.True(cloak.Enter(0, DefaultEnter, DefaultExit));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
        Assert.False(cloak.Enter(.6, DefaultEnter, DefaultExit));
        Assert.False(cloak.Leave(.6, DefaultEnter, DefaultExit));
        Assert.Equal(0, cloak.At);
        Assert.False(cloak.Tick(1.4999, DefaultEnter, DefaultExit));
        Assert.True(cloak.Tick(1.5, DefaultEnter, DefaultExit));
        Assert.Equal(CloakPhase.Hidden, cloak.Phase);
        Assert.Equal(0, cloak.At);
        Assert.False(cloak.Tick(86400, DefaultEnter, DefaultExit));
        Assert.Equal(CloakPhase.Hidden, cloak.Phase);

        Assert.True(cloak.Leave(86401, DefaultEnter, DefaultExit));
        Assert.Equal(CloakPhase.Leaving, cloak.Phase);
        Assert.False(cloak.Leave(86402, DefaultEnter, DefaultExit));
        Assert.False(cloak.Enter(86402, DefaultEnter, DefaultExit));
        Assert.Equal(86401, cloak.At);
        Assert.False(cloak.Tick(86402.4999, DefaultEnter, DefaultExit));
        Assert.False(cloak.Bursting(86402.4999, DefaultExit));
        Assert.True(cloak.Bursting(86402.5, DefaultExit));
        Assert.True(cloak.Tick(86402.5, DefaultEnter, DefaultExit));
        Assert.Equal(CloakPhase.None, cloak.Phase);
        Assert.Equal(86401, cloak.At);
        Assert.False(cloak.Tick(86402.5, DefaultEnter, DefaultExit));
        Assert.True(cloak.Bursting(86403.4999, DefaultExit));
        Assert.False(cloak.Bursting(86403.5, DefaultExit));
        Assert.True(cloak.Tick(86403.5, DefaultEnter, DefaultExit));
        Assert.Equal(0, cloak.At);
        Assert.False(cloak.Tick(86403.5, DefaultEnter, DefaultExit));
    }

    [Fact]
    public void LateLeavingFramesReleaseRestrictionsAtTheSameTimeAsTheHost()
    {
        Assert.False(CloakRules.Active(CloakPhase.None, 0, DefaultEnter, DefaultExit));
        Assert.True(CloakRules.Active(CloakPhase.Entering, 0, DefaultEnter, DefaultExit));
        Assert.True(CloakRules.Active(CloakPhase.Entering, 5, DefaultEnter, DefaultExit));
        Assert.True(CloakRules.Active(CloakPhase.Hidden, 3600, DefaultEnter, DefaultExit));
        Assert.True(CloakRules.Active(CloakPhase.Leaving, 1.4999, DefaultEnter, DefaultExit));
        Assert.False(CloakRules.Active(CloakPhase.Leaving, DefaultExit, DefaultEnter, DefaultExit));
    }

    private static Frame ChefFrame(CloakPhase phase) => new()
    {
        Phase = Phase.Match,
        Job = Job.Chef,
        Style = ChefStyle.Cloak,
        Cloak = phase,
        CloakAt = 10
    };

    private static float Speed(CloakPhase phase, double elapsed,
        double enter = DefaultEnter, double exit = DefaultExit, float slow = DefaultSlow, float speed = DefaultSpeed) =>
        CloakRules.SpeedPercent(ChefFrame(phase), 10 + elapsed, enter, exit, slow, speed);

    [Fact]
    public void EntryPreservesNormalMovementUntilTheChefDisappears()
    {
        Assert.Equal(0f, Speed(CloakPhase.Entering, 0));
        Assert.Equal(0f, Speed(CloakPhase.Entering, 1.4999));
        Assert.Equal(30f, Speed(CloakPhase.Entering, 1.5));
        Assert.Equal(30f, Speed(CloakPhase.Hidden, 3600));
    }

    [Theory]
    [InlineData(0, 30f)]
    [InlineData(.225, -17.5f)]
    [InlineData(.45, -65f)]
    [InlineData(1.35, -65f)]
    [InlineData(1.425, -32.5f)]
    [InlineData(1.5, 0f)]
    public void RevealingSlowsAndThenRestoresNormalMovement(double elapsed, float expected) =>
        Assert.Equal(expected, Speed(CloakPhase.Leaving, elapsed), 5);

    [Theory]
    [InlineData(0, 0f)]
    [InlineData(.15, 25f)]
    [InlineData(.3, 50f)]
    [InlineData(.85, 50f)]
    [InlineData(.925, 25f)]
    [InlineData(1, 0f)]
    [InlineData(10, 0f)]
    public void LateAndCurrentFramesGiveTheSameBurstWithoutBlockingInteraction(double visible, float expected)
    {
        double elapsed = 1.5 + visible;
        Assert.False(CloakRules.Active(CloakPhase.Leaving, elapsed, DefaultEnter, DefaultExit));
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Leaving, elapsed, DefaultEnter, DefaultExit));
        Assert.Equal(expected, Speed(CloakPhase.Leaving, elapsed), 5);
        Assert.Equal(expected, Speed(CloakPhase.None, elapsed), 5);
    }

    [Fact]
    public void AZeroBodyIdCanBurstButAnEmptyOrUnrelatedFrameCannot()
    {
        var state = ChefFrame(CloakPhase.None);
        Assert.Equal(50f, CloakRules.SpeedPercent(state, 12, DefaultEnter, DefaultExit, DefaultSlow, DefaultSpeed));
        Assert.Equal(0f, CloakRules.SpeedPercent(state, 11, DefaultEnter, DefaultExit, DefaultSlow, DefaultSpeed));
        state.CloakAt = 0;
        Assert.Equal(0f, CloakRules.SpeedPercent(state, 2, DefaultEnter, DefaultExit, DefaultSlow, DefaultSpeed));
        state.CloakAt = 10;
        state.Actor = 1;
        Assert.Equal(0f, CloakRules.SpeedPercent(state, 12, DefaultEnter, DefaultExit, DefaultSlow, DefaultSpeed));
        state.CloakActor = 1;
        state.Style = ChefStyle.Shepherd;
        Assert.Equal(0f, CloakRules.SpeedPercent(state, 12, DefaultEnter, DefaultExit, DefaultSlow, DefaultSpeed));
        state.Style = ChefStyle.Cloak;
        state.Job = Job.Scout;
        Assert.Equal(0f, CloakRules.SpeedPercent(state, 12, DefaultEnter, DefaultExit, DefaultSlow, DefaultSpeed));
    }

    [Fact]
    public void TwoChimesFadeOutAndThreeFadeBackIn()
    {
        AssertChimes(CloakPhase.Entering, 2, .75, DefaultEnter, DefaultExit);
        AssertChimes(CloakPhase.Leaving, 3, .5, DefaultEnter, DefaultExit);
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.None, 10, DefaultEnter, DefaultExit));
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Entering, -.1, DefaultEnter, DefaultExit));
        Assert.Equal(.5f, CloakRules.Opacity(CloakPhase.Entering, .75, DefaultEnter, DefaultExit), 5);
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Entering, 1.5, DefaultEnter, DefaultExit), 5);
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Hidden, 600, DefaultEnter, DefaultExit));
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Leaving, -.1, DefaultEnter, DefaultExit));
        Assert.Equal(1f / 3, CloakRules.Opacity(CloakPhase.Leaving, .5, DefaultEnter, DefaultExit), 5);
        Assert.Equal(2f / 3, CloakRules.Opacity(CloakPhase.Leaving, 1, DefaultEnter, DefaultExit), 5);
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Leaving, 1.5, DefaultEnter, DefaultExit));
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Leaving, 2, DefaultEnter, DefaultExit));
    }

    private static void AssertChimes(CloakPhase phase, int count, double interval, double enter, double exit)
    {
        int played = 0;
        for (int beat = 0; beat < count; beat++)
        {
            double at = beat * interval;
            Assert.False(CloakRules.TakeBeat(phase, at - .0001, enter, exit, ref played));
            Assert.True(CloakRules.TakeBeat(phase, at, enter, exit, ref played));
            Assert.Equal(beat + 1, played);
            Assert.False(CloakRules.TakeBeat(phase, at, enter, exit, ref played));
        }
        Assert.False(CloakRules.TakeBeat(phase, count * interval, enter, exit, ref played));
        played = 0;
        Assert.True(CloakRules.TakeBeat(phase, (count - .5) * interval, enter, exit, ref played));
        Assert.Equal(count, played);
        Assert.False(CloakRules.TakeBeat(phase, interval, enter, exit, ref played));
    }

    [Theory]
    [InlineData(4, 50, 95, 100)]
    [InlineData(40, 6, 0, 0)]
    [InlineData(17, 23, 55, 20)]
    public void BothTransitionsFollowTheConfiguredNumbers(byte enterTenths, byte exitTenths, byte slow, byte speed)
    {
        double enter = enterTenths / 10d, exit = exitTenths / 10d;
        AssertChimes(CloakPhase.Entering, 2, enter / 2d, enter, exit);
        AssertChimes(CloakPhase.Leaving, 3, exit / 3d, enter, exit);
        Assert.Equal(0f, Speed(CloakPhase.Entering, enter / 2d, enter, exit, slow, speed));
        Assert.Equal((float)speed, Speed(CloakPhase.Hidden, 0, enter, exit, slow, speed));
        Assert.Equal((float)speed, Speed(CloakPhase.Leaving, 0, enter, exit, slow, speed));
        Assert.Equal((float)-slow, Speed(CloakPhase.Leaving, exit / 2d, enter, exit, slow, speed));
        Assert.Equal(50f, Speed(CloakPhase.Leaving, exit + .5, enter, exit, slow, speed));
        Assert.Equal(.5f, CloakRules.Opacity(CloakPhase.Entering, enter / 2d, enter, exit), 5);
        Assert.Equal(.5f, CloakRules.Opacity(CloakPhase.Leaving, exit / 2d, enter, exit), 5);

        var cloak = new CloakRules();
        double hidden = 1 + enter;
        double visible = hidden + exit;
        Assert.True(cloak.Enter(1, enter, exit));
        Assert.False(cloak.Leave(hidden - .0001, enter, exit));
        Assert.True(cloak.Leave(hidden, enter, exit));
        Assert.True(CloakRules.Active(cloak.Phase, visible - .0001 - cloak.At, enter, exit));
        Assert.False(cloak.Enter(visible - .0001, enter, exit));
        Assert.False(CloakRules.Active(cloak.Phase, visible - cloak.At, enter, exit));
        Assert.Equal(1f, CloakRules.Opacity(cloak.Phase, visible - cloak.At, enter, exit));
        Assert.True(cloak.Enter(visible, enter, exit));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
        Assert.False(cloak.Bursting(visible + .5, exit));
    }

    [Fact]
    public void ReplacingTheRoundDiscardsTheOldTransition()
    {
        var cloak = new CloakRules();
        Assert.True(cloak.Enter(5, DefaultEnter, DefaultExit));
        Assert.True(cloak.Tick(7, DefaultEnter, DefaultExit));
        Assert.True(cloak.Leave(8, DefaultEnter, DefaultExit));
        Assert.True(cloak.Tick(10, DefaultEnter, DefaultExit));
        cloak = default;
        Assert.False(cloak.Tick(10, DefaultEnter, DefaultExit));
        Assert.True(cloak.Enter(10, DefaultEnter, DefaultExit));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
        Assert.Equal(10, cloak.At);
    }
}

[Collection("Roles")]
public class CloakLifecycleTests
{
    private const double DefaultExit = 1.5;
    private static readonly TextTable Words = new(typeof(CloakLifecycleTests), "cloak");

    private static RoleTable CloakLifecycle(int cooldown = 8, int enterTenths = 15, int exitTenths = 15,
        Action<CloakRules> onState = null)
    {
        var cd = new RoleNumber("cooldown", initial: cooldown, min: 0, max: 90);
        var enter = new RoleNumber("enter", initial: enterTenths, min: 4, max: 40, scale: 10);
        var exit = new RoleNumber("exit", initial: exitTenths, min: 6, max: 50, scale: 10);
        var slow = new RoleNumber("slow", initial: 65, min: 0, max: 95);
        var speed = new RoleNumber("speed", initial: 30, min: 0, max: 100);

        var rules = new CloakRules();
        RoleTable table = null;
        var info = new RoleInfo("cloak", Words)
        {
            Side = RoleSide.Chef,
            Cooldown = cd,
            OwnCooldown = true,
            Numbers = new[] { enter, exit, slow, speed },
            Logic = () => new TableLogic(table.Log)
            {
                Use = self =>
                {
                    if (self.Wait > 0f || !rules.Enter(table.Now, self.Number(enter), self.Number(exit)))
                        return false;
                    self.Left = float.PositiveInfinity;
                    onState?.Invoke(rules);
                    return true;
                },
                Again = self =>
                {
                    double en = self.Number(enter), ex = self.Number(exit);
                    if (rules.Phase == CloakPhase.Leaving && !CloakRules.Active(rules.Phase, table.Now - rules.At, en, ex))
                        self.Stop();
                    else if (rules.Leave(table.Now, en, ex))
                        self.Left = (float)ex;
                    onState?.Invoke(rules);
                },
                Tick = self =>
                {
                    double en = self.Number(enter), ex = self.Number(exit);
                    if (self.Active && !CloakRules.Active(rules.Phase, table.Now - rules.At, en, ex))
                    {
                        self.Stop();
                        return;
                    }
                    rules.Tick(table.Now, en, ex);
                    onState?.Invoke(rules);
                },
                Stopped = self =>
                {
                    double en = self.Number(enter), ex = self.Number(exit);
                    if (rules.Phase == CloakPhase.Leaving && !CloakRules.Active(rules.Phase, table.Now - rules.At, en, ex))
                    {
                        double over = Math.Max(0d, table.Now - rules.At - ex);
                        self.Wait = Math.Max(0f, self.Cooldown - (float)over);
                        rules.Tick(table.Now, en, ex);
                    }
                    else
                    {
                        rules = default;
                        self.Wait = self.Cooldown;
                    }
                    onState?.Invoke(rules);
                },
                Ending = _ =>
                {
                    rules = default;
                    onState?.Invoke(rules);
                }
            }
        };
        table = new RoleTable(info);
        table.Begin();
        return table;
    }

    [Fact]
    public void StealthLifecycleKeepsBarActiveUntilRevealCompletesThenStartsCooldown()
    {
        CloakRules seen = default;
        using var table = CloakLifecycle(cooldown: 8, onState: s => seen = s);

        // OnUse -> Left = +Infinity, Wait = 0, Entering
        Assert.True(table.Press());
        Assert.True(table.Clock.Active);
        Assert.True(float.IsPositiveInfinity(table.Clock.Left));
        Assert.Equal(0f, table.Clock.Wait);
        Assert.Equal(CloakPhase.Entering, seen.Phase);

        // Pressing again mid-entry does not reveal or end stealth
        table.Tick(.75);
        table.Press();
        Assert.True(table.Clock.Active);
        Assert.True(float.IsPositiveInfinity(table.Clock.Left));
        Assert.Equal(CloakPhase.Entering, seen.Phase);

        // Reaches Hidden and stays indefinitely with Left = +Infinity and Wait = 0
        table.Tick(.75);
        Assert.Equal(CloakPhase.Hidden, seen.Phase);
        table.Tick(60);
        Assert.True(table.Clock.Active);
        Assert.True(float.IsPositiveInfinity(table.Clock.Left));
        Assert.Equal(0f, table.Clock.Wait);

        // OnAgain while Hidden -> Leaving with Left = fade-out (1.5s), still Wait = 0
        table.Press();
        Assert.True(table.Clock.Active);
        Assert.Equal(1.5f, table.Clock.Left, 5);
        Assert.Equal(0f, table.Clock.Wait);
        Assert.Equal(CloakPhase.Leaving, seen.Phase);

        // Mid-exit press is ignored
        table.Tick(.5);
        table.Press();
        Assert.True(table.Clock.Active);
        Assert.Equal(1f, table.Clock.Left, 5);
        Assert.Equal(CloakPhase.Leaving, seen.Phase);

        // Fade-out completes -> OnStop starts 8s cooldown while 1s burst stays active
        Assert.True(table.Tick(1.0));
        Assert.False(table.Clock.Active);
        Assert.Equal(0f, table.Clock.Left);
        Assert.Equal(8f, table.Clock.Wait, 5);
        Assert.Equal(CloakPhase.None, seen.Phase);
        Assert.True(seen.Bursting(table.Now, DefaultExit));

        // Cannot re-enter before cooldown finishes (OwnCooldown checks Wait > 0)
        table.Tick(7.99);
        Assert.False(table.Press());
        Assert.False(table.Clock.Active);
        Assert.Equal(CloakPhase.None, seen.Phase);

        // Exact cooldown completion allows re-entry
        table.Tick(.01);
        Assert.Equal(0f, table.Clock.Wait);
        Assert.True(table.Press());
        Assert.True(table.Clock.Active);
        Assert.True(float.IsPositiveInfinity(table.Clock.Left));
        Assert.Equal(CloakPhase.Entering, seen.Phase);
    }

    [Fact]
    public void EarlyBreakStartsCooldownAndClearsActiveState()
    {
        CloakRules seen = default;
        using var table = CloakLifecycle(cooldown: 8, onState: s => seen = s);

        Assert.True(table.Press());
        table.Tick(2.0);
        Assert.Equal(CloakPhase.Hidden, seen.Phase);
        Assert.True(table.Clock.Active);

        // External interruption (stun / occupied) stops active stealth and starts cooldown
        Assert.True(table.Tick(.1, taken: true));
        Assert.False(table.Clock.Active);
        Assert.Equal(0f, table.Clock.Left);
        Assert.Equal(8f, table.Clock.Wait, 5);
        Assert.Equal(CloakPhase.None, seen.Phase);
        Assert.Equal(0d, seen.At);
        Assert.False(table.Press());
    }

    [Fact]
    public void DelayedTickAfterRevealDoesNotExtendCooldown()
    {
        CloakRules seen = default;
        using var table = CloakLifecycle(cooldown: 8, onState: s => seen = s);

        Assert.True(table.Press());
        table.Now = 1.5;
        table.Press(); // Leaving at t=1.5, visible deadline at t=3.0
        Assert.Equal(CloakPhase.Leaving, seen.Phase);

        // Delayed tick at t=6.0 (3s past deadline): only 5s of 8s cooldown remain
        Assert.True(table.Tick(4.5));
        Assert.False(table.Clock.Active);
        Assert.Equal(5f, table.Clock.Wait, 5);
        Assert.Equal(CloakPhase.None, seen.Phase);
        Assert.Equal(0d, seen.At);
        Assert.False(seen.Bursting(table.Now, DefaultExit));

        table.Now = 10.9999;
        Assert.False(table.Press());
        table.Now = 11.0;
        Assert.True(table.Press());
        Assert.Equal(CloakPhase.Entering, seen.Phase);
    }

    [Fact]
    public void PressAtExactExitDeadlineBeforeTickCannotBypassCooldown()
    {
        CloakRules seen = default;
        using var table = CloakLifecycle(cooldown: 8, onState: s => seen = s);

        Assert.True(table.Press());
        table.Now = 1.5;
        table.Press(); // Leaving at t=1.5, visible deadline at t=3.0
        Assert.Equal(CloakPhase.Leaving, seen.Phase);

        // Press arrives right at t=3.0 before Tick
        table.Now = 3.0;
        table.Press();
        Assert.False(table.Clock.Active);
        Assert.Equal(8f, table.Clock.Wait, 5);
        Assert.Equal(CloakPhase.None, seen.Phase);
    }

    [Fact]
    public void ZeroSecondCooldownAllowsImmediateReentryAfterReveal()
    {
        CloakRules seen = default;
        using var table = CloakLifecycle(cooldown: 0, enterTenths: 4, exitTenths: 50, onState: s => seen = s);

        Assert.True(table.Press());
        table.Tick(.4);
        Assert.Equal(CloakPhase.Hidden, seen.Phase);
        table.Press();
        Assert.Equal(CloakPhase.Leaving, seen.Phase);
        Assert.Equal(5f, table.Clock.Left, 5);

        Assert.True(table.Tick(5.0));
        Assert.False(table.Clock.Active);
        Assert.Equal(0f, table.Clock.Wait);
        Assert.True(seen.Bursting(table.Now, 5.0));

        // Can re-enter immediately during the 1s post-exit burst
        table.Tick(.5);
        Assert.True(table.Press());
        Assert.True(table.Clock.Active);
        Assert.True(float.IsPositiveInfinity(table.Clock.Left));
        Assert.Equal(CloakPhase.Entering, seen.Phase);
    }
}
