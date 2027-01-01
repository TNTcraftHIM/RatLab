using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;
using Xunit;

namespace RatLab.Tests;

// 测试名里的编号对应 docs/role-api.md「先后顺序」的八条。
[Collection("Roles")]
public sealed class RoleOrderTests : IDisposable
{
    private static readonly RoleNumber Cooldown = new("cooldown", initial: 45, min: 15, max: 120, step: 5);
    private static readonly RoleNumber Duration = new("duration", initial: 60, min: 10, max: 100, scale: 10);
    private static readonly RoleNumber Block = new("block", initial: 2, min: 1, max: 5);
    private readonly List<RoleTable> _tables = new();
    private readonly List<TableLogic> _logics = new();
    private readonly List<TableView> _views = new();
    private RoleTable _table;
    private TableLogic Logic => _logics[^1];

    public void Dispose() => _tables.ForEach(table => table.Dispose());

    // 6 秒的持续技，45 秒冷却。change 改登记表，setup 在 OnStart 之前改这一份规则。
    private RoleTable Seat(Action<RoleInfo> change = null, Action<TableLogic> setup = null, Action<TableView> view = null,
        int chefCooldown = 0)
    {
        RoleTable table = null;
        var info = new RoleInfo("pepper", RoleRegistrationTests.Words)
        {
            Cooldown = Cooldown,
            Duration = Duration,
            Numbers = new[] { Block },
            Logic = () =>
            {
                var logic = new TableLogic(table.Log);
                setup?.Invoke(logic);
                _logics.Add(logic);
                return logic;
            },
            View = () =>
            {
                var made = new TableView(table.Log);
                view?.Invoke(made);
                _views.Add(made);
                return made;
            },
            Received = signal => table.Log.Add($"heard {signal.Code} from {signal.OwnerId}")
        };
        change?.Invoke(info);
        table = _table = new RoleTable(info, chefCooldown);
        _tables.Add(table);
        return table;
    }

    [Fact]
    public void Rule1StateAndNumbersArriveBeforeOnStartSoItsSignalsAreHeard()
    {
        var table = Seat(setup: logic => logic.Start = self =>
        {
            self.SignalAll(3);
            self.Say("pepper.use");
        });
        table.Begin();
        Assert.Equal("view start | start | heard 3 from 7 | view 3 | heard 3 from 7 | " +
            "7 say Press G to stop the nearest chef from grabbing for 2s.", table.Story());
        Assert.Empty(table.Errors);
    }

    [Fact]
    public void Rule2TheViewWaitsForBothTheFirstStateAndTheNumbersInEitherOrder()
    {
        var table = Seat(view: view => view.Start = self => view.Log.Add($"block {self.Number(Block)}"));
        var numbers = new[] { new RoleValues(table.Sheet.Role.Key, new[] { 45, 60, 4 }) };
        Role Find(ulong key) => key == table.Sheet.Role.Key ? table.Sheet.Role : null;

        table.Frame();
        Assert.Null(table.Mine.Sheet);
        table.Mine.Numbers(numbers, Find);
        Assert.Equal("view start | block 4", table.Story());

        table.Log.Clear();
        table.Stages[RoleTable.Watcher].Numbers(numbers, Find);
        Assert.Empty(table.Log);
        table.Stages[RoleTable.Watcher].Observe(table.Sheet.Role, 0, 0);
        Assert.Equal("view start | block 4", table.Story());
        // 后面的状态帧不重建画面。
        table.Frame();
        Assert.Equal(2, _views.Count);
    }

    [Fact]
    public void Rule3OnTickRunsEveryFrameWhetherOrNotTheSkillIsActive()
    {
        var table = Seat();
        table.Begin();
        table.Log.Clear();
        table.Tick(.1);
        table.Press();
        table.Tick(.1);
        table.Run.End();
        table.Tick(.1);
        Assert.Equal(new[] { "tick", "use", "tick", "stop 5.9", "end" }, table.Log);

        var passive = Seat(info =>
        {
            info.Passive = true;
            info.Cooldown = info.Duration = null;
        });
        passive.Begin();
        passive.Tick(.1);
        Assert.False(passive.Press());
        passive.Run.End();
        Assert.Equal(new[] { "view start", "start", "tick", "end" }, passive.Log);
        Assert.False(Logic.Active);
    }

