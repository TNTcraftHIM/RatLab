using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    [Fact]
    public void OnlyThisRoundsValidLayoutCanMoveTheStorageOven()
    {
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, roles: false));
        uint epoch = Session.Epoch;
        var moved = Tasks with { Layout = 0x1000 | 3078, TaskProgress = TaskProgress.PackMatch((int)OvenProgress.Storage, 0, 0, 0, 0) };
        int[] invalid = { 0x1000, 0x1006, 0x1000 | 3079, 0x1000 | 3080, 0x2000 | 8 };
        foreach (int layout in invalid)
            Session.SendTasks(7, TaskInput(moved with { Layout = layout }));
        Session.SendTasks(7, TaskInput(moved));
        byte[] wire = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(TaskFrameBytes, wire.Length);
        Assert.Equal(moved.Layout, BitConverter.ToInt32(wire, At<TaskFrame>(nameof(TaskFrame.Layout))));
        Assert.Equal(moved.TaskProgress, BitConverter.ToInt32(wire, At<TaskFrame>(nameof(TaskFrame.TaskProgress))));

        ReconnectAsClient();
        foreach (int layout in invalid)
            Bus.Inject(0, EncodeTasks(epoch, moved with { Layout = layout }));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, wire);
        foreach (int layout in invalid)
            Bus.Inject(0, EncodeTasks(epoch, moved with { Layout = layout }));
        Assert.Equal(moved, Assert.Single(LocalView.Received));

        ChangeState(GameState.InLobby);
        ChangeState(GameState.InGame);
        Bus.Inject(0, wire);
        Assert.Equal(0u, Session.Epoch);
        var next = Tasks with { Layout = 8, TaskProgress = (int)OvenProgress.Idle };
        Bus.Inject(0, EncodeTasks(epoch == 1 ? 2u : 1u, next));
        Bus.Inject(0, wire);
        Assert.Equal(new[] { moved, default, next }, LocalView.Received);
    }
}
