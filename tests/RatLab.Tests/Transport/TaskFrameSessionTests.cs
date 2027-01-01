using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private static readonly int TaskFrameBytes = Size<TaskFrame>();

    private static TaskFrame TaskInput(Frame state) => new()
    {
        Phase = state.Phase,
        Actor = state.Actor,
        Layout = state.Layout,
        TaskProgress = state.TaskProgress,
        GoalLockUntil = state.GoalLockUntil,
        Features = state.Features
    };

    private static void SendToBothPlayers(bool roles)
    {
        if (roles)
        {
            Session.Send(0, Match);
            Session.Send(7, Match);
        }
        else
        {
            Session.SendTasks(0, TaskInput(Tasks));
            Session.SendTasks(7, TaskInput(Tasks));
        }
    }

    private static byte[] Snapshot(uint epoch, Frame state) =>
        state.Phase == Phase.Tasks ? EncodeTasks(epoch, state) : Encode(epoch, state);

    // 按协议独立拼包，避免发送和接收同时写错字段顺序。
    private static byte[] EncodeTasks(uint epoch, Frame state) =>
    [
        .. BitConverter.GetBytes(epoch), (byte)Message.Tasks, .. BitConverter.GetBytes((int)state.Phase),
        .. BitConverter.GetBytes(state.Actor), .. BitConverter.GetBytes(state.Layout),
        .. BitConverter.GetBytes(state.TaskProgress), .. BitConverter.GetBytes(state.GoalLockUntil),
        .. BitConverter.GetBytes((ushort)state.Features)
    ];

    [Fact]
    public void TasksKeepTheFullActorIdAndServerDeadlineButOnlySendSixFields()
    {
        ChangeState(GameState.InGame);
        const TaskFeatures features = TaskFeatures.Phone | TaskFeatures.Notes | TaskFeatures.Paper;
        Assert.True(Session.BeginMatch(true, roles: false, features: features));
        uint epoch = Session.Epoch;
        var state = Tasks with
        {
            Actor = 0xfedc_ba98_7654_3210UL,
            Layout = 0x1000 | 3078,
            TaskProgress = TaskProgress.PackMatch(9, 25, 15, 4, 20),
            GoalLockUntil = 16777216.125
        };
        var expected = state with { Features = features };
        Session.SendTasks(9, TaskInput(state));
        Session.SendTasks(7, TaskInput(state with { Features = TaskFeatures.Phone }));
        Session.SendTasks(0, TaskInput(state with { Features = TaskFeatures.Phone }));
        Assert.Empty(Bus.Sent);
        Assert.Empty(LocalView.Received);
        Session.SendTasks(7, TaskInput(expected));
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, sent.Id);
        Assert.Equal(TestProtocol.Channel, sent.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, sent.Delivery);
        Assert.Equal(TaskFrameBytes, sent.Bytes.Length);
        Assert.Equal(EncodeTasks(epoch, expected), sent.Bytes);
        Bus.Sent.Clear();
        Session.Send(7, default);
        byte[] end = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(FrameBytes, end.Length);
        Assert.Equal(Encode(epoch, default(Frame)), end);

        ReconnectAsClient();
        _net.ServerTime.Offset = 123.75;
        Bus.Inject(0, sent.Bytes);
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal((false, features), LocalView.SettingsAtDelivery);
        Assert.Equal(expected, Assert.Single(LocalView.Received));
        Bus.Sent.Clear();
        Session.SendTasks(0, TaskInput(state));
        Session.SendTasks(7, TaskInput(state));
        Assert.Empty(Bus.Sent);
        Assert.Single(LocalView.Received);
        Bus.Inject(0, end);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(new[] { expected, default }, LocalView.Received);
    }

    [Fact]
    public void OnlyAValidTaskFrameCanOpenOrUpdateTasks()
    {
        SetClient();
        // 混入的错误 State 不应让测试自动补发一份合法的职业数值。
        Bus.Injecting = null;
        byte[] valid = EncodeTasks(81, Tasks);
        // 个人状态那一种里写着只开任务，两样对不上。
        byte[] mixed = Encode(81, Tasks);
        Bus.Inject(0, valid);
        ChangeState(GameState.InGame);
        void InjectInvalid()
        {
            Bus.Inject(0, valid, PreviousChannel);
            Bus.Inject(0, mixed);
            Bus.Inject(0, EncodeTasks(0, Tasks));
            Bus.Inject(0, EncodeTasks(81, default));
            Bus.Inject(0, EncodeTasks(81, Match));
            Bus.Inject(0, EncodeTasks(81, Tasks with { Phase = (Phase)258 }));
        }
        InjectInvalid();
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(0, GameManager.instance.CurrentGameState.Subscribers);
        Assert.Empty(LocalView.Received);
        Bus.Inject(0, valid);
        InjectInvalid();
        Bus.Inject(0, EncodeTasks(82, Tasks));
        Bus.Inject(0, Encode(82, default(Frame)));
        Assert.Equal(81u, Session.Epoch);
        Assert.Equal(1, GameManager.instance.CurrentGameState.Subscribers);
        Assert.Equal(Tasks, Assert.Single(LocalView.Received));
        var update = Tasks with { Actor = 0, GoalLockUntil = 0 };
        Bus.Inject(0, EncodeTasks(81, update));
        Assert.Equal(new[] { Tasks, update }, LocalView.Received);
    }

    [Fact]
    public void TasksCannotReplaceARoleFrameOrReuseItsEpochAfterARestart()
    {
        SetClient();
        ChangeState(GameState.InGame);
        var skills = Tuning.Defaults with { CageCd = 45 };
        Bus.Inject(0, Encode(81, skills));
        Bus.Inject(0, Encode(81, Match));
        Bus.Inject(0, EncodeTasks(81, Tasks));
        Bus.Inject(0, EncodeTasks(81, Match));
        Bus.Inject(0, EncodeTasks(81, default));
        Assert.Equal(81u, Session.Epoch);
        Assert.True(Session.Roles);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
        Assert.Equal(skills, Tuning.Current);

        var stage = GameManager.instance.CurrentGameState;
        stage.Value = GameState.InitializingGame;
        stage.Value = GameState.InGame;
        Bus.Inject(0, EncodeTasks(81, Tasks));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, EncodeTasks(82, Tasks));
        Bus.Inject(0, Encode(82, skills));
        Bus.Inject(0, Encode(82, Match));
        Assert.Equal(82u, Session.Epoch);
        Assert.False(Session.Roles);
        Assert.Equal(Tuning.Defaults, Tuning.Current);
        Assert.Equal(new[] { Match, default, Tasks }, LocalView.Received);
    }
}