    [Fact]
    public void IdleRoleTicksDoNotAllocateOnTheHostOrTheViewer()
    {
        var table = Seat();
        table.Begin();
        var run = table.Run;
        var view = table.Mine;
        // 先跑过首次调用，给测试记录留足位置。只量稳定帧里的职业回调。
        run.Tick(Situation.None, false);
        view.Tick();
        const int frames = 1024;
        table.Log.Clear();
        table.Log.EnsureCapacity(2 * frames);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < frames; i++)
            run.Tick(Situation.None, false);
        long afterHost = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < frames; i++)
            view.Tick();
        long afterView = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(2 * frames, table.Log.Count);
        Assert.Equal((0L, 0L), (afterHost - before, afterView - afterHost));
    }

    [Fact]
    public void Rule4CooldownStartsWhenTheSkillIsUsedAndOnStopCanRestartIt()
    {
        var table = Seat();
        table.Begin();
        Assert.True(table.Press());
        Assert.Equal(45, table.Clock.Wait);
        table.Tick(6);
        Assert.Equal(39, table.Clock.Wait);
        Assert.False(table.Press());
        table.Tick(39);
        Assert.True(table.Press());

        var fromStop = Seat(setup: logic => logic.Stopped = self => self.Wait = self.Cooldown);
        fromStop.Begin();
        fromStop.Press();
        fromStop.Tick(6);
        Assert.Equal(45, fromStop.Clock.Wait);
    }

    [Fact]
    public void ExtendingWaitAddsToRemainingCooldownAndResetsSpanOnNextUse()
    {
        var table = Seat(info =>
        {
            info.Side = RoleSide.Chef;
            info.Cooldown = info.Duration = null;
        }, logic =>
        {
            logic.Use = self =>
            {
                self.Left = 9;
                return true;
            };
            logic.Again = self =>
            {
                self.Wait += 5;
                self.Stop();
            };
        }, chefCooldown: 25);
        table.Begin();
        Assert.True(table.Press());
        Assert.Equal(25, table.Clock.Wait);
        Assert.Equal(25, table.Clock.Span);
        table.Tick(8.875);
        Assert.Equal(16.125f, table.Clock.Wait, 4);
        Assert.True(table.Press());
        Assert.False(table.Clock.Active);
        Assert.Equal(21.125f, table.Clock.Wait, 4);
        Assert.Equal(30, table.Clock.Span);
        Assert.Equal(25, table.Clock.Cooldown);
        table.Tick(21.125);
        Assert.True(table.Press());
        Assert.Equal(25, table.Clock.Wait);
        Assert.Equal(25, table.Clock.Span);
    }

    [Fact]
    public void Rule4AFailedUseCostsNothing()
    {
        var table = Seat(setup: logic => logic.Use = self =>
        {
            self.Left = 3;
            self.Wait = 3;
            return false;
        });
        table.Begin();
        Assert.False(table.Press());
        Assert.Equal(0, table.Clock.Wait);
        Assert.False(table.Clock.Active);
        Assert.True(table.Clock.Ready(0));
    }

    [Theory]
    [InlineData(null, null, 6, 45)]
    [InlineData(2f, null, 2, 45)]
    [InlineData(null, 10f, 6, 10)]
    [InlineData(0f, 0f, 0, 0)]
    [InlineData(float.PositiveInfinity, null, float.PositiveInfinity, 45)]
    public void Rule5DefaultsFillOnlyWhatTheAuthorLeftAlone(float? left, float? wait, float expectedLeft, float expectedWait)
    {
        var table = Seat(setup: logic => logic.Use = self =>
        {
            if (left is float seconds)
                self.Left = seconds;
            if (wait is float cooldown)
                self.Wait = cooldown;
            return true;
        });
        table.Begin();
        Assert.True(table.Press());
        Assert.Equal((expectedLeft, expectedWait), (table.Clock.Left, table.Clock.Wait));
        Assert.Equal(expectedLeft > 0, table.Clock.Active);
    }

    [Fact]
    public void Rule5LeftAloneMakesAnInstantSkillLast()
    {
        var table = Seat(info => info.Duration = null, logic => logic.Use = self =>
        {
            self.Left = 2;
            return true;
        });
        table.Begin();
        table.Press();
        Assert.True(Logic.Active);
        table.Tick(2);
        Assert.Equal("view start | start | use | stop 0", table.Story());
    }

    [Fact]
    public void Rule6OnStopRunsOnceAndTellsTimeoutFromAnEarlyStop()
    {
        var table = Seat(info => info.Cooldown = null, logic => logic.Again = self =>
        {
            self.Stop();
            self.Stop();
            logic.Log.Add($"after {self.Left} {self.Active}");
        });
        table.Begin();
        table.Press();
        table.Tick(2);
        table.Press();
        table.Press();
        table.Tick(7);
        table.Tick(7);
        Assert.Equal("view start | start | use | again | stop 4 | after 0 False | use | stop 0", table.Story());

        // 没生效过的不调。
        var instant = Seat(info => info.Duration = null);
        instant.Begin();
        instant.Press();
        instant.Run.End();
        Assert.Equal("view start | start | use | end", instant.Story());
    }

    [Fact]
    public void Rule6StoppingAgainInsideOnStopDoesNothingAndLeftStaysZeroAfterwards()
    {
        var table = Seat(setup: logic => logic.Stopped = self =>
        {
            self.Stop();
            self.Left = 9;
        });
        table.Begin();
        table.Press();
        table.Tick(1, Situation.Caged);
        Assert.Equal("view start | start | use | stop 5", table.Story());
        Assert.Equal(0, table.Clock.Left);
        Assert.False(table.Clock.Active);
    }

    [Fact]
    public void Rule7PressingWhileActiveGoesToOnAgainWithoutCheckingTheSituationTable()
    {
        var table = Seat();
        table.Begin();
        table.Press();
        table.Press(Situation.Busy | Situation.Tunnel, presses: 3);
        Assert.Equal("view start | start | use | again", table.Story());
        Assert.Equal(3, Logic.Last.Presses);
        Assert.True(table.Clock.Active);
    }

    [Fact]
    public void Rule8EndingStopsAnActiveSkillFirstAndHappensOnce()
    {
        var table = Seat();
        var friend = new RatController();
        table.Begin();
        Logic.Occupy(friend);
        Logic.Occupy(friend);
        table.Press();
        table.Run.End();
        table.Run.End();
        Assert.Equal("view start | start | use | stop 6 | end", table.Story());
        Assert.Empty(Round.Occupied);
        Assert.Null(Logic.Player);
        Assert.False(Logic.Active);
        Assert.Throws<InvalidOperationException>(() => Logic.SignalAll(1));
    }

    [Theory]
    [InlineData("start", "start | end")]
    [InlineData("use", "start | use | end")]
    [InlineData("again", "start | use | again | stop 6 | end")]
    [InlineData("tick", "start | use | stop 6 | end")]
    [InlineData("stop", "start | use | stop 6 | end")]
    [InlineData("receive", "start | use | receive 1 | stop 6 | end")]
    public void Rule8AnExceptionEndsOnlyThisPlayersRole(string where, string story)
    {
        void Fail(TableLogic _) => throw new InvalidCastException(where);
        var table = Seat(info => info.View = null, logic =>
        {
            if (where == "start")
                logic.Start = Fail;
            if (where == "use")
                logic.Use = _ => throw new InvalidCastException(where);
            if (where == "again")
                logic.Again = Fail;
            if (where == "tick")
                logic.Tick = self => { if (self.Active) Fail(self); };
            if (where == "stop")
                logic.Stopped = Fail;
            if (where == "receive")
                logic.Received = (self, _) => Fail(self);
        });
        table.Begin();
        table.Press();
        if (where == "again")
            table.Press();
        if (where == "receive")
            table.Run.Receive(1, Array.Empty<byte>());
        if (where == "stop")
            table.Run.End();
        table.Tick();
        // 出过错就不再调作者的代码。
        table.Press();
        table.Tick();
        Assert.True(table.Run.Ended);
        Assert.Equal(story, table.Story());
        var error = Assert.Single(table.Errors);
        Assert.Contains("example.pepperrat.pepper", error.Message);
        Assert.IsType<InvalidCastException>(error.InnerException);
    }

    [Fact]
    public void AMatchThatEndsInsideOnUseLeavesNothingActive()
    {
        var table = Seat(setup: logic => logic.Use = _ =>
        {
            _table.Run.End();
            return true;
        });
        table.Begin();
        table.Press();
        table.Tick(1);
        Assert.Equal("view start | start | use | end", table.Story());
        Assert.False(table.Clock.Active);
        Assert.Equal(0, table.Clock.Wait);
    }

    [Theory]
    [InlineData(Situation.Held, true)]
    [InlineData(Situation.Caged, true)]
    [InlineData(Situation.Trapped, false)]
    [InlineData(Situation.Covered, false)]
    [InlineData(Situation.Busy, false)]
    [InlineData(Situation.Carrying, false)]
    [InlineData(Situation.Away, false)]    // 自己拉走的不算，被别人拉走由 taken 说明
    public void OnlyBeingHeldOrCagedStopsAnActiveSkillUnlessTheRoleAllowsIt(Situation now, bool stops)
    {
        var table = Seat();
        table.Begin();
        table.Press();
        Assert.Equal(stops, table.Tick(1, now));

        var allowed = Seat(info => info.AllowWhile = Situation.Held | Situation.Caged);
        allowed.Begin();
        allowed.Press();
        Assert.False(allowed.Tick(1, now));
        Assert.True(allowed.Tick(0, now, taken: true));
    }

    [Fact]
    public void AReviveKeepsTheRoleAndOnlySwapsTheBody()
    {
        var table = Seat();
        table.Begin();
        table.Press();
        table.Tick(1, taken: true, dead: true);
        var revived = new RatController { OwnerClientId = RoleTable.Owner };
        table.Current = revived;
        table.Tick(1);
        Assert.Equal("view start | start | use | stop 5", table.Story());
        Assert.Same(revived, Logic.Rat);
        revived.RatStateVar.Value = RatController.RatState.Dead;
        Assert.Null(Logic.Rat);
        table.Current = null;
        Assert.Null(Logic.Player);
    }

    [Fact]
    public void AGhostSkillWorksOnceAndOnlyAfterTheFirstDeath()
    {
        var table = Seat(info =>
        {
            info.AllowWhile = Situation.Ghost;
            info.Cooldown = info.Duration = null;
        });
        table.Begin();
        table.Tick(dead: true);
        Assert.True(table.Press(Situation.Ghost));
        Assert.False(table.Press(Situation.Ghost));
        table.Tick();
        Assert.True(table.Press());

        // 首次死亡没用掉，第二次死亡也不能再用。
        var second = Seat(info =>
        {
            info.AllowWhile = Situation.Ghost;
            info.Cooldown = info.Duration = null;
        });
        second.Begin();
        second.Tick(dead: true);
        second.Tick();
        second.Tick(dead: true);
        Assert.False(second.Press(Situation.Ghost));
    }

    [Fact]
    public void AGhostSkillIgnoresTheCooldownAndLeavesItRunning()
    {
        var table = Seat(info =>
        {
            info.AllowWhile = Situation.Ghost;
            info.Duration = null;
        });
        table.Begin();
        table.Press();
        table.Tick(5, dead: true);
        Assert.True(table.Press(Situation.Ghost));
        Assert.Equal(40, table.Clock.Wait);
        table.Tick();
        Assert.False(table.Press());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheGhostSkillBelongsToTheRoleHeldAtTheFirstDeath(bool diedWithIt)
    {
        var table = Seat(info =>
        {
            info.AllowWhile = Situation.Ghost;
            info.Cooldown = info.Duration = null;
        });
        table.Begin();
        table.Life.See(true, diedWithIt ? table.Sheet.Role : null);
        Assert.Equal(diedWithIt, table.Run.LastChance);
        // 没放就被别人复活，机会也没了。
        table.Life.See(false, table.Sheet.Role);
        Assert.False(table.Run.LastChance);
        table.Life.See(true, table.Sheet.Role);
        Assert.False(table.Run.LastChance);
    }

    [Fact]
    public void AReplacementGhostOrConnectionInvalidatesTheFirstDeathChance()
    {
        RoleTable Open(out GhostController ghost, out object client)
        {
            var table = Seat(info =>
            {
                info.AllowWhile = Situation.Ghost;
                info.Cooldown = info.Duration = null;
            });
            table.Begin();
            client = new object();
            ghost = new GhostController { OwnerClientId = RoleTable.Owner, NetworkObjectId = 40 };
            table.Life.See(false, table.Sheet.Role, null, client);
            table.Life.See(true, table.Sheet.Role, null, client);
            table.Life.See(true, table.Sheet.Role, ghost, client);
            Assert.True(table.Run.LastChance);
            return table;
        }

        // 同一具幽灵改了网络编号，机会作废。
        var renumbered = Open(out var ghost, out var client);
        ghost.NetworkObjectId++;
        renumbered.Life.See(true, renumbered.Sheet.Role, ghost, client);
        Assert.False(renumbered.Run.LastChance);
        Assert.False(renumbered.Press(Situation.Ghost));

        // 换成另一具幽灵，机会作废。
        var replaced = Open(out ghost, out client);
        var other = new GhostController { OwnerClientId = RoleTable.Owner, NetworkObjectId = ghost.NetworkObjectId };
        replaced.Life.See(true, replaced.Sheet.Role, other, client);
        Assert.False(replaced.Run.LastChance);

        // 换了连接或掉线，机会作废。
        var reconnected = Open(out ghost, out client);
        reconnected.Life.See(true, reconnected.Sheet.Role, ghost, new object());
        Assert.False(reconnected.Run.LastChance);

        var dropped = Open(out ghost, out client);
        dropped.Life.SeeClient(null);
        Assert.False(dropped.Run.LastChance);

        // 幽灵出现后直接换回另一具死鼠（例如法阵复活后未经过存活帧即再死），机会也作废。
        var revivedThenDied = Open(out ghost, out client);
        revivedThenDied.Life.See(true, revivedThenDied.Sheet.Role, null, client);
        Assert.False(revivedThenDied.Run.LastChance);
    }

    [Fact]
    public void APressMadeDuringTheCooldownIsRefusedEvenIfItArrivesAfterwards()
    {
        var table = Seat(info => info.Duration = null);
        table.Begin();
        table.Press();
        table.Now = 45.05;
        Assert.False(table.Press(at: 44.9));
        Assert.True(table.Press(at: 45.01));
    }

    [Fact]
    public void OwnCooldownIsAlwaysAskedAndNeverStartsByItself()
    {
        var table = Seat(info =>
        {
            info.OwnCooldown = true;
            info.Duration = null;
        }, logic => logic.Use = self =>
        {
            logic.Log.Add($"wait {self.Wait}");
            if (self.Wait > 0)
                return false;
            self.Wait = self.Cooldown;
            return true;
        });
        table.Begin();
        Assert.True(table.Press());
        Assert.Equal(45, table.Clock.Wait);
        Assert.False(table.Press());
        Assert.Equal("view start | start | use | wait 0 | use | wait 45", table.Story());
    }

    // 枪手放下枪就不写决斗冷却，捡起来再写回剩下的。技能条的进度仍按整份冷却算。
    [Fact]
    public void AWaitTakenOffTheBarComesBackAtTheSameProgress()
    {
        var table = Seat(info =>
        {
            info.OwnCooldown = true;
            info.Duration = null;
        });
        table.Begin();
        Logic.Wait = 45;
        table.Now = 10;
        Logic.Wait = 0;
        Assert.Equal(0, table.Clock.Wait);
        table.Now = 20;
        Logic.Wait = 25;
        Assert.Equal(25, table.Clock.Wait);
        Assert.Equal(45, table.Clock.Span);
        Logic.Wait /= 2;
        Assert.Equal(45, table.Clock.Span);
    }

    [Fact]
    public void AChefWithoutACooldownUsesTheSharedOne()
    {
        var table = Seat(info =>
        {
            info.Side = RoleSide.Chef;
            info.Cooldown = info.Duration = null;
        }, chefCooldown: 55);
        table.Begin();
        Assert.Equal(55, Logic.Cooldown);
        Assert.True(table.Press());
        Assert.Equal(55, table.Clock.Wait);
        Logic.Wait -= 5;
        Assert.Equal(50, table.Clock.Wait);
        Logic.Wait -= 500;
        Assert.Equal(0, table.Clock.Wait);
    }

    [Fact]
    public void AReserveReplacesCooldownAndDuration()
    {
        // 装满 6 秒，至少剩 1.5 秒才能开，每次至少扣 1.5 秒，停 5 秒后每 2 秒回 1 秒。
        var table = Seat(info =>
        {
            info.Cooldown = info.Duration = null;
            info.Reserve = new RoleReserve(new("seconds", 6, 2, 10), 1.5f, 1.5f, new("rest", 5, 0, 20), new("refill", 2, 1, 9));
        });
        table.Begin();
        Assert.Equal(6, table.Clock.Energy);
        table.Press();
        table.Tick(1);
        Logic.Stop();
        Assert.Equal("view start | start | use | stop 5", table.Story());
        Assert.Equal((4.5f, 0f, 5f), (table.Clock.Energy, table.Clock.Wait, table.Clock.Rest));
        table.Press();
        table.Tick(4.5);
        Assert.Equal(0, table.Clock.Energy);
        // 5 秒后开始回，回到 1.5 秒要再等 3 秒。
        Assert.Equal(8, table.Clock.Wait);
        Assert.False(table.Press());
        table.Tick(8);
        Assert.True(table.Press());
        Assert.Throws<InvalidOperationException>(() => Logic.Wait = 1);
        Assert.Throws<InvalidOperationException>(() => Logic.Left = 1);
    }

    [Fact]
    public void ACooldownSurvivesBeingSwappedAwayAndBack()
    {
        var table = Seat();
        table.Begin();
        table.Press();
        table.Run.End();
        table.Now += 15;
        var again = new RoleRun(RoleTable.Owner, table.Sheet, table.Clock, table.Life, table, () => table.Current);
        again.Start();
        Assert.Equal(2, _logics.Count);
        Assert.Equal(30, Logic.Wait);
        Assert.False(again.Press(default, table.Now, Situation.None));
    }

    [Fact]
    public void SignalsReachTheRightComputersWithTheirData()
    {
        var chef = new ChefController { OwnerClientId = RoleTable.Watcher };
        var table = Seat(view: view => view.Received = (self, signal) =>
            view.Log.Add(signal.Code == 4 ? $"{signal.Read<(int, float)>()}" : ""));
        table.Begin();
        table.Log.Clear();
        Logic.SignalSelfWith(4, (3, 1.5f));
        Logic.SignalTo(chef, 5);
        chef.IsBotVar.Value = true;
        Logic.SignalTo(chef, 6);
        // 刚掉线的人身体还能拿到，只是不在场了。没赋过值的是作者写错。
        chef.IsBotVar.Value = false;
        chef.IsSpawned = false;
        Logic.SignalTo(chef, 7);
        Logic.Release(chef);
        Assert.Throws<ArgumentNullException>(() => Logic.SignalTo(null, 8));
        Assert.Throws<ArgumentNullException>(() => Logic.Release(null));
        Assert.Throws<ArgumentNullException>(() => Logic.Occupy(null));
        Assert.Equal("heard 4 from 7 | view 4 | (3, 1.5) | heard 5 from 7", table.Story());
        Assert.Throws<ArgumentException>(() => Logic.SignalSelfWith(4, default(TooBig)));

        table.Log.Clear();
        _views[^1].Send(9);
        Assert.Equal("receive 9", table.Story());
    }

    [Fact]
    public void AChefWithoutItsOwnCooldownShowsTheSharedOne()
    {
        var info = RoleRegistrationTests.Pepper;
        info.Side = RoleSide.Chef;
        info.Cooldown = null;
        using var table = new RoleTable(info, chefCooldown: 26);
        table.Begin();
        Assert.Equal(26, table.Clock.Cooldown);
        Assert.Equal("26 s", table.Mine.Sheet.Fill("{cooldown} s", input => input));
    }

    // 没有冷却可填的厨师，不能多发一个值，也不能多出一份冷却。
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AChefThatIsPassiveOrHasAReserveTakesNoSharedCooldown(bool passive)
    {
        var info = RoleRegistrationTests.Pepper;
        info.Side = RoleSide.Chef;
        info.Cooldown = null;
        info.Passive = passive;
        if (!passive)
            info.Reserve = new RoleReserve(new("seconds", 6, 2, 10), 1.5f, 1.5f, new("rest", 5, 0, 20), new("refill", 2, 1, 9));
        using var table = new RoleTable(info, chefCooldown: 26);
        Assert.Equal(table.Sheet.Role.Numbers.Count, table.Sheet.Pack().Values.Length);
        Assert.Equal(0, table.Sheet.Cooldown);
    }

    // 257 字节，比上限多一个。
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Size = RoleData.MaxBytes + 1)]
    private struct TooBig { }

    [Fact]
    public void ReadingASignalAsTheWrongTypeFailsOnlyThatView()
    {
        var table = Seat(view: view => view.Received = (_, signal) => signal.Read<double>());
        table.Begin();
        Logic.SignalSelfWith(4, 3);
        Logic.SignalSelf(5);
        table.Mine.Tick();
        Assert.Equal("view start | start | heard 4 from 7 | view 4 | view end", table.Story());
        Assert.False(table.Run.Ended);
        Assert.NotNull(table.Mine.Sheet);
        Assert.Contains("carries 4 bytes", Assert.Single(table.Errors).InnerException.Message);

        // 本局不再重试，下一局重新来。
        table.Mine.Observe(null, 0, 0);
        table.Frame();
        Assert.Single(_views);
        table.Mine.End();
        table.Mine.Numbers(new[] { table.Sheet.Pack() }, _ => table.Sheet.Role);
        table.Frame();
        Assert.Equal(2, _views.Count);
    }

    [Fact]
    public void ChangingRolesEndsTheOldViewAndClearsItsBoost()
    {
        var table = Seat(view: view => view.Tick = self => self.Boost = .35f);
        table.Begin();
        table.Mine.Tick();
        Assert.Equal((.35f, "pepper.nobody", null, "3/5"),
            (table.Mine.Boost, table.Mine.BlockedBy, table.Mine.Hint, table.Mine.Status));
        table.Mine.Observe(null, 0, 0);
        Assert.Equal("view start | start | view end", table.Story());
        Assert.Equal(0, table.Mine.Boost);
        Assert.Null(table.Mine.Status);
        Assert.Null(_views[0].Player);

        // 百变鼠换回来时，下一帧只调用新画面。
        table.Frame();
        _views[^1].Tick = self => self.Boost = .5f;
        table.Log.Clear();
        table.Mine.Tick();
        Assert.Equal("view tick", Assert.Single(table.Log));
        Assert.Equal(.5f, table.Mine.Boost);
    }

    [Fact]
    public void TheBarFollowsTheSkillUnlessTheViewDrawsItsOwn()
    {
        var plain = Seat();
        plain.Begin();
        Assert.Null(plain.Mine.Glow);
        plain.Press();
        plain.Frame();
        plain.Mine.Tick();
        Assert.Equal((null, true), (plain.Mine.Fill, plain.Mine.Glow));
        plain.Now += 6;
        plain.Mine.Tick();
        Assert.False(plain.Mine.Glow);

        var passive = Seat(info =>
        {
            info.Passive = true;
            info.Cooldown = info.Duration = null;
        }, view: view => (view.Filled, view.Glowing) = (() => .4f, () => true));
        passive.Begin();
        passive.Mine.Tick();
        Assert.Equal((.4f, true), (passive.Mine.Fill, passive.Mine.Glow));
        passive.Mine.Observe(null, 0, 0);
        Assert.Equal((null, null), (passive.Mine.Fill, passive.Mine.Glow));
    }

    [Fact]
    public void ABrokenBarTurnsOffOnlyThatView()
    {
        var table = Seat(view: view => view.Filled = () => throw new InvalidOperationException("no stamina"));
        table.Begin();
        table.Mine.Tick();
        Assert.Contains("no stamina", Assert.Single(table.Errors).InnerException.Message);
        Assert.Null(table.Mine.Fill);
        Assert.NotNull(table.Mine.Sheet);
        Assert.False(table.Run.Ended);
    }

    // 本人在第 3 秒按下，准星下是 40 号。返回发出去的目标编号，没发就是 null。
    private ulong? PressAt(TableView.PressRule rule, out RoleTable table)
    {
        table = Seat(view: view => (view.Chosen, view.Pressed) = (new NetworkObject { NetworkObjectId = 40 }, rule));
        table.Begin();
        table.Mine.Tick();
        table.Now = 3;
        table.Mine.Press(table.Sheet.Role, new Vector3(1, 2, 3), new Vector3(0, 0, 1));
        if (table.Presses.Count == 0)
            return null;
        var sent = Assert.Single(table.Presses);
        Assert.Equal((table.Sheet.Role.Key, 3d, new Vector3(1, 2, 3), new Vector3(0, 0, 1)),
            (sent.Role, sent.At, sent.Eye, sent.Aim));
        return sent.TargetPlusOne == 0 ? 0 : sent.TargetPlusOne - 1;
    }

    // 一串按键，一帧一个字母：p 刚按下，h 按着，u 松开，t 一帧之内点了一下，x 按着但情形或冷却不许，- 没碰键。
    // 返回第几帧放了出去，没放就是空的。
    private int[] Keys(string keys, Func<bool, bool> aims, out List<string> log)
    {
        TableView mine = null;
        var table = Seat(view: view => (mine = view).Aimed = aims);
        table.Begin();
        mine.Log.Clear();
        var fired = new List<int>();
        for (int i = 0; i < keys.Length; i++)
            if (table.Mine.Fires(pressed: keys[i] is 'p' or 't' or 'X', holding: keys[i] is 'p' or 'h' or 'x' or 'X',
                ready: keys[i] is not ('x' or 'X')))
            {
                fired.Add(i);
                table.Mine.StopAim();
            }
        log = mine.Log;
        Assert.False(table.Mine.Aiming);
        return fired.ToArray();
    }

    // X 是冷却中或情形不许时按下。
    [Theory]
    [InlineData("-phhu-", new[] { 4 })]
    [InlineData("-t-", new[] { 1 })]
    [InlineData("-pu-", new[] { 2 })]
    [InlineData("phxhhu", new int[0])]
    [InlineData("phxhhu-phu", new[] { 9 })]
    [InlineData("Xhhu", new int[0])]
    [InlineData("phutpu", new[] { 2, 3, 5 })]
    public void AnAimedSkillFiresOnReleaseUnlessItWasInterrupted(string keys, int[] fired)
    {
        Assert.Equal(fired, Keys(keys, held => held, out var log));
        // 每次亮出来的预览都恰好收掉一次。
        Assert.Equal(keys.Count(k => k is 'p' or 't'), log.Count(line => line == "aim off"));
    }

    // 空手的枪手就是这样：同一个职业，这一刻不用瞄准，就照旧一按就放，松开什么都不发生。
    [Theory]
    [InlineData("-phhu-")]
    [InlineData("-t-")]
    public void ASkillThatDoesNotAimStillFiresOnThePress(string keys)
    {
        Assert.Equal(new[] { 1 }, Keys(keys, _ => false, out var log));
        Assert.DoesNotContain("aim off", log);
    }

    [Fact]
    public void AimingStopsWhenTheViewSaysNoBreaksOrCloses()
    {
        int frames = 0;
        Assert.Empty(Keys("phhhu", held => held && ++frames < 3, out _));

        var table = Seat(view: view => view.Aimed = held => held);
        table.Begin();
        Assert.False(table.Mine.Fires(true, true, true));
        Assert.True(table.Mine.Aiming);
        table.Mine.Observe(null, 0, 0);
        Assert.False(table.Mine.Aiming);
        Assert.EndsWith("aim | aim off | view end", table.Story());

        int asked = 0;
        var broken = Seat(view: view => view.Aimed = held => ++asked == 1 ? true : throw new InvalidOperationException("no ring"));
        broken.Begin();
        Assert.False(broken.Mine.Fires(true, true, true));
        Assert.False(broken.Mine.Fires(false, true, true));
        Assert.False(broken.Mine.Fires(false, false, true));
        Assert.Contains("no ring", broken.Errors[0].InnerException.Message);
    }

    [Fact]
    public void AnExceptionOnTheFirstAimCancelsThePress()
    {
        var table = Seat(view: view => view.Aimed = _ => throw new InvalidOperationException("first aim"));
        table.Begin();
        Assert.False(table.Mine.Fires(true, true, true));
        Assert.False(table.Mine.Aiming);
        Assert.False(table.Mine.Fires(false, false, true));
        Assert.Contains("first aim", Assert.Single(table.Errors).InnerException.Message);
        Assert.NotNull(table.Mine.Sheet);
        Assert.False(table.Run.Ended);
    }

    [Fact]
    public void ReopeningTheSameRoleDuringAimDoesNotInheritTheTap()
    {
        var table = Seat();
        table.Begin();
        _views[^1].Aimed = held =>
        {
            table.Mine.Observe(null, 0, 0);
            table.Frame();
            return held;
        };
        Assert.False(table.Mine.Fires(true, false, true));
        Assert.False(table.Mine.Aiming);
        Assert.True(table.Mine.Fires(true, true, true));
        Assert.Empty(table.Errors);
    }

    // 桌上的 Blocked 一直有原因，照样问 OnPress，也照样能发。
    [Fact]
    public void APressIsSentWithTheTargetUnlessTheViewChangesIt()
    {
        Assert.Equal(40ul, PressAt(null, out var table));
        Assert.Equal("pepper.nobody", table.Mine.BlockedBy);
        Assert.Equal(41ul, PressAt((ref NetworkObject target) =>
        {
            Assert.Equal(40ul, target.NetworkObjectId);
            target = new NetworkObject { NetworkObjectId = 41 };
            return true;
        }, out _));
        Assert.Equal(0ul, PressAt((ref NetworkObject target) =>
        {
            target = null;
            return true;
        }, out _));
    }

    // 开局三选一在房主收到请求时才选定，没发就不会锁住流派，也不进冷却。
    [Fact]
    public void APressTheViewTurnsDownNeverReachesTheHost()
    {
        Assert.Null(PressAt((ref NetworkObject _) => false, out var table));
        Assert.Empty(table.Presses);
        Assert.Empty(table.Errors);
    }

    [Fact]
    public void ABrokenPressIsStillSentAndTurnsOffOnlyThatView()
    {
        Assert.Equal(40ul, PressAt((ref NetworkObject target) =>
        {
            target = null;
            throw new InvalidOperationException("no beam");
        }, out var table));
        Assert.Contains("no beam", Assert.Single(table.Errors).InnerException.Message);
        Assert.NotNull(table.Mine.Sheet);
        Assert.False(table.Run.Ended);
        Assert.EndsWith("view end", table.Story());

        // 画面停了以后按键照常发出，只是没有目标。
        table.Mine.Press(table.Sheet.Role, default, new Vector3(0, 0, 1));
        Assert.Equal(0ul, table.Presses[^1].TargetPlusOne);
    }

    [Fact]
    public void TheViewReadsTheSameTimersAsTheHost()
    {
        var table = Seat();
        table.Begin();
        table.Press();
        table.Frame();
        table.Now += 2;
        Assert.Equal((true, 4f, 43f), (_views[0].Active, _views[0].Left, _views[0].Wait));
        table.Now += 4;
        Assert.False(_views[0].Active);
    }

    [Fact]
    public void AnUnknownRoleIsTreatedAsNoRole()
    {
        var table = Seat();
        table.Mine.Numbers(new[] { new RoleValues(123, new[] { 1 }) }, _ => null);
        table.Mine.Signal(123, 8, 1, Array.Empty<byte>(), RoleTable.Owner);
        table.Mine.Say(123, "pepper");
        table.Mine.Observe(null, 0, 0);
        Assert.Null(table.Mine.Sheet);
        Assert.Empty(table.Log);
    }

    [Theory]
    [InlineData(RoleSide.Rats, Situation.None, Situation.None,
        Situation.Held | Situation.Caged | Situation.Trapped | Situation.Ghost | Situation.Busy | Situation.Away)]
    [InlineData(RoleSide.Chef, Situation.None, Situation.None, Situation.Carrying | Situation.Away)]
    [InlineData(RoleSide.Rats, Situation.Held | Situation.Away, Situation.Covered,
        Situation.Caged | Situation.Trapped | Situation.Ghost | Situation.Busy | Situation.Covered | Situation.Away)]
    [InlineData(RoleSide.Chef, Situation.Carrying, Situation.Airborne, Situation.Airborne | Situation.Away)]
    public void TheSituationTableStartsFromTheDefaultsOfEachSide(RoleSide side, Situation allow, Situation block, Situation expected)
    {
        foreach (Situation one in Enum.GetValues<Situation>())
        {
            var table = Seat(info => (info.Side, info.AllowWhile, info.BlockWhile) = (side, allow, block));
            table.Begin();
            Assert.Equal(expected, RoleGate.Blocks(table.Sheet.Role));
            // 没死过的幽灵是离体，放开了也不能再放一次。
            Assert.Equal((expected & one) == 0 && one != Situation.Ghost, table.Press(one));
        }
    }

    [Fact]
    public void WordsUseNumbersByNameAndUnknownNamesStayVisible()
    {
        var table = Seat();
        Assert.Equal("[Taunt] [Jump] 45 6 2 {blok} {0}", table.Sheet.Fill(
            "{key} {Jump} {cooldown} {duration} {block} {blok} {0}", input => $"[{input}]"));
        Assert.Throws<ArgumentException>(() => table.Sheet.Of(new RoleNumber("block", 2, 1, 5)));
        table.Begin();
        table.Run.Receive(0, Array.Empty<byte>());
        Assert.Throws<ArgumentException>(() => Logic.Say("pepper.typo"));
        Assert.Throws<ArgumentException>(() => Logic.Left = float.NaN);
    }

    [Fact]
    public void ChefDurationRoleRecallsInOnAgainWithoutResettingCooldownAndEndsBarOnEarlyStop()
    {
        var table = Seat(info =>
        {
            info.Side = RoleSide.Chef;
            info.Cooldown = null;
        }, setup: logic =>
        {
            logic.Again = self => self.Left = .8f;
        }, chefCooldown: 30);
        table.Begin();

        Assert.True(table.Press());
        Assert.Equal((true, 6f, 30f), (Logic.Active, Logic.Left, Logic.Wait));

        // 生效临近结束时在 OnAgain 里切到折返读条，不能重启冷却。
        table.Now += 5.5;
        Assert.True(table.Press());
        Assert.Equal((true, .8f, 24.5f), (Logic.Active, Logic.Left, Logic.Wait));
        table.Frame();
        Assert.Equal((true, .8f, 24.5f), (_views[0].Active, _views[0].Left, _views[0].Wait));

        // 提前接手或折返结束时调 Stop，持续条立即归零，剩余冷却不变，冷却中再按不会重放。
        table.Now += .25;
        Logic.Stop();
        table.Frame();
        Assert.Equal((false, 0f, 24.25f), (Logic.Active, Logic.Left, Logic.Wait));
        Assert.Equal((false, 0f, 24.25f), (_views[0].Active, _views[0].Left, _views[0].Wait));
        Assert.False(table.Press());
    }

    [Fact]
    public void RefuseDeliversLocalizedReasonOnlyToOwnerWithoutChargingCooldownAndRejectsUnknownKeys()
    {
        var table = Seat(setup: logic =>
        {
            logic.Use = self =>
            {
                self.Refuse("pepper.nobody");
                return false;
            };
        });
        table.Begin();
        table.Log.Clear();

        Assert.False(table.Press());
        Assert.Equal(0f, table.Clock.Wait);
        Assert.False(table.Clock.Active);
        Assert.Equal("use | 7 refuse No chef nearby", table.Story());
        Assert.Empty(table.Errors);

        // 也可在异步流程（如枪手取消或 OnAgain）中拒绝。
        table.Log.Clear();
        Logic.Refuse("pepper.use");
        Assert.Equal("7 refuse Press G to stop the nearest chef from grabbing for 2s.", table.Story());

        Assert.Throws<ArgumentException>(() => Logic.Refuse("pepper.missing"));
    }
}
